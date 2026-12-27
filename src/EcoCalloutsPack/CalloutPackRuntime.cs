using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Shared, config-driven runtime for the four playable callouts (templates, probabilities, zones, agencies, models).</summary>
    public static class CalloutPackRuntime
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Dictionary<string, string>> Templates = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> Probabilities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> Models = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> Zones = new List<string>();
        private static readonly List<string> Agencies = new List<string>();

        public static IEcoEventBus Events { get; set; }
        public static IEcoLogger Log { get; set; }
        public static IEcoDatabase Database { get; set; }
        public static IEcoProfile Profile { get; set; }
        public static bool Enabled { get; set; }
        public static int SpawnRadiusMeters { get; set; }
        public static int CompletionRadiusMeters { get; set; }
        public static int TimeLimitSeconds { get; set; }
        public static int DomesticEscalationSeconds { get; set; }
        public static int DuiStopSeconds { get; set; }
        public static int DuiArrestChancePercent { get; set; }
        public static string DefaultAgency { get; set; }

        static CalloutPackRuntime()
        {
            Enabled = false;
            SpawnRadiusMeters = 350;
            CompletionRadiusMeters = 15;
            TimeLimitSeconds = 240;
            DomesticEscalationSeconds = 35;
            DuiStopSeconds = 6;
            DuiArrestChancePercent = 60;
            DefaultAgency = "LSPD";
            Zones.Add("Los Santos");
            Models["boloVehicle"] = "buffalo";
            Models["domesticSuspect"] = "a_m_y_street_01";
            Models["domesticVictim"] = "a_f_y_bevhills_01";
            Models["duiVehicle"] = "sultan";
        }

        public static void Configure(IEcoCore core, string resourceDirectory)
        {
            if (core == null) return;
            lock (Sync)
            {
                Events = core.Events;
                Log = core.Log;
                Database = core.Database;
                Profile = core.Profile;
                LoadTemplates(resourceDirectory);
                IEcoConfig config = core.Config;
                Enabled = config.GetBool("enabled", true);
                SpawnRadiusMeters = config.GetInt("spawnRadiusMeters", 350, 30, 3000);
                CompletionRadiusMeters = config.GetInt("completionRadiusMeters", 15, 3, 200);
                TimeLimitSeconds = config.GetInt("timeLimitSeconds", 240, 15, 3600);
                DomesticEscalationSeconds = config.GetInt("domesticEscalationSeconds", 35, 1, 600);
                DuiStopSeconds = config.GetInt("duiStopSeconds", 6, 0, 300);
                DuiArrestChancePercent = config.GetInt("duiArrestChancePercent", 60, 0, 100);
                DefaultAgency = config.GetString("defaultAgency", "LSPD");
                Zones.Clear();
                IReadOnlyList<string> configuredZones = config.GetStringList("zones");
                for (int i = 0; i < configuredZones.Count; i++) if (!string.IsNullOrWhiteSpace(configuredZones[i])) Zones.Add(configuredZones[i].Trim());
                if (Zones.Count == 0) Zones.Add("Los Santos");
                Agencies.Clear();
                IReadOnlyList<string> configuredAgencies = config.GetStringList("agencies");
                for (int i = 0; i < configuredAgencies.Count; i++) if (!string.IsNullOrWhiteSpace(configuredAgencies[i])) Agencies.Add(configuredAgencies[i].Trim());
                Probabilities.Clear();
                IReadOnlyDictionary<string, object> probSection = config.GetSection("probabilities");
                foreach (KeyValuePair<string, object> pair in probSection) Probabilities[pair.Key] = ClampPercent(ToInt(pair.Value, 0));
                Models["boloVehicle"] = config.GetString("models.boloVehicle", Models["boloVehicle"]);
                Models["domesticSuspect"] = config.GetString("models.domesticSuspect", Models["domesticSuspect"]);
                Models["domesticVictim"] = config.GetString("models.domesticVictim", Models["domesticVictim"]);
                Models["duiVehicle"] = config.GetString("models.duiVehicle", Models["duiVehicle"]);
            }
        }

        public static void Clear()
        {
            lock (Sync) { Enabled = false; }
        }

        private static int ToInt(object value, int fallback)
        {
            if (value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static int ClampPercent(int value) { return value < 0 ? 0 : value > 100 ? 100 : value; }

        private static void LoadTemplates(string resourceDirectory)
        {
            Templates.Clear();
            object parsed = EcoContent.LoadJson(typeof(CalloutPackRuntime).Assembly, resourceDirectory, "data/callouts.json", "EcoCore.Resources.EcoCalloutsPack.data.callouts.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            Dictionary<string, object> templates = EcoJson.AsObject(root.ContainsKey("templates") ? root["templates"] : null);
            foreach (KeyValuePair<string, object> pair in templates)
            {
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, object> valuePair in EcoJson.AsObject(pair.Value))
                    values[valuePair.Key] = Convert.ToString(valuePair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                Templates[pair.Key] = values;
            }
        }

        public static int Probability(string calloutType)
        {
            lock (Sync)
            {
                int value;
                return Probabilities.TryGetValue(calloutType, out value) ? value : 0;
            }
        }

        public static string Zone()
        {
            lock (Sync)
            {
                if (Zones.Count == 0) return "Los Santos";
                return Zones[new Random(Guid.NewGuid().GetHashCode()).Next(0, Zones.Count)];
            }
        }

        public static string AgencyFor(string zone)
        {
            lock (Sync)
            {
                if (Profile != null)
                {
                    try
                    {
                        string resolved = Profile.ResolveAgency(zone);
                        if (!string.IsNullOrWhiteSpace(resolved)) return resolved;
                    }
                    catch { }
                }
                if (Agencies.Count > 0) return Agencies[new Random(Guid.NewGuid().GetHashCode()).Next(0, Agencies.Count)];
                return string.IsNullOrWhiteSpace(DefaultAgency) ? "LSPD" : DefaultAgency;
            }
        }

        public static string Model(string key, string fallback)
        {
            lock (Sync)
            {
                string value;
                return Models.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
            }
        }

        public static string Template(string calloutType, string key, string fallback)
        {
            lock (Sync)
            {
                Dictionary<string, string> values;
                if (Templates.TryGetValue(calloutType, out values))
                {
                    string text;
                    if (values.TryGetValue(key, out text) && !string.IsNullOrEmpty(text)) return text;
                    if (values.TryGetValue("name", out text) && string.Equals(key, "name", StringComparison.OrdinalIgnoreCase)) return text;
                }
                return fallback ?? string.Empty;
            }
        }

        public static string Apply(string template, Dictionary<string, string> tokens)
        {
            string result = template ?? string.Empty;
            if (tokens == null) return result;
            foreach (KeyValuePair<string, string> pair in tokens) result = result.Replace("{" + pair.Key + "}", pair.Value ?? string.Empty);
            return result;
        }

        public static void PublishStarted(string name, string type, string agency, string zone, string location)
        {
            IEcoEventBus bus = Events;
            if (bus == null) return;
            try { bus.Publish(new CalloutStartedEvent(name, type, agency, zone, location)); } catch { }
        }

        public static void PublishCompleted(string name, string type, string agency, string zone, TimeSpan duration, string result)
        {
            IEcoEventBus bus = Events;
            if (bus == null) return;
            try { bus.Publish(new CalloutCompletedEvent(name, type, agency, zone, duration, result)); } catch { }
        }

        public static void Notify(string title, string message, NotificationLevel level)
        {
            IEcoEventBus bus = Events;
            if (bus == null) return;
            try { bus.Publish(new NotificationEvent(title ?? string.Empty, message ?? string.Empty, level)); } catch { }
        }

        public static void LogInfo(string message)
        {
            IEcoLogger log = Log;
            if (log == null) return;
            try { log.Info(message); } catch { }
        }

        public static void LogWarn(string message)
        {
            IEcoLogger log = Log;
            if (log == null) return;
            try { log.Warn(message); } catch { }
        }
    }
}
