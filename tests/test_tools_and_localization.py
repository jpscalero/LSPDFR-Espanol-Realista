# -*- coding: utf-8 -*-
import os
import re
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
LOC_TOOLS = os.path.join(ROOT, "tools", "localization")
AUDIO_TOOLS = os.path.join(ROOT, "tools", "audio")
LEGACY_TOOLS = os.path.join(AUDIO_TOOLS, "legacy")

for _p in (LOC_TOOLS, AUDIO_TOOLS, LEGACY_TOOLS):
    if _p not in sys.path:
        sys.path.insert(0, _p)

import fix_texts_and_configs as FIX  # noqa: E402
import sync_partners_radio_es as SYNC  # noqa: E402
import translate_pr_items_es as PR_ITEMS  # noqa: E402
import translate_xml_dialogues as TX_XML  # noqa: E402
import enrich_grammar_police_es as ENRICH_GP  # noqa: E402


class TestToolsAndLocalization(unittest.TestCase):
    def test_legacy_helper_render_sapi_exists_and_safe(self):
        ps1 = os.path.join(LEGACY_TOOLS, "render_sapi.ps1")
        self.assertTrue(os.path.isfile(ps1), "Falta helper render_sapi.ps1 en tools/audio/legacy")
        with open(ps1, encoding="utf-8") as fh:
            txt = fh.read()
        self.assertIn("System.Speech.Synthesis.SpeechSynthesizer", txt)

    def test_phonetic_map_export_points_to_docs(self):
        pm_py = os.path.join(AUDIO_TOOLS, "phonetic_map_es.py")
        with open(pm_py, encoding="utf-8") as fh:
            txt = fh.read()
        self.assertIn('"docs", "TABLA_FONETICA_ES.md"', txt)

    def test_fix_texts_quota_intervals_match_template(self):
        fix_py = os.path.join(LOC_TOOLS, "fix_texts_and_configs.py")
        with open(fix_py, encoding="utf-8") as fh:
            txt = fh.read()
        self.assertIn('"RadioChatterMinSeconds": "320"', txt)
        self.assertIn('"RadioChatterMaxSeconds": "560"', txt)
        self.assertIn('"RadioConversationMinSeconds": "240"', txt)
        self.assertIn('"RadioConversationMaxSeconds": "440"', txt)

    def test_fix_texts_ini_replacement_preserves_bom_and_backups(self):
        with tempfile.TemporaryDirectory() as tmp:
            p = os.path.join(tmp, "Localization.ini")
            original = "\ufeff[General]\r\nKeyOne=carné\r\nKeyTwo=driver license\r\n"
            with open(p, "wb") as fh:
                fh.write(original.encode("utf-8"))
            FIX.replace_ini_values(
                p,
                {"KeyTwo": "licencia de conducir"},
                [(r"\bcarné\b", "licencia de conducir")],
                dry_run=False,
            )
            self.assertTrue(os.path.isfile(p + ".before-es"))
            with open(p, "rb") as fh:
                out_raw = fh.read()
            self.assertTrue(out_raw.startswith(b"\xef\xbb\xbf"), "No preservo UTF-8 BOM")
            decoded = out_raw.decode("utf-8-sig")
            self.assertIn("KeyOne=licencia de conducir", decoded)
            self.assertIn("KeyTwo=licencia de conducir", decoded)

    def test_sync_partners_deduplicates_and_cleans_idioms(self):
        sample_xml = (
            '<?xml version="1.0" encoding="utf-8"?>\n'
            '<RadioCommands>\n'
            '  <Intent id="a">\n'
            '    <Aliases>\n'
            '      <Alias>vamos a por café</Alias>\n'
            '      <Alias>vamos por café</Alias>\n'
            '    </Aliases>\n'
            '    <Replies><Reply>Ya me he tomado uno.</Reply></Replies>\n'
            '  </Intent>\n'
            '</RadioCommands>\n'
        ).encode("utf-8")
        cleaned, dup_removed = SYNC.clean_text_and_dedup(sample_xml)
        self.assertEqual(dup_removed, 1)
        text = cleaned.decode("utf-8")
        self.assertIn("Ya me tomé uno.", text)
        self.assertNotIn("vamos a por café", text)
        ET.fromstring(cleaned)

    def test_translate_xml_dialogues_detectors(self):
        self.assertTrue(TX_XML.needs_translation("Sorry officer, nothing in my pocket"))
        self.assertTrue(TX_XML.needs_translation("Mira el salpicadero del coche"))
        self.assertFalse(TX_XML.needs_translation("Todo en orden oficial, aquí tiene mi licencia de conducir."))

    def test_pr_items_and_grammar_police_dictionaries(self):
        self.assertGreater(len(PR_ITEMS.ITEM_MAP), 40)
        for eng, esp in PR_ITEMS.ITEM_MAP.items():
            self.assertTrue(esp.strip(), f"Traduccion vacia para {eng}")
            self.assertIsNone(TX_XML.BAD_MACHINE_PAT.search(esp), f"Modismo en ITEM_MAP: {esp}")
            self.assertIsNone(TX_XML.ENG_DETECT.search(esp), f"Ingles residual en ITEM_MAP: {esp}")
        self.assertEqual(len(ENRICH_GP.ADDITIONS), 19)
        for rel, phrases in ENRICH_GP.ADDITIONS.items():
            self.assertTrue(rel.endswith(".xml"))
            self.assertGreater(len(phrases), 0)


if __name__ == "__main__":
    unittest.main()
