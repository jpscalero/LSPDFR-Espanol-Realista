using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoDevTools;
using LSPD_First_Response.Mod.API;
using Rage;

namespace EcoCore.Plugin
{
    /// <summary>
    /// LSPDFR plugin entry point. LSPDFR creates this class and calls <see cref="Initialize"/>
    /// when the plugin loads and <see cref="Finally"/> when it unloads. It starts the EcoCore
    /// kernel, installs the LSPDFR bridge, registers the RPH console commands, ticks the kernel
    /// and EcoDevTools once per frame in a dedicated GameFiber, displays NotificationEvent
    /// notifications and publishes host events (player ready, wanted level, duty changes).
    /// </summary>
    public sealed class EntryPoint : LSPD_First_Response.Mod.API.Plugin
    {
        private sealed class GameThreadDispatcher : IEcoMainThreadDispatcher
        {
            private readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();
            private readonly EcoKernel _owner;

            public GameThreadDispatcher(EcoKernel owner) { _owner = owner; }

            public void Post(Action action)
            {
                if (action != null) _queue.Enqueue(action);
            }

            public int Drain(int maxActions)
            {
                int count = 0;
                Action action;
                while (count < maxActions && _queue.TryDequeue(out action))
                {
                    count++;
                    try { action(); }
                    catch (Exception ex)
                    {
                        try { if (_owner != null) _owner.Log.Error("Error in a main-thread action.", ex); }
                        catch { }
                    }
                }
                return count;
            }

            public void Clear()
            {
                Action ignored;
                while (_queue.TryDequeue(out ignored)) { }
            }
        }

        private readonly ConcurrentQueue<string> _consoleLines = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _notificationLines = new ConcurrentQueue<string>();
        private GameThreadDispatcher _gameThreadDispatcher;
        private readonly object _shutdownLock = new object();
        private volatile bool _stopping;
        private EcoKernel _kernel;
        private LspdfrBridgeImpl _bridge;
        private StopThePedEventsBridge _stopThePedBridge;
        private DevTools _devTools;
        private GameFiber _mainFiber;
        private bool _playerReady;
        private int _lastWantedLevel = -1;
        private bool _dutySubscribed;
        private bool _isOnDuty;
        private bool _lspdfrEventsSubscribed;
        private bool _shutdownDone;
        private DateTime _nextShotsPollUtc = DateTime.MinValue;
        private DateTime _lastShotsFiredUtc = DateTime.MinValue;
        private DateTime _lastVisualUtc = DateTime.MinValue;
        private DateTime _lastPulloverUtc = DateTime.MinValue;
        private DateTime _lastContrabandUtc = DateTime.MinValue;

