namespace EcoCore.API.Events
{
    public sealed class StationCustodyBookedEvent : EcoEventBase
    {
        public StationCustodyBookedEvent(string stationId, string caseNumber) : base("stations.custodyBooked")
        { StationId=stationId; CaseNumber=caseNumber; }
        public string StationId { get; private set; }
        public string CaseNumber { get; private set; }
    }

    public sealed class IdentityQueriedEvent : EcoEventBase
    {
        public IdentityQueriedEvent(string identifier, string fullName, bool foundInRecords, int priorCount) : base("records.identityQueried")
        { Identifier = identifier ?? string.Empty; FullName = fullName ?? string.Empty; FoundInRecords = foundInRecords; PriorCount = priorCount; }
        public string Identifier { get; private set; }
        public string FullName { get; private set; }
        public bool FoundInRecords { get; private set; }
        public int PriorCount { get; private set; }
    }

    public sealed class PlateQueriedEvent : EcoEventBase
    {
        public PlateQueriedEvent(string plate, string ownerIdentifier, string model, string status, bool foundInRecords)
            : this(plate, ownerIdentifier, model, status, foundInRecords, string.Empty, string.Empty) { }

        public PlateQueriedEvent(string plate, string ownerIdentifier, string model, string status, bool foundInRecords, string vehicleType, string color) : base("records.plateQueried")
        { Plate = plate ?? string.Empty; OwnerIdentifier = ownerIdentifier ?? string.Empty; Model = model ?? string.Empty; Status = status ?? string.Empty; FoundInRecords = foundInRecords; VehicleType = vehicleType ?? string.Empty; Color = color ?? string.Empty; }
        public string Plate { get; private set; }
        public string OwnerIdentifier { get; private set; }
        public string Model { get; private set; }
        public string Status { get; private set; }
        public bool FoundInRecords { get; private set; }
        public string VehicleType { get; private set; }
        public string Color { get; private set; }
    }

    public sealed class WarrantIssuedEvent : EcoEventBase
    {
        public WarrantIssuedEvent(string identifier, string subjectName, string charge, string agency, string caseNumber = "") : base("records.warrantIssued")
        { Identifier = identifier ?? string.Empty; SubjectName = subjectName ?? string.Empty; Charge = charge ?? string.Empty; Agency = agency ?? string.Empty; CaseNumber = caseNumber ?? string.Empty; }
        public string Identifier { get; private set; }
        public string SubjectName { get; private set; }
        public string Charge { get; private set; }
        public string Agency { get; private set; }
        public string CaseNumber { get; private set; }
    }

    public sealed class BoloCreatedEvent : EcoEventBase
    {
        public BoloCreatedEvent(string kind, string subject, string plate, string description, string agency, string zone, string priority) : base("records.boloCreated")
        { Kind = kind ?? string.Empty; Subject = subject ?? string.Empty; Plate = plate ?? string.Empty; Description = description ?? string.Empty; Agency = agency ?? string.Empty; Zone = zone ?? string.Empty; Priority = priority ?? string.Empty; }
        public string Kind { get; private set; }
        public string Subject { get; private set; }
        public string Plate { get; private set; }
        public string Description { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
        public string Priority { get; private set; }
    }

    public sealed class BoloClearedEvent : EcoEventBase
    {
        public BoloClearedEvent(long boloId, string reason) : base("records.boloCleared") { BoloId = boloId; Reason = reason ?? string.Empty; }
        public long BoloId { get; private set; }
        public string Reason { get; private set; }
    }

    public sealed class UnitStatusChangedEvent : EcoEventBase
    {
        public UnitStatusChangedEvent(string unitId, string status, string statusCode, string previousStatus) : base("radio.unitStatusChanged")
        { UnitId = unitId ?? string.Empty; Status = status ?? string.Empty; StatusCode = statusCode ?? string.Empty; PreviousStatus = previousStatus ?? string.Empty; }
        public string UnitId { get; private set; }
        public string Status { get; private set; }
        public string StatusCode { get; private set; }
        public string PreviousStatus { get; private set; }
    }

