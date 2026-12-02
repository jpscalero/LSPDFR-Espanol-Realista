# -*- coding: utf-8 -*-
"""Textos es-ES para los WAV de radio que seguian en ingles.

Cubre Dynamic Dispatch, Policing Redefined, AmbientAICallouts, ChillLS,
686 Callouts, SuperCallouts/Pyro, calles, senales de unidad y restos del
scanner base.  Las letras y los numeros se generan por regla.
"""
import re

NUM = {
    0: "cero", 1: "uno", 2: "dos", 3: "tres", 4: "cuatro", 5: "cinco",
    6: "seis", 7: "siete", 8: "ocho", 9: "nueve", 10: "diez",
    11: "once", 12: "doce", 13: "trece", 14: "catorce", 15: "quince",
    16: "dieciséis", 17: "diecisiete", 18: "dieciocho", 19: "diecinueve",
    20: "veinte", 21: "veintiuno", 22: "veintidós", 23: "veintitrés",
    24: "veinticuatro", 25: "veinticinco", 26: "veintiséis",
    27: "veintisiete", 28: "veintiocho", 29: "veintinueve",
    30: "treinta", 40: "cuarenta", 50: "cincuenta", 60: "sesenta",
    70: "setenta", 80: "ochenta", 90: "noventa", 100: "cien",
}


def num_es(n):
    n = int(n)
    if n in NUM:
        return NUM[n]
    if 30 < n < 100:
        d, u = divmod(n, 10)
        return NUM[d * 10] + (" y " + NUM[u] if u else "")
    if 100 < n < 200:
        return "ciento " + num_es(n - 100)
    if n == 200:
        return "doscientos"
    return str(n)


LETRAS = {
    "A": "a", "B": "be", "C": "ce", "D": "de", "E": "e", "F": "efe",
    "G": "ge", "H": "hache", "I": "i", "J": "jota", "K": "ka", "L": "ele",
    "M": "eme", "N": "ene", "O": "o", "P": "pe", "Q": "cu", "R": "erre",
    "S": "ese", "T": "te", "U": "u", "V": "uve", "W": "uve doble",
    "X": "equis", "Y": "ye", "Z": "zeta",
}

NATO = {
    "ALPHA": "alfa", "BRAVO": "bravo", "CHARLIE": "charlie", "DELTA": "delta",
    "ECHO": "eco", "FOXTROT": "foxtrot", "GOLF": "golf", "HOTEL": "hotel",
    "INDIA": "india", "JULIETT": "juliett", "KILO": "kilo", "LIMA": "lima",
    "MIKE": "maik", "NOVEMBER": "noviembre", "OSCAR": "oscar",
    "PAPA": "papa", "QUEBEC": "quebec", "ROMEO": "romeo", "SIERRA": "sierra",
    "TANGO": "tango", "UNIFORM": "uniforme", "VICTOR": "victor",
    "WHISKEY": "whiski", "XRAY": "equis rai", "YANKEE": "yanki", "ZULU": "zulu",
}

STD = {
    "ADAM": "Adam", "BOY": "Boy", "CHARLES": "Charles", "DAVID": "David",
    "EDWARD": "Edward", "FRANK": "Frank", "GEORGE": "George", "HENRY": "Henry",
    "IDA": "Ida", "JOHN": "John", "KING": "King", "LINCOLN": "Lincoln",
    "MARY": "Mary", "NORA": "Nora", "OCEAN": "Ocean", "PAUL": "Paul",
    "QUEEN": "Queen", "ROBERT": "Robert", "SAM": "Sam", "TOM": "Tom",
    "UNION": "Union", "VICTOR": "Victor", "WILLIAM": "William",
    "XRAY": "X-ray", "YOUNG": "Young", "ZEBRA": "Zebra",
}

# ------------------------------------------------------------- Dynamic Dispatch
DD_SALTAR = {"DD_START_BLIP", "DD_END_BLIP", "DD_BLIPS"}

