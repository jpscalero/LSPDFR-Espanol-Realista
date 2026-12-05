# PROGRESO — Estado de la ejecución por versiones

> Este fichero lo **actualiza el agente** tras cada paso importante para poder retomar el trabajo tras un corte de cuota/contexto.

## Estado actual

- Versión en curso: `v0.3.2` — **publicada** (parche de robustez: INI, callsign, posiciones inválidas, handles Rage y limpieza de spawns).
- Paso del protocolo: 9 (informe y estado).
- Última comprobación: 2026-12-05 — build `0.3.2` OK; `544` aserciones C#; `37` tests Python ejecutados (`36` verdes; `1` integración pendiente de instalar el DLL); QA integral 0 fallos y QA de realismo 0/0/0/0 sobre la instalación actual.
- DLL compilada: `dist/ComunicacionTacticaES.dll`, `158.208 B`, SHA-256 `fd8e60f35223da1a52c680848ab5ac990e6531e79b4e8527a3c0ce672d36fe28`. La copia instalada en GTA V sigue siendo `157.184 B` de `v0.3.1` hasta reemplazarla y reiniciar RPH.
- Release: `v0.3.2` con el DLL en `dist/`; los paquetes ZIP no se regeneraron en este paso.

> La diferencia entre `dist/` y la instalación es intencionada: no se escribe en la carpeta de GTA V sin autorización. El test Python de integración que compara ambos DLL queda pendiente hasta ese reemplazo.

## Versiones

| Versión | Estado | Auditoría final | Notas |
| :--- | :--- | :--- | :--- |
| `v0.3.2` | publicada | 0 CRÍTICO/ALTO/MEDIO en auditoría de código | 544 aserciones C#, 37 tests Python (36 verdes + 1 integración pendiente de instalar), QA 0/0/0/0 |
| `v0.3.1` | publicada | 0 CRÍTICO/ALTO/MEDIO tras correcciones | 530 aserciones C#, 37 tests Python, QA 0/0/0/0, doctor 0/0 |
| `v0.3.0` | cerrada | 0 CRÍTICO/ALTO/MEDIO tras correcciones | 509 aserciones C#, 37 tests Python, QA 0/0/0/0, doctor 0/0 |
| `v0.4.0` | pendiente | - | No iniciar hasta recibir su prompt |
| `v0.5.0` | pendiente | - | - |
| `v0.6.0` | pendiente | - | - |
| `v0.7.0` | pendiente | - | - |
| `v0.8.0` | pendiente | - | - |
| `v0.9.0` | pendiente | - | - |
| `v1.0.0` | pendiente | - | - |
| `v1.1.0` | pendiente | - | PTT único + IPC |
| `v1.2.0` | pendiente | - | TTS offline (ONNX) |
| `v1.3.0` | pendiente | - | ASR opcional y demonio endurecido |
| `v1.4.0` | pendiente | - | Psicología de sospechosos |
| `v1.5.0` | pendiente | - | 4 canales P25 + carrera SQLite |
| `v1.6.0` | pendiente | - | Operaciones conjuntas |
| `v1.7.0` | pendiente | - | Binaural 3D + tablet CAD |
| `v1.8.0` | pendiente | - | Director: carga de ciudad |
| `v1.9.0` | pendiente | - | Director: congestión y coherencia |
| `v2.0.0` | pendiente | - | Suite autónoma + SDK |

## Registro de decisiones y fallos

- **2026-12-05 — Parche v0.3.2 (robustez):** auditoría de código sobre `Config`, `RadioArrivalPoint`, `RadioRealityBinder`, `RadioUnitSpawner`, `EmsFireMonitor` y `Main`. Corregidos: desbordamiento del intervalo ambiental con INI hostil; callsign con controles o longitud arbitraria; peticiones de unidad con posición `(0,0,0)`; excepción de `Vehicle.IsValid()` que escapaba del binder; vehículo/ped huérfanos si el spawn fallaba a medias; tope real de 6 unidades (antes 7). `14` aserciones nuevas (`544` total). DLL `158.208 B`. No se ejecutó GTA V/RPH con la nueva DLL y la instalación sigue en `v0.3.1` a propósito hasta autorización. Esfuerzo estimado `8 h` (normal); real no instrumentado.

