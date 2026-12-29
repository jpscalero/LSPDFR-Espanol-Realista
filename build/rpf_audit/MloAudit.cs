using CodeWalker.GameFiles;
using SharpDX;
using System.Text.Json;
using System.Xml.Linq;

internal static class MloAudit
{
    internal static IEnumerable<RpfFile> Archives(RpfFile root)
    {
        yield return root;
        foreach (var child in root.Children ?? new List<RpfFile>())
            foreach (var archive in Archives(child)) yield return archive;
    }

    internal static RpfFile Open(string path)
    {
        var rpf = new RpfFile(Path.GetFullPath(path), "dlc.rpf");
        rpf.ScanStructure(null, s => Console.Error.WriteLine(s));
        if (rpf.LastException != null) throw rpf.LastException;
        return rpf;
    }

    internal static void Find(string rpfPath, string pattern)
    {
        var root = new RpfFile(Path.GetFullPath(rpfPath), Path.GetFileName(rpfPath));
        root.ScanStructure(null, s => { });
        if (root.LastException != null) throw root.LastException;
        foreach (var archive in Archives(root))
        {
            foreach (var entry in archive.AllEntries ?? new List<RpfEntry>())
            {
                var file = entry as RpfFileEntry;
                if (file == null) continue;
                if (file.Path.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0)
                    Console.WriteLine(archive.Path + " :: " + file.Path);
            }
        }
    }

