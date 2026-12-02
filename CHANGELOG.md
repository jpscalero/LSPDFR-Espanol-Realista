# Historial de Cambios (Changelog)

Todos los cambios relevantes de **LSPDFR Español Realista** se documentan en este archivo siguiendo [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [Versionado Semántico](https://semver.org/lang/es/).

---

## [Unreleased]

### Planificado (`v0.3.0`)
- `TypedEventBus` con matriz de enfriamientos y *Token Bucket*.
- Mezclador continuo `NAudio` (`MixingSampleProvider`) con *Sidechain Ducking* (`-7 dB` en `75 ms`).
- Caché DSP por hash `SHA-256` para transmisiones dinámicas de IA y métricas JSON asíncronas.
- Consulta el desglose completo `v0.3.0` → `v5.0.0` en [`docs/ROADMAP.md`](docs/ROADMAP.md).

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
- Compilado `ComunicacionTacticaES.dll` actualizado a `83,968 B` y sincronizado en paquete Release `v0.2.1`.

---

## [0.2.0] — 2026-12-02

### Añadido
- **`ComunicacionTacticaES.dll` v2.0 (`78,336 B`) + `131` clips WAV tácticos:**
  - Telemetría viva de persecución (`TickPursuitTelemetry`): detección de salto a pie (*bailout*), reportes cada ~23 s con velocidad real (`+115` / `+160 km/h`), rumbo cardinal, calle, zona, pérdida visual y cesión aérea automática a **Ángel 1** al detectar `polmav`.
  - Respuestas inteligentes en ordenador MDT (`OnVehicleLookedUp` / `OnPedLookedUp`) con empalme dinámico de color (`COLOUR\COLOR_*.wav`) y modelo real (`CAR_MODEL\0x*.wav`) en vehículos robados, órdenes de captura y licencias suspendidas.
  - Alerta prioritaria automática `10-33` por disparos o agente caído en escena y coordinación perimetral con `Médico 12`.
  - Monitor autónomo **`EmsFireMonitor.cs`**: despacho EMS/Bomberos con ubicación exacta, solicitud proactiva de bomberos por incendios activos (`World.GetAllFires()`) y detección clínica al llegar EMS entre traslado con vida o **fallecido en escena (`DOA`)** solicitando Medicina Forense.
  - Saludo de turno consciente de clima (`GET_RAIN_LEVEL`) y horario nocturno/diurno + `14` charlas realistas entre patrullas (incluyendo BOLO, K-9, SWAT y grúa).
- **Motor acústico DSP v3.5 (`tools/audio/audio_dsp_v3.py`):**
  - Simulación digital APCO P25 / Motorola IMBE (`imbe_p25_textura`), perfiles deterministas por indicativo, micro-clic PTT, tonos MDC-1200, squelch `44–62 ms`, cama de sirena distante en estrés y rotor real en unidad aérea.
  - Regeneración maestra de **`3,008` WAVs** entre `lspdfr\audio\scanner\` y `StopThePed\Audio\`.
- **Tabla fonética unificada (`tools/audio/phonetic_map_es.py` y `docs/TABLA_FONETICA_ES.md`):**
  - Estandarización estricta de **`309` calles**, **`101` zonas** y alfabeto LAPD/OTAN en español neutro al 100 % sin voces peninsulares mezcladas en el pool concatenado.
- **Ingeniería de repositorio, CI y hoja de ruta:**
  - Estructura completa para publicación open-source, plantilla segura `.example.ini` sin secretos, scripts portables con `GTAV_DIR` / `RPH_SDK_DLL` / `PYLIBS_DIR`, GitHub Actions (`ci-audit.yml`) y Roadmap `v0.2.0` → `v5.0.0`.

### Corregido
- **LSPDFRPartners:** eliminadas **`65` colisiones de frases** entre `PartnerSimpleCommands.xml` y `Commands.xml` (`0` colisiones en `191` frases únicas en `Radio\Custom\`) y ajustados los intervalos en `RadioSettings` (`320–560 s` / `240–440 s`) para prevenir agotamiento de cuota Gemini (`HTTP 429`).
- **686Callouts:** reparado cierre XML inválido `</NOTIFICACIÓN>` → `</NOTIFICATION>` en `TerroristAttack.xml` junto a mejoras en `General.xml` y `PedDescriptions.xml`.
- **ChillLSCallouts:** traducidas las `31` líneas restantes en inglés del caso Belladonna (`DeadBodyFound_es.xml`).
- **GrammarPolice (`es-ES`):** corregido typo `en persecusión` → `en persecución` y enriquecidos `19` archivos XML con comandos policiales naturales en español neutro.
- **PolicingRedefined / StopThePed / CompuLite / NPCIXML:** purga de modismos y traducción completa auditada sobre **`9,086` etiquetas XML** (`0` inglés residual).

---

## [0.1.0] — 2026-11-30

### Añadido
- Primera pasada completa de doblaje del scanner base de LSPDFR, GrammarPolice y packs de callouts mediante SAPI/Edge TTS y respaldo integral de archivos originales en inglés.
- Script base de verificación acústica (`verificar_realismo_final.py`) garantizando formato, RMS `3000–9000`, pico `8000–32767` y silencios `4–120 ms`.
