using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace ComunicacionTacticaES
{
    internal sealed class TelemetrySnapshot
    {
        public string Version;
        public string UpdatedUtcIso;
        public string PlayerCallsign;
        public bool OnDuty;
        public bool MutedByUser;
        public bool VanillaScannerMuted;
        public bool WaveOutDeviceOpen;
        public int WaveOutReconnections;
        public float CurrentDuckGain;
        public int QueuePending;
        public int ActiveBackgroundCount;
        public int ActivePriorityCount;
        public long PublishedEvents;
        public long DeliveredEvents;
        public long SuppressedByCooldown;
        public long SuppressedByRateLimit;
        public double BucketTokens;
        public long TransmissionsPlayed;
        public long YieldedToLspdfR;
        public string LastEventSummary;
        public string LastEventUtcIso;
    }

    /// <summary>
    /// Escritor asíncrono dedicado para tactica_metrics.json en hilo secundario (cero I/O en GameFiber),
    /// con apagado seguro libre de ObjectDisposedException.
    /// </summary>
    internal sealed class MetricsReporter : IDisposable
    {
        private readonly string _outputPath;
        private readonly object _snapLock = new object();
        private readonly AutoResetEvent _wakeEvent = new AutoResetEvent(false);
        private readonly ManualResetEventSlim _idleEvent = new ManualResetEventSlim(true);
        private readonly Thread _worker;

        private TelemetrySnapshot _pending;
        private volatile bool _stopRequested;
        private volatile bool _disposed;

        public MetricsReporter(string outputPath)
        {
            _outputPath = outputPath;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "ComunicacionTacticaES.Metrics";
            _worker.Start();
        }

        public string OutputPath
        {
            get { return _outputPath; }
        }

        public bool IsDisposed
        {
            get { return _disposed; }
        }

        public void EnqueueSnapshot(TelemetrySnapshot snap)
        {
            if (_stopRequested || _disposed || snap == null) return;
            lock (_snapLock)
            {
                if (_stopRequested || _disposed) return;
                _pending = snap;
                try { _idleEvent.Reset(); }
                catch (ObjectDisposedException) { }
            }
            try { _wakeEvent.Set(); }
            catch (ObjectDisposedException) { }
            catch { }
        }

        public bool FlushSync(int timeoutMs)
        {
            if (_disposed) return true;
            try { _wakeEvent.Set(); }
            catch (ObjectDisposedException) { return true; }
            catch { }
            try { return _idleEvent.Wait(timeoutMs); }
            catch (ObjectDisposedException) { return true; }
            catch { return false; }
        }

        private void WorkerLoop()
        {
            while (!_stopRequested)
            {
                try { _wakeEvent.WaitOne(2000); }
                catch (ObjectDisposedException) { break; }
                catch { }
                DrainPendingOnce();
            }
            DrainPendingOnce();
        }

        private void DrainPendingOnce()
        {
            TelemetrySnapshot snap;
            lock (_snapLock)
            {
                snap = _pending;
                _pending = null;
                if (snap == null)
                {
                    try { _idleEvent.Set(); }
                    catch (ObjectDisposedException) { }
                    return;
                }
            }

            string tmp = _outputPath + ".tmp";
            try
            {
                string dir = Path.GetDirectoryName(_outputPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = SerializeJson(snap);
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_outputPath))
                {
                    File.Replace(tmp, _outputPath, null, true);
                }
                else
                {
                    File.Move(tmp, _outputPath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                catch { }
            }
            finally
            {
                lock (_snapLock)
                {
                    if (_pending == null)
                    {
                        try { _idleEvent.Set(); }
                        catch (ObjectDisposedException) { }
                    }
                }
            }
        }

        internal static string SerializeJson(TelemetrySnapshot s)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append("{\n");
            AppendStr(sb, "version", s.Version, true);
            AppendStr(sb, "updatedUtc", s.UpdatedUtcIso, true);
            AppendStr(sb, "playerCallsign", s.PlayerCallsign, true);
            AppendBool(sb, "onDuty", s.OnDuty, true);
            AppendBool(sb, "mutedByUser", s.MutedByUser, true);
            AppendBool(sb, "vanillaScannerMuted", s.VanillaScannerMuted, true);
            AppendBool(sb, "waveOutDeviceOpen", s.WaveOutDeviceOpen, true);
            AppendInt(sb, "waveOutReconnections", s.WaveOutReconnections, true);
            AppendFloat(sb, "currentDuckGain", s.CurrentDuckGain, true);
            AppendInt(sb, "queuePending", s.QueuePending, true);
            AppendInt(sb, "activeBackgroundCount", s.ActiveBackgroundCount, true);
            AppendInt(sb, "activePriorityCount", s.ActivePriorityCount, true);
            AppendLong(sb, "publishedEvents", s.PublishedEvents, true);
            AppendLong(sb, "deliveredEvents", s.DeliveredEvents, true);
            AppendLong(sb, "suppressedByCooldown", s.SuppressedByCooldown, true);
            AppendLong(sb, "suppressedByRateLimit", s.SuppressedByRateLimit, true);
            AppendDouble(sb, "bucketTokens", s.BucketTokens, true);
            AppendLong(sb, "transmissionsPlayed", s.TransmissionsPlayed, true);
            AppendLong(sb, "yieldedToLspdfR", s.YieldedToLspdfR, true);
            AppendStr(sb, "lastEventSummary", s.LastEventSummary, true);
            AppendStr(sb, "lastEventUtc", s.LastEventUtcIso, false);
            sb.Append("}\n");
            return sb.ToString();
        }

        private static string EscapeJson(string v)
        {
            if (string.IsNullOrEmpty(v)) return string.Empty;
            StringBuilder sb = new StringBuilder(v.Length + 8);
            for (int i = 0; i < v.Length; i++)
            {
                char c = v[i];
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:X4}", (int)c);
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static void AppendStr(StringBuilder sb, string k, string v, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": \"").Append(EscapeJson(v)).Append("\"");
            sb.Append(comma ? ",\n" : "\n");
        }

        private static void AppendBool(StringBuilder sb, string k, bool v, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": ").Append(v ? "true" : "false");
            sb.Append(comma ? ",\n" : "\n");
        }

        private static void AppendInt(StringBuilder sb, string k, int v, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": ").Append(v.ToString(CultureInfo.InvariantCulture));
            sb.Append(comma ? ",\n" : "\n");
        }

        private static void AppendLong(StringBuilder sb, string k, long v, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": ").Append(v.ToString(CultureInfo.InvariantCulture));
            sb.Append(comma ? ",\n" : "\n");
        }

        private static void AppendDouble(StringBuilder sb, string k, double v, bool comma)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
            sb.Append("  \"").Append(k).Append("\": ").Append(v.ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(comma ? ",\n" : "\n");
        }

        private static void AppendFloat(StringBuilder sb, string k, float v, bool comma)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0.0f;
            sb.Append("  \"").Append(k).Append("\": ").Append(v.ToString("0.####", CultureInfo.InvariantCulture));
            sb.Append(comma ? ",\n" : "\n");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _stopRequested = true;
            _disposed = true;
            try { _wakeEvent.Set(); }
            catch { }
            bool joined = false;
            try { joined = _worker.Join(2000); }
            catch { }
            if (joined)
            {
                try { _wakeEvent.Dispose(); }
                catch { }
                try { _idleEvent.Dispose(); }
                catch { }
            }
        }
    }
}
