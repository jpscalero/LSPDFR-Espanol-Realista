using CodeWalker.GameFiles;

if (args.Length < 2) throw new ArgumentException("Uso: inspect GTA salida | repair GTA staging | validate GTA staging | ytd-list|ytd-export|ytd-import|yft-bones ...");
string mode = args[0];
if (mode == "ytd-list") { VehicleAudit.YtdList(args[1], args.Length > 2 ? args[2] : ""); return; }
if (mode == "ytd-export") { VehicleAudit.YtdExport(args[1], args[2], args.Length > 3 ? args[3] : ""); return; }
if (mode == "ytd-import") { VehicleAudit.YtdImport(args[1], args[2], args.Length > 3 ? args[3] : ""); return; }
if (mode == "yft-bones") { VehicleAudit.YftBones(args[1], args.Length > 2 ? args[2] : ""); return; }
if (mode == "rpf-cat") { VehicleAudit.RpfCat(args[1], args[2]); return; }
if (mode == "rpf-put") { VehicleAudit.RpfPut(args[1], args[2], args[3]); return; }
GTA5Keys.LoadFromPath(Path.GetFullPath(args[1]));
if (mode == "validate") { MloAudit.Validate(args[1], args[2]); return; }
if (mode == "find") { MloAudit.Find(args[2], args[3]); return; }
if (mode == "inspect") { Directory.CreateDirectory(args[2]); MloAudit.Inspect(args[1], args[2]); }
else if (mode == "repair") MloAudit.Repair(args[1], args[2]);
else throw new ArgumentException("Modo desconocido.");
