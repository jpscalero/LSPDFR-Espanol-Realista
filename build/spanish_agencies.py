"""Build Spanish display templates from local LSPDFR schemas, or apply verified models."""
import argparse
import json
import os
import re
import shutil
import subprocess
import time
import xml.etree.ElementTree as ET
from pathlib import Path

FILES = {
    "agency": "lspdfr/data/agency.xml",
    "duty_selection": "lspdfr/data/duty_selection.xml",
    "DefaultRegions": "plugins/LSPDFR/UltimateBackup/DefaultRegions.xml",
    "CustomRegions": "plugins/LSPDFR/UltimateBackup/CustomRegions.xml",
    "SpecialUnits": "plugins/LSPDFR/UltimateBackup/SpecialUnits.xml",
}
NAMES = {
    "lspd": ("Policía Nacional", "CNP"),
    "lssd": ("Guardia Civil", "GC"),
    "sahp": ("Guardia Civil de Tráfico", "ATGC"),
    "lspd_swat": ("Policía Nacional UIP", "UIP"),
    "lssd_swat": ("Guardia Civil GRS", "GRS"),
    "noose": ("Policía Nacional GEO", "GEO"),
    "lspd_asu": ("Servicio Aéreo de Policía Nacional", "SMA"),
    "noose_asu": ("Servicio Aéreo", "SA"),
    "lsfd": ("Servicios Sanitarios SAMUR / SUMMA", "112"),
    "lsfd_fire": ("Bomberos", "BOM"),
}
VANILLA = {
    "police", "police2", "police3", "police4", "policeb", "polmav", "ambulance",
    "firetruk", "towtruck", "towtruck2", "flatbed", "romero", "speedo", "fbi",
    "fbi2", "sheriff", "sheriff2", "policet", "pranger", "swift2", "riot",
    "crusader", "barracks",
}
REGIONS = {
    "LocalPatrol": "lspd",
    "FemaleLocalPatrol": "lspd",
    "K9LocalPatrol": "lspd",
    "StatePatrol": "sahp",
    "FemaleStatePatrol": "sahp",
    "K9StatePatrol": "sahp",
    "LocalSWAT": "lspd_swat",
    "NooseSWAT": "noose",
    "LocalAir": "lspd_asu",
    "NooseAir": "noose_asu",
    "Ambulance": "lsfd",
    "FireTruck": "lsfd_fire",
    "Coroner": "forensics",
    "PoliceTransport": "lspd_transport",
}


def read(p):
    return ET.parse(p, parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True)))


def save(tree, p):
    ET.indent(tree, space="  ")
    tree.write(p, encoding="utf-8", xml_declaration=False)


def fallback(key, old=""):
    old = old.lower()
    if old in VANILLA:
        return old
    if key in ("fire", "lsfd_fire"):
        return "firetruk"
    if key in ("ems", "lsfd"):
        return "ambulance"
    if key == "tow":
        return "towtruck"
    if key == "forensics":
        return "romero"
    if key == "air_ems":
        return "swift2"
    if key.endswith("_asu"):
        return "polmav"
    if key == "lssd_motor":
        return "gcbmw" if "gcbmw" in VANILLA else "policeb"
    if key == "pmm":
        return "police2"
    if key == "lspd_motor":
        return "policeb"
    if key == "lspd_transport":
        return "policet"
    if key in ("noose", "lspd_swat", "lssd_swat"):
        return "police3"
    if key == "fib":
        return "fbi"
    if key == "military":
        return "crusader"
    if key == "lssd":
        return "sheriff"
    if key == "sahp":
        return "sheriff"
    return "police"