DD = {
    "DD_ACCEPT": "aceptado, en camino",
    "DD_ACKNOWLEDGEMENT": "recibido, entendido",
    "DD_AIR_HELD": "apoyo aereo en espera",
    "DD_AIR_SUPPORT": "apoyo aereo, en camino",
    "DD_ANIMAL_CONTROL": "control de animales",
    "DD_AVAILABLE": "unidad disponible",
    "DD_BACKUP": "refuerzos en camino",
    "DD_BAD_SPIKES": "pinchos fallidos",
    "DD_BICYCLE": "bicicleta",
    "DD_BUSY": "ocupado",
    "DD_CALL_IDS": "identificadores de llamada",
    "DD_CAR": "coche",
    "DD_CITY": "ciudad",
    "DD_CLARIFICATION": "repita, por favor",
    "DD_CLEAR": "despejado",
    "DD_CLEARSCENE": "despejen la escena, cambio",
    "DD_CODEFOUR": "codigo cuatro",
    "DD_COMBO": "combinacion",
    "DD_CONSTRUCTION_VEHICLE": "vehiculo de construccion",
    "DD_COPY": "copiado, en camino",
    "DD_COPYPIT": "copiado, pit",
    "DD_COPY_STANDBY": "copiado, en espera",
    "DD_COPY_STANDINGBY": "copiado, de pie",
    "DD_CORONER": "forense en camino",
    "DD_COUNTY": "condado",
    "DD_DARK_SEDAN": "sedan oscuro",
    "DD_DARK_SPORTS_CAR": "deportivo oscuro",
    "DD_DARK_SUV": "todoterreno oscuro",
    "DD_DARK_TRUCK": "camion oscuro",
    "DD_DOING_GREAT": "todo bien",
    "DD_DRYROADS_HEAVY": "carreteras secas, trafico intenso",
    "DD_DRYROADS_LIGHT": "carreteras secas, trafico ligero",
    "DD_DRYROADS_MODERATE": "carreteras secas, trafico moderado",
    "DD_EASTBOUND": "direccion este",
    "DD_END_PATROL": "fin de patrulla",
    "DD_EXPIRED": "caducado",
    "DD_EXPIRED_INSURANCE": "seguro caducado",
    "DD_EXPIRED_LICENSE": "licencia caducada",
    "DD_FAILPIT": "pit fallido",
    "DD_FELONY_STOP": "parada de delito grave",
    "DD_FELONY_TRAFFIC": "trafico de delito grave",
    "DD_FLEEING_SUSPECT": "sospechoso huyendo",
    "DD_FLIP": "vuelco",
    "DD_FOOT_EASTBOUND": "a pie, direccion este",
    "DD_FOOT_NORTHBOUND": "a pie, direccion norte",
    "DD_FOOT_PURSUIT": "persecucion a pie",
    "DD_FOOT_SOUTHBOUND": "a pie, direccion sur",
    "DD_FOOT_WESTBOUND": "a pie, direccion oeste",
    "DD_FRSTAGED": "bomberos en espera",
    "DD_GOINGPIT": "iniciando pit",
    "DD_GOOD_SPIKES": "pinchos efectivos",
    "DD_GO_AHEAD": "adelante, cambio",
    "DD_GO_WHEN_READY": "adelante cuando estes listo",
    "DD_LARGE_TRUCK": "camion grande",
    "DD_LIGHT_SEDAN": "sedan claro",
    "DD_LIGHT_SPORTS_CAR": "deportivo claro",
    "DD_LIGHT_SUV": "todoterreno claro",
    "DD_LIGHT_TRUCK": "camion claro",
    "DD_LUNCH": "almuerzo",
    "DD_LUNCH_RESPONSE": "disfruta el almuerzo",
    "DD_MEDEVAC": "evacuacion medica en camino",
    "DD_MEDICSTAGED": "servicio medico en espera",
    "DD_MOTORCYCLE": "motocicleta",
    "DD_MUSCLE_CAR": "deportivo americano",
    "DD_NORTHBOUND": "direccion norte",
    "DD_NO_LICENSE": "sin licencia",
    "DD_NO_PROBLEM": "sin problema, cambio",
    "DD_OFFICER_GOFORTRAFFIC": "agente asignado a trafico",
    "DD_OFFICER_INJURED": "agente herido, solicito ambulancia",
    "DD_OFFICER_WELFARE": "bienestar del agente",
    "DD_ONFOOT": "a pie",
    "DD_ON_LOCATION": "en la escena",
    "DD_PAUSE": "en pausa",
    "DD_PICKUP": "recogida",
    "DD_PIT_NO": "pit no",
    "DD_PIT_YES": "pit sí",
    "DD_PLATE_CLEAR": "matricula limpia",
    "DD_PLATE_EXPIRED": "matricula caducada",
    "DD_PLATE_INSURANCE": "matricula con seguro",
    "DD_PLATE_STANDBY": "matricula en espera",
    "DD_PLATE_STANDBY_RETURN": "matricula en espera, respuesta",
    "DD_PLATE_STOLEN": "matricula robada",
    "DD_PLATE_SUSPENDED": "matricula suspendida",
    "DD_PLATE_WARRANT": "matricula con orden",
    "DD_PRISONER_TRANSPORT": "transporte de detenidos, en camino",
    "DD_PURSUE_CAUTION": "persecucion con precaucion",
    "DD_PURSUIT": "persecucion",
    "DD_PURSUIT_STATUS": "estado de la persecucion",
    "DD_RADAR": "radar",
    "DD_RADIO_CLEAR": "radio clara",
    "DD_RADIO_WEAK": "radio debil",
    "DD_ROADBLOCK": "bloqueo de carretera",
    "DD_SEDAN": "sedan",
    "DD_SHOTS_FIRED": "disparos",
    "DD_SOUTHBOUND": "direccion sur",
    "DD_SPIKES_SET": "pinchos colocados",
    "DD_SPORTS_CAR": "deportivo",
    "DD_STAGEEMS": "servicio medico en espera",
    "DD_STAGEEMS_CHECK": "confirmar servicio medico en espera",
    "DD_STAGEFR": "bomberos en espera, cambio",
    "DD_STAGEFR_CHECK": "confirmar bomberos en espera",
    "DD_START_PATROL": "inicio de patrulla",
    "DD_STOLEN_BACKUP": "refuerzos por vehiculo robado",
    "DD_SUPERVISOR": "supervisor",
    "DD_SUSPECT_CUSTODY": "sospechoso bajo custodia, cambio",
    "DD_SUSPECT_DOWN": "sospechoso abatido, solicito ambulancia",
    "DD_SUSPENDED": "suspendido",
    "DD_SUV": "todoterreno",
    "DD_TASER": "taser",
    "DD_TERMINATE_PURSUIT": "terminar persecucion",
    "DD_TOW": "grua en camino",
    "DD_TRAFFICSTOP": "parada de trafico",
    "DD_TRAFFIC_CONTROL": "control de trafico",
    "DD_TRAFFIC_STOP": "parada de trafico",
    "DD_TRANSPORT": "transporte en camino",
    "DD_TRUCK": "camion",
    "DD_UNKNOWN": "desconocido",
    "DD_VAN": "furgoneta",
    "DD_VINCHECK": "verificacion de VIN",
    "DD_VIN_CLEAR": "VIN limpio",
    "DD_VIN_EXPIRED": "VIN caducado",
    "DD_VIN_STOLEN": "VIN robado",
    "DD_VIN_SUSPENDED": "VIN suspendido",
    "DD_VIN_WARRANT": "VIN con orden",
    "DD_WARRANT": "orden",
    "DD_WARRANT_BACKUP": "refuerzos con orden",
    "DD_WEAPON_CHECK": "verificacion de armas",
    "DD_WESTBOUND": "direccion oeste",
    "DD_WETROADS_HEAVY": "carreteras mojadas, trafico intenso",
    "DD_WETROADS_LIGHT": "carreteras mojadas, trafico ligero",
    "DD_WETROADS_MODERATE": "carreteras mojadas, trafico moderado",
    "DD_WRECK": "accidente",
    "police_panic": "emergencia policial",
}

