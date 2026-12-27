using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoJustice;
using EcoCore.Resources.EcoRecords;
using EcoCore.Resources.EcoSOP;
using Xunit;

namespace EcoCore.Tests
{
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
