using System;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Config
{
    /// <summary>Access to the global ecocore.ini file. Creates the file with defaults when missing.</summary>
    public sealed class GlobalConfig : IEcoGlobalConfig
    {
        public const string DefaultContent =
@"; ============================================================================
; EcoCore - configuracion global
; Este archivo se crea automaticamente junto a EcoCore.Plugin.dll (carpeta
; EcoSystem) si no existe. Los valores invalidos se corrigen en memoria a su
; valor por defecto y se registra un aviso en el log.
; ============================================================================

[Core]
; Nivel minimo de log: Debug | Info | Warn | Error | Off
LogLevel=Info
; Archivo de base de datos SQLite (relativo a la carpeta EcoSystem o ruta absoluta)
DatabaseFile=ecocore.db
; Carpeta de recursos (relativa a la carpeta EcoSystem o ruta absoluta)
ResourcesDirectory=Resources
; Recarga en caliente de los config.json de cada recurso (true | false)
ConfigHotReload=true
; Cada cuantos milisegundos se comprueba si un config.json cambio (50 - 60000)
ConfigPollIntervalMs=500
; Errores consecutivos en OnTick antes de desactivar un recurso (1 - 100)
MaxConsecutiveErrors=5
; Escribir tambien el log en la consola de RAGE Plugin Hook (true | false)
LogToConsole=false
; Crear una copia de seguridad de la base de datos al cerrar el kernel (true | false)
BackupOnShutdown=true
; Numero maximo de copias de seguridad que se conservan en backups (1 - 100)
MaxBackups=5
; Presupuesto maximo de OnTick por recurso en milisegundos (>= 0.5)
TickBudgetMs=2
; Omitir un tick a un recurso que supere el presupuesto de forma consecutiva (true | false)
DegradeSlowResources=false
; Perfil regional: us_sa | es
RegionProfile=us_sa

[Player]
; Bajar la ventanilla del conductor al apuntar dentro de un vehiculo (true | false)
; No modifica aceleracion, freno, direccion, peso, cinturon ni encendido.
RollDownWindowOnAim=true
; Retardo antes de subir la ventanilla al dejar de apuntar (0 - 5000 ms)
RollUpWindowDelayMs=1000
";

        private readonly object _sync = new object();
        private readonly string _path;
        private readonly IEcoLogger _log;
        private IniFile _ini;

        public GlobalConfig(string path, IEcoLogger log)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A path is required.", "path");
            _path = Path.GetFullPath(path);
            _log = log;

            if (!File.Exists(_path))
            {
                string directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(_path, DefaultContent, new UTF8Encoding(false));
                if (_log != null) _log.Info("Created default global configuration: " + _path);
            }

            try
            {
                _ini = IniFile.Load(_path);
            }
            catch (Exception ex)
            {
                _ini = new IniFile();
                if (_log != null) _log.Error("Could not read global configuration '" + _path + "'. Defaults will be used.", ex);
            }
        }

        public string FilePath
        {
            get { return _path; }
        }

        public event EventHandler Reloaded;

        public void Reload()
        {
            lock (_sync)
            {
                try
                {
                    _ini = IniFile.Load(_path);
                }
                catch (Exception ex)
                {
                    if (_log != null) _log.Error("Could not reload global configuration '" + _path + "'. Previous values are kept.", ex);
                }
            }
            EventHandler handler = Reloaded;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        /// <summary>Raw value of a key, used by the kernel to validate [Core] settings.</summary>
        public bool TryGetRaw(string section, string key, out string value)
        {
            lock (_sync)
            {
                return _ini.TryGet(section, key, out value);
            }
        }

        public string GetString(string section, string key, string defaultValue = "")
        {
            string value;
            lock (_sync)
            {
                if (_ini.TryGet(section, key, out value)) return value;
            }
            return defaultValue;
        }

        public bool GetBool(string section, string key, bool defaultValue = false)
        {
            string raw;
            lock (_sync) _ini.TryGet(section, key, out raw);
            if (raw == null) return defaultValue;

            bool value;
            if (TryParseBool(raw, out value)) return value;

            if (_log != null) _log.Warn("Invalid boolean in [" + section + "] " + key + "='" + raw + "'; using default '" + defaultValue + "'.");
            return defaultValue;
        }

        public int GetInt(string section, string key, int defaultValue = 0, int min = int.MinValue, int max = int.MaxValue)
        {
            string raw;
            lock (_sync) _ini.TryGet(section, key, out raw);
            if (raw == null) return defaultValue;

            int value;
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                if (_log != null) _log.Warn("Invalid integer in [" + section + "] " + key + "='" + raw + "'; using default '" + defaultValue + "'.");
                return defaultValue;
            }
            if (value < min || value > max)
            {
                int clamped = value < min ? min : max;
                if (_log != null) _log.Warn("Value out of range in [" + section + "] " + key + "=" + value + " (allowed " + min + ".." + max + "); clamped to " + clamped + ".");
                return clamped;
            }
            return value;
        }

        /// <summary>Parses true/false, 1/0, yes/no and on/off (case-insensitive).</summary>
        public static bool TryParseBool(string text, out bool value)
        {
            value = false;
            if (text == null) return false;
            switch (text.Trim().ToLowerInvariant())
            {
                case "true": case "1": case "yes": case "on": value = true; return true;
                case "false": case "0": case "no": case "off": value = false; return true;
                default: return false;
            }
        }
    }
}
