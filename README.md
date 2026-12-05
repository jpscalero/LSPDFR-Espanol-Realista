<div align="center">

# LSPDFR Español Realista (`v0.3.2` → `v2.0.0`)

**Localización Integral al Español Neutro · Motor Acústico DSP v3.5 (APCO P25 / Motorola APX) · Plugin Táctico `ComunicacionTacticaES.dll` v0.3.2 (*EventBus + Sidechain Ducking -7 dB / 75 ms*)**

[![Release v0.3.2](https://img.shields.io/badge/release-v0.3.2-1f6feb?style=for-the-badge&logo=github)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.3.2)
[![Wiki Oficial](https://img.shields.io/badge/Wiki-Documentación%20Completa-0969da?style=for-the-badge&logo=gitbook)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki)
[![CI Audit](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci-audit.yml/badge.svg?style=for-the-badge)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/actions/workflows/ci-audit.yml)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg?style=for-the-badge)](LICENSE)
[![Platform](https://img.shields.io/badge/GTA%20V%20Legacy-RPH%20%7C%20.NET%204.7.2-2ea44f?style=for-the-badge)](#requisitos-y-compatibilidad)

---

[Instalación en 1 Clic (Novatos)](#-instalación-fácil-para-jugadores-1-clic) · [Guía para Desarrolladores](#-entorno-completo-para-desarrolladores) · [Wiki Oficial](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki) · [Arquitectura](ARCHITECTURE.md) · [Roadmap v2.0.0](docs/ROADMAP.md) · [Soporte](SUPPORT.md)

</div>

> Diseñado bajo **protocolo policial estadounidense traducido al español neutro** con **cero modificación de archivos núcleo del juego base (`.rpf` / `.awc`)**. Totalmente funcional offline (`ComunicacionTacticaES.dll` no requiere internet ni claves API) y acompañado de suite de pruebas C# + Python con CI dual Linux/Windows.

---

## ⚡ Instalación Fácil para Jugadores (1 Clic)

¿Es tu primera vez instalando mods o quieres evitar copiar carpetas a mano? Utiliza el **Instalador Automático**:

1. Descarga **`Instalador-Facil-LSPDFR-Espanol-v0.2.2.zip`** desde **[Releases (`v0.2.2`)](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.2)** y descomprímelo en cualquier carpeta.
2. Cierra GTA V / RAGE Plugin Hook y haz doble clic en **`Instalar-Facil.bat`**.
3. El asistente se encarga de todo por ti:
   - ✅ Detecta automáticamente tu carpeta de **GTA V** (Steam, Epic Games, Rockstar Launcher o selector gráfico).
   - ✅ Crea un **respaldo automático con fecha y hora** antes de tocar nada (`_backup_pre_lspdfr_es_*`).
   - ✅ Descarga los paquetes oficiales, **verifica sus firmas `SHA-256`**, instala `ComunicacionTacticaES.dll` + `131` audios tácticos + `136` XML traducidos y configura tu indicativo policial (`1-Lincoln-18` u otro).
4. ¿Quieres comprobar que todo está sano o revertir cambios en 1 clic?
   - Ejecuta **`doctor.ps1`** para diagnóstico completo o haz doble clic en **`Desinstalar-Facil.bat`** para restaurar el respaldo previo.

<details>
<summary><b>📦 Instalación Manual Tradicional (Opcional — si prefieres extraer los ZIP a mano)</b></summary>

1. Descarga **`ComunicacionTacticaES-v0.2.2-win64.zip`** y **`Localization-XML-Configs-v0.2.2.zip`** desde [Releases `v0.2.2`](https://github.com/jpscalero/LSPDFR-Espanol-Realista/releases/tag/v0.2.2).
2. Haz una copia de seguridad de `<GTAV_DIR>\plugins\LSPDFR\`.
3. Extrae ambos ZIPs en la raíz de GTA V (`C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\`) combinando `plugins\`.
4. Si usas IA en nube (*DynamicDispatch* / *LSPDFRPartners*), copia las plantillas de `templates/ini/` (sin secretos por defecto) y añade tu clave personal (`TU_CLAVE_GEMINI_AQUI` / `TU_CLAVE_GROQ_AQUI`).

</details>

---

## Arquitectura del Ecosistema

```mermaid
flowchart TB
    subgraph JUEGO["GTA V Legacy + RagePluginHook + LSPDFR"]
        API["Eventos LSPDFR (OnDuty / Callout / TrafficStop / Pursuit / Arrest / MDT)"]
        WORLD["Entorno y Unidades (polmav, Firetruck, Ambulance, Lluvia, Incendios)"]
    end

    subgraph PLUGIN["ComunicacionTacticaES.dll v0.3.2 (C# 5 / .NET 4.7.2 x64)"]
        MAIN["Main.cs + F4 Commands (Tactica_Status/Silenciar/TestAudio/DumpMetrics)"]
        BUS["TypedEventBus.cs (CooldownMatrix + TokenBucket Stopwatch)"]
        RES["LocationResolver.cs (309/309 Calles + Espanol, 101 Zonas, Color + Modelo)"]
        EMS["EmsFireMonitor.cs (EMS vivo/DOA + Forense + Bomberos Proactivos)"]
        QUEUE["AudioQueueManager.cs + SidechainDuckingProvider (WaveOut Persistente -7dB/75ms)"]
    end

    subgraph AUDIO["Motor Neural + Cache DSP v3.5 (Python)"]
        EDGE["Edge Neural TTS (Español Neutro: Paloma, Alonso, Dalia, Gonzalo...)"]
        DSP["audio_dsp_v3.py + lspdfr_partners_cache_service.py (APCO P25/APX + SHA-256)"]
        BANKS["3,040 WAVs Scanner/STP + 147 WAVs Tacticos + Partners Cache"]
    end

    subgraph TEXTO["Localizacion y Voz de Plugins (XML / INI)"]
        PLUGS["StopThePed | PolicingRedefined | CompuLite | NPCIXML | 686/ChillLS | Partners"]
        GP["GrammarPolice (es-ES) + DynamicDispatch (es-ES)"]
    end

    API --> MAIN
    WORLD --> EMS
    MAIN --> BUS
    EMS --> BUS
    BUS --> RES
    BUS --> QUEUE
    RES --> QUEUE
    EDGE --> DSP --> BANKS --> QUEUE
    BANKS -. Empalme CAD Streets/Areas/Models .-> RES
    PLUGS --> API
    GP --> API
```

> 📖 Lee los diagramas de secuencia, máquina de estados y contratos de audio completos en **[`ARCHITECTURE.md`](ARCHITECTURE.md)**.

---

## Características Principales y Protocolo Policial

1. **`ComunicacionTacticaES.dll` v0.3.2 (100 % offline + `147` WAVs tácticos):**
   - **Bus de eventos + Mezclador continuo `NAudio` (`SidechainDuckingProvider`):** `WaveOutEvent` persistente (`0` reconexiones), *Sidechain Ducking* `-7 dB` en `75 ms` ante prioridad `Critical`/`High`, concatenación por muestras sin cortes, comandos `F4` (`Tactica_Status`, `Tactica_Silenciar`, `Tactica_TestAudio`, `Tactica_DumpMetrics`) y telemetría asíncrona `tactica_metrics.json`.
   - **Telemetría viva de persecuciones (`TickPursuitTelemetry`):** detecta salto a pie (*bailout*), actualiza velocidad real (`+115` / `+160 km/h`), rumbo cardinal, calle/zona exacta (`309/309` calles resueltas tras `ERR-01`), pérdida visual (`IsPedVisualLost`) y cesión aérea automática a **Ángel 1** al detectar `polmav` cercano (`< 420 m`).
   - **Consultas inteligentes en ordenador MDT:** verifica `IsStolen` empalmando color (`COLOUR\COLOR_*.wav`) y modelo real (`CAR_MODEL\0x*.wav`), y alerta por orden de captura vigente o licencia suspendida/vencida.
   - **Alerta prioritaria `10-33` (`55 m`):** detecta disparos o agente abatido en escena, activa respuesta Código 3 y pre-alerta a `Médico 12`.
   - **EMS vivo/DOA y Bomberos proactivos (`EmsFireMonitor.cs`):** seguimiento desde despacho hasta escena, solicitud proactiva de bomberos ante incendios activos (`World.GetAllFires()`) y distinción clínica al llegar EMS entre paciente trasladado o **fallecido en escena (`DOA`)** solicitando Medicina Forense.
   - **Inicio de turno contextual + `22` charlas entre patrullas:** consciente de lluvia (`GET_RAIN_LEVEL`) y horario nocturno/diurno, boletines BOLO, K-9, SWAT y grúa.
   - **Radio ↔ realidad (`RadioRealityBinder.cs`):** las líneas que anuncian una patrulla, Ángel 1, ambulancia o bomberos piden la unidad real en la posición exacta del servicio y, si LSPDFR la niega, el plugin crea una unidad de respaldo real en una calle cercana. Las charlas ambientales solo mencionan zonas, clima, K-9, SWAT, grúa o servicio EMS que existen en ese momento.
2. **Motor DSP v3.5 (`audio_dsp_v3.py` + `redoblar_maestro_es.py`):**
   - `3,040` WAVs base del scanner + *StopThePed* y `250` variantes nuevas de cobertura (704 archivos finales en las 16 voces de oficial) bajo estándar **`0/0/0/0`**, con variación determinista de micrófono por unidad, textura APCO P25/IMBE, MDC-1200, cama de rotor real y estricto español neutro (`12M + 4F` en unidades y voz única en piezas CAD de Central).
3. **Localización XML/INI y Reconocimiento de Voz:**
   - `191` frases únicas en `LSPDFRPartners\Radio\Custom\` (`0` colisiones), protección anti-`429` para Gemini TTS, reparación XML de `686Callouts` (`TerroristAttack.xml`), traducción de `ChillLSCallouts`, `PolicingRedefined`, `StopThePed`, `CompuLite`, `NPCIXML` (`6,107` respuestas) y `19` gramáticas de voz `GrammarPolice (es-ES)`.
   - Consulta el glosario completo de códigos (`10-4`, `10-33`, `Código 3/4`, `Señal 100`, OTAN/LAPD) en [`docs/GLOSARIO_CODIGOS_LSPD.md`](docs/GLOSARIO_CODIGOS_LSPD.md).

---

## Controles y Teclas por Defecto

| Mod / Plugin | Función | Tecla / Mecanismo | Archivo de Configuración |
| :--- | :--- | :---: | :--- |
| **`LSPDFRPartners`** | Menú principal de compañeros | `Ctrl + R` | `plugins\LSPDFR\LSPDFRPartners\LSPDFRPartners.ini` |
| **`LSPDFRPartners`** | Gestor de contenido personalizado | `NumPad4` | `plugins\LSPDFR\LSPDFRPartners\LSPDFRPartners.ini` |
| **`LSPDFRPartners`** | Push-to-Talk radio por voz (`es-ES`) | `CapsLock` (Mantener) | `plugins\LSPDFR\LSPDFRPartners\Radio\Default\RadioSettings.ini` |
| **`DynamicDispatch`** | Push-to-Talk radio Whisper/Gemini | `NumPad0` | `plugins\LSPDFR\DynamicDispatch.ini` |
| **`DynamicDispatch`** | Menú de configuración en juego | `Home` | `plugins\LSPDFR\DynamicDispatch.ini` |
| **`ComunicacionTacticaES`** | Automático por eventos LSPDFR/MDT/EMS + comandos `F4` | `Tactica_Status` / `Tactica_Silenciar` / `Tactica_TestAudio` | `plugins\LSPDFR\ComunicacionTacticaES.ini` |

---

## Documentación y Wiki Oficial

| Sección | Contenido Principal | Enlace |
| :--- | :--- | :--- |
| **🏠 Inicio de la Wiki** | Visión general, arquitectura y accesos directos | [Wiki: Home](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki) |
| **📥 Instalación y Requisitos** | Instalador 1-clic, instalación manual, Steam/Epic/Rockstar y APIs | [Wiki: Instalación](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Instalacion-y-Requisitos) |
| **📡 Plugin `ComunicacionTacticaES`** | Telemetría, MDT, `10-33`, `EmsFireMonitor`, INI y los `147` clips | [Wiki: Plugin C#](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Plugin-ComunicacionTacticaES) |
| **🎛️ Motor Acústico DSP v3.5** | Perfiles P25/APX, tonos Motorola/LAPD, elenco neutro y regla `0/0/0/0` | [Wiki: DSP v3.5](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Motor-Audio-DSP-v3-5) |
| **🗣️ Plugins, XML y Comandos de Voz** | Frases reales de micrófono `GrammarPolice es-ES`, `Partners` y fonética | [Wiki: Localización y Voz](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Localizacion-Plugins-y-Voz) |
| **📻 Glosario de Códigos LSPD** | Códigos 10, Código 2/3/4/99, Señal 100 e indicativos | [`docs/GLOSARIO_CODIGOS_LSPD.md`](docs/GLOSARIO_CODIGOS_LSPD.md) |
| **🔎 Auditoría y Correcciones** | Los `9` errores detectados (`167` calles → `0`), solución y estado | [`docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md`](docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md) · [Wiki: Auditoría](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Auditoria-y-Correcciones) |
| **🛠️ Compilación, Tests y QA** | `dev.ps1`, `.vscode`, `544` aserciones C# + `37` tests `unittest` + CI | [Wiki: Compilación y QA](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Compilacion-y-Auditoria-QA) |
| **🔬 Auditoría profunda 2026-12-04** | Cobertura de 704 voces, outfits, AAIC, XML stock y logs: todos los hallazgos con estado | [`docs/AUDITORIA_PROFUNDA_2026-12-04.md`](docs/AUDITORIA_PROFUNDA_2026-12-04.md) |
| **🩹 Soporte y FAQ** | Error `HTTP 429`, colisiones XML, micrófono `es-ES`, `doctor.ps1` | [`SUPPORT.md`](SUPPORT.md) · [Wiki: FAQ](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Solucion-de-Problemas-FAQ) |
| **🗺️ Hoja de Ruta (`v0.3.2` → `v2.0.0`)** | 17 versiones en 4 fases hasta audio binaural 3D e IA ONNX offline | [`docs/ROADMAP.md`](docs/ROADMAP.md) · [Wiki: Roadmap](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Roadmap-Arquitectonico-v02-v50) |

---

## 🛠️ Entorno Completo para Desarrolladores

### Prerrequisitos
- **GTA V Legacy** + **RAGE Plugin Hook** + **LSPD First Response** + `NAudio*.dll` (para compilación del binario final e integración en juego).
- **`.NET Framework 4.7.2`** (`csc.exe` en Windows) + `RagePluginHook.dll` del SDK oficial.
- **Python 3.10+** (`pip install -e ".[dev]"` o `pip install -r tools/requirements.txt`).
- Integración lista para **VS Code / Antigravity** en [`.vscode/tasks.json`](.vscode/tasks.json) y configuración [`pyproject.toml`](pyproject.toml).

### CLI Unificada de Desarrollo (`dev.ps1`)

| Comando | Acción |
| :--- | :--- |
| `.\dev.ps1 test` | Ejecuta compilación Python, aserciones C# (`.NET x64`), build del DLL y toda la suite `unittest` (DSP, caché Partners, contratos, instaladores, higiene y GTA V QA). |
| `.\dev.ps1 test-cs` | Compila y ejecuta únicamente las pruebas unitarias nativas C# con stubs RPH/NAudio. |
| `.\dev.ps1 test-py` | Compilación sintáctica y suite `unittest` completa de Python. |
| `.\dev.ps1 build` | Compila `src/ComunicacionTacticaES/` → `dist/ComunicacionTacticaES.dll` (`v0.3.2`). |
| `.\dev.ps1 qa` | Ejecuta `auditoria_integral_final.py` y `verificar_realismo_final.py (0/0/0/0)`. |
| `.\dev.ps1 doctor` | Lanza [`tools/doctor.ps1`](tools/doctor.ps1) sobre tu instalación GTA V. |
| `.\dev.ps1 package` | Genera los `3` paquetes ZIP de Release + `SHA256SUMS.txt` en `dist/`. |
| `.\dev.ps1 clean` | Limpia cachés `__pycache__` y temporales de compilación. |

### Métricas Verificadas de Calidad

| Verificación | Resultado Medido | Herramienta / Alcance |
| :--- | :---: | :--- |
| **Scanner + StopThePed (`verificar_realismo_final.py`)** | **`3,101` WAVs — `0 / 0 / 0 / 0`** + **`704 / 704`** voces | Formato, RMS `3000–9000`, pico, silencios `4–120 ms`; cobertura de las 16 voces |
| **Audio Táctico + Referencias C# (`auditoria_integral_final.py`)** | **`147 / 147` WAVs (`0` faltantes)** | `24000 Hz`, mono, PCM 16-bit + `144` XML + `191` Partners (`0` dup) |
| **Limpieza Textual (`auditoria_integral_final.py`)** | **`9,086` etiquetas (`0` inglés)** | PolicingRedefined, StopThePed, NPCIXML, ChillLSCallouts |
| **Pruebas C# + Suite Python + Sandbox Instalador** | **100+ aserciones C# + `31` Python (`OK`)** | Linux (`ubuntu-latest`) + Windows (`windows-latest`) en CI |

---

## Estructura del Repositorio

```text
LSPDFR-Espanol-Realista/
├── .github/                        # CI dual (Ubuntu + Windows), Dependabot e Issue/PR templates
├── .vscode/                        # Tareas, settings y extensiones recomendadas para desarrollo
├── docs/                           # Informes técnicos, Auditoría v0.2.1, Glosario LSPD, Tabla Fonética y Roadmap
├── installers/                     # Instalador/Desinstalador 1-clic (.bat + .ps1) con backup y SHA-256
├── src/ComunicacionTacticaES/      # Código fuente C# 5 (.NET 4.7.2 x64), .csproj, build.ps1 e .ini
├── templates/ini/                  # Plantillas .example.ini seguras sin claves API
├── tests/
│   ├── csharp/                     # RphStubs.cs + ComunicacionTacticaES.Tests.cs (100+ aserciones)
│   └── test_*.py                   # Pruebas DSP, fonética, contratos, localización, instaladores, higiene y GTA V
├── tools/
│   ├── audio/                      # Motor DSP v3.5, phonetic_map_es.py, generadores TTS y legacy/
│   ├── localization/               # Scripts de traducción XML/INI, Partners y GrammarPolice
│   ├── qa/                         # Auditorías integrales y run_all_checks.ps1
│   ├── doctor.ps1                  # Diagnóstico rápido de dependencias y logs
│   └── requirements.txt
├── ARCHITECTURE.md                 # Arquitectura interna, secuencia NAudio y máquina de estados EMS/Fire
├── CHANGELOG.md · CONTRIBUTING.md · CODE_OF_CONDUCT.md · SECURITY.md · SUPPORT.md · LICENSE
├── dev.ps1 · pyproject.toml        # CLI unificada de desarrollo y metadatos Python
└── README.md
```

---

## Seguridad, Comunidad y Licencia

- Lee [`SECURITY.md`](SECURITY.md) antes de reportar incidencias con claves API o fallos críticos.
- Consulta [`SUPPORT.md`](SUPPORT.md) para diagnósticos rápidos, [`CONTRIBUTING.md`](CONTRIBUTING.md) para contribuir y [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).
- Distribuido bajo la licencia **GNU General Public License v3.0 (GPLv3)** — ver [`LICENSE`](LICENSE).
