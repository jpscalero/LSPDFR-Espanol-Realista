# Auditoría profunda — LSPDFR Español Realista

**Fecha:** 2026-12-04  
**Versión de código:** `v0.3.0` (sin publicar)  
**Alcance:** repositorio, instalación activa de GTA V/LSPDFR, audio del scanner, XML/INI, DLL C#, herramientas Python, instaladores, documentación, CI y logs de RAGE Plugin Hook.

Este documento reúne **todos los hallazgos** de la auditoría, con estado, evidencia y lo que queda pendiente de verificación en partida. No se publicó ninguna release ni se hizo push.

---

## 1. Resumen ejecutivo

| Hallazgo | Cantidad | Estado |
| :--- | ---: | :--- |
| Variantes de voz ausentes en las 16 carpetas de oficial | **250** | **Corregido**: 704/704 archivos, 0 ausentes |
| Frases `PlayAction` sin resolver en el log | **3** | **Corregido** en datos; pendiente reinicio |
| Variaciones de outfit sin `ScriptName` | **78** (29 + 49) | **Corregido** en datos; pendiente reinicio |
| Variaciones de outfit sin `Gender` | **47** | **Corregido** en datos; pendiente reinicio |
| `GetOutfitVariation: Failed to find outfit` | **29** | Pendiente de reinicio; causa probable en LSPDFR |
| Errores de AAIC `No Units could be called` | **10** (18 intentos) | Config/DLL corregidos; pendiente reinicio |
| `NotImplementedException` / `NullReferenceException` de LSPDFR | **2 / 1** | Terceros: núcleo de LSPDFR, no del pack |
| `DistributeCops: Assigned to same suspect` | **67** | Aviso interno de LSPDFR; no es del pack |
| `Path without extension: lspdfr/data/custom` / `chars` | **20 / 2** | Aviso interno de LSPDFR; no es del pack |
| XML malformados en traducciones stock de 686Callouts | **9** | Terceros, solo fr/sk/tr/vi; no modificados |
| Duplicados INI detectados | **4** | Falsos positivos: líneas `//` de 686Callouts |
| Tests Python | **37** | **OK** |
| Aserciones C# | **530** | **OK** |
| E2E instalador/desinstalador | **1** | **OK** |
| Verificador de audio con referencia inglesa | **3,101** | **0/0/0/0** |
| Cobertura de las 16 voces | **704** | **0 faltantes, 0 fuera de formato/nivel/silencio** |

---

## 2. Audio: cobertura total de las 16 voces

### 2.1 Problema

LSPDFR elige la carpeta `s_*` según el modelo/outfit del oficial y busca la frase dentro de esa carpeta. Si la variante no existe, cae a una voz aleatoria y puede mezclar inglés y español. El log mostraba:

```text
PlayAction: Failed to find REPORT_SUSPECT_SPOTTED, reverted to random voice
PlayAction: Failed to find HELI_APPROACHING_DISPATCH, reverted to random voice
```

La unión de frases de las 16 carpetas era de **44 nombres**, pero varias carpetas tenían entre 6 y 32 ausencias. Faltaban **250 archivos** en total.

### 2.2 Corrección

- Se añadió la herramienta reproducible [`tools/audio/completar_cobertura_voces.py`](../tools/audio/completar_cobertura_voces.py).
- Calcula la unión de las 16 carpetas, genera solo las variantes ausentes y conserva el rate de las variantes ya existentes de la misma frase.
- Usa la voz y el perfil DSP que corresponden a cada carpeta/frase (`UNIT_GROUND`, `UNIT_AIR`, etc.).
- Resultado: **704 archivos** (44 frases × 16 voces), **0 ausentes**.
- Se mantuvieron las 16 kHz/24 kHz existentes; un archivo histórico de `HELI_MAYDAY_DISPATCH_02.wav` está a 22.05 kHz y coincide con su referencia inglesa, por lo que no es un error.

### 2.3 Verificación

```text
Carpetas: 16
Unión: 44
Total: 704
Ausentes: 0
Formato/RMS/silencios incorrectos: 0
```

El test `test_all_16_voice_sets_cover_scanner_union` recorre los 704 archivos y exige:

