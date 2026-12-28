# SUPER PROMPT PARA FREEBUFF — 48 VOCES REALES `es-ES` + DIÁLOGOS MULTI-SERVICIO (`EcoDialogueRunner`) + REALISMO OPERATIVO TOTAL

**Fecha:** 2026-12-28
**Rutas:**
- Repo `EcoSystem`: `C:\Users\jpsca\Desktop\freebuff\MODS\GTA V\LSPDFR`
- GTA V Legacy: `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V`
- Commit base actual: `5fa4009` (árbol limpio, 17 recursos activos, `EcoMDT.Web` ya eliminado)

---

## 0. HARDWARE Y ENTORNO VERIFICADOS (NO REINVENTAR)

- **GPU:** `NVIDIA GeForce RTX 5060 Laptop GPU` — **`8151 MiB` VRAM total (`~7899 MiB` libres)**, arquitectura **Blackwell (`sm_120`)**, driver `610.91`.
  - **OBLIGATORIO:** para instalar PyTorch en esta GPU usa wheels **CUDA 12.8 (`cu128`)** o superior; wheels antiguos (`cu121`/`cu124`) fallan con `no kernel image is available for execution`.
- **Disco libre en `C:\`:** `134,2 GB`.
- **Python sistema:** `Python 3.12.10` (`piper`, `onnxruntime`, `scipy`, `numpy` instalados; `torch` NO instalado).
- **Red:** `huggingface.co`, `github.com` y `api.github.com` **SÍ resuelven DNS** actualmente.
- **Idioma y motores verificados:**
  - `Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign` (**Apache-2.0**, `pip install qwen-tts`) — crea **48 voces humanas completamente distintas** desde descripciones de texto en español. **NO** compiles `flash-attn` en Windows (suele fallar con MSVC/nvcc); usa SDPA por defecto de PyTorch.
  - `ResembleAI/Chatterbox-Multilingual-es-es` (**MIT**, checkpoint específico de **español de España**, `t3_es_es.safetensors` + `s3gen_v3`) — clonación zero-shot desde cada semilla de 6–10 s y control de **exageración emocional** (`exaggeration`, `cfg_weight`).
  - **Refuerzo opcional / fallback:** `Qwen/Qwen3-TTS-12Hz-1.7B-Base` (**Apache-2.0**), si algún personaje suena más natural o más claramente peninsular en Qwen que en Chatterbox.
- **Eventos reales confirmados en `StopThePed.dll` (NO inventar otros):**
  `add_stopPedEvent`, `add_askIdEvent`, `add_askDriverLicenseEvent`, `add_askRegistrationEvent`, `add_askInsuranceEvent`, `add_askPassengerIdEvent`, `add_patDownPedEvent`, `add_searchVehicleEvent`, `add_performWeaponSerialCheckEvent`, `add_breathalyzerTestEvent`, `add_drugSwabTestEvent`, `add_HorizontalGazeTestEvent`, `add_oneLegStandTestEvent`, `add_walkTurnTestEvent`, `add_performFieldDrugTestEvent`, `add_pedArrestedEvent`, `add_releasePedArrestEvent`, `add_performCPREvent`, `add_callAmbulancePickupEvent`, `add_callTowTruckEvent`, `add_callCoronerEvent`, `add_callTransportEvent`, `add_callAnimalControlEvent`, `add_callInsuranceEvent`, `add_stopTrafficEvent`, `add_slowDownTrafficEvent`.
- **Métodos reales confirmados en `UltimateBackup.dll`:**
  `callAmbulance`, `callFireDepartment`, `callCode2Backup`, `callCode3Backup`, `callCode3SwatBackup`, `callFelonyStopBackup`, `callFemaleBackup`, `callGroupBackup`, `callK9Backup`, `callPanicButtonBackup`, `callPursuitBackup`, `callRoadBlockBackup`, `callSpikeStripsBackup`, `callTrafficStopBackup`, `dismissAllBackupUnits`.

---

## 1. REGLAS INNEGOCIABLES

1. **NO borres ni sobrescribas** `lspdfr\audio\scanner\`, `ComunicacionTacticaES\Audio\`, `StopThePed\Audio\` ni `ecocore.db`.
2. **NO reintroduzcas `EcoMDT.Web`**. NO habilites `CharlaLSAI.dll` (sigue `.disabled`). NO toques aún el radar de `EcoTraffic`. NO hagas `git push`. NO cierres GTA V a la fuerza (verifica que `GTA5.exe` no esté en ejecución antes de tocar archivos del juego).
3. **NO uses** `edge-tts`, `XTTS-v2` (CPML), `Kokoro-82M` para `es-ES` (acento LATAM), ni voces WinRT/SAPI como voces finales del nuevo banco (solo fallback de emergencia si faltara un WAV).
4. **NO metas en Git:** `.venv_*/`, `hf_cache/`, `*.wav`, `*.onnx`, `*.safetensors`, `*.pt`, `*.pth`, `*.bin`, `*.dll`, `*.exe`, `*.db`, `*.log`, `cast_refs/`. Actualiza `.gitignore` **antes** de descargar o generar nada.
5. **Aislamiento de dependencias:** usa **DOS venvs separados** dentro de `tools\voice_gen\` (`.venv_qwen` y `.venv_chatterbox`) porque `qwen-tts` y `chatterbox-tts` pueden fijar versiones incompatibles de `transformers`/`torch`/`numpy`. Fija `HF_HOME` a `tools\voice_gen\hf_cache`.
6. **`EcoCore.API`:** cero referencias a RAGE, LSPDFR ni NAudio (`.NET 4.8`, `C# 7.3`). Todo SQL 100% parametrizado.
7. **Honestidad total:** no inventes que una voz suena peninsular o que suena bien si no la has verificado; documenta F0, duración, errores, acento pendiente de oído del usuario y límites reales. No sustituyas `Chatterbox`/`Qwen3-TTS` por Piper en silencio si algo falla: **detente y reporta el error exacto**.
8. **Conserva el banco antiguo:** genera el nuevo banco en `audio\voices_es_es_v2\` (NO borres `audio\voices_es_es\`) para permitir rollback instantáneo cambiando `"voiceBankPath"` en `EcoComms\config.json`.

---

## 2. FASE 1 — PROTOCOLO REALISTA ESPAÑOL + REPARTO DE 48 VOCES ÚNICAS (`tools\voice_gen\`)

### 2.1. Reglas de autenticidad lingüística (`es-ES` REAL, NO doblaje americano)

En `es-ES`, las comunicaciones reales de **SIRDEE / 112 / CIMACC 091 / COS 062** siguen estas reglas obligatorias en **todos** los guiones:
- **NO uses códigos `"10-4"`, `"10-20"`, `"10-8"`, `"10-97"`, `"10-99"`** en los diálogos hablados `es-ES`. En España se habla **en castellano claro y directo** (*"Recibido"*, *"Entendido"*, *"Adelante"*, *"Cambio"*, *"En camino"*, *"En el lugar"*, *"Sin novedad"*, *"Prioridad uno"*, *"Urgente"*, *"Vía despejada"*, *"Fin de transmisión"*). *(Solo `EcoRadio` con perfil `us_sa` conserva códigos `10-`; en `EcoComms` añade `"dialogueLocale": "es_es"` en `config.json` para que suenen diálogos españoles reales inmediatamente.)*
- **Terminología oficial real por cuerpo:**
  - **Policía Nacional / Sala CIMACC 091:** `H-50` / `Sala 091`, `Zeta-XX`, `UPR`, `UIP`, `GOR`, `Cóndor` (helicóptero), `Científica`, `Judicial`, `Art. 520 LECr`, *"comprobado sin requisitorias"*, *"consta en vigor requisitoria"*, *"calabozo / dependencias"*.
  - **Guardia Civil de Tráfico / COS 062:** `COS`, `ATGC`, `motorista`, `Atestados`, `diligencias`, `tasa de alcohol en aire espirado`, `drogotest positivo`, `balizamiento`, `conos`, `señal V-16`, `bionda`, `inmovilización`.
  - **Bomberos (SEIS / Consorcio / 112):** `Bomba` (`BUP` / `BUL`), `Escala` (`AEA`), `Cisterna`, `Jefe de Guardia`, `conducta PAS`, `zona caliente / templada / fría`, `desconexión de batería`, `calzos y puntales`, `fuga de combustible`, `excarcelación`, `corte de pilar`, `abatimiento de techo`, `riesgo eléctrico / gas`, `ventilación`, `extinción`, `limpieza de calzada`.
  - **Sanitarios (112 / 061 / SAMUR / SUMMA / SEM):** `SVA` / `UVI móvil` (médico + enfermero + TES), `SVB` (Soporte Vital Básico, TES), `VIR`, **Triaje START** (`Rojo` crítico / prioridad 1, `Amarillo` grave estable, `Verde` leve, `Negro` fallecido / expectante), `noria de ambulancias`, `PCR`, `maniobras de RCP`, `DESA`, `estabilización hemodinámica`, `preaviso hospitalario`, *"¿escena asegurada?"*.
  - **Comisión Judicial / Médico Forense / Funeraria (`Art. 778.6 LECr`):** `Juzgado de Instrucción de Guardia`, `Ministerio Fiscal`, `delegación en el médico forense`, `IMLCF`, `inspección ocular técnico-policial`, `cadena de custodia`, `data provisional de la muerte`, `etiología médico-legal`, **la funeraria NO toca ni mueve el cuerpo hasta orden expresa de levantamiento**, traslado al `IMLCF` para autopsia judicial.
  - **Auxilio en carretera / Grúas / Conservación (`RD 159/2021`):** `geoposicionamiento`, **prohibición de reparar en calzada**, ocupantes detrás de la **bionda** en lugar seguro, `grúa urbana` vs **`plataforma pesada / gran tonelaje`**, `cabrestante`, `enganche`, `conservación de carreteras`, `limpieza de aceites y cristales`, **`vía despejada`**.
  - **Puesto de Mando Avanzado (PMA):** en incidentes graves / IMV, coordinación conjunta de jefe de bomberos, médico coordinador sanitario y mando policial.

### 2.2. Reparto obligatorio: **48 personas realmente distintas** (`tools\voice_gen\voices_roster_v2.json`)

**PROHIBIDO reutilizar la misma semilla en dos `speaker_id`.** Cada uno de los 48 `speaker_id` debe tener su propio `cast_refs/<speaker_id>.wav` (6–10 s limpio), `service`, `role`, `gender`, `age`, `personality`, `dsp_profile`, `base_exaggeration`, `cfg_weight`, y descripción única en español peninsular para `Qwen3-TTS VoiceDesign`:

| Servicio | Cantidad | Distribución exacta (48 en total) | Perfil DSP |
|---|---:|---|---|
| **`dispatch_112`** | **6** | 3 F (`disp_f1` 30 ágil, `disp_f2` 42 serena, `disp_f3` 55 veterana) + 3 M (`disp_m1` 34 directo, `disp_m2` 46 pausado, `disp_m3` 52 turno noche) | `radio_room` (limpio `350–3600 Hz`, compresión suave, PTT breve, squelch mínimo) |
| **`police`** | **14** | 4 patrulleros Zeta M (`pol_z_m1..m4`: joven enérgico, medio firme, grave sereno, cansado fin de turno) + 3 patrulleras Zeta F (`pol_z_f1..f3`: ágil, decidida, veterana) + 2 Tráfico/ATGC motor (`pol_traf_m1`, `pol_traf_f1`) + 2 Mando/Sargento (`pol_cmd_m1` 52 grave, `pol_cmd_f1` 46 ejecutiva) + 1 Aéreo/Cóndor (`pol_air_m1` o `f1`) + 1 UIP/UPR táctico (`pol_uip_m1` potente) + 1 Científica/Atestados (`pol_sci_f1` técnica) | `police_vhf` (`300–3200 Hz`, clic PTT `20 ms`, `squelch tail 50 ms`; `pol_air_*` con leve lecho rotor `-30 dBFS`; `pol_cmd_*` sala limpia) |
| **`fire`** | **8** | 1 central bomberos (`fire_cent_f1`) + 2 Jefes de Guardia (`fire_cmd_m1` 50+, `fire_cmd_f1` 44) + 3 dotación BUP/excarcelación (`fire_crew_m1`, `fire_crew_m2`, `fire_crew_f1`) + 1 Escala/AEA (`fire_aea_m1`) + 1 conductor cisterna (`fire_drv_m1`) | `fire_vhf` (`280–3100 Hz`, clic PTT + squelch `55 ms`, ligera saturación cálida en `urgent`) |
| **`ems`** | **8** | 1 médica coordinadora 112 (`ems_coord_f1`) + 2 médicos SVA/UVI móvil (`ems_doc_m1`, `ems_doc_f1`) + 1 enfermera SVA (`ems_nur_f1`) + 4 TES SVB (`ems_tes_m1`, `ems_tes_m2`, `ems_tes_f1`, `ems_tes_f2` — distintas edades/energía) | `ems_vhf` (`320–3400 Hz`, clic suave + squelch `40 ms`, sin pitido estridente) |
| **`forensics`** | **6** | 2 médicos forenses IMLCF (`for_doc_m1` 58 pausado, `for_doc_f1` 45 técnica) + 2 equipo levantamiento/funeraria (`for_team_m1`, `for_team_f1` sobrios) + 1 Policía Judicial (`for_jud_m1`) + 1 conductor fúnebre (`for_drv_m1` voz baja) | `telephone_internal` (`300–3400 Hz`, **SIN** clic policial ni squelch ni roger-beep) |
| **`tow`** | **6** | 2 central auxilio carretera (`tow_cent_f1`, `tow_cent_m1` comercial) + 2 gruistas urbanos (`tow_urb_m1` 35 cercano, `tow_urb_f1` 32 directa) + 2 plataforma pesada/gran tonelaje (`tow_hvy_m1` 52 ronco, `tow_hvy_m2` 40 práctico) | `telephone_commercial` (`300–3400 Hz`, **SIN** roger-beep; leve fondo carretera `-32 dBFS` en escena) |

**Comprobación:** `6 + 14 + 8 + 8 + 6 + 6 = 48`.

---

## 3. FASE 2 — GENERACIÓN DE LAS 48 SEMILLAS Y BANCO (`Qwen3-TTS` + `Chatterbox-es-es`)

1. **Entornos virtuales aislados (en `tools\voice_gen\`):**
   - `.venv_qwen`: Python 3.12 + `torch`/`torchaudio` desde `https://download.pytorch.org/whl/cu128` + `qwen-tts` + `soundfile` + `numpy` + `scipy`. Comprueba `torch.cuda.is_available() == True` y nombre `RTX 5060`.
   - `.venv_chatterbox`: Python 3.12 + `torch`/`torchaudio` (`cu128`) + `chatterbox-tts` + `huggingface_hub` + `soundfile` + `numpy` + `scipy` (sin `flash-attn`). Comprueba `ResembleAI/Chatterbox-Multilingual-es-es` accesible (`t3_es_es.safetensors`, `s3gen_v3.*`, `grapheme_mtl_merged_expanded_v1.json`). **Ojo:** verifica explícitamente si `ChatterboxMultilingualTTS.from_pretrained(...)` carga `t3_es_es.safetensors` directamente o si hay que pasarle el checkpoint descargado de `ResembleAI/Chatterbox-Multilingual-es-es` con `hf_hub_download` — verifícalo leyendo el README real del repo antes de correr el lote.
