# PROMPT v0.3.0 — Cierre de verificación profunda (auditoría adversarial pendiente)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Duración orientativa de la versión: **60–120 min (solo verificación y corrección)**.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v0.3.0`** sobre la base verde de la versión anterior (`v0.2.0`).

## Prerrequisitos (comprueba antes de programar)

- `dist/ComunicacionTacticaES.dll` con `AssemblyVersion 0.3.0.0` y los comandos `.\dev.ps1 build/test/qa/doctor` en verde.
- Estado conocido de línea base: 113 aserciones C#, 31 tests Python, `qa` 0/0/0/0, `doctor` sin errores, 66 WAV de *Partners* procesados y 149 frases indexadas. Reconfírmalo; **no lo asumas**.
- Pendiente de la sesión anterior: **tres auditorías profundas no llegaron a ejecutarse** por agotarse la cuota. Esta versión consiste en ejecutarlas.

## Objetivo

`v0.3.0` ya está **implementada** (`TypedEventBus`, `CooldownMatrix`, *Token Bucket*, `SidechainDuckingProvider` −7 dB/75 ms, `StitchedGroupSampleProvider`, `MetricsReporter`, caché DSP de Partners, comandos F4). Tu misión es **encontrar y corregir todo fallo restante** mediante las tres auditorías del Prompt Maestro (sección 7) con una profundidad mucho mayor que las verificaciones previas, y repetirlas hasta que una ronda completa no encuentre ningún fallo.

## Entregables

- Informe de cada ángulo de auditoría (forense/despliegue, código+fuzz+soak+mutation, audio/herramientas/release) con evidencia literal.
- Correcciones + test de regresión para cada hallazgo CRÍTICO/ALTO/MEDIO.
- `dist/ComunicacionTacticaES.dll` reconstruida y desplegada (con copia de seguridad previa) y SHA-256 verificado entre repo e instalación.
- `CHANGELOG.md` con una sección “Endurecimiento tras auditoría” y entrada en `PROGRESO.md`.

## Pasos de implementación sugeridos

1. **Forense:** analiza `RagePluginHook.log` y registros rotados, `LSPD First Response.log`, minidumps y Visor de eventos buscando excepciones de `ComunicacionTacticaES`, `TypeLoadException`, `FileNotFoundException` de NAudio y duplicados XML. Indica explícitamente si GTA V se ejecutó desde el despliegue de `v0.3.0` o no.
2. **Integridad de despliegue:** hash de la DLL, INI, 131 WAV tácticos, plantillas y XML frente a `dist`/`templates`; busca DLL v0.2 residuales, copias `.bak` dentro de `Plugins\`, duplicados de `ComunicacionTacticaES`.
3. **Dependencias:** carga el ensamblado con `Assembly.ReflectionOnlyLoadFrom` y confirma que todas sus referencias resuelven (NAudio, NAudio.Core, NAudio.WinMM, LSPD First Response, RagePluginHook) y que **no** referencia `NAudio.Wasapi`.
4. **Conflictos de voz:** lee todos los INI de `Plugins\LSPDFR\` (chillLScallouts, AmbientAICallouts, DynamicDispatch, LSPDFRPartners, StopThePed, UltimateBackup…) y busca cualquier fuente que pueda duplicar voces; valida cada clave de `ComunicacionTacticaES.ini` contra `Config.cs`.
5. **Código línea a línea** de todos los `.cs`; compila con `/warnaserror /warn:4`; **fuzz ≥200 000** entradas por función pura (`NormalizeKey`, `NormalizeSpanishStreetKey`, `FormatStreetES`, `TranslateZoneES`, `HeadingToSpanish`, parseo INI, escape JSON, `CooldownMatrix`, `TokenBucketLimiter`, selección en `TransmissionLibrary`).
6. **Soak ≥60 s** de `AudioQueueManager` + `SidechainDuckingProvider` con NAudio real y `WaveOutEvent` a volumen 0: productores concurrentes, `ClearAllPending`, `Dispose` a mitad de reproducción, WAV corruptos/truncados/8-bit/estéreo/44.1 kHz; verifica `ActiveCount → 0`, handles y memoria estables, `Dispose` idempotente.
7. **Mutation testing** manual en copias temporales: 10–15 mutantes (invertir un `<`, quitar un lock/guard, cambiar un cooldown). Lista los supervivientes y añade tests que los maten.
8. **Audio:** analiza numéricamente los 131 WAV tácticos, los 66 de Partners (frente a su backup raw: idempotencia, SNR, recorte) y una muestra amplia del scanner (pico, RMS/LUFS, clipping, DC, silencios, clics, diferencias de nivel entre bancos).
9. **Herramientas y release:** scripts Python con WAV hostiles (vacío, 1 muestra, estéreo, 24-bit, float, `WAVE_FORMAT_EXTENSIBLE`, chunks `LIST/fact`, rutas con espacios/acentos), `PYTHONWARNINGS=error`, `python -X dev`; instalador/restore/doctor en GTA V *mock*; coherencia de versión y enlaces; reproducibilidad de dos builds seguidos.
10. Corrige, reconstruye, repite el Quality Gate y **vuelve a lanzar los tres ángulos** hasta una ronda limpia.

## Tests obligatorios

- Un test de regresión por cada defecto corregido (C# y/o Python).
- Harness real `RealVerify` (NAudio real + WAV reales + 200 ciclos de concurrencia + `WaveOutEvent`) debe volver a pasar tras cada cambio.

## Criterios de aceptación (Quality Gate de `v0.3.0`)

- Ronda final de auditoría con **0 hallazgos CRÍTICO/ALTO/MEDIO** en los tres ángulos.
- `.\dev.ps1 test` completo en verde, `qa` 0/0/0/0, `doctor` 0 errores/0 avisos.
- 0 warnings de compilación con `/warn:4` en el código del plugin.
- Informe que declare honestamente que la ejecución **dentro de GTA5.exe** no se ha verificado, si es el caso.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- No “mejores” el DSP ni cambies voces en esta versión: solo corrige defectos y amplía pruebas.
- No modifiques la instalación real de GTA V sin copia previa.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v0.3.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
