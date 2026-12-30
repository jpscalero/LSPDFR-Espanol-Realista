using System;
using EcoCore.API;
using EcoCore.Resources.EcoAmbientAI;
using Xunit;

namespace EcoCore.Tests
{
    public sealed class AmbientAITests
    {
        [Theory]
        [InlineData("DOWNT", "CNP")]
        [InlineData("DELPE", "PL")]
        [InlineData("SANDY", "GC")]
        [InlineData("PALETO", "GC")]
        [InlineData("LOSPUER", "GC")]
        [InlineData("VESP", "PL")]
        [InlineData("DESCONOCIDA", "CNP")]
        public void ZoneResolver_MapsSpanishAgencies(string zone, string expected)
        {
            Assert.Equal(expected, AmbientZoneResolver.AgencyForZone(zone));
        }

        [Fact]
        public void ZoneResolver_ModelsAndServiceCodes()
        {
            Assert.Equal("091", AmbientZoneResolver.ServiceCode("CNP"));
            Assert.Equal("092", AmbientZoneResolver.ServiceCode("PL"));
            Assert.Equal("062", AmbientZoneResolver.ServiceCode("GC"));
            Assert.Contains("police", AmbientZoneResolver.ModelsFor("CNP"));
            Assert.Contains("police2", AmbientZoneResolver.ModelsFor("PL"));
            Assert.Contains("sheriff", AmbientZoneResolver.ModelsFor("GC"));
            Assert.Contains("pathfigc", AmbientZoneResolver.ModelsFor("GC"));
        }

        [Fact]
        public void Coordinator_FullLifecycleFlow()
        {
            AmbientCoordinator c = new AmbientCoordinator(new AmbientSettings(), 1);
            DateTime t0 = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
            AmbientIncident inc = c.Start(AmbientScenario.StreetBrawlES, "DOWNT", new EcoVector3(1, 2, 3), t0);
            Assert.NotNull(inc);
            Assert.Equal("CNP", inc.Agency);
            Assert.True(c.Advance(inc.Id, AmbientStage.Dispatched, t0));
            Assert.False(c.Advance(inc.Id, AmbientStage.Completed, t0));
            Assert.True(c.Advance(inc.Id, AmbientStage.EnRoute, t0));
            Assert.True(c.Advance(inc.Id, AmbientStage.OnScene, t0));
            Assert.True(c.Advance(inc.Id, AmbientStage.Escalated, t0));
            Assert.True(c.Advance(inc.Id, AmbientStage.Resolving, t0));
            Assert.True(c.Advance(inc.Id, AmbientStage.Clearing, t0));
            Assert.True(c.Finish(inc.Id, AmbientStage.Completed, t0));
            Assert.Equal(0, c.ActiveCount);
        }

        [Fact]
        public void Coordinator_RespectsLimitsAndReleaseImmediately()
        {
            AmbientCoordinator c = new AmbientCoordinator(new AmbientSettings { MaxActiveIncidents = 2, MaxStandingUnits = 2 }, 2);
            DateTime t0 = DateTime.UtcNow;
            Assert.NotNull(c.Start(AmbientScenario.FalseAlarmES, "DELPE", new EcoVector3(), t0));
            Assert.NotNull(c.Start(AmbientScenario.ArrestWarrantES, "SANDY", new EcoVector3(), t0));
            Assert.Null(c.Start(AmbientScenario.CitizenAssistES, "DOWNT", new EcoVector3(), t0));
            Assert.Equal(2, c.ActiveCount);
            Assert.True(c.ReleaseImmediately(1));
            Assert.Equal(1, c.ActiveCount);
            Assert.Equal(1, c.TryStanding());
            Assert.Equal(2, c.TryStanding());
            Assert.Equal(-1, c.TryStanding());
            Assert.Equal(2, c.StandingCount);
        }

        [Fact]
        public void Coordinator_RejectedQueueAndInterval()
        {
            AmbientCoordinator c = new AmbientCoordinator(new AmbientSettings { MinIntervalSeconds = 60, MaxIntervalSeconds = 60 }, 3);
            DateTime t0 = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
            c.EnqueueRejected("PALETO", new EcoVector3(10, 20, 30));
            Assert.Equal(1, c.PendingRejectedCount);
            Assert.True(c.TryStartNextAmbient(AmbientScenario.TrafficAccidentES, "DOWNT", new EcoVector3(), t0));
            string zone; EcoVector3 target;
            Assert.True(c.TryDequeueRejected(out zone, out target));
            Assert.Equal("PALETO", zone);
            Assert.False(c.TryStartNextAmbient(AmbientScenario.FalseAlarmES, "DOWNT", new EcoVector3(), t0.AddSeconds(30)));
            Assert.Equal(1, c.ActiveCount);
        }

        [Fact]
        public void Coordinator_AttachAndAbort()
        {
            AmbientCoordinator c = new AmbientCoordinator(new AmbientSettings(), 4);
            DateTime t0 = DateTime.UtcNow;
            AmbientIncident inc = c.Start(AmbientScenario.ArmedDisturbanceES, "DELBE", new EcoVector3(), t0);
            Assert.True(c.TryAttach(inc.Id));
            Assert.True(inc.PlayerAttached);
            Assert.True(c.AbortAll());
            Assert.Equal(0, c.ActiveCount);
        }

        [Fact]
        public void Scenarios_HaveTwelveEntriesAndSpanishNames()
        {
            Assert.Equal(12, AmbientScenarios.All.Length);
            Assert.Equal("Identificación y orden de detención", AmbientScenarios.DisplayName(AmbientScenario.ArrestWarrantES));
            Assert.Equal("Altercado grave con posible huida", AmbientScenarios.DisplayName(AmbientScenario.ArmedDisturbanceES));
            Assert.Equal("Control de velocidad cinemómetro (ATGC)", AmbientScenarios.DisplayName(AmbientScenario.RadSpeedTrapAtgc));
        }
    }
}
