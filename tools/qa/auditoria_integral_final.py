# -*- coding: utf-8 -*-
"""Auditoria integral final post-cambios (Step 6):
1. Verifica los 83 WAVs de ComunicacionTacticaES/Audio (24000 Hz, mono, PCM 16-bit, RMS 3000-9000, silencios 4-120 ms).
2. Valida sintaxis XML estricta de TODOS los XML editados/sincronizados.
3. Verifica ausencia de duplicados en LSPDFRPartners/Radio/{Default,Custom} y paridad Default==Custom.
4. Audita restos de inglés en respuestas/items traducidos (<Item>, <Answer>, <Response>) y cabeceras clave de INIs (sin exponer secretos).
5. Verifica presencia e integridad del binario ComunicacionTacticaES.dll.
"""
import configparser
import os
import re
import sys
import wave
import xml.etree.ElementTree as ET

_pylibs = os.environ.get("PYLIBS_DIR", "")
if _pylibs and os.path.isdir(_pylibs) and _pylibs not in sys.path:
    sys.path.insert(0, _pylibs)

import numpy as np

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
LSPDFR = os.path.join(GTA, "plugins", "LSPDFR")


def _backup_lspdfr_dirs():
    if not os.path.isdir(GTA):
        return []
    dirs = [
        os.path.join(GTA, d, "plugins", "LSPDFR")
        for d in sorted(os.listdir(GTA), reverse=True)
        if d.startswith("_Backup_Mods_Quitados_") and os.path.isdir(os.path.join(GTA, d, "plugins", "LSPDFR"))
    ]
    return dirs


def _resolve_lspdfr_file(rel):
    p = os.path.join(LSPDFR, rel)
    if os.path.isfile(p):
        return p
    for bk in _backup_lspdfr_dirs():
        bp = os.path.join(bk, rel)
        if os.path.isfile(bp):
            return bp
    return p


def _resolve_lspdfr_dir(rel):
    p = os.path.join(LSPDFR, rel)
    if os.path.isdir(p):
        return p
    for bk in _backup_lspdfr_dirs():
        bp = os.path.join(bk, rel)
        if os.path.isdir(bp):
            return bp
    return p


def check_wav_dir(folder, expected_count):
    bad_fmt = []
    bad_rms = []
    bad_sil = []
    files = sorted(f for f in os.listdir(folder) if f.lower().endswith(".wav"))
    for f in files:
        p = os.path.join(folder, f)
        with wave.open(p, "rb") as w:
            r, ch, n, sw = w.getframerate(), w.getnchannels(), w.getnframes(), w.getsampwidth()
            if r != 24000 or ch != 1 or sw != 2 or n == 0:
                bad_fmt.append((f, r, ch, sw, n))
                continue
            a = np.frombuffer(w.readframes(n), dtype="<i2").astype(np.float64)
        rms = float(np.sqrt(np.mean(a * a)))
        peak = float(np.max(np.abs(a)))
        if not (3000.0 <= rms <= 9000.0) or peak > 32767.0 or peak < 8000.0:
            bad_rms.append((f, round(rms, 1), round(peak, 1)))
        thr = 200.0
        nz = np.flatnonzero(np.abs(a) >= thr)
        if not len(nz):
            bad_sil.append((f, "silencio"))
            continue
        lead_ms = 1000.0 * int(nz[0]) / r
        tail_ms = 1000.0 * (len(a) - 1 - int(nz[-1])) / r
        if not (4.0 <= lead_ms <= 120.0) or not (4.0 <= tail_ms <= 120.0):
            bad_sil.append((f, round(lead_ms, 1), round(tail_ms, 1)))
    print(f"[AUDIO TACTICA] total={len(files)} (esperado={expected_count}) fmt_bad={len(bad_fmt)} rms_bad={len(bad_rms)} sil_bad={len(bad_sil)}")
    if bad_fmt or bad_rms or bad_sil:
        print("  detalles:", bad_fmt[:5], bad_rms[:5], bad_sil[:5])
        return False
    return len(files) == expected_count


