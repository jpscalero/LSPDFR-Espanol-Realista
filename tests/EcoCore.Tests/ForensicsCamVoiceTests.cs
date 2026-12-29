using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoCam;
using EcoCore.Resources.EcoEvidence;
using EcoCore.Resources.EcoRadio;
using EcoCore.Resources.EcoVoiceAI;
using Xunit;

namespace EcoCore.Tests
{
    public class EcoEvidenceTests
    {
        [Fact]
        public void FieldTestCalculator_AppliesFalsePositiveAndNegativeRates()
        {
            Assert.True(FieldTestCalculator.Evaluate(true, 0.5, 0.2, 0.3));
            Assert.False(FieldTestCalculator.Evaluate(true, 0.5, 0.2, 0.1));
            Assert.True(FieldTestCalculator.Evaluate(false, 0.1, 0.2, 0.05));
            Assert.False(FieldTestCalculator.Evaluate(false, 0.1, 0.2, 0.5));
            Assert.True(FieldTestCalculator.Evaluate(true, 0.9, 0.0, 0.0));
            Assert.False(FieldTestCalculator.Evaluate(false, 0.0, 0.9, 0.0));
        }

        [Fact]
        public void Evidence_CollectCustodyChainImmutable_LabPersistenceAcrossReload_AndCompletionEvent()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                string dir = h.PrepareDirectory("EcoEvidence",
                    "{\"enabled\":true,\"defaultOfficer\":\"OFF-E\",\"autoSendToLab\":true,\"fieldTestEnabled\":true,\"labEnabled\":true,\"labDelaySeconds\":3600,\"seed\":7,\"quickKey\":\"None\"}");
                List<EvidenceCollectedEvent> collected = new List<EvidenceCollectedEvent>();
                List<EvidenceLabCompletedEvent> labDone = new List<EvidenceLabCompletedEvent>();
                h.Bus.Subscribe<EvidenceCollectedEvent>(delegate(EvidenceCollectedEvent e) { collected.Add(e); });
                h.Bus.Subscribe<EvidenceLabCompletedEvent>(delegate(EvidenceLabCompletedEvent e) { labDone.Add(e); });
                h.Load(new EcoEvidenceResource(), dir);

                h.Bus.Publish(new ConsoleCommandEvent("evidence", "collect shell_casing CASE-EV Precinct 5"));
                Assert.Single(collected);
                Assert.Equal("shell_casing", collected[0].EvidenceType);
                Assert.Equal("CASE-EV", collected[0].CaseNumber);
                Assert.Equal("Precinct 5", collected[0].Location);
                Assert.Equal("OFF-E", collected[0].Officer);
                Assert.Null(collected[0].FieldTestPositive);
                long evidenceId = collected[0].EvidenceId;
                EcoRow item = h.Db.QuerySingle("SELECT id, status, lab_job_id FROM ev_items WHERE id = @id", EcoParams.From(new { id = evidenceId }));
                Assert.Equal("queued_lab", item.GetString("status"));
                Assert.True(item.GetLong("lab_job_id") > 0);
                Assert.Equal(2L, h.Db.Scalar<long>("SELECT COUNT(*) FROM ev_custody_chain WHERE evidence_id = @id", EcoParams.From(new { id = evidenceId })));
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT item_count FROM ev_inventory WHERE officer = 'OFF-E'"));
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM ev_lab_jobs WHERE status = 'queued'"));

                Assert.ThrowsAny<Exception>(() => h.Db.Execute("UPDATE ev_custody_chain SET notes = 'tampered' WHERE evidence_id = @id", EcoParams.From(new { id = evidenceId })));
                Assert.ThrowsAny<Exception>(() => h.Db.Execute("DELETE FROM ev_custody_chain WHERE evidence_id = @id", EcoParams.From(new { id = evidenceId })));

                // Lab job must survive a resource restart: reload the resource against the same database.
                h.Manager.UnloadAll();
                EcoEvidenceResource reloaded = new EcoEvidenceResource();
                h.Load(reloaded, dir);
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM ev_lab_jobs WHERE status = 'queued'"));
                Assert.Empty(labDone);

