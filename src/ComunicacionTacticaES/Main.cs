using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using LSPD_First_Response;
using LSPD_First_Response.Engine.Scripting.Entities;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Attributes;
using Rage.Native;

namespace ComunicacionTacticaES
{
    /// <summary>
    /// ComunicacionTacticaES v0.3.2 — Bus de eventos tipado, mezclador continuo NAudio
    /// con Sidechain Ducking (-7 dB / 75 ms), telemetría JSON asíncrona y comandos RPH F4.
    /// </summary>
    public class Main : Plugin
    {
        internal const string PluginVersion = AssemblyMeta.Version;

        private static readonly string BaseLspdfrDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", "LSPDFR");
        private static readonly string IniPath = Path.Combine(BaseLspdfrDir, "ComunicacionTacticaES.ini");
        private static readonly string CustomAudioDir = Path.Combine(BaseLspdfrDir, "ComunicacionTacticaES", "Audio");
        private static readonly string MetricsPath = Path.Combine(BaseLspdfrDir, "ComunicacionTacticaES", "tactica_metrics.json");
        private static readonly string ScannerDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lspdfr", "audio", "scanner");

        private static Main _activeInstance;
        private static bool _consoleCommandsRegistered;
        private static readonly object _lifecycleLock = new object();

        private TacticalConfig _config;
        private LocationResolver _locationResolver;
        private TransmissionLibrary _library;
        private AudioQueueManager _audioQueue;
        private TypedEventBus _eventBus;
        private MetricsReporter _metricsReporter;
        private EmsFireMonitor _emsFireMonitor;
        private RadioRealityBinder _reality;

        private GameFiber _pumpFiber;
        private GameFiber _monitorFiber;
        private readonly object _fiberLock = new object();
        private readonly object _rngLock = new object();
        private readonly Random _rng = new Random();
        private readonly Dictionary<uint, DateTime> _reportedDeadCops = new Dictionary<uint, DateTime>();

        private volatile bool _onDuty;
        private volatile bool _shuttingDown;
        private bool _eventsHooked;
        private bool _dutyEventHooked;

        private DateTime _nextAmbientUtc = DateTime.MaxValue;
        private DateTime _lastScannerMuteRefreshUtc = DateTime.MinValue;
        private DateTime _lastMetricsPushUtc = DateTime.MinValue;
        private DateTime _lastArrestUtc = DateTime.MinValue;
        private bool _vanillaScannerMutedByPlugin;
        private bool _wasSuspectInVehicle;
        private bool _bailoutReportedThisPursuit;

        public override void Initialize()
        {
            InitializeRuntime(false);
        }

        public override void InitializeAgain()
        {
            InitializeRuntime(true);
        }

        private void InitializeRuntime(bool isReinit)
        {
            lock (_lifecycleLock)
            {
                _shuttingDown = false;
                _config = TacticalConfig.Load(IniPath);
                if (_locationResolver == null)
                {
                    _locationResolver = new LocationResolver(
                        ScannerDir,
                        delegate(string msg)
                        {
                            Game.LogTrivial(msg);
                        });
                }
                if (_library == null)
                {
                    _library = new TransmissionLibrary(CustomAudioDir);
                }
                if (_audioQueue == null || _audioQueue.IsDisposed)
                {
                    _audioQueue = new AudioQueueManager(
                        delegate
                        {
                            try { return Functions.GetIsAudioEngineBusy(); }
                            catch { return false; }
                        },
                        delegate { return _config.EnableRadioSubtitles; },
                        delegate { return _config.MasterVolume; },
                        delegate { return _config.ExternalAudioCooldownMs; }
                    );
                }
                if (_eventBus == null || isReinit)
                {
                    _eventBus = BuildConfiguredEventBus();
                    SubscribeEventBusHandlers();
                }
                if (_metricsReporter == null || _metricsReporter.IsDisposed)
                {
                    _metricsReporter = new MetricsReporter(MetricsPath);
                }
                if (_reality == null)
                {
                    _reality = new RadioRealityBinder(RequestRealBackup, SpawnFallbackUnit, LogRadioReality);
                }
                _emsFireMonitor = new EmsFireMonitor(_config, _audioQueue, _library, _locationResolver, _eventBus, _reality);

                _activeInstance = this;
                if (!_consoleCommandsRegistered)
                {
                    try
                    {
                        Game.AddConsoleCommands();
                        _consoleCommandsRegistered = true;
                    }
                    catch { }
                }

                if (!_dutyEventHooked)
                {
                    try { Functions.OnOnDutyStateChanged -= OnOnDutyStateChangedHandler; } catch { }
                    Functions.OnOnDutyStateChanged += OnOnDutyStateChangedHandler;
                    _dutyEventHooked = true;
                }

                PushMetricsSnapshot(false);
                Game.LogTrivial(isReinit
                    ? "[ComunicacionTacticaES] v" + PluginVersion + " reactivado limpiamente (InitializeAgain)."
                    : "[ComunicacionTacticaES] v" + PluginVersion + " inicializado (EventBus + NAudio Mixer + Sidechain Ducking).");
            }
        }

        private TypedEventBus BuildConfiguredEventBus()
        {
            CooldownMatrix matrix = new CooldownMatrix();
            matrix.SetCooldown(RadioEventCategory.Shift, "Greeting", 25000);
            matrix.SetCooldown(RadioEventCategory.TrafficStop, "Approach", 12000);
            matrix.SetCooldown(RadioEventCategory.TrafficStop, "End", 6000);
            matrix.SetCooldown(RadioEventCategory.ComputerCheck, "Vehicle", 10000);
            matrix.SetCooldown(RadioEventCategory.ComputerCheck, "Ped", 10000);
            matrix.SetCooldown(RadioEventCategory.Pursuit, "VisualLost", 36000);
            matrix.SetCooldown(RadioEventCategory.Pursuit, "Telemetry", 23000);
            matrix.SetCooldown(RadioEventCategory.Pursuit, "AirVisual", 42000);
            matrix.SetCooldown(RadioEventCategory.GunfireAlert, "10-33", 80000);
            matrix.SetCooldown(RadioEventCategory.EmsFire, "EmsDispatch*", 15000);
            matrix.SetCooldown(RadioEventCategory.EmsFire, "FireDispatch*", 15000);
            matrix.SetCooldown(RadioEventCategory.EmsFire, "EmsOnScene", 18000);
            matrix.SetCooldown(RadioEventCategory.EmsFire, "FireOnScene", 18000);
            matrix.SetCooldown(RadioEventCategory.EmsFire, "EmsPatientUpdate", 18000);
            matrix.SetCooldown(RadioEventCategory.EmsFire, "FireCleared", 18000);
            matrix.SetCooldown(RadioEventCategory.SystemTest, "*", 1200);

            TokenBucketLimiter bucket = new TokenBucketLimiter(10.0, 1.2);
            return new TypedEventBus(matrix, bucket);
        }

