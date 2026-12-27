using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EcoCore.API;

namespace EcoCore.Config
{
    /// <summary>Regional profile parsed from EcoSystem\profiles\{id}.json with embedded fallback.</summary>
    public sealed class EcoProfile : IEcoProfile
    {
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _zoneAgencies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _dutyCodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _agencies = new List<string>();
        private readonly List<string> _seriousViolations = new List<string>();

        public string Id { get; private set; }
        public string RegionName { get; private set; }
        public string Language { get; private set; }
        public string MeasurementSystem { get; private set; }
        public string SpeedUnit { get; private set; }
        public string BacUnit { get; private set; }
        public double BacLimit { get; private set; }
        public string CurrencySymbol { get; private set; }
        public IReadOnlyList<string> Agencies { get { return _agencies; } }
        public IReadOnlyList<string> SeriousViolations { get { return _seriousViolations; } }
        public IReadOnlyDictionary<string, string> Texts { get { return _texts; } }
        public IReadOnlyDictionary<string, string> ZoneAgencies { get { return _zoneAgencies; } }

        public string ResolveAgency(string zone)
        {
            if (!string.IsNullOrWhiteSpace(zone))
            {
                string trimmed = zone.Trim();
                string agency;
                if (_zoneAgencies.TryGetValue(trimmed, out agency)) return agency;
                foreach (KeyValuePair<string, string> pair in _zoneAgencies)
                {
                    if (trimmed.IndexOf(pair.Key, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pair.Key.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) return pair.Value;
                }
            }
            return _agencies.Count > 0 ? _agencies[0] : "LSPD";
        }

        public string GetText(string key, string fallback = "")
        {
            string value;
            if (!string.IsNullOrEmpty(key) && _texts.TryGetValue(key, out value)) return value;
            return fallback ?? string.Empty;
        }

        public string GetDutyCode(string statusKey)
        {
            string value;
            if (!string.IsNullOrEmpty(statusKey) && _dutyCodes.TryGetValue(statusKey, out value)) return value;
            return string.Empty;
        }

        internal static EcoProfile FromJson(Dictionary<string, object> root, string fallbackId)
        {
            EcoProfile profile = new EcoProfile();
            profile.Id = EcoJson.GetString(root, "id", fallbackId);
            profile.RegionName = EcoJson.GetString(root, "regionName", profile.Id);
            profile.Language = EcoJson.GetString(root, "language", "en-US");
            profile.MeasurementSystem = EcoJson.GetString(root, "measurementSystem", "metric");
            profile.SpeedUnit = EcoJson.GetString(root, "speedUnit", "km/h");
            profile.BacUnit = EcoJson.GetString(root, "bacUnit", "mg/L");
            profile.BacLimit = EcoJson.GetDouble(root, "bacLimit", 0.5);
            profile.CurrencySymbol = EcoJson.GetString(root, "currencySymbol", "$");

            object agenciesValue;
            if (root.TryGetValue("agencies", out agenciesValue))
            {
                foreach (object item in EcoJson.AsArray(agenciesValue))
                {
                    string agency = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(agency)) profile._agencies.Add(agency.Trim());
                }
            }
            if (profile._agencies.Count == 0) profile._agencies.Add("LSPD");

            object zonesValue;
            if (root.TryGetValue("zoneAgencies", out zonesValue))
            {
                foreach (KeyValuePair<string, object> pair in EcoJson.AsObject(zonesValue))
                {
                    string agency = Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(agency)) profile._zoneAgencies[pair.Key] = agency.Trim();
                }
            }

            object textsValue;
            if (root.TryGetValue("texts", out textsValue))
            {
                foreach (KeyValuePair<string, object> pair in EcoJson.AsObject(textsValue))
                    profile._texts[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            }

            object codesValue;
            if (root.TryGetValue("dutyCodes", out codesValue))
            {
                foreach (KeyValuePair<string, object> pair in EcoJson.AsObject(codesValue))
                    profile._dutyCodes[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            }

            Dictionary<string, object> legal = EcoJson.AsObject(root.ContainsKey("legal") ? root["legal"] : null);
            object seriousValue;
            if (legal.TryGetValue("seriousViolations", out seriousValue))
            {
                foreach (object item in EcoJson.AsArray(seriousValue))
                {
                    string violation = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(violation)) profile._seriousViolations.Add(violation.Trim());
                }
            }
            return profile;
        }

