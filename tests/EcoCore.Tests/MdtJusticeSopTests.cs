using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoJustice;
using EcoCore.Resources.EcoMDT.Web;
using EcoCore.Resources.EcoRecords;
using EcoCore.Resources.EcoSOP;
using Xunit;

namespace EcoCore.Tests
{
    public class EcoMdtWebTests
    {
        [Fact]
        public void MdtWeb_ServesUiAndRestApi_PostsReportsAndEvents_AndStopsCleanly()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                int port = TestHttp.FreePort();
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string recordsDir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"MDT\",\"stolenChancePercent\":0}");
                    h.Load(new EcoRecordsResource(), recordsDir);
                    h.Bus.Publish(new ConsoleCommandEvent("plate", "MDT123"));
                    EcoRow vehicle = h.Db.QuerySingle("SELECT owner_identifier FROM rms_vehicles WHERE plate = 'MDT123'");
                    Assert.NotNull(vehicle);
                    string owner = vehicle.GetString("owner_identifier");

                    string mdtDir = h.PrepareDirectory("EcoMDT.Web",
                        "{\"enabled\":true,\"port\":" + port + ",\"bindAddress\":\"127.0.0.1\",\"lanMode\":false,\"authToken\":\"\",\"maxBodyBytes\":65536,\"eventsHistory\":200}");
                    List<UnitStatusChangedEvent> unitEvents = new List<UnitStatusChangedEvent>();
                    h.Bus.Subscribe<UnitStatusChangedEvent>(delegate(UnitStatusChangedEvent e) { unitEvents.Add(e); });
                    EcoMDTWebResource mdt = new EcoMDTWebResource();
                    h.Load(mdt, mdtDir);
                    Assert.True(mdt.IsRunning);
                    Assert.Equal(port, mdt.Port);

                    TestHttp.Response status = WaitFor(() => TestHttp.Send(mdt.BaseUrl + "api/status"));
                    Assert.Equal(200, status.Status);
                    Assert.Contains("EcoMDT.Web", status.Body);
                    Assert.Contains("us_sa", status.Body);

                    Assert.Contains("default-src 'self'", status.Header("Content-Security-Policy"));
                    Assert.Equal("DENY", status.Header("X-Frame-Options"));
                    Assert.Equal("no-referrer", status.Header("Referrer-Policy"));
                    Assert.Equal("nosniff", status.Header("X-Content-Type-Options"));

                    TestHttp.Response root = TestHttp.Send(mdt.BaseUrl);
                    Assert.Equal(200, root.Status);
                    Assert.Contains("EcoMDT", root.Body);
                    Assert.Contains("/app.js", root.Body);
                    TestHttp.Response js = TestHttp.Send(mdt.BaseUrl + "app.js");
                    Assert.Equal(200, js.Status);
                    Assert.Contains("loadDashboard", js.Body);
                    TestHttp.Response css = TestHttp.Send(mdt.BaseUrl + "app.css");
                    Assert.Equal(200, css.Status);
                    Assert.Contains("--bg", css.Body);

                    TestHttp.Response penal = TestHttp.Send(mdt.BaseUrl + "api/penal-code");
                    Assert.Equal(200, penal.Status);
                    Assert.Contains("PC-459", penal.Body);
                    TestHttp.Response citizens = TestHttp.Send(mdt.BaseUrl + "api/citizens?q=" + Uri.EscapeDataString(owner));
                    Assert.Equal(200, citizens.Status);
                    Assert.Contains(owner, citizens.Body);
                    TestHttp.Response vehicles = TestHttp.Send(mdt.BaseUrl + "api/vehicles?plate=MDT123");
                    Assert.Equal(200, vehicles.Status);
                    Assert.Contains("MDT123", vehicles.Body);

                    TestHttp.Response report = TestHttp.Send(mdt.BaseUrl + "api/reports", "POST",
                        "{\"title\":\"Reporte MDT\",\"body\":\"Contenido de prueba\",\"author\":\"OFF-1\"}");
                    Assert.Equal(201, report.Status);
                    Assert.Contains("\"ok\":true", report.Body);
                    TestHttp.Response reports = TestHttp.Send(mdt.BaseUrl + "api/reports");
                    Assert.Equal(200, reports.Status);
                    Assert.Contains("Reporte MDT", reports.Body);

