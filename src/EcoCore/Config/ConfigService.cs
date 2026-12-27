using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EcoCore.API;
using EcoCore.Logging;

namespace EcoCore.Config
{
    /// <summary>
    /// Creates, reloads and watches the config.json of every resource.
    /// FileSystemWatcher only marks entries as pending; reloads always run on the caller thread
    /// (normally the game thread via <see cref="Poll"/>), so resource handlers stay single-threaded.
    /// </summary>
    public sealed class ConfigService : IDisposable
    {
        private sealed class Entry
        {
            public ResourceConfig Config;
            public string Directory;
            public FileSystemWatcher Watcher;
            public volatile bool Pending;
            public volatile bool RetryPending;
            public DateTime LastWriteUtc;
            public long LastSize;
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly EcoLogger _log;
        private readonly bool _hotReload;
        private readonly int _pollIntervalMs;
        private DateTime _lastScanUtc = DateTime.MinValue;
        private bool _disposed;

        public ConfigService(EcoLogger log, bool hotReload, int pollIntervalMs)
        {
            if (log == null) throw new ArgumentNullException("log");
            _log = log;
            _hotReload = hotReload;
            _pollIntervalMs = Math.Max(0, pollIntervalMs);
        }

        /// <summary>Raised after a config file of any resource was reloaded: (resourceName, succeeded, error).</summary>
        public event Action<string, bool, string> ConfigReloaded;

        /// <summary>
        /// Registers a resource. When resourceDirectory is not null, config.json is created there
        /// (from config.default.json when available) and loaded. Returns the existing config if the
        /// resource was already registered.
        /// </summary>
        public ResourceConfig Register(string resourceName, string resourceDirectory)
        {
            if (string.IsNullOrWhiteSpace(resourceName)) throw new ArgumentException("A resource name is required.", "resourceName");

            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException("ConfigService");
                Entry existing;
                if (_entries.TryGetValue(resourceName, out existing)) return existing.Config;
            }

            string configPath = null;
            if (!string.IsNullOrEmpty(resourceDirectory))
            {
                Directory.CreateDirectory(resourceDirectory);
                configPath = Path.Combine(resourceDirectory, "config.json");
                if (!File.Exists(configPath))
                {
                    string defaultPath = Path.Combine(resourceDirectory, "config.default.json");
                    if (File.Exists(defaultPath))
                    {
                        File.Copy(defaultPath, configPath);
                        _log.Info("Created config.json for '" + resourceName + "' from config.default.json.");
                    }
                    else
                    {
                        File.WriteAllText(configPath, "{\r\n}\r\n", new UTF8Encoding(false));
                        _log.Warn("config.json was missing for '" + resourceName + "'; an empty one was created.");
                    }
                }
            }

            ResourceConfig config = new ResourceConfig(resourceName, configPath, new ScopedLogger(_log, resourceName));
            Entry entry = new Entry { Config = config, Directory = resourceDirectory };
            UpdateFileStamp(entry);

            config.Reloaded += delegate(object sender, ConfigReloadedEventArgs e)
            {
                UpdateFileStamp(entry);
                Action<string, bool, string> handler = ConfigReloaded;
                if (handler != null) handler(resourceName, e.Succeeded, e.Error);
            };

            if (_hotReload && !string.IsNullOrEmpty(resourceDirectory) && Directory.Exists(resourceDirectory))
            {
                try
                {
                    FileSystemWatcher watcher = new FileSystemWatcher(resourceDirectory, "config.json");
                    watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime;
                    watcher.Changed += delegate { entry.Pending = true; };
                    watcher.Created += delegate { entry.Pending = true; };
                    watcher.Deleted += delegate { entry.Pending = true; };
                    watcher.Renamed += delegate { entry.Pending = true; };
                    watcher.Error += delegate(object s, ErrorEventArgs e)
                    {
                        entry.Pending = true;
                        _log.Warn("FileSystemWatcher error for '" + resourceName + "'; falling back to polling.");
                    };
                    watcher.EnableRaisingEvents = true;
                    entry.Watcher = watcher;
                }
                catch (Exception ex)
                {
                    _log.Warn("Could not watch config.json for '" + resourceName + "' (" + ex.Message + "); falling back to polling.");
                }
            }

