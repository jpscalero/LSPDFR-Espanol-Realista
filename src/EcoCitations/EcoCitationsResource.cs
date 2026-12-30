using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoCitations
{
    /// <summary>Spanish official citations, multi-session police contracts/cases, live LSPDFR capture, and printable A4 HTML documents.</summary>
    public sealed class EcoCitationsResource : IEcoResource
    {
        private readonly object _sync = new object();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private readonly SpanishViolationsCatalog _catalog = new SpanishViolationsCatalog();

        private IEcoCore _core;
        private IEcoConfig _config;
        private PoliceCasesStore _store;
        private bool _enabled = true;
        private EcoKey _quickKey = EcoKey.F8;
        private string _corp = "CNP";
        private string _stationId = "lspd-mission-row";
        private DateTime _lastKeyUtc = DateTime.MinValue;

        private EcoLiveSubjectSnapshot _latestLive;
        private string _lastRadarSummary = string.Empty;
        private string _lastRadarPlate = string.Empty;
        private double _lastRadarSpeed;
        private double _lastRadarLimit;
        private string _lastRadarUnit = "km/h";
        private string _lastSobrietySummary = string.Empty;
        private double _lastSobrietyValue;
        private string _lastSobrietyUnit = string.Empty;
        private string _activeCalloutTitle = string.Empty;
        private string _activeCalloutZone = string.Empty;
        private string _activeCaseNumber = string.Empty;

        public string ResourceName { get { return "EcoCitations"; } }
        public Version Version { get { return new Version(2, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            ApplyConfig();
            _catalog.Load(core.ResourceDirectory);
            _store = new PoliceCasesStore(core);
            _store.Initialize(_corp, _stationId);
            EnsureArchiveFiles();

            _config.Reloaded += OnConfigReloaded;
            _subscriptions.Add(core.Events.Subscribe<ConsoleCommandEvent>(OnCommand));
            _subscriptions.Add(core.Events.Subscribe<LiveSubjectIdentifiedEvent>(OnLiveSubject));
            _subscriptions.Add(core.Events.Subscribe<RadarSpeedLockedEvent>(OnRadarSpeed));
            _subscriptions.Add(core.Events.Subscribe<SobrietyTestCompletedEvent>(OnSobriety));
            _subscriptions.Add(core.Events.Subscribe<CalloutStartedEvent>(OnCalloutStarted));
            _subscriptions.Add(core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted));
            _subscriptions.Add(core.Events.Subscribe<StationCustodyBookedEvent>(OnCustodyBooked));
            _subscriptions.Add(core.Events.Subscribe<EvidenceCollectedEvent>(OnEvidenceCollected));
            _subscriptions.Add(core.Events.Subscribe<StationWorkEvent>(OnStationWork));

            core.Log.Info("EcoCitations ready v2.0.0: " + _catalog.Entries.Count + " preceptos ES, tecla " + _quickKey + ", docs A4 en " + DocumentsRoot());
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            foreach (IDisposable sub in _subscriptions) { if (sub != null) sub.Dispose(); }
            _subscriptions.Clear();
            IEcoStationMenu menu = LspdfrBridge.Current as IEcoStationMenu;
            if (menu != null && menu.IsStationMenuOpen) menu.CloseStationMenu();
        }

        public void OnTick()
        {
            if (!_enabled || _core == null) return;
            if (_quickKey != EcoKey.None && LspdfrBridge.IsKeyPressed(_quickKey))
            {
                if ((DateTime.UtcNow - _lastKeyUtc).TotalMilliseconds < 250) return;
                _lastKeyUtc = DateTime.UtcNow;
                IEcoStationMenu menu = LspdfrBridge.Current as IEcoStationMenu;
                if (menu == null) return;
                if (menu.IsStationMenuOpen) { menu.CloseStationMenu(); return; }
                OpenMainMenu(menu);
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void ApplyConfig()
        {
            if (_config == null) return;
            _enabled = _config.GetBool("enabled", true);
            _quickKey = EcoKeys.Parse(_config.GetString("quickKey", "F8"), EcoKey.F8);
            _corp = _config.GetString("corp", "CNP");
            _stationId = _config.GetString("stationId", "lspd-mission-row");
        }

        // ---------------------------------------------------------------- DNI / NIE wrappers (shared helper)
        public static string GenerateDni(string seed) { return SpanishDniHelper.GenerateDni(seed); }
        public static string GenerateSpanishDni(string seed) { return SpanishDniHelper.GenerateDni(seed); }
        public static string GenerateDniNie(string seed) { return SpanishDniHelper.GenerateDni(seed); }
        public static string GenerateNIE(string seed) { return SpanishDniHelper.GenerateNie(seed); }
        public static string GenerateNie(string seed) { return SpanishDniHelper.GenerateNie(seed); }
        public static bool IsValidDni(string value) { return SpanishDniHelper.IsValidDni(value); }
        public static bool IsValidNIE(string value) { return SpanishDniHelper.IsValidNie(value); }
        public static bool IsValidNie(string value) { return SpanishDniHelper.IsValidNie(value); }
        public static bool IsValidSpanishDni(string value) { return SpanishDniHelper.IsValidDni(value); }
        public static bool IsValidSpanishIdentifier(string value) { return SpanishDniHelper.IsValidSpanishIdentifier(value); }

        // ---------------------------------------------------------------- Live context listeners
        private void OnLiveSubject(LiveSubjectIdentifiedEvent evt)
        {
            if (evt != null && evt.Snapshot != null)
            {
                lock (_sync) { _latestLive = evt.Snapshot; }
            }
        }

        private void OnRadarSpeed(RadarSpeedLockedEvent evt)
        {
            if (evt == null) return;
            lock (_sync)
            {
                _lastRadarPlate = evt.Plate ?? string.Empty;
                _lastRadarSpeed = evt.Speed;
                _lastRadarLimit = evt.Limit;
                _lastRadarUnit = string.IsNullOrWhiteSpace(evt.SpeedUnit) ? "km/h" : evt.SpeedUnit;
                _lastRadarSummary = evt.Speed.ToString("0", CultureInfo.InvariantCulture) + " " + _lastRadarUnit +
                    " (límite " + evt.Limit.ToString("0", CultureInfo.InvariantCulture) + " " + _lastRadarUnit + ")";
            }
        }

        private void OnSobriety(SobrietyTestCompletedEvent evt)
        {
            if (evt == null) return;
            lock (_sync)
            {
                _lastSobrietyValue = evt.Value;
                _lastSobrietyUnit = string.IsNullOrWhiteSpace(evt.Unit) ? "mg/l" : evt.Unit;
                _lastSobrietySummary = evt.TestType + ": " + evt.Value.ToString("0.00", CultureInfo.InvariantCulture) + " " + _lastSobrietyUnit +
                    (evt.Passed ? " (negativo)" : " (POSITIVO)");
            }
        }

        private void OnCalloutStarted(CalloutStartedEvent evt)
        {
            if (evt == null) return;
            lock (_sync)
            {
                _activeCalloutTitle = string.IsNullOrWhiteSpace(evt.CalloutName) ? evt.CalloutType : evt.CalloutName;
                _activeCalloutZone = string.IsNullOrWhiteSpace(evt.Location) ? evt.Zone : evt.Location;
            }
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            if (evt == null || _store == null) return;
            lock (_sync)
            {
                if (!string.IsNullOrWhiteSpace(_activeCaseNumber))
                {
                    AddCaseEventInternal(_activeCaseNumber, "callout_completed",
                        "Servicio finalizado (" + evt.CalloutName + "): " + evt.Result);
                }
                _activeCalloutTitle = string.Empty;
            }
        }

        private void OnCustodyBooked(StationCustodyBookedEvent evt)
        {
            if (evt == null || _store == null) return;
            lock (_sync)
            {
                string docNumber = string.Empty;
                if (!string.IsNullOrWhiteSpace(evt.CaseNumber))
                {
                    AddCaseEventInternal(evt.CaseNumber, "custody_booked", "Ingreso en calabozos de " + evt.StationId);
                    docNumber = CreateOperationalDocumentInternal("atestado", "ATD",
                        "ATESTADO DE INGRESO EN CALABOZOS (ART. 520 LECrim)",
                        "Lectura de derechos Art. 520 LECrim y reseña en calabozos para expediente " + evt.CaseNumber,
                        evt.StationId, evt.CaseNumber, string.Empty,
                        new[] { new KeyValuePair<string, string>("Expediente", evt.CaseNumber), new KeyValuePair<string, string>("Dependencia", evt.StationId) });
                }
                if (!string.IsNullOrWhiteSpace(docNumber) && _core.Log != null)
                    _core.Log.Info("Atestado generado automáticamente: " + docNumber);
            }
        }

        private void OnEvidenceCollected(EvidenceCollectedEvent evt)
        {
            if (evt == null || _store == null || string.IsNullOrWhiteSpace(evt.CaseNumber)) return;
            lock (_sync)
            {
                AddCaseEventInternal(evt.CaseNumber, "evidence_collected",
                    "Evidencia #" + evt.EvidenceId + " (" + evt.EvidenceType + ") recogida en " + evt.Location);
            }
        }

        private void OnStationWork(StationWorkEvent evt)
        {
            if (evt == null || _store == null) return;
            string action = (evt.Action ?? string.Empty).ToLowerInvariant();
            if (action == "act_citizen")
            {
                CreateOperationalDocument("acta", "ACT", "ACTA DE ATENCIÓN CIUDADANA Y DENUNCIA",
                    evt.Summary, evt.StationId, "Compareciente en recepción", string.Empty,
                    new[] { new KeyValuePair<string, string>("Dependencia", evt.StationId), new KeyValuePair<string, string>("Unidad", "Oficina de Denuncias (ODAC)") });
            }
            else if (action == "lab_report")
            {
                CreateOperationalDocument("acta", "ACT", "INFORME PERICIAL DE LABORATORIO Y CUSTODIA",
                    evt.Summary, evt.StationId, "Policía Científica / Custodia", string.Empty,
                    new[] { new KeyValuePair<string, string>("Dependencia", evt.StationId), new KeyValuePair<string, string>("Área", "Policía Científica") });
            }
            else if (action == "shift_trn")
            {
                CreateOperationalDocument("relevo", "TRN", "ACTA DE RELEVO Y PARTE DIARIO DE SERVICIO",
                    evt.Summary, evt.StationId, evt.OfficerBadge, string.Empty,
                    new[] { new KeyValuePair<string, string>("Dependencia", evt.StationId), new KeyValuePair<string, string>("Sala", "Briefing / Coordinación") });
            }
        }

        // ---------------------------------------------------------------- Public / Core API
        public string IssueCitation(string offenderName, string offenderDni, double amount, string reason, string locationStreet, string caseNumber, int pointsDeducted = 0, bool vehicleImmobilized = false)
        {
            CitationDraft draft = new CitationDraft
            {
                OffenderName = string.IsNullOrWhiteSpace(offenderName) ? "Ciudadano" : offenderName.Trim(),
                OffenderDni = string.IsNullOrWhiteSpace(offenderDni) ? GenerateDni(offenderName ?? "Ciudadano") : offenderDni.Trim().ToUpperInvariant(),
                LocationStreet = string.IsNullOrWhiteSpace(locationStreet) ? CurrentLocationText() : locationStreet.Trim(),
                CaseNumber = caseNumber ?? string.Empty,
                ReasonSummary = string.IsNullOrWhiteSpace(reason) ? "Infracción administrativa de tráfico" : reason.Trim(),
                FactsDetail = reason ?? string.Empty,
                AmountEur = Math.Max(0d, amount),
                PointsDeducted = Math.Max(0, pointsDeducted),
                VehicleImmobilized = vehicleImmobilized,
                OffenderDataSource = "Manual / Comando"
            };
            return IssueCitation(draft);
        }

        public string IssueCitation(CitationDraft draft)
        {
            if (_core == null || _store == null || draft == null) return string.Empty;
            lock (_sync)
            {
                if (string.IsNullOrWhiteSpace(draft.OffenderDni))
                    draft.OffenderDni = GenerateDni(draft.OffenderName);
                else
                    draft.OffenderDni = draft.OffenderDni.Trim().ToUpperInvariant();

                if (string.IsNullOrWhiteSpace(draft.LocationStreet))
                    draft.LocationStreet = CurrentLocationText();

                _store.HydrateDraftFromRms(draft);

                OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
                string number = _store.NextNumber("BD");
                string csv = Guid.NewGuid().ToString("N").Substring(0, 10).ToUpperInvariant();
                DateTimeOffset now = DateTimeOffset.UtcNow;

                int ptsBefore, ptsAfter;
                _store.ApplyDgtPointDeduction(draft.OffenderDni, draft.OffenderName, draft.PointsDeducted, now, out ptsBefore, out ptsAfter);
                if (draft.PointsDeducted != 0 || ptsAfter <= 0)
                    _store.RecordDgtPointsHistory(draft.OffenderDni, draft.OffenderName, number, ptsBefore, ptsAfter, draft.PointsDeducted, draft.ReasonSummary, officer.Badge, now);

                double promptPay = Math.Round(draft.AmountEur * 0.5d, 2);
                string docPath = Path.Combine(DocumentsRoot(), "boletines", number + ".html");
                EnsureParentDir(docPath);
                string html = CitationDocumentBuilder.BuildCitationHtml(draft, officer, number, csv, promptPay, ptsBefore, ptsAfter, now);
                File.WriteAllText(docPath, html, new UTF8Encoding(false));

                _store.InsertCitation(draft, officer, number, csv, promptPay, ptsBefore, ptsAfter, docPath, now);
                if (!string.IsNullOrWhiteSpace(draft.CaseNumber))
                {
                    AddCaseEventInternal(draft.CaseNumber, "citation_issued",
                        "Boletín " + number + " (" + draft.LegalCode + "): " + draft.AmountEur.ToString("0.00", CultureInfo.InvariantCulture) + " € / -" + draft.PointsDeducted + " pts");
                    RegenerateCaseHtmlInternal(draft.CaseNumber);
                }
                UpdateManifestInternal();

                _core.Events.Publish(new CitationIssuedEvent(
                    number, draft.OffenderName, draft.OffenderDni, draft.VehiclePlate,
                    draft.LegalCode, draft.ReasonSummary, draft.AmountEur,
                    draft.PointsDeducted, ptsAfter, draft.LocationStreet,
                    officer.Badge, officer.Name, docPath));

                if (draft.PointsDeducted != 0 || (ptsBefore > 0 && ptsAfter <= 0))
                {
                    bool revokedNow = ptsBefore > 0 && ptsAfter <= 0;
                    _core.Events.Publish(new DgtPointsChangedEvent(
                        draft.OffenderDni, draft.OffenderName, ptsBefore, ptsAfter,
                        -Math.Abs(draft.PointsDeducted), revokedNow, number));
                    if (revokedNow)
                    {
                        _core.Events.Publish(new BoloCreatedEvent(
                            "Permiso DGT Retirado",
                            draft.OffenderName + " (" + draft.OffenderDni + ")",
                            draft.VehiclePlate,
                            "Pérdida total de saldo DGT (0 puntos) tras boletín " + number,
                            officer.Corp, draft.LocationZone, "Alta"));
                    }
                }

                if (draft.VehicleImmobilized && !string.IsNullOrWhiteSpace(draft.VehiclePlate))
                {
                    _core.Events.Publish(new VehicleImpoundRequestedEvent(
                        draft.VehiclePlate, draft.VehicleModel, draft.ReasonSummary,
                        number, draft.Position, officer.Corp));
                }

                if (_core.Log != null)
                    _core.Log.Info("Boletín oficial " + number + " emitido contra " + draft.OffenderName + " (" + draft.OffenderDni + "): " +
                        draft.AmountEur.ToString("0.00", CultureInfo.InvariantCulture) + " €, -" + draft.PointsDeducted + " pts (saldo DGT " + ptsAfter + ")");
                return number;
            }
        }

        public string IssueFromCatalog(ViolationEntry entry, EcoLiveSubjectSnapshot live)
        {
            if (entry == null) return string.Empty;
            CitationDraft draft = BuildDraftFromLive(live);
            draft.Category = entry.Category;
            draft.LegalCode = entry.Code;
            draft.ReasonSummary = entry.Title;
            draft.FactsDetail = entry.Description;
            draft.AmountEur = entry.AmountEur;
            draft.PointsDeducted = entry.Points;
            draft.VehicleImmobilized = entry.Immobilize;
            draft.CriminalOffense = entry.CriminalOffense;
            lock (_sync)
            {
                if (!string.IsNullOrWhiteSpace(_activeCaseNumber)) draft.CaseNumber = _activeCaseNumber;
                if (entry.Category == "velocidad" && _lastRadarSpeed > 0 &&
                    (string.IsNullOrWhiteSpace(_lastRadarPlate) || string.Equals(_lastRadarPlate, draft.VehiclePlate, StringComparison.OrdinalIgnoreCase)))
                {
                    draft.MeasuredValue = _lastRadarSpeed.ToString("0", CultureInfo.InvariantCulture) + " " + _lastRadarUnit;
                    draft.LegalLimit = _lastRadarLimit.ToString("0", CultureInfo.InvariantCulture) + " " + _lastRadarUnit;
                }
                else if (entry.Category == "alcohol_drogas" && _lastSobrietyValue > 0)
                {
                    draft.MeasuredValue = _lastSobrietyValue.ToString("0.00", CultureInfo.InvariantCulture) + " " + _lastSobrietyUnit;
                    draft.LegalLimit = "0,25 mg/l aire espirado";
                }
            }
            return IssueCitation(draft);
        }

        public string CreateCase(string contractType, string title, string locationStreet, string originSource, string officerBadge, string officerName)
        {
            if (_core == null || _store == null) return string.Empty;
            lock (_sync)
            {
                OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
                string badge = string.IsNullOrWhiteSpace(officerBadge) ? officer.Badge : officerBadge.Trim();
                string name = string.IsNullOrWhiteSpace(officerName) ? officer.Name : officerName.Trim();
                string street = string.IsNullOrWhiteSpace(locationStreet) ? CurrentLocationText() : locationStreet.Trim();
                string number = _store.NextNumber("EXP");
                string csv = Guid.NewGuid().ToString("N").Substring(0, 10).ToUpperInvariant();
                DateTimeOffset now = DateTimeOffset.UtcNow;

                _core.Database.Execute(@"INSERT INTO police_cases
                    (case_number, contract_type, title, status, priority, station_id, officer_badge, officer_name, location_street, location_zone, origin_source, summary, opened_at_utc, updated_at_utc)
                    VALUES (@n,@ct,@t,'abierto','media',@st,@badge,@name,@street,@zone,@origin,@sum,@now,@now)",
                    EcoParams.From(new { n = number, ct = contractType, t = title, st = officer.StationId, badge = badge, name = name, street = street, zone = LspdfrBridge.GetCurrentZoneName(), origin = originSource, sum = title, now = now }));
                AddCaseEventInternal(number, "opened", "Expediente abierto (" + contractType + "): " + title);

                string docPath = WriteCaseHtmlInternal(number, csv);
                _store.RecordDocumentRow("case", number, csv, docPath, contractType + ": " + title, badge, now);
                UpdateManifestInternal();
                _activeCaseNumber = number;
                _core.Events.Publish(new PoliceCaseUpdatedEvent(number, contractType, "abierto", title, badge));
                return number;
            }
        }

        public void AddCasePerson(string caseNumber, string dni, string name, string role, string source)
        {
            if (_core == null || string.IsNullOrWhiteSpace(caseNumber)) return;
            lock (_sync)
            {
                _core.Database.Execute(@"INSERT INTO case_persons (case_id, citizen_dni, person_name, role, data_source, notes)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @dni, @name, @role, @src, '')",
                    EcoParams.From(new { n = caseNumber, dni = dni ?? string.Empty, name = name ?? string.Empty, role = role ?? "implicado", src = source ?? "manual" }));
                TouchCaseAndRegenerateHtml(caseNumber);
            }
        }

        public void AddCaseVehicle(string caseNumber, string plate, string model, string color, string role, string source)
        {
            if (_core == null || string.IsNullOrWhiteSpace(caseNumber)) return;
            lock (_sync)
            {
                _core.Database.Execute(@"INSERT INTO case_vehicles (case_id, plate, model, color, role, data_source, notes)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @plate, @model, @color, @role, @src, '')",
                    EcoParams.From(new { n = caseNumber, plate = plate ?? string.Empty, model = model ?? string.Empty, color = color ?? string.Empty, role = role ?? "implicado", src = source ?? "manual" }));
                TouchCaseAndRegenerateHtml(caseNumber);
            }
        }

        public void AddCaseStatement(string caseNumber, string personName, string dni, string role, string text, bool simulated)
        {
            if (_core == null || string.IsNullOrWhiteSpace(caseNumber)) return;
            lock (_sync)
            {
                _core.Database.Execute(@"INSERT INTO case_statements (case_id, person_name, citizen_dni, role, statement_text, is_simulated, recorded_at_utc)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @name, @dni, @role, @text, @sim, @now)",
                    EcoParams.From(new { n = caseNumber, name = personName ?? string.Empty, dni = dni ?? string.Empty, role = role ?? "testigo", text = text ?? string.Empty, sim = simulated ? 1 : 0, now = DateTimeOffset.UtcNow }));
                TouchCaseAndRegenerateHtml(caseNumber);
            }
        }

        public void UpdateCaseStatus(string caseNumber, string newStatus, string notes = "")
        {
            if (_core == null || _store == null || string.IsNullOrWhiteSpace(caseNumber)) return;
            lock (_sync)
            {
                PoliceCaseSummary c = _store.GetCase(caseNumber);
                if (c == null) return;
                DateTimeOffset now = DateTimeOffset.UtcNow;
                bool closed = string.Equals(newStatus, "resuelto", StringComparison.OrdinalIgnoreCase) || string.Equals(newStatus, "archivado", StringComparison.OrdinalIgnoreCase);
                _core.Database.Execute("UPDATE police_cases SET status=@st, final_report=COALESCE(NULLIF(@notes,''), final_report), closed_at_utc=CASE WHEN @closed=1 THEN @now ELSE closed_at_utc END, updated_at_utc=@now WHERE case_number=@n",
                    EcoParams.From(new { st = newStatus, notes = notes ?? string.Empty, closed = closed ? 1 : 0, now = now, n = caseNumber }));
                AddCaseEventInternal(caseNumber, "status_" + newStatus, string.IsNullOrWhiteSpace(notes) ? "Estado actualizado a " + newStatus : notes);
                RegenerateCaseHtmlInternal(caseNumber);
                UpdateManifestInternal();
                OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
                _core.Events.Publish(new PoliceCaseUpdatedEvent(caseNumber, c.ContractType, newStatus, notes ?? c.Title, officer.Badge));
            }
        }

        public void CloseCase(string caseNumber, string finalReport)
        {
            UpdateCaseStatus(caseNumber, "resuelto", finalReport);
        }

        public string CreateOperationalDocument(string entityType, string prefix, string title, string summaryBody, string locationStreet, string subjectName, string subjectDni, IReadOnlyList<KeyValuePair<string, string>> fields = null)
        {
            if (_core == null || _store == null) return string.Empty;
            lock (_sync)
            {
                return CreateOperationalDocumentInternal(entityType, prefix, title, summaryBody, locationStreet, subjectName, subjectDni, fields);
            }
        }

        private string CreateOperationalDocumentInternal(string entityType, string prefix, string title, string summaryBody, string locationStreet, string subjectName, string subjectDni, IReadOnlyList<KeyValuePair<string, string>> fields)
        {
            OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
            string number = _store.NextNumber(prefix);
            string csv = Guid.NewGuid().ToString("N").Substring(0, 10).ToUpperInvariant();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string folder = prefix == "ATD" ? "atestados" : (prefix == "EXP" ? "expedientes" : (prefix == "BD" ? "boletines" : "actas"));
            string docPath = Path.Combine(DocumentsRoot(), folder, number + ".html");
            EnsureParentDir(docPath);
            string html = CitationDocumentBuilder.BuildOperationalDocumentHtml(title, number, csv, officer, locationStreet, subjectName, subjectDni, summaryBody, fields, now);
            File.WriteAllText(docPath, html, new UTF8Encoding(false));
            _store.RecordDocumentRow(entityType, number, csv, docPath, summaryBody, officer.Badge, now);
            UpdateManifestInternal();
            return number;
        }

        // ---------------------------------------------------------------- Commands
        private void OnCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null || _core == null) return;
            string cmd = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (cmd == "multa" || cmd == "citation" || cmd == "citations")
                HandleCitationCommand(evt.Argument);
            else if (cmd == "case" || cmd == "expediente" || cmd == "contrato")
                HandleCaseCommand(evt.Argument);
            else if (cmd == "agente" || cmd == "officer")
                HandleOfficerCommand(evt.Argument);
            else if (cmd == "documentos" || cmd == "docs")
                EcoOutput.Print("[EcoCitations] Índice A4 sin servidor: " + Path.Combine(DocumentsRoot(), "index.html"));
        }

        private void HandleCitationCommand(string arg)
        {
            string trimmed = (arg ?? string.Empty).Trim();
            if (string.Equals(trimmed, "menu", StringComparison.OrdinalIgnoreCase))
            {
                IEcoStationMenu menu = LspdfrBridge.Current as IEcoStationMenu;
                if (menu != null) OpenMainMenu(menu);
                return;
            }
            string[] a = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            ViolationEntry catalogHit = a.Length > 0 ? _catalog.Find(a[0]) : null;
            if (catalogHit != null)
            {
                EcoLiveSubjectSnapshot live = CaptureCurrentLiveSnapshot(12.0);
                string num = IssueFromCatalog(catalogHit, live);
                EcoOutput.Print("[EcoCitations] Boletín " + num + " (" + catalogHit.Id + "): " + catalogHit.Title);
                return;
            }
            string offender = a.Length > 0 ? a[0] : "Ciudadano";
            string dni = a.Length > 1 ? a[1] : GenerateDni(offender);
            double amount = 200d;
            if (a.Length > 2) double.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out amount);
            string reason = a.Length > 3 ? string.Join(" ", a, 3, a.Length - 3) : "Infracción administrativa LSV";
            string docNum = IssueCitation(offender, dni, amount, reason, CurrentLocationText(), string.Empty);
            EcoOutput.Print("[EcoCitations] Boletín emitido: " + docNum);
        }

        private void HandleCaseCommand(string arg)
        {
            string[] a = (arg ?? string.Empty).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length >= 3 && string.Equals(a[0], "cerrar", StringComparison.OrdinalIgnoreCase))
            {
                CloseCase(a[1], string.Join(" ", a, 2, a.Length - 2));
                EcoOutput.Print("[EcoCitations] Expediente cerrado: " + a[1]);
                return;
            }
            string type = a.Length > 0 ? a[0] : "denuncia ciudadana";
            string title = a.Length > 1 ? string.Join(" ", a, 1, a.Length - 1) : "Diligencias de patrulla";
            string number = CreateCase(type, title, CurrentLocationText(), "consola", null, null);
            EcoOutput.Print("[EcoCitations] Expediente abierto: " + number);
        }

        private void HandleOfficerCommand(string arg)
        {
            string[] a = (arg ?? string.Empty).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            OfficerProfile p = _store.GetOfficerProfile(_corp, _stationId);
            if (a.Length >= 2)
            {
                p.Corp = a[0].ToUpperInvariant();
                p.Badge = a[1].ToUpperInvariant();
                if (a.Length >= 3) p.Callsign = a[2].ToUpperInvariant();
                if (a.Length >= 4) p.Name = string.Join(" ", a, 3, a.Length - 3);
                _store.SaveOfficerProfile(p);
            }
            EcoOutput.Print("[EcoCitations] Agente activo: " + p.Name + " | " + p.Corp + " | TIP " + p.Badge + " | Indicativo " + p.Callsign);
        }

        // ---------------------------------------------------------------- F8 RAGENativeUI Menu
        private void OpenMainMenu(IEcoStationMenu menu)
        {
            EcoLiveSubjectSnapshot live = CaptureCurrentLiveSnapshot(12.0);
            OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
            List<PoliceCaseSummary> cases = _store.ListCases(8);

            List<StationMenuItem> items = new List<StationMenuItem>();
            string subjSummary = live != null && live.FromLiveGame
                ? live.FullName + (string.IsNullOrWhiteSpace(live.VehiclePlate) ? "" : " [" + live.VehiclePlate + "]")
                : "Modo manual / sin detenido o parada cercana";
            items.Add(new StationMenuItem("capture", "Capturar sujeto / vehículo cercano",
                "Escanea LSPDFR, StopThePed y radar en un radio de 12 m.", subjSummary));
            items.Add(new StationMenuItem("cite", "Imponer denuncia / Boletín oficial (DGT / LO 4/2015)",
                "Selecciona precepto real, descuenta puntos DGT y guarda boletín A4.", _catalog.Entries.Count + " preceptos"));
            items.Add(new StationMenuItem("lookup", "Consulta rápida DNI / Matrícula / ITV / SOA",
                "Consulta en tiempo real EcoRecords sobre el vehículo o ciudadano actual.", live != null ? live.VehiclePlate : ""));
            items.Add(new StationMenuItem("cases", "Expedientes y Contratos Policiales",
                "Gestiona investigaciones multisesión, declaraciones y atestados.", cases.Count + " recientes"));
            items.Add(new StationMenuItem("radio_talk", "Comunicar por radio con Sala 091 / COS (En directo)",
                "Inicia diálogo policial bidireccional por voz sobre el vehículo/escena actual (≤ 3 min).", "RADIO"));
            items.Add(new StationMenuItem("docs", "Últimos documentos oficiales A4",
                "Resumen de boletines, expedientes y actas persistidas en BD/HTML.", "documents/index.html"));
            items.Add(new StationMenuItem("officer", "Perfil del Agente (" + officer.Corp + " · " + officer.Badge + ")",
                "Cambia cuerpo, indicativo o rango guardado en SQLite.", officer.Callsign));

            menu.OpenStationMenu("EcoCitations · " + officer.Corp, "Boletines Oficiales y Expedientes (" + officer.Callsign + ")", items, id =>
            {
                if (id == "capture")
                {
                    EcoLiveSubjectSnapshot refreshed = CaptureCurrentLiveSnapshot(15.0);
                    Notify("Capturado (" + refreshed.SourcePlugin + "): " + refreshed.FullName +
                        (string.IsNullOrWhiteSpace(refreshed.VehiclePlate) ? "" : " · Matrícula " + refreshed.VehiclePlate));
                    OpenMainMenu(menu);
                }
                else if (id == "cite") OpenCategoriesMenu(menu, live);
                else if (id == "lookup")
                {
                    RunQuickLookup(live);
                    OpenMainMenu(menu);
                }
                else if (id == "cases") OpenCasesMenu(menu, live);
                else if (id == "radio_talk")
                {
                    menu.CloseStationMenu();
                    string topic = live != null && !string.IsNullOrWhiteSpace(live.VehiclePlate) ? "control" : "patrulla";
                    _core.Events.Publish(new ConsoleCommandEvent("radio", "dialogo " + topic));
                    Notify("Transmisión en directo iniciada con Sala y patrulla de apoyo.");
                }
                else if (id == "docs") OpenDocsMenu(menu);
                else if (id == "officer") OpenOfficerMenu(menu);
            });
        }

        private void OpenCategoriesMenu(IEcoStationMenu menu, EcoLiveSubjectSnapshot live)
        {
            List<StationMenuItem> items = new List<StationMenuItem>();
            foreach (ViolationCategory cat in _catalog.Categories)
            {
                int count = _catalog.GetByCategory(cat.Id).Count;
                items.Add(new StationMenuItem("cat:" + cat.Id, cat.Label, "Selecciona la infracción concreta de esta categoría.", count + " arts."));
            }
            items.Add(new StationMenuItem("back", "← Volver al menú principal", "Regresa al menú principal de EcoCitations.", string.Empty));
            menu.OpenStationMenu("EcoCitations · Catálogo ES", "Sujeto: " + (live != null ? live.FullName : "Manual"), items, id =>
            {
                if (id == "back") { OpenMainMenu(menu); return; }
                if (id.StartsWith("cat:", StringComparison.Ordinal))
                    OpenCategoryViolationsMenu(menu, id.Substring(4), live);
            });
        }

        private void OpenCategoryViolationsMenu(IEcoStationMenu menu, string categoryId, EcoLiveSubjectSnapshot live)
        {
            List<ViolationEntry> entries = _catalog.GetByCategory(categoryId);
            List<StationMenuItem> items = new List<StationMenuItem>();
            foreach (ViolationEntry e in entries)
            {
                string right = e.AmountEur.ToString("0", CultureInfo.InvariantCulture) + " €" + (e.Points > 0 ? " / -" + e.Points + " pts" : "");
                items.Add(new StationMenuItem("v:" + e.Id, e.Title, e.Code + " — " + e.Description, right, true));
            }
            items.Add(new StationMenuItem("back", "← Volver a categorías", "Regresa al selector de categorías.", string.Empty));
            menu.OpenStationMenu("EcoCitations · Preceptos", "Confirmar para emitir boletín A4", items, id =>
            {
                if (id == "back") { OpenCategoriesMenu(menu, live); return; }
                if (id.StartsWith("v:", StringComparison.Ordinal))
                {
                    ViolationEntry entry = _catalog.Find(id.Substring(2));
                    if (entry == null) return;
                    string num = IssueFromCatalog(entry, live);
                    Notify("Boletín " + num + " emitido (" + entry.AmountEur.ToString("0", CultureInfo.InvariantCulture) + " €, -" + entry.Points + " pts).");
                }
            });
        }

        private void OpenCasesMenu(IEcoStationMenu menu, EcoLiveSubjectSnapshot live)
        {
            List<PoliceCaseSummary> cases = _store.ListCases(12);
            List<StationMenuItem> items = new List<StationMenuItem>();
            items.Add(new StationMenuItem("new:Denuncia ciudadana", "[+] Nuevo contrato: Denuncia Ciudadana", "Abre diligencias persistentes vinculando lugar y sujeto actual.", "EXP-"));
            items.Add(new StationMenuItem("new:Seguridad vial / Alcoholemia", "[+] Nuevo contrato: Atestado Vial / Alcoholemia", "Abre expediente de tráfico o alcoholemia con captura actual.", "ATD/EXP"));
            if (!string.IsNullOrWhiteSpace(_activeCalloutTitle))
                items.Add(new StationMenuItem("new:Callout: " + _activeCalloutTitle, "[+] Convertir aviso activo en expediente", _activeCalloutTitle + " en " + _activeCalloutZone, "ACTIVO"));
            foreach (PoliceCaseSummary c in cases)
            {
                items.Add(new StationMenuItem("case:" + c.CaseNumber, c.CaseNumber + " · " + c.Title,
                    c.ContractType + " | Implicados: " + c.PersonCount + " · Vehículos: " + c.VehicleCount + " · Declaraciones: " + c.StatementCount + " · Multas: " + c.CitationCount,
                    c.Status.ToUpperInvariant()));
            }
            items.Add(new StationMenuItem("back", "← Volver", "Regresa al menú principal.", string.Empty));

            menu.OpenStationMenu("EcoCitations · Expedientes", "Contratos e investigaciones multisesión", items, id =>
            {
                if (id == "back") { OpenMainMenu(menu); return; }
                if (id.StartsWith("new:", StringComparison.Ordinal))
                {
                    string ct = id.Substring(4);
                    string title = live != null && !string.IsNullOrWhiteSpace(live.FullName)
                        ? ct + " · " + live.FullName
                        : ct + " en " + CurrentLocationText();
                    string cn = CreateCase(ct, title, live != null && !string.IsNullOrWhiteSpace(live.StreetName) ? live.StreetName : CurrentLocationText(),
                        live != null && live.FromLiveGame ? live.SourcePlugin : "F8 Menu", null, null);
                    if (live != null)
                    {
                        string dni = GenerateDni(live.FullName);
                        AddCasePerson(cn, dni, live.FullName, "identificado", live.SourcePlugin);
                        if (!string.IsNullOrWhiteSpace(live.VehiclePlate))
                            AddCaseVehicle(cn, live.VehiclePlate, live.VehicleModel, live.VehicleColor, "vehículo implicado", live.SourcePlugin);
                    }
                    Notify("Expediente abierto: " + cn);
                    OpenCaseDetailMenu(menu, cn, live);
                }
                else if (id.StartsWith("case:", StringComparison.Ordinal))
                {
                    OpenCaseDetailMenu(menu, id.Substring(5), live);
                }
            });
        }

        private void OpenCaseDetailMenu(IEcoStationMenu menu, string caseNumber, EcoLiveSubjectSnapshot live)
        {
            PoliceCaseSummary c = _store.GetCase(caseNumber);
            if (c == null) { OpenCasesMenu(menu, live); return; }
            _activeCaseNumber = c.CaseNumber;

            List<StationMenuItem> items = new List<StationMenuItem>();
            items.Add(new StationMenuItem("attach", "Vincular sujeto y vehículo actual al expediente", "Añade al ciudadano/vehículo capturado en escena.", live != null ? live.FullName : ""));
            items.Add(new StationMenuItem("stmt", "Registrar manifestación en diligencias", "Añade declaración oficial del compareciente y actualiza HTML A4.", c.StatementCount + " decl."));
            items.Add(new StationMenuItem("st:en_curso", "Marcar EN CURSO (Investigación abierta)", "Mantiene el caso activo entre sesiones.", c.Status));
            items.Add(new StationMenuItem("st:en_calabozo", "Marcar EN CALABOZO / DETENIDO", "Vincula situación de custodia.", string.Empty));
            items.Add(new StationMenuItem("st:enviado_juzgado", "Remitir al JUZGADO / FISCALÍA", "Prepara el expediente completo para autoridad judicial.", string.Empty));
            items.Add(new StationMenuItem("st:resuelto", "Cerrar y Archivar como RESUELTO", "Emite cierre definitivo y consolida expediente A4.", "FINAL", true));
            items.Add(new StationMenuItem("back", "← Volver a expedientes", "Regresa al listado de expedientes.", string.Empty));

            menu.OpenStationMenu(c.CaseNumber, c.Title + " [" + c.Status + "]", items, id =>
            {
                if (id == "back") { OpenCasesMenu(menu, live); return; }
                if (id == "attach" && live != null)
                {
                    AddCasePerson(c.CaseNumber, GenerateDni(live.FullName), live.FullName, "vinculado", live.SourcePlugin);
                    if (!string.IsNullOrWhiteSpace(live.VehiclePlate))
                        AddCaseVehicle(c.CaseNumber, live.VehiclePlate, live.VehicleModel, live.VehicleColor, "implicado", live.SourcePlugin);
                    Notify("Sujeto/vehículo vinculado a " + c.CaseNumber);
                    OpenCaseDetailMenu(menu, c.CaseNumber, live);
                }
                else if (id == "stmt")
                {
                    string who = live != null ? live.FullName : "Compareciente";
                    AddCaseStatement(c.CaseNumber, who, GenerateDni(who), "declarante",
                        "Comparece voluntariamente manifestando los hechos acaecidos en " + CurrentLocationText() + ".", live == null || !live.FromLiveGame);
                    Notify("Declaración añadida a " + c.CaseNumber);
                    OpenCaseDetailMenu(menu, c.CaseNumber, live);
                }
                else if (id.StartsWith("st:", StringComparison.Ordinal))
                {
                    string st = id.Substring(3);
                    UpdateCaseStatus(c.CaseNumber, st, "Actualización desde menú policial F8: " + st);
                    Notify("Expediente " + c.CaseNumber + " actualizado a " + st);
                    if (st != "resuelto") OpenCaseDetailMenu(menu, c.CaseNumber, live);
                }
            });
        }

        private void OpenDocsMenu(IEcoStationMenu menu)
        {
            List<EcoRow> rows = _store.ListRecentDocuments(10);
            List<StationMenuItem> items = new List<StationMenuItem>();
            foreach (EcoRow r in rows)
            {
                items.Add(new StationMenuItem("doc:" + r.GetString("entity_number"),
                    r.GetString("entity_number") + " (" + r.GetString("entity_type") + ")",
                    r.GetString("summary_text") + " · CSV " + r.GetString("csv_code"),
                    r.GetString("csv_code")));
            }
            if (items.Count == 0) items.Add(new StationMenuItem("none", "Aún no hay documentos generados", "Emite una denuncia o abre un expediente para generar el A4.", string.Empty));
            items.Add(new StationMenuItem("back", "← Volver", "Regresa al menú principal.", string.Empty));
            menu.OpenStationMenu("Documentos A4", "Archivo offline: EcoSystem/documents/index.html", items, id =>
            {
                if (id == "back") { OpenMainMenu(menu); return; }
                Notify("Abre EcoSystem\\documents\\index.html en tu navegador para ver e imprimir el A4.");
            });
        }

        private void OpenOfficerMenu(IEcoStationMenu menu)
        {
            OfficerProfile p = _store.GetOfficerProfile(_corp, _stationId);
            List<StationMenuItem> items = new List<StationMenuItem>();
            items.Add(new StationMenuItem("corp:CNP:Policía:Z-104:CNP-04281", "Cuerpo Nacional de Policía (CNP · Z-104)", "TIP CNP-04281 · Seguridad Ciudadana", p.Corp == "CNP" ? "ACTIVO" : ""));
            items.Add(new StationMenuItem("corp:GC:Guardia Civil:GCT-09:GC-08412", "Guardia Civil / Agrupación Tráfico (GCT-09)", "TIP GC-08412 · Zonas rurales y vías", p.Corp == "GC" ? "ACTIVO" : ""));
            items.Add(new StationMenuItem("corp:PL:Agente:PM-204:PL-01924", "Policía Local / Municipal (PM-204)", "TIP PL-01924 · Tráfico urbano", p.Corp == "PL" ? "ACTIVO" : ""));
            items.Add(new StationMenuItem("corp:UIP:Subinspector:PUMA-12:CNP-11904", "UIP Antidisturbios (PUMA-12)", "TIP CNP-11904 · Orden Público", p.Corp == "UIP" ? "ACTIVO" : ""));
            items.Add(new StationMenuItem("back", "← Volver", "Regresa al menú principal.", string.Empty));
            menu.OpenStationMenu("Perfil del Agente", p.Name + " · " + p.Corp + " · TIP " + p.Badge, items, id =>
            {
                if (id == "back") { OpenMainMenu(menu); return; }
                string[] parts = id.Split(':');
                if (parts.Length >= 5 && parts[0] == "corp")
                {
                    p.Corp = parts[1];
                    p.Rank = parts[2];
                    p.Callsign = parts[3];
                    p.Badge = parts[4];
                    p.Name = parts[2] + " " + parts[4];
                    p.UnitNumber = parts[3];
                    _store.SaveOfficerProfile(p);
                    Notify("Perfil actualizado: " + p.Corp + " · " + p.Rank + " · " + p.Callsign);
                    OpenOfficerMenu(menu);
                }
            });
        }

        // ---------------------------------------------------------------- Helpers
        private EcoLiveSubjectSnapshot CaptureCurrentLiveSnapshot(double maxRadius)
        {
            IEcoLiveContextProvider liveProvider = LspdfrBridge.Current as IEcoLiveContextProvider;
            EcoLiveSubjectSnapshot found;
            if (liveProvider != null)
            {
                if (liveProvider.TryScanClosestStoppedSubject(maxRadius, out found) && found != null)
                {
                    lock (_sync) { _latestLive = found; }
                    return found;
                }
                if (liveProvider.TryGetLatestContext(out found) && found != null)
                {
                    lock (_sync) { _latestLive = found; }
                    return found;
                }
            }
            lock (_sync)
            {
                if (_latestLive != null && (DateTime.UtcNow - _latestLive.CapturedUtc).TotalMinutes < 10)
                    return _latestLive;
            }
            return new EcoLiveSubjectSnapshot
            {
                FullName = "Ciudadano Identificado",
                StreetName = CurrentLocationText(),
                ZoneName = LspdfrBridge.GetCurrentZoneName(),
                Position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3(),
                SourcePlugin = "Manual",
                FromLiveGame = false
            };
        }

        private CitationDraft BuildDraftFromLive(EcoLiveSubjectSnapshot live)
        {
            EcoLiveSubjectSnapshot snap = live ?? CaptureCurrentLiveSnapshot(12.0);
            string fullName = string.IsNullOrWhiteSpace(snap.FullName) ? "Ciudadano Identificado" : snap.FullName.Trim();
            string dni = GenerateDni(fullName + "|" + snap.BirthDate);
            return new CitationDraft
            {
                OffenderName = fullName,
                OffenderDni = dni,
                OffenderDob = snap.BirthDate ?? string.Empty,
                OffenderLicenseStatus = string.IsNullOrWhiteSpace(snap.LicenseState) ? "valid" : snap.LicenseState,
                OffenderDataSource = string.IsNullOrWhiteSpace(snap.SourcePlugin) ? "Manual" : snap.SourcePlugin,
                VehiclePlate = snap.VehiclePlate ?? string.Empty,
                VehicleModel = snap.VehicleModel ?? string.Empty,
                VehicleColor = snap.VehicleColor ?? string.Empty,
                LocationStreet = string.IsNullOrWhiteSpace(snap.StreetName) ? CurrentLocationText() : snap.StreetName,
                LocationZone = string.IsNullOrWhiteSpace(snap.ZoneName) ? LspdfrBridge.GetCurrentZoneName() : snap.ZoneName,
                Position = snap.Position
            };
        }

        private void RunQuickLookup(EcoLiveSubjectSnapshot live)
        {
            if (live != null && !string.IsNullOrWhiteSpace(live.VehiclePlate))
            {
                _core.Events.Publish(new ConsoleCommandEvent("plate", live.VehiclePlate));
                Notify("Consulta enviada al RMS: matrícula " + live.VehiclePlate);
            }
            else
            {
                string dni = GenerateDni(live != null ? live.FullName : "Ciudadano");
                _core.Events.Publish(new ConsoleCommandEvent("id", dni));
                Notify("Consulta enviada al RMS: DNI " + dni);
            }
        }

        private string CurrentLocationText()
        {
            if (LspdfrBridge.World == null) return "San Andreas";
            EcoVector3 pos = LspdfrBridge.World.GetPlayerPosition();
            string st = LspdfrBridge.World.GetStreetName(pos);
            return string.IsNullOrWhiteSpace(st) ? "San Andreas" : st;
        }

        private void AddCaseEventInternal(string caseNumber, string eventType, string description)
        {
            try
            {
                OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
                _core.Database.Execute(@"INSERT INTO case_events (case_id, event_type, description, officer_badge, occurred_at_utc)
                    VALUES ((SELECT id FROM police_cases WHERE case_number=@n), @t, @desc, @badge, @now)",
                    EcoParams.From(new { n = caseNumber, t = eventType, desc = description, badge = officer.Badge, now = DateTimeOffset.UtcNow }));
            }
            catch { }
        }

        private void TouchCaseAndRegenerateHtml(string caseNumber)
        {
            _core.Database.Execute("UPDATE police_cases SET updated_at_utc=@now WHERE case_number=@n", EcoParams.From(new { now = DateTimeOffset.UtcNow, n = caseNumber }));
            RegenerateCaseHtmlInternal(caseNumber);
            UpdateManifestInternal();
        }

        private string WriteCaseHtmlInternal(string caseNumber, string csv)
        {
            PoliceCaseSummary c = _store.GetCase(caseNumber);
            if (c == null) return string.Empty;
            OfficerProfile officer = _store.GetOfficerProfile(_corp, _stationId);
            List<EcoRow> persons = new List<EcoRow>(_core.Database.Query("SELECT citizen_dni, person_name, role, data_source FROM case_persons WHERE case_id=@id", EcoParams.From(new { id = c.Id })));
            List<EcoRow> vehicles = new List<EcoRow>(_core.Database.Query("SELECT plate, model, color, role FROM case_vehicles WHERE case_id=@id", EcoParams.From(new { id = c.Id })));
            List<EcoRow> statements = new List<EcoRow>(_core.Database.Query("SELECT person_name, citizen_dni, role, statement_text, is_simulated FROM case_statements WHERE case_id=@id", EcoParams.From(new { id = c.Id })));
            List<EcoRow> eventsList = new List<EcoRow>(_core.Database.Query("SELECT event_type, description, officer_badge, occurred_at_utc FROM case_events WHERE case_id=@id ORDER BY id DESC", EcoParams.From(new { id = c.Id })));
            List<EcoRow> citations = new List<EcoRow>(_core.Database.Query("SELECT citation_number, local_datetime_text, reason_summary, amount_eur, officer_badge FROM official_citations WHERE case_number=@cn ORDER BY id DESC", EcoParams.From(new { cn = c.CaseNumber })));

            string docPath = Path.Combine(DocumentsRoot(), "expedientes", caseNumber + ".html");
            EnsureParentDir(docPath);
            string html = CitationDocumentBuilder.BuildCaseHtml(c, officer, csv, persons, vehicles, statements, eventsList, citations);
            File.WriteAllText(docPath, html, new UTF8Encoding(false));
            return docPath;
        }

        private void RegenerateCaseHtmlInternal(string caseNumber)
        {
            try
            {
                EcoRow doc = _core.Database.QuerySingle("SELECT csv_code FROM official_documents WHERE entity_type='case' AND entity_number=@n ORDER BY id DESC LIMIT 1", EcoParams.From(new { n = caseNumber }));
                string csv = doc != null && !string.IsNullOrWhiteSpace(doc.GetString("csv_code"))
                    ? doc.GetString("csv_code")
                    : Guid.NewGuid().ToString("N").Substring(0, 10).ToUpperInvariant();
                WriteCaseHtmlInternal(caseNumber, csv);
            }
            catch { }
        }

        private string DocumentsRoot()
        {
            string dir = _core.ResourceDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
            string ecoSystem = Path.GetFullPath(Path.Combine(dir, "..", ".."));
            string docs = Path.Combine(ecoSystem, "documents");
            try { Directory.CreateDirectory(docs); } catch { }
            return docs;
        }

        private static void EnsureParentDir(string filePath)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(filePath)); } catch { }
        }

        private void EnsureArchiveFiles()
        {
            try
            {
                string root = DocumentsRoot();
                File.WriteAllText(Path.Combine(root, "index.html"), CitationDocumentBuilder.BuildArchiveIndexHtml(), new UTF8Encoding(false));
                UpdateManifestInternal();
            }
            catch { }
        }

        private void UpdateManifestInternal()
        {
            try
            {
                string root = DocumentsRoot();
                List<EcoRow> rows = _store.ListRecentDocuments(300);
                string js = CitationDocumentBuilder.BuildManifestJs(rows, root);
                File.WriteAllText(Path.Combine(root, "manifest.js"), js, new UTF8Encoding(false));
                string indexPath = Path.Combine(root, "index.html");
                if (!File.Exists(indexPath))
                    File.WriteAllText(indexPath, CitationDocumentBuilder.BuildArchiveIndexHtml(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void Notify(string message)
        {
            if (LspdfrBridge.Game != null) LspdfrBridge.Game.ShowNotification(message);
            EcoOutput.Print("[EcoCitations] " + message);
        }
    }
}
