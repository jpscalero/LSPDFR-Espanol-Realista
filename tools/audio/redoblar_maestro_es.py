# -*- coding: utf-8 -*-
"""Regenerador maestro v3 para TODOS los WAV de LSPDFR + StopThePed + GrammarPolice + Plugins.

Mejoras clave sobre la v2 de Freebuff:
1. Cero saltos de acento en mitad de frase: todo el pool concatenado de Central usa
   una única voz neutra estable (es-US-PalomaNeural). La 2ª voz de despacho (es-US-AlonsoNeural
   / es-MX-DaliaNeural) se usa únicamente en llamadas/respuestas completas autocontenidas.
2. Voces de unidades estrictamente en español neutro (sin mezclar 22 acentos regionales).
3. Tabla fonética fija (`phonetic_map_es.py`) para 100% de STREETS, AREAS, SPECIFIC_LOCATION,
   CAR_MODEL y alfabeto LAPD/OTAN unificado entre LSPDFR, GrammarPolice y StopThePed.
4. Regla estricta de concatenación: las piezas intermedias (`PIECE`) NO llevan clic PTT ni
   cola squelch ni pitido; solo aperturas, cierres y transmisiones completas los llevan.
5. 4 perfiles DSP reales (`audio_dsp_v3.py`): Central, Patrulla APX, Helicóptero ("Ángel")
   y EMS/Bomberos con tonos Motorola/LAPD/LAFD diferenciados por prioridad.
6. Conserva frecuencia/canales/16-bit PCM originales y cumple verificar_realismo_final.py (0/0/0/0).

Uso:
  PYTHONPATH=.tmp/pylibs python redoblar_maestro_es.py --dry-run
  PYTHONPATH=.tmp/pylibs python redoblar_maestro_es.py
  PYTHONPATH=.tmp/pylibs python redoblar_maestro_es.py --solo STREETS,AREAS
"""
import asyncio
import os
import re
import shutil
import sys
import tempfile
import zlib
from collections import Counter

HERE = os.path.dirname(os.path.abspath(__file__))
FREEBUFF_TOOLS = os.environ.get("LEGACY_TOOLS_DIR", os.path.join(HERE, "legacy"))
PYLIBS = os.environ.get("PYLIBS_DIR", "")
if PYLIBS and os.path.isdir(PYLIBS) and PYLIBS not in sys.path:
    sys.path.insert(0, PYLIBS)
sys.path.insert(0, HERE)
sys.path.insert(0, FREEBUFF_TOOLS)

import edge_tts  # noqa: E402
import miniaudio  # noqa: E402
import numpy as np  # noqa: E402

import audio_dsp_v3 as DSP  # noqa: E402
import phonetic_map_es as PM  # noqa: E402
import doblar_grammarpolice_es as GP_ORIG  # noqa: E402
import doblar_scanner_es as SC_ORIG  # noqa: E402
import mapas_resto_es as MR  # noqa: E402

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
SCANNER = os.path.join(GTA, "lspdfr", "audio", "scanner")
STP_DIR = os.path.join(GTA, "plugins", "LSPDFR", "StopThePed", "Audio")

BAK_EN_BASE = os.path.join(GTA, "_backup_audio_en_2026-11-30", "scanner")
BAK_EN_RESTO = os.path.join(GTA, "_backup_audio_en_resto_2026-12-02")
BAK_EN_STP = os.path.join(GTA, "_backup_audio_en_plugins_2026-12-02", "StopThePed")

# Voces neutras seleccionadas (sin regionalismos fuertes ni ceceo)
VOZ_CENTRAL_PRI = ("es-US-PalomaNeural", "+9%", "-1Hz")
VOZ_CENTRAL_MASC = ("es-US-AlonsoNeural", "+8%", "-2Hz")
VOZ_CENTRAL_ALT = ("es-MX-DaliaNeural", "+9%", "+0Hz")
VOZ_EMS_DISPATCH = ("es-CO-SalomeNeural", "+7%", "-1Hz")
VOZ_FIRE_DISPATCH = ("es-MX-JorgeNeural", "+8%", "-3Hz")
VOZ_AIR_1 = ("es-CO-GonzaloNeural", "+10%", "-2Hz")
VOZ_AIR_2 = ("es-MX-JorgeNeural", "+10%", "-3Hz")

