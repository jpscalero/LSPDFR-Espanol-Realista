(function () {
  "use strict";
  var tokenInput = document.getElementById("authTokenInput");
  var token = "";
  try {
    token = sessionStorage.getItem("ecomdt_token") || "";
    if (tokenInput) tokenInput.value = token;
  } catch (e) {}

  var lastEventSeq = 0;
  var eventLog = [];
  var penalCharges = [];
  var selectedChargeCodes = {};

  if (tokenInput) {
    tokenInput.addEventListener("change", function () {
      token = tokenInput.value.trim();
      try { sessionStorage.setItem("ecomdt_token", token); } catch (e) {}
      loadDashboard();
    });
  }

  function api(path, options) {
    options = options || {};
    var headers = options.headers || {};
    if (token) headers["X-Eco-Token"] = token;
    if (options.body) headers["Content-Type"] = "application/json";
    return fetch(path, { method: options.method || "GET", headers: headers, body: options.body })
      .then(function (response) {
        return response.text().then(function (text) {
          var data = null;
          try { data = text ? JSON.parse(text) : null; } catch (e) { data = { raw: text }; }
          if (!response.ok) throw new Error((data && data.error) || ("HTTP " + response.status));
          return data;
        });
      });
  }

  function esc(value) {
    return String(value === null || value === undefined ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
  }

  function renderTable(container, rows, columns) {
    var el = document.getElementById(container);
    if (!rows || !rows.length) { el.innerHTML = '<div class="empty">Sin resultados.</div>'; return; }
    var html = "<table><thead><tr>";
    columns.forEach(function (c) { html += "<th>" + esc(c[1]) + "</th>"; });
    html += "</tr></thead><tbody>";
    rows.forEach(function (row) {
      html += "<tr>";
      columns.forEach(function (c) { html += "<td>" + esc(row[c[0]]) + "</td>"; });
      html += "</tr>";
    });
    html += "</tbody></table>";
    el.innerHTML = html;
  }

  function renderPenalCode(charges) {
    penalCharges = charges || [];
    var el = document.getElementById("penalResult");
    if (!penalCharges.length) { el.innerHTML = '<div class="empty">Sin cargos cargados.</div>'; updatePenalTotals(); return; }
    var html = "<table><thead><tr><th>Sel.</th><th>Código</th><th>Delito</th><th>Clase</th><th>Multa</th><th>Puntos</th><th>Prisión (s)</th><th>Fianza</th></tr></thead><tbody>";
    penalCharges.forEach(function (c, i) {
      var code = c.code || String(i);
      var checked = selectedChargeCodes[code] ? " checked" : "";
      html += "<tr>" +
        '<td><input type="checkbox" class="chk" data-charge-code="' + esc(code) + '"' + checked + " /></td>" +
        "<td>" + esc(c.code) + "</td>" +
        "<td>" + esc(c.name) + "</td>" +
        "<td>" + esc(c.class) + "</td>" +
        "<td>" + esc(c.fine) + "</td>" +
        "<td>" + esc(c.points) + "</td>" +
        "<td>" + esc(c.jailSeconds) + "</td>" +
        "<td>" + esc(c.bail) + "</td></tr>";
    });
    html += "</tbody></table>";
    el.innerHTML = html;
    el.querySelectorAll("input[data-charge-code]").forEach(function (box) {
      box.addEventListener("change", function () {
        var code = box.getAttribute("data-charge-code");
        if (box.checked) selectedChargeCodes[code] = true;
        else delete selectedChargeCodes[code];
        updatePenalTotals();
      });
    });
    updatePenalTotals();
  }

  function computeSelectedCharges() {
    var count = 0, fine = 0, points = 0, jail = 0, bail = 0, lines = [];
    penalCharges.forEach(function (c) {
      if (!selectedChargeCodes[c.code]) return;
      count++;
      fine += Number(c.fine || 0);
      points += Number(c.points || 0);
      jail += Number(c.jailSeconds || 0);
      bail += Number(c.bail || 0);
      lines.push("- " + c.code + " " + c.name + " (multa " + (c.fine || 0) + ", puntos " + (c.points || 0) + ")");
    });
    return { count: count, fine: fine, points: points, jail: jail, bail: bail, lines: lines };
  }

  function updatePenalTotals() {
    var t = computeSelectedCharges();
    document.getElementById("calcCount").textContent = String(t.count);
    document.getElementById("calcFine").textContent = String(t.fine);
    document.getElementById("calcPoints").textContent = String(t.points);
    document.getElementById("calcJail").textContent = String(t.jail);
    document.getElementById("calcBail").textContent = String(t.bail);
  }

  function renderEvents(events) {
    var el = document.getElementById("eventsResult");
    if (!events.length) { el.innerHTML = '<div class="empty">Sin eventos todavía.</div>'; return; }
    var html = '<table><thead><tr><th>#</th><th>Hora</th><th>Evento</th><th>Datos</th></tr></thead><tbody>';
    events.slice().reverse().forEach(function (e) {
      html += "<tr><td>" + esc(e.seq) + "</td><td>" + esc((e.timeUtc || "").substring(11, 19)) + "</td><td>" + esc(e.name) + "</td><td><code>" + esc(JSON.stringify(e.data)) + "</code></td></tr>";
    });
    html += "</tbody></table>";
    el.innerHTML = html;
  }

  function loadDashboard() {
    api("/api/status").then(function (s) {
      document.getElementById("connection").textContent = "Conectado · " + s.profile + " · puerto " + s.port;
      document.getElementById("connection").className = "status";
      document.getElementById("statusCards").innerHTML =
        '<div class="card"><div class="k">Recurso</div><div class="v">' + esc(s.resource) + "</div></div>" +
        '<div class="card"><div class="k">Perfil regional</div><div class="v">' + esc(s.profile) + "</div></div>" +
        '<div class="card"><div class="k">Puerto</div><div class="v">' + esc(s.port) + "</div></div>" +
        '<div class="card"><div class="k">Hora UTC</div><div class="v">' + esc((s.timeUtc || "").substring(11, 19)) + "</div></div>";
    }).catch(function (error) {
      document.getElementById("connection").textContent = "Sin conexión: " + error.message;
      document.getElementById("connection").className = "status off";
    });
  }

  function activateTab(name) {
    document.querySelectorAll("#tabs button").forEach(function (b) {
      b.classList.toggle("active", b.getAttribute("data-tab") === name);
    });
    document.querySelectorAll("main .panel").forEach(function (p) {
      p.classList.toggle("active", p.id === "tab-" + name);
    });
    loadTab(name);
  }

  function loadTab(name) {
    if (name === "dashboard") { loadDashboard(); return; }
    if (name === "citizens") {
      var q = encodeURIComponent(document.getElementById("citizenQuery").value || "");
      api("/api/citizens?q=" + q).then(function (r) { renderTable("citizensResult", r.citizens, [["identifier", "Documento"], ["full_name", "Nombre"], ["license_status", "Licencia"], ["license_points", "Puntos"]]); }).catch(showError("citizensResult"));
    } else if (name === "vehicles") {
      var plate = encodeURIComponent(document.getElementById("plateQuery").value || "");
      api("/api/vehicles?plate=" + plate).then(function (r) { renderTable("vehiclesResult", r.vehicles, [["plate", "Matrícula"], ["owner_identifier", "Propietario"], ["model", "Modelo"], ["color", "Color"], ["year", "Año"], ["status", "Estado"]]); }).catch(showError("vehiclesResult"));
    } else if (name === "calls") {
      api("/api/calls").then(function (r) { renderTable("callsResult", r.calls, [["call_id", "ID"], ["title", "Título"], ["priority", "Prioridad"], ["location", "Ubicación"], ["status", "Estado"]]); }).catch(showError("callsResult"));
    } else if (name === "callouts") {
      api("/api/callouts").then(function (r) { renderTable("calloutsResult", r.callouts, [["id", "ID"], ["callout_name", "Callout"], ["agency", "Agencia"], ["zone", "Zona"], ["status", "Estado"], ["result", "Resultado"]]); }).catch(showError("calloutsResult"));
    } else if (name === "penal") {
      api("/api/penal-code").then(function (r) { renderPenalCode(r.charges || []); }).catch(showError("penalResult"));
    } else if (name === "reports") {
      api("/api/reports").then(function (r) { renderTable("reportsResult", r.reports, [["id", "ID"], ["title", "Título"], ["author", "Agente"], ["body", "Contenido"], ["created_at_utc", "Fecha"]]); }).catch(showError("reportsResult"));
    } else if (name === "evidence") {
      api("/api/evidence").then(function (r) { renderTable("evidenceResult", r.evidence, [["id", "ID"], ["evidence_type", "Tipo"], ["case_number", "Caso"], ["field_test_result", "Test"], ["status", "Estado"]]); }).catch(showError("evidenceResult"));
    } else if (name === "cases") {
      api("/api/cases").then(function (r) { renderTable("casesResult", r.cases, [["case_number", "Caso"], ["defendant", "Acusado"], ["status", "Estado"], ["verdict", "Veredicto"], ["fine", "Multa"], ["points", "Puntos"]]); }).catch(showError("casesResult"));
    } else if (name === "bodycam") {
      api("/api/bodycam").then(function (r) { renderTable("bodycamResult", r.recordings, [["id", "ID"], ["camera_id", "Cámara"], ["officer", "Agente"], ["reason", "Motivo"], ["status", "Estado"], ["started_at_utc", "Inicio"]]); }).catch(showError("bodycamResult"));
    } else if (name === "events") { pollEvents(); }
  }

  function showError(container) {
    return function (error) { document.getElementById(container).innerHTML = '<div class="empty">Error: ' + esc(error.message) + "</div>"; };
  }

  function pollEvents() {
    api("/api/events/stream?since=" + lastEventSeq).then(function (r) {
      var incoming = r.events || [];
      if (incoming.length) {
        incoming.forEach(function (item) { eventLog.push(item); });
        if (eventLog.length > 200) eventLog = eventLog.slice(eventLog.length - 200);
      }
      if (typeof r.latest === "number" && r.latest > lastEventSeq) lastEventSeq = r.latest;
      renderEvents(eventLog);
    }).catch(showError("eventsResult"));
  }

  document.getElementById("tabs").addEventListener("click", function (event) {
    var button = event.target.closest("button[data-tab]");
    if (!button) return;
    activateTab(button.getAttribute("data-tab"));
  });
  document.getElementById("searchCitizens").addEventListener("click", function () { loadTab("citizens"); });
  document.getElementById("searchVehicles").addEventListener("click", function () { loadTab("vehicles"); });
  document.getElementById("setStatusBtn").addEventListener("click", function () {
    var status = document.getElementById("unitStatus").value;
    var msg = document.getElementById("unitStatusMsg");
    api("/api/unit/status", { method: "POST", body: JSON.stringify({ status: status }) })
      .then(function (r) { msg.textContent = "Actualizado: " + r.status + " (" + (r.code || "") + ")"; loadDashboard(); })
      .catch(function (e) { msg.textContent = "Error: " + e.message; });
  });
  document.getElementById("sendBolo").addEventListener("click", function () {
    var payload = {
      kind: document.getElementById("boloKind").value,
      plate: document.getElementById("boloPlate").value.trim(),
      subject: document.getElementById("boloSubject").value.trim(),
      zone: document.getElementById("boloZone").value.trim(),
      priority: document.getElementById("boloPriority").value,
      description: document.getElementById("boloDescription").value.trim()
    };
    var msg = document.getElementById("boloStatus");
    api("/api/bolos", { method: "POST", body: JSON.stringify(payload) })
      .then(function () { msg.textContent = "BOLO publicado (ALPR actualizado)."; document.getElementById("boloDescription").value = ""; })
      .catch(function (e) { msg.textContent = "Error: " + e.message; });
  });
  document.getElementById("sendWarrant").addEventListener("click", function () {
    var payload = {
      identifier: document.getElementById("warrantIdentifier").value.trim(),
      subjectName: document.getElementById("warrantSubject").value.trim(),
      charge: document.getElementById("warrantCharge").value.trim(),
      caseNumber: document.getElementById("warrantCase").value.trim()
    };
    var msg = document.getElementById("warrantStatus");
    api("/api/warrants", { method: "POST", body: JSON.stringify(payload) })
      .then(function () { msg.textContent = "Orden emitida."; document.getElementById("warrantCharge").value = ""; })
      .catch(function (e) { msg.textContent = "Error: " + e.message; });
  });
  document.getElementById("calcReset").addEventListener("click", function () {
    selectedChargeCodes = {};
    renderPenalCode(penalCharges);
  });
  document.getElementById("calcCopy").addEventListener("click", function () {
    var t = computeSelectedCharges();
    if (!t.count) return;
    var summary = "Cargos (" + t.count + ") | Multa: " + t.fine + " | Puntos: " + t.points + " | Prisión: " + t.jail + "s | Fianza: " + t.bail + "\n" + t.lines.join("\n");
    var body = document.getElementById("reportBody");
    body.value = (body.value ? body.value + "\n\n" : "") + summary;
    activateTab("reports");
  });
  document.getElementById("sendReport").addEventListener("click", function () {
    var title = document.getElementById("reportTitle").value.trim();
    var body = document.getElementById("reportBody").value.trim();
    var author = document.getElementById("reportAuthor").value.trim() || "MDT";
    if (!title || !body) { document.getElementById("reportStatus").textContent = "Título y contenido obligatorios."; return; }
    api("/api/reports", { method: "POST", body: JSON.stringify({ title: title, body: body, author: author }) })
      .then(function () {
        document.getElementById("reportStatus").textContent = "Informe enviado.";
        document.getElementById("reportTitle").value = ""; document.getElementById("reportBody").value = "";
        loadTab("reports");
      }).catch(function (e) { document.getElementById("reportStatus").textContent = "Error: " + e.message; });
  });
  document.getElementById("collectEvidence").addEventListener("click", function () {
    var type = document.getElementById("evidenceType").value.trim();
    var caseNumber = document.getElementById("evidenceCase").value.trim();
    var location = document.getElementById("evidenceLocation").value.trim();
    if (!type || !caseNumber) { alert("Tipo y nº de caso obligatorios."); return; }
    api("/api/evidence/collect", { method: "POST", body: JSON.stringify({ evidenceType: type, caseNumber: caseNumber, location: location }) })
      .then(function () { loadTab("evidence"); }).catch(function (e) { alert("Error: " + e.message); });
  });

  loadDashboard();
  setInterval(function () {
    var active = document.querySelector("#tabs button.active");
    if (!active) return;
    var name = active.getAttribute("data-tab");
    if (name === "dashboard" || name === "calls" || name === "callouts" || name === "events") loadTab(name);
  }, 5000);
})();
