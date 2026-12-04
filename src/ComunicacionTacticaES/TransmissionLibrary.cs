using System;
using System.Collections.Generic;
using System.IO;

namespace ComunicacionTacticaES
{
    internal sealed class ClipSpec
    {
        public string FileName;
        public string Subtitle;

        public ClipSpec(string fileName, string subtitle)
        {
            FileName = fileName;
            Subtitle = subtitle;
        }
    }

    /// <summary>
    /// Estado real del mundo que decide que conversaciones ambientales pueden sonar.
    /// </summary>
    internal sealed class AmbientChatterContext
    {
        public bool IsRaining;
        public string ZoneKey = string.Empty;
        public bool PoliceDogNearby;
        public bool SwatNearby;
        public bool TowTruckNearby;
        public bool EmsRecentlyActive;
        public bool HeavyTraffic;
        public bool IsNight;
        public bool PatrolNearby;

        /// <summary>Solo para pruebas de audio: permite todas las lineas.</summary>
        public static AmbientChatterContext Permissive()
        {
            AmbientChatterContext ctx = new AmbientChatterContext();
            ctx.ZoneKey = "*";
            ctx.PoliceDogNearby = true;
            ctx.SwatNearby = true;
            ctx.TowTruckNearby = true;
            ctx.EmsRecentlyActive = true;
            ctx.HeavyTraffic = true;
            ctx.IsNight = true;
            ctx.PatrolNearby = true;
            return ctx;
        }
    }

    internal sealed class TransmissionLibrary
    {
        private readonly string _audioDir;
        private readonly object _pickLock = new object();
        private readonly Random _rng = new Random();
        private readonly Dictionary<string, int> _lastPick = new Dictionary<string, int>(StringComparer.Ordinal);

        public TransmissionLibrary(string audioDir)
        {
            _audioDir = audioDir;
        }

        public string ClipPath(string fileName)
        {
            return Path.Combine(_audioDir, fileName);
        }

        private int NextPercent()
        {
            lock (_pickLock)
            {
                return _rng.Next(100);
            }
        }