- **2026-12-05 — Presupuesto de parches:** los `X.Y.Z` se presupuestan por complejidad (4–6 h simple, 6–10 h normal, 10–16 h complejo) con desglose de diagnóstico, corrección, regresión, release y auditoría; más de 16 h o rediseño se convierte en menor. Cada parche anotará horas estimadas y reales. Los parches publicados antes de esta política (`v0.2.1`, `v0.2.2`, `v0.3.1`) no tienen horas medidas y no se reconstruyen a ojo. Sin cambios de código, DLL ni audio.

- **2026-12-05 — Hitos mayores reforzados:** `v1.0.0` y `v2.0.0` se reescriben con el doble de alcance que las releases menores. `v1.0.0` pasa a cubrir kernel hexagonal con test de arquitectura, menú F7 de seis páginas, configuración tipada con migración y presets, paquete de soporte, modo seguro, gobernador de rendimiento y release reproducible (80–110 h). `v2.0.0` cubre SDK declarativo con packs aislados y herramientas, `Auto-Localizer Watchdog` con rollback por hash, QA de localización, instalador 2.0, addon `.awc` opcional y certificación final (110–150 h). Acumulado: 625–847 h, con desglose de esfuerzo por bloque que suma exactamente las horas declaradas. Sin cambios de código, DLL ni audio.

- **2026-12-05 — Política de versiones:** `X.Y.Z` (parche) para correcciones o actualizaciones simples, rápidas o urgentes, publicables en cuanto aparece el error; `X.Y.0` (menor) para actualizaciones algo importantes; `X.0.0` (mayor) solo para hitos super importantes, reservados a `v1.0.0` y `v2.0.0`. Los parches no consumen hueco en la serie planificada de 17 releases ni obligan a renumerar. Documentada en `docs/ROADMAP.md` § 0.1, `CONTRIBUTING.md` § 4 y `00_PROMPT_MAESTRO.md` (paso 6). Sin cambios de código, DLL ni audio.

- **2026-12-04 — Numeración de una en una desde `v1.0.0` hasta `v2.0.0`:** por indicación del usuario, la serie planificada deja atrás los saltos de medio punto y pasa a `v1.0.0` → `v1.1.0` → `v1.2.0` → … → `v1.9.0` → `v2.0.0`. Para llegar a `v2.0.0` sin perder contenido, se dividen dos releases ya previstas en dos cada una: el motor de voz (`v1.2.0` TTS y `v1.3.0` ASR/demonio endurecido) y el director de ciudad (`v1.8.0` carga por hora/zona/clima y `v1.9.0` congestión y coherencia). Actualizados `docs/ROADMAP.md` (17 releases, mermaid, presupuesto de audio, estimaciones), los `18` prompts de `docs/freebuff/`, sus índices, `CHANGELOG.md`, `README.md` y la plantilla de issues. Sin cambios en código, DLL ni audio.

- **2026-12-04 — Hoja de ruta reescrita y ampliada:** `docs/ROADMAP.md` pasa de un listado de ideas a una especificación ejecutable de las `17` releases (`v0.4.0` → `v2.0.0`). Cada versión documenta objetivo, resultado perceptible, mecánica con APIs reales, entregables por fichero, clips nuevos, criterios de aceptación medibles, límites honestos, riesgos y horas de ingeniería. Se añaden la regla de oro ampliada (una afirmación, una consulta, un test), la matriz de verdad por tipo de anuncio, el presupuesto acumulado de audio, las `10` puertas de calidad y la definición de «hecho». No cambia código ni DLL: `v0.3.1` sigue siendo la versión publicada y `v0.4.0` continúa pendiente de su prompt.

- **2026-12-04 — Aire y bomberos tampoco se materializan encima:** el log mostraba `AirUnit a 0 m` y `Firetruck a 1 m`. El aire se pide ahora con `exactLocation: false` (despega de helipuerto y vuela) y los bomberos se piden en una calle a 70–130 m del fuego. Las unidades de respaldo propio se reordenan cada 6 s hacia la persecución en movimiento y al limpiarse borran también al conductor. 530 aserciones C#; DLL `157.184 B` desplegada.

- **2026-12-04 — Las unidades ya no aparecen encima del agente:** `RequestBackup` usaba la posición exacta del jugador con `exactLocation: true`; en persecución la patrulla se materializaba sobre el coche. Añadido `RadioArrivalPoint.cs`: punto de llegada a 70–130 m **detrás** del rumbo del vehículo (0 = norte, 90 = oeste), sobre calle y nunca a menos de 40 m; el respaldo propio exige 35 m de separación del agente. Si no hay calle válida no se anuncia. Todas las peticiones (persecución, bailout, 10-33, callout) pasan por `Main.RequestArrivingUnit`.

