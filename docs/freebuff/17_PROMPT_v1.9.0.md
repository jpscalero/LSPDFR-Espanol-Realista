# PROMPT v1.9.0 — Congestión de canal y coherencia del director

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **14–20 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.9.0`** sobre la base verde de la versión anterior (`v1.8.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.8.0` cerrada y verde.

## Objetivo

Que el canal se comporte como uno real cuando hay mucho tráfico: colas de espera, prioridad, límites y apagado automático si el rendimiento cae.

## Entregables

- `ChannelCongestionRegulator`: cola por canal con prioridad, *dwell* máximo y descarte por antigüedad.
- `CoherenceChecker`: contrasta cada mensaje con los incidentes activos antes de emitirlo.
- Apagado automático del director si el rendimiento baja del umbral (FPS/CPU), con aviso en el log.
- Métricas de carga de canal en `MetricsReporter` e informe `docs/AUDITORIA_DIRECTOR_v1.9.0.md`.
- Integración con `ScanListManager` y con el árbitro de audio (nunca más de una transmisión por canal).

## Pasos de implementación sugeridos

1. Modela la cola y la prioridad como lógica pura con reloj inyectable.
2. Implementa el `CoherenceChecker` contra la lista de incidentes activos.
3. Añade los límites, el descarte y el apagado por rendimiento.
4. Simula 24 h con carga alta y verifica que la cola no crece sin control.

## Tests obligatorios

- Simulación de 24 h: carga de canal dentro de ±15 % del objetivo.
- 0 mensajes incoherentes con los incidentes activos.
- CPU < 0,3 ms por tick en la simulación de carga máxima.
- Apagado automático verificado forzando el umbral de rendimiento.

## Criterios de aceptación (Quality Gate de `v1.9.0`)

- Carga de canal dentro de ±15 % del objetivo.
- Cero mensajes incoherentes.
- Cola acotada (tope y descarte por antigüedad) sin crecimiento de memoria.
- Apagado automático operativo y registrado.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Las emergencias reales (persecución/10-33) siempre saltan la cola.
- El apagado por rendimiento debe ser reversible y no dejar unidades ni audio colgados.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.9.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
