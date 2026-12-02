# Informe de Auditoría Profunda, Correcciones y Estado Final (`v0.2.1`)

**Fecha:** 2026-12-02  
**Alcance auditado:** Código fuente C# (`src/ComunicacionTacticaES/`), compilador y `.csproj`, `15` scripts Python (`tools/`), `3,263` archivos WAV e `144+` XML en GTA V Legacy, `RagePluginHook.log`, `LSPDFRPartners\Logs` y suite CI.

---

## 1. Resumen Ejecutivo: Qué Fallaba vs Cómo Ha Quedado

Durante la auditoría integral previa a ampliar las pruebas automatizadas se detectaron **9 fallos reales** (4 críticos/funcionales en el plugin C#, 4 en scripts/auxiliares Python y 1 falso positivo en expresiones regulares de traducción). Todos quedaron corregidos, compilados, desplegados en GTA V y blindados mediante **61 aserciones en C# nativo (`csc.exe x64`)** y **26 pruebas `unittest` en Python**.

| Indicador Auditado | Estado Anterior (`v0.2.0`) | Estado Nuevo Verificado (`v0.2.1`) |
| :--- | :---: | :---: |
| **Calles del scanner resueltas por `LocationResolver.cs`** | `142 / 309` (`167` fallaban en silencio) | **`309 / 309` (`0` fallos — `100 %`)** |
| **Preservación de stems sin toma `_01` (`_ST`, `_1`, `ROUTE_68`)** | Amputaba el sufijo final | **100 % preservados** |
| **Zonas rurales/industriales en subtítulos (`ZoneTranslations`)** | `40` traducciones (`GWC`, `Redwood`, etc. en inglés) | **`73` traducciones + `Route`/`Runway` en español** |
| **Guardas `null` de ubicación en `TransmissionLibrary.cs`** | Riesgo de `NullReferenceException` en `5` métodos | **Todas protegidas + simetría `OPEN/CLOSER`** |
| **Helpers en `tools/audio/legacy/`** | Faltaba `render_sapi.ps1` | **`render_sapi.ps1` incluido y verificado** |
| **Intervalos seguros anti-`429` en `fix_texts_and_configs.py`** | Sobrescribía a `210–420 / 110–240 s` | **Alineado a `320–560 / 240–440 s`** |
| **Cobertura de pruebas automatizadas** | `9` tests Python (solo `ubuntu-latest`) | **`26` tests Python + `61` aserciones C# (`ubuntu` + `windows` CI)** |
| **Compilación `ComunicacionTacticaES.dll`** | `78,336 B` | **`83,968 B` sincronizado con GTA V** |

---

## 2. Catálogo Detallado: Error, Causa Raíz, Corrección y Estado Nuevo

### `ERR-01` — Pérdida silenciosa de `167 / 309` calles (`54 %`) en `LocationResolver.NormalizeKey`
- **Archivo afectado:** [`src/ComunicacionTacticaES/LocationResolver.cs`](../src/ComunicacionTacticaES/LocationResolver.cs)
- **El Error:** `NormalizeKey` ejecutaba reemplazos por subcadena (`.Replace(" ST", " STREET")`, `.Replace(" AVE", " AVENUE")`, `.Replace(" DR", " DRIVE")`) directamente sobre el texto con espacios. Como las palabras completas ya contenían `" ST"`, `" AVE"` y `" DR"` después del espacio, **`"Power Street"` se corrompía a `"POWERSTREETREET"`**, `"Elgin Avenue"` a `"ELGINAVENUENUE"` y `"Alhambra Drive"` a `"ALHAMBRADRIVEIVE"`. Además, los WAV del scanner con guiones bajos (`CENTURY_BLVD`, `POPULAR_ST`, `PORTOLA_DR`) no tenían espacio delante de la abreviatura y jamás se expandían al indexarse.
- **La Corrección:**
  1. Eliminar apóstrofes antes de tokenizar (`Adam's` → `ADAMS`) para no partir `'S` en `SOUTH`.
  2. Sustituir todo separador no alfanumérico (`_`, `.`, `-`) por espacios, dividir por tokens exactos y expandir mediante `ExpandToken(token)` únicamente **palabras completas** (`BLVD`, `AVE`, `ST`, `DR`, `RD`, `FWY`, `HWY`, `PKWY`, `LN`, `PL`, `CT`, `MT`, `N/S/E/W`) junto a alias ortográficos del juego base (`BOLLINGBROKE`→`BOLINGBROKE`, `CHILLIAD`→`CHILIAD`, `GRANDE`→`GRAND`, `PORCOPIO`→`PROCOPIO`).
- **Cómo ha quedado:** Simulando e invocando directamente `.NET` sobre los **`318` archivos de `STREETS\` (`309` calles únicas)** y **`110` de `AREAS\` (`101` zonas únicas)**, la tasa de fallo bajó de **`167` a `0` (`100 %` de resolución)**.

---

### `ERR-02` — Amputación de sufijos no numéricos (`_ST`, `_1`, `_68`) en `LocationResolver.IndexFolder`
- **Archivo afectado:** [`src/ComunicacionTacticaES/LocationResolver.cs`](../src/ComunicacionTacticaES/LocationResolver.cs)
- **El Error:** `if (uIdx > 2 && stem.Length - uIdx <= 3)` recortaba cualquier segmento de 1 o 2 caracteres tras el último `_`. En archivos reales del scanner sin sufijo de toma `_01` (como `STREET_DUTCH_THOMPSON_ST.wav` o `STREET_RUNWAY_1.wav`), amputaba `_ST` y `_1`.
- **La Corrección:** Se restringió el recorte estrictamente a sufijos numéricos de toma con cero inicial `_0\d` (`stem.Length - uIdx == 3 && stem[uIdx + 1] == '0' && char.IsDigit(stem[uIdx + 2])`).
- **Cómo ha quedado:** Verificado por prueba C# dedicada (`TestNormalizeKeyAndRegressions` y `TestScannerResolutionSyntheticAndLive`) preservando íntegros `DUTCH_THOMPSON_ST`, `RUNWAY_1` y `ROUTE_68`.

---

### `ERR-03` — Zonas rurales/industriales y carreteras `Route`/`Runway` sin traducción en subtítulos
- **Archivo afectado:** [`src/ComunicacionTacticaES/LocationResolver.cs`](../src/ComunicacionTacticaES/LocationResolver.cs)
- **El Error:** En partidas reales (verificado en `LSPDFRPartners\Logs`), zonas como `GWC and Golfing Society` o `Redwood Lights Track`, distritos cardinales (`East Vinewood`, `South Los Santos`, `North Chumash`) e hitos (`Galileo Observatory`, `Braddock Tunnel`, `NOOSE HQ`, etc.) aparecían en inglés en los subtítulos de radio, y `FormatStreetES` no reconocía prefijos `"Route ..."` / `"Runway ..."` ni sufijos `" Approach"`, `" Access Road"`, `" Promenade"`, `" Ridge"`, `" Incline"`, `" Circus"`.
- **La Corrección:** Ampliación de `ZoneTranslations` (`+32` entradas hasta `73` equivalencias) y reglas completas en `FormatStreetES`.
- **Cómo ha quedado:** Validado automáticamente mediante `TestFormatsAndZones` en C# (`Route 68` → `Ruta 68`, `Runway 1` → `Pista 1`, `GWC and Golfing Society` → `Club de Golf de Los Santos`, etc.).

---

### `ERR-04` — Guardas `null` faltantes en `TransmissionLibrary.cs`
- **Archivo afectado:** [`src/ComunicacionTacticaES/TransmissionLibrary.cs`](../src/ComunicacionTacticaES/TransmissionLibrary.cs)
- **El Error:** Los métodos `BuildTrafficStopStart`, `BuildPursuitStart`, `BuildPursuitBailout`, `BuildPursuitVisualLost` y `BuildGunfire1033Alert` leían `loc.StreetDisplayES` / `loc.ZoneDisplayES` antes de comprobar `loc != null`. Además `BuildVehicleLookupResult` solo validaba `TS_PLATE_CLEAN_OPEN.wav` sin comprobar `TS_PLATE_CLEAN_CLOSER.wav`.
- **La Corrección:** Inserción de guardas ternarios seguros y verificación simétrica de `OPEN` + `CLOSER`.
- **Cómo ha quedado:** Validado en `TestTransmissionNullGuardsAndQueue` invocando todos los constructores con `loc = null` (`0` excepciones).

---

### `ERR-05` — Script auxiliar `render_sapi.ps1` faltante en `tools/audio/legacy/`
- **Archivos afectados:** [`tools/audio/legacy/render_sapi.ps1`](../tools/audio/legacy/render_sapi.ps1), `doblar_scanner_es.py`, `doblar_grammarpolice_es.py`
- **El Error:** Ambos scripts heredados construían `PS1 = os.path.join(AQUI, "render_sapi.ps1")`, pero dicho archivo no había sido copiado al repositorio.
- **La Corrección:** Incorporado [`tools/audio/legacy/render_sapi.ps1`](../tools/audio/legacy/render_sapi.ps1) limpio (sin rutas personales) y protegido por la prueba `test_legacy_helper_render_sapi_exists_and_safe`.

---

### `ERR-06` — `phonetic_map_es.py` exportaba `TABLA_FONETICA_ES.md` fuera de `docs/`
- **Archivo afectado:** [`tools/audio/phonetic_map_es.py`](../tools/audio/phonetic_map_es.py)
- **El Error:** Al ejecutar `python tools/audio/phonetic_map_es.py`, `__main__` escribía en `tools/audio/TABLA_FONETICA_ES.md` creando un duplicado desfasado en lugar de actualizar [`docs/TABLA_FONETICA_ES.md`](TABLA_FONETICA_ES.md).
- **La Corrección:** Actualizada la ruta de destino hacia `docs/TABLA_FONETICA_ES.md` y verificada mediante `test_phonetic_map_export_points_to_docs`.

---

### `ERR-07` — `fix_texts_and_configs.py` revertía intervalos de cuota Gemini a `210–420 / 110–240 s`
- **Archivo afectado:** [`tools/localization/fix_texts_and_configs.py`](../tools/localization/fix_texts_and_configs.py)
- **El Error:** Aunque la instalación y plantillas ya usaban intervalos de conservación de cuota (`320–560 s` / `240–440 s`) tras detectar `HTTP 429` a los `58 min`, el script mantenía los valores antiguos.
- **La Corrección:** Actualizado a `320 / 560` y `240 / 440` y protegido por `test_fix_texts_quota_intervals_match_template`.

---

### `ERR-08` — Dependencia innecesaria de `edge_tts` en `auditoria_integral_final.py` y `ResourceWarning`
- **Archivos afectados:** [`tools/qa/auditoria_integral_final.py`](../tools/qa/auditoria_integral_final.py), [`src/ComunicacionTacticaES/build.ps1`](../src/ComunicacionTacticaES/build.ps1)
- **El Error:** `auditoria_integral_final.py` importaba todo `build_tactica_audio_es.py` (exigiendo `edge_tts`/`miniaudio`) únicamente para obtener `len(CLIPS)`, y dejaba 2 descriptores de fichero sin bloque `with`. En paralelo se verificó que `v4.0.30319\csc.exe` (C# 5) rechaza `/deterministic+` (`CS2007`), manteniéndose `<Deterministic>true</Deterministic>` exclusivo para `.csproj`/MSBuild y sincronizando el nuevo binario en `dist/` y GTA V (`83,968 B`).
- **La Corrección:** Respaldo mediante parseo AST puro de `CLIPS`, cierre estricto con `with open(...)` y verificación de contrato `131 == 131` + firma PE en `tests/test_contracts_and_templates.py` y `tests/test_gtav_integration.py`.

---

### `ERR-09` — Falso positivo de expresión regular sin bordes de palabra en `translate_xml_dialogues.py`
- **Archivo afectado:** [`tools/localization/translate_xml_dialogues.py`](../tools/localization/translate_xml_dialogues.py)
- **El Error:** `BAD_MACHINE_PAT` incluía `Hara que` sin límites de palabra `\b`, disparando una falsa coincidencia dentro de la frase válida `"una cu[c]hara quemada y un hisopo de algodón"`.
- **La Corrección:** Añadidos delimitadores `\b` estrictos (`\bHara que\b`, `\bvosotros\b`, `\btío\b`, `\bsalpicadero\b`, `\bsois\b`, etc.) y verificado contra el diccionario completo de `ITEM_MAP` (`test_pr_items_and_grammar_police_dictionaries`).

---

## 3. Cómo Ha Quedado el Repositorio (`tests/` + CI Dual + QA Integrado)

```mermaid
flowchart LR
    RUN["tools/qa/run_all_checks.ps1"] --> PYC["1. python -m compileall -f -q tools tests"]
    RUN --> CS["2. tests/csharp/run_csharp_tests.ps1 (61 aserciones CLR x64 + 318 WAVs STREETS)"]
    RUN --> BUILD["3. src/ComunicacionTacticaES/build.ps1 -> dist/ComunicacionTacticaES.dll (83,968 B)"]
    RUN --> UT["4. python -m unittest discover -s tests -v (26 pruebas)"]
    UT --> DSP["DSP Sintetico (10 perfiles 0/0/0/0 + estereo + determinismo)"]
    UT --> FON["Fonetica (NATO A-Z, calles, areas, 0 modismos)"]
    UT --> LOC["Herramientas Localizacion (BOM, deduplicacion XML, detectores)"]
    UT --> CON["Contratos (C#5, 131==131 WAVs, .csproj/build.ps1/INI)"]
    UT --> HYG["Higiene (0 secretos, 0 rutas privadas, XML, links)"]
    UT --> LIVE["GTA V Real (auditoria_integral + verificar_realismo_final 3101 0/0/0/0)"]
```

### Evidencia Directa de Verificación Tras la Última Edición

1. **Pruebas C# compiladas y ejecutadas (`tests/csharp/run_csharp_tests.ps1`):**
   - **`CSharp Tests PASSED: 61 assertions.`** (`0` errores, `0` warnings de compilación).
   - Validación real dentro de .NET `LocationResolver` contra **`318` WAVs de `STREETS\`**: **`0` fallos**.
2. **Suite completa Python (`python -m unittest discover -s tests -v`):**
   - **`Ran 26 tests in 2.555s — OK`** (`0` fallos, `0` errores, `0` skips en entorno Windows).
3. **Auditoría integral y verificador acústico sobre GTA V Legacy:**
   - `auditoria_integral_final.py`: **`131 / 131`** WAV tácticos OK, **`144`** XML válidos, **`191`** frases `LSPDFRPartners` con **`0`** colisiones, **`0`** restos de inglés en **`9,086`** etiquetas, DLL **`83,968 B`** sincronizada con `dist\ComunicacionTacticaES.dll`.
   - `verificar_realismo_final.py`: **`3,101`** WAV comprobados — **`0 / 0 / 0 / 0`**.
4. **CI en GitHub Actions (`.github/workflows/ci-audit.yml`):**
   - Job `python-unit-and-hygiene` (`ubuntu-latest`): `compileall` + `unittest` (`numpy`/`scipy`) + higiene + XML.
   - Job `csharp-compile-and-unit-tests` (`windows-latest`): compilación completa en C# 5 x64 + ejecución automática de `run_csharp_tests.ps1`.
