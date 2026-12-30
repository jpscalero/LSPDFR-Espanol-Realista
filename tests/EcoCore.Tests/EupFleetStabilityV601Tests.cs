using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Xunit;

namespace EcoCore.Tests
{
    /// <summary>Pruebas v6.0.1: generador/validador EUP, XML de flota (diffuseTint/audioNameHash/txdRelationships) y checks.</summary>
    public sealed class EupFleetStabilityV601Tests
    {
        private static string Root()
        {
            DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "EcoSystem.sln"))) dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("No se encontro EcoSystem.sln");
            return dir.FullName;
        }

        private sealed class PyResult
        {
            public int ExitCode;
            public string StdOut;
            public string StdErr;
        }

        private static PyResult RunPython(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo("python", arguments)
            {
                WorkingDirectory = Root(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (Process process = Process.Start(info))
            {
                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(60000))
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("python tardo mas de 60 s: " + arguments);
                }
                return new PyResult { ExitCode = process.ExitCode, StdOut = stdout, StdErr = stderr };
            }
        }

        [Fact]
        public void EupPresetsGenerator_SelfTest_Passes()
        {
            PyResult result = RunPython("build/eup_presets.py --selftest");
            Assert.True(result.ExitCode == 0, "eup_presets --selftest fallo: " + result.StdOut + result.StdErr);
            Assert.Contains("SELFTEST OK", result.StdOut);
        }

        [Fact]
        public void EupPresetsGenerator_FixesMissingParachuteAccentsAndLegacyValues()
        {
            string temp = Path.Combine(Path.GetTempPath(), "eco_eup_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string ini = Path.Combine(temp, "presetoutfits.ini");
                string seed =
                    "[Female LSSD SAR Tech]\r\n" +
                    "Gender=Female\r\nCategory=EUP\r\nCategory2=LSSD\r\nCategory3=Specialised Units\r\n" +
                    "Hat=89:7\r\nGlasses=14:1\r\nEar=0:0:1\r\nWatch=0:0\r\nMask=1:1\r\nTop=144:1\r\n" +
                    "UpperSkin=4:1\r\nDecal=1:1\r\nUnderCoat=8:1\r\nPants=35:1\r\nShoes=53:1\r\n" +
                    "Accessories=1:1\r\nArmor=2:1\r\nParachute=10:1\r\n\r\n" +
                    "[ES CNP UIP Chaleco T\u00e1ctico Male]\r\n" +
                    "Gender=Male\r\nCategory=EUP\r\nCategory2=ESPANA\r\nCategory3=ES CNP UIP Tactico\r\n" +
                    "Hat=136:1\r\nGlasses=0:0\r\nEar=0:0\r\nWatch=0:0\r\nMask=102:1\r\nTop=326:1\r\n" +
                    "UpperSkin=5:1\r\nDecal=1:1\r\nUnderCoat=180:2\r\nPants=87:3\r\nShoes=25:1\r\n" +
                    "Accessories=9:1\r\nArmor=38:1\r\n";
                File.WriteAllText(ini, seed, new UTF8Encoding(false));

                PyResult apply = RunPython("build/eup_presets.py --apply --ini \"" + ini + "\"");
                Assert.True(apply.ExitCode == 0, "apply fallo: " + apply.StdOut + apply.StdErr);
                string generated = File.ReadAllText(ini, Encoding.UTF8);
                Assert.Contains("[ES CNP UIP Chaleco Tactico Male]", generated);
                Assert.DoesNotContain("T\u00e1ctico", generated);
                Assert.DoesNotContain("Ear=0:0:1", generated);
                Assert.Contains("Ear=0:0", generated);
                Assert.Contains("[Female LSSD SAR Tech]", generated);
                Assert.Equal(30, CountOf(generated, "Parachute="));
                Assert.Equal(29, CountOf(generated, "[ES "));

                PyResult validate = RunPython("build/eup_presets.py --validate --ini \"" + ini + "\"");
                Assert.True(validate.ExitCode == 0, "validate fallo: " + validate.StdOut + validate.StdErr);

                // Idempotencia: regenerar otra vez deja el archivo identico.
                PyResult applyAgain = RunPython("build/eup_presets.py --apply --ini \"" + ini + "\"");
                Assert.Equal(0, applyAgain.ExitCode);
                Assert.Equal(generated, File.ReadAllText(ini, Encoding.UTF8));

                // Un valor no int:int en Parachute debe ser rechazado.
                File.WriteAllText(ini, generated.Replace("Parachute=10:1", "Parachute=malo"), new UTF8Encoding(false));
                PyResult corrupt = RunPython("build/eup_presets.py --validate --ini \"" + ini + "\"");
                Assert.NotEqual(0, corrupt.ExitCode);
                Assert.Contains("Parachute", corrupt.StdOut + corrupt.StdErr);
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        private static int CountOf(string text, string token)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += token.Length;
            }
            return count;
        }

        [Fact]
        public void SpanishFleetMeta_SelfTest_CoversDiffuseTintAudioHashAndTxdRelationships()
        {
            PyResult result = RunPython("build/build_spanish_fleet.py --selftest");
            Assert.True(result.ExitCode == 0, "build_spanish_fleet --selftest fallo: " + result.StdOut + result.StdErr);
            Assert.Contains("SELFTEST OK", result.StdOut);
            Assert.Contains("audioNameHash", result.StdOut);
            Assert.Contains("txdRelationships", result.StdOut);
        }

        [Fact]
        public void VerifyScript_EnforcesEupSchemaFleetMetaAndRphEnvironment()
        {
            string text = File.ReadAllText(Path.Combine(Root(), "build", "verify_lml_v4.py"), Encoding.UTF8);
            Assert.Contains("from eup_presets import", text);
            Assert.Contains("validate_eup_presets(ptxt)", text);
            Assert.Contains("secciones sin Parachute=", text);
            Assert.Contains("<diffuseTint>", text);
            Assert.Contains("audioNameHash /> vacío", text);
            Assert.Contains("sin txdRelationships a", text);
            Assert.Contains("PluginTimeoutThreshold", text);
            Assert.Contains("lspdfr.ini", text);
        }
    }
}
