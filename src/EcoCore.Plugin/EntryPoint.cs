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
        private bool _lspdfrEventsSubscribed;
        private bool _shutdownDone;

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
                LspdfrBridge.Install(_bridge);

                // Background threads (HTTP, timers) post work here so events and game calls run on the main fiber.
                _gameThreadDispatcher = new GameThreadDispatcher(_kernel);
                EcoMainThread.Install(_gameThreadDispatcher);

                _kernel.Events.Subscribe<NotificationEvent>(OnNotification);

                _devTools = new DevTools(_kernel, delegate(string line) { _consoleLines.Enqueue(line); });
                RegisterConsoleCommands();

                _kernel.Start();

                Functions.OnOnDutyStateChanged += OnOnDutyStateChanged;
                _dutySubscribed = true;
                SubscribeLspdfrRadioEvents();
                try
                {
                    _stopThePedBridge = new StopThePedEventsBridge(PublishDialogueEvent, delegate(string line) { try { if (_kernel != null) _kernel.Log.Warn(line); } catch { } });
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
                        if (bridge != null) { bridge.PollKeys(); bridge.TickAudio(); bridge.TickStationMenu(); }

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
        }

        private void OnOnDutyStateChanged(bool onDuty)
        {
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

        private static readonly string[] EcoCalloutNames = { "BoloVehicleCallout", "DomesticDisturbanceCallout", "SuspectedDuiCallout", "CrimeSceneEvidenceCallout", "SuspiciousVehicleCallout" };

        private void SubscribeLspdfrRadioEvents()
        {
            try
            {
                LSPD_First_Response.Mod.API.Events.OnCalloutAccepted += OnLspdfrCalloutAccepted;
                LSPD_First_Response.Mod.API.Events.OnCalloutFinished += OnLspdfrCalloutFinished;
                LSPD_First_Response.Mod.API.Events.OnPursuitStarted += OnLspdfrPursuitStarted;
                LSPD_First_Response.Mod.API.Events.OnPursuitEnded += OnLspdfrPursuitEnded;
                LSPD_First_Response.Mod.API.Events.OnPulloverStarted += OnLspdfrPulloverStarted;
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
                string name = string.Empty;
                try { name = Functions.GetCalloutName(handle) ?? string.Empty; } catch { }
                if (name.IndexOf("EcoCore", StringComparison.OrdinalIgnoreCase) >= 0) return;
                for (int i = 0; i < EcoCalloutNames.Length; i++)
                    if (name.IndexOf(EcoCalloutNames[i], StringComparison.OrdinalIgnoreCase) >= 0) return;
                PublishPoliceRadio("dispatch", false);
            }
            catch { }
        }

        private void OnLspdfrCalloutFinished(LHandle handle) { PublishPoliceRadio("clear", false); }
        private void OnLspdfrPursuitStarted(LHandle handle) { PublishPoliceRadio("pursuit", false); }
        private void OnLspdfrPursuitEnded(LHandle handle) { PublishPoliceRadio("clear", false); }
        private void OnLspdfrPulloverStarted(LHandle handle) { PublishPoliceRadio("trafficStop", false); }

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
