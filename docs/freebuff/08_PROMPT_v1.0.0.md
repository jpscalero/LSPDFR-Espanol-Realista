# PROMPT v1.0.0 — Edición estable LTS «Patrulla Completa» (kernel hexagonal, menú F7, configuración tipada y release)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **80–110 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.0.0`** sobre la base verde de la versión anterior (`v0.9.0`). Es una release **mayor**: el doble de alcance que una menor, centrada en arquitectura, soporte y repetibilidad, no en añadir líneas de radio.

## Prerrequisitos (comprueba antes de programar)

- `v0.9.0` cerrada, soak de 4 h verde y árbol de trabajo limpio.
- Baseline registrada: 530 aserciones C#, 37 tests Python, QA `0/0/0/0` y `doctor` 0/0.
- Confirma qué versión de `RageNativeUI` existe en la instalación objetivo; si falta, el menú debe degradar sin error y el requisito queda documentado.
- Lee `docs/ROADMAP.md` § 0.1 (política de versiones) y la sección `v1.0.0` completa antes de tocar código.

## Objetivo

Refactorizar a tres ensamblados con dependencias en un solo sentido, añadir menú in-game completo, configuración tipada con migración, diagnóstico exportable, modo seguro, gobernador de rendimiento y una canalización de release reproducible.

## Alcance por bloques (los siete deben cerrarse)

### 1. Arquitectura hexagonal

- `TacticaES.Core.dll`: contratos, estado, casos y lógica 100 % portable; **cero** referencias a `Rage.*` y a `NAudio`.
- `TacticaES.Audio.dll`: grafo NAudio, DSP y colas; referencia solo a Core.
- `ComunicacionTacticaES.dll`: adaptador RPH/LSPDFR; referencia a Core, Audio y Rage.
- Dirección única adaptador → audio → core; versión idéntica en los tres ensamblados.
- Test de arquitectura que falle si Core referencia Rage/NAudio o si aparece una dependencia inversa.

### 2. Menú in-game (RageNativeUI)

- Seis páginas: Estado, Radio, Audio, Realismo, Agencias y Diagnóstico.
- Ajustes en vivo o marcados «requiere reinicio»; perfiles `Silencioso` / `Realista` / `Operativo Intenso`; restaurar página y global.
- Navegación por teclado y mando; textos en español neutro; confirmación en acciones destructivas.
- Sin `RageNativeUI`: menú desactivado, plugin operativo y aviso en `RagePluginHook.log`.

### 3. Configuración tipada y migración

- `TacticaConfig` con esquema, rangos, valores por defecto y validación; claves desconocidas conservadas.
- `ConfigMigrator` desde `0.3.x` y `0.9.x`, idempotente y con informe de cambios.
- Escritura atómica (temporal + reemplazo) y copia previa; presets JSON exportables/importables.
- Round-trip obligatorio: leer → editar → guardar → releer sin pérdida.

### 4. Diagnóstico y paquete de soporte

- `Tactica_Status` ampliado: versión, clips cargados, cola, latencia, última petición de unidad.
- `Tactica_Support`: ZIP con INI redactado, últimas 500 líneas del log, hashes y estadísticas; sin rutas ni nombres de usuario.

### 5. Modo seguro y gobernador de rendimiento

- INI corrupto → valores por defecto, copia y aviso; dispositivo de audio caído → silencio controlado y reintento único.
- `PerformanceGovernor`: presupuesto por tick, métricas y degradación conservadora (menos charlas, cola más corta) antes de tocar la radio táctica.

### 6. Release engineering

