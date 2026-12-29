"""Rebuild clean uncompressed LML Add-On DLC RPFs for ES_GC_BMW and ES_DGT_Zafira."""
import argparse
import os
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path


def make_content_xml(dlc_name):
    return (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        "<CDataFileMgr__ContentsOfDataFileXml>\n"
        "  <disabledFiles />\n"
        "  <includedXmlFiles />\n"
        "  <includedDataFiles />\n"
        "  <dataFiles>\n"
        "    <Item>\n"
        f"      <filename>dlc_{dlc_name}:/data/vehicles.meta</filename>\n"
        "      <fileType>VEHICLE_METADATA_FILE</fileType>\n"
        '      <overlay value="false" />\n'
        '      <disabled value="true" />\n'
        '      <persistent value="false" />\n'
        "    </Item>\n"
        "    <Item>\n"
        f"      <filename>dlc_{dlc_name}:/data/carvariations.meta</filename>\n"
        "      <fileType>VEHICLE_VARIATION_FILE</fileType>\n"
        '      <overlay value="false" />\n'
        '      <disabled value="true" />\n'
        '      <persistent value="false" />\n'
        "    </Item>\n"
        "    <Item>\n"
        f"      <filename>dlc_{dlc_name}:/%PLATFORM%/vehicles.rpf</filename>\n"
        "      <fileType>RPF_FILE</fileType>\n"
        '      <overlay value="false" />\n'
        '      <disabled value="true" />\n'
        '      <persistent value="true" />\n'
        "    </Item>\n"
        "  </dataFiles>\n"
        "  <contentChangeSets>\n"
        "    <Item>\n"
        f"      <changeSetName>{dlc_name}_AUTOGEN</changeSetName>\n"
        "      <filesToDisable />\n"
        "      <filesToEnable>\n"
        f"        <Item>dlc_{dlc_name}:/data/vehicles.meta</Item>\n"
        f"        <Item>dlc_{dlc_name}:/data/carvariations.meta</Item>\n"
        f"        <Item>dlc_{dlc_name}:/%PLATFORM%/vehicles.rpf</Item>\n"
        "      </filesToEnable>\n"
        "      <txdToLoad />\n"
        "      <txdToUnload />\n"
        "      <residentResources />\n"
        "      <unregisterResources />\n"
        "    </Item>\n"
        "  </contentChangeSets>\n"
        "  <patchFiles />\n"
        "</CDataFileMgr__ContentsOfDataFileXml>\n"
    )


def make_setup2_xml(dlc_name):
    return (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        "<SSetupData>\n"
        f"  <deviceName>dlc_{dlc_name}</deviceName>\n"
        "  <datFile>content.xml</datFile>\n"
        "  <timeStamp>00/00/0000 00:00:00</timeStamp>\n"
        f"  <nameHash>{dlc_name}</nameHash>\n"
        "  <contentChangeSetGroups>\n"
        "    <Item>\n"
        "      <NameHash>GROUP_STARTUP</NameHash>\n"
        "      <ContentChangeSets>\n"
        f"        <Item>{dlc_name}_AUTOGEN</Item>\n"
        "      </ContentChangeSets>\n"
        "    </Item>\n"
        "  </contentChangeSetGroups>\n"
        "  <type>EXTRACONTENT_COMPAT_PACK</type>\n"
        '  <order value="60" />\n'
        "</SSetupData>\n"
    )


def write_dlc_xml(root, path):
    ET.indent(root, space="  ")
    ET.ElementTree(root).write(path, encoding="utf-8", xml_declaration=True)


def build_gcbmw(repo, gta, builder_exe):
    d888 = repo / ".local/spanish_downloads/8887c8/BMW G.C. Trafico [juanmmt112]"
    d885 = repo / ".local/spanish_downloads/885bed"
    out_rpf = repo / ".local/built_addons/gcbmw/dlc.rpf"
    out_rpf.parent.mkdir(parents=True, exist_ok=True)

    with tempfile.TemporaryDirectory(prefix="eco_gcbmw_") as tmp:
        stage = Path(tmp)
        (stage / "vehicles").mkdir()
        (stage / "content.xml").write_text(make_content_xml("gcbmw"), encoding="utf-8")
        (stage / "setup2.xml").write_text(make_setup2_xml("gcbmw"), encoding="utf-8")

        vroot = ET.parse(d885 / "vehicles.meta").getroot()
        vitem = next(x for x in vroot.findall(".//InitDatas/Item") if (x.findtext("modelName") or "").lower() == "policeb")
        vitem.find("modelName").text = "gcbmw"
        vitem.find("txdName").text = "gcbmw"
        vitem.find("gameName").text = "GCBMW"
        vitem.find("audioNameHash").text = "POLICEB"
        vitem.find("diffuseTint").set("value", "0x00FFFFFF")
        vitem.find("vehicleClass").text = "VC_EMERGENCY"
        vitem.find("flags").text = (
            "FLAG_NO_BOOT FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY "
            "FLAG_NO_RESPRAY FLAG_IGNORE_ON_SIDE_CHECK FLAG_DONT_SPAWN_IN_CARGEN "
            "FLAG_HEADLIGHTS_USE_ACTUAL_BONE_POS FLAG_BIKE_CLAMP_PICKUP_LEAN_RATE "
            "FLAG_REPORT_CRIME_IF_STANDING_ON"
        )
        drivers = vitem.find("drivers")
        if drivers is not None:
            for d in list(drivers):
                drivers.remove(d)
            di = ET.SubElement(drivers, "Item")
            ET.SubElement(di, "driverName").text = "S_M_Y_HwayCop_01"
            ET.SubElement(di, "npcName")

        vout = ET.Element("CVehicleModelInfo__InitDataList")
        ET.SubElement(vout, "residentTxd").text = "vehshare"
        ET.SubElement(vout, "residentAnims")
        ET.SubElement(vout, "InitDatas").append(vitem)
        ET.SubElement(vout, "txdRelationships")
        write_dlc_xml(vout, stage / "vehicles.meta")

        croot = ET.parse(d885 / "carvariations.meta").getroot()
        citem = next(x for x in croot.findall("./variationData/Item") if (x.findtext("modelName") or "").lower() == "policeb")
        citem.find("modelName").text = "gcbmw"
        citem.find("lightSettings").set("value", "1")
        citem.find("sirenSettings").set("value", "13")
        cout = ET.Element("CVehicleModelInfoVariation")
        ET.SubElement(cout, "variationData").append(citem)
        write_dlc_xml(cout, stage / "carvariations.meta")

        shutil.copy2(d888 / "policeb.yft", stage / "vehicles/gcbmw.yft")
        shutil.copy2(d888 / "policeb_hi.yft", stage / "vehicles/gcbmw_hi.yft")
        shutil.copy2(d888 / "policeb.ytd", stage / "vehicles/gcbmw.ytd")

        run_builder(builder_exe, gta, stage, "gcbmw", out_rpf)


