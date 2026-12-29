# Arquitectura de EcoSystem

## Visión general

```text
+------------------------------ plugins\LSPDFR\ -------------------------------+
| EcoCore.Plugin.dll  (LSPD_First_Response.Mod.API.Plugin)                     |
|  - Initialize(): EcoKernel, LspdfrBridgeImpl, StopThePedEventsBridge,        |
|    EcoAudioMixer (NAudio 4 buses), DevTools, comandos RPH                    |
|  - MainLoop() en GameFiber: Yield, DrainConsole, PollKeys (F1-F12),          |
|    PublishPlayerState, kernel.Tick(), devTools.Tick(), RenderHud/Markers()   |
|  - OnOnDutyStateChanged -> PlayerOnDutyChangedEvent                          |
|  - Finally() -> ShutdownCore() idempotente                                   |
+--------------------------------------+---------------------------------------+
                                       |
+--------------------------------------v---------------------------------------+
| EcoCore.dll  (runtime puro .NET Framework 4.8, sin RAGE ni LSPDFR)           |
|  EcoKernel ---> LogManager (ecocore.log + <Recurso>.log)                     |
|      |     ---> EventBus (tipado, prioridades, aislamiento de excepciones)    |
|      |     ---> GlobalConfig + ProfileService (ecocore.ini + profiles/*.json)|
|      |     ---> SqliteDatabase / DatabaseManager (WAL, migraciones, backups) |
|      |     ---> ConfigService (config.json, hot reload, ConfigSchema)        |
|      |     ---> ResourceManager (descubre, carga, presupuesto 2ms, descarga) |
+--------------------------------------+---------------------------------------+
                                       | Assembly.LoadFrom
+--------------------------------------v---------------------------------------+
| EcoSystem\Resources\<Nombre>\EcoCore.Resources.<Nombre>.dll + config + data  |
|  (Solo referencian EcoCore.API; desacoplados por eventos y SQLite)           |
+------------------------------------------------------------------------------+
```

## Proyectos de la solución (`EcoSystem.sln` · 24 proyectos)

### Núcleo y herramientas (5)

- **`EcoCore.API`**: contratos (`IEcoResource`, `IEcoCore`, `IEcoEventBus`, `IEcoDatabase`, `IEcoTransaction`, `IEcoConfig`, `IEcoGlobalConfig`, `IEcoLogger`, `IEcoProfile`, `IEcoAudioBridge`, `IEcoStationMenu`, `IEcoStationWorld`, `IEcoStationInteriors`, `IEcoStationWork`, `IEcoLiveContextProvider`), `SpanishDniHelper` (DNI/NIE módulo 23), `EcoJson`, `EcoContent`, `EcoKeys`, `LspdfrBridge` y los eventos en `Events/` + `OperationsEvents.cs`.
- **`EcoCore`**: implementación del runtime, recarga en caliente sin bloqueo (`RetryPending`), validación declarativa (`ConfigSchema`), presupuesto de tick (`OverBudgetCount` + degradación opcional), logs por recurso y backups automáticos.
- **`EcoCore.Plugin`**: host real RAGE/LSPDFR (`EntryPoint`), implementación de captura en vivo (`StopThePed` / `LSPDFR` / vehículos cercanos), apertura de puertas reales (`ADD_DOOR_TO_SYSTEM`), interiores (`v_sheriff` IPL), mezclador NAudio de 4 buses (`EcoAudioMixer`) y control de ventanilla (`PlayerWindowPolicy`).
- **`EcoDevTools`**: comandos `eco` / `eco_diag` / `eco_reload` / `eco_panel`, panel RAGENativeUI (`F9`) y publicación de `ConsoleCommandEvent` para todos los recursos.
- **`EcoCore.Tests`**: suite xUnit con 184 pruebas unitarias y de integración sin modificar la BD real del juego.

### Recursos activos (19)

