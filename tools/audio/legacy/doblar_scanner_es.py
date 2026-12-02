# -*- coding: utf-8 -*-
"""Dobla al español los WAV del scanner de LSPDFR que siguen en inglés.

- Hace copia de los originales en _backup_audio_en_2026-11-30/scanner/
- Sintetiza con la voz SAPI es-ES instalada (Microsoft Helena Desktop)
- Aplica filtro de radio (banda 300-3400 Hz) y normaliza
- Mantiene nombres, formato (24000 Hz, mono, 16 bits) y estructura

Uso:  python tools/doblar_scanner_es.py            (hace el trabajo)
      python tools/doblar_scanner_es.py --dry-run  (solo informa)
"""
import os
import re
import sys
import wave
import array
import math
import shutil
import subprocess
import tempfile

JUEGO = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
SCANNER = os.path.join(JUEGO, "lspdfr", "audio", "scanner")
BACKUP = os.path.join(JUEGO, "_backup_audio_en_2026-11-30", "scanner")
CORTE = 1767225600  # 2026-01-01: todo lo anterior es original en inglés
AQUI = os.path.dirname(os.path.abspath(__file__))
PS1 = os.path.join(AQUI, "render_sapi.ps1")
VOZ = "Microsoft Helena Desktop"
RATE = 24000

# ---------------------------------------------------------------- vocabulario
CRIMES = {
    "CRIME_10_99_DAVID": "código diez noventa y nueve David",
    "CRIME_11_351": "código once trescientos cincuenta y uno",
    "CRIME_2_42": "código dos cuarenta y dos",
    "CRIME_AMBULANCE_REQUESTED": "ambulancia en camino",
    "CRIME_ASSAULT": "agresión",
    "CRIME_ASSAULT_PEACE_OFFICER": "agresión a un agente",
    "CRIME_ASSAULT_WITH_A_DEADLY_WEAPON": "agresión con arma mortal",
    "CRIME_BRANDISHING_WEAPON": "amenaza con arma",
    "CRIME_DISTURBING_THE_PEACE": "alteración del orden público",
    "CRIME_GRAND_THEFT_AUTO": "robo de vehículo",
    "CRIME_GUNFIRE": "disparos",
    "CRIME_HIT_AND_RUN": "fuga tras accidente",
    "CRIME_OFFICER_IN_NEED_OF_ASSISTANCE": "agente solicita asistencia",
    "CRIME_OFFICER_REQUESTS_AIR_SUPPORT": "agente solicita apoyo aéreo",
    "CRIME_OFFICER_REQUESTS_FIRE_DEPT": "agente solicita bomberos, urgente",
    "CRIME_OFFICER_REQUESTS_TRANSPORT": "agente solicita transporte",
    "CRIME_RESIST_ARREST": "resistencia a la autoridad",
    "CRIME_ROBBERY": "robo con violencia",
    "CRIME_SHOTS_FIRED": "disparos efectuados",
    "CRIME_SHOTS_FIRED_AT_AN_OFFICER": "disparos contra un agente",
    "CRIME_SUSPECT_ON_THE_RUN": "sospechoso huyendo",
}

CONJUNCTIVES = {
    "A": "un", "AN": "un", "AT": "en", "IN": "en", "ON": "en",
    "OVER": "sobre", "NEAR": "cerca de", "INSIDE": "dentro de",
    "CLOSE_TO": "cerca de", "DRIVING_A": "conduciendo un",
    "IN_A": "en un", "ON_A": "en un",
}

RESIDENT = {
    "DISPATCH_INTRO": "central a todas las unidades",
    "INTRO": "central",
    "IN": "en",
    "OFFICER_INTRO": "unidad",
    "OUTRO": "cambio",
}
RESIDENT_SALTAR = {"INSERT", "NOISE_LOOP"}

WE_HAVE = {
    "CITIZENS_REPORT": "los ciudadanos informan de",
    "OFFICERS_REPORT": "los agentes informan de",
    "WE_HAVE": "tenemos",
}

UNITS_RESPOND = {
    "UNITS_RESPOND_CODE_02": "unidades respondan código dos",
    "UNITS_RESPOND_CODE_03": "unidades respondan código tres",
    "UNITS_RESPOND_CODE_99": "unidades respondan código noventa y nueve",
}

