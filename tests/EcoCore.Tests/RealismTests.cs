using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Config;
using EcoCore.Resources.EcoRadio;
using EcoCore.Resources.EcoRecords;
using EcoCore.Resources.EcoTraffic;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class ProfileServiceTests
    {
        [Fact]
        public void ProfileService_LoadsEmbeddedUsSaAndEs_WithFallbacks()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                TestLogger log = new TestLogger();
                using (ProfileService us = new ProfileService(temp.Path, "us_sa", log))
                {
                    Assert.Equal("us_sa", us.Current.Id);
                    Assert.Equal("mph", us.Current.SpeedUnit);
                    Assert.Equal(0.08d, us.Current.BacLimit, 4);
                    Assert.Equal("LSPD", us.Current.ResolveAgency("Los Santos"));
                    Assert.Equal("BCSO", us.Current.ResolveAgency("Sandy Shores"));
                    Assert.Equal("10-8", us.Current.GetDutyCode("Available"));
                    Assert.Equal("Miranda", us.Current.GetText("rights"));
                    Assert.True(File.Exists(us.FilePath));
                }
                using (ProfileService es = new ProfileService(temp.Path, "es", log))
                {
                    Assert.Equal("es", es.Current.Id);
                    Assert.Equal("km/h", es.Current.SpeedUnit);
                    Assert.Equal("mg/L", es.Current.BacUnit);
                    Assert.Equal(0.5d, es.Current.BacLimit, 4);
                    Assert.Equal("GC", es.Current.ResolveAgency("Toledo"));
                    Assert.Contains("520", es.Current.GetText("rights"));
                }
            }
        }

        [Fact]
        public void ProfileService_HotReloadsFile_AndRaisesChanged()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                using (ProfileService service = new ProfileService(temp.Path, "us_sa", new TestLogger()))
                {
                    string json = File.ReadAllText(service.FilePath);
                    string changed = json.Replace("\"bacLimit\": 0.08", "\"bacLimit\": 0.10").Replace("San Andreas (EE.UU.)", "San Andreas Test");
                    File.WriteAllText(service.FilePath, changed);
                    File.SetLastWriteTimeUtc(service.FilePath, DateTime.UtcNow.AddSeconds(10));
                    IEcoProfile notified = null;
                    service.Changed += delegate(IEcoProfile p) { notified = p; };
                    Assert.True(service.Poll());
                    Assert.NotNull(notified);
                    Assert.Equal(0.10d, service.Current.BacLimit, 4);
                    Assert.Equal("San Andreas Test", service.Current.RegionName);
                }
            }
        }
    }

    public class EcoRecordsTests
    {
        [Fact]
        public void Records_DeterministicPlate_QueryVerdictRecidivism_AndPersistence()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"TEST\",\"suspensionPoints\":12,\"stolenChancePercent\":0,\"defaultAgency\":\"LSPD\"}");
                    List<PlateQueriedEvent> plates = new List<PlateQueriedEvent>();
                    List<IdentityQueriedEvent> identities = new List<IdentityQueriedEvent>();
                    h.Bus.Subscribe<PlateQueriedEvent>(delegate(PlateQueriedEvent e) { plates.Add(e); });
                    h.Bus.Subscribe<IdentityQueriedEvent>(delegate(IdentityQueriedEvent e) { identities.Add(e); });
                    h.Load(new EcoRecordsResource(), dir);

                    h.Bus.Publish(new ConsoleCommandEvent("plate", "abc-123"));
                    h.Bus.Publish(new ConsoleCommandEvent("plate", "ABC123"));
                    Assert.Equal(2, plates.Count);
                    Assert.False(plates[0].FoundInRecords);
                    Assert.True(plates[1].FoundInRecords);
                    Assert.Equal(plates[0].OwnerIdentifier, plates[1].OwnerIdentifier);
                    Assert.Equal(plates[0].Model, plates[1].Model);
                    string owner = plates[0].OwnerIdentifier;

                    h.Bus.Publish(new ConsoleCommandEvent("id", owner));
                    Assert.Single(identities);
                    Assert.True(identities[0].FoundInRecords);

                    h.Bus.Publish(new VerdictIssuedEvent("CASE-1", owner, "guilty", 2500d, 8, 120, 5000d, "Burglary", "none"));
                    h.Bus.Publish(new VerdictIssuedEvent("CASE-2", owner, "guilty", 1000d, 6, 45, 2000d, "Resisting", "suspended"));
                    EcoRow citizen = h.Db.QuerySingle("SELECT license_points, license_status FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = owner }));
                    Assert.Equal(14, citizen.GetInt("license_points"));
                    Assert.Equal("suspended", citizen.GetString("license_status"));
                    Assert.Equal(2L, h.Db.Scalar<long>("SELECT COUNT(*) FROM rms_criminal_history WHERE identifier = @id AND verdict = 'guilty'", EcoParams.From(new { id = owner })));

                    h.Bus.Publish(new BoloCreatedEvent("Vehicle", "Suspect", "999XYZ", "Armed suspect", "LSPD", "Del Perro", "High"));
                    EcoRow bolo = h.Db.QuerySingle("SELECT id, status, plate FROM rms_bolos WHERE plate = '999XYZ'");
                    Assert.NotNull(bolo);
                    h.Bus.Publish(new BoloClearedEvent(bolo.GetLong("id"), "Located"));
                    Assert.Equal("cleared", h.Db.QuerySingle("SELECT status FROM rms_bolos WHERE id = @id", EcoParams.From(new { id = bolo.GetLong("id") })).GetString("status"));

                    h.Bus.Publish(new WarrantIssuedEvent(owner, "Test", "Failure to appear", "LSPD", "CASE-3"));
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM rms_warrants WHERE identifier = @id AND status = 'active'", EcoParams.From(new { id = owner })));

                    // Reload the resource: deterministic data and recidivism survive in SQLite.
                    h.Manager.UnloadAll();
                    plates.Clear();
                    h.Load(new EcoRecordsResource(), dir);
                    h.Bus.Publish(new ConsoleCommandEvent("plate", "ABC123"));
                    Assert.Single(plates);
                    Assert.Equal(owner, plates[0].OwnerIdentifier);
                    EcoRow persisted = h.Db.QuerySingle("SELECT license_points, license_status FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = owner }));
                    Assert.Equal(14, persisted.GetInt("license_points"));
                    Assert.Equal("suspended", persisted.GetString("license_status"));
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }

    public class EcoRadioTests
    {
        [Fact]
        public void Radio_StateMachine_ConsoleKeyEvents_AndSirenCutout()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoRadio", "{\"enabled\":true,\"unitId\":\"1-ADAM-12\",\"initialStatus\":\"OffDuty\",\"toggleKey\":\"F7\",\"automaticSirenCutout\":true,\"code4AutoAvailableSeconds\":0}");
                    List<UnitStatusChangedEvent> statuses = new List<UnitStatusChangedEvent>();
                    h.Bus.Subscribe<UnitStatusChangedEvent>(delegate(UnitStatusChangedEvent e) { statuses.Add(e); });
                    EcoRadioResource radio = new EcoRadioResource();
                    h.Load(radio, dir);
                    Assert.Equal("OffDuty", radio.CurrentStatus);
                    Assert.Equal("10-42", radio.CurrentStatusCode);

                    h.Bus.Publish(new ConsoleCommandEvent("status", "10-8"));
                    Assert.Equal("Available", radio.CurrentStatus);
                    Assert.Equal("10-8", radio.CurrentStatusCode);
                    Assert.Single(statuses);
                    Assert.Equal("10-8", statuses[0].StatusCode);

                    bridge.PressKey(EcoKey.F7);
                    radio.OnTick();
                    Assert.Equal("Busy", radio.CurrentStatus);
                    Assert.Equal("10-6", radio.CurrentStatusCode);
                    Assert.Equal(2, statuses.Count);
                    Assert.Equal("radio_busy", bridge.LastCue);

                    h.Bus.Publish(new ConsoleCommandEvent("status", "10-41"));
                    Assert.Equal("OnDuty", radio.CurrentStatus);
                    Assert.Equal("10-41", radio.CurrentStatusCode);

                    h.Bus.Publish(new CalloutStartedEvent("Test", "BoloVehicle", "LSPD", "Los Santos", "Street"));
                    Assert.Equal("EnRoute", radio.CurrentStatus);
                    h.Bus.Publish(new CalloutCompletedEvent("Test", "BoloVehicle", "LSPD", "Los Santos", TimeSpan.FromSeconds(10), "Resolved"));
                    Assert.Equal("Code4", radio.CurrentStatus);

                    h.Bus.Publish(new ConsoleCommandEvent("status", "disponible"));
                    Assert.Equal("Available", radio.CurrentStatus);
                    h.Bus.Publish(new ConsoleCommandEvent("status", "estado-invalido"));
                    Assert.Equal("Available", radio.CurrentStatus);

                    // Automatic siren cutout when parked.
                    bridge.SirenOn = true;
                    bridge.WorldState.IsPlayerInVehicle = true;
                    bridge.SpeedMps = 0.1f;
                    bridge.SirenSilent = false;
                    Thread.Sleep(520);
                    radio.OnTick();
                    Assert.True(bridge.SirenSilent);

                    h.Bus.Publish(new PlayerOnDutyChangedEvent(false));
                    Assert.Equal("OffDuty", radio.CurrentStatus);
                }

                // Default / None binding must ignore F7 cleanly.
                using (EcoTestHarness h2 = new EcoTestHarness(TestProfile.Es()))
                {
                    DirectoryInfo repo = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                    while (repo != null && !File.Exists(Path.Combine(repo.FullName, "EcoSystem.sln"))) repo = repo.Parent;
                    Assert.NotNull(repo);
                    string repoCfg = File.ReadAllText(Path.Combine(repo.FullName, "src", "EcoRadio", "config.json"), System.Text.Encoding.UTF8);
                    Assert.Contains("\"toggleKey\": \"None\"", repoCfg);

                    string dir2 = h2.PrepareDirectory("EcoRadio", "{\"enabled\":true,\"unitId\":\"Z-01\",\"initialStatus\":\"Available\",\"toggleKey\":\"None\",\"automaticSirenCutout\":false}");
                    EcoRadioResource radio2 = new EcoRadioResource();
                    h2.Load(radio2, dir2);
                    bridge.PressKey(EcoKey.F7);
                    radio2.OnTick();
                    Assert.Equal("Available", radio2.CurrentStatus);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }

    public class EcoTrafficTests
    {
        [Fact]
        public void Traffic_RadarFastestLock_AlprCooldown_AndHud()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string trafficDir = h.PrepareDirectory("EcoTraffic",
                        "{\"enabled\":true,\"radarEnabled\":true,\"toggleKey\":\"F8\",\"speedLimitMph\":30,\"speedLimitKmh\":50,\"speedTolerance\":1,\"radarRadiusMeters\":60,\"frontRadar\":true,\"rearRadar\":true,\"fastestLock\":true,\"hudEnabled\":true,\"alprEnabled\":true,\"alprIntervalMs\":50,\"alprRadiusMeters\":30,\"alprCooldownSeconds\":60,\"lockCooldownSeconds\":60}");
                    string recordsDir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"TEST\",\"suspensionPoints\":12,\"stolenChancePercent\":0}");
                    h.Load(new EcoRecordsResource(), recordsDir);
                    h.Bus.Publish(new BoloCreatedEvent("Vehicle", "Suspect", "ABC123", "Armed robbery suspect", "LSPD", "Los Santos", "High"));
                    h.Bus.Publish(new WarrantIssuedEvent("OWNER-W", "Suspect W", "Assault", "LSPD", "CASE-W"));
                    h.Db.Execute("INSERT INTO rms_vehicles (plate, owner_identifier, model, color, year, status, created_at_utc, updated_at_utc) VALUES ('ABC123', 'OWNER-W', 'buffalo', 'black', 2020, 'clean', @now, @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));
                    h.Db.Execute("INSERT INTO rms_vehicles (plate, owner_identifier, model, color, year, status, created_at_utc, updated_at_utc) VALUES ('STLN1', 'OWNER-S', 'sultan', 'red', 2019, 'stolen', @now, @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));
                    h.Db.Execute("INSERT INTO rms_vehicles (plate, owner_identifier, model, color, year, status, created_at_utc, updated_at_utc) VALUES ('FAST1', 'OWNER-F', 'gauntlet', 'blue', 2021, 'clean', @now, @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));

                    List<RadarSpeedLockedEvent> locks = new List<RadarSpeedLockedEvent>();
                    List<AlprAlertEvent> alerts = new List<AlprAlertEvent>();
                    List<SobrietyTestCompletedEvent> tests = new List<SobrietyTestCompletedEvent>();
                    h.Bus.Subscribe<RadarSpeedLockedEvent>(delegate(RadarSpeedLockedEvent e) { locks.Add(e); });
                    h.Bus.Subscribe<AlprAlertEvent>(delegate(AlprAlertEvent e) { alerts.Add(e); });
                    h.Bus.Subscribe<SobrietyTestCompletedEvent>(delegate(SobrietyTestCompletedEvent e) { tests.Add(e); });

                    EcoTrafficResource traffic = new EcoTrafficResource();
                    h.Load(traffic, trafficDir);
                    bridge.WorldState.PlayerPosition = new EcoVector3(0, 0, 0);
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(10, "gauntlet", new EcoVector3(0, -5, 0), 40f, false, "FAST1"));
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(11, "buffalo", new EcoVector3(0, 5, 0), 20f, false, "ABC123"));
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(12, "sultan", new EcoVector3(1, 5, 0), 5f, false, "STLN1"));
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(13, "police", new EcoVector3(0, 0, 0), 50f, true, "PLAYER"));

                    traffic.OnTick();
                    Assert.True(SpinWait.SpinUntil(delegate { traffic.OnTick(); return alerts.Count >= 2; }, 5000));
                    Assert.Single(locks);
                    Assert.True(locks[0].Speed > 30d);
                    Assert.Equal("mph", locks[0].SpeedUnit);
                    Assert.True(locks[0].Speed > 80d);
                    Assert.Equal("FAST1", locks[0].Plate);
                    Assert.True(traffic.LastLockSpeed > 30d);
                    Assert.Contains("ALPR", bridge.LastHudText);
                    Assert.True(alerts.Count >= 1);
                    bool sawStolen = false;
                    for (int i = 0; i < alerts.Count; i++) if (alerts[i].AlertType == "stolen" && alerts[i].Plate == "STLN1") sawStolen = true;
                    Assert.True(sawStolen);

                    int alertCount = alerts.Count;
                    int lockCount = locks.Count;
                    // Immediate tick: ALPR interval/cooldown and radar lock cooldown suppress duplicates.
                    traffic.OnTick();
                    Assert.Equal(alertCount, alerts.Count);
                    Assert.Equal(lockCount, locks.Count);
                    Thread.Sleep(80);
                    traffic.OnTick();
                    Assert.Equal(alertCount, alerts.Count);

                    h.Bus.Publish(new ConsoleCommandEvent("bac", "0.09"));
                    h.Bus.Publish(new ConsoleCommandEvent("bac", "0.05"));
                    h.Bus.Publish(new ConsoleCommandEvent("fst", "fail"));
                    h.Bus.Publish(new ConsoleCommandEvent("drugtest", "positive"));
                    Assert.Equal(4, tests.Count);
                    Assert.False(tests[0].Passed);
                    Assert.Equal("%", tests[0].Unit);
                    Assert.True(tests[1].Passed);
                    Assert.Equal("fst", tests[2].TestType);
                    Assert.False(tests[2].Passed);
                    Assert.Equal("drug", tests[3].TestType);
                    Assert.False(tests[3].Passed);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Traffic_RadarBeam_RespectsHeadingRangeAndOffBeam()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoTraffic",
                        "{\"enabled\":true,\"radarEnabled\":true,\"speedLimitMph\":30,\"speedLimitKmh\":50,\"speedTolerance\":1,\"radarRadiusMeters\":60,\"beamAngleDegrees\":15,\"frontRadar\":true,\"rearRadar\":false,\"fastestLock\":true,\"hudEnabled\":true,\"alprEnabled\":false,\"lockCooldownSeconds\":60}");
                    List<RadarSpeedLockedEvent> locks = new List<RadarSpeedLockedEvent>();
                    h.Bus.Subscribe<RadarSpeedLockedEvent>(delegate(RadarSpeedLockedEvent e) { locks.Add(e); });
                    EcoTrafficResource traffic = new EcoTrafficResource();
                    h.Load(traffic, dir);

                    // Player faces east (+X). Fast vehicles behind and off-beam must be ignored.
                    bridge.WorldState.PlayerPosition = new EcoVector3(0, 0, 0);
                    bridge.Forward = new EcoVector3(1, 0, 0);
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(1, "buffalo", new EcoVector3(20, 0, 0), 20f, false, "AHEAD"));
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(2, "sultan", new EcoVector3(30, 4, 0), 25f, false, "FASTAH"));
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(3, "gauntlet", new EcoVector3(-10, 0, 0), 40f, false, "BEHIND"));
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(4, "buffalo", new EcoVector3(10, 20, 0), 40f, false, "SIDE"));

                    traffic.OnTick();
                    Assert.Single(locks);
                    Assert.Equal("FASTAH", locks[0].Plate);
                    Assert.True(locks[0].Front);
                    Assert.True(locks[0].Speed > 50d);
                    Assert.Contains("LOCK", bridge.LastHudText);
                    Assert.Contains("FRENTE", bridge.LastHudText);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Traffic_EsProfile_UsesMgLAndKmh()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string dir = h.PrepareDirectory("EcoTraffic", "{\"enabled\":true,\"radarEnabled\":true,\"speedLimitMph\":30,\"speedLimitKmh\":50,\"speedTolerance\":1,\"radarRadiusMeters\":60,\"frontRadar\":true,\"rearRadar\":true,\"fastestLock\":true,\"hudEnabled\":false,\"alprEnabled\":false}");
                    List<SobrietyTestCompletedEvent> tests = new List<SobrietyTestCompletedEvent>();
                    List<RadarSpeedLockedEvent> locks = new List<RadarSpeedLockedEvent>();
                    h.Bus.Subscribe<SobrietyTestCompletedEvent>(delegate(SobrietyTestCompletedEvent e) { tests.Add(e); });
                    h.Bus.Subscribe<RadarSpeedLockedEvent>(delegate(RadarSpeedLockedEvent e) { locks.Add(e); });
                    EcoTrafficResource traffic = new EcoTrafficResource();
                    h.Load(traffic, dir);
                    h.Bus.Publish(new ConsoleCommandEvent("bac", "0.40"));
                    h.Bus.Publish(new ConsoleCommandEvent("bac", "0.60"));
                    Assert.True(tests[0].Passed);
                    Assert.False(tests[1].Passed);
                    Assert.Equal("mg/L", tests[0].Unit);

                    bridge.WorldState.PlayerPosition = new EcoVector3(0, 0, 0);
                    bridge.NearbyVehicles.Add(new EcoVehicleInfo(1, "sultan", new EcoVector3(0, 5, 0), 20f, false, "ES123"));
                    traffic.OnTick();
                    Assert.Single(locks);
                    Assert.Equal("km/h", locks[0].SpeedUnit);
                    Assert.Equal(72d, locks[0].Speed, 1);
                    Assert.Equal(50d, locks[0].Limit, 1);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Traffic_DefaultNoneBinding_IgnoresF8Key()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    DirectoryInfo repo = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                    while (repo != null && !File.Exists(Path.Combine(repo.FullName, "EcoSystem.sln"))) repo = repo.Parent;
                    Assert.NotNull(repo);
                    string repoCfg = File.ReadAllText(Path.Combine(repo.FullName, "src", "EcoTraffic", "config.json"), System.Text.Encoding.UTF8);
                    Assert.Contains("\"toggleKey\": \"None\"", repoCfg);

                    string dir = h.PrepareDirectory("EcoTraffic",
                        "{\"enabled\":true,\"radarEnabled\":true,\"toggleKey\":\"None\",\"hudEnabled\":false,\"alprEnabled\":false}");
                    EcoTrafficResource traffic = new EcoTrafficResource();
                    h.Load(traffic, dir);
                    Assert.True(traffic.IsRadarActive);

                    bridge.PressKey(EcoKey.F8);
                    traffic.OnTick();
                    Assert.True(traffic.IsRadarActive);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }
}
