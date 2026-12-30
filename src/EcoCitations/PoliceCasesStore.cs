using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;

namespace EcoCore.Resources.EcoCitations
{
    /// <summary>SQLite persistence and cross-table DGT/RMS synchronization for citations, officer profile, and multi-session cases.</summary>
    internal sealed class PoliceCasesStore
    {
        private readonly IEcoCore _core;
        private int _sequence;

        public PoliceCasesStore(IEcoCore core)
        {
            _core = core ?? throw new ArgumentNullException("core");
        }

        public void Initialize(string defaultCorp, string defaultStationId)
        {
            _core.Database.ExecuteScript(Schema);
            EnsureDefaultOfficer(defaultCorp, defaultStationId);
            SeedSequenceFromDb();
        }

        private void SeedSequenceFromDb()
        {
            try
            {
                long countDocs = _core.Database.Scalar<long>("SELECT COUNT(*) FROM official_documents");
                long countCits = _core.Database.Scalar<long>("SELECT COUNT(*) FROM official_citations");
                long countCases = _core.Database.Scalar<long>("SELECT COUNT(*) FROM police_cases");
                _sequence = (int)Math.Max(countDocs, Math.Max(countCits, countCases));
            }
            catch { _sequence = 0; }
        }

        public string NextNumber(string prefix)
        {
            string day = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            for (int attempt = 0; attempt < 200; attempt++)
            {
                _sequence++;
                string candidate = prefix + "-" + day + "-" + _sequence.ToString("D4", CultureInfo.InvariantCulture);
                long existsCit = _core.Database.Scalar<long>("SELECT COUNT(*) FROM official_citations WHERE citation_number = @n", EcoParams.From(new { n = candidate }));
                long existsCase = _core.Database.Scalar<long>("SELECT COUNT(*) FROM police_cases WHERE case_number = @n", EcoParams.From(new { n = candidate }));
                long existsDoc = _core.Database.Scalar<long>("SELECT COUNT(*) FROM official_documents WHERE entity_number = @n", EcoParams.From(new { n = candidate }));
                if (existsCit == 0 && existsCase == 0 && existsDoc == 0) return candidate;
            }
            return prefix + "-" + day + "-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
        }

        public OfficerProfile GetOfficerProfile(string fallbackCorp, string fallbackStationId)
        {
            EcoRow row = _core.Database.QuerySingle("SELECT badge_number, full_name, rank_name, corp, callsign, station_id, unit_number, service_sector FROM officer_profile WHERE id = 1");
            if (row == null)
            {
                return new OfficerProfile
                {
                    Badge = "CNP-04281",
                    Name = "Agente 042",
                    Rank = "Policía",
                    Corp = string.IsNullOrWhiteSpace(fallbackCorp) ? "CNP" : fallbackCorp,
                    Callsign = "Z-104",
                    StationId = string.IsNullOrWhiteSpace(fallbackStationId) ? "lspd-mission-row" : fallbackStationId,
                    UnitNumber = "Z-104",
                    ServiceSector = "Seguridad Ciudadana"
                };
            }
            return new OfficerProfile
            {
                Badge = row.GetString("badge_number"),
                Name = row.GetString("full_name"),
                Rank = row.GetString("rank_name"),
                Corp = row.GetString("corp"),
                Callsign = row.GetString("callsign"),
                StationId = row.GetString("station_id"),
                UnitNumber = row.GetString("unit_number"),
                ServiceSector = row.GetString("service_sector")
            };
        }

        public void SaveOfficerProfile(OfficerProfile p)
        {
            if (p == null) return;
            _core.Database.Execute(@"INSERT INTO officer_profile (id, badge_number, full_name, rank_name, corp, callsign, station_id, unit_number, service_sector, updated_at_utc)
                VALUES (1, @b, @n, @r, @c, @cs, @s, @u, @sec, @now)
                ON CONFLICT(id) DO UPDATE SET badge_number=@b, full_name=@n, rank_name=@r, corp=@c, callsign=@cs, station_id=@s, unit_number=@u, service_sector=@sec, updated_at_utc=@now",
                EcoParams.From(new
                {
                    b = p.Badge ?? "CNP-04281",
                    n = p.Name ?? "Agente 042",
                    r = p.Rank ?? "Policía",
                    c = p.Corp ?? "CNP",
                    cs = p.Callsign ?? "Z-104",
                    s = p.StationId ?? "lspd-mission-row",
                    u = p.UnitNumber ?? "Z-104",
                    sec = p.ServiceSector ?? "Seguridad Ciudadana",
                    now = DateTimeOffset.UtcNow
                }));
        }

