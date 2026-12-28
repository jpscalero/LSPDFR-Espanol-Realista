using System;
using System.Collections.Generic;

namespace EcoCore.API
{
    /// <summary>Audio buses ordered by priority (Critical is the most important).</summary>
    public enum EcoAudioBus { Critical = 0, Dispatch = 1, Scene3D = 2, Ambient = 3 }

    public struct AudioCueStart
    {
        public EcoAudioBus Bus;
        public string Id;
    }

    public struct AudioSpatialResult
    {
        public float Gain;
        public float Pan;
    }

    /// <summary>Engine-independent audio playback contract implemented by the host (no NAudio/RAGE types here).</summary>
    public interface IEcoAudioBridge
    {
        bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick = false);
        /// <summary>Plays a cue with an explicit DSP profile (radio_room, police_vhf, police_air, fire_vhf, ems_vhf, telephone_internal, telephone_commercial).</summary>
        bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick, string dspProfile);
        bool PlayCue3D(string id, string path, EcoVector3 sourcePos, float maxDistance, int ttlMs, int durationHintMs = 1200);
        /// <summary>Stops every active/queued cue of a bus immediately (used for Critical barge-in).</summary>
        void StopBus(EcoAudioBus bus);
        void SetAvoidOverlap(bool enabled);
        void SetPushToTalk(bool active);
        bool IsBusActive(EcoAudioBus bus);
    }

    /// <summary>Engine-independent 3D audio math: distance attenuation and stereo pan from listener forward.</summary>
    public static class AudioSpatial
    {
        public static AudioSpatialResult Compute3D(EcoVector3 source, EcoVector3 listener, EcoVector3 forward, float maxDistance)
        {
            AudioSpatialResult result = new AudioSpatialResult { Gain = 0f, Pan = 0f };
            if (maxDistance <= 0.01f) return result;
            double dx = source.X - listener.X, dy = source.Y - listener.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist >= maxDistance) return result;
            float linear = (float)(1.0 - dist / maxDistance);
            // Smooth curve: quiet still audible at mid distance, zero at maxDistance.
            result.Gain = linear * linear * (3f - 2f * linear);
            if (dist < 0.05) { result.Pan = 0f; return result; }
            double nx = dx / dist, ny = dy / dist;
            double fx = forward.X, fy = forward.Y;
            double flen = Math.Sqrt(fx * fx + fy * fy);
            if (flen < 0.0001) { fx = 0; fy = 1; flen = 1; }
            fx /= flen; fy /= flen;
            // Right vector in 2D for a forward (fx, fy) is (fy, -fx).
            double pan = nx * fy - ny * fx;
            if (pan < -1) pan = -1; if (pan > 1) pan = 1;
            result.Pan = (float)pan;
            return result;
        }
    }

    /// <summary>
    /// Engine-independent audio scheduler: TTL, one cue per bus, anti-overlap, sidechain ducking and
    /// start-promotion list drained by the host on the main thread.
    /// </summary>
    public sealed class EcoAudioScheduler
    {
        private sealed class Item
        {
            public string Id;
            public int DurationMs;
            public DateTime ExpiresUtc;
        }

        private readonly object _sync = new object();
        private readonly Queue<Item>[] _queues = new Queue<Item>[4];
        private readonly Item[] _active = new Item[4];
        private readonly DateTime[] _activeEndsUtc = new DateTime[4];
        private readonly List<AudioCueStart> _pendingStarts = new List<AudioCueStart>();
        private readonly HashSet<string> _missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _maxQueuePerBus = 8;
        private bool _paused;
        private bool _ptt;
        private bool _avoidOverlap;

        public EcoAudioScheduler()
        {
            for (int i = 0; i < 4; i++) _queues[i] = new Queue<Item>();
        }

        /// <summary>Adds a short 25 ms PTT/squelch click before the next Dispatch/Critical cue (optional).</summary>
        public void MarkPttClick(string id) { if (string.IsNullOrEmpty(id)) return; lock (_sync) { if (!_pttClickIds.Contains(id)) _pttClickIds.Add(id); } }
        public bool ConsumePttClick(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_sync) return _pttClickIds.Remove(id);
        }
        private readonly HashSet<string> _pttClickIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>When true, Dispatch cues are suppressed if another Dispatch cue is active or queued.</summary>
        public bool AvoidOverlap { get { lock (_sync) return _avoidOverlap; } set { lock (_sync) _avoidOverlap = value; } }
        public bool Paused { get { lock (_sync) return _paused; } set { lock (_sync) _paused = value; } }
        public bool PushToTalk { get { lock (_sync) return _ptt; } set { lock (_sync) _ptt = value; } }
        public int MaxQueuePerBus { get { lock (_sync) return _maxQueuePerBus; } set { lock (_sync) _maxQueuePerBus = Math.Max(1, Math.Min(64, value)); } }

        public bool IsBusActive(EcoAudioBus bus) { lock (_sync) return _active[(int)bus] != null; }
        public string ActiveCueId(EcoAudioBus bus) { lock (_sync) return _active[(int)bus] != null ? _active[(int)bus].Id : string.Empty; }
        public int QueuedCount(EcoAudioBus bus) { lock (_sync) return _queues[(int)bus].Count; }
        public bool IsMissing(string id) { lock (_sync) return id != null && _missing.Contains(id); }
        public void MarkMissing(string id) { if (string.IsNullOrEmpty(id)) return; lock (_sync) _missing.Add(id); }

        /// <summary>Registers a cue. Returns false when it must be dropped (duplicate, overlap, muted/PTT, paused, full).</summary>
        public bool Enqueue(string id, EcoAudioBus bus, int durationMs, int ttlMs, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(id) || ttlMs <= 0) return false;
            lock (_sync)
            {
                if (_missing.Contains(id)) return false;
                if (_paused || (_ptt && bus == EcoAudioBus.Ambient)) return false;
                int b = (int)bus;
                if (_avoidOverlap && bus == EcoAudioBus.Dispatch && (_active[b] != null || _queues[b].Count > 0)) return false;
                if (_active[b] != null && string.Equals(_active[b].Id, id, StringComparison.OrdinalIgnoreCase)) return false;
                foreach (Item q in _queues[b]) if (string.Equals(q.Id, id, StringComparison.OrdinalIgnoreCase)) return false;
                Item item = new Item { Id = id, DurationMs = Math.Max(20, durationMs), ExpiresUtc = nowUtc.AddMilliseconds(ttlMs) };
                if (_active[b] == null && _queues[b].Count == 0)
                {
                    StartLocked(b, item, nowUtc);
                    return true;
                }
                if (_queues[b].Count >= _maxQueuePerBus) return false;
                _queues[b].Enqueue(item);
                return true;
            }
        }

        private void StartLocked(int bus, Item item, DateTime nowUtc)
        {
            _active[bus] = item;
            _activeEndsUtc[bus] = nowUtc.AddMilliseconds(item.DurationMs);
            _pendingStarts.Add(new AudioCueStart { Bus = (EcoAudioBus)bus, Id = item.Id });
        }

        /// <summary>Drops the active cue, every queued cue and pending starts of one bus (barge-in).</summary>
        public void StopBus(EcoAudioBus bus)
        {
            lock (_sync)
            {
                int b = (int)bus;
                _active[b] = null;
                _activeEndsUtc[b] = DateTime.MinValue;
                _queues[b].Clear();
                for (int i = _pendingStarts.Count - 1; i >= 0; i--)
                {
                    if (_pendingStarts[i].Bus == bus) _pendingStarts.RemoveAt(i);
                }
            }
        }

        /// <summary>Drops a queued cue that has not started yet (keeps the active cue).</summary>
        public bool CancelQueued(EcoAudioBus bus, string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_sync)
            {
                int b = (int)bus;
                List<Item> keep = new List<Item>();
                foreach (Item item in _queues[b])
                    if (!string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)) keep.Add(item);
                _queues[b].Clear();
                foreach (Item item in keep) _queues[b].Enqueue(item);
                return true;
            }
        }

        /// <summary>Marks the active cue of a bus as finished and promotes the next queued cue. Returns the next cue id or empty.</summary>
        public string OnEnded(EcoAudioBus bus, DateTime nowUtc)
        {
            lock (_sync)
            {
                int b = (int)bus;
                _active[b] = null;
                while (_queues[b].Count > 0)
                {
                    Item next = _queues[b].Dequeue();
                    if (next.ExpiresUtc <= nowUtc) continue;
                    StartLocked(b, next, nowUtc);
                    return next.Id;
                }
                return string.Empty;
            }
        }

        /// <summary>
        /// Drops expired queued cues, completes active cues whose duration elapsed and promotes queued cues.
        /// Returns every cue that the host must start now (newly enqueued or promoted from a queue).
        /// </summary>
        public List<AudioCueStart> Tick(DateTime nowUtc)
        {
            lock (_sync)
            {
                for (int b = 0; b < 4; b++)
                {
                    if (_active[b] != null && _activeEndsUtc[b] <= nowUtc) _active[b] = null;
                    if (_queues[b].Count == 0) continue;
                    List<Item> keep = new List<Item>();
                    foreach (Item item in _queues[b]) if (item.ExpiresUtc > nowUtc) keep.Add(item);
                    _queues[b].Clear();
                    foreach (Item item in keep) _queues[b].Enqueue(item);
                    if (_active[b] == null && _queues[b].Count > 0)
                    {
                        Item next = _queues[b].Dequeue();
                        StartLocked(b, next, nowUtc);
                    }
                }
                List<AudioCueStart> starts = new List<AudioCueStart>(_pendingStarts);
                _pendingStarts.Clear();
                return starts;
            }
        }

        /// <summary>Effective linear gain (0..1) for a bus, including ducking from Critical, Dispatch and PTT.</summary>
        public float GetBusGain(EcoAudioBus bus)
        {
            lock (_sync)
            {
                if (_paused) return 0f;
                if (bus == EcoAudioBus.Ambient && _ptt) return 0f;
                float gain = 1f;
                if (_active[(int)EcoAudioBus.Critical] != null)
                {
                    if (bus == EcoAudioBus.Dispatch) gain = 0.35f;
                    else if (bus == EcoAudioBus.Scene3D) gain = 0.45f;
                    else if (bus == EcoAudioBus.Ambient) gain = 0.20f;
                }
                else if (_active[(int)EcoAudioBus.Dispatch] != null && bus == EcoAudioBus.Ambient)
                {
                    gain = 0.5f;
                }
                return gain;
            }
        }
    }
}
