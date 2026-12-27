using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoSOP
{
    /// <summary>Use-of-force auditing against the active regional checklist (Miranda vs Art. 520 LECrim) and disciplinary records.</summary>
    public sealed class EcoSOPResource : IEcoResource
    {
        private readonly object _sync = new object();
        private readonly HashSet<string> _rightsCases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _rightsKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool _rightsReadPending;
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private bool _requireBodycam = true;
        private bool _requireProbableCause = true;
        private int _disciplinaryThreshold = 3;
        private string _officer = "1-ADAM-12";
        private bool _bodycamActive;
        private int _auditCount;
        private int _violationCount;

        public string ResourceName { get { return "EcoSOP"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public bool BodycamActive { get { lock (_sync) return _bodycamActive; } }
        public int AuditCount { get { lock (_sync) return _auditCount; } }
        public int ViolationCount { get { lock (_sync) return _violationCount; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<UseOfForceEvent>(OnUseOfForce);
            core.Events.Subscribe<RightsReadEvent>(OnRightsRead);
            core.Events.Subscribe<BodycamStateChangedEvent>(OnBodycamChanged);
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Log.Info("EcoSOP ready (checklist " + RightsLabel() + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
        }

        public void OnTick() { }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void LoadContent()
        {
            _rightsKeys.Clear();
            object parsed = EcoContent.LoadJson(typeof(EcoSOPResource).Assembly, _core.ResourceDirectory, "data/sop.json", "EcoCore.Resources.EcoSOP.data.sop.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            Dictionary<string, object> profiles = EcoJson.AsObject(root.ContainsKey("profiles") ? root["profiles"] : null);
            foreach (KeyValuePair<string, object> pair in profiles)
            {
                Dictionary<string, object> profile = EcoJson.AsObject(pair.Value);
                _rightsKeys[pair.Key] = EcoJson.GetString(profile, "rightsKey", pair.Key == "es" ? "art520" : "miranda");
            }
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _requireBodycam = _config.GetBool("requireBodycam", true);
            _requireProbableCause = _config.GetBool("requireProbableCause", true);
            _disciplinaryThreshold = _config.GetInt("disciplinaryThreshold", 3, 1, 100);
            _officer = _config.GetString("defaultOfficer", "1-ADAM-12");
        }

        private string ProfileId()
        {
            return _core != null && _core.Profile != null ? _core.Profile.Id : "us_sa";
        }

        private string RightsProcedureKey()
        {
            string key;
            if (_rightsKeys.TryGetValue(ProfileId(), out key) && !string.IsNullOrWhiteSpace(key)) return key;
            return string.Equals(ProfileId(), "es", StringComparison.OrdinalIgnoreCase) ? "art520" : "miranda";
        }

        private string RightsLabel()
        {
            string fallback = RightsProcedureKey() == "art520" ? "Art. 520 LECrim" : "Miranda";
            return _core != null && _core.Profile != null ? _core.Profile.GetText("rights", fallback) : fallback;
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            string[] tokens = (evt.Argument ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (command == "audit")
            {
                string officer = tokens.Length > 0 ? tokens[0] : _officer;
                string caseNumber = tokens.Length > 1 ? tokens[1] : string.Empty;
                _core.Events.Publish(new UseOfForceEvent(officer, "Subject", "verbal", "command audit", string.Empty, caseNumber));
                return;
            }
            if (command == "rights")
            {
                string officer = tokens.Length > 0 ? tokens[0] : _officer;
                string caseNumber = tokens.Length > 1 ? tokens[1] : string.Empty;
                _core.Events.Publish(new RightsReadEvent(officer, "Subject", RightsLabel(), caseNumber));
                EcoOutput.Print("[EcoSOP] Derechos leídos (" + RightsLabel() + ") por " + officer + (string.IsNullOrEmpty(caseNumber) ? string.Empty : " en caso " + caseNumber) + ".");
                return;
            }
        }

        private void OnBodycamChanged(BodycamStateChangedEvent evt)
        {
            if (!_enabled || evt == null) return;
            lock (_sync) { _bodycamActive = evt.Active; }
        }

        private void OnRightsRead(RightsReadEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (string.IsNullOrWhiteSpace(evt.CaseNumber))
            {
                // A read without a case number applies only to the next use of force without a case number.
                lock (_sync) { _rightsReadPending = true; }
            }
            else
            {
                string key = evt.CaseNumber.Trim().ToUpperInvariant();
                lock (_sync) { _rightsCases.Add(key); }
            }
            _core.Log.Info("Derechos leídos (" + (string.IsNullOrWhiteSpace(evt.RightsType) ? RightsLabel() : evt.RightsType) + ") para " + evt.Subject + " por " + evt.Officer + ".");
        }

        private void OnUseOfForce(UseOfForceEvent evt)
        {
            if (!_enabled || evt == null) return;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string officer = string.IsNullOrWhiteSpace(evt.Officer) ? _officer : evt.Officer;
            string caseNumber = evt.CaseNumber ?? string.Empty;
            string key = caseNumber.Trim().ToUpperInvariant();
            bool rightsRead;
            lock (_sync)
            {
                if (key.Length > 0) rightsRead = _rightsCases.Contains(key);
                else
                {
                    rightsRead = _rightsReadPending;
                    _rightsReadPending = false;
                }
            }
            try
            {
                _core.Database.Execute("INSERT INTO sop_use_of_force (officer, subject, force_type, reason, location, case_number, created_at_utc) VALUES (@officer, @subject, @forceType, @reason, @location, @caseNumber, @now)",
                    EcoParams.From(new { officer = officer, subject = evt.Subject, forceType = evt.ForceType, reason = evt.Reason, location = evt.Location, caseNumber = caseNumber, now = now }));
                Audit(officer, evt.Subject ?? string.Empty, caseNumber, evt.Reason ?? string.Empty, now, rightsRead);
            }
            catch (Exception ex)
            {
                _core.Log.Error("EcoSOP: no se pudo registrar el uso de la fuerza.", ex);
            }
        }

        private void Audit(string officer, string subject, string caseNumber, string reason, DateTimeOffset now, bool rightsRead)
        {
            bool probableCause = !_requireProbableCause || !string.IsNullOrWhiteSpace(reason);
            bool bodycam = !_requireBodycam || _bodycamActive;
            string rightsKey = RightsProcedureKey();
            string rightsLabel = RightsLabel();

            List<KeyValuePair<string, string>> violations = new List<KeyValuePair<string, string>>();
            if (!rightsRead) violations.Add(new KeyValuePair<string, string>(rightsKey, "Falta de lectura de derechos: " + rightsLabel + "."));
            if (!probableCause) violations.Add(new KeyValuePair<string, string>("probableCause", "Falta de causa probable / motivo documentado."));
            if (!bodycam) violations.Add(new KeyValuePair<string, string>("bodycam", "Cámara corporal no activa durante el uso de la fuerza."));

            lock (_sync) { _auditCount++; }
            string violationText = string.Empty;
            for (int i = 0; i < violations.Count; i++) { if (i > 0) violationText += "; "; violationText += violations[i].Key; }

            _core.Database.Execute("INSERT INTO sop_audits (officer, subject, case_number, rights_type, rights_read, probable_cause, bodycam_active, compliant, violations, created_at_utc) VALUES (@officer, @subject, @caseNumber, @rightsType, @rightsRead, @probableCause, @bodycam, @compliant, @violations, @now)",
                EcoParams.From(new { officer = officer, subject = subject, caseNumber = caseNumber, rightsType = rightsLabel, rightsRead = rightsRead ? 1 : 0, probableCause = probableCause ? 1 : 0, bodycam = bodycam ? 1 : 0, compliant = violations.Count == 0 ? 1 : 0, violations = violationText, now = now }));

            if (violations.Count == 0)
            {
                _core.Log.Info("Auditoría SOP conforme para " + officer + " (" + rightsLabel + ").");
                return;
            }

            for (int i = 0; i < violations.Count; i++)
            {
                KeyValuePair<string, string> violation = violations[i];
                _core.Events.Publish(new ProcedureViolationEvent(violation.Key, "serious", violation.Value, officer, caseNumber));
                lock (_sync) { _violationCount++; }
            }
            UpdateDisciplinary(officer, now);
            _core.Events.Publish(new NotificationEvent("Auditoría SOP", "Infracción grave (" + violationText + ") | oficial " + officer, NotificationLevel.Warning));
            _core.Log.Warn("Auditoría SOP NO conforme: " + officer + " -> " + violationText);
        }

        private void UpdateDisciplinary(string officer, DateTimeOffset now)
        {
            EcoRow existing = _core.Database.QuerySingle("SELECT id, violation_count FROM sop_disciplinary_actions WHERE officer = @officer", EcoParams.From(new { officer = officer }));
            int count = existing != null ? existing.GetInt("violation_count") + 1 : 1;
            string level = count >= _disciplinaryThreshold ? "suspension" : "counseling";
            if (existing == null)
            {
                _core.Database.Execute("INSERT INTO sop_disciplinary_actions (officer, violation_count, action_level, last_violation_utc, updated_at_utc) VALUES (@officer, @count, @level, @now, @now)",
                    EcoParams.From(new { officer = officer, count = count, level = level, now = now }));
            }
            else
            {
                _core.Database.Execute("UPDATE sop_disciplinary_actions SET violation_count = @count, action_level = @level, last_violation_utc = @now, updated_at_utc = @now WHERE officer = @officer",
                    EcoParams.From(new { count = count, level = level, now = now, officer = officer }));
            }
            _core.Log.Warn("Expediente disciplinario de " + officer + ": " + count + " infracción(es), acción '" + level + "'.");
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS sop_use_of_force (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer TEXT NOT NULL,
    subject TEXT,
    force_type TEXT,
    reason TEXT,
    location TEXT,
    case_number TEXT,
    created_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS sop_audits (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer TEXT NOT NULL,
    subject TEXT,
    case_number TEXT,
    rights_type TEXT,
    rights_read INTEGER NOT NULL DEFAULT 0,
    probable_cause INTEGER NOT NULL DEFAULT 0,
    bodycam_active INTEGER NOT NULL DEFAULT 0,
    compliant INTEGER NOT NULL DEFAULT 1,
    violations TEXT,
    created_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS sop_disciplinary_actions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    officer TEXT UNIQUE NOT NULL,
    violation_count INTEGER NOT NULL DEFAULT 0,
    action_level TEXT,
    last_violation_utc TEXT,
    updated_at_utc TEXT NOT NULL
);
";
    }
}
