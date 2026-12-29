# Bus de eventos

## Contrato (`IEcoEventBus`)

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

1. **Despacho por tipo exacto**: un handler recibe exactamente el tipo `TEvent` suscrito.
2. **Prioridad**: los valores más altos se ejecutan antes; a igual prioridad, por orden de suscripción.
3. **Síncrono y reentrante**: `Publish` ejecuta en el hilo llamante; los errores de un handler se registran sin detener al resto.
4. **Limpieza automática**: al descargar un recurso, el núcleo limpia todas sus suscripciones del bus.

## Catálogo completo de eventos en `EcoCore.API.Events`

### Ciclo de vida del núcleo (`CoreEvents.cs`)

| Evento | `EventName` | Datos principales |
|---|---|---|
| `CoreStartedEvent` | `core.started` | `StartedAt` |
| `CoreStoppingEvent` | `core.stopping` | — |
| `ResourceLoadedEvent` | `resource.loaded` | `ResourceName`, `Version`, `AssemblyPath` |
| `ResourceUnloadedEvent` | `resource.unloaded` | `ResourceName` |
| `ResourceDisabledEvent` | `resource.disabled` | `ResourceName`, `Reason` |
| `ResourceConfigReloadedEvent` | `resource.configReloaded` | `ResourceName`, `Succeeded`, `Error` |

### Jugador y sistema (`PlayerEvents.cs`, `RealismEvents.cs`)

| Evento | `EventName` | Datos principales |
|---|---|---|
| `PlayerReadyEvent` | `player.ready` | `PlayerName` |
| `PlayerWantedLevelChangedEvent` | `player.wantedLevelChanged` | `PreviousLevel`, `CurrentLevel` |
| `PlayerOnDutyChangedEvent` | `player.dutyChanged` | `OnDuty` |
| `ProfileChangedEvent` | `core.profileChanged` | `ProfileId`, `RegionName`, `Language` |
| `ConsoleCommandEvent` | `core.consoleCommand` | `Command`, `Argument` |

### Callouts, Dispatch y Emergencias (`CalloutEvents.cs`, `DispatchEvents.cs`, `OperationsEvents.cs`)

| Evento | `EventName` | Datos principales |
|---|---|---|
| `CallCreatedEvent` | `dispatch.callCreated` | `CallId`, `Title`, `Description`, `Priority`, `Location` |
| `CallClosedEvent` | `dispatch.callClosed` | `CallId`, `Outcome`, `ClosedBy` |
| `CalloutStartedEvent` | `callout.started` | `CalloutName`, `CalloutType`, `Agency`, `Zone`, `Location` |
| `CalloutCompletedEvent` | `callout.completed` | `CalloutName`, `CalloutType`, `Agency`, `Zone`, `Duration`, `Result` |
| `DispatchRecordCreatedEvent` | `dispatch.recordCreated` | `RecordId`, `RecordType`, `Status`, `Title`, `Agency`, `Zone`, `Result`, `DurationSeconds` |
| `NotificationEvent` | `notification` | `Title`, `Message`, `Level` |
| `EmergencyServiceRequestedEvent` | `operations.serviceRequested` | `Service`, `Reason`, `Position`, `MultipleCasualties`, `PedIsDead` |
| `EmergencyServiceCancelledEvent` | `operations.serviceCancelled` | `IncidentId`, `Reason` |
| `EmergencyDispatchEvent` | `operations.dispatch` | `IncidentId`, `Service`, `State`, `Detail`, `Position`, `DistanceMeters`, `PedIsDead` |
| `EmergencyDialogueEvent` | `operations.dialogue` | `DialogueId`, `IncidentId`, `PedIsDead` |
| `EmergencyRadioEvent` | `operations.radio` | `Service`, `Action`, `IncidentId`, `Panic`, `Position`, `PedIsDead`, `MultipleCasualties` |

### RMS, Tráfico, Justicia, SOP, Forense y Escena (`RealismEvents.cs`)