        private void EnsureDefaultOfficer(string corp, string stationId)
        {
            long count = _core.Database.Scalar<long>("SELECT COUNT(*) FROM officer_profile");
            if (count > 0) return;
            string effectiveCorp = string.IsNullOrWhiteSpace(corp) ? "CNP" : corp.Trim().ToUpperInvariant();
            string badge = effectiveCorp == "GC" ? "GC-08412" : effectiveCorp == "PL" ? "PL-01924" : "CNP-04281";
            string rank = effectiveCorp == "GC" ? "Guardia Civil" : "Policía";
            string callsign = effectiveCorp == "GC" ? "GCT-09" : effectiveCorp == "PL" ? "PM-204" : "Z-104";
            SaveOfficerProfile(new OfficerProfile
            {
                Badge = badge,
                Name = "Agente " + badge,
                Rank = rank,
                Corp = effectiveCorp,
                Callsign = callsign,
                StationId = string.IsNullOrWhiteSpace(stationId) ? "lspd-mission-row" : stationId,
                UnitNumber = callsign,
                ServiceSector = "Seguridad Ciudadana"
            });
        }

        public void HydrateDraftFromRms(CitationDraft draft)
        {
            if (draft == null) return;
            string dni = draft.OffenderDni;
            try
            {
                if (!string.IsNullOrWhiteSpace(dni))
                {
                    EcoRow row = _core.Database.QuerySingle(
                        "SELECT full_name, birth_date, address_street, address, license_status, dni_nie FROM rms_citizens WHERE dni_nie = @d OR identifier = @d",
                        EcoParams.From(new { d = dni }));
                    if (row != null)
                    {
                        if (string.IsNullOrWhiteSpace(draft.OffenderName) || draft.OffenderName == "Ciudadano no identificado")
                            draft.OffenderName = row.GetString("full_name");
                        if (string.IsNullOrWhiteSpace(draft.OffenderDob)) draft.OffenderDob = row.GetString("birth_date");
                        string addr = row.GetString("address_street");
                        if (string.IsNullOrWhiteSpace(addr)) addr = row.GetString("address");
                        if (!string.IsNullOrWhiteSpace(addr)) draft.OffenderAddress = addr;
                        if (!string.IsNullOrWhiteSpace(row.GetString("license_status"))) draft.OffenderLicenseStatus = row.GetString("license_status");
                        if (!string.IsNullOrWhiteSpace(row.GetString("dni_nie"))) draft.OffenderDni = row.GetString("dni_nie");
                        if (draft.OffenderDataSource == "Generado") draft.OffenderDataSource = "EcoRecords";
                    }
                }
            }
            catch { }

            try
            {
                if (!string.IsNullOrWhiteSpace(draft.VehiclePlate))
                {
                    string plateKey = draft.VehiclePlate.Trim().ToUpperInvariant();
                    EcoRow v = _core.Database.QuerySingle(
                        "SELECT model, brand_model, color, itv_status, itv_expiry, insurance_status, insurance_company FROM rms_vehicles WHERE plate = @p",
                        EcoParams.From(new { p = plateKey }));
                    if (v != null)
                    {
                        if (string.IsNullOrWhiteSpace(draft.VehicleModel))
                            draft.VehicleModel = !string.IsNullOrWhiteSpace(v.GetString("brand_model")) ? v.GetString("brand_model") : v.GetString("model");
                        if (string.IsNullOrWhiteSpace(draft.VehicleColor)) draft.VehicleColor = v.GetString("color");
                        if (string.IsNullOrWhiteSpace(draft.VehicleItv))
                            draft.VehicleItv = v.GetString("itv_status") + (string.IsNullOrWhiteSpace(v.GetString("itv_expiry")) ? "" : " (" + v.GetString("itv_expiry") + ")");
                        if (string.IsNullOrWhiteSpace(draft.VehicleInsurance))
                            draft.VehicleInsurance = v.GetString("insurance_status") + (string.IsNullOrWhiteSpace(v.GetString("insurance_company")) ? "" : " · " + v.GetString("insurance_company"));
                    }
                }
            }
            catch { }
        }