    public sealed class AlprAlertEvent : EcoEventBase
    {
        public AlprAlertEvent(string plate, string alertType, string detail, string ownerIdentifier, string model) : base("traffic.alprAlert")
        { Plate = plate ?? string.Empty; AlertType = alertType ?? string.Empty; Detail = detail ?? string.Empty; OwnerIdentifier = ownerIdentifier ?? string.Empty; Model = model ?? string.Empty; }
        public string Plate { get; private set; }
        public string AlertType { get; private set; }
        public string Detail { get; private set; }
        public string OwnerIdentifier { get; private set; }
        public string Model { get; private set; }
    }

    public sealed class RadarSpeedLockedEvent : EcoEventBase
    {
        public RadarSpeedLockedEvent(string plate, string model, double speed, double limit, string speedUnit, double excess, bool front) : base("traffic.radarSpeedLocked")
        { Plate = plate ?? string.Empty; Model = model ?? string.Empty; Speed = speed; Limit = limit; SpeedUnit = speedUnit ?? string.Empty; Excess = excess; Front = front; }
        public string Plate { get; private set; }
        public string Model { get; private set; }
        public double Speed { get; private set; }
        public double Limit { get; private set; }
        public string SpeedUnit { get; private set; }
        public double Excess { get; private set; }
        public bool Front { get; private set; }
    }

    public sealed class SobrietyTestCompletedEvent : EcoEventBase
    {
        public SobrietyTestCompletedEvent(string testType, double value, string unit, bool passed, string subject) : base("traffic.sobrietyTestCompleted")
        { TestType = testType ?? string.Empty; Value = value; Unit = unit ?? string.Empty; Passed = passed; Subject = subject ?? string.Empty; }
        public string TestType { get; private set; }
        public double Value { get; private set; }
        public string Unit { get; private set; }
        public bool Passed { get; private set; }
        public string Subject { get; private set; }
    }

    public sealed class TrafficStopStartedEvent : EcoEventBase
    {
        public TrafficStopStartedEvent(string plate, string location, string officer)
            : this(plate, location, officer, string.Empty, string.Empty) { }

        public TrafficStopStartedEvent(string plate, string location, string officer, string vehicleType, string color) : base("traffic.stopStarted")
        { Plate = plate ?? string.Empty; Location = location ?? string.Empty; Officer = officer ?? string.Empty; VehicleType = vehicleType ?? string.Empty; Color = color ?? string.Empty; }
        public string Plate { get; private set; }
        public string Location { get; private set; }
        public string Officer { get; private set; }
        public string VehicleType { get; private set; }
        public string Color { get; private set; }
    }

    public sealed class TrafficStopEndedEvent : EcoEventBase
    {
        public TrafficStopEndedEvent(string plate, string outcome, int durationSeconds) : base("traffic.stopEnded")
        { Plate = plate ?? string.Empty; Outcome = outcome ?? string.Empty; DurationSeconds = durationSeconds; }
        public string Plate { get; private set; }
        public string Outcome { get; private set; }
        public int DurationSeconds { get; private set; }
    }

    public sealed class UseOfForceEvent : EcoEventBase
    {
        public UseOfForceEvent(string officer, string subject, string forceType, string reason, string location, string caseNumber = "") : base("sop.useOfForce")
        { Officer = officer ?? string.Empty; Subject = subject ?? string.Empty; ForceType = forceType ?? string.Empty; Reason = reason ?? string.Empty; Location = location ?? string.Empty; CaseNumber = caseNumber ?? string.Empty; }
        public string Officer { get; private set; }
        public string Subject { get; private set; }
        public string ForceType { get; private set; }
        public string Reason { get; private set; }
        public string Location { get; private set; }
        public string CaseNumber { get; private set; }
    }

    public sealed class RightsReadEvent : EcoEventBase
    {
        public RightsReadEvent(string officer, string subject, string rightsType, string caseNumber = "") : base("sop.rightsRead")
        { Officer = officer ?? string.Empty; Subject = subject ?? string.Empty; RightsType = rightsType ?? string.Empty; CaseNumber = caseNumber ?? string.Empty; }
        public string Officer { get; private set; }
        public string Subject { get; private set; }
        public string RightsType { get; private set; }
        public string CaseNumber { get; private set; }
    }

    public sealed class ProcedureViolationEvent : EcoEventBase
    {
        public ProcedureViolationEvent(string procedure, string severity, string details, string officer, string caseNumber = "") : base("sop.procedureViolation")
        { Procedure = procedure ?? string.Empty; Severity = severity ?? string.Empty; Details = details ?? string.Empty; Officer = officer ?? string.Empty; CaseNumber = caseNumber ?? string.Empty; }
        public string Procedure { get; private set; }
        public string Severity { get; private set; }
        public string Details { get; private set; }
        public string Officer { get; private set; }
        public string CaseNumber { get; private set; }
    }

