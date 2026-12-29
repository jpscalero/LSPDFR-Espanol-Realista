"""Repair the installed Spanish LML setup. Dry-run unless --apply is given."""
import argparse
import copy
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time
import xml.etree.ElementTree as ET


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def read_xml(path):
    return ET.parse(path, parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True)))


def xml_bytes(root, declaration=True):
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=declaration)


def check_game_closed():
    if os.name == "nt":
        result = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/NH"],
                                capture_output=True, text=True, check=True)
        if "gta5.exe" in result.stdout.lower():
            raise SystemExit("GTA5.exe está activo.")


def add_local_loadout(root):
    agency = next(a for a in root.findall("Agency") if a.findtext("ScriptName") == "lspd")
    if any(l.findtext("Name") == "Policía Local" for l in agency.findall("Loadout")):
        return
    patrol = next(l for l in agency.findall("Loadout") if l.findtext("Name") == "Patrol Unit")
    local = copy.deepcopy(patrol)
    local.set("chance", "30")
    local.find("Name").text = "Policía Local"
    vehicles = local.find("Vehicles")
    for child in list(vehicles):
        vehicles.remove(child)
    ET.SubElement(vehicles, "Vehicle").text = "police2"
    agency.append(local)


def make_addon_install(name, mount_name):
    root = ET.Element("EasyInstall")
    ET.SubElement(root, "Name").text = name
    ET.SubElement(root, "Author").text = "Local"
    ET.SubElement(root, "Version").text = "1.0"
    ET.SubElement(root, "Link")
    ET.SubElement(root, "Metadata")
    ET.SubElement(root, "MountName").text = mount_name
    resources = ET.SubElement(root, "Resources")
    resource = ET.SubElement(resources, "Resource", name=mount_name, scriptName=mount_name.lower())
    ET.SubElement(resource, "DlcRpf").text = "content/dlc.rpf"
    return xml_bytes(root, declaration=True)


def make_visualsettings_install():
    root = ET.Element("EasyInstall")
    ET.SubElement(root, "Name").text = "ES_VisualSettings"
    ET.SubElement(root, "Author").text = "Local"
    ET.SubElement(root, "Version").text = "1.0"
    ET.SubElement(root, "Link")
    ET.SubElement(root, "Metadata")
    resources = ET.SubElement(root, "Resources")
    resource = ET.SubElement(resources, "Resource", name="ES_VisualSettings", scriptName="es_visualsettings")
    rep = ET.SubElement(resource, "FileReplacement")
    ET.SubElement(rep, "GamePath").text = "update:/common/data/visualsettings.dat"
    ET.SubElement(rep, "FilePath").text = "replace/update/common/data/visualsettings.dat"
    return xml_bytes(root, declaration=True)


def make_datafiles_install(name, script_name, folder="data"):
    root = ET.Element("EasyInstall")
    ET.SubElement(root, "Name").text = name
    ET.SubElement(root, "Author").text = "Local"
    ET.SubElement(root, "Version").text = "1.0"
    ET.SubElement(root, "Link")
    ET.SubElement(root, "Metadata")
    resources = ET.SubElement(root, "Resources")
    resource = ET.SubElement(resources, "Resource", name=name, scriptName=script_name)
    ET.SubElement(resource, "DataFiles").text = folder
    return xml_bytes(root, declaration=True)


def update_ini_lines(path, updates):
    raw = path.read_text(encoding="utf-8-sig")
    newline = "\r\n" if "\r\n" in raw else "\n"
    lines = raw.splitlines()
    seen = set()
    new_lines = []
    for line in lines:
        stripped = line.strip()
        replaced = False
        if stripped and not stripped.startswith((";", "#", "//", "[")) and "=" in line:
            key, _, _ = line.partition("=")
            clean_key = key.strip()
            for target_key, (new_val, spacing) in updates.items():
                if clean_key.lower() == target_key.lower():
                    sep = " = " if spacing else "="
                    new_lines.append(f"{target_key}{sep}{new_val}")
                    seen.add(target_key.lower())
                    replaced = True
                    break
        if not replaced:
            new_lines.append(line)
    for target_key, (new_val, spacing) in updates.items():
        if target_key.lower() not in seen:
            sep = " = " if spacing else "="
            new_lines.append(f"{target_key}{sep}{new_val}")
    return (newline.join(new_lines) + newline).encode("utf-8")


