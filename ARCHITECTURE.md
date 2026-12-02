# Arquitectura Técnica (`ARCHITECTURE.md`)

Documento de referencia para desarrolladores que explora el diseño interno de **`ComunicacionTacticaES.dll` (`C# / .NET 4.7.2 x64`)**, el **pipeline de síntesis neural + DSP v3.5 (`Python`)** y el **sistema de calidad multi-capa (`C# + unittest + GTA V QA`)**.

---

## 1. Vista Global de Subsistemas

```mermaid
flowchart TB
    subgraph RPH["RAGE Plugin Hook + LSPDFR Runtime"]
        EV["Events API (OnDuty, Callout, Pullover, Pursuit, Arrest, MDT Lookup, Backup)"]
        WRLD["GTA V World (Vehicles, Peds, Fires, RainLevel, TimeOfDay, Zones)"]
    end

    subgraph TACTICA["ComunicacionTacticaES.dll (.NET 4.7.2 x64)"]
        MAIN["Main.cs\n(Orquestador, Telemetría 23s, 10-33 55m, Charlas 10-8)"]
        EMS["EmsFireMonitor.cs\n(Tick 1800ms, polmav 420m, Fires 65m, Vivo vs DOA 26m)"]
        RES["LocationResolver.cs\n(Índice STREETS/AREAS/MODEL/COLOUR, ExpandToken, RGB)"]
        LIB["TransmissionLibrary.cs\n(PickNonRepeating, AppendStitchedLocation, Guardas null)"]
        QUEUE["AudioQueueManager.cs\n(Cola 4 niveles max=5, Caducidad, WaveOutEvent + Subtítulos)"]
    end

    subgraph PIPELINE["Toolchain Offline / Build (Python + PowerShell)"]
        PHON["phonetic_map_es.py\n(309 calles, 101 zonas, OTAN)"]
        DSP["audio_dsp_v3.py\n(8 perfiles P25/APX, IMBE 50Hz, MDC-1200, Rotor)"]
        LOC["tools/localization/*.py\n(XMLs sin inglés, BOM, dedup Partners)"]
        QA["tests/ + tools/qa/\n(61 aserciones C#, 26 unittest, 0/0/0/0)"]
    end

    EV --> MAIN
    EV --> EMS
    WRLD --> MAIN
    WRLD --> EMS
    MAIN --> RES
    EMS --> RES
    MAIN --> LIB
    EMS --> LIB
    RES --> LIB
    LIB --> QUEUE
    PHON --> DSP --> LOC --> QA
```

---

## 2. Secuencia en Tiempo Real: Transmisión sin Solapamiento

`AudioQueueManager` coordina la reproducción en su propio `GameFiber` dedicado (`AudioPump`) respetando siempre los turnos de locución del scanner nativo de LSPDFR, *GrammarPolice* o *LSPDFRPartners*:

```mermaid
sequenceDiagram
    participant M as Main / MonitorFiber (450 ms)
    participant L as TransmissionLibrary
    participant Q as AudioQueueManager (Lock + Cap=5)
    participant P as AudioPump GameFiber
    participant E as Functions.GetIsAudioEngineBusy()
    participant NA as NAudio WaveOutEvent

    M->>L: BuildPursuitStart(cfg, resolvedLoc)
    L-->>M: RadioTransmission(Priority=Critical, Stale=18s, Segments[])
    M->>Q: Enqueue(tx) [descarta Low si Count>=5]

    loop RunPumpLoop (tick 80 ms)
        P->>Q: PeekHighestReady() + PruneExpired()
        alt Motor LSPDFR ocupado o Loading
            P->>E: GetIsAudioEngineBusy() == true
            P->>P: GameFiber.Sleep(150 ms)
        else Libre (Critical salta pausa 1400 ms)
            P->>Q: DequeueNext()
            loop Cada AudioSegment
                P->>NA: AudioFileReader + WaveOutEvent.Play()
                opt EnableRadioSubtitles == true
                    P->>P: Game.DisplaySubtitle(sub, dur+750ms)
                end
                P->>P: Poll hasta PlaybackStopped o Deadline
                P->>NA: CleanupLocked() + Dispose()
                opt GapAfterMs > 0
                    P->>P: Sleep(8ms en piezas / 500-750ms entre turnos)
                end
            end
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

- El código fuente de `ComunicacionTacticaES` se mantiene estricto en **C# 5** (`/langversion:5` de `csc.exe`) para compilar tanto con MSBuild como en cualquier PC Windows con .NET Framework 4.x sin requerir Visual Studio.
- Para validar compilación y comportamiento en **GitHub Actions (`windows-latest`)** sin redistribuir librerías propietarias (`RagePluginHook.dll`, `LSPD First Response.dll`, `NAudio*.dll`), [`tests/csharp/RphStubs.cs`](tests/csharp/RphStubs.cs) define únicamente los contratos públicos consumidos por el plugin y [`ComunicacionTacticaES.Tests.cs`](tests/csharp/ComunicacionTacticaES.Tests.cs) ejecuta `61` aserciones reales en tiempo de ejecución.
