using CodeWalker.GameFiles;

internal static class AwcAudit
{
    private static bool IsRpf(string path) { return path.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase); }

    private static AwcFile LoadAwc(byte[] data, string name, RpfFileEntry entry)
    {
        var awc = new AwcFile();
        var dummy = entry ?? new RpfBinaryFileEntry { Name = Path.GetFileName(name), NameLower = Path.GetFileName(name).ToLowerInvariant() };
        awc.Load(data, dummy);
        if (!string.IsNullOrEmpty(awc.ErrorMessage)) throw new Exception("AWC error: " + awc.ErrorMessage);
        return awc;
    }

    public static void AwcList(string path, string filter)
    {
        if (!IsRpf(path))
        {
            DumpAwc(Path.GetFileName(path), LoadAwc(File.ReadAllBytes(path), path, null), filter);
            return;
        }
        var root = MloAudit.Open(path);
        foreach (var archive in MloAudit.Archives(root))
        {
            foreach (var entry in archive.AllEntries ?? new List<RpfEntry>())
            {
                if (entry is not RpfFileEntry f || !f.NameLower.EndsWith(".awc")) continue;
                if (!string.IsNullOrEmpty(filter) && !f.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                var data = archive.ExtractFile(f);
                if (data == null) continue;
                DumpAwc(f.Path, LoadAwc(data, f.Name, f), "");
            }
        }
    }

    private static void DumpAwc(string label, AwcFile awc, string filter)
    {
        Console.WriteLine("AWC\t" + label + "\tstreams=" + awc.StreamCount + "\tflags=0x" + awc.Flags.ToString("X4") + "\twholeEnc=" + awc.WholeFileEncrypted);
        foreach (var s in awc.Streams ?? Array.Empty<AwcStream>())
        {
            if (s == null) continue;
            string name = s.Name ?? ("0x" + s.Hash.Hex);
            if (!string.IsNullOrEmpty(filter) && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            var fc = s.FormatChunk;
            Console.WriteLine("  STREAM\t" + name + "\thash=0x" + s.HashAdjusted.Hex + "\t" + s.Type + "\tsamples=" + s.SampleCount + "\tlen=" + s.Length.ToString("0.00") + "s\tpeak=" + (fc?.Peak.HasValue == true ? fc.Peak.Value.ToString("X8") : "null") + "\tloop=" + (fc?.LoopPoint.ToString() ?? "-"));
        }
    }

    public static void AwcExport(string rpfOrAwcPath, string outDir, string awcFilter)
    {
        Directory.CreateDirectory(outDir);
        if (!IsRpf(rpfOrAwcPath))
        {
            ExportAwc(LoadAwc(File.ReadAllBytes(rpfOrAwcPath), rpfOrAwcPath, null), outDir);
            return;
        }
        var root = MloAudit.Open(rpfOrAwcPath);
        foreach (var archive in MloAudit.Archives(root))
        {
            foreach (var entry in archive.AllEntries ?? new List<RpfEntry>())
            {
                if (entry is not RpfFileEntry f || !f.NameLower.EndsWith(".awc")) continue;
                if (!string.IsNullOrEmpty(awcFilter) && !f.NameLower.Equals(awcFilter, StringComparison.OrdinalIgnoreCase) && !f.Path.Contains(awcFilter, StringComparison.OrdinalIgnoreCase)) continue;
                var data = archive.ExtractFile(f);
                if (data == null) continue;
                var sub = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f.Name));
                Directory.CreateDirectory(sub);
                ExportAwc(LoadAwc(data, f.Name, f), sub);
            }
        }
    }

    private static void ExportAwc(AwcFile awc, string outDir)
    {
        foreach (var s in awc.Streams ?? Array.Empty<AwcStream>())
        {
            if (s == null || s.Hash == 0 || s.MidiChunk != null) continue;
            string name = (s.Name ?? ("0x" + s.Hash.Hex)).Replace('/', '_').Replace('\\', '_');
            byte[] wav = s.GetWavFile();
            if (wav == null || wav.Length == 0) continue;
            File.WriteAllBytes(Path.Combine(outDir, name + ".wav"), wav);
            Console.WriteLine("EXPORT_WAV\t" + name + "\t" + s.SamplesPerSecond + "Hz\t" + s.Length.ToString("0.00") + "s\tbytes=" + wav.Length);
        }
    }

    public static void AwcImport(string rpfOrAwcPath, string awcNameFilter, string wavDir, string outPath)
    {
        if (!IsRpf(rpfOrAwcPath))
        {
            var awc = LoadAwc(File.ReadAllBytes(rpfOrAwcPath), rpfOrAwcPath, null);
            int n = ReplaceStreams(awc, wavDir);
            File.WriteAllBytes(outPath, awc.Save());
            Console.WriteLine("SAVED_AWC\t" + outPath + "\treplaced=" + n);
            return;
        }
        var root = MloAudit.Open(rpfOrAwcPath);
        foreach (var archive in MloAudit.Archives(root))
        {
            foreach (var entry in archive.AllEntries ?? new List<RpfEntry>())
            {
                if (entry is not RpfFileEntry f || !f.NameLower.EndsWith(".awc")) continue;
                if (!f.NameLower.Equals(awcNameFilter, StringComparison.OrdinalIgnoreCase) && !f.Path.Contains(awcNameFilter, StringComparison.OrdinalIgnoreCase)) continue;
                var data = archive.ExtractFile(f);
                if (data == null) continue;
                var awc = LoadAwc(data, f.Name, f);
                int n = ReplaceStreams(awc, wavDir);
                if (n > 0)
                {
                    byte[] saved = awc.Save();
                    if (!string.IsNullOrEmpty(outPath))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
                        File.WriteAllBytes(outPath, saved);
                        Console.WriteLine("SAVED_AWC\t" + outPath + "\treplaced=" + n);
                    }
                    else
                    {
                        if (archive.Encryption != RpfEncryption.OPEN) archive.Encryption = RpfEncryption.OPEN;
                        RpfFile.CreateFile(f.Parent, f.Name, saved);
                        Console.WriteLine("PATCHED_RPF\t" + f.Path + "\treplaced=" + n);
                    }
                }
            }
        }
    }

    private static int ReplaceStreams(AwcFile awc, string wavDir)
    {
        int replaced = 0;
        foreach (var s in awc.Streams ?? Array.Empty<AwcStream>())
        {
            if (s == null || s.FormatChunk == null || s.MidiChunk != null) continue;
            string name = s.Name ?? ("0x" + s.Hash.Hex);
            string wavPath = Path.Combine(wavDir, name + ".wav");
            if (!File.Exists(wavPath))
            {
                string hexPath = Path.Combine(wavDir, "0x" + s.HashAdjusted.Hex + ".wav");
                if (File.Exists(hexPath)) wavPath = hexPath;
                else continue;
            }

            byte[] wav = File.ReadAllBytes(wavPath);
            using var ms = new MemoryStream(wav);
            using var br = new BinaryReader(ms);
            if (br.ReadUInt32() != 0x46464952) throw new Exception("No RIFF: " + wavPath);
            br.ReadInt32();
            if (br.ReadUInt32() != 0x45564157) throw new Exception("No WAVE: " + wavPath);
            int sampleRate = 0;
            short channels = 0;
            short bits = 0;
            byte[] pcm = Array.Empty<byte>();
            while (ms.Position < ms.Length)
            {
                uint cid = br.ReadUInt32();
                int clen = br.ReadInt32();
                if (cid == 0x20746D66) // "fmt "
                {
                    short fmt = br.ReadInt16();
                    channels = br.ReadInt16();
                    sampleRate = br.ReadInt32();
                    br.ReadInt32();
                    br.ReadInt16();
                    bits = br.ReadInt16();
                    if (clen > 16) br.ReadBytes(clen - 16);
                    if (fmt != 1 || channels != 1 || bits != 16)
                        throw new Exception("WAV debe ser PCM 16-bit mono: " + wavPath);
                }
                else if (cid == 0x61746164) // "data"
                {
                    pcm = br.ReadBytes(clen);
                    if ((clen & 1) != 0) br.ReadByte();
                }
                else
                {
                    br.ReadBytes(clen + (clen & 1));
                }
            }

            int sampleCount = pcm.Length / 2;
            var codec = s.FormatChunk.Codec;
            // Align to multiple of 8 samples so both PCM (4-byte encryption alignment) and ADPCM (8-sample alignment) succeed cleanly.
            int alignedSamples = (sampleCount / 8) * 8;
            if (alignedSamples <= 0) throw new Exception("WAV demasiado corto: " + wavPath);
            if (alignedSamples != sampleCount)
            {
                Array.Resize(ref pcm, alignedSamples * 2);
                sampleCount = alignedSamples;
            }

            byte[] encoded = codec == AwcCodecType.ADPCM ? ADPCMCodec.EncodeADPCM(pcm, sampleCount) : pcm;
            s.FormatChunk.Samples = (uint)sampleCount;
            s.FormatChunk.SamplesPerSecond = (ushort)sampleRate;
            if (s.FormatChunk.LoopPoint >= 0) s.FormatChunk.LoopPoint = 0; // loop from start cleanly
            s.DataChunk ??= new AwcDataChunk(new AwcChunkInfo { Type = AwcChunkType.data });
            s.DataChunk.Data = encoded;

            if (s.FormatChunk.Peak.HasValue)
            {
                const int peakSize = 4096;
                ushort maxPeak = 0;
                for (int i = 0; i < Math.Min(peakSize, sampleCount); i++)
                {
                    short v = BitConverter.ToInt16(pcm, i * 2);
                    ushort amp = (ushort)Math.Min(Math.Abs((int)v) * 2, 65535);
                    if (amp > maxPeak) maxPeak = amp;
                }
                s.FormatChunk.PeakVal = maxPeak;
                if (s.PeakChunk != null)
                {
                    int peakCount = Math.Max(0, (sampleCount - peakSize) / peakSize);
                    var pvals = new ushort[peakCount];
                    for (int n = 0; n < peakCount; n++)
                    {
                        ushort p = 0;
                        int off = (n + 1) * peakSize;
                        for (int i = 0; i < peakSize && off + i < sampleCount; i++)
                        {
                            short v = BitConverter.ToInt16(pcm, (off + i) * 2);
                            ushort amp = (ushort)Math.Min(Math.Abs((int)v) * 2, 65535);
                            if (amp > p) p = amp;
                        }
                        pvals[n] = p;
                    }
                    s.PeakChunk.Data = pvals;
                }
            }

            replaced++;
            Console.WriteLine("AWC_REPLACED\t" + name + "\t" + codec + "\t" + sampleRate + "Hz\tsamples=" + sampleCount + "\tbytes=" + encoded.Length);
        }

        if (replaced > 0)
        {
            awc.BuildChunkIndices();
            awc.BuildStreamInfos();
            awc.BuildStreamDict();
        }
        return replaced;
    }
}
