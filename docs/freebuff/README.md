# Prompts para Freebuff — LSPDFR Español Realista (`v0.3.0` → `v2.0.0`)

Conjunto de prompts autocontenidos para que un agente de código autónomo (p. ej. Freebuff) continúe el proyecto **una versión cada vez** cuando se agote la cuota de otros asistentes.

## Cómo usarlos

1. Pega **una vez** el [Prompt Maestro](00_PROMPT_MAESTRO.md) (contexto, reglas, protocolo y auditoría).
2. Pega **un único** prompt de versión, en orden. Espera a su informe final y a que cumpla la *Definición de Terminado* antes de pasar al siguiente.
3. El agente mantendrá `docs/freebuff/PROGRESO.md` para poder retomar tras un corte de cuota o contexto.

## Índice

| Versión | Título | Prompt | Duración orientativa |
| :--- | :--- | :--- | :--- |
| `v0.3.0` | Cierre de verificación profunda (auditoría adversarial pendiente) | [01_PROMPT_v0.3.0.md](01_PROMPT_v0.3.0.md) | 60–120 min (solo verificación y corrección) |
| `v0.4.0` | Motor concatenativo PCM Overlap-Add, matrículas NATO, cruces viales y multi-agencia | [02_PROMPT_v0.4.0.md](02_PROMPT_v0.4.0.md) | 75–90 min |
| `v0.5.0` | FSM táctica de persecución (7 estados) y analizador cinemático | [03_PROMPT_v0.5.0.md](03_PROMPT_v0.5.0.md) | 70–85 min |
| `v0.6.0` | SceneRiskClassifier, Felony Stop y cadena de custodia (CaseLedger) | [04_PROMPT_v0.6.0.md](04_PROMPT_v0.6.0.md) | 65–80 min |
| `v0.7.0` | Simulador NIMS/ICS de bomberos y medicina táctica (EMS) | [05_PROMPT_v0.7.0.md](05_PROMPT_v0.7.0.md) | 80–95 min |
| `v0.8.0` | Motor acústico DSP v4.0 en tiempo real (RF P25, túneles y Doppler) | [06_PROMPT_v0.8.0.md](06_PROMPT_v0.8.0.md) | 90–110 min |
| `v0.9.0` | Endurecimiento de producción: soak 4 h, zero-allocation y watchdog | [07_PROMPT_v0.9.0.md](07_PROMPT_v0.9.0.md) | 60–75 min |
| `v1.0.0` | Edición estable LTS «Patrulla Completa» (kernel hexagonal, menú F7, configuración tipada, diagnóstico y release) | [08_PROMPT_v1.0.0.md](08_PROMPT_v1.0.0.md) | 80–110 h (varias sesiones) |
| `v1.1.0` | PTT único inteligente (UnifiedPTT) + bus IPC multi-plugin | [09_PROMPT_v1.1.0.md](09_PROMPT_v1.1.0.md) | 70–90 min |
| `v1.2.0` | Motor TTS offline (TacticaVoiceDaemon: ONNX + gramática procedural) | [10_PROMPT_v1.2.0.md](10_PROMPT_v1.2.0.md) | 70–95 min |
| `v1.3.0` | Comprensión de voz opcional (ASR) y demonio endurecido | [11_PROMPT_v1.3.0.md](11_PROMPT_v1.3.0.md) | 55–75 min |
| `v1.4.0` | Simulador psicológico de sospechosos y testigos (PedMindState) | [12_PROMPT_v1.4.0.md](12_PROMPT_v1.4.0.md) | 80–100 min |
| `v1.5.0` | Radio multicanal P25 (Scan List) y persistencia de turno/carrera (SQLite) | [13_PROMPT_v1.5.0.md](13_PROMPT_v1.5.0.md) | 95–120 min |
| `v1.6.0` | Operaciones conjuntas multi-patrulla y relevo AmbientAICallouts | [14_PROMPT_v1.6.0.md](14_PROMPT_v1.6.0.md) | 70–85 min |
| `v1.7.0` | Audio espacial binaural 3D, Tablet CAD DirectX y multi-agencia especializada | [15_PROMPT_v1.7.0.md](15_PROMPT_v1.7.0.md) | 110–140 min |
| `v1.8.0` | Carga de ciudad (CityDispatchDirector: horas, zonas y clima) | [16_PROMPT_v1.8.0.md](16_PROMPT_v1.8.0.md) | 50–65 min |
| `v1.9.0` | Congestión de canal y coherencia del director | [17_PROMPT_v1.9.0.md](17_PROMPT_v1.9.0.md) | 45–60 min |
| `v2.0.0` | Suite autónoma «Los Santos en Español 2.0» (SDK abierto, Auto-Localizer Watchdog e instalador certificado) | [18_PROMPT_v2.0.0.md](18_PROMPT_v2.0.0.md) | 110–150 h (varias sesiones) |

> Las horas de `v1.0.0` y `v2.0.0` son esfuerzo de ingeniería (diseño, código, audio, pruebas y auditoría en partida), no minutos de una única sesión: se retoman con `PROGRESO.md` hasta cumplir el DoD. El resto de versiones se estiman en minutos de una sesión.

Plan de producto de referencia: [`docs/ROADMAP.md`](../ROADMAP.md).
