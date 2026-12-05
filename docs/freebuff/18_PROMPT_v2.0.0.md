# PROMPT v2.0.0 — Suite autónoma «Los Santos en Español 2.0» (SDK abierto y Auto-Localizer Watchdog)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Duración orientativa de la versión: **120–150 min**.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v2.0.0`** sobre la base verde de la versión anterior (`v1.9.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.9.0` cerrada y verde.
- El addon `.awc/OpenIV` es **opcional, aislado y reversible**: si no puede hacerse de forma segura, entrégalo como paquete independiente y documentado sin tocar el núcleo.

## Objetivo

Cerrar el ciclo: una herramienta que localiza automáticamente nuevos callouts/paquetes en inglés y un SDK declarativo para extender el mod sin recompilar C#.

## Entregables

- `Auto-Localizer Watchdog` (CLI/GUI): vigila `Plugins\LSPDFR\`, detecta paquetes/callouts nuevos en inglés, traduce XML/INI/metadatos **sin corromper códigos** (`~r~`, `{0}`, etiquetas), mantiene glosario policial en español neutro, sintetiza WAV faltantes con `phonetic_map_es` + DSP y exige certificado 0/0/0/0 antes de activar el pack.
- SDK declarativo JSON/YAML: nuevas agencias, códigos, flotas, voces y secuencias multi-turno sin tocar C# (validador con esquema y mensajes de error claros).
- Addon opcional `.awc/OpenIV`, completamente separado del *core*, con copia de seguridad y restauración verificadas.
- Documentación para la comunidad (guía del SDK, ejemplos, plantillas).

## Pasos de implementación sugeridos

1. Diseña el watchdog con **modo simulación (dry-run) por defecto**: nunca sobrescribe sin copia y sin certificado.
2. Implementa el traductor con preservación de *tokens* (tests con ≥10 000 cadenas hostiles) y el sintetizador con la cadena DSP existente.
3. Implementa el SDK con esquema versionado y carga tolerante a errores (un pack inválido no rompe el resto).
4. Construye la prueba E2E: instala un callout *dummy* en inglés → se localiza, dobla, certifica 0/0/0/0 y se activa con **un solo comando**.

## Tests obligatorios

- E2E en GTA V *mock*: callout dummy en inglés localizado + doblado + validado en un único comando.
- Preservación de códigos (`~r~`, `{0}`, `<tags>`) en ≥10 000 cadenas generadas; 0 corrupciones.
- SDK: packs válidos, inválidos, maliciosos (rutas relativas `..`, entidades XML externas, tamaños gigantes); restore del addon `.awc` en *mock*.
- Suite completa del proyecto verde al 100 %, más las 3 auditorías adversarial finales.

## Criterios de aceptación (Quality Gate de `v2.0.0`)

- E2E de un comando verde.
- 0/0/0/0 en todo el audio generado.
- SDK robusto frente a entradas hostiles (sin ejecución de código ni lectura fuera de la carpeta).
- Suite integral verde al 100 % y auditoría final sin hallazgos.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Seguridad: desactiva resolución de entidades externas en XML (`XmlResolver = null`), valida rutas con `Path.GetFullPath` + prefijo permitido, y no evalúes expresiones del SDK.
- El addon `.awc` nunca se activa por defecto ni se instala sin confirmación explícita.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v2.0.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