        public void ApplyDgtPointDeduction(string dniOrId, string offenderName, int pointsDeducted, DateTimeOffset now, out int pointsBefore, out int pointsAfter)
        {
            pointsBefore = 12;
            pointsAfter = 12;
            if (string.IsNullOrWhiteSpace(dniOrId)) return;
            try
            {
                long hasCitizens = _core.Database.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='rms_citizens'");
                if (hasCitizens == 0)
                {
                    pointsAfter = Math.Max(0, 12 - Math.Max(0, pointsDeducted));
                    return;
                }

                EcoRow existing = _core.Database.QuerySingle(
                    "SELECT identifier, dgt_points_balance, license_points, license_status FROM rms_citizens WHERE dni_nie = @d OR identifier = @d",
                    EcoParams.From(new { d = dniOrId }));

                if (existing == null)
                {
                    _core.Database.Execute(
                        @"INSERT OR IGNORE INTO rms_citizens (identifier, full_name, birth_date, gender, license_status, license_points, dgt_points_balance, license_max_points, points_revoked_count, dni_nie, address_street, license_class, address, created_at_utc, updated_at_utc)
                          VALUES (@id, @name, '1988-05-14', 'M', 'valid', 0, 12, 12, 0, @dni, 'Calle Mayor, 12 · Madrid', 'B', 'Calle Mayor, 12 · Madrid', @now, @now)",
                        EcoParams.From(new { id = dniOrId, name = string.IsNullOrWhiteSpace(offenderName) ? dniOrId : offenderName, dni = dniOrId, now = now }));
                    existing = _core.Database.QuerySingle(
                        "SELECT identifier, dgt_points_balance, license_points, license_status FROM rms_citizens WHERE dni_nie = @d OR identifier = @d",
                        EcoParams.From(new { d = dniOrId }));
                }
                if (existing == null) return;

                string canonicalId = existing.GetString("identifier");
                pointsBefore = !existing.IsNull("dgt_points_balance") ? existing.GetInt("dgt_points_balance") : Math.Max(0, 12 - existing.GetInt("license_points"));
                if (pointsDeducted <= 0) { pointsAfter = pointsBefore; return; }

                pointsAfter = Math.Max(0, pointsBefore - pointsDeducted);
                string curStatus = existing.GetString("license_status");
                bool revokeNow = pointsAfter <= 0 && !string.Equals(curStatus, "revoked", StringComparison.OrdinalIgnoreCase);
                string nextStatus = pointsAfter <= 0 ? "revoked" : (string.Equals(curStatus, "suspended", StringComparison.OrdinalIgnoreCase) ? "suspended" : "valid");
                _core.Database.Execute(
                    "UPDATE rms_citizens SET dgt_points_balance = @after, license_points = license_points + @pts, license_status = @status, points_revoked_count = points_revoked_count + @revInc, updated_at_utc = @now WHERE identifier = @id",
                    EcoParams.From(new { after = pointsAfter, pts = pointsDeducted, status = nextStatus, revInc = revokeNow ? 1 : 0, now = now, id = canonicalId }));
            }
            catch
            {
                pointsAfter = Math.Max(0, pointsBefore - Math.Max(0, pointsDeducted));
            }
        }

        public void RecordDgtPointsHistory(string dni, string offenderName, string citationNumber, int beforePts, int afterPts, int deducted, string reason, string officerBadge, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(dni)) return;
            try
            {
                _core.Database.Execute(
                    @"INSERT INTO dgt_points_history (citizen_dni, offender_name, citation_number, points_delta, points_before, points_after, reason, officer_badge, recorded_at_utc)
                      VALUES (@dni, @name, @cit, @delta, @before, @after, @reason, @badge, @now)",
                    EcoParams.From(new
                    {
                        dni = dni,
                        name = offenderName ?? string.Empty,
                        cit = citationNumber ?? string.Empty,
                        delta = -Math.Abs(deducted),
                        before = beforePts,
                        after = afterPts,
                        reason = reason ?? string.Empty,
                        badge = officerBadge ?? string.Empty,
                        now = now
                    }));
            }
            catch { }
        }

