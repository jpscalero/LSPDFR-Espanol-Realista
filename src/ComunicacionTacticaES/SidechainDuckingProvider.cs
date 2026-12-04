using System;
using System.Collections.Generic;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ComunicacionTacticaES
{
    /// <summary>
    /// Envoltorio rastreable lock-free sobre ISampleProvider compatible con MixingSampleProvider de NAudio 2.2.1:
    /// detecta EOF tanto cuando Read == 0 como ante lecturas parciales (read &lt; count), momento en que
    /// MixingSampleProvider retira el input automáticamente y no vuelve a llamar a Read().
    /// </summary>
    internal sealed class MultiChannelToMonoSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _channels;
        private readonly WaveFormat _monoFormat;
        private float[] _scratch = new float[2048];

        public MultiChannelToMonoSampleProvider(ISampleProvider source)
        {
            _source = source;
            _channels = Math.Max(1, source.WaveFormat.Channels);
            _monoFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        }

        public WaveFormat WaveFormat { get { return _monoFormat; } }

        public int Read(float[] buffer, int offset, int count)
        {
            if (count <= 0) return 0;
            int needed = count * _channels;
            if (_scratch.Length < needed)
            {
                _scratch = new float[needed];
            }
            int read = _source.Read(_scratch, 0, needed);
            int frames = read / _channels;
            float inv = 1.0f / (float)_channels;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0.0f;
                int baseIdx = f * _channels;
                for (int ch = 0; ch < _channels; ch++)
                {
                    sum += _scratch[baseIdx + ch];
                }
                buffer[offset + f] = sum * inv;
            }
            return frames;
        }
    }

    internal sealed class TrackedInputProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly Action _onEndedLockFree;
        private int _endedFlag;

        public TrackedInputProvider(ISampleProvider source, Action onEndedLockFree)
        {
            _source = source;
            _onEndedLockFree = onEndedLockFree;
        }

        public WaveFormat WaveFormat
        {
            get { return _source.WaveFormat; }
        }

        public bool IsEnded
        {
            get { return Thread.VolatileRead(ref _endedFlag) != 0; }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int read;
            try
            {
                read = _source.Read(buffer, offset, count);
            }
            catch
            {
                MarkEnded();
                return 0;
            }
            if (read < count)
            {
                MarkEnded();
            }
            return read;
        }

        public void MarkEnded()
        {
            if (Interlocked.Exchange(ref _endedFlag, 1) == 0 && _onEndedLockFree != null)
            {
                try { _onEndedLockFree(); }
                catch { }
            }
        }
    }

    /// <summary>
    /// Mezclador continuo NAudio de doble bus (Background Low/Normal y Priority High/Critical)
    /// con atenuación sidechain suave de -7 dB en rampa de 75 ms cuando entra prioridad alta.
    /// Diseñado sin inversión de locks: el hilo de audio jamás adquiere _ctrlLock.
    /// </summary>
    internal sealed class SidechainDuckingProvider : ISampleProvider, IDisposable
    {
        public const int TargetSampleRate = 24000;
        public const float DuckAttenuationDb = -7.0f;
        public const float DuckRampMs = 75.0f;

        private readonly WaveFormat _waveFormat;
        private readonly MixingSampleProvider _bgMixer;
        private readonly MixingSampleProvider _priMixer;
        private readonly object _ctrlLock = new object();
        private readonly List<TrackedInputProvider> _trackedBg = new List<TrackedInputProvider>();
        private readonly List<TrackedInputProvider> _trackedPri = new List<TrackedInputProvider>();

        private int _activeBgCount;
        private int _activePriCount;

        private readonly float _targetDuckGain;
        private readonly float _gainStepPerSample;
        private volatile float _currentGain = 1.0f;

        private float[] _bgBuffer = new float[4096];
        private float[] _priBuffer = new float[4096];

        public SidechainDuckingProvider()
            : this(TargetSampleRate, DuckAttenuationDb, DuckRampMs)
        {
        }

        public SidechainDuckingProvider(int sampleRate, float attenuationDb, float rampMs)
        {
            _waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
            _bgMixer = new MixingSampleProvider(_waveFormat);
            _bgMixer.ReadFully = true;
            _priMixer = new MixingSampleProvider(_waveFormat);
            _priMixer.ReadFully = true;

            _targetDuckGain = (float)Math.Pow(10.0, (double)attenuationDb / 20.0);
            if (_targetDuckGain < 0.05f) _targetDuckGain = 0.05f;
            if (_targetDuckGain > 1.0f) _targetDuckGain = 1.0f;

            float rampSamples = (rampMs / 1000.0f) * (float)sampleRate;
            if (rampSamples < 1.0f) rampSamples = 1.0f;
            _gainStepPerSample = (1.0f - _targetDuckGain) / rampSamples;
        }

        public WaveFormat WaveFormat
        {
            get { return _waveFormat; }
        }

        public float TargetDuckGain
        {
            get { return _targetDuckGain; }
        }

        public float CurrentDuckGain
        {
            get { return _currentGain; }
        }

        public int ActiveBackgroundCount
        {
            get
            {
                int n = Thread.VolatileRead(ref _activeBgCount);
                return n < 0 ? 0 : n;
            }
        }

        public int ActivePriorityCount
        {
            get
            {
                int n = Thread.VolatileRead(ref _activePriCount);
                return n < 0 ? 0 : n;
            }
        }

        public static ISampleProvider EnsureMono24k(ISampleProvider source, int targetRate)
        {
            if (source == null) return null;
            ISampleProvider cur = source;
            if (cur.WaveFormat.Channels == 2)
            {
                cur = new StereoToMonoSampleProvider(cur);
            }
            else if (cur.WaveFormat.Channels > 2)
            {
                cur = new MultiChannelToMonoSampleProvider(cur);
            }
            if (cur.WaveFormat.SampleRate != targetRate)
            {
                cur = new WdlResamplingSampleProvider(cur, targetRate);
            }
            return cur;
        }

        private static void PruneEndedLocked(List<TrackedInputProvider> list)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].IsEnded)
                {
                    list.RemoveAt(i);
                }
            }
        }

        public TrackedInputProvider AddBackgroundInput(ISampleProvider source)
        {
            ISampleProvider normalized = EnsureMono24k(source, _waveFormat.SampleRate);
            if (normalized == null) return null;

            TrackedInputProvider tracked = new TrackedInputProvider(normalized, delegate
            {
                Interlocked.Decrement(ref _activeBgCount);
            });

            lock (_ctrlLock)
            {
                PruneEndedLocked(_trackedBg);
                _trackedBg.Add(tracked);
                Interlocked.Increment(ref _activeBgCount);
                _bgMixer.AddMixerInput(tracked);
            }
            return tracked;
        }

        public TrackedInputProvider AddPriorityInput(ISampleProvider source)
        {
            ISampleProvider normalized = EnsureMono24k(source, _waveFormat.SampleRate);
            if (normalized == null) return null;

            TrackedInputProvider tracked = new TrackedInputProvider(normalized, delegate
            {
                Interlocked.Decrement(ref _activePriCount);
            });

            lock (_ctrlLock)
            {
                PruneEndedLocked(_trackedPri);
                _trackedPri.Add(tracked);
                Interlocked.Increment(ref _activePriCount);
                _priMixer.AddMixerInput(tracked);
            }
            return tracked;
        }

        public void RemoveInput(TrackedInputProvider tracked, bool isPriority)
        {
            if (tracked == null) return;
            lock (_ctrlLock)
            {
                if (isPriority)
                {
                    _priMixer.RemoveMixerInput(tracked);
                    _trackedPri.Remove(tracked);
                }
                else
                {
                    _bgMixer.RemoveMixerInput(tracked);
                    _trackedBg.Remove(tracked);
                }
            }
            tracked.MarkEnded();
        }

        public void ClearAllInputs()
        {
            lock (_ctrlLock)
            {
                for (int i = _trackedBg.Count - 1; i >= 0; i--)
                {
                    TrackedInputProvider t = _trackedBg[i];
                    _bgMixer.RemoveMixerInput(t);
                    t.MarkEnded();
                }
                for (int i = _trackedPri.Count - 1; i >= 0; i--)
                {
                    TrackedInputProvider t = _trackedPri[i];
                    _priMixer.RemoveMixerInput(t);
                    t.MarkEnded();
                }
                _trackedBg.Clear();
                _trackedPri.Clear();
            }
        }

        private void EnsureScratchCapacity(int count)
        {
            if (_bgBuffer.Length < count)
            {
                _bgBuffer = new float[count];
            }
            if (_priBuffer.Length < count)
            {
                _priBuffer = new float[count];
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            if (count <= 0) return 0;

            try
            {
                EnsureScratchCapacity(count);

                int bgRead = _bgMixer.Read(_bgBuffer, 0, count);
                int priRead = _priMixer.Read(_priBuffer, 0, count);

                bool hasPriSignal = Thread.VolatileRead(ref _activePriCount) > 0;
                if (!hasPriSignal)
                {
                    for (int i = 0; i < priRead; i++)
                    {
                        if (_priBuffer[i] > 0.0002f || _priBuffer[i] < -0.0002f)
                        {
                            hasPriSignal = true;
                            break;
                        }
                    }
                }

                float gain = _currentGain;
                float target = hasPriSignal ? _targetDuckGain : 1.0f;
                float step = _gainStepPerSample;

                for (int i = 0; i < count; i++)
                {
                    if (gain > target)
                    {
                        gain -= step;
                        if (gain < target) gain = target;
                    }
                    else if (gain < target)
                    {
                        gain += step;
                        if (gain > target) gain = target;
                    }

                    float bgSample = i < bgRead ? _bgBuffer[i] * gain : 0.0f;
                    float priSample = i < priRead ? _priBuffer[i] : 0.0f;
                    float mixed = bgSample + priSample;
                    if (float.IsNaN(mixed) || float.IsInfinity(mixed)) mixed = 0.0f;
                    else if (mixed > 0.98f) mixed = 0.98f;
                    else if (mixed < -0.98f) mixed = -0.98f;
                    buffer[offset + i] = mixed;
                }

                _currentGain = gain;
                return count;
            }
            catch
            {
                for (int i = 0; i < count; i++)
                {
                    buffer[offset + i] = 0.0f;
                }
                return count;
            }
        }

        public void Dispose()
        {
            ClearAllInputs();
        }
    }
}