DD_TOKENS = {
    "AIR": "aereo", "SUPPORT": "apoyo", "HELD": "en espera", "BACKUP": "refuerzos",
    "COPY": "copiado", "CLEAR": "despejado", "STANDBY": "en espera",
    "SUSPECT": "sospechoso", "OFFICER": "agente", "TRAFFIC": "trafico",
    "STOP": "parada", "PURSUIT": "persecucion", "PLATE": "matricula",
    "STOLEN": "robado", "EXPIRED": "caducado", "SUSPENDED": "suspendido",
    "WARRANT": "orden", "INSURANCE": "seguro", "LICENSE": "licencia",
    "ROAD": "carretera", "BLOCK": "bloqueo", "SPIKES": "pinchos",
    "SET": "colocados", "GOOD": "buenos", "BAD": "fallidos",
    "EASTBOUND": "direccion este", "WESTBOUND": "direccion oeste",
    "NORTHBOUND": "direccion norte", "SOUTHBOUND": "direccion sur",
    "ON": "en", "LOCATION": "lugar", "FOOT": "a pie", "DOWN": "abatido",
    "CUSTODY": "bajo custodia", "INJURED": "herido", "WELFARE": "bienestar",
    "MEDEVAC": "evacuacion medica", "CORONER": "forense", "TOW": "grua",
    "PRISONER": "detenido", "TRANSPORT": "transporte", "SUPERVISOR": "supervisor",
    "WEAPON": "armas", "CHECK": "verificacion", "RADAR": "radar",
    "RADIO": "radio", "WEAK": "debil", "SHOTS": "disparos", "FIRED": "efectuados",
    "WRECK": "accidente", "FLIP": "vuelco", "UNKNOWN": "desconocido",
    "AVAILABLE": "disponible", "BUSY": "ocupado", "LUNCH": "almuerzo",
    "START": "inicio", "END": "fin", "PATROL": "patrulla", "ACCEPT": "aceptado",
    "ACKNOWLEDGEMENT": "recibido", "CLARIFICATION": "aclaracion",
    "COMBO": "combinacion", "PAUSE": "pausa", "PICKUP": "recogida",
}


def dd_texto(nombre):
    """nombre sin .wav; admite nombre completo o base."""
    if nombre in DD_SALTAR:
        return None
    if nombre in DD:
        return DD[nombre]
    # velocidades: DD_SPEED_50, DD_SPEED_100_OVER
    m = re.fullmatch(r"DD_SPEED_(\d+)(_OVER)?", nombre)
    if m:
        txt = "velocidad " + num_es(m.group(1))
        return txt + ", exceso de velocidad" if m.group(2) else txt
    base = re.sub(r"_\d+$", "", nombre)
    if base in DD_SALTAR:
        return None
    if base in DD:
        return DD[base]
    # letras: DD_FIRST_NATO_ALPHA, DD_MEDIAL_STD_ADAM...
    m = re.fullmatch(r"DD_(FIRST|MEDIAL|FINAL)_(NATO|STD)_([A-Z]+)", base)
    if m:
        _clase, alfabeto, clave = m.groups()
        return (NATO if alfabeto == "NATO" else STD).get(clave, clave.title())
    m = re.fullmatch(r"DD_(FIRST|MEDIAL|FINAL)_(NATO|STD)", base)
    if m:
        return {"FIRST": "primera letra", "MEDIAL": "letra media",
                "FINAL": "ultima letra"}[m.group(1)]
    # regla de emergencia: traducir token a token
    if base.startswith("DD_"):
        partes = [DD_TOKENS.get(p, p.lower()) for p in base[3:].split("_")]
        return " ".join(partes)
    return None

# --------------------------------------------------------- Policing Redefined
PR = {
    "PR_AllUnitsRespond": "todas las unidades respondan",
    "PR_AttentionAllUnits": "atencion a todas las unidades",
    "PR_CrimeStolenVehicle": "vehiculo robado",
    "PR_CrimeSuspiciousVehicle": "vehiculo sospechoso",
    "PR_CrimeTrafficViolation": "infraccion de trafico",
    "PR_CrimeWarrantIssued": "orden de detencion emitida",
    "PR_DispatchingAirUnit": "unidad aerea en camino",
    "PR_DispatchingSwat": "SWAT en camino",
    "PR_Is": "esta",
    "PR_LicensePlate": "matricula",
    "PR_ProceedWithCaution": "procedan con precaucion",
    "PR_RespondCodeThree": "respondan codigo tres, en camino",
    "PR_RespondCodeTwo": "respondan codigo dos, en camino",
    "PR_RespondingCodeOne": "respondiendo codigo uno, en camino",
    "PR_RespondingCodeThree": "respondiendo codigo tres, en camino",
    "PR_RespondingCodeTwo": "respondiendo codigo dos, en camino",
    "PR_SuspectHas": "el sospechoso tiene",
    "PR_SuspectIs": "el sospechoso esta",
    "PR_TenFour": "diez-cuatro",
    "PR_To": "a",
    "PR_TrafficControlClear": "control de trafico despejado",
    "PR_TrafficControlStop": "control de trafico, detener",
    "PR_Uh": "eh",
    "PR_UnitEMS": "unidad medica en camino",
    "PR_UnitFire": "unidad de bomberos en camino",
    "PR_UnitGeneric": "unidad",
    "PR_UnitPolice": "unidad policial",
    "PR_UnitPrisonerTransport": "transporte de detenidos",
    "PR_UnitTowtruck": "grua en camino",
    "PR_VehicleIs": "el vehiculo es",
}


def pr_texto(nombre):
    m = re.fullmatch(r"PR_[HL]_([A-Z])", nombre)
    if m:
        return LETRAS.get(m.group(1), m.group(1))
    m = re.fullmatch(r"PR_[HLM]_(\d)", nombre)
    if m:
        return num_es(m.group(1))
    base = re.sub(r"_\d+$", "", nombre)
    if base in PR:
        return PR[base]
    if base in ("PR_H", "PR_L"):
        return "letra"
    if base == "PR_M":
        return "numero"
    return None


