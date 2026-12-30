using CodeWalker.GameFiles;

internal static class ProgramEntry
{
    internal static int Main(string[] args)
    {
        if (args.Length < 2)
            throw new ArgumentException("Uso: inspect GTA salida | repair GTA staging | validate GTA staging | find RPF patron | ytd-list|ytd-export|ytd-import|yft-bones|rpf-cat|rpf-put|awc-list|awc-export|awc-import ... [--gta GTA_DIR]");

        var cleanArgs = new List<string>();
        string gtaFlag = "";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--gta" && i + 1 < args.Length) { gtaFlag = args[++i]; continue; }
            cleanArgs.Add(args[i]);
        }

        if (!string.IsNullOrEmpty(gtaFlag))
        {
            GTA5Keys.LoadFromPath(Path.GetFullPath(gtaFlag));
        }
        else if (cleanArgs.Count >= 2 && File.Exists(cleanArgs[1]))
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(cleanArgs[1]));
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "GTA5.exe")))
                {
                    GTA5Keys.LoadFromPath(dir);
                    break;
                }
                dir = Path.GetDirectoryName(dir);
            }
        }

        string mode = cleanArgs[0];
        if (mode == "ytd-list") { VehicleAudit.YtdList(cleanArgs[1], cleanArgs.Count > 2 ? cleanArgs[2] : ""); return 0; }
        if (mode == "ytd-export") { VehicleAudit.YtdExport(cleanArgs[1], cleanArgs[2], cleanArgs.Count > 3 ? cleanArgs[3] : ""); return 0; }
        if (mode == "ytd-import") { VehicleAudit.YtdImport(cleanArgs[1], cleanArgs[2], cleanArgs.Count > 3 ? cleanArgs[3] : ""); return 0; }
        if (mode == "ydr-list") { VehicleAudit.YdrList(cleanArgs[1], cleanArgs.Count > 2 ? cleanArgs[2] : ""); return 0; }
        if (mode == "ydr-export") { VehicleAudit.YdrExport(cleanArgs[1], cleanArgs[2], cleanArgs.Count > 3 ? cleanArgs[3] : ""); return 0; }
        if (mode == "ydr-import") { VehicleAudit.YdrImport(cleanArgs[1], cleanArgs[2], cleanArgs.Count > 3 ? cleanArgs[3] : ""); return 0; }
        if (mode == "yft-bones") { VehicleAudit.YftBones(cleanArgs[1], cleanArgs.Count > 2 ? cleanArgs[2] : ""); return 0; }
        if (mode == "rpf-cat") { VehicleAudit.RpfCat(cleanArgs[1], cleanArgs[2]); return 0; }
        if (mode == "rpf-put") { VehicleAudit.RpfPut(cleanArgs[1], cleanArgs[2], cleanArgs[3]); return 0; }
        if (mode == "rpf-list") { ExtractTool.RpfList(cleanArgs[1], cleanArgs.Count > 2 ? cleanArgs[2] : ""); return 0; }
        if (mode == "rpf-get") { ExtractTool.RpfGet(cleanArgs[1], cleanArgs[2], cleanArgs.Count > 3 ? cleanArgs[3] : "."); return 0; }
        if (mode == "awc-list") { AwcAudit.AwcList(cleanArgs[1], cleanArgs.Count > 2 ? cleanArgs[2] : ""); return 0; }
        if (mode == "awc-export") { AwcAudit.AwcExport(cleanArgs[1], cleanArgs[2], cleanArgs.Count > 3 ? cleanArgs[3] : ""); return 0; }
        if (mode == "awc-import") { AwcAudit.AwcImport(cleanArgs[1], cleanArgs.Count > 2 ? cleanArgs[2] : "", cleanArgs.Count > 3 ? cleanArgs[3] : "", cleanArgs.Count > 4 ? cleanArgs[4] : ""); return 0; }
        if (mode == "find")
        {
            string rpf = cleanArgs.Count == 2 ? cleanArgs[1] : cleanArgs[2];
            string pat = cleanArgs.Count == 2 ? "" : (cleanArgs.Count > 3 ? cleanArgs[3] : "");
            if (cleanArgs.Count == 3 && File.Exists(cleanArgs[1]) && cleanArgs[1].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
            { rpf = cleanArgs[1]; pat = cleanArgs[2]; }
            MloAudit.Find(rpf, pat);
            return 0;
        }

        GTA5Keys.LoadFromPath(Path.GetFullPath(cleanArgs[1]));
        if (mode == "validate") { MloAudit.Validate(cleanArgs[1], cleanArgs[2]); return 0; }
        if (mode == "inspect") { Directory.CreateDirectory(cleanArgs[2]); MloAudit.Inspect(cleanArgs[1], cleanArgs[2]); return 0; }
        if (mode == "repair") { MloAudit.Repair(cleanArgs[1], cleanArgs[2]); return 0; }
        throw new ArgumentException("Modo desconocido: " + mode);
    }
}
