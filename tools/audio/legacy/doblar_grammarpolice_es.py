# -*- coding: utf-8 -*-
"""Dobla al español los WAV de GrammarPolice que siguen en inglés.

El doblaje gratuito (111 wavs) solo cubría una parte; aquí se completan los
restantes usando la misma voz SAPI es-ES y el mismo filtro de radio.
"""
import os
import re
import sys
import shutil
import subprocess
import tempfile

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
from doblar_scanner_es import procesar_wav, PS1, VOZ  # noqa: E402

JUEGO = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
GP_DIR = os.path.join(JUEGO, "lspdfr", "audio", "scanner", "GrammarPolice Audio")
BACKUP = os.path.join(JUEGO, "_backup_audio_en_2026-11-30", "scanner", "GrammarPolice Audio")
DUB_RAR = os.environ.get("GP_DUB_RAR", "")

LETRAS = {
    "A": "alfa", "B": "bravo", "C": "charlie", "D": "delta", "E": "eco",
    "F": "foxtrot", "G": "golf", "H": "hotel", "I": "india", "J": "julieta",
    "K": "kilo", "L": "lima", "M": "mike", "N": "noviembre", "O": "óscar",
    "P": "papá", "Q": "quebec", "R": "romeo", "S": "sierra", "T": "tango",
    "U": "uniforme", "V": "víctor", "W": "whisky", "X": "rayos equis",
    "Y": "yankee", "Z": "zulú",
}

UNIDAD = {
    "ADAM": "Adán", "BOY": "chico", "CHARLES": "Carlos", "DAVID": "David",
    "EDWARD": "Eduardo", "FRANK": "Frank", "GEORGE": "Jorge", "HENRY": "Enrique",
    "HUNDRED": "cien", "IDA": "Ida", "JOHN": "Juan", "KING": "rey",
    "LINCOLN": "Lincoln", "MARY": "María", "NORA": "Nora", "OCEAN": "océano",
    "OH": "cero", "PAUL": "Pablo", "QUEEN": "reina", "ROBERT": "Roberto",
    "SAM": "Sam", "TOM": "Tomás", "UNION": "unión", "VICTOR": "Víctor",
    "WILLIAM": "Guillermo", "XRAY": "rayos equis", "YOUNG": "joven",
    "ZEBRA": "cebra",
}

FRASES = {
    "GP_ACCEPT": "recibido",
    "GP_ADVISE": "informe",
    "GP_ASSISTANCE": "asistencia",
    "GP_ATTENTION_ALL_UNITS": "atención a todas las unidades",
    "GP_ATTENTION_UNIT": "atención unidad",
    "GP_AUTHORIZED": "autorizado",
    "GP_AVAILABLE": "disponible",
    "GP_BEAT": "ronda",
    "GP_CAUTION": "precaución",
    "GP_CODE4": "código cuatro",
    "GP_CODE99": "código noventa y nueve",
    "GP_DISPATCH_AIR_UNIT": "despacho a unidad aérea",
    "GP_DISPATCH_TO": "despacho a",
    "GP_DIVISION": "división",
    "GP_EN_ROUTE": "en camino",
    "GP_GO_AHEAD": "adelante",
    "GP_IS": "es",
    "GP_IS_BACKUP_REQUIRED": "solicita refuerzos",
    "GP_IS_MEDICAL_AID_REQUIRED": "solicita asistencia médica",
    "GP_IS_SUSPECT_ARMED": "sospechoso armado",
    "GP_IS_TRANSPORT_REQUIRED": "solicita transporte",
    "GP_NEAR": "cerca de",
    "GP_NOTAUTHORIZED": "no autorizado",
    "GP_OFFICER_DOWN": "agente caído",
    "GP_OFFICER_REQUESTING_BACKUP": "agente solicita refuerzos",
    "GP_OFFICER_REQUESTS_TACTICAL_BACKUP": "agente solicita apoyo táctico",
    "GP_OH": "cero",
    "GP_OUTSTANDING_WARRANT": "orden de detención pendiente",
    "GP_PIT_NO": "no",
    "GP_PIT_YES": "sí",
    "GP_REPORT": "informe",
    "GP_REQUEST_TRAFFIC_ALERT": "solicito alerta de tráfico",
    "GP_RESPOND_CODE": "respondan código",
    "GP_ROAD_BLOCKADE": "control de carretera",
    "GP_SILENCE": "silencio",
    "GP_SITUATION": "situación",
    "GP_START_PATROL": "inicio de patrulla",
    "GP_STOLEN_VEHICLE": "vehículo robado",
    "GP_SUSPECT_IN_CUSTODY": "sospechoso bajo custodia",
    "GP_SUSPECT_LOST": "sospechoso perdido",
    "GP_TARGET_PLATE": "matrícula objetivo",
    "GP_TEN_FOUR": "recibido",
    "GP_THIS_IS_DISPATCH": "aquí central",
    "GP_TRAFFIC_CONTROL": "control de tráfico",
    "GP_TRAFFIC_CONTROL_CLEAR": "control de tráfico despejado",
    "GP_TRAFFIC_FELONY": "delito de tráfico",
    "GP_TRAFFIC_VIOLATION": "infracción de tráfico",
    "GP_TRANSPORT": "transporte",
}

SALTAR = {"GP_DELAY_1S"}