        public override void Initialize()
        {
            try
            {
                string pluginDirectory = PluginPaths.PluginDirectory;
                string dataDirectory = Path.Combine(pluginDirectory, "EcoSystem");
                NativeSqlite.EnsureLoaded(pluginDirectory);

                EcoKernelOptions options = new EcoKernelOptions();
                options.DataDirectory = dataDirectory;
                options.ConsoleSink = delegate(string line) { _consoleLines.Enqueue(line); };

                _kernel = new EcoKernel(options);
                _kernel.ResourceDisabled += OnResourceDisabled;

                // The bridge is installed before the kernel starts so resources can register
                // callouts or request backup during OnLoad.
                _bridge = new LspdfrBridgeImpl(delegate(string line) { _consoleLines.Enqueue("[EcoCore] " + line); });
                _bridge.PoliceBackupRequested = delegate { PublishPoliceRadio("backup", false); };
                LspdfrBridge.Install(_bridge);

                // Background threads (HTTP, timers) post work here so events and game calls run on the main fiber.
                _gameThreadDispatcher = new GameThreadDispatcher(_kernel);
                EcoMainThread.Install(_gameThreadDispatcher);

                _kernel.Events.Subscribe<NotificationEvent>(OnNotification);

                _devTools = new DevTools(_kernel, delegate(string line) { _consoleLines.Enqueue(line); });
                RegisterConsoleCommands();

                _kernel.Start();
                try { _bridge.ConfigurePlayerWindows(_kernel.Global); } catch { }
                _kernel.Events.Subscribe<ConsoleCommandEvent>(OnEcoConsoleCommand);

                Functions.OnOnDutyStateChanged += OnOnDutyStateChanged;
                _dutySubscribed = true;
                SubscribeLspdfrRadioEvents();
                try
                {
                    _stopThePedBridge = new StopThePedEventsBridge(PublishDialogueEvent, delegate(string line) { try { if (_kernel != null) _kernel.Log.Warn(line); } catch { } }, OnStopThePedEntityEvent);
                    _stopThePedBridge.Bind();
                }
                catch (Exception ex) { try { if (_kernel != null) _kernel.Log.Warn("StopThePedEventsBridge no disponible: " + ex.Message); } catch { } }

                _mainFiber = GameFiber.StartNew(new ThreadStart(MainLoop), "EcoCore.MainLoop");

                try
                {
                    Game.Console.Print("[EcoCore] Started with " + _kernel.Resources.Loaded.Count + " resource(s). Data: " + dataDirectory);
                }
                catch { }
            }
            catch (Exception ex)
            {
                try { Game.Console.Print("[EcoCore] Failed to start: " + ex); }
                catch { }
                try
                {
                    if (_kernel != null) _kernel.Log.Error("EcoCore failed to start.", ex);
                }
                catch { }
                ShutdownCore();
            }
        }

        public override void Finally()
        {
            ShutdownCore();
        }

        private void MainLoop()
        {
            try
            {
                while (!_stopping)
                {
                    GameFiber.Yield();
                    if (_stopping) break;

                    try
                    {
                        DrainConsole();
                        PublishPlayerState();

                        GameThreadDispatcher dispatcher = _gameThreadDispatcher;
                        if (dispatcher != null)
                        {
                            EcoMainThread.SetMainThread(true);
                            try { dispatcher.Drain(64); }
                            finally { EcoMainThread.SetMainThread(false); }
                        }

                        LspdfrBridgeImpl bridge = _bridge;
                        if (bridge != null) { bridge.PollKeys(); bridge.TickPlayerWindows(); bridge.TickAudio(); bridge.TickStationMenu(); }

                        StopThePedEventsBridge stpBridge = _stopThePedBridge;
                        if (stpBridge != null) stpBridge.PollBind();

                        EcoKernel kernel = _kernel;
                        if (kernel != null) kernel.Tick();

                        DevTools devTools = _devTools;
                        if (devTools != null) devTools.Tick();

                        if (bridge != null) bridge.RenderHud();
                    }
                    catch (ThreadAbortException)
                    {
                        Thread.ResetAbort();
                        break;
                    }
                    catch (Exception ex)
                    {
                        try
                        {
                            EcoKernel kernel = _kernel;
                            if (kernel != null) kernel.Log.Error("Error in the EcoCore main loop.", ex);
                        }
                        catch { }
                    }
                }
            }
            catch (ThreadAbortException)
            {
                // LSPDFR or RAGE Plugin Hook aborts this fiber on unload.
                Thread.ResetAbort();
            }
        }

        private void RegisterConsoleCommands()
        {
            try
            {
                Game.AddConsoleCommands(new Type[] { typeof(EcoConsoleCommands) });
            }
            catch (Exception ex)
            {
                _consoleLines.Enqueue("[EcoCore] No se pudo registrar el comando de consola 'eco': " + ex.Message);
            }
            try
            {
                Game.AddConsoleCommands(new Type[] { typeof(EcoConsoleCommandsFallback) });
            }
            catch (Exception ex)
            {
                _consoleLines.Enqueue("[EcoCore] No se pudieron registrar los comandos alternativos de EcoDevTools: " + ex.Message);
            }
        }