        internal static EcoProfile CreateBuiltIn(string id)
        {
            bool spanish = string.Equals(id, "es", StringComparison.OrdinalIgnoreCase);
            EcoProfile p = new EcoProfile();
            p.Id = spanish ? "es" : "us_sa";
            p.RegionName = spanish ? "España" : "San Andreas (EE.UU.)";
            p.Language = spanish ? "es-ES" : "en-US";
            p.MeasurementSystem = spanish ? "metric" : "imperial";
            p.SpeedUnit = spanish ? "km/h" : "mph";
            p.BacUnit = spanish ? "mg/L" : "%";
            p.BacLimit = spanish ? 0.5 : 0.08;
            p.CurrencySymbol = spanish ? "€" : "$";
            if (spanish)
            {
                p._agencies.AddRange(new[] { "CNP", "GC", "PL" });
                p._zoneAgencies["Madrid"] = "CNP";
                p._zoneAgencies["Toledo"] = "GC";
                p._texts["rights"] = "Art. 520 LECrim";
                p._texts["dismissedByProcedure"] = "Causa anulada por infracción grave del protocolo.";
            }
            else
            {
                p._agencies.AddRange(new[] { "LSPD", "BCSO", "SAHP" });
                p._zoneAgencies["Los Santos"] = "LSPD";
                p._zoneAgencies["Sandy Shores"] = "BCSO";
                p._texts["rights"] = "Miranda";
                p._texts["dismissedByProcedure"] = "Case dismissed due to a serious SOP violation.";
            }
            string[] statuses = { "OffDuty", "OnDuty", "Available", "Busy", "EnRoute", "OnScene", "Code4", "Panic" };
            string[] codes = { "10-42", "10-41", "10-8", "10-6", "10-97", "10-23", "10-4", "10-99" };
            for (int i = 0; i < statuses.Length; i++) p._dutyCodes[statuses[i]] = codes[i];
            p._seriousViolations.AddRange(spanish ? new[] { "art520", "bodycam", "probableCause" } : new[] { "miranda", "bodycam", "probableCause" });
            return p;
        }
    }

    /// <summary>Loads, hot-reloads and exposes the active regional profile.</summary>
    public sealed class ProfileService : IDisposable
    {
        public const string DefaultId = "us_sa";

        private static readonly object DefaultSync = new object();
        private static IEcoProfile _default;

        /// <summary>Built-in fallback profile used when no ProfileService is attached (tests/in-memory resources).</summary>
        public static IEcoProfile Default
        {
            get
            {
                lock (DefaultSync)
                {
                    if (_default == null) _default = EcoProfile.CreateBuiltIn(DefaultId);
                    return _default;
                }
            }
        }

        private readonly object _sync = new object();
        private readonly IEcoLogger _log;
        private readonly string _profilesDirectory;
        private readonly string _filePath;
        private DateTime _lastWriteUtc;
        private long _lastLength = -1;
        private string _lastRaw;
        private DateTime _lastPollUtc = DateTime.MinValue;
        private bool _disposed;

        public ProfileService(string dataDirectory, string profileId, IEcoLogger log)
        {
            _log = log;
            ProfileId = NormalizeId(profileId);
            _profilesDirectory = Path.Combine(dataDirectory ?? string.Empty, "profiles");
            _filePath = Path.Combine(_profilesDirectory, ProfileId + ".json");
            Current = LoadProfile();
        }

        public string ProfileId { get; private set; }
        public string FilePath { get { return _filePath; } }
        public IEcoProfile Current { get; private set; }
        public DateTime LastLoadedAtUtc { get; private set; }

        /// <summary>Raised when a hot reload detects a valid change of the active profile.</summary>
        public event Action<IEcoProfile> Changed;

        public static string NormalizeId(string profileId)
        {
            string id = (profileId ?? string.Empty).Trim().ToLowerInvariant();
            if (id == "es") return "es";
            return DefaultId;
        }

