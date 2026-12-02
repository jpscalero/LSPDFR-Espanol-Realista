# LSPDFR Español Realista (`v0.2.0` → `v5.0.0`)

[![Release v0.2.0](https://img.shields.io/badge/release-v0.2.0-1f6feb?style=for-the-badge)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.0)
[![CI Audit](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci-audit.yml/badge.svg)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci-audit.yml)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg?style=for-the-badge)](LICENSE)
[![Platform](https://img.shields.io/badge/GTA%20V%20Legacy-RPH%20%7C%20.NET%204.7.2-2ea44f?style=for-the-badge)](#requisitos-y-compatibilidad)

Ecosistema completo de **localización integral al español neutro**, **síntesis neural con procesamiento acústico policial real (DSP v3.5 APCO P25 / Motorola APX)** y **plugin táctico nativo en C# (`ComunicacionTacticaES.dll`)** para **LSPDFR (GTA V Legacy)**, diseñado bajo protocolo policial estadounidense traducido con rigor y cero modificación de archivos núcleo del juego base (`.rpf` / `.awc`).

> 📖 Consulta el informe técnico detallado en [`docs/INFORME_TECNICO_v0.2.0.md`](docs/INFORME_TECNICO_v0.2.0.md), la tabla fonética unificada en [`docs/TABLA_FONETICA_ES.md`](docs/TABLA_FONETICA_ES.md) y la hoja de ruta técnica completa hasta `v5.0.0` en [`docs/ROADMAP.md`](docs/ROADMAP.md).

---

## Arquitectura del Sistema (`v0.2.0`)

```mermaid
flowchart TB
    subgraph JUEGO["GTA V Legacy + RagePluginHook + LSPDFR"]
        API["Eventos LSPDFR (OnDuty / Callout / TrafficStop / Pursuit / Arrest / MDT)"]
        WORLD["Entorno y Unidades (polmav, Firetruck, Ambulance, Lluvias, Incendios)"]
    end

    subgraph PLUGIN["ComunicacionTacticaES.dll (C# / .NET 4.7.2 x64)"]
        MAIN["Main.cs (Orquestador + Telemetria 10-33 / MDT / Persecuciones)"]
        RES["LocationResolver.cs (Calles, Zonas, Color + Modelo Real)"]
        EMS["EmsFireMonitor.cs (EMS vivo/DOA + Forense + Bomberos Proactivos)"]
        QUEUE["AudioQueueManager.cs (Cola Thread-Safe + Motor NAudio + Subtitulos)"]
    end

    subgraph AUDIO["Audio Neuronal + Motor DSP v3.5 (Python)"]
        EDGE["Edge Neural TTS (Español Neutro: Paloma, Alonso, Dalia, Gonzalo...)"]
        DSP["audio_dsp_v3.py (APCO P25 IMBE, APX 350-3000Hz, PTT, MDC-1200, Rotor, EMS)"]
        BANKS["3,008 WAVs Scanner/STP + 131 WAVs Tacticos"]
    end

    subgraph TEXTO["Localizacion y Voz de Plugins (XML / INI)"]
        PLUGS["StopThePed | PolicingRedefined | CompuLite | NPCIXML | 686/ChillLS | Partners"]
        GP["GrammarPolice (es-ES) + DynamicDispatch (es-ES)"]
    end

    API --> MAIN
    WORLD --> EMS
    MAIN --> RES
    EMS --> QUEUE
    RES --> QUEUE
    EDGE --> DSP --> BANKS --> QUEUE
    BANKS -. Empalme CAD Streets/Areas/Models .-> RES
    PLUGS --> API
    GP --> API
```

---

## Características Principales (`v0.2.0`)

1. **`ComunicacionTacticaES.dll` v2.0 (`78,336 B` + `131` WAVs propios):**
   - **Telemetría en vivo de persecuciones (`TickPursuitTelemetry`):** detecta abandono del vehículo a pie (*bailout*), actualiza velocidad real (`+115 km/h` / `+160 km/h`), rumbo cardinal, calle/zona exactas, pérdida visual y relevo aéreo automático con **Ángel 1** al detectar `polmav` cercano.
   - **Consultas inteligentes MDT (`OnVehicleLookedUp` / `OnPedLookedUp`):** empalma dinámicamente audio de color (`COLOUR\COLOR_*.wav`) y modelo real (`CAR_MODEL\0x*.wav`) cuando un vehículo figura robado, y alerta órdenes de captura activas o licencias suspendidas/vencidas.
   - **Alertas prioritarias `10-33`:** detección de disparos o agente herido en escena con activación automática Código 3 y respuesta perimetral de `Médico 12`.
   - **EMS vivo/DOA y Bomberos proactivos (`EmsFireMonitor.cs`):** seguimiento real desde despacho hasta escena, solicitud proactiva de bomberos al detectar fuego en el mundo (`World.GetAllFires()`), y distinción clínica al llegar EMS entre paciente trasladado con vida o **fallecido en escena (`DOA`)** solicitando Medicina Forense.
   - **Inicio de turno contextual + `14` charlas entre patrullas:** consciente de hora nocturna/diurna, lluvia (`GET_RAIN_LEVEL`), boletines BOLO, K-9, SWAT y grúa.
2. **Motor DSP v3.5 (`audio_dsp_v3.py` + `redoblar_maestro_es.py`):**
   - Re-renderizado de **`3,008` archivos WAV** entre `lspdfr\audio\scanner\` y `StopThePed\Audio\`.
   - **5 perfiles acústicos diferenciados:** `DISPATCH_PIECE` (empalmes rápidos `8–9 ms` sin PTT), `DISPATCH_FULL` (consola fija Motorola/LAPD con tono según prioridad), `UNIT_GROUND` (APX `350–3000 Hz`, textura IMBE P25, clic PTT, MDC-1200, squelch `44–62 ms` y cama de sirena en estrés), `UNIT_AIR` (rotor real) y `EMS_FIRE` (bitonal de estación `659/988 Hz`).
   - **Tabla fonética unificada (`phonetic_map_es.py`):** normalización estricta para **`309` calles**, **`101` zonas** y alfabeto OTAN/LAPD entre LSPDFR, StopThePed y GrammarPolice.
3. **Limpieza y Localización Integral de XML y Reconocimiento de Voz:**
   - Corrección de colisiones XML en `LSPDFRPartners\Radio\Custom\` (`191` frases únicas, `0` colisiones) y optimización de intervalos de cuota Gemini TTS.
   - Reparación de cierre XML roto en `686Callouts` (`TerroristAttack.xml`), traducción de diálogos pendientes en `ChillLSCallouts` (`DeadBodyFound_es.xml`), `PolicingRedefined`, `StopThePed`, `CompuLite`, `NPCIXML` (`6,107` respuestas) y `19` gramáticas de voz `GrammarPolice` (`es-ES`).

---

## Métricas Verificadas de Calidad (`v0.2.0`)

Resultados obtenidos mediante la suite de QA incluida en [`tools/qa/`](tools/qa/):

| Verificación | Resultado Medido | Herramienta |
| :--- | :---: | :--- |
| **Auditoría de WAVs del Scanner + StopThePed** | **`3,101` comprobados — `0` formato / `0` nivel / `0` silencio / `0` ilegibles** | [`verificar_realismo_final.py`](tools/qa/verificar_realismo_final.py) |
| **Banco táctico `ComunicacionTacticaES\Audio`** | **`131 / 131` WAVs válidos (`24000 Hz`, mono, PCM 16-bit, `0` faltantes en C#)** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Integridad sintáctica XML global** | **`144` archivos XML validados — `0` errores** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Deduplicación `LSPDFRPartners\Radio\Custom`** | **`191` frases únicas — `0` colisiones** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Restos de inglés en etiquetas traducidas** | **`9,086` etiquetas auditadas — `0` coincidencias residuales** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |

---

## Estructura del Repositorio

```text
LSPDFR-Espanol-Realista/
├── .github/
│   ├── ISSUE_TEMPLATE/             # Plantillas de bugs y mejoras
│   ├── workflows/ci-audit.yml      # Auditoria automatica en GitHub Actions
│   └── PULL_REQUEST_TEMPLATE.md
├── docs/
│   ├── INFORME_TECNICO_v0.2.0.md   # Documentacion tecnica completa de la v0.2.0
│   ├── ROADMAP.md                  # Plan Maestro v0.2.0 -> v5.0.0 (17 versiones)
│   └── TABLA_FONETICA_ES.md        # Tabla fonetica oficial (309 calles, 101 zonas)
├── src/ComunicacionTacticaES/
│   ├── AudioQueueManager.cs        # Cola asincrona y reproduccion NAudio thread-safe
│   ├── Config.cs                   # Lector de configuracion ComunicacionTacticaES.ini
│   ├── EmsFireMonitor.cs           # Supervisión EMS (vivo/DOA) y Bomberos proactivos
│   ├── LocationResolver.cs         # Resolucion bilingue calles/zonas/color/modelo
│   ├── Main.cs                     # Hooks LSPDFR, telemetria 10-33, MDT y persecuciones
│   ├── TransmissionLibrary.cs      # Generador de transmisiones y empalmes CAD
│   ├── ComunicacionTacticaES.csproj
│   ├── ComunicacionTacticaES.ini   # Configuracion por defecto
│   └── build.ps1                   # Script de compilacion portable (.NET 4.7.2 x64)
├── templates/ini/                  # Plantillas .example.ini SIN claves privadas
├── tools/
│   ├── audio/                      # Motor DSP v3.5, mapa fonetico y generadores TTS
│   │   └── legacy/                 # Mapas historicos base y verificador heredado
│   ├── localization/               # Scripts de traduccion, deduplicacion y GrammarPolice
│   ├── qa/                         # Auditorias automaticas de WAV, XML y C#
│   └── requirements.txt
├── CHANGELOG.md
├── CONTRIBUTING.md
├── LICENSE                         # GNU GPL v3
└── README.md
```

---

## Instalación Rápida (Usuario Final — Release [`v0.2.0`](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.0))

1. **Descarga los paquetes desde [Releases `v0.2.0`](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.0):**
   - `ComunicacionTacticaES-v0.2.0-win64.zip` (plugin C# compilado, `.ini` y `131` clips WAV tácticos).
   - `Localization-XML-Configs-v0.2.0.zip` (archivos XML localizados al español neutro, `DD_SpeechHints.txt` y plantillas `.example.ini`).
   - Verifica la integridad opcional con `SHA256SUMS.txt`.
2. **Haz una copia de seguridad** de tu carpeta `<GTAV_DIR>\plugins\LSPDFR\`.
3. **Extrae ambos ZIPs dentro de la raíz de GTA V** (`C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\`) aceptando combinar la carpeta `plugins\`.
4. **Configura tus claves personales (solo si usas IA en nube):**
   - Copia las plantillas de `templates/ini/` si las necesitas (`DynamicDispatch.example.ini` → `DynamicDispatch.ini`, `RadioSettings.example.ini` → `LSPDFRPartners\Radio\Default\RadioSettings.ini`) e inserta tus propias claves (`TU_CLAVE_GEMINI_AQUI` / `TU_CLAVE_GROQ_AQUI`).
   - **Nota:** `ComunicacionTacticaES.dll` funciona **100 % offline sin claves de API**.

---

## Compilación y Herramientas para Desarrolladores

### Requisitos
- **GTA V Legacy** con **RAGE Plugin Hook** y **LSPD First Response** instalados.
- **`NAudio.dll`, `NAudio.Core.dll`, `NAudio.WinMM.dll`** en la raíz de GTA V.
- **`.NET Framework 4.7.2`** (`csc.exe` en Windows) + `RagePluginHook.dll` del SDK oficial.
- **Python 3.10+** (`pip install -r tools/requirements.txt`) para los scripts DSP, TTS y auditorías QA.

### Compilar `ComunicacionTacticaES.dll` desde código fuente

```powershell
# Opcional si GTA V está en otra ruta o disco:
$env:GTAV_DIR = "D:\Juegos\Grand Theft Auto V"
$env:RPH_SDK_DLL = "D:\SDKs\RPH\lib\net472\RagePluginHook.dll"

.\src\ComunicacionTacticaES\build.ps1
# Genera: .\dist\ComunicacionTacticaES.dll
```

### Ejecutar Auditorías Locales de Calidad (`0/0/0/0`)

```powershell
$env:GTAV_DIR = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"

python tools/qa/auditoria_integral_final.py
python tools/qa/verificar_realismo_final.py
```

---

## Hoja de Ruta (`v0.2.0` → `v5.0.0`)

Proyecto planificado a largo plazo en **17 versiones** agrupadas en **4 fases arquitectónicas**, con presupuesto estricto (`< 1.5 ms/tick` en `GameFiber`, `< 45 MB` heap, cero fugas y estándar WAV `0/0/0/0`):

- **Fase 1 (`v0.2.0` → `v0.6.0`):** Base certificada, `TypedEventBus` + *Sidechain Ducking* `-7 dB`, empalme PCM `Overlap-Add` + matrículas NATO en vivo + cruces viales + LSPD/LSSD/SAHP, `PursuitTacticalFSM` de 7 estados + cinemática PIT/púas, y `SceneRiskClassifier` + *Felony Stop*.
- **Fase 2 (`v0.7.0` → `v1.0.0 LTS`):** Simulador completo NIMS/ICS de Bomberos (`LSFD`) y Triaje EMS con retorno hospitalario, motor DSP v4.0 en tiempo real en C# (repetidores *Chiliad/Vinewood/Maze Bank/Paleto*, túneles IMBE y Doppler), *soak-test* 4h *zero-alloc* y lanzamiento **`v1.0.0 LTS`** hexagonal con menú `RageNativeUI` (`F7`).
- **Fase 3 (`v1.5.0` → `v2.5.0`):** `UnifiedPTT` multi-plugin `< 120 ms` + IPC, demonio neural offline **Piper/Kokoro ONNX + `faster-whisper`** (`< 220 ms` TTFB), y motor psicológico `PedMindState` para detección de contradicciones en interrogatorios.
- **Fase 4 (`v3.0.0` → `v5.0.0`):** `Scan List` multicanal P25 (`CH1–CH4`) + `SQLite`, operaciones conjuntas multi-patrulla, **Audio Binaural 3D HRTF + Tablet CAD DirectX**, cerebro sistémico `CityDispatchDirector` y suite autónoma `Auto-Localizer Watchdog`.

👉 Lee la especificación técnica completa en [`docs/ROADMAP.md`](docs/ROADMAP.md).

---

## Política de Privacidad y Seguridad

- **Cero secretos en el repositorio:** Las plantillas en [`templates/ini/`](templates/ini/) reemplazan toda clave real por `TU_CLAVE_GEMINI_AQUI` / `TU_CLAVE_GROQ_AQUI`.
- **Respeto a derechos de terceros:** No se distribuyen ejecutables del juego base, archivos `.rpf`/`.awc`, librerías binarias de terceros ni claves de SDK privadas; los packs binarios distribuidos mediante *GitHub Releases* contienen exclusivamente código compilado de este proyecto, sus clips `.wav` propios y localizaciones de texto abiertas.

---

## Licencia

Distribuido bajo la licencia **GNU General Public License v3.0 (GPLv3)**. Consulta [`LICENSE`](LICENSE) para más detalles.
