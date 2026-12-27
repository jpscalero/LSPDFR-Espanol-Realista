using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoComms
{
    /// <summary>
    /// Radio communications resource: resolves coherent phrases from the es_ES voice bank (manifest + WAVs),
    /// rotates with LRU=8, applies per (incident, service) cooldown and falls back to Piper TTS on a worker thread.
    /// Config: enabled, voiceBankPath, manifestFile, dynamicTtsEnabled, pythonExe, modelsDir, cacheDir,
    /// avoidOverlap, cooldownSeconds, pttClick, ttsModel, ttsSpeaker.
    /// </summary>
    public sealed class EcoCommsResource : IEcoResource
    {
        private sealed class BankEntry
        {
            public string File;
            public string Service;
            public string Intent;
            public string SpeakerId;
            public string Gender;
            public string Engine;
            public int DurationMs;
        }

        private sealed class DynamicRequest
        {
            public string Id;
            public string Path;
            public string Bus;
            public bool PttClick;
            public int Generation;
        }

        private readonly object _sync = new object();
        private readonly List<BankEntry> _entries = new List<BankEntry>();
        private readonly Dictionary<string, Queue<string>> _recent = new Dictionary<string, Queue<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _cooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentQueue<DynamicRequest> _ready = new ConcurrentQueue<DynamicRequest>();
        private readonly EcoCommsDirector _director = new EcoCommsDirector();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _bankPath = string.Empty;
        private string _manifestFile = "voices_manifest.json";
        private bool _dynamicTtsEnabled;
        private string _pythonExe = "python";
        private string _modelsDir = string.Empty;
        private string _cacheDir = string.Empty;
        private bool _avoidOverlap;
        private double _cooldownSeconds = 3d;
        private bool _pttClick = true;
        private string _ttsModel = "es_ES-sharvard-medium";
        private int _ttsSpeaker;
        private CommsPiperClient _piper;
        private bool _ambulanceEnRoute;
        private volatile bool _unloaded;
        private int _generation;
        private int _rotation;

        public string ResourceName { get { return "EcoComms"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public int BankEntryCount { get { lock (_sync) return _entries.Count; } }
        public int DynamicPendingCount { get { return _ready.Count; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            _unloaded = false;
            ApplyConfig();
            LoadManifest();
            _config.Reloaded += OnConfigReloaded;
            _subscriptions.Add(core.Events.Subscribe<EmergencyDispatchEvent>(OnDispatchEvent));
            _subscriptions.Add(core.Events.Subscribe<EmergencyRadioEvent>(OnRadioEvent));
            _subscriptions.Add(core.Events.Subscribe<TrafficStopStartedEvent>(OnTrafficStopStarted));
            _subscriptions.Add(core.Events.Subscribe<RightsReadEvent>(OnRightsRead));
            ApplyAudioFlags();
            core.Log.Info("EcoComms ready (" + _entries.Count + " entradas de banco, dynamicTts=" + _dynamicTtsEnabled + ").");
        }

        public void OnUnload()
        {
            _unloaded = true;
            Interlocked.Increment(ref _generation);
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            for (int i = 0; i < _subscriptions.Count; i++) { try { _subscriptions[i].Dispose(); } catch { } }
            _subscriptions.Clear();
            IEcoAudioBridge audio = LspdfrBridge.Audio;
            if (audio != null)
            {
                try { audio.SetPushToTalk(false); } catch { }
                try { audio.SetAvoidOverlap(false); } catch { }
            }
            DynamicRequest ignored;
            while (_ready.TryDequeue(out ignored)) { }
            lock (_sync) { _recent.Clear(); _cooldown.Clear(); _ambulanceEnRoute = false; }
        }

        public void OnTick()
        {
            if (!_enabled || _unloaded) return;
            try
            {
                DynamicRequest item;
                int guard = 0;
                while (guard++ < 4 && _ready.TryDequeue(out item))
                {
                    if (item.Generation != Volatile.Read(ref _generation)) continue;
                    IEcoAudioBridge audio = LspdfrBridge.Audio;
                    if (audio == null) continue;
                    audio.PlayCue(item.Id, item.Path, item.Bus == "Critical" ? EcoAudioBus.Critical : EcoAudioBus.Dispatch, 8000, 2500, item.PttClick);
                }
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms tick: " + ex.Message); }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) { ApplyConfig(); LoadManifest(); ApplyAudioFlags(); }
        }

        private string ResolveDataPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return Path.IsPathRooted(value) ? value : Path.GetFullPath(Path.Combine(_core.DataDirectory, value));
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _bankPath = ResolveDataPath(_config.GetString("voiceBankPath", Path.Combine("audio", "voices_es_es")));
            _manifestFile = _config.GetString("manifestFile", "voices_manifest.json");
            _dynamicTtsEnabled = _config.GetBool("dynamicTtsEnabled", false);
            _pythonExe = _config.GetString("pythonExe", "python");
            _modelsDir = ResolveDataPath(_config.GetString("modelsDir", string.Empty));
            _cacheDir = ResolveDataPath(_config.GetString("cacheDir", Path.Combine("cache", "tts")));
            _avoidOverlap = _config.GetBool("avoidOverlap", false);
            _cooldownSeconds = _config.GetDouble("cooldownSeconds", 3d, 0d, 120d);
            _pttClick = _config.GetBool("pttClick", true);
            _ttsModel = _config.GetString("ttsModel", "es_ES-sharvard-medium");
            _ttsSpeaker = _config.GetInt("ttsSpeaker", 0, 0, 10);
            _piper = new CommsPiperClient(_modelsDir, _cacheDir, _pythonExe, 12000);
        }

        private void ApplyAudioFlags()
        {
            IEcoAudioBridge audio = LspdfrBridge.Audio;
            if (audio == null) return;
            try { audio.SetAvoidOverlap(_avoidOverlap); } catch { }
        }

        public void LoadManifest()
        {
            lock (_sync)
            {
                _entries.Clear();
                try
                {
                    string manifestPath = Path.IsPathRooted(_manifestFile) ? _manifestFile : Path.Combine(_bankPath, _manifestFile);
                    if (!File.Exists(manifestPath))
                    {
                        if (_core != null) _core.Log.Warn("EcoComms: no existe manifiesto de voces (" + manifestPath + ").");
                        return;
                    }
                    object parsed;
                    if (!EcoJson.TryParse(File.ReadAllText(manifestPath), out parsed))
                    {
                        if (_core != null) _core.Log.Warn("EcoComms: manifiesto de voces no válido.");
                        return;
                    }
                    Dictionary<string, object> root = EcoJson.AsObject(parsed);
                    object entriesValue;
                    if (!root.TryGetValue("entries", out entriesValue)) return;
                    foreach (object raw in EcoJson.AsArray(entriesValue))
                    {
                        Dictionary<string, object> obj = EcoJson.AsObject(raw);
                        BankEntry entry = new BankEntry
                        {
                            File = EcoJson.GetString(obj, "file", string.Empty),
                            Service = EcoJson.GetString(obj, "service", string.Empty).ToLowerInvariant(),
                            Intent = EcoJson.GetString(obj, "intent", string.Empty),
                            SpeakerId = EcoJson.GetString(obj, "speaker_id", string.Empty),
                            Gender = EcoJson.GetString(obj, "gender", string.Empty),
                            Engine = EcoJson.GetString(obj, "engine", string.Empty),
                            DurationMs = (int)EcoJson.GetDouble(obj, "duration_ms", 1500d)
                        };
                        if (!string.IsNullOrWhiteSpace(entry.File) && !string.IsNullOrWhiteSpace(entry.Service)) _entries.Add(entry);
                    }
                }
                catch (Exception ex)
                {
                    if (_core != null) _core.Log.Warn("EcoComms: error cargando manifiesto: " + ex.Message);
                }
            }
        }

        private static string ActionForState(EmergencyService service, EmergencyState state, bool pedIsDead)
        {
            switch (state)
            {
                case EmergencyState.Dispatched: return "dispatch";
                case EmergencyState.EnRoute: return "enroute";
                case EmergencyState.Arrived: return "arrive";
                case EmergencyState.Working:
                    if (service == EmergencyService.Forensics) return pedIsDead ? "forensics" : "working";
                    if (service == EmergencyService.Ems) return pedIsDead ? "deceased" : "triage";
                    if (service == EmergencyService.Fire) return "fire";
                    if (service == EmergencyService.Tow) return "heavy";
                    return "working";
                case EmergencyState.Departing: return "clear";
                case EmergencyState.Completed: return "clear";
                case EmergencyState.Failed: return pedIsDead ? string.Empty : string.Empty;
                default: return string.Empty;
            }
        }

        private void OnDispatchEvent(EmergencyDispatchEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try
            {
                string service = evt.Service.ToString().ToLowerInvariant();
                bool dead = evt.PedIsDead;
                if (service == "ems")
                {
                    if (evt.State == EmergencyState.Dispatched || evt.State == EmergencyState.EnRoute) _ambulanceEnRoute = true;
                    else if (evt.State == EmergencyState.Completed || evt.State == EmergencyState.Failed) _ambulanceEnRoute = false;
                }
                string action = ActionForState(evt.Service, evt.State, dead);
                if (string.IsNullOrEmpty(action)) return;
                string detail = evt.Detail ?? string.Empty;
                bool multiple = detail.IndexOf("multi", StringComparison.OrdinalIgnoreCase) >= 0 || detail.IndexOf("varias", StringComparison.OrdinalIgnoreCase) >= 0;
                CommsContext ctx = new CommsContext
                {
                    DistanceMeters = evt.DistanceMeters,
                    PedIsDead = dead,
                    HasAmbulanceEnRoute = _ambulanceEnRoute,
                    MultipleCasualties = multiple
                };
                string phrase = _director.Compose(service, (int)Math.Min(int.MaxValue, evt.IncidentId), action, detail, ctx);
                if (string.IsNullOrEmpty(phrase)) return;
                // Central/services always use Dispatch (with optional PTT click); panic is handled in OnRadioEvent.
                Speak(service, evt.IncidentId, action, phrase, evt.Position, false, false, "Dispatch");
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms dispatch event: " + ex.Message); }
        }

        private void OnRadioEvent(EmergencyRadioEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try
            {
                string service = (evt.Service ?? "police").ToLowerInvariant();
                string action = string.IsNullOrWhiteSpace(evt.Action) ? "dispatch" : evt.Action.Trim();
                bool panic = evt.Panic || string.Equals(action, "panic", StringComparison.OrdinalIgnoreCase) || string.Equals(action, "10-99", StringComparison.OrdinalIgnoreCase);
                if (panic) action = "panic";
                if (string.Equals(action, "background", StringComparison.OrdinalIgnoreCase)) action = "background";
                CommsContext ctx = new CommsContext
                {
                    DistanceMeters = evt.DistanceMeters,
                    PedIsDead = evt.PedIsDead,
                    HasAmbulanceEnRoute = evt.HasAmbulanceEnRoute || _ambulanceEnRoute,
                    MultipleCasualties = evt.MultipleCasualties
                };
                string phrase;
                if (action == "panic" || action == "background")
                {
                    // Panic/background are radio cues: coherence only forbids dead/forensics claims, handled by bank filter.
                    if (ctx.PedIsDead == false && (action == "deceased" || action == "forensics")) return;
                    phrase = "Panic " + service + " " + action;
                }
                else
                {
                    if (!EcoCommsDirector.IsCoherent(action, ctx)) return;
                    phrase = _director.Compose(service, (int)Math.Min(int.MaxValue, evt.IncidentId), action, string.Empty, ctx);
                    if (string.IsNullOrEmpty(phrase)) return;
                }
                string bus = action == "panic" ? "Critical" : action == "background" ? "Ambient" : "Dispatch";
                bool scene3D = (service == "scene" || service == "civilian" || service == "npc") && evt.HasPosition;
                Speak(service, evt.IncidentId, action, phrase, evt.Position, panic, scene3D, scene3D ? "Scene3D" : bus);
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms radio event: " + ex.Message); }
        }

        private void OnTrafficStopStarted(TrafficStopStartedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            PlayRadioPhrase("police", "trafficStop");
        }

        private void OnRightsRead(RightsReadEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            PlayRadioPhrase("police", "rights");
        }

        private void PlayRadioPhrase(string service, string action)
        {
            try
            {
                CommsContext ctx = new CommsContext();
                if (!EcoCommsDirector.IsCoherent(action, ctx)) return;
                string phrase = _director.Compose(service, 0, action, string.Empty, ctx);
                if (string.IsNullOrEmpty(phrase)) return;
                Speak(service, 0, action, phrase, new EcoVector3(), false, false, "Dispatch");
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms radio phrase: " + ex.Message); }
        }

        private void Speak(string service, long incidentId, string action, string phrase, EcoVector3 position, bool hasPosition, bool scene3D, string busName)
        {
            DateTime now = DateTime.UtcNow;
            string cooldownKey = incidentId.ToString(CultureInfo.InvariantCulture) + "|" + service + "|" + action;
            string lruKey = service + "|" + action;
            BankEntry chosen = null;
            lock (_sync)
            {
                DateTime last;
                if (_cooldownSeconds > 0d && _cooldown.TryGetValue(cooldownKey, out last) && (now - last).TotalSeconds < _cooldownSeconds) return;
                _cooldown[cooldownKey] = now;
                if (_cooldown.Count > 512) _cooldown.Clear();
                Queue<string> recent;
                if (!_recent.TryGetValue(lruKey, out recent)) { recent = new Queue<string>(); _recent[lruKey] = recent; }
                List<BankEntry> candidates = new List<BankEntry>();
                for (int i = 0; i < _entries.Count; i++)
                {
                    BankEntry e = _entries[i];
                    if (string.Equals(e.Service, service, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Intent, action, StringComparison.OrdinalIgnoreCase))
                        candidates.Add(e);
                }
                // Panic / 10-99 uses the closest urgent police intent from the bank (Critical bus); scene/NPC voices reuse
                // the intent phrase from any service; forensics falls back to "working".
                if (candidates.Count == 0 && string.Equals(action, "panic", StringComparison.OrdinalIgnoreCase))
                {
                    string[] urgent = new[] { "pursuit", "dispatch", "heavy", "trafficStop", "fire" };
                    for (int u = 0; u < urgent.Length && candidates.Count == 0; u++)
                        for (int i = 0; i < _entries.Count && candidates.Count == 0; i++)
                            if (string.Equals(_entries[i].Service, service, StringComparison.OrdinalIgnoreCase) && string.Equals(_entries[i].Intent, urgent[u], StringComparison.OrdinalIgnoreCase))
                                candidates.Add(_entries[i]);
                }
                if (candidates.Count == 0 && (service == "scene" || service == "civilian" || service == "npc"))
                {
                    for (int i = 0; i < _entries.Count && candidates.Count == 0; i++)
                        if (string.Equals(_entries[i].Intent, action, StringComparison.OrdinalIgnoreCase))
                            candidates.Add(_entries[i]);
                }
                // For forensics Working, fall back to "working" bank phrases if no "forensics" intent exists for that service.
                if (candidates.Count == 0 && string.Equals(action, "forensics", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < _entries.Count; i++)
                        if (string.Equals(_entries[i].Service, service, StringComparison.OrdinalIgnoreCase) && string.Equals(_entries[i].Intent, "working", StringComparison.OrdinalIgnoreCase))
                            candidates.Add(_entries[i]);
                }
                if (candidates.Count > 0)
                {
                    int start = _rotation++ % candidates.Count;
                    for (int attempt = 0; attempt < candidates.Count && chosen == null; attempt++)
                    {
                        BankEntry c = candidates[(start + attempt) % candidates.Count];
                        if (!recent.Contains(c.File)) chosen = c;
                    }
                    if (chosen == null) chosen = candidates[start];
                    recent.Enqueue(chosen.File);
                    while (recent.Count > EcoCommsDirector.LruSize) recent.Dequeue();
                }
            }
            IEcoAudioBridge audio = LspdfrBridge.Audio;
            if (chosen != null)
            {
                if (audio == null) return;
                string path = Path.Combine(_bankPath, chosen.File);
                if (!File.Exists(path)) { if (_core != null) _core.Log.Warn("EcoComms: falta WAV " + path); return; }
                if (_core != null) _core.Log.Info("EcoComms: " + service + "/" + action + " -> " + chosen.File + " [" + busName + "]");
                string id = Path.GetFileNameWithoutExtension(chosen.File);
                int duration = Math.Max(200, chosen.DurationMs);
                if (string.Equals(busName, "Scene3D", StringComparison.OrdinalIgnoreCase))
                    audio.PlayCue3D(id, path, position, 45f, 8000, duration);
                else if (string.Equals(busName, "Critical", StringComparison.OrdinalIgnoreCase))
                    audio.PlayCue(id, path, EcoAudioBus.Critical, 8000, duration, false);
                else if (string.Equals(busName, "Ambient", StringComparison.OrdinalIgnoreCase))
                    audio.PlayCue(id, path, EcoAudioBus.Ambient, 8000, duration, false);
                else
                    audio.PlayCue(id, path, EcoAudioBus.Dispatch, 8000, duration, _pttClick);
                return;
            }
            if (!_dynamicTtsEnabled || _piper == null) return;
            DynamicRequest req = new DynamicRequest { Id = "tts_" + Guid.NewGuid().ToString("N"), Bus = string.Equals(busName, "Critical", StringComparison.OrdinalIgnoreCase) ? "Critical" : "Dispatch", PttClick = _pttClick };
            int generation = Volatile.Read(ref _generation);
            string text = phrase;
            string model = _ttsModel;
            int speaker = _ttsSpeaker;
            RequestDynamic(req, text, model, speaker, generation);
        }

        private void RequestDynamic(DynamicRequest req, string text, string model, int speaker, int generation)
        {
            CommsPiperClient piper = _piper;
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    if (_unloaded || generation != Volatile.Read(ref _generation)) return;
                    string error;
                    string wav = piper.Synthesize(text, model, speaker, 1.0, out error);
                    if (string.IsNullOrEmpty(wav))
                    {
                        if (_core != null) _core.Log.Warn("EcoComms TTS fallback: " + (error ?? "sin audio") + " (texto: " + text + ")");
                        return;
                    }
                    if (_unloaded || generation != Volatile.Read(ref _generation)) return;
                    if (_core != null) _core.Log.Info("EcoComms: TTS dinámico listo (" + req.Id + ").");
                    req.Path = wav; req.Generation = generation;
                    _ready.Enqueue(req);
                }
                catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms TTS: " + ex.Message); }
            });
        }
    }
}
