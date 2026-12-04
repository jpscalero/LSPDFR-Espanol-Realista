# Plan Maestro de Ingeniería y Producto: LSPDFR Español Realista (`v0.2.0` → `v5.0.0`)

> **Compromiso de Profundidad por Versión (Mínimo ≥ 40–150 min / Release):** Hoja de ruta técnica y de producto para llevar este mod desde su base estable [`v0.2.0`](INFORME_TECNICO_v0.2.0.md) hasta la simulación policial integral `v5.0.0`.

## 1. Presupuesto Global de Rendimiento y Estabilidad (Invariantes `0.3.0` → `5.0.0`)

| Dimensión Técnica | Límite Obligatorio en Ejecución (`GTA V Legacy`) | Herramienta / Mecanismo de Control |
| :--- | :--- | :--- |
| **Impacto en Hilo Principal (`GameFiber`)** | `< 1.5 ms` de CPU promedio por ciclo (`tick`); **0** I/O de red/disco síncrono en hilo de juego | Tareas asíncronas en hilos dedicados + colas *lock-free* / `ConcurrentQueue` |
| **Memoria y Presión GC** | `< 45 MB` de heap gestionado estable; **0** fugas de `WaveOutEvent` o `NativeHandle` en 4h | Patrón `Dispose` estricto + *Object Pooling* de buffers `float[]` |
| **Estándar Acústico WAV / PCM** | PCM 16-bit estricto, frecuencia preservada, RMS `3000–9000`, pico `≤ 32767`, silencios `4–120 ms` | `verificar_realismo_final.py (0/0/0/0)` + pruebas espectrales |
| **Colisiones / Solapamientos** | **0** transmisiones simultáneas pisándose entre LSPDFR, `DynamicDispatch`, `GrammarPolice` y `Partners` | Bloqueo por `GetIsAudioEngineBusy()` + árbitro *half-duplex* |
| **Integridad Base del Juego** | **0** modificaciones a `.rpf`, `update.rpf` o `.awc` en el núcleo | Aislamiento estricto en `plugins\LSPDFR\` y `lspdfr\audio\scanner\` |

---

## 2. Mapa Evolutivo Completo (`v0.2.0` → `v5.0.0`, `17` Releases)

```mermaid
flowchart TD
    subgraph F1["Fase 1: Arquitectura Reactiva, Datos Viales y Tacticas Policiales (v0.2.0 a v0.6.0)"]
        direction LR
        V02["v0.2.0 Base Certificada (Actual)"] --> V03["v0.3.0 EventBus + Sidechain Ducking + Cache TTS (50m)"]
        V03 --> V04["v0.4.0 Overlap-Add PCM + NATO Plates + Agencias (75m)"]
        V04 --> V05["v0.5.0 PursuitFSM 7 Estados + Fisica PIT/Puas (70m)"]
        V05 --> V06["v0.6.0 SceneRiskClassifier + Felony Stop + CaseID (65m)"]
    end

    subgraph F2["Fase 2: NIMS/ICS Medico-Bomberos, Simulacion RF y Release LTS (v0.7.0 a v1.0.0)"]
        direction LR
        V07["v0.7.0 Motor NIMS/ICS Batallon 1 + Triaje + Hospitales (80m)"] --> V08["v0.8.0 DSP v4 RF Dinamico + Tuneles + Doppler (90m)"]
        V08 --> V09["v0.9.0 Hardening Soak-Test 4h + Zero-Alloc Profiler (60m)"]
        V09 --> V10["v1.0.0 LTS Arquitectura Hexagonal + UI + CI (95m)"]
    end

    subgraph F3["Fase 3: IA Neural Offline, PTT Unico y Cognicion NPC (v1.5.0 a v2.5.0)"]
        direction LR
        V15["v1.5.0 UnifiedPTT Half-Duplex + Bridge IPC (70m)"] --> V20["v2.0.0 Demonio ONNX Piper/Whisper + NLG Vivo (110m)"]
        V20 --> V25["v2.5.0 PedMindState Psicologia Interrogatorios (80m)"]
    end

    subgraph F4["Fase 4: Multicanal, Audio 3D Binaural y Autonomia Total (v3.0.0 a v5.0.0)"]
        direction LR
        V30["v3.0.0 Scan List P25 4 Canales + SQLite Turno (95m)"] --> V35["v3.5.0 Mando Compartido AmbientAI + Convoy (70m)"]
        V35 --> V40["v4.0.0 Audio Binaural 3D + Tablet CAD DirectX (110m)"]
        V40 --> V45["v4.5.0 CityDispatchDirector Emergente (85m)"]
        V45 --> V50["v5.0.0 Suite Autonoma + Auto-Localizer Watchdog (120m)"]
    end

    F1 --> F2 --> F3 --> F4
