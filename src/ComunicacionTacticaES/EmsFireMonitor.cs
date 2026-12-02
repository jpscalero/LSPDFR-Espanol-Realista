using System;
using System.Collections.Generic;
using LSPD_First_Response;
using Rage;

namespace ComunicacionTacticaES
{
    internal enum AgencyUnitKind
    {
        Ems = 0,
        Fire = 1
    }

    internal sealed class TrackedEmergencyUnit
    {
        public uint Handle;
        public AgencyUnitKind Kind;
        public Vehicle Vehicle;
        public DateTime CreatedUtc;
        public DateTime ArrivedUtc;
        public bool AnnouncedDispatch;
        public bool AnnouncedOnScene;
        public bool AnnouncedWrapUp;
    }

    /// <summary>
    /// Supervisa unidades reales de Ambulancia (EMS), Bomberos (Fire Department),
    /// helicóptero policial ('polmav') e incendios activos en el mundo de GTA V.
    /// </summary>
    internal sealed class EmsFireMonitor
    {
        private readonly Dictionary<uint, TrackedEmergencyUnit> _tracked = new Dictionary<uint, TrackedEmergencyUnit>();
        private readonly TacticalConfig _config;
        private readonly AudioQueueManager _queue;
        private readonly TransmissionLibrary _library;
        private readonly LocationResolver _resolver;

        private DateTime _lastScanUtc = DateTime.MinValue;
        private DateTime _lastEmsDispatchUtc = DateTime.MinValue;
        private DateTime _lastFireDispatchUtc = DateTime.MinValue;
        private DateTime _lastProactiveFireUtc = DateTime.MinValue;
        private volatile bool _airUnitNearby;

        public EmsFireMonitor(TacticalConfig config, AudioQueueManager queue, TransmissionLibrary library, LocationResolver resolver)
        {
            _config = config;
            _queue = queue;
            _library = library;
            _resolver = resolver;
        }

        public bool IsAirUnitPresent
        {
            get { return _airUnitNearby; }
        }

        public void OnBackupCreated(Vehicle veh, Vector3 spawnPos, EBackupResponseType respType, EBackupUnitType unitType, string agencyScriptName)
        {
            if (!_config.EnableEmsFireComms || veh == null || !veh.IsValid())
            {
                return;
            }
            if (unitType == EBackupUnitType.Ambulance)
            {
                RegisterUnit(veh, AgencyUnitKind.Ems, true);
            }
            else if (unitType == EBackupUnitType.Firetruck)
            {
                RegisterUnit(veh, AgencyUnitKind.Fire, true);
            }
        }

        private void RegisterUnit(Vehicle veh, AgencyUnitKind kind, bool requestedByPolice)
        {
            uint id = veh.Handle.Value;
            if (_tracked.ContainsKey(id))
            {
                return;
            }
            DateTime now = DateTime.UtcNow;
            TrackedEmergencyUnit unit = new TrackedEmergencyUnit();
            unit.Handle = id;
            unit.Kind = kind;
            unit.Vehicle = veh;
            unit.CreatedUtc = now;
            _tracked[id] = unit;

            ResolvedLocation loc = _resolver.Resolve(veh.Position);
            if (kind == AgencyUnitKind.Ems)
            {
                if ((now - _lastEmsDispatchUtc).TotalSeconds >= 28.0)
                {
                    _lastEmsDispatchUtc = now;
                    unit.AnnouncedDispatch = true;
                    _queue.Enqueue(_library.BuildEmsDispatched(loc));
                }
            }
            else
            {
                if ((now - _lastFireDispatchUtc).TotalSeconds >= 28.0)
                {
                    _lastFireDispatchUtc = now;
                    unit.AnnouncedDispatch = true;
                    _queue.Enqueue(_library.BuildFireDispatched(requestedByPolice, _config, loc));
                }
            }
        }

