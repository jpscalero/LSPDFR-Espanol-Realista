"""Install selected local replacements and intact DLCs through LML.

Dry-run by default. Variants sharing a slot are installed disabled.
Texture-only and unidentified archives are reported, never guessed.
"""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import time
import xml.etree.ElementTree as ET
from pathlib import Path

# prefix, package name, model slot, optional path filter, enabled, ELS basename
REPLACEMENTS = (
    ("a9f371", "CNP_C4", "police", "(Dracos)", True, "POLICE.xml"),
    ("08b9a2", "CNP_Jumpy", "police3", "", True, "POLICE3.xml"),
    ("0dfc60", "GC_Leon", "sheriff", "", True, "sheriff.xml"),
    ("13699b", "CNP_EC135", "polmav", "", True, ""),
    ("567e0e", "SAMUR_Ambulancia", "ambulance", "", True, "ambulance.xml"),
    ("840cf9", "MAPFRE_Grua", "towtruck", "", True, ""),
    ("87d568", "SUMMA_Helicoptero", "swift2", "", True, ""),
    ("885bed", "CNP_BMW", "policeb", "", True, ""),
    ("f62652", "Bomberos_LandRover", "fbi2", "", True, ""),
    ("3183b4", "DGT_Zafira", "police", "", False, ""),
    ("47f70d", "PM_Mondeo", "police3", "", True, "POLICE3.xml"),
    ("a7f8d6", "CNP_Altea", "police3", "", False, "POLICE3.xml"),
    ("8887c8", "GC_BMW", "policeb", "", False, ""),
    ("4bc2cd", "SAMUR_Uniforme", "s_m_m_paramedic_01", "", True, ""),
    ("6bed81", "CNP_UPR_Uniforme", "s_m_y_cop_01", "", True, ""),
    ("90d91d", "CNP_UIP_Uniforme", "s_m_y_swat_01", "", True, ""),
    ("d5bbb1", "GC_USECIC_Uniforme", "s_m_y_sheriff_01", "", True, ""),
)
DLC = (("06c2fa", "SAMUR_Addon", "packsamur"), ("1bef0c", "GC_Pathfinder", "pathfigc"))
DLC_VCFS = {
    "06c2fa": ("bmwdgpe.xml", "bmwsamur.xml", "porschesamur.xml", "sprintersamur.xml"),
    "1bef0c": ("pathfigc.xml", "pathfigar.xml", "pathfiff.xml"),
}


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def folder_sha(folder):
    h = hashlib.sha256()
    for path in sorted(p for p in folder.rglob("*") if p.is_file()):
        h.update(path.relative_to(folder).as_posix().encode("utf-8"))
        h.update(bytes.fromhex(sha(path)))
    return h.hexdigest()


def write_xml(root, path):
    ET.indent(root, space="  ")
    ET.ElementTree(root).write(path, encoding="utf-8", xml_declaration=True)