def build_zafiradgt(repo, gta, builder_exe):
    d31 = repo / ".local/spanish_downloads/3183b4/Opel Zafira Vehiculo DGT España"
    out_rpf = repo / ".local/built_addons/zafiradgt/dlc.rpf"
    out_rpf.parent.mkdir(parents=True, exist_ok=True)

    with tempfile.TemporaryDirectory(prefix="eco_zafira_") as tmp:
        stage = Path(tmp)
        (stage / "vehicles").mkdir()
        (stage / "content.xml").write_text(make_content_xml("zafiradgt"), encoding="utf-8")
        (stage / "setup2.xml").write_text(make_setup2_xml("zafiradgt"), encoding="utf-8")

        vroot = ET.parse(d31 / "vehicles.meta").getroot()
        vitem = next(x for x in vroot.findall(".//InitDatas/Item") if (x.findtext("modelName") or "").lower() == "police")
        vitem.find("modelName").text = "zafiradgt"
        vitem.find("txdName").text = "zafiradgt"
        vitem.find("gameName").text = "ZAFIRADGT"
        vitem.find("audioNameHash").text = "POLICE"
        vitem.find("diffuseTint").set("value", "0x00FFFFFF")
        vout = ET.Element("CVehicleModelInfo__InitDataList")
        ET.SubElement(vout, "residentTxd").text = "vehshare"
        ET.SubElement(vout, "residentAnims")
        ET.SubElement(vout, "InitDatas").append(vitem)
        ET.SubElement(vout, "txdRelationships")
        write_dlc_xml(vout, stage / "vehicles.meta")

        croot = ET.parse(d31 / "carvariations.meta").getroot()
        citem = next(x for x in croot.findall("./variationData/Item") if (x.findtext("modelName") or "").lower() == "police")
        citem.find("modelName").text = "zafiradgt"
        citem.find("lightSettings").set("value", "13")
        citem.find("sirenSettings").set("value", "13")
        cout = ET.Element("CVehicleModelInfoVariation")
        ET.SubElement(cout, "variationData").append(citem)
        write_dlc_xml(cout, stage / "carvariations.meta")

        shutil.copy2(d31 / "archivos/police.yft", stage / "vehicles/zafiradgt.yft")
        shutil.copy2(d31 / "archivos/police_hi.yft", stage / "vehicles/zafiradgt_hi.yft")
        shutil.copy2(d31 / "archivos/police.ytd", stage / "vehicles/zafiradgt.ytd")
        shutil.copy2(d31 / "archivos/police+hi.ytd", stage / "vehicles/zafiradgt+hi.ytd")

        run_builder(builder_exe, gta, stage, "zafiradgt", out_rpf)


def run_builder(builder_exe, gta, stage, dlc_name, out_rpf):
    env = dict(os.environ)
    user_dotnet = Path(os.environ["USERPROFILE"]) / ".dotnet"
    if user_dotnet.is_dir():
        env["DOTNET_ROOT"] = str(user_dotnet)
    proc = subprocess.run(
        [str(builder_exe), str(gta), str(stage), dlc_name, str(out_rpf)],
        env=env,
        capture_output=True,
        text=True,
    )
    print(proc.stdout.strip())
    if proc.returncode != 0:
        raise RuntimeError(f"build_addon_dlc fallo ({dlc_name}): {proc.stderr}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--gta", type=Path, default=Path(r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"))
    args = parser.parse_args()
    repo = Path(__file__).resolve().parent.parent
    builder = repo / ".local/build_addon_dlc/bin/Release/net10.0/build_addon_dlc.exe"
    if not builder.is_file():
        raise FileNotFoundError(f"No encontrado {builder}")
    build_gcbmw(repo, args.gta.resolve(), builder)
    build_zafiradgt(repo, args.gta.resolve(), builder)


if __name__ == "__main__":
    main()