# 16 oficiales neutros (12M + 4F) para las 16 carpetas de unidad + respuestas AAIC/DD
UNIT_VOICES_M = [
    ("es-US-AlonsoNeural", "+9%", "-4Hz"),
    ("es-MX-JorgeNeural", "+10%", "-2Hz"),
    ("es-CO-GonzaloNeural", "+9%", "+1Hz"),
    ("es-CL-LorenzoNeural", "+8%", "-1Hz"),
    ("es-PE-AlexNeural", "+9%", "+2Hz"),
    ("es-EC-LuisNeural", "+9%", "-3Hz"),
    ("es-GT-AndresNeural", "+8%", "-1Hz"),
    ("es-PA-RobertoNeural", "+10%", "+3Hz"),
    ("es-CR-JuanNeural", "+9%", "-5Hz"),
    ("es-SV-RodrigoNeural", "+9%", "+1Hz"),
    ("es-HN-CarlosNeural", "+10%", "-2Hz"),
    ("es-BO-MarceloNeural", "+9%", "+2Hz"),
]
UNIT_VOICES_F = [
    ("es-US-PalomaNeural", "+9%", "+2Hz"),
    ("es-MX-DaliaNeural", "+10%", "+1Hz"),
    ("es-CO-SalomeNeural", "+9%", "+3Hz"),
    ("es-CR-MariaNeural", "+9%", "+0Hz"),
]

COP_FOLDER_VOICE = {
    "s_m_y_cop_01_black_full_01": UNIT_VOICES_M[0],
    "s_m_y_cop_01_black_full_02": UNIT_VOICES_M[1],
    "s_m_y_cop_01_black_mini_01": UNIT_VOICES_M[2],
    "s_m_y_cop_01_black_mini_02": UNIT_VOICES_M[3],
    "s_m_y_cop_01_black_mini_03": UNIT_VOICES_M[4],
    "s_m_y_cop_01_black_mini_04": UNIT_VOICES_M[5],
    "s_m_y_cop_01_white_full_01": UNIT_VOICES_M[6],
    "s_m_y_cop_01_white_full_02": UNIT_VOICES_M[7],
    "s_m_y_cop_01_white_mini_01": UNIT_VOICES_M[8],
    "s_m_y_cop_01_white_mini_02": UNIT_VOICES_M[9],
    "s_m_y_cop_01_white_mini_03": UNIT_VOICES_M[10],
    "s_m_y_cop_01_white_mini_04": UNIT_VOICES_M[11],
    "s_f_y_cop_01_black_full_01": UNIT_VOICES_F[0],
    "s_f_y_cop_01_black_full_02": UNIT_VOICES_F[1],
    "s_f_y_cop_01_white_full_01": UNIT_VOICES_F[2],
    "s_f_y_cop_01_white_full_02": UNIT_VOICES_F[3],
}