    public sealed class BodycamStateChangedEvent : EcoEventBase
    {
        public BodycamStateChangedEvent(string cameraId, bool active, string reason, string officer) : base("cam.bodycamStateChanged")
        { CameraId = cameraId ?? string.Empty; Active = active; Reason = reason ?? string.Empty; Officer = officer ?? string.Empty; }
        public string CameraId { get; private set; }
        public bool Active { get; private set; }
        public string Reason { get; private set; }
        public string Officer { get; private set; }
    }

    public sealed class EvidenceCollectedEvent : EcoEventBase
    {
        public EvidenceCollectedEvent(long evidenceId, string evidenceType, string caseNumber, string location, string officer, bool? fieldTestPositive) : base("evidence.collected")
        { EvidenceId = evidenceId; EvidenceType = evidenceType ?? string.Empty; CaseNumber = caseNumber ?? string.Empty; Location = location ?? string.Empty; Officer = officer ?? string.Empty; FieldTestPositive = fieldTestPositive; }
        public long EvidenceId { get; private set; }
        public string EvidenceType { get; private set; }
        public string CaseNumber { get; private set; }
        public string Location { get; private set; }
        public string Officer { get; private set; }
        public bool? FieldTestPositive { get; private set; }
    }

    public sealed class EvidenceLabCompletedEvent : EcoEventBase
    {
        public EvidenceLabCompletedEvent(long jobId, long evidenceId, string testType, string result, string summary) : base("evidence.labCompleted")
        { JobId = jobId; EvidenceId = evidenceId; TestType = testType ?? string.Empty; Result = result ?? string.Empty; Summary = summary ?? string.Empty; }
        public long JobId { get; private set; }
        public long EvidenceId { get; private set; }
        public string TestType { get; private set; }
        public string Result { get; private set; }
        public string Summary { get; private set; }
    }

    public sealed class VerdictIssuedEvent : EcoEventBase
    {
        public VerdictIssuedEvent(string caseNumber, string defendant, string verdict, double fine, int points, int jailSeconds, double bail, string legalBasis, string licenseAction) : base("justice.verdictIssued")
        { CaseNumber = caseNumber ?? string.Empty; Defendant = defendant ?? string.Empty; Verdict = verdict ?? string.Empty; Fine = fine; Points = points; JailSeconds = jailSeconds; Bail = bail; LegalBasis = legalBasis ?? string.Empty; LicenseAction = licenseAction ?? string.Empty; }
        public string CaseNumber { get; private set; }
        public string Defendant { get; private set; }
        public string Verdict { get; private set; }
        public double Fine { get; private set; }
        public int Points { get; private set; }
        public int JailSeconds { get; private set; }
        public double Bail { get; private set; }
        public string LegalBasis { get; private set; }
        public string LicenseAction { get; private set; }
    }

    public sealed class SceneCreatedEvent : EcoEventBase
    {
        public SceneCreatedEvent(long sceneId, string sceneType, string location, string agency, string zone) : base("scene.created")
        { SceneId = sceneId; SceneType = sceneType ?? string.Empty; Location = location ?? string.Empty; Agency = agency ?? string.Empty; Zone = zone ?? string.Empty; }
        public long SceneId { get; private set; }
        public string SceneType { get; private set; }
        public string Location { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
    }

    public sealed class SceneSecuredEvent : EcoEventBase
    {
        public SceneSecuredEvent(long sceneId, string notes) : base("scene.secured") { SceneId = sceneId; Notes = notes ?? string.Empty; }
        public long SceneId { get; private set; }
        public string Notes { get; private set; }
    }

    public sealed class SceneClearedEvent : EcoEventBase
    {
        public SceneClearedEvent(long sceneId, string outcome) : base("scene.cleared") { SceneId = sceneId; Outcome = outcome ?? string.Empty; }
        public long SceneId { get; private set; }
        public string Outcome { get; private set; }
    }

    public sealed class ProfileChangedEvent : EcoEventBase
    {
        public ProfileChangedEvent(string profileId, string regionName, string language) : base("core.profileChanged")
        { ProfileId = profileId ?? string.Empty; RegionName = regionName ?? string.Empty; Language = language ?? string.Empty; }
        public string ProfileId { get; private set; }
        public string RegionName { get; private set; }
        public string Language { get; private set; }
    }

