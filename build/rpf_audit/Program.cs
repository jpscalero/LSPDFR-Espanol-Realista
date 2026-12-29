using CodeWalker.GameFiles;

if (args.Length < 2) throw new ArgumentException("Uso: inspect GTA salida | repair GTA staging | validate GTA staging");
GTA5Keys.LoadFromPath(Path.GetFullPath(args[1]));
if (args[0] == "validate") { MloAudit.Validate(args[1], args[2]); return; }
if (args[0] == "inspect") { Directory.CreateDirectory(args[2]); MloAudit.Inspect(args[1], args[2]); }
else if (args[0] == "repair") MloAudit.Repair(args[1], args[2]);
else throw new ArgumentException("Modo desconocido.");
