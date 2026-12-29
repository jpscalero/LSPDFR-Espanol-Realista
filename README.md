<div align="center">

# LSPDFR Español Realista · EcoSystem

**Ecosistema integral de simulación policial y de emergencias españolas para GTA V Legacy (`LSPDFR 0.4.9+` · `RAGE Plugin Hook 1.131`)**

*24 proyectos `.NET Framework 4.8 (x64)` · 19 recursos modulares desacoplados · Bus de eventos tipado · SQLite WAL · Mezclador NAudio 4 buses DSP VHF · 48 voces clonadas `es-ES` + Diálogos en tiempo real `<= 3 min` · Comisarías MLO interactivas · Boletines DGT/LO 4/2015 y expedientes A4 offline · Flota y agencias CNP / Guardia Civil / Policía Local / SAMUR / Bomberos*

[![Verificación CI](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci.yml/badge.svg)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci.yml)
[![Plataforma](https://img.shields.io/badge/GTA%20V%20Legacy-RPH%201.131%20%7C%20LSPDFR%200.4.9%2B-2ea44f)](#requisitos-e-instalación)
[![Runtime](https://img.shields.io/badge/.NET%20Framework-4.8%20x64-512bd4)](#arquitectura-general)
[![Pruebas xUnit](https://img.shields.io/badge/xUnit-184%2F184%20Debug%20%26%20Release-1f6feb)](#compilación-y-pruebas)
[![Licencia GPL v3](https://img.shields.io/badge/Licencia-GPLv3-blue)](#licencia)

</div>

---

> [!IMPORTANT]
> Este repositorio sustituye por completo la antigua generación `v0.3.2` (`ComunicacionTacticaES.dll`, ya retirada y desactivada con respaldo). Todo el proyecto actual está unificado bajo **EcoSystem**, una arquitectura modular tipo FiveM (QBCore / ox) ejecutada nativamente dentro de **GTA V Legacy + LSPDFR**, **100 % gratuita** y plenamente operativa **sin conexión a internet ni GPU adicional**.

---

## Índice

1. [Qué es EcoSystem y qué transforma en GTA V](#qué-es-ecosystem-y-qué-transforma-en-gta-v)
2. [Arquitectura general](#arquitectura-general)
3. [Los 24 proyectos de la solución](#los-24-proyectos-de-la-solución)
4. [Sistemas principales en detalle](#sistemas-principales-en-detalle)
   - [1. Núcleo Runtime, Persistencia SQLite y Seguridad en Tick](#1-núcleo-runtime-persistencia-sqlite-y-seguridad-en-tick)
   - [2. Comunicaciones por Radio, 48 Voces Españolas, DSP VHF y Diálogo Policial en Tiempo Real (`<= 3 min`)](#2-comunicaciones-por-radio-48-voces-españolas-dsp-vhf-y-diálogo-policial-en-tiempo-real--3-min)
   - [3. Denuncias Oficiales, Puntos DGT, Contratos Policiales y Documentos A4 (`EcoCitations` + `EcoRecords`)](#3-denuncias-oficiales-puntos-dgt-contratos-policiales-y-documentos-a4-ecocitations--ecorecords)
   - [4. Comisarías y Cuarteles 100 % Interactivos y MLOs (`EcoStations`)](#4-comisarías-y-cuarteles-100--interactivos-y-mlos-ecostations)
   - [5. Patrulla Viva e Incidentes Ambientales (`EcoAmbientAI` + `EcoEmergencyDispatch`)](#5-patrulla-viva-e-incidentes-ambientales-ecoambientai--ecoemergencydispatch)
   - [6. Tráfico, Bodycam, Justicia, SOP, Forense, Carrera y Callouts](#6-tráfico-bodycam-justicia-sop-forense-carrera-y-callouts)
   - [7. Flota Española, Luces ELS Azul/Ámbar, Uniformes EUP y Herramientas LML/RPF](#7-flota-española-luces-els-azulámbar-uniformes-eup-y-herramientas-lmlrpf)
5. [Mapa completo de teclas sin colisiones](#mapa-completo-de-teclas-sin-colisiones)
6. [Comandos de consola RPH (`eco ...`)](#comandos-de-consola-rph-eco-)
7. [Base de datos SQLite (`ecocore.db`)](#base-de-datos-sqlite-ecocoredb)
8. [Configuración global (`ecocore.ini`) y perfiles regionales](#configuración-global-ecocoreini-y-perfiles-regionales)
9. [Estructura del repositorio](#estructura-del-repositorio)
10. [Requisitos e instalación](#requisitos-e-instalación)
11. [Compilación y pruebas](#compilación-y-pruebas)
12. [Despliegue seguro en GTA V, validación y rollback](#despliegue-seguro-en-gta-v-validación-y-rollback)
13. [Licencia y notas técnicas](#licencia-y-notas-técnicas)

---

## Qué es EcoSystem y qué transforma en GTA V

**EcoSystem** convierte GTA V Legacy + LSPDFR en un entorno policial español cohesionado donde **todas las áreas están conectadas en tiempo real** mediante eventos tipados y persistencia SQLite entre sesiones:

- **Zonas y cuerpos españoles reales**: ciudades asignadas a **Policía Nacional (CNP · 091)** y **Policía Local (PL · 092)**; carreteras, pueblos y áreas rurales asignadas a **Guardia Civil (GC / ATGC / USECIC · COS 062)**; emergencias coordinadas con **SAMUR-PC / SUMMA 112**, **Bomberos**, **Policía Científica** y **Grúa Municipal**.
- **Comunicaciones vivas sin monólogos**: 48 locutores en español de España, 44 matrices de conversación multi-turno, compositor de matrículas y un motor **bidireccional en tiempo real (máximo 3 minutos / 180 s)** con **Piper TTS residente en CPU** (0 MB de VRAM) donde **tu unidad, tus compañeros y la Central se responden entre sí** según la calle, matrícula, ITV, radar y aviso activos.
- **Multas y diligencias A4 oficiales**: catálogo real de 30 preceptos (`LSV`, `RGC`, `RGV`, `LRCSCVM`, `LO 4/2015`, `Código Penal`), validación real DNI/NIE módulo 23, saldo real de puntos **DGT (12 → 0 → revocado)**, expedientes multisesión (`EXP-`) y boletines/actas/atestados HTML5 A4 imprimibles y consultables sin servidor HTTP.
- **6 comisarías y cuarteles interactivos**: acceso unificado mediante Hub (`F6`), 12 departamentos reales por dependencia (Recepción ODAC, Armería con números de serie, Garaje/Taller, Vestuario CNP/GC/UIP/SAMUR/EUP, Calabozos Art. 520 LECrim con interno físico, Archivo, Interrogatorios, Laboratorio y Ops) y desbloqueo de 82 puertas reales de MLO.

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
        DB["SqliteDatabase WAL + DatabaseManager (ecocore.db · ~41 tablas · Backups automáticos)"]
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

`EcoSystem.sln` compila 24 proyectos x64 sobre `.NET Framework 4.8`:

### Núcleo, herramientas y pruebas (5 proyectos)

| Proyecto | Ruta | Rol en el sistema |
|---|---|---|
| `EcoCore.API` | `src/EcoCore.API` | Contratos puros (`IEcoResource`, `IEcoCore`, `IEcoEventBus`, `IEcoDatabase`, `IEcoConfig`, `IEcoProfile`, `ILspdfrBridge`, `IEcoStationMenu`, `IEcoStationWorld`, `IEcoStationWork`, `IEcoLiveContextProvider`, `IEcoAudioBridge`), `SpanishDniHelper` (DNI/NIE mod 23), `EcoJson` y todos los eventos en `Events/`. **Cero dependencias de RAGE, LSPDFR o SQLite.** |
| `EcoCore` | `src/EcoCore` | Runtime principal: `EcoKernel`, `EventBus`, `SqliteDatabase`, `DatabaseManager`, `ConfigService`, `ResourceConfig`, `ConfigSchema`, `GlobalConfig`, `ProfileService`, `LogManager`, `EcoDiagnostics`, `ResourceManager`. |
| `EcoCore.Plugin` | `src/EcoCore.Plugin` | Adaptador real RAGE/LSPDFR (`EntryPoint`, `LspdfrBridgeImpl`, `StopThePedEventsBridge`, `EcoAudioMixer`, `NativeSqlite`, `PlayerWindowPolicy`). Gestiona `GameFiber`, renderizado 3D/HUD, teclas `F1`–`F12`, puente StopThePed por reflexión y mezclador de audio NAudio. |
| `EcoDevTools` | `src/EcoDevTools` | Consola (`eco`, `eco_diag`, `eco_reload`, `eco_panel`), menú RAGENativeUI (`F9`) con suscripciones y ranking de latencia `OnTick`, y enrutador de subcomandos `eco <subcomando>` hacia `ConsoleCommandEvent`. |
| `EcoCore.Tests` | `tests/EcoCore.Tests` | Suite xUnit (`184` pruebas) que cubre núcleo, SQLite, migraciones, audio DSP, máquina de estados de emergencias, `EcoCitations`, `EcoStations`, `EcoAmbientAI`, DNI/DGT y motor de radio en tiempo real. |

### Recursos modulares (19 recursos)

| # | Recurso | Tecla / Entrada | Función principal |
|---|---|---|---|
| 1 | `EcoCitations` | `F8` / `eco multa` | Catálogo español de 30 preceptos, captura en vivo LSPDFR/StopThePed/radar, perfil del agente, expedientes multisesión (`EXP-`) y boletines/actas HTML5 A4 con visor offline. |
| 2 | `EcoStations` | `F6` / `eco stations` | 6 comisarías y cuarteles interactivos (`Hub` + 12 departamentos), armería con registro de series, taller de flota, calabozos Art. 520 con interno físico, ODAC y 82 puertas reales. |
| 3 | `EcoComms` | Automático / `eco radio` | Locución de radio con bancos `v2`/`v3`/`v4_extra`/`v5` (48 voces), 44 diálogos multi-turno, compositor de matrículas y diálogos policiales bidireccionales en tiempo real (`<= 3 min`) con Piper CPU. |
| 4 | `EcoRecords` | `eco plate` / `eco id` | RMS persistente en español: ciudadanos (DNI/NIE módulo 23, domicilio), vehículos (ITV, SOA, IVTM), saldo de puntos **DGT (12 → 0 → revocado)**, antecedentes, requisitorias y BOLOs. |
| 5 | `EcoTraffic` | `None` / `eco radar` | Radar dual con *fastest lock*, ALPR cada 750 ms sobre matrículas reales, pruebas de alcoholemia (`%` / `mg/L`), FST y narcotest. |
| 6 | `EcoAmbientAI` | `F7` / `eco ambient` | Sustituto propio y gratuito de *AmbientAICallouts* adaptado a zonas españolas (`CNP 091`, `PL 092`, `GC 062`), 6 escenarios, unidades estacionadas y 4 callouts. |
| 7 | `EcoEmergencyDispatch` | Vía EventBus / Ops | Máquina de estados finita (`Requested → Dispatched → EnRoute → Arrived → Working → Departing → Completed`) para Bomberos, SAMUR, Grúa y Forense con límites de entidades y watchdog. |
| 8 | `EcoVoiceAI` | `eco voice` / `eco interrogate` | Interpretación de órdenes policiales e interrogatorios de 4 fases (offline por reglas o HTTP LLM compatible OpenAI/Gemini con degradación segura). |
| 9 | `EcoRadio` | `None` / `eco status` | Máquina de estados de servicio, silenciamiento automático de sirena al bajar/estacionar (`AutomaticSirenCutout`) y publicación de `UnitStatusChangedEvent`. |
| 10 | `EcoJustice` | `eco booking` / `eco case` | Ingreso (`booking`), cálculo de cargos (`charges.json`), juicio diferido asíncrono, veredicto y nulidad automática si `EcoSOP` notifica infracción procesal grave. |
| 11 | `EcoSOP` | `eco audit` / `eco rights` | Auditoría de uso de la fuerza, lectura de derechos (`Miranda` / `Art. 520 LECrim`), control de bodycam y expedientes disciplinarios acumulativos. |
| 12 | `EcoEvidence` | `eco evidence` / `eco lab` | Cadena de custodia protegida con triggers SQLite inmutables (`BEFORE UPDATE/DELETE RAISE ABORT`), tests de campo y cola de laboratorio en segundo plano. |
| 13 | `EcoCam` | `F10` / `eco cam` | Bodycam/dashcam con buffer pre-evento (30 s), activación automática por sirena/armas/pánico y registro de línea temporal. |
| 14 | `EcoCareer` | `None` / `eco career` | Turnos, briefing inicial, rangos (`Cadete` → `Teniente`), fatiga, puntos y persistencia de combustible/daños/armamento de la flota. |
| 15 | `EcoScene` | `None` / `eco scene` | Creación y aseguramiento de escenas, asignación de agencia por zona, solicitud de refuerzos y gestión de props dentro del presupuesto seguro. |
| 16 | `EcoCalloutsPack` | Automático LSPDFR | 4 callouts jugables: `BoloVehicleCallout`, `DomesticDisturbanceCallout`, `SuspectedDuiCallout` y `CrimeSceneEvidenceCallout`. |
| 17 | `Dispatch` | Opcional (`enabled: false`) | Generador de llamadas de ejemplo para pruebas y demostración del bus. |
| 18 | `PatrolStats` | Pasivo | Estadísticas acumuladas de patrulla escuchando eventos de llamadas sin acoplarse a `Dispatch`. |
| 19 | `EcoExampleCallout` | Automático LSPDFR | Callout base `SuspiciousVehicleCallout` con `[CalloutInfo]` de referencia. |

---

## Sistemas principales en detalle

### 1. Núcleo Runtime, Persistencia SQLite y Seguridad en Tick

- **Presupuesto por recurso (`TickBudgetMs = 2`)**: `ResourceManager.Tick()` mide cada `OnTick`. Si un recurso supera los 2 ms, incrementa `OverBudgetCount`, registra aviso con limitador de frecuencia (máx. 1 cada 5 s) y puede activar retroceso automático si `DegradeSlowResources=true`.
- **Aislamiento y recarga en caliente**: todos los `OnLoad`, `OnTick`, `OnUnload` y manejadores de eventos están aislados en bloques protegidos; si falla una edición de `config.json`, `ConfigSchema` rechaza los datos inválidos y conserva la configuración previa funcional.
- **Trazabilidad y copias de seguridad**: `LogManager` escribe en `EcoSystem\logs\ecocore.log` y en un archivo individual por recurso (`EcoCitations.log`, `EcoComms.log`, `EcoStations.log`…). Al cerrar el kernel (`BackupOnShutdown=true`), rota hasta `MaxBackups=5` copias de `ecocore.db`.
- **Comodidad realista del jugador (`[Player]` en `ecocore.ini`)**: `RollDownWindowOnAim=true` baja la ventanilla del conductor (`ROLL_DOWN_WINDOW`) al apuntar desde el interior del vehículo y la vuelve a subir tras `RollUpWindowDelayMs=1000`, sin alterar conducción, físicas, cinturón ni encendido.

### 2. Comunicaciones por Radio, 48 Voces Españolas, DSP VHF y Diálogo Policial en Tiempo Real (`<= 3 min`)

El sistema de comunicaciones (`EcoComms` + `EcoAudioMixer` + `EcoVoiceAI`) está diseñado para eliminar la radio repetitiva de códigos americanos y ofrecer audio inmersivo en español peninsular:

- **Bancos de voces instalados en juego** (no subidos a Git por su tamaño):
  - `voices_es_es_v2` / `v3`: **48 locutores diferenciados** (Centrales 091/062/112, Zetas CNP, UIP, Guardia Civil Tráfico, Patrulla Aérea con ruido de rotor, Bomberos, SAMUR-PC, Policía Científica y Grúa) y **44 matrices multi-turno** (`pol_callout_assign`, `pol_traffic_stop_check`, `gc_traffic_stop_highway`, `pol_pursuit_relay`, `pol_backup_responding`, `pol_hostage_negotiation_setup`, `pol_domestic_violence_viogen`, `fire_rescue_trapped_elevator_home`, `ems_cardiac_arrest_desa`, `death_forensics_lecr`, etc.).
  - `voices_es_es_v4_extra` + `voices_es_es_v5`: clips ambientales y compositor de matrículas/zonas/colores (`EcoSpeechStitcher`).
- **Mezclador NAudio de 4 buses (`EcoAudioMixer`)**:
  - `Critical` (alertas de pánico/tiroteo con *barge-in* inmediato y atenuación de buses inferiores), `Dispatch`, `Ambient` y `Scene3D` (paneo estéreo y atenuación por distancia).
  - Filtrado pasa-banda específico por perfil (`police_vhf` 300–3200 Hz, `police_air` 300–3000 Hz + rotor 11 Hz, `fire_vhf` 280–3100 Hz, `ems_vhf` 320–3400 Hz, `radio_room` 350–3600 Hz, `telephone_*`), clics PTT bitono TETRA/SIRDEE y colas *squelch* exponenciales.
- **Cero monólogos sueltos y diálogo bidireccional en tiempo real (`<= 3 min`)**:
  - `EcoCommsResource` alterna en patrulla entre las conversaciones multi-turno clonadas del banco y el motor `RealtimeRadioDialogueEngine`, que toma el texto y contexto real de cualquier clip ambiental o transmisión de estado/radar/matrícula y genera **respuestas reales entre Tu Indicativo (`officer_profile`), Central (`Sala 091` / `COS 062`) y Compañero de apoyo (`Zeta 22` / `Tráfico 04`)**.
  - **Piper TTS residente en CPU (`CommsPiperClient`)**: mantiene un worker Python permanente con los modelos `.onnx` (`es_ES-sharvard-medium` hombre/mujer, `es_ES-davefx-medium`, `es_ES-carlfm-x_low`) cargados en memoria RAM (**0 MB de VRAM**) y realiza *prefetch* del turno `k+1` mientras suena el turno `k`.
  - **Modo Híbrido LLM + Reglas**: funciona 100 % offline con contexto en vivo (calle real, matrícula, ITV, seguro, velocidad captada, callout) y soporta opcionalmente cualquier endpoint OpenAI / Gemini / Ollama configurando `llmEndpoint` / `ECOCORE_AI_API_KEY`.
  - **Límites duros en código**: filtro estricto de temática policial sin códigos `10-` (`ValidateAndSanitizePoliceTurn`), fase de cierre automático a los ~150 s y corte absoluto a los **180 segundos (3 minutos)** (`realtimeMaxDurationSeconds`).

### 3. Denuncias Oficiales, Puntos DGT, Contratos Policiales y Documentos A4 (`EcoCitations` + `EcoRecords`)

- **Menú rápido `F8` y comandos (`eco multa`, `eco expediente`, `eco agente`, `eco documentos`)**:
  - **Captura en tiempo real**: `IEcoLiveContextProvider` recoge nombre, fecha de nacimiento, antecedentes, matrícula, modelo, color y calle desde **LSPDFR / StopThePed**, vehículos detenidos cercanos, el radar (`RadarSpeedLockedEvent`) y el etilómetro (`SobrietyTestCompletedEvent`).
  - **Catálogo español de 30 preceptos** (`src/EcoCitations/data/spanish_violations.json`): Velocidad (`LSV`/`RGC`/`Art. 379.1 CP`), Alcohol y Drogas (`Art. 20 RGC`/`379.2`/`383 CP`), Documentación/ITV/Seguro SOA (`RGV`/`RDL 8/2004`/`Art. 384 CP`), Conducción (`RGC`), Estacionamiento y Seguridad Ciudadana (`LO 4/2015`).
  - **DNI/NIE módulo 23 y saldo DGT real (`EcoRecords`)**: `SpanishDniHelper` genera y valida identificadores españoles; cada infracción con detracción descuenta puntos sobre `dgt_points_balance` (`12 → ... → 0`) pasando la licencia a `revoked` e incrementando `points_revoked_count` al agotarse.
  - **Contratos / Expedientes multisesión (`police_cases`)**: permite abrir un expediente (`EXP-`), vincular implicados (`case_persons`), vehículos (`case_vehicles`), manifestaciones (`case_statements`), cronología (`case_events`) y evolucionarlo entre sesiones (`abierto` → `en_curso` → `en_calabozo` → `enviado_juzgado` → `resuelto` → `archivado`).
  - **Documentos HTML5 A4 imprimibles sin servidor**: cada boletín (`BD-`), expediente (`EXP-`), atestado (`ATD-`), acta (`ACT-`) y parte de relevo (`TRN-`) incluye CSV de verificación, pronto pago al 50 %, agente/TIP/cuerpo y se indexa en `EcoSystem\documents\index.html` (`manifest.js`) para abrir y buscar directamente en cualquier navegador mediante `file:///`.

### 4. Comisarías y Cuarteles 100 % Interactivos y MLOs (`EcoStations`)

Pulsa **`F6`** dentro de cualquiera de las 6 dependencias configuradas en `src/EcoStations/data/stations.json` para acceder a cada sala o abrir el **Hub Unificado** (navegación completa con `← Volver` sin bloqueo de proximidad al cambiar de departamento desde Recepción):

| ID | Dependencia | Cuerpo | Puntos | Puertas desbloqueadas |
|---|---|---|---|---|
| `lspd-mission-row` | Comisaría CNP (Distrito Centro · Mission Row MLO) | CNP / LSPD | 12 | 65 |
| `lspd-del-perro` | Comisaría de Policía Local (Distrito Oeste · Del Perro MLO) | PL / LSPD | 12 | 8 |
| `bcso-paleto` | Casa Cuartel de la Guardia Civil (Puesto Norte · Paleto MLO) | GC / BCSO | 12 | 9 |
| `bcso-davis` | Comisaría CNP (Distrito Sur · Davis exterior/SAPF) | CNP | 12 | — |
| `lspd-vespucci` | Comisaría CNP (Vespucci exterior/SAPF) | CNP | 12 | — |
| `bcso-sandy` | Puesto Guardia Civil (Sierra / ATGC · `v_sheriff` IPL + SAPF) | GC / SAHP | 12 | — |

**Departamentos operativos reales (persistidos en SQLite y conectados al resto de recursos):**
1. **Recepción y Atención Ciudadana (`entrance` · ODAC)**: atiende comparecencias reales (hurto, daños, Viogén, extravío DNI, hallazgo, citación), comprueba órdenes activas en `rms_warrants` y emite acta `ACT-`.
2. **Mostrador de Servicio (`duty`)**: ficha entrada/salida (`career_shifts`) y conmuta disponibilidad en LSPDFR.
3. **Vestuario (`locker`)**: equipa modelos `CNP UPR`, `CNP + Gorra`, `UIP Antidisturbios`, `Guardia Civil USECIC`, `SAMUR-PC`, `EUP Freemode Hombre/Mujer` (`mp_m_freemode_01` / `mp_f_freemode_01` para menú `+`), lava sangre y repone chaleco al 100 %.
4. **Armería (`armory`)**: entrega 5 lotes de servicio (`Seguridad Ciudadana`, `Tráfico`, `UPR`, `UIP/USECIC`, `Policía Judicial`) con registro de serie y devolución en `station_armory_log`.
5. **Terminal Policial (`mdt` / `office`)**: sienta al agente en el terminal, consulta RMS/DGT, emite/cierra BOLOs y abre el menú `F8`.
6. **Archivo (`archives`)**: consulta y avanza expedientes abiertos de sesiones anteriores (`police_cases` + `justice_cases`).
7. **Calabozos (`cells`)**: verificación Art. 520 LECrim, ingreso físico del detenido en celda (`SpawnStationPrisoner`), generación automática de atestado `ATD-` y rondas de inspección (incluyendo derivación médica a SAMUR).
8. **Interrogatorios (`interview`)**: toma de declaración contrastada con indicios de `ev_items` y actualización de `case_statements`.
9. **Laboratorio y Custodia (`evidence`)**: cola de análisis forenses y emisión de informes periciales `ACT-`.
10. **Sala Ops (`ops`)**: coordinación de Bomberos, SAMUR, Grúa y Forense + emisión de acta de relevos `TRN-`.
11. **Garaje y Taller (`garage`)**: despliegue de 23 modelos españoles en plaza exterior + reparación integral, lavado, repostaje y tintado de lunas (`station_fleet_log`).

### 5. Patrulla Viva e Incidentes Ambientales (`EcoAmbientAI` + `EcoEmergencyDispatch`)

- **`EcoAmbientAI` (`F7`)**: sustituto limpio de `AmbientAICallouts` con asignación española por zona (`CNP 091`, `PL 092`, `GC 062`), 6 escenarios en carretera/ciudad, unidades en espera, escalado con apoyo aéreo y 4 callouts (`EcoAmbientOfficerDownCallout`, `EcoAmbientPursuitCallout`, `EcoAmbientAssistCallout`, `EcoAmbientShotsFiredCallout`).
- **`EcoEmergencyDispatch`**: gestiona el ciclo completo de unidades de Bomberos, SAMUR, Grúa y Policía Científica respetando topes seguros de vehículos/peds y timeouts automáticos.

### 6. Tráfico, Bodycam, Justicia, SOP, Forense, Carrera y Callouts

Todo el flujo policial queda unido por eventos: el radar/ALPR de `EcoTraffic` dispara lecturas de voz en `EcoComms` y rellena multas en `EcoCitations`; los arrestos sin lectura de derechos (`EcoSOP`) anulan condenas en `EcoJustice`; `EcoCam` (`F10`) graba un buffer previo de 30 s cuando activas sirenas o desenfundas; `EcoEvidence` blinda la cadena de custodia mediante triggers SQLite inmutables; y `EcoCareer` acumula rangos, fatiga y desgaste vehicular.

### 7. Flota Española, Luces ELS Azul/Ámbar, Uniformes EUP y Herramientas LML/RPF

- **Agencias y flotas españolas** (`config/agencies_es/`): configuración sin cabecera XML corrupta (`ExpandableFileParser`), separando patrulla urbana CNP/PL (`police` SEAT León, `c4stella` Citroën C4 Picasso, `police2` Mondeo Municipal, `police3` UIP, `police4` Opel Insignia camuflado) de carreteras y zonas rurales GC/ATGC (`sheriff` Pathfinder GC, `pathfigc`, `pathfigar`, `pathfiff`, `gcbmw` BMW R1200RT, `zafiradgt`) más `sprintersamur`, `bmwsamur`, `porschesamur`, `firetruk` y `towtruck`.
- **Luces ELS (`config/els_es/`)**: 15 archivos VCF configurados en azul/ámbar reglamentario, `UseSteadyBurnLights = false`, `visualsettings.dat` calibrado y corrección de tintado de puente en cristales y sirenas.
- **Auditoría e integridad de instalación**:
  - `build/rpf_audit/` (C# con CodeWalker) valida y repara archivos `.rpf`, `.ytd`, `.ymap` y `.ytyp` de comisarías MLO (`useCacheLoader=false`, eliminación de dependencias cruzadas duplicadas).
  - `build/file_transaction.py`: transacciones atómicas con hash y respaldo previo en `.local/file_tx_backups`.
  - `build/verify_lml_v4.py`: auditoría automatizada de mods LML, flota, XMLs, teclas sin solape, puntos de estación sin `"auto"`, `CalloutInterface`, `HeapAdjuster`, `EcoCitations` y `EcoStations`.

---

## Mapa completo de teclas sin colisiones

| Tecla | Mod / Recurso | Archivo de configuración | Acción |
|---|---|---|---|
| `F1` | RAGE Plugin Hook | `RagePluginHook.ini` | Consola de RAGE Plugin Hook. |
| `F2` | chillLSCallouts | `chillLSCallouts.ini` | Menú de callouts. |
| `F3` | CalloutInterface | `CalloutInterface.ini` | Terminal / menú de llamadas. |
| `F4` | *(Libre)* | — | Libre (sin conflictos tras retirar PatrolDrive). |
| `F5` | CalloutInterface | `CalloutInterface.ini` | Forzar callout (`LControl + F5` según configuración). |
| **`F6`** | **`EcoStations`** | `EcoStations/config.json` | Abrir menú contextual / Hub de comisaría. |
| **`F7`** | **`EcoAmbientAI`** | `EcoAmbientAI/config.json` | Engancharse / interactuar con incidente ambiental (`attachKey`). |
| **`F8`** | **`EcoCitations`** | `EcoCitations/config.json` | Menú de denuncias DGT/LO 4/2015, expedientes y consulta rápida. |
| **`F9`** | **`EcoDevTools`** | `EcoSystem/DevTools/config.json` | Panel diagnóstico (bus de eventos, memoria y latencia `OnTick`). |
| **`F10`** | **`EcoCam`** | `EcoCam/config.json` | Bodycam manual on/off. |
| `F11` | SAPF | `SAPF/Config/settings.json` | Grúa / incautación (doble pulsación junto al vehículo). |
| `F12` | LocalizadorCompuLiteES | `LocalizadorCompuLiteES.ini` | Menú completo de localizador e historial. |
| `+` *(NumPad)* | EUPMenu | `plugins/EUP/settings.ini` | Menú de uniformes EUP (`MenuToggle=Add`, modelos freemode). |
| `NumPad 1–4` | ELS | `ELS.ini` | Patrones `PRML`, `WRNL`, `SECL` y `Toggle_SECL`. |
| `K` | SAPF | `SAPF/Config/settings.json` | Sentarse e interactuar en puestos informáticos. |
| `E` | LSPDFR / StopThePed / CompuLite | Plugins base | Interacciones estándar de LSPDFR y parada. |

`EcoRadio`, `EcoTraffic`, `EcoCareer`, `EcoScene` y `EcoEvidence` mantienen su tecla propia en `"None"` para no producir solapamientos.

---

## Comandos de consola RPH (`eco ...`)

Se introducen directamente en la consola de RAGE Plugin Hook (sin barra inicial):

| Categoría | Comando | Función |
|---|---|---|
| **Diagnóstico** | `eco diag` · `eco reload <Recurso>` · `eco panel` · `eco help` | Diagnóstico completo (`OverBudgetCount`), recarga en caliente y panel DevTools (`eco_diag`, `eco_reload`, `eco_panel` como alias). |
| **Radio en directo** | `eco radio dialogo [tema]` · `eco radio hablar <texto>` · `eco hablar <texto>` · `eco radio parar` · `eco dialogue <matriz>` | Inicia conversaciones policiales bidireccionales en tiempo real (`<= 3 min`), transmite tu propio mensaje para recibir respuesta de Central/apoyo o dispara una matriz pregrabada. |
| **Denuncias y Casos** | `eco multa [código\|sujeto ...]` · `eco expediente [tipo\|cerrar ...]` · `eco agente <Cuerpo> <TIP> <Ind.>` · `eco documentos` | Emite boletín oficial DGT/LO 4/2015, gestiona expedientes `EXP-`, actualiza el perfil del agente y muestra la ruta de `documents/index.html`. |
| **Comisarías y Ropa** | `eco stations <use\|spawn\|book\|dispatch\|cancel\|calibrate\|tp\|here>` · `eco uniform <cnp\|cnp_gorra\|uip\|gc\|samur\|freemode_m\|freemode_f>` | Opera departamentos, saca flota, calibra salas dentro del MLO y cambia uniforme o modo Freemode. |
| **Vehículo** | `eco windows <down\|up\|toggle\|status>` | Sube o baja manualmente la ventanilla del conductor. |
| **RMS y Tráfico** | `eco plate <matrícula>` · `eco id <DNI>` · `eco status <estado>` · `eco radar` · `eco alpr` · `eco bac <val>` · `eco fst <pass\|fail>` · `eco drugtest <pos\|neg>` | Consultas deterministas DGT/ITV/SOA/DNI, estado de patrulla y controles viales. |
| **Justicia / SOP / Forense** | `eco booking <doc> <código>` · `eco case <n>` · `eco audit` · `eco rights` · `eco evidence <collect\|types>` · `eco lab` · `eco cam` | Gestión procesal, auditoría Art. 520 LECrim, evidencias inmutables y bodycam. |
| **Voz IA / Escena / Carrera** | `eco voice <orden>` · `eco interrogate <doc> <pregunta>` · `eco career <start\|end\|status\|rest\|award>` · `eco fleet <fuel\|damage\|weapon\|ammo>` · `eco scene <...>` · `eco callout` · `eco ambient <status\|start\|abort\|attach\|standing>` | Despacho IA, interrogatorio 4 fases, carrera policial, escena, callouts y coordinador ambiental. |

---

## Base de datos SQLite (`ecocore.db`)

Motor SQLite en modo **WAL**, `foreign_keys=ON` y `busy_timeout=5000` ms, con más de **40 tablas** protegidas mediante consultas parametrizadas (`EcoParams`):

- **Núcleo (`sql/schema.sql`)**: `eco_resources`, `eco_kv`.
- **RMS (`EcoRecords`)**: `rms_citizens` (incluye `dni_nie`, `dgt_points_balance`, `license_max_points`, `points_revoked_count`), `rms_vehicles` (`brand_model`, `itv_status`, `itv_expiry`, `insurance_status`, `insurance_company`, `tax_status`), `rms_criminal_history`, `rms_warrants`, `rms_bolos`.
- **Denuncias y Diligencias (`EcoCitations`)**: `officer_profile`, `official_citations`, `official_documents`, `police_cases`, `case_persons`, `case_vehicles`, `case_events`, `case_statements`, `document_audit_log`.
- **Comisarías (`EcoStations`)**: `station_interactions`, `station_custody_log`, `station_armory_log`, `station_fleet_log`.
- **Justicia, SOP y Forense**: `justice_cases`, `justice_case_charges`, `justice_bookings`, `justice_verdicts`, `sop_audits`, `sop_use_of_force`, `sop_disciplinary_actions`, `ev_inventory`, `ev_items`, `ev_custody_chain` *(con triggers `BEFORE UPDATE/DELETE` inmutables)*, `ev_lab_jobs`.
- **Carrera, Cámara, Escena, Emergencias y Dispatch**: `career_officers`, `career_shifts`, `career_fleet`, `career_awards`, `cam_recordings`, `cam_timeline_events`, `scene_scenes`, `scene_units`, `emergency_incidents`, `emergency_dispatches`, `emergency_schema_version`, `dispatch_calls`, `callout_history`, `patrol_*`.

---

## Configuración global (`ecocore.ini`) y perfiles regionales

Ubicación en juego: `plugins\LSPDFR\EcoSystem\ecocore.ini` (referencia en [config/ecocore.ini](config/ecocore.ini)).

| Sección / Clave | Valor por defecto | Descripción |
|---|---|---|
| `[Core] RegionProfile` | `es` | Selecciona `es` (España: `km/h`, `mg/L`, `€`, `CNP/GC/PL`, `Art. 520 LECrim`) o `us_sa` (`mph`, `%`, `$`, `LSPD/BCSO/SAHP`, `Miranda`). |
| `[Core] TickBudgetMs` | `2` | Límite de presupuesto por tick para diagnosticar cuello de botella. |
| `[Core] ConfigHotReload` | `true` | Recarga en caliente automática cada `500 ms` al guardar `config.json`. |
| `[Core] BackupOnShutdown` | `true` | Copia automática rotativa de `ecocore.db` (`MaxBackups=5`) al salir. |
| `[Player] RollDownWindowOnAim` | `true` | Baja ventanilla del conductor al apuntar desde dentro y sube tras `1000 ms`. |

---

## Estructura del repositorio

```text
LSPDFR/
├── .github/workflows/ci.yml        # CI automatizado (auditoría JSON/XML/Python y compilación .NET)
├── EcoSystem.sln                   # Solución Visual Studio con 24 proyectos (Debug/Release AnyCPU/x64)
├── build/
│   ├── EcoResource.targets         # Empaquetado MSBuild automático de recursos, config.json y data/*.json
│   ├── deploy.ps1                  # Despliegue seguro en GTA V con backup automático (sin sobrescribir BD)
│   ├── verify_lml_v4.py            # Verificador integral de LML, flota, ELS, EUP, teclas, MLOs y EcoSystem
│   ├── file_transaction.py         # Motor de escritura atómica con rollback (.local/file_tx_backups)
│   └── rpf_audit/                  # Auditor/reparador C# de RPF y MLOs basado en CodeWalker
├── config/
│   ├── ecocore.ini                 # Configuración global de referencia
│   ├── profiles/                   # Perfiles regionales us_sa.json, es.json y es_es.json
│   ├── agencies_es/                # Plantillas agency/regions/duty_selection para flota española
│   └── els_es/                     # 15 archivos VCF ELS azul/ámbar + carvariations.meta + visualsettings.dat
├── docs/                           # Documentación técnica, eventos, controles, MLOs y catálogos
├── sql/schema.sql                  # Esquema base del núcleo SQLite
├── src/                            # Código fuente C# de los 23 proyectos de producción
├── tests/EcoCore.Tests/            # Suite de 184 pruebas automatizadas xUnit
└── tools/voice_gen/                # Scripts Python de auditoría F0/MFCC y generación de bancos de voz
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

# Ejecutar las 184 pruebas automatizadas xUnit en Debug y Release
.\packages\xunit.runner.console.2.9.3\tools\net48\xunit.console.exe tests\EcoCore.Tests\bin\Debug\EcoCore.Tests.dll -nologo
.\packages\xunit.runner.console.2.9.3\tools\net48\xunit.console.exe tests\EcoCore.Tests\bin\Release\EcoCore.Tests.dll -nologo
```

---

## Despliegue seguro en GTA V, validación y rollback

> [!WARNING]
> Cierra siempre `GTA5.exe` y `RAGEPluginHook.exe` antes de desplegar. El script `deploy.ps1` **nunca modifica `ecocore.db`** ni sobrescribe tus `config.json` personalizados (salvo migraciones aditivas seguras y con backup).

```powershell
# Despliegue completo en Release con copia de seguridad previa
.\build\deploy.ps1 -GtaDir "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V" -Backup:$true

# Verificación integral del estado desplegado (debe salir con código 0)
python build/verify_lml_v4.py --gta "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"
```

### Rollback rápido (en 1 comando)

Si necesitas volver exactamente a las DLLs anteriores al último despliegue:

```powershell
Copy-Item "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR\EcoSystem\backups\deploy_YYYYMMDD_HHMMSS\*.dll" "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR" -Force
```

---

## Licencia y notas técnicas

- Distribuido bajo licencia **[GPL v3](LICENSE)**.
- Los archivos binarios pesados (`.dll`, `.wav`, `.onnx`, `.rpf`, `.db`, `.log`, paquetes descargados) quedan excluidos del control de versiones mediante [`.gitignore`](.gitignore) para mantener el repositorio limpio y auditable.
- Los documentos oficiales generados durante las partidas se guardan localmente en `plugins\LSPDFR\EcoSystem\documents\index.html` y pueden abrirse directamente sin levantar ningún servidor web local.