2. **Smoke test obligatorio ANTES del lote de 48 (gate de calidad):**
   - Genera **6 semillas** (1 por servicio: `disp_f2`, `pol_z_m1`, `fire_cmd_m1`, `ems_doc_f1`, `for_doc_m1`, `tow_hvy_m1`) con `Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign` (`language="Spanish"`, pidiendo explícitamente en el `instruct`: *"acento español de España peninsular / castellano, sin acento latinoamericano"*).
   - Genera **2 frases** con cada semilla usando `ResembleAI/Chatterbox-Multilingual-es-es` (`exaggeration=0.35` calmado y `exaggeration=0.80` urgente, `cfg_weight=0.5`).
   - Mide tiempo/frase en RTX 5060, VRAM pico, F0 Hz y confirma 0 excepciones CUDA. Si `Chatterbox-es-es` falla al cargar o suena peor que `Qwen3-TTS-12Hz-1.7B-Base`, usa `Qwen3-TTS-12Hz-1.7B-Base` (o mezcla documentada) y repórtalo.
3. **Generación completa de las 48 semillas (`tools\voice_gen\generate_cast_refs.py`):**
   - 1 clip limpio de `7–10 s` por `speaker_id` en `tools\voice_gen\cast_refs\<speaker_id>.wav` (con reanudación si ya existe).
   - Calcula **matriz de similitud / F0 Hz** entre las 48 voces y regenera si dos voces del mismo servicio y sexo quedan prácticamente idénticas (F0 casi igual + timbre MFCC/coseño > 0,97).
   - Guarda `tools\voice_gen\cast_report.json` (`speaker_id`, `service`, `gender`, `f0_hz`, `duration_s`, `max_cosine_same_service`).
