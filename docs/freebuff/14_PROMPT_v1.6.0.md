# PROMPT v1.6.0 — Operaciones conjuntas multi-patrulla y relevo AmbientAICallouts

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **28–38 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.6.0`** sobre la base verde de la versión anterior (`v1.5.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.5.0` cerrada y verde.
- Lee los INI/DLL reales de `AmbientAICallouts` (carpeta `AAIC`) para saber cómo se detectan sus incidentes; no los modifiques sin copia.

## Objetivo

Detectar cuándo llegas a un incidente AI ya activo y ejecutar el protocolo formal de relevo de mando, perímetros y escolta de convoyes, sin chocar con los audios nativos de AAIC.

## Entregables

- `JointSceneCoordinator`: detección de incidentes AI cercanos, protocolo de relevo (“2-Adam-12 entregando control de escena a 1-Lincoln-18”), sincronización de perímetros, asignación K-9 y escolta de convoyes a la Penitenciaría de Bolingbroke.
- Clips nuevos con DSP y QA 0/0/0/0; configuración por INI.

## Pasos de implementación sugeridos

1. Diseña el protocolo como máquina de estados (llegada → identificación → relevo → perímetro → cierre).
2. Implementa detección con radio de acción y *debounce* para no disparar múltiples veces por el mismo incidente.
3. Coordinación de audio: espera/cede según `GetIsAudioEngineBusy()` y el árbitro; prueba con AAIC activo.

## Tests obligatorios

- Escenas simuladas con 2+ patrullas AI: protocolo completo en orden correcto.
- 0 solapamientos con audios nativos de `AAIC\` (simulación de ocupación del motor de audio).
- Entidades que desaparecen a mitad de relevo.

## Criterios de aceptación (Quality Gate de `v1.6.0`)

- Protocolo completo verificado con 2+ patrullas.
- 0 colisiones con AAIC.
- QA 0/0/0/0.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No dupliques los avisos que AAIC ya emite: lo tuyo es el relevo, no el aviso de llamada.
- Limpia el estado del incidente si la escena se cancela.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.6.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
