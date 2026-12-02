# Historial de Cambios (Changelog)

Todos los cambios relevantes de **LSPDFR Español Realista** se documentan en este archivo siguiendo [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [Versionado Semántico](https://semver.org/lang/es/).

---

## [Unreleased]

### Añadido
- **Base jurídica EE. UU. para CompuLite (`localization/CompuLite/`):**
  - Reescritos e integrados en el repositorio y en el paquete `Localization-XML-Configs-*.zip` los archivos [`Charges.xml`](localization/CompuLite/Charges.xml) (`216` cargos penales/tráfico/CDL/ciberdelito/armas/narcóticos/corrupción/federales en `13` grupos), [`Citations.xml`](localization/CompuLite/Citations.xml) (`123` multas basadas en el *California Judicial Council Bail Schedule* en `7` grupos) y [`Localization.ini`](localization/CompuLite/Localization.ini).
  - Cobertura ampliada de códigos reales **CVC (`VC`)**, **Penal Code (`PC`)**, **Health & Safety (`HS`)**, **Business & Professions (`BP`)**, **Fish & Game / Harbors / Public Resources (`FGC`/`HNC`/`PRC`)** y **U.S. Code Federal (`18 USC` / `21 USC` / `26 USC` NFA / `49 USC` aviación / `8 USC`)**, con validación automática de esquema en [`tests/test_compulite_laws.py`](tests/test_compulite_laws.py).

### Planificado (`v0.3.0`)
- `TypedEventBus` con matriz de enfriamientos y *Token Bucket*.
- Mezclador continuo `NAudio` (`MixingSampleProvider`) con *Sidechain Ducking* (`-7 dB` en `75 ms`).
- Caché DSP por hash `SHA-256` para transmisiones dinámicas de IA y métricas JSON asíncronas.
- Consulta el desglose completo `v0.3.0` → `v5.0.0` en [`docs/ROADMAP.md`](docs/ROADMAP.md).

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
