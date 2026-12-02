# Informe Final (Edición Realismo v2.0 / DSP v3.5): Localización Integral al Español Neutro y Radio Táctica Realista (LSPDFR — GTA V Legacy)

**Fecha:** 2026-12-02  
**Indicativo de servicio unificado:** `1-Lincoln-18` (Carlos Mendoza)  
**Instalación objetivo:** `<GTAV_DIR>` (por defecto `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V`)  
**Repositorio fuente:** [`LSPDFR-Espanol-Realista`](../README.md)

---

## 1. Resumen Ejecutivo de Correcciones y Mejoras (Incluye Hallazgos Reales en Juego)

Partiendo de la base inicial y tras revisar registros reales de partida (`RagePluginHook.log` y `LSPDFRPartners\Logs`), se ejecutó una segunda ola de mejoras profundas en acústica, inteligencia táctica en vivo, reconocimiento de voz y textos ocultos:

1. **DSP v3.5 — Realismo acústico P25 / APX y concatenación CAD ultrarrápida (`3,008` WAVs re-renderizados):**
   - [`audio_dsp_v3.py`](../tools/audio/audio_dsp_v3.py) incorpora ahora:
     - **Textura digital APCO P25 / Motorola IMBE (`imbe_p25_textura`)** y **variación determinista de micrófono por unidad** (`330-410 Hz` / presencia `1.88-2.18 kHz` / cola squelch `44-62 ms` / micro-clic mecánico en PTT).
     - **Sirena distante y ambiente real de cabina (`cama_estres_patrulla`)** en transmisiones urgentes de persecución o disparos (`estres=True`).
     - **Módulo de rotor real (`cama_helicoptero` con fuente `rotor_1621.wav` o síntesis armónica)** exclusivo para unidad aérea `"Ángel"`.
     - **Cadencia CAD refinada y pausas mínimas de empalme (`lead=8ms`, `tail=9ms`)** en `DISPATCH_PIECE`, aumentando la velocidad de `es-US-PalomaNeural` a `+9%` y eliminando las dos últimas voces peninsulares (`es-ES`) de las carpetas de agentes para garantizar **español neutro al 100 %**.
2. **`ComunicacionTacticaES.dll` v2.0 (`78,336 B`) + `131` clips propios + empalme dinámico con el scanner:**
   - **Telemetría viva de persecuciones (`TickPursuitTelemetry`):**
     - Detecta cuando el sospechoso **salta del coche (`bailout`)** e inicia persecución a pie con calle y zona exactas.
     - Emite actualizaciones cada ~23 s leyendo velocidad real (moderada / elevada `+115 km/h` / extrema `+160 km/h`), rumbo (`DIRECTION_HEADING_*`), calle (`STREETS`) y zona (`AREAS`).
     - Detecta **pérdida de contacto visual (`Functions.IsPedVisualLost`)** y cede narración aérea a **Ángel 1** automáticamente cuando detecta un helicóptero `polmav` cercano.
   - **Consultas inteligentes en ordenador MDT (`OnVehicleLookedUp` y `OnPedLookedUp`):**
     - Verifica `vehicle.IsStolen` empalmando color (`COLOUR\COLOR_*.wav`) y modelo real (`CAR_MODEL\0xXXXXXXXX.wav`) del vehículo; alerta de alto riesgo si figura robado.
     - Verifica `persona.Wanted` y `persona.ELicenseState` alertando por orden de captura vigente o licencia suspendida/vencida.
   - **Alerta automática `10-33` (disparos / agente en peligro):** detecta fuego armado o agente caído en escena durante avisos/persecuciones y coordina respuesta Código 3 + alerta perimetral de `Médico 12`.
   - **Ambulancia (EMS) vivo/DOA y Bomberos proactivos ([`EmsFireMonitor.cs`](../src/ComunicacionTacticaES/EmsFireMonitor.cs)):**
     - Despacha EMS y Bomberos con lectura real de calle/zona; detecta incendios activos cercanos (`World.GetAllFires()`) para solicitar Bomberos por radio antes de que lleguen; y al llegar la ambulancia distingue paciente con vida (estabilización y traslado) vs **fallecido en escena (`DOA`) con solicitud de Medicina Forense**.
   - **Inicio de turno consciente de hora/lluvia + `14` charlas entre unidades:** incluye turno nocturno/diurno, advertencia real de lluvia (`GET_RAIN_LEVEL`), boletines `BOLO`, `K-9`, `SWAT`, `Grúa` y tránsito en `Médico 12`.
