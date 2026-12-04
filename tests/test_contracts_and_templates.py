# -*- coding: utf-8 -*-
import ast
import configparser
import os
import re
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))


class TestContractsAndTemplates(unittest.TestCase):
    def test_tactica_wav_clips_match_csharp_references_100_percent(self):
        build_py = os.path.join(ROOT, "tools", "audio", "build_tactica_audio_es.py")
        with open(build_py, encoding="utf-8") as fh:
            tree = ast.parse(fh.read(), filename=build_py)
        clip_names = []
        for node in tree.body:
            if isinstance(node, ast.Assign):
                for target in node.targets:
                    if isinstance(target, ast.Name) and target.id == "CLIPS":
                        for elt in node.value.elts:
                            self.assertIsInstance(elt, ast.Tuple)
                            fname_node = elt.elts[0]
                            clip_names.append(ast.literal_eval(fname_node))

        self.assertEqual(len(clip_names), len(set(clip_names)), "Hay WAV duplicados en CLIPS")
        self.assertEqual(len(clip_names), 147)

        tl_cs = os.path.join(ROOT, "src", "ComunicacionTacticaES", "TransmissionLibrary.cs")
        with open(tl_cs, encoding="utf-8") as fh:
            tl_src = fh.read()
        cs_refs = set(re.findall(r'"([A-Z0-9_]+\.wav)"', tl_src))

        missing_from_builder = sorted(cs_refs - set(clip_names))
        unused_in_csharp = sorted(set(clip_names) - cs_refs)
        self.assertEqual(missing_from_builder, [], f"WAVs usados en TransmissionLibrary.cs pero ausentes en CLIPS: {missing_from_builder}")
        self.assertEqual(unused_in_csharp, [], f"WAVs en CLIPS sin referencia en TransmissionLibrary.cs: {unused_in_csharp}")

        loc_cs = os.path.join(ROOT, "src", "ComunicacionTacticaES", "LocationResolver.cs")
        with open(loc_cs, encoding="utf-8") as fh:
            loc_src = fh.read()
        for cardinal in ("NORTH", "SOUTH", "EAST", "WEST"):
            self.assertIn(f"DIRECTION_HEADING_{cardinal}_01.wav", loc_src)

    def test_csharp_sources_respect_langversion_5(self):
        cs_dir = os.path.join(ROOT, "src", "ComunicacionTacticaES")
        for fn in sorted(os.listdir(cs_dir)):
            if not fn.endswith(".cs"):
                continue
            with open(os.path.join(cs_dir, fn), encoding="utf-8") as fh:
                src = fh.read()
            self.assertNotIn('$"', src, f"Interpolacion C# 6+ detectada en {fn} (debe ser C# 5)")
            self.assertIn("namespace ComunicacionTacticaES", src, f"Namespace incorrecto en {fn}")

    def test_ini_templates_parse_without_real_secrets(self):
        tmpl_dir = os.path.join(ROOT, "templates", "ini")
        expected_files = [
            "ComunicacionTacticaES.example.ini",
            "DynamicDispatch.example.ini",
            "LSPDFRPartners.example.ini",
            "RadioSettings.example.ini",
        ]
        secret_re = re.compile(r"(AIza[0-9A-Za-z_-]{20,}|gsk_[0-9A-Za-z]{20,}|ghp_[0-9A-Za-z]{20,})")
        for fn in expected_files:
            p = os.path.join(tmpl_dir, fn)
            self.assertTrue(os.path.isfile(p), f"Falta plantilla {fn}")
            with open(p, encoding="utf-8") as fh:
                raw = fh.read()
            self.assertIsNone(secret_re.search(raw), f"Secreto real detectado en {fn}")
            cp = configparser.ConfigParser(interpolation=None)
            cp.read_string(raw)
            self.assertGreater(len(cp.sections()), 0, f"INI sin secciones: {fn}")

        dd_cp = configparser.ConfigParser(interpolation=None)
        dd_cp.read(os.path.join(tmpl_dir, "DynamicDispatch.example.ini"), encoding="utf-8")
        self.assertEqual(dd_cp.get("AI", "GeminiApiKey"), "TU_CLAVE_GEMINI_AQUI")
        self.assertEqual(dd_cp.get("AI", "GroqApiKey"), "TU_CLAVE_GROQ_AQUI")
        self.assertEqual(dd_cp.get("SpeechRecognition", "Language"), "es-ES")

        rs_cp = configparser.ConfigParser(interpolation=None)
        rs_cp.read(os.path.join(tmpl_dir, "RadioSettings.example.ini"), encoding="utf-8")
        self.assertEqual(rs_cp.get("Gemini", "GeminiApiKey"), "TU_CLAVE_GEMINI_AQUI")
        self.assertEqual(rs_cp.get("Radio", "RadioChatterMinSeconds"), "320")
        self.assertEqual(rs_cp.get("Radio", "RadioChatterMaxSeconds"), "560")

    def test_csproj_build_ps1_and_ini_keys_stay_in_sync(self):
        cs_dir = os.path.join(ROOT, "src", "ComunicacionTacticaES")
        disk_cs = sorted(fn for fn in os.listdir(cs_dir) if fn.endswith(".cs"))

        with open(os.path.join(cs_dir, "ComunicacionTacticaES.csproj"), encoding="utf-8") as fh:
            csproj_txt = fh.read()
        csproj_cs = sorted(re.findall(r'<Compile Include="([^"]+\.cs)"', csproj_txt))
        self.assertEqual(csproj_cs, disk_cs, "ComunicacionTacticaES.csproj desincronizado de los .cs en disco")

        with open(os.path.join(cs_dir, "build.ps1"), encoding="utf-8") as fh:
            build_txt = fh.read()
        with open(os.path.join(ROOT, "tests", "csharp", "run_csharp_tests.ps1"), encoding="utf-8") as fh:
            cs_test_runner_txt = fh.read()
        for cs_file in disk_cs:
            self.assertIn(cs_file, build_txt, f"Falta {cs_file} en build.ps1")
            self.assertIn(cs_file, cs_test_runner_txt, f"Falta {cs_file} en run_csharp_tests.ps1")

        ini_cp = configparser.ConfigParser(interpolation=None)
        ini_cp.read(os.path.join(cs_dir, "ComunicacionTacticaES.ini"), encoding="utf-8-sig")
        with open(os.path.join(cs_dir, "Config.cs"), encoding="utf-8") as fh:
            cfg_cs = fh.read()
        for sec in ini_cp.sections():
            for key in ini_cp.options(sec):
                self.assertRegex(
                    cfg_cs,
                    re.compile(rf'"{re.escape(sec)}"\s*,\s*"{re.escape(key)}"', re.I),
                    f"Clave INI [{sec}] {key} no leida en Config.cs",
                )


if __name__ == "__main__":
    unittest.main()
