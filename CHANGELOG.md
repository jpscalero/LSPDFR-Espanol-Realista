# Historial completo de cambios (`CHANGELOG`)

Registro técnico cronológico de **LSPDFR Español Realista · EcoSystem**, desde la creación inicial de la arquitectura modular hasta la versión **v6.0.1**.

---

## [v6.0.1] — Reparación EUPMenu (+), Metas de Flota, Rendimiento y Estabilidad

### Corregido
- **Crash de EUPMenu (`System.FormatException` en `GetConfigs()`)**: las 13 secciones nuevas `[ES ...]` de `Plugins\EUP\presetoutfits.ini` ahora incluyen `Parachute=0:0` (clave obligatoria `int:int`), se normalizan las cabeceras con tilde (`[ES CNP UIP Chaleco Tactico Male]`, `[ES CNP GEO Chaleco Tactico Male]`) y se sanea `Ear=0:0:1` → `0:0` en 6 secciones heredadas. Todas las ~764 secciones cumplen las 14 claves de prenda `^\d+:\d+$` + `Gender`/`Category`/`Category2`.
- **Generador EUP reproducible (`build/eup_presets.py`)**: definición declarativa de los 29 presets `ESPANA`, regeneración idempotente, validación completa y staging a `.local/staging_eup/presetoutfits.ini`; integrado en `build/build_spanish_uniforms.py` y validado por `build/verify_lml_v4.py`.
- **Flota española (`build/build_spanish_fleet.py`)**: `clone_vehicles_meta_item` escribe `diffuseTint` en el atributo `value` sin texto interior (adiós a `<diffuseTint value="0xAA0A0A0A">0x00FFFFFF</diffuseTint>`), todos los addons (`cnp*`, `pmm*`, `gc*`, `atgc*`, `gcheli`) llevan `audioNameHash` explícito (`POLICE`, `POLICE2`, `POLICET`, `PRANGER`, `POLMAV`) y los `vehicles.meta` addon incluyen `txdRelationships` (`vehicles_poltax_interior`, `vehicles_cav_interior`, `vehicles_flyer_interior` y cadenas a `vehshare`).
- **`ES_Fleet_Lighting/data/vehicles.meta`**: restauradas las relaciones TXD de `police`, `police2`, `police3`, `police4`, `sheriff`, `c4stella` (`vehicles_poltax_interior`), `policeb` (`vehicles_chopperbk_interior`) y `fbi2` (`vehicles_cav_interior`) conservando RealisticCarDamage.
- **PaletoSheriff_MLO**: mural `cs1_06_rsl_dr_policemural_0001...` ajustado de `512x260` a la dimensión estándar `512x256` en `build/build_spanish_stations_branding.py`.
- **Estabilidad y rendimiento**: `EcoStations.OnLoad` baja de ~3 s al diferir `ON_ENTER_MP()` al primer tick en el hilo de juego (~350 ms); `EcoAmbientAI` registra los 4 callouts escalonados (1 por tick cada 250 ms) y escribe línea informativa `Log.Info` al completarlos; primer escaneo de `EcoStations` sin creación de entidades durante 2 ciclos; muestreo inicial de `EcoCam`, entorno de `EcoComms` y poda de `EcoTraffic` escalonados.
- **Verificación y tests**: `build/verify_lml_v4.py` valida el esquema completo de `presetoutfits.ini`, ausencia de texto en `<diffuseTint>`, `audioNameHash` no vacío, `txdRelationships` y `RagePluginHook.ini`/`lspdfr.ini`; nueva suite `tests/EcoCore.Tests/EupFleetStabilityV601Tests.cs` (193/193).

---

## [v6.0.0] — Flota Española Completa, Taxi de Madrid, Sirenas Vama AS-320, Uniformes EUP/Peds y Comisarías 100 % Españolas