- existencia en las 16 carpetas;
- mono, PCM 16-bit;
- rate compatible con la referencia inglesa o una variante hermana (±4 Hz);
- RMS 3000–9000;
- silencio inicial y final de 4–120 ms.

Además, `verificar_realismo_final.py` sigue validando los **3,101** WAV con referencia inglesa: **0 formato, 0 nivel, 0 silencios, 0 ilegibles**.

---

## 3. Outfits: variaciones sin nombre y sin género

### 3.1 `outfits.xml`

29 variaciones derivadas (`<Base>`) no tenían `<ScriptName>`. LSPDFR avisaba:

```text
No name for outfit variation at line 23
...
```

Se añadieron 29 `ScriptName` únicos con el patrón `outfit_base_variacion`, sin tocar componentes, nombres ni géneros. Respaldo:

```text
lspdfr/data/outfits.xml.before-scriptnames-2026-12-04
```

### 3.2 `cop_presets_outfits.xml`

El archivo stock de presets tenía:

- **49** variaciones sin `ScriptName`;
- **47** variaciones sin `Gender`;
- **106** variaciones totales en 55 outfits.

Se añadieron los 49 nombres y los 47 géneros. El género se infiere del `ScriptName` del outfit (`preset_f_*` = femenino) y del `<Base>` (`f_base`/`m_base`), sin cambiar ningún componente. Respaldo:

```text
lspdfr/data/cop_presets_outfits.xml.before-scriptnames-2026-12-04
```

Resultado: **0 variaciones sin nombre y 0 sin género** en ambos archivos. El test `test_outfits_variations_have_name_and_gender` lo comprueba y detecta duplicados de `ScriptName`.

### 3.3 Pendiente

El log también muestra **29** avisos:

```text
GetOutfitVariation: Failed to find outfit lspd_cop/mp_fib/mp_fib_shirt/mp_iaa
```

Son llamadas internas de LSPDFR antes de asignar el outfit base (`m_base`/`f_base`); el juego continúa y aplica el outfit. No se puede confirmar que desaparezcan hasta reiniciar. No se tocaron los componentes stock para no alterar apariencias.

---

## 4. Metadatos y pipeline

- **`pyproject.toml`:** versión de herramientas `0.2.2` → `0.3.0`, alineada con el código/DLL v0.3.0. La última release publicada sigue siendo `v0.2.2`; no hay tag ni ZIP `v0.3.0`.
- **`format_from_backup()`:** cuando no hay referencia inglesa ni archivo previo, usa **24 kHz** en vez de 32 kHz (causa de las variantes nuevas fuera de formato).
- **`verificar_realismo_final.py`:** el docstring ahora aclara que valida los WAV con referencia inglesa; la cobertura de las 16 voces se valida en el test de integración.
- **README:** `3,040` WAVs base + `250` variantes nuevas (704 archivos finales); `530` aserciones C#; enlace a este informe.
- **CHANGELOG:** cobertura de 250 variantes, outfits y 37 tests.

---

## 5. Errores de terceros o stock no modificados

### 5.1 AAIC: unidades no asignadas

Log de la sesión 11:54–13:53:

- **18** `Starting new AmbientResponse`;
- **10** `No Units could be called`;
- **0** asignaciones.

Ya se retiró el `OutstandingWarrant.dll` obsoleto (requisito del autor) y se restauró `UseUltimateBackupUnits=True`, la configuración que funcionó el 29/11. **Requiere reiniciar GTA V/LSPDFR** para cargar los 6 AiCallouts y la configuración nueva. Si tras reiniciar sigue fallando, el fallback interno de AAIC no encuentra `StandingAmbientAI`; el workaround es generar una unidad desde F8. No es un fallo del pack de voces.

### 5.2 Núcleo de LSPDFR

```text
System.NotImplementedException ... Cooldown.cs / BackupManager.cs
System.NullReferenceException ... TaskCopChasePedAdv.cs:1621 / PoliceComputer.cs:559
```

Son excepciones internas de LSPDFR, no de `ComunicacionTacticaES.dll`. No se pueden corregir desde este repositorio sin modificar el núcleo del mod.

### 5.3 Traducciones stock de 686Callouts

9 XML malformados, todos en idiomas que el pack español no usa:

