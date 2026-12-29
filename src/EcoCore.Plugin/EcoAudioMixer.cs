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
                    float v = buffer[index], a = Math.Abs(v);
                    if (a > .72f) buffer[index] = Math.Sign(v) * (.72f + .27f * (a - .72f) / (.27f + a - .72f));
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
            private int _cancelled;

            public CueProvider(ISampleProvider inner, WaveFormat format, EcoAudioBus bus, string id, ConcurrentQueue<CueProvider> endedQueue)
            {
                _inner = inner; WaveFormat = format; Bus = bus; Id = id; _endedQueue = endedQueue;
            }

            public WaveFormat WaveFormat { get; private set; }
            public EcoAudioBus Bus { get; private set; }
            public string Id { get; private set; }

            /// <summary>Barge-in: the audio thread stops reading this cue on its next callback.</summary>
            public void Cancel() { Interlocked.Exchange(ref _cancelled, 1); }
            public bool IsEnded { get { return Volatile.Read(ref _endedFlag) != 0; } }

            public int Read(float[] buffer, int offset, int count)
            {
                if (Volatile.Read(ref _cancelled) != 0)
                {
                    if (Interlocked.Exchange(ref _endedFlag, 1) == 0) _endedQueue.Enqueue(this);
                    return 0;
                }
                int read = _inner.Read(buffer, offset, count);
                if (read == 0 && Interlocked.Exchange(ref _endedFlag, 1) == 0)
                    _endedQueue.Enqueue(this); // lock-free; no I/O in the audio thread
                return read;
            }
        }

        /// <summary>Adds low-level background noise (air rotor or road ambience) under the whole cue.</summary>
        private sealed class NoiseMixSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _source;
            private readonly float _gain;
            private readonly bool _rotor;
            private uint _state;
            private float _lp;
            private long _sample;

            public NoiseMixSampleProvider(ISampleProvider source, float gainLinear, bool rotor, uint seed)
            {
                _source = source; _gain = gainLinear; _rotor = rotor; _state = seed | 1u; WaveFormat = source.WaveFormat;
            }

            public WaveFormat WaveFormat { get; private set; }

            public int Read(float[] buffer, int offset, int count)
            {
                int read = _source.Read(buffer, offset, count);
                int channels = WaveFormat.Channels;
                int rate = WaveFormat.SampleRate;
                for (int i = 0; i < read; i++)
                {
                    _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
                    float white = ((_state & 0xffff) / 32768f) - 1f;
                    // One-pole low-pass: rotor is low rumble (~120 Hz) with 11 Hz AM; road is wider (~600 Hz).
                    float coeff = _rotor ? 0.016f : 0.075f;
                    _lp += coeff * (white - _lp);
                    float noise = _lp * _gain;
                    if (_rotor && channels > 0)
                    {
                        int frame = (int)(_sample / channels);
                        noise *= 0.75f + 0.25f * (float)Math.Sin(2.0 * Math.PI * 11.0 * frame / rate);
                    }
                    buffer[offset + i] += noise;
                    _sample++;
                }
                return read;
            }
        }

        /// <summary>Appends a short squelch tail (band-limited white noise with exponential decay) after the cue.</summary>
        private sealed class AppendSquelchSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _source;
            private readonly int _tailSamples;
            private readonly float _gain;
            private int _written;
            private uint _state = 0x9e3779b9u;
            private float _hp, _lp;

            public AppendSquelchSampleProvider(ISampleProvider source, int squelchMs, float gain)
            {
                _source = source;
                _tailSamples = Math.Max(0, source.WaveFormat.SampleRate * Math.Max(0, squelchMs) / 1000) * Math.Max(1, source.WaveFormat.Channels);
                _gain = gain;
                WaveFormat = source.WaveFormat;
            }

            public WaveFormat WaveFormat { get; private set; }

            public int Read(float[] buffer, int offset, int count)
            {
                int read = _source.Read(buffer, offset, count);
                if (read > 0) return read;
                int channels = Math.Max(1, WaveFormat.Channels);
                int total = _tailSamples;
                if (_written >= total) return 0;
                int remaining = total - _written;
                int produce = Math.Min(remaining, count);
                int frames = Math.Max(1, total / channels);
                for (int i = 0; i < produce; i++)
                {
                    _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
                    float white = ((_state & 0xffff) / 32768f) - 1f;
                    // Simple band-pass 300..3200 Hz approximation (one-pole LP minus one-pole HP).
                    _lp += 0.38f * (white - _lp);
                    _hp += 0.04f * (_lp - _hp);
                    float band = _lp - _hp;
                    float t = (float)(_written / channels) / frames;
                    float env = (float)Math.Exp(-5.0 * t);
                    buffer[offset + i] = band * env * _gain;
                    _written++;
                }
                return produce;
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
        private readonly List<CueEntry> _stopping = new List<CueEntry>();
        private readonly Dictionary<string, AudioSpatialResult> _pending3D = new Dictionary<string, AudioSpatialResult>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _pendingPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _pendingDsp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float[]> _pendingSamples = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _pendingGain = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private int _preparing;
        private readonly string _audioDirectory;
        private readonly Action<string> _log;
        private readonly WaveFormat _format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        private readonly byte[] _pttClickWav, _streetClickWav;
        private volatile bool _ambienceEnabled = true, _wet, _night, _enRoute;
        private WaveOutEvent _output;
        private MixingSampleProvider _mixer;
        private bool _pausedOutput;
        private bool _disposed;

        public EcoAudioMixer(string audioDirectory, Action<string> log)
        {
            _audioDirectory = audioDirectory;
            _log = log;
            _pttClickWav = BuildPttClickWav(false);
            _streetClickWav = BuildPttClickWav(true);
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

        public void SetEnvironment(bool enabled, bool wet, bool night, bool enRoute)
        { _ambienceEnabled = enabled; _wet = wet; _night = night; _enRoute = enRoute; }

        private static byte[] BuildPttClickWav(bool street)
        {
            const int rate = 48000;
            int samples = rate * (street ? 26 : 18) / 1000;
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
                    int split1 = rate * 10 / 1000;
                    int split2 = rate * 13 / 1000;
                    for (int i = 0; i < samples; i++)
                    {
                        double t = (double)i / rate;
                        double sample;
                        if (street)
                        {
                            // Crisp dual-tone TETRA / SIRDEE radio key-up chirp.
                            if (i < split1)
                            {
                                double env = Math.Min(1.0, Math.Min(i / 32.0, (split1 - 1 - i) / 32.0));
                                sample = 0.36 * env * Math.Sin(2.0 * Math.PI * 1320.0 * t);
                            }
                            else if (i < split2)
                            {
                                sample = 0.0;
                            }
                            else
                            {
                                int segLen = samples - split2;
                                int pos = i - split2;
                                double env = Math.Min(1.0, Math.Min(pos / 32.0, (segLen - 1 - pos) / 48.0));
                                sample = 0.40 * env * Math.Sin(2.0 * Math.PI * 1980.0 * t);
                            }
                        }
                        else
                        {
                            double env = Math.Min(1.0, Math.Min(i / 48.0, (samples - 1 - i) / 72.0));
                            sample = 0.24 * env * Math.Sin(2.0 * Math.PI * 1120.0 * t);
                        }
                        w.Write((short)(Math.Max(-1.0, Math.Min(1.0, sample)) * 32767.0));
                    }
                }
                return ms.ToArray();
            }
        }

        /// <summary>Queues a WAV cue. The real provider starts on the next Tick() (main thread).</summary>
        public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs = 1200, bool pttClick = false)
        {
            return PlayCue(id, path, bus, ttlMs, durationHintMs, pttClick, null);
        }

        /// <summary>Queues a WAV cue with an explicit DSP profile (radio_room, police_vhf, police_air, fire_vhf, ems_vhf, telephone_*).</summary>
        public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick, string dspProfile)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(path)) return false;
            if (!File.Exists(path)) { _scheduler.MarkMissing(id); return false; }
            if (_mixer == null || _output == null) return false;
            lock (_sync)
            {
                _pendingPaths[id] = path;
                if (!string.IsNullOrWhiteSpace(dspProfile)) _pendingDsp[id] = dspProfile;
                else _pendingDsp.Remove(id);
                bool telephone = dspProfile != null && dspProfile.StartsWith("telephone_", StringComparison.OrdinalIgnoreCase);
                if (!telephone && pttClick && (bus == EcoAudioBus.Dispatch || bus == EcoAudioBus.Critical)) _scheduler.MarkPttClick(id);
                bool accepted = _scheduler.Enqueue(id, bus, durationHintMs, ttlMs, DateTime.UtcNow);
                if (accepted && (bus == EcoAudioBus.Dispatch || bus == EcoAudioBus.Critical)) StopBus(EcoAudioBus.Ambient);
                return accepted;
            }
        }

        public bool PlaySequence(string id, string[] paths, EcoAudioBus bus, int ttlMs, int durationHintMs,
            string dspProfile, float gain, int crossfadeMs)
        {
            if (string.IsNullOrWhiteSpace(id) || paths == null || paths.Length == 0 || paths.Length > 64 || ttlMs <= 0) return false;
            if (bus==EcoAudioBus.Dispatch || bus==EcoAudioBus.Critical) StopBus(EcoAudioBus.Ambient);
            if (Interlocked.Increment(ref _preparing) > 4) { Interlocked.Decrement(ref _preparing); return false; }
            string[] copy = (string[])paths.Clone();
            DateTime expires = DateTime.UtcNow.AddMilliseconds(ttlMs);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    float[] samples = EcoSpeechComposer.Prepare(copy, crossfadeMs);
                    lock (_sync)
                    {
                        if (_disposed || _mixer == null || DateTime.UtcNow >= expires) return;
                        if (bus == EcoAudioBus.Ambient && (_scheduler.IsBusActive(EcoAudioBus.Critical) || _scheduler.IsBusActive(EcoAudioBus.Dispatch))) return;
                        int duration = (int)(samples.Length * 1000L / (EcoSpeechComposer.Rate * 2));
                        if (!_scheduler.Enqueue(id, bus, duration, ttlMs, DateTime.UtcNow)) return;
                        bool streetProfile = RadioAcoustics.IsStreet(dspProfile);
                        if (!RadioAcoustics.IsTelephone(dspProfile) && (bus == EcoAudioBus.Dispatch || bus == EcoAudioBus.Critical || streetProfile))
                            _scheduler.MarkPttClick(id);
                        _pendingSamples[id] = samples;
                        _pendingGain[id] = Math.Max(0f, Math.Min(1f, gain));
                        _pendingDsp[id] = dspProfile ?? string.Empty;
                        if (bus == EcoAudioBus.Dispatch || bus == EcoAudioBus.Critical) StopBus(EcoAudioBus.Ambient);
                    }
                }
                catch (Exception ex) { if (_log != null) _log("EcoAudioMixer: secuencia: " + ex.Message); }
                finally { Interlocked.Decrement(ref _preparing); }
            });
            return true;
        }

        /// <summary>Stops every active and queued cue of a bus immediately (Critical barge-in).</summary>
        public void StopBus(EcoAudioBus bus)
        {
            lock (_sync)
            {
                _scheduler.StopBus(bus);
                List<CueProvider> cancelled = new List<CueProvider>();
                foreach (KeyValuePair<CueProvider, CueEntry> pair in _playing)
                {
                    if (pair.Value.Bus != bus) continue;
                    cancelled.Add(pair.Key);
                }
                for (int i = 0; i < cancelled.Count; i++)
                {
                    CueEntry entry;
                    if (!_playing.TryGetValue(cancelled[i], out entry)) continue;
                    _playing.Remove(cancelled[i]);
                    cancelled[i].Cancel();
                    // Readers are disposed in Tick once the audio thread acknowledged the cancel (no race).
                    _stopping.Add(entry);
                }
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

        private static void GetDspForProfile(string profile, EcoAudioBus bus, out int low, out int high)
        {
            if (string.IsNullOrWhiteSpace(profile)) { GetDsp(bus, out low, out high); return; }
            if (profile == "police_vhf") { low = 300; high = 3200; return; }
            if (profile == "police_air") { low = 300; high = 3000; return; }
            if (profile == "fire_vhf") { low = 280; high = 3100; return; }
            if (profile == "ems_vhf") { low = 320; high = 3400; return; }
            if (profile == "radio_room" || profile == "police_room") { low = 350; high = 3600; return; }
            if (profile == "telephone_internal" || profile == "telephone_commercial") { low = 300; high = 3400; return; }
            GetDsp(bus, out low, out high);
        }

        private void StartProviderLocked(AudioCueStart start, DateTime nowUtc)
        {
            string path;
            float[] prepared;
            bool hasSamples = _pendingSamples.TryGetValue(start.Id, out prepared);
            if (!_pendingPaths.TryGetValue(start.Id, out path) || string.IsNullOrWhiteSpace(path))
                path = Path.Combine(_audioDirectory, start.Id + ".wav");
            if (!hasSamples && !File.Exists(path))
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
                if (!hasSamples) reader = new WaveFileReader(path);
                ISampleProvider sp = hasSamples ? (ISampleProvider)new EcoSpeechComposer.Samples(prepared) : reader.ToSampleProvider();
                int sourceChannels = sp.WaveFormat.Channels;
                int sourceRate = sp.WaveFormat.SampleRate;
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
                string dspProfile;
                _pendingDsp.TryGetValue(start.Id, out dspProfile);
                bool isVhf = RadioAcoustics.IsStreet(dspProfile);
                bool requestedClick = _scheduler.ConsumePttClick(start.Id);
                bool pttClick = RadioAcoustics.HasClick(dspProfile, requestedClick, start.Bus)
                    || (start.Bus == EcoAudioBus.Ambient && isVhf && requestedClick);
                if (pttClick)
                {
                    bool street = RadioAcoustics.IsStreet(dspProfile);
                    clickReader = new WaveFileReader(new MemoryStream(street ? _streetClickWav : _pttClickWav));
                    ISampleProvider click = new MonoToStereoSampleProvider(clickReader.ToSampleProvider());
                    sp = new PrefixSampleProvider(click, sp);
                }
                if (_ambienceEnabled && dspProfile == "police_air") sp = new NoiseMixSampleProvider(sp, .10f, true, 0x1234u);
                else if (_ambienceEnabled && isVhf && (_enRoute || _wet || _night))
                    sp = new NoiseMixSampleProvider(sp, _wet ? .12f : .09f, false, 0x5678u);
                if (isVhf)
                {
                    int squelchMs = 40 + (start.Id.GetHashCode() & 0x7fffffff) % 26;
                    sp = new AppendSquelchSampleProvider(sp, squelchMs, 0.05f);
                }
                int low, high;
                GetDspForProfile(dspProfile, start.Bus, out low, out high);
                if (low > 0 && high > low) sp = new DspSampleProvider(sp, low, high);
                VolumeSampleProvider volume = new VolumeSampleProvider(sp);
                float clipGain;
                if (!_pendingGain.TryGetValue(start.Id, out clipGain)) clipGain = 1f;
                float spatialGain = (spatial3D ? spatial.Gain : 1f) * clipGain;
                volume.Volume = spatialGain * _scheduler.GetBusGain(start.Bus);
                CueProvider cue = new CueProvider(volume, _format, start.Bus, start.Id, _endedQueue);
                CueEntry entry = new CueEntry { Provider = cue, Volume = volume, Bus = start.Bus, Id = start.Id, SpatialGain = spatialGain };
                if (reader != null) entry.Readers.Add(reader);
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
            _pendingDsp.Remove(entry.Id);
            _pendingSamples.Remove(entry.Id);
            _pendingGain.Remove(entry.Id);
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
                for (int i = _stopping.Count - 1; i >= 0; i--)
                {
                    CueEntry stopping = _stopping[i];
                    if (!stopping.Provider.IsEnded) continue;
                    DisposeEntryLocked(stopping);
                    _stopping.RemoveAt(i);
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
                entries.AddRange(_stopping);
                _playing.Clear();
                _stopping.Clear();
                _pending3D.Clear();
                _pendingPaths.Clear();
                _pendingSamples.Clear();
                _pendingGain.Clear();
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