# Frases mejoradas con variantes múltiples en español neutro y protocolo EE. UU.
CUSTOM_PHRASES = {
    "ATTENTION_ALL_UNITS_01": "Atención a todas las unidades,",
    "ATTENTION_ALL_UNITS_02": "Central a todas las unidades,",
    "ATTENTION_ALL_UNITS_03": "Todas las unidades atentas,",
    "ATTENTION_ALL_UNITS_04": "Aviso general de Central,",
    "ATTENTION_ALL_UNITS_05": "Atención patrullas en servicio,",
    "ATTENTION_ALL_SWAT_UNITS_01": "Atención a todas las unidades SWAT,",
    "ATTENTION_ALL_SWAT_UNITS_02": "Central a unidades tácticas SWAT,",
    "DISPATCH_SWAT_UNITS_FROM_01": "desplieguen unidades SWAT desde",
    "UNITS_RESPOND_CODE_02_01": "unidades respondan Código dos.",
    "UNITS_RESPOND_CODE_02_02": "acudan Código dos al lugar.",
    "UNITS_RESPOND_CODE_03_01": "unidades respondan Código tres de emergencia.",
    "UNITS_RESPOND_CODE_03_02": "respuesta inmediata Código tres con sirenas.",
    "UNITS_RESPOND_CODE_99_01": "alerta Código noventa y nueve, prioridad máxima.",
    "UNITS_RESPOND_CODE_99_02": "todas las unidades Código noventa y nueve de emergencia.",
    "UNITS_RESPOND_CODE_99_03": "emergencia general, Código noventa y nueve.",
    "REPORT_RESPONSE_COPY_01": "Recibido, diez-cuatro.",
    "REPORT_RESPONSE_COPY_02": "Copiado por Central.",
    "REPORT_RESPONSE_COPY_03": "Recibido, adelante.",
    "REPORT_RESPONSE_COPY_04": "Diez-cuatro, entendido.",
    "ASSISTANCE_REQUIRED_01": "se requiere apoyo adicional en el lugar.",
    "ASSISTANCE_REQUIRED_02": "solicitan asistencia en la escena.",
    "ASSISTANCE_REQUIRED_03": "se necesitan refuerzos en el punto.",
    "ASSISTANCE_REQUIRED_04": "se requiere apoyo policial inmediato.",
    "CRIME_10_99_DAVID_01": "emergencia diez-noventa y nueve David",
    "CRIME_11_351_01": "aviso once trescientos cincuenta y uno",
    "CRIME_11_351_02": "incidente once trescientos cincuenta y uno",
    "CRIME_2_42_01": "agresión código dos cuarenta y dos",
    "CRIME_AMBULANCE_REQUESTED_01": "ambulancia solicitada, en camino",
    "CRIME_AMBULANCE_REQUESTED_02": "unidad médica de rescate despachada",
    "CRIME_AMBULANCE_REQUESTED_03": "servicio médico de emergencias en ruta",
    "CRIME_OFFICER_REQUESTS_FIRE_DEPT_01": "agente solicita bomberos de urgencia",
    "CRIME_SHOTS_FIRED_01": "disparos reportados",
    "CRIME_SHOTS_FIRED_AT_AN_OFFICER_01": "disparos contra un agente",
    "CRIME_SHOTS_FIRED_AT_AN_OFFICER_02": "fuego contra agente policial",
    "CRIME_SHOTS_FIRED_AT_AN_OFFICER_03": "agente bajo fuego, disparos reportados",
    "CRIME_OFFICER_IN_NEED_OF_ASSISTANCE_01": "agente solicita refuerzos urgentes",
    "CRIME_OFFICER_IN_NEED_OF_ASSISTANCE_02": "agente en apuros necesita apoyo",
    "CRIME_OFFICER_IN_NEED_OF_ASSISTANCE_03": "petición urgente de asistencia policial",
    "CRIME_OFFICER_IN_NEED_OF_ASSISTANCE_04": "agente requiere refuerzos inmediatos",
    # Mejoras de calidad sobre mapas previos
    "DD_COPY_STANDINGBY": "copiado, en espera de instrucciones",
    "DD_COPY": "recibido, en camino",
    "DD_GO_AHEAD": "Central al habla, adelante",
    "DD_AVAILABLE": "unidad disponible, diez-ocho",
    "DD_ENROUTE": "unidad en camino",
    "DD_ON_LOCATION": "unidad en el lugar, diez-noventa y siete",
    "DD_CODEFOUR": "Código cuatro, situación controlada",
    "DD_CLEARSCENE": "escena despejada, Código cuatro",
    "DD_SUSPECT_CUSTODY": "sospechoso bajo custodia, solicito traslado",
    "DD_OFFICER_INJURED": "agente herido, solicito ambulancia urgente",
    "DD_SUSPECT_DOWN": "sospechoso abatido, solicito asistencia médica",
    "DD_STAGEEMS": "unidad médica en espera de escena segura",
    "DD_STAGEEMS_CHECK": "confirmen acceso para ambulancia",
    "DD_STAGEFR": "camión de bomberos en espera de acceso",
    "DD_STAGEFR_CHECK": "confirmen acceso para bomberos",
    "DD_MEDICSTAGED": "servicio médico en espera",
    "DD_FRSTAGED": "bomberos en espera en perímetro",
    "DD_MEDEVAC": "evacuación médica en camino",
    "DD_TOW": "grúa despachada al lugar",
    "DD_CORONER": "unidad forense en camino",
    "DD_SHOTS_FIRED": "disparos reportados, solicito refuerzos",
    "686_SUSPECT_IS_10": "sospechoso detenido",
    "686_OFFICERS_TRANSPORTING_SUSPECT_UNDER_ATTACK": "patrulla de traslado bajo ataque, solicito refuerzos",
    "686_CRIME_OFFICER_DOWN": "agente caído, solicito refuerzos y ambulancia",
    "686_CRIME_CAR_ON_FIRE": "vehículo en llamas, bomberos solicitados",
    "686_CRIME_UNCONSCIOUS_CIVILIAN": "civil inconsciente, asistencia médica solicitada",
    "PR_UnitEMS": "ambulancia de rescate en camino",
    "PR_UnitFire": "camión de bomberos en camino",
    "PR_TenFour": "diez-cuatro, recibido",
    "PR_RespondingCodeTwo": "respondiendo Código dos, en camino",
    "PR_RespondingCodeThree": "respondiendo Código tres, en camino",
    "PR_RespondCodeTwo": "respondan Código dos",
    "PR_RespondCodeThree": "respondan Código tres de emergencia",
    "DaddyCop": "agente veterano",
    "GP_10_4": "diez-cuatro, recibido",
    "GP_TEN_FOUR": "diez-cuatro",
    "GP_CODE4": "Código cuatro, escena controlada",
    "GP_CODE99": "Código noventa y nueve, emergencia",
    "GP_EN_ROUTE": "en camino al lugar",
    "GP_OFFICER_DOWN": "agente caído, emergencia",
    "GP_START_PATROL": "unidad diez-ocho, iniciando patrulla",
    "GP_SUSPECT_IN_CUSTODY": "sospechoso detenido bajo custodia",
    "GP_SUSPECT_LOST": "perdemos contacto visual con el sospechoso",
    "GP_AVAILABLE": "unidad diez-ocho, disponible",
}

