# PROMPT v2.0.0 — Suite autónoma «Los Santos en Español 2.0» (SDK abierto, Auto-Localizer Watchdog y certificación final)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **110–150 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v2.0.0`** sobre la base verde de la versión anterior (`v1.9.0`). Es el **hito mayor final**: el doble de alcance que una release menor, con foco en plataforma, automatización y certificación, no en añadir contenido fijo.

## Prerrequisitos (comprueba antes de programar)

- `v1.9.0` cerrada y verde; soak de 4 h sin fugas.
- `v1.0.0` LTS vigente: contratos de Core/Audio congelados y migración de INI funcionando.
- Baseline registrada: aserciones C#, tests Python, QA `0/0/0/0` y `doctor` 0/0.
- El addon `.awc/OpenIV` es **opcional, aislado y reversible**: si no puede hacerse con seguridad, se entrega como paquete independiente y documentado sin tocar el núcleo.
- Lee `docs/ROADMAP.md` § 0.1 y la sección `v2.0.0` completa antes de tocar código.

## Objetivo

Cerrar el ciclo: que el mod se mantenga solo ante callouts y packs nuevos, que terceros lo extiendan sin recompilar C#, y que instalar, reparar y desinstalar sea certificable. Dejar la base congelada, documentada y con política de soporte.

## Alcance por bloques (los ocho deben cerrarse)

### 1. SDK declarativo y esquema

- `TacticaES.Sdk.dll`: manifiesto con `id`, versión, rango de compatibilidad y hash; catálogo de eventos LSPDFR, condiciones sobre el mundo, frases, referencias de audio, agencias, códigos y flotas.
- `schemas/pack-v1.json` y `schemas/events-v1.json` con validación estricta y mensajes de error claros.
- Sin evaluación de expresiones ni código embebido: solo datos validados.
- Pack de ejemplo completo en `packs/ejemplo/` y plantilla `pack new`.

### 2. Cargador de packs y seguridad

- Rutas con `Path.GetFullPath` + prefijo permitido; sin entidades externas (`XmlResolver = null`).
- Límites de tamaño, número de ficheros y profundidad; carga tolerante (un pack inválido no tumba el resto).
- Recarga en caliente, desactivación limpia y aislamiento entre packs.
- Compatibilidad declarada en el manifiesto y comprobada al cargar.

### 3. Herramientas de pack

- `tools/sdk/pack_tool.py` con `validate`, `build`, `sign`, `install` y `list`.
- ZIP determinista, SHA-256 reproducible, catálogo local y códigos de salida claros para CI.

### 4. Auto-Localizer Watchdog

