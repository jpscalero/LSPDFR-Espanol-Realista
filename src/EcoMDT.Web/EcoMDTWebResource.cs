using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoMDT.Web
{
    /// <summary>Embedded CAD/MDT web terminal served on a background HttpListener thread (127.0.0.1:8787 by default).</summary>
    public sealed class EcoMDTWebResource : IEcoResource
    {
        private sealed class StreamEvent
        {
            public long Seq;
            public string Name;
            public string TimeUtc;
            public Dictionary<string, object> Data;
        }

        private sealed class ApiException : Exception
        {
            public ApiException(int status, string code, string message) : base(message) { Status = status; Code = code; }
            public int Status { get; private set; }
            public string Code { get; private set; }
        }

        private sealed class RateWindow
        {
            public DateTime StartUtc;
            public int Count;
        }

        private const int RateLimitRequests = 300;
        private const int RateLimitWindowSeconds = 10;
        private readonly object _sync = new object();
        private readonly object _rateSync = new object();
        private readonly Dictionary<string, RateWindow> _rate = new Dictionary<string, RateWindow>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentQueue<StreamEvent> _events = new ConcurrentQueue<StreamEvent>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private int _port = 8787;
        private string _bindAddress = "127.0.0.1";
        private bool _lanMode;
        private string _authToken = string.Empty;
        private int _maxBodyBytes = 65536;
        private int _eventsHistory = 200;
        private Dictionary<string, object> _penalCodeRoot = new Dictionary<string, object>();
        private HttpListener _listener;
        private Thread _listenerThread;
        private volatile bool _stopping;
        private long _eventSeq;
        private string _uiHtml = string.Empty;
        private string _uiCss = string.Empty;
        private string _uiJs = string.Empty;

        public string ResourceName { get { return "EcoMDT.Web"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public bool IsRunning { get { return _listener != null && _listener.IsListening && !_stopping; } }
        public int Port { get { return _port; } }
        public string BaseUrl
        {
            get
            {
                string host = "127.0.0.1";
                if (_lanMode && !string.IsNullOrWhiteSpace(_bindAddress) && _bindAddress != "0.0.0.0" && _bindAddress != "+") host = _bindAddress.Trim();
                return "http://" + host + ":" + _port.ToString(CultureInfo.InvariantCulture) + "/";
            }
        }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript("CREATE TABLE IF NOT EXISTS mdt_reports (id INTEGER PRIMARY KEY AUTOINCREMENT, title TEXT NOT NULL, body TEXT NOT NULL, author TEXT, created_at_utc TEXT NOT NULL);");
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<UnitStatusChangedEvent>(delegate(UnitStatusChangedEvent e) { PushEvent("unit.status", Data("unit", e.UnitId, "status", e.Status, "code", e.StatusCode)); });
            core.Events.Subscribe<AlprAlertEvent>(delegate(AlprAlertEvent e) { PushEvent("alpr.alert", Data("plate", e.Plate, "type", e.AlertType, "detail", e.Detail)); });
            core.Events.Subscribe<BoloCreatedEvent>(delegate(BoloCreatedEvent e) { PushEvent("bolo.created", Data("plate", e.Plate, "subject", e.Subject, "kind", e.Kind)); });
            core.Events.Subscribe<VerdictIssuedEvent>(delegate(VerdictIssuedEvent e) { PushEvent("justice.verdict", Data("caseNumber", e.CaseNumber, "verdict", e.Verdict, "defendant", e.Defendant)); });
            core.Events.Subscribe<EvidenceCollectedEvent>(delegate(EvidenceCollectedEvent e) { PushEvent("evidence.collected", Data("id", e.EvidenceId, "type", e.EvidenceType, "caseNumber", e.CaseNumber)); });
            core.Events.Subscribe<EvidenceLabCompletedEvent>(delegate(EvidenceLabCompletedEvent e) { PushEvent("evidence.lab", Data("jobId", e.JobId, "result", e.Result, "test", e.TestType)); });
            core.Events.Subscribe<SceneCreatedEvent>(delegate(SceneCreatedEvent e) { PushEvent("scene.created", Data("sceneId", e.SceneId, "type", e.SceneType, "zone", e.Zone, "agency", e.Agency)); });
            core.Events.Subscribe<CalloutStartedEvent>(delegate(CalloutStartedEvent e) { PushEvent("callout.started", Data("name", e.CalloutName, "type", e.CalloutType, "zone", e.Zone)); });
            core.Events.Subscribe<CalloutCompletedEvent>(delegate(CalloutCompletedEvent e) { PushEvent("callout.completed", Data("name", e.CalloutName, "result", e.Result)); });
            core.Events.Subscribe<NotificationEvent>(delegate(NotificationEvent e) { PushEvent("notification", Data("title", e.Title, "message", e.Message, "level", e.Level.ToString())); });
            core.Log.Info("EcoMDT.Web ready. URL: " + BaseUrl + " (LAN " + (_lanMode ? "on" : "off") + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            StopListener();
        }

        public void OnTick() { }

        private static Dictionary<string, object> Data(params object[] pairs)
        {
            Dictionary<string, object> data = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < pairs.Length; i += 2) data[Convert.ToString(pairs[i], CultureInfo.InvariantCulture)] = pairs[i + 1];
            return data;
        }

        private void PushEvent(string name, Dictionary<string, object> data)
        {
            StreamEvent evt = new StreamEvent
            {
                Seq = Interlocked.Increment(ref _eventSeq),
                Name = name ?? string.Empty,
                TimeUtc = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                Data = data ?? new Dictionary<string, object>()
            };
            _events.Enqueue(evt);
            while (_events.Count > Math.Max(10, _eventsHistory)) { StreamEvent removed; _events.TryDequeue(out removed); }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e == null || !e.Succeeded) return;
            ApplyConfig();
        }

        private void LoadContent()
        {
            object parsed = EcoContent.LoadJson(typeof(EcoMDTWebResource).Assembly, _core.ResourceDirectory, "data/penal_code.json", "EcoCore.Resources.EcoMDT.Web.data.penal_code.json");
            _penalCodeRoot = EcoJson.AsObject(parsed);
            _uiHtml = LoadText("web/index.html", "EcoCore.Resources.EcoMDT.Web.web.index.html", "<!DOCTYPE html><html><body><h1>EcoMDT</h1><p>UI no disponible.</p></body></html>");
            _uiCss = LoadText("web/app.css", "EcoCore.Resources.EcoMDT.Web.web.app.css", "body{font-family:sans-serif;background:#0c1014;color:#dbe5ee}");
            _uiJs = LoadText("web/app.js", "EcoCore.Resources.EcoMDT.Web.web.app.js", "/* app.js no disponible */");
        }

        private string LoadText(string relative, string embedded, string fallback)
        {
            try
            {
                if (_core != null && !string.IsNullOrEmpty(_core.ResourceDirectory))
                {
                    string disk = Path.Combine(_core.ResourceDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(disk)) return File.ReadAllText(disk, Encoding.UTF8);
                }
            }
            catch { }
            try
            {
                using (Stream stream = typeof(EcoMDTWebResource).Assembly.GetManifestResourceStream(embedded))
                {
                    if (stream != null) using (StreamReader reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
                }
            }
            catch { }
            return fallback;
        }

        private void ApplyConfig()
        {
            bool wasRunning = IsRunning;
            int oldPort = _port;
            bool oldLanMode = _lanMode;
            string oldBind = _bindAddress ?? string.Empty;
            _enabled = _config.GetBool("enabled", true);
            _port = _config.GetInt("port", 8787, 1024, 65535);
            _bindAddress = _config.GetString("bindAddress", "127.0.0.1").Trim();
            _lanMode = _config.GetBool("lanMode", false);
            _authToken = _config.GetString("authToken", string.Empty);
            _maxBodyBytes = _config.GetInt("maxBodyBytes", 65536, 512, 1048576);
            _eventsHistory = _config.GetInt("eventsHistory", 200, 10, 5000);

            if (!_enabled) { if (wasRunning) StopListener(); return; }
            bool prefixChanged = oldPort != _port || oldLanMode != _lanMode || !string.Equals(oldBind, _bindAddress ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            if (!wasRunning) StartListener();
            else if (prefixChanged) { StopListener(); StartListener(); }
        }

        private void StartListener()
        {
            lock (_sync)
            {
                if (_listener != null) return;
                if (_lanMode && string.IsNullOrWhiteSpace(_authToken))
                {
                    if (_core != null) _core.Log.Warn("EcoMDT.Web: lanMode=true requiere authToken; servidor no iniciado.");
                    return;
                }
                    string host = "127.0.0.1";
                if (_lanMode)
                {
                    string bind = (_bindAddress ?? string.Empty).Trim();
                    host = (bind == "0.0.0.0" || bind == "+") ? "+" : (bind.Length > 0 ? bind : "127.0.0.1");
                }
                string prefix = "http://" + host + ":" + _port.ToString(CultureInfo.InvariantCulture) + "/";
                try
                {
                    HttpListener listener = new HttpListener();
                    listener.Prefixes.Add(prefix);
                    listener.Start();
                    _listener = listener;
                    _stopping = false;
                    _listenerThread = new Thread(ListenerLoop) { IsBackground = true, Name = "EcoMDT.Web" };
                    _listenerThread.Start();
                }
                catch (Exception ex)
                {
                    if (_core != null) _core.Log.Warn("EcoMDT.Web no pudo iniciar en " + prefix + ": " + ex.Message);
                    try { if (_listener != null) _listener.Close(); } catch { }
                    _listener = null;
                }
            }
        }

        private void StopListener()
        {
            HttpListener listener;
            Thread thread;
            lock (_sync)
            {
                _stopping = true;
                listener = _listener;
                thread = _listenerThread;
                _listener = null;
                _listenerThread = null;
            }
            try { if (listener != null && listener.IsListening) listener.Stop(); } catch { }
            try { if (listener != null) listener.Close(); } catch { }
            lock (_rateSync) { _rate.Clear(); }
            try { if (thread != null && thread.IsAlive && thread != Thread.CurrentThread) thread.Join(1500); } catch { }
        }

        private void ListenerLoop()
        {
            while (!_stopping)
            {
                HttpListener listener = _listener;
                if (listener == null) break;
                HttpListenerContext context;
                try { context = listener.GetContext(); }
                catch (HttpListenerException) { if (_stopping) break; continue; }
                catch (ObjectDisposedException) { break; }
                catch (Exception) { if (_stopping) break; Thread.Sleep(50); continue; }
                try { HandleRequest(context); }
                catch (ApiException ex) { SafeError(context, ex.Status, ex.Code, ex.Message); }
                catch (Exception ex)
                {
                    if (_core != null) { try { _core.Log.Debug("EcoMDT.Web error de petición: " + ex.Message); } catch { } }
                    SafeError(context, 500, "internal_error", "Error interno del servidor.");
                }
            }
        }

        private void SafeError(HttpListenerContext context, int status, string code, string message)
        {
            try { WriteJson(context, status, Data("ok", false, "error", message, "code", code)); } catch { }
        }

        private void HandleRequest(HttpListenerContext context)
        {
            HttpListenerRequest request = context.Request;
            HttpListenerResponse response = context.Response;
            try
            {
                response.Headers["X-Content-Type-Options"] = "nosniff";
                response.Headers["Cache-Control"] = "no-store";
                response.Headers["X-Frame-Options"] = "DENY";
                response.Headers["Referrer-Policy"] = "no-referrer";
                response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
                response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
            }
            catch { }

            if (!AllowRequest(request))
            {
                WriteJson(context, 429, Data("ok", false, "error", "Demasiadas peticiones. Espera unos segundos.", "code", "rate_limited"));
                return;
            }

            string path = request.Url != null ? request.Url.AbsolutePath : "/";
            if (!string.IsNullOrEmpty(_authToken) && !IsAuthorized(request))
            {
                WriteJson(context, 401, Data("ok", false, "error", "Token requerido.", "code", "unauthorized"));
                return;
            }

            string method = (request.HttpMethod ?? "GET").ToUpperInvariant();
            if (method == "GET")
            {
                if (path == "/" || path == "/index.html") { WriteText(context, 200, "text/html; charset=utf-8", _uiHtml); return; }
                if (path == "/app.css") { WriteText(context, 200, "text/css; charset=utf-8", _uiCss); return; }
                if (path == "/app.js") { WriteText(context, 200, "application/javascript; charset=utf-8", _uiJs); return; }
                HandleGet(context, path);
                return;
            }
            if (method == "POST")
            {
                if (!IsJsonContentType(request))
                {
                    WriteJson(context, 415, Data("ok", false, "error", "Content-Type application/json requerido.", "code", "unsupported_media_type"));
                    return;
                }
                if (!IsSameOrigin(request))
                {
                    WriteJson(context, 403, Data("ok", false, "error", "Origen no permitido.", "code", "forbidden_origin"));
                    return;
                }
                HandlePost(context, path);
                return;
            }
            WriteJson(context, 405, Data("ok", false, "error", "Método no permitido.", "code", "method_not_allowed"));
        }

        private bool AllowRequest(HttpListenerRequest request)
        {
            string key = request.RemoteEndPoint != null ? request.RemoteEndPoint.Address.ToString() : "unknown";
            DateTime now = DateTime.UtcNow;
            lock (_rateSync)
            {
                RateWindow window;
                if (!_rate.TryGetValue(key, out window) || (now - window.StartUtc).TotalSeconds >= RateLimitWindowSeconds)
                {
                    _rate[key] = new RateWindow { StartUtc = now, Count = 1 };
                    return true;
                }
                window.Count++;
                return window.Count <= RateLimitRequests;
            }
        }

        private static bool IsJsonContentType(HttpListenerRequest request)
        {
            string contentType = request.ContentType ?? string.Empty;
            int semicolon = contentType.IndexOf(';');
            if (semicolon >= 0) contentType = contentType.Substring(0, semicolon);
            return string.Equals(contentType.Trim(), "application/json", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSameOrigin(HttpListenerRequest request)
        {
            string host = request.Headers["Host"] ?? string.Empty;
            string origin = request.Headers["Origin"];
            if (!string.IsNullOrEmpty(origin))
            {
                Uri uri;
                return Uri.TryCreate(origin, UriKind.Absolute, out uri) && string.Equals(uri.Authority, host, StringComparison.OrdinalIgnoreCase);
            }
            string referer = request.Headers["Referer"];
            if (!string.IsNullOrEmpty(referer))
            {
                Uri uri;
                return Uri.TryCreate(referer, UriKind.Absolute, out uri) && string.Equals(uri.Authority, host, StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }

        private bool IsAuthorized(HttpListenerRequest request)
        {
            string header = request.Headers["X-Eco-Token"];
            return !string.IsNullOrEmpty(header) && FixedEquals(header, _authToken);
        }

        private static bool FixedEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private void HandleGet(HttpListenerContext context, string path)
        {
            string query = context.Request.QueryString["q"] ?? string.Empty;
            string plate = context.Request.QueryString["plate"] ?? string.Empty;
            switch (path)
            {
                case "/api/status":
                    WriteJson(context, 200, Data("status", "ok", "resource", ResourceName, "version", Version.ToString(), "profile", _core.Profile.Id, "port", _port, "timeUtc", DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
                    return;
                case "/api/citizens":
                    WriteJson(context, 200, Data("citizens", QueryList("SELECT identifier, full_name, license_status, license_points FROM rms_citizens WHERE (@q = '' OR full_name LIKE @q OR identifier LIKE @q) ORDER BY id DESC LIMIT 50", EcoParams.From(new { q = LikeTerm(query) }))));
                    return;
                case "/api/vehicles":
                    WriteJson(context, 200, Data("vehicles", QueryList("SELECT plate, owner_identifier, model, color, year, status FROM rms_vehicles WHERE (@q = '' OR plate LIKE @q OR owner_identifier LIKE @q) ORDER BY plate LIMIT 50", EcoParams.From(new { q = LikeTerm(plate) }))));
                    return;
                case "/api/calls":
                    WriteJson(context, 200, Data("calls", QueryList("SELECT call_id, title, description, priority, location, status, outcome, created_at_utc, closed_at_utc FROM dispatch_calls ORDER BY call_id DESC LIMIT 50")));
                    return;
                case "/api/callouts":
                    WriteJson(context, 200, Data("callouts", QueryList("SELECT id, callout_name, callout_type, agency, zone, location, status, result, started_at_utc, completed_at_utc FROM callout_history ORDER BY id DESC LIMIT 50")));
                    return;
                case "/api/penal-code":
                    WriteJson(context, 200, BuildPenalCode());
                    return;
                case "/api/reports":
                    WriteJson(context, 200, Data("reports", QueryList("SELECT id, title, body, author, created_at_utc FROM mdt_reports ORDER BY id DESC LIMIT 50")));
                    return;
                case "/api/evidence":
                    WriteJson(context, 200, Data("evidence", QueryList("SELECT id, evidence_type, case_number, location, officer, field_test_result, status, created_at_utc FROM ev_items ORDER BY id DESC LIMIT 50")));
                    return;
                case "/api/cases":
                    WriteJson(context, 200, Data("cases", QueryList("SELECT id, case_number, defendant, status, verdict, fine, points, jail_seconds, bail, legal_basis, created_at_utc, verdict_at_utc FROM justice_cases ORDER BY id DESC LIMIT 50")));
                    return;
                case "/api/bodycam":
                    WriteJson(context, 200, Data("recordings", QueryList("SELECT id, camera_id, officer, reason, status, pre_buffer_seconds, started_at_utc, ended_at_utc FROM cam_recordings ORDER BY id DESC LIMIT 50")));
                    return;
                case "/api/emergency/incidents":
                    WriteJson(context, 200, Data("incidents", QueryList("SELECT id, ref_id, service, state, unit_id, distance_m, ped_is_dead, pos_x, pos_y, pos_z, reason, created_at_utc, updated_at_utc FROM emergency_incidents ORDER BY id DESC LIMIT 50")));
                    return;
                case "/api/events/stream":
                    HandleEventsStream(context);
                    return;
                default:
                    WriteJson(context, 404, Data("ok", false, "error", "Ruta no encontrada.", "code", "not_found"));
                    return;
            }
        }

        private Dictionary<string, object> BuildPenalCode()
        {
            string profileId = _core != null && _core.Profile != null ? _core.Profile.Id : "us_sa";
            Dictionary<string, object> profiles = EcoJson.AsObject(_penalCodeRoot.ContainsKey("profiles") ? _penalCodeRoot["profiles"] : null);
            object charges;
            if (!profiles.TryGetValue(profileId, out charges)) profiles.TryGetValue("us_sa", out charges);
            return Data("profile", profileId, "charges", charges ?? new List<object>());
        }

        private void HandleEventsStream(HttpListenerContext context)
        {
            long since;
            long.TryParse(context.Request.QueryString["since"] ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out since);
            List<object> events = new List<object>();
            foreach (StreamEvent evt in _events)
            {
                if (evt.Seq <= since) continue;
                events.Add(Data("seq", evt.Seq, "name", evt.Name, "timeUtc", evt.TimeUtc, "data", evt.Data));
            }
            WriteJson(context, 200, Data("latest", Interlocked.Read(ref _eventSeq), "events", events));
        }

        private void HandlePost(HttpListenerContext context, string path)
        {
            Dictionary<string, object> body = ReadJsonBody(context);
            switch (path)
            {
                case "/api/reports": PostReport(context, body); return;
                case "/api/unit/status": PostUnitStatus(context, body); return;
                case "/api/bolos": PostBolo(context, body); return;
                case "/api/warrants": PostWarrant(context, body); return;
                case "/api/evidence/collect": PostEvidenceCollect(context, body); return;
                case "/api/emergency/request": PostEmergencyRequest(context, body); return;
                case "/api/emergency/cancel": PostEmergencyCancel(context, body); return;
                default:
                    WriteJson(context, 404, Data("ok", false, "error", "Ruta no encontrada.", "code", "not_found"));
                    return;
            }
        }

        private Dictionary<string, object> ReadJsonBody(HttpListenerContext context)
        {
            HttpListenerRequest request = context.Request;
            if (request.ContentLength64 > _maxBodyBytes) throw new ApiException(413, "payload_too_large", "Cuerpo de petición demasiado grande.");
            string text;
            using (StreamReader reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8))
            {
                char[] buffer = new char[Math.Min(_maxBodyBytes + 1, 32768)];
                StringBuilder sb = new StringBuilder();
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    sb.Append(buffer, 0, read);
                    if (sb.Length > _maxBodyBytes) throw new ApiException(413, "payload_too_large", "Cuerpo de petición demasiado grande.");
                }
                text = sb.ToString();
            }
            if (string.IsNullOrWhiteSpace(text)) throw new ApiException(400, "invalid_json", "Cuerpo JSON vacío.");
            object parsed;
            if (!EcoJson.TryParse(text, out parsed)) throw new ApiException(400, "invalid_json", "JSON no válido.");
            Dictionary<string, object> obj = parsed as Dictionary<string, object>;
            if (obj == null) throw new ApiException(400, "invalid_json", "Se esperaba un objeto JSON.");
            return obj;
        }

        private void PostReport(HttpListenerContext context, Dictionary<string, object> body)
        {
            string title = Require(EcoJson.GetString(body, "title").Trim(), "title", 1, 200);
            string text = Require(EcoJson.GetString(body, "body", EcoJson.GetString(body, "notes")).Trim(), "body", 1, 20000);
            string author = EcoJson.GetString(body, "author", "MDT").Trim();
            if (author.Length > 80) author = author.Substring(0, 80);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            long id;
            using (IEcoTransaction tx = _core.Database.BeginTransaction())
            {
                tx.Execute("INSERT INTO mdt_reports (title, body, author, created_at_utc) VALUES (@title, @body, @author, @now)",
                    EcoParams.From(new { title = title, body = text, author = string.IsNullOrEmpty(author) ? "MDT" : author, now = now }));
                id = tx.Scalar<long>("SELECT last_insert_rowid()");
                tx.Commit();
            }
            PushEvent("report.created", Data("id", id, "title", title, "author", author));
            WriteJson(context, 201, Data("ok", true, "id", id));
        }

        private void PostUnitStatus(HttpListenerContext context, Dictionary<string, object> body)
        {
            string status = EcoJson.GetString(body, "status").Trim();
            if (status.Length == 0 || status.Length > 40) throw new ApiException(400, "invalid_status", "Estado de unidad no válido.");
            string canonical = CanonicalStatus(status);
            if (canonical == null) throw new ApiException(400, "invalid_status", "Estado desconocido. Usa OffDuty, OnDuty, Available, Busy, EnRoute, OnScene, Code4 o Panic.");
            string code = _core.Profile.GetDutyCode(canonical);
            IEcoEventBus events = _core.Events;
            EcoMainThread.Post(delegate { events.Publish(new UnitStatusChangedEvent("MDT", canonical, code, string.Empty)); });
            WriteJson(context, 200, Data("ok", true, "status", canonical, "code", code));
        }

        private static string CanonicalStatus(string status)
        {
            string value = status.Trim();
            string[] statuses = { "OffDuty", "OnDuty", "Available", "Busy", "EnRoute", "OnScene", "Code4", "Panic" };
            string[] codes = { "10-42", "10-41", "10-8", "10-6", "10-97", "10-23", "10-4", "10-99" };
            for (int i = 0; i < statuses.Length; i++)
                if (string.Equals(statuses[i], value, StringComparison.OrdinalIgnoreCase) || string.Equals(codes[i], value, StringComparison.OrdinalIgnoreCase)) return statuses[i];
            return null;
        }

        private void PostBolo(HttpListenerContext context, Dictionary<string, object> body)
        {
            string kind = Limit(EcoJson.GetString(body, "kind", "Vehicle"), 60);
            string subject = Limit(EcoJson.GetString(body, "subject"), 120);
            string plate = Limit(EcoJson.GetString(body, "plate"), 24).ToUpperInvariant();
            string description = Limit(EcoJson.GetString(body, "description"), 1000);
            if (subject.Length == 0 && plate.Length == 0 && description.Length == 0) throw new ApiException(400, "invalid_bolo", "Indica al menos matrícula, sujeto o descripción.");
            string agency = Limit(EcoJson.GetString(body, "agency"), 40);
            string zone = Limit(EcoJson.GetString(body, "zone"), 80);
            string priority = Limit(EcoJson.GetString(body, "priority", "Medium"), 20);
            IEcoEventBus boloEvents = _core.Events;
            EcoMainThread.Post(delegate { boloEvents.Publish(new BoloCreatedEvent(kind, subject, plate, description, agency, zone, priority)); });
            WriteJson(context, 201, Data("ok", true));
        }

        private void PostWarrant(HttpListenerContext context, Dictionary<string, object> body)
        {
            string identifier = Limit(EcoJson.GetString(body, "identifier"), 60).Trim().ToUpperInvariant();
            string charge = Limit(EcoJson.GetString(body, "charge"), 300);
            if (identifier.Length == 0 || charge.Length == 0) throw new ApiException(400, "invalid_warrant", "identifier y charge son obligatorios.");
            string subjectName = Limit(EcoJson.GetString(body, "subjectName"), 120);
            string warrantAgency = Limit(EcoJson.GetString(body, "agency"), 40);
            string caseNumber = Limit(EcoJson.GetString(body, "caseNumber"), 60);
            IEcoEventBus warrantEvents = _core.Events;
            EcoMainThread.Post(delegate { warrantEvents.Publish(new WarrantIssuedEvent(identifier, subjectName, charge, warrantAgency, caseNumber)); });
            WriteJson(context, 201, Data("ok", true));
        }

        private void PostEmergencyRequest(HttpListenerContext context, Dictionary<string, object> body)
        {
            string serviceText = Limit(EcoJson.GetString(body, "service"), 20).Trim();
            EmergencyService service;
            if (string.IsNullOrEmpty(serviceText) || !Enum.TryParse<EmergencyService>(serviceText, true, out service))
                throw new ApiException(400, "invalid_service", "Servicio no válido. Usa police, fire, ems, forensics o tow.");
            string reason = Limit(EcoJson.GetString(body, "reason"), 200);
            bool pedIsDead = string.Equals(Limit(EcoJson.GetString(body, "pedIsDead", "false"), 10), "true", StringComparison.OrdinalIgnoreCase);
            bool multiple = string.Equals(Limit(EcoJson.GetString(body, "multipleCasualties", "false"), 10), "true", StringComparison.OrdinalIgnoreCase);
            EcoVector3 position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
            object v;
            double x, y, z;
            if (body.TryGetValue("x", out v) && v != null && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                && body.TryGetValue("y", out v) && v != null && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
            {
                z = position.Z;
                if (body.TryGetValue("z", out v) && v != null) double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out z);
                position = new EcoVector3(x, y, z);
            }
            IEcoEventBus events = _core.Events;
            EmergencyServiceRequestedEvent evt = new EmergencyServiceRequestedEvent(service, reason, position, pedIsDead, multiple);
            EcoMainThread.Post(delegate { events.Publish(evt); });
            WriteJson(context, 202, Data("ok", true, "queued", true, "service", service.ToString()));
        }

        private void PostEmergencyCancel(HttpListenerContext context, Dictionary<string, object> body)
        {
            object raw;
            long incidentId = 0;
            if (!body.TryGetValue("incidentId", out raw) || raw == null
                || !long.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out incidentId) || incidentId <= 0)
                throw new ApiException(400, "invalid_incident", "incidentId numérico obligatorio.");
            string reason = Limit(EcoJson.GetString(body, "reason", "mdt"), 200);
            IEcoEventBus events = _core.Events;
            EmergencyServiceCancelledEvent evt = new EmergencyServiceCancelledEvent(incidentId, reason);
            EcoMainThread.Post(delegate { events.Publish(evt); });
            WriteJson(context, 200, Data("ok", true, "queued", true, "incidentId", incidentId));
        }

        private void PostEvidenceCollect(HttpListenerContext context, Dictionary<string, object> body)
        {
            string type = Limit(EcoJson.GetString(body, "evidenceType"), 50).Trim();
            string caseNumber = Limit(EcoJson.GetString(body, "caseNumber"), 60).Trim();
            string location = Limit(EcoJson.GetString(body, "location"), 160).Trim();
            if (type.Length == 0 || caseNumber.Length == 0) throw new ApiException(400, "invalid_evidence", "evidenceType y caseNumber son obligatorios.");
            string commandArg = "collect " + type + " " + caseNumber + (location.Length > 0 ? " " + location : string.Empty);
            IEcoEventBus evidenceEvents = _core.Events;
            EcoMainThread.Post(delegate { evidenceEvents.Publish(new ConsoleCommandEvent("evidence", commandArg)); });
            WriteJson(context, 202, Data("ok", true, "queued", true));
        }

        private string Require(string value, string field, int min, int max)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < min) throw new ApiException(400, "validation_error", "Campo obligatorio: " + field);
            if (value.Length > max) throw new ApiException(400, "validation_error", "Campo demasiado largo: " + field);
            return value;
        }

        private static string Limit(string value, int max)
        {
            string text = (value ?? string.Empty).Trim();
            return text.Length > max ? text.Substring(0, max) : text;
        }

        private static string LikeTerm(string value)
        {
            string clean = (value ?? string.Empty).Trim().Replace("%", string.Empty).Replace("_", string.Empty);
            return clean.Length == 0 ? string.Empty : "%" + clean + "%";
        }

        private List<Dictionary<string, object>> QueryList(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            List<Dictionary<string, object>> result = new List<Dictionary<string, object>>();
            try
            {
                IReadOnlyList<EcoRow> rows = _core.Database.Query(sql, parameters);
                for (int i = 0; i < rows.Count; i++)
                {
                    Dictionary<string, object> item = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (KeyValuePair<string, object> pair in rows[i].Values) item[pair.Key] = pair.Value;
                    result.Add(item);
                }
            }
            catch { }
            return result;
        }

        private void WriteJson(HttpListenerContext context, int status, Dictionary<string, object> payload)
        {
            WriteText(context, status, "application/json; charset=utf-8", EcoJson.Serialize(payload));
        }

        private void WriteText(HttpListenerContext context, int status, string contentType, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            HttpListenerResponse response = context.Response;
            response.StatusCode = status;
            response.ContentType = contentType;
            response.ContentEncoding = Encoding.UTF8;
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes, 0, bytes.Length);
            response.OutputStream.Close();
        }
    }
}
