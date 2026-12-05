# PROMPT v0.6.0 — SceneRiskClassifier, Felony Stop y cadena de custodia (CaseLedger)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **24–32 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.6.0`** sobre la base verde de la versión anterior (`v0.5.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.5.0` cerrada y verde.
- Integración con `StopThePed` conocida (no pisarla).

## Objetivo

Evaluar el riesgo de una parada en tiempo real (0–100), escalar automáticamente a *Felony Stop* con `Score ≥ 75` y registrar cada incidente con un folio único `LS-YY-XXXX`.

## Entregables

- `SceneRiskClassifier` determinista: ocupantes, `Inventory.EquippedWeapon`, `IsStolen`, `Persona.Wanted`, franja nocturna, zona de alta criminalidad, ráfagas de disparos previas; pesos configurables por INI.
- Secuenciador *Felony Stop*: bloquea saludos rutinarios, prioridad `High`, solicita 2.ª patrulla, instruye luces largas y órdenes secuenciales de extracción.
- `CaseLedger` con `IncidentCaseID` (`LS-YY-XXXX`) verbalizado al cerrar custodia `10-15` y al pedir transporte/grúa; persistencia ligera (fichero JSON atómico) fuera del hilo de juego.
- ~40 locuciones nuevas con DSP y QA 0/0/0/0.

## Pasos de implementación sugeridos

1. Define la matriz de pesos y umbrales en un documento y en tests de tabla (valores límite 74/75).
2. Implementa clasificador y secuenciador como lógica pura; adaptadores Rage mínimos.
3. Implementa `CaseLedger` con escritura atómica (`File.Replace`/`Move`), IDs sin colisión ni siquiera con reinicios, y límite de tamaño/rotación.
4. Garantiza que paradas estándar (`Score < 75`) no solapan con `StopThePed`.

## Tests obligatorios

- Matriz de riesgo cubierta por pruebas deterministas (todas las combinaciones relevantes y bordes).
- IDs únicos tras 100 000 asignaciones y tras reinicio simulado; escritura atómica ante fallo a mitad.
- 0 solapamientos con `StopThePed` en simulación de paradas `Score < 75`.

## Criterios de aceptación (Quality Gate de `v0.6.0`)

- Clasificador 100 % determinista y cubierto.
- 0 colisiones de folio.
- 0 solapamientos con `StopThePed` en paradas estándar.
- QA 0/0/0/0.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- El año del folio debe derivarse de forma testeable (inyecta reloj) y no del `DateTime.Now` directo.
- La persistencia **nunca** en el `GameFiber`.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.6.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