### Añadido
- **Jurisdicción española estricta ciudad / rural / autovía (`build/spanish_agencies.py` + `config/agencies_es/`)**
  - Separación real entre **Policía Nacional (`091`) + Policía Municipal de Madrid (`092`)** en `LosSantosCity`, **Guardia Civil (`062`) + SEPRONA** en `LosSantosCounty` / `BlaineCounty` (sin modelos LSPD urbanos residuales) y **Guardia Civil de Tráfico (`ATGC`)** en carreteras (`StatePatrol` / `CustomRegions`).
  - Integración completa de `Loadout` y `SpecialUnit` (`Unidad Motorizada` con `policeb` en ciudad y `gcbmw` en condados, `Supervisor`, `Unidad Interceptora`, `LocalAir` rural con `gcheli` y eliminación de `fbi2` en unidades SWAT).
- **14 vehículos nuevos españoles + Taxi de Madrid (`build/build_spanish_fleet.py`) + 13 nuevos VCF ELS (`config/els_es/`)**
  - Flota add-on LML modular (`ES_CNP_Flota_Addon`, `ES_PMM_Flota_Addon`, `ES_GC_Flota_Addon`, `ES_Bomberos_Mapfre_Addon`, `ES_Taxi_Madrid`): `cnpleon`, `cnpmondeo`, `cnpjumpyuip`, `policet`, `pmmc4`, `pmmaltea`, `pmmjumpy`, `pmmpathf`, `gcaltea`, `gcjumpy`, `gcmondeo`, `sheriff2`, `pranger`, `gcheli` (EC-145 SAER), `atgcleon`, `atgcmond`, `atgcjumpy`, `firetruk` (Autobomba española), `towtruck2` (Grúa Plataforma Mapfre) y **`taxi`** (Taxi de Madrid blanco con franja roja).
  - **28 archivos VCF ELS** en azul/ámbar reglamentario alineados con los huesos reales de cada modelo y sincronizados en `StationSpanishCatalog` (42 modelos en garaje).
- **Sirenas reales españolas (`build/build_spanish_sirens.py` + `build/rpf_audit/AwcAudit.cs`)**
  - Paquete LML `ES_Sirenas_Espanolas` reemplazando los 14 streams principales de `audio:/sfx/resident/vehicles.awc` (`EasyInstall/Resources/FileReplacement`): **Vama AS-320** Wail/Yelp, bitonos **Hi-Lo** europeos (CNP, Guardia Civil, SAMUR, Bomberos) y airhorn sintetizados sin cortes de bucle.
- **Uniformes españoles base, placas EUP `.ydr` y 29 presets (`build/build_spanish_uniforms.py`)**
  - `ES_Peds_Espana`: texturas españolas reales sobre `s_m_y_hwaycop_01` (ATGC alta visibilidad), `s_f_y_cop_01` (CNP Mujer), `s_f_y_sheriff_01` (GC Mujer), `s_m_y_ranger_01` y `s_f_y_ranger_01` (Policía Municipal de Madrid).
  - `ES_EUP_Espana_Pack`: 8 placas físicas españolas `.ydr` + `+hidr.ytd`, cazadoras, polos técnicos, chalecos UIP/USECIC/GEO/PMM, gorras y cinturones para `mp_m_freemode_01` / `mp_f_freemode_01`, 13 nuevos presets en `Plugins\EUP\presetoutfits.ini` (29 en total bajo `ESPANA`) y 8 nuevos conjuntos en `StationSpanishCatalog`.
- **Comisarías y señalética 100 % españolas (`build/build_spanish_stations_branding.py` + `build/rpf_audit/VehicleAudit.cs`)**
  - Soporte completo `ydr-list` / `ydr-export` / `ydr-import` con `CodeWalker.Core` para editar texturas embebidas en `.ydr` además de `.ytd`.
  - Sustitución de escudos LSPD/Sheriff, banderas de EE. UU., murales y placas de salas en `MissionRowPD_MLO`, `PaletoSheriff_MLO` y comisarías base (`ES_Comisarias_CNP_Branding`), además de los 19 nombres de comisaría en `lspdfr/data/stations.xml` y `outfits.xml`.
- **Suite ampliada a 189/189 pruebas xUnit (`tests/EcoCore.Tests/UpgradesV6Tests.cs`)** y cobertura integral en `build/verify_lml_v4.py` (**37 mods habilitados, 31 packs ES**).

---

## [v5.0.0] — Ecosistema Español Integral, Documentos A4, Comisarías 12 Departamentos y Radio en Tiempo Real (`<= 3 min`)

