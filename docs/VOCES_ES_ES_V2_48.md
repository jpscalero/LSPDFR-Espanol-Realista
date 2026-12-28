# Banco de voces es-ES v2 (48 voces reales) y diálogos multi-servicio

Fecha: 2026-12-28

## Estructura

- `tools/voice_gen/voices_roster_v2.json`: reparto de 48 voces únicas (6 dispatch_112, 14 police, 8 fire, 8 ems, 6 forensics, 6 tow) con `speaker_id`, perfil DSP, exageración base y descripción para Qwen3-TTS VoiceDesign.
- `tools/voice_gen/generate_cast_refs.py`: genera las 48 semillas (`tools/voice_gen/cast_refs/<speaker_id>.wav`) con `Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign` (instruct castellano peninsular) y escribe `cast_report.json` (F0, duración, similitud MFCC entre voces del mismo servicio).
- `tools/voice_gen/generate_bank_v2.py`: genera `audio/voices_es_es_v2/` con `ResembleAI/Chatterbox-Multilingual-es-es` (checkpoint es-ES), 2 tomas por turno para permitir bloqueo de voz por rol e incidente y rotación entre incidentes. `--check-out` valida formato (24 kHz/16-bit/mono), RMS -15.2 dBFS, peak <= -1.0 dBFS, silencios y hashes.
- `src/EcoComms/data/dialogues_es_es.json`: 20 matrices x 4 variantes (80 conversaciones, 376 turnos), 3-8 turnos por conversación, pausas 550-1850 ms, emoción por turno, sin códigos `10-`.
- `tools/voice_gen/phrases_es_es_v2.json`: 40 frases unitarias de respaldo (intents compatibles con EcoComms).
- `src/EcoComms/EcoDialogueRunner.cs`: motor de cola, `VoiceCastingLock`, LRU=12, cooldown por (incidente, matriz), coherencia de fallecido y barge-in de `Critical` con `StopBus(Dispatch)`.
- `src/EcoCore.Plugin/EcoAudioMixer.cs`: DSP por perfil (`radio_room`, `police_vhf`, `police_air`, `fire_vhf`, `ems_vhf`, `telephone_internal`, `telephone_commercial`), cola de squelch, rotor, ambiente de carretera y `StopBus`.
- `src/EcoCore.Plugin/StopThePedEventsBridge.cs`: enlaza por reflexión los eventos reales de `StopThePed.API.Events` (delegados sin parámetros) y publica `EmergencyDialogueEvent`.

## Comandos de consola (RPH)

- `eco dialogue mva_extrication`
- `eco dialogue death_forensics_lecr` (fuerza `PedIsDead=true` para la prueba)
- `eco dialogue full_multi_agency_fatal`
- `eco dialogue tow_heavy_blocked_road`
- `eco dialogue pol_officer_panic`

## Configuración desplegada (`EcoSystem\Resources\EcoComms\config.json`)

```json
{
  "voiceBankPath": "audio/voices_es_es_v2",
  "dialogueLocale": "es_es",
  "dynamicTtsEnabled": false
}
```

## Rollback

- Volver al banco antiguo: cambiar `"voiceBankPath"` a `"audio/voices_es_es"` (el banco `audio\voices_es_es\` no se modifica) o copiar el `config.json.bak_*` de la carpeta de backup.
- Reactivar `ComunicacionTacticaES`: borrar/renombrar `plugins\LSPDFR\ComunicacionTacticaES.dll.disabled` a `.dll` (hay copia en `EcoSystem\backups\disabled_CTES_*\`).

## Red en este equipo

`us.aws.cdn.hf.co` resuelve a `0.0.0.0` (bloqueado). Los modelos se descargaron de `hf-mirror.net` (Chatterbox base + es-ES) y de ModelScope (Qwen3-TTS VoiceDesign) con `download_chatterbox.sh` y `download_qwen_modelscope.sh`.
