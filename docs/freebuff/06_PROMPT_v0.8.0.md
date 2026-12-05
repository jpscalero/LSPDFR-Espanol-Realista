# PROMPT v0.8.0 — Motor acústico DSP v4.0 en tiempo real (RF P25, túneles y Doppler)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **34–46 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.8.0`** sobre la base verde de la versión anterior (`v0.7.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.7.0` cerrada y verde.
- Grafo de audio NAudio estable (ducking, `Read` con la regla `read < count`).

## Objetivo

Mover el procesado RF a C# puro en tiempo real: `RfChannelProcessor : ISampleProvider` y un `SignalPropagationModel` con repetidores, interiores/túneles y suelo de ruido dependiente de la velocidad.

## Entregables

- `RfChannelProcessor`: biquad IIR de 4.º orden por perfil (`DispatchConsole`, `CarMobile`, `PortableAPX`, `HeliHeadset`), compresor *look-ahead* y saturador asimétrico; coeficientes precalculados, **0 asignaciones por `Read`**.
- `SignalPropagationModel`: 4 repetidores virtuales (Mount Chiliad, Vinewood Hills, Maze Bank, Paleto Ridge), cota Z, interior (`GET_INTERIOR_FROM_ENTITY`), obstrucción; bajo umbral de SNR introduce *dropouts* IMBE de 18–32 ms + ruido calibrado y frase “señal entrecortada…”.
- Piso paramétrico de sirena/viento/Doppler modulado por la velocidad de la unidad emisora, sin multiplicar ficheros.
- Validación espectral automatizada (script Python) y benchmark de CPU.

## Pasos de implementación sugeridos

1. Implementa y valida cada filtro con respuesta en frecuencia comparada contra `scipy.signal` (tolerancia documentada).
2. Implementa compresor y saturador; prueba estabilidad numérica (sin NaN/denormales; añade *flush-to-zero* manual si procede).
3. Implementa el modelo de propagación con interfaz inyectable de mundo (testeable sin GTA).
4. Integra en el grafo antes del ducking; ajusta ganancias para mantener RMS y pico dentro del estándar.

## Tests obligatorios

- Respuesta en frecuencia vs referencia SciPy en los 4 perfiles.
- Entradas hostiles: silencio, DC, impulso, ruido blanco a plena escala, NaN/Infinity.
- Benchmark: CPU `< 1.2 %` de un núcleo a 24000 Hz mono; `|sample| ≤ 0.96` siempre.

## Criterios de aceptación (Quality Gate de `v0.8.0`)

- CPU de `RfChannelProcessor` `< 1.2 %` de un núcleo.
- 0 clipping (`|sample| ≤ 0.96`).
- Validación espectral automatizada en verde.
- Soak ≥60 s sin crecimiento de memoria ni NaN.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Los *dropouts* aleatorios deben usar un RNG con semilla inyectable para que los tests sean deterministas.
- Cuidado con el orden RF → ducking: no dupliques ganancia.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.8.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