4. **Generación del banco completo `audio\voices_es_es_v2\` (`tools\voice_gen\generate_bank_v2.py`):**
   - **Reanudable / checkpoint por archivo** (salta los `.wav` ya generados y validados).
   - Lee `dialogues_es_es.json` (ver Fase 3) + frases individuales de respaldo (`phrases_es_es_v2.json`).
   - **Objetivo mínimo realista:** **≥ 20 matrices de conversación × ≥ 4 variantes** + frases unitarias de estado/respaldo → **~700–1.000 WAVs secos** (SIN filtro paso-banda horneado — el DSP se aplica en tiempo real en `EcoAudioMixer` según `dsp_profile`!).
   - Masterización idéntica a Fase 1: **`24000 Hz / 16-bit / mono`**, RMS objetivo **`-15.2 dBFS` (±1.5 dB)**, peak ceiling **`-1.0 dBFS`**, `lead_silence_ms <= 15`, `tail_silence_ms <= 22`, **0 clipping**.
   - **Emoción por turno:** mapea `emotion` del guion → `exaggeration` en Chatterbox:
     - `calm`: `0.30`, `solemn`: `0.28`, `routine`: `0.48`, `urgent`: `0.78`, `stressed`: `0.95`.
   - **`voices_manifest.json` enriquecido:** añade `dialogue_id`, `variant`, `turn_index`, `speaker_id`, `service`, `role`, `gender`, `emotion`, `dsp_profile`, `engine`, `ref_hash`, `text`, `duration_ms`, `rms_dbfs`, `peak_dbfs`, `lead_silence_ms`, `tail_silence_ms`, `sha256`, `pause_after_ms`.
   - **`--check-out` estricto:** valida los 48 `speaker_id` presentes, 0 archivos faltantes, 0 hashes rotos, 0 clipping, 0 silencios largos, formato exacto `24k/16/mono`.

---

## 4. FASE 3 — 20 MATRICES DE CONVERSACIÓN MULTI-TURNO REALISTAS (`src\EcoComms\data\dialogues_es_es.json`)

Crea **`20` matrices** con **`4` variantes distintas cada una** (`80` conversaciones completas, **4–7 turnos por conversación**, con alternancia de agencias, pausas humanas `pause_after_ms: 550..1850` y `emotion` por turno). **Cero `10-codes`, 100 % español de España realista:**

| # | ID matriz | Servicios que dialogan | Disparador en juego | Turnos típicos |
|---:|---|---|---|---|
| 1 | `pol_callout_assign` | Sala 091 ↔ Zeta | `CalloutStartedEvent` | 3–4 (aviso, acuse con ETA, en el lugar) |
| 2 | `pol_traffic_stop_check` | Zeta ↔ Sala 091 | `TrafficStopStartedEvent` / `StopThePed.askId` / `askDriverLicense` / `askRegistration` | 3–4 (parada + matrícula, comprobación sin/con requisitoria, acuse) |
| 3 | `pol_pursuit_relay` | Zeta 1 ↔ Zeta 2 ↔ Mando ↔ Cóndor | Persecución / `Pursuit` | 5–6 (inicio, relevo en punta, apoyo aéreo visual, autorización táctica) |
| 4 | `pol_arrest_miranda` | Zeta ↔ Sala 091 ↔ Furgón | `StopThePed.pedArrested` / `callTransport` / `RightsReadEvent` | 4 (detención, Art. 520 LECr, petición traslado, llegada furgón) |
| 5 | `pol_officer_panic` | Zeta ↔ Sala 091 ↔ Mando ↔ Zeta 2 | `Panic` (`Critical`, **barge-in!**) | 4 (petición urgente auxilio, corte de canal por sala, mando ordena cierre, Zeta 2 en camino) |
| 6 | `pol_fire_vehicle` | Zeta ↔ Bomberos (BUP + Jefe) | `EmergencyDispatch` `fire` / `UltimateBackup.callFireDepartment` | 4–5 (fuego vehículo + batería/fuga, perímetro 20 m, línea desplegada, extinción y limpieza) |
| 7 | `pol_fire_urban` | Sala 112 ↔ Zeta ↔ Bomberos (BUP + Escala AEA) | Incendio urbano / escena fuego | 5 (aviso, posibles atrapados, corte de acceso + gas/luz, ventilación, controlado) |
| 8 | `mva_extrication` | Zeta ↔ 112 ↔ Bomberos ↔ SVA | Escena accidente grave / `eco scene backup fire` | 6 (PAS + atrapado, calzos/puntales y estabilización, acceso sanitario, corte pilares, extracción, vía en limpieza) |
| 9 | `ems_ped_struck_critical` | Zeta ↔ 112 ↔ SVA/UVI Móvil | `StopThePed.performCPREvent` / `callAmbulancePickupEvent` grave | 5 (mecanismo + RCP/DESA, SVA pregunta ¿escena asegurada?, confirmación, estabilización, preaviso hospitalario) |
| 10 | `ems_minor_assist` | Zeta ↔ SVB (TES) | `callAmbulancePickupEvent` leve / `ems` | 3–4 (valoración consciente/estable, traslado o alta en lugar, cierre) |
| 11 | `imv_start_triage_pma` | Zeta ↔ 112 ↔ Jefe Bomberos ↔ Médica Coord. SVA ↔ SVB | IMV / escena múltiple | 6–7 (constitución PMA, triaje START Rojo/Amarillo/Verde/Negro, noria de ambulancias, priorización excarcelación) |
| 12 | `death_forensics_lecr` | SVA ↔ 112 ↔ Judicial ↔ Forense (IMLCF) ↔ Funeraria | `StopThePed.callCoronerEvent` / `forensics` (**SOLO si `PedIsDead == true`**) | 6 (óbito confirmado, cadena de custodia, aviso Juzgado/Art. 778.6, inspección exterioscópica, **orden expresa de levantamiento**, traslado IMLCF) |
| 13 | `tow_breakdown_urban` | Zeta ↔ Central Auxilio ↔ Grúa urbana | `StopThePed.callTowTruckEvent` (avería/normal) | 4 (`RD 159/2021`, ocupantes tras la bionda, V-16, prohibido reparar en calzada, carga y retirada) |
| 14 | `tow_heavy_blocked_road` | Tráfico/ATGC ↔ Central Auxilio ↔ Plataforma pesada | `tow` / vehículo siniestrado | 5 (bloqueo carril central, corte momentáneo, cabrestante/plataforma gran tonelaje, limpieza aceites/cristales, **vía despejada**) |
| 15 | `traffic_dui_drug_check` | Tráfico ↔ Atestados ↔ Sala 062 | `StopThePed.breathalyzerTestEvent` / `drugSwabTestEvent` / `SobrietyTestCompletedEvent` | 4 (tasa/positivo, diligencias atestados, inmovilización o conductor sustituto) |
| 16 | `evidence_forensic_sci` | Zeta ↔ Científica ↔ Sala 091 | `searchVehicleEvent` / `performWeaponSerialCheckEvent` | 4 (hallazgo arma/indicio, consulta número serie, embalaje y cadena de custodia) |
| 17 | `disturbance_scene_safe` | Sala 091 ↔ Zeta ↔ SVB | Alteración orden / doméstica / `CalloutCompletedEvent` | 4 (riña/agresión, aseguramiento previo antes de paso sanitario, valoración leve, sin novedad) |
| 18 | `full_multi_agency_fatal` | Zeta ↔ 112 ↔ Bomberos ↔ SVA ↔ Forense ↔ Funeraria ↔ Plataforma pesada | Escena completa con fallecido + bloqueo | 7 (PAS → rescate → óbito → cadena de custodia y levantamiento → retirada de calzada → reapertura vial) |
| 19 | `traffic_control_closure` | Tráfico ↔ Sala 062 ↔ Zeta 2 | `stopTrafficEvent` / `slowDownTrafficEvent` | 3 (desvío/corte calzada, confirmación retención, reapertura) |
| 20 | `duty_shift_handoff` | Zeta ↔ Sala 091 | `PlayerOnDutyChangedEvent` (entrada/salida) | 3 (presentación de turno, estado operativo / novedad, despedida limpia) |

*(Asegura que los `speaker_id` de cada turno sean roles compatibles, **pero elegidos dinámicamente desde la piscina del servicio** para que cada partida mezcle voces distintas!)*

---

## 5. FASE 4 — MOTOR `EcoDialogueRunner`, `StopThePedEventsBridge`, DSP REAL Y CIERRE DE BUGS

1. **Nuevo `src\EcoComms\EcoDialogueRunner.cs` (integrado en `EcoCommsResource`):**
   - Carga `dialogues_es_es.json` + `voices_manifest.json` (`audio\voices_es_es_v2`).
   - **`VoiceCastingLock` por incidente:** al abrir un `incidentId`, asigna y guarda un `speaker_id` distinto por rol (`central`, `police_1`, `police_2`, `cmd`, `air`, `fire_cmd`, `fire_crew`, `ems_doc`, `ems_tes`, `forensics_doc`, `forensics_funeraria`, `tow_central`, `tow_driver`). **Misma unidad = misma voz durante todo el incidente.** Al cerrar el incidente, libera el lock. En el siguiente incidente, selecciona otras voces distintas (rotación LRU global sobre las 48).
   - **Cola de turnos sin bloquear `OnTick()`:** avanza en `OnTick()` midiendo fin real estimado (`duration_ms + pause_after_ms`), sin `Thread.Sleep`, respetando `< 2 ms`.
   - **Barge-in por prioridad:** si entra `pol_officer_panic` (`Critical`), interrumpe la conversación `Dispatch` activa con `StopBus(EcoAudioBus.Dispatch)` (añade método opcional limpio a `IEcoAudioBridge` si procede).
   - **Anti-repetición:** `LRU=12` sobre `(dialogue_id, variant)` + cooldown por `(incidentId, dialogue_id)`.
   - **Coherencia dura:** rechaza matrices `death_forensics_lecr` / `full_multi_agency_fatal` si `PedIsDead == false`.
   - **Fallback limpio:** si falta `voices_es_es_v2\voices_manifest.json`, cae a `voices_es_es\` antiguo y lo registra en log.
2. **Realismo acústico en `src\EcoCore.Plugin\EcoAudioMixer.cs`:**
   - Añade **`squelch tail`** (`45–60 ms` de ruido blanco/rosa filtrado `300–3200 Hz` con caída exponencial) al final de las transmisiones `police_vhf` / `fire_vhf` / `ems_vhf` (NO en `telephone_internal` ni `telephone_commercial`!).
   - Pasa `dspProfile` en `IEcoAudioBridge.PlayCue(...)` (con sobrecarga compatible hacia atrás para no romper tests existentes):
     - `radio_room`: `350–3600 Hz`, clic suave, sin ruido.
     - `police_vhf` / `fire_vhf` / `ems_vhf`: paso-banda específico + PTT + squelch tail.
     - `police_air`: `300–3000 Hz` + leve zumbido de rotor (`-30 dBFS`).
     - `telephone_internal` (`forensics`): `300–3400 Hz`, **sin** PTT ni squelch.
     - `telephone_commercial` (`tow`): `300–3400 Hz`, **sin** PTT ni squelch + opcional ambiente carretera muy suave (`-32 dBFS`).
   - Añade `StopBus(EcoAudioBus bus)` en `IEcoAudioBridge` y `EcoAudioMixer` para *barge-in* real de `Critical`.
3. **Conectar eventos reales de patrulla (que antes NO llegaban a `EcoComms`!):**
   - **Nuevo `src\EcoCore.Plugin\StopThePedEventsBridge.cs`** (reflexión pura, cero referencia de compilación a `StopThePed.dll`, 100 % aislado en `try/catch`, desuscripción limpia en `Finally()`):
     - Suscribe dinámicamente a `StopThePed.API.Events` (`callTowTruckEvent`, `callCoronerEvent`, `callAmbulancePickupEvent`, `callTransportEvent`, `performCPREvent`, `pedArrestedEvent`, `breathalyzerTestEvent`, `drugSwabTestEvent`, `searchVehicleEvent`, `performWeaponSerialCheckEvent`, `askIdEvent`, `askDriverLicenseEvent`, `askRegistrationEvent`, `stopTrafficEvent`, `slowDownTrafficEvent`).
     - Antes de enlazar cada evento, **inspecciona la firma real del delegado con reflexión** y genera el handler compatible dinámicamente (o `Delegate.CreateDelegate` / expresión lambda). Si un evento no existe o no coincide la firma, regístralo como `WARN` una sola vez y sigue adelante sin crashear.
     - Publica `EmergencyRadioEvent` / nuevo `EmergencyDialogueEvent` en `EventBus` → `EcoComms` lanza automáticamente la matriz multi-turno correspondiente!
   - Conecta también `CalloutStartedEvent`, `CalloutCompletedEvent`, `PlayerOnDutyChangedEvent`, `SobrietyTestCompletedEvent`, `EvidenceCollectedEvent` en `EcoComms`.
   - Añade comando consola `eco dialogue <id_matriz>` (p. ej. `eco dialogue mva_extrication`, `eco dialogue death_forensics_lecr`, `eco dialogue full_multi_agency_fatal`) para que el usuario pueda probar cualquier escena multi-agencia desde `F4` al instante!
4. **Cierra los 3 bugs menores pendientes de `ce73923`:**
   - `EcoCommsResource.cs`: quita `&& candidates.Count == 0` del bucle interno en respaldo de `panic` (para que rote variantes).
   - `EcoEmergencyDispatchResource.cs`: aplica realmente `maxVehicles`, `maxPeds`, `departTimeoutSeconds`, `enRouteTimeoutSeconds` desde `config.json` en `EcoEmergencyDispatchCore`.
   - `EcoEmergencyDispatchResource.cs`: para unidades `UltimateBackup`/`StopThePed` sin handle real (`Handle == 0`), añade un ETA mínimo realista (`18–35 s` en lugar de marcar `Arrived` en `0,5 s`) y evita repetir `"clear"` en `Departing` y `Completed` (solo al cerrar `Completed`).
5. **Eliminar la colisión simultánea con `ComunicacionTacticaES.dll`:**
   - Con `GTA5.exe` cerrado, **crea backup** en `EcoSystem\backups\disabled_CTES_<yyyyMMdd_HHmmss>\` y renombra **`plugins\LSPDFR\ComunicacionTacticaES.dll` → `ComunicacionTacticaES.dll.disabled`** (NO borres ni modifiques su carpeta `Audio\`). Documenta el comando de 1 línea para reactivarlo si el usuario lo desea.
   - *(Así `EcoComms` será el único dueño de la radio y dejará de haber colisiones al `0,008 s`.)*

---

## 6. FASE 5 — TESTS, COMPILACIÓN, COMMIT Y DESPLIEGUE SEGURO

1. **Tests xUnit nuevos** (`tests\EcoCore.Tests\DialogueV2Tests.cs`):
   - Carga y valida `dialogues_es_es.json` (20 matrices, ≥ 4 variantes c/u, cero `10-codes`, todos los `speaker_id` existen en `voices_roster_v2.json`, las 48 voces están declaradas y son únicas).
   - `EcoDialogueRunner`: `VoiceCastingLock` (misma unidad mantiene voz durante la escena, siguiente incidente rota voces), `LRU=12`, bloqueo de `death_forensics_lecr` si `PedIsDead == false`, *barge-in* de `Critical` llama `StopBus(Dispatch)`, avance por reloj sin `Thread.Sleep`.
   - `IEcoAudioBridge` fake: verifica `dspProfile` correcto (`telephone_*` sin PTT ni squelch; `police_vhf`/`fire_vhf`/`ems_vhf` con PTT y squelch).
   - Integridad de `audio\voices_es_es_v2\voices_manifest.json` (`--check-out` = `bad=0`, 48 `speaker_id` presentes).
   - Tests de los 3 bugs cerrados (`panic` rota, config real de `EcoEmergencyDispatch`, ETA mínimo sin handle).
2. **Compila `EcoSystem.sln` en Debug y Release** (`0` errores, `0` avisos) y ejecuta **todos** los tests xUnit en Debug y Release.
3. **Verifica:**
   - `EcoCore.API.csproj` sin RAGE/LSPDFR/NAudio.
   - `build\deploy.ps1` actualizado para desplegar `audio\voices_es_es_v2\` (aditivo + `voices_manifest.json`), `data\dialogues_es_es.json` y `EcoComms\config.json` con `"voiceBankPath": "audio/voices_es_es_v2"` y `"dialogueLocale": "es_es"` (**sin pisar** otros configs del usuario; actualiza solo si se pasa bandera o documenta exactamente la migración del `config.json` existente).
   - Parser PowerShell OK en `deploy.ps1` y `validate_scripts.ps1`.
   - `git status` y `git ls-files`: **0** `.wav`, `.onnx`, `.safetensors`, `.pt`, `.dll`, `.exe`, `.db`, `.log`, `.venv_*`, `hf_cache`, `cast_refs`.
4. **Commit Git limpio** sobre `5fa4009`.
5. **Despliegue (solo si `GTA5.exe` NO está en ejecución):**
   - Ejecuta `build\deploy.ps1 -GtaDir "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V" -Backup:$true`.
   - Actualiza `EcoSystem\Resources\EcoComms\config.json` (con backup previo) a `"voiceBankPath": "audio/voices_es_es_v2"`, `"dialogueLocale": "es_es"`, `"dynamicTtsEnabled": false` (para evitar latencia/errores de Piper robótico mezclándose con las 48 voces nuevas).
   - Renombra `ComunicacionTacticaES.dll` → `.disabled` con backup.
   - Confirma que `ecocore.db`, `lspdfr\audio\scanner\`, `ComunicacionTacticaES\Audio\`, `StopThePed\Audio\`, `audio\voices_es_es\` (antiguo) y `CharlaLSAI.dll.disabled` siguen intactos.

---

## 7. INFORME FINAL EXIGIDO

1. Tabla de estado por fase (✅/⚠️/❌) con `archivo:línea`.
2. Evidencia real de GPU/CUDA (`cu128`), versiones exactas de `torch`, `qwen-tts`, `chatterbox-tts` y checkpoints cargados.
3. Resumen de las **48 voces**: `speaker_id | service | gender | age | f0_hz | duration_s | max_sim_same_service | engine`, confirmando `48` semillas distintas.
4. Resultado real de `--check-out` del banco `voices_es_es_v2` (conteo total de WAVs, por servicio, por `speaker_id`, `bad=0`, RMS spread, clipping, silencios).
5. Lista de las 20 matrices y cuántas variantes reales tiene cada una.
6. Qué eventos de `StopThePed.dll` quedaron enlazados y cuáles (si alguno) no coincidieron en firma.
7. Salida exacta resumida de Debug, Release, xUnit Debug/Release y parser PS.
8. Hash del commit Git, rutas de backups (`deploy_*`, `disabled_CTES_*`) y **comandos de rollback de 1 línea** (volver al banco antiguo `voices_es_es` o reactivar `ComunicacionTacticaES.dll`).
9. Checklist corto de prueba en GTA V (incluido `eco dialogue mva_extrication`, `eco dialogue death_forensics_lecr`, `eco dialogue tow_heavy_blocked_road`, `eco dialogue pol_officer_panic` y probar una grúa/forense/ambulancia real desde `StopThePed`).
10. Lista honesta de lo que requiere escucha de oído del usuario (acentos peninsulares, mezcla de volumen del rotor/carretera/squelch, posibles voces que quieras regenerar).
