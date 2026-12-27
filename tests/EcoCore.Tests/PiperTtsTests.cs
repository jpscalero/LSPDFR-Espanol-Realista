using System;
using System.IO;
using System.Text;
using EcoCore.Resources.EcoVoiceAI;
using Xunit;

namespace EcoCore.Tests
{
    public class PiperTtsTests
    {
        [Fact]
        public void CacheKey_IsDeterministic_Sha256_AndDependsOnAllFields()
        {
            string a = PiperTtsProvider.ComputeCacheKey("es_ES-sharvard-medium", 1, 1.0, "Hola");
            string b = PiperTtsProvider.ComputeCacheKey("es_ES-sharvard-medium", 1, 1.0, "Hola");
            Assert.Equal(a, b);
            Assert.Equal(64, a.Length);
            Assert.NotEqual(a, PiperTtsProvider.ComputeCacheKey("es_ES-sharvard-medium", 0, 1.0, "Hola"));
            Assert.NotEqual(a, PiperTtsProvider.ComputeCacheKey("es_ES-davefx-medium", 1, 1.0, "Hola"));
            Assert.NotEqual(a, PiperTtsProvider.ComputeCacheKey("es_ES-sharvard-medium", 1, 1.05, "Hola"));
            Assert.NotEqual(a, PiperTtsProvider.ComputeCacheKey("es_ES-sharvard-medium", 1, 1.0, "Adiós"));
            Assert.DoesNotContain("-", a);
        }

        [Fact]
        public void Synthesize_UsesFakeWorker_CachesAndEvictsLru()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ecovoice_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                int calls = 0;
                PiperTtsProvider p = new PiperTtsProvider(dir + "_models", dir, 80 * 1024, 5000);
                p.SynthOverride = delegate(string model, int speaker, double rate, string text, string outPath)
                {
                    calls++;
                    byte[] body = new byte[30 * 1024];
                    for (int i = 0; i < body.Length; i++) body[i] = (byte)(i & 0xFF);
                    File.WriteAllBytes(outPath, body);
                    return null;
                };
                string err;
                string wav1 = p.Synthesize("Primera frase", "es_ES-sharvard-medium", 0, 1.0, out err);
                Assert.Null(err);
                Assert.NotNull(wav1);
                Assert.True(File.Exists(wav1));
                string wav1b = p.Synthesize("Primera frase", "es_ES-sharvard-medium", 0, 1.0, out err);
                Assert.Equal(wav1, wav1b);
                Assert.Equal(1, calls); // cache hit: worker ran once
                // Create three more files; LRU limit 80 KB keeps only the newest two (~60 KB).
                System.Threading.Thread.Sleep(20);
                string wav2 = p.Synthesize("Segunda frase", "es_ES-sharvard-medium", 0, 1.0, out err);
                System.Threading.Thread.Sleep(20);
                string wav3 = p.Synthesize("Tercera frase", "es_ES-sharvard-medium", 0, 1.0, out err);
                Assert.NotNull(wav2); Assert.NotNull(wav3);
                Assert.Equal(3, calls);
                Assert.False(File.Exists(wav1));
                Assert.True(File.Exists(wav2));
                Assert.True(File.Exists(wav3));
                // Missing model without override degrades cleanly.
                PiperTtsProvider plain = new PiperTtsProvider(dir + "_missing", Path.Combine(dir, "sub"), 1024 * 1024, 1500);
                string wavMissing = plain.Synthesize("Hola", "no-existe", 0, 1.0, out err);
                Assert.Null(wavMissing);
                Assert.False(string.IsNullOrEmpty(err));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Fact]
        public void Synthesize_WorkerFailureAndTimeout_ReturnNullWithError()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ecovoice_fail_" + Guid.NewGuid().ToString("N"));
            try
            {
                PiperTtsProvider p = new PiperTtsProvider(dir, dir, 1024 * 1024, 1000);
                p.SynthOverride = delegate(string m, int s, double r, string t, string o) { return "fallo simulado"; };
                string err;
                Assert.Null(p.Synthesize("Hola", "m", 0, 1.0, out err));
                Assert.Contains("fallo simulado", err);
                p.SynthOverride = delegate(string m, int s, double r, string t, string o) { System.Threading.Thread.Sleep(4000); return null; };
                Assert.Null(p.Synthesize("Lenta", "m", 0, 1.0, out err));
                Assert.Contains("tiempo agotado", err);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Fact]
        public void Synthesize_PassesModelSpeakerRateAndText_ToWorker()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ecovoice_args_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string got = null;
                PiperTtsProvider p = new PiperTtsProvider(dir, dir, 1024 * 1024, 5000);
                p.SynthOverride = delegate(string model, int speaker, double rate, string text, string outPath)
                {
                    got = model + "|" + speaker + "|" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + text;
                    File.WriteAllBytes(outPath, new byte[100]);
                    return null;
                };
                string err;
                Assert.NotNull(p.Synthesize("Unidad en camino", "es_ES-davefx-medium", 0, 0.95, out err));
                Assert.Equal("es_ES-davefx-medium|0|0.95|Unidad en camino", got);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
