using EcoCore.API;

namespace EcoCore.Resources.EcoExampleCallout
{
    /// <summary>Immutable-ish snapshot of config.json values shared with the callout instances.</summary>
    internal sealed class CalloutSettings
    {
        private static volatile CalloutSettings _current = new CalloutSettings();

        public static CalloutSettings Current
        {
            get { return _current; }
            set { if (value != null) _current = value; }
        }

        public bool Enabled = true;
        public int Probability = 30;
        public string Zone = "Del Perro";
        public string Agency = "LSPD";
        public int SpawnRadiusMeters = 150;
        public int CompletionRadiusMeters = 25;
        public int TimeLimitSeconds = 300;
        public string CalloutMessage = "Report of a suspicious vehicle parked in the area.";

        public static CalloutSettings FromConfig(IEcoConfig config)
        {
            CalloutSettings settings = new CalloutSettings();
            settings.Enabled = config.GetBool("enabled", true);
            settings.Probability = config.GetInt("probability", 30, 0, 100);
            settings.Zone = Clean(config.GetString("zone", "Del Perro"), "Del Perro");
            settings.Agency = Clean(config.GetString("agency", "LSPD"), "LSPD");
            settings.SpawnRadiusMeters = config.GetInt("spawnRadiusMeters", 150, 20, 1000);
            settings.CompletionRadiusMeters = config.GetInt("completionRadiusMeters", 25, 5, 200);
            settings.TimeLimitSeconds = config.GetInt("timeLimitSeconds", 300, 30, 3600);
            settings.CalloutMessage = Clean(config.GetString("calloutMessage", "Report of a suspicious vehicle parked in the area."), "Report of a suspicious vehicle parked in the area.");
            return settings;
        }

        private static string Clean(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }
    }

    /// <summary>Shared handles so callout instances (created by LSPDFR) can publish EcoCore events.</summary>
    internal static class CalloutRuntime
    {
        public static volatile IEcoEventBus Events;
        public static volatile IEcoLogger Log;
    }
}