        private void SubscribeEventBusHandlers()
        {
            _eventBus.Subscribe<ShiftRadioEvent>(delegate(ShiftRadioEvent e)
            {
                _audioQueue.Enqueue(_library.BuildShiftGreeting(_config, e.IsNight, e.IsRaining));
            });

            _eventBus.Subscribe<CalloutRadioEvent>(delegate(CalloutRadioEvent e)
            {
                if (e.IsAccepted)
                {
                    _audioQueue.EnqueueDelayed(_library.BuildCalloutAck(_config, e.IncludePartner), 6200);
                }
                else
                {
                    _audioQueue.EnqueueDelayed(_library.BuildCalloutFinished(_config), 1100);
                }
            });

            _eventBus.Subscribe<TrafficStopRadioEvent>(delegate(TrafficStopRadioEvent e)
            {
                if (e.Subtype == "Start")
                {
                    _audioQueue.EnqueueDelayed(_library.BuildTrafficStopStart(_config, e.Location), 1100);
                }
                else if (e.Subtype == "Approach")
                {
                    // La unidad de apoyo solo se menciona si hay una patrulla real cerca.
                    RadioTransmission approach = _library.BuildTrafficStopApproach(_config, IsPatrolUnitNearby(150f));
                    if (approach != null) _audioQueue.EnqueueDelayed(approach, 900);
                }
                else if (e.Subtype == "End")
                {
                    _audioQueue.EnqueueDelayed(_library.BuildTrafficStopEnd(_config), 1000);
                }
                else if (e.Subtype == "Arrest")
                {
                    _audioQueue.EnqueueDelayed(_library.BuildArrest(_config), 1300);
                }
            });

            _eventBus.Subscribe<ComputerCheckRadioEvent>(delegate(ComputerCheckRadioEvent e)
            {
                if (e.Subtype == "Vehicle")
                {
                    _audioQueue.EnqueueDelayed(_library.BuildVehicleLookupResult(_config, e.VehicleAudio, e.IsStolen), 1400);
                }
                else if (e.Subtype == "Ped")
                {
                    RadioTransmission tx = _library.BuildPedLookupAlert(_config, e.IsWanted, e.HasBadLicense);
                    if (tx != null) _audioQueue.EnqueueDelayed(tx, 1400);
                }
            });

            _eventBus.Subscribe<PursuitRadioEvent>(delegate(PursuitRadioEvent e)
            {
                if (e.Subtype == "Start")
                {
                    _audioQueue.EnqueueDelayed(_library.BuildPursuitStart(_config, e.Location, e.BackupRequested), 1500);
                }
                else if (e.Subtype == "Bailout")
                {
                    _audioQueue.Enqueue(_library.BuildPursuitBailout(_config, e.Location, e.BackupRequested));
                }
                else if (e.Subtype == "VisualLost")
                {
                    _audioQueue.Enqueue(_library.BuildPursuitVisualLost(_config, e.Location, e.DirectionWav, e.DirectionEs));
                }
                else if (e.Subtype == "Telemetry")
                {
                    _audioQueue.Enqueue(_library.BuildPursuitTelemetry(_config, e.SpeedKmh, e.Location, e.DirectionWav, e.DirectionEs, e.HasAirUnit));
                }
                else if (e.Subtype == "AirVisual")
                {
                    _audioQueue.Enqueue(_library.BuildPursuitAirVisual());
                }
                else if (e.Subtype == "End")
                {
                    _audioQueue.EnqueueDelayed(_library.BuildPursuitEnd(_config, e.SuspectInCustody), 1400);
                }
            });

            _eventBus.Subscribe<GunfireRadioEvent>(delegate(GunfireRadioEvent e)
            {
                _audioQueue.Enqueue(_library.BuildGunfire1033Alert(_config, e.Location, e.BackupRequested, e.EmsRequested));
            });

            _eventBus.Subscribe<EmsFireRadioEvent>(delegate(EmsFireRadioEvent e)
            {
                if (e.DeferMs > 0) _audioQueue.EnqueueDelayed(e.PreparedTransmission, e.DeferMs);
                else _audioQueue.Enqueue(e.PreparedTransmission);
            });

            _eventBus.Subscribe<AmbientRadioEvent>(delegate(AmbientRadioEvent e)
            {
                RadioTransmission ambient = _library.BuildAmbientChatter(BuildAmbientContext());
                if (ambient != null) _audioQueue.Enqueue(ambient);
            });

            _eventBus.Subscribe<SystemTestRadioEvent>(delegate(SystemTestRadioEvent e)
            {
                // Encola una transmisión Low con BypassSelfCooldown para garantizar inicio en t=0
                // y una Critical diferida 750 ms para validar Sidechain Ducking (-7 dB / 75 ms).
                RadioTransmission bg = _library.BuildAmbientChatter();
                if (bg != null)
                {
                    bg.Priority = RadioPriority.Low;
                    bg.BypassSelfCooldown = true;
                    _audioQueue.Enqueue(bg);
                }
                RadioTransmission pri = _library.BuildCalloutAck(_config, true);
                if (pri != null)
                {
                    pri.Priority = RadioPriority.Critical;
                    pri.BypassSelfCooldown = true;
                    _audioQueue.EnqueueDelayed(pri, 750);
                }
            });
        }

