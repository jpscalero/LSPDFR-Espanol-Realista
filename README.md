# EcoSystem — Framework modular de recursos para LSPDFR

Framework tipo FiveM (QBCore / ox) para **GTA V Legacy + LSPDFR 0.4.9+ + RAGE Plugin Hook**, escrito en **C# / .NET Framework 4.8**. Incluye un núcleo de recursos, RMS persistente, radio con 10-codes, radar/ALPR, MDT web, justicia, SOP, forense, bodycam, IA local por voz, carrera, escenas y 4 callouts jugables.

Los recursos son DLLs independientes que se cargan en tiempo de ejecución. Se comunican con un **bus de eventos tipado**, comparten datos en **SQLite** (`ecocore.db`) y tienen su propio **`config.json` con recarga en caliente**. El núcleo (`EcoCore`) los descubre, los carga, los ejecuta en cada tick y los descarga de forma ordenada. Ningún recurso referencia a otro recurso.

## Proyectos de la solución

| Proyecto | Tipo | Descripción |
|---|---|---|
| `src/EcoCore.API` | Class Library (net48) | Contratos (`IEcoResource`, `IEcoCore`, `IEcoEventBus`, `IEcoDatabase`, `IEcoConfig`, `IEcoLogger`, `IEcoProfile`, proveedores de voz), eventos (`Events/`) y `LspdfrBridge`. **Sin RAGE, LSPDFR, RAGENativeUI ni SQLite.** |
| `src/EcoCore` | Class Library (net48) | Runtime: `EcoKernel`, `EventBus`, `SqliteDatabase`, `DatabaseManager`, `ConfigService`, `ResourceConfig`, `ConfigSchema`, `GlobalConfig`, `ProfileService`, `LogManager`, `EcoDiagnostics`, `ResourceManager`. |
| `src/EcoCore.Plugin` | Class Library x64 (net48) | Host RPH: `EntryPoint : LSPD_First_Response.Mod.API.Plugin` (H-01), `LspdfrBridgeImpl` (RAGE/LSPDFR), bucle `GameFiber`, teclas `F7`–`F11`, HUD y notificaciones. |
| `src/EcoDevTools` | Class Library x64 (net48) | Comandos de consola RPH (`eco`, `eco_diag`, `eco_reload`, `eco_panel`), panel RAGENativeUI (tecla `F9` configurable en `EcoSystem\DevTools\config.json`) y enrutado de subcomandos al bus (`ConsoleCommandEvent`). |
| `src/EcoCore.Resources.Dispatch` | Recurso | Llamadas de servicio, `dispatch_calls`, `callout_history`. |
| `src/EcoCore.Resources.PatrolStats` | Recurso | Estadísticas de patrulla a partir de eventos; no conoce a Dispatch. |
| `src/EcoCore.Resources.EcoExampleCallout` | Recurso (LSPDFR) | Callout de ejemplo `SuspiciousVehicleCallout` con `[CalloutInfo]`. |
| `src/EcoRecords` | Recurso | RMS persistente: ciudadanos, vehículos, antecedentes, órdenes y BOLOs (`rms_*`), reincidencia y puntos de licencia. |
| `src/EcoRadio` | Recurso | Máquina de estados 10-code (`10-42`, `10-41`, `10-8`, `10-6`, `10-97`, `10-23`, `10-4`, `10-99`), sirena automática (`AutomaticSirenCutout`), cues WAV opcionales, tecla `F7`. |
| `src/EcoTraffic` | Recurso | Radar dual con *fastest lock*, ALPR periódico con cooldown, alcoholemia (`%` / `mg/L`), FST y narcotest; overlay con tecla `F8`. |
| `src/EcoMDT.Web` | Recurso | CAD/MDT web con `HttpListener` en `http://127.0.0.1:8787`, API REST/JSON y UI HTML/CSS/JS embebida (tema Toughbook oscuro). |
| `src/EcoJustice` | Recurso | Booking → juicio diferido → veredicto (`justice_*`), anulación de forma por infracción grave de SOP, actualización de antecedentes. |
| `src/EcoSOP` | Recurso | Auditoría de uso de la fuerza, checklists (*Miranda* / *Art. 520 LECrim*), expedientes disciplinarios acumulativos (`sop_*`). |
| `src/EcoEvidence` | Recurso | Cadena de custodia inmutable por triggers SQLite, test de campo con tasas de falso positivo/negativo, laboratorio persistente (`ev_*`). |
| `src/EcoCam` | Recurso | Bodycam/dashcam con buffer circular pre-evento (30 s por defecto), activación manual `F10` o automática (sirena/luces, desenfunde, 10-99), overlay y cronología (`cam_*`). |
| `src/EcoVoiceAI` | Recurso | Despacho por voz e interrogatorios con `OfflineRuleProvider` funcional (ES/EN) y adaptador HTTP opcional con degradación automática; contratos STT/LLM/TTS. |
| `src/EcoCareer` | Recurso | Turnos, briefing, flota/combustible/daños/armamento persistentes, fatiga y ascensos (`career_*`). |
| `src/EcoScene` | Recurso | Agencia por zona y perfil (`LSPD`/`BCSO`/`SAHP` o `CNP`/`GC`/`PL`), refuerzos vía `LspdfrBridge.RequestBackup`, props y eventos de escena. |
| `src/EcoCalloutsPack` | Recurso (LSPDFR) | 4 callouts reales: `BoloVehicleCallout`, `DomesticDisturbanceCallout`, `SuspectedDuiCallout`, `CrimeSceneEvidenceCallout`. |
| `tests/EcoCore.Tests` | Pruebas xUnit (net48, x64) | Pruebas unitarias y de integración de todas las fases, incluido servidor HTTP real en puerto efímero. |
| `sql/schema.sql` | SQL | Esquema del framework (`eco_resources`, `eco_kv`). |
| `config/ecocore.ini`, `config/profiles/*.json` | Configuración | Referencia global y perfiles regionales `us_sa.json` / `es.json`. |

