# SUPER PROMPT PARA CODEX (CHATGPT) — FASE v4: HIPERREALISMO ESPAÑOL, RADIO VIVA, ESCENAS 3D, FLOTA COMPLETA DE ESPAÑA, COMISARÍAS VIVAS Y RENDIMIENTO

**Fecha:** 2026-12-28
**Rutas:**
- Repo `EcoSystem`: `C:\Users\jpsca\Desktop\freebuff\MODS\GTA V\LSPDFR`
- GTA V Legacy (Steam, build `1.0.3889.0`): `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V`
- Plugins live: `<GTA>\plugins\LSPDFR\EcoSystem\`
- Commit base: `58ff193` (árbol limpio, 17 recursos activos, `EcoMDT.Web` eliminado)
- Docs de referencia existentes en el repo:
  - `docs\INFORME_CIERRE_ES.md`
  - `docs\AUDITORIA_VOCES_V3.md`
  - `docs\AUDITORIA_COMISARIAS_ES.md`
  - `docs\CATALOGO_MODS_ESPANA_DESCARGA.md`
  - `docs\AUDITORIA_ECOSYSTEM_CHATGPT.txt` (Sección K)

---

## 0. REGLAS INNEGOCIABLES

1. **EXCLUIDO EXPRESAMENTE:** **NO** implementes micrófono / `Vosk` / STT / hablar el jugador por voz a la central.
2. **NO mates el proceso `v3` si sigue activo:** comprueba primero `PID 10768` / padre `25048` (a las 22:18 iba por `570/1512` WAVs). Espera o trabaja solo en tareas que **no** compitan por GPU/archivos de `audio\voices_es_es_v3\` hasta que termine `1512/1512`.
3. **NO ejecutes `Chatterbox` ni `Qwen3-TTS` en vivo mientras corre GTA V** (RTX 5060 Laptop `8 GB VRAM` + `16 GB RAM single-channel`). Toda voz es **offline → WAVs en `EcoAudioMixer`**.
4. **NO borres ni sobrescribas:** `ecocore.db`, `lspdfr\audio\scanner\`, `ComunicacionTacticaES\Audio\`, `StopThePed\Audio\`, `audio\voices_es_es\` (v1), `audio\voices_es_es_v2\` (v2), `audio\voices_es_es_v3\` (v3 cuando acabe), `CharlaLSAI.dll.disabled`, `ComunicacionTacticaES.dll.disabled`.
5. **DESCARGAS HONESTAS Y SEGURAS:** usa solo mods **gratuitos (`0 €`), legales y compatibles con GTA V Legacy**. **Si una web (`gta5-mods.com`, `lcpdfr.com`, etc.) bloquea con CAPTCHA, Cloudflare Turnstile, anti-bot o login obligatorio, NO intentes saltártelo ni evadirlo:** detén esa descarga concreta, deja listada la página exacta para que el usuario la baje con su navegador a `spanish_mods_inbox\<subcarpeta>\` y continúa instalando automáticamente todo lo que sí esté disponible. **Nunca inventes URLs ni finjas descargas.**
6. **Todo mod de vehículos/mapas/uniformes/sirenas va por `LML`** (NO hay `OpenIV.asi` ni carpeta `mods\`). **NO** edites `update.rpf` base.
7. **NO desactives los packs policiales US (`JedLSPD`, `WecanX`, `rabbitghost`) hasta comprobar que los packs españoles están realmente instalados y válidos en `lml\`.**
8. **NO toques aún el radar de `EcoTraffic`.** NO reintroduzcas `EcoMDT.Web`. NO hagas `git push`. NO cierres GTA V a la fuerza (comprueba `GTA5.exe` cerrado antes de tocar archivos del juego). `EcoCore.API` sin RAGE/LSPDFR/NAudio. SQL 100 % parametrizado.
9. **NO metas en Git:** `.wav`, `.onnx`, `.safetensors`, `.pt`, `.venv_*`, `hf_cache`, `cast_refs`, `.dll`, `.exe`, `.db`, `.log`, `.zip`, `.rar`, `.yft`, `.ytd`, `.rpf`.

---

## 1. FASE 1 — ACTIVAR `v3` Y SUBIR LA RADIO A NIVEL PROFESIONAL (`EcoComms` + `EcoAudioMixer`)

### 1.1. Cierre y activación segura de `v3`
- Comprueba si `PID 10768` / `25048` ya terminó `1512/1512` WAVs (si no, reanuda o deja terminar mientras haces tareas C# que no usen GPU ni toquen `voices_es_es_v3\`).
- Ejecuta `--check-out` sobre `audio\voices_es_es_v3\` (`bad=0`, `48/48` voces, `0` clipping).
- Con `GTA5.exe` cerrado, ejecuta:
  - `.\build\activate_voice_bank_v3.ps1 -DryRun`
  - `.\build\activate_voice_bank_v3.ps1 -Apply`
- Revisa de oído/métricas las 3 semillas muy graves (`disp_m2: 79 Hz`, `pol_z_m3: 90,3 Hz`, `ems_doc_m1: 97,9 Hz`) y las intermedias (`pol_cmd_f1: 161,7 Hz`, `tow_hvy_m2: 173,4 Hz`, `pol_traf_m1: 179,5 Hz`). Si alguna resulta anómala en `pYIN` o en la verificación del usuario, déjala marcada para regenerar sin frenar el resto.

### 1.2. Radio ambiental viva de fondo (`Ambient`, ciudad viva 24/7)
- Añade en `EcoComms` un planificador **`AmbientRadioChatter`** (configurable en `config.json`: `ambientChatterEnabled: true`, `ambientMinSeconds: 45`, `ambientMaxSeconds: 120`, `ambientVolume: 0.42`):
  - Emite cada `45–120 s` (solo de servicio, nunca en menú/pausa, nunca si hay transmisión activa en `Critical`/`Dispatch`) micro-transmisiones de **otras patrullas y servicios** por toda la ciudad (*"Zeta veintiuno en Vinewood, sin novedad"*, *"Bomba tres regresa a parque"*, *"SVB cuatro en traslado al hospital"*, *"Plataforma dos en circunvalación sur"*).
  - Genera un banco dedicado de `~90–120` frases breves y variadas (reutilizando las 48 voces `Chatterbox-es-es`, **0** coletillas repetitivas) en `audio\voices_es_es_v4_extra\` + manifiesto propio (sin tocar `v1`/`v2`/`v3`!).
  - *Ducking* automático instantáneo (`0.2` o corte limpio) si entra cualquier aviso en `Dispatch` o `Critical`.

### 1.3. Datos reales del mundo por *stitching* (calle, matrícula, color, hora, clima)
- Sin ejecutar TTS neuronal en vivo: crea un módulo **`EcoSpeechStitcher`** en `EcoComms` + un mini-banco adicional pregrabado con `Chatterbox-es-es` (en `audio\voices_es_es_v4_extra\stitch\`, 2–4 voces de central + 2 patrulla):
  - **Alfanumérico español:** dígitos `0–9` y letras NATO/españolas (`A–Z`) con entonación limpia para leer **matrículas reales** (`vehicle.LicensePlate`).
  - **Prefijos/colas/conectores:** *"Sala, compruebo matrícula..."*, *"Matrícula..."*, *"...sin requisitorias ni incidentes"*, *"...figura con alerta activa"*, *"...en horario nocturno"*, *"...con calzada mojada"*, *"¿Confirmado?"*.
  - **Zonas reales de GTA V traducidas/mapeadas** (top `40–50` zonas más frecuentes de `GetCurrentZoneName()`/`GetStreetName()` → clips cortos limpios) y **tipos/colores de vehículo** (turismo, furgoneta, todoterreno, moto, camión; negro, blanco, gris, rojo, azul, verde, amarillo).
  - **Crossfade corto (`15–25 ms`) + nivelación RMS idéntica (`-15.2 dBFS`)** en `EcoAudioMixer` para que la costura suene continua y natural (sin clics ni saltos de volumen!).
  - Conecta `EcoSpeechStitcher` a `TrafficStopStartedEvent`, `AlprAlertEvent`, `RadarSpeedLockedEvent` y `PlateQueriedEvent` (con cooldown para no saturar!). Si falta un trozo (ej. zona desconocida), cae limpiamente a la matriz normal de `v3` sin errores.

### 1.4. Acústica real por capas en `EcoAudioMixer` (`SIRDEE/TETRA` + ambiente contextual)
- Amplía `EcoAudioMixer.cs` (manteniendo callback lock-free y `Dispose()` determinista):
  - **Compresión/limitación suave tipo radio digital `SIRDEE/TETRA`** (soft-clipper/limiter ligero en `DspSampleProvider` para evitar picos y dar pegada de emisora real).
  - **Dos tipos de clic PTT:** clic seco/mesa limpia para `radio_room` (sala `091/112`) vs clic más táctil de micro de solapa para calle (`police_vhf`, `fire_vhf`, `ems_vhf`).
  - **`squelch tail` orgánico** (`40–65 ms`, con leve variación aleatoria de longitud y filtro para que no suene siempre idéntico).
  - **Lechos de fondo sutiles opcionales** (generables sintéticamente o desde loops CC0 limpios, **`-28` a `-34 dBFS`** respecto a la voz, configurable por `ambienceBedEnabled: true`):
    - En ruta: rumor de sirena lejana / cabina de patrulla.
    - Lluvia/noche (`Weather`/`Time` si lo expone `ILspdfrWorld`): leve lluvia/tráfico en micro de calle.
    - `police_air` (`Cóndor`): zumbido sutil de rotor.
    - **`telephone_internal` (Forense) y `telephone_commercial` (Grúa):** **CERO** PTT, **CERO** squelch, **CERO** roger-beep!

### 1.5. Limpieza de coletillas y naturalidad humana
- Audita `src\EcoComms\data\dialogues_es_es_v3.json` buscando **coletillas repetidas ≥ 5 veces** (como *"La referencia del aviso queda confirmada."*). Crea una actualización aditiva o `dialogues_es_es_v4_patch.json` con **reemplazos variados** (dudas breves, correcciones *"perdón, carril izquierdo"*, confirmaciones cortas *"copiado"*, *"enterado"*, *"en ello"*, *"voy saliendo"*, tono más seco en turno de noche, **cero `10-codes`**, **100 % tildes españolas**) y solo regenera esos clips en `v4_extra\` (NO regeneres las 1.512 frases enteras!).

---

## 2. FASE 2 — DESCARGA E INSTALACIÓN DE FLOTA Y SERVICIOS 100 % ESPAÑOLES (`LML`, GRATIS)

**Objetivo:** cubrir TODOS los servicios pedidos por el usuario con mods gratuitos compatibles con GTA V Legacy (`1.0.3889.0`) e instalados vía `LML` (`lml\ES_*\` + `lml\mods.xml` + VCFs en `ELS\pack_default\`):

1. **Categorías obligatorias** (parte de `docs\CATALOGO_MODS_ESPANA_DESCARGA.md`, verifica disponibilidad real y que sean gratis/Legacy/sin virus):
   - **Policía Nacional (CNP):** patrullas Zeta (ej. C4 Picasso / Altea XL / Hyundai Kona / otros `gta5-mods.com`), furgón `UPR`/`UIP` (ej. Jumpy/Vito/Sprinter), moto `BMW RT1200 UPR`, helicóptero `EC135 CNP`.
   - **Guardia Civil:** patrullas SC / `USECIC` / `GAR` (ej. Nissan Pathfinder pack, Toyota LandCruiser Prado, Seat León), `ATGC` Tráfico (Opel Insignia, Ford Mondeo, moto `BMW R1200RT` / `Yamaha FJR`), helicóptero `EC-145 GC`.
   - **Policía Local / Municipal / DGT:** Guàrdia Urbana / Policía Municipal Madrid / Policía Local / DGT (ej. Octavia / Mondeo / Prius / Zafira / Vivaro).
   - **Bomberos:** Mercedes-Benz Atego `BUP`, Mercedes-Benz Atego Escala (`AEA`), Land Rover Bomberos.
   - **Ambulancias / Sanitarios:** `SAMUR Madrid` (Sprinter, Cayenne `VIR`, X5), `SUMMA 112` Sprinter UVI Móvil, helicóptero `SUMMA 112`.
   - **Grúas / Asistencia en carretera:** Grúa asistencia Mapfre España (`jhonnyecija` / `Alexbello3` / `F5544` — grúa urbana + plataforma si hay).
   - **Servicios fúnebres / Forense:** busca opciones gratuitas reales en `gta5-mods.com` (coche fúnebre europeo / Mercedes Vito/E-Class fúnebre o librea discreta). Si no existe un mod español específico limpio, documenta el fallback realista (`romero` / `speedo` con configuración neutra) **sin inventar archivos**.
   - **Uniformes `EUP` españoles** (`CNP UPR/UIP/GEO`, `Guardia Civil USECIC/GRS`, `SAMUR`, `Policía Municipal Madrid`) + **Sirenas reales de España `Vama AS-320`** (`baciu007` en `gta5-mods.com` o `maxter paradise` en `lcpdfr.com`) + **Iluminación ligera gratuita `VisualV`** (ajustando `ELS.ini` para reflejos azules europeos realistas de noche, **NO** `QuantV`/`NVE` de pago).
2. **Procedimiento estricto y honesto:**
   - Para cada mod, intenta primero descarga directa pública legítima si existe API/enlace directo abierto y sin barreras. **En cuanto una web devuelva CAPTCHA, Cloudflare, anti-bot, HTTP 403/turnstile o exija sesión**, **detente en ese mod**, registra en `docs\DESCARGAS_MANUALES_PENDIENTES.md` el nombre exacto, carpeta destino `spanish_mods_inbox\<NN_Categoria>\` y URL oficial verificada (o búsqueda exacta si no verificaste URL directa), y pasa al siguiente.
   - **Seguridad de memoria (`8 GB VRAM` / `16 GB RAM single-channel`):** audita el tamaño de cada `.ytd` y `.yft` instalado. **Marca/advierte** si algún `.ytd > 24 MB` (posible stutter/OOM en RAM single-channel) y **no** metas packs `4K` pesados redundantes.
   - Instala vía `build\install_spanish_pack.ps1` (siempre `-DryRun` primero, luego `-Apply -Backup:$true`). Comprueba colisiones de `ELS\pack_default\*.xml` y de IDs en `SirenSettings.log` (`SirenSetting_Limit_Adjuster`).
   - **Sirenas `AS-320`:** NO sobrescribas `resident.rpf` base; si hay `.awc`/`.oac`, documenta/monta vía `LML replace/` con backup y verifica que `SirenSetting` no rompa el audio original.
   - **Configura `config\agencies_es\models.json`** y ejecuta `build\apply_spanish_agencies.ps1 -DryRun` → `-Apply -Backup:$true` con los modelos reales instalados (**fallback automático a vanilla** para cualquier hueco faltante, **cero** modelos fantasma en `agency.xml`, `DefaultRegions.xml`, `CustomRegions.xml`, `SpecialUnits.xml` ni `EcoEmergencyDispatch\config.json`).
   - **Desactivar packs US (`JedLSPD`, `rabbitghost22charger`, `WecanX_*`, `ArteX_LSPD`, `Preston_LSPD_Reflective`, `GL_*`):** hazlo con `-DisableUSPacks` (reversible en `lml\mods.xml`, **sin borrar archivos**) **SOLO** si se han instalado y verificado packs españoles funcionales de Policía Nacional/Guardia Civil/Local (si quedaron pendientes de descarga manual del usuario, NO desactives los US todavía!).

---

## 3. FASE 3 — ESCENAS FÍSICAS 3D + ANIMACIONES DISTINTAS POR SERVICIO + COMISARÍAS VIVAS

### 3.1. Props 3D reales en `EcoScene` (con limpieza estricta)
- Añade al contrato de `ILspdfrBridge` (en `EcoCore.API` sin tipos RAGE) + `LspdfrBridgeImpl.cs`:
  - `SpawnSceneProp(modelName, pos, heading, out handle, out error)`, `DeleteSceneProp(handle)`.
  - Valida siempre `Model.IsInCdImage && Model.IsValid`, `IsValid()`, y ejecuta en hilo principal.
- Props por defecto (usa modelos **vanilla de GTA V** validados en runtime): conos de tráfico (`prop_roadcone02a` / `prop_roadcone01a`), barrera (`prop_barrier_work05`), baliza/bengala luminosa tipo `V-16` (`prop_flare_01` o luz/prop ámbar validado), maletín forense/médico (`prop_ld_case_01` / `prop_med_bag_01` según exista). **Tope estricto global:** `maxSceneProps: 24`. **Limpieza 100 % en `CloseScene()` y `OnUnload()`!**

### 3.2. Comportamiento y animaciones reales por servicio en `EcoEmergencyDispatch`
- Sustituye el "esperar 15 s parado" de las unidades de spawn propio (`Handle > 0`) por tareas diferenciadas vía `ILspdfrBridge` (siempre verificando `IsValid()`, en `GameFiber`/hilo principal, y **sin romper** unidades `UltimateBackup`/`StopThePed` sin handle):
  - **Bomberos (`Fire`):** bajan del camión (`LeaveVehicle`), se aproximan al punto del incidente/fuego, escenario/animación de inspección/extinción (`WORLD_HUMAN_GUARD_STAND` / animación válida o tarea con extintor si procede) durante `workSeconds`, vuelven al vehículo y se retiran.
  - **Sanitarios (`Ems`):** bajan junto al paciente/escena, animación de evaluación/RCP (`CODE_HUMAN_MEDIC_TEND_TO_DEAD` / `CODE_HUMAN_MEDIC_KNEEL`). Si `IsPedDead == true` (o confirmado muerto), **publica automáticamente solicitud `Forensics`** (con guardia de no duplicar!) para encadenar la matriz `death_forensics_lecr` real.
  - **Forense / Funeraria (`Forensics`):** **no** actúa hasta recibir estado `Arrived` tras `Ems`; inspección con portapapeles (`WORLD_HUMAN_CLIPBOARD`), espera el tiempo de diligencia/orden de levantamiento y se retira despacio.
  - **Grúa / Plataforma (`Tow`):** si hay un vehículo objetivo averiado/siniestrado validado y permitido cerca (`targetVehHandle`), se detiene delante/detrás, simula enganche y **engancha/remolca o despacha el vehículo** de forma segura (con verificación de `IsValid()`, distancia y limpieza limpia al terminar o cancelar — **nunca** enganchar el coche del jugador!).

### 3.3. Comisarías vivas (`EcoStations` v3)
- Mantén `quickKey: "F6"`, `Del Perro z = 13.1259`, **quita el BOM UTF-8** de `LIVE stations.json` (verificado presente en `58ff193`!), y confirma en `EcoStations.log` que carga `6 estación(es), tecla F6`.
- Añade **rutinas ambientales acotadas** (`maxAmbientPeds: 6`, `maxAmbientVehicles: 4`, radio streaming `120 m`, limpieza `> 160 m` y en `OnUnload()`) para puntos calibrados: recepción (portapapeles/ordenador), patio/garaje, briefing.
- Encadena el **flujo completo de detenido** en `EcoStations` (por `EventBus` y SQLite parametrizado): `cells` (ingreso en custodia) → `evidence` (cadena de custodia `ev_items`) → `interview` (lanzar `EcoVoiceAI` interrogatorio) → `office` (`EcoCareer` / `PatrolStats` / `EcoJustice`).
- Deja **`Mission Row GaragePosition` (`Z=-200`)** documentado o listo para alternar con comando/script seguro (`build\fix_mrpd_garage.ps1 -Restore` / `-Disable`) para que el usuario lo pruebe tras mirar la rampa del MLO SLB2k11.

---

## 4. FASE 4 — ESTABILIDAD Y RENDIMIENTO (OBJETIVO: `0–2` AVISOS `> 2 ms` Y `0` CRASHES DE PLUGIN)

1. **Optimizar `OnTick` en los 3 recursos más pesados medidos en tus logs reales:**
   - **`EcoTraffic`** (hoy `47–48` avisos `> 2 ms`, hasta `6.3 ms`): espaciar escaneos `GetNearbyVehicles`, cachear consultas SQLite de matrículas (LRU/TTL en memoria, **no** consultar SQLite cada tick ni por el mismo vehículo repetidamente!), limitar análisis a `N` vehículos por ciclo (`time-slicing`).
   - **`EcoCam`** (hoy `10–12` avisos `> 2 ms`, hasta `12.5 ms`): sacar escrituras SQLite / rotaciones de buffer fuera de `OnTick` (cola + flush cada varios segundos o en batch transaccional).
   - **`EcoRadio`** (hoy `3` avisos `> 2 ms`, `2.2–2.7 ms` al emitir evento): no realizar I/O ni resolución pesada síncrona en `OnTick` al pulsar `F7`.
2. **Aislar el crash nativo `0xc0000005` (`2026-12-27 22:24`):**
   - Añade en `docs\ESTABILIDAD_Y_RENDIMIENTO.md` un plan A/B reversible para probar sin `AmbientAICallouts` (ya dio `InvalidHandleableException`) y sin `RealisticGoreV Revamp 2.0` (si el usuario autoriza o mediante script con `-DryRun`/`-Apply` y backup `.disabled`, **no** los borres!).
   - Verifica `HeapAdjuster.asi`, `PackfileLimitAdjuster.asi`, `SirenSetting_Limit_Adjuster.asi`, `GameConfig_3889` en `logs` actuales.
   - Comprueba si `EcoCalloutsPack` reintenta registrar sus 4 callouts tras `on duty` (el log mostró que fallaron `0,7 s` antes de `on duty`); si no reintenta en `OnTick`, **corrígelo** exactamente igual que `EcoExampleCallout`.
3. **Budget guard en `EcoComms` / `EcoScene` / `EcoEmergencyDispatch`:** asegura que ningún `OnTick` nuevo (chatter ambiental, stitcher, props, animaciones, `EcoStations`) supere `2 ms` (mide con `Stopwatch` y haz *time-slicing* de 1 entidad/prop por tick).
4. **Higiene de memoria:** sin `.ytd` gigantes nuevos innecesarios, `IsValid()` antes de cada nativo RAGE, y limpieza total de props/peds/blips/vehículos propios en `OnUnload()`.

---

## 5. FASE 5 — TESTS, COMPILACIÓN, COMMIT Y DESPLIEGUE SEGURO

1. **Tests xUnit nuevos** (`tests\EcoCore.Tests\PhaseV4Tests.cs`):
   - `AmbientRadioChatter` (respeta intervalo, pausa, y *ducking*/corte si hay `Critical`/`Dispatch`).
   - `EcoSpeechStitcher` (secuencia de matrícula real letra a letra/dígito, zona conocida vs fallback limpio sin errores, crossfade/RMS).
   - `EcoAudioMixer` / `IEcoAudioBridge` fake (clic solapa vs mesa limpia, *squelch* solo en VHF, **0** PTT/squelch en forense/grúa, `ambienceBed` respetado).
   - `EcoScene` props (tope `24`, limpieza en `CloseScene` y `OnUnload`).
   - `EcoEmergencyDispatch` animaciones/encadenamiento `Ems (dead) -> Forensics` sin duplicados + `Tow` nunca engancha el vehículo del jugador.
   - `EcoCalloutsPack` reintento tras `on duty`.
   - `EcoTraffic` caché de matrículas y `EcoCam` batching (sin SQLite cada tick).
   - Validación de `dialogues_es_es_v4_patch.json` (`0` faltas de tilde, `0` códigos `10-`, `0` duplicados).
2. **Compila `EcoSystem.sln` Debug y Release (`0` errores / `0` avisos)** y ejecuta **todos** los tests xUnit en Debug y Release.
3. **Parsers PowerShell OK** en todos los `.ps1` de `build\`.
4. **Verifica `git status` / `git ls-files`** (cero binarios/WAV/modelos/zips/venvs) y haz **commits limpios** sobre `58ff193`.
5. **Despliegue seguro (solo si `GTA5.exe` cerrado):** `build\deploy.ps1 -Backup:$true`, comprueba `ecocore.db` intacto, `CharlaLSAI.dll.disabled` y `ComunicacionTacticaES.dll.disabled` intactos, `EcoStations` en `F6` sin BOM, `EcoComms` apuntando a `v3` (+ `v4_extra`).

---

## 6. INFORME FINAL EXIGIDO

1. Tabla de estado por fase (`1..5`, ✅/⚠️/❌) con `archivo:línea`.
2. Estado exacto de **`v3`** (`--check-out`, `1512/1512`, `48/48`) y del banco **`v4_extra`** (`ambient` + `stitch` + coletillas corregidas).
3. **Tabla de mods españoles:** cuáles se **descargaron e instalaron realmente** vía LML, cuáles quedaron bloqueados por CAPTCHA/login (en `docs\DESCARGAS_MANUALES_PENDIENTES.md` con enlace/búsqueda exacta), avisos de `.ytd > 24 MB`, estado de `agency.es.xml`/`ELS`/`SirenSettings.log` y si se desactivaron o no los packs US.
4. Resultados de optimización (`EcoTraffic`, `EcoCam`, `EcoRadio`, `EcoCalloutsPack`), props/animaciones/comisarías v3.
5. Salida resumida real de Debug, Release, xUnit Debug/Release, parsers PS, hashes de commits Git, rutas de backups y **rollbacks de 1 línea**.
6. Checklist corto de validación en GTA V (incluido escuchar *chatter* ambiental, probar *stitching* parando un coche real, ver props `V-16`/conos/cinta, ver bomberos/SVA/forense/grúa actuando distintos y comprobar `ecocore.log` con `0–2` avisos `> 2 ms`).


---

## 7. ADENDA CRÍTICA — HALLAZGOS NUEVOS DE COMISARÍAS (`22:29`, VERIFICADOS EN `RagePluginHook.log` / `ScriptHookVDotNet.log` / `vfs.log`)

El usuario confirmó que **"las comisarías no han cambiado nada de nada"** y pidió investigar a fondo que **aparezcan y funcionen DE VERDAD por dentro**. Esta inspección descubrió **5 causas raíz exactas** que **DEBES** corregir en la **Fase 3.3**:

### 7.1. Causas raíz exactas confirmadas en disco
1. **`EnableAllinteriors.Class1` CRASHEA al arrancar (`ScriptHookVDotNet.log:21:56:53`):**
   - `System.IO.FileNotFoundException: No se puede cargar el archivo o ensamblado 'iFruitAddon2, Version=2.1.0.0...'`
   - Además `scripts\EnableAllInteriors.ini:139-140` tiene **`PALETOBAYSHERIFFSTATIONBLOCKER = True`** y **`SANDYSHORESSHERIFFSTATIONBLOCKER = True`**, lo cual puede bloquear/colisionar con **`PaletoSheriff_MLO` (matus77)** si `Class1` llegara a cargar!
   - **Acción:** audita si `iFruitAddon2.dll` está en `scripts\iFruitAddon2\` (subcarpeta no cargada por SHVDN3) o ausente. Resuélvelo limpiamente (o desactiva `EnableAllinteriors.dll` -> `.disabled` con backup si los MLOs ya cargan solos + nuestro `OnLoad` de `MP Maps` / desbloqueo de puertas; y si se mantiene, pon `PALETOBAYSHERIFFSTATIONBLOCKER = False` y `SANDYSHORESSHERIFFSTATIONBLOCKER = False` con backup).
2. **`EcoStations v2` apiló los `8` puntos en la MISMA coordenada exterior y no tiene `staffPosition`:**
   - En `LIVE EcoStations\data\stations.json`, los 8 puntos de Mission Row (`duty`, `locker`, `garage`, `evidence`, `interview`, `cells`, `ops`, `office`) están **todos** en `460.3052, -990.7862, 30.68962`!
   - **No hay `staffPosition` en ninguna estación** → **`CreateStationStaff` jamás se ejecutó (0 NPCs)**.
   - En `EcoStationsResource.cs:238`, pulsar `F6` solo imprime `[EcoStations] Servicio actualizado.` (visto a las `22:00:02` y `22:00:13` en `RagePluginHook.log:1159, 1173`, provocando además pico de **`8.187 ms`** en `OnTick`!). **No** cambia duty real en LSPDFR, **no** abre menú ni vestuario ni garaje ni pruebas ni interrogatorio ni celdas.
   - Además `EcoStations v2` quitó el log `"EcoStations ready"` en `OnLoad()`, así que `EcoStations.log` parecía congelado en `20:31:53` (`F7`, 3 estaciones). **Restaura el log de arranque** (`estaciones`, `tecla`, `blips`, `staff`, `locale`, `BOM OK`).
3. **Diferencia `MountName` vs ruta interna en `MissionRowPD_MLO` y `PaletoSheriff_MLO` (`vfs.log`):**
   - `DelPerroPD_MLO/install.xml` → `EcoDelPerroPD`, y en `vfs.log:13973, 16977` **sí** aparece `Loading extra DLC addonDLC:/delperropd_mlo/content/`.
   - `MissionRowPD_MLO/install.xml` pone `<MountName>EcoMissionRowPD</MountName>` mientras el `dlc.rpf` interno abre **`dlc_MRPD:/x64/replacement.rpf`** (`vfs.log:22825-22826`, con `WARN Invalid file mrpd_361394825_cache_y.dat`). **No** aparece en `Loading extra DLC` al recargar (`21:56:11`).
   - `PaletoSheriff_MLO/install.xml` pone `<MountName>EcoPaletoSheriff</MountName>` mientras el `dlc.rpf` interno abre **`dlc_paletopd:/x64/levels/gta5/paletopd/paletopd.rpf`** (`vfs.log:22370, 22382-22383`, con `WARN Invalid file paletopd_2072559191_cache_y.dat`).
   - **Acción:** lee `setup2.xml` y `content.xml` internos de los 3 `dlc.rpf` (con herramienta/script de solo lectura o inspección LML) y comprueba si el `MountName` de `install.xml` debe coincidir con `MRPD` / `paletopd` (o si falta alguna entrada de `ytyp`/mapa/fix SP). **Backup obligatorio antes de tocar `install.xml` o `mods.xml`!** Verifica también que no se dupliquen interiores vanilla (`PoliceStationInterior #1` cargó en `RagePluginHook.log:1029-1035`).
