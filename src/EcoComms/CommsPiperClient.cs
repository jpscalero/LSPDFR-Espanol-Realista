using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using EcoCore.API;

namespace EcoCore.Resources.EcoComms
{
    /// <summary>
    /// Resident CPU Piper TTS client for EcoComms with SHA-256 disk cache and direct WAV duration parsing.
    /// Keeps models loaded in a background Python worker (zero GPU VRAM impact on GTA V) and degrades cleanly.
    /// </summary>
    public sealed class CommsPiperClient : IDisposable
    {
        private readonly string _modelsDir;
        private readonly string _cacheDir;
        private readonly string _pythonExe;
        private readonly int _timeoutMs;
        private readonly object _workerSync = new object();
        private readonly object _cacheSync = new object();
        private Process _worker;
        private StreamWriter _workerIn;
        private StreamReader _workerOut;
        private volatile bool _disposed;
        private bool _daemonFailed;

        public CommsPiperClient(string modelsDir, string cacheDir, string pythonExe, int timeoutMs = 12000)
        {
            _modelsDir = modelsDir ?? string.Empty;
            _cacheDir = cacheDir ?? string.Empty;
            _pythonExe = string.IsNullOrWhiteSpace(pythonExe) ? "python" : pythonExe.Trim();
            _timeoutMs = Math.Max(1000, timeoutMs);
        }

        /// <summary>Optional test hook: (model, speaker, rate, text, outputPath) -> error or null.</summary>
        public Func<string, int, double, string, string, string> SynthOverride { get; set; }

        public static string ComputeKey(string model, int speaker, double rate, string text)
        {
            string raw = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2:0.###}|{3}", model ?? string.Empty, speaker, rate, text ?? string.Empty);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public string Synthesize(string text, string model, int speaker, double rate, out string error)
        {
            int durationMs;
            return Synthesize(text, model, speaker, rate, out durationMs, out error);
        }

        public string Synthesize(string text, string model, int speaker, double rate, out int durationMs, out string error)
        {
            durationMs = 0;
            error = null;
            if (_disposed) { error = "cliente cerrado"; return null; }
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(model)) { error = "texto o modelo vacío"; return null; }

            try
            {
                Directory.CreateDirectory(_cacheDir);
                string key = ComputeKey(model, speaker, rate, text);
                string dst = Path.Combine(_cacheDir, key + ".wav");
                lock (_cacheSync)
                {
                    if (File.Exists(dst) && new FileInfo(dst).Length > 44)
                    {
                        try { File.SetLastWriteTimeUtc(dst, DateTime.UtcNow); } catch { }
                        durationMs = ReadWavDurationMs(dst, text);
                        return dst;
                    }
                }

                string modelPath = Path.IsPathRooted(model) ? model : Path.Combine(_modelsDir, model + ".onnx");
                if (SynthOverride == null && !File.Exists(modelPath))
                {
                    error = "modelo no encontrado: " + modelPath;
                    return null;
                }

                string tmp = Path.Combine(_cacheDir, key + ".tmp-" + Guid.NewGuid().ToString("N") + ".wav");
                string runError = null;
                if (SynthOverride != null)
                {
                    runError = SynthOverride(model, speaker, rate, text, tmp);
                }
                else
                {
                    double lengthScale = 1.0 / Math.Max(0.4, Math.Min(2.0, rate));
                    runError = TrySynthesizeWithDaemon(text, modelPath, speaker, lengthScale, tmp);
                    if (!string.IsNullOrEmpty(runError) && !_disposed)
                    {
                        // Fallback once to single-shot piper CLI if daemon could not run.
                        runError = RunSingleShotPiper(text, modelPath, speaker, lengthScale, tmp);
                    }
                }

                if (!string.IsNullOrEmpty(runError) || !File.Exists(tmp) || new FileInfo(tmp).Length <= 44)
                {
                    error = runError ?? "sin salida";
                    TryDelete(tmp);
                    return null;
                }

                lock (_cacheSync)
                {
                    try
                    {
                        if (File.Exists(dst)) File.Delete(dst);
                        File.Move(tmp, dst);
                    }
                    catch (Exception ex)
                    {
                        error = ex.Message;
                        TryDelete(tmp);
                        return null;
                    }
                }
                durationMs = ReadWavDurationMs(dst, text);
                return dst;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private string TrySynthesizeWithDaemon(string text, string modelPath, int speaker, double lengthScale, string outPath)
        {
            lock (_workerSync)
            {
                if (_disposed || _daemonFailed) return "daemon no activo";
                try
                {
                    if (!EnsureDaemonStartedLocked())
                    {
                        _daemonFailed = true;
                        return "no se pudo iniciar worker";
                    }

                    Dictionary<string, object> req = new Dictionary<string, object>
                    {
                        { "cmd", "synth" },
                        { "model", modelPath },
                        { "speaker", speaker },
                        { "length_scale", lengthScale },
                        { "out", outPath },
                        { "text", text }
                    };
                    _workerIn.WriteLine(EcoJson.Serialize(req));
                    _workerIn.Flush();

                    string line = ReadLineWithTimeout(_workerOut, _timeoutMs);
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        ResetDaemonLocked();
                        return "tiempo agotado en worker";
                    }

                    object parsed;
                    if (!EcoJson.TryParse(line, out parsed))
                        return "respuesta inválida del worker";
                    Dictionary<string, object> resp = EcoJson.AsObject(parsed);
                    if (!EcoJson.GetBool(resp, "ok", false))
                        return EcoJson.GetString(resp, "error", "error en síntesis");
                    return null;
                }
                catch (Exception ex)
                {
                    ResetDaemonLocked();
                    return ex.Message;
                }
            }
        }

        private bool EnsureDaemonStartedLocked()
        {
            if (_worker != null && !_worker.HasExited && _workerIn != null && _workerOut != null)
                return true;

            ResetDaemonLocked();
            Directory.CreateDirectory(_cacheDir);
            string scriptPath = Path.Combine(_cacheDir, "piper_daemon.py");
            File.WriteAllText(scriptPath, DaemonPythonScript, new UTF8Encoding(false));

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = _pythonExe,
                Arguments = "-u \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            Process proc = new Process { StartInfo = psi };
            if (!proc.Start()) return false;
            _worker = proc;
            _workerIn = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false));
            _workerOut = proc.StandardOutput;
            // Drain stderr asynchronously to prevent pipe deadlock.
            proc.ErrorDataReceived += delegate { };
            proc.BeginErrorReadLine();
            return true;
        }