# --------------------------------------------------------- AmbientAICallouts
AAIC = {
    "THE": "el", "IS": "esta", "FOR": "para", "TO": "a", "NO": "no",
    "CALL": "llamada", "CODE": "codigo",
    "CODE_4_ADAM": "codigo cuatro, Adam",
    "DISPATCH_TO_UNIT": "central a unidad",
    "EMERGENCY": "emergencia",
    "EMERGENCY_CALL": "llamada de emergencia",
    "REPORTS": "informa",
    "RESPOND_TO": "respondan a",
    "STANDBY": "en espera",
    "STANDBY_MW": "en espera",
    "LAST": "ultimo",
    "IN_UHM": "en",
    "WE_ARE_CODE": "estamos en codigo",
    "PROCEED_WITH_CAUTION": "procedan con precaucion",
    "REMAIN_IN_THE_AREA": "permanezcan en la zona",
    "OFFICER_DOWN": "agente caido",
    "OFFICER_REQUESTING_BACKUP": "agente solicita refuerzos",
    "CIV_ASSISTANCE": "asistencia civil",
    "MOTOR_VEHICLE_ACCIDENT": "accidente de vehiculo",
    "ARREST_WARRANT": "orden de detencion",
    "BrianWatts_Code8": "Brian Watts, codigo ocho",
    "_NO_SOUND_": None,
}

AAIC_UNITS = {
    "1L35": "unidad uno lima tres cinco",
    "2A4": "unidad dos Adam cuatro",
    "A04": "unidad Adam cero cuatro",
    "A06": "unidad Adam cero seis",
    "AIR1": "unidad aerea uno",
    "ANY01": "unidad cero uno",
    "ANY02": "unidad cero dos",
    "ANY03": "unidad cero tres",
    "C04": "unidad Charlie cero cuatro",
    "DC12": "unidad Delta Charlie uno dos",
    "O01": "unidad Ocean cero uno",
    "Q02": "unidad Queen cero dos",
    "V13": "unidad Victor uno tres",
}

AAIC_SUF = {
    "10-8": "diez ocho",
    "ACKNOWLAGED": "recibido, cambio",
    "CODE4": "codigo cuatro",
    "CODE6": "codigo seis",
    "ON_SCENE": "en la escena, cambio",
    "ON_SCENE_WITH_CALLING_DISPATCH": "en la escena, llamando a central",
    "REQUEST_BACKUP": "solicito refuerzos, cambio",
    "REQUEST_LOCATION": "solicito ubicacion",
    "RESPONDING_CODE2": "respondiendo codigo dos, en camino",
    "RESPONDING_CODE3": "respondiendo codigo tres, en camino",
    "RESPONDING_DISPATCH": "respondiendo a central",
    "TO_DISPATCH": "a central, cambio",
    "TRAFFIC_STOP": "parada de trafico",
    "APPROACHING_DISPATCH": "aproximandose a central",
    "REACT": "reaccionando",
}


def aaic_texto(nombre):
    base = re.sub(r"_\d+$", "", nombre)
    if base in AAIC:
        return AAIC[base]
    if base == "_NO_SOUND_":
        return None
    for unidad in sorted(AAIC_UNITS, key=len, reverse=True):
        pref = "UNIT_" + unidad
        if base == pref:
            return AAIC_UNITS[unidad]
        if base.startswith(pref + "_"):
            suf = base[len(pref) + 1:]
            return AAIC_UNITS[unidad] + ", " + AAIC_SUF.get(suf, suf.lower().replace("_", " "))
    return None


# ------------------------------------------------------- ChillLS Callouts
CHILL = {
    "911_Emergency": "emergencia, nueve uno uno",
    "ATMRobbery": "robo de cajero automatico",
    "Ammo": "municiones",
    "AnimalTraffic": "animal en la via",
    "ArmedDispute": "disputa armada",
    "Bank": "banco",
    "BrokenVehicle": "vehiculo averiado",
    "BusStuck": "autobus atascado",
    "CitizensArrest": "detencion ciudadana",
    "CourthouseSecurity": "seguridad del juzgado",
    "CustomerRefusing": "cliente que se niega",
    "DaddyCop": "policia paternal",
    "DeadBodyFound": "cuerpo sin vida encontrado",
    "DetectiveAssistance": "asistencia a detective",
    "FoundFirearm": "arma de fuego encontrada",
    "HitandRun": "atropello y fuga",
    "HumanTrafficking": "trata de personas",
    "IllegalDumping": "vertido ilegal",
    "InformantPanicAlarm": "alarma de panico del informante",
    "LaneClosure": "cierre de carril",
    "MansionRobbery": "robo en mansion",
    "NeighborHarassment": "acoso vecinal",
    "ParkingAccident": "accidente de estacionamiento",
    "ParkingDispute": "disputa de estacionamiento",
    "PursuitStandoff": "persecucion y enfrentamiento",
    "RoadRepair": "reparacion de carretera",
    "RoadwayHazard": "peligro en la calzada",
    "ScreamingReported": "gritos reportados",
    "SearchWarrant_Chill": "orden de registro",
    "SecurityAlert": "alerta de seguridad",
    "Sergeant": "sargento",
    "Shoplifting": "hurto en tienda",
    "SilentAlarm": "alarma silenciosa",
    "SpeedTrap": "control de velocidad",
    "SuspectedStalking": "presunto acoso",
    "SuspiciousNoise": "ruido sospechoso",
    "SuspiciousParkingGarage": "garaje de estacionamiento sospechoso",
    "SuspiciousPerson": "persona sospechosa",
    "SuspiciousVehicle": "vehiculo sospechoso",
    "Taxi": "taxi",
    "TaxiDispute": "disputa de taxi",
    "TrafficAccident": "accidente de trafico",
    "TrafficStop_Backup_Call": "parada de trafico, solicitud de refuerzos",
    "Trespassing": "allanamiento",
    "TruckRollover": "vuelco de camion",
    "UnauthorizedParking": "estacionamiento no autorizado",
    "Urinating": "orinar en publico",
    "VehicleBlocking": "vehiculo bloqueando",
    "VehicleDrivingWithoutLights": "vehiculo sin luces",
    "VehicleStoppedOnShoulder": "vehiculo detenido en el arcen",
    "WantedFugitive": "fugitivo buscado",
    "WelfareCheck": "control de bienestar",
    "Worker": "trabajador",
    "bye": "cambio",
    "deadbody": "cuerpo sin vida",
    "delivery": "entrega",
    "disturbance": "disturbio",
    "drinking": "consumo de alcohol",
    "driveway": "entrada de vehiculos",
    "false": "falso",
    "fire": "incendio",
    "garbage": "basura",
    "grafitti": "grafiti",
    "grafitti ": "grafiti",
    "helicopter": "helicoptero",
    "hunter": "cazador",
    "laser": "laser",
    "noroadassistance": "sin asistencia en carretera",
    "parkbank": "banco del parque",
    "recklessdriver": "conductor temerario",
    "roadassistance": "asistencia en carretera",
    "supervisor": "supervisor",
    "threads": "amenazas",
    "towtruck_dispute": "disputa de grua",
    "trafficcontrol": "control de trafico",
    "transit": "transporte publico",
    "true": "verdadero",
    "what_vehicle": "¿qué vehículo?",
}


