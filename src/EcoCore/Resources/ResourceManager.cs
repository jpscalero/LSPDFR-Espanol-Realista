using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Config;
using EcoCore.Diagnostics;
using EcoCore.Logging;

namespace EcoCore.Resources
{
    /// <summary>
    /// Discovers, loads, ticks and unloads resources. Resources live in
    /// Resources/&lt;Name&gt;/*.dll (a config.json is created next to each DLL) or directly in
    /// Resources/*.dll. A resource that throws in OnTick MaxConsecutiveErrors times in a row is disabled.
    /// </summary>
    public sealed class ResourceManager : IEcoResourceRegistry
    {
        private sealed class ResourceEntry
        {
            public IEcoResource Resource;
            public ResourceContext Context;
            public ResourceInfo Info;
            public long? DatabaseId;
            public int ConsecutiveErrors;
            public bool IsActive;
            public string ResourceDirectory;
            public string AssemblyPath;
            public long TickCalls;
            public long TickErrors;
            public double TotalTickMs;
            public double MaxTickMs;
            public double LastTickMs;
            public long OverBudgetCount;
            public int ConsecutiveOverBudget;
            public DateTime LastBudgetWarningUtc = DateTime.MinValue;
            public bool SkipNextTick;
            public string ResourceName { get { return Info.ResourceName; } }
        }

        private sealed class Candidate
        {
            public Type Type;
            public string AssemblyPath;
            public string ResourceDirectory;
        }

        private readonly object _sync = new object();
        private readonly List<ResourceEntry> _active = new List<ResourceEntry>();
        private readonly string _dataDirectory;
        private readonly string _resourcesDirectory;
        private readonly IEcoEventBus _events;
        private readonly IEcoDatabase _database;
        private readonly ConfigService _configs;
        private readonly IEcoGlobalConfig _globalConfig;
        private readonly LogManager _logManager;
        private readonly EcoLogger _log;
        private readonly int _maxConsecutiveErrors;
        private readonly double _tickBudgetMs;
        private readonly bool _degradeSlowResources;
        private readonly Func<IEcoProfile> _profileProvider;

        public ResourceManager(string dataDirectory, string resourcesDirectory, IEcoEventBus events, IEcoDatabase database, ConfigService configs, IEcoGlobalConfig globalConfig, LogManager logManager, int maxConsecutiveErrors, double tickBudgetMs = 2.0, bool degradeSlowResources = false, Func<IEcoProfile> profileProvider = null)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("A data directory is required.", "dataDirectory");
            if (string.IsNullOrWhiteSpace(resourcesDirectory)) throw new ArgumentException("A resources directory is required.", "resourcesDirectory");
            if (events == null) throw new ArgumentNullException("events");
            if (database == null) throw new ArgumentNullException("database");
            if (configs == null) throw new ArgumentNullException("configs");
            if (logManager == null) throw new ArgumentNullException("logManager");

            _dataDirectory = dataDirectory;
            _resourcesDirectory = resourcesDirectory;
            _events = events;
            _database = database;
            _configs = configs;
            _globalConfig = globalConfig;
            _logManager = logManager;
            _log = logManager.Core;
            _maxConsecutiveErrors = Math.Max(1, maxConsecutiveErrors);
            _tickBudgetMs = double.IsNaN(tickBudgetMs) || double.IsInfinity(tickBudgetMs) || tickBudgetMs < 0.5 ? 0.5 : tickBudgetMs;
            _degradeSlowResources = degradeSlowResources;
            _profileProvider = profileProvider;
        }

        /// <summary>Raised with a human-readable message when a resource is disabled after repeated errors.</summary>
        public event Action<string> ResourceDisabled;

