using CodeWalker.GameFiles;
using System.Xml.Linq;

if (args.Length != 1) throw new ArgumentException("Indica la carpeta de GTA V Legacy.");
string gta = Path.GetFullPath(args[0]);
GTA5Keys.LoadFromPath(gta);
foreach (string folder in new[] { "MissionRowPD_MLO", "PaletoSheriff_MLO", "DelPerroPD_MLO" })
{
    string path = Path.Combine(gta, "lml", folder, "content", "dlc.rpf");
    var rpf = new RpfFile(path, "dlc.rpf");
    rpf.ScanStructure(null, s => Console.Error.WriteLine(s));
    if (rpf.LastException != null) throw rpf.LastException;
    Console.WriteLine("PACKAGE " + folder);
    foreach (var e in rpf.AllEntries ?? new List<RpfEntry>())
    {
        if (e is not RpfFileEntry f || (e.NameLower != "setup2.xml" && e.NameLower != "content.xml")) continue;
        byte[] bytes = rpf.ExtractFile(f) ?? throw new IOException("No se pudo leer " + e.Name);
        var xml = XDocument.Load(new MemoryStream(bytes));
        if (e.NameLower == "setup2.xml") Console.WriteLine("DEVICE " + xml.Root?.Element("deviceName")?.Value);
        else foreach (var item in xml.Descendants().Where(x => !x.HasElements &&
            x.Value.Contains("replacement.rpf", StringComparison.OrdinalIgnoreCase)))
            Console.WriteLine("REFERENCE " + item.Value);
    }
    foreach (var child in rpf.Children ?? new List<RpfFile>())
    {
        Console.WriteLine("RPF " + child.Path + " entries=" + child.AllEntries?.Count);
        if (child.NameLower == "replacement.rpf")
            foreach (var e in child.AllEntries ?? new List<RpfEntry>())
                if (e is RpfFileEntry) Console.WriteLine("REPLACEMENT " + e.Path);
    }
}
