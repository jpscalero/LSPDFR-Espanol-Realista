using System;
using System.Collections.Generic;
using System.Drawing;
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
        private readonly Dictionary<string, string> _areaWavs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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
            { "San Chianski Mountain Range", "Sierra de San Chianski" },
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
            { "Humane Labs and Research", "Laboratorios Humane" }
        };

        public LocationResolver(string scannerRoot)
        {
            _scannerRoot = scannerRoot;
            IndexFolder(Path.Combine(scannerRoot, "STREETS"), "STREET_", _streetWavs);
            IndexFolder(Path.Combine(scannerRoot, "AREAS"), "AREA_", _areaWavs);
            IndexExactFolder(Path.Combine(scannerRoot, "CAR_MODEL"), _modelWavs);
            IndexExactFolder(Path.Combine(scannerRoot, "COLOUR"), _colorWavs);
            Game.LogTrivial("[ComunicacionTacticaES] Indexadas " + _streetWavs.Count + " calles, " + _areaWavs.Count + " zonas, " + _modelWavs.Count + " modelos.");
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

        private static void IndexFolder(string folder, string prefix, Dictionary<string, string> target)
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
                int uIdx = stem.LastIndexOf('_');
                if (uIdx > 2 && stem.Length - uIdx <= 3)
                {
                    string stripped = NormalizeKey(stem.Substring(0, uIdx));
                    if (!string.IsNullOrEmpty(stripped) && !target.ContainsKey(stripped))
                    {
                        target[stripped] = full;
                    }
                }
            }
        }

        private static string NormalizeKey(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string s = text.Trim().ToUpperInvariant();
            s = s.Replace("BLVD.", "BOULEVARD").Replace(" BLVD", " BOULEVARD");
            s = s.Replace("AVE.", "AVENUE").Replace(" AVE", " AVENUE");
            s = s.Replace("ST.", "STREET").Replace(" ST", " STREET");
            s = s.Replace("DR.", "DRIVE").Replace(" DR", " DRIVE");
            s = s.Replace("RD.", "ROAD").Replace(" RD", " ROAD");
            s = s.Replace("FWY", "FREEWAY").Replace("HWY", "HIGHWAY");
            s = s.Replace("PKWY", "PARKWAY").Replace("LN", "LANE");
            s = s.Replace("PL.", "PLACE");
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        public ResolvedLocation Resolve(Vector3 pos)
        {
            ResolvedLocation res = new ResolvedLocation();
            string rawStreet = string.Empty;
            try
            {
                rawStreet = World.GetStreetName(pos) ?? string.Empty;
            }
            catch
            {
                rawStreet = string.Empty;
            }

            res.StreetDisplayES = FormatStreetES(rawStreet);
            string sk = NormalizeKey(rawStreet);
            if (!string.IsNullOrEmpty(sk))
            {
                string wav;
                if (_streetWavs.TryGetValue(sk, out wav))
                {
                    res.StreetWavPath = wav;
                }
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

            res.ZoneDisplayES = TranslateZoneES(zoneName);
            string zk1 = NormalizeKey(zoneAudio);
            if (zk1.StartsWith("AREA", StringComparison.OrdinalIgnoreCase))
            {
                zk1 = zk1.Substring(4);
            }
            string zk2 = NormalizeKey(zoneName);
            string zwav;
            if (!string.IsNullOrEmpty(zk1) && _areaWavs.TryGetValue(zk1, out zwav))
            {
                res.ZoneWavPath = zwav;
            }
            else if (!string.IsNullOrEmpty(zk2) && _areaWavs.TryGetValue(zk2, out zwav))
            {
                res.ZoneWavPath = zwav;
            }

            return res;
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
            float h = ((heading % 360f) + 360f) % 360f;
            string fname;
            if (h >= 315f || h < 45f) fname = "DIRECTION_HEADING_NORTH_01.wav";
            else if (h < 135f) fname = "DIRECTION_HEADING_WEST_01.wav";
            else if (h < 225f) fname = "DIRECTION_HEADING_SOUTH_01.wav";
            else fname = "DIRECTION_HEADING_EAST_01.wav";
            string full = Path.Combine(_scannerRoot, "DIRECTION", fname);
            return File.Exists(full) ? full : null;
        }

        public static string FormatStreetES(string rawStreet)
        {
            if (string.IsNullOrWhiteSpace(rawStreet))
            {
                return "la vía principal";
            }
            string s = rawStreet.Trim();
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
                { " court", "Pasaje " },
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
            return s;
        }

        public static string TranslateZoneES(string rawZone)
        {
            if (string.IsNullOrWhiteSpace(rawZone))
            {
                return "Los Santos";
            }
            string s = rawZone.Trim();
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
