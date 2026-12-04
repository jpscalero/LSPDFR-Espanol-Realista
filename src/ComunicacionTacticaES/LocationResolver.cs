using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using LSPD_First_Response.Engine.Scripting;
using LSPD_First_Response.Mod.API;
using Rage;

namespace ComunicacionTacticaES
{
    internal sealed class ResolvedLocation
    {
        public string StreetDisplayES;
        public string StreetWavPath;
        public string ZoneDisplayES;
        public string ZoneWavPath;
        public string ZoneKey;
    }

    internal sealed class ResolvedVehicleAudio
    {
        public string ModelWavPath;
        public string ColorWavPath;
        public string ColorNameES;
    }

    internal sealed class LocationResolver
    {
        private readonly string _scannerRoot;
        private readonly Dictionary<string, string> _streetWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _streetBaseWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _areaWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _areaEsWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _modelWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _colorWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private sealed class RgbColorEntry
        {
            public string FileStem;
            public string SpanishName;
            public int R;
            public int G;
            public int B;
            public RgbColorEntry(string stem, string es, int r, int g, int b)
            {
                FileStem = stem;
                SpanishName = es;
                R = r;
                G = g;
                B = b;
            }
        }

        private static readonly RgbColorEntry[] ColorPalette = new RgbColorEntry[]
        {
            new RgbColorEntry("COLOR_BLACK_01", "negro", 15, 15, 15),
            new RgbColorEntry("COLOR_GRAPHITE_01", "grafito", 50, 52, 56),
            new RgbColorEntry("COLOR_DARK_GREY_01", "gris oscuro", 75, 78, 82),
            new RgbColorEntry("COLOR_GREY_01", "gris", 125, 128, 132),
            new RgbColorEntry("COLOR_LIGHT_GREY_01", "gris claro", 172, 175, 178),
            new RgbColorEntry("COLOR_SILVER_01", "plateado", 198, 202, 208),
            new RgbColorEntry("COLOR_WHITE_01", "blanco", 240, 240, 240),
            new RgbColorEntry("COLOR_DARK_RED_01", "rojo oscuro", 115, 18, 20),
            new RgbColorEntry("COLOR_RED_01", "rojo", 195, 28, 32),
            new RgbColorEntry("COLOR_MAROON_01", "guinda", 110, 20, 42),
            new RgbColorEntry("COLOR_DARK_BLUE_01", "azul oscuro", 20, 42, 110),
            new RgbColorEntry("COLOR_BLUE_01", "azul", 35, 92, 195),
            new RgbColorEntry("COLOR_LIGHT_BLUE_01", "azul claro", 105, 165, 225),
            new RgbColorEntry("COLOR_AQUA_01", "turquesa", 45, 185, 195),
            new RgbColorEntry("COLOR_DARK_GREEN_01", "verde oscuro", 22, 85, 38),
            new RgbColorEntry("COLOR_GREEN_01", "verde", 42, 150, 62),
            new RgbColorEntry("COLOR_LIGHT_GREEN_01", "verde claro", 120, 205, 115),
            new RgbColorEntry("COLOR_YELLOW_01", "amarillo", 230, 198, 36),
            new RgbColorEntry("COLOR_GOLD_01", "dorado", 190, 152, 65),
            new RgbColorEntry("COLOR_ORANGE_01", "naranja", 225, 112, 28),
            new RgbColorEntry("COLOR_BROWN_01", "café", 120, 75, 42),
            new RgbColorEntry("COLOR_DARK_BROWN_01", "café oscuro", 68, 42, 24),
            new RgbColorEntry("COLOR_BEIGE_01", "beige", 205, 188, 150),
            new RgbColorEntry("COLOR_PURPLE_01", "morado", 122, 46, 165),
            new RgbColorEntry("COLOR_PINK_01", "rosa", 225, 115, 168)
        };

