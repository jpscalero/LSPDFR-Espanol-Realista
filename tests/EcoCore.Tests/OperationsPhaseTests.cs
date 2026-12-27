using System;
using System.Collections.Generic;
using EcoCore.API;
using Xunit;

namespace EcoCore.Tests
{
    public class CommsDirectorPhaseTests
    {
        [Fact]
        public void Director_RejectsPhrasesThatContradictReality()
        {
            EcoCommsDirector d = new EcoCommsDirector();
            CommsContext far = new CommsContext { DistanceMeters = 80, PedIsDead = false, HasAmbulanceEnRoute = true, MultipleCasualties = false };
            Assert.Equal(string.Empty, d.Compose("police", 1, "arrive", "", far));
            Assert.Equal(string.Empty, d.Compose("forensics", 1, "forensics", "", far));
            Assert.Equal(string.Empty, d.Compose("ems", 1, "ambulance", "", far));
            Assert.Equal(string.Empty, d.Compose("ems", 1, "deceased", "", far));
            far.MultipleCasualties = true;
            Assert.NotEqual(string.Empty, d.Compose("ems", 1, "ambulance", "dos heridos", far));
            Assert.NotEqual(string.Empty, d.Compose("forensics", 1, "deceased", "varón de 40 años", new CommsContext { PedIsDead = true, DistanceMeters = 5 }));
        }

