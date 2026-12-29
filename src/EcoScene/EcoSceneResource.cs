using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoScene
{
    /// <summary>Jurisdiction/agency resolution, backup requests and logical scene management (scene events, tape/cones/flares flags).</summary>
    public sealed class EcoSceneResource : IEcoResource
    {
        private sealed class BackupMapping
        {
            public EcoBackupUnitType Unit;
            public EcoBackupResponseType Response;
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, BackupMapping> _backupUnits = new Dictionary<string, BackupMapping>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _propIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<int>> _physical = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<PropRequest> _pendingProps = new Queue<PropRequest>();
        private sealed class PropRequest
        {
            public string Kind, Model;
            public EcoVector3 Position;
            public float Heading;
            public DateTime Expires;
        }
        private int _maxSceneProps = 24;
        private long _physicalScene;
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private EcoKey _quickKey = EcoKey.None;
        private string _defaultZone = "Los Santos";

        public string ResourceName { get { return "EcoScene"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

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
            core.Log.Info("EcoScene ready (default zone " + _defaultZone + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            ReleaseProps();
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                var budget = Stopwatch.StartNew();
                if (_pendingProps.Count > 0 && budget.ElapsedMilliseconds < 2) PumpProp();
                if (LspdfrBridge.IsKeyPressed(_quickKey)) DescribeCurrentScene();
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoScene tick: " + ex.Message);
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void LoadContent()
        {
            _backupUnits.Clear();
            _propIds.Clear();
            _propIds.Add("tape"); _propIds.Add("cone"); _propIds.Add("flare"); _propIds.Add("case");
            object parsed = EcoContent.LoadJson(typeof(EcoSceneResource).Assembly, _core.ResourceDirectory, "data/scene.json", "EcoCore.Resources.EcoScene.data.scene.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            _defaultZone = EcoJson.GetString(root, "defaultZone", "Los Santos");
            object propsValue;
            if (root.TryGetValue("props", out propsValue))
            {
                HashSet<string> loaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (object item in EcoJson.AsArray(propsValue)) { string id = Convert.ToString(item, CultureInfo.InvariantCulture); if (!string.IsNullOrWhiteSpace(id)) loaded.Add(id.Trim()); }
                if (loaded.Count > 0) { _propIds.Clear(); foreach (string id in loaded) _propIds.Add(id); }
            }
            Dictionary<string, object> units = EcoJson.AsObject(root.ContainsKey("backupUnits") ? root["backupUnits"] : null);
            foreach (KeyValuePair<string, object> pair in units)
            {
                Dictionary<string, object> obj = EcoJson.AsObject(pair.Value);
                BackupMapping mapping = new BackupMapping
                {
                    Unit = ParseUnit(EcoJson.GetString(obj, "unit", "LocalUnit")),
                    Response = ParseResponse(EcoJson.GetString(obj, "response", "Code3"))
                };
                _backupUnits[pair.Key] = mapping;
            }
            if (_backupUnits.Count == 0)
            {
                _backupUnits["police"] = new BackupMapping { Unit = EcoBackupUnitType.LocalUnit, Response = EcoBackupResponseType.Code3 };
                _backupUnits["ems"] = new BackupMapping { Unit = EcoBackupUnitType.Ambulance, Response = EcoBackupResponseType.Code2 };
                _backupUnits["fire"] = new BackupMapping { Unit = EcoBackupUnitType.Firetruck, Response = EcoBackupResponseType.Code3 };
                _backupUnits["tow"] = new BackupMapping { Unit = EcoBackupUnitType.Tow, Response = EcoBackupResponseType.Code2 };
                _backupUnits["forensics"] = new BackupMapping { Unit = EcoBackupUnitType.Forensics, Response = EcoBackupResponseType.Code2 };
            }
        }

        private static EcoBackupUnitType ParseUnit(string value)
        {
            EcoBackupUnitType parsed;
            return Enum.TryParse<EcoBackupUnitType>(value, true, out parsed) ? parsed : EcoBackupUnitType.LocalUnit;
        }

        private static EcoBackupResponseType ParseResponse(string value)
        {
            EcoBackupResponseType parsed;
            return Enum.TryParse<EcoBackupResponseType>(value, true, out parsed) ? parsed : EcoBackupResponseType.Code3;
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _quickKey = EcoKeys.Parse(_config.GetString("quickKey", "None"), EcoKey.None);
            _maxSceneProps = ScenePropBudget.Clamp(_config.GetInt("maxSceneProps", 24, 0, 24));
            if (_config.Has("defaultZone")) _defaultZone = _config.GetString("defaultZone", _defaultZone);
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (!string.Equals(evt.Command, "scene", StringComparison.OrdinalIgnoreCase)) return;
            string[] tokens = (evt.Argument ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) { PrintUsage(); return; }
            string action = tokens[0].ToLowerInvariant();
            string rest = tokens.Length > 1 ? string.Join(" ", tokens, 1, tokens.Length - 1).Trim() : string.Empty;
            if (action == "create") CreateScene(rest);
            else if (action == "secure") SecureScene(rest);
            else if (action == "clear") ClearScene(rest);
            else if (action == "backup") RequestSceneBackup(rest);
            else if (action == "prop") SetProp(rest);
            else if (action == "status") DescribeCurrentScene();
            else PrintUsage();
        }

        private void PrintUsage()
        {
            EcoOutput.Print("[EcoScene] Uso: eco scene create <tipo> [zona/ubicacion] | secure [notas] | clear [resultado] | backup <police|ems|fire|tow|forensics> | prop <tape|cone|flare> <on|off> | status");
        }

        public string ResolveZone(string text)
        {
            IEcoProfile profile = _core != null ? _core.Profile : null;
            string candidate = (text ?? string.Empty).Trim();
            if (profile != null && profile.ZoneAgencies != null && profile.ZoneAgencies.Count > 0)
            {
                string bestZone = null;
                foreach (string zone in profile.ZoneAgencies.Keys)
                {
                    if (string.IsNullOrWhiteSpace(zone)) continue;
                    if (candidate.IndexOf(zone, StringComparison.OrdinalIgnoreCase) >= 0 && (bestZone == null || zone.Length > bestZone.Length)) bestZone = zone;
                }
                if (bestZone != null) return bestZone;
            }
            string bridgeZone = LspdfrBridge.GetCurrentZoneName();
            if (!string.IsNullOrWhiteSpace(bridgeZone) && bridgeZone != "San Andreas") return bridgeZone;
            return _defaultZone;
        }

        private void CreateScene(string rest)
        {
            ReleaseProps();
            string[] parts = rest.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            string sceneType = parts.Length > 0 ? parts[0] : "General";
            string locationText = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            string zone = ResolveZone(locationText.Length > 0 ? locationText : sceneType);
            string location = locationText.Length > 0 ? locationText : zone;
            IEcoProfile profile = _core.Profile;
            string agency = profile != null ? profile.ResolveAgency(zone) : "LSPD";
            long sceneId;
            lock (_sync)
            {
                using (IEcoTransaction tx = _core.Database.BeginTransaction())
                {
                    tx.Execute("INSERT INTO scene_scenes (scene_type, location, zone, agency, status, props, created_at_utc) VALUES (@type, @location, @zone, @agency, 'open', '', @now)",
                        EcoParams.From(new { type = sceneType, location = location, zone = zone, agency = agency, now = DateTimeOffset.UtcNow }));
                    sceneId = tx.Scalar<long>("SELECT last_insert_rowid()");
                    tx.Commit();
                }
                _core.Events.Publish(new SceneCreatedEvent(sceneId, sceneType, location, agency, zone));
                _core.Log.Info("Escena #" + sceneId + " creada: " + sceneType + " | " + zone + " | " + agency + ".");
                EcoOutput.Print("[EcoScene] Escena #" + sceneId + " creada (" + sceneType + ") en " + location + " | Zona " + zone + " | Agencia " + agency + ".");
            }
        }

        private EcoRow LatestScene(params string[] statuses)
        {
            var parameters = new Dictionary<string, object>();
            var placeholders = new List<string>();
            for (int i = 0; i < statuses.Length; i++)
            {
                string name = "s" + i;
                parameters[name] = statuses[i];
                placeholders.Add("@" + name);
            }
            return _core.Database.QuerySingle(
                "SELECT id, scene_type, location, zone, agency, status, props FROM scene_scenes WHERE status IN (" + string.Join(", ", placeholders.ToArray()) + ") ORDER BY id DESC LIMIT 1",
                parameters);
        }

        private void SecureScene(string notes)
        {
            lock (_sync)
            {
                EcoRow row = LatestScene("open");
                if (row == null) { EcoOutput.Print("[EcoScene] No hay escenas abiertas que asegurar."); return; }
                long id = row.GetLong("id");
                string props = row.GetString("props");
                if (string.IsNullOrEmpty(props)) props = string.Join(",", new List<string>(_propIds).ToArray());
                _core.Database.Execute("UPDATE scene_scenes SET status = 'secured', secured_at_utc = @now, props = @props WHERE id = @id",
                    EcoParams.From(new { now = DateTimeOffset.UtcNow, props = props, id = id }));
                _core.Events.Publish(new SceneSecuredEvent(id, notes ?? string.Empty));
                _core.Log.Info("Escena #" + id + " asegurada. " + (notes ?? string.Empty));
                EcoOutput.Print("[EcoScene] Escena #" + id + " asegurada | props: " + props + (string.IsNullOrWhiteSpace(notes) ? string.Empty : " | " + notes));
            }
        }

        private void ClearScene(string outcome)
        {
            lock (_sync)
            {
                EcoRow row = LatestScene("open", "secured");
                if (row == null) { EcoOutput.Print("[EcoScene] No hay escenas activas que cerrar."); return; }
                long id = row.GetLong("id");
                string result = string.IsNullOrWhiteSpace(outcome) ? "Resolved" : outcome;
                _core.Database.Execute("UPDATE scene_scenes SET status = 'cleared', cleared_at_utc = @now WHERE id = @id", EcoParams.From(new { now = DateTimeOffset.UtcNow, id = id }));
                _core.Events.Publish(new SceneClearedEvent(id, result));
                ReleaseProps();
                _core.Log.Info("Escena #" + id + " cerrada: " + result);
                EcoOutput.Print("[EcoScene] Escena #" + id + " cerrada (" + result + ").");
            }
        }

        private void RequestSceneBackup(string unitName)
        {
            string key = (unitName ?? string.Empty).Trim().ToLowerInvariant();
            BackupMapping mapping;
            if (key.Length == 0 || !_backupUnits.TryGetValue(key, out mapping))
            {
                EcoOutput.Print("[EcoScene] Uso: eco scene backup <police|ems|fire|tow|forensics>");
                return;
            }
            EcoVector3 position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
            EmergencyService dispatchService;
            bool dispatchable = key == "ems" || key == "fire" || key == "tow" || key == "forensics";
            if (dispatchable && Enum.TryParse<EmergencyService>(key, true, out dispatchService) && _core.Events.CountSubscribers<EmergencyServiceRequestedEvent>() > 0)
            {
                _core.Events.Publish(new EmergencyServiceRequestedEvent(dispatchService, "EcoScene backup " + key, position));
                _core.Log.Info("Refuerzo '" + key + "' publicado en EventBus para EcoEmergencyDispatch.");
                EcoOutput.Print("[EcoScene] Refuerzo '" + key + "' solicitado a EcoEmergencyDispatch.");
                return;
            }
            string error;
            bool ok = LspdfrBridge.RequestBackup(position, mapping.Response, mapping.Unit, out error);
            long sceneId = 0;
            try
            {
                EcoRow latest = LatestScene("open", "secured");
                if (latest != null) sceneId = latest.GetLong("id");
                _core.Database.Execute("INSERT INTO scene_units (scene_id, unit_type, status, requested_at_utc) VALUES (@sceneId, @unitType, @status, @now)",
                    EcoParams.From(new { sceneId = sceneId, unitType = key, status = ok ? "requested" : "failed", now = DateTimeOffset.UtcNow }));
            }
            catch { }
            if (ok)
            {
                string message = "Refuerzo solicitado: " + key + " (" + mapping.Unit + " / " + mapping.Response + ").";
                _core.Events.Publish(new NotificationEvent("EcoScene", message, NotificationLevel.Info));
                _core.Log.Info(message);
                EcoOutput.Print("[EcoScene] " + message);
            }
            else
            {
                _core.Log.Warn("No se pudo solicitar refuerzo '" + key + "': " + (error ?? "sin unidades"));
                EcoOutput.Print("[EcoScene] No se pudo solicitar refuerzo '" + key + "': " + (error ?? "sin unidades"));
            }
        }

        private void SetProp(string rest)
        {
            string[] tokens = rest.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2) { EcoOutput.Print("[EcoScene] Uso: eco scene prop <tape|cone|flare> <on|off>"); return; }
            string prop = tokens[0].ToLowerInvariant();
            if (!_propIds.Contains(prop)) { EcoOutput.Print("[EcoScene] Prop desconocido: '" + prop + "'. Válidos: " + string.Join(", ", new List<string>(_propIds).ToArray())); return; }
            bool on = string.Equals(tokens[1].Trim(), "on", StringComparison.OrdinalIgnoreCase) || tokens[1].Trim() == "1" || string.Equals(tokens[1].Trim(), "true", StringComparison.OrdinalIgnoreCase);
            lock (_sync)
            {
                EcoRow row = LatestScene("open", "secured");
                if (row == null) { EcoOutput.Print("[EcoScene] No hay escena activa; crea una con 'eco scene create'."); return; }
                List<string> props = new List<string>();
                foreach (string item in row.GetString("props").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) if (item.Trim().Length > 0) props.Add(item.Trim());
                props.RemoveAll(delegate(string p) { return string.Equals(p, prop, StringComparison.OrdinalIgnoreCase); });
                if (on) props.Add(prop);
                string joined = string.Join(",", props.ToArray());
                _core.Database.Execute("UPDATE scene_scenes SET props = @props WHERE id = @id", EcoParams.From(new { props = joined, id = row.GetLong("id") }));
                if (_physicalScene != row.GetLong("id")) { ReleaseProps(); _physicalScene = row.GetLong("id"); }
                if (on) QueueProps(prop);
                else ReleaseKind(prop);
                EcoOutput.Print("[EcoScene] Escena #" + row.GetLong("id") + ": " + prop + " " + (on ? "colocado (ON)" : "retirado (OFF)") + " | props activos: " + (joined.Length == 0 ? "ninguno" : joined));
            }
        }

        private static string ModelFor(string kind)
        {
            switch (kind)
            {
                case "cone": return "prop_roadcone02a";
                case "tape": return "prop_barrier_work05";
                case "flare": return "prop_flare_01";
                case "case": return "prop_ld_case_01";
                default: return null;
            }
        }

        private int PropCount()
        {
            int count = 0;
            foreach (var list in _physical.Values) count += list.Count;
            return count;
        }

        private void QueueProps(string kind)
        {
            string model = ModelFor(kind);
            if (model == null || LspdfrBridge.World == null || !(LspdfrBridge.Current is IEcoSceneWorld)) return;
            if (_physical.ContainsKey(kind)) return;
            foreach (var p in _pendingProps) if (p.Kind == kind) return;
            EcoVector3 pos = LspdfrBridge.World.GetPlayerPosition();
            EcoVector3 forward = LspdfrBridge.GetPlayerForwardVector();
            int desired = kind == "cone" ? 6 : kind == "tape" ? 3 : 1;
            for (int i = 0; i < desired && ScenePropBudget.CanAdd(PropCount() + _pendingProps.Count, _maxSceneProps); i++)
            {
                var point = new EcoVector3(pos.X + forward.X * (4 + i * 2), pos.Y + forward.Y * (4 + i * 2), pos.Z - .8);
                _pendingProps.Enqueue(new PropRequest { Kind=kind, Model=model, Position=point,
                    Heading=0, Expires=DateTime.UtcNow.AddSeconds(5) });
            }
        }

        private void PumpProp()
        {
            PropRequest p = _pendingProps.Dequeue();
            IEcoSceneWorld world = LspdfrBridge.Current as IEcoSceneWorld;
            if (world == null || DateTime.UtcNow > p.Expires || !ScenePropBudget.CanAdd(PropCount(), _maxSceneProps)) return;
            int handle; string error;
            if (world.SpawnSceneProp(p.Model, p.Position, p.Heading, out handle, out error))
            {
                List<int> list;
                if (!_physical.TryGetValue(p.Kind, out list)) _physical[p.Kind] = list = new List<int>();
                list.Add(handle);
            }
            else if (error == "Modelo en carga") _pendingProps.Enqueue(p);
        }

        private void ReleaseKind(string kind)
        {
            IEcoSceneWorld world = LspdfrBridge.Current as IEcoSceneWorld;
            List<int> list;
            if (_physical.TryGetValue(kind, out list))
            {
                if (world != null) foreach (int id in list) world.DeleteSceneProp(id);
                _physical.Remove(kind);
            }
            int count = _pendingProps.Count;
            while (count-- > 0) { var p = _pendingProps.Dequeue(); if (p.Kind != kind) _pendingProps.Enqueue(p); }
        }

        private void ReleaseProps()
        {
            IEcoSceneWorld world = LspdfrBridge.Current as IEcoSceneWorld;
            if (world != null) foreach (var list in _physical.Values) foreach (int id in list) world.DeleteSceneProp(id);
            _physical.Clear(); _pendingProps.Clear(); _physicalScene = 0;
        }

        private void DescribeCurrentScene()
        {
            try
            {
                EcoRow row = _core.Database.QuerySingle("SELECT id, scene_type, location, zone, agency, status, props FROM scene_scenes ORDER BY id DESC LIMIT 1");
                if (row == null) { EcoOutput.Print("[EcoScene] No hay escenas registradas."); return; }
                string line = "Escena #" + row.GetLong("id") + " | " + row.GetString("scene_type") + " | " + row.GetString("location") + " | Zona " + row.GetString("zone") + " | Agencia " + row.GetString("agency") + " | " + row.GetString("status") + " | props: " + (string.IsNullOrEmpty(row.GetString("props")) ? "ninguno" : row.GetString("props"));
                EcoOutput.Print("[EcoScene] " + line);
            }
            catch (Exception ex) { EcoOutput.Print("[EcoScene] " + ex.Message); }
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS scene_scenes (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    scene_type TEXT NOT NULL,
    location TEXT,
    zone TEXT,
    agency TEXT,
    status TEXT NOT NULL DEFAULT 'open',
    props TEXT,
    created_at_utc TEXT NOT NULL,
    secured_at_utc TEXT,
    cleared_at_utc TEXT
);
CREATE TABLE IF NOT EXISTS scene_units (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    scene_id INTEGER NOT NULL DEFAULT 0,
    unit_type TEXT,
    status TEXT,
    requested_at_utc TEXT NOT NULL
);
";
    }
}
