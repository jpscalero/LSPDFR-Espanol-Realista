using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.Media.SpeechSynthesis;

// Offline WinRT OneCore synthesizer for the voice bank.
// Usage: WinRtSynth.exe <VoiceDisplayNameContains> <rate 0.5..2.0> <textFileUtf8> <out.wav>
public static class WinRtSynth
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length < 4) { Console.Error.WriteLine("usage: WinRtSynth voice rate textFile out"); return 2; }
        try
        {
            string want = args[0];
            double rate = double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
            string text = File.ReadAllText(args[2], System.Text.Encoding.UTF8).Trim();
            string outPath = args[3];
            using (SpeechSynthesizer tts = new SpeechSynthesizer())
            {
                IReadOnlyList<VoiceInformation> voices = SpeechSynthesizer.AllVoices;
                for (int i = 0; i < voices.Count; i++)
                {
                    VoiceInformation v = voices[i];
                    if (v == null || string.IsNullOrEmpty(v.DisplayName)) continue;
                    if (!v.Language.StartsWith("es-ES", StringComparison.OrdinalIgnoreCase)) continue;
                    if (v.DisplayName.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) { tts.Voice = v; break; }
                }
                if (tts.Voice == null) { Console.Error.WriteLine("voice not found: " + want); return 3; }
                double sr = 0.75 + (rate - 1.0) * 0.25;
                if (sr < 0.5) sr = 0.5; if (sr > 2.0) sr = 2.0;
                try { tts.Options.SpeakingRate = sr; } catch { }
                SpeechSynthesisStream stream = null;
                try {
                    Windows.Foundation.IAsyncOperation<SpeechSynthesisStream> op = tts.SynthesizeTextToStreamAsync(text);
                    Task<SpeechSynthesisStream> task = op.AsTask();
                    if (!task.Wait(15000)) { Console.Error.WriteLine("timeout"); return 4; }
                    stream = task.Result;
                } catch (Exception exInner) { Console.Error.WriteLine("synth: " + exInner); return 5; }
                if (stream == null) { Console.Error.WriteLine("null stream"); return 6; }
                using (stream)
                using (Stream net = stream.AsStreamForRead())
                using (FileStream fs = File.Create(outPath))
                {
                    net.CopyTo(fs);
                }
                return 0;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