4. **`lspdfr\data\stations.xml:17` mantiene el garaje de Mission Row enterrado a `Z = -200`:**
   - `<!-- SAPF: garage disabled --><GaragePosition>434.0721f, -1014.013f, -200f; 90f</GaragePosition>` (original: `28.7524f`). Añade script seguro `build\fix_mrpd_garage.ps1 -Restore` / `-Disable` con backup.
5. **Puertas cerradas y falta de interfaz real dentro de la comisaría:**
   - Las puertas de los MLOs (`SLB2k11`, `WolfCustoms`, `matus77`) suelen quedarse bloqueadas en Single Player si no se desbloquean por código nativo o por `OpenClosedDoors`.

### 7.2. Requisitos obligatorios para que las comisarías **APAREZCAN Y FUNCIONEN DE VERDAD POR DENTRO**
1. **Desbloqueador nativo de puertas de comisaría** en `EcoCore.Plugin` (`LspdfrBridgeImpl.cs`, usando natives verificadas de RAGE `Function.Call` sobre `DOOR_SYSTEM_SET_DOOR_STATE` / `SET_STATE_OF_CLOSEST_DOOR_OF_TYPE`, **solo** cuando el jugador esté a `< 80 m` de la comisaría, con `try/catch` y registro limpio; **nunca** tocar puertas ajenas del mapa). Verificar primero los hashes de puerta o `isLocked` reales de los 3 MLOs (`SLB2k11`, `WolfCustoms`, `matus77`) y dejarlos declarativos en `stations.json` (`"doors": [...]`).
2. **Coordenadas INTERIORES REALES y distintas por sala** (NO los 8 puntos apilados en la misma coordenada!):
   - Busca/documenta coordenadas reales de cada sala para **Mission Row PD (SLB2k11)**, **Del Perro PD (WolfCustoms)** y **Paleto Bay Sheriff (matus77)** — marcando honestamente cuáles están extraídas del MLO / `ymap` y cuáles requieren ajuste fino in-game con `eco stations calibrate <stationId> <pointType>` (con persistencia inmediata, backup, y **sin BOM UTF-8**!).
   - Coloca marcadores 3D visibles y discretos **distintos por sala** (solo a `< 25 m`) + un comando de ayuda **`eco stations tp <stationId> <pointType>`** (opcional de solo depuración/calibración, apagable por config) para que el usuario pueda verificar en 10 segundos si cada MLO carga bien por dentro!