SUSPECT = {
    "SUSPECT_HEADING": "el sospechoso se dirige",
    "SUSPECT_IS": "el sospechoso está",
    "SUSPECT_LAST_SEEN": "el sospechoso fue visto por última vez",
    "SUSPECTS_ARE": "los sospechosos son",
    "SUSPECTS_HEADING": "los sospechosos se dirigen",
    "SUSPECTS_LAST_SEEN": "los sospechosos fueron vistos por última vez",
}

VEHICLE_CATEGORY = {
    "VEHICLE_CATEGORY_AMBULANCE": "ambulancia",
    "VEHICLE_CATEGORY_BOAT": "embarcación",
    "VEHICLE_CATEGORY_COUPE": "cupé",
    "VEHICLE_CATEGORY_FIRETRUCK": "camión de bomberos",
    "VEHICLE_CATEGORY_HELICOPTER": "helicóptero",
    "VEHICLE_CATEGORY_INDUSTRIAL_VEHICLE": "vehículo industrial",
    "VEHICLE_CATEGORY_MILITARY_VEHICLE": "vehículo militar",
    "VEHICLE_CATEGORY_PERFORMANCE_CAR": "deportivo",
    "VEHICLE_CATEGORY_SERVICE_VEHICLE": "vehículo de servicio",
    "VEHICLE_CATEGORY_SUV": "todoterreno",
    "VEHICLE_CATEGORY_TRAIN": "tren",
}

EXTRA = {
    "ATTENTION_ALL_SWAT_UNITS": "atención a todas las unidades SWAT",
    "DISPATCH_SWAT_UNITS_FROM": "unidades SWAT de",
    "SUSPECT_APPREHENDED": "sospechoso detenido",
}

COP_VOICES = {
    "HELI_APPROACHING_DISPATCH": "el helicóptero se aproxima",
    "HELI_MAYDAY_DISPATCH": "mayday, helicóptero en apuros",
    "HELI_NO_VISUAL_DISPATCH": "el helicóptero no tiene visual",
    "HELI_VISUAL_HEADING_EAST_DISPATCH": "el helicóptero tiene visual, dirección este",
    "HELI_VISUAL_HEADING_NORTH_DISPATCH": "el helicóptero tiene visual, dirección norte",
    "HELI_VISUAL_HEADING_SOUTH_DISPATCH": "el helicóptero tiene visual, dirección sur",
    "HELI_VISUAL_HEADING_WEST_DISPATCH": "el helicóptero tiene visual, dirección oeste",
    "HELI_VISUAL_ON_FOOT_DISPATCH": "el helicóptero tiene visual, sospechoso a pie",
    "REPORT_SUSPECT_CRASHED_VEHICLE": "el sospechoso ha estrellado el vehículo",
    "REPORT_SUSPECT_ENTERED_FREEWAY": "el sospechoso se ha metido en la autopista",
    "REPORT_SUSPECT_ENTERED_METRO": "el sospechoso ha entrado en el metro",
    "REPORT_SUSPECT_IS_IN_CAR": "el sospechoso va en coche",
    "REPORT_SUSPECT_IS_ON_BIKE": "el sospechoso va en moto",
    "REPORT_SUSPECT_IS_ON_FOOT": "el sospechoso va a pie",
    "REPORT_SUSPECT_LEFT_FREEWAY": "el sospechoso ha salido de la autopista",
    "REPORT_SUSPECT_SPOTTED": "sospechoso a la vista",
    "REQUEST_BACKUP": "solicito refuerzos",
    "REQUEST_GUIDANCE_DISPATCH": "solicito indicaciones",
    "SUSPECT_CRASHED": "el sospechoso se ha estrellado",
    "SUSPECT_IS_IN_CAR": "el sospechoso va en coche",
    "SUSPECT_IS_ON_BIKE": "va en moto",
    "SUSPECT_IS_ON_FOOT": "va a pie",
    "UNIT_RESPONDING_DISPATCH": "unidad en camino",
}

COLOUR = {
    "AQUA": "aguamarina", "BEIGE": "beige", "BRONZE": "bronce",
    "BROWN": "marrón", "BLUE": "azul", "GOLD": "dorado",
    "GRAPHITE": "grafito", "GREY": "gris", "GREEN": "verde",
    "MAROON": "granate", "ORANGE": "naranja", "PINK": "rosa",
    "PURPLE": "morado", "RED": "rojo", "SILVER": "plateado",
    "YELLOW": "amarillo",
}

