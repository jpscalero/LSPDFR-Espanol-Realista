using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoEmergencyDispatch
{
    /// <summary>
    /// Emergency service dispatch resource. Wraps EcoEmergencyDispatchCore (FSM), exposes real spawning via
    /// ILspdfrBridge (main thread), publishes typed events, persists incidents/dispatches in SQLite (parameterized)
    /// and consumes requests/cancellations from the EventBus (MDT, EcoScene).
    /// Config: enabled, watchdogIntervalMs=500, maxVehicles=6, maxPeds=14, allowFallbackSpawner=true,
    /// departTimeoutSeconds=90, enRouteTimeoutSeconds=120, workSeconds=15, spawnOffsetMeters=80.
    /// </summary>
    public sealed class EcoEmergencyDispatchResource : IEcoResource
    {
        private sealed class Meta
        {
            public long DbId;
            public long IncidentId;
            public EmergencyService Service;
            public string UnitId = string.Empty;
            public int Handle;
            public EcoVector3 Target;
            public bool PedIsDead;
            public DateTime WorkUntilUtc;
            public DateTime DepartSinceUtc;
            public DateTime ArrivalEarliestUtc;
            public bool ForensicsRequested;
        }

        private readonly object _sync = new object();
        private readonly EcoEmergencyDispatchCore _core = new EcoEmergencyDispatchCore();
        private readonly Dictionary<long, Meta> _meta = new Dictionary<long, Meta>();
        private readonly Queue<long> _pending = new Queue<long>();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private IEcoCore _coreApi;
        private IEcoConfig _config;
        private bool _enabled = true;
        private int _watchdogIntervalMs = 500;
        private bool _allowFallbackSpawner = true;
        private int _workSeconds = 15;
        private double _spawnOffsetMeters = 80d;
        private readonly Dictionary<EmergencyService, string[]> _models = new Dictionary<EmergencyService, string[]>();
        private DateTime _nextWatchdogUtc = DateTime.MinValue;
        private readonly Queue<long> _watchdogQueue = new Queue<long>();

        public string ResourceName { get { return "EcoEmergencyDispatch"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public EcoEmergencyDispatchCore Core { get { return _core; } }
        public int ActiveCount { get { lock (_sync) return _meta.Count; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _coreApi = core;
            _config = core.Config;
            ApplyConfig();
            EnsureSchema();
            _config.Reloaded += OnConfigReloaded;
            _subscriptions.Add(core.Events.Subscribe<EmergencyServiceRequestedEvent>(OnServiceRequested));
            _subscriptions.Add(core.Events.Subscribe<EmergencyServiceCancelledEvent>(OnServiceCancelled));
            core.Log.Info("EcoEmergencyDispatch ready (watchdog " + _watchdogIntervalMs + " ms, fallbackSpawner=" + _allowFallbackSpawner + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            for (int i = 0; i < _subscriptions.Count; i++) { try { _subscriptions[i].Dispose(); } catch { } }
            _subscriptions.Clear();
            List<Meta> metas;
            lock (_sync)
            {
                metas = new List<Meta>(_meta.Values);
                _pending.Clear();
            }
            for (int i = 0; i < metas.Count; i++)
            {
                Meta m = metas[i];
                if (m.Handle > 0) LspdfrBridge.DismissEmergencyUnit(m.Handle);
                if (_core.Fail(m.IncidentId, "unloaded"))
                {
                    try { PersistIncident(m, EmergencyState.Failed, "failed:unloaded", DateTime.UtcNow); } catch { }
                }
            }
            lock (_sync) { _meta.Clear(); }
        }

        public void OnTick() { if (_enabled) Pump(DateTime.UtcNow); }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _watchdogIntervalMs = _config.GetInt("watchdogIntervalMs", 500, 100, 5000);
            _allowFallbackSpawner = _config.GetBool("allowFallbackSpawner", true);
            _workSeconds = _config.GetInt("workSeconds", 15, 1, 600);
            _spawnOffsetMeters = _config.GetDouble("spawnOffsetMeters", 80d, 10d, 500d);
            SetModels(EmergencyService.Fire, "fireModels", new[] { "firetruk1", "firetruk", "fbi2", "bmwdgpe" });
            SetModels(EmergencyService.Ems, "emsModels", new[] { "sprintersamur", "ambulance", "bmwsamur", "porschesamur" });
            SetModels(EmergencyService.Tow, "towModels", new[] { "poltowtruck", "towtruck", "towtruck2", "flatbed" });
            SetModels(EmergencyService.Forensics, "forensicsModels", new[] { "romero", "speedo" });
            // maxVehicles / maxPeds / departTimeoutSeconds / enRouteTimeoutSeconds are applied to the FSM core.
            int maxVehicles = _config.GetInt("maxVehicles", EcoEmergencyDispatchCore.MaxVehicles, 1, 50);
            int maxPeds = _config.GetInt("maxPeds", EcoEmergencyDispatchCore.MaxPeds, 1, 100);
            int departTimeout = _config.GetInt("departTimeoutSeconds", 90, 10, 600);
            int enRouteTimeout = _config.GetInt("enRouteTimeoutSeconds", 120, 10, 900);
            _core.Configure(maxVehicles, maxPeds, departTimeout, enRouteTimeout);
        }

        private void SetModels(EmergencyService service, string key, string[] fallback)
        {
            List<string> result = new List<string>();
            foreach (string model in _config.GetStringList(key))
            {
                if (!string.IsNullOrWhiteSpace(model) && !result.Contains(model.Trim())) result.Add(model.Trim());
            }
            foreach (string model in fallback) if (!result.Contains(model)) result.Add(model);
            _models[service] = result.ToArray();
        }

        private void EnsureSchema()
        {
            try { _coreApi.Database.Execute("PRAGMA foreign_keys = ON"); } catch { }
            _coreApi.Database.ExecuteScript(@"
CREATE TABLE IF NOT EXISTS emergency_schema_version (
    version INTEGER PRIMARY KEY,
    applied_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS emergency_incidents (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    ref_id INTEGER NOT NULL,
    service TEXT NOT NULL,
    state TEXT NOT NULL,
    unit_id TEXT,
    distance_m REAL NOT NULL DEFAULT 0,
    ped_is_dead INTEGER NOT NULL DEFAULT 0,
    pos_x REAL NOT NULL DEFAULT 0,
    pos_y REAL NOT NULL DEFAULT 0,
    pos_z REAL NOT NULL DEFAULT 0,
    reason TEXT,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS emergency_dispatches (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    incident_id INTEGER NOT NULL,
    unit_id TEXT,
    engine TEXT,
    state TEXT,
    created_at_utc TEXT NOT NULL,
    FOREIGN KEY (incident_id) REFERENCES emergency_incidents(id) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS idx_emergency_incidents_state ON emergency_incidents(state);
CREATE INDEX IF NOT EXISTS idx_emergency_dispatches_incident ON emergency_dispatches(incident_id);
");
            long versions = _coreApi.Database.Scalar<long>("SELECT COUNT(*) FROM emergency_schema_version WHERE version = 1");
            if (versions == 0)
                _coreApi.Database.Execute("INSERT INTO emergency_schema_version(version, applied_at_utc) VALUES (1, @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));
        }

        private void OnServiceRequested(EmergencyServiceRequestedEvent evt)
        {
            if (!_enabled || evt == null) return;
            RequestService(evt.Service, evt.Position, evt.Reason, evt.PedIsDead, evt.MultipleCasualties);
        }

        private void OnServiceCancelled(EmergencyServiceCancelledEvent evt)
        {
            if (evt == null) return;
            Cancel(evt.IncidentId, evt.Reason);
        }

        /// <summary>Creates a Requested incident, persists it and queues its dispatch for the next Pump/OnTick.</summary>
        public long RequestService(EmergencyService service, EcoVector3 position, string reason, bool pedIsDead = false, bool multipleCasualties = false)
        {
            EmergencyIncident incident = _core.Request(service);
            Meta meta = new Meta { IncidentId = incident.Id, Service = service, Target = position, PedIsDead = pedIsDead };
            DateTimeOffset now = DateTimeOffset.UtcNow;
            lock (_sync)
            {
                try
                {
                    using (IEcoTransaction tx = _coreApi.Database.BeginTransaction())
                    {
                        tx.Execute("INSERT INTO emergency_incidents(ref_id, service, state, unit_id, distance_m, ped_is_dead, pos_x, pos_y, pos_z, reason, created_at_utc, updated_at_utc) VALUES (@refid, @service, 'Requested', '', 0, @dead, @x, @y, @z, @reason, @now, @now)",
                            EcoParams.From(new { refid = incident.Id, service = service.ToString().ToLowerInvariant(), dead = pedIsDead ? 1 : 0, x = position.X, y = position.Y, z = position.Z, reason = reason ?? string.Empty, now = now }));
                        tx.Commit();
                        meta.DbId = _coreApi.Database.Scalar<long>("SELECT id FROM emergency_incidents WHERE ref_id = @refid ORDER BY id DESC LIMIT 1", EcoParams.From(new { refid = incident.Id }));
                    }
                }
                catch (Exception ex) { if (_coreApi != null) _coreApi.Log.Warn("EcoEmergencyDispatch DB: " + ex.Message); }
                _meta[incident.Id] = meta;
                _pending.Enqueue(incident.Id);
            }
            Publish(incident.Id, service, EmergencyState.Requested, string.Empty, 0d, pedIsDead, position, reason ?? string.Empty);
            return incident.Id;
        }

        public bool Cancel(long id, string reason)
        {
            Meta meta = FindMeta(id);
            if (meta == null) return false;
            if (meta.Handle > 0) LspdfrBridge.DismissEmergencyUnit(meta.Handle);
            bool ok = _core.Fail(meta.IncidentId, reason ?? "cancelled");
            if (ok)
            {
                PersistIncident(meta, EmergencyState.Failed, "failed:" + (reason ?? "cancelled"), DateTime.UtcNow);
                EmergencyIncident inc = _core.Get(meta.IncidentId);
                Publish(meta.IncidentId, meta.Service, EmergencyState.Failed, meta.UnitId, inc != null ? inc.DistanceMeters : 0d, meta.PedIsDead, meta.Target, "cancelled");
            }
            lock (_sync) { _meta.Remove(meta.IncidentId); }
            return ok;
        }

        private Meta FindMeta(long id)
        {
            lock (_sync)
            {
                Meta m;
                if (_meta.TryGetValue(id, out m)) return m;
                foreach (Meta candidate in _meta.Values) if (candidate.DbId == id) return candidate;
                return null;
            }
        }

        /// <summary>Main-thread pump with injectable clock (tests use synthetic times). Budget: 2 ms for dispatches.</summary>
        public void Pump(DateTime nowUtc)
        {
            if (!_enabled) return;
            Stopwatch budget = Stopwatch.StartNew();
            while (budget.Elapsed.TotalMilliseconds < 2.0)
            {
                long id;
                lock (_sync) { if (_pending.Count == 0) break; id = _pending.Dequeue(); }
                try { DispatchNow(id, nowUtc); }
                catch (Exception ex) { if (_coreApi != null) _coreApi.Log.Warn("EcoEmergencyDispatch dispatch: " + ex.Message); }
            }
            if (_watchdogQueue.Count==0 && nowUtc>=_nextWatchdogUtc)
            {
                _nextWatchdogUtc=nowUtc.AddMilliseconds(_watchdogIntervalMs);
                lock (_sync) foreach (long id in _meta.Keys) _watchdogQueue.Enqueue(id);
            }
            if (_watchdogQueue.Count>0 && budget.Elapsed.TotalMilliseconds<2)
            {
                Meta meta;
                lock (_sync) _meta.TryGetValue(_watchdogQueue.Dequeue(),out meta);
                if (meta!=null) try { WatchOne(meta,nowUtc); }
                catch (Exception ex) { if (_coreApi!=null) _coreApi.Log.Warn("EcoEmergencyDispatch watchdog: "+ex.Message); }
            }
        }

        private void DispatchNow(long incidentId, DateTime nowUtc)
        {
            Meta meta;
            lock (_sync) { if (!_meta.TryGetValue(incidentId, out meta)) return; }
            int handle = 0;
            string unitId = null;
            string engine = null;
            string error = null;
            bool ok = false;
            switch (meta.Service)
            {
                case EmergencyService.Fire:
                    ok = LspdfrBridge.RequestBackup(meta.Target, EcoBackupResponseType.Code3, EcoBackupUnitType.Firetruck, out error);
                    if (ok) { unitId = "BOMBA-" + incidentId.ToString(CultureInfo.InvariantCulture); engine = "ultimatebackup"; }
                    else if (_allowFallbackSpawner) ok = TrySpawn(meta, new[] { "firetruk1", "firetruk", "fbi2" }, out handle, out error);
                    break;
                case EmergencyService.Ems:
                    ok = LspdfrBridge.RequestBackup(meta.Target, EcoBackupResponseType.Code2, EcoBackupUnitType.Ambulance, out error);
                    if (ok) { unitId = "SVA-" + incidentId.ToString(CultureInfo.InvariantCulture); engine = "ultimatebackup"; }
                    else if (_allowFallbackSpawner) ok = TrySpawn(meta, new[] { "sprintersamur", "ambulance", "bmwsamur" }, out handle, out error);
                    break;
                case EmergencyService.Tow:
                    ok = LspdfrBridge.RequestBackup(meta.Target, EcoBackupResponseType.Code2, EcoBackupUnitType.Tow, out error);
                    if (ok) { unitId = "GRUA-" + incidentId.ToString(CultureInfo.InvariantCulture); engine = "stoptheped"; }
                    else if (_allowFallbackSpawner) ok = TrySpawn(meta, new[] { "poltowtruck", "towtruck", "towtruck2", "flatbed" }, out handle, out error);
                    break;
                case EmergencyService.Forensics:
                    ok = LspdfrBridge.RequestBackup(meta.Target, EcoBackupResponseType.Code2, EcoBackupUnitType.Forensics, out error);
                    if (ok) { unitId = "FUNERARIA-" + incidentId.ToString(CultureInfo.InvariantCulture); engine = "stoptheped"; }
                    else if (_allowFallbackSpawner) ok = TrySpawn(meta, new[] { "romero", "speedo" }, out handle, out error);
                    break;
                default:
                    ok = LspdfrBridge.RequestBackup(meta.Target, EcoBackupResponseType.Code3, EcoBackupUnitType.LocalUnit, out error);
                    if (ok) { unitId = "ZETA-" + incidentId.ToString(CultureInfo.InvariantCulture); engine = "lspdfr"; }
                    break;
            }
            if (!ok)
            {
                _core.Fail(incidentId, "no_unit");
                PersistIncident(meta, EmergencyState.Failed, "failed:no_unit", nowUtc);
                Publish(incidentId, meta.Service, EmergencyState.Failed, string.Empty, 0d, meta.PedIsDead, meta.Target, "no_unit:" + (error ?? string.Empty));
                lock (_sync) { _meta.Remove(incidentId); }
                return;
            }
            if (unitId == null) unitId = (meta.Service + "-" + handle.ToString(CultureInfo.InvariantCulture)).ToUpperInvariant();
            if (engine == null) engine = "fallback_spawn";
            string dispatchError;
            if (!_core.Dispatch(incidentId, unitId, nowUtc, out dispatchError))
            {
                if (handle > 0) LspdfrBridge.DismissEmergencyUnit(handle);
                _core.Fail(incidentId, "capacity");
                PersistIncident(meta, EmergencyState.Failed, "failed:capacity", nowUtc);
                Publish(incidentId, meta.Service, EmergencyState.Failed, unitId, 0d, meta.PedIsDead, meta.Target, dispatchError ?? "capacity");
                lock (_sync) { _meta.Remove(incidentId); }
                return;
            }
            meta.Handle = handle; meta.UnitId = unitId;
            // External units (UltimateBackup/StopThePed, Handle == 0) have no measurable position: give them a
            // realistic minimum ETA of 18-35 s so Arrived/Working never fire 0.5 s after dispatch.
            meta.ArrivalEarliestUtc = handle > 0 ? DateTime.MinValue : nowUtc.AddSeconds(18d + (incidentId % 18L));
            PersistIncident(meta, EmergencyState.Dispatched, "dispatched", nowUtc);
            InsertDispatch(meta, unitId, engine, "Dispatched", nowUtc);
            Publish(incidentId, meta.Service, EmergencyState.Dispatched, unitId, 0d, meta.PedIsDead, meta.Target, engine);
            try
            {
                if (_coreApi != null)
                {
                    EcoVector3 spawnApprox = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : meta.Target;
                    _coreApi.Events.Publish(new EmergencyResponderSpawnedEvent(incidentId, meta.Service, unitId, engine, handle, spawnApprox, meta.Target));
                }
            }
            catch { }
            if (handle > 0) LspdfrBridge.TaskUnitDriveTo(handle, meta.Target, 14d);
            if (_core.MarkEnRoute(incidentId, nowUtc))
            {
                PersistIncident(meta, EmergencyState.EnRoute, "enroute", nowUtc);
                Publish(incidentId, meta.Service, EmergencyState.EnRoute, unitId, 0d, meta.PedIsDead, meta.Target, string.Empty);
            }
        }

        private bool TrySpawn(Meta meta, string[] candidates, out int handle, out string error)
        {
            handle = 0; error = null;
            string[] configured;
            if (_models.TryGetValue(meta.Service, out configured)) candidates = configured;
            List<string> available = new List<string>();
            for (int i = 0; i < candidates.Length; i++) if (LspdfrBridge.IsModelAvailable(candidates[i])) available.Add(candidates[i]);
            if (available.Count == 0) { error = "ningún modelo disponible (" + string.Join(",", candidates) + ")"; return false; }
            EcoVector3 origin;
            try { origin = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : meta.Target; } catch { origin = meta.Target; }
            EcoVector3 raw = new EcoVector3(origin.X + _spawnOffsetMeters, origin.Y, origin.Z);
            EcoVector3 spawnPos = LspdfrBridge.World != null ? LspdfrBridge.World.GetNextPositionOnStreet(raw) : raw;
            bool ok = LspdfrBridge.SpawnEmergencyUnit(meta.Service, available.ToArray(), spawnPos, meta.Target, out handle, out error);
            if (ok && handle > 0) LspdfrBridge.TaskUnitDriveTo(handle, meta.Target, 14d);
            return ok;
        }

        private void WatchdogPass(DateTime nowUtc)
        {
            List<Meta> metas;
            lock (_sync) { metas = new List<Meta>(_meta.Values); }
            for (int i = 0; i < metas.Count; i++)
            {
                Meta meta = metas[i];
                try { WatchOne(meta, nowUtc); }
                catch (Exception ex) { if (_coreApi != null) _coreApi.Log.Warn("EcoEmergencyDispatch watchdog: " + ex.Message); }
            }
        }

        private void WatchOne(Meta meta, DateTime nowUtc)
        {
            EmergencyIncident inc = _core.Get(meta.IncidentId);
            if (inc == null) return;
            if (inc.State == EmergencyState.Working && nowUtc >= meta.WorkUntilUtc)
            {
                if (_core.MarkDeparting(meta.IncidentId, nowUtc))
                {
                    meta.DepartSinceUtc = nowUtc;
                    PersistIncident(meta, EmergencyState.Departing, "departing", nowUtc);
                    Publish(meta.IncidentId, meta.Service, EmergencyState.Departing, meta.UnitId, inc.DistanceMeters, meta.PedIsDead, meta.Target, string.Empty);
                    if (meta.Handle > 0)
                    {
                        var work = LspdfrBridge.Current as IEcoEmergencyWork;
                        if (work != null) work.EndEmergencyWork(meta.Handle);
                        else { LspdfrBridge.DismissEmergencyUnit(meta.Handle); CompleteIncident(meta, nowUtc); }
                    }
                    return;
                }
            }
            if (inc.State == EmergencyState.Departing && nowUtc >= meta.DepartSinceUtc.AddSeconds(10d))
            {
                if (meta.Handle > 0) LspdfrBridge.DismissEmergencyUnit(meta.Handle);
                CompleteIncident(meta, nowUtc);
                return;
            }
            if (inc.State == EmergencyState.Working && meta.Handle > 0)
            {
                var work=LspdfrBridge.Current as IEcoEmergencyWork;
                if (work != null) work.TickEmergencyWork(meta.Handle);
            }
            double speed = 0d;
            double distance = inc.DistanceMeters;
            bool dead = meta.PedIsDead;
            if (meta.Handle > 0)
            {
                EcoVector3 pos; double entitySpeed; bool valid;
                if (!LspdfrBridge.GetEntityState(meta.Handle, out pos, out entitySpeed, out valid) || !valid)
                {
                    _core.Fail(meta.IncidentId, "entity_lost");
                    PersistIncident(meta, EmergencyState.Failed, "failed:entity_lost", nowUtc);
                    Publish(meta.IncidentId, meta.Service, EmergencyState.Failed, meta.UnitId, distance, dead, meta.Target, "entity_lost");
                    lock (_sync) { _meta.Remove(meta.IncidentId); }
                    return;
                }
                speed = entitySpeed;
                distance = pos.DistanceTo(meta.Target);
                // The unit handle identifies its vehicle, not the patient.
            }
            else
            {
                EcoVector3 player = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : meta.Target;
                distance = player.DistanceTo(meta.Target);
                speed = inc.State == EmergencyState.EnRoute ? 10d : 0d;
                if (inc.State == EmergencyState.Dispatched || inc.State == EmergencyState.EnRoute)
                {
                    // Hold the entity-less unit en route until its minimum realistic ETA.
                    double remaining = (meta.ArrivalEarliestUtc - nowUtc).TotalSeconds;
                    if (remaining > 0d) distance = Math.Max(distance, 25d + remaining * 10d);
                }
            }
            string result = _core.Watchdog(meta.IncidentId, speed, distance, nowUtc);
            if (result == "arrived")
            {
                if (EmergencyScenePolicy.RequestForensics(meta.Service,dead,meta.ForensicsRequested))
                {
                    meta.ForensicsRequested=true;
                    bool exists=false;
                    lock (_sync) foreach (var other in _meta.Values)
                        if (other.Service==EmergencyService.Forensics && other.Target.DistanceTo(meta.Target)<15) { exists=true; break; }
                    if (!exists) RequestService(EmergencyService.Forensics,meta.Target,"Paciente fallecido",true);
                }
                PersistIncident(meta, EmergencyState.Arrived, "arrived", nowUtc, distance);
                Publish(meta.IncidentId, meta.Service, EmergencyState.Arrived, meta.UnitId, distance, dead, meta.Target, string.Empty);
                try
                {
                    if (_coreApi != null)
                        _coreApi.Events.Publish(new EmergencyUnitArrivedEvent(meta.IncidentId, meta.Service, meta.UnitId, distance));
                }
                catch { }
                if (_core.MarkWorking(meta.IncidentId))
                {
                    var work=LspdfrBridge.Current as IEcoEmergencyWork;
                    if (meta.Handle > 0 && work!=null) work.StartEmergencyWork(meta.Handle,meta.Service,meta.Target);
                    meta.WorkUntilUtc = nowUtc.AddSeconds(_workSeconds);
                    PersistIncident(meta, EmergencyState.Working, "working", nowUtc, distance);
                    Publish(meta.IncidentId, meta.Service, EmergencyState.Working, meta.UnitId, distance, dead, meta.Target, string.Empty);
                }
            }
            else if (result == "reroute" || result == "relocate")
            {
                if (meta.Handle > 0) LspdfrBridge.TaskUnitDriveTo(meta.Handle, meta.Target, 14d);
                if (_coreApi != null) _coreApi.Log.Info("EcoEmergencyDispatch #" + meta.IncidentId + ": " + result + ".");
            }
            else if (result == "timeout" || result == "depart_timeout")
            {
                if (meta.Handle > 0) LspdfrBridge.DismissEmergencyUnit(meta.Handle);
                PersistIncident(meta, EmergencyState.Failed, "failed:" + result, nowUtc, distance);
                Publish(meta.IncidentId, meta.Service, EmergencyState.Failed, meta.UnitId, distance, dead, meta.Target, result);
                lock (_sync) { _meta.Remove(meta.IncidentId); }
            }
        }

        private void CompleteIncident(Meta meta, DateTime nowUtc)
        {
            if (!_core.Complete(meta.IncidentId)) return;
            PersistIncident(meta, EmergencyState.Completed, "completed", nowUtc);
            Publish(meta.IncidentId, meta.Service, EmergencyState.Completed, meta.UnitId, 0d, meta.PedIsDead, meta.Target, string.Empty);
            lock (_sync) { _meta.Remove(meta.IncidentId); }
        }

        private void PersistIncident(Meta meta, EmergencyState state, string reason, DateTime nowUtc, double distance = 0d)
        {
            if (_coreApi == null || meta.DbId <= 0) return;
            try
            {
                _coreApi.Database.Execute("UPDATE emergency_incidents SET state=@state, unit_id=@unit, distance_m=@dist, ped_is_dead=@dead, reason=CASE WHEN reason IS NULL OR reason='' THEN @reason ELSE reason END, updated_at_utc=@now WHERE id=@id",
                    EcoParams.From(new { state = state.ToString(), unit = meta.UnitId ?? string.Empty, dist = distance, dead = meta.PedIsDead ? 1 : 0, reason = reason ?? string.Empty, now = new DateTimeOffset(nowUtc), id = meta.DbId }));
            }
            catch (Exception ex) { if (_coreApi != null) _coreApi.Log.Warn("EcoEmergencyDispatch DB update: " + ex.Message); }
        }

        private void InsertDispatch(Meta meta, string unitId, string engine, string state, DateTime nowUtc)
        {
            if (_coreApi == null || meta.DbId <= 0) return;
            try
            {
                _coreApi.Database.Execute("INSERT INTO emergency_dispatches(incident_id, unit_id, engine, state, created_at_utc) VALUES (@incident, @unit, @engine, @state, @now)",
                    EcoParams.From(new { incident = meta.DbId, unit = unitId ?? string.Empty, engine = engine ?? string.Empty, state = state ?? string.Empty, now = new DateTimeOffset(nowUtc) }));
            }
            catch (Exception ex) { if (_coreApi != null) _coreApi.Log.Warn("EcoEmergencyDispatch DB dispatch: " + ex.Message); }
        }

        private void Publish(long incidentId, EmergencyService service, EmergencyState state, string unitId, double distance, bool dead, EcoVector3 position, string detail)
        {
            if (_coreApi == null) return;
            try { _coreApi.Events.Publish(new EmergencyDispatchEvent(incidentId, service, state, unitId, distance, dead, position, detail)); }
            catch (Exception ex) { try { _coreApi.Log.Warn("EcoEmergencyDispatch publish: " + ex.Message); } catch { } }
        }
    }
}