3. **Menús interactivos reales con `RAGENativeUI`** (ya referenciado en `EcoDevTools` — cero dependencias externas nuevas!) al pulsar **`F6`** en cada sala de la comisaría:
   - **`duty` (Recepción / Entrada):** alterna duty real en LSPDFR (verifica antes la firma exacta en `LSPD First Response.dll`, p. ej. `Functions.SetPlayerOnDuty` si existe — **no inventes firmas!**), inicia/termina turno en `EcoCareer`, y muestra el briefing en pantalla.
   - **`locker` (Vestuario / Armería):** menú con restaurar chaleco/salud, equipar dotación reglamentaria (porra, táser, linterna, pistola, escopeta/fusil según rango `EcoCareer`) y acceso rápido/guía a `EUPMenu`.
   - **`garage` (Garaje):** menú `RAGENativeUI` con todos los vehículos válidos (`IsModelAvailable`: españoles instalados + fallback vanilla) → spawnea limpio en `spawnPosition`, elimina el anterior, y permite opción de entrar directamente al volante.
   - **`evidence` (Sala de pruebas):** lista `ev_items` (`collected` / `queued_lab` / `analyzed`) → botón para enviar a laboratorio (`EcoEvidence`) desde la propia sala!
   - **`cells` (Calabozos / Custodia):** lista `justice_cases` pendientes → botón para **ingresar en custodia** (escribe `station_custody_log` y actualiza estado vía `EventBus`).
   - **`interview` (Sala de interrogatorio):** menú interactivo para hacer preguntas al detenido (`EcoVoiceAI`, fases `0 → 3`) sin necesidad de escribir comandos en `F4`!
   - **`ops` (Sala de mando / Briefing):** lista incidentes activos de `EcoEmergencyDispatch` → botones para despachar `fire` / `ems` / `tow` / `forensics`, cancelar incidente o lanzar un ejercicio multi-agencia (`EcoComms`).
   - **`office` (Despacho / Carrera):** muestra rango, horas, fatiga, multas, arrestos (`EcoCareer` + `PatrolStats`) y BOLOs/órdenes activas (`EcoRecords`).