        public void InsertCitation(CitationDraft d, OfficerProfile officer, string number, string csv, double promptPayEur, int ptsBefore, int ptsAfter, string docPath, DateTimeOffset now)
        {
            _core.Database.Execute(@"INSERT INTO official_citations
                (citation_number, case_number, created_at_utc, local_datetime_text, corp, station_id, officer_name, officer_badge, officer_callsign, officer_rank,
                 offender_name, offender_dni, offender_dob, offender_address, offender_license_status, offender_points_before, offender_points_after, offender_data_source,
                 vehicle_plate, vehicle_model, vehicle_color, vehicle_itv, vehicle_insurance,
                 location_street, location_zone, pos_x, pos_y, pos_z,
                 category, legal_code, reason_summary, facts_detail, measured_value, legal_limit,
                 amount_eur, prompt_pay_eur, points_deducted, vehicle_immobilized, criminal_offense, status, csv_code, document_path)
                VALUES (@n,@case,@now,@dt,@corp,@station,@officer,@badge,@callsign,@rank,
                        @oname,@odni,@odob,@oaddr,@olic,@pb,@pa,@osrc,
                        @vplate,@vmodel,@vcolor,@vitv,@vins,
                        @street,@zone,@px,@py,@pz,
                        @cat,@lcode,@reason,@facts,@meas,@lim,
                        @amt,@prompt,@pts,@vi,@crim,'notificada',@csv,@path)",
                EcoParams.From(new
                {
                    n = number, @case = d.CaseNumber ?? string.Empty, now = now, dt = now.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                    corp = officer.Corp, station = officer.StationId, officer = officer.Name, badge = officer.Badge, callsign = officer.Callsign, rank = officer.Rank,
                    oname = d.OffenderName, odni = d.OffenderDni, odob = d.OffenderDob, oaddr = d.OffenderAddress, olic = d.OffenderLicenseStatus, pb = ptsBefore, pa = ptsAfter, osrc = d.OffenderDataSource,
                    vplate = d.VehiclePlate, vmodel = d.VehicleModel, vcolor = d.VehicleColor, vitv = d.VehicleItv, vins = d.VehicleInsurance,
                    street = d.LocationStreet, zone = d.LocationZone, px = d.Position.X, py = d.Position.Y, pz = d.Position.Z,
                    cat = d.Category, lcode = d.LegalCode, reason = d.ReasonSummary, facts = d.FactsDetail, meas = d.MeasuredValue, lim = d.LegalLimit,
                    amt = d.AmountEur, prompt = promptPayEur, pts = d.PointsDeducted, vi = d.VehicleImmobilized ? 1 : 0, crim = d.CriminalOffense ? 1 : 0, csv = csv, path = docPath
                }));
            RecordDocumentRow("citation", number, csv, docPath, d.ReasonSummary + " (" + d.OffenderName + ")", officer.Badge, now);
        }

        public void RecordDocumentRow(string entityType, string entityNumber, string csvCode, string htmlPath, string summaryText, string actorBadge, DateTimeOffset now)
        {
            _core.Database.Execute(@"INSERT INTO official_documents (entity_type, entity_number, csv_code, html_path, summary_text, payload_json, created_at_utc)
                VALUES (@t,@n,@csv,@path,@summary,@payload,@now)",
                EcoParams.From(new { t = entityType, n = entityNumber, csv = csvCode, path = htmlPath, summary = summaryText, payload = "{}", now = now }));
            _core.Database.Execute(@"INSERT INTO document_audit_log (entity_type, entity_number, action, actor_badge, details, created_at_utc)
                VALUES (@t,@n,'created',@badge,@details,@now)",
                EcoParams.From(new { t = entityType, n = entityNumber, badge = actorBadge, details = summaryText, now = now }));
        }

        public List<PoliceCaseSummary> ListCases(int limit = 25)
        {
            List<PoliceCaseSummary> list = new List<PoliceCaseSummary>();
            foreach (EcoRow r in _core.Database.Query("SELECT id, case_number, contract_type, title, status, priority, station_id, officer_badge, officer_name, location_street, location_zone, origin_source, summary, final_report, opened_at_utc, updated_at_utc, closed_at_utc FROM police_cases ORDER BY id DESC LIMIT @lim", EcoParams.From(new { lim = limit })))
            {
                list.Add(MapCase(r));
            }
            return list;
        }

        public PoliceCaseSummary GetCase(string caseNumber)
        {
            EcoRow r = _core.Database.QuerySingle("SELECT id, case_number, contract_type, title, status, priority, station_id, officer_badge, officer_name, location_street, location_zone, origin_source, summary, final_report, opened_at_utc, updated_at_utc, closed_at_utc FROM police_cases WHERE case_number = @n", EcoParams.From(new { n = caseNumber }));
            return r != null ? MapCase(r) : null;
        }

