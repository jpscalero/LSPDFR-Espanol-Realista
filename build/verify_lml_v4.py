"""Verify the installed configuration without launching or modifying GTA."""
import argparse
import configparser
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

from inspect_open_rpf import entries, read_binary


def verify(gta):
    errors = []

    def require(condition, message):
        if not condition:
            errors.append(message)

    lml = gta / "lml"
    root = ET.parse(lml / "mods.xml").getroot()
    mods = root.findall("./Mods/Mod")
    enabled = [m.get("folder") for m in mods if m.findtext("Enabled", "").lower() == "true"]
    order = [m.text for m in root.findall("./LoadOrder/Mod")]
    require(len(order) == len(set(order)), "LoadOrder contiene duplicados")
    require(set(order) == set(enabled), "LoadOrder no coincide con los mods habilitados")
    us = [n for n in enabled if n.startswith("GL_") or n in {
        "WecanX_2026_Charger", "WecanX_2026_F250", "JedLSPD", "rabbitghost22charger"}]
    require(not us, f"Paquetes US habilitados: {us}")
    es = [n for n in enabled if n.startswith("ES_")]
    streams = {}
    for n in es:
        folder = lml / n
        install = ET.parse(folder / "install.xml").getroot()
        resources = install.findall("./Resources/Resource")
        require(bool(resources), f"Sin Resources: {n}")
        require(install.find("Replacements") is None, f"Formato antiguo: {n}")
        for resource in resources:
            stream = resource.findtext("StreamingFiles")
            dlc = resource.findtext("DlcRpf")
            data_files = resource.findtext("DataFiles")
            file_rep = resource.find("FileReplacement")
            if stream:
                directory = folder / stream
                require(directory.is_dir(), f"StreamingFiles ausente: {n}")
                if directory.is_dir():
                    files = [p for p in directory.rglob("*") if p.is_file()]
                    require(bool(files), f"StreamingFiles vacío: {n}")
                    for p in files:
                        key = p.name.lower()
                        if key in streams:
                            errors.append(f"Recurso ES duplicado: {key} en {streams[key]} y {n}")
                        streams[key] = n
            elif dlc:
                require((folder / dlc).is_file(), f"DLC ausente: {n}")
            elif data_files:
                require((folder / data_files).is_dir(), f"DataFiles ausente: {n}")
            elif file_rep is not None:
                fp = file_rep.findtext("FilePath")
                require(bool(fp) and (folder / fp).is_file(), f"FileReplacement ausente: {n}")
            else:
                errors.append(f"Recurso sin archivos: {n}")

    for n, mount in {"ES_GC_Pathfinder": "pathfigc", "ES_SAMUR_Addon": "packsamur",
                     "ES_GC_BMW": "gcbmw", "ES_DGT_Zafira": "zafiradgt",
                     "ES_CNP_C4_Stella": "c4stella",
                     "MissionRowPD_MLO": "dlc_MRPD", "PaletoSheriff_MLO": "dlc_paletopd",
                     "DelPerroPD_MLO": "dlc_wolf_c_pier_police"}.items():
        require(n in es if n.startswith("ES_") else True, f"{n} no está habilitado")
        require(ET.parse(lml / n / "install.xml").findtext("MountName") == mount,
                f"MountName incorrecto: {n}")

    for n, expected in {"ES_GC_Pathfinder": {"pathfigc", "pathfigar", "pathfiff"},
                        "ES_SAMUR_Addon": {"sprintersamur", "bmwsamur", "porschesamur", "bmwdgpe"},
                        "ES_GC_BMW": {"gcbmw"},
                        "ES_DGT_Zafira": {"zafiradgt"},
                        "ES_CNP_C4_Stella": {"c4stella"}}.items():
        with (lml / n / "content/dlc.rpf").open("rb") as stream:
            table = list(entries(stream))
            meta = next(e for e in table if e[0].lower() == "vehicles.meta")
            models = {e.text.lower() for e in ET.fromstring(read_binary(stream, meta)).iter("modelName") if e.text}
            require(expected <= models, f"Modelos DLC ausentes en {n}: {expected - models}")
    for n, device in {"PaletoSheriff_MLO": "dlc_paletopd",
                      "DelPerroPD_MLO": "dlc_wolf_c_pier_police",
                      "ES_GC_BMW": "dlc_gcbmw",
                      "ES_DGT_Zafira": "dlc_zafiradgt",
                      "ES_CNP_C4_Stella": "dlc_c4stella"}.items():
        with (lml / n / "content/dlc.rpf").open("rb") as stream:
            entry = next(e for e in entries(stream) if e[0].lower() == "setup2.xml")
            require(ET.fromstring(read_binary(stream, entry)).findtext("deviceName") == device,
                    f"deviceName distinto en {n}")
    with (lml / "MissionRowPD_MLO/content/dlc.rpf").open("rb") as stream:
        magic, _, _, encryption = struct.unpack("<4sIII", stream.read(16))
        require(magic == b"7FPR", "Cabecera RPF de Mission Row inválida")
        print(f"Mission Row RPF, indicador de cifrado {encryption:#x}")

    require("ES_PM_Mondeo" in es and streams.get("police2.yft") == "ES_PM_Mondeo",
            "Mondeo no habilitado en police2")
    require("ES_CNP_Altea" in es and streams.get("police4.yft") == "ES_CNP_Altea",
            "Altea XL no habilitado en police4")
    require("ES_CNP_UIP_Uniforme" in es and streams.get("s_m_y_swat_01_p.ydd") == "ES_CNP_UIP_Uniforme",
            "Faltan props de casco UIP (s_m_y_swat_01_p.ydd)")
    require("ES_GC_USECIC_Uniforme" in es and streams.get("s_m_y_sheriff_01_p.ydd") == "ES_GC_USECIC_Uniforme",
            "Faltan props de prenda de cabeza USECIC (s_m_y_sheriff_01_p.ydd)")

    for vcf_name in (
        "POLICE.xml", "C4STELLA.xml", "POLICE2.xml", "POLICE3.xml", "POLICE4.xml",
        "GCBMW.xml", "sheriff.xml", "pathfigc.xml", "pathfigar.xml", "pathfiff.xml",
    ):
        vcf_path = gta / "ELS/pack_default" / vcf_name
        require(vcf_path.is_file(), f"VCF {vcf_name} ausente")
        if vcf_path.is_file():
            vroot = ET.parse(vcf_path).getroot()
            require(vroot.tag.lower() == "vcfroot", f"VCF {vcf_name} raíz inválida")
            prml2 = vroot.find("./PRML/PresetPatterns/Lstg2")
            prml3 = vroot.find("./PRML/PresetPatterns/Lstg3")
            secl3 = vroot.find("./SECL/PresetPatterns/Lstg3")
            wrnl3 = vroot.find("./WRNL/PresetPatterns/Lstg3")
            require(prml2 is not None and prml2.get("Enabled", "").lower() == "true" and prml2.get("Pattern", "0") != "0",
                    f"VCF {vcf_name} PRML Lstg2 inactivo")
            require(prml3 is not None and prml3.get("Enabled", "").lower() == "true" and prml3.get("Pattern", "0") != "0",
                    f"VCF {vcf_name} PRML Lstg3 inactivo")
            require(secl3 is not None and secl3.get("Enabled", "").lower() == "true" and secl3.get("Pattern", "0") != "0",
                    f"VCF {vcf_name} SECL Lstg3 inactivo")
            require(wrnl3 is not None and wrnl3.get("Enabled", "").lower() == "true" and wrnl3.get("Pattern", "0") != "0",
                    f"VCF {vcf_name} WRNL Lstg3 inactivo")

    require("ES_VisualSettings" in es and (lml / "ES_VisualSettings/replace/update/common/data/visualsettings.dat").is_file(),
            "Falta ES_VisualSettings habilitado con visualsettings.dat")
    fleet_cv = lml / "ES_Fleet_Lighting/data/carvariations.meta"
    require("ES_Fleet_Lighting" in es and fleet_cv.is_file(), "Falta ES_Fleet_Lighting habilitado con carvariations.meta")
    if fleet_cv.is_file():
        cv_root = ET.parse(fleet_cv).getroot()
        by_model = {it.findtext("modelName"): it.find("sirenSettings").get("value")
                    for it in cv_root.findall("./variationData/Item") if it.find("sirenSettings") is not None}
        require(by_model.get("policeb") == "13" and by_model.get("police2") == "13",
                f"ES_Fleet_Lighting sirenSettings inesperados: {by_model}")

    with (lml / "ES_DGT_Zafira/content/dlc.rpf").open("rb") as stream:
        table = list(entries(stream))
        cvm = next(e for e in table if e[0].lower() == "carvariations.meta")
        z_cv = ET.fromstring(read_binary(stream, cvm).decode("utf-8"))
        require(z_cv.find(".//sirenSettings").get("value") == "13", "ES_DGT_Zafira debe usar sirenSettings=13")

    with (lml / "ES_GC_BMW/content/dlc.rpf").open("rb") as stream:
        table = list(entries(stream))
        vm = next(e for e in table if e[0].lower() == "vehicles.meta")
        g_vm = ET.fromstring(read_binary(stream, vm).decode("utf-8"))
        require("FLAG_LAW_ENFORCEMENT" in (g_vm.findtext(".//flags") or ""), "ES_GC_BMW debe incluir FLAG_LAW_ENFORCEMENT")

    no_decl_files = [
        "lspdfr/data/agency.xml",
        "lspdfr/data/duty_selection.xml",
        "lspdfr/data/regions.xml",
        "lspdfr/data/backup.xml",
        "lspdfr/data/stations.xml",
        "lspdfr/data/cop_presets.xml",
        "plugins/LSPDFR/UltimateBackup/DefaultRegions.xml",
        "plugins/LSPDFR/UltimateBackup/CustomRegions.xml",
        "plugins/LSPDFR/UltimateBackup/SpecialUnits.xml",
    ]
    for rel in no_decl_files:
        p = gta / rel
        if p.is_file():
            head = p.read_text(encoding="utf-8-sig").lstrip()
            require(not head.startswith("<?xml"), f"Declaración <?xml prohibida en {rel}")

    eup_ini = gta / "Plugins/EUP/settings.ini"
    require(eup_ini.is_file(), "Falta Plugins/EUP/settings.ini")
    if eup_ini.is_file():
        eup_text = eup_ini.read_text(encoding="utf-8-sig")
        require("MenuToggle=Add" in eup_text or "MenuToggle=Oemplus" in eup_text,
                "MenuToggle debe ser Add (teclado ES) u Oemplus")
        require("SkipInstallCheck=true" in eup_text and "SkipDLCCheck=true" in eup_text,
                "EUP debe omitir las comprobaciones de instalacion y DLC")

    cp = configparser.ConfigParser()
    ecocore_ini = gta / "plugins/LSPDFR/EcoSystem/ecocore.ini"
    require(ecocore_ini.is_file(), "Falta ecocore.ini")
    if ecocore_ini.is_file():
        cp.read_string(ecocore_ini.read_text(encoding="utf-8-sig"))
        require(cp.get("Core", "RegionProfile", fallback="").strip() == "es",
                "ecocore.ini RegionProfile debe ser es")

    agency = ET.parse(gta / "lspdfr/data/agency.xml").getroot()
    local = [l for a in agency.findall("Agency") if a.findtext("ScriptName") == "lspd"
             for l in a.findall("Loadout") if l.findtext("Name") == "Policía Local"]
    require(len(local) == 1 and local[0].findtext("./Vehicles/Vehicle") == "police2",
            "Falta el servicio Policía Local con police2")
    patrol_lspd = [v.text for a in agency.findall("Agency") if a.findtext("ScriptName") == "lspd"
                   for l in a.findall("Loadout") if l.findtext("Name") == "Patrol Unit"
                   for v in l.findall("./Vehicles/Vehicle")]
    require({"police", "c4stella", "police4"} <= set(patrol_lspd),
            f"Faltan modelos en Patrol Unit lspd: {patrol_lspd}")
    require("police3" not in patrol_lspd, "police3 debe quedar reservado para lspd_swat (UIP)")
    swat_veh = [v.text for a in agency.findall("Agency") if a.findtext("ScriptName") == "lspd_swat"
                for v in a.findall(".//Vehicles/Vehicle")]
    require("police3" in swat_veh, f"lspd_swat debe usar police3: {swat_veh}")
    motor = {a.findtext("ScriptName"): [v.text for l in a.findall("Loadout") if l.findtext("Name") == "Motor Unit"
                                        for v in l.findall("./Vehicles/Vehicle")]
             for a in agency.findall("Agency") if a.findtext("ScriptName") in ("lspd", "lssd")}
    require("policeb" in motor.get("lspd", []), f"Motor Unit lspd debe usar policeb: {motor.get('lspd')}")
    require("gcbmw" in motor.get("lssd", []), f"Motor Unit lssd debe usar gcbmw: {motor.get('lssd')}")
    patrol_lssd = [v.text for a in agency.findall("Agency") if a.findtext("ScriptName") == "lssd"
                   for l in a.findall("Loadout") if l.findtext("Name") == "Patrol Unit"
                   for v in l.findall("./Vehicles/Vehicle")]
    require({"sheriff", "pathfigc", "zafiradgt"} <= set(patrol_lssd),
            f"Faltan modelos en Patrol Unit lssd: {patrol_lssd}")

    presets = ET.parse(gta / "lspdfr/data/cop_presets.xml").getroot()
    preset_scripts = [p.findtext("ScriptName") for p in presets.findall("Preset")]
    require({"preset_es_cnp_upr", "preset_es_cnp_uip", "preset_es_gc_usecic"} <= set(preset_scripts),
            "Faltan presets españoles en cop_presets.xml")

    stations = ET.parse(gta / "lspdfr/data/stations.xml")
    require(any((e.text or "").strip().lower() == "delperropol" for e in stations.iter("ScriptName")),
            "Del Perro no figura en stations.xml")
    mrpd_garage = next(
        (s.findtext("GaragePosition", "") for s in stations.findall("Station")
         if (s.findtext("ScriptName") or "").strip() == "downtownInterior"),
        ""
    )
    require("28.7524" in mrpd_garage, f"Garaje de Mission Row desactivado o alterado: {mrpd_garage}")

    require(not (gta / "scripts/EnableAllinteriors.dll").exists()
            and (gta / "scripts/EnableAllinteriors.dll.disabled").is_file(),
            "EnableAllInteriors no está deshabilitado")

    config = json.loads((gta / "plugins/LSPDFR/EcoSystem/Resources/EcoStations/config.json").read_text(encoding="utf-8-sig"))
    require(config.get("enableMultiplayerMaps") is True, "EcoStations debe tener enableMultiplayerMaps = true")
    require({"police", "c4stella", "police2", "police3", "police4", "policeb", "sheriff", "pathfigc", "gcbmw", "zafiradgt"} <= set(config.get("garageModels", [])),
            "Faltan modelos españoles en EcoStations garageModels")

    for resource_name, legacy_key in (("EcoRadio", "f7"), ("EcoTraffic", "f8")):
        res_cfg = json.loads((gta / f"plugins/LSPDFR/EcoSystem/Resources/{resource_name}/config.json").read_text(encoding="utf-8-sig"))
        require(str(res_cfg.get("toggleKey", "")).strip().lower() != legacy_key,
                f"{resource_name} sigue usando la tecla {legacy_key.upper()}")

    print(f"Mods habilitados {len(enabled)}, ES habilitados {len(es)}, archivos ES {len(streams)}")
    for error in errors:
        print("ERROR", error)
    return not errors


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--gta", type=Path, required=True)
    args = parser.parse_args()
    raise SystemExit(0 if verify(args.gta.resolve()) else 1)