        private TelemetrySnapshot BuildTelemetrySnapshot()
        {
            EventBusSnapshot bus = _eventBus != null ? _eventBus.GetSnapshot() : new EventBusSnapshot();
            TelemetrySnapshot snap = new TelemetrySnapshot();
            snap.Version = PluginVersion;
            snap.UpdatedUtcIso = DateTime.UtcNow.ToString("o");
            snap.PlayerCallsign = _config != null ? _config.PlayerCallsign : "1-Lincoln-18";
            snap.OnDuty = _onDuty;
            snap.MutedByUser = _audioQueue != null && _audioQueue.MutedByUser;
            snap.VanillaScannerMuted = _vanillaScannerMutedByPlugin;
            snap.WaveOutDeviceOpen = _audioQueue != null && _audioQueue.WaveOutDeviceOpen;
            snap.WaveOutReconnections = _audioQueue != null ? _audioQueue.WaveOutReconnections : 0;
            snap.CurrentDuckGain = _audioQueue != null ? _audioQueue.CurrentDuckGain : 1.0f;
            snap.QueuePending = _audioQueue != null ? _audioQueue.QueuePendingCount : 0;
            snap.ActiveBackgroundCount = _audioQueue != null ? _audioQueue.ActiveBackgroundCount : 0;
            snap.ActivePriorityCount = _audioQueue != null ? _audioQueue.ActivePriorityCount : 0;
            snap.PublishedEvents = bus.Published;
            snap.DeliveredEvents = bus.Delivered;
            snap.SuppressedByCooldown = bus.SuppressedCooldown;
            snap.SuppressedByRateLimit = bus.SuppressedRateLimit;
            snap.BucketTokens = bus.BucketTokens;
            snap.TransmissionsPlayed = _audioQueue != null ? _audioQueue.TransmissionsPlayed : 0;
            snap.YieldedToLspdfR = _audioQueue != null ? _audioQueue.YieldedToLspdfR : 0;
            snap.LastEventSummary = bus.LastEventSummary ?? "Ninguno";
            snap.LastEventUtcIso = bus.LastEventUtcIso ?? string.Empty;
            return snap;
        }

        private void PushMetricsSnapshot(bool flushSync)
        {
            if (_metricsReporter == null) return;
            _lastMetricsPushUtc = DateTime.UtcNow;
            _metricsReporter.EnqueueSnapshot(BuildTelemetrySnapshot());
            if (flushSync)
            {
                _metricsReporter.FlushSync(800);
            }
        }

        [ConsoleCommand(Name = "Tactica_Status", Description = "Muestra estado de ComunicacionTacticaES, mezclador NAudio y EventBus.")]
        public static void Command_TacticaStatus()
        {
            Main inst = _activeInstance;
            if (inst == null)
            {
                Game.LogTrivial("[ComunicacionTacticaES] Plugin no inicializado.");
                return;
            }
            TelemetrySnapshot s = inst.BuildTelemetrySnapshot();
            Game.LogTrivial(
                "[ComunicacionTacticaES] Estado v" + s.Version +
                " | OnDuty=" + s.OnDuty +
                " | Callsign=" + s.PlayerCallsign +
                " | Silenciado=" + s.MutedByUser +
                " | ScannerGTASilenciado=" + s.VanillaScannerMuted);
            Game.LogTrivial(
                "[ComunicacionTacticaES] Mixer WaveOutAbierto=" + s.WaveOutDeviceOpen +
                " | Reconexiones=" + s.WaveOutReconnections +
                " | DuckGain=" + s.CurrentDuckGain.ToString("0.000", CultureInfo.InvariantCulture) +
                " | Activos(Bg=" + s.ActiveBackgroundCount + ",Pri=" + s.ActivePriorityCount + ")" +
                " | Cola=" + s.QueuePending);
            Game.LogTrivial(
                "[ComunicacionTacticaES] EventBus Pub=" + s.PublishedEvents +
                " | Entregados=" + s.DeliveredEvents +
                " | Cooldown=" + s.SuppressedByCooldown +
                " | TokenBucket=" + s.SuppressedByRateLimit +
                " | Tokens=" + s.BucketTokens.ToString("0.00", CultureInfo.InvariantCulture) +
                " | Reproducidas=" + s.TransmissionsPlayed +
                " | CedidasLSPDFR=" + s.YieldedToLspdfR);
        }

        [ConsoleCommand(Name = "Tactica_Silenciar", Description = "Silencia o reactiva las voces de ComunicacionTacticaES sin reiniciar el plugin.")]
        public static void Command_TacticaSilenciar()
        {
            Main inst = _activeInstance;
            if (inst == null || inst._audioQueue == null)
            {
                Game.LogTrivial("[ComunicacionTacticaES] Cola no disponible.");
                return;
            }
            bool nextMuted = !inst._audioQueue.MutedByUser;
            inst._audioQueue.MutedByUser = nextMuted;
            inst.PushMetricsSnapshot(false);
            Game.LogTrivial("[ComunicacionTacticaES] Silencio tactico = " + (nextMuted ? "ACTIVADO" : "DESACTIVADO"));
        }

        [ConsoleCommand(Name = "Tactica_TestAudio", Description = "Prueba el mezclador continuo NAudio y el Sidechain Ducking (-7 dB / 75 ms).")]
        public static void Command_TacticaTestAudio()
        {
            Main inst = _activeInstance;
            if (inst == null || inst._shuttingDown || inst._eventBus == null)
            {
                Game.LogTrivial("[ComunicacionTacticaES] EventBus no disponible.");
                return;
            }
            if (inst._audioQueue != null && inst._audioQueue.MutedByUser)
            {
                inst._audioQueue.MutedByUser = false;
            }
            inst.StartFibers();
            bool ok = inst._eventBus.Publish(new SystemTestRadioEvent("DuckTest", RadioPriority.Critical));
            Game.LogTrivial("[ComunicacionTacticaES] Tactica_TestAudio lanzado (Sidechain Ducking -7dB/75ms, accepted=" + ok + ").");
        }

        [ConsoleCommand(Name = "Tactica_DumpMetrics", Description = "Fuerza el volcado inmediato de tactica_metrics.json y muestra ruta.")]
        public static void Command_TacticaDumpMetrics()
        {
            Main inst = _activeInstance;
            if (inst == null || inst._metricsReporter == null)
            {
                Game.LogTrivial("[ComunicacionTacticaES] MetricsReporter no disponible.");
                return;
            }
            inst.PushMetricsSnapshot(true);
            Game.LogTrivial("[ComunicacionTacticaES] Metricas exportadas en: " + inst._metricsReporter.OutputPath);
        }

        private void ApplyVanillaPoliceScannerMute(bool enable)
        {
            if (enable)
            {
                if (!_config.MuteVanillaPoliceScanner) return;
                try
                {
                    NativeFunction.Natives.SET_AUDIO_FLAG("PoliceScannerDisabled", true);
                    _vanillaScannerMutedByPlugin = true;
                    _lastScannerMuteRefreshUtc = DateTime.UtcNow;
                }
                catch { }
            }
            else
            {
                if (!_vanillaScannerMutedByPlugin) return;
                try
                {
                    NativeFunction.Natives.SET_AUDIO_FLAG("PoliceScannerDisabled", false);
                }
                catch { }
                _vanillaScannerMutedByPlugin = false;
            }
        }

