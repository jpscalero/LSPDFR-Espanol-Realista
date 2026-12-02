# -*- coding: utf-8 -*-
"""Traduce PolicingRedefined/PatDownItems.xml (61 items) y
PolicingRedefined/VehicleSearchItems.xml (74 items) al español neutro
con terminología policial precisa, preservando backup .before-es y validando XML.
"""
import os
import re
import shutil
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape as xml_escape, unescape as xml_unescape

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
PR_DIR = os.path.join(GTA, "plugins", "LSPDFR", "PolicingRedefined")

ITEM_MAP = {
    # PatDownItems - RedItems
    "a concealed handgun": "un arma de fuego corta oculta",
    "a small-caliber handgun": "un arma de fuego de pequeño calibre",
    "a long gun with a filed serial number": "un arma larga con el número de serie limado",
    "an untraceable compact firearm": "un arma de fuego compacta sin trazabilidad",
    "an unregistered handgun": "un arma de fuego corta sin registrar",
    "a folded foil with fentanyl residue": "un envoltorio de aluminio con residuos de fentanilo",
    "a wrapped bundle of heroin": "un fardo envuelto de heroína",
    "a small baggie of cocaine": "una bolsita pequeña de cocaína",
    "a vial containing PCP solution": "un vial con solución de PCP",
    "a stash of illicit oxycodone pills": "una provisión ilícita de pastillas de oxicodona",
    "a bottle of mislabelled hydrocodone": "un frasco de hidrocodona mal etiquetado",
    "a loaded magazine": "un cargador abastecido",
    "a homemade suppressor": "un silenciador artesanal",
    "a ballistic vest plate": "una placa balística de chaleco",
    "a forged government ID": "una identificación oficial falsificada",
    "a cloned credit card": "una tarjeta de crédito clonada",
    "an improvised explosive device component": "un componente para artefacto explosivo improvisado",
    "a sealed bundle of high-denomination bills with no ID": "un fajo sellado de billetes de alta denominación sin identificación",

    # PatDownItems - YellowItems
    "a folding pocket knife": "una navaja plegable de bolsillo",
    "a fixed-blade knife": "un cuchillo de hoja fija",
    "a set of brass knuckles": "una manopla metálica",
    "a small baton": "un bastón retráctil pequeño",
    "a glass pipe with residue": "una pipa de vidrio con residuos",
    "a syringe capped in a paper tube": "una jeringa tapada dentro de un tubo de papel",
    "a spoon with burn marks": "una cuchara con marcas de quemadura",
    "a small square of blotter paper": "un pequeño cuadro de papel secante impregnado",
    "a heat-sealed vape cartridge containing cannabis oil": "un cartucho de vapeo termosellado con aceite de cannabis",
    "a few loose amphetamine pills": "algunas pastillas sueltas de anfetamina",
    "wrapped prescription pills without a bottle": "pastillas de receta envueltas sin frasco",
    "multiple heat-sealed baggies": "varias bolsitas termoselladas",
    "a slim jim tool": "una ganzúa plana para abrir vehículos",
    "a set of lock picks in a small pouch": "un juego de ganzúas en un estuche pequeño",
    "bolt cutters with wear marks": "una cizalla con marcas de uso",
    "a ski mask folded in a back pocket": "un pasamontañas doblado en un bolsillo trasero",
    "two prepaid cellphones registered to different numbers": "dos teléfonos celulares prepago registrados a distintos números",
    "a credit card skimming device": "un dispositivo clonador de tarjetas (skimmer)",
    "a powerbank with modified wiring": "una batería portátil con cableado modificado",
    "a thick roll of straps of cash": "un rollo grueso de fajos de dinero en efectivo",
    "a watch-sized tracker device": "un dispositivo rastreador del tamaño de un reloj",
    "a hand-drawn map with property markings": "un mapa dibujado a mano con marcaciones de propiedades",
    "pepper spray": "gas pimienta",

    # PatDownItems - GreenItems
    "a wallet with a photo ID": "una billetera con identificación con fotografía",
    "a smartphone with a lockscreen notification": "un teléfono inteligente con una notificación en pantalla",
    "house keys on a branded keychain": "llaves de domicilio con llavero comercial",
    "a pack of cigarettes": "una cajetilla de cigarrillos",
    "a ballpoint pen": "un bolígrafo",
    "loose change in a coin pocket": "monedas sueltas en el bolsillo pequeño",
    "a transit pass or bus card": "una tarjeta o abono de transporte público",
    "a slim notebook with scribbled notes": "una libreta delgada con anotaciones",
    "a pair of sunglasses in a soft case": "unas gafas de sol en funda blanda",
    "a paperback book": "un libro de bolsillo",
    "a single boarding or event ticket": "un boleto de abordaje o de evento",
    "an insulin pen (medical)": "una pluma de insulina (uso médico)",
    "a small bottle of hand sanitizer": "un frasco pequeño de gel desinfectante",
    "an official-looking work ID badge in a lanyard": "una credencial laboral oficial en cinta portacredencial",
    "a folded receipt from a nearby store": "un recibo doblado de una tienda cercana",
    "a small pack of gum or mints": "un paquete pequeño de chicles o mentas",
    "a low-capacity powerbank": "una batería portátil de baja capacidad",
    "a pair of earbuds in a case": "unos auriculares inalámbricos en su estuche",
    "a disposable face mask": "un cubrebocas desechable",
    "a small first-aid bandage pack": "un paquete pequeño de curitas y primeros auxilios",

    # VehicleSearchItems - RedItems
    "a handgun": "un arma de fuego corta",
    "a handgun with a tampered serial number": "un arma de fuego corta con el número de serie alterado",
    "a long gun": "un arma larga",
    "a compact firearm with the serial number filed off": "un arma compacta con el número de serie limado",
    "multiple small baggies of cocaine packaged for sale": "varias bolsitas de cocaína dosificadas para venta",
    "a tied bundle of heroin": "un fardo atado de heroína",
    "a small vial of PCP solution": "un vial pequeño con solución de PCP",
    "vacuum-sealed cannabis": "cannabis envasado al vacío",
    "a prescription bottle for someone else containing oxycodone": "un frasco de receta a nombre de otra persona con oxicodona",
    "a pill organizer filled with hydrocodone tablets": "un pastillero lleno de comprimidos de hidrocodona",
    "a box of stolen credit cards": "una caja con tarjetas de crédito robadas",
    "a portable credit card skimmer": "un lector clonador de tarjetas portátil",
    "vehicle title paperwork for another owner": "documentación de propiedad vehicular a nombre de otro titular",
    "a sealed brick of currency wrapped with rubber bands": "un fajo sellado de dinero en efectivo sujeto con ligas",

    # VehicleSearchItems - YellowItems
    "a collapsible baton": "un bastón policial retráctil",
    "brass knuckles": "una manopla metálica",
    "a glass pipe with scorch marks": "una pipa de vidrio con marcas de quemadura",
    "a burnt spoon and cotton swab": "una cuchara quemada y un hisopo de algodón",
    "a capped syringe in a cup holder": "una jeringa con capuchón en el portavasos",
    "a strip of blotter paper": "una tira de papel secante impregnado",
    "loose stimulant pills without a label": "pastillas estimulantes sueltas sin etiqueta",
    "unmarked tablets in a plastic wrap": "comprimidos sin marcar en envoltorio plástico",
    "a lockpick set in a zip case": "un juego de ganzúas en estuche con cierre",
    "a slim jim door tool": "una varilla ganzúa para puertas de vehículo",
    "bolt cutters in the trunk": "una cizalla en la cajuela",
    "a pry bar with fresh paint transfer": "una palanca metálica con restos recientes de pintura",
    "a cordless drill with assorted bits": "un taladro inalámbrico con brocas surtidas",
    "a glass-punch window tool": "una herramienta rompe-cristales de impacto",
    "a handheld OBD device with cables": "un dispositivo OBD portátil con cables",
    "a second license plate that doesn't match the vehicle": "una segunda placa metálica que no coincide con el vehículo",
    "VIN rivets and a partially scraped VIN tag": "remaches y una placa VIN parcialmente raspada",
    "a roll of duct tape and black electrical tape": "un rollo de cinta gris industrial y cinta aislante negra",
    "a balaclava rolled into the glovebox": "un pasamontañas enrollado en la guantera",
    "two prepaid cellphones": "dos teléfonos celulares prepago",
    "a walkie-talkie set": "un par de radios portátiles",
    "a thick roll of small-denomination cash": "un rollo grueso de billetes de baja denominación",
    "an open beer can in the rear footwell": "una lata de cerveza abierta en el piso trasero",
    "a half-empty liquor bottle under the seat": "una botella de licor medio vacía debajo del asiento",

    # VehicleSearchItems - GreenItems
    "a registration and insurance card in the glovebox": "la tarjeta de circulación y póliza de seguro en la guantera",
    "a wallet with a driver's license": "una billetera con licencia de conducir",
    "a phone charging cable": "un cable cargador para teléfono",
    "sunglasses in a hard case": "gafas de sol en estuche rígido",
    "loose change in the center console": "monedas sueltas en la consola central",
    "a work ID badge on a lanyard": "una credencial laboral en cinta portacredencial",
    "a pay stub folded in half": "un comprobante de pago doblado por la mitad",
    "a basic tool kit": "un estuche básico de herramientas",
    "jumper cables": "cables pasa-corriente",
    "a tire inflator": "un compresor inflador de neumáticos",
    "a roadside safety triangle": "un triángulo reflectante de emergencia",
    "a first aid kit": "un botiquín de primeros auxilios",
    "a tow strap": "una eslinga de remolque",
    "a bottle of motor oil": "una botella de aceite para motor",
    "a roll of shop towels": "un rollo de toallas de taller",
    "a reusable water bottle": "una botella de agua reutilizable",
    "a backpack with school supplies": "una mochila con útiles escolares",
    "a hoodie": "una sudadera con capucha",
    "a fast-food bag with receipts": "una bolsa de comida rápida con recibos",
    "an umbrella": "un paraguas",
    "a phone mount on the windshield": "un soporte de teléfono en el parabrisas",
    "a portable power bank": "una batería portátil",
    "a small flashlight": "una linterna pequeña",
    "a pair of work gloves": "un par de guantes de trabajo",
    "a blanket in the trunk": "una manta en la cajuela",
    "a pocket notebook and pen": "una libreta de bolsillo y un bolígrafo",
    "a child's car seat": "un asiento infantil para vehículo",
    "a gym bag with clothes": "una maleta de gimnasio con ropa",
    "a grocery tote with snacks": "una bolsa reutilizable con botanas y víveres",
    "a commuter transit pass": "una tarjeta de transporte metropolitano",
}


