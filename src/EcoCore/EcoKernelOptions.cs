using EcoCore.API;

namespace EcoCore
{
    /// <summary>Startup options of <see cref="EcoKernel"/>. Values read from ecocore.ini override the matching options.</summary>
    public sealed class EcoKernelOptions
    {
        public EcoKernelOptions()
        {
            LogLevel = LogLevel.Info;
            LogFileName = "ecocore.log";
            LogMaxBytes = 2 * 1024 * 1024;
            LogMaxFiles = 3;
            ConfigHotReload = true;
            ConfigPollIntervalMs = 500;
            MaxConsecutiveErrors = 5;
            BackupOnShutdown = true;
            MaxBackups = 5;
            TickBudgetMs = 2.0;
            DegradeSlowResources = false;
            RegionProfile = "us_sa";
        }

        /// <summary>Required. EcoSystem data directory (ecocore.ini, ecocore.db, logs and Resources live here).</summary>
        public string DataDirectory { get; set; }

        /// <summary>Optional custom path of ecocore.ini. Default: DataDirectory\ecocore.ini.</summary>
        public string IniPath { get; set; }

        /// <summary>Optional log directory. Default: DataDirectory\logs.</summary>
        public string LogDirectory { get; set; }

        /// <summary>Log file name. Default: ecocore.log.</summary>
        public string LogFileName { get; set; }

        /// <summary>Initial log level, before ecocore.ini is read.</summary>
        public LogLevel LogLevel { get; set; }

        /// <summary>Initial console output flag, before ecocore.ini is read.</summary>
        public bool LogToConsole { get; set; }

        /// <summary>Optional sink for console lines (for example the RAGE Plugin Hook console).</summary>
        public System.Action<string> ConsoleSink { get; set; }

        /// <summary>Enable hot reload of resource config.json files. Default: true.</summary>
        public bool ConfigHotReload { get; set; }

        /// <summary>Interval in milliseconds for the timestamp scan of config files (50 - 60000). Default: 500.</summary>
        public int ConfigPollIntervalMs { get; set; }

        /// <summary>Consecutive OnTick errors before a resource is disabled (1 - 100). Default: 5.</summary>
        public int MaxConsecutiveErrors { get; set; }

        /// <summary>Maximum log file size in bytes before rotation. Default: 2 MB.</summary>
        public long LogMaxBytes { get; set; }

        /// <summary>Number of log files kept (current + rotated). Default: 3.</summary>
        public int LogMaxFiles { get; set; }

        /// <summary>Create a SQLite backup in backups\ when the kernel shuts down. Default: true.</summary>
        public bool BackupOnShutdown { get; set; }

        /// <summary>Maximum number of backup *.db files kept in backups\ (1 - 100). Default: 5.</summary>
        public int MaxBackups { get; set; }

        /// <summary>OnTick budget per resource in milliseconds (&gt;= 0.5). Default: 2.0.</summary>
        public double TickBudgetMs { get; set; }

        /// <summary>When true, skips one tick of a resource after consecutive over-budget ticks. Default: false.</summary>
        public bool DegradeSlowResources { get; set; }

        /// <summary>Regional profile id: us_sa or es. Default: us_sa.</summary>
        public string RegionProfile { get; set; }
    }
}