**Hitos de código y documentación:** `9e72ced` → `d509af6` → `3cead0c` → `f22813c` → `1719986` → cierre `v5.0.0`

### Añadido
- **Sustituto nativo gratuito de AmbientAICallouts (`src/EcoAmbientAI` · Tecla `F7`)**
  - Nuevo recurso `EcoCore.Resources.EcoAmbientAI.csproj` (proyecto `#23` de la solución) con máquina de estados finita acotada (`Idle → Dispatched → EnRoute → OnScene → Escalated/Resolving → Clearing → Completed|Failed`).
  - Asignación geográfica española real mediante `AmbientZoneResolver`: **Policía Nacional (`CNP · 091`)** y **Policía Local (`PL · 092`)** en núcleos urbanos; **Guardia Civil (`GC / ATGC · 062`)** en carreteras, pueblos y condado.
  - 6 escenarios ambientales, unidades estacionadas, apoyo aéreo configurable y 4 callouts registrados (`EcoAmbientOfficerDownCallout`, `EcoAmbientPursuitCallout`, `EcoAmbientAssistCallout`, `EcoAmbientShotsFiredCallout`), controlables por `F7` o `eco ambient <status|start|abort|attach|standing>`.
- **Sistema oficial de denuncias, expedientes y documentos HTML5 A4 (`src/EcoCitations` · Tecla `F8`)**
  - Nuevo recurso `EcoCore.Resources.EcoCitations.csproj` (proyecto `#24` de la solución) con menú rápido `F8` y comandos `eco multa`, `eco expediente`, `eco agente` y `eco documentos`.
  - Captura en vivo (`IEcoLiveContextProvider` en `EcoCore.Plugin`) desde **LSPDFR**, **StopThePed**, vehículos detenidos cercanos, **radar (`RadarSpeedLockedEvent`)** y **etilómetro (`SobrietyTestCompletedEvent`)**.
  - Catálogo español (`src/EcoCitations/data/spanish_violations.json`) con **30 preceptos** (`LSV`, `RGC`, `RGV`, `LRCSCVM`, `LO 4/2015`, `Código Penal`), importe en euros, pronto pago automático al 50 %, detracción real de puntos, inmovilización y detección de delito penal.
  - Persistencia en SQLite (`PoliceCasesStore`): `officer_profile`, `official_citations`, `official_documents`, `police_cases`, `case_persons`, `case_vehicles`, `case_events`, `case_statements` y `document_audit_log`.
  - Validación real DNI/NIE módulo 23 (`SpanishDniHelper`) y detracción persistente de saldo **DGT (`12 → 0 → revocado`)** en `EcoRecords` (`dgt_points_balance`, `points_revoked_count`).
  - Generador **`CitationDocumentBuilder`**: boletines de denuncia (`BD-`), expedientes policiales multisesión (`EXP-`), atestados de detención (`ATD-`), actas (`ACT-`) y partes de relevo (`TRN-`) en HTML5 tamaño A4 con CSV de verificación e índice offline buscable (`EcoSystem\documents\index.html` + `manifest.js`).
- **Comisarías y cuarteles 100 % interactivos (`src/EcoStations` · Tecla `F6`)**
  - Ampliación completa mediante `StationDepartmentWorkflows`: **6 comisarías × 12 departamentos = 72 puntos activos** (`Mission Row`, `Del Perro`, `Paleto Bay`, `Davis`, `Vespucci`, `Sandy Shores`).
  - Hub unificado accesible con `F6` y navegación completa (`← Volver`) sin bloqueo de distancia al cambiar de departamento desde Recepción.
  - Flujos reales conectados a SQLite y EventBus: Recepción/ODAC (atención ciudadana, consulta `rms_warrants`, acta `ACT-`), Mostrador (`career_shifts`), Vestuario (uniformes CNP/UPR/UIP/GC/SAMUR + modo Freemode para `EUPMenu`), Armería (5 lotes con serie `ARM-` en `station_armory_log`), Terminal MDT/Despacho, Archivo (`police_cases` + `justice_cases`), Calabozos Art. 520 LECrim con preso físico en celda y atestado `ATD-`, Interrogatorios contrastados con evidencias `ev_items`, Laboratorio pericial, Sala de Operaciones (`TRN-`) y Garaje/Taller de 23 vehículos (`station_fleet_log`).
