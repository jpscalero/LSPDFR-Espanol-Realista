using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using LSPD_First_Response;
using LSPD_First_Response.Engine.Scripting;
using LSPD_First_Response.Mod.API;
using NAudio.Wave;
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
                AssertTrue(def.MuteVanillaPoliceScanner && def.AvoidNativeScannerOverlap, "default anti-overlap audio flags");
                AssertTrue(def.ExternalAudioCooldownMs == 1600, "default external cooldown");
                AssertTrue(Math.Abs(def.MasterVolume - 0.88f) < 0.001f, "default volume");

                string iniPath = Path.Combine(tmp, "custom.ini");
                File.WriteAllText(iniPath,
                    "[General]\r\nPlayerCallsign=2-Adam-12\r\n" +
                    "[Features]\r\nEnableAmbientChatter=False\r\n" +
                    "[Audio]\r\nMasterVolume=9.5\r\nEnableRadioSubtitles=False\r\nMuteVanillaPoliceScanner=False\r\nExternalAudioCooldownMs=9999\r\nAvoidNativeScannerOverlap=False\r\n" +
                    "[Ambient]\r\nMinIntervalSeconds=10\r\nMaxIntervalSeconds=12\r\n" +
                    "[EmsFire]\r\nScanDistanceMeters=900\r\n");

                TacticalConfig cfg = TacticalConfig.Load(iniPath);
                AssertEqual(cfg.PlayerCallsign, "2-Adam-12", "custom callsign");
                AssertTrue(!cfg.EnableAmbientChatter && !cfg.EnableRadioSubtitles, "disabled flags");
                AssertTrue(!cfg.MuteVanillaPoliceScanner && !cfg.AvoidNativeScannerOverlap, "disabled anti-overlap flags");
                AssertTrue(cfg.ExternalAudioCooldownMs == 5000, "clamped max external cooldown");
                AssertTrue(Math.Abs(cfg.MasterVolume - 1.0f) < 0.001f, "clamped max volume");
                AssertTrue(cfg.AmbientMinSeconds == 30 && cfg.AmbientMaxSeconds == 45, "clamped ambient window");
                AssertTrue(cfg.EmsFireScanDistance == 600, "clamped max scan distance");

                string lowCdPath = Path.Combine(tmp, "lowcd.ini");
                File.WriteAllText(lowCdPath, "[Audio]\r\nExternalAudioCooldownMs=50\r\n");
                TacticalConfig lowCdCfg = TacticalConfig.Load(lowCdPath);
                AssertTrue(lowCdCfg.ExternalAudioCooldownMs == 400, "clamped min external cooldown");

                // Un INI hostil con el intervalo maximo de int no debe desbordar
                // min+15 ni llegar a Random.Next con un rango invertido.
                string overflowPath = Path.Combine(tmp, "overflow.ini");
                File.WriteAllText(overflowPath, "[Ambient]\r\nMinIntervalSeconds=2147483647\r\nMaxIntervalSeconds=2147483647\r\n");
                TacticalConfig overflowCfg = TacticalConfig.Load(overflowPath);
                AssertTrue(overflowCfg.AmbientMinSeconds <= 1800, "ambient min capped at 1800 s");
                AssertTrue(overflowCfg.AmbientMaxSeconds <= 3600, "ambient max capped at 3600 s");
                AssertTrue(overflowCfg.AmbientMaxSeconds >= overflowCfg.AmbientMinSeconds + 15,
                    "ambient window remains valid after clamping");

                AssertEqual(TacticalConfig.SanitizeCallsign("  2-Adam-12\u0001 "), "2-Adam-12", "callsign strips controls and spaces");
                AssertEqual(TacticalConfig.SanitizeCallsign(new string('A', 80)), new string('A', 32), "callsign capped at 32 chars");
                AssertEqual(TacticalConfig.SanitizeCallsign("   "), TacticalConfig.DefaultCallsign, "blank callsign falls back to default");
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
            AssertEqual(LocationResolver.NormalizeKey("Cañón Banham"), "CANONBANHAM", "Diacritics strip before tokenize (no split on ñ)");
            AssertEqual(LocationResolver.NormalizeKey("Mar de Álamo"), "MARDEALAMO", "Accented Alamo keeps whole words");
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
            AssertEqual(LocationResolver.HeadingToSpanish(float.NaN), "por el sector", "NaN heading safe fallback");
            AssertEqual(LocationResolver.HeadingToSpanish(float.PositiveInfinity), "por el sector", "Infinity heading safe fallback");
            AssertEqual(LocationResolver.FormatStreetES("Calle\u0001Prueba"), "Calle Prueba", "FormatStreetES strips control characters");
            AssertEqual(LocationResolver.FormatStreetES(new string('X', 500)), new string('X', 96), "FormatStreetES caps display length");
            AssertEqual(LocationResolver.TranslateZoneES("Vinewood\u0000"), "Vinewood", "TranslateZoneES strips control characters");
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
                    "CAR_MODEL\\POLICE_CAR_01.wav",
                    "CAR_MODEL\\BF_INJECTION_01.wav",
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

                Vehicle vNamed = new Vehicle();
                vNamed.Model = new Model { Hash = 0xDEADBEEFu, Name = "police2" };
                vNamed.PrimaryColor = System.Drawing.Color.FromArgb(200, 25, 30);
                ResolvedVehicleAudio vaNamed = resolver.ResolveVehicle(vNamed);
                AssertTrue(!string.IsNullOrEmpty(vaNamed.ModelWavPath) && vaNamed.ModelWavPath.EndsWith("POLICE_CAR_01.wav"), "Resolved police2 alias to POLICE_CAR_01.wav");
                AssertTrue(!string.IsNullOrEmpty(resolver.ResolveVehicleModelName("bfinjection")), "Resolved compact model name bfinjection");
                AssertTrue(resolver.ResolveVehicleModelName("nonexistent_model") == null, "Unknown model returns null safely");

                AssertTrue(resolver.ResolveDirectionWav(0f).EndsWith("NORTH_01.wav"), "Dir 0 North");
                AssertTrue(resolver.ResolveDirectionWav(90f).EndsWith("WEST_01.wav"), "Dir 90 West");
                AssertTrue(resolver.ResolveDirectionWav(180f).EndsWith("SOUTH_01.wav"), "Dir 180 South");
                AssertTrue(resolver.ResolveDirectionWav(270f).EndsWith("EAST_01.wav"), "Dir 270 East");
                AssertTrue(resolver.ResolveDirectionWav(float.NaN) == null, "Dir NaN returns null safely");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }

            // Si GTA V esta instalado localmente, validar resolucion contra los WAV reales de STREETS, AREAS y CAR_MODEL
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
                int roundTripMissed = 0;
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
                    string formattedEs = LocationResolver.FormatStreetES(stem);
                    if (string.IsNullOrEmpty(liveRes.ResolveNames(formattedEs, string.Empty, string.Empty).StreetWavPath))
                    {
                        roundTripMissed++;
                    }
                }
                AssertTrue(missed == 0, "Zero misses against all " + liveStreets.Length + " live GTA V STREETS WAVs (missed=" + missed + ")");
                AssertTrue(roundTripMissed == 0, "Zero FormatStreetES round-trip misses across " + liveStreets.Length + " STREETS WAVs (missed=" + roundTripMissed + ")");

                string[] spanishStreets = new string[]
                {
                    "Autopista de Del Perro",
                    "Autopista de La Puerta",
                    "Bulevar Vinewood",
                    "Bulevar Del Perro",
                    "Bulevar Eclipse Oeste",
                    "Carretera del Gran Océano",
                    "Carretera Joshua",
                    "Camino O'Neil",
                    "Camino Señora",
                    "Túnel de Braddock",
                    "Paseo de Rockford Norte",
                    "Cañón Banham",
                    "Vinewood Blvd / Alta St"
                };
                for (int i = 0; i < spanishStreets.Length; i++)
                {
                    ResolvedLocation esLoc = liveRes.ResolveNames(spanishStreets[i], string.Empty, string.Empty);
                    AssertTrue(!string.IsNullOrEmpty(esLoc.StreetWavPath), "Resolved Spanish street: " + spanishStreets[i]);
                }

                string[] criticalZones = new string[]
                {
                    "Downtown Los Santos", "Alamo Sea", "Braddock Tunnel", "Calafia Bridge",
                    "Redwood Lights Track", "Humane Labs and Research", "Los Santos International Airport",
                    "Senora Way Wind Farm", "RON Alternates Wind Farm", "GWC and Golfing Society",
                    "San Chianski Mountain Range", "Mar de Álamo", "Bahía de Paleto", "Centro de Vinewood"
                };
                for (int i = 0; i < criticalZones.Length; i++)
                {
                    ResolvedLocation zLoc = liveRes.ResolveNames(string.Empty, criticalZones[i], string.Empty);
                    AssertTrue(!string.IsNullOrEmpty(zLoc.ZoneWavPath), "Resolved zone WAV without AudioName: " + criticalZones[i]);
                }

                if (Directory.Exists(Path.Combine(liveScanner, "CAR_MODEL")))
                {
                    string[] carModels = Directory.GetFiles(Path.Combine(liveScanner, "CAR_MODEL"), "*.wav");
                    int carMissed = 0;
                    for (int i = 0; i < carModels.Length; i++)
                    {
                        string cmStem = Path.GetFileNameWithoutExtension(carModels[i]);
                        if (cmStem.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) continue;
                        string rawName = Regex.Replace(cmStem, @"_0\d$", string.Empty);
                        if (string.IsNullOrEmpty(liveRes.ResolveVehicleModelName(rawName)))
                        {
                            carMissed++;
                        }
                    }
                    AssertTrue(carMissed == 0, "Zero CAR_MODEL name misses across live GTA V WAVs (missed=" + carMissed + ")");
                }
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
                AssertTrue(lib.BuildPursuitStart(cfg, null, true).Segments.Count >= 2, "PursuitStart null loc");
                AssertTrue(lib.BuildPursuitBailout(cfg, null, true).Segments.Count >= 2, "Bailout null loc");
                AssertTrue(lib.BuildPursuitVisualLost(cfg, null, null, "al norte").Segments.Count >= 1, "VisualLost null loc");
                AssertTrue(lib.BuildGunfire1033Alert(cfg, null, true, true).Segments.Count >= 2, "1033 null loc");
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

                // Pruebas deterministas de deferral (NotBeforeUtc) y ventana de silencio externo
                bool fakeExtBusy = false;
                AudioQueueManager q2 = new AudioQueueManager(
                    delegate { return fakeExtBusy; },
                    delegate { return true; },
                    delegate { return 0.88f; },
                    delegate { return 1600; });

                DateTime t0 = DateTime.UtcNow;
                RadioTransmission deferredHigh = new RadioTransmission(RadioPriority.High, 18);
                deferredHigh.Add(Path.Combine(tmp, "PUR_START_UNIT_01.wav"), "deferred", 0, 1.0f);
                q2.EnqueueDelayed(deferredHigh, 2500);

                RadioTransmission readyLow = new RadioTransmission(RadioPriority.Low, 18);
                readyLow.Add(Path.Combine(tmp, "TS_UNIT_INIT_01.wav"), "ready", 0, 1.0f);
                q2.Enqueue(readyLow);

                // Antes de 2500ms no debe elegirse deferredHigh; debe salir readyLow
                RadioTransmission first = q2.DequeueNext(t0.AddMilliseconds(100));
                AssertTrue(first == readyLow, "Deferred high priority waits until NotBeforeUtc");
                AssertTrue(q2.PeekHighestReady(t0.AddMilliseconds(500)) == null, "Deferred item still hidden before NotBeforeUtc");
                RadioTransmission second = q2.DequeueNext(t0.AddMilliseconds(2600));
                AssertTrue(second == deferredHigh, "Deferred item becomes ready after NotBeforeUtc");

                // Cooldown de silencio externo: debe seguir bloqueando 500ms despues de apagarse, y liberarse a los 1700ms
                fakeExtBusy = true;
                AssertTrue(q2.CheckExternalBusyOrCoolingDown(t0, true), "External busy active triggers gate");
                fakeExtBusy = false;
                AssertTrue(q2.CheckExternalBusyOrCoolingDown(t0.AddMilliseconds(500), true), "External quiet cooldown active at 500ms");
                AssertTrue(!q2.CheckExternalBusyOrCoolingDown(t0.AddMilliseconds(1700), true), "External quiet cooldown clears at 1700ms");
                q2.Dispose();
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private sealed class ThrowingVehicle : Vehicle
        {
            public override bool IsValid()
            {
                throw new InvalidOperationException("handle Rage caducado");
            }
        }

        private sealed class ConstantSampleProvider : ISampleProvider
        {
            private readonly WaveFormat _fmt = WaveFormat.CreateIeeeFloatWaveFormat(24000, 1);
            private readonly float _value;
            private int _remaining;

            public ConstantSampleProvider(float value, int totalSamples)
            {
                _value = value;
                _remaining = totalSamples;
            }

            public WaveFormat WaveFormat { get { return _fmt; } }

            public int Read(float[] buffer, int offset, int count)
            {
                int n = Math.Min(count, _remaining);
                for (int i = 0; i < n; i++) buffer[offset + i] = _value;
                _remaining -= n;
                return n;
            }
        }

        private static void TestTypedEventBusCooldownAndTokenBucket()
        {
            long baseTicks = 1000000L;
            long oneSecTicks = Stopwatch.Frequency;

            CooldownMatrix matrix = new CooldownMatrix();
            matrix.SetCooldown(RadioEventCategory.Pursuit, "Telemetry", 5000);

            AssertTrue(matrix.TryEnter(RadioEventCategory.Pursuit, "Telemetry", baseTicks), "Cooldown initial pass");
            AssertTrue(!matrix.TryEnter(RadioEventCategory.Pursuit, "Telemetry", baseTicks + oneSecTicks), "Cooldown suppresses at 1s");
            AssertTrue(matrix.TryEnter(RadioEventCategory.Pursuit, "Telemetry", baseTicks + oneSecTicks * 6), "Cooldown passes after 6s");
            matrix.Reset();
            AssertTrue(matrix.TryEnter(RadioEventCategory.Pursuit, "Telemetry", baseTicks + oneSecTicks * 6), "Cooldown cleared after Reset");

            TokenBucketLimiter bucket = new TokenBucketLimiter(3.0, 1.0, baseTicks);
            AssertTrue(bucket.TryConsume(RadioPriority.Normal, baseTicks), "Token 1");
            AssertTrue(bucket.TryConsume(RadioPriority.Normal, baseTicks), "Token 2");
            AssertTrue(bucket.TryConsume(RadioPriority.Normal, baseTicks), "Token 3");
            AssertTrue(!bucket.TryConsume(RadioPriority.Normal, baseTicks), "Token 4 suppressed at burst limit");
            AssertTrue(bucket.TryConsume(RadioPriority.Critical, baseTicks), "Critical bypasses TokenBucket limit");
            AssertTrue(bucket.TryConsume(RadioPriority.Normal, baseTicks + (long)(oneSecTicks * 1.1)), "Token refills after 1.1s");

            CooldownMatrix busCooldown = new CooldownMatrix();
            busCooldown.SetCooldown(RadioEventCategory.TrafficStop, "Approach", 4000);
            TypedEventBus bus = new TypedEventBus(busCooldown, new TokenBucketLimiter(2.0, 0.5, baseTicks));

            int received = 0;
            bus.Subscribe<TrafficStopRadioEvent>(delegate(TrafficStopRadioEvent e)
            {
                if (e != null) received++;
            });

            AssertTrue(bus.TryPublish(new TrafficStopRadioEvent("Start", RadioPriority.High, null), baseTicks), "Bus delivers Start");
            AssertTrue(bus.TryPublish(new TrafficStopRadioEvent("Approach", RadioPriority.Normal, null), baseTicks), "Bus delivers first Approach");
            AssertTrue(!bus.TryPublish(new TrafficStopRadioEvent("Approach", RadioPriority.Normal, null), baseTicks + oneSecTicks), "Bus suppresses Approach inside cooldown");
            AssertTrue(!bus.TryPublish(new TrafficStopRadioEvent("End", RadioPriority.Normal, null), baseTicks + oneSecTicks), "Bus suppresses End when bucket empty");
            AssertTrue(bus.TryPublish(new TrafficStopRadioEvent("Urgent", RadioPriority.Critical, null), baseTicks + oneSecTicks), "Bus allows Critical even when bucket empty");

            EventBusSnapshot snap = bus.GetSnapshot();
            AssertTrue(received == 3 && snap.Delivered == 3, "Bus delivered count matches subscribers");
            AssertTrue(snap.SuppressedCooldown == 1, "Bus cooldown counter accurate");
            AssertTrue(snap.SuppressedRateLimit == 1, "Bus rate limit counter accurate");
            AssertTrue(snap.Published == 5, "Bus published total accurate");
        }

        private static void TestSidechainDuckingAndStitchedSampleProvider()
        {
            SidechainDuckingProvider duck = new SidechainDuckingProvider(24000, -7.0f, 75.0f);
            float expectedTarget = (float)Math.Pow(10.0, -7.0 / 20.0);
            AssertTrue(Math.Abs(duck.TargetDuckGain - expectedTarget) < 0.001f, "Target duck gain matches -7 dB");
            AssertTrue(Math.Abs(duck.CurrentDuckGain - 1.0f) < 0.001f, "Initial duck gain is 1.0");

            // Alimentar senal continua Background + rafaga Priority de 150 ms (3600 muestras @ 24kHz)
            duck.AddBackgroundInput(new ConstantSampleProvider(0.40f, 24000));
            duck.AddPriorityInput(new ConstantSampleProvider(0.25f, 3600));

            float[] buf = new float[1800]; // exactamente 75 ms @ 24000 Hz
            duck.Read(buf, 0, buf.Length);
            AssertTrue(Math.Abs(duck.CurrentDuckGain - expectedTarget) < 0.02f, "Sidechain ducks to -7 dB after 75 ms ramp");
            AssertTrue(duck.ActiveBackgroundCount == 1, "Background remains connected (no cutoff)");

            // Drenar resto de prioridad (1800 muestras + fin EOF) y luego 2400 muestras de liberacion (100 ms)
            duck.Read(buf, 0, 1800);
            duck.Read(buf, 0, 1800);
            float[] rel = new float[2400];
            duck.Read(rel, 0, rel.Length);
            AssertTrue(duck.ActivePriorityCount == 0, "Priority lane cleared cleanly on completion");
            AssertTrue(duck.CurrentDuckGain >= 0.98f, "Sidechain gain recovers smoothly back to 1.0");
            duck.Dispose();

            string tmp = Path.Combine(Path.GetTempPath(), "ct_stitch_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string w1 = Path.Combine(tmp, "a.wav");
                string w2 = Path.Combine(tmp, "b.wav");
                File.WriteAllBytes(w1, new byte[64]);
                File.WriteAllBytes(w2, new byte[64]);

                List<AudioSegment> segs = new List<AudioSegment>();
                segs.Add(new AudioSegment(w1, "uno", 10, 1.0f)); // 10 ms gap = 240 samples @ 24k
                segs.Add(new AudioSegment(w2, "dos", 0, 1.0f));

                int cues = 0;
                int finishedCount = 0;
                StitchedGroupSampleProvider grp = new StitchedGroupSampleProvider(
                    segs, 24000,
                    delegate(SubtitleCue c) { if (c != null) cues++; },
                    delegate { finishedCount++; });

                float[] mixOut = new float[1024];
                int totalSamples = 0;
                while (true)
                {
                    int n = grp.Read(mixOut, 0, mixOut.Length);
                    if (n <= 0) break;
                    totalSamples += n;
                }
                AssertTrue(totalSamples == 2400 + 240 + 2400, "Stitched provider sample count exact with 10ms silence");
                AssertTrue(cues == 2, "Stitched provider emitted subtitle cues for all segments");
                AssertTrue(finishedCount == 1 && grp.IsFinished, "Stitched provider signalled completion cleanly");
                grp.Dispose();

                // Regresion [C-2]: lectura parcial (< count) en ultimo buffer dentro de SidechainDuckingProvider
                SidechainDuckingProvider partialDuck = new SidechainDuckingProvider(24000, -7.0f, 75.0f);
                List<AudioSegment> singleSeg = new List<AudioSegment>();
                singleSeg.Add(new AudioSegment(w1, "uno", 0, 1.0f)); // 2400 muestras totales
                StitchedGroupSampleProvider partialGrp = new StitchedGroupSampleProvider(singleSeg, 24000, null, null);
                partialDuck.AddPriorityInput(partialGrp);
                float[] chunk = new float[2048];
                partialDuck.Read(chunk, 0, chunk.Length); // lee 2048
                partialDuck.Read(chunk, 0, chunk.Length); // lee 352 (< 2048) -> MixingSampleProvider expulsa inmediatamente!
                AssertTrue(partialGrp.IsFinished, "Partial EOF read (< count) marks StitchedGroup finished immediately");
                AssertTrue(partialDuck.ActivePriorityCount == 0, "Partial EOF read clears ActivePriorityCount cleanly");
                partialDuck.Read(chunk, 0, chunk.Length); // recuperacion >= 85 ms (> 75 ms rampa)
                AssertTrue(partialDuck.CurrentDuckGain >= 0.98f, "Sidechain gain recovers cleanly after partial EOF read");
                partialGrp.Dispose();
                partialDuck.Dispose();

                // Regresion calles en espanol (GTA V -uilanguage spanish)
                AssertEqual(LocationResolver.NormalizeSpanishStreetKey("Autopista de Del Perro"), "DELPERROFREEWAY", "ES Autopista Del Perro");
                AssertEqual(LocationResolver.NormalizeSpanishStreetKey("Autopista de La Puerta"), "LAPUERTAFREEWAY", "ES Autopista La Puerta");
                AssertEqual(LocationResolver.NormalizeSpanishStreetKey("Bulevar Vinewood"), "VINEWOODBOULEVARD", "ES Bulevar Vinewood");

                // Regresion StepPumpOnce: dual-lane + BypassSelfCooldown + WaveOutReconnections == 0
                AudioQueueManager pumpMgr = new AudioQueueManager(
                    delegate { return false; },
                    delegate { return false; },
                    delegate { return 0.88f; },
                    delegate { return 1600; });
                DateTime nowP = DateTime.UtcNow;
                RadioTransmission txBg = new RadioTransmission(RadioPriority.Low, 20);
                txBg.BypassSelfCooldown = true;
                txBg.Add(w1, "bg", 0, 1.0f);
                pumpMgr.Enqueue(txBg);
                pumpMgr.StepPumpOnce(nowP);
                AssertTrue(pumpMgr.WaveOutDeviceOpen && pumpMgr.WaveOutReconnections == 0, "StepPumpOnce opens persistent WaveOut once");
                RadioTransmission txPri = new RadioTransmission(RadioPriority.Critical, 20);
                txPri.Add(w2, "pri", 0, 1.0f);
                pumpMgr.Enqueue(txPri);
                pumpMgr.StepPumpOnce(nowP.AddMilliseconds(25));
                AssertTrue(pumpMgr.ActiveBackgroundCount == 1 && pumpMgr.ActivePriorityCount == 1, "Priority lane starts concurrently for sidechain ducking");
                pumpMgr.Dispose();

                // Regresion: duracion de subtitulo cosido acumula segmentos sin texto propio y Downmix > 2 canales
                List<AudioSegment> stitchedSub = new List<AudioSegment>();
                stitchedSub.Add(new AudioSegment(w1, "Central en ruta a sector", 10, 1.0f));
                stitchedSub.Add(new AudioSegment(w2, string.Empty, 10, 1.0f));
                stitchedSub.Add(new AudioSegment(w1, string.Empty, 0, 1.0f));
                int observedSubMs = 0;
                StitchedGroupSampleProvider subGrp = new StitchedGroupSampleProvider(
                    stitchedSub, 24000, delegate(SubtitleCue c) { observedSubMs = c.DurationMs; }, null);
                float[] tmpBuf = new float[64];
                subGrp.Read(tmpBuf, 0, tmpBuf.Length);
                subGrp.Dispose();
                AssertTrue(observedSubMs >= 3600 + 750, "Stitched subtitle sums full segment chain (observed=" + observedSubMs + " ms)");
                AssertTrue(WaveFileReader.OpenCount == 0, "Zero WaveFileReader handle leaks after stitched group dispose");

                // Regresion [R-1]: la duracion se calcula al construir el AudioSegment (hilo de juego),
                // no abriendo todos los WAV restantes dentro de Read() en el hilo de audio.
                AudioSegment cachedSeg = new AudioSegment(w1, string.Empty, 0, 1.0f);
                AssertTrue(cachedSeg.DurationMs == 1200, "AudioSegment caches WAV duration at build");
                string cachedPath = Path.Combine(tmp, "cache_probe.wav");
                File.WriteAllBytes(cachedPath, new byte[64]);
                int cachedMs = AudioDurationCache.GetMs(cachedPath);
                File.Delete(cachedPath);
                AssertTrue(cachedMs == 1200 && AudioDurationCache.GetMs(cachedPath) == cachedMs, "AudioDurationCache keeps cached duration after file removal");
                AssertTrue(WaveFileReader.OpenCount == 0, "Duration caching leaves no open WaveFileReader");

                ISampleProvider fourCh = new MultiChSampleProvider(0.8f, 4, 24000, 16);
                ISampleProvider mono24k = SidechainDuckingProvider.EnsureMono24k(fourCh, 24000);
                float[] downOut = new float[4];
                int dr = mono24k.Read(downOut, 0, 4);
                AssertTrue(dr == 4 && mono24k.WaveFormat.Channels == 1 && Math.Abs(downOut[0] - 0.8f) < 0.01f, "4-channel input downmixes cleanly to mono without ArgumentException");

                // Regresion: Critical (10-33) no es abortado por audio externo LSPDFR y bloquea Turn 2 de ambiente
                Functions.StubAudioBusy = false;
                Game.SubtitleLog.Clear();
                bool extFlag = false;
                AudioQueueManager priMgr = new AudioQueueManager(
                    delegate { return extFlag; },
                    delegate { return true; },
                    delegate { return 0.90f; },
                    delegate { return 1600; });
                DateTime tp = DateTime.UtcNow;
                RadioTransmission twoTurnBg = new RadioTransmission(RadioPriority.Low, 20);
                twoTurnBg.BypassSelfCooldown = true;
                twoTurnBg.Add(w1, "BG1", 500, 1.0f);
                twoTurnBg.Add(w2, "BG2", 0, 1.0f);
                priMgr.Enqueue(twoTurnBg);
                priMgr.StepPumpOnce(tp);

                RadioTransmission crit1033 = new RadioTransmission(RadioPriority.Critical, 20);
                crit1033.Add(w2, "CRIT-1033", 0, 1.0f);
                priMgr.Enqueue(crit1033);
                priMgr.StepPumpOnce(tp.AddMilliseconds(20));

                extFlag = true;
                priMgr.StepPumpOnce(tp.AddMilliseconds(40));
                priMgr.StepPumpOnce(tp.AddMilliseconds(200)); // >= 100 ms: cede BG pero conserva Critical!
                AssertTrue(priMgr.ActivePriorityCount == 1, "Critical 10-33 stays alive despite external audio");
                AssertTrue(priMgr.ActiveBackgroundCount == 0 && priMgr.YieldedToLspdfR >= 1, "Background yields cleanly while external busy");
                extFlag = false;
                priMgr.ClearAllPending();
                AssertTrue(!priMgr.HasPendingOrPlaying && WaveFileReader.OpenCount == 0, "ClearAllPending clears lanes and handles immediately");
                priMgr.Dispose();
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private sealed class MultiChSampleProvider : ISampleProvider
        {
            private readonly WaveFormat _fmt;
            private readonly float _val;
            private int _frames;
            public WaveFormat WaveFormat { get { return _fmt; } }

            public MultiChSampleProvider(float val, int ch, int rate, int frames)
            {
                _val = val;
                _fmt = WaveFormat.CreateIeeeFloatWaveFormat(rate, ch);
                _frames = frames;
            }

            public int Read(float[] buffer, int offset, int count)
            {
                int ch = _fmt.Channels;
                int maxFrames = Math.Min(_frames, count / ch);
                int samples = maxFrames * ch;
                for (int i = 0; i < samples; i++) buffer[offset + i] = _val;
                _frames -= maxFrames;
                return samples;
            }
        }

        private static void TestPluginLifecycleInitializeAgainAndFallbacks()
        {
            // Verificar ciclo Initialize -> Finally -> InitializeAgain -> Finally sin fallo ni bloqueo
            ComunicacionTacticaES.Main plugin = new ComunicacionTacticaES.Main();
            plugin.Initialize();
            ComunicacionTacticaES.Main.Command_TacticaStatus();
            ComunicacionTacticaES.Main.Command_TacticaSilenciar();
            plugin.Finally();
            plugin.InitializeAgain();
            ComunicacionTacticaES.Main.Command_TacticaTestAudio();
            ComunicacionTacticaES.Main.Command_TacticaDumpMetrics();
            plugin.Finally();
            _passed += 2;

            // Verificar fallbacks de Central en TransmissionLibrary sin StreetWavPath y espacio limpio en BuildVehicleLookupResult
            string tmp = Path.Combine(Path.GetTempPath(), "ct_fb_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string[] dispFiles = new string[]
                {
                    "PUR_BAILOUT_UNIT_01.wav", "PUR_BAILOUT_DISP_OPEN.wav", "PUR_BAILOUT_DISP_CLOSER.wav", "PUR_BAILOUT_BACKUP_01.wav",
                    "GUN_1033_UNIT_01.wav", "GUN_1033_DISP_OPEN.wav", "GUN_1033_DISP_CLOSER.wav", "GUN_1033_BACKUP_01.wav",
                    "TS_PLATE_QUERY_UNIT_01.wav", "TS_PLATE_STOLEN_FULL.wav"
                };
                for (int i = 0; i < dispFiles.Length; i++) File.WriteAllBytes(Path.Combine(tmp, dispFiles[i]), new byte[32]);

                TransmissionLibrary lib = new TransmissionLibrary(tmp);
                TacticalConfig cfg = new TacticalConfig();
                ResolvedLocation offRoad = new ResolvedLocation { StreetDisplayES = "zona rural", ZoneDisplayES = "Desierto", StreetWavPath = null };
                RadioTransmission bail = lib.BuildPursuitBailout(cfg, offRoad, true);
                AssertTrue(bail.Segments.Count >= 4, "Bailout still plays Dispatch confirmation when StreetWavPath is null");
                RadioTransmission gun = lib.BuildGunfire1033Alert(cfg, offRoad, true, true);
                AssertTrue(gun.Segments.Count >= 4, "10-33 still plays Dispatch alert when StreetWavPath is null");
                RadioTransmission vehNoColor = lib.BuildVehicleLookupResult(cfg, null, true);
                AssertTrue(!vehNoColor.Segments[1].Subtitle.Contains("  "), "BuildVehicleLookupResult avoids double space when color empty");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestMetricsReporterJsonAndTelemetry()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_metrics_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            string jsonPath = Path.Combine(tmp, "tactica_metrics.json");
            try
            {
                using (MetricsReporter rep = new MetricsReporter(jsonPath))
                {
                    TelemetrySnapshot s = new TelemetrySnapshot();
                    s.Version = "0.3.0";
                    s.UpdatedUtcIso = DateTime.UtcNow.ToString("o");
                    s.PlayerCallsign = "1-Lincoln-18";
                    s.OnDuty = true;
                    s.WaveOutDeviceOpen = true;
                    s.WaveOutReconnections = 0;
                    s.CurrentDuckGain = 0.4467f;
                    s.PublishedEvents = 12;
                    s.DeliveredEvents = 10;
                    s.SuppressedByCooldown = 1;
                    s.SuppressedByRateLimit = 1;
                    s.BucketTokens = 5.5;
                    s.TransmissionsPlayed = 9;
                    s.YieldedToLspdfR = 1;
                    s.LastEventSummary = "Pursuit:Start (Critical)";
                    s.LastEventUtcIso = s.UpdatedUtcIso;

                    rep.EnqueueSnapshot(s);
                    AssertTrue(rep.FlushSync(2000), "Async MetricsReporter flushes cleanly");
                }

                string raw = File.ReadAllText(jsonPath);
                AssertTrue(raw.Contains("\"version\": \"0.3.0\""), "Metrics JSON includes v0.3.0");
                AssertTrue(raw.Contains("\"waveOutReconnections\": 0"), "Metrics JSON records zero WaveOut reconnections");
                AssertTrue(raw.Contains("\"publishedEvents\": 12"), "Metrics JSON includes event counters");
                AssertTrue(raw.Contains("\"yieldedToLspdfR\": 1"), "Metrics JSON includes LSPDFR yield counter");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestCooldownMatrixPurityAndWildcardPrefix()
        {
            long baseTicks = 1000000L;
            long oneSec = Stopwatch.Frequency;

            CooldownMatrix matrix = new CooldownMatrix();
            matrix.SetCooldown(RadioEventCategory.Pursuit, "VisualLost", 4000);
            AssertTrue(matrix.CanEnter(RadioEventCategory.Pursuit, "VisualLost", baseTicks), "CanEnter pure initial pass");
            AssertTrue(matrix.CanEnter(RadioEventCategory.Pursuit, "VisualLost", baseTicks), "CanEnter must not consume cooldown");
            matrix.Commit(RadioEventCategory.Pursuit, "VisualLost", baseTicks);
            AssertTrue(!matrix.CanEnter(RadioEventCategory.Pursuit, "VisualLost", baseTicks + oneSec), "Commit seals cooldown");
            AssertTrue(matrix.CanEnter(RadioEventCategory.Pursuit, "VisualLost", baseTicks + oneSec * 5), "Cooldown expires after 5s");

            CooldownMatrix prefix = new CooldownMatrix();
            prefix.SetCooldown(RadioEventCategory.EmsFire, "EmsDispatch*", 15000);
            AssertTrue(prefix.CanEnter(RadioEventCategory.EmsFire, "EmsDispatchScan", baseTicks), "Prefix wildcard matches EmsDispatchScan");
            prefix.Commit(RadioEventCategory.EmsFire, "EmsDispatchScan", baseTicks);
            AssertTrue(!prefix.CanEnter(RadioEventCategory.EmsFire, "EmsDispatchScan", baseTicks + oneSec), "Prefix wildcard seals the matching subtype");
            AssertTrue(prefix.CanEnter(RadioEventCategory.EmsFire, "FireDispatchScan", baseTicks + oneSec), "Prefix wildcard does not leak to another subtype");
            AssertTrue(prefix.CanEnter(RadioEventCategory.EmsFire, "EmsDispatchScan", baseTicks + oneSec * 16), "Prefix wildcard cooldown expires");
        }

        private static void TestRateLimitRejectionKeepsCooldown()
        {
            long baseTicks = 1000000L;
            long oneSec = Stopwatch.Frequency;

            // Evento no critico: el Token Bucket puede rechazarlo (los Critical siempre pasan).
            CooldownMatrix matrix = new CooldownMatrix();
            matrix.SetCooldown(RadioEventCategory.TrafficStop, "Approach", 5000);
            TypedEventBus bus = new TypedEventBus(matrix, new TokenBucketLimiter(1.0, 0.05, baseTicks));

            AssertTrue(bus.TryPublish(new TrafficStopRadioEvent("Approach", RadioPriority.Normal, null), baseTicks), "Approach initial publish consumes token");
            AssertTrue(!bus.TryPublish(new TrafficStopRadioEvent("Approach", RadioPriority.Normal, null), baseTicks + oneSec * 6), "Approach suppressed by Token Bucket (0.3 tokens)");
            AssertTrue(matrix.CanEnter(RadioEventCategory.TrafficStop, "Approach", baseTicks + oneSec * 6), "Rate-limit rejection must not burn the cooldown");
            AssertTrue(bus.TryPublish(new TrafficStopRadioEvent("Approach", RadioPriority.Normal, null), baseTicks + oneSec * 21), "Approach delivers after the bucket refills");
            EventBusSnapshot snap = bus.GetSnapshot();
            AssertTrue(snap.SuppressedRateLimit == 1 && snap.Delivered == 2, "Rate limit counters stay accurate");
        }

        private static void TestSpanishStreetRoundTripDeterministic()
        {
            AssertEqual(LocationResolver.NormalizeSpanishStreetKey("Autopista de La Puerta"), "LAPUERTAFREEWAY", "ES Autopista de La Puerta");
            AssertEqual(LocationResolver.NormalizeSpanishStreetKey("Autopista de Del Perro"), "DELPERROFREEWAY", "ES Autopista de Del Perro");
            AssertEqual(LocationResolver.FormatStreetES("DEL PERRO FREEWAY"), "Autopista DEL PERRO", "Format Del Perro Freeway");
            AssertEqual(LocationResolver.FormatStreetES("IMAGINATION COURT"), "Pasaje IMAGINATION", "Format Imagination Court");
            AssertEqual(LocationResolver.FormatStreetES("ROUTE 68 APPROACH"), "Acceso a ROUTE 68", "Format Route 68 Approach");

            string tmp = Path.Combine(Path.GetTempPath(), "ct_streets_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(tmp, "STREETS"));
            try
            {
                string[] stems = new string[]
                {
                    "STREET_BOULEVARD_DEL_PERRO.wav", "STREET_DEL_PERRO_FREEWAY.wav",
                    "STREET_IMAGINATION_COURT.wav", "STREET_INVENTION_COURT.wav",
                    "STREET_ROUTE_68_APPROACH.wav", "STREET_SINNERS_PASSAGE.wav",
                    "STREET_LA_PUERTA_FREEWAY.wav"
                };
                for (int i = 0; i < stems.Length; i++)
                {
                    File.WriteAllBytes(Path.Combine(tmp, "STREETS", stems[i]), new byte[32]);
                }
                LocationResolver res = new LocationResolver(tmp);
                string[] raws = new string[]
                {
                    "BOULEVARD DEL PERRO", "DEL PERRO FREEWAY", "IMAGINATION COURT",
                    "INVENTION COURT", "ROUTE 68 APPROACH", "SINNERS PASSAGE", "LA PUERTA FREEWAY"
                };
                for (int i = 0; i < raws.Length; i++)
                {
                    string es = LocationResolver.FormatStreetES(raws[i]);
                    AssertTrue(!string.IsNullOrEmpty(res.ResolveNames(es, string.Empty, string.Empty).StreetWavPath), "Round-trip ES street: " + raws[i] + " -> " + es);
                }
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestGunfireUnitLineSurvivesMissingVariant()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_gun_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string[] files = new string[]
                {
                    "GUN_1033_UNIT_01.wav", "GUN_1033_DISP_OPEN.wav",
                    "GUN_1033_DISP_CLOSER.wav", "GUN_1033_BACKUP_01.wav"
                };
                for (int i = 0; i < files.Length; i++) File.WriteAllBytes(Path.Combine(tmp, files[i]), new byte[32]);

                TransmissionLibrary lib = new TransmissionLibrary(tmp);
                ResolvedLocation offRoad = new ResolvedLocation { StreetDisplayES = "zona rural", ZoneDisplayES = "Desierto", StreetWavPath = null };
                for (int i = 0; i < 24; i++)
                {
                    RadioTransmission gun = lib.BuildGunfire1033Alert(new TacticalConfig(), offRoad, true, true);
                    AssertTrue(gun.Segments.Count == 4, "10-33 keeps unit + central + backup when only one unit variant exists");
                    AssertTrue(Path.GetFileName(gun.Segments[0].WavPath) == "GUN_1033_UNIT_01.wav", "10-33 keeps the existing unit line");
                }
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static bool AnySubtitleContains(RadioTransmission tx, string needle)
        {
            if (tx == null) return false;
            for (int i = 0; i < tx.Segments.Count; i++)
            {
                string s = tx.Segments[i].Subtitle;
                if (!string.IsNullOrEmpty(s) && s.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static void TestRadioRealityBinderRequestsRealUnits()
        {
            List<string> calls = new List<string>();
            bool grant = true;
            Vehicle grantedVehicle = new Vehicle();
            RadioRealityBinder binder = new RadioRealityBinder(delegate(Vector3 pos, EBackupResponseType resp, EBackupUnitType unit)
            {
                calls.Add(resp.ToString() + "/" + unit.ToString());
                return grant ? grantedVehicle : null;
            });

            AssertTrue(binder.Request(AnnouncedUnitKind.Patrol, Vector3.Zero, EBackupResponseType.Pursuit), "Patrulla concedida");
            AssertTrue(calls[0] == "Pursuit/LocalUnit", "Patrulla -> LocalUnit con la respuesta pedida");
            AssertTrue(binder.Request(AnnouncedUnitKind.Air, Vector3.Zero, EBackupResponseType.Code3), "Aire concedido");
            AssertTrue(calls[1] == "Code3/AirUnit", "Aire -> AirUnit");
            AssertTrue(binder.Request(AnnouncedUnitKind.Ems, Vector3.Zero, EBackupResponseType.Code3), "EMS concedido");
            AssertTrue(calls[2] == "Code3/Ambulance", "EMS -> Ambulance");
            AssertTrue(binder.Request(AnnouncedUnitKind.Fire, Vector3.Zero, EBackupResponseType.Code3), "Bomberos concedidos");
            AssertTrue(calls[3] == "Code3/Firetruck", "Bomberos -> Firetruck");
            AssertTrue(binder.WasGrantedWithin(AnnouncedUnitKind.Fire, 10.0), "Concesion registrada en el binder");

            grant = false;
            AssertTrue(!binder.Request(AnnouncedUnitKind.Patrol, Vector3.Zero, EBackupResponseType.Code3), "Peticion rechazada devuelve false");

            RadioRealityBinder failing = new RadioRealityBinder(delegate(Vector3 p, EBackupResponseType r, EBackupUnitType u)
            {
                throw new InvalidOperationException("fallo simulado");
            });
            AssertTrue(!failing.Request(AnnouncedUnitKind.Patrol, Vector3.Zero, EBackupResponseType.Code3), "Excepcion de la API contenida");

            bool fallbackUsed = false;
            RadioRealityBinder fallback = new RadioRealityBinder(
                delegate(Vector3 p, EBackupResponseType r, EBackupUnitType u) { return null; },
                delegate(AnnouncedUnitKind k, Vector3 p, out string detail)
                {
                    fallbackUsed = true;
                    detail = "stub";
                    return k == AnnouncedUnitKind.Ems;
                });
            AssertTrue(fallback.Request(AnnouncedUnitKind.Ems, Vector3.Zero, EBackupResponseType.Code3),
                "Sin LSPDFR, la unidad de respaldo mantiene la promesa");
            AssertTrue(fallbackUsed, "Se uso el respaldo propio cuando la API no dio unidad");

            RadioRealityBinder noUnit = new RadioRealityBinder(
                delegate(Vector3 p, EBackupResponseType r, EBackupUnitType u) { return null; },
                delegate(AnnouncedUnitKind k, Vector3 p, out string detail) { detail = "sin unidad"; return false; });
            AssertTrue(!noUnit.Request(AnnouncedUnitKind.Fire, Vector3.Zero, EBackupResponseType.Code3),
                "Sin LSPDFR ni respaldo no se anuncia nada");

            RadioRealityBinder notified = new RadioRealityBinder(delegate(Vector3 p, EBackupResponseType r, EBackupUnitType u) { return null; });
            notified.NotifyUnitCreated(AnnouncedUnitKind.Air);
            AssertTrue(notified.WasGrantedWithin(AnnouncedUnitKind.Air, 30.0),
                "El evento real de unidad creada confirma la concesion");

            // Un Vehicle de Rage cuyo IsValid() lanza no debe tumbar el evento ni
            // impedir que entre el respaldo propio.
            RadioRealityBinder throwingVehicle = new RadioRealityBinder(
                delegate(Vector3 p, EBackupResponseType r, EBackupUnitType u) { return new ThrowingVehicle(); },
                delegate(AnnouncedUnitKind k, Vector3 p, out string detail) { detail = "respaldo"; return true; });
            AssertTrue(throwingVehicle.Request(AnnouncedUnitKind.Patrol, Vector3.Zero, EBackupResponseType.Code3),
                "Un IsValid() que lanza no escapa: se usa el respaldo propio");

            string detailOut;
            AssertTrue(RadioUnitSpawner.TrySpawn(AnnouncedUnitKind.Patrol, Vector3.Zero, out detailOut),
                "El respaldo propio crea una patrulla real en la calle");
            AssertTrue(!RadioUnitSpawner.TrySpawn(AnnouncedUnitKind.Air, Vector3.Zero, out detailOut),
                "El aire no se improvisa sin helicoptero real");
        }

        private static void TestBackupArrivalNeverOnTop()
        {
            // (0,0,0) es el centinela de "jugador no valido" de Main, no una posicion real.
            AssertTrue(!RadioArrivalPoint.IsUsableOrigin(Vector3.Zero), "zero origin rejected");
            AssertTrue(!RadioArrivalPoint.IsUsableOrigin(new Vector3(float.NaN, 0f, 0f)), "NaN origin rejected");
            AssertTrue(!RadioArrivalPoint.IsUsableOrigin(new Vector3(0f, float.PositiveInfinity, 0f)), "infinite origin rejected");
            AssertTrue(RadioArrivalPoint.IsUsableOrigin(new Vector3(100f, 200f, 30f)), "real origin accepted");

            Vector3 arrival;
            // Sin calle: se usa el punto calculado por detras del agente.
            AssertTrue(RadioArrivalPoint.TryCompute(new Vector3(0f, 0f, 0f), 0f, null, out arrival),
                "Existe punto de llegada por detras");
            AssertTrue(arrival.Y <= -60f, "Norte: la unidad llega por detras (sur), no encima");
            AssertTrue(Vector3.Distance(new Vector3(0f, 0f, 0f), arrival) >= RadioArrivalPoint.MinDistance,
                "Punto de llegada fuera del radio minimo");

            AssertTrue(RadioArrivalPoint.TryCompute(new Vector3(0f, 0f, 0f), 180f, null, out arrival),
                "Existe punto de llegada hacia el sur");
            AssertTrue(arrival.Y >= 60f, "Sur: la unidad llega por detras (norte)");

            AssertTrue(RadioArrivalPoint.TryCompute(new Vector3(0f, 0f, 0f), 90f, null, out arrival),
                "Existe punto de llegada hacia el oeste");
            AssertTrue(arrival.X >= 60f, "Oeste: la unidad llega por detras (este)");

            // Un heading invalido no rompe el calculo ni pega la unidad al agente.
            AssertTrue(RadioArrivalPoint.TryCompute(new Vector3(0f, 0f, 0f), float.NaN, null, out arrival),
                "Heading NaN se trata como norte");
            AssertTrue(Vector3.Distance(new Vector3(0f, 0f, 0f), arrival) >= RadioArrivalPoint.MinDistance,
                "Heading NaN tampoco pega la unidad al agente");

            // La calle que cae encima del agente se descarta.
            Func<Vector3, Vector3> onTop = delegate(Vector3 p) { return new Vector3(0f, 0f, 0f); };
            AssertTrue(!RadioArrivalPoint.TryCompute(new Vector3(0f, 0f, 0f), 0f, onTop, out arrival),
                "Una calle encima del agente se descarta");

            // Con calle real (stub +80 m) la llegada queda lejos del agente.
            Func<Vector3, Vector3> street = delegate(Vector3 p) { return new Vector3(p.X + 80f, p.Y, p.Z); };
            AssertTrue(RadioArrivalPoint.TryCompute(new Vector3(0f, 0f, 0f), 0f, street, out arrival),
                "Con calle cercana hay punto de llegada");
            AssertTrue(Vector3.Distance(new Vector3(0f, 0f, 0f), arrival) >= RadioArrivalPoint.MinDistance,
                "La calle elegida queda fuera del radio del agente");

            // Respaldo propio: si la unica calle esta encima del agente, no se crea la unidad.
            string detail = string.Empty;
            World.StreetResolver = delegate(Vector3 p) { return new Vector3(0f, 0f, 0f); };
            try
            {
                AssertTrue(!RadioUnitSpawner.TrySpawn(AnnouncedUnitKind.Patrol, new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 0f), out detail),
                    "El respaldo no crea la patrulla encima del agente");
            }
            finally
            {
                World.StreetResolver = null;
            }
        }

        private static void TestAirAndFallbackUnitsBehaveRealistically()
        {
            // Las unidades terrestres se crean en el punto de llegada; el aire no se materializa encima.
            AssertTrue(RadioRealityBinder.UseExactLocation(EBackupUnitType.LocalUnit),
                "La patrulla se crea en el punto de llegada");
            AssertTrue(RadioRealityBinder.UseExactLocation(EBackupUnitType.Ambulance),
                "La ambulancia se crea en el punto de llegada");
            AssertTrue(RadioRealityBinder.UseExactLocation(EBackupUnitType.Firetruck),
                "El camion de bomberos se crea en el punto de llegada");
            AssertTrue(!RadioRealityBinder.UseExactLocation(EBackupUnitType.AirUnit),
                "El helicoptero despega de un helipuerto y vuela, no aparece encima");

            DateTime now = DateTime.UtcNow;
            AssertTrue(!RadioUnitSpawner.ShouldRetask(now.AddSeconds(-20), now.AddSeconds(-10), 30f, now),
                "Una unidad ya cerca del agente no se reordena");
            AssertTrue(!RadioUnitSpawner.ShouldRetask(now.AddSeconds(-20), now.AddSeconds(-2), 200f, now),
                "No se reordena antes de 6 s");
            AssertTrue(RadioUnitSpawner.ShouldRetask(now.AddSeconds(-20), now.AddSeconds(-10), 200f, now),
                "Una unidad lejana vuelve a seguir la persecucion");
            AssertTrue(!RadioUnitSpawner.ShouldRetask(now.AddSeconds(-200), now.AddSeconds(-10), 200f, now),
                "Una unidad caducada no se reordena");

            AssertTrue(RadioUnitSpawner.ShouldTrimForCapacity(6, 0), "at the cap the oldest unit is trimmed");
            AssertTrue(!RadioUnitSpawner.ShouldTrimForCapacity(5, 0), "below the cap nothing is trimmed");
            AssertTrue(!RadioUnitSpawner.ShouldTrimForCapacity(6, 1), "only the oldest unit is trimmed");
        }

        private static void TestRadioOnlyAnnouncesRealUnits()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_reality_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string[] files = new string[]
                {
                    "CALLOUT_ACK_UNIT_01.wav", "CALLOUT_PARTNER_JOIN_01.wav", "CALLOUT_PARTNER_JOIN_02.wav", "CALLOUT_PARTNER_JOIN_03.wav",
                    "PUR_START_UNIT_01.wav", "PUR_START_DISP_01.wav",
                    "PUR_BACKUP_JOIN_01.wav", "PUR_BACKUP_JOIN_02.wav", "PUR_BACKUP_JOIN_03.wav",
                    "PUR_END_ARREST_UNIT_01.wav", "PUR_END_DISP_01.wav",
                    "GUN_1033_UNIT_01.wav", "GUN_1033_BACKUP_01.wav"
                };
                for (int i = 0; i < files.Length; i++) File.WriteAllBytes(Path.Combine(tmp, files[i]), new byte[32]);

                TransmissionLibrary lib = new TransmissionLibrary(tmp);
                TacticalConfig cfg = new TacticalConfig();

                RadioTransmission noPartner = lib.BuildCalloutAck(cfg, false);
                AssertTrue(!AnySubtitleContains(noPartner, "Adam-12") && !AnySubtitleContains(noPartner, "Lincoln-14") && !AnySubtitleContains(noPartner, "Adam-21"),
                    "Sin patrulla real no se anuncia apoyo");

                RadioTransmission withPartner = lib.BuildCalloutAck(cfg, true);
                AssertTrue(AnySubtitleContains(withPartner, "Adam-12") || AnySubtitleContains(withPartner, "Lincoln-14") || AnySubtitleContains(withPartner, "Adam-21"),
                    "Con patrulla real si se anuncia apoyo");

                RadioTransmission pursuitNoBackup = lib.BuildPursuitStart(cfg, null, false);
                AssertTrue(!AnySubtitleContains(pursuitNoBackup, "Adam-12") && !AnySubtitleContains(pursuitNoBackup, "Sargento 14"),
                    "Persecucion sin refuerzo real no anuncia refuerzo");

                RadioTransmission pursuitBackup = lib.BuildPursuitStart(cfg, null, true);
                AssertTrue(pursuitBackup.Segments.Count == pursuitNoBackup.Segments.Count + 1,
                    "Persecucion con refuerzo real anade la linea de unidad");

                RadioTransmission endNoCustody = lib.BuildPursuitEnd(cfg, false);
                AssertTrue(!AnySubtitleContains(endNoCustody, "diez-quince"), "Sin custodia real no se declara diez-quince");
                RadioTransmission endCustody = lib.BuildPursuitEnd(cfg, true);
                AssertTrue(AnySubtitleContains(endCustody, "diez-quince"), "Con custodia real si se declara diez-quince");

                AssertTrue(lib.BuildTrafficStopApproach(cfg, false) == null, "Sin patrulla cercana no hay comentario de apoyo");
                AssertTrue(lib.BuildTrafficStopApproach(cfg, true) != null, "Con patrulla cercana si hay comentario de apoyo");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestAmbientChatterRequiresRealWorldState()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ct_ambient_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                for (int i = 1; i <= 22; i++)
                {
                    string stem = "AMB_" + (i < 10 ? "0" + i : i.ToString());
                    File.WriteAllBytes(Path.Combine(tmp, stem + "_A.wav"), new byte[32]);
                    File.WriteAllBytes(Path.Combine(tmp, stem + "_B.wav"), new byte[32]);
                }
                TransmissionLibrary lib = new TransmissionLibrary(tmp);

                AmbientChatterContext desert = new AmbientChatterContext();
                desert.ZoneKey = "DESIERTO";
                for (int i = 0; i < 40; i++)
                {
                    RadioTransmission tx = lib.BuildAmbientChatter(desert);
                    AssertTrue(tx != null, "Conversacion generica disponible en cualquier zona");
                    AssertTrue(!AnySubtitleContains(tx, "Vinewood") && !AnySubtitleContains(tx, "Del Perro") &&
                        !AnySubtitleContains(tx, "Sandy Shores") && !AnySubtitleContains(tx, "Davis") && !AnySubtitleContains(tx, "Vespucci"),
                        "Fuera de zona no se nombra otra zona");
                    AssertTrue(!AnySubtitleContains(tx, "K-9") && !AnySubtitleContains(tx, "SWAT") &&
                        !AnySubtitleContains(tx, "grúa") && !AnySubtitleContains(tx, "Médico 12"),
                        "Sin unidad real no se anuncia K-9, SWAT, grua ni Medico");
                    AssertTrue(!AnySubtitleContains(tx, "tráfico bastante cargado") &&
                        !AnySubtitleContains(tx, "lloviendo fuerte") && !AnySubtitleContains(tx, "turno nocturno"),
                        "Charlas de trafico, lluvia o noche solo con ese estado real");
                    AssertTrue(!AnySubtitleContains(tx, "te cubro"), "Nadie promete cobertura sin una patrulla cerca");
                }

                AmbientChatterContext rainy = new AmbientChatterContext();
                rainy.ZoneKey = "DESIERTO";
                rainy.IsRaining = true;
                for (int i = 0; i < 20; i++)
                {
                    RadioTransmission tx = lib.BuildAmbientChatter(rainy);
                    AssertTrue(tx != null, "Conversacion disponible con lluvia");
                    AssertTrue(!AnySubtitleContains(tx, "cielo despejado") && !AnySubtitleContains(tx, "visibilidad despejada"),
                        "Con lluvia no se anuncia cielo despejado");
                }

                AmbientChatterContext k9 = new AmbientChatterContext();
                k9.ZoneKey = "DESIERTO";
                k9.PoliceDogNearby = true;
                bool sawK9 = false;
                for (int i = 0; i < 60; i++)
                {
                    RadioTransmission tx = lib.BuildAmbientChatter(k9);
                    if (AnySubtitleContains(tx, "K-9")) sawK9 = true;
                }
                AssertTrue(sawK9, "Con una unidad canina real si puede anunciarse la K-9");

                AmbientChatterContext traffic = new AmbientChatterContext();
                traffic.ZoneKey = "DESIERTO";
                traffic.HeavyTraffic = true;
                bool sawTraffic = false;
                for (int i = 0; i < 60; i++)
                {
                    if (AnySubtitleContains(lib.BuildAmbientChatter(traffic), "tráfico bastante cargado")) sawTraffic = true;
                }
                AssertTrue(sawTraffic, "Con trafico denso real si puede anunciarse el flujo cargado");

                AmbientChatterContext night = new AmbientChatterContext();
                night.ZoneKey = "DESIERTO";
                night.IsNight = true;
                bool sawNight = false;
                for (int i = 0; i < 60; i++)
                {
                    if (AnySubtitleContains(lib.BuildAmbientChatter(night), "turno nocturno")) sawNight = true;
                }
                AssertTrue(sawNight, "De noche si puede anunciarse el turno nocturno");

                AmbientChatterContext cover = new AmbientChatterContext();
                cover.ZoneKey = "DESIERTO";
                cover.PatrolNearby = true;
                bool sawCover = false;
                for (int i = 0; i < 60; i++)
                {
                    if (AnySubtitleContains(lib.BuildAmbientChatter(cover), "te cubro")) sawCover = true;
                }
                AssertTrue(sawCover, "Con una patrulla real cerca si puede prometerse cobertura");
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
            TestTypedEventBusCooldownAndTokenBucket();
            TestCooldownMatrixPurityAndWildcardPrefix();
            TestRateLimitRejectionKeepsCooldown();
            TestSpanishStreetRoundTripDeterministic();
            TestGunfireUnitLineSurvivesMissingVariant();
            TestSidechainDuckingAndStitchedSampleProvider();
            TestPluginLifecycleInitializeAgainAndFallbacks();
            TestMetricsReporterJsonAndTelemetry();
            TestRadioRealityBinderRequestsRealUnits();
            TestBackupArrivalNeverOnTop();
            TestAirAndFallbackUnitsBehaveRealistically();
            TestRadioOnlyAnnouncesRealUnits();
            TestAmbientChatterRequiresRealWorldState();
            Console.WriteLine("CSharp Tests PASSED: " + _passed + " assertions.");
            return 0;
        }
    }
}
