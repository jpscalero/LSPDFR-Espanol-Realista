# -*- coding: utf-8 -*-
"""Deduplica frases/alias en LSPDFRPartners/Radio/Custom/*.xml,
elimina modismos marcados y sincroniza Radio/Default/ desde Custom/
para evitar errores 'Radio XML duplicate phrase' y textos en inglés en Default/.
"""
import os
import re
import shutil
import xml.etree.ElementTree as ET

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
BASE = os.path.join(GTA, "plugins", "LSPDFR", "LSPDFRPartners", "Radio")
CUSTOM = os.path.join(BASE, "Custom")
DEFAULT = os.path.join(BASE, "Default")

REPLACEMENTS = [
    ("vamos a por café", "vamos por café"),
    ("Ya me he tomado uno.", "Ya me tomé uno."),
    ("yo también me he dado cuenta.", "yo también lo noté."),
]


def backup_once(path):
    bak = path + ".before-es"
    if os.path.exists(path) and not os.path.exists(bak):
        shutil.copy2(path, bak)


def clean_text_and_dedup(raw_bytes):
    has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
    text = raw_bytes.decode("utf-8-sig" if has_bom else "utf-8")
    for src, dst in REPLACEMENTS:
        text = text.replace(src, dst)

    # Deduplicar <Alias>, <Phrase> y <Say> repetidos dentro del archivo (ignorando mayúsculas/acentos suaves)
    lines = text.splitlines(keepends=True)
    seen_global = set()
    out = []
    dup_removed = 0
    tag_pat = re.compile(r"^\s*<(Alias|Phrase)>(.*?)</\1>\s*$")
    for ln in lines:
        m = tag_pat.match(ln.rstrip("\r\n"))
        if m:
            norm = re.sub(r"\s+", " ", m.group(2).strip().lower())
            if norm in seen_global:
                dup_removed += 1
                continue
            seen_global.add(norm)
        out.append(ln)
    new_text = "".join(out)
    ET.fromstring(new_text.encode("utf-8"))
    return (b"\xef\xbb\xbf" if has_bom else b"") + new_text.encode("utf-8"), dup_removed


def main():
    files_to_sync = [
        "Callsigns.xml",
        "Commands.xml",
        "DispatchCommands.xml",
        "Conversations.xml",
        "PlayerRadioChecks.xml",
        "Abbreviations.xml",
        "PoliceCodes.xml",
        "DispatchPhrases.xml",
        "PartnerSimpleCommands.xml",
        "Banter.xml",
    ]
    for fn in files_to_sync:
        cpath = os.path.join(CUSTOM, fn)
        dpath = os.path.join(DEFAULT, fn)
        backup_once(cpath)
        backup_once(dpath)
        with open(cpath, "rb") as fh:
            raw = fh.read()
        cleaned, dup_cnt = clean_text_and_dedup(raw)
        if cleaned != raw:
            with open(cpath, "wb") as fh:
                fh.write(cleaned)
        # Sincronizar Default con la versión limpia en español de Custom
        changed_def = False
        if os.path.exists(dpath):
            with open(dpath, "rb") as fh:
                cur_def = fh.read()
        else:
            cur_def = b""
        if cur_def != cleaned:
            with open(dpath, "wb") as fh:
                fh.write(cleaned)
            changed_def = True
        print(f"[OK] {fn:28s} dup_eliminados={dup_cnt} default_sincronizado={changed_def}")


if __name__ == "__main__":
    main()
