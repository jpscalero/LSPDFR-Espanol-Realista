"""Snapshot, seal and restore only files managed by EcoSystem deployment."""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import time
from pathlib import Path

HOST = ("EcoCore.Plugin.dll", "EcoCore.dll", "EcoCore.API.dll", "EcoDevTools.dll",
        "System.Data.SQLite.dll", "x64/SQLite.Interop.dll", "EcoDevTools.pdb")


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def candidates(plugin):
    paths = [plugin / p for p in HOST]
    root = plugin / "EcoSystem"
    for pattern in ("Resources/*/*.dll", "Resources/*/*.pdb", "Resources/*/config.json",
                    "Resources/*/data/*.json", "profiles/*.json", "config/agencies_es/*.xml",
                    "DevTools/config.json"):
        paths.extend(root.glob(pattern))
    return {p.relative_to(plugin).as_posix(): p for p in paths if p.is_file()}


def checked(plugin, relative):
    path = (plugin / relative).resolve()
    if not path.is_relative_to(plugin.resolve()):
        raise ValueError("Ruta fuera del directorio del complemento")
    return path


def save(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=("snapshot", "seal", "restore"))
    parser.add_argument("--gta", type=Path, required=True)
    parser.add_argument("--backup", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    if os.name == "nt" and "gta5.exe" in subprocess.run(
            ["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/NH"],
            capture_output=True, text=True, check=True).stdout.lower():
        raise SystemExit("GTA5.exe activo")
    plugin = (args.gta / "plugins/LSPDFR").resolve()
    base = plugin / "EcoSystem/backups"
    if args.action == "snapshot":
        backup = base / ("pre_v4_" + time.strftime("%Y%m%d_%H%M%S"))
        backup.mkdir(parents=True, exist_ok=False)
        manifest = {}
        for name, path in candidates(plugin).items():
            dest = checked(backup / "before", name)
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, dest)
            manifest[name] = digest(path)
        save(backup / "before.json", manifest)
        print(backup)
        return
    if not args.backup:
        raise SystemExit("Se requiere --backup")
    backup = args.backup.resolve()
    if backup.parent != base.resolve() or not backup.name.startswith("pre_v4_"):
        raise SystemExit("Copia fuera del directorio esperado")
    before = json.loads((backup / "before.json").read_text(encoding="utf-8"))
    if args.action == "seal":
        save(backup / "after.json", {name: digest(path) for name, path in candidates(plugin).items()})
        print("Sellado", backup)
        return
    after = json.loads((backup / "after.json").read_text(encoding="utf-8"))
    changed = [name for name in set(before) | set(after) if before.get(name) != after.get(name)]
    for name in changed:
        live = checked(plugin, name)
        if not live.is_file() or digest(live) != after.get(name):
            raise SystemExit(f"Archivo cambiado después del despliegue: {name}")
        if name in before and digest(checked(backup / "before", name)) != before[name]:
            raise SystemExit(f"Copia inválida: {name}")
    if not args.apply:
        print("Restauración verificada, archivos:", len(changed))
        return
    for name in changed:
        live = checked(plugin, name)
        saved = checked(backup / "after", name)
        saved.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(live, saved)
        if name in before:
            shutil.copy2(checked(backup / "before", name), live)
        else:
            live.unlink()
    print("Restauración completada", backup)


if __name__ == "__main__":
    main()
