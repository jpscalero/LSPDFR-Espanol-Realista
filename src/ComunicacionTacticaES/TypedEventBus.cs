using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace ComunicacionTacticaES
{
    internal enum RadioEventCategory
    {
        Shift = 0,
        Callout = 1,
        TrafficStop = 2,
        Pursuit = 3,
        ComputerCheck = 4,
        GunfireAlert = 5,
        EmsFire = 6,
        Ambient = 7,
        SystemTest = 8
    }

    internal abstract class RadioEventBase
    {
        public RadioEventCategory Category { get; private set; }
        public string Subtype { get; private set; }
        public RadioPriority Priority { get; private set; }
        public long CreatedStopwatchTicks { get; private set; }

        protected RadioEventBase(RadioEventCategory category, string subtype, RadioPriority priority)
        {
            Category = category;
            Subtype = subtype ?? string.Empty;
            Priority = priority;
            CreatedStopwatchTicks = Stopwatch.GetTimestamp();
        }
    }

    internal sealed class ShiftRadioEvent : RadioEventBase
    {
        public bool IsNight;
        public bool IsRaining;

        public ShiftRadioEvent(bool isNight, bool isRaining)
            : base(RadioEventCategory.Shift, "Greeting", RadioPriority.Normal)
        {
            IsNight = isNight;
            IsRaining = isRaining;
        }
    }

    internal sealed class CalloutRadioEvent : RadioEventBase
    {
        public bool IsAccepted;
        public bool IncludePartner;

        public CalloutRadioEvent(bool isAccepted)
            : base(RadioEventCategory.Callout, isAccepted ? "Accepted" : "Finished", isAccepted ? RadioPriority.High : RadioPriority.Normal)
        {
            IsAccepted = isAccepted;
        }
    }

    internal sealed class TrafficStopRadioEvent : RadioEventBase
    {
        public ResolvedLocation Location;

        public TrafficStopRadioEvent(string subtype, RadioPriority priority, ResolvedLocation loc)
            : base(RadioEventCategory.TrafficStop, subtype, priority)
        {
            Location = loc;
        }
    }

    internal sealed class PursuitRadioEvent : RadioEventBase
    {
        public ResolvedLocation Location;
        public string DirectionWav;
        public string DirectionEs;
        public float SpeedKmh;
        public bool HasAirUnit;
        public bool BackupRequested;
        public bool SuspectInCustody;

        public PursuitRadioEvent(string subtype, RadioPriority priority, ResolvedLocation loc)
            : base(RadioEventCategory.Pursuit, subtype, priority)
        {
            Location = loc;
        }
    }

    internal sealed class ComputerCheckRadioEvent : RadioEventBase
    {
        public ResolvedVehicleAudio VehicleAudio;
        public bool IsStolen;
        public bool IsWanted;
        public bool HasBadLicense;

        public ComputerCheckRadioEvent(string subtype, RadioPriority priority)
            : base(RadioEventCategory.ComputerCheck, subtype, priority)
        {
        }
    }

    internal sealed class GunfireRadioEvent : RadioEventBase
    {
        public ResolvedLocation Location;
        public bool BackupRequested;
        public bool EmsRequested;

        public GunfireRadioEvent(ResolvedLocation loc)
            : base(RadioEventCategory.GunfireAlert, "10-33", RadioPriority.Critical)
        {
            Location = loc;
        }
    }

    internal sealed class EmsFireRadioEvent : RadioEventBase
    {
        public RadioTransmission PreparedTransmission;
        public int DeferMs;

        public EmsFireRadioEvent(string subtype, RadioPriority priority, RadioTransmission tx, int deferMs)
            : base(RadioEventCategory.EmsFire, subtype, priority)
        {
            PreparedTransmission = tx;
            DeferMs = deferMs;
        }
    }

    internal sealed class AmbientRadioEvent : RadioEventBase
    {
        public AmbientRadioEvent()
            : base(RadioEventCategory.Ambient, "PatrolChatter", RadioPriority.Low)
        {
        }
    }

    internal sealed class SystemTestRadioEvent : RadioEventBase
    {
        public string Mode;

        public SystemTestRadioEvent(string mode, RadioPriority priority)
            : base(RadioEventCategory.SystemTest, string.IsNullOrEmpty(mode) ? "Default" : mode, priority)
        {
            Mode = Subtype;
        }
    }

    /// <summary>
    /// Matriz de enfriamiento por (Categoría, Subtipo) respaldada por Stopwatch de alta resolución.
    /// Permite verificar disponibilidad (CanEnter) y confirmar sello temporal atómicamente.
    /// </summary>
    internal sealed class CooldownMatrix
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, int> _cooldownMs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _lastPassTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        private static string BuildKey(RadioEventCategory cat, string subtype)
        {
            return cat.ToString() + ":" + (subtype ?? "*");
        }

        public void SetCooldown(RadioEventCategory category, string subtype, int cooldownMs)
        {
            if (cooldownMs < 0) cooldownMs = 0;
            lock (_lock)
            {
                _cooldownMs[BuildKey(category, subtype)] = cooldownMs;
            }
        }

        private string FindActiveKeyLocked(RadioEventCategory category, string subtype, out int cooldownMs)
        {
            cooldownMs = 0;
            string exactKey = BuildKey(category, subtype);
            if (_cooldownMs.TryGetValue(exactKey, out cooldownMs))
            {
                return exactKey;
            }
            string wildcardKey = BuildKey(category, "*");
            if (_cooldownMs.TryGetValue(wildcardKey, out cooldownMs))
            {
                return wildcardKey;
            }

            // Comodines de prefijo ("EmsDispatch*", "FireDispatch*"): coincidencia por el
            // comienzo del subtipo, eligiendo el prefijo mas especifico.
            string catPrefix = category.ToString() + ":";
            string sub = subtype ?? string.Empty;
            string bestKey = null;
            int bestMs = 0;
            int bestLen = -1;
            foreach (KeyValuePair<string, int> kv in _cooldownMs)
            {
                string key = kv.Key;
                if (key.Length <= catPrefix.Length + 1) continue;
                if (!key.StartsWith(catPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (key[key.Length - 1] != '*') continue;
                string prefix = key.Substring(catPrefix.Length, key.Length - catPrefix.Length - 1);
                if (prefix.Length == 0) continue;
                if (!sub.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (prefix.Length > bestLen)
                {
                    bestLen = prefix.Length;
                    bestKey = key;
                    bestMs = kv.Value;
                }
            }
            if (bestKey != null)
            {
                cooldownMs = bestMs;
                return bestKey;
            }
            return exactKey;
        }

        private bool CanEnterCoreLocked(RadioEventCategory category, string subtype, long nowTicks)
        {
            int ms;
            string activeKey = FindActiveKeyLocked(category, subtype, out ms);
            if (ms <= 0)
            {
                return true;
            }

            long prev;
            if (_lastPassTicks.TryGetValue(activeKey, out prev))
            {
                if (nowTicks < prev)
                {
                    return false;
                }
                double elapsedMs = ((double)(nowTicks - prev) * 1000.0) / (double)Stopwatch.Frequency;
                if (elapsedMs < (double)ms)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Consulta pura: no sella el enfriamiento. El sello se aplica solo en Commit
        /// (o atomicamente en TryEnter), de modo que un rechazo del Token Bucket no
        /// quema el cooldown de un evento que nunca llego a sonar.
        /// </summary>
        public bool CanEnter(RadioEventCategory category, string subtype, long nowTicks)
        {
            lock (_lock)
            {
                return CanEnterCoreLocked(category, subtype, nowTicks);
            }
        }

        public void Commit(RadioEventCategory category, string subtype, long nowTicks)
        {
            lock (_lock)
            {
                int ms;
                string activeKey = FindActiveKeyLocked(category, subtype, out ms);
                long prev;
                if (!_lastPassTicks.TryGetValue(activeKey, out prev) || nowTicks >= prev)
                {
                    _lastPassTicks[activeKey] = nowTicks;
                }
            }
        }

        public bool TryEnter(RadioEventCategory category, string subtype, long nowTicks)
        {
            lock (_lock)
            {
                if (!CanEnterCoreLocked(category, subtype, nowTicks))
                {
                    return false;
                }
                int ms;
                string activeKey = FindActiveKeyLocked(category, subtype, out ms);
                _lastPassTicks[activeKey] = nowTicks;
                return true;
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                _lastPassTicks.Clear();
            }
        }
    }

    /// <summary>
    /// Limitador Token Bucket respaldado por Stopwatch para evitar ráfagas de radio,
    /// permitiendo paso garantizado a eventos Critical (10-33) y pruebas explícitas.
    /// </summary>
    internal sealed class TokenBucketLimiter
    {
        private readonly object _lock = new object();
        private readonly double _capacity;
        private readonly double _refillPerSecond;
        private double _tokens;
        private long _lastRefillTicks;

        public TokenBucketLimiter(double capacity, double refillPerSecond)
            : this(capacity, refillPerSecond, Stopwatch.GetTimestamp())
        {
        }

        internal TokenBucketLimiter(double capacity, double refillPerSecond, long initialTicks)
        {
            _capacity = capacity < 1.0 ? 1.0 : capacity;
            _refillPerSecond = refillPerSecond < 0.05 ? 0.05 : refillPerSecond;
            _tokens = _capacity;
            _lastRefillTicks = initialTicks;
        }

        private void RefillLocked(long nowTicks)
        {
            if (nowTicks <= _lastRefillTicks)
            {
                return;
            }
            double elapsedSec = (double)(nowTicks - _lastRefillTicks) / (double)Stopwatch.Frequency;
            _lastRefillTicks = nowTicks;
            _tokens += elapsedSec * _refillPerSecond;
            if (_tokens > _capacity)
            {
                _tokens = _capacity;
            }
        }

        public bool TryConsume(RadioPriority priority, long nowTicks)
        {
            lock (_lock)
            {
                RefillLocked(nowTicks);
                if (priority >= RadioPriority.Critical)
                {
                    if (_tokens >= 1.0) _tokens -= 1.0;
                    return true;
                }
                if (_tokens >= 1.0)
                {
                    _tokens -= 1.0;
                    return true;
                }
                return false;
            }
        }

        public double GetAvailableTokens(long nowTicks)
        {
            lock (_lock)
            {
                RefillLocked(nowTicks);
                return _tokens;
            }
        }
    }

    internal sealed class EventBusSnapshot
    {
        public long Published;
        public long Delivered;
        public long SuppressedCooldown;
        public long SuppressedRateLimit;
        public string LastEventSummary;
        public string LastEventUtcIso;
        public double BucketTokens;
    }

    /// <summary>
    /// Bus de eventos tipado (Subscribe&lt;T&gt; / Publish&lt;T&gt;) con matriz de enfriamientos y Token Bucket.
    /// Evalúa enfriamiento sin quemarlo si falla el limitador de ráfagas.
    /// </summary>
    internal sealed class TypedEventBus
    {
        private readonly object _subLock = new object();
        private readonly object _gateLock = new object();
        private readonly Dictionary<Type, List<Delegate>> _handlers = new Dictionary<Type, List<Delegate>>();
        private readonly CooldownMatrix _cooldowns;
        private readonly TokenBucketLimiter _limiter;

        private long _published;
        private long _delivered;
        private long _suppressedCooldown;
        private long _suppressedRateLimit;
        private readonly object _metaLock = new object();
        private string _lastSummary = "Ninguno";
        private string _lastUtcIso = string.Empty;

        public TypedEventBus(CooldownMatrix cooldowns, TokenBucketLimiter limiter)
        {
            _cooldowns = cooldowns != null ? cooldowns : new CooldownMatrix();
            _limiter = limiter != null ? limiter : new TokenBucketLimiter(8.0, 0.8);
        }

        public void Subscribe<T>(Action<T> handler) where T : RadioEventBase
        {
            if (handler == null) return;
            lock (_subLock)
            {
                List<Delegate> list;
                Type t = typeof(T);
                if (!_handlers.TryGetValue(t, out list))
                {
                    list = new List<Delegate>();
                    _handlers[t] = list;
                }
                list.Add(handler);
            }
        }

        public void StampCooldown(RadioEventCategory category, string subtype)
        {
            _cooldowns.Commit(category, subtype, Stopwatch.GetTimestamp());
        }

        public bool CanPassCooldown(RadioEventCategory category, string subtype)
        {
            return _cooldowns.CanEnter(category, subtype, Stopwatch.GetTimestamp());
        }

        public bool Publish<T>(T evt) where T : RadioEventBase
        {
            return TryPublish(evt, Stopwatch.GetTimestamp());
        }

        internal bool TryPublish<T>(T evt, long nowTicks) where T : RadioEventBase
        {
            if (evt == null) return false;
            Interlocked.Increment(ref _published);

            lock (_gateLock)
            {
                if (!_cooldowns.CanEnter(evt.Category, evt.Subtype, nowTicks))
                {
                    Interlocked.Increment(ref _suppressedCooldown);
                    return false;
                }

                if (!_limiter.TryConsume(evt.Priority, nowTicks))
                {
                    Interlocked.Increment(ref _suppressedRateLimit);
                    return false;
                }

                _cooldowns.Commit(evt.Category, evt.Subtype, nowTicks);
            }

            Delegate[] snapshot = null;
            lock (_subLock)
            {
                List<Delegate> list;
                if (_handlers.TryGetValue(typeof(T), out list) && list.Count > 0)
                {
                    snapshot = list.ToArray();
                }
            }

            if (snapshot != null)
            {
                for (int i = 0; i < snapshot.Length; i++)
                {
                    Action<T> cb = snapshot[i] as Action<T>;
                    if (cb != null)
                    {
                        try { cb(evt); }
                        catch { }
                    }
                }
            }

            Interlocked.Increment(ref _delivered);
            lock (_metaLock)
            {
                _lastSummary = evt.Category.ToString() + ":" + evt.Subtype + " (" + evt.Priority.ToString() + ")";
                _lastUtcIso = DateTime.UtcNow.ToString("o");
            }
            return true;
        }

        public void ResetCooldowns()
        {
            _cooldowns.Reset();
        }

        public EventBusSnapshot GetSnapshot()
        {
            EventBusSnapshot snap = new EventBusSnapshot();
            snap.Published = Interlocked.Read(ref _published);
            snap.Delivered = Interlocked.Read(ref _delivered);
            snap.SuppressedCooldown = Interlocked.Read(ref _suppressedCooldown);
            snap.SuppressedRateLimit = Interlocked.Read(ref _suppressedRateLimit);
            snap.BucketTokens = _limiter.GetAvailableTokens(Stopwatch.GetTimestamp());
            lock (_metaLock)
            {
                snap.LastEventSummary = _lastSummary;
                snap.LastEventUtcIso = _lastUtcIso;
            }
            return snap;
        }
    }
}
