using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoEvidence
{
    /// <summary>Pure field-test math: applies false positive / false negative rates to a random roll.</summary>
    public static class FieldTestCalculator
    {
        public static bool Evaluate(bool trulyPositive, double falsePositiveRate, double falseNegativeRate, double roll)
        {
            double fp = Clamp01(falsePositiveRate);
            double fn = Clamp01(falseNegativeRate);
            double r = Clamp01(roll);
            return trulyPositive ? r >= fn : r < fp;
        }

        private static double Clamp01(double value)
        {
            if (double.IsNaN(value) || value <= 0d) return 0d;
            if (value >= 1d) return 1d;
            return value;
        }
    }

    /// <summary>Evidence inventory, immutable custody chain and persistent lab jobs.</summary>
    public sealed class EcoEvidenceResource : IEcoResource
    {
        private sealed class EvidenceType
        {
            public string Id;
            public string Label;
            public bool FieldTest;
            public double FalsePositiveRate;
            public double FalseNegativeRate;
            public string LabTest;
            public int LabDelaySeconds;
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, EvidenceType> _types = new Dictionary<string, EvidenceType>(StringComparer.OrdinalIgnoreCase);
        private Random _random = new Random();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _officer = "1-ADAM-12";
        private bool _autoSendToLab = true;
        private bool _fieldTestEnabled = true;
        private bool _labEnabled = true;
        private int _defaultLabDelaySeconds = 30;
        private int _seed = 1337;
        private DateTime _nextLabCheckUtc = DateTime.MinValue;
        private int _labQueryRunning;
        private volatile bool _labHasQueuedJobs;
        private Task _labTask = Task.FromResult(0);
        private sealed class LabResult
        {
            public long JobId, EvidenceId;
            public string TestType, Result, Summary;
            public DateTimeOffset CompletedUtc;
        }
        private readonly ConcurrentQueue<LabResult> _labResults = new ConcurrentQueue<LabResult>();

        public string ResourceName { get { return "EcoEvidence"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        private EcoKey _quickKey = EcoKey.None;

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            LoadContent();
            ApplyConfig();
            _random = new Random(_seed);
            _config.Reloaded += OnConfigReloaded;
            _nextLabCheckUtc = DateTime.MinValue;
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Log.Info("EcoEvidence ready (" + _types.Count + " evidence types, lab jobs persistentes).");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            try { _labTask.Wait(1500); } catch { }
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                if (LspdfrBridge.IsKeyPressed(_quickKey)) DescribePendingLabs();
                DrainLabResults();
                if (_labEnabled)
                {
                    DateTime now = DateTime.UtcNow;
                    if (now >= _nextLabCheckUtc && Interlocked.CompareExchange(ref _labQueryRunning, 1, 0) == 0)
                    {
                        // SQLite polling/updates run on a worker thread; OnTick only publishes finished jobs.
                        // Idle backoff: first tick after load always checks; no queued jobs -> poll every 10 s.
                        _nextLabCheckUtc = now.AddMilliseconds(_labHasQueuedJobs ? 2000 : 10000);
                        _labTask = Task.Run(delegate
                        {
                            try { ProcessDueLabJobs(); }
                            catch (Exception ex) { if (_core != null) _core.Log.Debug("EcoEvidence lab: " + ex.Message); }
                            finally { Interlocked.Exchange(ref _labQueryRunning, 0); }
                        });
                    }
                }
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoEvidence lab tick: " + ex.Message); }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void LoadContent()
        {
            _types.Clear();
            object parsed = EcoContent.LoadJson(typeof(EcoEvidenceResource).Assembly, _core.ResourceDirectory, "data/evidence_types.json", "EcoCore.Resources.EcoEvidence.data.evidence_types.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            object typesValue;
            if (root.TryGetValue("types", out typesValue))
            {
                foreach (object item in EcoJson.AsArray(typesValue))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(item);
                    string id = EcoJson.GetString(obj, "id").Trim();
                    if (id.Length == 0) continue;
                    _types[id] = new EvidenceType
                    {
                        Id = id,
                        Label = EcoJson.GetString(obj, "label", id),
                        FieldTest = EcoJson.GetBool(obj, "fieldTest", false),
                        FalsePositiveRate = EcoJson.GetDouble(obj, "falsePositiveRate", 0d),
                        FalseNegativeRate = EcoJson.GetDouble(obj, "falseNegativeRate", 0d),
                        LabTest = EcoJson.GetString(obj, "labTest", string.Empty),
                        LabDelaySeconds = EcoJson.GetInt(obj, "labDelaySeconds", 0)
                    };
                }
            }
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _officer = _config.GetString("defaultOfficer", "1-ADAM-12");
            _autoSendToLab = _config.GetBool("autoSendToLab", true);
            _fieldTestEnabled = _config.GetBool("fieldTestEnabled", true);
            _labEnabled = _config.GetBool("labEnabled", true);
            _defaultLabDelaySeconds = _config.GetInt("labDelaySeconds", 30, 0, 3600);
            _seed = _config.GetInt("seed", 1337, 0, int.MaxValue);
            _quickKey = EcoKeys.Parse(_config.GetString("quickKey", "None"), EcoKey.None);
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (command == "evidence") { HandleEvidenceCommand(evt.Argument); return; }
            if (command == "lab") { DescribePendingLabs(); return; }
        }

        private void HandleEvidenceCommand(string argument)
        {
            string[] tokens = (argument ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                EcoOutput.Print("[EcoEvidence] Uso: eco evidence collect <tipo> <caso> [ubicacion] | Tipos: " + JoinTypeIds());
                return;
            }
            if (string.Equals(tokens[0], "queue", StringComparison.OrdinalIgnoreCase))
            {
                long id;
                if (tokens.Length == 2 && long.TryParse(tokens[1], out id) && id > 0) QueueLab(id);
                return;
            }
            if (string.Equals(tokens[0], "collect", StringComparison.OrdinalIgnoreCase))
            {
                if (tokens.Length < 3) { EcoOutput.Print("[EcoEvidence] Uso: eco evidence collect <tipo> <caso> [ubicacion]"); return; }
                string location = tokens.Length > 3 ? string.Join(" ", tokens, 3, tokens.Length - 3) : string.Empty;
                CollectEvidence(tokens[1], tokens[2], location, _officer);
                return;
            }
            if (string.Equals(tokens[0], "types", StringComparison.OrdinalIgnoreCase)) { EcoOutput.Print("[EcoEvidence] Tipos: " + JoinTypeIds()); return; }
            EcoOutput.Print("[EcoEvidence] Uso: eco evidence collect <tipo> <caso> [ubicacion]");
        }

        private void QueueLab(long id)
        {
            if (!_labEnabled) { EcoOutput.Print("[EcoEvidence] Laboratorio desactivado."); return; }
            lock (_sync)
            {
                EcoRow row = _core.Database.QuerySingle("SELECT evidence_type, status, officer, location FROM ev_items WHERE id=@id",
                    EcoParams.From(new { id }));
                EvidenceType type;
                if (row == null || row.GetString("status") != "collected" ||
                    !_types.TryGetValue(row.GetString("evidence_type"), out type) || string.IsNullOrEmpty(type.LabTest))
                { EcoOutput.Print("[EcoEvidence] La prueba no admite un nuevo envío."); return; }
                var now = DateTimeOffset.UtcNow;
                int delay = type.LabDelaySeconds > 0 ? type.LabDelaySeconds : _defaultLabDelaySeconds;
                using (IEcoTransaction tx = _core.Database.BeginTransaction())
                {
                    tx.Execute("INSERT INTO ev_lab_jobs(evidence_id,test_type,status,due_at_utc,created_at_utc) VALUES(@id,@test,@status,@due,@now)",
                        EcoParams.From(new { id, test=type.LabTest, status="queued", due=now.AddSeconds(delay), now }));
                    long job = tx.Scalar<long>("SELECT last_insert_rowid()");
                    tx.Execute("UPDATE ev_items SET status=@status,lab_job_id=@job,updated_at_utc=@now WHERE id=@id",
                        EcoParams.From(new { status="queued_lab", job, now, id }));
                    tx.Execute("INSERT INTO ev_custody_chain(evidence_id,action,officer,location,notes,occurred_at_utc) VALUES(@id,@action,@officer,@location,@notes,@now)",
                        EcoParams.From(new { id, action="sent_to_lab", officer=row.GetString("officer"), location=row.GetString("location"), notes="Lab #"+job, now }));
                    tx.Commit();
                }
                EcoOutput.Print("[EcoEvidence] Prueba enviada al laboratorio.");
            }
        }

        private string JoinTypeIds()
        {
            StringBuilder sb = new StringBuilder();
            foreach (string id in _types.Keys) { if (sb.Length > 0) sb.Append(", "); sb.Append(id); }
            return sb.ToString();
        }

        public long CollectEvidence(string typeId, string caseNumber, string location, string officer)
        {
            if (!_enabled || _core == null) return -1;
            EvidenceType type;
            if (string.IsNullOrWhiteSpace(typeId) || !_types.TryGetValue(typeId.Trim(), out type))
            {
                EcoOutput.Print("[EcoEvidence] Tipo de evidencia desconocido: '" + typeId + "'. Tipos: " + JoinTypeIds());
                return -1;
            }
            if (string.IsNullOrWhiteSpace(caseNumber)) { EcoOutput.Print("[EcoEvidence] Falta el número de caso."); return -1; }
            string who = string.IsNullOrWhiteSpace(officer) ? _officer : officer.Trim();
            string caseValue = caseNumber.Trim();
            string place = (location ?? string.Empty).Trim();
            string fieldTest = null;
            bool? fieldPositive = null;
            lock (_sync)
            {
                if (type.FieldTest && _fieldTestEnabled)
                {
                    bool trulyPositive = _random.NextDouble() < 0.6d;
                    double roll = _random.NextDouble();
                    bool result = FieldTestCalculator.Evaluate(trulyPositive, type.FalsePositiveRate, type.FalseNegativeRate, roll);
                    fieldPositive = result;
                    fieldTest = result ? "positive" : "negative";
                }
                DateTimeOffset now = DateTimeOffset.UtcNow;
                long evidenceId;
                string initialStatus = type.LabTest.Length > 0 && _autoSendToLab && _labEnabled ? "queued_lab" : "collected";
                using (IEcoTransaction tx = _core.Database.BeginTransaction())
                {
                    tx.Execute("INSERT INTO ev_items (evidence_type, case_number, location, officer, field_test_result, status, created_at_utc, updated_at_utc) VALUES (@type, @caseNumber, @location, @officer, @fieldTest, @status, @now, @now)",
                        EcoParams.From(new { type = type.Id, caseNumber = caseValue, location = place, officer = who, fieldTest = fieldTest ?? string.Empty, status = initialStatus, now = now }));
                    evidenceId = tx.Scalar<long>("SELECT last_insert_rowid()");
                    tx.Execute("INSERT INTO ev_custody_chain (evidence_id, action, officer, location, notes, occurred_at_utc) VALUES (@evidenceId, 'collected', @officer, @location, @notes, @now)",
                        EcoParams.From(new { evidenceId = evidenceId, officer = who, location = place, notes = type.Label, now = now }));
                    tx.Commit();
                }
                _core.Database.Execute("INSERT INTO ev_inventory (officer, item_count, updated_at_utc) VALUES (@officer, 1, @now) ON CONFLICT(officer) DO UPDATE SET item_count = item_count + 1, updated_at_utc = @now",
                    EcoParams.From(new { officer = who, now = now }));
                if (initialStatus == "queued_lab")
                {
                    int delay = type.LabDelaySeconds > 0 ? type.LabDelaySeconds : _defaultLabDelaySeconds;
                    long jobId = CreateLabJobLocked(evidenceId, type, now.AddSeconds(delay), now);
                    _core.Database.Execute("UPDATE ev_items SET lab_job_id = @jobId, updated_at_utc = @now WHERE id = @evidenceId", EcoParams.From(new { jobId = jobId, now = now, evidenceId = evidenceId }));
                    _core.Database.Execute("INSERT INTO ev_custody_chain (evidence_id, action, officer, location, notes, occurred_at_utc) VALUES (@evidenceId, 'sent_to_lab', @officer, @location, @notes, @now)",
                        EcoParams.From(new { evidenceId = evidenceId, officer = who, location = place, notes = "job #" + jobId + " " + type.LabTest, now = now }));
                }
                _core.Events.Publish(new EvidenceCollectedEvent(evidenceId, type.Id, caseValue, place, who, fieldPositive));
                _core.Log.Info("Evidencia #" + evidenceId + " recogida: " + type.Id + " (caso " + caseValue + ")" + (fieldTest != null ? ", test de campo " + fieldTest : string.Empty) + ".");
                return evidenceId;
            }
        }

        private long CreateLabJobLocked(long evidenceId, EvidenceType type, DateTimeOffset dueAt, DateTimeOffset now)
        {
            using (IEcoTransaction tx = _core.Database.BeginTransaction())
            {
                tx.Execute("INSERT INTO ev_lab_jobs (evidence_id, test_type, status, due_at_utc, created_at_utc) VALUES (@evidenceId, @testType, 'queued', @dueAt, @now)",
                    EcoParams.From(new { evidenceId = evidenceId, testType = type.LabTest, dueAt = dueAt, now = now }));
                long jobId = tx.Scalar<long>("SELECT last_insert_rowid()");
                tx.Commit();
                return jobId;
            }
        }

        private void DrainLabResults()
        {
            LabResult done;
            while (_labResults.TryDequeue(out done))
            {
                try
                {
                    _core.Events.Publish(new EvidenceLabCompletedEvent(done.JobId, done.EvidenceId, done.TestType, done.Result, done.Summary));
                    _core.Log.Info("Trabajo de laboratorio #" + done.JobId + " completado: " + done.Summary);
                }
                catch { }
            }
        }

        private int ProcessDueLabJobs()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            IReadOnlyList<EcoRow> jobs;
            try { jobs = _core.Database.Query("SELECT id, evidence_id, test_type, due_at_utc FROM ev_lab_jobs WHERE status = 'queued' ORDER BY due_at_utc LIMIT 8"); }
            catch { return 0; }
            _labHasQueuedJobs = jobs.Count > 0;
            if (jobs.Count == 0) return 0;
            int processed = 0;
            for (int i = 0; i < jobs.Count && processed < 3; i++)
            {
                EcoRow row = jobs[i];
                DateTimeOffset due;
                if (!DateTimeOffset.TryParse(row.GetString("due_at_utc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out due)) continue;
                if (due > now) continue;
                long jobId = row.GetLong("id");
                long evidenceId = row.GetLong("evidence_id");
                string testType = row.GetString("test_type");
                string result = (Math.Abs((jobId * 31L + evidenceId * 17L) % 100L) < 65L) ? "confirmed" : "inconclusive";
                string summary = testType + ": " + result + " (evidence #" + evidenceId.ToString(CultureInfo.InvariantCulture) + ")";
                DateTimeOffset completed = DateTimeOffset.UtcNow;
                int updated;
                lock (_sync)
                {
                    updated = _core.Database.Execute("UPDATE ev_lab_jobs SET status = 'completed', result = @result, summary = @summary, completed_at_utc = @now WHERE id = @id AND status = 'queued'",
                        EcoParams.From(new { result = result, summary = summary, now = completed, id = jobId }));
                    if (updated > 0)
                    {
                        _core.Database.Execute("UPDATE ev_items SET status = 'lab_completed', updated_at_utc = @now WHERE id = @evidenceId", EcoParams.From(new { now = completed, evidenceId = evidenceId }));
                        _core.Database.Execute("INSERT INTO ev_custody_chain (evidence_id, action, officer, location, notes, occurred_at_utc) VALUES (@evidenceId, 'lab_completed', 'LAB', 'Forensic Lab', @notes, @now)",
                            EcoParams.From(new { evidenceId = evidenceId, notes = summary, now = completed }));
                    }
                }
                if (updated > 0)
                {
                    _labResults.Enqueue(new LabResult { JobId = jobId, EvidenceId = evidenceId, TestType = testType, Result = result, Summary = summary, CompletedUtc = completed });
                    processed++;
                }
            }
            return jobs.Count;
        }

        private void DescribePendingLabs()
        {
            try
            {
                IReadOnlyList<EcoRow> jobs = _core.Database.Query("SELECT id, evidence_id, test_type, status FROM ev_lab_jobs ORDER BY id DESC LIMIT 10");
                if (jobs.Count == 0) { EcoOutput.Print("[EcoEvidence] No hay trabajos de laboratorio."); return; }
                for (int i = 0; i < jobs.Count; i++)
                {
                    EcoRow row = jobs[i];
                    EcoOutput.Print("[EcoEvidence] Lab #" + row.GetLong("id") + " | evidencia #" + row.GetLong("evidence_id") + " | " + row.GetString("test_type") + " | " + row.GetString("status"));
                }
            }
            catch (Exception ex) { EcoOutput.Print("[EcoEvidence] No se pudieron leer los trabajos: " + ex.Message); }
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS ev_inventory (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer TEXT UNIQUE NOT NULL,
    item_count INTEGER NOT NULL DEFAULT 0,
    updated_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS ev_items (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    evidence_type TEXT NOT NULL,
    case_number TEXT NOT NULL,
    location TEXT,
    officer TEXT,
    field_test_result TEXT,
    status TEXT NOT NULL DEFAULT 'collected',
    lab_job_id INTEGER,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS ev_custody_chain (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    evidence_id INTEGER NOT NULL,
    action TEXT NOT NULL,
    officer TEXT,
    location TEXT,
    notes TEXT,
    occurred_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS ev_lab_jobs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    evidence_id INTEGER NOT NULL,
    test_type TEXT,
    status TEXT NOT NULL DEFAULT 'queued',
    result TEXT,
    summary TEXT,
    due_at_utc TEXT NOT NULL,
    created_at_utc TEXT NOT NULL,
    completed_at_utc TEXT
);
CREATE TRIGGER IF NOT EXISTS ev_custody_chain_no_update BEFORE UPDATE ON ev_custody_chain
BEGIN
    SELECT RAISE(ABORT, 'ev_custody_chain is immutable');
END;
CREATE TRIGGER IF NOT EXISTS ev_custody_chain_no_delete BEFORE DELETE ON ev_custody_chain
BEGIN
    SELECT RAISE(ABORT, 'ev_custody_chain is immutable');
END;
";
    }
}
