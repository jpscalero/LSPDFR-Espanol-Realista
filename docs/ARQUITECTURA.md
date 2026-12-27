# Arquitectura de EcoSystem

## Visión general

```
+--------------------------- plugins\LSPDFR\ ----------------------------+
|  EcoCore.Plugin.dll  (host LSPDFR, LSPD_First_Response.Mod.API.Plugin) |
|    - Initialize(): EcoKernel, LspdfrBridgeImpl, DevTools, comandos RPH  |
|    - MainLoop() en GameFiber: Yield, DrainConsole, PollKeys,            |
|      PublishPlayerState, kernel.Tick(), devTools.Tick(), RenderHud()    |
|    - OnOnDutyStateChanged -> PlayerOnDutyChangedEvent                   |
|    - Finally() -> ShutdownCore() (idempotente)                          |
+-----------------------------------+-----------------------------------+
                                    |
+-----------------------------------v-----------------------------------+
|  EcoCore.dll  (runtime, sin dependencias de RAGE ni LSPDFR)           |
|  EcoKernel  ---> EcoLogger / LogManager (ecocore.log + <Recurso>.log) |
|      |        ---> EventBus    (tipado, prioridades, errores)         |
|      |        ---> GlobalConfig + ProfileService (ecocore.ini)        |
|      |        ---> SqliteDatabase / DatabaseManager (WAL, backups)    |
|      |        ---> ConfigService (config.json, hot reload, schema)    |
|      |        ---> ResourceManager (descubre, carga, tick, descarga)  |
|                           |                                           |
|                           +--> ResourceContext (IEcoCore por recurso)  |
+-----------------------------------+-----------------------------------+
                                    | Assembly.LoadFrom
+-----------------------------------v-----------------------------------+
| EcoSystem\Resources\<Name>\EcoCore.Resources.<Name>.dll + config/data |
| (solo referencian EcoCore.API; hablan entre si por eventos y SQLite)  |
+-----------------------------------------------------------------------+
```

## Proyectos

### `EcoCore.API` (sin RAGE, LSPDFR, RAGENativeUI ni SQLite)

- Contratos: `IEcoResource`, `IEcoCore` (incluye `Profile`), `IEcoEventBus`, `IEcoDatabase`, `IEcoTransaction`, `IEcoConfig`, `IEcoGlobalConfig`, `IEcoLogger`, `IEcoProfile`.
- Datos: `EcoRow` (`GetString/GetInt/GetLong/GetDouble/GetBool/TryGet`), `EcoParams`, `EcoConvert`, extensión `QuerySingle`.
- Utilidades: `EcoJson` / `EcoContent` (JSON desacoplado + recursos embebidos), `EcoKeys` (teclas `None`/`F1`–`F12`), `EcoOutput`.
- Voz: `ISpeechToTextProvider`, `ILlmProvider`, `ITextToSpeechProvider`, `VoiceMessage`.
- `LspdfrBridge`: fachada estática + `ILspdfrBridge` con `GetNearbyVehicles`, `SetPlayerVehicleSirenSilent`, estado de sirena/luces/arma/velocidad, zona/agencia, `PlayRadioAudioCue`, `DrawHudText`, `IsKeyPressed`.
- Eventos en `EcoCore.API.Events`: núcleo, jugador, dispatch, callouts y `RealismEvents.cs` (Fases 1–4).

### `EcoCore`

- `EcoKernel`: raíz de composición. Arranque: directorios y `LogManager`, `GlobalConfig` validado, `ProfileService` (perfil regional + hot reload), `SqliteDatabase`, `ConfigService`, `ResourceManager.LoadAll()`, `CoreStartedEvent`.
- **Presupuesto de tick (H-08):** `ResourceManager.Tick()` mide cada `OnTick`; si supera `TickBudgetMs` incrementa `OverBudgetCount`, registra `WARN` con throttling (máx. 1 cada 5 s por recurso) y, si `DegradeSlowResources=true`, omite el siguiente tick tras dos excesos consecutivos. `EcoDiagnostics.FormatText` muestra `over budget`.
- **Apagado (H-06):** publica `CoreStoppingEvent`, descarga recursos en orden inverso, crea backup de `ecocore.db` si `BackupOnShutdown=true` (salvo `:memory:`) y rota `EcoSystem\backups` conservando `MaxBackups`.
- **Configuración:** `ResourceConfig` con clamp, `ConfigSchema` declarativo (`RequireInt`, `RequireString`, `RequireBool`, `RequireDouble`, `RequireArray`, `RequireObject`, rangos); si una recarga falla se conservan los valores previos, se guarda `LastError` y se publica `ResourceConfigReloadedEvent(Succeeded=false)`.
- **Hot reload sin bloqueo (H-09):** `ConfigService.Poll()` nunca usa `Thread.Sleep`; ante `IOException` mantiene valores previos, devuelve `false` y marca `RetryPending` para reintentar en el siguiente `Poll`.
- **Logs (H-10):** `LogManager` crea `EcoSystem\logs\ecocore.log` para el núcleo y `EcoSystem\logs\<ResourceName>.log` por recurso (nombre saneado) con el mismo nivel, rotación y consola; cierra todos en `Shutdown`/`Dispose`.
- `ResourceManager`: descubrimiento, carga aislada, tick con límite de errores, degradación, descarga inversa y registro en `eco_resources`.
- `ProfileService`: perfiles `us_sa`/`es` desde `EcoSystem\profiles\<id>.json` (copia embebida por defecto), `Poll()` en tick, evento `ProfileChangedEvent`.
- `DatabaseManager`: backup, listado, restauración y migraciones versionadas.

