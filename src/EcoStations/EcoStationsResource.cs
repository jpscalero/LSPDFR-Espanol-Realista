using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoStations
{
    /// <summary>Station services use published events and parameterized reads.</summary>
    public sealed class EcoStationsResource : IEcoResource
    {
        private sealed class Point
        {
            public string Type, Label;
            public EcoVector3 Position;
            public double Radius;
        }
        private sealed class Station
        {
            public string Id, Agency, Name, NameEs, Zone;
            public bool Enabled;
            public EcoVector3? Staff, Spawn;
            public readonly List<Point> Points = new List<Point>();
        }

        private static readonly HashSet<string> Types = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "duty", "locker", "garage", "evidence", "interview", "cells", "ops", "office", "mdt", "entrance" };
        private readonly HashSet<string> Models = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "police", "police2", "police3", "policeb", "polmav", "fbi", "fbi2", "sheriff", "sheriff2" };
        private readonly List<Station> _stations = new List<Station>();
        private readonly Dictionary<string, int> _blips = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _staff = new Dictionary<string, int>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private IDisposable _subscription;
        private EcoKey _key = EcoKey.F6;
        private bool _enabled, _showBlips, _ambient, _spanish, _markers;
        private int _maxAmbientPeds = 6;
        private EcoVector3? _markerPosition;
        private Station _nearStation;
        private Point _nearPoint;
        private DateTime _scan = DateTime.MinValue, _lastUse = DateTime.MinValue;
        private int _vehicle;
        public string ResourceName { get { return "EcoStations"; } }
        public Version Version { get { return new Version(2, 0, 0); } }
        public int StationCount { get { return _stations.Count; } }

        public void OnLoad(IEcoCore core)
        {
            _core = core ?? throw new ArgumentNullException("core");
            _config = core.Config;
            core.Database.ExecuteScript(@"CREATE TABLE IF NOT EXISTS station_interactions (
                id INTEGER PRIMARY KEY AUTOINCREMENT, station_id TEXT NOT NULL, agency TEXT NOT NULL,
                point_type TEXT NOT NULL, interacted_at_utc TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS station_custody_log (
                id INTEGER PRIMARY KEY AUTOINCREMENT, station_id TEXT NOT NULL, case_number TEXT NOT NULL,
                booked_at_utc TEXT NOT NULL, UNIQUE(station_id, case_number));");
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            _subscription = core.Events.Subscribe<ConsoleCommandEvent>(OnCommand);
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            if (_subscription != null) _subscription.Dispose();
            ReleaseWorld();
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) { ReleaseWorld(); ApplyConfig(); }
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _key = EcoKeys.Parse(_config.GetString("quickKey", "F6"), EcoKey.F6);
            _showBlips = _config.GetBool("showBlips", true);
            _ambient = _config.GetBool("ambientStaff", true);
            _maxAmbientPeds = _config.GetInt("maxAmbientPeds", 6, 0, 6);
            _markers = _config.GetBool("showMarkers", true);
            _spanish = _config.GetString("stationLocale", "es_es") == "es_es";
            Models.Clear();
            foreach (string model in _config.GetStringList("garageModels")) if (!string.IsNullOrWhiteSpace(model)) Models.Add(model.Trim());
            if (Models.Count == 0)
                foreach (string model in new[] { "police", "police2", "police3", "policeb", "polmav", "fbi", "fbi2", "sheriff", "sheriff2" }) Models.Add(model);
        }

        private static EcoVector3 ReadPosition(Dictionary<string, object> p)
        {
            return new EcoVector3(EcoJson.GetDouble(p, "x", double.NaN),
                EcoJson.GetDouble(p, "y", double.NaN), EcoJson.GetDouble(p, "z", double.NaN));
        }

        public static bool IsValidPoint(double x, double y, double z)
        {
            return !double.IsNaN(x) && !double.IsNaN(y) && !double.IsNaN(z) &&
                !double.IsInfinity(x) && !double.IsInfinity(y) && !double.IsInfinity(z) &&
                Math.Abs(x) <= 6000 && y >= -6000 && y <= 8000 && z >= -500 && z <= 2000 &&
                !(Math.Abs(x) < .001 && Math.Abs(y) < .001);
        }

        private static bool Valid(EcoVector3 p) { return IsValidPoint(p.X, p.Y, p.Z); }

        private void LoadContent()
        {
            object parsed = EcoContent.LoadJson(typeof(EcoStationsResource).Assembly, _core.ResourceDirectory,
                "data/stations.json", "EcoCore.Resources.EcoStations.data.stations.json");
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            _stations.Clear();
            object list;
            if (!root.TryGetValue("stations", out list)) return;
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object raw in EcoJson.AsArray(list))
            {
                Dictionary<string, object> d = EcoJson.AsObject(raw);
                string id = EcoJson.GetString(d, "id", "");
                if (id.Length == 0 || !ids.Add(id)) continue;
                Station s = new Station { Id=id, Agency=EcoJson.GetString(d,"agency",""),
                    Name=EcoJson.GetString(d,"name",""), NameEs=EcoJson.GetString(d,"nameEs",""),
                    Zone=EcoJson.GetString(d,"zone",""), Enabled=EcoJson.GetBool(d,"enabled",true) };
                object v;
                if (d.TryGetValue("staffPosition", out v)) { EcoVector3 p=ReadPosition(EcoJson.AsObject(v)); if (Valid(p)) s.Staff=p; }
                if (d.TryGetValue("spawnPosition", out v)) { EcoVector3 p=ReadPosition(EcoJson.AsObject(v)); if (Valid(p)) s.Spawn=p; }
                if (d.TryGetValue("points", out v)) foreach (object rp in EcoJson.AsArray(v))
                {
                    Dictionary<string, object> p=EcoJson.AsObject(rp);
                    string type=EcoJson.GetString(p,"type","");
                    EcoVector3 pos=ReadPosition(p);
                    double radius=EcoJson.GetDouble(p,"radius",2.5);
                    if (Types.Contains(type) && Valid(pos) && radius >= 1 && radius <= 10)
                        s.Points.Add(new Point { Type=type, Label=EcoJson.GetString(p,"label",type), Position=pos, Radius=radius });
                }
                _stations.Add(s);
            }
        }

        private string Name(Station s) { return _spanish && s.NameEs.Length > 0 ? s.NameEs : s.Name; }

        private void ReleaseWorld()
        {
            IEcoStationWorld world = LspdfrBridge.Current as IEcoStationWorld;
            if (world != null)
            {
                foreach (int id in _blips.Values) world.ReleaseStationEntity(id);
                foreach (int id in _staff.Values) world.ReleaseStationEntity(id);
                if (_vehicle != 0) world.ReleaseStationEntity(_vehicle);
            }
            _blips.Clear(); _staff.Clear(); _vehicle=0; _markerPosition=null; _nearStation=null; _nearPoint=null;
        }

        private Station Nearby(string type, EcoVector3 player, out Point point)
        {
            point=null; Station result=null; double best=double.MaxValue;
            foreach (Station s in _stations)
            {
                if (!s.Enabled) continue;
                foreach (Point p in s.Points)
                {
                    if (type != null && !string.Equals(type,p.Type,StringComparison.OrdinalIgnoreCase)) continue;
                    double d=p.Position.DistanceTo(player);
                    if (d <= p.Radius && d < best) { best=d; result=s; point=p; }
                }
            }
            return result;
        }

        public void OnTick()
        {
            if (!_enabled) return;
            IEcoStationWorld frameWorld=LspdfrBridge.Current as IEcoStationWorld;
            if (_markers && _markerPosition.HasValue && frameWorld != null) frameWorld.DrawStationMarker(_markerPosition.Value);
            if ((DateTime.UtcNow-_scan).TotalMilliseconds < 500)
            {
                if (_nearStation != null && _nearPoint != null && LspdfrBridge.IsKeyPressed(_key) &&
                    LspdfrBridge.World != null && _nearPoint.Position.DistanceTo(LspdfrBridge.World.GetPlayerPosition()) <= _nearPoint.Radius)
                    Interact(_nearStation,_nearPoint.Type);
                return;
            }
            _scan=DateTime.UtcNow;
            ILspdfrWorld game=LspdfrBridge.World;
            if (game == null) return;
            try
            {
                EcoVector3 player=game.GetPlayerPosition();
                IEcoStationWorld world=LspdfrBridge.Current as IEcoStationWorld;
                if (world != null) foreach (Station s in _stations)
                {
                    if (!s.Enabled || s.Points.Count == 0) continue;
                    int id;
                    if (_showBlips && !_blips.ContainsKey(s.Id))
                    {
                        id=world.CreateStationBlip(s.Points[0].Position,Name(s));
                        if (id != 0) _blips[s.Id]=id;
                    }
                    double dist=s.Staff.HasValue ? s.Staff.Value.DistanceTo(player) : double.MaxValue;
                    if (_staff.TryGetValue(s.Id,out id) && (!_ambient || dist > 160))
                    { world.ReleaseStationEntity(id); _staff.Remove(s.Id); }
                    else if (_ambient && s.Staff.HasValue && dist > 5 && dist <= 120 && !_staff.ContainsKey(s.Id) && _staff.Count < _maxAmbientPeds)
                    {
                        id=world.CreateStationStaff(s.Staff.Value);
                        if (id != 0) _staff[s.Id]=id;
                    }
                }
                Point point;
                Station near=Nearby(null,player,out point);
                _nearStation=near; _nearPoint=point; _markerPosition=null;
                double markerDistance=30;
                if (_markers) foreach (Station station in _stations)
                {
                    if (!station.Enabled) continue;
                    foreach (Point candidate in station.Points)
                    {
                        double distance=candidate.Position.DistanceTo(player);
                        if (distance < markerDistance) { markerDistance=distance; _markerPosition=candidate.Position; }
                    }
                }
                if (near == null) return;
                LspdfrBridge.DrawHudText("EcoStations","["+_key+"] "+point.Label+" - "+Name(near)+" | eco stations use <tipo>",.02f,.06f,.4f);
                if (LspdfrBridge.IsKeyPressed(_key)) Interact(near,point.Type);

            }
            catch (Exception ex) { _core.Log.Warn("EcoStations: "+ex.Message); }
        }

        private void Notify(string message)
        {
            EcoOutput.Print("[EcoStations] "+message);
            if (LspdfrBridge.Game != null) LspdfrBridge.Game.ShowNotification(message);
        }

        private void Interact(Station s, string type)
        {
            if ((DateTime.UtcNow-_lastUse).TotalMilliseconds < 900) return;
            _lastUse=DateTime.UtcNow;
            _core.Database.Execute("INSERT INTO station_interactions(station_id,agency,point_type,interacted_at_utc) VALUES(@id,@agency,@type,@now)",
                EcoParams.From(new { id=s.Id, agency=s.Agency, type=type, now=DateTimeOffset.UtcNow }));
            _core.Events.Publish(new StationInteractionEvent(s.Id,s.Agency,s.Zone,type,Name(s)));
            switch (type.ToLowerInvariant())
            {
                case "duty": Notify("Servicio actualizado."); break;
                case "locker": Notify("Vestuario disponible. Seleccione el uniforme en EUPMenu."); break;
                case "garage": Notify("Garaje. Use eco stations spawn <modelo>."); break;
                case "evidence":
                    Notify("Pruebas pendientes de análisis: "+_core.Database.Scalar<long>("SELECT COUNT(*) FROM ev_items WHERE status IN (@collected,@queued)", EcoParams.From(new { collected="collected", queued="queued_lab" }))); break;
                case "interview": Notify("Entrevista. Use eco interrogate <documento> <pregunta>."); break;
                case "cells":
                    Notify("Expedientes pendientes: "+_core.Database.Scalar<long>("SELECT COUNT(*) FROM justice_cases WHERE status = @status",EcoParams.From(new { status="pending" }))+". Use eco stations book <expediente>."); break;
                case "ops":
                    Notify("Incidentes activos: "+_core.Database.Scalar<long>("SELECT COUNT(*) FROM emergency_incidents WHERE state NOT IN ('Completed','Failed')")+". Use eco stations dispatch <servicio> o cancel <id>."); break;
                case "office":
                    EcoRow officer = _core.Database.QuerySingle("SELECT officer_id, rank, fatigue FROM career_officers ORDER BY updated_at_utc DESC LIMIT 1");
                    if (officer == null) { Notify("No hay datos de carrera registrados."); break; }
                    double hours = _core.Database.Scalar<double>("SELECT COALESCE(SUM((julianday(COALESCE(ended_at_utc,'now'))-julianday(started_at_utc))*24),0) FROM career_shifts WHERE officer_id=@id", EcoParams.From(new { id=officer.GetString("officer_id") }));
                    long bookings = _core.Database.Scalar<long>("SELECT COUNT(*) FROM station_custody_log WHERE station_id=@id", EcoParams.From(new { id=s.Id }));
                    Notify("Rango: "+officer.GetString("rank")+" | Horas: "+hours.ToString("F1",CultureInfo.InvariantCulture)+" | Fatiga: "+officer.GetDouble("fatigue").ToString("F0",CultureInfo.InvariantCulture)+" | Ingresos en estación: "+bookings); break;
                default: Notify(Name(s)); break;
            }
        }

        private void OnCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null || !string.Equals(evt.Command,"stations",StringComparison.OrdinalIgnoreCase)) return;
            string[] a=(evt.Argument ?? "").Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0 || a[0]=="here")
            {
                if (LspdfrBridge.World != null) Notify("Posición: "+LspdfrBridge.World.GetPlayerPosition());
                return;
            }
            try
            {
                if (a[0]=="calibrate" && a.Length==3) { Calibrate(a[1],a[2]); return; }
                if (LspdfrBridge.World == null) return;
                EcoVector3 player=LspdfrBridge.World.GetPlayerPosition();
                string type=a[0]=="use" && a.Length>1 ? a[1] :
                    a[0]=="spawn" ? "garage" : a[0]=="book" ? "cells" :
                    (a[0]=="dispatch" || a[0]=="cancel") ? "ops" : "";
                Point p;
                Station s=Nearby(type,player,out p);
                if (s == null || type.Length==0) { Notify("Acérquese al punto correspondiente de la comisaría."); return; }
                if (a[0]=="use") { Interact(s,type); return; }
                if (a[0]=="spawn" && a.Length==2)
                {
                    IEcoStationWorld world=LspdfrBridge.Current as IEcoStationWorld;
                    if (world == null || !Models.Contains(a[1]) || !LspdfrBridge.Current.IsModelAvailable(a[1]) || !s.Spawn.HasValue || s.Spawn.Value.DistanceTo(player)<5)
                    { Notify("Modelo no permitido o punto de salida pendiente de calibración."); return; }
                    int id=world.CreateStationVehicle(a[1],s.Spawn.Value);
                    if (id==0) { Notify("No se pudo crear el vehículo. Compruebe el espacio."); return; }
                    if (_vehicle!=0) world.ReleaseStationEntity(_vehicle);
                    _vehicle=id; Notify("Vehículo disponible en el punto de salida."); return;
                }
                if (a[0]=="book" && a.Length==2)
                {
                    long id=_core.Database.Scalar<long>("SELECT COUNT(*) FROM justice_cases WHERE case_number=@number",EcoParams.From(new { number=a[1] }));
                    if (id==0) { Notify("Expediente no encontrado."); return; }
                    _core.Database.Execute("INSERT OR IGNORE INTO station_custody_log(station_id,case_number,booked_at_utc) VALUES(@id,@number,@now)",
                        EcoParams.From(new { id=s.Id, number=a[1], now=DateTimeOffset.UtcNow }));
                    Notify("Ingreso registrado para "+a[1]+"."); return;
                }
                if (a[0]=="dispatch" && a.Length==2)
                {
                    EmergencyService service;
                    if (!Enum.TryParse<EmergencyService>(a[1],true,out service) || !Enum.IsDefined(typeof(EmergencyService),service))
                    { Notify("Servicio no válido."); return; }
                    _core.Events.Publish(new EmergencyServiceRequestedEvent(service,"Solicitud desde comisaría",player,false,false));
                    Notify("Solicitud enviada."); return;
                }
                if (a[0]=="cancel" && a.Length==2)
                {
                    long id;
                    if (long.TryParse(a[1],out id) && id>0)
                    {
                        _core.Events.Publish(new EmergencyServiceCancelledEvent(id,"Cancelación desde comisaría"));
                        Notify("Cancelación solicitada."); return;
                    }
                }
                Notify("Uso: eco stations use <tipo> | spawn <modelo> | book <expediente> | dispatch <servicio> | cancel <id> | calibrate <estación> <tipo>");
            }
            catch (Exception ex) { _core.Log.Warn("EcoStations comando: "+ex.Message); Notify("No se pudo completar la operación."); }
        }

        private void Calibrate(string id, string type)
        {
            if ((!Types.Contains(type) && type!="staff" && type!="garage_spawn") || LspdfrBridge.World == null) return;
            EcoVector3 pos=LspdfrBridge.World.GetPlayerPosition();
            if (!Valid(pos)) return;
            string path=Path.Combine(_core.ResourceDirectory,"data","stations.json");
            object parsed=EcoJson.Parse(File.ReadAllText(path,Encoding.UTF8));
            Dictionary<string, object> root=EcoJson.AsObject(parsed);
            foreach (object raw in EcoJson.AsArray(root["stations"]))
            {
                Dictionary<string, object> s=EcoJson.AsObject(raw);
                if (!string.Equals(EcoJson.GetString(s,"id",""),id,StringComparison.OrdinalIgnoreCase)) continue;
                Dictionary<string, object> p=new Dictionary<string, object> { {"x",pos.X},{"y",pos.Y},{"z",pos.Z} };
                if (type=="staff") s["staffPosition"]=p;
                else if (type=="garage_spawn") s["spawnPosition"]=p;
                else
                {
                    bool found=false;
                    foreach (object rp in EcoJson.AsArray(s["points"]))
                    {
                        Dictionary<string, object> point=EcoJson.AsObject(rp);
                        if (!string.Equals(EcoJson.GetString(point,"type",""),type,StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (KeyValuePair<string,object> kv in p) point[kv.Key]=kv.Value;
                        point["needsInGameCalibration"]=false; found=true;
                    }
                    if (!found) return;
                }
                string backup=path+".bak_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture);
                File.Copy(path,backup);
                File.WriteAllText(path,EcoJson.Serialize(root,true),new UTF8Encoding(false));
                ReleaseWorld(); LoadContent();
                Notify("Punto calibrado. Copia: "+backup); return;
            }
            Notify("Estación desconocida.");
        }
    }
}