        private static readonly string[,] ZoneTranslations = new string[,]
        {
            { "Downtown Los Santos", "Centro de Los Santos" },
            { "Los Santos International Airport", "Aeropuerto Internacional de Los Santos" },
            { "Los Santos Golf Club", "Club de Golf de Los Santos" },
            { "Port of South Los Santos", "Puerto Sur de Los Santos" },
            { "Bolingbroke Penitentiary", "Penitenciaría de Bolingbroke" },
            { "Bollingbroke Penitentiary", "Penitenciaría de Bolingbroke" },
            { "Grand Senora Desert", "Desierto de Gran Señora" },
            { "Great Chaparral", "Gran Chaparral" },
            { "Chiliad Mountain State Wilderness", "Reserva Natural del Monte Chiliad" },
            { "Tataviam Mountains", "Montañas Tataviam" },
            { "Paleto Bay", "Bahía de Paleto" },
            { "Paleto Cove", "Cala de Paleto" },
            { "Paleto Forest", "Bosque de Paleto" },
            { "Vespucci Beach", "Playa de Vespucci" },
            { "Vespucci Canals", "Canales de Vespucci" },
            { "Vinewood Hills", "Colinas de Vinewood" },
            { "Rockford Hills", "Colinas de Rockford" },
            { "Chamberlain Hills", "Colinas de Chamberlain" },
            { "Pacific Bluffs", "Acantilados del Pacífico" },
            { "Little Seoul", "Pequeño Seúl" },
            { "El Burro Heights", "Altos de El Burro" },
            { "Murrieta Heights", "Altos de Murrieta" },
            { "Palomino Highlands", "Tierras Altas de Palomino" },
            { "Cypress Flats", "Llanos de Cypress" },
            { "Pillbox Hill", "Colina de Pillbox" },
            { "Tongva Hills", "Colinas de Tongva" },
            { "Tongva Valley", "Valle de Tongva" },
            { "Banham Canyon", "Cañón Banham" },
            { "Raton Canyon", "Cañón Ratón" },
            { "Braddock Pass", "Paso de Braddock" },
            { "Alamo Sea", "Mar de Álamo" },
            { "Mount Chiliad", "Monte Chiliad" },
            { "Mount Gordo", "Monte Gordo" },
            { "Mount Josiah", "Monte Josiah" },
            { "Fort Zancudo", "Fuerte Zancudo" },
            { "Textile City", "Distrito Textil" },
            { "Elysian Island", "Isla Elysian" },
            { "Humane Labs and Research", "Laboratorios Humane" },
            { "Humane Labs", "Laboratorios Humane" },
            { "East Los Santos", "Este de Los Santos" },
            { "South Los Santos", "Sur de Los Santos" },
            { "East Vinewood", "Este de Vinewood" },
            { "West Vinewood", "Oeste de Vinewood" },
            { "Downtown Vinewood", "Centro de Vinewood" },
            { "Vinewood Racetrack", "Hipódromo de Vinewood" },
            { "North Chumash", "Norte de Chumash" },
            { "Galileo Observatory", "Observatorio Galileo" },
            { "Galileo Park", "Parque Galileo" },
            { "Pacific Ocean", "Océano Pacífico" },
            { "Maze Bank Arena", "Estadio Maze Bank" },
            { "Backlot City", "Estudios Backlot" },
            { "Davis Quartz", "Cantera de Davis" },
            { "Land Act Dam", "Presa Land Act" },
            { "Land Act Reservoir", "Embalse Land Act" },
            { "Palmer-Taylor Power Station", "Central Eléctrica Palmer-Taylor" },
            { "RON Alternates Wind Farm", "Parque Eólico RON Alternates" },
            { "Senora Way Wind Farm", "Parque Eólico de Señora" },
            { "Braddock Tunnel", "Túnel de Braddock" },
            { "Calafia Bridge", "Puente Calafia" },
            { "Redwood Lights Track", "Circuito Redwood" },
            { "NOOSE HQ", "Cuartel General de NOOSE" },
            { "Richman Glen", "Cañada de Richman" },
            { "Zancudo River", "Río Zancudo" },
            { "Lago Zancudo", "Lago Zancudo" },
            { "Baytree Canyon", "Cañón Baytree" },
            { "Cassidy Creek", "Arroyo Cassidy" },
            { "Cape Catfish", "Cabo Catfish" },
            { "Procopio Beach", "Playa Procopio" },
            { "Del Perro Beach", "Playa de Del Perro" },
            { "GWC and Golfing Society", "Club de Golf de Los Santos" },
            { "GWC Golf Club", "Club de Golf de Los Santos" },
            { "San Chianski Mountain Range", "Sierra de San Chianski" },
            { "Utopia Gardens", "Jardines Utopía" },
            { "Los Santos Freeway", "Autopista de Los Santos" },
            { "La Puerta Freeway", "Autopista La Puerta" },
            { "Chilliad Mountain State Wilderness", "Reserva Natural del Monte Chiliad" }
        };

        private static readonly string[,] ZoneAudioAliases = new string[,]
        {
            { "DOWNTOWNLOSSANTOS", "DOWNTOWN" },
            { "LOSSANTOSINTERNATIONALAIRPORT", "LOSSANTOSINTERNATIONAL" },
            { "LOSSANTOSGOLFCLUB", "GWCGOLFCLUB" },
            { "GWCANDGOLFINGSOCIETY", "GWCGOLFCLUB" },
            { "HUMANELABSANDRESEARCH", "HUMANELABS" },
            { "ALAMOSEA", "THEALAMOSEA" },
            { "BRADDOCKTUNNEL", "THEBRADDOCKTUNNEL" },
            { "CALAFIABRIDGE", "THECALAFIABRIDGE" },
            { "REDWOODLIGHTSTRACK", "THEREDWOODLIGHTSTRACK" },
            { "SENORAWAYWINDFARM", "SENORAWINDFARM" },
            { "SANCHIANSKIMOUNTAINRANGE", "SANCHIANSKIMOUNTAINS" },
            { "MAZEBANKARENA", "THESTADIUM" },
            { "STAB", "STABCITY" }
        };

        private static readonly string[,] VehicleModelAliases = new string[,]
        {
            { "POLICE", "POLICECAR" },
            { "POLICE2", "POLICECAR" },
            { "POLICE3", "POLICECAR" },
            { "POLICE4", "POLICECAR" },
            { "POLMAV", "POLICEMAVERICK" },
            { "PBUS", "POLICETRANSPORT" },
            { "POLICET", "POLICETRANSPORT" },
            { "SUPERD", "SUPERDIAMOND" },
            { "FIRETRUK", "FIRETRUCK" },
            { "DLOADER", "DUNELOADER" },
            { "TUG", "TUGBOAT" },
            { "UTILLITRUCK", "UTILITYTRUCK" },
            { "UTILLITRUCK2", "UTILITYTRUCK" },
            { "UTILLITRUCK3", "UTILITYTRUCK" },
            { "TOWTRUCK2", "TOWTRUCK" },
            { "RANCHERXL2", "RANCHERXL" },
            { "TIPTRUCK2", "TIPTRUCK" },
            { "COG552", "COG55" },
            { "COGNOSCENTI2", "COGNOSCENTI" },
            { "SULTANRS", "SULTAN" },
            { "BALLER2", "BALLER" },
            { "BUFFALO2", "BUFFALO" },
            { "CAVALCADE2", "CAVALCADE" },
            { "DOMINATOR2", "DOMINATOR" },
            { "BANSHEE2", "BANSHEE" },
            { "FELON2", "FELON" },
            { "ORACLE2", "ORACLE" },
            { "MESA2", "MESA" },
            { "MESA3", "MESA" },
            { "REBEL2", "REBEL" },
            { "SANDKING2", "SANDKING" },
            { "EMPEROR2", "EMPEROR" },
            { "EMPEROR3", "EMPEROR" },
            { "TORNADO2", "TORNADO" },
            { "TORNADO3", "TORNADO" },
            { "TORNADO4", "TORNADO" },
            { "VOODOO2", "VOODOO" },
            { "BLISTA2", "BLISTA" },
            { "DUNE2", "DUNE" }
        };