SKIP_NAMES = {
    "GP_SILENCE", "GP_DELAY_1S", "DD_PAUSE", "_NO_SOUND_",
    "NOISE_LOOP_01", "STP_RADIO_CLICK",
}
SKIP_PREFIXES = ("INSERT_", "DD_BLIP", "DD_START_BLIP", "DD_END_BLIP", "DD_PANIC_TONE")


def should_skip(relposix, base_no_ext):
    if base_no_ext in SKIP_NAMES or base_no_ext.startswith(SKIP_PREFIXES):
        return True
    if relposix.startswith("UnitedCallouts Audio/"):
        return True
    if "/DD_BLIPS/" in ("/" + relposix):
        return True
    return False


def text_for_wav(relposix, fname):
    no_ext = fname[:-4]
    base = re.sub(r"_\d+$", "", no_ext)
    top = relposix.split("/")[0]

    # 1. Override exacto con variantes o sin sufijo
    if no_ext in CUSTOM_PHRASES:
        return MR.acentuar(CUSTOM_PHRASES[no_ext])
    if base in CUSTOM_PHRASES:
        return MR.acentuar(CUSTOM_PHRASES[base])

    # 2. Tablas fonéticas maestras
    if top == "STREETS":
        return PM.street_text(base)
    if top == "AREAS":
        return PM.area_text(base)
    if top == "SPECIFIC_LOCATION":
        return PM.SPECIFIC_LOCATIONS.get(base)
    if top == "CAR_MODEL":
        if base in PM.CAR_MODELS_EXTRA:
            return PM.CAR_MODELS_EXTRA[base]
        t = MR.car_texto(base)
        if t:
            return MR.acentuar(t)
    if top == "UNIT_SIGNS":
        m = re.fullmatch(r"BEAT_(\d+)", no_ext)
        if m:
            return "zona " + MR.num_es(m.group(1))
        m = re.fullmatch(r"DIV_(\d+)", no_ext)
        if m:
            return "división " + MR.num_es(m.group(1))
        if base == "HUNDRED":
            return "cien"
        if base == "OH":
            return "cero"
        return PM.LAPD_UNITS.get(base)

    # 3. StopThePed (NATO unificado)
    if top == "StopThePed":
        m = re.fullmatch(r"STP_([A-Z])", no_ext)
        if m:
            return PM.NATO_ES[m.group(1)]
        m = re.fullmatch(r"STP_([0-9])", no_ext)
        if m:
            return MR.num_es(int(m.group(1)))
        stp_phr = {
            "STP_10_4": "diez-cuatro, recibido",
            "STP_APPROACH_WITH_CAUTION": "aproxímese con precaución",
            "STP_STOLEN_VEHICLE": "vehículo robado",
            "STP_TARGET_IS": "el objetivo es",
            "STP_TARGET_VEHICLE_LICENSE_PLATE": "matrícula del vehículo objetivo",
            "STP_TRAFFIC_FELONY": "delito grave de tráfico",
            "STP_TRAFFIC_VIOLATION": "infracción de tráfico",
            "STP_WARRANT_ISSUED": "orden de detención emitida",
        }
        return stp_phr.get(no_ext)

    # 4. GrammarPolice (unificado con LAPD_UNITS y NATO_ES)
    if top == "GrammarPolice Audio":
        m = re.fullmatch(r"GP_UT_([A-Z]+)", no_ext)
        if m:
            return PM.LAPD_UNITS.get(m.group(1), m.group(1).title())
        m = re.fullmatch(r"GP_([A-Z])_[HLM]", no_ext)
        if m:
            return PM.NATO_ES.get(m.group(1), m.group(1))
        m = re.fullmatch(r"GP_(\d+)_[HLM]", no_ext)
        if m:
            return MR.num_es(int(m.group(1)))
        m = re.fullmatch(r"GP_BEAT_(\d+)", no_ext)
        if m:
            return "ronda " + MR.num_es(int(m.group(1)))
        m = re.fullmatch(r"GP_DIVISION_(\d+)", no_ext)
        if m:
            return "división " + MR.num_es(int(m.group(1)))
        m = re.fullmatch(r"GP_RESPOND_CODE_(\d+)", no_ext)
        if m:
            return "respondan Código " + MR.num_es(int(m.group(1)))
        t = GP_ORIG.texto_para(fname)
        return MR.acentuar(t) if t else None

    # 5. Resto de plugins y scanner base
    if top in ("Dynamic Dispatch", "PolicingRedefinedAudio", "AAIC", "ChillLSCalloutsAudio", "686Callouts Audio", "PyroPlugins"):
        t = MR.texto_para(relposix, no_ext, base)
        if t:
            return t

    # Scanner base
    t = SC_ORIG.texto_para(base)
    if t:
        return MR.acentuar(t)
    t = MR.texto_para(relposix, no_ext, base)
    return t


