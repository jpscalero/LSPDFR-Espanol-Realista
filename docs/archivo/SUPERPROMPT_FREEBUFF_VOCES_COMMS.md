# SUPER PROMPT MAESTRO PARA FREEBUFF — MEJORA TOTAL, CORRECCIÓN, MULTIVOZ Y SERVICIOS DE EMERGENCIA (ECOSYSTEM + GTA V LEGACY / LSPDFR)

## 0. CONTEXTO, OBJETIVO Y REGLA DE ORO (NO ROMPER LO QUE YA FUNCIONA)
Acabamos de realizar una auditoría forense PCM/MD5 real sobre GTA V Legacy (`1.0.3889.0`) y `EcoSystem`.
- **LOS AUDIOS ESPAÑOLES ACTUALES SON BUENOS Y ESTÁN 100 % DOBLADOS.**
  - `lspdfr\audio\scanner\` (`3.291` WAVs, `71.2 min`): `0` líneas de voz en inglés (solo `gp_silence.wav` idéntico byte a byte al original), `0` corruptos, `0` clipping.
  - `plugins\LSPDFR\ComunicacionTacticaES\Audio\` (`282` WAVs, `15.1 min`): `100 %` en `24000 Hz / 16-bit / mono`, `0` corruptos, `0` clipping, `0` duplicados, spread RMS `1.3 dB` (`-15.9` a `-14.6 dBFS`, mediana `-15.2 dBFS`), silencio inicial `≤15 ms` y final `≤22 ms`.
  - `plugins\LSPDFR\StopThePed\Audio\` (`45` WAVs, `32 kHz mono`): `0` líneas de voz en inglés (solo `stp_radio_click.wav` idéntico).
- **PROHIBIDO borrar, sobrescribir o re-doblar desde cero estos packs existentes.** Todo cambio sobre audio existente será **aditivo, con backup previo íntegro y rollback probado**.
- **Rutas reales:**
  - Juego: `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V`
  - Repo EcoSystem: `C:\Users\jpsca\Desktop\freebuff\MODS\GTA V\LSPDFR`
  - Fuente CharlaLSAI: `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\_CharlaLSAI_src`
- **Hardware real del equipo:**
  - CPU: `AMD Ryzen AI 7 350` (8 núcleos / 16 hilos)
  - GPU: `NVIDIA GeForce RTX 5060 Laptop GPU` (`8151 MiB` VRAM, driver `610.91`)
  - RAM: **`1×16 GB DDR5-5600 single-channel` (`15.02 GB` útiles)**
  - Disco libre en `C:\`: `140.9 GB`
  - Consecuencia técnica: **NO** ejecutes LLMs pesados ni TTS GPU simultáneamente con GTA V. Usa **bancos WAV pre-generados offline + `Piper es_ES` en CPU (con caché SHA-256) / fallback WinRT OneCore**.
- **Compiladores obligatorios:**
  - `EcoSystem`: `.NET Framework 4.8`, `C# 7.3`, `x64`. Preserva `EcoCore.API` libre de dependencias de RAGE/LSPDFR.
  - `CharlaLSAI`: `csc.exe` de `.NET Framework 4.8` → **C# 5 estricto** (prohibido `$""`, `?.`, `nameof`, tuplas, `out var`, expression-bodied members).
- **Protocolo y realismo:** Conserva el funcionamiento actual en español sin romperlo y añade soporte limpio configurable entre:
  - Modo actual (`us_sa` con radio española y códigos ya usados en `ComunicacionTacticaES`), y
  - Modo España realista (`es_es`: sin códigos 10 forzados, usando *"Recibido"*, *"Libre"*, *"En camino"*, *"En el lugar"*, *"Controlado"*, *"Apoyo urgente"*, `112`/`091`/`062`/`092`, `Art. 520 LECrim`, `Zeta-`, `Bomba-`, `SVA-`, `Grúa-`, `Funeraria-`).
