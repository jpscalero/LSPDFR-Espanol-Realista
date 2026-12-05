# PROMPT v1.7.0 — Audio espacial binaural 3D, Tablet CAD DirectX y multi-agencia especializada

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **55–75 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.7.0`** sobre la base verde de la versión anterior (`v1.6.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.6.0` cerrada y verde.
- Confirma el mecanismo de render superpuesto disponible en RPH (`Game.RawFrameRender`/`Graphics`) y su coste real en FPS.

## Objetivo

Posicionar la voz de radio en el espacio según la física del escenario, añadir un HUD táctico ligero y ampliar a Guardia Costera, Guardabosques y NOOSE.

## Entregables

- `SpatialRadioEngine` (NAudio estéreo/HRTF simplificado): dentro de patrulla = centrado cálido; fuera con puerta abierta = direccional desde el altavoz del coche atenuado por distancia + portátil en solapa izquierda (`L −20 %`).
- Tablet CAD (`Graphics` de RPH): canal activo, tabla de unidades (`1-Lincoln-18`, `2-Adam-12`, `Ángel 1`, `Médico 12`, `Máquina 7`), último parte, alertas BOLO y última calle; activable por tecla; **sin I/O ni asignaciones por frame**.
- Agencias especializadas: Guardia Costera (Puerto Sur/Alamo Sea), Guardabosques (Mount Chiliad/Raton Canyon) y asaltos SWAT/NOOSE con clips y protocolos.

## Pasos de implementación sugeridos

1. Implementa la matemática espacial como librería pura (vectores, pan, atenuación, filtro de oído) con tests numéricos.
2. Implementa el HUD con *texto pre-formateado* y *dirty flags*; mide coste por frame.
3. Añade agencias y clips; actualiza `JurisdictionRouter` y la tabla CAD.
4. Prueba resoluciones 1080p/1440p/4K con cálculo de layout independiente de la resolución.

## Tests obligatorios

- Posicionamiento estéreo validado con vectores 3D (izquierda/derecha/detrás/distancia, puerta abierta/cerrada).
- Coste de render del HUD `< 0.5 ms/frame` (medido o estimado con benchmark de la lógica de layout; di cuál).
- Sin parpadeo: el layout es estable entre frames (test de idempotencia del layout).

## Criterios de aceptación (Quality Gate de `v1.7.0`)

- Overhead de render `< 0.5 ms/frame`.
- Zero flicker en 1080p/1440p/4K (por diseño y test de layout).
- Estéreo validado por test.
- QA 0/0/0/0 con los nuevos clips.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- El render corre en un callback distinto al `GameFiber`: no accedas a entidades Rage desde él; consume un *snapshot* inmutable.
- El audio espacial no debe volver a introducir doble voz: sigue pasando por el mismo grafo de ducking.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.7.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