        public void Tick()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastScanUtc).TotalMilliseconds < 1800.0)
            {
                return;
            }
            _lastScanUtc = now;

            Ped playerPed = Game.LocalPlayer.Character;
            if (playerPed == null || !playerPed.IsValid())
            {
                return;
            }
            Vector3 playerPos = playerPed.Position;
            float maxDist = (float)_config.EmsFireScanDistance;

            bool foundPolmav = false;
            bool hasFireUnitTracked = false;

            Vehicle[] vehicles = World.GetAllVehicles();
            for (int i = 0; i < vehicles.Length; i++)
            {
                Vehicle v = vehicles[i];
                if (v == null || !v.IsValid())
                {
                    continue;
                }
                string modelName = v.Model.Name != null ? v.Model.Name.ToLowerInvariant() : string.Empty;
                float d = Vector3.Distance(playerPos, v.Position);

                if (modelName == "polmav" && d < 420f && v.Driver != null && v.Driver.IsValid() && !v.Driver.IsDead)
                {
                    foundPolmav = true;
                }

                if (!_config.EnableEmsFireComms || d > maxDist)
                {
                    continue;
                }
                bool isAmb = (modelName == "ambulance");
                bool isFire = (modelName == "firetruk");
                if (!isAmb && !isFire)
                {
                    continue;
                }
                if (v.Driver == null || !v.Driver.IsValid() || v.Driver.IsDead)
                {
                    continue;
                }
                if (isFire) hasFireUnitTracked = true;

                uint h = v.Handle.Value;
                if (!_tracked.ContainsKey(h) && (v.IsSirenOn || d < 75f))
                {
                    bool alreadyArrived = (d < 30f && v.Speed < 2.2f);
                    TrackedEmergencyUnit unit = new TrackedEmergencyUnit();
                    unit.Handle = h;
                    unit.Kind = isAmb ? AgencyUnitKind.Ems : AgencyUnitKind.Fire;
                    unit.Vehicle = v;
                    unit.CreatedUtc = now;
                    _tracked[h] = unit;

                    if (!alreadyArrived)
                    {
                        ResolvedLocation loc = _resolver.Resolve(playerPos);
                        if (unit.Kind == AgencyUnitKind.Ems && (now - _lastEmsDispatchUtc).TotalSeconds >= 28.0)
                        {
                            _lastEmsDispatchUtc = now;
                            unit.AnnouncedDispatch = true;
                            _queue.Enqueue(_library.BuildEmsDispatched(loc));
                        }
                        else if (unit.Kind == AgencyUnitKind.Fire && (now - _lastFireDispatchUtc).TotalSeconds >= 28.0)
                        {
                            _lastFireDispatchUtc = now;
                            unit.AnnouncedDispatch = true;
                            _queue.Enqueue(_library.BuildFireDispatched(true, _config, loc));
                        }
                    }
                }
            }
            _airUnitNearby = foundPolmav;

            if (!_config.EnableEmsFireComms)
            {
                return;
            }

            // Detección proactiva de incendio cercano si aún no hay unidad de Bomberos en ruta
            if (!hasFireUnitTracked && (now - _lastProactiveFireUtc).TotalSeconds >= 95.0 && (now - _lastFireDispatchUtc).TotalSeconds >= 35.0)
            {
                int nearFires = 0;
                Vector3 firePos = playerPos;
                try
                {
                    Fire[] fires = World.GetAllFires();
                    for (int i = 0; i < fires.Length; i++)
                    {
                        Fire f = fires[i];
                        if (f != null && f.IsValid() && Vector3.Distance(playerPos, f.Position) < 65f)
                        {
                            nearFires++;
                            firePos = f.Position;
                        }
                    }
                }
                catch { }
                if (nearFires >= 2)
                {
                    _lastProactiveFireUtc = now;
                    _queue.Enqueue(_library.BuildFireProactiveRequest(_config, _resolver.Resolve(firePos)));
                }
            }

            // Estado de llegada y coordinación en escena
            List<uint> toRemove = new List<uint>();
            foreach (KeyValuePair<uint, TrackedEmergencyUnit> kv in _tracked)
            {
                TrackedEmergencyUnit u = kv.Value;
                if (u.Vehicle == null || !u.Vehicle.IsValid() || (now - u.CreatedUtc).TotalMinutes > 6.0)
                {
                    toRemove.Add(kv.Key);
                    continue;
                }
                float dist = Vector3.Distance(playerPos, u.Vehicle.Position);
                if (dist > maxDist + 80f)
                {
                    toRemove.Add(kv.Key);
                    continue;
                }

                if (!u.AnnouncedOnScene && dist < 34f && u.Vehicle.Speed < 2.6f)
                {
                    u.AnnouncedOnScene = true;
                    u.ArrivedUtc = now;
                    _queue.Enqueue(u.Kind == AgencyUnitKind.Ems
                        ? _library.BuildEmsOnScene(_config)
                        : _library.BuildFireOnScene(_config));
                }
                else if (u.AnnouncedOnScene && !u.AnnouncedWrapUp && (now - u.ArrivedUtc).TotalSeconds >= 12.0)
                {
                    u.AnnouncedWrapUp = true;
                    if (u.Kind == AgencyUnitKind.Ems)
                    {
                        bool doa = CheckDeceasedPatientNear(u.Vehicle.Position);
                        _queue.Enqueue(_library.BuildEmsPatientUpdate(doa));
                    }
                    else
                    {
                        _queue.Enqueue(_library.BuildFireCleared());
                    }
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                _tracked.Remove(toRemove[i]);
            }
        }

        private static bool CheckDeceasedPatientNear(Vector3 unitPos)
        {
            try
            {
                Ped[] peds = World.GetAllPeds();
                bool anyDead = false;
                bool anyInjuredAlive = false;
                for (int i = 0; i < peds.Length; i++)
                {
                    Ped p = peds[i];
                    if (p == null || !p.IsValid() || p == Game.LocalPlayer.Character) continue;
                    if (Vector3.Distance(unitPos, p.Position) > 26f) continue;
                    if (p.IsDead)
                    {
                        anyDead = true;
                    }
                    else if (p.Health < 160 || p.IsInjured)
                    {
                        anyInjuredAlive = true;
                    }
                }
                return anyDead && !anyInjuredAlive;
            }
            catch
            {
                return false;
            }
        }

        public void Reset()
        {
            _tracked.Clear();
            _airUnitNearby = false;
        }
    }
}
