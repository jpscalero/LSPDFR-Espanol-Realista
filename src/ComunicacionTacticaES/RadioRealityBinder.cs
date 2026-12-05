using System;
using System.Collections.Generic;
using LSPD_First_Response;
using Rage;

namespace ComunicacionTacticaES
{
    internal enum AnnouncedUnitKind
    {
        Patrol = 0,
        Air = 1,
        Ems = 2,
        Fire = 3
    }

    /// <summary>
    /// Vincula cada anuncio de radio con una unidad real del mundo.
    /// Primero pide la unidad a LSPDFR en la posicion exacta del servicio; si la
    /// API la rechaza, genera una unidad de respaldo propia. Solo si una de las
    /// dos vias devuelve una unidad valida se permite el anuncio.
    /// </summary>
    internal sealed class RadioRealityBinder
    {
        internal delegate Vehicle BackupRequest(Vector3 position, EBackupResponseType responseType, EBackupUnitType unitType);
        internal delegate bool FallbackSpawn(AnnouncedUnitKind kind, Vector3 position, out string detail);

        private readonly BackupRequest _request;
        private readonly FallbackSpawn _fallback;
        private readonly Action<string> _log;
        private readonly object _lock = new object();
        private readonly Dictionary<AnnouncedUnitKind, DateTime> _lastGrantUtc =
            new Dictionary<AnnouncedUnitKind, DateTime>();

        public RadioRealityBinder(BackupRequest request, FallbackSpawn fallback = null, Action<string> log = null)
        {
            _request = request;
            _fallback = fallback;
            _log = log;
        }

        public bool Request(AnnouncedUnitKind kind, Vector3 position, EBackupResponseType responseType)
        {
            EBackupUnitType unit = MapUnitType(kind);
            Vehicle vehicle = null;
            try
            {
                if (_request != null) vehicle = _request(position, responseType, unit);
            }
            catch (Exception ex)
            {
                Log(kind + "/" + responseType + " API: " + ex.Message);
            }

            bool accepted = false;
            try
            {
                // Un handle Rage caducado puede lanzar al consultar IsValid(); eso no
                // debe escapar al evento de LSPDFR ni impedir el respaldo propio.
                accepted = vehicle != null && vehicle.IsValid();
            }
            catch
            {
                accepted = false;
            }

            if (accepted)
            {
                Log(kind + "/" + responseType + " -> LSPDFR " + unit + " a " + DistanceText(position, vehicle) + ".");
                Mark(kind);
                return true;
            }

            string detail = null;
            bool spawned = false;
            try
            {
                if (_fallback != null) spawned = _fallback(kind, position, out detail);
            }
            catch (Exception ex)
            {
                detail = ex.Message;
            }

            if (spawned)
            {
                Log(kind + "/" + responseType + " -> respaldo propio (" + (detail ?? "unidad creada") + ").");
                Mark(kind);
                return true;
            }

            Log(kind + "/" + responseType + " -> sin unidad; se omite el anuncio (" + (detail ?? "API sin respuesta") + ").");
            return false;
        }

        public void NotifyUnitCreated(AnnouncedUnitKind kind)
        {
            Mark(kind);
        }

        public bool WasGrantedWithin(AnnouncedUnitKind kind, double seconds)
        {
            lock (_lock)
            {
                DateTime grantedUtc;
                if (!_lastGrantUtc.TryGetValue(kind, out grantedUtc)) return false;
                return (DateTime.UtcNow - grantedUtc).TotalSeconds <= seconds;
            }
        }

        private void Mark(AnnouncedUnitKind kind)
        {
            lock (_lock)
            {
                _lastGrantUtc[kind] = DateTime.UtcNow;
            }
        }

        private void Log(string message)
        {
            if (_log == null) return;
            try { _log(message); } catch { }
        }

        private static string DistanceText(Vector3 position, Vehicle vehicle)
        {
            try
            {
                return Vector3.Distance(position, vehicle.Position).ToString("0") + " m";
            }
            catch
            {
                return "distancia desconocida";
            }
        }

        /// <summary>
        /// Solo las unidades terrestres se crean en el punto exacto. El aire se pide
        /// sin posicion exacta para que LSPDFR lo saque de un helipuerto y vuele
        /// hasta el servicio: antes aparecia un helicoptero a 0 m, encima del agente.
        /// </summary>
        internal static bool UseExactLocation(EBackupUnitType unitType)
        {
            return unitType != EBackupUnitType.AirUnit;
        }

        private static EBackupUnitType MapUnitType(AnnouncedUnitKind kind)
        {
            switch (kind)
            {
                case AnnouncedUnitKind.Air:
                    return EBackupUnitType.AirUnit;
                case AnnouncedUnitKind.Ems:
                    return EBackupUnitType.Ambulance;
                case AnnouncedUnitKind.Fire:
                    return EBackupUnitType.Firetruck;
                default:
                    return EBackupUnitType.LocalUnit;
            }
        }
    }
}
