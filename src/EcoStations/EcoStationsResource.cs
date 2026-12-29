using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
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
            public bool Enabled, NeedsCalibration;
            public EcoVector3? Staff, Spawn;
            public readonly List<Point> Points = new List<Point>();
            public readonly List<EcoVector3> StaffPositions = new List<EcoVector3>();
            public readonly List<EcoVector3> AmbientVehicles = new List<EcoVector3>();
            public readonly List<StationDoor> Doors = new List<StationDoor>();
        }

        private static readonly HashSet<string> Types = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "duty", "locker", "garage", "evidence", "interview", "cells", "ops", "office", "mdt", "entrance", "armory", "archives" };
        private readonly HashSet<string> Models = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "police", "police2", "police3", "policeb", "polmav", "fbi", "fbi2", "sheriff", "sheriff2" };
        private readonly List<Station> _stations = new List<Station>();
        private readonly Dictionary<string, int> _blips = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _staff = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _parked = new Dictionary<string, int>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private IDisposable _subscription;
        private IDisposable _dutySubscription;
        private bool _onDuty;
        private int _menuGeneration;
        private readonly List<Task> _menuReads = new List<Task>();
        private EcoKey _key = EcoKey.F6;
        private bool _enabled, _showBlips, _ambient, _spanish, _markers, _debugTeleport;
        private int _maxAmbientPeds = 6;
        private int _maxAmbientVehicles = 4;
        private readonly List<Point> _markerPositions = new List<Point>();
        private readonly List<StationDoor> _doorBuffer = new List<StationDoor>();
        private Station _nearStation;
        private Point _nearPoint;
        private DateTime _scan = DateTime.MinValue, _lastUse = DateTime.MinValue, _nextDoorUpdateUtc = DateTime.MinValue;
        private int _vehicle;
        public string ResourceName { get { return "EcoStations"; } }
        public Version Version { get { return new Version(3, 0, 0); } }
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
            var interiors=LspdfrBridge.Current as IEcoStationInteriors;
            if (interiors!=null && _config.GetBool("enableMultiplayerMaps",true)) interiors.EnableMultiplayerMaps();
            _config.Reloaded += OnConfigReloaded;
            _subscription = core.Events.Subscribe<ConsoleCommandEvent>(OnCommand);
            _dutySubscription = core.Events.Subscribe<PlayerOnDutyChangedEvent>(e => _onDuty = e.OnDuty);
            core.Log.Info("EcoStations ready v3.0.0: "+_stations.Count+" estaciones, tecla "+_key+
                ", BOM "+(StationsHaveBom() ? "presente" : "OK")+", blips "+_showBlips+
                ", staff "+_ambient+", locale "+(_spanish ? "es_es" : "default")+".");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            if (_subscription != null) _subscription.Dispose();
            if (_dutySubscription != null) _dutySubscription.Dispose();
            _menuGeneration++;
            try { Task.WaitAll(_menuReads.ToArray()); } catch { }
            _menuReads.Clear();
            var menu=LspdfrBridge.Current as IEcoStationMenu;
            if (menu != null) menu.CloseStationMenu();
            ReleaseWorld();
        }

        private bool StationsHaveBom()
        {
            string path=Path.Combine(_core.ResourceDirectory,"data","stations.json");
            if (!File.Exists(path)) return false;
            using (var stream=File.OpenRead(path))
                return stream.ReadByte()==0xef && stream.ReadByte()==0xbb && stream.ReadByte()==0xbf;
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
            _maxAmbientVehicles = _config.GetInt("maxAmbientVehicles", 4, 0, 4);
            _markers = _config.GetBool("showMarkers", true);
            _debugTeleport = _config.GetBool("allowDebugTeleport", false);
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
                if (d.TryGetValue("staffPositions",out v)) foreach (object rawPosition in EcoJson.AsArray(v))
                { EcoVector3 p=ReadPosition(EcoJson.AsObject(rawPosition)); if (Valid(p)) s.StaffPositions.Add(p); }
                if (s.StaffPositions.Count==0 && s.Staff.HasValue) s.StaffPositions.Add(s.Staff.Value);
                if (s.StaffPositions.Count==0) s.NeedsCalibration=true;
                if (d.TryGetValue("ambientVehicles",out v)) foreach (object rawPosition in EcoJson.AsArray(v))
                { EcoVector3 p=ReadPosition(EcoJson.AsObject(rawPosition)); if (Valid(p)) s.AmbientVehicles.Add(p); }
                if (d.TryGetValue("doors",out v)) foreach (object rawDoor in EcoJson.AsArray(v))
                {
                    var door=EcoJson.AsObject(rawDoor);
                    uint doorId;
                    string idText=EcoJson.GetString(door,"id","");
                    bool ok=idText.StartsWith("0x",StringComparison.OrdinalIgnoreCase)
                        ? uint.TryParse(idText.Substring(2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out doorId)
                        : uint.TryParse(idText,NumberStyles.Integer,CultureInfo.InvariantCulture,out doorId);
                    EcoVector3 p=ReadPosition(door);
                    if (ok && doorId!=0 && Valid(p)) s.Doors.Add(new StationDoor { Id=doorId, Position=p });
                }
                if (d.TryGetValue("spawnPosition", out v)) { EcoVector3 p=ReadPosition(EcoJson.AsObject(v)); if (Valid(p)) s.Spawn=p; }
                if (d.TryGetValue("points", out v)) foreach (object rp in EcoJson.AsArray(v))
                {
                    Dictionary<string, object> p=EcoJson.AsObject(rp);
                    if (EcoJson.GetBool(p,"needsInGameCalibration",false)) s.NeedsCalibration=true;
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
                foreach (int id in _parked.Values) world.ReleaseStationEntity(id);
                if (_vehicle != 0) world.ReleaseStationEntity(_vehicle);
            }
            var interiors=LspdfrBridge.Current as IEcoStationInteriors;
            if (interiors!=null) interiors.UpdateStationDoors(null);
            _blips.Clear(); _staff.Clear(); _parked.Clear(); _vehicle=0; _markerPositions.Clear(); _nearStation=null; _nearPoint=null;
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
                    double dz=Math.Abs(player.Z - p.Position.Z);
                    if (dz > 1.8) continue;
                    double dx=player.X - p.Position.X; double dy=player.Y - p.Position.Y;
                    double d=Math.Sqrt(dx*dx+dy*dy);
                    if (d <= p.Radius && d < best) { best=d; result=s; point=p; }
                }
            }
            return result;
        }

        public void OnTick()
        {
            if (!_enabled) return;
            IEcoStationWorld frameWorld=LspdfrBridge.Current as IEcoStationWorld;
            if (_markers && frameWorld != null)
            {
                // Near markers are pre-filtered to 25 m on the 500 ms scan (typically < 10), so no per-tick timer is needed.
                for (int mi=0; mi<_markerPositions.Count; mi++) frameWorld.DrawStationMarker(_markerPositions[mi].Position, "[F6] "+_markerPositions[mi].Label, (float)_markerPositions[mi].Radius);
            }
            if ((DateTime.UtcNow-_scan).TotalMilliseconds < 80)
            {
                if (_nearStation != null && _nearPoint != null && LspdfrBridge.IsKeyPressed(_key) &&
                    LspdfrBridge.World != null && _nearPoint.Position.DistanceTo(LspdfrBridge.World.GetPlayerPosition()) <= _nearPoint.Radius)
                {
                    // F6 toggles open/close with debounce handled in Interact/OnTick.
                    var menuToggle = LspdfrBridge.Current as IEcoStationMenu;
                    if (menuToggle != null && menuToggle.IsStationMenuOpen) menuToggle.CloseStationMenu();
                    else Interact(_nearStation,_nearPoint.Type);
                }
                return;
            }
            _scan=DateTime.UtcNow;
            ILspdfrWorld game=LspdfrBridge.World;
            if (game == null) return;
            try
            {
                Stopwatch budget=Stopwatch.StartNew();
                EcoVector3 player=game.GetPlayerPosition();
                IEcoStationWorld world=LspdfrBridge.Current as IEcoStationWorld;
                _doorBuffer.Clear();
                bool created=false;
                if (world != null) foreach (Station s in _stations)
                {
                    if (!s.Enabled || s.Points.Count == 0) continue;
                    int id;
                    if (_showBlips && !created && budget.Elapsed.TotalMilliseconds<2 && !_blips.ContainsKey(s.Id))
                    {
                        id=world.CreateStationBlip(s.Points[0].Position,Name(s));
                        created=true;
                        if (id != 0) _blips[s.Id]=id;
                    }
                    if (s.Points[0].Position.DistanceTo(player)<80) _doorBuffer.AddRange(s.Doors);
                    for (int i=0;i<s.StaffPositions.Count;i++)
                    {
                        string key=s.Id+":"+i; double dist=s.StaffPositions[i].DistanceTo(player);
                        if (_staff.TryGetValue(key,out id) && (!_ambient || dist>160))
                        { world.ReleaseStationEntity(id); _staff.Remove(key); }
                        else if (_ambient && !created && budget.Elapsed.TotalMilliseconds<2 && dist>5 && dist<=120 && !_staff.ContainsKey(key) && _staff.Count<_maxAmbientPeds)
                        {
                            id=world.CreateStationStaff(s.StaffPositions[i]); created=true;
                            if (id!=0) _staff[key]=id;
                        }
                    }
                    for (int i=0;i<s.AmbientVehicles.Count;i++)
                    {
                        string key=s.Id+":"+i; double dist=s.AmbientVehicles[i].DistanceTo(player);
                        if (_parked.TryGetValue(key,out id) && (!_ambient || dist>160))
                        { world.ReleaseStationEntity(id); _parked.Remove(key); }
                        else if (_ambient && !created && budget.Elapsed.TotalMilliseconds<2 && dist>5 && dist<=120 && !_parked.ContainsKey(key) && _parked.Count<_maxAmbientVehicles)
                        {
                            id=world.CreateStationVehicle("police",s.AmbientVehicles[i]); created=true;
                            if (id!=0) _parked[key]=id;
                        }
                    }
                }
                var interiorWorld=LspdfrBridge.Current as IEcoStationInteriors;
                if (interiorWorld!=null && DateTime.UtcNow>=_nextDoorUpdateUtc)
                {
                    // Door registration/unlock natives run once per second, not on every 500 ms scan.
                    _nextDoorUpdateUtc=DateTime.UtcNow.AddMilliseconds(1000);
                    interiorWorld.UpdateStationDoors(_doorBuffer);
                }
                Point point;
                Station near=Nearby(null,player,out point);
                _nearStation=near; _nearPoint=point; _markerPositions.Clear();
                if (_markers) foreach (Station station in _stations)
                {
                    if (!station.Enabled) continue;
                    foreach (Point candidate in station.Points)
                    {
                        double distance=candidate.Position.DistanceTo(player);
                        if (distance < 25) _markerPositions.Add(candidate);
                    }
                }
                if (near == null) return;
                LspdfrBridge.DrawHudText("EcoStations","["+_key+"] "+point.Label+" - "+Name(near),.02f,.06f,.4f);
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
            if ((DateTime.UtcNow-_lastUse).TotalMilliseconds < 250) return;
            _lastUse=DateTime.UtcNow;
            if (string.Equals(type,"duty",StringComparison.OrdinalIgnoreCase) && s.NeedsCalibration)
                Notify("Calibre los puntos en cada sala con eco stations calibrate "+s.Id+" <tipo>. En recepción use eco stations calibrate "+s.Id+" staff.");
            var menu=LspdfrBridge.Current as IEcoStationMenu;
            if (menu != null)
            {
                OpenMenu(s,type,menu);
                return;
            }
            _core.Database.Execute("INSERT INTO station_interactions(station_id,agency,point_type,interacted_at_utc) VALUES(@id,@agency,@type,@now)",
                EcoParams.From(new { id=s.Id, agency=s.Agency, type=type, now=DateTimeOffset.UtcNow }));
            _core.Events.Publish(new StationInteractionEvent(s.Id,s.Agency,s.Zone,type,Name(s)));
            switch (type.ToLowerInvariant())
            {
                case "duty": Notify("Servicio actualizado."); break;
                case "locker": Notify("Vestuario: F6 aquí para CNP UPR / UIP / GC / SAMUR / EUP Freemode (Hombre/Mujer), '+' (Numpad Add) abre EUPMenu o 'eco uniform cnp'."); break;
                case "garage": Notify("Garaje. Use eco stations spawn <modelo>."); break;
                case "evidence":
                    Notify("Pruebas pendientes de análisis: "+_core.Database.Scalar<long>("SELECT COUNT(*) FROM ev_items WHERE status IN (@collected,@queued)", EcoParams.From(new { collected="collected", queued="queued_lab" }))); break;
                case "interview": Notify("Entrevista. Use eco interrogate <documento> <pregunta>."); break;
                case "cells":
                    Notify("Expedientes pendientes: "+_core.Database.Scalar<long>("SELECT COUNT(*) FROM justice_cases WHERE status = @status",EcoParams.From(new { status="pending" }))+". Use eco stations book <expediente>."); break;
                case "ops":
                    Notify("Incidentes activos: "+_core.Database.Scalar<long>("SELECT COUNT(*) FROM emergency_incidents WHERE state NOT IN ('Completed','Failed')")+". Use eco stations dispatch <servicio> o cancel <id>."); break;
                case "entrance":
                    Notify("Recepción: trámites ciudadanos, actas y verificación de requisitorias."); break;
                case "mdt":
                    Notify("Ordenador policial: consultas DGT, multas, contratos, documentos."); break;
                case "armory":
                    Notify("Armería: entrega de lotes y registro de series."); break;
                case "archives":
                    Notify("Archivadores: casos fríos y diligencias pendientes."); break;
                case "office":
                    EcoRow officer = _core.Database.QuerySingle("SELECT officer_id, rank, fatigue FROM career_officers ORDER BY updated_at_utc DESC LIMIT 1");
                    if (officer == null) { Notify("No hay datos de carrera registrados."); break; }
                    double hours = _core.Database.Scalar<double>("SELECT COALESCE(SUM((julianday(COALESCE(ended_at_utc,'now'))-julianday(started_at_utc))*24),0) FROM career_shifts WHERE officer_id=@id", EcoParams.From(new { id=officer.GetString("officer_id") }));
                    long bookings = _core.Database.Scalar<long>("SELECT COUNT(*) FROM station_custody_log WHERE station_id=@id", EcoParams.From(new { id=s.Id }));
                    Notify("Rango: "+officer.GetString("rank")+" | Horas: "+hours.ToString("F1",CultureInfo.InvariantCulture)+" | Fatiga: "+officer.GetDouble("fatigue").ToString("F0",CultureInfo.InvariantCulture)+" | Ingresos en estación: "+bookings); break;
                default: Notify(Name(s)); break;
            }
        }

        private void Publish(string command, string argument)
        {
            _core.Events.Publish(new ConsoleCommandEvent(command,argument));
        }

        private static void Add(List<StationMenuItem> items,string id,string label)
        { items.Add(new StationMenuItem(id,label)); }

        // Database reads run away from the game fiber. The menu is opened on the game thread.
        private void OpenMenu(Station station,string type,IEcoStationMenu menu)
        {
            int generation=++_menuGeneration;
            var availableModels=new List<string>();
            if (type=="garage" && LspdfrBridge.Current!=null)
                foreach (string model in Models)
                    if (LspdfrBridge.Current.IsModelAvailable(model)) availableModels.Add(model);
            _menuReads.RemoveAll(t => t.IsCompleted);
            _menuReads.Add(Task.Run(delegate
            {
                var items=new List<StationMenuItem>();
                try
                {
                    switch (type)
                    {
                        case "duty":
                            long active = 0;
                            try { active = _core.Database.Scalar<long>("SELECT COUNT(*) FROM career_shifts WHERE status=@status", EcoParams.From(new { status = "active" })); } catch { }
                            Add(items, active > 0 ? "end" : "start", active > 0 ? "Finalizar turno" : "Iniciar turno");
                            Add(items, "available", "Alternar disponibilidad para avisos");
                            AddUniformItems(items);
                            break;
                        case "locker":
                            AddUniformItems(items);
                            Add(items,"restore","Restaurar salud y protección");
                            Add(items,"eup","Ayuda EUPMenu (+) y Selector LSPDFR");
                            break;
                        case "garage":
                            foreach (string model in availableModels) Add(items,"spawn:"+model,"Preparar "+model);
                            break;
                        case "evidence":
                            foreach (var row in _core.Database.Query("SELECT id, evidence_type, status FROM ev_items WHERE status IN (@a,@b,@c) ORDER BY id DESC LIMIT 50",
                                EcoParams.From(new { a="collected", b="queued_lab", c="lab_completed" })))
                                Add(items,"evidence:"+row.GetLong("id"),"#"+row.GetLong("id")+" "+row.GetString("evidence_type")+" · "+row.GetString("status"));
                            break;
                        case "cells":
                        case "interview":
                            foreach (var row in _core.Database.Query("SELECT case_number, defendant FROM justice_cases WHERE status IN (@a,@b) ORDER BY id DESC LIMIT 50",
                                EcoParams.From(new { a="pending", b="open" })))
                                Add(items,(type=="cells" ? "book:" : "interview:")+row.GetString("case_number"),
                                    row.GetString("case_number")+" · "+row.GetString("defendant"));
                            break;
                        case "ops":
                            foreach (string service in new[] {"fire","ems","tow","forensics"})
                                Add(items,"dispatch:"+service,"Despachar "+service);
                            foreach (var row in _core.Database.Query("SELECT id, service, state FROM emergency_incidents WHERE state NOT IN (@a,@b) ORDER BY id DESC LIMIT 30",
                                EcoParams.From(new { a="Completed", b="Failed" })))
                                Add(items,"cancel:"+row.GetLong("id"),"Cancelar #"+row.GetLong("id")+" "+row.GetString("service"));
                            break;
                        case "office":
                            foreach (var row in _core.Database.Query("SELECT rank, fatigue FROM career_officers ORDER BY updated_at_utc DESC LIMIT 1"))
                                Add(items,"career","Rango "+row.GetString("rank")+" · Fatiga "+row.GetDouble("fatigue").ToString("F0",CultureInfo.InvariantCulture));
                            Add(items,"career","Consultar carrera"); break;
                        case "entrance":
                            Add(items, "hub", "Menú completo de comisaría (Hub)");
                            foreach (string t in new[] { "duty", "locker", "garage", "evidence", "interview", "cells", "ops", "office", "mdt", "armory", "archives" })
                                Add(items, "open:" + t, "Abrir " + t);
                            break;
                        case "mdt":
                        case "armory":
                        case "archives":
                            Add(items, "info", "Sección disponible en el ordenador/archivadores.");
                            break;
                    }
                }
                catch (Exception ex) { _core.Log.Warn("Datos del menú de estación: "+ex.Message); }
                if (items.Count==0) Add(items,"empty","No hay registros disponibles");
                EcoMainThread.Post(delegate
                {
                    if (generation!=_menuGeneration || LspdfrBridge.World==null || !StillNear(station,type)) return;
                    menu.OpenStationMenu(Name(station),type,items,id => SelectMenu(station,type,id,menu));
                });
            }));
        }

        private bool StillNear(Station station,string type)
        {
            if (LspdfrBridge.World==null) return false;
            Point point;
            return ReferenceEquals(Nearby(type,LspdfrBridge.World.GetPlayerPosition(),out point),station);
        }

        private void SelectMenu(Station station,string type,string id,IEcoStationMenu menu)
        {
            if (!StillNear(station,type)) return;
            string[] parts=id.Split(new[] {':'},2);
            string value=parts.Length>1 ? parts[1] : "";
            switch (parts[0])
            {
                case "start": case "end": Publish("career",parts[0]); break;
                case "available":
                    if (!_onDuty) { Notify("Active primero el servicio desde LSPDFR."); break; }
                    bool available=!_available;
                    if (menu.SetAvailableForCalls(available)) { _available=available; Notify(available ? "Disponible para avisos." : "No disponible para avisos."); }
                    break;
                case "uniform":
                    Notify(ApplyUniformChoice(value, menu));
                    break;
                case "restore": Notify(menu.RestorePlayerCondition() ? "Salud y protección restauradas." : "No se pudo restaurar la condición."); break;
                case "eup": Notify("En este vestuario equipa CNP/UIP/GC/SAMUR, cambia a 'Uniforme EUP (Freemode Hombre/Mujer)' o usa 'eco uniform freemode_m|freemode_f'. '+' (Numpad Add) abre EUPMenu."); break;
                case "spawn":
                    int previousVehicle=_vehicle;
                    Publish("stations","spawn "+value);
                    if (_vehicle!=0 && _vehicle!=previousVehicle)
                    {
                        var choices=new List<StationMenuItem>();
                        Add(choices,"enter","Entrar al volante"); Add(choices,"close","Cerrar");
                        menu.OpenStationMenu("Vehículo de estación",value,choices,choice => {
                            if (choice=="enter") Notify(menu.EnterStationVehicle(_vehicle) ? "En el vehículo." : "No se pudo entrar al vehículo.");
                        });
                    }
                    break;
                case "book": Publish("stations","book "+value); break;
                case "dispatch": Publish("stations","dispatch "+value); break;
                case "cancel": Publish("stations","cancel "+value); break;
                case "career": Publish("career","status"); break;
                case "hub": Notify("Menú completo de comisaría (Hub)."); break;
                case "open": Interact(station,value); break;
                case "evidence": Publish("evidence","queue "+value); break;
                case "interview":
                    string caseNumber=value;
                    {
                            var questions=new List<StationMenuItem>();
                            Add(questions,"identity","Identificación"); Add(questions,"events","¿Qué ocurrió?");
                            Add(questions,"evidence","Preguntar por las pruebas"); Add(questions,"clarify","Solicitar aclaración");
                            menu.OpenStationMenu("Entrevista",caseNumber,questions,q => {
                                string question=q=="identity" ? "¿Puede identificarse?" : q=="events" ? "¿Qué ocurrió?" :
                                    q=="evidence" ? "¿Qué sabe de las pruebas?" : "¿Puede aclarar su versión?";
                                Publish("interrogate",caseNumber+" "+question);
                            });
                    }
                    break;
            }
        }
        private bool _available = true;

        private static void AddUniformItems(List<StationMenuItem> items)
        {
            Add(items, "uniform:cnp", "Uniforme Policía Nacional (CNP UPR)");
            Add(items, "uniform:cnp_gorra", "Uniforme Policía Nacional (CNP + Gorra)");
            Add(items, "uniform:uip", "Uniforme Policía Nacional (UIP Antidisturbios)");
            Add(items, "uniform:gc", "Uniforme Guardia Civil (USECIC)");
            Add(items, "uniform:samur", "Uniforme SAMUR-PC (Sanitario)");
            Add(items, "uniform:freemode_m", "Uniforme EUP (Freemode Hombre)");
            Add(items, "uniform:freemode_f", "Uniforme EUP (Freemode Mujer)");
        }

        public static bool TryResolveUniform(string key, out string modelName, out bool withHeadgear, out string label)
        {
            string k = (key ?? string.Empty).Trim().ToLowerInvariant();
            if (k.Length == 0 || k == "cnp" || k == "cnp_upr" || k == "upr" || k == "policia" || k == "policia_nacional")
            {
                modelName = "s_m_y_cop_01"; withHeadgear = false; label = "Policía Nacional (CNP UPR)"; return true;
            }
            if (k == "cnp_gorra" || k == "cnp_cap" || k == "gorra")
            {
                modelName = "s_m_y_cop_01"; withHeadgear = true; label = "Policía Nacional (CNP UPR con gorra)"; return true;
            }
            if (k == "uip" || k == "cnp_uip" || k == "antidisturbios")
            {
                modelName = "s_m_y_swat_01"; withHeadgear = true; label = "Policía Nacional (UIP Antidisturbios)"; return true;
            }
            if (k == "gc" || k == "usecic" || k == "guardia_civil")
            {
                modelName = "s_m_y_sheriff_01"; withHeadgear = true; label = "Guardia Civil (USECIC)"; return true;
            }
            if (k == "samur" || k == "ems" || k == "sanitario")
            {
                modelName = "s_m_m_paramedic_01"; withHeadgear = false; label = "SAMUR-PC (Sanitario)"; return true;
            }
            if (k == "freemode_m" || k == "freemode_hombre" || k == "eup_m" || k == "eup")
            {
                modelName = "mp_m_freemode_01"; withHeadgear = false; label = "EUP Freemode Hombre"; return true;
            }
            if (k == "freemode_f" || k == "freemode_mujer" || k == "eup_f")
            {
                modelName = "mp_f_freemode_01"; withHeadgear = false; label = "EUP Freemode Mujer"; return true;
            }
            modelName = null; withHeadgear = false; label = null; return false;
        }

        private string ApplyUniformChoice(string key, IEcoStationMenu menu)
        {
            string modelName, label;
            bool withHeadgear;
            if (!TryResolveUniform(key, out modelName, out withHeadgear, out label))
                return "Uso: eco uniform <cnp|cnp_gorra|uip|gc|samur|freemode_m|freemode_f>";
            if (menu == null)
                return "Vestuario no disponible en este entorno.";
            string error;
            if (menu.ApplyPlayerModelUniform(modelName, withHeadgear, out error))
            {
                _core.Log.Info("EcoStations uniforme equipado: " + label + " (" + modelName + ")");
                return "Uniforme equipado: " + label + ".";
            }
            return "No se pudo equipar '" + label + "': " + (error ?? "error desconocido");
        }

        private void OnCommand(ConsoleCommandEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (string.Equals(evt.Command, "uniform", StringComparison.OrdinalIgnoreCase))
            {
                var uniformMenu = LspdfrBridge.Current as IEcoStationMenu;
                Notify(ApplyUniformChoice(evt.Argument, uniformMenu));
                return;
            }
            if (!string.Equals(evt.Command,"stations",StringComparison.OrdinalIgnoreCase)) return;
            string[] a=(evt.Argument ?? "").Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            if (a.Length > 0 && string.Equals(a[0], "uniform", StringComparison.OrdinalIgnoreCase))
            {
                var uniformMenu = LspdfrBridge.Current as IEcoStationMenu;
                Notify(ApplyUniformChoice(a.Length > 1 ? a[1] : "", uniformMenu));
                return;
            }
            if (a.Length == 0 || a[0]=="here")
            {
                if (LspdfrBridge.World != null) Notify("Posición: "+LspdfrBridge.World.GetPlayerPosition());
                return;
            }
            try
            {
                if (a[0]=="calibrate" && a.Length==3) { Calibrate(a[1],a[2]); return; }
                if (a[0]=="tp" && a.Length==3)
                {
                    if (!_debugTeleport) { Notify("Active allowDebugTeleport para usar tp."); return; }
                    var menu=LspdfrBridge.Current as IEcoStationMenu;
                    foreach (Station station in _stations)
                        if (string.Equals(station.Id,a[1],StringComparison.OrdinalIgnoreCase))
                            foreach (Point point in station.Points)
                                if (string.Equals(point.Type,a[2],StringComparison.OrdinalIgnoreCase))
                                { Notify(menu!=null && menu.SetStationPlayerPosition(point.Position) ? "Posición actualizada." : "No se pudo mover al punto."); return; }
                    Notify("Punto sin calibrar o estación desconocida."); return;
                }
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
                    if (world == null || !Models.Contains(a[1]) || !LspdfrBridge.Current.IsModelAvailable(a[1]) || !s.Spawn.HasValue)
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
                    _core.Events.Publish(new StationCustodyBookedEvent(s.Id,a[1]));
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
                Notify("Uso: eco stations use <tipo> | spawn <modelo> | uniform <cnp|cnp_gorra|uip|gc|samur|freemode_m|freemode_f> | book <expediente> | dispatch <servicio> | cancel <id> | calibrate <estación> <tipo>");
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
                if (type=="staff")
                {
                    object existing;
                    List<object> positions=s.TryGetValue("staffPositions",out existing) ? EcoJson.AsArray(existing) : new List<object>();
                    positions.Add(p); s["staffPositions"]=positions;
                }
                else if (type=="garage_spawn") s["spawnPosition"]=p;
                else
                {
                    bool found=false;
                    foreach (object rp in EcoJson.AsArray(s["points"]))
                    {
                        Dictionary<string, object> point=EcoJson.AsObject(rp);
                        if (!string.Equals(EcoJson.GetString(point,"type",""),type,StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (KeyValuePair<string,object> kv in p) point[kv.Key]=kv.Value;
                        point["needsInGameCalibration"]=false; point["coordinateSource"]="in-game calibration"; found=true;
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
