"""Read XML metadata from an unencrypted RPF7 without modifying the archive."""
import argparse
import struct
import zlib
from pathlib import Path


def entries(stream):
    magic, count, names_size, encryption = struct.unpack("<4sIII", stream.read(16))
    if magic != b"7FPR" or encryption not in (0, 0x4E45504F):
        raise ValueError("RPF cifrado o formato no admitido")
    if count > 1000000 or names_size > 64 * 1024**2:
        raise ValueError("Cabecera RPF inválida")
    table = stream.read(count * 16)
    names = stream.read(names_size)
    for i in range(count):
        block = table[i * 16:(i + 1) * 16]
        a, b, c, d = struct.unpack("<IIII", block)
        if b == 0x7FFFFF00:
            offset = a
            kind = "directory"
            size = sector = encrypted = 0
        else:
            packed = int.from_bytes(block[:8], "little")
            offset = packed & 0xFFFF
            size = (packed >> 16) & 0xFFFFFF
            sector = (packed >> 40) & 0xFFFFFF
            encrypted = d
            kind = "resource" if sector & 0x800000 else "binary"
        end = names.find(b"\0", offset)
        if end < 0:
            raise ValueError("Nombre RPF inválido")
        yield names[offset:end].decode("utf-8", errors="replace"), kind, size, sector, encrypted, c


def read_binary(stream, entry):
    name, kind, size, sector, encrypted, uncompressed = entry
    if kind != "binary" or encrypted or uncompressed > 32 * 1024**2:
        raise ValueError("Entrada no legible como metadatos")
    stream.seek(sector * 512)
    data = stream.read(size or uncompressed)
    return zlib.decompress(data, -15) if size else data


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("rpf", type=Path)
    parser.add_argument("--xml", default="vehicles.meta")
    args = parser.parse_args()
    with args.rpf.open("rb") as stream:
        found = [e for e in entries(stream) if e[0].lower() == args.xml.lower()]
        if not found:
            raise SystemExit("Entrada no encontrada")
        for entry in found:
            print(read_binary(stream, entry).decode("utf-8-sig"))


if __name__ == "__main__":
    main()