        private void OnNotification(NotificationEvent evt)
        {
            if (evt == null) return;

            string line;
            if (string.IsNullOrEmpty(evt.Title)) line = evt.Message ?? string.Empty;
            else if (string.IsNullOrEmpty(evt.Message)) line = evt.Title;
            else line = evt.Title + ": " + evt.Message;

            _notificationLines.Enqueue(line);

            EcoKernel kernel = _kernel;
            if (kernel != null)
            {
                try { kernel.Log.Info("Notification [" + evt.Level + "]: " + line); }
                catch { }
            }
        }

        private void PublishPlayerState()
        {
            if (Game.IsLoading) return;

            Player player = Game.LocalPlayer;
            if (player == null) return;

            Ped character = player.Character;
            if (character == null) return;

            bool alive;
            try { alive = character.IsAlive; }
            catch { return; }
            if (!alive) return;

            if (!_playerReady)
            {
                _playerReady = true;
                _kernel.Events.Publish(new PlayerReadyEvent(player.Name) { Source = "EcoCore" });
                _kernel.Log.Info("Player ready: " + player.Name);
            }

            int wanted = player.WantedLevel;
            if (_lastWantedLevel < 0)
            {
                _lastWantedLevel = wanted;
                return;
            }
            if (wanted != _lastWantedLevel)
            {
                int previous = _lastWantedLevel;
                _lastWantedLevel = wanted;
                _kernel.Events.Publish(new PlayerWantedLevelChangedEvent(previous, wanted) { Source = "EcoCore" });
            }

            if (_isOnDuty)
            {
                DateTime now = DateTime.UtcNow;
                if (now >= _nextShotsPollUtc)
                {
                    _nextShotsPollUtc = now.AddMilliseconds(250);
                    bool shooting = false;
                    try { shooting = character.IsShooting; } catch { }
                    if (shooting && (now - _lastShotsFiredUtc).TotalSeconds >= 45d)
                    {
                        _lastShotsFiredUtc = now;
                        string zone = _bridge != null ? _bridge.GetPlayerZoneCode() : string.Empty;
                        PublishDialogueEvent(new UseOfForceEvent(player.Name, string.Empty, "Shots Fired", "Live discharge", zone) { Source = "LSPDFR" });
                    }
                }
            }
        }

        private void OnEcoConsoleCommand(ConsoleCommandEvent evt)
        {
            LspdfrBridgeImpl bridge = _bridge;
            if (bridge == null || evt == null) return;
            if (string.Equals(evt.Command, "windows", StringComparison.OrdinalIgnoreCase))
                bridge.HandlePlayerWindowsCommand(evt.Argument);
        }

        private void OnOnDutyStateChanged(bool onDuty)
        {
            _isOnDuty = onDuty;
            EcoKernel kernel = _kernel;
            if (kernel == null) return;

            try
            {
                kernel.Events.Publish(new PlayerOnDutyChangedEvent(onDuty) { Source = "EcoCore" });
                kernel.Log.Info("LSPDFR duty state changed: " + (onDuty ? "on duty" : "off duty") + ".");
            }
            catch (Exception ex)
            {
                try { kernel.Log.Error("Could not publish PlayerOnDutyChangedEvent.", ex); }
                catch { }
            }
        }

        private static readonly string[] EcoCalloutNames =
        {
            "BoloVehicleCallout", "DomesticDisturbanceCallout", "SuspectedDuiCallout",
            "CrimeSceneEvidenceCallout", "SuspiciousVehicleCallout",
            "BOLO Vehicle", "Domestic Disturbance", "Suspected DUI", "Crime Scene", "Suspicious Vehicle"
        };

