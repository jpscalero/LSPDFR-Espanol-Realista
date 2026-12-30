using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Config;
using EcoCore.Data;
using EcoCore.Diagnostics;
using EcoCore.Events;
using EcoCore.Logging;
using EcoCore.Resources;

namespace EcoCore
{
    /// <summary>
    /// Composition root of the framework. Owns the event bus, database, configuration service,
    /// logger and resource manager. The host calls Start(), Tick() every frame and Shutdown().
    /// </summary>
    public sealed class EcoKernel : IDisposable
    {
        private readonly object _lifecycleLock = new object();
        private readonly EcoKernelOptions _options;
        private readonly string _dataDirectory;
        private readonly LogManager _logManager;
        private readonly EcoLogger _logger;
        private readonly EventBus _events;

        private GlobalConfig _global;
        private SqliteDatabase _database;
        private DatabaseManager _databaseManager;
        private ProfileService _profiles;
        private string _profileId = ProfileService.DefaultId;
        private ConfigService _configs;
        private ResourceManager _resources;
        private string _databasePath;
        private string _resourcesDirectory;
        private bool _started;
        private bool _shutdownDone;

        public EcoKernel(EcoKernelOptions options = null)
        {
            _options = options ?? new EcoKernelOptions();
            if (string.IsNullOrWhiteSpace(_options.DataDirectory))
                throw new ArgumentException("EcoKernelOptions.DataDirectory is required.", "options");

            _dataDirectory = Path.GetFullPath(_options.DataDirectory);
            Directory.CreateDirectory(_dataDirectory);

            string logDirectory = string.IsNullOrWhiteSpace(_options.LogDirectory)
                ? Path.Combine(_dataDirectory, "logs")
                : Path.GetFullPath(_options.LogDirectory);
            string logFileName = string.IsNullOrWhiteSpace(_options.LogFileName) ? "ecocore.log" : _options.LogFileName;

            Action<string> consoleSink = _options.LogToConsole ? _options.ConsoleSink : null;
            _logManager = new LogManager(logDirectory, logFileName, _options.LogLevel, consoleSink, _options.LogMaxBytes, _options.LogMaxFiles);
            _logger = _logManager.Core;
            _events = new EventBus(delegate(IEcoEvent evt, Exception ex)
            {
                _logger.Error("An event handler failed for event '" + evt.EventName + "' (" + evt.GetType().Name + ").", ex);
            });
        }

        /// <summary>Typed event bus. Available before Start() so the host can subscribe to lifecycle events.</summary>
        public IEcoEventBus Events { get { return _events; } }

        /// <summary>Core logger (scope "EcoCore").</summary>
        public IEcoLogger Log { get { return _logger; } }

        /// <summary>Full path of ecocore.ini.</summary>
        public string IniPath { get { return _global != null ? _global.FilePath : Path.GetFullPath(string.IsNullOrWhiteSpace(_options.IniPath) ? Path.Combine(_dataDirectory, "ecocore.ini") : _options.IniPath); } }

        /// <summary>EcoSystem data directory.</summary>
        public string DataDirectory { get { return _dataDirectory; } }

        /// <summary>Global configuration (available after Start).</summary>
        public IEcoGlobalConfig Global { get { return _global; } }

        /// <summary>Shared database (available after Start).</summary>
        public IEcoDatabase Database { get { return _database; } }

        /// <summary>Configuration service (available after Start).</summary>
        public ConfigService Configs { get { return _configs; } }

        /// <summary>Resource registry (available after Start).</summary>
        public IEcoResourceRegistry Resources { get { return _resources; } }

        /// <summary>Concrete resource manager (available after Start), used by diagnostics.</summary>
        public ResourceManager ResourceManager { get { return _resources; } }

        /// <summary>Concrete event bus, used by diagnostics.</summary>
        public EventBus EventBus { get { return _events; } }

        /// <summary>High-level database helper (migrations, eco_kv CRUD, backups). Available after Start.</summary>
        public DatabaseManager DatabaseManager { get { return _databaseManager; } }

        /// <summary>Full path of the SQLite database file (available after Start).</summary>
        public string DatabasePath { get { return _databasePath; } }

        /// <summary>Full path of the resources directory (available after Start).</summary>
        public string ResourcesDirectory { get { return _resourcesDirectory; } }

        public bool IsStarted
        {
            get { lock (_lifecycleLock) return _started; }
        }

        /// <summary>
        /// Raised with a human-readable message when a resource is disabled after repeated errors.
        /// The host can forward it to a game notification.
        /// </summary>
        public event Action<string> ResourceDisabled;

