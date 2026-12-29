"""Reversible, hash-checked file changes. Plans map relative paths to source files or null."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import uuid


def game_closed():
    if os.name == "nt":
        result = subprocess.run(
            ["powershell", "-NoProfile", "-NonInteractive", "-Command",
             "if (Get-Process GTA5,RAGEPluginHook -ErrorAction SilentlyContinue) { exit 1 }"],
            check=False)
        if result.returncode:
            raise RuntimeError("Cierra GTA5.exe y RAGEPluginHook.exe antes de modificar el juego.")


def digest(path):
    if not path.exists():
        return None
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def target(root, relative):
    root = Path(root).resolve()
    p = (root / relative).resolve()
    if not p.is_relative_to(root) or p == root:
        raise ValueError(f"Ruta fuera del destino: {relative}")
    return p


def atomic_copy(source, destination):
    destination.parent.mkdir(parents=True, exist_ok=True)
    fd, name = tempfile.mkstemp(dir=destination.parent, prefix=".eco-")
    os.close(fd)
    tmp = Path(name)
    try:
        shutil.copy2(source, tmp)
        with tmp.open("rb+") as stream:
            os.fsync(stream.fileno())
        os.replace(tmp, destination)
    finally:
        tmp.unlink(missing_ok=True)


def save_journal(path, data):
    fd, name = tempfile.mkstemp(dir=path.parent, prefix=".journal-")
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as stream:
            json.dump(data, stream, indent=2, ensure_ascii=False)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(name, path)
    finally:
        Path(name).unlink(missing_ok=True)


def restore(journal, guard=game_closed):
    guard()
    journal = Path(journal).resolve()
    data = json.loads(journal.read_text(encoding="utf-8"))
    root = Path(data["root"])
    # Check every target and backup before making any change.
    for row in data["files"]:
        dst = target(root, row["path"])
        if digest(dst) not in (row["before"], row["after"]):
            raise RuntimeError(f"Cambio externo en {dst}; se conserva el diario.")
        if row["before"] is not None and digest(journal.parent / row["backup"]) != row["before"]:
            raise RuntimeError(f"Respaldo inválido: {row['path']}")
    for row in reversed(data["files"]):
        guard()
        dst = target(root, row["path"])
        if digest(dst) == row["before"]:
            continue
        if row["before"] is None:
            dst.unlink(missing_ok=True)
        else:
            atomic_copy(journal.parent / row["backup"], dst)
        if digest(dst) != row["before"]:
            raise RuntimeError(f"Fallo restaurando {dst}")
    data["state"] = "restored"
    save_journal(journal, data)


def apply(root, plan, backup_root, guard=game_closed):
    guard()
    root = Path(root).resolve()
    backup_root = Path(backup_root).resolve()
    if backup_root.is_relative_to(root):
        raise ValueError("Los respaldos deben estar fuera del destino.")
    folder = backup_root / uuid.uuid4().hex
    folder.mkdir(parents=True)
    journal = folder / "journal.json"
    rows = []
    seen = set()
    for relative, source in plan.items():
        dst = target(root, relative)
        if dst in seen:
            raise ValueError(f"Destino duplicado: {dst}")
        seen.add(dst)
        before = digest(dst)
        after = digest(Path(source)) if source is not None else None
        if source is not None and after is None:
            raise FileNotFoundError(source)
        if before == after:
            continue
        backup = f"files/{len(rows):06d}.bak"
        if before is not None:
            atomic_copy(dst, folder / backup)
            if digest(folder / backup) != before:
                raise RuntimeError(f"Respaldo inválido: {dst}")
        rows.append(dict(path=str(dst.relative_to(root)), before=before, after=after,
                         backup=backup if before is not None else None,
                         source=str(Path(source).resolve()) if source is not None else None))
    data = dict(root=str(root), state="prepared", files=rows)
    save_journal(journal, data)
    try:
        for row in rows:
            guard()
            dst = target(root, row["path"])
            if digest(dst) != row["before"]:
                raise RuntimeError(f"Cambio concurrente: {dst}")
            if row["after"] is None:
                dst.unlink()
            else:
                if digest(Path(row["source"])) != row["after"]:
                    raise RuntimeError(f"Fuente modificada: {row['source']}")
                atomic_copy(Path(row["source"]), dst)
            if digest(dst) != row["after"]:
                raise RuntimeError(f"Verificación fallida: {dst}")
        data["state"] = "applied"
        save_journal(journal, data)
    except Exception:
        restore(journal, guard)
        raise
    return journal


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest="command", required=True)
    a = sub.add_parser("apply")
    a.add_argument("--root", required=True)
    a.add_argument("--plan", required=True)
    a.add_argument("--backups", required=True)
    r = sub.add_parser("restore")
    r.add_argument("journal")
    args = parser.parse_args()
    if args.command == "apply":
        print(apply(args.root, json.loads(Path(args.plan).read_text(encoding="utf-8")), args.backups))
    else:
        restore(args.journal)
