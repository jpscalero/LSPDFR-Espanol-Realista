using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EcoCore.API;
using EcoCore.Resources.EcoVoiceAI;

namespace EcoCore.Resources.EcoVoiceAI
{
    public sealed class VoiceIntent
    {
        public string Type { get; set; }
        public string Argument { get; set; }
        public string Response { get; set; }
        public double Confidence { get; set; }
    }

    /// <summary>Functional offline rule parser (ES/EN) and suspect response generator. No API key required.</summary>
    public sealed class OfflineRuleProvider : ILlmProvider
    {
        private readonly Dictionary<string, string> _aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, List<string>>> _suspectResponses = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
        private static readonly object StaticRuleSync = new object();
        private static Dictionary<string, Dictionary<string, List<string>>> _staticResponses;
        private static readonly Dictionary<string, int> LastTemplateIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex PlateRegex = new Regex(@"(?:matr[ií]cula|matricula|plate|placa)\s*[:\-]?\s*([A-Za-z0-9\-]{3,12})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public OfflineRuleProvider(string resourceDirectory = null)
        {
            InstallBuiltInAliases();
            LoadRuleContent(resourceDirectory);
        }

        public string Name { get { return "offline-rules"; } }

        private void InstallBuiltInAliases()
        {
            AddAliases("Available", "disponible", "available", "10-8", "libre");
            AddAliases("Busy", "ocupado", "busy", "10-6");
            AddAliases("EnRoute", "en ruta", "en camino", "en route", "responding", "10-97");
            AddAliases("OnScene", "en escena", "on scene", "llegado", "10-23");
            AddAliases("Code4", "codigo 4", "code 4", "code4", "escena controlada", "10-4");
            AddAliases("OnDuty", "de servicio", "on duty", "10-41");
            AddAliases("OffDuty", "fuera de servicio", "off duty", "10-42");
            AddAliases("Panic", "panico", "panic", "necesito ayuda", "officer down", "10-99");
        }

        private void AddAliases(string status, params string[] aliases)
        {
            for (int i = 0; i < aliases.Length; i++) _aliases[Normalize(aliases[i])] = status;
        }

        private void LoadRuleContent(string resourceDirectory)
        {
            try
            {
                object parsed = EcoContent.LoadJson(typeof(OfflineRuleProvider).Assembly, resourceDirectory, "data/voice_rules.json", "EcoCore.Resources.EcoVoiceAI.data.voice_rules.json");
                Dictionary<string, object> root = EcoJson.AsObject(parsed);
                object aliasesValue;
                if (root.TryGetValue("statusAliases", out aliasesValue))
                {
                    foreach (KeyValuePair<string, object> pair in EcoJson.AsObject(aliasesValue))
                    {
                        foreach (object item in EcoJson.AsArray(pair.Value))
                        {
                            string alias = Convert.ToString(item, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrWhiteSpace(alias)) _aliases[Normalize(alias)] = pair.Key;
                        }
                    }
                }
                object responsesValue;
                if (root.TryGetValue("suspectResponses", out responsesValue))
                {
                    foreach (KeyValuePair<string, object> langPair in EcoJson.AsObject(responsesValue))
                    {
                        Dictionary<string, List<string>> phases = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                        foreach (KeyValuePair<string, object> phasePair in EcoJson.AsObject(langPair.Value))
                        {
                            List<string> list = new List<string>();
                            foreach (object item in EcoJson.AsArray(phasePair.Value))
                            {
                                string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                                if (!string.IsNullOrWhiteSpace(text)) list.Add(text);
                            }
                            if (list.Count > 0) phases[phasePair.Key] = list;
                        }
                        _suspectResponses[langPair.Key] = phases;
                    }
                }
            }
            catch { }
        }

        public VoiceIntent ParseIntent(string input)
        {
            string raw = (input ?? string.Empty).Trim();
            string text = Normalize(raw);
            VoiceIntent intent = new VoiceIntent { Type = "unknown", Argument = string.Empty, Confidence = 0.4d };
            if (text.Length == 0)
            {
                intent.Response = "No he recibido ninguna orden.";
                return intent;
            }

            if (text.Contains("10-99") || text.Contains("panico") || text.Contains("panic") || text.Contains("officer down") || text.Contains("necesito ayuda") || text.Contains("apoyo urgente") || text.Contains("ayuda urgente"))
            {
                intent.Type = "status"; intent.Argument = "Panic"; intent.Confidence = 0.95d;
                intent.Response = "¡Unidad en pánico! Estado 10-99 confirmado, refuerzos en camino.";
                return intent;
            }

            Match plateMatch = PlateRegex.Match(raw);
            if (plateMatch.Success || text.Contains("matricula") || text.Contains("plate") || text.Contains("placa"))
            {
                string plate = string.Empty;
                if (plateMatch.Success) plate = plateMatch.Groups[1].Value;
                if (plate.Length == 0)
                {
                    string[] tokens = raw.Split(new[] { ' ', ',', '.', ';', '?' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        string token = tokens[i].Trim('-');
                        if (token.Length >= 4 && token.Length <= 10 && Regex.IsMatch(token, "^[A-Za-z0-9]+$") && Regex.IsMatch(token, "\\d")) { plate = token; break; }
                    }
                }
                intent.Type = "plate";
                intent.Argument = NormalizePlate(plate);
                intent.Confidence = intent.Argument.Length > 0 ? 0.9d : 0.5d;
                intent.Response = intent.Argument.Length > 0 ? "Consultando matrícula " + intent.Argument + " en el sistema." : "Indica la matrícula a consultar, por ejemplo: matrícula ABC123.";
                return intent;
            }

            if (text.Contains("refuerzo") || text.Contains("backup") || text.Contains("apoyo") || text.Contains("back me up"))
            {
                intent.Type = "backup";
                intent.Argument = text.Contains("code 2") || text.Contains("codigo 2") ? "Code2" : "Code3";
                intent.Confidence = 0.9d;
                intent.Response = "Solicitando refuerzos (" + intent.Argument + ") en tu posición.";
                return intent;
            }

            string status = MatchStatus(text);
            if (status != null)
            {
                intent.Type = "status"; intent.Argument = status; intent.Confidence = 0.92d;
                intent.Response = "Estado de unidad actualizado a " + status + ".";
                return intent;
            }

            intent.Response = "No he entendido la orden. Prueba: 'estado 10-8', 'en ruta', 'consulta matrícula ABC123', 'necesito refuerzos' o 'código 4'.";
            return intent;
        }

        private string MatchStatus(string normalizedText)
        {
            string best = null;
            int bestLength = 0;
            foreach (KeyValuePair<string, string> pair in _aliases)
            {
                if (pair.Key.Length > bestLength && ContainsPhrase(normalizedText, pair.Key)) { best = pair.Value; bestLength = pair.Key.Length; }
            }
            return best;
        }

        private static bool ContainsPhrase(string text, string phrase)
        {
            if (string.IsNullOrEmpty(phrase)) return false;
            int index = text.IndexOf(phrase, StringComparison.Ordinal);
            if (index < 0) return false;
            bool left = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            int end = index + phrase.Length;
            bool right = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            return left && right;
        }

        public string Complete(IReadOnlyList<VoiceMessage> messages, string systemPrompt)
        {
            if (messages == null || messages.Count == 0) return string.Empty;
            string last = string.Empty;
            for (int i = messages.Count - 1; i >= 0; i--)
            {
                if (messages[i] != null && string.Equals(messages[i].Role, "user", StringComparison.OrdinalIgnoreCase)) { last = messages[i].Content; break; }
            }
            return ParseIntent(last).Response;
        }

        private static Dictionary<string, Dictionary<string, List<string>>> LoadStaticResponses()
        {
            lock (StaticRuleSync)
            {
                if (_staticResponses != null) return _staticResponses;
                Dictionary<string, Dictionary<string, List<string>>> loaded = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    object parsed = EcoContent.LoadJson(typeof(OfflineRuleProvider).Assembly, null, "data/voice_rules.json", "EcoCore.Resources.EcoVoiceAI.data.voice_rules.json");
                    Dictionary<string, object> root = EcoJson.AsObject(parsed);
                    object responsesValue;
                    if (root.TryGetValue("suspectResponses", out responsesValue))
                    {
                        foreach (KeyValuePair<string, object> langPair in EcoJson.AsObject(responsesValue))
                        {
                            Dictionary<string, List<string>> phases = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                            foreach (KeyValuePair<string, object> phasePair in EcoJson.AsObject(langPair.Value))
                            {
                                List<string> list = new List<string>();
                                foreach (object item in EcoJson.AsArray(phasePair.Value))
                                {
                                    string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                                    if (!string.IsNullOrWhiteSpace(text)) list.Add(text);
                                }
                                if (list.Count > 0) phases[phasePair.Key] = list;
                            }
                            loaded[langPair.Key] = phases;
                        }
                    }
                }
                catch { }
                _staticResponses = loaded;
                return _staticResponses;
            }
        }

        /// <summary>Returns the variants configured in data/voice_rules.json for a language and phase.</summary>
        public static IReadOnlyList<string> GetSuspectVariants(string language, string phaseKey)
        {
            Dictionary<string, Dictionary<string, List<string>>> rules = LoadStaticResponses();
            Dictionary<string, List<string>> phases;
            List<string> list;
            if (rules.TryGetValue(string.IsNullOrEmpty(language) ? "es" : language, out phases) && phases.TryGetValue(phaseKey ?? "denial", out list))
                return list;
            return new string[0];
        }

        public static string BuildSuspectResponse(int phase, string suspectId, string question, int evidenceCount, int warrantCount, int priorCount)
        {
            bool english = IsEnglish(question);
            string language = english ? "en" : "es";
            string key = phase <= 0 ? "denial" : phase == 1 ? "excuse" : phase == 2 ? "contradiction" : "confession";
            Dictionary<string, Dictionary<string, List<string>>> rules = LoadStaticResponses();
            Dictionary<string, List<string>> phases;
            List<string> list = null;
            if (rules.TryGetValue(language, out phases)) phases.TryGetValue(key, out list);
            string template;
            if (list != null && list.Count > 0)
            {
                // Varied selection with anti-repetition LRU (last index per suspect+phase).
                string slot = (suspectId ?? string.Empty) + "|" + key;
                int last;
                int pick;
                lock (StaticRuleSync)
                {
                    // First reply for a slot uses the canonical variant; later replies rotate with LRU.
                    if (LastTemplateIndex.TryGetValue(slot, out last)) pick = (last + 1) % list.Count;
                    else pick = 0;
                    LastTemplateIndex[slot] = pick;
                }
                template = list[pick];
            }
            else
            {
                string[] fallback = BuildFallback(language, key);
                template = fallback[Math.Abs(StableHash((suspectId ?? string.Empty) + "|" + key)) % fallback.Length];
            }
            template = template.Replace("{evidence}", evidenceCount.ToString(CultureInfo.InvariantCulture)).Replace("{warrants}", warrantCount.ToString(CultureInfo.InvariantCulture));
            if (key == "denial" && warrantCount > 0)
                template = english ? template + " (There is an active warrant, but I still didn't do it.)" : template + " (Hay una orden activa, pero sigo diciendo que no fui.)";
            if (key == "contradiction" && priorCount > 0)
                template = english ? template + " You already have " + priorCount.ToString(CultureInfo.InvariantCulture) + " prior record(s)." : template + " Ya constan " + priorCount.ToString(CultureInfo.InvariantCulture) + " antecedente(s).";
            return template;
        }

        public string BuildSuspectResponse(int phase, string suspectId, string question, int evidenceCount, int warrantCount)
        {
            bool english = IsEnglish(question);
            string language = english ? "en" : "es";
            string key = phase <= 0 ? "denial" : phase == 1 ? "excuse" : phase == 2 ? "contradiction" : "confession";
            Dictionary<string, List<string>> phases;
            if (_suspectResponses.TryGetValue(language, out phases))
            {
                List<string> list;
                if (phases.TryGetValue(key, out list) && list.Count > 0)
                {
                    string template = list[(int)(StableHash((suspectId ?? string.Empty) + "|" + key) % (uint)list.Count)];
                    return template.Replace("{evidence}", evidenceCount.ToString(CultureInfo.InvariantCulture)).Replace("{warrants}", warrantCount.ToString(CultureInfo.InvariantCulture));
                }
            }
            return BuildSuspectResponse(phase, suspectId, question, evidenceCount, warrantCount, 0);
        }

        private static string[] BuildFallback(string language, string key)
        {
            if (language == "en")
            {
                if (key == "denial") return new[] { "I didn't do anything. I don't know what you're talking about." };
                if (key == "excuse") return new[] { "I was somewhere else, I was just passing by." };
                if (key == "contradiction") return new[] { "That doesn't match the evidence: there are {evidence} item(s) and an active warrant ({warrants})." };
                return new[] { "Alright... I did it. I'll sign the confession." };
            }
            if (key == "denial") return new[] { "No he hecho nada. No sé de qué me habla." };
            if (key == "excuse") return new[] { "Estaba en otro sitio, solo pasaba por allí." };
            if (key == "contradiction") return new[] { "Eso no cuadra con las pruebas: hay {evidence} evidencia(s) y una orden activa ({warrants})." };
            return new[] { "Está bien... lo hice. Firmo la confesión." };
        }

        private static bool IsEnglish(string question)
        {
            string text = Normalize(question);
            return text.Contains(" you ") || text.Contains("you?") || text.StartsWith("you ") || text.Contains("did ") || text.Contains("where ") || text.Contains("why ") || text.Contains("what ") || text.Contains("confess") || text.Contains("evidence");
        }

        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string lower = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lower.Length; i++)
            {
                char c = lower[i];
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(c == ' ' ? ' ' : c);
            }
            return sb.ToString();
        }

        private static uint StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                string value = text ?? string.Empty;
                for (int i = 0; i < value.Length; i++) { hash ^= value[i]; hash *= 16777619u; }
                return hash == 0 ? 1u : hash;
            }
        }

        private static string NormalizePlate(string plate)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (plate ?? string.Empty).ToUpperInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }
    }
}
