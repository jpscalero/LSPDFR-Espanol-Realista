# Arquitectura Técnica (`ARCHITECTURE.md`)

Documento de referencia para desarrolladores que explora el diseño interno de **`ComunicacionTacticaES.dll` v0.3.2 (`C# 5 / .NET 4.7.2 x64`)**, el **bus tipado + mezclador continuo `NAudio` con *Sidechain Ducking***, el **pipeline de síntesis + caché DSP v3.5 (`Python`)** y el **sistema de calidad multi-capa (`C# + unittest + GTA V QA`)**.

---

## 1. Vista Global de Subsistemas

```mermaid
flowchart TB
    subgraph RPH["RAGE Plugin Hook + LSPDFR Runtime"]
        EV["Events API (OnDuty, Callout, Pullover, Pursuit, Arrest, MDT Lookup, Backup)"]
        WRLD["GTA V World (Vehicles, Peds, Fires, RainLevel, TimeOfDay, Zones)"]
    end

    subgraph TACTICA["ComunicacionTacticaES.dll v0.3.2 (.NET 4.7.2 x64)"]
        MAIN["Main.cs + F4 Commands\n(Telemetria, Silenciador GTA, TestAudio, DumpMetrics)"]
        BUS["TypedEventBus.cs\n(CooldownMatrix + TokenBucket Stopwatch)"]
        EMS["EmsFireMonitor.cs\n(Tick 1800ms, polmav 420m, Fires 65m, Vivo vs DOA 26m)"]
        RES["LocationResolver.cs\n(Indice STREETS/AREAS/MODEL/COLOUR, ExpandToken, RGB)"]
        LIB["TransmissionLibrary.cs\n(PickNonRepeating, AppendStitchedLocation, Guardas null)"]
        QUEUE["AudioQueueManager.cs + SidechainDuckingProvider\n(WaveOut Persistente 0 Reconexiones, Ducking -7dB/75ms, StitchedPCM)"]
        MET["MetricsReporter.cs\n(Escritor asincrono tactica_metrics.json)"]
    end

    subgraph PIPELINE["Toolchain Offline / Caché Runtime (Python + PowerShell)"]
        PHON["phonetic_map_es.py\n(309 calles, 101 zonas, OTAN)"]
        DSP["audio_dsp_v3.py + lspdfr_partners_cache_service.py\n(8 perfiles P25/APX, Cache SHA-256 Partners)"]
        LOC["tools/localization/*.py\n(XMLs sin inglés, BOM, dedup Partners)"]
        QA["tests/ + tools/qa/\n(Aserciones C#, unittest DSP/Cache, 0/0/0/0)"]
    end

    EV --> MAIN
    WRLD --> MAIN
    WRLD --> EMS
    MAIN --> BUS
    EMS --> BUS
    BUS --> RES
    BUS --> LIB
    RES --> LIB
    LIB --> QUEUE
    MAIN --> MET
    PHON --> DSP --> LOC --> QA
```

---

## 2. Secuencia en Tiempo Real: Mezclador Continuo y *Sidechain Ducking* (`v0.3.2`)

`TypedEventBus` filtra eventos por `CooldownMatrix` + `TokenBucketLimiter` y `AudioQueueManager` dirige los carriles `Background` (`Low`/`Normal`) y `Priority` (`High`/`Critical`) sobre un único `WaveOutEvent` persistente (`0` reconexiones) a `24000 Hz` mono:

```mermaid
sequenceDiagram
    participant M as Main / MonitorFiber (450 ms)
    participant BUS as TypedEventBus (Cooldown + TokenBucket)
    participant Q as AudioQueueManager (2 Carriles + NotBeforeUtc)
    participant P as AudioPump GameFiber (Step 22-80 ms)
    participant E as Functions.GetIsAudioEngineBusy()
    participant DUCK as SidechainDuckingProvider (-7 dB / 75 ms)
    participant NA as WaveOutEvent Persistente (0 Reconexiones)

    M->>BUS: Publish(PursuitRadioEvent Critical)
    BUS->>Q: EnqueueDelayed(tx, 1500 ms)
    P->>NA: EnsureOutputGraphInitialized() [una sola vez]

    loop RunPumpLoop (no bloqueante)
        P->>E: GetIsAudioEngineBusy()
        alt LSPDFR activo >= 100 ms o cooldown 1600 ms
            P->>DUCK: ClearAllInputs() [ceder sin cerrar WaveOutEvent]
        else Canal libre
            P->>Q: DequeueNext(Background / Priority listos)
            P->>DUCK: AddBackgroundInput / AddPriorityInput (StitchedGroupSampleProvider PCM)
            DUCK->>DUCK: Rampa -7 dB (75 ms) sobre Background si hay Priority activo
            P->>P: DrainSubtitleCuesOnFiber() -> Game.DisplaySubtitle(...)
        end
    end
```

