using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Resources.EcoComms
{
    /// <summary>DSP profile policy shared by the runner and the mixer (no NAudio/RAGE types).</summary>
    public static class DialogueDsp
    {
        public static bool UsesPtt(string profile)
        {
            return profile == "police_vhf" || profile == "police_air" || profile == "fire_vhf" || profile == "ems_vhf";
        }

        public static bool UsesSquelch(string profile)
        {
            return profile == "police_vhf" || profile == "police_air" || profile == "fire_vhf" || profile == "ems_vhf";
        }

        public static bool HasRotor(string profile) { return profile == "police_air"; }
        public static bool HasRoadAmbience(string profile) { return profile == "telephone_commercial"; }

        public static void Band(string profile, out int lowHz, out int highHz)
        {
            switch (profile)
            {
                case "radio_room": lowHz = 350; highHz = 3600; return;
                case "police_room": lowHz = 350; highHz = 3600; return;
                case "police_vhf": lowHz = 300; highHz = 3200; return;
                case "police_air": lowHz = 300; highHz = 3000; return;
                case "fire_vhf": lowHz = 280; highHz = 3100; return;
                case "ems_vhf": lowHz = 320; highHz = 3400; return;
                case "telephone_internal": lowHz = 300; highHz = 3400; return;
                case "telephone_commercial": lowHz = 300; highHz = 3400; return;
                default: lowHz = 300; highHz = 3400; return;
            }
        }
    }

    /// <summary>
    /// Multi-turn dialogue engine for the es-ES voice bank v2.
    /// - VoiceCastingLock: one speaker_id per role during an incident; the next incident rotates voices (LRU pool).
    /// - Turn queue advanced by Tick(nowUtc) using duration + pause (never blocks; no Thread.Sleep).
    /// - LRU=12 over (dialogue_id, variant), cooldown per (incidentId, dialogue_id).
    /// - Hard coherence: death_forensics_lecr / full_multi_agency_fatal need PedIsDead == true.
    /// - Barge-in: a critical dialogue stops the Dispatch bus and preempts the active conversation.
    /// </summary>
    public sealed class EcoDialogueRunner
    {
        public const int LruSize = 12;
        public const double DialogueCooldownSeconds = 15d;
        public const double GlobalDialogueCooldownSeconds = 90d;
        private DateTime _lastBackupDialogueUtc = DateTime.MinValue;

        private sealed class TurnDef
        {
            public string Role;
            public string Service;
            public string Prefer;
            public string Emotion;
            public string Text;
            public int PauseAfterMs;
        }

        private sealed class VariantDef
        {
            public int Variant;
            public List<TurnDef> Turns = new List<TurnDef>();
        }

        private sealed class DialogueDef
        {
            public string Id;
            public bool RequiresDead;
            public List<VariantDef> Variants = new List<VariantDef>();
        }

        private sealed class BankTurn
        {
            public string File;
            public string ResolvedPath;
            public string DialogueId;
            public int Variant;
            public int TurnIndex;
            public int Take;
            public string SpeakerId;
            public string Service;
            public string Role;
            public string Prefer;
            public string Emotion;
            public string DspProfile;
            public string Text;
            public int DurationMs;
            public int PauseAfterMs;
        }

        private sealed class QueuedTurn
        {
            public BankTurn Entry;
            public string Path;
            public bool Critical;
            public long IncidentId;
        }

        private sealed class QueuedDialogueRequest
        {
            public string DialogueId;
            public long IncidentId;
            public bool PedIsDead;
            public DateTime ExpiresUtc;
        }

        private readonly object _sync = new object();
        private readonly IEcoCore _core;
        private readonly string _bankPath;
        private readonly string _manifestFile;
        private readonly string _dialoguesPath;
        private readonly Dictionary<string, DialogueDef> _dialogues = new Dictionary<string, DialogueDef>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<BankTurn>> _turnsByDialogue = new Dictionary<string, List<BankTurn>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Queue<string>> _recentVariants = new Dictionary<string, Queue<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _cooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<long, Dictionary<string, string>> _castingLocks = new Dictionary<long, Dictionary<string, string>>();
        private readonly Dictionary<string, Queue<string>> _speakerRotation = new Dictionary<string, Queue<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _speakerService = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<QueuedTurn> _queue = new Queue<QueuedTurn>();
        private QueuedDialogueRequest _pendingNext;
        private string _bankManifestPath = string.Empty;
        private bool _bankAvailable;
        private bool _dialoguesAvailable;
        private long _activeIncidentId;
        private string _activeDialogueId = string.Empty;
        private DateTime _nextTurnUtc = DateTime.MinValue;
        private bool _criticalActive;
        private int _lastVariant;

        public EcoDialogueRunner(IEcoCore core, string bankPath, string manifestFile, string dialoguesPath)
        {
            _core = core;
            _bankPath = bankPath ?? string.Empty;
            _manifestFile = string.IsNullOrWhiteSpace(manifestFile) ? "voices_manifest.json" : manifestFile;
            _dialoguesPath = dialoguesPath ?? string.Empty;
        }

        public bool BankAvailable { get { lock (_sync) return _bankAvailable; } }
        public bool DialoguesAvailable { get { lock (_sync) return _dialoguesAvailable; } }
        public int LoadedDialogueCount { get { lock (_sync) return _dialogues.Count; } }
        public string ActiveDialogueId { get { lock (_sync) return _activeDialogueId; } }
        public int LastVariant { get { lock (_sync) return _lastVariant; } }
        public long ActiveIncidentId { get { lock (_sync) return _activeIncidentId; } }
        public bool IsPlaying { get { lock (_sync) return _queue.Count > 0 || !string.IsNullOrEmpty(_activeDialogueId); } }
        public bool CriticalActive { get { lock (_sync) return _criticalActive; } }
        public int LockCount { get { lock (_sync) return _castingLocks.Count; } }

        public void Load()
        {
            lock (_sync)
            {
                _dialogues.Clear();
                _turnsByDialogue.Clear();
                _recentVariants.Clear();
                _cooldown.Clear();
                _lastBackupDialogueUtc = DateTime.MinValue;
                _castingLocks.Clear();
                _speakerRotation.Clear();
                _speakerService.Clear();
                _queue.Clear();
                _pendingNext = null;
                _activeDialogueId = string.Empty;
                _activeIncidentId = 0;
                _criticalActive = false;
                _bankAvailable = false;
                _dialoguesAvailable = false;
                LoadDialoguesLocked();
                LoadV5DialoguesLocked();
                LoadManifestLocked();
                LoadV5BankLocked();
                ApplyVoicePatchLocked();
                if (!_bankAvailable && _core != null)
                    _core.Log.Warn("EcoDialogueRunner: sin banco v2 en '" + _bankPath + "'; EcoComms usara el banco antiguo.");
            }
        }

        private void ApplyVoicePatchLocked()
        {
            try
            {
                DirectoryInfo parent=Directory.GetParent(_bankPath);
                if (parent==null) return;
                string directory=Path.Combine(parent.FullName,"voices_es_es_v4_extra","patch");
                string manifest=Path.Combine(directory,"dialogues_es_es_v4_patch.json");
                if (!File.Exists(manifest)) return;
                object parsed;
                if (!EcoJson.TryParse(File.ReadAllText(manifest,Encoding.UTF8),out parsed)) return;
                object rawEntries;
                if (!EcoJson.AsObject(parsed).TryGetValue("entries",out rawEntries)) return;
                foreach (object raw in EcoJson.AsArray(rawEntries))
                {
                    var entry=EcoJson.AsObject(raw);
                    string id=EcoJson.GetString(entry,"dialogue_id","");
                    string file=EcoJson.GetString(entry,"file","");
                    List<BankTurn> turns;
                    if (Path.GetFileName(file)!=file || !_turnsByDialogue.TryGetValue(id,out turns)) continue;
                    string full=Path.Combine(directory,file);
                    if (!File.Exists(full)) continue;
                    int variant=(int)EcoJson.GetDouble(entry,"variant",0), index=(int)EcoJson.GetDouble(entry,"turn_index",-1);
                    string speaker=EcoJson.GetString(entry,"speaker_id",""), old=EcoJson.GetString(entry,"old_text","");
                    foreach (BankTurn turn in turns)
                    {
                        if (turn.Variant!=variant || turn.TurnIndex!=index || turn.SpeakerId!=speaker || turn.Text!=old) continue;
                        turn.File=file;
                        turn.ResolvedPath=full;
                        turn.Text=EcoJson.GetString(entry,"text",turn.Text);
                        turn.DurationMs=Math.Max(200,(int)EcoJson.GetDouble(entry,"duration_ms",turn.DurationMs));
                    }
                }
            }
            catch (Exception ex) { if (_core!=null) _core.Log.Warn("EcoComms: parche de voz v4: "+ex.Message); }
        }

        private void LoadV5DialoguesLocked()
        {
            if (string.IsNullOrWhiteSpace(_dialoguesPath)) return;
            string dir = Path.GetDirectoryName(_dialoguesPath);
            if (string.IsNullOrWhiteSpace(dir)) return;
            string v5Path = Path.Combine(dir, "dialogues_es_es_v5.json");
            if (string.Equals(v5Path, _dialoguesPath, StringComparison.OrdinalIgnoreCase)) return;
            LoadDialoguesFromFileLocked(v5Path);
        }

        private void LoadV5BankLocked()
        {
            if (string.IsNullOrWhiteSpace(_bankPath)) return;
            DirectoryInfo parent = Directory.GetParent(_bankPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (parent == null) return;
            string v5Dir = Path.Combine(parent.FullName, "voices_es_es_v5");
            string v5Manifest = Path.Combine(v5Dir, "voices_manifest.json");
            if (string.Equals(v5Dir, _bankPath, StringComparison.OrdinalIgnoreCase) || !File.Exists(v5Manifest)) return;
            LoadManifestFileLocked(v5Dir, v5Manifest, true);
        }

        private void LoadDialoguesLocked()
        {
            LoadDialoguesFromFileLocked(_dialoguesPath);
        }

        private void LoadDialoguesFromFileLocked(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            try
            {
                object parsed;
                if (!EcoJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out parsed)) return;
                Dictionary<string, object> root = EcoJson.AsObject(parsed);
                object listValue;
                if (!root.TryGetValue("dialogues", out listValue)) return;
                foreach (object raw in EcoJson.AsArray(listValue))
                {
                    Dictionary<string, object> d = EcoJson.AsObject(raw);
                    string id = EcoJson.GetString(d, "id", string.Empty);
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    DialogueDef def = new DialogueDef { Id = id, RequiresDead = EcoJson.GetBool(d, "requires_dead", false) };
                    object variantsValue;
                    if (d.TryGetValue("variants", out variantsValue))
                    {
                        foreach (object rawVariant in EcoJson.AsArray(variantsValue))
                        {
                            Dictionary<string, object> vo = EcoJson.AsObject(rawVariant);
                            VariantDef variant = new VariantDef { Variant = (int)EcoJson.GetDouble(vo, "variant", def.Variants.Count + 1) };
                            object turnsValue;
                            if (vo.TryGetValue("turns", out turnsValue))
                            {
                                foreach (object rawTurn in EcoJson.AsArray(turnsValue))
                                {
                                    Dictionary<string, object> to = EcoJson.AsObject(rawTurn);
                                    variant.Turns.Add(new TurnDef
                                    {
                                        Role = EcoJson.GetString(to, "role", string.Empty),
                                        Service = EcoJson.GetString(to, "service", string.Empty).ToLowerInvariant(),
                                        Prefer = EcoJson.GetString(to, "prefer", string.Empty),
                                        Emotion = EcoJson.GetString(to, "emotion", "routine"),
                                        Text = EcoJson.GetString(to, "text", string.Empty),
                                        PauseAfterMs = (int)EcoJson.GetDouble(to, "pause_after_ms", 700d)
                                    });
                                }
                            }
                            if (variant.Turns.Count > 0) def.Variants.Add(variant);
                        }
                    }
                    if (def.Variants.Count > 0)
                    {
                        DialogueDef existing;
                        if (!_dialogues.TryGetValue(id, out existing)) _dialogues[id] = def;
                        else
                        {
                            existing.RequiresDead |= def.RequiresDead;
                            foreach (VariantDef variant in def.Variants)
                                if (!existing.Variants.Exists(v => v.Variant == variant.Variant))
                                    existing.Variants.Add(variant);
                        }
                    }
                }
                _dialoguesAvailable = _dialogues.Count > 0;
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoDialogueRunner: error cargando dialogos: " + ex.Message);
            }
        }

        private void LoadManifestLocked()
        {
            _bankManifestPath = Path.IsPathRooted(_manifestFile) ? _manifestFile : Path.Combine(_bankPath, _manifestFile);
            LoadManifestFileLocked(_bankPath, _bankManifestPath, false);
        }

        private void LoadManifestFileLocked(string folder, string manifestPath, bool resolveAbsolutePath)
        {
            if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath)) return;
            try
            {
                object parsed;
                if (!EcoJson.TryParse(File.ReadAllText(manifestPath, Encoding.UTF8), out parsed)) return;
                Dictionary<string, object> root = EcoJson.AsObject(parsed);
                object entriesValue;
                if (!root.TryGetValue("entries", out entriesValue)) return;
                int dialogueTurns = 0;
                foreach (object raw in EcoJson.AsArray(entriesValue))
                {
                    Dictionary<string, object> o = EcoJson.AsObject(raw);
                    string dialogueId = EcoJson.GetString(o, "dialogue_id", string.Empty);
                    string file = EcoJson.GetString(o, "file", string.Empty);
                    string speaker = EcoJson.GetString(o, "speaker_id", string.Empty);
                    if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(speaker)) continue;
                    string service = EcoJson.GetString(o, "service", string.Empty).ToLowerInvariant();
                    _speakerService[speaker] = service;
                    if (string.IsNullOrWhiteSpace(dialogueId)) continue;
                    string resolved = resolveAbsolutePath && !Path.IsPathRooted(file) ? Path.Combine(folder, file) : string.Empty;
                    BankTurn turn = new BankTurn
                    {
                        File = file,
                        ResolvedPath = resolved,
                        DialogueId = dialogueId,
                        Variant = (int)EcoJson.GetDouble(o, "variant", 1),
                        TurnIndex = (int)EcoJson.GetDouble(o, "turn_index", 0),
                        Take = (int)EcoJson.GetDouble(o, "take", 1),
                        SpeakerId = speaker,
                        Service = service,
                        Role = EcoJson.GetString(o, "role", string.Empty),
                        Prefer = EcoJson.GetString(o, "prefer", string.Empty),
                        Emotion = EcoJson.GetString(o, "emotion", "routine"),
                        DspProfile = EcoJson.GetString(o, "dsp_profile", string.Empty),
                        Text = EcoJson.GetString(o, "text", string.Empty),
                        DurationMs = Math.Max(200, (int)EcoJson.GetDouble(o, "duration_ms", 1500d)),
                        PauseAfterMs = Math.Max(0, (int)EcoJson.GetDouble(o, "pause_after_ms", 600d))
                    };
                    List<BankTurn> list;
                    if (!_turnsByDialogue.TryGetValue(turn.DialogueId, out list)) { list = new List<BankTurn>(); _turnsByDialogue[turn.DialogueId] = list; }
                    list.Add(turn);
                    dialogueTurns++;
                }
                if (dialogueTurns > 0) _bankAvailable = true;
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoDialogueRunner: error cargando manifiesto: " + ex.Message);
            }
        }

        public bool HasDialogue(string dialogueId)
        {
            lock (_sync) return !string.IsNullOrWhiteSpace(dialogueId) && _dialogues.ContainsKey(dialogueId);
        }

        public List<string> GetDialogueIds()
        {
            lock (_sync) return new List<string>(_dialogues.Keys);
        }

        /// <summary>Returns the locked speaker for (incidentId, role) or null.</summary>
        public string GetLockedSpeaker(long incidentId, string role)
        {
            lock (_sync)
            {
                Dictionary<string, string> map;
                if (!_castingLocks.TryGetValue(incidentId, out map)) return null;
                string speaker;
                return map.TryGetValue(role ?? string.Empty, out speaker) ? speaker : null;
            }
        }

        /// <summary>Starts a dialogue matrix. Returns false when unknown, incoherent, on cooldown or busy.</summary>
        public bool Start(string dialogueId, long incidentId, bool pedIsDead, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(dialogueId)) return false;
            lock (_sync)
            {
                DialogueDef def;
                if (!_dialogues.TryGetValue(dialogueId, out def))
                {
                    if (_core != null) _core.Log.Warn("EcoDialogueRunner: matriz desconocida '" + dialogueId + "'.");
                    return false;
                }
                if (def.RequiresDead && !pedIsDead)
                {
                    if (_core != null) _core.Log.Info("EcoDialogueRunner: '" + dialogueId + "' rechazada (PedIsDead=false).");
                    return false;
                }
                string cooldownKey = incidentId.ToString(CultureInfo.InvariantCulture) + "|" + dialogueId;
                DateTime last;
                if (_cooldown.TryGetValue(cooldownKey, out last) && (nowUtc - last).TotalSeconds < DialogueCooldownSeconds) return false;
                if (IsGlobalBackupDialogue(dialogueId) && (nowUtc - _lastBackupDialogueUtc).TotalSeconds < GlobalDialogueCooldownSeconds) return false;
                if (!_bankAvailable) return false;
                List<BankTurn> bankTurns;
                if (!_turnsByDialogue.TryGetValue(dialogueId, out bankTurns) || bankTurns.Count == 0) return false;
                bool critical = string.Equals(dialogueId, "pol_officer_panic", StringComparison.OrdinalIgnoreCase);
                if (IsPlaying && !critical)
                {
                    if (!string.Equals(_activeDialogueId, dialogueId, StringComparison.OrdinalIgnoreCase))
                    {
                        _pendingNext = new QueuedDialogueRequest
                        {
                            DialogueId = dialogueId,
                            IncidentId = incidentId,
                            PedIsDead = pedIsDead,
                            ExpiresUtc = nowUtc.AddSeconds(12)
                        };
                    }
                    return false;
                }
                if (critical)
                {
                    // Barge-in: cut the Dispatch bus and drop queued turns.
                    IEcoAudioBridge audio = LspdfrBridge.Audio;
                    if (audio != null) { try { audio.StopBus(EcoAudioBus.Dispatch); } catch { } }
                    _queue.Clear();
                    _pendingNext = null;
                    _activeDialogueId = string.Empty;
                    _criticalActive = true;
                }
                else
                {
                    _criticalActive = false;
                }
                return StartLocked(def, bankTurns, dialogueId, incidentId, critical, nowUtc);
            }
        }

        private bool StartLocked(DialogueDef def, List<BankTurn> bankTurns, string dialogueId, long incidentId, bool critical, DateTime nowUtc)
        {
            int variantNumber = ChooseVariantLocked(def, dialogueId, incidentId);
            string cooldownKey = incidentId.ToString(CultureInfo.InvariantCulture) + "|" + dialogueId;
            _cooldown[cooldownKey] = nowUtc;
            if (IsGlobalBackupDialogue(dialogueId)) _lastBackupDialogueUtc = nowUtc;
            if (_cooldown.Count > 512) _cooldown.Clear();
            _activeIncidentId = incidentId;
            _activeDialogueId = dialogueId;
            _lastVariant = variantNumber;
            _nextTurnUtc = nowUtc;
            QueueVariantLocked(def, bankTurns, variantNumber, incidentId, critical, nowUtc);
            if (_queue.Count == 0)
            {
                _activeDialogueId = string.Empty;
                return false;
            }
            if (_core != null)
                _core.Log.Info("EcoDialogueRunner: " + dialogueId + " v" + variantNumber + " incidente " + incidentId + " (" + _queue.Count + " turnos, " + (critical ? "Critical" : "Dispatch") + ").");
            return true;
        }

        private static bool IsGlobalBackupDialogue(string id)
        {
            return string.Equals(id, "pol_backup_responding", StringComparison.OrdinalIgnoreCase);
        }

        private int ChooseVariantLocked(DialogueDef def, string dialogueId, long incidentId)
        {
            Queue<string> recent;
            if (!_recentVariants.TryGetValue(dialogueId, out recent)) { recent = new Queue<string>(); _recentVariants[dialogueId] = recent; }
            long seed = Math.Abs(incidentId) + (long)(DateTime.UtcNow.Ticks & 0xffff);
            int start = (int)(seed % def.Variants.Count);
            int chosen = def.Variants[start].Variant;
            string previous = recent.Count > 0 ? new List<string>(recent)[recent.Count - 1] : null;
            int fallback = chosen;
            bool found = false;
            for (int attempt = 0; attempt < def.Variants.Count; attempt++)
            {
                int idx = (start + attempt) % def.Variants.Count;
                int candidate = def.Variants[idx].Variant;
                string key = dialogueId + "#" + candidate;
                if (key == previous && def.Variants.Count > 1) continue;
                fallback = candidate;
                if (!recent.Contains(key)) { chosen = candidate; found = true; break; }
            }
            if (!found) chosen = fallback;
            recent.Enqueue(dialogueId + "#" + chosen);
            while (recent.Count > LruSize) recent.Dequeue();
            return chosen;
        }

        private void QueueVariantLocked(DialogueDef def, List<BankTurn> bankTurns, int variantNumber, long incidentId, bool critical, DateTime nowUtc)
        {
            VariantDef variant = null;
            for (int i = 0; i < def.Variants.Count; i++) if (def.Variants[i].Variant == variantNumber) { variant = def.Variants[i]; break; }
            if (variant == null) variant = def.Variants[0];
            Dictionary<string, string> locks;
            if (!_castingLocks.TryGetValue(incidentId, out locks)) { locks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); _castingLocks[incidentId] = locks; }
            int queued = 0;
            for (int ti = 0; ti < variant.Turns.Count; ti++)
            {
                TurnDef turn = variant.Turns[ti];
                List<BankTurn> takes = new List<BankTurn>();
                for (int i = 0; i < bankTurns.Count; i++)
                {
                    BankTurn bt = bankTurns[i];
                    if (bt.Variant != variantNumber || bt.TurnIndex != ti) continue;
                    if (!string.Equals(bt.Service, turn.Service, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals(bt.Role, turn.Role, StringComparison.OrdinalIgnoreCase)) continue;
                    takes.Add(bt);
                }
                if (takes.Count == 0) continue;
                BankTurn chosen = PickTakeLocked(locks, turn, takes);
                string path = !string.IsNullOrWhiteSpace(chosen.ResolvedPath) ? chosen.ResolvedPath : (Path.IsPathRooted(chosen.File) ? chosen.File : Path.Combine(_bankPath, chosen.File));
                if (!File.Exists(path))
                {
                    if (_core != null) _core.Log.Warn("EcoDialogueRunner: falta WAV " + path);
                    continue;
                }
                _queue.Enqueue(new QueuedTurn { Entry = chosen, Path = path, Critical = critical, IncidentId = incidentId });
                queued++;
            }
        }

        private BankTurn PickTakeLocked(Dictionary<string, string> locks, TurnDef turn, List<BankTurn> takes)
        {
            string locked;
            if (locks.TryGetValue(turn.Role, out locked))
            {
                for (int i = 0; i < takes.Count; i++)
                    if (string.Equals(takes[i].SpeakerId, locked, StringComparison.OrdinalIgnoreCase)) return takes[i];
            }
            // No lock yet (or no take for the locked voice): rotate speakers of the service pool (LRU).
            string poolKey = turn.Service + "|" + (turn.Prefer ?? string.Empty);
            Queue<string> rotation;
            if (!_speakerRotation.TryGetValue(poolKey, out rotation)) { rotation = new Queue<string>(); _speakerRotation[poolKey] = rotation; }
            BankTurn pick = takes[0];
            for (int i = 0; i < takes.Count; i++)
            {
                if (!rotation.Contains(takes[i].SpeakerId)) { pick = takes[i]; break; }
            }
            if (!locks.ContainsKey(turn.Role)) locks[turn.Role] = pick.SpeakerId;
            if (!rotation.Contains(pick.SpeakerId))
            {
                rotation.Enqueue(pick.SpeakerId);
                while (rotation.Count > 12) rotation.Dequeue();
            }
            return pick;
        }

        /// <summary>Advances the conversation using the real clock. Never sleeps and never blocks.</summary>
        public void Tick(DateTime nowUtc)
        {
            lock (_sync)
            {
                if (_queue.Count == 0)
                {
                    if (!string.IsNullOrEmpty(_activeDialogueId))
                    {
                        if (nowUtc < _nextTurnUtc) return;
                        ReleaseLocksLocked(_activeIncidentId);
                        _activeDialogueId = string.Empty;
                        _activeIncidentId = 0;
                        _criticalActive = false;
                    }
                    if (_pendingNext != null)
                    {
                        QueuedDialogueRequest pending = _pendingNext;
                        _pendingNext = null;
                        DialogueDef pDef;
                        List<BankTurn> pTurns;
                        if (pending.ExpiresUtc > nowUtc && _dialogues.TryGetValue(pending.DialogueId, out pDef)
                            && (!pDef.RequiresDead || pending.PedIsDead)
                            && _turnsByDialogue.TryGetValue(pending.DialogueId, out pTurns) && pTurns.Count > 0)
                        {
                            StartLocked(pDef, pTurns, pending.DialogueId, pending.IncidentId, false, nowUtc);
                        }
                    }
                    if (_queue.Count == 0) return;
                }
                if (nowUtc < _nextTurnUtc) return;
                IEcoAudioBridge audio = LspdfrBridge.Audio;
                if (audio == null) return;
                QueuedTurn turn = _queue.Dequeue();
                BankTurn e = turn.Entry;
                string profile = e.DspProfile ?? string.Empty;
                bool ptt = DialogueDsp.UsesPtt(profile);
                EcoAudioBus bus = turn.Critical ? EcoAudioBus.Critical : EcoAudioBus.Dispatch;
                int duration = Math.Max(200, e.DurationMs);
                audio.PlayCue(e.File, turn.Path, bus, 10000, duration, ptt, profile);
                _nextTurnUtc = nowUtc.AddMilliseconds(duration + Math.Max(0, e.PauseAfterMs));
                if (_core != null)
                    _core.Log.Info("EcoDialogueRunner: " + e.DialogueId + "/v" + e.Variant + "/t" + e.TurnIndex + " -> " + e.File + " [" + e.SpeakerId + ", " + profile + ", " + bus + "]");
                if (_queue.Count == 0)
                {
                    // Last turn started; locks stay until the final duration elapses (checked on next Tick).
                    _activeIncidentId = turn.IncidentId;
                }
            }
        }

        /// <summary>Immediately drops the active conversation (used on unload).</summary>
        public void StopAll()
        {
            lock (_sync)
            {
                IEcoAudioBridge audio = LspdfrBridge.Audio;
                if (audio != null) { try { audio.StopBus(EcoAudioBus.Dispatch); } catch { } }
                _queue.Clear();
                _pendingNext = null;
                ReleaseLocksLocked(_activeIncidentId);
                _activeDialogueId = string.Empty;
                _activeIncidentId = 0;
                _criticalActive = false;
            }
        }

        private void ReleaseLocksLocked(long incidentId)
        {
            if (incidentId != 0) _castingLocks.Remove(incidentId);
        }

        /// <summary>Releases the VoiceCastingLock of a finished incident and returns its mapping.</summary>
        public Dictionary<string, string> ReleaseIncident(long incidentId)
        {
            lock (_sync)
            {
                Dictionary<string, string> map;
                if (!_castingLocks.TryGetValue(incidentId, out map)) return new Dictionary<string, string>();
                _castingLocks.Remove(incidentId);
                return new Dictionary<string, string>(map);
            }
        }
    }
}
