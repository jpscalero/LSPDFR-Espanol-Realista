using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace EcoCore.Resources.EcoVoiceAI
{
    /// <summary>
    /// Dynamic Piper TTS for EcoVoiceAI. Works on a background worker with timeout, caches WAV files on
    /// disk under SHA-256(model|speaker|rate|text) and keeps the cache below a size limit (LRU by write time).
    /// Degrades cleanly (returns null + error) when piper or the model is missing.
    /// </summary>
    public sealed class PiperTtsProvider
    {
        private readonly string _modelsDir;
        private readonly string _cacheDir;
        private readonly long _maxCacheBytes;
        private readonly int _timeoutMs;
        private readonly string _pythonExe;
        private readonly object _sync = new object();

        public PiperTtsProvider(string modelsDir, string cacheDir, long maxCacheBytes = 200L * 1024 * 1024, int timeoutMs = 12000, string pythonExe = "python")
        {
            _modelsDir = modelsDir ?? string.Empty;
            _cacheDir = cacheDir ?? string.Empty;
            _maxCacheBytes = Math.Max(1024 * 64, maxCacheBytes);
            _timeoutMs = Math.Max(1000, timeoutMs);
            _pythonExe = string.IsNullOrWhiteSpace(pythonExe) ? "python" : pythonExe.Trim();
        }

        public string PythonExecutable { get { return _pythonExe; } }

        /// <summary>Optional test hook: (model, speaker, rate, text, outputPath) -> error message or null on success.</summary>
        public Func<string, int, double, string, string, string> SynthOverride { get; set; }

        public string CacheDirectory { get { return _cacheDir; } }

        public static string ComputeCacheKey(string model, int speaker, double rate, string text)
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

        /// <summary>Synthesizes text to a cached 24 kHz/16-bit/mono WAV. Returns the WAV path or null on failure.</summary>
        public string Synthesize(string text, string model, int speaker, double rate, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(text)) { error = "texto vacío"; return null; }
            if (string.IsNullOrWhiteSpace(model)) { error = "modelo vacío"; return null; }
            try
            {
                Directory.CreateDirectory(_cacheDir);
                string key = ComputeCacheKey(model, speaker, rate, text);
                string dst = Path.Combine(_cacheDir, key + ".wav");
                lock (_sync)
                {
                    if (File.Exists(dst) && new FileInfo(dst).Length > 44)
                    {
                        try { File.SetLastWriteTimeUtc(dst, DateTime.UtcNow); } catch { }
                        return dst;
                    }
                }
                string tmp = Path.Combine(_cacheDir, key + ".tmp-" + Guid.NewGuid().ToString("N") + ".wav");
                string runError = null;
                bool done = false;
                Thread worker = new Thread(delegate()
                {
                    try
                    {
                        if (SynthOverride != null) runError = SynthOverride(model, speaker, rate, text, tmp);
                        else runError = RunPiperProcess(text, model, speaker, rate, tmp);
                        done = true;
                    }
                    catch (Exception ex) { runError = ex.Message; }
                });
                worker.IsBackground = true;
                worker.Start();
                if (!worker.Join(_timeoutMs)) { error = "tiempo agotado (" + _timeoutMs + " ms)"; TryDelete(tmp); return null; }
                if (!done || !string.IsNullOrEmpty(runError)) { error = runError ?? "sin salida"; TryDelete(tmp); return null; }
                if (!File.Exists(tmp) || new FileInfo(tmp).Length <= 44) { error = "wav vacío"; TryDelete(tmp); return null; }
                lock (_sync)
                {
                    try { if (File.Exists(dst)) File.Delete(dst); File.Move(tmp, dst); }
                    catch (Exception ex) { error = "caché: " + ex.Message; TryDelete(tmp); return null; }
                }
                EvictCache(dst);
                return dst;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        private string RunPiperProcess(string text, string model, int speaker, double rate, string outPath)
        {
            string modelPath = Path.IsPathRooted(model) ? model : Path.Combine(_modelsDir, model + ".onnx");
            if (!File.Exists(modelPath)) return "modelo no encontrado: " + modelPath;
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = _pythonExe;
            psi.Arguments = string.Format(CultureInfo.InvariantCulture,
                "-m piper -m \"{0}\" -s {1} -f \"{2}\" --length-scale {3:0.###}", modelPath, speaker, outPath, 1.0 / Math.Max(0.1, rate));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                if (!p.Start()) return "no se pudo iniciar " + _pythonExe + " -m piper";
                System.Threading.Tasks.Task<string> errTask = p.StandardError.ReadToEndAsync();
                try
                {
                    p.StandardInput.Write(text);
                    p.StandardInput.Close();
                }
                catch { }
                if (!p.WaitForExit(_timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return "piper excedió el tiempo límite";
                }
                string err = string.Empty;
                try { err = errTask.Result; } catch { }
                if (p.ExitCode != 0) return "piper exit " + p.ExitCode + ": " + (err ?? string.Empty).Trim();
                return null;
            }
        }

        private void EvictCache(string keepPath)
        {
            try
            {
                DirectoryInfo dir = new DirectoryInfo(_cacheDir);
                FileInfo[] files = dir.GetFiles("*.wav");
                long total = 0;
                List<FileInfo> list = new List<FileInfo>(files);
                foreach (FileInfo f in list) total += f.Length;
                if (total <= _maxCacheBytes) return;
                list.Sort(delegate(FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
                foreach (FileInfo f in list)
                {
                    if (total <= _maxCacheBytes) break;
                    if (string.Equals(f.FullName, keepPath, StringComparison.OrdinalIgnoreCase)) continue;
                    long len = f.Length;
                    try { f.Delete(); total -= len; } catch { }
                }
            }
            catch { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }

    /// <summary>Fallback TTS using the WinRT OneCore helper (WinRtSynth.exe, Pablo/Laura/Helena).</summary>
    public sealed class WinRtOneCoreTtsProvider
    {
        private readonly string _exePath;
        private readonly int _timeoutMs;

        public WinRtOneCoreTtsProvider(string exePath, int timeoutMs = 12000)
        {
            _exePath = exePath ?? string.Empty;
            _timeoutMs = Math.Max(1000, timeoutMs);
        }

        public string Synthesize(string text, string voice, double rate, string outputWav, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(_exePath) || !File.Exists(_exePath)) { error = "WinRtSynth.exe no encontrado"; return null; }
            if (string.IsNullOrWhiteSpace(text)) { error = "texto vacío"; return null; }
            string txt = Path.Combine(Path.GetTempPath(), "ecovoice_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(txt, text, new UTF8Encoding(false));
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = _exePath;
                psi.Arguments = string.Format(CultureInfo.InvariantCulture, "\"{0}\" {1:0.###} \"{2}\" \"{3}\"", voice ?? "Laura", rate <= 0 ? 1.0 : rate, txt, outputWav);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    if (!p.Start()) { error = "no se pudo iniciar WinRtSynth"; return null; }
                    System.Threading.Tasks.Task<string> errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(_timeoutMs)) { try { p.Kill(); } catch { } error = "WinRT excedió el tiempo límite"; return null; }
                    if (p.ExitCode != 0) { error = "WinRtSynth exit " + p.ExitCode + ": " + (errTask.Result ?? string.Empty).Trim(); return null; }
                }
                return File.Exists(outputWav) ? outputWav : null;
            }
            catch (Exception ex) { error = ex.Message; return null; }
            finally { try { if (File.Exists(txt)) File.Delete(txt); } catch { } }
        }
    }
}