def backup_once(path):
    bak = path + ".before-es"
    if not os.path.exists(bak):
        shutil.copy2(path, bak)


def translate_file(fname):
    full = os.path.join(PR_DIR, fname)
    backup_once(full)
    with open(full, "rb") as fh:
        raw = fh.read()
    has_bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig" if has_bom else "utf-8")

    pat = re.compile(r"(<Item\b[^>]*>)([^<>]+)(</Item>)")
    missing = []
    updated = 0

    def repl(m):
        nonlocal updated
        open_t, body, close_t = m.group(1), m.group(2), m.group(3)
        raw_val = xml_unescape(body.strip())
        if raw_val in ITEM_MAP:
            updated += 1
            return open_t + xml_escape(ITEM_MAP[raw_val]) + close_t
        # Verificar si ya estaba traducido previamente
        if raw_val in ITEM_MAP.values():
            return m.group(0)
        missing.append(raw_val)
        return m.group(0)

    new_text = pat.sub(repl, text)
    if missing:
        raise RuntimeError(f"{fname}: items sin traducir: {missing}")

    ET.fromstring(new_text.encode("utf-8"))
    with open(full, "wb") as fh:
        if has_bom:
            fh.write(b"\xef\xbb\xbf")
        fh.write(new_text.encode("utf-8"))
    print(f"[OK] {fname}: {updated} items traducidos y XML validado.")


if __name__ == "__main__":
    translate_file("PatDownItems.xml")
    translate_file("VehicleSearchItems.xml")
