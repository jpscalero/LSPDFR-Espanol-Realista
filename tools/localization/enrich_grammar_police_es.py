# -*- coding: utf-8 -*-
"""Enriquece y corrige typos de la gramática de voz española de GrammarPolice
para que comandos policiales naturales en español neutro funcionen sin fallos.
"""
import os
import shutil
import xml.etree.ElementTree as ET

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
GP_BASE = os.path.join(GTA, "plugins", "LSPDFR", "GrammarPolice", "grammar", "es-ES", "default")

ADDITIONS = {
    r"commands\preface.xml": ["central", "control", "central adelante", "despacho"],
    r"commands\clear.xml": ["despejado", "estoy despejado", "escena controlada", "situación controlada", "sin novedad"],
    r"commands\copy.xml": ["recibido", "enterado", "afirmativo", "diez cuatro", "confirmado"],
    r"commands\request.xml": ["envíe", "envíame", "mándame", "requiero", "pido", "solicite"],
    r"commands\status.xml": ["muéstrame", "muéstranos", "regístrame", "pásame", "me encuentro"],
    r"actions\pursuit.xml": ["en persecución", "persecución activa", "persecución en curso", "vehículo en fuga"],
    r"actions\platecheck.xml": ["matrícula", "verifique matrícula", "verifique placa", "verificar matrícula", "verificar placa", "consultar placa", "antecedentes de placa"],
    r"actions\pedcheck.xml": ["identificación", "verifique sujeto", "consultar persona", "revisar identificación", "antecedentes del sujeto"],
    r"actions\air.xml": ["apoyo aéreo", "unidad aérea", "helicóptero", "unidad ángel"],
    r"actions\ems.xml": ["unidad médica", "servicio médico", "ambulancia código tres"],
    r"actions\fire.xml": ["camión de bomberos", "unidad de bomberos", "rescate"],
    r"actions\coroner.xml": ["medicina forense", "médico forense", "levantamiento"],
    r"actions\swat.xml": ["equipo táctico", "fuerzas especiales", "swat"],
    r"actions\spikestrips.xml": ["pinchos", "ponchallantas", "banda de púas", "tira de púas"],
    r"actions\tow.xml": ["servicio de grúa", "remolque"],
    r"actions\transport.xml": ["transporte de detenido", "patrulla de transporte", "traslado"],
    r"actions\trafficstopbackup.xml": [
        "refuerzos para control de tráfico",
        "apoyo en parada de tráfico",
        "apoyo en control vehicular",
        "unidad para control de tráfico",
    ],
    r"actions\code2.xml": ["código dos por favor", "apoyo código dos"],
    r"actions\code3.xml": ["código tres inmediato", "emergencia código tres", "apoyo urgente"],
}


def indent_xml(elem, level=0):
    i = "\n" + level * "    "
    if len(elem):
        if not elem.text or not elem.text.strip():
            elem.text = i + "    "
        for child in elem:
            indent_xml(child, level + 1)
        if not child.tail or not child.tail.strip():
            child.tail = i
    elif level and (not elem.tail or not elem.tail.strip()):
        elem.tail = i


def main():
    updated = 0
    for rel, phrases in ADDITIONS.items():
        p = os.path.join(GP_BASE, rel)
        if not os.path.exists(p):
            print("[SKIP]", rel)
            continue
        bak = p + ".before-es"
        if not os.path.exists(bak):
            shutil.copy2(p, bak)
        tree = ET.parse(p)
        root = tree.getroot()
        ph_node = root.find("Phrases")
        if ph_node is None:
            continue
        existing = {el.text.strip().lower() for el in ph_node.findall("string") if el.text}
        added_here = 0
        for phr in phrases:
            if phr.lower() not in existing:
                el = ET.SubElement(ph_node, "string")
                el.text = phr
                existing.add(phr.lower())
                added_here += 1
        if added_here:
            indent_xml(root)
            xml_bytes = ET.tostring(root, encoding="utf-8", xml_declaration=True)
            ET.fromstring(xml_bytes)
            with open(p, "wb") as fh:
                fh.write(xml_bytes + b"\n")
            updated += 1
        print(f"[OK] {rel:35s} +{added_here} frases (total={len(existing)})")
    print(f"Archivos GrammarPolice actualizados: {updated}")


if __name__ == "__main__":
    main()