        public LocationResolver(string scannerRoot) : this(scannerRoot, null)
        {
        }

        public LocationResolver(string scannerRoot, Action<string> logger)
        {
            _scannerRoot = scannerRoot ?? string.Empty;
            IndexFolder(Path.Combine(_scannerRoot, "STREETS"), "STREET_", _streetWavs, _streetBaseWavs);
            IndexFolder(Path.Combine(_scannerRoot, "AREAS"), "AREA_", _areaWavs, null);
            BuildSpanishZoneIndex();
            IndexVehicleModels(Path.Combine(_scannerRoot, "CAR_MODEL"), _modelWavs);
            IndexExactFolder(Path.Combine(_scannerRoot, "COLOUR"), _colorWavs);
            if (logger != null)
            {
                logger("[ComunicacionTacticaES] Indexadas " + _streetWavs.Count + " calles, " + _areaWavs.Count + " zonas, " + _modelWavs.Count + " modelos.");
            }
        }

        private void BuildSpanishZoneIndex()
        {
            for (int i = 0; i < ZoneTranslations.GetLength(0); i++)
            {
                string enKey = NormalizeKey(ZoneTranslations[i, 0]);
                string esKey = NormalizeKey(ZoneTranslations[i, 1]);
                if (string.IsNullOrEmpty(enKey) || string.IsNullOrEmpty(esKey)) continue;
                string wav = LookupAreaByKey(enKey);
                if (!string.IsNullOrEmpty(wav) && !_areaEsWavs.ContainsKey(esKey))
                {
                    _areaEsWavs[esKey] = wav;
                }
            }
        }

        private string LookupAreaByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string wav;
            if (_areaWavs.TryGetValue(key, out wav)) return wav;
            if (!key.StartsWith("THE", StringComparison.OrdinalIgnoreCase) && _areaWavs.TryGetValue("THE" + key, out wav)) return wav;
            for (int i = 0; i < ZoneAudioAliases.GetLength(0); i++)
            {
                if (string.Equals(key, ZoneAudioAliases[i, 0], StringComparison.OrdinalIgnoreCase))
                {
                    if (_areaWavs.TryGetValue(ZoneAudioAliases[i, 1], out wav)) return wav;
                }
            }
            return null;
        }

        private static string StripTakeSuffix(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return string.Empty;
            int uIdx = stem.LastIndexOf('_');
            if (uIdx > 1 && stem.Length - uIdx == 3 && stem[uIdx + 1] == '0' && char.IsDigit(stem[uIdx + 2]))
            {
                return stem.Substring(0, uIdx);
            }
            return stem;
        }

        private static void IndexVehicleModels(string folder, Dictionary<string, string> target)
        {
            if (!Directory.Exists(folder)) return;
            string[] files = Directory.GetFiles(folder, "*.wav", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string full = files[i];
                string stem = Path.GetFileNameWithoutExtension(full);
                if (!target.ContainsKey(stem))
                {
                    target[stem] = full;
                }
                if (!stem.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    string baseStem = StripTakeSuffix(stem);
                    string norm = NormalizeKey(baseStem);
                    if (!string.IsNullOrEmpty(norm) && !target.ContainsKey(norm))
                    {
                        target[norm] = full;
                    }
                    string rawCompact = baseStem.Replace("_", string.Empty).ToUpperInvariant();
                    if (!string.IsNullOrEmpty(rawCompact) && !target.ContainsKey(rawCompact))
                    {
                        target[rawCompact] = full;
                    }
                }
            }
        }

        private static void IndexExactFolder(string folder, Dictionary<string, string> target)
        {
            if (!Directory.Exists(folder)) return;
            string[] files = Directory.GetFiles(folder, "*.wav", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                string stem = Path.GetFileNameWithoutExtension(files[i]);
                if (!target.ContainsKey(stem))
                {
                    target[stem] = files[i];
                }
            }
        }