```

---

## 3. Arquitectura Objetivo del Ecosistema (`v5.0.0`)

```mermaid
flowchart LR
    PTT["UnifiedPTT + Whisper Local ASR"] --> BUS["TypedEventBus + Half-Duplex Arbiter"]
    GTA["RPH / LSPDFR World + PursuitFSM + NIMS"] --> BUS
    CITY["CityDispatchDirector + SQLite Career.db"] --> BUS
    BUS --> NLG["ProceduralRadioGrammar + PedMindState"]
    NLG --> CACHE["Cache SHA-256 WAV + ONNX TacticaVoiceDaemon"]
    CACHE --> STITCH["PhraseStitcherEngine Overlap-Add PCM"]
    STITCH --> RF["RfChannelProcessor DSP v4.5 + Tuneles"]
    RF --> SPATIAL["Audio Binaural 3D + Mixing Ducking NAudio"]
    BUS --> CAD["Tablet CAD DirectX + Logs JSON"]
```

---

## 4. Especificación Completa por Versión (`v0.2.0` → `v5.0.0`)

### `v0.2.0` — Cimiento Español Neutro y Radio Táctica *(Estado Actual Certificado)*
- `ComunicacionTacticaES.dll` (`78,336 B`), `131` clips v2.0 validados, `3,008` WAVs DSP v3.5 (`0/0/0/0`), `144` XML válidos (`0` inglés residual en `9,086` etiquetas) y `0` colisiones en `LSPDFRPartners\Radio\Custom\` (`191` frases).

### `v0.3.0` — Bus de Eventos Tipado, Mezclador `NAudio` con *Sidechain Ducking* y Caché DSP para IA *(Implementado)*
- `TypedEventBus` + `CooldownMatrix` + *Token Bucket* con `Stopwatch` (`TypedEventBus.cs`).
- Grafo continuo `WaveOutEvent` (`0` reconexiones) + `MixingSampleProvider` + `VolumeSampleProvider` + `SidechainDuckingProvider` (`-7 dB` en `75 ms` ante prioridad `Critical`/`High`) + concatenación exacta por muestras (`StitchedGroupSampleProvider`).
- Servicio de caché `SHA-256` [`tools/audio/lspdfr_partners_cache_service.py`](../tools/audio/lspdfr_partners_cache_service.py) para `LSPDFR Partners Audio\` aplicando DSP `audio_dsp_v3.py` y mitigando bloqueos `HTTP 429`.
- Comandos consola RPH `F4` (`Tactica_Status`, `Tactica_Silenciar`, `Tactica_TestAudio`, `Tactica_DumpMetrics`) + telemetría asíncrona `tactica_metrics.json` (`MetricsReporter.cs`) + batería C#/Python.

### `v0.4.0` — Motor Concatenativo PCM `Overlap-Add`, Matrículas NATO, Cruces Viales y Multi-Agencia *(75–90 min)*
- `PhraseStitcherEngine : ISampleProvider` (resampling homogéneo `24000 Hz` en `float[]` + ventana de Hann `6 ms` sin pausas en `GameFiber`).
- Sub-banco ~95 micro-clips (`0–9`, alfabeto NATO españolizado, conectores y prefijos de agencia).
- Vocalización en vivo de `vehicle.LicensePlate` + detección ortogonal de cruces viales (`±35 m`) + `JurisdictionRouter` (**LSPD**, **LSSD**, **SAHP**).

### `v0.5.0` — FSM Táctica de Persecución (7 Estados) y Analizador Cinemático de Maniobras *(70–85 min)*
- `PursuitTacticalFSM` de 7 estados con histéresis garantizada y tests simulados.
- `KinematicTelemetryAnalyzer`: derivadas `Δv/Δt`, detección PIT (`HasBeenDamagedBy`), `Wheels[i].Burst` y coordinación de flancos en `100 m`.
- `CompanionTacticalSync` en vehículo compartido o escolta.

### `v0.6.0` — Evaluador de Riesgo Continuo (`SceneRiskClassifier`), *Felony Stop* y Cadena de Custodia *(65–80 min)*
- Puntuación `0–100` en tiempo real (`Score ≥ 75` escala automáticamente a *Felony Stop* con ~40 clips tácticos y bloqueo multi-unidad).
- `CaseLedger` generando `IncidentCaseID` (`LS-YY-XXXX`) en detenciones `10-15`, incautaciones y envíos de transporte/grúa.

### `v0.7.0` — Simulador NIMS / ICS Completo de Bomberos (`LSFD`) y Medicina Táctica (`EMS`) *(80–95 min)*
- `NimsCommandController` (`Batallón 1`, sectorización caliente/tibia/fría, cortes viales LSPD, `Escalera 4` y `HazMat`).
- `MedicalTriageEngine` (hueso/daño real, exigencia de `"Escena Segura"` en tiroteos, trauma vs `10-55 DOA` con Forense) + ~55 clips nuevos + rastreador de traslado al hospital cercano hasta retorno `10-8`.

### `v0.8.0` — Motor Acústico DSP v4.0 en Tiempo Real (Simulador RF P25, Túneles y Doppler) *(90–110 min)*
- `RfChannelProcessor : ISampleProvider` en C# puro (biquad IIR 4º orden, compresión *look-ahead*, saturador de cápsula).
- `SignalPropagationModel`: 4 repetidores virtuales (*Chiliad*, *Vinewood*, *Maze Bank*, *Paleto*), interiores/túneles con *IMBE packet-loss dropouts* (`18–32 ms`) + piso paramétrico Doppler de cabina.

### `v0.9.0` — Endurecimiento de Producción (*Soak Test* 4h, Zero-Allocation Pool & Watchdog) *(60–75 min)*
- Eliminación de asignaciones en *hot paths* (`ArrayPool<float>`), `HealthWatchdog` con recuperación ante desconexión de dispositivo de audio y simulador de stress de `10,000` eventos con delta RAM `< 2 MB`.

### `v1.0.0` — Edición Estable LTS `"Patrulla Completa"` (Kernel Hexagonal + Menú `RageNativeUI` + CI) *(95–120 min)*
- Refactorización hexagonal (`TacticaES.Core.dll`, `TacticaES.Audio.dll`, `ComunicacionTacticaES.dll`).
- Menú `RageNativeUI` (`F7`) completo con persistencia `.ini` + pipeline CI `release_build.ps1` (unit tests + compilación `Release x64` + verificación `0/0/0/0`).

### `v1.5.0` — PTT Único Inteligente (`UnifiedPTT`) + Bus IPC Multi-Plugin *(70–90 min)*
- `UnifiedPttArbiter` unificando `GrammarPolice` / `DynamicDispatch` / `Partners` en una tecla (`< 120 ms`), enclavamiento *half-duplex* real y puente IPC (`NamedPipe`/`MemoryMappedFile`).

### `v2.0.0` — Motor IA Híbrido Offline (`TacticaVoiceDaemon`: ONNX TTS + `Whisper` + NLG Vivo) *(110–140 min)*
- Demonio local IPC con **Piper / Kokoro ONNX TTS** (`< 220 ms` TTFB) y **`faster-whisper` ASR** alimentando directamente `RfChannelProcessor`, con fallback automático `< 50 ms` + `ProceduralRadioGrammar`.

### `v2.5.0` — Simulador Psicológico de Sospechosos y Testigos (`PedMindState`) *(80–100 min)*
- Vector psicológico persistente por NPC (`Cooperación`, `Nerviosismo`, `Intoxicación`, `Hostilidad`, `SolidezCoartada`) con detección dinámica de contradicciones frente a contrabando hallado y batería de `50` escenarios.

### `v3.0.0` — Radio Multicanal P25 (`Scan List`) y Persistencia de Turno/Carrera (`SQLite`) *(95–120 min)*
- `ScanListManager` de 4 canales físicos (`CH1–CH4`) con *Priority Scan* + base relacional `SQLite` (`CareerState.db`) para memoria episódica del elenco y mapas térmicos de delincuencia.

### `v3.5.0` — Operaciones Conjuntas Multi-Patrulla y Relevo `AmbientAICallouts` *(70–85 min)*
- `JointSceneCoordinator` con entrega formal de mando por radio, asignación de perímetros K-9 y escolta de convoyes a *Bolingbroke*.

### `v4.0.0` — Audio Espacial Binaural 3D, Tablet CAD DirectX y Multi-Agencia Especializada *(110–140 min)*
- `SpatialRadioEngine` HRTF (tablero coche vs puerta abierta vs solapa izquierda `L -20%`), HUD `Tablet CAD DirectX` (`< 0.5 ms/frame`), Guardia Costera, Guardabosques y NOOSE táctico completo.

### `v4.5.0` — Cerebro Sistémico de Ciudad (`CityDispatchDirector`) *(85–105 min)*
- Director urbano dinámico según hora, barrio y lluvia con regulación realista de congestión de canal y coherencia con incidentes en ruta.

### `v5.0.0` — Suite Autónoma `"Los Santos en Español 5.0"` (SDK Abierto y `Auto-Localizer Watchdog`) *(120–150 min)*
- `Auto-Localizer Watchdog` vigilando `plugins\LSPDFR\` y traduciendo/doblando automáticamente callouts futuros bajo verificación `0/0/0/0`, SDK declarativo JSON/YAML sin recompilar C#, y addon opcional `.awc/OpenIV` reversible e independiente.
