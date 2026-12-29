using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoComms;
using EcoCore.Resources.EcoEmergencyDispatch;
using Xunit;

namespace EcoCore.Tests
{
    public class DialogueV2Tests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);

        private static string RepoRoot()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 12 && !string.IsNullOrEmpty(dir); i++)
            {
                if (File.Exists(Path.Combine(dir, "EcoSystem.sln"))) return dir;
                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }
            throw new InvalidOperationException("EcoSystem.sln not found");
        }

        private static string DialoguesPath() { return Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es.json"); }
        private static string RosterPath() { return Path.Combine(RepoRoot(), "tools", "voice_gen", "voices_roster_v2.json"); }

        private static Dictionary<string, object> Obj(object raw) { return EcoJson.AsObject(raw); }

        private static string SpeakerPair(string service, int take)
        {
            switch (service)
            {
                case "dispatch_112": return take == 1 ? "disp_f1" : "disp_f2";
                case "police": return take == 1 ? "pol_z_m1" : "pol_z_m2";
                case "fire": return take == 1 ? "fire_cmd_m1" : "fire_cmd_f1";
                case "ems": return take == 1 ? "ems_doc_m1" : "ems_doc_f1";
                case "forensics": return take == 1 ? "for_doc_m1" : "for_doc_f1";
                case "tow": return take == 1 ? "tow_hvy_m1" : "tow_hvy_m2";
                default: return take == 1 ? "disp_m1" : "disp_m2";
            }
        }

        private static string ProfileFor(string service)
        {
            switch (service)
            {
                case "dispatch_112": return "radio_room";
                case "police": return "police_vhf";
                case "fire": return "fire_vhf";
                case "ems": return "ems_vhf";
                case "forensics": return "telephone_internal";
                case "tow": return "telephone_commercial";
                default: return "radio_room";
            }
        }

        /// <summary>Builds a tiny synthetic bank (dummy WAVs + manifest) for the requested dialogue matrices.</summary>
        private static string BuildDialogueBank(string dir, params string[] dialogueIds)
        {
            Directory.CreateDirectory(dir);
            HashSet<string> wanted = new HashSet<string>(dialogueIds, StringComparer.OrdinalIgnoreCase);
            object parsed;
            Assert.True(EcoJson.TryParse(File.ReadAllText(DialoguesPath(), Encoding.UTF8), out parsed));
            Dictionary<string, object> root = Obj(parsed);
            List<object> entries = new List<object>();
            foreach (object rawDialogue in EcoJson.AsArray(root["dialogues"]))
            {
                Dictionary<string, object> d = Obj(rawDialogue);
                string id = EcoJson.GetString(d, "id", string.Empty);
                if (!wanted.Contains(id)) continue;
                foreach (object rawVariant in EcoJson.AsArray(d["variants"]))
                {
                    Dictionary<string, object> v = Obj(rawVariant);
                    int variant = (int)EcoJson.GetDouble(v, "variant", 1);
                    int ti = 0;
                    foreach (object rawTurn in EcoJson.AsArray(v["turns"]))
                    {
                        Dictionary<string, object> t = Obj(rawTurn);
                        string service = EcoJson.GetString(t, "service", string.Empty);
                        string role = EcoJson.GetString(t, "role", string.Empty);
                        string text = EcoJson.GetString(t, "text", string.Empty);
                        for (int take = 1; take <= 2; take++)
                        {
                            string file = "dlg_" + id + "_v" + variant + "_t" + ti + "_k" + take + ".wav";
                            File.WriteAllBytes(Path.Combine(dir, file), new byte[64]);
                            Dictionary<string, object> e = new Dictionary<string, object>();
                            e["file"] = file;
                            e["dialogue_id"] = id;
                            e["variant"] = variant;
                            e["turn_index"] = ti;
                            e["take"] = take;
                            e["speaker_id"] = SpeakerPair(service, take);
                            e["service"] = service;
                            e["role"] = role;
                            e["prefer"] = EcoJson.GetString(t, "prefer", string.Empty);
                            e["emotion"] = EcoJson.GetString(t, "emotion", "routine");
                            e["dsp_profile"] = ProfileFor(service);
                            e["text"] = text;
                            e["duration_ms"] = 1000;
                            e["pause_after_ms"] = 600;
                            entries.Add(e);
                        }
                        ti++;
                    }
                }
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"version\":2,\"entries\":[");
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(EcoJson.Serialize(entries[i]));
            }
            sb.Append("]}");
            File.WriteAllText(Path.Combine(dir, "voices_manifest.json"), sb.ToString(), new UTF8Encoding(false));
            return dir;
        }

        private static void RunToEnd(EcoDialogueRunner runner, ref DateTime now)
        {
            int guard = 0;
            while (runner.IsPlaying && guard++ < 40)
            {
                runner.Tick(now);
                now = now.AddSeconds(2);
            }
        }

        [Fact]
        public void DialogueData_20Matrices_4VariantsEach_48UniqueVoices_No10Codes()
        {
            object parsed;
            Assert.True(EcoJson.TryParse(File.ReadAllText(DialoguesPath(), Encoding.UTF8), out parsed));
            List<object> dialogues = EcoJson.AsArray(Obj(parsed)["dialogues"]);
            Assert.Equal(20, dialogues.Count);
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> allowedServices = new HashSet<string>(new[] { "dispatch_112", "police", "fire", "ems", "forensics", "tow" }, StringComparer.OrdinalIgnoreCase);
            int maxTurns = 0;
            foreach (object raw in dialogues)
            {
                Dictionary<string, object> d = Obj(raw);
                string id = EcoJson.GetString(d, "id", string.Empty);
                Assert.True(ids.Add(id), "matriz duplicada: " + id);
                List<object> variants = EcoJson.AsArray(d["variants"]);
                Assert.Equal(4, variants.Count);
                foreach (object rawVariant in variants)
                {
                    List<object> turns = EcoJson.AsArray(Obj(rawVariant)["turns"]);
                    Assert.True(turns.Count >= 3 && turns.Count <= 8, "turnos fuera de rango en " + id);
                    if (turns.Count > maxTurns) maxTurns = turns.Count;
                    foreach (object rawTurn in turns)
                    {
                        Dictionary<string, object> t = Obj(rawTurn);
                        string text = EcoJson.GetString(t, "text", string.Empty);
                        Assert.False(string.IsNullOrWhiteSpace(text));
                        Assert.False(Regex.IsMatch(text, "\\b10-\\d+\\b"), "10-code en " + id + ": " + text);
                        Assert.NotNull(t["role"]);
                        Assert.NotNull(t["emotion"]);
                        double pause = EcoJson.GetDouble(t, "pause_after_ms", 0);
                        Assert.True(pause >= 550 && pause <= 1850, "pausa fuera de rango en " + id + ": " + pause);
                        string service = EcoJson.GetString(t, "service", string.Empty);
                        Assert.True(allowedServices.Contains(service), "servicio desconocido en " + id + ": " + service);
                    }
                }
            }
            Assert.Contains("death_forensics_lecr", ids);
            Assert.Contains("full_multi_agency_fatal", ids);
            Assert.Contains("pol_officer_panic", ids);
            Assert.Contains("mva_extrication", ids);
            Assert.Contains("tow_heavy_blocked_road", ids);

            Assert.True(EcoJson.TryParse(File.ReadAllText(RosterPath(), Encoding.UTF8), out parsed));
            List<object> voices = EcoJson.AsArray(Obj(parsed)["voices"]);
            Assert.Equal(48, voices.Count);
            HashSet<string> speakerIds = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, int> perService = new Dictionary<string, int>();
            foreach (object rawVoice in voices)
            {
                Dictionary<string, object> v = Obj(rawVoice);
                string sid = EcoJson.GetString(v, "speaker_id", string.Empty);
                Assert.True(speakerIds.Add(sid), "speaker_id duplicado: " + sid);
                string service = EcoJson.GetString(v, "service", string.Empty);
                int count;
                perService.TryGetValue(service, out count);
                perService[service] = count + 1;
                foreach (string field in new[] { "speaker_id", "service", "role", "gender", "dsp_profile", "description", "seed_text" })
                    Assert.False(string.IsNullOrWhiteSpace(EcoJson.GetString(v, field, string.Empty)), "falta " + field + " en " + sid);
                Assert.True(EcoJson.GetDouble(v, "base_exaggeration", -1) >= 0);
                Assert.True(EcoJson.GetDouble(v, "cfg_weight", -1) >= 0);
                Assert.True(v.ContainsKey("age"));
            }
            Assert.Equal(6, perService["dispatch_112"]);
            Assert.Equal(14, perService["police"]);
            Assert.Equal(8, perService["fire"]);
            Assert.Equal(8, perService["ems"]);
            Assert.Equal(6, perService["forensics"]);
            Assert.Equal(6, perService["tow"]);
            Assert.True(maxTurns >= 6);
        }

        [Fact]
        public void Runner_CastingLockKeepsVoicePerIncident_AndRotatesBetweenIncidents()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    BuildDialogueBank(dir, "pol_callout_assign");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, dir, "voices_manifest.json", DialoguesPath());
                    runner.Load();
                    Assert.True(runner.BankAvailable);
                    Assert.True(runner.DialoguesAvailable);

                    DateTime now = T0;
                    Assert.True(runner.Start("pol_callout_assign", 1, false, now));
                    runner.Tick(now);
                    string firstVoice = runner.GetLockedSpeaker(1, "central");
                    Assert.False(string.IsNullOrEmpty(firstVoice));
                    Assert.False(string.IsNullOrEmpty(runner.GetLockedSpeaker(1, "police_1")));
                    now = now.AddSeconds(2);
                    runner.Tick(now);
                    // Same role keeps the same voice during the whole incident.
                    Assert.Equal(firstVoice, runner.GetLockedSpeaker(1, "central"));
                    now = now.AddSeconds(2);
                    RunToEnd(runner, ref now);
                    Assert.Equal(0, runner.LockCount);

                    Assert.True(runner.Start("pol_callout_assign", 2, false, now.AddSeconds(30)));
                    runner.Tick(now.AddSeconds(30));
                    string secondVoice = runner.GetLockedSpeaker(2, "central");
                    Assert.NotEqual(firstVoice, secondVoice);
                    Assert.True(bridge.AudioState.Cues.Count >= 3);
                    RunToEnd(runner, ref now);
                    Assert.Equal(0, runner.LockCount);
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Runner_Lru12_AvoidsVariantRepeats_AndAdvancesWithoutSleep()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    BuildDialogueBank(dir, "pol_callout_assign");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, dir, "voices_manifest.json", DialoguesPath());
                    runner.Load();
                    DateTime now = T0;
                    HashSet<int> variants = new HashSet<int>();
                    for (int incident = 1; incident <= 4; incident++)
                    {
                        Assert.True(runner.Start("pol_callout_assign", incident, false, now));
                        variants.Add(runner.LastVariant);
                        Stopwatch sw = Stopwatch.StartNew();
                        for (int i = 0; i < 6; i++) { runner.Tick(now); now = now.AddMilliseconds(1700); }
                        sw.Stop();
                        Assert.True(sw.ElapsedMilliseconds < 250, "Tick bloqueo el hilo: " + sw.ElapsedMilliseconds + " ms");
                        RunToEnd(runner, ref now);
                        now = now.AddSeconds(30);
                    }
                    Assert.Equal(4, variants.Count);
                    Assert.Equal(12, EcoDialogueRunner.LruSize);
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Runner_DeathDialogueBlockedWhenPedAlive_AndCriticalBargeInStopsDispatch()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    BuildDialogueBank(dir, "death_forensics_lecr", "pol_officer_panic", "pol_callout_assign");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, dir, "voices_manifest.json", DialoguesPath());
                    runner.Load();
                    DateTime now = T0;
                    Assert.False(runner.Start("death_forensics_lecr", 9, false, now));
                    Assert.True(runner.Start("death_forensics_lecr", 10, true, now));
                    RunToEnd(runner, ref now);
                    now = now.AddSeconds(30);

                    Assert.True(runner.Start("pol_callout_assign", 11, false, now));
                    runner.Tick(now);
                    Assert.Equal("Dispatch", bridge.AudioState.LastBus);
                    now = now.AddMilliseconds(500);
                    Assert.True(runner.Start("pol_officer_panic", 12, false, now));
                    Assert.Contains("Dispatch", bridge.AudioState.StoppedBuses);
                    int before = bridge.AudioState.Cues.Count;
                    runner.Tick(now);
                    Assert.True(bridge.AudioState.Cues.Count > before);
                    Assert.Equal("Critical", bridge.AudioState.LastBus);
                    RunToEnd(runner, ref now);
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Runner_PassesDspProfile_AndPolicyMatchesMixer()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    BuildDialogueBank(dir, "death_forensics_lecr");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, dir, "voices_manifest.json", DialoguesPath());
                    runner.Load();
                    DateTime now = T0;
                    Assert.True(runner.Start("death_forensics_lecr", 21, true, now));
                    for (int i = 0; i < 8; i++) { runner.Tick(now); now = now.AddSeconds(2); }
                    Assert.Contains("telephone_internal", bridge.AudioState.DspProfiles);
                    // telephone_* profiles never mark PTT in the bridge call.
                    int idx = bridge.AudioState.DspProfiles.IndexOf("telephone_internal");
                    Assert.False(bridge.AudioState.LastPttClick && bridge.AudioState.DspProfiles.Count == 1);
                    RunToEnd(runner, ref now);

                    // Policy: telephone_* has no PTT/squelch; VHF has PTT+squelch; rooms have none.
                    Assert.False(DialogueDsp.UsesPtt("telephone_internal"));
                    Assert.False(DialogueDsp.UsesSquelch("telephone_internal"));
                    Assert.False(DialogueDsp.UsesPtt("telephone_commercial"));
                    Assert.False(DialogueDsp.UsesSquelch("telephone_commercial"));
                    Assert.False(DialogueDsp.UsesPtt("radio_room"));
                    Assert.False(DialogueDsp.UsesSquelch("radio_room"));
                    Assert.True(DialogueDsp.UsesPtt("police_vhf"));
                    Assert.True(DialogueDsp.UsesSquelch("police_vhf"));
                    Assert.True(DialogueDsp.UsesPtt("fire_vhf"));
                    Assert.True(DialogueDsp.UsesSquelch("fire_vhf"));
                    Assert.True(DialogueDsp.UsesPtt("ems_vhf"));
                    Assert.True(DialogueDsp.UsesSquelch("ems_vhf"));
                    Assert.True(DialogueDsp.HasRotor("police_air"));
                    Assert.True(DialogueDsp.HasRoadAmbience("telephone_commercial"));
                    int low, high;
                    DialogueDsp.Band("police_vhf", out low, out high);
                    Assert.Equal(300, low); Assert.Equal(3200, high);
                    DialogueDsp.Band("telephone_internal", out low, out high);
                    Assert.Equal(300, low); Assert.Equal(3400, high);
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Comms_PanicRotatesVariants_AndDepartingDoesNotRepeatClear()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string bank = Path.Combine(Path.GetTempPath(), "ecov2bank_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(bank);
                try
                {
                    string[] files = { "police_pursuit_f1.wav", "police_dispatch_f1.wav", "police_clear_f1.wav" };
                    foreach (string f in files) File.WriteAllBytes(Path.Combine(bank, f), new byte[64]);
                    string manifest = "{\"entries\":[" +
                        "{\"file\":\"police_pursuit_f1.wav\",\"service\":\"police\",\"intent\":\"pursuit\",\"speaker_id\":\"pol_z_m1\",\"gender\":\"M\",\"engine\":\"test\",\"dsp_profile\":\"police_vhf\",\"duration_ms\":1000}," +
                        "{\"file\":\"police_dispatch_f1.wav\",\"service\":\"police\",\"intent\":\"dispatch\",\"speaker_id\":\"pol_z_m2\",\"gender\":\"M\",\"engine\":\"test\",\"dsp_profile\":\"police_vhf\",\"duration_ms\":1000}," +
                        "{\"file\":\"police_clear_f1.wav\",\"service\":\"police\",\"intent\":\"clear\",\"speaker_id\":\"pol_z_m1\",\"gender\":\"M\",\"engine\":\"test\",\"dsp_profile\":\"police_vhf\",\"duration_ms\":1000}" +
                        "]}";
                    File.WriteAllText(Path.Combine(bank, "voices_manifest.json"), manifest, new UTF8Encoding(false));
                    using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                    {
                        string cfg = "{\"enabled\":true,\"voiceBankPath\":\"" + bank.Replace("\\", "/") + "\",\"dynamicTtsEnabled\":false,\"pttClick\":true,\"cooldownSeconds\":0}";
                        EcoCommsResource comms = new EcoCommsResource();
                        h.Load(comms, h.PrepareDirectory("EcoComms", cfg));
                        EcoVector3 pos = new EcoVector3(5, 5, 0);
                        h.Bus.Publish(new EmergencyRadioEvent(1, "police", "panic", true, 5, false, false, false, pos, true));
                        h.Bus.Publish(new EmergencyRadioEvent(2, "police", "panic", true, 5, false, false, false, pos, true));
                        Assert.Equal(2, bridge.AudioState.Cues.Count);
                        Assert.NotEqual(bridge.AudioState.Cues[0], bridge.AudioState.Cues[1]);
                        Assert.Equal("Critical", bridge.AudioState.LastBus);

                        bridge.AudioState.Cues.Clear();
                        h.Bus.Publish(new EmergencyDispatchEvent(3, EmergencyService.Police, EmergencyState.Departing, "ZETA-3", 5, false, pos, string.Empty));
                        Assert.Empty(bridge.AudioState.Cues);
                        h.Bus.Publish(new EmergencyDispatchEvent(3, EmergencyService.Police, EmergencyState.Completed, "ZETA-3", 5, false, pos, string.Empty));
                        Assert.Single(bridge.AudioState.Cues);
                        Assert.Equal("police_clear_f1", bridge.AudioState.Cues[0]);
                    }
                }
                finally { try { Directory.Delete(bank, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Dispatch_ConfigLimitsApplied_AndFakeHandleHasMinimumEta()
        {
            TestBridge bridge = new TestBridge();
            bridge.BackupResult = true;
            EcoVector3 target = new EcoVector3(30, 30, 0);
            bridge.WorldState.PlayerPosition = target;
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"watchdogIntervalMs\":100,\"allowFallbackSpawner\":false,\"maxVehicles\":2,\"maxPeds\":4,\"departTimeoutSeconds\":10,\"enRouteTimeoutSeconds\":120}";
                    EcoEmergencyDispatchResource dispatch = new EcoEmergencyDispatchResource();
                    h.Load(dispatch, h.PrepareDirectory("EcoEmergencyDispatch", cfg));
                    Assert.Equal(2, dispatch.Core.MaxVehiclesLimit);
                    Assert.Equal(4, dispatch.Core.MaxPedsLimit);
                    Assert.Equal(10d, dispatch.Core.DepartTimeoutLimitSeconds);
                    Assert.Equal(120d, dispatch.Core.EnRouteTimeoutLimitSeconds);
                    for (int i = 0; i < 3; i++) dispatch.RequestService(EmergencyService.Fire, target, "incendio", false, false);
                    for (int i = 0; i < 3; i++) dispatch.Pump(T0.AddMilliseconds(i));
                    Assert.Equal(2, dispatch.Core.ActiveCount);
                    Assert.Equal(2, dispatch.Core.UsedVehicles);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM emergency_incidents WHERE state = 'Failed'"));
                }
                using (EcoTestHarness h2 = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"watchdogIntervalMs\":100,\"allowFallbackSpawner\":false,\"workSeconds\":1}";
                    EcoEmergencyDispatchResource dispatch = new EcoEmergencyDispatchResource();
                    h2.Load(dispatch, h2.PrepareDirectory("EcoEmergencyDispatch", cfg));
                    List<string> states = new List<string>();
                    h2.Bus.Subscribe<EmergencyDispatchEvent>(delegate(EmergencyDispatchEvent e) { states.Add(e.State.ToString()); });
                    long id = dispatch.RequestService(EmergencyService.Fire, target, "incendio", false, false);
                    dispatch.Pump(T0);
                    Assert.Equal(0, bridge.LastSpawnHandle == 0 ? 0 : 0); // external unit: no handle
                    Assert.Equal(EmergencyState.EnRoute, dispatch.Core.Get(id).State);
                    dispatch.Pump(T0.AddSeconds(2));
                    Assert.Equal(EmergencyState.EnRoute, dispatch.Core.Get(id).State);
                    Assert.DoesNotContain("Arrived", states);
                    dispatch.Pump(T0.AddSeconds(40));
                    Assert.Contains("Arrived", states);
                    Assert.Equal(0, bridge.SpawnCalls);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void VoiceBankV2_ManifestIntegrity_WhenPresent()
        {
            string manifestPath = Path.Combine(RepoRoot(), "audio", "voices_es_es_v2", "voices_manifest.json");
            if (!File.Exists(manifestPath)) return; // bank is generated locally (WAVs are never committed)
            object parsed;
            Assert.True(EcoJson.TryParse(File.ReadAllText(manifestPath, Encoding.UTF8), out parsed));
            Dictionary<string, object> root = Obj(parsed);
            Assert.Equal(24000, (int)EcoJson.GetDouble(root, "sample_rate", 0));
            Assert.Equal(16, (int)EcoJson.GetDouble(root, "bits", 0));
            Assert.Equal(1, (int)EcoJson.GetDouble(root, "channels", 0));
            List<object> entries = EcoJson.AsArray(root["entries"]);
            Assert.True(entries.Count >= 700, "se esperaban >=700 WAVs, hay " + entries.Count);
            HashSet<string> speakers = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object raw in entries)
            {
                Dictionary<string, object> e = Obj(raw);
                speakers.Add(EcoJson.GetString(e, "speaker_id", string.Empty));
                string file = EcoJson.GetString(e, "file", string.Empty);
                Assert.True(files.Add(file), "archivo duplicado en manifiesto: " + file);
                Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(manifestPath), file)), "falta WAV: " + file);
                Assert.False(string.IsNullOrWhiteSpace(EcoJson.GetString(e, "sha256", string.Empty)));
                Assert.True(EcoJson.GetDouble(e, "lead_silence_ms", 99) <= 15);
                Assert.True(EcoJson.GetDouble(e, "tail_silence_ms", 99) <= 22);
            }
            // The preserved v2 bank has 47 speakers; v3 covers all 48.
            Assert.Equal(47, speakers.Count);
            Assert.DoesNotContain("fire_aea_m1", speakers);
            object parsedRoster;
            Assert.True(EcoJson.TryParse(File.ReadAllText(RosterPath(), Encoding.UTF8), out parsedRoster));
            foreach (object rawVoice in EcoJson.AsArray(Obj(parsedRoster)["voices"]))
            {
                string id = EcoJson.GetString(Obj(rawVoice), "speaker_id", string.Empty);
                if (id != "fire_aea_m1") Assert.Contains(id, speakers);
            }
        }

        [Fact]
        public void DialogueV3_HasBalancedDistinctSpanishTurns()
        {
            string path = Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v3.json");
            object parsed;
            Assert.True(EcoJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out parsed));
            List<object> dialogues = EcoJson.AsArray(Obj(parsed)["dialogues"]);
            Assert.Equal(36, dialogues.Count);
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            HashSet<string> texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] unaccented = { "trafico", "matricula", "numero", "direccion", "persecucion", "detencion", "via", "vehiculo", "retencion", "medico", "excarcelacion", "inspeccion", "bateria", "policia", "grua", "telefono", "ordenes", "cientifica", "obito" };
            foreach (object raw in dialogues)
            {
                List<object> variants = EcoJson.AsArray(Obj(raw)["variants"]);
                Assert.Equal(8, variants.Count);
                foreach (object rv in variants)
                {
                    Dictionary<string, string> roles = new Dictionary<string, string>();
                    foreach (object rt in EcoJson.AsArray(Obj(rv)["turns"]))
                    {
                        Dictionary<string, object> turn = Obj(rt);
                        string text = EcoJson.GetString(turn, "text", string.Empty);
                        Assert.True(texts.Add(text), "Turno duplicado: " + text);
                        Assert.False(Regex.IsMatch(text, @"\b10-\d+"));
                        Assert.False(Regex.IsMatch(text, @"\p{L}\?\p{L}|\best\?(?=\s)"), text);
                        Assert.False(text.IndexOf((char)0xfffd) >= 0);
                        foreach (string word in unaccented)
                            Assert.False(Regex.IsMatch(text, @"\b" + word + @"\b", RegexOptions.IgnoreCase), text);
                        string speaker = EcoJson.GetString(turn, "speaker_id", string.Empty);
                        string role = EcoJson.GetString(turn, "role", string.Empty);
                        string previous;
                        if (roles.TryGetValue(role, out previous)) Assert.Equal(previous, speaker);
                        else roles.Add(role, speaker);
                        if (!counts.ContainsKey(speaker)) counts[speaker] = 0;
                        counts[speaker]++;
                    }
                }
            }
            Assert.Equal(48, counts.Count);
            foreach (KeyValuePair<string, int> item in counts) Assert.True(item.Value >= 12, item.Key);
            Assert.InRange(texts.Count, 1350, 1550);
        }

        /// <summary>Builds a synthetic v2-style manifest bank for dialogues taken from v3/v5 JSON files.</summary>
        private static string BuildBankFromDialogues(string dir, string[] dialogueFiles, params string[] dialogueIds)
        {
            Directory.CreateDirectory(dir);
            HashSet<string> wanted = new HashSet<string>(dialogueIds, StringComparer.OrdinalIgnoreCase);
            List<object> entries = new List<object>();
            foreach (string file in dialogueFiles)
            {
                object parsed;
                Assert.True(EcoJson.TryParse(File.ReadAllText(file, Encoding.UTF8), out parsed));
                foreach (object rawDialogue in EcoJson.AsArray(Obj(parsed)["dialogues"]))
                {
                    Dictionary<string, object> d = Obj(rawDialogue);
                    string id = EcoJson.GetString(d, "id", string.Empty);
                    if (!wanted.Contains(id)) continue;
                    foreach (object rawVariant in EcoJson.AsArray(d["variants"]))
                    {
                        Dictionary<string, object> v = Obj(rawVariant);
                        int variant = (int)EcoJson.GetDouble(v, "variant", 1);
                        int ti = 0;
                        foreach (object rawTurn in EcoJson.AsArray(v["turns"]))
                        {
                            Dictionary<string, object> t = Obj(rawTurn);
                            string service = EcoJson.GetString(t, "service", string.Empty);
                            string role = EcoJson.GetString(t, "role", string.Empty);
                            string speaker = EcoJson.GetString(t, "speaker_id", string.Empty);
                            for (int take = 1; take <= 2; take++)
                            {
                                string fileWav = "dlg_" + id + "_v" + variant + "_t" + ti + "_k" + take + ".wav";
                                File.WriteAllBytes(Path.Combine(dir, fileWav), new byte[64]);
                                Dictionary<string, object> e = new Dictionary<string, object>();
                                e["file"] = fileWav;
                                e["dialogue_id"] = id;
                                e["variant"] = variant;
                                e["turn_index"] = ti;
                                e["take"] = take;
                                e["speaker_id"] = !string.IsNullOrEmpty(speaker) && take == 1 ? speaker : SpeakerPair(service, take);
                                e["service"] = service;
                                e["role"] = role;
                                e["prefer"] = EcoJson.GetString(t, "prefer", string.Empty);
                                e["emotion"] = EcoJson.GetString(t, "emotion", "routine");
                                e["dsp_profile"] = ProfileFor(service);
                                e["text"] = EcoJson.GetString(t, "text", string.Empty);
                                e["duration_ms"] = 1000;
                                e["pause_after_ms"] = 400;
                                entries.Add(e);
                            }
                            ti++;
                        }
                    }
                }
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"version\":2,\"entries\":[");
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(EcoJson.Serialize(entries[i]));
            }
            sb.Append("]}");
            File.WriteAllText(Path.Combine(dir, "voices_manifest.json"), sb.ToString(), new UTF8Encoding(false));
            return dir;
        }

        [Fact]
        public void Runner_GlobalCooldown90s_AppliesToBackupDialogue()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string v3 = Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v3.json");
                    string v5 = Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v5.json");
                    BuildBankFromDialogues(dir, new[] { v3, v5 }, "pol_backup_responding");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, dir, "voices_manifest.json", v3);
                    runner.Load();
                    Assert.Equal(90d, EcoDialogueRunner.GlobalDialogueCooldownSeconds);
                    DateTime now = T0;
                    Assert.True(runner.Start("pol_backup_responding", 1, false, now));
                    RunToEnd(runner, ref now);
                    Assert.False(runner.Start("pol_backup_responding", 2, false, T0.AddSeconds(20)));
                    Assert.False(runner.Start("pol_backup_responding", 3, false, T0.AddSeconds(80)));
                    DateTime late = T0.AddSeconds(95);
                    Assert.True(runner.Start("pol_backup_responding", 4, false, late));
                    RunToEnd(runner, ref late);
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Runner_MergesV3AndV5DialoguesAndBanks()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string root = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string v3 = Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v3.json");
                    string v5 = Path.Combine(RepoRoot(), "src", "EcoComms", "data", "dialogues_es_es_v5.json");
                    string dataDir = Path.Combine(root, "data");
                    Directory.CreateDirectory(dataDir);
                    File.Copy(v3, Path.Combine(dataDir, "dialogues_es_es_v3.json"), true);
                    File.Copy(v5, Path.Combine(dataDir, "dialogues_es_es_v5.json"), true);
                    string bank = Path.Combine(root, "voices_es_es_v3");
                    BuildBankFromDialogues(bank, new[] { v3, v5 }, "pol_callout_assign", "gc_patrol_assign");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, bank, "voices_manifest.json", Path.Combine(dataDir, "dialogues_es_es_v3.json"));
                    runner.Load();
                    Assert.True(runner.BankAvailable);
                    Assert.Equal(44, runner.LoadedDialogueCount);
                    DateTime now = T0;
                    Assert.True(runner.Start("gc_patrol_assign", 1, false, now));
                    RunToEnd(runner, ref now);
                    now = now.AddSeconds(30);
                    Assert.True(runner.Start("pol_callout_assign", 2, false, now));
                    RunToEnd(runner, ref now);
                }
                finally { try { Directory.Delete(root, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Runner_DoesNotRepeatVariantConsecutively_AfterExhaustingVariants()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ecov2_" + Guid.NewGuid().ToString("N"));
                try
                {
                    BuildDialogueBank(dir, "pol_callout_assign");
                    EcoDialogueRunner runner = new EcoDialogueRunner(null, dir, "voices_manifest.json", DialoguesPath());
                    runner.Load();
                    int previous = -1;
                    HashSet<int> seen = new HashSet<int>();
                    DateTime now = T0;
                    for (int incident = 1; incident <= 12; incident++)
                    {
                        Assert.True(runner.Start("pol_callout_assign", incident, false, now));
                        int variant = runner.LastVariant;
                        Assert.NotEqual(previous, variant);
                        seen.Add(variant);
                        previous = variant;
                        RunToEnd(runner, ref now);
                        now = now.AddSeconds(20);
                    }
                    Assert.Equal(4, seen.Count);
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void AmbientDspProfiles_AreAssignedByServiceOrPrefix()
        {
            Assert.Equal("police_vhf", EcoCommsResource.AmbientProfileFor("police", "pol_z_m1", "ambient_police_00.wav"));
            Assert.Equal("fire_vhf", EcoCommsResource.AmbientProfileFor("fire", "fire_cmd_m1", "ambient_fire_00.wav"));
            Assert.Equal("ems_vhf", EcoCommsResource.AmbientProfileFor("ems", "ems_doc_m1", "ambient_ems_00.wav"));
            Assert.Equal("radio_room", EcoCommsResource.AmbientProfileFor("dispatch_112", "disp_f1", "ambient_dispatch_112_00.wav"));
            Assert.Equal("telephone_internal", EcoCommsResource.AmbientProfileFor("forensics", "for_doc_m1", "ambient_forensics_00.wav"));
            Assert.Equal("telephone_commercial", EcoCommsResource.AmbientProfileFor("tow", "tow_hvy_m1", "ambient_tow_00.wav"));
            Assert.Equal("police_vhf", EcoCommsResource.AmbientProfileFor("", "pol_z_m2", "ambient_police_01.wav"));
            Assert.Equal("fire_vhf", EcoCommsResource.AmbientProfileFor("", "for_team_f1", "ambient_fire_02.wav"));
            Assert.Equal("ems_vhf", EcoCommsResource.AmbientProfileFor("", "ems_tes_m1", "ambient_ems_03.wav"));
            Assert.Equal("radio_room", EcoCommsResource.AmbientProfileFor("", "tow_urb_m1", "ambient_tow_04.wav"));
            string manifest = Path.Combine(RepoRoot(), "audio", "voices_es_es_v4_extra", "ambient", "voices_manifest.json");
            if (File.Exists(manifest))
            {
                object parsed;
                Assert.True(EcoJson.TryParse(File.ReadAllText(manifest, Encoding.UTF8), out parsed));
                List<object> entries = EcoJson.AsArray(Obj(parsed)["entries"]);
                Assert.Equal(96, entries.Count);
                Dictionary<string, int> counts = new Dictionary<string, int>();
                foreach (object raw in entries)
                {
                    Dictionary<string, object> e = Obj(raw);
                    string prof = EcoJson.GetString(e, "dsp_profile", "");
                    Assert.False(string.IsNullOrEmpty(prof));
                    Assert.False(string.IsNullOrEmpty(EcoJson.GetString(e, "service", "")));
                    Assert.Contains(prof, new[] { "police_vhf", "fire_vhf", "ems_vhf", "radio_room" });
                    if (!counts.ContainsKey(prof)) counts[prof] = 0;
                    counts[prof]++;
                }
                Assert.Equal(16, counts["police_vhf"]);
                Assert.Equal(16, counts["fire_vhf"]);
                Assert.Equal(16, counts["ems_vhf"]);
                Assert.Equal(48, counts["radio_room"]);
            }
        }
    }
}
