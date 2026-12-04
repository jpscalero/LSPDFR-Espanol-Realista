using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Rage;

namespace ComunicacionTacticaES
{
    internal enum RadioPriority
    {
        Low = 0,
        Normal = 1,
        High = 2,
        Critical = 3
    }

    /// <summary>
    /// Cache de duraciones de WAV. La duracion se calcula al construir el AudioSegment (hilo de juego),
    /// nunca dentro de Read() en el hilo de audio.
    /// </summary>
    internal static class AudioDurationCache
    {
        private static readonly Dictionary<string, int> _durations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _lock = new object();

        public static int GetMs(string wavPath)
        {
            if (string.IsNullOrEmpty(wavPath)) return 0;
            lock (_lock)
            {
                int cached;
                if (_durations.TryGetValue(wavPath, out cached)) return cached;
            }
            int ms = 0;
            try
            {
                if (File.Exists(wavPath))
                {
                    using (WaveFileReader reader = new WaveFileReader(wavPath))
                    {
                        ms = (int)Math.Ceiling(reader.TotalTime.TotalMilliseconds);
                    }
                }
            }
            catch
            {
                ms = 0;
            }
            lock (_lock)
            {
                _durations[wavPath] = ms;
            }
            return ms;
        }
    }

    internal sealed class AudioSegment
    {
        public string WavPath;
        public string Subtitle;
        public int GapAfterMs;
        public float VolumeMultiplier;
        public int DurationMs;

        public AudioSegment(string wavPath, string subtitle, int gapAfterMs, float volumeMultiplier)
        {
            WavPath = wavPath;
            Subtitle = subtitle;
            GapAfterMs = gapAfterMs;
            VolumeMultiplier = volumeMultiplier;
            DurationMs = AudioDurationCache.GetMs(wavPath);
        }
    }

    internal sealed class RadioTransmission
    {
        public RadioPriority Priority;
        public DateTime CreatedUtc;
        public DateTime NotBeforeUtc;
        public int StaleAfterSeconds;
        public bool BypassSelfCooldown { get; set; }
        public readonly List<AudioSegment> Segments = new List<AudioSegment>();

        public RadioTransmission(RadioPriority priority, int staleAfterSeconds)
        {
            Priority = priority;
            CreatedUtc = DateTime.UtcNow;
            NotBeforeUtc = CreatedUtc;
            StaleAfterSeconds = staleAfterSeconds;
        }

        public void DeferMs(int delayMs)
        {
            if (delayMs <= 0) return;
            DateTime target = CreatedUtc.AddMilliseconds(delayMs);
            if (target > NotBeforeUtc)
            {
                NotBeforeUtc = target;
            }
        }

        public void Add(string wavPath, string subtitle, int gapAfterMs, float volumeMultiplier)
        {
            if (!string.IsNullOrEmpty(wavPath) && File.Exists(wavPath))
            {
                Segments.Add(new AudioSegment(wavPath, subtitle, gapAfterMs, volumeMultiplier));
            }
        }
    }

    internal sealed class SubtitleCue
    {
        public string Text;
        public int DurationMs;

        public SubtitleCue(string text, int durationMs)
        {
            Text = text;
            DurationMs = durationMs;
        }
    }

    /// <summary>
    /// Reproduce un grupo contiguo de segmentos dentro del mezclador continuo usando WaveFileReader
    /// (100% contenido en NAudio.Core sin requerir NAudio.Wasapi) y pausas exactas por muestra.
    /// Garantiza cierre limpio ante lecturas parciales (&lt; count) y seguridad ante Dispose concurrente.
    /// </summary>
    internal sealed class StitchedGroupSampleProvider : ISampleProvider, IDisposable
    {
        private readonly object _segLock = new object();
        private readonly List<AudioSegment> _segments;
        private readonly int _sampleRate;
        private readonly WaveFormat _waveFormat;
        private readonly Action<SubtitleCue> _onSubtitleCue;
        private readonly Action _onGroupFinished;
        private readonly Action<string> _onError;

        private int _index = -1;
        private WaveFileReader _currentReader;
        private ISampleProvider _currentSource;
        private float _currentGain = 1.0f;
        private int _silenceSamplesRemaining;
        private int _doneFlag;
        private volatile bool _disposed;

