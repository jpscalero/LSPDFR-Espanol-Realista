# -*- coding: utf-8 -*-
"""Paso 2B: Traduce al español neutro todas las respuestas e ítems pendientes en XML:
- PolicingRedefined/PatDownItems.xml (<Item>)
- PolicingRedefined/VehicleSearchItems.xml (<Item>)
- PolicingRedefined/Questions.xml (<Answer>)
- PolicingRedefined/TrafficStopQuestions.xml (<Answer>)
- NPCIXML/Responses.xml (<Response>) y reparacion de traducciones rotas previas
- NPCIXML/UserResponses.xml (<Response>) y reparacion de traducciones rotas previas

Usa la API de Gemini leyendo la clave en memoria desde DynamicDispatch.ini (sin loguearla),
guarda caché local, respeta etiquetas ~r~/~s~, conserva <Text> del reconocedor de NPCI y
valida cada XML con ElementTree antes de escribir.
"""
import configparser
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
import os
import re
import shutil
import sys
import time
import urllib.error
import urllib.request
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape as xml_escape, unescape as xml_unescape

GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
LSPDFR = os.path.join(GTA, "plugins", "LSPDFR")
HERE = os.path.dirname(os.path.abspath(__file__))
CACHE_FILE = os.path.join(HERE, "cache_translations_es.json")

BAD_MACHINE_PAT = re.compile(
    r"(estupidiz|Davame|Seúlan|raschea|paradores|aúngenes|§|úpodéis|\bvosotros\b|\btío\b|cámara de mi cuerpo|corriendo los semáforos|estúpia|monomanía de poder|te equivocado|\bHara que\b|de mierda\b.*\bmierda tiempo|Míame la cara|cuelgues a alguien|\bsalpicadero\b|\bestáis\b|\btenéis\b|\bpodéis\b|\bsabéis\b|\bsois\b)",
    re.I,
)
ENG_DETECT = re.compile(
    r"\b(the|and|you|your|you're|i'm|it's|that's|what|why|how|where|when|was|were|have|has|had|not|can|could|would|should|sir|officer|please|sorry|just|like|with|from|this|that|there|here|they|them|their|about|been|going|doing|looking|trying|nothing|something|everything|someone|anyone|really|actually|maybe|probably|never|always|wait|stop|pulled|speeding|license|car|truck|bag|pocket|handgun|firearm|cocaine|heroin|meth|marijuana|fentanyl|receipt|phone|wallet|keys|driver|ticket|fine|fuck|shit|bullshit|ass|dude|buddy|man|yeah|nope|okay)\b",
    re.I,
)


def load_gemini_key():
    dd_ini = os.path.join(LSPDFR, "DynamicDispatch.ini")
    cp = configparser.ConfigParser()
    with open(dd_ini, encoding="utf-8-sig") as fh:
        cp.read_file(fh)
    key = cp.get("AI", "GeminiApiKey", fallback="").strip()
    if not key:
        raise RuntimeError("No hay GeminiApiKey en DynamicDispatch.ini")
    return key


SPANISH_WORDS = re.compile(
    r"\b(el|la|los|las|un|una|unos|unas|de|del|al|que|en|por|para|con|sin|sobre|entre|no|sí|si|pero|porque|como|cuando|donde|quien|estoy|está|estaba|tengo|tiene|tienes|puedo|puede|quiero|voy|vas|va|solo|nada|algo|todo|todos|muy|bien|mal|hoy|ayer|aquí|ahí|allí|señor|señora|agente|oficial|coche|vehículo|auto|casa|trabajo|amigo|amigos|dinero|pistola|arma|navaja|bolsa|bolsita|frasco|paquete|licencia|policía|lo siento|disculpa|perdón|bueno|vale|claro|gracias|creo|sé|sabes|hace|solo|nunca|siempre|quizás|tal vez|después|antes|cerca|lejos)\b",
    re.I,
)