        private void OnOnDutyStateChangedHandler(bool onDuty)
        {
            if (onDuty)
            {
                if (_shuttingDown || _audioQueue == null || _audioQueue.IsDisposed || _metricsReporter == null || _metricsReporter.IsDisposed)
                {
                    InitializeRuntime(true);
                }
                _onDuty = true;
                HookLspdfrEvents();
                StartFibers();
                ApplyVanillaPoliceScannerMute(true);
                ScheduleNextAmbientChatter();

                if (_config.EnableShiftGreeting)
                {
                    GameFiber.StartNew(delegate
                    {
                        GameFiber.Sleep(3500);
                        if (_onDuty && !_shuttingDown && _eventBus != null)
                        {
                            bool isNight = false;
                            bool isRain = false;
                            try
                            {
                                int hr = World.TimeOfDay.Hours;
                                isNight = (hr >= 20 || hr < 6);
                                float r = NativeFunction.Natives.GET_RAIN_LEVEL<float>();
                                isRain = (r > 0.25f);
                            }
                            catch { }
                            _eventBus.Publish(new ShiftRadioEvent(isNight, isRain));
                        }
                    }, "ComunicacionTacticaES.ShiftGreeting");
                }
                PushMetricsSnapshot(false);
                Game.LogTrivial("[ComunicacionTacticaES] v" + PluginVersion + " activo (10-8) como " + _config.PlayerCallsign + (_config.MuteVanillaPoliceScanner ? " | Escaner GTA silenciado." : "."));
            }
            else
            {
                _onDuty = false;
                UnhookLspdfrEvents();
                ApplyVanillaPoliceScannerMute(false);
                if (_audioQueue != null && !_audioQueue.IsDisposed) _audioQueue.ClearAllPending();
                if (_eventBus != null) _eventBus.ResetCooldowns();
                if (_emsFireMonitor != null) _emsFireMonitor.Reset();
                _reportedDeadCops.Clear();
                ResetPursuitState();
                PushMetricsSnapshot(false);
                Game.LogTrivial("[ComunicacionTacticaES] Fuera de servicio (10-7).");
            }
        }

        private void ResetPursuitState()
        {
            _wasSuspectInVehicle = false;
            _bailoutReportedThisPursuit = false;
        }

        private void StartFibers()
        {
            lock (_fiberLock)
            {
                if (_shuttingDown) return;
                if (_audioQueue == null || _audioQueue.IsDisposed) return;
                if (_pumpFiber == null || !_pumpFiber.IsAlive)
                {
                    _pumpFiber = GameFiber.StartNew(delegate
                    {
                        _audioQueue.RunPumpLoop();
                    }, "ComunicacionTacticaES.AudioPump");
                }
                if (_monitorFiber == null || !_monitorFiber.IsAlive)
                {
                    _monitorFiber = GameFiber.StartNew(MonitorLoop, "ComunicacionTacticaES.Monitor");
                }
            }
        }

        private void MonitorLoop()
        {
            while (!_shuttingDown)
            {
                try
                {
                    if (!_onDuty || Game.IsLoading)
                    {
                        GameFiber.Sleep(600);
                        continue;
                    }

                    _emsFireMonitor.Tick();
                    bool pursuitActive = false;
                    try { pursuitActive = Functions.GetActivePursuit() != null; } catch { }
                    RadioUnitSpawner.Tick(GetPlayerPositionSafe(), pursuitActive);
                    TickPursuitTelemetry();
                    TickGunfireAndOfficerSafety();

                    DateTime now = DateTime.UtcNow;
                    if (_config.MuteVanillaPoliceScanner && (now - _lastScannerMuteRefreshUtc).TotalSeconds >= 4.0)
                    {
                        ApplyVanillaPoliceScannerMute(true);
                    }

                    if ((now - _lastMetricsPushUtc).TotalSeconds >= 15.0)
                    {
                        PushMetricsSnapshot(false);
                    }

                    if (_config.EnableAmbientChatter && now >= _nextAmbientUtc)
                    {
                        bool isBusy = false;
                        try
                        {
                            isBusy = Functions.IsCalloutRunning()
                                || Functions.IsPlayerPerformingPullover()
                                || (Functions.GetActivePursuit() != null)
                                || _audioQueue.IsExternalBusyOrCoolingDown
                                || _audioQueue.HasPendingOrPlaying;
                        }
                        catch
                        {
                            isBusy = true;
                        }

                        if (!isBusy)
                        {
                            _eventBus.Publish(new AmbientRadioEvent());
                            ScheduleNextAmbientChatter();
                        }
                        else
                        {
                            _nextAmbientUtc = now.AddSeconds(28);
                        }
                    }

                    GameFiber.Sleep(450);
                }
                catch (ThreadAbortException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Game.LogTrivial("[ComunicacionTacticaES] Error en MonitorLoop: " + ex.Message);
                    GameFiber.Sleep(1000);
                }
            }
        }