        public StitchedGroupSampleProvider(
            List<AudioSegment> segments,
            int sampleRate,
            Action<SubtitleCue> onSubtitleCue,
            Action onGroupFinished)
            : this(segments, sampleRate, onSubtitleCue, onGroupFinished, null)
        {
        }

        public StitchedGroupSampleProvider(
            List<AudioSegment> segments,
            int sampleRate,
            Action<SubtitleCue> onSubtitleCue,
            Action onGroupFinished,
            Action<string> onError)
        {
            _segments = segments ?? new List<AudioSegment>();
            _sampleRate = sampleRate;
            _waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
            _onSubtitleCue = onSubtitleCue;
            _onGroupFinished = onGroupFinished;
            _onError = onError;
        }

        private void ReportError(string msg)
        {
            if (_onError != null)
            {
                try { _onError(msg); }
                catch { }
            }
        }

        public WaveFormat WaveFormat
        {
            get { return _waveFormat; }
        }

        public bool IsFinished
        {
            get { return Thread.VolatileRead(ref _doneFlag) != 0; }
        }

        private void CloseCurrentReaderLocked()
        {
            if (_currentReader != null)
            {
                try { _currentReader.Dispose(); }
                catch { }
                _currentReader = null;
            }
            _currentSource = null;
        }

        private int ComputeRemainingSubtitleDurationMsLocked(int startSegmentIdx, int firstSegDurMs)
        {
            int totalMs = firstSegDurMs;
            if (startSegmentIdx < 0 || startSegmentIdx >= _segments.Count)
            {
                return Math.Max(2200, totalMs + 750);
            }
            AudioSegment first = _segments[startSegmentIdx];
            if (first != null && first.GapAfterMs > 0 && startSegmentIdx < _segments.Count - 1)
            {
                totalMs += first.GapAfterMs;
            }
            for (int i = startSegmentIdx + 1; i < _segments.Count; i++)
            {
                AudioSegment next = _segments[i];
                if (next == null) continue;
                // Si otro segmento trae su propio subtitulo explícito, detener acumulación aquí
                if (!string.IsNullOrEmpty(next.Subtitle))
                {
                    break;
                }
                if (next.DurationMs > 0)
                {
                    totalMs += next.DurationMs;
                }
                if (next.GapAfterMs > 0 && i < _segments.Count - 1)
                {
                    totalMs += next.GapAfterMs;
                }
            }
            int withMargin = totalMs + 750;
            if (withMargin < 2200) withMargin = 2200;
            if (withMargin > 12000) withMargin = 12000;
            return withMargin;
        }

        private bool HasExistingRemainingSegmentLocked(int startSegmentIdx)
        {
            for (int i = startSegmentIdx; i < _segments.Count; i++)
            {
                AudioSegment next = _segments[i];
                if (next != null && next.DurationMs > 0)
                {
                    return true;
                }
            }
            return false;
        }

