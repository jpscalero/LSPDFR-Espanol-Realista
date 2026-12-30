using System;
using EcoCore.API;

namespace EcoCore.API.Events
{
    /// <summary>Typed event published by EcoEmergencyDispatch on every FSM transition.</summary>
    public sealed class EmergencyDispatchEvent : EcoEventBase
    {
        public EmergencyDispatchEvent(long incidentId, EmergencyService service, EmergencyState state, string unitId,
            double distanceMeters, bool pedIsDead, EcoVector3 position, string detail = null)
            : base("emergency." + state.ToString().ToLowerInvariant())
        {
            IncidentId = incidentId;
            Service = service;
            State = state;
            UnitId = unitId ?? string.Empty;
            DistanceMeters = distanceMeters;
            PedIsDead = pedIsDead;
            Position = position;
            Detail = detail ?? string.Empty;
        }

        public long IncidentId { get; private set; }
        public EmergencyService Service { get; private set; }
        public EmergencyState State { get; private set; }
        public string UnitId { get; private set; }
        public double DistanceMeters { get; private set; }
        public bool PedIsDead { get; private set; }
        public EcoVector3 Position { get; private set; }
        public string Detail { get; private set; }
    }

    /// <summary>Request for a service published by MDT, EcoScene or the player (decoupled through the EventBus).</summary>
    public sealed class EmergencyServiceRequestedEvent : EcoEventBase
    {
        public EmergencyServiceRequestedEvent(EmergencyService service, string reason, EcoVector3 position, bool pedIsDead = false, bool multipleCasualties = false)
            : base("emergency.requested")
        {
            Service = service;
            Reason = reason ?? string.Empty;
            Position = position;
            PedIsDead = pedIsDead;
            MultipleCasualties = multipleCasualties;
        }

        public EmergencyService Service { get; private set; }
        public string Reason { get; private set; }
        public EcoVector3 Position { get; private set; }
        public bool PedIsDead { get; private set; }
        public bool MultipleCasualties { get; private set; }
    }

    /// <summary>Cancel an active request by incident id.</summary>
    public sealed class EmergencyServiceCancelledEvent : EcoEventBase
    {
        public EmergencyServiceCancelledEvent(long incidentId, string reason = null)
            : base("emergency.cancelled")
        {
            IncidentId = incidentId;
            Reason = reason ?? string.Empty;
        }

        public long IncidentId { get; private set; }
        public string Reason { get; private set; }
    }

    /// <summary>Multi-turn dialogue trigger consumed by EcoComms (EcoDialogueRunner). Publishes a dialogue matrix id.</summary>
    public sealed class EmergencyDialogueEvent : EcoEventBase
    {
        public EmergencyDialogueEvent(string dialogueId, long incidentId, bool pedIsDead, EcoVector3 position, bool hasPosition = false, string detail = null)
            : base("emergency.dialogue")
        {
            DialogueId = dialogueId ?? string.Empty;
            IncidentId = incidentId;
            PedIsDead = pedIsDead;
            Position = position;
            HasPosition = hasPosition;
            Detail = detail ?? string.Empty;
        }

        public string DialogueId { get; private set; }
        public long IncidentId { get; private set; }
        public bool PedIsDead { get; private set; }
        public EcoVector3 Position { get; private set; }
        public bool HasPosition { get; private set; }
        public string Detail { get; private set; }
    }

    /// <summary>Radio/panic phrase trigger consumed by EcoComms (panic, dispatch, ambulance, background...).</summary>
    public sealed class EmergencyRadioEvent : EcoEventBase
    {
        public EmergencyRadioEvent(long incidentId, string service, string action, bool panic, double distanceMeters,
            bool pedIsDead, bool hasAmbulanceEnRoute, bool multipleCasualties, EcoVector3 position, bool hasPosition = false)
            : base("emergency.radio")
        {
            IncidentId = incidentId;
            Service = service ?? string.Empty;
            Action = action ?? string.Empty;
            Panic = panic;
            DistanceMeters = distanceMeters;
            PedIsDead = pedIsDead;
            HasAmbulanceEnRoute = hasAmbulanceEnRoute;
            MultipleCasualties = multipleCasualties;
            Position = position;
            HasPosition = hasPosition;
        }

        public long IncidentId { get; private set; }
        public string Service { get; private set; }
        public string Action { get; private set; }
        public bool Panic { get; private set; }
        public double DistanceMeters { get; private set; }
        public bool PedIsDead { get; private set; }
        public bool HasAmbulanceEnRoute { get; private set; }
        public bool MultipleCasualties { get; private set; }
        public EcoVector3 Position { get; private set; }
        public bool HasPosition { get; private set; }
    }

    /// <summary>Published when an emergency responder handle is spawned and dispatched toward a scene.</summary>
    public sealed class EmergencyResponderSpawnedEvent : EcoEventBase
    {
        public EmergencyResponderSpawnedEvent(long incidentId, EmergencyService service, string unitId, string modelName, int handle, EcoVector3 spawnPosition, EcoVector3 targetPosition)
            : base("emergency.responderSpawned")
        {
            IncidentId = incidentId;
            Service = service;
            UnitId = unitId ?? string.Empty;
            ModelName = modelName ?? string.Empty;
            Handle = handle;
            SpawnPosition = spawnPosition;
            TargetPosition = targetPosition;
        }
        public long IncidentId { get; private set; }
        public EmergencyService Service { get; private set; }
        public string UnitId { get; private set; }
        public string ModelName { get; private set; }
        public int Handle { get; private set; }
        public EcoVector3 SpawnPosition { get; private set; }
        public EcoVector3 TargetPosition { get; private set; }
    }

    /// <summary>Published when an emergency responder reaches the scene perimeter.</summary>
    public sealed class EmergencyUnitArrivedEvent : EcoEventBase
    {
        public EmergencyUnitArrivedEvent(long incidentId, EmergencyService service, string unitId, double distanceMeters)
            : base("emergency.unitArrived")
        {
            IncidentId = incidentId;
            Service = service;
            UnitId = unitId ?? string.Empty;
            DistanceMeters = distanceMeters;
        }
        public long IncidentId { get; private set; }
        public EmergencyService Service { get; private set; }
        public string UnitId { get; private set; }
        public double DistanceMeters { get; private set; }
    }
}