        /// <summary>Loads ecocore.ini, opens the database, applies the schema and loads every resource.</summary>
        public void Start()
        {
            lock (_lifecycleLock)
            {
                if (_started) return;
                if (_shutdownDone) throw new ObjectDisposedException("EcoKernel", "The kernel was already shut down.");

                try
                {
                    _logger.Info("Starting EcoCore. Data directory: " + _dataDirectory);

                    string iniPath = string.IsNullOrWhiteSpace(_options.IniPath)
                        ? Path.Combine(_dataDirectory, "ecocore.ini")
                        : Path.GetFullPath(_options.IniPath);
                    _global = new GlobalConfig(iniPath, _logger);
                    ApplyCoreSettings(_global);

                    _profiles = new ProfileService(_dataDirectory, _profileId, _logger);
                    _profiles.Changed += OnProfileChanged;
                    _logger.Info("Regional profile: " + _profiles.Current.Id + " (" + _profiles.Current.RegionName + ").");

                    _logger.Info("Global configuration: " + iniPath);
                    _logger.Info("Database: " + _databasePath);
                    _logger.Info("Resources: " + _resourcesDirectory);

                    _database = new SqliteDatabase(_databasePath);
                    _databaseManager = new DatabaseManager(_database);
                    _databaseManager.ApplyFrameworkMigrations();

                    _configs = new ConfigService(_logger, _options.ConfigHotReload, _options.ConfigPollIntervalMs);
                    _configs.ConfigReloaded += OnConfigReloaded;

                    _resources = new ResourceManager(_dataDirectory, _resourcesDirectory, _events, _database, _configs, _global, _logManager, _options.MaxConsecutiveErrors, _options.TickBudgetMs, _options.DegradeSlowResources, delegate { return _profiles != null ? _profiles.Current : null; });
                    _resources.ResourceDisabled += OnResourceDisabled;

                    int loaded = _resources.LoadAll();
                    _logger.Info("EcoCore started with " + loaded + " resource(s).");
                    _started = true;

                    if (_profiles != null)
                    {
                        IEcoProfile profile = _profiles.Current;
                        PublishSafely(new ProfileChangedEvent(profile.Id, profile.RegionName, profile.Language) { Source = "EcoCore" });
                    }
                    PublishSafely(new CoreStartedEvent(DateTimeOffset.UtcNow) { Source = "EcoCore" });
                }
                catch (Exception ex)
                {
                    _logger.Error("EcoCore failed to start.", ex);
                    _started = false;
                    throw;
                }
            }
        }

        /// <summary>Runs one frame: polls configuration files and ticks the resources.</summary>
        public void Tick()
        {
            if (!_started || _shutdownDone) return;

            try
            {
                _configs.Poll();
            }
            catch (Exception ex)
            {
                _logger.Error("Configuration polling failed.", ex);
            }

            if (_profiles != null)
            {
                try { _profiles.Poll(); }
                catch (Exception ex) { _logger.Warn("Regional profile polling failed: " + ex.Message); }
            }

            try
            {
                _resources.Tick();
            }
            catch (Exception ex)
            {
                _logger.Error("Resource tick failed.", ex);
            }
        }

        /// <summary>
        /// Reloads one loaded resource in hot mode: unloads its instance, re-reads its config.json
        /// and loads a new instance of the same resource type. Returns the result and a message.
        /// </summary>
        public bool ReloadResource(string resourceName, out string message)
        {
            if (!_started || _shutdownDone)
            {
                message = "EcoCore no está iniciado.";
                return false;
            }
            ResourceManager resources = _resources;
            if (resources == null)
            {
                message = "El gestor de recursos no está disponible.";
                return false;
            }
            return resources.ReloadResource(resourceName, out message);
        }

        /// <summary>Captures a diagnostics snapshot (resources, event bus, memory, OnTick ranking).</summary>
        public DiagnosticsSnapshot GetDiagnostics()
        {
            return EcoDiagnostics.Capture(this);
        }