        private static bool IsInternalCallout(string name, string friendly)
        {
            string combined = (name ?? string.Empty) + "|" + (friendly ?? string.Empty);
            if (combined.IndexOf("EcoCore", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            for (int i = 0; i < EcoCalloutNames.Length; i++)
                if (combined.IndexOf(EcoCalloutNames[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private void SubscribeLspdfrRadioEvents()
        {
            try
            {
                LSPD_First_Response.Mod.API.Events.OnCalloutAccepted += OnLspdfrCalloutAccepted;
                LSPD_First_Response.Mod.API.Events.OnCalloutFinished += OnLspdfrCalloutFinished;
                LSPD_First_Response.Mod.API.Events.OnPursuitStarted += OnLspdfrPursuitStarted;
                LSPD_First_Response.Mod.API.Events.OnPursuitEnded += OnLspdfrPursuitEnded;
                LSPD_First_Response.Mod.API.Events.OnPulloverStarted += OnLspdfrPulloverStarted;
                LSPD_First_Response.Mod.API.Events.OnPulloverDriverStopped += OnLspdfrPulloverDriverStopped;
                LSPD_First_Response.Mod.API.Events.OnPulloverOfficerApproachDriver += OnLspdfrPulloverApproach;
                LSPD_First_Response.Mod.API.Events.OnPedStopped += OnLspdfrPedStopped;
                LSPD_First_Response.Mod.API.Events.OnPedArrested += OnLspdfrPedArrested;
                LSPD_First_Response.Mod.API.Events.OnBackupUnitCreated += OnLspdfrBackupUnitCreated;
                LSPD_First_Response.Mod.API.Events.OnPursuitPedHasVisualChanged += OnLspdfrPursuitPedHasVisualChanged;
                LSPD_First_Response.Mod.API.Events.OnVehicleLookedUp += OnLspdfrVehicleLookedUp;
                LSPD_First_Response.Mod.API.Events.OnPedContrabandFound += OnLspdfrPedContrabandFound;
                _lspdfrEventsSubscribed = true;
            }
            catch (Exception ex)
            {
                try { if (_kernel != null) _kernel.Log.Warn("No se pudieron suscribir los eventos de radio de LSPDFR: " + ex.Message); } catch { }
            }
        }

        private void OnLspdfrCalloutAccepted(LHandle handle)
        {
            try
            {
                string raw = string.Empty;
                string friendly = string.Empty;
                try { raw = Functions.GetCalloutName(handle) ?? string.Empty; } catch { }
                try { friendly = Functions.GetCalloutFriendlyName(handle) ?? string.Empty; } catch { }
                if (IsInternalCallout(raw, friendly)) return;
                string zone = _bridge != null ? _bridge.GetPlayerZoneCode() : string.Empty;
                string agency = GuessAgencyFromZone(zone);
                string display = !string.IsNullOrWhiteSpace(friendly) ? friendly : raw;
                PublishDialogueEvent(new CalloutStartedEvent(display, raw, agency, zone, zone) { Source = "LSPDFR" });
            }
            catch { }
        }

        private void OnLspdfrCalloutFinished(LHandle handle)
        {
            try
            {
                string raw = string.Empty;
                string friendly = string.Empty;
                try { raw = Functions.GetCalloutName(handle) ?? string.Empty; } catch { }
                try { friendly = Functions.GetCalloutFriendlyName(handle) ?? string.Empty; } catch { }
                if (IsInternalCallout(raw, friendly)) return;
                string zone = _bridge != null ? _bridge.GetPlayerZoneCode() : string.Empty;
                string agency = GuessAgencyFromZone(zone);
                string display = !string.IsNullOrWhiteSpace(friendly) ? friendly : raw;
                PublishDialogueEvent(new CalloutCompletedEvent(display, raw, agency, zone, TimeSpan.Zero, "Finished") { Source = "LSPDFR" });
            }
            catch { }
        }

        private void OnLspdfrPursuitStarted(LHandle handle) { PublishPoliceRadio("pursuit", false); }
        private void OnLspdfrPursuitEnded(LHandle handle) { PublishPoliceRadio("clear", false); }

        private void OnLspdfrPulloverStarted(LHandle handle)
        {
            EmitPulloverRadio(handle, false);
        }

        private void OnLspdfrPulloverDriverStopped(LHandle handle)
        {
            EmitPulloverRadio(handle, true);
        }

        private void EmitPulloverRadio(LHandle handle, bool stopped)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                if (!stopped && (now - _lastPulloverUtc).TotalSeconds < 18d) return;
                if (stopped && (now - _lastPulloverUtc).TotalSeconds < 4d) return;
                _lastPulloverUtc = now;

                string plate = string.Empty;
                string vehType = string.Empty;
                string vehColor = string.Empty;
                try
                {
                    Ped suspect = Functions.GetPulloverSuspect(handle);
                    if (suspect != null && suspect.IsValid())
                    {
                        Vehicle v = null;
                        try { v = suspect.CurrentVehicle; } catch { }
                        if (v == null || !v.IsValid()) { try { v = suspect.LastVehicle; } catch { } }
                        ExtractVehicleMetadata(v, out plate, out vehType, out vehColor);
                        if (_bridge != null) _bridge.CaptureLiveSubject(suspect, v, "LSPDFR.Pullover");
                    }
                }
                catch { }
                string zone = _bridge != null ? _bridge.GetPlayerZoneCode() : string.Empty;
                string officer = string.Empty;
                try { if (Game.LocalPlayer != null) officer = Game.LocalPlayer.Name ?? string.Empty; } catch { }
                PublishDialogueEvent(new TrafficStopStartedEvent(plate, zone, officer, vehType, vehColor) { Source = "LSPDFR" });
            }
            catch { }
        }

        private void OnLspdfrPulloverApproach(LHandle handle)
        {
            try
            {
                Ped suspect = Functions.GetPulloverSuspect(handle);
                if (suspect != null && suspect.IsValid() && _bridge != null)
                {
                    Vehicle v = null;
                    try { v = suspect.CurrentVehicle; } catch { }
                    if (v == null || !v.IsValid()) { try { v = suspect.LastVehicle; } catch { } }
                    EcoLiveSubjectSnapshot snap = _bridge.CaptureLiveSubject(suspect, v, "LSPDFR.PulloverApproach");
                    if (snap != null) PublishDialogueEvent(new LiveSubjectIdentifiedEvent(snap, "LSPDFR") { Source = "LSPDFR" });
                }
            }
            catch { }
        }

        private void OnLspdfrPedStopped(Ped ped)
        {
            try
            {
                if (ped != null && ped.IsValid() && _bridge != null)
                {
                    Vehicle v = null;
                    try { v = ped.LastVehicle; } catch { }
                    EcoLiveSubjectSnapshot snap = _bridge.CaptureLiveSubject(ped, v, "LSPDFR.PedStopped");
                    if (snap != null) PublishDialogueEvent(new LiveSubjectIdentifiedEvent(snap, "LSPDFR") { Source = "LSPDFR" });
                }
            }
            catch { }
        }

        private void OnStopThePedEntityEvent(string eventName, object entity)
        {
            try
            {
                if (_bridge == null || string.IsNullOrEmpty(eventName)) return;
                Ped ped = entity as Ped;
                Vehicle veh = entity as Vehicle;
                EcoLiveSubjectSnapshot snap = null;
                if (ped != null && ped.IsValid())
                {
                    Vehicle pv = null;
                    try { pv = ped.CurrentVehicle ?? ped.LastVehicle; } catch { }
                    snap = _bridge.CaptureLiveSubject(ped, pv, "StopThePed." + eventName);
                }
                else if (veh != null && veh.IsValid())
                {
                    Ped drv = null;
                    try { drv = veh.Driver; } catch { }
                    snap = _bridge.CaptureLiveSubject(drv, veh, "StopThePed." + eventName);
                }
                else
                {
                    EcoLiveSubjectSnapshot scanned;
                    if (_bridge.TryScanClosestStoppedSubject(6.0, out scanned)) snap = scanned;
                }
                if (snap != null) PublishDialogueEvent(new LiveSubjectIdentifiedEvent(snap, "StopThePed") { Source = "StopThePed" });
            }
            catch { }
        }

        private void OnLspdfrPedArrested(Ped suspect, Ped arrestingOfficer)
        {
            try
            {
                string officer = string.Empty;
                string suspectName = "Detenido";
                try { if (Game.LocalPlayer != null) officer = Game.LocalPlayer.Name ?? string.Empty; } catch { }
                if (suspect != null && suspect.IsValid() && _bridge != null)
                {
                    Vehicle v = null;
                    try { v = suspect.LastVehicle; } catch { }
                    EcoLiveSubjectSnapshot snap = _bridge.CaptureLiveSubject(suspect, v, "LSPDFR.PedArrested");
                    if (snap != null && !string.IsNullOrWhiteSpace(snap.FullName))
                    {
                        suspectName = snap.FullName;
                        PublishDialogueEvent(new LiveSubjectIdentifiedEvent(snap, "LSPDFR.Arrest") { Source = "LSPDFR" });
                    }
                }
                PublishDialogueEvent(new RightsReadEvent(officer, suspectName, "Art. 520 LECrim") { Source = "LSPDFR" });
            }
            catch { }
        }

        private void OnLspdfrBackupUnitCreated(Vehicle veh, Vector3 spawnPoint, LSPD_First_Response.EBackupResponseType responseType, LSPD_First_Response.EBackupUnitType unitType, string agencyScriptName)
        {
            // LSPDFR also raises this event for ambient units. Explicit requests
            // made through our bridge are announced when the request succeeds.
        }

        private void OnLspdfrPursuitPedHasVisualChanged(LHandle pursuit, Ped ped, bool hasVisual, bool hasVisualIncludingHelicopters)
        {
            if (!_isOnDuty || !hasVisual) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastVisualUtc).TotalSeconds < 20d) return;
            _lastVisualUtc = now;
            PublishPoliceRadio("pursuit_visual", false);
        }

        private void OnLspdfrVehicleLookedUp(Vehicle veh, string licensePlate, EntityLookedUpOrigin origin)
        {
            try
            {
                string plate = licensePlate ?? string.Empty;
                string vehType = string.Empty;
                string vehColor = string.Empty;
                string modelName = string.Empty;
                bool stolen = false;
                if (veh != null && veh.IsValid())
                {
                    string vehPlate;
                    ExtractVehicleMetadata(veh, out vehPlate, out vehType, out vehColor);
                    if (string.IsNullOrWhiteSpace(plate)) plate = vehPlate;
                    try { Model m = veh.Model; modelName = m.Name ?? string.Empty; } catch { }
                    try { stolen = veh.IsStolen; } catch { }
                }
                string status = stolen ? "stolen" : "checked";
                if (_bridge != null && veh != null && veh.IsValid())
                {
                    Ped drv = null;
                    try { drv = veh.Driver; } catch { }
                    EcoLiveSubjectSnapshot snap = _bridge.CaptureLiveSubject(drv, veh, "LSPDFR.VehicleLookup");
                    if (snap != null) PublishDialogueEvent(new LiveSubjectIdentifiedEvent(snap, "LSPDFR") { Source = "LSPDFR" });
                }
                PublishDialogueEvent(new PlateQueriedEvent(plate, string.Empty, modelName, status, true, vehType, vehColor) { Source = "LSPDFR" });
            }
            catch { }
        }

        private void OnLspdfrPedContrabandFound(Ped ped, PedContraband contraband)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastContrabandUtc).TotalSeconds < 20d) return;
            _lastContrabandUtc = now;
            PublishPoliceRadio("contraband", false);
        }

