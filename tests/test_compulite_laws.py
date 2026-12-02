# -*- coding: utf-8 -*-
import configparser
import os
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
COMPULITE_DIR = os.path.join(ROOT, "localization", "CompuLite")


class TestCompuLiteUSLaws(unittest.TestCase):
    def test_charges_xml_schema_coverage_and_legal_constraints(self):
        path = os.path.join(COMPULITE_DIR, "Charges.xml")
        self.assertTrue(os.path.isfile(path), "Falta localization/CompuLite/Charges.xml")

        root = ET.parse(path).getroot()
        self.assertEqual(root.tag, "CompuLiteCharges")

        groups = root.findall("ChargeGroup")
        self.assertGreaterEqual(len(groups), 13)

        seen_names = set()
        prefixes = set()
        total_charges = 0

        for grp in groups:
            grp_name = (grp.attrib.get("name") or "").strip()
            self.assertTrue(grp_name, "ChargeGroup sin atributo name")
            for ch in grp.findall("Charge"):
                total_charges += 1
                a = ch.attrib
                name = (a.get("name") or "").strip()
                self.assertTrue(name, f"Charge sin name en {grp_name}")
                norm = name.lower()
                self.assertNotIn(norm, seen_names, f"Cargo duplicado en Charges.xml: {name}")
                seen_names.add(norm)

                m = re.match(r"^(PC|VC|HS|BP|FGC|HNC|PRC|18 USC|21 USC|26 USC|49 USC|8 USC)\b", name)
                self.assertIsNotNone(m, f"Cargo sin codigo estatutario EE.UU. claro: {name}")
                prefixes.add(m.group(1))

                # CompuLite no permite mezclar fine y fine_k ni months y years
                self.assertFalse("fine" in a and "fine_k" in a, f"Mezcla fine/fine_k en {name}")
                has_months = "min_months" in a or "max_months" in a
                has_years = "min_years" in a or "max_years" in a
                self.assertFalse(has_months and has_years, f"Mezcla months/years en {name}")

                is_traffic = a.get("traffic") == "true"
                for traffic_attr in ("susp_chance", "min_susp", "max_susp", "revoke_chance"):
                    if traffic_attr in a:
                        self.assertTrue(is_traffic, f"{traffic_attr} sin traffic='true' en {name}")

                for pct_attr in ("susp_chance", "revoke_chance", "probation_chance"):
                    if pct_attr in a:
                        val = int(a[pct_attr])
                        self.assertTrue(0 <= val <= 100, f"{pct_attr} fuera de 0..100 en {name}")

                if "min_months" in a and "max_months" in a:
                    self.assertLessEqual(int(a["min_months"]), int(a["max_months"]), name)
                if "min_years" in a and "max_years" in a and a["max_years"] != "life":
                    self.assertLessEqual(int(a["min_years"]), int(a["max_years"]), name)
                if "min_susp" in a and "max_susp" in a:
                    self.assertLessEqual(int(a["min_susp"]), int(a["max_susp"]), name)

        self.assertGreaterEqual(total_charges, 210)
        for req in ("VC", "PC", "HS", "BP", "FGC", "HNC", "PRC", "18 USC", "21 USC", "26 USC", "49 USC", "8 USC"):
            self.assertIn(req, prefixes, f"Falta familia legal {req} en Charges.xml")

    def test_citations_xml_schema_coverage_and_bail_fines(self):
        path = os.path.join(COMPULITE_DIR, "Citations.xml")
        self.assertTrue(os.path.isfile(path), "Falta localization/CompuLite/Citations.xml")

        root = ET.parse(path).getroot()
        self.assertEqual(root.tag, "CompuLiteCitations")

        groups = root.findall("CitationGroup")
        self.assertGreaterEqual(len(groups), 7)

        seen_names = set()
        total_citations = 0
        arrestable_count = 0

        for grp in groups:
            grp_name = (grp.attrib.get("name") or "").strip()
            self.assertTrue(grp_name, "CitationGroup sin atributo name")
            for cit in grp.findall("Citation"):
                total_citations += 1
                a = cit.attrib
                name = (a.get("name") or "").strip()
                self.assertTrue(name, f"Citation sin name en {grp_name}")
                norm = name.lower()
                self.assertNotIn(norm, seen_names, f"Citacion duplicada en Citations.xml: {name}")
                seen_names.add(norm)

                self.assertRegex(name, r"^(VC|PC|HS|BP|FGC|HNC)\b", f"Citacion sin codigo estatutario: {name}")
                fine = int(a["fine"])
                self.assertGreater(fine, 0, f"Multa invalida en {name}")

                if "arrestable" in a:
                    self.assertIn(a["arrestable"], ("true", "false"), name)
                    if a["arrestable"] == "true":
                        arrestable_count += 1

        self.assertGreaterEqual(total_citations, 120)
        self.assertGreaterEqual(arrestable_count, 10)

    def test_compulite_localization_ini_spanish_charset(self):
        path = os.path.join(COMPULITE_DIR, "Localization.ini")
        self.assertTrue(os.path.isfile(path), "Falta localization/CompuLite/Localization.ini")
        with open(path, encoding="utf-8-sig") as fh:
            lines = [ln for ln in fh if not ln.lstrip().startswith("//")]
        cp = configparser.ConfigParser(interpolation=None)
        cp.read_string("".join(lines))
        self.assertEqual(cp.get("Main", "CharacterSet"), "spanish")
        self.assertEqual(cp.get("Common", "CourtName"), "Tribunal de San Andreas")


if __name__ == "__main__":
    unittest.main()