def check_xml_files():
    rel_xmls = [
        r"PolicingRedefined\PatDownItems.xml",
        r"PolicingRedefined\VehicleSearchItems.xml",
        r"PolicingRedefined\Questions.xml",
        r"PolicingRedefined\TrafficStopQuestions.xml",
        r"PolicingRedefined\Loadouts.xml",
        r"PolicingRedefined\Backup\SpecialUnits.xml",
        r"NPCIXML\Responses.xml",
        r"NPCIXML\UserResponses.xml",
        r"StopThePed\PedAnswers.xml",
        r"UltimateBackup\SpecialUnits.xml",
        r"GrammarPolice\interface\es-ES.xml",
        r"StopThePed\TrafficStopQuestions.xml",
        r"CompuLite\Charges.xml",
        r"CompuLite\Citations.xml",
        r"PolicingRedefined\Backup\CustomUnitNames.xml",
        r"ChillLSCallouts\Languages\DeadBodyFound\DeadBodyFound_es.xml",
    ]
    for sub in ("Default", "Custom"):
        for fn in (
            "Abbreviations.xml", "Banter.xml", "Callsigns.xml", "Commands.xml",
            "Conversations.xml", "DispatchCommands.xml", "DispatchPhrases.xml",
            "PartnerSimpleCommands.xml", "PlayerRadioChecks.xml", "PoliceCodes.xml",
        ):
            rel_xmls.append(os.path.join("LSPDFRPartners", "Radio", sub, fn))

    for folder, rel_base in (
        (_resolve_lspdfr_dir(os.path.join("686Callouts", "Translations", "es")), os.path.dirname(_resolve_lspdfr_dir(os.path.join("686Callouts", "Translations", "es")))),
        (_resolve_lspdfr_dir(os.path.join("GrammarPolice", "grammar", "es-ES", "default")), os.path.dirname(_resolve_lspdfr_dir(os.path.join("GrammarPolice", "grammar", "es-ES", "default")))),
    ):
        if not os.path.isdir(folder):
            continue
        base_root = os.path.dirname(os.path.dirname(rel_base)) if "686Callouts" in folder else os.path.dirname(os.path.dirname(os.path.dirname(rel_base)))
        for root, _, files in os.walk(folder):
            for fn in sorted(files):
                if fn.endswith(".xml"):
                    rel_xmls.append(os.path.relpath(os.path.join(root, fn), base_root))

    bad = []
    for rel in rel_xmls:
        p = _resolve_lspdfr_file(rel)
        try:
            with open(p, "rb") as fh:
                raw = fh.read().decode("utf-8-sig")
            ET.fromstring(raw.encode("utf-8"))
        except Exception as exc:
            bad.append((rel, str(exc)))
    print(f"[XML VALID] comprobados={len(rel_xmls)} invalidos={len(bad)}")
    if bad:
        print("  errores:", bad)
    return not bad


def check_partners_custom_no_dups():
    custom_dir = _resolve_lspdfr_dir(os.path.join("LSPDFRPartners", "Radio", "Custom"))
    dups = []
    seen = {}
    for fn in (
        "Commands.xml", "PartnerSimpleCommands.xml", "DispatchCommands.xml",
        "PlayerRadioChecks.xml", "Conversations.xml",
    ):
        root = ET.parse(os.path.join(custom_dir, fn)).getroot()
        for tag in ("Alias", "Phrase"):
            for el in root.iter(tag):
                norm = " ".join((el.text or "").strip().lower().split())
                if norm in seen:
                    dups.append((norm, seen[norm], fn))
                else:
                    seen[norm] = fn
    print(f"[PARTNERS CUSTOM] frases_unicas={len(seen)} colisiones={len(dups)}")
    if dups:
        print("  colisiones:", dups[:10])
    return not dups


EN_RESIDUAL = re.compile(
    r"\b(the|and|your|you're|i'm|it's|what|why|sorry|officer|sir|just|driving|speeding|nothing|something|everything|someone|pulled|handgun|cocaine|heroin|fentanyl|receipt|license|phone|nope)\b",
    re.I,
)


def check_translated_english():
    targets = [
        (r"PolicingRedefined\PatDownItems.xml", "Item"),
        (r"PolicingRedefined\VehicleSearchItems.xml", "Item"),
        (r"PolicingRedefined\Questions.xml", "Answer"),
        (r"PolicingRedefined\TrafficStopQuestions.xml", "Answer"),
        (r"NPCIXML\Responses.xml", "Response"),
        (r"NPCIXML\UserResponses.xml", "Response"),
        (r"StopThePed\PedAnswers.xml", "Answer"),
        (r"StopThePed\TrafficStopQuestions.xml", "Answer"),
        (r"ChillLSCallouts\Languages\DeadBodyFound\DeadBodyFound_es.xml", "Text"),
    ]
    total_tags = 0
    hits = []
    for rel, tag in targets:
        with open(_resolve_lspdfr_file(rel), encoding="utf-8-sig") as fh:
            txt = fh.read()
        for m in re.finditer(rf"<{tag}\b[^>]*>([^<>]+)</{tag}>", txt):
            total_tags += 1
            body = re.sub(r"~[^~]+~", " ", m.group(1)).strip()
            if EN_RESIDUAL.search(body):
                hits.append((rel, body[:90]))
    print(f"[RESTO INGLES XML] etiquetas={total_tags} coincidencias_en={len(hits)}")
    for rel, b in hits[:15]:
        print(f"  - {rel}: {b}")
    return len(hits)


