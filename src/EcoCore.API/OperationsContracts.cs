using System;
using System.Collections.Generic;
using System.Globalization;

namespace EcoCore.API
{
    /// <summary>Real-world state used by the director to reject phrases that contradict reality.</summary>
    public sealed class CommsContext
    {
        public double DistanceMeters { get; set; }
        public bool PedIsDead { get; set; }
        public bool HasAmbulanceEnRoute { get; set; }
        public bool MultipleCasualties { get; set; }
    }

    /// <summary>
    /// Contextual radio-phrase director: modular slots, LRU anti-repetition (N=8) and hard state coherence.
    /// Engine-independent and covered by unit tests. No RAGE types.
    /// </summary>
    public sealed class EcoCommsDirector
    {
        public const int LruSize = 8;
        private static readonly string[] Openers = { "Recibido.", "Entendido.", "Copiado.", "De acuerdo.", "Perfecto.", "Vale.", "Anotado.", "Conforme." };
        private static readonly string[] Closers = { "", " Cambio.", "", " Adelante.", "", " Corto.", "", " Fin de transmisión." };
        private static readonly Dictionary<string, string> ActionPhrases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "dispatch", "salida desde base" },
            { "enroute", "unidad en camino" },
            { "arrive", "unidad en el lugar" },
            { "working", "trabajando en la escena" },
            { "deceased", "fallecimiento confirmado, avisen a la funeraria" },
            { "ambulance", "solicito ambulancia" },
            { "fire", "solicito dotación de bomberos" },
            { "tow", "solicito grúa para retirar el vehículo" },
            { "forensics", "solicito equipo de levantamiento" },
            { "clear", "servicio controlado y vía libre" },
            { "pursuit", "persecución en curso" },
            { "trafficStop", "parada de tráfico en curso" },
            { "rights", "lectura de derechos realizada" },
            { "triage", "herido leve, consciente y orientado" },
            { "heavy", "solicito plataforma pesada" }
        };
        private static readonly Dictionary<string, string> CallSigns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "police", "Zeta-" }, { "fire", "Bomba-" }, { "ems", "SVA-" }, { "tow", "Grúa-" }, { "forensics", "Funeraria-" }
        };
        private static readonly Dictionary<string, string> EmergencyNumbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "police", "091" }, { "fire", "112" }, { "ems", "112" }, { "tow", "112" }, { "forensics", "062" }
        };

        private readonly object _sync = new object();
        private readonly Dictionary<string, Queue<string>> _recent = new Dictionary<string, Queue<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _sequence = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static string GetCallSign(string service) { string s; return service != null && CallSigns.TryGetValue(service, out s) ? s : "Unidad-"; }
        public static string GetEmergencyNumber(string service) { string s; return service != null && EmergencyNumbers.TryGetValue(service, out s) ? s : "112"; }

        /// <summary>True when the action is allowed by the real context (e.g. no "on scene" beyond 25 m).</summary>
        public static bool IsCoherent(string action, CommsContext ctx)
        {
            if (string.IsNullOrWhiteSpace(action)) return false;
            CommsContext c = ctx ?? new CommsContext();
            if (string.Equals(action, "arrive", StringComparison.OrdinalIgnoreCase) || string.Equals(action, "working", StringComparison.OrdinalIgnoreCase)
                || string.Equals(action, "triage", StringComparison.OrdinalIgnoreCase) || string.Equals(action, "fire", StringComparison.OrdinalIgnoreCase) || string.Equals(action, "heavy", StringComparison.OrdinalIgnoreCase))
                return c.DistanceMeters <= 25d;
            if (string.Equals(action, "deceased", StringComparison.OrdinalIgnoreCase)) return c.PedIsDead;
            if (string.Equals(action, "ambulance", StringComparison.OrdinalIgnoreCase))
                return !(c.HasAmbulanceEnRoute && !c.MultipleCasualties);
            if (string.Equals(action, "forensics", StringComparison.OrdinalIgnoreCase)) return c.PedIsDead;
            return true;
        }

        /// <summary>Composes a phrase. Returns empty when the action contradicts the context or is unknown.</summary>
        public string Compose(string service, int incidentId, string action, string detail, CommsContext ctx)
        {
            if (!IsCoherent(action, ctx) || !ActionPhrases.ContainsKey(action)) return string.Empty;
            string key = (service ?? "police") + "|" + action;
            string opener;
            string phrase = ActionPhrases[action];
            string closer;
            lock (_sync)
            {
                int seq;
                _sequence.TryGetValue(key, out seq);
                Queue<string> recent;
                if (!_recent.TryGetValue(key, out recent)) { recent = new Queue<string>(); _recent[key] = recent; }
                string chosen = null;
                for (int attempt = 0; attempt < LruSize; attempt++)
                {
                    int idx = (seq + attempt) % Openers.Length;
                    string candidate = Openers[idx];
                    if (!recent.Contains(candidate)) { chosen = candidate; _sequence[key] = idx + 1; break; }
                }
                if (chosen == null) { chosen = Openers[seq % Openers.Length]; _sequence[key] = seq + 1; }
                recent.Enqueue(chosen);
                while (recent.Count > LruSize) recent.Dequeue();
                opener = chosen;
                closer = Closers[(seq + incidentId) % Closers.Length];
            }
            string unit = GetCallSign(service) + incidentId.ToString(CultureInfo.InvariantCulture);
            string extra = string.IsNullOrWhiteSpace(detail) ? string.Empty : " " + detail.Trim();
            string body = opener + " " + unit + ", " + phrase + extra + ".";
            // Reference to the emergency number appears on dispatch (slot [datos reales]).
            if (string.Equals(action, "dispatch", StringComparison.OrdinalIgnoreCase)) body += " Central " + GetEmergencyNumber(service) + ".";
            return (body + closer).Trim();
        }

        /// <summary>True if the last N=8 composed phrases for this service+action contain no duplicate template.</summary>
        public int RecentCount(string service, string action)
        {
            lock (_sync)
            {
                Queue<string> q;
                return _recent.TryGetValue((service ?? "police") + "|" + action, out q) ? q.Count : 0;
            }
        }
    }

    public enum EmergencyState { Requested = 0, Dispatched = 1, EnRoute = 2, Arrived = 3, Working = 4, Departing = 5, Completed = 6, Failed = 7 }
    public enum EmergencyService { Police = 0, Fire = 1, Ems = 2, Forensics = 3, Tow = 4 }

    public sealed class EmergencyIncident
    {
        public long Id { get; internal set; }
        public EmergencyService Service { get; internal set; }
        public string UnitId { get; internal set; }
        public EmergencyState State { get; internal set; }
        public double DistanceMeters { get; internal set; }
        public double SpeedMps { get; internal set; }
        public DateTime DispatchedUtc { get; internal set; }
        public DateTime StallSinceUtc { get; internal set; }
        public DateTime DepartingUtc { get; internal set; }
        public bool RelocateRequested { get; internal set; }
        public bool RerouteRequested { get; internal set; }
        public string LastAction { get; internal set; }
    }

    /// <summary>
    /// Emergency service FSM: Requested -> Dispatched -> EnRoute -> Arrived -> Working -> Departing -> Completed|Failed.
    /// Includes a stall watchdog (10 s reroute / 35 s relocate / 120 s timeout) and strict global limits (6 vehicles / 14 peds).
    /// Engine-independent: the RAGE resource calls this core and is responsible for spawning/cleaning entities.
    /// </summary>
    public sealed class EcoEmergencyDispatchCore
    {
        public const int MaxVehicles = 6;
        public const int MaxPeds = 14;
        public const double StallRerouteSeconds = 10d;
        public const double StallRelocateSeconds = 35d;
        public const double MaxTimeoutSeconds = 120d;
        public const double DepartTimeoutSeconds = 90d;
        public const double ArrivalDistanceMeters = 25d;
        public const int HistoryLimit = 64;

        private readonly object _sync = new object();
        private readonly Dictionary<long, EmergencyIncident> _active = new Dictionary<long, EmergencyIncident>();
        private readonly Queue<EmergencyIncident> _history = new Queue<EmergencyIncident>();
        private long _nextId = 1;
        private int _vehicles;
        private int _peds;
        private int _maxVehicles = MaxVehicles;
        private int _maxPeds = MaxPeds;
        private double _departTimeoutSeconds = DepartTimeoutSeconds;
        private double _enRouteTimeoutSeconds = MaxTimeoutSeconds;

        public int MaxVehiclesLimit { get { lock (_sync) return _maxVehicles; } }
        public int MaxPedsLimit { get { lock (_sync) return _maxPeds; } }
        public double DepartTimeoutLimitSeconds { get { lock (_sync) return _departTimeoutSeconds; } }
        public double EnRouteTimeoutLimitSeconds { get { lock (_sync) return _enRouteTimeoutSeconds; } }

        /// <summary>Applies the policy limits from config.json (clamped to safe ranges).</summary>
        public void Configure(int maxVehicles, int maxPeds, double departTimeoutSeconds, double enRouteTimeoutSeconds)
        {
            lock (_sync)
            {
                _maxVehicles = Math.Max(1, Math.Min(50, maxVehicles));
                _maxPeds = Math.Max(1, Math.Min(100, maxPeds));
                _departTimeoutSeconds = Math.Max(10d, Math.Min(600d, departTimeoutSeconds));
                _enRouteTimeoutSeconds = Math.Max(10d, Math.Min(900d, enRouteTimeoutSeconds));
            }
        }

        public int ActiveCount { get { lock (_sync) return _active.Count; } }
        public List<EmergencyIncident> GetActiveSnapshot() { lock (_sync) return new List<EmergencyIncident>(_active.Values); }
        public int HistoryCount { get { lock (_sync) return _history.Count; } }
        public int UsedVehicles { get { lock (_sync) return _vehicles; } }
        public int UsedPeds { get { lock (_sync) return _peds; } }

        public EmergencyIncident Get(long id) { lock (_sync) { EmergencyIncident i; if (_active.TryGetValue(id, out i)) return i; foreach (EmergencyIncident h in _history) if (h.Id == id) return h; return null; } }

        public EmergencyIncident Request(EmergencyService service)
        {
            lock (_sync)
            {
                EmergencyIncident incident = new EmergencyIncident { Id = _nextId++, Service = service, State = EmergencyState.Requested, LastAction = "requested" };
                _active[incident.Id] = incident;
                return incident;
            }
        }

        private int PedsFor(EmergencyService service)
        {
            return service == EmergencyService.Fire || service == EmergencyService.Ems ? 2 : 1;
        }

        public bool Dispatch(long id, string unitId, DateTime nowUtc, out string error)
        {
            error = null;
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i)) { error = "incidente inexistente"; return false; }
                if (i.State != EmergencyState.Requested) { error = "estado inválido para despachar"; return false; }
                int peds = PedsFor(i.Service);
                if (_vehicles + 1 > _maxVehicles || _peds + peds > _maxPeds) { error = "límite de entidades alcanzado"; return false; }
                _vehicles++; _peds += peds;
                i.UnitId = unitId ?? string.Empty;
                i.State = EmergencyState.Dispatched;
                i.DispatchedUtc = nowUtc;
                i.StallSinceUtc = DateTime.MinValue;
                i.LastAction = "dispatched";
                return true;
            }
        }

        /// <summary>Called when the reserved unit starts moving: Dispatched -> EnRoute.</summary>
        public bool MarkEnRoute(long id, DateTime nowUtc)
        {
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i) || i.State != EmergencyState.Dispatched) return false;
                i.State = EmergencyState.EnRoute;
                i.StallSinceUtc = DateTime.MinValue;
                i.LastAction = "enroute";
                return true;
            }
        }

        public string Watchdog(long id, double speedMps, double distanceMeters, DateTime nowUtc)
        {
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i)) return "none";
                i.SpeedMps = speedMps;
                i.DistanceMeters = distanceMeters;
                if (i.State == EmergencyState.Dispatched && speedMps >= 1d)
                {
                    i.State = EmergencyState.EnRoute;
                    i.StallSinceUtc = nowUtc;
                    i.LastAction = "enroute";
                }
                if (i.State == EmergencyState.EnRoute && distanceMeters <= ArrivalDistanceMeters)
                {
                    i.State = EmergencyState.Arrived;
                    i.RerouteRequested = false;
                    i.RelocateRequested = false;
                    i.StallSinceUtc = DateTime.MinValue;
                    i.LastAction = "arrived";
                    return "arrived";
                }
                if (i.State == EmergencyState.EnRoute && (nowUtc - i.DispatchedUtc).TotalSeconds >= _enRouteTimeoutSeconds)
                {
                    FailLocked(i, "timeout");
                    return "timeout";
                }
                if (i.State == EmergencyState.Departing && (nowUtc - i.DepartingUtc).TotalSeconds >= _departTimeoutSeconds)
                {
                    FailLocked(i, "depart_timeout");
                    return "depart_timeout";
                }
                // Stall watchdog only applies while the unit is expected to be moving (A-03).
                if (i.State == EmergencyState.EnRoute || i.State == EmergencyState.Departing)
                {
                    if (speedMps < 1d)
                    {
                        if (i.StallSinceUtc == DateTime.MinValue) i.StallSinceUtc = nowUtc;
                        double stalled = (nowUtc - i.StallSinceUtc).TotalSeconds;
                        if (stalled >= StallRelocateSeconds)
                        {
                            i.RelocateRequested = true;
                            i.LastAction = "relocate";
                            return "relocate";
                        }
                        if (stalled >= StallRerouteSeconds)
                        {
                            i.RerouteRequested = true;
                            i.LastAction = "reroute";
                            return "reroute";
                        }
                    }
                    else
                    {
                        i.StallSinceUtc = DateTime.MinValue;
                        i.RerouteRequested = false;
                    }
                }
                return "none";
            }
        }

        public bool MarkWorking(long id)
        {
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i) || i.State != EmergencyState.Arrived) return false;
                i.State = EmergencyState.Working; i.LastAction = "working"; return true;
            }
        }

        public bool MarkDeparting(long id, DateTime nowUtc)
        {
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i) || (i.State != EmergencyState.Working && i.State != EmergencyState.Arrived)) return false;
                i.State = EmergencyState.Departing; i.LastAction = "departing"; i.StallSinceUtc = DateTime.MinValue; i.DepartingUtc = nowUtc; return true;
            }
        }

        public bool Complete(long id)
        {
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i)) return false;
                if (i.State == EmergencyState.Completed || i.State == EmergencyState.Failed) return false;
                ReleaseLocked(i);
                i.State = EmergencyState.Completed; i.LastAction = "completed";
                MoveToHistoryLocked(i);
                return true;
            }
        }

        public bool Fail(long id, string reason)
        {
            lock (_sync)
            {
                EmergencyIncident i;
                if (!_active.TryGetValue(id, out i)) return false;
                FailLocked(i, reason);
                return true;
            }
        }

        private void FailLocked(EmergencyIncident i, string reason)
        {
            if (i.State != EmergencyState.Failed && i.State != EmergencyState.Completed) ReleaseLocked(i);
            i.State = EmergencyState.Failed;
            i.LastAction = "failed:" + (reason ?? "unknown");
            MoveToHistoryLocked(i);
        }

        private void MoveToHistoryLocked(EmergencyIncident i)
        {
            _active.Remove(i.Id);
            _history.Enqueue(i);
            while (_history.Count > HistoryLimit) _history.Dequeue();
        }

        private void ReleaseLocked(EmergencyIncident i)
        {
            if (i.UnitId == null && i.DispatchedUtc == DateTime.MinValue) return;
            if (_vehicles > 0) _vehicles--;
            int peds = PedsFor(i.Service);
            _peds = Math.Max(0, _peds - peds);
            i.UnitId = string.Empty;
            i.DispatchedUtc = DateTime.MinValue;
        }
    }
}
