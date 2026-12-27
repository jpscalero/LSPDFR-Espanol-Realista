using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Playable suspected DUI traffic stop linked to EcoTraffic sobriety tests.</summary>
    [CalloutInfo("Suspected DUI", CalloutProbability.Medium)]
    public sealed class SuspectedDuiCallout : EcoCalloutBase
    {
        private readonly Random _random = new Random();
        private string _plate = "SA00000";
        private string _model = "sultan";
        private DateTime? _arrivedAtUtc;

        protected override string CalloutTypeKey { get { return "SuspectedDui"; } }
        protected override string DefaultDisplayName { get { return "Suspected DUI"; } }

        public override bool OnBeforeCalloutDisplayed()
        {
            _model = CalloutPackRuntime.Model("duiVehicle", "sultan");
            _plate = "SA" + _random.Next(100, 999).ToString(CultureInfo.InvariantCulture) + "DUI";
            Dictionary<string, string> tokens = new Dictionary<string, string> { { "plate", _plate }, { "model", _model } };
            if (!PrepareCallout(tokens)) return false;
            return base.OnBeforeCalloutDisplayed();
        }

        protected override void OnCalloutSpawned()
        {
            Vector3 pos = CalloutPosition;
            float heading = (float)(_random.NextDouble() * 360d);
            SpawnVehicle(_model, pos, heading);
            AddBlip(pos, 30f, "Suspected DUI");
            IEcoEventBus bus = CalloutPackRuntime.Events;
            if (bus != null)
            {
                try
                {
                    bus.Publish(new ConsoleCommandEvent("plate", _plate));
                    IEcoProfile profile = CalloutPackRuntime.Profile;
                    double limit = profile != null ? profile.BacLimit : 0.08d;
                    double sample = limit * (1.15d + _random.NextDouble() * 0.45d);
                    bus.Publish(new ConsoleCommandEvent("bac", sample.ToString("0.00", CultureInfo.InvariantCulture) + " " + _plate));
                }
                catch { }
            }
        }

        protected override void OnCalloutTick()
        {
            if (!PlayerAtScene()) return;
            if (_arrivedAtUtc == null) _arrivedAtUtc = DateTime.UtcNow;
            if ((DateTime.UtcNow - _arrivedAtUtc.Value).TotalSeconds < CalloutPackRuntime.DuiStopSeconds) return;
            bool arrest = _random.Next(0, 100) < CalloutPackRuntime.DuiArrestChancePercent;
            string result = arrest
                ? CalloutPackRuntime.Template(CalloutTypeKey, "arrest", "Arrest (DUI)")
                : CalloutPackRuntime.Template(CalloutTypeKey, "citation", "Citation (DUI)");
            CompleteWith(result);
        }
    }
}