        private void TickPursuitTelemetry()
        {
            if (!_config.EnablePursuitComms || !_config.EnablePursuitTelemetry) return;

            LHandle pursuit = null;
            try { pursuit = Functions.GetActivePursuit(); } catch { }
            if (pursuit == null)
            {
                ResetPursuitState();
                return;
            }

            Ped[] peds = null;
            try { peds = Functions.GetPursuitPeds(pursuit); } catch { }
            if (peds == null || peds.Length == 0) return;

            Ped primary = null;
            for (int i = 0; i < peds.Length; i++)
            {
                try
                {
                    Ped candidate = peds[i];
                    if (candidate != null && candidate.IsValid() && !candidate.IsDead && !Functions.IsPedArrested(candidate))
                    {
                        primary = candidate;
                        break;
                    }
                }
                catch { }
            }
            if (primary == null) return;

            bool inVeh = false;
            bool isOnFoot = false;
            Vector3 primaryPos = Vector3.Zero;
            float primaryHeading = 0f;
            float primarySpeed = 0f;
            try
            {
                inVeh = primary.IsInAnyVehicle(false);
                isOnFoot = primary.IsOnFoot;
                primaryPos = primary.Position;
                primaryHeading = primary.Heading;
                primarySpeed = primary.Speed;
            }
            catch
            {
                return;
            }

            if (inVeh)
            {
                _wasSuspectInVehicle = true;
            }
            else if (_wasSuspectInVehicle && !_bailoutReportedThisPursuit && isOnFoot)
            {
                _bailoutReportedThisPursuit = true;
                PursuitRadioEvent bailEvt = new PursuitRadioEvent("Bailout", RadioPriority.Critical, _locationResolver.Resolve(primaryPos));
                if (_reality != null)
                {
                    bailEvt.BackupRequested = _reality.WasGrantedWithin(AnnouncedUnitKind.Patrol, 45.0)
                        || RequestArrivingUnit(AnnouncedUnitKind.Patrol, EBackupResponseType.Pursuit);
                }
                _eventBus.Publish(bailEvt);
                return;
            }

            bool visLost = false;
            try { visLost = Functions.IsPedVisualLost(primary); } catch { }
            if (visLost)
            {
                if (_eventBus.CanPassCooldown(RadioEventCategory.Pursuit, "VisualLost"))
                {
                    PursuitRadioEvent lostEvt = new PursuitRadioEvent("VisualLost", RadioPriority.High, _locationResolver.Resolve(primaryPos));
                    lostEvt.DirectionWav = _locationResolver.ResolveDirectionWav(primaryHeading);
                    lostEvt.DirectionEs = LocationResolver.HeadingToSpanish(primaryHeading);
                    _eventBus.Publish(lostEvt);
                }
                return;
            }

            if (!_eventBus.CanPassCooldown(RadioEventCategory.Pursuit, "Telemetry"))
            {
                return;
            }

            float speedKmh = primarySpeed * 3.6f;
            float heading = primaryHeading;
            try
            {
                if (inVeh && primary.CurrentVehicle != null && primary.CurrentVehicle.IsValid())
                {
                    speedKmh = primary.CurrentVehicle.Speed * 3.6f;
                    heading = primary.CurrentVehicle.Heading;
                }
            }
            catch { }
            PursuitRadioEvent telEvt = new PursuitRadioEvent("Telemetry", RadioPriority.High, _locationResolver.Resolve(primaryPos));
            telEvt.SpeedKmh = speedKmh;
            telEvt.DirectionWav = _locationResolver.ResolveDirectionWav(heading);
            telEvt.DirectionEs = LocationResolver.HeadingToSpanish(heading);
            telEvt.HasAirUnit = _emsFireMonitor.IsAirUnitPresent;
            _eventBus.Publish(telEvt);
        }

