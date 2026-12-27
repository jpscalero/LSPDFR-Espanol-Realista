# Controles, comandos y flujo de juego

## Teclas configurables

Todas las teclas viven en el `config.json` de su recurso (o en `EcoSystem\DevTools\config.json` para el panel). El valor `"None"` desactiva la tecla. Se muestrean F1–F12 una vez por frame en `LspdfrBridgeImpl.PollKeys()` y cada recurso consume la suya con `IsKeyPressed`.

| Tecla por defecto | Archivo | Clave | Acción |
|---|---|---|---|
| `F7` | `EcoSystem\Resources\EcoRadio\config.json` | `toggleKey` | Cicla el estado de unidad (10-code). |
| `F8` | `EcoSystem\Resources\EcoTraffic\config.json` | `toggleKey` | Activa/desactiva radar + overlay HUD. |
| `F9` | `EcoSystem\DevTools\config.json` | `panelKey` | Abre/cierra el panel EcoDevTools. |
| `F10` | `EcoSystem\Resources\EcoCam\config.json` | `toggleKey` | Bodycam manual on/off. |
| `F11` | `EcoSystem\Resources\EcoCareer\config.json`, `EcoScene\config.json`, `EcoEvidence\config.json` | `quickKey` | Menú rápido: estado de carrera/flota, escena actual y evidencia/lab. |

No se asignan `E`, `B`, `Y`, `N`, `F`, `J`, `G`, `M` ni `T`.

Ejemplo para desactivar una tecla:

```json
{ "toggleKey": "None" }
```

## Comandos de consola RPH

Se escriben en la consola de RAGE Plugin Hook (sin `/`). `EcoDevTools` también acepta `eco_diag`, `eco_reload <Recurso>` y `eco_panel`.

### Núcleo

| Comando | Resultado |
|---|---|
| `eco diag` / `eco` | Diagnóstico: recursos, suscripciones, memoria, ranking `OnTick` y `OverBudgetCount`. |
| `eco reload <Recurso>` | Recarga en caliente un recurso (descarga, recarga `config.json` y `OnLoad`). |
| `eco panel` | Abre/cierra el panel RAGENativeUI. |
| `eco help` | Lista de subcomandos. |

### Fase 1 — Realismo

| Comando | Resultado |
|---|---|
| `eco status <estado\|código>` | Cambia estado de unidad. Acepta `OffDuty`, `OnDuty`, `Available`, `Busy`, `EnRoute`, `OnScene`, `Code4`, `Panic`, etiquetas (`disponible`, `en ruta`, `ocupado`, `code4`...) y códigos (`10-8`, `10-97`, `10-4`, `10-99`...). |
| `eco plate <matrícula>` | Consulta/genera vehículo y propietario deterministas en `rms_vehicles`; publica `PlateQueriedEvent`. |
| `eco id <documento>` | Consulta/genera ciudadano en `rms_citizens`; publica `IdentityQueriedEvent`. |
| `eco radar` | Enciende/apaga radar y overlay. |
| `eco alpr` | Muestra estado/intervalo/cooldown del ALPR. |
| `eco bac <valor> [sujeto]` | Alcoholemia (`%` en `us_sa`, `mg/L` en `es`); publica `SobrietyTestCompletedEvent`. |
| `eco fst <pass\|fail>` | Prueba de campo (FST). |
| `eco drugtest <positive\|negative>` | Narcotest. |

### Fase 2 — MDT, justicia y SOP

| Comando / endpoint | Resultado |
|---|---|
| `eco booking <documento> <código penal>` | Crea caso pendiente, charges y booking; el veredicto se calcula en segundo plano tras `verdictDelaySeconds`. |
| `eco case <número>` | Consulta un caso de justicia. |
| `eco audit` | (Enrutado al bus) muestra estado de auditoría SOP si el recurso está cargado. |
| `eco rights` | (Enrutado al bus) lectura de derechos. |
| `eco mdt` | (Enrutado al bus) estado del MDT. |
| **Web** `http://127.0.0.1:8787` | Interfaz completa: Dashboard, Ciudadanos, Vehículos, Llamadas/Callouts, Código penal, Informes, Evidencia, Casos, Bodycam y Eventos. |

API REST de `EcoMDT.Web`:

