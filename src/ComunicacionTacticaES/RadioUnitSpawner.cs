using System;
using System.Collections.Generic;
using Rage;

namespace ComunicacionTacticaES
{
    /// <summary>
    /// Ultimo recurso del binder: si LSPDFR no concede la unidad, se crea una
    /// unidad real en una calle cercana, con sirena y conductor, para que el
    /// anuncio de radio nunca hable de algo que no existe.
    /// </summary>
    internal static class RadioUnitSpawner
    {
        private sealed class SpawnedUnit
        {
            public Vehicle Vehicle;
            public Ped Driver;
            public DateTime CreatedUtc;
            public DateTime LastRetaskUtc;
        }

        private static readonly List<SpawnedUnit> _units = new List<SpawnedUnit>();
        private static readonly object _lock = new object();
        private const int MaxLiveUnits = 6;
        private const double MaxAgeSeconds = 180.0;
        private const float MinClearance = 35f;
        private const float MinSpawnDistance = 45f;
        private const float MaxSpawnDistance = 240f;

        internal static bool TrySpawn(AnnouncedUnitKind kind, Vector3 near, out string detail)
        {
            return TrySpawn(kind, near, near, out detail);
        }

        /// <summary>
        /// <paramref name="avoid"/> es la posicion del agente que pide la unidad:
        /// ninguna unidad se crea a menos de <see cref="MinClearance"/> metros de el.
        /// </summary>
        internal static bool TrySpawn(AnnouncedUnitKind kind, Vector3 near, Vector3 avoid, out string detail)
        {
            detail = string.Empty;

            // El aire no se improvisa: si no hay helicoptero real, no se anuncia.
            if (kind == AnnouncedUnitKind.Air)
            {
                detail = "aire sin respaldo";
                return false;
            }

            string vehicleModel;
            string pedModel;
            switch (kind)
            {
                case AnnouncedUnitKind.Ems:
                    vehicleModel = "ambulance";
                    pedModel = "s_m_m_paramedic_01";
                    break;
                case AnnouncedUnitKind.Fire:
                    vehicleModel = "firetruk";
                    pedModel = "s_m_y_fireman_01";
                    break;
                default:
                    vehicleModel = "police";
                    pedModel = "s_m_y_cop_01";
                    break;
            }

            Vehicle vehicle = null;
            Ped driver = null;
            try
            {
                Vector3 spawn;
                if (!TryFindStreetSpawn(near, avoid, out spawn))
                {
                    detail = "sin calle a mas de " + MinClearance.ToString("0") + " m del agente";
                    return false;
                }

                vehicle = new Vehicle(new Model(vehicleModel), spawn);
                if (vehicle == null || !vehicle.IsValid())
                {
                    DeleteIfValid(vehicle);
                    detail = "vehiculo no creado";
                    return false;
                }

                driver = new Ped(new Model(pedModel), spawn, 0f);
                if (driver == null || !driver.IsValid())
                {
                    DeleteIfValid(vehicle);
                    detail = "conductor no creado";
                    return false;
                }

                try { vehicle.IsPersistent = true; } catch { }
                try { driver.IsPersistent = true; } catch { }
                driver.WarpIntoVehicle(vehicle, -1);
                vehicle.IsSirenOn = true;
                try { driver.Tasks.DriveToPosition(near, 20f, VehicleDrivingFlags.Emergency); } catch { }

                lock (_lock)
                {
                    CleanupLocked();
                    _units.Add(new SpawnedUnit
                    {
                        Vehicle = vehicle,
                        Driver = driver,
                        CreatedUtc = DateTime.UtcNow,
                        LastRetaskUtc = DateTime.UtcNow
                    });
                }

                detail = vehicleModel + " a " + Vector3.Distance(near, spawn).ToString("0") + " m";
                return true;
            }
            catch (Exception ex)
            {
                // Si falla a mitad de la creacion, no dejar coche y conductor huerfanos
                // en la calle: antes quedaban fuera de _units y sin forma de limpiarlos.
                DeleteIfValid(driver);
                DeleteIfValid(vehicle);
                detail = ex.Message;
                return false;
            }
        }

        private static void DeleteIfValid(Vehicle vehicle)
        {
            try { if (vehicle != null && vehicle.IsValid()) vehicle.Delete(); } catch { }
        }

        private static void DeleteIfValid(Ped ped)
        {
            try { if (ped != null && ped.IsValid()) ped.Delete(); } catch { }
        }

