using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoStations
{
    internal sealed class CitizenWalkInScenario
    {
        public string Code;
        public string CitizenName;
        public string Summary;
        public string Priority;
        public bool CheckWarrant;
    }

    /// <summary>Builds rich department menus and executes persistent Spanish police workflows for EcoStations.</summary>
    internal sealed class StationDepartmentWorkflows
    {
        private readonly IEcoCore _core;
        private int _walkInIndex;
        private int _prisonerHandle;

        private static readonly CitizenWalkInScenario[] WalkIns =
        {
            new CitizenWalkInScenario { Code = "ROBO", CitizenName = "Lucía Fernández Gómez", Summary = "Hurto de teléfono móvil y cartera en vía pública", Priority = "Media", CheckWarrant = false },
            new CitizenWalkInScenario { Code = "DANOS", CitizenName = "Carlos Navarro Ruiz", Summary = "Daños intencionados y rotura de retrovisor en turismo estacionado", Priority = "Baja", CheckWarrant = false },
            new CitizenWalkInScenario { Code = "VIOGEN", CitizenName = "Marta Serrano Ortega", Summary = "Comparecencia urgente por quebrantamiento de orden de alejamiento", Priority = "Alta", CheckWarrant = true },
            new CitizenWalkInScenario { Code = "EXTRAVIO", CitizenName = "Javier Morales Díaz", Summary = "Extravío de DNI y permiso de conducción en transporte público", Priority = "Baja", CheckWarrant = false },
            new CitizenWalkInScenario { Code = "HALLAZGO", CitizenName = "Sofía Delgado Castro", Summary = "Entrega de documentación y llaves halladas en inmediaciones", Priority = "Baja", CheckWarrant = true },
            new CitizenWalkInScenario { Code = "CITACION", CitizenName = "David Romero Herrera", Summary = "Presentación voluntaria por citación judicial en comisaría", Priority = "Media", CheckWarrant = true }
        };

        private static readonly Dictionary<string, string> FleetLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "police", "SEAT León Patrulla Z (CNP)" },
            { "c4stella", "Citroën C4 Picasso Z (CNP)" },
            { "police2", "Ford Mondeo Policía Local" },
            { "police3", "Peugeot Patrulla UIP (CNP)" },
            { "police4", "Opel Insignia Camuflado (PJ)" },
            { "policeb", "Moto Patrulla Urbana" },
            { "sheriff", "Nissan Pathfinder Guardia Civil" },
            { "pathfigc", "Pathfinder GC Seguridad Ciudadana" },
            { "pathfigar", "Pathfinder GAR Guardia Civil" },
            { "pathfiff", "Pathfinder Unidad Rural GC" },
            { "gcbmw", "BMW R1200RT Tráfico Guardia Civil" },
            { "zafiradgt", "Opel Zafira Agrupación Tráfico" },
            { "bmwdgpe", "BMW Moto DGP / Escolta" },
            { "polmav", "Helicóptero EC135 CNP (SMA)" },
            { "ambulance", "Ambulancia SAMUR-PC Base" },
            { "sprintersamur", "Mercedes Sprinter UVI Móvil SAMUR" },
            { "bmwsamur", "Moto Primera Respuesta SAMUR" },
            { "porschesamur", "Vehículo Rápido VIR SAMUR" },
            { "swift2", "Helicóptero Sanitario / Rescate" },
            { "firetruk", "Bomba Urbana Pesada Bomberos" },
            { "fbi", "Berlina Secreta / Información" },
            { "fbi2", "Todoterreno Intervención UIP/GEO" },
            { "towtruck", "Grúa Asistencia / Retirada Vial" }
        };

        public StationDepartmentWorkflows(IEcoCore core)
        {
            _core = core ?? throw new ArgumentNullException("core");
        }

        public void EnsureSchema()
        {
            _core.Database.ExecuteScript(@"
CREATE TABLE IF NOT EXISTS station_interactions (
    id INTEGER PRIMARY KEY AUTOINCREMENT, station_id TEXT NOT NULL, agency TEXT NOT NULL,
    point_type TEXT NOT NULL, interacted_at_utc TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS station_custody_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT, station_id TEXT NOT NULL, case_number TEXT NOT NULL,
    booked_at_utc TEXT NOT NULL, UNIQUE(station_id, case_number));
CREATE TABLE IF NOT EXISTS station_armory_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT, station_id TEXT NOT NULL, loadout_id TEXT NOT NULL,
    weapon_summary TEXT NOT NULL, serial_number TEXT NOT NULL, action TEXT NOT NULL,
    officer_badge TEXT, logged_at_utc TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS station_fleet_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT, station_id TEXT NOT NULL, vehicle_model TEXT NOT NULL,
    action TEXT NOT NULL, summary TEXT NOT NULL, logged_at_utc TEXT NOT NULL);");
        }

        public void ReleasePrisonerIfAny()
        {
            if (_prisonerHandle == 0) return;
            IEcoStationWork work = LspdfrBridge.Current as IEcoStationWork;
            if (work != null) work.ReleaseStationPrisoner(_prisonerHandle);
            _prisonerHandle = 0;
        }

        public static string FriendlyModelName(string model)
        {
            string label;
            return FleetLabels.TryGetValue(model ?? string.Empty, out label) ? label : (model ?? string.Empty).ToUpperInvariant();
        }

        public List<StationMenuItem> BuildItems(
            string stationId, string type, bool viaHub, bool availableForCalls,
            IEnumerable<string> availableGarageModels, EcoVector3 playerPos, EcoVector3? pointPos)
        {
            List<StationMenuItem> items = new List<StationMenuItem>();
            string dept = (type ?? "hub").ToLowerInvariant();
            if (dept == "hub")
            {
                BuildHubItems(stationId, items);
                return items;
            }

            switch (dept)
            {
                case "entrance":
                    Add(items, "open:hub", "[★] Abrir Hub Completo de Comisaría", "Acceso unificado a armería, calabozos, archivo, taller y oficina.", "HUB");
                    Add(items, "citizen_desk", "Atender comparecencia en Oficina de Denuncias (ODAC)", "Genera denuncia ciudadana, consulta requisitorias y emite acta ACT-.", "TURNO");
                    Add(items, "open:mdt", "Consultar Ordenador / Boletines (MDT)", "Acceso directo a consultas DGT, contratos y archivo.", "PC");
                    break;
                case "duty":
                    long activeShifts = SafeScalar("SELECT COUNT(*) FROM career_shifts WHERE status='active'");
                    Add(items, activeShifts > 0 ? "end" : "start", activeShifts > 0 ? "Finalizar turno oficial" : "Iniciar turno oficial", "Registra fichaje de entrada o salida en career_shifts.", activeShifts > 0 ? "EN TURNO" : "LIBRE");
                    Add(items, "available", "Alternar disponibilidad para avisos (LSPDFR)", "Cambia el estado disponible/ocupado para recibir llamadas.", availableForCalls ? "DISPONIBLE" : "OCUPADO");
                    AddUniformItems(items);
                    break;
                case "locker":
                    AddUniformItems(items);
                    Add(items, "restore", "Higiene, curación y chaleco antibalas completo", "Limpia rastros de sangre y repone salud y blindaje al 100%.", "100%");
                    Add(items, "eup", "Guía rápida EUPMenu (+) y Selector CNP/GC", "Ayuda de uniformidad reglamentaria española y tecla +.", "+ EUP");
                    break;
                case "armory":
                    Add(items, "armory_load:sc", "Equipar Lote Seguridad Ciudadana (CNP/GC)", "Pistola 9mm, táser, defensa semirrígida y linterna reglamentaria.", "SC");
                    Add(items, "armory_load:traffic", "Equipar Lote Agrupación de Tráfico", "Pistola de servicio, chaleco alta visibilidad y etilómetro.", "TRF");
                    Add(items, "armory_load:upr", "Equipar Lote UPR (Prevención y Reacción)", "Pistola, escopeta táctica / subfusil y chaleco balístico pesado.", "UPR");
                    Add(items, "armory_load:uip", "Equipar Lote UIP / USECIC / Intervención", "Carabina asalto, escudo/casco balístico y material antidisturbios.", "UIP");
                    Add(items, "armory_load:paisano", "Equipar Lote Policía Judicial (Paisano)", "Arma corta oculta, grilletes y placa identificativa.", "PJ");
                    Add(items, "armory_return", "Devolver armamento largo y registrar entrega", "Retira armas de dotación especial y registra devolución en armería.", "DEVOLVER");
                    BuildArmoryRecentItems(stationId, items);
                    break;
                case "mdt":
                case "office":
                    if (pointPos.HasValue)
                        Add(items, "sit_pc", "Sentarse en el puesto informático", "Acomoda al agente frente al terminal de la sala.", "PC");
                    Add(items, "open_f8", "Abrir Terminal de Denuncias y Contratos (F8)", "Abre el panel completo de multas DGT/LO 4/2015, expedientes y A4.", "F8");
                    Add(items, "lookup_sample", "Comprobación rápida en base RMS (Matrícula aleatoria)", "Prueba consulta real de titular, ITV, seguro SOA y IVTM.", "RMS");
                    Add(items, "bolo_issue", "Emitir requisitoria / BOLO de servicio", "Registra búsqueda activa en rms_bolos para todas las unidades.", "BOLO+");
                    Add(items, "career", "Consultar historial profesional y fatiga", "Muestra rango actual, puntos acumulados y horas de servicio.", "CARRERA");
                    BuildActiveBolosItems(items);
                    break;
                case "archives":
                    BuildArchivesItems(items);
                    break;
                case "evidence":
                    BuildEvidenceItems(items);
                    break;
                case "cells":
                    Add(items, "cells_round", "Realizar ronda e inspección de calabozos", "Supervisa detenidos, derechos Art. 520 LECrim o incidencias médicas.", "RONDA");
                    Add(items, "cells_release", "Poner en libertad / retirar interno de celda", "Retira el ped físico de custodia temporal en esta dependencia.", "LIBERAR");
                    BuildCustodyCasesItems(items, true);
                    break;
                case "interview":
                    BuildCustodyCasesItems(items, false);
                    break;
                case "ops":
                    Add(items, "ops_relevo", "Emitir Acta de Relevos / Briefing de turno (TRN-)", "Consolida novedades del sector y guarda documento oficial A4.", "TRN-");
                    foreach (string service in new[] { "fire", "ems", "tow", "forensics" })
                        Add(items, "dispatch:" + service, "Despachar unidad: " + FriendlyServiceName(service), "Envía recurso coordinado desde la sala de operaciones.", service.ToUpperInvariant());
                    BuildActiveIncidentsItems(items);
                    break;
                case "garage":
                    Add(items, "workshop:full", "[Taller] Revisión integral (Reparar + Lavar + Repostar)", "Restaura carrocería/motor, limpia suciedad y llena depósito al 100%.", "100%");
                    Add(items, "workshop:wash", "[Taller] Lavado completo de vehículo policial", "Elimina suciedad, polvo y manchas de la patrulla.", "LAVAR");
                    Add(items, "workshop:tint_dark", "[Taller] Lunas tintadas (Servicio Camuflado/UIP)", "Aplica tintado reglamentario al vehículo actual.", "TINTAR");
                    Add(items, "workshop:tint_clear", "[Taller] Lunas transparentes (Rotulado Z)", "Restaura cristales claros reglamentarios de patrulla.", "CLARO");
                    if (availableGarageModels != null)
                        foreach (string model in availableGarageModels)
                        {
                            string lbl = StationSpanishCatalog.ExtraFriendlyName(model) ?? FriendlyModelName(model);
                            Add(items, "spawn:" + model, "Sacar vehículo: " + lbl, "Prepara unidad española en la plaza exterior de salida (" + model + ").", model.ToUpperInvariant());
                        }
                    break;
            }

            if (viaHub)
                Add(items, "open:hub", "← Volver al Hub de Comisaría", "Regresa al panel unificado de departamentos.", string.Empty);

            return items;
        }

        public void ExecuteAction(
            StationInfoRef station, string type, bool viaHub, string id,
            IEcoStationMenu menu, ref bool availableForCalls, ref int spawnedVehicleHandle,
            Action<string> notify, Action<string, bool> reopenDepartment, Action<string, string> publishCmd)
        {
            string[] parts = (id ?? string.Empty).Split(new[] { ':' }, 2);
            string cmd = parts[0];
            string value = parts.Length > 1 ? parts[1] : string.Empty;
            IEcoStationWork work = LspdfrBridge.Current as IEcoStationWork;

            switch (cmd)
            {
                case "open":
                    reopenDepartment(value, true);
                    break;
                case "start":
                case "end":
                    publishCmd("career", cmd);
                    reopenDepartment(type, viaHub);
                    break;
                case "available":
                    bool next = !availableForCalls;
                    if (menu != null && menu.SetAvailableForCalls(next))
                    {
                        availableForCalls = next;
                        notify(next ? "Disponible para recibir avisos del despacho." : "Estado cambiado a No Disponible.");
                    }
                    else
                    {
                        notify("Active primero el servicio desde LSPDFR o el vestuario.");
                    }
                    reopenDepartment(type, viaHub);
                    break;
                case "uniform":
                    HandleUniform(value, menu, notify);
                    reopenDepartment(type, viaHub);
                    break;
                case "restore":
                    string errClean;
                    if (work != null && work.CleanAndRestorePlayer(true, out errClean))
                        notify("Higiene restaurada y chaleco balístico al 100%.");
                    else if (menu != null && menu.RestorePlayerCondition())
                        notify("Salud y protección restauradas.");
                    else
                        notify("No se pudo restaurar la condición del agente.");
                    reopenDepartment(type, viaHub);
                    break;
                case "eup":
                    notify("En vestuario elige CNP/UIP/GC/SAMUR o cambia a Freemode y pulsa '+' (Numpad Add) para abrir EUPMenu.");
                    break;
                case "citizen_desk":
                    HandleCitizenDesk(station, notify);
                    reopenDepartment("entrance", viaHub);
                    break;
                case "armory_load":
                    HandleArmoryEquip(station, value, work, notify);
                    reopenDepartment("armory", viaHub);
                    break;
                case "armory_return":
                    HandleArmoryReturn(station, work, notify);
                    reopenDepartment("armory", viaHub);
                    break;
                case "sit_pc":
                    if (work != null && station.PointPosition.HasValue)
                    {
                        work.TrySitAtComputer(station.PointPosition.Value, 0f);
                        notify("Agente situado en terminal policial.");
                    }
                    break;
                case "open_f8":
                    if (menu != null) menu.CloseStationMenu();
                    publishCmd("multa", "menu");
                    break;
                case "lookup_sample":
                    string samplePlate = "4821KLM";
                    publishCmd("plate", samplePlate);
                    notify("Consulta RMS realizada sobre matrícula " + samplePlate + " (revisa consola F9).");
                    break;
                case "bolo_issue":
                    string boloPlate = "9042MNP";
                    _core.Events.Publish(new BoloCreatedEvent("Vehículo", "Sospechoso huido de control", boloPlate, "Orden de localización emitida desde " + station.NameEs, station.Agency, station.Zone, "Alta"));
                    notify("BOLO registrado para matrícula " + boloPlate + ".");
                    reopenDepartment(type, viaHub);
                    break;
                case "bolo_clear":
                    long boloId;
                    if (long.TryParse(value, out boloId))
                    {
                        _core.Events.Publish(new BoloClearedEvent(boloId, "Cerrado desde terminal de comisaría"));
                        notify("BOLO #" + boloId + " cerrado.");
                    }
                    reopenDepartment(type, viaHub);
                    break;
                case "career":
                    publishCmd("career", "status");
                    break;
                case "archive_advance":
                    HandleArchiveAdvance(station, value, notify);
                    reopenDepartment("archives", viaHub);
                    break;
                case "evidence":
                    publishCmd("evidence", "queue " + value);
                    reopenDepartment("evidence", viaHub);
                    break;
                case "evidence_report":
                    _core.Events.Publish(new StationWorkEvent(station.Id, "evidence", "lab_report", "Informe pericial completo sobre evidencias pendientes en " + station.NameEs, station.Agency));
                    notify("Informe pericial ACT- generado en EcoSystem/documents.");
                    break;
                case "cells_round":
                    HandleCellRound(station, notify);
                    break;
                case "cells_release":
                    ReleasePrisonerIfAny();
                    notify("Interno retirado / puesto en libertad en calabozo.");
                    break;
                case "book":
                    HandleCellBooking(station, value, work, notify);
                    reopenDepartment("cells", viaHub);
                    break;
                case "interview":
                    OpenInterviewQuestionsMenu(station, value, menu, publishCmd, notify);
                    break;
                case "ops_relevo":
                    long activeCits = SafeScalar("SELECT COUNT(*) FROM official_citations");
                    long activeCases = SafeScalar("SELECT COUNT(*) FROM police_cases WHERE status IN ('abierto','en_curso')");
                    string summary = "Relevo registrado en " + station.NameEs + ": " + activeCases + " expedientes en curso y " + activeCits + " boletines archivados.";
                    _core.Events.Publish(new StationWorkEvent(station.Id, "ops", "shift_trn", summary, station.Agency));
                    notify("Acta de relevos TRN- guardada en documentos.");
                    break;
                case "dispatch":
                    EmergencyService service;
                    if (Enum.TryParse(value, true, out service))
                    {
                        EcoVector3 pos = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
                        _core.Events.Publish(new EmergencyServiceRequestedEvent(service, "Solicitud desde Sala Ops de " + station.NameEs, pos, false, false));
                        notify("Despachado " + FriendlyServiceName(value) + ".");
                    }
                    reopenDepartment("ops", viaHub);
                    break;
                case "cancel":
                    long incId;
                    if (long.TryParse(value, out incId) && incId > 0)
                    {
                        _core.Events.Publish(new EmergencyServiceCancelledEvent(incId, "Cancelación desde Ops comisaría"));
                        notify("Cancelación enviada para incidente #" + incId + ".");
                    }
                    reopenDepartment("ops", viaHub);
                    break;
                case "workshop":
                    HandleWorkshop(station, value, work, notify);
                    reopenDepartment("garage", viaHub);
                    break;
                case "spawn":
                    HandleGarageSpawn(station, value, menu, ref spawnedVehicleHandle, notify);
                    break;
            }
        }

        private void BuildHubItems(string stationId, List<StationMenuItem> items)
        {
            long openCases = SafeTable("police_cases") ? SafeScalar("SELECT COUNT(*) FROM police_cases WHERE status NOT IN ('resuelto','archivado')") : 0;
            long custodyCount = SafeScalar("SELECT COUNT(*) FROM station_custody_log WHERE station_id=@s", EcoParams.From(new { s = stationId }));
            long evCount = SafeTable("ev_items") ? SafeScalar("SELECT COUNT(*) FROM ev_items WHERE status IN ('collected','queued_lab')") : 0;

            Add(items, "open:entrance", "Recepción y Atención Ciudadana (ODAC)", "Atiende ciudadanos presenciales, requisitorias y actas.", "ACT");
            Add(items, "open:duty", "Mostrador de Servicio y Disponibilidad", "Ficha entrada/salida de turno y estado para avisos.", "TURNO");
            Add(items, "open:locker", "Vestuario, Taquillas y Chaleco Balístico", "Equipa uniformes CNP/UIP/GC/SAMUR/EUP y limpia sangre/daños.", "EUP");
            Add(items, "open:armory", "Armería Oficial y Registro de Series", "Entrega lotes reales de servicio y registra número de serie.", "ARMAS");
            Add(items, "open:mdt", "Terminal Policial (MDT / F8 / BOLOs)", "Abre denuncias, contratos, consultas DGT y requisitorias.", "MDT");
            Add(items, "open:archives", "Archivo de Expedientes y Casos Fríos", "Revisa investigaciones abiertas de sesiones anteriores.", openCases + " abiertos");
            Add(items, "open:cells", "Calabozos, Ingreso Art. 520 y Rondas", "Reseña detenidos en celda, inspecciona y genera atestado ATD-.", custodyCount + " reg.");
            Add(items, "open:interview", "Sala de Interrogatorios y Declaraciones", "Toma declaración contrastada con pruebas recogidas.", "SALA");
            Add(items, "open:evidence", "Policía Científica y Laboratorio", "Analiza indicios custodiados y emite informe pericial.", evCount + " pend.");
            Add(items, "open:ops", "Sala de Operaciones y Relevos", "Coordina Bomberos/SAMUR/Grúa y emite parte de relevo TRN-.", "OPS");
            Add(items, "open:garage", "Garaje Policial y Taller de Flota", "Prepara flota española, repara, lava, reposta y tinta lunas.", "FLOTA");
        }

        private void BuildArmoryRecentItems(string stationId, List<StationMenuItem> items)
        {
            foreach (EcoRow r in _core.Database.Query("SELECT loadout_id, serial_number, action, logged_at_utc FROM station_armory_log WHERE station_id=@s ORDER BY id DESC LIMIT 3", EcoParams.From(new { s = stationId })))
            {
                Add(items, "info", r.GetString("action").ToUpperInvariant() + " · " + r.GetString("loadout_id") + " (" + r.GetString("serial_number") + ")",
                    "Registro histórico persistente en armería de comisaría.", r.GetString("serial_number"));
            }
        }

        private void BuildActiveBolosItems(List<StationMenuItem> items)
        {
            if (!SafeTable("rms_bolos")) return;
            foreach (EcoRow r in _core.Database.Query("SELECT id, plate, subject FROM rms_bolos WHERE status='active' ORDER BY id DESC LIMIT 4"))
            {
                Add(items, "bolo_clear:" + r.GetLong("id"), "Cerrar BOLO #" + r.GetLong("id") + " · " + r.GetString("plate"),
                    r.GetString("subject"), "CERRAR");
            }
        }

        private void BuildArchivesItems(List<StationMenuItem> items)
        {
            if (SafeTable("police_cases"))
            {
                foreach (EcoRow r in _core.Database.Query("SELECT case_number, contract_type, title, status FROM police_cases ORDER BY id DESC LIMIT 8"))
                {
                    Add(items, "archive_advance:" + r.GetString("case_number"),
                        r.GetString("case_number") + " · " + r.GetString("title"),
                        r.GetString("contract_type") + " (Pulsa para avanzar estado / archivar)", r.GetString("status").ToUpperInvariant());
                }
            }
            if (SafeTable("justice_cases"))
            {
                foreach (EcoRow r in _core.Database.Query("SELECT case_number, defendant, status FROM justice_cases WHERE status IN ('pending','open') ORDER BY id DESC LIMIT 5"))
                {
                    Add(items, "book:" + r.GetString("case_number"),
                        "Judicial " + r.GetString("case_number") + " · " + r.GetString("defendant"),
                        "Expediente penal pendiente de reseña o revisión.", r.GetString("status"));
                }
            }
            if (items.Count == 0)
                Add(items, "info", "Archivo sin expedientes pendientes", "Abre un contrato con F8 o atiende en Recepción.", string.Empty);
        }

        private void BuildEvidenceItems(List<StationMenuItem> items)
        {
            Add(items, "evidence_report", "[+] Emitir Informe Pericial de Custodia (ACT-)", "Consolida estado de evidencias en documento oficial A4.", "ACT-");
            if (!SafeTable("ev_items")) return;
            foreach (EcoRow row in _core.Database.Query("SELECT id, evidence_type, case_number, status FROM ev_items WHERE status IN ('collected','queued_lab','lab_completed') ORDER BY id DESC LIMIT 12"))
            {
                Add(items, "evidence:" + row.GetLong("id"),
                    "#" + row.GetLong("id") + " " + row.GetString("evidence_type") + " (" + row.GetString("case_number") + ")",
                    "Enviar indicio a laboratorio / actualizar cadena de custodia.", row.GetString("status"));
            }
        }

        private void BuildCustodyCasesItems(List<StationMenuItem> items, bool isCells)
        {
            if (SafeTable("justice_cases"))
            {
                foreach (EcoRow row in _core.Database.Query("SELECT case_number, defendant, status FROM justice_cases WHERE status IN ('pending','open') ORDER BY id DESC LIMIT 10"))
                {
                    Add(items, (isCells ? "book:" : "interview:") + row.GetString("case_number"),
                        row.GetString("case_number") + " · " + row.GetString("defendant"),
                        isCells ? "Ingresar detenido en celda y emitir atestado ATD-." : "Tomar declaración en sala de interrogatorios.",
                        row.GetString("status"));
                }
            }
            if (SafeTable("police_cases"))
            {
                foreach (EcoRow row in _core.Database.Query("SELECT case_number, title, status FROM police_cases WHERE status IN ('abierto','en_curso','en_calabozo') ORDER BY id DESC LIMIT 8"))
                {
                    Add(items, (isCells ? "book:" : "interview:") + row.GetString("case_number"),
                        row.GetString("case_number") + " · " + row.GetString("title"),
                        isCells ? "Vincular custodia / lectura Art. 520 LECrim." : "Interrogatorio vinculado a diligencias.",
                        row.GetString("status"));
                }
            }
        }

        private void BuildActiveIncidentsItems(List<StationMenuItem> items)
        {
            if (!SafeTable("emergency_incidents")) return;
            foreach (EcoRow row in _core.Database.Query("SELECT id, service, state FROM emergency_incidents WHERE state NOT IN ('Completed','Failed') ORDER BY id DESC LIMIT 10"))
            {
                Add(items, "cancel:" + row.GetLong("id"), "Cancelar #" + row.GetLong("id") + " · " + FriendlyServiceName(row.GetString("service")),
                    "Anula el despacho activo desde Sala Ops.", row.GetString("state"));
            }
        }

        private void HandleUniform(string value, IEcoStationMenu menu, Action<string> notify)
        {
            EcoOutfitSpec spec;
            if (StationSpanishCatalog.TryGetOutfit(value, out spec))
            {
                IEcoOutfitWearer wearer = LspdfrBridge.Current as IEcoOutfitWearer;
                string errOutfit = null;
                if (wearer != null && wearer.ApplyPlayerOutfit(spec, out errOutfit))
                    notify("Uniforme EUP equipado: " + spec.DisplayName);
                else
                    notify("No se pudo equipar '" + spec.DisplayName + "': " + (errOutfit ?? "no disponible"));
                return;
            }
            string model, label;
            bool headgear;
            if (!EcoStationsResource.TryResolveUniform(value, out model, out headgear, out label))
            {
                notify("Uniforme no reconocido: " + value);
                return;
            }
            string err = string.Empty;
            if (menu != null && menu.ApplyPlayerModelUniform(model, headgear, out err))
                notify("Uniforme equipado: " + label);
            else
                notify("No se pudo equipar '" + label + "': " + (err ?? "no disponible"));
        }

        private void HandleCitizenDesk(StationInfoRef station, Action<string> notify)
        {
            CitizenWalkInScenario s = WalkIns[_walkInIndex % WalkIns.Length];
            _walkInIndex++;
            string dni = SpanishDniHelper.GenerateDni(s.CitizenName);
            string warrantInfo = "Sin requisitorias activas.";
            if (s.CheckWarrant && SafeTable("rms_warrants"))
            {
                long w = SafeScalar("SELECT COUNT(*) FROM rms_warrants WHERE identifier=@id AND status='active'", EcoParams.From(new { id = dni }));
                if (w > 0) warrantInfo = "¡ALERTA: Orden judicial activa!";
            }
            string summary = s.CitizenName + " (DNI " + dni + ") comparece en " + station.NameEs + " por " + s.Code + ": " + s.Summary + ". " + warrantInfo;
            _core.Events.Publish(new StationWorkEvent(station.Id, "entrance", "act_citizen", summary, station.Agency));
            notify("ODAC: " + s.CitizenName + " (" + dni + ") atendido -> Acta ACT- archivada.");
        }

        private void HandleArmoryEquip(StationInfoRef station, string loadoutId, IEcoStationWork work, Action<string> notify)
        {
            string summary = "Lote " + loadoutId.ToUpperInvariant();
            string err = string.Empty;
            if (work != null && !work.EquipArmoryLoadout(station.Agency, loadoutId, out summary, out err))
            {
                notify("Armería: " + (string.IsNullOrWhiteSpace(err) ? "no disponible" : err));
                return;
            }
            string serial = "ARM-" + loadoutId.ToUpperInvariant() + "-" + DateTime.UtcNow.ToString("HHmmss", CultureInfo.InvariantCulture);
            _core.Database.Execute(
                "INSERT INTO station_armory_log (station_id, loadout_id, weapon_summary, serial_number, action, officer_badge, logged_at_utc) VALUES (@s,@l,@sum,@ser,'checkout',@ag,@now)",
                EcoParams.From(new { s = station.Id, l = loadoutId, sum = summary, ser = serial, ag = station.Agency, now = DateTimeOffset.UtcNow }));
            _core.Events.Publish(new StationWorkEvent(station.Id, "armory", "armory_checkout", summary + " (Serie " + serial + ")", station.Agency));
            notify("Armería: " + summary + " equipado (" + serial + ").");
        }

        private void HandleArmoryReturn(StationInfoRef station, IEcoStationWork work, Action<string> notify)
        {
            string err;
            if (work != null) work.ReturnArmoryWeapons(out err);
            _core.Database.Execute(
                "INSERT INTO station_armory_log (station_id, loadout_id, weapon_summary, serial_number, action, officer_badge, logged_at_utc) VALUES (@s,'return','Devolución armamento especial','DEV-OK','return',@ag,@now)",
                EcoParams.From(new { s = station.Id, ag = station.Agency, now = DateTimeOffset.UtcNow }));
            _core.Events.Publish(new StationWorkEvent(station.Id, "armory", "armory_return", "Devolución de armamento largo verificada en " + station.NameEs, station.Agency));
            notify("Armamento largo devuelto y anotado en el libro de armería.");
        }

        private void HandleArchiveAdvance(StationInfoRef station, string caseNumber, Action<string> notify)
        {
            if (!SafeTable("police_cases")) return;
            EcoRow r = _core.Database.QuerySingle("SELECT status FROM police_cases WHERE case_number=@n", EcoParams.From(new { n = caseNumber }));
            if (r == null) return;
            string cur = r.GetString("status").ToLowerInvariant();
            string next = cur == "abierto" ? "en_curso" : (cur == "en_curso" ? "enviado_juzgado" : (cur == "enviado_juzgado" ? "resuelto" : "archivado"));
            _core.Database.Execute("UPDATE police_cases SET status=@st, updated_at_utc=@now WHERE case_number=@n",
                EcoParams.From(new { st = next, now = DateTimeOffset.UtcNow, n = caseNumber }));
            _core.Events.Publish(new PoliceCaseUpdatedEvent(caseNumber, "archivo", next, "Revisión en archivo de " + station.NameEs, station.Agency));
            notify("Expediente " + caseNumber + " actualizado a estado: " + next);
        }

        private void HandleCellRound(StationInfoRef station, Action<string> notify)
        {
            int pick = Math.Abs(Environment.TickCount) % 3;
            if (pick == 0)
            {
                _core.Events.Publish(new RightsReadEvent(station.Agency, "Detenido en celda", "Art. 520 LECrim verificado en ronda"));
                _core.Events.Publish(new PrisonerCustodyCheckEvent(station.Id, station.Agency, "Derechos Art. 520 LECrim verificados sin novedades", false, false));
                notify("Ronda de calabozos: derechos Art. 520 LECrim y custodia verificados sin novedades.");
            }
            else if (pick == 1)
            {
                _core.Events.Publish(new StationWorkEvent(station.Id, "cells", "cell_round_lawyer", "Detenido solicita comunicación con abogado de oficio durante ronda.", station.Agency));
                _core.Events.Publish(new PrisonerCustodyCheckEvent(station.Id, station.Agency, "Asistencia letrada de oficio solicitada por detenido", false, true));
                notify("Ronda de calabozos: detenido solicita asistencia letrada de oficio (registrado).");
            }
            else
            {
                EcoVector3 pos = station.PointPosition ?? (LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3());
                _core.Events.Publish(new EmergencyServiceRequestedEvent(EmergencyService.Ems, "Atención sanitaria en calabozos de " + station.NameEs, pos, false, true));
                _core.Events.Publish(new PrisonerCustodyCheckEvent(station.Id, station.Agency, "Incidencia médica detectada; SAMUR-PC despachado", true, false));
                notify("Ronda de calabozos: incidencia médica detectada -> SAMUR-PC despachado.");
            }
        }

        private void HandleCellBooking(StationInfoRef station, string caseNumber, IEcoStationWork work, Action<string> notify)
        {
            long inJustice = SafeTable("justice_cases") ? SafeScalar("SELECT COUNT(*) FROM justice_cases WHERE case_number=@n", EcoParams.From(new { n = caseNumber })) : 0;
            long inPolice = SafeTable("police_cases") ? SafeScalar("SELECT COUNT(*) FROM police_cases WHERE case_number=@n", EcoParams.From(new { n = caseNumber })) : 0;
            if (inJustice == 0 && inPolice == 0) { notify("Expediente no encontrado."); return; }

            _core.Database.Execute("INSERT OR IGNORE INTO station_custody_log(station_id, case_number, booked_at_utc) VALUES(@id,@n,@now)",
                EcoParams.From(new { id = station.Id, n = caseNumber, now = DateTimeOffset.UtcNow }));
            _core.Events.Publish(new RightsReadEvent(station.Agency, caseNumber, "Lectura automática Art. 520 LECrim en ingreso"));
            _core.Events.Publish(new StationCustodyBookedEvent(station.Id, caseNumber));

            if (work != null && station.PointPosition.HasValue)
            {
                ReleasePrisonerIfAny();
                int h;
                string err;
                if (work.SpawnStationPrisoner(caseNumber, "Detenido " + caseNumber, station.PointPosition.Value, out h, out err))
                    _prisonerHandle = h;
            }
            notify("Detenido reseñado en calabozos (" + caseNumber + ") y atestado ATD- generado.");
        }

        private void OpenInterviewQuestionsMenu(StationInfoRef station, string caseNumber, IEcoStationMenu menu, Action<string, string> publishCmd, Action<string> notify)
        {
            List<StationMenuItem> questions = new List<StationMenuItem>();
            Add(questions, "identity", "1. Identificación completa y domicilio", "Solicita filiación completa en acta.", string.Empty);
            Add(questions, "events", "2. Relato de los hechos acaecidos", "Toma declaración sobre cronología y participación.", string.Empty);
            Add(questions, "evidence", "3. Confrontar con evidencias recogidas", "Muestra indicios custodiados al declarante.", string.Empty);
            Add(questions, "clarify", "4. Aclaración final y cierre de declaración", "Solicita ratificación antes de remitir al juzgado.", string.Empty);
            if (menu == null) return;
            menu.OpenStationMenu("Interrogatorio · " + caseNumber, "Sala de entrevistas de " + station.NameEs, questions, q =>
            {
                string prompt = q == "identity" ? "¿Puede confirmar su filiación y domicilio completo?"
                    : q == "events" ? "¿Cómo explica lo sucedido en el lugar de los hechos?"
                    : q == "evidence" ? "¿Qué explicación da respecto a las pruebas intervenidas?"
                    : "¿Ratifica usted íntegramente su declaración?";
                publishCmd("interrogate", caseNumber + " " + prompt);
                if (SafeTable("case_statements") && SafeTable("police_cases"))
                {
                    try
                    {
                        _core.Database.Execute("INSERT INTO case_statements (case_id, person_name, citizen_dni, role, statement_text, is_simulated, recorded_at_utc) VALUES ((SELECT id FROM police_cases WHERE case_number=@n), 'Compareciente', '', 'interrogado', @txt, 0, @now)",
                            EcoParams.From(new { n = caseNumber, txt = prompt, now = DateTimeOffset.UtcNow }));
                    }
                    catch { }
                }
                notify("Declaración registrada sobre " + caseNumber + ".");
            });
        }

        private void HandleWorkshop(StationInfoRef station, string mode, IEcoStationWork work, Action<string> notify)
        {
            bool repair = mode == "full";
            bool wash = mode == "full" || mode == "wash";
            bool refuel = mode == "full";
            int tint = mode == "tint_dark" ? 1 : (mode == "tint_clear" ? 0 : -1);
            string summary = "Servicio taller: " + mode;
            string err = string.Empty;
            if (work != null && !work.ServicePlayerVehicle(repair, wash, refuel, tint, out summary, out err))
            {
                notify("Taller: " + (string.IsNullOrWhiteSpace(err) ? "súbete a un vehículo cerca del garaje." : err));
                return;
            }
            _core.Database.Execute("INSERT INTO station_fleet_log (station_id, vehicle_model, action, summary, logged_at_utc) VALUES (@s,'player_vehicle',@a,@sum,@now)",
                EcoParams.From(new { s = station.Id, a = "workshop_" + mode, sum = summary, now = DateTimeOffset.UtcNow }));
            _core.Events.Publish(new StationWorkEvent(station.Id, "garage", "workshop_" + mode, summary, station.Agency));
            _core.Events.Publish(new VehicleServicePerformedEvent(station.Id, mode, "player_vehicle", summary));
            notify(summary);
        }

        private void HandleGarageSpawn(StationInfoRef station, string model, IEcoStationMenu menu, ref int spawnedVehicleHandle, Action<string> notify)
        {
            IEcoStationWorld world = LspdfrBridge.Current as IEcoStationWorld;
            if (world == null || !station.Spawn.HasValue)
            {
                notify("No se pudo preparar vehículo en este punto.");
                return;
            }
            if (spawnedVehicleHandle != 0)
            {
                world.ReleaseStationEntity(spawnedVehicleHandle);
                spawnedVehicleHandle = 0;
            }
            int handle = world.CreateStationVehicle(model, station.Spawn.Value);
            if (handle == 0)
            {
                notify("No se pudo crear '" + model + "' en la plaza de salida.");
                return;
            }
            spawnedVehicleHandle = handle;
            string friendly = StationSpanishCatalog.ExtraFriendlyName(model) ?? FriendlyModelName(model);
            _core.Database.Execute("INSERT INTO station_fleet_log (station_id, vehicle_model, action, summary, logged_at_utc) VALUES (@s,@m,'spawn',@sum,@now)",
                EcoParams.From(new { s = station.Id, m = model, sum = "Vehículo preparado: " + friendly, now = DateTimeOffset.UtcNow }));
            if (SafeTable("career_fleet"))
            {
                try
                {
                    _core.Database.Execute("INSERT INTO career_fleet (officer_id, vehicle_id, model, fuel, damage, weapon, ammo, updated_at_utc) VALUES ('active', @vid, @m, 100, 0, 'service', 0, @now) ON CONFLICT(officer_id, vehicle_id) DO UPDATE SET model=@m, fuel=100, damage=0, updated_at_utc=@now",
                        EcoParams.From(new { vid = station.Id + ":" + model, m = model, now = DateTimeOffset.UtcNow }));
                }
                catch { }
            }
            if (menu != null)
            {
                int currentHandle = handle;
                List<StationMenuItem> choices = new List<StationMenuItem>();
                Add(choices, "enter", "Subir al volante ahora (" + friendly + ")", "Coloca al agente al volante con motor listo.", "ENTRAR", true);
                Add(choices, "keep", "Mantener estacionado en la salida", "Deja el vehículo aparcado en la plaza.", string.Empty, true);
                menu.OpenStationMenu("Vehículo Listo · " + friendly, station.NameEs, choices, choice =>
                {
                    if (choice == "enter")
                        notify(menu.EnterStationVehicle(currentHandle) ? "Agente a bordo de " + friendly + "." : "No se pudo subir automáticamente al vehículo.");
                });
            }
            else
            {
                notify("Vehículo preparado: " + friendly);
            }
        }

        private bool SafeTable(string name)
        {
            return SafeScalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@n", EcoParams.From(new { n = name })) > 0;
        }

        private long SafeScalar(string sql, IReadOnlyDictionary<string, object> p = null)
        {
            try { return _core.Database.Scalar<long>(sql, p); }
            catch { return 0; }
        }

        private static string FriendlyServiceName(string service)
        {
            string s = (service ?? string.Empty).ToLowerInvariant();
            if (s == "fire") return "Bomberos";
            if (s == "ems") return "SAMUR-PC / Ambulancia";
            if (s == "tow") return "Grúa Municipal";
            if (s == "forensics") return "Policía Científica / Forense";
            return service;
        }

        private static void AddUniformItems(List<StationMenuItem> items)
        {
            Add(items, "uniform:cnp", "Ped Policía Nacional (CNP UPR)", "Patrulla Seguridad Ciudadana / UPR.");
            Add(items, "uniform:cnp_gorra", "Ped Policía Nacional (CNP + Gorra)", "Patrulla con prenda de cabeza.");
            Add(items, "uniform:pmm", "Ped Policía Municipal de Madrid (PMM 092)", "Patrulla urbana Madrid 092.");
            Add(items, "uniform:uip", "Ped UIP Antidisturbios (CNP)", "Uniforme de intervención y chaleco táctico.");
            Add(items, "uniform:gc", "Ped Guardia Civil (USECIC)", "Patrulla rural y seguridad ciudadana GC.");
            Add(items, "uniform:samur", "Ped SAMUR-PC (Sanitario)", "Equipación de emergencias sanitarias.");
            foreach (EcoOutfitSpec spec in StationSpanishCatalog.AllOutfits())
                Add(items, "uniform:" + spec.Id, spec.DisplayName, spec.Description, "EUP");
            Add(items, "uniform:freemode_m", "Modo EUP Freemode Hombre (+ EUPMenu)", "Cambia a ped freemode hombre para usar el menú '+'.");
            Add(items, "uniform:freemode_f", "Modo EUP Freemode Mujer (+ EUPMenu)", "Cambia a ped freemode mujer para usar el menú '+'.");
        }

        private static void Add(List<StationMenuItem> items, string id, string label, string description = "", string rightLabel = "", bool closeOnSelect = false)
        {
            items.Add(new StationMenuItem(id, label, description, rightLabel, closeOnSelect));
        }

        internal sealed class StationInfoRef
        {
            public string Id, Agency, NameEs, Zone;
            public EcoVector3? Spawn, PointPosition;
        }
    }
}