        /// <summary>Stops the kernel: unloads resources in reverse order and closes the database. Idempotent.</summary>
        public void Shutdown()
        {
            lock (_lifecycleLock)
            {
                if (_shutdownDone) return;
                _shutdownDone = true;
                bool wasStarted = _started;
                _started = false;

                if (wasStarted)
                {
                    _logger.Info("Stopping EcoCore...");
                    PublishSafely(new CoreStoppingEvent { Source = "EcoCore" });
                }

                if (_resources != null)
                {
                    try { _resources.UnloadAll(); }
                    catch (Exception ex) { _logger.Error("Error while unloading resources.", ex); }
                }
                if (_configs != null)
                {
                    try { _configs.Dispose(); }
                    catch (Exception ex) { _logger.Error("Error while disposing the configuration service.", ex); }
                }

                if (wasStarted)
                {
                    try
                    {
                        if (_options.BackupOnShutdown && _databaseManager != null &&
                            !string.Equals(_databasePath, ":memory:", StringComparison.OrdinalIgnoreCase))
                        {
                            string backupPath = _databaseManager.CreateBackup();
                            _logger.Info("Database backup created: " + backupPath);
                            PruneBackups(Path.GetDirectoryName(backupPath));
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("Could not create the automatic database backup on shutdown: " + ex.Message);
                    }
                }

                if (_databaseManager != null)
                {
                    try { _database.Execute("PRAGMA optimize;"); } catch { }
                    try { _databaseManager.Dispose(); }
                    catch (Exception ex) { _logger.Error("Error while disposing the database manager.", ex); }
                }
                if (_database != null)
                {
                    try { _database.Dispose(); }
                    catch (Exception ex) { _logger.Error("Error while closing the database.", ex); }
                }
                try { _events.Dispose(); }
                catch { }

                _logger.Info("EcoCore stopped.");
                try { _logManager.Dispose(); }
                catch { }
            }
        }

        public void Dispose()
        {
            Shutdown();
            try { _logManager.Dispose(); }
            catch { }
        }

        private void ApplyCoreSettings(GlobalConfig global)
        {
            LogLevel level = LogLevel.Info;
            string raw;
            if (global.TryGetRaw("Core", "LogLevel", out raw) && !string.IsNullOrWhiteSpace(raw))
            {
                switch (raw.Trim().ToLowerInvariant())
                {
                    case "debug": level = LogLevel.Debug; break;
                    case "info": level = LogLevel.Info; break;
                    case "warn": level = LogLevel.Warn; break;
                    case "error": level = LogLevel.Error; break;
                    case "off": level = LogLevel.Off; break;
                    default:
                        _logger.Warn("Invalid value for [Core] LogLevel='" + raw + "'; using 'Info'.");
                        level = LogLevel.Info;
                        break;
                }
            }

            string databaseFile = ReadPathSetting(global, "DatabaseFile", "ecocore.db");
            string resourcesDir = ReadPathSetting(global, "ResourcesDirectory", "Resources");

            bool hotReload = ReadBoolSetting(global, "ConfigHotReload", true);
            int pollInterval = ReadIntSetting(global, "ConfigPollIntervalMs", 500, 50, 60000);
            int maxErrors = ReadIntSetting(global, "MaxConsecutiveErrors", 5, 1, 100);
            bool logToConsole = ReadBoolSetting(global, "LogToConsole", false);
            bool backupOnShutdown = ReadBoolSetting(global, "BackupOnShutdown", true);
            int maxBackups = ReadIntSetting(global, "MaxBackups", 5, 1, 100);
            double tickBudgetMs = ReadDoubleSetting(global, "TickBudgetMs", 2.0, 0.5, 60000.0);
            bool degradeSlowResources = ReadBoolSetting(global, "DegradeSlowResources", false);
            _profileId = ReadProfileSetting(global, "RegionProfile", ProfileService.DefaultId);

            _databasePath = Path.IsPathRooted(databaseFile) ? Path.GetFullPath(databaseFile) : Path.GetFullPath(Path.Combine(_dataDirectory, databaseFile));
            _resourcesDirectory = Path.IsPathRooted(resourcesDir) ? Path.GetFullPath(resourcesDir) : Path.GetFullPath(Path.Combine(_dataDirectory, resourcesDir));

            _options.LogLevel = level;
            _options.ConfigHotReload = hotReload;
            _options.ConfigPollIntervalMs = pollInterval;
            _options.MaxConsecutiveErrors = maxErrors;
            _options.LogToConsole = logToConsole;
            _options.BackupOnShutdown = backupOnShutdown;
            _options.MaxBackups = maxBackups;
            _options.TickBudgetMs = tickBudgetMs;
            _options.DegradeSlowResources = degradeSlowResources;
            _options.RegionProfile = _profileId;

            _logManager.Configure(level, logToConsole ? _options.ConsoleSink : null);
        }

        private string ReadPathSetting(GlobalConfig global, string key, string defaultValue)
        {
            string raw;
            if (!global.TryGetRaw("Core", key, out raw)) return defaultValue;
            if (string.IsNullOrWhiteSpace(raw))
            {
                _logger.Warn("Invalid value for [Core] " + key + "='' (empty); using '" + defaultValue + "'.");
                return defaultValue;
            }
            raw = raw.Trim();
            if (raw.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                _logger.Warn("Invalid value for [Core] " + key + "='" + raw + "'; using '" + defaultValue + "'.");
                return defaultValue;
            }
            return raw;
        }

        private bool ReadBoolSetting(GlobalConfig global, string key, bool defaultValue)
        {
            string raw;
            if (!global.TryGetRaw("Core", key, out raw) || raw == null) return defaultValue;
            bool value;
            if (GlobalConfig.TryParseBool(raw, out value)) return value;
            _logger.Warn("Invalid value for [Core] " + key + "='" + raw + "'; using default '" + defaultValue + "'.");
            return defaultValue;
        }

        private int ReadIntSetting(GlobalConfig global, string key, int defaultValue, int min, int max)
        {
            string raw;
            if (!global.TryGetRaw("Core", key, out raw) || raw == null) return defaultValue;

            int value;
            if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                _logger.Warn("Invalid value for [Core] " + key + "='" + raw + "'; using default '" + defaultValue + "'.");
                return defaultValue;
            }
            if (value < min || value > max)
            {
                int clamped = value < min ? min : value > max ? max : value;
                _logger.Warn("Value out of range for [Core] " + key + "=" + value + " (allowed " + min + ".." + max + "); using " + clamped + ".");
                return clamped;
            }
            return value;
        }