| Evento | `EventName` | Datos principales |
|---|---|---|
| `IdentityQueriedEvent` | `records.identityQueried` | `Identifier`, `FullName`, `FoundInRecords`, `PriorCount` |
| `PlateQueriedEvent` | `records.plateQueried` | `Plate`, `OwnerIdentifier`, `Model`, `Status`, `FoundInRecords`, `VehicleType`, `Color` |
| `WarrantIssuedEvent` | `records.warrantIssued` | `Identifier`, `SubjectName`, `Charge`, `Agency`, `CaseNumber` |
| `BoloCreatedEvent` | `records.boloCreated` | `Kind`, `Subject`, `Plate`, `Description`, `Agency`, `Zone`, `Priority` |
| `BoloClearedEvent` | `records.boloCleared` | `BoloId`, `Reason` |
| `UnitStatusChangedEvent` | `radio.unitStatusChanged` | `UnitId`, `Status`, `StatusCode`, `PreviousStatus` |
| `AlprAlertEvent` | `traffic.alprAlert` | `Plate`, `AlertType`, `Detail`, `OwnerIdentifier`, `Model` |
| `RadarSpeedLockedEvent` | `traffic.radarSpeedLocked` | `Plate`, `Model`, `Speed`, `Limit`, `SpeedUnit`, `Excess`, `Front` |
| `SobrietyTestCompletedEvent` | `traffic.sobrietyTestCompleted` | `TestType`, `Value`, `Unit`, `Passed`, `Subject` |
| `TrafficStopStartedEvent` | `traffic.stopStarted` | `Plate`, `Location`, `Officer`, `VehicleType`, `Color` |
| `TrafficStopEndedEvent` | `traffic.stopEnded` | `Plate`, `Outcome`, `DurationSeconds` |
| `UseOfForceEvent` | `sop.useOfForce` | `Officer`, `Subject`, `ForceType`, `Reason`, `Location`, `CaseNumber` |
| `RightsReadEvent` | `sop.rightsRead` | `Officer`, `Subject`, `RightsType`, `CaseNumber` |
| `ProcedureViolationEvent` | `sop.procedureViolation` | `Procedure`, `Severity`, `Details`, `Officer`, `CaseNumber` |
| `BodycamStateChangedEvent` | `cam.bodycamStateChanged` | `CameraId`, `Active`, `Reason`, `Officer` |
| `EvidenceCollectedEvent` | `evidence.collected` | `EvidenceId`, `EvidenceType`, `CaseNumber`, `Location`, `Officer`, `FieldTestPositive` |
| `EvidenceLabCompletedEvent` | `evidence.labCompleted` | `JobId`, `EvidenceId`, `TestType`, `Result`, `Summary` |
| `VerdictIssuedEvent` | `justice.verdictIssued` | `CaseNumber`, `Defendant`, `Verdict`, `Fine`, `Points`, `JailSeconds`, `Bail`, `LegalBasis`, `LicenseAction` |
| `SceneCreatedEvent` | `scene.created` | `SceneId`, `SceneType`, `Location`, `Agency`, `Zone` |
| `SceneSecuredEvent` | `scene.secured` | `SceneId`, `Notes` |
| `SceneClearedEvent` | `scene.cleared` | `SceneId`, `Outcome` |

### Multas A4, Contratos, Comisarías y Captura en Vivo (`RealismEvents.cs`)

| Evento | `EventName` | Datos principales |
|---|---|---|
| `LiveSubjectIdentifiedEvent` | `live.subjectIdentified` | `Snapshot` (`EcoLiveSubjectSnapshot`), `SourcePlugin` |
| `CitationIssuedEvent` | `citations.issued` | `CitationNumber`, `OffenderName`, `OffenderDni`, `VehiclePlate`, `LegalCode`, `ReasonSummary`, `AmountEur`, `PointsDeducted`, `DgtPointsRemaining`, `LocationStreet`, `OfficerBadge`, `OfficerName`, `DocumentPath` |
| `PoliceCaseUpdatedEvent` | `citations.caseUpdated` | `CaseNumber`, `ContractType`, `Status`, `Summary`, `OfficerBadge` |
| `StationInteractionEvent` | `stations.interaction` | `StationId`, `Agency`, `Zone`, `PointType`, `StationName` |
| `StationCustodyBookedEvent` | `stations.custodyBooked` | `StationId`, `CaseNumber` |
| `StationWorkEvent` | `stations.work` | `StationId`, `Department`, `Action`, `Summary`, `OfficerBadge` (`act_citizen`, `lab_report`, `shift_trn`, `armory_*`, `workshop_*`) |
