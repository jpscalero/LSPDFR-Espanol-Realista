using System;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoAmbientAI
{
    /// <summary>Base for the four EcoAmbientAI escalation callouts. No spawned entities, guaranteed End() cleanup.</summary>
    public abstract class EcoAmbientCalloutBase : Callout
    {
        private Blip _blip;
        private DateTime _acceptedUtc;
        protected string TypeKey { get; private set; }
        protected string DisplayName { get; private set; }
        protected string Zone { get; private set; }
        protected string Agency { get; private set; }
        protected string Location { get; private set; }

        protected abstract string CalloutKey { get; }
        protected abstract string DefaultName { get; }

        protected bool Prepare()
        {
            TypeKey = CalloutKey;
            DisplayName = DefaultName;
            foreach (AmbientScenario scenario in AmbientScenarios.All)
            {
                if (string.Equals(AmbientScenarios.Key(scenario), CalloutKey, StringComparison.OrdinalIgnoreCase))
                {
                    DisplayName = AmbientScenarios.DisplayName(scenario);
                    break;
                }
            }
            EcoVector3 origin = new EcoVector3();
            try { if (LspdfrBridge.World != null) origin = LspdfrBridge.World.GetPlayerPosition(); } catch { }
            double angle = new Random(Guid.NewGuid().GetHashCode()).NextDouble() * Math.PI * 2d;
            EcoVector3 candidate = new EcoVector3(origin.X + Math.Cos(angle) * 220d, origin.Y + Math.Sin(angle) * 220d, origin.Z);
            try { if (LspdfrBridge.World != null) candidate = LspdfrBridge.World.GetNextPositionOnStreet(candidate); } catch { }
            CalloutPosition = new Vector3((float)candidate.X, (float)candidate.Y, (float)candidate.Z);
            Zone = (LspdfrBridge.GetCurrentZoneName() ?? "Los Santos").Trim().ToUpperInvariant();
            if (Zone.Length == 0) Zone = "DOWNT";
            Agency = AmbientZoneResolver.AgencyForZone(Zone);
            Location = Zone;
            try { if (LspdfrBridge.World != null) Location = LspdfrBridge.World.GetStreetName(candidate); } catch { }
            if (string.IsNullOrWhiteSpace(Location)) Location = Zone;
            FriendlyName = DisplayName;
            CalloutMessage = DisplayName + " (" + Agency + " / " + Location + ")";
            CalloutAdvisory = AmbientZoneResolver.AgencyLabel(Agency) + " | Zona " + Zone;
            try { ShowCalloutAreaBlipBeforeAccepting(CalloutPosition, 40f); } catch { }
            return true;
        }

        public override bool OnCalloutAccepted()
        {
            bool accepted = base.OnCalloutAccepted();
            if (!accepted) return false;
            _acceptedUtc = DateTime.UtcNow;
            try { _blip = new Blip(CalloutPosition, 40f); _blip.Name = DisplayName; } catch { }
            PublishStarted();
            return true;
        }

        public override void Process()
        {
            base.Process();
            if ((DateTime.UtcNow - _acceptedUtc).TotalSeconds > 480d) { End(); return; }
            try
            {
                EcoVector3 player = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
                EcoVector3 target = new EcoVector3(CalloutPosition.X, CalloutPosition.Y, CalloutPosition.Z);
                if (player.DistanceTo(target) <= 20d) End();
            }
            catch { }
        }

        public override void End()
        {
            try { base.End(); }
            finally
            {
                if (_blip != null) { try { _blip.Delete(); } catch { } _blip = null; }
                PublishCompleted();
            }
        }

        private void PublishStarted()
        {
            IEcoEventBus bus = CalloutPackBus;
            if (bus == null) return;
            try { bus.Publish(new CalloutStartedEvent(DisplayName, TypeKey, Agency, Zone, Location)); } catch { }
        }

        private void PublishCompleted()
        {
            IEcoEventBus bus = CalloutPackBus;
            if (bus == null) return;
            try
            {
                TimeSpan duration = DateTime.UtcNow - _acceptedUtc;
                if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
                bus.Publish(new CalloutCompletedEvent(DisplayName, TypeKey, Agency, Zone, duration, "Resolved by unit"));
            }
            catch { }
        }

        private static IEcoEventBus CalloutPackBus
        {
            get { return EcoCore.Resources.EcoAmbientAI.AmbientBus.Current; }
        }
    }

    /// <summary>Static bus holder set by EcoAmbientAIResource so callouts can publish without singletons.</summary>
    public static class AmbientBus
    {
        public static IEcoEventBus Current;
    }

    [CalloutInfo("Agente herido solicita apoyo urgente", CalloutProbability.Low)]
    public sealed class EcoAmbientOfficerDownCallout : EcoAmbientCalloutBase
    {
        protected override string CalloutKey { get { return "ArmedDisturbanceES"; } }
        protected override string DefaultName { get { return "Agente herido solicita apoyo urgente"; } }
        public override bool OnCalloutAccepted() { if (!Prepare()) return false; return base.OnCalloutAccepted(); }
    }

    [CalloutInfo("Apoyo en persecución iniciada por patrulla", CalloutProbability.Low)]
    public sealed class EcoAmbientPursuitCallout : EcoAmbientCalloutBase
    {
        protected override string CalloutKey { get { return "ArmedDisturbanceES"; } }
        protected override string DefaultName { get { return "Apoyo en persecución iniciada por patrulla"; } }
        public override bool OnCalloutAccepted() { if (!Prepare()) return false; return base.OnCalloutAccepted(); }
    }

    [CalloutInfo("Patrulla solicita apoyo en intervención", CalloutProbability.Medium)]
    public sealed class EcoAmbientAssistCallout : EcoAmbientCalloutBase
    {
        protected override string CalloutKey { get { return "CitizenAssistES"; } }
        protected override string DefaultName { get { return "Patrulla solicita apoyo en intervención"; } }
        public override bool OnCalloutAccepted() { if (!Prepare()) return false; return base.OnCalloutAccepted(); }
    }

    [CalloutInfo("Disparos contra indicativo en servicio", CalloutProbability.Low)]
    public sealed class EcoAmbientShotsFiredCallout : EcoAmbientCalloutBase
    {
        protected override string CalloutKey { get { return "ArmedDisturbanceES"; } }
        protected override string DefaultName { get { return "Disparos contra indicativo en servicio"; } }
        public override bool OnCalloutAccepted() { if (!Prepare()) return false; return base.OnCalloutAccepted(); }
    }
}
