using System;

namespace Rage
{
    public struct Vector3
    {
        public float X;
        public float Y;
        public float Z;

        public static readonly Vector3 Zero = new Vector3(0f, 0f, 0f);

        public Vector3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static float Distance(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    public struct PoolHandle
    {
        public uint Value;
        public PoolHandle(uint v) { Value = v; }
    }

    public class Model
    {
        public uint Hash { get; set; }
        public string Name { get; set; }
    }

    public class Entity
    {
        public PoolHandle Handle { get; set; }
        public Vector3 Position { get; set; }
        public float Heading { get; set; }
        public float Speed { get; set; }
        public bool IsDead { get; set; }
        public virtual bool IsValid() { return true; }
    }

    public class Vehicle : Entity
    {
        public Model Model { get; set; }
        public System.Drawing.Color PrimaryColor { get; set; }
        public Ped Driver { get; set; }
        public bool IsSirenOn { get; set; }
        public bool IsStolen { get; set; }
    }

    public class Ped : Entity
    {
        public int Health { get; set; }
        public bool IsInjured { get; set; }
        public bool IsOnFoot { get; set; }
        public bool IsShooting { get; set; }
        public Vehicle CurrentVehicle { get; set; }
        public bool IsInAnyVehicle(bool atGetIn) { return CurrentVehicle != null; }
    }

    public class Fire : Entity
    {
    }

    public static class World
    {
        public static TimeSpan TimeOfDay { get; set; }
        public static string StubStreetName = string.Empty;
        public static string GetStreetName(Vector3 pos) { return StubStreetName; }
        public static Vehicle[] GetAllVehicles() { return new Vehicle[0]; }
        public static Ped[] GetAllPeds() { return new Ped[0]; }
        public static Fire[] GetAllFires() { return new Fire[0]; }
    }

    public static class Game
    {
        public static class LocalPlayer
        {
            public static Ped Character { get; set; }
        }
        public static bool IsLoading { get; set; }
        public static void LogTrivial(string msg) { }
        public static void DisplaySubtitle(string text, int duration) { }
    }

    public class GameFiber
    {
        public bool IsAlive { get { return false; } }
        public static GameFiber StartNew(System.Threading.ThreadStart action, string name) { return new GameFiber(); }
        public static void Sleep(int ms) { }
        public void Abort() { }
    }

    public class InitializationFile
    {
        private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, string>> _data =
            new System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public InitializationFile(string path)
        {
            if (!System.IO.File.Exists(path)) return;
            string section = string.Empty;
            string[] lines = System.IO.File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string s = lines[i].Trim();
                if (s.Length == 0 || s.StartsWith(";") || s.StartsWith("#") || s.StartsWith("//")) continue;
                if (s.StartsWith("[") && s.EndsWith("]"))
                {
                    section = s.Substring(1, s.Length - 2).Trim();
                    if (!_data.ContainsKey(section))
                    {
                        _data[section] = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }
                    continue;
                }
                int eq = s.IndexOf('=');
                if (eq > 0 && section.Length > 0)
                {
                    string k = s.Substring(0, eq).Trim();
                    string v = s.Substring(eq + 1).Trim();
                    _data[section][k] = v;
                }
            }
        }

        private string GetRaw(string section, string key)
        {
            System.Collections.Generic.Dictionary<string, string> sec;
            string val;
            if (_data.TryGetValue(section, out sec) && sec.TryGetValue(key, out val))
            {
                return val;
            }
            return null;
        }

        public string ReadString(string section, string key, string def)
        {
            string raw = GetRaw(section, key);
            return raw != null ? raw : def;
        }

        public bool ReadBoolean(string section, string key, bool def)
        {
            bool res;
            string raw = GetRaw(section, key);
            return (raw != null && bool.TryParse(raw, out res)) ? res : def;
        }

        public float ReadSingle(string section, string key, float def)
        {
            float res;
            string raw = GetRaw(section, key);
            return (raw != null && float.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out res)) ? res : def;
        }

        public int ReadInt32(string section, string key, int def)
        {
            int res;
            string raw = GetRaw(section, key);
            return (raw != null && int.TryParse(raw, out res)) ? res : def;
        }
    }

    namespace Native
    {
        public class DynamicNatives
        {
            public T GET_RAIN_LEVEL<T>() { return default(T); }
        }
        public static class NativeFunction
        {
            public static readonly DynamicNatives Natives = new DynamicNatives();
        }
    }
}

namespace LSPD_First_Response
{
    public enum EBackupResponseType { Code2 = 0, Code3 = 1 }
    public enum EBackupUnitType { Ambulance = 0, Firetruck = 1 }

