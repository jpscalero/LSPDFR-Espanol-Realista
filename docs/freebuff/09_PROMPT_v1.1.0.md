# PROMPT v1.1.0 — PTT único inteligente (UnifiedPTT) + bus IPC multi-plugin

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **24–32 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.1.0`** sobre la base verde de la versión anterior (`v1.0.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.0.0` cerrada y verde.
- Documenta cómo interactúan hoy `GrammarPolice`, `DynamicDispatch` y `Partners` con teclas/PTT (lee sus INI; no los modifiques sin copia).

## Objetivo

Unificar el PTT en una sola tecla/botón con enclavamiento *half-duplex* real y un bus IPC para sincronizar el estado `MicBusy` entre componentes.

## Entregables

- `UnifiedPttArbiter`: captura de tecla/mando de baja latencia, *chirp* de apertura, *squelch* al soltar, enrutado por contexto/intención en `< 120 ms`.
- Enclavamiento *half-duplex*: mientras transmites, la recepción entrante se congela y se reanuda `180 ms` tras soltar.
- Bus IPC (`MemoryMappedFile` / `NamedPipe`) con protocolo versionado para `MicBusy`.
- Plantillas INI y documentación de integración con los plugins externos (sin romper su configuración).

## Pasos de implementación sugeridos

1. Diseña el protocolo IPC (mensajes, versionado, *heartbeat*, tiempos de expiración) y el modelo de concurrencia (qué hilo escribe/lee).
2. Implementa el árbitro como máquina de estados pura con reloj inyectable; luego el hook real.
3. Implementa IPC con tolerancia a procesos que mueren (libera recursos, *timeouts*).
4. Pruebas de concurrencia agresivas con pulsaciones muy rápidas.

## Tests obligatorios

- Latencia de enganche PTT `< 25 ms` medida en el harness.
- 0 colisiones TX/RX bajo ≥100 000 pulsaciones aleatorias rápidas (simuladas).
- IPC: mensajes corruptos, cliente que muere, doble servidor, versión incompatible.

## Criterios de aceptación (Quality Gate de `v1.1.0`)

- Latencia PTT `< 25 ms`.
- 0 colisiones de audio TX/RX.
- IPC robusto frente a fallos.
- Sin regresión en anti-doble-voz (sección 4.10 del Prompt Maestro).

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No instales hooks globales de teclado que puedan afectar a otras aplicaciones: limita el alcance al proceso del juego.
- Los nombres de objetos IPC deben ser únicos por sesión/usuario y liberarse en `Finally()`.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.1.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