        private static bool TryFindStreetSpawn(Vector3 near, Vector3 avoid, out Vector3 spawn)
        {
            spawn = near;
            try
            {
                Vector3 nearest = World.GetNextPositionOnStreet(near);
                if (IsUsableSpawn(near, avoid, nearest))
                {
                    spawn = nearest;
                    return true;
                }
            }
            catch { }

            float[] offsets = new float[] { 75f, -75f, 120f, -120f };
            for (int i = 0; i < offsets.Length; i++)
            {
                float offset = offsets[i];
                if (TryOffset(near, avoid, offset, 0f, out spawn)) return true;
                if (TryOffset(near, avoid, 0f, offset, out spawn)) return true;
            }
            return false;
        }

        private static bool TryOffset(Vector3 near, Vector3 avoid, float offsetX, float offsetY, out Vector3 spawn)
        {
            spawn = near;
            try
            {
                Vector3 candidate = World.GetNextPositionOnStreet(
                    new Vector3(near.X + offsetX, near.Y + offsetY, near.Z));
                if (IsUsableSpawn(near, avoid, candidate))
                {
                    spawn = candidate;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsUsableSpawn(Vector3 near, Vector3 avoid, Vector3 candidate)
        {
            float distance = Vector3.Distance(near, candidate);
            if (distance < MinSpawnDistance || distance > MaxSpawnDistance) return false;
            // Nunca encima del agente, aunque la calle mas cercana quede ahi.
            return Vector3.Distance(avoid, candidate) >= MinClearance;
        }

        /// <summary>
        /// Una unidad de respaldo debe seguir el servicio. Si la persecucion se aleja
        /// del punto donde aparecio, se le vuelve a marcar el destino cada pocos
        /// segundos en lugar de dejarla aparcada donde se creo.
        /// </summary>
        internal static void Tick(Vector3 playerPos, bool pursuitActive)
        {
            DateTime now = DateTime.UtcNow;
            lock (_lock)
            {
                // Las unidades caducan aunque no se pidan mas: antes la limpieza solo
                // ocurria al crear otra y quedaban patrullas viejas por la ciudad.
                CleanupLocked();
                if (!pursuitActive) return;
                bool validPos = !(playerPos.X == 0f && playerPos.Y == 0f && playerPos.Z == 0f);
                if (!validPos) return;
                for (int i = 0; i < _units.Count; i++)
                {
                    SpawnedUnit unit = _units[i];
                    try
                    {
                        if (unit.Vehicle == null || !unit.Vehicle.IsValid()) continue;
                        if (unit.Driver == null || !unit.Driver.IsValid() || unit.Driver.IsDead) continue;
                        float distance = Vector3.Distance(playerPos, unit.Vehicle.Position);
                        if (!ShouldRetask(unit.CreatedUtc, unit.LastRetaskUtc, distance, now)) continue;
                        unit.LastRetaskUtc = now;
                        unit.Driver.Tasks.DriveToPosition(playerPos, 20f, VehicleDrivingFlags.Emergency);
                    }
                    catch { }
                }
            }
        }

        internal static bool ShouldRetask(DateTime createdUtc, DateTime lastRetaskUtc, float distance, DateTime now)
        {
            if (distance < 60f) return false;
            if ((now - createdUtc).TotalSeconds > MaxAgeSeconds) return false;
            return (now - lastRetaskUtc).TotalSeconds >= 6.0;
        }

        /// <summary>
        /// Con el tope en 6, una septima unidad debe retirar la mas antigua antes de
        /// anadirse. Antes se comprobaba con '>' y el tope real era 7.
        /// </summary>
        internal static bool ShouldTrimForCapacity(int count, int index)
        {
            return count >= MaxLiveUnits && index == 0;
        }

        private static void CleanupLocked()
        {
            DateTime now = DateTime.UtcNow;
            for (int i = _units.Count - 1; i >= 0; i--)
            {
                bool expired = (now - _units[i].CreatedUtc).TotalSeconds > MaxAgeSeconds;
                bool tooMany = ShouldTrimForCapacity(_units.Count, i);
                if (!expired && !tooMany) continue;
                try
                {
                    if (_units[i].Vehicle != null && _units[i].Vehicle.IsValid())
                    {
                        _units[i].Vehicle.Delete();
                    }
                }
                catch { }
                try
                {
                    // El conductor tambien se retira: antes quedaban peds sueltos en la calle.
                    if (_units[i].Driver != null && _units[i].Driver.IsValid())
                    {
                        _units[i].Driver.Delete();
                    }
                }
                catch { }
                _units.RemoveAt(i);
            }
        }
    }
}