            lock (_sync)
            {
                if (_disposed)
                {
                    CleanupEntry(entry);
                    throw new ObjectDisposedException("ConfigService");
                }
                _entries[resourceName] = entry;
            }
            return config;
        }

        /// <summary>Removes the configuration and stops watching its file.</summary>
        public void Unregister(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName)) return;
            Entry entry = null;
            lock (_sync)
            {
                if (_entries.TryGetValue(resourceName, out entry)) _entries.Remove(resourceName);
            }
            if (entry != null) CleanupEntry(entry);
        }

        /// <summary>Force a reload of one resource configuration (raises the same events as hot reload).</summary>
        public bool ReloadNow(string resourceName)
        {
            Entry entry;
            lock (_sync)
            {
                if (_disposed || resourceName == null || !_entries.TryGetValue(resourceName, out entry)) return false;
            }
            entry.Pending = false;
            return entry.Config.Reload();
        }

        /// <summary>
        /// Checks watched files and reloads the ones that changed. Safe to call every tick: the
        /// timestamp scan is throttled by pollIntervalMs, but pending watcher notifications reload immediately.
        /// </summary>
        public void Poll()
        {
            Entry[] snapshot;
            lock (_sync)
            {
                if (_disposed) return;

                bool anyPending = false;
                foreach (Entry entry in _entries.Values)
                {
                    if (entry.Pending) { anyPending = true; break; }
                }

                DateTime now = DateTime.UtcNow;
                if (!anyPending && _pollIntervalMs > 0 && (now - _lastScanUtc).TotalMilliseconds < _pollIntervalMs) return;
                _lastScanUtc = now;
                snapshot = new List<Entry>(_entries.Values).ToArray();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                Entry entry = snapshot[i];
                if (!IsRegistered(entry)) continue;

                bool fileChanged;
                if (entry.RetryPending)
                {
                    fileChanged = true;
                }
                else
                {
                    try
                    {
                        fileChanged = HasFileChanged(entry);
                    }
                    catch (IOException)
                    {
                        // The file is temporarily locked: retry on the next Poll without blocking.
                        entry.Pending = true;
                        entry.RetryPending = true;
                        continue;
                    }
                }

                if (!fileChanged)
                {
                    // A late watcher notification for an already reloaded file is ignored.
                    if (entry.Pending) entry.Pending = false;
                    continue;
                }

                entry.Pending = false;
                entry.RetryPending = false;

                bool transientIoError;
                entry.Config.Reload(out transientIoError);
                if (transientIoError)
                {
                    // Keep the previous values and retry on the next Poll (no sleep on the game thread).
                    entry.Pending = true;
                    entry.RetryPending = true;
                }
            }
        }

        private bool IsRegistered(Entry entry)
        {
            lock (_sync)
            {
                Entry current;
                return _entries.TryGetValue(entry.Config.ResourceName, out current) && ReferenceEquals(current, entry);
            }
        }

        private static bool HasFileChanged(Entry entry)
        {
            string path = entry.Config.FilePath;
            if (string.IsNullOrEmpty(path)) return false;
            if (!File.Exists(path)) return entry.LastSize != -1;

            FileInfo info = new FileInfo(path);
            return info.LastWriteTimeUtc != entry.LastWriteUtc || info.Length != entry.LastSize;
        }

        private static void UpdateFileStamp(Entry entry)
        {
            string path = entry.Config.FilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                entry.LastWriteUtc = DateTime.MinValue;
                entry.LastSize = -1;
                return;
            }
            FileInfo info = new FileInfo(path);
            entry.LastWriteUtc = info.LastWriteTimeUtc;
            entry.LastSize = info.Length;
        }

        private static void CleanupEntry(Entry entry)
        {
            if (entry.Watcher != null)
            {
                try
                {
                    entry.Watcher.EnableRaisingEvents = false;
                    entry.Watcher.Dispose();
                }
                catch { }
                entry.Watcher = null;
            }
        }

        public void Dispose()
        {
            Entry[] entries;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                entries = new List<Entry>(_entries.Values).ToArray();
                _entries.Clear();
            }
            for (int i = 0; i < entries.Length; i++) CleanupEntry(entries[i]);
        }
    }
}