- Vigila `Plugins\LSPDFR\`, detecta XML/INI/metadatos en inglés y aplica glosario policial en español neutro.
- Conserva tokens (`~r~`, `{0}`, `<tags>`, placeholders) y estructura XML; `dry-run` por defecto con informe de diferencias.
- Sintetiza solo los WAV que falten con `phonetic_map_es` + DSP y exige certificado `0/0/0/0` antes de activar.
- Copia previa, rollback por hash, lista blanca/negra, idempotencia y presupuesto de tiempo.
- Nunca toca `.rpf`, `update.rpf` ni `.awc` del núcleo.

### 5. QA de localización

- Cobertura por plugin, detector de cadenas sin traducir, consistencia de terminología y filtro de falsos positivos sobre corpus español.
- Informe Markdown para CI y para el usuario.

### 6. Instalador 2.0

- Selección de componentes, detección de versiones previas, migración `0.x`/`1.x`, reparación y modo portable.
- Desinstalación verificada por manifiesto de hashes: deja el juego idéntico salvo la configuración del usuario.
- Funcionamiento sin red.

### 7. Addon `.awc` opcional

- Paquete separado, confirmación explícita, manifiesto de hashes y restauración exacta.
- Nunca se instala ni se activa por defecto.

### 8. Documentación, soporte y release final

- `docs/SDK.md` (3 ejemplos completos), `docs/PACKS.md`, `docs/ADDON_AWC.md`, manual de usuario actualizado.
- Política de soporte y deprecación: ventana LTS, compatibilidad de SDK y avisos de retirada con una menor de antelación.
- `release_build.ps1` final, SBOM, `SHA256SUMS.txt`, certificación de las 10 puertas y auditoría adversarial.

## Entregables

| Bloque | Ficheros |
| :--- | :--- |
| SDK | `TacticaES.Sdk.csproj`, `PackManifest.cs`, `PackValidator.cs`, `PackLoader.cs`, `EventCatalog.cs` |
| Esquema y catálogo | `schemas/pack-v1.json`, `schemas/events-v1.json`, `packs/ejemplo/` |
| Herramientas | `tools/sdk/pack_tool.py`, `tools/sdk/schema_check.py`, plantilla `pack new` |
| Watchdog | `AutoLocalizerWatchdog.cs`, `EnglishDetector.cs`, `TranslatedTokenGuard.cs`, `VoiceGapRenderer.cs`, `LocalizationQa.cs` |
| Instalador | instalador/desinstalador ampliados, manifiesto de hashes, modo portable |
| Addon | paquete `.awc` separado, `docs/ADDON_AWC.md`, script de instalación/restauración |
| Release y docs | `docs/SDK.md`, `docs/PACKS.md`, `docs/MANUAL_USUARIO.md`, `THIRD_PARTY_NOTICES.md`, SBOM, `SHA256SUMS.txt` |
| Pruebas | E2E de localización, packs hostiles, tokens, rollback, instalación/desinstalación por hash, soak con 20 packs |

## Pasos de implementación sugeridos

1. Diseña el esquema y el manifiesto; escribe el validador y sus tests antes del cargador.
2. Implementa el cargador aislado con límites y pruebas de rutas/entidades hostiles.
3. Construye `pack_tool.py` y el pack de ejemplo; verifica ZIP determinista.
4. Implementa el watchdog con `dry-run` por defecto y guardián de tokens.
5. Añade el QA de localización y el informe para CI.
6. Amplía el instalador con migración, reparación y desinstalación por hashes.
7. Prepara el addon `.awc` como paquete separado y reversible.
8. Prueba el E2E completo: callout dummy en inglés → localizado, doblado, certificado y activado con un comando.
9. Ejecuta soak de 4 h con 20 packs y las 3 rondas adversariales.
10. Documenta, actualiza `PROGRESO.md` y entrega el informe final.

## Tests obligatorios

- E2E en GTA V *mock*: 10 callouts/packs nuevos localizados + doblados + validados con un comando y 0 cambios en C#.
- Preservación de tokens en ≥ 10 000 cadenas generadas con `~r~`, `{0}`, `<tags>` y placeholders; 0 corrupciones.
- Packs: 40 válidos cargan, 10 inválidos se rechazan con error claro, 0 tumban el plugin.
- Packs hostiles: `..`, rutas absolutas, XXE, *billion laughs*, ZIP de 100 MB y 10 000 ficheros.
- Watchdog: 100 % del inglés sembrado detectado, ≤ 2 % de falsos positivos sobre corpus español, rollback con hashes idénticos.
- Instalador: upgrade desde `v0.3.1`, `v0.9.0` y `v1.0.0`; desinstalación con hashes idénticos salvo configuración.
- Addon: instalar/desinstalar deja hashes idénticos; nunca activo por defecto.
- Soak de 4 h con 20 packs: memoria < 45 MB, tick p95 < 1,5 ms, 0 fugas.
- Suite completa del proyecto verde y 3 auditorías adversariales finales.

## Criterios de aceptación (Quality Gate de `v2.0.0`)

- E2E de un comando verde y repetible.
- `0/0/0/0` en todo el audio generado por el watchdog.
- SDK robusto frente a entradas hostiles: sin ejecución de código ni lectura fuera de la carpeta.
- Instalador y addon certificados por hashes.
- Documentación completa, con 3 ejemplos de SDK y 0 enlaces rotos.
- Suite integral verde y auditoría final sin hallazgos CRÍTICO/ALTO/MEDIO.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*`; usa callbacks/interfaces.
- No introduzcas fuentes de voz que puedan solaparse: todo audio nuevo pasa por `AudioQueueManager`.
- Seguridad: `XmlResolver = null`, rutas confinadas, sin evaluación de expresiones, límites de tamaño y pruebas de packs maliciosos.
- El watchdog nunca sobrescribe sin `dry-run`, copia y certificado; el rollback debe probarse de verdad.
- El addon `.awc` nunca se activa por defecto ni se instala sin confirmación explícita.
- Sin red: la traducción automática usa diccionario/plantillas locales; el modelo opcional no puede ser un requisito.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] E2E de localización y certificación de packs ejecutado en *mock*.
- [ ] Instalación, reparación y desinstalación verificadas por hashes.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v2.0.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces ninguna versión posterior hasta recibir un prompt nuevo.
