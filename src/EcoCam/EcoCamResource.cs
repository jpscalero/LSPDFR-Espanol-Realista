using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoCam
{
    /// <summary>Bodycam/dashcam metadata recorder with an in-memory circular pre-event buffer flushed to SQLite on activation.</summary>
    public sealed class EcoCamResource : IEcoResource
    {
        private struct BufferPoint
        {
            public DateTime TimestampUtc;
            public EcoVector3 Position;
            public float Speed;
            public string Label;
        }

        private const int LiveFlushBatch = 100;
        private sealed class Recording
        {
            public long Id;
        }
        private Recording _session;
        private Task _writes = Task.FromResult(0);
        private DateTime _lastFlushUtc;
        private int _queuedWrites;
        private readonly object _sync = new object();
        private readonly Queue<BufferPoint> _buffer = new Queue<BufferPoint>();
        private readonly List<BufferPoint> _pendingLive = new List<BufferPoint>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private string _cameraId = "BC-01";
        private string _officer = "1-ADAM-12";
        private EcoKey _toggleKey = EcoKey.F10;
        private int _preEventSeconds = 30;
        private int _sampleIntervalMs = 1000;
        private bool _activateOnSiren = true;
        private bool _activateOnArmed = true;
        private bool _activateOnPanic = true;
        private bool _overlayEnabled = true;
        private bool _recording;
        private string _recordingReason = string.Empty;
        private DateTime _recordingStartedUtc;
        private DateTime _lastSampleUtc = DateTime.MinValue;
        private DateTime _panicUntilUtc = DateTime.MinValue;
        private DateTime _nextTriggerUtc = DateTime.MinValue;
        private DateTime _nextOverlayUtc = DateTime.MinValue;
        private string _overlayText = string.Empty;

        public string ResourceName { get { return "EcoCam"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public bool IsRecording { get { lock (_sync) return _recording; } }
        public long ActiveRecordingId { get { lock (_sync) return _session == null ? 0 : Interlocked.Read(ref _session.Id); } }
        public string ActiveReason { get { lock (_sync) return _recordingReason; } }
        public int BufferedPointCount { get { lock (_sync) return _buffer.Count; } }
        public DateTime RecordingStartedUtc { get { lock (_sync) return _recordingStartedUtc; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            ApplyConfig();
            // Escalonamiento inicial: no muestrear en el primer tick (JIT/nativas) sin retrasar la grabacion.
            _lastSampleUtc = DateTime.UtcNow;
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<UnitStatusChangedEvent>(OnUnitStatusChanged);
            core.Log.Info("EcoCam ready (camera " + _cameraId + ", pre-event buffer " + _preEventSeconds + " s).");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            try
            {
                lock (_sync) { if (_recording) StopRecordingLocked("unload"); }
                _writes.Wait();
            }
            catch { }
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                DateTime now = DateTime.UtcNow;
                lock (_sync)
                {
                    if ((now - _lastSampleUtc).TotalMilliseconds >= _sampleIntervalMs)
                    {
                        AddSampleLocked(now);
                        _lastSampleUtc = now;
                    }
                }

                if (_toggleKey != EcoKey.None && LspdfrBridge.IsKeyPressed(_toggleKey))
                {
                    lock (_sync)
                    {
                        if (_recording) StopRecordingLocked("manual");
                        else StartRecordingLocked("manual", now);
                    }
                    _nextTriggerUtc = DateTime.MinValue;
                }
                else if (now >= _nextTriggerUtc)
                {
                    // Trigger checks (siren/armed/panic natives) are throttled to about 1.6 Hz instead of every frame.
                    UpdateAutomaticTriggers(now);
                }

                if (_overlayEnabled && IsRecording)
                {
                    if (now >= _nextOverlayUtc)
                    {
                        _nextOverlayUtc = now.AddMilliseconds(500);
                        _overlayText = "REC " + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC | " + _cameraId + " | " + _officer;
                    }
                    LspdfrBridge.DrawHudText("EcoCam", _overlayText, 0.02f, 0.09f, 0.36f);
                }
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoCam tick: " + ex.Message);
            }
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _cameraId = _config.GetString("cameraId", "BC-01");
            _officer = _config.GetString("officer", "1-ADAM-12");
            _toggleKey = EcoKeys.Parse(_config.GetString("toggleKey", "F10"), EcoKey.F10);
            _preEventSeconds = _config.GetInt("preEventBufferSeconds", 30, 1, 600);
            _sampleIntervalMs = _config.GetInt("sampleIntervalMs", 1000, 1, 60000);
            _activateOnSiren = _config.GetBool("activateOnSiren", true);
            _activateOnArmed = _config.GetBool("activateOnArmed", true);
            _activateOnPanic = _config.GetBool("activateOnPanic", true);
            _overlayEnabled = _config.GetBool("overlayEnabled", true);
            lock (_sync) { TrimBufferLocked(); }
        }

        private void AddSampleLocked(DateTime now)
        {
            EcoVector3 position = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3();
            float speed = LspdfrBridge.GetPlayerVehicleSpeedMps();
            BufferPoint point = new BufferPoint { TimestampUtc = now, Position = position, Speed = speed, Label = _recording ? "live" : "pre_event" };
            if (_recording)
            {
                _pendingLive.Add(point);
                if (_pendingLive.Count >= LiveFlushBatch || (now-_lastFlushUtc).TotalSeconds >= 5) FlushPendingLiveLocked();
            }
            else
            {
                _buffer.Enqueue(point);
                TrimBufferLocked();
            }
        }

        private void TrimBufferLocked()
        {
            int maxPoints = Math.Min(2000, Math.Max(2, (int)Math.Ceiling(_preEventSeconds * 1000d / Math.Max(1, _sampleIntervalMs)) + 2));
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-_preEventSeconds);
            while (_buffer.Count > 0 && (_buffer.Count > maxPoints || _buffer.Peek().TimestampUtc < cutoff)) _buffer.Dequeue();
        }

        private void UpdateAutomaticTriggers(DateTime now)
        {
            bool siren = _activateOnSiren && (LspdfrBridge.IsPlayerVehicleSirenOn || LspdfrBridge.ArePlayerVehicleLightsOn);
            bool armed = _activateOnArmed && LspdfrBridge.IsPlayerArmed;
            bool panic = _activateOnPanic && now <= _panicUntilUtc;
            bool changed = false;
            lock (_sync)
            {
                if (!_recording)
                {
                    if (panic) { StartRecordingLocked("panic", now); changed = true; }
                    else if (siren) { StartRecordingLocked("siren", now); changed = true; }
                    else if (armed) { StartRecordingLocked("armed", now); changed = true; }
                }
                else if (string.Equals(_recordingReason, "siren", StringComparison.OrdinalIgnoreCase) && !siren) { StopRecordingLocked("auto_end"); changed = true; }
                else if (string.Equals(_recordingReason, "armed", StringComparison.OrdinalIgnoreCase) && !armed) { StopRecordingLocked("auto_end"); changed = true; }
                else if (string.Equals(_recordingReason, "panic", StringComparison.OrdinalIgnoreCase) && !panic) { StopRecordingLocked("auto_end"); changed = true; }
            }
            // After a state change, re-check on the next tick so auto start/stop reacts at once; otherwise 4 Hz.
            _nextTriggerUtc = changed ? DateTime.MinValue : now.AddMilliseconds(600);
        }

        private void OnUnitStatusChanged(UnitStatusChangedEvent evt)
        {
            if (!_enabled || evt == null) return;
            if (string.Equals(evt.StatusCode, "10-99", StringComparison.OrdinalIgnoreCase) || string.Equals(evt.Status, "Panic", StringComparison.OrdinalIgnoreCase))
            {
                lock (_sync) { _panicUntilUtc = DateTime.UtcNow.AddSeconds(15); }
                if (_core != null) _core.Log.Warn("EcoCam: señal 10-99 recibida; activación de emergencia preparada.");
            }
        }

        private void StartRecordingLocked(string reason, DateTime now)
        {
            if (_recording) return;
            Recording session = new Recording();
            BufferPoint[] before = _buffer.ToArray();
            string camera = _cameraId, officer = _officer;
            int seconds = _preEventSeconds;
            EnqueueWrite(delegate {
                using (IEcoTransaction tx = _core.Database.BeginTransaction())
                {
                    tx.Execute("INSERT INTO cam_recordings (camera_id, officer, reason, status, pre_buffer_seconds, started_at_utc) VALUES (@cameraId, @officer, @reason, 'recording', @preBuffer, @now)",
                        EcoParams.From(new { cameraId=camera, officer, reason, preBuffer=seconds, now }));
                    long id=tx.Scalar<long>("SELECT last_insert_rowid()");
                    foreach (BufferPoint point in before) InsertTimelineLockedTx(tx,id,"pre_event",point.Label,point);
                    tx.Commit();
                    Interlocked.Exchange(ref session.Id,id);
                }
            });
            int flushed = _buffer.Count;
            _buffer.Clear();
            _pendingLive.Clear();
            _recording = true;
            _session = session;
            _lastFlushUtc = now;
            _recordingReason = reason ?? string.Empty;
            _recordingStartedUtc = now;
            _core.Events.Publish(new BodycamStateChangedEvent(_cameraId, true, _recordingReason, _officer));
            _core.Log.Info("EcoCam grabación iniciada (" + reason + ", " + flushed + " puntos pre-evento en cola).");
        }

        private void StopRecordingLocked(string reason)
        {
            if (!_recording) return;
            Recording session = _session;
            DateTime now = DateTime.UtcNow;
            FlushPendingLiveLocked();
            _recording = false;
            _session = null;
            _recordingReason = string.Empty;
            EnqueueWrite(delegate {
                long id=Interlocked.Read(ref session.Id);
                if (id>0) _core.Database.Execute("UPDATE cam_recordings SET status = 'completed', ended_at_utc = @now WHERE id = @id", EcoParams.From(new { now, id }));
            });
            if (_core != null)
            {
                _core.Events.Publish(new BodycamStateChangedEvent(_cameraId, false, reason ?? string.Empty, _officer));
                _core.Log.Info("EcoCam grabación finalizada (" + reason + ").");
            }
        }

        /// <summary>Writes buffered live samples in one small transaction to keep OnTick under budget.</summary>
        private void FlushPendingLiveLocked()
        {
            if (_pendingLive.Count == 0) return;
            Recording session=_session;
            BufferPoint[] batch=_pendingLive.ToArray();
            _pendingLive.Clear();
            _lastFlushUtc=DateTime.UtcNow;
            EnqueueWrite(delegate {
                long id=Interlocked.Read(ref session.Id);
                if (id<=0) return;
                using (IEcoTransaction tx=_core.Database.BeginTransaction())
                {
                    foreach (BufferPoint point in batch) InsertTimelineLockedTx(tx,id,"live","sample",point);
                    tx.Commit();
                }
            });
        }

        private void EnqueueWrite(Action action)
        {
            Interlocked.Increment(ref _queuedWrites);
            _writes=_writes.ContinueWith(delegate {
                try { action(); }
                catch (Exception ex) { _core.Log.Warn("EcoCam escritura: "+ex.Message); }
                finally { Interlocked.Decrement(ref _queuedWrites); }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        private static void InsertTimelineLockedTx(IEcoTransaction tx, long recordingId, string eventType, string label, BufferPoint point)
        {
            tx.Execute("INSERT INTO cam_timeline_events (recording_id, event_type, label, position_x, position_y, position_z, speed_mps, occurred_at_utc) VALUES (@recordingId, @eventType, @label, @x, @y, @z, @speed, @occurred)",
                EcoParams.From(new { recordingId = recordingId, eventType = eventType, label = label ?? string.Empty, x = point.Position.X, y = point.Position.Y, z = point.Position.Z, speed = point.Speed, occurred = point.TimestampUtc }));
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS cam_recordings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    camera_id TEXT,
    officer TEXT,
    reason TEXT,
    status TEXT NOT NULL DEFAULT 'recording',
    pre_buffer_seconds INTEGER NOT NULL DEFAULT 30,
    started_at_utc TEXT NOT NULL,
    ended_at_utc TEXT
);
CREATE TABLE IF NOT EXISTS cam_timeline_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    recording_id INTEGER NOT NULL,
    event_type TEXT,
    label TEXT,
    position_x REAL,
    position_y REAL,
    position_z REAL,
    speed_mps REAL,
    occurred_at_utc TEXT NOT NULL,
    payload TEXT
);
";
    }
}
