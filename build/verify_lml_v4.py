"""Verify the installed configuration without launching or modifying GTA."""
import argparse
import configparser
import json
from pathlib import Path
import re
import struct
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, str(Path(__file__).resolve().parent))
from eup_presets import ES_PRESETS as EUP_ES_PRESETS, validate as validate_eup_presets  # noqa: E402
from inspect_open_rpf import entries, read_binary


def verify(gta):
    errors = []
    _tint_inner_text = re.compile(r"<diffuseTint\b[^>]*>([^<]*)</diffuseTint>")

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

    vcf_bones = {
        "C4STELLA.xml": {1, 4, 5, 6, 7, 9},
        "POLICE.xml": {1, 2, 3, 4, 5, 6, 7, 9},
        "POLICE2.xml": {1, 2, 3, 4, 5, 6, 7, 9},
        "POLICE3.xml": {1, 2, 3, 4, 5, 6, 7, 8},
        "POLICE4.xml": {1, 3, 4, 5, 6, 7, 9},
        "GCBMW.xml": {1, 2, 3, 6, 7, 9},
        "sheriff.xml": {1, 4, 5, 6, 7, 8, 9},
        "pathfigc.xml": {1, 4, 5, 6, 7, 8, 9},
        "pathfigar.xml": {1, 2, 3, 4, 7, 9},
        "pathfiff.xml": {1, 4, 5, 6, 7, 8, 9},
        "ambulance.xml": {1, 2, 3, 4, 5, 6, 12},
        "sprintersamur.xml": {1, 2, 3, 4, 5, 6, 12},
        "bmwsamur.xml": {1, 2, 3, 4, 5, 6},
        "porschesamur.xml": {1, 2, 3, 4, 5, 6},
        "bmwdgpe.xml": {1, 2, 3, 4, 5, 6},
        "CNPLEON.xml": {1, 4, 5, 6, 7, 8, 9},
        "CNPMONDEO.xml": {1, 2, 3, 4, 5, 6, 7, 9},
        "CNPJUMPYUIP.xml": {1, 2, 3, 4, 5, 6, 7, 8},
        "PMMC4.xml": {1, 2, 3, 4, 5, 6, 7, 9},
        "PMMALTEA.xml": {1, 3, 4, 5, 6, 7, 9},
        "PMMJUMPY.xml": {1, 2, 3, 4, 5, 6, 7, 8},
        "PMMPATHF.xml": {1, 4, 5, 6, 7, 8, 9},
        "GCALTEA.xml": {1, 3, 4, 5, 6, 7, 9},
        "GCJUMPY.xml": {1, 2, 3, 4, 5, 6, 7, 8},
        "GCMONDEO.xml": {1, 2, 3, 4, 5, 6, 7, 9},
        "ATGCLEON.xml": {1, 4, 5, 6, 7, 8, 9},
        "ATGCMOND.xml": {1, 2, 3, 4, 5, 6, 7, 9},
        "ATGCJUMPY.xml": {1, 2, 3, 4, 5, 6, 7, 8},
    }
    for vcf_name, bones in vcf_bones.items():
        vcf_path = gta / "ELS/pack_default" / vcf_name
        require(vcf_path.is_file(), f"VCF {vcf_name} ausente")
        if vcf_path.is_file():
            vroot = ET.parse(vcf_path).getroot()
            require(vroot.tag.lower() == "vcfroot", f"VCF {vcf_name} raíz inválida")
            active = {int(el.tag[5:]) for el in vroot.findall("./EOVERRIDE/*") if el.get("IsElsControlled", "").lower() == "true"}
            require(active == bones, f"VCF {vcf_name} extras activos {sorted(active)} != huesos {sorted(bones)}")
            colors = {el.get("Color") for el in vroot.findall("./EOVERRIDE/*") if el.get("IsElsControlled", "").lower() == "true"}
            require("red" not in colors, f"VCF {vcf_name} conserva extra rojo")
            cruise = vroot.find("./CRUISE/UseExtras")
            if cruise is not None:
                for n in range(1, 5):
                    require((cruise.get(f"Extra{n}", "false").lower() == "true") == (n in bones),
                            f"VCF {vcf_name} CRUISE Extra{n} no coincide con huesos")
            if vcf_name == "GCBMW.xml":
                require(vroot.find("./PRML").get("ExtrasActiveAtLstg2") == "1and3", "GCBMW debe usar ExtrasActiveAtLstg2=1and3")
            if vcf_name == "sheriff.xml":
                for n in (5, 6):
                    el = vroot.find(f"./EOVERRIDE/Extra{n:02d}")
                    require(el is not None and el.get("Color") == "blue", f"sheriff Extra{n:02d} debe ser azul")
            for n in (2, 3):
                if vcf_name in ("sheriff.xml", "pathfigc.xml", "pathfiff.xml"):
                    el = vroot.find(f"./EOVERRIDE/Extra{n:02d}")
                    require(el is not None and el.get("IsElsControlled", "").lower() == "false", f"{vcf_name} Extra{n:02d} debe estar desactivado")
        if not vcf_path.is_file():
            continue
        if vcf_path.is_file():
            vroot = ET.parse(vcf_path).getroot()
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

    # Entorno RPH/LSPDFR estable (Fase 3 v6.0.1)
    rph_ini = gta / "RagePluginHook.ini"
    require(rph_ini.is_file(), "Falta RagePluginHook.ini")
    if rph_ini.is_file():
        _rph_txt = rph_ini.read_text(encoding="utf-8-sig", errors="replace")
        _rph_match = re.search(r"(?m)^PluginTimeoutThreshold\s*=\s*(\d+)\s*$", _rph_txt)
        require(_rph_match is not None and int(_rph_match.group(1)) >= 60000,
                "RagePluginHook.ini PluginTimeoutThreshold debe ser 60000")
    lspdfr_ini = gta / "lspdfr/lspdfr.ini"
    require(lspdfr_ini.is_file(), "Falta lspdfr/lspdfr.ini")
    if lspdfr_ini.is_file():
        _ls_txt = lspdfr_ini.read_text(encoding="utf-8-sig", errors="replace")
        require("Main.PreloadAllModels = false" in _ls_txt, "lspdfr.ini Main.PreloadAllModels debe ser false")
        require("WorldEvents.MaxNumberOfEvents = 1" in _ls_txt, "lspdfr.ini WorldEvents.MaxNumberOfEvents debe ser 1")
        require("Chase.MaxUnitsPerSuspect = 10" in _ls_txt, "lspdfr.ini Chase.MaxUnitsPerSuspect debe ser 10")

    agency = ET.parse(gta / "lspdfr/data/agency.xml").getroot()
    local = [l for a in agency.findall("Agency") if a.findtext("ScriptName") == "lspd"
             for l in a.findall("Loadout") if l.findtext("Name") == "Policía Local"]
    local_vehs = [v.text for l in local for v in l.findall("./Vehicles/Vehicle")]
    require(len(local) == 1 and {"police2", "pmmc4", "pmmaltea", "pmmjumpy", "pmmpathf"} <= set(local_vehs),
            f"Falta flota Policía Local en agency.xml: {local_vehs}")
    patrol_lspd = [v.text for a in agency.findall("Agency") if a.findtext("ScriptName") == "lspd"
                   for l in a.findall("Loadout") if l.findtext("Name") == "Patrol Unit"
                   for v in l.findall("./Vehicles/Vehicle")]
    require({"police", "c4stella", "police4", "cnpleon", "cnpmondeo"} <= set(patrol_lspd),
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
    require({"sheriff", "sheriff2", "gcaltea", "gcmondeo", "pathfigc", "gcjumpy"} <= set(patrol_lssd),
            f"Faltan modelos en Patrol Unit lssd: {patrol_lssd}")
    patrol_sahp = [v.text for a in agency.findall("Agency") if a.findtext("ScriptName") == "sahp"
                   for l in a.findall("Loadout") if l.findtext("Name") == "Patrol Unit"
                   for v in l.findall("./Vehicles/Vehicle")]
    require({"zafiradgt", "atgcleon", "atgcmond", "atgcjumpy"} <= set(patrol_sahp),
            f"Faltan modelos en Patrol Unit sahp: {patrol_sahp}")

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

    els_ini = gta / "ELS.ini"
    require(els_ini.is_file(), "Falta ELS.ini")
    if els_ini.is_file():
        els_text = els_ini.read_text(encoding="utf-8-sig", errors="replace")
        import re as _re
        def _key(name):
            m = _re.search(rf"(?m)^{name}\s*=\s*(\d+)\s*$", els_text)
            return m.group(1) if m else None
        require(_key("ChgPat_PRML") == "97", f"ELS.ini ChgPat_PRML debe ser 97 (NumPad1): {_key('ChgPat_PRML')}")
        require(_key("ChgPat_WRNL") == "98", f"ELS.ini ChgPat_WRNL debe ser 98 (NumPad2): {_key('ChgPat_WRNL')}")
        require(_key("ChgPat_SECL") == "99", f"ELS.ini ChgPat_SECL debe ser 99 (NumPad3): {_key('ChgPat_SECL')}")
        require(_key("Toggle_SECL") == "100", f"ELS.ini Toggle_SECL debe ser 100 (NumPad4): {_key('Toggle_SECL')}")
        require("ElsTrafCtrlOn = false" in els_text, "ELS.ini ElsTrafCtrlOn debe ser false")
        codes = {}
        for km in _re.finditer(r"(?m)^(Toggle_\w+|ChgPat_\w+)\s*=\s*(\d+)\s*$", els_text):
            codes.setdefault(km.group(2), []).append(km.group(1))
        dups = {code: names for code, names in codes.items() if len(names) > 1}
        require(not dups, f"ELS.ini tiene codigos de tecla duplicados: {dups}")

    clearance_ini = gta / "plugins/LSPDFR/Clearance.ini"
    require(clearance_ini.is_file(), "Falta Clearance.ini")
    if clearance_ini.is_file():
        ctxt = clearance_ini.read_text(encoding="utf-8-sig", errors="replace")
        require("RoadblockKey=0" in ctxt and "RoadblockKey=118" not in ctxt,
                "Clearance.ini RoadblockKey debe ser 0 (F7 desactivada)")
        require("PulloverRelocationKey=0" in ctxt and "PulloverRelocationKey=119" not in ctxt,
                "Clearance.ini PulloverRelocationKey debe ser 0 (F8 desactivada)")

    localizador_ini = gta / "plugins/LSPDFR/LocalizadorCompuLiteES.ini"
    if localizador_ini.is_file():
        ltxt = localizador_ini.read_text(encoding="utf-8-sig", errors="replace")
        require("TeclaMenu=F12" in ltxt, "LocalizadorCompuLiteES TeclaMenu debe ser F12")
        require("TeclaRastreoDirecto=None" in ltxt and "TeclaRastreoDirecto=F7" not in ltxt,
                "LocalizadorCompuLiteES TeclaRastreoDirecto debe ser None (F7 libre)")

    for resource_name in ("EcoCareer", "EcoScene", "EcoEvidence"):
        res_cfg = json.loads((gta / f"plugins/LSPDFR/EcoSystem/Resources/{resource_name}/config.json").read_text(encoding="utf-8-sig"))
        require(str(res_cfg.get("quickKey", "")).strip().upper() == "NONE",
                f"{resource_name} quickKey debe ser None (F7/F8 libres): {res_cfg.get('quickKey')}")

    # SAPF: duty follows clock disabled and interaction key moved off E (StopThePed/LSPDFR).
    sapf_cfg = json.loads((gta / "plugins/LSPDFR/SAPF/Config/settings.json").read_text(encoding="utf-8-sig"))
    require(sapf_cfg.get("dutyFollowsClock") is False, "SAPF dutyFollowsClock debe ser false")
    require(str(sapf_cfg.get("interactionKey", "")).strip().upper() != "E",
            "SAPF interactionKey no puede ser E (colisiona con StopThePed/LSPDFR)")
    require(str(sapf_cfg.get("interactionKey", "")).strip().upper() != "NONE", "SAPF interactionKey debe tener tecla valida")
    require(sapf_cfg.get("teleportToSeat") is True, "SAPF teleportToSeat debe ser true para evitar caminar hacia la silla con E")

    # ecocore.ini: player window settings (light native roll down/up, no driving changes).
    eco_ini_text = (gta / "plugins/LSPDFR/EcoSystem/ecocore.ini").read_text(encoding="utf-8-sig")
    require("[Player]" in eco_ini_text and "RollDownWindowOnAim=true" in eco_ini_text,
            "ecocore.ini debe incluir [Player] RollDownWindowOnAim=true")
    require("RollUpWindowDelayMs=" in eco_ini_text, "ecocore.ini debe incluir RollUpWindowDelayMs")

    # PatrolDrive must be fully removed.
    for rel in ("Plugins/PatrolDrive.dll", "Plugins/PatrolDrive.ini"):
        require(not (gta / rel).exists(), f"PatrolDrive sigue instalado: {rel}")
    require(not (gta / "Plugins/PatrolDrive").exists(), "Sigue existiendo la carpeta Plugins/PatrolDrive")
    for base in ("Plugins", "plugins/LSPDFR"):
        strays = [str(p.relative_to(gta)) for p in (gta / base).rglob("*PatrolDrive*")]
        require(not strays, f"Quedan restos de PatrolDrive: {strays}")

    # ELS pack cleanup: only the 15 active VCFs, no Sample VCF and no orphan XMLs.
    active_vcfs = {name.lower() for name in vcf_bones}
    els_dir = gta / "ELS/pack_default"
    els_xmls = {p.name.lower() for p in els_dir.glob("*.xml")} if els_dir.is_dir() else set()
    require(els_xmls == active_vcfs, f"ELS/pack_default XML inesperados: {sorted(els_xmls - active_vcfs)} faltan: {sorted(active_vcfs - els_xmls)}")
    require(not (els_dir / "POLICE5.xml").exists(), "ELS/pack_default conserva POLICE5.xml (Sample VCF)")
    police5 = els_dir / "POLICE5.xml"
    require(not police5.exists() or "Sample VCF" not in police5.read_text(encoding="utf-8-sig", errors="replace"),
            "POLICE5.xml conserva Sample VCF")
    for orphan in ("LSPD.xml", "LSPDEXP.xml", "LSPDSS.xml", "POLICE6.xml", "POLICE11.xml", "PORT1.xml", "PORT9.xml", "ghost22charger.xml"):
        require(not (els_dir / orphan).exists(), f"VCF huerfano sigue presente: {orphan}")

    # Zero typeof(void) dynamic calls in the bridge source.
    bridge_src = (Path(__file__).resolve().parent.parent / "src/EcoCore.Plugin/LspdfrBridgeImpl.cs").read_text(encoding="utf-8")
    require("typeof(void)" not in bridge_src, "LspdfrBridgeImpl.cs conserva typeof(void) en CallByName")
    require("Natives.TASK_LEAVE_VEHICLE" in bridge_src and "Natives.ADD_DOOR_TO_SYSTEM" in bridge_src,
            "Faltan llamadas nativas tipadas en LspdfrBridgeImpl.cs")

    # Stations: zero pending points and real coordinate sources.
    st_json = (Path(__file__).resolve().parent.parent / "src/EcoStations/data/stations.json").read_text(encoding="utf-8")
    require("\"needsInGameCalibration\": true" not in st_json, "stations.json conserva puntos pendientes de calibrar")
    require("pending in-game calibration" not in st_json, "stations.json conserva fuentes pendientes")
    stations_data = json.loads(st_json)
    for st in stations_data.get("stations", []):
        require(bool(st.get("staffPositions")), f"stations.json {st.get('id')} sin staffPositions")
        require(bool(st.get("ambientVehicles")), f"stations.json {st.get('id')} sin ambientVehicles")
        for pt in st.get("points", []):
            require(all(isinstance(pt.get(k), (int, float)) for k in ("x", "y", "z")),
                    f"stations.json {st.get('id')}.{pt.get('type')} sin coordenadas numericas")
            require(bool(pt.get("coordinateSource")), f"stations.json {st.get('id')}.{pt.get('type')} sin coordinateSource")

    fleet_vm = lml / "ES_Fleet_Lighting/data/vehicles.meta"
    require(fleet_vm.is_file(), "Falta ES_Fleet_Lighting/data/vehicles.meta")
    fleet_install = ET.parse(lml / "ES_Fleet_Lighting/install.xml").getroot()
    require(fleet_install.findtext(".//DataFiles") == "data", "ES_Fleet_Lighting debe montar data como DataFiles")
    require(fleet_install.find(".//FileReplacement") is None, "ES_Fleet_Lighting no debe reemplazar vehicles.meta entero")
    if fleet_vm.is_file():
        fv_root = ET.parse(fleet_vm).getroot()
        fv = {it.findtext("modelName"): it for it in fv_root.findall("./InitDatas/Item")}
        for mdl in ("police", "c4stella", "police2", "police3", "police4", "sheriff"):
            require(mdl in fv, f"vehicles.meta sin {mdl}")
            if mdl in fv:
                flags = (fv[mdl].findtext("flags") or "").split()
                for need in ("FLAG_HAS_LIVERY", "FLAG_EXTRAS_ALL", "FLAG_EXTRAS_STRONG", "FLAG_LAW_ENFORCEMENT"):
                    require(need in flags, f"vehicles.meta {mdl} sin {need}")
        for mdl in ("police4", "policeb", "fbi2"):
            require(mdl in fv and fv[mdl].find("diffuseTint") is not None and fv[mdl].find("diffuseTint").get("value") == "0x00FFFFFF",
                    f"vehicles.meta {mdl} debe tener diffuseTint 0x00FFFFFF")
        _fleet_txt = fleet_vm.read_text(encoding="utf-8-sig", errors="replace")
        require(not any(m.group(1).strip() for m in _tint_inner_text.finditer(_fleet_txt)),
                "ES_Fleet_Lighting vehicles.meta con texto dentro de <diffuseTint>")
        _fleet_rels = {(i.findtext("child", "").strip().lower(), i.findtext("parent", "").strip().lower())
                       for i in fv_root.findall("./txdRelationships/Item")}
        for _mdl, _parent in (("police", "vehicles_poltax_interior"), ("police2", "vehicles_poltax_interior"),
                              ("police3", "vehicles_poltax_interior"), ("police4", "vehicles_poltax_interior"),
                              ("sheriff", "vehicles_poltax_interior"), ("c4stella", "vehicles_poltax_interior"),
                              ("policeb", "vehicles_chopperbk_interior"), ("fbi2", "vehicles_cav_interior")):
            require((_mdl, _parent) in _fleet_rels,
                    f"ES_Fleet_Lighting vehicles.meta {_mdl} sin txdRelationships a {_parent}")
        cv_root = ET.parse(fleet_cv).getroot() if fleet_cv.is_file() else None
        if cv_root is not None:
            by_model = {it.findtext("modelName"): (it.find("sirenSettings").get("value") if it.find("sirenSettings") is not None else None)
                        for it in cv_root.findall("./variationData/Item")}
            require(by_model.get("fbi2") == "13", f"ES_Fleet_Lighting fbi2 debe tener sirenSettings 13: {by_model}")

    with (lml / "ES_CNP_C4_Stella/content/dlc.rpf").open("rb") as stream:
        table = list(entries(stream))
        cvm = next(e for e in table if e[0].lower() == "carvariations.meta")
        st_cv = ET.fromstring(read_binary(stream, cvm).decode("utf-8-sig", errors="replace"))
        require(st_cv.find(".//sirenSettings").get("value") == "0", "c4stella debe tener sirenSettings 0 (ELS puro)")
    with (lml / "ES_SAMUR_Addon/content/dlc.rpf").open("rb") as stream:
        table = list(entries(stream))
        cvm = next(e for e in table if e[0].lower() == "carvariations.meta")
        sa_cv = ET.fromstring(read_binary(stream, cvm).decode("utf-8-sig", errors="replace"))
        sa_models = {it.findtext("modelName"): (it.find("sirenSettings").get("value") if it.find("sirenSettings") is not None else None)
                     for it in sa_cv.findall("./variationData/Item")}
        require(sa_models.get("bmwdgpe") == "4", f"SAMUR bmwdgpe ausente o con siren incorrecto: {sa_models}")
        require(sa_models.get("bmwsamur") == "13" and sa_models.get("porschesamur") == "13" and sa_models.get("sprintersamur") == "4",
                f"SAMUR sirenSettings inesperados: {sa_models}")

    # s_f_y_cop_01, s_f_y_sheriff_01, s_m_y_hwaycop_01, s_m_y_ranger_01 y s_f_y_ranger_01 deben tener texturas españolas reales en ES_Peds_Espana.
    require("ES_Peds_Espana" in es, "ES_Peds_Espana no habilitado para peds femeninos y tráfico españoles")
    for _ped_ytd in ("s_m_y_hwaycop_01.ytd", "s_f_y_cop_01.ytd", "s_f_y_sheriff_01.ytd", "s_m_y_ranger_01.ytd", "s_f_y_ranger_01.ytd"):
        require((lml / "ES_Peds_Espana/stream" / _ped_ytd).is_file(), f"Falta textura ped español {_ped_ytd}")
    agency_text = (gta / "lspdfr/data/agency.xml").read_text(encoding="utf-8-sig")
    bare_freemode = [m.group(0) for m in __import__("re").finditer(r"<Ped\b([^>]*)>mp_f_freemode_01</Ped>", agency_text)
                     if "outfit=" not in m.group(1)]
    require(not bare_freemode, f"agency.xml tiene mp_f_freemode_01 sin outfit: {len(bare_freemode)} linea(s)")
    for rel in ("plugins/LSPDFR/UltimateBackup/DefaultRegions.xml", "plugins/LSPDFR/UltimateBackup/SpecialUnits.xml"):
        p = gta / rel
        if p.is_file():
            t = p.read_text(encoding="utf-8-sig", errors="replace")
            require("mp_f_freemode_01" not in t, f"{rel} conserva mp_f_freemode_01 sin uniforme")

    presets_ini = gta / "Plugins/EUP/presetoutfits.ini"
    require(presets_ini.is_file(), "Falta Plugins/EUP/presetoutfits.ini")
    if presets_ini.is_file():
        ptxt = presets_ini.read_text(encoding="utf-8-sig", errors="replace")
        for name in ("[ES CNP Seguridad Ciudadana Male]", "[ES CNP Seguridad Ciudadana Female]",
                     "[ES Guardia Civil Seguridad Ciudadana Male]", "[ES Guardia Civil Trafico Male]",
                     "[ES Policia Municipal Male]", "[ES SAMUR Female]", "[ES CNP GEO Male]", "[ES CNP UIP Male]",
                     "[ES CNP Cazadora Male]", "[ES CNP UIP Chaleco Tactico Male]", "[ES CNP GEO Chaleco Tactico Male]",
                     "[ES Guardia Civil Cazadora Male]", "[ES Policia Municipal Polo Male]"):
            require(name in ptxt, f"Falta preset EUP español {name}")
        require("Category2=ESPANA" in ptxt, "presetoutfits debe usar Category2=ESPANA (sin mojibake)")
        require("Category2=Espa\u00f1a" not in ptxt and "Espa\u00c3\u00b1a" not in ptxt,
                "presetoutfits contiene Category2 con mojibake")
        # Esquema completo (~764 secciones): 14 prendas int:int (incluida Parachute) + Gender/Category/Category2.
        _eup_errors = validate_eup_presets(ptxt)
        require(not _eup_errors, "presetoutfits.ini esquema EUP invalido: " + "; ".join(_eup_errors[:6]))
        _lines = ptxt.splitlines()
        _n_parachute = sum(1 for _ln in _lines if _ln.startswith("Parachute="))
        _n_sections = sum(1 for _ln in _lines if _ln.startswith("["))
        require(_n_parachute >= _n_sections and _n_parachute >= 700,
                f"presetoutfits tiene secciones sin Parachute= ({_n_parachute}/{_n_sections})")
        _tint_headers = [ln for ln in ptxt.splitlines() if ln.startswith("[") and not ln.isascii()]
        require(not _tint_headers, f"presetoutfits conserva cabeceras con tilde: {_tint_headers[:3]}")

    for rel, key, val in (("plugins/LSPDFR/CalloutInterface.ini", "CalloutMenuKey", "F3"),
                          ("plugins/LSPDFR/CalloutInterface.ini", "ForceCalloutKey", "F5")):
        p = gta / rel
        require(p.is_file(), f"Falta {rel}")
        if p.is_file():
            t = p.read_text(encoding="utf-8-sig", errors="replace")
            require(f"{key}={val}" in t, f"{rel} debe tener {key}={val}")
    for rel in ("plugins/LSPDFR/SAPF.dll", "plugins/LSPDFR/Clearance.dll",
                "plugins/LSPDFR/CalloutInterface.dll"):
        require((gta / rel).is_file(), f"Falta mod instalado {rel}")

    # CalloutInterface 1.4.1: postal/, textures/ and audio/README.txt must be complete.
    ci_dir = gta / "plugins/LSPDFR/CalloutInterface"
    require((ci_dir / "postal/ocrp.xml").is_file(), "Falta CalloutInterface/postal/ocrp.xml (crash al entrar de servicio)")
    for extra in ("postal/priest0802.xml", "postal/virus_city.xml", "postal/README.txt", "audio/README.txt"):
        require((ci_dir / extra).is_file(), f"Falta CalloutInterface/{extra}")
    ci_textures = ci_dir / "textures"
    ci_pngs = sorted(ci_textures.rglob("*.png")) if ci_textures.is_dir() else []
    require(len(ci_pngs) >= 114, f"Faltan PNG en CalloutInterface/textures: {len(ci_pngs)}/114")
    for key_png in ("cursor/cursor_default.png", "plates/blue_27x55/char_0.png", "plates/yellow_27x55/char_0.png",
                    "terminal/frames/normal.png", "terminal/tabs/active.png",
                    "terminal/sprites/alpr_camera_active.png"):
        if not (ci_textures / key_png).is_file():
            # Names can vary per build; require the folder groups instead of one exact file name.
            group = key_png.split("/", 1)[0]
            require(ci_textures.joinpath(group).is_dir() and any((ci_textures / group).rglob("*.png")),
                    f"Falta el grupo de texturas CalloutInterface/textures/{group}")
    for group, minimum in (("cursor", 2), ("plates", 78), ("terminal", 34)):
        group_pngs = list((ci_textures / group).rglob("*.png")) if (ci_textures / group).is_dir() else []
        require(len(group_pngs) >= minimum,
                f"Falta el grupo de texturas CalloutInterface/textures/{group}: {len(group_pngs)}/{minimum}")

    # NPCMemory needs DamageTrackerLib 2.0.2.0 + NPCAI_API.dll (not installed): it must stay disabled.
    npc_dll = gta / "plugins/LSPDFR/NPCMemory.dll"
    npc_dis = gta / "plugins/LSPDFR/NPCMemory.dll.disabled"
    require(not npc_dll.exists() and npc_dis.is_file(),
            "NPCMemory.dll debe estar desactivado (NPCMemory.dll.disabled) sin DamageTrackerLib 2.0.2.0/NPCAI_API.dll")
    heap = gta / "HeapAdjuster.ini"
    if heap.is_file():
        require("HEAP_SIZE = 2000" in heap.read_text(encoding="utf-8-sig", errors="replace"), "HeapAdjuster debe usar HEAP_SIZE 2000")
    st_json = (Path(__file__).resolve().parent.parent / "src/EcoStations/data/stations.json").read_text(encoding="utf-8")
    require("Ã" not in st_json and "Â" not in st_json, "stations.json contiene mojibake")
    require("PH_EXTSTRS_ROOM004" not in st_json and "PH_CORRIDOR03_ROOM" in st_json, "Entrevista de Mission Row sin sala real")
    # Solapes cero y garaje separado >= 6 m.
    import math as _m
    _stdata = json.loads(st_json)
    for _st in _stdata.get("stations", []):
        _pts = _st.get("points", [])
        _solape = False
        for _i in range(len(_pts)):
            for _j in range(_i + 1, len(_pts)):
                _a = _pts[_i]; _b = _pts[_j]
                if not (isinstance(_a.get("x"), (int, float)) and isinstance(_b.get("x"), (int, float))):
                    continue
                if abs(_a["z"] - _b["z"]) >= 2.2:
                    continue
                _d2 = _m.hypot(_a["x"] - _b["x"], _a["y"] - _b["y"])
                if _d2 < (_a.get("radius", 2.5) + _b.get("radius", 2.5) + 1.0):
                    _solape = True
                    break
            if _solape:
                break
        require(not _solape, f"Solape en {_st.get('id')}")
        _sp = _st.get("spawnPosition")
        _gar = next((p for p in _pts if p.get("type") == "garage"), None)
        if _sp and _gar and isinstance(_gar.get("x"), (int, float)):
            _gd = _m.hypot(_sp["x"] - _gar["x"], _sp["y"] - _gar["y"])
            require(_gd >= 6.0, f"Garaje demasiado cerca del spawn en {_st.get('id')}: {_gd}")
    # EcoCitations presente
    require((Path(__file__).resolve().parent.parent / "src/EcoCitations/EcoCore.Resources.EcoCitations.csproj").is_file(), "Falta proyecto EcoCitations")
    require((Path(__file__).resolve().parent.parent / "src/EcoCitations/config.json").is_file(), "Falta config EcoCitations")
    # documents folder (repo template)
    _docs = Path(__file__).resolve().parent.parent / "plugins/LSPDFR/EcoSystem/documents"
    # not required in repo; check at deploy time not here
    # teclas
    _ec = json.loads((Path(__file__).resolve().parent.parent / "src/EcoAmbientAI/config.json").read_text(encoding="utf-8-sig")) if (Path(__file__).resolve().parent.parent / "src/EcoAmbientAI/config.json").is_file() else {}
    require(str(_ec.get("attachKey", _ec.get("quickKey", ""))).strip().upper() in ("F7", "NONE"), "EcoAmbientAI attachKey inesperado")
    _ec2 = json.loads((Path(__file__).resolve().parent.parent / "src/EcoCitations/config.json").read_text(encoding="utf-8-sig"))
    require(str(_ec2.get("quickKey", "")).strip().upper() == "F8", "EcoCitations quickKey debe ser F8")
    _es = json.loads((Path(__file__).resolve().parent.parent / "src/EcoStations/config.json").read_text(encoding="utf-8-sig"))
    require(str(_es.get("quickKey", "")).strip().upper() == "F6", "EcoStations quickKey debe ser F6")
    # EcoStations tipos armory/archives y calidad real sin stubs "auto"
    for _st in _stdata.get("stations", []):
        _types = {p.get("type") for p in _st.get("points", [])}
        require("armory" in _types and "archives" in _types, f"{_st.get('id')} sin armory/archives")
        for _pt in _st.get("points", []):
            require(str(_pt.get("coordinateSource", "")).lower() != "auto", f"Punto auto residual en {_st.get('id')}: {_pt.get('type')}")
    # EcoCitations desplegado en GTA V + catalogo + carpeta documents
    cit_res = gta / "plugins/LSPDFR/EcoSystem/Resources/EcoCitations"
    require((cit_res / "EcoCore.Resources.EcoCitations.dll").is_file(), "Falta EcoCore.Resources.EcoCitations.dll desplegada en GTA V")
    require((cit_res / "data/spanish_violations.json").is_file(), "Falta catalogo spanish_violations.json desplegado en GTA V")
    require((gta / "plugins/LSPDFR/EcoSystem/documents").is_dir(), "Falta carpeta EcoSystem/documents en GTA V")

    # Paquetes españoles completos v6 (flota, taxi, peds, EUP, sirenas, comisarías)
    new_es_pkgs = (
        "ES_Taxi_Madrid", "ES_CNP_Flota_Addon", "ES_PMM_Flota_Addon", "ES_GC_Flota_Addon",
        "ES_Bomberos_Mapfre_Addon", "ES_Peds_Espana", "ES_EUP_Espana_Pack",
        "ES_Sirenas_Espanolas", "ES_Comisarias_CNP_Branding",
    )
    for _pkg in new_es_pkgs:
        require(_pkg in enabled, f"Falta mod habilitado en lml/mods.xml: {_pkg}")
        require((gta / "lml" / _pkg).is_dir(), f"Falta carpeta LML {_pkg}")
    _awc = gta / "lml/ES_Sirenas_Espanolas/audio/vehicles.awc"
    require(_awc.is_file() and _awc.stat().st_size > 10_000_000, "Falta audio/vehicles.awc español en ES_Sirenas_Espanolas")

    # Flota addon v6.0.1: diffuseTint sin texto interior, audioNameHash explicito y txdRelationships validos.
    _addon_audio = {
        "cnpleon": "POLICE", "cnpmondeo": "POLICE2", "cnpjumpyuip": "POLICET",
        "pmmc4": "POLICE", "pmmaltea": "POLICE", "pmmjumpy": "POLICET", "pmmpathf": "PRANGER",
        "gcaltea": "POLICE", "gcjumpy": "POLICET", "gcmondeo": "POLICE2",
        "atgcleon": "POLICE", "atgcmond": "POLICE2", "atgcjumpy": "POLICET", "gcheli": "POLMAV",
    }
    _addon_txd = {
        "cnpleon": "vehicles_poltax_interior", "cnpmondeo": "vehicles_poltax_interior",
        "cnpjumpyuip": "vehicles_poltax_interior", "pmmc4": "vehicles_poltax_interior",
        "pmmaltea": "vehicles_poltax_interior", "pmmjumpy": "vehicles_poltax_interior",
        "pmmpathf": "vehicles_cav_interior", "gcaltea": "vehicles_poltax_interior",
        "gcjumpy": "vehicles_poltax_interior", "gcmondeo": "vehicles_poltax_interior",
        "atgcleon": "vehicles_poltax_interior", "atgcmond": "vehicles_poltax_interior",
        "atgcjumpy": "vehicles_poltax_interior", "gcheli": "vehicles_flyer_interior",
    }
    for _pkg in ("ES_CNP_Flota_Addon", "ES_PMM_Flota_Addon", "ES_GC_Flota_Addon"):
        _vp = lml / _pkg / "data/vehicles.meta"
        require(_vp.is_file(), f"Falta vehicles.meta en {_pkg}")
        if not _vp.is_file():
            continue
        _vtxt = _vp.read_text(encoding="utf-8-sig", errors="replace")
        require(not any(m.group(1).strip() for m in _tint_inner_text.finditer(_vtxt)),
                f"{_pkg}/vehicles.meta con texto dentro de <diffuseTint>")
        _vroot = ET.fromstring(_vtxt)
        _vitems = {(it.findtext("modelName") or "").strip().lower(): it for it in _vroot.findall("./InitDatas/Item")}
        _vrels = {(i.findtext("child", "").strip().lower(), i.findtext("parent", "").strip().lower())
                  for i in _vroot.findall("./txdRelationships/Item")}
        for _mdl, _it in _vitems.items():
            if not _mdl.startswith(("cnp", "pmm", "gc", "atgc")):
                continue
            _audio = (_it.findtext("audioNameHash") or "").strip()
            require(bool(_audio), f"{_pkg} {_mdl} tiene <audioNameHash /> vacío")
            if _mdl in _addon_audio:
                require(_audio.upper() == _addon_audio[_mdl],
                        f"{_pkg} {_mdl} audioNameHash={_audio!r} (esperado {_addon_audio[_mdl]})")
            _tint = _it.find("diffuseTint")
            if _tint is not None:
                require((_tint.get("value") or "").lower() == "0x00ffffff",
                        f"{_pkg} {_mdl} diffuseTint value={_tint.get('value')} (esperado 0x00FFFFFF)")
                require(not (_tint.text or "").strip(), f"{_pkg} {_mdl} diffuseTint conserva texto interior")
            if _mdl in _addon_txd:
                require((_mdl, _addon_txd[_mdl]) in _vrels,
                        f"{_pkg} {_mdl} sin txdRelationships a {_addon_txd[_mdl]}")
        if any(mdl in _vitems for mdl in _addon_txd):
            require("vehicles_poltax_interior" in {p for _, p in _vrels},
                    f"{_pkg} sin cadena de diccionarios interiores en txdRelationships")

    for _els in (
        "CNPLEON.xml", "CNPMONDEO.xml", "CNPJUMPYUIP.xml",
        "PMMC4.xml", "PMMALTEA.xml", "PMMJUMPY.xml", "PMMPATHF.xml",
        "GCALTEA.xml", "GCJUMPY.xml", "GCMONDEO.xml",
        "ATGCLEON.xml", "ATGCMOND.xml", "ATGCJUMPY.xml",
    ):
        require((gta / "ELS/pack_default" / _els).is_file(), f"Falta VCF ELS {_els}")

    # Jurisdicción estricta desplegada en UltimateBackup DefaultRegions.xml y SpecialUnits.xml
    for _ub_name in ("DefaultRegions.xml", "SpecialUnits.xml"):
        _ub_path = gta / "plugins/LSPDFR/UltimateBackup" / _ub_name
        _ub_txt = _ub_path.read_text(encoding="utf-8-sig")
        require("<?xml" not in _ub_txt, f"{_ub_name} contiene declaracion XML prohibida")
        _ub_xml = ET.fromstring(_ub_txt)
        for _reg in _ub_xml.findall(".//LosSantosCounty") + _ub_xml.findall(".//BlaineCounty"):
            _v_list = [(v.text or "").strip().lower() for v in _reg.findall(".//Vehicle")]
            require("police" not in _v_list, f"{_ub_name} contiene 'police' en {_reg.tag}")
        for _sw in _ub_xml.findall("./LocalSWAT") + _ub_xml.findall("./NooseSWAT"):
            _sv = [(v.text or "").strip().lower() for v in _sw.findall(".//Vehicle")]
            require("fbi2" not in _sv, f"{_ub_name} contiene camion bombero 'fbi2' en {_sw.tag}")

    # Comisarías y presets EUP españoles desplegados
    _st_xml_txt = (gta / "lspdfr/data/stations.xml").read_text(encoding="utf-8-sig")
    require("<?xml" not in _st_xml_txt, "stations.xml contiene declaracion XML prohibida")
    require("Comisaría Principal CNP" in _st_xml_txt and "Paleto Bay" in _st_xml_txt and "Sheriff's" not in _st_xml_txt,
            "stations.xml sin nombres de comisarías en español")
    _eup_ini_txt = (gta / "Plugins/EUP/presetoutfits.ini").read_text(encoding="utf-8-sig", errors="replace")
    for _sec in ("[ES CNP Cazadora Male]", "[ES Guardia Civil Polo Male]", "[ES Policia Municipal Cazadora Male]"):
        require(_sec in _eup_ini_txt, f"Falta preset EUP {_sec} en presetoutfits.ini")

    print(f"Mods habilitados {len(enabled)}, ES habilitados {len(es)}, archivos ES {len(streams)}")
    for error in errors:
        print("ERROR", error)
    return not errors


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--gta", type=Path, required=True)
    args = parser.parse_args()
    raise SystemExit(0 if verify(args.gta.resolve()) else 1)