def add_spanish_cop_presets(root):
    presets = [
        ("Policía Nacional (UPR - CNP)", "preset_es_cnp_upr", "s_m_y_cop_01", "lspd", ["preset_white_class_b"]),
        ("Policía Nacional (UIP Antidisturbios)", "preset_es_cnp_uip", "s_m_y_swat_01", "lspd_swat", ["preset_noose_1"]),
        ("Guardia Civil (USECIC)", "preset_es_gc_usecic", "s_m_y_sheriff_01", "lssd", ["preset_lssd_1_b"]),
    ]
    desired_scripts = {p[1] for p in presets}
    for existing in list(root.findall("Preset")):
        if existing.findtext("ScriptName") in desired_scripts:
            root.remove(existing)
    for idx, (name, script_name, model, agency, outfits) in enumerate(presets):
        preset = ET.Element("Preset")
        ET.SubElement(preset, "Name").text = name
        ET.SubElement(preset, "ScriptName").text = script_name
        ET.SubElement(preset, "Model").text = model
        ET.SubElement(preset, "Agency").text = agency
        out_el = ET.SubElement(preset, "Outfits")
        for outfit in outfits:
            ET.SubElement(out_el, "Outfit").text = outfit
        root.insert(idx, preset)


def ensure_mod_entry(mods, by_name, folder_name):
    if folder_name in by_name:
        mod = by_name[folder_name]
    else:
        mod = ET.SubElement(mods, "Mod", folder=folder_name)
        ET.SubElement(mod, "Name").text = folder_name
        ET.SubElement(mod, "Enabled").text = "true"
        ET.SubElement(mod, "Overwrite").text = "false"
        ET.SubElement(mod, "DisabledGroups")
        by_name[folder_name] = mod
    mod.find("Enabled").text = "true"


