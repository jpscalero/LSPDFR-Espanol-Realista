using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoCalloutsPack;
using EcoCore.Resources.EcoCareer;
using EcoCore.Resources.EcoRecords;
using EcoCore.Resources.EcoScene;
using Xunit;

namespace EcoCore.Tests
{
    public class EcoCareerTests
    {
        [Fact]
        public void Career_BriefingShiftFleetFatiguePromotionAndPersistence()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string recordsDir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"CAR\",\"stolenChancePercent\":0}");
                    string careerDir = h.PrepareDirectory("EcoCareer",
                        "{\"enabled\":true,\"officerId\":\"7-LINCOLN-4\",\"officerName\":\"\",\"startingRank\":\"Cadete\",\"shiftCompletionPoints\":60,\"calloutCompletionPoints\":10,\"fatiguePerMinute\":60,\"quickKey\":\"F11\",\"vehicleId\":\"patrol-7\",\"vehicleModel\":\"police\",\"fuel\":80,\"damage\":5,\"weapon\":\"Combat Pistol\",\"ammo\":30}");
                    List<NotificationEvent> notifications = new List<NotificationEvent>();
                    h.Bus.Subscribe<NotificationEvent>(delegate(NotificationEvent e) { notifications.Add(e); });
                    h.Load(new EcoRecordsResource(), recordsDir);
                    h.Bus.Publish(new BoloCreatedEvent("Vehicle", "S", "CAR123", "BOLO de prueba", "LSPD", "Los Santos", "High"));
                    h.Bus.Publish(new WarrantIssuedEvent("CID-CAR", "S", "Assault", "LSPD", "CASE-CAR"));

                    EcoCareerResource career = new EcoCareerResource();
                    h.Load(career, careerDir);
                    Assert.Equal("Cadete", career.CurrentRank);
                    Assert.False(career.ShiftActive);
                    Assert.Equal(0, career.Points);
                    EcoRow fleet = h.Db.QuerySingle("SELECT vehicle_id, model, fuel, damage, weapon, ammo FROM career_fleet WHERE officer_id = '7-LINCOLN-4'");
                    Assert.Equal("patrol-7", fleet.GetString("vehicle_id"));
                    Assert.Equal(80d, fleet.GetDouble("fuel"), 2);
                    Assert.Equal(30, fleet.GetInt("ammo"));

                    h.Bus.Publish(new ConsoleCommandEvent("fleet", "fuel 42.5"));
                    h.Bus.Publish(new ConsoleCommandEvent("fleet", "damage 12"));
                    h.Bus.Publish(new ConsoleCommandEvent("fleet", "weapon Carbine Rifle"));
                    h.Bus.Publish(new ConsoleCommandEvent("fleet", "ammo 90"));
                    fleet = h.Db.QuerySingle("SELECT fuel, damage, weapon, ammo FROM career_fleet WHERE officer_id = '7-LINCOLN-4'");
                    Assert.Equal(42.5d, fleet.GetDouble("fuel"), 2);
                    Assert.Equal(12d, fleet.GetDouble("damage"), 2);
                    Assert.Equal("Carbine Rifle", fleet.GetString("weapon"));
                    Assert.Equal(90, fleet.GetInt("ammo"));

                    h.Bus.Publish(new ConsoleCommandEvent("career", "start"));
                    Assert.True(career.ShiftActive);
                    NotificationEvent briefing = notifications.Find(n => n.Title == "Briefing de turno");
                    Assert.NotNull(briefing);
                    Assert.False(briefing.Message.StartsWith("Briefing de turno:", StringComparison.OrdinalIgnoreCase));
                    Assert.Contains("Cadete", briefing.Message);
                    Assert.Contains("Test Officer", briefing.Message);
                    Assert.Contains("Carbine Rifle", briefing.Message);
                    Assert.Contains("42.5", briefing.Message);
                    Assert.Contains("BOLOs activos: 1", briefing.Message);
                    Assert.Contains("Órdenes activas: 1", briefing.Message);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM career_shifts WHERE officer_id = '7-LINCOLN-4' AND status = 'active'"));

                    Thread.Sleep(250);
                    career.OnTick();
                    Assert.True(career.Fatigue > 0d);

                    for (int i = 0; i < 5; i++)
                        h.Bus.Publish(new CalloutCompletedEvent("Test Callout", "BoloVehicle", "LSPD", "Los Santos", TimeSpan.FromSeconds(30), "Resolved"));
                    Assert.Equal(50, career.Points);
                    Assert.Equal(5L, h.Db.Scalar<long>("SELECT COUNT(*) FROM career_awards WHERE officer_id = '7-LINCOLN-4' AND reason LIKE 'Callout:%'"));