def resolve_context_key(node, current_key, section_tag, special_name):
    if node.tag == "Agency" and node.find("ScriptName") is not None:
        return node.findtext("ScriptName", "").lower(), section_tag, special_name
    if node.tag == "Loadout":
        lname = (node.findtext("Name") or "").lower()
        if "local" in lname or "municipal" in lname:
            return "pmm", section_tag, special_name
        if "motor" in lname:
            return ("lssd_motor" if current_key == "lssd" else ("lssd_motor" if current_key == "sahp" else "lspd_motor")), section_tag, special_name
        if "transport" in lname:
            return ("lssd_transport" if current_key == "lssd" else "lspd_transport"), section_tag, special_name
        if "off road" in lname:
            return ("lssd_swat" if current_key == "lssd" else ("sahp" if current_key == "sahp" else "lspd_transport")), section_tag, special_name
        return current_key, section_tag, special_name
    if node.tag in REGIONS:
        return REGIONS[node.tag], node.tag, special_name
    if node.tag == "SpecialUnit":
        sname = node.get("name", "") or special_name
        role = node.get("role", "").lower()
        if role == "medic":
            return "ems", section_tag, sname
        if role == "fireman":
            return "fire", section_tag, sname
        low = sname.lower()
        if "air ambulance" in low:
            return "air_ems", section_tag, sname
        if "air swat" in low:
            return "noose_asu", section_tag, sname
        if "motorizada" in low or "motor" in low:
            return "lspd_motor", section_tag, sname
        if "military" in low:
            return "military", section_tag, sname
        if "fib" in low:
            return "fib", section_tag, sname
        return "lspd", section_tag, sname
    if node.tag == "CustomRegion":
        label = (node.get("label") or "").lower()
        if "park" in label or "seprona" in label:
            return "sapr", section_tag, special_name
        if "tráfico" in label or "trafico" in label or "carretera" in label:
            return "sahp", section_tag, special_name
        if "municipal" in label or "local" in label:
            return "pmm", section_tag, special_name
        if "aeropuerto" in label or "alta seguridad" in label:
            return "lspd", section_tag, special_name
        return current_key, section_tag, special_name
    if node.tag in ("LosSantosCounty", "BlaineCounty"):
        if special_name:
            low = special_name.lower()
            if "motor" in low:
                return "lssd_motor", section_tag, special_name
            if "air ambulance" in low:
                return "air_ems", section_tag, special_name
            if "air swat" in low:
                return "lssd_asu", section_tag, special_name
            if "military" in low:
                return "military", section_tag, special_name
            if "fib" in low:
                return "fib", section_tag, special_name
            if "medic" in low or "fire" in low:
                return current_key, section_tag, special_name
            if "intercep" in low:
                return "sahp", section_tag, special_name
            return "lssd", section_tag, special_name
        if section_tag == "LocalAir":
            return "lssd_asu", section_tag, special_name
        if section_tag in ("LocalPatrol", "FemaleLocalPatrol", "K9LocalPatrol", "PoliceTransport"):
            return "lssd", section_tag, special_name
        if section_tag == "LocalSWAT":
            return "lssd_swat", section_tag, special_name
        if section_tag in ("StatePatrol", "FemaleStatePatrol", "K9StatePatrol"):
            return "sahp", section_tag, special_name
    elif node.tag == "NorthYankton":
        if section_tag in ("LocalPatrol", "FemaleLocalPatrol", "K9LocalPatrol"):
            return "lssd", section_tag, special_name
        if section_tag == "LocalSWAT":
            return "lssd_swat", section_tag, special_name
        if section_tag in ("StatePatrol", "FemaleStatePatrol", "K9StatePatrol"):
            return "sahp", section_tag, special_name
    return current_key, section_tag, special_name


def visit(node, key, models, available, apply_models, rotation=None, section_tag="", special_name=""):
    if rotation is None:
        rotation = {}
    if not isinstance(node.tag, str):
        return
    key, section_tag, special_name = resolve_context_key(node, key, section_tag, special_name)
    if node.tag == "Vehicle" and node.text:
        old = node.text.strip().lower()
        chosen = [
            m.lower() for m in models.get(key, [])
            if isinstance(m, str) and re.fullmatch(r"[a-z0-9_]+", m.lower()) and m.lower() in available
        ]
        if not chosen and key == "pmm":
            chosen = [m.lower() for m in models.get("lspd", []) if isinstance(m, str) and re.fullmatch(r"[a-z0-9_]+", m.lower()) and m.lower() in available]
        if not chosen and key == "lssd_asu":
            chosen = [m.lower() for m in models.get("lssd", []) if isinstance(m, str) and m.lower() in available]
        if apply_models and chosen:
            if old == "policet" and "policet" in available and key not in ("lssd", "lssd_swat", "lssd_motor"):
                node.text = "policet"
            elif old == "police2" and key == "lspd" and "police2" in available:
                node.text = "police2"
            elif old in chosen:
                node.text = old
            else:
                index = rotation.get(key, 0)
                node.text = chosen[index % len(chosen)]
                rotation[key] = index + 1
        elif apply_models and old in available:
            node.text = old
        elif apply_models:
            node.text = fallback(key, old)
        else:
            node.text = fallback(key, old)
    for child in node:
        visit(child, key, models, available, apply_models, rotation, section_tag, special_name)


