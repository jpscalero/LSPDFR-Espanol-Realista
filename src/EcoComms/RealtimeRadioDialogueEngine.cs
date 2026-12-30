using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoComms
{
    /// <summary>
    /// Asynchronous two-way / multi-party real-time police radio session engine.
    /// - Enforces strict <= 180s (3 min) hard cap and closing phase before timeout.
    /// - Synthesizes turn k+1 on a worker thread while turn k plays (zero OnTick stall).
    /// - Never leaves an agent talking alone: every ambient opener or status/player transmission gets a reply.
    /// </summary>
    public sealed class RealtimeRadioDialogueEngine : IDisposable
    {
        private sealed class PreparedTurn
        {
            public long SessionId;
            public int TurnIndex;
            public RealtimeTurnSpec Spec;
            public string WavPath;
            public int DurationMs;
        }

        private readonly object _sync = new object();
        private readonly IEcoCore _core;
        private readonly CommsPiperClient _piper;
        private readonly RealtimePoliceDialogues _brain;
        private readonly ConcurrentQueue<PreparedTurn> _readyTurns = new ConcurrentQueue<PreparedTurn>();
        private readonly Random _rng = new Random(907);

        private int _maxDurationSeconds = 180;
        private int _maxTurns = 8;
        private volatile bool _disposed;
        private long _sessionSeq;
        private long _activeSessionId;
        private DateTime _sessionStartUtc = DateTime.MinValue;
        private DateTime _hardDeadlineUtc = DateTime.MinValue;
        private DateTime _nextPlayUtc = DateTime.MinValue;
        private bool _sessionFinishedAdding;
        private int _activeDurationCapSeconds = 180;
        private int _playedTurnsCount;

        public RealtimeRadioDialogueEngine(IEcoCore core, CommsPiperClient piper, RealtimePoliceDialogues brain, int maxDurationSeconds = 180, int maxTurns = 8)
        {
            _core = core;
            _piper = piper;
            _brain = brain ?? throw new ArgumentNullException("brain");
            ConfigureLimits(maxDurationSeconds, maxTurns);
        }

        public bool IsActive
        {
            get
            {
                lock (_sync)
                {
                    if (_activeSessionId == 0) return false;
                    if (DateTime.UtcNow >= _hardDeadlineUtc) return false;
                    return !_sessionFinishedAdding || _readyTurns.Count > 0 || DateTime.UtcNow < _nextPlayUtc;
                }
            }
        }

        public int MaxDurationSeconds { get { return _maxDurationSeconds; } }
        public int MaxTurns { get { return _maxTurns; } }
        public long ActiveSessionId { get { lock (_sync) return _activeSessionId; } }
        public int PlayedTurnsCount { get { lock (_sync) return _playedTurnsCount; } }

        public void ConfigureLimits(int maxDurationSeconds, int maxTurns)
        {
            // Enforce hard 3-minute (180 s) ceiling regardless of config edits.
            _maxDurationSeconds = Math.Max(15, Math.Min(180, maxDurationSeconds));
            _maxTurns = Math.Max(2, Math.Min(12, maxTurns));
        }

        /// <summary>Starts a live interactive session with optional pre-recorded opener WAV.</summary>
        public long StartConversation(
            RadioSceneContext ctx, string[] roleSequence,
            string prerecordedOpenerPath = null, int prerecordedDurationMs = 0, string prerecordedDsp = null, string prerecordedService = null)
        {
            if (_disposed || ctx == null || roleSequence == null || roleSequence.Length < 2) return 0;

            long sid;
            DateTime startUtc = DateTime.UtcNow;
            lock (_sync)
            {
                if (_activeSessionId != 0 && startUtc < _nextPlayUtc && !_sessionFinishedAdding)
                    return 0; // Respect active live conversation unless stopped by Critical barge-in.

                ClearQueueLocked();
                sid = ++_sessionSeq;
                _activeSessionId = sid;
                _sessionStartUtc = startUtc;
                _activeDurationCapSeconds = _maxDurationSeconds;
                _hardDeadlineUtc = startUtc.AddSeconds(_activeDurationCapSeconds);
                _nextPlayUtc = startUtc;
                _sessionFinishedAdding = false;
                _playedTurnsCount = 0;
            }

            List<string> roles = new List<string>(roleSequence);
            while (roles.Count > _maxTurns) roles.RemoveAt(roles.Count - 1);

            PublishStarted(sid, ctx);

            ThreadPool.QueueUserWorkItem(delegate
            {
                ProduceConversationWorker(sid, ctx, roles, startUtc, prerecordedOpenerPath, prerecordedDurationMs, prerecordedDsp, prerecordedService);
            });
            return sid;
        }

        private void PublishStarted(long sid, RadioSceneContext ctx)
        {
            try
            {
                if (_core != null && _core.Events != null)
                    _core.Events.Publish(new RadioDialogueStartedEvent(sid, ctx.Topic ?? "patrulla", ctx.Corp ?? "CNP", ctx.PlayerCallsign ?? "Z-104", ctx.CentralName ?? "Sala 091"));
            }
            catch { }
        }

        private void PersistAndPublishTurn(long sid, PreparedTurn turn)
        {
            try
            {
                if (_core == null || turn == null || turn.Spec == null) return;
                if (_core.Events != null)
                    _core.Events.Publish(new RadioDialogueTurnEvent(sid, turn.TurnIndex, turn.Spec.Role, turn.Spec.SpeakerTag, turn.Spec.Service, turn.Spec.Text, turn.DurationMs));
                if (_core.Database != null)
                {
                    _core.Database.Execute(
                        @"INSERT INTO radio_dialogue_log (session_id, turn_index, speaker_role, speaker_tag, service, text_es, duration_ms, created_at_utc)
                          VALUES (@sid, @idx, @role, @tag, @svc, @txt, @dur, @now)",
                        EcoParams.From(new
                        {
                            sid = sid,
                            idx = turn.TurnIndex,
                            role = turn.Spec.Role ?? string.Empty,
                            tag = turn.Spec.SpeakerTag ?? string.Empty,
                            svc = turn.Spec.Service ?? string.Empty,
                            txt = turn.Spec.Text ?? string.Empty,
                            dur = turn.DurationMs,
                            now = DateTimeOffset.UtcNow
                        }));
                }
            }
            catch { }
        }

        private void ProduceConversationWorker(
            long sid, RadioSceneContext ctx, List<string> roles, DateTime startUtc,
            string prerecordedOpenerPath, int prerecordedDurationMs, string prerecordedDsp, string prerecordedService)
        {
            List<RealtimeTurnSpec> history = new List<RealtimeTurnSpec>();
            try
            {
                int closingThresholdSeconds = Math.Max(15, _activeDurationCapSeconds - 28);
                int cumulativeAudioMs = 0;

                for (int i = 0; i < roles.Count; i++)
                {
                    if (_disposed) break;
                    lock (_sync) { if (_activeSessionId != sid) break; }

                    DateTime now = DateTime.UtcNow;
                    double wallElapsed = (now - startUtc).TotalSeconds;
                    double plannedElapsed = Math.Max(wallElapsed, cumulativeAudioMs / 1000.0);
                    if (now >= _hardDeadlineUtc || plannedElapsed >= _activeDurationCapSeconds - 4)
                        break;

                    bool closing = (plannedElapsed >= closingThresholdSeconds) || (i == roles.Count - 1);
                    RealtimeTurnSpec spec = RealtimePoliceDialogues.BuildVoiceProfileForRole(roles[i], ctx);

                    if (i == 0 && !string.IsNullOrWhiteSpace(prerecordedOpenerPath) && File.Exists(prerecordedOpenerPath))
                    {
                        spec.PrerecordedPath = prerecordedOpenerPath;
                        spec.PrerecordedDurationMs = Math.Max(800, prerecordedDurationMs > 0 ? prerecordedDurationMs : CommsPiperClient.ReadWavDurationMs(prerecordedOpenerPath, ctx.AmbientOpenerText));
                        spec.DspProfile = string.IsNullOrWhiteSpace(prerecordedDsp) ? spec.DspProfile : prerecordedDsp;
                        spec.Service = string.IsNullOrWhiteSpace(prerecordedService) ? spec.Service : prerecordedService;
                        spec.Text = string.IsNullOrWhiteSpace(ctx.AmbientOpenerText) ? "Unidad comunicando novedad por emisora." : ctx.AmbientOpenerText;
                        history.Add(spec);

                        _readyTurns.Enqueue(new PreparedTurn
                        {
                            SessionId = sid,
                            TurnIndex = 0,
                            Spec = spec,
                            WavPath = prerecordedOpenerPath,
                            DurationMs = spec.PrerecordedDurationMs
                        });
                        cumulativeAudioMs += spec.PrerecordedDurationMs + spec.PauseAfterMs;
                        continue;
                    }

                    spec.Text = _brain.NextTurnText(ctx, history, spec.Role, closing, i, _rng);
                    history.Add(spec);

                    string wavPath = null;
                    int durationMs = 0;
                    if (_piper != null)
                    {
                        string err;
                        wavPath = _piper.Synthesize(spec.Text, spec.VoiceModel, spec.VoiceSpeaker, spec.SpeechRate, out durationMs, out err);
                        if (string.IsNullOrWhiteSpace(wavPath) && !string.Equals(spec.VoiceModel, "es_ES-sharvard-medium", StringComparison.OrdinalIgnoreCase))
                        {
                            // Fallback to primary Spanish model if secondary onnx missing.
                            wavPath = _piper.Synthesize(spec.Text, "es_ES-sharvard-medium", spec.VoiceSpeaker, spec.SpeechRate, out durationMs, out err);
                        }
                    }

                    if (_disposed) break;
                    lock (_sync) { if (_activeSessionId != sid) break; }

                    if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath))
                        continue;

                    durationMs = Math.Max(400, durationMs);
                    if (cumulativeAudioMs + durationMs > _activeDurationCapSeconds * 1000)
                        break;

                    _readyTurns.Enqueue(new PreparedTurn
                    {
                        SessionId = sid,
                        TurnIndex = i,
                        Spec = spec,
                        WavPath = wavPath,
                        DurationMs = durationMs
                    });
                    cumulativeAudioMs += durationMs + spec.PauseAfterMs;
                    if (closing && i >= 1) break;
                }
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoComms RealtimeRadio worker: " + ex.Message);
            }
            finally
            {
                lock (_sync)
                {
                    if (_activeSessionId == sid) _sessionFinishedAdding = true;
                }
            }
        }

        public void Tick(DateTime nowUtc)
        {
            if (_disposed) return;
            lock (_sync)
            {
                if (_activeSessionId == 0) return;

                if (nowUtc >= _hardDeadlineUtc)
                {
                    StopLocked();
                    return;
                }

                if (nowUtc < _nextPlayUtc) return;

                PreparedTurn next;
                while (_readyTurns.TryDequeue(out next))
                {
                    if (next == null || next.SessionId != _activeSessionId) continue;

                    IEcoAudioBridge audio = LspdfrBridge.Audio;
                    if (audio == null) return;

                    // Do not talk over critical alerts; abort gently if critical bus active.
                    if (audio.IsBusActive(EcoAudioBus.Critical))
                    {
                        StopLocked();
                        return;
                    }

                    bool ptt = DialogueDsp.UsesPtt(next.Spec.DspProfile);
                    int dur = Math.Max(400, next.DurationMs);
                    audio.PlayCue("rt_" + next.SessionId + "_" + next.TurnIndex, next.WavPath, EcoAudioBus.Dispatch, 15000, dur, ptt, next.Spec.DspProfile);
                    _nextPlayUtc = nowUtc.AddMilliseconds(dur + Math.Max(150, next.Spec.PauseAfterMs));
                    _playedTurnsCount++;
                    PersistAndPublishTurn(next.SessionId, next);

                    if (_core != null && _core.Log != null)
                        _core.Log.Info("EcoComms [RT #" + next.SessionId + " T" + next.TurnIndex + " · " + next.Spec.SpeakerTag + "]: " + next.Spec.Text);
                    return;
                }

                if (_sessionFinishedAdding && _readyTurns.Count == 0 && nowUtc >= _nextPlayUtc)
                {
                    long endedSid = _activeSessionId;
                    int turns = _playedTurnsCount;
                    _activeSessionId = 0;
                    try
                    {
                        if (_core != null && _core.Events != null)
                            _core.Events.Publish(new RadioDialogueEndedEvent(endedSid, turns, "completed"));
                    }
                    catch { }
                }
            }
        }

        public void Stop()
        {
            lock (_sync) { StopLocked(); }
        }

        private void StopLocked()
        {
            _activeSessionId = 0;
            _sessionFinishedAdding = true;
            ClearQueueLocked();
        }

        private void ClearQueueLocked()
        {
            PreparedTurn ignored;
            while (_readyTurns.TryDequeue(out ignored)) { }
        }

        public void Dispose()
        {
            _disposed = true;
            Stop();
        }
    }
}
