# PROMPT v1.4.0 — Simulador psicológico de sospechosos y testigos (PedMindState)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **34–44 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.4.0`** sobre la base verde de la versión anterior (`v1.3.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.3.0` cerrada y verde.
- Puntos de integración con `StopThePed`, `PR` (Policing Redefined) y `NPCI` identificados leyendo sus APIs/INI reales.

## Objetivo

Dar a cada ped interactuado un estado psicológico persistente y detectar contradicciones entre sus declaraciones y los hallazgos reales.

## Entregables

- `PedMindStateEngine`: vector de 5 ejes (`Cooperación`, `Nerviosismo`, `Intoxicación`, `Hostilidad`, `SolidezCoartada`) + registro de hechos declarados; núcleo puro y determinista (semilla inyectable).
- Detector de contradicciones (p. ej. “no llevo nada ilegal” + contrabando hallado) que selecciona réplicas coherentes con el perfil.
- Banco de réplicas y adaptadores con los plugins externos de forma **opcional y tolerante a su ausencia**.

## Pasos de implementación sugeridos

1. Diseña el modelo (rangos, dinámica temporal, efectos) en `docs/` con ejemplos numéricos.
2. Implementa motor y detector con tests de tabla.
3. Escribe la batería de **50 escenarios** (ebrio, armado, inocente nervioso, evasivo, colaborador…) con aserciones de coherencia.
4. Integra con la cola de audio y respeta el anti-overlap.

## Tests obligatorios

- 50 escenarios simulados con **0 frases incongruentes**.
- Propiedades: ejes siempre en rango, determinismo con semilla, monotonía donde corresponda.
- Fuzz del registro de hechos (≥200 000 secuencias aleatorias de declaraciones/hallazgos).

## Criterios de aceptación (Quality Gate de `v1.4.0`)

- 0 incongruencias en 50 escenarios.
- Motor puro sin dependencias de Rage.
- Funciona (degradado) sin los plugins externos instalados.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No inventes APIs de plugins externos: lee sus DLL/INI reales o desactiva la integración.
- Evita contenido ofensivo/sensible en las réplicas; mantén tono profesional de simulación policial.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.4.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
