# -*- coding: utf-8 -*-
import os
import re
import string
import sys
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
AUDIO_TOOLS = os.path.join(ROOT, "tools", "audio")
if AUDIO_TOOLS not in sys.path:
    sys.path.insert(0, AUDIO_TOOLS)

import phonetic_map_es as PM  # noqa: E402


class TestPhoneticMap(unittest.TestCase):
    def test_nato_and_letters_complete_a_to_z(self):
        expected = set(string.ascii_uppercase)
        self.assertEqual(set(PM.NATO_ES.keys()), expected)
        self.assertEqual(set(PM.LETTERS_ES.keys()), expected)
        for ch in expected:
            self.assertTrue(PM.NATO_ES[ch].strip(), f"NATO_ES vacio en {ch}")
            self.assertTrue(PM.LETTERS_ES[ch].strip(), f"LETTERS_ES vacio en {ch}")

    def test_lapd_units_key_mappings(self):
        self.assertEqual(PM.LAPD_UNITS.get("AIR"), "Ángel")
        self.assertEqual(PM.LAPD_UNITS.get("LINCOLN"), "Lincoln")
        self.assertEqual(PM.LAPD_UNITS.get("ADAM"), "Adam")
        self.assertGreaterEqual(len(PM.LAPD_UNITS), 25)

    def test_street_text_translates_types_cleanly(self):
        cases = {
            "STREET_VINEWOOD_BOULEVARD": "bulevar",
            "STREET_NORTH_ROCKFORD_DRIVE": "paseo",
            "STREET_GREAT_OCEAN_HIGHWAY": "carretera",
            "STREET_ELGIN_AVENUE": "avenida",
            "STREET_POWER_STREET": "calle",
        }
        forbidden_raw_types = re.compile(r"\b(BOULEVARD|DRIVE|HIGHWAY|AVENUE|STREET|FREEWAY)\b")
        for key, expected_word in cases.items():
            txt = PM.street_text(key)
            self.assertIsNotNone(txt, f"street_text devolvio None para {key}")
            self.assertIn(expected_word, txt.lower())
            self.assertIsNone(forbidden_raw_types.search(txt), f"Tipo de via sin traducir en {key}: {txt}")

    def test_area_text_and_dictionaries_no_empty_or_regionalisms(self):
        bad_terms = re.compile(r"\b(vosotros|carné|salpicadero)\b", re.I)
        self.assertEqual(PM.area_text("AREA_MISSION_ROW"), "Míshon Rou")
        self.assertEqual(PM.area_text("AREA_SANDY_SHORES"), "Sándi Shors")
        for mapping in (PM.STREET_EXACT, PM.AREA_EXACT, PM.CAR_MODELS_EXTRA):
            for k, v in mapping.items():
                self.assertTrue(v.strip(), f"Valor vacio en {k}")
                self.assertIsNone(bad_terms.search(v), f"Modismo prohibido en {k}: {v}")

    def test_exported_markdown_table_coverage(self):
        md_path = os.path.join(ROOT, "docs", "TABLA_FONETICA_ES.md")
        self.assertTrue(os.path.isfile(md_path))
        with open(md_path, encoding="utf-8") as fh:
            txt = fh.read()
        streets = re.findall(r"^\|\s*`STREET_[^`]+`\s*\|", txt, flags=re.M)
        areas = re.findall(r"^\|\s*`AREA_[^`]+`\s*\|", txt, flags=re.M)
        self.assertGreaterEqual(len(streets), 300)
        self.assertGreaterEqual(len(areas), 100)


if __name__ == "__main__":
    unittest.main()