def classify_voice_and_profile(relposix, fname):
    """Devuelve ((voz, rate, pitch), perfil_dsp, es_estres)."""
    no_ext = fname[:-4]
    top = relposix.split("/")[0]
    up = relposix.upper()

    estres = any(k in up for k in (
        "SHOTS_FIRED", "OFFICER_DOWN", "OFFICER_INJURED", "CODE_99", "CODE99",
        "CODE_03", "CODE3", "PURSUIT", "HOT_PURSUIT", "FLEEING", "MAYDAY",
        "UNDER_ATTACK", "10_99", "ASSAULT_WITH_A_DEADLY", "PANIC", "EMERGENCY",
    ))

    # 1. EMS & Bomberos (solo avisos médicos/bomberos autónomos, nunca piezas de CRIMES)
    ems_standalone = (
        "PR_UnitEMS", "PR_UnitFire", "DD_MEDEVAC", "DD_MEDICSTAGED",
        "DD_STAGEEMS", "DD_FRSTAGED", "DD_STAGEFR", "DD_CORONER",
    )
    if any(k in relposix for k in ems_standalone):
        is_fire = any(k in up for k in ("FIRE", "FRSTAGED", "STAGEFR"))
        voz = VOZ_FIRE_DISPATCH if is_fire else VOZ_EMS_DISPATCH
        return voz, "EMS_FIRE", estres

    # 2. Helicóptero ("Ángel" - solo piloto en vuelo)
    is_heli_pilot = (
        (top in COP_FOLDER_VOICE and "HELI_" in up)
        or "UNIT_AIR1" in up
        or "686_HELI_APPROACHING" in up
        or "686_OPERATING_MAVERICK" in up
    )
    if is_heli_pilot:
        h = zlib.crc32(relposix.encode("utf-8"))
        voz = VOZ_AIR_1 if h % 2 == 0 else VOZ_AIR_2
        return voz, "UNIT_AIR", estres

    # 3. Carpetas de unidades de policía (16 voces fijas por carpeta)
    if top in COP_FOLDER_VOICE:
        voz = COP_FOLDER_VOICE[top]
        if estres:
            voz = (voz[0], "+13%", voz[2])
        return voz, "UNIT_GROUND", estres

    # 4. AAIC unidades en patrulla
    if top == "AAIC" and "/UNIT_" in ("/" + relposix):
        unit_id = relposix.split("/")[1] if "/" in relposix else no_ext
        h = zlib.crc32(unit_id.encode("utf-8"))
        voz = UNIT_VOICES_F[h % len(UNIT_VOICES_F)] if h % 4 == 0 else UNIT_VOICES_M[h % len(UNIT_VOICES_M)]
        if estres:
            voz = (voz[0], "+13%", voz[2])
        return voz, "UNIT_GROUND", estres

    # 5. Respuestas de unidad en DD / PR / 686 / GP / RESIDENT
    unit_markers = (
        "DD_AVAILABLE", "DD_ENROUTE", "DD_ON_LOCATION", "DD_CODEFOUR", "DD_CLEARSCENE",
        "DD_SUSPECT_CUSTODY", "DD_SUSPECT_DOWN", "DD_OFFICER_INJURED", "DD_SHOTS_FIRED",
        "DD_FLEEING_SUSPECT", "DD_GOINGPIT", "DD_END_PATROL", "DD_START_PATROL",
        "DD_SPIKES_SET", "DD_ROADBLOCK", "DD_TASER", "DD_BUSY", "DD_PURSUIT_UPDATES",
        "PR_Responding", "PR_TenFour", "686_OFFICERS_", "686_SUSPECT_IN_CUSTODY",
        "686_TRANSPORT_UNDER_ATTACK", "686_REQUESTING_AIR_SUPPORT",
        "GP_EN_ROUTE", "GP_OFFICER_DOWN", "GP_START_PATROL",
        "GP_SUSPECT_IN_CUSTODY", "GP_SUSPECT_LOST", "GP_TEN_FOUR", "GP_AVAILABLE",
        "OFFICER_INTRO",
    )
    if any(k in relposix for k in unit_markers):
        h = zlib.crc32(relposix.encode("utf-8"))
        voz = UNIT_VOICES_F[h % len(UNIT_VOICES_F)] if h % 4 == 0 else UNIT_VOICES_M[h % len(UNIT_VOICES_M)]
        if estres:
            voz = (voz[0], "+13%", voz[2])
        return voz, "UNIT_GROUND", estres

    # 6. StopThePed
    if top == "StopThePed":
        if no_ext in ("STP_10_4", "STP_APPROACH_WITH_CAUTION"):
            return VOZ_CENTRAL_PRI, "DISPATCH_FULL", False
        if no_ext in ("STP_TARGET_IS", "STP_TARGET_VEHICLE_LICENSE_PLATE"):
            return VOZ_CENTRAL_PRI, "DISPATCH_OPEN", False
        return VOZ_CENTRAL_PRI, "DISPATCH_PIECE", False

    # 7. Cabeceras de Central (DISPATCH_OPEN: tono + PTT al inicio, cola limpia para concatenar)
    opener_markers = (
        "ATTENTION_ALL_UNITS", "ATTENTION_ALL_SWAT", "DISPATCH_INTRO", "RESIDENT/INTRO",
        "GP_ATTENTION_ALL_UNITS", "GP_ATTENTION_UNIT", "GP_DISPATCH_TO", "GP_THIS_IS_DISPATCH",
        "PR_AttentionAllUnits", "PR_AllUnitsRespond", "AAIC/DISPATCH_TO_UNIT",
    )
    if any(k in relposix for k in opener_markers):
        return VOZ_CENTRAL_PRI, "DISPATCH_OPEN", estres

    # 8. Cierres de frase concatenada de Central (misma voz Paloma, solo squelch al final)
    closer_markers = (
        "UNITS_RESPOND/", "CROOK_ARRESTED/", "ASSISTANCE_REQUIRED/", "ATTEMPT_TO_FIND/",
        "RESIDENT/OUTRO", "PR_RespondCode", "PR_ProceedWithCaution",
        "GP_RESPOND_CODE", "AAIC/PROCEED", "AAIC/REMAIN", "686_ALL_UNITS_PROVIDE_BACKUP",
    )
    if any(k in relposix for k in closer_markers):
        voz = (VOZ_CENTRAL_PRI[0], "+10%", VOZ_CENTRAL_PRI[2]) if estres else VOZ_CENTRAL_PRI
        return voz, "DISPATCH_CLOSER", estres

    # 9. Llamadas de ciudadano 911 en ChillLS
    if "ChillLSCalloutsAudio/Caller/Dispatch/WomenCaller" in relposix:
        return ("es-MX-DaliaNeural", "+7%", "+2Hz"), "DISPATCH_FULL", True

    # 10. Respuestas y avisos completos autónomos de Central (alternan Paloma / Alonso / Dalia)
    dd_piece_subfolders = ("DD_CALL_IDS", "DD_PLATE_CHECK_FIRST", "DD_PLATE_CHECK_MEDIAL", "DD_PLATE_CHECK_FINAL")
    dd_piece_names = (
        "DD_NORTHBOUND", "DD_SOUTHBOUND", "DD_EASTBOUND", "DD_WESTBOUND",
        "DD_FOOT_NORTHBOUND", "DD_FOOT_SOUTHBOUND", "DD_FOOT_EASTBOUND", "DD_FOOT_WESTBOUND",
        "DD_ONFOOT", "DD_SEDAN", "DD_SUV", "DD_TRUCK", "DD_VAN", "DD_MOTORCYCLE",
        "DD_MUSCLE_CAR", "DD_SPORTS_CAR", "DD_BICYCLE", "DD_CONSTRUCTION_VEHICLE", "DD_LARGE_TRUCK",
        "DD_DARK_", "DD_LIGHT_", "DD_SPEED_", "DD_CAR", "DD_CITY", "DD_COUNTY",
    )
    is_dd_standalone = (
        top == "Dynamic Dispatch"
        and not any(s in relposix for s in dd_piece_subfolders)
        and not any(s in no_ext for s in dd_piece_names)
    )
    standalone_complete = (
        is_dd_standalone
        or top in ("REPORT_RESPONSE",)
        or any(k in relposix for k in (
            "686_CRIME_OFFICER_DOWN", "686_CRIME_POLICE_CONVOY_UNDER_ATTACK",
            "ChillLSCalloutsAudio/InformantPanicAlarm", "ChillLSCalloutsAudio/PursuitStandoff",
            "PYRO_HOT_PURSUIT", "PYRO_OFFICER_SHOOTOUT", "PYRO_INJURED_COP",
            "GP_ACCEPT", "GP_CAUTION", "GP_CODE4", "GP_CODE99", "GP_GO_AHEAD",
            "GP_PIT_", "GP_ROAD_BLOCKADE", "GP_TRAFFIC_CONTROL", "GP_DISPATCH_AIR_UNIT",
            "PR_DispatchingAirUnit", "PR_DispatchingSwat", "PR_UnitTowtruck",
            "PR_UnitPrisonerTransport", "PR_TrafficControl",
        ))
    )
    if standalone_complete:
        h = zlib.crc32(relposix.encode("utf-8"))
        pool = (VOZ_CENTRAL_PRI, VOZ_CENTRAL_MASC, VOZ_CENTRAL_ALT)
        voz = pool[h % len(pool)]
        if estres:
            voz = (voz[0], "+10%", voz[2])
        is_alert = any(k in up for k in ("CODE99", "PANIC", "OFFICER_DOWN", "CONVOY_UNDER_ATTACK", "HOT_PURSUIT", "SHOOTOUT", "INJURED_COP", "PURSUITSTANDOFF"))
        return voz, ("DISPATCH_ALERT" if is_alert else "DISPATCH_FULL"), estres

    # 11. Resto: pieza concatenada de Central con única voz neutra Paloma (0 cambios de voz en una frase)
    return VOZ_CENTRAL_PRI, "DISPATCH_PIECE", estres