def find_file(folder, name, contains=""):
    matches = [p for p in folder.rglob("*") if p.is_file()
               and p.name.lower() == name.lower() and contains.lower() in str(p).lower()]
    if len(matches) != 1:
        raise ValueError(f"{folder.name}: {name}: {len(matches)} coincidencias")
    return matches[0]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--stage", type=Path, required=True)
    parser.add_argument("--gta", type=Path, required=True)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    if args.apply and os.name == "nt":
        processes = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/NH"],
                                   capture_output=True, text=True, check=True)
        if "gta5.exe" in processes.stdout.lower():
            raise SystemExit("GTA5.exe activo")
    lml = args.gta / "lml"
    mods = lml / "mods.xml"
    tree = ET.parse(mods, parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True)))
    modlist = tree.getroot().find("Mods")
    if modlist is None:
        raise SystemExit("Formato mods.xml desconocido")
    existing = {m.get("folder", "").lower() for m in modlist.findall("Mod")}
    plans = []
    for prefix, label, slot, contains, enabled, vcf in REPLACEMENTS:
        folder = args.stage / prefix
        model = find_file(folder, slot + ".ydd" if slot.startswith("s_m_") else slot + ".yft", contains)
        files = [p for p in model.parent.iterdir() if p.is_file() and
                 p.suffix.lower() in (".yft", ".ytd", ".ydd", ".ymt") and
                 p.stem.lower() in (slot, slot + "_hi", slot + "+hi", slot + "_p")]
        if not files:
            raise ValueError(f"Sin modelos para {label}")
        vcf_path = find_file(folder, vcf) if vcf else None
        plans.append((label, enabled, files, vcf_path, None))
    for prefix, label, dlcname in DLC:
        rpf = find_file(args.stage / prefix, "dlc.rpf")
        with rpf.open("rb") as stream:
            magic = stream.read(4)
        if magic != b"7FPR":
            raise ValueError(f"RPF inválido: {rpf}")
        vcfs = [find_file(args.stage / prefix, name) for name in DLC_VCFS[prefix]]
        plans.append((label, True, [rpf], vcfs, dlcname))
    for label, enabled, files, vcf, dlc in plans:
        name = "ES_" + label
        if name.lower() in existing or (lml / name).exists():
            raise SystemExit(f"Ya existe {name}. Revise antes de repetir la instalación.")
        for item in (vcf if isinstance(vcf, list) else [vcf] if vcf else []):
            if ET.parse(item).getroot().tag.lower() != "vcfroot":
                raise ValueError(f"VCF no reconocido: {item}")
        print("APLICAR" if args.apply else "SIMULAR", name, "activo" if enabled else "inactivo",
              "DLC" if dlc else ",".join(p.name for p in files))
        for p in files:
            if p.suffix.lower() == ".ytd" and p.stat().st_size > 24 * 1024**2:
                print("AVISO textura > 24 MiB", p.name, p.stat().st_size)
    if not args.apply:
        print("Sin cambios. No se desactivan paquetes US.")
        return
    stamp = time.strftime("%Y%m%d_%H%M%S")
    backup = args.gta / "plugins/LSPDFR/EcoSystem/backups" / ("spanish_" + stamp)
    backup.mkdir(parents=True, exist_ok=False)
    shutil.copy2(mods, backup / "mods.xml")
    journal = {"mods": str(mods), "created": [], "els": []}
    journal_path = backup / "journal.json"
    def save_journal():
        journal_path.write_text(json.dumps(journal, ensure_ascii=False, indent=2), encoding="utf-8")
    save_journal()
    for label, enabled, files, vcf, dlc in plans:
        name = "ES_" + label
        target = lml / name
        target.mkdir()
        journal["created"].append(str(target))
        save_journal()
        root = ET.Element("EasyInstall")
        for key, value in (("Name", name), ("Author", "Local"), ("Version", "1.0"),
                           ("Link", ""), ("Metadata", "")):
            ET.SubElement(root, key).text = value
        if dlc:
            ET.SubElement(root, "MountName").text = dlc
            resource = ET.SubElement(ET.SubElement(root, "Resources"), "Resource",
                                     name=dlc, scriptName=dlc)
            ET.SubElement(resource, "DlcRpf").text = "content/dlc.rpf"
            (target / "content").mkdir()
            shutil.copy2(files[0], target / "content/dlc.rpf")
        else:
            resource = ET.SubElement(ET.SubElement(root, "Resources"), "Resource",
                                     name=name, scriptName=name.lower())
            ET.SubElement(resource, "StreamingFiles").text = "replace"
            (target / "replace").mkdir()
            for f in files:
                filename = f.name.replace("police3", "police2") if label == "PM_Mondeo" else f.name
                shutil.copy2(f, target / "replace" / filename)
        write_xml(root, target / "install.xml")
        mod = ET.SubElement(modlist, "Mod", folder=name)
        for key, value in (("Name", name), ("Enabled", str(enabled).lower()), ("Overwrite", "false")):
            ET.SubElement(mod, key).text = value
        ET.SubElement(mod, "DisabledGroups")
        for item in (vcf if isinstance(vcf, list) else [vcf] if vcf else []) if enabled else []:
            filename = "POLICE2.xml" if label == "PM_Mondeo" else item.name
            dest = args.gta / "ELS/pack_default" / filename
            dest.parent.mkdir(parents=True, exist_ok=True)
            old = None
            if dest.exists():
                old = backup / ("ELS_" + filename)
                shutil.copy2(dest, old)
            journal["els"].append({"target": str(dest), "backup": str(old) if old else None,
                                   "new_sha256": sha(item)})
            save_journal()
            shutil.copy2(item, dest)
    order = tree.getroot().find("LoadOrder")
    if order is None:
        raise ValueError("Falta LoadOrder")
    ordered = {m.text for m in order.findall("Mod")}
    for label, enabled, *_ in plans:
        name = "ES_" + label
        if enabled and name not in ordered:
            ET.SubElement(order, "Mod").text = name
            ordered.add(name)
    write_xml(tree.getroot(), mods)
    journal["mods_sha256"] = sha(mods)
    journal["folder_sha256"] = {p: folder_sha(Path(p)) for p in journal["created"]}
    save_journal()
    print("Backup y registro de reversión", backup)


if __name__ == "__main__":
    main()
