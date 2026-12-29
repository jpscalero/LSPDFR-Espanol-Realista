"""Stage the user's selected local archives without executing their contents."""
import argparse
import hashlib
import json
import subprocess
from pathlib import Path, PurePosixPath

PREFIXES = (
    "06c2fa", "08b9a2", "0dfc60", "13699b", "1bef0c", "3183b4",
    "47f70d", "4bc2cd", "567e0e", "6bed81", "75b8e1", "7d5c91",
    "840cf9", "87d568", "885bed", "8887c8", "90d91d", "a7f8d6",
    "a9f371", "b8123c", "d5bbb1", "e8ff50", "f62652", "5b2c93",
    "a2c733", "6d7c2d",
)


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--downloads", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    records = []
    for prefix in PREFIXES:
        matches = [p for p in args.downloads.iterdir()
                   if p.is_file() and p.name.lower().startswith(prefix + "-")
                   and p.suffix.lower() in (".rar", ".zip")]
        if len(matches) != 1:
            records.append({"prefix": prefix, "error": f"{len(matches)} coincidencias"})
            continue
        archive = matches[0]
        checksum = sha256(archive)
        destination = args.out / prefix
        marker = destination / ".source.sha256"
        if destination.exists():
            if not marker.exists() or marker.read_text().strip() != checksum:
                raise RuntimeError(f"Destino existente sin verificar: {destination}")
        else:
            listing = subprocess.run(["tar.exe", "-tf", str(archive)], capture_output=True, check=True)
            try:
                listing_text = listing.stdout.decode("utf-8")
            except UnicodeDecodeError:
                listing_text = listing.stdout.decode("cp1252")
            for name in listing_text.splitlines():
                path = PurePosixPath(name.replace("\\", "/"))
                if path.is_absolute() or ".." in path.parts or any(":" in p for p in path.parts):
                    raise ValueError(f"Ruta no segura en {archive.name}: {name}")
            verbose = subprocess.run(["tar.exe", "-tvf", str(archive)], capture_output=True, check=True)
            if any(line[:1] in (b"l", b"h") for line in verbose.stdout.splitlines()):
                raise ValueError(f"Enlace no permitido en {archive.name}")
            destination.mkdir()
            subprocess.run(["tar.exe", "-xf", str(archive), "-C", str(destination)], check=True)
            marker.write_text(checksum, encoding="ascii")
        files = [p for p in destination.rglob("*") if p.is_file() and p != marker]
        records.append({"prefix": prefix, "archive": archive.name, "sha256": checksum,
                        "files": len(files), "large_ytd": [
                            {"path": p.relative_to(destination).as_posix(), "bytes": p.stat().st_size}
                            for p in files if p.suffix.lower() == ".ytd" and p.stat().st_size > 24 * 1024**2]})
        print(prefix, archive.name, len(files), flush=True)
    (args.out / "inventory.json").write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding="utf-8")
    if any("error" in record for record in records):
        raise SystemExit("Faltan archivos o hay coincidencias ambiguas. Consulte inventory.json.")


if __name__ == "__main__":
    main()
