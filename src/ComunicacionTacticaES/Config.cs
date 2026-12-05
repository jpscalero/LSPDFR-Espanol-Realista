using System;
using System.IO;
using System.Text;
using Rage;

namespace ComunicacionTacticaES
{
    internal sealed class TacticalConfig
    {
        internal const string DefaultCallsign = "1-Lincoln-18";
        private const int MaxCallsignLength = 32;
        private const int AmbientMinFloor = 30;
        private const int AmbientMinCeiling = 1800;
        private const int AmbientMaxCeiling = 3600;
        private const int AmbientGapSeconds = 15;

        public string PlayerCallsign { get; private set; }
        public bool EnableShiftGreeting { get; private set; }
        public bool EnableCalloutComms { get; private set; }
        public bool EnableTrafficStopComms { get; private set; }
        public bool EnablePursuitComms { get; private set; }
        public bool EnablePursuitTelemetry { get; private set; }
        public bool EnableArrestComms { get; private set; }
        public bool EnableComputerCheckComms { get; private set; }
        public bool EnableGunfireAlertComms { get; private set; }
        public bool EnableEmsFireComms { get; private set; }
        public bool EnableAmbientChatter { get; private set; }
        public bool EnableRadioSubtitles { get; private set; }
        public float MasterVolume { get; private set; }
        public bool MuteVanillaPoliceScanner { get; private set; }
        public int ExternalAudioCooldownMs { get; private set; }
        public bool AvoidNativeScannerOverlap { get; private set; }
        public int AmbientMinSeconds { get; private set; }
        public int AmbientMaxSeconds { get; private set; }
        public int EmsFireScanDistance { get; private set; }

        public TacticalConfig()
        {
            PlayerCallsign = DefaultCallsign;
            EnableShiftGreeting = true;
            EnableCalloutComms = true;
            EnableTrafficStopComms = true;
            EnablePursuitComms = true;
            EnablePursuitTelemetry = true;
            EnableArrestComms = true;
            EnableComputerCheckComms = true;
            EnableGunfireAlertComms = true;
            EnableEmsFireComms = true;
            EnableAmbientChatter = true;
            EnableRadioSubtitles = true;
            MasterVolume = 0.88f;
            MuteVanillaPoliceScanner = true;
            ExternalAudioCooldownMs = 1600;
            AvoidNativeScannerOverlap = true;
            AmbientMinSeconds = 95;
            AmbientMaxSeconds = 185;
            EmsFireScanDistance = 260;
        }