    namespace Engine.Scripting
    {
        public class WorldZone
        {
            public string RealAreaName { get; set; }
            public string AudioName { get; set; }
        }

        namespace Entities
        {
            public enum ELicenseState { Valid = 0, Suspended = 1, Expired = 2, Unlicensed = 3 }

            public class Persona
            {
                public bool Wanted { get; set; }
                public ELicenseState ELicenseState { get; set; }
            }
        }
    }

    namespace Mod.API
    {
        public class LHandle { }
        public enum EntityLookedUpOrigin { Computer = 0 }

        public abstract class Plugin
        {
            public virtual void Initialize() { }
            public virtual void Finally() { }
        }

        public static class Functions
        {
            public static Engine.Scripting.WorldZone StubZone = null;
            public static event Action<bool> OnOnDutyStateChanged { add { } remove { } }
            public static bool GetIsAudioEngineBusy() { return false; }
            public static Engine.Scripting.WorldZone GetZoneAtPosition(Rage.Vector3 pos) { return StubZone; }
            public static bool IsCalloutRunning() { return false; }
            public static bool IsPlayerPerformingPullover() { return false; }
            public static LHandle GetActivePursuit() { return null; }
            public static Rage.Ped[] GetPursuitPeds(LHandle h) { return new Rage.Ped[0]; }
            public static bool IsPedArrested(Rage.Ped p) { return false; }
            public static bool IsPedVisualLost(Rage.Ped p) { return false; }
            public static bool IsPedACop(Rage.Ped p) { return false; }
        }

        public static class Events
        {
            public delegate void CalloutEventHandler(LHandle handle);
            public delegate void PulloverEventHandler(LHandle handle);
            public delegate void PulloverEndedEventHandler(LHandle handle, bool normalEnding);
            public delegate void PursuitStartedEventHandler(LHandle handle);
            public delegate void PursuitVisualChangedEventHandler(LHandle pursuit, Rage.Ped ped, bool hasVisual, bool playerHasVisual);
            public delegate void PursuitEndedEventHandler(LHandle handle);
            public delegate void PedArrestedEventHandler(Rage.Ped suspect, Rage.Ped arrestingOfficer);
            public delegate void VehicleLookedUpEventHandler(Rage.Vehicle vehicle, string plateOrModel, EntityLookedUpOrigin origin);
            public delegate void PedLookedUpEventHandler(Rage.Ped ped, LSPD_First_Response.Engine.Scripting.Entities.Persona persona, string rawName, EntityLookedUpOrigin origin);
            public delegate void BackupUnitCreatedHandler(Rage.Vehicle veh, Rage.Vector3 spawnPos, EBackupResponseType respType, EBackupUnitType unitType, string agencyScriptName);

            public static event CalloutEventHandler OnCalloutAccepted { add { } remove { } }
            public static event CalloutEventHandler OnCalloutFinished { add { } remove { } }
            public static event PulloverEventHandler OnPulloverStarted { add { } remove { } }
            public static event PulloverEventHandler OnPulloverOfficerApproachDriver { add { } remove { } }
            public static event PulloverEndedEventHandler OnPulloverEnded { add { } remove { } }
            public static event PursuitStartedEventHandler OnPursuitStarted { add { } remove { } }
            public static event PursuitVisualChangedEventHandler OnPursuitPedHasVisualChanged { add { } remove { } }
            public static event PursuitEndedEventHandler OnPursuitEnded { add { } remove { } }
            public static event PedArrestedEventHandler OnPedArrested { add { } remove { } }
            public static event VehicleLookedUpEventHandler OnVehicleLookedUp { add { } remove { } }
            public static event PedLookedUpEventHandler OnPedLookedUp { add { } remove { } }
            public static event BackupUnitCreatedHandler OnBackupUnitCreated { add { } remove { } }
        }
    }
}

namespace NAudio.Wave
{
    public class StoppedEventArgs : EventArgs { }

    public class AudioFileReader : IDisposable
    {
        public float Volume { get; set; }
        public TimeSpan TotalTime { get { return TimeSpan.FromMilliseconds(100); } }
        public AudioFileReader(string fileName) { }
        public void Dispose() { }
    }

    public class WaveOutEvent : IDisposable
    {
        public int DesiredLatency { get; set; }
        public event EventHandler<StoppedEventArgs> PlaybackStopped { add { } remove { } }
        public void Init(AudioFileReader reader) { }
        public void Play() { }
        public void Stop() { }
        public void Dispose() { }
    }
}
