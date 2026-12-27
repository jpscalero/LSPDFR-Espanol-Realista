# Bus de eventos

## Contrato

```csharp
public interface IEcoEventBus
{
    void Publish<TEvent>(TEvent evt) where TEvent : IEcoEvent;
    IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : IEcoEvent;
    IDisposable Subscribe<TEvent>(Action<TEvent> handler, int priority) where TEvent : IEcoEvent;
    int CountSubscribers<TEvent>() where TEvent : IEcoEvent;
}
```

Reglas:

1. **Despacho por tipo exacto**: un handler suscrito a `CallCreatedEvent` solo recibe `CallCreatedEvent` (no eventos derivados ni la interfaz `IEcoEvent`).
2. **Prioridad**: los handlers con prioridad mayor se ejecutan primero; con la misma prioridad, en orden de suscripción.
3. **Síncrono y reentrante**: `Publish` ejecuta los handlers en el hilo que publica; un handler puede publicar otro evento.
4. **Aislamiento**: si un handler lanza una excepción, se registra en el log y se continúa con los demás.
5. **Source**: cada recurso recibe un `IEcoCore` con alcance cuyo bus rellena `Source` con `ResourceName` cuando el evento no trae un valor propio.
6. **Limpieza**: al descargar o desactivar un recurso, el núcleo elimina todas las suscripciones hechas con su `core.Events`. El `IDisposable` devuelto por `Subscribe` permite darse de baja antes.
7. Publicar o suscribirse a través del contexto de un recurso ya descargado lanza `ObjectDisposedException`.

Ejemplo:

```csharp
public void OnLoad(IEcoCore core)
{
    core.Events.Subscribe<CallCreatedEvent>(OnCallCreated, priority: 10);
    core.Events.Subscribe<CallClosedEvent>(OnCallClosed);
}

private void OnCallClosed(CallClosedEvent evt)
{
    // evt.Source indica el recurso que lo publicó
    core.Log.Info("Llamada " + evt.CallId + " cerrada por " + evt.ClosedBy);
}
```

## Eventos incluidos en `EcoCore.API.Events`

Todos derivan de `EcoEventBase` (propiedades `EventName`, `Timestamp`, `Source`).

### Ciclo de vida del núcleo

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `CoreStartedEvent` | `core.started` | `StartedAt` | `EcoKernel` tras cargar todos los recursos. |
| `CoreStoppingEvent` | `core.stopping` | — | `EcoKernel` antes de descargar los recursos. |
| `ResourceLoadedEvent` | `resource.loaded` | `ResourceName`, `Version`, `AssemblyPath` | `ResourceManager` tras un `OnLoad` correcto. |
| `ResourceUnloadedEvent` | `resource.unloaded` | `ResourceName` | `ResourceManager` al descargar en el apagado. |
| `ResourceDisabledEvent` | `resource.disabled` | `ResourceName`, `Reason` | `ResourceManager` al desactivar un recurso por errores repetidos. |
| `ResourceConfigReloadedEvent` | `resource.configReloaded` | `ResourceName`, `Succeeded`, `Error` | `EcoKernel` tras cada intento de recarga de `config.json`. |

### Jugador (host)

| Evento | `EventName` | Datos | Cuándo |
|---|---|---|---|
| `PlayerReadyEvent` | `player.ready` | `PlayerName` | Primera vez que hay un personaje vivo y el juego no está cargando. |
| `PlayerWantedLevelChangedEvent` | `player.wantedLevelChanged` | `PreviousLevel`, `CurrentLevel` | Cambia `Game.LocalPlayer.WantedLevel`. |
| `PlayerOnDutyChangedEvent` | `player.dutyChanged` | `OnDuty` | Evento `Functions.OnOnDutyStateChanged` de LSPDFR. |

### Dominio de ejemplo: llamadas

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `CallCreatedEvent` | `dispatch.callCreated` | `CallId`, `Title`, `Description`, `Priority`, `Location` | `Dispatch` al crear una llamada (cualquier recurso puede publicarlo). |
| `CallClosedEvent` | `dispatch.callClosed` | `CallId`, `Outcome`, `ClosedBy` | `Dispatch` al resolver/cancelar una llamada, o cualquier recurso para cerrar una llamada existente. |

### Configuración, perfiles y consola

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `ResourceConfigReloadedEvent` | `resource.configReloaded` | `ResourceName`, `Succeeded`, `Error` | `EcoKernel` (también con `Succeeded=false` si falla el `ConfigSchema`). |
| `ProfileChangedEvent` | `core.profileChanged` | `ProfileId`, `RegionName`, `Language` | `ProfileService` al cambiar el perfil regional en caliente. |
| `ConsoleCommandEvent` | `core.consoleCommand` | `Command`, `Argument` | `EcoDevTools` (o cualquier recurso) para subcomandos como `status`, `plate`, `id`, `booking`, `evidence`, `voice`, `career`, `scene`... |