        [Fact]
        public void Director_UsesSlotsIncidentAndLruEight()
        {
            EcoCommsDirector d = new EcoCommsDirector();
            CommsContext ok = new CommsContext { DistanceMeters = 5, PedIsDead = true, HasAmbulanceEnRoute = false };
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < 8; i++)
            {
                string phrase = d.Compose("police", 12, "clear", "sin novedad", ok);
                Assert.Contains("Zeta-12", phrase);
                Assert.Contains("servicio controlado", phrase);
                Assert.True(seen.Add(phrase), "duplicate before LRU=8: " + phrase);
            }
            Assert.Equal(8, d.RecentCount("police", "clear"));
            string dispatch = d.Compose("ems", 7, "dispatch", "accidente grave", ok);
            Assert.Contains("SVA-7", dispatch);
            Assert.Contains("112", dispatch);
            Assert.Contains("Bomba-3", d.Compose("fire", 3, "fire", "", ok));
        }
    }

    public class EmergencyDispatchPhaseTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Dispatch_FsmWatchdogAndCleanup()
        {
            EcoEmergencyDispatchCore core = new EcoEmergencyDispatchCore();
            EmergencyIncident inc = core.Request(EmergencyService.Ems);
            Assert.Equal(EmergencyState.Requested, inc.State);
            string error;
            Assert.True(core.Dispatch(inc.Id, "SVA-01", T0, out error));
            Assert.Equal(EmergencyState.Dispatched, core.Get(inc.Id).State);
            Assert.Equal(1, core.UsedVehicles);
            Assert.Equal(2, core.UsedPeds);
            // Starts moving: Dispatched -> EnRoute.
            Assert.Equal("none", core.Watchdog(inc.Id, 10, 200, T0.AddSeconds(2)));
            Assert.Equal(EmergencyState.EnRoute, core.Get(inc.Id).State);
            Assert.Equal("none", core.Watchdog(inc.Id, 10, 200, T0.AddSeconds(5)));
            Assert.Equal("none", core.Watchdog(inc.Id, 0, 200, T0.AddSeconds(11))); // stall starts now
            Assert.Equal("reroute", core.Watchdog(inc.Id, 0, 200, T0.AddSeconds(21)));
            Assert.True(core.Get(inc.Id).RerouteRequested);
            Assert.Equal("relocate", core.Watchdog(inc.Id, 0, 200, T0.AddSeconds(46)));
            Assert.True(core.Get(inc.Id).RelocateRequested);
            Assert.Equal("arrived", core.Watchdog(inc.Id, 5, 20, T0.AddSeconds(50)));
            Assert.Equal(EmergencyState.Arrived, core.Get(inc.Id).State);
            // Stopped in Arrived/Working must NOT trigger reroute/relocate (A-03).
            Assert.Equal("none", core.Watchdog(inc.Id, 0, 20, T0.AddSeconds(80)));
            EmptyFlags(core.Get(inc.Id));
            Assert.True(core.MarkWorking(inc.Id));
            Assert.Equal("none", core.Watchdog(inc.Id, 0, 20, T0.AddSeconds(100)));
            EmptyFlags(core.Get(inc.Id));
            Assert.True(core.MarkDeparting(inc.Id, T0.AddSeconds(101)));
            Assert.Equal("none", core.Watchdog(inc.Id, 0, 20, T0.AddSeconds(105)));
            Assert.Equal("depart_timeout", core.Watchdog(inc.Id, 0, 20, T0.AddSeconds(192)));
            Assert.Equal(EmergencyState.Failed, core.Get(inc.Id).State);
            Assert.Equal(0, core.UsedVehicles);
            Assert.Equal(0, core.UsedPeds);
            Assert.Equal(0, core.ActiveCount);
            Assert.Equal(1, core.HistoryCount);
        }

        private static void EmptyFlags(EmergencyIncident i)
        {
            Assert.False(i.RerouteRequested);
            Assert.False(i.RelocateRequested);
        }

        [Fact]
        public void Dispatch_TimeoutFailsAndReleases_AndGlobalLimits()
        {
            EcoEmergencyDispatchCore core = new EcoEmergencyDispatchCore();
            string error;
            List<EmergencyIncident> list = new List<EmergencyIncident>();
            for (int i = 0; i < 6; i++)
            {
                EmergencyIncident inc = core.Request(EmergencyService.Police);
                Assert.True(core.Dispatch(inc.Id, "Zeta-" + i, T0, out error));
                Assert.Equal("none", core.Watchdog(inc.Id, 10, 500, T0.AddSeconds(1)));
                list.Add(inc);
            }
            EmergencyIncident extra = core.Request(EmergencyService.Police);
            Assert.False(core.Dispatch(extra.Id, "Zeta-99", T0, out error));
            Assert.Contains("límite", error);
            Assert.Equal("none", core.Watchdog(list[0].Id, 10, 500, T0.AddSeconds(119)));
            Assert.Equal("timeout", core.Watchdog(list[0].Id, 10, 500, T0.AddSeconds(121)));
            Assert.Equal(EmergencyState.Failed, core.Get(list[0].Id).State);
            Assert.Equal(5, core.UsedVehicles);
            Assert.True(core.Dispatch(extra.Id, "Zeta-99", T0, out error));
            Assert.False(core.Dispatch(extra.Id, "Zeta-100", T0, out error));
        }

        [Fact]
        public void Dispatch_ActiveAndHistoryStayBounded_After200Cycles()
        {
            EcoEmergencyDispatchCore core = new EcoEmergencyDispatchCore();
            string error;
            for (int i = 0; i < 200; i++)
            {
                EmergencyIncident inc = core.Request(EmergencyService.Tow);
                Assert.True(core.Dispatch(inc.Id, "Grua-" + i, T0, out error));
                Assert.True(core.Complete(inc.Id));
            }
            Assert.Equal(0, core.ActiveCount);
            Assert.Equal(EcoEmergencyDispatchCore.HistoryLimit, core.HistoryCount);
            Assert.Equal(0, core.UsedVehicles);
            Assert.Equal(0, core.UsedPeds);
            Assert.Null(core.Get(1));
        }
    }

    public class AudioSpatialPhaseTests
    {
        [Fact]
        public void Spatial3D_AttenuatesAndPansRelativeToForward()
        {
            EcoVector3 listener = new EcoVector3(0, 0, 0);
            EcoVector3 forward = new EcoVector3(0, 1, 0); // facing north (+Y)
            AudioSpatialResult front = AudioSpatial.Compute3D(new EcoVector3(0, 10, 0), listener, forward, 100f);
            AudioSpatialResult right = AudioSpatial.Compute3D(new EcoVector3(10, 0, 0), listener, forward, 100f);
            AudioSpatialResult left = AudioSpatial.Compute3D(new EcoVector3(-10, 0, 0), listener, forward, 100f);
            AudioSpatialResult far = AudioSpatial.Compute3D(new EcoVector3(0, 150, 0), listener, forward, 100f);
            Assert.True(front.Gain > 0.7f);
            Assert.Equal(0f, front.Pan, 3);
            Assert.True(right.Pan > 0.9f);
            Assert.True(left.Pan < -0.9f);
            Assert.True(right.Gain > 0f);
            Assert.Equal(front.Gain, right.Gain, 3); // same distance, only pan differs
            Assert.Equal(0f, far.Gain, 3);
            // Closer source is louder.
            AudioSpatialResult near = AudioSpatial.Compute3D(new EcoVector3(0, 5, 0), listener, forward, 100f);
            Assert.True(near.Gain > front.Gain);
        }

        [Fact]
        public void Scheduler_TickPromotesQueuedCue_AndReportsStarts()
        {
            EcoAudioScheduler s = new EcoAudioScheduler();
            DateTime now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(s.Enqueue("first", EcoAudioBus.Dispatch, 1000, 5000, now));
            Assert.True(s.Enqueue("second", EcoAudioBus.Dispatch, 1000, 5000, now));
            List<AudioCueStart> starts1 = s.Tick(now);
            Assert.Single(starts1);
            Assert.Equal("first", starts1[0].Id);
            Assert.Equal("first", s.ActiveCueId(EcoAudioBus.Dispatch));
            // Active cue expires by duration: Tick promotes queued "second" and returns it.
            List<AudioCueStart> starts2 = s.Tick(now.AddMilliseconds(1100));
            Assert.Single(starts2);
            Assert.Equal("second", starts2[0].Id);
            Assert.Equal("second", s.ActiveCueId(EcoAudioBus.Dispatch));
            Assert.Equal(0, s.QueuedCount(EcoAudioBus.Dispatch));
            // OnEnded with empty queue returns empty.
            Assert.Equal(string.Empty, s.OnEnded(EcoAudioBus.Dispatch, now.AddMilliseconds(2200)));
            Assert.False(s.IsBusActive(EcoAudioBus.Dispatch));
        }
    }
}