- **Exclusiones absolutas:**
  - NO `edge-tts` (ToS zona gris de Microsoft).
  - NO `XTTS-v2` (licencia CPML no comercial).
  - NO `Kokoro-82M` para `es-ES` (`ef_dora`/`em_alex` tienden a acento LATAM).
  - NO `DriveV`, NO `QuantV`, NO mods de pago ni Patreon early access.
  - NO inventar IDs de voces ni APIs de `StopThePed`/`UltimateBackup`/`WinRT`/`ELS V2` (verifica por reflexión o ficha oficial antes de usar).
  - NO `git push`, NO cerrar GTA V a la fuerza, NO tocar partidas guardadas ni borrar `ecocore.db-wal`.

---

## 1. HALLAZGOS EXACTOS A CORREGIR (VERIFICADOS CON EVIDENCIA)
1. **Git baseline pendiente:** `EcoSystem` tiene `.git` inicializado pero **0 commits** (`master` vacío).
2. **`lspdfr\audio\scanner\` (`3.291` WAVs):**
   - `9` frecuencias mezcladas (`11025`, `16000`, `18000`, `22050`, `24000`, `32000`, `44100`, `48000`, y **`41` WAVs a `192000 Hz` en `ChillLSCalloutsAudio`**) + **`136` archivos estéreo** mezclados con `3.155` mono.
   - Dispersión RMS de `16.9 dB` (`-27.8` a `-10.9 dBFS`, mediana `-15.2 dBFS`).
   - `2` pares duplicados MD5 en `UnitedCallouts Audio` (mod inactivo) y `420` WAVs residuales de mods inactivos (`PolicingRedefinedAudio`: `156`, `GrammarPolice Audio`: `243`, `UnitedCallouts Audio`: `21`). **NO borrarlos.**
   - `4` silencios intencionales (`_NO_SOUND_.wav`, `DD_PAUSE.wav`, `GP_DELAY_1S.wav`, `GP_SILENCE.wav`) → respetar.
3. **`UltimateBackup\Audio\PANIC_BUTTON.wav`:** `-18.7 dBFS` RMS (**`3.5 dB` más bajo** que el resto) y `231 ms` de silencio inicial. (En `StopThePed\Audio\STP_RADIO_CLICK.wav` hay `295 ms` de silencio inicial — verificar si es intencional antes de tocar.)
4. **`LSPDFR Partners Audio\`:** `66` WAVs (`16 kHz mono`, `4.2 min`) huérfanos; no borrar sin backup.
5. **`ComunicacionTacticaES` v0.4.0 (sin código fuente en disco):**
   - **NO desactivar ni borrar** mientras el nuevo sistema no alcance paridad probada en juego.
   - Vacíos de cobertura / baja variedad para sesiones largas: **`0` audios de grúa/asistencia**, **`0` de funeraria/levantamiento** (solo `EMS_DOA_01`), `WEATHER` (`1`), `DIRECTION` (`1`), `PUR_SPD_*` (`1` c/u), `PUR_BAILOUT_UNIT` (`1`), `TS_APPROACH_PARTNER` (`2`), `TS_CLEAR_UNIT` (`2`), `PED` (`3`), `ARR` (`4`), `GUN` (`5`), `SHIFT` (`5`), `EMS` (`11`), `FIRE` (`11`), `CALLOUT` (`12`).
   - Indicativo desalineado: `1-Lincoln-18` en `ComunicacionTacticaES.ini` vs `1-ADAM-12` en `EcoRadio`.
6. **`CharlaLSAI 2.0` (`_CharlaLSAI_src\`, `scripts\CharlaLSAI.dll.disabled`):**
   - `CharlaSpeech.cs` usa SAPI5, que en este PC **solo expone `Microsoft Helena Desktop` (mujer)** → todos los NPCs masculinos hablan con voz femenina alterada por pitch. **Windows SÍ tiene `Microsoft Laura` (F) y `Microsoft Pablo` (M) (`es-ES`) en WinRT OneCore** (`HKLM:\SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens`).
   - `CharlaVosk.cs:354`: AGC sube la ganancia hasta `5×` cuando `peak > 700` (amplifica ruido de micro). Revisar también concurrencia `Stop()/Dispose()` (R7) y bloqueo de tick hasta `2.5 s` (R2).
   - `TalkKey=F7` colisiona con `EcoRadio`, `EcoStations` y futuro `ELS V2`.
   - `System.Speech.SpeakAsync` suena fuera de cualquier mixer `NAudio`.
7. **`EcoVoiceAI` (bugs confirmados):**
   - `src\EcoVoiceAI\OfflineRuleProvider.cs:183`: la sobrecarga estática `BuildSuspectResponse(..., priorCount)` **ignora `_suspectResponses` de `data\voice_rules.json`** y usa `BuildFallback` (`1` frase hardcoded por fase).
   - `src\EcoVoiceAI\InterrogationEngine.cs:67`: `CountEvidence()` cae en `SELECT COUNT(*) FROM ev_items` **global** cuando no encuentra el caso → culpa a un inocente con pruebas ajenas.
   - `SilentSpeechToTextProvider` y `SilentTextToSpeechProvider` son stubs mudos.
8. **`EcoRadio` + `EcoStations`:**
   - `plugins\LSPDFR\EcoSystem\audio\` **no existe** → `EcoRadio` es completamente mudo.
   - `src\EcoCore.Plugin\LspdfrBridgeImpl.cs:223` usa `System.Media.SoundPlayer.PlaySync()` en `ThreadPool` (riesgo de solape y sin DSP/ducking).
   - `src\EcoStations\EcoStationsResource.cs:45` y `EcoRadio` **usan ambos `F7`**; además `PollKeys()` **solo sondea `F1–F12`** (sin modificadores).
9. **`EcoScene` (`src\EcoScene\data\scene.json`):**
   - `tow` y `forensics` están mapeados a `EcoBackupUnitType.LocalUnit` (¡envían un coche patrulla en vez de grúa o funeraria!).
   - Los `props` (`tape`, `cone`, `flare`) son solo flags en SQLite, no entidades físicas.
10. **APIs reales detectadas en los DLLs instalados (verificar firmas exactas por reflexión antes de invocar):**
    - `StopThePed.dll 4.9.5.4`: `callTowService`, `callCoroner`, `callAmbulancePickupEvent`, `callAnimalControl`, `callInsuranceService`, `callPoliceTransport`, `getAmbulanceUnit`, `getCoronerUnit`, `getPoliceTransportUnit`, `isPedAlcoholOverLimit`, `isPedStopped`, `isPedUnderDrugsInfluence`, `pedArrested`, `requestDispatchVehiclePlateCheck`.
    - `UltimateBackup.dll 1.8.7.1`: `callAmbulance`, `callFireDepartment`, `callFelonyStopBackup`, `callGroupBackup`, `callPanicButtonBackup`, `callPursuitBackup`, `callRoadBlockBackup`, `callSpikeStripsBackup`, `callTrafficStopBackup`, `getFireTruckUnit`, `getAmbulanceUnit`, `getCoronerUnit`, `isUltimateBackupCop`.

---

## 2. FLUJO DE TRABAJO OBLIGATORIO (FASES 0 → 7)
En cada fase muestra: **archivos tocados → backup creado → cambios exactos (`archivo:línea`) → compilación → tests → qué falta probar dentro de GTA V**.
NO descargues herramientas externas (`piper`/`ffmpeg`), NO ejecutes acciones destructivas ni despliegues sobre GTA V real sin pedir confirmación antes.

### FASE 0 — Git Baseline + Verificación Real de Firmas (Sin tocar GTA V)
1. En `EcoSystem`: crea el commit inicial baseline en Git verificando que `.gitignore` excluye `bin/`, `obj/`, `packages/`, `plugins/`, `*.db*` y `logs/`.
2. Ejecuta inspección de solo lectura para confirmar las **firmas exactas** de:
   - `StopThePed.API.Functions` y `UltimateBackup.API.Functions`.
   - Acceso real a voces WinRT OneCore (`Windows.Media.SpeechSynthesis.SpeechSynthesizer` con `Helena`, `Laura`, `Pablo`) desde `.NET Framework 4.8`.
   - Modelos de vehículo válidos en el juego (`ambulance`, `firetruk`, `towtruck`, `towtruck2`, `flatbed`, `romero`, `speedo`).
   - Ficha/género oficial de `es-ES-ArnauNeural`, `es-ES-DarioNeural` y `es_ES-mls_9972-low`.
3. **Detente tras FASE 0** para presentar el resultado, confirmar backend de generación de voces (`azure` vs `chatterbox` vs `piper`) y pedir permiso antes de descargar `piper`/`ffmpeg` o usar `AZURE_SPEECH_KEY`.

### FASE 1 — Optimización Técnica de Audios Existentes (Backup íntegro obligatorio)
1. Crea backup íntegro en `_backup_audio_master_pre_opt_<yyyyMMdd>\` antes de modificar ningún archivo.
2. **`lspdfr\audio\scanner\`:** Re-muestrea **solo los outliers** (`>48000 Hz` — en especial los **41 WAVs a `192000 Hz` de `ChillLSCalloutsAudio`**, `<16000 Hz` o estéreo innecesario) a **`24000 Hz / 16-bit / mono`** con filtro anti-aliasing (`ffmpeg` o `scipy`), sin alterar timbre ni texto de los WAVs ya válidos.
   - Normaliza **solo outliers extremos** de volumen (fuera de `[-17.5, -13.5] dBFS`) hacia `-15.2 dBFS` RMS con limitador de pico a `-1.0 dBFS`.
   - Preserva intactos los `4` archivos de silencio intencional y `stp_radio_click.wav`.
3. **`UltimateBackup\Audio\PANIC_BUTTON.wav`:** Normaliza a `-15.2 dBFS` RMS y recorta silencio inicial excesivo (`231 ms` → `~15–25 ms`).
4. Verifica después con script Python PCM que: `0` corruptos, `0` clipping, `0` WAVs `>48 kHz`, spread RMS reducido, y entrega tabla comparativa **antes/después**.

### FASE 2 — Fixes Críticos en `EcoSystem` (`EcoVoiceAI`, `EcoRadio`, `EcoStations`, `PollKeys`)
1. **`src\EcoVoiceAI\OfflineRuleProvider.cs`:** Corrige `BuildSuspectResponse` para que **SÍ lea `_suspectResponses`** de `data\voice_rules.json` (con selección variada/LRU). Amplía `voice_rules.json` a **mínimo 8 variantes naturales por fase** (`denial`, `excuse`, `contradiction`, `confession`) en español de España, más alias sin exigir códigos 10 (`libre`, `en camino`, `en el lugar`, `controlado`, `apoyo urgente`, `detenido`).
2. **`src\EcoVoiceAI\InterrogationEngine.cs`:** Elimina el fallback global `SELECT COUNT(*) FROM ev_items` en `CountEvidence()`. Sin evidencias vinculadas al `case_number` o `defendant`, devuelve `0`. Añade test xUnit.
3. **`src\EcoCore.API\LspdfrBridge.cs` + `src\EcoCore.Plugin\LspdfrBridgeImpl.cs`:**
   - Amplía `EcoKey` / `PollKeys()` para soportar **teclas completas + modificadores (`Ctrl`/`Shift`/`Alt`)** sin romper compatibilidad.
   - Prepara la sustitución de `System.Media.SoundPlayer` por `EcoAudioMixer` (Fase 3).
   - Permite unificar el indicativo de unidad con el usuario (ej. `1-Lincoln-18` o indicativo español según perfil).
4. **Colisión `F7`:** Mueve `EcoStations.quickKey` fuera de `F7` (a una tecla verificada libre en la matriz de teclas). Mantiene `EcoRadio` configurable.
5. **Perfil `config\profiles\es_es.json` (aditivo, sin borrar `es.json` ni `us_sa.json`):** protocolo español real (`112`, `091`, `062`, `092`, `Art. 520 LECrim`, `Zeta-`, `Bomba-`, `SVA-`, `Grúa-`, `Funeraria-`, frases sin códigos 10). Mantén `us_sa` y `es` operativos y con tests.

### FASE 3 — `EcoAudioMixer` Único (`NAudio`) + Audio Real para `EcoRadio`
1. Crea `EcoAudioMixer` (sobre `NAudio 2.2.1`, ya presente en GTA V):
   - **1 solo `WaveOutEvent` / `WasapiOut`** con `MixingSampleProvider`.
   - **4 buses con prioridad y *sidechain ducking*:** `Critical` (pánico/disparos/emergencia) > `Dispatch` (central/servicios reales) > `Scene3D` (sanitarios/bomberos/NPCs en escena con atenuación y paneo estéreo según distancia/ángulo de cámara) > `Ambient` (charla de patrulla).
   - **TTL por transmisión** (descarta avisos caducados), **cola anti-solape**, **pausa/silencio automático** en `Game.IsPaused` o PTT activo.
   - **DSP seleccionable por servicio** (ver Fase 4.3).
2. **Assets de `EcoRadio` (`plugins\LSPDFR\EcoSystem\audio\`):** Crea cues discretos (`radio_duty_on`, `radio_duty_off`, `radio_available`, `radio_busy`, `radio_enroute`, `radio_onscene`, `radio_clear`, `radio_panic`) en `24 kHz / 16-bit / mono`.
3. **Convivencia con `ComunicacionTacticaES`:** Incluye flag `AvoidOverlap` para no duplicar transmisiones mientras `ComunicacionTacticaES.dll` siga activa.

### FASE 4 — REPARTO MULTIVOZ AMPLIADO (`es-ES`, 18–20 ROLES) + GENERADOR OFFLINE + MOTOR HÍBRIDO (`Piper` + `OneCore`)
**Objetivo:** Que **cada servicio y cada rol** (policías, bomberos, ambulancias, forense/funeraria y grúas) tenga varias voces españolas claramente diferenciadas en timbre, género, edad, ritmo y filtro DSP, **SIN borrar ni sobrescribir** los WAVs existentes de `lspdfr\audio\scanner\` ni los 282 de `ComunicacionTacticaES\Audio\`.

#### 4.1. Catálogo mínimo de voces (`voices_roster.json`)
- **Policías (mínimo 7–8 voces distintas):** 2 operadores de central (F+M), 2 patrullas (M+F), 1 tráfico/motor (M), 1 mando/sargento (M), 1–2 apoyo táctico/aéreo (F+M).
- **Bomberos (mínimo 3 voces distintas):** central bomberos (F), jefe/mando de guardia (`Bomba-07`, M), dotación/rescate/excarcelación (M).
- **Ambulancias / Sanitarios (mínimo 4 voces distintas):** central sanitaria 112 (F), médico SVA (F), TES/SVB 1 (M), TES/SVB 2 (F).
- **Forense / Funeraria (mínimo 2–3 voces distintas, tono sobrio y pausado):** médico forense/juzgado de guardia (M), equipo de levantamiento/coche fúnebre (F) y, en backend de clonación offline, 1 voz adicional de operador funerario (M).
- **Grúas / Asistencia en carretera (mínimo 3 voces distintas, estilo cercano/práctico):** central de asistencia (F), operador grúa urbana (M), grúa pesada/plataforma/asistencia en carretera (M).
- **Regla anti-monotonía:** Ningún servicio con `≥2` unidades puede asignar el mismo `speaker_id` a dos unidades simultáneas dentro del mismo incidente.
- **Regla de coherencia de género:** Ningún personaje masculino usará una voz femenina (ni en radio ni en `CharlaLSAI`).

#### 4.2. IDs reales verificados y backends (`tools\voice_gen\`)
Generador reproducible que produce WAVs **`24000 Hz / 16-bit / mono`**, normalizados a `-15.2 dBFS` RMS (pico `≤ -1.0 dBFS`), silencio inicial `≤15 ms` / final `≤22 ms`, y genera `voices_manifest.json` (`SHA-256`, `speaker_id`, `service`, `role`, `urgency`, `duration_ms`, `text`).
- **Backend `--backend azure` (`Azure AI Speech F0`, gratis `500.000` chars/mes, clave SOLO vía env var `AZURE_SPEECH_KEY`, nunca logueada ni guardada):**
  - *Policías:* `es-ES-ElviraNeural` (F, central), `es-ES-AlvaroNeural` (M, central noche), `es-ES-DarioNeural` (M, patrulla 1), `es-ES-IreneNeural` (F, patrulla 2), `es-ES-ArnauNeural` (M, tráfico/motor), `es-ES-SaulNeural` (M, mando/sargento), `es-ES-AbrilNeural` (F, apoyo/aéreo), `es-ES-EliasNeural` (M, UIP/táctico).
  - *Bomberos:* `es-ES-EstrellaNeural` (F, central), `es-ES-NilNeural` (M, mando/jefe guardia), `es-ES-TeoNeural` (M, rescate/dotación).
  - *Ambulancias:* `es-ES-VeraNeural` (F, central 112), `es-ES-XimenaNeural` (F, médico SVA), `es-ES-EliasNeural` (M, TES 1, rate `+3%`), `es-ES-LiaNeural` (F, TES 2).
  - *Forense / Funeraria:* `es-ES-SaulNeural` (M, forense, rate `-6%`, tono sobrio), `es-ES-TrianaNeural` (F, levantamiento/fúnebre, tono calmado).
  - *Grúas / Asistencia:* `es-ES-AbrilNeural` (F, central asistencia), `es-ES-TeoNeural` (M, grúa urbana), `es-ES-NilNeural` (M, grúa pesada/plataforma, rate `-3%`).
  *(Aplicar ajustes SSML sutiles `rate ±3–6%` / `pitch ±2–4%` solo cuando dos roles de distintos servicios compartan voz base, evitando distorsión robótica.)*
- **Backend `--backend chatterbox` (100 % offline en RTX 5060 con GTA V cerrado):** `ResembleAI/Chatterbox-Multilingual-es-es` (MIT) con referencias de voz legales `es-ES` distintas para los 18–20 roles.
- **Backend CPU en vivo en `EcoVoiceAI` (`Piper es_ES` + caché en disco `SHA-256(voz|filtro|texto)`):** `es_ES-davefx-medium` (M), `es_ES-carlfm-medium` (M), `es_ES-sharvard-medium` (multi-hablante M/F), `es_ES-mls_10246-low` (F), `es_ES-mls_9972-low` (confirmar género en `MODEL_CARD`). `0` VRAM, timeout estricto, jamás bloquea `OnTick()`.
- **Fallback Windows OneCore (cero descargas):** `Microsoft Pablo` (M), `Microsoft Laura` (F), `Microsoft Helena` (F).

#### 4.3. Filtros DSP diferenciados por servicio
- **Policía:** sala `350–3600 Hz` limpia; portátil/patrulla `300–3200 Hz` + clic PTT y *squelch* sutil.
- **Bomberos:** radio robusta `280–3100 Hz`, tono de activación propio de parque, ambiente muy leve solo en `OnScene`/`Working`.
- **Ambulancias / Sanitarios:** tono de despacho sanitario propio, voz limpia `320–3400 Hz`.
- **Forense / Funeraria:** canal limpio tipo teléfono `300–3400 Hz`, **sin** beeps policiales ni compresión agresiva; ritmo pausado (`-5%` a `-6%`).
- **Grúas / Asistencia:** emisora comercial/manos libres distinta de la policial, sin beeps policiales.
- **Civiles / Sospechosos en escena:** sin filtro radio, audio 3D posicional por distancia/ángulo de cámara.

#### 4.4. Ampliación del banco de frases (pack aditivo `EcoComms`, mínimo 8–12 variantes por intención)
- **Policía:** `CALLOUT` (`+20`), `PUR` velocidad/fuga a pie/cierre (`+24`), `TS` (`+20`), `ARR` con lectura derechos `Art. 520 LECrim` (`+16`), `GUN` (`+12`), `SHIFT` (`+10`), `WEATHER` lluvia/niebla/noche/calor (`+12`), `AMB` charla natural (`+30`).
- **Bomberos:** despacho, salida, en camino, llegada, perímetro, fuego activo/controlado/extinguido, excarcelación/atrapados, retirada (`+24–30`).
- **Ambulancias:** despacho, salida, en camino, llegada, triaje leve/grave/crítico, estabilizado, traslado a hospital, confirmación de fallecimiento/exitus, retirada (`+24–30`).
- **Forense / Funeraria:** aviso solo tras fallecimiento confirmado, salida sin sirena, llegada discreta, acta/levantamiento, retirada del cuerpo, cierre (`+14–18` sobrias).
- **Grúas / Asistencia:** avería leve vs vehículo siniestrado, confirmación, salida sin sirena, llegada, enganche/carga, vía despejada, traslado, cierre (`+16–20`).

### FASE 5 — `EcoCommsDirector` + `EcoEmergencyDispatch` (FSM Física Real)
1. **`EcoCommsDirector` (cerebro contextual con memoria):**
   - Compositor modular por slots (`[emisor] + [ref incidente #id] + [acción] + [dato dinámico real] + [cierre]`).
   - Memoria **LRU anti-repetición** (`N ≥ 8` últimos templates por categoría).
   - Regla dura verificada por tests: **prohibido emitir una frase que contradiga el estado real** (no decir *"en el lugar"* si distancia `>25 m`; no decir *"fallecido"* si `!ped.IsDead`; no pedir otra ambulancia si ya hay una `EnRoute`/`Arrived` salvo escalado por múltiples heridos).
2. **`EcoEmergencyDispatch` (FSM de incidentes y servicios):**
   - Estados: `Requested → Dispatched → EnRoute → Arrived → Working → Departing → Completed | Failed`.
   - **Corrige `src\EcoScene\data\scene.json`:** `tow` y `forensics` **nunca** spawnean `LocalUnit`.
   - Usa adaptadores verificados (`StopThePed.API` para grúa/coroner y `UltimateBackup.API` para ambulancia/bomberos) + spawner propio RPH solo donde falte (`romero`/furgón funerario sin sirena, asistencia en carretera diferenciada de grúa, bomberos en perímetro).
   - **Watchdog anti-atasco** cada `500 ms`: si `velocidad < 1 m/s` > `10 s` reintenta ruta; si `>35 s`, recoloca en nodo vial válido fuera de cámara; timeout máximo `120 s` → informa fallo por radio y libera slot.
   - **Límite global estricto:** máx. `6` vehículos / `14` peds gestionados simultáneamente; `IsValid()` antes de cada acceso; **todas las operaciones RAGE en `EcoMainThread.Post(...)`**; limpieza garantizada (`Delete()`) al cerrar incidente y en `OnUnload()`/`Finally()`.
   - **Sin doble despacho:** mantener `AutoCoroner.dll` desactivado mientras opere `EcoEmergencyDispatch`.
   - Persiste `emergency_incidents` y `emergency_dispatches` con FKs e índices (migración versionada, sin borrar datos existentes de `ecocore.db`).
   - Conecta `EcoMDT.Web` para mostrar incidentes y servicios activos/en camino/en escena.

### FASE 6 — Mejora y Reparación de `CharlaLSAI` (`_CharlaLSAI_src\`, C# 5)
1. **Multivoz real en `CharlaSpeech.cs`:** Selección WinRT OneCore por género (`Pablo` M, `Laura`/`Helena` F, variando ritmo/tono por edad y ánimo) y opción de enrutar audio por `EcoAudioMixer`/Piper. Ningún hombre vuelve a hablar con `Helena`.
2. **STT Vosk limpio en `CharlaVosk.cs`:**
   - Suaviza AGC (`máx 2.5–3.0×`, puerta de ruido RMS para no amplificar estática).
   - Corrige concurrencia `Stop()/Dispose()` (R7) y elimina bloqueos largos en tick (R2).
   - Filtra muletillas/alucinaciones cortas y exige Push-To-Talk real.
3. **Tecla y coordinación:** Mueve `TalkKey` fuera de `F7` y atenúa/pausa radio ambiental mientras PTT está pulsado.
4. **LLM opcional:** Mantén `qwen2.5-3b-instruct` desactivado por defecto en `15 GB` single-channel (arranque bajo demanda).

### FASE 7 — Validación, Despliegue Seguro y Pruebas (Sin Mentir)
1. Compila `EcoSystem.sln` en **Debug y Release** (`0` errores) y `CharlaLSAI` con `build.bat` (`0` errores).
2. Ejecuta **todos los tests xUnit existentes + nuevos tests** de:
   - `OfflineRuleProvider` leyendo `voice_rules.json` (`8+` variantes/fase).
   - `InterrogationEngine` sin contaminación por evidencias de otros casos.
   - `EcoAudioMixer` (prioridad, ducking, TTL, pausa, `0` solapes).
   - `voices_roster.json` y `voices_manifest.json` (`0` colisiones de `speaker_id` en el mismo incidente, `0` hombres con voz femenina, `100 %` WAVs `24 kHz / 16-bit / mono`, spread RMS `≤ 2.5 dB`, `0` corruptos, `0` clipping).
   - `EcoCommsDirector` (LRU `N=8`, coherencia estado→frase).
   - `EcoEmergencyDispatch` (FSM completa, no duplicidad, watchdog, limpieza total).
   - Migración SQLite sobre **copia** de `ecocore.db` (`integrity_check=ok`, `foreign_key_check` vacío).
3. Despliega con backup (`deploy.ps1 -Backup:$true` + backup de `CharlaLSAI` y WAVs). Mantén `ComunicacionTacticaES.dll` activa hasta que el usuario valide paridad real en GTA V.
4. Entrega un **Checklist de verificación real en GTA V Legacy (14 escenarios)** — accidente leve, grave, múltiple, heridos, atrapados, incendio, atropello, fallecido+funeraria, persecución, multiservicio, grúa, ambulancia, sesión larga `≥45 min` y retirada/cierre limpio — **separando estrictamente pruebas automatizadas de pruebas reales en juego**.

---

## 3. REGLAS DE INFORME Y ROLLBACK
- Cita `archivo:línea` en cada cambio.
- Incluye comandos exactos y salida resumida de compilación, tests y auditoría PCM antes/después.
- Incluye comando de **rollback** para cada fase.
- **Prohibido afirmar que una voz suena bien o que un vehículo llega sin probarlo dentro de GTA V.**
- **Empieza ejecutando únicamente la FASE 0** (commit Git baseline + inspección de firmas reales) y detente para presentar resultados y pedir confirmación antes de descargar `piper`/`ffmpeg`, elegir backend de generación (`azure` vs `chatterbox`) o avanzar a la FASE 1.