        private ClipSpec PickNonRepeating(string bucket, ClipSpec[] options)
        {
            if (options == null || options.Length == 0) return null;

            // Solo rotar entre variantes que existan de verdad: si falta un WAV no se
            // debe perder la linea esencial de la unidad (p. ej. el 10-33 propio).
            List<ClipSpec> existing = new List<ClipSpec>();
            List<int> originalIndexes = new List<int>();
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i] != null && !string.IsNullOrEmpty(options[i].FileName) && File.Exists(ClipPath(options[i].FileName)))
                {
                    existing.Add(options[i]);
                    originalIndexes.Add(i);
                }
            }
            if (existing.Count == 0) return options[0];
            if (existing.Count == 1) return existing[0];

            lock (_pickLock)
            {
                int prev = -1;
                _lastPick.TryGetValue(bucket, out prev);
                int idx = _rng.Next(existing.Count);
                if (originalIndexes[idx] == prev)
                {
                    idx = (idx + 1) % existing.Count;
                }
                _lastPick[bucket] = originalIndexes[idx];
                return existing[idx];
            }
        }

        private static string FormatCallsign(string raw, TacticalConfig cfg)
        {
            return raw.Replace("{CALLSIGN}", cfg.PlayerCallsign);
        }

        private static void AppendStitchedLocation(
            RadioTransmission tx,
            string openWav,
            string closerWav,
            string directionWav,
            ResolvedLocation loc,
            string subtitle,
            int afterGapMs,
            float volume)
        {
            tx.Add(openWav, subtitle, 8, volume);
            if (!string.IsNullOrEmpty(directionWav) && File.Exists(directionWav))
            {
                tx.Add(directionWav, string.Empty, 8, volume);
            }
            if (loc != null && !string.IsNullOrEmpty(loc.StreetWavPath) && File.Exists(loc.StreetWavPath))
            {
                tx.Add(loc.StreetWavPath, string.Empty, 8, volume);
            }
            if (loc != null && !string.IsNullOrEmpty(loc.ZoneWavPath) && File.Exists(loc.ZoneWavPath))
            {
                tx.Add(loc.ZoneWavPath, string.Empty, 8, volume);
            }
            tx.Add(closerWav, string.Empty, afterGapMs, volume);
        }

        public RadioTransmission BuildShiftGreeting(TacticalConfig cfg, bool isNight, bool isRaining)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 25);
            ClipSpec unit = PickNonRepeating("shift_u", new ClipSpec[]
            {
                new ClipSpec("SHIFT_OPEN_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ Unidad {CALLSIGN} a Central, iniciando patrullaje en el sector, diez-ocho."),
                new ClipSpec("SHIFT_OPEN_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Aquí {CALLSIGN}, salimos en servicio diez-ocho y cubriendo el cuadrante.")
            });
            tx.Add(ClipPath(unit.FileName), FormatCallsign(unit.Subtitle, cfg), 650, 0.95f);

            if (isRaining)
            {
                tx.Add(ClipPath("WEATHER_RAIN_01.wav"), "~y~[Central]~s~ Recibido " + cfg.PlayerCallsign + ", diez-ocho. Precaución por lluvia y pavimento húmedo en autopistas.", 0, 1.0f);
            }
            else if (isNight)
            {
                tx.Add(ClipPath("SHIFT_NIGHT_DISP_01.wav"), "~y~[Central]~s~ Recibido " + cfg.PlayerCallsign + ", bienvenido al turno nocturno, diez-cuatro y buena guardia.", 0, 1.0f);
            }
            else
            {
                ClipSpec disp = PickNonRepeating("shift_d", new ClipSpec[]
                {
                    new ClipSpec("SHIFT_OPEN_DISP_01.wav", "~y~[Central]~s~ Recibido {CALLSIGN}, diez-cuatro, registrado en servicio, buena guardia."),
                    new ClipSpec("SHIFT_OPEN_DISP_02.wav", "~y~[Central]~s~ Central recibido {CALLSIGN}, quedan en línea como unidad disponible.")
                });
                tx.Add(ClipPath(disp.FileName), FormatCallsign(disp.Subtitle, cfg), 0, 1.0f);
            }
            return tx;
        }

        public RadioTransmission BuildCalloutAck(TacticalConfig cfg, bool includePartner)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 18);
            ClipSpec unit = PickNonRepeating("co_u", new ClipSpec[]
            {
                new ClipSpec("CALLOUT_ACK_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} recibido, respondemos Código tres al incidente."),
                new ClipSpec("CALLOUT_ACK_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Recibido Central, {CALLSIGN} en camino con prioridad."),
                new ClipSpec("CALLOUT_ACK_UNIT_03.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} enterado, procedemos diez-noventa y siete al reporte."),
                new ClipSpec("CALLOUT_ACK_UNIT_04.wav", "~b~[{CALLSIGN}]~s~ Central recibido, nos dirigimos al sector.")
            });
            tx.Add(ClipPath(unit.FileName), FormatCallsign(unit.Subtitle, cfg), 750, 0.95f);

            if (includePartner)
            {
                ClipSpec partner = PickNonRepeating("co_p", new ClipSpec[]
                {
                    new ClipSpec("CALLOUT_PARTNER_JOIN_01.wav", "~b~[2-Adam-12]~s~ 2-Adam-12 también en ruta, vamos en apoyo de {CALLSIGN}."),
                    new ClipSpec("CALLOUT_PARTNER_JOIN_02.wav", "~b~[3-Lincoln-14]~s~ Aquí 3-Lincoln-14, estamos cerca del sector, nos desplazamos en apoyo."),
                    new ClipSpec("CALLOUT_PARTNER_JOIN_03.wav", "~b~[2-Adam-21]~s~ 2-Adam-21 disponible y en camino para cubrir el perímetro.")
                });
                tx.Add(ClipPath(partner.FileName), FormatCallsign(partner.Subtitle, cfg), 0, 0.92f);
            }
            return tx;
        }

        public RadioTransmission BuildCalloutFinished(TacticalConfig cfg)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 20);
            ClipSpec unit = PickNonRepeating("cof_u", new ClipSpec[]
            {
                new ClipSpec("CALLOUT_CODE4_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, escena controlada, Código cuatro, volvemos a patrullaje."),
                new ClipSpec("CALLOUT_CODE4_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Central aquí {CALLSIGN}, todo bajo control, Código cuatro y diez-ocho."),
                new ClipSpec("CALLOUT_CODE4_UNIT_03.wav", "~b~[{CALLSIGN}]~s~ Escena despejada, Código cuatro, no se requieren más unidades.")
            });
            ClipSpec disp = PickNonRepeating("cof_d", new ClipSpec[]
            {
                new ClipSpec("CALLOUT_CODE4_DISP_01.wav", "~y~[Central]~s~ Recibido {CALLSIGN}, Código cuatro registrado, unidades anulen respuesta."),
                new ClipSpec("CALLOUT_CODE4_DISP_02.wav", "~y~[Central]~s~ Diez-cuatro, incidente cerrado, queden diez-ocho disponibles.")
            });
            tx.Add(ClipPath(unit.FileName), FormatCallsign(unit.Subtitle, cfg), 650, 0.95f);
            tx.Add(ClipPath(disp.FileName), FormatCallsign(disp.Subtitle, cfg), 0, 1.0f);
            return tx;
        }

        public RadioTransmission BuildTrafficStopStart(TacticalConfig cfg, ResolvedLocation loc)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 15);
            ClipSpec unit = PickNonRepeating("ts_u", new ClipSpec[]
            {
                new ClipSpec("TS_UNIT_INIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, iniciando control vehicular."),
                new ClipSpec("TS_UNIT_INIT_02.wav", "~b~[{CALLSIGN}]~s~ Central aquí {CALLSIGN}, realizando parada de tráfico, mantenga canal atento."),
                new ClipSpec("TS_UNIT_INIT_03.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} en control vehicular, vehículo detenido por el margen derecho.")
            });
            tx.Add(ClipPath(unit.FileName), FormatCallsign(unit.Subtitle, cfg), 650, 0.95f);

            string streetEs = (loc != null && !string.IsNullOrEmpty(loc.StreetDisplayES)) ? loc.StreetDisplayES : "el sector";
            string zoneEs = (loc != null && !string.IsNullOrEmpty(loc.ZoneDisplayES)) ? loc.ZoneDisplayES : "Los Santos";
            string locSub = "~y~[Central]~s~ Recibido " + cfg.PlayerCallsign + ", registrado control de tráfico en " + streetEs + ", " + zoneEs + ".";
            if (loc != null && !string.IsNullOrEmpty(loc.StreetWavPath) && File.Exists(loc.StreetWavPath))
            {
                AppendStitchedLocation(tx, ClipPath("TS_DISP_OPEN_LOC.wav"), ClipPath("TS_DISP_CLOSER.wav"), null, loc, locSub, 0, 1.0f);
            }
            else
            {
                ClipSpec disp = PickNonRepeating("ts_d", new ClipSpec[]
                {
                    new ClipSpec("TS_DISP_ACK_01.wav", locSub),
                    new ClipSpec("TS_DISP_ACK_02.wav", locSub)
                });
                tx.Add(ClipPath(disp.FileName), disp.Subtitle, 0, 1.0f);
            }
            return tx;
        }

        public RadioTransmission BuildTrafficStopApproach(TacticalConfig cfg, bool partnerNearby)
        {
            if (!partnerNearby) return null;
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 14);
            ClipSpec p = PickNonRepeating("ts_p", new ClipSpec[]
            {
                new ClipSpec("TS_APPROACH_PARTNER_01.wav", "~b~[2-Adam-12]~s~ 2-Adam-12 estoy a dos cuadras por si necesitas cobertura visual en la parada."),
                new ClipSpec("TS_APPROACH_PARTNER_02.wav", "~b~[4-Adam-10]~s~ 4-Adam-10 disponible en la zona por si se complica el control.")
            });
            tx.Add(ClipPath(p.FileName), p.Subtitle, 0, 0.92f);
            return tx;
        }

        public RadioTransmission BuildTrafficStopEnd(TacticalConfig cfg)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 15);
            ClipSpec unit = PickNonRepeating("ts_end", new ClipSpec[]
            {
                new ClipSpec("TS_CLEAR_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, control vehicular finalizado, Código cuatro."),
                new ClipSpec("TS_CLEAR_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Vehículo liberado sin novedad, {CALLSIGN} diez-ocho.")
            });
            tx.Add(ClipPath(unit.FileName), FormatCallsign(unit.Subtitle, cfg), 0, 0.95f);
            return tx;
        }

        public RadioTransmission BuildVehicleLookupResult(TacticalConfig cfg, ResolvedVehicleAudio vehAudio, bool isStolen)
        {
            RadioTransmission tx = new RadioTransmission(isStolen ? RadioPriority.High : RadioPriority.Normal, 16);
            ClipSpec q = PickNonRepeating("pl_q", new ClipSpec[]
            {
                new ClipSpec("TS_PLATE_QUERY_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, verifique antecedentes y vigencia de esta matrícula."),
                new ClipSpec("TS_PLATE_QUERY_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Central, solicito verificación de placa y registro vehicular.")
            });
            tx.Add(ClipPath(q.FileName), FormatCallsign(q.Subtitle, cfg), 700, 0.95f);

            bool hasVehWav = (vehAudio != null && (!string.IsNullOrEmpty(vehAudio.ModelWavPath) || !string.IsNullOrEmpty(vehAudio.ColorWavPath)));
            string colorDesc = (vehAudio != null && !string.IsNullOrEmpty(vehAudio.ColorNameES)) ? (" " + vehAudio.ColorNameES) : string.Empty;
            if (isStolen)
            {
                string sub = "~r~[Central - ALERTA]~s~ ¡Vehículo" + colorDesc + " con REPORTE DE ROBO ACTIVO! Trate al conductor como alto riesgo.";
                if (hasVehWav && File.Exists(ClipPath("TS_PLATE_STOLEN_OPEN.wav")) && File.Exists(ClipPath("TS_PLATE_STOLEN_CLOSER.wav")))
                {
                    tx.Add(ClipPath("TS_PLATE_STOLEN_OPEN.wav"), sub, 8, 1.0f);
                    if (!string.IsNullOrEmpty(vehAudio.ColorWavPath)) tx.Add(vehAudio.ColorWavPath, string.Empty, 8, 1.0f);
                    if (!string.IsNullOrEmpty(vehAudio.ModelWavPath)) tx.Add(vehAudio.ModelWavPath, string.Empty, 8, 1.0f);
                    tx.Add(ClipPath("TS_PLATE_STOLEN_CLOSER.wav"), string.Empty, 0, 1.0f);
                }
                else
                {
                    tx.Add(ClipPath("TS_PLATE_STOLEN_FULL.wav"), sub, 0, 1.0f);
                }
            }
            else if (hasVehWav && NextPercent() < 70 && File.Exists(ClipPath("TS_PLATE_CLEAN_OPEN.wav")) && File.Exists(ClipPath("TS_PLATE_CLEAN_CLOSER.wav")))
            {
                string sub = "~y~[Central]~s~ Verificación limpia para unidad vehicular" + colorDesc + ", sin reporte de robo, matrícula vigente.";
                tx.Add(ClipPath("TS_PLATE_CLEAN_OPEN.wav"), sub, 8, 1.0f);
                if (!string.IsNullOrEmpty(vehAudio.ColorWavPath)) tx.Add(vehAudio.ColorWavPath, string.Empty, 8, 1.0f);
                if (!string.IsNullOrEmpty(vehAudio.ModelWavPath)) tx.Add(vehAudio.ModelWavPath, string.Empty, 8, 1.0f);
                tx.Add(ClipPath("TS_PLATE_CLEAN_CLOSER.wav"), string.Empty, 0, 1.0f);
            }
            else
            {
                ClipSpec r = PickNonRepeating("pl_r", new ClipSpec[]
                {
                    new ClipSpec("TS_PLATE_RESP_DISP_01.wav", "~y~[Central]~s~ Placa sin reporte de robo, registro vigente, proceda con precaución."),
                    new ClipSpec("TS_PLATE_RESP_DISP_02.wav", "~y~[Central]~s~ Verificación lista, vehículo limpio en sistema nacional, sin órdenes activas."),
                    new ClipSpec("TS_PLATE_RESP_DISP_03.wav", "~y~[Central]~s~ Atención unidad, el registro presenta irregularidades administrativas, mantenga precaución.")
                });
                tx.Add(ClipPath(r.FileName), r.Subtitle, 0, 1.0f);
            }
            return tx;
        }

        public RadioTransmission BuildPedLookupAlert(TacticalConfig cfg, bool wanted, bool badLicense)
        {
            if (wanted)
            {
                RadioTransmission tx = new RadioTransmission(RadioPriority.High, 16);
                tx.Add(ClipPath("PED_WANTED_ALERT_01.wav"), "~r~[Central - ORDEN ACTIVA]~s~ ¡Atención " + cfg.PlayerCallsign + "! El individuo cuenta con orden de captura vigente en sistema nacional.", 650, 1.0f);
                tx.Add(ClipPath("PED_WANTED_UNIT_ACK_01.wav"), FormatCallsign("~b~[{CALLSIGN}]~s~ Recibido Central, positivo en orden de arresto, aseguramos al sujeto.", cfg), 0, 0.96f);
                return tx;
            }
            if (badLicense)
            {
                RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 14);
                tx.Add(ClipPath("PED_LIC_WARN_01.wav"), "~y~[Central]~s~ Sistema registra licencia de conducir suspendida o vencida para el individuo.", 0, 1.0f);
                return tx;
            }
            return null;
        }

        public RadioTransmission BuildPursuitStart(TacticalConfig cfg, ResolvedLocation loc, bool includeBackup)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Critical, 18);
            ClipSpec u = PickNonRepeating("pur_u", new ClipSpec[]
            {
                new ClipSpec("PUR_START_UNIT_01.wav", "~r~[{CALLSIGN}]~s~ ¡Central, {CALLSIGN} en persecución activa! Vehículo en fuga, solicito apoyo Código tres."),
                new ClipSpec("PUR_START_UNIT_02.wav", "~r~[{CALLSIGN}]~s~ ¡Todas las unidades, persecución en curso! Sospechoso evadiendo alto policial.")
            });
            tx.Add(ClipPath(u.FileName), FormatCallsign(u.Subtitle, cfg), 550, 1.0f);

            string dStreet = (loc != null && !string.IsNullOrEmpty(loc.StreetDisplayES)) ? loc.StreetDisplayES : "el sector";
            string dZone = (loc != null && !string.IsNullOrEmpty(loc.ZoneDisplayES)) ? loc.ZoneDisplayES : "Los Santos";
            string dSub = "~r~[Central - Señal 100]~s~ ¡Atención todas las unidades! Persecución activa en " + dStreet + ", " + dZone + ", Código tres.";
            if (loc != null && !string.IsNullOrEmpty(loc.StreetWavPath) && File.Exists(loc.StreetWavPath))
            {
                AppendStitchedLocation(tx, ClipPath("PUR_START_DISP_OPEN.wav"), ClipPath("PUR_START_DISP_CLOSER.wav"), null, loc, dSub, 600, 1.0f);
            }
            else
            {
                tx.Add(ClipPath("PUR_START_DISP_01.wav"), dSub, 600, 1.0f);
            }

            if (includeBackup)
            {
                ClipSpec b = PickNonRepeating("pur_b", new ClipSpec[]
                {
                    new ClipSpec("PUR_BACKUP_JOIN_01.wav", "~b~[2-Adam-12]~s~ 2-Adam-12 entrando como unidad secundaria detrás de {CALLSIGN}."),
                    new ClipSpec("PUR_BACKUP_JOIN_02.wav", "~b~[Sargento 14]~s~ Sargento 14 al habla, me integro para coordinar la persecución, reporten rumbo."),
                    new ClipSpec("PUR_BACKUP_JOIN_03.wav", "~b~[4-Adam-10]~s~ 4-Adam-10 cerrando intersecciones por delante de la ruta de fuga.")
                });
                tx.Add(ClipPath(b.FileName), FormatCallsign(b.Subtitle, cfg), 0, 0.96f);
            }
            return tx;
        }

        public RadioTransmission BuildPursuitBailout(TacticalConfig cfg, ResolvedLocation loc, bool includeBackup)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Critical, 15);
            tx.Add(ClipPath("PUR_BAILOUT_UNIT_01.wav"), FormatCallsign("~r~[{CALLSIGN}]~s~ ¡Central, sospechoso saltó del vehículo, iniciamos persecución a pie!", cfg), 500, 1.0f);
            string bStreet = (loc != null && !string.IsNullOrEmpty(loc.StreetDisplayES)) ? loc.StreetDisplayES : "el sector";
            string bZone = (loc != null && !string.IsNullOrEmpty(loc.ZoneDisplayES)) ? loc.ZoneDisplayES : "Los Santos";
            string sub = "~y~[Central]~s~ Persecución a pie activa en " + bStreet + ", " + bZone + ", unidades cierren perímetro.";
            if (File.Exists(ClipPath("PUR_BAILOUT_DISP_OPEN.wav")) && File.Exists(ClipPath("PUR_BAILOUT_DISP_CLOSER.wav")))
            {
                AppendStitchedLocation(tx, ClipPath("PUR_BAILOUT_DISP_OPEN.wav"), ClipPath("PUR_BAILOUT_DISP_CLOSER.wav"), null, loc, sub, 500, 1.0f);
            }
            if (includeBackup)
            {
                tx.Add(ClipPath("PUR_BAILOUT_BACKUP_01.wav"), "~b~[2-Adam-12]~s~ 2-Adam-12 en el punto, bajamos a pie por el flanco.", 0, 0.96f);
            }
            return tx;
        }

        public RadioTransmission BuildPursuitVisualLost(TacticalConfig cfg, ResolvedLocation loc, string headingWav, string headingEs)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 15);
            tx.Add(ClipPath("PUR_VISLOST_UNIT_01.wav"), FormatCallsign("~y~[{CALLSIGN}]~s~ Central aquí {CALLSIGN}, perdimos visual momentánea del sospechoso.", cfg), 550, 0.96f);
            string vStreet = (loc != null && !string.IsNullOrEmpty(loc.StreetDisplayES)) ? loc.StreetDisplayES : "el sector";
            string vZone = (loc != null && !string.IsNullOrEmpty(loc.ZoneDisplayES)) ? loc.ZoneDisplayES : "Los Santos";
            string sub = "~y~[Central]~s~ Atención unidades, último avistamiento " + headingEs + " por " + vStreet + ", " + vZone + ".";
            if ((loc != null && !string.IsNullOrEmpty(loc.StreetWavPath)) || !string.IsNullOrEmpty(headingWav))
            {
                AppendStitchedLocation(tx, ClipPath("PUR_VISLOST_DISP_OPEN.wav"), ClipPath("PUR_VISLOST_DISP_CLOSER.wav"), headingWav, loc, sub, 0, 1.0f);
            }
            return tx;
        }

        public RadioTransmission BuildPursuitTelemetry(TacticalConfig cfg, float speedKmh, ResolvedLocation loc, string headingWav, string headingEs, bool hasAirUnit)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 14);
            if (hasAirUnit)
            {
                ClipSpec air = PickNonRepeating("pur_air_v", new ClipSpec[]
                {
                    new ClipSpec("PUR_AIR_VEC_01.wav", "~b~[Ángel 1]~s~ Ángel 1 con reflector fijo sobre el objetivo, intersecciones adelante congestionadas."),
                    new ClipSpec("PUR_AIR_VEC_02.wav", "~b~[Ángel 1]~s~ Aquí Ángel 1, cobertura térmica completa, el sujeto intenta cambiar de ruta."),
                    new ClipSpec("PUR_VISUAL_AIR_01.wav", "~b~[Ángel 1]~s~ Ángel 1 en el área, contacto visual constante desde el aire.")
                });
                tx.Add(ClipPath(air.FileName), air.Subtitle, 500, 0.96f);
            }
            else
            {
                ClipSpec spd;
                string spdLabel;
                if (speedKmh >= 155f)
                {
                    spd = new ClipSpec("PUR_SPD_EXTREME_UNIT_01.wav", "~r~[{CALLSIGN}]~s~ ¡Velocidad extrema (+160 km/h), sentido contrario, solicito autorización de tácticas!");
                    spdLabel = "velocidad extrema";
                }
                else if (speedKmh >= 110f)
                {
                    spd = new ClipSpec("PUR_SPD_HIGH_UNIT_01.wav", "~r~[{CALLSIGN}]~s~ Velocidad elevada (+115 km/h), conducción temeraria, precaución en cruces.");
                    spdLabel = "alta velocidad";
                }
                else
                {
                    spd = new ClipSpec("PUR_SPD_MOD_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} actualizando, tráfico moderado, mantenemos seguimiento estable.");
                    spdLabel = "tránsito moderado";
                }
                tx.Add(ClipPath(spd.FileName), FormatCallsign(spd.Subtitle, cfg), 500, 0.96f);
                bool hasLocWav = !string.IsNullOrEmpty(headingWav)
                    || (loc != null && (!string.IsNullOrEmpty(loc.StreetWavPath) || !string.IsNullOrEmpty(loc.ZoneWavPath)));
                if (hasLocWav)
                {
                    string tStreet = (loc != null && !string.IsNullOrEmpty(loc.StreetDisplayES)) ? loc.StreetDisplayES : "el sector";
                    string tZone = (loc != null && !string.IsNullOrEmpty(loc.ZoneDisplayES)) ? loc.ZoneDisplayES : "Los Santos";
                    string dSub = "~y~[Central]~s~ Persecución (" + spdLabel + ") " + headingEs + " por " + tStreet + ", " + tZone + ".";
                    AppendStitchedLocation(tx, ClipPath("PUR_TELEM_DISP_OPEN.wav"), ClipPath("PUR_TELEM_DISP_CLOSER.wav"), headingWav, loc, dSub, 0, 1.0f);
                }
            }
            return tx;
        }

        public RadioTransmission BuildPursuitAirVisual()
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 15);
            ClipSpec a = PickNonRepeating("pur_air", new ClipSpec[]
            {
                new ClipSpec("PUR_VISUAL_AIR_01.wav", "~b~[Ángel 1]~s~ Ángel 1 en el área, tenemos contacto visual constante desde el aire."),
                new ClipSpec("PUR_VISUAL_AIR_02.wav", "~b~[Ángel 1]~s~ Aquí Ángel 1, foco encendido sobre el objetivo, unidades en tierra abran distancia."),
                new ClipSpec("PUR_VISUAL_AIR_03.wav", "~b~[Ángel 1]~s~ Ángel 1 reportando, el sospechoso acelera hacia el corredor principal, camino libre al frente.")
            });
            tx.Add(ClipPath(a.FileName), a.Subtitle, 0, 0.95f);
            return tx;
        }

        public RadioTransmission BuildPursuitEnd(TacticalConfig cfg, bool suspectInCustody)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 20);
            // "Diez-quince" solo si el sospechoso esta realmente bajo custodia.
            if (suspectInCustody)
            {
                ClipSpec u = PickNonRepeating("pur_eu", new ClipSpec[]
                {
                    new ClipSpec("PUR_END_ARREST_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, persecución terminada, sospechoso diez-quince, cancelar Señal cien."),
                    new ClipSpec("PUR_END_ARREST_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Vehículo inmovilizado, sujeto asegurado diez-quince, Código cuatro en el punto.")
                });
                tx.Add(ClipPath(u.FileName), FormatCallsign(u.Subtitle, cfg), 650, 0.96f);
            }
            tx.Add(ClipPath("PUR_END_DISP_01.wav"), "~y~[Central]~s~ Central recibido, Señal cien cancelada, Código cuatro confirmado, buen trabajo unidades.", 0, 1.0f);
            return tx;
        }

        public RadioTransmission BuildGunfire1033Alert(TacticalConfig cfg, ResolvedLocation loc, bool includeBackup, bool emsRequested)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Critical, 18);
            ClipSpec u = PickNonRepeating("gun_u", new ClipSpec[]
            {
                new ClipSpec("GUN_1033_UNIT_01.wav", "~r~[{CALLSIGN} - 10-33]~s~ ¡Central, diez-treinta y tres, disparos activos en nuestra posición, refuerzos Código tres!"),
                new ClipSpec("GUN_1033_UNIT_02.wav", "~r~[{CALLSIGN} - SEÑAL 100]~s~ ¡Señal cien, intercambio de disparos en curso, prioridad máxima!")
            });
            tx.Add(ClipPath(u.FileName), FormatCallsign(u.Subtitle, cfg), 500, 1.0f);

            string gStreet = (loc != null && !string.IsNullOrEmpty(loc.StreetDisplayES)) ? loc.StreetDisplayES : "el sector";
            string gZone = (loc != null && !string.IsNullOrEmpty(loc.ZoneDisplayES)) ? loc.ZoneDisplayES : "Los Santos";
            string dSub = "~r~[Central - 10-33]~s~ ¡Disparos activos en " + gStreet + ", " + gZone + "! Unidades Código tres, Médico 12 en alerta perimetral.";
            // El despacho anuncia a Medico 12: solo suena si la ambulancia se pidio de verdad.
            if (emsRequested && File.Exists(ClipPath("GUN_1033_DISP_OPEN.wav")) && File.Exists(ClipPath("GUN_1033_DISP_CLOSER.wav")))
            {
                AppendStitchedLocation(tx, ClipPath("GUN_1033_DISP_OPEN.wav"), ClipPath("GUN_1033_DISP_CLOSER.wav"), null, loc, dSub, 550, 1.0f);
            }
            if (includeBackup)
            {
                tx.Add(ClipPath("GUN_1033_BACKUP_01.wav"), "~b~[2-Adam-12 / Sgt. 14]~s~ 2-Adam-12 y Sargento 14 convergiendo Código tres a toda velocidad.", 0, 0.98f);
            }
            return tx;
        }

        public RadioTransmission BuildArrest(TacticalConfig cfg)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 16);
            ClipSpec u = PickNonRepeating("arr_u", new ClipSpec[]
            {
                new ClipSpec("ARR_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, sospechoso asegurado, diez-quince bajo custodia."),
                new ClipSpec("ARR_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Central aquí {CALLSIGN}, detención efectuada sin bajas, lectura de derechos en curso.")
            });
            ClipSpec d = PickNonRepeating("arr_d", new ClipSpec[]
            {
                new ClipSpec("ARR_DISP_01.wav", "~y~[Central]~s~ Recibido {CALLSIGN}, diez-quince registrado, solicite transporte si lo requiere."),
                new ClipSpec("ARR_DISP_02.wav", "~y~[Central]~s~ Diez-cuatro unidad, custodia anotada en sistema.")
            });
            tx.Add(ClipPath(u.FileName), FormatCallsign(u.Subtitle, cfg), 650, 0.95f);
            tx.Add(ClipPath(d.FileName), FormatCallsign(d.Subtitle, cfg), 0, 1.0f);
            return tx;
        }

        public RadioTransmission BuildEmsDispatched(ResolvedLocation loc)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 18);
            ClipSpec d = PickNonRepeating("ems_d", new ClipSpec[]
            {
                new ClipSpec("EMS_DISP_01.wav", "~g~[Central EMS]~s~ Central de emergencias a Médico 12, acuda Código tres a " + (loc != null ? loc.StreetDisplayES : "escena policial") + "."),
                new ClipSpec("EMS_DISP_02.wav", "~g~[Central EMS]~s~ Despacho EMS a Médico 8, unidad requerida en " + (loc != null ? loc.StreetDisplayES : "escena asegurada") + ".")
            });
            tx.Add(ClipPath(d.FileName), d.Subtitle, 350, 1.0f);
            if (loc != null && !string.IsNullOrEmpty(loc.StreetWavPath))
            {
                AppendStitchedLocation(tx, ClipPath("CAD_LOC_OPEN.wav"), ClipPath("CAD_LOC_CLOSER.wav"), null, loc, string.Empty, 600, 1.0f);
            }
            ClipSpec m = PickNonRepeating("ems_r", new ClipSpec[]
            {
                new ClipSpec("EMS_ENROUTE_01.wav", "~g~[Médico 12]~s~ Médico 12 recibido, salimos Código tres rumbo al lugar."),
                new ClipSpec("EMS_ENROUTE_02.wav", "~g~[Médico 8]~s~ Aquí Médico 8, diez-cuatro, en camino con sirena.")
            });
            tx.Add(ClipPath(m.FileName), m.Subtitle, 0, 0.96f);
            return tx;
        }

        public RadioTransmission BuildEmsOnScene(TacticalConfig cfg)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 20);
            ClipSpec m = PickNonRepeating("ems_on", new ClipSpec[]
            {
                new ClipSpec("EMS_ONSCENE_01.wav", "~g~[Médico 12]~s~ Médico 12 diez-noventa y siete en el lugar, nos acercamos al paciente."),
                new ClipSpec("EMS_ONSCENE_02.wav", "~g~[Médico 8]~s~ Médico 8 en escena, policías, ¿el área ya está segura para atención médica?")
            });
            tx.Add(ClipPath(m.FileName), m.Subtitle, 600, 0.96f);
            tx.Add(ClipPath("EMS_COORD_COP_01.wav"), FormatCallsign("~b~[{CALLSIGN}]~s~ {CALLSIGN} a Médico, perímetro asegurado, pueden trabajar con tranquilidad.", cfg), 0, 0.95f);
            return tx;
        }

        public RadioTransmission BuildEmsPatientUpdate(bool isDeceased)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 20);
            if (isDeceased)
            {
                tx.Add(ClipPath("EMS_DOA_01.wav"), "~g~[Médico 12]~s~ Médico 12 en escena, paciente sin signos vitales; declaramos deceso y solicitamos Medicina Forense.", 650, 0.96f);
                tx.Add(ClipPath("EMS_DOA_DISP_01.wav"), "~y~[Central]~s~ Recibido Médico 12, despachamos Forense al punto, LSPD resguarde la escena.", 0, 1.0f);
                return tx;
            }
            ClipSpec m = PickNonRepeating("ems_up", new ClipSpec[]
            {
                new ClipSpec("EMS_COORD_MEDIC_01.wav", "~g~[Médico 12]~s~ Oficial, signos vitales estabilizados, preparamos traslado al hospital más cercano."),
                new ClipSpec("EMS_COORD_MEDIC_02.wav", "~g~[Médico 8]~s~ Compañeros de LSPD, paciente asegurado en camilla, quedamos disponibles tras urgencias.")
            });
            tx.Add(ClipPath(m.FileName), m.Subtitle, 0, 0.96f);
            return tx;
        }

        public RadioTransmission BuildFireProactiveRequest(TacticalConfig cfg, ResolvedLocation loc)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 18);
            tx.Add(ClipPath("FIRE_PROACTIVE_01.wav"), FormatCallsign("~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, foco de incendio activo en " + (loc != null ? loc.StreetDisplayES : "el punto") + ", despache Bomberos Código tres.", cfg), 600, 0.96f);
            tx.Add(ClipPath("FIRE_DISP_01.wav"), "~o~[Central Bomberos]~s~ Central de Bomberos a Máquina 7, alarma activa, acuda Código tres.", 300, 1.0f);
            if (loc != null && !string.IsNullOrEmpty(loc.StreetWavPath))
            {
                AppendStitchedLocation(tx, ClipPath("CAD_LOC_OPEN.wav"), ClipPath("CAD_LOC_CLOSER.wav"), null, loc, string.Empty, 0, 1.0f);
            }
            return tx;
        }

        public RadioTransmission BuildFireDispatched(bool requestedByPolice, TacticalConfig cfg, ResolvedLocation loc)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Critical, 20);
            if (requestedByPolice)
            {
                ClipSpec req = PickNonRepeating("fire_req", new ClipSpec[]
                {
                    new ClipSpec("FIRE_REQ_UNIT_01.wav", "~b~[{CALLSIGN}]~s~ {CALLSIGN} a Central, solicitamos Bomberos en el punto, riesgo de incendio activo."),
                    new ClipSpec("FIRE_REQ_UNIT_02.wav", "~b~[{CALLSIGN}]~s~ Central, necesitamos máquina de Bomberos Código tres para aseguramiento y rescate.")
                });
                tx.Add(ClipPath(req.FileName), FormatCallsign(req.Subtitle, cfg), 550, 0.96f);
            }
            ClipSpec d = PickNonRepeating("fire_d", new ClipSpec[]
            {
                new ClipSpec("FIRE_DISP_01.wav", "~o~[Central Bomberos]~s~ Central de Bomberos a Máquina 7, alarma activa en " + (loc != null ? loc.StreetDisplayES : "escena") + ", acuda Código tres."),
                new ClipSpec("FIRE_DISP_02.wav", "~o~[Central Bomberos]~s~ Despacho Bomberos a Camión 3, respuesta de emergencia para control y rescate.")
            });
            tx.Add(ClipPath(d.FileName), d.Subtitle, 350, 1.0f);
            if (loc != null && !string.IsNullOrEmpty(loc.StreetWavPath))
            {
                AppendStitchedLocation(tx, ClipPath("CAD_LOC_OPEN.wav"), ClipPath("CAD_LOC_CLOSER.wav"), null, loc, string.Empty, 550, 1.0f);
            }
            ClipSpec f = PickNonRepeating("fire_r", new ClipSpec[]
            {
                new ClipSpec("FIRE_ENROUTE_01.wav", "~o~[Máquina 7]~s~ Máquina 7 enterada, salimos de estación Código tres hacia el incidente."),
                new ClipSpec("FIRE_ENROUTE_02.wav", "~o~[Camión 3]~s~ Camión 3 en camino con línea de ataque preparada, tiempo estimado dos minutos.")
            });
            tx.Add(ClipPath(f.FileName), f.Subtitle, 0, 0.96f);
            return tx;
        }

        public RadioTransmission BuildFireOnScene(TacticalConfig cfg)
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.High, 20);
            ClipSpec f = PickNonRepeating("fire_on", new ClipSpec[]
            {
                new ClipSpec("FIRE_ONSCENE_01.wav", "~o~[Máquina 7]~s~ Máquina 7 diez-noventa y siete en el lugar, policía, mantengan el tráfico bloqueado."),
                new ClipSpec("FIRE_ONSCENE_02.wav", "~o~[Camión 3]~s~ Camión 3 en escena, verificando materiales inflamables y estabilizando el vehículo.")
            });
            tx.Add(ClipPath(f.FileName), f.Subtitle, 650, 0.96f);
            tx.Add(ClipPath("FIRE_COORD_COP_01.wav"), FormatCallsign("~b~[{CALLSIGN}]~s~ {CALLSIGN} recibido Bomberos, mantenemos perímetro cerrado mientras trabajan.", cfg), 0, 0.95f);
            return tx;
        }

        public RadioTransmission BuildFireCleared()
        {
            RadioTransmission tx = new RadioTransmission(RadioPriority.Normal, 20);
            tx.Add(ClipPath("FIRE_COORD_CLEAR_01.wav"), "~o~[Máquina 7]~s~ Máquina 7 a LSPD, foco extinguido y zona enfriada, entregamos la escena a policía.", 0, 0.96f);
            return tx;
        }

        public RadioTransmission BuildAmbientChatter()
        {
            // Solo para pruebas de audio; el juego usa el contexto real del mundo.
            return BuildAmbientChatter(AmbientChatterContext.Permissive());
        }

        public RadioTransmission BuildAmbientChatter(AmbientChatterContext ctx)
        {
            ClipSpec[][] pairs = new ClipSpec[][]
            {
                new ClipSpec[]
                {
                    new ClipSpec("AMB_01_A.wav", "~b~[2-Adam-12]~s~ 2-Adam-12 a Central, tránsito denso sobre Bulevar Vinewood, sin novedad de momento."),
                    new ClipSpec("AMB_01_B.wav", "~y~[Central]~s~ Recibido 2-Adam-12, continúe vigilancia preventiva en el corredor.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_02_A.wav", "~b~[Motor 4]~s~ Motor 4 a 3-Lincoln-14, tengo radar montado cerca de Del Perro, flujo sobre el límite."),
                    new ClipSpec("AMB_02_B.wav", "~b~[3-Lincoln-14]~s~ Copiado Motor 4, voy pasando tu cuadrante en cinco minutos si necesitas apoyo.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_03_A.wav", "~b~[Ángel 1]~s~ Ángel 1 a unidades en tierra, cielo despejado sobre la zona sur, apoyo aéreo diez-ocho."),
                    new ClipSpec("AMB_03_B.wav", "~b~[Sargento 14]~s~ Gracias Ángel 1, Sargento 14 enterado, te avisamos si salta alguna persecución.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_04_A.wav", "~b~[4-Adam-10]~s~ Central aquí 4-Adam-10, pásame un momento diez-siete para cargar combustible en La Mesa."),
                    new ClipSpec("AMB_04_B.wav", "~y~[Central]~s~ Diez-cuatro 4-Adam-10, anotado fuera de servicio temporal por abastecimiento.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_05_A.wav", "~b~[2-Adam-21]~s~ 2-Adam-21 para 2-Adam-12, ¿todo tranquilo por tu sector?"),
                    new ClipSpec("AMB_05_B.wav", "~b~[2-Adam-12]~s~ Todo bajo control por acá, solo infracciones menores, mantente alerta.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_06_A.wav", "~y~[Central]~s~ Central a todas las unidades, precaución al norte de Sandy Shores por conducción temeraria."),
                    new ClipSpec("AMB_06_B.wav", "~b~[3-Lincoln-22]~s~ 3-Lincoln-22 recibido Central, patrullamos la ruta ahora mismo.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_07_A.wav", "~b~[Sargento 14]~s~ Sargento 14 a Central, revisión de turno completa, todas las patrullas operativas."),
                    new ClipSpec("AMB_07_B.wav", "~y~[Central]~s~ Recibido Sargento, agradecido, seguimos monitoreando la frecuencia principal.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_08_A.wav", "~y~[Central BOLO]~s~ Central a unidades en sector sur: alerta por sedán oscuro sin placas visto cerca de Davis."),
                    new ClipSpec("AMB_08_B.wav", "~b~[2-Adam-12]~s~ 2-Adam-12 copiado el BOLO, mantenemos barrido visual en el cuadrante.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_09_A.wav", "~b~[K-9 / Unidad 5]~s~ Unidad K-9 diez-ocho saliendo de estación Mission Row, disponible para búsquedas y narcóticos."),
                    new ClipSpec("AMB_09_B.wav", "~y~[Central]~s~ Recibido K-9, registrado disponible en el distrito centro.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_10_A.wav", "~b~[Sargento 14]~s~ Equipo táctico SWAT en espera preventiva en estación, avisen si hay sujeto atrincherado."),
                    new ClipSpec("AMB_10_B.wav", "~b~[3-Lincoln-14]~s~ Enterado Sargento, buen saber que están listos en frecuencia.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_11_A.wav", "~b~[2-Adam-21]~s~ 2-Adam-21 a Motor 4, grúa municipal ya retiró el vehículo averiado del Bulevar Olympic."),
                    new ClipSpec("AMB_11_B.wav", "~b~[Motor 4]~s~ Excelente, gracias por confirmar, ya se agiliza el carril rápido.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_12_A.wav", "~b~[Médico 12]~s~ Médico 12 a Central EMS, regresamos diez-ocho tras entrega estable en hospital Pillbox."),
                    new ClipSpec("AMB_12_B.wav", "~g~[Central EMS]~s~ Diez-cuatro Médico 12, quedan nuevamente en servicio en zona metropolitana.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_13_A.wav", "~b~[3-Lincoln-14]~s~ 3-Lincoln-14 por carretera de Gran Océano, visibilidad despejada hacia Chumash."),
                    new ClipSpec("AMB_13_B.wav", "~y~[Central]~s~ Recibido 3-Lincoln-14, continúe recorrido preventivo hacia el norte.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_14_A.wav", "~b~[4-Adam-10]~s~ 4-Adam-10 a 2-Adam-12, ¿nos vemos diez-siete para café rápido en Vespucci?"),
                    new ClipSpec("AMB_14_B.wav", "~b~[2-Adam-12]~s~ Negativo por ahora compañero, acabo de ver un vehículo sospechoso sin luces.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_15_A.wav", "~y~[Central]~s~ Central a todas las unidades: identificarse con indicativo completo y código de respuesta en cada transmisión."),
                    new ClipSpec("AMB_15_B.wav", "~b~[3-Lincoln-14]~s~ 3-Lincoln-14 copiado, identificaciones completas y canal despejado.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_16_A.wav", "~b~[Sargento 14]~s~ Sargento 14 a todas las unidades: antes de bajar del vehículo revisen chaleco, linterna y radio portátil."),
                    new ClipSpec("AMB_16_B.wav", "~b~[2-Adam-21]~s~ 2-Adam-21 copiado, equipo completo y prueba de radio cinco por cinco.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_17_A.wav", "~b~[4-Adam-10]~s~ 4-Adam-10 a 2-Adam-12, si realizas un control en el sector te cubro desde la cuadra siguiente."),
                    new ClipSpec("AMB_17_B.wav", "~b~[2-Adam-12]~s~ Copiado 4-Adam-10, te aviso por el canal antes de iniciar la parada.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_18_A.wav", "~b~[3-Lincoln-14]~s~ Central, 3-Lincoln-14, terminando el informe del último servicio antes de volver a patrullar."),
                    new ClipSpec("AMB_18_B.wav", "~y~[Central]~s~ Recibido 3-Lincoln-14, sin prisa, avise cuando quede nuevamente diez-ocho.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_19_A.wav", "~b~[Motor 4]~s~ Motor 4 a Central, tráfico bastante cargado en el corredor, recomiendo paciencia y luces de emergencia si hay servicio."),
                    new ClipSpec("AMB_19_B.wav", "~y~[Central]~s~ Recibido Motor 4, anotado flujo denso, unidades eviten maniobras bruscas.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_20_A.wav", "~b~[2-Adam-12]~s~ 2-Adam-12, está lloviendo fuerte en el sector, visibilidad reducida sobre la calzada."),
                    new ClipSpec("AMB_20_B.wav", "~y~[Central]~s~ Recibido, precaución en calzadas mojadas, reduzcan velocidad en autopista.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_21_A.wav", "~b~[Sargento 14]~s~ Sargento 14, turno nocturno tranquilo por ahora, mantengan luces y vigilancia en callejones."),
                    new ClipSpec("AMB_21_B.wav", "~b~[4-Adam-10]~s~ 4-Adam-10 copiado, patrullando con linterna y atención en comercios cerrados.")
                },
                new ClipSpec[]
                {
                    new ClipSpec("AMB_22_A.wav", "~b~[Sargento 14]~s~ Sargento 14: recuerden cerrar el perímetro antes de acercarse a un vehículo sospechoso."),
                    new ClipSpec("AMB_22_B.wav", "~b~[2-Adam-21]~s~ 2-Adam-21 copiado, aproximación por el lado del copiloto y cobertura cruzada.")
                }
            };
            List<int> allowed = new List<int>();
            for (int i = 0; i < pairs.Length; i++)
            {
                if (IsAmbientPairConsistentWithWorld(i, ctx)) allowed.Add(i);
            }
            if (allowed.Count == 0) return null;

            int idx;
            lock (_pickLock)
            {
                int prev = -1;
                _lastPick.TryGetValue("amb", out prev);
                int pick = _rng.Next(allowed.Count);
                idx = allowed[pick];
                if (allowed.Count > 1 && idx == prev)
                {
                    pick = (pick + 1) % allowed.Count;
                    idx = allowed[pick];
                }
                _lastPick["amb"] = idx;
            }

            RadioTransmission tx = new RadioTransmission(RadioPriority.Low, 15);
            tx.Add(ClipPath(pairs[idx][0].FileName), pairs[idx][0].Subtitle, 650, 0.88f);
            tx.Add(ClipPath(pairs[idx][1].FileName), pairs[idx][1].Subtitle, 0, 0.90f);
            return tx;
        }

        private static bool HasAmbientZone(AmbientChatterContext ctx, string zoneKey)
        {
            if (ctx == null || string.IsNullOrEmpty(ctx.ZoneKey)) return false;
            if (ctx.ZoneKey == "*") return true;
            return ctx.ZoneKey.IndexOf(zoneKey, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Solo permite una conversacion ambiental cuando lo que afirma es cierto en
        /// el mundo real: zona actual, clima actual o una unidad/animal realmente presente.
        /// </summary>
        private static bool IsAmbientPairConsistentWithWorld(int index, AmbientChatterContext ctx)
        {
            if (ctx == null) return false;
            switch (index)
            {
                case 0: return HasAmbientZone(ctx, "VINEWOOD");
                case 1: return HasAmbientZone(ctx, "DELPERRO");
                case 2: return !ctx.IsRaining;
                case 3: return HasAmbientZone(ctx, "LAMESA");
                case 4: return true; // Conversacion generica, sin afirmacion factual.
                case 5: return HasAmbientZone(ctx, "SANDYSHORES");
                case 6: return true; // Revision de turno, cierta estando en servicio 10-8.
                case 7: return HasAmbientZone(ctx, "DAVIS");
                case 8: return ctx.PoliceDogNearby;
                case 9: return ctx.SwatNearby;
                case 10: return ctx.TowTruckNearby;
                case 11: return ctx.EmsRecentlyActive;
                case 12:
                    return !ctx.IsRaining &&
                        (HasAmbientZone(ctx, "GREATOCEAN") || HasAmbientZone(ctx, "CHUMASH") || HasAmbientZone(ctx, "PACIFICBLUFFS"));
                case 13: return HasAmbientZone(ctx, "VESPUCCI");
                case 14: return true; // Disciplina de radio, cierta en todo momento.
                case 15: return true; // Revision de seguridad del oficial.
                case 16: return ctx.PatrolNearby; // "Te cubro" exige una patrulla real cerca.
                case 17: return true; // Parte de novedades del servicio.
                case 18: return ctx.HeavyTraffic;
                case 19: return ctx.IsRaining;
                case 20: return ctx.IsNight;
                case 21: return true; // Perimetro y aproximacion segura.
                default: return false;
            }
        }
    }
}
