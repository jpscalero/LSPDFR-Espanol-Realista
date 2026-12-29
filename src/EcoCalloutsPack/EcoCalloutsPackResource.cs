using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoCalloutsPack
{
    /// <summary>Loads templates/config and registers the four playable callouts with LSPDFR through LspdfrBridge.</summary>
    public sealed class EcoCalloutsPackResource : IEcoResource
    {
        private readonly Type[] _injectedTypes;
        private Type[] _resolvedTypes;
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _registered;
        private DateTime _nextRetryUtc = DateTime.MinValue;
        private IDisposable _dutySubscription;

        public EcoCalloutsPackResource()
        {
        }

        /// <summary>Creates the resource with an explicit callout type list (used by tests and custom packs).</summary>
        public EcoCalloutsPackResource(IEnumerable<Type> calloutTypes)
        {
            _injectedTypes = calloutTypes != null ? new List<Type>(calloutTypes).ToArray() : new Type[0];
        }

        public string ResourceName { get { return "EcoCalloutsPack"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public bool CalloutsRegistered { get { return _registered; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            CalloutPackRuntime.Configure(core, core.ResourceDirectory);
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            _dutySubscription=core.Events.Subscribe<PlayerOnDutyChangedEvent>(e => {
                if (e.OnDuty && !_registered) _nextRetryUtc=DateTime.MinValue;
            });
            RegisterCallouts();
            core.Log.Info("EcoCalloutsPack ready (4 callout types; registrados: " + _registered + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            if (_dutySubscription != null) _dutySubscription.Dispose();
            CalloutPackRuntime.Clear();
        }

        public void OnTick()
        {
            if (_registered) return;
            DateTime now = DateTime.UtcNow;
            if (now < _nextRetryUtc) return;
            _nextRetryUtc = now.AddSeconds(5);
            RegisterCallouts();
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) CalloutPackRuntime.Configure(_core, _core.ResourceDirectory);
        }

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (evt == null) return;
            if (!string.Equals(evt.Command, "callout", StringComparison.OrdinalIgnoreCase)) return;
            EcoOutput.Print("[EcoCalloutsPack] Callouts: BoloVehicleCallout, DomesticDisturbanceCallout, SuspectedDuiCallout, CrimeSceneEvidenceCallout | registrados en LSPDFR: " + _registered);
        }

        private Type[] GetCalloutTypes()
        {
            if (_injectedTypes != null) return _injectedTypes;
            return ResolveDefaultCalloutTypes();
        }

        // Kept in its own non-inlined method: the real callout types reference Rage types, and this
        // keeps the resource loadable outside the game runtime (e.g. in unit tests).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private Type[] ResolveDefaultCalloutTypes()
        {
            if (_resolvedTypes == null)
            {
                _resolvedTypes = new[]
                {
                    typeof(BoloVehicleCallout), typeof(DomesticDisturbanceCallout), typeof(SuspectedDuiCallout), typeof(CrimeSceneEvidenceCallout)
                };
            }
            return _resolvedTypes;
        }

        private void RegisterCallouts()
        {
            if (!LspdfrBridge.IsInstalled) return;
            bool all = true;
            Type[] types;
            try { types = GetCalloutTypes(); }
            catch (Exception ex)
            {
                _registered = false;
                if (_core != null) _core.Log.Warn("No se pudieron resolver los callouts (¿RagePluginHook no disponible?): " + ex.Message);
                return;
            }
            for (int i = 0; i < types.Length; i++)
            {
                try
                {
                    if (!LspdfrBridge.RegisterCallout(types[i]))
                    {
                        all = false;
                        if (_core != null) _core.Log.Warn("No se pudo registrar el callout " + types[i].Name + ".");
                    }
                }
                catch (Exception ex)
                {
                    all = false;
                    if (_core != null) _core.Log.Warn("Error registrando " + types[i].Name + ": " + ex.Message);
                }
            }
            _registered = all && types.Length > 0;
            if (_registered && _core != null) _core.Log.Info(types.Length + " callouts registrados en LSPDFR.");
        }
    }
}