    /// <summary>Published by EcoStations when the player interacts with a station point (duty, locker, garage, evidence, ...).</summary>
    public sealed class StationInteractionEvent : EcoEventBase
    {
        public StationInteractionEvent(string stationId, string agency, string zone, string pointType, string stationName) : base("stations.interaction")
        { StationId = stationId ?? string.Empty; Agency = agency ?? string.Empty; Zone = zone ?? string.Empty; PointType = pointType ?? string.Empty; StationName = stationName ?? string.Empty; }
        public string StationId { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
        public string PointType { get; private set; }
        public string StationName { get; private set; }
    }

    /// <summary>Published by DevTools for subcommands not handled by the core (eco status, eco plate, eco cam, ...).</summary>
    public sealed class ConsoleCommandEvent : EcoEventBase
    {
        public ConsoleCommandEvent(string command, string argument) : base("core.consoleCommand")
        { Command = command ?? string.Empty; Argument = argument ?? string.Empty; }
        public string Command { get; private set; }
        public string Argument { get; private set; }
    }

    /// <summary>Published when live subject or vehicle identity is captured from LSPDFR, StopThePed or a traffic stop.</summary>
    public sealed class LiveSubjectIdentifiedEvent : EcoEventBase
    {
        public LiveSubjectIdentifiedEvent(EcoLiveSubjectSnapshot snapshot, string sourcePlugin) : base("live.subjectIdentified")
        { Snapshot = snapshot; SourcePlugin = sourcePlugin ?? string.Empty; }
        public EcoLiveSubjectSnapshot Snapshot { get; private set; }
        public string SourcePlugin { get; private set; }
    }

    /// <summary>Published when an official Spanish citation/denuncia is issued and persisted.</summary>
    public sealed class CitationIssuedEvent : EcoEventBase
    {
        public CitationIssuedEvent(string citationNumber, string offenderName, string offenderDni, string vehiclePlate, string legalCode, string reasonSummary, double amountEur, int pointsDeducted, int dgtPointsRemaining, string locationStreet, string officerBadge, string officerName, string documentPath)
            : base("citations.issued")
        {
            CitationNumber = citationNumber ?? string.Empty;
            OffenderName = offenderName ?? string.Empty;
            OffenderDni = offenderDni ?? string.Empty;
            VehiclePlate = vehiclePlate ?? string.Empty;
            LegalCode = legalCode ?? string.Empty;
            ReasonSummary = reasonSummary ?? string.Empty;
            AmountEur = amountEur;
            PointsDeducted = pointsDeducted;
            DgtPointsRemaining = dgtPointsRemaining;
            LocationStreet = locationStreet ?? string.Empty;
            OfficerBadge = officerBadge ?? string.Empty;
            OfficerName = officerName ?? string.Empty;
            DocumentPath = documentPath ?? string.Empty;
        }
        public string CitationNumber { get; private set; }
        public string OffenderName { get; private set; }
        public string OffenderDni { get; private set; }
        public string VehiclePlate { get; private set; }
        public string LegalCode { get; private set; }
        public string ReasonSummary { get; private set; }
        public double AmountEur { get; private set; }
        public int PointsDeducted { get; private set; }
        public int DgtPointsRemaining { get; private set; }
        public string LocationStreet { get; private set; }
        public string OfficerBadge { get; private set; }
        public string OfficerName { get; private set; }
        public string DocumentPath { get; private set; }
    }

    /// <summary>Published when a multi-session police case / contract changes state.</summary>
    public sealed class PoliceCaseUpdatedEvent : EcoEventBase
    {
        public PoliceCaseUpdatedEvent(string caseNumber, string contractType, string status, string summary, string officerBadge)
            : base("citations.caseUpdated")
        {
            CaseNumber = caseNumber ?? string.Empty;
            ContractType = contractType ?? string.Empty;
            Status = status ?? string.Empty;
            Summary = summary ?? string.Empty;
            OfficerBadge = officerBadge ?? string.Empty;
        }
        public string CaseNumber { get; private set; }
        public string ContractType { get; private set; }
        public string Status { get; private set; }
        public string Summary { get; private set; }
        public string OfficerBadge { get; private set; }
    }