def format_from_backup(relposix, actual_path):
    """Lee rate/ch/sw del backup inglés original (si existe) o del archivo actual."""
    candidates = []
    if relposix.startswith("StopThePed/"):
        candidates.append(os.path.join(BAK_EN_STP, os.path.basename(actual_path)))
    else:
        candidates.append(os.path.join(BAK_EN_BASE, relposix.replace("/", os.sep)))
        candidates.append(os.path.join(BAK_EN_RESTO, relposix.replace("/", os.sep)))
    candidates.append(actual_path)

    for c in candidates:
        if os.path.exists(c):
            try:
                r, ch, _n, sw = DSP.leer_wav_info(c)
                if sw == 2:
                    return DSP.rate_estandar(r), (1 if ch not in (1, 2) else ch), c
            except Exception:
                pass
    # Sin referencia inglesa ni archivo previo: el pack completo usa 24 kHz mono.
    # (Antes devolvía 32000 y las variantes nuevas quedaban fuera de formato.)
    return 24000, 1, None


def collect_items(solo_set=None):
    items = []
    skipped = []

    # 1. Scanner LSPDFR
    for root, _dirs, files in os.walk(SCANNER):
        for fname in sorted(files):
            if not fname.lower().endswith(".wav"):
                continue
            full = os.path.join(root, fname)
            relposix = os.path.relpath(full, SCANNER).replace(os.sep, "/")
            top = relposix.split("/")[0]
            if solo_set and top not in solo_set:
                continue
            no_ext = fname[:-4]
            if should_skip(relposix, no_ext):
                skipped.append((relposix, "efecto/silencio/desactivado"))
                continue
            txt = text_for_wav(relposix, fname)
            if not txt:
                skipped.append((relposix, "sin mapa de texto"))
                continue
            rate, ch, bak_ref = format_from_backup(relposix, full)
            voz, perfil, estres = classify_voice_and_profile(relposix, fname)
            # Silencio mínimo en piezas concatenables para encadenamiento natural (siempre >= 6 ms)
            lead_s = 0.008 if "PIECE" in perfil else 0.015
            tail_s = 0.009 if "PIECE" in perfil else 0.022
            items.append({
                "rel": relposix,
                "actual": full,
                "top": top,
                "texto": txt,
                "rate": rate,
                "ch": ch,
                "voz": voz,
                "perfil": perfil,
                "estres": estres,
                "lead_s": lead_s,
                "tail_s": tail_s,
            })

    # 2. StopThePed Audio
    if (not solo_set or "StopThePed" in solo_set) and os.path.isdir(STP_DIR):
        for fname in sorted(os.listdir(STP_DIR)):
            if not fname.lower().endswith(".wav"):
                continue
            full = os.path.join(STP_DIR, fname)
            relposix = "StopThePed/" + fname
            if fname[:-4] in SKIP_NAMES:
                skipped.append((relposix, "efecto"))
                continue
            txt = text_for_wav(relposix, fname)
            if not txt:
                skipped.append((relposix, "sin mapa de texto"))
                continue
            rate, ch, _ = format_from_backup(relposix, full)
            voz, perfil, estres = classify_voice_and_profile(relposix, fname)
            items.append({
                "rel": relposix,
                "actual": full,
                "top": "StopThePed",
                "texto": txt,
                "rate": rate,
                "ch": ch,
                "voz": voz,
                "perfil": perfil,
                "estres": estres,
                "lead_s": 0.008 if "PIECE" in perfil else 0.015,
                "tail_s": 0.009 if "PIECE" in perfil else 0.022,
            })

    return items, skipped


