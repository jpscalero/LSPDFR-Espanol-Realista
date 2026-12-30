using System;
using System.Collections.Generic;
using EcoCore.API;

namespace EcoCore.Resources.EcoAmbientAI
{
    /// <summary>Spanish demarcation by GTA V zone code. CNP = 091 city, PL = 092 local police, GC = 062 Guardia Civil/ATGC.</summary>
    public static class AmbientZoneResolver
    {
        private static readonly HashSet<string> CnpZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ALTA","BURTON","CHAMH","DOWNT","DTVINE","EAST_V","HAWICK","KOREAT","LMESA","MIRR","PBOX","RANCHO","SKID","STRAW","TEXTI","VINE","WVINE"
        };
        private static readonly HashSet<string> PlZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BEACH","DELBE","DELPE","MORN","PBLUFF","RICHM","ROCKF","VCANA","VESP"
        };
        private static readonly HashSet<string> GcZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ARMYB","BHAMCA","BRADP","BRADT","CALAFB","CANNY","CCREAK","CHIL","CHU","CMSW","CYPRE","DESRT","EBURO","ELGORL","ELYSIAN",
            "GALFISH","GRAPES","GREATC","HARMO","HUMLAB","JAIL","LAGO","LOSPUER","MTCHIL","MURRI","NCHU","PALCOV","PALETO","PALFOR",
            "PALHIGH","PROCOB","RGLEN","RT68","SANCHIA","SANDY","SLAB","TATAMO","TONGVAH","TONGVAV","WINDF","ZANCUDO","ZQ_UAR"
        };

        private static readonly HashSet<string> AtgcZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PALHIGH", "SENORA", "CHIL", "TATIAMO", "LACT", "OBSERV", "GREASY"
        };

        private static readonly string[] CnpModels = { "police", "c4stella", "cnpleon", "cnpaltea", "cnpjumpy", "police4", "police3", "policeb" };
        private static readonly string[] PlModels = { "police2", "pmmc4", "pmmaltea", "pmmjumpy", "pmmleon", "pmmpathf", "policeb" };
        private static readonly string[] GcModels = { "sheriff", "sheriff2", "pranger", "pathfigc", "pathfigar", "pathfiff", "gcaltea", "gcjumpy", "gcmondeo", "gcbmw" };
        private static readonly string[] AtgcModels = { "zafiradgt", "gcbmw", "atgcleon", "atgcmond", "atgcjumpy", "pathfigc" };

        /// <summary>Returns "CNP", "PL", "GC" or "ATGC". Unknown zones default to CNP (city) unless the profile says otherwise.</summary>
        public static string AgencyForZone(string zoneCode)
        {
            string z = (zoneCode ?? string.Empty).Trim().ToUpperInvariant();
            if (AtgcZones.Contains(z)) return "ATGC";
            if (GcZones.Contains(z)) return "GC";
            if (PlZones.Contains(z)) return "PL";
            return "CNP";
        }

        public static string ServiceCode(string agency)
        {
            switch ((agency ?? string.Empty).ToUpperInvariant())
            {
                case "GC":
                case "ATGC": return "062";
                case "PL": return "092";
                default: return "091";
            }
        }

        public static string AgencyLabel(string agency)
        {
            switch ((agency ?? string.Empty).ToUpperInvariant())
            {
                case "ATGC": return "Guardia Civil de Tráfico (ATGC)";
                case "GC": return "Guardia Civil / Rural";
                case "PL": return "Policía Local";
                default: return "Policía Nacional";
            }
        }

        public static string[] ModelsFor(string agency)
        {
            switch ((agency ?? string.Empty).ToUpperInvariant())
            {
                case "ATGC": return (string[])AtgcModels.Clone();
                case "GC": return (string[])GcModels.Clone();
                case "PL": return (string[])PlModels.Clone();
                default: return (string[])CnpModels.Clone();
            }
        }

        public static IReadOnlyCollection<string> KnownZones
        {
            get
            {
                List<string> all = new List<string>();
                all.AddRange(CnpZones); all.AddRange(PlZones); all.AddRange(GcZones);
                return all;
            }
        }
    }

    public enum AmbientStage { Idle = 0, Dispatched = 1, EnRoute = 2, OnScene = 3, Escalated = 4, Resolving = 5, Clearing = 6, Completed = 7, Failed = 8 }

    public enum AmbientScenario
    {
        ArrestWarrantES = 0,
        CitizenAssistES = 1,
        StreetBrawlES = 2,
        TrafficAccidentES = 3,
        FalseAlarmES = 4,
        ArmedDisturbanceES = 5,
        RadSpeedTrapAtgc = 6,
        AlcoholCheckpointGc = 7,
        UrbanRobberyCnpPmm = 8,
        RuralSepronaPoaching = 9,
        DomesticUrgency091 = 10,
        MultiAgencyCrashSamur = 11
    }

    public sealed class AmbientSettings
    {
        public bool Enabled = true;
        public bool AmbientResponseEnabled = true;
        public bool StandingUnitsEnabled = true;
        public bool RejectedCalloutAiEnabled = true;
        public int MinIntervalSeconds = 180;
        public int MaxIntervalSeconds = 300;
        public int MinDistanceMeters = 200;
        public int MaxDistanceMeters = 420;
        public int EscalationProbabilityPercent = 35;
        public int AirSupportProbabilityPercent = 25;
        public int MaxActiveIncidents = 2;
        public int MaxStandingUnits = 2;
        public int MaxAmbientVehicles = 3;
        public int MaxAmbientPeds = 8;
        public string AttachKey = "F7";
        public bool UseSpanishAgenciesByZone = true;
    }

    public static class AmbientScenarios
    {
        public static readonly AmbientScenario[] All =
        {
            AmbientScenario.ArrestWarrantES, AmbientScenario.CitizenAssistES, AmbientScenario.StreetBrawlES,
            AmbientScenario.TrafficAccidentES, AmbientScenario.FalseAlarmES, AmbientScenario.ArmedDisturbanceES,
            AmbientScenario.RadSpeedTrapAtgc, AmbientScenario.AlcoholCheckpointGc, AmbientScenario.UrbanRobberyCnpPmm,
            AmbientScenario.RuralSepronaPoaching, AmbientScenario.DomesticUrgency091, AmbientScenario.MultiAgencyCrashSamur
        };

        public static string DisplayName(AmbientScenario scenario)
        {
            switch (scenario)
            {
                case AmbientScenario.ArrestWarrantES: return "Identificación y orden de detención";
                case AmbientScenario.CitizenAssistES: return "Auxilio ciudadano en vía pública";
                case AmbientScenario.StreetBrawlES: return "Riña en vía pública";
                case AmbientScenario.TrafficAccidentES: return "Accidente de tráfico leve";
                case AmbientScenario.FalseAlarmES: return "Aviso por falsa alarma";
                case AmbientScenario.RadSpeedTrapAtgc: return "Control de velocidad cinemómetro (ATGC)";
                case AmbientScenario.AlcoholCheckpointGc: return "Control preventivo alcoholemia y drogas";
                case AmbientScenario.UrbanRobberyCnpPmm: return "Hurto/robo con coordinación CNP 091 y PMM 092";
                case AmbientScenario.RuralSepronaPoaching: return "Actuación medioambiental rural SEPRONA (062)";
                case AmbientScenario.DomesticUrgency091: return "Requerimiento urgente domiciliario (091)";
                case AmbientScenario.MultiAgencyCrashSamur: return "Siniestro vial grave con SAMUR y Bomberos";
                default: return "Altercado grave con posible huida";
            }
        }

        public static string Key(AmbientScenario scenario)
        {
            return scenario.ToString();
        }
    }

    public sealed class AmbientIncident
    {
        public long Id;
        public AmbientScenario Scenario;
        public string Zone = string.Empty;
        public string Agency = "CNP";
        public AmbientStage Stage = AmbientStage.Idle;
        public EcoVector3 Target;
        public int UnitHandle;
        public DateTime CreatedUtc;
        public DateTime NextStepUtc = DateTime.MinValue;
        public bool Standing;
        public bool Escalated;
        public bool PlayerAttached;
        public bool RequiresAirSupport;
    }

    /// <summary>
    /// Pure ambient incident state machine. No threads, no GameFiber, no Rage types.
    /// Valid flow: Idle -> Dispatched -> EnRoute -> OnScene -> Escalated|Resolving -> Clearing -> Completed|Failed.
    /// </summary>
    public sealed class AmbientCoordinator
    {
        private readonly object _sync = new object();
        private readonly List<AmbientIncident> _incidents = new List<AmbientIncident>();
        private readonly Queue<KeyValuePair<string, EcoVector3>> _rejected = new Queue<KeyValuePair<string, EcoVector3>>();
        private readonly Random _random;
        private AmbientSettings _settings;
        private long _sequence;
        private int _standing;
        private DateTime _nextAmbientUtc = DateTime.MinValue;

        public AmbientCoordinator(AmbientSettings settings = null, int seed = 20261229)
        {
            _settings = settings ?? new AmbientSettings();
            _random = new Random(seed);
        }

        public AmbientSettings Settings { get { lock (_sync) return _settings; } }
        public int ActiveCount { get { lock (_sync) return _incidents.Count; } }
        public int StandingCount { get { lock (_sync) return _standing; } }
        public int PendingRejectedCount { get { lock (_sync) return _rejected.Count; } }
        public DateTime NextAmbientUtc { get { lock (_sync) return _nextAmbientUtc; } }
        public IList<AmbientIncident> Snapshot() { lock (_sync) return new List<AmbientIncident>(_incidents); }

        public void Configure(AmbientSettings settings)
        {
            if (settings == null) return;
            lock (_sync)
            {
                _settings = settings;
                if (_standing > settings.MaxStandingUnits) _standing = settings.MaxStandingUnits;
            }
        }

        public AmbientIncident Start(AmbientScenario scenario, string zone, EcoVector3 target, DateTime nowUtc, bool standing = false)
        {
            lock (_sync)
            {
                if (_incidents.Count >= Math.Max(1, _settings.MaxActiveIncidents)) return null;
                if (standing && _standing >= _settings.MaxStandingUnits) return null;
                AmbientIncident inc = new AmbientIncident
                {
                    Id = ++_sequence,
                    Scenario = scenario,
                    Zone = zone ?? string.Empty,
                    Agency = _settings.UseSpanishAgenciesByZone ? AmbientZoneResolver.AgencyForZone(zone) : "CNP",
                    Target = target,
                    CreatedUtc = nowUtc,
                    Standing = standing,
                    Stage = AmbientStage.Idle
                };
                _incidents.Add(inc);
                if (standing) _standing++;
                return inc;
            }
        }

        public bool TryStartNextAmbient(AmbientScenario scenario, string zone, EcoVector3 target, DateTime nowUtc)
        {
            lock (_sync)
            {
                if (!_settings.Enabled || !_settings.AmbientResponseEnabled) return false;
                if (nowUtc < _nextAmbientUtc) return false;
                if (_incidents.Count >= Math.Max(1, _settings.MaxActiveIncidents)) return false;
                _nextAmbientUtc = nowUtc.AddSeconds(RollIntervalLocked());
                return StartLocked(scenario, zone, target, nowUtc, false);
            }
        }

        private int RollIntervalLocked()
        {
            int min = Math.Max(1, _settings.MinIntervalSeconds);
            int max = Math.Max(min, _settings.MaxIntervalSeconds);
            return _random.Next(min, max + 1);
        }

        private bool StartLocked(AmbientScenario scenario, string zone, EcoVector3 target, DateTime nowUtc, bool standing)
        {
            if (_incidents.Count >= Math.Max(1, _settings.MaxActiveIncidents)) return false;
            if (standing && _standing >= _settings.MaxStandingUnits) return false;
            AmbientIncident inc = new AmbientIncident
            {
                Id = ++_sequence,
                Scenario = scenario,
                Zone = zone ?? string.Empty,
                Agency = _settings.UseSpanishAgenciesByZone ? AmbientZoneResolver.AgencyForZone(zone) : "CNP",
                Target = target,
                CreatedUtc = nowUtc,
                Standing = standing,
                Stage = AmbientStage.Idle
            };
            _incidents.Add(inc);
            if (standing) _standing++;
            return true;
        }

        public bool Advance(long id, AmbientStage next, DateTime nowUtc)
        {
            lock (_sync)
            {
                AmbientIncident inc = FindLocked(id);
                if (inc == null || !IsValidTransition(inc.Stage, next)) return false;
                inc.Stage = next;
                if (next == AmbientStage.OnScene) inc.NextStepUtc = nowUtc.AddSeconds(8d);
                else if (next == AmbientStage.Resolving) inc.NextStepUtc = nowUtc.AddSeconds(10d);
                else if (next == AmbientStage.Clearing) inc.NextStepUtc = nowUtc.AddSeconds(2d);
                return true;
            }
        }

        public static bool IsValidTransition(AmbientStage from, AmbientStage to)
        {
            switch (from)
            {
                case AmbientStage.Idle: return to == AmbientStage.Dispatched || to == AmbientStage.Failed;
                case AmbientStage.Dispatched: return to == AmbientStage.EnRoute || to == AmbientStage.Failed;
                case AmbientStage.EnRoute: return to == AmbientStage.OnScene || to == AmbientStage.Failed;
                case AmbientStage.OnScene: return to == AmbientStage.Escalated || to == AmbientStage.Resolving || to == AmbientStage.Failed;
                case AmbientStage.Escalated: return to == AmbientStage.Resolving || to == AmbientStage.Clearing || to == AmbientStage.Failed;
                case AmbientStage.Resolving: return to == AmbientStage.Clearing || to == AmbientStage.Failed;
                case AmbientStage.Clearing: return to == AmbientStage.Completed || to == AmbientStage.Failed;
                default: return false;
            }
        }

        public bool Finish(long id, AmbientStage final, DateTime nowUtc)
        {
            lock (_sync)
            {
                AmbientIncident inc = FindLocked(id);
                if (inc == null) return false;
                if (final != AmbientStage.Completed && final != AmbientStage.Failed) return false;
                if (!IsValidTransition(inc.Stage, final) && inc.Stage != AmbientStage.Completed && inc.Stage != AmbientStage.Failed) return false;
                inc.Stage = final;
                if (inc.Standing) { _standing = Math.Max(0, _standing - 1); inc.Standing = false; }
                _incidents.Remove(inc);
                return true;
            }
        }

        public bool AbortAll()
        {
            lock (_sync)
            {
                if (_incidents.Count == 0) return false;
                _incidents.Clear();
                _standing = 0;
                return true;
            }
        }

        /// <summary>Releases ownership immediately (arrested, cuffed or pursuit ped) to avoid CPedCache/StopThePed races.</summary>
        public bool ReleaseImmediately(long id)
        {
            lock (_sync)
            {
                AmbientIncident inc = FindLocked(id);
                if (inc == null) return false;
                inc.Stage = AmbientStage.Completed;
                if (inc.Standing) { _standing = Math.Max(0, _standing - 1); inc.Standing = false; }
                _incidents.Remove(inc);
                return true;
            }
        }

        public bool SetUnitHandle(long id, int handle)
        {
            lock (_sync)
            {
                AmbientIncident inc = FindLocked(id);
                if (inc == null) return false;
                inc.UnitHandle = handle;
                return true;
            }
        }

        public bool TryAttach(long id)
        {
            lock (_sync)
            {
                AmbientIncident inc = FindLocked(id);
                if (inc == null) return false;
                inc.PlayerAttached = true;
                return true;
            }
        }

        public bool RollEscalation() { lock (_sync) return _random.Next(0, 100) < Clamp(_settings.EscalationProbabilityPercent); }
        public bool RollAirSupport() { lock (_sync) return _random.Next(0, 100) < Clamp(_settings.AirSupportProbabilityPercent); }
        public int RollScenario(int maxExclusive) { lock (_sync) return _random.Next(0, Math.Max(1, maxExclusive)); }

        private static int Clamp(int value) { return value < 0 ? 0 : value > 100 ? 100 : value; }

        public void EnqueueRejected(string zone, EcoVector3 target)
        {
            lock (_sync)
            {
                if (!_settings.Enabled || !_settings.RejectedCalloutAiEnabled) return;
                if (_rejected.Count >= 8) return;
                _rejected.Enqueue(new KeyValuePair<string, EcoVector3>(zone ?? string.Empty, target));
            }
        }

        public bool TryDequeueRejected(out string zone, out EcoVector3 target)
        {
            lock (_sync)
            {
                if (_rejected.Count == 0) { zone = null; target = new EcoVector3(); return false; }
                KeyValuePair<string, EcoVector3> pair = _rejected.Dequeue();
                zone = pair.Key;
                target = pair.Value;
                return true;
            }
        }

        public int TryStanding()
        {
            lock (_sync)
            {
                if (!_settings.Enabled || !_settings.StandingUnitsEnabled) return -1;
                if (_standing >= _settings.MaxStandingUnits) return -1;
                _standing++;
                return _standing;
            }
        }

        private AmbientIncident FindLocked(long id)
        {
            for (int i = 0; i < _incidents.Count; i++) if (_incidents[i].Id == id) return _incidents[i];
            return null;
        }
    }
}
