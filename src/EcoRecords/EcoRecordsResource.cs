using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoRecords
{
    /// <summary>Persistent RMS: citizens, vehicles, criminal history, warrants and BOLOs.</summary>
    public sealed class EcoRecordsResource : IEcoResource
    {
        private readonly object _sync = new object();
        private readonly Random _random = new Random();
        private IEcoCore _core;
        private IEcoConfig _config;
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private bool _enabled = true;
        private string _seed = "EcoSystem-SA";
        private int _suspensionPoints = 12;
        private int _stolenChancePercent = 5;
        private string _defaultAgency = "LSPD";
        private string[] _firstNames = { "Carlos", "María", "Javier", "Elena", "David", "Sofía", "Pablo", "Lucía" };
        private string[] _lastNames = { "García", "Fernández", "González", "Rodríguez", "López", "Martínez", "Sánchez", "Pérez" };
        private string[] _models = { "seat_leon", "citroen_c4", "peugeot_308", "renault_megane", "volkswagen_golf", "ford_focus" };
        private string[] _colors = { "blanco", "negro", "plata", "azul", "gris", "rojo" };
        private static readonly string[] SpanishStreets =
        {
            "Calle de Alcalá, 45 · Madrid",
            "Paseo de la Castellana, 112 · Madrid",
            "Gran Vía, 28 · Madrid",
            "Calle de Velázquez, 64 · Madrid",
            "Ronda de Atocha, 19 · Madrid",
            "Avenida de América, 33 · Madrid",
            "Calle Mayor, 12 · Paleto Bay",
            "Paseo Marítimo, 9 · Vespucci",
            "Plaza del Ayuntamiento, 4 · Sandy Shores"
        };
        private static readonly string[] InsuranceCompanies =
        {
            "Mapfre", "Mutua Madrileña", "Allianz", "AXA", "Línea Directa", "Generali", "Zurich", "Pelayo"
        };

        public string ResourceName { get { return "EcoRecords"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            MigrateSchema(core.Database);
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            _subscriptions.Add(core.Events.Subscribe<BoloCreatedEvent>(OnBoloCreated));
            _subscriptions.Add(core.Events.Subscribe<BoloClearedEvent>(OnBoloCleared));
            _subscriptions.Add(core.Events.Subscribe<WarrantIssuedEvent>(OnWarrantIssued));
            _subscriptions.Add(core.Events.Subscribe<VerdictIssuedEvent>(OnVerdictIssued));
            _subscriptions.Add(core.Events.Subscribe<CitationIssuedEvent>(OnCitationIssued));
            _subscriptions.Add(core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand));
            core.Log.Info("EcoRecords ready (RMS SQLite · DGT/ITV/SOA).");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            foreach (IDisposable sub in _subscriptions) { if (sub != null) sub.Dispose(); }
            _subscriptions.Clear();
        }

        public void OnTick() { }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _seed = _config.GetString("seed", "EcoSystem-SA");
            _suspensionPoints = _config.GetInt("suspensionPoints", 12, 1, 100);
            _stolenChancePercent = _config.GetInt("stolenChancePercent", 5, 0, 100);
            _defaultAgency = _config.GetString("defaultAgency", "LSPD");
        }

        private void LoadContent()
        {
            object parsed = EcoContent.LoadJson(typeof(EcoRecordsResource).Assembly, _core.ResourceDirectory, "data/names.json", "EcoCore.Resources.EcoRecords.data.names.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            _firstNames = ReadArray(root, "firstNames", _firstNames);
            _lastNames = ReadArray(root, "lastNames", _lastNames);
            _models = ReadArray(root, "vehicleModels", _models);
            _colors = ReadArray(root, "colors", _colors);
        }

        private static string[] ReadArray(Dictionary<string, object> root, string key, string[] fallback)
        {
            object value;
            if (root == null || !root.TryGetValue(key, out value)) return fallback;
            List<string> list = new List<string>();
            foreach (object item in EcoJson.AsArray(value))
            {
                string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(text)) list.Add(text.Trim());
            }
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (command == "plate")
            {
                string plate = evt.Argument ?? string.Empty;
                if (string.IsNullOrWhiteSpace(plate)) { EcoOutput.Print("Uso: eco plate <matricula>"); return; }
                string summary = QueryPlate(plate);
                EcoOutput.Print("[EcoRecords] " + summary);
            }
            else if (command == "id")
            {
                string identifier = NormalizeIdentifier(evt.Argument);
                if (identifier.Length == 0) { EcoOutput.Print("Uso: eco id <documento>"); return; }
                string summary = QueryIdentity(identifier);
                EcoOutput.Print("[EcoRecords] " + summary);
            }
        }

        public string QueryPlate(string plate)
        {
            if (_core == null || !_enabled) return string.Empty;
            string key = NormalizePlate(plate);
            if (key.Length == 0) return string.Empty;
            lock (_sync)
            {
                EcoRow row = EnsureVehicleInternal(key, null);
                if (row == null) return "Matrícula " + key + ": sin datos.";
                bool found = _lastVehicleExisted;
                string owner = row.GetString("owner_identifier");
                string modelName = row.GetString("model");
                string brandModel = row.GetString("brand_model");
                string statusValue = row.GetString("status");
                string itv = row.GetString("itv_status");
                string itvExp = row.GetString("itv_expiry");
                string insurance = row.GetString("insurance_status");
                string insurer = row.GetString("insurance_company");
                string tax = row.GetString("tax_status");
                EcoRow ownerRow = _core.Database.QuerySingle(
                    "SELECT full_name, dni_nie, dgt_points_balance FROM rms_citizens WHERE identifier = @id",
                    EcoParams.From(new { id = owner }));
                string ownerSummary = ownerRow != null
                    ? (ownerRow.GetString("full_name") + " [" + ownerRow.GetString("dni_nie") + ", " + (!ownerRow.IsNull("dgt_points_balance") ? ownerRow.GetInt("dgt_points_balance") : 12) + " pts]")
                    : owner;
                _core.Events.Publish(new PlateQueriedEvent(key, owner, modelName, statusValue, found, brandModel, row.GetString("color")));
                int priors = CountPriors(owner);
                return "Matrícula " + key + " | " + (string.IsNullOrWhiteSpace(brandModel) ? modelName : brandModel) + " " + row.GetString("color") + " " + row.GetInt("year") +
                    " | Titular " + ownerSummary + " | Estado " + statusValue + " | ITV " + itv + " (" + itvExp + ") | SOA " + insurance +
                    (string.IsNullOrWhiteSpace(insurer) ? string.Empty : " (" + insurer + ")") + " | IVTM " + tax + " | Antecedentes " + priors +
                    (found ? " (registro existente)" : " (registro generado)");
            }
        }

        private bool _lastVehicleExisted;

        private EcoRow EnsureVehicleInternal(string plateKey, string preferredOwnerId)
        {
            const string cols = "plate, owner_identifier, model, brand_model, color, year, status, itv_status, itv_expiry, insurance_status, insurance_company, tax_status";
            EcoRow row = _core.Database.QuerySingle("SELECT " + cols + " FROM rms_vehicles WHERE plate = @plate", EcoParams.From(new { plate = plateKey }));
            _lastVehicleExisted = row != null;
            if (row != null)
            {
                if (string.IsNullOrWhiteSpace(row.GetString("itv_status")) || string.IsNullOrWhiteSpace(row.GetString("insurance_status")))
                {
                    uint h = StableHash(_seed + "|plate|" + plateKey);
                    BackfillVehicleAdminFields(plateKey, row.GetString("model"), h);
                    row = _core.Database.QuerySingle("SELECT " + cols + " FROM rms_vehicles WHERE plate = @plate", EcoParams.From(new { plate = plateKey }));
                }
                return row;
            }

            uint hash = StableHash(_seed + "|plate|" + plateKey);
            string ownerId = !string.IsNullOrWhiteSpace(preferredOwnerId)
                ? preferredOwnerId
                : "CID-" + StableHash(_seed + "|owner|" + plateKey).ToString("X8", CultureInfo.InvariantCulture);
            EnsureCitizen(ownerId, hash);
            string model = _models[(int)(hash % (uint)_models.Length)];
            string brandModel = ResolveBrandModel(model);
            string color = _colors[(int)((hash >> 4) % (uint)_colors.Length)];
            int year = 2010 + (int)((hash >> 8) % 16);
            string status = _stolenChancePercent > 0 && (hash >> 12) % 100u < (uint)_stolenChancePercent ? "stolen" : "clean";
            bool itvExpired = ((hash >> 14) % 100u) < 12u;
            string itvStatus = itvExpired ? "CADUCADA" : "VIGENTE";
            string itvExpiry = (itvExpired ? 2025 : 2027).ToString(CultureInfo.InvariantCulture) + "-" +
                (1 + (int)((hash >> 16) % 12u)).ToString("00", CultureInfo.InvariantCulture);
            bool uninsured = ((hash >> 18) % 100u) < 10u;
            string insuranceStatus = uninsured ? "SIN SEGURO" : "VIGENTE";
            string insurer = uninsured ? "Sin póliza activa" : InsuranceCompanies[(int)((hash >> 20) % (uint)InsuranceCompanies.Length)];
            string taxStatus = ((hash >> 24) % 100u) < 8u ? "IMPAGO IVTM" : "AL CORRIENTE";
            DateTimeOffset now = DateTimeOffset.UtcNow;
            _core.Database.Execute(
                "INSERT INTO rms_vehicles (plate, owner_identifier, model, brand_model, color, year, status, itv_status, itv_expiry, insurance_status, insurance_company, tax_status, created_at_utc, updated_at_utc) VALUES (@plate, @owner, @model, @brand, @color, @year, @status, @itv, @itvExp, @ins, @insComp, @tax, @now, @now)",
                EcoParams.From(new
                {
                    plate = plateKey, owner = ownerId, model = model, brand = brandModel, color = color, year = year, status = status,
                    itv = itvStatus, itvExp = itvExpiry, ins = insuranceStatus, insComp = insurer, tax = taxStatus, now = now
                }));
            return _core.Database.QuerySingle("SELECT " + cols + " FROM rms_vehicles WHERE plate = @plate", EcoParams.From(new { plate = plateKey }));
        }

        private void BackfillVehicleAdminFields(string plateKey, string model, uint hash)
        {
            bool itvExpired = ((hash >> 14) % 100u) < 12u;
            string itvStatus = itvExpired ? "CADUCADA" : "VIGENTE";
            string itvExpiry = (itvExpired ? 2025 : 2027).ToString(CultureInfo.InvariantCulture) + "-" +
                (1 + (int)((hash >> 16) % 12u)).ToString("00", CultureInfo.InvariantCulture);
            bool uninsured = ((hash >> 18) % 100u) < 10u;
            string insuranceStatus = uninsured ? "SIN SEGURO" : "VIGENTE";
            string insurer = uninsured ? "Sin póliza activa" : InsuranceCompanies[(int)((hash >> 20) % (uint)InsuranceCompanies.Length)];
            string taxStatus = ((hash >> 24) % 100u) < 8u ? "IMPAGO IVTM" : "AL CORRIENTE";
            _core.Database.Execute(
                "UPDATE rms_vehicles SET brand_model = COALESCE(NULLIF(brand_model,''), @brand), itv_status = @itv, itv_expiry = @itvExp, insurance_status = @ins, insurance_company = @insComp, tax_status = @tax, updated_at_utc = @now WHERE plate = @plate",
                EcoParams.From(new { brand = ResolveBrandModel(model), itv = itvStatus, itvExp = itvExpiry, ins = insuranceStatus, insComp = insurer, tax = taxStatus, now = DateTimeOffset.UtcNow, plate = plateKey }));
        }

        private static string ResolveBrandModel(string model)
        {
            string m = (model ?? string.Empty).Trim().ToLowerInvariant();
            if (m == "police") return "SEAT León Patrulla Z";
            if (m == "c4stella") return "Citroën C4 Picasso Z";
            if (m == "police2") return "Ford Mondeo Policía Local";
            if (m == "police3") return "Peugeot Patrulla UIP";
            if (m == "police4") return "Opel Insignia Camuflado";
            if (m == "sheriff") return "Nissan Pathfinder Guardia Civil";
            if (m == "sheriff2") return "SUV Guardia Civil";
            if (m == "gcbmw") return "BMW R1200RT Tráfico GC";
            if (m == "ambulance" || m == "sprintersamur") return "Mercedes Sprinter SAMUR";
            return string.IsNullOrWhiteSpace(m) ? "Turismo" : m;
        }

        public string QueryIdentity(string identifier)
        {
            if (_core == null || !_enabled) return string.Empty;
            string key = NormalizeIdentifier(identifier);
            if (key.Length == 0) return string.Empty;
            lock (_sync)
            {
                const string cols = "identifier, full_name, birth_date, license_status, license_points, dgt_points_balance, license_max_points, dni_nie, address_street, license_class";
                EcoRow row = _core.Database.QuerySingle("SELECT " + cols + " FROM rms_citizens WHERE identifier = @id OR dni_nie = @id", EcoParams.From(new { id = key }));
                bool found = row != null;
                if (!found)
                {
                    EnsureCitizen(key, StableHash(_seed + "|citizen|" + key));
                    row = _core.Database.QuerySingle("SELECT " + cols + " FROM rms_citizens WHERE identifier = @id OR dni_nie = @id", EcoParams.From(new { id = key }));
                }
                if (row == null) return "Documento " + key + ": sin datos.";
                string canonicalId = row.GetString("identifier");
                string name = row.GetString("full_name");
                string dni = row.GetString("dni_nie");
                int dgtBalance = !row.IsNull("dgt_points_balance") ? row.GetInt("dgt_points_balance") : 12;
                int maxPts = !row.IsNull("license_max_points") ? row.GetInt("license_max_points") : 12;
                int priors = CountPriors(canonicalId);
                _core.Events.Publish(new IdentityQueriedEvent(canonicalId, name, found, priors));
                return "Documento " + (string.IsNullOrWhiteSpace(dni) ? canonicalId : dni) + " | " + name + " | Domicilio " + row.GetString("address_street") +
                    " | Permiso " + row.GetString("license_class") + " " + row.GetString("license_status") +
                    " (Saldo DGT: " + dgtBalance + "/" + maxPts + " pts, acumulados: " + row.GetInt("license_points") + ") | Reincidencias " + priors;
            }
        }

        private void MigrateSchema(IEcoDatabase db)
        {
            try
            {
                AddColumnIfMissing(db, "rms_citizens", "dni_nie", "TEXT");
                AddColumnIfMissing(db, "rms_citizens", "address_street", "TEXT");
                AddColumnIfMissing(db, "rms_citizens", "license_class", "TEXT");
                AddColumnIfMissing(db, "rms_citizens", "dgt_points_balance", "INTEGER NOT NULL DEFAULT 12");
                AddColumnIfMissing(db, "rms_citizens", "license_max_points", "INTEGER NOT NULL DEFAULT 12");
                AddColumnIfMissing(db, "rms_citizens", "points_revoked_count", "INTEGER NOT NULL DEFAULT 0");
                AddColumnIfMissing(db, "rms_vehicles", "brand_model", "TEXT");
                AddColumnIfMissing(db, "rms_vehicles", "itv_status", "TEXT");
                AddColumnIfMissing(db, "rms_vehicles", "itv_expiry", "TEXT");
                AddColumnIfMissing(db, "rms_vehicles", "insurance_status", "TEXT");
                AddColumnIfMissing(db, "rms_vehicles", "insurance_company", "TEXT");
                AddColumnIfMissing(db, "rms_vehicles", "tax_status", "TEXT");
            }
            catch { }
        }

        private static void AddColumnIfMissing(IEcoDatabase db, string table, string column, string type)
        {
            bool exists = false;
            foreach (var row in db.Query("PRAGMA table_info(" + table + ")"))
            {
                if (string.Equals(row.GetString("name"), column, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
            }
            if (exists) return;
            db.Execute("ALTER TABLE " + table + " ADD COLUMN " + column + " " + type);
        }

        private void EnsureCitizen(string identifier, uint hash)
        {
            EcoRow existing = _core.Database.QuerySingle("SELECT identifier, dni_nie, address_street FROM rms_citizens WHERE identifier = @id OR dni_nie = @id", EcoParams.From(new { id = identifier }));
            if (existing != null)
            {
                if (string.IsNullOrWhiteSpace(existing.GetString("dni_nie")) || string.IsNullOrWhiteSpace(existing.GetString("address_street")))
                {
                    string street = SpanishStreets[(int)((hash >> 3) % (uint)SpanishStreets.Length)];
                    string backfilledDni = SpanishDniHelper.IsValidSpanishIdentifier(identifier) ? identifier : SpanishDniHelper.GenerateDni(identifier);
                    _core.Database.Execute(
                        "UPDATE rms_citizens SET dni_nie = COALESCE(NULLIF(dni_nie,''), @dni), address_street = COALESCE(NULLIF(address_street,''), @street), address = COALESCE(NULLIF(address,''), @street), license_class = COALESCE(NULLIF(license_class,''), 'B'), updated_at_utc = @now WHERE identifier = @id",
                        EcoParams.From(new { dni = backfilledDni, street = street, now = DateTimeOffset.UtcNow, id = existing.GetString("identifier") }));
                }
                return;
            }
            string first = _firstNames[(int)(hash % (uint)_firstNames.Length)];
            string last = _lastNames[(int)((hash >> 7) % (uint)_lastNames.Length)];
            string last2 = _lastNames[(int)((hash >> 13) % (uint)_lastNames.Length)];
            string fullName = first + " " + last + (string.Equals(last, last2, StringComparison.Ordinal) ? string.Empty : " " + last2);
            string birthDate = (1965 + (int)((hash >> 11) % 40)).ToString("0000", CultureInfo.InvariantCulture) + "-" +
                (1 + (int)((hash >> 16) % 12)).ToString("00", CultureInfo.InvariantCulture) + "-" +
                (1 + (int)((hash >> 20) % 28)).ToString("00", CultureInfo.InvariantCulture);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string dni = SpanishDniHelper.IsValidSpanishIdentifier(identifier) ? identifier : SpanishDniHelper.GenerateDni(identifier);
            string address = SpanishStreets[(int)((hash >> 3) % (uint)SpanishStreets.Length)];
            _core.Database.Execute("INSERT OR IGNORE INTO rms_citizens (identifier, full_name, birth_date, gender, license_status, license_points, dgt_points_balance, license_max_points, points_revoked_count, dni_nie, address_street, license_class, address, created_at_utc, updated_at_utc) VALUES (@id, @name, @birth, @gender, 'valid', 0, 12, 12, 0, @dni, @address, 'B', @address, @now, @now)",
                EcoParams.From(new { id = identifier, name = fullName, birth = birthDate, gender = (hash & 1u) == 0 ? "M" : "F", dni = dni, address = address, now = now }));
        }

        public int DeductLicensePoints(string identifier, int points)
        {
            if (_core == null || string.IsNullOrWhiteSpace(identifier)) return 12;
            string key = NormalizeIdentifier(identifier);
            lock (_sync)
            {
                EcoRow existing = _core.Database.QuerySingle(
                    "SELECT identifier, dgt_points_balance, license_points, license_status FROM rms_citizens WHERE identifier = @id OR dni_nie = @id",
                    EcoParams.From(new { id = key }));
                if (existing == null)
                {
                    EnsureCitizen(key, StableHash(_seed + "|citizen|" + key));
                    existing = _core.Database.QuerySingle(
                        "SELECT identifier, dgt_points_balance, license_points, license_status FROM rms_citizens WHERE identifier = @id OR dni_nie = @id",
                        EcoParams.From(new { id = key }));
                }
                if (existing == null) return 12;
                string canonicalId = existing.GetString("identifier");
                int balance = !existing.IsNull("dgt_points_balance") ? existing.GetInt("dgt_points_balance") : 12;
                if (points <= 0) return balance;

                int nextBalance = Math.Max(0, balance - points);
                string currentStatus = existing.GetString("license_status");
                string nextStatus = nextBalance <= 0 ? "revoked" : (string.Equals(currentStatus, "suspended", StringComparison.OrdinalIgnoreCase) ? "suspended" : "valid");
                bool revokeNow = nextBalance <= 0 && !string.Equals(currentStatus, "revoked", StringComparison.OrdinalIgnoreCase);
                DateTimeOffset now = DateTimeOffset.UtcNow;
                _core.Database.Execute(
                    "UPDATE rms_citizens SET dgt_points_balance = @bal, license_points = license_points + @pts, license_status = @status, points_revoked_count = points_revoked_count + @revInc, updated_at_utc = @now WHERE identifier = @id",
                    EcoParams.From(new { bal = nextBalance, pts = points, status = nextStatus, revInc = revokeNow ? 1 : 0, now = now, id = canonicalId }));
                return nextBalance;
            }
        }

        public int DeductPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }
        public int SubtractPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }
        public int ApplyDgtPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }
        public int DeductDgtPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }

        public int GetDgtPointsBalance(string identifier)
        {
            if (_core == null || string.IsNullOrWhiteSpace(identifier)) return 12;
            string key = NormalizeIdentifier(identifier);
            EcoRow row = _core.Database.QuerySingle("SELECT dgt_points_balance FROM rms_citizens WHERE identifier = @id OR dni_nie = @id", EcoParams.From(new { id = key }));
            return row != null && !row.IsNull("dgt_points_balance") ? row.GetInt("dgt_points_balance") : 12;
        }

        public int GetLicensePoints(string identifier)
        {
            if (_core == null || string.IsNullOrWhiteSpace(identifier)) return 0;
            string key = NormalizeIdentifier(identifier);
            EcoRow row = _core.Database.QuerySingle("SELECT license_points FROM rms_citizens WHERE identifier = @id OR dni_nie = @id", EcoParams.From(new { id = key }));
            return row != null ? row.GetInt("license_points") : 0;
        }

        private void OnCitationIssued(CitationIssuedEvent evt)
        {
            if (!_enabled || evt == null) return;
            lock (_sync)
            {
                string id = NormalizeIdentifier(!string.IsNullOrWhiteSpace(evt.OffenderDni) ? evt.OffenderDni : evt.OffenderName);
                if (id.Length > 0)
                {
                    uint hash = StableHash(_seed + "|citizen|" + id);
                    EnsureCitizen(id, hash);
                    EcoRow row = _core.Database.QuerySingle("SELECT identifier, dgt_points_balance, license_status FROM rms_citizens WHERE identifier = @id OR dni_nie = @id", EcoParams.From(new { id = id }));
                    if (row != null)
                    {
                        string canonicalId = row.GetString("identifier");
                        int curBal = !row.IsNull("dgt_points_balance") ? row.GetInt("dgt_points_balance") : 12;
                        int targetBal = Math.Max(0, Math.Min(curBal, evt.DgtPointsRemaining));
                        string curStatus = row.GetString("license_status");
                        bool revokeNow = targetBal <= 0 && !string.Equals(curStatus, "revoked", StringComparison.OrdinalIgnoreCase);
                        string nextStatus = targetBal <= 0 ? "revoked" : curStatus;
                        if (targetBal != curBal || revokeNow)
                        {
                            _core.Database.Execute(
                                "UPDATE rms_citizens SET dgt_points_balance = @bal, license_status = @status, points_revoked_count = points_revoked_count + @revInc, updated_at_utc = @now WHERE identifier = @id",
                                EcoParams.From(new { bal = targetBal, status = nextStatus, revInc = revokeNow ? 1 : 0, now = DateTimeOffset.UtcNow, id = canonicalId }));
                        }
                    }
                }
                string plate = NormalizePlate(evt.VehiclePlate);
                if (plate.Length > 0) EnsureVehicleInternal(plate, id);
            }
        }

        private int CountPriors(string identifier)
        {
            object value = _core.Database.Scalar<long>("SELECT COUNT(*) FROM rms_criminal_history WHERE identifier = @id AND verdict = 'guilty'", EcoParams.From(new { id = identifier }));
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        private void OnBoloCreated(BoloCreatedEvent evt)
        {
            if (!_enabled || evt == null) return;
            lock (_sync)
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                _core.Database.Execute(
                    "INSERT INTO rms_bolos (kind, subject, plate, description, agency, zone, priority, status, created_at_utc) VALUES (@kind, @subject, @plate, @description, @agency, @zone, @priority, 'active', @now)",
                    EcoParams.From(new
                    {
                        kind = evt.Kind, subject = evt.Subject, plate = NormalizePlate(evt.Plate), description = evt.Description,
                        agency = string.IsNullOrWhiteSpace(evt.Agency) ? _defaultAgency : evt.Agency,
                        zone = evt.Zone, priority = string.IsNullOrWhiteSpace(evt.Priority) ? "Medium" : evt.Priority, now = now
                    }));
                _core.Log.Info("BOLO registrado: " + evt.Kind + " " + evt.Plate + " (" + evt.Subject + ").");
            }
        }

        private void OnBoloCleared(BoloClearedEvent evt)
        {
            if (!_enabled || evt == null || evt.BoloId <= 0) return;
            lock (_sync)
            {
                int rows = _core.Database.Execute("UPDATE rms_bolos SET status = 'cleared', cleared_at_utc = @now WHERE id = @id AND status = 'active'",
                    EcoParams.From(new { now = DateTimeOffset.UtcNow, id = evt.BoloId }));
                if (rows > 0) _core.Log.Info("BOLO #" + evt.BoloId + " cerrado: " + evt.Reason);
            }
        }

        private void OnWarrantIssued(WarrantIssuedEvent evt)
        {
            if (!_enabled || evt == null) return;
            lock (_sync)
            {
                string identifier = NormalizeIdentifier(evt.Identifier);
                if (identifier.Length == 0) return;
                EcoRow existing = _core.Database.QuerySingle("SELECT identifier FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = identifier }));
                if (existing == null)
                {
                    DateTimeOffset now = DateTimeOffset.UtcNow;
                    _core.Database.Execute("INSERT OR IGNORE INTO rms_citizens (identifier, full_name, birth_date, gender, license_status, license_points, address, created_at_utc, updated_at_utc) VALUES (@id, @name, '', '', 'valid', 0, '', @now, @now)",
                        EcoParams.From(new { id = identifier, name = string.IsNullOrWhiteSpace(evt.SubjectName) ? identifier : evt.SubjectName, now = now }));
                }
                _core.Database.Execute("INSERT INTO rms_warrants (identifier, charge, status, issued_by, issued_at_utc) VALUES (@id, @charge, 'active', @agency, @now)",
                    EcoParams.From(new { id = identifier, charge = evt.Charge, agency = string.IsNullOrWhiteSpace(evt.Agency) ? _defaultAgency : evt.Agency, now = DateTimeOffset.UtcNow }));
                _core.Log.Info("Orden de detención registrada para " + identifier + ": " + evt.Charge + ".");
            }
        }

        private void OnVerdictIssued(VerdictIssuedEvent evt)
        {
            if (!_enabled || evt == null) return;
            lock (_sync)
            {
                string identifier = NormalizeIdentifier(evt.Defendant);
                if (identifier.Length == 0) return;
                EnsureCitizen(identifier, StableHash(_seed + "|citizen|" + identifier));
                bool guilty = string.Equals(evt.Verdict, "guilty", StringComparison.OrdinalIgnoreCase);
                int points = guilty ? evt.Points : 0;
                double fine = guilty ? evt.Fine : 0d;
                DateTimeOffset now = DateTimeOffset.UtcNow;
                _core.Database.Execute(
                    "INSERT INTO rms_criminal_history (identifier, case_number, charge, verdict, points, fine, occurred_at_utc) VALUES (@id, @caseNumber, @charge, @verdict, @points, @fine, @now)",
                    EcoParams.From(new { id = identifier, caseNumber = evt.CaseNumber, charge = evt.LegalBasis, verdict = evt.Verdict, points = points, fine = fine, now = now }));
                _core.Database.Execute("UPDATE rms_citizens SET license_points = license_points + @points, updated_at_utc = @now WHERE identifier = @id",
                    EcoParams.From(new { points = points, now = now, id = identifier }));
                if (points > 0)
                {
                    EcoRow row = _core.Database.QuerySingle("SELECT license_points FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = identifier }));
                    int total = row != null ? row.GetInt("license_points") : points;
                    string status = total >= _suspensionPoints ? "suspended" : "valid";
                    _core.Database.Execute("UPDATE rms_citizens SET license_status = @status, updated_at_utc = @now WHERE identifier = @id",
                        EcoParams.From(new { status = status, now = now, id = identifier }));
                    _core.Log.Info("Veredicto " + evt.Verdict + " para " + identifier + ": +" + points + " puntos, licencia " + status + ".");
                }
            }
        }

        private static string NormalizePlate(string plate)
        {
            if (string.IsNullOrWhiteSpace(plate)) return string.Empty;
            StringBuilder sb = new StringBuilder();
            foreach (char c in plate.Trim().ToUpperInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        private static string NormalizeIdentifier(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier)) return string.Empty;
            return identifier.Trim().ToUpperInvariant();
        }

        public static string GenerateDni(string seed) { return SpanishDniHelper.GenerateDni(seed); }
        public static string GenerateSpanishDni(string seed) { return SpanishDniHelper.GenerateDni(seed); }
        public static string GenerateDniNie(string seed) { return SpanishDniHelper.GenerateDni(seed); }
        public static string GenerateNie(string seed) { return SpanishDniHelper.GenerateNie(seed); }
        public static bool IsValidDni(string value) { return SpanishDniHelper.IsValidDni(value); }
        public static bool IsValidNie(string value) { return SpanishDniHelper.IsValidNie(value); }
        public static bool IsValidSpanishDni(string value) { return SpanishDniHelper.IsValidDni(value); }
        public static bool IsValidSpanishIdentifier(string value) { return SpanishDniHelper.IsValidSpanishIdentifier(value); }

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

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS rms_citizens (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    identifier TEXT UNIQUE NOT NULL,
    full_name TEXT NOT NULL,
    birth_date TEXT,
    gender TEXT,
    license_status TEXT NOT NULL DEFAULT 'valid',
    license_points INTEGER NOT NULL DEFAULT 0,
    dgt_points_balance INTEGER NOT NULL DEFAULT 12,
    license_max_points INTEGER NOT NULL DEFAULT 12,
    points_revoked_count INTEGER NOT NULL DEFAULT 0,
    dni_nie TEXT,
    address_street TEXT,
    license_class TEXT,
    address TEXT,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS rms_vehicles (
    plate TEXT PRIMARY KEY,
    owner_identifier TEXT NOT NULL,
    model TEXT,
    brand_model TEXT,
    color TEXT,
    year INTEGER,
    status TEXT NOT NULL DEFAULT 'clean',
    itv_status TEXT,
    itv_expiry TEXT,
    insurance_status TEXT,
    insurance_company TEXT,
    tax_status TEXT,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS rms_criminal_history (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    identifier TEXT NOT NULL,
    case_number TEXT,
    charge TEXT,
    verdict TEXT,
    points INTEGER NOT NULL DEFAULT 0,
    fine REAL NOT NULL DEFAULT 0,
    occurred_at_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS rms_warrants (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    identifier TEXT NOT NULL,
    charge TEXT,
    status TEXT NOT NULL DEFAULT 'active',
    issued_by TEXT,
    issued_at_utc TEXT NOT NULL,
    cleared_at_utc TEXT
);
CREATE TABLE IF NOT EXISTS rms_bolos (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    kind TEXT,
    subject TEXT,
    plate TEXT,
    description TEXT,
    agency TEXT,
    zone TEXT,
    priority TEXT,
    status TEXT NOT NULL DEFAULT 'active',
    created_at_utc TEXT NOT NULL,
    cleared_at_utc TEXT
);
CREATE INDEX IF NOT EXISTS idx_rms_citizens_dni ON rms_citizens(dni_nie);
CREATE INDEX IF NOT EXISTS idx_rms_vehicles_owner ON rms_vehicles(owner_identifier);
CREATE INDEX IF NOT EXISTS idx_rms_warrants_status ON rms_warrants(identifier, status);
CREATE INDEX IF NOT EXISTS idx_rms_bolos_plate ON rms_bolos(plate, status);
CREATE INDEX IF NOT EXISTS idx_rms_history_id ON rms_criminal_history(identifier);
";
    }
}