def chill_texto(relposix, nombre):
    if nombre in CHILL:
        return CHILL[nombre]
    if re.fullmatch(r"[1-8]", nombre):
        return "vehiculo " + num_es(nombre)
    return None


# ------------------------------------------------------------ 686 Callouts
S686 = {
    "686_3_SUSPECTS": "tres sospechosos",
    "686_4_SUSPECTS": "cuatro sospechosos",
    "686_AGITATED": "agitado",
    "686_ALL_UNITS_PROVIDE_BACKUP": "todas las unidades, proporcionen refuerzos",
    "686_ARMED_SMALL_GUNS": "armados con armas cortas",
    "686_A_GANG": "una banda",
    "686_CIVILIAN_DEAD": "civil muerto",
    "686_CRIME_ATTACK_ON_A_VEHICLE": "ataque a un vehiculo",
    "686_CRIME_BURGLARY": "robo con allanamiento",
    "686_CRIME_CAR_ON_FIRE": "coche en llamas",
    "686_CRIME_CIVILIAN_NEEDING_ASSISTANCE": "civil necesita asistencia",
    "686_CRIME_CIVIL_DISTURBANCE": "disturbio civil",
    "686_CRIME_CRIMINAL_ACTIVITY": "actividad criminal",
    "686_CRIME_DOMESTIC_DISTURBANCE": "disturbio domestico",
    "686_CRIME_DRIVEBY_SHOOTING": "tiroteo desde vehiculo",
    "686_CRIME_OFFICER_DOWN": "agente caido, solicito ambulancia",
    "686_CRIME_OFFICER_IN_DANGER": "agente en peligro, solicito refuerzos",
    "686_CRIME_OFFICER_IN_NEED_OF_ASSISTANCE": "agente necesita asistencia, urgente",
    "686_CRIME_POLICE_CONVOY_UNDER_ATTACK": "convoy policial bajo ataque",
    "686_CRIME_POSSIBLE_HOSTAGE_SITUATION": "posible toma de rehenes",
    "686_CRIME_ROAD_BLOCKADE": "bloqueo de carretera",
    "686_CRIME_SOLICITATION": "solicitacion",
    "686_CRIME_SOS_CALL": "llamada de socorro",
    "686_CRIME_SUSPICIOUS_ACTIVITY": "actividad sospechosa",
    "686_CRIME_SUSPICIOUS_VEHICLE": "vehiculo sospechoso",
    "686_CRIME_TERRORIST_ACTIVITY": "actividad terrorista",
    "686_CRIME_THEFT": "robo",
    "686_CRIME_UNCONSCIOUS_CIVILIAN": "civil inconsciente",
    "686_CRIME_VICIOUS_ANIMAL": "animal peligroso",
    "686_DEADLY_FORCE_PERMITTED": "fuerza letal autorizada",
    "686_HELI_APPROACHING_DISPATCH": "helicoptero aproximandose",
    "686_IMMEDIATE_ASSISTANCE_REQUIRED": "se requiere asistencia inmediata",
    "686_INVESTIGATE_CODE": "investigar codigo",
    "686_OFFICERS_REQUESTING_ESCORT": "agentes solicitan escolta, cambio",
    "686_OFFICERS_TRANSPORTING_SUSPECT_UNDER_ATTACK": "agentes que transportan sospechoso bajo ataque, solicito refuerzos",
    "686_OPERATING_MAVERICK_HELICOPTER": "operando helicoptero Maverick",
    "686_REQUESTING_AIR_SUPPORT": "solicitando apoyo aereo, cambio",
    "686_SUSPECTS_HEAVILY_ARMED": "sospechosos fuertemente armados",
    "686_SUSPECT_ARRIVED": "sospechoso llego",
    "686_SUSPECT_ENROUTE_CENTRAL_LS": "sospechoso en camino a central de Los Santos",
    "686_SUSPECT_IN_CUSTODY": "sospechoso bajo custodia, cambio",
    "686_SUSPECT_IN_CUSTODY_AT_STATION": "sospechoso bajo custodia en la comisaria, cambio",
    "686_SUSPECT_IS_10": "sospechoso es diez",
    "686_TRANSPORT_UNDER_ATTACK": "transporte bajo ataque, solicito refuerzos",
}

