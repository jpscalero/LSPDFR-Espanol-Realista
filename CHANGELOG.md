# Historial de Cambios (Changelog)

Todos los cambios relevantes de **LSPDFR Español Realista** se documentan en este archivo siguiendo [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [Versionado Semántico](https://semver.org/lang/es/).

> Niveles: `X.0.0` = hito mayor; `X.Y.0` = actualización importante; `X.Y.Z` = corrección puntual. Los parches pueden publicarse en cualquier momento sin alterar la numeración planificada. Presupuesto de un parche: 4–6 h simple, 6–10 h normal, 10–16 h complejo; más de 16 h se convierte en menor.

---

## [Unreleased]

### Planificado (`v0.4.0`)
- Motor concatenativo PCM *Overlap-Add* (`PhraseStitcherEngine : ISampleProvider`) con ventana de Hann (`6 ms`) sin cortes ni silencios rígidos entre palabras.
- Sub-banco fonético OTAN/dígitos/agencias (~95 micro-clips) para vocalización real de matrículas y jurisdicciones (`LSPD`, `LSSD`, `SAHP`).
- Lectura en vivo de `Vehicle.LicensePlate` (8 caracteres, corrección B/V, P/T, M/N, 3/Z, 5/S) y detección geométrica de intersecciones viales (`±35 m`, ángulo `55–125°`).
- `JurisdictionRouter`: LSPD ciudad, LSSD condado, SAHP autopistas, con histéresis de `60 s` y anuncio de transferencia de mando.
- **Hitos mayores reforzados:** `v1.0.0` (kernel hexagonal con test de arquitectura, menú F7 de seis páginas, configuración tipada con migración y presets, paquete de soporte, modo seguro, gobernador de rendimiento y release reproducible; 80–110 h) y `v2.0.0` (SDK declarativo con packs aislados y herramientas, `Auto-Localizer Watchdog` con rollback por hash, QA de localización, instalador 2.0, addon `.awc` opcional y certificación final; 110–150 h) duplican su alcance respecto a las releases menores, con desglose de esfuerzo por bloque que suma exactamente las horas declaradas. Acumulado: 625–847 h.
- **Hoja de ruta reescrita y ampliada:** [`docs/ROADMAP.md`](docs/ROADMAP.md) especifica las `17` releases (`v0.4.0` → `v2.0.0`, con numeración de una en una desde `v1.0.0`: `v1.1.0`, `v1.2.0`, … `v1.9.0`, `v2.0.0`) con mecánicas concretas, APIs reales, entregables por fichero, presupuesto de clips, criterios de aceptación medibles, límites honestos, riesgos y estimaciones en horas. Se añaden la regla de oro ampliada (una afirmación, una consulta, un test), la matriz de verdad por tipo de anuncio, las `10` puertas de calidad y la definición de «hecho».

---

## [0.3.2] — 2026-12-05

### Parche de robustez (auditoría de código)
- **Corregido — un INI hostil podía tumbar el hilo de eventos:** `[Ambient] MinIntervalSeconds`/`MaxIntervalSeconds` no tenían techo. Con `int.MaxValue`, `min + 15` desbordaba y `Random.Next(min, max + 1)` lanzaba `ArgumentOutOfRangeException` dentro de `OnOnDutyStateChanged`. Ahora se acotan a `30–1800 s` y `45–3600 s`, se garantiza `max >= min + 15` y `ScheduleNextAmbientChatter` añade una guarda extra para rangos invertidos. Regresión: `TestConfig` con `2147483647`.
- **Corregido — callsign sin sanear:** un `PlayerCallsign` con saltos de línea, caracteres de control o longitud arbitraria se colaba en subtítulos, `RagePluginHook.log` y `tactica_metrics.json`. `TacticalConfig.SanitizeCallsign` colapsa espacios, elimina controles, acota a `32` caracteres y cae al valor por defecto si queda vacío. Regresión: controles, tope y fallback.
- **Corregido — unidades en el origen del mapa:** si el ped local aún no era válido, `GetPlayerPositionSafe()` devolvía `(0,0,0)` y `RequestArrivingUnit` podía pedir una patrulla, ambulancia o bomberos en mitad del océano. `RadioArrivalPoint.IsUsableOrigin` rechaza cero/NaN/infinito y se aplica a peticiones terrestres, aire y bomberos proactivos. Regresión: `IsUsableOrigin`.
- **Corregido — `Vehicle.IsValid()` podía escapar del binder:** un handle Rage caducado que lance al validar ya no propaga la excepción al evento de LSPDFR; se trata como no concedido y se intenta el respaldo propio. Regresión: `ThrowingVehicle`.
- **Corregido — un spawn a medias dejaba coche/ped huérfanos:** si fallaba `new Ped`, `WarpIntoVehicle` o la tarea de conducción, el vehículo quedaba en la calle fuera de `_units`. El `catch` borra conductor y vehículo antes de devolver `false`.
- **Corregido — el tope de 6 unidades permitía 7:** `CleanupLocked` usaba `_units.Count > MaxLiveUnits`; ahora retira la más antigua al llegar al tope (`>=`), verificado con `ShouldTrimForCapacity`.
- **Higiene de versión:** `Tactica_Status` ya no lleva una versión hardcodeada; `Main` y el INI de ejemplo se alinean con `0.3.2`.
- **DLL:** `158,208 B` (SHA-256 `fd8e60f3…`), ensamblado `0.3.2.0`.
- **Regresiones:** `544` aserciones C# (antes `530`); `37` tests Python ejecutados, `36` verdes y `1` comprobación de integración pendiente de instalar el DLL (`test_compiled_dist_dll_matches_live_dll_when_present`).
- **Esfuerzo:** parche normal, `8 h` estimadas; tiempo real no instrumentado en esta sesión.
- **Límite:** no se ha ejecutado GTA V/RPH con esta DLL. La copia instalada en el juego sigue siendo `0.3.1` hasta reemplazarla y reiniciar; la diferencia de tamaño es la causa del único test Python no verde.

## [0.3.1] — 2026-12-04

### Radio ↔ realidad: lo anunciado ocurre y las unidades no aparecen encima
- **Más conversación entre unidades:** `8` pares nuevos (`AMB_15`–`AMB_22`, `16` WAVs) elevan el banco a `22` conversaciones y `147` clips tácticos. Tráfico denso, lluvia y turno nocturno solo suenan si el mundo lo confirma.
- **Nuevo [`RadioRealityBinder.cs`](src/ComunicacionTacticaES/RadioRealityBinder.cs):** cada transmisión que promete una unidad pide primero esa unidad real a LSPDFR (`LocalUnit`, `AirUnit`, `Ambulance`, `Firetruck`). Si la petición falla, la línea no se emite.
- **La unidad aparece en el servicio:** la petición usa la sobrecarga con `exactLocation: true` y, si LSPDFR devuelve `null`, `RadioUnitSpawner` crea una patrulla, ambulancia o bomberos reales en una calle a 45–220 m, con sirena y conductor. Cada resultado queda en `RagePluginHook.log` como `Radio-realidad: …` para poder auditarlo.
- **Corregido — las unidades ya no aparecen encima del agente:** `RequestBackup` recibía la posición exacta del jugador con `exactLocation: true`, así que la patrulla se materializaba sobre el coche durante una persecución. El nuevo [`RadioArrivalPoint.cs`](src/ComunicacionTacticaES/RadioArrivalPoint.cs) calcula un punto de llegada **detrás** del vehículo (70–130 m según el rumbo, 0 = norte) sobre una calle transitable y nunca a menos de `40 m`; `RadioUnitSpawner` aplica además una separación mínima de `35 m` respecto al agente. Si no hay calle válida, la línea no se emite en lugar de aparecer encima.
- **Corregido — el helicóptero ya no se materializa a 0 m:** el log mostraba `AirUnit a 0 m`, es decir, un `polmav` creado sobre el agente. Las peticiones de `AirUnit` usan ahora `exactLocation: false` (`RadioRealityBinder.UseExactLocation`), de modo que el helicóptero despega de un helipuerto y vuela hasta el servicio. La línea de Ángel 1 sigue exigiendo un `polmav` real a menos de `420 m`.
- **Corregido — los bomberos no aparecen dentro del fuego:** la petición proactiva pedía la máquina en la posición exacta del incendio (`Firetruck a 1 m` en el log). Ahora `RadioArrivalPoint` calcula una calle a 70–130 m del fuego y desde allí responde el camión; si no hay calle válida, no se anuncia.
- **Corregido — las unidades de respaldo siguen la persecución:** `RadioUnitSpawner.Tick` vuelve a marcar destino a la posición viva del agente cada `6 s` si la unidad quedó a más de `60 m` (antes se aparcaban donde aparecían). La limpieza borra también al conductor, que antes quedaba suelto en la calle al retirar el vehículo, y ahora corre en cada tick: las unidades caducan a los `180 s` aunque no se pida otra (antes la limpieza solo ocurría al crear una nueva y quedaban patrullas viejas por la ciudad).
- **DLL actualizada:** `157,184 B` (SHA-256 `079812f2…`), versión de ensamblado `0.3.1.0`.
- **Paquetes de release:** `ComunicacionTacticaES-v0.3.1-win64.zip` (DLL + INI + `147` WAVs, `29,693,553 B`, SHA-256 `2991fdb9…`), `Localization-XML-Configs-v0.3.1.zip` (`309,710 B`, `894c6dc8…`) e `Instalador-Facil-LSPDFR-Espanol-v0.3.1.zip` (`10,733 B`, `c793a209…`), con `SHA256SUMS.txt`.
- **Patrulla de apoyo:** el acompañante del callout, el refuerzo de persecución, el backup del *bailout* y el refuerzo del `10-33` solo suenan cuando la unidad existe de verdad.
- **Ángel 1:** la línea aérea solo se reproduce con un `polmav` real a menos de `420 m`; si no hay, se solicita apoyo aéreo en silencio para que pueda incorporarse.
- **Cierre de persecución:** el `10-15` solo se declara si el sospechoso está detenido o abatido; si escapó, solo se anuncia el Código 4.
- **Bomberos proactivos:** antes de pedir una máquina por radio se solicita un `Firetruck` real; el `10-33` solo menciona a Médico 12 si la ambulancia se pidió correctamente.
- **Control vehicular:** el comentario de unidad de apoyo solo suena si hay una patrulla real a menos de `150 m`.
- **Charlas ambientales:** las `22` conversaciones se filtran por estado real del mundo (zona actual, lluvia, noche, tráfico denso, K-9/SWAT/grúa presentes y servicio EMS reciente). Si nada de lo que afirma la radio es cierto, no se emite.
- **Regresiones:** `530` aserciones C# (antes `240`), con pruebas dedicadas al binder, al respaldo propio, al punto de llegada de las unidades, al aire sin materialización y a la persecución en movimiento.
- **DLL:** `157,184 B` (SHA-256 `079812f2…`), desplegada en `plugins\LSPDFR\`; respaldo `ComunicacionTacticaES.dll.before-radio-reality-2026-12-04`. RPH mantiene la imagen anterior hasta reiniciar GTA V.
- **Límite:** las líneas del scanner nativo de LSPDFR y de `AmbientAICallouts` no pasan por este binder. AAIC continúa fallando en su propia asignación (`No Units could be called`, `18` de `51` intentos en el log del 4/12).

## [0.3.0] — 2026-12-03

### Recalibración acústica de voces (2026-12-04, misma versión)
- **Re-render completo:** `3,008` WAVs del scanner/StopThePed y `131` clips tácticos regenerados con la cadena P25 refinada (paso alto 500 Hz, presencia 2 kHz +10 dB Q 1.6, corte 520 Hz −6 dB, realce 1.05 kHz +2 dB, corte 2.7 kHz −2 dB, companding µ-law 8/9 bits, compresión 3.2–4:1). **0 fallos de TTS/DSP.**
- **Defecto acústico corregido:** la cadena anterior concentraba el `29.3 %` de la energía en 400 Hz (centroide 639 Hz) y apenas `2.1 %` en 2 kHz, lo que apagaba la voz y la hacía retumbar. Mediana sobre 160 WAVs: 400 Hz `3.3 %`, presencia 2 kHz `19.0 %`, 3 kHz `2.2 %` (referencia real: `2.1 %`) y centroide `1,409 Hz`.
- **Cobertura de voz completa:** añadidas `32` variantes de `REPORT_SUSPECT_SPOTTED` y `HELI_APPROACHING_DISPATCH` y después `250` variantes más hasta cubrir la unión completa de `44` frases en las `16` voces de oficial (`704` archivos, `0` ausentes), eliminando el fallback a voz aleatoria de LSPDFR. Corregido el pipeline para no generar 32 kHz cuando falta referencia inglesa (24 kHz por defecto).
- **Outfits:** añadidos `29` `ScriptName` en `outfits.xml` y `49` `ScriptName` + `47` `Gender` en `cop_presets_outfits.xml`; las `106` variaciones stock quedan con nombre y género, sin cambiar componentes.
- **Auditoría profunda:** informe completo en [`docs/AUDITORIA_PROFUNDA_2026-12-04.md`](docs/AUDITORIA_PROFUNDA_2026-12-04.md).
- **Regresiones nuevas:** ganancia de presencia en dB reales, rechazo de 6 kHz del canal P25, cobertura de las 16 voces y variaciones de outfit (`37` tests Python en verde; `530` aserciones C#).
- **Sin cambios** de versión, DLL (`139,264 B`), nombres de archivo ni contrato `0/0/0/0`.

### Endurecimiento tras auditoría (2026-12-04)
- **ALTO — `LocationResolver.FormatStreetES`:** el ida/vuelta español↔clave fallaba en 7 de 318 calles (`BOULEVARD DEL PERRO`, `DEL PERRO FREEWAY`, `IMAGINATION COURT`, `INVENTION COURT`, `ROUTE 68 APPROACH`, `SINNERS PASSAGE`, `AUTOPISTA LA PUERTA`). Se añadieron las reglas `pasaje`/`acceso a`/`camino de acceso`, se conserva el artículo (`de`/`del`/`de la`) y se normaliza `Autopista de La Puerta` → `LAPUERTAFREEWAY`. Regresión: `TestSpanishStreetRoundTripDeterministic` (318/318).
- **ALTO — `TransmissionLibrary.PickNonRepeating`:** elegía variantes WAV inexistentes y podía perder la línea de unidad del `10-33`. Ahora filtra `File.Exists` manteniendo la rotación. Regresión: `TestGunfireUnitLineSurvivesMissingVariant` (24 iteraciones).
- **ALTO — `CooldownMatrix`:** `CanEnter` sellaba el cooldown al consultarlo, por lo que `Main` (consulta antes de publicar) auto-rechazaba `10-33`, telemetría/pérdida visual y EMS/Bomberos; además los comodines `EmsDispatch*`/`FireDispatch*` nunca casaban. `CanEnter` es puro, `Commit` sella y `TryEnter` es atómico; se añadió coincidencia por prefijo. Regresiones: `TestCooldownMatrixPurityAndWildcardPrefix` y `TestRateLimitRejectionKeepsCooldown`.
- **MEDIO — hilo de audio:** `StitchedGroupSampleProvider` abría todos los WAV restantes (`File.Exists` + `WaveFileReader`) dentro de `Read()` solo para calcular la duración del subtítulo. La duración se cachea ahora al construir `AudioSegment` (`AudioDurationCache`), fuera del hilo de audio. Regresión: `TestAudioSegmentDurationCachedAtBuild`.
- **MEDIO — entradas hostiles:** `FormatStreetES`/`TranslateZoneES` dejaban pasar caracteres de control y cadenas de hasta 100 000 caracteres a los subtítulos (hallado por fuzz). Se sanean control/espacios y se acota a 96 caracteres. Regresión: controles, colapso de espacios y tope de longitud.
- **MEDIO — instalador/desinstalador:** rechazaban cualquier instalación sandbox con `GTA5.exe` abierto; ahora solo bloquean si el destino es la carpeta del proceso en ejecución (fail-closed si no se puede determinar). E2E del instalador con GTA V abierto.
- **Defensivo:** el evento `OnBackupUnitCreated` de EMS/Bomberos se ejecuta dentro de `try/catch` para no propagar excepciones de entidades Rage al bus de LSPDFR.
- **Toolchain:** build con `/warn:4 /warnaserror+` (0 warnings).

### Añadido y Mejorado (Voces Continuas, Bus Tipado, *Sidechain Ducking* y Caché IA)
- **Bus de eventos tipado (`TypedEventBus.cs`):** arquitectura reactiva (`Subscribe<T>`, `Publish<T>`) desacoplada de `Main.cs` con **`CooldownMatrix`** por *(Categoría, Subtipo)* y limitador de ráfagas **`TokenBucketLimiter`** respaldado por `Stopwatch` (garantizando paso prioritario a alertas `Critical` `10-33`).
- **Grafo de audio persistente `NAudio` (`SidechainDuckingProvider.cs` + `AudioQueueManager.cs`):**
  - Dispositivo `WaveOutEvent` persistente a `24000 Hz` mono con `MixingSampleProvider` + `VolumeSampleProvider` (**`0` reconexiones de dispositivo** entre locuciones).
  - Doble bus (`Background` `Low/Normal` vs `Priority` `High/Critical`) con **atenuación *sidechain* `-7 dB` en rampa suave de `75 ms`** al entrar transmisiones urgentes sin cortar el canal.
  - Concatenación exacta por muestras (`StitchedGroupSampleProvider`) para eliminar micro-pausas y clics entre calles, zonas, colores y modelos vehiculares.
  - Silenciamiento automático del escáner nativo en inglés de GTA V (`SET_AUDIO_FLAG("PoliceScannerDisabled", true)`), ventana de silencio externo configurada (`ExternalAudioCooldownMs=1600`), cesión inmediata en `100 ms` ante locuciones LSPDFR y filtro `AvoidNativeScannerOverlap`.
- **Servicio de caché `SHA-256` y DSP unificado ([`tools/audio/lspdfr_partners_cache_service.py`](tools/audio/lspdfr_partners_cache_service.py)):**
  - Indexa WAVs de `LSPDFR Partners Audio\`, respalda originales en `_backup_partners_audio_raw_v030`, aplica el perfil acústico de [`audio_dsp_v3.py`](tools/audio/audio_dsp_v3.py) (`DISPATCH_FULL` / `UNIT_GROUND` / `UNIT_AIR` / `EMS_FIRE`) cumpliendo `RMS 3000–9000` y pre-indexa frases de `LSPDFRPartners\Radio\Custom\` por hash para mitigar `HTTP 429`.
- **Comandos consola `F4` RPH y telemetría JSON (`MetricsReporter.cs`):**
  - Nuevos comandos en consola RPH: `Tactica_Status`, `Tactica_Silenciar`, `Tactica_TestAudio` y `Tactica_DumpMetrics`.
  - Escritura asíncrona en hilo dedicado de `plugins\LSPDFR\ComunicacionTacticaES\tactica_metrics.json`.

---

## [0.2.2] — 2026-12-02

### Añadido (Instalación Fácil para Principiantes + Suite Avanzada para Desarrolladores)
- **Instalación en 1 Clic (`installers/`):**
  - [`Instalar-Facil.bat`](installers/Instalar-Facil.bat) + [`Instalar-LSPDFR-Espanol-Realista.ps1`](installers/Instalar-LSPDFR-Espanol-Realista.ps1): autodetección de GTA V vía Registro de Windows, Steam `libraryfolders.vdf`, Epic Games o diálogo gráfico de carpeta; backup automático con marca de tiempo (`_backup_pre_lspdfr_es_*`); descarga y verificación estricta `SHA-256`; copia segura de plantillas INI sin sobrescribir claves y personalización guiada de indicativo (`PlayerCallsign`).
  - [`Desinstalar-Facil.bat`](installers/Desinstalar-Facil.bat) + [`Desinstalar-y-Restaurar.ps1`](installers/Desinstalar-y-Restaurar.ps1): retirada limpia y restauración automática del último respaldo.
  - Paquete de lanzamiento independiente `Instalador-Facil-LSPDFR-Espanol-v0.2.2.zip` en GitHub Releases.
- **Diagnóstico e Ingeniería DX:**
  - [`tools/doctor.ps1`](tools/doctor.ps1): comprobación interactiva en 1 clic de dependencias (`LSPD First Response.dll`, `RAGEPluginHook.exe`, `NAudio*.dll`), `131` WAVs, scanner, voces SAPI `es-*` y `RagePluginHook.log`.
  - [`dev.ps1`](dev.ps1), [`pyproject.toml`](pyproject.toml) y `.vscode/` (`tasks.json`, `extensions.json`, `settings.json`) para flujo completo de compilación, tests y empaquetado de releases.
  - [`ARCHITECTURE.md`](ARCHITECTURE.md), [`SUPPORT.md`](SUPPORT.md) y [`docs/GLOSARIO_CODIGOS_LSPD.md`](docs/GLOSARIO_CODIGOS_LSPD.md).
  - Nueva batería [`tests/test_installers_and_devtools.py`](tests/test_installers_and_devtools.py) + validación AST real de todos los `.ps1` y test E2E en sandbox del instalador/desinstalador/doctor en Windows CI.

---

## [0.2.1] — 2026-12-02

### Corregido (Verificación Integral y Hotfix de Resolución Vial / Herramientas)
- **`ERR-01` (`LocationResolver.NormalizeKey`):** corregida corrupción por subcadena (`" ST"`, `" AVE"`, `" DR"`) que transformaba `"Power Street"` en `"POWERSTREETREET"` y no expandía abreviaturas con guion bajo (`CENTURY_BLVD`, `POPULAR_ST`), bajando los fallos sobre las `309` calles únicas del scanner de **`167` a `0` (`100 %` coincidencia)** e impidiendo que `'S` se expandiera a `SOUTH`.
- **`ERR-02` (`LocationResolver.IndexFolder`):** restringida la eliminación de sufijo a tomas numéricas `_0\d`, preservando íntegros `DUTCH_THOMPSON_ST`, `RUNWAY_1` y `ROUTE_68`.
- **`ERR-03` (`LocationResolver.TranslateZoneES` y `FormatStreetES`):** añadidas `32` zonas faltantes (`GWC and Golfing Society`, `Redwood Lights Track`, `East Vinewood`, `South Los Santos`, `NOOSE HQ`, `Galileo Observatory`, etc.) y prefijos `"Route"` / `"Runway"`.
- **`ERR-04` (`TransmissionLibrary.cs`):** añadidos guardas `loc != null` antes de formatear subtítulos en `5` constructores y verificación simétrica `OPEN` + `CLOSER` en consultas vehiculares.
- **`ERR-05..ERR-09` (Herramientas Python):** añadido [`tools/audio/legacy/render_sapi.ps1`](tools/audio/legacy/render_sapi.ps1), corregida exportación de `phonetic_map_es.py` hacia `docs/TABLA_FONETICA_ES.md`, actualizados intervalos anti-`429` en `fix_texts_and_configs.py` (`320–560` / `240–440`), respaldado parseo AST y bloques `with` en `auditoria_integral_final.py`, y corregido `\bHara que\b` en `translate_xml_dialogues.py`.

### Añadido (Batería Completa de Pruebas Automatizadas + Wiki + Gobernanza)
- **Pruebas nativas C# (`.NET Framework x64`):** [`tests/csharp/RphStubs.cs`](tests/csharp/RphStubs.cs), [`tests/csharp/ComunicacionTacticaES.Tests.cs`](tests/csharp/ComunicacionTacticaES.Tests.cs) (`61` aserciones ejecutadas contra stubs + los `318` WAVs reales de `STREETS\`) y [`tests/csharp/run_csharp_tests.ps1`](tests/csharp/run_csharp_tests.ps1).
- **Suite Python `unittest` (`26` pruebas):** [`test_phonetic_map.py`](tests/test_phonetic_map.py), [`test_contracts_and_templates.py`](tests/test_contracts_and_templates.py), [`test_audio_dsp_synthetic.py`](tests/test_audio_dsp_synthetic.py), [`test_tools_and_localization.py`](tests/test_tools_and_localization.py), [`test_repo_hygiene.py`](tests/test_repo_hygiene.py) y [`test_gtav_integration.py`](tests/test_gtav_integration.py), más ejecutor unificado [`tools/qa/run_all_checks.ps1`](tools/qa/run_all_checks.ps1).
- **CI Dual Multi-SO (`.github/workflows/ci-audit.yml`):** ejecución automática en `ubuntu-latest` (Python + DSP sintético + higiene + XML) y `windows-latest` (compilación C# 5 x64 + pruebas C#).
- **Informe detallado y Wiki oficial (11 páginas):** [`docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md`](docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md), gobernanza ([`SECURITY.md`](SECURITY.md), [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md), `.editorconfig`, `.gitattributes`, `dependabot.yml`) y Wiki publicada en GitHub.

### Cambiado
- Compilado `ComunicacionTacticaES.dll` actualizado a `83,968 B` y sincronizado en paquete Release.

---

## [0.2.0] — 2026-12-02

### Añadido
- **`ComunicacionTacticaES.dll` v2.0 + `131` clips WAV tácticos:** telemetría viva de persecución (*bailout*, velocidad `+115` / `+160 km/h`, pérdida visual y **Ángel 1**), respuestas inteligentes MDT (robo vehicular con color + modelo real, órdenes de captura, licencias), alertas `10-33`, monitor autónomo **`EmsFireMonitor.cs`** (vivo vs `DOA` + Forense + Bomberos proactivos) y `14` charlas ambientales 10-8.
- **Motor acústico DSP v3.5 (`audio_dsp_v3.py`):** textura digital APCO P25/IMBE, MDC-1200, squelch variable, rotor real y regeneración de **`3,008` WAVs** (`0/0/0/0`).
- **Tabla fonética (`phonetic_map_es.py` / `docs/TABLA_FONETICA_ES.md`):** `309` calles, `101` zonas y alfabeto OTAN en español neutro al 100 %.

### Corregido
- Eliminadas `65` colisiones en `LSPDFRPartners`, reparado XML `</NOTIFICACIÓN>` en `686Callouts`, traducido caso Belladonna en `ChillLSCallouts`, purgados modismos y enriquecidos `19` XML de voz `GrammarPolice (es-ES)`.

---

## [0.1.0] — 2026-11-30

### Añadido
- Doblaje base completo al español del scanner y verificador acústico inicial (`verificar_realismo_final.py`).
