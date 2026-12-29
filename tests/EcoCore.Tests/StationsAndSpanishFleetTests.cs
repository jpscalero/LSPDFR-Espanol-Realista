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
                    Assert.True(p.ContainsKey("x") && p.ContainsKey("y") && p.ContainsKey("z"),
                        EcoJson.GetString(station, "id", "") + " tiene un punto sin coordenadas");
                    Assert.True(EcoStationsResource.IsValidPoint(EcoJson.GetDouble(p, "x", double.NaN),
                        EcoJson.GetDouble(p, "y", double.NaN), EcoJson.GetDouble(p, "z", double.NaN)));
                    Assert.False(EcoJson.GetBool(p, "needsInGameCalibration", false),
                        EcoJson.GetString(station, "id", "") + " conserva un punto pendiente de calibrar");
                    Assert.False(string.IsNullOrWhiteSpace(EcoJson.GetString(p, "coordinateSource", string.Empty)),
                        EcoJson.GetString(station, "id", "") + " sin fuente de coordenada");
                    positions.Add(EcoJson.GetDouble(p,"x",0)+","+EcoJson.GetDouble(p,"y",0)+","+EcoJson.GetDouble(p,"z",0));
                    if (EcoJson.GetString(station, "id", "") == "lspd-del-perro")
                        Assert.InRange(EcoJson.GetDouble(p, "z", 0), 10d, 17d);
                }
                // Small MLO rooms host more than one service at the same real room center;
                // exterior-only stations reuse their real facade/garage coordinates.
                Assert.True(positions.Count >= 2, EcoJson.GetString(station, "id", "") + " sin coordenadas distintas");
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
                    // All points are now calibrated: the duty interaction must not ask for calibration.
                    Assert.Contains(bridge.GameState.Notifications, n => n.Contains("Servicio actualizado."));
                    Assert.DoesNotContain(bridge.GameState.Notifications, n => n.Contains("ec stations calibrate"));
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

        private sealed class UniformMenuMockBridge : ILspdfrBridge, IEcoStationMenu
        {
            public readonly TestBridge Inner = new TestBridge();
            public readonly List<string> AppliedModels = new List<string>();
            public readonly List<bool> AppliedHeadgear = new List<bool>();
            public readonly List<StationMenuItem> LastMenuItems = new List<StationMenuItem>();
            public Action<string> LastMenuSelected;

            public ILspdfrGame Game { get { return Inner.Game; } }
            public ILspdfrWorld World { get { return Inner.World; } }
            public ILspdfrPed Ped { get { return Inner.Ped; } }
            public ILspdfrVehicle Vehicle { get { return Inner.Vehicle; } }
            public bool RegisterCallout(Type calloutType) { return Inner.RegisterCallout(calloutType); }
            public bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error) { return Inner.RequestBackup(position, responseType, unitType, out error); }
            public bool IsKeyPressed(EcoKey key) { return Inner.IsKeyPressed(key); }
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
            public bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error) { return Inner.SpawnEmergencyUnit(service, modelCandidates, spawnPos, targetPos, out handle, out error); }
            public bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid) { return Inner.GetEntityState(handle, out pos, out speedMps, out isValid); }
            public bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps) { return Inner.TaskUnitDriveTo(handle, targetPos, speedMps); }
            public bool DismissEmergencyUnit(int handle) { return Inner.DismissEmergencyUnit(handle); }
            public bool IsModelAvailable(string modelName) { return Inner.IsModelAvailable(modelName); }
            public bool IsPedDead(int handle) { return Inner.IsPedDead(handle); }

            public bool IsStationMenuOpen { get { return LastMenuSelected != null; } }
            public void OpenStationMenu(string title, string subtitle, IReadOnlyList<StationMenuItem> items, Action<string> selected)
            {
                LastMenuItems.Clear();
                if (items != null) LastMenuItems.AddRange(items);
                LastMenuSelected = selected;
            }
            public void CloseStationMenu() { LastMenuSelected = null; LastMenuItems.Clear(); }
            public bool SetStationPlayerPosition(EcoVector3 position) { Inner.WorldState.PlayerPosition = position; return true; }
            public bool SetAvailableForCalls(bool available) { return true; }
            public bool RestorePlayerCondition() { return true; }
            public bool EnterStationVehicle(int handle) { return false; }
            public bool ApplyPlayerModelUniform(string modelName, bool withHeadgear, out string error)
            {
                error = null;
                AppliedModels.Add(modelName);
                AppliedHeadgear.Add(withHeadgear);
                return true;
            }
        }

        [Fact]
        public void SpanishElsVcfs_EnablePrimarySecondaryAndWarningLights()
        {
            string dir = Path.Combine(Root(), "config", "els_es");
            string[] expected = {
                "POLICE.xml", "C4STELLA.xml", "POLICE2.xml", "POLICE3.xml", "POLICE4.xml",
                "GCBMW.xml", "sheriff.xml", "pathfigc.xml", "pathfigar.xml", "pathfiff.xml"
            };
            foreach (string name in expected)
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(Path.Combine(dir, name));
                Assert.Equal("vcfroot", doc.DocumentElement.Name);
                Assert.Equal("false", doc.SelectSingleNode("//MISC/UseSteadyBurnLights").InnerText.Trim().ToLowerInvariant());

                XmlElement prml2 = (XmlElement)doc.SelectSingleNode("//PRML/PresetPatterns/Lstg2");
                XmlElement prml3 = (XmlElement)doc.SelectSingleNode("//PRML/PresetPatterns/Lstg3");
                XmlElement secl1 = (XmlElement)doc.SelectSingleNode("//SECL/PresetPatterns/Lstg1");
                XmlElement secl3 = (XmlElement)doc.SelectSingleNode("//SECL/PresetPatterns/Lstg3");
                XmlElement wrnl3 = (XmlElement)doc.SelectSingleNode("//WRNL/PresetPatterns/Lstg3");
                Assert.Equal("true", prml2.GetAttribute("Enabled"));
                Assert.NotEqual("0", prml2.GetAttribute("Pattern"));
                Assert.Equal("true", prml3.GetAttribute("Enabled"));
                Assert.NotEqual("0", prml3.GetAttribute("Pattern"));
                Assert.Equal("true", secl1.GetAttribute("Enabled"));
                Assert.Equal("true", secl3.GetAttribute("Enabled"));
                Assert.Equal("true", wrnl3.GetAttribute("Enabled"));
                Assert.NotEqual("0", wrnl3.GetAttribute("Pattern"));

                if (name == "POLICE.xml" || name == "C4STELLA.xml" || name == "POLICE3.xml" || name == "POLICE4.xml" || name == "GCBMW.xml")
                {
                    for (int i = 1; i <= 6; i++)
                        Assert.Equal("blue", ((XmlElement)doc.SelectSingleNode("//EOVERRIDE/Extra0" + i)).GetAttribute("Color"));
                }
            }

            XmlDocument cv = new XmlDocument();
            cv.Load(Path.Combine(dir, "carvariations.meta"));
            Assert.Equal("13", cv.SelectSingleNode("//Item[modelName='policeb']/sirenSettings").Attributes["value"].Value);
            Assert.Equal("13", cv.SelectSingleNode("//Item[modelName='police2']/sirenSettings").Attributes["value"].Value);

            string vs = File.ReadAllText(Path.Combine(dir, "visualsettings.dat"), Encoding.UTF8);
            Assert.Contains("car.defaultlight.day.emissive.on", vs);
            Assert.Contains("650.00", vs);
        }

        [Fact]
        public void EcoStations_UniformMenuAndCommands_ApplySpanishPoliceModels()
        {
            string model;
            bool hat;
            string label;
            Assert.True(EcoStationsResource.TryResolveUniform("cnp", out model, out hat, out label));
            Assert.Equal("s_m_y_cop_01", model);
            Assert.False(hat);
            Assert.True(EcoStationsResource.TryResolveUniform("cnp_gorra", out model, out hat, out label));
            Assert.True(hat);
            Assert.False(EcoStationsResource.TryResolveUniform("desconocido", out model, out hat, out label));

            UniformMenuMockBridge bridge = new UniformMenuMockBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string dir = h.PrepareDirectory("EcoStations", "{\"enabled\":true,\"quickKey\":\"F6\"}");
                    Directory.CreateDirectory(Path.Combine(dir, "data"));
                    File.Copy(Path.Combine(Root(), "src", "EcoStations", "data", "stations.json"), Path.Combine(dir, "data", "stations.json"));
                    EcoStationsResource stations = new EcoStationsResource();
                    h.Load(stations, dir);

                    h.Bus.Publish(new ConsoleCommandEvent("uniform", "cnp"));
                    h.Bus.Publish(new ConsoleCommandEvent("uniform", "uip"));
                    h.Bus.Publish(new ConsoleCommandEvent("uniform", "gc"));
                    h.Bus.Publish(new ConsoleCommandEvent("stations", "uniform samur"));
                    h.Bus.Publish(new ConsoleCommandEvent("uniform", "invalido"));
                    Assert.Equal(new[] { "s_m_y_cop_01", "s_m_y_swat_01", "s_m_y_sheriff_01", "s_m_m_paramedic_01" }, bridge.AppliedModels.ToArray());
                    Assert.Equal(new[] { false, true, true, false }, bridge.AppliedHeadgear.ToArray());
                    Assert.Contains(bridge.Inner.GameState.Notifications, n => n.Contains("Uso: eco uniform"));

                    object parsed = EcoJson.Parse(File.ReadAllText(Path.Combine(Root(), "src", "EcoStations", "data", "stations.json"), Encoding.UTF8));
                    Dictionary<string, object> delPerroDuty = null;
                    foreach (object st in EcoJson.AsArray(EcoJson.AsObject(parsed)["stations"]))
                    {
                        Dictionary<string, object> sd = EcoJson.AsObject(st);
                        if (EcoJson.GetString(sd, "id", "") != "lspd-del-perro") continue;
                        foreach (object pt in EcoJson.AsArray(sd["points"]))
                        {
                            Dictionary<string, object> pd = EcoJson.AsObject(pt);
                            if (EcoJson.GetString(pd, "type", "") == "duty") { delPerroDuty = pd; break; }
                        }
                    }
                    Assert.NotNull(delPerroDuty);
                    bridge.Inner.WorldState.PlayerPosition = new EcoVector3(
                        EcoJson.GetDouble(delPerroDuty, "x", 0),
                        EcoJson.GetDouble(delPerroDuty, "y", 0),
                        EcoJson.GetDouble(delPerroDuty, "z", 0));
                    bridge.Inner.PressKey(EcoKey.F6);
                    stations.OnTick();

                    DateTime deadline = DateTime.UtcNow.AddSeconds(2);
                    while (bridge.LastMenuSelected == null && DateTime.UtcNow < deadline)
                        System.Threading.Thread.Sleep(20);
                    Assert.NotNull(bridge.LastMenuSelected);
                    Assert.Contains(bridge.LastMenuItems, item => item.Id == "uniform:cnp_gorra");
                    bridge.LastMenuSelected("uniform:cnp_gorra");
                    Assert.Equal(5, bridge.AppliedModels.Count);
                    Assert.Equal("s_m_y_cop_01", bridge.AppliedModels[4]);
                    Assert.True(bridge.AppliedHeadgear[4]);
                }
            }
            finally { LspdfrBridge.Uninstall(bridge); }
        }

        [Fact]
        public void Stations_TextHasNoMojibake_AndInterviewRoomIsReal()
        {
            string text = File.ReadAllText(Path.Combine(Root(), "src", "EcoStations", "data", "stations.json"), Encoding.UTF8);
            Assert.DoesNotContain("Ã", text);
            Assert.DoesNotContain("Â", text);
            Assert.Contains("Comisaría", text);
            Assert.DoesNotContain("PH_EXTSTRS_ROOM004", text);
            Assert.Contains("PH_CORRIDOR03_ROOM", text);
            object parsed = EcoJson.Parse(text);
            object mrpd = null;
            foreach (object st in EcoJson.AsArray(EcoJson.AsObject(parsed)["stations"]))
            {
                Dictionary<string, object> sd = EcoJson.AsObject(st);
                if (EcoJson.GetString(sd, "id", "") == "lspd-mission-row") { mrpd = sd; break; }
            }
            Assert.NotNull(mrpd);
            Dictionary<string, object> interview = null;
            foreach (object pt in EcoJson.AsArray(EcoJson.AsObject(mrpd)["points"]))
            {
                Dictionary<string, object> pd = EcoJson.AsObject(pt);
                if (EcoJson.GetString(pd, "type", "") == "interview") { interview = pd; break; }
            }
            Assert.NotNull(interview);
            Assert.True(EcoJson.GetDouble(interview, "x", 0) > 440 && EcoJson.GetDouble(interview, "x", 0) < 442);
            Assert.True(EcoJson.GetDouble(interview, "z", 0) > 30.5 && EcoJson.GetDouble(interview, "z", 0) < 32.5);
            Assert.False(EcoJson.GetBool(interview, "needsInGameCalibration", false));
            Assert.DoesNotContain("\"needsInGameCalibration\": true", text);
            Assert.DoesNotContain("pending in-game calibration", text);
        }

        [Fact]
        public void EcoStations_FreemodeUniforms_ResolveMaleAndFemaleModels()
        {
            string model;
            bool hat;
            string label;
            Assert.True(EcoStationsResource.TryResolveUniform("freemode_m", out model, out hat, out label));
            Assert.Equal("mp_m_freemode_01", model);
            Assert.False(hat);
            Assert.True(EcoStationsResource.TryResolveUniform("freemode_f", out model, out hat, out label));
            Assert.Equal("mp_f_freemode_01", model);
            Assert.False(hat);
            Assert.True(EcoStationsResource.TryResolveUniform("eup", out model, out hat, out label));
            Assert.Equal("mp_m_freemode_01", model);
        }
    }
}
