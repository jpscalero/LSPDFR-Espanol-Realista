# PROGRESO — Estado de la ejecución por versiones

> Este fichero lo **actualiza el agente** tras cada paso importante para poder retomar el trabajo tras un corte de cuota/contexto.

## Estado actual

- Versión en curso: `v0.3.0` — **cerrada** (cierre de verificación profunda).
- Paso del protocolo: 9 (informe y estado).
- Última comprobación verde: 2026-12-04 — `dev.ps1 test` (100 % en verde), `qa` perfecta, `doctor` 0/0, fuzz 1.934.000 comprobaciones / 0 fallos, soak 62 s + 200 ciclos, mutación 11/12 (1 equivalente).
- DLL desplegada: `139.264 B`, SHA-256 `870658a39bc2d53b35bb9c2404a8172fa951035c84348a6d915ec564a847e0e2` (idéntico en `dist/` e instalación).
- Backup previo al despliegue: `%TEMP%\lspdfr_backup_20261204_114230` (DLL 119.808 B + INI + SHA256SUMS.txt).

## Versiones

| Versión | Estado | Auditoría final | Notas |
| :--- | :--- | :--- | :--- |
| `v0.3.0` | cerrada | 0 CRÍTICO/ALTO/MEDIO tras correcciones | 240 aserciones C#, 33 tests Python, QA 0/0/0/0, doctor 0/0 |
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

- **2026-12-04 — Auditoría de código (ángulo 2):** corregidos 3 ALTO (round-trip de calles españolas, pérdida de la línea de unidad del 10-33 por variantes inexistentes, `CooldownMatrix.CanEnter` que sellaba el cooldown y comodines de prefijo) y 3 MEDIO (E/S de disco en el hilo de audio al calcular subtítulos, saneado de textos de calle/zona, guarda del instalador por carpeta del proceso). Cada uno con test de regresión.
- **2026-12-04 — Fuzz:** 200.000 entradas por función (texto, JSON, cooldowns/bus, 2.000 INI hostiles, 200.000 builds de `TransmissionLibrary`): 1.934.000 comprobaciones, 0 fallos.
- **2026-12-04 — Soak real:** NAudio 2.2.1 + `WaveOutEvent` volumen 0, 62 s con 4 productores, `ClearAllPending`, audio externo, WAV corruptos/truncados/8-bit/estéreo/44,1 kHz/float/24-bit; handles +9, memoria +20,8 KB, 0 reconexiones, `ActiveCount → 0`, `Dispose` idempotente. Harness de 200 ciclos con `Join` (3.000 transmisiones): 0 fallos.
- **2026-12-04 — Mutación:** 12 mutantes, 11 muertos; el superviviente (`Trim()` final de `SanitizeDisplay`) es equivalente porque nunca se añaden espacios al inicio/fin.
- **2026-12-04 — Audio:** 131 tácticos (24 kHz/mono/16-bit, 1,51–7,81 s) y 66 Partners (16 kHz/mono/16-bit, 2,24–5,89 s): 0 fallos de formato/pico/clipping/DC/silencio. El backup táctico de `_Backup_Mods_Quitados_20261202` no contiene la carpeta `ComunicacionTacticaES\Audio`; el backup de Partners es un conjunto anterior de 56 WAV (no comparable 1:1).
- **2026-12-04 — Reproducibilidad:** el `csc.exe` legacy de .NET Framework no admite `/deterministic`; dos builds consecutivos dan el mismo tamaño y código pero distinto hash de PE (MVID/timestamp). No se declara build bit-reproducible.
- **2026-12-04 — Dependencias:** `ReflectionOnlyLoadFrom` confirma referencias a `NAudio.Core`, `NAudio.WinMM`, `LSPD First Response` y `RagePluginHook`, con **0** referencias a `NAudio.Wasapi`; las referencias al marco (`mscorlib`, `System`, `System.Core`, `System.Drawing`, `Microsoft.CSharp`) resuelven por GAC.
- **2026-12-04 — INIs/voces:** no hay claves de voz en los INI de `Plugins\LSPDFR\` (Partners/DynamicDispatch no exponen voz por INI); no se detectaron duplicados WAV por nombre dentro de `Plugins\LSPDFR`.
- **No verificado en el juego:** la DLL nueva quedó desplegada con GTA V abierto (PID 2920); RPH mantiene la imagen anterior hasta reiniciar. No se ejecutó `GTA5.exe` con esta build ni se probaron los comandos F4 en vivo.
- **Pendiente para `v0.4.0`:** no iniciar hasta recibir su prompt (instrucción explícita del usuario).
