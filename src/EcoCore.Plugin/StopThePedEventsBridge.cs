using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Plugin
{
    /// <summary>
    /// Connects the real StopThePed.API.Events events to EcoCore dialogues using reflection only
    /// (no compile-time reference to StopThePed.dll). Each event is bound to a small compiled lambda
    /// compatible with its real delegate signature, wrapped in try/catch, and removed cleanly on Dispose.
    /// </summary>
    internal sealed class StopThePedEventsBridge : IDisposable
    {
        private static readonly Dictionary<string, string> EventToDialogue = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "callTowTruckEvent", "tow_breakdown_urban" },
            { "callCoronerEvent", "death_forensics_lecr" },
            { "callAmbulancePickupEvent", "ems_minor_assist" },
            { "callTransportEvent", "pol_arrest_miranda" },
            { "performCPREvent", "ems_ped_struck_critical" },
            { "pedArrestedEvent", "pol_arrest_miranda" },
            { "breathalyzerTestEvent", "traffic_dui_drug_check" },
            { "drugSwabTestEvent", "traffic_dui_drug_check" },
            { "performFieldDrugTestEvent", "traffic_dui_drug_check" },
            { "searchVehicleEvent", "evidence_forensic_sci" },
            { "performWeaponSerialCheckEvent", "evidence_forensic_sci" },
            { "askIdEvent", "pol_traffic_stop_check" },
            { "askDriverLicenseEvent", "pol_traffic_stop_check" },
            { "askRegistrationEvent", "pol_traffic_stop_check" },
            { "askInsuranceEvent", "pol_traffic_stop_check" },
            { "stopTrafficEvent", "traffic_control_closure" },
            { "slowDownTrafficEvent", "traffic_control_closure" }
        };

        private readonly Action<IEcoEvent> _publish;
        private readonly Action<string> _log;
        private readonly Action<string, object> _entityCapture;
        private readonly List<KeyValuePair<EventInfo, Delegate>> _bound = new List<KeyValuePair<EventInfo, Delegate>>();
        private readonly HashSet<string> _failedLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DateTime _nextRetryUtc = DateTime.MinValue;
        private bool _disposed;

        public StopThePedEventsBridge(Action<IEcoEvent> publish, Action<string> log, Action<string, object> entityCapture = null)
        {
            _publish = publish;
            _log = log;
            _entityCapture = entityCapture;
        }

        public int BoundCount { get { return _bound.Count; } }
        public List<string> BoundEventNames
        {
            get
            {
                List<string> names = new List<string>();
                for (int i = 0; i < _bound.Count; i++) names.Add(_bound[i].Key.Name);
                return names;
            }
        }

        private static void Warn(Action<string> log, string message)
        {
            if (log != null) { try { log(message); } catch { } }
        }

        private static Type FindStopThePedEventsType()
        {
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Assembly asm = assemblies[i];
                    if (asm == null || !string.Equals(asm.GetName().Name, "StopThePed", StringComparison.OrdinalIgnoreCase)) continue;
                    Type type = asm.GetType("StopThePed.API.Events", false);
                    if (type != null) return type;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Binds all mapped events. Safe to call once; no-op when StopThePed is not loaded yet.</summary>
        public bool Bind()
        {
            if (_disposed) return false;
            Type eventsType = FindStopThePedEventsType();
            if (eventsType == null) return false;
            int already = _bound.Count;
            EventInfo[] events = eventsType.GetEvents(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
            for (int i = 0; i < events.Length; i++)
            {
                EventInfo ev = events[i];
                string dialogueId;
                if (!EventToDialogue.TryGetValue(ev.Name, out dialogueId)) continue;
                if (HasBound(ev.Name)) continue;
                try
                {
                    MethodInfo add = ev.GetAddMethod(true);
                    if (add == null || !add.IsStatic)
                    {
                        LogOnce(ev.Name, "StopThePedEventsBridge: '" + ev.Name + "' no es estatico; se omite.");
                        continue;
                    }
                    Delegate handler = BuildHandler(ev.EventHandlerType, ev.Name);
                    if (handler == null) { LogOnce(ev.Name, "StopThePedEventsBridge: firma no soportada en '" + ev.Name + "'."); continue; }
                    ev.AddEventHandler(null, handler);
                    _bound.Add(new KeyValuePair<EventInfo, Delegate>(ev, handler));
                }
                catch (Exception ex)
                {
                    LogOnce(ev.Name, "StopThePedEventsBridge: no se pudo enlazar '" + ev.Name + "': " + ex.Message);
                }
            }
            if (_bound.Count != already || already == 0)
            {
                List<string> bound = BoundEventNames;
                Warn(_log, "StopThePedEventsBridge: " + bound.Count + "/" + EventToDialogue.Count + " eventos enlazados (" + string.Join(", ", bound.ToArray()) + ").");
            }
            return _bound.Count > 0;
        }

        /// <summary>Retries binding at most once per two seconds (StopThePed may load after EcoCore).</summary>
        public void PollBind()
        {
            if (_disposed || _bound.Count >= EventToDialogue.Count) return;
            DateTime now = DateTime.UtcNow;
            if (now < _nextRetryUtc) return;
            _nextRetryUtc = now.AddSeconds(2d);
            Bind();
        }

        private bool HasBound(string eventName)
        {
            for (int i = 0; i < _bound.Count; i++)
                if (string.Equals(_bound[i].Key.Name, eventName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void LogOnce(string key, string message)
        {
            if (!_failedLogged.Add(key)) return;
            Warn(_log, message);
        }

        private Delegate BuildHandler(Type delegateType, string eventName)
        {
            if (delegateType == null) return null;
            MethodInfo invoke = delegateType.GetMethod("Invoke");
            if (invoke == null) return null;
            ParameterInfo[] parameters = invoke.GetParameters();
            ParameterExpression[] expressions = new ParameterExpression[parameters.Length];
            for (int i = 0; i < parameters.Length; i++) expressions[i] = Expression.Parameter(parameters[i].ParameterType, parameters[i].Name);
            Expression firstArg = parameters.Length > 0 && !parameters[0].ParameterType.IsByRef
                ? (Expression)Expression.Convert(expressions[0], typeof(object))
                : Expression.Constant(null, typeof(object));
            MethodInfo callback = typeof(StopThePedEventsBridge).GetMethod("OnStopThePedEvent", BindingFlags.Instance | BindingFlags.NonPublic);
            Expression body = Expression.Call(Expression.Constant(this), callback, Expression.Constant(eventName), firstArg);
            if (invoke.ReturnType != typeof(void)) body = Expression.Block(body, Expression.Default(invoke.ReturnType));
            return Expression.Lambda(delegateType, body, expressions).Compile();
        }

        private void OnStopThePedEvent(string eventName, object entity)
        {
            try
            {
                if (_disposed) return;
                if (_entityCapture != null)
                {
                    try { _entityCapture(eventName, entity); } catch { }
                }
                string dialogueId;
                if (!EventToDialogue.TryGetValue(eventName, out dialogueId)) return;
                bool pedIsDead = string.Equals(eventName, "callCoronerEvent", StringComparison.OrdinalIgnoreCase);
                if (_publish != null)
                    _publish(new EmergencyDialogueEvent(dialogueId, 0, pedIsDead, new EcoVector3(), false, "StopThePed." + eventName) { Source = "StopThePed" });
            }
            catch (Exception ex)
            {
                Warn(_log, "StopThePedEventsBridge: error en '" + eventName + "': " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = 0; i < _bound.Count; i++)
            {
                try { _bound[i].Key.RemoveEventHandler(null, _bound[i].Value); } catch { }
            }
            _bound.Clear();
        }
    }
}
