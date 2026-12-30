using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using EcoCore.API;

namespace EcoCore.Resources.EcoComms
{
    public sealed class RadioSceneContext
    {
        public string Topic = "patrulla";
        public string PlayerCallsign = "Zeta 104";
        public string PartnerCallsign = "Zeta 22";
        public string CentralName = "Sala 091";
        public string Corp = "CNP";
        public string StreetName = "Avenida principal";
        public string ZoneName = "Los Santos";
        public bool IsRural;
        public string Plate = string.Empty;
        public string VehicleModel = string.Empty;
        public string ItvStatus = string.Empty;
        public string InsuranceStatus = string.Empty;
        public double RadarSpeedKmh;
        public double RadarLimitKmh;
        public string CalloutTitle = string.Empty;
        public string PlayerUtterance = string.Empty;
        public string AmbientOpenerText = string.Empty;
        public string AmbientOpenerService = string.Empty;
    }

    public sealed class RealtimeTurnSpec
    {
        public string Role;         // player | central | partner | fire | ems | tow
        public string SpeakerTag;   // Human label for logs/transcript
        public string Service;      // police | dispatch_112 | fire | ems | tow
        public string DspProfile;   // police_vhf | radio_room | fire_vhf | ems_vhf | telephone_commercial
        public string VoiceModel;   // es_ES-sharvard-medium | es_ES-davefx-medium | es_ES-carlfm-x_low
        public int VoiceSpeaker;    // 0 | 1
        public double SpeechRate = 1.0;
        public string Text;
        public int PauseAfterMs = 320;
        public string PrerecordedPath;
        public int PrerecordedDurationMs;
    }