PYRO = {
    "PYRO_ALIEN": "alienigena",
    "PYRO_AMBULANCE_ESCORT": "escolta de ambulancia",
    "PYRO_ANGRY_ANIMAL": "animal furioso",
    "PYRO_BLOCKING_TRAFFIC": "bloqueando el trafico",
    "PYRO_CAR_ACCIDENT": "accidente de coche",
    "PYRO_CAR_FIRE": "coche en llamas",
    "PYRO_DEAD_BODY": "cuerpo sin vida",
    "PYRO_DROPPED_CALL": "llamada interrumpida",
    "PYRO_FIGHT": "pelea",
    "PYRO_GANG_RAID": "redada de banda",
    "PYRO_HIT_AND_RUN": "atropello y fuga",
    "PYRO_HOT_PURSUIT": "persecucion activa",
    "PYRO_ILLEGAL_PARKING": "estacionamiento ilegal",
    "PYRO_IMPERSONATOR": "impostor",
    "PYRO_INDECENT_EXPOSURE": "exhibicionismo",
    "PYRO_INJURED_COP": "agente herido",
    "PYRO_KIDNAPPING": "secuestro",
    "PYRO_KNIFE_ATTACK": "ataque con cuchillo",
    "PYRO_MANHUNT": "caceria humana",
    "PYRO_OFFICER_SHOOTOUT": "tiroteo con agentes",
    "PYRO_OPEN_CARRY": "portacion de armas",
    "PYRO_PRISONTRANS_ESCAPE": "fuga de transporte penitenciario",
    "PYRO_PRISON_BREAK": "fuga de prision",
    "PYRO_ROBBERY": "robo",
    "PYRO_STOLEN_PDCAR": "coche policial robado",
    "PYRO_STOLEN_VEHICLE": "vehiculo robado",
    "PYRO_SUS_VEHICLE": "vehiculo sospechoso",
    "PYRO_TRESPASSING": "allanamiento",
    "PYRO_VANDALIZING": "vandalismo",
}


# ------------------------------------------------------------------- calles
SUFIJOS = [
    ("APPROACH ROAD", "camino de acceso a"),
    ("BOULEVARD", "bulevar"), ("BLVD", "bulevar"),
    ("AVENUE", "avenida"), ("AVE", "avenida"),
    ("PARKWAY", "paseo"), ("PKWY", "paseo"),
    ("FREEWAY", "autopista"), ("FWY", "autopista"),
    ("HIGHWAY", "carretera"), ("HWY", "carretera"),
    ("STREET", "calle"), ("ST", "calle"),
    ("DRIVE", "calle"), ("DR", "calle"),
    ("ROAD", "carretera"), ("RD", "carretera"),
    ("PLACE", "plaza"), ("PL", "plaza"),
    ("COURT", "calle"), ("CT", "calle"),
    ("LANE", "callejon"), ("LN", "callejon"),
    ("TERRACE", "terraza"), ("TER", "terraza"),
    ("CIRCLE", "circulo"), ("CIR", "circulo"),
    ("TRAIL", "sendero"), ("TRL", "sendero"),
    ("SQUARE", "plaza"), ("SQ", "plaza"),
    ("LOOP", "circuito"), ("PASS", "paso"),
    ("PATH", "sendero"), ("ALLEY", "callejon"),
    ("BRIDGE", "puente"), ("TUNNEL", "tunel"),
    ("WAY", "camino"),
]


def street_texto(base):
    if not base.startswith("STREET_"):
        return None
    s = base[len("STREET_"):].replace("_", " ").strip()
    if s.startswith("ROUTE "):
        return "ruta " + s[len("ROUTE "):]
    for suf, pre in SUFIJOS:
        if s.endswith(" " + suf):
            nombre = s[: -(len(suf) + 1)].title().replace("'S", "'s")
            return pre + " " + nombre
    return s.title().replace("'S", "'s")


# ------------------------------------------------------- senales de unidad
UNIT_NAMES = {
    "ADAM": "Adam", "AIR": "Aire", "BOY": "Boy", "CHARLES": "Charles",
    "DAVID": "David", "EDWARD": "Edward", "FRANK": "Frank",
    "GEORGE": "George", "HENRY": "Henry", "IDA": "Ida", "JOHN": "John",
    "KING": "King", "LINCOLN": "Lincoln", "MARY": "Mary", "NORA": "Nora",
    "OCEAN": "Ocean", "PAUL": "Paul", "QUEEN": "Queen", "ROBERT": "Robert",
    "SAM": "Sam", "TOM": "Tom", "UNION": "Union", "VICTOR": "Victor",
    "WILLIAM": "William", "XRAY": "X-ray", "YOUNG": "Young", "ZEBRA": "Zebra",
}


def unit_texto(nombre, base):
    m = re.fullmatch(r"BEAT_(\d+)", nombre)
    if m:
        return "zona " + num_es(m.group(1))
    m = re.fullmatch(r"DIV_(\d+)", nombre)
    if m:
        return "division " + num_es(m.group(1))
    if base == "HUNDRED":
        return "cien"
    if base == "OH":
        return "oh"
    return UNIT_NAMES.get(base)


# ------------------------------------------------------- restos del scanner
BASE = {
    "ASSISTANCE_REQUIRED": "se requiere asistencia",
    "REPORT_RESPONSE_COPY": "copiado",
    "REMAIN_IN_THE_AREA": "permanezcan en la zona",
    "ALL_UNITS_ATTEMPT_TO_REAQUIRE": "todas las unidades intenten localizarlo de nuevo",
    "ALL_UNITS_ATTEMPT_TO_REACQUIRE": "todas las unidades intenten localizarlo de nuevo",
    "ON_FOOT": "a pie",
    "SUSPECT_LAST_SEEN": "el sospechoso fue visto por ultima vez",
    "SUSPECT_ARRESTED": "sospechoso arrestado",
    "SUSPECT_IN_CUSTODY": "sospechoso bajo custodia",
    "SUSPECT_APPREHENDED": "sospechoso detenido",
    "DIRECTION_BOUND_EAST": "direccion este",
    "DIRECTION_BOUND_NORTH": "direccion norte",
    "DIRECTION_BOUND_SOUTH": "direccion sur",
    "DIRECTION_BOUND_WEST": "direccion oeste",
    "DIRECTION_HEADING_EAST": "dirigiendose al este",
    "DIRECTION_HEADING_NORTH": "dirigiendose al norte",
    "DIRECTION_HEADING_SOUTH": "dirigiendose al sur",
    "DIRECTION_HEADING_WEST": "dirigiendose al oeste",
    "ATTENTION_ALL_UNITS": "atencion a todas las unidades",
    "ATTENTION_ALL_SWAT_UNITS": "atencion a todas las unidades SWAT",
    "DISPATCH_SWAT_UNITS_FROM": "unidades SWAT de",
    "VEHICLE_CATEGORY_BICYCLE": "bicicleta",
    "VEHICLE_CATEGORY_HATCHBACK": "compacto",
    "VEHICLE_CATEGORY_MOTORCYCLE": "motocicleta",
    "VEHICLE_CATEGORY_MUSCLE_CAR": "deportivo americano",
    "VEHICLE_CATEGORY_OFF_ROAD_VEHICLE": "todoterreno",
    "VEHICLE_CATEGORY_POLICE_CAR": "coche policial",
    "VEHICLE_CATEGORY_SEDAN": "sedan",
    "VEHICLE_CATEGORY_SPORTS_CAR": "deportivo",
    "VEHICLE_CATEGORY_TRUCK": "camion",
    "VEHICLE_CATEGORY_UTILITY_VEHICLE": "vehiculo utilitario",
    "VEHICLE_CATEGORY_VAN": "furgoneta",
    "CRIME_THREATEN_OFFICER_WITH_FIREARM": "amenaza a un agente con arma de fuego",
    "COLOR_BLACK": "negro",
    "COLOR_WHITE": "blanco",
}