LOCATIONS = {
    "SPECIFIC_LOCATION_BOB_MULET_SALON": "el salón de Bob Mulet",
    "SPECIFIC_LOCATION_BRADDOCK_PASS_GAS_STATION": "la gasolinera de Braddock Pass",
    "SPECIFIC_LOCATION_EARLS_MINI_MART": "el minimercado de Earl",
    "SPECIFIC_LOCATION_HARMONY_24_7_MARKET": "el supermercado 24 horas de Harmony",
    "SPECIFIC_LOCATION_LITTLE_SEOUL_RON_STATION": "la gasolinera Ron de Little Seoul",
    "SPECIFIC_LOCATION_MIRROR_PARK_GAS_STATION": "la gasolinera de Mirror Park",
    "SPECIFIC_LOCATION_STRAWBERRY_24_7_MARKET": "el supermercado 24 horas de Strawberry",
    "SPECIFIC_LOCATION_VESPUCCI_SUBURBAN": "la tienda Sub Urban de Vespucci",
    "SPECIFIC_LOCATION_VINEWOOD_24_7_MARKET": "el supermercado 24 horas de Vinewood",
    "SPECIFIC_LOCATION_VINEWOOD_BRANCH_OF_SUB_URBAN": "la sucursal de Sub Urban de Vinewood",
}

STREETS = {
    "STREET_ABE_MILTON_PKWY": "parkway Abe Milton",
    "STREET_ARMADILLO_AVE": "avenida Armadillo",
    "STREET_CENTURY_BLVD": "bulevar Century",
    "STREET_CENTURY_FWY": "autopista Century",
    "STREET_CHOLLA_SPRINGS_AVE": "avenida Cholla Springs",
    "STREET_DEL_PERRO_FWY": "autopista Del Perro",
    "STREET_ELYSIAN_FIELDS_FWY": "autopista Elysian Fields",
    "STREET_GREAT_OCEAN_HWY": "carretera Great Ocean",
    "STREET_LA_PUERTA_FWY": "autopista La Puerta",
    "STREET_MORNINGWOOD_BLVD": "bulevar Morningwood",
    "STREET_OLYMPIC_FWY": "autopista Olympic",
    "STREET_PALOMINO_FWY": "autopista Palomino",
    "STREET_POPULAR_ST": "calle Popular",
    "STREET_PORTOLA_DR": "calle Portola",
    "STREET_ROUTE_68": "ruta sesenta y ocho",
    "STREET_SENORA_FWY": "autopista Señora",
    "STREET_UNION_STREET": "calle Unión",
    "STREET_VINE_ST": "calle Vine",
    "STREET_YORK_ST": "calle York",
}

# Nombres propios de zonas: se dejan tal cual (la voz es-ES los pronuncia).
AREAS_DIRECTAS = True

DICCIONARIOS = [CRIMES, CONJUNCTIVES, RESIDENT, WE_HAVE, UNITS_RESPOND, SUSPECT,
                VEHICLE_CATEGORY, EXTRA, COP_VOICES, LOCATIONS, STREETS]


def texto_para(base):
    """Devuelve el texto español para un nombre de archivo sin _NN, o None."""
    for d in DICCIONARIOS:
        if base in d:
            return d[base]
    if base.startswith("COLOR_"):
        clave = base[len("COLOR_"):]
        partes = clave.split("_")
        if partes[0] in ("DARK", "LIGHT"):
            tono = "oscuro" if partes[0] == "DARK" else "claro"
            color = COLOUR.get("_".join(partes[1:]))
            if color:
                return "%s %s" % (color, tono)
        color = COLOUR.get(clave)
        if color:
            return color
    if base.startswith("AREA_") and AREAS_DIRECTAS:
        return base[len("AREA_"):].replace("_", " ").title()
    return None


# --------------------------------------------------------- procesado de audio
def biquad_bp(samples, rate, low=300.0, high=3400.0):
    """Filtro paso banda simple (un polo HP + un polo LP)."""
    a_hp = math.exp(-2.0 * math.pi * low / rate)
    a_lp = math.exp(-2.0 * math.pi * high / rate)
    out = array.array("h", bytes(2 * len(samples)))
    prev_x = 0.0
    hp_y = 0.0
    lp_y = 0.0
    for i, s in enumerate(samples):
        x = float(s)
        hp_y = a_hp * (hp_y + x - prev_x)
        prev_x = x
        lp_y = (1.0 - a_lp) * hp_y + a_lp * lp_y
        v = int(lp_y)
        if v > 32767:
            v = 32767
        elif v < -32768:
            v = -32768
        out[i] = v
    return out


