# Historial de Cambios (Changelog)

Todos los cambios relevantes de **LSPDFR Español Realista** se documentan en este archivo siguiendo [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [Versionado Semántico](https://semver.org/lang/es/).

---

## [Unreleased]

### Planificado (`v0.4.0`)
- Motor concatenativo PCM *Overlap-Add* (`PhraseStitcherEngine : ISampleProvider`) con ventana de Hann (`6 ms`) sin cortes ni silencios rígidos entre palabras.
- Sub-banco fonético OTAN/dígitos/agencias (~95 micro-clips) para vocalización real de matrículas y jurisdicciones (`LSPD`, `LSSD`, `SAHP`).
- Detección geométrica de intersecciones viales (`±35 m`).
- Consulta el desglose completo `v0.3.0` → `v5.0.0` en [`docs/ROADMAP.md`](docs/ROADMAP.md).

---

## [0.3.0] — 2026-12-03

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