async def _synth_one(sem, voz, rate, pitch, texto, destino):
    async with sem:
        for attempt in range(4):
            try:
                comm = edge_tts.Communicate(texto, voz, rate=rate, pitch=pitch)
                await comm.save(destino)
                if os.path.exists(destino) and os.path.getsize(destino) > 600:
                    return None
                raise RuntimeError("mp3 vacío")
            except Exception as exc:
                if attempt == 3:
                    return f"{voz} | {texto[:40]}: {exc}"
                await asyncio.sleep(1.0 + attempt)


async def synth_all(tasks):
    sem = asyncio.Semaphore(10)
    res = await asyncio.gather(*[_synth_one(sem, *t) for t in tasks])
    return [r for r in res if r]


def main():
    dry_run = "--dry-run" in sys.argv
    solo_set = None
    if "--solo" in sys.argv:
        val = sys.argv[sys.argv.index("--solo") + 1]
        solo_set = {x.strip() for x in val.split(",") if x.strip()}

    items, skipped = collect_items(solo_set)
    print(f"WAV a regenerar (v3): {len(items)}", flush=True)
    print(f"Saltados (efectos/silencios/inactivos): {len(skipped)}", flush=True)
    print("  por perfil:", dict(Counter(i["perfil"] for i in items)), flush=True)
    print("  por carpeta:", dict(Counter(i["top"] for i in items)), flush=True)

    unmapped = [r for r, m in skipped if m == "sin mapa de texto"]
    if unmapped:
        print(f"AVISO sin mapa ({len(unmapped)}): {unmapped[:15]}", flush=True)

    unique_renders = {}
    for i in items:
        k = (i["voz"][0], i["voz"][1], i["voz"][2], i["texto"])
        unique_renders.setdefault(k, None)
    print(f"Frases TTS únicas a sintetizar: {len(unique_renders)}", flush=True)

    if dry_run:
        return 0

    tmp = tempfile.mkdtemp(prefix="lspdfr_v3_")
    tasks = []
    mp3_map = {}
    for idx, k in enumerate(unique_renders):
        mp3 = os.path.join(tmp, f"{idx:05d}.mp3")
        mp3_map[k] = mp3
        tasks.append((k[0], k[1], k[2], k[3], mp3))

    print("Sintetizando voces neuronales con Edge TTS...", flush=True)
    errs = asyncio.run(synth_all(tasks))
    if errs:
        print(f"Errores TTS ({len(errs)}):", flush=True)
        for e in errs[:10]:
            print(" ", e, flush=True)

    decoded_cache = {}
    ok = 0
    fail = 0
    for idx, item in enumerate(items, 1):
        k = (item["voz"][0], item["voz"][1], item["voz"][2], item["texto"])
        mp3 = mp3_map.get(k)
        if not mp3 or not os.path.exists(mp3):
            fail += 1
            continue
        if k not in decoded_cache:
            d = miniaudio.decode_file(mp3, output_format=miniaudio.SampleFormat.SIGNED16, nchannels=1)
            arr = np.frombuffer(d.samples, dtype="<i2").astype(np.float64)
            decoded_cache[k] = (d.sample_rate, arr)
        sr_raw, arr_raw = decoded_cache[k]
        if DSP.procesar_y_escribir(
            arr_raw, sr_raw, item["rate"], item["ch"], item["actual"],
            item["perfil"], item["rel"], item["lead_s"], item["tail_s"], item["estres"]
        ):
            ok += 1
        else:
            fail += 1
        if idx % 200 == 0:
            print(f"  ... procesados {idx}/{len(items)}", flush=True)

    shutil.rmtree(tmp, ignore_errors=True)
    print(f"Completado v3: OK={ok}, Fallos={fail}", flush=True)
    return 0 if fail == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
