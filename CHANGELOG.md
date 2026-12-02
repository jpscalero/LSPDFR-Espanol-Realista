# Historial de Cambios (Changelog)

Todos los cambios relevantes de **LSPDFR Español Realista** se documentan en este archivo siguiendo [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [Versionado Semántico](https://semver.org/lang/es/).

---

## [Unreleased]

### Añadido (Infraestructura de Repositorio, Wiki y Calidad)
- **Wiki Oficial en GitHub (10 páginas):** portada (`Home`), barra lateral navegable (`_Sidebar`), pie común (`_Footer`), guías de instalación, documentación profunda de `ComunicacionTacticaES`, motor acústico DSP v3.5, comandos de voz `GrammarPolice es-ES`, compilación/QA, FAQ y Roadmap extendido.
- **Suite de pruebas automatizadas (`tests/`):** validación offline con `unittest` para mapa fonético (`test_phonetic_map.py`), contratos 1:1 entre C# y clips WAV + compatibilidad C# 5 + plantillas INI (`test_contracts_and_templates.py`), y síntesis DSP sintética sobre todos los perfiles verificando estándar `0/0/0/0` (`test_audio_dsp_synthetic.py`).
- **Gobernanza y estándares profesionales:** [`SECURITY.md`](SECURITY.md), [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md), `.editorconfig`, `.gitattributes`, `.github/dependabot.yml` y `.github/ISSUE_TEMPLATE/config.yml`.
- **CI mejorado (`.github/workflows/ci-audit.yml`):** ejecución automática en GitHub Actions de `unittest` con `numpy` y `scipy` junto a la auditoría de higiene, compilación y validación XML.

### Planificado (`v0.3.0`)
- `TypedEventBus` con matriz de enfriamientos y *Token Bucket*.
- Mezclador continuo `NAudio` (`MixingSampleProvider`) con *Sidechain Ducking* (`-7 dB` en `75 ms`).
- Caché DSP por hash `SHA-256` para transmisiones dinámicas de IA y métricas JSON asíncronas.
- Consulta el desglose completo `v0.3.0` → `v5.0.0` en [`docs/ROADMAP.md`](docs/ROADMAP.md).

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
