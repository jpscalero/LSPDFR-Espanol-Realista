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
        public Model() { }
        public Model(string name) { Name = name; }
    }

    public enum VehicleDrivingFlags
    {
        None = 0,
        Emergency = 1
    }

    public class TaskInvoker
    {
        public void WarpIntoVehicle(Vehicle vehicle, int seatIndex) { }
        public void DriveToPosition(Vector3 position, float speed, VehicleDrivingFlags flags) { }
    }

    public class Entity
    {
        public PoolHandle Handle { get; set; }
        public Vector3 Position { get; set; }
        public float Heading { get; set; }
        public float Speed { get; set; }
        public bool IsDead { get; set; }
        public bool IsPersistent { get; set; }
        public Model Model { get; set; }
        public virtual bool IsValid() { return true; }
        public virtual void Delete() { }
    }

    public class Vehicle : Entity
    {
        public Vehicle() { }
        public Vehicle(Model model, Vector3 position) { Model = model; Position = position; }
        public System.Drawing.Color PrimaryColor { get; set; }
        public Ped Driver { get; set; }
        public bool IsSirenOn { get; set; }
        public bool IsStolen { get; set; }
    }

    public class WeaponDescriptor
    {
        public uint Hash { get; set; }
    }

    public class PedInventory
    {
        public WeaponDescriptor EquippedWeapon { get; set; }
    }

    public class Ped : Entity
    {
        public Ped() { }
        public Ped(Model model, Vector3 position) { Model = model; Position = position; }
        public Ped(Model model, Vector3 position, float heading) { Model = model; Position = position; Heading = heading; }
        public int Health { get; set; }
        public bool IsInjured { get; set; }
        public bool IsOnFoot { get; set; }
        public bool IsShooting { get; set; }
        public Vehicle CurrentVehicle { get; set; }
        public PedInventory Inventory { get; set; }
        private readonly TaskInvoker _tasks = new TaskInvoker();
        public TaskInvoker Tasks { get { return _tasks; } }
        public void WarpIntoVehicle(Vehicle vehicle, int seatIndex) { CurrentVehicle = vehicle; }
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
        public static Func<Vector3, Vector3> StreetResolver { get; set; }
        public static Vector3 GetNextPositionOnStreet(Vector3 pos)
        {
            Func<Vector3, Vector3> resolver = StreetResolver;
            if (resolver != null) return resolver(pos);
            return new Vector3(pos.X + 80f, pos.Y, pos.Z);
        }
        public static Vehicle CreateVehicle(Model model, Vector3 pos) { return new Vehicle { Model = model, Position = pos }; }
        public static Ped CreatePed(Model model, Vector3 pos) { return new Ped { Model = model, Position = pos }; }
    }

    public static class Game
    {
        public static class LocalPlayer
        {
            public static Ped Character { get; set; }
        }
        public static readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>> SubtitleLog =
            new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>>();
        public static bool IsLoading { get; set; }
        public static void LogTrivial(string msg) { }
        public static void DisplaySubtitle(string text, int duration)
        {
            lock (SubtitleLog) { SubtitleLog.Add(new System.Collections.Generic.KeyValuePair<string, int>(text, duration)); }
        }
        public static void AddConsoleCommands() { }
    }

    namespace Attributes
    {
        [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
        public sealed class ConsoleCommandAttribute : Attribute
        {
            public string Name { get; set; }
            public string Description { get; set; }
            public ConsoleCommandAttribute() { }
            public ConsoleCommandAttribute(string description) { Description = description; }
        }

        [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false)]
        public sealed class ConsoleCommandParameterAttribute : Attribute
        {
            public string Name { get; set; }
            public string Description { get; set; }
            public bool NoAutoCompletion { get; set; }
            public Type AutoCompleterType { get; set; }
            public ConsoleCommandParameterAttribute() { }
        }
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
            public void SET_AUDIO_FLAG(string flag, bool toggle) { }
        }
        public static class NativeFunction
        {
            public static readonly DynamicNatives Natives = new DynamicNatives();
        }
    }
}