```text
plugins/LSPDFR/686Callouts/Translations/fr/Callouts/TrafficStopBackup.xml
plugins/LSPDFR/686Callouts/Translations/sk/Callouts/AttemptedBreakIn.xml
plugins/LSPDFR/686Callouts/Translations/tr/General/PedDescriptions.xml
plugins/LSPDFR/686Callouts/Translations/vi/Callouts/AreaSurveillance.xml
plugins/LSPDFR/686Callouts/Translations/vi/Callouts/AttemptedBreakIn.xml
plugins/LSPDFR/686Callouts/Translations/vi/Callouts/DisorientatedIndividual.xml
plugins/LSPDFR/686Callouts/Translations/vi/Callouts/FareDodger.xml
plugins/LSPDFR/686Callouts/Translations/vi/Callouts/PhotographyofPoliceStation.xml
plugins/LSPDFR/686Callouts/Translations/vi/Callouts/Solicitation.xml
```

No se modificaron para no tocar traducciones de terceros. Se recomienda actualizar 686Callouts o eliminar esos idiomas si no se usan.

### 5.4 Avisos internos de LSPDFR

- **67** `DistributeCops: Assigned to same suspect, skipping`: lógica interna de asignación de sospechosos.
- **20** `Path without extension: lspdfr/data/custom` + **2** `lspdfr/chars`: LSPDFR intenta cargar directorios/ rutas sin extensión; el directorio `custom` existe vacío y el juego continúa.
- **29** `GetOutfitVariation`: ver §3.3.

---

## 6. Verificación ejecutada

| Comprobación | Resultado |
| :--- | :--- |
| `python -m unittest discover -s tests -v` | **37 tests OK** |
| `tests/csharp/run_csharp_tests.ps1` | **530 aserciones OK** |
| `tests/csharp/test_powershell_and_installer_e2e.ps1` | **E2E OK** (instalación, SHA-256, doctor, desinstalación) |
| `tools/qa/verificar_realismo_final.py` | **3,101 WAV — 0/0/0/0** |
| Cobertura de 16 voces | **704/704 — 0 faltantes, 0 formatos/niveles/silencios malos** |
| XML activos | **830 parseados; 9 malformados stock (686 fr/sk/tr/vi)** |
| INI | **12 parseados; 0 duplicados reales** (4 falsos `//`) |
| Documentación | **34 Markdown; 0 enlaces locales rotos** |
| Secretos/rutas absolutas | **0 hallazgos** |
| Logs `asiloader`, `ELS`, `AdvancedHookV`, `DynamicPlateGenerator` | **Sin errores** |
| `EasyHook.log` | Solo trazas de fallback de asignación de memoria; no son errores |
| `git status` | Cambios sin commit; no se hizo push |

---

## 7. Limitaciones

1. **No se reinició GTA V/LSPDFR** durante esta auditoría: el log sigue siendo el de la sesión vieja (13:53). No se puede confirmar en partida la desaparición de los avisos de outfit, la asignación de AAIC ni la escucha subjetiva.
2. **No se hizo escucha subjetiva** de los 704 WAV; la validación es objetiva (formato, RMS, picos, silencios, espectro del DSP y tests).
3. Los **9 XML stock** de 686Callouts y las excepciones del núcleo de LSPDFR quedan documentados, no corregidos.
4. El conteo de **135 XML** del ZIP `Localization-XML-Configs-v0.2.2` frente a los **136** que anuncia el README queda pendiente de decidir al empaquetar v0.3.0.
5. No se generó el paquete `v0.3.0` ni se publicó nada; `dist/` sigue con los artefactos v0.2.x y el DLL v0.3.0.

---

## 8. Reproducción

```bash
# Tests Python
python -m unittest discover -s tests -v

# Verificador con referencia inglesa
python tools/qa/verificar_realismo_final.py

# Test específico de las 16 voces y outfits
python -m unittest tests.test_gtav_integration -v

# C# y E2E (Windows)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/csharp/run_csharp_tests.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/csharp/test_powershell_and_installer_e2e.ps1

# Herramienta de cobertura (requiere PYLIBS_DIR con edge_tts/miniaudio)
python tools/audio/completar_cobertura_voces.py --dry-run
```

---

## 9. Respaldos