                h.Db.Execute("UPDATE ev_lab_jobs SET due_at_utc = @due WHERE status = 'queued'", EcoParams.From(new { due = DateTimeOffset.UtcNow.AddMinutes(-5) }));
                // Lab polling runs on a worker thread; tick until the completed job is published.
                Assert.True(SpinWait.SpinUntil(delegate { h.Manager.Tick(); return labDone.Count >= 1; }, 5000));
                Assert.Single(labDone);
                long jobId = labDone[0].JobId;
                Assert.Equal(evidenceId, labDone[0].EvidenceId);
                Assert.Equal("ballistics", labDone[0].TestType);
                Assert.True(labDone[0].Result == "confirmed" || labDone[0].Result == "inconclusive");
                EcoRow job = h.Db.QuerySingle("SELECT status, result FROM ev_lab_jobs WHERE id = @id", EcoParams.From(new { id = jobId }));
                Assert.Equal("completed", job.GetString("status"));
                Assert.False(string.IsNullOrEmpty(job.GetString("result")));
                Assert.Equal("lab_completed", h.Db.QuerySingle("SELECT status FROM ev_items WHERE id = @id", EcoParams.From(new { id = evidenceId })).GetString("status"));
                Assert.Equal(3L, h.Db.Scalar<long>("SELECT COUNT(*) FROM ev_custody_chain WHERE evidence_id = @id", EcoParams.From(new { id = evidenceId })));