- **Radio policial bidireccional en tiempo real (`<= 3 min`) (`src/EcoComms`)**
  - `RealtimePoliceDialogues` + `RealtimeRadioDialogueEngine` + `CommsPiperClient` con worker Python residente en CPU (**0 MB de VRAM**) y *prefetch* del turno siguiente (`k+1`).
  - Sustitución de monólogos ambientales sueltos: cada clip ambiental, cambio de estado, captura de radar o comando (`eco radio dialogo`, `eco radio hablar <texto>`) genera intercambios reales entre **Tu Indicativo**, **Central (`Sala 091` / `COS 062`)** y **Compañero de patrulla**.
  - Funciona 100 % offline con contexto en vivo (calle real, matrícula, ITV, seguro, velocidad, callout) o con endpoint HTTP compatible OpenAI/Gemini/Ollama, bajo filtro estricto de dominio policial sin códigos `10-`, fase de cierre a ~150 s y tope duro de **180 segundos (3 minutos)**.
- **Infraestructura del repositorio y CI/CD**
  - `.github/workflows/ci.yml` (`scripts-and-data-audit` + `dotnet-build-api-and-core`), licencia GPL v3 (`LICENSE`), enrutamiento de subcomandos `eco multa`/`expediente`/`agente`/`documentos`/`radio`/`hablar`/`ambient` en `EcoDevTools`, archivo de auditorías históricas en `docs/archivo/` y reconstrucción documental desde cero.

### Corregido y verificado
- Corrección en `EcoStations` de escaneo cada 80 ms con filtro de altura Z, marcadores apoyados al suelo, menús con `WidthOffset` ampliado, consultas asíncronas fuera del tick, rotación ordenada de puertas sin solapes y salida de garaje segura (`>= 6 m`).
- Suite de pruebas ampliada a **184 casos xUnit ejecutados en Debug y Release** (0 errores, 0 fallos, 0 omitidos).

---

## [v4.0] — Flota Española, Luces ELS Azul/Ámbar, Reparación RPF/MLO con CodeWalker y Depuración de Teclas

**Hitos de código:** `3649f32` → `4a7e098` → `fce1dd9` → `225a4ee` → `80be079` → `99b42ef` → `dd856cd` → `a900fc9` → `e152a7d`

### Añadido y corregido
- **EUPMenu y vestuario español**: activación real de tecla `+` (`MenuToggle=Add`), omisión segura de comprobaciones obsoletas (`SkipInstallCheck=true`, `SkipDLCCheck=true`), 16 presets españoles en `presetoutfits.ini` y comandos `eco uniform <cnp|cnp_gorra|uip|gc|samur|freemode_m|freemode_f>` conservando armas y chaleco.
- **Flota española, texturas y luces ELS azul/ámbar**:
  - Creación de **15 VCF ELS** (`config/els_es/*.xml`: `POLICE`, `POLICE2`, `POLICE3`, `POLICE4`, `C4STELLA`, `GCBMW`, `sheriff`, `pathfigc`, `pathfigar`, `pathfiff`, `ambulance`, `sprintersamur`, `bmwsamur`, `porschesamur`, `bmwdgpe`) en configuración reglamentaria azul/ámbar, `UseSteadyBurnLights = false`, `visualsettings.dat` calibrado y `carvariations.meta` (`sirenSettings`).
  - Desactivación de tintado oscuro en cristales/puentes y lentes azules en `police.ytd`, `c4stella.ytd`, `police4.ytd`, `gcbmw.ytd` y `sheriff.ytd` (`build/rpf_audit/VehicleAudit.cs` + `ES_Fleet_Lighting`).
- **Reparación profunda de comisarías MLO (`build/rpf_audit/MloAudit.cs`)**:
  - Auditoría binaria y reparación RPF/YTYP/YMAP con `CodeWalker.Core` para `MissionRowPD_MLO`, `DelPerroPD_MLO` y `PaletoSheriff_MLO`: eliminación de dependencias cruzadas conflictivas (`hei_dlc_heist_police.ytyp` en Paleto, `GROUP_MAP_SP` duplicado en Del Perro), desactivación de `useCacheLoader` roto y extracción de salas `CMloRoomDef`.
  - Registro y desbloqueo periódico en tiempo real de **82 puertas físicas** mediante `ADD_DOOR_TO_SYSTEM` (`65` en Mission Row, `8` en Del Perro, `9` en Paleto Bay) y fijación en memoria del interior vanilla `v_sheriff` para Sandy Shores (`REQUEST_IPL` / `PIN_INTERIOR_IN_MEMORY`).