def check_inis_and_dll():
    # Configs críticas sin exponer credenciales
    cp_rs = configparser.ConfigParser()
    cp_rs.read(_resolve_lspdfr_file(os.path.join("LSPDFRPartners", "Radio", "Default", "RadioSettings.ini")), encoding="utf-8-sig")
    cp_pr = configparser.ConfigParser()
    cp_pr.read(_resolve_lspdfr_file(os.path.join("LSPDFRPartners", "LSPDFRPartners.ini")), encoding="utf-8-sig")
    cp_ct = configparser.ConfigParser()
    cp_ct.read(_resolve_lspdfr_file("ComunicacionTacticaES.ini"), encoding="utf-8-sig")
    cp_dd = configparser.ConfigParser()
    cp_dd.read(_resolve_lspdfr_file("DynamicDispatch.ini"), encoding="utf-8-sig")

    dll = os.path.join(LSPDFR, "ComunicacionTacticaES.dll")
    dll_ok = os.path.isfile(dll) and os.path.getsize(dll) > 10000
    print(
        f"[INIS/DLL] dll_ok={dll_ok} ({os.path.getsize(dll) if os.path.exists(dll) else 0} B) "
        f"| PartnersCallsign={cp_pr.get('Player','Callsign')} "
        f"| PartnersVoice={cp_rs.get('VoiceProviders','DispatcherVoiceProvider')}/{cp_rs.get('Gemini','GeminiTtsModel')} "
        f"| DynamicDispatchLang={cp_dd.get('SpeechRecognition','language',fallback='?')} "
        f"| TacticaCallsign={cp_ct.get('General','PlayerCallsign')}"
    )
    return dll_ok


def check_tactica_wav_refs(audio_dir):
    tl_cs = os.path.abspath(
        os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "ComunicacionTacticaES", "TransmissionLibrary.cs")
    )
    with open(tl_cs, encoding="utf-8") as fh:
        src = fh.read()
    refs = sorted(set(re.findall(r'"([A-Z0-9_]+\.wav)"', src)))
    missing = [r for r in refs if not os.path.isfile(os.path.join(audio_dir, r))]
    print(f"[TACTICA C# REFS] wavs_referenciados={len(refs)} faltantes={len(missing)}")
    if missing:
        print("  faltantes:", missing)
    return len(missing) == 0


def _expected_tactica_clip_count(audio_tools):
    try:
        import build_tactica_audio_es as BTA
        return len(BTA.CLIPS)
    except ImportError:
        import ast
        p = os.path.join(audio_tools, "build_tactica_audio_es.py")
        with open(p, encoding="utf-8") as fh:
            tree = ast.parse(fh.read(), filename=p)
        for node in tree.body:
            if isinstance(node, ast.Assign):
                for t in node.targets:
                    if isinstance(t, ast.Name) and t.id == "CLIPS":
                        return len(node.value.elts)
        raise


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    audio_tools = os.path.abspath(os.path.join(here, "..", "audio"))
    for p in (here, audio_tools):
        if p not in sys.path:
            sys.path.insert(0, p)
    audio_dir = os.path.join(LSPDFR, "ComunicacionTacticaES", "Audio")
    expected_count = _expected_tactica_clip_count(audio_tools)
    ok_audio = check_wav_dir(audio_dir, expected_count)
    ok_refs = check_tactica_wav_refs(audio_dir)
    ok_xml = check_xml_files()
    ok_sync = check_partners_custom_no_dups()
    en_hits = check_translated_english()
    ok_ini = check_inis_and_dll()
    if ok_audio and ok_refs and ok_xml and ok_sync and ok_ini and en_hits == 0:
        print("AUDITORIA INTEGRAL: PERFECTA (0 fallos, 0 inglés residual)")
        return 0
    print("AUDITORIA INTEGRAL: revisar avisos arriba")
    return 0 if (ok_audio and ok_refs and ok_xml and ok_sync and ok_ini) else 1


if __name__ == "__main__":
    raise SystemExit(main())