    /// <summary>
    /// Generates realistic Spanish multi-party police radio replies (with strict police-work guardrail and no 10-codes).
    /// Uses optional HTTP LLM when configured and falls back seamlessly to rich live contextual generation offline.
    /// </summary>
    public sealed class RealtimePoliceDialogues
    {
        private static readonly Regex TenCodeRegex = new Regex(@"\b10-\d+\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CallsignRegex = new Regex(@"\b(Zeta|Sierra|Patrulla|Unidad|Tr[aá]fico|Indicativo|Alfa|Bravo|Delta|Eco)\s+[A-Za-zÁÉÍÓÚáéíóú0-9\-]+\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly string[] OffTopicMarkers =
        {
            "como modelo de lenguaje", "como inteligencia artificial", "no puedo ayudarte", "open ai", "openai",
            "receta de cocina", "chiste", "poema", "código python", "programación", "fútbol", "videojuego"
        };
        private static readonly string[] PoliceDomainKeywords =
        {
            "sala", "central", "cos", "zeta", "sierra", "patrulla", "unidad", "indicativo", "polic", "guardia",
            "vehículo", "vehiculo", "matrícula", "matricula", "calle", "avenida", "carretera", "itv", "seguro",
            "velocidad", "radar", "alcoholemia", "control", "aviso", "emergencia", "bomberos", "samur", "grúa", "grua",
            "perímetro", "perimetro", "detenido", "identific", "diligencia", "apoyo", "refuerzo", "novedad", "canal",
            "comprob", "recibido", "afirmativo", "negativo", "sector", "zona", "ronda", "servicio", "alto", "transmisi"
        };

        private readonly bool _llmEnabled;
        private readonly string _llmEndpoint;
        private readonly string _llmModel;
        private readonly string _llmApiFormat;
        private readonly int _llmTimeoutMs;

        public RealtimePoliceDialogues(bool llmEnabled, string llmEndpoint, string llmModel, string llmApiFormat, int llmTimeoutMs = 4000)
        {
            _llmEnabled = llmEnabled;
            _llmEndpoint = (llmEndpoint ?? string.Empty).Trim();
            _llmModel = (llmModel ?? string.Empty).Trim();
            _llmApiFormat = string.Equals(llmApiFormat, "gemini", StringComparison.OrdinalIgnoreCase) ? "gemini" : "openai";
            _llmTimeoutMs = Math.Max(800, Math.Min(12000, llmTimeoutMs));
        }

        public static bool ValidateAndSanitizePoliceTurn(string rawText, out string cleanText)
        {
            cleanText = string.Empty;
            if (string.IsNullOrWhiteSpace(rawText)) return false;

            string text = rawText.Replace("\r", " ").Replace("\n", " ").Replace("*", "").Replace("\"", "").Trim();
            // Strip leading speaker tags such as "Central:" or "[Zeta 104]:".
            int colon = text.IndexOf(':');
            if (colon > 0 && colon < 28)
            {
                string prefix = text.Substring(0, colon);
                if (prefix.IndexOf(' ') < 0 || prefix.IndexOf("Sala", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("Central", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("Zeta", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("Sierra", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("Agente", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("COS", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    text = text.Substring(colon + 1).Trim();
                }
            }

            if (TenCodeRegex.IsMatch(text))
                text = TenCodeRegex.Replace(text, "afirmativo").Trim();

            string low = text.ToLowerInvariant();
            for (int i = 0; i < OffTopicMarkers.Length; i++)
                if (low.Contains(OffTopicMarkers[i])) return false;

            bool hasPoliceContext = false;
            for (int i = 0; i < PoliceDomainKeywords.Length; i++)
            {
                if (low.Contains(PoliceDomainKeywords[i])) { hasPoliceContext = true; break; }
            }
            if (!hasPoliceContext) return false;

            // Keep transmissions concise (max ~220 chars / ~2 sentences) for natural radio cadence.
            if (text.Length > 220)
            {
                int cut = text.LastIndexOf('.', 219);
                if (cut < 60) cut = text.LastIndexOf(',', 219);
                if (cut < 60) cut = text.LastIndexOf(' ', 219);
                text = (cut > 40 ? text.Substring(0, cut + 1) : text.Substring(0, 220)).Trim();
            }

            int words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
            if (words < 3) return false;
            cleanText = text;
            return true;
        }

        public static RealtimeTurnSpec BuildVoiceProfileForRole(string role, RadioSceneContext ctx)
        {
            string r = (role ?? "central").ToLowerInvariant();
            if (r == "player")
            {
                return new RealtimeTurnSpec
                {
                    Role = "player",
                    SpeakerTag = ctx.PlayerCallsign,
                    Service = "police",
                    DspProfile = "police_vhf",
                    VoiceModel = "es_ES-davefx-medium",
                    VoiceSpeaker = 0,
                    SpeechRate = 1.03,
                    PauseAfterMs = 280
                };
            }
            if (r == "partner")
            {
                return new RealtimeTurnSpec
                {
                    Role = "partner",
                    SpeakerTag = ctx.PartnerCallsign,
                    Service = "police",
                    DspProfile = "police_vhf",
                    VoiceModel = "es_ES-sharvard-medium",
                    VoiceSpeaker = 0,
                    SpeechRate = 1.02,
                    PauseAfterMs = 300
                };
            }
            if (r == "fire")
            {
                return new RealtimeTurnSpec
                {
                    Role = "fire",
                    SpeakerTag = "Bomberos",
                    Service = "fire",
                    DspProfile = "fire_vhf",
                    VoiceModel = "es_ES-carlfm-x_low",
                    VoiceSpeaker = 0,
                    SpeechRate = 1.0,
                    PauseAfterMs = 320
                };
            }
            if (r == "ems")
            {
                return new RealtimeTurnSpec
                {
                    Role = "ems",
                    SpeakerTag = "SAMUR",
                    Service = "ems",
                    DspProfile = "ems_vhf",
                    VoiceModel = "es_ES-sharvard-medium",
                    VoiceSpeaker = 1,
                    SpeechRate = 1.04,
                    PauseAfterMs = 300
                };
            }
            return new RealtimeTurnSpec
            {
                Role = "central",
                SpeakerTag = ctx.CentralName,
                Service = "dispatch_112",
                DspProfile = "radio_room",
                VoiceModel = "es_ES-sharvard-medium",
                VoiceSpeaker = 1,
                SpeechRate = 1.01,
                PauseAfterMs = 320
            };
        }

        public string NextTurnText(
            RadioSceneContext ctx, IReadOnlyList<RealtimeTurnSpec> history,
            string nextRole, bool closingPhase, int turnIndex, Random rng)
        {
            if (_llmEnabled && !string.IsNullOrWhiteSpace(_llmEndpoint))
            {
                string llmReply = TryGenerateLlmReply(ctx, history, nextRole, closingPhase);
                string clean;
                if (ValidateAndSanitizePoliceTurn(llmReply, out clean))
                    return clean;
            }
            string offline = GenerateContextualSpanishTurn(ctx, history, nextRole, closingPhase, turnIndex, rng);
            string safe;
            if (ValidateAndSanitizePoliceTurn(offline, out safe))
                return safe;
            return ctx.CentralName + ", recibido indicativo, mantenemos escucha operativa en el sector.";
        }

        private string TryGenerateLlmReply(RadioSceneContext ctx, IReadOnlyList<RealtimeTurnSpec> history, string nextRole, bool closingPhase)
        {
            try
            {
                string apiKey = Environment.GetEnvironmentVariable("ECOCORE_AI_API_KEY");
                bool isLocal = _llmEndpoint.IndexOf("127.0.0.1", StringComparison.Ordinal) >= 0 ||
                               _llmEndpoint.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isLocal && string.IsNullOrWhiteSpace(apiKey)) return null;

                string roleLabel = nextRole == "player" ? ctx.PlayerCallsign + " (patrulla del jugador)"
                    : nextRole == "partner" ? ctx.PartnerCallsign + " (compañero / otra patrulla)"
                    : ctx.CentralName + " (sala de coordinación operativa)";

                StringBuilder sys = new StringBuilder();
                sys.Append("Eres un operador o agente de policía española (CNP / Guardia Civil / Policía Local) en transmisión real de radio VHF/TETRA. ");
                sys.Append("Habla solo en español de España, tono profesional y realista, máximo 2 frases breves (<= 28 palabras). ");
                sys.Append("Responde directamente a lo último que dijo el interlocutor anterior. Prohibido usar códigos 10- americanos. ");
                sys.Append("Tema obligatorio y exclusivo: trabajo policial y coordinación de emergencias.");
                if (closingPhase) sys.Append(" Fase de CIERRE: despide o confirma fin de transmisión ahora.");

                StringBuilder convo = new StringBuilder();
                convo.AppendFormat(CultureInfo.InvariantCulture,
                    "Contexto actual: Cuerpo={0}, Central={1}, TuIndicativo={2}, Calle={3}, Zona={4}",
                    ctx.Corp, ctx.CentralName, ctx.PlayerCallsign, ctx.StreetName, ctx.ZoneName);
                if (!string.IsNullOrWhiteSpace(ctx.Plate))
                    convo.AppendFormat(CultureInfo.InvariantCulture, ", Matrícula={0} (ITV={1}, Seguro={2})", ctx.Plate, ctx.ItvStatus, ctx.InsuranceStatus);
                if (ctx.RadarSpeedKmh > 0)
                    convo.AppendFormat(CultureInfo.InvariantCulture, ", Radar={0:0} km/h (límite {1:0})", ctx.RadarSpeedKmh, ctx.RadarLimitKmh);
                if (!string.IsNullOrWhiteSpace(ctx.CalloutTitle))
                    convo.AppendFormat(CultureInfo.InvariantCulture, ", Aviso={0}", ctx.CalloutTitle);
                convo.Append("\nHistorial reciente:\n");
                for (int i = Math.Max(0, history.Count - 6); i < history.Count; i++)
                    convo.Append(history[i].SpeakerTag).Append(": ").Append(history[i].Text).Append('\n');
                convo.Append("Genera ahora ÚNICAMENTE la intervención de ").Append(roleLabel).Append(":");

                string url = _llmEndpoint;
                string body;
                if (_llmApiFormat == "gemini")
                {
                    if (!string.IsNullOrWhiteSpace(apiKey) && url.IndexOf("key=", StringComparison.OrdinalIgnoreCase) < 0)
                        url += (url.IndexOf('?') >= 0 ? "&" : "?") + "key=" + Uri.EscapeDataString(apiKey);
                    body = EcoJson.Serialize(new Dictionary<string, object>
                    {
                        { "contents", new object[] { new Dictionary<string, object> {
                            { "role", "user" },
                            { "parts", new object[] { new Dictionary<string, object> { { "text", sys.ToString() + "\n\n" + convo.ToString() } } } }
                        } } }
                    });
                }
                else
                {
                    body = EcoJson.Serialize(new Dictionary<string, object>
                    {
                        { "model", string.IsNullOrWhiteSpace(_llmModel) ? "gpt-4o-mini" : _llmModel },
                        { "max_tokens", 90 },
                        { "temperature", 0.55 },
                        { "messages", new object[] {
                            new Dictionary<string, object> { { "role", "system" }, { "content", sys.ToString() } },
                            new Dictionary<string, object> { { "role", "user" }, { "content", convo.ToString() } }
                        } }
                    });
                }

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = _llmTimeoutMs;
                req.ReadWriteTimeout = _llmTimeoutMs;
                if (_llmApiFormat != "gemini" && !string.IsNullOrWhiteSpace(apiKey))
                    req.Headers["Authorization"] = "Bearer " + apiKey;

                byte[] payload = Encoding.UTF8.GetBytes(body);
                req.ContentLength = payload.Length;
                using (Stream s = req.GetRequestStream()) s.Write(payload, 0, payload.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    object parsed;
                    if (!EcoJson.TryParse(sr.ReadToEnd(), out parsed)) return null;
                    Dictionary<string, object> root = EcoJson.AsObject(parsed);
                    if (_llmApiFormat == "gemini")
                    {
                        List<object> cands = EcoJson.AsArray(root.ContainsKey("candidates") ? root["candidates"] : null);
                        if (cands.Count == 0) return null;
                        Dictionary<string, object> content = EcoJson.AsObject(EcoJson.AsObject(cands[0])["content"]);
                        List<object> parts = EcoJson.AsArray(content["parts"]);
                        return parts.Count > 0 ? EcoJson.GetString(EcoJson.AsObject(parts[0]), "text") : null;
                    }
                    List<object> choices = EcoJson.AsArray(root.ContainsKey("choices") ? root["choices"] : null);
                    if (choices.Count == 0) return null;
                    Dictionary<string, object> msg = EcoJson.AsObject(EcoJson.AsObject(choices[0])["message"]);
                    return EcoJson.GetString(msg, "content");
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ExtractCallsignOrUnit(string text, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                Match m = CallsignRegex.Match(text);
                if (m.Success) return m.Value.Trim();
            }
            return fallback;
        }

        private static string ExtractLocationHint(string text, string fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string[] known =
            {
                "Vinewood", "Rockford Hills", "La Mesa", "Mission Row", "Del Perro", "Vespucci",
                "Paleto", "Sandy Shores", "Grapeseed", "Mirror Park", "Rancho", "Davis",
                "Great Ocean", "Senora", "Strawberry", "Downtown", "Cypress"
            };
            for (int i = 0; i < known.Length; i++)
                if (text.IndexOf(known[i], StringComparison.OrdinalIgnoreCase) >= 0) return known[i];
            return fallback;
        }

        private static string GenerateContextualSpanishTurn(
            RadioSceneContext ctx, IReadOnlyList<RealtimeTurnSpec> history,
            string nextRole, bool closingPhase, int turnIndex, Random rng)
        {
            string topic = (ctx.Topic ?? "patrulla").ToLowerInvariant();
            string prevText = history.Count > 0 ? history[history.Count - 1].Text : ctx.AmbientOpenerText;
            string mentionedUnit = ExtractCallsignOrUnit(prevText, ctx.PlayerCallsign);
            string place = ExtractLocationHint(prevText, ctx.StreetName);

            if (closingPhase)
            {
                string[] closingsCentral =
                {
                    "Recibido {0}, anotado en novedades para {1}. Quedan libres en canal, buen servicio.",
                    "Copiado {0} desde {1}. Cerramos incidencia en libro de sala, mantengan patrulla activa.",
                    "De acuerdo {0}, registrado cierre operativo en {1}. Sigan QAP en frecuencia ordinaria."
                };
                string[] closingsUnit =
                {
                    "Conforme {0}, {1} mantiene vigilancia activa por {2}. Cortamos transmisión.",
                    "Recibido {0}, {1} retomamos patrulla preventiva en {2}. Quedamos disponibles.",
                    "Entendido {0}, {1} libres para siguiente requerimiento en sector de {2}."
                };
                if (nextRole == "central")
                    return string.Format(CultureInfo.InvariantCulture, closingsCentral[Math.Abs(rng.Next()) % closingsCentral.Length], mentionedUnit, place);
                return string.Format(CultureInfo.InvariantCulture, closingsUnit[Math.Abs(rng.Next()) % closingsUnit.Length], ctx.CentralName, nextRole == "partner" ? ctx.PartnerCallsign : ctx.PlayerCallsign, place);
            }

            if (topic == "trafico_atgc" || (ctx.IsRural && topic == "control"))
            {
                string plateText = string.IsNullOrWhiteSpace(ctx.Plate) ? "pendiente de lectura" : ctx.Plate;
                if (turnIndex == 0)
                    return string.Format(CultureInfo.InvariantCulture, "{0} a {1}, Agrupación de Tráfico efectuando control en {2}, detenido turismo matrícula {3}.", ctx.PlayerCallsign, ctx.CentralName, ctx.StreetName, plateText);
                if (turnIndex == 1)
                    return string.Format(CultureInfo.InvariantCulture, "Adelante {0}, verificación DGT y FIVA para {1}: ITV {2} y seguro {3}. Comprueben tasa de etilometría.", ctx.PlayerCallsign, plateText, string.IsNullOrWhiteSpace(ctx.ItvStatus) ? "en regla" : ctx.ItvStatus, string.IsNullOrWhiteSpace(ctx.InsuranceStatus) ? "en vigor" : ctx.InsuranceStatus);
                if (turnIndex == 2)
                    return string.Format(CultureInfo.InvariantCulture, "{0} a {1}, estamos con señalización luminosa metros atrás cubriendo el arcén en {2}.", ctx.PartnerCallsign, ctx.PlayerCallsign, ctx.StreetName);
                return string.Format(CultureInfo.InvariantCulture, "Recibido {0}, boletín DGT tramitado sin incidencia de orden público en el control.", ctx.PartnerCallsign);
            }

            if (topic == "multi_agencia" || topic == "accidente_samur")
            {
                if (turnIndex == 0)
                    return string.Format(CultureInfo.InvariantCulture, "{0} a {1}, siniestro vial en {2} con calzada ocupada; solicito presencia prioritaria de SAMUR y Bomberos.", ctx.PlayerCallsign, ctx.CentralName, ctx.StreetName);
                if (turnIndex == 1)
                    return string.Format(CultureInfo.InvariantCulture, "Recibido {0}, {1} activa protocolo de accidente grave en {2}. Ambulancia soporte vital y dotación en camino.", ctx.PlayerCallsign, ctx.CentralName, ctx.StreetName);
                if (turnIndex == 2)
                    return string.Format(CultureInfo.InvariantCulture, "{0} en zona de {1}, iniciamos desvío alternativo del tráfico y aseguramiento de perímetro.", ctx.PartnerCallsign, ctx.StreetName);
                return string.Format(CultureInfo.InvariantCulture, "Copiado {0}, grúa de retirada en preaviso para despejar vía en cuanto finalice atención sanitaria.", ctx.PartnerCallsign);
            }

            // Responding directly to an ambient clip opener (eliminating 1-sided monologues).
            if (topic == "ambient_reply")
            {
                if (turnIndex == 1 && nextRole == "central")
                {
                    if (!string.IsNullOrWhiteSpace(ctx.AmbientOpenerService) && ctx.AmbientOpenerService.Contains("fire"))
                        return "Recibido dotación de Bomberos, " + ctx.CentralName + " coordina corte de tráfico con patrulla en " + place + ".";
                    if (!string.IsNullOrWhiteSpace(ctx.AmbientOpenerService) && ctx.AmbientOpenerService.Contains("ems"))
                        return "Copiado equipo sanitario de SAMUR, avisamos al hospital de referencia y mantenemos prioridad en la ruta.";
                    if (!string.IsNullOrWhiteSpace(ctx.AmbientOpenerService) && ctx.AmbientOpenerService.Contains("tow"))
                        return "Anotado grúa, aseguren la calzada con señalización mientras se retira el vehículo.";
                    if (!string.IsNullOrWhiteSpace(ctx.AmbientOpenerService) && ctx.AmbientOpenerService.Contains("forens"))
                        return "Recibido Policía Científica, el juzgado de guardia ya tiene apertura de diligencias en " + place + ".";
                    return string.Format(CultureInfo.InvariantCulture,
                        "Recibido {0}, anotada situación en {1}. ¿Confirman si necesitan apoyo o consulta de matrícula?",
                        mentionedUnit, place);
                }
                if (nextRole == "partner")
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} a {1}, estamos a dos manzanas de {2} por si hace falta cobertura en el punto.",
                        ctx.PartnerCallsign, mentionedUnit, place);
                return string.Format(CultureInfo.InvariantCulture,
                    "{0}, negativo de momento, todo controlado por {1}, seguimos en patrulla preventiva.",
                    mentionedUnit, place);
            }

            // Responding to player's direct radio utterance ("eco radio hablar ...").
            if (!string.IsNullOrWhiteSpace(ctx.PlayerUtterance) && turnIndex <= 3)
            {
                if (turnIndex == 0) return ctx.PlayerUtterance;
                if (turnIndex == 1 && nextRole == "central")
                {
                    if (!string.IsNullOrWhiteSpace(ctx.Plate))
                        return string.Format(CultureInfo.InvariantCulture,
                            "Adelante {0}, recibimos su transmisión en {1}. La matrícula {2} figura con ITV {3} y seguro {4}.",
                            ctx.PlayerCallsign, ctx.StreetName, ctx.Plate,
                            string.IsNullOrWhiteSpace(ctx.ItvStatus) ? "en comprobación" : ctx.ItvStatus,
                            string.IsNullOrWhiteSpace(ctx.InsuranceStatus) ? "en comprobación" : ctx.InsuranceStatus);
                    return string.Format(CultureInfo.InvariantCulture,
                        "Recibido {0} en {1}, anotamos su novedad en sala. ¿Requiere indicativo de apoyo en la zona?",
                        ctx.PlayerCallsign, ctx.StreetName);
                }
                if (turnIndex == 2 && nextRole == "partner")
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} a {1}, nos acercamos a {2} para dar cobertura visual por si hace falta.",
                        ctx.PartnerCallsign, ctx.PlayerCallsign, ctx.StreetName);
            }

            // Structured realistic exchanges anchored on real game data.
            if (topic == "radar" || ctx.RadarSpeedKmh > ctx.RadarLimitKmh + 5)
            {
                if (turnIndex == 0)
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} a {1}, captado vehículo {2} por radar a {3:0} kilómetros por hora en zona limitada a {4:0} en {5}.",
                        ctx.PlayerCallsign, ctx.CentralName,
                        string.IsNullOrWhiteSpace(ctx.Plate) ? "en seguimiento" : "matrícula " + ctx.Plate,
                        ctx.RadarSpeedKmh, Math.Max(40, ctx.RadarLimitKmh), ctx.StreetName);
                if (turnIndex == 1)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Recibido {0}, exceso grave anotado en cinemómetro. {1}, cierren posible salida hacia la intersección siguiente.",
                        ctx.PlayerCallsign, ctx.PartnerCallsign);
                if (turnIndex == 2)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Copiado sala, {0} posicionado metros adelante con rotativos listos para interceptación segura.",
                        ctx.PartnerCallsign);
                return string.Format(CultureInfo.InvariantCulture,
                    "{0}, procedemos a notificación del boletín oficial y verificación de documentación.",
                    ctx.PlayerCallsign);
            }

            if (topic == "control" || !string.IsNullOrWhiteSpace(ctx.Plate))
            {
                string plateText = string.IsNullOrWhiteSpace(ctx.Plate) ? "pendiente de lectura" : ctx.Plate;
                if (turnIndex == 0)
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} a {1}, tenemos vehículo detenido en {2}, matrícula {3}. Solicito comprobación de titular e ITV.",
                        ctx.PlayerCallsign, ctx.CentralName, ctx.StreetName, plateText);
                if (turnIndex == 1)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Adelante {0}, matrícula {1} consta con ITV {2} y seguro {3}. Extremen precaución al identificar al conductor.",
                        ctx.PlayerCallsign, plateText,
                        string.IsNullOrWhiteSpace(ctx.ItvStatus) ? "vigente" : ctx.ItvStatus,
                        string.IsNullOrWhiteSpace(ctx.InsuranceStatus) ? "vigente" : ctx.InsuranceStatus);
                if (turnIndex == 2)
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} a {1}, pasamos cerca de {2} con visual sobre vuestro vehículo por seguridad.",
                        ctx.PartnerCallsign, ctx.PlayerCallsign, ctx.StreetName);
                return string.Format(CultureInfo.InvariantCulture,
                    "Recibido {0}, conductor identificado y realizando diligencias reglamentarias en el punto.",
                    ctx.PartnerCallsign);
            }

            if (topic == "persecucion" || (!string.IsNullOrWhiteSpace(ctx.CalloutTitle) &&
                ctx.CalloutTitle.IndexOf("persecu", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (turnIndex == 0)
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} en seguimiento activo a la altura de {1}, el vehículo evade el alto reglamentario a gran velocidad.",
                        ctx.PlayerCallsign, ctx.StreetName);
                if (turnIndex == 1)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Atención patrullas del sector {0}, {1} en persecución. {2}, incorpórense al cierre de vías paralelas.",
                        ctx.ZoneName, ctx.PlayerCallsign, ctx.PartnerCallsign);
                if (turnIndex == 2)
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} en prioritario hacia {1}, coordinamos bloqueo preventivo si gira hacia zona residencial.",
                        ctx.PartnerCallsign, ctx.StreetName);
                return string.Format(CultureInfo.InvariantCulture,
                    "{0}, mantenemos distancia de seguridad por tráfico denso, informaremos de cualquier cambio de rumbo.",
                    ctx.PlayerCallsign);
            }

            // General realistic patrol / callout status exchange.
            string[] statusOpeners =
            {
                string.Format(CultureInfo.InvariantCulture, "{0} a {1}, nos mantenemos en patrulla preventiva por {2} sin incidencias destacables.", ctx.PlayerCallsign, ctx.CentralName, ctx.StreetName),
                string.Format(CultureInfo.InvariantCulture, "{0} a {1}, atendiendo requerimiento en {2} ({3}), aseguramos el entorno con los compañeros.", ctx.PlayerCallsign, ctx.CentralName, ctx.StreetName, ctx.ZoneName)
            };
            if (turnIndex == 0) return statusOpeners[Math.Abs(rng.Next()) % statusOpeners.Length];
            if (turnIndex == 1)
                return string.Format(CultureInfo.InvariantCulture,
                    "Recibido {0} en {1}, se registra posición. Mantengan canal atento por posibles avisos en la zona.",
                    ctx.PlayerCallsign, ctx.StreetName);
            if (turnIndex == 2)
                return string.Format(CultureInfo.InvariantCulture,
                    "{0} copiado en frecuencia, cubrimos el sector contiguo a {1} por si necesitáis relevo.",
                    ctx.PartnerCallsign, ctx.StreetName);
            return string.Format(CultureInfo.InvariantCulture,
                "Perfecto {0}, gracias por la cobertura, continuamos operativos en la zona.",
                ctx.PartnerCallsign);
        }
    }
}
