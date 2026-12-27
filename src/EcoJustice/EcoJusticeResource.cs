using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoJustice
{
    /// <summary>Booking -> deferred trial -> verdict pipeline with automatic annulment on serious SOP violations.</summary>
    public sealed class EcoJusticeResource : IEcoResource
    {
        private sealed class ChargeDefinition
        {
            public string Code;
            public string Name;
            public double Fine;
            public int Points;
            public int JailSeconds;
            public double Bail;
            public string ClassName;
        }

        private sealed class VerdictResult
        {
            public long CaseId;
            public string CaseNumber;
            public string Defendant;
            public string Verdict;
            public double Fine;
            public int Points;
            public int JailSeconds;
            public double Bail;
            public string LegalBasis;
            public string LicenseAction;
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, List<ChargeDefinition>> _chargesByProfile = new Dictionary<string, List<ChargeDefinition>>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentQueue<VerdictResult> _completedVerdicts = new ConcurrentQueue<VerdictResult>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private int _verdictDelaySeconds = 20;
        private bool _annulOnSeriousViolation = true;
        private int _licenseSuspensionPoints = 12;
        private string _officer = "1-ADAM-12";
        private int _caseSequence;
        private bool _shutdown;
        private CancellationTokenSource _verdictCts;

        public string ResourceName { get { return "EcoJustice"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            _shutdown = false;
            _verdictCts = new CancellationTokenSource();
            core.Database.ExecuteScript(Schema);
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<ProcedureViolationEvent>(OnProcedureViolation);
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            ResumePendingCases();
            core.Log.Info("EcoJustice ready (deferred verdicts, delay " + _verdictDelaySeconds + " s).");
        }

        public void OnUnload()
        {
            _shutdown = true;
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            CancellationTokenSource cts = _verdictCts;
            _verdictCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
            VerdictResult ignored;
            while (_completedVerdicts.TryDequeue(out ignored)) { }
        }

        public void OnTick()
        {
            if (_shutdown) return;
            VerdictResult result;
            while (_completedVerdicts.TryDequeue(out result))
            {
                try { CommitVerdict(result); }
                catch (Exception ex) { if (_core != null) _core.Log.Error("No se pudo registrar el veredicto " + result.CaseNumber + ".", ex); }
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void LoadContent()
        {
            _chargesByProfile.Clear();
            object parsed = EcoContent.LoadJson(typeof(EcoJusticeResource).Assembly, _core.ResourceDirectory, "data/charges.json", "EcoCore.Resources.EcoJustice.data.charges.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            Dictionary<string, object> profiles = EcoJson.AsObject(root.ContainsKey("profiles") ? root["profiles"] : null);
            foreach (KeyValuePair<string, object> pair in profiles)
            {
                List<ChargeDefinition> list = new List<ChargeDefinition>();
                foreach (object item in EcoJson.AsArray(pair.Value))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(item);
                    string code = EcoJson.GetString(obj, "code");
                    if (string.IsNullOrWhiteSpace(code)) continue;
                    list.Add(new ChargeDefinition
                    {
                        Code = code,
                        Name = EcoJson.GetString(obj, "name", code),
                        Fine = EcoJson.GetDouble(obj, "fine", 0d),
                        Points = EcoJson.GetInt(obj, "points", 0),
                        JailSeconds = EcoJson.GetInt(obj, "jailSeconds", 0),
                        Bail = EcoJson.GetDouble(obj, "bail", 0d),
                        ClassName = EcoJson.GetString(obj, "class", string.Empty)
                    });
                }
                _chargesByProfile[pair.Key] = list;
            }
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _verdictDelaySeconds = _config.GetInt("verdictDelaySeconds", 20, 0, 3600);
            _annulOnSeriousViolation = _config.GetBool("annulOnSeriousViolation", true);
            _licenseSuspensionPoints = _config.GetInt("licenseSuspensionPoints", 12, 1, 100);
            _officer = _config.GetString("defaultOfficer", "1-ADAM-12");
        }

        private List<ChargeDefinition> CurrentCharges()
        {
            string profileId = _core != null && _core.Profile != null ? _core.Profile.Id : "us_sa";
            List<ChargeDefinition> list;
            if (_chargesByProfile.TryGetValue(profileId, out list)) return list;
            if (_chargesByProfile.TryGetValue("us_sa", out list)) return list;
            return new List<ChargeDefinition>();
        }

        private void ResumePendingCases()
        {
            try
            {
                IReadOnlyList<EcoRow> rows = _core.Database.Query("SELECT id, case_number, defendant, due_at_utc FROM justice_cases WHERE status = 'pending'");
                for (int i = 0; i < rows.Count; i++)
                {
                    EcoRow row = rows[i];
                    DateTime due;
                    if (!DateTime.TryParse(row.GetString("due_at_utc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out due)) due = DateTime.UtcNow.AddSeconds(_verdictDelaySeconds);
                    ScheduleVerdict(row.GetLong("id"), row.GetString("case_number"), row.GetString("defendant"), new DateTimeOffset(due.ToUniversalTime(), TimeSpan.Zero));
                }
            }
            catch (Exception ex)
            {
                _core.Log.Warn("No se pudieron reanudar casos pendientes: " + ex.Message);
            }
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (command == "booking") { HandleBooking(evt.Argument); return; }
            if (command == "case") { DescribeCase((evt.Argument ?? string.Empty).Trim()); return; }
        }

        private void HandleBooking(string argument)
        {
            string[] tokens = (argument ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                StringBuilder sb = new StringBuilder();
                List<ChargeDefinition> charges = CurrentCharges();
                for (int i = 0; i < charges.Count; i++) { if (i > 0) sb.Append(", "); sb.Append(charges[i].Code); }
                EcoOutput.Print("[EcoJustice] Uso: eco booking <documento> <codigo penal>. Códigos: " + sb);
                return;
            }
            string defendant = tokens[0].Trim().ToUpperInvariant();
            string chargeCode = tokens[1].Trim();
            ChargeDefinition charge = null;
            List<ChargeDefinition> list = CurrentCharges();
            for (int i = 0; i < list.Count; i++) { if (string.Equals(list[i].Code, chargeCode, StringComparison.OrdinalIgnoreCase)) { charge = list[i]; break; } }
            if (charge == null)
            {
                EcoOutput.Print("[EcoJustice] Código penal desconocido para el perfil " + _core.Profile.Id + ": '" + chargeCode + "'.");
                return;
            }
            string caseNumber = CreateBooking(defendant, charge);
            if (!string.IsNullOrEmpty(caseNumber))
                EcoOutput.Print("[EcoJustice] Booking " + caseNumber + ": " + defendant + " | " + charge.Code + " " + charge.Name + ". Veredicto en " + _verdictDelaySeconds + " s.");
        }

        private string CreateBooking(string defendant, ChargeDefinition charge)
        {
            lock (_sync)
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                string caseNumber = string.Empty;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    _caseSequence++;
                    string candidate = "CASE-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + (_caseSequence % 1000).ToString("000", CultureInfo.InvariantCulture);
                    EcoRow existing = _core.Database.QuerySingle("SELECT id FROM justice_cases WHERE case_number = @number", EcoParams.From(new { number = candidate }));
                    if (existing == null) { caseNumber = candidate; break; }
                }
                if (caseNumber.Length == 0) caseNumber = "CASE-" + Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant();
                DateTimeOffset dueAt = now.AddSeconds(_verdictDelaySeconds);
                long caseId;
                using (IEcoTransaction tx = _core.Database.BeginTransaction())
                {
                    tx.Execute("INSERT INTO justice_cases (case_number, defendant, identifier, status, officer, procedure_violation, due_at_utc, created_at_utc) VALUES (@number, @defendant, @defendant, 'pending', @officer, 0, @dueAt, @now)",
                        EcoParams.From(new { number = caseNumber, defendant = defendant, officer = _officer, dueAt = dueAt, now = now }));
                    caseId = tx.Scalar<long>("SELECT last_insert_rowid()");
                    tx.Execute("INSERT INTO justice_case_charges (case_id, charge_code, charge_name, fine, points, jail_seconds, bail, class) VALUES (@caseId, @code, @name, @fine, @points, @jail, @bail, @class)",
                        EcoParams.From(new { caseId = caseId, code = charge.Code, name = charge.Name, fine = charge.Fine, points = charge.Points, jail = charge.JailSeconds, bail = charge.Bail, @class = charge.ClassName }));
                    tx.Execute("INSERT INTO justice_bookings (case_id, officer, notes, booked_at_utc) VALUES (@caseId, @officer, @notes, @now)",
                        EcoParams.From(new { caseId = caseId, officer = _officer, notes = "Booking " + charge.Code, now = now }));
                    tx.Commit();
                }
                _core.Log.Info("Booking " + caseNumber + " para " + defendant + " (" + charge.Code + "). Veredicto diferido " + _verdictDelaySeconds + " s.");
                ScheduleVerdict(caseId, caseNumber, defendant, dueAt);
                return caseNumber;
            }
        }

        private void ScheduleVerdict(long caseId, string caseNumber, string defendant, DateTimeOffset dueAtUtc)
        {
            CancellationTokenSource cts = _verdictCts;
            if (cts == null || _shutdown) return;
            CancellationToken token;
            try { token = cts.Token; }
            catch (ObjectDisposedException) { return; }
            Task.Run(async delegate
            {
                try
                {
                    TimeSpan wait = dueAtUtc - DateTimeOffset.UtcNow;
                    if (wait > TimeSpan.Zero) await Task.Delay(wait, token).ConfigureAwait(false);
                    if (token.IsCancellationRequested || _shutdown) return;
                    VerdictResult result = ComputeVerdict(caseId, caseNumber, defendant);
                    if (result != null && !token.IsCancellationRequested && !_shutdown) _completedVerdicts.Enqueue(result);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    if (_core != null) { try { _core.Log.Warn("Cálculo diferido del veredicto " + caseNumber + " falló: " + ex.Message); } catch { } }
                }
            }, token);
        }

        private VerdictResult ComputeVerdict(long caseId, string caseNumber, string defendant)
        {
            if (_core == null) return null;
            EcoRow caseRow = _core.Database.QuerySingle("SELECT procedure_violation FROM justice_cases WHERE id = @id", EcoParams.From(new { id = caseId }));
            if (caseRow == null) return null;
            bool procedureViolation = caseRow.GetInt("procedure_violation") != 0;
            IReadOnlyList<EcoRow> charges = _core.Database.Query("SELECT charge_name, fine, points, jail_seconds, bail FROM justice_case_charges WHERE case_id = @caseId", EcoParams.From(new { caseId = caseId }));
            double fine = 0d, bail = 0d;
            int points = 0, jail = 0;
            StringBuilder basis = new StringBuilder();
            for (int i = 0; i < charges.Count; i++)
            {
                EcoRow row = charges[i];
                fine += row.GetDouble("fine");
                bail += row.GetDouble("bail");
                points += row.GetInt("points");
                jail += row.GetInt("jail_seconds");
                if (basis.Length > 0) basis.Append("; ");
                basis.Append(row.GetString("charge_name"));
            }
            IEcoProfile profile = _core.Profile;
            bool annulled = procedureViolation && _annulOnSeriousViolation;
            VerdictResult result = new VerdictResult();
            result.CaseId = caseId;
            result.CaseNumber = caseNumber;
            result.Defendant = defendant;
            if (annulled)
            {
                result.Verdict = "annulled";
                result.Fine = 0d;
                result.Points = 0;
                result.JailSeconds = 0;
                result.Bail = 0d;
                result.LegalBasis = profile != null ? profile.GetText("dismissedByProcedure", "Case dismissed due to a serious SOP violation.") : "Case dismissed due to a serious SOP violation.";
                result.LicenseAction = "none";
            }
            else
            {
                result.Verdict = "guilty";
                result.Fine = fine;
                result.Points = points;
                result.JailSeconds = jail;
                result.Bail = bail;
                result.LegalBasis = basis.Length > 0 ? basis.ToString() : "Charges";
                result.LicenseAction = points >= _licenseSuspensionPoints ? "suspended" : "none";
            }
            return result;
        }

        private void CommitVerdict(VerdictResult result)
        {
            if (result == null || _core == null) return;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            using (IEcoTransaction tx = _core.Database.BeginTransaction())
            {
                tx.Execute("UPDATE justice_cases SET status = 'closed', verdict = @verdict, fine = @fine, points = @points, jail_seconds = @jail, bail = @bail, legal_basis = @basis, license_action = @licenseAction, verdict_at_utc = @now WHERE id = @id",
                    EcoParams.From(new { verdict = result.Verdict, fine = result.Fine, points = result.Points, jail = result.JailSeconds, bail = result.Bail, basis = result.LegalBasis, licenseAction = result.LicenseAction, now = now, id = result.CaseId }));
                tx.Execute("INSERT INTO justice_verdicts (case_id, case_number, verdict, fine, points, jail_seconds, bail, legal_basis, license_action, issued_at_utc) VALUES (@caseId, @number, @verdict, @fine, @points, @jail, @bail, @basis, @licenseAction, @now)",
                    EcoParams.From(new { caseId = result.CaseId, number = result.CaseNumber, verdict = result.Verdict, fine = result.Fine, points = result.Points, jail = result.JailSeconds, bail = result.Bail, basis = result.LegalBasis, licenseAction = result.LicenseAction, now = now }));
                tx.Commit();
            }
            _core.Events.Publish(new VerdictIssuedEvent(result.CaseNumber, result.Defendant, result.Verdict, result.Fine, result.Points, result.JailSeconds, result.Bail, result.LegalBasis, result.LicenseAction));
            string label = result.Verdict == "guilty" ? _core.Profile.GetText("verdictGuilty", "Guilty") : result.Verdict == "annulled" ? _core.Profile.GetText("annulled", "Annulled") : _core.Profile.GetText("verdictNotGuilty", "Not guilty");
            _core.Events.Publish(new NotificationEvent("Veredicto " + result.CaseNumber, label + " | " + result.Defendant + " | " + result.LegalBasis + (result.Verdict == "guilty" ? " | Multa " + _core.Profile.CurrencySymbol + result.Fine.ToString("0.00", CultureInfo.InvariantCulture) + " | " + result.Points + " pts" : string.Empty), result.Verdict == "guilty" ? NotificationLevel.Warning : NotificationLevel.Info));
            _core.Log.Info("Veredicto " + result.CaseNumber + ": " + result.Verdict + " (" + result.Defendant + ", " + result.Points + " pts).");
        }

        private void OnProcedureViolation(ProcedureViolationEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (!string.Equals(evt.Severity, "serious", StringComparison.OrdinalIgnoreCase)) return;
            lock (_sync)
            {
                int rows;
                if (!string.IsNullOrWhiteSpace(evt.CaseNumber))
                    rows = _core.Database.Execute("UPDATE justice_cases SET procedure_violation = 1 WHERE case_number = @number AND status IN ('pending', 'open')", EcoParams.From(new { number = evt.CaseNumber.Trim() }));
                else
                    rows = _core.Database.Execute("UPDATE justice_cases SET procedure_violation = 1 WHERE id = (SELECT id FROM justice_cases WHERE status IN ('pending', 'open') ORDER BY id DESC LIMIT 1)");
                if (rows > 0) _core.Log.Warn("Infracción grave (" + evt.Procedure + ") marcada en caso; el veredicto se anulará de forma por defecto.");
            }
        }

        private void DescribeCase(string caseNumber)
        {
            if (string.IsNullOrWhiteSpace(caseNumber)) { EcoOutput.Print("[EcoJustice] Uso: eco case <numero-de-caso>"); return; }
            EcoRow row = _core.Database.QuerySingle("SELECT case_number, defendant, status, verdict, fine, points, jail_seconds, bail, legal_basis, procedure_violation FROM justice_cases WHERE case_number = @number", EcoParams.From(new { number = caseNumber }));
            if (row == null) { EcoOutput.Print("[EcoJustice] Caso no encontrado: " + caseNumber); return; }
            EcoOutput.Print("[EcoJustice] " + row.GetString("case_number") + " | " + row.GetString("defendant") + " | " + row.GetString("status") +
                (string.IsNullOrEmpty(row.GetString("verdict")) ? string.Empty : " | " + row.GetString("verdict") + " | multa " + row.GetDouble("fine").ToString("0.00", CultureInfo.InvariantCulture) + " | " + row.GetInt("points") + " pts | " + row.GetString("legal_basis")));
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS justice_cases (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_number TEXT UNIQUE NOT NULL,
    defendant TEXT NOT NULL,
    identifier TEXT,
    status TEXT NOT NULL DEFAULT 'open',
    verdict TEXT,
    fine REAL NOT NULL DEFAULT 0,
    points INTEGER NOT NULL DEFAULT 0,
    jail_seconds INTEGER NOT NULL DEFAULT 0,
    bail REAL NOT NULL DEFAULT 0,
    legal_basis TEXT,
    license_action TEXT,
    procedure_violation INTEGER NOT NULL DEFAULT 0,
    officer TEXT,
    due_at_utc TEXT,
    created_at_utc TEXT NOT NULL,
    verdict_at_utc TEXT
);
CREATE TABLE IF NOT EXISTS justice_case_charges (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    charge_code TEXT,
    charge_name TEXT,
    fine REAL NOT NULL DEFAULT 0,
    points INTEGER NOT NULL DEFAULT 0,
    jail_seconds INTEGER NOT NULL DEFAULT 0,
    bail REAL NOT NULL DEFAULT 0,
    class TEXT
);
CREATE TABLE IF NOT EXISTS justice_bookings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    officer TEXT,
    notes TEXT,
    booked_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS justice_verdicts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    case_number TEXT,
    verdict TEXT,
    fine REAL NOT NULL DEFAULT 0,
    points INTEGER NOT NULL DEFAULT 0,
    jail_seconds INTEGER NOT NULL DEFAULT 0,
    bail REAL NOT NULL DEFAULT 0,
    legal_basis TEXT,
    license_action TEXT,
    issued_at_utc TEXT NOT NULL
);
";
    }
}