        private static string GuessAgencyFromZone(string zone)
        {
            string z = (zone ?? string.Empty).ToUpperInvariant();
            if (z == "SANDY" || z == "PALETO" || z == "GRAPES" || z == "HARMO" || z == "DESRT" || z == "MTCHIL" ||
                z == "ZANCUDO" || z == "CHU" || z == "CMSW" || z == "RT68" || z == "GREATO" || z == "SLAB" ||
                z == "PALFOR" || z == "PALCOV" || z == "PROCOB")
                return "lssd";
            return "lspd";
        }

        private static void ExtractVehicleMetadata(Vehicle v, out string plate, out string vehType, out string vehColor)
        {
            plate = string.Empty;
            vehType = string.Empty;
            vehColor = string.Empty;
            if (v == null) return;
            try { if (!v.IsValid()) return; } catch { return; }
            try { plate = (v.LicensePlate ?? string.Empty).Trim(); } catch { }
            try
            {
                if (v.IsBike) vehType = "moto";
                else
                {
                    string model = string.Empty;
                    try { model = v.Model.Name ?? string.Empty; } catch { }
                    string m = model.ToLowerInvariant();
                    if (m.Contains("van") || m.Contains("rumpo") || m.Contains("speedo") || m.Contains("burrito") || m.Contains("youga") || m.Contains("jumpy") || m.Contains("zafira") || m.Contains("sprinter"))
                        vehType = "furgoneta";
                    else if (m.Contains("suv") || m.Contains("granger") || m.Contains("baller") || m.Contains("cavalcade") || m.Contains("pathfi") || m.Contains("patriot"))
                        vehType = "todoterreno";
                    else if (m.Contains("truck") || m.Contains("hauler") || m.Contains("phantom") || m.Contains("mule") || m.Contains("benson") || m.Contains("tow"))
                        vehType = "camion";
                    else
                        vehType = "turismo";
                }
            }
            catch { }
            try
            {
                System.Drawing.Color c = v.PrimaryColor;
                int max = Math.Max(c.R, Math.Max(c.G, c.B));
                int min = Math.Min(c.R, Math.Min(c.G, c.B));
                if (max < 48) vehColor = "negro";
                else if (min > 205) vehColor = "blanco";
                else if (max - min < 28) vehColor = "gris";
                else if (c.R > c.G + 45 && c.R > c.B + 45) vehColor = (c.G > 130 ? "amarillo" : "rojo");
                else if (c.B > c.R + 30 && c.B >= c.G) vehColor = "azul";
                else if (c.G > c.R + 25 && c.G > c.B + 20) vehColor = "verde";
                else if (c.R > 160 && c.G > 150 && c.B < 90) vehColor = "amarillo";
            }
            catch { }
        }

