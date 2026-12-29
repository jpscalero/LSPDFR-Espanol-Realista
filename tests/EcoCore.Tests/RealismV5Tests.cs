using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoComms;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class RealismV5Tests
    {
        private static readonly DateTime T0 = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        private sealed class SeqAudioBridge : IEcoAudioBridge, IEcoSequenceAudioBridge
        {
            public readonly List<string> Cues = new List<string>();
            public readonly List<string[]> Sequences = new List<string[]>();
            public readonly List<string> DspProfiles = new List<string>();
            public EcoAudioBus? BusyBus;
            public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick = false)
            { return PlayCue(id, path, bus, ttlMs, durationHintMs, pttClick, null); }
            public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick, string dspProfile)
            { Cues.Add(id); DspProfiles.Add(dspProfile ?? string.Empty); return true; }
            public bool PlayCue3D(string id, string path, EcoVector3 sourcePos, float maxDistance, int ttlMs, int durationHintMs = 1200)
            { Cues.Add(id); return true; }
            public bool PlaySequence(string id, string[] paths, EcoAudioBus bus, int ttlMs, int durationHintMs, string dspProfile, float gain, int crossfadeMs)
            { Sequences.Add(paths ?? new string[0]); DspProfiles.Add(dspProfile ?? string.Empty); return true; }
            public void StopBus(EcoAudioBus bus) { if (BusyBus == bus) BusyBus = null; }
            public void SetAvoidOverlap(bool enabled) { }
            public void SetPushToTalk(bool active) { }
            public bool IsBusActive(EcoAudioBus bus) { return BusyBus == bus; }
        }

        private sealed class ZoneLspdfrBridge : ILspdfrBridge, IEcoZoneContext
        {
            private readonly TestBridge _inner = new TestBridge();
            public readonly SeqAudioBridge SeqAudio = new SeqAudioBridge();
            public string ZoneCode = "ZANCUDO";
            public string GetPlayerZoneCode() { return ZoneCode; }
            public ILspdfrGame Game { get { return _inner.Game; } }
            public ILspdfrWorld World { get { return _inner.World; } }
            public ILspdfrPed Ped { get { return _inner.Ped; } }
            public ILspdfrVehicle Vehicle { get { return _inner.Vehicle; } }
            public IEcoAudioBridge Audio { get { return SeqAudio; } }
            public bool RegisterCallout(Type calloutType) { return _inner.RegisterCallout(calloutType); }
            public bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error)
            { return _inner.RequestBackup(position, responseType, unitType, out error); }
            public bool IsKeyPressed(EcoKey key) { return _inner.IsKeyPressed(key); }
            public IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius) { return _inner.GetNearbyVehicles(radius); }
            public bool SetPlayerVehicleSirenSilent(bool silent) { return _inner.SetPlayerVehicleSirenSilent(silent); }
            public bool IsPlayerVehicleSirenOn { get { return _inner.IsPlayerVehicleSirenOn; } }
            public bool ArePlayerVehicleLightsOn { get { return _inner.ArePlayerVehicleLightsOn; } }
            public bool IsPlayerArmed { get { return _inner.IsPlayerArmed; } }
            public float GetPlayerVehicleSpeedMps() { return _inner.GetPlayerVehicleSpeedMps(); }
            public EcoVector3 GetPlayerForwardVector() { return _inner.GetPlayerForwardVector(); }
            public string GetCurrentZoneName() { return _inner.GetCurrentZoneName(); }
            public string GetCurrentAgencyZone() { return _inner.GetCurrentAgencyZone(); }
            public bool PlayRadioAudioCue(string cueId) { return _inner.PlayRadioAudioCue(cueId); }
            public bool DrawHudText(string id, string text, float x, float y, float scale) { return _inner.DrawHudText(id, text, x, y, scale); }
            public bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error)
            { return _inner.SpawnEmergencyUnit(service, modelCandidates, spawnPos, targetPos, out handle, out error); }
            public bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid)
            { return _inner.GetEntityState(handle, out pos, out speedMps, out isValid); }
            public bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps) { return _inner.TaskUnitDriveTo(handle, targetPos, speedMps); }
            public bool DismissEmergencyUnit(int handle) { return _inner.DismissEmergencyUnit(handle); }
            public bool IsModelAvailable(string modelName) { return _inner.IsModelAvailable(modelName); }
            public bool IsPedDead(int handle) { return _inner.IsPedDead(handle); }
        }

        private static string RepoRoot()
        {
            DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "EcoSystem.sln"))) dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("EcoSystem.sln");
            return dir.FullName;
        }

        [Fact]
        public void DialogueV5_IsValidSpanishAndContainsGuardiaCivilAndLocalMatrices()
        {
            string v5Path = Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v5.json");
            Assert.True(File.Exists(v5Path));
            Dictionary<string, object> root = EcoJson.AsObject(EcoJson.Parse(File.ReadAllText(v5Path, Encoding.UTF8)));
            List<object> dialogues = EcoJson.AsArray(root["dialogues"]);
            Assert.Equal(8, dialogues.Count);
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object raw in dialogues)
            {
                Dictionary<string, object> dlg = EcoJson.AsObject(raw);
                string id = EcoJson.GetString(dlg, "id", string.Empty);
                ids.Add(id);
                foreach (object rv in EcoJson.AsArray(dlg["variants"]))
                {
                    foreach (object rt in EcoJson.AsArray(EcoJson.AsObject(rv)["turns"]))
                    {
                        string text = EcoJson.GetString(EcoJson.AsObject(rt), "text", string.Empty);
                        Assert.False(string.IsNullOrWhiteSpace(text));
                        Assert.False(Regex.IsMatch(text, @"\b10-\d+"));
                    }
                }
            }
            foreach (string expected in new[] { "gc_patrol_assign", "gc_traffic_stop_highway", "gc_pursuit_county", "pol_local_disturbance", "pol_pursuit_visual_update", "pol_contraband_found", "pol_backup_responding", "eco_station_greeting" })
                Assert.Contains(expected, ids);
        }

        [Fact]
        public void DialogueRunner_QueuesOnePendingDialogue_AndPlaysV5AfterV3Finishes()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (TempDirectory root = new TempDirectory())
                {
                    string dataDir = Path.Combine(root.Path, "data");
                    string audioDir = Path.Combine(root.Path, "audio");
                    string v3Dir = Path.Combine(audioDir, "voices_es_es_v3");
                    string v5Dir = Path.Combine(audioDir, "voices_es_es_v5");
                    Directory.CreateDirectory(dataDir);
                    Directory.CreateDirectory(v3Dir);
                    Directory.CreateDirectory(v5Dir);
                    File.Copy(Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v3.json"), Path.Combine(dataDir, "dialogues_es_es_v3.json"));
                    File.Copy(Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v5.json"), Path.Combine(dataDir, "dialogues_es_es_v5.json"));

                    File.WriteAllBytes(Path.Combine(v3Dir, "v3_t0.wav"), new byte[64]);
                    List<string> v3Entries = new List<string>();
                    for (int v = 1; v <= 8; v++)
                        v3Entries.Add("{\"file\":\"v3_t0.wav\",\"dialogue_id\":\"pol_callout_assign\",\"variant\":" + v + ",\"turn_index\":0,\"take\":1,\"speaker_id\":\"disp_f1\",\"service\":\"dispatch_112\",\"role\":\"central\",\"dsp_profile\":\"radio_room\",\"duration_ms\":800,\"pause_after_ms\":200}");
                    File.WriteAllText(Path.Combine(v3Dir, "voices_manifest.json"),
                        "{\"version\":3,\"failed\":0,\"generated\":" + v3Entries.Count + ",\"expected_turns\":" + v3Entries.Count + ",\"entries\":[" + string.Join(",", v3Entries) + "]}",
                        new UTF8Encoding(false));

                    File.WriteAllBytes(Path.Combine(v5Dir, "v5_gc_t0.wav"), new byte[64]);
                    List<string> v5Entries = new List<string>();
                    for (int v = 1; v <= 2; v++)
                        v5Entries.Add("{\"file\":\"v5_gc_t0.wav\",\"dialogue_id\":\"gc_patrol_assign\",\"variant\":" + v + ",\"turn_index\":0,\"take\":1,\"speaker_id\":\"disp_f1\",\"service\":\"dispatch_112\",\"role\":\"central\",\"dsp_profile\":\"radio_room\",\"duration_ms\":800,\"pause_after_ms\":200}");
                    File.WriteAllText(Path.Combine(v5Dir, "voices_manifest.json"),
                        "{\"version\":5,\"entries\":[" + string.Join(",", v5Entries) + "]}",
                        new UTF8Encoding(false));

                    EcoDialogueRunner runner = new EcoDialogueRunner(null, v3Dir, "voices_manifest.json", Path.Combine(dataDir, "dialogues_es_es_v3.json"));
                    runner.Load();
                    Assert.Equal(44, runner.LoadedDialogueCount);

                    DateTime now = T0;
                    Assert.True(runner.Start("pol_callout_assign", 1, false, now));
                    runner.Tick(now);
                    Assert.False(runner.Start("gc_patrol_assign", 2, false, now.AddMilliseconds(100)));
                    Assert.Equal(new[] { "v3_t0.wav" }, bridge.AudioState.Cues.ToArray());

                    now = now.AddMilliseconds(1100);
                    runner.Tick(now);
                    runner.Tick(now.AddMilliseconds(1));
                    Assert.Contains("v5_gc_t0.wav", bridge.AudioState.Cues);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Comms_LoadsSupplementaryIntents_RoutesStatusAndRuralAndGracefulPlates()
        {
            ZoneLspdfrBridge bridge = new ZoneLspdfrBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"voiceBankPath\":\"audio/voices_es_es_v3\",\"dialogueLocale\":\"es_es\",\"dynamicTtsEnabled\":false,\"cooldownSeconds\":0}";
                    string commsDir = h.PrepareDirectory("EcoComms", cfg);
                    string dataRoot = Path.GetFullPath(Path.Combine(commsDir, "..", ".."));
                    string v3Dir = Path.Combine(dataRoot, "audio", "voices_es_es_v3");
                    string v5Dir = Path.Combine(dataRoot, "audio", "voices_es_es_v5");
                    string stitchDir = Path.Combine(dataRoot, "audio", "voices_es_es_v4_extra", "stitch");
                    Directory.CreateDirectory(v3Dir);
                    Directory.CreateDirectory(v5Dir);
                    Directory.CreateDirectory(stitchDir);

                    File.WriteAllBytes(Path.Combine(v3Dir, "v3_only.wav"), new byte[64]);
                    File.WriteAllText(Path.Combine(v3Dir, "voices_manifest.json"),
                        "{\"version\":3,\"failed\":0,\"generated\":1,\"expected_turns\":1,\"entries\":[{\"file\":\"v3_only.wav\",\"dialogue_id\":\"pol_callout_assign\",\"variant\":1,\"turn_index\":0,\"speaker_id\":\"disp_f1\",\"service\":\"dispatch_112\",\"intent\":\"\",\"dsp_profile\":\"radio_room\",\"duration_ms\":500}]}",
                        new UTF8Encoding(false));

                    File.WriteAllBytes(Path.Combine(v5Dir, "v5_status_avail.wav"), new byte[64]);
                    File.WriteAllBytes(Path.Combine(v5Dir, "v5_amb_gc.wav"), new byte[64]);
                    File.WriteAllText(Path.Combine(v5Dir, "voices_manifest.json"),
                        "{\"version\":5,\"entries\":[" +
                        "{\"file\":\"v5_status_avail.wav\",\"service\":\"dispatch_112\",\"intent\":\"status_available\",\"speaker_id\":\"disp_m1\",\"dsp_profile\":\"radio_room\",\"duration_ms\":700}," +
                        "{\"file\":\"v5_amb_gc.wav\",\"service\":\"police\",\"intent\":\"ambient\",\"speaker_id\":\"pol_z_m3\",\"dsp_profile\":\"police_vhf\",\"duration_ms\":700}" +
                        "]}",
                        new UTF8Encoding(false));

                    string[] stitchKeys = { "prefix_plate", "digit_1", "letter_a", "digit_2", "suffix_confirm" };
                    foreach (string k in stitchKeys) File.WriteAllBytes(Path.Combine(stitchDir, k + ".wav"), new byte[64]);
                    string entries = string.Join(",", stitchKeys.Select(k => "{\"key\":\"" + k + "\",\"file\":\"" + k + ".wav\"}"));
                    File.WriteAllText(Path.Combine(stitchDir, "voices_manifest.json"), "{\"entries\":[" + entries + "]}", new UTF8Encoding(false));

                    EcoCommsResource comms = new EcoCommsResource();
                    h.Load(comms, commsDir);

                    Assert.True(comms.BankEntryCount >= 3);
                    h.Bus.Publish(new UnitStatusChangedEvent("Z-01", "Available", "Disponible", "Busy"));
                    Assert.Contains("v5_status_avail", bridge.SeqAudio.Cues);

                    bridge.SeqAudio.Sequences.Clear();
                    h.Bus.Publish(new TrafficStopStartedEvent("1A2", "ZANCUDO", "Guardia", "turismo", "azul"));
                    Assert.Single(bridge.SeqAudio.Sequences);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void VoiceBankV5_ManifestIntegrity_WhenPresent()
        {
            string manifestPath = Path.Combine(RepoRoot(), "audio", "voices_es_es_v5", "voices_manifest.json");
            if (!File.Exists(manifestPath)) return;
            Dictionary<string, object> root = EcoJson.AsObject(EcoJson.Parse(File.ReadAllText(manifestPath, Encoding.UTF8)));
            Assert.Equal(5, (int)EcoJson.GetDouble(root, "version", 0));
            Assert.Equal(0, (int)EcoJson.GetDouble(root, "failed", 1));
            int expected = (int)EcoJson.GetDouble(root, "expected_turns", 0);
            Assert.Equal(expected, (int)EcoJson.GetDouble(root, "generated", 0));
            Assert.True(expected >= 100);
            foreach (object raw in EcoJson.AsArray(root["entries"]))
            {
                Dictionary<string, object> e = EcoJson.AsObject(raw);
                string file = EcoJson.GetString(e, "file", string.Empty);
                Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(manifestPath), file)), "falta WAV v5: " + file);
                Assert.True(EcoJson.GetDouble(e, "lead_silence_ms", 99) <= 15);
                Assert.True(EcoJson.GetDouble(e, "tail_silence_ms", 99) <= 22);
            }
        }
    }
}
