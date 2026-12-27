# Voces, audio y servicios de emergencia — fases 1 a 7

Estado real a 2026-12-27. Lo marcado como NO VERIFICADO no se probó dentro de GTA V.
GTA V no se tocó en esta sesión: solo staging (`plugins\LSPDFR` del repo) y copias en el juego para audios/CharlaLSAI con backup previo.

## FASE 1 — Optimización PCM (HECHO)
Backup íntegro: `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\_backup_audio_master_pre_opt_20261227\` (3694 archivos, 337 MB).
Scripts: `tools/audio/audio_pcm_audit.py`, `tools/audio/optimize_outliers.py`.

| Carpeta | Antes | Después |
|---|---|---|
| `lspdfr\audio\scanner` | 3291 WAV, 9 frecuencias (41 a 192 kHz), 136 estéreo, RMS -27.74..-10.92 (spread 16.82 dB), 0 corruptos, 0 clip | 3291 WAV, 0 a >48 kHz, 0 a <16 kHz, 1 estéreo (GP_SILENCE intencional), RMS -23.65..-13.63 (spread 10.02 dB), 0 corruptos, 0 clip |
| `ComunicacionTacticaES\Audio` | 282, 24 kHz/16/mono, spread 1.34 dB | sin cambios (282, 24 kHz/16/mono, spread 1.34 dB) |
| `StopThePed\Audio` | 45, 32 kHz mono | sin cambios (no se tocó `STP_RADIO_CLICK`) |
| `UltimateBackup\Audio\PANIC_BUTTON.wav` | RMS -18.66 dBFS, 230.8 ms silencio inicial | RMS -15.20 dBFS, 20 ms silencio inicial, 32 kHz mono |
| `LSPDFR Partners Audio` | 66, 16 kHz mono | sin cambios (huérfanos, no se borran) |

- 179 WAV resampleados (178 scanner + `GP_GO_AHEAD_03` reprocesado por 1 muestra clip), 18 normalizados.
- 4 silencios intencionales intactos: `_NO_SOUND_.wav`, `DD_PAUSE.wav`, `GP_DELAY_1S.wav`, `GP_SILENCE.wav`.
- Quedan 5 outliers de RMS en scanner porque el limitador de pico a -1 dBFS impide subirlos más sin recortar (pico alto); no son clipping.
- Rollback: copiar de vuelta `_backup_audio_master_pre_opt_20261227\lspdfr_audio\scanner` y `plugins_LSPDFR\UltimateBackup_Audio\PANIC_BUTTON.wav` a sus rutas del juego.

## FASE 2 — Fixes críticos (HECHO)
- `src\EcoVoiceAI\OfflineRuleProvider.cs`: el método estático lee `data\voice_rules.json` (`LoadStaticResponses`, `GetSuspectVariants`) y rota variantes con LRU por sospechoso+fase. Alias español: `libre`, `en camino`, `en el lugar`, `controlado`, `apoyo urgente`, `detenido`.
- `src\EcoVoiceAI\data\voice_rules.json`: 8 variantes es por fase (`denial`, `excuse`, `contradiction`, `confession`) y 8 en inglés.
- `src\EcoVoiceAI\InterrogationEngine.cs`: `CountEvidence()` devuelve 0 si no hay evidencias ligadas al caso/sospechoso; eliminado `SELECT COUNT(*) FROM ev_items` global.
- `src\EcoCore.API\EcoJson.cs`: `EcoKey` extendido (A-Z, 0-9, `Ctrl`/`Shift`/`Alt`); `EcoKeys.Parse("Ctrl+Shift+F6")`; base F1-F12 sin cambios.
- `src\EcoCore.Plugin\LspdfrBridgeImpl.cs`: `IsKeyPressed` soporta teclas extendidas y modificadores; `PlayRadioAudioCue` usa `EcoAudioMixer`.
- `src\EcoStations\EcoStationsResource.cs` y `config.json`: tecla por defecto `F6` (antes `F7`, colisión con EcoRadio).
- `config\profiles\es_es.json`: perfil nuevo (112/091/062/092, Art. 520 LECrim, Zeta-/Bomba-/SVA-/Grúa-/Funeraria-, sin códigos 10). `es.json` y `us_sa.json` intactos.

## FASE 3 — EcoAudioMixer + cues (HECHO en código; NO VERIFICADO en juego)
- `src\EcoCore.API\AudioContracts.cs`: `EcoAudioBus` (Critical, Dispatch, Scene3D, Ambient), `EcoAudioScheduler` (TTL, 1 cue por bus, anti-solape, ducking 0.35/0.45/0.20, pausa, PTT silencia Ambient).
- `src\EcoCore.Plugin\EcoAudioMixer.cs`: un `WaveOutEvent` + `MixingSampleProvider` 48 kHz estéreo; `WdlResamplingSampleProvider`, `MonoToStereoSampleProvider`, `VolumeSampleProvider`; pausa con `Game.IsPaused`.
- `audio\*.wav`: 8 cues sintéticos 24 kHz/16/mono (-15.2 dBFS RMS, pico <= -1 dBFS): `radio_duty_on`, `radio_duty_off`, `radio_available`, `radio_busy`, `radio_enroute`, `radio_onscene`, `radio_clear`, `radio_panic`. Copiados a staging `EcoSystem\audio`.
- `src\EcoRadio\data\radio.json` usa los cues nuevos (antes `radio_10_*`, que no existían).
- `build\deploy.ps1` copia `audio\*.wav` si faltan; `EntryPoint.cs` llama `TickAudio()`.
- Referencias NAudio 2.2.1 desde `$(GtaDir)` (`NAudio.dll`, `NAudio.Core.dll`, `NAudio.WinMM.dll`), `Private=False`.
- `AvoidOverlap` existe en el planificador; no se conectó aún a `ComunicacionTacticaES.dll`.
- Rollback: quitar `EcoAudioMixer.cs` y la línea `TickAudio`; restaurar `System.Media.SoundPlayer` en `LspdfrBridgeImpl.PlayRadioAudioCue` (ver backup Git `040eb9a`).

## FASE 4 — Multivoz y banco de frases (PARCIAL)
- `tools\voice_gen\voices_roster.json`: 21 roles (8 policía, 3 bomberos, 4 sanidad, 3 forense/funeraria, 3 grúas), género, modelo/voz, DSP por servicio. Voces OneCore: Pablo (M), Laura (F), Helena (F).
- `tools\voice_gen\generate_voices.py`: generador Piper offline (24 kHz/16/mono, trim, RMS, limitador, `voices_manifest.json` con SHA-256) y auditor `--check-out`.
- `tools\voice_gen\phrases_es_es.json`: 73 frases iniciales (no las 222 del objetivo). Faltan variantes hasta los mínimos por intención.
- NO se descargó Piper ni modelos, ni se generaron WAVs del banco. `davefx`, `carlfm`, `mls_9972`, `mls_10246` tienen `gender_verified:false` (hay que generar 1 muestra y escuchar antes de asignarlos).
- Piper dinámico en juego (caché SHA-256) y fallback OneCore: NO implementado en EcoVoiceAI.

## FASE 5 — Director y FSM (PARCIAL)
- `src\EcoCore.API\OperationsContracts.cs`: `EcoCommsDirector` (slots, LRU 8, rechaza frases incoherentes: "en el lugar" si distancia >25 m, "fallecido" sin muerto, ambulancia duplicada) y `EcoEmergencyDispatchCore` (FSM Requested→Dispatched→EnRoute→Arrived→Working→Departing→Completed|Failed, watchdog 10/35/120 s, límite 6 vehículos / 14 peds, liberación de cupo).
- `src\EcoScene\data\scene.json` y `EcoSceneResource.cs`: `tow` → `Tow`, `forensics` → `Forensics` (ya no `LocalUnit`).
- `src\EcoCore.API\LspdfrBridge.cs` y `LspdfrBridgeImpl.cs`: `EcoBackupUnitType.Tow/Forensics/Roadside`; Tow/Roadside llaman por reflexión a `StopThePed.API.Functions.callTowService()`, Forensics a `callCoroner()` (firmas verificadas); si no está el tipo/método devuelve error, no inventa.
- NO existe aún recurso `EcoEmergencyDispatch` con spawner RAGE, watchdog real de entidades, tablas `emergency_incidents`/`emergency_dispatches` ni integración EcoMDT. NO existe recurso `EcoComms` que reproduzca el director. Esto queda pendiente.

## FASE 6 — CharlaLSAI (HECHO en código; NO VERIFICADO en juego)
Backup: `...\Grand Theft Auto V\_backup_CharlaLSAI_pre_fix_20261227\` (fuentes, INI, scripts).
- `_CharlaLSAI_src\CharlaSpeechWinRT.cs` (nuevo): WinRT OneCore; hombre (`Pitch<0`) → `Pablo`; mujer → `Laura` (o `Helena`); `SoundPlayer` sobre `MemoryStream`; si falla vuelve a SAPI.
- `CharlaSpeech.cs`: `InitWinRtTts()` y `SpeakWinRt` antes de SAPI; filtro de muletillas cortas.
- `CharlaVosk.cs`: AGC máximo 2.5× con puerta de ruido (no amplifica estática); `Stop()` espera 800 ms y aborta el worker si no termina.
- `CharlaLSAI.cs`, `CharlaConfig.cs`, `scripts\CharlaLSAI\CharlaLSAI.ini`: `TalkKey=F12` (antes F7).
- `build.bat`: añade referencias `System.Runtime.dll`, `System.Runtime.WindowsRuntime.dll`, `Windows.winmd` (Windows Kits 10.0.26100.0) y `CharlaSpeechWinRT.cs`.
- Compilado con `csc.exe` C# 5 → 0 errores; copiado a `scripts\CharlaLSAI.dll.disabled` (sigue desactivado).
- LLM `qwen2.5-3b` bajo demanda: NO cambiado.

## FASE 7 — Comprobaciones (PARCIAL)
- Compilación Debug y Release: OK (0 errores). Tests: ver resultado en el informe final.
- Migración SQLite: no aplica (no se añadieron tablas).
- Despliegue en juego real: NO hecho (solo staging y los audios/CharlaLSAI indicados). Antes de jugar, copiar DLLs/configs con `build\deploy.ps1 -GtaDir "..."` cuando GTA V esté cerrado; `ecocore.db` no se toca.

## Checklist de verificación real en GTA V (14 escenarios)
1. Accidente leve con un coche: `eco scene backup tow` → grúa real, no patrulla.
2. Accidente grave: `ems` → ambulancia; `fire` → bomberos.
3. Accidente múltiple: dos servicios a la vez sin repetir voz en el mismo incidente.
4. Heridos: frases de triaje coherentes con el estado.
5. Atrapados: bomberos + excarcelación.
6. Incendio: Bomba-07, fuego activo/controlado/extinguido.
7. Atropello: policía + 112.
8. Fallecido: solo entonces frases de fallecimiento; `forensics` → funeraria/levantamiento.
9. Persecución: Zeta- con frases de fuga a pie.
10. Multiservicio: policía + bomberos + ambulancia + grúa a la vez (máx. 6 vehículos / 14 peds).
11. Grúa: coche enganchado y vía despejada.
12. Ambulancia: llegada, triaje, traslado.
13. Sesión larga >=45 min: sin repetición en las últimas 8 frases, sin saturación de audio.
14. Retirada/cierre limpio: todos los vehículos/peds eliminados; sin atascos; `EcoStations` F6 y `EcoRadio` F7 no chocan.
- Modelos `ambulance`, `firetruk`, `towtruck`, `towtruck2`, `flatbed`, `romero`, `speedo`: NO VERIFICADOS offline.
- `CharlaLSAI` multivoZ y `EcoAudioMixer` (ducking/PTT): NO VERIFICADOS en juego.

## Rollback por fase
- F1: ver arriba (copiar backup `_backup_audio_master_pre_opt_20261227`).
- F2/F3/F5: `git checkout 040eb9a -- <archivo>` o borrar archivos nuevos; en `LspdfrBridgeImpl` restaurar `040eb9a`. Quitar `audio\*.wav`.
- F4: borrar `tools\voice_gen\` (no hay binarios).
- F6: restaurar `_backup_CharlaLSAI_pre_fix_20261227\src` y `scripts\CharlaLSAI.dll.disabled` + `CharlaLSAI.ini`.

## Cierre de auditoría (27-12-2026, continuación)

### Paso 1 — Fixes de auditoría aplicados
- A-01/A-02 (mezclador): `EcoAudioMixer.OnCueEnded` ya no existe; `CueProvider.Read()` solo encola en `ConcurrentQueue<CueProvider>`. `Tick()` (hilo principal) drena, libera cada `WaveFileReader`, promociona la cola y arranca proveedores. `Dispose()` para/suelta `WaveOutEvent` fuera de locks del callback.
- A-03/A-04 (FSM): `Dispatch()` deja el incidente en `Dispatched`; `MarkEnRoute()` o `Watchdog(speed>=1)` pasa a `EnRoute`. El atasco (`<1 m/s`: reroute 10 s, relocate 35 s) solo se evalúa en `EnRoute`/`Departing`. `Departing` caduca a los 90 s (`depart_timeout`) y libera cupo. `Completed`/`Failed` salen de `_active` a un historial acotado de 64; `ActiveCount` solo cuenta vivos.
- A-05 (UltimateBackup): `RequestBackup` intenta `UltimateBackup.API.Functions.callAmbulance()`/`callFireDepartment()` por reflexión para `Ambulance`/`Firetruck`; si falla o no está, usa el nativo LSPDFR y lo registra en el log. `Tow`/`Roadside`/`Forensics` siguen con `StopThePed.callTowService()`/`callCoroner()`.
- A-06/A-07 (CharlaLSAI, C# 5): `CharlaSpeechWinRT.cs` sintetiza en `ThreadPool` con generación y `Task.Result`; no bloquea el `Tick`; `StopWinRtSpeech()` ya no pone `Voice = null`; stream anterior se libera solo tras `Stop()`. `TalkKey=LAlt+T` (sin colisiones en los `.ini` del juego; Alt comprobado con `GetAsyncKeyState`). `PedProfile.Gender` (M/F) se guarda como campo 11 y cae a `Pitch < 0` en perfiles viejos. `CharlaLSAI.dll.disabled` recompilado con `csc.exe` (exit 0); sigue desactivado y el INI del juego actualizado a `LAlt+T`.
- A-10 (DSP/3D/cola): `EcoAudioScheduler.Tick()` devuelve la lista de cues a arrancar; `AudioSpatial.Compute3D()` calcula atenuación y paneo; `EcoAudioMixer.PlayCue3D()` usa `PanningSampleProvider`; filtros paso-banda reales con `BiQuadFilter` en Dispatch (300–3400 Hz), Critical (280–3100 Hz) y Ambient (350–3600 Hz). `AvoidOverlap` existe en el planificador y queda desactivado por defecto (documentado) para no pelear con `ComunicacionTacticaES.dll`.

### Paso 2 — FASE 4 (Piper + banco multivoz)
- Modelos oficiales `es_ES` reales: `es_ES-sharvard-medium` (76,7 MB, 2 hablantes), `es_ES-davefx-medium` (63,1 MB), `es_ES-carlfm-x_low` (20,6 MB). Fuente: release `k2-fsa/sherpa-onnx` tag `tts-models` (espejo oficial de `rhasspy/piper-voices`) porque el CDN de Hugging Face está bloqueado por DNS en este equipo. `mls_10246`/`mls_9972` NO existen en `es_ES` (solo `es_MX`); se sustituyeron sus 2 roles por sharvard y davefx.
- Piper: el binario `piper_windows_amd64.zip` 2023.11.14-2 falla con 0xC0000409 en este CPU; se usa el paquete oficial PyPI `piper-tts` (misma familia rhasspy) en CPU.
- F0 medido (autocorrelación, muestra "Central 112, unidad en camino, cambio."): sharvard spk0 129,0 Hz (M), sharvard spk1 207,8 Hz (F), davefx 122,1 Hz (M), carlfm 116,8 Hz (M). WinRT: Pablo 146,8 Hz (M), Laura 192,8 Hz (F), Helena 162,4 Hz (valor límite del estimador; metadato `VoiceGender.Female`). `gender_verified = acoustic_f0` / `winrt_voice_gender`; falta confirmación de oído.
- `generate_voices.py`: SHA-256 determinista, asignación explícita opcional (`speaker_id`/`gender`/`role`), cuota WinRT, manifiesto ampliado (sha256, motor, modelo/voz, dsp, rms, peak, silencios) y `--check-out` estricto.
- `phrases_es_es.json`: 210 frases (police 49, fire 35, ems 49, forensics 42, tow 35), 7 por intent.
- `PiperTtsProvider` y `WinRtOneCoreTtsProvider` en `src/EcoVoiceAI/PiperTtsProvider.cs`: worker con timeout, caché LRU 200 MB por SHA-256, degradación limpia.
- Banco generado en `audio/voices_es_es/` (ignorado por Git; `deploy.ps1` lo copia a `EcoSystem\audio\voices_es_es`).

### Estado honesto de lo NO cerrado
- FASE 5 sigue parcial: NO se crearon los recursos `EcoComms` ni `EcoEmergencyDispatch` (spawner RAGE, SQLite de incidentes, pestaña EcoMDT). Solo existen los contratos puros y los eventos/FSM ya descritos.
- `EcoAudioMixer.PlayCue3D` no está expuesto aún en `ILspdfrBridge`; no hay llamada en juego.
- Commit Git limpio incluido en este cierre (ver `git log -1`); el despliegue se hace solo si `GTA5.exe` está cerrado y con backup previo.

### Rollback rápido
- Mezclador/FSM/proveedores: `git checkout -- src/EcoCore.API/AudioContracts.cs src/EcoCore.API/OperationsContracts.cs src/EcoCore.Plugin/EcoAudioMixer.cs src/EcoCore.Plugin/LspdfrBridgeImpl.cs src/EcoVoiceAI/PiperTtsProvider.cs tests/EcoCore.Tests/OperationsPhaseTests.cs`.
- CharlaLSAI: restaurar desde `_backup_CharlaLSAI_pre_fix_20261227` y volver `TalkKey=F12` si se pide.
- Banco: borrar `plugins\LSPDFR\EcoSystem\audio\voices_es_es`; no afecta a `scanner`, `ComunicacionTacticaES` ni `StopThePed`.