3. **Correcciones reales descubiertas en logs de partida y auditoría profunda de plugins:**
   - **LSPDFRPartners (colisiones XML y cuota Gemini):** detectado en logs que `PartnerSimpleCommands.xml` colisionaba con `Commands.xml` (`ven conmigo`) provocando `65` avisos en el log, y que `Gemini TTS` agotó la cuota gratuita a los `58` minutos (`HTTP 429`). Corregido en `LSPDFRPartners/Radio/Custom/PartnerSimpleCommands.xml` (`0` colisiones globales entre las `191` frases) y ajustado en [`RadioSettings.example.ini`](../templates/ini/RadioSettings.example.ini) (`RadioChatter 320-560s`, `RadioConversation 240-440s`) para conservar cuota durante sesiones largas sin restar vida a la radio. *(Nota: `LSPDFRPartners` regenera automáticamente `Radio\Default\` al arrancar y da prioridad oficial a `Radio\Custom\`, donde viven nuestras traducciones).*
   - **ChillLSCallouts (`DeadBodyFound_es.xml`):** traducidas las `31` cadenas de diálogos/notificaciones del caso Belladonna que seguían en inglés dentro del XML español.
   - **686Callouts (`TerroristAttack.xml`):** reparado cierre XML roto `</NOTIFICACIÓN>` -> `</NOTIFICATION>` + `General.xml` y `PedDescriptions.xml`.
   - **StopThePed, PolicingRedefined, NPCIXML & CompuLite:** eliminados modismos (`carné` -> `licencia de conducir`, `salpicadero` -> `tablero`, `¡Nope!`, `"callar el infierno"`), traducidos ítems de registro (`PatDownItems.xml` / `VehicleSearchItems.xml`), `Questions.xml` (`888`), `TrafficStopQuestions.xml` (`1,045`), `NPCIXML` (`6,107` etiquetas `<Response>`) y ampliado `CustomUnitNames.xml` (`1-ADAM-12`, `2-ADAM-12`, etc.).
   - **GrammarPolice (`es-ES`):** enriquecidos y corregidos `19` archivos XML de gramática de voz con [`enrich_grammar_police_es.py`](../tools/localization/enrich_grammar_police_es.py) (incluyendo corrección del typo `en persecusión` -> `en persecución` y añadido de `"central"`, `"recibido"`, `"despejado"`, `"verifique matrícula/placa"`, `"apoyo aéreo"`, etc.).

---

## 2. Verificación Técnica Ejecutada Tras Última Edición

1. **Verificador oficial heredado ([`verificar_realismo_final.py`](../tools/qa/verificar_realismo_final.py)):**
   - `Comprobados contra el ingles: 3101`
   - `Formato incorrecto: 0`
   - `Nivel fuera de rango: 0`
   - `Silencios fuera de 4-120 ms: 0`
   - `Ilegibles: 0`
2. **Auditoría integral final ([`auditoria_integral_final.py`](../tools/qa/auditoria_integral_final.py)):**
   - `[AUDIO TACTICA] total=131 (esperado=131) fmt_bad=0 rms_bad=0 sil_bad=0`
   - `[TACTICA C# REFS] wavs_referenciados=131 faltantes=0`
   - `[XML VALID] comprobados=144 invalidos=0`
   - `[PARTNERS CUSTOM] frases_unicas=191 colisiones=0`
   - `[RESTO INGLES XML] etiquetas=9086 coincidencias_en=0`
   - `[INIS/DLL] dll_ok=True (78336 B) | PartnersCallsign=1-Lincoln-18 | PartnersVoice=Gemini/gemini-3.8-flash-lite-tts | DynamicDispatchLang=es-ES | TacticaCallsign=1-Lincoln-18`

---

## 3. Archivos Clave del Proyecto

- **Herramientas Audio/DSP [`tools/audio/`](../tools/audio/):** [`audio_dsp_v3.py`](../tools/audio/audio_dsp_v3.py), [`phonetic_map_es.py`](../tools/audio/phonetic_map_es.py), [`TABLA_FONETICA_ES.md`](TABLA_FONETICA_ES.md), [`redoblar_maestro_es.py`](../tools/audio/redoblar_maestro_es.py), [`build_tactica_audio_es.py`](../tools/audio/build_tactica_audio_es.py).
- **Localización y QA [`tools/`](../tools/):** [`fix_texts_and_configs.py`](../tools/localization/fix_texts_and_configs.py), [`translate_pr_items_es.py`](../tools/localization/translate_pr_items_es.py), [`translate_xml_dialogues.py`](../tools/localization/translate_xml_dialogues.py), [`sync_partners_radio_es.py`](../tools/localization/sync_partners_radio_es.py), [`clean_extra_texts_es.py`](../tools/localization/clean_extra_texts_es.py), [`enrich_grammar_police_es.py`](../tools/localization/enrich_grammar_police_es.py), [`auditoria_integral_final.py`](../tools/qa/auditoria_integral_final.py), [`verificar_realismo_final.py`](../tools/qa/verificar_realismo_final.py).
- **Código C# v2.0 [`src/ComunicacionTacticaES/`](../src/ComunicacionTacticaES/):** [`Main.cs`](../src/ComunicacionTacticaES/Main.cs), [`Config.cs`](../src/ComunicacionTacticaES/Config.cs), [`LocationResolver.cs`](../src/ComunicacionTacticaES/LocationResolver.cs), [`AudioQueueManager.cs`](../src/ComunicacionTacticaES/AudioQueueManager.cs), [`TransmissionLibrary.cs`](../src/ComunicacionTacticaES/TransmissionLibrary.cs), [`EmsFireMonitor.cs`](../src/ComunicacionTacticaES/EmsFireMonitor.cs), [`build.ps1`](../src/ComunicacionTacticaES/build.ps1).
- **Paquetes de Release (`v0.2.0`):** `ComunicacionTacticaES-v0.2.0-win64.zip` (DLL + INI + `131` WAVs) y `Localization-XML-Configs-v0.2.0.zip` (XMLs traducidos + plantillas `.example.ini`).

---

## 4. Alcance Honesto y Límites del Motor Base

- Las voces nativas de peatones y policías NPC en calle (bancos `.awc` dentro de `.rpf`), las claves `<Text>` internas del reconocedor de `NPCIXML`, y cadenas embebidas en DLLs cerradas sin archivo de idioma externo siguen bajo las reglas originales del juego base / autor.
- La activación de `PolicingRedefined` es opcional (`StopThePed`/`UltimateBackup`/`CompuLite` están activos por defecto), aunque su carpeta también quedó completamente localizada en el paquete XML.
- Todas las instalaciones preservan respaldos locales `.before-es` / `_backup_*` para reversión inmediata.
