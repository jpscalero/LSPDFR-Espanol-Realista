using System;
using System.Collections.Generic;
using System.Globalization;

namespace EcoCore.API
{
    /// <summary>Engine-independent 3D vector used by the LSPDFR bridge.</summary>
    public struct EcoVector3
    {
        public EcoVector3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double DistanceTo(EcoVector3 other)
        {
            double dx = X - other.X, dy = Y - other.Y, dz = Z - other.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        public override string ToString() { return string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", X, Y, Z); }
    }

    public enum EcoBackupResponseType { Code2 = 0, Code3 = 1, Pursuit = 2, SuspectTransporter = 3 }
    public enum EcoBackupUnitType { LocalUnit = 0, StateUnit = 1, SwatTeam = 2, NooseTeam = 3, AirUnit = 4, NooseAirUnit = 5, Ambulance = 6, Firetruck = 7, PrisonerTransport = 8, Tow = 9, Forensics = 10, Roadside = 11 }

    public sealed class EcoPedInfo
    {
        public EcoPedInfo(int handle, bool isAlive, int health, EcoVector3 position, bool isInVehicle)
        { Handle = handle; IsAlive = isAlive; Health = health; Position = position; IsInVehicle = isInVehicle; }
        public int Handle { get; private set; }
        public bool IsAlive { get; private set; }
        public int Health { get; private set; }
        public EcoVector3 Position { get; private set; }
        public bool IsInVehicle { get; private set; }
    }

    public sealed class EcoVehicleInfo
    {
        public EcoVehicleInfo(int handle, string modelName, EcoVector3 position, float speed, bool isPlayerVehicle, string licensePlate = null)
        {
            Handle = handle;
            ModelName = modelName ?? string.Empty;
            Position = position;
            Speed = speed;
            IsPlayerVehicle = isPlayerVehicle;
            LicensePlate = licensePlate ?? string.Empty;
        }
        public int Handle { get; private set; }
        public string ModelName { get; private set; }
        public EcoVector3 Position { get; private set; }
        public float Speed { get; private set; }
        public bool IsPlayerVehicle { get; private set; }
        public string LicensePlate { get; private set; }
    }

    public interface ILspdfrGame
    {
        bool IsLoading { get; }
        bool IsPaused { get; }
        string PlayerName { get; }
        int PlayerWantedLevel { get; set; }
        void PrintToConsole(string message);
        void ShowNotification(string message);
    }

    public interface ILspdfrWorld
    {
        bool IsPlayerInVehicle { get; }
        EcoVector3 GetPlayerPosition();
        EcoVector3 GetNextPositionOnStreet(EcoVector3 position);
        string GetStreetName(EcoVector3 position);
    }

    public interface ILspdfrPed { EcoPedInfo GetPlayerPed(); }
    public interface ILspdfrVehicle { EcoVehicleInfo GetPlayerVehicle(); }

    public interface ILspdfrBridge
    {
        bool RegisterCallout(Type calloutType);
        bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error);

        /// <summary>Snapshot of vehicles within radius of the player, including license plates.</summary>
        IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius);

        bool SetPlayerVehicleSirenSilent(bool silent);
        bool IsPlayerVehicleSirenOn { get; }
        bool ArePlayerVehicleLightsOn { get; }
        bool IsPlayerArmed { get; }
        float GetPlayerVehicleSpeedMps();
        EcoVector3 GetPlayerForwardVector();
        string GetCurrentZoneName();
        string GetCurrentAgencyZone();

        /// <summary>Plays an optional WAV cue from EcoSystem\audio. Returns false silently when the asset is missing.</summary>
        bool PlayRadioAudioCue(string cueId);

        /// <summary>Audio mixer contract (buses, DSP, 3D). Implemented by the plugin host.</summary>
        IEcoAudioBridge Audio { get; }