    internal static void Inspect(string gta, string output)
    {
        var results = new List<object>();
        foreach (string folder in new[] { "MissionRowPD_MLO", "PaletoSheriff_MLO", "DelPerroPD_MLO" })
        {
            var root = Open(Path.Combine(gta, "lml", folder, "content", "dlc.rpf"));
            var files = Archives(root).SelectMany(a => a.AllEntries ?? new List<RpfEntry>())
                .OfType<RpfFileEntry>().ToList();
            var archetypes = new List<MloArchetype>();
            var definitions = new List<object>();
            var instances = new List<YmapEntityDef>();
            foreach (var f in files)
            {
                if (f.NameLower.EndsWith(".ytyp"))
                {
                    var ytyp = RpfFile.GetFile<YtypFile>(f);
                    archetypes.AddRange((ytyp?.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>());
                    definitions.Add(new { file = f.NameLower, defs = (ytyp?.AllArchetypes ?? Array.Empty<Archetype>()).Select(a => new { hash = a.BaseArchetypeDef.name.Hash, name = a.Name, mlo = a is MloArchetype }).ToArray() });
                }
                if (f.NameLower.EndsWith(".ymap"))
                {
                    var ymap = RpfFile.GetFile<YmapFile>(f);
                    instances.AddRange((ymap?.AllEntities ?? Array.Empty<YmapEntityDef>()).Where(e => e.IsMlo));
                }
                if (f.NameLower is "content.xml" or "setup2.xml")
                    File.WriteAllBytes(Path.Combine(output, folder + "-" + f.NameLower), f.File.ExtractFile(f));
            }
            var rooms = new List<object>();
            var doors = new List<object>();
            foreach (var instance in instances)
            {
                var arch = archetypes.FirstOrDefault(a => a.BaseArchetypeDef.name.Hash == instance.CEntityDef.archetypeName.Hash);
                if (arch == null) continue;
                var q = instance.Orientation;
                if (q.LengthSquared() < 0.9f) continue;
                q.Normalize();
                Vector3 World(Vector3 local) => instance.Position + Vector3.Transform(local, q);
                foreach (var room in arch.rooms ?? Array.Empty<MCMloRoomDef>())
                {
                    var c = (Vector3.Min(room.BBMin, room.BBMax) + Vector3.Max(room.BBMin, room.BBMax)) * 0.5f;
                    var w = World(c);
                    rooms.Add(new { name = room.RoomName, x = w.X, y = w.Y, z = w.Z });
                }
                foreach (var ent in arch.entities ?? Array.Empty<MCEntityDef>())
                {
                    var d = ent.Data;
                    var w = World(d.position);
                    doors.Add(new { model = d.archetypeName.Hash, x = w.X, y = w.Y, z = w.Z });
                }
            }
            results.Add(new { folder, rooms, definitions, entities = doors, files = files.Select(f => f.Path).ToArray() });
        }
        File.WriteAllText(Path.Combine(output, "mlo.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static XDocument ParseXml(RpfFileEntry entry)
    {
        string text = System.Text.Encoding.UTF8.GetString(entry.File.ExtractFile(entry)).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        // Some community archives place a comment before the XML declaration.
        text = System.Text.RegularExpressions.Regex.Replace(text, @"<\?xml[^?]*\?>", "");
        return XDocument.Parse(text, LoadOptions.PreserveWhitespace);
    }

    internal static void Repair(string gta, string stage)
    {
        foreach (string folder in new[] { "MissionRowPD_MLO", "PaletoSheriff_MLO", "DelPerroPD_MLO" })
        {
            string path = Path.Combine(stage, folder, "dlc.rpf");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(Path.Combine(gta, "lml", folder, "content", "dlc.rpf"), path, true);
            var root = Open(path);
            // Write OpenIV-compatible open directory tables in the staged copy.
            // File payloads and their encryption flags remain unchanged.
            foreach (var archive in Archives(root)) archive.Encryption = RpfEncryption.OPEN;
            if (folder == "PaletoSheriff_MLO")
            {
                var duplicate = Archives(root).SelectMany(a => a.AllEntries ?? new List<RpfEntry>())
                    .OfType<RpfFileEntry>().Where(f => f.NameLower == "hei_dlc_heist_police.ytyp" ||
                    (f.NameLower.StartsWith("hei_heist_dlc_police_txd") && f.NameLower.EndsWith(".ytd"))).ToList();
                // Earlier repairs already removed the duplicated hei_dlc_heist_police files.
                foreach (var f in duplicate) RpfFile.DeleteEntry(f);
            }
            var entries = Archives(root).SelectMany(a => a.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>().ToList();
            if (folder == "MissionRowPD_MLO")
            {
                var content = entries.Single(f => f.NameLower == "content.xml");
                var doc = ParseXml(content);
                var comments = doc.DescendantNodes().OfType<XComment>().Where(c => c.Value.Contains("replacement.rpf", StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var c in comments)
                {
                    var fragment = XElement.Parse("<root>" + c.Value.Trim() + "</root>", LoadOptions.PreserveWhitespace);
                    c.ReplaceWith(fragment.Nodes());
                }
                if (!doc.Descendants("filename").Any(e => e.Value.Contains("replacement.rpf", StringComparison.OrdinalIgnoreCase)))
                    throw new Exception("No se habilitó replacement.rpf.");
                doc.Root.Element("dataFiles").Elements("Item").Where(e => ((string)e.Element("filename") ?? "").Contains("replacement.rpf")).Elements("disabled").ToList().ForEach(e => e.SetAttributeValue("value", "false"));
                foreach (var cache in doc.Descendants("useCacheLoader").ToList()) cache.SetAttributeValue("value", "false");
                RpfFile.CreateFile(content.Parent, content.Name, System.Text.Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)));
            }
            else
            {
                // Paleto/Del Perro: avoid cacheLoaderData_DLC warnings in vfs.log.
                var content = entries.SingleOrDefault(f => f.NameLower == "content.xml");
                if (content != null)
                {
                    var doc = ParseXml(content);
                    var caches = doc.Descendants("useCacheLoader").ToList();
                    foreach (var cache in caches) cache.SetAttributeValue("value", "false");
                    if (caches.Count > 0)
                        RpfFile.CreateFile(content.Parent, content.Name, System.Text.Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)));
                }
            }
            var setup = entries.Single(f => f.NameLower == "setup2.xml");
            var xml = ParseXml(setup);
            var groups = xml.Root.Element("contentChangeSetGroups").Elements("Item").ToList();
            var map = groups.FirstOrDefault(e => (string)e.Element("NameHash") == "GROUP_MAP");
            if (map != null && !groups.Any(e => (string)e.Element("NameHash") == "GROUP_MAP_SP"))
            {
                var sp = new XElement(map);
                sp.Element("NameHash").Value = "GROUP_MAP_SP";
                map.AddAfterSelf(sp);

            }
            if (folder == "PaletoSheriff_MLO")
                xml.Root.Element("order").SetAttributeValue("value", "26");
            // DelPerroPD_MLO es el DLC original dlc_wolf_c_pier_police con sus grupos
            // GROUP_EARLY_ON / GROUP_UPDATE_STREAMING / GROUP_UPDATE_TEXT. Anadir
            // GROUP_MAP_SP duplicaria el changeset en Modo Historia; se deja intacto.
            RpfFile.CreateFile(setup.Parent, setup.Name, System.Text.Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting)));
            var check = Open(path);
            if (check.LastException != null) throw check.LastException;
            Console.WriteLine("STAGED " + path);
        }
    }

