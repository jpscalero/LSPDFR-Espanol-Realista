using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoComms;
using EcoCore.Resources.EcoEmergencyDispatch;
using EcoCore.Resources.EcoRadio;
using EcoCore.Resources.EcoScene;
using EcoCore.Resources.EcoVoiceAI;
using Xunit;

namespace EcoCore.Tests
{
    public class EmergencyPhase5Tests
    {
        private static string FindBankDir()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "audio", "voices_es_es", "voices_manifest.json");
                if (File.Exists(candidate)) return Path.GetDirectoryName(candidate).Replace('\\', '/');
                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }
            throw new InvalidOperationException("audio/voices_es_es/voices_manifest.json not found");
        }

        private static string RepoRoot()
        {
            return Directory.GetParent(Directory.GetParent(FindBankDir()).FullName).FullName;
        }

        private static readonly DateTime T0 = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Comms_PlaysBankPhraseWithRealPath_CoherenceAndBuses()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string bank = FindBankDir();
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"voiceBankPath\":\"" + bank + "\",\"dynamicTtsEnabled\":false,\"pttClick\":true,\"cooldownSeconds\":0}";
                    EcoCommsResource comms = new EcoCommsResource();
                    h.Load(comms, h.PrepareDirectory("EcoComms", cfg));
                    Assert.Equal(210, comms.BankEntryCount);
                    EcoVector3 pos = new EcoVector3(10, 10, 0);

                    // Coherent dispatch: Dispatch bus + PTT click + absolute WAV path.
                    h.Bus.Publish(new EmergencyDispatchEvent(1, EmergencyService.Ems, EmergencyState.Dispatched, "SVA-1", 150, false, pos));
                    Assert.Single(bridge.AudioState.Cues);
                    Assert.True(bridge.AudioState.LastPttClick);
                    Assert.Equal("Dispatch", bridge.AudioState.LastBus);
                    Assert.True(Path.IsPathRooted(bridge.AudioState.Paths[0]));
                    Assert.True(File.Exists(bridge.AudioState.Paths[0]));

                    // Distance > 25 m: "working" is rejected by coherence, no new cue.
                    int before = bridge.AudioState.Cues.Count;
                    h.Bus.Publish(new EmergencyDispatchEvent(1, EmergencyService.Ems, EmergencyState.Working, "SVA-1", 80, false, pos));
                    Assert.Equal(before, bridge.AudioState.Cues.Count);

                    // PedIsDead=false: "forensics" and "deceased" never play.
                    h.Bus.Publish(new EmergencyRadioEvent(2, "ems", "deceased", false, 5, false, false, false, pos, true));
                    h.Bus.Publish(new EmergencyRadioEvent(2, "forensics", "forensics", false, 5, false, false, false, pos, true));
                    Assert.Equal(before, bridge.AudioState.Cues.Count);

                    // At scene with dead ped: ems Working -> deceased cue; forensics -> forensics cue.
                    h.Bus.Publish(new EmergencyDispatchEvent(3, EmergencyService.Ems, EmergencyState.Working, "SVA-3", 8, true, pos));
                    Assert.Equal(before + 1, bridge.AudioState.Cues.Count);
                    h.Bus.Publish(new EmergencyDispatchEvent(4, EmergencyService.Forensics, EmergencyState.Working, "FUN-4", 8, true, pos));
                    Assert.Equal(before + 2, bridge.AudioState.Cues.Count);

                    // Panic -> Critical; scene with position -> PlayCue3D.
                    h.Bus.Publish(new EmergencyRadioEvent(5, "police", "panic", true, 10, false, false, false, pos, true));
                    Assert.Equal("Critical", bridge.AudioState.LastBus);
                    h.Bus.Publish(new EmergencyRadioEvent(6, "scene", "arrive", false, 5, false, false, false, pos, true));
                    Assert.True(bridge.AudioState.Scene3DCalled);
                    Assert.True(File.Exists(bridge.AudioState.Paths[bridge.AudioState.Paths.Count - 1]));

                    // LRU: 7 police dispatch phrases do not repeat inside the first cycle.
                    bridge.AudioState.Cues.Clear();
                    for (int i = 10; i < 17; i++)
                        h.Bus.Publish(new EmergencyRadioEvent(i, "police", "dispatch", false, 50, false, false, false, pos, false));
                    Assert.Equal(7, bridge.AudioState.Cues.Count);
                    Assert.Equal(7, new HashSet<string>(bridge.AudioState.Cues).Count);

                    h.Manager.UnloadAll();
                    Assert.Equal(0, h.Bus.CountSubscribers<EmergencyDispatchEvent>());
                    Assert.Equal(0, h.Bus.CountSubscribers<EmergencyRadioEvent>());
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Comms_DynamicTtsFallsBackInBackground_WithoutBlockingTick_AndUnloadCleans()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string bank = FindBankDir();
                string cache = Path.Combine(Path.GetTempPath(), "ecocomms_cache_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(cache);
                try
                {
                    // Pre-seed the exact cache entry for a dynamic phrase with no bank service ("civilian" does not exist in voices_es_es).
                    string phrase = new EcoCommsDirector().Compose("npc_x", 99, "dispatch", string.Empty, new CommsContext { DistanceMeters = 20 });
                    string key = PiperTtsProvider.ComputeCacheKey("es_ES-sharvard-medium", 0, 1.0, phrase);
                    byte[] wav = new byte[100];
                    File.WriteAllBytes(Path.Combine(cache, key + ".wav"), wav);
                    using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                    {
                        string cfg = "{\"enabled\":true,\"voiceBankPath\":\"" + bank.Replace("\\", "/") + "\",\"dynamicTtsEnabled\":true,\"pythonExe\":\"python_no_existe\",\"modelsDir\":\"" + Path.Combine(cache, "models").Replace("\\", "/") + "\",\"cacheDir\":\"" + cache.Replace("\\", "/") + "\",\"cooldownSeconds\":0}";
                        EcoCommsResource comms = new EcoCommsResource();
                        h.Load(comms, h.PrepareDirectory("EcoComms", cfg));
                        Stopwatch sw = Stopwatch.StartNew();
                        h.Bus.Publish(new EmergencyRadioEvent(99, "npc_x", "dispatch", false, 20, false, false, false, new EcoVector3(), false));
                        sw.Stop();
                        Assert.True(sw.ElapsedMilliseconds < 500, "dynamic TTS blocked the event/OnTick path: " + sw.ElapsedMilliseconds + " ms");
                        for (int i = 0; i < 80 && comms.DynamicPendingCount == 0; i++) { Thread.Sleep(25); }
                        Assert.True(comms.DynamicPendingCount > 0, "worker did not finish dynamic TTS; phrase=[" + phrase + "] cache=[" + string.Join(",", Directory.GetFiles(cache)) + "] log=[" + h.ReadLog("EcoComms.log") + "]");
                        comms.OnTick();
                        Assert.Contains(bridge.AudioState.Paths, p => p.EndsWith(key + ".wav", StringComparison.OrdinalIgnoreCase));
                        // Pending generation cancelled on unload.
                        h.Bus.Publish(new EmergencyRadioEvent(100, "npc_x", "dispatch", false, 20, false, false, false, new EcoVector3(), false));
                        h.Manager.UnloadAll();
                        comms.OnTick();
                        Assert.Equal(0, comms.DynamicPendingCount);
                    }
                }
                finally { try { Directory.Delete(cache, true); } catch { } }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Dispatch_PersistsSchemaForeignKeysIndexes_AndEventsEveryTransition()
        {
            TestBridge bridge = new TestBridge();
            bridge.BackupResult = false; // force fallback spawner
            bridge.WorldState.PlayerPosition = new EcoVector3(100, 0, 0);
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"watchdogIntervalMs\":100,\"allowFallbackSpawner\":true,\"workSeconds\":1}";
                    EcoEmergencyDispatchResource dispatch = new EcoEmergencyDispatchResource();
                    h.Load(dispatch, h.PrepareDirectory("EcoEmergencyDispatch", cfg));
                    List<string> states = new List<string>();
                    h.Bus.Subscribe<EmergencyDispatchEvent>(e => states.Add(e.State.ToString() + ":" + e.Service));

                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM emergency_schema_version WHERE version = 1"));
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='emergency_incidents'"));
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='emergency_dispatches'"));
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='idx_emergency_incidents_state'"));
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='idx_emergency_dispatches_incident'"));
                    Assert.True(h.Db.Scalar<long>("SELECT COUNT(*) FROM pragma_foreign_key_list('emergency_dispatches') WHERE \"table\"='emergency_incidents'") >= 1L);
                    Assert.ThrowsAny<Exception>(() => h.Db.Execute("INSERT INTO emergency_dispatches(incident_id, unit_id, engine, state, created_at_utc) VALUES (999999, 'x', 'x', 'x', 'now')"));

                    EcoVector3 target = new EcoVector3(100, 0, 0);
                    long id = dispatch.RequestService(EmergencyService.Fire, target, "incendio", false, false);
                    dispatch.Pump(T0);
                    Assert.Equal(1, bridge.SpawnCalls);
                    Assert.Equal(EmergencyState.EnRoute, dispatch.Core.Get(id).State);
                    int handle = bridge.LastSpawnHandle;
                    // Unit reaches the scene and starts working.
                    bridge.EntityPositions[handle] = target; bridge.EntitySpeeds[handle] = 10d;
                    dispatch.Pump(T0.AddSeconds(1));
                    Assert.Equal(EmergencyState.Working, dispatch.Core.Get(id).State);
                    // workSeconds=1 elapsed -> Departing + Completed, entity dismissed.
                    dispatch.Pump(T0.AddSeconds(3));
                    Assert.Equal(EmergencyState.Completed, dispatch.Core.Get(id).State);
                    Assert.True(bridge.DismissCalls >= 1);
                    Assert.Equal(0, dispatch.ActiveCount);
                    Assert.Contains("Requested:Fire", states);
                    Assert.Contains("Dispatched:Fire", states);
                    Assert.Contains("EnRoute:Fire", states);
                    Assert.Contains("Arrived:Fire", states);
                    Assert.Contains("Working:Fire", states);
                    Assert.Contains("Departing:Fire", states);
                    Assert.Contains("Completed:Fire", states);
                    string dbState = h.Db.QuerySingle("SELECT state, unit_id FROM emergency_incidents WHERE ref_id = @r", EcoParams.From(new { r = id })).GetString("state");
                    Assert.Equal("Completed", dbState);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM emergency_dispatches"));
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Dispatch_GlobalLimit6Vehicles_AndOnUnloadCleansUnitsAndSubscriptions()
        {
            TestBridge bridge = new TestBridge();
            bridge.BackupResult = false;
            bridge.WorldState.PlayerPosition = new EcoVector3(50, 0, 0);
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"watchdogIntervalMs\":100,\"allowFallbackSpawner\":true,\"workSeconds\":30}";
                    EcoEmergencyDispatchResource dispatch = new EcoEmergencyDispatchResource();
                    h.Load(dispatch, h.PrepareDirectory("EcoEmergencyDispatch", cfg));
                    List<EmergencyState> failed = new List<EmergencyState>();
                    h.Bus.Subscribe<EmergencyDispatchEvent>(e => { if (e.State == EmergencyState.Failed) failed.Add(e.State); });
                    EcoVector3 target = new EcoVector3(50, 0, 0);
                    for (int i = 0; i < 7; i++) dispatch.RequestService(EmergencyService.Fire, target, "multi", false, false);
                    for (int i = 0; i < 7; i++) dispatch.Pump(T0.AddMilliseconds(i));
                    Assert.Equal(6, dispatch.Core.UsedVehicles);
                    Assert.Equal(12, dispatch.Core.UsedPeds);
                    Assert.Equal(6, dispatch.Core.ActiveCount);
                    Assert.Single(failed); // 7th exceeded the 6-vehicle cap
                    int spawned = bridge.SpawnCalls;
                    h.Manager.UnloadAll();
                    Assert.True(bridge.DismissCalls >= spawned, "OnUnload must dismiss every spawned unit");
                    Assert.Equal(0, dispatch.Core.ActiveCount);
                    Assert.Equal(0, h.Bus.CountSubscribers<EmergencyServiceRequestedEvent>());
                    Assert.Equal(0, h.Bus.CountSubscribers<EmergencyServiceCancelledEvent>());
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Dispatch_ConsumesEcoSceneBackupThroughEventBusOnly()
        {
            TestBridge bridge = new TestBridge();
            bridge.BackupResult = true;
            bridge.WorldState.PlayerPosition = new EcoVector3(20, 20, 0);
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    EcoEmergencyDispatchResource dispatch = new EcoEmergencyDispatchResource();
                    h.Load(dispatch, h.PrepareDirectory("EcoEmergencyDispatch", "{\"enabled\":true,\"watchdogIntervalMs\":100}"));
                    EcoSceneResource scene = new EcoSceneResource();
                    h.Load(scene, h.PrepareDirectory("EcoScene", "{\"enabled\":true,\"quickKey\":\"F11\"}"));
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "create accidente centro"));
                    int backupBefore = bridge.BackupCalls;
                    h.Bus.Publish(new ConsoleCommandEvent("scene", "backup ems"));
                    dispatch.OnTick();
                    Assert.Equal(1, dispatch.ActiveCount);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM emergency_incidents WHERE service = 'ems'"));
                    // EcoScene did not call the bridge directly; the dispatch resource made the single backup call.
                    Assert.Equal(backupBefore + 1, bridge.BackupCalls);
                    Assert.Equal(EcoBackupUnitType.Ambulance, bridge.LastBackupUnit);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void Comms_AllBankIntentsReachable_AndRadioPhrasesPlayForPoliceAndServices()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                string bank = FindBankDir();
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string cfg = "{\"enabled\":true,\"voiceBankPath\":\"" + bank.Replace("\\", "/") + "\",\"dynamicTtsEnabled\":false,\"pttClick\":true,\"cooldownSeconds\":0}";
                    EcoCommsResource comms = new EcoCommsResource();
                    h.Load(comms, h.PrepareDirectory("EcoComms", cfg));
                    EcoVector3 pos = new EcoVector3(10, 10, 0);

                    EcoCommsDirector director = new EcoCommsDirector();
                    string[] actions = { "dispatch", "enroute", "arrive", "pursuit", "trafficStop", "rights", "clear", "fire", "triage", "ambulance", "deceased", "forensics", "working", "heavy" };
                    foreach (string action in actions)
                    {
                        CommsContext ctx = new CommsContext { DistanceMeters = 5d, PedIsDead = true, MultipleCasualties = true, HasAmbulanceEnRoute = false };
                        Assert.False(string.IsNullOrEmpty(director.Compose("police", 1, action, string.Empty, ctx)), "intent sin frase: " + action);
                    }

                    h.Bus.Publish(new EmergencyRadioEvent(1, "police", "dispatch", false, 0d, false, false, false, pos, false));
                    Assert.Single(bridge.AudioState.Cues);
                    Assert.Contains("police_dispatch_", Path.GetFileName(bridge.AudioState.Paths[0]));
                    h.Bus.Publish(new EmergencyRadioEvent(2, "police", "pursuit", false, 0d, false, false, false, pos, false));
                    Assert.Equal(2, bridge.AudioState.Cues.Count);
                    Assert.Contains("police_pursuit_", Path.GetFileName(bridge.AudioState.Paths[1]));

                    int before = bridge.AudioState.Cues.Count;
                    h.Bus.Publish(new EmergencyDispatchEvent(3, EmergencyService.Fire, EmergencyState.Working, "BOM-3", 5d, false, pos));
                    h.Bus.Publish(new EmergencyDispatchEvent(4, EmergencyService.Ems, EmergencyState.Working, "SVA-4", 5d, false, pos));
                    Assert.Equal(before + 2, bridge.AudioState.Cues.Count);
                    Assert.Contains("fire_fire_", Path.GetFileName(bridge.AudioState.Paths[before]));
                    Assert.Contains("ems_triage_", Path.GetFileName(bridge.AudioState.Paths[before + 1]));

                    before = bridge.AudioState.Cues.Count;
                    h.Bus.Publish(new TrafficStopStartedEvent("ABC123", "Calle", "OFF-1"));
                    h.Bus.Publish(new RightsReadEvent("OFF-1", "SUBJ", "Miranda", "CASE-1"));
                    Assert.Equal(before + 2, bridge.AudioState.Cues.Count);
                    Assert.Contains("police_trafficStop_", Path.GetFileName(bridge.AudioState.Paths[before]));
                    Assert.Contains("police_rights_", Path.GetFileName(bridge.AudioState.Paths[before + 1]));

                    h.Manager.UnloadAll();
                    Assert.Equal(0, h.Bus.CountSubscribers<TrafficStopStartedEvent>());
                    Assert.Equal(0, h.Bus.CountSubscribers<RightsReadEvent>());
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void RadioStatusChangesPublishEmergencyRadioEvents()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoRadio", "{\"enabled\":true,\"unitId\":\"1-ADAM-12\",\"initialStatus\":\"OffDuty\",\"toggleKey\":\"None\",\"automaticSirenCutout\":false,\"code4AutoAvailableSeconds\":0}");
                    List<EmergencyRadioEvent> radio = new List<EmergencyRadioEvent>();
                    h.Bus.Subscribe<EmergencyRadioEvent>(delegate(EmergencyRadioEvent e) { radio.Add(e); });
                    h.Load(new EcoRadioResource(), dir);

                    h.Bus.Publish(new ConsoleCommandEvent("status", "enroute"));
                    Assert.Contains(radio, e => e.Service == "police" && e.Action == "enroute" && !e.Panic);
                    h.Bus.Publish(new ConsoleCommandEvent("status", "onscene"));
                    Assert.Contains(radio, e => e.Service == "police" && e.Action == "arrive");
                    h.Bus.Publish(new ConsoleCommandEvent("status", "10-4"));
                    Assert.Contains(radio, e => e.Service == "police" && e.Action == "clear");
                    h.Bus.Publish(new ConsoleCommandEvent("status", "panic"));
                    Assert.Contains(radio, e => e.Service == "police" && e.Action == "panic" && e.Panic);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void AudioBridgeContract_Fake_AcceptsAbsolutePathsOutsideAudioDir_And3D()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                IEcoAudioBridge audio = LspdfrBridge.Audio;
                string outside = Path.Combine(Path.GetTempPath(), "tts_outside.wav");
                Assert.True(audio.PlayCue("tts_1", outside, EcoAudioBus.Critical, 5000, 1200, true));
                Assert.Equal(outside, bridge.AudioState.Paths[0]);
                Assert.True(bridge.AudioState.LastPttClick);
                Assert.True(audio.PlayCue3D("scene_1", Path.Combine(Path.GetTempPath(), "scene.wav"), new EcoVector3(10, 0, 0), 45f, 5000, 1200));
                Assert.True(bridge.AudioState.Scene3DCalled);
                audio.SetAvoidOverlap(true); audio.SetPushToTalk(true);
                Assert.True(bridge.AudioState.AvoidOverlap);
                Assert.True(bridge.AudioState.PushToTalk);
                Assert.False(audio.IsBusActive(EcoAudioBus.Dispatch));
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }
}