| Grupo | Recursos |
|---|---|
| Base / Ejemplos | `Dispatch`, `PatrolStats`, `EcoExampleCallout` |
| RMS, Tráfico y Cámaras | `EcoRecords`, `EcoTraffic`, `EcoCam`, `EcoRadio` |
| Multas, Justicia, SOP y Forense | `EcoCitations`, `EcoJustice`, `EcoSOP`, `EcoEvidence` |
| Comisarías, Escena, Carrera y Callouts | `EcoStations`, `EcoScene`, `EcoCareer`, `EcoCalloutsPack` |
| Voces, IA y Despacho Multiagencia | `EcoComms`, `EcoVoiceAI`, `EcoAmbientAI`, `EcoEmergencyDispatch` |

Ningún recurso referencia a otro recurso. La comunicación entre módulos se realiza exclusivamente mediante eventos en `IEcoEventBus` y consultas parametrizadas en `ecocore.db`.

## Ciclo de vida de un recurso

1. `OnLoad(IEcoCore core)`: crea esquema SQL idempotente y migraciones, carga `data/*.json` embebidos o en disco, aplica `Config`, suscribe `core.Config.Reloaded` y eventos del bus, y registra callouts si corresponde.
2. `OnTick()`: trabajo ligero acotado en `< 2 ms`. Las operaciones bloqueantes o lentas (HTTP LLM, Piper TTS, cálculo diferido de veredictos, lecturas pesadas) se ejecutan en segundo plano (`Task.Run` / `ThreadPool` / worker residente) y vuelcan resultados seguros en `ConcurrentQueue` para drenar en `OnTick`.
3. `OnUnload()`: desuscribe manualmente `Config.Reloaded`, detiene hilos/workers (como el proceso Piper de `EcoComms`), cierra menús, libera entidades spawned y limpia suscripciones.

## Hilos y rendimiento

| Carga de trabajo | Dónde se ejecuta |
|---|---|
| `OnTick`, teclas F1–F12, HUD, marcadores y SQLite ligero | Hilo del juego (`GameFiber`) |
| Mezcla NAudio 4 buses + DSP VHF/TETRA + squelch | Callback libre de locks; I/O en hilo principal/preparador |
| Piper TTS residente y prefetch de respuestas (`EcoComms`) | Worker Python CPU persistente + `ThreadPool` (0 MB VRAM) |
| Adaptador LLM HTTP (`EcoComms` / `EcoVoiceAI`) | `Task.Run` / `ThreadPool` con timeout y fallback offline |
| Lecturas de menú de comisarías (`EcoStations`) | `Task.Run` con control de generación y retorno con `EcoMainThread.Post` |
| Veredictos diferidos (`EcoJustice`) | `Task.Run` + `Task.Delay` drenado en `OnTick` |

## Base de datos (`EcoSystem\ecocore.db`)

SQLite en modo `WAL`, `foreign_keys=ON` y `busy_timeout=5000` ms, con **50 tablas** protegidas mediante consultas parametrizadas (`EcoParams`):

- **Núcleo (`3`)**: `eco_resources`, `eco_kv`, `eco_schema_migrations`.
- **Records (`5`)**: `rms_citizens`, `rms_vehicles`, `rms_criminal_history`, `rms_warrants`, `rms_bolos`.
- **Citations (`9`)**: `officer_profile`, `official_citations`, `official_documents`, `police_cases`, `case_persons`, `case_vehicles`, `case_events`, `case_statements`, `document_audit_log`.
- **Stations (`4`)**: `station_interactions`, `station_custody_log`, `station_armory_log`, `station_fleet_log`.
- **Justice / SOP / Evidence (`11`)**: `justice_cases`, `justice_case_charges`, `justice_bookings`, `justice_verdicts`, `sop_audits`, `sop_use_of_force`, `sop_disciplinary_actions`, `ev_inventory`, `ev_items`, `ev_custody_chain` *(triggers `BEFORE UPDATE/DELETE` inmutables)*, `ev_lab_jobs`.
- **Cam / Career / Scene / Emergency / Dispatch (`18`)**: `cam_recordings`, `cam_timeline_events`, `career_officers`, `career_shifts`, `career_fleet`, `career_awards`, `scene_scenes`, `scene_units`, `emergency_incidents`, `emergency_dispatches`, `emergency_schema_version`, `dispatch_calls`, `callout_history`, `patrol_calls`, `patrol_wanted_log`, `patrol_callouts`, `patrol_dispatch_records`, `patrol_notifications`.
