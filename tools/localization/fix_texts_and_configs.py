# -*- coding: utf-8 -*-
"""Paso 2A: Corrige INIs, XMLs de config, LSPDFRPartners (Gemini TTS + sin duplicados)
y XMLs cortos de PolicingRedefined / UltimateBackup / GrammarPolice / DynamicDispatch.
Siempre guarda copia .before-es si no existe y valida XML con ElementTree.
"""
import configparser
import os
import re
import shutil
import sys
import xml.etree.ElementTree as ET

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
LSPDFR = os.path.join(GTA, "plugins", "LSPDFR")


def backup_once(path):
    for suffix in (".before-es", ".before-es2"):
        bk = path + suffix
        if os.path.exists(bk):
            return bk
    bk = path + ".before-es"
    shutil.copy2(path, bk)
    return bk


def read_text_preserve_bom(path):
    with open(path, "rb") as fh:
        raw = fh.read()
    has_bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig" if has_bom else "utf-8", errors="replace")
    return text, has_bom


def write_text_preserve_bom(path, text, has_bom, is_xml=False):
    if is_xml:
        ET.fromstring(text.encode("utf-8"))
    with open(path, "wb") as fh:
        if has_bom:
            fh.write(b"\xef\xbb\xbf")
        fh.write(text.encode("utf-8"))


def replace_ini_values(path, key_updates, word_subs, dry_run=False):
    backup_once(path)
    text, bom = read_text_preserve_bom(path)
    lines = text.splitlines(keepends=True)
    new_lines = []
    changed = 0
    for line in lines:
        stripped = line.strip()
        if not stripped or stripped.startswith("//") or stripped.startswith(";") or stripped.startswith("#") or stripped.startswith("[") or "=" not in stripped:
            new_lines.append(line)
            continue
        eol = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
        body = line[:-len(eol)] if eol else line
        k, v = body.split("=", 1)
        k_clean = k.strip()
        new_v = key_updates.get(k_clean, v)
        if k_clean not in key_updates:
            for pat, rep in word_subs:
                new_v = re.sub(pat, rep, new_v)
        if new_v != v:
            changed += 1
        new_lines.append(f"{k}={new_v}{eol}")
    out = "".join(new_lines)
    if not dry_run and changed:
        write_text_preserve_bom(path, out, bom)
    print(f"[INI] {os.path.relpath(path, LSPDFR)}: {changed} líneas actualizadas")


