# PROMPT v0.4.0 — Motor concatenativo PCM Overlap-Add, matrículas NATO, cruces viales y multi-agencia

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **26–34 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.4.0`** sobre la base verde de la versión anterior (`v0.3.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.3.0` cerrada (auditoría sin hallazgos) y línea base verde.
- `AudioQueueManager` con `StitchedGroupSampleProvider` estable (partial-EOF correcto).

## Objetivo

Sustituir la concatenación por segmentos con huecos por un motor **`PhraseStitcherEngine : ISampleProvider`** que empalma micro-clips con *overlap-add* (ventana de Hann de 6 ms) a 24000 Hz homogéneo, vocaliza matrículas reales, detecta cruces viales y enruta voz/indicativos por jurisdicción.

## Entregables

- `PhraseStitcherEngine.cs`: lee WAV con `WaveFileReader` a `float[]`, remuestrea (32000/44100/24000 → 24000 Hz, interpolación lineal/cúbica sin asignaciones repetidas) y aplica empalme *overlap-add* sin `GameFiber.Sleep` entre piezas.
- Sub-banco de ~95 micro-clips ultracortos: dígitos `0–9`, alfabeto policial españolizado `A–Z` (Adam/Boy/Charles…), conectores (`con`, `cruce con`, `matrícula`, `alerta de`, `Central Sheriff`, `Central Patrulla Estatal`) generados con `tools/audio/build_tactica_audio_es.py` + DSP y registrados en los contratos de QA.
- Vocalizador de `vehicle.LicensePlate` al `OnVehicleLookedUp` o al iniciar persecución, con ritmo natural agrupado (*dígitos + bloque NATO + dígitos*) para placas de 6–8 caracteres.
- Detector de intersecciones: sondeo a ±35 m sobre vectores ortogonales con `World.GetStreetName` (p. ej. “Bulevar Vinewood con Calle Alta”), reutilizando `LocationResolver` y la normalización de calles en español.
- `JurisdictionRouter`: LSPD Metro, LSSD Sheriff (Blaine County) y SAHP (autopistas) según `WorldZone.County` y tipo de vía.

## Pasos de implementación sugeridos

1. Diseña el contrato de `PhraseStitcherEngine` (entrada: lista de segmentos; salida: `ISampleProvider` mono 24000 Hz) y su relación con `AudioQueueManager`/ducking.
2. Implementa remuestreo y ventana de Hann con búferes reutilizados (cero asignaciones por `Read`); respeta la regla de NAudio: marca fin al devolver `read < count`.
3. Genera y valida el banco de micro-clips (`verificar_realismo_final.py` 0/0/0/0 con el nuevo banco incluido; actualiza el recuento esperado de WAV y las referencias C#).
4. Implementa vocalización de placas y cruces; añade fallback seguro si falta un clip (no silencio colgado, loguear una vez).
5. Implementa `JurisdictionRouter` con configuración en INI (`Config.cs` + plantilla en `templates/ini/`).
6. Tests y harness real con NAudio real, incluyendo WAV de 16/24/32/44.1 kHz.

## Tests obligatorios

- Continuidad espectral: `Δamp < 0.02` en cada frontera de empalme, medido por script sobre las mezclas generadas.
- Placas de 6–8 caracteres (alfanuméricas, con ceros y letras ambiguas O/0, I/1) → secuencia de clips correcta y sin pausas rígidas.
- Intersecciones y jurisdicción con entradas reales y hostiles (calles vacías, `null`, nombres en inglés y en español).
- Fuzz ≥200 000 entradas sobre el parser de placas/cruces; soak ≥60 s de stitching continuo sin crecimiento de memoria.

## Criterios de aceptación (Quality Gate de `v0.4.0`)

- Transición espectral continua sin clics.
- `verificar_realismo_final.py` 0/0/0/0 con todo el banco nuevo.
- Vocalización íntegra de placas de 6–8 caracteres.
- 0 asignaciones por `Read` en el hot path (comprobado con contador de GC).

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Cuidado con fuentes de 16 kHz (Partners): el remuestreo debe ser correcto y probado.
- Una ventana de Hann mal normalizada puede causar *clipping* en el solape: valida pico ≤ 0.96.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.4.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
