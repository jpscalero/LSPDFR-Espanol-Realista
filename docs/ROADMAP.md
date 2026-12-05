# Plan Maestro de Ingeniería y Producto: LSPDFR Español Realista (`v0.3.1` → `v2.0.0`)

> Hoja de ruta técnica y de producto del mod, escrita para poder **implementar cada versión sin ambigüedad** y **auditarla contra el juego real**.
>
> Base de partida: `v0.3.1` publicada (147 clips tácticos, 530 aserciones C#, 37 tests Python, radio ↔ realidad con `RadioRealityBinder` + `RadioArrivalPoint`).
>
> **Regla que gobierna todo el documento:** una versión solo se cierra cuando cada afirmación nueva de la radio tiene una consulta al mundo que la respalde y un test que la demuestre. Lo que no se pueda verificar, no se anuncia.

---

## 0. Cómo leer esta hoja de ruta

Cada versión se especifica con la misma plantilla de nueve campos:

| Campo | Qué responde |
| :--- | :--- |
| **Objetivo** | Qué gana el jugador en una frase. |
| **Lo que se oye y se ve** | El resultado perceptible, no la implementación. |
| **Mecánica y APIs** | De dónde sale cada dato (`Rage`, `LSPDFR`, `NAudio`, ficheros). |
| **Entregables** | Ficheros nuevos o reescritos, con su responsabilidad. |
| **Audio** | Clips nuevos y perfil DSP exigido. |
| **Aceptación** | Criterios medibles que bloquean el cierre. |
| **Límites honestos** | Lo que esta versión **no** va a conseguir. |
| **Riesgos** | Qué puede romperla y cómo se mitiga. |
| **Estimación** | Horas de ingeniería reales (no minutos de demo). |

Las estimaciones son de trabajo efectivo (diseño + código + audio + pruebas + auditoría en partida). No son promesas de calendario: sirven para decidir qué se puede meter en una release sin mentir en el changelog.

### 0.1 Política de versiones

El proyecto usa `MAJOR.MINOR.PATCH` ([Versionado Semántico](https://semver.org/lang/es/)) con tres niveles de esfuerzo:

| Nivel | Formato | Cuándo se usa | Ejemplos |
| :--- | :--- | :--- | :--- |
| **Parche** | `X.Y.Z` (sube `Z`) | Corrección o actualización **simple, rápida o urgente**: un fallo concreto, un texto, un ajuste de audio, de INI o de log. Se publica **cuando el error aparece**, sin esperar a la siguiente release planificada. | `v0.3.1` |
| **Menor** | `X.Y.0` (sube `Y`, `Z = 0`) | Actualización **algo importante**: una función o módulo nuevos, una tanda de clips o una mejora perceptible que no cambia la arquitectura ni el contrato del proyecto. | `v0.4.0` … `v0.9.0`, `v1.1.0` … `v1.9.0` |
| **Mayor** | `X.0.0` (sube `X`, `Y = Z = 0`) | Hito **super importante**: cambio de arquitectura, edición estable/LTS o suite final que redefine el producto. | `v1.0.0`, `v2.0.0` |

Reglas de convivencia con la hoja de ruta:

1. **Los parches no ocupan hueco en la serie planificada.** La serie avanza de `0,1` en `0,1` (`v0.4.0` … `v2.0.0`); un `v0.3.2`, `v0.4.1` o `v1.2.1` puede publicarse entre dos hitos sin renumerar nada.
2. **Un parche no mete funciones nuevas grandes.** Si la corrección exige rediseño, se convierte en la siguiente versión menor.
3. **Los mayores están reservados.** `v1.0.0` (LTS «Patrulla Completa») y `v2.0.0` (suite autónoma) son los dos únicos hitos mayores de esta hoja de ruta; no se publica un `X.0.0` «de paso».
4. **Una versión, un identificador.** `AssemblyInfo.cs`, `.csproj`, `CHANGELOG.md`, el tag de Git y los ZIP de release deben llevar exactamente la misma versión.

---

## 1. La regla de oro, ampliada: **una sola verdad**

`v0.3.1` introdujo la regla para las unidades. A partir de aquí se aplica a **todo** lo que la radio dice, sin excepciones:

1. **Nada se anuncia si el mundo no lo confirma.** Cada línea con una afirmación factual se construye después de consultar el estado real (vehículo, ped, fuego, clima, zona, hora, servicio activo). Si la consulta falla o contradice la frase, se emite una versión más débil o se calla.
2. **Nada aparece encima del agente.** Toda materialización pasa por `RadioArrivalPoint` (detrás del rumbo, sobre calle, ≥ 40 m) y `RadioUnitSpawner` (≥ 35 m de separación). Esto se extiende a bomberos, ambulancias, grúas, K-9 y unidades de convoy.
3. **La unidad llega por su medio.** Terrestres con `exactLocation: true` sobre un punto calculado; aéreas con `exactLocation: false` para que despeguen de helipuerto. Nunca se fuerza un `polmav` sobre el jugador.
4. **Una afirmación, una consulta, un test.** Toda frase nueva entra en la matriz de la sección 8 con su consulta y su aserción.
5. **Silencio antes que mentira.** Un canal vacío es preferible a una unidad fantasma, un herido que no existe o un incendio ya extinguido.
6. **El estado se reconstruye, no se inventa.** Lo que sobrevive a un reinicio (casos, turno, cadena de custodia) se escribe de forma atómica y se valida al cargar; si el fichero está corrupto, se ignora y se registra.
7. **Los límites se documentan.** Cada versión declara en su INI y en el README qué no simula. Un mod que promete lo que no hace es menos realista que uno que calla.

### 1.1 Condición de verdad por tipo de afirmación

| Afirmación de la radio | Consulta obligatoria antes de emitir |
| :--- | :--- |
| «Unidad en camino / en escena» | `RadioRealityBinder` + `RadioUnitSpawner` + distancia real |
| «Persecución en curso / sospechoso a pie» | `Functions.GetActivePursuit()`, `Pursuit.Suspect`, `Ped.IsInCombat` |
| «Neumático reventado / PIT» | `Vehicle.IsTireBurst(i)`, contacto + ángulo relativo medidos |
| «Herido / DOA / escena segura» | `Ped.Health`, `Ped.IsDead`, disparos recientes en 30 m |
| «Incendio activo / sector caliente» | `World.GetAllFires()` y distancia al foco |
| «Tráfico denso / lluvia / noche» | densidad de vehículos en 60 m, `World.Weather`, `World.TimeOfDay` |
| «K-9 / SWAT / grúa en escena» | existencia real del modelo y distancia |
| «Matrícula X» | `Vehicle.LicensePlate` del vehículo objetivo, existente en ese instante |
| «Esquina de X y Y» | dos nodos viales a ≤ 35 m con ángulo 55–125° |
| «Traslado a hospital» | distancia real a los 4 hospitales + unidad EMS viva |
| «Caso LS-YY-XXXX» | registro creado en `CaseLedger` en ese incidente |

---

## 2. Invariantes de rendimiento (obligatorios en todas las versiones)

| Dimensión | Límite | Cómo se controla |
| :--- | :--- | :--- |
| Hilo principal (`GameFiber`) | `< 1.5 ms` de CPU medio por tick; 0 E/S de disco o red síncrona | Colas `ConcurrentQueue`, cachés en memoria, escritura en hilo dedicado |
| Memoria gestionada | `< 45 MB` estables; deriva `< 2 MB` en 4 h | `ArrayPool<float>`, buffers reutilizados, `Dispose` estricto |
| Audio | 24 000 Hz mono 16-bit PCM; RMS 3000–9000; pico ≤ 32 767 | `verificar_realismo_final.py` + pruebas espectrales |
| Solapamientos | 0 transmisiones pisándose con LSPDFR, DynamicDispatch, GrammarPolice o Partners | `GetIsAudioEngineBusy()` + árbitro half-duplex |
| Núcleo del juego | 0 modificaciones a `.rpf`, `update.rpf` o `.awc` | Aislamiento en `plugins\LSPDFR\ComunicacionTacticaES\` |
| Compilación | C# 5 (`/langversion:5`), `/warn:4 /warnaserror+`, 0 warnings | `build.ps1` |
| Compatibilidad | GTA V Legacy + LSPDFR 0.4.x + RPH actual | Prueba en partida + `doctor.ps1` |

---

## 3. Vocabulario y códigos (fuente única)

Todo clip y toda línea se construye sobre esta tabla; añadir un código exige añadir su clip y su condición de verdad.

| Código | Uso en el mod | Condición real para usarlo |
| :--- | :--- | :--- |
| `10-8` | En servicio / disponible | Turno activo y sin incidente abierto |
| `10-15` | Sospechoso detenido | Arresto confirmado o sospechoso abatido |
| `10-33` | Emergencia, oficial necesita ayuda | Disparos o agresión contra el jugador |
| `10-50` | Accidente de tráfico | Colisión real entre vehículos |
| `10-51` | Solicitud de grúa | Vehículo inmovilizado real |
| `10-52` | Solicitud de ambulancia | Herido real en escena |
| `10-55` | Fallecido (DOA) | Ped muerto confirmado y forense solicitado |
| `10-80` | Persecución | `GetActivePursuit()` activo |
| `Código 3` | Luces y sirena | Unidad real con sirena activa |
| `Código 4` | Sin más unidades necesarias | Cierre de incidente |
| `Ángel 1` | Apoyo aéreo | `polmav` real a < 420 m |
| `Batallón 1` | Mando de bomberos | ≥ 2 focos o estructura comprometida |
| `Sector caliente/tibio/frío` | Zonificación NIMS | Distancia medida al foco, no inventada |

Regla de estilo: español neutro, sin modismos, frases de 4–12 palabras, sin nombres propios inventados.

---

## 4. Mapa evolutivo (`v0.3.1` → `v2.0.0`, 17 releases)

A partir de `v1.0.0` la numeración avanza **de una en una** (`v1.0.0` → `v1.1.0` → `v1.2.0` → … → `v1.9.0` → `v2.0.0`), sin saltos de medio punto. Los parches (`v0.4.1`, `v1.2.1`…) son correcciones puntuales: se publican cuando hacen falta y no alteran esta serie.

```mermaid
flowchart TD
    subgraph F1["Fase 1 — Verdad verificable y táctica policial (v0.4.0 – v0.6.0)"]
        direction LR
        V04["v0.4.0 Audio PCM + matrículas + agencias\n(cualquier dato del mundo, sin cortes)"]
        V05["v0.5.0 FSM de persecución 7 estados\n(la radio sigue la maniobra real)"]
        V06["v0.6.0 Riesgo de escena + felony stop\n(casos con expediente)"]
        V04 --> V05 --> V06
    end
    subgraph F2["Fase 2 — Emergencias completas y RF creíble (v0.7.0 – v0.9.0)"]
        direction LR
        V07["v0.7.0 NIMS/ICS + triaje + hospitales"]
        V08["v0.8.0 DSP v4.0 RF en vivo\n(repetidores, túneles, Doppler)"]
        V09["v0.9.0 Endurecimiento 4 h\n(cero fugas, watchdog)"]
        V07 --> V08 --> V09
    end
    subgraph F3["Fase 3 — Producto estable, voz y personas (v1.0.0 – v1.4.0)"]
        direction LR
        V10["v1.0.0 LTS hexagonal + menú F7"]
        V11["v1.1.0 PTT único + IPC"]
        V12["v1.2.0 TTS ONNX offline"]
        V13["v1.3.0 ASR y demonio endurecido"]
        V14["v1.4.0 Psicología de sospechosos"]
        V10 --> V11 --> V12 --> V13 --> V14
    end
    subgraph F4["Fase 4 — Ciudad viva y suite autónoma (v1.5.0 – v2.0.0)"]
        direction LR
        V15["v1.5.0 4 canales P25 + carrera SQLite"]
        V16["v1.6.0 Operaciones conjuntas"]
        V17["v1.7.0 Binaural 3D + tablet CAD"]
        V18["v1.8.0 Director: carga de ciudad"]
        V19["v1.9.0 Director: congestión"]
        V20["v2.0.0 Suite autónoma + SDK"]
        V15 --> V16 --> V17 --> V18 --> V19 --> V20
    end
    F1 --> F2 --> F3 --> F4
```

---

## 5. Presupuesto de audio acumulado

| Versión | Clips tácticos | Nuevos | Perfil |
| :--- | ---: | ---: | :--- |
| `v0.3.1` (base) | 147 | — | P25 v3.5, 24 kHz mono |
| `v0.4.0` | 282 | +95 micro-clips, +40 frases | P25 v3.5 + concatenación exacta |
| `v0.5.0` | 342 | +60 (persecución por estado) | P25 v3.5 |
| `v0.6.0` | 382 | +40 (felony stop y custodia) | P25 v3.5 |
| `v0.7.0` | 437 | +55 (NIMS, triaje, hospital) | P25 v3.5 |
| `v0.8.0` | 437 | 0 (re-render con DSP v4.0) | DSP v4.0 en vivo |
| `v0.9.0` | 437 | 0 | DSP v4.0 |
| `v1.0.0` | 447 | +10 (menú y diagnóstico) | DSP v4.0 |
| `v1.1.0` | 462 | +15 (PTT y handoff) | DSP v4.0 |
| `v1.2.0` | 462 + generativo | 0 fijos (TTS bajo demanda) | Híbrido WAV + ONNX |
| `v1.3.0` | 462 + generativo | 0 fijos (ASR sobre TTS y banco) | Híbrido |
| `v1.4.0` | 582 | +120 (interrogatorio) | Híbrido |
| `v1.5.0` | 612 | +30 (canales y turno) | Híbrido |
| `v1.6.0` | 657 | +45 (operaciones conjuntas) | Híbrido |
| `v1.7.0` | 737 | +80 (Costera, Guardabosques, NOOSE) | Híbrido + espacial |
| `v1.8.0` | 762 | +25 (carga y tráfico de fondo) | Híbrido + espacial |
| `v1.9.0` | 777 | +15 (colas de espera y congestión) | Híbrido + espacial |
| `v2.0.0` | 777 + SDK | variable | Híbrido + espacial |

Ninguna release re-renderiza el banco anterior sin motivo: los clips estables se conservan y solo se regenera lo que cambia de perfil.

---

## 6. Especificación completa por versión

### `v0.4.0` — Motor concatenativo PCM, matrículas en vivo, cruces viales y multi-agencia

**Objetivo.** Que la radio pueda leer **cualquier dato variable del mundo** (matrícula, esquina, agencia) sin sonar a recortes pegados, y que cada transmisión salga por la agencia que corresponde al lugar donde está el jugador.

**Lo que se oye y se ve.**
- «Unidad 3-Adam, vehículo con matrícula **Alfa-Bravo-Charlie 4-2-1**, esquina de **Vinewood Boulevard y Alta Street**, sentido este, por **LSPD**».
- La matrícula leída coincide exactamente con la que muestra el juego.
- Las palabras se encadenan sin clic ni silencio rígido: una sola voz continua por transmisión.
- Si el jugador cruza de Los Santos a Blaine County, la siguiente transmisión cambia de agencia y lo declara.

**Mecánica y APIs.**
- `Vehicle.LicensePlate` (8 caracteres en GTA V) se normaliza: mayúsculas, sin espacios decorativos, agrupada en bloques de 3. Se lee con dígitos y alfabeto OTAN españolizado, aplicando corrección de pares confundibles (B/V, P/T, M/N, 3/Z, 5/S, 0/O).
- `Vehicle.Exists()` y la distancia se comprueban **en el momento de emitir**; si el vehículo desapareció o cambió de matrícula, la línea se descarta.
- Cruces: se buscan dos nodos viales (`World.GetNextPositionOnStreet` sobre desplazamientos ortogonales) a ≤ 35 m del jugador, con ángulo entre 55° y 125°, calles distintas, y se emite «esquina de X y Y».
- Agencia: `World.GetZoneLocalizedName` + tabla zona → jurisdicción (LSPD ciudad, LSSD condado, SAHP autopistas), con histéresis de 60 s para no cambiar de agencia cada manzana.
- Todo el cálculo de la transmisión ocurre antes de encolar audio (nunca en el hilo de audio).

**Entregables.**
| Fichero | Responsabilidad |
| :--- | :--- |
| `PhraseStitcherEngine.cs` | `ISampleProvider` que concatena segmentos muestra a muestra, con crossfade Hann de 6 ms (144 muestras a 24 kHz), sin allocations por locución |
| `PhoneticLexicon.cs` | Dígitos (dos formas), alfabeto OTAN español, conectores, prefijos de agencia |
| `LicensePlateVocalizer.cs` | Normalización, agrupación, corrección fonética y cooldown por matrícula |
| `IntersectionResolver.cs` | Detección de cruce, caché por cuadrante, 1 consulta por tick |
| `JurisdictionRouter.cs` | Zona → agencia, historial con histéresis, transferencia de mando |
| `TransmissionLibrary.cs` (ampliado) | Constructor de línea con piezas dinámicas y guardas de existencia |
| `Config.cs` + INI | `LeerMatriculas`, `LeerCallesCompuestas`, `AgenciaAutomatica`, `RadioOtAN` |

**Audio.** +95 micro-clips (0–9 «cero/zero», A–Z OTAN, «guion», «espacio», «matrícula», «esquina de», «y», «sentido», «por») y +40 frases de agencia. Perfil `DISPATCH_PIECE` sin tono, `GapAfterMs` 8 ms, cierre con squelch de 44–62 ms.

**Aceptación.**
1. 10 000 matrículas sintéticas: 0 errores de agrupación y 0 confusiones en pares críticos.
2. Stitching: derivada máxima entre muestras por debajo del umbral de clic en 500 concatenaciones; 0 silencios > 12 ms entre piezas.
3. 50 cruces reales del mapa devuelven dos calles distintas con ángulo válido; 0 falsos positivos en callejón sin salida.
4. 101 zonas mapeadas a una agencia; 0 zonas sin ruta.
5. En partida: leer la matrícula de 10 vehículos y comparar con la pantalla; 0 discrepancias.

**Límites honestos.** No hay reconocimiento de voz del jugador; la matrícula se lee, no se dicta. GTA V solo genera placas de 8 caracteres, así que no se simulan formatos europeos.

**Riesgos.** Duplicar audio al cruzar de agencia (se resuelve encolando una sola pieza de agencia por transmisión); latencia del crossfade (6 ms es imperceptible pero medible en test).

**Estimación.** 26–34 h.

---

### `v0.5.0` — FSM táctica de persecución (7 estados) y análisis cinemático

**Objetivo.** Que la radio **narre la persecución que está ocurriendo**, no una secuencia fija: que distinga inicio, seguimiento, maniobra, fuga a pie y cierre, y que no anuncie un PIT ni un neumático reventado si no ha pasado.

**Lo que se oye y se ve.**
- «10-80, persecución iniciada, sospechoso en **Turismo** blanco, sentido norte por **Del Perro Freeway**».
- «Unidad en paralelo, preparando maniobra».
- «Contacto, intento de PIT, el sospechoso pierde el control».
- «Neumático reventado en el eje delantero derecho, sigue en fuga».
- «Sospechoso a pie, perímetro en **Vinewood Boulevard**».
- «Visual perdida, Código 4, buscando por última dirección conocida».

**Mecánica y APIs.**
- `Functions.GetActivePursuit()`, `Pursuit.Suspect`, `Pursuit.SuspectVehicle`; si la API no expone un dato, se obtiene del `Ped`/`Vehicle` real (nunca se inventa).
- `KinematicTelemetryAnalyzer`: ventanas de 250 ms con `Δv/Δt`, rumbo relativo, distancia lateral y contacto (`Entity.HasBeenDamagedBy` en el último segundo).
- PIT/TVI: contacto + ángulo relativo > 25° + velocidad > 25 m/s + pérdida de rumbo > 15°/s.
- `Vehicle.IsTireBurst(i)` por rueda para anunciar el neumático correcto; `Ped.IsInCombat` y `Ped.IsRunning` para el estado a pie.
- `PursuitTacticalFSM`: 7 estados (`SinPersecucion`, `Declaracion10-80`, `InicioCodigo3`, `SeguimientoParalelo`, `ManiobraTactica`, `SospechosoAPie`, `CierreOPerdida`), histéresis con permanencia mínima de 4 s y transición máxima de 1 por tick.
- `CompanionTacticalSync`: si el compañero va en el vehículo, obedece órdenes de flanco y se anuncia su posición relativa real.

**Entregables.** `PursuitTacticalFSM.cs`, `KinematicTelemetryAnalyzer.cs`, `PursuitNarrator.cs`, ampliación de `RadioRealityBinder` (refuerzo solo si el estado lo pide) y del INI (`UmbralPIT`, `PermanenciaMinimaMs`).

**Audio.** +60 clips (≈ 8 por estado + variantes de PIT, rueda, fuga a pie, perímetro, visual perdida).

**Aceptación.**
1. 10 persecuciones simuladas: 0 rebotes de estado (ninguna transición de ida y vuelta en < 5 s).
2. PIT detectado en < 500 ms desde el contacto válido; 0 falsos positivos con roce lateral suave.
3. Anuncio de neumático solo cuando `IsTireBurst` es verdadero en esa rueda (stubs que lo contradicen).
4. La línea de refuerzo solo se emite si hay unidad real concedida (heredado de `v0.3.1`).
5. En partida: 3 persecuciones reales con el log `Radio-realidad:` revisado estado por estado.

**Límites honestos.** La física de GTA V no expone fuerza de impacto; el PIT se infiere de cinemática, así que un golpe muy leve puede no narrarse. Es preferible a narrar uno falso.

**Riesgos.** Rebotes por ruido en la velocidad (se suaviza con media móvil de 4 muestras); persecuciones múltiples simultáneas (se narra solo la del jugador).

**Estimación.** 30–40 h.

---

### `v0.6.0` — Riesgo de escena, *felony stop* y cadena de custodia

**Objetivo.** Que una parada de tráfico normal y una parada de alto riesgo **se sientan distintas**, y que cada detención deje un expediente coherente que sobreviva al reinicio.

**Lo que se oye y se ve.**
- Parada normal: «Unidad en el lugar, vehículo detenido, comprobando matrícula».
- Riesgo alto: «Solicito unidad de apoyo, ocupantes múltiples, posible arma, adoptando **protocolo de alto riesgo**».
- Secuencia por pasos: manos visibles → salida de uno en uno → arrodillados/cruzados → cacheo → identificación → traslado.
- Al cerrar: «Caso **LS-26-0417**, detenido trasladado, grúa solicitada».

**Mecánica y APIs.**
- `SceneRiskClassifier` (0–100) con pesos declarados y auditables: nivel de búsqueda (0–25), arma visible o en inventario (0–20), número de ocupantes (0–10), velocidad y huida previa (0–10), zona de pandillas (0–10), noche (0–5), unidades presentes (0–10), heridos (0–10). Umbrales: 40 precaución, 75 alto riesgo.
- `FelonyStopController`: cada paso exige una condición del mundo (ped fuera del vehículo, manos arriba por animación, no en combate). Si el ped no cumple, la radio **pide** el paso, no lo da por hecho.
- `CaseLedger.cs`: identificador `LS-YY-XXXX` (año + contador persistente), escritura atómica (temporal + reemplazo), sin datos personales, vinculado a detención, incautación, grúa y hospital; validación al cargar y registro de corrupción sin bloquear el plugin.
- Integración con `Functions.RequestBackup`, `Functions.StopCurrentTask`, grúa (`10-51`) y traslado.

**Entregables.** `SceneRiskClassifier.cs`, `FelonyStopController.cs`, `CaseLedger.cs`, `IncidentNarrator.cs`, INI `[Riesgo]` con pesos y umbrales editables.

**Audio.** +40 clips (≈ 8 pasos × 4 variantes + cierre de caso + grúa).

**Aceptación.**
1. 1 000 incidentes: 0 identificadores duplicados; el expediente sobrevive a reinicio y a cierre forzado.
2. Puntuación reproducible con stubs fijos (mismos datos → misma puntuación).
3. 0 pasos de *felony stop* declarados sin cumplimiento real del ped.
4. La grúa y el traslado solo se anuncian con vehículo inmovilizado o herido real.
5. En partida: 2 paradas normales y 2 de alto riesgo con secuencia completa.

**Límites honestos.** GTA V no tiene un sistema de órdenes verbales; el mod narra y espera condiciones del mundo, no comprende al jugador. El expediente es local del jugador, no un CAD real.

**Riesgos.** Escritura concurrente del libro de casos (cola de un solo escritor); expedientes huérfanos si se mata el proceso a mitad (se validan al cargar).

**Estimación.** 24–32 h.

---

### `v0.7.0` — Simulador NIMS/ICS de bomberos y medicina táctica

**Objetivo.** Que un incendio y un accidente con heridos se gestionen como un incidente real: mando único, sectores por temperatura, triaje y traslado al hospital, sin anunciar bomberos ni ambulancias que no existen.

**Lo que se oye y se ve.**
- «Batallón 1 en escena, establezco mando, fuego en estructura de dos plantas».
- «Sector caliente delimitado, sector tibio en la fachada norte, sector frío en la calle».
- «Corte de tráfico en **Alta Street**, solicito unidad de LSPD».
- «Dos heridos, uno rojo, uno amarillo; escena no segura, esperando confirmación».
- «Unidad 12 en ruta a **Central LS Medical Center**, ETA cuatro minutos».
- «Paciente entregado, 10-8 disponible».

**Mecánica y APIs.**
- `NimsCommandController`: centroide de `World.GetAllFires()`, radios hot ≤ 15 m, warm 15–45 m, cold > 45 m; roles (mando, sector caliente, tibio, frío, seguridad, agua, tráfico) asignados solo si hay bomberos reales; `10-33`/tráfico vehicular solo con LSPD presente.
- `MedicalTriageEngine`: clasificación a partir de `Ped.Health`, `Ped.IsDead`, sangrado/ragdoll y armas en 30 m; colores rojo/amarillo/verde/negro; **no se trata con disparos activos**; DOA exige forense y `10-55`.
- Traslado: hospital más cercano entre Central LS Medical Center, Mount Zonah, Paleto Bay Care Center y Sandy Shores Medical Center, con ETA calculada y retorno `10-8` al completarse.
- Sin duplicar solicitudes: una ambulancia por herido rojo, una por cada dos amarillos, con cooldown por incidente.

**Entregables.** `NimsCommandController.cs`, `MedicalTriageEngine.cs`, `HospitalRouter.cs`, `IncidentRoleBoard.cs`, ampliación de `EmsFireMonitor` y de `RadioRealityBinder` para bomberos y ambulancias.

**Audio.** +55 clips (mando, sectores, agua, escalera, HazMat, triaje, hospitales, retorno).

**Aceptación.**
1. 200 peds stub: clasificación de triaje correcta según salud/estado.
2. 0 tratamientos con disparos en 30 m; 0 DOA sin forense.
3. Hospital elegido = el más cercano de los cuatro en 100 posiciones del mapa.
4. Bomberos y ambulancias solo con unidad real concedida (heredado).
5. En partida: incendio provocado con 2 focos y accidente con 2 heridos, revisando el log completo.

**Límites honestos.** No hay propagación de fuego simulada por el mod (la del juego manda); la sectorización es geométrica, no física. No se simulan recursos limitados de toda la ciudad.

**Riesgos.** Exceso de líneas en incidentes grandes (prioridad y cooldown por rol); ambulancias que no llegan (se degrada a «en ruta» sin inventar escena).

**Estimación.** 32–44 h.

---

### `v0.8.0` — Motor DSP v4.0 en tiempo real (RF, repetidores, túneles y Doppler)

**Objetivo.** Que la radio **suene a radio de verdad en el sitio donde estás**: limpia cerca de un repetidor, sucia y entrecortada en un túnel, con Doppler al pasar rápido y con el volumen del motor de fondo.

**Lo que se oye y se ve.**
- En superficie: voz nítida con squelch corto.
- En túnel o sótano: caída de agudos, microcortes de 18–32 ms y ruido de portadora.
- A alta velocidad: leve desplazamiento de tono y más ruido de cabina.
- Al entrar/salir de cobertura: transición gradual, nunca un corte seco.

**Mecánica y APIs.**
- `RfChannelProcessor : ISampleProvider` en C# puro: paso alto 300 Hz, presencia 2 kHz, paso bajo 3.2 kHz (biquad IIR de 4.º orden), compresor look-ahead, saturación de cápsula y piso de ruido por intensidad de señal.
- `SignalPropagationModel`: 4 repetidores virtuales (Chiliad, Vinewood, Maze Bank, Paleto) con atenuación por distancia y por oclusión (raycast); túneles e interiores con tabla de volúmenes conocidos del mapa.
- `DopplerModel`: ±0.5 % de desplazamiento según velocidad relativa, desactivable.
- Procesado por bloques de 10 ms a 24 kHz; CPU objetivo < 0.8 ms por bloque; sin allocations.

**Entregables.** `RfChannelProcessor.cs`, `SignalPropagationModel.cs`, `DopplerModel.cs`, `TunnelZones.cs`, perfil DSP v4.0 en `tools/audio/` para re-render del banco.

**Audio.** 0 clips nuevos; re-render de los 437 con el perfil v4.0 y verificación `0/0/0/0`.

**Aceptación.**
1. Respuesta espectral medida dentro de tolerancia en 3 puntos (300 Hz, 2 kHz, 3.2 kHz).
2. Microcortes solo por debajo del umbral de señal; 0 en superficie con señal alta.
3. CPU < 0.8 ms por bloque en 10 000 bloques; 0 allocations medidas con contador.
4. 0 artefactos de aliasing en barrido de 20 Hz–8 kHz.
5. En partida: misma línea escuchada en superficie, túnel y autopista, con diferencias audibles y sin clics.

**Límites honestos.** No se simula propagación electromagnética real ni modulación P25 verdadera; es un modelo perceptual calibrado a oído y a espectro. El Doppler es sutil por diseño.

**Riesgos.** Coste de CPU en equipos modestos (perfil «ligero» en INI); doble procesado si el WAV ya viene procesado (el banco se regenera con perfil neutro).

**Estimación.** 34–46 h.

---

### `v0.9.0` — Endurecimiento de producción (4 h de soak, cero fugas, watchdog)

**Objetivo.** Que una sesión de cuatro horas con persecuciones, incendios y radio continua **no pierda audio, no crezca en memoria y no deje unidades huérfanas**.

**Lo que se oye y se ve.** Nada nuevo: se eliminan fallos. Si el dispositivo de audio se desconecta, la radio vuelve sola en < 3 s y lo registra.

**Mecánica y APIs.**
- `ArrayPool<float>` y `StringBuilder` reutilizados en rutas críticas; formateo invariante de cultura; sin LINQ por tick.
- `HealthWatchdog`: escucha `PlaybackStopped`, detecta excepción o `DeviceNumber` inválido, reinicia el grafo una vez y degrada a silencio controlado si falla dos veces.
- Limpieza garantizada de unidades, conductores, blips y handlers en `OnEndRound`/descarga del plugin.
- Arnés determinista de estrés: 10 000 eventos en 60 s, 4 productores, audio externo intermitente, WAV corruptos.

**Entregables.** `HealthWatchdog.cs`, `AudioBufferPool.cs`, `CleanupRegistry.cs`, `tests/csharp/soak_harness.ps1`, informe `docs/AUDITORIA_SOAK_v0.9.0.md`.

**Aceptación.**
1. 4 h reales: deriva de memoria < 2 MB, handles +0, 0 reconexiones no planificadas, `ActiveCount → 0`.
2. 10 000 eventos: 0 excepciones no controladas, 0 bloqueos del hilo de juego > 1.5 ms.
3. Desconexión de dispositivo simulada: recuperación < 3 s, exactamente un reinicio.
4. Fuga de entidades: 0 vehículos/peds del mod tras cerrar el turno.

**Límites honestos.** No se puede garantizar el comportamiento de terceros (LSPDFR, DynamicDispatch); el watchdog solo protege el audio propio.

**Estimación.** 22–30 h.

---

### `v1.0.0` — Edición LTS «Patrulla Completa» (arquitectura hexagonal, menú F7 y CI)

**Objetivo.** Convertir el mod en una base mantenible y configurable sin editar INI a mano, con instalación y actualización seguras.

**Lo que se oye y se ve.**
- Menú `F7` con todas las opciones (radio, audio, realismo, diagnóstico), cambios en vivo y botón de restauración.
- Página de diagnóstico: clips cargados, última petición de unidad, latencia de audio, versión de DLL.
- Actualización desde el instalador conservando la configuración del usuario.

**Mecánica y APIs.**
- Separación en `TacticaES.Core.dll` (contratos, estado, casos), `TacticaES.Audio.dll` (grafo NAudio y DSP) y `ComunicacionTacticaES.dll` (puente RPH/LSPDFR), con API interna versionada.
- `RageNativeUI` para el menú; persistencia con migración de INI `0.3.x` → esquema v2 sin perder claves.
- CI: build `Release x64`, tests C#, Python, QA y empaquetado firmado por hash; publicación por tag.
- Documentación de instalación/desinstalación y matriz de compatibilidad.

**Audio.** +10 clips de menú/diagnóstico (disponibles, no invasivos).

**Aceptación.**
1. Instalación limpia + actualización desde 0.3.1: 0 claves perdidas, 0 WAV faltantes.
2. Menú: todos los ajustes aplican en vivo salvo los que exigen reinicio (marcados en la UI).
3. Build reproducible en tamaño y contenido; diferencia de hash PE documentada (MVID/timestamp).
4. CI verde en Windows y Linux (parte Python/DSP).

**Límites honestos.** Sigue siendo GTA V Legacy; no habrá versión Enhanced hasta que LSPDFR la soporte. La UI no sustituye al INI para automatización.

**Estimación.** 36–48 h.

---

### `v1.1.0` — PTT único e IPC multi-plugin

**Objetivo.** Una sola tecla para hablar por radio, sin pelearse con GrammarPolice, DynamicDispatch o Partners, y sin que dos plugins hablen a la vez.

**Lo que se oye y se ve.** Al pulsar la tecla, un solo plugin toma el canal; los demás esperan. Al soltar, el siguiente puede entrar. Sin solapamientos ni ecos.

**Mecánica y APIs.**
- `UnifiedPttArbiter`: detecta plugins presentes, negocia prioridad, enclavamiento half-duplex real y cesión en < 120 ms.
- Puente IPC por `NamedPipe` con cabecera versionada + JSON; watchdog de proceso y reconexión.
- Modo degradado si un plugin no expone API: se respeta su ventana de audio por detección de actividad.

**Entregables.** `UnifiedPttArbiter.cs`, `IpcBridge.cs`, `PluginPresence.cs`, +15 clips de handoff («canal libre», «recibido, adelante»).

**Aceptación.** 0 solapamientos en 500 pulsaciones con 3 plugins; cesión medida < 120 ms; reconexión tras matar el proceso auxiliar.

**Límites honestos.** Depende de las APIs de terceros; si un plugin cambia, el árbitro cae a modo conservador.

**Estimación.** 24–32 h.

---

### `v1.2.0` — Motor TTS offline (`TacticaVoiceDaemon`: ONNX + gramática procedural)

**Objetivo.** Que la radio pueda decir **frases nuevas** (nombres de calles raras, combinaciones no previstas) sin sonar a robot y sin conexión a internet.

**Lo que se oye y se ve.** Frases dinámicas generadas en < 220 ms con la misma textura P25; el banco WAV sigue usándose para todo lo frecuente, así que no hay regresión de latencia.

**Mecánica y APIs.**
- Proceso separado `TacticaVoiceDaemon` con ONNX Runtime y Piper/Kokoro en español (castellano y neutro), comunicado con el plugin por `NamedPipe`.
- `ProceduralRadioGrammar`: plantillas con huecos (unidad, calle, código, hora) y validación de cada hueco antes de sintetizar.
- Fallback en cascada: caché WAV → TTS → plantilla fija → silencio, con corte a 50 ms.
- Caché SHA-256 de frases generadas para no repetir síntesis; arranque bajo demanda y cierre al descargar el plugin.
- El audio sintetizado pasa por el mismo `RfChannelProcessor` y por `AudioQueueManager` antes de sonar.

**Entregables.** `TacticaVoiceDaemon/` (proyecto aparte), `VoiceDaemonClient.cs`, `ProceduralRadioGrammar.cs`, `SynthesisCache.cs`, INI `[Voz]` (`TtsActivo`, `VozEspanol`, `TimeoutMs`).

**Audio.** 0 clips fijos nuevos; generación bajo demanda con el banco WAV mandando en lo frecuente.

**Aceptación.**
1. TTFB < 220 ms (p95) en la CPU de referencia con 200 frases distintas.
2. 0 frases con texto crudo en pantalla ni en el log.
3. Demonio ausente o caído: el plugin sigue hablando con el banco WAV y registra el fallo una sola vez.
4. 0 solapamientos con el banco WAV (la caché se consulta antes de sintetizar).
5. Licencias de voces y modelos en `THIRD_PARTY_NOTICES`, descargadas aparte.

**Límites honestos.** La naturalidad no iguala a un actor de doblaje. Los modelos pesan cientos de MB y no se distribuyen con el mod.

**Riesgos.** Latencia en equipos modestos (frases cortas y caché); proceso huérfano al cerrar el juego (handshake de vida y cierre forzado).

**Estimación.** 32–44 h.

---

### `v1.3.0` — Comprensión de voz opcional (ASR) y demonio endurecido

**Objetivo.** Que el jugador pueda **dictar por micrófono** una matrícula o una calle y que la radio lo entienda sin conexión, con el mismo demonio que ya sintetiza voz.

**Lo que se oye y se ve.** El jugador dice «matrícula Alfa-Bravo-Charlie 4-2-1» y la radio la repite tal cual; si la confianza no alcanza el umbral, pide repetir en lugar de adivinar.

**Mecánica y APIs.**
- `faster-whisper` pequeño (o Vosk) embebido en el demonio para ASR en español; captura por `WaveInEvent` a 16 kHz mono.
- Gramática restringida: solo matrículas, calles del mapa, códigos 10-x y palabras clave del mod, con puntuación de confianza y umbral configurable.
- `VoiceIntentParser`: transcripción → intención (`LeerMatricula`, `ConsultarCalle`, `PedirRefuerzo`) validada contra el mundo antes de actuar.
- Endurecimiento del demonio: handshake de vida cada 5 s, un solo reinicio, cola acotada y cero bloqueo del hilo de juego.

**Entregables.** `AsrEngine.cs`, `VoiceIntentParser.cs`, `MicCapture.cs`, ampliación de `TacticaVoiceDaemon`, INI `[Voz]` (`AsrActivo`, `UmbralConfianza`, `TeclaPTT`).

**Audio.** 0 clips fijos nuevos; las respuestas usan TTS y banco existente.

**Aceptación.**
1. 100 dictados de matrícula: ≥ 95 % correctos con voz clara; 0 acciones por debajo del umbral.
2. 0 ticks de juego > 1,5 ms mientras el ASR procesa.
3. Demonio caído: recuperación < 3 s con exactamente un reinicio.
4. 0 acciones no confirmadas por el mundo (matrícula inexistente o calle fuera del mapa).

**Límites honestos.** Con acento fuerte o sirena de fondo el ASR falla; por eso es opcional y con confirmación. No hay conversación libre: se reconocen intenciones de una lista cerrada.

**Riesgos.** Falsos positivos (umbral alto y confirmación por radio); consumo de CPU (hilo propio con prioridad baja).

**Estimación.** 20–28 h.

---

### `v1.4.0` — Psicología de sospechosos y testigos (`PedMindState`)

**Objetivo.** Que el interrogatorio y las respuestas cambien según **cómo está** el NPC, y que el mod detecte contradicciones con lo que lleva encima.

**Lo que se oye y se ve.** Un sospechoso nervioso titubea y se contradice; uno hostil no coopera; si lleva contrabando y lo niega, la radio lo señala. El testigo intoxicado da detalles inconsistentes.

**Mecánica y APIs.**
- Vector persistente por ped: cooperación, nerviosismo, intoxicación, hostilidad y solidez de coartada (0–100), con decaimiento temporal y actualización por eventos (detención, arma, registro, golpes).
- Detección de contradicción: inventario real (`Ped.Inventory`) frente a declaración; registro con `CaseLedger`.
- 50 escenarios de prueba con resultados esperados; ~120 clips de interrogatorio.

**Aceptación.** 50 escenarios: 0 contradicciones inventadas sin objeto real; 0 cooperación alta con rehén presente; coherencia tras reinicio.

**Límites honestos.** No hay comprensión de lenguaje natural real; la «psicología» es un modelo de estado con reglas, no IA cognitiva.

**Estimación.** 30–40 h.

---

### `v1.5.0` — Radio multicanal P25 y persistencia de carrera (`SQLite`)

**Objetivo.** Que la radio tenga **canales** como una radio real: despacho, táctica, EMS y mando, con prioridad, y que la carrera del jugador se recuerde entre sesiones.

**Lo que se oye y se ve.** Cambio de canal audible, escucha de fondo del canal de despacho mientras se trabaja en el táctico, y un resumen de turno al terminar (detenciones, casos, distancia).

**Mecánica y APIs.**
- `ScanListManager`: 4 canales con *priority scan*, dwell de 1.5 s, canal ocupado y cola por prioridad.
- `CareerState.db` (SQLite x64): turnos, detenciones, casos, incautaciones, mapa térmico por zona; migraciones versionadas y escritura en hilo dedicado.
- Si el proveedor SQLite nativo falla, se degrada a JSON y se registra (nunca se pierde el turno).

**Aceptación.** 0 corrupciones en 200 escrituras concurrentes; prioridad respetada en 1 000 eventos; migración desde cero y desde v1.4.0.

**Límites honestos.** Dependencia nativa x64 (riesgo de despliegue); no hay sincronización entre PCs ni nube.

**Estimación.** 34–46 h.

---

### `v1.6.0` — Operaciones conjuntas multi-patrulla

**Objetivo.** Que varias unidades trabajen un mismo incidente con mando, perímetro y relevo, y que se note en la radio.

**Mecánica y APIs.** `JointSceneCoordinator` con entrega formal de mando, asignación de perímetros (K-9, SWAT), escolta de convoyes a Bolingbroke, relevo de unidades y verificación de que cada rol tiene unidad real; integración con `AmbientAICallouts` cuando esté disponible, con fallback propio.

**Audio.** +45 clips (mando, perímetro, relevo, convoy).

**Aceptación.** 5 incidentes conjuntos con 0 roles asignados a unidades inexistentes; handoff de mando en < 2 s; sin bucles de relevo.

**Límites honestos.** AAIC sigue fallando en su propia asignación; el mod no puede arreglar su núcleo, solo no depender de él.

**Estimación.** 28–38 h.

---

### `v1.7.0` — Audio espacial binaural, tablet CAD y agencias especializadas

**Objetivo.** Que la radio suene **desde donde está**: tablero del coche, puerta abierta o hombro izquierdo; y que el jugador tenga un CAD legible.

**Mecánica y APIs.** `SpatialRadioEngine` con ITD/ILD y sombra de alta frecuencia (HRTF simplificada), según contexto (en vehículo, a pie, ventanilla); `Tablet CAD` en DirectX con lista de casos, unidades y últimas transmisiones (< 0.5 ms/frame); agencias Costera (`predator`), Guardabosques (`pranger`) y NOOSE táctico.

**Audio.** +80 clips de las tres agencias.

**Aceptación.** Posición percibida correcta en prueba A/B con 3 contextos; tablet a 60 fps sin impacto medible; 0 agencias anunciadas sin unidad real.

**Límites honestos.** No es HRTF medida individual; es un modelo perceptual. La tablet es informativa, no un CAD conectado.

**Estimación.** 44–60 h.

---

### `v1.8.0` — Carga de ciudad (`CityDispatchDirector`: horas, zonas y clima)

**Objetivo.** Que la ciudad **parezca tener actividad propia**: más tráfico de radio en hora punta, menos de noche y tipos de incidente distintos según barrio y clima.

**Lo que se oye y se ve.** Carreras nocturnas en La Mesa, disturbios al cierre en Vinewood, colisiones con lluvia en las autopistas; el canal se siente vivo sin pisar las emergencias reales.

**Mecánica y APIs.** `CityDispatchDirector`: curvas de actividad por franja horaria, zona y clima con semillas y pesos configurables; generador de incidentes sobre una tabla de zonas reales del juego; prioridad absoluta para persecución y `10-33`; reloj y clima inyectables para poder simular.

**Entregables.** `CityDispatchDirector.cs`, `ActivityCurves.cs`, INI `[Director]` (`Actividad`, `Semilla`, `MaxIncidentesAmbientales`).

**Audio.** +25 clips de tráfico de fondo por franja.

**Aceptación.**
1. Simulación de ≥ 100 días de juego: curva equilibrada, nunca más de 2 mensajes consecutivos no urgentes.
2. 0 incidentes generados fuera de zonas reales.
3. Determinismo con semilla; sin crecimiento de memoria.
4. Las emergencias reales siempre tienen prioridad sobre el tráfico ambiental.

**Límites honestos.** No simula toda la ciudad, solo la capa de radio y despacho, y no inventa delitos que el juego no permita.

**Riesgos.** Sobrecarga de audio ambiental (límite y cooldown); incoherencia con `AmbientAICallouts` (se ignoran sus incidentes si el mod no los conoce).

**Estimación.** 18–24 h.

---

### `v1.9.0` — Congestión de canal y coherencia del director

**Objetivo.** Que el canal se comporte como uno real cuando hay mucho tráfico: **colas de espera, prioridad y silencio cuando toca**.

**Lo que se oye y se ve.** «Unidad 7, espere»; dos transmisiones no se pisan; en un incidente grande el canal se satura y se recupera solo, y si el rendimiento cae el director se apaga.

**Mecánica y APIs.** Regulador de congestión con cola por canal, prioridad y dwell máximo; `CoherenceChecker` que contrasta cada mensaje con los incidentes activos; apagado automático del director si el rendimiento baja del umbral; métricas de carga de canal en el informe.

**Entregables.** `ChannelCongestionRegulator.cs`, `CoherenceChecker.cs`, ampliación de `ScanListManager`/árbitro y de `MetricsReporter`, informe `docs/AUDITORIA_DIRECTOR_v1.9.0.md`.

**Audio.** +15 clips de colas de espera («espere», «canal ocupado»).

**Aceptación.**
1. Carga de canal dentro de ±15 % del objetivo en 24 h simuladas.
2. 0 mensajes incoherentes con los incidentes activos.
3. CPU < 0,3 ms por tick.
4. Apagado automático verificado forzando el umbral de rendimiento.

**Límites honestos.** La cola es perceptual: no simula un repetidor real ni prioridad de usuario.

**Riesgos.** Colas que crecen sin límite (tope y descarte por antigüedad); silencios incómodos (dwell máximo).

**Estimación.** 14–20 h.

---

### `v2.0.0` — Suite autónoma «Los Santos en Español 2.0» (SDK y `Auto-Localizer Watchdog`)

**Objetivo.** Que el mod **se mantenga solo** ante callouts nuevos y que terceros puedan extenderlo sin recompilar.

**Mecánica y APIs.** `Auto-Localizer Watchdog` vigila `plugins\LSPDFR\`, detecta XML/voces en inglés, traduce con glosario, renderiza voz y valida `0/0/0/0`; SDK declarativo JSON/YAML (eventos, frases, condiciones) con validación de esquema; addon `.awc` opcional, reversible e independiente del núcleo.

**Aceptación.** 10 callouts nuevos localizados sin tocar C#; 0 modificaciones al `.rpf` base; desinstalación que deja el juego idéntico (hash de archivos).

**Límites honestos.** La traducción automática requiere revisión humana para calidad; el watchdog no puede arreglar callouts cuyo código no expone texto.

**Estimación.** 50–70 h.

---

## 7. Hitos de realismo medibles (no marketing)

| Hito | Métrica | Versión |
| :--- | :--- | :--- |
| Ninguna unidad aparece a < 35 m | 0 casos en 100 peticiones | `v0.3.1` ✔ |
| Ninguna unidad aérea a 0 m | 0 `AirUnit a 0 m` en log | `v0.3.1` ✔ |
| Toda afirmación de unidad tiene petición real | 100 % de líneas con traza `Radio-realidad:` | `v0.3.1` ✔ |
| Cualquier matrícula se lee sin errores | 10 000/10 000 | `v0.4.0` |
| Persecución narrada por estado real | 0 rebotes, PIT < 500 ms | `v0.5.0` |
| Expediente sin duplicados | 1 000/1 000 únicos | `v0.6.0` |
| Triaje correcto | 200/200 stubs | `v0.7.0` |
| Audio diferenciado por entorno | 3 contextos audibles | `v0.8.0` |
| 4 h sin fugas | deriva < 2 MB, handles +0 | `v0.9.0` |

---

## 8. Puertas de calidad (obligatorias en cada release)

1. **Compilación:** `build.ps1` con `/warn:4 /warnaserror+`, 0 warnings, C# 5.
2. **Tests C#:** toda funcionalidad nueva con aserciones contra stubs reales (`RphStubs.cs`); nunca menos aserciones que la release anterior.
3. **Tests Python:** DSP, contratos, plantillas, higiene, localización.
4. **QA integral:** `auditoria_integral_final.py` en `PERFECTA` (0 fallos de formato, pico, clipping, DC, silencio).
5. **Doctor:** `tools/doctor.ps1` 0/0.
6. **Fuzz:** al menos 200 000 entradas por función nueva de parseo; 0 fallos.
7. **Soak:** mínimo 60 s sintéticos por release y 4 h en la release `x.9.0`/LTS.
8. **Mutación:** los mutantes nuevos deben morir o justificarse como equivalentes.
9. **Partida:** lista de comprobación manual en GTA V con el `RagePluginHook.log` filtrado por `Radio-realidad:` y por la etiqueta de la versión.
10. **Paquetes:** ZIP reproducible, `SHA256SUMS.txt`, DLL verificada por tamaño y hash, INI compatible hacia atrás.

Si una puerta falla, la versión no se publica: se documenta el fallo y se corrige la causa, nunca se relaja la aserción.

---

## 9. Riesgos transversales y dependencias

| Riesgo | Impacto | Mitigación |
| :--- | :--- | :--- |
| LSPDFR/RPH cambian su API | Rompe el puente | Contratos aislados en una capa; stubs versionados; comprobación en arranque |
| RPH mantiene la DLL anterior hasta reiniciar | El jugador cree que no funciona | Aviso en consola y en el log con la versión cargada |
| `AmbientAICallouts` falla en su asignación | Callouts sin unidades | El mod no depende de él; fallback propio |
| Líneas del scanner nativo fuera de control | Inglés residual | Silenciado selectivo documentado; no se toca el núcleo |
| Voces TTS con licencia restrictiva | No se pueden distribuir | Modelos descargados aparte, licencia en `THIRD_PARTY_NOTICES` |
| Equipos modestos | Caídas de FPS | Perfil ligero en INI, DSP desactivable, límites de CPU medidos |
| GTA V Enhanced | Incompatibilidad | Solo Legacy hasta soporte oficial de LSPDFR |

---

## 10. Definición de «hecho» (DoD) por versión

Una versión está hecha cuando:

- [ ] Todos los entregables existen y están documentados en `ARCHITECTURE.md`.
- [ ] Cada frase nueva tiene consulta de mundo, clip y test.
- [ ] Las 10 puertas de calidad pasan y quedan registradas en `docs/freebuff/PROGRESO.md`.
- [ ] El CHANGELOG describe el cambio en términos de lo que oye el jugador y de lo que se midió.
- [ ] El INI documenta las claves nuevas y su valor por defecto.
- [ ] La DLL está desplegada, con hash y copia de seguridad previa.
- [ ] Los paquetes de release existen con SHA-256.
- [ ] Se ha jugado al menos una sesión de comprobación y se dice **qué no se pudo probar**.
- [ ] Las limitaciones conocidas están escritas, sin adornos.

---

## 11. Estimación acumulada

| Versión | Horas | Acumulado |
| :--- | ---: | ---: |
| `v0.4.0` | 26–34 | 26–34 |
| `v0.5.0` | 30–40 | 56–74 |
| `v0.6.0` | 24–32 | 80–106 |
| `v0.7.0` | 32–44 | 112–150 |
| `v0.8.0` | 34–46 | 146–196 |
| `v0.9.0` | 22–30 | 168–226 |
| `v1.0.0` | 36–48 | 204–274 |
| `v1.1.0` | 24–32 | 228–306 |
| `v1.2.0` | 32–44 | 260–350 |
| `v1.3.0` | 20–28 | 280–378 |
| `v1.4.0` | 30–40 | 310–418 |
| `v1.5.0` | 34–46 | 344–464 |
| `v1.6.0` | 28–38 | 372–502 |
| `v1.7.0` | 44–60 | 416–562 |
| `v1.8.0` | 18–24 | 434–586 |
| `v1.9.0` | 14–20 | 448–606 |
| `v2.0.0` | 50–70 | 498–676 |

Son horas de ingeniería, no de calendario: incluyen diseño, audio, pruebas y auditoría en partida. Publicar antes de cumplir el DoD sería repetir el error que esta hoja de ruta intenta evitar.