UNIDADES = ["cero", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete",
            "ocho", "nueve", "diez", "once", "doce", "trece", "catorce",
            "quince", "dieciséis", "diecisiete", "dieciocho", "diecinueve",
            "veinte"]


def numero_es(n):
    if n <= 20:
        return UNIDADES[n]
    if n < 30:
        VEINTI = {1: "veintiuno", 2: "veintidós", 3: "veintitrés", 4: "veinticuatro",
                  5: "veinticinco", 6: "veintiséis", 7: "veintisiete", 8: "veintiocho",
                  9: "veintinueve"}
        return VEINTI[n - 20]
    if n < 100:
        decenas = {3: "treinta", 4: "cuarenta", 5: "cincuenta", 6: "sesenta",
                   7: "setenta", 8: "ochenta", 9: "noventa"}[n // 10]
        resto = n % 10
        return decenas + ("" if resto == 0 else " y " + UNIDADES[resto])
    if n == 100:
        return "cien"
    return str(n)


def texto_para(nombre):
    base = nombre[:-4] if nombre.lower().endswith(".wav") else nombre
    if base in SALTAR:
        return None
    if base in FRASES:
        return FRASES[base]
    m = re.fullmatch(r"GP_UT_([A-Z]+)", base)
    if m:
        return UNIDAD[m.group(1)]
    m = re.fullmatch(r"GP_BEAT_(\d+)", base)
    if m:
        return "ronda " + numero_es(int(m.group(1)))
    m = re.fullmatch(r"GP_DIVISION_(\d+)", base)
    if m:
        return "división " + numero_es(int(m.group(1)))
    m = re.fullmatch(r"GP_(\d+)_[HLM]", base)
    if m:
        return numero_es(int(m.group(1)))
    m = re.fullmatch(r"GP_([A-Z])_[HLM]", base)
    if m:
        return LETRAS[m.group(1)]
    if base == "GP_10_4":
        return "recibido"
    m = re.fullmatch(r"GP_RESPOND_CODE_(\d+)", base)
    if m:
        return "respondan código " + numero_es(int(m.group(1)))
    # GP_ASSISTANCE_01, GP_TEN_FOUR_02... (carpeta con variantes numeradas)
    recortado = re.sub(r"_\d+$", "", base)
    if recortado in FRASES:
        return FRASES[recortado]
    return None


def nombres_doblados():
    """Nombres de wav que ya trae el doblaje gratuito."""
    res = subprocess.run([r"C:\Windows\System32\tar.exe", "-tf", DUB_RAR],
                         capture_output=True, text=True)
    if res.returncode != 0:
        return set()
    return {l.strip().replace("\\", "/").rsplit("/", 1)[-1]
            for l in res.stdout.splitlines() if l.strip().lower().endswith(".wav")}


def main():
    seco = "--dry-run" in sys.argv
    ya = nombres_doblados()
    print("Ya doblados por el pack gratuito: %d" % len(ya))

    pendientes = []
    for root, _dirs, files in os.walk(GP_DIR):
        for nombre in files:
            if not nombre.lower().endswith(".wav") or nombre in ya:
                continue
            if nombre[:-4] in SALTAR:
                continue
            ruta = os.path.join(root, nombre)
            rel = os.path.relpath(ruta, GP_DIR)
            texto = texto_para(nombre)
            pendientes.append((rel, ruta, texto, nombre))

    sin_texto = sorted({p[3] for p in pendientes if p[2] is None})
    con_texto = [p for p in pendientes if p[2] is not None]
    print("Pendientes: %d  (sin frase: %d)" % (len(con_texto), len(sin_texto)))
    if sin_texto:
        print("  Sin frase: " + ", ".join(sin_texto))
    if seco:
        return 0 if not sin_texto else 2

    textos = {}
    for _rel, _ruta, texto, _n in con_texto:
        textos.setdefault(texto, len(textos))
    print("Frases únicas: %d" % len(textos))

    tmp = tempfile.mkdtemp(prefix="gp_es_")
    tsv = os.path.join(tmp, "lineas.tsv")
    with open(tsv, "w", encoding="utf-8") as fh:
        for texto, idx in textos.items():
            fh.write("%05d\t%s\n" % (idx, texto))
    res = subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass",
                          "-File", PS1, "-Tsv", tsv, "-OutDir", tmp, "-Voice", VOZ],
                         capture_output=True, text=True)
    if res.returncode != 0:
        print(res.stdout, res.stderr)
        return 1

    total = 0
    for rel, ruta, texto, _n in con_texto:
        bruto = os.path.join(tmp, "%05d.wav" % textos[texto])
        if not os.path.exists(bruto):
            print("Falta render:", texto)
            return 1
        trabajo = os.path.join(tmp, "w%05d.wav" % total)
        shutil.copy2(bruto, trabajo)
        procesar_wav(trabajo, trabajo)
        destino = os.path.join(BACKUP, rel)
        os.makedirs(os.path.dirname(destino), exist_ok=True)
        if not os.path.exists(destino):
            shutil.copy2(ruta, destino)
        shutil.copy2(trabajo, ruta)
        total += 1
    shutil.rmtree(tmp, ignore_errors=True)
    print("Doblados %d archivos de GrammarPolice." % total)
    return 0 if not sin_texto else 2


if __name__ == "__main__":
    sys.exit(main())
