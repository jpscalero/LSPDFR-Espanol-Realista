using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoVoiceAI
{
    /// <summary>Optional OpenAI-compatible / Gemini HTTP LLM adapter. API key is read only from ECOCORE_AI_API_KEY and never logged.</summary>
    public sealed class HttpLlmProvider : ILlmProvider
    {
        public const string ApiKeyEnvironmentVariable = "ECOCORE_AI_API_KEY";
        private readonly string _endpoint;
        private readonly string _model;
        private readonly string _apiFormat;
        private readonly int _timeoutMs;
        private readonly IEcoLogger _log;

        public HttpLlmProvider(string endpoint, string model, string apiFormat, int timeoutMs, IEcoLogger log)
        {
            _endpoint = (endpoint ?? string.Empty).Trim();
            _model = (model ?? string.Empty).Trim();
            _apiFormat = string.Equals(apiFormat, "gemini", StringComparison.OrdinalIgnoreCase) ? "gemini" : "openai";
            _timeoutMs = Math.Max(200, Math.Min(60000, timeoutMs));
            _log = log;
        }

        public string Name { get { return _apiFormat == "gemini" ? "http-gemini" : "http-openai-compatible"; } }

        public string Complete(IReadOnlyList<VoiceMessage> messages, string systemPrompt)
        {
            try
            {
                string apiKey = Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable);
                if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(_endpoint)) return null;
                string url = _endpoint;
                string body;
                if (_apiFormat == "gemini")
                {
                    if (url.IndexOf("key=", StringComparison.OrdinalIgnoreCase) < 0)
                        url += (url.IndexOf('?') >= 0 ? "&" : "?") + "key=" + Uri.EscapeDataString(apiKey);
                    StringBuilder prompt = new StringBuilder();
                    if (!string.IsNullOrEmpty(systemPrompt)) prompt.Append(systemPrompt).Append("\n");
                    for (int i = 0; i < messages.Count; i++) prompt.Append(messages[i].Role).Append(": ").Append(messages[i].Content).Append("\n");
                    Dictionary<string, object> part = new Dictionary<string, object> { { "text", prompt.ToString() } };
                    Dictionary<string, object> content = new Dictionary<string, object> { { "role", "user" }, { "parts", new object[] { part } } };
                    Dictionary<string, object> root = new Dictionary<string, object> { { "contents", new object[] { content } } };
                    body = EcoJson.Serialize(root);
                }
                else
                {
                    List<object> messageList = new List<object>();
                    if (!string.IsNullOrEmpty(systemPrompt)) messageList.Add(new Dictionary<string, object> { { "role", "system" }, { "content", systemPrompt } });
                    for (int i = 0; i < messages.Count; i++)
                        if (messages[i] != null) messageList.Add(new Dictionary<string, object> { { "role", messages[i].Role }, { "content", messages[i].Content } });
                    Dictionary<string, object> root = new Dictionary<string, object> { { "model", _model }, { "messages", messageList } };
                    body = EcoJson.Serialize(root);
                }

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "POST";
                request.ContentType = "application/json";
                request.Timeout = _timeoutMs;
                request.ReadWriteTimeout = _timeoutMs;
                request.UserAgent = "EcoSystem-EcoVoiceAI/1.0";
                if (_apiFormat != "gemini") request.Headers["Authorization"] = "Bearer " + apiKey;
                byte[] payload = Encoding.UTF8.GetBytes(body);
                request.ContentLength = payload.Length;
                using (Stream stream = request.GetRequestStream()) stream.Write(payload, 0, payload.Length);
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    string text = reader.ReadToEnd();
                    object parsed;
                    if (!EcoJson.TryParse(text, out parsed)) return null;
                    Dictionary<string, object> root = EcoJson.AsObject(parsed);
                    if (_apiFormat == "gemini")
                    {
                        object candidatesValue;
                        if (!root.TryGetValue("candidates", out candidatesValue)) return null;
                        List<object> candidates = EcoJson.AsArray(candidatesValue);
                        if (candidates.Count == 0) return null;
                        Dictionary<string, object> contentObj = EcoJson.AsObject(EcoJson.AsObject(candidates[0]).ContainsKey("content") ? EcoJson.AsObject(candidates[0])["content"] : null);
                        List<object> parts = EcoJson.AsArray(contentObj.ContainsKey("parts") ? contentObj["parts"] : null);
                        if (parts.Count == 0) return null;
                        string result = EcoJson.GetString(EcoJson.AsObject(parts[0]), "text").Trim();
                        return result.Length > 0 ? result : null;
                    }
                    object choicesValue;
                    if (!root.TryGetValue("choices", out choicesValue)) return null;
                    List<object> choices = EcoJson.AsArray(choicesValue);
                    if (choices.Count == 0) return null;
                    Dictionary<string, object> first = EcoJson.AsObject(choices[0]);
                    Dictionary<string, object> message = EcoJson.AsObject(first.ContainsKey("message") ? first["message"] : null);
                    string reply = EcoJson.GetString(message, "content").Trim();
                    return reply.Length > 0 ? reply : null;
                }
            }
            catch (Exception ex)
            {
                if (_log != null) { try { _log.Debug("EcoVoiceAI HTTP no disponible; se usa el modo offline: " + ex.Message); } catch { } }
                return null;
            }
        }
    }

    /// <summary>Orchestrates offline or optional HTTP responses with automatic degradation to offline.</summary>
    public sealed class VoiceAiService
    {
        private readonly OfflineRuleProvider _offline;
        private readonly ILlmProvider _http;
        private readonly bool _useHttp;
        private readonly IEcoLogger _log;

        public VoiceAiService(IEcoLogger log, string mode, OfflineRuleProvider offline, ILlmProvider httpProvider)
        {
            _log = log;
            _offline = offline ?? new OfflineRuleProvider();
            _http = httpProvider;
            _useHttp = string.Equals(mode, "http", StringComparison.OrdinalIgnoreCase) && httpProvider != null;
        }

        public bool LastDispatchUsedHttp { get; private set; }
        public bool LastInterrogationUsedHttp { get; private set; }
        public OfflineRuleProvider Offline { get { return _offline; } }
        public ILlmProvider HttpProvider { get { return _http; } }

        public VoiceIntent InterpretDispatch(string text)
        {
            VoiceIntent intent = _offline.ParseIntent(text);
            LastDispatchUsedHttp = false;
            if (_useHttp && !string.IsNullOrWhiteSpace(text))
            {
                string reply = _http.Complete(new[] { new VoiceMessage("user", text) }, "You are a police dispatcher. Reply in one short sentence.");
                if (!string.IsNullOrWhiteSpace(reply)) { intent.Response = reply.Trim(); LastDispatchUsedHttp = true; }
            }
            return intent;
        }

        public string Interrogate(InterrogationEngine engine, string question)
        {
            if (engine == null) return string.Empty;
            string offlineReply = engine.Ask(question);
            LastInterrogationUsedHttp = false;
            if (_useHttp)
            {
                string system = "You are a suspect in a police interrogation. Stay in character and answer briefly. Suspect id: " + engine.SuspectId + ". Evidence items: " + engine.LastEvidenceCount + ", active warrants: " + engine.LastWarrantCount + ". Phase: " + engine.CurrentPhase + ".";
                string reply = _http.Complete(engine.History, system);
                if (!string.IsNullOrWhiteSpace(reply)) { LastInterrogationUsedHttp = true; return reply.Trim(); }
            }
            return offlineReply;
        }
    }

    /// <summary>Silent offline speech-to-text provider (no audio assets required).</summary>
    public sealed class SilentSpeechToTextProvider : ISpeechToTextProvider
    {
        public string Name { get { return "offline-silent-stt"; } }
        public string Transcribe(byte[] audio) { return string.Empty; }
    }

    /// <summary>Silent offline text-to-speech provider (returns false when no audio output is configured).</summary>
    public sealed class SilentTextToSpeechProvider : ITextToSpeechProvider
    {
        public string Name { get { return "offline-silent-tts"; } }
        public bool Speak(string text, string outputPath = null) { return false; }
    }
}