        private void PublishPoliceRadio(string action, bool panic)
        {
            EcoKernel kernel = _kernel;
            if (kernel == null || _stopping) return;
            try
            {
                EcoVector3 position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
                kernel.Events.Publish(new EmergencyRadioEvent(0, "police", action, panic, 0d, false, false, false, position, false) { Source = "LSPDFR" });
            }
            catch (Exception ex)
            {
                try { kernel.Log.Warn("No se pudo publicar el evento de radio LSPDFR '" + action + "': " + ex.Message); } catch { }
            }
        }

        private void PublishDialogueEvent(IEcoEvent evt)
        {
            if (evt == null || _stopping) return;
            EcoKernel kernel = _kernel;
            if (kernel == null) return;
            try { kernel.Events.Publish(evt); }
            catch (Exception ex) { try { kernel.Log.Warn("No se pudo publicar el evento de dialogo: " + ex.Message); } catch { } }
        }

        private void OnResourceDisabled(string message)
        {
            _consoleLines.Enqueue("[EcoCore] " + message);
        }

        private void DrainConsole()
        {
            string line;
            while (_consoleLines.TryDequeue(out line))
            {
                try { Game.Console.Print(line); }
                catch { }
            }
            while (_notificationLines.TryDequeue(out line))
            {
                try { Game.Console.Print("[EcoCore] Notificación: " + line); }
                catch { }
                try { Game.DisplayNotification(line); }
                catch { }
            }
        }