# Acentos para que el TTS es-ES pronuncie con la sílaba tónica correcta.
ACENTOS = {
    "aereo": "aéreo", "aerea": "aérea", "codigo": "código", "trafico": "tráfico",
    "vehiculo": "vehículo", "vehiculos": "vehículos", "matricula": "matrícula",
    "persecucion": "persecución", "direccion": "dirección", "helicoptero": "helicóptero",
    "medico": "médico", "medica": "médica", "evacuacion": "evacuación",
    "verificacion": "verificación", "combinacion": "combinación",
    "construccion": "construcción", "solicitacion": "solicitación",
    "detencion": "detención", "infraccion": "infracción", "atencion": "atención",
    "precaucion": "precaución", "ubicacion": "ubicación", "aproximandose": "aproximándose",
    "division": "división", "callejon": "callejón", "circulo": "círculo",
    "tunel": "túnel", "autobus": "autobús", "automatico": "automático",
    "panico": "pánico", "mansion": "mansión", "reparacion": "reparación",
    "comisaria": "comisaría", "caceria": "cacería", "prision": "prisión",
    "portacion": "portación", "alienigena": "alienígena", "numero": "número",
    "ultima": "última", "ultimo": "último", "esta": "está", "estes": "estés",
    "si": "sí", "policia": "policía", "policial": "policial", "via": "vía",
    "area": "área", "caido": "caído", "caida": "caída", "publico": "público",
    "publica": "pública", "transito": "tránsito", "vehicular": "vehicular",
    "senal": "señal", "senales": "señales", "senalizacion": "señalización",
    "grua": "grúa", "taser": "táser", "laser": "láser", "adios": "adiós",
    "metros": "metros", "kilometros": "kilómetros", "numeros": "números",
    "codigos": "códigos", "sospechosos": "sospechosos", "herido": "herido",
    "ileso": "ileso", "ilesos": "ilesos", "rapido": "rápido", "rapida": "rápida",
    "unico": "único", "unica": "única", "tipico": "típico", "tipica": "típica",
    "logico": "lógico", "logica": "lógica", "musica": "música", "medicos": "médicos",
    "tecnicos": "técnicos", "tecnico": "técnico", "tecnica": "técnica",
    "electronico": "electrónico", "electronica": "electrónica",
    "mecanico": "mecánico", "mecanica": "mecánica", "quimico": "químico",
    "quimica": "química", "fisico": "físico", "fisica": "física",
    "grafico": "gráfico", "grafica": "gráfica", "fotografia": "fotografía",
    "fotografo": "fotógrafo", "camara": "cámara", "video": "vídeo",
    "telefono": "teléfono", "telefonico": "telefónico", "radio": "radio",
    "numerico": "numérico", "numerica": "numérica", "alfabetico": "alfabético",
    "alfabetica": "alfabética", "tonica": "tónica", "tonico": "tónico",
    "sindrome": "síndrome", "sintoma": "síntoma", "sintomas": "síntomas",
    "diagnostico": "diagnóstico", "analisis": "análisis", "practica": "práctica",
    "practico": "práctico", "critico": "crítico", "critica": "crítica",
    "basico": "básico", "basica": "básica", "publicamente": "públicamente",
    "rapidamente": "rápidamente", "facilmente": "fácilmente",
    "dificilmente": "difícilmente", "unica": "única", "unicamente": "únicamente",
    "sera": "será", "seran": "serán", "estara": "estará", "estaran": "estarán",
    "tendra": "tendrá", "tendran": "tendrán", "podra": "podrá", "podran": "podrán",
    "debera": "deberá", "deberan": "deberán", "hara": "hará", "haran": "harán",
    "va": "va", "van": "van", "dara": "dará", "daran": "darán",
    "informacion": "información", "situacion": "situación", "posicion": "posición",
    "investigacion": "investigación", "colaboracion": "colaboración",
    "comunicacion": "comunicación", "confirmacion": "confirmación",
    "autorizacion": "autorización", "identificacion": "identificación",
    "descripcion": "descripción", "instruccion": "instrucción",
    "instrucciones": "instrucciones", "operacion": "operación",
    "operaciones": "operaciones", "intervencion": "intervención",
    "detenciones": "detenciones", "infracciones": "infracciones",
    "sancion": "sanción", "sanciones": "sanciones", "revision": "revisión",
    "inspeccion": "inspección", "proteccion": "protección",
    "servicio": "servicio", "servicios": "servicios", "emergencia": "emergencia",
    "emergencias": "emergencias", "urgencia": "urgencia", "urgencias": "urgencias",
    "senora": "señora", "senor": "señor", "nino": "niño", "nina": "niña",
}