def needs_translation(text, force_english_file=False):
    t = text.strip()
    if not t:
        return False
    # Ignorar únicamente puntuación o emoticonos o asteriscos vacíos sin letras
    clean = re.sub(r"~[^~]+~", " ", t)
    if not re.search(r"[A-Za-z]", clean):
        return False
    if BAD_MACHINE_PAT.search(clean):
        return True
    has_es_chars = bool(re.search(r"[áéíóúüñ¿¡]", clean, re.I))
    has_es_words = bool(SPANISH_WORDS.search(clean))
    if force_english_file:
        # En PR PatDown/VehicleSearch/Questions/TrafficStopQuestions todo es inglés salvo que ya esté en español
        if has_es_chars and has_es_words:
            return False
        if has_es_words and not ENG_DETECT.search(clean):
            return False
        return True
    if ENG_DETECT.search(clean):
        if has_es_chars and has_es_words:
            if re.search(r"\b(the|your|you're|i'm|it's|what|why|sorry|officer|sir|just|was|were|have|has)\b", clean, re.I):
                return True
            return False
        return True
    # Frases cortas sin tildes ni palabras españolas reconocibles
    if not has_es_chars and not has_es_words:
        return True
    return False


_RR_IDX = 0


def call_gemini_batch(key, items, context_hint, depth=0):
    global _RR_IDX
    base_candidates = [
        ("gemini-3-flash-preview", {"thinkingConfig": {"thinkingLevel": "MINIMAL"}}),
        ("gemini-3.5-flash-lite", {}),
        ("gemini-3.8-flash", {}),
    ]
    rot = _RR_IDX % len(base_candidates)
    _RR_IDX += 1
    candidates = base_candidates[rot:] + base_candidates[:rot]
    clean_items = [xml_unescape(x) for x in items]
    prompt = (
        f"Translate the following {len(clean_items)} short strings ({context_hint}) from GTA V / LSPDFR into natural, realistic NEUTRAL Spanish (no Spain 'vosotros/tío/vale', no heavy regional slang). "
        "If an input string is already broken Spanish machine translation, fix it into natural neutral Spanish. "
        "CRITICAL RULES:\n"
        "1. Preserve exact GTA color codes like ~r~, ~b~, ~g~, ~y~, ~o~, ~s~ and placeholders like {0}.\n"
        "2. Keep proper Los Santos place names recognizable (Vinewood, Sandy Shores, Paleto Bay, Vespucci, Maze Bank, Del Perro, Los Santos).\n"
        "3. Use US-style terminology translated to neutral Spanish ('identificación', 'licencia de conducir', 'multa', 'agente', 'oficial', 'señor').\n"
        "4. Return ONLY a raw JSON array of strings of exact length "
        f"{len(clean_items)}, in the exact same order.\n\n"
        f"INPUT JSON:\n{json.dumps(clean_items, ensure_ascii=False)}"
    )

    last_err = None
    for rnd in range(3):
        for model, extra_cfg in candidates:
            gen_cfg = {"temperature": 0.25}
            gen_cfg.update(extra_cfg)
            payload = json.dumps({
                "contents": [{"parts": [{"text": prompt}]}],
                "generationConfig": gen_cfg,
            }).encode("utf-8")
            url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={key}"
            req = urllib.request.Request(url, data=payload, headers={"Content-Type": "application/json"})
            try:
                with urllib.request.urlopen(req, timeout=45) as resp:
                    data = json.loads(resp.read().decode("utf-8"))
                raw = data["candidates"][0]["content"]["parts"][0]["text"].strip()
                if raw.startswith("```"):
                    raw = re.sub(r"^```(?:json)?\s*|\s*```$", "", raw, flags=re.S)
                arr = json.loads(raw)
                if isinstance(arr, list) and len(arr) == len(items) and all(isinstance(x, str) for x in arr):
                    return arr
                last_err = f"Longitud inesperada {len(arr) if isinstance(arr, list) else type(arr)} != {len(items)}"
                print(f"    retry {model} r{rnd+1}: {last_err}", flush=True)
            except urllib.error.HTTPError as e:
                body = ""
                try:
                    body = e.read().decode("utf-8", "ignore")[:100]
                except Exception:
                    pass
                last_err = f"HTTP {e.code} en {model}: {body}"
                print(f"    rotate from {model}: HTTP {e.code}", flush=True)
            except Exception as e:
                last_err = f"{type(e).__name__}: {str(e)[:100]}"
                print(f"    rotate from {model}: {last_err}", flush=True)
        time.sleep(8.0 * (rnd + 1))
    if len(items) > 1 and depth < 4:
        mid = len(items) // 2
        print(f"  [SPLIT] dividiendo lote de {len(items)} en {mid}+{len(items)-mid}...", flush=True)
        return call_gemini_batch(key, items[:mid], context_hint, depth + 1) + call_gemini_batch(
            key, items[mid:], context_hint, depth + 1
        )
    raise RuntimeError(f"Fallo traduciendo lote: {last_err}")


