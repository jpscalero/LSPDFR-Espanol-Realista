using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoTraffic
{
    /// <summary>Dual radar with fastest lock, periodic ALPR and breath/drug/FST sobriety tests.</summary>
    public sealed class EcoTrafficResource : IEcoResource
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, DateTime> _alprCooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private sealed class Lookup
        {
            public string Plate, Model, Type, Detail, Owner;
        }
        private readonly PlateLookupCache<Lookup> _plateCache = new PlateLookupCache<Lookup>(256);
        private readonly ConcurrentQueue<Lookup> _lookupResults = new ConcurrentQueue<Lookup>();
        private readonly List<Task> _lookups = new List<Task>();
        private IReadOnlyList<EcoVehicleInfo> _snapshot = new EcoVehicleInfo[0];
        private DateTime _nextSnapshot, _nextPrune;
        private int _alprCursor;
        private volatile bool _stopped;
        private readonly Dictionary<string, DateTime> _lockCooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _alertLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private bool _radarActive = true;
        private EcoKey _toggleKey = EcoKey.None;
        private double _speedLimitMph = 35d;
        private double _speedLimitKmh = 50d;
        private double _speedTolerance = 2d;
        private float _radarRadius = 60f;
        private double _beamAngleDegrees = 15d;
        private bool _frontRadar = true;
        private bool _rearRadar = true;
        private bool _fastestLock = true;
        private bool _hudEnabled = true;
        private bool _alprEnabled = true;
        private int _alprIntervalMs = 750;
        private float _alprRadius = 25f;
        private int _alprCooldownSeconds = 30;
        private int _lockCooldownSeconds = 10;
        private string _officer = "1-ADAM-12";
        private DateTime _nextAlprUtc = DateTime.MinValue;
        private DateTime _nextRadarUtc = DateTime.MinValue;
        private DateTime _nextHudUtc = DateTime.MinValue;
        private double _lastLockSpeed;
        private DateTime _lastLockUtc = DateTime.MinValue;
        private bool _lastLockFront = true;
        private string _lastAlertType = string.Empty;
        private string _lastAlertPlate = string.Empty;
        private DateTime _lastAlertUtc = DateTime.MinValue;
        private bool _alprWarned;
        private readonly StringBuilder _hudBuilder = new StringBuilder(96);

        public string ResourceName { get { return "EcoTraffic"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public bool IsRadarActive { get { lock (_sync) return _radarActive; } }
        public double LastLockSpeed { get { lock (_sync) return _lastLockSpeed; } }
        public string LastAlertType { get { lock (_sync) return _lastAlertType; } }
        public string LastAlertPlate { get { lock (_sync) return _lastAlertPlate; } }

        public void OnLoad(IEcoCore core)
        {
            _stopped=false;
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            LoadContent();
            ApplyConfig();
            _nextPrune = DateTime.UtcNow.AddSeconds(60d);
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Events.Subscribe<CalloutStartedEvent>(OnCalloutStarted);
            core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted);
            core.Log.Info("EcoTraffic ready. Radar " + (_radarActive ? "on" : "off") + ", ALPR " + (_alprEnabled ? "on" : "off") + ".");
        }

        public void OnUnload()
        {
            _stopped=true;
            try { Task.WaitAll(_lookups.ToArray()); } catch { }
            _lookups.Clear();
            _plateCache.Clear();
            _alprCooldown.Clear(); _lockCooldown.Clear();
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                if (_toggleKey != EcoKey.None && LspdfrBridge.IsKeyPressed(_toggleKey))
                {
                    bool state;
                    lock (_sync) { _radarActive = !_radarActive; state = _radarActive; }
                    _core.Log.Info("EcoTraffic radar/overlay: " + (state ? "ON" : "OFF"));
                }

                bool active;
                lock (_sync) active = _radarActive;
                if (!active) return;

                DateTime now = DateTime.UtcNow;
                DrainLookups(now);
                if (now>=_nextPrune)
                {
                    _nextPrune=now.AddSeconds(60);
                    PruneCooldown(_alprCooldown,now); PruneCooldown(_lockCooldown,now);
                    _lookups.RemoveAll(t => t.IsCompleted);
                }
                bool runRadar = now >= _nextRadarUtc;
                bool runAlpr = _alprEnabled && now >= _nextAlprUtc;
                if (runRadar || runAlpr)
                {
                    if (now>=_nextSnapshot)
                    {
                        // Cached snapshot: the native vehicle-pool query runs every 1200 ms instead of every radar pass.
                        _snapshot=LspdfrBridge.GetNearbyVehicles(Math.Max(_radarRadius,_alprRadius));
                        _nextSnapshot=now.AddMilliseconds(1200);
                    }
                    IReadOnlyList<EcoVehicleInfo> vehicles=_snapshot;
                    EcoVector3 playerPos = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
                    if (runRadar)
                    {
                        _nextRadarUtc = now.AddMilliseconds(300);
                        UpdateRadar(vehicles, playerPos, now);
                    }
                    if (runAlpr)
                    {
                        UpdateAlpr(vehicles, playerPos, now);
                    }
                }
                if (_hudEnabled && now >= _nextHudUtc)
                {
                    _nextHudUtc = now.AddMilliseconds(500);
                    UpdateHud(now);
                }
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoTraffic tick: " + ex.Message);
            }
        }

        private static void PruneCooldown(Dictionary<string,DateTime> entries,DateTime now)
        {
            var expired=new List<string>();
            foreach (var pair in entries) if (pair.Value<=now) expired.Add(pair.Key);
            foreach (string key in expired) entries.Remove(key);
        }

        private void DrainLookups(DateTime now)
        {
            Lookup result;
            for (int i=0;i<1 && _lookupResults.TryDequeue(out result);i++)
            {
                _plateCache.Put(result.Plate,result,now.AddSeconds(15));
                PublishLookup(result,now);
            }
        }

        private void PublishLookup(Lookup result,DateTime now)
        {
            if (string.IsNullOrEmpty(result.Type)) return;
            lock (_sync)
            {
                _lastAlertType=result.Type; _lastAlertPlate=result.Plate; _lastAlertUtc=now;
            }
            _nextHudUtc=DateTime.MinValue;
            _core.Events.Publish(new AlprAlertEvent(result.Plate,result.Type,result.Detail,result.Owner ?? "",result.Model));
            _core.Log.Info("ALPR alert "+result.Plate+": "+result.Type+" - "+result.Detail);
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void LoadContent()
        {
            object parsed = EcoContent.LoadJson(typeof(EcoTrafficResource).Assembly, _core != null ? _core.ResourceDirectory : null, "data/traffic.json", "EcoCore.Resources.EcoTraffic.data.traffic.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            Dictionary<string, object> alerts = EcoJson.AsObject(root.ContainsKey("alerts") ? root["alerts"] : null);
            _alertLabels["stolen"] = EcoJson.GetString(alerts, "stolen", "Stolen vehicle");
            _alertLabels["bolo"] = EcoJson.GetString(alerts, "bolo", "Active BOLO");
            _alertLabels["warrant"] = EcoJson.GetString(alerts, "warrant", "Active warrant");
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _radarActive = _config.GetBool("radarEnabled", true);
            _toggleKey = EcoKeys.Parse(_config.GetString("toggleKey", "None"), EcoKey.None);
            _speedLimitMph = _config.GetDouble("speedLimitMph", 35d, 5d, 200d);
            _speedLimitKmh = _config.GetDouble("speedLimitKmh", 50d, 5d, 300d);
            _speedTolerance = _config.GetDouble("speedTolerance", 2d, 0d, 50d);
            _radarRadius = (float)_config.GetDouble("radarRadiusMeters", 60d, 5d, 300d);
            _beamAngleDegrees = _config.GetDouble("beamAngleDegrees", 15d, 3d, 60d);
            _frontRadar = _config.GetBool("frontRadar", true);
            _rearRadar = _config.GetBool("rearRadar", true);
            _fastestLock = _config.GetBool("fastestLock", true);
            _hudEnabled = _config.GetBool("hudEnabled", true);
            _alprEnabled = _config.GetBool("alprEnabled", true);
            _alprIntervalMs = _config.GetInt("alprIntervalMs", 750, 100, 60000);
            _alprRadius = (float)_config.GetDouble("alprRadiusMeters", 25d, 5d, 200d);
            _alprCooldownSeconds = _config.GetInt("alprCooldownSeconds", 30, 1, 3600);
            _lockCooldownSeconds = _config.GetInt("lockCooldownSeconds", 10, 1, 3600);
            _officer = _config.GetString("defaultOfficer", "1-ADAM-12");
        }

        private double SpeedLimit
        {
            get
            {
                IEcoProfile profile = _core != null ? _core.Profile : null;
                bool mph = profile != null && string.Equals(profile.SpeedUnit, "mph", StringComparison.OrdinalIgnoreCase);
                return mph ? _speedLimitMph : _speedLimitKmh;
            }
        }

        private string SpeedUnit
        {
            get
            {
                IEcoProfile profile = _core != null ? _core.Profile : null;
                return profile != null && !string.IsNullOrWhiteSpace(profile.SpeedUnit) ? profile.SpeedUnit : "km/h";
            }
        }

        private double ConvertSpeed(float metersPerSecond)
        {
            bool mph = string.Equals(SpeedUnit, "mph", StringComparison.OrdinalIgnoreCase);
            return metersPerSecond * (mph ? 2.23694d : 3.6d);
        }

        private void UpdateRadar(IReadOnlyList<EcoVehicleInfo> vehicles, EcoVector3 playerPos, DateTime now)
        {
            if (vehicles == null || vehicles.Count == 0) return;
            double limit = SpeedLimit;
            double threshold = limit + _speedTolerance;
            EcoVector3 forward = LspdfrBridge.GetPlayerForwardVector();
            double fx = forward.X, fy = forward.Y;
            double length = Math.Sqrt(fx * fx + fy * fy);
            if (length < 0.0001d) { fx = 0d; fy = 1d; length = 1d; }
            fx /= length; fy /= length;
            double tanBeam = Math.Tan(_beamAngleDegrees * Math.PI / 180d);
            EcoVehicleInfo best = null;
            double bestSpeed = 0d;
            double bestDistance = 0d;
            bool bestFront = true;
            for (int i = 0; i < vehicles.Count; i++)
            {
                EcoVehicleInfo v = vehicles[i];
                if (v == null || v.IsPlayerVehicle) continue;
                double dx = v.Position.X - playerPos.X;
                double dy = v.Position.Y - playerPos.Y;
                double along = dx * fx + dy * fy;
                double lateral = Math.Abs(-dx * fy + dy * fx);
                double distance = Math.Abs(along);
                if (distance < 1.0d) continue;
                bool front = along >= 0d;
                if (front && !_frontRadar) continue;
                if (!front && !_rearRadar) continue;
                // Radar beam: only vehicles inside a cone around the player's heading.
                if (lateral > Math.Max(2.0d, distance * tanBeam)) continue;
                double speed = ConvertSpeed(v.Speed);
                if (speed <= threshold) continue;
                if (best == null || (_fastestLock ? speed > bestSpeed : distance < bestDistance))
                {
                    best = v;
                    bestSpeed = speed;
                    bestDistance = distance;
                    bestFront = front;
                }
            }
            if (best == null) return;
            string key = !string.IsNullOrWhiteSpace(best.LicensePlate) ? NormalizePlate(best.LicensePlate) : "#" + best.Handle.ToString(CultureInfo.InvariantCulture);
            lock (_sync)
            {
                DateTime until;
                if (_lockCooldown.TryGetValue(key, out until) && now < until) return;
                _lockCooldown[key] = now.AddSeconds(_lockCooldownSeconds);
                _lastLockSpeed = bestSpeed;
                _lastLockUtc = now;
                _lastLockFront = bestFront;
            }
            _core.Events.Publish(new RadarSpeedLockedEvent(
                NormalizePlate(best.LicensePlate), best.ModelName, bestSpeed, limit, SpeedUnit, bestSpeed - limit, bestFront));
            _core.Log.Info("Radar lock: " + NormalizePlate(best.LicensePlate) + " " + bestSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " " + SpeedUnit + " (límite " + limit.ToString("0", CultureInfo.InvariantCulture) + ", " + (bestFront ? "delante" : "detrás") + ").");
        }

        private void UpdateAlpr(IReadOnlyList<EcoVehicleInfo> vehicles, EcoVector3 playerPos, DateTime now)
        {
            if (!_alprEnabled || vehicles == null || vehicles.Count == 0) return;
            if (now < _nextAlprUtc) return;
            _nextAlprUtc = now.AddMilliseconds(_alprIntervalMs);

            int inspected=0, lookups=0;
            while (inspected<vehicles.Count && inspected<16 && lookups<1)
            {
                int index=(_alprCursor++) % vehicles.Count;
                if (_alprCursor==int.MaxValue) _alprCursor=0;
                inspected++;
                EcoVehicleInfo v = vehicles[index];
                if (v == null || v.IsPlayerVehicle) continue;
                if (v.Position.DistanceTo(playerPos) > _alprRadius) continue;
                string plate = NormalizePlate(v.LicensePlate);
                if (plate.Length == 0) continue;
                lock (_sync)
                {
                    DateTime until;
                    if (_alprCooldown.TryGetValue(plate, out until) && now < until) continue;
                    _alprCooldown[plate] = now.AddSeconds(_alprCooldownSeconds);
                }
                lookups++;
                Lookup cached;
                if (_plateCache.TryGet(plate,now,out cached)) { PublishLookup(cached,now); continue; }
                string model=v.ModelName;
                _lookups.Add(Task.Run(delegate
                {
                    string alertType,detail,owner;
                    EvaluateAlpr(plate,out alertType,out detail,out owner);
                    if (!_stopped) _lookupResults.Enqueue(new Lookup { Plate=plate, Model=model, Type=alertType, Detail=detail, Owner=owner });
                }));
            }
        }

        private bool EvaluateAlpr(string plate, out string alertType, out string detail, out string owner)
        {
            alertType = null;
            detail = null;
            owner = null;
            string model = string.Empty;
            string status = string.Empty;
            try
            {
                EcoRow row = _core.Database.QuerySingle(
                    "SELECT v.owner_identifier, v.model, v.status, " +
                    "(SELECT w.charge FROM rms_warrants w WHERE w.identifier = v.owner_identifier AND w.status = 'active' LIMIT 1) AS warrant_charge, " +
                    "(SELECT b.description FROM rms_bolos b WHERE b.status = 'active' AND (b.plate = @plate OR (v.owner_identifier <> '' AND b.subject = v.owner_identifier)) LIMIT 1) AS bolo_desc " +
                    "FROM (SELECT @plate AS p) q " +
                    "LEFT JOIN rms_vehicles v ON v.plate = q.p",
                    EcoParams.From(new { plate = plate }));
                if (row != null)
                {
                    owner = row.IsNull("owner_identifier") ? string.Empty : row.GetString("owner_identifier");
                    model = row.IsNull("model") ? string.Empty : row.GetString("model");
                    status = row.IsNull("status") ? string.Empty : row.GetString("status");
                    if (string.Equals(status, "stolen", StringComparison.OrdinalIgnoreCase))
                    {
                        alertType = "stolen";
                        detail = Label("stolen") + " | " + model + " | " + plate;
                        return true;
                    }
                    if (!row.IsNull("warrant_charge"))
                    {
                        alertType = "warrant";
                        detail = Label("warrant") + " (" + row.GetString("warrant_charge") + ") | " + owner;
                        return true;
                    }
                    if (!row.IsNull("bolo_desc"))
                    {
                        alertType = "bolo";
                        detail = Label("bolo") + " | " + row.GetString("bolo_desc");
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_alprWarned)
                {
                    _alprWarned = true;
                    if (_core != null) _core.Log.Debug("ALPR sin tablas RMS todavía (EcoRecords no cargado): " + ex.Message);
                }
            }
            return false;
        }

        private string Label(string key)
        {
            string label;
            return _alertLabels.TryGetValue(key, out label) ? label : key;
        }

        private void UpdateHud(DateTime now)
        {
            if (!_hudEnabled) return;
            StringBuilder sb = _hudBuilder;
            sb.Length = 0;
            sb.Append("RADAR ").Append(SpeedLimit.ToString("0", CultureInfo.InvariantCulture)).Append(' ').Append(SpeedUnit);
            double lockSpeed;
            DateTime lockAt;
            bool lockFront;
            lock (_sync) { lockSpeed = _lastLockSpeed; lockAt = _lastLockUtc; lockFront = _lastLockFront; }
            if (lockSpeed > 0d && (now - lockAt).TotalSeconds <= 8d)
                sb.Append(" | LOCK ").Append(lockSpeed.ToString("0", CultureInfo.InvariantCulture)).Append(' ').Append(SpeedUnit).Append(lockFront ? " FRENTE" : " DETRAS");
            sb.Append(" | ALPR ").Append(_alprEnabled ? "ON" : "OFF");
            string alertType, alertPlate;
            DateTime alertAt;
            lock (_sync) { alertType = _lastAlertType; alertPlate = _lastAlertPlate; alertAt = _lastAlertUtc; }
            if (!string.IsNullOrEmpty(alertType) && (now - alertAt).TotalSeconds <= 8)
                sb.Append(" | ").Append(alertType.ToUpperInvariant()).Append(' ').Append(alertPlate);
            LspdfrBridge.DrawHudText("EcoTraffic", sb.ToString(), 0.02f, 0.06f, 0.4f);
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            string arg = (evt.Argument ?? string.Empty).Trim();
            if (command == "radar")
            {
                lock (_sync) { _radarActive = !_radarActive; }
                EcoOutput.Print("[EcoTraffic] Radar/overlay " + (_radarActive ? "ON" : "OFF") + ".");
                return;
            }
            if (command == "alpr")
            {
                EcoOutput.Print("[EcoTraffic] ALPR " + (_alprEnabled ? "ON" : "OFF") + " | intervalo " + _alprIntervalMs + " ms | cooldown " + _alprCooldownSeconds + " s.");
                return;
            }
            if (command == "bac" || command == "fst" || command == "drugtest") HandleSobriety(command, arg);
        }

        private void HandleSobriety(string command, string argument)
        {
            IEcoProfile profile = _core.Profile;
            if (command == "bac")
            {
                string[] parts = argument.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                double value;
                if (parts.Length == 0 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value) || value < 0d)
                {
                    EcoOutput.Print("[EcoTraffic] Uso: eco bac <valor> [sujeto] (unidad " + profile.BacUnit + ", límite " + profile.BacLimit.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                    return;
                }
                string subject = parts.Length > 1 ? parts[1] : string.Empty;
                bool passed = value <= profile.BacLimit;
                _core.Events.Publish(new SobrietyTestCompletedEvent("breath", value, profile.BacUnit, passed, subject));
                EcoOutput.Print("[EcoTraffic] Alcoholemia " + value.ToString("0.00", CultureInfo.InvariantCulture) + " " + profile.BacUnit + " (límite " + profile.BacLimit.ToString("0.00", CultureInfo.InvariantCulture) + "): " + (passed ? "APTO" : "POSITIVO"));
                return;
            }
            if (command == "fst")
            {
                string value = argument.ToLowerInvariant();
                bool passed = value == "pass" || value == "ok" || value == "true" || value == "1" || value == "apto";
                bool failed = value == "fail" || value == "false" || value == "0" || value == "no-apto" || value == "positivo";
                if (!passed && !failed)
                {
                    EcoOutput.Print("[EcoTraffic] Uso: eco fst <pass|fail>");
                    return;
                }
                _core.Events.Publish(new SobrietyTestCompletedEvent("fst", passed ? 1d : 0d, "pass/fail", passed, string.Empty));
                EcoOutput.Print("[EcoTraffic] Prueba de campo (FST): " + (passed ? "SUPERADA" : "FALLIDA"));
                return;
            }
            string drug = argument.ToLowerInvariant();
            bool negative = drug == "negative" || drug == "clean" || drug == "negativo" || drug == "pass" || drug == "0";
            bool positive = drug == "positive" || drug == "positivo" || drug == "fail" || drug == "1";
            if (!negative && !positive)
            {
                EcoOutput.Print("[EcoTraffic] Uso: eco drugtest <positive|negative>");
                return;
            }
            bool drugPassed = !positive;
            _core.Events.Publish(new SobrietyTestCompletedEvent("drug", positive ? 1d : 0d, "positive/negative", drugPassed, string.Empty));
            EcoOutput.Print("[EcoTraffic] Narcotest: " + (drugPassed ? "NEGATIVO" : "POSITIVO"));
        }

        private void OnCalloutStarted(CalloutStartedEvent evt)
        {
            if (!_enabled || evt == null) return;
            string type = evt.CalloutType ?? string.Empty;
            if (type.IndexOf("Dui", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("Traffic", StringComparison.OrdinalIgnoreCase) >= 0)
                _core.Events.Publish(new TrafficStopStartedEvent(string.Empty, evt.Location ?? string.Empty, _officer));
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            if (!_enabled || evt == null) return;
            string type = evt.CalloutType ?? string.Empty;
            if (type.IndexOf("Dui", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("Traffic", StringComparison.OrdinalIgnoreCase) >= 0)
                _core.Events.Publish(new TrafficStopEndedEvent(string.Empty, evt.Result ?? string.Empty, (int)Math.Round(evt.Duration.TotalSeconds)));
        }

        private static string NormalizePlate(string plate)
        {
            if (string.IsNullOrWhiteSpace(plate)) return string.Empty;
            StringBuilder sb = new StringBuilder();
            foreach (char c in plate.Trim().ToUpperInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }
    }
}
