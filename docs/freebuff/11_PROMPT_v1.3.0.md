# PROMPT v1.3.0 — Comprensión de voz opcional (ASR) y demonio endurecido

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **20–28 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.3.0`** sobre la base verde de la versión anterior (`v1.2.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.2.0` cerrada y verde (demonio TTS operativo y con *fallback* probado).
- Verifica disponibilidad de `faster-whisper`/Vosk y su licencia. Si no hay modelo disponible, implementa el motor con un *backend* simulado y documenta cómo conectar el real.

## Objetivo

Permitir que el jugador dicte por micrófono una matrícula, una calle o una petición acotada y que el mod la entienda **sin conexión**, rechazando lo que no alcanza la confianza mínima en lugar de adivinar.

## Entregables

- `AsrEngine` dentro de `TacticaVoiceDaemon`: transcripción en español sobre gramática restringida (matrículas, calles del mapa, códigos `10-x`, palabras clave).
- `MicCapture`: captura por `WaveInEvent` a 16 kHz mono, con puerta de ruido y corte por silencio.
- `VoiceIntentParser`: transcripción → intención (`LeerMatricula`, `ConsultarCalle`, `PedirRefuerzo`) validada contra el mundo antes de ejecutar nada.
- Endurecimiento del demonio: handshake de vida cada 5 s, un único reinicio, cola acotada, sin bloqueo del hilo de juego.
- INI `[Voz]`: `AsrActivo`, `UmbralConfianza`, `TeclaPTT`.

## Pasos de implementación sugeridos

1. Define la gramática restringida y el formato de confianza; pruébala con audios pregrabados.
2. Implementa la captura y el transporte al demonio, con cancelación y *timeout*.
3. Implementa el parser de intenciones y la validación contra `RadioRealityBinder`/`Vehicle`/`World`.
4. Añade el endurecimiento (handshake, reinicio único) y las pruebas de caída del demonio.

## Tests obligatorios

- 100 dictados de matrícula pregrabados: ≥ 95 % correctos con voz clara; 0 acciones por debajo del umbral.
- Demonio caído, colgado o devolviendo basura: recuperación `< 3 s` con exactamente un reinicio.
- 0 ticks de `GameFiber` > 1,5 ms mientras el ASR procesa.
- Intención sobre matrícula inexistente o calle fuera del mapa: se rechaza y se registra, no se ejecuta.

## Criterios de aceptación (Quality Gate de `v1.3.0`)

- Umbral de confianza respetado (0 acciones por debajo).
- Recuperación del demonio `< 3 s` y sin huérfanos.
- Sin bloqueo del hilo de juego medido con contador de ticks.
- Cero crashes con micrófono ausente o sin permisos.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No abras el micrófono de forma permanente: captura solo mientras se mantiene la tecla PTT y libera el dispositivo al soltar.
- Nunca interpretes una transcripción como comando del sistema: la lista de intenciones es cerrada y se valida contra el mundo.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.3.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