def fix_localizations(dry_run=False):
    # 1. StopThePed\Localization.ini
    stp_ini = os.path.join(LSPDFR, "StopThePed", "Localization.ini")
    stp_keys = {
        "PedActionMenu": "MENÚ DE ACCIÓN",
        "AskIdCard": "Identificación",
        "AskDriverLicense": "Licencia de Conducir",
        "ReleaseGrab": "Soltar al Sospechoso",
        "BreathalyzerTest": "Prueba de Alcoholemia",
        "DrugSwabTest": "Prueba de Drogas",
        "IssueTicket": "Emitir Multa desde CompuLite",
        "DisplayIdNoDriverLicense": "El sospechoso ~r~no tiene~s~ ~y~licencia de conducir~s~",
        "DisplayIdDriverRefused": "El conductor ~r~se negó~s~ a mostrar su ~y~licencia de conducir~s~",
        "StateIssuedGunPermit": "LICENCIA DE ARMAS EMITIDA POR EL ESTADO",
        "StateDriverLicense": "LICENCIA DE CONDUCIR EMITIDA POR EL ESTADO",
        "HasGunPermit": "Tiene Licencia de Armas:",
    }
    stp_subs = [
        (r"\bpedrestres\b", "peatones"),
        (r"\bSosspechoso\b", "Sospechoso"),
        (r"\bDNI\b", "Identificación"),
        (r"\bPermiso de Conducir\b", "Licencia de Conducir"),
        (r"\bpermiso de conducir\b", "licencia de conducir"),
    ]
    replace_ini_values(stp_ini, stp_keys, stp_subs, dry_run)

    # 2. UltimateBackup\Localization.ini
    ub_ini = os.path.join(LSPDFR, "UltimateBackup", "Localization.ini")
    ub_keys = {
        "BackupType": "Tipo de Refuerzos",
        "SpawnUltimateBackupCop": "Solicitar Policía UB",
        "SpawnUltimateBackupCopDesc": "~c~Despliega un compañero según la configuración de uniforme y zona de Ultimate Backup~s~",
        "SpawnWithPlayerOutfit": "Desplegar Compañero con mi uniforme",
        "SpawnWithPlayerOutfitDesc": "~c~Despliega un compañero con el mismo uniforme que llevas puesto~s~",
        "RecruitNearestPed": "Reclutar al peatón más cercano",
        "RecruitNearestPedDesc": "~c~Recluta al peatón más cercano (incluidos civiles) como compañero~s~",
        "SpawnK9": "Desplegar Compañero K9",
        "SpawnK9Desc": "~c~Despliega una unidad canina K9~s~",
        "DespawnK9": "Retirar Compañero K9",
        "PartnerSpawnOnFoot": "Debes estar ~y~a pie~s~ para desplegar un ~b~compañero~s~",
        "PartnerSpawnFailed": "~y~No se puede~s~ desplegar un nuevo ~b~compañero~s~ en esta ubicación",
        "HoldToSpawn": "Mantén ~y~Retroceso~s~ para desplegar inmediatamente ~b~{0}~s~",
    }
    ub_subs = [
        (r"\bUnidades de Respaldo\b", "Unidades de Refuerzo"),
        (r"\bunidades de respaldo\b", "unidades de refuerzo"),
        (r"\bUnidad de Respaldo\b", "Unidad de Refuerzos"),
        (r"\bUnidad de respaldo\b", "Unidad de refuerzos"),
        (r"\bunidad de respaldo\b", "unidad de refuerzos"),
        (r"\bRespaldo de\b", "Refuerzos de"),
        (r"\brespaldo policial\b", "refuerzos policiales"),
        (r"\bposición de respaldo\b", "posición de cobertura"),
        (r"\brespaldo\b", "refuerzos"),
        (r"\bRespaldo\b", "Refuerzos"),
        (r"\bDespacho\b", "Central"),
        (r"\bnúmero de placa\b", "matrícula"),
        (r"\bpedrestres\b", "peatones"),
    ]
    replace_ini_values(ub_ini, ub_keys, ub_subs, dry_run)

    # 3. CompuLite\Localization.ini
    cl_ini = os.path.join(LSPDFR, "CompuLite", "Localization.ini")
    cl_keys = {
        "CharacterSet": "spanish",
        "DriverLicenseStatus": "~y~Estado de la licencia de conducir:~s~ {0}",
        "LicenseNone": "~r~Sin licencia",
        "HasGunPermit": "~y~Tiene licencia de armas:~s~ {0}",
        "GunPermit": "~y~Licencia de armas:~s~ {0}",
        "LicenseRevoked": "Licencia revocada",
        "LicenseSuspendedFor": "Licencia suspendida durante",
        "NotificationCitation": "Usa el ~g~menú de Stop The Ped~s~ o pulsa ~b~{0}~s~ para entregar ~y~{1} multa{5}~s~ a ~r~{2}~s~ por un importe total de ~o~{3}{4}~s~",
    }
    replace_ini_values(cl_ini, cl_keys, [], dry_run)

    # 4. PolicingRedefined\Settings\LocalizationSettings.ini
    pr_ini = os.path.join(LSPDFR, "PolicingRedefined", "Settings", "LocalizationSettings.ini")
    pr_keys = {
        "BackupPrisonerTransportFailedSeat": "Tu transporte de detenidos fue ~r~cancelado~s~ porque el vehículo está lleno o el modelo no admite pasajeros.",
        "FelonyStopAutoNoWeapon": "No se encontró ningún agente que ~r~pueda equipar un arma~s~; debes despejar el vehículo ~y~tú mismo~s~.",
        "SpawnPartner": "Desplegar Compañero",
        "SpawnPartnerPlayerClothes": "Desplegar C. y Copiar Uniforme",
        "SpawnK9Partner": "Desplegar Compañero K9",
        "WeaponPermitDocument": "Licencia de Armas",
        "HuntingPermitDocument": "Licencia de Caza",
        "FishingPermitDocument": "Licencia de Pesca",
        "DocumentPermit": "LICENCIA",
        "DocumentWeaponPermit": "Licencia de Armas",
        "DocumentNoWeaponPermit": "Este ~o~Peatón~s~ ~r~no~s~ tiene licencia de armas.",
        "DocumentHuntingPermit": "Licencia de Caza",
        "DocumentNoHuntingPermit": "Este ~o~Peatón~s~ ~r~no~s~ tiene licencia de caza.",
        "DocumentFishingPermit": "Licencia de Pesca",
        "DocumentNoFishingPermit": "Este ~o~Peatón~s~ ~r~no~s~ tiene licencia de pesca.",
        "DocumentCcwPermit": "Licencia de Porte Oculto",
        "PermitType": "Tipo de Licencia",
    }
    replace_ini_values(pr_ini, pr_keys, [], dry_run)


