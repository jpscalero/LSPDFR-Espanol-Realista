using System;
using System.IO;
using System.Linq;
using EcoCore;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoAmbientAI;
using EcoCore.Resources.EcoCitations;
using EcoCore.Resources.EcoComms;
using EcoCore.Resources.EcoRecords;
using EcoCore.Resources.EcoStations;
using Xunit;

namespace EcoCore.Tests
{
    public sealed class UpgradesV6Tests
    {
        [Fact]
        public void Catalog_DgtLedgerAndViews_PersistCleanly()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    EcoRecordsResource rec = new EcoRecordsResource();
                    h.Load(rec, h.PrepareDirectory("EcoRecords", "{\"enabled\":true}"));
                    EcoCitationsResource cit = new EcoCitationsResource();
                    h.Load(cit, h.PrepareDirectory("EcoCitations", "{\"enabled\":true}"));

                    string num = cit.IssueCitation("Carlos Ruiz", "12345678Z", 500d, "Alcoholemia", "Gran Vía", null, 6, true);
                    Assert.StartsWith("BD-", num);
                    long hist = h.Db.Scalar<long>("SELECT COUNT(*) FROM dgt_points_history");
                    Assert.Equal(1L, hist);
                    long views = h.Db.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='view' AND name IN ('v_active_police_cases','v_revoked_drivers')");
                    Assert.Equal(2L, views);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void AmbientZoneResolver_CoversCityRuralAndAtgcHighways()
        {
            Assert.Equal("CNP", AmbientZoneResolver.AgencyForZone("DOWNT"));
            Assert.Equal("PL", AmbientZoneResolver.AgencyForZone("DELPE"));
            Assert.Equal("GC", AmbientZoneResolver.AgencyForZone("PALETO"));
            Assert.Equal("ATGC", AmbientZoneResolver.AgencyForZone("SENORA"));
            Assert.Equal("ATGC", AmbientZoneResolver.AgencyForZone("PALHIGH"));
            Assert.Contains("cnpleon", AmbientZoneResolver.ModelsFor("CNP"));
            Assert.Contains("pmmc4", AmbientZoneResolver.ModelsFor("PL"));
            Assert.Contains("sheriff2", AmbientZoneResolver.ModelsFor("GC"));
            Assert.Contains("atgcleon", AmbientZoneResolver.ModelsFor("ATGC"));
            Assert.Equal("062", AmbientZoneResolver.ServiceCode("ATGC"));
        }

        [Fact]
        public void EcoComms_CreatesRadioDialogueLogTableAndIndexes()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    EcoCommsResource comms = new EcoCommsResource();
                    h.Load(comms, h.PrepareDirectory("EcoComms", "{\"enabled\":true,\"dynamicTtsEnabled\":false}"));
                    long tbl = h.Db.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='radio_dialogue_log'");
                    Assert.Equal(1L, tbl);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void SpanishStationCatalog_SelectsJurisdictionVehiclesAndOutfits()
        {
            Assert.Equal("sheriff", StationSpanishCatalog.PickParkedVehicle("bcso-paleto", "LSSD", 0));
            Assert.Equal("police2", StationSpanishCatalog.PickParkedVehicle("dppd-del-perro", "LSPD", 0));
            Assert.Equal("police", StationSpanishCatalog.PickParkedVehicle("lspd-mission-row", "LSPD", 0));
            Assert.True(StationSpanishCatalog.AllOutfits().Count() >= 9);
            EcoOutfitSpec spec;
            Assert.True(StationSpanishCatalog.TryGetOutfit("eup_gc_atgc_m", out spec));
            Assert.Equal("mp_m_freemode_01", spec.ModelName);
        }

        [Fact]
        public void NewRealismEvents_ConstructWithCleanDefaults()
        {
            var r = new RadioDialogueTurnEvent(12L, 2, "central", "Sala 091", "dispatch_112", "Recibido Zeta 104.", 1800);
            Assert.Equal("comms.dialogueTurn", r.EventName);
            var d = new DgtPointsChangedEvent("12345678Z", "Luis", 6, 0, -6, true, "BD-2026-0001");
            Assert.True(d.RevokedNow);
            var imp = new VehicleImpoundRequestedEvent("4821KLM", "c4stella", "SOA", "BD-1", new EcoVector3(1, 2, 3), "CNP");
            Assert.Equal("4821KLM", imp.Plate);
            var amb = new AmbientIncidentStateChangedEvent(5L, "RadSpeedTrapAtgc", "ATGC", "SENORA", "EnRoute", "atgcleon", false, false);
            Assert.Equal("ATGC", amb.Agency);
        }
    }
}