        private void ShutdownCore()
        {
            lock (_shutdownLock)
            {
                if (_shutdownDone) return;
                _shutdownDone = true;
            }

            _stopping = true;

            GameThreadDispatcher dispatcher = _gameThreadDispatcher;
            _gameThreadDispatcher = null;
            if (dispatcher != null)
            {
                EcoMainThread.Uninstall(dispatcher);
                dispatcher.Clear();
            }

            GameFiber mainFiber = _mainFiber;
            _mainFiber = null;
            if (mainFiber != null)
            {
                try
                {
                    if (mainFiber.IsAlive) mainFiber.Abort();
                }
                catch (ThreadAbortException)
                {
                    Thread.ResetAbort();
                }
                catch (Exception ex)
                {
                    try
                    {
                        EcoKernel kernel = _kernel;
                        if (kernel != null) kernel.Log.Warn("Could not abort the EcoCore main fiber: " + ex.Message);
                    }
                    catch { }
                }
            }

            try
            {
                if (_dutySubscribed)
                {
                    Functions.OnOnDutyStateChanged -= OnOnDutyStateChanged;
                    _dutySubscribed = false;
                }
            }
            catch { }

            try
            {
                if (_lspdfrEventsSubscribed)
                {
                    LSPD_First_Response.Mod.API.Events.OnCalloutAccepted -= OnLspdfrCalloutAccepted;
                    LSPD_First_Response.Mod.API.Events.OnCalloutFinished -= OnLspdfrCalloutFinished;
                    LSPD_First_Response.Mod.API.Events.OnPursuitStarted -= OnLspdfrPursuitStarted;
                    LSPD_First_Response.Mod.API.Events.OnPursuitEnded -= OnLspdfrPursuitEnded;
                    LSPD_First_Response.Mod.API.Events.OnPulloverStarted -= OnLspdfrPulloverStarted;
                    LSPD_First_Response.Mod.API.Events.OnPulloverDriverStopped -= OnLspdfrPulloverDriverStopped;
                    LSPD_First_Response.Mod.API.Events.OnPulloverOfficerApproachDriver -= OnLspdfrPulloverApproach;
                    LSPD_First_Response.Mod.API.Events.OnPedStopped -= OnLspdfrPedStopped;
                    LSPD_First_Response.Mod.API.Events.OnPedArrested -= OnLspdfrPedArrested;
                    LSPD_First_Response.Mod.API.Events.OnBackupUnitCreated -= OnLspdfrBackupUnitCreated;
                    LSPD_First_Response.Mod.API.Events.OnPursuitPedHasVisualChanged -= OnLspdfrPursuitPedHasVisualChanged;
                    LSPD_First_Response.Mod.API.Events.OnVehicleLookedUp -= OnLspdfrVehicleLookedUp;
                    LSPD_First_Response.Mod.API.Events.OnPedContrabandFound -= OnLspdfrPedContrabandFound;
                    _lspdfrEventsSubscribed = false;
                }
            }
            catch { }

            StopThePedEventsBridge stpBridge = _stopThePedBridge;
            _stopThePedBridge = null;
            if (stpBridge != null)
            {
                try { stpBridge.Dispose(); }
                catch { }
            }

            DevTools devTools = _devTools;
            _devTools = null;
            if (devTools != null)
            {
                try { devTools.Dispose(); }
                catch { }
            }

            LspdfrBridgeImpl bridge = _bridge;
            _bridge = null;

            EcoKernel kernelToStop = _kernel;
            _kernel = null;
            try { if (kernelToStop != null) kernelToStop.Shutdown(); }
            catch (Exception ex)
            {
                try { if (kernelToStop != null) kernelToStop.Log.Error("Error while shutting down EcoCore.", ex); }
                catch { }
            }
            try { if (kernelToStop != null) kernelToStop.Dispose(); }
            catch { }
            try { if (bridge != null) bridge.CloseHostResources(); }
            catch { }
            try { LspdfrBridge.Uninstall(bridge); }
            catch { }
        }
    }
}