def fix_grammar_police_interface(dry_run=False):
    gp_xml = os.path.join(LSPDFR, "GrammarPolice", "interface", "es-ES.xml")
    backup_once(gp_xml)
    text, bom = read_text_preserve_bom(gp_xml)
    repls = {
        'name="Advisory"': 'name="Avisos"',
        'name="Backup"': 'name="Refuerzos"',
        'name="Interaction"': 'name="Interacción"',
        'name="Pursuit"': 'name="Persecución"',
        'name="Request"': 'name="Solicitudes"',
        'name="Status"': 'name="Estado"',
        'name="Traffic"': 'name="Tráfico"',
        'name="Apoyo aereo"': 'name="Apoyo aéreo"',
    }
    new_text = text
    for old, new in repls.items():
        new_text = new_text.replace(old, new)
    if new_text != text:
        if not dry_run:
            write_text_preserve_bom(gp_xml, new_text, bom, is_xml=True)
        print("[XML] GrammarPolice/interface/es-ES.xml: categorías traducidas al español")


def fix_dd_speech_hints(dry_run=False):
    hints = os.path.join(LSPDFR, "DynamicDispatch", "DD_SpeechHints.txt")
    backup_once(hints)
    text, bom = read_text_preserve_bom(hints)
    extra_hints = [
        "; === Términos en español (LSPD / EE. UU.) ===",
        "1-Lincoln-18",
        "diez-cuatro",
        "diez-ocho",
        "diez-veinte",
        "diez-treinta y tres",
        "diez-noventa y siete",
        "diez-noventa y nueve",
        "Código dos",
        "Código tres",
        "Código cuatro",
        "en camino",
        "en el lugar",
        "fuera de servicio",
        "control de tráfico",
        "disparos",
        "agente caído",
        "solicito refuerzos",
        "ambulancia",
        "bomberos",
        "grúa",
        "transporte de detenidos",
        "matrícula",
        "persecución",
        "sospechoso a pie",
        "apoyo aéreo",
        "Bulevar Vinewood",
        "Bulevar Del Perro",
        "Vespucci",
        "Rockford Hills",
        "Mirror Park",
        "Mission Row",
        "Sandy Shores",
        "Paleto Bay",
    ]
    to_add = [h for h in extra_hints if h not in text]
    if to_add:
        new_text = text.rstrip() + "\r\n" + "\r\n".join(to_add) + "\r\n"
        if not dry_run:
            write_text_preserve_bom(hints, new_text, bom)
        print(f"[TXT] DynamicDispatch/DD_SpeechHints.txt: +{len(to_add)} pistas en español")