    /// <summary>Published when an officer performs substantive work inside a police station department.</summary>
    public sealed class StationWorkEvent : EcoEventBase
    {
        public StationWorkEvent(string stationId, string department, string action, string summary, string officerBadge)
            : base("stations.work")
        {
            StationId = stationId ?? string.Empty;
            Department = department ?? string.Empty;
            Action = action ?? string.Empty;
            Summary = summary ?? string.Empty;
            OfficerBadge = officerBadge ?? string.Empty;
        }
        public string StationId { get; private set; }
        public string Department { get; private set; }
        public string Action { get; private set; }
        public string Summary { get; private set; }
        public string OfficerBadge { get; private set; }
    }

    /// <summary>Published when a real-time multi-party radio dialogue session begins.</summary>
    public sealed class RadioDialogueStartedEvent : EcoEventBase
    {
        public RadioDialogueStartedEvent(long sessionId, string scenarioId, string corp, string callsign, string centralName)
            : base("comms.dialogueStarted")
        {
            SessionId = sessionId;
            ScenarioId = scenarioId ?? string.Empty;
            Corp = corp ?? string.Empty;
            Callsign = callsign ?? string.Empty;
            CentralName = centralName ?? string.Empty;
        }
        public long SessionId { get; private set; }
        public string ScenarioId { get; private set; }
        public string Corp { get; private set; }
        public string Callsign { get; private set; }
        public string CentralName { get; private set; }
    }

    /// <summary>Published each time a speaker transmits a validated Spanish radio turn.</summary>
    public sealed class RadioDialogueTurnEvent : EcoEventBase
    {
        public RadioDialogueTurnEvent(long sessionId, int turnIndex, string role, string speakerTag, string service, string textEs, int durationMs)
            : base("comms.dialogueTurn")
        {
            SessionId = sessionId;
            TurnIndex = turnIndex;
            Role = role ?? string.Empty;
            SpeakerTag = speakerTag ?? string.Empty;
            Service = service ?? string.Empty;
            TextEs = textEs ?? string.Empty;
            DurationMs = durationMs;
        }
        public long SessionId { get; private set; }
        public int TurnIndex { get; private set; }
        public string Role { get; private set; }
        public string SpeakerTag { get; private set; }
        public string Service { get; private set; }
        public string TextEs { get; private set; }
        public int DurationMs { get; private set; }
    }

    /// <summary>Published when a real-time dialogue session closes cleanly or stops.</summary>
    public sealed class RadioDialogueEndedEvent : EcoEventBase
    {
        public RadioDialogueEndedEvent(long sessionId, int playedTurns, string reason)
            : base("comms.dialogueEnded")
        {
            SessionId = sessionId;
            PlayedTurns = playedTurns;
            Reason = reason ?? string.Empty;
        }
        public long SessionId { get; private set; }
        public int PlayedTurns { get; private set; }
        public string Reason { get; private set; }
    }

    /// <summary>Published whenever a citizen's DGT point balance is updated or revoked.</summary>
    public sealed class DgtPointsChangedEvent : EcoEventBase
    {
        public DgtPointsChangedEvent(string citizenDni, string citizenName, int pointsBefore, int pointsAfter, int delta, bool revokedNow, string citationNumber)
            : base("citations.dgtPointsChanged")
        {
            CitizenDni = citizenDni ?? string.Empty;
            CitizenName = citizenName ?? string.Empty;
            PointsBefore = pointsBefore;
            PointsAfter = pointsAfter;
            Delta = delta;
            RevokedNow = revokedNow;
            CitationNumber = citationNumber ?? string.Empty;
        }
        public string CitizenDni { get; private set; }
        public string CitizenName { get; private set; }
        public int PointsBefore { get; private set; }
        public int PointsAfter { get; private set; }
        public int Delta { get; private set; }
        public bool RevokedNow { get; private set; }
        public string CitationNumber { get; private set; }
    }

    /// <summary>Published when an infraction or criminal offense triggers vehicle immobilization / tow request.</summary>
    public sealed class VehicleImpoundRequestedEvent : EcoEventBase
    {
        public VehicleImpoundRequestedEvent(string plate, string model, string reason, string citationNumber, EcoVector3 position, string agency)
            : base("citations.vehicleImpoundRequested")
        {
            Plate = plate ?? string.Empty;
            Model = model ?? string.Empty;
            Reason = reason ?? string.Empty;
            CitationNumber = citationNumber ?? string.Empty;
            Position = position;
            Agency = agency ?? string.Empty;
        }
        public string Plate { get; private set; }
        public string Model { get; private set; }
        public string Reason { get; private set; }
        public string CitationNumber { get; private set; }
        public EcoVector3 Position { get; private set; }
        public string Agency { get; private set; }
    }