        /// <summary>Polls the profile file at most twice per second; returns true when it changed.</summary>
        public bool Poll()
        {
            lock (_sync)
            {
                if (_disposed) return false;
                DateTime now = DateTime.UtcNow;
                if ((now - _lastPollUtc).TotalMilliseconds < 500) return false;
                _lastPollUtc = now;
                try
                {
                    if (!File.Exists(_filePath)) return false;
                    FileInfo info = new FileInfo(_filePath);
                    if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength) return false;
                    return ReloadLocked(false);
                }
                catch (Exception ex)
                {
                    LogWarn("No se pudo comprobar el perfil regional: " + ex.Message);
                    return false;
                }
            }
        }

        public bool Reload()
        {
            lock (_sync)
            {
                if (_disposed) return false;
                return ReloadLocked(true);
            }
        }

        public void Dispose()
        {
            lock (_sync) { _disposed = true; }
        }

        private bool ReloadLocked(bool force)
        {
            try
            {
                if (!File.Exists(_filePath)) return false;
                string raw = File.ReadAllText(_filePath, Encoding.UTF8);
                if (!force && string.Equals(raw, _lastRaw, StringComparison.Ordinal)) return false;
                object parsed;
                if (!EcoJson.TryParse(raw, out parsed)) return false;
                EcoProfile loaded = EcoProfile.FromJson(EcoJson.AsObject(parsed), ProfileId);
                FileInfo info = new FileInfo(_filePath);
                _lastRaw = raw;
                _lastWriteUtc = info.LastWriteTimeUtc;
                _lastLength = info.Length;
                bool changed = !ProfileContentEquals(Current, loaded);
                Current = loaded;
                LastLoadedAtUtc = DateTime.UtcNow;
                if (changed)
                {
                    Action<IEcoProfile> handler = Changed;
                    if (handler != null) { try { handler(loaded); } catch { } }
                }
                return true;
            }
            catch (Exception ex)
            {
                LogWarn("Perfil regional inválido; se conserva el perfil anterior: " + ex.Message);
                return false;
            }
        }

        private static bool ProfileContentEquals(IEcoProfile a, IEcoProfile b)
        {
            if (a == null || b == null) return false;
            if (!string.Equals(a.Id, b.Id, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.RegionName, b.RegionName, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Language, b.Language, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.SpeedUnit, b.SpeedUnit, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.BacUnit, b.BacUnit, StringComparison.Ordinal)) return false;
            if (Math.Abs(a.BacLimit - b.BacLimit) > 0.0001) return false;
            return true;
        }

        private IEcoProfile LoadProfile()
        {
            try
            {
                if (!Directory.Exists(_profilesDirectory)) Directory.CreateDirectory(_profilesDirectory);
                string embeddedName = "EcoCore.profiles." + ProfileId + ".json";
                if (!File.Exists(_filePath))
                {
                    try
                    {
                        using (Stream stream = typeof(ProfileService).Assembly.GetManifestResourceStream(embeddedName))
                        {
                            if (stream != null)
                            {
                                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                                    File.WriteAllText(_filePath, reader.ReadToEnd(), new UTF8Encoding(false));
                            }
                        }
                    }
                    catch { }
                }
                if (File.Exists(_filePath))
                {
                    string raw = File.ReadAllText(_filePath, Encoding.UTF8);
                    object parsed;
                    if (EcoJson.TryParse(raw, out parsed))
                    {
                        EcoProfile loaded = EcoProfile.FromJson(EcoJson.AsObject(parsed), ProfileId);
                        FileInfo info = new FileInfo(_filePath);
                        _lastRaw = raw;
                        _lastWriteUtc = info.LastWriteTimeUtc;
                        _lastLength = info.Length;
                        LastLoadedAtUtc = DateTime.UtcNow;
                        return loaded;
                    }
                }
                object embedded = EcoContent.LoadJson(typeof(ProfileService).Assembly, null, null, embeddedName);
                if (embedded != null)
                {
                    LastLoadedAtUtc = DateTime.UtcNow;
                    return EcoProfile.FromJson(EcoJson.AsObject(embedded), ProfileId);
                }
            }
            catch (Exception ex)
            {
                LogWarn("No se pudo cargar el perfil regional '" + ProfileId + "': " + ex.Message);
            }
            LastLoadedAtUtc = DateTime.UtcNow;
            return EcoProfile.CreateBuiltIn(ProfileId);
        }

        private void LogWarn(string message)
        {
            if (_log != null) _log.Warn(message);
        }
    }
}
