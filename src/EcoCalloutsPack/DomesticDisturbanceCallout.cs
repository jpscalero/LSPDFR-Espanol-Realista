using System;
using System.Collections.Generic;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Playable domestic disturbance with config-driven escalation based on response time/cooperation.</summary>
    [CalloutInfo("Domestic Disturbance", CalloutProbability.Medium)]
    public sealed class DomesticDisturbanceCallout : EcoCalloutBase
    {
        private bool _escalated;
        private DateTime? _arrivedAtUtc;

        protected override string CalloutTypeKey { get { return "DomesticDisturbance"; } }
        protected override string DefaultDisplayName { get { return "Domestic Disturbance"; } }

        public override bool OnBeforeCalloutDisplayed()
        {
            if (!PrepareCallout(new Dictionary<string, string>())) return false;
            return base.OnBeforeCalloutDisplayed();
        }

        protected override void OnCalloutSpawned()
        {
            Vector3 pos = CalloutPosition;
            SpawnPed(CalloutPackRuntime.Model("domesticSuspect", "a_m_y_street_01"), pos + new Vector3(1.5f, 0f, 0f), 180f);
            SpawnPed(CalloutPackRuntime.Model("domesticVictim", "a_f_y_bevhills_01"), pos + new Vector3(-1.8f, 1.2f, 0f), 0f);
            AddBlip(pos, 30f, "Domestic Disturbance");
        }

        protected override void OnCalloutTick()
        {
            double elapsed = SecondsSinceAccepted();
            if (!_escalated && elapsed >= CalloutPackRuntime.DomesticEscalationSeconds)
            {
                _escalated = true;
                string error;
                LspdfrBridge.RequestBackup(CalloutPositionEco, EcoBackupResponseType.Code3, EcoBackupUnitType.LocalUnit, out error);
                CalloutPackRuntime.Notify("Altercado doméstico", "La situación escala; refuerzos solicitados en " + Location + ".", NotificationLevel.Warning);
                CalloutPackRuntime.LogWarn("DomesticDisturbance escalado tras " + CalloutPackRuntime.DomesticEscalationSeconds + " s sin resolución.");
            }
            if (!PlayerAtScene()) return;
            if (_arrivedAtUtc == null) _arrivedAtUtc = DateTime.UtcNow;
            if (SecondsSinceAccepted() < 1.5d) return;
            string result = _escalated
                ? CalloutPackRuntime.Template(CalloutTypeKey, "escalated", "Escalated - backup requested")
                : CalloutPackRuntime.Template(CalloutTypeKey, "resolved", "Resolved (verbal de-escalation)");
            CompleteWith(result);
        }
    }
}