def build_plan(gta, repo):
    plan = {}

    def put(path, data):
        path = path.resolve()
        path.relative_to(gta)
        plan[path.relative_to(gta).as_posix()] = data

    lml = gta / "lml"
    root = read_xml(lml / "mods.xml").getroot()
    mods = root.find("Mods")
    order = root.find("LoadOrder")
    if mods is None or order is None:
        raise ValueError("Formato de mods.xml desconocido")
    by_name = {m.get("folder"): m for m in mods.findall("Mod")}
    if len(by_name) != len(mods.findall("Mod")):
        raise ValueError("Carpetas duplicadas en mods.xml")
    us = {n for n in by_name if n and (n.startswith("GL_") or n in {
        "WecanX_2026_Charger", "WecanX_2026_F250", "JedLSPD", "rabbitghost22charger"})}
    for n in us:
        by_name[n].find("Enabled").text = "false"

    for es_mod in ("ES_PM_Mondeo", "ES_CNP_Altea", "ES_GC_BMW", "ES_DGT_Zafira", "ES_CNP_C4_Stella", "ES_VisualSettings", "ES_Fleet_Lighting"):
        ensure_mod_entry(mods, by_name, es_mod)

    managed_mods = {"ES_VisualSettings", "ES_Fleet_Lighting"}
    vs_src = repo / "config/els_es/visualsettings.dat"
    if not vs_src.is_file():
        raise ValueError(f"Falta visualsettings.dat en {vs_src}")
    put(lml / "ES_VisualSettings/install.xml", make_visualsettings_install())
    put(lml / "ES_VisualSettings/replace/update/common/data/visualsettings.dat", vs_src)

    cv_src = repo / "config/els_es/carvariations.meta"
    if not cv_src.is_file() or read_xml(cv_src).getroot().tag != "CVehicleModelInfoVariation":
        raise ValueError(f"carvariations.meta inválido en {cv_src}")
    put(lml / "ES_Fleet_Lighting/install.xml", make_datafiles_install("ES_Fleet_Lighting", "es_fleet_lighting"))
    put(lml / "ES_Fleet_Lighting/data/carvariations.meta", cv_src)

    addon_sources = {
        "ES_GC_BMW": ("gcbmw", repo / ".local/built_addons/gcbmw/dlc.rpf"),
        "ES_DGT_Zafira": ("zafiradgt", repo / ".local/built_addons/zafiradgt/dlc.rpf"),
        "ES_CNP_C4_Stella": ("c4stella", repo / ".local/built_addons/c4stella/dlc.rpf"),
    }
    for mod_folder, (mount_name, src_dlc) in addon_sources.items():
        if src_dlc.is_file():
            put(lml / mod_folder / "content/dlc.rpf", src_dlc)
        elif not (lml / mod_folder / "content/dlc.rpf").is_file():
            raise ValueError(f"Falta dlc.rpf Add-On para {mod_folder}: {src_dlc}")
        put(lml / mod_folder / "install.xml", make_addon_install(mod_folder, mount_name))
        replace_dir = lml / mod_folder / "replace"
        if replace_dir.is_dir():
            for f in sorted(replace_dir.rglob("*")):
                if f.is_file():
                    put(f, None)

    existing = [m.text for m in order.findall("Mod")]
    enabled = [n for n, m in by_name.items() if m.findtext("Enabled", "").lower() == "true"]
    for n in enabled:
        if n not in addon_sources and n not in managed_mods and not (lml / n / "install.xml").is_file():
            raise ValueError(f"Falta install.xml de {n}")
    new_order = []
    for n in existing + enabled:
        if n in enabled and n not in new_order and not n.startswith("ES_"):
            new_order.append(n)
    new_order.extend(n for n in enabled if n.startswith("ES_"))
    for child in list(order):
        order.remove(child)
    for n in new_order:
        ET.SubElement(order, "Mod").text = n
    put(lml / "mods.xml", xml_bytes(root, declaration=True))

    for n in by_name:
        if not n or not n.startswith("ES_") or n in addon_sources or n in managed_mods:
            continue
        path = lml / n / "install.xml"
        install = read_xml(path).getroot()
        replacement = install.find("Replacements/Replacement")
        if replacement is not None:
            folder = replacement.findtext("FileReplacements")
            if not folder or not (path.parent / folder).is_dir():
                raise ValueError(f"Carpeta de reemplazo inválida en {n}")
            install.remove(install.find("Replacements"))
            resources = ET.SubElement(install, "Resources")
            resource = ET.SubElement(resources, "Resource", name=n, scriptName=n.lower())
            ET.SubElement(resource, "StreamingFiles").text = folder
            put(path, xml_bytes(install, declaration=True))
        elif install.find("Resources") is None:
            raise ValueError(f"Formato de recurso desconocido en {n}")
        if n in {"ES_GC_Pathfinder", "ES_SAMUR_Addon"}:
            name = {"ES_GC_Pathfinder": "pathfigc", "ES_SAMUR_Addon": "packsamur"}[n]
            mount = install.find("MountName")
            if mount is None:
                mount = ET.Element("MountName")
                install.insert(list(install).index(install.find("Resources")), mount)
            mount.text = name
            put(path, xml_bytes(install, declaration=True))

    for folder, name in {"MissionRowPD_MLO": "dlc_MRPD", "PaletoSheriff_MLO": "dlc_paletopd",
                         "DelPerroPD_MLO": "dlc_wolf_c_pier_police"}.items():
        path = lml / folder / "install.xml"
        install = read_xml(path).getroot()
        mount = install.find("MountName")
        if mount is None:
            raise ValueError(f"Falta MountName en {folder}")
        mount.text = name
        put(path, xml_bytes(install, declaration=True))

    mondeo_stream = lml / "ES_PM_Mondeo/replace"
    for filename in ("police3.yft", "police3_hi.yft", "police3.ytd"):
        source = mondeo_stream / filename
        dest = mondeo_stream / filename.replace("police3", "police2")
        if source.is_file():
            if dest.exists():
                raise ValueError(f"Origen ausente o destino ocupado: {filename}")
            put(dest, source)
            put(source, None)
        elif not dest.is_file():
            raise ValueError(f"Falta archivo Mondeo en police2: {filename}")

    altea_stream = lml / "ES_CNP_Altea/replace"
    for old_name in ("police3.yft", "police3_hi.yft", "police3.ytd", "police3+hi.ytd"):
        source = altea_stream / old_name
        dest = altea_stream / old_name.replace("police3", "police4")
        if source.is_file():
            if dest.exists():
                raise ValueError(f"Conflicto Altea: ya existe {dest.name}")
            put(dest, source)
            put(source, None)
        elif not dest.is_file():
            raise ValueError(f"Falta archivo Altea en police4: {old_name}")

    els_dir = repo / "config/els_es"
    for vcf_name in (
        "POLICE.xml", "C4STELLA.xml", "POLICE2.xml", "POLICE3.xml", "POLICE4.xml",
        "GCBMW.xml", "sheriff.xml", "pathfigc.xml", "pathfigar.xml", "pathfiff.xml",
    ):
        vcf_src = els_dir / vcf_name
        if not vcf_src.is_file() or read_xml(vcf_src).getroot().tag.lower() != "vcfroot":
            raise ValueError(f"VCF inválido en config/els_es: {vcf_name}")
        put(gta / "ELS/pack_default" / vcf_name, vcf_src)

    prop_copies = [
        (repo / ".local/spanish_downloads/90d91d/uniforme uip - unidad de intervencion policial/casco/s_m_y_swat_01_p.ydd",
         lml / "ES_CNP_UIP_Uniforme/replace/s_m_y_swat_01_p.ydd"),
        (repo / ".local/spanish_downloads/90d91d/uniforme uip - unidad de intervencion policial/casco/s_m_y_swat_01_p.ytd",
         lml / "ES_CNP_UIP_Uniforme/replace/s_m_y_swat_01_p.ytd"),
        (repo / ".local/spanish_downloads/d5bbb1/USECIC/PROPS/s_m_y_sheriff_01_p.ydd",
         lml / "ES_GC_USECIC_Uniforme/replace/s_m_y_sheriff_01_p.ydd"),
        (repo / ".local/spanish_downloads/d5bbb1/USECIC/PROPS/s_m_y_sheriff_01_p.ytd",
         lml / "ES_GC_USECIC_Uniforme/replace/s_m_y_sheriff_01_p.ytd"),
    ]
    for src_prop, dst_prop in prop_copies:
        if not src_prop.is_file():
            raise ValueError(f"Falta prop de uniforme: {src_prop}")
        put(dst_prop, src_prop)

    agency_path = gta / "lspdfr/data/agency.xml"
    agency = read_xml(agency_path).getroot()
    add_local_loadout(agency)
    put(agency_path, xml_bytes(agency, declaration=False))

    presets_path = gta / "lspdfr/data/cop_presets.xml"
    presets = read_xml(presets_path).getroot()
    add_spanish_cop_presets(presets)
    put(presets_path, xml_bytes(presets, declaration=False))

    eup_settings = gta / "Plugins/EUP/settings.ini"
    if not eup_settings.is_file():
        raise ValueError("Falta Plugins/EUP/settings.ini")
    put(eup_settings, update_ini_lines(eup_settings, {"MenuToggle": ("Oemplus", False)}))

    lspdfr_ini = gta / "lspdfr/lspdfr.ini"
    if not lspdfr_ini.is_file():
        raise ValueError("Falta lspdfr/lspdfr.ini")
    put(lspdfr_ini, update_ini_lines(lspdfr_ini, {
        "AmbientSpawn.SpawnFrequency": ("3500", True),
        "AmbientSpawn.MaxCopsInArea": ("8", True),
        "AmbientSpawn.MaxSpawnedCopsInArea": ("4", True),
    }))

    stp_ini = gta / "Plugins/LSPDFR/StopThePed.ini"
    if not stp_ini.is_file():
        raise ValueError("Falta Plugins/LSPDFR/StopThePed.ini")
    put(stp_ini, update_ini_lines(stp_ini, {
        "AdditionalPTCity": ("POLICE,POLICE2,POLICE3,POLICE4,C4STELLA", False),
        "AdditionalPTCounty": ("SHERIFF,SHERIFF2,PATHFIGC,ZAFIRADGT", False),
    }))

    dll = gta / "scripts/EnableAllinteriors.dll"
    disabled = dll.with_suffix(".dll.disabled")
    if dll.is_file():
        if disabled.exists():
            raise ValueError("Existen EnableAllinteriors.dll y .dll.disabled a la vez")
        put(disabled, dll)
        put(dll, None)
    elif not disabled.is_file():
        raise ValueError("Faltan EnableAllinteriors.dll y EnableAllinteriors.dll.disabled")

    repo_stations_cfg = json.loads((repo / "src/EcoStations/config.json").read_text(encoding="utf-8-sig"))
    config = gta / "plugins/LSPDFR/EcoSystem/Resources/EcoStations/config.json"
    if config.is_file():
        settings = json.loads(config.read_text(encoding="utf-8-sig"))
    else:
        settings = dict(repo_stations_cfg)
    settings["enableMultiplayerMaps"] = True
    settings["garageModels"] = repo_stations_cfg["garageModels"]
    put(config, (json.dumps(settings, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

    ecocore_ini = gta / "plugins/LSPDFR/EcoSystem/ecocore.ini"
    if ecocore_ini.is_file():
        put(ecocore_ini, update_ini_lines(ecocore_ini, {"RegionProfile": ("es", False)}))

    repo_comms_cfg = json.loads((repo / "src/EcoComms/config.json").read_text(encoding="utf-8-sig"))
    comms_cfg = gta / "plugins/LSPDFR/EcoSystem/Resources/EcoComms/config.json"
    comms_settings = json.loads(comms_cfg.read_text(encoding="utf-8-sig")) if comms_cfg.is_file() else dict(repo_comms_cfg)
    for k in ("voiceBankPath", "dialogueLocale", "ambientChatterEnabled", "ambientMinSeconds", "ambientMaxSeconds", "ambientVolume", "ambienceBedEnabled"):
        if k in repo_comms_cfg:
            comms_settings[k] = repo_comms_cfg[k]
    put(comms_cfg, (json.dumps(comms_settings, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

    for resource_name, legacy_key in (("EcoRadio", "f7"), ("EcoTraffic", "f8")):
        res_cfg = gta / f"plugins/LSPDFR/EcoSystem/Resources/{resource_name}/config.json"
        if res_cfg.is_file():
            res_settings = json.loads(res_cfg.read_text(encoding="utf-8-sig"))
            if str(res_settings.get("toggleKey", "")).strip().lower() == legacy_key:
                res_settings["toggleKey"] = "None"
                put(res_cfg, (json.dumps(res_settings, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

    return plan


def apply_plan(gta, plan, prefix="lml_repair_"):
    backup = gta / "plugins/LSPDFR/EcoSystem/backups" / (prefix + time.strftime("%Y%m%d_%H%M%S"))
    backup.mkdir(parents=True, exist_ok=False)
    journal = {}
    for rel, data in plan.items():
        dest = gta / rel
        old = digest(dest) if dest.is_file() else None
        if old:
            saved = backup / "before" / rel
            saved.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(dest, saved)
            if digest(saved) != old:
                raise IOError(f"Copia inválida: {rel}")
        journal[rel] = {"before": old, "after": digest(data) if isinstance(data, Path)
                        else hashlib.sha256(data).hexdigest() if data is not None else None}
    (backup / "journal.json").write_text(json.dumps(journal, indent=2), encoding="utf-8")
    print("Copia verificada", backup, flush=True)
    for rel, data in plan.items():
        dest = gta / rel
        if data is None:
            dest.unlink()
        else:
            dest.parent.mkdir(parents=True, exist_ok=True)
            if isinstance(data, Path):
                shutil.copy2(data, dest)
            else:
                dest.write_bytes(data)
    for rel, entry in journal.items():
        dest = gta / rel
        if (digest(dest) if dest.is_file() else None) != entry["after"]:
            raise IOError(f"Verificación fallida: {rel}")
    print("Cambios verificados", len(journal))


def restore(gta, backup, apply):
    base = (gta / "plugins/LSPDFR/EcoSystem/backups").resolve()
    backup = backup.resolve()
    if backup.parent != base or not backup.name.startswith(("lml_repair_", "eco_fix_")):
        raise ValueError("Copia fuera del directorio esperado")
    journal = json.loads((backup / "journal.json").read_text(encoding="utf-8"))
    for rel, entry in journal.items():
        dest = (gta / rel).resolve()
        dest.relative_to(gta)
        current = digest(dest) if dest.is_file() else None
        if current not in (entry["before"], entry["after"]):
            raise ValueError(f"Archivo modificado después de la reparación: {rel}")
        if entry["before"] and digest(backup / "before" / rel) != entry["before"]:
            raise ValueError(f"Copia inválida: {rel}")
    if not apply:
        print("Reversión verificable", len(journal))
        return
    for rel, entry in journal.items():
        dest = gta / rel
        if dest.is_file():
            saved = backup / "before_rollback" / rel
            saved.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(dest, saved)
        if entry["before"]:
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(backup / "before" / rel, dest)
        elif dest.exists():
            dest.unlink()
    print("Reversión completada", backup)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--gta", type=Path, required=True)
    action = parser.add_mutually_exclusive_group()
    action.add_argument("--rollback", type=Path)
    action.add_argument("--deploy-eco", action="store_true")
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    check_game_closed()
    gta = args.gta.resolve()
    if args.rollback:
        restore(gta, args.rollback, args.apply)
        return
    repo = Path(__file__).resolve().parents[1]
    if args.deploy_eco:
        plan = {}
        for resource in ("EcoStations", "EcoCareer"):
            for extension in ("dll", "pdb"):
                name = f"EcoCore.Resources.{resource}.{extension}"
                source = repo / "src" / resource / "bin/Release" / name
                if not source.is_file():
                    raise ValueError(f"Falta artefacto compilado: {source}")
                rel = f"plugins/LSPDFR/EcoSystem/Resources/{resource}/{name}"
                plan[rel] = source
        if args.apply:
            apply_plan(gta, plan, "eco_fix_")
        else:
            for rel in plan:
                print("ESCRIBIR", rel)
        return
    plan = build_plan(gta, repo)
    for rel, data in plan.items():
        print("ELIMINAR TRAS COPIA" if data is None else "ESCRIBIR", rel)
    if args.apply:
        apply_plan(gta, plan)
    else:
        print("Simulación. Use --apply para ejecutar.")


if __name__ == "__main__":
    main()