namespace LSPD_First_Response
{
    public enum EBackupResponseType { Code2 = 0, Code3 = 1, Pursuit = 2, SuspectTransporter = 3 }
    public enum EBackupUnitType
    {
        LocalUnit = 0,
        StateUnit = 1,
        SwatTeam = 2,
        NooseTeam = 3,
        AirUnit = 4,
        NooseAirUnit = 5,
        Ambulance = 6,
        Firetruck = 7,
        PrisonerTransport = 8
    }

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
        public enum EntityLookedUpOrigin { PoliceRadio = 0, PoliceComputer = 1, Computer = 1 }

        public abstract class Plugin
        {
            public virtual void Initialize() { }
            public virtual void InitializeAgain() { }
            public virtual void Finally() { }
        }

        public static class Functions
        {
            public static Engine.Scripting.WorldZone StubZone = null;
            public static bool StubAudioBusy = false;
            public static event Action<bool> OnOnDutyStateChanged { add { } remove { } }
            public static bool GetIsAudioEngineBusy() { return StubAudioBusy; }
            public static Rage.Vehicle RequestBackup(Rage.Vector3 position, EBackupResponseType responseType, EBackupUnitType unitType) { return null; }
            public static Rage.Vehicle RequestBackup(Rage.Vector3 position, EBackupResponseType responseType, EBackupUnitType unitType, string agencyScriptName, bool exactLocation, bool noResponseTask) { return null; }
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
    public class WaveFormat
    {
        public int SampleRate { get; private set; }
        public int Channels { get; private set; }

        public WaveFormat(int sampleRate, int channels)
        {
            SampleRate = sampleRate;
            Channels = channels;
        }

        public static WaveFormat CreateIeeeFloatWaveFormat(int sampleRate, int channels)
        {
            return new WaveFormat(sampleRate, channels);
        }
    }

    public interface IWaveProvider
    {
        WaveFormat WaveFormat { get; }
        int Read(byte[] buffer, int offset, int count);
    }

    public interface ISampleProvider
    {
        WaveFormat WaveFormat { get; }
        int Read(float[] buffer, int offset, int count);
    }

    public class StoppedEventArgs : EventArgs { }

    public class AudioFileReader : ISampleProvider, IDisposable
    {
        private readonly WaveFormat _fmt = WaveFormat.CreateIeeeFloatWaveFormat(24000, 1);
        private int _remaining = 2400;

        public float Volume { get; set; }
        public TimeSpan TotalTime { get { return TimeSpan.FromMilliseconds(100); } }
        public WaveFormat WaveFormat { get { return _fmt; } }

        public AudioFileReader(string fileName)
        {
            Volume = 1.0f;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, _remaining);
            for (int i = 0; i < n; i++) buffer[offset + i] = 0.0f;
            _remaining -= n;
            return n;
        }

        public void Dispose() { }
    }

    public class WaveFileReader : IWaveProvider, IDisposable
    {
        private readonly WaveFormat _fmt = WaveFormat.CreateIeeeFloatWaveFormat(24000, 1);
        private readonly TimeSpan _totalTime = TimeSpan.FromMilliseconds(1200);
        public static int OpenCount;

        public TimeSpan TotalTime { get { return _totalTime; } }
        public WaveFormat WaveFormat { get { return _fmt; } }

        public WaveFileReader(string fileName)
        {
            System.Threading.Interlocked.Increment(ref OpenCount);
        }
        public int Read(byte[] buffer, int offset, int count) { return 0; }
        public void Dispose()
        {
            System.Threading.Interlocked.Decrement(ref OpenCount);
        }
    }

    public static class WaveExtensionMethods
    {
        private sealed class WaveToSampleAdapter : ISampleProvider
        {
            private readonly WaveFormat _fmt = WaveFormat.CreateIeeeFloatWaveFormat(24000, 1);
            private int _remaining = 2400;
            public WaveFormat WaveFormat { get { return _fmt; } }
            public int Read(float[] buffer, int offset, int count)
            {
                int n = Math.Min(count, _remaining);
                for (int i = 0; i < n; i++) buffer[offset + i] = 0.01f;
                _remaining -= n;
                return n;
            }
        }

        public static ISampleProvider ToSampleProvider(this IWaveProvider waveProvider)
        {
            return new WaveToSampleAdapter();
        }
    }