        private bool AdvanceToNextSegmentLocked()
        {
            CloseCurrentReaderLocked();
            while (!_disposed)
            {
                _index++;
                if (_index >= _segments.Count)
                {
                    return false;
                }
                AudioSegment seg = _segments[_index];
                if (seg == null || seg.DurationMs <= 0)
                {
                    continue;
                }
                WaveFileReader localReader = null;
                try
                {
                    localReader = new WaveFileReader(seg.WavPath);
                    _currentReader = localReader;
                    int durMs = (int)Math.Ceiling(localReader.TotalTime.TotalMilliseconds);
                    if (durMs <= 0) durMs = 1800;

                    ISampleProvider sampleProv = WaveExtensionMethods.ToSampleProvider(localReader);
                    _currentSource = SidechainDuckingProvider.EnsureMono24k(sampleProv, _sampleRate);
                    float gain = seg.VolumeMultiplier;
                    if (float.IsNaN(gain) || float.IsInfinity(gain)) gain = 1.0f;
                    if (gain < 0.05f) gain = 0.05f;
                    if (gain > 1.35f) gain = 1.35f;
                    _currentGain = gain;

                    if (_onSubtitleCue != null && !string.IsNullOrEmpty(seg.Subtitle))
                    {
                        int subMs = ComputeRemainingSubtitleDurationMsLocked(_index, durMs);
                        _onSubtitleCue(new SubtitleCue(seg.Subtitle, subMs));
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    if (localReader != null && !object.ReferenceEquals(localReader, _currentReader))
                    {
                        try { localReader.Dispose(); }
                        catch { }
                    }
                    CloseCurrentReaderLocked();
                    ReportError("Error abriendo WAV " + seg.WavPath + ": " + ex.Message);
                }
            }
            return false;
        }

        private void MarkFinished()
        {
            if (Interlocked.Exchange(ref _doneFlag, 1) == 0 && _onGroupFinished != null)
            {
                try { _onGroupFinished(); }
                catch { }
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            if (_disposed || count <= 0 || IsFinished)
            {
                return 0;
            }

            bool finishedNow = false;
            int totalWritten = 0;

            lock (_segLock)
            {
                if (_disposed || IsFinished)
                {
                    return 0;
                }

                try
                {
                    while (totalWritten < count && !_disposed)
                    {
                        if (_silenceSamplesRemaining > 0)
                        {
                            int sil = Math.Min(_silenceSamplesRemaining, count - totalWritten);
                            for (int i = 0; i < sil; i++)
                            {
                                buffer[offset + totalWritten + i] = 0.0f;
                            }
                            _silenceSamplesRemaining -= sil;
                            totalWritten += sil;
                            continue;
                        }

                        if (_currentSource == null)
                        {
                            if (!AdvanceToNextSegmentLocked())
                            {
                                // Terminar inmediatamente aunque totalWritten < count,
                                // porque MixingSampleProvider expulsa cualquier fuente al leer < count.
                                CloseCurrentReaderLocked();
                                finishedNow = true;
                                break;
                            }
                        }

                        int needed = count - totalWritten;
                        int read = _currentSource.Read(buffer, offset + totalWritten, needed);
                        if (read > 0)
                        {
                            float g = _currentGain;
                            if (Math.Abs(g - 1.0f) > 0.001f)
                            {
                                for (int i = 0; i < read; i++)
                                {
                                    buffer[offset + totalWritten + i] *= g;
                                }
                            }
                            totalWritten += read;
                        }
                        if (read < needed)
                        {
                            AudioSegment finishedSeg = (_index >= 0 && _index < _segments.Count) ? _segments[_index] : null;
                            CloseCurrentReaderLocked();
                            if (finishedSeg != null && _index < _segments.Count - 1 && finishedSeg.GapAfterMs > 0 && HasExistingRemainingSegmentLocked(_index + 1))
                            {
                                _silenceSamplesRemaining = (int)Math.Round(((double)finishedSeg.GapAfterMs / 1000.0) * _sampleRate);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    CloseCurrentReaderLocked();
                    finishedNow = true;
                    ReportError("Error en flujo PCM: " + ex.Message);
                }
            }

            if (finishedNow)
            {
                MarkFinished();
            }
            return totalWritten;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_segLock)
            {
                CloseCurrentReaderLocked();
            }
            MarkFinished();
        }
    }

    internal sealed class LanePlaybackState
    {
        public RadioTransmission Transmission;
        public List<List<AudioSegment>> TurnGroups;
        public List<int> InterTurnGapsMs;
        public int CurrentTurnIndex;
        public bool IsPriorityLane;
        public StitchedGroupSampleProvider ActiveGroup;
        public TrackedInputProvider MixerToken;
        public bool WaitingInterTurnGap;
        public DateTime TurnFinishedUtc;
    }

    /// <summary>
    /// Cola de prioridad global sobre grafo persistente NAudio (MixingSampleProvider + SidechainDuckingProvider),
    /// manteniendo 0 reconexiones de WaveOutEvent entre transmisiones y cesión limpia ante LSPDFR.
    /// </summary>
    internal sealed class AudioQueueManager : IDisposable
    {
        private const int TurnGapSplitThresholdMs = 250;

        private readonly object _queueLock = new object();
        private readonly List<RadioTransmission> _queue = new List<RadioTransmission>();
        private readonly object _mixerLock = new object();
        private readonly object _subtitleLock = new object();
        private readonly Queue<SubtitleCue> _subtitleQueue = new Queue<SubtitleCue>();

        private readonly Func<bool> _isExternalAudioBusy;
        private readonly Func<bool> _shouldShowSubtitles;
        private readonly Func<float> _getMasterVolume;
        private readonly Func<int> _getExternalCooldownMs;

        private volatile SidechainDuckingProvider _duckingMixer;
        private volatile VolumeSampleProvider _masterVolumeProvider;
        private volatile WaveOutEvent _persistentWaveOut;
        private int _waveOutInitCount;
        private volatile bool _waveOutOpen;
        private volatile bool _mutedByUser;
        private volatile bool _clearRequested;
        private volatile bool _disposed;

        private volatile LanePlaybackState _bgLane;
        private volatile LanePlaybackState _priLane;
        private DateTime _lastBgEndUtc = DateTime.MinValue;
        private DateTime _lastPriEndUtc = DateTime.MinValue;
        private DateTime _extBusySinceUtc = DateTime.MinValue;
        private long _lastExternalBusyTicks = 0;
        private long _transmissionsPlayed = 0;
        private long _yieldedCount = 0;

        public AudioQueueManager(
            Func<bool> isExternalAudioBusy,
            Func<bool> shouldShowSubtitles,
            Func<float> getMasterVolume)
            : this(isExternalAudioBusy, shouldShowSubtitles, getMasterVolume, delegate { return 1600; })
        {
        }

        public AudioQueueManager(
            Func<bool> isExternalAudioBusy,
            Func<bool> shouldShowSubtitles,
            Func<float> getMasterVolume,
            Func<int> getExternalCooldownMs)
        {
            _isExternalAudioBusy = isExternalAudioBusy;
            _shouldShowSubtitles = shouldShowSubtitles;
            _getMasterVolume = getMasterVolume;
            _getExternalCooldownMs = getExternalCooldownMs != null ? getExternalCooldownMs : delegate { return 1600; };
        }

        public bool IsDisposed { get { return _disposed; } }
        public bool WaveOutDeviceOpen { get { return _waveOutOpen; } }
        public int WaveOutReconnections { get { return _waveOutInitCount > 1 ? (_waveOutInitCount - 1) : 0; } }
        public float CurrentDuckGain { get { SidechainDuckingProvider m = _duckingMixer; return m != null ? m.CurrentDuckGain : 1.0f; } }
        public int ActiveBackgroundCount { get { SidechainDuckingProvider m = _duckingMixer; return m != null ? m.ActiveBackgroundCount : 0; } }
        public int ActivePriorityCount { get { SidechainDuckingProvider m = _duckingMixer; return m != null ? m.ActivePriorityCount : 0; } }
        public long TransmissionsPlayed { get { return Interlocked.Read(ref _transmissionsPlayed); } }
        public long YieldedToLspdfR { get { return Interlocked.Read(ref _yieldedCount); } }

        public bool MutedByUser
        {
            get { return _mutedByUser; }
            set
            {
                _mutedByUser = value;
                SyncMasterVolume();
                if (value)
                {
                    ClearAllPending();
                }
            }
        }

        public void ClearAllPending()
        {
            lock (_queueLock)
            {
                _queue.Clear();
            }
            lock (_subtitleLock)
            {
                _subtitleQueue.Clear();
            }
            _clearRequested = true;
            lock (_mixerLock)
            {
                ClearActiveLanes(false, true);
            }
        }

        public int QueuePendingCount
        {
            get
            {
                lock (_queueLock) { return _queue.Count; }
            }
        }

        public bool HasPendingOrPlaying
        {
            get
            {
                if (_bgLane != null || _priLane != null) return true;
                SidechainDuckingProvider mixer = _duckingMixer;
                if (mixer != null && (mixer.ActiveBackgroundCount > 0 || mixer.ActivePriorityCount > 0))
                {
                    return true;
                }
                lock (_queueLock)
                {
                    return _queue.Count > 0;
                }
            }
        }

        public bool IsExternalBusyOrCoolingDown
        {
            get { return CheckExternalBusyOrCoolingDown(DateTime.UtcNow, true); }
        }

        public void EnqueueDelayed(RadioTransmission tx, int delayMs)
        {
            if (tx != null && delayMs > 0)
            {
                tx.DeferMs(delayMs);
            }
            Enqueue(tx);
        }

        public void Enqueue(RadioTransmission tx)
        {
            if (_disposed || _mutedByUser || tx == null || tx.Segments.Count == 0)
            {
                return;
            }
            lock (_queueLock)
            {
                PruneExpiredLocked(DateTime.UtcNow);
                if (_queue.Count >= 6)
                {
                    int worstIdx = FindLowestPriorityIndex();
                    if (worstIdx >= 0 && _queue[worstIdx].Priority <= tx.Priority)
                    {
                        _queue.RemoveAt(worstIdx);
                    }
                    else
                    {
                        return;
                    }
                }
                _queue.Add(tx);
            }
        }

        private int FindLowestPriorityIndex()
        {
            int idx = -1;
            RadioPriority minP = RadioPriority.Critical;
            for (int i = 0; i < _queue.Count; i++)
            {
                // Usar '<' estricto para expulsar primero la transmisión más antigua de menor prioridad
                if (idx < 0 || _queue[i].Priority < minP)
                {
                    minP = _queue[i].Priority;
                    idx = i;
                }
            }
            return idx;
        }

        private void PruneExpiredLocked(DateTime now)
        {
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                RadioTransmission tx = _queue[i];
                if (tx.StaleAfterSeconds <= 0) continue;
                DateTime anchor = tx.NotBeforeUtc > tx.CreatedUtc ? tx.NotBeforeUtc : tx.CreatedUtc;
                if (now >= anchor && (now - anchor).TotalSeconds > tx.StaleAfterSeconds)
                {
                    _queue.RemoveAt(i);
                }
                else if ((now - tx.CreatedUtc).TotalSeconds > tx.StaleAfterSeconds + 30.0)
                {
                    _queue.RemoveAt(i);
                }
            }
        }

        private int FindHighestPriorityIndexLocked(DateTime now, bool allowBackground, bool allowPriority)
        {
            int bestIdx = -1;
            for (int i = 0; i < _queue.Count; i++)
            {
                RadioTransmission item = _queue[i];
                if (item.NotBeforeUtc > now)
                {
                    continue;
                }
                bool isPri = item.Priority >= RadioPriority.High;
                if (isPri && !allowPriority) continue;
                if (!isPri && !allowBackground) continue;

                if (bestIdx < 0 || item.Priority > _queue[bestIdx].Priority)
                {
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        internal bool CheckExternalBusyOrCoolingDown(DateTime now, bool pollExternal)
        {
            bool active = false;
            if (pollExternal && _isExternalAudioBusy != null)
            {
                try { active = _isExternalAudioBusy(); }
                catch { active = false; }
            }
            if (active)
            {
                Interlocked.Exchange(ref _lastExternalBusyTicks, now.Ticks);
                return true;
            }
            long lastTicks = Interlocked.Read(ref _lastExternalBusyTicks);
            if (lastTicks <= 0)
            {
                return false;
            }
            int cooldownMs = _getExternalCooldownMs();
            if (cooldownMs < 0) cooldownMs = 0;
            return (now - new DateTime(lastTicks, DateTimeKind.Utc)).TotalMilliseconds < cooldownMs;
        }

        internal RadioTransmission DequeueNext(DateTime now)
        {
            return DequeueNext(now, true, true);
        }

        internal RadioTransmission DequeueNext(DateTime now, bool allowBackground, bool allowPriority)
        {
            lock (_queueLock)
            {
                PruneExpiredLocked(now);
                int bestIdx = FindHighestPriorityIndexLocked(now, allowBackground, allowPriority);
                if (bestIdx < 0)
                {
                    return null;
                }
                RadioTransmission tx = _queue[bestIdx];
                _queue.RemoveAt(bestIdx);
                return tx;
            }
        }

        internal RadioTransmission PeekHighestReady(DateTime now)
        {
            return PeekHighestReady(now, true, true);
        }

        internal RadioTransmission PeekHighestReady(DateTime now, bool allowBackground, bool allowPriority)
        {
            lock (_queueLock)
            {
                PruneExpiredLocked(now);
                int bestIdx = FindHighestPriorityIndexLocked(now, allowBackground, allowPriority);
                return bestIdx >= 0 ? _queue[bestIdx] : null;
            }
        }

        private float ClampMasterVolume()
        {
            if (_mutedByUser) return 0.0f;
            float v = 0.88f;
            if (_getMasterVolume != null)
            {
                try { v = _getMasterVolume(); }
                catch { v = 0.88f; }
            }
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0.88f;
            if (v < 0.0f) v = 0.0f;
            if (v > 1.0f) v = 1.0f;
            return v;
        }

        private void SyncMasterVolume()
        {
            VolumeSampleProvider vol = _masterVolumeProvider;
            if (vol != null)
            {
                vol.Volume = ClampMasterVolume();
            }
        }

        private bool EnsureOutputGraphInitialized()
        {
            if (_disposed) return false;
            if (_waveOutOpen && _persistentWaveOut != null && _duckingMixer != null)
            {
                return true;
            }

            lock (_mixerLock)
            {
                if (_disposed) return false;
                if (_waveOutOpen && _persistentWaveOut != null && _duckingMixer != null)
                {
                    return true;
                }
                try
                {
                    DisposeOutputGraphLocked();
                    _duckingMixer = new SidechainDuckingProvider();
                    _masterVolumeProvider = new VolumeSampleProvider(_duckingMixer);
                    _masterVolumeProvider.Volume = ClampMasterVolume();

                    WaveOutEvent waveOut = new WaveOutEvent();
                    waveOut.DesiredLatency = 100;
                    _persistentWaveOut = waveOut;
                    waveOut.PlaybackStopped += delegate
                    {
                        if (object.ReferenceEquals(_persistentWaveOut, waveOut))
                        {
                            _waveOutOpen = false;
                        }
                    };
                    waveOut.Init((ISampleProvider)_masterVolumeProvider);
                    _waveOutInitCount++;
                    _waveOutOpen = true;
                    waveOut.Play();
                    return true;
                }
                catch (Exception ex)
                {
                    _waveOutOpen = false;
                    Game.LogTrivial("[ComunicacionTacticaES] Error inicializando mezclador continuo NAudio: " + ex.Message);
                    DisposeOutputGraphLocked();
                    return false;
                }
            }
        }

        private void EnqueueSubtitleCue(SubtitleCue cue)
        {
            if (cue == null || string.IsNullOrEmpty(cue.Text)) return;
            lock (_subtitleLock)
            {
                if (_subtitleQueue.Count < 16)
                {
                    _subtitleQueue.Enqueue(cue);
                }
            }
        }

        private void DrainSubtitleCuesOnFiber()
        {
            while (true)
            {
                SubtitleCue cue = null;
                lock (_subtitleLock)
                {
                    if (_subtitleQueue.Count == 0) break;
                    cue = _subtitleQueue.Dequeue();
                }
                if (cue != null && !_mutedByUser && _shouldShowSubtitles())
                {
                    Game.DisplaySubtitle(cue.Text, cue.DurationMs);
                }
            }
        }

        private static LanePlaybackState BuildLaneState(RadioTransmission tx)
        {
            LanePlaybackState state = new LanePlaybackState();
            state.Transmission = tx;
            state.IsPriorityLane = tx.Priority >= RadioPriority.High;
            state.TurnGroups = new List<List<AudioSegment>>();
            state.InterTurnGapsMs = new List<int>();

            List<AudioSegment> currentGroup = new List<AudioSegment>();
            for (int i = 0; i < tx.Segments.Count; i++)
            {
                AudioSegment seg = tx.Segments[i];
                if (seg == null || !File.Exists(seg.WavPath)) continue;
                currentGroup.Add(seg);
                if (seg.GapAfterMs >= TurnGapSplitThresholdMs && i < tx.Segments.Count - 1)
                {
                    state.TurnGroups.Add(currentGroup);
                    state.InterTurnGapsMs.Add(seg.GapAfterMs);
                    currentGroup = new List<AudioSegment>();
                }
            }
            if (currentGroup.Count > 0)
            {
                state.TurnGroups.Add(currentGroup);
                state.InterTurnGapsMs.Add(0);
            }
            return state;
        }

        private void StartTurnGroup(LanePlaybackState lane)
        {
            if (lane == null || lane.CurrentTurnIndex >= lane.TurnGroups.Count || _duckingMixer == null)
            {
                return;
            }
            List<AudioSegment> segs = lane.TurnGroups[lane.CurrentTurnIndex];
            StitchedGroupSampleProvider group = new StitchedGroupSampleProvider(
                segs,
                SidechainDuckingProvider.TargetSampleRate,
                EnqueueSubtitleCue,
                null,
                delegate(string errMsg)
                {
                    Game.LogTrivial("[ComunicacionTacticaES] " + errMsg);
                });

            lane.ActiveGroup = group;
            lane.WaitingInterTurnGap = false;
            lane.MixerToken = lane.IsPriorityLane
                ? _duckingMixer.AddPriorityInput(group)
                : _duckingMixer.AddBackgroundInput(group);
        }

        private void CleanupLaneGroup(LanePlaybackState lane)
        {
            if (lane == null) return;
            if (lane.MixerToken != null && _duckingMixer != null)
            {
                _duckingMixer.RemoveInput(lane.MixerToken, lane.IsPriorityLane);
                lane.MixerToken = null;
            }
            if (lane.ActiveGroup != null)
            {
                lane.ActiveGroup.Dispose();
                lane.ActiveGroup = null;
            }
        }

        private void ClearActiveLanes(bool countAsYield, bool includeCritical)
        {
            bool clearedAny = false;
            if (_bgLane != null)
            {
                CleanupLaneGroup(_bgLane);
                _bgLane = null;
                _lastBgEndUtc = DateTime.UtcNow;
                clearedAny = true;
            }
            if (_priLane != null)
            {
                bool isCritical = (_priLane.Transmission != null && _priLane.Transmission.Priority >= RadioPriority.Critical);
                if (includeCritical || !isCritical)
                {
                    CleanupLaneGroup(_priLane);
                    _priLane = null;
                    _lastPriEndUtc = DateTime.UtcNow;
                    clearedAny = true;
                }
            }
            if (_bgLane == null && _priLane == null)
            {
                SidechainDuckingProvider mixer = _duckingMixer;
                if (mixer != null)
                {
                    mixer.ClearAllInputs();
                }
                lock (_subtitleLock)
                {
                    _subtitleQueue.Clear();
                }
            }
            if (countAsYield && clearedAny)
            {
                Interlocked.Increment(ref _yieldedCount);
                Game.LogTrivial("[ComunicacionTacticaES] Transmision cedida por audio externo LSPDFR.");
            }
        }

        private LanePlaybackState AdvanceLane(LanePlaybackState lane, DateTime now, bool deferNewTurn, out bool finishedAll)
        {
            finishedAll = false;
            if (lane == null) return null;

            if (!lane.WaitingInterTurnGap)
            {
                if (lane.ActiveGroup == null || lane.ActiveGroup.IsFinished)
                {
                    CleanupLaneGroup(lane);
                    lane.TurnFinishedUtc = now;
                    lane.CurrentTurnIndex++;
                    if (lane.CurrentTurnIndex >= lane.TurnGroups.Count)
                    {
                        Interlocked.Increment(ref _transmissionsPlayed);
                        finishedAll = true;
                        return null;
                    }
                    lane.WaitingInterTurnGap = true;
                }
                return lane;
            }

            int requiredGap = 0;
            int prevIdx = lane.CurrentTurnIndex - 1;
            if (prevIdx >= 0 && prevIdx < lane.InterTurnGapsMs.Count)
            {
                requiredGap = lane.InterTurnGapsMs[prevIdx];
            }

            double waitedMs = (now - lane.TurnFinishedUtc).TotalMilliseconds;
            if (waitedMs < (double)requiredGap)
            {
                return lane;
            }

            if (deferNewTurn)
            {
                bool isCritical = (lane.Transmission != null && lane.Transmission.Priority >= RadioPriority.Critical);
                double maxWaitExtra = isCritical ? 9000.0 : 5000.0;
                if (waitedMs > (double)requiredGap + maxWaitExtra)
                {
                    Game.LogTrivial("[ComunicacionTacticaES] Respuesta omitida por canal ocupado o prioridad superior.");
                    return null;
                }
                return lane;
            }

            StartTurnGroup(lane);
            return lane;
        }

        internal int StepPumpOnce(DateTime now)
        {
            bool hasActive;
            lock (_mixerLock)
            {
                if (_disposed) return 80;

                if (_clearRequested)
                {
                    _clearRequested = false;
                    ClearActiveLanes(false, true);
                }

                if ((_bgLane != null || _priLane != null) && !_waveOutOpen)
                {
                    ClearActiveLanes(false, true);
                    EnsureOutputGraphInitialized();
                }

                SyncMasterVolume();
                DrainSubtitleCuesOnFiber();

                bool extActiveNow = false;
                if (_isExternalAudioBusy != null)
                {
                    try { extActiveNow = _isExternalAudioBusy(); }
                    catch { extActiveNow = false; }
                }

                if (extActiveNow)
                {
                    Interlocked.Exchange(ref _lastExternalBusyTicks, now.Ticks);
                    if (_extBusySinceUtc == DateTime.MinValue)
                    {
                        _extBusySinceUtc = now;
                    }
                    else if ((now - _extBusySinceUtc).TotalMilliseconds >= 100.0 && (_bgLane != null || _priLane != null))
                    {
                        // Nunca interrumpir transmisiones Critical (10-33 / Bailout) ya en curso
                        ClearActiveLanes(true, false);
                    }
                }
                else
                {
                    _extBusySinceUtc = DateTime.MinValue;
                }

                bool extBusyOrCooldown = CheckExternalBusyOrCoolingDown(now, false);

                bool priDone;
                _priLane = AdvanceLane(
                    _priLane,
                    now,
                    (_priLane != null && _priLane.Transmission != null && _priLane.Transmission.Priority >= RadioPriority.Critical) ? extActiveNow : extBusyOrCooldown,
                    out priDone);
                if (priDone) _lastPriEndUtc = now;

                bool bgDone;
                bool bgDeferTurn = extBusyOrCooldown || (_priLane != null);
                _bgLane = AdvanceLane(_bgLane, now, bgDeferTurn, out bgDone);
                if (bgDone) _lastBgEndUtc = now;

                if (!_mutedByUser && !Game.IsLoading)
                {
                    if (_priLane == null)
                    {
                        RadioTransmission priPeek = PeekHighestReady(now, false, true);
                        if (priPeek != null)
                        {
                            bool canEnterPri = (priPeek.Priority >= RadioPriority.Critical) ? !extActiveNow : !extBusyOrCooldown;
                            double sincePriMs = (now - _lastPriEndUtc).TotalMilliseconds;
                            if (canEnterPri && (priPeek.Priority >= RadioPriority.Critical || priPeek.BypassSelfCooldown || sincePriMs >= 1600.0))
                            {
                                if (EnsureOutputGraphInitialized())
                                {
                                    RadioTransmission priTx = DequeueNext(now, false, true);
                                    if (priTx != null)
                                    {
                                        LanePlaybackState state = BuildLaneState(priTx);
                                        if (state.TurnGroups.Count > 0)
                                        {
                                            _priLane = state;
                                            StartTurnGroup(_priLane);
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (_bgLane == null && _priLane == null && !extBusyOrCooldown)
                    {
                        RadioTransmission bgPeek = PeekHighestReady(now, true, false);
                        if (bgPeek != null)
                        {
                            double sinceLastAnyMs = (now - (_lastPriEndUtc > _lastBgEndUtc ? _lastPriEndUtc : _lastBgEndUtc)).TotalMilliseconds;
                            if (bgPeek.BypassSelfCooldown || sinceLastAnyMs >= 1800.0)
                            {
                                if (EnsureOutputGraphInitialized())
                                {
                                    RadioTransmission bgTx = DequeueNext(now, true, false);
                                    if (bgTx != null)
                                    {
                                        LanePlaybackState state = BuildLaneState(bgTx);
                                        if (state.TurnGroups.Count > 0)
                                        {
                                            _bgLane = state;
                                            StartTurnGroup(_bgLane);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                DrainSubtitleCuesOnFiber();
                hasActive = (_bgLane != null || _priLane != null);
            }
            return hasActive ? 22 : 80;
        }

        /// <summary>
        /// Bucle continuo en GameFiber: gestiona el mezclador persistente, sidechain ducking y subtítulos sin bloquear.
        /// </summary>
        public void RunPumpLoop()
        {
            EnsureOutputGraphInitialized();

            while (!_disposed)
            {
                try
                {
                    int sleepMs = StepPumpOnce(DateTime.UtcNow);
                    GameFiber.Sleep(sleepMs);
                }
                catch (ThreadAbortException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Game.LogTrivial("[ComunicacionTacticaES] Error en cola/mezclador NAudio: " + ex.Message);
                    GameFiber.Sleep(300);
                }
            }
        }

        private void DisposeOutputGraphLocked()
        {
            _waveOutOpen = false;
            if (_persistentWaveOut != null)
            {
                try { _persistentWaveOut.Stop(); } catch { }
                try { _persistentWaveOut.Dispose(); } catch { }
                _persistentWaveOut = null;
            }
            if (_duckingMixer != null)
            {
                try { _duckingMixer.Dispose(); } catch { }
                _duckingMixer = null;
            }
            _masterVolumeProvider = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_queueLock)
            {
                _queue.Clear();
            }
            lock (_subtitleLock)
            {
                _subtitleQueue.Clear();
            }
            lock (_mixerLock)
            {
                ClearActiveLanes(false, true);
                DisposeOutputGraphLocked();
            }
        }
    }
}