                    TestHttp.Response crossOrigin = TestHttp.Send(mdt.BaseUrl + "api/reports", "POST",
                        "{\"title\":\"Evil\",\"body\":\"Cross-site\"}", null, "http://evil.example");
                    Assert.Equal(403, crossOrigin.Status);
                    Assert.Equal(0L, h.Db.Scalar<long>("SELECT COUNT(*) FROM mdt_reports WHERE title = 'Evil'"));
                    TestHttp.Response plainText = TestHttp.Send(mdt.BaseUrl + "api/reports", "POST",
                        "{\"title\":\"Plain\",\"body\":\"Text\"}", null, null, "text/plain");
                    Assert.Equal(415, plainText.Status);
                    Assert.Equal(0L, h.Db.Scalar<long>("SELECT COUNT(*) FROM mdt_reports WHERE title = 'Plain'"));

                    TestHttp.Response badJson = TestHttp.Send(mdt.BaseUrl + "api/reports", "POST", "{no-json");
                    Assert.Equal(400, badJson.Status);
                    TestHttp.Response emptyReport = TestHttp.Send(mdt.BaseUrl + "api/reports", "POST", "{\"title\":\"\",\"body\":\"\"}");
                    Assert.Equal(400, emptyReport.Status);

                    TestHttp.Response bolo = TestHttp.Send(mdt.BaseUrl + "api/bolos", "POST",
                        "{\"kind\":\"Vehicle\",\"plate\":\"BOLO9\",\"subject\":\"Suspect\",\"description\":\"Armed\",\"agency\":\"LSPD\",\"zone\":\"Los Santos\"}");
                    Assert.Equal(201, bolo.Status);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM rms_bolos WHERE plate = 'BOLO9' AND status = 'active'"));

                    TestHttp.Response warrant = TestHttp.Send(mdt.BaseUrl + "api/warrants", "POST",
                        "{\"identifier\":\"CID-WEB\",\"subjectName\":\"Web Suspect\",\"charge\":\"Theft\",\"agency\":\"LSPD\"}");
                    Assert.Equal(201, warrant.Status);
                    Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM rms_warrants WHERE identifier = 'CID-WEB' AND status = 'active'"));

                    TestHttp.Response unit = TestHttp.Send(mdt.BaseUrl + "api/unit/status", "POST", "{\"status\":\"10-8\"}");
                    Assert.Equal(200, unit.Status);
                    Assert.Contains("Available", unit.Body);
                    Assert.Contains(unitEvents, e => e.Status == "Available" && e.StatusCode == "10-8");
                    TestHttp.Response badUnit = TestHttp.Send(mdt.BaseUrl + "api/unit/status", "POST", "{\"status\":\"nope\"}");
                    Assert.Equal(400, badUnit.Status);

                    TestHttp.Response evidence = TestHttp.Send(mdt.BaseUrl + "api/evidence/collect", "POST",
                        "{\"evidenceType\":\"shell_casing\",\"caseNumber\":\"CASE-MDT\",\"location\":\"Alley\"}");
                    Assert.Equal(202, evidence.Status);

                    TestHttp.Response events = TestHttp.Send(mdt.BaseUrl + "api/events/stream?since=0");
                    Assert.Equal(200, events.Status);
                    Assert.Contains("unit.status", events.Body);
                    Assert.Contains("report.created", events.Body);

                    TestHttp.Response unknown = TestHttp.Send(mdt.BaseUrl + "api/does-not-exist");
                    Assert.Equal(404, unknown.Status);