        /// <summary>Discovers and loads all resources found under the resources directory. Returns the number of loaded resources.</summary>
        public int LoadAll()
        {
            if (!Directory.Exists(_resourcesDirectory))
            {
                try { Directory.CreateDirectory(_resourcesDirectory); }
                catch { }
                _log.Warn("Resources directory does not exist; no resources were loaded: " + _resourcesDirectory);
                return 0;
            }

            List<Candidate> candidates = Discover();
            int loaded = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate candidate = candidates[i];
                IEcoResource instance;
                try
                {
                    instance = (IEcoResource)Activator.CreateInstance(candidate.Type);
                }
                catch (Exception ex)
                {
                    _log.Error("Could not create resource type '" + candidate.Type.FullName + "' from '" + candidate.AssemblyPath + "'.", ex);
                    continue;
                }

                if (instance != null && Load(instance, candidate.ResourceDirectory)) loaded++;
            }
            return loaded;
        }

        /// <summary>
        /// Loads a resource instance directly. Mainly used by tests, tools and the discovery loop.
        /// resourceDirectory is where config.json lives; it can be null for an in-memory configuration.
        /// </summary>
        public bool Load(IEcoResource resource, string resourceDirectory = null)
        {
            if (resource == null) throw new ArgumentNullException("resource");
            string assemblyPath = null;
            try { assemblyPath = resource.GetType().Assembly.Location; }
            catch { }
            return LoadResource(resource, resourceDirectory, assemblyPath);
        }

        private List<Candidate> Discover()
        {
            var result = new List<Candidate>();
            var dlls = new List<KeyValuePair<string, string>>();

            string[] directories = Directory.GetDirectories(_resourcesDirectory);
            Array.Sort(directories, StringComparer.OrdinalIgnoreCase);
            for (int d = 0; d < directories.Length; d++)
            {
                string[] files = Directory.GetFiles(directories[d], "*.dll");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int f = 0; f < files.Length; f++)
                    dlls.Add(new KeyValuePair<string, string>(files[f], directories[d]));
            }

            string[] rootFiles = Directory.GetFiles(_resourcesDirectory, "*.dll");
            Array.Sort(rootFiles, StringComparer.OrdinalIgnoreCase);
            for (int f = 0; f < rootFiles.Length; f++)
                dlls.Add(new KeyValuePair<string, string>(rootFiles[f], _resourcesDirectory));

            for (int i = 0; i < dlls.Count; i++)
            {
                string dllPath = dlls[i].Key;
                string resourceDirectory = dlls[i].Value;

                Assembly assembly;
                try
                {
                    assembly = Assembly.LoadFrom(dllPath);
                }
                catch (BadImageFormatException)
                {
                    _log.Debug("Skipped native or invalid assembly in the resources folder: " + dllPath);
                    continue;
                }
                catch (Exception ex)
                {
                    _log.Error("Could not load resource assembly '" + dllPath + "'.", ex);
                    continue;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types == null ? new Type[0] : ex.Types.Where(t => t != null).ToArray();
                    string detail = ex.LoaderExceptions != null && ex.LoaderExceptions.Length > 0 && ex.LoaderExceptions[0] != null
                        ? ex.LoaderExceptions[0].Message
                        : ex.Message;
                    _log.Warn("Some types could not be inspected in '" + dllPath + "': " + detail);
                }
                catch (Exception ex)
                {
                    _log.Error("Could not inspect resource assembly '" + dllPath + "'.", ex);
                    continue;
                }

                Type[] resourceTypes = types.Where(IsResourceType).OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();
                for (int t = 0; t < resourceTypes.Length; t++)
                {
                    result.Add(new Candidate
                    {
                        Type = resourceTypes[t],
                        AssemblyPath = dllPath,
                        ResourceDirectory = resourceDirectory
                    });
                }
            }
            return result;
        }

        private static bool IsResourceType(Type type)
        {
            return type != null
                && typeof(IEcoResource).IsAssignableFrom(type)
                && type.IsClass
                && !type.IsAbstract
                && !type.ContainsGenericParameters
                && type.GetConstructor(Type.EmptyTypes) != null;
        }

        private bool LoadResource(IEcoResource resource, string resourceDirectory, string assemblyPath)
        {
            string name;
            Version version;
            try
            {
                name = resource.ResourceName;
                version = resource.Version;
            }
            catch (Exception ex)
            {
                _log.Error("A resource failed while reading its ResourceName/Version; skipped.", ex);
                return false;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                _log.Error("A resource returned an empty ResourceName; skipped.");
                return false;
            }
            name = name.Trim();
            if (version == null) version = new Version(0, 0);

            lock (_sync)
            {
                for (int i = 0; i < _active.Count; i++)
                {
                    if (string.Equals(_active[i].ResourceName, name, StringComparison.OrdinalIgnoreCase))
                    {
                        _log.Error("Duplicate resource name '" + name + "'; the second instance was skipped.");
                        return false;
                    }
                }
            }

            ResourceConfig config;
            try
            {
                config = _configs.Register(name, resourceDirectory);
            }
            catch (Exception ex)
            {
                _log.Error("Could not prepare the configuration for resource '" + name + "'.", ex);
                return false;
            }

            ResourceContext context = new ResourceContext(this, name, resourceDirectory, _dataDirectory, config, _events, _database, _globalConfig, _logManager, _profileProvider);
            Stopwatch stopwatch = Stopwatch.StartNew();
            try
            {
                resource.OnLoad(context);
            }
            catch (Exception ex)
            {
                _log.Error("Resource '" + name + "' failed in OnLoad and was not loaded.", ex);
                SafeDisposeContext(context);
                try { _configs.Unregister(name); }
                catch { }
                return false;
            }
            stopwatch.Stop();

            ResourceInfo info = new ResourceInfo(name, version, assemblyPath, DateTimeOffset.UtcNow);
            ResourceEntry entry = new ResourceEntry
            {
                Resource = resource,
                Context = context,
                Info = info,
                IsActive = true,
                ResourceDirectory = resourceDirectory,
                AssemblyPath = assemblyPath,
                DatabaseId = RecordLoad(name, version, assemblyPath)
            };

            lock (_sync)
            {
                _active.Add(entry);
            }

            _log.Info("Loaded resource '" + name + "' v" + version + " in " + stopwatch.ElapsedMilliseconds + " ms.");
            PublishEvent(new ResourceLoadedEvent(name, version, assemblyPath) { Source = "EcoCore" });
            return true;
        }

        /// <summary>Calls OnTick on every active resource. Exceptions are isolated per resource.</summary>
        public void Tick()
        {
            ResourceEntry[] snapshot;
            lock (_sync)
            {
                if (_active.Count == 0) return;
                snapshot = _active.ToArray();
            }

            List<ResourceEntry> toDisable = null;
            for (int i = 0; i < snapshot.Length; i++)
            {
                ResourceEntry entry = snapshot[i];
                if (!entry.IsActive) continue;
                if (entry.SkipNextTick)
                {
                    entry.SkipNextTick = false;
                    continue;
                }

                long tickStart = Stopwatch.GetTimestamp();
                try
                {
                    entry.Resource.OnTick();
                    entry.ConsecutiveErrors = 0;
                }
                catch (Exception ex)
                {
                    entry.ConsecutiveErrors++;
                    entry.TickErrors++;
                    _log.Error("Resource '" + entry.ResourceName + "' threw in OnTick (" + entry.ConsecutiveErrors + "/" + _maxConsecutiveErrors + ").", ex);
                    if (entry.ConsecutiveErrors >= _maxConsecutiveErrors)
                    {
                        if (toDisable == null) toDisable = new List<ResourceEntry>();
                        toDisable.Add(entry);
                    }
                }
                finally
                {
                    RecordTick(entry, Stopwatch.GetTimestamp() - tickStart);
                }
            }

            if (toDisable != null)
            {
                for (int i = 0; i < toDisable.Count; i++)
                {
                    Disable(toDisable[i], "Reached " + _maxConsecutiveErrors + " consecutive errors in OnTick.");
                }
            }
        }

        private void RecordTick(ResourceEntry entry, long elapsedTimestampTicks)
        {
            double ms = elapsedTimestampTicks * 1000.0 / Stopwatch.Frequency;
            entry.TickCalls++;
            entry.LastTickMs = ms;
            entry.TotalTickMs += ms;
            if (ms > entry.MaxTickMs) entry.MaxTickMs = ms;

            if (ms > _tickBudgetMs)
            {
                entry.OverBudgetCount++;
                entry.ConsecutiveOverBudget++;

                DateTime now = DateTime.UtcNow;
                if ((now - entry.LastBudgetWarningUtc).TotalSeconds >= 5.0)
                {
                    entry.LastBudgetWarningUtc = now;
                    _log.Warn("Resource '" + entry.ResourceName + "' OnTick took " +
                        ms.ToString("0.###", CultureInfo.InvariantCulture) + " ms, above the tick budget of " +
                        _tickBudgetMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms (" + entry.OverBudgetCount + " over-budget tick(s)).");
                }

                if (_degradeSlowResources && entry.ConsecutiveOverBudget >= 2)
                {
                    entry.SkipNextTick = true;
                    entry.ConsecutiveOverBudget = 0;
                }
            }
            else
            {
                entry.ConsecutiveOverBudget = 0;
            }
        }

        /// <summary>Returns a snapshot of the OnTick timing and error statistics per loaded resource (load order).</summary>
        public IReadOnlyList<ResourceStatistics> GetStatistics()
        {
            lock (_sync)
            {
                var result = new List<ResourceStatistics>(_active.Count);
                for (int i = 0; i < _active.Count; i++)
                {
                    ResourceEntry entry = _active[i];
                    double average = entry.TickCalls > 0 ? entry.TotalTickMs / entry.TickCalls : 0d;
                    result.Add(new ResourceStatistics(
                        entry.ResourceName,
                        entry.Info.Version,
                        entry.Info.AssemblyPath,
                        entry.TickCalls,
                        entry.TickErrors,
                        entry.TotalTickMs,
                        average,
                        entry.MaxTickMs,
                        entry.LastTickMs,
                        entry.OverBudgetCount));
                }
                return result;
            }
        }

        /// <summary>
        /// Unloads a loaded resource and creates, loads and subscribes a new instance of the same
        /// type with the same resource directory. Its config.json is read again on load.
        /// </summary>
        public bool ReloadResource(string resourceName, out string message)
        {
            if (string.IsNullOrWhiteSpace(resourceName))
            {
                message = "Indica el nombre del recurso a recargar.";
                return false;
            }
            resourceName = resourceName.Trim();

            ResourceEntry entry = null;
            lock (_sync)
            {
                for (int i = 0; i < _active.Count; i++)
                {
                    if (string.Equals(_active[i].ResourceName, resourceName, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = _active[i];
                        break;
                    }
                }
            }

            if (entry == null)
            {
                message = "El recurso '" + resourceName + "' no está cargado.";
                _log.Warn(message);
                return false;
            }

            IEcoResource replacement;
            try
            {
                replacement = (IEcoResource)Activator.CreateInstance(entry.Resource.GetType());
            }
            catch (Exception ex)
            {
                message = "No se pudo crear una nueva instancia de '" + entry.ResourceName + "': " + ex.Message;
                _log.Error(message, ex);
                return false;
            }

            lock (_sync)
            {
                if (!entry.IsActive)
                {
                    message = "El recurso '" + entry.ResourceName + "' ya no está activo.";
                    return false;
                }
                entry.IsActive = false;
                _active.Remove(entry);
            }

            try { entry.Resource.OnUnload(); }
            catch (Exception ex) { _log.Error("Resource '" + entry.ResourceName + "' threw in OnUnload while reloading.", ex); }

            SafeDisposeContext(entry.Context);
            try { _configs.Unregister(entry.ResourceName); }
            catch { }
            RecordUnload(entry);

            _log.Info("Unloaded resource '" + entry.ResourceName + "' for hot reload.");
            PublishEvent(new ResourceUnloadedEvent(entry.ResourceName) { Source = "EcoCore" });

            bool loaded = LoadResource(replacement, entry.ResourceDirectory, entry.AssemblyPath);
            if (loaded)
            {
                message = "Recurso '" + entry.ResourceName + "' recargado en caliente.";
                _log.Info("Resource '" + entry.ResourceName + "' reloaded.");
                return true;
            }

            message = "No se pudo recargar el recurso '" + entry.ResourceName + "'. Revisa ecocore.log.";
            return false;
        }

        private void Disable(ResourceEntry entry, string reason)
        {
            lock (_sync)
            {
                if (!entry.IsActive) return;
                entry.IsActive = false;
                _active.Remove(entry);
            }

            try { entry.Resource.OnUnload(); }
            catch (Exception ex) { _log.Error("Resource '" + entry.ResourceName + "' threw in OnUnload while being disabled.", ex); }

            SafeDisposeContext(entry.Context);
            try { _configs.Unregister(entry.ResourceName); }
            catch { }
            RecordUnload(entry);

            _log.Error("Resource '" + entry.ResourceName + "' was disabled: " + reason);
            PublishEvent(new ResourceDisabledEvent(entry.ResourceName, reason) { Source = "EcoCore" });

            Action<string> handler = ResourceDisabled;
            if (handler != null)
            {
                try { handler("Resource '" + entry.ResourceName + "' was disabled after repeated errors. Check ecocore.log."); }
                catch { }
            }
        }

        /// <summary>Unloads all resources in reverse load order. Safe to call more than once.</summary>
        public void UnloadAll()
        {
            ResourceEntry[] snapshot;
            lock (_sync)
            {
                if (_active.Count == 0) return;
                snapshot = _active.AsEnumerable().Reverse().ToArray();
                _active.Clear();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                ResourceEntry entry = snapshot[i];
                entry.IsActive = false;

                try { entry.Resource.OnUnload(); }
                catch (Exception ex) { _log.Error("Resource '" + entry.ResourceName + "' threw in OnUnload.", ex); }

                SafeDisposeContext(entry.Context);
                try { _configs.Unregister(entry.ResourceName); }
                catch { }
                RecordUnload(entry);

                _log.Info("Unloaded resource '" + entry.ResourceName + "'.");
                PublishEvent(new ResourceUnloadedEvent(entry.ResourceName) { Source = "EcoCore" });
            }
        }

        private void SafeDisposeContext(ResourceContext context)
        {
            try { context.Dispose(); }
            catch (Exception ex) { _log.Error("Failed to release resource subscriptions.", ex); }
        }

        private long? RecordLoad(string name, Version version, string assemblyPath)
        {
            try
            {
                using (IEcoTransaction transaction = _database.BeginTransaction())
                {
                    transaction.Execute(
                        "INSERT INTO eco_resources (resource_name, version, assembly_path, loaded_at_utc) VALUES (@name, @version, @assemblyPath, @loadedAtUtc)",
                        EcoParams.From(new { name = name, version = version.ToString(), assemblyPath = assemblyPath ?? string.Empty, loadedAtUtc = DateTimeOffset.UtcNow }));
                    long id = transaction.Scalar<long>("SELECT last_insert_rowid()");
                    transaction.Commit();
                    return id;
                }
            }
            catch (Exception ex)
            {
                _log.Warn("Could not record the load of resource '" + name + "' in eco_resources: " + ex.Message);
                return null;
            }
        }

        private void RecordUnload(ResourceEntry entry)
        {
            if (entry.DatabaseId == null) return;
            try
            {
                _database.Execute(
                    "UPDATE eco_resources SET unloaded_at_utc = @now WHERE id = @id",
                    EcoParams.From(new { now = DateTimeOffset.UtcNow, id = entry.DatabaseId.Value }));
            }
            catch (Exception ex)
            {
                _log.Warn("Could not record the unload of resource '" + entry.ResourceName + "' in eco_resources: " + ex.Message);
            }
        }

        private void PublishEvent<TEvent>(TEvent evt) where TEvent : IEcoEvent
        {
            try { _events.Publish(evt); }
            catch (Exception ex) { _log.Error("Could not publish event '" + evt.EventName + "'.", ex); }
        }

        public IReadOnlyList<ResourceInfo> Loaded
        {
            get
            {
                lock (_sync)
                {
                    return _active.Select(e => e.Info).ToList();
                }
            }
        }

        public bool IsLoaded(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName)) return false;
            lock (_sync)
            {
                for (int i = 0; i < _active.Count; i++)
                {
                    if (string.Equals(_active[i].ResourceName, resourceName, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
        }

        public ResourceInfo Get(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName)) return null;
            lock (_sync)
            {
                for (int i = 0; i < _active.Count; i++)
                {
                    if (string.Equals(_active[i].ResourceName, resourceName, StringComparison.OrdinalIgnoreCase)) return _active[i].Info;
                }
                return null;
            }
        }
    }
}
