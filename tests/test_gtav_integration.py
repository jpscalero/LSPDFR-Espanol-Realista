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

    def test_all_16_voice_sets_cover_scanner_union(self):
        # LSPDFR pide la frase dentro de la carpeta de voz del oficial. Si falta,
        # cae a una voz aleatoria (puede mezclar inglés y español). Cada carpeta
        # debe cubrir la unión completa de frases del scanner.
        import wave
        import numpy as np

        scanner = os.path.join(GTA, "lspdfr", "audio", "scanner")
        en_scanner = os.path.join(GTA, "_backup_audio_en_2026-11-30", "scanner")
        folders = sorted(
            d for d in os.listdir(scanner)
            if d.startswith("s_") and os.path.isdir(os.path.join(scanner, d))
        )
        self.assertEqual(len(folders), 16, "Se esperaban 16 carpetas de voz de oficial")
        union = set()
        for folder in folders:
            union |= {
                f for f in os.listdir(os.path.join(scanner, folder))
                if f.lower().endswith(".wav")
            }
        self.assertGreaterEqual(len(union), 44, "La unión de frases es demasiado corta")
        checked = 0
        for folder in folders:
            for fn in sorted(union):
                p = os.path.join(scanner, folder, fn)
                self.assertTrue(os.path.isfile(p), "Falta %s/%s" % (folder, fn))
                # Rate de referencia: inglés para la misma ruta o una variante hermana.
                ref_rate = 24000
                en = os.path.join(en_scanner, folder, fn)
                if os.path.isfile(en):
                    with wave.open(en, "rb") as we:
                        ref_rate = we.getframerate()
                else:
                    for other in folders:
                        sib = os.path.join(scanner, other, fn)
                        if os.path.isfile(sib):
                            with wave.open(sib, "rb") as ws:
                                ref_rate = ws.getframerate()
                            break
                with wave.open(p, "rb") as w:
                    rate, ch, n, sw = w.getframerate(), w.getnchannels(), w.getnframes(), w.getsampwidth()
                    a = np.frombuffer(w.readframes(n), dtype="<i2").astype(np.float64)
                # El respaldo inglés puede tener 16001 Hz; el pack usa 16000.
                # Tolerancia de ±4 Hz, la misma que audio_dsp_v3.rate_estandar.
                self.assertEqual((ch, sw), (1, 2), "Formato incorrecto en %s" % p)
                self.assertLessEqual(
                    abs(rate - ref_rate), 4,
                    "Rate %d incompatible con referencia %d en %s" % (rate, ref_rate, p),
                )
                rms = float(np.sqrt(np.mean(a * a)))
                self.assertTrue(3000 <= rms <= 9000, "RMS %.0f fuera de rango en %s" % (rms, p))
                nz = np.flatnonzero(np.abs(a) >= 200)
                self.assertTrue(len(nz) > 0, "Audio vacío en %s" % p)
                lead, tail = nz[0] / float(rate), (len(a) - 1 - nz[-1]) / float(rate)
                self.assertTrue(0.004 <= lead <= 0.120, "Silencio inicial %.1f ms en %s" % (lead * 1000, p))
                self.assertTrue(0.004 <= tail <= 0.120, "Silencio final %.1f ms en %s" % (tail * 1000, p))
                checked += 1
        self.assertEqual(checked, len(folders) * len(union))

    def test_outfits_variations_have_name_and_gender(self):
        # LSPDFR avisa "No name"/"No gender" si una variación no tiene
        # <ScriptName> o <Gender>; sin nombre no puede seleccionarla.
        import xml.etree.ElementTree as ET

        for rel in ("outfits.xml", "cop_presets_outfits.xml"):
            p = os.path.join(GTA, "lspdfr", "data", rel)
            root = ET.parse(p).getroot()
            missing = []
            dupes = []
            for outfit in root.findall("Outfit"):
                osn = outfit.findtext("ScriptName", "?")
                seen = set()
                for variation in outfit.findall("Variations/Variation"):
                    sn = variation.findtext("ScriptName")
                    gender = variation.findtext("Gender")
                    if not sn or not gender:
                        missing.append((osn, variation.findtext("Name"), bool(sn), bool(gender)))
                    elif sn in seen:
                        dupes.append((osn, sn))
                    else:
                        seen.add(sn)
            self.assertEqual(missing, [], "%s: variaciones incompletas %r" % (rel, missing[:5]))
            self.assertEqual(dupes, [], "%s: ScriptName duplicado %r" % (rel, dupes[:5]))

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