                    h.Bus.Publish(new ConsoleCommandEvent("career", "end"));
                    Assert.False(career.ShiftActive);
                    Assert.Equal(110, career.Points);
                    Assert.Equal("Agente", career.CurrentRank);
                    Assert.Contains(notifications, n => n.Title == "Ascenso" && n.Message.Contains("Agente"));
                    EcoRow shift = h.Db.QuerySingle("SELECT status, points_awarded, summary, ended_at_utc FROM career_shifts ORDER BY id DESC LIMIT 1");
                    Assert.Equal("completed", shift.GetString("status"));
                    Assert.Equal(60, shift.GetInt("points_awarded"));
                    Assert.False(string.IsNullOrEmpty(shift.GetString("summary")));
                    Assert.False(shift.IsNull("ended_at_utc"));
                    Assert.Equal("Agente", h.Db.QuerySingle("SELECT rank FROM career_officers WHERE officer_id = '7-LINCOLN-4'").GetString("rank"));
                    Assert.Equal(6L, h.Db.Scalar<long>("SELECT COUNT(*) FROM career_awards WHERE officer_id = '7-LINCOLN-4'"));

                    h.Manager.UnloadAll();
                    EcoCareerResource reloaded = new EcoCareerResource();
                    h.Load(reloaded, careerDir);
                    Assert.Equal(110, reloaded.Points);
                    Assert.Equal("Agente", reloaded.CurrentRank);
                    Assert.False(reloaded.ShiftActive);
                    Assert.True(reloaded.Fatigue > 0d);
                    EcoRow persistedFleet = h.Db.QuerySingle("SELECT weapon, ammo, fuel FROM career_fleet WHERE officer_id = '7-LINCOLN-4'");
                    Assert.Equal("Carbine Rifle", persistedFleet.GetString("weapon"));
                    Assert.Equal(90, persistedFleet.GetInt("ammo"));
                    Assert.Equal(42.5d, persistedFleet.GetDouble("fuel"), 2);

