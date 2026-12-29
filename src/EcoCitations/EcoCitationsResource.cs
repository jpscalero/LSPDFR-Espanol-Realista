using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoCitations
{
    /// <summary>Spanish official citations, multi-session police cases and printable A4 documents.</summary>
    public sealed class EcoCitationsResource : IEcoResource
    {
        private static readonly string[] DniLetters = { "T","R","W","A","G","M","Y","F","P","D","X","B","N","J","Z","S","Q","V","H","L","C","K","E" };
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _corp = "CNP";
        private string _stationId = "lspd-mission-row";
        private IDisposable _subscription;
        private int _sequence;
        private readonly object _sync = new object();
        private readonly Random _random = new Random(12345);

        public string ResourceName { get { return "EcoCitations"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            ApplyConfig();
            _subscription = core.Events.Subscribe<ConsoleCommandEvent>(OnCommand);
            core.Log.Info("EcoCitations ready (multas, contratos e investigaciones).");
        }

        public void OnUnload()
        {
            if (_subscription != null) _subscription.Dispose();
            if (_config != null) { }
        }

        public void OnTick() { }

        private void ApplyConfig()
        {
            if (_config == null) return;
            _enabled = _config.GetBool("enabled", true);
            _corp = _config.GetString("corp", "CNP");
            _stationId = _config.GetString("stationId", "lspd-mission-row");
        }

        // ---------------------------------------------------------------- DNI / NIE
        public static string GenerateDni(string seed)
        {
            uint hash = StableHash(seed ?? string.Empty);
            int number = (int)(hash % 100000000u);
            if (number < 10000000) number += 10000000;
            int mod = number % 23;
            return number.ToString("00000000", CultureInfo.InvariantCulture) + DniLetters[mod];
        }

        public static string GenerateSpanishDni(string seed) { return GenerateDni(seed); }
        public static string GenerateDniNie(string seed) { return GenerateDni(seed); }

        public static bool IsValidDni(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string v = value.Trim().ToUpperInvariant();
            if (v.Length != 9) return false;
            string digits = v.Substring(0, 8);
            foreach (char c in digits) if (!char.IsDigit(c)) return false;
            int number;
            if (!int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return false;
            char letter = v[8];
            return letter == DniLetters[number % 23][0];
        }

        public static bool IsValidSpanishDni(string value) { return IsValidDni(value); }

        public static string GenerateNIE(string seed)
        {
            uint hash = StableHash((seed ?? string.Empty) + "|nie");
            char prefix = "XYZ"[(int)(hash % 3)];
            int number = (int)((hash >> 8) % 10000000u);
            if (number < 1000000) number += 1000000;
            int prefixValue = prefix == 'X' ? 0 : prefix == 'Y' ? 1 : 2;
            int full = prefixValue * 10000000 + number;
            return prefix + number.ToString("0000000", CultureInfo.InvariantCulture) + DniLetters[full % 23];
        }

        public static bool IsValidNIE(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string v = value.Trim().ToUpperInvariant();
            if (v.Length != 9) return false;
            char prefix = v[0];
            if (prefix != 'X' && prefix != 'Y' && prefix != 'Z') return false;
            string digits = v.Substring(1, 7);
            foreach (char c in digits) if (!char.IsDigit(c)) return false;
            int prefixValue = prefix == 'X' ? 0 : prefix == 'Y' ? 1 : 2;
            int number;
            if (!int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return false;
            int full = prefixValue * 10000000 + number;
            return v[8] == DniLetters[full % 23][0];
        }

        public static bool IsValidSpanishIdentifier(string value)
        {
            return IsValidDni(value) || IsValidNIE(value);
        }

        // ---------------------------------------------------------------- helpers
        private static uint StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                string value = text ?? string.Empty;
                for (int i = 0; i < value.Length; i++) { hash ^= value[i]; hash *= 16777619u; }
                return hash == 0 ? 1u : hash;
            }
        }

        private string DocumentsRoot()
        {
            string dir = _core.ResourceDirectory;
            // resourceDir is .../EcoSystem/Resources/EcoCitations -> go up to EcoSystem
            string ecoSystem = Path.GetFullPath(Path.Combine(dir, "..", ".."));
            string docs = Path.Combine(ecoSystem, "documents");
            try { Directory.CreateDirectory(docs); } catch { }
            return docs;
        }

        private string NextNumber(string prefix)
        {
            lock (_sync)
            {
                _sequence++;
                return prefix + "-" + DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-" + _sequence.ToString("D4", CultureInfo.InvariantCulture);
            }
        }

        private void OnCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null || _core == null) return;
            string cmd = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (cmd == "multa" || cmd == "citation" || cmd == "citations")
            {
                HandleCitationCommand(evt.Argument);
            }
            else if (cmd == "case" || cmd == "expediente" || cmd == "contrato")
            {
                HandleCaseCommand(evt.Argument);
            }
        }

        private void HandleCitationCommand(string arg)
        {
            string[] a = (arg ?? string.Empty).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // eco multa <offender> <dni> <amount> <reason...>
            string offender = a.Length > 0 ? a[0] : "Ciudadano";
            string dni = a.Length > 1 ? a[1] : GenerateDni(offender);
            double amount = 100d;
            if (a.Length > 2) double.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out amount);
            string reason = a.Length > 3 ? string.Join(" ", a, 3, a.Length - 3) : "Infracción de tráfico";
            IssueCitation(offender, dni, amount, reason, string.Empty, string.Empty);
        }

        public string IssueCitation(string offenderName, string offenderDni, double amount, string reason, string locationStreet, string caseNumber, int pointsDeducted = 0, bool vehicleImmobilized = false)
        {
            if (_core == null) return string.Empty;
            lock (_sync)
            {
                string number = NextNumber("BD");
                string csv = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
                DateTimeOffset now = DateTimeOffset.UtcNow;
                // DGT points deduction
                int pointsBefore = 12;
                int pointsAfter = 12;
                if (!string.IsNullOrWhiteSpace(offenderDni))
                {
                    try
                    {
                        EcoRow existing = _core.Database.QuerySingle("SELECT license_points FROM rms_citizens WHERE dni_nie = @d OR identifier = @d", EcoParams.From(new { d = offenderDni }));
                        int penalty = existing != null ? existing.GetInt("license_points") : 0;
                        pointsBefore = Math.Max(0, 12 - penalty);
                        if (pointsDeducted > 0)
                        {
                            _core.Database.Execute("UPDATE rms_citizens SET license_points = license_points + @p, updated_at_utc = @now WHERE dni_nie = @d OR identifier = @d",
                                EcoParams.From(new { p = pointsDeducted, now = now, d = offenderDni }));
                            // revoke if reached threshold
                            EcoRow after = _core.Database.QuerySingle("SELECT license_points FROM rms_citizens WHERE dni_nie = @d OR identifier = @d", EcoParams.From(new { d = offenderDni }));
                            int newPenalty = after != null ? after.GetInt("license_points") : penalty + pointsDeducted;
                            if (newPenalty >= 12)
                                _core.Database.Execute("UPDATE rms_citizens SET license_status = 'revoked', points_revoked_count = points_revoked_count + 1, updated_at_utc = @now WHERE dni_nie = @d OR identifier = @d",
                                    EcoParams.From(new { now = now, d = offenderDni }));
                            pointsAfter = Math.Max(0, 12 - newPenalty);
                        }
                        else
                        {
                            pointsAfter = pointsBefore;
                        }
                    }
                    catch { }
                }
                string docPath = Path.Combine(DocumentsRoot(), "boletines", number + ".html");
                try { Directory.CreateDirectory(Path.GetDirectoryName(docPath)); } catch { }
                string html = BuildCitationHtml(number, csv, offenderName, offenderDni, amount, reason, locationStreet, caseNumber, now);
                try { File.WriteAllText(docPath, html, new UTF8Encoding(false)); } catch { }
                _core.Database.Execute(@"INSERT INTO official_citations
                    (citation_number, case_number, created_at_utc, local_datetime_text, corp, station_id, officer_name, officer_badge, officer_callsign, officer_rank,
                     offender_name, offender_dni, offender_data_source, location_street, location_zone, category, reason_summary, amount_eur, prompt_pay_eur, points_deducted, offender_points_before, offender_points_after, vehicle_immobilized, status, csv_code, document_path)
                    VALUES (@n,@case,@now,@dt,@corp,@station,@officer,@badge,@callsign,@rank,@oname,@odni,@osrc,@street,@zone,@cat,@reason,@amt,@prompt,@pts,@pb,@pa,@vi,'notificada',@csv,@path)",
                    EcoParams.From(new
                    {
                        n = number, @case = caseNumber, now = now, dt = now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                        corp = _corp, station = _stationId, officer = "Agente", badge = "TIP-0001", callsign = "1", rank = "Agente",
                        oname = offenderName, odni = offenderDni, osrc = "generated", street = locationStreet, zone = "",
                        cat = "traffic", reason = reason, amt = amount, prompt = amount * 0.5, pts = pointsDeducted, pb = pointsBefore, pa = pointsAfter, vi = vehicleImmobilized ? 1 : 0, csv = csv, path = docPath
                    }));
                _core.Database.Execute(@"INSERT INTO official_documents (entity_type, entity_number, csv_code, html_path, summary_text, payload_json, created_at_utc)
                    VALUES (@t,@n,@csv,@path,@summary,@payload,@now)",
                    EcoParams.From(new { t = "citation", n = number, csv = csv, path = docPath, summary = reason, payload = "{}", now = now }));
                _core.Database.Execute(@"INSERT INTO document_audit_log (entity_type, entity_number, action, actor_badge, details, created_at_utc)
                    VALUES (@t,@n,'created',@badge,@details,@now)",
                    EcoParams.From(new { t = "citation", n = number, badge = "TIP-0001", details = reason, now = now }));
                UpdateManifest();
                if (_core.Log != null) _core.Log.Info("Multia emitida: " + number);
                return number;
            }
        }

        public string CreateCase(string contractType, string title, string locationStreet, string originSource, string officerBadge, string officerName)
        {
            if (_core == null) return string.Empty;
            lock (_sync)
            {
                string number = NextNumber("EXP");
                DateTimeOffset now = DateTimeOffset.UtcNow;
                _core.Database.Execute(@"INSERT INTO police_cases
                    (case_number, contract_type, title, status, priority, station_id, officer_badge, officer_name, location_street, origin_source, opened_at_utc, updated_at_utc)
                    VALUES (@n,@ct,@t,'abierto','media',@st,@badge,@name,@street,@origin,@now,@now)",
                    EcoParams.From(new { n = number, ct = contractType, t = title, st = _stationId, badge = officerBadge, name = officerName, street = locationStreet, origin = originSource, now = now }));
                _core.Database.Execute(@"INSERT INTO case_events (case_id, event_type, description, officer_badge, occurred_at_utc)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), 'opened', @desc, @badge, @now)",
                    EcoParams.From(new { n = number, desc = title, badge = officerBadge, now = now }));
                string docPath = Path.Combine(DocumentsRoot(), "expedientes", number + ".html");
                try { Directory.CreateDirectory(Path.GetDirectoryName(docPath)); } catch { }
                string html = BuildCaseHtml(number, contractType, title, locationStreet, officerName, officerBadge, now);
                try { File.WriteAllText(docPath, html, new UTF8Encoding(false)); } catch { }
                _core.Database.Execute(@"INSERT INTO official_documents (entity_type, entity_number, html_path, summary_text, payload_json, created_at_utc)
                    VALUES (@t,@n,@path,@summary,@payload,@now)",
                    EcoParams.From(new { t = "case", n = number, path = docPath, summary = title, payload = "{}", now = now }));
                UpdateManifest();
                return number;
            }
        }

        public void AddCasePerson(string caseNumber, string dni, string name, string role, string source)
        {
            if (_core == null) return;
            lock (_sync)
            {
                _core.Database.Execute(@"INSERT INTO case_persons (case_id, citizen_dni, person_name, role, data_source, notes)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @dni, @name, @role, @src, '')",
                    EcoParams.From(new { n = caseNumber, dni = dni, name = name, role = role, src = source }));
            }
        }

        public void AddCaseVehicle(string caseNumber, string plate, string model, string color, string role, string source)
        {
            if (_core == null) return;
            lock (_sync)
            {
                _core.Database.Execute(@"INSERT INTO case_vehicles (case_id, plate, model, color, role, data_source, notes)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @plate, @model, @color, @role, @src, '')",
                    EcoParams.From(new { n = caseNumber, plate = plate, model = model, color = color, role = role, src = source }));
            }
        }

        public void AddCaseStatement(string caseNumber, string personName, string dni, string role, string text, bool simulated)
        {
            if (_core == null) return;
            lock (_sync)
            {
                _core.Database.Execute(@"INSERT INTO case_statements (case_id, person_name, citizen_dni, role, statement_text, is_simulated, recorded_at_utc)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @name, @dni, @role, @text, @sim, @now)",
                    EcoParams.From(new { n = caseNumber, name = personName, dni = dni, role = role, text = text, sim = simulated ? 1 : 0, now = DateTimeOffset.UtcNow }));
            }
        }

        public void CloseCase(string caseNumber, string finalReport)
        {
            if (_core == null) return;
            lock (_sync)
            {
                _core.Database.Execute(@"UPDATE police_cases SET status='resuelto', final_report=@r, closed_at_utc=@now, updated_at_utc=@now WHERE case_number=@n",
                    EcoParams.From(new { r = finalReport, now = DateTimeOffset.UtcNow, n = caseNumber }));
                _core.Database.Execute(@"INSERT INTO case_events (case_id, event_type, description, officer_badge, occurred_at_utc)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), 'closed', @desc, '', @now)",
                    EcoParams.From(new { n = caseNumber, desc = finalReport, now = DateTimeOffset.UtcNow }));
            }
        }

        private void HandleCaseCommand(string arg)
        {
            string[] a = (arg ?? string.Empty).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string type = a.Length > 0 ? a[0] : "denuncia ciudadana";
            string title = a.Length > 1 ? string.Join(" ", a, 1, a.Length - 1) : "Expediente policial";
            CreateCase(type, title, string.Empty, "manual", "TIP-0001", "Agente");
        }

        private string BuildCitationHtml(string number, string csv, string offender, string dni, double amount, string reason, string street, string caseNumber, DateTimeOffset now)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Boletín ").Append(number).Append("</title>");
            sb.Append("<style>body{font-family:Arial,sans-serif;margin:20px;} .a4{width:210mm;min-height:297mm;margin:auto;border:1px solid #ccc;padding:15mm;} h1{font-size:16px;} table{width:100%;border-collapse:collapse;} td,th{border:1px solid #999;padding:4px;font-size:12px;} .membrete{font-weight:bold;font-size:14px;}</style></head><body><div class=\"a4\">");
            sb.Append("<div class=\"membrete\">CUERPO NACIONAL DE POLICÍA - BOLETÍN DE DENUNCIA</div>");
            sb.Append("<p>Número: ").Append(number).Append(" | CSV: ").Append(csv).Append(" | Fecha: ").Append(now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)).Append("</p>");
            sb.Append("<h1>Datos del infractor</h1><table>");
            sb.Append("<tr><td>Nombre</td><td>").Append(offender).Append("</td></tr>");
            sb.Append("<tr><td>DNI/NIE</td><td>").Append(dni).Append("</td></tr>");
            sb.Append("<tr><td>Domicilio</td><td>San Andreas (generado)</td></tr>");
            sb.Append("</table>");
            sb.Append("<h1>Vehículo</h1><p>Matrícula: n/a | Modelo: n/a | Color: n/a | ITV: n/a | Seguro: n/a</p>");
            sb.Append("<h1>Hecho denunciado</h1><p>").Append(reason).Append("</p>");
            sb.Append("<p>Lugar: ").Append(string.IsNullOrWhiteSpace(street) ? "San Andreas" : street).Append(" | Coordenadas: 0,0,0</p>");
            sb.Append("<p>Precepto: LSV / RGC</p>");
            sb.Append("<h1>Importe</h1><p>Importe: ").Append(amount.ToString("F2", CultureInfo.InvariantCulture)).Append(" € | Pronto pago (-50%): ").Append((amount * 0.5).ToString("F2", CultureInfo.InvariantCulture)).Append(" €</p>");
            sb.Append("<h1>Agente denunciante</h1><p>Nombre: Agente | TIP/NIP: TIP-0001 | Indicativo: 1 | Rango: Agente | Comisaría: ").Append(_stationId).Append("</p>");
            sb.Append("<p>Firma digital: ____________________</p>");
            sb.Append("<p>Origen de datos: generated</p>");
            sb.Append("</div></body></html>");
            return sb.ToString();
        }

        private string BuildCaseHtml(string number, string contractType, string title, string street, string officerName, string officerBadge, DateTimeOffset now)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Expediente ").Append(number).Append("</title></head><body>");
            sb.Append("<h1>EXPEDIENTE ").Append(number).Append("</h1>");
            sb.Append("<p>Tipo: ").Append(contractType).Append(" | Título: ").Append(title).Append("</p>");
            sb.Append("<p>Abierto: ").Append(now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)).Append(" | Lugar: ").Append(street).Append("</p>");
            sb.Append("<p>Agente: ").Append(officerName).Append(" (").Append(officerBadge).Append(")</p>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        private void UpdateManifest()
        {
            try
            {
                string root = DocumentsRoot();
                StringBuilder sb = new StringBuilder();
                sb.Append("window.ECO_DOCUMENTS = [");
                // simple: list html files
                var files = Directory.GetFiles(root, "*.html", SearchOption.AllDirectories);
                bool first = true;
                foreach (string f in files)
                {
                    if (!first) sb.Append(",");
                    first = false;
                    string rel = f.Substring(root.Length).Replace('\\', '/');
                    sb.Append("{\"path\":\"").Append(rel).Append("\"}");
                }
                sb.Append("];");
                File.WriteAllText(Path.Combine(root, "manifest.js"), sb.ToString(), new UTF8Encoding(false));
                // index.html
                string index = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Documentos EcoSystem</title><script src=\"manifest.js\"></script></head><body><h1>Documentos oficiales</h1><div id=\"list\"></div><script>var d=window.ECO_DOCUMENTS||[];var h='';for(var i=0;i<d.length;i++)h+='<p>'+d[i].path+'</p>';document.getElementById('list').innerHTML=h;</script></body></html>";
                File.WriteAllText(Path.Combine(root, "index.html"), index, new UTF8Encoding(false));
            }
            catch { }
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS police_cases (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_number TEXT UNIQUE NOT NULL,
    contract_type TEXT,
    title TEXT,
    status TEXT NOT NULL DEFAULT 'abierto',
    priority TEXT,
    station_id TEXT,
    officer_badge TEXT,
    officer_name TEXT,
    location_street TEXT,
    location_zone TEXT,
    pos_x REAL,
    pos_y REAL,
    pos_z REAL,
    origin_source TEXT,
    summary TEXT,
    final_report TEXT,
    opened_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL,
    closed_at_utc TEXT
);
CREATE TABLE IF NOT EXISTS case_persons (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    citizen_dni TEXT,
    person_name TEXT,
    role TEXT,
    data_source TEXT,
    notes TEXT,
    FOREIGN KEY (case_id) REFERENCES police_cases(id)
);
CREATE TABLE IF NOT EXISTS case_vehicles (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    plate TEXT,
    model TEXT,
    color TEXT,
    role TEXT,
    data_source TEXT,
    notes TEXT,
    FOREIGN KEY (case_id) REFERENCES police_cases(id)
);
CREATE TABLE IF NOT EXISTS case_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    event_type TEXT,
    description TEXT,
    officer_badge TEXT,
    occurred_at_utc TEXT NOT NULL,
    FOREIGN KEY (case_id) REFERENCES police_cases(id)
);
CREATE TABLE IF NOT EXISTS case_statements (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id INTEGER NOT NULL,
    person_name TEXT,
    citizen_dni TEXT,
    role TEXT,
    statement_text TEXT,
    is_simulated INTEGER NOT NULL DEFAULT 0,
    recorded_at_utc TEXT NOT NULL,
    FOREIGN KEY (case_id) REFERENCES police_cases(id)
);
CREATE TABLE IF NOT EXISTS document_audit_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    entity_type TEXT,
    entity_number TEXT,
    action TEXT,
    actor_badge TEXT,
    details TEXT,
    created_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS official_citations (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    citation_number TEXT UNIQUE NOT NULL,
    case_number TEXT,
    created_at_utc TEXT NOT NULL,
    local_datetime_text TEXT,
    corp TEXT,
    station_id TEXT,
    officer_name TEXT,
    officer_badge TEXT,
    officer_callsign TEXT,
    officer_rank TEXT,
    offender_name TEXT,
    offender_dni TEXT,
    offender_dob TEXT,
    offender_address TEXT,
    offender_license_status TEXT,
    offender_points_before INTEGER,
    offender_points_after INTEGER,
    offender_data_source TEXT,
    vehicle_plate TEXT,
    vehicle_model TEXT,
    vehicle_color TEXT,
    vehicle_itv TEXT,
    vehicle_insurance TEXT,
    location_street TEXT,
    location_zone TEXT,
    pos_x REAL,
    pos_y REAL,
    pos_z REAL,
    category TEXT,
    legal_code TEXT,
    reason_summary TEXT,
    facts_detail TEXT,
    measured_value TEXT,
    legal_limit TEXT,
    amount_eur REAL,
    prompt_pay_eur REAL,
    points_deducted INTEGER,
    vehicle_immobilized INTEGER,
    criminal_offense INTEGER,
    status TEXT NOT NULL DEFAULT 'notificada',
    csv_code TEXT,
    document_path TEXT
);
CREATE TABLE IF NOT EXISTS official_documents (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    entity_type TEXT,
    entity_number TEXT,
    csv_code TEXT,
    html_path TEXT,
    summary_text TEXT,
    payload_json TEXT,
    created_at_utc TEXT NOT NULL
);
";
    }
}