def fix_pr_and_ub_short_xmls(dry_run=False):
    # PolicingRedefined PatDownItems.xml & VehicleSearchItems.xml
    patdown_map = {
        "a concealed handgun": "una pistola oculta",
        "a small-caliber handgun": "una pistola de pequeño calibre",
        "a long gun with a filed serial number": "un arma larga con el número de serie limado",
        "an untraceable compact firearm": "un arma compacta sin número de serie",
        "an unregistered handgun": "una pistola sin registrar",
        "a folded foil with fentanyl residue": "un envoltorio metálico con residuos de fentanilo",
        "a wrapped bundle of heroin": "un paquete envuelto de heroína",
        "a small baggie of cocaine": "una bolsita de cocaína",
        "a vial of fentanyl": "un vial de fentanilo",
        "a plastic bag containing crystal meth": "una bolsa de plástico con metanfetamina cristalina",
        "a switchblade": "una navaja automática",
        "a brass knuckle": "un puño americano",
        "a stolen credit card": "una tarjeta de crédito robada",
        "a cloned credit card": "una tarjeta de crédito clonada",
        "a fake driver's license": "una licencia de conducir falsa",
        "a fake ID": "una identificación falsa",
        "a lockpick set": "un juego de ganzúas",
        "a glass crack pipe": "una pipa de cristal para crack",
        "a used syringe": "una jeringa usada",
        "a bag of marijuana": "una bolsa de marihuana",
        "a marijuana joint": "un cigarrillo de marihuana",
        "a prescription bottle with someone else's name": "un frasco de medicamento recetado a nombre de otra persona",
        "a bottle of mislabelled hydrocodone": "un frasco de hidrocodona mal etiquetado",
        "a ballistic vest plate": "una placa de chaleco balístico",
        "a ballpoint pen": "un bolígrafo",
        "a crumpled fast-food receipt": "un recibo arrugado de comida rápida",
        "a pack of chewing gum": "un paquete de chicles",
        "a pack of cigarettes": "un paquete de cigarrillos",
        "a disposable lighter": "un encendedor desechable",
        "a pair of sunglasses": "unas gafas de sol",
        "a smartphone": "un teléfono móvil",
        "a leather wallet": "una cartera de cuero",
        "a set of house keys": "un juego de llaves de casa",
        "a keychain with a flashlight": "un llavero con linterna",
        "a USB flash drive": "una memoria USB",
        "a bottle of hand sanitizer": "un frasco de gel hidroalcohólico",
        "a crumpled lottery ticket": "un boleto de lotería arrugado",
        "a half-empty pack of mints": "una caja de caramelos de menta a medio terminar",
        "a small pocket mirror": "un pequeño espejo de bolsillo",
        "a folding pocket knife": "una navaja plegable pequeña",
        "a roll of cash": "un fajo de billetes",
        "a pair of earbuds": "unos auriculares",
        "a bus pass": "un abono de autobús",
        "a library card": "una tarjeta de biblioteca",
        "a tissue packet": "un paquete de pañuelos",
        "a lipstick": "un lápiz labial",
        "a breath mint tin": "una cajita metálica de mentas",
        "a folded paper napkin": "una servilleta de papel doblada",
        "a wristwatch": "un reloj de pulsera",
        "a receipt from a pawn shop": "un recibo de casa de empeños",
        "a small notebook": "una libreta pequeña",
        "a bottle opener": "un abridor de botellas",
        "a nail clipper": "un cortaúñas",
        "a business card": "una tarjeta de presentación",
        "a pair of reading glasses": "unas gafas de lectura",
        "a blister pack of painkillers": "un blíster de analgésicos",
        "a hair tie": "una goma para el pelo",
        "a silver ring": "un anillo de plata",
        "a pack of rolling papers": "un librillo de papel de fumar",
        "a vape pen": "un vaporizador",
        "a multi-tool": "una multiherramienta",
    }
    # Check exact items in PatDownItems.xml and VehicleSearchItems.xml and translate all missing dynamically later if needed
    for rel in (
        r"PolicingRedefined\PatDownItems.xml",
        r"PolicingRedefined\VehicleSearchItems.xml",
    ):
        p = os.path.join(LSPDFR, rel)
        backup_once(p)
        text, bom = read_text_preserve_bom(p)
        # Only report untranslated; translate_xml_dialogues.py will handle full Gemini pass for 100% of items
        root = ET.fromstring(text.encode("utf-8"))
        items = [el.text.strip() for el in root.iter("Item") if el.text and el.text.strip()]
        print(f"[XML] {rel}: {len(items)} items listados para traducción completa")

    # Loadouts.xml & SpecialUnits.xml
    lo_xml = os.path.join(LSPDFR, "PolicingRedefined", "Loadouts.xml")
    if os.path.exists(lo_xml):
        backup_once(lo_xml)
        t, bom = read_text_preserve_bom(lo_xml)
        nt = (
            t.replace('LoadoutName="Default Loadout"', 'LoadoutName="Equipamiento Estándar"')
             .replace('WeaponDisplayName="Pump Shotgun"', 'WeaponDisplayName="Escopeta de Bombeo"')
             .replace('WeaponDisplayName="Carbine Rifle"', 'WeaponDisplayName="Carabina Policial"')
             .replace('WeaponDisplayName="Smoke Launcher"', 'WeaponDisplayName="Lanzador de Humo"')
             .replace('WeaponDisplayName="Stun Gun"', 'WeaponDisplayName="Táser"')
             .replace('WeaponDisplayName="Combat Pistol"', 'WeaponDisplayName="Pistola de Combate"')
             .replace('WeaponDisplayName="Flashlight"', 'WeaponDisplayName="Linterna"')
             .replace('WeaponDisplayName="Nightstick"', 'WeaponDisplayName="Porra Policial"')
        )
        if nt != t and not dry_run:
            write_text_preserve_bom(lo_xml, nt, bom, is_xml=True)
            print("[XML] PolicingRedefined/Loadouts.xml traducido")

    for su_rel in (
        r"PolicingRedefined\Backup\SpecialUnits.xml",
        r"UltimateBackup\SpecialUnits.xml",
    ):
        su_p = os.path.join(LSPDFR, su_rel)
        if os.path.exists(su_p):
            backup_once(su_p)
            t, bom = read_text_preserve_bom(su_p)
            nt = t.replace('name="Police Bike"', 'name="Unidad Motorizada"')
            if nt != t and not dry_run:
                write_text_preserve_bom(su_p, nt, bom, is_xml=True)
                print(f"[XML] {su_rel} traducido")