### `EcoCore.Plugin`

- `EntryPoint : LSPD_First_Response.Mod.API.Plugin` (H-01), sin `[assembly: Rage.Attributes.Plugin]`.
- `Initialize()`: crea `EcoKernel`, instala `LspdfrBridgeImpl`, suscribe `NotificationEvent`, crea `DevTools`, registra comandos RPH (`eco`, `eco_diag`, `eco_reload`, `eco_panel`), `_kernel.Start()`, suscribe `Functions.OnOnDutyStateChanged` y arranca `_mainFiber = GameFiber.StartNew(MainLoop, "EcoCore.MainLoop")`.
- `MainLoop()`: `GameFiber.Yield()`, `DrainConsole()`, `PollKeys()`, `PublishPlayerState()`, `_kernel.Tick()`, `_devTools.Tick()`, `RenderHud()`; ignora `ThreadAbortException`.
- `Finally()` llama a `ShutdownCore()` idempotente: marca `_stopping`, aborta el fiber, desuscribe `OnOnDutyStateChanged`, `Dispose()` de DevTools, `LspdfrBridge.Uninstall`, `_kernel.Shutdown()`/`Dispose()`.
- `LspdfrBridgeImpl`: RAGE/LSPDFR real. `PollKeys()` muestrea F1–F12 una vez por frame; los recursos consumen su tecla con `IsKeyPressed`. Los cues WAV se reproducen en segundo plano desde `EcoSystem\audio\<cueId>.wav` (silencioso si falta); `DrawHudText` encola texto HUD que se vuelca en el hilo del juego; `GetNearbyVehicles` usa `World.GetEntities` + matrícula.

### `EcoDevTools`

- Comandos RPH y subcomandos enrutados como `ConsoleCommandEvent` al bus.
- Panel RAGENativeUI con estado del bus y rendimiento por recurso; tecla configurable `panelKey` en `EcoSystem\DevTools\config.json` (por defecto `F9`, `"None"` la desactiva).

### Recursos (15)

- Núcleo de ejemplo: `Dispatch`, `PatrolStats`, `EcoExampleCallout`.
- Fase 1: `EcoRecords`, `EcoRadio`, `EcoTraffic`.
- Fase 2: `EcoMDT.Web`, `EcoJustice`, `EcoSOP`.
- Fase 3: `EcoEvidence`, `EcoCam`, `EcoVoiceAI`.
- Fase 4: `EcoCareer`, `EcoScene`, `EcoCalloutsPack`.

Ningún recurso referencia a otro: solo `EcoCore.API` y su propio SQLite.

## Ciclo de vida de un recurso

1. `OnLoad(IEcoCore core)`: aplicar esquema SQL idempotente, cargar contenido JSON, `ApplyConfig()`, suscribir `core.Config.Reloaded`, suscribir eventos, registrar callouts si aplica.
2. `OnTick()`: lógica ligera presupuestada en 2 ms. Tareas pesadas (HTTP, IA, backups, disco, procesos) van en hilos/`Task` de fondo y los resultados se drenan en `OnTick`.
3. `OnUnload()`: desuscribir `Reloaded` manualmente (`_config.Reloaded -= OnConfigReloaded;`), cerrar listeners/guardar estado. Las suscripciones del bus se liberan solas con el `ResourceContext`.

## Base de datos

- `EcoSystem\ecocore.db`, WAL, `foreign_keys=ON`, `busy_timeout=5000`.
- Framework: `eco_resources`, `eco_kv`.
- Recursos: `dispatch_*`/`callout_history` (Dispatch), `patrol_*` (PatrolStats), `rms_*` (Records), `mdt_reports` (MDT), `justice_*` (Justice), `sop_*` (SOP), `ev_*` + triggers inmutables (Evidence), `cam_*` (Cam), `career_*` (Career), `scene_*` (Scene).
- Todo el SQL usa parámetros (`EcoParams.From(new { ... })`); nunca se concatenan valores.

## Hilos y presupuesto

| Trabajo | Dónde se ejecuta |
|---|---|
| `OnTick`, teclas, HUD, notificaciones, SQLite ligero | Hilo del juego (`GameFiber`) |
| `HttpListener` de `EcoMDT.Web` | Hilo de fondo dedicado (`EcoMDT.Web`), requests en su propio hilo |
| Veredictos diferidos de `EcoJustice` | `Task.Run` + `Task.Delay`, cola `ConcurrentQueue` drenada en `OnTick` |
| LLM HTTP de `EcoVoiceAI` | `Task.Run` en modo `http`, cola drenada en `OnTick`; offline es inmediato |
| Cues WAV de radio | `ThreadPool` |
| Backups de SQLite al salir | `DatabaseManager.CreateBackup()` antes de disponer la BD |

## Decisiones de diseño

- **Desacoplamiento estricto** y **seguridad de assets**: ningún recurso falla si faltan WAV, clave de IA o internet.
- **Recarga en el hilo del juego**: los watchers solo marcan `Pending`.
- **Aislamiento de fallos**: handlers, `OnLoad`, `OnTick` y `OnUnload` protegidos.
- **Contenido en JSON**: radio, códigos penales, artículos, evidencias, plantillas de callouts y perfiles regionales.