def normalizar(samples, objetivo=0.75):
    pico = max((abs(s) for s in samples), default=0)
    if pico == 0:
        return samples
    factor = (objetivo * 32767.0) / pico
    out = array.array("h", bytes(2 * len(samples)))
    for i, s in enumerate(samples):
        v = int(s * factor)
        out[i] = 32767 if v > 32767 else (-32768 if v < -32768 else v)
    return out


def procesar_wav(origen, destino_bruto):
    with wave.open(destino_bruto, "rb") as w:
        assert w.getnchannels() == 1 and w.getsampwidth() == 2, "formato inesperado"
        rate = w.getframerate()
        datos = array.array("h")
        datos.frombytes(w.readframes(w.getnframes()))
    datos = biquad_bp(datos, rate)
    datos = normalizar(datos)
    with wave.open(destino_bruto, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(datos.tobytes())


def main():
    seco = "--dry-run" in sys.argv
    objetivos = []
    for root, _dirs, files in os.walk(SCANNER):
        for nombre in files:
            if not nombre.lower().endswith(".wav"):
                continue
            ruta = os.path.join(root, nombre)
            if os.path.getmtime(ruta) >= CORTE:
                continue
            rel = os.path.relpath(ruta, SCANNER).replace(os.sep, "/")
            if rel.startswith("CAR_MODEL/"):
                continue
            base = re.sub(r"_\d+$", "", nombre[:-4])
            if base in RESIDENT_SALTAR:
                continue
            texto = texto_para(base)
            if texto is None:
                objetivos.append((rel, ruta, None, base))
            else:
                objetivos.append((rel, ruta, texto, base))

    sin_texto = sorted({o[3] for o in objetivos if o[2] is None})
    con_texto = [o for o in objetivos if o[2] is not None]
    print("Archivos a doblar: %d" % len(con_texto))
    print("Sin frase asignada: %d" % len(sin_texto))
    if sin_texto:
        print("  " + ", ".join(sin_texto[:40]))
    if seco:
        return 0 if not sin_texto else 2
    if not con_texto:
        print("Nada que hacer.")
        return 0

    # textos únicos -> id de render
    textos = {}
    for _rel, _ruta, texto, _base in con_texto:
        textos.setdefault(texto, len(textos))
    print("Frases únicas a sintetizar: %d" % len(textos))

    tmp = tempfile.mkdtemp(prefix="lspdfr_es_")
    tsv = os.path.join(tmp, "lineas.tsv")
    with open(tsv, "w", encoding="utf-8") as fh:
        for texto, idx in textos.items():
            fh.write("%05d\t%s\n" % (idx, texto))

    print("Sintetizando con '%s'..." % VOZ)
    res = subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass",
                          "-File", PS1, "-Tsv", tsv, "-OutDir", tmp, "-Voice", VOZ],
                         capture_output=True, text=True)
    if res.returncode != 0:
        print(res.stdout)
        print(res.stderr)
        print("FALLO al sintetizar")
        return 1

    total = 0
    for rel, ruta, texto, _base in con_texto:
        idx = textos[texto]
        bruto = os.path.join(tmp, "%05d.wav" % idx)
        if not os.path.exists(bruto):
            print("Falta el render de: %s" % texto)
            return 1
        destino_backup = os.path.join(BACKUP, rel.replace("/", os.sep))
        os.makedirs(os.path.dirname(destino_backup), exist_ok=True)
        if not os.path.exists(destino_backup):
            shutil.copy2(ruta, destino_backup)
        # cada archivo necesita su propio wav procesado (no compartir el bruto)
        trabajo = os.path.join(tmp, "work_%05d.wav" % total)
        shutil.copy2(bruto, trabajo)
        try:
            procesar_wav(trabajo, trabajo)
        except AssertionError as exc:
            print("Formato inesperado en %s: %s" % (rel, exc))
            return 1
        shutil.copy2(trabajo, ruta)
        os.remove(trabajo)
        total += 1

    shutil.rmtree(tmp, ignore_errors=True)
    print("Doblados %d archivos. Originales en %s" % (total, BACKUP))
    return 0 if not sin_texto else 2


if __name__ == "__main__":
    sys.exit(main())