- **2026-12-04 — Más conversación entre unidades:** añadidos 8 pares `AMB_15`–`AMB_22` (16 WAVs, 22 conversaciones, 147 clips). Tráfico denso, lluvia y noche solo suenan si el mundo lo confirma. Generados con `build_tactica_audio_es.py --stems` y desplegados en el juego.

- **2026-12-04 — Radio ↔ realidad:** añadido `RadioRealityBinder.cs`. Toda línea que promete patrulla, Ángel 1, ambulancia o bomberos pide primero la unidad real a LSPDFR; si falla, no se emite. El `10-15` solo se declara con detenido/abatido real y las charlas ambientales se filtran por zona, clima, K-9/SWAT/grúa presentes y EMS reciente.

- **2026-12-04 — La unidad aparece donde se anuncia:** `RequestBackup` usa `exactLocation: true`; si LSPDFR devuelve `null`, `RadioUnitSpawner` crea una patrulla/ambulancia/bomberos reales a 45–220 m con sirena y conductor. La conversación de cobertura (`AMB_17`) solo suena con una patrulla real a 150 m. Cada petición se registra como `Radio-realidad:` en el log. Corregido después que la unidad apareciera encima del agente (`RadioArrivalPoint`); 522 aserciones C#; DLL `156.160 B` desplegada (RPH requiere reinicio).

- **2026-12-04 — Auditoría de código (ángulo 2):** corregidos 3 ALTO (round-trip de calles españolas, pérdida de la línea de unidad del 10-33 por variantes inexistentes, `CooldownMatrix.CanEnter` que sellaba el cooldown y comodines de prefijo) y 3 MEDIO (E/S de disco en el hilo de audio al calcular subtítulos, saneado de textos de calle/zona, guarda del instalador por carpeta del proceso). Cada uno con test de regresión.
- **2026-12-04 — Fuzz:** 200.000 entradas por función (texto, JSON, cooldowns/bus, 2.000 INI hostiles, 200.000 builds de `TransmissionLibrary`): 1.934.000 comprobaciones, 0 fallos.
- **2026-12-04 — Soak real:** NAudio 2.2.1 + `WaveOutEvent` volumen 0, 62 s con 4 productores, `ClearAllPending`, audio externo, WAV corruptos/truncados/8-bit/estéreo/44,1 kHz/float/24-bit; handles +9, memoria +20,8 KB, 0 reconexiones, `ActiveCount → 0`, `Dispose` idempotente. Harness de 200 ciclos con `Join` (3.000 transmisiones): 0 fallos.
- **2026-12-04 — Mutación:** 12 mutantes, 11 muertos; el superviviente (`Trim()` final de `SanitizeDisplay`) es equivalente porque nunca se añaden espacios al inicio/fin.
- **2026-12-04 — Audio:** 147 tácticos (24 kHz/mono/16-bit) y 66 Partners (16 kHz/mono/16-bit, 2,24–5,89 s): 0 fallos de formato/pico/clipping/DC/silencio. El backup táctico de `_Backup_Mods_Quitados_20261202` no contiene la carpeta `ComunicacionTacticaES\Audio`; el backup de Partners es un conjunto anterior de 56 WAV (no comparable 1:1).
- **2026-12-04 — Reproducibilidad:** el `csc.exe` legacy de .NET Framework no admite `/deterministic`; dos builds consecutivos dan el mismo tamaño y código pero distinto hash de PE (MVID/timestamp). No se declara build bit-reproducible.
- **2026-12-04 — Dependencias:** `ReflectionOnlyLoadFrom` confirma referencias a `NAudio.Core`, `NAudio.WinMM`, `LSPD First Response` y `RagePluginHook`, con **0** referencias a `NAudio.Wasapi`; las referencias al marco (`mscorlib`, `System`, `System.Core`, `System.Drawing`, `Microsoft.CSharp`) resuelven por GAC.
- **2026-12-04 — INIs/voces:** no hay claves de voz en los INI de `Plugins\LSPDFR\` (Partners/DynamicDispatch no exponen voz por INI); no se detectaron duplicados WAV por nombre dentro de `Plugins\LSPDFR`.
- **No verificado en el juego:** la DLL nueva quedó desplegada con GTA V abierto (PID 2920); RPH mantiene la imagen anterior hasta reiniciar. No se ejecutó `GTA5.exe` con esta build ni se probaron los comandos F4 en vivo.
- **Pendiente para `v0.4.0`:** no iniciar hasta recibir su prompt (instrucción explícita del usuario).