        /// <summary>Emergency spawner contract. All calls run on the main thread / GameFiber.</summary>
        bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error);
        bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid);
        bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps);
        bool DismissEmergencyUnit(int handle);
        bool IsModelAvailable(string modelName);
        bool IsPedDead(int handle);

        /// <summary>Queues a HUD text overlay rendered by the host on the game fiber (expires after a short time).</summary>
        bool DrawHudText(string id, string text, float x, float y, float scale);

        /// <summary>Returns true once for each press of a configured key. "None" always returns false.</summary>
        bool IsKeyPressed(EcoKey key);

        ILspdfrGame Game { get; }
        ILspdfrWorld World { get; }
        ILspdfrPed Ped { get; }
        ILspdfrVehicle Vehicle { get; }
    }

    public static class LspdfrBridge
    {
        private static readonly object Sync = new object();
        private static ILspdfrBridge _current;

        public static bool IsInstalled { get { lock (Sync) return _current != null; } }
        public static ILspdfrBridge Current { get { lock (Sync) return _current; } }

        public static void Install(ILspdfrBridge bridge)
        {
            if (bridge == null) throw new ArgumentNullException("bridge");
            lock (Sync) _current = bridge;
        }

        public static void Uninstall(ILspdfrBridge bridge = null)
        {
            lock (Sync)
            {
                if (bridge == null || ReferenceEquals(_current, bridge)) _current = null;
            }
        }

        public static bool RegisterCallout(Type calloutType)
        {
            if (calloutType == null) throw new ArgumentNullException("calloutType");
            ILspdfrBridge bridge = Current;
            if (bridge == null) return false;
            return bridge.RegisterCallout(calloutType);
        }

        public static bool RegisterCallout(object calloutInstance)
        {
            if (calloutInstance == null) throw new ArgumentNullException("calloutInstance");
            Type type = calloutInstance as Type;
            if (type == null) type = calloutInstance.GetType();
            return RegisterCallout(type);
        }

        public static bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null)
            {
                error = "LspdfrBridge no está instalado (se ejecuta dentro de EcoCore.Plugin).";
                return false;
            }
            return bridge.RequestBackup(position, responseType, unitType, out error);
        }

        public static bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType)
        {
            string error;
            return RequestBackup(position, responseType, unitType, out error);
        }

        public static IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return new EcoVehicleInfo[0];
            try { return bridge.GetNearbyVehicles(radius) ?? new EcoVehicleInfo[0]; }
            catch { return new EcoVehicleInfo[0]; }
        }

        public static bool SetPlayerVehicleSirenSilent(bool silent)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return false;
            try { return bridge.SetPlayerVehicleSirenSilent(silent); }
            catch { return false; }
        }

        public static bool IsPlayerVehicleSirenOn
        {
            get { ILspdfrBridge bridge = Current; if (bridge == null) return false; try { return bridge.IsPlayerVehicleSirenOn; } catch { return false; } }
        }

        public static bool ArePlayerVehicleLightsOn
        {
            get { ILspdfrBridge bridge = Current; if (bridge == null) return false; try { return bridge.ArePlayerVehicleLightsOn; } catch { return false; } }
        }

        public static bool IsPlayerArmed
        {
            get { ILspdfrBridge bridge = Current; if (bridge == null) return false; try { return bridge.IsPlayerArmed; } catch { return false; } }
        }

        public static float GetPlayerVehicleSpeedMps()
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return 0f;
            try { return bridge.GetPlayerVehicleSpeedMps(); }
            catch { return 0f; }
        }

        public static EcoVector3 GetPlayerForwardVector()
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return new EcoVector3(0d, 1d, 0d);
            try
            {
                EcoVector3 forward = bridge.GetPlayerForwardVector();
                if (forward.X * forward.X + forward.Y * forward.Y < 0.0001d) return new EcoVector3(0d, 1d, 0d);
                return forward;
            }
            catch { return new EcoVector3(0d, 1d, 0d); }
        }

        public static string GetCurrentZoneName()
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return string.Empty;
            try { return bridge.GetCurrentZoneName() ?? string.Empty; }
            catch { return string.Empty; }
        }

        public static string GetCurrentAgencyZone()
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return string.Empty;
            try { return bridge.GetCurrentAgencyZone() ?? string.Empty; }
            catch { return string.Empty; }
        }

        public static bool PlayRadioAudioCue(string cueId)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null || string.IsNullOrWhiteSpace(cueId)) return false;
            try { return bridge.PlayRadioAudioCue(cueId); }
            catch { return false; }
        }

        public static IEcoAudioBridge Audio
        {
            get { ILspdfrBridge bridge = Current; if (bridge == null) return null; try { return bridge.Audio; } catch { return null; } }
        }

        public static bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error)
        {
            handle = 0; error = "LspdfrBridge no instalado";
            ILspdfrBridge bridge = Current;
            if (bridge == null) return false;
            try { return bridge.SpawnEmergencyUnit(service, modelCandidates, spawnPos, targetPos, out handle, out error); }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid)
        {
            pos = new EcoVector3(); speedMps = 0d; isValid = false;
            ILspdfrBridge bridge = Current;
            if (bridge == null || handle == 0) return false;
            try { return bridge.GetEntityState(handle, out pos, out speedMps, out isValid); }
            catch { return false; }
        }

        public static bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null || handle == 0) return false;
            try { return bridge.TaskUnitDriveTo(handle, targetPos, speedMps); }
            catch { return false; }
        }

        public static bool DismissEmergencyUnit(int handle)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null || handle == 0) return false;
            try { return bridge.DismissEmergencyUnit(handle); }
            catch { return false; }
        }

        public static bool IsModelAvailable(string modelName)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null || string.IsNullOrWhiteSpace(modelName)) return false;
            try { return bridge.IsModelAvailable(modelName); }
            catch { return false; }
        }

        public static bool IsPedDead(int handle)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return false;
            try { return bridge.IsPedDead(handle); }
            catch { return false; }
        }

        public static bool DrawHudText(string id, string text, float x = 0.02f, float y = 0.06f, float scale = 0.4f)
        {
            ILspdfrBridge bridge = Current;
            if (bridge == null) return false;
            try { return bridge.DrawHudText(id, text, x, y, scale); }
            catch { return false; }
        }

        public static bool IsKeyPressed(EcoKey key)
        {
            if (key == EcoKey.None) return false;
            ILspdfrBridge bridge = Current;
            if (bridge == null) return false;
            try { return bridge.IsKeyPressed(key); }
            catch { return false; }
        }

        public static ILspdfrGame Game { get { ILspdfrBridge b = Current; return b != null ? b.Game : null; } }
        public static ILspdfrWorld World { get { ILspdfrBridge b = Current; return b != null ? b.World : null; } }
        public static ILspdfrPed Ped { get { ILspdfrBridge b = Current; return b != null ? b.Ped : null; } }
        public static ILspdfrVehicle Vehicle { get { ILspdfrBridge b = Current; return b != null ? b.Vehicle : null; } }
    }
}
