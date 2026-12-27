using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Playable BOLO vehicle callout linked to EcoRecords (plate) and ALPR data in SQLite.</summary>
    [CalloutInfo("BOLO Vehicle", CalloutProbability.Medium)]
    public sealed class BoloVehicleCallout : EcoCalloutBase
    {
        private readonly Random _random = new Random();
        private string _plate = "SA00000";
        private string _model = "buffalo";
        private string _description = "Occupants armed; approach with caution.";

        protected override string CalloutTypeKey { get { return "BoloVehicle"; } }
        protected override string DefaultDisplayName { get { return "BOLO Vehicle"; } }

        public override bool OnBeforeCalloutDisplayed()
        {
            _model = CalloutPackRuntime.Model("boloVehicle", "buffalo");
            _plate = "SA" + _random.Next(100, 999).ToString(CultureInfo.InvariantCulture) + "BOLO";
            try
            {
                IEcoDatabase db = CalloutPackRuntime.Database;
                if (db != null)
                {
                    EcoRow row = db.QuerySingle("SELECT plate, description FROM rms_bolos WHERE status = 'active' AND plate <> '' ORDER BY id DESC LIMIT 1");
                    if (row != null)
                    {
                        string plate = row.GetString("plate");
                        if (!string.IsNullOrWhiteSpace(plate)) _plate = plate;
                        string description = row.GetString("description");
                        if (!string.IsNullOrWhiteSpace(description)) _description = description;
                    }
                }
            }
            catch { }
            Dictionary<string, string> tokens = new Dictionary<string, string>
            {
                { "plate", _plate }, { "model", _model }, { "description", _description }
            };
            if (!PrepareCallout(tokens)) return false;
            return base.OnBeforeCalloutDisplayed();
        }

        protected override void OnCalloutSpawned()
        {
            Vector3 pos = CalloutPosition;
            float heading = (float)(_random.NextDouble() * 360d);
            Vehicle vehicle = SpawnVehicle(_model, pos, heading);
            Vector3 pedPos = vehicle != null ? vehicle.Position : pos;
            Ped suspect = SpawnPed(CalloutPackRuntime.Model("domesticSuspect", "a_m_y_street_01"), pedPos + new Vector3(2f, 1f, 0f), heading + 180f);
            AddBlip(pos, 35f, "BOLO " + _plate);
            IEcoEventBus bus = CalloutPackRuntime.Events;
            if (bus != null)
            {
                try { bus.Publish(new ConsoleCommandEvent("plate", _plate)); } catch { }
            }
            CalloutPackRuntime.Notify("BOLO", "Vehículo " + _plate + " (" + _model + ") localizado en " + Zone + ".", NotificationLevel.Warning);
        }

        protected override void OnCalloutTick()
        {
            if (!PlayerAtScene()) return;
            Dictionary<string, string> tokens = new Dictionary<string, string>
            {
                { "plate", _plate }, { "model", _model }, { "zone", Zone }, { "agency", Agency }, { "location", Location }
            };
            CompleteWith(CalloutPackRuntime.Apply(CalloutPackRuntime.Template(CalloutTypeKey, "located", "Located: {plate}"), tokens));
        }
    }
}