- **Mapa de teclas sin colisiones, estabilidad y limpieza de mods conflictivos**:
  - Desactivación de teclas por defecto en `EcoRadio` (`F7` → `None`) y `EcoTraffic` (`F8` → `None`), cierre de solapes con `Clearance`, `ELS`, `CalloutInterface`, `LocalizadorCompuLiteES` (`F12`) y `SAPF` (`F11` / `K`).
  - Retirada completa de `PatrolDrive` (para devolver físicas de conducción y control natural del personaje), añadida la opción `[Player] RollDownWindowOnAim=true` (`PlayerWindowControl`) para bajar la ventanilla del conductor al apuntar.
  - Verificación integral automatizada en `build/verify_lml_v4.py` (incluyendo validación de carpetas `postal/` y `textures/` de `CalloutInterface` y desactivación segura de `NPCMemory` por dependencia incompatible).
  - Ampliación de banco con `dialogues_es_es_v5.json` (**8 diálogos adicionales**) y `EcoRadio` / `EcoComms` con perfiles DSP por servicio y enfriamiento global anti-spam.

---

## [v3.0] — Auditoría Acústica de Semillas, 36 Matrices Multi-turno, Radio v4 y Herramientas LML

**Hitos de código:** `9b25197` → `ab01692` → `fbb3623` → `58ff193` → `a74a107` → `b2565af` → `3452dda` → `1de3467`

### Añadido y corregido
- **Auditoría acústica de las 48 voces (`tools/voice_gen/`)**: análisis pYIN de frecuencia fundamental F0 (`cast_pitch_audit.csv`, `cast_pitch_final.csv`) y matriz de similitud MFCC (`audit_cast_similarity.py`), regenerando 12 semillas para maximizar distinción tímbrica.
- **Banco `voices_es_es_v3` y parche `v4`**:
  - Generación completa de **36 matrices × 8 variantes (`1.512` turnos)** en `dialogues_es_es_v3.json` con español peninsular y cero códigos `10-`.
  - Generación adicional `v4` (`generate_radio_v4.py` / `EcoRadioV4.cs` / `EcoSpeechComposer.cs`) con **96 frases ambientales**, **424 fragmentos de matrícula/zona/color** y **912 entradas de parche** (`dialogues_es_es_v4_patch.json`).
- **Nacimiento de `EcoStations` e infraestructura española LML (`build/`)**:
  - Primer despliegue estructurado de `src/EcoStations` y plantillas XML de agencias españolas en `config/agencies_es/` (`agency.es.xml`, `DefaultRegions.es.xml`, `CustomRegions.es.xml`, `SpecialUnits.es.xml`, `duty_selection.es.xml`, `models.json`).
  - Eliminación de cabecera `<?xml ...?>` incompatible con `ExpandableFileParser` de LSPDFR (`1de3467`).
  - Creación del motor de transacciones atómicas en disco `build/file_transaction.py`, respaldos verificados por SHA-256 (`ecosystem_deploy_backup.py`), e instaladores/auditores `spanish_agencies.py`, `install_downloaded_spanish.py` y `repair_lml_v4.py`.
  - Caché de matrículas ALPR (`PlateLookupCache.cs`) y optimización de presupuesto por tick en `EcoTraffic`, `EcoCam`, `EcoEvidence` y `EcoScene`.

---

## [v2.0] — Mezclador NAudio de 4 Buses, Despacho Multiagencia, Banco 48 Voces v2 y Puente StopThePed

**Hitos de código:** `d4e71f8` → `ce73923` → `5fa4009` → `804ff0d` → `114233f` → `dfaa4d7`

