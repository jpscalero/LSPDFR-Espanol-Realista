using CodeWalker.Utils;
using CodeWalker.GameFiles;

internal static class VehicleAudit
{
    private static bool IsRpf(string path) { return path.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase); }

    private static List<(RpfFile Archive, RpfFileEntry Entry)> SelectEntries(RpfFile root, string filter)
    {
        var all = new List<(RpfFile, RpfFileEntry)>();
        foreach (var a in MloAudit.Archives(root))
            foreach (var e in a.AllEntries ?? new List<RpfEntry>())
                if (e is RpfFileEntry f) all.Add((a, f));
        if (string.IsNullOrEmpty(filter)) return all;
        string fl = filter.ToLowerInvariant();
        var exact = all.Where(x => x.Item2.NameLower == fl).ToList();
        return exact.Count > 0 ? exact : all.Where(x => x.Item2.NameLower.Contains(fl)).ToList();
    }

    private static YtdFile LoadLooseYtd(string path)
    {
        var ytd = new YtdFile();
        ytd.Load(File.ReadAllBytes(path));
        return ytd;
    }

    private static YftFile LoadLooseYft(string path)
    {
        var yft = new YftFile();
        yft.Load(File.ReadAllBytes(path));
        return yft;
    }

    private static YdrFile LoadLooseYdr(string path)
    {
        var ydr = new YdrFile();
        ydr.Load(File.ReadAllBytes(path));
        return ydr;
    }

    public static void YtdList(string path, string filter)
    {
        if (!IsRpf(path)) { DumpTextureDict(path, LoadLooseYtd(path)?.TextureDict); return; }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".ytd")) continue;
            DumpTextureDict(e.Path, RpfFile.GetFile<YtdFile>(e)?.TextureDict);
        }
    }

    public static void YdrList(string path, string filter)
    {
        if (!IsRpf(path)) { DumpTextureDict(path, LoadLooseYdr(path)?.Drawable?.ShaderGroup?.TextureDictionary); return; }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".ydr")) continue;
            DumpTextureDict(e.Path, RpfFile.GetFile<YdrFile>(e)?.Drawable?.ShaderGroup?.TextureDictionary);
        }
    }

    private static void DumpTextureDict(string label, TextureDictionary dict)
    {
        var items = dict?.Textures?.data_items ?? Array.Empty<Texture>();
        foreach (var t in items)
        {
            if (t == null) continue;
            Console.WriteLine("TEX\t" + label + "\t" + t.Name + "\t" + t.Width + "x" + t.Height + "\t" + t.Format + "\tlevels=" + t.Levels + "\tstride=" + t.Stride + "\tbytes=" + (t.Data?.FullData?.Length ?? 0));
        }
    }

    public static void YtdExport(string path, string outDir, string filter)
    {
        Directory.CreateDirectory(outDir);
        if (!IsRpf(path)) { ExportTextureDict(LoadLooseYtd(path)?.TextureDict, outDir, Path.GetFileName(path)); return; }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".ytd")) continue;
            ExportTextureDict(RpfFile.GetFile<YtdFile>(e)?.TextureDict, outDir, e.NameLower);
        }
    }

    public static void YdrExport(string path, string outDir, string filter)
    {
        Directory.CreateDirectory(outDir);
        if (!IsRpf(path)) { ExportTextureDict(LoadLooseYdr(path)?.Drawable?.ShaderGroup?.TextureDictionary, outDir, Path.GetFileName(path)); return; }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".ydr")) continue;
            ExportTextureDict(RpfFile.GetFile<YdrFile>(e)?.Drawable?.ShaderGroup?.TextureDictionary, outDir, e.NameLower);
        }
    }

    private static void ExportTextureDict(TextureDictionary dict, string outDir, string tag)
    {
        var items = dict?.Textures?.data_items ?? Array.Empty<Texture>();
        foreach (var t in items)
        {
            if (t == null || string.IsNullOrEmpty(t.Name)) continue;
            string safe = t.Name.Replace('/', '_').Replace('\\', '_');
            byte[] dds;
            try { dds = DDSIO.GetDDSFile(t); } catch (Exception ex) { Console.WriteLine("EXPORTFAIL\t" + tag + "\t" + t.Name + "\t" + ex.Message); continue; }
            if (dds == null) { Console.WriteLine("EXPORTFAIL\t" + tag + "\t" + t.Name + "\tnull"); continue; }
            File.WriteAllBytes(Path.Combine(outDir, safe + ".dds"), dds);
            Console.WriteLine("EXPORT\t" + tag + "\t" + t.Name + "\t" + t.Width + "x" + t.Height + "\t" + t.Format + "\tlevels=" + t.Levels + "\tdds=" + dds.Length);
        }
    }

    public static void YtdImport(string path, string ddsDir, string filter)
    {
        if (!IsRpf(path))
        {
            var ytd = LoadLooseYtd(path);
            int changed = ImportTextureDict(ytd?.TextureDict, ddsDir, Path.GetFileName(path));
            if (changed > 0)
            {
                File.WriteAllBytes(path, ytd.Save());
                Console.WriteLine("SAVED\t" + path + "\tchanged=" + changed);
            }
            return;
        }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".ytd")) continue;
            var ytd = RpfFile.GetFile<YtdFile>(e);
            int changed = ImportTextureDict(ytd?.TextureDict, ddsDir, e.NameLower);
            if (changed > 0)
            {
                byte[] bytes = ytd.Save();
                if (a.Encryption != RpfEncryption.OPEN) a.Encryption = RpfEncryption.OPEN;
                RpfFile.CreateFile(e.Parent, e.Name, bytes);
                Console.WriteLine("SAVED\t" + e.Path + "\tchanged=" + changed);
            }
        }
    }

    public static void YdrImport(string path, string ddsDir, string filter)
    {
        if (!IsRpf(path))
        {
            var ydr = LoadLooseYdr(path);
            int changed = ImportTextureDict(ydr?.Drawable?.ShaderGroup?.TextureDictionary, ddsDir, Path.GetFileName(path));
            if (changed > 0)
            {
                File.WriteAllBytes(path, ydr.Save());
                Console.WriteLine("SAVED\t" + path + "\tchanged=" + changed);
            }
            return;
        }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".ydr")) continue;
            var ydr = RpfFile.GetFile<YdrFile>(e);
            int changed = ImportTextureDict(ydr?.Drawable?.ShaderGroup?.TextureDictionary, ddsDir, e.NameLower);
            if (changed > 0)
            {
                byte[] bytes = ydr.Save();
                if (a.Encryption != RpfEncryption.OPEN) a.Encryption = RpfEncryption.OPEN;
                RpfFile.CreateFile(e.Parent, e.Name, bytes);
                Console.WriteLine("SAVED\t" + e.Path + "\tchanged=" + changed);
            }
        }
    }

    private static int ImportTextureDict(TextureDictionary dict, string ddsDir, string tag)
    {
        int changed = 0;
        var items = dict?.Textures?.data_items ?? Array.Empty<Texture>();
        foreach (var t in items)
        {
            if (t == null || string.IsNullOrEmpty(t.Name)) continue;
            string safe = t.Name.Replace('/', '_').Replace('\\', '_');
            string dds = Path.Combine(ddsDir, safe + ".dds");
            if (!File.Exists(dds)) continue;
            var nt = DDSIO.GetTexture(File.ReadAllBytes(dds));
            if (nt == null) throw new Exception("DDS ilegible: " + dds);
            t.Width = nt.Width; t.Height = nt.Height; t.Format = nt.Format; t.Levels = nt.Levels; t.Stride = nt.Stride; t.Data = nt.Data;
            changed++;
            Console.WriteLine("IMPORT\t" + tag + "\t" + t.Name + "\t" + t.Width + "x" + t.Height + "\t" + t.Format + "\tlevels=" + t.Levels + "\tbytes=" + t.Data.FullData.Length);
        }
        return changed;
    }

    public static void RpfCat(string path, string filter)
    {
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            byte[] data = a.ExtractFile(e);
            if (data == null) { Console.Error.WriteLine("NULL " + e.Path); continue; }
            Console.WriteLine("ENTRY\t" + e.Path + "\t" + data.Length);
            using (var stdout = Console.OpenStandardOutput())
            {
                stdout.Write(data, 0, data.Length);
                stdout.Flush();
            }
            Console.WriteLine();
        }
    }

    public static void RpfPut(string path, string filter, string inputFile)
    {
        byte[] data = File.ReadAllBytes(inputFile);
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (a.Encryption != RpfEncryption.OPEN) a.Encryption = RpfEncryption.OPEN;
            RpfFile.CreateFile(e.Parent, e.Name, data);
            Console.WriteLine("PUT\t" + e.Path + "\t" + data.Length);
        }
    }

    public static void YftBones(string path, string filter)
    {
        if (!IsRpf(path)) { DumpBones(path, LoadLooseYft(path)); return; }
        var root = MloAudit.Open(path);
        foreach (var (a, e) in SelectEntries(root, filter))
        {
            if (!e.NameLower.EndsWith(".yft")) continue;
            DumpBones(e.Path, RpfFile.GetFile<YftFile>(e));
        }
    }

    private static void DumpBones(string label, YftFile yft)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<FragDrawable> add = delegate (FragDrawable d)
        {
            var items = d?.Skeleton?.Bones?.Items;
            if (items == null) return;
            foreach (var b in items) if (b != null && !string.IsNullOrEmpty(b.Name)) names.Add(b.Name);
        };
        add(yft?.Fragment?.Drawable);
        var arr = yft?.Fragment?.DrawableArray?.data_items;
        if (arr != null) foreach (var d in arr) add(d);
        var extras = new List<int>();
        foreach (string n in names)
        {
            if (!n.StartsWith("extra_", StringComparison.OrdinalIgnoreCase)) continue;
            int v;
            if (int.TryParse(n.Substring(6), out v) && v > 0) extras.Add(v);
        }
        extras.Sort();
        Console.WriteLine("BONES\t" + label + "\textras=" + string.Join(",", extras) + "\tall=" + string.Join(",", names));
    }
}
