using System;
using System.Collections.Generic;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using EcoCore.API;

namespace EcoCore.Plugin
{
    /// <summary>Prepares short, normalized clips off the game and audio threads.</summary>
    internal static class EcoSpeechComposer
    {
        internal const int Rate = 48000;
        internal static float[] Prepare(string[] paths, int crossfadeMs)
        {
            if (paths == null || paths.Length == 0 || paths.Length > 64) throw new ArgumentException("Secuencia inválida.");
            int fade = Rate * 2 * Math.Max(0, Math.Min(25, crossfadeMs)) / 1000;
            fade -= fade % 2;
            List<float> result = new List<float>();
            foreach (string path in paths)
            {
                using (WaveFileReader reader = new WaveFileReader(path))
                {
                    if (reader.TotalTime.TotalSeconds > 20) throw new InvalidOperationException("Clip demasiado largo.");
                    ISampleProvider source = reader.ToSampleProvider();
                    if (source.WaveFormat.Channels == 1) source = new MonoToStereoSampleProvider(source);
                    else if (source.WaveFormat.Channels != 2) throw new InvalidOperationException("Canales inválidos.");
                    if (source.WaveFormat.SampleRate != Rate) source = new WdlResamplingSampleProvider(source, Rate);
                    List<float> clip = new List<float>();
                    float[] block = new float[4096];
                    int n;
                    while ((n = source.Read(block, 0, block.Length)) > 0)
                    {
                        for (int i = 0; i < n; i++) clip.Add(block[i]);
                        if (clip.Count + result.Count > Rate * 2 * 60) throw new InvalidOperationException("Secuencia demasiado larga.");
                    }
                    double sum = 0, peak = 0;
                    foreach (float v in clip) { sum += v * v; peak = Math.Max(peak, Math.Abs(v)); }
                    if (clip.Count == 0 || peak < 0.00001) throw new InvalidOperationException("Clip vacío.");
                    float gain = SpeechMixMath.NormalizationGain(Math.Sqrt(sum / clip.Count),peak);
                    for (int i = 0; i < clip.Count; i++) clip[i] *= gain;
                    int overlap = Math.Min(fade, Math.Min(result.Count, clip.Count));
                    overlap -= overlap % 2;
                    int start = result.Count - overlap;
                    for (int i = 0; i < overlap; i++)
                    {
                        float t = (float)(i / 2 + 1) / Math.Max(1, overlap / 2);
                        result[start + i] = SpeechMixMath.Blend(result[start+i],clip[i],t);
                    }
                    for (int i = overlap; i < clip.Count; i++) result.Add(clip[i]);
                }
            }
            return result.ToArray();
        }

        internal sealed class Samples : ISampleProvider
        {
            private readonly float[] _data;
            private int _position;
            internal Samples(float[] data) { _data = data; WaveFormat = WaveFormatFactory(); }
            private static WaveFormat WaveFormatFactory() { return WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2); }
            public WaveFormat WaveFormat { get; private set; }
            public int Read(float[] buffer, int offset, int count)
            {
                int n = Math.Min(count, _data.Length - _position);
                Array.Copy(_data, _position, buffer, offset, n);
                _position += n;
                return n;
            }
        }
    }
}
