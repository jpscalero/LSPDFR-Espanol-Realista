using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace EcoCore.Resources.EcoComms
{
    /// <summary>Local copy of the Piper worker for EcoComms (avoids a cross-resource DLL dependency).
    /// Worker thread + timeout, SHA-256(model|speaker|rate|text) disk cache and clean degradation.</summary>
    internal sealed class CommsPiperClient
    {
        private readonly string _modelsDir;
        private readonly string _cacheDir;
        private readonly string _pythonExe;
        private readonly int _timeoutMs;

        public CommsPiperClient(string modelsDir, string cacheDir, string pythonExe, int timeoutMs = 12000)
        {
            _modelsDir = modelsDir ?? string.Empty;
            _cacheDir = cacheDir ?? string.Empty;
            _pythonExe = string.IsNullOrWhiteSpace(pythonExe) ? "python" : pythonExe.Trim();
            _timeoutMs = Math.Max(1000, timeoutMs);
        }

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
            error = null;
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(model)) { error = "texto o modelo vacío"; return null; }
            try
            {
                Directory.CreateDirectory(_cacheDir);
                string key = ComputeKey(model, speaker, rate, text);
                string dst = Path.Combine(_cacheDir, key + ".wav");
                if (File.Exists(dst) && new FileInfo(dst).Length > 44) return dst;
                string modelPath = Path.IsPathRooted(model) ? model : Path.Combine(_modelsDir, model + ".onnx");
                if (!File.Exists(modelPath)) { error = "modelo no encontrado"; return null; }
                string tmp = Path.Combine(_cacheDir, key + ".tmp-" + Guid.NewGuid().ToString("N") + ".wav");
                string runError = null;
                Thread worker = new Thread(delegate()
                {
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = _pythonExe;
                        psi.Arguments = string.Format(CultureInfo.InvariantCulture,
                            "-m piper -m \"{0}\" -s {1} -f \"{2}\" --length-scale {3:0.###}", modelPath, speaker, tmp, 1.0 / Math.Max(0.1, rate));
                        psi.UseShellExecute = false; psi.CreateNoWindow = true;
                        psi.RedirectStandardInput = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                        psi.StandardErrorEncoding = Encoding.UTF8;
                        using (Process p = new Process())
                        {
                            p.StartInfo = psi;
                            if (!p.Start()) { runError = "no se pudo iniciar " + _pythonExe; return; }
                            var errTask = p.StandardError.ReadToEndAsync();
                            try { p.StandardInput.Write(text); p.StandardInput.Close(); } catch { }
                            if (!p.WaitForExit(_timeoutMs)) { try { p.Kill(); } catch { } runError = "tiempo agotado"; return; }
                            if (p.ExitCode != 0) { string e = string.Empty; try { e = errTask.Result; } catch { } runError = "piper exit " + p.ExitCode + ": " + (e ?? string.Empty).Trim(); }
                        }
                    }
                    catch (Exception ex) { runError = ex.Message; }
                });
                worker.IsBackground = true;
                worker.Start();
                if (!worker.Join(_timeoutMs)) { error = "tiempo agotado"; try { File.Delete(tmp); } catch { } return null; }
                if (!string.IsNullOrEmpty(runError) || !File.Exists(tmp) || new FileInfo(tmp).Length <= 44)
                {
                    error = runError ?? "sin salida"; try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    return null;
                }
                try { if (File.Exists(dst)) File.Delete(dst); File.Move(tmp, dst); }
                catch (Exception ex) { error = ex.Message; return null; }
                return dst;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }
    }
}