- `GET /api/status`, `/api/citizens?q=`, `/api/vehicles?plate=`, `/api/calls`, `/api/callouts`, `/api/penal-code`, `/api/reports`, `/api/evidence`, `/api/cases`, `/api/bodycam`, `/api/events/stream?since=N`.
- `POST /api/reports` (`title`, `body`, `author`), `/api/unit/status` (`status`), `/api/bolos` (`kind`, `subject`, `plate`, `description`, `agency`, `zone`, `priority`), `/api/warrants` (`identifier`, `subjectName`, `charge`, `agency`), `/api/evidence/collect` (`evidenceType`, `caseNumber`, `location`).
- Autenticación opcional: `authToken` en `EcoMDT.Web/config.json`; envía `X-Eco-Token: <token>` o `?token=<token>`. Con `lanMode=true` el token es obligatorio.

### Fase 3 — Forense, bodycam e IA

| Comando | Resultado |
|---|---|
| `eco evidence collect <tipo> <caso> [ubicación]` | Recoge evidencia; tipos: `shell_casing`, `blood_dna`, `gsr_swab`, `narcotics`, `weapon`, `document`, `photo`. Añade cadena de custodia y, si aplica, trabajo de laboratorio. |
| `eco evidence types` | Lista tipos disponibles. |
| `eco lab` | Lista trabajos de laboratorio. |
| `eco cam` | (Enrutado) estado de bodycam; `F10` activa/apaga. |
| `eco voice <orden>` | Orden de despacho ES/EN: `estado 10-8`, `en ruta`, `consulta matrícula ABC123`, `necesito refuerzos`, `código 4`, `officer down`. |
| `eco interrogate <documento> <pregunta>` | Interrogatorio multi-turno (4 fases). |

### Fase 4 — Carrera, escena y callouts

| Comando | Resultado |
|---|---|
| `eco career start` / `end` / `status` / `rest` | Inicia/cierra turno (con briefing de BOLOs, órdenes y flota), muestra estado, reinicia fatiga. |
| `eco career award <puntos> [motivo]` | Concede puntos; puede provocar ascenso (`Cadete → Agente → Oficial 1ª → Detective → Sargento → Teniente`). |
| `eco fleet fuel\|damage <0-100>` / `weapon <nombre>` / `ammo <n>` | Actualiza el estado persistente del vehículo/armamento. |
| `eco scene create <tipo> [zona/ubicación]` | Crea escena; resuelve zona y agencia según el perfil. |
| `eco scene secure [notas]` | Asegura la escena (coloca props por defecto). |
| `eco scene prop <tape\|cone\|flare> <on\|off>` | Coloca/retira props lógicos. |
| `eco scene backup <police\|ems\|fire\|tow\|forensics>` | Solicita refuerzo vía `LspdfrBridge.RequestBackup`. |
| `eco scene clear [resultado]` | Cierra la escena. |
| `eco scene status` | Muestra la escena más reciente. |
| `eco callout` | Lista los 4 callouts y si se registraron en LSPDFR. |

## Flujo de juego recomendado

1. Ponte en servicio en LSPDFR (`10-41`/`OnDuty`).
2. `eco career start` para recibir el briefing del turno.
3. Patrulla: `EcoRadio` (`F7`) y `EcoTraffic` (`F8`) funcionan en segundo plano; el ALPR avisa de matrículas robadas, BOLOs u órdenes activas.
4. Acepta callouts de `EcoCalloutsPack` (BOLO Vehicle, Domestic Disturbance, Suspected DUI, Crime Scene); al aceptar se publica `CalloutStartedEvent` y Radio pasa a `10-97`.
5. En una parada: `eco bac`, `eco fst`, `eco drugtest`; si procede, `eco booking <doc> <código>`.
6. Recoge evidencia: `eco evidence collect shell_casing CASE-1 Calle Mayor`; abre la bodycam con `F10` o deja que se active por sirena/desenfunde/10-99.
7. Usa `http://127.0.0.1:8787` en el segundo monitor/tablet para consultar ciudadanos, vehículos, casos, evidencia, bodycam e informes.
8. Cierra el turno con `eco career end` y revisa `EcoSystem\logs\*.log` y `ecocore.db`.