4. **Vida interior real (`ambientStaff` + `ambientVehicles`):**
   - Añade `staffPositions` reales (recepción sentado/portapapeles, guardia cerca de calabozos, 1–2 agentes en sala de briefing, 1 en patio/garaje; tope global `6 peds` + `4 veh` estacionados dentro/fuera de la comisaría, radio streaming `120 m`, limpieza `> 160 m` y en `OnUnload()`).
   - Comprueba `EcoStations.OnTick < 2 ms` (elimina el pico de `8.187 ms` al pulsar `F6` sacando consultas SQLite pesadas/creación de entidades a acciones bajo demanda y con caché).
5. **Restaura `EcoStations` startup log** (`EcoStations.log`: `ready`, versión `3.0.0`, `6 estaciones`, `tecla F6`, `BOM OK`, `blips`, `staff`, `locale`).
6. **Añade tests xUnit** para: sin puntos duplicados en una misma coordenada (`mission-row`, `del-perro`, `paleto`), `stations.json` sin BOM UTF-8, `staffPositions` poblados (`>= 1` por estación con MLO), flujo `cells → evidence → interview → office`, y limpieza total de blips/peds/vehículos/puertas en `OnUnload()`.
7. **Checklist visual específico para el usuario en GTA V:**
   - Abrir `Mission Row PD`, `Del Perro PD` y `Paleto Bay Sheriff`, confirmar que los interiores cargan, que las puertas se abren solas, que el personal está en recepción/patio, y que `F6` abre el menú `RAGENativeUI` funcional de cada sala (si alguna puerta/sala requiere ajuste, anotar su coord con `eco stations calibrate`).
