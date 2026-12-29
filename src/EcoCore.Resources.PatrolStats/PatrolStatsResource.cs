using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.PatrolStats
{
    /// <summary>
    /// Example resource. Consumes the events published by Dispatch and by the host (no direct
    /// reference to those resources) and records them in its own SQLite tables.
    /// </summary>
    public sealed class PatrolStatsResource : IEcoResource
    {
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _recordWantedChanges = true;
        private int _highWantedThreshold = 3;
        private bool _announceHighWanted = true;
        private int _maxWantedLogRows = 500;
        private bool _recordNotifications = true;
        private DateTime _lastTrimUtc = DateTime.MinValue;
        private int _trimRunning;
        private Task _trimTask = Task.FromResult(0);

        public string ResourceName { get { return "PatrolStats"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;

            core.Database.ExecuteScript(LoadSchema());
            ApplyConfig();

            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<CallCreatedEvent>(OnCallCreated);
            core.Events.Subscribe<CallClosedEvent>(OnCallClosed);
            core.Events.Subscribe<PlayerWantedLevelChangedEvent>(OnWantedLevelChanged);
            core.Events.Subscribe<CalloutStartedEvent>(OnCalloutStarted);
            core.Events.Subscribe<CalloutCompletedEvent>(OnCalloutCompleted);
            core.Events.Subscribe<DispatchRecordCreatedEvent>(OnDispatchRecordCreated);
            core.Events.Subscribe<NotificationEvent>(OnNotification);

            core.Log.Info("PatrolStats ready.");
        }

        public void OnUnload()
        {
            if (_config != null) { _config.Reloaded -= OnConfigReloaded; }
            try { _trimTask.Wait(1000); } catch { }
            if (_core != null) _core.Log.Info("PatrolStats unloaded.");
        }

        public void OnTick()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastTrimUtc).TotalSeconds < 30) return;
            _lastTrimUtc = now;
            // Trimming runs on a worker so SQLite never blocks the game thread.
            if (Interlocked.CompareExchange(ref _trimRunning, 1, 0) != 0) return;
            _trimTask = Task.Run(delegate
            {
                try { TrimWantedLog(); }
                catch (Exception ex) { if (_core != null) _core.Log.Debug("PatrolStats trim: " + ex.Message); }
                finally { Interlocked.Exchange(ref _trimRunning, 0); }
            });
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (!e.Succeeded) return;
            ApplyConfig();
            _core.Log.Info("PatrolStats configuration applied.");
        }

        private void OnCallCreated(CallCreatedEvent evt)
        {
            _core.Database.Execute(
                "INSERT INTO patrol_calls (call_id, title, priority, location, created_at_utc) VALUES (@callId, @title, @priority, @location, @createdAtUtc) " +
                "ON CONFLICT(call_id) DO UPDATE SET title = excluded.title, priority = excluded.priority, location = excluded.location",
                EcoParams.From(new
                {
                    callId = evt.CallId,
                    title = evt.Title ?? string.Empty,
                    priority = evt.Priority ?? string.Empty,
                    location = evt.Location ?? string.Empty,
                    createdAtUtc = evt.Timestamp
                }));

            _core.Log.Info("Recorded new call #" + evt.CallId + ": " + evt.Title + ".");
        }

        private void OnCallClosed(CallClosedEvent evt)
        {
            _core.Database.Execute(
                "INSERT INTO patrol_calls (call_id, closed_at_utc, outcome, closed_by) VALUES (@callId, @now, @outcome, @closedBy) " +
                "ON CONFLICT(call_id) DO UPDATE SET closed_at_utc = excluded.closed_at_utc, outcome = excluded.outcome, closed_by = excluded.closed_by",
                EcoParams.From(new
                {
                    callId = evt.CallId,
                    now = DateTimeOffset.UtcNow,
                    outcome = evt.Outcome ?? string.Empty,
                    closedBy = evt.ClosedBy ?? string.Empty
                }));

            long closedCalls = _core.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_calls WHERE closed_at_utc IS NOT NULL");
            _core.Log.Info("Call #" + evt.CallId + " closed (" + evt.Outcome + "). Closed calls on record: " + closedCalls + ".");
        }

        private void OnWantedLevelChanged(PlayerWantedLevelChangedEvent evt)
        {
            if (!_recordWantedChanges || evt.PreviousLevel == evt.CurrentLevel) return;

            _core.Database.Execute(
                "INSERT INTO patrol_wanted_log (previous_level, current_level, changed_at_utc) VALUES (@previousLevel, @currentLevel, @changedAtUtc)",
                EcoParams.From(new
                {
                    previousLevel = evt.PreviousLevel,
                    currentLevel = evt.CurrentLevel,
                    changedAtUtc = evt.Timestamp
                }));

            if (_announceHighWanted && evt.CurrentLevel >= _highWantedThreshold)
                _core.Log.Warn("Player wanted level reached " + evt.CurrentLevel + " (threshold " + _highWantedThreshold + ").");
        }

        private void OnCalloutStarted(CalloutStartedEvent evt)
        {
            _core.Database.Execute(
                "INSERT INTO patrol_callouts (callout_name, callout_type, agency, zone, location, status, started_at_utc) " +
                "VALUES (@calloutName, @calloutType, @agency, @zone, @location, 'active', @startedAtUtc)",
                EcoParams.From(new
                {
                    calloutName = evt.CalloutName ?? string.Empty,
                    calloutType = evt.CalloutType ?? string.Empty,
                    agency = evt.Agency ?? string.Empty,
                    zone = evt.Zone ?? string.Empty,
                    location = evt.Location ?? string.Empty,
                    startedAtUtc = evt.Timestamp
                }));

            _core.Log.Info("Recorded callout started: " + evt.CalloutName + " (" + evt.Agency + " / " + evt.Zone + ").");
        }

        private void OnCalloutCompleted(CalloutCompletedEvent evt)
        {
            long durationMs = (long)Math.Round(evt.Duration.TotalMilliseconds);
            string result = evt.Result ?? string.Empty;
            DateTimeOffset now = DateTimeOffset.UtcNow;

            int updated = _core.Database.Execute(
                "UPDATE patrol_callouts SET status = 'completed', completed_at_utc = @completedAtUtc, duration_ms = @durationMs, result = @result " +
                "WHERE id = (SELECT id FROM patrol_callouts WHERE callout_name = @calloutName AND status = 'active' ORDER BY id DESC LIMIT 1)",
                EcoParams.From(new
                {
                    completedAtUtc = now,
                    durationMs = durationMs,
                    result = result,
                    calloutName = evt.CalloutName ?? string.Empty
                }));

            if (updated == 0)
            {
                _core.Database.Execute(
                    "INSERT INTO patrol_callouts (callout_name, callout_type, agency, zone, location, status, started_at_utc, completed_at_utc, duration_ms, result) " +
                    "VALUES (@calloutName, @calloutType, @agency, @zone, @location, 'completed', @startedAtUtc, @completedAtUtc, @durationMs, @result)",
                    EcoParams.From(new
                    {
                        calloutName = evt.CalloutName ?? string.Empty,
                        calloutType = evt.CalloutType ?? string.Empty,
                        agency = evt.Agency ?? string.Empty,
                        zone = evt.Zone ?? string.Empty,
                        location = string.Empty,
                        startedAtUtc = evt.Timestamp - evt.Duration,
                        completedAtUtc = now,
                        durationMs = durationMs,
                        result = result
                    }));
            }

            _core.Log.Info("Recorded callout completed: " + evt.CalloutName + " (" + result + ", " + durationMs + " ms).");
        }

        private void OnDispatchRecordCreated(DispatchRecordCreatedEvent evt)
        {
            _core.Database.Execute(
                "INSERT INTO patrol_dispatch_records (record_id, record_type, status, title, agency, zone, result, duration_ms, updated_at_utc) " +
                "VALUES (@recordId, @recordType, @status, @title, @agency, @zone, @result, @durationMs, @updatedAtUtc) " +
                "ON CONFLICT(record_id) DO UPDATE SET record_type = excluded.record_type, status = excluded.status, title = excluded.title, " +
                "agency = excluded.agency, zone = excluded.zone, result = excluded.result, duration_ms = excluded.duration_ms, updated_at_utc = excluded.updated_at_utc",
                EcoParams.From(new
                {
                    recordId = evt.RecordId,
                    recordType = evt.RecordType ?? string.Empty,
                    status = evt.Status ?? string.Empty,
                    title = evt.Title ?? string.Empty,
                    agency = evt.Agency ?? string.Empty,
                    zone = evt.Zone ?? string.Empty,
                    result = evt.Result ?? string.Empty,
                    durationMs = (long)Math.Round(evt.DurationSeconds * 1000d),
                    updatedAtUtc = DateTimeOffset.UtcNow
                }));

            _core.Log.Info("Recorded dispatch record #" + evt.RecordId + " (" + evt.RecordType + ", " + evt.Status + "): " + evt.Title + ".");
        }

        private void OnNotification(NotificationEvent evt)
        {
            if (!_recordNotifications) return;

            _core.Database.Execute(
                "INSERT INTO patrol_notifications (level, title, message, created_at_utc) VALUES (@level, @title, @message, @createdAtUtc)",
                EcoParams.From(new
                {
                    level = evt.Level.ToString(),
                    title = evt.Title ?? string.Empty,
                    message = evt.Message ?? string.Empty,
                    createdAtUtc = evt.Timestamp
                }));
        }

        private void TrimWantedLog()
        {
            if (!_recordWantedChanges || _maxWantedLogRows <= 0) return;

            long count = _core.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_wanted_log");
            if (count <= _maxWantedLogRows) return;

            int removed = _core.Database.Execute(
                "DELETE FROM patrol_wanted_log WHERE id NOT IN (SELECT id FROM patrol_wanted_log ORDER BY id DESC LIMIT @maxRows)",
                EcoParams.From(new { maxRows = _maxWantedLogRows }));

            if (removed > 0) _core.Log.Debug("Trimmed " + removed + " old wanted-level log row(s).");
        }

        private void ApplyConfig()
        {
            _recordWantedChanges = _config.GetBool("recordWantedChanges", true);
            _highWantedThreshold = _config.GetInt("highWantedThreshold", 3, 0, 5);
            _announceHighWanted = _config.GetBool("announceHighWanted", true);
            _maxWantedLogRows = _config.GetInt("maxWantedLogRows", 500, 10, 100000);
            _recordNotifications = _config.GetBool("recordNotifications", true);
        }

        private static string LoadSchema()
        {
            Assembly assembly = typeof(PatrolStatsResource).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream("EcoCore.Resources.PatrolStats.Schema.sql"))
            {
                if (stream == null) throw new InvalidOperationException("Embedded resource 'EcoCore.Resources.PatrolStats.Schema.sql' was not found.");
                using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
            }
        }
    }
}
