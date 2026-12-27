using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.Dispatch
{
    /// <summary>
    /// Example resource. Generates dispatch calls while the player is on duty, stores them in SQLite
    /// and publishes CallCreatedEvent / CallClosedEvent. Any other resource can close one of its
    /// calls by publishing CallClosedEvent. All settings come from config.json and reload live.
    /// </summary>
    public sealed class DispatchResource : IEcoResource
    {
        private sealed class CallTemplate
        {
            public string Title;
            public string Description;
            public string Priority;
            public string Location;
        }

        private sealed class ActiveCall
        {
            public long CallId;
            public DateTime CloseAtUtc;
        }

        private sealed class ActiveCallout
        {
            public long HistoryId;
            public string CalloutName;
        }

        private readonly List<ActiveCall> _activeCalls = new List<ActiveCall>();
        private readonly List<ActiveCallout> _activeCallouts = new List<ActiveCallout>();
        private readonly Random _random = new Random();

        private List<CallTemplate> _templates = new List<CallTemplate>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private int _minSeconds = 20;
        private int _maxSeconds = 45;
        private int _maxActiveCalls = 3;
        private int _autoCloseSeconds = 60;
        private int _templateCursor;
        private bool _onDuty;
        private DateTime _nextCallAtUtc = DateTime.MaxValue;

        public string ResourceName { get { return "Dispatch"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;

            core.Database.ExecuteScript(LoadSchema());
            int stale = core.Database.Execute(
                "UPDATE dispatch_calls SET status = 'abandoned', outcome = @outcome, closed_at_utc = @now WHERE status = 'open'",
                EcoParams.From(new { outcome = "Core restarted before the call was closed", now = DateTimeOffset.UtcNow }));
            if (stale > 0) core.Log.Info("Closed " + stale + " stale call(s) left open by a previous session.");

            int staleCallouts = core.Database.Execute(
                "UPDATE callout_history SET status = 'abandoned', result = @result, updated_at_utc = @now WHERE status = 'active'",
                EcoParams.From(new { result = "Core restarted before the callout was completed", now = DateTimeOffset.UtcNow }));
            if (staleCallouts > 0) core.Log.Info("Marked " + staleCallouts + " stale callout(s) as abandoned.");

            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<PlayerOnDutyChangedEvent>(OnDutyChanged);
            core.Events.Subscribe<CallClosedEvent>(OnCallClosed);
            core.Events.Subscribe<CalloutStartedEvent>(OnCalloutStarted);
            core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted);

            core.Log.Info("Dispatch ready. Calls are generated while the player is on duty.");
        }

        public void OnUnload()
        {
            if (_config != null) { _config.Reloaded -= OnConfigReloaded; }
            if (_core != null)
                _core.Log.Info("Dispatch unloaded. Open calls stay in the database and are marked as abandoned on the next load.");
            _activeCalls.Clear();
            _activeCallouts.Clear();
        }

        public void OnTick()
        {
            if (!_onDuty || !_enabled) return;

            DateTime now = DateTime.UtcNow;

            // Auto-close calls whose time is up. OnCallClosed updates the database row.
            for (int i = _activeCalls.Count - 1; i >= 0; i--)
            {
                if (now >= _activeCalls[i].CloseAtUtc)
                {
                    long callId = _activeCalls[i].CallId;
                    _activeCalls.RemoveAt(i);
                    _core.Events.Publish(new CallClosedEvent(callId, "Resolved", ResourceName));
                }
            }

            if (now < _nextCallAtUtc) return;

            if (_activeCalls.Count >= _maxActiveCalls)
            {
                _nextCallAtUtc = now.AddSeconds(2);
                return;
            }

            CreateCall(now);
            ScheduleNextCall(now);
        }

        private void OnDutyChanged(PlayerOnDutyChangedEvent evt)
        {
            _onDuty = evt.OnDuty;
            if (_onDuty)
            {
                _nextCallAtUtc = DateTime.UtcNow.AddSeconds(Math.Min(_minSeconds, 5));
                _core.Log.Info("Officer on duty: dispatch queue active.");
            }
            else
            {
                CloseAllActiveCalls("Cancelled (off duty)");
                _nextCallAtUtc = DateTime.MaxValue;
                _core.Log.Info("Officer off duty: dispatch queue paused.");
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (!e.Succeeded) return;
            ApplyConfig();
            _core.Log.Info("Dispatch configuration applied.");
        }

        private void OnCallClosed(CallClosedEvent evt)
        {
            _activeCalls.RemoveAll(delegate(ActiveCall call) { return call.CallId == evt.CallId; });

            int rows = _core.Database.Execute(
                "UPDATE dispatch_calls SET status = 'closed', closed_at_utc = @now, outcome = @outcome, closed_by = @closedBy WHERE call_id = @callId AND status = 'open'",
                EcoParams.From(new
                {
                    now = DateTimeOffset.UtcNow,
                    outcome = evt.Outcome ?? string.Empty,
                    closedBy = evt.ClosedBy ?? string.Empty,
                    callId = evt.CallId
                }));

            if (rows > 0)
                _core.Log.Info("Call #" + evt.CallId + " closed by " + (string.IsNullOrEmpty(evt.ClosedBy) ? "unknown" : evt.ClosedBy) + ": " + evt.Outcome);
        }

        private void OnCalloutStarted(CalloutStartedEvent evt)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string calloutName = evt.CalloutName ?? string.Empty;
            string calloutType = evt.CalloutType ?? string.Empty;
            string agency = evt.Agency ?? string.Empty;
            string zone = evt.Zone ?? string.Empty;
            string location = evt.Location ?? string.Empty;

            long recordId;
            using (IEcoTransaction transaction = _core.Database.BeginTransaction())
            {
                transaction.Execute(
                    "INSERT INTO callout_history (callout_name, callout_type, agency, zone, location, status, started_at_utc, created_at_utc, updated_at_utc) " +
                    "VALUES (@calloutName, @calloutType, @agency, @zone, @location, 'active', @startedAtUtc, @createdAtUtc, @updatedAtUtc)",
                    EcoParams.From(new
                    {
                        calloutName = calloutName,
                        calloutType = calloutType,
                        agency = agency,
                        zone = zone,
                        location = location,
                        startedAtUtc = evt.Timestamp,
                        createdAtUtc = now,
                        updatedAtUtc = now
                    }));
                recordId = transaction.Scalar<long>("SELECT last_insert_rowid()");
                transaction.Commit();
            }

            _activeCallouts.Add(new ActiveCallout { HistoryId = recordId, CalloutName = calloutName });

            _core.Events.Publish(new DispatchRecordCreatedEvent(recordId, "callout", "active", calloutName, agency, zone, string.Empty, 0d));
            _core.Events.Publish(new NotificationEvent(
                "Callout iniciado",
                calloutName + (string.IsNullOrEmpty(agency) ? string.Empty : " (" + agency + (string.IsNullOrEmpty(zone) ? string.Empty : " / " + zone) + ")"),
                NotificationLevel.Info));
            _core.Log.Info("Callout #" + recordId + " started: " + calloutName + " (" + agency + " / " + zone + ").");
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            string calloutName = evt.CalloutName ?? string.Empty;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            long durationMs = (long)Math.Round(evt.Duration.TotalMilliseconds);
            string result = evt.Result ?? string.Empty;

            ActiveCallout active = null;
            for (int i = _activeCallouts.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_activeCallouts[i].CalloutName, calloutName, StringComparison.OrdinalIgnoreCase))
                {
                    active = _activeCallouts[i];
                    _activeCallouts.RemoveAt(i);
                    break;
                }
            }

            long recordId;
            if (active != null)
            {
                recordId = active.HistoryId;
                _core.Database.Execute(
                    "UPDATE callout_history SET status = 'completed', completed_at_utc = @completedAtUtc, duration_ms = @durationMs, result = @result, updated_at_utc = @updatedAtUtc WHERE id = @id",
                    EcoParams.From(new
                    {
                        completedAtUtc = now,
                        durationMs = durationMs,
                        result = result,
                        updatedAtUtc = now,
                        id = recordId
                    }));
            }
            else
            {
                using (IEcoTransaction transaction = _core.Database.BeginTransaction())
                {
                    transaction.Execute(
                        "INSERT INTO callout_history (callout_name, callout_type, agency, zone, location, status, started_at_utc, completed_at_utc, duration_ms, result, created_at_utc, updated_at_utc) " +
                        "VALUES (@calloutName, @calloutType, @agency, @zone, @location, 'completed', @startedAtUtc, @completedAtUtc, @durationMs, @result, @createdAtUtc, @updatedAtUtc)",
                        EcoParams.From(new
                        {
                            calloutName = calloutName,
                            calloutType = evt.CalloutType ?? string.Empty,
                            agency = evt.Agency ?? string.Empty,
                            zone = evt.Zone ?? string.Empty,
                            location = string.Empty,
                            startedAtUtc = evt.Timestamp - evt.Duration,
                            completedAtUtc = now,
                            durationMs = durationMs,
                            result = result,
                            createdAtUtc = now,
                            updatedAtUtc = now
                        }));
                    recordId = transaction.Scalar<long>("SELECT last_insert_rowid()");
                    transaction.Commit();
                }
            }

            _core.Events.Publish(new DispatchRecordCreatedEvent(
                recordId,
                "callout",
                "completed",
                calloutName,
                evt.Agency ?? string.Empty,
                evt.Zone ?? string.Empty,
                result,
                evt.Duration.TotalSeconds));
            _core.Events.Publish(new NotificationEvent(
                "Callout completado",
                calloutName + " — " + (string.IsNullOrWhiteSpace(result) ? "Finalizado" : result) + " (" + evt.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s)",
                NotificationLevel.Success));
            _core.Log.Info("Callout #" + recordId + " completed: " + calloutName + " (" + result + ", " + durationMs + " ms).");
        }

        private void CreateCall(DateTime now)
        {
            CallTemplate template = _templates[_templateCursor % _templates.Count];
            _templateCursor++;

            long callId;
            using (IEcoTransaction transaction = _core.Database.BeginTransaction())
            {
                transaction.Execute(
                    "INSERT INTO dispatch_calls (title, description, priority, location, status, created_at_utc) VALUES (@title, @description, @priority, @location, 'open', @createdAtUtc)",
                    EcoParams.From(new
                    {
                        title = template.Title,
                        description = template.Description,
                        priority = template.Priority,
                        location = template.Location,
                        createdAtUtc = now
                    }));
                callId = transaction.Scalar<long>("SELECT last_insert_rowid()");
                transaction.Commit();
            }

            _activeCalls.Add(new ActiveCall { CallId = callId, CloseAtUtc = now.AddSeconds(_autoCloseSeconds) });
            _core.Events.Publish(new CallCreatedEvent(callId, template.Title, template.Description, template.Priority, template.Location));
            _core.Log.Info("Call #" + callId + " created: " + template.Title + " (" + template.Priority + ").");
        }

        private void CloseAllActiveCalls(string outcome)
        {
            if (_activeCalls.Count == 0) return;

            var ids = new List<long>();
            for (int i = 0; i < _activeCalls.Count; i++) ids.Add(_activeCalls[i].CallId);
            _activeCalls.Clear();

            for (int i = 0; i < ids.Count; i++)
                _core.Events.Publish(new CallClosedEvent(ids[i], outcome, ResourceName));
        }

        private void ScheduleNextCall(DateTime now)
        {
            int min = Math.Min(_minSeconds, _maxSeconds);
            int max = Math.Max(_minSeconds, _maxSeconds);
            int delay = max <= min ? min : _random.Next(min, max + 1);
            _nextCallAtUtc = now.AddSeconds(delay);
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _minSeconds = _config.GetInt("minSecondsBetweenCalls", 20, 0, 3600);
            _maxSeconds = _config.GetInt("maxSecondsBetweenCalls", 45, 0, 3600);
            if (_maxSeconds < _minSeconds) _maxSeconds = _minSeconds;
            _maxActiveCalls = _config.GetInt("maxActiveCalls", 3, 1, 50);
            _autoCloseSeconds = _config.GetInt("autoCloseSeconds", 60, 0, 3600);

            var templates = new List<CallTemplate>();
            IReadOnlyList<IReadOnlyDictionary<string, object>> configured = _config.GetObjectList("callTemplates");
            for (int i = 0; i < configured.Count; i++)
            {
                IReadOnlyDictionary<string, object> item = configured[i];
                string title = ReadString(item, "title");
                if (string.IsNullOrWhiteSpace(title)) continue;
                templates.Add(new CallTemplate
                {
                    Title = title,
                    Description = ReadString(item, "description"),
                    Priority = ReadString(item, "priority"),
                    Location = ReadString(item, "location")
                });
            }

            if (templates.Count == 0)
            {
                templates.Add(new CallTemplate
                {
                    Title = "Officer needs assistance",
                    Description = "An officer is requesting immediate assistance.",
                    Priority = "Code 3",
                    Location = "Strawberry Avenue"
                });
            }
            _templates = templates;
        }

        private static string ReadString(IReadOnlyDictionary<string, object> item, string key)
        {
            object value;
            if (!item.TryGetValue(key, out value) || value == null) return string.Empty;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static string LoadSchema()
        {
            Assembly assembly = typeof(DispatchResource).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream("EcoCore.Resources.Dispatch.Schema.sql"))
            {
                if (stream == null) throw new InvalidOperationException("Embedded resource 'EcoCore.Resources.Dispatch.Schema.sql' was not found.");
                using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
            }
        }
    }
}