## Requisitos

- Windows x64.
- GTA V **Legacy** con LSPDFR 0.4.9+ y RAGE Plugin Hook instalados.
- Visual Studio 2022 (MSBuild) o Build Tools para VS 2022.
- .NET Framework 4.8 (paquete NuGet `Microsoft.NETFramework.ReferenceAssemblies.net48`).
- `nuget.exe` para restaurar paquetes.

## Compilación

```bash
nuget restore EcoSystem.sln
msbuild EcoSystem.sln /p:Configuration=Release
```

| Propiedad | Valor por defecto | Uso |
|---|---|---|
| `GtaDir` | `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V` | Solo lectura de `plugins\LSPD First Response.dll` en compilación. |
| `EcoPluginDir` | `<raíz del repo>\plugins\LSPDFR` | Salida del host y de los recursos (staging). |

Cada recurso copia su DLL, `config.json` (solo si no existe) y `data/*.json` a `plugins\LSPDFR\EcoSystem\Resources\<ResourceName>\`. El host copia `EcoCore.Plugin.dll`, `EcoCore.dll`, `EcoCore.API.dll`, `EcoDevTools.dll`, `System.Data.SQLite.dll`, `x64\SQLite.Interop.dll`, los perfiles a `EcoSystem\profiles\` y la configuración de DevTools a `EcoSystem\DevTools\config.json`.

## Instalación limpia en GTA V (con backup)

**Importante:** durante el desarrollo no se toca la carpeta real del juego. Cuando quieras desplegar:

```powershell
cd "C:\Users\jpsca\Desktop\freebuff\MODS\GTA V\LSPDFR"
powershell -NoProfile -ExecutionPolicy Bypass -File build\deploy.ps1 -GtaDir "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V" -Backup:$true
```

- `-Backup` (por defecto `$true`) copia las DLLs anteriores a `plugins\LSPDFR\EcoSystem\backups\deploy_yyyyMMdd_HHmmss\`.
- `-IsolateExisting` es **opcional y solo si lo pasas**: renombra `plugins\LSPDFR` a `plugins\LSPDFR_backup_yyyyMMdd_HHmmss` y despliega en una carpeta limpia (útil si otros mods chocan).
- El script **nunca** sobrescribe `config.json` de los recursos ni `ecocore.db`/`ecocore.ini`; sí actualiza DLLs, `data\*.json` y perfiles solo si faltan.

**Rollback en una línea** (si algo va mal, cierra GTA V y restaura las DLLs previas):

```powershell
Copy-Item "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR\EcoSystem\backups\deploy_YYYYMMDD_HHMMSS\*.dll" "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR" -Force
```

Si usaste `-IsolateExisting`, el rollback es renombrar de vuelta:

```powershell
Rename-Item "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR" "LSPDFR_EcoNuevo"; Rename-Item "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR_backup_YYYYMMDD_HHMMSS" "LSPDFR"
```

## Teclas (todas en `config.json`, `"None"` las desactiva)

| Tecla | Recurso / archivo | Acción |
|---|---|---|
| `F7` | `EcoRadio/config.json` → `toggleKey` | Cicla estado de unidad (10-code). También `eco status <estado>`. |
| `F8` | `EcoTraffic/config.json` → `toggleKey` | Enciende/apaga radar + overlay HUD. |
| `F9` | `EcoSystem\DevTools\config.json` → `panelKey` | Abre/cierra el panel EcoDevTools (equivale a `eco panel`). |
| `F10` | `EcoCam/config.json` → `toggleKey` | Activa/desactiva la bodycam manualmente. |
| `F11` | `EcoCareer`, `EcoScene`, `EcoEvidence` → `quickKey` | Menú rápido: estado de carrera/flota, escena actual y evidencia/lab. |

No se usan `E`, `B`, `Y`, `N`, `F`, `J`, `G`, `M` ni `T` (teclas típicas de LSPDFR).

## Comandos de consola RPH

En la consola de RAGE Plugin Hook se escriben sin barra inicial:

| Comando | Uso |
|---|---|
| `eco diag` / `eco` | Diagnóstico: recursos, suscripciones, memoria y ranking `OnTick` (incluye `OverBudgetCount`). |
| `eco reload <Recurso>` | Recarga en caliente un recurso. |
| `eco panel` | Abre/cierra el panel RAGENativeUI (`F9` por defecto). |
| `eco status <estado\|código>` | Estado de unidad: `disponible`, `10-8`, `en ruta`, `10-97`, `code4`, `10-99`, `ocupado`, `fuera de servicio`... |
| `eco plate <matrícula>` | Consulta/genera matrícula en `EcoRecords`. |
| `eco id <documento>` | Consulta/genera identidad en `EcoRecords`. |
| `eco bolo ...` / `eco warrant ...` | Crear BOLO u orden (vía MDT o eventos; `eco bolo` queda enrutado al bus). |
| `eco radar` / `eco alpr` | Estado de radar/ALPR de `EcoTraffic`. |
| `eco bac <valor> [sujeto]` | Alcoholemia (`%` en `us_sa`, `mg/L` en `es`). |
| `eco fst <pass\|fail>` / `eco drugtest <positive\|negative>` | Pruebas de campo y narcotest. |
| `eco booking <documento> <código penal>` / `eco case <número>` | Booking y consulta de caso en `EcoJustice`. |
| `eco audit` / `eco rights` | Auditoría SOP / lectura de derechos. |
| `eco evidence collect <tipo> <caso> [ubicación]` | Recoge evidencia (cadena de custodia + laboratorio). |
| `eco evidence types` / `eco lab` | Tipos de evidencia / trabajos de laboratorio. |
| `eco voice <orden>` | Orden por voz offline/HTTP: `eco voice estado 10-8`, `eco voice consulta matrícula ABC123`, `eco voice necesito refuerzos`, `eco voice código 4`. |
| `eco interrogate <documento> <pregunta>` | Interrogatorio multi-turno (negación → excusa → contradicción → confesión). |
| `eco career <start\|end\|status\|rest\|award ...>` | Turno, briefing, fatiga, puntos y ascensos. |
| `eco fleet <fuel\|damage\|weapon\|ammo> <valor>` | Estado persistente del vehículo/armamento. |
| `eco scene create\|secure\|clear\|backup\|prop\|status` | Escena, refuerzos (`police`, `ems`, `fire`, `tow`, `forensics`) y props (`tape`, `cone`, `flare`). |
| `eco callout` | Lista los 4 callouts y si están registrados. |
| `eco help` | Ayuda de subcomandos. |
| `eco_diag`, `eco_reload <Recurso>`, `eco_panel` | Alias alternativos si RPH no acepta argumentos en `eco`. |

## EcoMDT.Web (2º monitor / tablet)

- URL local: **http://127.0.0.1:8787** (puerto configurable en `EcoMDT.Web/config.json`).
- Endpoints: `GET /api/status`, `/api/citizens?q=`, `/api/vehicles?plate=`, `/api/calls`, `/api/callouts`, `/api/penal-code`, `/api/reports`, `/api/evidence`, `/api/cases`, `/api/bodycam`, `/api/events/stream?since=N`; `POST /api/reports`, `/api/unit/status`, `/api/bolos`, `/api/warrants`, `/api/evidence/collect`.
- Por defecto escucha solo en `127.0.0.1`. Para LAN (`lanMode=true`) es obligatorio definir `authToken`; todas las peticiones deben llevar `X-Eco-Token` o `?token=`. El servidor se cierra limpiamente en `OnUnload()`.

## Logs y verificación en GTA V

- Log del núcleo: `EcoSystem\logs\ecocore.log`.
- Log por recurso: `EcoSystem\logs\<ResourceName>.log` (p. ej. `EcoRadio.log`, `EcoMDT.Web.log`).
- `RagePluginHook.log` (raíz de GTA V): busca `[EcoCore]` y errores/excepciones.
- Al salir se crea un backup automático de `ecocore.db` en `EcoSystem\backups\` y se conservan los `MaxBackups` (5) más recientes si `BackupOnShutdown=true`.

## Configuración global (`EcoSystem\ecocore.ini`)

| Clave `[Core]` | Por defecto | Descripción |
|---|---|---|
| `LogLevel` | `Info` | `Debug`, `Info`, `Warn`, `Error`, `Off`. |
| `DatabaseFile` | `ecocore.db` | Archivo SQLite. |
| `ResourcesDirectory` | `Resources` | Carpeta de recursos. |
| `ConfigHotReload` | `true` | Recarga en caliente de `config.json`. |
| `ConfigPollIntervalMs` | `500` | Frecuencia de comprobación. |
| `MaxConsecutiveErrors` | `5` | Errores seguidos antes de desactivar un recurso. |
| `LogToConsole` | `false` | Copiar log a consola RPH. |
| `BackupOnShutdown` | `true` | Backup de SQLite al cerrar. |
| `MaxBackups` | `5` | Copias retenidas. |
| `TickBudgetMs` | `2` | Presupuesto por recurso; cuenta `OverBudgetCount`. |
| `DegradeSlowResources` | `false` | Si `true`, omite un tick a recursos lentos de forma consecutiva. |
| `RegionProfile` | `us_sa` | `us_sa` o `es` (ver `docs/PERFILES_REGIONALES.md`). |

## Pruebas

```bash
msbuild EcoSystem.sln /p:Configuration=Debug /p:EcoPluginDir="%TEMP%\EcoVerify"
msbuild EcoSystem.sln /p:Configuration=Release /p:EcoPluginDir="%TEMP%\EcoVerify"
packages\xunit.runner.console.2.9.3\tools\net48\xunit.console.exe tests\EcoCore.Tests\bin\Debug\EcoCore.Tests.dll -noshadow -nologo
packages\xunit.runner.console.2.9.3\tools\net48\xunit.console.exe tests\EcoCore.Tests\bin\Release\EcoCore.Tests.dll -noshadow -nologo
```

## Documentación

- `docs/ARQUITECTURA.md`: proyectos, ciclo de vida, carga de recursos, logs, configuración y base de datos.
- `docs/EVENTOS.md`: bus tipado y catálogo completo de eventos (incluidos los de Fases 1–4).
- `docs/CREAR_UN_RECURSO.md`: tutorial paso a paso con `build/EcoResource.targets`, `ConfigSchema` y `LogManager`.
- `docs/PERFILES_REGIONALES.md`: perfiles `us_sa` y `es`, agencias por zona, unidades y códigos.
- `docs/CONTROLES_Y_COMANDOS.md`: teclas, comandos, API del MDT y flujo de juego recomendado.

## Notas y limitaciones

- Solo GTA V Legacy (x64). La compilación y las pruebas automatizadas están verificadas; el arranque real bajo RAGE Plugin Hook 1.131 y LSPDFR requiere prueba visual dentro del juego.
- El SDK usado para compilar es `RagePluginHook 1.124.0`; el juego tiene RPH 1.131. La API usada es estable.
- `EcoVoiceAI` funciona **offline** sin clave. El modo `http` usa `ECOCORE_AI_API_KEY` (solo variable de entorno, nunca en archivos) y cae a offline si falta o falla.
- Los WAV de radio son opcionales: si no existe `EcoSystem\audio\<cueId>.wav`, el cue es silencioso y no genera errores.