def discover_available_models(gta):
    available = set(VANILLA)
    enabled = []
    for mod in read(gta / "lml/mods.xml").getroot().findall("./Mods/Mod"):
        folder = mod.get("folder", "")
        if folder and Path(folder).name == folder and mod.findtext("Enabled", "").lower() == "true":
            enabled.append(gta / "lml" / folder)
    from inspect_open_rpf import entries, read_binary
    for folder in enabled:
        for rpf in folder.rglob("dlc.rpf"):
            try:
                with rpf.open("rb") as stream:
                    meta = next((e for e in entries(stream) if e[0].lower() == "vehicles.meta"), None)
                    if meta:
                        available.update(
                            (e.text or "").strip().lower()
                            for e in ET.fromstring(read_binary(stream, meta)).iter("modelName")
                        )
            except (OSError, ValueError, ET.ParseError, StopIteration):
                pass
        for f in folder.rglob("vehicles.meta"):
            try:
                available.update((e.text or "").strip().lower() for e in ET.parse(f).iter("modelName"))
            except (OSError, ET.ParseError):
                pass
        for f in folder.rglob("*.yft"):
            if not f.stem.lower().endswith("_hi"):
                available.add(f.stem.lower())
    return available


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--gta", type=Path, required=True)
    p.add_argument("--templates", type=Path, required=True)
    p.add_argument("--apply", action="store_true")
    p.add_argument("--refresh-templates", action="store_true")
    x = p.parse_args()
    g = x.gta.resolve()
    t = x.templates.resolve()
    if x.apply and x.refresh_templates:
        raise SystemExit("Selecciona una sola operación")
    if x.apply and os.name == "nt":
        out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/NH"], capture_output=True, text=True).stdout.lower()
        if "gta5.exe" in out:
            raise SystemExit("GTA5.exe activo")
    if x.refresh_templates:
        t.mkdir(parents=True, exist_ok=True)
        for key, rel in FILES.items():
            tree = read(g / rel)
            root = tree.getroot()
            if key == "agency":
                for ag in root.findall("Agency"):
                    script = ag.findtext("ScriptName", "").lower()
                    if script in NAMES:
                        for tag, value in zip(("Name", "ShortName"), NAMES[script]):
                            el = ag.find(tag)
                            if el is not None:
                                el.text = value
            visit(root, "lspd", {}, set(), False)
            save(tree, t / (key + ".es.xml"))
        print("Plantillas actualizadas en", t)
        return

    models = json.loads((t / "models.json").read_text(encoding="utf-8-sig"))
    available = discover_available_models(g)
    for key, items in models.items():
        for m in items:
            if m.lower() not in available:
                print("Reserva vanilla para modelo ausente:", key, m)
    stamp = time.strftime("%Y%m%d_%H%M%S")
    backups = []
    for key, rel in FILES.items():
        target = g / rel
        tree = read(t / (key + ".es.xml"))
        visit(tree.getroot(), "lspd", models, available, True)
        if key == "agency" and "police2" in available:
            from repair_lml_v4 import add_local_loadout
            add_local_loadout(tree.getroot())
        print("APLICAR" if x.apply else "SIMULAR", target)
        if x.apply:
            if not target.is_file():
                raise SystemExit("Destino inexistente: " + str(target))
            backup = target.with_name(target.name + ".bak_es_" + stamp)
            if backup.exists():
                raise SystemExit("Backup existente: " + str(backup))
            shutil.copy2(target, backup)
            backups.append((backup, target))
            save(tree, target)
    if x.apply:
        cfg = g / "plugins/LSPDFR/EcoSystem/Resources/EcoEmergencyDispatch/config.json"
        if cfg.exists():
            backup = cfg.with_name(cfg.name + ".bak_es_" + stamp)
            shutil.copy2(cfg, backup)
            backups.append((backup, cfg))
            data = json.loads(cfg.read_text(encoding="utf-8-sig"))
            defaults = {
                "fire": ["firetruk"],
                "ems": ["ambulance"],
                "tow": ["towtruck"],
                "forensics": ["romero", "speedo"],
            }
            for key, van in defaults.items():
                valid = [m for m in models.get(key, []) if m.lower() in available]
                seen = {v.lower() for v in valid}
                for item in van:
                    if item.lower() not in seen:
                        valid.append(item)
                        seen.add(item.lower())
                data[key + "Models"] = valid
            cfg.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        for b, d in backups:
            print('Rollback: Copy-Item -LiteralPath "' + str(b) + '" -Destination "' + str(d) + '" -Force')


if __name__ == "__main__":
    main()
