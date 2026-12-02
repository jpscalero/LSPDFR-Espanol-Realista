# -*- coding: utf-8 -*-
import os
import sys
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
QA_TOOLS = os.path.join(ROOT, "tools", "qa")
LEGACY_TOOLS = os.path.join(ROOT, "tools", "audio", "legacy")
GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
HAS_GTAV = (
    os.path.isdir(os.path.join(GTA, "lspdfr", "audio", "scanner"))
    and os.path.isfile(os.path.join(GTA, "plugins", "LSPDFR", "ComunicacionTacticaES.dll"))
    and os.path.isdir(os.path.join(GTA, "_backup_audio_en_2026-11-30"))
)

_pylibs = os.environ.get("PYLIBS_DIR", "")
for _p in (_pylibs, QA_TOOLS, LEGACY_TOOLS):
    if _p and os.path.isdir(_p) and _p not in sys.path:
        sys.path.insert(0, _p)


@unittest.skipUnless(HAS_GTAV, "Solo se ejecuta cuando existe una instalacion local completa de GTA V + LSPDFR")
class TestGtaVLiveIntegration(unittest.TestCase):
    def test_auditoria_integral_final_passes(self):
        import auditoria_integral_final as AIF
        rc = AIF.main()
        self.assertEqual(rc, 0)

    def test_verificar_realismo_final_0000_passes(self):
        import verificar_realismo_final as VRF
        rc = VRF.main()
        self.assertEqual(rc, 0)

    def test_compiled_dist_dll_matches_live_dll_when_present(self):
        dist_dll = os.path.join(ROOT, "dist", "ComunicacionTacticaES.dll")
        live_dll = os.path.join(GTA, "plugins", "LSPDFR", "ComunicacionTacticaES.dll")
        if not os.path.isfile(dist_dll):
            self.skipTest("dist/ComunicacionTacticaES.dll no compilado aun en esta maquina")
        with open(dist_dll, "rb") as f1, open(live_dll, "rb") as f2:
            b1, b2 = f1.read(), f2.read()
        self.assertTrue(b1.startswith(b"MZ") and b2.startswith(b"MZ"))
        self.assertEqual(len(b1), len(b2), "Tamano del DLL en dist/ difiere del DLL instalado en GTA V")
        self.assertIn(b"ComunicacionTacticaES.dll", b2)


if __name__ == "__main__":
    unittest.main()
