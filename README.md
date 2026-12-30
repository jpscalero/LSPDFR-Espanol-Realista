<div align="center">

# LSPDFR Español Realista · EcoSystem `v6.0.0`

**Ecosistema integral de simulación policial y de emergencias españolas para GTA V Legacy (`LSPDFR 0.4.9+` · `RAGE Plugin Hook 1.131`)**

*24 proyectos `.NET Framework 4.8 (x64)` · 19 recursos modulares desacoplados · Bus de eventos tipado · SQLite WAL · Mezclador NAudio 4 buses DSP VHF · 48 voces `es-ES` + Diálogo policial bidireccional en tiempo real (`<= 3 min`) · Comisarías MLO españolas 100 % interactivas · Boletines DGT / LO 4/2015 y expedientes A4 offline · Flota completa CNP / Policía Municipal / Guardia Civil / ATGC / Taxi de Madrid · Sirenas reales Vama AS-320 · Uniformes EUP y Badges españoles · 28 VCF ELS*

[![Verificación CI](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci.yml/badge.svg)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci.yml)
[![Versión](https://img.shields.io/badge/Versi%C3%B3n-v6.0.0-0d2b52)](CHANGELOG.md)
[![Plataforma](https://img.shields.io/badge/GTA%20V%20Legacy-RPH%201.131%20%7C%20LSPDFR%200.4.9%2B-2ea44f)](#requisitos-e-instalación)
[![Runtime](https://img.shields.io/badge/.NET%20Framework-4.8%20x64-512bd4)](#arquitectura-general)
[![Pruebas xUnit](https://img.shields.io/badge/xUnit-189%2F189%20Debug%20%26%20Release-1f6feb)](#compilación-y-pruebas)
[![Licencia GPL v3](https://img.shields.io/badge/Licencia-GPLv3-blue)](LICENSE)

</div>

---

> [!NOTE]
> **EcoSystem** es una arquitectura modular tipo FiveM (`QBCore` / `ox`) ejecutada nativamente dentro de **GTA V Legacy + LSPDFR**, **100 % gratuita** y plenamente operativa **sin conexión a internet ni GPU adicional**. Consulta [CHANGELOG.md](CHANGELOG.md) para ver la evolución técnica completa desde su creación (`v1.0`) hasta `v6.0.0`.

---

## Índice

1. [Qué es EcoSystem y qué transforma en GTA V](#qué-es-ecosystem-y-qué-transforma-en-gta-v)
2. [Arquitectura general](#arquitectura-general)
3. [Los 24 proyectos de la solución](#los-24-proyectos-de-la-solución)
4. [Sistemas principales en detalle](#sistemas-principales-en-detalle)
   - [1. Núcleo Runtime, Persistencia SQLite y Seguridad en Tick](#1-núcleo-runtime-persistencia-sqlite-y-seguridad-en-tick)
   - [2. Radio Policial, 48 Voces Españolas, DSP VHF y Diálogo en Tiempo Real (`<= 3 min`)](#2-radio-policial-48-voces-españolas-dsp-vhf-y-diálogo-en-tiempo-real--3-min)
   - [3. Denuncias Oficiales, Puntos DGT, Contratos Policiales y Documentos A4 (`EcoCitations` + `EcoRecords`)](#3-denuncias-oficiales-puntos-dgt-contratos-policiales-y-documentos-a4-ecocitations--ecorecords)
   - [4. Comisarías y Cuarteles 100 % Interactivos y MLOs (`EcoStations`)](#4-comisarías-y-cuarteles-100--interactivos-y-mlos-ecostations)
   - [5. Patrulla Viva e Incidentes Ambientales (`EcoAmbientAI` + `EcoEmergencyDispatch`)](#5-patrulla-viva-e-incidentes-ambientales-ecoambientai--ecoemergencydispatch)
   - [6. Tráfico, Bodycam, Justicia, SOP, Forense, Carrera y Callouts](#6-tráfico-bodycam-justicia-sop-forense-carrera-y-callouts)
   - [7. Flota Española, Luces ELS Azul/Ámbar, Uniformes EUP y Herramientas LML/RPF](#7-flota-española-luces-els-azulámbar-uniformes-eup-y-herramientas-lmlrpf)
5. [Mapa completo de teclas sin colisiones](#mapa-completo-de-teclas-sin-colisiones)
6. [Comandos de consola RPH (`eco ...`)](#comandos-de-consola-rph-eco-)
7. [Base de datos SQLite (`ecocore.db`)](#base-de-datos-sqlite-ecocoredb)
8. [Configuración global (`ecocore.ini`) y perfiles regionales](#configuración-global-ecocoreini-y-perfiles-regionales)
9. [Documentación técnica del proyecto](#documentación-técnica-del-proyecto)
10. [Estructura del repositorio](#estructura-del-repositorio)
11. [Requisitos e instalación](#requisitos-e-instalación)
12. [Compilación y pruebas](#compilación-y-pruebas)
13. [Despliegue seguro en GTA V, validación y rollback](#despliegue-seguro-en-gta-v-validación-y-rollback)
14. [Licencia](#licencia)

---

## Qué es EcoSystem y qué transforma en GTA V

**EcoSystem** convierte GTA V Legacy + LSPDFR en un entorno policial español cohesionado donde **todas las áreas están conectadas en tiempo real** mediante eventos tipados y persistencia SQLite entre sesiones:

- **Zonas y cuerpos españoles reales**: ciudades asignadas a **Policía Nacional (CNP · 091)** y **Policía Local (PL · 092)**; carreteras, pueblos y áreas rurales asignadas a **Guardia Civil (GC / ATGC / USECIC · COS 062)**; emergencias coordinadas con **SAMUR-PC / SUMMA 112**, **Bomberos**, **Policía Científica** y **Grúa**.
- **Comunicaciones vivas sin monólogos**: 48 locutores diferenciados en español de España, 44 matrices de conversación multi-turno (`v3` + `v5`) con 912 refuerzos/parches (`v4`), compositor de matrículas y un motor **bidireccional en tiempo real (`<= 3 min`)** con **Piper TTS residente en CPU** (0 MB de VRAM) donde **tu unidad, tus compañeros y la Central se responden entre sí** con el contexto exacto de la calle, matrícula, ITV, radar y aviso activos.
- **Multas y diligencias A4 oficiales**: catálogo real de 30 preceptos (`LSV`, `RGC`, `RGV`, `LRCSCVM`, `LO 4/2015`, `Código Penal`), validación real DNI/NIE módulo 23, saldo real de puntos **DGT (12 → 0 → revocado)**, expedientes multisesión (`EXP-`) y boletines/actas/atestados HTML5 A4 imprimibles y consultables sin servidor web.
- **6 comisarías y cuarteles interactivos**: acceso unificado mediante Hub (`F6`), 12 departamentos reales por dependencia (72 puntos totales: Recepción ODAC, Mostrador, Vestuario, Armería con números de serie, Terminal MDT, Archivo, Calabozos Art. 520 LECrim con interno físico, Interrogatorios, Laboratorio, Ops y Garaje/Taller) y desbloqueo continuo de 82 puertas reales de MLO.

---

## Arquitectura general

```mermaid
flowchart TB
    subgraph GTA["GTA V Legacy (x64) + RAGE Plugin Hook + LSPDFR 0.4.9+"]
        HOST["EcoCore.Plugin.dll (EntryPoint : Plugin · MainLoop GameFiber · LspdfrBridgeImpl)"]
        DEV["EcoDevTools.dll (F9 Panel RAGENativeUI + Comandos consola 'eco ...')"]
        MIX["EcoAudioMixer (NAudio 4 buses: Critical / Dispatch / Ambient / Scene3D + DSP VHF/TETRA + 3D Pan)"]
    end

    subgraph CORE["EcoCore.dll + EcoCore.API.dll (.NET Framework 4.8 · Sin RAGE/LSPDFR)"]
        KERNEL["EcoKernel · ResourceManager (Presupuesto 2 ms/tick) · LogManager · ProfileService"]
        BUS["IEcoEventBus (Despacho síncrono por tipo exacto + prioridad + aislamiento de errores)"]
        CFG["ConfigService (config.json · ConfigSchema · Hot-Reload sin bloqueo)"]
        DB["SqliteDatabase WAL + DatabaseManager (ecocore.db · 50 tablas · Backups automáticos)"]
    end

    subgraph RES["19 Recursos Independientes (Assembly.LoadFrom)"]
        R_CORE["Dispatch · PatrolStats · EcoExampleCallout"]
        R_PATROL["EcoRecords (RMS/DGT/ITV) · EcoTraffic (Radar/ALPR/BAC) · EcoRadio · EcoCam (F10) · EcoScene · EcoCalloutsPack"]
        R_LEGAL["EcoCitations (F8 + HTML A4) · EcoStations (F6 + MLOs) · EcoJustice · EcoSOP · EcoEvidence · EcoCareer"]
        R_AI["EcoComms (48 voces + RT <= 3 min + Piper CPU) · EcoVoiceAI (LLM/Reglas) · EcoAmbientAI (F7) · EcoEmergencyDispatch"]
    end

    HOST --> KERNEL
    HOST --> MIX
    DEV --> BUS
    KERNEL --> BUS
    KERNEL --> CFG
    KERNEL --> DB
    BUS <--> RES
    DB <--> RES
    MIX <--> R_AI
```

Cada recurso reside en su propia DLL bajo `EcoSystem\Resources\<Nombre>\`. **Ningún recurso referencia a otro**: todos dependen únicamente de `EcoCore.API` y se comunican publicando y suscribiendo eventos en `IEcoEventBus` y consultando tablas SQLite parametrizadas en `ecocore.db`.

---

## Los 24 proyectos de la solución

`EcoSystem.sln` compila **24 proyectos** (`AnyCPU` / `x64` sobre `.NET Framework 4.8`):

### Núcleo, herramientas y pruebas (5 proyectos)

| Proyecto | Ruta | Rol en el sistema |
|---|---|---|
| `EcoCore.API` | `src/EcoCore.API` | Contratos puros (`IEcoResource`, `IEcoCore`, `IEcoEventBus`, `IEcoDatabase`, `IEcoConfig`, `IEcoProfile`, `ILspdfrBridge`, `IEcoStationMenu`, `IEcoStationWorld`, `IEcoStationWork`, `IEcoLiveContextProvider`, `IEcoAudioBridge`), `SpanishDniHelper` (DNI/NIE mod 23), `EcoJson` y todos los eventos en `Events/`. **Cero dependencias de RAGE, LSPDFR o SQLite.** |
| `EcoCore` | `src/EcoCore` | Runtime principal: `EcoKernel`, `EventBus`, `SqliteDatabase`, `DatabaseManager`, `ConfigService`, `ResourceConfig`, `ConfigSchema`, `GlobalConfig`, `ProfileService`, `LogManager`, `EcoDiagnostics`, `ResourceManager`. |
| `EcoCore.Plugin` | `src/EcoCore.Plugin` | Adaptador real RAGE/LSPDFR (`EntryPoint`, `LspdfrBridgeImpl`, `StopThePedEventsBridge`, `EcoAudioMixer`, `EcoSpeechComposer`, `NativeSqlite`, `PluginPaths`). Gestiona `GameFiber`, renderizado 3D/HUD, teclas `F1`–`F12`, puente StopThePed por reflexión, puertas MLO y mezclador NAudio. |
| `EcoDevTools` | `src/EcoDevTools` | Consola (`eco`, `eco_diag`, `eco_reload`, `eco_panel`), panel RAGENativeUI (`F9`) con suscripciones y ranking de latencia `OnTick`, y enrutador de subcomandos `eco <subcomando>` hacia `ConsoleCommandEvent`. |
| `EcoCore.Tests` | `tests/EcoCore.Tests` | Suite xUnit (**189 pruebas ejecutadas** en Debug y Release) que cubre núcleo, SQLite, migraciones, audio DSP, máquina de estados de emergencias, `EcoCitations`, `EcoStations`, `EcoAmbientAI`, DNI/DGT, jurisdicción española y motor de radio en tiempo real. |

### Recursos modulares (19 recursos)

| # | Recurso | Tecla / Entrada | Función principal |
|---|---|---|---|
| 1 | `EcoCitations` | `F8` / `eco multa` | Catálogo español de 30 preceptos, captura en vivo LSPDFR/StopThePed/radar, perfil del agente, expedientes multisesión (`EXP-`) y boletines/actas HTML5 A4 con índice offline. |
| 2 | `EcoStations` | `F6` / `eco stations` | 6 comisarías y cuarteles interactivos (`Hub` + 12 departamentos = 72 puntos), armería con registro de series, taller de flota, calabozos Art. 520 con interno físico, ODAC y 82 puertas reales. |
| 3 | `EcoComms` | Automático / `eco radio` | Locución de radio con bancos `v2`/`v3`/`v4_extra`/`v5` (48 voces), 44 diálogos multi-turno (`36` v3 + `8` v5), compositor de matrículas y diálogos policiales bidireccionales en tiempo real (`<= 3 min`) con Piper CPU. |
| 4 | `EcoRecords` | `eco plate` / `eco id` | RMS persistente en español: ciudadanos (DNI/NIE módulo 23, domicilio), vehículos (ITV, SOA, IVTM), saldo de puntos **DGT (12 → 0 → revocado)**, antecedentes, requisitorias y BOLOs. |
| 5 | `EcoTraffic` | `None` / `eco radar` | Radar dual con *fastest lock*, ALPR cacheado sobre matrículas reales, pruebas de alcoholemia (`%` / `mg/L`), FST y narcotest. |
| 6 | `EcoAmbientAI` | `F7` / `eco ambient` | Sustituto propio y gratuito de *AmbientAICallouts* adaptado a zonas españolas (`CNP 091`, `PL 092`, `GC 062`), 6 escenarios, unidades estacionadas y 4 callouts. |
| 7 | `EcoEmergencyDispatch` | Vía EventBus / Ops | Máquina de estados finita (`Requested → Dispatched → EnRoute → Arrived → Working → Departing → Completed`) para Bomberos, SAMUR, Grúa y Forense con límites de entidades y watchdog. |
| 8 | `EcoVoiceAI` | `eco voice` / `eco interrogate` | Interpretación de órdenes policiales e interrogatorios de 4 fases (offline por reglas con LRU o HTTP LLM compatible OpenAI/Gemini). |
| 9 | `EcoRadio` | `None` / `eco status` | Máquina de estados de servicio, silenciamiento automático de sirena al bajar/estacionar (`AutomaticSirenCutout`) y publicación de `UnitStatusChangedEvent`. |
| 10 | `EcoJustice` | `eco booking` / `eco case` | Ingreso (`booking`), cálculo de cargos (`charges.json`), juicio diferido asíncrono, veredicto y nulidad automática si `EcoSOP` notifica infracción procesal grave. |
| 11 | `EcoSOP` | `eco audit` / `eco rights` | Auditoría de uso de la fuerza, lectura de derechos (`Miranda` / `Art. 520 LECrim`), control de bodycam y expedientes disciplinarios acumulativos. |
| 12 | `EcoEvidence` | `eco evidence` / `eco lab` | Cadena de custodia protegida con triggers SQLite inmutables (`BEFORE UPDATE/DELETE RAISE ABORT`), tests de campo y cola de laboratorio en segundo plano. |
| 13 | `EcoCam` | `F10` / `eco cam` | Bodycam/dashcam con buffer pre-evento (30 s), activación automática por sirena/armas/pánico y registro de línea temporal. |
| 14 | `EcoCareer` | `None` / `eco career` | Turnos, briefing inicial, rangos (`Cadete` → `Teniente`), fatiga, puntos y persistencia de combustible/daños/armamento de la flota. |
| 15 | `EcoScene` | `None` / `eco scene` | Creación y aseguramiento de escenas, asignación de agencia por zona, solicitud de refuerzos y gestión de props dentro del presupuesto seguro. |
| 16 | `EcoCalloutsPack` | Automático LSPDFR | 4 callouts jugables: `BoloVehicleCallout`, `DomesticDisturbanceCallout`, `SuspectedDuiCallout` y `CrimeSceneEvidenceCallout`. |
| 17 | `Dispatch` | Opcional (`enabled: false`) | Generador de llamadas de ejemplo para pruebas y demostración del bus. |
| 18 | `PatrolStats` | Pasivo | Estadísticas acumuladas de patrulla escuchando eventos de llamadas y alertas sin acoplarse a `Dispatch`. |
| 19 | `EcoExampleCallout` | Automático LSPDFR | Callout base `SuspiciousVehicleCallout` con `[CalloutInfo]` de referencia. |

---

## Sistemas principales en detalle

### 1. Núcleo Runtime, Persistencia SQLite y Seguridad en Tick

- **Presupuesto por recurso (`TickBudgetMs = 2`)**: `ResourceManager.Tick()` mide cada `OnTick`. Si un recurso supera los 2 ms, incrementa `OverBudgetCount`, registra aviso con limitador de frecuencia (máx. 1 cada 5 s) y puede omitir ticks consecutivos lentos si `DegradeSlowResources=true`.
- **Aislamiento y recarga en caliente**: todos los `OnLoad`, `OnTick`, `OnUnload` y manejadores de eventos se ejecutan en bloques protegidos; al editar `config.json`, `ConfigSchema` valida tipos y rangos y conserva la configuración previa ante cualquier error.
- **Trazabilidad y copias de seguridad**: `LogManager` escribe en `EcoSystem\logs\ecocore.log` y en un archivo individual por recurso. Al cerrar (`BackupOnShutdown=true`), rota hasta `MaxBackups=5` copias de `ecocore.db`.
- **Comodidad del jugador (`[Player]` en `ecocore.ini`)**: `RollDownWindowOnAim=true` baja la ventanilla del conductor (`ROLL_DOWN_WINDOW`) al apuntar desde dentro del vehículo y la sube tras `RollUpWindowDelayMs=1000`, sin alterar físicas, conducción, peso ni cinturón.

### 2. Radio Policial, 48 Voces Españolas, DSP VHF y Diálogo en Tiempo Real (`<= 3 min`)

El sistema de comunicaciones (`EcoComms` + `EcoAudioMixer` + `EcoVoiceAI`) está diseñado para ofrecer audio inmersivo en español peninsular:

- **Bancos de voces instalados en juego** (excluidos de Git por tamaño):
  - `voices_es_es_v2` / `v3`: **48 locutores diferenciados** (Centrales 112/091/062, Zetas CNP, UIP, Guardia Civil Tráfico, Patrulla Aérea con ruido de rotor, Bomberos, SAMUR-PC, Policía Científica y Grúa) generados con **Qwen3-TTS-12Hz-1.7B-VoiceDesign** + **Chatterbox-Multilingual-es-es** sobre **36 matrices multi-turno** (`dialogues_es_es_v3.json`), ampliados con **8 matrices** en `dialogues_es_es_v5.json`.
  - `voices_es_es_v4_extra`: **96 frases ambientales**, **424 fragmentos de matrícula/zona/color** (`EcoSpeechComposer`) y **912 entradas de refuerzo** (`dialogues_es_es_v4_patch.json`).
- **Mezclador NAudio de 4 buses (`EcoAudioMixer`)**:
  - `Critical` (pánico/tiroteo con *barge-in* inmediato y atenuación de buses inferiores), `Dispatch`, `Ambient` y `Scene3D` (paneo estéreo y atenuación por distancia).
  - Filtrado pasa-banda específico por perfil (`police_vhf`, `police_air` con rotor 11 Hz, `fire_vhf`, `ems_vhf`, `radio_room`, `telephone_internal`, `telephone_commercial`), clics PTT TETRA y colas *squelch* exponenciales sin locks en el hilo de audio.
- **Cero monólogos sueltos y diálogo bidireccional en tiempo real (`<= 3 min`)**:
  - `EcoCommsResource` alterna en patrulla entre las matrices multi-turno clonadas del banco y el motor `RealtimeRadioDialogueEngine`, que toma el texto y contexto real de cualquier clip ambiental, estado de unidad o comando (`eco radio hablar` / `eco radio dialogo`) y genera **respuestas reales entre Tu Indicativo, Central (`Sala 091` / `COS 062`) y Compañero de apoyo**.
  - **Piper TTS residente en CPU (`CommsPiperClient`)**: mantiene un worker Python permanente con los modelos `.onnx` (`es_ES-sharvard-medium`, `es_ES-davefx-medium`, `es_ES-carlfm-x_low`) cargados en RAM (**0 MB de VRAM**) y realiza *prefetch* del turno `k+1` mientras suena el turno `k`.
  - **Límites duros**: filtro estricto de temática policial sin códigos `10-` (`RealtimePoliceDialogues`), fase de cierre a los ~150 s y tope absoluto de **180 segundos (`realtimeMaxDurationSeconds`)**.

### 3. Denuncias Oficiales, Puntos DGT, Contratos Policiales y Documentos A4 (`EcoCitations` + `EcoRecords`)

- **Menú rápido `F8` y comandos (`eco multa`, `eco expediente`, `eco agente`, `eco documentos`)**:
  - **Captura en tiempo real**: `IEcoLiveContextProvider` recoge sujeto, fecha de nacimiento, antecedentes, matrícula, modelo, color y calle desde **LSPDFR / StopThePed**, vehículos detenidos cercanos, radar y etilómetro.
  - **Catálogo español de 30 preceptos** (`src/EcoCitations/data/spanish_violations.json`): Velocidad, Alcohol y Drogas, Documentación/ITV/Seguro SOA, Conducción, Estacionamiento y Seguridad Ciudadana (`LO 4/2015`).
  - **DNI/NIE módulo 23 y saldo DGT real (`EcoRecords`)**: cada infracción con detracción descuenta puntos sobre `dgt_points_balance` (`12 → ... → 0`), revoca el permiso al llegar a 0 e incrementa `points_revoked_count`.
  - **Contratos / Expedientes multisesión (`police_cases`)**: permite abrir diligencias (`EXP-`), vincular personas (`case_persons`), vehículos (`case_vehicles`), declaraciones (`case_statements`), cronología (`case_events`) y evolucionarlos entre sesiones (`abierto` → `en_curso` → `en_calabozo` → `enviado_juzgado` → `resuelto` → `archivado`).
  - **Documentos HTML5 A4 imprimibles sin servidor**: cada boletín (`BD-`), expediente (`EXP-`), atestado (`ATD-`), acta (`ACT-`) y parte de relevo (`TRN-`) incluye CSV de verificación, pronto pago al 50 %, agente/TIP/cuerpo y se indexa en `EcoSystem\documents\index.html` (`manifest.js`).

### 4. Comisarías y Cuarteles 100 % Interactivos y MLOs (`EcoStations`)

Pulsa **`F6`** dentro de cualquiera de las **6 dependencias** (`12` departamentos cada una = **72 puntos configurados**) en `src/EcoStations/data/stations.json` para abrir el **Hub Unificado**:

| ID | Dependencia | Cuerpo | Puntos | Puertas desbloqueadas |
|---|---|---|---|---|
| `lspd-mission-row` | Mission Row Police Station (CNP Centro · MLO) | `LSPD` | 12 | 65 |
| `lspd-del-perro` | Del Perro Police Station (PL Oeste · MLO) | `LSPD` | 12 | 8 |
| `bcso-paleto` | Paleto Bay Sheriff's Office (Casa Cuartel GC · MLO) | `LSSD` | 12 | 9 |
| `bcso-davis` | Davis Sheriff's Station (CNP Sur) | `LSSD` | 12 | — |
| `lspd-vespucci` | Vespucci Police Station (CNP) | `LSPD` | 12 | — |
| `bcso-sandy` | Sandy Shores Sheriff's Station (GC Sierra · `v_sheriff`) | `LSSD` | 12 | — |

Departamentos reales con persistencia SQLite y `StationWorkEvent`: **Recepción ODAC** (`ACT-`), **Mostrador** (`career_shifts`), **Vestuario** (uniformes españoles y modo Freemode para `EUPMenu`), **Armería** (5 lotes con serie `ARM-`), **Terminal MDT**, **Archivo**, **Calabozos** (Art. 520 LECrim, preso físico y atestado `ATD-`), **Interrogatorios**, **Laboratorio** (`ACT-`), **Sala Ops** (`TRN-`) y **Garaje/Taller** de **42 modelos** (`station_fleet_log`). Cartelería interior y exterior en `.ytd` y `.ydr` convertida a **Policía Nacional (`091`)**, **Guardia Civil (`062`)** y **19 nombres en español** en `stations.xml`. Más detalles en [docs/MLO_COMISARIAS.md](docs/MLO_COMISARIAS.md).

### 5. Patrulla Viva e Incidentes Ambientales (`EcoAmbientAI` + `EcoEmergencyDispatch`)

- **`EcoAmbientAI` (`F7`)**: sustituto limpio de `AmbientAICallouts` con asignación española por zona (`CNP 091`, `PL 092`, `GC 062`, `ATGC Tráfico 062`), 6 escenarios en carretera/ciudad, unidades en espera, escalado aéreo y 4 callouts (`EcoAmbientOfficerDownCallout`, `EcoAmbientPursuitCallout`, `EcoAmbientAssistCallout`, `EcoAmbientShotsFiredCallout`).
- **`EcoEmergencyDispatch`**: FSM acotada para Bomberos, SAMUR, Grúa y Forense respetando topes seguros (`6` vehículos / `14` peds) y watchdog de atascos/retirada.

### 6. Tráfico, Bodycam, Justicia, SOP, Forense, Carrera y Callouts

Todo el flujo policial queda conectado por eventos: `EcoTraffic` alimenta la radio de `EcoComms` y rellena denuncias en `EcoCitations`; las infracciones procesales de `EcoSOP` anulan condenas en `EcoJustice`; `EcoCam` (`F10`) graba un buffer previo de 30 s ante sirenas/armas; `EcoEvidence` protege la cadena de custodia con triggers SQLite inmutables; y `EcoCareer` gestiona rangos, fatiga y desgaste del vehículo.

### 7. Flota Española, Taxis de Madrid, Sirenas Vama AS-320, Uniformes EUP y Señalética de Comisarías

- **Agencias y jurisdicción estricta** (`config/agencies_es/` + `build/spanish_agencies.py`): configuración XML sin declaración `<?xml ...?>` para `ExpandableFileParser`, separando **ciudad (`CNP 091` + `Policía Municipal de Madrid 092`)**, **pueblos y entorno rural (`Guardia Civil 062` / `SEPRONA`, sin modelos urbanos LSPD)** y **autovías/carreteras (`Guardia Civil de Tráfico · ATGC`)**.
- **Ampliación completa de flota y taxis (`build/build_spanish_fleet.py`)**:
  - **CNP (`091`)**: `police` (C4 Picasso), `c4stella` (C4 Stella), `police4` (Altea XL), `police3` (Jumpy UIP), `cnpleon` (SEAT León Z), `cnpmondeo` (Ford Mondeo Z), `cnpjumpyuip` (Furgón UIP/UPR), `policet` (Furgón Celular UIP), `policeb` (BMW RT1200) y `polmav` (EC135 SMA).
  - **Policía Municipal de Madrid (`092`)**: `police2` (Mondeo), `pmmc4` (C4 Picasso PMM), `pmmaltea` (Altea XL PMM), `pmmjumpy` (Furgón Integral), `pmmpathf` (Pathfinder UCE).
  - **Guardia Civil y ATGC (`062`)**: `sheriff` (SEAT León), `sheriff2` (Todoterreno Rural), `pranger` (SEPRONA), `gcaltea`, `gcmondeo`, `gcjumpy`, `pathfigc`, `pathfigar`, `pathfiff`, `gcbmw`, `zafiradgt`, `gcheli` (EC-145 SAER), `atgcleon`, `atgcmond`, `atgcjumpy`.
  - **Emergencias, Grúa y Taxi**: `sprintersamur`, `ambulance`, `bmwsamur`, `porschesamur`, `swift2`, `firetruk` (Autobomba española), `fbi2` (Land Rover Bomberos), `bmwdgpe`, `towtruck`, `towtruck2` (Grúa Plataforma Mapfre) y **`taxi` (Taxi de Madrid blanco con franja roja)** sustituyendo al taxi amarillo estadounidense.
- **Sirenas reales españolas (`build/build_spanish_sirens.py` · `ES_Sirenas_Espanolas`)**: reemplazo de `audio:/sfx/resident/vehicles.awc` mediante LML (`EasyInstall/Resources/FileReplacement`) con **Vama AS-320** Wail/Yelp, bitono **Hi-Lo** europeo (CNP, Guardia Civil, SAMUR, Bomberos) y bocinas neumáticas sin cortes ni clics de bucle.
- **Uniformes españoles base y EUP (`build/build_spanish_uniforms.py`)**: skins propios para `s_m_y_hwaycop_01` (ATGC alta visibilidad), `s_f_y_cop_01` (CNP Mujer), `s_f_y_sheriff_01` (Guardia Civil Mujer), `s_m_y_ranger_01` y `s_f_y_ranger_01` (Policía Municipal de Madrid); más **`ES_EUP_Espana_Pack`** con **8 placas españolas `.ydr`**, cazadoras/polos/chalecos tácticos/gorras para hombre y mujer y **29 presets españoles** en `Plugins\EUP\presetoutfits.ini`.
- **Comisarías 100 % españolas (`build/build_spanish_stations_branding.py`)**: conversión integral de texturas `.ytd` y `.ydr` en `MissionRowPD_MLO`, `PaletoSheriff_MLO` y comisarías base (`ES_Comisarias_CNP_Branding`) sustituyendo escudos LSPD/Sheriff, banderas de EE. UU. y rótulos en inglés por insignias CNP/Guardia Civil, bandera de España y señalética en español.
- **Luces ELS (`config/els_es/`)**: **28 VCF ELS** completos en azul/ámbar reglamentario, `visualsettings.dat` calibrado y corrección de tintado de cristales/puente en `.ytd` + `carvariations.meta`.
- **Auditoría RPF/YDR/YTD e integridad**: `build/rpf_audit/` (C# con `CodeWalker.Core` + `ydr-list`/`ydr-export`/`ydr-import`), `build/dds_codec.py`, `build/es_gfx.py`, `build/file_transaction.py` (escritura atómica con rollback y hash) y `build/verify_lml_v4.py` (verificación completa de **37 mods habilitados**, flota, VCFs, EUP, comisarías y jurisdicción).

---

## Mapa completo de teclas sin colisiones

| Tecla | Mod / Recurso | Archivo de configuración | Acción |
|---|---|---|---|
| `F1` | RAGE Plugin Hook | `RagePluginHook.ini` | Consola de RAGE Plugin Hook. |
| `F2` | chillLSCallouts | `chillLSCallouts.ini` | Menú de callouts. |
| `F3` | CalloutInterface | `CalloutInterface.ini` | Terminal / menú de llamadas. |
| `F4` | *(Libre)* | — | Sin asignación. |
| `F5` | CalloutInterface | `CalloutInterface.ini` | Forzar callout (`LControl + F5` según INI). |
| **`F6`** | **`EcoStations`** | `EcoStations/config.json` | Abrir menú contextual / Hub unificado de comisaría. |
| **`F7`** | **`EcoAmbientAI`** | `EcoAmbientAI/config.json` | Engancharse / interactuar con incidente ambiental (`attachKey`). |
| **`F8`** | **`EcoCitations`** | `EcoCitations/config.json` | Menú de denuncias DGT/LO 4/2015, expedientes A4 y radio en directo. |
| **`F9`** | **`EcoDevTools`** | `EcoSystem/DevTools/config.json` | Panel diagnóstico (bus de eventos, memoria y latencia `OnTick`). |
| **`F10`** | **`EcoCam`** | `EcoCam/config.json` | Bodycam manual on/off. |
| `F11` | SAPF | `SAPF/Config/settings.json` | Grúa / incautación junto al vehículo. |
| `F12` | LocalizadorCompuLiteES | `LocalizadorCompuLiteES.ini` | Menú completo de localizador e historial. |
| `+` *(NumPad)* | EUPMenu | `plugins/EUP/settings.ini` | Menú de uniformes EUP (`MenuToggle=Add`, modelos freemode). |
| `NumPad 1–4` | ELS | `ELS.ini` | Patrones `PRML`, `WRNL`, `SECL` y `Toggle_SECL`. |
| `K` | SAPF | `SAPF/Config/settings.json` | Sentarse e interactuar en puestos informáticos. |
| `E` | LSPDFR / StopThePed / CompuLite | Plugins base | Interacciones estándar de LSPDFR y parada. |

`EcoRadio`, `EcoTraffic`, `EcoCareer`, `EcoScene` y `EcoEvidence` mantienen su tecla propia en `"None"`.

---

## Comandos de consola RPH (`eco ...`)

| Categoría | Comando | Función |
|---|---|---|
| **Diagnóstico** | `eco diag` · `eco reload <Recurso>` · `eco panel` · `eco help` | Diagnóstico completo (`OverBudgetCount`), recarga en caliente y panel DevTools (`eco_diag`, `eco_reload`, `eco_panel` como alias). |
| **Radio en directo** | `eco radio dialogo [tema]` · `eco radio hablar <texto>` · `eco hablar <texto>` · `eco radio parar` · `eco dialogue <matriz>` | Inicia conversaciones policiales bidireccionales en tiempo real (`<= 3 min`), transmite tu propio mensaje para recibir respuesta de Central/apoyo o dispara una matriz pregrabada. |
| **Denuncias y Casos** | `eco multa [código\|sujeto ...]` · `eco expediente [tipo\|cerrar ...]` · `eco agente <Cuerpo> <TIP> <Ind.>` · `eco documentos` | Emite boletín oficial `BD-`, gestiona expedientes `EXP-`, actualiza el perfil del agente y muestra la ruta de `documents/index.html`. |
| **Comisarías y Ropa** | `eco stations <use\|spawn\|book\|dispatch\|cancel\|calibrate\|tp\|here>` · `eco uniform <cnp\|cnp_gorra\|uip\|gc\|samur\|freemode_m\|freemode_f>` | Opera departamentos, saca flota, calibra salas dentro del MLO y cambia uniforme o modo Freemode. |
| **Vehículo** | `eco windows <down\|up\|toggle\|status>` | Sube o baja manualmente la ventanilla del conductor. |
| **RMS y Tráfico** | `eco plate <matrícula>` · `eco id <DNI>` · `eco status <estado>` · `eco radar` · `eco alpr` · `eco bac <val>` · `eco fst <pass\|fail>` · `eco drugtest <pos\|neg>` | Consultas deterministas DGT/ITV/SOA/DNI, estado de patrulla y controles viales. |
| **Justicia / SOP / Forense** | `eco booking <doc> <código>` · `eco case <n>` · `eco audit` · `eco rights` · `eco evidence <collect\|types>` · `eco lab` · `eco cam` | Gestión procesal, auditoría Art. 520 LECrim, evidencias inmutables y bodycam. |
| **Voz IA / Escena / Carrera** | `eco voice <orden>` · `eco interrogate <doc> <pregunta>` · `eco career <start\|end\|status\|rest\|award>` · `eco fleet <fuel\|damage\|weapon\|ammo>` · `eco scene <...>` · `eco callout` · `eco ambient <status\|start\|abort\|attach\|standing>` | Despacho IA, interrogatorio 4 fases, carrera policial, escena, callouts y coordinador ambiental. |

---

## Base de datos SQLite (`ecocore.db`)

Motor SQLite en modo **WAL**, `foreign_keys=ON` y `busy_timeout=5000` ms, con **50 tablas** protegidas mediante consultas parametrizadas (`EcoParams`):

- **Núcleo (`3`)**: `eco_resources`, `eco_kv`, `eco_schema_migrations`.
- **RMS (`EcoRecords` · `5`)**: `rms_citizens` (`dni_nie`, `dgt_points_balance`, `license_max_points`, `points_revoked_count`), `rms_vehicles` (`brand_model`, `itv_status`, `itv_expiry`, `insurance_status`, `insurance_company`, `tax_status`), `rms_criminal_history`, `rms_warrants`, `rms_bolos`.
- **Denuncias y Diligencias (`EcoCitations` · `9`)**: `officer_profile`, `official_citations`, `official_documents`, `police_cases`, `case_persons`, `case_vehicles`, `case_events`, `case_statements`, `document_audit_log`.
- **Comisarías (`EcoStations` · `4`)**: `station_interactions`, `station_custody_log`, `station_armory_log`, `station_fleet_log`.
- **Justicia, SOP y Forense (`11`)**: `justice_cases`, `justice_case_charges`, `justice_bookings`, `justice_verdicts`, `sop_audits`, `sop_use_of_force`, `sop_disciplinary_actions`, `ev_inventory`, `ev_items`, `ev_custody_chain` *(triggers `BEFORE UPDATE/DELETE` inmutables)*, `ev_lab_jobs`.
- **Carrera, Cámara, Escena, Emergencias y Dispatch (`18`)**: `career_officers`, `career_shifts`, `career_fleet`, `career_awards`, `cam_recordings`, `cam_timeline_events`, `scene_scenes`, `scene_units`, `emergency_incidents`, `emergency_dispatches`, `emergency_schema_version`, `dispatch_calls`, `callout_history`, `patrol_calls`, `patrol_wanted_log`, `patrol_callouts`, `patrol_dispatch_records`, `patrol_notifications`.

---

## Configuración global (`ecocore.ini`) y perfiles regionales

Ubicación en juego: `plugins\LSPDFR\EcoSystem\ecocore.ini` (referencia en [config/ecocore.ini](config/ecocore.ini)).

| Sección / Clave | Valor por defecto | Descripción |
|---|---|---|
| `[Core] RegionProfile` | `es` | Selecciona `es` (España: `km/h`, `mg/L`, `€`, `CNP/GC/PL`, `Art. 520 LECrim`) o `us_sa` (`mph`, `%`, `$`, `LSPD/BCSO/SAHP`, `Miranda`). |
| `[Core] TickBudgetMs` | `2` | Límite de presupuesto por tick para diagnosticar cuellos de botella. |
| `[Core] ConfigHotReload` | `true` | Recarga automática cada `500 ms` al modificar `config.json`. |
| `[Core] BackupOnShutdown` | `true` | Copia automática rotativa de `ecocore.db` (`MaxBackups=5`) al salir. |
| `[Player] RollDownWindowOnAim` | `true` | Baja ventanilla del conductor al apuntar desde dentro y sube tras `1000 ms`. |

---

## Documentación técnica del proyecto

| Documento | Contenido |
|---|---|
| [CHANGELOG.md](CHANGELOG.md) | Historial completo desde la creación (`v1.0` / `040eb9a`) hasta `v6.0.0`. |
| [docs/ARQUITECTURA.md](docs/ARQUITECTURA.md) | Arquitectura modular, ciclo de vida, hilos, NAudio y base de datos SQLite. |
| [docs/EVENTOS.md](docs/EVENTOS.md) | Catálogo completo de eventos tipados en `EcoCore.API.Events`. |
| [docs/CONTROLES_Y_COMANDOS.md](docs/CONTROLES_Y_COMANDOS.md) | Tabla integral de teclas, comandos `eco ...` y flujo de servicio recomendado. |
| [docs/MLO_COMISARIAS.md](docs/MLO_COMISARIAS.md) | Comisarías MLO (`Mission Row`, `Del Perro`, `Paleto`), puertas reales y auditoría RPF. |
| [docs/PERFILES_REGIONALES.md](docs/PERFILES_REGIONALES.md) | Reglas de perfiles `es`, `es_es` y `us_sa`. |
| [docs/CREAR_UN_RECURSO.md](docs/CREAR_UN_RECURSO.md) | Guía para desarrollar nuevos recursos sobre `EcoCore.API`. |
| [docs/CATALOGO_MODS_ESPANA_DESCARGA.md](docs/CATALOGO_MODS_ESPANA_DESCARGA.md) | Referencia manual de vehículos, uniformes, sirenas y mapas españoles gratuitos. |
| [docs/archivo/README.md](docs/archivo/README.md) | Índice histórico de auditorías, informes de cierre e inventarios de fase (`v1`–`v4`). |

---

## Estructura del repositorio

```text
LSPDFR/
├── .github/workflows/ci.yml        # CI automatizado (auditoría JSON/XML/Python y compilación .NET)
├── CHANGELOG.md                    # Registro cronológico completo desde v1.0 hasta v5.0.0
├── Directory.Build.props           # Propiedades comunes MSBuild (.NET Framework 4.8)
├── EcoSystem.sln                   # Solución Visual Studio con 24 proyectos (Debug/Release AnyCPU/x64)
├── build/
│   ├── EcoResource.targets         # Empaquetado MSBuild automático de recursos, config.json y data/*.json
│   ├── deploy.ps1                  # Despliegue seguro en GTA V con backup automático (sin sobrescribir BD)
│   ├── verify_lml_v4.py            # Verificador integral de LML, flota, ELS, EUP, sirenas, MLOs y EcoSystem
│   ├── build_spanish_*.py          # Generadores offline de flota/taxi, sirenas Vama AS-320, uniformes y cartelería
│   ├── dds_codec.py / es_gfx.py    # Codificador NumPy DXT1/DXT5 DDS y gráficos vectoriales institucionales
│   ├── file_transaction.py         # Motor de escritura atómica con rollback (.local/file_tx_backups)
│   └── rpf_audit/                  # Auditor/reparador C# de RPF, AWC, YTD/YDR y MLOs basado en CodeWalker
├── config/
│   ├── ecocore.ini                 # Configuración global de referencia
│   ├── profiles/                   # Perfiles regionales us_sa.json, es.json y es_es.json
│   ├── agencies_es/                # Plantillas agency/regions/duty_selection para flota española
│   └── els_es/                     # 28 archivos VCF ELS azul/ámbar + carvariations.meta + visualsettings.dat
├── docs/                           # Guías técnicas activas y archivo histórico en docs/archivo/
├── sql/schema.sql                  # Esquema base del núcleo SQLite
├── src/                            # Código fuente C# de los 23 proyectos de producción
├── tests/EcoCore.Tests/            # Suite de 189 pruebas automatizadas xUnit
└── tools/                          # Auditoría PCM de audios y pipeline de generación de voces
```

---

## Requisitos e instalación

- **Sistema operativo**: Windows 10/11 x64.
- **Juego**: **GTA V Legacy** (incompatible con GTA V Enhanced).
- **Base requerida**: **LSPDFR 0.4.9+** y **RAGE Plugin Hook** (verificado sobre **RPH 1.131** y juego build `3889`).
- **Compilación**: Visual Studio 2022 / MSBuild Build Tools + `.NET Framework 4.8` Developer Pack + NuGet.
- **Opcional para voz dinámica en tiempo real**: Python 3.12 con `piper-tts` (`es_ES-sharvard-medium.onnx`, `es_ES-davefx-medium.onnx`, `es_ES-carlfm-x_low.onnx` en `EcoSystem\voice_models\`) y, si se desea LLM externo en vivo, `llmEndpoint` + variable de entorno `ECOCORE_AI_API_KEY`.

---

## Compilación y pruebas

```powershell
# Restaurar paquetes NuGet
nuget restore EcoSystem.sln

# Compilar Debug y Release en carpeta temporal de staging (sin tocar GTA V)
msbuild EcoSystem.sln /t:Rebuild /p:Configuration=Debug /p:EcoPluginDir="$PWD\.local\stage_debug" /m
msbuild EcoSystem.sln /t:Rebuild /p:Configuration=Release /p:EcoPluginDir="$PWD\.local\stage_release" /m

# Ejecutar las 189 pruebas automatizadas xUnit en Debug y Release
.\packages\xunit.runner.console.2.9.3\tools\net48\xunit.console.exe tests\EcoCore.Tests\bin\Debug\EcoCore.Tests.dll -nologo
.\packages\xunit.runner.console.2.9.3\tools\net48\xunit.console.exe tests\EcoCore.Tests\bin\Release\EcoCore.Tests.dll -nologo
```

---

## Despliegue seguro en GTA V, validación y rollback

> [!WARNING]
> Cierra siempre `GTA5.exe` y `RAGEPluginHook.exe` antes de desplegar. El script `deploy.ps1` **nunca modifica `ecocore.db`** ni sobrescribe tus `config.json` personalizados.

```powershell
# Despliegue completo en Release con copia de seguridad previa
.\build\deploy.ps1 -GtaDir "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V" -Backup:$true

# Verificación integral del estado desplegado (debe salir con código 0)
python build/verify_lml_v4.py --gta "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"
```

### Rollback rápido (en 1 comando)

```powershell
Copy-Item "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR\EcoSystem\backups\deploy_YYYYMMDD_HHMMSS\*.dll" "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR" -Force
```

---

## Licencia

Distribuido bajo licencia **[GPL v3](LICENSE)**.

Los archivos binarios pesados (`.dll`, `.wav`, `.onnx`, `.rpf`, `.db`, `.log`) quedan excluidos del control de versiones mediante [`.gitignore`](.gitignore). Los documentos oficiales generados durante las partidas se guardan localmente en `plugins\LSPDFR\EcoSystem\documents\index.html`.