        private static bool IsNonLethalWeaponHash(uint weaponHash)
        {
            switch (weaponHash)
            {
                case 0xA2719263u: // WEAPON_UNARMED
                case 0x3656C8C1u: // WEAPON_STUNGUN
                case 0x45CD9CF3u: // WEAPON_STUNGUN_MP
                case 0x060EC506u: // WEAPON_FIREEXTINGUISHER
                case 0x8BB05FD7u: // WEAPON_FLASHLIGHT
                case 0x497FACC3u: // WEAPON_FLARE
                case 0x0787F0BBu: // WEAPON_SNOWBALL
                case 0x34A67B97u: // WEAPON_PETROLCAN
                case 0x678B81B1u: // WEAPON_NIGHTSTICK
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsLethalShooting(Ped p)
        {
            try
            {
                if (p == null || !p.IsValid() || !p.IsShooting) return false;
                if (p.Inventory != null && p.Inventory.EquippedWeapon != null)
                {
                    uint hash = (uint)p.Inventory.EquippedWeapon.Hash;
                    if (IsNonLethalWeaponHash(hash)) return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void PruneReportedDeadCops(DateTime now)
        {
            if (_reportedDeadCops.Count == 0) return;
            List<uint> expired = null;
            foreach (KeyValuePair<uint, DateTime> kv in _reportedDeadCops)
            {
                if ((now - kv.Value).TotalMinutes >= 10.0)
                {
                    if (expired == null) expired = new List<uint>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    _reportedDeadCops.Remove(expired[i]);
                }
            }
        }

        private void TickGunfireAndOfficerSafety()
        {
            if (!_config.EnableGunfireAlertComms) return;
            if (!_eventBus.CanPassCooldown(RadioEventCategory.GunfireAlert, "10-33")) return;

            bool activeIncident = false;
            try { activeIncident = Functions.IsCalloutRunning() || (Functions.GetActivePursuit() != null) || Functions.IsPlayerPerformingPullover(); }
            catch { }
            if (!activeIncident) return;

            Ped player = Game.LocalPlayer.Character;
            if (player == null || !player.IsValid()) return;

            DateTime now = DateTime.UtcNow;
            PruneReportedDeadCops(now);

            bool alert = false;
            try
            {
                if (IsLethalShooting(player))
                {
                    alert = true;
                }
                else
                {
                    Ped[] nearby = World.GetAllPeds();
                    Vector3 pPos = player.Position;
                    for (int i = 0; i < nearby.Length; i++)
                    {
                        try
                        {
                            Ped p = nearby[i];
                            if (p == null || !p.IsValid() || p == player) continue;
                            if (Vector3.Distance(pPos, p.Position) > 55f) continue;

                            bool isCop = Functions.IsPedACop(p);
                            if (isCop && p.IsDead)
                            {
                                uint h = p.Handle.Value;
                                if (!_reportedDeadCops.ContainsKey(h))
                                {
                                    _reportedDeadCops[h] = now;
                                    alert = true;
                                    break;
                                }
                            }
                            else if (!isCop && IsLethalShooting(p))
                            {
                                alert = true;
                                break;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            if (alert)
            {
                GunfireRadioEvent gunEvt = new GunfireRadioEvent(GetPlayerLocationSafe());
                if (_reality != null)
                {
                    // Refuerzos y Medico 12 se piden antes de anunciarlos por radio,
                    // pero llegan por detras: nunca aparecen encima del agente.
                    gunEvt.BackupRequested = RequestArrivingUnit(AnnouncedUnitKind.Patrol, EBackupResponseType.Code3);
                    gunEvt.EmsRequested = RequestArrivingUnit(AnnouncedUnitKind.Ems, EBackupResponseType.Code3);
                }
                _eventBus.Publish(gunEvt);
            }
        }

        private void ScheduleNextAmbientChatter()
        {
            int minSec = _config.AmbientMinSeconds;
            int maxSec = _config.AmbientMaxSeconds;
            if (maxSec <= minSec)
            {
                // Defensa extra: nunca llamar a Random.Next con un rango invertido
                // aunque una futura configuracion llegue sin validar.
                _nextAmbientUtc = DateTime.UtcNow.AddSeconds(minSec);
                return;
            }
            int upperExclusive = maxSec == int.MaxValue ? int.MaxValue : maxSec + 1;
            int waitSec;
            lock (_rngLock)
            {
                waitSec = _rng.Next(minSec, upperExclusive);
            }
            _nextAmbientUtc = DateTime.UtcNow.AddSeconds(waitSec);
        }

        private int NextPercent()
        {
            lock (_rngLock)
            {
                return _rng.Next(100);
            }
        }

        private ResolvedLocation GetPlayerLocationSafe()
        {
            return _locationResolver.Resolve(GetPlayerPositionSafe());
        }

        private static Vector3 GetPlayerPositionSafe()
        {
            try
            {
                Ped p = Game.LocalPlayer.Character;
                if (p != null && p.IsValid())
                {
                    return p.Position;
                }
            }
            catch { }
            return Vector3.Zero;
        }

        private static Vehicle RequestRealBackup(Vector3 position, EBackupResponseType responseType, EBackupUnitType unitType)
        {
            try
            {
                // exactLocation: la unidad terrestre aparece en el punto de llegada que calcula
                // RadioArrivalPoint (calle a 70-130 m por detras), nunca encima del agente.
                // El aire se pide sin posicion exacta: despega de un helipuerto y vuela al servicio.
                bool exactLocation = RadioRealityBinder.UseExactLocation(unitType);
                return Functions.RequestBackup(position, responseType, unitType, null, exactLocation, false);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Pide una unidad que llegue por detras del agente. Si no hay una calle
        /// valida lejos del jugador, no se pide: preferimos no anunciarla antes que
        /// materializarla encima de el.
        /// </summary>
        private bool RequestArrivingUnit(AnnouncedUnitKind kind, EBackupResponseType responseType)
        {
            if (_reality == null) return false;

            Vector3 playerPos = GetPlayerPositionSafe();
            if (!RadioArrivalPoint.IsUsableOrigin(playerPos))
            {
                LogRadioReality(kind + "/" + responseType + " -> posicion del agente no valida; se omite para no crear la unidad en el origen del mapa.");
                return false;
            }
            Vector3 arrival;
            if (!RadioArrivalPoint.TryCompute(playerPos, GetPlayerHeadingSafe(), SnapToStreet, out arrival))
            {
                LogRadioReality(kind + "/" + responseType + " -> sin calle a mas de " +
                    RadioArrivalPoint.MinDistance.ToString("0", CultureInfo.InvariantCulture) +
                    " m del agente; se omite para no aparecer encima.");
                return false;
            }
            return _reality.Request(kind, arrival, responseType);
        }

        private static bool SpawnFallbackUnit(AnnouncedUnitKind kind, Vector3 position, out string detail)
        {
            return RadioUnitSpawner.TrySpawn(kind, position, GetPlayerPositionSafe(), out detail);
        }

        private static Vector3 SnapToStreet(Vector3 position)
        {
            return World.GetNextPositionOnStreet(position);
        }

        private static float GetPlayerHeadingSafe()
        {
            try
            {
                Ped p = Game.LocalPlayer.Character;
                if (p == null || !p.IsValid()) return 0f;
                Vehicle vehicle = p.CurrentVehicle;
                if (vehicle != null && vehicle.IsValid()) return vehicle.Heading;
                return p.Heading;
            }
            catch
            {
                return 0f;
            }
        }

        private static void LogRadioReality(string message)
        {
            try { Game.LogTrivial("[ComunicacionTacticaES] Radio-realidad: " + message); } catch { }
        }

        private static bool IsPatrolUnitNearby(float maxDistance)
        {
            try
            {
                Ped player = Game.LocalPlayer.Character;
                if (player == null || !player.IsValid()) return false;
                Vector3 pos = player.Position;
                Vehicle playerVehicle = player.CurrentVehicle;
                Vehicle[] vehicles = World.GetAllVehicles();
                for (int i = 0; i < vehicles.Length; i++)
                {
                    try
                    {
                        Vehicle v = vehicles[i];
                        if (v == null || !v.IsValid() || v == playerVehicle) continue;
                        if (Vector3.Distance(pos, v.Position) > maxDistance) continue;
                        Ped driver = v.Driver;
                        if (driver == null || !driver.IsValid() || driver.IsDead) continue;
                        if (Functions.IsPedACop(driver)) return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        private static int CountVehiclesNearby(float maxDistance)
        {
            int count = 0;
            try
            {
                Ped player = Game.LocalPlayer.Character;
                if (player == null || !player.IsValid()) return 0;
                Vector3 pos = player.Position;
                Vehicle[] vehicles = World.GetAllVehicles();
                for (int i = 0; i < vehicles.Length; i++)
                {
                    try
                    {
                        Vehicle v = vehicles[i];
                        if (v == null || !v.IsValid()) continue;
                        if (Vector3.Distance(pos, v.Position) <= maxDistance) count++;
                    }
                    catch { }
                }
            }
            catch { }
            return count;
        }

        private static bool IsPedModelNearby(string modelFragment, float maxDistance)
        {
            try
            {
                Ped player = Game.LocalPlayer.Character;
                if (player == null || !player.IsValid()) return false;
                Vector3 pos = player.Position;
                Ped[] peds = World.GetAllPeds();
                for (int i = 0; i < peds.Length; i++)
                {
                    try
                    {
                        Ped p = peds[i];
                        if (p == null || !p.IsValid() || p == player) continue;
                        if (Vector3.Distance(pos, p.Position) > maxDistance) continue;
                        string name = string.Empty;
                        try
                        {
                            string rawName = p.Model.Name;
                            name = rawName != null ? rawName.ToLowerInvariant() : string.Empty;
                        }
                        catch { }
                        if (name.IndexOf(modelFragment, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        private static bool IsVehicleModelNearby(float maxDistance, params string[] modelFragments)
        {
            try
            {
                Ped player = Game.LocalPlayer.Character;
                if (player == null || !player.IsValid()) return false;
                Vector3 pos = player.Position;
                Vehicle[] vehicles = World.GetAllVehicles();
                for (int i = 0; i < vehicles.Length; i++)
                {
                    try
                    {
                        Vehicle v = vehicles[i];
                        if (v == null || !v.IsValid()) continue;
                        if (Vector3.Distance(pos, v.Position) > maxDistance) continue;
                        string name = string.Empty;
                        try
                        {
                            string rawModel = v.Model.Name;
                            name = rawModel != null ? rawModel.ToLowerInvariant() : string.Empty;
                        }
                        catch { }
                        for (int m = 0; m < modelFragments.Length; m++)
                        {
                            if (name.IndexOf(modelFragments[m], StringComparison.OrdinalIgnoreCase) >= 0) return true;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        private AmbientChatterContext BuildAmbientContext()
        {
            AmbientChatterContext ctx = new AmbientChatterContext();
            try { ctx.IsRaining = NativeFunction.Natives.GET_RAIN_LEVEL<float>() > 0.25f; } catch { }
            ResolvedLocation loc = GetPlayerLocationSafe();
            ctx.ZoneKey = loc != null && loc.ZoneKey != null ? loc.ZoneKey : string.Empty;
            ctx.PoliceDogNearby = IsPedModelNearby("shepherd", 150f);
            ctx.SwatNearby = IsVehicleModelNearby(160f, "riot", "fbi2");
            ctx.TowTruckNearby = IsVehicleModelNearby(150f, "towtruck");
            ctx.EmsRecentlyActive = _emsFireMonitor != null && _emsFireMonitor.HasRecentEmsActivity(300.0);
            ctx.HeavyTraffic = CountVehiclesNearby(130f) >= 18;
            ctx.PatrolNearby = IsPatrolUnitNearby(150f);
            try { ctx.IsNight = World.TimeOfDay.Hours >= 20 || World.TimeOfDay.Hours < 6; } catch { }
            return ctx;
        }

        private static bool IsPursuitInCustody(LHandle handle)
        {
            try
            {
                Ped[] peds = Functions.GetPursuitPeds(handle);
                if (peds == null || peds.Length == 0) return false;
                bool any = false;
                for (int i = 0; i < peds.Length; i++)
                {
                    Ped p = peds[i];
                    if (p == null || !p.IsValid()) continue;
                    any = true;
                    if (!Functions.IsPedArrested(p) && !p.IsDead) return false;
                }
                return any;
            }
            catch
            {
                return false;
            }
        }

        private void HookLspdfrEvents()
        {
            if (_eventsHooked) return;
            Events.OnCalloutAccepted += OnCalloutAccepted;
            Events.OnCalloutFinished += OnCalloutFinished;
            Events.OnPulloverStarted += OnPulloverStarted;
            Events.OnPulloverOfficerApproachDriver += OnPulloverApproach;
            Events.OnPulloverEnded += OnPulloverEnded;
            Events.OnPursuitStarted += OnPursuitStarted;
            Events.OnPursuitPedHasVisualChanged += OnPursuitVisualChanged;
            Events.OnPursuitEnded += OnPursuitEnded;
            Events.OnPedArrested += OnPedArrested;
            Events.OnVehicleLookedUp += OnVehicleLookedUp;
            Events.OnPedLookedUp += OnPedLookedUp;
            Events.OnBackupUnitCreated += OnBackupUnitCreated;
            _eventsHooked = true;
        }

        private void UnhookLspdfrEvents()
        {
            if (!_eventsHooked) return;
            Events.OnCalloutAccepted -= OnCalloutAccepted;
            Events.OnCalloutFinished -= OnCalloutFinished;
            Events.OnPulloverStarted -= OnPulloverStarted;
            Events.OnPulloverOfficerApproachDriver -= OnPulloverApproach;
            Events.OnPulloverEnded -= OnPulloverEnded;
            Events.OnPursuitStarted -= OnPursuitStarted;
            Events.OnPursuitPedHasVisualChanged -= OnPursuitVisualChanged;
            Events.OnPursuitEnded -= OnPursuitEnded;
            Events.OnPedArrested -= OnPedArrested;
            Events.OnVehicleLookedUp -= OnVehicleLookedUp;
            Events.OnPedLookedUp -= OnPedLookedUp;
            Events.OnBackupUnitCreated -= OnBackupUnitCreated;
            _eventsHooked = false;
        }

        private void OnCalloutAccepted(LHandle handle)
        {
            if (!_config.EnableCalloutComms || !_onDuty) return;
            // La linea "en apoyo" solo suena si la patrulla se solicito y existe de verdad.
            bool partnerRequested = false;
            if (NextPercent() < 68 && _reality != null)
            {
                                    partnerRequested = RequestArrivingUnit(AnnouncedUnitKind.Patrol, EBackupResponseType.Code3);
            }
            CalloutRadioEvent evt = new CalloutRadioEvent(true);
            evt.IncludePartner = partnerRequested;
            _eventBus.Publish(evt);
        }

        private void OnCalloutFinished(LHandle handle)
        {
            if (!_config.EnableCalloutComms || !_onDuty) return;
            _eventBus.Publish(new CalloutRadioEvent(false));
            ScheduleNextAmbientChatter();
        }

        private void OnPulloverStarted(LHandle handle)
        {
            if (!_config.EnableTrafficStopComms || !_onDuty) return;
            _eventBus.Publish(new TrafficStopRadioEvent("Start", RadioPriority.High, GetPlayerLocationSafe()));
        }

        private void OnPulloverApproach(LHandle handle)
        {
            if (!_config.EnableTrafficStopComms || !_onDuty) return;
            if (NextPercent() < 40)
            {
                _eventBus.Publish(new TrafficStopRadioEvent("Approach", RadioPriority.Normal, null));
            }
        }

        private void OnPulloverEnded(LHandle handle, bool normalEnding)
        {
            if (!_config.EnableTrafficStopComms || !_onDuty || !normalEnding) return;
            if ((DateTime.UtcNow - _lastArrestUtc).TotalSeconds < 3.5) return;
            bool inPursuit = false;
            try { inPursuit = (Functions.GetActivePursuit() != null); }
            catch { }
            if (!inPursuit)
            {
                _eventBus.Publish(new TrafficStopRadioEvent("End", RadioPriority.Normal, null));
            }
        }

        private void OnVehicleLookedUp(Vehicle vehicle, string plateOrModel, EntityLookedUpOrigin origin)
        {
            if (!_config.EnableComputerCheckComms || !_onDuty) return;
            if (_config.AvoidNativeScannerOverlap && origin == EntityLookedUpOrigin.PoliceRadio) return;

            bool stolen = false;
            try { stolen = (vehicle != null && vehicle.IsValid() && vehicle.IsStolen); } catch { }
            ComputerCheckRadioEvent evt = new ComputerCheckRadioEvent("Vehicle", stolen ? RadioPriority.High : RadioPriority.Normal);
            evt.VehicleAudio = _locationResolver.ResolveVehicle(vehicle);
            evt.IsStolen = stolen;
            _eventBus.Publish(evt);
        }

        private void OnPedLookedUp(Ped ped, Persona persona, string rawName, EntityLookedUpOrigin origin)
        {
            if (!_config.EnableComputerCheckComms || !_onDuty || persona == null) return;
            if (_config.AvoidNativeScannerOverlap && origin == EntityLookedUpOrigin.PoliceRadio) return;

            bool wanted = false;
            bool badLic = false;
            try
            {
                wanted = persona.Wanted;
                badLic = (persona.ELicenseState == ELicenseState.Suspended ||
                          persona.ELicenseState == ELicenseState.Expired ||
                          persona.ELicenseState == ELicenseState.Unlicensed);
            }
            catch { }

            if (wanted || badLic)
            {
                ComputerCheckRadioEvent evt = new ComputerCheckRadioEvent("Ped", wanted ? RadioPriority.High : RadioPriority.Normal);
                evt.IsWanted = wanted;
                evt.HasBadLicense = badLic;
                _eventBus.Publish(evt);
            }
        }

        private void OnPursuitStarted(LHandle handle)
        {
            if (!_config.EnablePursuitComms || !_onDuty) return;
            ResetPursuitState();
            _eventBus.StampCooldown(RadioEventCategory.Pursuit, "Telemetry");
            _eventBus.StampCooldown(RadioEventCategory.Pursuit, "VisualLost");
            _eventBus.StampCooldown(RadioEventCategory.Pursuit, "AirVisual");
            Vector3 pursuitPos = GetPlayerPositionSafe();
            PursuitRadioEvent startEvt = new PursuitRadioEvent("Start", RadioPriority.Critical, _locationResolver.Resolve(pursuitPos));
            if (_reality != null)
            {
                startEvt.BackupRequested = RequestArrivingUnit(AnnouncedUnitKind.Patrol, EBackupResponseType.Pursuit);
            }
            _eventBus.Publish(startEvt);
        }

        private void OnPursuitVisualChanged(LHandle pursuit, Ped ped, bool hasVisual, bool playerHasVisual)
        {
            if (!_config.EnablePursuitComms || !_onDuty || !hasVisual) return;
            // Angel 1 solo habla si el helicoptero existe de verdad. Si no esta, se
            // solicita en silencio para que pueda incorporarse mas tarde.
            if (_emsFireMonitor.IsAirUnitPresent)
            {
                _eventBus.Publish(new PursuitRadioEvent("AirVisual", RadioPriority.High, null));
            }
            else if (_reality != null && !_reality.WasGrantedWithin(AnnouncedUnitKind.Air, 120.0) && NextPercent() < 35)
            {
                Vector3 airPos = GetPlayerPositionSafe();
                if (RadioArrivalPoint.IsUsableOrigin(airPos))
                {
                    _reality.Request(AnnouncedUnitKind.Air, airPos, EBackupResponseType.Code3);
                }
            }
        }

        private void OnPursuitEnded(LHandle handle)
        {
            if (!_config.EnablePursuitComms || !_onDuty) return;
            ResetPursuitState();
            PursuitRadioEvent endEvt = new PursuitRadioEvent("End", RadioPriority.High, null);
            endEvt.SuspectInCustody = IsPursuitInCustody(handle);
            _eventBus.Publish(endEvt);
            ScheduleNextAmbientChatter();
        }

        private void OnPedArrested(Ped suspect, Ped arrestingOfficer)
        {
            if (!_config.EnableArrestComms || !_onDuty) return;
            _lastArrestUtc = DateTime.UtcNow;
            bool inPursuit = false;
            try { inPursuit = (Functions.GetActivePursuit() != null); }
            catch { }
            if (!inPursuit)
            {
                _eventBus.Publish(new TrafficStopRadioEvent("Arrest", RadioPriority.Normal, null));
            }
        }

        private static AnnouncedUnitKind MapBackupUnitKind(EBackupUnitType unitType)
        {
            switch (unitType)
            {
                case EBackupUnitType.AirUnit:
                case EBackupUnitType.NooseAirUnit:
                    return AnnouncedUnitKind.Air;
                case EBackupUnitType.Ambulance:
                    return AnnouncedUnitKind.Ems;
                case EBackupUnitType.Firetruck:
                    return AnnouncedUnitKind.Fire;
                default:
                    return AnnouncedUnitKind.Patrol;
            }
        }

        private void OnBackupUnitCreated(Vehicle veh, Vector3 spawnPos, EBackupResponseType respType, EBackupUnitType unitType, string agencyScriptName)
        {
            if (!_onDuty || _emsFireMonitor == null) return;
            try
            {
                if (_reality != null)
                {
                    _reality.NotifyUnitCreated(MapBackupUnitKind(unitType));
                }
                _emsFireMonitor.OnBackupCreated(veh, spawnPos, respType, unitType, agencyScriptName);
            }
            catch (Exception ex)
            {
                Game.LogTrivial("[ComunicacionTacticaES] Error en evento de backup EMS/Bomberos: " + ex.Message);
            }
        }

        public override void Finally()
        {
            lock (_lifecycleLock)
            {
                _shuttingDown = true;
                _onDuty = false;
                if (_dutyEventHooked)
                {
                    try { Functions.OnOnDutyStateChanged -= OnOnDutyStateChangedHandler; } catch { }
                    _dutyEventHooked = false;
                }
                UnhookLspdfrEvents();
                ApplyVanillaPoliceScannerMute(false);
                ResetPursuitState();
                if (_emsFireMonitor != null) _emsFireMonitor.Reset();
                _reportedDeadCops.Clear();
            }

            // Detener GameFibers antes de liberar el mezclador NAudio para evitar carreras de apagado
            lock (_fiberLock)
            {
                if (_monitorFiber != null && _monitorFiber.IsAlive)
                {
                    try { _monitorFiber.Abort(); } catch { }
                }
                _monitorFiber = null;
                if (_pumpFiber != null && _pumpFiber.IsAlive)
                {
                    try { _pumpFiber.Abort(); } catch { }
                }
                _pumpFiber = null;
            }
            if (_audioQueue != null)
            {
                _audioQueue.Dispose();
            }
            PushMetricsSnapshot(true);
            if (_metricsReporter != null)
            {
                _metricsReporter.Dispose();
            }
            _activeInstance = null;
            Game.LogTrivial("[ComunicacionTacticaES] Plugin v" + PluginVersion + " descargado limpiamente.");
        }
    }
}
