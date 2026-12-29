using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using EcoCore.API;
using LSPD_First_Response.Mod.API;
using Rage;
using System.Windows.Forms;

namespace EcoCore.Plugin
{
    /// <summary>Real implementation of the LSPDFR/RAGE bridge installed by the host.</summary>
    internal sealed class LspdfrBridgeImpl : ILspdfrBridge, IEcoStationWorld, IEcoZoneContext, IEcoSceneWorld, IEcoStationMenu, IEcoEmergencyWork, IEcoStationInteriors
    {
        private sealed class HudEntry
        {
            public string Text;
            public DateTime ExpiresUtc;
        }

        private readonly object _sync = new object();
        private readonly HashSet<Type> _registeredCallouts = new HashSet<Type>();
        private readonly Action<string> _log;
        public Action PoliceBackupRequested { get; set; }
        private readonly GameAccessor _game = new GameAccessor();
        private readonly WorldAccessor _world = new WorldAccessor();
        private readonly PedAccessor _ped = new PedAccessor();
        private readonly VehicleAccessor _vehicle = new VehicleAccessor();
        private readonly ConcurrentDictionary<string, HudEntry> _hud = new ConcurrentDictionary<string, HudEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly bool[] _keyWasDown = new bool[13];
        private readonly bool[] _keyPressed = new bool[13];
        private readonly Dictionary<int, bool> _extraKeyWasDown = new Dictionary<int, bool>();
        private readonly EcoAudioMixer _mixer;
        private readonly IEcoAudioBridge _audio;
        private readonly Dictionary<int, Rage.Vehicle> _spawnedUnits = new Dictionary<int, Rage.Vehicle>();
        private readonly Dictionary<int, Rage.Ped> _unitDrivers = new Dictionary<int, Rage.Ped>();
        private sealed class WorkTask
        {
            public EmergencyService Service;
            public EcoVector3 Target;
            public int Phase;
            public DateTime Next;
        }
        private readonly Dictionary<int, WorkTask> _workTasks = new Dictionary<int, WorkTask>();

        public void StartEmergencyWork(int handle, EmergencyService service, EcoVector3 target)
        {
            if (handle <= 0 || _workTasks.ContainsKey(handle)) return;
            _workTasks[handle] = new WorkTask { Service=service, Target=target, Next=DateTime.UtcNow };
        }

        public void TickEmergencyWork(int handle)
        {
            WorkTask task; Rage.Vehicle vehicle;
            if (!_workTasks.TryGetValue(handle, out task) || DateTime.UtcNow < task.Next ||
                !_spawnedUnits.TryGetValue(handle, out vehicle) || vehicle == null || !vehicle.IsValid()) return;
            try
            {
                Rage.Ped driver;
                if (!_unitDrivers.TryGetValue(handle,out driver) || driver == null || !driver.IsValid()) return;
                switch (task.Phase)
                {
                    case 0:
                        if (task.Service == EmergencyService.Tow) { task.Phase=3; break; }
                        Rage.Native.NativeFunction.Natives.TASK_LEAVE_VEHICLE(driver, vehicle, 0);
                        task.Phase=1; task.Next=DateTime.UtcNow.AddSeconds(3); break;
                    case 1:
                        Rage.Native.NativeFunction.Natives.TASK_GO_STRAIGHT_TO_COORD(driver,
                            (float)task.Target.X,(float)task.Target.Y,(float)task.Target.Z,1f,6000,0f,.5f);
                        task.Phase=2; task.Next=DateTime.UtcNow.AddSeconds(5); break;
                    case 2:
                        string scenario = task.Service == EmergencyService.Ems ? "CODE_HUMAN_MEDIC_KNEEL" :
                            task.Service == EmergencyService.Forensics ? "WORLD_HUMAN_CLIPBOARD" : "WORLD_HUMAN_GUARD_STAND";
                        Rage.Native.NativeFunction.Natives.TASK_START_SCENARIO_IN_PLACE(driver,scenario,0,true);
                        task.Phase=3; break;
                }
            }
            catch (Exception ex) { task.Phase=3; Log("Tarea de servicio: " + ex.Message); }
        }

        public void EndEmergencyWork(int handle)
        {
            WorkTask task; Rage.Vehicle vehicle;
            if (!_workTasks.TryGetValue(handle,out task)) return;
            _workTasks.Remove(handle);
            if (!_spawnedUnits.TryGetValue(handle,out vehicle) || vehicle==null || !vehicle.IsValid()) return;
            try
            {
                Rage.Ped driver;
                if (_unitDrivers.TryGetValue(handle,out driver) && driver != null && driver.IsValid())
                    Rage.Native.NativeFunction.Natives.TASK_ENTER_VEHICLE(driver,vehicle,10000,-1,1f,1,0);
            }
            catch (Exception ex) { Log("Regreso al vehículo: " + ex.Message); }
        }
        private DateTime _lastHudShowUtc = DateTime.MinValue;
        private string _lastHudText = string.Empty;
        private PlayerWindowPolicy _windowPolicy;
        private DateTime _nextWindowPollUtc = DateTime.MinValue;

        /// <summary>Loads the [Player] window settings from ecocore.ini (no driving or physics changes).</summary>
        public void ConfigurePlayerWindows(IEcoGlobalConfig global)
        {
            _windowPolicy = new PlayerWindowPolicy(PlayerWindowSettings.FromGlobal(global));
        }

