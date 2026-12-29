using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoCitations;
using EcoCore.Resources.EcoRecords;
using EcoCore.Resources.EcoStations;
using Xunit;

namespace EcoCore.Tests
{
    public class CitationsAndContractsTests
    {
        private sealed class InteractivePolicingBridge : ILspdfrBridge, IEcoStationMenu, IEcoLiveContextProvider, IEcoStationWork, IEcoStationWorld
        {
            public readonly TestBridge Inner = new TestBridge();
            public EcoLiveSubjectSnapshot LiveSubject;
            public EcoLiveSubjectSnapshot ScannedSubject = null;
            public readonly List<StationMenuItem> LastMenuItems = new List<StationMenuItem>();
            public Action<string> LastMenuSelected;
            public string LastMenuTitle = string.Empty;
            public readonly List<string> ArmoryEquipped = new List<string>();
            public bool ArmoryReturned;
            public bool CleanedAndRestored;
            public readonly List<string> WorkshopCalls = new List<string>();
            public int SpawnedVehicleCounter = 500;
            public int PrisonerCounter = 900;
            public int ReleasedEntityId;

            public bool RegisterCallout(Type calloutType) { return Inner.RegisterCallout(calloutType); }
            public bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error)
            { return Inner.RequestBackup(position, responseType, unitType, out error); }
            public IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius) { return Inner.GetNearbyVehicles(radius); }
            public bool SetPlayerVehicleSirenSilent(bool silent) { return Inner.SetPlayerVehicleSirenSilent(silent); }
            public bool IsPlayerVehicleSirenOn { get { return Inner.IsPlayerVehicleSirenOn; } }
            public bool ArePlayerVehicleLightsOn { get { return Inner.ArePlayerVehicleLightsOn; } }
            public bool IsPlayerArmed { get { return Inner.IsPlayerArmed; } }
            public float GetPlayerVehicleSpeedMps() { return Inner.GetPlayerVehicleSpeedMps(); }
            public EcoVector3 GetPlayerForwardVector() { return Inner.GetPlayerForwardVector(); }
            public string GetCurrentZoneName() { return Inner.GetCurrentZoneName(); }
            public string GetCurrentAgencyZone() { return Inner.GetCurrentAgencyZone(); }
            public bool PlayRadioAudioCue(string cueId) { return Inner.PlayRadioAudioCue(cueId); }
            public bool DrawHudText(string id, string text, float x, float y, float scale) { return Inner.DrawHudText(id, text, x, y, scale); }
            public IEcoAudioBridge Audio { get { return Inner.Audio; } }
            public bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error)
            { return Inner.SpawnEmergencyUnit(service, modelCandidates, spawnPos, targetPos, out handle, out error); }
            public bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid)
            { return Inner.GetEntityState(handle, out pos, out speedMps, out isValid); }
            public bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps) { return Inner.TaskUnitDriveTo(handle, targetPos, speedMps); }
            public bool DismissEmergencyUnit(int handle) { return Inner.DismissEmergencyUnit(handle); }
            public bool IsModelAvailable(string modelName) { return Inner.IsModelAvailable(modelName); }
            public bool IsPedDead(int handle) { return Inner.IsPedDead(handle); }
            public bool IsKeyPressed(EcoKey key) { return Inner.IsKeyPressed(key); }
            public ILspdfrGame Game { get { return Inner.Game; } }
            public ILspdfrWorld World { get { return Inner.World; } }
            public ILspdfrPed Ped { get { return Inner.Ped; } }
            public ILspdfrVehicle Vehicle { get { return Inner.Vehicle; } }

            public bool IsStationMenuOpen { get { return LastMenuSelected != null; } }
            public void OpenStationMenu(string title, string subtitle, IReadOnlyList<StationMenuItem> items, Action<string> selected)
            {
                LastMenuTitle = title ?? string.Empty;
                LastMenuItems.Clear();
                if (items != null) LastMenuItems.AddRange(items);
                LastMenuSelected = selected;
            }
            public void CloseStationMenu() { LastMenuSelected = null; LastMenuItems.Clear(); }
            public bool SetStationPlayerPosition(EcoVector3 position) { Inner.WorldState.PlayerPosition = position; return true; }
            public bool SetAvailableForCalls(bool available) { return true; }
            public bool RestorePlayerCondition() { return true; }
            public bool EnterStationVehicle(int handle) { return handle > 0; }
            public bool ApplyPlayerModelUniform(string modelName, bool withHeadgear, out string error) { error = null; return true; }

            public bool TryGetLatestContext(out EcoLiveSubjectSnapshot snapshot) { snapshot = LiveSubject; return snapshot != null; }
            public bool TryScanClosestStoppedSubject(double maxRadius, out EcoLiveSubjectSnapshot snapshot) { snapshot = ScannedSubject ?? LiveSubject; return snapshot != null; }
            public bool TryGetPlayerVehicleState(out string modelName, out string plate, out double fuelPercent, out double bodyHealthPercent, out double engineHealthPercent)
            { modelName = "c4stella"; plate = "CNP1234"; fuelPercent = 85; bodyHealthPercent = 90; engineHealthPercent = 95; return true; }

            public bool EquipArmoryLoadout(string corp, string loadoutId, out string summary, out string error)
            {
                error = null;
                summary = corp + ":" + loadoutId;
                ArmoryEquipped.Add(summary);
                return true;
            }
            public bool ReturnArmoryWeapons(out string error) { error = null; ArmoryReturned = true; return true; }
            public bool CleanAndRestorePlayer(bool fullArmor, out string error) { error = null; CleanedAndRestored = fullArmor; return true; }
            public bool ServicePlayerVehicle(bool repair, bool wash, bool refuel, int windowTint, out string summary, out string error)
            {
                error = null;
                summary = string.Format("R={0},W={1},F={2},T={3}", repair, wash, refuel, windowTint);
                WorkshopCalls.Add(summary);
                return true;
            }
            public bool SpawnStationPrisoner(string caseNumber, string name, EcoVector3 cellPosition, out int handle, out string error)
            { error = null; handle = ++PrisonerCounter; return true; }
            public bool ReleaseStationPrisoner(int handle) { ReleasedEntityId = handle; return true; }
            public bool TrySitAtComputer(EcoVector3 deskPosition, float heading) { return true; }

            public int CreateStationBlip(EcoVector3 position, string label) { return 1; }
            public int CreateStationStaff(EcoVector3 position) { return 2; }
            public int CreateStationVehicle(string modelName, EcoVector3 position) { return ++SpawnedVehicleCounter; }
            public void ReleaseStationEntity(int handle) { ReleasedEntityId = handle; }
            public void DrawStationMarker(EcoVector3 position) { }
            public void DrawStationMarker(EcoVector3 position, string label, float radius) { }
        }

        private static string RepoRoot()
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", ".."));
        }

        private static void WaitUntilMenu(InteractivePolicingBridge bridge)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(2);
            while (bridge.LastMenuSelected == null && DateTime.UtcNow < deadline)
                Thread.Sleep(15);
            Assert.NotNull(bridge.LastMenuSelected);
        }

        [Fact]
        public void SpanishDniAndNie_GenerateValidModulo23_AndRejectCorruptCheckDigit()
        {
            string dni = SpanishDniHelper.GenerateDni("Juan Carlos Ruiz");
            string nie = SpanishDniHelper.GenerateNie("Nadia El Mansouri");
            Assert.Equal(9, dni.Length);
            Assert.Equal(9, nie.Length);
            Assert.True(SpanishDniHelper.IsValidDni(dni));
            Assert.True(SpanishDniHelper.IsValidNie(nie));
            Assert.True(EcoRecordsResource.IsValidSpanishIdentifier(dni));
            Assert.True(EcoRecordsResource.IsValidSpanishIdentifier(nie));

            char wrongLetter = dni[8] == 'A' ? 'B' : 'A';
            Assert.False(SpanishDniHelper.IsValidDni(dni.Substring(0, 8) + wrongLetter));
        }

        [Fact]
        public void EcoRecords_DgtBalanceDeduction_ReachesZeroAndRevokesLicense()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string dir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"DGT\",\"suspensionPoints\":12,\"stolenChancePercent\":0,\"defaultAgency\":\"CNP\"}");
                    EcoRecordsResource records = new EcoRecordsResource();
                    h.Load(records, dir);

                    string dni = SpanishDniHelper.GenerateDni("Conductor Prueba");
                    Assert.Equal(12, records.GetDgtPointsBalance(dni));
                    int rem1 = records.DeductDgtPoints(dni, 4);
                    Assert.Equal(8, rem1);
                    int rem2 = records.DeductDgtPoints(dni, 6);
                    Assert.Equal(2, rem2);
                    int rem3 = records.DeductDgtPoints(dni, 6);
                    Assert.Equal(0, rem3);

                    EcoRow row = h.Db.QuerySingle("SELECT dgt_points_balance, license_points, license_status, points_revoked_count FROM rms_citizens WHERE identifier=@id OR dni_nie=@id",
                        EcoParams.From(new { id = dni }));
                    Assert.NotNull(row);
                    Assert.Equal(0, row.GetInt("dgt_points_balance"));
                    Assert.Equal(16, row.GetInt("license_points"));
                    Assert.Equal("revoked", row.GetString("license_status"));
                    Assert.Equal(1, row.GetInt("points_revoked_count"));

                    string plateSummary = records.QueryPlate("4821KLM");
                    Assert.Contains("ITV", plateSummary);
                    Assert.Contains("SOA", plateSummary);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void EcoCitations_IssuesLiveCitation_BuildsA4HtmlAndSurvivesReload()
        {
            InteractivePolicingBridge bridge = new InteractivePolicingBridge();
            bridge.LiveSubject = new EcoLiveSubjectSnapshot
            {
                FullName = "Antonio Márquez López",
                BirthDate = "1984-03-19",
                LicenseState = "valid",
                VehiclePlate = "1234ABC",
                VehicleModel = "c4stella",
                VehicleColor = "Azul Z",
                StreetName = "Paseo de la Castellana",
                ZoneName = "Mission Row",
                Position = new EcoVector3(440.5, -982.1, 30.7),
                SourcePlugin = "StopThePed",
                FromLiveGame = true
            };
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string recDir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"ES\",\"suspensionPoints\":12,\"stolenChancePercent\":0,\"defaultAgency\":\"CNP\"}");
                    string citDir = h.PrepareDirectory("EcoCitations", "{\"enabled\":true,\"quickKey\":\"F8\",\"corp\":\"CNP\",\"stationId\":\"lspd-mission-row\"}");
                    List<CitationIssuedEvent> issuedEvents = new List<CitationIssuedEvent>();
                    h.Bus.Subscribe<CitationIssuedEvent>(e => issuedEvents.Add(e));

                    h.Load(new EcoRecordsResource(), recDir);
                    EcoCitationsResource citations = new EcoCitationsResource();
                    h.Load(citations, citDir);

                    // Radar lock triggers technical speed & limit embedding in velocity citation.
                    h.Bus.Publish(new RadarSpeedLockedEvent("1234ABC", "c4stella", 156, 100, "km/h", 56, true));
                    h.Bus.Publish(new ConsoleCommandEvent("multa", "VEL-500"));

                    Assert.Single(issuedEvents);
                    CitationIssuedEvent ev = issuedEvents[0];
                    Assert.StartsWith("BD-", ev.CitationNumber);
                    Assert.Equal(500d, ev.AmountEur);
                    Assert.Equal(6, ev.PointsDeducted);
                    Assert.Equal(6, ev.DgtPointsRemaining);
                    Assert.True(File.Exists(ev.DocumentPath));

                    string html = File.ReadAllText(ev.DocumentPath, Encoding.UTF8);
                    Assert.Contains("Antonio Márquez López", html);
                    Assert.Contains("1234ABC", html);
                    Assert.Contains("156 km/h", html);
                    Assert.Contains("Paseo de la Castellana", html);
                    Assert.Contains("500.00 €", html);
                    Assert.Contains("250.00 €", html);
                    Assert.Contains("TIP", html);

                    string docsRoot = Path.GetFullPath(Path.Combine(citDir, "..", "..", "documents"));
                    Assert.True(File.Exists(Path.Combine(docsRoot, "index.html")));
                    string manifest = File.ReadAllText(Path.Combine(docsRoot, "manifest.js"), Encoding.UTF8);
                    Assert.Contains(ev.CitationNumber, manifest);

                    // Verify EcoRecords synchronized DGT balance once without double deduction.
                    EcoRow citizen = h.Db.QuerySingle("SELECT dgt_points_balance FROM rms_citizens WHERE dni_nie=@d", EcoParams.From(new { d = ev.OffenderDni }));
                    Assert.NotNull(citizen);
                    Assert.Equal(6, citizen.GetInt("dgt_points_balance"));

                    // Reload EcoCitations and issue a second citation: sequence must continue with zero collision.
                    h.Manager.UnloadAll();
                    h.Load(new EcoRecordsResource(), recDir);
                    EcoCitationsResource citations2 = new EcoCitationsResource();
                    h.Load(citations2, citDir);
                    string second = citations2.IssueCitation("Pedro Jiménez", string.Empty, 200d, "Sin cinturón", "Gran Vía", string.Empty, 4);
                    Assert.NotEqual(ev.CitationNumber, second);
                    Assert.Equal(2L, h.Db.Scalar<long>("SELECT COUNT(*) FROM official_citations"));
                }
            }
            finally { LspdfrBridge.Uninstall(bridge); }
        }

        [Fact]
        public void EcoCitations_F8Menu_AndMultiSessionPoliceCases_PersistAcrossReload()
        {
            InteractivePolicingBridge bridge = new InteractivePolicingBridge();
            bridge.LiveSubject = new EcoLiveSubjectSnapshot
            {
                FullName = "Elena Serrano Torres",
                VehiclePlate = "8899FGH",
                VehicleModel = "police",
                VehicleColor = "Blanco",
                StreetName = "Calle Mayor",
                SourcePlugin = "LSPDFR",
                FromLiveGame = true
            };
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string citDir = h.PrepareDirectory("EcoCitations", "{\"enabled\":true,\"quickKey\":\"F8\",\"corp\":\"GC\",\"stationId\":\"bcso-sandy-shores\"}");
                    EcoCitationsResource citations = new EcoCitationsResource();
                    h.Load(citations, citDir);

                    bridge.Inner.PressKey(EcoKey.F8);
                    citations.OnTick();
                    Assert.True(bridge.IsStationMenuOpen);
                    Assert.Contains(bridge.LastMenuItems, i => i.Id == "cases");

                    bridge.LastMenuSelected("cases");
                    Assert.Contains(bridge.LastMenuItems, i => i.Id.StartsWith("new:", StringComparison.Ordinal));
                    bridge.LastMenuSelected("new:Denuncia ciudadana");

                    string cn = h.Db.QuerySingle("SELECT case_number, status FROM police_cases ORDER BY id DESC LIMIT 1").GetString("case_number");
                    Assert.StartsWith("EXP-", cn);
                    bridge.LastMenuSelected("stmt");
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM case_statements WHERE case_id=(SELECT id FROM police_cases WHERE case_number=@n)", EcoParams.From(new { n = cn })));

                    // Reload and verify case persists and updates status to resuelto cleanly.
                    h.Manager.UnloadAll();
                    EcoCitationsResource reloaded = new EcoCitationsResource();
                    h.Load(reloaded, citDir);
                    reloaded.CloseCase(cn, "Diligencias remitidas al juzgado de guardia.");

                    EcoRow persisted = h.Db.QuerySingle("SELECT status, final_report FROM police_cases WHERE case_number=@n", EcoParams.From(new { n = cn }));
                    Assert.NotNull(persisted);
                    Assert.Equal("resuelto", persisted.GetString("status"));
                    Assert.Contains("juzgado", persisted.GetString("final_report"));
                }
            }
            finally { LspdfrBridge.Uninstall(bridge); }
        }

        [Fact]
        public void EcoStations_HubArmoryWorkshopCellsReception_AndHudClear_WorkEndToEnd()
        {
            InteractivePolicingBridge bridge = new InteractivePolicingBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string stDir = h.PrepareDirectory("EcoStations", "{\"enabled\":true,\"quickKey\":\"F6\"}");
                    Directory.CreateDirectory(Path.Combine(stDir, "data"));
                    string stationsJsonPath = Path.Combine(RepoRoot(), "src", "EcoStations", "data", "stations.json");
                    File.Copy(stationsJsonPath, Path.Combine(stDir, "data", "stations.json"));
                    string citDir = h.PrepareDirectory("EcoCitations", "{\"enabled\":true,\"quickKey\":\"F8\",\"corp\":\"CNP\",\"stationId\":\"lspd-mission-row\"}");

                    EcoCitationsResource citations = new EcoCitationsResource();
                    h.Load(citations, citDir);
                    EcoStationsResource stations = new EcoStationsResource();
                    h.Load(stations, stDir);

                    // Stand at Mission Row entrance (441.2, -982.8, 30.69)
                    bridge.Inner.WorldState.PlayerPosition = new EcoVector3(441.2, -982.8, 30.69);
                    bridge.Inner.PressKey(EcoKey.F6);
                    stations.OnTick();
                    WaitUntilMenu(bridge);
                    Assert.False(string.IsNullOrWhiteSpace(bridge.Inner.LastHudText));

                    // Enter Unified Hub from entrance, navigate to Armory (must NOT be blocked by StillNear!) and equip UPR loadout.
                    bridge.LastMenuSelected("open:hub");
                    Thread.Sleep(50);
                    WaitUntilMenu(bridge);
                    Assert.Contains(bridge.LastMenuItems, i => i.Id == "open:armory");

                    bridge.LastMenuSelected("open:armory");
                    Thread.Sleep(50);
                    WaitUntilMenu(bridge);
                    Assert.Contains(bridge.LastMenuItems, i => i.Id == "armory_load:upr");

                    bridge.LastMenuSelected("armory_load:upr");
                    Assert.Contains("LSPD:upr", bridge.ArmoryEquipped);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM station_armory_log WHERE loadout_id='upr'"));

                    // Navigate back to entrance ODAC inside hub and process a citizen desk walk-in -> EcoCitations creates ACT- HTML!
                    bridge.LastMenuSelected("open:entrance");
                    Thread.Sleep(50);
                    WaitUntilMenu(bridge);
                    bridge.LastMenuSelected("citizen_desk");
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM official_documents WHERE entity_type='acta'"));

                    // Open garage via hub and run full workshop -> station_fleet_log + WorkshopCalls!
                    bridge.LastMenuSelected("open:garage");
                    Thread.Sleep(50);
                    WaitUntilMenu(bridge);
                    bridge.LastMenuSelected("workshop:full");
                    Assert.Contains("R=True,W=True,F=True,T=-1", bridge.WorkshopCalls);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM station_fleet_log WHERE action='workshop_full'"));

                    // Walk far away -> EcoStations HUD clears immediately on next scan tick!
                    bridge.CloseStationMenu();
                    bridge.Inner.WorldState.PlayerPosition = new EcoVector3(100.0, 100.0, 30.0);
                    Thread.Sleep(110);
                    stations.OnTick();
                    Assert.Equal(string.Empty, bridge.Inner.LastHudText);
                }
            }
            finally { LspdfrBridge.Uninstall(bridge); }
        }
    }
}