        /// <summary>
        /// Limpia el callsign del INI antes de usarlo en subtitulos, logs y metricas:
        /// sin caracteres de control, con espacios colapsados y acotado a 32 caracteres.
        /// </summary>
        internal static string SanitizeCallsign(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return DefaultCallsign;
            StringBuilder sb = new StringBuilder(raw.Length);
            bool pendingSpace = false;
            for (int i = 0; i < raw.Length && sb.Length < MaxCallsignLength; i++)
            {
                char c = raw[i];
                if (char.IsControl(c)) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0) pendingSpace = true;
                    continue;
                }
                if (pendingSpace)
                {
                    if (sb.Length + 1 >= MaxCallsignLength) break;
                    sb.Append(' ');
                    pendingSpace = false;
                }
                if (sb.Length >= MaxCallsignLength) break;
                sb.Append(c);
            }
            string cleaned = sb.ToString().Trim();
            return cleaned.Length == 0 ? DefaultCallsign : cleaned;
        }

        public static TacticalConfig Load(string iniPath)
        {
            TacticalConfig cfg = new TacticalConfig();
            try
            {
                if (!File.Exists(iniPath))
                {
                    return cfg;
                }
                InitializationFile ini = new InitializationFile(iniPath);
                string callsign = ini.ReadString("General", "PlayerCallsign", cfg.PlayerCallsign);
                cfg.PlayerCallsign = SanitizeCallsign(callsign);
                cfg.EnableShiftGreeting = ini.ReadBoolean("Features", "EnableShiftGreeting", cfg.EnableShiftGreeting);
                cfg.EnableCalloutComms = ini.ReadBoolean("Features", "EnableCalloutComms", cfg.EnableCalloutComms);
                cfg.EnableTrafficStopComms = ini.ReadBoolean("Features", "EnableTrafficStopComms", cfg.EnableTrafficStopComms);
                cfg.EnablePursuitComms = ini.ReadBoolean("Features", "EnablePursuitComms", cfg.EnablePursuitComms);
                cfg.EnablePursuitTelemetry = ini.ReadBoolean("Features", "EnablePursuitTelemetry", cfg.EnablePursuitTelemetry);
                cfg.EnableArrestComms = ini.ReadBoolean("Features", "EnableArrestComms", cfg.EnableArrestComms);
                cfg.EnableComputerCheckComms = ini.ReadBoolean("Features", "EnableComputerCheckComms", cfg.EnableComputerCheckComms);
                cfg.EnableGunfireAlertComms = ini.ReadBoolean("Features", "EnableGunfireAlertComms", cfg.EnableGunfireAlertComms);
                cfg.EnableEmsFireComms = ini.ReadBoolean("Features", "EnableEmsFireComms", cfg.EnableEmsFireComms);
                cfg.EnableAmbientChatter = ini.ReadBoolean("Features", "EnableAmbientChatter", cfg.EnableAmbientChatter);
                cfg.EnableRadioSubtitles = ini.ReadBoolean("Audio", "EnableRadioSubtitles", cfg.EnableRadioSubtitles);

                float vol = ini.ReadSingle("Audio", "MasterVolume", cfg.MasterVolume);
                if (float.IsNaN(vol) || float.IsInfinity(vol)) vol = cfg.MasterVolume;
                if (vol < 0.05f) vol = 0.05f;
                if (vol > 1.0f) vol = 1.0f;
                cfg.MasterVolume = vol;

                cfg.MuteVanillaPoliceScanner = ini.ReadBoolean("Audio", "MuteVanillaPoliceScanner", cfg.MuteVanillaPoliceScanner);
                int extCd = ini.ReadInt32("Audio", "ExternalAudioCooldownMs", cfg.ExternalAudioCooldownMs);
                if (extCd < 400) extCd = 400;
                if (extCd > 5000) extCd = 5000;
                cfg.ExternalAudioCooldownMs = extCd;
                cfg.AvoidNativeScannerOverlap = ini.ReadBoolean("Audio", "AvoidNativeScannerOverlap", cfg.AvoidNativeScannerOverlap);

                int minSec = ini.ReadInt32("Ambient", "MinIntervalSeconds", cfg.AmbientMinSeconds);
                int maxSec = ini.ReadInt32("Ambient", "MaxIntervalSeconds", cfg.AmbientMaxSeconds);
                if (minSec < AmbientMinFloor) minSec = AmbientMinFloor;
                if (minSec > AmbientMinCeiling) minSec = AmbientMinCeiling;
                if (maxSec < minSec + AmbientGapSeconds) maxSec = minSec + AmbientGapSeconds;
                if (maxSec > AmbientMaxCeiling) maxSec = AmbientMaxCeiling;
                cfg.AmbientMinSeconds = minSec;
                cfg.AmbientMaxSeconds = maxSec;

                int dist = ini.ReadInt32("EmsFire", "ScanDistanceMeters", cfg.EmsFireScanDistance);
                if (dist < 80) dist = 80;
                if (dist > 600) dist = 600;
                cfg.EmsFireScanDistance = dist;
            }
            catch (Exception ex)
            {
                Game.LogTrivial("[ComunicacionTacticaES] Error leyendo INI, usando valores por defecto: " + ex.Message);
            }
            return cfg;
        }
    }
}