    public class WaveOutEvent : IDisposable
    {
        public int DesiredLatency { get; set; }
        public event EventHandler<StoppedEventArgs> PlaybackStopped { add { } remove { } }
        public void Init(AudioFileReader reader) { }
        public void Init(ISampleProvider provider) { }
        public void Play() { }
        public void Stop() { }
        public void Dispose() { }
    }

    namespace SampleProviders
    {
        public class MixingSampleProvider : ISampleProvider
        {
            private readonly object _lock = new object();
            private readonly System.Collections.Generic.List<ISampleProvider> _inputs =
                new System.Collections.Generic.List<ISampleProvider>();
            private readonly WaveFormat _fmt;
            private float[] _tmp = new float[0];

            public bool ReadFully { get; set; }
            public WaveFormat WaveFormat { get { return _fmt; } }

            public MixingSampleProvider(WaveFormat waveFormat)
            {
                _fmt = waveFormat;
            }

            public void AddMixerInput(ISampleProvider input)
            {
                if (input == null) return;
                lock (_lock) { _inputs.Add(input); }
            }

            public void RemoveMixerInput(ISampleProvider input)
            {
                if (input == null) return;
                lock (_lock) { _inputs.Remove(input); }
            }

            public int Read(float[] buffer, int offset, int count)
            {
                if (count <= 0) return 0;
                for (int i = 0; i < count; i++) buffer[offset + i] = 0.0f;
                // Reflejar NAudio.Core 2.2.1: mantiene lock durante Read y retira la fuente al leer < count.
                lock (_lock)
                {
                    if (_inputs.Count == 0) return ReadFully ? count : 0;
                    if (_tmp.Length < count) _tmp = new float[count];
                    int maxRead = 0;
                    for (int s = _inputs.Count - 1; s >= 0; s--)
                    {
                        ISampleProvider src = _inputs[s];
                        int read = src.Read(_tmp, 0, count);
                        if (read > maxRead) maxRead = read;
                        for (int i = 0; i < read; i++) buffer[offset + i] += _tmp[i];
                        if (read < count)
                        {
                            _inputs.RemoveAt(s);
                        }
                    }
                    return ReadFully ? count : maxRead;
                }
            }
        }

        public class VolumeSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _src;
            public float Volume { get; set; }
            public WaveFormat WaveFormat { get { return _src.WaveFormat; } }

            public VolumeSampleProvider(ISampleProvider src)
            {
                _src = src;
                Volume = 1.0f;
            }

            public int Read(float[] buffer, int offset, int count)
            {
                int r = _src.Read(buffer, offset, count);
                float v = Volume;
                if (Math.Abs(v - 1.0f) > 0.0001f)
                {
                    for (int i = 0; i < r; i++) buffer[offset + i] *= v;
                }
                return r;
            }
        }

        public class StereoToMonoSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _src;
            private readonly WaveFormat _fmt;
            private float[] _tmp = new float[0];
            public WaveFormat WaveFormat { get { return _fmt; } }

            public StereoToMonoSampleProvider(ISampleProvider src)
            {
                _src = src;
                _fmt = WaveFormat.CreateIeeeFloatWaveFormat(src.WaveFormat.SampleRate, 1);
            }

            public int Read(float[] buffer, int offset, int count)
            {
                int need = count * 2;
                if (_tmp.Length < need) _tmp = new float[need];
                int r = _src.Read(_tmp, 0, need);
                int mono = r / 2;
                for (int i = 0; i < mono; i++) buffer[offset + i] = 0.5f * (_tmp[2 * i] + _tmp[2 * i + 1]);
                return mono;
            }
        }

        public class WdlResamplingSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider _src;
            private readonly WaveFormat _fmt;
            public WaveFormat WaveFormat { get { return _fmt; } }

            public WdlResamplingSampleProvider(ISampleProvider src, int newRate)
            {
                _src = src;
                _fmt = WaveFormat.CreateIeeeFloatWaveFormat(newRate, src.WaveFormat.Channels);
            }

            public int Read(float[] buffer, int offset, int count)
            {
                return _src.Read(buffer, offset, count);
            }
        }
    }
}