        /// <summary>Rolls the driver window down while aiming and back up after a short delay.</summary>
        public void TickPlayerWindows()
        {
            PlayerWindowPolicy policy = _windowPolicy;
            if (policy == null) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _nextWindowPollUtc).TotalMilliseconds < 100) return;
            _nextWindowPollUtc = now;
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped == null || !ped.IsValid()) return;
                Rage.Vehicle vehicle = null;
                try { if (ped.IsInAnyVehicle(false)) vehicle = ped.CurrentVehicle; } catch { }
                bool inVehicle = vehicle != null && vehicle.IsValid();
                bool aiming = false;
                if (inVehicle)
                {
                    try { aiming = Rage.Native.NativeFunction.Natives.IS_PLAYER_FREE_AIMING<bool>(Rage.Game.LocalPlayer); } catch { }
                }
                ApplyPlayerWindowAction(vehicle, policy.Update(inVehicle, aiming, now));
            }
            catch { }
        }

        /// <summary>Handles "eco windows [down|up|toggle|status]" on the game fiber.</summary>
        public void HandlePlayerWindowsCommand(string argument)
        {
            PlayerWindowPolicy policy = _windowPolicy;
            if (policy == null) return;
            PlayerWindowCommand command = PlayerWindowPolicy.ParseCommand(argument);
            if (command == PlayerWindowCommand.None)
            {
                EcoOutput.Print("[EcoCore] Uso: eco windows <down|up|toggle|status>");
                return;
            }
            if (command == PlayerWindowCommand.Status)
            {
                EcoOutput.Print("[EcoCore] Ventanilla del conductor: " + (policy.IsWindowDown ? "bajada" : "subida") + ".");
                return;
            }
            Rage.Vehicle vehicle = null;
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped != null && ped.IsValid() && ped.IsInAnyVehicle(false)) vehicle = ped.CurrentVehicle;
            }
            catch { }
            if (vehicle == null || !vehicle.IsValid())
            {
                EcoOutput.Print("[EcoCore] Debes estar dentro de un vehículo para usar eco windows.");
                return;
            }
            PlayerWindowAction action = command == PlayerWindowCommand.Down ? policy.ManualDown()
                : command == PlayerWindowCommand.Up ? policy.ManualUp() : policy.ManualToggle();
            ApplyPlayerWindowAction(vehicle, action);
            EcoOutput.Print("[EcoCore] Ventanilla del conductor: " + (policy.IsWindowDown ? "bajada" : "subida") + ".");
        }

        private static void ApplyPlayerWindowAction(Rage.Vehicle vehicle, PlayerWindowAction action)
        {
            if (vehicle == null || !vehicle.IsValid()) return;
            try
            {
                if (action == PlayerWindowAction.RollDown) Rage.Native.NativeFunction.Natives.ROLL_DOWN_WINDOW(vehicle, 0);
                else if (action == PlayerWindowAction.RollUp) Rage.Native.NativeFunction.Natives.ROLL_UP_WINDOW(vehicle, 0);
            }
            catch { }
        }

        public LspdfrBridgeImpl(Action<string> log)
        {
            _log = log;
            try { _mixer = new EcoAudioMixer(Path.Combine(Path.Combine(PluginPaths.PluginDirectory, "EcoSystem"), "audio"), Log); } catch { _mixer = null; }
            _audio = new AudioBridge(this);
        }

        public IEcoAudioBridge Audio { get { return _audio; } }

        private readonly Dictionary<uint,int> _doorStates = new Dictionary<uint,int>();
        private bool _mpMapsRequested;
        public void EnableMultiplayerMaps()
        {
            if (_mpMapsRequested) return;
            try { Rage.Native.NativeFunction.Natives.ON_ENTER_MP(); _mpMapsRequested=true; }
            catch (Exception ex) { Log("Mapas multijugador: " + ex.Message); }
        }

        // Deterministic unique hash per door instance (model hash + position). Cached to avoid hashing every tick.
        private readonly Dictionary<string,uint> _doorHashCache = new Dictionary<string,uint>();
        private uint DoorCustomHash(StationDoor door)
        {
            uint cached;
            if (_doorHashByRef.TryGetValue(door,out cached)) return cached;
            string key=string.Format(System.Globalization.CultureInfo.InvariantCulture,"ecodoor_{0:X8}_{1:F1}_{2:F1}_{3:F1}",
                door.Id,door.Position.X,door.Position.Y,door.Position.Z);
            uint hash;
            if (_doorHashCache.TryGetValue(key,out hash)) { if (_doorHashByRef.Count>4096) _doorHashByRef.Clear(); _doorHashByRef[door]=hash; return hash; }
            try { hash=Rage.Native.NativeFunction.CallByName<uint>("GET_HASH_KEY",key); } catch { hash=0; }
            if (_doorHashCache.Count>1024) _doorHashCache.Clear();
            _doorHashCache[key]=hash;
            if (_doorHashByRef.Count>4096) _doorHashByRef.Clear();
            _doorHashByRef[door]=hash;
            return hash;
        }

        private int _doorRecheckAt;
        private readonly HashSet<uint> _activeDoors=new HashSet<uint>();
        private readonly HashSet<uint> _registeredDoors=new HashSet<uint>();
        private readonly Dictionary<StationDoor,uint> _doorHashByRef=new Dictionary<StationDoor,uint>();
        private readonly List<uint> _doorIdBuffer=new List<uint>(2);
        private readonly List<uint> _doorsToRelease=new List<uint>();
        private bool _sandyInteriorRequested;
        private DateTime _nextInteriorCheckUtc=DateTime.MinValue;

        // Vanilla interior that is closed by default: Sandy Shores Sheriff's Station (base-game MLO v_sheriff).
        private const double SandyInteriorX=1854.25, SandyInteriorY=3686.74, SandyInteriorZ=33.27;

        private void UpdateVanillaStationInteriors(EcoVector3 player)
        {
            DateTime now=DateTime.UtcNow;
            if (now<_nextInteriorCheckUtc) return;
            _nextInteriorCheckUtc=now.AddSeconds(5);
            if (_sandyInteriorRequested) return;
            double dx=player.X-SandyInteriorX, dy=player.Y-SandyInteriorY, dz=player.Z-SandyInteriorZ;
            if (dx*dx+dy*dy+dz*dz>140d*140d) return;
            try
            {
                Rage.Native.NativeFunction.Natives.REQUEST_IPL("v_sheriff");
                int interior=Rage.Native.NativeFunction.Natives.GET_INTERIOR_AT_COORDS<int>((float)SandyInteriorX,(float)SandyInteriorY,(float)SandyInteriorZ);
                if (interior!=0) Rage.Native.NativeFunction.Natives.PIN_INTERIOR_IN_MEMORY(interior);
                _sandyInteriorRequested=true;
                Log("Interior vanilla v_sheriff solicitado (Sandy Shores).");
            }
            catch (Exception ex) { Log("Interior vanilla v_sheriff: " + ex.Message); }
        }

        private int _doorCursor;
        public void UpdateStationDoors(IReadOnlyList<StationDoor> doors)
        {
            _activeDoors.Clear();
            bool recheck=unchecked(Environment.TickCount-_doorRecheckAt)>=0;
            if (recheck) _doorRecheckAt=Environment.TickCount+2000;
            try
            {
                EcoVector3 player=_world.GetPlayerPosition();
                UpdateVanillaStationInteriors(player);
                if (doors!=null && doors.Count>0)
                {
                    int batchSize = Math.Min(10, doors.Count);
                    if (_doorCursor >= doors.Count) _doorCursor = 0;
                    int start = _doorCursor;
                    for (int b=0; b<batchSize; b++)
                    {
                        int di = (start + b) % doors.Count;
                        StationDoor door = doors[di];
                    if (door==null || door.Id==0 || player.DistanceTo(door.Position)>=80) continue;
                    _doorIdBuffer.Clear();
                    // Registration never changes while the door exists: cache the native answer so the
                    // scan does not call IS_DOOR_REGISTERED_WITH_SYSTEM for every door on every pass.
                    bool known=_registeredDoors.Contains(door.Id);
                    if (known || Rage.Native.NativeFunction.CallByName<bool>("IS_DOOR_REGISTERED_WITH_SYSTEM",door.Id))
                    {
                        _registeredDoors.Add(door.Id);
                        _doorIdBuffer.Add(door.Id);
                    }
                    uint custom=DoorCustomHash(door);
                    if (custom!=0 && custom!=door.Id)
                    {
                        bool customKnown=_registeredDoors.Contains(custom);
                        if (!customKnown)
                        {
                            if (!Rage.Native.NativeFunction.CallByName<bool>("IS_DOOR_REGISTERED_WITH_SYSTEM",custom))
                                Rage.Native.NativeFunction.Natives.ADD_DOOR_TO_SYSTEM(custom,door.Id,(float)door.Position.X,(float)door.Position.Y,(float)door.Position.Z,false,false,false);
                            if (!Rage.Native.NativeFunction.CallByName<bool>("IS_DOOR_REGISTERED_WITH_SYSTEM",custom)) continue;
                            _registeredDoors.Add(custom);
                        }
                        _doorIdBuffer.Add(custom);
                    }
                    for (int hi=0; hi<_doorIdBuffer.Count; hi++)
                    {
                        uint id=_doorIdBuffer[hi];
                        _activeDoors.Add(id);
                        if (_doorStates.ContainsKey(id))
                        {
                            // Light re-check every ~2 s: unlock doors that a script re-locked or streamed in again.
                            if (recheck && Rage.Native.NativeFunction.CallByName<int>("DOOR_SYSTEM_GET_DOOR_STATE",id)!=0)
                                Rage.Native.NativeFunction.Natives.DOOR_SYSTEM_SET_DOOR_STATE(id,0,false,true);
                            continue;
                        }
                        int state=Rage.Native.NativeFunction.CallByName<int>("DOOR_SYSTEM_GET_DOOR_STATE",id);
                        if (state!=0)
                        {
                            // Soft unlock: state 0, no toggle request, force update so the door opens smoothly.
                            Rage.Native.NativeFunction.Natives.DOOR_SYSTEM_SET_DOOR_STATE(id,0,false,true);
                            _doorStates[id]=state;
                        }
                    }
                    }
                    _doorCursor = (start + batchSize) % doors.Count;
                }
            }
            catch (Exception ex) { Log("Puertas de estación: " + ex.Message); }
            if (_doorStates.Count==0) return;
            _doorsToRelease.Clear();
            foreach (KeyValuePair<uint,int> pair in _doorStates)
                if (!_activeDoors.Contains(pair.Key)) _doorsToRelease.Add(pair.Key);
            for (int i=0; i<_doorsToRelease.Count; i++)
            {
                uint id=_doorsToRelease[i];
                try
                {
                    if (Rage.Native.NativeFunction.CallByName<bool>("IS_DOOR_REGISTERED_WITH_SYSTEM",id) &&
                        Rage.Native.NativeFunction.CallByName<int>("DOOR_SYSTEM_GET_DOOR_STATE",id)==0)
                        Rage.Native.NativeFunction.Natives.DOOR_SYSTEM_SET_DOOR_STATE(id,_doorStates[id],false,false);
                }
                catch (Exception ex) { Log("Restauración de puerta: " + ex.Message); }
                _doorStates.Remove(id);
            }
        }

        private RAGENativeUI.MenuPool _stationPool;
        private RAGENativeUI.UIMenu _stationMenu;
        private Dictionary<RAGENativeUI.Elements.UIMenuItem, string> _stationActions;
        private Action<string> _stationSelected;
        private bool _stationMenuOpen;
        public bool IsStationMenuOpen { get { return _stationMenuOpen && _stationMenu != null && _stationMenu.Visible; } }

        public void OpenStationMenu(string title, string subtitle, IReadOnlyList<StationMenuItem> items, Action<string> selected)
        {
            CloseStationMenu();
            _stationPool = new RAGENativeUI.MenuPool();
            _stationMenu = new RAGENativeUI.UIMenu(title, subtitle);
            try { _stationMenu.WidthOffset = 120; } catch { }
            try { _stationMenu.MouseControlsEnabled = false; } catch { }
            _stationActions = new Dictionary<RAGENativeUI.Elements.UIMenuItem, string>();
            _stationSelected = selected;
            foreach (StationMenuItem option in items)
            {
                var item = new RAGENativeUI.Elements.UIMenuItem(option.Label);
                _stationActions[item] = option.Id;
                _stationMenu.AddItem(item);
            }
            _stationMenu.OnItemSelect += OnStationItem;
            _stationPool.Add(_stationMenu);
            try { _stationMenu.RefreshIndex(); } catch { }
            _stationMenu.Visible = true;
            _stationMenuOpen = true;
        }

        private void OnStationItem(RAGENativeUI.UIMenu menu, RAGENativeUI.Elements.UIMenuItem item, int index)
        {
            string id;
            if (_stationActions == null || !_stationActions.TryGetValue(item, out id)) return;
            Action<string> callback = _stationSelected;
            // Do not force-close before invoking the callback: submenus (OpenStationMenu) close the current one.
            if (callback != null) callback(id);
        }

        public void TickStationMenu()
        {
            if (_stationPool == null) return;
            if (_stationMenu == null || !_stationMenu.Visible) { CloseStationMenu(); return; }
            try { _stationPool.ProcessMenus(); } catch (Exception ex) { Log("Menú de estación: " + ex.Message); CloseStationMenu(); }
        }

        public void CloseStationMenu()
        {
            if (_stationMenu != null)
            {
                _stationMenu.OnItemSelect -= OnStationItem;
                _stationMenu.Visible = false;
            }
            _stationMenu = null; _stationPool = null; _stationActions = null; _stationSelected = null;
            _stationMenuOpen = false;
        }

        public bool SetStationPlayerPosition(EcoVector3 position)
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped == null || !ped.IsValid()) return false;
                ped.Position = new Vector3((float)position.X, (float)position.Y, (float)position.Z);
                return true;
            }
            catch { return false; }
        }

        public bool SetAvailableForCalls(bool available)
        {
            try { Functions.SetPlayerAvailableForCalls(available); return true; }
            catch { return false; }
        }

        public bool RestorePlayerCondition()
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped == null || !ped.IsValid() || !ped.IsAlive) return false;
                ped.Health = ped.MaxHealth;
                Rage.Native.NativeFunction.Natives.SET_PED_ARMOUR(ped,100);
                return true;
            }
            catch { return false; }
        }

        public bool EnterStationVehicle(int handle)
        {
            try
            {
                Rage.Entity entity;
                Rage.Ped ped=PlayerCharacter();
                if (ped==null || !ped.IsValid() || !_stationEntities.TryGetValue(handle,out entity)) return false;
                Rage.Vehicle vehicle=entity as Rage.Vehicle;
                if (vehicle==null || !vehicle.IsValid() || !Rage.Native.NativeFunction.Natives.IS_VEHICLE_SEAT_FREE<bool>(vehicle, -1, false)) return false;
                try { Rage.Native.NativeFunction.Natives.SET_VEHICLE_WINDOW_TINT(vehicle, 0); } catch { }
                Rage.Native.NativeFunction.Natives.SET_PED_INTO_VEHICLE(ped,vehicle,-1);
                return true;
            }
            catch { return false; }
        }

        public bool ApplyPlayerModelUniform(string modelName, bool withHeadgear, out string error)
        {
            error = null;
            try
            {
                Rage.Player player = Rage.Game.LocalPlayer;
                Rage.Ped ped = PlayerCharacter();
                if (player == null || ped == null || !ped.IsValid()) { error = "Jugador no disponible."; return false; }
                if (string.IsNullOrWhiteSpace(modelName)) { error = "Modelo vacío."; return false; }

                string cleanModel = modelName.Trim();
                Rage.Model model = new Rage.Model(cleanModel);
                if (!model.IsValid || !model.IsInCdImage || !model.IsPed) { error = "Modelo '" + cleanModel + "' no disponible en el juego."; return false; }
                if (!EnsureModelLoaded(model)) { error = "No se pudo cargar el modelo '" + cleanModel + "'."; return false; }

                var weapons = new List<KeyValuePair<uint, int>>();
                try
                {
                    foreach (Rage.WeaponDescriptor wd in ped.Inventory.Weapons)
                    {
                        if (wd != null) weapons.Add(new KeyValuePair<uint, int>(unchecked((uint)wd.Hash), wd.Ammo));
                    }
                }
                catch { }

                int armour = 0;
                try { armour = Rage.Native.NativeFunction.Natives.GET_PED_ARMOUR<int>(ped); } catch { }
                int health = ped.Health;
                Rage.Vehicle prevVehicle = null;
                int seatIndex = -2;
                try
                {
                    if (ped.IsInAnyVehicle(false))
                    {
                        prevVehicle = ped.CurrentVehicle;
                        seatIndex = ped.SeatIndex;
                    }
                }
                catch { }

                player.Model = model;
                Rage.GameFiber.Yield();
                Rage.Ped updated = PlayerCharacter();
                if (updated == null || !updated.IsValid()) { error = "No se pudo completar el cambio de modelo."; return false; }

                try { Rage.Native.NativeFunction.Natives.SET_PED_DEFAULT_COMPONENT_VARIATION(updated); } catch { }
                try
                {
                    if (withHeadgear)
                        Rage.Native.NativeFunction.Natives.SET_PED_PROP_INDEX(updated, 0, 0, 0, true);
                    else
                        Rage.Native.NativeFunction.Natives.CLEAR_PED_PROP(updated, 0);
                }
                catch { }

                for (int i = 0; i < weapons.Count; i++)
                {
                    try
                    {
                        Rage.Native.NativeFunction.Natives.GIVE_WEAPON_TO_PED(
                            updated, weapons[i].Key, Math.Max(0, weapons[i].Value), false, false);
                    }
                    catch { }
                }

                try
                {
                    if (health > 0) updated.Health = Math.Min(updated.MaxHealth, Math.Max(100, health));
                    Rage.Native.NativeFunction.Natives.SET_PED_ARMOUR(updated, armour > 0 ? armour : 100);
                }
                catch { }

                if (prevVehicle != null && prevVehicle.IsValid() && seatIndex >= -1)
                {
                    try { Rage.Native.NativeFunction.Natives.SET_PED_INTO_VEHICLE(updated, prevVehicle, seatIndex); } catch { }
                }

                if (!string.Equals(cleanModel, "s_m_m_paramedic_01", StringComparison.OrdinalIgnoreCase))
                {
                    try { Functions.SetPedAsCop(updated); } catch { }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log("ApplyPlayerModelUniform '" + modelName + "' error: " + ex.Message);
                return false;
            }
        }

        public ILspdfrGame Game { get { return _game; } }
        public ILspdfrWorld World { get { return _world; } }
        public ILspdfrPed Ped { get { return _ped; } }
        public ILspdfrVehicle Vehicle { get { return _vehicle; } }

        public bool RegisterCallout(Type calloutType)
        {
            if (calloutType == null) { Log("RegisterCallout: el tipo de callout es nulo."); return false; }
            if (!typeof(LSPD_First_Response.Mod.Callouts.Callout).IsAssignableFrom(calloutType))
            {
                Log("RegisterCallout: '" + calloutType.FullName + "' no hereda de LSPD_First_Response.Mod.Callouts.Callout.");
                return false;
            }
            lock (_sync)
            {
                if (_registeredCallouts.Contains(calloutType)) return true;
                try
                {
                    Functions.RegisterCallout(calloutType);
                    _registeredCallouts.Add(calloutType);
                    Log("Callout registrado en LSPDFR: " + calloutType.FullName + ".");
                    return true;
                }
                catch (NullReferenceException)
                {
                    Log("LSPDFR aún no está listo para registrar '" + calloutType.FullName + "'; se reintentará automáticamente.");
                    return false;
                }
                catch (Exception ex)
                {
                    Log("No se pudo registrar el callout '" + calloutType.FullName + "': " + ex.Message);
                    return false;
                }
            }
        }

        public bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error)
        {
            error = null;
            try
            {
                // Services without an LSPDFR native unit: use verified StopThePed API methods by reflection.
                if (unitType == EcoBackupUnitType.Tow || unitType == EcoBackupUnitType.Roadside || unitType == EcoBackupUnitType.Forensics)
                {
                    string method = unitType == EcoBackupUnitType.Forensics ? "callCoroner" : "callTowService";
                    string invokeError;
                    if (InvokeExternalApi("StopThePed", "StopThePed.API.Functions", method, out invokeError)) return true;
                    error = "StopThePed.API.Functions." + method + " no disponible: " + invokeError;
                    Log("RequestBackup " + unitType + " falló: " + error);
                    return false;
                }
                // Ambulance/Firetruck: try UltimateBackup verified API first; fall back to native LSPDFR backup.
                if (unitType == EcoBackupUnitType.Ambulance || unitType == EcoBackupUnitType.Firetruck)
                {
                    string ubMethod = unitType == EcoBackupUnitType.Ambulance ? "callAmbulance" : "callFireDepartment";
                    string ubError;
                    if (InvokeExternalApi("UltimateBackup", "UltimateBackup.API.Functions", ubMethod, out ubError))
                    {
                        Log("RequestBackup " + unitType + ": UltimateBackup.API.Functions." + ubMethod + "().");
                        return true;
                    }
                    Log("RequestBackup " + unitType + ": UltimateBackup no disponible (" + ubError + "); uso LSPDFR nativo.");
                }
                LSPD_First_Response.EBackupResponseType response = MapResponseType(responseType);
                LSPD_First_Response.EBackupUnitType unit = MapUnitType(unitType);
                Vector3 ragePosition = new Vector3((float)position.X, (float)position.Y, (float)position.Z);
                Rage.Vehicle vehicle = Functions.RequestBackup(ragePosition, response, unit);
                if (vehicle == null)
                {
                    error = "LSPDFR no devolvió ninguna unidad de refuerzo.";
                    return false;
                }
                if (unitType == EcoBackupUnitType.LocalUnit || unitType == EcoBackupUnitType.StateUnit)
                {
                    if (PoliceBackupRequested != null) PoliceBackupRequested();
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log("RequestBackup falló: " + ex.Message);
                return false;
            }
        }

        public IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius)
        {
            List<EcoVehicleInfo> result = new List<EcoVehicleInfo>();
            try
            {
                if (radius <= 0f) return result;
                Rage.Ped ped = PlayerCharacter();
                if (ped == null) return result;
                Vector3 center = ped.Position;
                Rage.Vehicle playerVehicle = null;
                try { playerVehicle = ped.CurrentVehicle; } catch { }
                Entity[] entities = Rage.World.GetEntities(center, radius, Rage.GetEntitiesFlags.ConsiderAllVehicles);
                if (entities == null) return result;
                for (int i = 0; i < entities.Length; i++)
                {
                    Rage.Vehicle vehicle = entities[i] as Rage.Vehicle;
                    if (vehicle == null || !vehicle.IsValid()) continue;
                    try
                    {
                        string modelName = string.Empty;
                        try { Model model = vehicle.Model; modelName = model.Name ?? string.Empty; } catch { }
                        string plate = string.Empty;
                        try { plate = vehicle.LicensePlate ?? string.Empty; } catch { }
                        bool isPlayer = playerVehicle != null && vehicle.Handle == playerVehicle.Handle;
                        result.Add(new EcoVehicleInfo(HandleToInt(vehicle.Handle), modelName, ToEcoVector3(vehicle.Position), vehicle.Speed, isPlayer, plate));
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        public bool SetPlayerVehicleSirenSilent(bool silent)
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                Rage.Vehicle vehicle = ped != null ? ped.CurrentVehicle : null;
                if (vehicle == null) return false;
                vehicle.IsSirenSilent = silent;
                return true;
            }
            catch { return false; }
        }

        public bool IsPlayerVehicleSirenOn
        {
            get
            {
                try
                {
                    Rage.Ped ped = PlayerCharacter();
                    Rage.Vehicle vehicle = ped != null ? ped.CurrentVehicle : null;
                    return vehicle != null && vehicle.IsSirenOn;
                }
                catch { return false; }
            }
        }

        public bool ArePlayerVehicleLightsOn { get { return IsPlayerVehicleSirenOn; } }

        public bool IsPlayerArmed
        {
            get
            {
                try
                {
                    Rage.Ped ped = PlayerCharacter();
                    return ped != null && (ped.IsAiming || ped.IsInCombat);
                }
                catch { return false; }
            }
        }

        public float GetPlayerVehicleSpeedMps()
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                Rage.Vehicle vehicle = ped != null ? ped.CurrentVehicle : null;
                return vehicle != null ? vehicle.Speed : 0f;
            }
            catch { return 0f; }
        }

        public EcoVector3 GetPlayerForwardVector()
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped == null) return new EcoVector3(0d, 1d, 0d);
                Rage.Vehicle vehicle = null;
                try { vehicle = ped.CurrentVehicle; } catch { }
                Vector3 forward = vehicle != null ? vehicle.ForwardVector : ped.ForwardVector;
                return new EcoVector3(forward.X, forward.Y, forward.Z);
            }
            catch { return new EcoVector3(0d, 1d, 0d); }
        }

        public string GetCurrentZoneName()
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped == null) return string.Empty;
                string street = Rage.World.GetStreetName(ped.Position);
                return string.IsNullOrWhiteSpace(street) ? "San Andreas" : street;
            }
            catch { return string.Empty; }
        }

        public string GetCurrentAgencyZone() { return GetCurrentZoneName(); }

        public string GetPlayerZoneCode()
        {
            try
            {
                Rage.Ped ped = PlayerCharacter();
                if (ped == null || !ped.IsValid()) return string.Empty;
                Vector3 p = ped.Position;
                IntPtr value = Rage.Native.NativeFunction.CallByName<IntPtr>("GET_NAME_OF_ZONE", p.X, p.Y, p.Z);
                return System.Runtime.InteropServices.Marshal.PtrToStringAnsi(value) ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        public bool PlayRadioAudioCue(string cueId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(cueId)) return false;
                string safe = string.Empty;
                for (int i = 0; i < cueId.Length; i++)
                {
                    char c = cueId[i];
                    if (char.IsLetterOrDigit(c) || c == '_' || c == '-') safe += c;
                }
                if (safe.Length == 0) return false;
                string pluginDirectory = PluginPaths.PluginDirectory;
                string path = Path.Combine(Path.Combine(Path.Combine(pluginDirectory, "EcoSystem"), "audio"), safe + ".wav");
                // WAV decoding and normalization happen on the mixer's worker.
                if (_mixer != null) return _mixer.PlaySequence(safe, new[] { path }, EcoAudioBus.Dispatch, 6000, 1200, null, 1f, 20);
                return false;
            }
            catch { return false; }
        }

        private static bool EnsureModelLoaded(Rage.Model model)
        {
            try
            {
                if (model.IsLoaded) return true;
                System.Reflection.MethodInfo[] methods = model.GetType().GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                for (int i = 0; i < methods.Length; i++)
                {
                    System.Reflection.MethodInfo m = methods[i];
                    if (!string.Equals(m.Name, "Load", StringComparison.OrdinalIgnoreCase) && !string.Equals(m.Name, "Request", StringComparison.OrdinalIgnoreCase)) continue;
                    System.Reflection.ParameterInfo[] ps = m.GetParameters();
                    try
                    {
                        if (ps.Length == 0) m.Invoke(model, null);
                        else if (ps.Length == 1 && ps[0].ParameterType == typeof(int)) m.Invoke(model, new object[] { 1500 });
                        else continue;
                    }
                    catch { }
                    if (model.IsLoaded) return true;
                }
            }
            catch { }
            return model.IsLoaded;
        }

        private static bool TryDriveTo(Rage.Ped driver, Vector3 target, float speed)
        {
            try
            {
                object tasks = driver.Tasks;
                if (tasks == null) return false;
                System.Reflection.MethodInfo[] methods = tasks.GetType().GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                for (int i = 0; i < methods.Length; i++)
                {
                    System.Reflection.MethodInfo m = methods[i];
                    if (!string.Equals(m.Name, "DriveToPosition", StringComparison.OrdinalIgnoreCase)) continue;
                    System.Reflection.ParameterInfo[] ps = m.GetParameters();
                    object[] args = new object[ps.Length];
                    bool ok = true;
                    for (int j = 0; j < ps.Length; j++)
                    {
                        Type t = ps[j].ParameterType;
                        string pn = (ps[j].Name ?? string.Empty).ToLowerInvariant();
                        if (t == typeof(Vector3)) args[j] = target;
                        else if (t == typeof(float) || t == typeof(double)) args[j] = pn.Contains("speed") ? (object)speed : (t == typeof(float) ? (object)10f : (object)10d);
                        else if (t.IsEnum) args[j] = Enum.ToObject(t, 0);
                        else if (t == typeof(bool)) args[j] = pn.Contains("straight") ? (object)false : (object)true;
                        else if (t == typeof(int)) args[j] = 0;
                        else { ok = false; break; }
                    }
                    if (!ok) continue;
                    try { m.Invoke(tasks, args); return true; } catch { }
                }
            }
            catch { }
            return false;
        }

        private readonly Dictionary<int, Rage.Blip> _stationBlips = new Dictionary<int, Rage.Blip>();
        private int _nextStationBlipId = -1;
        private readonly Dictionary<int, Rage.Entity> _stationEntities = new Dictionary<int, Rage.Entity>();

        public void DrawStationMarker(EcoVector3 position)
        {
            DrawStationMarker(position, null, 1.2f);
        }

        public void DrawStationMarker(EcoVector3 position, string label, float radius)
        {
            try
            {
                float groundZ = (float)position.Z;
                try
                {
                    float gz = Rage.Native.NativeFunction.CallByName<float>("GET_GROUND_Z_FOR_3D_COORD", (float)position.X, (float)position.Y, (float)position.Z);
                    if (Math.Abs(gz - (float)position.Z) <= 1.2f) groundZ = gz;
                }
                catch { }
                float r = radius <= 0f ? 1.2f : radius;
                Rage.Native.NativeFunction.Natives.DRAW_MARKER(1, (float)position.X, (float)position.Y, groundZ + 0.03f,
                    0f, 0f, 0f, 0f, 0f, 0f, r, r, .35f, 60, 135, 220, 95,
                    false, false, 2, false, 0, 0, false);
                if (!string.IsNullOrWhiteSpace(label))
                {
                    // 3D floating text via SET_DRAW_ORIGIN is only drawn close to the player.
                }
            }
            catch { }
        }

        private readonly Dictionary<int, Rage.Object> _sceneProps = new Dictionary<int, Rage.Object>();

        public bool SpawnSceneProp(string modelName, EcoVector3 position, float heading, out int handle, out string error)
        {
            handle = 0; error = null;
            try
            {
                if (_sceneProps.Count >= ScenePropBudget.HardLimit) { error = "Límite de objetos"; return false; }
                if (string.IsNullOrWhiteSpace(modelName)) { error = "Modelo vacío"; return false; }
                Rage.Model model = new Rage.Model(modelName);
                if (!model.IsInCdImage || !model.IsValid) { error = "Modelo no disponible"; return false; }
                // Request without waiting. The caller retries on a later frame.
                if (!model.IsLoaded) { model.Load(); error = "Modelo en carga"; return false; }
                Rage.Object obj = new Rage.Object(model, new Vector3((float)position.X, (float)position.Y, (float)position.Z), heading);
                if (!obj.IsValid()) { error = "Objeto inválido"; return false; }
                obj.IsPersistent = true;
                handle = HandleToInt(obj.Handle);
                _sceneProps[handle] = obj;
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public void DeleteSceneProp(int handle)
        {
            Rage.Object obj;
            if (!_sceneProps.TryGetValue(handle, out obj)) return;
            try { if (obj != null && obj.IsValid()) obj.Delete(); }
            catch (Exception ex) { Log("Limpieza de escena: " + ex.Message); }
            finally { _sceneProps.Remove(handle); }
        }

        public void CloseHostResources()
        {
            CloseStationMenu();
            UpdateStationDoors(null);
            foreach (int id in new List<int>(_spawnedUnits.Keys)) DismissEmergencyUnit(id);
            foreach (int id in new List<int>(_sceneProps.Keys)) DeleteSceneProp(id);
            foreach (int id in new List<int>(_stationBlips.Keys)) ReleaseStationEntity(id);
            foreach (int id in new List<int>(_stationEntities.Keys)) ReleaseStationEntity(id);
            if (_mixer != null) _mixer.Dispose();
        }

        public int CreateStationBlip(EcoVector3 position, string name)
        {
            try
            {
                Rage.Blip blip = new Rage.Blip(new Vector3((float)position.X, (float)position.Y, (float)position.Z));
                if (!blip.IsValid()) return 0;
                blip.Name = name;
                int id = _nextStationBlipId--;
                _stationBlips[id] = blip;
                return id;
            }
            catch (Exception ex) { Log("Blip de estación: " + ex.Message); return 0; }
        }

        public int CreateStationStaff(EcoVector3 position)
        {
            try
            {
                Rage.Model model = new Rage.Model("s_m_y_cop_01");
                if (!model.IsValid || !model.IsInCdImage || !model.IsPed) return 0;
                if (!model.IsLoaded) { try { model.Load(); } catch { } return 0; }
                Rage.Ped ped = new Rage.Ped(model, new Vector3((float)position.X, (float)position.Y, (float)position.Z), 0f);
                if (!ped.IsValid()) return 0;
                ped.IsPersistent = true;
                ped.BlockPermanentEvents = true;
                ped.IsPositionFrozen = true;
                int id = HandleToInt(ped.Handle);
                _stationEntities[id] = ped;
                return id;
            }
            catch (Exception ex) { Log("Personal de estación: " + ex.Message); return 0; }
        }

        public int CreateStationVehicle(string modelName, EcoVector3 position)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(modelName)) return 0;
                Rage.Model model = new Rage.Model(modelName);
                if (!model.IsValid || !model.IsInCdImage || !model.IsVehicle) return 0;
                if (!model.IsLoaded) { try { model.Load(); } catch { } return 0; }
                Vector3 pos = new Vector3((float)position.X, (float)position.Y, (float)position.Z);
                if (Rage.World.GetEntities(pos, 5f, Rage.GetEntitiesFlags.ConsiderAllVehicles).Length != 0) return 0;
                Rage.Vehicle vehicle = new Rage.Vehicle(model, pos, 0f);
                if (!vehicle.IsValid()) return 0;
                try { Rage.Native.NativeFunction.Natives.SET_VEHICLE_WINDOW_TINT(vehicle, 0); } catch { }
                vehicle.IsPersistent = true;
                int id = HandleToInt(vehicle.Handle);
                _stationEntities[id] = vehicle;
                return id;
            }
            catch (Exception ex) { Log("Vehículo de estación: " + ex.Message); return 0; }
        }

        public void ReleaseStationEntity(int handle)
        {
            try
            {
                Rage.Blip blip;
                if (_stationBlips.TryGetValue(handle, out blip))
                {
                    if (blip.IsValid()) blip.Delete();
                    _stationBlips.Remove(handle);
                    return;
                }
                Rage.Entity entity;
                if (!_stationEntities.TryGetValue(handle, out entity)) return;
                if (entity != null && entity.IsValid())
                {
                    Rage.Vehicle vehicle = entity as Rage.Vehicle;
                    Rage.Ped player = PlayerCharacter();
                    if (vehicle != null && player != null && player.CurrentVehicle != null && player.CurrentVehicle.Handle == vehicle.Handle)
                        vehicle.IsPersistent = false;
                    else entity.Delete();
                }
                _stationEntities.Remove(handle);
            }
            catch (Exception ex) { Log("Limpieza de estación: " + ex.Message); }
        }

        public bool IsModelAvailable(string modelName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(modelName)) return false;
                Rage.Model model = new Rage.Model(modelName.Trim());
                return model.IsInCdImage && model.IsValid;
            }
            catch { return false; }
        }

        public bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error)
        {
            handle = 0; error = null;
            try
            {
                if (modelCandidates == null || modelCandidates.Length == 0) { error = "sin modelos candidatos"; return false; }
                Rage.Model chosen = default(Rage.Model);
                string chosenName = null;
                for (int i = 0; i < modelCandidates.Length; i++)
                {
                    string name = modelCandidates[i];
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    Rage.Model candidate = new Rage.Model(name.Trim());
                    if (!candidate.IsInCdImage || !candidate.IsValid) continue;
                    chosen = candidate; chosenName = name.Trim(); break;
                }
                if (chosenName == null) { error = "ningún modelo disponible en el juego"; return false; }
                if (!EnsureModelLoaded(chosen)) { error = "modelo no cargado: " + chosenName; return false; }
                Vector3 sp = new Vector3((float)spawnPos.X, (float)spawnPos.Y, (float)spawnPos.Z);
                Vector3 tp = new Vector3((float)targetPos.X, (float)targetPos.Y, (float)targetPos.Z);
                Vector3 forward = tp - sp;
                float heading = (float)(Math.Atan2(-forward.X, forward.Y) * 180.0 / Math.PI);
                Rage.Vehicle vehicle = new Rage.Vehicle(chosen, sp, heading);
                if (vehicle == null || !vehicle.IsValid()) { error = "no se pudo crear el vehículo " + chosenName; return false; }
                try { vehicle.IsPersistent = true; } catch { }
                Rage.Ped driver = null;
                try { driver = vehicle.CreateRandomDriver(); } catch { }
                if (driver == null) { try { vehicle.Delete(); } catch { } error = "no se pudo crear el conductor"; return false; }
                try { driver.IsPersistent = true; } catch { }
                handle = HandleToInt(vehicle.Handle);
                _spawnedUnits[handle] = vehicle;
                _unitDrivers[handle] = driver;
                TaskUnitDriveTo(handle, targetPos, 14d);
                Log("Unidad " + service + " creada con modelo " + chosenName + " (handle " + handle + ").");
                return true;
            }
            catch (Exception ex) { error = ex.Message; Log("SpawnEmergencyUnit falló: " + ex.Message); return false; }
        }

        public bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid)
        {
            pos = new EcoVector3(); speedMps = 0d; isValid = false;
            try
            {
                Rage.Vehicle vehicle;
                if (!_spawnedUnits.TryGetValue(handle, out vehicle) || vehicle == null) return false;
                if (!vehicle.IsValid()) { _spawnedUnits.Remove(handle); return false; }
                pos = ToEcoVector3(vehicle.Position); speedMps = vehicle.Speed; isValid = true; return true;
            }
            catch { return false; }
        }

        public bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps)
        {
            try
            {
                Rage.Vehicle vehicle;
                if (!_spawnedUnits.TryGetValue(handle, out vehicle) || vehicle == null || !vehicle.IsValid()) return false;
                Rage.Ped driver = null;
                try { driver = vehicle.Driver; } catch { }
                if (driver == null) return false;
                Vector3 tp = new Vector3((float)targetPos.X, (float)targetPos.Y, (float)targetPos.Z);
                return TryDriveTo(driver, tp, (float)Math.Max(5d, speedMps));
            }
            catch { return false; }
        }

        public bool DismissEmergencyUnit(int handle)
        {
            try
            {
                _workTasks.Remove(handle);
                Rage.Vehicle vehicle;
                if (!_spawnedUnits.TryGetValue(handle, out vehicle)) return false;
                _spawnedUnits.Remove(handle);
                Rage.Ped ownedDriver;
                if (_unitDrivers.TryGetValue(handle,out ownedDriver))
                {
                    try { if (ownedDriver != null && ownedDriver.IsValid()) ownedDriver.Delete(); } catch { }
                    _unitDrivers.Remove(handle);
                }
                if (vehicle != null && vehicle.IsValid())
                {
                    vehicle.Delete();
                }
                return true;
            }
            catch { return false; }
        }

        public bool IsPedDead(int handle)
        {
            try
            {
                Rage.Vehicle vehicle;
                if (!_spawnedUnits.TryGetValue(handle, out vehicle) || vehicle == null || !vehicle.IsValid()) return false;
                Rage.Ped driver = vehicle.Driver;
                return driver != null && driver.IsDead;
            }
            catch { return false; }
        }

        public bool DrawHudText(string id, string text, float x, float y, float scale)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(id)) return false;
                if (string.IsNullOrWhiteSpace(text)) { HudEntry removed; _hud.TryRemove(id, out removed); return true; }
                _hud[id] = new HudEntry { Text = text, ExpiresUtc = DateTime.UtcNow.AddMilliseconds(1200) };
                return true;
            }
            catch { return false; }
        }

        /// <summary>Polls configured keys once per frame from the game fiber.</summary>
        public void PollKeys()
        {
            try
            {
                for (int i = 1; i <= 12; i++)
                {
                    Keys key = Keys.F1 + (i - 1);
                    bool down = false;
                    try { down = Rage.Game.IsKeyDown(key); } catch { down = false; }
                    if (down && !_keyWasDown[i]) _keyPressed[i] = true;
                    _keyWasDown[i] = down;
                }
            }
            catch { }
        }

        public bool IsKeyPressed(EcoKey key)
        {
            int index = (int)key;
            int baseKey = EcoKeys.BaseKey(key);
            int modifiers = EcoKeys.Modifiers(key);
            if (modifiers == 0 && baseKey >= 1 && baseKey <= 12)
            {
                bool pressed = _keyPressed[baseKey];
                _keyPressed[baseKey] = false;
                return pressed;
            }
            Keys mapped = MapKey(baseKey);
            if (mapped == Keys.None) return false;
            try
            {
                bool down = Rage.Game.IsKeyDown(mapped);
                if (down && modifiers != 0)
                {
                    bool ctrl = Rage.Game.IsKeyDown(Keys.ControlKey);
                    bool shift = Rage.Game.IsKeyDown(Keys.ShiftKey);
                    bool alt = Rage.Game.IsKeyDown(Keys.Menu);
                    if (((modifiers & (int)EcoKey.Ctrl) != 0) != ctrl) down = false;
                    if (((modifiers & (int)EcoKey.Shift) != 0) != shift) down = false;
                    if (((modifiers & (int)EcoKey.Alt) != 0) != alt) down = false;
                }
                bool wasDown;
                lock (_extraKeyWasDown)
                {
                    _extraKeyWasDown.TryGetValue(index, out wasDown);
                    _extraKeyWasDown[index] = down;
                }
                return down && !wasDown;
            }
            catch { return false; }
        }

        private static Keys MapKey(int baseKey)
        {
            if (baseKey >= 1 && baseKey <= 12) return Keys.F1 + (baseKey - 1);
            if ((baseKey >= 'A' && baseKey <= 'Z') || (baseKey >= '0' && baseKey <= '9')) return (Keys)baseKey;
            return Keys.None;
        }

        /// <summary>Main-thread housekeeping for the audio mixer (pause/ducking/cleanup).</summary>
        public void TickAudio()
        {
            try { if (_mixer != null) _mixer.Tick(); } catch { }
        }

        /// <summary>Renders queued HUD text lines into the game help box; called each frame from the game fiber.</summary>
        public void RenderHud()
        {
            try
            {
                if (_hud.IsEmpty) return;
                DateTime now = DateTime.UtcNow;
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, HudEntry> pair in _hud)
                {
                    HudEntry entry = pair.Value;
                    if (entry == null || entry.ExpiresUtc <= now) { HudEntry removed; _hud.TryRemove(pair.Key, out removed); continue; }
                    lines.Add(entry.Text);
                }
                if (lines.Count == 0) return;
                string combined = string.Join("\n", lines.ToArray());
                if (combined == _lastHudText && (now - _lastHudShowUtc).TotalMilliseconds < 300) return;
                _lastHudText = combined;
                _lastHudShowUtc = now;
                Rage.Game.DisplayHelp(combined, 350);
            }
            catch { }
        }

        private static bool InvokeExternalApi(string assemblySimpleName, string typeName, string methodName, out string error)
        {
            error = null;
            try
            {
                Type type = null;
                System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && type == null; i++)
                {
                    System.Reflection.Assembly asm = assemblies[i];
                    if (asm == null || !string.Equals(asm.GetName().Name, assemblySimpleName, StringComparison.OrdinalIgnoreCase)) continue;
                    type = asm.GetType(typeName, false);
                }
                if (type == null) { error = "tipo no cargado"; return false; }
                System.Reflection.MethodInfo method = type.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null);
                if (method == null) { error = "método no encontrado"; return false; }
                method.Invoke(null, null);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return false;
            }
        }

        private static LSPD_First_Response.EBackupResponseType MapResponseType(EcoBackupResponseType value)
        {
            switch (value)
            {
                case EcoBackupResponseType.Code2: return LSPD_First_Response.EBackupResponseType.Code2;
                case EcoBackupResponseType.Code3: return LSPD_First_Response.EBackupResponseType.Code3;
                case EcoBackupResponseType.Pursuit: return LSPD_First_Response.EBackupResponseType.Pursuit;
                case EcoBackupResponseType.SuspectTransporter: return LSPD_First_Response.EBackupResponseType.SuspectTransporter;
                default: throw new ArgumentOutOfRangeException("value");
            }
        }

        private static LSPD_First_Response.EBackupUnitType MapUnitType(EcoBackupUnitType value)
        {
            switch (value)
            {
                case EcoBackupUnitType.LocalUnit: return LSPD_First_Response.EBackupUnitType.LocalUnit;
                case EcoBackupUnitType.StateUnit: return LSPD_First_Response.EBackupUnitType.StateUnit;
                case EcoBackupUnitType.SwatTeam: return LSPD_First_Response.EBackupUnitType.SwatTeam;
                case EcoBackupUnitType.NooseTeam: return LSPD_First_Response.EBackupUnitType.NooseTeam;
                case EcoBackupUnitType.AirUnit: return LSPD_First_Response.EBackupUnitType.AirUnit;
                case EcoBackupUnitType.NooseAirUnit: return LSPD_First_Response.EBackupUnitType.NooseAirUnit;
                case EcoBackupUnitType.Ambulance: return LSPD_First_Response.EBackupUnitType.Ambulance;
                case EcoBackupUnitType.Firetruck: return LSPD_First_Response.EBackupUnitType.Firetruck;
                case EcoBackupUnitType.PrisonerTransport: return LSPD_First_Response.EBackupUnitType.PrisonerTransport;
                // Ambulance and Firetruck are safe fallbacks for services without a native LSPDFR unit.
                case EcoBackupUnitType.Tow: return LSPD_First_Response.EBackupUnitType.LocalUnit;
                case EcoBackupUnitType.Forensics: return LSPD_First_Response.EBackupUnitType.LocalUnit;
                case EcoBackupUnitType.Roadside: return LSPD_First_Response.EBackupUnitType.LocalUnit;
                default: throw new ArgumentOutOfRangeException("value");
            }
        }

        private static Rage.Ped PlayerCharacter()
        {
            try
            {
                Rage.Player player = Rage.Game.LocalPlayer;
                return player != null ? player.Character : null;
            }
            catch { return null; }
        }

        private static int HandleToInt(PoolHandle handle) { return unchecked((int)(uint)handle); }
        private static EcoVector3 ToEcoVector3(Vector3 value) { return new EcoVector3(value.X, value.Y, value.Z); }

        private void Log(string message)
        {
            Action<string> handler = _log;
            if (handler == null) return;
            try { handler(message); }
            catch { }
        }

        private sealed class AudioBridge : IEcoAudioBridge, IEcoSequenceAudioBridge, IEcoRadioEnvironment
        {
            private readonly LspdfrBridgeImpl _owner;
            public AudioBridge(LspdfrBridgeImpl owner) { _owner = owner; }
            public void SetRadioEnvironment(bool enabled, bool enRoute)
            {
                try
                {
                    if (_owner._mixer == null) return;
                    int hour = Rage.Native.NativeFunction.CallByName<int>("GET_CLOCK_HOURS");
                    uint weather = Rage.Native.NativeFunction.CallByName<uint>("GET_PREV_WEATHER_TYPE_HASH_NAME");
                    bool wet = weather == Rage.Game.GetHashKey("RAIN") || weather == Rage.Game.GetHashKey("THUNDER");
                    _owner._mixer.SetEnvironment(enabled, wet, hour >= 21 || hour < 6, enRoute);
                }
                catch { if (_owner._mixer != null) _owner._mixer.SetEnvironment(enabled, false, false, enRoute); }
            }
            public bool PlaySequence(string id, string[] paths, EcoAudioBus bus, int ttlMs, int durationHintMs,
                string dspProfile, float gain, int crossfadeMs)
            {
                try { return _owner._mixer != null && _owner._mixer.PlaySequence(id, paths, bus, ttlMs, durationHintMs, dspProfile, gain, crossfadeMs); }
                catch { return false; }
            }
            public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick = false)
            {
                try { return _owner._mixer != null && _owner._mixer.PlayCue(id, path, bus, ttlMs, durationHintMs, pttClick); }
                catch { return false; }
            }
            public bool PlayCue(string id, string path, EcoAudioBus bus, int ttlMs, int durationHintMs, bool pttClick, string dspProfile)
            {
                try { return _owner._mixer != null && _owner._mixer.PlayCue(id, path, bus, ttlMs, durationHintMs, pttClick, dspProfile); }
                catch { return false; }
            }
            public void StopBus(EcoAudioBus bus) { try { if (_owner._mixer != null) _owner._mixer.StopBus(bus); } catch { } }
            public bool PlayCue3D(string id, string path, EcoVector3 sourcePos, float maxDistance, int ttlMs, int durationHintMs = 1200)
            {
                try
                {
                    if (_owner._mixer == null) return false;
                    return _owner._mixer.PlayCue3D(id, path, sourcePos, _owner._world.GetPlayerPosition(), _owner.GetPlayerForwardVector(), maxDistance, ttlMs, durationHintMs);
                }
                catch { return false; }
            }
            public void SetAvoidOverlap(bool enabled) { try { if (_owner._mixer != null) _owner._mixer.Scheduler.AvoidOverlap = enabled; } catch { } }
            public void SetPushToTalk(bool active) { try { if (_owner._mixer != null) _owner._mixer.Scheduler.PushToTalk = active; } catch { } }
            public bool IsBusActive(EcoAudioBus bus) { try { return _owner._mixer != null && _owner._mixer.Scheduler.IsBusActive(bus); } catch { return false; } }
        }

        private sealed class GameAccessor : ILspdfrGame
        {
            public bool IsLoading { get { try { return Rage.Game.IsLoading; } catch { return true; } } }
            public bool IsPaused { get { try { return Rage.Game.IsPaused; } catch { return false; } } }
            public string PlayerName
            {
                get
                {
                    try { Rage.Player player = Rage.Game.LocalPlayer; return player != null && player.Name != null ? player.Name : string.Empty; }
                    catch { return string.Empty; }
                }
            }
            public int PlayerWantedLevel
            {
                get { try { Rage.Player player = Rage.Game.LocalPlayer; return player != null ? player.WantedLevel : 0; } catch { return 0; } }
                set
                {
                    try { if (value < 0) return; Rage.Player player = Rage.Game.LocalPlayer; if (player != null) player.WantedLevel = value; }
                    catch { }
                }
            }
            public void PrintToConsole(string message)
            {
                if (string.IsNullOrEmpty(message)) return;
                try { Rage.Game.Console.Print(message); } catch { }
            }
            public void ShowNotification(string message)
            {
                if (string.IsNullOrEmpty(message)) return;
                try { Rage.Game.DisplayNotification(message); } catch { }
            }
        }

        private sealed class WorldAccessor : ILspdfrWorld
        {
            public bool IsPlayerInVehicle
            {
                get
                {
                    try { Rage.Ped ped = PlayerCharacter(); return ped != null && ped.CurrentVehicle != null; }
                    catch { return false; }
                }
            }
            public EcoVector3 GetPlayerPosition()
            {
                try { Rage.Ped ped = PlayerCharacter(); if (ped != null) return ToEcoVector3(ped.Position); }
                catch { }
                return new EcoVector3();
            }
            public EcoVector3 GetNextPositionOnStreet(EcoVector3 position)
            {
                try { return ToEcoVector3(Rage.World.GetNextPositionOnStreet(new Vector3((float)position.X, (float)position.Y, (float)position.Z))); }
                catch { return position; }
            }
            public string GetStreetName(EcoVector3 position)
            {
                try { return Rage.World.GetStreetName(new Vector3((float)position.X, (float)position.Y, (float)position.Z)) ?? string.Empty; }
                catch { return string.Empty; }
            }
        }

        private sealed class PedAccessor : ILspdfrPed
        {
            public EcoPedInfo GetPlayerPed()
            {
                try
                {
                    Rage.Ped ped = PlayerCharacter();
                    if (ped == null) return null;
                    bool isAlive; try { isAlive = ped.IsAlive; } catch { isAlive = false; }
                    int health; try { health = ped.Health; } catch { health = 0; }
                    bool isInVehicle; try { isInVehicle = ped.CurrentVehicle != null; } catch { isInVehicle = false; }
                    return new EcoPedInfo(HandleToInt(ped.Handle), isAlive, health, ToEcoVector3(ped.Position), isInVehicle);
                }
                catch { return null; }
            }
        }

        private sealed class VehicleAccessor : ILspdfrVehicle
        {
            public EcoVehicleInfo GetPlayerVehicle()
            {
                try
                {
                    Rage.Ped ped = PlayerCharacter();
                    if (ped == null) return null;
                    Rage.Vehicle vehicle = ped.CurrentVehicle;
                    if (vehicle == null) return null;
                    string modelName = string.Empty;
                    try { Model model = vehicle.Model; modelName = model.Name ?? string.Empty; } catch { }
                    float speed = 0f; try { speed = vehicle.Speed; } catch { }
                    string plate = string.Empty; try { plate = vehicle.LicensePlate ?? string.Empty; } catch { }
                    return new EcoVehicleInfo(HandleToInt(vehicle.Handle), modelName, ToEcoVector3(vehicle.Position), speed, true, plate);
                }
                catch { return null; }
            }
        }
    }
}
