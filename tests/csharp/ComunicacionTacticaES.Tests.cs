using System;
using System.IO;
using System.Text.RegularExpressions;
using LSPD_First_Response.Engine.Scripting;
using LSPD_First_Response.Mod.API;
using Rage;

namespace ComunicacionTacticaES.Tests
{
    internal static class Program
    {
        private static int _passed = 0;

        private static void AssertTrue(bool cond, string msg)
        {
            if (!cond)
            {
                throw new InvalidOperationException("ASSERT FAILED: " + msg);
            }
            _passed++;
        }

        private static void AssertEqual(string actual, string expected, string msg)
        {
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "ASSERT EQUAL FAILED (" + msg + "): esperado='" + expected + "', actual='" + actual + "'");
            }
            _passed++;
        }

        private static void TestConfig()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                TacticalConfig def = TacticalConfig.Load(Path.Combine(tmp, "missing.ini"));
                AssertEqual(def.PlayerCallsign, "1-Lincoln-18", "default callsign");
                AssertTrue(def.EnablePursuitTelemetry && def.EnableEmsFireComms, "default flags");
                AssertTrue(Math.Abs(def.MasterVolume - 0.88f) < 0.001f, "default volume");

                string iniPath = Path.Combine(tmp, "custom.ini");
                File.WriteAllText(iniPath,
                    "[General]\r\nPlayerCallsign=2-Adam-12\r\n" +
                    "[Features]\r\nEnableAmbientChatter=False\r\n" +
                    "[Audio]\r\nMasterVolume=9.5\r\nEnableRadioSubtitles=False\r\n" +
                    "[Ambient]\r\nMinIntervalSeconds=10\r\nMaxIntervalSeconds=12\r\n" +
                    "[EmsFire]\r\nScanDistanceMeters=900\r\n");

                TacticalConfig cfg = TacticalConfig.Load(iniPath);
                AssertEqual(cfg.PlayerCallsign, "2-Adam-12", "custom callsign");
                AssertTrue(!cfg.EnableAmbientChatter && !cfg.EnableRadioSubtitles, "disabled flags");
                AssertTrue(Math.Abs(cfg.MasterVolume - 1.0f) < 0.001f, "clamped max volume");
                AssertTrue(cfg.AmbientMinSeconds == 30 && cfg.AmbientMaxSeconds == 45, "clamped ambient window");
                AssertTrue(cfg.EmsFireScanDistance == 600, "clamped max scan distance");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestNormalizeKeyAndRegressions()
        {
            AssertEqual(LocationResolver.NormalizeKey("Power Street"), LocationResolver.NormalizeKey("POWER_STREET"), "ERR-01 Street");
            AssertEqual(LocationResolver.NormalizeKey("Elgin Avenue"), LocationResolver.NormalizeKey("ELGIN_AVENUE"), "ERR-01 Avenue");
            AssertEqual(LocationResolver.NormalizeKey("North Rockford Drive"), LocationResolver.NormalizeKey("NORTH_ROCKFORD_DRIVE"), "ERR-01 Drive");
            AssertEqual(LocationResolver.NormalizeKey("Century Boulevard"), LocationResolver.NormalizeKey("CENTURY_BLVD"), "ERR-01 Blvd");
            AssertEqual(LocationResolver.NormalizeKey("Dutch Thompson Street"), LocationResolver.NormalizeKey("DUTCH_THOMPSON_ST"), "ERR-02 ST stem");
            AssertEqual(LocationResolver.NormalizeKey("Adam's Apple Boulevard"), "ADAMSAPPLEBOULEVARD", "Apostrophe does not expand S->SOUTH");
            AssertEqual(LocationResolver.NormalizeKey("Route 68"), LocationResolver.NormalizeKey("ROUTE_68"), "ERR-02 Route 68");
            AssertEqual(LocationResolver.NormalizeKey("Runway 1"), LocationResolver.NormalizeKey("RUNWAY_1"), "ERR-02 Runway 1");
            AssertEqual(LocationResolver.NormalizeKey("Bolingbroke Penitentiary"), LocationResolver.NormalizeKey("BOLLINGBROKE_PENITENTIARY"), "Spelling alias Bolingbroke");
            AssertEqual(LocationResolver.NormalizeKey("Mount Chiliad"), LocationResolver.NormalizeKey("MOUNT_CHILLIAD"), "Spelling alias Chiliad");
            AssertEqual(LocationResolver.NormalizeKey("Grand Senora Desert"), LocationResolver.NormalizeKey("GRANDE_SENORA_DESERT"), "Spelling alias Grand");
            AssertEqual(LocationResolver.NormalizeKey("Procopio Beach"), LocationResolver.NormalizeKey("PORCOPIO_BEACH"), "Spelling alias Procopio");
        }

        private static void TestFormatsAndZones()
        {
            AssertEqual(LocationResolver.FormatStreetES("Vinewood Boulevard"), "Bulevar Vinewood", "Format Blvd");
            AssertEqual(LocationResolver.FormatStreetES("North Rockford Drive"), "Paseo North Rockford", "Format Drive");
            AssertEqual(LocationResolver.FormatStreetES("Route 68"), "Ruta 68", "ERR-03 Format Route 68");
            AssertEqual(LocationResolver.FormatStreetES("Runway 1"), "Pista 1", "ERR-03 Format Runway 1");
            AssertEqual(LocationResolver.TranslateZoneES("GWC and Golfing Society"), "Club de Golf de Los Santos", "ERR-03 Golf Club");
            AssertEqual(LocationResolver.TranslateZoneES("Redwood Lights Track"), "Circuito Redwood", "ERR-03 Redwood");
            AssertEqual(LocationResolver.TranslateZoneES("East Vinewood"), "Este de Vinewood", "ERR-03 East Vinewood");
            AssertEqual(LocationResolver.HeadingToSpanish(0f), "hacia el norte", "Heading 0");
            AssertEqual(LocationResolver.HeadingToSpanish(90f), "hacia el oeste", "Heading 90 GTA West");
            AssertEqual(LocationResolver.HeadingToSpanish(180f), "hacia el sur", "Heading 180");
            AssertEqual(LocationResolver.HeadingToSpanish(270f), "hacia el este", "Heading 270 GTA East");
        }

        private static void TestScannerResolutionSyntheticAndLive()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_scan_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(tmp, "STREETS"));
            Directory.CreateDirectory(Path.Combine(tmp, "AREAS"));
            Directory.CreateDirectory(Path.Combine(tmp, "CAR_MODEL"));
            Directory.CreateDirectory(Path.Combine(tmp, "COLOUR"));
            Directory.CreateDirectory(Path.Combine(tmp, "DIRECTION"));

            try
            {
                string[] dummyFiles = new string[]
                {
                    "STREETS\\STREET_POWER_STREET.wav",
                    "STREETS\\STREET_DUTCH_THOMPSON_ST.wav",
                    "STREETS\\STREET_CENTURY_BLVD_01.wav",
                    "STREETS\\STREET_ROUTE_68.wav",
                    "STREETS\\STREET_RUNWAY_1.wav",
                    "STREETS\\STREET_ADAM'S_APPLE_BOULEVARD.wav",
                    "AREAS\\AREA_MISSION_ROW_01.wav",
                    "AREAS\\AREA_GRANDE_SENORA_DESERT_01.wav",
                    "CAR_MODEL\\0x1234ABCD.wav",
                    "COLOUR\\COLOR_RED_01.wav",
                    "DIRECTION\\DIRECTION_HEADING_NORTH_01.wav",
                    "DIRECTION\\DIRECTION_HEADING_WEST_01.wav",
                    "DIRECTION\\DIRECTION_HEADING_SOUTH_01.wav",
                    "DIRECTION\\DIRECTION_HEADING_EAST_01.wav"
                };
                for (int i = 0; i < dummyFiles.Length; i++)
                {
                    File.WriteAllBytes(Path.Combine(tmp, dummyFiles[i]), new byte[64]);
                }

                LocationResolver resolver = new LocationResolver(tmp);
                string[] queries = new string[]
                {
                    "Power Street",
                    "Dutch Thompson Street",
                    "Century Boulevard",
                    "Route 68",
                    "Runway 1",
                    "Adam's Apple Boulevard"
                };
                for (int i = 0; i < queries.Length; i++)
                {
                    World.StubStreetName = queries[i];
                    WorldZone wz = new WorldZone();
                    wz.RealAreaName = "Grand Senora Desert";
                    wz.AudioName = string.Empty;
                    Functions.StubZone = wz;

                    ResolvedLocation loc = resolver.Resolve(Vector3.Zero);
                    AssertTrue(!string.IsNullOrEmpty(loc.StreetWavPath) && File.Exists(loc.StreetWavPath),
                        "Resolved street WAV for " + queries[i]);
                    AssertTrue(!string.IsNullOrEmpty(loc.ZoneWavPath) && File.Exists(loc.ZoneWavPath),
                        "Resolved zone WAV for Grand Senora Desert");
                }

                Vehicle v = new Vehicle();
                v.Model = new Model { Hash = 0x1234ABCDu, Name = "police" };
                v.PrimaryColor = System.Drawing.Color.FromArgb(200, 25, 30);
                ResolvedVehicleAudio va = resolver.ResolveVehicle(v);
                AssertTrue(!string.IsNullOrEmpty(va.ModelWavPath), "Resolved hex model WAV");
                AssertTrue(!string.IsNullOrEmpty(va.ColorWavPath) && va.ColorNameES == "rojo", "Resolved red color WAV");

                AssertTrue(resolver.ResolveDirectionWav(0f).EndsWith("NORTH_01.wav"), "Dir 0 North");
                AssertTrue(resolver.ResolveDirectionWav(90f).EndsWith("WEST_01.wav"), "Dir 90 West");
                AssertTrue(resolver.ResolveDirectionWav(180f).EndsWith("SOUTH_01.wav"), "Dir 180 South");
                AssertTrue(resolver.ResolveDirectionWav(270f).EndsWith("EAST_01.wav"), "Dir 270 East");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }

            // Si GTA V esta instalado localmente, validar resolucion contra los 309+ WAV reales de STREETS y AREAS
            string gtaDir = Environment.GetEnvironmentVariable("GTAV_DIR");
            if (string.IsNullOrEmpty(gtaDir))
            {
                gtaDir = @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V";
            }
            string liveScanner = Path.Combine(gtaDir, "lspdfr", "audio", "scanner");
            if (Directory.Exists(Path.Combine(liveScanner, "STREETS")))
            {
                LocationResolver liveRes = new LocationResolver(liveScanner);
                string[] liveStreets = Directory.GetFiles(Path.Combine(liveScanner, "STREETS"), "*.wav");
                int missed = 0;
                for (int i = 0; i < liveStreets.Length; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(liveStreets[i]);
                    if (stem.StartsWith("STREET_", StringComparison.OrdinalIgnoreCase))
                    {
                        stem = stem.Substring(7);
                    }
                    stem = Regex.Replace(stem, @"_0\d$", string.Empty).Replace("_", " ");
                    stem = Regex.Replace(stem, @"\bAVE\b", "Avenue", RegexOptions.IgnoreCase);
                    stem = Regex.Replace(stem, @"\bBLVD\b", "Boulevard", RegexOptions.IgnoreCase);
                    stem = Regex.Replace(stem, @"\bST\b", "Street", RegexOptions.IgnoreCase);
                    stem = Regex.Replace(stem, @"\bDR\b", "Drive", RegexOptions.IgnoreCase);
                    stem = Regex.Replace(stem, @"\bFWY\b", "Freeway", RegexOptions.IgnoreCase);
                    stem = Regex.Replace(stem, @"\bHWY\b", "Highway", RegexOptions.IgnoreCase);
                    World.StubStreetName = stem;
                    Functions.StubZone = null;
                    if (string.IsNullOrEmpty(liveRes.Resolve(Vector3.Zero).StreetWavPath))
                    {
                        missed++;
                    }
                }
                AssertTrue(missed == 0, "Zero misses against all " + liveStreets.Length + " live GTA V STREETS WAVs (missed=" + missed + ")");
            }
        }

        private static void TestTransmissionNullGuardsAndQueue()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_tx_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string[] clips = new string[]
                {
                    "TS_UNIT_INIT_01.wav", "TS_UNIT_INIT_02.wav", "TS_UNIT_INIT_03.wav",
                    "TS_DISP_ACK_01.wav", "TS_DISP_ACK_02.wav",
                    "PUR_START_UNIT_01.wav", "PUR_START_UNIT_02.wav", "PUR_START_DISP_01.wav",
                    "PUR_BACKUP_JOIN_01.wav", "PUR_BACKUP_JOIN_02.wav", "PUR_BACKUP_JOIN_03.wav",
                    "PUR_BAILOUT_UNIT_01.wav", "PUR_BAILOUT_BACKUP_01.wav",
                    "PUR_VISLOST_UNIT_01.wav",
                    "GUN_1033_UNIT_01.wav", "GUN_1033_UNIT_02.wav", "GUN_1033_BACKUP_01.wav",
                    "EMS_DISP_01.wav", "EMS_DISP_02.wav", "EMS_ENROUTE_01.wav", "EMS_ENROUTE_02.wav",
                    "FIRE_PROACTIVE_01.wav", "FIRE_DISP_01.wav", "FIRE_DISP_02.wav",
                    "FIRE_REQ_UNIT_01.wav", "FIRE_REQ_UNIT_02.wav", "FIRE_ENROUTE_01.wav", "FIRE_ENROUTE_02.wav",
                    "TS_PLATE_QUERY_UNIT_01.wav", "TS_PLATE_QUERY_UNIT_02.wav",
                    "TS_PLATE_RESP_DISP_01.wav", "TS_PLATE_RESP_DISP_02.wav", "TS_PLATE_RESP_DISP_03.wav",
                    "TS_PLATE_STOLEN_FULL.wav"
                };
                for (int i = 0; i < clips.Length; i++)
                {
                    File.WriteAllBytes(Path.Combine(tmp, clips[i]), new byte[32]);
                }

                TacticalConfig cfg = new TacticalConfig();
                TransmissionLibrary lib = new TransmissionLibrary(tmp);

                // Ninguno debe lanzar NullReferenceException con loc == null (ERR-04)
                AssertTrue(lib.BuildTrafficStopStart(cfg, null).Segments.Count >= 1, "TS null loc");
                AssertTrue(lib.BuildPursuitStart(cfg, null).Segments.Count >= 2, "PursuitStart null loc");
                AssertTrue(lib.BuildPursuitBailout(cfg, null).Segments.Count >= 2, "Bailout null loc");
                AssertTrue(lib.BuildPursuitVisualLost(cfg, null, null, "al norte").Segments.Count >= 1, "VisualLost null loc");
                AssertTrue(lib.BuildGunfire1033Alert(cfg, null).Segments.Count >= 2, "1033 null loc");
                AssertTrue(lib.BuildEmsDispatched(null).Segments.Count >= 2, "EMS null loc");
                AssertTrue(lib.BuildFireProactiveRequest(cfg, null).Segments.Count >= 2, "Fire proactive null loc");
                AssertTrue(lib.BuildFireDispatched(true, cfg, null).Segments.Count >= 3, "Fire disp null loc");
                AssertTrue(lib.BuildVehicleLookupResult(cfg, null, true).Segments.Count >= 2, "Vehicle stolen null info");

                AudioQueueManager q = new AudioQueueManager(
                    delegate { return false; },
                    delegate { return true; },
                    delegate { return cfg.MasterVolume; });
                for (int i = 0; i < 8; i++)
                {
                    RadioTransmission low = new RadioTransmission(RadioPriority.Low, 60);
                    low.Add(Path.Combine(tmp, "TS_UNIT_INIT_01.wav"), "low", 0, 1.0f);
                    q.Enqueue(low);
                }
                AssertTrue(q.HasPendingOrPlaying, "Queue active");
                RadioTransmission crit = new RadioTransmission(RadioPriority.Critical, 60);
                crit.Add(Path.Combine(tmp, "GUN_1033_UNIT_01.wav"), "crit", 0, 1.0f);
                q.Enqueue(crit);
                q.Dispose();
                AssertTrue(!q.HasPendingOrPlaying, "Queue disposed cleanly");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        public static int Main(string[] args)
        {
            TestConfig();
            TestNormalizeKeyAndRegressions();
            TestFormatsAndZones();
            TestScannerResolutionSyntheticAndLive();
            TestTransmissionNullGuardsAndQueue();
            Console.WriteLine("CSharp Tests PASSED: " + _passed + " assertions.");
            return 0;
        }
    }
}