def acentuar(texto):
    if not texto:
        return texto
    out = []
    for w in texto.split(" "):
        pre = ""
        post = ""
        while w and not w[0].isalnum():
            pre += w[0]
            w = w[1:]
        while w and not w[-1].isalnum():
            post = w[-1] + post
            w = w[:-1]
        clave = w.lower()
        if clave in ACENTOS:
            bien = ACENTOS[clave]
            if w.isupper():
                bien = bien.upper()
            elif w[:1].isupper():
                bien = bien[:1].upper() + bien[1:]
            w = bien
        out.append(pre + w + post)
    return " ".join(out)


def texto_para(relposix, nombre, base):
    top = relposix.split("/")[0]
    if top == "Dynamic Dispatch":
        return acentuar(dd_texto(nombre))
    if top == "PolicingRedefinedAudio":
        return acentuar(pr_texto(nombre))
    if top == "AAIC":
        return acentuar(aaic_texto(nombre))
    if top == "ChillLSCalloutsAudio":
        return acentuar(chill_texto(relposix, nombre))
    if top == "686Callouts Audio":
        return acentuar(S686.get(base))
    if top == "PyroPlugins":
        return acentuar(PYRO.get(base))
    if top == "STREETS":
        return acentuar(street_texto(base))
    if top == "UNIT_SIGNS":
        return acentuar(unit_texto(nombre, base))
    if top == "CAR_MODEL":
        return acentuar(car_texto(base))
    # restos del scanner base: primero el diccionario historico
    try:
        from doblar_scanner_es import texto_para as scanner_texto
        t = scanner_texto(base)
        if t:
            return acentuar(t)
    except Exception:
        pass
    return acentuar(BASE.get(base))

# ------------------------------------------------------------- modelos de coche
CAR_ESP = {
    "AMBULANCE": "ambulancia",
    "BARRACKS": "camion militar",
    "BULLDOZER": "bulldozer",
    "BUS": "autobus",
    "CARGO_PLANE": "avion de carga",
    "CEMENT_MIXER": "hormigonera",
    "COACH": "autocar",
    "DOCK_TUG": "remolcador de puerto",
    "DUMPER": "volquete",
    "FIRETRUCK": "camion de bomberos",
    "FLATBED": "camion plataforma",
    "FORKLIFT": "carretilla elevadora",
    "FREIGHT": "tren de mercancias",
    "HANDLER": "manipulador",
    "HEARSE": "coche funebre",
    "LIFEGUARD_GRANGER": "Granger de socorrismo",
    "METROTRAIN": "tren del metro",
    "MIXER": "hormigonera",
    "MOWER": "cortacesped",
    "PACKER": "camion portavehiculos",
    "POLICE_CAR": "coche policial",
    "POLICE_FUGITIVE": "fugitivo policial",
    "POLICE_MAVERICK": "Maverick policial",
    "POLICE_TRANSPORT": "transporte policial",
    "RHINO": "tanque Rhino",
    "RIDE_ON_MOWER": "cortacesped",
    "RUBBLE": "escombros",
    "SCRAP": "chatarrero",
    "STRETCH": "limusina",
    "TACO_VAN": "furgoneta Taco",
    "TIPPER": "volquete",
    "TOUR_BUS": "autobus turistico",
    "TOWTRUCK": "grua",
    "TRACTOR": "tractor",
    "TRASH": "camion de basura",
    "TUG_BOAT": "barco remolcador",
    "UTILITY_TRUCK": "camion utilitario",
}

CAR_FIX = {
    "Bmx": "BMX", "Bf Injection": "BF Inyección", "Bjxl": "BJXL",
    "Fq2": "FQ2", "Sxr": "SXR", "Tr3": "TR3", "Xl": "XL",
    "Pcj 600": "PCJ 600", "Jb 700": "JB 700", "F 620": "F 620",
    "Ztype": "Z Type", "Rc Bandito": "RC Bandito", "Cog 55": "Cog 55",
    "Nine F": "Nine F", "Double T": "Double T", "Hot Knife": "Hot Knife",
    "Rapid Gt": "Rapid GT", "Bullet Gt": "Bullet GT",
    "Stinger Gt": "Stinger GT", "Super Diamond": "Super Diamond",
    "Bati": "Bati", "Airtug": "Airtug", "Cargobob": "Cargobob",
}


def car_texto(base):
    if base in HASH_MAP:
        return HASH_MAP[base]
    if re.fullmatch(r"0x[0-9A-Fa-f]+", base):
        return None
    if base in CAR_ESP:
        return CAR_ESP[base]
    s = base.replace("_", " ").title()
    return CAR_FIX.get(s, s)

# Hashes de CAR_MODEL que no son joaat de la lista oficial. Los tres primeros
# están confirmados con joaat("model_<modelo>_01"); el resto, por el audio.
HASH_MAP = {
    "0x00F1C772": "Habanero",
    "0x0A040051": "Monroe",
    "0x19605066": "Sabre Turbo",
    "0x0022E61C": "Vacca",
    "0x01A34F3C": "Valkyrie",
    "0x02DEE01C": "Sabre Turbo Custom",
    "0x04A8B8D8": "Schwarzer",
    "0x0530481E": "Futo",
    "0x065EFFE4": "Cognoscenti Cabrio",
    "0x071B9975": "Mule",
    "0x07F22777": "Eudora",
    "0x07F4BF21": "Cargo Plane",
    "0x0CBF172E": "Squaddie",
    "0x0D2D849F": "ASP",
    "0x0D5AB8CA": "Cognoscenti Cabrio",
    "0x103EFC8A": "Vortex",
    "0x10669BD6": "Calico",
    "0x13187F4D": "Cognoscenti Cabrio",
    "0x134427FD": "Valkyrie",
    "0x15459108": "Bati",
    "0x16DA499A": "Gresley",
    "0x18E71631": "Issi",
    "0x1A9DDC82": "Serrano",
    "0x1B11C93F": "Buccaneer",
    "0x1BA79845": "Fusilade",
    "0x1CB7C601": "Akuma",
    "0x1D457D44": "Microlight",
    "0x1E3E998F": "Rogue",
    "0x1FCD4216": "Adder",
}
