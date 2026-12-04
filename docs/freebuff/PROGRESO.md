# PROGRESO — Estado de la ejecución por versiones

> Este fichero lo **actualiza el agente** tras cada paso importante para poder retomar el trabajo tras un corte de cuota/contexto.

## Estado actual

- Versión en curso: `v0.3.1` — **publicada** (radio ↔ realidad y corrección de aparición de unidades).
- Paso del protocolo: 9 (informe y estado).
- Última comprobación verde: 2026-12-04 — `dev.ps1 test` (100 % en verde), `qa` perfecta, `doctor` 0/0, fuzz 1.934.000 comprobaciones / 0 fallos, soak 62 s + 200 ciclos, mutación 11/12 (1 equivalente).
- DLL desplegada: `157.184 B`, SHA-256 `079812f2863e7879e245d8fbc73b1e3e235fed99c4cc9015a8bddccf13262956` (idéntico en `dist/` e instalación; respaldo `.before-radio-reality-2026-12-04`).
- Backup previo al despliegue: `%TEMP%\lspdfr_backup_20261204_114230` (DLL 119.808 B + INI + SHA256SUMS.txt).

- Release: `v0.3.1` con `ComunicacionTacticaES-v0.3.1-win64.zip`, `Localization-XML-Configs-v0.3.1.zip`, `Instalador-Facil-LSPDFR-Espanol-v0.3.1.zip` y `SHA256SUMS.txt` en `dist/`.

## Versiones

| Versión | Estado | Auditoría final | Notas |
| :--- | :--- | :--- | :--- |
| `v0.3.1` | publicada | 0 CRÍTICO/ALTO/MEDIO tras correcciones | 530 aserciones C#, 37 tests Python, QA 0/0/0/0, doctor 0/0 |
| `v0.3.0` | cerrada | 0 CRÍTICO/ALTO/MEDIO tras correcciones | 509 aserciones C#, 37 tests Python, QA 0/0/0/0, doctor 0/0 |
| `v0.4.0` | pendiente | - | No iniciar hasta recibir su prompt |
| `v0.5.0` | pendiente | - | - |
| `v0.6.0` | pendiente | - | - |
| `v0.7.0` | pendiente | - | - |
| `v0.8.0` | pendiente | - | - |
| `v0.9.0` | pendiente | - | - |
| `v1.0.0` | pendiente | - | - |
| `v1.5.0` | pendiente | - | - |
| `v2.0.0` | pendiente | - | - |
| `v2.5.0` | pendiente | - | - |
| `v3.0.0` | pendiente | - | - |
| `v3.5.0` | pendiente | - | - |
| `v4.0.0` | pendiente | - | - |
| `v4.5.0` | pendiente | - | - |
| `v5.0.0` | pendiente | - | - |

## Registro de decisiones y fallos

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
