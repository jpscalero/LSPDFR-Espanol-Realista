using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoStations;
using Xunit;

namespace EcoCore.Tests
{
    public class StationsAndSpanishFleetTests
    {
        private static string Root()
        {
            DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "EcoSystem.sln"))) dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("EcoSystem.sln");
            return dir.FullName;
        }

        [Fact]
        public void Stations_HaveValidCoordinatesAndRequiredServices()
        {
            object parsed = EcoJson.Parse(File.ReadAllText(Path.Combine(Root(), "src", "EcoStations", "data", "stations.json"), Encoding.UTF8));
            List<object> stations = EcoJson.AsArray(EcoJson.AsObject(parsed)["stations"]);
            Assert.Equal(6, stations.Count);
            foreach (object raw in stations)
            {
                Dictionary<string, object> station = EcoJson.AsObject(raw);
                HashSet<string> types = new HashSet<string>();
                HashSet<string> positions = new HashSet<string>();
                foreach (object rp in EcoJson.AsArray(station["points"]))
                {
                    Dictionary<string, object> p = EcoJson.AsObject(rp);
                    types.Add(EcoJson.GetString(p, "type", ""));
                    object pending;
                    if (!p.ContainsKey("x") && p.TryGetValue("needsInGameCalibration",out pending) && Equals(pending,true)) continue;
                    Assert.True(EcoStationsResource.IsValidPoint(EcoJson.GetDouble(p, "x", double.NaN),
                        EcoJson.GetDouble(p, "y", double.NaN), EcoJson.GetDouble(p, "z", double.NaN)));
                    Assert.True(positions.Add(EcoJson.GetDouble(p,"x",0)+","+EcoJson.GetDouble(p,"y",0)+","+EcoJson.GetDouble(p,"z",0)));
                    if (EcoJson.GetString(station, "id", "") == "lspd-del-perro")
                        Assert.InRange(EcoJson.GetDouble(p, "z", 0), 10d, 17d);
                }
                foreach (string type in new[] { "duty", "locker", "garage", "evidence", "interview", "cells", "ops", "office" })
                    Assert.Contains(type, types);
            }
        }

        [Fact]
        public void StationCommands_CalibrateInTemporaryDirectoryAndRequestDispatch()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string dir = h.PrepareDirectory("EcoStations", "{\"enabled\":true,\"quickKey\":\"F6\"}");
                    Directory.CreateDirectory(Path.Combine(dir, "data"));
                    string data = Path.Combine(dir, "data", "stations.json");
                    File.Copy(Path.Combine(Root(), "src", "EcoStations", "data", "stations.json"), data);
                    EcoStationsResource station = new EcoStationsResource();
                    h.Load(station, dir);
                    bridge.WorldState.PlayerPosition = new EcoVector3(460.3052, -990.7862, 30.68962);
                    h.Bus.Publish(new ConsoleCommandEvent("stations", "use duty"));
                    Assert.Contains(bridge.GameState.Notifications, n => n.Contains("eco stations calibrate lspd-mission-row"));
                    int requests = 0;
                    h.Bus.Subscribe<EmergencyServiceRequestedEvent>(delegate(EmergencyServiceRequestedEvent e) { requests++; });
                    h.Bus.Publish(new ConsoleCommandEvent("stations", "calibrate lspd-mission-row ops"));
                    h.Bus.Publish(new ConsoleCommandEvent("stations", "dispatch Fire"));
                    Assert.Equal(1, requests);
                    h.Bus.Publish(new ConsoleCommandEvent("stations", "calibrate lspd-mission-row locker"));
                    Assert.Equal(2, Directory.GetFiles(Path.Combine(dir, "data"), "stations.json.bak_*").Length);
                    Assert.Contains("\"needsInGameCalibration\": false", File.ReadAllText(data));
                }
            }
            finally { LspdfrBridge.Uninstall(bridge); }
        }

        [Fact]
        public void FleetTemplates_UseOnlyVanillaOrDeclaredSpanishModels()
        {
            HashSet<string> allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "police","police2","police3","police4","policeb","polmav","ambulance","firetruk","towtruck","towtruck2","flatbed","romero","speedo","fbi","fbi2","sheriff","sheriff2","policet","swift2","riot","pranger","crusader","barracks" };
            Dictionary<string, object> modelsJson = EcoJson.AsObject(EcoJson.Parse(File.ReadAllText(Path.Combine(Root(), "config", "agencies_es", "models.json"), Encoding.UTF8)));
            foreach (KeyValuePair<string, object> kv in modelsJson)
                foreach (object item in EcoJson.AsArray(kv.Value))
                    allowed.Add(Convert.ToString(item).Trim());

            foreach (string name in new[] { "agency", "DefaultRegions", "CustomRegions", "SpecialUnits", "duty_selection" })
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(Path.Combine(Root(), "config", "agencies_es", name + ".es.xml"));
                Assert.False(doc.FirstChild != null && doc.FirstChild.NodeType == XmlNodeType.XmlDeclaration, name + " no debe tener <?xml>.");
                foreach (XmlNode node in doc.SelectNodes("//Vehicle"))
                    Assert.True(allowed.Contains(node.InnerText.Trim()), name + ": " + node.InnerText);
            }
        }

        [Fact]
        public void RepoDefaults_EnableSpanishProfileAndMultiplayerMaps()
        {
            Dictionary<string, object> stationCfg = EcoJson.AsObject(EcoJson.Parse(
                File.ReadAllText(Path.Combine(Root(), "src", "EcoStations", "config.json"), Encoding.UTF8)));
            Assert.True(EcoJson.GetBool(stationCfg, "enableMultiplayerMaps", false));
            List<string> garage = new List<string>();
            foreach (object m in EcoJson.AsArray(stationCfg["garageModels"])) garage.Add(Convert.ToString(m));
            foreach (string req in new[] { "police", "c4stella", "police2", "police3", "police4", "policeb", "sheriff", "pathfigc", "gcbmw", "zafiradgt" })
                Assert.Contains(req, garage);

            string ini = File.ReadAllText(Path.Combine(Root(), "config", "ecocore.ini"), Encoding.UTF8);
            Assert.Contains("RegionProfile=es", ini);
        }
    }
}