---

## 3. Máquina de Estados de `EmsFireMonitor`

```mermaid
stateDiagram-v2
    [*] --> PatrullaSinFuego
    PatrullaSinFuego --> SolicitudProactiva : "World.GetAllFires() >= 2 en <65m (cooldown 95s)"
    PatrullaSinFuego --> EnRutaCodigo3 : "OnBackupUnitCreated o ambulancia/firetruk <scanDist con sirena"
    SolicitudProactiva --> EnRutaCodigo3 : "Unidad spawneada en ruta"
    EnRutaCodigo3 --> EnEscena : "dist < 34m y Speed < 2.6"
    EnEscena --> PacienteConVida : "EMS: 12s y herido con vida <26m"
    EnEscena --> DecesoDOA_Forense : "EMS: 12s y solo fallecido (DOA)"
    EnEscena --> EscenaEnfriada : "Bomberos: 12s tras despliegue"
    PacienteConVida --> [*]
    DecesoDOA_Forense --> [*]
    EscenaEnfriada --> [*]
```

---

## 4. Contrato de Audio y Resolución (`LocationResolver.cs`)

### Reglas Estrictas de Concatenación (`DISPATCH_OPEN` + Piezas + `DISPATCH_CLOSER`)
1. `DISPATCH_OPEN`: contiene tono de apertura (`880 -> 1174.6 Hz` rutina o triple pulso `1180/840 Hz` emergencia) + clic PTT, **sin cola squelch final** (`tail_s = 10 ms`).
2. **Piezas intermedias (`DIRECTION`, `STREETS`, `AREAS`, `COLOUR`, `CAR_MODEL`)**: perfil `DISPATCH_PIECE` (**0 ms de tono, 0 ms PTT, 0 ms squelch**), separación configurada en C# de **`GapAfterMs = 8 ms`**.
3. `DISPATCH_CLOSER`: **sin tono ni PTT al inicio**, cierra la transmisión con cola real de squelch (`44–62 ms`).

### Normalización de Calles y Zonas (`ExpandToken`)
1. Elimina `'` sin partir palabras (`Adam's` → `ADAMS`, evitando falsos positivos `'S` → `SOUTH`).
2. Convierte todo separador (`_`, `.`, `-`) en espacios y divide por tokens exactos.
3. Expande solo **palabras completas** (`BLVD`, `AVE`, `ST`, `DR`, `RD`, `FWY`, `HWY`, `PKWY`, `LN`, `PL`, `CT`, `MT`, `N/S/E/W`) + alias ortográficos de GTA V (`BOLLINGBROKE`→`BOLINGBROKE`, `CHILLIAD`→`CHILIAD`, `GRANDE`→`GRAND`, `PORCOPIO`→`PROCOPIO`).
4. Retira únicamente sufijos numéricos de toma `_0\d` preservando `_ST`, `_1`, `ROUTE_68`.

---

## 5. Estrategia de Aislamiento y Pruebas Multi-OS

## 6. Radio ↔ realidad (`RadioRealityBinder.cs`)

Cada transmisión que promete un actor pide primero la unidad real a LSPDFR (`LocalUnit`, `AirUnit`, `Ambulance`, `Firetruck`). El binder solo deja construir la línea si la petición se concede; si no, la transmisión se emite sin esa promesa (o no se emite).

| Transmisión | Unidad solicitada | Condición de la línea |
| :--- | :--- | :--- |
| Acompañante de callout | `LocalUnit` / `Code3` | Petición concedida |
| Refuerzo de persecución, *bailout* y `10-33` | `LocalUnit` / `Pursuit` o `Code3` | Petición concedida |
| Ángel 1 | `AirUnit` / `Code3` | `polmav` real a `420 m` |
| Bomberos proactivos | `Firetruck` / `Code3` | Petición concedida |
| Médico 12 en `10-33` | `Ambulance` / `Code3` | Petición concedida |
| `10-15` de cierre | — | Sospechoso detenido o abatido |
| Charla ambiental | — | Zona/clima/unidad real presente |

- El código fuente de `ComunicacionTacticaES` se mantiene estricto en **C# 5** (`/langversion:5` de `csc.exe`) para compilar tanto con MSBuild como en cualquier PC Windows con .NET Framework 4.x sin requerir Visual Studio.
- Para validar compilación y comportamiento en **GitHub Actions (`windows-latest`)** sin redistribuir librerías propietarias (`RagePluginHook.dll`, `LSPD First Response.dll`, `NAudio*.dll`), [`tests/csharp/RphStubs.cs`](tests/csharp/RphStubs.cs) define únicamente los contratos públicos consumidos por el plugin y [`ComunicacionTacticaES.Tests.cs`](tests/csharp/ComunicacionTacticaES.Tests.cs) ejecuta más de `100` aserciones reales en tiempo de ejecución.
