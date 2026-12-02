using System;
using System.IO;
using System.Threading;
using LSPD_First_Response;
using LSPD_First_Response.Engine.Scripting.Entities;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ComunicacionTacticaES
{
    /// <summary>
    /// ComunicacionTacticaES v2.0 — Coordinación táctica integral en español neutro:
    /// - Telemetría viva de persecución (velocidad, rumbo, calles/zonas, abandono a pie, pérdida visual, Ángel 1).
    /// - Respuestas inteligentes de ordenador MDT (robo vehicular activo, órdenes de captura, licencias).
    /// - Alertas prioritarias 10-33 por disparos o agente herido en escena.
    /// - Despacho y coordinación real de Ambulancia (EMS vivo/DOA) y Bomberos (incluso proactivo por incendio).
    /// - Tráfico realista entre patrullas consciente de clima (lluvia) y horario (turno diurno/nocturno).
    /// </summary>
    public class Main : Plugin
    {
        private static readonly string BaseLspdfrDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", "LSPDFR");
        private static readonly string IniPath = Path.Combine(BaseLspdfrDir, "ComunicacionTacticaES.ini");
        private static readonly string CustomAudioDir = Path.Combine(BaseLspdfrDir, "ComunicacionTacticaES", "Audio");
        private static readonly string ScannerDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lspdfr", "audio", "scanner");

        private TacticalConfig _config;
        private LocationResolver _locationResolver;
        private TransmissionLibrary _library;
        private AudioQueueManager _audioQueue;
        private EmsFireMonitor _emsFireMonitor;

        private GameFiber _pumpFiber;
        private GameFiber _monitorFiber;
        private readonly Random _rng = new Random();

        private volatile bool _onDuty;
        private volatile bool _shuttingDown;
        private bool _eventsHooked;

        private DateTime _nextAmbientUtc = DateTime.MaxValue;
        private DateTime _lastAirVisualUtc = DateTime.MinValue;
        private DateTime _lastPlateCheckUtc = DateTime.MinValue;
        private DateTime _lastPedCheckUtc = DateTime.MinValue;
        private DateTime _lastTrafficStopEndUtc = DateTime.MinValue;
        private DateTime _lastPursuitTelemetryUtc = DateTime.MinValue;
        private DateTime _lastVisualLostAlertUtc = DateTime.MinValue;
        private DateTime _lastGunfireAlertUtc = DateTime.MinValue;
        private bool _wasSuspectInVehicle;
        private bool _bailoutReportedThisPursuit;

        public override void Initialize()
        {
            _config = TacticalConfig.Load(IniPath);
            _locationResolver = new LocationResolver(ScannerDir);
            _library = new TransmissionLibrary(CustomAudioDir);
            _audioQueue = new AudioQueueManager(
                delegate
                {
                    try { return Functions.GetIsAudioEngineBusy(); }
                    catch { return false; }
                },
                delegate { return _config.EnableRadioSubtitles; },
                delegate { return _config.MasterVolume; }
            );
            _emsFireMonitor = new EmsFireMonitor(_config, _audioQueue, _library, _locationResolver);

            Functions.OnOnDutyStateChanged += OnOnDutyStateChangedHandler;
            Game.LogTrivial("[ComunicacionTacticaES] v2.0 inicializado (Español neutro / Protocolo EE.UU.).");
        }

        private void OnOnDutyStateChangedHandler(bool onDuty)
        {
            _onDuty = onDuty;
            if (onDuty)
            {
                HookLspdfrEvents();
                StartFibers();
                ScheduleNextAmbientChatter();

                if (_config.EnableShiftGreeting)
                {
                    GameFiber.StartNew(delegate
                    {
                        GameFiber.Sleep(3500);
                        if (_onDuty && !_shuttingDown)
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
                            _audioQueue.Enqueue(_library.BuildShiftGreeting(_config, isNight, isRain));
                        }
                    }, "ComunicacionTacticaES.ShiftGreeting");
                }
                Game.LogTrivial("[ComunicacionTacticaES] Servicio activo (10-8) como " + _config.PlayerCallsign);
            }
            else
            {
                UnhookLspdfrEvents();
                if (_emsFireMonitor != null) _emsFireMonitor.Reset();
                ResetPursuitState();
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
                    TickPursuitTelemetry();
                    TickGunfireAndOfficerSafety();

                    DateTime now = DateTime.UtcNow;
                    if (_config.EnableAmbientChatter && now >= _nextAmbientUtc)
                    {
                        bool isBusy = false;
                        try
                        {
                            isBusy = Functions.IsCalloutRunning()
                                || Functions.IsPlayerPerformingPullover()
                                || (Functions.GetActivePursuit() != null)
                                || Functions.GetIsAudioEngineBusy()
                                || _audioQueue.HasPendingOrPlaying;
                        }
                        catch
                        {
                            isBusy = true;
                        }

                        if (!isBusy)
                        {
                            _audioQueue.Enqueue(_library.BuildAmbientChatter());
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

            DateTime now = DateTime.UtcNow;
            Ped[] peds = null;
            try { peds = Functions.GetPursuitPeds(pursuit); } catch { }
            if (peds == null || peds.Length == 0) return;

            Ped primary = null;
            for (int i = 0; i < peds.Length; i++)
            {
                if (peds[i] != null && peds[i].IsValid() && !peds[i].IsDead && !Functions.IsPedArrested(peds[i]))
                {
                    primary = peds[i];
                    break;
                }
            }
            if (primary == null) return;

            bool inVeh = primary.IsInAnyVehicle(false);
            if (inVeh)
            {
                _wasSuspectInVehicle = true;
            }
            else if (_wasSuspectInVehicle && !_bailoutReportedThisPursuit && primary.IsOnFoot)
            {
                _bailoutReportedThisPursuit = true;
                _lastPursuitTelemetryUtc = now;
                ResolvedLocation locBail = _locationResolver.Resolve(primary.Position);
                _audioQueue.Enqueue(_library.BuildPursuitBailout(_config, locBail));
                return;
            }

            bool visLost = false;
            try { visLost = Functions.IsPedVisualLost(primary); } catch { }
            if (visLost && (now - _lastVisualLostAlertUtc).TotalSeconds >= 36.0 && (now - _lastPursuitTelemetryUtc).TotalSeconds >= 10.0)
            {
                _lastVisualLostAlertUtc = now;
                _lastPursuitTelemetryUtc = now;
                float hdg = primary.Heading;
                ResolvedLocation locLost = _locationResolver.Resolve(primary.Position);
                _audioQueue.Enqueue(_library.BuildPursuitVisualLost(
                    _config,
                    locLost,
                    _locationResolver.ResolveDirectionWav(hdg),
                    LocationResolver.HeadingToSpanish(hdg)
                ));
                return;
            }

            if ((now - _lastPursuitTelemetryUtc).TotalSeconds >= 23.0)
            {
                _lastPursuitTelemetryUtc = now;
                float speedKmh = primary.Speed * 3.6f;
                float hdg = primary.Heading;
                if (inVeh && primary.CurrentVehicle != null && primary.CurrentVehicle.IsValid())
                {
                    speedKmh = primary.CurrentVehicle.Speed * 3.6f;
                    hdg = primary.CurrentVehicle.Heading;
                }
                ResolvedLocation loc = _locationResolver.Resolve(primary.Position);
                _audioQueue.Enqueue(_library.BuildPursuitTelemetry(
                    _config,
                    speedKmh,
                    loc,
                    _locationResolver.ResolveDirectionWav(hdg),
                    LocationResolver.HeadingToSpanish(hdg),
                    _emsFireMonitor.IsAirUnitPresent
                ));
            }
        }

        private void TickGunfireAndOfficerSafety()
        {
            if (!_config.EnableGunfireAlertComms) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastGunfireAlertUtc).TotalSeconds < 80.0) return;

            bool activeIncident = false;
            try { activeIncident = Functions.IsCalloutRunning() || (Functions.GetActivePursuit() != null) || Functions.IsPlayerPerformingPullover(); }
            catch { }
            if (!activeIncident) return;

            Ped player = Game.LocalPlayer.Character;
            if (player == null || !player.IsValid()) return;

            bool alert = false;
            try
            {
                if (player.IsShooting)
                {
                    alert = true;
                }
                else
                {
                    Ped[] nearby = World.GetAllPeds();
                    Vector3 pPos = player.Position;
                    for (int i = 0; i < nearby.Length; i++)
                    {
                        Ped p = nearby[i];
                        if (p == null || !p.IsValid() || p == player) continue;
                        if (Vector3.Distance(pPos, p.Position) > 55f) continue;
                        if ((Functions.IsPedACop(p) && p.IsDead) || (p.IsShooting && !Functions.IsPedACop(p)))
                        {
                            alert = true;
                            break;
                        }
                    }
                }
            }
            catch { }

            if (alert)
            {
                _lastGunfireAlertUtc = now;
                _audioQueue.Enqueue(_library.BuildGunfire1033Alert(_config, GetPlayerLocationSafe()));
            }
        }

        private void ScheduleNextAmbientChatter()
        {
            int waitSec = _rng.Next(_config.AmbientMinSeconds, _config.AmbientMaxSeconds + 1);
            _nextAmbientUtc = DateTime.UtcNow.AddSeconds(waitSec);
        }

        private ResolvedLocation GetPlayerLocationSafe()
        {
            Vector3 pos = Vector3.Zero;
            try
            {
                Ped p = Game.LocalPlayer.Character;
                if (p != null && p.IsValid())
                {
                    pos = p.Position;
                }
            }
            catch { }
            return _locationResolver.Resolve(pos);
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
            GameFiber.StartNew(delegate
            {
                GameFiber.Sleep(4200);
                if (_onDuty && !_shuttingDown)
                {
                    _audioQueue.Enqueue(_library.BuildCalloutAck(_config));
                }
            }, "ComunicacionTacticaES.CalloutAck");
        }

        private void OnCalloutFinished(LHandle handle)
        {
            if (!_config.EnableCalloutComms || !_onDuty) return;
            _audioQueue.Enqueue(_library.BuildCalloutFinished(_config));
            ScheduleNextAmbientChatter();
        }

        private void OnPulloverStarted(LHandle handle)
        {
            if (!_config.EnableTrafficStopComms || !_onDuty) return;
            ResolvedLocation loc = GetPlayerLocationSafe();
            _audioQueue.Enqueue(_library.BuildTrafficStopStart(_config, loc));
        }

        private void OnPulloverApproach(LHandle handle)
        {
            if (!_config.EnableTrafficStopComms || !_onDuty) return;
            if (_rng.Next(100) < 40)
            {
                _audioQueue.Enqueue(_library.BuildTrafficStopApproach(_config));
            }
        }

        private void OnPulloverEnded(LHandle handle, bool normalEnding)
        {
            if (!_config.EnableTrafficStopComms || !_onDuty || !normalEnding) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastTrafficStopEndUtc).TotalSeconds < 6.0) return;
            _lastTrafficStopEndUtc = now;
            if (Functions.GetActivePursuit() == null)
            {
                _audioQueue.Enqueue(_library.BuildTrafficStopEnd(_config));
            }
        }

        private void OnVehicleLookedUp(Vehicle vehicle, string plateOrModel, EntityLookedUpOrigin origin)
        {
            if (!_config.EnableComputerCheckComms || !_onDuty) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastPlateCheckUtc).TotalSeconds < 10.0) return;
            _lastPlateCheckUtc = now;

            bool stolen = false;
            try { stolen = (vehicle != null && vehicle.IsValid() && vehicle.IsStolen); } catch { }
            ResolvedVehicleAudio vehAudio = _locationResolver.ResolveVehicle(vehicle);
            _audioQueue.Enqueue(_library.BuildVehicleLookupResult(_config, vehAudio, stolen));
        }

        private void OnPedLookedUp(Ped ped, Persona persona, string rawName, EntityLookedUpOrigin origin)
        {
            if (!_config.EnableComputerCheckComms || !_onDuty || persona == null) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastPedCheckUtc).TotalSeconds < 10.0) return;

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
                _lastPedCheckUtc = now;
                RadioTransmission tx = _library.BuildPedLookupAlert(_config, wanted, badLic);
                if (tx != null) _audioQueue.Enqueue(tx);
            }
        }

        private void OnPursuitStarted(LHandle handle)
        {
            if (!_config.EnablePursuitComms || !_onDuty) return;
            ResetPursuitState();
            _lastPursuitTelemetryUtc = DateTime.UtcNow;
            ResolvedLocation loc = GetPlayerLocationSafe();
            _audioQueue.Enqueue(_library.BuildPursuitStart(_config, loc));
        }

        private void OnPursuitVisualChanged(LHandle pursuit, Ped ped, bool hasVisual, bool playerHasVisual)
        {
            if (!_config.EnablePursuitComms || !_onDuty || !hasVisual) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastAirVisualUtc).TotalSeconds < 42.0) return;
            _lastAirVisualUtc = now;

            if (_emsFireMonitor.IsAirUnitPresent || _rng.Next(100) < 35)
            {
                _audioQueue.Enqueue(_library.BuildPursuitAirVisual());
            }
        }

        private void OnPursuitEnded(LHandle handle)
        {
            if (!_config.EnablePursuitComms || !_onDuty) return;
            ResetPursuitState();
            _audioQueue.Enqueue(_library.BuildPursuitEnd(_config));
            ScheduleNextAmbientChatter();
        }

        private void OnPedArrested(Ped suspect, Ped arrestingOfficer)
        {
            if (!_config.EnableArrestComms || !_onDuty) return;
            if (Functions.GetActivePursuit() == null)
            {
                _audioQueue.Enqueue(_library.BuildArrest(_config));
            }
        }

        private void OnBackupUnitCreated(Vehicle veh, Vector3 spawnPos, EBackupResponseType respType, EBackupUnitType unitType, string agencyScriptName)
        {
            if (!_onDuty || _emsFireMonitor == null) return;
            _emsFireMonitor.OnBackupCreated(veh, spawnPos, respType, unitType, agencyScriptName);
        }

        public override void Finally()
        {
            _shuttingDown = true;
            _onDuty = false;
            try { Functions.OnOnDutyStateChanged -= OnOnDutyStateChangedHandler; } catch { }
            UnhookLspdfrEvents();

            if (_audioQueue != null)
            {
                _audioQueue.Dispose();
            }
            if (_monitorFiber != null && _monitorFiber.IsAlive)
            {
                try { _monitorFiber.Abort(); } catch { }
            }
            if (_pumpFiber != null && _pumpFiber.IsAlive)
            {
                try { _pumpFiber.Abort(); } catch { }
            }
            Game.LogTrivial("[ComunicacionTacticaES] Plugin descargado limpiamente.");
        }
    }
}
