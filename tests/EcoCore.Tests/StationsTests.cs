using System.Collections.Generic;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoCareer;
using EcoCore.Resources.EcoStations;
using Xunit;

namespace EcoCore.Tests
{
    public class EcoStationsTests
    {
        [Fact]
        public void Stations_ValidatesPoints_AndDutyPointTogglesCareerShift()
        {
            Assert.False(EcoStationsResource.IsValidPoint(double.NaN, 0, 0));
            Assert.False(EcoStationsResource.IsValidPoint(0, 0, 0));
            Assert.False(EcoStationsResource.IsValidPoint(99999, -982, 30));
            Assert.True(EcoStationsResource.IsValidPoint(434.7, -982.0, 30.8));

            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string careerDir = h.PrepareDirectory("EcoCareer",
                        "{\"enabled\":true,\"officerId\":\"1-ADAM-12\",\"officerName\":\"\",\"startingRank\":\"Cadete\",\"shiftCompletionPoints\":15,\"calloutCompletionPoints\":5,\"fatiguePerMinute\":15,\"quickKey\":\"F11\",\"vehicleId\":\"patrol-1\",\"vehicleModel\":\"police\",\"fuel\":100,\"damage\":0,\"weapon\":\"Combat Pistol\",\"ammo\":45}");
                    string stationsDir = h.PrepareDirectory("EcoStations", "{\"enabled\":true,\"quickKey\":\"F7\",\"defaultRadius\":2.5}");
                    List<StationInteractionEvent> events = new List<StationInteractionEvent>();
                    h.Bus.Subscribe<StationInteractionEvent>(delegate(StationInteractionEvent e) { events.Add(e); });

                    EcoCareerResource career = new EcoCareerResource();
                    h.Load(career, careerDir);
                    EcoStationsResource stations = new EcoStationsResource();
                    h.Load(stations, stationsDir);
                    Assert.Equal(6, stations.StationCount);
                    Assert.False(career.ShiftActive);

                    bridge.WorldState.PlayerPosition = new EcoVector3(-1632.1453, -1015.5528, 13.1259);
                    bridge.PressKey(EcoKey.F7);
                    stations.OnTick();

                    Assert.Single(events);
                    Assert.Equal("lspd-del-perro", events[0].StationId);
                    Assert.Equal("duty", events[0].PointType);
                    Assert.True(career.ShiftActive);
                    EcoRow row = h.Db.QuerySingle("SELECT COUNT(*) AS total FROM station_interactions");
                    Assert.Equal(1, row.GetInt("total"));

                    Thread.Sleep(1100);
                    bridge.PressKey(EcoKey.F7);
                    stations.OnTick();
                    Assert.False(career.ShiftActive);
                }
            }
            finally
            {
                LspdfrBridge.Uninstall(bridge);
            }
        }
    }
}
