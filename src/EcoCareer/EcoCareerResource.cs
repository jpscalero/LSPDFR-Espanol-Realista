using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoCareer
{
    /// <summary>Persistent officer career: shifts, briefing, fleet condition, fatigue, awards and promotions.</summary>
    public sealed class EcoCareerResource : IEcoResource
    {
        private sealed class RankDefinition
        {
            public string Name;
            public int MinPoints;
        }

        private readonly object _sync = new object();
        private readonly List<RankDefinition> _ranks = new List<RankDefinition>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _officerId = "1-ADAM-12";
        private string _officerName = string.Empty;
        private string _startingRank = "Cadete";
        private int _shiftPoints = 15;
        private int _calloutPoints = 5;
        private double _fatiguePerMinute = 1.0d;
        private EcoKey _quickKey = EcoKey.None;
        private string _vehicleId = "patrol-1";
        private string _vehicleModel = "police";
        private double _defaultFuel = 100d;
        private double _defaultDamage = 0d;
        private string _weapon = "Combat Pistol";
        private int _ammo = 45;
        private string _briefingTemplate = "{title}: {rank} {name} | Vehículo {vehicle}: {fuel}% combustible, {damage}% daños, {weapon} ({ammo}) | BOLOs activos: {bolos} | Órdenes activas: {warrants}";
        private bool _shiftActive;
        private long _shiftId;
        private DateTime _shiftStartUtc;
        private DateTime _lastFatigueUpdateUtc = DateTime.MinValue;
        private DateTime _lastFatiguePersistUtc = DateTime.MinValue;
        private double _fatigue;
        private string _displayName = "Officer";

        public string ResourceName { get { return "EcoCareer"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public bool ShiftActive { get { lock (_sync) return _shiftActive; } }
        public double Fatigue { get { lock (_sync) return _fatigue; } }
        public string CurrentRank { get { lock (_sync) return GetRank(_points).Name; } }
        public int Points { get { lock (_sync) return _points; } }
        private int _points;

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted);
            core.Events.Subscribe<StationInteractionEvent>(OnStationInteraction);
            EnsureOfficerAndFleet();
            core.Log.Info("EcoCareer ready (officer " + _officerId + ", rango " + CurrentRank + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            try
            {
                lock (_sync) { if (_shiftActive) PersistFatigueLocked(DateTime.UtcNow); }
            }
            catch { }
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                if (LspdfrBridge.IsKeyPressed(_quickKey)) DescribeStatus();
                lock (_sync)
                {
                    if (!_shiftActive) return;
                    DateTime now = DateTime.UtcNow;
                    UpdateFatigueLocked(now);
                    if ((now - _lastFatiguePersistUtc).TotalMilliseconds >= 5000)
                    {
                        PersistFatigueLocked(now);
                        _lastFatiguePersistUtc = now;
                    }
                }
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoCareer tick: " + ex.Message);
            }
        }

        private void OnStationInteraction(StationInteractionEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (!string.Equals(evt.PointType, "duty", StringComparison.OrdinalIgnoreCase)) return;
            if (ShiftActive) EndShift(); else StartShift();
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) { ApplyConfig(); EnsureOfficerAndFleet(); }
        }

        private void LoadContent()
        {
            _ranks.Clear();
            object parsed = EcoContent.LoadJson(typeof(EcoCareerResource).Assembly, _core.ResourceDirectory, "data/career.json", "EcoCore.Resources.EcoCareer.data.career.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            object ranksValue;
            if (root.TryGetValue("ranks", out ranksValue))
            {
                foreach (object item in EcoJson.AsArray(ranksValue))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(item);
                    string name = EcoJson.GetString(obj, "name").Trim();
                    if (name.Length == 0) continue;
                    _ranks.Add(new RankDefinition { Name = name, MinPoints = EcoJson.GetInt(obj, "minPoints", 0) });
                }
            }
            if (_ranks.Count == 0)
            {
                _ranks.Add(new RankDefinition { Name = "Cadete", MinPoints = 0 });
                _ranks.Add(new RankDefinition { Name = "Agente", MinPoints = 50 });
                _ranks.Add(new RankDefinition { Name = "Oficial 1ª", MinPoints = 150 });
                _ranks.Add(new RankDefinition { Name = "Detective", MinPoints = 350 });
                _ranks.Add(new RankDefinition { Name = "Sargento", MinPoints = 700 });
                _ranks.Add(new RankDefinition { Name = "Teniente", MinPoints = 1200 });
            }
            _ranks.Sort(delegate(RankDefinition a, RankDefinition b) { return a.MinPoints.CompareTo(b.MinPoints); });
            _briefingTemplate = EcoJson.GetString(root, "briefingTemplate", _briefingTemplate);
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _officerId = _config.GetString("officerId", "1-ADAM-12");
            _officerName = _config.GetString("officerName", string.Empty);
            _startingRank = _config.GetString("startingRank", "Cadete");
            _shiftPoints = _config.GetInt("shiftCompletionPoints", 15, 0, 100000);
            _calloutPoints = _config.GetInt("calloutCompletionPoints", 5, 0, 10000);
            _fatiguePerMinute = _config.GetDouble("fatiguePerMinute", 1.0d, 0d, 1000d);
            _quickKey = EcoKeys.Parse(_config.GetString("quickKey", "None"), EcoKey.None);
            _vehicleId = _config.GetString("vehicleId", "patrol-1");
            _vehicleModel = _config.GetString("vehicleModel", "police");
            _defaultFuel = _config.GetDouble("fuel", 100d, 0d, 100d);
            _defaultDamage = _config.GetDouble("damage", 0d, 0d, 100d);
            _weapon = _config.GetString("weapon", "Combat Pistol");
            _ammo = _config.GetInt("ammo", 45, 0, 100000);
        }

        private void EnsureOfficerAndFleet()
        {
            lock (_sync)
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                string name = _officerName;
                if (string.IsNullOrWhiteSpace(name))
                {
                    try
                    {
                        ILspdfrGame game = LspdfrBridge.Game;
                        name = game != null && !string.IsNullOrWhiteSpace(game.PlayerName) ? game.PlayerName : "Officer";
                    }
                    catch { name = "Officer"; }
                }
                if (string.IsNullOrWhiteSpace(name)) name = "Officer";
                _displayName = name.Trim();
                _core.Database.Execute("INSERT OR IGNORE INTO career_officers (officer_id, display_name, rank, points, fatigue, created_at_utc, updated_at_utc) VALUES (@id, @name, @rank, 0, 0, @now, @now)",
                    EcoParams.From(new { id = _officerId, name = _displayName, rank = _startingRank, now = now }));
                _core.Database.Execute("INSERT OR IGNORE INTO career_fleet (officer_id, vehicle_id, model, fuel, damage, weapon, ammo, updated_at_utc) VALUES (@officerId, @vehicleId, @model, @fuel, @damage, @weapon, @ammo, @now)",
                    EcoParams.From(new { officerId = _officerId, vehicleId = _vehicleId, model = _vehicleModel, fuel = _defaultFuel, damage = _defaultDamage, weapon = _weapon, ammo = _ammo, now = now }));
                EcoRow row = _core.Database.QuerySingle("SELECT points, fatigue, display_name, rank FROM career_officers WHERE officer_id = @id", EcoParams.From(new { id = _officerId }));
                if (row != null)
                {
                    _points = row.GetInt("points");
                    _fatigue = row.GetDouble("fatigue");
                    if (!string.IsNullOrWhiteSpace(row.GetString("display_name"))) _displayName = row.GetString("display_name");
                    string computed = GetRank(_points).Name;
                    if (!string.Equals(computed, row.GetString("rank"), StringComparison.Ordinal))
                        _core.Database.Execute("UPDATE career_officers SET rank = @rank, updated_at_utc = @now WHERE officer_id = @id", EcoParams.From(new { rank = computed, now = DateTimeOffset.UtcNow, id = _officerId }));
                }
            }
        }

        private RankDefinition GetRank(int points)
        {
            RankDefinition current = _ranks[0];
            for (int i = 0; i < _ranks.Count; i++) if (points >= _ranks[i].MinPoints) current = _ranks[i];
            return current;
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            string arg = (evt.Argument ?? string.Empty).Trim();
            if (command == "career") HandleCareerCommand(arg);
            else if (command == "fleet") HandleFleetCommand(arg);
        }

        private void HandleCareerCommand(string arg)
        {
            string[] tokens = arg.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            string action = tokens.Length > 0 ? tokens[0].ToLowerInvariant() : "status";
            string rest = tokens.Length > 1 ? tokens[1].Trim() : string.Empty;
            if (action == "start") StartShift();
            else if (action == "end") EndShift();
            else if (action == "status" || action == "") DescribeStatus();
            else if (action == "rest") { lock (_sync) { _fatigue = 0d; PersistFatigueLocked(DateTime.UtcNow); } EcoOutput.Print("[EcoCareer] Fatiga reiniciada a 0."); }
            else if (action == "award")
            {
                string[] parts = rest.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                int points;
                if (parts.Length == 0 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out points) || points < 0)
                {
                    EcoOutput.Print("[EcoCareer] Uso: eco career award <puntos> [motivo]");
                    return;
                }
                string reason = parts.Length > 1 ? parts[1] : "Award";
                AwardPoints(points, reason);
                EcoOutput.Print("[EcoCareer] +" + points + " puntos (" + reason + "). Rango actual: " + CurrentRank + " (" + Points + " pts).");
            }
            else EcoOutput.Print("[EcoCareer] Uso: eco career <start|end|status|rest|award <puntos> [motivo]>");
        }

        private void HandleFleetCommand(string arg)
        {
            string[] tokens = arg.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2) { EcoOutput.Print("[EcoCareer] Uso: eco fleet <fuel|damage|weapon|ammo> <valor>"); return; }
            string field = tokens[0].ToLowerInvariant();
            string value = tokens[1].Trim();
            double number;
            if (field == "fuel" || field == "damage")
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) { EcoOutput.Print("[EcoCareer] Valor numérico no válido."); return; }
                number = Math.Max(0d, Math.Min(100d, number));
                if (field == "fuel") _core.Database.Execute("UPDATE career_fleet SET fuel = @value, updated_at_utc = @now WHERE officer_id = @officerId AND vehicle_id = @vehicleId", EcoParams.From(new { value = number, now = DateTimeOffset.UtcNow, officerId = _officerId, vehicleId = _vehicleId }));
                else _core.Database.Execute("UPDATE career_fleet SET damage = @value, updated_at_utc = @now WHERE officer_id = @officerId AND vehicle_id = @vehicleId", EcoParams.From(new { value = number, now = DateTimeOffset.UtcNow, officerId = _officerId, vehicleId = _vehicleId }));
                EcoOutput.Print("[EcoCareer] Flota " + _vehicleId + ": " + field + " = " + number.ToString("0.#", CultureInfo.InvariantCulture));
            }
            else if (field == "weapon")
            {
                _core.Database.Execute("UPDATE career_fleet SET weapon = @value, updated_at_utc = @now WHERE officer_id = @officerId AND vehicle_id = @vehicleId", EcoParams.From(new { value = value, now = DateTimeOffset.UtcNow, officerId = _officerId, vehicleId = _vehicleId }));
                EcoOutput.Print("[EcoCareer] Flota " + _vehicleId + ": arma = " + value);
            }
            else if (field == "ammo")
            {
                int ammo;
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out ammo) || ammo < 0) { EcoOutput.Print("[EcoCareer] Munición no válida."); return; }
                _core.Database.Execute("UPDATE career_fleet SET ammo = @value, updated_at_utc = @now WHERE officer_id = @officerId AND vehicle_id = @vehicleId", EcoParams.From(new { value = ammo, now = DateTimeOffset.UtcNow, officerId = _officerId, vehicleId = _vehicleId }));
                EcoOutput.Print("[EcoCareer] Flota " + _vehicleId + ": munición = " + ammo);
            }
            else EcoOutput.Print("[EcoCareer] Uso: eco fleet <fuel|damage|weapon|ammo> <valor>");
        }

        private void StartShift()
        {
            lock (_sync)
            {
                if (_shiftActive) { EcoOutput.Print("[EcoCareer] Ya hay un turno activo."); return; }
                DateTime now = DateTime.UtcNow;
                using (IEcoTransaction tx = _core.Database.BeginTransaction())
                {
                    tx.Execute("INSERT INTO career_shifts (officer_id, started_at_utc, status, vehicle_id) VALUES (@officerId, @now, 'active', @vehicleId)",
                        EcoParams.From(new { officerId = _officerId, now = now, vehicleId = _vehicleId }));
                    _shiftId = tx.Scalar<long>("SELECT last_insert_rowid()");
                    tx.Commit();
                }
                _shiftActive = true;
                _shiftStartUtc = now;
                _lastFatigueUpdateUtc = now;
                _lastFatiguePersistUtc = now;
                string briefing = BuildBriefing();
                _core.Log.Info("Turno #" + _shiftId + " iniciado. " + briefing);
                const string briefingTitle = "Briefing de turno";
                string prefix = briefingTitle + ":";
                string message = briefing.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    ? briefing.Substring(prefix.Length).TrimStart() : briefing;
                _core.Events.Publish(new NotificationEvent(briefingTitle, message, NotificationLevel.Info));
                EcoOutput.Print("[EcoCareer] " + briefing);
            }
        }

        private void EndShift()
        {
            lock (_sync)
            {
                if (!_shiftActive) { EcoOutput.Print("[EcoCareer] No hay turno activo."); return; }
                DateTime now = DateTime.UtcNow;
                UpdateFatigueLocked(now);
                PersistFatigueLocked(now);
                long shiftId = _shiftId;
                double minutes = Math.Max(0d, (now - _shiftStartUtc).TotalMinutes);
                string summary = "Turno cerrado tras " + minutes.ToString("0.0", CultureInfo.InvariantCulture) + " min; fatiga " + _fatigue.ToString("0.0", CultureInfo.InvariantCulture) + "%; +" + _shiftPoints + " pts.";
                _core.Database.Execute("UPDATE career_shifts SET ended_at_utc = @now, status = 'completed', points_awarded = @points, summary = @summary WHERE id = @id",
                    EcoParams.From(new { now = now, points = _shiftPoints, summary = summary, id = shiftId }));
                _shiftActive = false;
                _shiftId = 0;
                AwardPoints(_shiftPoints, "Shift #" + shiftId);
                _core.Log.Info("Turno #" + shiftId + " finalizado. " + summary);
                EcoOutput.Print("[EcoCareer] " + summary + " Rango: " + CurrentRank + " (" + _points + " pts).");
            }
        }

        private string BuildBriefing()
        {
            int bolos = 0, warrants = 0;
            try { bolos = Convert.ToInt32(_core.Database.Scalar("SELECT COUNT(*) FROM rms_bolos WHERE status = 'active'")); } catch { }
            try { warrants = Convert.ToInt32(_core.Database.Scalar("SELECT COUNT(*) FROM rms_warrants WHERE status = 'active'")); } catch { }
            EcoRow fleet = null;
            try { fleet = _core.Database.QuerySingle("SELECT model, fuel, damage, weapon, ammo FROM career_fleet WHERE officer_id = @officerId AND vehicle_id = @vehicleId", EcoParams.From(new { officerId = _officerId, vehicleId = _vehicleId })); } catch { }
            string title = "Briefing de turno";
            string template = _briefingTemplate ?? string.Empty;
            return template
                .Replace("{title}", title)
                .Replace("{rank}", GetRank(_points).Name)
                .Replace("{name}", _displayName)
                .Replace("{vehicle}", fleet != null ? fleet.GetString("model") : _vehicleModel)
                .Replace("{fuel}", fleet != null ? fleet.GetDouble("fuel").ToString("0.#", CultureInfo.InvariantCulture) : "0")
                .Replace("{damage}", fleet != null ? fleet.GetDouble("damage").ToString("0.#", CultureInfo.InvariantCulture) : "0")
                .Replace("{weapon}", fleet != null ? fleet.GetString("weapon") : _weapon)
                .Replace("{ammo}", fleet != null ? fleet.GetInt("ammo").ToString(CultureInfo.InvariantCulture) : "0")
                .Replace("{bolos}", bolos.ToString(CultureInfo.InvariantCulture))
                .Replace("{warrants}", warrants.ToString(CultureInfo.InvariantCulture));
        }

        private void AwardPoints(int points, string reason)
        {
            if (points <= 0) return;
            string oldRank;
            string newRank;
            lock (_sync)
            {
                oldRank = GetRank(_points).Name;
                _points += points;
                RankDefinition rank = GetRank(_points);
                newRank = rank.Name;
                DateTimeOffset now = DateTimeOffset.UtcNow;
                _core.Database.Execute("INSERT INTO career_awards (officer_id, points, reason, awarded_at_utc) VALUES (@officerId, @points, @reason, @now)",
                    EcoParams.From(new { officerId = _officerId, points = points, reason = reason ?? string.Empty, now = now }));
                _core.Database.Execute("UPDATE career_officers SET points = @points, rank = @rank, updated_at_utc = @now WHERE officer_id = @officerId",
                    EcoParams.From(new { points = _points, rank = newRank, now = now, officerId = _officerId }));
            }
            if (!string.Equals(oldRank, newRank, StringComparison.Ordinal))
            {
                if (_core != null)
                {
                    _core.Events.Publish(new NotificationEvent("Ascenso", _displayName + " asciende de " + oldRank + " a " + newRank + ".", NotificationLevel.Success));
                    _core.Log.Info("Ascenso: " + _displayName + " " + oldRank + " -> " + newRank + ".");
                }
            }
        }

        private void UpdateFatigueLocked(DateTime now)
        {
            if (!_shiftActive || _lastFatigueUpdateUtc == DateTime.MinValue) { _lastFatigueUpdateUtc = now; return; }
            double minutes = (now - _lastFatigueUpdateUtc).TotalMinutes;
            if (minutes > 0d)
            {
                _fatigue = Math.Min(100d, _fatigue + minutes * _fatiguePerMinute);
                _lastFatigueUpdateUtc = now;
            }
        }

        private void PersistFatigueLocked(DateTime now)
        {
            try { _core.Database.Execute("UPDATE career_officers SET fatigue = @fatigue, updated_at_utc = @now WHERE officer_id = @officerId", EcoParams.From(new { fatigue = _fatigue, now = now, officerId = _officerId })); }
            catch { }
        }

        private void DescribeStatus()
        {
            lock (_sync)
            {
                EcoRow fleet = _core.Database.QuerySingle("SELECT vehicle_id, model, fuel, damage, weapon, ammo FROM career_fleet WHERE officer_id = @officerId ORDER BY id LIMIT 1", EcoParams.From(new { officerId = _officerId }));
                string line = "Agente " + _displayName + " (" + _officerId + ") | Rango " + GetRank(_points).Name + " | " + _points + " pts | Fatiga " + _fatigue.ToString("0.0", CultureInfo.InvariantCulture) + "% | Turno " + (_shiftActive ? "activo" : "inactivo");
                if (fleet != null) line += " | " + fleet.GetString("vehicle_id") + " " + fleet.GetString("model") + " combustible " + fleet.GetDouble("fuel").ToString("0.#", CultureInfo.InvariantCulture) + "% daños " + fleet.GetDouble("damage").ToString("0.#", CultureInfo.InvariantCulture) + "% " + fleet.GetString("weapon") + " (" + fleet.GetInt("ammo") + ")";
                _core.Log.Info(line);
                EcoOutput.Print("[EcoCareer] " + line);
            }
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            if (!_enabled || evt == null) return;
            bool active;
            lock (_sync) active = _shiftActive;
            if (active && _calloutPoints > 0)
            {
                AwardPoints(_calloutPoints, "Callout: " + evt.CalloutName);
                if (_core != null) _core.Log.Info("+" + _calloutPoints + " puntos por callout completado (" + evt.CalloutName + ").");
            }
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS career_officers (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer_id TEXT UNIQUE NOT NULL,
    display_name TEXT,
    rank TEXT NOT NULL DEFAULT 'Cadete',
    points INTEGER NOT NULL DEFAULT 0,
    fatigue REAL NOT NULL DEFAULT 0,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS career_shifts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer_id TEXT NOT NULL,
    started_at_utc TEXT NOT NULL,
    ended_at_utc TEXT,
    status TEXT NOT NULL DEFAULT 'active',
    vehicle_id TEXT,
    points_awarded INTEGER NOT NULL DEFAULT 0,
    summary TEXT
);
CREATE TABLE IF NOT EXISTS career_fleet (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer_id TEXT NOT NULL,
    vehicle_id TEXT NOT NULL,
    model TEXT,
    fuel REAL NOT NULL DEFAULT 100,
    damage REAL NOT NULL DEFAULT 0,
    weapon TEXT,
    ammo INTEGER NOT NULL DEFAULT 0,
    updated_at_utc TEXT NOT NULL,
    UNIQUE(officer_id, vehicle_id)
);
CREATE TABLE IF NOT EXISTS career_awards (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer_id TEXT NOT NULL,
    points INTEGER NOT NULL DEFAULT 0,
    reason TEXT,
    awarded_at_utc TEXT NOT NULL
);
";
    }
}
