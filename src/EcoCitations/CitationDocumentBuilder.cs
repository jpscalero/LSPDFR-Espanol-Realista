using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Resources.EcoCitations
{
    /// <summary>Generates printable Spanish A4 HTML5 documents and an offline searchable index + manifest.js.</summary>
    internal static class CitationDocumentBuilder
    {
        public static string Esc(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&#39;");
        }

        private static string JsonEsc(string text)
        {
            string s = text ?? string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        private static string ResolveCorpHeader(string corp)
        {
            string c = (corp ?? "CNP").Trim().ToUpperInvariant();
            if (c == "GC" || c == "GUARDIA CIVIL" || c == "USECIC")
                return "DIRECCIÓN GENERAL DE LA GUARDIA CIVIL · AGRUPACIÓN DE TRÁFICO / SEGURIDAD CIUDADANA";
            if (c == "PL" || c == "PM" || c == "MUNICIPAL")
                return "CUERPO DE POLICÍA LOCAL / MUNICIPAL · UNIDAD DE ATESTADOS Y TRÁFICO";
            if (c == "UIP")
                return "DIRECCIÓN GENERAL DE LA POLICÍA · UNIDADES DE INTERVENCIÓN POLICIAL (UIP)";
            return "MINISTERIO DEL INTERIOR · DIRECCIÓN GENERAL DE LA POLICÍA NACIONAL (CNP)";
        }

        private static string BaseCss()
        {
            return @"<style>
*{box-sizing:border-box}
body{font-family:'Segoe UI',Arial,sans-serif;background:#e9edf2;color:#1b2430;margin:0;padding:18px}
.sheet{width:210mm;min-height:297mm;margin:0 auto;background:#fff;border:1px solid #b8c2cc;padding:14mm 15mm;box-shadow:0 4px 18px rgba(0,0,0,.08)}
.hdr{border-bottom:3px solid #0d2b52;padding-bottom:8px;margin-bottom:12px;display:flex;justify-content:space-between;align-items:flex-start}
.hdr-left .corp{font-size:11px;letter-spacing:.6px;color:#0d2b52;font-weight:700;text-transform:uppercase}
.hdr-left .title{font-size:18px;font-weight:800;color:#0b1f3a;margin-top:2px}
.hdr-right{text-align:right;font-size:11px;line-height:1.45}
.pill{display:inline-block;padding:2px 8px;border-radius:3px;font-weight:700;font-size:11px;background:#0d2b52;color:#fff}
.pill-warn{background:#b45309}.pill-danger{background:#991b1b}.pill-ok{background:#166534}
.sec{margin-top:11px}
.sec h2{font-size:12px;text-transform:uppercase;letter-spacing:.5px;background:#f1f5f9;border-left:4px solid #0d2b52;padding:4px 8px;margin:0 0 6px 0;color:#0d2b52}
table{width:100%;border-collapse:collapse;font-size:11.5px;margin-bottom:4px}
th,td{border:1px solid #cbd5e1;padding:5px 7px;text-align:left;vertical-align:top}
th{background:#f8fafc;color:#334155;width:24%;font-weight:600}
.amt-box{display:flex;gap:12px;background:#f8fafc;border:1px solid #94a3b8;padding:9px;margin-top:6px}
.amt-box div{flex:1;font-size:12px}
.amt-big{font-size:17px;font-weight:800;color:#0d2b52}
.signs{display:flex;gap:16px;margin-top:16px}
.sign{flex:1;border:1px dashed #94a3b8;padding:10px;min-height:58px;font-size:11px;color:#475569}
.foot{margin-top:14px;padding-top:8px;border-top:1px solid #cbd5e1;font-size:10px;color:#475569;display:flex;justify-content:space-between}
@media print{body{background:#fff;padding:0}.sheet{border:none;box-shadow:none;margin:0;width:auto;min-height:auto}.no-print{display:none}}
</style>";
        }

        public static string BuildCitationHtml(
            CitationDraft d, OfficerProfile officer, string number, string csv,
            double promptPayEur, int ptsBefore, int ptsAfter, DateTimeOffset issuedUtc)
        {
            string localTime = issuedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
            string coords = string.Format(CultureInfo.InvariantCulture, "{0:0.00}, {1:0.00}, {2:0.00}", d.Position.X, d.Position.Y, d.Position.Z);
            string badgeClass = d.CriminalOffense ? "pill pill-danger" : (d.VehicleImmobilized ? "pill pill-warn" : "pill");
            string statusTag = d.CriminalOffense ? "ATESTADO PENAL / DELITO VIAL" : (d.VehicleImmobilized ? "INMOVILIZACIÓN PROCEDENTE" : "DENUNCIA NOTIFICADA");

            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Boletín Oficial ").Append(Esc(number)).Append("</title>");
            sb.Append(BaseCss()).Append("</head><body><div class=\"sheet\">");
            sb.Append("<div class=\"hdr\"><div class=\"hdr-left\" style=\"display:flex;align-items:center;gap:12px;\">").Append(BuildCorpCrestSvg(officer.Corp)).Append("<div><div class=\"corp\">").Append(Esc(ResolveCorpHeader(officer.Corp))).Append("</div>");
            sb.Append("<div class=\"title\">BOLETÍN OFICIAL DE DENUNCIA Y SANCIÓN</div></div></div>");
            sb.Append("<div class=\"hdr-right\"><div><strong>N.º EXP. BOLETÍN:</strong> ").Append(Esc(number)).Append("</div>");
            sb.Append("<div><strong>CSV:</strong> ").Append(Esc(csv)).Append("</div>");
            sb.Append("<div><strong>Fecha/Hora:</strong> ").Append(Esc(localTime)).Append("</div>");
            sb.Append("<div style=\"margin-top:3px\"><span class=\"").Append(badgeClass).Append("\">").Append(Esc(statusTag)).Append("</span></div></div></div>");

            sb.Append("<div class=\"sec\"><h2>1. Identificación del Infractor y Saldo DGT</h2><table>");
            sb.Append("<tr><th>Nombre completo</th><td>").Append(Esc(d.OffenderName)).Append("</td><th>DNI / NIE</th><td><strong>").Append(Esc(d.OffenderDni)).Append("</strong></td></tr>");
            sb.Append("<tr><th>Fecha nacimiento</th><td>").Append(Esc(string.IsNullOrWhiteSpace(d.OffenderDob) ? "No consta" : d.OffenderDob)).Append("</td><th>Permiso / Estado</th><td>").Append(Esc(d.OffenderLicenseStatus)).Append("</td></tr>");
            sb.Append("<tr><th>Domicilio fiscal</th><td>").Append(Esc(d.OffenderAddress)).Append("</td><th>Saldo DGT (Antes → Después)</th><td><strong>").Append(ptsBefore).Append(" → ").Append(ptsAfter).Append(" puntos</strong> (detracción: ").Append(d.PointsDeducted).Append(")</td></tr>");
            sb.Append("<tr><th>Origen datos</th><td colspan=\"3\">").Append(Esc(d.OffenderDataSource)).Append(string.IsNullOrWhiteSpace(d.CaseNumber) ? "" : " · Vinculado al expediente <strong>" + Esc(d.CaseNumber) + "</strong>").Append("</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>2. Datos del Vehículo Implicado</h2><table>");
            sb.Append("<tr><th>Matrícula</th><td><strong>").Append(Esc(string.IsNullOrWhiteSpace(d.VehiclePlate) ? "No aplica / Peatón" : d.VehiclePlate)).Append("</strong></td><th>Marca / Modelo</th><td>").Append(Esc(string.IsNullOrWhiteSpace(d.VehicleModel) ? "N/A" : d.VehicleModel)).Append("</td></tr>");
            sb.Append("<tr><th>Color</th><td>").Append(Esc(string.IsNullOrWhiteSpace(d.VehicleColor) ? "N/A" : d.VehicleColor)).Append("</td><th>ITV / Seguro SOA</th><td>ITV: ").Append(Esc(string.IsNullOrWhiteSpace(d.VehicleItv) ? "N/A" : d.VehicleItv)).Append(" · SOA: ").Append(Esc(string.IsNullOrWhiteSpace(d.VehicleInsurance) ? "N/A" : d.VehicleInsurance)).Append("</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>3. Hecho Denunciado, Lugar y Precepto Legal</h2><table>");
            sb.Append("<tr><th>Lugar exacto</th><td>").Append(Esc(d.LocationStreet)).Append(string.IsNullOrWhiteSpace(d.LocationZone) ? "" : " (" + Esc(d.LocationZone) + ")").Append("</td><th>Coordenadas GPS</th><td>").Append(Esc(coords)).Append("</td></tr>");
            sb.Append("<tr><th>Precepto infringido</th><td><strong>").Append(Esc(d.LegalCode)).Append("</strong></td><th>Categoría</th><td>").Append(Esc(d.Category)).Append("</td></tr>");
            sb.Append("<tr><th>Motivo resumido</th><td colspan=\"3\"><strong>").Append(Esc(d.ReasonSummary)).Append("</strong></td></tr>");
            if (!string.IsNullOrWhiteSpace(d.MeasuredValue) || !string.IsNullOrWhiteSpace(d.LegalLimit))
                sb.Append("<tr><th>Medición técnica</th><td>").Append(Esc(d.MeasuredValue)).Append("</td><th>Límite legal</th><td>").Append(Esc(d.LegalLimit)).Append("</td></tr>");
            sb.Append("<tr><th>Relato detallado</th><td colspan=\"3\">").Append(Esc(string.IsNullOrWhiteSpace(d.FactsDetail) ? d.ReasonSummary : d.FactsDetail)).Append("</td></tr>");
            sb.Append("<tr><th>Medidas cautelares</th><td colspan=\"3\">Inmovilización vehículo: <strong>").Append(d.VehicleImmobilized ? "SÍ" : "NO").Append("</strong> · Remisión Fiscalía/Juzgado (Delito): <strong>").Append(d.CriminalOffense ? "SÍ" : "NO").Append("</strong></td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>4. Cuantía Económica y Régimen de Pago</h2><div class=\"amt-box\">");
            sb.Append("<div>Sanción total:<div class=\"amt-big\">").Append(d.AmountEur.ToString("F2", CultureInfo.InvariantCulture)).Append(" €</div></div>");
            sb.Append("<div>Pronto pago (-50% · 20 días naturales):<div class=\"amt-big\">").Append(promptPayEur.ToString("F2", CultureInfo.InvariantCulture)).Append(" €</div></div>");
            sb.Append("<div>Detracción de puntos DGT:<div class=\"amt-big\">-").Append(d.PointsDeducted).Append(" pts</div></div>");
            sb.Append("</div></div>");

            sb.Append("<div class=\"sec\"><h2>5. Agente Denunciante y Unidad Actuante</h2><table>");
            sb.Append("<tr><th>Agente / Empleo</th><td>").Append(Esc(officer.Name)).Append(" (").Append(Esc(officer.Rank)).Append(")</td><th>TIP / NIP</th><td><strong>").Append(Esc(officer.Badge)).Append("</strong></td></tr>");
            sb.Append("<tr><th>Cuerpo / Indicativo</th><td>").Append(Esc(officer.Corp)).Append(" · ").Append(Esc(officer.Callsign)).Append("</td><th>Comisaría / Dependencia</th><td>").Append(Esc(officer.StationId)).Append("</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"signs\"><div class=\"sign\">Firma del Agente Denunciante (TIP ").Append(Esc(officer.Badge)).Append(")</div><div class=\"sign\">Recibí / Notificación al Interesado (DNI ").Append(Esc(d.OffenderDni)).Append(")</div></div>");
            sb.Append("<div class=\"foot\"><span>Documento electrónico persistente · EcoSystem CAD/RMS España</span><span>Código Seguro Verificación (CSV): ").Append(Esc(csv)).Append("</span></div>");
            sb.Append("</div></body></html>");
            return sb.ToString();
        }

        public static string BuildCaseHtml(
            PoliceCaseSummary c, OfficerProfile officer, string csv,
            IReadOnlyList<EcoRow> persons, IReadOnlyList<EcoRow> vehicles,
            IReadOnlyList<EcoRow> statements, IReadOnlyList<EcoRow> eventsList, IReadOnlyList<EcoRow> citations)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Expediente ").Append(Esc(c.CaseNumber)).Append("</title>");
            sb.Append(BaseCss()).Append("</head><body><div class=\"sheet\">");
            sb.Append("<div class=\"hdr\"><div class=\"hdr-left\" style=\"display:flex;align-items:center;gap:12px;\">").Append(BuildCorpCrestSvg(officer.Corp)).Append("<div><div class=\"corp\">").Append(Esc(ResolveCorpHeader(officer.Corp))).Append("</div>");
            sb.Append("<div class=\"title\">EXPEDIENTE POLICIAL / DILIGENCIAS ").Append(Esc(c.CaseNumber)).Append("</div></div></div>");
            sb.Append("<div class=\"hdr-right\"><div><strong>Tipo:</strong> ").Append(Esc(c.ContractType)).Append("</div>");
            sb.Append("<div><strong>Estado:</strong> <span class=\"pill\">").Append(Esc(c.Status.ToUpperInvariant())).Append("</span></div>");
            sb.Append("<div><strong>CSV:</strong> ").Append(Esc(csv)).Append("</div></div></div>");

            sb.Append("<div class=\"sec\"><h2>Datos Generales del Expediente</h2><table>");
            sb.Append("<tr><th>Título / Asunto</th><td colspan=\"3\"><strong>").Append(Esc(c.Title)).Append("</strong></td></tr>");
            sb.Append("<tr><th>Agente instructor</th><td>").Append(Esc(c.OfficerName)).Append(" (TIP ").Append(Esc(c.OfficerBadge)).Append(")</td><th>Dependencia</th><td>").Append(Esc(c.StationId)).Append("</td></tr>");
            sb.Append("<tr><th>Lugar de los hechos</th><td>").Append(Esc(c.LocationStreet)).Append("</td><th>Origen / Prioridad</th><td>").Append(Esc(c.OriginSource)).Append(" · ").Append(Esc(c.Priority)).Append("</td></tr>");
            sb.Append("<tr><th>Apertura UTC</th><td>").Append(Esc(c.OpenedAtUtc)).Append("</td><th>Última actualización</th><td>").Append(Esc(c.UpdatedAtUtc)).Append("</td></tr>");
            if (!string.IsNullOrWhiteSpace(c.FinalReport))
                sb.Append("<tr><th>Informe final</th><td colspan=\"3\">").Append(Esc(c.FinalReport)).Append("</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>Implicados (").Append(persons != null ? persons.Count : 0).Append(")</h2><table>");
            sb.Append("<tr><th>Nombre</th><th>DNI/NIE</th><th>Rol</th><th>Fuente</th></tr>");
            if (persons != null && persons.Count > 0)
                foreach (EcoRow p in persons)
                    sb.Append("<tr><td>").Append(Esc(p.GetString("person_name"))).Append("</td><td>").Append(Esc(p.GetString("citizen_dni"))).Append("</td><td>").Append(Esc(p.GetString("role"))).Append("</td><td>").Append(Esc(p.GetString("data_source"))).Append("</td></tr>");
            else sb.Append("<tr><td colspan=\"4\">Sin implicados registrados.</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>Vehículos Vinculados (").Append(vehicles != null ? vehicles.Count : 0).Append(")</h2><table>");
            sb.Append("<tr><th>Matrícula</th><th>Modelo</th><th>Color</th><th>Rol</th></tr>");
            if (vehicles != null && vehicles.Count > 0)
                foreach (EcoRow v in vehicles)
                    sb.Append("<tr><td>").Append(Esc(v.GetString("plate"))).Append("</td><td>").Append(Esc(v.GetString("model"))).Append("</td><td>").Append(Esc(v.GetString("color"))).Append("</td><td>").Append(Esc(v.GetString("role"))).Append("</td></tr>");
            else sb.Append("<tr><td colspan=\"4\">Sin vehículos vinculados.</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>Manifestaciones y Toma de Declaración (").Append(statements != null ? statements.Count : 0).Append(")</h2><table>");
            sb.Append("<tr><th>Compareciente</th><th>Rol</th><th>Extracto</th><th>Origen</th></tr>");
            if (statements != null && statements.Count > 0)
                foreach (EcoRow s in statements)
                    sb.Append("<tr><td>").Append(Esc(s.GetString("person_name"))).Append(" (").Append(Esc(s.GetString("citizen_dni"))).Append(")</td><td>").Append(Esc(s.GetString("role"))).Append("</td><td>").Append(Esc(s.GetString("statement_text"))).Append("</td><td>").Append(s.GetInt("is_simulated") == 1 ? "Simulado" : "Real / Directo").Append("</td></tr>");
            else sb.Append("<tr><td colspan=\"4\">Sin manifestaciones registradas.</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"sec\"><h2>Cronología de Actuaciones y Sanciones Asociadas</h2><table>");
            sb.Append("<tr><th>Fecha UTC</th><th>Evento / Boletín</th><th>Detalle</th><th>TIP</th></tr>");
            if (eventsList != null)
                foreach (EcoRow ev in eventsList)
                    sb.Append("<tr><td>").Append(Esc(ev.GetString("occurred_at_utc"))).Append("</td><td>").Append(Esc(ev.GetString("event_type"))).Append("</td><td>").Append(Esc(ev.GetString("description"))).Append("</td><td>").Append(Esc(ev.GetString("officer_badge"))).Append("</td></tr>");
            if (citations != null)
                foreach (EcoRow ct in citations)
                    sb.Append("<tr><td>").Append(Esc(ct.GetString("local_datetime_text"))).Append("</td><td>Boletín ").Append(Esc(ct.GetString("citation_number"))).Append("</td><td>").Append(Esc(ct.GetString("reason_summary"))).Append(" (").Append(ct.GetDouble("amount_eur").ToString("F2", CultureInfo.InvariantCulture)).Append(" €)</td><td>").Append(Esc(ct.GetString("officer_badge"))).Append("</td></tr>");
            sb.Append("</table></div>");

            sb.Append("<div class=\"foot\"><span>Archivo Policial EcoSystem · Multisesión</span><span>CSV: ").Append(Esc(csv)).Append("</span></div>");
            sb.Append("</div></body></html>");
            return sb.ToString();
        }

        public static string BuildOperationalDocumentHtml(
            string docTitle, string docNumber, string csv, OfficerProfile officer,
            string locationStreet, string subjectName, string subjectDni,
            string summaryBody, IReadOnlyList<KeyValuePair<string, string>> fields, DateTimeOffset issuedUtc)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>").Append(Esc(docNumber)).Append("</title>");
            sb.Append(BaseCss()).Append("</head><body><div class=\"sheet\">");
            sb.Append("<div class=\"hdr\"><div class=\"hdr-left\" style=\"display:flex;align-items:center;gap:12px;\">").Append(BuildCorpCrestSvg(officer.Corp)).Append("<div><div class=\"corp\">").Append(Esc(ResolveCorpHeader(officer.Corp))).Append("</div>");
            sb.Append("<div class=\"title\">").Append(Esc(docTitle)).Append("</div></div></div>");
            sb.Append("<div class=\"hdr-right\"><div><strong>N.º DOC:</strong> ").Append(Esc(docNumber)).Append("</div>");
            sb.Append("<div><strong>CSV:</strong> ").Append(Esc(csv)).Append("</div>");
            sb.Append("<div><strong>Fecha:</strong> ").Append(Esc(issuedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture))).Append("</div></div></div>");

            sb.Append("<div class=\"sec\"><h2>Datos Actuación</h2><table>");
            sb.Append("<tr><th>Dependencia</th><td>").Append(Esc(officer.StationId)).Append("</td><th>Agente / TIP</th><td>").Append(Esc(officer.Name)).Append(" (").Append(Esc(officer.Badge)).Append(")</td></tr>");
            sb.Append("<tr><th>Lugar</th><td>").Append(Esc(locationStreet)).Append("</td><th>Implicado / DNI</th><td>").Append(Esc(subjectName)).Append(string.IsNullOrWhiteSpace(subjectDni) ? "" : " · " + Esc(subjectDni)).Append("</td></tr>");
            if (fields != null)
            {
                foreach (KeyValuePair<string, string> kv in fields)
                    sb.Append("<tr><th>").Append(Esc(kv.Key)).Append("</th><td colspan=\"3\">").Append(Esc(kv.Value)).Append("</td></tr>");
            }
            sb.Append("<tr><th>Diligencia / Contenido</th><td colspan=\"3\">").Append(Esc(summaryBody)).Append("</td></tr>");
            sb.Append("</table></div>");
            sb.Append("<div class=\"foot\"><span>Registro Oficial EcoSystem</span><span>CSV: ").Append(Esc(csv)).Append("</span></div>");
            sb.Append("</div></body></html>");
            return sb.ToString();
        }

        public static string BuildManifestJs(IReadOnlyList<EcoRow> rows, string docsRoot)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("window.ECO_DOCUMENTS = [");
            string normRoot = (docsRoot ?? string.Empty).Replace('\\', '/').TrimEnd('/') + "/";
            if (rows != null)
            {
                bool first = true;
                foreach (EcoRow row in rows)
                {
                    string abs = (row.GetString("html_path") ?? string.Empty).Replace('\\', '/');
                    if (string.IsNullOrWhiteSpace(abs)) continue;
                    string rel = abs.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase)
                        ? abs.Substring(normRoot.Length)
                        : abs;
                    if (!first) sb.Append(",");
                    first = false;
                    sb.Append("{\"type\":\"").Append(JsonEsc(row.GetString("entity_type")))
                      .Append("\",\"number\":\"").Append(JsonEsc(row.GetString("entity_number")))
                      .Append("\",\"csv\":\"").Append(JsonEsc(row.GetString("csv_code")))
                      .Append("\",\"path\":\"").Append(JsonEsc(rel.TrimStart('/')))
                      .Append("\",\"summary\":\"").Append(JsonEsc(row.GetString("summary_text")))
                      .Append("\",\"created\":\"").Append(JsonEsc(row.GetString("created_at_utc"))).Append("\"}");
                }
            }
            sb.Append("];");
            return sb.ToString();
        }

        public static string BuildArchiveIndexHtml()
        {
            return @"<!DOCTYPE html><html lang=""es""><head><meta charset=""utf-8""><title>Archivo Documental Oficial · EcoSystem</title>
<style>
body{font-family:'Segoe UI',Arial,sans-serif;background:#f1f5f9;color:#0f172a;margin:0;padding:24px}
.wrap{max-width:1080px;margin:0 auto;background:#fff;border:1px solid #cbd5e1;border-radius:6px;padding:20px;box-shadow:0 2px 10px rgba(0,0,0,.05)}
h1{margin:0 0 6px 0;color:#0d2b52;font-size:20px}
.sub{color:#475569;font-size:13px;margin-bottom:14px}
.bar{display:flex;gap:10px;margin-bottom:14px;flex-wrap:wrap}
input,select{padding:7px 10px;border:1px solid #cbd5e1;border-radius:4px;font-size:13px}
input{flex:1;min-width:220px}
table{width:100%;border-collapse:collapse;font-size:13px}
th,td{border-bottom:1px solid #e2e8f0;padding:8px 10px;text-align:left}
th{background:#f8fafc;color:#334155}
.tag{display:inline-block;padding:2px 7px;border-radius:3px;font-size:11px;font-weight:700;background:#e2e8f0;color:#1e293b;text-transform:uppercase}
a.btn{display:inline-block;padding:4px 10px;background:#0d2b52;color:#fff;text-decoration:none;border-radius:3px;font-size:12px}
</style></head><body><div class=""wrap"">
<h1>Archivo Oficial de Denuncias, Expedientes y Actas</h1>
<div class=""sub"">Consulta offline sin servidor web · Generado automáticamente por EcoCitations / EcoStations</div>
<div class=""bar"">
<input id=""q"" placeholder=""Buscar por número, DNI, CSV o resumen..."" oninput=""render()"">
<select id=""t"" onchange=""render()""><option value="""">Todos los tipos</option><option value=""citation"">Boletines (BD)</option><option value=""case"">Expedientes (EXP)</option><option value=""atestado"">Atestados (ATD)</option><option value=""acta"">Actas (ACT)</option><option value=""relevo"">Relevos (TRN)</option></select>
</div>
<table><thead><tr><th>Tipo</th><th>Número</th><th>Resumen</th><th>CSV</th><th>Fecha</th><th>Documento</th></tr></thead><tbody id=""rows""></tbody></table>
</div>
<script src=""manifest.js""></script>
<script>
function esc(s){return (s||'').replace(/[&<>""']/g,function(c){return({'&':'&amp;','<':'&lt;','>':'&gt;','""':'&quot;',""'"":'&#39;'}[c]);});}
function render(){
  var q=(document.getElementById('q').value||'').toLowerCase();
  var t=document.getElementById('t').value||'';
  var docs=window.ECO_DOCUMENTS||[];
  var html='';
  for(var i=0;i<docs.length;i++){
    var d=docs[i];
    if(t && d.type!==t) continue;
    var hay=((d.number||'')+' '+(d.summary||'')+' '+(d.csv||'')).toLowerCase();
    if(q && hay.indexOf(q)<0) continue;
    html+='<tr><td><span class=""tag"">'+esc(d.type)+'</span></td><td><strong>'+esc(d.number)+'</strong></td><td>'+esc(d.summary)+'</td><td><code>'+esc(d.csv)+'</code></td><td>'+esc((d.created||'').slice(0,19).replace('T',' '))+'</td><td><a class=""btn"" href=""'+esc(d.path)+'"" target=""_blank"">Abrir A4</a></td></tr>';
  }
  document.getElementById('rows').innerHTML=html||'<tr><td colspan=""6"">Sin documentos coincidentes.</td></tr>';
}
render();
</script></body></html>";
        }

        private static string BuildCorpCrestSvg(string corp)
        {
            string c = (corp ?? string.Empty).Trim().ToUpperInvariant();
            if (c.Contains("GC") || c.Contains("GUARDIA"))
            {
                return "<svg width=\"48\" height=\"56\" viewBox=\"0 0 48 56\" xmlns=\"http://www.w3.org/2000/svg\">" +
                       "<path d=\"M4 10 L44 10 L44 30 C44 43 24 53 24 53 C24 53 4 43 4 30 Z\" fill=\"#0e4b2b\" stroke=\"#d4af37\" stroke-width=\"2.5\"/>" +
                       "<path d=\"M16 18 L32 38 M32 18 L16 38\" stroke=\"#d4af37\" stroke-width=\"3\" stroke-linecap=\"round\"/>" +
                       "<rect x=\"22\" y=\"15\" width=\"4\" height=\"26\" fill=\"#f5e196\"/>" +
                       "<text x=\"24\" y=\"47\" text-anchor=\"middle\" font-size=\"7\" font-weight=\"bold\" fill=\"#f5e196\" font-family=\"Arial\">GC</text></svg>";
            }
            if (c.Contains("PL") || c.Contains("LOCAL") || c.Contains("PM"))
            {
                return "<svg width=\"48\" height=\"56\" viewBox=\"0 0 48 56\" xmlns=\"http://www.w3.org/2000/svg\">" +
                       "<path d=\"M4 10 L44 10 L44 30 C44 43 24 53 24 53 C24 53 4 43 4 30 Z\" fill=\"#0d3b8a\" stroke=\"#facc15\" stroke-width=\"2.5\"/>" +
                       "<rect x=\"10\" y=\"14\" width=\"28\" height=\"5\" fill=\"#facc15\"/>" +
                       "<circle cx=\"24\" cy=\"31\" r=\"8\" fill=\"#ffffff\" stroke=\"#facc15\" stroke-width=\"1.5\"/>" +
                       "<text x=\"24\" y=\"34\" text-anchor=\"middle\" font-size=\"8\" font-weight=\"bold\" fill=\"#0d3b8a\" font-family=\"Arial\">PMM</text></svg>";
            }
            return "<svg width=\"48\" height=\"56\" viewBox=\"0 0 48 56\" xmlns=\"http://www.w3.org/2000/svg\">" +
                   "<path d=\"M4 10 L44 10 L44 30 C44 43 24 53 24 53 C24 53 4 43 4 30 Z\" fill=\"#0d2b52\" stroke=\"#d4af37\" stroke-width=\"2.5\"/>" +
                   "<rect x=\"8\" y=\"14\" width=\"32\" height=\"4\" fill=\"#c60b1e\"/><rect x=\"8\" y=\"18\" width=\"32\" height=\"3\" fill=\"#ffc400\"/><rect x=\"8\" y=\"21\" width=\"32\" height=\"4\" fill=\"#c60b1e\"/>" +
                   "<circle cx=\"24\" cy=\"35\" r=\"8\" fill=\"none\" stroke=\"#d4af37\" stroke-width=\"2\"/>" +
                   "<text x=\"24\" y=\"38\" text-anchor=\"middle\" font-size=\"7.5\" font-weight=\"bold\" fill=\"#f5e196\" font-family=\"Arial\">CNP</text></svg>";
        }
    }
}
