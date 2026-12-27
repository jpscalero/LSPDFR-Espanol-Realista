using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.API;

namespace EcoCore.Logging
{
    /// <summary>
    /// Owns the core logger (ecocore.log) and one dedicated <see cref="EcoLogger"/> per resource
    /// (logs\&lt;ResourceName&gt;.log). All loggers share the same LogLevel, size rotation,
    /// max file count and console sink. Every writer is closed on <see cref="Dispose"/>.
    /// </summary>
    public sealed class LogManager : IDisposable
    {
        private readonly object _sync = new object();
        private readonly string _directory;
        private readonly long _maxBytes;
        private readonly int _maxFiles;
        private readonly EcoLogger _core;
        private readonly Dictionary<string, EcoLogger> _resources = new Dictionary<string, EcoLogger>(StringComparer.OrdinalIgnoreCase);
        private LogLevel _minLevel;
        private Action<string> _consoleSink;
        private bool _disposed;

        public LogManager(string directory, string coreFileName, LogLevel minLevel, Action<string> consoleSink = null, long maxBytes = 2 * 1024 * 1024, int maxFiles = 3)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A log directory is required.", "directory");
            if (string.IsNullOrWhiteSpace(coreFileName)) throw new ArgumentException("A core log file name is required.", "coreFileName");

            _directory = directory;
            _maxBytes = maxBytes;
            _maxFiles = maxFiles;
            _minLevel = minLevel;
            _consoleSink = consoleSink;
            _core = new EcoLogger(directory, coreFileName, minLevel, consoleSink, maxBytes, maxFiles);
        }

        /// <summary>Logger of the kernel (ecocore.log).</summary>
        public EcoLogger Core { get { return _core; } }

        /// <summary>Directory that contains the core log and the per-resource logs.</summary>
        public string Directory { get { return _directory; } }

        /// <summary>Applies a new log level and console sink to the core logger and every resource logger.</summary>
        public void Configure(LogLevel minLevel, Action<string> consoleSink)
        {
            lock (_sync)
            {
                if (_disposed) return;
                _minLevel = minLevel;
                _consoleSink = consoleSink;
                _core.Configure(minLevel, consoleSink);
                foreach (KeyValuePair<string, EcoLogger> pair in _resources)
                {
                    pair.Value.Configure(minLevel, consoleSink);
                }
            }
        }

        /// <summary>
        /// Returns the dedicated logger of a resource, creating logs\User sanitized name.log on
        /// first use. The same instance is returned for later calls with the same resource name.
        /// </summary>
        public EcoLogger GetResourceLogger(string resourceName)
        {
            if (string.IsNullOrWhiteSpace(resourceName)) throw new ArgumentException("A resource name is required.", "resourceName");

            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException("LogManager");
                EcoLogger logger;
                if (_resources.TryGetValue(resourceName, out logger)) return logger;

                string fileName = SanitizeFileName(resourceName) + ".log";
                logger = new EcoLogger(_directory, fileName, _minLevel, _consoleSink, _maxBytes, _maxFiles);
                _resources[resourceName] = logger;
                return logger;
            }
        }

        /// <summary>Replaces characters that are not valid in a Windows file name with '_'.</summary>
        public static string SanitizeFileName(string resourceName)
        {
            if (string.IsNullOrWhiteSpace(resourceName)) return "resource";

            char[] invalid = Path.GetInvalidFileNameChars();
            char[] chars = resourceName.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] < 32 || Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
            }

            string sanitized = new string(chars).Trim().TrimEnd('.');
            return sanitized.Length == 0 ? "resource" : sanitized;
        }

        /// <summary>Closes all resource loggers in order and then the core logger. Idempotent.</summary>
        public void Dispose()
        {
            EcoLogger[] loggers;
            EcoLogger core;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                loggers = new List<EcoLogger>(_resources.Values).ToArray();
                _resources.Clear();
                core = _core;
            }

            for (int i = 0; i < loggers.Length; i++)
            {
                try { loggers[i].Dispose(); }
                catch { }
            }
            try { core.Dispose(); }
            catch { }
        }
    }
}
