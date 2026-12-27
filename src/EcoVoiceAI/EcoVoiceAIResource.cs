using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoVoiceAI
{
    /// <summary>Voice dispatch and suspect interrogation. Offline rule mode by default; optional HTTP LLM with strict timeout and automatic fallback.</summary>
    public sealed class EcoVoiceAIResource : IEcoResource
    {
        private sealed class VoiceRequest
        {
            public string Kind;
            public string SuspectId;
            public string Text;
        }

        private sealed class VoiceReply
        {
            public string Kind;
            public string SuspectId;
            public string Text;
            public string ActionType;
            public string ActionArgument;
        }

        private readonly object _sync = new object();
        private readonly ConcurrentQueue<VoiceRequest> _requests = new ConcurrentQueue<VoiceRequest>();
        private readonly ConcurrentQueue<VoiceReply> _replies = new ConcurrentQueue<VoiceReply>();
        private readonly Dictionary<string, InterrogationEngine> _engines = new Dictionary<string, InterrogationEngine>(StringComparer.OrdinalIgnoreCase);
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _mode = "offline";
        private string _endpoint = string.Empty;
        private string _model = string.Empty;
        private string _apiFormat = "openai";
        private int _timeoutMs = 4000;
        private OfflineRuleProvider _offline;
        private VoiceAiService _service;
        private ISpeechToTextProvider _stt;
        private ITextToSpeechProvider _tts;

        public string ResourceName { get { return "EcoVoiceAI"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public string Mode { get { return _mode; } }
        public VoiceAiService Service { get { return _service; } }
        public ISpeechToTextProvider SpeechToText { get { return _stt; } }
        public ITextToSpeechProvider TextToSpeech { get { return _tts; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            _offline = new OfflineRuleProvider(core.ResourceDirectory);
            _stt = new SilentSpeechToTextProvider();
            _tts = new SilentTextToSpeechProvider();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Log.Info("EcoVoiceAI ready (mode " + _mode + ", offline provider activo).");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            lock (_sync) { _engines.Clear(); }
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                VoiceRequest request;
                int processed = 0;
                while (processed < 4 && _requests.TryDequeue(out request))
                {
                    processed++;
                    if (string.Equals(_mode, "http", StringComparison.OrdinalIgnoreCase))
                    {
                        VoiceRequest captured = request;
                        Task.Run(delegate { ProcessRequest(captured); });
                    }
                    else ProcessRequest(request);
                }
                VoiceReply reply;
                int printed = 0;
                while (printed < 8 && _replies.TryDequeue(out reply))
                {
                    printed++;
                    DeliverReply(reply);
                }
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoVoiceAI tick: " + ex.Message);
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _mode = string.Equals(_config.GetString("mode", "offline"), "http", StringComparison.OrdinalIgnoreCase) ? "http" : "offline";
            _endpoint = _config.GetString("llmEndpoint", string.Empty);
            _model = _config.GetString("llmModel", string.Empty);
            _apiFormat = _config.GetString("llmApiFormat", "openai");
            _timeoutMs = _config.GetInt("timeoutMs", 4000, 200, 60000);
            HttpLlmProvider http = _mode == "http" && !string.IsNullOrWhiteSpace(_endpoint)
                ? new HttpLlmProvider(_endpoint, _model, _apiFormat, _timeoutMs, _core != null ? _core.Log : null)
                : null;
            _service = new VoiceAiService(_core != null ? _core.Log : null, _mode, _offline, http);
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            string command = (evt.Command ?? string.Empty).ToLowerInvariant();
            string arg = (evt.Argument ?? string.Empty).Trim();
            if (command == "voice")
            {
                if (arg.Length == 0) { EcoOutput.Print("[EcoVoiceAI] Uso: eco voice <orden en español o inglés> (ej. 'eco voice estado 10-8')."); return; }
                _requests.Enqueue(new VoiceRequest { Kind = "dispatch", Text = arg });
                return;
            }
            if (command == "interrogate")
            {
                string[] tokens = arg.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length < 2) { EcoOutput.Print("[EcoVoiceAI] Uso: eco interrogate <documento> <pregunta>"); return; }
                _requests.Enqueue(new VoiceRequest { Kind = "interrogate", SuspectId = tokens[0].Trim().ToUpperInvariant(), Text = tokens[1].Trim() });
            }
        }

        private void ProcessRequest(VoiceRequest request)
        {
            try
            {
                if (request == null || _service == null) return;
                if (request.Kind == "dispatch")
                {
                    VoiceIntent intent = _service.InterpretDispatch(request.Text);
                    _replies.Enqueue(new VoiceReply { Kind = "dispatch", Text = intent.Response, ActionType = intent.Type, ActionArgument = intent.Argument });
                    return;
                }
                if (request.Kind == "interrogate")
                {
                    InterrogationEngine engine;
                    lock (_sync)
                    {
                        if (!_engines.TryGetValue(request.SuspectId, out engine))
                        {
                            engine = new InterrogationEngine(_core.Database, request.SuspectId);
                            _engines[request.SuspectId] = engine;
                        }
                    }
                    string reply = _service.Interrogate(engine, request.Text);
                    _replies.Enqueue(new VoiceReply { Kind = "interrogate", SuspectId = request.SuspectId, Text = reply });
                }
            }
            catch (Exception ex)
            {
                if (_core != null) { try { _core.Log.Warn("EcoVoiceAI no pudo procesar la petición: " + ex.Message); } catch { } }
            }
        }

        private void DeliverReply(VoiceReply reply)
        {
            if (reply == null) return;
            if (reply.Kind == "dispatch")
            {
                if (reply.ActionType == "status" && !string.IsNullOrWhiteSpace(reply.ActionArgument))
                    _core.Events.Publish(new ConsoleCommandEvent("status", reply.ActionArgument));
                else if (reply.ActionType == "plate" && !string.IsNullOrWhiteSpace(reply.ActionArgument))
                    _core.Events.Publish(new ConsoleCommandEvent("plate", reply.ActionArgument));
                else if (reply.ActionType == "backup")
                {
                    EcoBackupResponseType responseType = string.Equals(reply.ActionArgument, "Code2", StringComparison.OrdinalIgnoreCase) ? EcoBackupResponseType.Code2 : EcoBackupResponseType.Code3;
                    EcoVector3 position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
                    string error;
                    bool ok = LspdfrBridge.RequestBackup(position, responseType, EcoBackupUnitType.LocalUnit, out error);
                    if (!ok && _core != null) _core.Log.Warn("EcoVoiceAI: no se pudo solicitar refuerzos (" + (error ?? "sin unidad") + ").");
                }
                EcoOutput.Print("[EcoVoiceAI] " + reply.Text);
                _core.Events.Publish(new NotificationEvent("EcoVoiceAI", reply.Text, NotificationLevel.Info));
                return;
            }
            string message = "Sospechoso " + reply.SuspectId + ": " + reply.Text;
            EcoOutput.Print("[EcoVoiceAI] " + message);
            _core.Events.Publish(new NotificationEvent("Interrogatorio " + reply.SuspectId, reply.Text, NotificationLevel.Info));
        }
    }
}