def backup_once(path):
    if not os.path.exists(path + ".before-es"):
        shutil.copy2(path, path + ".before-es")


def load_cache():
    if os.path.exists(CACHE_FILE):
        with open(CACHE_FILE, encoding="utf-8") as fh:
            return json.load(fh)
    return {}


def save_cache(cache):
    with open(CACHE_FILE, "w", encoding="utf-8") as fh:
        json.dump(cache, fh, ensure_ascii=False, indent=2)


def process_xml(rel_path, tag_name, context_hint, key, cache, force_english_file=False, dry_run=False):
    full = os.path.join(LSPDFR, rel_path)
    backup_once(full)
    with open(full, "rb") as fh:
        raw = fh.read()
    has_bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig" if has_bom else "utf-8")

    # Recolectar textos únicos dentro de <tag_name ...>...</tag_name>
    pat = re.compile(rf"(<{tag_name}\b[^>]*>)([^<>]+)(</{tag_name}>)")
    todo = []
    seen = set()
    for m in pat.finditer(text):
        val = m.group(2).strip()
        if not val or val in seen:
            continue
        if needs_translation(val, force_english_file=force_english_file):
            seen.add(val)
            if val not in cache:
                todo.append(val)

    print(f"[XML] {rel_path} (<{tag_name}>): únicos a traducir={len(seen)}, nuevos para API={len(todo)}", flush=True)
    if dry_run:
        return

    batch_size = 55
    batches = [todo[i:i + batch_size] for i in range(0, len(todo), batch_size)]
    if batches:
        done = 0
        for b in batches:
            translated = call_gemini_batch(key, b, context_hint)
            for src, dst in zip(b, translated):
                cache[src] = xml_escape(xml_unescape(dst.strip()))
            done += len(b)
            save_cache(cache)
            print(f"  ... lote {done}/{len(todo)}", flush=True)
            time.sleep(1.5)

    applied = 0

    def repl(m):
        nonlocal applied
        open_tag, body, close_tag = m.group(1), m.group(2), m.group(3)
        k = body.strip()
        if k in cache and cache[k]:
            # Conservar indentación/espacios alrededor
            i0 = body.index(k)
            j0 = i0 + len(k)
            applied += 1
            return open_tag + body[:i0] + cache[k] + body[j0:] + close_tag
        return m.group(0)

    new_text = pat.sub(repl, text)
    # Validar XML estricto antes de escribir
    ET.fromstring(new_text.encode("utf-8"))
    with open(full, "wb") as fh:
        if has_bom:
            fh.write(b"\xef\xbb\xbf")
        fh.write(new_text.encode("utf-8"))
    print(f"  -> {rel_path} guardado y validado (XML OK), {applied} etiquetas actualizadas.")


def main():
    dry_run = "--dry-run" in sys.argv
    key = load_gemini_key()
    cache = load_cache()
    targets = [
        (r"PolicingRedefined\Questions.xml", "Answer", "civilian dialogue answers to police street questioning", True),
        (r"PolicingRedefined\TrafficStopQuestions.xml", "Answer", "driver answers during police traffic stop questioning", True),
        (r"NPCIXML\Responses.xml", "Response", "civilian/suspect spoken replies during police traffic stop or street interaction", False),
        (r"NPCIXML\UserResponses.xml", "Response", "pedestrian spoken replies during police interaction", False),
    ]
    for rel, tag, hint, force_en in targets:
        process_xml(rel, tag, hint, key, cache, force_english_file=force_en, dry_run=dry_run)


if __name__ == "__main__":
    main()