def fix_partners(dry_run=False):
    # 1. Read Gemini key from DynamicDispatch.ini (strictly in memory, never logged)
    dd_ini = os.path.join(LSPDFR, "DynamicDispatch.ini")
    cp = configparser.ConfigParser()
    with open(dd_ini, encoding="utf-8-sig") as fh:
        cp.read_file(fh)
    gemini_key = cp.get("AI", "GeminiApiKey", fallback="").strip()

    # 2. LSPDFRPartners.ini
    lp_ini = os.path.join(LSPDFR, "LSPDFRPartners", "LSPDFRPartners.ini")
    backup_once(lp_ini)
    text, bom = read_text_preserve_bom(lp_ini)
    lines = text.splitlines(keepends=True)
    section = ""
    partner_profiles = {
        "Player": {"FirstName": "Carlos", "LastName": "Mendoza", "Callsign": "1-Lincoln-18", "Rank": "Agente", "Division": "Patrulla"},
        "Partner1": {"FirstName": "Mateo", "LastName": "Vega", "Callsign": "2-Adam-12", "Rank": "Agente", "Division": "Patrulla"},
        "Partner2": {"FirstName": "Sofía", "LastName": "Navarro", "Callsign": "2-Adam-21", "Rank": "Agente", "Division": "Patrulla", "PedModel": "s_f_y_cop_01"},
        "Partner3": {"FirstName": "Diego", "LastName": "Ríos", "Callsign": "3-Lincoln-14", "Rank": "Sargento", "Division": "Patrulla"},
        "Partner4": {"FirstName": "Elena", "LastName": "Torres", "Callsign": "3-Lincoln-22", "Rank": "Agente", "Division": "Patrulla", "PedModel": "s_f_y_sheriff_01"},
        "Partner5": {"FirstName": "Lucas", "LastName": "Herrera", "Callsign": "4-Adam-10", "Rank": "Agente", "Division": "Patrulla"},
        "Partner6": {"FirstName": "Valeria", "LastName": "Cruz", "Callsign": "4-Lincoln-18", "Rank": "Agente", "Division": "Patrulla", "PedModel": "s_f_y_cop_01"},
    }
    new_lines = []
    changed = 0
    for line in lines:
        s = line.strip()
        if s.startswith("[") and s.endswith("]"):
            section = s[1:-1]
            new_lines.append(line)
            continue
        if not s or s.startswith(";") or "=" not in s or section not in partner_profiles:
            new_lines.append(line)
            continue
        eol = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
        body = line[:-len(eol)] if eol else line
        k, v = body.split("=", 1)
        prof = partner_profiles[section]
        if k in prof and v != prof[k]:
            v = prof[k]
            changed += 1
        new_lines.append(f"{k}={v}{eol}")
    if not dry_run and changed:
        write_text_preserve_bom(lp_ini, "".join(new_lines), bom)
    print(f"[INI] LSPDFRPartners.ini: {changed} campos actualizados (perfiles US-ES y 1-Lincoln-18)")

    # 3. RadioSettings.ini (Default — el plugin lee de Default)
    rs_ini = os.path.join(LSPDFR, "LSPDFRPartners", "Radio", "Default", "RadioSettings.ini")
    backup_once(rs_ini)
    rs_updates = {
        "DispatcherVoiceProvider": "Gemini" if gemini_key else "Microsoft",
        "PartnerVoiceProvider": "Gemini" if gemini_key else "Microsoft",
        "EventVoiceProvider": "Gemini" if gemini_key else "Microsoft",
        "BanterVoiceProvider": "Gemini" if gemini_key else "Microsoft",
        "GeminiFallbackToMicrosoft": "True",
        "GeminiDispatcherVoice": "Kore",
        "GeminiPartnerVoice": "Puck",
        "GeminiEventVoice": "Aoede",
        "GeminiBanterVoice": "Orus",
        "DispatcherVoice": "Microsoft Laura",
        "Partner1Voice": "Microsoft Helena Desktop",
        "Partner2Voice": "Microsoft Helena Desktop",
        "Partner3Voice": "Microsoft Helena Desktop",
        "Partner4Voice": "Microsoft Helena Desktop",
        "Partner5Voice": "Microsoft Helena Desktop",
        "Partner6Voice": "Microsoft Helena Desktop",
        "Partner1GeminiVoice": "Puck",
        "Partner2GeminiVoice": "Leda",
        "Partner3GeminiVoice": "Charon",
        "Partner4GeminiVoice": "Aoede",
        "Partner5GeminiVoice": "Fenrir",
        "Partner6GeminiVoice": "Zephyr",
        # Intervalos equilibrados para no saturar cuota gratuita Gemini (HTTP 429) ni pisarse
        "RadioChatterMinSeconds": "320",
        "RadioChatterMaxSeconds": "560",
        "RadioConversationMinSeconds": "240",
        "RadioConversationMaxSeconds": "440",
    }
    if gemini_key:
        rs_updates["GeminiApiKey"] = gemini_key

    rs_text, rs_bom = read_text_preserve_bom(rs_ini)
    rs_lines = rs_text.splitlines(keepends=True)
    out_rs = []
    rs_changed = 0
    for line in rs_lines:
        s = line.strip()
        if not s or s.startswith(";") or s.startswith("[") or "=" not in s:
            out_rs.append(line)
            continue
        eol = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
        body = line[:-len(eol)] if eol else line
        k, v = body.split("=", 1)
        if k in rs_updates and v != rs_updates[k]:
            v = rs_updates[k]
            rs_changed += 1
        out_rs.append(f"{k}={v}{eol}")
    if not dry_run and rs_changed:
        write_text_preserve_bom(rs_ini, "".join(out_rs), rs_bom)
    print(f"[INI] RadioSettings.ini: {rs_changed} ajustes actualizados (Gemini TTS activo={bool(gemini_key)})")

    # 4. Fix duplicate phrases in PartnerSimpleCommands.xml (Default + Custom) and {ZONE} / slang in Banter.xml
    for folder in ("Default", "Custom"):
        psc = os.path.join(LSPDFR, "LSPDFRPartners", "Radio", folder, "PartnerSimpleCommands.xml")
        if os.path.exists(psc):
            backup_once(psc)
            clean_psc = """<?xml version="1.0" encoding="utf-8" standalone="yes"?>
<RadioCommands>
  <!--Player-to-partner only. Address a configured callsign first. Other XML dialogue is for AI partners.-->
  <Intent id="partner_assist" requiresCallsign="true">
    <Aliases>
      <Alias>ayúdame</Alias>
      <Alias>puedes ayudarme</Alias>
      <Alias>ven a ayudarme</Alias>
      <Alias>necesito tu apoyo</Alias>
    </Aliases>
    <Replies>
      <Reply>Recibido, voy en camino a apoyarte.</Reply>
    </Replies>
  </Intent>
  <Intent id="partner_backup" requiresCallsign="true">
    <Aliases>
      <Alias>acércate a mi posición</Alias>
      <Alias>cúbreme</Alias>
      <Alias>ven conmigo</Alias>
    </Aliases>
    <Replies>
      <Reply>Recibido, me dirijo a tu ubicación.</Reply>
    </Replies>
  </Intent>
  <Intent id="partner_backup_code3" requiresCallsign="true">
    <Aliases>
      <Alias>apoyo urgente código tres</Alias>
      <Alias>ven código tres</Alias>
      <Alias>acude código tres</Alias>
    </Aliases>
    <Replies>
      <Reply>Recibido, respondo código tres.</Reply>
    </Replies>
  </Intent>
  <Intent id="partner_break" requiresCallsign="true">
    <Aliases>
      <Alias>tómate un descanso</Alias>
      <Alias>ve a descansar</Alias>
      <Alias>pausa para café</Alias>
    </Aliases>
    <Replies>
      <Reply>Recibido, paso a descanso.</Reply>
    </Replies>
  </Intent>
</RadioCommands>
"""
            if not dry_run:
                write_text_preserve_bom(psc, clean_psc.replace("\n", "\r\n"), False, is_xml=True)
            print(f"[XML] LSPDFRPartners/Radio/{folder}/PartnerSimpleCommands.xml: duplicados eliminados")

        banter = os.path.join(LSPDFR, "LSPDFRPartners", "Radio", folder, "Banter.xml")
        if os.path.exists(banter):
            backup_once(banter)
            bt, bbom = read_text_preserve_bom(banter)
            nbt = (
                bt.replace("acababas de gafar el turno entero.", "acabas de llamar a la mala suerte para todo el turno.")
                  .replace("Venga ya, acabas de gafar el turno entero.", "Qué mala suerte acabas de llamar para todo el turno.")
                  .replace("Comprobación de radio desde {ZONE}.", "Comprobación de radio desde mi sector de patrulla.")
                  .replace("El tráfico en {ZONE} es un desastre.", "El tráfico en este sector está imposible hoy.")
                  .replace("¿Cómo va tu zona, {OTHER}?", "¿Cómo va tu sector, {OTHER}?")
            )
            if nbt != bt and not dry_run:
                write_text_preserve_bom(banter, nbt, bbom, is_xml=True)
                print(f"[XML] LSPDFRPartners/Radio/{folder}/Banter.xml: español neutro y sectores limpios")


def main():
    dry_run = "--dry-run" in sys.argv
    print(f"=== Paso 2A ({'DRY-RUN' if dry_run else 'APLICANDO'}) ===")
    fix_localizations(dry_run)
    fix_grammar_police_interface(dry_run)
    fix_dd_speech_hints(dry_run)
    fix_pr_and_ub_short_xmls(dry_run)
    fix_partners(dry_run)


if __name__ == "__main__":
    main()
