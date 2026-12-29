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
        private bool _enabled = true;
        private string _seed = "EcoSystem-SA";
        private int _suspensionPoints = 12;
        private int _stolenChancePercent = 5;
        private string _defaultAgency = "LSPD";
        private string[] _firstNames = { "James", "Maria", "Robert", "Elena", "Michael", "Sofia" };
        private string[] _lastNames = { "Carter", "Reyes", "Morgan", "Vega", "Bennett", "Castillo" };
        private string[] _models = { "buffalo", "sultan", "gauntlet", "premier", "primo", "elegy2" };
        private string[] _colors = { "black", "white", "silver", "blue", "red" };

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
            core.Events.Subscribe<BoloCreatedEvent>(OnBoloCreated);
            core.Events.Subscribe<BoloClearedEvent>(OnBoloCleared);
            core.Events.Subscribe<WarrantIssuedEvent>(OnWarrantIssued);
            core.Events.Subscribe<VerdictIssuedEvent>(OnVerdictIssued);
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Log.Info("EcoRecords ready (RMS SQLite).");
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
                EcoRow row = _core.Database.QuerySingle("SELECT plate, owner_identifier, model, color, year, status FROM rms_vehicles WHERE plate = @plate", EcoParams.From(new { plate = key }));
                bool found = row != null;
                if (!found)
                {
                    uint hash = StableHash(_seed + "|plate|" + key);
                    string ownerId = "CID-" + StableHash(_seed + "|owner|" + key).ToString("X8", CultureInfo.InvariantCulture);
                    EnsureCitizen(ownerId, hash);
                    string model = _models[(int)(hash % (uint)_models.Length)];
                    string color = _colors[(int)((hash >> 4) % (uint)_colors.Length)];
                    int year = 2008 + (int)((hash >> 8) % 16);
                    string status = _stolenChancePercent > 0 && (hash >> 12) % 100u < (uint)_stolenChancePercent ? "stolen" : "clean";
                    DateTimeOffset now = DateTimeOffset.UtcNow;
                    _core.Database.Execute("INSERT INTO rms_vehicles (plate, owner_identifier, model, color, year, status, created_at_utc, updated_at_utc) VALUES (@plate, @owner, @model, @color, @year, @status, @now, @now)",
                        EcoParams.From(new { plate = key, owner = ownerId, model = model, color = color, year = year, status = status, now = now }));
                    row = _core.Database.QuerySingle("SELECT plate, owner_identifier, model, color, year, status FROM rms_vehicles WHERE plate = @plate", EcoParams.From(new { plate = key }));
                }
                if (row == null) return "Matrícula " + key + ": sin datos.";
                string owner = row.GetString("owner_identifier");
                string modelName = row.GetString("model");
                string statusValue = row.GetString("status");
                _core.Events.Publish(new PlateQueriedEvent(key, owner, modelName, statusValue, found));
                int priors = CountPriors(owner);
                return "Matrícula " + key + " | " + modelName + " " + row.GetString("color") + " " + row.GetInt("year") +
                    " | Propietario " + owner + " | Estado " + statusValue + " | Reincidencias " + priors +
                    (found ? " (registro existente)" : " (registro generado)");
            }
        }

        public string QueryIdentity(string identifier)
        {
            if (_core == null || !_enabled) return string.Empty;
            string key = NormalizeIdentifier(identifier);
            if (key.Length == 0) return string.Empty;
            lock (_sync)
            {
                EcoRow row = _core.Database.QuerySingle("SELECT identifier, full_name, birth_date, license_status, license_points FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = key }));
                bool found = row != null;
                if (!found)
                {
                    EnsureCitizen(key, StableHash(_seed + "|citizen|" + key));
                    row = _core.Database.QuerySingle("SELECT identifier, full_name, birth_date, license_status, license_points FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = key }));
                }
                if (row == null) return "Documento " + key + ": sin datos.";
                string name = row.GetString("full_name");
                int priors = CountPriors(key);
                _core.Events.Publish(new IdentityQueriedEvent(key, name, found, priors));
                return "Documento " + key + " | " + name + " | Licencia " + row.GetString("license_status") +
                    " (" + row.GetInt("license_points") + " puntos) | Reincidencias " + priors;
            }
        }

        private void MigrateSchema(IEcoDatabase db)
        {
            try
            {
                AddColumnIfMissing(db, "rms_citizens", "dni_nie", "TEXT");
                AddColumnIfMissing(db, "rms_citizens", "address_street", "TEXT");
                AddColumnIfMissing(db, "rms_citizens", "license_class", "TEXT");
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
            EcoRow existing = _core.Database.QuerySingle("SELECT identifier FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = identifier }));
            if (existing != null) return;
            string first = _firstNames[(int)(hash % (uint)_firstNames.Length)];
            string last = _lastNames[(int)((hash >> 7) % (uint)_lastNames.Length)];
            string fullName = first + " " + last;
            string birthDate = (1965 + (int)((hash >> 11) % 40)).ToString("0000", CultureInfo.InvariantCulture) + "-" +
                (1 + (int)((hash >> 16) % 12)).ToString("00", CultureInfo.InvariantCulture) + "-" +
                (1 + (int)((hash >> 20) % 28)).ToString("00", CultureInfo.InvariantCulture);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string dni = GenerateDni(identifier);
            _core.Database.Execute("INSERT OR IGNORE INTO rms_citizens (identifier, full_name, birth_date, gender, license_status, license_points, license_max_points, points_revoked_count, dni_nie, address_street, license_class, address, created_at_utc, updated_at_utc) VALUES (@id, @name, @birth, @gender, 'valid', 0, 12, 0, @dni, @address, 'B', @address, @now, @now)",
                EcoParams.From(new { id = identifier, name = fullName, birth = birthDate, gender = (hash & 1u) == 0 ? "M" : "F", dni = dni, address = "San Andreas", now = now }));
        }

        public int DeductLicensePoints(string identifier, int points)
        {
            if (_core == null || string.IsNullOrWhiteSpace(identifier)) return 0;
            string key = NormalizeIdentifier(identifier);
            lock (_sync)
            {
                EcoRow existing = _core.Database.QuerySingle("SELECT identifier FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = key }));
                if (existing == null) EnsureCitizen(key, StableHash(_seed + "|citizen|" + key));
                if (points > 0)
                {
                    _core.Database.Execute("UPDATE rms_citizens SET license_points = license_points + @points, updated_at_utc = @now WHERE identifier = @id",
                        EcoParams.From(new { points = points, now = DateTimeOffset.UtcNow, id = key }));
                }
                EcoRow row = _core.Database.QuerySingle("SELECT license_points FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = key }));
                int total = row != null ? row.GetInt("license_points") : points;
                string status = total >= _suspensionPoints ? "revoked" : (total > 0 ? "valid" : "valid");
                if (total >= _suspensionPoints)
                    _core.Database.Execute("UPDATE rms_citizens SET license_status = 'revoked', points_revoked_count = points_revoked_count + 1, updated_at_utc = @now WHERE identifier = @id",
                        EcoParams.From(new { now = DateTimeOffset.UtcNow, id = key }));
                else
                    _core.Database.Execute("UPDATE rms_citizens SET license_status = 'valid', updated_at_utc = @now WHERE identifier = @id",
                        EcoParams.From(new { now = DateTimeOffset.UtcNow, id = key }));
                return total;
            }
        }

        public int DeductPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }
        public int SubtractPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }
        public int ApplyDgtPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }
        public int DeductDgtPoints(string identifier, int points) { return DeductLicensePoints(identifier, points); }

        public int GetLicensePoints(string identifier)
        {
            if (_core == null || string.IsNullOrWhiteSpace(identifier)) return 0;
            string key = NormalizeIdentifier(identifier);
            EcoRow row = _core.Database.QuerySingle("SELECT license_points FROM rms_citizens WHERE identifier = @id", EcoParams.From(new { id = key }));
            return row != null ? row.GetInt("license_points") : 0;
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

        private static readonly string[] DniLetters = { "T","R","W","A","G","M","Y","F","P","D","X","B","N","J","Z","S","Q","V","H","L","C","K","E" };

        public static string GenerateDni(string seed)
        {
            uint hash = StableHash(seed ?? string.Empty);
            int number = (int)(hash % 100000000u);
            if (number < 10000000) number += 10000000;
            return number.ToString("00000000", CultureInfo.InvariantCulture) + DniLetters[number % 23];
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
            return v[8] == DniLetters[number % 23][0];
        }
        public static bool IsValidSpanishDni(string value) { return IsValidDni(value); }
        public static bool IsValidSpanishIdentifier(string value) { return IsValidDni(value); }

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
";
    }
}
