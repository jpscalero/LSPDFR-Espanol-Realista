using System;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;
using LSPD_First_Response.Mod.Callouts;
using Rage;

namespace EcoCore.Resources.EcoExampleCallout
{
    /// <summary>
    /// Simple LSPDFR callout: a suspicious vehicle parked in the configured zone. The display
    /// probability, zone and agency come from config.json (CalloutSettings.Current). On accept
    /// it publishes CalloutStartedEvent and in End it publishes CalloutCompletedEvent with the
    /// duration and result. It completes when the player reaches the scene or when the time limit expires.
    /// </summary>
    [CalloutInfo("Suspicious Vehicle", CalloutProbability.Medium)]
    public sealed class SuspiciousVehicleCallout : Callout
    {
        private const string CalloutTypeName = "SuspiciousVehicle";
        private const string CalloutDisplayName = "Suspicious Vehicle";

        private readonly Random _random = new Random();
        private string _agency = "LSPD";
        private string _zone = "Del Perro";
        private string _location = string.Empty;
        private DateTime _acceptedAtUtc;
        private string _result;
        private bool _accepted;
        private bool _completed;

        public override bool OnBeforeCalloutDisplayed()
        {
            CalloutSettings settings = CalloutSettings.Current;
            _agency = settings.Agency;
            _zone = settings.Zone;
            _result = null;
            _accepted = false;
            _completed = false;
            _location = string.Empty;

            if (!settings.Enabled) return false;

            int roll = _random.Next(0, 100);
            if (roll >= settings.Probability) return false;

            Vector3 position = CalculateCalloutPosition(settings);
            FriendlyName = CalloutDisplayName;
            CalloutMessage = settings.CalloutMessage;
            CalloutAdvisory = "Zona: " + settings.Zone + " | Agencia: " + settings.Agency;
            CalloutPosition = position;

            ILspdfrWorld world = LspdfrBridge.World;
            if (world != null)
            {
                try
                {
                    EcoVector3 positionOnStreet = new EcoVector3(position.X, position.Y, position.Z);
                    _location = world.GetStreetName(positionOnStreet) ?? string.Empty;
                }
                catch
                {
                    _location = string.Empty;
                }
            }

            return base.OnBeforeCalloutDisplayed();
        }

        private Vector3 CalculateCalloutPosition(CalloutSettings settings)
        {
            ILspdfrWorld world = LspdfrBridge.World;
            EcoVector3 origin = world != null ? world.GetPlayerPosition() : new EcoVector3();
            double angle = _random.NextDouble() * Math.PI * 2.0;
            double distance = settings.SpawnRadiusMeters * (0.35 + 0.65 * _random.NextDouble());
            EcoVector3 candidate = new EcoVector3(
                origin.X + Math.Cos(angle) * distance,
                origin.Y + Math.Sin(angle) * distance,
                origin.Z);
            if (world != null)
            {
                try { candidate = world.GetNextPositionOnStreet(candidate); }
                catch { }
            }
            return new Vector3((float)candidate.X, (float)candidate.Y, (float)candidate.Z);
        }

        public override bool OnCalloutAccepted()
        {
            bool accepted = base.OnCalloutAccepted();
            if (!accepted) return false;

            CalloutSettings settings = CalloutSettings.Current;
            _agency = settings.Agency;
            _zone = settings.Zone;
            _accepted = true;
            _completed = false;
            _acceptedAtUtc = DateTime.UtcNow;

            PublishStarted();
            try
            {
                ILspdfrGame game = LspdfrBridge.Game;
                if (game != null)
                {
                    game.PrintToConsole("[EcoExampleCallout] Callout aceptado: " + CalloutDisplayName + " (" + _zone + " / " + _agency + ").");
                    game.ShowNotification("~b~[EcoExampleCallout]~w~ Callout aceptado: " + CalloutDisplayName);
                }
            }
            catch { }

            return true;
        }

        public override void Process()
        {
            base.Process();
            if (!_accepted || _completed) return;

            CalloutSettings settings = CalloutSettings.Current;
            if ((DateTime.UtcNow - _acceptedAtUtc).TotalSeconds >= settings.TimeLimitSeconds)
            {
                _result = "No response (timeout)";
                End();
                return;
            }

            try
            {
                ILspdfrWorld world = LspdfrBridge.World;
                if (world == null) return;

                EcoVector3 playerPosition = world.GetPlayerPosition();
                EcoVector3 target = new EcoVector3(CalloutPosition.X, CalloutPosition.Y, CalloutPosition.Z);
                if (playerPosition.DistanceTo(target) <= settings.CompletionRadiusMeters)
                {
                    _result = "Resolved";
                    End();
                }
            }
            catch
            {
            }
        }

        public override void End()
        {
            try
            {
                base.End();
            }
            finally
            {
                CompleteOnce("Ended");
            }
        }

        private void PublishStarted()
        {
            IEcoEventBus bus = CalloutRuntime.Events;
            if (bus == null) return;
            try
            {
                bus.Publish(new CalloutStartedEvent(CalloutDisplayName, CalloutTypeName, _agency, _zone, _location));
            }
            catch (Exception ex)
            {
                IEcoLogger log = CalloutRuntime.Log;
                if (log != null) log.Warn("No se pudo publicar CalloutStartedEvent: " + ex.Message);
            }
        }

        private void CompleteOnce(string fallbackResult)
        {
            if (!_accepted || _completed) return;
            _completed = true;

            string result = string.IsNullOrWhiteSpace(_result) ? fallbackResult : _result;
            TimeSpan duration = DateTime.UtcNow - _acceptedAtUtc;
            if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;

            try
            {
                IEcoEventBus bus = CalloutRuntime.Events;
                if (bus != null)
                {
                    bus.Publish(new CalloutCompletedEvent(CalloutDisplayName, CalloutTypeName, _agency, _zone, duration, result));
                }
            }
            catch (Exception ex)
            {
                IEcoLogger log = CalloutRuntime.Log;
                if (log != null) log.Warn("No se pudo publicar CalloutCompletedEvent: " + ex.Message);
            }

            try
            {
                ILspdfrGame game = LspdfrBridge.Game;
                if (game != null)
                {
                    game.PrintToConsole("[EcoExampleCallout] Callout completado: " + CalloutDisplayName + " (" + result + ", " +
                        duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s).");
                }
            }
            catch { }
        }
    }
}
