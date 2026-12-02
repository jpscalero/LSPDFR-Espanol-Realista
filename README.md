# LSPDFR Español Realista (`v0.2.1` → `v5.0.0`)

[![Release v0.2.1](https://img.shields.io/badge/release-v0.2.1-1f6feb?style=for-the-badge)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.1)
[![Wiki Oficial](https://img.shields.io/badge/Wiki-Documentación%20Completa-0969da?style=for-the-badge)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki)
[![CI Audit](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci-audit.yml/badge.svg)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci-audit.yml)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg?style=for-the-badge)](LICENSE)
[![Platform](https://img.shields.io/badge/GTA%20V%20Legacy-RPH%20%7C%20.NET%204.7.2-2ea44f?style=for-the-badge)](#requisitos-y-compatibilidad)

Ecosistema completo de **localización integral al español neutro**, **síntesis neural con procesamiento acústico policial real (DSP v3.5 APCO P25 / Motorola APX)** y **plugin táctico nativo en C# (`ComunicacionTacticaES.dll`)** para **LSPDFR (GTA V Legacy)**, diseñado bajo protocolo policial estadounidense traducido con rigor y cero modificación de archivos núcleo del juego base (`.rpf` / `.awc`).

> 🔍 **Novedad `v0.2.1`:** Consulta los **9 errores detectados y corregidos** (incluyendo resolución `309/309` calles en `LocationResolver.cs`) junto a la nueva suite de **26 tests Python + 61 aserciones C#** en [`docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md`](docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md) y en [Wiki: Auditoría y Correcciones](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Auditoria-y-Correcciones).

---

## Documentación y Wiki Oficial

| Sección | Contenido Principal | Enlace |
| :--- | :--- | :--- |
| **🏠 Inicio de la Wiki** | Visión general, mapa de componentes y accesos directos | [Wiki: Home](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki) |
| **📥 Instalación y Requisitos** | Paso a paso desde Release `v0.2.0`, Steam/Epic/Rockstar, APIs y backups | [Wiki: Instalación y Requisitos](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Instalacion-y-Requisitos) |
| **📡 Plugin Táctico C# (`v2.0`)** | Telemetría de persecución, MDT, `10-33`, `EmsFireMonitor`, INI y los `131` clips | [Wiki: ComunicacionTacticaES](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Plugin-ComunicacionTacticaES) |
| **🎛️ Motor Acústico DSP v3.5** | Perfiles P25/APX, tonos Motorola/LAPD, elenco de voces neutras y regla `0/0/0/0` | [Wiki: Motor Audio DSP v3.5](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Motor-Audio-DSP-v3-5) |
| **🗣️ Plugins, XML y Comandos de Voz** | `GrammarPolice es-ES`, `LSPDFRPartners`, `StopThePed`, `686/ChillLS` y tabla fonética | [Wiki: Localización y Voz](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Localizacion-Plugins-y-Voz) |
| **🛠️ Compilación, Tests y QA** | `build.ps1`, suite `unittest`, `auditoria_integral_final.py` y CI | [Wiki: Compilación y QA](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Compilacion-y-Auditoria-QA) |
| **🩹 Solución de Problemas (FAQ)** | Error `HTTP 429`, colisiones XML, micrófono `es-ES`, `NAudio` y reversión segura | [Wiki: FAQ](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Solucion-de-Problemas-FAQ) |
| **🔎 Auditoría y Correcciones (`v0.2.1`)** | Los `9` errores detectados, causa raíz, solución y verificaciones post-fix | [`docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md`](docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md) · [Wiki: Auditoría](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Auditoria-y-Correcciones) |
| **🗺️ Hoja de Ruta (`v0.2.0` → `v5.0.0`)** | 17 versiones en 4 fases hasta audio binaural 3D, IA ONNX offline y Tablet CAD | [`docs/ROADMAP.md`](docs/ROADMAP.md) · [Wiki: Roadmap](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Roadmap-Arquitectonico-v02-v50) |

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
   - **Telemetría en vivo de persecuciones (`TickPursuitTelemetry`):** detecta abandono del vehículo a pie (*bailout*), actualiza velocidad real (`+115 km/h` / `+160 km/h`), rumbo cardinal, calle/zona exactas, pérdida visual (`IsPedVisualLost`) y relevo aéreo automático con **Ángel 1** al detectar `polmav` cercano (`< 420 m`).
   - **Consultas inteligentes MDT (`OnVehicleLookedUp` / `OnPedLookedUp`):** empalma dinámicamente audio de color (`COLOUR\COLOR_*.wav`) y modelo real (`CAR_MODEL\0x*.wav`) cuando un vehículo figura robado, y alerta órdenes de captura activas o licencias suspendidas/vencidas.
   - **Alertas prioritarias `10-33`:** detección de disparos o agente herido en escena (`55 m`) con activación automática Código 3 y respuesta perimetral de `Médico 12`.
   - **EMS vivo/DOA y Bomberos proactivos (`EmsFireMonitor.cs`):** seguimiento real desde despacho hasta escena, solicitud proactiva de bomberos al detectar fuego en el mundo (`World.GetAllFires()`), y distinción clínica al llegar EMS entre paciente trasladado con vida o **fallecido en escena (`DOA`)** solicitando Medicina Forense.
   - **Inicio de turno contextual + `14` charlas entre patrullas:** consciente de hora nocturna/diurna, lluvia (`GET_RAIN_LEVEL`), boletines BOLO, K-9, SWAT y grúa.
2. **Motor DSP v3.5 (`audio_dsp_v3.py` + `redoblar_maestro_es.py`):**
   - Re-renderizado de **`3,008` archivos WAV** entre `lspdfr\audio\scanner\` y `StopThePed\Audio\`.
   - **Perfiles acústicos diferenciados:** `DISPATCH_PIECE` (empalmes rápidos sin PTT), `DISPATCH_FULL` / `DISPATCH_ALERT` (consola fija Motorola/LAPD con tono según prioridad), `UNIT_GROUND` (APX `330–3220 Hz`, textura IMBE P25, clic PTT, MDC-1200, squelch `44–62 ms` y cama de sirena en estrés), `UNIT_AIR` (rotor real) y `EMS_FIRE` (bitonal de estación `659.25 / 987.77 Hz`).
   - **Tabla fonética unificada (`phonetic_map_es.py`):** normalización estricta para **`309` calles**, **`101` zonas** y alfabeto OTAN/LAPD entre LSPDFR, StopThePed y GrammarPolice.
3. **Limpieza y Localización Integral de XML y Reconocimiento de Voz:**
   - Corrección de colisiones XML en `LSPDFRPartners\Radio\Custom\` (`191` frases únicas, `0` colisiones) y optimización de intervalos de cuota Gemini TTS.
   - Reparación de cierre XML roto en `686Callouts` (`TerroristAttack.xml`), traducción de diálogos pendientes en `ChillLSCallouts` (`DeadBodyFound_es.xml`), `PolicingRedefined`, `StopThePed`, `CompuLite`, `NPCIXML` (`6,107` respuestas) y `19` gramáticas de voz `GrammarPolice` (`es-ES`).

---

## Controles y Teclas por Defecto (Plantillas Seguras)

| Mod / Plugin | Función | Tecla / Mecanismo | Archivo de Configuración |
| :--- | :--- | :---: | :--- |
| **`LSPDFRPartners`** | Menú principal de compañeros | `Ctrl + R` | `plugins\LSPDFR\LSPDFRPartners\LSPDFRPartners.ini` |
| **`LSPDFRPartners`** | Gestor de contenido personalizado | `NumPad4` | `plugins\LSPDFR\LSPDFRPartners\LSPDFRPartners.ini` |
| **`LSPDFRPartners`** | Push-to-Talk radio por voz (`es-ES`) | `CapsLock` (Mantener) | `plugins\LSPDFR\LSPDFRPartners\Radio\Default\RadioSettings.ini` |
| **`DynamicDispatch`** | Push-to-Talk radio Whisper/Gemini | `NumPad0` | `plugins\LSPDFR\DynamicDispatch.ini` |
| **`DynamicDispatch`** | Menú de configuración en juego | `Home` | `plugins\LSPDFR\DynamicDispatch.ini` |
| **`ComunicacionTacticaES`** | Automático por eventos LSPDFR/MDT/EMS | Sin tecla obligatoria | `plugins\LSPDFR\ComunicacionTacticaES.ini` |

> Nota: `ComunicacionTacticaES.dll` funciona **100 % offline sin claves de API**. Consulta todas las opciones y ajustes avanzados en [Wiki: Plugin ComunicacionTacticaES](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Plugin-ComunicacionTacticaES).

---

## Métricas Verificadas de Calidad (`v0.2.0`)

| Verificación | Resultado Medido | Herramienta |
| :--- | :---: | :--- |
| **Auditoría de WAVs del Scanner + StopThePed** | **`3,101` comprobados — `0` formato / `0` nivel / `0` silencio / `0` ilegibles** | [`verificar_realismo_final.py`](tools/qa/verificar_realismo_final.py) |
| **Banco táctico `ComunicacionTacticaES\Audio`** | **`131 / 131` WAVs válidos (`24000 Hz`, mono, PCM 16-bit, `0` faltantes en C#)** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Integridad sintáctica XML global** | **`144` archivos XML validados — `0` errores** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Deduplicación `LSPDFRPartners\Radio\Custom`** | **`191` frases únicas — `0` colisiones** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Restos de inglés en etiquetas traducidas** | **`9,086` etiquetas auditadas — `0` coincidencias residuales** | [`auditoria_integral_final.py`](tools/qa/auditoria_integral_final.py) |
| **Suite de Pruebas C# y Python (`tests/`)** | **`61` aserciones C# (`309/309` calles) + `26` pruebas Python (`unittest` + DSP `0/0/0/0`)** | [`tools/qa/run_all_checks.ps1`](tools/qa/run_all_checks.ps1) |

---

## Estructura del Repositorio

```text
LSPDFR-Espanol-Realista/
├── .github/
│   ├── ISSUE_TEMPLATE/             # Bug report, feature request y enlace directo a Wiki
│   ├── workflows/ci-audit.yml      # CI dual (ubuntu-latest Python/DSP + windows-latest C#)
│   ├── dependabot.yml              # Actualizaciones semanales de Actions y pip
│   └── PULL_REQUEST_TEMPLATE.md
├── docs/
│   ├── AUDITORIA_Y_CORRECCIONES_v0.2.1.md # 9 errores auditados, soluciones y estado final
│   ├── INFORME_TECNICO_v0.2.0.md   # Documentacion tecnica completa base v0.2.0
│   ├── ROADMAP.md                  # Plan Maestro v0.2.0 -> v5.0.0 (17 versiones)
│   └── TABLA_FONETICA_ES.md        # Tabla fonetica oficial (309 calles, 101 zonas)
├── src/ComunicacionTacticaES/
│   ├── AudioQueueManager.cs        # Cola asincrona y reproduccion NAudio thread-safe
│   ├── Config.cs                   # Lector de configuracion ComunicacionTacticaES.ini
│   ├── EmsFireMonitor.cs           # Supervisión EMS (vivo/DOA) y Bomberos proactivos
│   ├── LocationResolver.cs         # Resolucion exacta (309/309 calles, 73 zonas, modelos)
│   ├── Main.cs                     # Hooks LSPDFR, telemetria 10-33, MDT y persecuciones
│   ├── TransmissionLibrary.cs      # Generador de transmisiones y empalmes CAD con guardas
│   ├── ComunicacionTacticaES.csproj
│   ├── ComunicacionTacticaES.ini   # Configuracion por defecto
│   └── build.ps1                   # Script de compilacion portable (.NET 4.7.2 x64)
├── templates/ini/                  # Plantillas .example.ini SIN claves privadas
├── tests/
│   ├── csharp/                     # RphStubs + 61 aserciones C# x64 (run_csharp_tests.ps1)
│   └── test_*.py                   # 26 pruebas unittest (DSP, fonetica, contratos, higiene, GTA V)
├── tools/
│   ├── audio/                      # Motor DSP v3.5, mapa fonetico y generadores TTS
│   │   └── legacy/                 # Mapas historicos base, render_sapi.ps1 y verificador
│   ├── localization/               # Scripts de traduccion, deduplicacion y GrammarPolice
│   ├── qa/                         # Auditorias automaticas y ejecutor unificado run_all_checks.ps1
│   └── requirements.txt
├── .editorconfig / .gitattributes  # Convenciones de formato y EOL multiplataforma
├── CHANGELOG.md
├── CODE_OF_CONDUCT.md
├── CONTRIBUTING.md
├── LICENSE                         # GNU GPL v3
├── README.md
└── SECURITY.md
```

---

## Instalación Rápida (Usuario Final — Release [`v0.2.1`](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.1))

1. **Descarga los paquetes desde [Releases `v0.2.1`](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.1):**
   - `ComunicacionTacticaES-v0.2.1-win64.zip` (plugin C# compilado `83,968 B`, `.ini` y `131` clips WAV tácticos).
   - `Localization-XML-Configs-v0.2.1.zip` (archivos XML localizados al español neutro, `DD_SpeechHints.txt` y plantillas `.example.ini`).
   - Verifica las firmas opcionalmente con `SHA256SUMS.txt`.
2. **Haz una copia de seguridad** de tu carpeta `<GTAV_DIR>\plugins\LSPDFR\`.
3. **Extrae ambos ZIPs dentro de la raíz de GTA V** (`C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\`) aceptando combinar la carpeta `plugins\`.
4. **Configura tus claves personales (solo si usas IA en nube):**
   - Usa las plantillas de `templates/ini/` (`DynamicDispatch.example.ini` → `DynamicDispatch.ini`, `RadioSettings.example.ini` → `LSPDFRPartners\Radio\Default\RadioSettings.ini`) e inserta tus propias claves (`TU_CLAVE_GEMINI_AQUI` / `TU_CLAVE_GROQ_AQUI`).

> Consulta los pasos detallados (incluyendo rutas de Epic Games / Rockstar Launcher y desinstalación) en [Wiki: Instalación y Requisitos](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Instalacion-y-Requisitos).

---

## Compilación, Tests y QA para Desarrolladores

### Requisitos
- **GTA V Legacy** con **RAGE Plugin Hook** y **LSPD First Response** instalados.
- **`NAudio.dll`, `NAudio.Core.dll`, `NAudio.WinMM.dll`** en la raíz de GTA V.
- **`.NET Framework 4.7.2`** (`csc.exe` en Windows) + `RagePluginHook.dll` del SDK oficial.
- **Python 3.10+** (`pip install -r tools/requirements.txt`) para los scripts DSP, TTS, pruebas unitarias y auditorías QA.

### Compilar `ComunicacionTacticaES.dll`

```powershell
# Opcional si GTA V está en otra ruta o disco:
$env:GTAV_DIR = "D:\Juegos\Grand Theft Auto V"
$env:RPH_SDK_DLL = "D:\SDKs\RPH\lib\net472\RagePluginHook.dll"

.\src\ComunicacionTacticaES\build.ps1
# Genera: .\dist\ComunicacionTacticaES.dll
```

### Ejecutar Suite Completa (C#, Unit Tests, DSP y QA en GTA V)

```powershell
# Opcional si usas librerias Python en ruta aislada:
# $env:PYLIBS_DIR = "ruta\a\pylibs"

# Ejecucion integral en un comando (Python compileall + 61 aserciones C# + compilacion DLL + 26 unittest)
.\tools\qa\run_all_checks.ps1
```

---

## Hoja de Ruta (`v0.2.0` → `v5.0.0`)

Proyecto planificado a largo plazo en **17 versiones** agrupadas en **4 fases arquitectónicas**, con presupuesto estricto (`< 1.5 ms/tick` en `GameFiber`, `< 45 MB` heap, cero fugas y estándar WAV `0/0/0/0`):

- **Fase 1 (`v0.2.0` → `v0.6.0`):** Base certificada, `TypedEventBus` + *Sidechain Ducking* `-7 dB`, empalme PCM `Overlap-Add` + matrículas NATO en vivo + cruces viales + LSPD/LSSD/SAHP, `PursuitTacticalFSM` de 7 estados + cinemática PIT/púas, y `SceneRiskClassifier` + *Felony Stop*.
- **Fase 2 (`v0.7.0` → `v1.0.0 LTS`):** Simulador completo NIMS/ICS de Bomberos (`LSFD`) y Triaje EMS con retorno hospitalario, motor DSP v4.0 en tiempo real en C# (repetidores *Chiliad/Vinewood/Maze Bank/Paleto*, túneles IMBE y Doppler), *soak-test* 4h *zero-alloc* y lanzamiento **`v1.0.0 LTS`** hexagonal con menú `RageNativeUI` (`F7`).
- **Fase 3 (`v1.5.0` → `v2.5.0`):** `UnifiedPTT` multi-plugin `< 120 ms` + IPC, demonio neural offline **Piper/Kokoro ONNX + `faster-whisper`** (`< 220 ms` TTFB), y motor psicológico `PedMindState` para detección de contradicciones en interrogatorios.
- **Fase 4 (`v3.0.0` → `v5.0.0`):** `Scan List` multicanal P25 (`CH1–CH4`) + `SQLite`, operaciones conjuntas multi-patrulla, **Audio Binaural 3D HRTF + Tablet CAD DirectX**, cerebro sistémico `CityDispatchDirector` y suite autónoma `Auto-Localizer Watchdog`.

👉 Consulta [`docs/ROADMAP.md`](docs/ROADMAP.md) o [Wiki: Roadmap Arquitectónico](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Roadmap-Arquitectonico-v02-v50).

---

## Seguridad, Comunidad y Licencia

- Lee [`SECURITY.md`](SECURITY.md) antes de reportar incidencias con claves API o fallos críticos.
- Participa respetando nuestro [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md) y revisa [`CONTRIBUTING.md`](CONTRIBUTING.md) antes de abrir un Pull Request.
- Distribuido bajo la licencia **GNU General Public License v3.0 (GPLv3)** — ver [`LICENSE`](LICENSE).
