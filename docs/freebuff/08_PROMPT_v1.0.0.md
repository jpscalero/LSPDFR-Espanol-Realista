# PROMPT v1.0.0 — Edición estable LTS «Patrulla Completa» (kernel hexagonal, menú RageNativeUI, CI)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Duración orientativa de la versión: **95–120 min**.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.0.0`** sobre la base verde de la versión anterior (`v0.9.0`).

## Prerrequisitos (comprueba antes de programar)

- `v0.9.0` cerrada, soak verde.
- Confirma qué DLL de `RageNativeUI` existe en la instalación objetivo; si falta, documenta el requisito y degrada con elegancia (menú desactivado sin error).

## Objetivo

Refactorizar a arquitectura hexagonal en tres ensamblados, añadir un menú in-game completo con persistencia INI bidireccional y una canalización de release automatizada.

## Entregables

- `TacticaES.Core.dll` (lógica 100 % portable y testeable sin GTA V), `TacticaES.Audio.dll` (DSP/NAudio) y `ComunicacionTacticaES.dll` (adaptador RPH/LSPDFR) con las dependencias en un solo sentido (adaptador → audio → core).
- Menú `RageNativeUI` (tecla `F7` configurable): indicativo, interruptores por agencia, deslizadores de ganancia en dB (Central, Patrullas, Ángel 1, EMS/Bomberos, Efectos RF), perfiles de densidad (Silencioso/Realista/Operativo Intenso), silencio táctico y botón de prueba/estado de cola; guardado bidireccional a `.ini`.
- `release_build.ps1`: tests C#, compilación `Release x64`, manifiesto SHA-256 de todos los WAV y ejecución de `verificar_realismo_final.py` + `auditoria_integral_final.py`.
- Actualización de instalador, doctor, README y ARCHITECTURE para tres ensamblados (incluida la desinstalación/restore).

## Pasos de implementación sugeridos

1. Planifica la migración por pasos pequeños con la suite verde en cada uno (mueve un tipo cada vez).
2. Ajusta `build.ps1`, `run_csharp_tests.ps1` y los tests para los nuevos ensamblados, manteniendo la regla del namespace/versión (versión coherente en los tres).
3. Implementa el menú con guardas si `RageNativeUI` no está presente; valida el round-trip INI (leer → editar → guardar → releer).
4. Escribe `release_build.ps1` compatible con PowerShell 5.1 y pruébalo contra un GTA V *mock*.

## Tests obligatorios

- 100 % de tests unitarios verdes tras la refactorización (el número de aserciones no puede bajar).
- Round-trip INI del menú con valores límite y claves ausentes.
- Instalación/restore E2E en *mock* con los tres ensamblados; `doctor` los detecta.

## Criterios de aceptación (Quality Gate de `v1.0.0`)

- Compilación Release x64 limpia.
- 0/0/0/0 en audio.
- Menú funcional con guardado bidireccional.
- Reproducibilidad: dos builds seguidos con el mismo hash (o causa documentada).

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- `TacticaES.Core` no puede referenciar Rage ni NAudio.
- Mantén compatibilidad de INI con la v0.x (migración automática de claves antiguas).

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.0.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
