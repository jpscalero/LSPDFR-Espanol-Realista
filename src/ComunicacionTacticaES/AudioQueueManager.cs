using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NAudio.Wave;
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

    internal sealed class AudioSegment
    {
        public string WavPath;
        public string Subtitle;
        public int GapAfterMs;
        public float VolumeMultiplier;

        public AudioSegment(string wavPath, string subtitle, int gapAfterMs, float volumeMultiplier)
        {
            WavPath = wavPath;
            Subtitle = subtitle;
            GapAfterMs = gapAfterMs;
            VolumeMultiplier = volumeMultiplier;
        }
    }

    internal sealed class RadioTransmission
    {
        public RadioPriority Priority;
        public DateTime CreatedUtc;
        public int StaleAfterSeconds;
        public readonly List<AudioSegment> Segments = new List<AudioSegment>();

        public RadioTransmission(RadioPriority priority, int staleAfterSeconds)
        {
            Priority = priority;
            CreatedUtc = DateTime.UtcNow;
            StaleAfterSeconds = staleAfterSeconds;
        }

        public void Add(string wavPath, string subtitle, int gapAfterMs, float volumeMultiplier)
        {
            if (!string.IsNullOrEmpty(wavPath) && File.Exists(wavPath))
            {
                Segments.Add(new AudioSegment(wavPath, subtitle, gapAfterMs, volumeMultiplier));
            }
        }
    }

    /// <summary>
    /// Cola de prioridad global no bloqueante con reproducción real por NAudio (WaveOutEvent)
    /// ejecutando todas las llamadas a RPH estrictamente dentro de un GameFiber.
    /// </summary>
    internal sealed class AudioQueueManager : IDisposable
    {
        private readonly object _queueLock = new object();
        private readonly List<RadioTransmission> _queue = new List<RadioTransmission>();
        private readonly object _playerLock = new object();

        private readonly Func<bool> _isExternalAudioBusy;
        private readonly Func<bool> _shouldShowSubtitles;
        private readonly Func<float> _getMasterVolume;

        private WaveOutEvent _waveOut;
        private AudioFileReader _reader;
        private ManualResetEventSlim _stoppedEvent;
        private volatile bool _isPlayingAudio;
        private volatile bool _disposed;
        private DateTime _lastPlaybackEndUtc = DateTime.MinValue;

        public AudioQueueManager(
            Func<bool> isExternalAudioBusy,
            Func<bool> shouldShowSubtitles,
            Func<float> getMasterVolume)
        {
            _isExternalAudioBusy = isExternalAudioBusy;
            _shouldShowSubtitles = shouldShowSubtitles;
            _getMasterVolume = getMasterVolume;
        }

        public bool HasPendingOrPlaying
        {
            get
            {
                if (_isPlayingAudio) return true;
                lock (_queueLock)
                {
                    return _queue.Count > 0;
                }
            }
        }

        public void Enqueue(RadioTransmission tx)
        {
            if (_disposed || tx == null || tx.Segments.Count == 0)
            {
                return;
            }
            lock (_queueLock)
            {
                if (_queue.Count >= 5)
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
                if (_queue[i].Priority <= minP)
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
                if (_queue[i].StaleAfterSeconds > 0 &&
                    (now - _queue[i].CreatedUtc).TotalSeconds > _queue[i].StaleAfterSeconds)
                {
                    _queue.RemoveAt(i);
                }
            }
        }

        private int FindHighestPriorityIndexLocked()
        {
            if (_queue.Count == 0) return -1;
            int bestIdx = 0;
            for (int i = 1; i < _queue.Count; i++)
            {
                if (_queue[i].Priority > _queue[bestIdx].Priority)
                {
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private RadioTransmission DequeueNext()
        {
            DateTime now = DateTime.UtcNow;
            lock (_queueLock)
            {
                PruneExpiredLocked(now);
                int bestIdx = FindHighestPriorityIndexLocked();
                if (bestIdx < 0)
                {
                    return null;
                }
                RadioTransmission tx = _queue[bestIdx];
                _queue.RemoveAt(bestIdx);
                return tx;
            }
        }

        /// <summary>
        /// Bucle que corre exclusivamente en un GameFiber de RPH.
        /// </summary>
        public void RunPumpLoop()
        {
            while (!_disposed)
            {
                try
                {
                    RadioTransmission next = PeekHighestReady();
                    if (next == null)
                    {
                        GameFiber.Sleep(80);
                        continue;
                    }

                    // Esperar sin solapar cuando el motor nativo de LSPDFR o plugins de radio estén hablando
                    if (Game.IsLoading || _isExternalAudioBusy())
                    {
                        GameFiber.Sleep(150);
                        continue;
                    }

                    // Pausa realista mínima entre transmisiones distintas (excepto Critical urgente)
                    double sinceLastMs = (DateTime.UtcNow - _lastPlaybackEndUtc).TotalMilliseconds;
                    if (next.Priority < RadioPriority.Critical && sinceLastMs < 1400.0)
                    {
                        GameFiber.Sleep(120);
                        continue;
                    }

                    RadioTransmission tx = DequeueNext();
                    if (tx == null)
                    {
                        continue;
                    }

                    PlayTransmissionOnFiber(tx);
                    _lastPlaybackEndUtc = DateTime.UtcNow;
                }
                catch (ThreadAbortException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Game.LogTrivial("[ComunicacionTacticaES] Error en cola de audio: " + ex.Message);
                    GameFiber.Sleep(300);
                }
            }
        }

        private RadioTransmission PeekHighestReady()
        {
            DateTime now = DateTime.UtcNow;
            lock (_queueLock)
            {
                PruneExpiredLocked(now);
                int bestIdx = FindHighestPriorityIndexLocked();
                return bestIdx >= 0 ? _queue[bestIdx] : null;
            }
        }

        private void PlayTransmissionOnFiber(RadioTransmission tx)
        {
            for (int i = 0; i < tx.Segments.Count && !_disposed; i++)
            {
                AudioSegment seg = tx.Segments[i];
                if (!File.Exists(seg.WavPath))
                {
                    continue;
                }

                // Si interrumpió el scanner nativo entre segmentos sueltos de diálogo largo, esperar breve pausa
                if (i > 0 && seg.GapAfterMs >= 250)
                {
                    int waitGuard = 0;
                    while (!_disposed && _isExternalAudioBusy() && waitGuard < 40)
                    {
                        GameFiber.Sleep(100);
                        waitGuard++;
                    }
                }

                int durationMs;
                float vol = _getMasterVolume() * seg.VolumeMultiplier;
                if (vol > 1.0f) vol = 1.0f;
                if (vol < 0.05f) vol = 0.05f;

                if (!StartPlayback(seg.WavPath, vol, out durationMs))
                {
                    continue;
                }

                if (_shouldShowSubtitles() && !string.IsNullOrEmpty(seg.Subtitle))
                {
                    int subMs = Math.Max(2200, durationMs + 750);
                    Game.DisplaySubtitle(seg.Subtitle, subMs);
                }

                // Esperar sobre GameFiber con paso fino (10ms en piezas encadenadas, 22ms en clips largos)
                int pollMs = (seg.GapAfterMs > 0 && seg.GapAfterMs <= 45) ? 10 : 22;
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(1200, durationMs + 2200));
                while (!_disposed && _isPlayingAudio && DateTime.UtcNow < deadline)
                {
                    GameFiber.Sleep(pollMs);
                }

                CleanupCurrentPlayer();

                if (!_disposed && seg.GapAfterMs > 0)
                {
                    GameFiber.Sleep(seg.GapAfterMs);
                }
            }
        }

        private bool StartPlayback(string wavPath, float volume, out int durationMs)
        {
            durationMs = 2000;
            lock (_playerLock)
            {
                CleanupLocked();
                try
                {
                    AudioFileReader reader = new AudioFileReader(wavPath);
                    reader.Volume = volume;
                    int totalMs = (int)Math.Ceiling(reader.TotalTime.TotalMilliseconds);
                    if (totalMs > 0) durationMs = totalMs;

                    ManualResetEventSlim ev = new ManualResetEventSlim(false);
                    WaveOutEvent waveOut = new WaveOutEvent();
                    waveOut.DesiredLatency = 120;
                    waveOut.PlaybackStopped += delegate
                    {
                        _isPlayingAudio = false;
                        try { ev.Set(); } catch { }
                    };
                    waveOut.Init(reader);

                    _reader = reader;
                    _waveOut = waveOut;
                    _stoppedEvent = ev;
                    _isPlayingAudio = true;
                    waveOut.Play();
                    return true;
                }
                catch (Exception ex)
                {
                    _isPlayingAudio = false;
                    CleanupLocked();
                    Game.LogTrivial("[ComunicacionTacticaES] No se pudo reproducir " + wavPath + ": " + ex.Message);
                    return false;
                }
            }
        }

        private void CleanupCurrentPlayer()
        {
            lock (_playerLock)
            {
                CleanupLocked();
            }
        }

        private void CleanupLocked()
        {
            _isPlayingAudio = false;
            if (_waveOut != null)
            {
                try { _waveOut.Stop(); } catch { }
                try { _waveOut.Dispose(); } catch { }
                _waveOut = null;
            }
            if (_reader != null)
            {
                try { _reader.Dispose(); } catch { }
                _reader = null;
            }
            if (_stoppedEvent != null)
            {
                try { _stoppedEvent.Dispose(); } catch { }
                _stoppedEvent = null;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_queueLock)
            {
                _queue.Clear();
            }
            CleanupCurrentPlayer();
        }
    }
}