        private double ReadDoubleSetting(GlobalConfig global, string key, double defaultValue, double min, double max)
        {
            string raw;
            if (!global.TryGetRaw("Core", key, out raw) || raw == null) return defaultValue;

            double value;
            if (!double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
            {
                _logger.Warn("Invalid value for [Core] " + key + "='" + raw + "'; using default '" + defaultValue.ToString(CultureInfo.InvariantCulture) + "'.");
                return defaultValue;
            }
            if (value < min || value > max)
            {
                double clamped = value < min ? min : max;
                _logger.Warn("Value out of range for [Core] " + key + "=" + value.ToString(CultureInfo.InvariantCulture) +
                    " (allowed " + min.ToString(CultureInfo.InvariantCulture) + ".." + max.ToString(CultureInfo.InvariantCulture) +
                    "); using " + clamped.ToString(CultureInfo.InvariantCulture) + ".");
                return clamped;
            }
            return value;
        }

        private void PruneBackups(string backupDirectory)
        {
            if (string.IsNullOrEmpty(backupDirectory) || !Directory.Exists(backupDirectory)) return;

            string[] files = Directory.GetFiles(backupDirectory, "*.db");
            Array.Sort(files, delegate(string a, string b)
            {
                int byTime = File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                if (byTime != 0) return byTime;
                return string.Compare(b, a, StringComparison.OrdinalIgnoreCase);
            });

            int keep = Math.Max(1, _options.MaxBackups);
            for (int i = keep; i < files.Length; i++)
            {
                try { File.Delete(files[i]); }
                catch (Exception ex) { _logger.Warn("Could not delete old backup '" + files[i] + "': " + ex.Message); }
            }
        }

        private string ReadProfileSetting(GlobalConfig global, string key, string defaultValue)
        {
            string raw;
            if (!global.TryGetRaw("Core", key, out raw) || string.IsNullOrWhiteSpace(raw)) return defaultValue;
            string value = raw.Trim().ToLowerInvariant();
            if (value == "us_sa" || value == "es") return value;
            _logger.Warn("Invalid value for [Core] " + key + "='" + raw + "'; using default '" + defaultValue + "'.");
            return defaultValue;
        }

        private void OnProfileChanged(IEcoProfile profile)
        {
            if (profile == null) return;
            _logger.Info("Regional profile reloaded: " + profile.Id + " (" + profile.RegionName + ").");
            PublishSafely(new ProfileChangedEvent(profile.Id, profile.RegionName, profile.Language) { Source = "EcoCore" });
        }

        private void OnConfigReloaded(string resourceName, bool succeeded, string error)
        {
            if (succeeded) _logger.Info("Configuration reloaded for resource '" + resourceName + "'.");
            PublishSafely(new ResourceConfigReloadedEvent(resourceName, succeeded, error) { Source = "EcoCore" });
        }

        private void OnResourceDisabled(string message)
        {
            Action<string> handler = ResourceDisabled;
            if (handler != null)
            {
                try { handler(message); }
                catch { }
            }
        }

        private void PublishSafely<TEvent>(TEvent evt) where TEvent : IEcoEvent
        {
            try { _events.Publish(evt); }
            catch (Exception ex) { _logger.Error("Could not publish event '" + evt.EventName + "'.", ex); }
        }

    }
}