    internal static void Validate(string gta, string stage)
    {
        GTA5Keys.LoadFromPath(Path.GetFullPath(gta));
        // Audit every enabled LML mod that ships a DLC archive (all active MLOs).
        string modsXml = Path.Combine(gta, "lml", "mods.xml");
        var enabledMlos = new List<string>();
        if (File.Exists(modsXml))
        {
            var mods = XDocument.Load(modsXml);
            foreach (var mod in mods.Descendants("Mod"))
            {
                if (((string)mod.Element("Enabled") ?? "").Trim().ToLowerInvariant() != "true") continue;
                string folder = (string)mod.Attribute("folder");
                // Vehicle DLCs also ship content/dlc.rpf; only map/MLO folders end with _MLO.
                if (!string.IsNullOrEmpty(folder) && folder.EndsWith("_MLO", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(gta, "lml", folder, "content", "dlc.rpf")))
                    enabledMlos.Add(folder);
            }
        }
        foreach (string folder in new[] { "MissionRowPD_MLO", "PaletoSheriff_MLO", "DelPerroPD_MLO" })
        {
            string staged = Path.Combine(stage, folder, "dlc.rpf");
            string installed = Path.Combine(gta, "lml", folder, "content", "dlc.rpf");
            string path = File.Exists(staged) ? staged : installed;
            if (!File.Exists(path)) throw new Exception("Falta el DLC del MLO activo: " + folder);
            if (!enabledMlos.Contains(folder)) throw new Exception("El MLO no figura habilitado en lml/mods.xml: " + folder);
            enabledMlos.Remove(folder);
            // Validate the staged archive when present, otherwise the installed archive.
            var root = Open(path);
            foreach (var archive in Archives(root))
                if (archive.LastException != null) throw new Exception("Escaneo fallido en " + archive.Path + ": " + archive.LastException.Message);
            var files = Archives(root).SelectMany(a => a.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>().ToList();
            int ytyps = 0, ymaps = 0, ytds = 0;
            XDocument content = null, setup = null;
            foreach (var f in files)
            {
                if (f.NameLower.EndsWith(".ytyp")) { var ytyp = RpfFile.GetFile<YtypFile>(f); if (ytyp == null) throw new Exception("YTYP ilegible: " + f.Path); ytyps++; }
                else if (f.NameLower.EndsWith(".ymap")) { var ymap = RpfFile.GetFile<YmapFile>(f); if (ymap == null) throw new Exception("YMAP ilegible: " + f.Path); ymaps++; }
                else if (f.NameLower.EndsWith(".ytd")) { ytds++; }
                else if (f.NameLower == "content.xml") content = ParseXml(f);
                else if (f.NameLower == "setup2.xml") setup = ParseXml(f);
            }
            if (content == null || setup == null) throw new Exception("Falta content.xml o setup2.xml en " + folder);
            var groups = setup.Root.Element("contentChangeSetGroups").Elements("Item").Select(e => (string)e.Element("NameHash")).ToList();
            Console.WriteLine("VALID " + folder + " files=" + files.Count + " ytyp=" + ytyps + " ymap=" + ymaps + " ytd=" + ytds + " groups=" + string.Join(",", groups) + " order=" + (string)setup.Root.Element("order").Attribute("value"));
            if (folder == "PaletoSheriff_MLO")
            {
                var bad = files.Where(f => f.NameLower == "hei_dlc_heist_police.ytyp" || (f.NameLower.StartsWith("hei_heist_dlc_police_txd") && f.NameLower.EndsWith(".ytd"))).ToList();
                if (bad.Count > 0) throw new Exception("Paleto conserva duplicados: " + string.Join(",", bad.Select(b => b.Name)));
                if ((string)setup.Root.Element("order").Attribute("value") != "26") throw new Exception("Paleto order no es 26.");
                if (!groups.Contains("GROUP_MAP_SP")) throw new Exception("Paleto sin GROUP_MAP_SP.");
            }
            if (folder == "MissionRowPD_MLO")
            {
                bool enabled = content.Descendants("filename").Any(e => e.Value.Contains("replacement.rpf", StringComparison.OrdinalIgnoreCase));
                if (!enabled) throw new Exception("MissionRow no habilita replacement.rpf en content.xml.");
                if (content.Descendants("disabled").Any(e => e.Value == "true")) throw new Exception("MissionRow conserva disabled=true.");
                var autogen = content.Descendants("Item").FirstOrDefault(e => (string)e.Element("changeSetName") == "MRPD_DLC_AUTOGEN");
                if (autogen == null || !autogen.Descendants("filesToEnable").Elements("Item").Any(e => e.Value.Contains("replacement.rpf", StringComparison.OrdinalIgnoreCase)))
                    throw new Exception("MRPD_DLC_AUTOGEN no habilita replacement.rpf.");
                if (!groups.Contains("GROUP_MAP_SP")) throw new Exception("MissionRow sin GROUP_MAP_SP.");
                if (content.Descendants("useCacheLoader").Any(e => (string)e.Attribute("value") != "false"))
                    throw new Exception("MissionRow conserva useCacheLoader=true (avisos cacheLoaderData_DLC).");
            }
            if (folder == "PaletoSheriff_MLO" && content.Descendants("useCacheLoader").Any(e => (string)e.Attribute("value") != "false"))
                throw new Exception("Paleto conserva useCacheLoader=true (avisos cacheLoaderData_DLC).");
            if (folder == "DelPerroPD_MLO" && groups.Contains("GROUP_MAP_SP")) throw new Exception("DelPerro duplica el changeset con GROUP_MAP_SP.");
        }
        if (enabledMlos.Count > 0) throw new Exception("MLOs activos sin auditoria: " + string.Join(",", enabledMlos));
    }
}
