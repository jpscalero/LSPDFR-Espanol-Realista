using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
            public string ResolvedPath;
            public string Service;
            public string Intent;
            public string SpeakerId;
            public string Gender;
            public string Engine;
            public string DspProfile;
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

        private sealed class AmbientClipMeta
        {
            public string FilePath;
            public string Text;
            public string Service;
            public string SpeakerId;
            public string DspProfile;
            public int DurationMs;
        }

        private readonly object _sync = new object();
        private readonly List<BankEntry> _entries = new List<BankEntry>();
        private readonly Dictionary<string, Queue<string>> _recent = new Dictionary<string, Queue<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _cooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentQueue<DynamicRequest> _ready = new ConcurrentQueue<DynamicRequest>();
        private readonly EcoCommsDirector _director = new EcoCommsDirector();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private EcoDialogueRunner _dialogueRunner;
        private RealtimeRadioDialogueEngine _realtime;
        private string _legacyBankPath = string.Empty;
        private string _dialogueLocale = "es_es";
        private bool _bankManifestExists;
        private int _dialogueIncidentSeq;
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _bankPath = string.Empty;
        private string _manifestFile = "voices_manifest.json";
        private bool _dynamicTtsEnabled = true;
        private bool _realtimeEnabled = true;
        private bool _realtimeReplyToAmbient = true;
        private bool _realtimeReplyToStatus = true;
        private int _realtimeMaxDurationSeconds = 180;
        private int _realtimeMaxTurns = 8;
        private bool _realtimeLlmEnabled = true;
        private string _llmEndpoint = string.Empty;
        private string _llmModel = string.Empty;
        private string _llmApiFormat = "openai";
        private int _llmTimeoutMs = 4000;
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
        private int _ambientCycle;
        private int _ambientDialogueIdx;
        private readonly AmbientRadioChatter _ambient = new AmbientRadioChatter(413);
        private readonly Dictionary<string, string> _ambientProfiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AmbientClipMeta> _ambientMeta = new Dictionary<string, AmbientClipMeta>(StringComparer.OrdinalIgnoreCase);
        private readonly EcoSpeechStitcher _stitcher = new EcoSpeechStitcher();
        private readonly Dictionary<string, DateTime> _speechCooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private bool _onDuty;
        private DateTime _nextAmbient;
        private DateTime _nextGreetingUtc = DateTime.MinValue;
        private readonly HashSet<long> _enRouteIncidents = new HashSet<long>();
        private bool _ambienceBed;
        private DateTime _nextEnvUtc = DateTime.MinValue;
        private string _lastKnownPlate = string.Empty;
        private string _lastKnownCallout = string.Empty;
        private double _lastRadarSpeed;
        private double _lastRadarLimit;
        private DateTime _followupDueUtc = DateTime.MinValue;
        private string _followupTopic = string.Empty;
        private DateTime _lastAutoFollowupUtc = DateTime.MinValue;

        public CommsPiperClient PiperClient { get { return _piper; } }
        public RealtimeRadioDialogueEngine RealtimeEngine { get { return _realtime; } }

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
            EnsureSchema();
            ApplyConfig();
            _nextEnvUtc = DateTime.UtcNow.AddMilliseconds(500d);
            LoadManifest();
            EnsureBankFallback();
            InitDialogueRunner();
            LoadRadioV4();
            _config.Reloaded += OnConfigReloaded;
            _subscriptions.Add(core.Events.Subscribe<EmergencyDispatchEvent>(OnDispatchEvent));
            _subscriptions.Add(core.Events.Subscribe<EmergencyRadioEvent>(OnRadioEvent));
            _subscriptions.Add(core.Events.Subscribe<TrafficStopStartedEvent>(OnTrafficStopStarted));
            _subscriptions.Add(core.Events.Subscribe<RightsReadEvent>(OnRightsRead));
            _subscriptions.Add(core.Events.Subscribe<EmergencyDialogueEvent>(OnDialogueEvent));
            _subscriptions.Add(core.Events.Subscribe<CalloutStartedEvent>(OnCalloutStarted));
            _subscriptions.Add(core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted));
            _subscriptions.Add(core.Events.Subscribe<SobrietyTestCompletedEvent>(OnSobrietyCompleted));
            _subscriptions.Add(core.Events.Subscribe<EvidenceCollectedEvent>(OnEvidenceCollected));
            _subscriptions.Add(core.Events.Subscribe<AlprAlertEvent>(OnAlprAlert));
            _subscriptions.Add(core.Events.Subscribe<RadarSpeedLockedEvent>(OnRadarLocked));
            _subscriptions.Add(core.Events.Subscribe<PlateQueriedEvent>(OnPlateQueried));
            _subscriptions.Add(core.Events.Subscribe<UseOfForceEvent>(OnUseOfForce));
            _subscriptions.Add(core.Events.Subscribe<PlayerOnDutyChangedEvent>(OnDutyChanged));
            _subscriptions.Add(core.Events.Subscribe<UnitStatusChangedEvent>(OnUnitStatusChanged));
            _subscriptions.Add(core.Events.Subscribe<StationInteractionEvent>(OnStationInteraction));
            _subscriptions.Add(core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand));
            ApplyAudioFlags();
            core.Log.Info("EcoComms ready (" + _entries.Count + " entradas de banco, dynamicTts=" + _dynamicTtsEnabled + ", dialogos=" + (_dialogueRunner != null && _dialogueRunner.BankAvailable ? _dialogueRunner.LoadedDialogueCount + " matrices" : "no") + ").");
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
            if (_dialogueRunner != null) { try { _dialogueRunner.StopAll(); } catch { } }
            if (_realtime != null) { try { _realtime.Dispose(); } catch { } }
            if (_piper != null) { try { _piper.Dispose(); } catch { } }
            DynamicRequest ignored;
            while (_ready.TryDequeue(out ignored)) { }
            lock (_sync) { _recent.Clear(); _cooldown.Clear(); _ambulanceEnRoute = false; _followupTopic = string.Empty; }
        }

        public void OnTick()
        {
            if (!_enabled || _unloaded) return;
            try
            {
                DateTime now = DateTime.UtcNow;
                DynamicRequest item;
                int guard = 0;
                while (guard++ < 4 && _ready.TryDequeue(out item))
                {
                    if (item.Generation != Volatile.Read(ref _generation)) continue;
                    IEcoAudioBridge audio = LspdfrBridge.Audio;
                    if (audio == null) continue;
                    audio.PlayCue(item.Id, item.Path, item.Bus == "Critical" ? EcoAudioBus.Critical : EcoAudioBus.Dispatch, 8000, 2500, item.PttClick);
                }
                if (now >= _nextEnvUtc)
                {
                    _nextEnvUtc = now.AddSeconds(2d);
                    IEcoRadioEnvironment environment = LspdfrBridge.Audio as IEcoRadioEnvironment;
                    if (environment != null) environment.SetRadioEnvironment(_ambienceBed, _enRouteIncidents.Count > 0);
                }
                EcoDialogueRunner runner = _dialogueRunner;
                if (runner != null) runner.Tick(now);
                RealtimeRadioDialogueEngine rt = _realtime;
                if (rt != null) rt.Tick(now);
                if (!string.IsNullOrEmpty(_followupTopic) && now >= _followupDueUtc)
                {
                    string topic = _followupTopic;
                    _followupTopic = string.Empty;
                    if (_realtimeEnabled && rt != null && !rt.IsActive && !IsBusyOnChannel())
                        StartRealtimeTopic(topic, string.Empty);
                }
                if (now >= _nextAmbient)
                {
                    _nextAmbient = now.AddSeconds(1);
                    bool paused = LspdfrBridge.Game == null || LspdfrBridge.Game.IsPaused || LspdfrBridge.Game.IsLoading;
                    IEcoAudioBridge audio = LspdfrBridge.Audio;
                    string clip = _ambient.Tick(now, _onDuty, paused, audio);
                    if (clip != null) HandleAmbientSelection(clip, now, audio);
                }
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms tick: " + ex.Message); }
        }

        private void HandleAmbientSelection(string clip, DateTime now, IEcoAudioBridge audio)
        {
            RealtimeRadioDialogueEngine rt = _realtime;
            EcoDialogueRunner runner = _dialogueRunner;
            if ((rt != null && rt.IsActive) || (runner != null && runner.IsPlaying)) return;

            // Alternate between full multi-turn cloned dialogues and contextual real-time reply chains so nobody talks alone.
            if (_realtimeEnabled && runner != null && runner.BankAvailable && (_ambientCycle++ % 2 == 0))
            {
                if (TryStartAmbientBankDialogue(runner)) return;
            }

            AmbientClipMeta meta;
            _ambientMeta.TryGetValue(clip, out meta);
            if (_realtimeEnabled && _realtimeReplyToAmbient && rt != null && meta != null && !string.IsNullOrWhiteSpace(meta.Text))
            {
                RadioSceneContext ctx = BuildSceneContext("ambient_reply", string.Empty);
                ctx.AmbientOpenerText = meta.Text;
                ctx.AmbientOpenerService = meta.Service;
                long sid = rt.StartConversation(
                    ctx,
                    new[] { "partner", "central", "partner" },
                    meta.FilePath, meta.DurationMs, meta.DspProfile, meta.Service);
                if (sid > 0)
                {
                    if (_core != null)
                        _core.Log.Info("EcoComms [Ambience 2-Way #" + sid + "]: " + Path.GetFileName(clip) + " -> respuesta en tiempo real.");
                    return;
                }
            }

            IEcoSequenceAudioBridge sequence = audio as IEcoSequenceAudioBridge;
            if (sequence != null)
            {
                string profile;
                if (!_ambientProfiles.TryGetValue(clip, out profile) || string.IsNullOrWhiteSpace(profile))
                    profile = "police_vhf";
                if (_core != null)
                    _core.Log.Info("EcoComms [Ambience]: " + Path.GetFileName(clip) + " [" + profile + "]");
                sequence.PlaySequence("ambient_" + now.Ticks, new[] { clip }, EcoAudioBus.Ambient, 6000, 4000, profile, _ambient.Volume, 0);
            }
        }

        private static readonly string[] AmbientBankDialoguePool =
        {
            "pol_traffic_stop_check",
            "gc_traffic_stop_highway",
            "pol_local_disturbance",
            "pol_callout_assign",
            "gc_patrol_assign",
            "pol_plate_bolo_hit",
            "pol_k9_search",
            "pol_fire_urban",
            "ems_cardiac_arrest_desa",
            "tow_heavy_blocked_road"
        };

        private bool TryStartAmbientBankDialogue(EcoDialogueRunner runner)
        {
            for (int attempt = 0; attempt < AmbientBankDialoguePool.Length; attempt++)
            {
                string id = AmbientBankDialoguePool[_ambientDialogueIdx++ % AmbientBankDialoguePool.Length];
                if (runner.HasDialogue(id) && runner.Start(id, NextIncidentId(), false, DateTime.UtcNow))
                    return true;
            }
            return false;
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) { ApplyConfig(); LoadManifest(); EnsureBankFallback(); InitDialogueRunner(); LoadRadioV4(); ApplyAudioFlags(); }
        }

        private void LoadRadioV4()
        {
            _ambient.Enabled = _config.GetBool("ambientChatterEnabled", true);
            _ambient.MinSeconds = _config.GetInt("ambientMinSeconds", 30, 10, 3600);
            _ambient.MaxSeconds = _config.GetInt("ambientMaxSeconds", 85, _ambient.MinSeconds, 3600);
            _ambient.Volume = (float)_config.GetDouble("ambientVolume", .68, 0, 1);
            _ambienceBed = _config.GetBool("ambienceBedEnabled", true);
            _ambientProfiles.Clear();
            _ambientMeta.Clear();
            string root = ResolveDataPath(Path.Combine("audio", "voices_es_es_v4_extra"));
            string dir = Path.Combine(root, "ambient");
            List<string> files = new List<string>();
            try
            {
                string manifest = Path.Combine(dir, "voices_manifest.json");
                object parsed;
                if (File.Exists(manifest) && EcoJson.TryParse(File.ReadAllText(manifest, Encoding.UTF8), out parsed))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(parsed);
                    object entries;
                    if (obj.TryGetValue("entries", out entries))
                        foreach (object raw in EcoJson.AsArray(entries))
                        {
                            Dictionary<string, object> item = EcoJson.AsObject(raw);
                            string name = EcoJson.GetString(item, "file", "");
                            string svc = EcoJson.GetString(item, "service", "").ToLowerInvariant();
                            string spk = EcoJson.GetString(item, "speaker_id", "");
                            string prof = EcoJson.GetString(item, "dsp_profile", "");
                            if (name.Length > 0 && Path.GetFileName(name) == name)
                            {
                                string full = Path.Combine(dir, name);
                                if (File.Exists(full))
                                {
                                    files.Add(full);
                                    string resolvedProf = !string.IsNullOrWhiteSpace(prof) ? prof : AmbientProfileFor(svc, spk, name);
                                    _ambientProfiles[full] = resolvedProf;
                                    _ambientMeta[full] = new AmbientClipMeta
                                    {
                                        FilePath = full,
                                        Text = EcoJson.GetString(item, "text", ""),
                                        Service = svc,
                                        SpeakerId = spk,
                                        DspProfile = resolvedProf,
                                        DurationMs = (int)EcoJson.GetDouble(item, "duration_ms", 2500d)
                                    };
                                }
                            }
                        }
                }
                string v5Dir = ResolveDataPath(Path.Combine("audio", "voices_es_es_v5"));
                string v5Manifest = Path.Combine(v5Dir, "voices_manifest.json");
                object parsedV5;
                if (File.Exists(v5Manifest) && EcoJson.TryParse(File.ReadAllText(v5Manifest, Encoding.UTF8), out parsedV5))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(parsedV5);
                    object entries;
                    if (obj.TryGetValue("entries", out entries))
                        foreach (object raw in EcoJson.AsArray(entries))
                        {
                            Dictionary<string, object> item = EcoJson.AsObject(raw);
                            if (!string.Equals(EcoJson.GetString(item, "intent", ""), "ambient", StringComparison.OrdinalIgnoreCase)) continue;
                            string name = EcoJson.GetString(item, "file", "");
                            string svc = EcoJson.GetString(item, "service", "").ToLowerInvariant();
                            string spk = EcoJson.GetString(item, "speaker_id", "");
                            string prof = EcoJson.GetString(item, "dsp_profile", "");
                            if (name.Length > 0 && Path.GetFileName(name) == name)
                            {
                                string full = Path.Combine(v5Dir, name);
                                if (File.Exists(full))
                                {
                                    files.Add(full);
                                    string resolvedProf = !string.IsNullOrWhiteSpace(prof) ? prof : AmbientProfileFor(svc, spk, name);
                                    _ambientProfiles[full] = resolvedProf;
                                    _ambientMeta[full] = new AmbientClipMeta
                                    {
                                        FilePath = full,
                                        Text = EcoJson.GetString(item, "text", ""),
                                        Service = svc,
                                        SpeakerId = spk,
                                        DspProfile = resolvedProf,
                                        DurationMs = (int)EcoJson.GetDouble(item, "duration_ms", 2500d)
                                    };
                                }
                            }
                        }
                }
                _stitcher.Load(Path.Combine(root, "stitch"));
            }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms v4/v5: " + ex.Message); }
            _ambient.SetFiles(files);
        }

        private static string MapModelToSpeechType(string modelOrType)
        {
            if (string.IsNullOrWhiteSpace(modelOrType)) return string.Empty;
            string m = SearchText(modelOrType);
            if (m == "turismo" || m == "furgoneta" || m == "todoterreno" || m == "moto" || m == "camion") return m;
            if (m.Contains("bike") || m.Contains("moto") || m.Contains("bati") || m.Contains("hakuchou") || m.Contains("sanchez") || m.Contains("pcj") || m.Contains("gcbmw")) return "moto";
            if (m.Contains("van") || m.Contains("rumpo") || m.Contains("speedo") || m.Contains("burrito") || m.Contains("youga") || m.Contains("sprinter") || m.Contains("jumpy") || m.Contains("zafira")) return "furgoneta";
            if (m.Contains("suv") || m.Contains("granger") || m.Contains("cavalcade") || m.Contains("baller") || m.Contains("land") || m.Contains("pathfi") || m.Contains("patriot")) return "todoterreno";
            if (m.Contains("truck") || m.Contains("hauler") || m.Contains("phantom") || m.Contains("benson") || m.Contains("mule") || m.Contains("tow") || m.Contains("flatbed") || m.Contains("firetruk")) return "camion";
            return "turismo";
        }

        private bool SpeakPlate(string plate, string status, string vehicleType = null, string color = null, string zoneOverride = null)
        {
            IEcoSequenceAudioBridge audio = LspdfrBridge.Audio as IEcoSequenceAudioBridge;
            if (audio == null || string.IsNullOrWhiteSpace(plate)) return false;
            DateTime now = DateTime.UtcNow, until;
            string key = plate.Trim().ToUpperInvariant();
            if (_speechCooldown.TryGetValue(key, out until) && now < until) return true;
            IEcoZoneContext zone = LspdfrBridge.Current as IEcoZoneContext;
            string zoneCode = !string.IsNullOrWhiteSpace(zoneOverride) ? zoneOverride.Trim() : (zone != null ? zone.GetPlayerZoneCode() : "");
            string vType = string.IsNullOrWhiteSpace(vehicleType) ? null : MapModelToSpeechType(vehicleType);
            string vColor = string.IsNullOrWhiteSpace(color) ? null : SearchText(color);
            string[] paths = null;
            if (!_stitcher.TryPlate(key, zoneCode, status, vType, vColor, out paths) &&
                !_stitcher.TryPlate(key, zoneCode, status, vType, null, out paths) &&
                !_stitcher.TryPlate(key, zoneCode, status, null, null, out paths) &&
                !_stitcher.TryPlate(key, "", status, null, null, out paths) &&
                !_stitcher.TryPlate(key, "", null, null, null, out paths))
                return false;
            if (!audio.PlaySequence("plate_" + now.Ticks, paths, EcoAudioBus.Dispatch, 6000, 6000, "radio_room", 1f, 20)) return false;
            if (_speechCooldown.Count > 256) _speechCooldown.Clear();
            _speechCooldown[key] = now.AddSeconds(20);
            return true;
        }

        private void OnPlateQueried(PlateQueriedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null || !evt.FoundInRecords) return;
            _lastKnownPlate = evt.Plate ?? _lastKnownPlate;
            string status = SearchText(evt.Status);
            string typeHint = !string.IsNullOrWhiteSpace(evt.VehicleType) ? evt.VehicleType : evt.Model;
            if (status == "stolen" || status == "bolo" || status == "warrant")
                SpeakPlate(evt.Plate, status, typeHint, evt.Color);
            else if (_recentRadar && (DateTime.UtcNow - _radarUtc).TotalSeconds < 30)
                SpeakPlate(evt.Plate, null, typeHint, evt.Color);
            ScheduleAutoFollowup("control");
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
            _legacyBankPath = ResolveDataPath(Path.Combine("audio", "voices_es_es"));
            _dialogueLocale = _config.GetString("dialogueLocale", "es_es");
            _manifestFile = _config.GetString("manifestFile", "voices_manifest.json");
            _dynamicTtsEnabled = _config.GetBool("dynamicTtsEnabled", true);
            _realtimeEnabled = _config.GetBool("realtimeDialogueEnabled", true);
            _realtimeReplyToAmbient = _config.GetBool("realtimeReplyToAmbient", true);
            _realtimeReplyToStatus = _config.GetBool("realtimeReplyToStatus", true);
            _realtimeMaxDurationSeconds = _config.GetInt("realtimeMaxDurationSeconds", 180, 15, 180);
            _realtimeMaxTurns = _config.GetInt("realtimeMaxTurns", 8, 2, 12);
            _realtimeLlmEnabled = _config.GetBool("realtimeLlmEnabled", true);
            _llmEndpoint = _config.GetString("llmEndpoint", string.Empty);
            _llmModel = _config.GetString("llmModel", string.Empty);
            _llmApiFormat = _config.GetString("llmApiFormat", "openai");
            _llmTimeoutMs = _config.GetInt("llmTimeoutMs", 4000, 500, 12000);
            _pythonExe = _config.GetString("pythonExe", "python");
            _modelsDir = ResolveDataPath(_config.GetString("modelsDir", string.Empty));
            _cacheDir = ResolveDataPath(_config.GetString("cacheDir", Path.Combine("cache", "tts")));
            _avoidOverlap = _config.GetBool("avoidOverlap", false);
            _cooldownSeconds = _config.GetDouble("cooldownSeconds", 3d, 0d, 120d);
            _pttClick = _config.GetBool("pttClick", true);
            _ttsModel = _config.GetString("ttsModel", "es_ES-sharvard-medium");
            _ttsSpeaker = _config.GetInt("ttsSpeaker", 0, 0, 10);
            if (_piper != null) { try { _piper.Dispose(); } catch { } }
            _piper = new CommsPiperClient(_modelsDir, _cacheDir, _pythonExe, 12000);
            if (_realtime != null) { try { _realtime.Dispose(); } catch { } }
            RealtimePoliceDialogues brain = new RealtimePoliceDialogues(_realtimeLlmEnabled, _llmEndpoint, _llmModel, _llmApiFormat, _llmTimeoutMs);
            _realtime = new RealtimeRadioDialogueEngine(_core, _piper, brain, _realtimeMaxDurationSeconds, _realtimeMaxTurns);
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
                _bankManifestExists = false;
                string manifestPath = Path.IsPathRooted(_manifestFile) ? _manifestFile : Path.Combine(_bankPath, _manifestFile);
                LoadManifestEntriesFrom(_bankPath, manifestPath, false, false);
                bool hasPrimaryIntents = false;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(_entries[i].Intent)) { hasPrimaryIntents = true; break; }
                }
                string bankName = Path.GetFileName(_bankPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? string.Empty;
                if (!hasPrimaryIntents && bankName.StartsWith("voices_es_es", StringComparison.OrdinalIgnoreCase))
                {
                    DirectoryInfo parent = Directory.GetParent(_bankPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (parent != null)
                    {
                        foreach (string sibling in new[] { "voices_es_es_v6", "voices_es_es_v5", "voices_es_es_v2" })
                        {
                            string siblingDir = Path.Combine(parent.FullName, sibling);
                            if (string.Equals(siblingDir, _bankPath, StringComparison.OrdinalIgnoreCase)) continue;
                            string siblingManifest = Path.Combine(siblingDir, "voices_manifest.json");
                            LoadManifestEntriesFrom(siblingDir, siblingManifest, true, true);
                        }
                    }
                }
            }
        }

        private void LoadManifestEntriesFrom(string folder, string manifestPath, bool intentsOnly, bool supplementary)
        {
            try
            {
                if (!File.Exists(manifestPath))
                {
                    if (!supplementary && _core != null) _core.Log.Warn("EcoComms: no existe manifiesto de voces (" + manifestPath + ").");
                    return;
                }
                object parsed;
                if (!EcoJson.TryParse(File.ReadAllText(manifestPath, Encoding.UTF8), out parsed))
                {
                    if (!supplementary && _core != null) _core.Log.Warn("EcoComms: manifiesto de voces no válido.");
                    return;
                }
                Dictionary<string, object> root = EcoJson.AsObject(parsed);
                object entriesValue;
                if (!root.TryGetValue("entries", out entriesValue)) return;
                if (!supplementary && EcoJson.GetDouble(root, "version", 0) == 3 &&
                    (EcoJson.GetDouble(root, "failed", 1) != 0 ||
                     EcoJson.GetDouble(root, "generated", 0) != EcoJson.GetDouble(root, "expected_turns", -1)))
                {
                    if (_core != null) _core.Log.Warn("EcoComms: banco v3 incompleto.");
                    return;
                }
                if (!supplementary) _bankManifestExists = true;
                foreach (object raw in EcoJson.AsArray(entriesValue))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(raw);
                    string intent = EcoJson.GetString(obj, "intent", string.Empty);
                    if (intentsOnly && string.IsNullOrWhiteSpace(intent)) continue;
                    string file = EcoJson.GetString(obj, "file", string.Empty);
                    string service = EcoJson.GetString(obj, "service", string.Empty).ToLowerInvariant();
                    if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(service)) continue;
                    string resolved = Path.IsPathRooted(file) ? file : Path.Combine(folder, file);
                    if (supplementary && !File.Exists(resolved)) continue;
                    _entries.Add(new BankEntry
                    {
                        File = file,
                        ResolvedPath = resolved,
                        Service = service,
                        Intent = intent,
                        SpeakerId = EcoJson.GetString(obj, "speaker_id", string.Empty),
                        Gender = EcoJson.GetString(obj, "gender", string.Empty),
                        Engine = EcoJson.GetString(obj, "engine", string.Empty),
                        DspProfile = EcoJson.GetString(obj, "dsp_profile", string.Empty),
                        DurationMs = (int)EcoJson.GetDouble(obj, "duration_ms", 1500d)
                    });
                }
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoComms: error cargando manifiesto: " + ex.Message);
            }
        }

        /// <summary>If the configured bank has no manifest, falls back to the legacy audio/voices_es_es bank.</summary>
        private void EnsureBankFallback()
        {
            bool configuredExists = false;
            lock (_sync) configuredExists = _bankManifestExists;
            if (configuredExists) return;
            string v2Path = ResolveDataPath(Path.Combine("audio", "voices_es_es_v2"));
            string v2Manifest = Path.IsPathRooted(_manifestFile) ? _manifestFile : Path.Combine(v2Path, _manifestFile);
            if (string.Equals(Path.GetFileName(_bankPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "voices_es_es_v3", StringComparison.OrdinalIgnoreCase) && File.Exists(v2Manifest))
            {
                _bankPath = v2Path;
                if (_core != null) _core.Log.Warn("EcoComms: usando banco v2 mientras v3 no está disponible.");
                LoadManifest();
                return;
            }
            string legacyManifest = Path.IsPathRooted(_manifestFile) ? _manifestFile : Path.Combine(_legacyBankPath, _manifestFile);
            if (string.Equals(_bankPath, _legacyBankPath, StringComparison.OrdinalIgnoreCase)) return;
            if (!File.Exists(legacyManifest)) return;
            if (_core != null) _core.Log.Warn("EcoComms: banco v2 no disponible en '" + _bankPath + "'; usando banco antiguo '" + _legacyBankPath + "'.");
            _bankPath = _legacyBankPath;
            LoadManifest();
        }

        private void InitDialogueRunner()
        {
            string resourceDir = (_core != null && _core.ResourceDirectory != null) ? _core.ResourceDirectory : string.Empty;
            string dialoguesPath = Path.Combine(Path.Combine(resourceDir, "data"), "dialogues_es_es.json");
            string v3Path = Path.Combine(Path.Combine(resourceDir, "data"), "dialogues_es_es_v3.json");
            if (string.Equals(Path.GetFileName(_bankPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "voices_es_es_v3", StringComparison.OrdinalIgnoreCase) && File.Exists(v3Path))
            {
                string configured = _config.GetString("dialoguesFile", "dialogues_es_es_v3.json");
                if (!string.Equals(configured, "dialogues_es_es_v3.json", StringComparison.OrdinalIgnoreCase) && _core != null)
                    _core.Log.Warn("EcoComms: se usará dialogues_es_es_v3.json para el banco v3.");
                dialoguesPath = v3Path;
            }
            EcoDialogueRunner runner = new EcoDialogueRunner(_core, _bankPath, _manifestFile, dialoguesPath);
            runner.Load();
            _dialogueRunner = runner;
        }

        private long NextIncidentId() { return Interlocked.Increment(ref _dialogueIncidentSeq); }

        private bool TryStartDialogue(string dialogueId, long incidentId, bool pedIsDead)
        {
            EcoDialogueRunner runner = _dialogueRunner;
            if (runner == null || !runner.BankAvailable) return false;
            if (!string.Equals(_dialogueLocale, "es_es", StringComparison.OrdinalIgnoreCase)) return false;
            if (incidentId <= 0) incidentId = NextIncidentId();
            return runner.Start(dialogueId, incidentId, pedIsDead, DateTime.UtcNow);
        }

        private static string DialogueForService(EmergencyService service, bool dead)
        {
            if (service == EmergencyService.Forensics) return dead ? "death_forensics_lecr" : string.Empty;
            if (service == EmergencyService.Fire) return "pol_fire_vehicle";
            if (service == EmergencyService.Tow) return "tow_heavy_blocked_road";
            if (service == EmergencyService.Ems) return dead ? "death_forensics_lecr" : "ems_minor_assist";
            return string.Empty;
        }

        /// <summary>Returns the mixer DSP profile for an ambient clip from its manifest service or its file/speaker prefix.</summary>
        public static string AmbientProfileFor(string service, string speakerId, string fileOrName)
        {
            string svc = (service ?? string.Empty).Trim().ToLowerInvariant();
            if (svc == "police" || svc == "lspd" || svc == "sheriff" || svc == "sahp") return "police_vhf";
            if (svc == "fire") return "fire_vhf";
            if (svc == "ems" || svc == "ambulance") return "ems_vhf";
            if (svc == "tow") return "telephone_commercial";
            if (svc == "forensics") return "telephone_internal";
            if (svc.Length > 0) return "radio_room";
            string name = Path.GetFileName(fileOrName ?? string.Empty).ToLowerInvariant();
            string spk = (speakerId ?? string.Empty).ToLowerInvariant();
            if (name.IndexOf("police", StringComparison.Ordinal) >= 0 || spk.StartsWith("pol_", StringComparison.Ordinal)) return "police_vhf";
            if (name.IndexOf("fire", StringComparison.Ordinal) >= 0 || spk.StartsWith("for_", StringComparison.Ordinal) || spk.StartsWith("fire_", StringComparison.Ordinal)) return "fire_vhf";
            if (name.IndexOf("ems", StringComparison.Ordinal) >= 0 || spk.StartsWith("ems_", StringComparison.Ordinal) || spk.StartsWith("amb_", StringComparison.Ordinal)) return "ems_vhf";
            return "radio_room";
        }

        private static string DefaultProfile(string service)
        {
            switch ((service ?? string.Empty).ToLowerInvariant())
            {
                case "police": return "police_vhf";
                case "fire": return "fire_vhf";
                case "ems": return "ems_vhf";
                case "forensics": return "telephone_internal";
                case "tow": return "telephone_commercial";
                default: return "radio_room";
            }
        }

        private void OnDialogueEvent(EmergencyDialogueEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try { TryStartDialogue(evt.DialogueId, evt.IncidentId, evt.PedIsDead); }
            catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms dialogo: " + ex.Message); }
        }

        private bool _recentRadar;
        private DateTime _radarUtc;
        private readonly ConcurrentDictionary<long, string> _dispatchReasons = new ConcurrentDictionary<long, string>();

        private void OnAlprAlert(AlprAlertEvent evt)
        {
            if (!_enabled || _unloaded || evt == null || string.IsNullOrWhiteSpace(evt.AlertType)) return;
            if (SpeakPlate(evt.Plate, SearchText(evt.AlertType))) return;
            TryStartDialogue("pol_plate_bolo_hit", NextIncidentId(), false);
        }

        private void OnRadarLocked(RadarSpeedLockedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            _lastKnownPlate = !string.IsNullOrWhiteSpace(evt.Plate) ? evt.Plate : _lastKnownPlate;
            _lastRadarSpeed = evt.Speed;
            _lastRadarLimit = evt.Limit;
            _recentRadar = evt.Speed > evt.Limit;
            _radarUtc = DateTime.UtcNow;
            if (_recentRadar)
            {
                SpeakPlate(evt.Plate, null);
                if (evt.Speed > evt.Limit + 15) ScheduleAutoFollowup("radar");
            }
        }

        private static string SearchText(string value)
        {
            string decomposed = (value ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder result = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) result.Append(c);
            return result.ToString();
        }

        private void OnUseOfForce(UseOfForceEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            string type = SearchText(evt.ForceType);
            if (type.Contains("shots fired") || type.Contains("disparos"))
                TryStartDialogue("pol_weapon_shots_fired", NextIncidentId(), false);
        }

        private static readonly string[] RuralTokens =
        {
            "lssd", "sahp", "gc", "trafico", "highway", "autovia", "sandy", "paleto",
            "grapeseed", "harmony", "senora", "blaine", "chumash", "zancudo", "alamo",
            "chiliad", "raton", "desrt", "mtchil", "slab", "ccreek", "rt68", "greatoc",
            "procopb", "palfor", "palcov", "galfish", "windf", "calafb"
        };

        private static bool IsRuralContext(string text)
        {
            string low = SearchText(text);
            if (low.Length == 0) return false;
            for (int i = 0; i < RuralTokens.Length; i++)
                if (low.Contains(RuralTokens[i])) return true;
            return false;
        }

        private bool IsBusyOnChannel()
        {
            EcoDialogueRunner runner = _dialogueRunner;
            if (runner != null && runner.IsPlaying) return true;
            IEcoAudioBridge audio = LspdfrBridge.Audio;
            return audio != null && (audio.IsBusActive(EcoAudioBus.Critical) || audio.IsBusActive(EcoAudioBus.Dispatch));
        }

        private void OnUnitStatusChanged(UnitStatusChangedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null || string.Equals(evt.Status, evt.PreviousStatus, StringComparison.OrdinalIgnoreCase)) return;
            string intent;
            switch ((evt.Status ?? string.Empty).ToLowerInvariant())
            {
                case "onduty": intent = "status_on_duty"; break;
                case "available": intent = "status_available"; break;
                case "busy": intent = "status_busy"; break;
                case "enroute": intent = "status_enroute"; break;
                case "onscene": intent = "status_on_scene"; break;
                case "code4": intent = "status_code4"; break;
                default: return;
            }
            if (IsBusyOnChannel()) return;
            Speak("dispatch_112", 0, intent, evt.Status, new EcoVector3(), false, false, "Dispatch");
            if (_realtimeReplyToStatus && !string.Equals(intent, "status_busy", StringComparison.Ordinal))
                ScheduleAutoFollowup("patrulla", 2.4);
        }

        private void OnStationInteraction(StationInteractionEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            string pt = (evt.PointType ?? string.Empty).ToLowerInvariant();
            if (pt != "duty" && pt != "locker") return;
            DateTime now = DateTime.UtcNow;
            if (now < _nextGreetingUtc || IsBusyOnChannel()) return;
            if (TryStartDialogue("eco_station_greeting", NextIncidentId(), false))
                _nextGreetingUtc = now.AddMinutes(5);
        }

        private void OnCalloutStarted(CalloutStartedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            _lastKnownCallout = !string.IsNullOrWhiteSpace(evt.CalloutName) ? evt.CalloutName : evt.CalloutType;
            IEcoZoneContext zone = LspdfrBridge.Current as IEcoZoneContext;
            string zoneCode = !string.IsNullOrWhiteSpace(evt.Zone) ? evt.Zone : (zone != null ? zone.GetPlayerZoneCode() : string.Empty);
            string name = SearchText(evt.CalloutType + " " + evt.CalloutName);
            bool rural = IsRuralContext(evt.Agency + " " + zoneCode + " " + evt.Location);
            string id = rural ? "gc_patrol_assign" : "pol_callout_assign";
            if (name.Contains("hostage") || name.Contains("rehen")) id = "pol_hostage_negotiation_setup";
            else if (name.Contains("domestic") || name.Contains("violencia domestica") || name.Contains("viogen")) id = "pol_domestic_violence_viogen";
            else if (name.Contains("k9") || name.Contains("canine") || name.Contains("perro")) id = "pol_k9_search";
            else if (name.Contains("air support") || name.Contains("apoyo aereo") || name.Contains("helicop")) id = "pol_air_thermal_track";
            else if (name.Contains("shots fired") || name.Contains("disparos") || name.Contains("tiroteo") || name.Contains("gun") || name.Contains("arma")) id = "pol_weapon_shots_fired";
            else if (name.Contains("fire") || name.Contains("incendio") || name.Contains("fuego")) id = "pol_fire_urban";
            else if (name.Contains("dui") || name.Contains("alcoh") || name.Contains("drunk") || name.Contains("etil")) id = "traffic_dui_drug_check";
            else if (name.Contains("pursuit") || name.Contains("chase") || name.Contains("huida") || name.Contains("persecu")) id = rural ? "gc_pursuit_county" : "pol_pursuit_visual_update";
            else if (name.Contains("accident") || name.Contains("crash") || name.Contains("colis") || name.Contains("atropello")) id = "mva_extrication";
            else if (name.Contains("noise") || name.Contains("disturb") || name.Contains("alterc") || name.Contains("reyert") || name.Contains("brawl") || name.Contains("pelea") || name.Contains("municipal")) id = "pol_local_disturbance";
            else if (!rural && (Math.Abs(_dialogueIncidentSeq) % 3 == 2)) id = "pol_local_disturbance";
            TryStartDialogue(id, NextIncidentId(), false);
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try { TryStartDialogue("disturbance_scene_safe", NextIncidentId(), false); } catch { }
        }

        private void OnSobrietyCompleted(SobrietyTestCompletedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try { TryStartDialogue("traffic_dui_drug_check", NextIncidentId(), false); } catch { }
        }

        private void OnEvidenceCollected(EvidenceCollectedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try { TryStartDialogue("evidence_forensic_sci", NextIncidentId(), false); } catch { }
        }

        private void OnDutyChanged(PlayerOnDutyChangedEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            _onDuty = evt.OnDuty;
            _ambient.Reset();
            try { TryStartDialogue("duty_shift_handoff", NextIncidentId(), false); } catch { }
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            string cmd = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (cmd == "dialogue")
            {
                try
                {
                    string id = (evt.Argument ?? string.Empty).Trim();
                    bool dead = id == "death_forensics_lecr" || id == "full_multi_agency_fatal";
                    if (!TryStartDialogue(id, NextIncidentId(), dead) && _core != null)
                        _core.Log.Warn("EcoComms: no se pudo iniciar el dialogo '" + id + "'.");
                }
                catch (Exception ex) { if (_core != null) _core.Log.Warn("EcoComms dialogo consola: " + ex.Message); }
                return;
            }
            if (cmd == "hablar")
            {
                string utterance = (evt.Argument ?? string.Empty).Trim();
                if (utterance.Length > 0) StartRealtimeTopic("player_talk", utterance);
                else EcoOutput.Print("[EcoComms] Uso: eco hablar <mensaje policial por radio>");
                return;
            }
            if (cmd == "radio")
            {
                string arg = (evt.Argument ?? string.Empty).Trim();
                if (string.Equals(arg, "parar", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "stop", StringComparison.OrdinalIgnoreCase))
                {
                    if (_realtime != null) _realtime.Stop();
                    if (_dialogueRunner != null) _dialogueRunner.StopAll();
                    IEcoAudioBridge audio = LspdfrBridge.Audio;
                    if (audio != null) audio.StopBus(EcoAudioBus.Dispatch);
                    EcoOutput.Print("[EcoComms] Transmisión de radio detenida.");
                    return;
                }
                if (arg.StartsWith("dialogo", StringComparison.OrdinalIgnoreCase))
                {
                    string topic = arg.Length > 7 ? arg.Substring(7).Trim() : "patrulla";
                    long sid = StartRealtimeTopic(string.IsNullOrWhiteSpace(topic) ? "patrulla" : topic, string.Empty);
                    EcoOutput.Print(sid > 0 ? "[EcoComms] Diálogo policial en tiempo real iniciado (#" + sid + ", límite " + _realtimeMaxDurationSeconds + "s)." : "[EcoComms] Canal ocupado.");
                    return;
                }
                if (arg.StartsWith("hablar ", StringComparison.OrdinalIgnoreCase))
                {
                    StartRealtimeTopic("player_talk", arg.Substring(7).Trim());
                    return;
                }
                if (arg.Length > 0)
                    StartRealtimeTopic("player_talk", arg);
                else
                    EcoOutput.Print("[EcoComms] Uso: eco radio dialogo [tema] | eco radio hablar <texto> | eco radio parar");
            }
        }

        private void ScheduleAutoFollowup(string topic, double delaySeconds = 3.2)
        {
            if (!_realtimeEnabled || !_realtimeReplyToStatus || _realtime == null) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastAutoFollowupUtc).TotalSeconds < 25) return;
            _lastAutoFollowupUtc = now;
            _followupTopic = topic;
            _followupDueUtc = now.AddSeconds(delaySeconds);
        }

        public long StartRealtimeTopic(string topic, string playerUtterance)
        {
            if (!_realtimeEnabled || _realtime == null) return 0;
            if (_dialogueRunner != null && _dialogueRunner.IsPlaying) return 0;
            RadioSceneContext ctx = BuildSceneContext(topic, playerUtterance);
            string[] roles = !string.IsNullOrWhiteSpace(playerUtterance)
                ? new[] { "player", "central", "partner", "player", "central" }
                : new[] { "player", "central", "partner", "player", "central" };
            return _realtime.StartConversation(ctx, roles);
        }

        private RadioSceneContext BuildSceneContext(string topic, string playerUtterance)
        {
            string street = "Avenida principal";
            if (LspdfrBridge.World != null)
            {
                string st = LspdfrBridge.World.GetStreetName(LspdfrBridge.World.GetPlayerPosition());
                if (!string.IsNullOrWhiteSpace(st)) street = st;
            }
            string zone = LspdfrBridge.GetCurrentZoneName();
            if (string.IsNullOrWhiteSpace(zone)) zone = "Los Santos";
            bool rural = IsRuralContext(zone + " " + street);

            string callsign = rural ? "Sierra 09" : "Zeta 104";
            string corp = rural ? "GC" : "CNP";
            string centralName = rural ? "COS 062" : "Sala 091";
            string partnerCallsign = rural ? "Tráfico 04" : "Zeta 22";
            string plate = _lastKnownPlate;
            string itv = string.Empty;
            string ins = string.Empty;

            if (_core != null && _core.Database != null)
            {
                try
                {
                    EcoRow officer = _core.Database.QuerySingle("SELECT corp, callsign FROM officer_profile WHERE id = 1");
                    if (officer != null)
                    {
                        if (!string.IsNullOrWhiteSpace(officer.GetString("corp"))) corp = officer.GetString("corp");
                        if (!string.IsNullOrWhiteSpace(officer.GetString("callsign"))) callsign = officer.GetString("callsign");
                    }
                }
                catch { }

                try
                {
                    IEcoLiveContextProvider live = LspdfrBridge.Current as IEcoLiveContextProvider;
                    EcoLiveSubjectSnapshot snap;
                    if (live != null && live.TryGetLatestContext(out snap) && snap != null)
                    {
                        if (!string.IsNullOrWhiteSpace(snap.VehiclePlate)) plate = snap.VehiclePlate;
                        if (!string.IsNullOrWhiteSpace(snap.StreetName)) street = snap.StreetName;
                    }
                    if (!string.IsNullOrWhiteSpace(plate))
                    {
                        EcoRow veh = _core.Database.QuerySingle("SELECT itv_status, insurance_status FROM rms_vehicles WHERE plate = @p", EcoParams.From(new { p = plate.ToUpperInvariant() }));
                        if (veh != null)
                        {
                            itv = veh.GetString("itv_status");
                            ins = veh.GetString("insurance_status");
                        }
                    }
                }
                catch { }
            }

            return new RadioSceneContext
            {
                Topic = topic ?? "patrulla",
                PlayerCallsign = callsign,
                PartnerCallsign = partnerCallsign,
                CentralName = centralName,
                Corp = corp,
                StreetName = street,
                ZoneName = zone,
                IsRural = rural,
                Plate = plate,
                ItvStatus = itv,
                InsuranceStatus = ins,
                RadarSpeedKmh = _lastRadarSpeed,
                RadarLimitKmh = _lastRadarLimit,
                CalloutTitle = _lastKnownCallout,
                PlayerUtterance = playerUtterance ?? string.Empty
            };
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
                // "clear" plays only once, when the incident is Completed (not on Departing).
                case EmergencyState.Departing: return string.Empty;
                case EmergencyState.Completed: return "clear";
                case EmergencyState.Failed: return pedIsDead ? string.Empty : string.Empty;
                default: return string.Empty;
            }
        }

        private void EnsureSchema()
        {
            if (_core == null || _core.Database == null) return;
            try
            {
                _core.Database.ExecuteScript(@"
CREATE TABLE IF NOT EXISTS radio_dialogue_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    session_id INTEGER NOT NULL,
    turn_index INTEGER NOT NULL,
    speaker_role TEXT NOT NULL,
    speaker_tag TEXT,
    service TEXT,
    text_es TEXT NOT NULL,
    duration_ms INTEGER NOT NULL DEFAULT 0,
    created_at_utc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_radio_dialogue_log_session ON radio_dialogue_log(session_id, turn_index);
CREATE INDEX IF NOT EXISTS idx_radio_dialogue_log_time ON radio_dialogue_log(id DESC);
");
            }
            catch { }
        }

        private void OnDispatchEvent(EmergencyDispatchEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            try
            {
                if (evt.State == EmergencyState.EnRoute) _enRouteIncidents.Add(evt.IncidentId);
                else if (evt.State == EmergencyState.Completed || evt.State == EmergencyState.Failed)
                    _enRouteIncidents.Remove(evt.IncidentId);
                if (evt.State == EmergencyState.Requested)
                {
                    if (_dispatchReasons.Count > 500) _dispatchReasons.Clear();
                    _dispatchReasons[evt.IncidentId] = evt.Detail;
                }
                string reason;
                _dispatchReasons.TryGetValue(evt.IncidentId, out reason);
                if (evt.State == EmergencyState.Completed || evt.State == EmergencyState.Failed)
                    _dispatchReasons.TryRemove(evt.IncidentId, out reason);
                string service = evt.Service.ToString().ToLowerInvariant();
                bool dead = evt.PedIsDead;
                if (service == "ems")
                {
                    if (evt.State == EmergencyState.Dispatched || evt.State == EmergencyState.EnRoute) _ambulanceEnRoute = true;
                    else if (evt.State == EmergencyState.Completed || evt.State == EmergencyState.Failed) _ambulanceEnRoute = false;
                }
                if (evt.State == EmergencyState.Dispatched)
                {
                    string dialogueId = DialogueForService(evt.Service, dead);
                    string detailKey = SearchText(reason ?? evt.Detail);
                    if (evt.Service == EmergencyService.Fire)
                    {
                        if ((detailKey.Contains("persecucion") || detailKey.Contains("pursuit")) && (detailKey.Contains("incendio") || detailKey.Contains("fire"))) dialogueId = "multi_agency_chase_crash_fire";
                        else if (detailKey.Contains("derrame") || detailKey.Contains("fuel")) dialogueId = "fire_hazmat_fuel_spill";
                        else if (detailKey.Contains("ascensor") || detailKey.Contains("elevator")) dialogueId = "fire_rescue_trapped_elevator_home";
                        else if (detailKey.Contains("electrico") || detailKey.Contains("electric")) dialogueId = "fire_electric_vehicle";
                        else if (detailKey.Contains("incendio urbano") || detailKey.Contains("structure")) dialogueId = "pol_fire_urban";
                    }
                    else if (evt.Service == EmergencyService.Ems && !dead)
                    {
                        if (detailKey.Contains("cardiaca") || detailKey.Contains("cardiac")) dialogueId = "ems_cardiac_arrest_desa";
                        else if (detailKey.Contains("intoxic") || detailKey.Contains("overdose")) dialogueId = "ems_overdose_mental_crisis";
                        else if (detailKey.Contains("humo") || detailKey.Contains("smoke")) dialogueId = "ems_fire_smoke_inhalation";
                    }
                    else if (evt.Service == EmergencyService.Tow)
                    {
                        if (detailKey.Contains("deposito") || detailKey.Contains("impound")) dialogueId = "tow_seized_vehicle_impound";
                        else if (detailKey.Contains("multiple") || detailKey.Contains("pileup")) dialogueId = "tow_multi_vehicle_pileup";
                    }
                    else if (evt.Service == EmergencyService.Forensics && dead && (detailKey.Contains("homicidio") || detailKey.Contains("homicide")))
                        dialogueId = "forensics_homicide_scene";
                    if (!string.IsNullOrEmpty(dialogueId) && TryStartDialogue(dialogueId, evt.IncidentId, dead)) return;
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
                if (panic && TryStartDialogue("pol_officer_panic", NextIncidentId(), evt.PedIsDead)) return;
                IEcoZoneContext zone = LspdfrBridge.Current as IEcoZoneContext;
                bool rural = IsRuralContext(zone != null ? zone.GetPlayerZoneCode() : string.Empty);
                if (string.Equals(action, "contraband", StringComparison.OrdinalIgnoreCase) && TryStartDialogue("pol_contraband_found", NextIncidentId(), evt.PedIsDead)) return;
                if (string.Equals(action, "backup", StringComparison.OrdinalIgnoreCase) && TryStartDialogue("pol_backup_responding", NextIncidentId(), evt.PedIsDead)) return;
                if (string.Equals(action, "pursuit_visual", StringComparison.OrdinalIgnoreCase) && TryStartDialogue(rural ? "gc_pursuit_county" : "pol_pursuit_visual_update", evt.IncidentId > 0 ? evt.IncidentId : NextIncidentId(), evt.PedIsDead)) return;
                if (string.Equals(action, "pursuit", StringComparison.OrdinalIgnoreCase) && TryStartDialogue(rural ? "gc_pursuit_county" : "pol_pursuit_relay", evt.IncidentId, evt.PedIsDead)) return;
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
            // Radar context is only used after an actual stop has started.
            if (_recentRadar && (DateTime.UtcNow - _radarUtc).TotalSeconds < 30)
            {
                _recentRadar = false;
                if (_core != null) _core.Log.Info("EcoComms: parada posterior a medición de radar.");
            }
            if (SpeakPlate(evt.Plate, null, evt.VehicleType, evt.Color, evt.Location)) return;
            bool rural = IsRuralContext(evt.Location);
            string dlgId = rural ? "gc_traffic_stop_highway" : "pol_traffic_stop_check";
            if (TryStartDialogue(dlgId, NextIncidentId(), false)) return;
            PlayRadioPhrase("police", "trafficStop");
        }

        private void OnRightsRead(RightsReadEvent evt)
        {
            if (!_enabled || _unloaded || evt == null) return;
            if (TryStartDialogue("pol_arrest_miranda", NextIncidentId(), false)) return;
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
                    // Collect every urgent intent of the service so the LRU rotation below varies the variant.
                    string[] urgent = new[] { "pursuit", "dispatch", "heavy", "trafficStop", "fire" };
                    for (int u = 0; u < urgent.Length; u++)
                        for (int i = 0; i < _entries.Count; i++)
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
                string path = !string.IsNullOrWhiteSpace(chosen.ResolvedPath) ? chosen.ResolvedPath : Path.Combine(_bankPath, chosen.File);
                if (!File.Exists(path)) { if (_core != null) _core.Log.Warn("EcoComms: falta WAV " + path); return; }
                string profile = string.IsNullOrEmpty(chosen.DspProfile) ? DefaultProfile(service) : chosen.DspProfile;
                if (_core != null) _core.Log.Info("EcoComms: " + service + "/" + action + " -> " + chosen.File + " [" + busName + ", " + profile + "]");
                string id = Path.GetFileNameWithoutExtension(chosen.File);
                int duration = Math.Max(200, chosen.DurationMs);
                if (string.Equals(busName, "Scene3D", StringComparison.OrdinalIgnoreCase))
                    audio.PlayCue3D(id, path, position, 45f, 8000, duration);
                else if (string.Equals(busName, "Critical", StringComparison.OrdinalIgnoreCase))
                    audio.PlayCue(id, path, EcoAudioBus.Critical, 8000, duration, false, profile);
                else if (string.Equals(busName, "Ambient", StringComparison.OrdinalIgnoreCase))
                    audio.PlayCue(id, path, EcoAudioBus.Ambient, 8000, duration, false, profile);
                else
                    audio.PlayCue(id, path, EcoAudioBus.Dispatch, 8000, duration, _pttClick && DialogueDsp.UsesPtt(profile), profile);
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
