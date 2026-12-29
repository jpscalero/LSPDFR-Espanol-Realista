using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using EcoCore.API;
using EcoCore.Config;
using EcoCore.Data;
using EcoCore.Events;
using EcoCore.Logging;
using EcoCore.Resources;
using EcoCore.Tests.TestHelpers;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace EcoCore.Tests
{
    public sealed class TestProfile : IEcoProfile
    {
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _zones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _codes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _agencies = new List<string>();
        private readonly List<string> _serious = new List<string>();

        public TestProfile(string id)
        {
            bool spanish = string.Equals(id, "es", StringComparison.OrdinalIgnoreCase);
            Id = spanish ? "es" : "us_sa";
            RegionName = spanish ? "España" : "San Andreas (EE.UU.)";
            Language = spanish ? "es-ES" : "en-US";
            MeasurementSystem = spanish ? "metric" : "imperial";
            SpeedUnit = spanish ? "km/h" : "mph";
            BacUnit = spanish ? "mg/L" : "%";
            BacLimit = spanish ? 0.5d : 0.08d;
            CurrencySymbol = spanish ? "€" : "$";
            if (spanish)
            {
                _agencies.AddRange(new[] { "CNP", "GC", "PL" });
                _zones["Madrid"] = "CNP"; _zones["Toledo"] = "GC"; _zones["Pueblo"] = "PL";
                _texts["rights"] = "Art. 520 LECrim";
                _texts["dismissedByProcedure"] = "Causa anulada por infracción grave del protocolo.";
                _texts["verdictGuilty"] = "Culpable"; _texts["annulled"] = "Anulado (defecto de forma)";
                _serious.AddRange(new[] { "art520", "bodycam", "probableCause" });
            }
            else
            {
                _agencies.AddRange(new[] { "LSPD", "BCSO", "SAHP" });
                _zones["Los Santos"] = "LSPD"; _zones["Sandy Shores"] = "BCSO"; _zones["Vinewood"] = "LSPD";
                _texts["rights"] = "Miranda";
                _texts["dismissedByProcedure"] = "Case dismissed due to a serious SOP violation.";
                _texts["verdictGuilty"] = "Guilty"; _texts["annulled"] = "Annulled (procedural defect)";
                _serious.AddRange(new[] { "miranda", "bodycam", "probableCause" });
            }
            _codes["OffDuty"] = "10-42"; _codes["OnDuty"] = "10-41"; _codes["Available"] = "10-8"; _codes["Busy"] = "10-6";
            _codes["EnRoute"] = "10-97"; _codes["OnScene"] = "10-23"; _codes["Code4"] = "10-4"; _codes["Panic"] = "10-99";
        }

        public static TestProfile UsSa() { return new TestProfile("us_sa"); }
        public static TestProfile Es() { return new TestProfile("es"); }

        public string Id { get; private set; }
        public string RegionName { get; private set; }
        public string Language { get; private set; }
        public string MeasurementSystem { get; private set; }
        public string SpeedUnit { get; private set; }
        public string BacUnit { get; private set; }
        public double BacLimit { get; private set; }
        public string CurrencySymbol { get; private set; }
        public IReadOnlyList<string> Agencies { get { return _agencies; } }
        public IReadOnlyList<string> SeriousViolations { get { return _serious; } }
        public IReadOnlyDictionary<string, string> ZoneAgencies { get { return _zones; } }

        public string ResolveAgency(string zone)
        {
            if (!string.IsNullOrWhiteSpace(zone))
            {
                string value;
                if (_zones.TryGetValue(zone.Trim(), out value)) return value;
                foreach (KeyValuePair<string, string> pair in _zones)
                    if (zone.IndexOf(pair.Key, StringComparison.OrdinalIgnoreCase) >= 0) return pair.Value;
            }
            return _agencies[0];
        }

        public string GetText(string key, string fallback = "")
        {
            string value;
            return _texts.TryGetValue(key, out value) ? value : fallback;
        }

        public string GetDutyCode(string statusKey)
        {
            string value;
            return _codes.TryGetValue(statusKey, out value) ? value : string.Empty;
        }
    }

    public sealed class TestBridge : ILspdfrBridge
    {
        private readonly Dictionary<EcoKey, int> _keyPresses = new Dictionary<EcoKey, int>();
        private readonly TestGame _game = new TestGame();
        private readonly TestWorld _world = new TestWorld();
        private readonly TestPed _ped = new TestPed();
        private readonly TestVehicle _vehicle = new TestVehicle();

        public List<EcoVehicleInfo> NearbyVehicles = new List<EcoVehicleInfo>();
        public List<Type> RegisteredCallouts = new List<Type>();
        public bool RegisterResult = true;
        public bool BackupResult = true;
        public string BackupError;
        public int BackupCalls;
        public EcoBackupUnitType LastBackupUnit;
        public EcoBackupResponseType LastBackupResponse;
        public bool SirenSilent;
        public bool SirenOn;
        public bool LightsOn;
        public bool Armed;
        public float SpeedMps;
        public string ZoneName = "Los Santos";
        public string LastHudText;
        public string LastCue;
        public string StreetName = "Vespucci Boulevard";

        public TestGame GameState { get { return _game; } }
        public TestWorld WorldState { get { return _world; } }
        public TestPed PedState { get { return _ped; } }
        public TestVehicle VehicleState { get { return _vehicle; } }

        public void PressKey(EcoKey key)
        {
            int count;
            _keyPresses.TryGetValue(key, out count);
            _keyPresses[key] = count + 1;
        }

        public bool RegisterCallout(Type calloutType) { RegisteredCallouts.Add(calloutType); return RegisterResult; }

        public bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error)
        {
            BackupCalls++;
            LastBackupResponse = responseType;
            LastBackupUnit = unitType;
            error = BackupError;
            return BackupResult;
        }

        public IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius) { return NearbyVehicles; }
        public bool SetPlayerVehicleSirenSilent(bool silent) { SirenSilent = silent; return true; }
        public bool IsPlayerVehicleSirenOn { get { return SirenOn; } }
        public bool ArePlayerVehicleLightsOn { get { return LightsOn; } }
        public bool IsPlayerArmed { get { return Armed; } }
        public float GetPlayerVehicleSpeedMps() { return SpeedMps; }
        public EcoVector3 Forward = new EcoVector3(0d, 1d, 0d);
        public EcoVector3 GetPlayerForwardVector() { return Forward; }
        public string GetCurrentZoneName() { return ZoneName; }
        public string GetCurrentAgencyZone() { return ZoneName; }
        public bool PlayRadioAudioCue(string cueId) { LastCue = cueId; return true; }
        public bool DrawHudText(string id, string text, float x, float y, float scale) { LastHudText = text; return true; }

        public List<string> AudioCalls = new List<string>();
        public string LastAudioPath;
        public bool SpawnResult = true;
        public string SpawnError;
        public int SpawnCalls;
        public int LastSpawnHandle;
        public bool SpawnerModelAvailable = true;
        public readonly Dictionary<int, EcoVector3> EntityPositions = new Dictionary<int, EcoVector3>();
        public readonly Dictionary<int, double> EntitySpeeds = new Dictionary<int, double>();
        public bool EntityDead;
        public int DismissCalls;
        private readonly TestAudioBridge _audio = new TestAudioBridge();
        public TestAudioBridge AudioState { get { return _audio; } }
        public IEcoAudioBridge Audio { get { return _audio; } }
        public bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error)
        {
            SpawnCalls++; error = SpawnError; handle = 0;
            if (!SpawnResult) return false;
            handle = 700 + SpawnCalls; LastSpawnHandle = handle;
            EntityPositions[handle] = spawnPos; EntitySpeeds[handle] = 0d;
            return true;
        }
        public bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid)
        {
            pos = new EcoVector3(); speedMps = 0d; isValid = EntityPositions.ContainsKey(handle);
            if (!isValid) return false;
            pos = EntityPositions[handle]; EntitySpeeds.TryGetValue(handle, out speedMps); return true;
        }
        public bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps) { return EntityPositions.ContainsKey(handle); }
        public bool DismissEmergencyUnit(int handle) { DismissCalls++; return EntityPositions.Remove(handle); }
        public bool IsModelAvailable(string modelName) { return SpawnerModelAvailable; }
        public bool IsPedDead(int handle) { return EntityDead; }

        public sealed class TestAudioBridge : IEcoAudioBridge
        {
            public readonly List<string> Cues = new List<string>();
            public readonly List<string> Paths = new List<string>();
            public readonly List<string> DspProfiles = new List<string>();
            public readonly List<string> StoppedBuses = new List<string>();
            public readonly List<string> Buses = new List<string>();
            public bool LastPttClick;
            public bool AvoidOverlap;
            public bool PushToTalk;
            public bool Scene3DCalled;
            public string LastBus;
            public string LastDspProfile;
            public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick = false)
            {
                return PlayCue(id, path, bus, ttlMs, durationHintMs, pttClick, null);
            }
            public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick, string dspProfile)
            {
                Cues.Add(id); Paths.Add(path); LastPttClick = pttClick; LastBus = bus.ToString();
                Buses.Add(bus.ToString()); DspProfiles.Add(dspProfile ?? string.Empty); LastDspProfile = dspProfile; return true;
            }
            public bool PlayCue3D(string id, string path, EcoVector3 sourcePos, float maxDistance, int ttlMs, int durationHintMs = 1200)
            {
                Cues.Add(id); Paths.Add(path); Scene3DCalled = true; LastBus = "Scene3D"; return true;
            }
            public void StopBus(EcoAudioBus bus) { StoppedBuses.Add(bus.ToString()); }
            public void SetAvoidOverlap(bool enabled) { AvoidOverlap = enabled; }
            public void SetPushToTalk(bool active) { PushToTalk = active; }
            public bool IsBusActive(EcoAudioBus bus) { return false; }
        }

        public bool IsKeyPressed(EcoKey key)
        {
            int count;
            if (!_keyPresses.TryGetValue(key, out count) || count <= 0) return false;
            _keyPresses[key] = count - 1;
            return true;
        }

        public ILspdfrGame Game { get { return _game; } }
        public ILspdfrWorld World { get { return _world; } }
        public ILspdfrPed Ped { get { return _ped; } }
        public ILspdfrVehicle Vehicle { get { return _vehicle; } }

        public sealed class TestGame : ILspdfrGame
        {
            public readonly List<string> ConsoleLines = new List<string>();
            public readonly List<string> Notifications = new List<string>();
            public bool IsLoading { get { return false; } }
            public bool IsPaused { get { return false; } }
            public string PlayerName { get; set; }
            public int PlayerWantedLevel { get; set; }
            public TestGame() { PlayerName = "Test Officer"; }
            public void PrintToConsole(string message) { ConsoleLines.Add(message); }
            public void ShowNotification(string message) { Notifications.Add(message); }
        }

        public sealed class TestWorld : ILspdfrWorld
        {
            public bool IsPlayerInVehicle { get; set; }
            public EcoVector3 PlayerPosition { get; set; }
            public string Street { get; set; }
            public TestWorld() { IsPlayerInVehicle = true; Street = "Vespucci Boulevard"; }
            public EcoVector3 GetPlayerPosition() { return PlayerPosition; }
            public EcoVector3 GetNextPositionOnStreet(EcoVector3 position) { return position; }
            public string GetStreetName(EcoVector3 position) { return Street; }
        }

        public sealed class TestPed : ILspdfrPed
        {
            public EcoPedInfo GetPlayerPed() { return new EcoPedInfo(1, true, 100, new EcoVector3(), true); }
        }

        public sealed class TestVehicle : ILspdfrVehicle
        {
            public EcoVehicleInfo PlayerVehicle { get; set; }
            public EcoVehicleInfo GetPlayerVehicle() { return PlayerVehicle; }
        }
    }

    public sealed class EcoTestHarness : IDisposable
    {
        private readonly TempDirectory Temp = new TempDirectory();
        public readonly LogManager Logs;
        public readonly EventBus Bus;
        public readonly SqliteDatabase Db;
        public readonly ConfigService Configs;
        public readonly GlobalConfig Global;
        public readonly ResourceManager Manager;

        public EcoTestHarness(IEcoProfile profile = null)
        {
            Logs = new LogManager(Temp.Combine("logs"), "test.log", LogLevel.Debug);
            Bus = new EventBus(delegate(IEcoEvent evt, Exception ex) { Logs.Core.Error("event handler failed", ex); });
            Db = new SqliteDatabase(Temp.Combine("ecocore.db"));
            Db.ExecuteScript(TestPaths.ReadFrameworkSchema());
            Configs = new ConfigService(Logs.Core, true, 0);
            Global = new GlobalConfig(Temp.Combine("ecocore.ini"), new TestLogger());
            Manager = new ResourceManager(Temp.Path, Temp.Combine("Resources"), Bus, Db, Configs, Global, Logs, 5, 2.0, false, delegate { return profile; });
        }

        public string PrepareDirectory(string resourceName, string configJson = null)
        {
            string dir = Temp.CreateSubdirectory("Resources/" + resourceName);
            if (configJson != null) File.WriteAllText(Path.Combine(dir, "config.json"), configJson, new UTF8Encoding(false));
            return dir;
        }

        public string ReadLog(string fileName)
        {
            string path = Path.Combine(Temp.Path, "logs", fileName);
            if (!File.Exists(path)) return string.Empty;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(stream)) return reader.ReadToEnd();
        }

        public void Load(IEcoResource resource, string directory)
        {
            bool loaded = Manager.Load(resource, directory);
            Assert.True(loaded, "Resource failed to load: " + resource.ResourceName);
        }

        public void Dispose()
        {
            Manager.UnloadAll();
            Configs.Dispose();
            Db.Dispose();
            Bus.Dispose();
            Logs.Dispose();
            Temp.Dispose();
        }
    }

    public static class TestHttp
    {
        public sealed class Response
        {
            public int Status;
            public string Body;
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Header(string name) { string value; return Headers.TryGetValue(name, out value) ? value : null; }
        }

        public static int FreePort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        public static Response Send(string url, string method = "GET", string body = null, string token = null, string origin = null, string contentType = null)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.Proxy = null;
            request.Timeout = 5000;
            request.ReadWriteTimeout = 5000;
            if (token != null) request.Headers["X-Eco-Token"] = token;
            if (origin != null) request.Headers["Origin"] = origin;
            if (body != null)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                request.ContentType = contentType ?? "application/json";
                request.ContentLength = bytes.Length;
                using (Stream stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
            }
            try
            {
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < response.Headers.Count; i++)
                    {
                        string key = response.Headers.GetKey(i);
                        headers[key] = response.Headers[key];
                    }
                    using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        return new Response { Status = (int)response.StatusCode, Body = reader.ReadToEnd(), Headers = headers };
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response == null) return new Response { Status = 0, Body = ex.Message };
                using (response)
                {
                    Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < response.Headers.Count; i++)
                    {
                        string key = response.Headers.GetKey(i);
                        headers[key] = response.Headers[key];
                    }
                    using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        return new Response { Status = (int)response.StatusCode, Body = reader.ReadToEnd(), Headers = headers };
                }
            }
        }
    }
}