                h.Bus.Publish(new ConsoleCommandEvent("evidence", "collect narcotics CASE-EV Evidence Room"));
                Assert.Equal(2, collected.Count);
                Assert.True(collected[1].FieldTestPositive.HasValue);
                h.Bus.Publish(new ConsoleCommandEvent("evidence", "collect photo CASE-EV Scene"));
                Assert.Equal(3, collected.Count);
                Assert.Equal(3L, h.Db.Scalar<long>("SELECT item_count FROM ev_inventory WHERE officer = 'OFF-E'"));
                EcoRow photo = h.Db.QuerySingle("SELECT status, lab_job_id FROM ev_items WHERE id = @id", EcoParams.From(new { id = collected[2].EvidenceId }));
                Assert.Equal("collected", photo.GetString("status"));
                Assert.True(photo.IsNull("lab_job_id"));
                h.Bus.Publish(new ConsoleCommandEvent("evidence", "collect unknown_type CASE-EV"));
                Assert.Equal(3, collected.Count);
            }
        }
    }

    public class EcoCamTests
    {
        [Fact]
        public void Cam_PreEventBufferFlush_ManualToggle_AutoTriggersAndOverlay()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoCam",
                        "{\"enabled\":true,\"cameraId\":\"BC-77\",\"officer\":\"OFF-C\",\"toggleKey\":\"F10\",\"preEventBufferSeconds\":30,\"sampleIntervalMs\":5,\"activateOnSiren\":true,\"activateOnArmed\":true,\"activateOnPanic\":true,\"overlayEnabled\":true}");
                    List<BodycamStateChangedEvent> states = new List<BodycamStateChangedEvent>();
                    h.Bus.Subscribe<BodycamStateChangedEvent>(delegate(BodycamStateChangedEvent e) { states.Add(e); });
                    EcoCamResource cam = new EcoCamResource();
                    h.Load(cam, dir);
                    bridge.WorldState.PlayerPosition = new EcoVector3(10, 20, 30);

                    for (int i = 0; i < 4; i++) { Thread.Sleep(8); cam.OnTick(); }
                    Assert.True(cam.BufferedPointCount >= 2);
                    int buffered = cam.BufferedPointCount;

                    bridge.PressKey(EcoKey.F10);
                    cam.OnTick();
                    Assert.True(cam.IsRecording);
                    Assert.Equal("manual", cam.ActiveReason);
                    Assert.True(SpinWait.SpinUntil(delegate { return cam.ActiveRecordingId > 0; }, 5000));
                    long recordingId = cam.ActiveRecordingId;
                    Assert.True(recordingId > 0);
                    Assert.Equal(0, cam.BufferedPointCount);
                    EcoRow rec = h.Db.QuerySingle("SELECT camera_id, officer, reason, status, pre_buffer_seconds, ended_at_utc FROM cam_recordings WHERE id = @id", EcoParams.From(new { id = recordingId }));
                    Assert.Equal("BC-77", rec.GetString("camera_id"));
                    Assert.Equal("OFF-C", rec.GetString("officer"));
                    Assert.Equal("manual", rec.GetString("reason"));
                    Assert.Equal("recording", rec.GetString("status"));
                    Assert.Equal(30, rec.GetInt("pre_buffer_seconds"));
                    Assert.True(rec.IsNull("ended_at_utc"));
                    Assert.True(h.Db.Scalar<long>("SELECT COUNT(*) FROM cam_timeline_events WHERE recording_id = @id AND event_type = 'pre_event'", EcoParams.From(new { id = recordingId })) >= Math.Min(2, buffered));
                    Assert.Contains(states, s => s.Active && s.CameraId == "BC-77" && s.Reason == "manual");
                    Assert.Contains("REC ", bridge.LastHudText);
                    Assert.Contains("BC-77", bridge.LastHudText);

                    bridge.PressKey(EcoKey.F10);
                    cam.OnTick();
                    Assert.False(cam.IsRecording);
                    Assert.True(SpinWait.SpinUntil(delegate {
                        return h.Db.Scalar<long>("SELECT COUNT(*) FROM cam_recordings WHERE id=@id AND status='completed'", EcoParams.From(new { id=recordingId })) == 1;
                    }, 5000));
                    Assert.False(h.Db.QuerySingle("SELECT ended_at_utc, status FROM cam_recordings WHERE id = @id", EcoParams.From(new { id = recordingId })).IsNull("ended_at_utc"));
                    Assert.Equal("completed", h.Db.QuerySingle("SELECT status FROM cam_recordings WHERE id = @id", EcoParams.From(new { id = recordingId })).GetString("status"));
                    Assert.Contains(states, s => !s.Active && s.Reason == "manual");

                    bridge.SirenOn = true;
                    cam.OnTick();
                    Assert.True(cam.IsRecording);
                    Assert.Equal("siren", cam.ActiveReason);
                    bridge.SirenOn = false;
                    cam.OnTick();
                    Assert.False(cam.IsRecording);
                    Assert.Contains(states, s => !s.Active && s.Reason == "auto_end");

                    bridge.Armed = true;
                    cam.OnTick();
                    Assert.True(cam.IsRecording);
                    Assert.Equal("armed", cam.ActiveReason);
                    bridge.Armed = false;
                    cam.OnTick();
                    Assert.False(cam.IsRecording);

                    h.Bus.Publish(new UnitStatusChangedEvent("1-ADAM-12", "Panic", "10-99", "Available"));
                    cam.OnTick();
                    Assert.True(cam.IsRecording);
                    Assert.Equal("panic", cam.ActiveReason);
                    Assert.True(SpinWait.SpinUntil(delegate {
                        return h.Db.Scalar<long>("SELECT COUNT(*) FROM cam_recordings WHERE reason='panic' AND status='recording'") == 1;
                    }, 5000));
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM cam_recordings WHERE reason = 'panic' AND status = 'recording'"));
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }

    public class EcoVoiceAiTests
    {
        [Fact]
        public void OfflineRuleProvider_ParsesSpanishAndEnglishIntents()
        {
            OfflineRuleProvider provider = new OfflineRuleProvider(null);
            VoiceIntent available = provider.ParseIntent("estoy disponible");
            Assert.Equal("status", available.Type);
            Assert.Equal("Available", available.Argument);
            Assert.False(string.IsNullOrEmpty(available.Response));

            VoiceIntent enRoute = provider.ParseIntent("10-97 en ruta al incidente");
            Assert.Equal("EnRoute", enRoute.Argument);
            VoiceIntent enRouteEn = provider.ParseIntent("unit is en route");
            Assert.Equal("EnRoute", enRouteEn.Argument);
            VoiceIntent plate = provider.ParseIntent("consulta matrícula ABC-123");
            Assert.Equal("plate", plate.Type);
            Assert.Equal("ABC123", plate.Argument);
            VoiceIntent plateEn = provider.ParseIntent("plate: XYZ987");
            Assert.Equal("plate", plateEn.Type);
            Assert.Equal("XYZ987", plateEn.Argument);
            VoiceIntent backup = provider.ParseIntent("necesito refuerzos");
            Assert.Equal("backup", backup.Type);
            VoiceIntent backupEn = provider.ParseIntent("I need backup");
            Assert.Equal("backup", backupEn.Type);
            VoiceIntent code4 = provider.ParseIntent("código 4");
            Assert.Equal("Code4", code4.Argument);
            VoiceIntent code4En = provider.ParseIntent("code 4");
            Assert.Equal("Code4", code4En.Argument);
            VoiceIntent panic = provider.ParseIntent("officer down");
            Assert.Equal("Panic", panic.Argument);
            VoiceIntent unknown = provider.ParseIntent("bla bla sin sentido");
            Assert.Equal("unknown", unknown.Type);
            Assert.Contains("No he entendido", unknown.Response);
        }

        [Fact]
        public void InterrogationEngine_MultiTurnProgression_UsesRecordsAndEvidence()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                h.Db.ExecuteScript(@"
CREATE TABLE IF NOT EXISTS ev_items (id INTEGER PRIMARY KEY AUTOINCREMENT, evidence_type TEXT, case_number TEXT, location TEXT, officer TEXT, field_test_result TEXT, status TEXT, lab_job_id INTEGER, created_at_utc TEXT, updated_at_utc TEXT);
CREATE TABLE IF NOT EXISTS rms_warrants (id INTEGER PRIMARY KEY AUTOINCREMENT, identifier TEXT, charge TEXT, status TEXT, issued_by TEXT, issued_at_utc TEXT, cleared_at_utc TEXT);
CREATE TABLE IF NOT EXISTS rms_criminal_history (id INTEGER PRIMARY KEY AUTOINCREMENT, identifier TEXT, case_number TEXT, charge TEXT, verdict TEXT, points INTEGER, fine REAL, occurred_at_utc TEXT);
CREATE TABLE IF NOT EXISTS justice_cases (id INTEGER PRIMARY KEY AUTOINCREMENT, case_number TEXT, defendant TEXT, status TEXT);
");
                h.Db.Execute("INSERT INTO ev_items (evidence_type, case_number, status, created_at_utc, updated_at_utc) VALUES ('shell_casing', 'CID-1', 'collected', @now, @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));
                h.Db.Execute("INSERT INTO ev_items (evidence_type, case_number, status, created_at_utc, updated_at_utc) VALUES ('blood_dna', 'CID-1', 'lab_completed', @now, @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));
                h.Db.Execute("INSERT INTO rms_warrants (identifier, charge, status, issued_at_utc) VALUES ('CID-1', 'Robbery', 'active', @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));
                h.Db.Execute("INSERT INTO rms_criminal_history (identifier, verdict, occurred_at_utc) VALUES ('CID-1', 'guilty', @now)", EcoParams.From(new { now = DateTimeOffset.UtcNow }));

                InterrogationEngine engine = new InterrogationEngine(h.Db, "CID-1");
                string first = engine.Ask("¿Dónde estabas esa noche?");
                Assert.Contains("No he hecho", first);
                Assert.Equal(0, engine.CurrentPhase);
                Assert.Equal(2, engine.LastEvidenceCount);
                Assert.Equal(1, engine.LastWarrantCount);
                string second = engine.Ask("Eso no es cierto");
                Assert.Contains("Estaba", second);
                Assert.Equal(1, engine.CurrentPhase);
                string third = engine.Ask("Explícame las pruebas");
                Assert.Contains("pruebas", third);
                Assert.Contains("2", third);
                Assert.Equal(2, engine.CurrentPhase);
                string fourth = engine.Ask("Confiesa de una vez");
                Assert.Contains("lo hice", fourth);
                Assert.Equal(3, engine.CurrentPhase);
                Assert.Equal(4, engine.TurnCount);
                Assert.Equal(8, engine.History.Count);
                Assert.Contains("No he hecho", engine.History[1].Content);

                InterrogationEngine english = new InterrogationEngine(h.Db, "CID-2");
                string englishFirst = english.Ask("Did you do it?");
                Assert.Contains("I didn't do anything", englishFirst);
            }
        }

        [Fact]
        public void HttpLlmProvider_DegradesToOffline_WhenKeyMissingOrEndpointFails()
        {
            string previous = Environment.GetEnvironmentVariable(HttpLlmProvider.ApiKeyEnvironmentVariable);
            try
            {
                Environment.SetEnvironmentVariable(HttpLlmProvider.ApiKeyEnvironmentVariable, null);
                HttpLlmProvider noKey = new HttpLlmProvider("http://127.0.0.1:1/v1/chat/completions", "model", "openai", 300, null);
                Assert.Null(noKey.Complete(new[] { new VoiceMessage("user", "hello") }, "sys"));

                Environment.SetEnvironmentVariable(HttpLlmProvider.ApiKeyEnvironmentVariable, "not-a-real-key");
                HttpLlmProvider unreachable = new HttpLlmProvider("http://127.0.0.1:1/v1/chat/completions", "model", "openai", 300, null);
                VoiceAiService service = new VoiceAiService(null, "http", new OfflineRuleProvider(null), unreachable);
                Stopwatch watch = Stopwatch.StartNew();
                VoiceIntent intent = service.InterpretDispatch("estado 10-8 disponible");
                watch.Stop();
                Assert.Equal("status", intent.Type);
                Assert.Equal("Available", intent.Argument);
                Assert.False(service.LastDispatchUsedHttp);
                Assert.True(watch.ElapsedMilliseconds < 2500);

                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    InterrogationEngine engine = new InterrogationEngine(h.Db, "CID-404");
                    string reply = service.Interrogate(engine, "¿Dónde estabas?");
                    Assert.False(service.LastInterrogationUsedHttp);
                    Assert.Contains("No he hecho", reply);
                    Assert.Equal(1, engine.TurnCount);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(HttpLlmProvider.ApiKeyEnvironmentVariable, previous);
            }
        }

        [Fact]
        public void VoiceResource_OfflineCommands_TriggerRadioStatus_AndMultiTurnInterrogation()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string radioDir = h.PrepareDirectory("EcoRadio", "{\"enabled\":true,\"initialStatus\":\"OffDuty\",\"toggleKey\":\"None\",\"automaticSirenCutout\":false,\"code4AutoAvailableSeconds\":0}");
                    string voiceDir = h.PrepareDirectory("EcoVoiceAI", "{\"enabled\":true,\"mode\":\"offline\"}");
                    List<NotificationEvent> notifications = new List<NotificationEvent>();
                    h.Bus.Subscribe<NotificationEvent>(delegate(NotificationEvent e) { notifications.Add(e); });
                    EcoRadioResource radio = new EcoRadioResource();
                    h.Load(radio, radioDir);
                    EcoVoiceAIResource voice = new EcoVoiceAIResource();
                    h.Load(voice, voiceDir);
                    Assert.Equal("offline", voice.Mode);
                    Assert.Equal("offline-silent-stt", voice.SpeechToText.Name);
                    Assert.Equal("offline-silent-tts", voice.TextToSpeech.Name);
                    Assert.False(voice.TextToSpeech.Speak("hola"));

                    h.Bus.Publish(new ConsoleCommandEvent("voice", "estado 10-8"));
                    h.Manager.Tick();
                    Assert.Equal("Available", radio.CurrentStatus);
                    Assert.Contains(notifications, n => n.Title == "EcoVoiceAI" && n.Message.Contains("Available"));

                    h.Bus.Publish(new ConsoleCommandEvent("interrogate", "CID-9 ¿Dónde estabas?"));
                    h.Manager.Tick();
                    h.Bus.Publish(new ConsoleCommandEvent("interrogate", "CID-9 Eso es mentira"));
                    h.Manager.Tick();
                    List<NotificationEvent> interrogations = notifications.FindAll(n => n.Title.StartsWith("Interrogatorio CID-9", StringComparison.Ordinal));
                    Assert.Equal(2, interrogations.Count);
                    Assert.Contains("No he hecho", interrogations[0].Message);
                    Assert.Contains("Estaba", interrogations[1].Message);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }
}