        private PoliceCaseSummary MapCase(EcoRow r)
        {
            long id = r.GetLong("id");
            string cn = r.GetString("case_number");
            return new PoliceCaseSummary
            {
                Id = id,
                CaseNumber = cn,
                ContractType = r.GetString("contract_type"),
                Title = r.GetString("title"),
                Status = r.GetString("status"),
                Priority = r.GetString("priority"),
                StationId = r.GetString("station_id"),
                OfficerBadge = r.GetString("officer_badge"),
                OfficerName = r.GetString("officer_name"),
                LocationStreet = r.GetString("location_street"),
                LocationZone = r.GetString("location_zone"),
                OriginSource = r.GetString("origin_source"),
                Summary = r.GetString("summary"),
                FinalReport = r.GetString("final_report"),
                OpenedAtUtc = r.GetString("opened_at_utc"),
                UpdatedAtUtc = r.GetString("updated_at_utc"),
                ClosedAtUtc = r.GetString("closed_at_utc"),
                PersonCount = (int)_core.Database.Scalar<long>("SELECT COUNT(*) FROM case_persons WHERE case_id = @id", EcoParams.From(new { id = id })),
                VehicleCount = (int)_core.Database.Scalar<long>("SELECT COUNT(*) FROM case_vehicles WHERE case_id = @id", EcoParams.From(new { id = id })),
                StatementCount = (int)_core.Database.Scalar<long>("SELECT COUNT(*) FROM case_statements WHERE case_id = @id", EcoParams.From(new { id = id })),
                CitationCount = (int)_core.Database.Scalar<long>("SELECT COUNT(*) FROM official_citations WHERE case_number = @cn", EcoParams.From(new { cn = cn }))
            };
        }

        public List<EcoRow> ListRecentDocuments(int limit = 200)
        {
            return new List<EcoRow>(_core.Database.Query("SELECT entity_type, entity_number, csv_code, html_path, summary_text, created_at_utc FROM official_documents ORDER BY id DESC LIMIT @lim", EcoParams.From(new { lim = limit })));
        }

        public const string Schema = @"
CREATE TABLE IF NOT EXISTS officer_profile (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    badge_number TEXT NOT NULL,
    full_name TEXT NOT NULL,
    rank_name TEXT NOT NULL,
    corp TEXT NOT NULL,
    callsign TEXT NOT NULL,
    station_id TEXT NOT NULL,
    unit_number TEXT,
    service_sector TEXT,
    updated_at_utc TEXT NOT NULL
);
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
CREATE TABLE IF NOT EXISTS dgt_points_history (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    citizen_dni TEXT NOT NULL,
    offender_name TEXT,
    citation_number TEXT,
    points_delta INTEGER NOT NULL,
    points_before INTEGER NOT NULL,
    points_after INTEGER NOT NULL,
    reason TEXT,
    officer_badge TEXT,
    recorded_at_utc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_police_cases_status ON police_cases(status);
CREATE INDEX IF NOT EXISTS idx_official_citations_dni ON official_citations(offender_dni);
CREATE INDEX IF NOT EXISTS idx_official_citations_plate ON official_citations(vehicle_plate);
CREATE INDEX IF NOT EXISTS idx_official_docs_created ON official_documents(id DESC);
CREATE INDEX IF NOT EXISTS idx_dgt_points_history_dni ON dgt_points_history(citizen_dni, id DESC);
CREATE INDEX IF NOT EXISTS idx_case_events_case ON case_events(case_id, id DESC);
CREATE VIEW IF NOT EXISTS v_active_police_cases AS
SELECT c.case_number, c.contract_type, c.title, c.status, c.priority, c.station_id, c.officer_badge, c.location_street, c.updated_at_utc
FROM police_cases c
WHERE c.status NOT IN ('resuelto','archivado');
CREATE VIEW IF NOT EXISTS v_revoked_drivers AS
SELECT d.citizen_dni, MAX(d.offender_name) AS offender_name, MIN(d.points_after) AS min_points, COUNT(*) AS deductions, MAX(d.recorded_at_utc) AS last_event_utc
FROM dgt_points_history d
WHERE d.points_after <= 0
GROUP BY d.citizen_dni;
";
    }
}
