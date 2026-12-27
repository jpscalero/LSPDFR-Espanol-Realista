using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Playable crime scene callout linked to EcoScene (scene creation) and EcoEvidence (shell casing + photo collection).</summary>
    [CalloutInfo("Crime Scene", CalloutProbability.Medium)]
    public sealed class CrimeSceneEvidenceCallout : EcoCalloutBase
    {
        private string _caseNumber = "CS-0000";
        private bool _photoCollected;

        protected override string CalloutTypeKey { get { return "CrimeSceneEvidence"; } }
        protected override string DefaultDisplayName { get { return "Crime Scene"; } }

        public override bool OnBeforeCalloutDisplayed()
        {
            _caseNumber = "CS-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            Dictionary<string, string> tokens = new Dictionary<string, string> { { "caseNumber", _caseNumber } };
            if (!PrepareCallout(tokens)) return false;
            return base.OnBeforeCalloutDisplayed();
        }

        protected override void OnCalloutSpawned()
        {
            AddBlip(CalloutPosition, 35f, "Crime Scene");
            IEcoEventBus bus = CalloutPackRuntime.Events;
            if (bus == null) return;
            try
            {
                bus.Publish(new ConsoleCommandEvent("scene", "create CrimeScene " + Zone + " " + Location));
                bus.Publish(new ConsoleCommandEvent("evidence", "collect shell_casing " + _caseNumber + " " + Location));
            }
            catch (Exception ex) { CalloutPackRuntime.LogWarn("CrimeSceneEvidence no pudo publicar eventos de escena/evidencia: " + ex.Message); }
        }

        protected override void OnCalloutTick()
        {
            if (!PlayerAtScene()) return;
            if (!_photoCollected)
            {
                _photoCollected = true;
                IEcoEventBus bus = CalloutPackRuntime.Events;
                if (bus != null)
                {
                    try { bus.Publish(new ConsoleCommandEvent("evidence", "collect photo " + _caseNumber + " " + Location)); } catch { }
                }
            }
            CompleteWith(CalloutPackRuntime.Template(CalloutTypeKey, "processed", "Scene processed and evidence logged"));
        }
    }
}