### Añadido y cambiado
- **Mezclador de audio profesional (`EcoAudioMixer` + `AudioContracts`)**:
  - Sustitución de `System.Media.SoundPlayer` por mezcla NAudio a 48 kHz estéreo con 4 buses jerárquicos (`Critical`, `Dispatch`, `Ambient`, `Scene3D`), *ducking*, clic PTT bitono TETRA, paneo 3D por distancia y colas de *squelch* exponenciales sin locks en el hilo de audio.
  - Perfiles DSP diferenciados (`police_vhf`, `police_air` con rotor 11 Hz, `fire_vhf`, `ems_vhf`, `radio_room`, `telephone_internal`, `telephone_commercial`).
- **Nuevos recursos de comunicaciones y operaciones (`EcoComms` y `EcoEmergencyDispatch`)**:
  - Incorporación de `EcoComms` y `EcoEmergencyDispatch` a `EcoSystem.sln` (`22` proyectos).
  - Máquina de estados finita acotada en `EcoEmergencyDispatch` (`Requested → Dispatched → EnRoute → Arrived → Working → Departing → Completed|Failed`), límites duros de flota (`6` vehículos / `14` peds), watchdog anti-atasco y persistencia SQLite (`emergency_incidents`, `emergency_dispatches`).
  - Integración por reflexión en `LspdfrBridgeImpl` y `StopThePedEventsBridge` con los eventos reales de `StopThePed` y llamadas de respaldo de `UltimateBackup`.
- **Banco de voces `v2` (48 locutores) y 20 matrices**:
  - Reparto de 48 locutores en `voices_roster_v2.json` (`6` Centrales 112, `14` Policía, `8` Bomberos, `8` Sanitarios/SAMUR, `6` Policía Científica/Forense, `6` Grúa), diseñados con `Qwen3-TTS-12Hz-1.7B-VoiceDesign` y sintetizados con `Chatterbox-Multilingual-es-es` (`generate_bank_v2.py`).
  - Motor `EcoDialogueRunner` con bloqueo de voz por rol e incidente (`VoiceCastingLock`), LRU=12, coherencia de fallecido y *barge-in* de `Critical`.
- **Depuración de `EcoVoiceAI` e `InterrogationEngine`**:
  - Lectura de `voice_rules.json` con rotación LRU en español/inglés y aislamiento por caso en `CountEvidence()`.
  - Retirada limpia del servidor web `EcoMDT.Web` (`5fa4009`) para reducir superficie y consumo en favor de sistemas nativos en juego.

---

## [v1.0] — Fundación de la Arquitectura Modular `EcoSystem`

**Hito base:** `040eb9a` (2026-12-27)

### Creación inicial del proyecto
- **Reemplazo del modelo monolítico por arquitectura modular tipo FiveM dentro de GTA V Legacy (`LSPDFR 0.4.9+` + `RAGE Plugin Hook`)**:
  - Separación estricta en **`EcoCore.API`** (contratos e interfaces puras sin dependencias de RAGE/LSPDFR/SQLite), **`EcoCore`** (microkernel .NET Framework 4.8 x64), **`EcoCore.Plugin`** (adaptador host `GameFiber` / RPH / LSPDFR) y **`EcoDevTools`** (`F9` y comandos consola `eco`).
  - Bus de eventos tipado síncrono con prioridades y aislamiento de errores (`IEcoEventBus`).
  - Motor SQLite en modo **WAL**, `foreign_keys=ON`, migraciones versionadas (`eco_schema_migrations`) y copias de seguridad automáticas al cierre (`MaxBackups=5`).
  - Sistema de configuración en caliente (`ConfigService` cada `500 ms` + validación por `ConfigSchema`), perfiles regionales (`us_sa` / `es`) y presupuesto estricto de `2 ms` por `OnTick` por recurso (`ResourceManager`).
  - Suite inicial de pruebas automatizadas en **xUnit** (`tests/EcoCore.Tests`) independiente del juego real.
- **15 recursos iniciales incluidos desde el arranque**:
  `Dispatch`, `PatrolStats`, `EcoExampleCallout`, `EcoRecords`, `EcoRadio`, `EcoTraffic`, `EcoMDT.Web`, `EcoJustice`, `EcoSOP`, `EcoEvidence`, `EcoCam`, `EcoVoiceAI`, `EcoCareer`, `EcoScene` y `EcoCalloutsPack`.