    /// <summary>Published whenever an ambient AI patrol incident changes stage or spawns/closes.</summary>
    public sealed class AmbientIncidentStateChangedEvent : EcoEventBase
    {
        public AmbientIncidentStateChangedEvent(long incidentId, string scenario, string agency, string zone, string stage, string vehicleModel, bool escalated, bool airSupport)
            : base("ambient.incidentStateChanged")
        {
            IncidentId = incidentId;
            Scenario = scenario ?? string.Empty;
            Agency = agency ?? string.Empty;
            Zone = zone ?? string.Empty;
            Stage = stage ?? string.Empty;
            VehicleModel = vehicleModel ?? string.Empty;
            Escalated = escalated;
            AirSupport = airSupport;
        }
        public long IncidentId { get; private set; }
        public string Scenario { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
        public string Stage { get; private set; }
        public string VehicleModel { get; private set; }
        public bool Escalated { get; private set; }
        public bool AirSupport { get; private set; }
    }

    /// <summary>Published when a detainee cell inspection or medical check is logged inside EcoStations.</summary>
    public sealed class PrisonerCustodyCheckEvent : EcoEventBase
    {
        public PrisonerCustodyCheckEvent(string stationId, string agency, string checkResult, bool medicalRequested, bool lawyerRequested)
            : base("stations.custodyCheck")
        {
            StationId = stationId ?? string.Empty;
            Agency = agency ?? string.Empty;
            CheckResult = checkResult ?? string.Empty;
            MedicalRequested = medicalRequested;
            LawyerRequested = lawyerRequested;
        }
        public string StationId { get; private set; }
        public string Agency { get; private set; }
        public string CheckResult { get; private set; }
        public bool MedicalRequested { get; private set; }
        public bool LawyerRequested { get; private set; }
    }

    /// <summary>Published when a police vehicle undergoes maintenance, wash, or tactical tinting in station garage.</summary>
    public sealed class VehicleServicePerformedEvent : EcoEventBase
    {
        public VehicleServicePerformedEvent(string stationId, string mode, string vehicleModel, string summary)
            : base("stations.vehicleServiced")
        {
            StationId = stationId ?? string.Empty;
            Mode = mode ?? string.Empty;
            VehicleModel = vehicleModel ?? string.Empty;
            Summary = summary ?? string.Empty;
        }
        public string StationId { get; private set; }
        public string Mode { get; private set; }
        public string VehicleModel { get; private set; }
        public string Summary { get; private set; }
    }

    /// <summary>Published when a patrol officer executes an internal department workflow action (ODAC, Archive, Locker, Armory).</summary>
    public sealed class StationDepartmentActionEvent : EcoEventBase
    {
        public StationDepartmentActionEvent(string stationId, string department, string actionId, string detail)
            : base("stations.departmentAction")
        {
            StationId = stationId ?? string.Empty;
            Department = department ?? string.Empty;
            ActionId = actionId ?? string.Empty;
            Detail = detail ?? string.Empty;
        }
        public string StationId { get; private set; }
        public string Department { get; private set; }
        public string ActionId { get; private set; }
        public string Detail { get; private set; }
    }

    /// <summary>Published periodically with patrol shift career points, rank, and fatigue telemetry.</summary>
    public sealed class PolicePatrolTelemetryEvent : EcoEventBase
    {
        public PolicePatrolTelemetryEvent(string officerId, string rank, int careerPoints, double fatiguePercent, bool shiftActive)
            : base("career.patrolTelemetry")
        {
            OfficerId = officerId ?? string.Empty;
            Rank = rank ?? string.Empty;
            CareerPoints = careerPoints;
            FatiguePercent = fatiguePercent;
            ShiftActive = shiftActive;
        }
        public string OfficerId { get; private set; }
        public string Rank { get; private set; }
        public int CareerPoints { get; private set; }
        public double FatiguePercent { get; private set; }
        public bool ShiftActive { get; private set; }
    }
}
