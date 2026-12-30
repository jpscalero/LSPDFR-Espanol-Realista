"""Generador y validador reproducible de ``Plugins/EUP/presetoutfits.ini`` (EcoSystem v6.0.1).

EUPMenu 2.3.0.0 lanza ``System.FormatException`` en ``GetConfigs()`` cuando una seccion no
define la clave obligatoria ``Parachute`` (o cualquier otra clave de prenda) con formato
``int:int``. Este modulo:

* Declara de forma unica los 29 presets espanoles (``Category2=ESPANA``): 16 base + 13 del pack
  ``ES_EUP_Espana_Pack``.
* Regenera de forma idempotente el bloque ``[ES ...]`` completo con cabeceras ASCII (sin tildes)
  y con las 14 claves de prenda + ``Gender`` / ``Category`` / ``Category2`` / ``Category3``.
* Normaliza valores heredados con tres segmentos sin prenda (``Ear=0:0:1`` -> ``0:0``).
* Valida el archivo completo (~762 secciones): todas las claves requeridas existen y todas las
  prendas cumplen ``^\\d+:\\d+$``.

Uso:
    python build/eup_presets.py --validate --ini <ruta>
    python build/eup_presets.py --apply --ini <ruta>
    python build/eup_presets.py --output <ruta> --ini <ruta>
    python build/eup_presets.py --selftest
"""
from __future__ import annotations

import argparse
from pathlib import Path
import re
import sys
import unicodedata

