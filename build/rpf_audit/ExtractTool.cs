using System;
using System.Collections.Generic;
using System.IO;
using CodeWalker.GameFiles;

internal static class ExtractTool
{
    private static List<RpfFile> AllArchives(RpfFile root)
    {
        var list = new List<RpfFile>();
        var q = new Queue<RpfFile>();
        if (root != null) q.Enqueue(root);
        while (q.Count > 0)
        {
            var arch = q.Dequeue();
            list.Add(arch);
            if (arch.Children == null) continue;
            foreach (var ch in arch.Children)
                if (ch != null) q.Enqueue(ch);
        }
        return list;
    }

    public static void RpfList(string rpfPath, string pattern)
    {
        var root = MloAudit.Open(rpfPath);
        string pat = (pattern ?? "").ToLowerInvariant();
        foreach (var arch in AllArchives(root))
        {
            if (arch.AllEntries == null) continue;
            foreach (var entry in arch.AllEntries)
            {
                var fe = entry as RpfFileEntry;
                if (fe == null) continue;
                string p = fe.Path ?? fe.Name ?? "";
                if (!string.IsNullOrEmpty(pat) && !p.ToLowerInvariant().Contains(pat)) continue;
                Console.WriteLine(p + "\t" + fe.GetFileSize());
            }
        }
    }

    public static void RpfGet(string rpfPath, string pattern, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var root = MloAudit.Open(rpfPath);
        string pat = (pattern ?? "").ToLowerInvariant();
        int count = 0;
        foreach (var arch in AllArchives(root))
        {
            if (arch.AllEntries == null) continue;
            foreach (var entry in arch.AllEntries)
            {
                var fe = entry as RpfFileEntry;
                if (fe == null) continue;
                string p = (fe.Path ?? fe.Name ?? "").ToLowerInvariant();
                if (!string.IsNullOrEmpty(pat) && !p.Contains(pat)) continue;
                byte[] data = arch.ExtractFile(fe);
                if (data == null)
                {
                    Console.WriteLine("ERR_NULL\t" + fe.Path);
                    continue;
                }
                var rfe = fe as RpfResourceFileEntry;
                if (rfe != null && !(data.Length >= 4 && BitConverter.ToUInt32(data, 0) == 0x37435352))
                {
                    data = ResourceBuilder.AddResourceHeader(rfe, ResourceBuilder.Compress(data));
                }
                string outFile = Path.Combine(outDir, fe.Name);
                File.WriteAllBytes(outFile, data);
                Console.WriteLine("GOT\t" + fe.Path + "\t->\t" + outFile + "\t" + data.Length);
                count++;
            }
        }
        if (count == 0) Console.WriteLine("NONE_MATCHED\t" + pattern);
    }
}
