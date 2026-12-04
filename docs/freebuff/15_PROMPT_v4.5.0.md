# PROMPT v4.5.0 — Cerebro sistémico de ciudad (CityDispatchDirector)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Duración orientativa de la versión: **85–105 min**.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v4.5.0`** sobre la base verde de la versión anterior (`v4.0.0`).

## Prerrequisitos (comprueba antes de programar)

- `v4.0.0` cerrada y verde.

## Objetivo

Simular olas de actividad policial coherentes con la hora, el clima y el barrio, regulando la congestión de canal y haciendo que lo que oyes corresponda con lo que encuentras.

## Entregables

- `CityDispatchDirector`: generador de incidentes por franja horaria/clima/zona (carreras nocturnas en La Mesa, disturbios al cierre en Vinewood, colisiones con lluvia en autopistas…), con semillas y pesos configurables.
- Regulador de congestión de canal (las unidades esperan turno realista) integrado en el árbitro/`ScanListManager`.
- Vinculación con eventos reales de tráfico/patrulla para coherencia geográfica.

## Pasos de implementación sugeridos

1. Modela las curvas de actividad y la cola de incidentes como lógica pura con reloj/clima inyectables.
2. Implementa el regulador con límites (nunca más de 2 mensajes seguidos fuera de emergencia).
3. Pruebas de carga y balance con simulaciones de 24 h de juego.

## Tests obligatorios

- Simulación de ≥100 días de juego: la curva de tráfico radiofónico es equilibrada; nunca >2 mensajes consecutivos no urgentes.
- Coherencia geográfica: todo incidente cae en zonas reales (tabla de zonas del juego).
- Determinismo con semilla; sin crecimiento de memoria.

## Criterios de aceptación (Quality Gate de `v4.5.0`)

- Curva de tráfico equilibrada (límite de 2 consecutivos).
- Coherencia geográfica validada con zonas reales.
- Sin crecimiento de memoria en simulación larga.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Las emergencias reales (persecución/10-33) siempre tienen prioridad sobre el tráfico ambiental del director.
- No generes incidentes que el jugador no pueda atender si el mod `AmbientAI` ya los gestiona.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v4.5.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
