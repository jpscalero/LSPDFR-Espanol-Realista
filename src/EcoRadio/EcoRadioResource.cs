using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoRadio
{
    /// <summary>10-code unit status state machine with automatic siren cutout and optional WAV cues.</summary>
    public sealed class EcoRadioResource : IEcoResource
    {
        private sealed class StatusDefinition
        {
            public string Id;
            public string Label;
            public string Code;
            public string Cue;
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, StatusDefinition> _statuses = new Dictionary<string, StatusDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _cycle = new List<string>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _unitId = "1-ADAM-12";
        private string _initialStatus = "OffDuty";
        private EcoKey _toggleKey = EcoKey.None;
        private bool _automaticSirenCutout = true;
        private int _code4AutoSeconds = 3;
        private int _panicAutoSeconds = 20;
        private string _currentStatus = "OffDuty";
        private string _currentCode = "10-42";
        private DateTime _code4SinceUtc = DateTime.MinValue;
        private DateTime _panicSinceUtc = DateTime.MinValue;
        private bool _sirenCutoutApplied;
        private DateTime _nextSirenCheck = DateTime.MinValue;
        private bool _firstConfig = true;

        public string ResourceName { get { return "EcoRadio"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        /// <summary>Current status id (OffDuty, OnDuty, Available, Busy, EnRoute, OnScene, Code4, Panic).</summary>
        public string CurrentStatus { get { lock (_sync) return _currentStatus; } }
        public string CurrentStatusCode { get { lock (_sync) return _currentCode; } }
        public string UnitId { get { lock (_sync) return _unitId; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<PlayerOnDutyChangedEvent>(OnDutyChanged);
            core.Events.Subscribe<CalloutStartedEvent>(OnCalloutStarted);
            core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted);
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Log.Info("EcoRadio ready. Unit " + _unitId + " status " + _currentStatus + " (" + _currentCode + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                if (_toggleKey != EcoKey.None && LspdfrBridge.IsKeyPressed(_toggleKey)) CycleStatus();
                UpdateTimedTransitions();
                UpdateAutomaticSirenCutout();
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoRadio tick: " + ex.Message);
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void LoadContent()
        {
            _statuses.Clear();
            _cycle.Clear();
            object parsed = EcoContent.LoadJson(typeof(EcoRadioResource).Assembly, _core != null ? _core.ResourceDirectory : null, "data/radio.json", "EcoCore.Resources.EcoRadio.data.radio.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            object statusesValue;
            if (root.TryGetValue("statuses", out statusesValue))
            {
                foreach (object item in EcoJson.AsArray(statusesValue))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(item);
                    StatusDefinition def = new StatusDefinition
                    {
                        Id = EcoJson.GetString(obj, "id"),
                        Label = EcoJson.GetString(obj, "label"),
                        Code = EcoJson.GetString(obj, "code"),
                        Cue = EcoJson.GetString(obj, "cue")
                    };
                    if (!string.IsNullOrWhiteSpace(def.Id)) _statuses[def.Id] = def;
                }
            }
            object cycleValue;
            if (root.TryGetValue("cycle", out cycleValue))
            {
                foreach (object item in EcoJson.AsArray(cycleValue))
                {
                    string id = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(id)) _cycle.Add(id.Trim());
                }
            }
            if (_statuses.Count == 0)
            {
                string[] ids = { "OffDuty", "OnDuty", "Available", "Busy", "EnRoute", "OnScene", "Code4", "Panic" };
                for (int i = 0; i < ids.Length; i++) _statuses[ids[i]] = new StatusDefinition { Id = ids[i], Label = ids[i], Code = string.Empty, Cue = string.Empty };
            }
            if (_cycle.Count == 0) _cycle.AddRange(new[] { "OnDuty", "Available", "Busy", "EnRoute", "OnScene", "Code4" });
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _unitId = _config.GetString("unitId", "1-ADAM-12");
            _initialStatus = _config.GetString("initialStatus", "OffDuty");
            _toggleKey = EcoKeys.Parse(_config.GetString("toggleKey", "None"), EcoKey.None);
            _automaticSirenCutout = _config.GetBool("automaticSirenCutout", true);
            _code4AutoSeconds = _config.GetInt("code4AutoAvailableSeconds", 3, 0, 600);
            _panicAutoSeconds = _config.GetInt("panicAutoResetSeconds", 20, 0, 600);
            if (_firstConfig)
            {
                _firstConfig = false;
                StatusDefinition initial = FindStatus(_initialStatus) ?? FindStatus("OffDuty");
                if (initial != null)
                {
                    _currentStatus = initial.Id;
                    _currentCode = ResolveCode(initial);
                }
            }
            else
            {
                StatusDefinition current = FindStatus(_currentStatus);
                if (current != null) _currentCode = ResolveCode(current);
            }
        }

        private StatusDefinition FindStatus(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string value = input.Trim();
            StatusDefinition def;
            if (_statuses.TryGetValue(value, out def)) return def;
            IEcoProfile profile = _core != null ? _core.Profile : null;
            foreach (KeyValuePair<string, StatusDefinition> pair in _statuses)
            {
                StatusDefinition candidate = pair.Value;
                if (!string.IsNullOrEmpty(candidate.Label) && string.Equals(candidate.Label, value, StringComparison.OrdinalIgnoreCase)) return candidate;
                string code = ResolveCode(candidate);
                if (!string.IsNullOrEmpty(code) && string.Equals(code, value, StringComparison.OrdinalIgnoreCase)) return candidate;
                if (profile != null)
                {
                    string profileCode = profile.GetDutyCode(candidate.Id);
                    if (!string.IsNullOrEmpty(profileCode) && string.Equals(profileCode, value, StringComparison.OrdinalIgnoreCase)) return candidate;
                }
                if (string.Equals(candidate.Id, value.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase)) return candidate;
            }
            if (string.Equals(value, "10-99", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "panico", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "panic", StringComparison.OrdinalIgnoreCase)) return FindStatus("Panic");
            if (string.Equals(value, "code4", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "code 4", StringComparison.OrdinalIgnoreCase)) return FindStatus("Code4");
            return null;
        }

        private string ResolveCode(StatusDefinition def)
        {
            IEcoProfile profile = _core != null ? _core.Profile : null;
            if (profile != null)
            {
                string profileCode = profile.GetDutyCode(def.Id);
                if (!string.IsNullOrWhiteSpace(profileCode)) return profileCode;
            }
            if (!string.IsNullOrWhiteSpace(def.Code)) return def.Code;
            return string.Empty;
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            if (command != "status" && command != "radio") return;
            string argument = (evt.Argument ?? string.Empty).Trim();
            if (argument.Length == 0)
            {
                string statusNow;
                string codeNow;
                lock (_sync) { statusNow = _currentStatus; codeNow = _currentCode; }
                EcoOutput.Print("[EcoRadio] Unidad " + _unitId + ": " + statusNow + " (" + codeNow + "). Uso: eco status <estado|codigo> (disponible, 10-8, en ruta, 10-97, code4, 10-99, ...)");
                return;
            }
            StatusDefinition def = FindStatus(argument);
            if (def == null)
            {
                EcoOutput.Print("[EcoRadio] Estado desconocido '" + argument + "'. Estados: OffDuty, OnDuty, Available, Busy, EnRoute, OnScene, Code4, Panic (o códigos 10-42, 10-41, 10-8, 10-6, 10-97, 10-23, 10-4, 10-99).");
                return;
            }
            SetStatus(def.Id, "console");
        }

        public void CycleStatus()
        {
            string next;
            lock (_sync)
            {
                if (string.Equals(_currentStatus, "OffDuty", StringComparison.OrdinalIgnoreCase)) next = "OnDuty";
                else if (string.Equals(_currentStatus, "Panic", StringComparison.OrdinalIgnoreCase)) next = "Available";
                else
                {
                    int index = _cycle.FindIndex(delegate(string id) { return string.Equals(id, _currentStatus, StringComparison.OrdinalIgnoreCase); });
                    next = index >= 0 ? _cycle[(index + 1) % _cycle.Count] : "Available";
                }
            }
            SetStatus(next, "key");
        }

        public bool SetStatus(string statusId, string reason)
        {
            StatusDefinition def = FindStatus(statusId);
            if (def == null) return false;
            string previous;
            string code;
            lock (_sync)
            {
                previous = _currentStatus;
                if (string.Equals(previous, def.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(_currentCode, ResolveCode(def), StringComparison.OrdinalIgnoreCase)) return true;
                _currentStatus = def.Id;
                _currentCode = ResolveCode(def);
                if (string.Equals(def.Id, "Code4", StringComparison.OrdinalIgnoreCase)) _code4SinceUtc = DateTime.UtcNow; else _code4SinceUtc = DateTime.MinValue;
                if (string.Equals(def.Id, "Panic", StringComparison.OrdinalIgnoreCase)) _panicSinceUtc = DateTime.UtcNow; else _panicSinceUtc = DateTime.MinValue;
                code = _currentCode;
            }
            if (_core != null)
            {
                _core.Events.Publish(new UnitStatusChangedEvent(_unitId, def.Id, code, previous));
                _core.Log.Info("Unidad " + _unitId + ": " + previous + " -> " + def.Id + " (" + code + ")" + (string.IsNullOrWhiteSpace(reason) ? string.Empty : " [" + reason + "]"));
            }
            string radioAction = null;
            if (string.Equals(def.Id, "EnRoute", StringComparison.OrdinalIgnoreCase)) radioAction = "enroute";
            else if (string.Equals(def.Id, "OnScene", StringComparison.OrdinalIgnoreCase)) radioAction = "arrive";
            else if (string.Equals(def.Id, "Code4", StringComparison.OrdinalIgnoreCase)) radioAction = "clear";
            else if (string.Equals(def.Id, "Panic", StringComparison.OrdinalIgnoreCase)) radioAction = "panic";
            if (radioAction != null) PublishRadio(radioAction, string.Equals(radioAction, "panic", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(def.Cue)) LspdfrBridge.PlayRadioAudioCue(def.Cue);
            if (LspdfrBridge.IsInstalled) EcoOutput.Notify("~b~[EcoRadio]~w~ " + _unitId + " " + code + " - " + def.Id);
            return true;
        }

        private void PublishRadio(string action, bool panic)
        {
            if (_core == null || string.IsNullOrWhiteSpace(action)) return;
            try
            {
                EcoVector3 position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
                _core.Events.Publish(new EmergencyRadioEvent(0, "police", action, panic, 0d, false, false, false, position, false));
            }
            catch { }
        }

        private void UpdateTimedTransitions()
        {
            DateTime now = DateTime.UtcNow;
            bool expireCode4;
            bool expirePanic;
            lock (_sync)
            {
                expireCode4 = _code4AutoSeconds > 0 && string.Equals(_currentStatus, "Code4", StringComparison.OrdinalIgnoreCase) && _code4SinceUtc != DateTime.MinValue &&
                    (now - _code4SinceUtc).TotalSeconds >= _code4AutoSeconds;
                expirePanic = _panicAutoSeconds > 0 && string.Equals(_currentStatus, "Panic", StringComparison.OrdinalIgnoreCase) && _panicSinceUtc != DateTime.MinValue &&
                    (now - _panicSinceUtc).TotalSeconds >= _panicAutoSeconds;
            }
            if (expireCode4) SetStatus("Available", "code4-auto");
            if (expirePanic) SetStatus("Available", "panic-auto-reset");
        }

        private void UpdateAutomaticSirenCutout()
        {
            DateTime now=DateTime.UtcNow;
            if (now<_nextSirenCheck) return;
            _nextSirenCheck=now.AddMilliseconds(500);
            if (!_automaticSirenCutout) { _sirenCutoutApplied = false; return; }
            bool sirenOn = LspdfrBridge.IsPlayerVehicleSirenOn;
            if (!sirenOn) { _sirenCutoutApplied = false; return; }
            if (_sirenCutoutApplied) return;
            bool inVehicle = LspdfrBridge.World != null && LspdfrBridge.World.IsPlayerInVehicle;
            float speed = LspdfrBridge.GetPlayerVehicleSpeedMps();
            bool parked = !inVehicle || speed <= 0.5f;
            if (!parked) return;
            if (LspdfrBridge.SetPlayerVehicleSirenSilent(true))
            {
                _sirenCutoutApplied = true;
                if (_core != null) _core.Log.Info("AutomaticSirenCutout: sirena silenciada (vehículo aparcado o agente a pie).");
            }
        }

        private void OnDutyChanged(PlayerOnDutyChangedEvent evt)
        {
            if (!_enabled || evt == null) return;
            string status = CurrentStatus;
            if (evt.OnDuty)
            {
                if (string.Equals(status, "OffDuty", StringComparison.OrdinalIgnoreCase) || string.Equals(status, "OnDuty", StringComparison.OrdinalIgnoreCase))
                    SetStatus("OnDuty", "duty-on");
            }
            else SetStatus("OffDuty", "duty-off");
        }

        private void OnCalloutStarted(CalloutStartedEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (string.Equals(CurrentStatus, "OffDuty", StringComparison.OrdinalIgnoreCase)) return;
            SetStatus("EnRoute", "callout-started");
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            if (!_enabled || evt == null) return;
            string status = CurrentStatus;
            if (string.Equals(status, "OffDuty", StringComparison.OrdinalIgnoreCase) || string.Equals(status, "Panic", StringComparison.OrdinalIgnoreCase)) return;
            SetStatus("Code4", "callout-completed");
        }
    }
}