                    h.Manager.UnloadAll();
                    Assert.False(mdt.IsRunning);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void MdtWeb_TokenAuth_AndLanModeRequiresToken()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                int port = TestHttp.FreePort();
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h.PrepareDirectory("EcoMDT.Web",
                        "{\"enabled\":true,\"port\":" + port + ",\"lanMode\":false,\"authToken\":\"secret-token\",\"maxBodyBytes\":4096}");
                    EcoMDTWebResource mdt = new EcoMDTWebResource();
                    h.Load(mdt, dir);
                    Assert.True(mdt.IsRunning);
                    Assert.Equal(401, TestHttp.Send(mdt.BaseUrl + "api/status").Status);
                    Assert.Equal(401, TestHttp.Send(mdt.BaseUrl + "api/status?token=secret-token").Status);
                    Assert.Equal(200, TestHttp.Send(mdt.BaseUrl + "api/status", "GET", null, "secret-token").Status);
                    h.Manager.UnloadAll();
                    Assert.False(mdt.IsRunning);
                }

                int port2 = TestHttp.FreePort();
                using (EcoTestHarness h2 = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string dir = h2.PrepareDirectory("EcoMDT.Web",
                        "{\"enabled\":true,\"port\":" + port2 + ",\"lanMode\":true,\"authToken\":\"\"}");
                    EcoMDTWebResource mdt = new EcoMDTWebResource();
                    h2.Load(mdt, dir);
                    Assert.False(mdt.IsRunning);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        private sealed class TestDispatcher : IEcoMainThreadDispatcher
        {
            public readonly List<Action> Pending = new List<Action>();
            public void Post(Action action) { if (action != null) Pending.Add(action); }
            public void RunAll()
            {
                Action[] actions = Pending.ToArray();
                Pending.Clear();
                for (int i = 0; i < actions.Length; i++) actions[i]();
            }
        }

        [Fact]
        public void MdtWeb_PostsAreQueuedToMainThread_WhenDispatcherInstalled()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            TestDispatcher dispatcher = new TestDispatcher();
            EcoMainThread.Install(dispatcher);
            try
            {
                int port = TestHttp.FreePort();
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
                {
                    string mdtDir = h.PrepareDirectory("EcoMDT.Web",
                        "{\"enabled\":true,\"port\":" + port + ",\"bindAddress\":\"127.0.0.1\",\"lanMode\":false,\"authToken\":\"\",\"maxBodyBytes\":65536,\"eventsHistory\":200}");
                    List<UnitStatusChangedEvent> unitEvents = new List<UnitStatusChangedEvent>();
                    h.Bus.Subscribe<UnitStatusChangedEvent>(delegate(UnitStatusChangedEvent e) { unitEvents.Add(e); });
                    EcoMDTWebResource mdt = new EcoMDTWebResource();
                    h.Load(mdt, mdtDir);

                    TestHttp.Response unit = WaitFor(() => TestHttp.Send(mdt.BaseUrl + "api/unit/status", "POST", "{\"status\":\"10-8\"}"));
                    Assert.Equal(200, unit.Status);
                    Assert.Empty(unitEvents);
                    Assert.NotEmpty(dispatcher.Pending);
                    dispatcher.RunAll();
                    Assert.Contains(unitEvents, e => e.Status == "Available" && e.StatusCode == "10-8");
                    h.Manager.UnloadAll();
                }
            }
            finally
            {
                EcoMainThread.Uninstall(dispatcher);
                LspdfrBridge.Uninstall();
            }
        }

        private static TestHttp.Response WaitFor(Func<TestHttp.Response> request)
        {
            TestHttp.Response response = null;
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 3000)
            {
                response = request();
                if (response != null && response.Status > 0) return response;
                Thread.Sleep(25);
            }
            return response ?? new TestHttp.Response { Status = 0, Body = "timeout" };
        }
    }

    public class EcoJusticeAndSopTests
    {
        [Fact]
        public void Sop_AuditsChecklist_PublishesViolations_AndAccumulatesDisciplinaryActions()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                string dir = h.PrepareDirectory("EcoSOP", "{\"enabled\":true,\"requireBodycam\":true,\"requireProbableCause\":true,\"disciplinaryThreshold\":3}");
                List<ProcedureViolationEvent> violations = new List<ProcedureViolationEvent>();
                h.Bus.Subscribe<ProcedureViolationEvent>(delegate(ProcedureViolationEvent e) { violations.Add(e); });
                h.Load(new EcoSOPResource(), dir);

                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ", "verbal", "officer safety", "Alley", "CASE-1"));
                Assert.Contains(violations, v => v.Procedure == "miranda" && v.Severity == "serious");
                Assert.Contains(violations, v => v.Procedure == "bodycam" && v.Severity == "serious");
                Assert.DoesNotContain(violations, v => v.Procedure == "probableCause");
                EcoRow disc = h.Db.QuerySingle("SELECT violation_count, action_level FROM sop_disciplinary_actions WHERE officer = 'OFF-1'");
                Assert.Equal(1, disc.GetInt("violation_count"));
                Assert.Equal("counseling", disc.GetString("action_level"));

                h.Bus.Publish(new BodycamStateChangedEvent("BC-01", true, "manual", "OFF-1"));
                h.Bus.Publish(new RightsReadEvent("OFF-1", "SUBJ", "Miranda", "CASE-OK"));
                int before = violations.Count;
                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ", "verbal", "officer safety", "Alley", "CASE-OK"));
                Assert.Equal(before, violations.Count);
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT compliant FROM sop_audits ORDER BY id DESC LIMIT 1"));
                Assert.Equal(2L, h.Db.Scalar<long>("SELECT COUNT(*) FROM sop_use_of_force WHERE officer = 'OFF-1'"));

                h.Bus.Publish(new BodycamStateChangedEvent("BC-01", false, "off", "OFF-1"));
                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ-2", "verbal", "reason", "", "CASE-2"));
                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ-3", "verbal", "reason", "", "CASE-3"));
                disc = h.Db.QuerySingle("SELECT violation_count, action_level FROM sop_disciplinary_actions WHERE officer = 'OFF-1'");
                Assert.Equal(3, disc.GetInt("violation_count"));
                Assert.Equal("suspension", disc.GetString("action_level"));
            }
        }

        [Fact]
        public void Sop_EsProfile_UsesArticle520Lecrim()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
            {
                string dir = h.PrepareDirectory("EcoSOP", "{\"enabled\":true,\"requireBodycam\":true,\"requireProbableCause\":true}");
                List<ProcedureViolationEvent> violations = new List<ProcedureViolationEvent>();
                h.Bus.Subscribe<ProcedureViolationEvent>(delegate(ProcedureViolationEvent e) { violations.Add(e); });
                h.Load(new EcoSOPResource(), dir);
                h.Bus.Publish(new UseOfForceEvent("AG-1", "SUJETO", "verbal", "motivo", "", "SUM-1"));
                ProcedureViolationEvent rights = violations.Find(v => v.Procedure == "art520");
                Assert.NotNull(rights);
                Assert.Contains("Art. 520 LECrim", rights.Details);
            }
        }

        [Fact]
        public void Sop_RightsWithoutCase_DoesNotBypassCaseAudit_AndIsConsumedOnce()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                string dir = h.PrepareDirectory("EcoSOP", "{\"enabled\":true,\"requireBodycam\":false,\"requireProbableCause\":false}");
                List<ProcedureViolationEvent> violations = new List<ProcedureViolationEvent>();
                h.Bus.Subscribe<ProcedureViolationEvent>(delegate(ProcedureViolationEvent e) { violations.Add(e); });
                h.Load(new EcoSOPResource(), dir);

                h.Bus.Publish(new RightsReadEvent("OFF-1", "SUBJ", "Miranda", ""));
                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ", "verbal", "reason", "", "CASE-A"));
                Assert.Contains(violations, v => v.Procedure == "miranda" && v.CaseNumber == "CASE-A");

                int before = violations.Count;
                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ", "verbal", "reason", "", ""));
                Assert.Equal(before, violations.Count);
                h.Bus.Publish(new UseOfForceEvent("OFF-1", "SUBJ", "verbal", "reason", "", ""));
                Assert.Equal(before + 1, violations.Count);
                Assert.Contains(violations, v => v.Procedure == "miranda" && v.CaseNumber == "");
            }
        }

        [Fact]
        public void Justice_Unload_CancelsPendingVerdict()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                string justiceDir = h.PrepareDirectory("EcoJustice", "{\"enabled\":true,\"verdictDelaySeconds\":1,\"annulOnSeriousViolation\":true,\"licenseSuspensionPoints\":12}");
                List<VerdictIssuedEvent> verdicts = new List<VerdictIssuedEvent>();
                h.Bus.Subscribe<VerdictIssuedEvent>(delegate(VerdictIssuedEvent e) { verdicts.Add(e); });
                h.Load(new EcoJusticeResource(), justiceDir);
                h.Bus.Publish(new ConsoleCommandEvent("booking", "CID-300 PC-487"));
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM justice_cases WHERE status = 'pending'"));

                h.Manager.UnloadAll();
                Thread.Sleep(1500);
                h.Manager.Tick();
                Assert.Empty(verdicts);
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM justice_cases WHERE status = 'pending'"));
                Assert.Equal(0L, h.Db.Scalar<long>("SELECT COUNT(*) FROM justice_verdicts"));
            }
        }

        [Fact]
        public void Justice_Booking_DeferredVerdict_AnnulmentOnSeriousViolation_AndGuiltyUpdatesRecords()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                string recordsDir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true,\"seed\":\"JUST\",\"suspensionPoints\":12,\"stolenChancePercent\":0}");
                string justiceDir = h.PrepareDirectory("EcoJustice", "{\"enabled\":true,\"verdictDelaySeconds\":1,\"annulOnSeriousViolation\":true,\"licenseSuspensionPoints\":12}");
                List<VerdictIssuedEvent> verdicts = new List<VerdictIssuedEvent>();
                List<NotificationEvent> notifications = new List<NotificationEvent>();
                h.Bus.Subscribe<VerdictIssuedEvent>(delegate(VerdictIssuedEvent e) { verdicts.Add(e); });
                h.Bus.Subscribe<NotificationEvent>(delegate(NotificationEvent e) { notifications.Add(e); });
                h.Load(new EcoRecordsResource(), recordsDir);
                EcoJusticeResource justice = new EcoJusticeResource();
                h.Load(justice, justiceDir);

                h.Bus.Publish(new ConsoleCommandEvent("booking", "CID-100 PC-459"));
                EcoRow case1 = h.Db.QuerySingle("SELECT id, case_number, status FROM justice_cases ORDER BY id DESC LIMIT 1");
                Assert.NotNull(case1);
                Assert.Equal("pending", case1.GetString("status"));
                string caseNumber1 = case1.GetString("case_number");
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM justice_case_charges WHERE case_id = @id", EcoParams.From(new { id = case1.GetLong("id") })));
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM justice_bookings WHERE case_id = @id", EcoParams.From(new { id = case1.GetLong("id") })));

                h.Bus.Publish(new ProcedureViolationEvent("miranda", "serious", "Missing Miranda", "OFF-1", caseNumber1));
                WaitForVerdicts(h, justice, verdicts, 1);
                Assert.Equal("annulled", verdicts[0].Verdict);
                Assert.Equal(caseNumber1, verdicts[0].CaseNumber);
                Assert.Equal(0d, verdicts[0].Fine);
                Assert.Equal(0, verdicts[0].Points);
                Assert.Contains("dismissed", verdicts[0].LegalBasis, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM justice_verdicts WHERE case_number = @n AND verdict = 'annulled'", EcoParams.From(new { n = caseNumber1 })));
                Assert.Equal(0L, h.Db.Scalar<long>("SELECT license_points FROM rms_citizens WHERE identifier = 'CID-100'"));
                Assert.Equal("valid", h.Db.QuerySingle("SELECT license_status FROM rms_citizens WHERE identifier = 'CID-100'").GetString("license_status"));
                Assert.Contains(notifications, n => n.Title.StartsWith("Veredicto", StringComparison.Ordinal));

                h.Bus.Publish(new ConsoleCommandEvent("booking", "CID-200 PC-487"));
                WaitForVerdicts(h, justice, verdicts, 2);
                VerdictIssuedEvent guilty = verdicts[1];
                Assert.Equal("guilty", guilty.Verdict);
                Assert.Equal("CID-200", guilty.Defendant);
                Assert.Equal(3000d, guilty.Fine, 2);
                Assert.Equal(3, guilty.Points);
                Assert.Equal(120, guilty.JailSeconds);
                Assert.Equal(10000d, guilty.Bail, 2);
                Assert.Equal("none", guilty.LicenseAction);
                Assert.Contains("Grand theft", guilty.LegalBasis);
                Assert.Equal(3L, h.Db.Scalar<long>("SELECT license_points FROM rms_citizens WHERE identifier = 'CID-200'"));
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM rms_criminal_history WHERE case_number = @n AND verdict = 'guilty' AND points = 3", EcoParams.From(new { n = guilty.CaseNumber })));
            }
        }

        private static void WaitForVerdicts(EcoTestHarness h, EcoJusticeResource justice, List<VerdictIssuedEvent> verdicts, int expected)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (verdicts.Count < expected && watch.ElapsedMilliseconds < 6000)
            {
                h.Manager.Tick();
                Thread.Sleep(20);
            }
            Assert.True(verdicts.Count >= expected, "Timed out waiting for deferred verdict. Count=" + verdicts.Count);
        }
    }
}
