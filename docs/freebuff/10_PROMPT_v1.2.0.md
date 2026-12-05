# PROMPT v1.2.0 — Motor TTS offline (TacticaVoiceDaemon: ONNX + gramática procedural)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **40–54 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.2.0`** sobre la base verde de la versión anterior (`v1.1.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.1.0` cerrada y verde.
- Verifica herramientas locales disponibles (Python, `onnxruntime`, modelos Piper/Kokoro). **No descargues nada sin dejar claro origen/licencia**; si no hay red o modelos, implementa el demonio con un *backend simulado* y documenta cómo conectar el real.

## Objetivo

Añadir un demonio local independiente que sintetice voz neuronal offline en español neutro, con *fallback* transparente al banco WAV y un motor de frases (`ProceduralRadioGrammar`) para lo que el banco no cubre.

## Entregables

- `TacticaVoiceDaemon` (proceso local): TTS ONNX multi-locutor (Piper/Kokoro) y comunicación por `NamedPipe` con *streaming* PCM hacia `RfChannelProcessor`.
- Cliente C# asíncrono con *watchdog* de latencia: si la inferencia supera `320 ms`, *fallback* automático al WAV pre-renderizado en `< 50 ms`, sin congelar el juego.
- `ProceduralRadioGrammar`: huecos de unidad, calle, código y hora, con validación de cada hueco antes de sintetizar.
- Caché LRU de audio generado (SHA-256) con límite de tamaño.
- Ciclo de vida del proceso: arranque bajo demanda, handshake de vida y cierre al descargar el plugin.

## Pasos de implementación sugeridos

1. Define el protocolo del pipe (peticiones, cancelación, *streaming*, errores) y pruébalo con un demonio simulado.
2. Implementa el cliente con reintentos acotados, cancelación y aislamiento total del hilo de juego.
3. Implementa el demonio real y el pipeline TTS → DSP (reutiliza perfiles de `audio_dsp_v3.py`) → streaming.
4. Implementa la gramática procedural con semillas inyectables y revisa la fonética de nombres propios.

## Tests obligatorios

- TTFB `< 220 ms` con caché frío y `< 12 ms` en LRU (cifras reales reportadas, sin maquillar).
- Fallo simulado del demonio (kill, pipe roto, respuesta lenta, basura) recupera en `< 50 ms`.
- Gramática: ≥10 000 frases generadas sin placeholders sin resolver, sin caracteres de control y sin repetición consecutiva.

## Criterios de aceptación (Quality Gate de `v1.2.0`)

- TTFB cumplido o desviación documentada con evidencia.
- Recuperación ante fallo `< 50 ms` sin cuelgue.
- Consumo acotado (CPU/VRAM) documentado.
- Cero crashes con el demonio ausente (modo degradado = banco WAV).

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- El demonio es un proceso externo: gestiona su ciclo de vida (arranque, cierre, huérfanos) y nunca lo lances con privilegios elevados.
- Respeta licencias de modelos de voz y no incluyas modelos en el repo.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.2.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
