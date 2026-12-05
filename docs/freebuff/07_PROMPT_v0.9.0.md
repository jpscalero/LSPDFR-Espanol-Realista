# PROMPT v0.9.0 — Endurecimiento de producción: soak 4 h, zero-allocation y watchdog

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **22–30 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.9.0`** sobre la base verde de la versión anterior (`v0.8.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.8.0` cerrada y verde.

## Objetivo

Eliminar asignaciones en *hot paths*, recuperar automáticamente de desconexiones del dispositivo de audio y demostrar estabilidad con un simulador de estrés fuera de GTA.

## Entregables

- Zero-allocation en `MonitorLoop`, `TickPursuitTelemetry`, `TickGunfire` y demás ticks: `ArrayPool<float>`, listas cacheadas, comparaciones ordinales sin `ToLowerInvariant()` innecesarios.
- `HealthWatchdog`: detecta bloqueo/cambio de driver (Bluetooth/USB en caliente) y reinicializa `WaveOutEvent` de forma segura sin colgar `GameFiber`.
- Harness `StressHarness` (fuera de GTA) con 10 000 eventos sintéticos en ráfaga (persecuciones + incendios + desconexiones + llamadas concurrentes) y medición de RAM/GC/handles.

## Pasos de implementación sugeridos

1. Perfila asignaciones por tick con `GC.GetAllocatedBytesForCurrentThread`-equivalente en .NET Framework (usa `GC.CollectionCount` y `GC.GetTotalMemory`) y lista las fuentes.
2. Elimina asignaciones una a una verificando con el harness; mantén legibilidad.
3. Implementa el watchdog con detección de `PlaybackStopped` inesperado y *timeouts* de `Play()` en hilo dedicado.
4. Ejecuta el soak (≥60 s en CI local; documenta cómo ejecutar 4 h y ejecútalo ≥15 min si es posible).

## Tests obligatorios

- 10 000 ciclos de estrés con delta de memoria `< 2 MB` y 0 excepciones no controladas.
- Desconexión/reconexión simulada de salida de audio con recuperación correcta y 0 *deadlocks* (`Join` con timeout).
- Handles y threads estables antes/después (`Process.HandleCount`, `Process.Threads.Count`).

## Criterios de aceptación (Quality Gate de `v0.9.0`)

- Delta de memoria `< 2 MB` en 10 000 ciclos.
- 0 excepciones.
- Reconexión simulada exitosa.
- Tick medio `< 1.5 ms`.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No ocultes errores con `catch {}` vacíos: registra una vez con *rate-limit* de log.
- Verifica que `Finally()`/`Unload` detiene todos los hilos (incluido el del watchdog).

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.9.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
