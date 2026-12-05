# PROMPT v0.5.0 — FSM táctica de persecución (7 estados) y analizador cinemático

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **30–40 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.5.0`** sobre la base verde de la versión anterior (`v0.4.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.4.0` cerrada y verde.
- Eventos de persecución ya existentes en `Main.cs` (`OnPursuitStarted`, `TickPursuitTelemetry`) conocidos y cubiertos por tests.

## Objetivo

Implementar `PursuitTacticalFSM` con histéresis garantizada y un `KinematicTelemetryAnalyzer` que detecte maniobras PIT, neumáticos reventados y coordine roles de unidades secundarias, más `CompanionTacticalSync`.

## Entregables

- `PursuitTacticalFSM`: `Idle → Initiated → RollingVector → HighSpeedEscalation → TacticalAuthorized → FootBailoutSearch → VisualLostGrid → Code4Resolved` con *timers* de permanencia mínimos y guardas de transición; código puro, sin dependencia de Rage (inyectable y testeable).
- `KinematicTelemetryAnalyzer`: ventana Δt=500 ms; aceleración, ángulo de deriva y distancia a patrullas AI (`World.GetAllVehicles()` a 100 m); PIT (`HasBeenDamagedBy` + cambio brusco de guiñada) vs choque fortuito; `Vehicle.Wheels[i].Burst`.
- Asignación de roles por radio cuando hay ≥2 patrullas detrás; `CompanionTacticalSync` para compañero en patrulla.
- ~45 clips tácticos (PIT, púas, flancos, ponchallantas) con DSP y QA 0/0/0/0.

## Pasos de implementación sugeridos

1. Dibuja el diagrama de estados (en `docs/`) con tabla de transiciones, guardas y tiempos mínimos.
2. Implementa la FSM pura + tests de tablas de transición (incluyendo transiciones prohibidas y rebote rápido).
3. Implementa el analizador cinemático sobre una interfaz `IVehicleSnapshot` (stubs en tests; adaptador real en `Main.cs`).
4. Conecta la FSM al `TypedEventBus` con `CooldownMatrix` por (categoría, subtipo, prioridad) para evitar repetición.
5. Genera clips, ejecuta QA y harness real.

## Tests obligatorios

- Simulación de transiciones vehículo/a pie/PIT/pérdida visual/Code4 con histéresis (sin oscilación Estado A↔B en 10 000 pasos aleatorios con ruido).
- Detección PIT vs colisión fortuita con trazas sintéticas; `Burst` de neumáticos.
- 0 excepciones `InvalidHandle` con entidades inválidas simuladas a mitad de persecución.

## Criterios de aceptación (Quality Gate de `v0.5.0`)

- 0 bucles repetitivos en la FSM (histéresis demostrada).
- Tests de transición completos en verde.
- 0 `InvalidHandle` en simulación.
- Tick medio `< 1.5 ms` (benchmark en harness).

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No consultes `World.GetAllVehicles()` cada tick: cachea y refresca por ventana.
- El estado `Code4Resolved` debe limpiar todos los cooldowns/colas de la persecución anterior.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.5.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