        private static void IndexFolder(string folder, string prefix, Dictionary<string, string> target, Dictionary<string, string> baseTarget)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }
            string[] files = Directory.GetFiles(folder, "*.wav", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string full = files[i];
                string stem = Path.GetFileNameWithoutExtension(full);
                if (stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    stem = stem.Substring(prefix.Length);
                }
                string norm = NormalizeKey(stem);
                if (!string.IsNullOrEmpty(norm) && !target.ContainsKey(norm))
                {
                    target[norm] = full;
                }
                string strippedTake = StripTakeSuffix(stem);
                if (!string.Equals(strippedTake, stem, StringComparison.Ordinal))
                {
                    string stripped = NormalizeKey(strippedTake);
                    if (!string.IsNullOrEmpty(stripped) && !target.ContainsKey(stripped))
                    {
                        target[stripped] = full;
                    }
                }
                if (baseTarget != null)
                {
                    string baseKey = ExtractStreetBaseKey(strippedTake);
                    if (!string.IsNullOrEmpty(baseKey) && !baseTarget.ContainsKey(baseKey))
                    {
                        baseTarget[baseKey] = full;
                    }
                }
            }
        }

        private static string RemoveDiacritics(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string formD = text.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(formD.Length);
            for (int i = 0; i < formD.Length; i++)
            {
                char ch = formD[i];
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static bool IsRoadTypeToken(string upperToken)
        {
            switch (upperToken)
            {
                case "BOULEVARD":
                case "BLVD":
                case "AVENUE":
                case "AVE":
                case "STREET":
                case "ST":
                case "DRIVE":
                case "DR":
                case "ROAD":
                case "RD":
                case "FREEWAY":
                case "FWY":
                case "HIGHWAY":
                case "HWY":
                case "PARKWAY":
                case "PKWY":
                case "LANE":
                case "LN":
                case "PLACE":
                case "PL":
                case "COURT":
                case "CT":
                case "WAY":
                case "TRAIL":
                case "TUNNEL":
                case "BRIDGE":
                case "PROMENADE":
                case "INCLINE":
                case "CIRCUS":
                case "PASSAGE":
                case "GARDENS":
                case "RIDGE":
                case "ESTATE":
                case "VISTA":
                    return true;
                default:
                    return false;
            }
        }

        private static string ExtractStreetBaseKey(string text)
        {
            string plain = RemoveDiacritics(text).Trim().ToUpperInvariant().Replace("'", string.Empty);
            StringBuilder clean = new StringBuilder(plain.Length);
            for (int i = 0; i < plain.Length; i++)
            {
                char c = plain[i];
                clean.Append(((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) ? c : ' ');
            }
            string[] tokens = clean.ToString().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder(plain.Length);
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = ExpandToken(tokens[i]);
                if (!IsRoadTypeToken(tok))
                {
                    sb.Append(tok);
                }
            }
            return sb.ToString();
        }

        private static string ExpandToken(string token)
        {
            switch (token)
            {
                case "BLVD": return "BOULEVARD";
                case "AVE": return "AVENUE";
                case "ST": return "STREET";
                case "DR": return "DRIVE";
                case "RD": return "ROAD";
                case "FWY": return "FREEWAY";
                case "HWY": return "HIGHWAY";
                case "PKWY": return "PARKWAY";
                case "LN": return "LANE";
                case "PL": return "PLACE";
                case "CT": return "COURT";
                case "MT": return "MOUNT";
                case "N": return "NORTH";
                case "S": return "SOUTH";
                case "E": return "EAST";
                case "W": return "WEST";
                case "BOLLINGBROKE": return "BOLINGBROKE";
                case "CHILLIAD": return "CHILIAD";
                case "GRANDE": return "GRAND";
                case "PORCOPIO": return "PROCOPIO";
                default: return token;
            }
        }

        public static string NormalizeKey(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            // Normalizar tildes/diacríticos antes de tokenizar ("Cañón" -> "CANON", nunca "CA N"),
            // y retirar apóstrofes antes de dividir ("Adam's" -> "ADAMS", no "ADAM SOUTH").
            string ascii = RemoveDiacritics(text);
            string upper = ascii.Trim().ToUpperInvariant().Replace("'", string.Empty);
            StringBuilder clean = new StringBuilder(upper.Length);
            for (int i = 0; i < upper.Length; i++)
            {
                char c = upper[i];
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    clean.Append(c);
                }
                else
                {
                    clean.Append(' ');
                }
            }
            string[] tokens = clean.ToString().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder result = new StringBuilder(upper.Length);
            for (int i = 0; i < tokens.Length; i++)
            {
                result.Append(ExpandToken(tokens[i]));
            }
            return result.ToString();
        }

        private static string ApplySpanishToponymReplacements(string asciiLower)
        {
            string s = asciiLower;
            s = s.Replace("gran oceano", "great ocean");
            s = s.Replace("pico del mirador", "mirador");
            return s;
        }

        private static void AddSpanishStreetVariants(string rawPiece, List<string> outKeys)
        {
            if (string.IsNullOrWhiteSpace(rawPiece)) return;
            string ascii = RemoveDiacritics(rawPiece).Trim();
            string lower = ascii.ToLowerInvariant();
            string mapped = ApplySpanishToponymReplacements(lower);

            string[,] rules = new string[,]
            {
                { "camino de acceso a ", "Access Road", "Approach" },
                { "camino de acceso ", "Access Road", "Approach" },
                { "acceso a ", "Approach", "Access Road" },
                { "pasaje de la ", "Court", "Passage" },
                { "pasaje de ", "Court", "Passage" },
                { "pasaje del ", "Court", "Passage" },
                { "pasaje ", "Court", "Passage" },
                { "autopista de la ", "Freeway", "Highway" },
                { "autopista de ", "Freeway", "Highway" },
                { "autopista del ", "Freeway", "Highway" },
                { "autopista ", "Freeway", "Highway" },
                { "autovia de ", "Freeway", "Highway" },
                { "autovia ", "Freeway", "Highway" },
                { "bulevar de la ", "Boulevard", "Parkway" },
                { "bulevar de ", "Boulevard", "Parkway" },
                { "bulevar del ", "Boulevard", "Parkway" },
                { "bulevar ", "Boulevard", "Parkway" },
                { "avenida de la ", "Avenue", "Street" },
                { "avenida de ", "Avenue", "Street" },
                { "avenida del ", "Avenue", "Street" },
                { "avenida ", "Avenue", "Street" },
                { "calle de la ", "Street", "Avenue" },
                { "calle de ", "Street", "Avenue" },
                { "calle del ", "Street", "Avenue" },
                { "calle ", "Street", "Avenue" },
                { "paseo maritimo de ", "Promenade", "Street Promenade" },
                { "paseo maritimo ", "Promenade", "Street Promenade" },
                { "paseo de la ", "Drive", "Place" },
                { "paseo de ", "Drive", "Place" },
                { "paseo del ", "Drive", "Place" },
                { "paseo ", "Drive", "Place" },
                { "carretera de la ", "Highway", "Road" },
                { "carretera de ", "Highway", "Road" },
                { "carretera del ", "Highway", "Road" },
                { "carretera ", "Highway", "Road" },
                { "camino de la ", "Road", "Way" },
                { "camino de ", "Road", "Way" },
                { "camino del ", "Road", "Way" },
                { "camino ", "Road", "Way" },
                { "tunel de ", "Tunnel", "" },
                { "tunel del ", "Tunnel", "" },
                { "tunel ", "Tunnel", "" },
                { "puente de ", "Bridge", "Road" },
                { "puente ", "Bridge", "Road" },
                { "paso elevado de ", "Overpass", "Viaduct" },
                { "paso elevado ", "Overpass", "Viaduct" },
                { "plaza de ", "Place", "Circus" },
                { "plaza ", "Place", "Circus" },
                { "glorieta de ", "Circus", "Place" },
                { "glorieta ", "Circus", "Place" },
                { "carril ", "Lane", "Drive" },
                { "sendero de ", "Trail", "Way" },
                { "sendero ", "Trail", "Way" },
                { "mirador ", "Vista", "Drive" },
                { "jardines ", "Gardens", "" },
                { "cuesta de ", "Incline", "" },
                { "cuesta ", "Incline", "" },
                { "loma ", "Ridge", "Drive" },
                { "finca ", "Estate", "" },
                { "callejon ", "Alley", "Way" },
                { "ruta ", "", "" },
                { "pista ", "", "" }
            };

            string[] sources = mapped == lower ? new string[] { ascii } : new string[] { mapped, ascii };
            for (int si = 0; si < sources.Length; si++)
            {
                string cur = sources[si];
                string curLower = cur.ToLowerInvariant();
                for (int r = 0; r < rules.GetLength(0); r++)
                {
                    string pref = rules[r, 0];
                    if (curLower.StartsWith(pref, StringComparison.Ordinal))
                    {
                        string rest = cur.Substring(pref.Length).Trim();
                        if (pref == "ruta ")
                        {
                            outKeys.Add(NormalizeKey("Route " + rest));
                            continue;
                        }
                        if (pref == "pista ")
                        {
                            outKeys.Add(NormalizeKey("Runway " + rest));
                            continue;
                        }

                        string suf1 = rules[r, 1];
                        string suf2 = rules[r, 2];

                        // En "de la …" el articulo forma parte del nombre propio
                        // ("Autopista de La Puerta" -> "LA PUERTA FREEWAY", no "PUERTA FREEWAY").
                        if (pref.EndsWith(" de la ", StringComparison.Ordinal) && rest.Length > 0)
                        {
                            if (!string.IsNullOrEmpty(suf1)) outKeys.Add(NormalizeKey("La " + rest + " " + suf1));
                            if (!string.IsNullOrEmpty(suf2)) outKeys.Add(NormalizeKey("La " + rest + " " + suf2));
                        }
                        if (!string.IsNullOrEmpty(suf1)) outKeys.Add(NormalizeKey(rest + " " + suf1));
                        if (!string.IsNullOrEmpty(suf2)) outKeys.Add(NormalizeKey(rest + " " + suf2));
                        if (suf1 == "Boulevard") outKeys.Add(NormalizeKey("Boulevard " + rest));

                        // Conservar articulo dentro del nombre propio cuando el tipo de via" +
                        // estaba delante ("Autopista Del Perro" -> "DEL PERRO FREEWAY",
                        // "Bulevar Del Perro" -> "BOULEVARD DEL PERRO").
                        int artIdx = pref.IndexOf(" de", StringComparison.Ordinal);
                        if (artIdx > 0 && rest.Length > 0)
                        {
                            string typeOnly = pref.Substring(0, artIdx);
                            string afterType = cur.Substring(typeOnly.Length).Trim();
                            if (afterType.Length > 0)
                            {
                                if (!string.IsNullOrEmpty(suf1))
                                {
                                    outKeys.Add(NormalizeKey(afterType + " " + suf1));
                                    outKeys.Add(NormalizeKey(suf1 + " " + afterType));
                                }
                                if (!string.IsNullOrEmpty(suf2))
                                {
                                    outKeys.Add(NormalizeKey(afterType + " " + suf2));
                                    outKeys.Add(NormalizeKey(suf2 + " " + afterType));
                                }
                                outKeys.Add(NormalizeKey(afterType));

                                // Conservar tambien el articulo propio tras la preposicion:
                                // "Autopista de La Puerta" -> "LA PUERTA FREEWAY" (el nombre real lleva "La").
                                string[] artTokens = afterType.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                                if (artTokens.Length > 1 &&
                                    (string.Equals(artTokens[0], "de", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(artTokens[0], "del", StringComparison.OrdinalIgnoreCase)))
                                {
                                    string coreName = string.Join(" ", artTokens, 1, artTokens.Length - 1);
                                    if (!string.IsNullOrEmpty(suf1))
                                    {
                                        outKeys.Add(NormalizeKey(coreName + " " + suf1));
                                        outKeys.Add(NormalizeKey(suf1 + " " + coreName));
                                    }
                                    if (!string.IsNullOrEmpty(suf2))
                                    {
                                        outKeys.Add(NormalizeKey(coreName + " " + suf2));
                                        outKeys.Add(NormalizeKey(suf2 + " " + coreName));
                                    }
                                    outKeys.Add(NormalizeKey(coreName));
                                }
                            }
                        }

                        // Probar inversión de cardinal al final en español ("Bulevar Eclipse Oeste" -> "West Eclipse Boulevard")
                        string[] cardEs = new string[] { " norte", " sur", " este", " oeste" };
                        string[] cardEn = new string[] { "North ", "South ", "East ", "West " };
                        string restLow = rest.ToLowerInvariant();
                        for (int c = 0; c < cardEs.Length; c++)
                        {
                            if (restLow.EndsWith(cardEs[c], StringComparison.Ordinal))
                            {
                                string core = rest.Substring(0, rest.Length - cardEs[c].Length).Trim();
                                string reordered = cardEn[c] + core;
                                if (!string.IsNullOrEmpty(suf1)) outKeys.Add(NormalizeKey(reordered + " " + suf1));
                                if (!string.IsNullOrEmpty(suf2)) outKeys.Add(NormalizeKey(reordered + " " + suf2));
                                outKeys.Add(NormalizeKey(reordered));
                            }
                        }

                        // Caso "Canon Banham" / "Bahia X" -> "Banham Canyon" / "X Bay"
                        string[] geoEs = new string[] { "canon de ", "canon ", "bahia de ", "bahia ", "paso de ", "paso " };
                        string[] geoEn = new string[] { " Canyon", " Canyon", " Bay", " Bay", " Pass", " Pass" };
                        for (int g = 0; g < geoEs.Length; g++)
                        {
                            if (restLow.StartsWith(geoEs[g], StringComparison.Ordinal))
                            {
                                string tail = rest.Substring(geoEs[g].Length).Trim();
                                string flipped = tail + geoEn[g];
                                if (!string.IsNullOrEmpty(suf1)) outKeys.Add(NormalizeKey(flipped + " " + suf1));
                                if (!string.IsNullOrEmpty(suf2)) outKeys.Add(NormalizeKey(flipped + " " + suf2));
                                outKeys.Add(NormalizeKey(flipped));
                            }
                        }
                        break;
                    }
                }
                // Tambien probar el fragmento directo con sustantivos geograficos invertidos ("Canon Banham" -> "Banham Canyon")
                if (curLower.StartsWith("canon ", StringComparison.Ordinal))
                {
                    string tail = cur.Substring(6).Trim();
                    outKeys.Add(NormalizeKey(tail + " Canyon Drive"));
                    outKeys.Add(NormalizeKey(tail + " Canyon"));
                }
                outKeys.Add(NormalizeKey(cur));
            }
        }

        public static string NormalizeSpanishStreetKey(string rawStreet)
        {
            if (string.IsNullOrWhiteSpace(rawStreet)) return string.Empty;
            List<string> candidates = new List<string>();
            AddSpanishStreetVariants(rawStreet, candidates);
            return candidates.Count > 0 ? candidates[0] : NormalizeKey(rawStreet);
        }

        public int StreetCount { get { return _streetWavs.Count; } }
        public int AreaCount { get { return _areaWavs.Count; } }

        public ResolvedLocation Resolve(Vector3 pos)
        {
            string rawStreet = string.Empty;
            try
            {
                rawStreet = World.GetStreetName(pos) ?? string.Empty;
            }
            catch
            {
                rawStreet = string.Empty;
            }

            string zoneName = string.Empty;
            string zoneAudio = string.Empty;
            try
            {
                WorldZone wz = Functions.GetZoneAtPosition(pos);
                if (wz != null)
                {
                    zoneName = wz.RealAreaName ?? string.Empty;
                    zoneAudio = wz.AudioName ?? string.Empty;
                }
            }
            catch
            {
                zoneName = string.Empty;
            }

            return ResolveNames(rawStreet, zoneName, zoneAudio);
        }

        private string ResolveSingleStreetPiece(string piece)
        {
            if (string.IsNullOrWhiteSpace(piece)) return null;
            string wav;
            string sk = NormalizeKey(piece);
            if (!string.IsNullOrEmpty(sk) && _streetWavs.TryGetValue(sk, out wav))
            {
                return wav;
            }
            List<string> candidates = new List<string>();
            AddSpanishStreetVariants(piece, candidates);
            for (int i = 0; i < candidates.Count; i++)
            {
                string cand = candidates[i];
                if (!string.IsNullOrEmpty(cand) && _streetWavs.TryGetValue(cand, out wav))
                {
                    return wav;
                }
            }

            // Ultimo recurso sin tipo de via ("Carretera Joshua" -> "JOSHUA", "Carretera del Gran Oceano" -> "GREATOCEAN")
            string ascii = RemoveDiacritics(piece).Trim();
            string mapped = ApplySpanishToponymReplacements(ascii.ToLowerInvariant());
            string baseKey = ExtractStreetBaseKey(mapped);
            if (!string.IsNullOrEmpty(baseKey) && _streetBaseWavs.TryGetValue(baseKey, out wav))
            {
                return wav;
            }
            // Si empieza por preposicion o tipo de via espanol ("carretera del ...", "camino o'neil"), extraer cola sin prefijo
            string[] prefixes = new string[]
            {
                "autopista de la ", "autopista de ", "autopista del ", "autopista ",
                "bulevar de la ", "bulevar de ", "bulevar del ", "bulevar ",
                "avenida de la ", "avenida de ", "avenida del ", "avenida ",
                "calle de la ", "calle de ", "calle del ", "calle ",
                "paseo maritimo de ", "paseo maritimo ", "paseo de la ", "paseo de ", "paseo del ", "paseo ",
                "carretera de la ", "carretera de ", "carretera del ", "carretera ",
                "camino de la ", "camino de ", "camino del ", "camino ",
                "tunel de ", "tunel ", "puente de ", "puente ", "plaza de ", "plaza ",
                "glorieta de ", "glorieta ", "carril ", "sendero de ", "sendero "
            };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (mapped.StartsWith(prefixes[i], StringComparison.Ordinal))
                {
                    string rest = mapped.Substring(prefixes[i].Length).Trim();
                    string restBase = ExtractStreetBaseKey(rest);
                    if (!string.IsNullOrEmpty(restBase) && _streetBaseWavs.TryGetValue(restBase, out wav))
                    {
                        return wav;
                    }
                    // Invertir cardinal al final ("Rockford Norte" -> "North Rockford")
                    string[] cardEs = new string[] { " norte", " sur", " este", " oeste" };
                    string[] cardEn = new string[] { "NORTH", "SOUTH", "EAST", "WEST" };
                    for (int c = 0; c < cardEs.Length; c++)
                    {
                        if (rest.EndsWith(cardEs[c], StringComparison.Ordinal))
                        {
                            string coreBase = ExtractStreetBaseKey(rest.Substring(0, rest.Length - cardEs[c].Length));
                            if (!string.IsNullOrEmpty(coreBase) && _streetBaseWavs.TryGetValue(cardEn[c] + coreBase, out wav))
                            {
                                return wav;
                            }
                        }
                    }
                    break;
                }
            }
            return null;
        }

        private string ResolveStreetWav(string rawStreet)
        {
            if (string.IsNullOrWhiteSpace(rawStreet)) return null;
            string direct = ResolveSingleStreetPiece(rawStreet);
            if (!string.IsNullOrEmpty(direct)) return direct;

            if (rawStreet.IndexOf('/') >= 0 || rawStreet.IndexOf('&') >= 0)
            {
                string[] parts = rawStreet.Split(new char[] { '/', '&' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string partWav = ResolveSingleStreetPiece(parts[i]);
                    if (!string.IsNullOrEmpty(partWav)) return partWav;
                }
            }
            return null;
        }

        public ResolvedLocation ResolveNames(string rawStreet, string zoneName, string zoneAudio)
        {
            rawStreet = rawStreet ?? string.Empty;
            zoneName = zoneName ?? string.Empty;
            zoneAudio = zoneAudio ?? string.Empty;

            ResolvedLocation res = new ResolvedLocation();
            res.StreetDisplayES = FormatStreetES(rawStreet);
            res.StreetWavPath = ResolveStreetWav(rawStreet);

            res.ZoneDisplayES = TranslateZoneES(zoneName);
            string zk1 = NormalizeKey(zoneAudio);
            if (zk1.StartsWith("AREA", StringComparison.OrdinalIgnoreCase))
            {
                zk1 = zk1.Substring(4);
            }
            string zk2 = NormalizeKey(zoneName);
            res.ZoneKey = zk2;
            string zwav = LookupAreaByKey(zk1);
            if (string.IsNullOrEmpty(zwav))
            {
                zwav = LookupAreaByKey(zk2);
            }
            if (string.IsNullOrEmpty(zwav) && !string.IsNullOrEmpty(zk2))
            {
                _areaEsWavs.TryGetValue(zk2, out zwav);
            }
            res.ZoneWavPath = zwav;

            return res;
        }

        public string ResolveVehicleModelName(string modelName)
        {
            if (string.IsNullOrWhiteSpace(modelName)) return null;
            string raw = modelName.Trim();
            string mw;
            if (_modelWavs.TryGetValue(raw, out mw)) return mw;

            string compact = raw.Replace("_", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();
            if (_modelWavs.TryGetValue(compact, out mw)) return mw;

            string norm = NormalizeKey(raw);
            if (!string.IsNullOrEmpty(norm) && _modelWavs.TryGetValue(norm, out mw)) return mw;

            for (int i = 0; i < VehicleModelAliases.GetLength(0); i++)
            {
                if (string.Equals(compact, VehicleModelAliases[i, 0], StringComparison.OrdinalIgnoreCase))
                {
                    if (_modelWavs.TryGetValue(VehicleModelAliases[i, 1], out mw)) return mw;
                }
            }

            if (compact.Length > 2 && char.IsDigit(compact[compact.Length - 1]))
            {
                string trimmedDigit = compact.Substring(0, compact.Length - 1);
                if (_modelWavs.TryGetValue(trimmedDigit, out mw)) return mw;
            }
            return null;
        }

        public ResolvedVehicleAudio ResolveVehicle(Vehicle veh)
        {
            ResolvedVehicleAudio info = new ResolvedVehicleAudio();
            if (veh == null || !veh.IsValid())
            {
                return info;
            }
            try
            {
                string hex = string.Format("0x{0:X8}", veh.Model.Hash);
                string mw;
                if (_modelWavs.TryGetValue(hex, out mw))
                {
                    info.ModelWavPath = mw;
                }
                else
                {
                    info.ModelWavPath = ResolveVehicleModelName(veh.Model.Name);
                }
                Color c = veh.PrimaryColor;
                RgbColorEntry best = ColorPalette[0];
                int bestDist = int.MaxValue;
                for (int i = 0; i < ColorPalette.Length; i++)
                {
                    RgbColorEntry e = ColorPalette[i];
                    int dr = c.R - e.R;
                    int dg = c.G - e.G;
                    int db = c.B - e.B;
                    int d2 = dr * dr + dg * dg + db * db;
                    if (d2 < bestDist)
                    {
                        bestDist = d2;
                        best = e;
                    }
                }
                info.ColorNameES = best.SpanishName;
                string cw;
                if (_colorWavs.TryGetValue(best.FileStem, out cw))
                {
                    info.ColorWavPath = cw;
                }
            }
            catch { }
            return info;
        }

        public string ResolveDirectionWav(float heading)
        {
            if (float.IsNaN(heading) || float.IsInfinity(heading))
            {
                return null;
            }
            float h = ((heading % 360f) + 360f) % 360f;
            string fname;
            if (h >= 315f || h < 45f) fname = "DIRECTION_HEADING_NORTH_01.wav";
            else if (h < 135f) fname = "DIRECTION_HEADING_WEST_01.wav";
            else if (h < 225f) fname = "DIRECTION_HEADING_SOUTH_01.wav";
            else fname = "DIRECTION_HEADING_EAST_01.wav";
            string full = Path.Combine(_scannerRoot, "DIRECTION", fname);
            return File.Exists(full) ? full : null;
        }

        /// <summary>
        /// Limpia un texto destinado a subtitulo/visualizacion: elimina caracteres de control,
        /// colapsa espacios (incluidos saltos de linea) y acota la longitud para no romper el HUD.
        /// </summary>
        private static string SanitizeDisplay(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            StringBuilder sb = new StringBuilder(text.Length);
            bool pendingSpace = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 0x20 || c == 0x7F)
                {
                    pendingSpace = sb.Length > 0;
                    continue;
                }
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = sb.Length > 0;
                    continue;
                }
                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }
                sb.Append(c);
                if (sb.Length >= 96) break;
            }
            if (sb.Length > 0 && char.IsHighSurrogate(sb[sb.Length - 1]))
            {
                sb.Length = sb.Length - 1;
            }
            return sb.ToString().Trim();
        }

        public static string FormatStreetES(string rawStreet)
        {
            if (string.IsNullOrWhiteSpace(rawStreet))
            {
                return "la vía principal";
            }
            string s = SanitizeDisplay(rawStreet);
            if (s.Length == 0)
            {
                return "la vía principal";
            }
            string lower = s.ToLowerInvariant();
            string[,] suffixes = new string[,]
            {
                { " boulevard", "Bulevar " },
                { " blvd.", "Bulevar " },
                { " blvd", "Bulevar " },
                { " avenue", "Avenida " },
                { " ave.", "Avenida " },
                { " ave", "Avenida " },
                { " street", "Calle " },
                { " st.", "Calle " },
                { " st", "Calle " },
                { " freeway", "Autopista " },
                { " fwy", "Autopista " },
                { " highway", "Carretera " },
                { " hwy", "Carretera " },
                { " route", "Ruta " },
                { " drive", "Paseo " },
                { " dr.", "Paseo " },
                { " dr", "Paseo " },
                { " parkway", "Bulevar " },
                { " pkwy", "Bulevar " },
                { " road", "Carretera " },
                { " rd.", "Carretera " },
                { " rd", "Carretera " },
                { " way", "Camino " },
                { " lane", "Carril " },
                { " place", "Plaza " },
                { " pl.", "Plaza " },
                { " court", "Pasaje " },
                { " passage", "Pasaje " },
                { " approach", "Acceso a " },
                { " access road", "Camino de acceso a " },
                { " street promenade", "Paseo marítimo " },
                { " promenade", "Paseo marítimo " },
                { " ridge", "Loma " },
                { " incline", "Cuesta " },
                { " circus", "Glorieta " },
                { " gardens", "Jardines " },
                { " estate", "Finca " },
                { " vista", "Mirador " },
                { " bridge", "Puente " },
                { " tunnel", "Túnel " }
            };
            for (int i = 0; i < suffixes.GetLength(0); i++)
            {
                string suf = suffixes[i, 0];
                if (lower.EndsWith(suf, StringComparison.Ordinal))
                {
                    string stem = s.Substring(0, s.Length - suf.Length).Trim();
                    return suffixes[i, 1] + stem;
                }
            }
            if (lower.StartsWith("boulevard ", StringComparison.Ordinal))
            {
                return "Bulevar " + s.Substring(10);
            }
            if (lower.StartsWith("route ", StringComparison.Ordinal))
            {
                return "Ruta " + s.Substring(6);
            }
            if (lower.StartsWith("runway ", StringComparison.Ordinal))
            {
                return "Pista " + s.Substring(7);
            }
            return s;
        }

        public static string TranslateZoneES(string rawZone)
        {
            if (string.IsNullOrWhiteSpace(rawZone))
            {
                return "Los Santos";
            }
            string s = SanitizeDisplay(rawZone);
            if (s.Length == 0)
            {
                return "Los Santos";
            }
            for (int i = 0; i < ZoneTranslations.GetLength(0); i++)
            {
                if (string.Equals(s, ZoneTranslations[i, 0], StringComparison.OrdinalIgnoreCase))
                {
                    return ZoneTranslations[i, 1];
                }
            }
            return s;
        }

        public static string HeadingToSpanish(float heading)
        {
            if (float.IsNaN(heading) || float.IsInfinity(heading))
            {
                return "por el sector";
            }
            float h = ((heading % 360f) + 360f) % 360f;
            if (h >= 337.5f || h < 22.5f) return "hacia el norte";
            if (h < 67.5f) return "hacia el noroeste";
            if (h < 112.5f) return "hacia el oeste";
            if (h < 157.5f) return "hacia el suroeste";
            if (h < 202.5f) return "hacia el sur";
            if (h < 247.5f) return "hacia el sureste";
            if (h < 292.5f) return "hacia el este";
            return "hacia el noreste";
        }
    }
}