- `release_build.ps1` en un comando: tests, build `Release x64`, manifiesto SHA-256, QA y empaquetado.
- CI Windows (C# + E2E instalador) y Linux (Python/DSP/higiene); tag con versión coherente.
- `THIRD_PARTY_NOTICES.md` y matriz de compatibilidad.

### 7. Documentación y pruebas

- `docs/MANUAL_USUARIO.md`: instalación, menú, perfiles, diagnóstico y solución de problemas.
- Actualizar README, ARCHITECTURE, CHANGELOG, INI de ejemplo y `doctor.ps1`.
- Pruebas nuevas: arquitectura, migración, fuzz de configuración, menú, paquete de soporte, modo seguro y soak de 4 h.

## Entregables

| Bloque | Ficheros |
| :--- | :--- |
| Arquitectura | `TacticaES.Core.csproj`, `TacticaES.Audio.csproj`, adaptador reescrito, `tests/csharp/ArchitectureTests.cs` |
| Menú | `MenuController.cs`, `MenuPages.cs`, `MenuState.cs`, `RageNativeUiAdapter.cs`, textos del menú |
| Configuración | `TacticaConfig.cs`, `ConfigSchema.cs`, `ConfigMigrator.cs`, `ConfigStore.cs`, `presets/*.json` |
| Diagnóstico | `DiagnosticsSnapshot.cs`, `SupportBundle.cs`, comando `Tactica_Support` |
| Robustez | `SafeMode.cs`, `PerformanceGovernor.cs`, ampliación de `HealthWatchdog` |
| Release y docs | `release_build.ps1`, `docs/MANUAL_USUARIO.md`, `THIRD_PARTY_NOTICES.md`, CI, README/ARCHITECTURE/CHANGELOG |
| Pruebas | migración `0.3.1`/`0.9.0`, fuzz de configuración, round-trip de menú, paquete de soporte, soak 4 h |

## Contrato de compatibilidad

Desde `v1.0.0`, las claves del INI y los contratos internos de Core/Audio quedan congelados hasta `v2.0.0`: solo se añaden claves con valor por defecto; cualquier retirada exige una versión menor de aviso y migración automática. Documenta este contrato en `ARCHITECTURE.md`.

## Pasos de implementación sugeridos

1. Congela la baseline y escribe el test de arquitectura **antes** de mover tipos.
2. Extrae Core y Audio en pasos pequeños, con la suite verde tras cada movimiento.
3. Ajusta `build.ps1`, los `.csproj` y `run_csharp_tests.ps1` a los tres ensamblados.
4. Implementa el menú con adaptador y cola de comandos aplicada en `GameFiber`.
5. Implementa configuración tipada, migración y presets; prueba con fixtures reales.
6. Añade diagnóstico, paquete de soporte y modo seguro.
7. Añade el gobernador y mídelo con el harness real.
8. Escribe `release_build.ps1` y pruébalo contra un GTA V *mock*.
9. Documenta y ejecuta las 10 puertas de calidad más la auditoría adversarial.
10. Actualiza `PROGRESO.md` y entrega el informe.

## Tests obligatorios

- 100 % de la suite verde; aserciones C# ≥ las de `v0.9.0` + las nuevas; 37+ tests Python.
- Arquitectura: 0 referencias a Rage/NAudio en Core; dependencias en un solo sentido.
- Migración desde fixtures `0.3.1` y `0.9.0`: 0 claves perdidas e idempotencia.
- Fuzz de configuración: 200 000 entradas hostiles, 0 caídas.
- Menú: 200 interacciones teclado+mando, 0 excepciones; round-trip INI completo.
- Paquete de soporte: contenido mínimo, sin rutas ni secretos, < 5 MB.
- Modo seguro: INI corrupto, `RageNativeUI` ausente y dispositivo de audio caído.
- Soak de 4 h con el gobernador activo: deriva < 2 MB y handles +0.

## Criterios de aceptación (Quality Gate de `v1.0.0`)

- Actualización desde `v0.3.1` y `v0.9.0` sin pérdida de configuración ni WAV.
- Menú funcional, persistente y con degradación limpia sin `RageNativeUI`.
- Build `Release x64` con 0 warnings y dos builds de mismo tamaño/contenido (hash PE documentado).
- `0/0/0/0` en audio; `doctor` 0/0; CI Windows y Linux en verde.
- 4 h de soak con deriva < 2 MB y 0 reconexiones no planificadas.
- Manual y documentación sin enlaces rotos.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Core y Audio **no** pueden referenciar `Rage.*`; usa callbacks/interfaces.
- El menú nunca muta el grafo de audio desde el hilo de UI: encola y aplica en `GameFiber`.
- Mantén compatibilidad de INI con `0.x`: migración automática, copia previa y claves desconocidas preservadas.
- No añadas fuentes de voz que puedan solaparse; todo audio nuevo pasa por `AudioQueueManager`.
- El paquete de soporte debe redactar rutas y secretos; pruébalo con un INI hostil.

## Checklist de cierre

- [ ] Versión subida de forma coherente en los tres ensamblados (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] Migración y upgrade probados desde `v0.3.1` y `v0.9.0` en *mock*.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.0.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
