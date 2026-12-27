using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using EcoCore.API;
using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace EcoCore.Plugin
{
    /// <summary>
    /// Single-output NAudio mixer with 4 buses, DSP band-pass per bus, 3D panning, ducking, TTL, anti-overlap
    /// and optional PTT click. The audio callback NEVER takes locks or opens files (A-01/A-02/A-10).
    /// </summary>
    internal sealed class EcoAudioMixer : IDisposable
    {
        private sealed class DspSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _source;
            private readonly BiQuadFilter _hpL, _lpL, _hpR, _lpR;

            public DspSampleProvider(ISampleProvider source, int lowHz, int highHz)
            {
                _source = source;
                WaveFormat = source.WaveFormat;
                _hpL = BiQuadFilter.HighPassFilter(WaveFormat.SampleRate, lowHz, 0.707f);
                _lpL = BiQuadFilter.LowPassFilter(WaveFormat.SampleRate, highHz, 0.707f);
                _hpR = BiQuadFilter.HighPassFilter(WaveFormat.SampleRate, lowHz, 0.707f);
                _lpR = BiQuadFilter.LowPassFilter(WaveFormat.SampleRate, highHz, 0.707f);
            }

            public WaveFormat WaveFormat { get; private set; }

            public int Read(float[] buffer, int offset, int count)
            {
                int read = _source.Read(buffer, offset, count);
                bool stereo = WaveFormat.Channels == 2;
                for (int i = 0; i < read; i++)
                {
                    int index = offset + i;
                    if (stereo)
                    {
                        if ((i & 1) == 0) buffer[index] = _lpL.Transform(_hpL.Transform(buffer[index]));
                        else buffer[index] = _lpR.Transform(_hpR.Transform(buffer[index]));
                    }
                    else buffer[index] = _lpL.Transform(_hpL.Transform(buffer[index]));
                }
                return read;
            }
        }

        /// <summary>Plays a short click first, then the cue; both inputs share the same wave format.</summary>
        private sealed class PrefixSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _prefix;
            private readonly ISampleProvider _source;
            private bool _prefixDone;

            public PrefixSampleProvider(ISampleProvider prefix, ISampleProvider source)
            {
                _prefix = prefix; _source = source; WaveFormat = source.WaveFormat;
            }

            public WaveFormat WaveFormat { get; private set; }

            public int Read(float[] buffer, int offset, int count)
            {
                if (!_prefixDone)
                {
                    int read = _prefix.Read(buffer, offset, count);
                    if (read > 0) return read;
                    _prefixDone = true;
                }
                return _source.Read(buffer, offset, count);
            }
        }

        private sealed class CueProvider : ISampleProvider
        {
            private readonly ISampleProvider _inner;
            private readonly ConcurrentQueue<CueProvider> _endedQueue;
            private int _endedFlag;

            public CueProvider(ISampleProvider inner, WaveFormat format, EcoAudioBus bus, string id, ConcurrentQueue<CueProvider> endedQueue)
            {
                _inner = inner; WaveFormat = format; Bus = bus; Id = id; _endedQueue = endedQueue;
            }

            public WaveFormat WaveFormat { get; private set; }
            public EcoAudioBus Bus { get; private set; }
            public string Id { get; private set; }

            public int Read(float[] buffer, int offset, int count)
            {
                int read = _inner.Read(buffer, offset, count);
                if (read == 0 && Interlocked.Exchange(ref _endedFlag, 1) == 0)
                    _endedQueue.Enqueue(this); // lock-free; no I/O in the audio thread
                return read;
            }
        }

        private sealed class CueEntry
        {
            public CueProvider Provider;
            public List<IDisposable> Readers = new List<IDisposable>();
            public VolumeSampleProvider Volume;
            public EcoAudioBus Bus;
            public string Id;
            public float SpatialGain = 1f;
        }

        private readonly object _sync = new object();
        private readonly EcoAudioScheduler _scheduler = new EcoAudioScheduler();
        private readonly ConcurrentQueue<CueProvider> _endedQueue = new ConcurrentQueue<CueProvider>();
        private readonly Dictionary<CueProvider, CueEntry> _playing = new Dictionary<CueProvider, CueEntry>();
        private readonly Dictionary<string, AudioSpatialResult> _pending3D = new Dictionary<string, AudioSpatialResult>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _pendingPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly string _audioDirectory;
        private readonly Action<string> _log;
        private readonly WaveFormat _format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        private readonly byte[] _pttClickWav;
        private WaveOutEvent _output;
        private MixingSampleProvider _mixer;
        private bool _pausedOutput;
        private bool _disposed;

        public EcoAudioMixer(string audioDirectory, Action<string> log)
        {
            _audioDirectory = audioDirectory;
            _log = log;
            _pttClickWav = BuildPttClickWav();
            try
            {
                _mixer = new MixingSampleProvider(_format);
                _mixer.ReadFully = true;
                _output = new WaveOutEvent();
                _output.Init(_mixer);
                _output.Play();
            }
            catch (Exception ex)
            {
                if (_log != null) _log("EcoAudioMixer no disponible: " + ex.Message);
                _mixer = null;
                _output = null;
            }
        }

        public EcoAudioScheduler Scheduler { get { return _scheduler; } }

        private static byte[] BuildPttClickWav()
        {
            const int rate = 48000;
            int samples = rate * 25 / 1000; // 25 ms
            using (MemoryStream ms = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.ASCII, true))
                {
                    int dataBytes = samples * 2;
                    w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                    w.Write(36 + dataBytes);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                    w.Write(16); w.Write((short)1); w.Write((short)1);
                    w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                    w.Write(dataBytes);
                    for (int i = 0; i < samples; i++)
                    {
                        double t = (double)i / rate;
                        double env = Math.Min(1.0, Math.Min(i / 48.0, (samples - 1 - i) / 96.0));
                        double sample = 0.35 * env * Math.Sin(2.0 * Math.PI * 1250.0 * t);
                        w.Write((short)(sample * 32767.0));
                    }
                }
                return ms.ToArray();
            }
        }

        /// <summary>Queues a WAV cue. The real provider starts on the next Tick() (main thread).</summary>
        public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs = 1200, bool pttClick = false)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(path)) return false;
            if (!File.Exists(path)) { _scheduler.MarkMissing(id); return false; }
            if (_mixer == null || _output == null) return false;
            lock (_sync)
            {
                _pendingPaths[id] = path;
                if (pttClick && (bus == EcoAudioBus.Dispatch || bus == EcoAudioBus.Critical)) _scheduler.MarkPttClick(id);
                return _scheduler.Enqueue(id, bus, durationHintMs, ttlMs, DateTime.UtcNow);
            }
        }

        /// <summary>Queues a 3D-scene cue with distance attenuation and stereo pan from the listener forward.</summary>
        public bool PlayCue3D(string id, string path, EcoVector3 source, EcoVector3 listener, EcoVector3 forward, float maxDistance, int ttlMs, int durationHintMs = 1200)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(path)) return false;
            if (!File.Exists(path)) { _scheduler.MarkMissing(id); return false; }
            if (_mixer == null || _output == null) return false;
            AudioSpatialResult spatial = AudioSpatial.Compute3D(source, listener, forward, maxDistance);
            if (spatial.Gain <= 0.001f) return false;
            lock (_sync)
            {
                if (!_scheduler.Enqueue(id, EcoAudioBus.Scene3D, durationHintMs, ttlMs, DateTime.UtcNow)) return false;
                _pendingPaths[id] = path;
                _pending3D[id] = spatial;
                return true;
            }
        }

        private static void GetDsp(EcoAudioBus bus, out int low, out int high)
        {
            if (bus == EcoAudioBus.Dispatch) { low = 300; high = 3400; return; }
            if (bus == EcoAudioBus.Critical) { low = 280; high = 3100; return; }
            if (bus == EcoAudioBus.Ambient) { low = 350; high = 3600; return; }
            low = 0; high = 0;
        }

        private void StartProviderLocked(AudioCueStart start, DateTime nowUtc)
        {
            string path;
            if (!_pendingPaths.TryGetValue(start.Id, out path) || string.IsNullOrWhiteSpace(path))
                path = Path.Combine(_audioDirectory, start.Id + ".wav");
            if (!File.Exists(path))
            {
                _pendingPaths.Remove(start.Id);
                _scheduler.MarkMissing(start.Id);
                _scheduler.OnEnded(start.Bus, nowUtc);
                return;
            }
            WaveFileReader reader = null;
            WaveFileReader clickReader = null;
            try
            {
                reader = new WaveFileReader(path);
                ISampleProvider sp = reader.ToSampleProvider();
                int sourceChannels = reader.WaveFormat.Channels;
                int sourceRate = reader.WaveFormat.SampleRate;
                AudioSpatialResult spatial = new AudioSpatialResult();
                bool spatial3D = false;
                if (start.Bus == EcoAudioBus.Scene3D)
                {
                    spatial3D = _pending3D.TryGetValue(start.Id, out spatial);
                    if (spatial3D)
                    {
                        if (sourceChannels == 2) sp = new StereoToMonoSampleProvider(sp);
                        else if (sourceChannels != 1) sp = new StereoToMonoSampleProvider(new MonoToStereoSampleProvider(sp));
                        PanningSampleProvider pan = new PanningSampleProvider(sp);
                        pan.Pan = spatial.Pan;
                        sp = pan;
                    }
                    else if (sourceChannels == 1) sp = new MonoToStereoSampleProvider(sp);
                }
                else if (sourceChannels == 1)
                {
                    sp = new MonoToStereoSampleProvider(sp);
                }
                if (sourceRate != 48000) sp = new WdlResamplingSampleProvider(sp, 48000);
                bool pttClick = _scheduler.ConsumePttClick(start.Id);
                if (pttClick)
                {
                    clickReader = new WaveFileReader(new MemoryStream(_pttClickWav));
                    ISampleProvider click = new MonoToStereoSampleProvider(clickReader.ToSampleProvider());
                    sp = new PrefixSampleProvider(click, sp);
                }
                int low, high;
                GetDsp(start.Bus, out low, out high);
                if (low > 0 && high > low) sp = new DspSampleProvider(sp, low, high);
                VolumeSampleProvider volume = new VolumeSampleProvider(sp);
                float spatialGain = spatial3D ? spatial.Gain : 1f;
                volume.Volume = spatialGain * _scheduler.GetBusGain(start.Bus);
                CueProvider cue = new CueProvider(volume, _format, start.Bus, start.Id, _endedQueue);
                CueEntry entry = new CueEntry { Provider = cue, Volume = volume, Bus = start.Bus, Id = start.Id, SpatialGain = spatialGain };
                entry.Readers.Add(reader);
                if (clickReader != null) entry.Readers.Add(clickReader);
                _playing[cue] = entry;
                _pending3D.Remove(start.Id);
                reader = null;
                clickReader = null; // owned by CueEntry now
                _mixer.AddMixerInput(cue);
            }
            catch (Exception ex)
            {
                if (reader != null) { try { reader.Dispose(); } catch { } }
                if (clickReader != null) { try { clickReader.Dispose(); } catch { } }
                _pending3D.Remove(start.Id);
                _pendingPaths.Remove(start.Id);
                if (_log != null) _log("EcoAudioMixer: no se pudo iniciar " + start.Id + ": " + ex.Message);
                _scheduler.OnEnded(start.Bus, nowUtc);
            }
        }

        private void DisposeEntryLocked(CueEntry entry)
        {
            for (int i = 0; i < entry.Readers.Count; i++) { try { entry.Readers[i].Dispose(); } catch { } }
            _pending3D.Remove(entry.Id);
            _pendingPaths.Remove(entry.Id);
        }

        /// <summary>Main-thread housekeeping: drains ended cues, disposes readers, starts promoted cues, updates gains/pause.</summary>
        public void Tick()
        {
            if (_disposed) return;
            DateTime now = DateTime.UtcNow;
            lock (_sync)
            {
                if (_disposed) return;
                CueProvider ended;
                while (_endedQueue.TryDequeue(out ended))
                {
                    CueEntry entry;
                    if (!_playing.TryGetValue(ended, out entry)) continue;
                    _playing.Remove(ended);
                    DisposeEntryLocked(entry);
                    if (string.Equals(_scheduler.ActiveCueId(entry.Bus), entry.Id, StringComparison.OrdinalIgnoreCase))
                        _scheduler.OnEnded(entry.Bus, now);
                }
                if (_output == null) return;
                bool paused = false;
                try { paused = LspdfrBridge.Game != null && LspdfrBridge.Game.IsPaused; } catch { }
                _scheduler.Paused = paused;
                if (paused != _pausedOutput)
                {
                    try { if (paused) _output.Pause(); else _output.Play(); } catch { }
                    _pausedOutput = paused;
                }
                List<AudioCueStart> starts = _scheduler.Tick(now);
                for (int i = 0; i < starts.Count; i++) StartProviderLocked(starts[i], now);
                foreach (KeyValuePair<CueProvider, CueEntry> pair in _playing)
                {
                    CueEntry entry = pair.Value;
                    entry.Volume.Volume = entry.SpatialGain * _scheduler.GetBusGain(entry.Bus);
                }
            }
        }

        public void Dispose()
        {
            WaveOutEvent output;
            List<CueEntry> entries;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                output = _output;
                _output = null;
                _mixer = null;
                entries = new List<CueEntry>(_playing.Values);
                _playing.Clear();
                _pending3D.Clear();
                _pendingPaths.Clear();
            }
            // Stop/dispose outside any lock the audio callback can wait for.
            try { if (output != null) { output.Stop(); output.Dispose(); } } catch { }
            for (int i = 0; i < entries.Count; i++)
                for (int j = 0; j < entries[i].Readers.Count; j++) { try { entries[i].Readers[j].Dispose(); } catch { } }
            CueProvider ignored;
            while (_endedQueue.TryDequeue(out ignored)) { }
        }
    }
}