- `lspdfr/data/outfits.xml.before-scriptnames-2026-12-04`
- `lspdfr/data/cop_presets_outfits.xml.before-scriptnames-2026-12-04`
- `_backup_audio_es_v035_pre_realism_2026-12-04/`
- `_backup_audio_tactica_pre_realism_2026-12-04/`

**Para aplicar los cambios de audio/outfits/AAIC hay que cerrar GTA V/LSPDFR y volver a iniciar.**

---

## 10. Actualización 2026-12-04 — Radio ↔ realidad

### 10.1 Qué se corrigió

La radio podía anunciar actores que no existían: un acompañante en un callout, el refuerzo de una persecución, Ángel 1 sin helicóptero, un `10-15` sin detenido, Bomberos sin máquina o charlas sobre zonas, clima y unidades que no estaban en el mundo. Se añadió `RadioRealityBinder.cs` y se condicionaron las transmisiones:

| Anuncio | Antes | Ahora |
| :--- | :--- | :--- |
| Acompañante en callout | Línea fija al `68 %` | Pide `LocalUnit` real; sin concesión no hay línea |
| Refuerzo de persecución / *bailout* / `10-33` | Siempre sonaba | Pide `LocalUnit` (`Pursuit`/`Code3`); sin concesión no hay línea |
| Ángel 1 | `35 %` de líneas sin helicóptero | Solo con `polmav` real a `420 m`; si falta, se pide en silencio |
| Cierre de persecución | Siempre decía `10-15` | Solo si el sospechoso está detenido o abatido |
| Bomberos proactivos | Se anunciaba sin unidad | Pide `Firetruck` antes de anunciar |
| `10-33` con Médico 12 | Se anunciaba siempre | Solo si la ambulancia se pidió |
| Apoyo en control vehicular | Línea aleatoria | Solo con patrulla real a `150 m` |
| Charlas ambientales | 14 guiones fijos | `22` guiones filtrados por zona, lluvia, noche, tráfico denso, K-9/SWAT/grúa presentes y EMS reciente |
| Bomberos en escena | "Foco extinguido" a los 12 s | Solo si no queda ningún incendio a `45 m` de la máquina |

Todas las peticiones usan la sobrecarga `exactLocation: true`, de modo que la unidad aparece en el servicio y no en una comisaría lejana. Si la API devuelve `null`, `RadioUnitSpawner` crea una patrulla, ambulancia o bomberos reales en una calle a 45–220 m, con sirena y conductor. Cada resultado se registra en `RagePluginHook.log` como `Radio-realidad: …`; si tampoco hay respaldo, la línea no se emite.

### 10.2 Verificación

```text
CSharp Tests PASSED: 530 assertions.
Python: 37 tests OK (tras desplegar el DLL nuevo).
AUDIO TACTICA: 147/147 WAVs (8 pares ambientales nuevos: AMB_15–AMB_22).
DLL: 154,112 B — SHA-256 2f1ae6d0…
```

### 10.3 Límites que siguen fuera del pack

- Las líneas del **scanner nativo de LSPDFR** no pasan por el binder: si LSPDFR pide una frase con una voz `s_m_y_sheriff_01_*` o `s_m_y_hwaycop_01_*`, sigue cayendo a voz aleatoria porque esas carpetas no existen en el scanner.
- **`AmbientAICallouts`** sigue fallando en su propia asignación. Log del 4/12 tras reiniciar: `51` `AmbientResponse`, `18` fallos `No Units could be called`, `NullReferenceException` interno y `4 de 4` fallos consecutivos antes de rendirse. No es código de este repositorio.
- La confirmación en partida del binder requiere reiniciar GTA V para que RPH cargue el DLL `154,112 B`; el resultado de cada petición (LSPDFR, respaldo propio u omisión) queda en `RagePluginHook.log` con el prefijo `Radio-realidad:`.
- El indicativo que suena sigue siendo el fijo del WAV (`2-Adam-12`, `3-Lincoln-14`, `4-Adam-10`, `Sargento 14`). La unidad que se genera es real, pero LSPDFR puede asignarle otro indicativo; igualar ambos exigiría que LSPDFR aceptara un callsign forzado en `RequestBackup`, que su API pública no expone.
