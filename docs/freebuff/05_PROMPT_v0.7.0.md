# PROMPT v0.7.0 — Simulador NIMS/ICS de bomberos y medicina táctica (EMS)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **32–44 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.7.0`** sobre la base verde de la versión anterior (`v0.6.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.6.0` cerrada y verde.
- `EmsFireMonitor.cs` actual entendido (cooldowns, `alreadyArrived`, `AnnouncedOnScene/WrapUp`).

## Objetivo

Pasar de avisos sueltos a un Sistema de Comando de Incidentes real (`NimsCommandController`) y a un triaje médico con diferenciación de trauma (`MedicalTriageEngine`), incluyendo seguimiento del traslado al hospital.

## Entregables

- `NimsCommandController`: con ≥2 focos, vehículos pesados o múltiples heridos, `Máquina 7` establece puesto de mando y cede el mando a `Batallón 1`; sectores (Norte/Triaje/Perímetro Frío); corte de calles pedido a LSPD; refuerzos (`Escalera 4`, HazMat).
- `MedicalTriageEngine`: zona de impacto/tipo de daño (arma de fuego, accidente, quemadura/ahogamiento), exigencia de “Escena Segura” en tiroteos, informes clínicos específicos y `10-55` con preservación para Forense.
- Rastreador de traslado hospitalario (Pillbox Hill, Mount Zonah, Sandy Shores, Paleto Bay) hasta recepción y `10-8`.
- ~55 clips nuevos médicos/rescate/HazMat con DSP y QA 0/0/0/0.

## Pasos de implementación sugeridos

1. Modela la máquina ICS (estados, roles, transiciones) en `docs/` y como código puro con tests de tabla.
2. Implementa el triaje con clases de trauma ≥4 y reglas de seguridad de escena.
3. Implementa el rastreador de traslado con distancia dinámica y *timeouts* seguros (si la ambulancia queda atascada/destruida, cierra el ciclo sin fugas).
4. Revisa `_tracked` y cualquier diccionario nuevo: limpieza garantizada al terminar/invalidarse entidades.

## Tests obligatorios

- ≥4 tipos de trauma/escena diferenciados y verificados.
- Ciclo completo `Despacho → En Ruta → 10-97 → Triaje → Hospital/Forense → 10-8` repetido 10 000 veces sin crecimiento en `_tracked`.
- Entidades inválidas, ambulancia destruida, hospital inalcanzable.

## Criterios de aceptación (Quality Gate de `v0.7.0`)

- Diferenciación de trauma verificada (≥4 tipos).
- 0 fugas en `_tracked` tras 10 000 ciclos.
- QA 0/0/0/0 con los ~55 clips.
- Sin voces dobles con `AmbientAICallouts` ni LSPDFR nativo.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Las ambulancias aparcadas de ambiente no deben disparar el flujo (`alreadyArrived`).
- No bloquees el hilo esperando al hospital: máquina de estados por tick.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.7.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
