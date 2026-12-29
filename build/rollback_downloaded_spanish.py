"""Restore a completed Spanish LML install after verifying all files."""
import argparse
import json
import os
import shutil
import subprocess
from pathlib import Path
from install_downloaded_spanish import folder_sha, sha


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--gta", type=Path, required=True)
    p.add_argument("--backup", type=Path, required=True)
    p.add_argument("--apply", action="store_true")
    args = p.parse_args()
    gta, backup = args.gta.resolve(), args.backup.resolve()
    base = gta / "plugins/LSPDFR/EcoSystem/backups"
    if backup.parent != base.resolve() or not backup.name.startswith("spanish_"):
        raise SystemExit("Copia fuera del directorio esperado")
    journal = json.loads((backup / "journal.json").read_text(encoding="utf-8"))
    mods = gta / "lml/mods.xml"
    if Path(journal["mods"]).resolve() != mods or sha(mods) != journal["mods_sha256"]:
        raise SystemExit("mods.xml cambió desde la instalación")
    folders = [Path(p).resolve() for p in journal["created"]]
    for folder in folders:
        if folder.parent != (gta / "lml").resolve() or not folder.name.startswith("ES_"):
            raise SystemExit("Carpeta inesperada")
        if folder_sha(folder) != journal["folder_sha256"][str(folder)]:
            raise SystemExit(f"Carpeta modificada: {folder}")
        if (backup / folder.name).exists():
            raise SystemExit(f"Destino de archivo existente: {folder.name}")
    for item in journal["els"]:
        target = Path(item["target"]).resolve()
        if target.parent != (gta / "ELS/pack_default").resolve() or sha(target) != item["new_sha256"]:
            raise SystemExit(f"ELS modificado: {target}")
        if item["backup"] and Path(item["backup"]).resolve().parent != backup:
            raise SystemExit("Copia ELS inesperada")
    if not args.apply:
        print("Simulación verificada. Añada --apply para restaurar.")
        return
    if os.name == "nt" and "gta5.exe" in subprocess.run(
            ["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/NH"],
            capture_output=True, text=True, check=True).stdout.lower():
        raise SystemExit("GTA5.exe activo")
    shutil.copy2(backup / "mods.xml", mods)
    for item in journal["els"]:
        target = Path(item["target"])
        if item["backup"]:
            shutil.copy2(item["backup"], target)
        else:
            shutil.move(target, backup / ("archived_" + target.name))
    for folder in folders:
        shutil.move(folder, backup / folder.name)
    print("Restaurado. Los paquetes retirados se conservan en", backup)


if __name__ == "__main__":
    main()