### Fase 1 — Realismo (`EcoRecords`, `EcoRadio`, `EcoTraffic`)

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `IdentityQueriedEvent` | `records.identityQueried` | `Identifier`, `FullName`, `FoundInRecords`, `PriorCount` | `EcoRecords` |
| `PlateQueriedEvent` | `records.plateQueried` | `Plate`, `OwnerIdentifier`, `Model`, `Status`, `FoundInRecords` | `EcoRecords` |
| `WarrantIssuedEvent` | `records.warrantIssued` | `Identifier`, `SubjectName`, `Charge`, `Agency`, `CaseNumber` | `EcoMDT.Web`, `EcoJustice` o cualquier recurso; `EcoRecords` lo persiste |
| `BoloCreatedEvent` | `records.boloCreated` | `Kind`, `Subject`, `Plate`, `Description`, `Agency`, `Zone`, `Priority` | `EcoMDT.Web` o cualquier recurso; `EcoRecords` lo persiste |
| `BoloClearedEvent` | `records.boloCleared` | `BoloId`, `Reason` | Cualquier recurso; `EcoRecords` lo cierra |
| `UnitStatusChangedEvent` | `radio.unitStatusChanged` | `UnitId`, `Status`, `StatusCode`, `PreviousStatus` | `EcoRadio`, `EcoMDT.Web` |
| `AlprAlertEvent` | `traffic.alprAlert` | `Plate`, `AlertType` (`stolen`/`warrant`/`bolo`), `Detail`, `OwnerIdentifier`, `Model` | `EcoTraffic` |
| `RadarSpeedLockedEvent` | `traffic.radarSpeedLocked` | `Plate`, `Model`, `Speed`, `Limit`, `SpeedUnit`, `Excess`, `Front` | `EcoTraffic` |
| `SobrietyTestCompletedEvent` | `traffic.sobrietyTestCompleted` | `TestType` (`breath`/`fst`/`drug`), `Value`, `Unit`, `Passed`, `Subject` | `EcoTraffic` |
| `TrafficStopStartedEvent` | `traffic.stopStarted` | `Plate`, `Location`, `Officer` | `EcoTraffic` al iniciar callout DUI/tráfico |
| `TrafficStopEndedEvent` | `traffic.stopEnded` | `Plate`, `Outcome`, `DurationSeconds` | `EcoTraffic` al completar callout DUI/tráfico |

### Fase 2 — SOP y justicia (`EcoSOP`, `EcoJustice`, `EcoCam`)

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `UseOfForceEvent` | `sop.useOfForce` | `Officer`, `Subject`, `ForceType`, `Reason`, `Location`, `CaseNumber` | Cualquier recurso/consola; `EcoSOP` audita |
| `RightsReadEvent` | `sop.rightsRead` | `Officer`, `Subject`, `RightsType`, `CaseNumber` | Cualquier recurso; `EcoSOP` lo registra |
| `ProcedureViolationEvent` | `sop.procedureViolation` | `Procedure` (`miranda`/`art520`/`bodycam`/`probableCause`), `Severity`, `Details`, `Officer`, `CaseNumber` | `EcoSOP`; `EcoJustice` lo escucha |
| `BodycamStateChangedEvent` | `cam.bodycamStateChanged` | `CameraId`, `Active`, `Reason`, `Officer` | `EcoCam` |
| `VerdictIssuedEvent` | `justice.verdictIssued` | `CaseNumber`, `Defendant`, `Verdict` (`guilty`/`annulled`), `Fine`, `Points`, `JailSeconds`, `Bail`, `LegalBasis`, `LicenseAction` | `EcoJustice`; `EcoRecords` lo persiste |

### Fase 3 — Forense (`EcoEvidence`)

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `EvidenceCollectedEvent` | `evidence.collected` | `EvidenceId`, `EvidenceType`, `CaseNumber`, `Location`, `Officer`, `FieldTestPositive` | `EcoEvidence` |
| `EvidenceLabCompletedEvent` | `evidence.labCompleted` | `JobId`, `EvidenceId`, `TestType`, `Result`, `Summary` | `EcoEvidence` al vencer un trabajo de laboratorio |

### Fase 4 — Escena y callouts (`EcoScene`, `EcoCalloutsPack`)

| Evento | `EventName` | Datos | Quién lo publica |
|---|---|---|---|
| `SceneCreatedEvent` | `scene.created` | `SceneId`, `SceneType`, `Location`, `Agency`, `Zone` | `EcoScene` |
| `SceneSecuredEvent` | `scene.secured` | `SceneId`, `Notes` | `EcoScene` |
| `SceneClearedEvent` | `scene.cleared` | `SceneId`, `Outcome` | `EcoScene` |
| `CalloutStartedEvent` | `callout.started` | `CalloutName`, `CalloutType`, `Agency`, `Zone`, `Location` | `EcoCalloutsPack` / `EcoExampleCallout` |
| `CalloutCompletedEvent` | `callout.completed` | `CalloutName`, `CalloutType`, `Agency`, `Zone`, `Duration`, `Result` | `EcoCalloutsPack` / `EcoExampleCallout` |

## Crear eventos propios

Un recurso puede definir sus propios eventos en su ensamblado si solo los usa él, o en un ensamblado compartido si varios recursos deben conocerlos. Lo recomendable es añadirlos a `EcoCore.API.Events` cuando formen parte del contrato común:

```csharp
public sealed class MyCustomEvent : EcoEventBase
{
    public MyCustomEvent(string detail) : base("mimodulo.miEvento")
    {
        Detail = detail;
    }

    public string Detail { get; private set; }
}
```

Convención de nombres: `modulo.cosaQuePasa` en `EventName`; clases en PascalCase terminadas en `Event`; propiedades de solo lectura con constructor que recibe todos los datos.