        private static string ReadLineWithTimeout(StreamReader reader, int timeoutMs)
        {
            if (reader == null) return null;
            var task = reader.ReadLineAsync();
            return task.Wait(timeoutMs) ? task.Result : null;
        }

        private void ResetDaemonLocked()
        {
            try
            {
                if (_workerIn != null)
                {
                    try { _workerIn.WriteLine("{\"cmd\":\"quit\"}"); _workerIn.Flush(); } catch { }
                    try { _workerIn.Dispose(); } catch { }
                }
            }
            catch { }
            try
            {
                if (_worker != null)
                {
                    if (!_worker.HasExited)
                    {
                        try { if (!_worker.WaitForExit(350)) _worker.Kill(); } catch { }
                    }
                    _worker.Dispose();
                }
            }
            catch { }
            _worker = null;
            _workerIn = null;
            _workerOut = null;
        }

        private string RunSingleShotPiper(string text, string modelPath, int speaker, double lengthScale, string outPath)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = _pythonExe,
                Arguments = string.Format(CultureInfo.InvariantCulture,
                    "-m piper -m \"{0}\" -s {1} -f \"{2}\" --length-scale {3:0.###}", modelPath, speaker, outPath, lengthScale),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (Process p = new Process { StartInfo = psi })
            {
                if (!p.Start()) return "no se pudo iniciar " + _pythonExe;
                var errTask = p.StandardError.ReadToEndAsync();
                try { p.StandardInput.Write(text); p.StandardInput.Close(); } catch { }
                if (!p.WaitForExit(_timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return "tiempo agotado";
                }
                if (p.ExitCode != 0)
                {
                    string errText = string.Empty;
                    try { errText = errTask.Result; } catch { }
                    return "piper exit " + p.ExitCode + ": " + (errText ?? string.Empty).Trim();
                }
                return null;
            }
        }

        public static int ReadWavDurationMs(string wavPath, string fallbackText = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath))
                    return EstimateTextMs(fallbackText);
                using (FileStream fs = File.OpenRead(wavPath))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 44) return EstimateTextMs(fallbackText);
                    fs.Position = 12;
                    int byteRate = 44100;
                    int dataBytes = 0;
                    while (fs.Position + 8 <= fs.Length)
                    {
                        string id = Encoding.ASCII.GetString(br.ReadBytes(4));
                        int size = br.ReadInt32();
                        if (size < 0) break;
                        if (id == "fmt " && size >= 16 && fs.Position + 16 <= fs.Length)
                        {
                            br.ReadInt16(); // format
                            br.ReadInt16(); // channels
                            br.ReadInt32(); // sampleRate
                            int rate = br.ReadInt32();
                            if (rate > 0) byteRate = rate;
                            if (size > 12) fs.Position += (size - 12);
                        }
                        else if (id == "data")
                        {
                            dataBytes = size;
                            break;
                        }
                        else
                        {
                            fs.Position += size;
                        }
                    }
                    if (dataBytes > 0 && byteRate > 0)
                        return Math.Max(400, (int)(dataBytes * 1000L / byteRate));
                }
            }
            catch { }
            return EstimateTextMs(fallbackText);
        }

        private static int EstimateTextMs(string text)
        {
            int words = string.IsNullOrWhiteSpace(text) ? 4 : text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
            return Math.Max(1200, Math.Min(12000, words * 420));
        }

        private static void TryDelete(string path)
        {
            try { if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_workerSync) { ResetDaemonLocked(); }
        }

        private const string DaemonPythonScript = @"import io, json, sys, wave
try:
    sys.stdin.reconfigure(encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass
try:
    from piper_tts import PiperVoice, SynthesisConfig
except ImportError:
    from piper import PiperVoice
    try:
        from piper import SynthesisConfig
    except Exception:
        SynthesisConfig = None

_VOICES = {}

def get_voice(path):
    v = _VOICES.get(path)
    if v is None:
        v = PiperVoice.load(path)
        _VOICES[path] = v
    return v

for raw in sys.stdin:
    line = raw.strip()
    if not line:
        continue
    try:
        req = json.loads(line)
        if req.get('cmd') == 'quit':
            break
        model = req.get('model', '')
        out_path = req.get('out', '')
        text = req.get('text', '')
        speaker = int(req.get('speaker', 0) or 0)
        length_scale = float(req.get('length_scale', 1.0) or 1.0)
        voice = get_voice(model)
        syn_cfg = SynthesisConfig(speaker_id=speaker, length_scale=length_scale, normalize_audio=True) if SynthesisConfig is not None else None
        with wave.open(out_path, 'wb') as wf:
            voice.synthesize_wav(text, wf, syn_config=syn_cfg)
        sys.stdout.write(json.dumps({'ok': True}) + '\n')
        sys.stdout.flush()
    except Exception as exc:
        sys.stdout.write(json.dumps({'ok': False, 'error': str(exc)}) + '\n')
        sys.stdout.flush()
";
    }
}
