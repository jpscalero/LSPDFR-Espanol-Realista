using System;
using EcoCore.API;

namespace EcoCore.Resources.EcoExampleCallout
{
    /// <summary>
    /// Example callout resource. Reads probability, zone and agency from config.json and
    /// registers the LSPDFR callout <see cref="SuspiciousVehicleCallout"/> through
    /// LspdfrBridge.RegisterCallout. Callout instances publish CalloutStartedEvent and
    /// CalloutCompletedEvent on the EcoCore event bus.
    /// </summary>
    public sealed class EcoExampleCalloutResource : IEcoResource
    {
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _registered;
        private DateTime _nextRegisterAttemptUtc = DateTime.MinValue;

        public string ResourceName { get { return "EcoExampleCallout"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;

            CalloutRuntime.Events = core.Events;
            CalloutRuntime.Log = core.Log;

            CalloutSettings.Current = CalloutSettings.FromConfig(_config);
            _config.Reloaded += OnConfigReloaded;
            _registered = false;
            _nextRegisterAttemptUtc = DateTime.MinValue;
            TryRegisterCallout(true);

            CalloutSettings settings = CalloutSettings.Current;
            core.Log.Info("EcoExampleCallout ready. probability=" + settings.Probability + "%, zone=" + settings.Zone + ", agency=" + settings.Agency + ".");
        }

        public void OnUnload()
        {
            if (_config != null)
            {
                try { _config.Reloaded -= OnConfigReloaded; }
                catch { }
            }
            CalloutRuntime.Events = null;
            CalloutRuntime.Log = null;
            if (_core != null) _core.Log.Info("EcoExampleCallout unloaded. LSPDFR no permite anular el registro de un callout; el tipo queda registrado hasta reiniciar.");
        }

        public void OnTick()
        {
            if (_registered || !LspdfrBridge.IsInstalled) return;

            DateTime now = DateTime.UtcNow;
            if (now < _nextRegisterAttemptUtc) return;
            _nextRegisterAttemptUtc = now.AddSeconds(5);
            TryRegisterCallout(false);
        }

        private void TryRegisterCallout(bool announce)
        {
            if (_registered) return;

            if (!LspdfrBridge.IsInstalled)
            {
                if (announce) _core.Log.Warn("LspdfrBridge no está instalado; el callout se registrará cuando el host lo instale.");
                return;
            }

            bool ok = LspdfrBridge.RegisterCallout(typeof(SuspiciousVehicleCallout));
            _registered = ok;
            if (ok)
            {
                _core.Log.Info("Callout 'SuspiciousVehicleCallout' registrado en LSPDFR mediante LspdfrBridge.RegisterCallout.");
            }
            else
            {
                _core.Log.Warn("No se pudo registrar 'SuspiciousVehicleCallout' en LSPDFR; se reintentará en OnTick.");
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (!e.Succeeded) return;
            CalloutSettings.Current = CalloutSettings.FromConfig(_config);
            CalloutSettings settings = CalloutSettings.Current;
            _core.Log.Info("EcoExampleCallout configuration applied: probability=" + settings.Probability + "%, zone=" + settings.Zone + ", agency=" + settings.Agency + ".");
        }
    }
}
