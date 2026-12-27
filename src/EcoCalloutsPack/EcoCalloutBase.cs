using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Shared base for the four playable callouts: safe street spawn, blip, timeout, events and entity cleanup.</summary>
    public abstract class EcoCalloutBase : Callout
    {
        private readonly Random _random = new Random();
        private readonly List<Entity> _spawnedEntities = new List<Entity>();
        private Blip _blip;
        protected bool CalloutAccepted { get; private set; }
        protected bool CalloutCompleted { get; private set; }
        protected DateTime AcceptedAtUtc { get; private set; }
        protected string Agency { get; private set; }
        protected string Zone { get; private set; }
        protected string Location { get; private set; }
        protected string ResultText { get; set; }
        protected string DisplayName { get; private set; }
        protected string TypeName { get; private set; }
        protected abstract string CalloutTypeKey { get; }
        protected abstract string DefaultDisplayName { get; }

        protected bool PrepareCallout(Dictionary<string, string> tokens)
        {
            if (!CalloutPackRuntime.Enabled) return false;
            int probability = CalloutPackRuntime.Probability(CalloutTypeKey);
            if (probability <= 0 || _random.Next(0, 100) >= probability) return false;

            DisplayName = CalloutPackRuntime.Template(CalloutTypeKey, "name", DefaultDisplayName);
            TypeName = CalloutTypeKey;
            Zone = CalloutPackRuntime.Zone();
            Agency = CalloutPackRuntime.AgencyFor(Zone);
            Vector3 position = PickSafePosition();
            CalloutPosition = position;
            Location = ResolveStreetName(position);
            if (tokens == null) tokens = new Dictionary<string, string>();
            tokens["zone"] = Zone;
            tokens["agency"] = Agency;
            tokens["location"] = Location;
            tokens["name"] = DisplayName;
            FriendlyName = DisplayName;
            CalloutMessage = CalloutPackRuntime.Apply(CalloutPackRuntime.Template(CalloutTypeKey, "message", DisplayName), tokens);
            CalloutAdvisory = CalloutPackRuntime.Apply(CalloutPackRuntime.Template(CalloutTypeKey, "advisory", "Agencia {agency} | Zona {zone}"), tokens);
            try { ShowCalloutAreaBlipBeforeAccepting(position, 40f); } catch { }
            return true;
        }

        private Vector3 PickSafePosition()
        {
            ILspdfrWorld world = LspdfrBridge.World;
            EcoVector3 origin = world != null ? world.GetPlayerPosition() : new EcoVector3();
            double angle = _random.NextDouble() * Math.PI * 2.0;
            double distance = Math.Max(40, CalloutPackRuntime.SpawnRadiusMeters) * (0.45 + 0.55 * _random.NextDouble());
            EcoVector3 candidate = new EcoVector3(origin.X + Math.Cos(angle) * distance, origin.Y + Math.Sin(angle) * distance, origin.Z);
            if (world != null)
            {
                try { candidate = world.GetNextPositionOnStreet(candidate); }
                catch { }
            }
            return new Vector3((float)candidate.X, (float)candidate.Y, (float)candidate.Z);
        }

        private string ResolveStreetName(Vector3 position)
        {
            try
            {
                ILspdfrWorld world = LspdfrBridge.World;
                if (world != null)
                {
                    string street = world.GetStreetName(new EcoVector3(position.X, position.Y, position.Z));
                    if (!string.IsNullOrWhiteSpace(street)) return street;
                }
            }
            catch { }
            return Zone;
        }

        public override bool OnCalloutAccepted()
        {
            bool accepted = base.OnCalloutAccepted();
            if (!accepted) return false;
            CalloutAccepted = true;
            CalloutCompleted = false;
            AcceptedAtUtc = DateTime.UtcNow;
            ResultText = null;
            CalloutPackRuntime.PublishStarted(DisplayName, TypeName, Agency, Zone, Location);
            CalloutPackRuntime.Notify("Callout iniciado", DisplayName + " (" + Agency + " / " + Zone + ")", NotificationLevel.Info);
            CalloutPackRuntime.LogInfo("Callout aceptado: " + TypeName + " en " + Location + " (" + Agency + " / " + Zone + ").");
            try { OnCalloutSpawned(); } catch (Exception ex) { CalloutPackRuntime.LogWarn("No se pudo preparar la escena de " + TypeName + ": " + ex.Message); }
            return true;
        }

        public override void Process()
        {
            base.Process();
            if (!CalloutAccepted || CalloutCompleted) return;
            if ((DateTime.UtcNow - AcceptedAtUtc).TotalSeconds >= CalloutPackRuntime.TimeLimitSeconds)
            {
                ResultText = CalloutPackRuntime.Template(CalloutTypeKey, "timeout", "No response (timeout)");
                End();
                return;
            }
            try { OnCalloutTick(); } catch (Exception ex) { CalloutPackRuntime.LogWarn("Callout " + TypeName + " tick: " + ex.Message); }
        }

        public override void End()
        {
            try { base.End(); }
            finally
            {
                CleanupScene();
                CompleteOnce("Ended");
            }
        }

        protected abstract void OnCalloutSpawned();
        protected abstract void OnCalloutTick();

        protected bool PlayerAtScene()
        {
            try
            {
                ILspdfrWorld world = LspdfrBridge.World;
                if (world == null) return false;
                EcoVector3 player = world.GetPlayerPosition();
                EcoVector3 target = new EcoVector3(CalloutPosition.X, CalloutPosition.Y, CalloutPosition.Z);
                return player.DistanceTo(target) <= CalloutPackRuntime.CompletionRadiusMeters;
            }
            catch { return false; }
        }

        protected EcoVector3 CalloutPositionEco
        {
            get { return new EcoVector3(CalloutPosition.X, CalloutPosition.Y, CalloutPosition.Z); }
        }

        protected double SecondsSinceAccepted()
        {
            return Math.Max(0d, (DateTime.UtcNow - AcceptedAtUtc).TotalSeconds);
        }

        protected void CompleteWith(string result)
        {
            ResultText = result;
            End();
        }

        protected Vehicle SpawnVehicle(string modelName, Vector3 position, float heading)
        {
            try
            {
                Vehicle vehicle = !string.IsNullOrWhiteSpace(modelName) ? new Vehicle(new Model(modelName), position, heading) : new Vehicle(position, heading);
                if (vehicle != null)
                {
                    _spawnedEntities.Add(vehicle);
                    try { vehicle.IsPersistent = true; } catch { }
                }
                return vehicle;
            }
            catch (Exception ex)
            {
                CalloutPackRuntime.LogWarn("No se pudo generar vehículo '" + modelName + "': " + ex.Message);
                return null;
            }
        }

        protected Ped SpawnPed(string modelName, Vector3 position, float heading)
        {
            try
            {
                Ped ped = new Ped(new Model(modelName), position, heading);
                if (ped != null)
                {
                    _spawnedEntities.Add(ped);
                    try { ped.IsPersistent = true; } catch { }
                }
                return ped;
            }
            catch (Exception ex)
            {
                CalloutPackRuntime.LogWarn("No se pudo generar peatón '" + modelName + "': " + ex.Message);
                return null;
            }
        }

        protected void AddBlip(Vector3 position, float radius, string name)
        {
            try
            {
                _blip = new Blip(position, radius);
                try { _blip.Name = name; } catch { }
            }
            catch (Exception ex)
            {
                CalloutPackRuntime.LogWarn("No se pudo crear el blip: " + ex.Message);
            }
        }

        private void CleanupScene()
        {
            if (_blip != null)
            {
                try { _blip.Delete(); } catch { }
                _blip = null;
            }
            for (int i = 0; i < _spawnedEntities.Count; i++)
            {
                try { if (_spawnedEntities[i] != null) _spawnedEntities[i].Delete(); } catch { }
            }
            _spawnedEntities.Clear();
        }

        private void CompleteOnce(string fallbackResult)
        {
            if (!CalloutAccepted || CalloutCompleted) return;
            CalloutCompleted = true;
            string result = string.IsNullOrWhiteSpace(ResultText) ? fallbackResult : ResultText;
            TimeSpan duration = DateTime.UtcNow - AcceptedAtUtc;
            if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
            CalloutPackRuntime.PublishCompleted(DisplayName, TypeName, Agency, Zone, duration, result);
            CalloutPackRuntime.Notify("Callout completado", DisplayName + " — " + result + " (" + duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s)", NotificationLevel.Success);
            CalloutPackRuntime.LogInfo("Callout completado: " + TypeName + " -> " + result + " (" + duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s).");
        }
    }
}
