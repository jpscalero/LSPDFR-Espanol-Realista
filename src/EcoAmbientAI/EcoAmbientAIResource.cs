using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoAmbientAI
{
    /// <summary>
    /// Clean replacement for AmbientAICallouts: ambient AI incidents with Spanish agencies, six scenarios,
    /// four player escalation callouts, standing units and rejected-callout takeover. All LSPDFR work is
    /// handled by the host bridge on the game fiber; no threads, no GameFiber.Yield and no AAIC audio.
    /// </summary>
    public sealed class EcoAmbientAIResource : IEcoResource
    {
        private readonly AmbientCoordinator _coordinator = new AmbientCoordinator();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private readonly Random _random = new Random(20261229);
        private IEcoCore _core;
        private IEcoConfig _config;
        private AmbientSettings _settings = new AmbientSettings();
        private bool _enabled = true;
        private bool _unloaded;
        private bool _calloutsRegistered;
        private DateTime _nextCalloutRetryUtc = DateTime.MinValue;
        private Type[] _calloutRetryTypes;
        private int _calloutRetryIndex;
        private DateTime _nextCalloutStepUtc = DateTime.MinValue;
        private DateTime _nextAmbientCheckUtc = DateTime.MinValue;
        private DateTime _nextStandingUtc = DateTime.MinValue;
        private long _lastIncidentId;

        public string ResourceName { get { return "EcoAmbientAI"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public int ActiveCount { get { return _coordinator.ActiveCount; } }
        public int StandingCount { get { return _coordinator.StandingCount; } }
        public bool CalloutsRegistered { get { return _calloutsRegistered; } }
        public AmbientCoordinator Coordinator { get { return _coordinator; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            AmbientBus.Current = core.Events;
            _unloaded = false;
            EnsureSchema();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            _subscriptions.Add(core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand));
            _calloutRetryTypes = null;
            _calloutRetryIndex = 0;
            RegisterCallouts();
            core.Log.Info("EcoAmbientAI ready (escenarios=6, callouts=4, attachKey=" + _settings.AttachKey + ", registrados=" + _calloutsRegistered + ").");
        }

        public void OnUnload()
        {
            _unloaded = true;
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            for (int i = 0; i < _subscriptions.Count; i++) { try { _subscriptions[i].Dispose(); } catch { } }
            _subscriptions.Clear();
            IList<AmbientIncident> list = _coordinator.Snapshot();
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].UnitHandle > 0) { try { LspdfrBridge.DismissEmergencyUnit(list[i].UnitHandle); } catch { } }
            }
            _coordinator.AbortAll();
            _lastIncidentId = 0;
            _calloutRetryTypes = null;
            _calloutRetryIndex = 0;
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) { ApplyConfig(); }
        }

        private void ApplyConfig()
        {
            AmbientSettings s = new AmbientSettings();
            s.Enabled = _config.GetBool("enabled", true);
            s.AmbientResponseEnabled = _config.GetBool("ambientResponseEnabled", true);
            s.StandingUnitsEnabled = _config.GetBool("standingUnitsEnabled", true);
            s.RejectedCalloutAiEnabled = _config.GetBool("rejectedCalloutAiEnabled", true);
            s.MinIntervalSeconds = _config.GetInt("minIntervalSeconds", 180, 10, 3600);
            s.MaxIntervalSeconds = _config.GetInt("maxIntervalSeconds", 300, s.MinIntervalSeconds, 7200);
            s.MinDistanceMeters = _config.GetInt("minDistanceMeters", 200, 30, 2000);
            s.MaxDistanceMeters = _config.GetInt("maxDistanceMeters", 420, s.MinDistanceMeters, 3000);
            s.EscalationProbabilityPercent = _config.GetInt("escalationProbabilityPercent", 35, 0, 100);
            s.AirSupportProbabilityPercent = _config.GetInt("airSupportProbabilityPercent", 25, 0, 100);
            s.MaxActiveIncidents = _config.GetInt("maxActiveIncidents", 2, 1, 8);
            s.MaxStandingUnits = _config.GetInt("maxStandingUnits", 2, 0, 6);
            s.MaxAmbientVehicles = _config.GetInt("maxAmbientVehicles", 3, 1, 12);
            s.MaxAmbientPeds = _config.GetInt("maxAmbientPeds", 8, 1, 30);
            s.AttachKey = _config.GetString("attachKey", "F7");
            s.UseSpanishAgenciesByZone = _config.GetBool("useSpanishAgenciesByZone", true);
            _settings = s;
            _enabled = s.Enabled;
            _coordinator.Configure(s);
        }

        public void OnTick()
        {
            if (!_enabled || _unloaded) return;
            try
            {
                Stopwatch budget = Stopwatch.StartNew();
                TickAttachKey();
                if (!_calloutsRegistered && !_unloaded) TickCalloutRetry();
                DateTime now = DateTime.UtcNow;
                if (now >= _nextAmbientCheckUtc)
                {
                    _nextAmbientCheckUtc = now.AddMilliseconds(500d);
                    TickRejected(now);
                    TickNewAmbient(now);
                    TickStanding(now);
                }
                TickIncidents(now, budget);
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoAmbientAI tick: " + ex.Message); }
        }

        private void TickAttachKey()
        {
            if (string.IsNullOrWhiteSpace(_settings.AttachKey) || string.Equals(_settings.AttachKey, "None", StringComparison.OrdinalIgnoreCase)) return;
            EcoKey key;
            try { key = EcoKeys.Parse(_settings.AttachKey); } catch { return; }
            if (key == EcoKey.None || !LspdfrBridge.IsKeyPressed(key)) return;
            IList<AmbientIncident> list = _coordinator.Snapshot();
            if (list.Count == 0) return;
            AmbientIncident inc = list[0];
            if (!_coordinator.TryAttach(inc.Id)) return;
            PublishRadio(inc, "enroute");
            PublishDialogue("pol_backup_responding", inc);
            if (_core != null) _core.Log.Info("EcoAmbientAI: jugador se une como apoyo al aviso #" + inc.Id + " (" + AmbientScenarios.DisplayName(inc.Scenario) + ").");
        }

        private void TickRejected(DateTime now)
        {
            if (_coordinator.ActiveCount >= _settings.MaxActiveIncidents) return;
            string zone; EcoVector3 target;
            if (!_coordinator.TryDequeueRejected(out zone, out target)) return;
            AmbientIncident inc = _coordinator.Start(AmbientScenario.FalseAlarmES, zone, target, now, false);
            if (inc == null) return;
            _lastIncidentId = inc.Id;
            _coordinator.Advance(inc.Id, AmbientStage.Dispatched, now);
            PublishState(inc, string.Empty);
            PublishRadio(inc, "dispatch");
            if (_core != null) _core.Log.Info("EcoAmbientAI: aviso no atendido reasignado a unidad IA #" + inc.Id + ".");
        }

        private void TickNewAmbient(DateTime now)
        {
            if (!_settings.AmbientResponseEnabled) return;
            if (_coordinator.ActiveCount >= Math.Max(1, _settings.MaxActiveIncidents)) return;
            if (now < _coordinator.NextAmbientUtc) return;
            ILspdfrWorld world = LspdfrBridge.World;
            EcoVector3 origin = world != null ? world.GetPlayerPosition() : new EcoVector3();
            string zone = ZoneCode();
            AmbientScenario scenario = AmbientScenarios.All[_random.Next(AmbientScenarios.All.Length)];
            EcoVector3 target = StreetPositionNear(origin);
            if (!_coordinator.TryStartNextAmbient(scenario, zone, target, now)) return;
            IList<AmbientIncident> list = _coordinator.Snapshot();
            if (list.Count == 0) return;
            AmbientIncident inc = list[list.Count - 1];
            if (inc.Id <= _lastIncidentId) return;
            _lastIncidentId = inc.Id;
        }

        private void TickStanding(DateTime now)
        {
            if (!_settings.StandingUnitsEnabled) return;
            if (now < _nextStandingUtc) return;
            _nextStandingUtc = now.AddSeconds(60d);
            int standing = _coordinator.TryStanding();
            if (standing < 0) return;
            if (_core != null) _core.Log.Info("EcoAmbientAI: unidad en espera registrada (" + standing + "/" + _settings.MaxStandingUnits + ").");
        }

        private void TickIncidents(DateTime now, Stopwatch budget)
        {
            IList<AmbientIncident> list = _coordinator.Snapshot();
            for (int i = 0; i < list.Count; i++)
            {
                if (budget.Elapsed.TotalMilliseconds >= 1.5d) break;
                AmbientIncident inc = list[i];
                try
                {
                    if (inc.Stage == AmbientStage.Dispatched) DispatchIncident(inc, now);
                    else if (inc.Stage == AmbientStage.EnRoute) TickEnRoute(inc, now);
                    else if (inc.Stage == AmbientStage.OnScene && now >= inc.NextStepUtc) TickOnScene(inc, now);
                    else if (inc.Stage == AmbientStage.Resolving && now >= inc.NextStepUtc)
                    {
                        if (_coordinator.Advance(inc.Id, AmbientStage.Clearing, now))
                        {
                            if (inc.UnitHandle > 0) { LspdfrBridge.DismissEmergencyUnit(inc.UnitHandle); inc.UnitHandle = 0; }
                            PublishRadio(inc, "clear");
                        }
                    }
                    else if (inc.Stage == AmbientStage.Clearing && now >= inc.NextStepUtc) _coordinator.Finish(inc.Id, AmbientStage.Completed, now);
                }
                catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoAmbientAI incidente #" + inc.Id + ": " + ex.Message); }
            }
        }

        private void DispatchIncident(AmbientIncident inc, DateTime now)
        {
            if (!_coordinator.Advance(inc.Id, AmbientStage.EnRoute, now)) return;
            PublishRadio(inc, "dispatch");
            string[] models = AmbientZoneResolver.ModelsFor(inc.Agency);
            List<string> available = new List<string>();
            for (int i = 0; i < models.Length; i++) if (LspdfrBridge.IsModelAvailable(models[i])) available.Add(models[i]);
            ILspdfrWorld world = LspdfrBridge.World;
            EcoVector3 spawn = world != null ? world.GetNextPositionOnStreet(StreetPositionNear(inc.Target)) : inc.Target;
            int handle = 0; string error = null;
            bool ok = false;
            if (available.Count > 0)
                ok = LspdfrBridge.SpawnEmergencyUnit(EmergencyService.Police, available.ToArray(), spawn, inc.Target, out handle, out error);
            if (!ok) ok = LspdfrBridge.RequestBackup(inc.Target, EcoBackupResponseType.Code2, EcoBackupUnitType.LocalUnit, out error);
            if (!ok)
            {
                _coordinator.Finish(inc.Id, AmbientStage.Failed, now);
                if (_core != null) _core.Log.Warn("EcoAmbientAI #" + inc.Id + ": sin unidad disponible (" + error + ").");
                return;
            }
            if (handle > 0)
            {
                _coordinator.SetUnitHandle(inc.Id, handle);
                LspdfrBridge.TaskUnitDriveTo(handle, inc.Target, 14d);
            }
            if (inc.Scenario == AmbientScenario.ArmedDisturbanceES && _coordinator.RollEscalation()) Escalate(inc, now);
            if (_coordinator.RollAirSupport()) inc.RequiresAirSupport = true;
        }

        private void TickEnRoute(AmbientIncident inc, DateTime now)
        {
            if (inc.UnitHandle > 0)
            {
                EcoVector3 pos; double speed; bool valid;
                if (!LspdfrBridge.GetEntityState(inc.UnitHandle, out pos, out speed, out valid) || !valid)
                {
                    _coordinator.Finish(inc.Id, AmbientStage.Failed, now);
                    return;
                }
                if (pos.DistanceTo(inc.Target) > 25d) return;
            }
            else if ((now - inc.CreatedUtc).TotalSeconds < 20d) return;
            if (_coordinator.Advance(inc.Id, AmbientStage.OnScene, now))
            {
                PublishState(inc, string.Empty);
                PublishRadio(inc, "arrive");
                if (inc.Scenario == AmbientScenario.ArmedDisturbanceES && !inc.Escalated && _coordinator.RollEscalation()) Escalate(inc, now);
            }
        }

        private void TickOnScene(AmbientIncident inc, DateTime now)
        {
            if (inc.Escalated && !inc.PlayerAttached) return;
            _coordinator.Advance(inc.Id, AmbientStage.Resolving, now);
        }

        private void Escalate(AmbientIncident inc, DateTime now)
        {
            if (!_coordinator.Advance(inc.Id, AmbientStage.Escalated, now)) return;
            inc.Escalated = true;
            PublishState(inc, string.Empty);
            PublishDialogue("pol_weapon_shots_fired", inc);
            if (_core != null) _core.Log.Info("EcoAmbientAI #" + inc.Id + ": altercado grave escalado (posible huida).");
        }

        private void EnsureSchema()
        {
            if (_core == null || _core.Database == null) return;
            try
            {
                _core.Database.ExecuteScript(@"
CREATE TABLE IF NOT EXISTS ambient_incidents_log (
    incident_id INTEGER PRIMARY KEY,
    scenario TEXT NOT NULL,
    agency TEXT NOT NULL,
    zone TEXT,
    stage TEXT NOT NULL,
    vehicle_model TEXT,
    escalated INTEGER NOT NULL DEFAULT 0,
    air_support INTEGER NOT NULL DEFAULT 0,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_ambient_incidents_agency ON ambient_incidents_log(agency, stage);
CREATE VIEW IF NOT EXISTS v_ambient_summary AS
SELECT agency, stage, COUNT(*) AS total
FROM ambient_incidents_log
GROUP BY agency, stage;
");
            }
            catch { }
        }

        private void PublishState(AmbientIncident inc, string vehicleModel)
        {
            if (_core == null || inc == null) return;
            try
            {
                if (_core.Events != null)
                    _core.Events.Publish(new AmbientIncidentStateChangedEvent(inc.Id, AmbientScenarios.Key(inc.Scenario), inc.Agency, inc.Zone, inc.Stage.ToString(), vehicleModel ?? string.Empty, inc.Escalated, inc.RequiresAirSupport));
                if (_core.Database != null)
                {
                    _core.Database.Execute(
                        @"INSERT INTO ambient_incidents_log (incident_id, scenario, agency, zone, stage, vehicle_model, escalated, air_support, created_at_utc, updated_at_utc)
                          VALUES (@id, @sc, @ag, @zn, @st, @vm, @esc, @air, @now, @now)
                          ON CONFLICT(incident_id) DO UPDATE SET stage=@st, vehicle_model=CASE WHEN @vm='' THEN vehicle_model ELSE @vm END, escalated=@esc, air_support=@air, updated_at_utc=@now",
                        EcoParams.From(new
                        {
                            id = inc.Id,
                            sc = AmbientScenarios.Key(inc.Scenario),
                            ag = inc.Agency ?? "CNP",
                            zn = inc.Zone ?? string.Empty,
                            st = inc.Stage.ToString(),
                            vm = vehicleModel ?? string.Empty,
                            esc = inc.Escalated ? 1 : 0,
                            air = inc.RequiresAirSupport ? 1 : 0,
                            now = DateTimeOffset.UtcNow
                        }));
                }
            }
            catch { }
        }

        private void PublishRadio(AmbientIncident inc, string action)
        {
            IEcoEventBus bus = _core != null ? _core.Events : null;
            if (bus == null) return;
            try { bus.Publish(new EmergencyRadioEvent(inc.Id, "police", action, false, 0d, false, false, false, inc.Target, true)); }
            catch { }
        }

        private void PublishDialogue(string dialogueId, AmbientIncident inc)
        {
            IEcoEventBus bus = _core != null ? _core.Events : null;
            if (bus == null) return;
            try { bus.Publish(new EmergencyDialogueEvent(dialogueId, inc.Id, false, inc.Target, true, "EcoAmbientAI") { Source = "EcoAmbientAI" }); }
            catch { }
        }

        private EcoVector3 StreetPositionNear(EcoVector3 origin)
        {
            double angle = _random.NextDouble() * Math.PI * 2d;
            double min = Math.Max(30, _settings.MinDistanceMeters), max = Math.Max(min, _settings.MaxDistanceMeters);
            double distance = min + (max - min) * _random.NextDouble();
            EcoVector3 raw = new EcoVector3(origin.X + Math.Cos(angle) * distance, origin.Y + Math.Sin(angle) * distance, origin.Z);
            try
            {
                ILspdfrWorld world = LspdfrBridge.World;
                return world != null ? world.GetNextPositionOnStreet(raw) : raw;
            }
            catch { return raw; }
        }

        private static string ZoneCode()
        {
            try
            {
                ILspdfrBridge bridge = LspdfrBridge.Current;
                IEcoZoneContext zone = bridge as IEcoZoneContext;
                if (zone != null)
                {
                    string code = zone.GetPlayerZoneCode();
                    if (!string.IsNullOrWhiteSpace(code)) return code.Trim().ToUpperInvariant();
                }
                string name = LspdfrBridge.GetCurrentZoneName();
                if (!string.IsNullOrWhiteSpace(name)) return name.Trim().ToUpperInvariant();
            }
            catch { }
            return "DOWNT";
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (evt == null || !string.Equals(evt.Command, "ambient", StringComparison.OrdinalIgnoreCase)) return;
            string arg = (evt.Argument ?? "status").Trim().ToLowerInvariant();
            if (arg.Length == 0) arg = "status";
            try
            {
                if (arg == "status")
                {
                    EcoOutput.Print("[EcoAmbientAI] activo=" + _enabled + " incidentes=" + _coordinator.ActiveCount + " enEspera=" + _coordinator.StandingCount +
                        " rechazadosPendientes=" + _coordinator.PendingRejectedCount + " callouts=" + _calloutsRegistered + " attachKey=" + _settings.AttachKey);
                    IList<AmbientIncident> list = _coordinator.Snapshot();
                    for (int i = 0; i < list.Count; i++)
                        EcoOutput.Print("  #" + list[i].Id + " " + AmbientScenarios.Key(list[i].Scenario) + " [" + list[i].Agency + "/" + list[i].Zone + "] " + list[i].Stage + " handle=" + list[i].UnitHandle);
                }
                else if (arg == "start")
                {
                    DateTime now = DateTime.UtcNow;
                    ILspdfrWorld world = LspdfrBridge.World;
                    EcoVector3 origin = world != null ? world.GetPlayerPosition() : new EcoVector3();
                    AmbientScenario scenario = AmbientScenarios.All[_random.Next(AmbientScenarios.All.Length)];
                    AmbientIncident inc = _coordinator.Start(scenario, ZoneCode(), StreetPositionNear(origin), now, false);
                    if (inc == null) EcoOutput.Print("[EcoAmbientAI] sin cupo de incidentes.");
                    else EcoOutput.Print("[EcoAmbientAI] incidente #" + inc.Id + " " + AmbientScenarios.DisplayName(inc.Scenario) + " (" + inc.Agency + "/" + inc.Zone + ").");
                }
                else if (arg == "abort")
                {
                    IList<AmbientIncident> list = _coordinator.Snapshot();
                    for (int i = 0; i < list.Count; i++) if (list[i].UnitHandle > 0) LspdfrBridge.DismissEmergencyUnit(list[i].UnitHandle);
                    _coordinator.AbortAll();
                    EcoOutput.Print("[EcoAmbientAI] incidentes cancelados.");
                }
                else if (arg == "attach")
                {
                    IList<AmbientIncident> list = _coordinator.Snapshot();
                    if (list.Count == 0) EcoOutput.Print("[EcoAmbientAI] no hay aviso activo.");
                    else if (_coordinator.TryAttach(list[0].Id)) { PublishRadio(list[0], "enroute"); PublishDialogue("pol_backup_responding", list[0]); EcoOutput.Print("[EcoAmbientAI] apoyo asignado al aviso #" + list[0].Id + "."); }
                }
                else if (arg == "standing")
                {
                    int standing = _coordinator.TryStanding();
                    EcoOutput.Print(standing < 0 ? "[EcoAmbientAI] no se puede añadir unidad en espera (límite o desactivado)." : "[EcoAmbientAI] unidad en espera " + standing + "/" + _settings.MaxStandingUnits + ".");
                }
                else EcoOutput.Print("Uso: eco ambient <status|start|abort|attach|standing>");
            }
            catch (Exception ex) { EcoOutput.Print("[EcoAmbientAI] error: " + ex.Message); }
        }

        /// <summary>
        /// Reintenta registrar los 4 callouts escalonados (1 por tick cada 250 ms) para respetar el
        /// presupuesto de 2 ms; al completar los 4 escribe una linea informativa en el log.
        /// </summary>
        private void TickCalloutRetry()
        {
            DateTime now = DateTime.UtcNow;
            if (_calloutRetryTypes == null)
            {
                if (now < _nextCalloutRetryUtc) return;
                try { _calloutRetryTypes = GetCalloutTypes(); }
                catch (Exception ex)
                {
                    _nextCalloutRetryUtc = now.AddSeconds(5d);
                    if (_core != null) _core.Log.Warn("EcoAmbientAI: callouts no disponibles aún: " + ex.Message);
                    return;
                }
                _calloutRetryIndex = 0;
                _nextCalloutStepUtc = now;
            }
            if (now < _nextCalloutStepUtc) return;
            if (_calloutRetryIndex >= _calloutRetryTypes.Length) { MarkCalloutsRegistered(); return; }
            Type type = _calloutRetryTypes[_calloutRetryIndex];
            bool ok = false;
            try { ok = LspdfrBridge.RegisterCallout(type); }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoAmbientAI: no se pudo registrar " + type.Name + ": " + ex.Message); }
            if (!ok)
            {
                _nextCalloutRetryUtc = now.AddSeconds(5d);
                return;
            }
            _calloutRetryIndex++;
            if (_calloutRetryIndex >= _calloutRetryTypes.Length) { MarkCalloutsRegistered(); return; }
            _nextCalloutStepUtc = now.AddMilliseconds(250d);
        }

        private void MarkCalloutsRegistered()
        {
            bool wasRegistered = _calloutsRegistered;
            _calloutsRegistered = true;
            _calloutRetryTypes = null;
            _calloutRetryIndex = 0;
            if (!wasRegistered && _core != null)
                _core.Log.Info("EcoAmbientAI: 4 callouts registrados en LSPDFR correctamente (reintento en tick).");
        }

        private void RegisterCallouts()
        {
            if (_unloaded || !LspdfrBridge.IsInstalled) return;
            bool all = true;
            try
            {
                Type[] types = GetCalloutTypes();
                for (int i = 0; i < types.Length; i++)
                {
                    try
                    {
                        if (!LspdfrBridge.RegisterCallout(types[i])) all = false;
                    }
                    catch (Exception ex) { all = false; if (_core != null) _core.Log.Warn("EcoAmbientAI: no se pudo registrar " + types[i].Name + ": " + ex.Message); }
                }
                _calloutsRegistered = all;
            }
            catch (Exception ex)
            {
                _calloutsRegistered = false;
                if (_core != null) _core.Log.Warn("EcoAmbientAI: callouts no disponibles aún: " + ex.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Type[] GetCalloutTypes()
        {
            return new[]
            {
                typeof(EcoAmbientOfficerDownCallout), typeof(EcoAmbientPursuitCallout),
                typeof(EcoAmbientAssistCallout), typeof(EcoAmbientShotsFiredCallout)
            };
        }
    }
}