                    bridge.PressKey(EcoKey.F11);
                    reloaded.OnTick();
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }

    public class EcoSceneTests
    {
        [Fact]
        public void Scene_AgencyResolution_BackupsPropsEventsAndClearing()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoScene", "{\"enabled\":true,\"quickKey\":\"F11\",\"defaultZone\":\"Los Santos\"}");
                    List<SceneCreatedEvent> created = new List<SceneCreatedEvent>();
                    List<SceneSecuredEvent> secured = new List<SceneSecuredEvent>();
                    List<SceneClearedEvent> cleared = new List<SceneClearedEvent>();
                    List<NotificationEvent> notifications = new List<NotificationEvent>();
                    h.Bus.Subscribe<SceneCreatedEvent>(delegate(SceneCreatedEvent e) { created.Add(e); });
                    h.Bus.Subscribe<SceneSecuredEvent>(delegate(SceneSecuredEvent e) { secured.Add(e); });
                    h.Bus.Subscribe<SceneClearedEvent>(delegate(SceneClearedEvent e) { cleared.Add(e); });
                    h.Bus.Subscribe<NotificationEvent>(delegate(NotificationEvent e) { notifications.Add(e); });
                    EcoSceneResource scene = new EcoSceneResource();
                    h.Load(scene, dir);

                    Assert.Equal("Sandy Shores", scene.ResolveZone("Robo en Sandy Shores"));
                    Assert.Equal("Vinewood", scene.ResolveZone("patrulla en Vinewood"));
                    Assert.Equal("Los Santos", scene.ResolveZone("lugar sin coincidencia"));
                    bridge.ZoneName = "San Andreas";
                    Assert.Equal("Los Santos", scene.ResolveZone(""));

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "create Robbery Sandy Shores"));
                    Assert.Single(created);
                    Assert.Equal("Robbery", created[0].SceneType);
                    Assert.Equal("Sandy Shores", created[0].Zone);
                    Assert.Equal("BCSO", created[0].Agency);
                    long sceneId = created[0].SceneId;
                    EcoRow row = h.Db.QuerySingle("SELECT status, agency, zone, props FROM scene_scenes WHERE id = @id", EcoParams.From(new { id = sceneId }));
                    Assert.Equal("open", row.GetString("status"));
                    Assert.Equal("BCSO", row.GetString("agency"));
                    Assert.Equal("Sandy Shores", row.GetString("zone"));

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "prop cone on"));
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "prop tape on"));
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "prop cone off"));
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "prop bogus on"));
                    string props = h.Db.QuerySingle("SELECT props FROM scene_scenes WHERE id = @id", EcoParams.From(new { id = sceneId })).GetString("props");
                    Assert.Contains("tape", props);
                    Assert.DoesNotContain("cone", props);
                    Assert.DoesNotContain("bogus", props);

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup ems"));
                    Assert.Equal(1, bridge.BackupCalls);
                    Assert.Equal(EcoBackupUnitType.Ambulance, bridge.LastBackupUnit);
                    Assert.Equal(EcoBackupResponseType.Code2, bridge.LastBackupResponse);
                    Assert.Contains(notifications, n => n.Title == "EcoScene" && n.Message.Contains("ems"));
                    Assert.Equal("requested", h.Db.QuerySingle("SELECT status FROM scene_units ORDER BY id DESC LIMIT 1").GetString("status"));
                    Assert.Equal(sceneId, h.Db.QuerySingle("SELECT scene_id FROM scene_units ORDER BY id DESC LIMIT 1").GetLong("scene_id"));

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup police"));
                    Assert.Equal(2, bridge.BackupCalls);
                    Assert.Equal(EcoBackupUnitType.LocalUnit, bridge.LastBackupUnit);
                    Assert.Equal(EcoBackupResponseType.Code3, bridge.LastBackupResponse);
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup tow"));
                    Assert.Equal(3, bridge.BackupCalls);
                    Assert.Equal(EcoBackupResponseType.Code2, bridge.LastBackupResponse);
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup forensics"));
                    Assert.Equal(4, bridge.BackupCalls);
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup unknown-unit"));
                    Assert.Equal(4, bridge.BackupCalls);

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "secure Perimeter set"));
                    Assert.Single(secured);
                    Assert.Equal(sceneId, secured[0].SceneId);
                    Assert.Equal("Perimeter set", secured[0].Notes);
                    row = h.Db.QuerySingle("SELECT status, props, secured_at_utc FROM scene_scenes WHERE id = @id", EcoParams.From(new { id = sceneId }));
                    Assert.Equal("secured", row.GetString("status"));
                    Assert.Contains("tape", row.GetString("props"));
                    Assert.False(row.IsNull("secured_at_utc"));

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "prop flare on"));
                    Assert.Contains("flare", h.Db.QuerySingle("SELECT props FROM scene_scenes WHERE id = @id", EcoParams.From(new { id = sceneId })).GetString("props"));

                    bridge.BackupResult = false;
                    bridge.BackupError = "sin unidades";
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup fire"));
                    Assert.Equal(5, bridge.BackupCalls);
                    Assert.Equal("failed", h.Db.QuerySingle("SELECT status FROM scene_units ORDER BY id DESC LIMIT 1").GetString("status"));
                    bridge.BackupResult = true;

                    h.Bus.Publish(new ConsoleCommandEvent("scene", "clear Resolved"));
                    Assert.Single(cleared);
                    Assert.Equal(sceneId, cleared[0].SceneId);
                    Assert.Equal("Resolved", cleared[0].Outcome);
                    row = h.Db.QuerySingle("SELECT status, cleared_at_utc FROM scene_scenes WHERE id = @id", EcoParams.From(new { id = sceneId }));
                    Assert.Equal("cleared", row.GetString("status"));
                    Assert.False(row.IsNull("cleared_at_utc"));
                    bridge.PressKey(EcoKey.F11);
                    scene.OnTick();
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Scene_EsProfile_ResolvesCnpGcAndPl()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
            {
                string dir = h.PrepareDirectory("EcoScene", "{\"enabled\":true,\"quickKey\":\"None\",\"defaultZone\":\"Madrid\"}");
                List<SceneCreatedEvent> created = new List<SceneCreatedEvent>();
                h.Bus.Subscribe<SceneCreatedEvent>(delegate(SceneCreatedEvent e) { created.Add(e); });
                EcoSceneResource scene = new EcoSceneResource();
                h.Load(scene, dir);
                h.Bus.Publish(new ConsoleCommandEvent("scene", "create Robo Madrid"));
                h.Bus.Publish(new ConsoleCommandEvent("scene", "create Incidente Toledo"));
                h.Bus.Publish(new ConsoleCommandEvent("scene", "create General Pueblo"));
                Assert.Equal(3, created.Count);
                Assert.Equal("CNP", created[0].Agency);
                Assert.Equal("Madrid", created[0].Zone);
                Assert.Equal("GC", created[1].Agency);
                Assert.Equal("Toledo", created[1].Zone);
                Assert.Equal("PL", created[2].Agency);
                Assert.Equal("Pueblo", created[2].Zone);
            }
        }
    }

    public class EcoCalloutsPackTests
    {
        private sealed class FakeCalloutA { }
        private sealed class FakeCalloutB { }
        private sealed class FakeCalloutC { }
        private sealed class FakeCalloutD { }

        private static Type[] FakeCallouts()
        {
            return new[] { typeof(FakeCalloutA), typeof(FakeCalloutB), typeof(FakeCalloutC), typeof(FakeCalloutD) };
        }

        private const string Config = "{\"enabled\":true,\"spawnRadiusMeters\":350,\"completionRadiusMeters\":15,\"timeLimitSeconds\":240,\"domesticEscalationSeconds\":35,\"duiStopSeconds\":6,\"duiArrestChancePercent\":60,\"defaultAgency\":\"LSPD\",\"quickKey\":\"None\",\"zones\":[\"Los Santos\",\"Sandy Shores\"],\"agencies\":[\"LSPD\",\"BCSO\",\"SAHP\"],\"probabilities\":{\"BoloVehicle\":15,\"DomesticDisturbance\":10,\"SuspectedDui\":10,\"CrimeSceneEvidence\":5},\"models\":{\"boloVehicle\":\"buffalo\",\"domesticSuspect\":\"a_m_y_street_01\",\"domesticVictim\":\"a_f_y_bevhills_01\",\"duiVehicle\":\"sultan\"}}";

        [Fact]
        public void CalloutsPack_RegistersFourRealCallouts_WithCalloutInfoAndConfigDrivenRuntime()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoCalloutsPack", Config);
                    EcoCalloutsPackResource resource = new EcoCalloutsPackResource(FakeCallouts());
                    h.Load(resource, dir);
                    Assert.True(resource.CalloutsRegistered);
                    Assert.Equal(4, bridge.RegisteredCallouts.Count);
                    Assert.Equal(4, new HashSet<Type>(bridge.RegisteredCallouts).Count);
                    Assert.Contains(typeof(FakeCalloutA), bridge.RegisteredCallouts);
                    Assert.Contains(typeof(FakeCalloutB), bridge.RegisteredCallouts);
                    Assert.Contains(typeof(FakeCalloutC), bridge.RegisteredCallouts);
                    Assert.Contains(typeof(FakeCalloutD), bridge.RegisteredCallouts);
                    Assert.False(string.IsNullOrEmpty(CalloutPackRuntime.Template("BoloVehicle", "name", string.Empty)));
                    Assert.False(string.IsNullOrEmpty(CalloutPackRuntime.Template("DomesticDisturbance", "message", string.Empty)));
                    Assert.False(string.IsNullOrEmpty(CalloutPackRuntime.Template("SuspectedDui", "message", string.Empty)));
                    Assert.False(string.IsNullOrEmpty(CalloutPackRuntime.Template("CrimeSceneEvidence", "message", string.Empty)));
                    Assert.True(CalloutPackRuntime.Enabled);
                    Assert.Equal(15, CalloutPackRuntime.Probability("BoloVehicle"));
                    Assert.Equal(10, CalloutPackRuntime.Probability("DomesticDisturbance"));
                    Assert.Equal(10, CalloutPackRuntime.Probability("SuspectedDui"));
                    Assert.Equal(5, CalloutPackRuntime.Probability("CrimeSceneEvidence"));
                    Assert.Equal(0, CalloutPackRuntime.Probability("Unknown"));
                    Assert.Equal("LSPD", CalloutPackRuntime.AgencyFor("Los Santos"));
                    Assert.Equal("BCSO", CalloutPackRuntime.AgencyFor("Sandy Shores"));
                    Assert.Contains(CalloutPackRuntime.Zone(), new[] { "Los Santos", "Sandy Shores" });
                    Assert.Equal("buffalo", CalloutPackRuntime.Model("boloVehicle", "police"));
                    Assert.Equal("sultan", CalloutPackRuntime.Model("duiVehicle", "police"));
                    Assert.False(string.IsNullOrEmpty(CalloutPackRuntime.Template("BoloVehicle", "name", string.Empty)));
                    Assert.Equal("Hola X", CalloutPackRuntime.Apply("Hola {name}", new Dictionary<string, string> { { "name", "X" } }));
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void CalloutsPack_RetriesRegistrationWhenBridgeFails()
        {
            TestBridge bridge = new TestBridge();
            bridge.RegisterResult = false;
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoCalloutsPack", Config);
                    EcoCalloutsPackResource resource = new EcoCalloutsPackResource(FakeCallouts());
                    h.Load(resource, dir);
                    Assert.False(resource.CalloutsRegistered);
                    Assert.Equal(4, bridge.RegisteredCallouts.Count);
                    bridge.RegisterResult = true;
                    FieldInfo retry = typeof(EcoCalloutsPackResource).GetField("_nextRetryUtc", BindingFlags.NonPublic | BindingFlags.Instance);
                    Assert.NotNull(retry);
                    retry.SetValue(resource, DateTime.MinValue);
                    resource.OnTick();
                    Assert.True(resource.CalloutsRegistered);
                    Assert.Equal(8, bridge.RegisteredCallouts.Count);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

    }
}