DEFAULT_INI = Path(r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\Plugins\EUP\presetoutfits.ini")

META_KEYS = ("Gender", "Category", "Category2")
CLOTHING_KEYS = (
    "Hat", "Glasses", "Ear", "Watch", "Mask", "Top", "UpperSkin",
    "Decal", "UnderCoat", "Pants", "Shoes", "Accessories", "Armor", "Parachute",
)
SECTION_KEYS = ("Gender", "Category", "Category2", "Category3") + CLOTHING_KEYS
VALUE_RE = re.compile(r"^\d+:\d+$")
LEGACY_THREE_PART_RE = re.compile(r"^0:0:\d+$")

# Definicion declarativa de los 29 presets espanoles de EUP (orden estable de salida).
ES_PRESETS = [
    {
        "name": "ES CNP Seguridad Ciudadana Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP Seguridad Ciudadana",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "194:1", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "57:1",
        "Pants": "36:1", "Shoes": "52:1", "Accessories": "9:1", "Armor": "15:1", "Parachute": "53:1",
    },
    {
        "name": "ES CNP Seguridad Ciudadana Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP Seguridad Ciudadana",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "196:1", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "34:1",
        "Pants": "35:1", "Shoes": "53:1", "Accessories": "9:1", "Armor": "17:1", "Parachute": "53:1",
    },
    {
        "name": "ES CNP UPR Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP UPR",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "201:1", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "57:1",
        "Pants": "36:1", "Shoes": "52:1", "Accessories": "9:1", "Armor": "1:1", "Parachute": "53:1",
    },
    {
        "name": "ES CNP UPR Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP UPR",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "203:1", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "34:1",
        "Pants": "35:1", "Shoes": "53:1", "Accessories": "9:1", "Armor": "1:1", "Parachute": "53:1",
    },
    {
        "name": "ES CNP UIP Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP UIP",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "210:1", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "95:1",
        "Pants": "87:3", "Shoes": "25:1", "Accessories": "9:1", "Armor": "38:1", "Parachute": "64:1",
    },
    {
        "name": "ES CNP UIP Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP UIP",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "226:1", "UpperSkin": "10:1", "Decal": "1:1", "UnderCoat": "102:1",
        "Pants": "90:3", "Shoes": "26:1", "Accessories": "9:1", "Armor": "16:1", "Parachute": "64:1",
    },
    {
        "name": "ES CNP GEO Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP GEO",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "213:1", "UpperSkin": "12:1", "Decal": "1:1", "UnderCoat": "95:1",
        "Pants": "87:3", "Shoes": "25:1", "Accessories": "9:1", "Armor": "38:1", "Parachute": "64:1",
    },
    {
        "name": "ES CNP GEO Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP GEO",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "227:1", "UpperSkin": "10:1", "Decal": "1:1", "UnderCoat": "102:1",
        "Pants": "90:3", "Shoes": "26:1", "Accessories": "9:1", "Armor": "16:1", "Parachute": "64:1",
    },
    {
        "name": "ES Guardia Civil Seguridad Ciudadana Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Seguridad Ciudadana",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "194:3", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "39:2",
        "Pants": "26:1", "Shoes": "52:1", "Accessories": "9:1", "Armor": "14:1", "Parachute": "54:1",
    },
    {
        "name": "ES Guardia Civil Seguridad Ciudadana Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Seguridad Ciudadana",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "196:3", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "52:2",
        "Pants": "42:2", "Shoes": "53:1", "Accessories": "9:1", "Armor": "1:1", "Parachute": "54:1",
    },
    {
        "name": "ES Guardia Civil Trafico Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Trafico",
        "Hat": "18:3", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "194:3", "UpperSkin": "21:1", "Decal": "1:1", "UnderCoat": "39:2",
        "Pants": "33:3", "Shoes": "14:1", "Accessories": "9:1", "Armor": "1:1", "Parachute": "54:1",
    },
    {
        "name": "ES Guardia Civil Trafico Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Trafico",
        "Hat": "18:3", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "196:3", "UpperSkin": "24:1", "Decal": "1:1", "UnderCoat": "52:2",
        "Pants": "32:3", "Shoes": "35:1", "Accessories": "9:1", "Armor": "1:1", "Parachute": "54:1",
    },
    {
        "name": "ES Policia Municipal Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Policia Municipal",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "4:1", "Mask": "102:1",
        "Top": "191:1", "UpperSkin": "12:1", "Decal": "1:1", "UnderCoat": "57:1",
        "Pants": "36:1", "Shoes": "52:1", "Accessories": "9:1", "Armor": "14:1", "Parachute": "53:1",
    },
    {
        "name": "ES Policia Municipal Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Policia Municipal",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "193:1", "UpperSkin": "10:1", "Decal": "1:1", "UnderCoat": "34:1",
        "Pants": "35:1", "Shoes": "53:1", "Accessories": "9:1", "Armor": "15:1", "Parachute": "53:1",
    },
    {
        "name": "ES SAMUR Male",
        "Gender": "Male", "Category": "SUP", "Category2": "ESPANA", "Category3": "ES SAMUR",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "76:8", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "89:1",
        "Pants": "36:1", "Shoes": "52:1", "Accessories": "1:1", "Armor": "1:1", "Parachute": "58:2",
    },
    {
        "name": "ES SAMUR Female",
        "Gender": "Female", "Category": "SUP", "Category2": "ESPANA", "Category3": "ES SAMUR",
        "Hat": "0:0", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "27:8", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "8:1",
        "Pants": "35:1", "Shoes": "53:1", "Accessories": "1:1", "Armor": "1:1", "Parachute": "58:2",
    },
    {
        "name": "ES CNP Cazadora Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP Cazadora",
        "Hat": "136:1", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "326:1", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "180:2",
        "Pants": "11:5", "Shoes": "11:1", "Accessories": "7:1", "Armor": "18:1", "Parachute": "0:0",
    },
    {
        "name": "ES CNP Cazadora Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP Cazadora",
        "Hat": "135:1", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "319:1", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "218:2",
        "Pants": "4:4", "Shoes": "30:1", "Accessories": "7:1", "Armor": "22:1", "Parachute": "0:0",
    },
    {
        "name": "ES CNP Polo Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP Polo",
        "Hat": "136:1", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "312:1", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "54:1",
        "Pants": "87:8", "Shoes": "26:1", "Accessories": "9:1", "Armor": "38:1", "Parachute": "0:0",
    },
    {
        "name": "ES CNP UIP Chaleco Tactico Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP UIP Tactico",
        "Hat": "136:1", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "326:1", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "180:2",
        "Pants": "87:3", "Shoes": "25:1", "Accessories": "9:1", "Armor": "38:1", "Parachute": "0:0",
    },
    {
        "name": "ES CNP GEO Chaleco Tactico Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES CNP GEO Tactico",
        "Hat": "151:1", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "326:1", "UpperSkin": "12:1", "Decal": "1:1", "UnderCoat": "180:2",
        "Pants": "87:3", "Shoes": "25:1", "Accessories": "9:1", "Armor": "38:4", "Parachute": "0:0",
    },
    {
        "name": "ES Guardia Civil Cazadora Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Cazadora",
        "Hat": "136:2", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "326:2", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "180:2",
        "Pants": "26:1", "Shoes": "52:1", "Accessories": "7:1", "Armor": "18:2", "Parachute": "0:0",
    },
    {
        "name": "ES Guardia Civil Cazadora Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Cazadora",
        "Hat": "135:2", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "319:2", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "218:2",
        "Pants": "42:2", "Shoes": "53:1", "Accessories": "7:1", "Armor": "22:2", "Parachute": "0:0",
    },
    {
        "name": "ES Guardia Civil Polo Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Polo",
        "Hat": "136:2", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "312:2", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "54:1",
        "Pants": "87:8", "Shoes": "26:1", "Accessories": "9:1", "Armor": "38:2", "Parachute": "0:0",
    },
    {
        "name": "ES Guardia Civil Trafico Alta Visibilidad Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil Trafico HV",
        "Hat": "18:3", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "326:3", "UpperSkin": "21:1", "Decal": "1:1", "UnderCoat": "180:2",
        "Pants": "33:3", "Shoes": "14:1", "Accessories": "7:1", "Armor": "18:2", "Parachute": "0:0",
    },
    {
        "name": "ES Guardia Civil SEPRONA Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Guardia Civil SEPRONA",
        "Hat": "136:2", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "1:1",
        "Top": "312:2", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "39:2",
        "Pants": "26:1", "Shoes": "52:1", "Accessories": "9:1", "Armor": "1:1", "Parachute": "0:0",
    },
    {
        "name": "ES Policia Municipal Cazadora Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Policia Municipal Cazadora",
        "Hat": "136:3", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "326:4", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "180:2",
        "Pants": "36:1", "Shoes": "52:1", "Accessories": "7:1", "Armor": "38:3", "Parachute": "0:0",
    },
    {
        "name": "ES Policia Municipal Cazadora Female",
        "Gender": "Female", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Policia Municipal Cazadora",
        "Hat": "135:3", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "319:4", "UpperSkin": "4:1", "Decal": "1:1", "UnderCoat": "218:2",
        "Pants": "35:1", "Shoes": "53:1", "Accessories": "7:1", "Armor": "22:3", "Parachute": "0:0",
    },
    {
        "name": "ES Policia Municipal Polo Male",
        "Gender": "Male", "Category": "EUP", "Category2": "ESPANA", "Category3": "ES Policia Municipal Polo",
        "Hat": "136:3", "Glasses": "0:0", "Ear": "0:0", "Watch": "0:0", "Mask": "102:1",
        "Top": "312:3", "UpperSkin": "5:1", "Decal": "1:1", "UnderCoat": "54:1",
        "Pants": "36:1", "Shoes": "52:1", "Accessories": "9:1", "Armor": "38:3", "Parachute": "0:0",
    },
]


def ascii_name(name: str) -> str:
    """Convierte cabeceras con tildes (Tactico, etc.) a ASCII sin tocar el resto del texto."""
    normalized = unicodedata.normalize("NFKD", name)
    return normalized.encode("ascii", "ignore").decode("ascii")


def parse_sections(text: str):
    """Devuelve (preambulo, secciones) con name/lines/kv; conserva el orden original."""
    preamble = []
    sections = []
    current = None
    for raw in text.splitlines():
        stripped = raw.strip()
        if stripped.startswith("[") and stripped.endswith("]") and len(stripped) > 2:
            if current is not None:
                sections.append(current)
            current = {"name": stripped[1:-1].strip(), "lines": [], "kv": {}}
        elif current is None:
            preamble.append(raw)
        else:
            current["lines"].append(raw)
            if "=" in raw and not stripped.startswith(";"):
                key, value = raw.split("=", 1)
                current["kv"][key.strip()] = value.strip()
    if current is not None:
        sections.append(current)
    return preamble, sections


def render_es_section(preset: dict) -> list[str]:
    lines = ["[" + preset["name"] + "]"]
    for key in SECTION_KEYS:
        lines.append(key + "=" + preset[key])
    return lines


def generate(text: str) -> str:
    """Regenera el INI completo: normaliza cabeceras/valores heredados y reescribe los 29 [ES ...]."""
    newline = "\r\n" if "\r\n" in text else "\n"
    preamble, sections = parse_sections(text)
    blocks: list[list[str]] = []
    for section in sections:
        kv = section["kv"]
        if kv.get("Category2") == "ESPANA":
            continue  # se regenera desde ES_PRESETS al final
        name = ascii_name(section["name"])
        body: list[str] = []
        for raw in section["lines"]:
            if "=" in raw and not raw.strip().startswith(";"):
                key, value = raw.split("=", 1)
                key_s = key.strip()
                val_s = value.strip()
                if key_s in CLOTHING_KEYS and LEGACY_THREE_PART_RE.match(val_s):
                    raw = key.rstrip() + "=" + "0:0"
            body.append(raw.rstrip())
        while body and not body[-1].strip():
            body.pop()
        blocks.append(["[" + name + "]"] + body)
    for preset in ES_PRESETS:
        blocks.append(render_es_section(preset))

    out_lines: list[str] = []
    for raw in preamble:
        if raw.strip():
            out_lines.append(raw.rstrip())
    if out_lines:
        out_lines.append("")
    for index, block in enumerate(blocks):
        if index:
            out_lines.append("")
        out_lines.extend(block)
    return newline.join(out_lines) + newline


def validate(text: str, min_sections: int = 100) -> list[str]:
    """Valida el esquema completo de presetoutfits.ini. Devuelve lista de errores (vacia = OK)."""
    errors: list[str] = []
    _, sections = parse_sections(text)
    if len(sections) < min_sections:
        errors.append(f"INI demasiado pequeno: {len(sections)} secciones (minimo {min_sections})")
    seen = set()
    for section in sections:
        name = section["name"]
        label = "[" + name + "]"
        if not name.isascii():
            errors.append(f"{label} cabecera con caracteres no ASCII")
        if name.lower() in seen:
            errors.append(f"{label} seccion duplicada")
        seen.add(name.lower())
        kv = section["kv"]
        for key in META_KEYS + CLOTHING_KEYS:
            if key not in kv or kv[key] == "":
                errors.append(f"{label} falta {key}=")
        if "Gender" in kv and kv["Gender"] not in ("Male", "Female"):
            errors.append(f"{label} Gender invalido: {kv['Gender']}")
        if "Category" in kv and not kv["Category"]:
            errors.append(f"{label} Category vacio")
        if "Category2" in kv and not kv["Category2"]:
            errors.append(f"{label} Category2 vacio")
        for key in CLOTHING_KEYS:
            value = kv.get(key)
            if value is not None and value != "" and not VALUE_RE.match(value):
                errors.append(f"{label} {key}={value} no cumple int:int")

    expected = {preset["name"]: preset for preset in ES_PRESETS}
    es_sections = [s for s in sections if s["kv"].get("Category2") == "ESPANA"]
    es_names = [s["name"] for s in es_sections]
    if len(es_sections) != len(expected):
        errors.append(f"Se esperaban {len(expected)} presets ESPANA y hay {len(es_sections)}")
    for section in es_sections:
        name = section["name"]
        preset = expected.get(name)
        if preset is None:
            errors.append(f"[{name}] preset ESPANA no declarado en eup_presets.py")
            continue
        for key in SECTION_KEYS:
            if section["kv"].get(key) != preset[key]:
                errors.append(f"[{name}] {key}={section['kv'].get(key)} difiere del declarado {preset[key]}")
    for name in expected:
        if name not in es_names:
            errors.append(f"Falta preset EUP [{name}]")
    return errors


def read_ini_text(path: Path) -> str:
    """Lee sin traducir finales de linea para conservar CRLF/BOM del INI original."""
    return path.read_bytes().decode("utf-8-sig", errors="replace")


def min_sections_for(text: str) -> int:
    """Exige el tamano real en archivos completos y solo los 29 presets en fixtures sinteticos."""
    return 100 if len(parse_sections(text)[1]) > 100 else len(ES_PRESETS) + 1


def apply_file(ini: Path, output: Path | None = None, in_place: bool = False) -> tuple[int, int]:
    text = read_ini_text(ini)
    generated = generate(text)
    errors = validate(generated, min_sections=min_sections_for(text))
    if errors:
        raise ValueError("presetoutfits.ini generado invalido: " + "; ".join(errors[:8]))
    target = ini if in_place else output
    if target is None:
        return len(ES_PRESETS), len(generated.splitlines())
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(generated.encode("utf-8"))
    return len(ES_PRESETS), len(generated.splitlines())


def selftest() -> int:
    assert len(ES_PRESETS) == 29, "deben declararse 29 presets ESPANA"
    names = [p["name"] for p in ES_PRESETS]
    assert len(set(names)) == 29, "nombres de preset duplicados"
    for preset in ES_PRESETS:
        assert preset["name"].isascii(), preset["name"]
        assert preset["Category2"] == "ESPANA"
        assert preset["Gender"] in ("Male", "Female")
        for key in CLOTHING_KEYS:
            assert VALUE_RE.match(preset[key]), (preset["name"], key, preset.get(key))

    legacy = """[Female LSSD SAR Tech]
Gender=Female
Category=EUP
Category2=LSSD
Category3=Specialised Units
Hat=89:7
Glasses=14:1
Ear=0:0:1
Watch=0:0
Mask=1:1
Top=144:1
UpperSkin=4:1
Decal=1:1
UnderCoat=8:1
Pants=35:1
Shoes=53:1
Accessories=1:1
Armor=2:1
Parachute=10:1

[ES CNP UIP Chaleco T\u00e1ctico Male]
Gender=Male
Category=EUP
Category2=ESPANA
Category3=ES CNP UIP Tactico
Hat=136:1
Glasses=0:0
Ear=0:0
Watch=0:0
Mask=102:1
Top=326:1
UpperSkin=5:1
Decal=1:1
UnderCoat=180:2
Pants=87:3
Shoes=25:1
Accessories=9:1
Armor=38:1
"""
    generated = generate(legacy)
    errors = validate(generated, min_sections=len(ES_PRESETS) + 1)
    assert not errors, errors
    assert "[ES CNP UIP Chaleco Tactico Male]" in generated
    assert "T\u00e1ctico" not in generated
    assert "Ear=0:0:1" not in generated
    assert "Ear=0:0" in generated
    assert generated.count("Parachute=") == len(ES_PRESETS) + 1
    assert generate(generated) == generated, "generate no es idempotente"

    corrupt = generated.replace("Parachute=10:1", "Parachute=malo")
    corrupt_errors = validate(corrupt, min_sections=len(ES_PRESETS) + 1)
    assert any("Parachute" in e for e in corrupt_errors), corrupt_errors
    missing = "\n".join(line for line in generated.splitlines() if not line.startswith("Parachute=10:1")) + "\n"
    missing_errors = validate(missing, min_sections=len(ES_PRESETS) + 1)
    assert any("Parachute" in e for e in missing_errors), missing_errors
    accent_errors = validate(generated.replace("[ES CNP Polo Male]", "[ES CNP P\u00f3lo Male]"), min_sections=len(ES_PRESETS) + 1)
    assert any("ASCII" in e or "Falta preset" in e for e in accent_errors), accent_errors
    print("SELFTEST OK: 29 presets ESPANA, 14 prendas int:int, Parachute obligatorio y cabeceras ASCII")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Generador y validador de presetoutfits.ini (EcoSystem v6.0.1)")
    parser.add_argument("--ini", type=Path, default=DEFAULT_INI)
    parser.add_argument("--validate", action="store_true")
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--selftest", action="store_true")
    args = parser.parse_args(argv)

    if args.selftest:
        return selftest()
    if args.apply or args.output:
        if not args.ini.is_file():
            print(f"ERROR: no existe {args.ini}", file=sys.stderr)
            return 2
        count, lines = apply_file(args.ini, output=args.output, in_place=args.apply)
        print(f"EUP PRESETS OK: {count} presets ESPANA, {lines} lineas -> {args.output or args.ini}")
        return 0
    if not args.ini.is_file():
        print(f"ERROR: no existe {args.ini}", file=sys.stderr)
        return 2
    text = read_ini_text(args.ini)
    errors = validate(text, min_sections=min_sections_for(text))
    if errors:
        for error in errors[:40]:
            print("ERROR", error)
        print(f"presetoutfits.ini INVALIDO: {len(errors)} error(es)")
        return 1
    _, sections = parse_sections(text)
    print(f"presetoutfits.ini VALIDO: {len(sections)} secciones, {len(ES_PRESETS)} presets ESPANA")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
