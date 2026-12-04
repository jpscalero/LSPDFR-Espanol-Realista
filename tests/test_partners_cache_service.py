# -*- coding: utf-8 -*-
import json
import os
import sys
import tempfile
import unittest
import wave

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
AUDIO_TOOLS = os.path.join(ROOT, "tools", "audio")
_pylibs = os.environ.get("PYLIBS_DIR", "")
for _p in (_pylibs, AUDIO_TOOLS):
    if _p and os.path.isdir(_p) and _p not in sys.path:
        sys.path.insert(0, _p)

try:
    import numpy as np
    import lspdfr_partners_cache_service as PCS
    HAS_CACHE_DEPS = True
except ImportError:
    HAS_CACHE_DEPS = False


@unittest.skipUnless(HAS_CACHE_DEPS, "Requiere numpy y scipy instalados")
class TestPartnersCacheService(unittest.TestCase):
    def _write_raw_voice_wav(self, path, rate=16000, seconds=1.1):
        n = int(rate * seconds)
        t = np.arange(n) / float(rate)
        env = 0.55 + 0.45 * np.sin(2 * np.pi * 4.2 * t)
        voice = (
            0.55 * np.sin(2 * np.pi * 185.0 * t)
            + 0.30 * np.sin(2 * np.pi * 460.0 * t)
            + 0.20 * np.sin(2 * np.pi * 1250.0 * t)
        )
        arr = np.clip(np.round(env * voice * 8500.0), -32768, 32767).astype("<i2")
        with wave.open(path, "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(rate)
            w.writeframes(arr.tobytes())

    def test_profile_selection_and_text_hash_normalization(self):
        self.assertEqual(PCS.select_dsp_profile("20261202_1200_dispatch.wav"), "DISPATCH_FULL")
        self.assertEqual(PCS.select_dsp_profile("unit_air_01.wav"), "UNIT_AIR")
        self.assertEqual(PCS.select_dsp_profile("ems_med_01.wav"), "EMS_FIRE")
        self.assertEqual(PCS.select_dsp_profile("partner_response.wav"), "UNIT_GROUND")
        self.assertEqual(
            PCS.sha256_text("  Recibido  uno   Lincoln dieciocho "),
            PCS.sha256_text("recibido uno lincoln dieciocho"),
        )

    def test_process_once_caches_by_sha256_backs_up_raw_and_passes_dsp_spec(self):
        with tempfile.TemporaryDirectory() as tmp:
            partners_dir = os.path.join(tmp, "LSPDFR Partners Audio")
            backup_dir = os.path.join(tmp, "_backup_partners_audio_raw_v030")
            os.makedirs(partners_dir, exist_ok=True)

            wav_disp = os.path.join(partners_dir, "20261203_0001_dispatch.wav")
            wav_unit = os.path.join(partners_dir, "20261203_0002_partner.wav")
            self._write_raw_voice_wav(wav_disp, rate=16000)
            self._write_raw_voice_wav(wav_unit, rate=24000)
            raw_disp_sha = PCS.sha256_file(wav_disp)

            svc = PCS.LspdfPartnersCacheService(gta_dir=tmp, partners_dir=partners_dir, backup_dir=backup_dir)
            st1 = svc.process_once()
            self.assertEqual(st1["scanned"], 2)
            self.assertEqual(st1["processed"], 2)
            self.assertEqual(st1["failed"], 0)

            bk_disp = os.path.join(backup_dir, "20261203_0001_dispatch.wav")
            self.assertTrue(os.path.isfile(bk_disp))
            self.assertEqual(PCS.sha256_file(bk_disp), raw_disp_sha)

            m_disp = PCS.measure_wav_metrics(wav_disp)
            self.assertEqual((m_disp["sample_rate"], m_disp["channels"], m_disp["sampwidth"]), (16000, 1, 2))
            self.assertTrue(3000.0 <= m_disp["rms"] <= 9000.0)
            self.assertTrue(8000.0 <= m_disp["peak"] <= 32767.0)

            self.assertTrue(os.path.isfile(svc.index_path))
            with open(svc.index_path, encoding="utf-8") as fh:
                idx = json.load(fh)
            self.assertEqual(idx["version"], "0.3.0")
            self.assertEqual(idx["files"]["20261203_0001_dispatch.wav"]["profile"], "DISPATCH_FULL")
            self.assertEqual(idx["files"]["20261203_0002_partner.wav"]["profile"], "UNIT_GROUND")

            # Segunda pasada idempotente: todo en caché SHA-256 sin reprocesar
            st2 = svc.process_once()
            self.assertEqual(st2["processed"], 0)
            self.assertEqual(st2["skipped_cached"], 2)

    def test_prewarm_phrase_index_parses_custom_xml(self):
        with tempfile.TemporaryDirectory() as tmp:
            partners_dir = os.path.join(tmp, "LSPDFR Partners Audio")
            custom_dir = os.path.join(tmp, "custom_xml")
            os.makedirs(partners_dir, exist_ok=True)
            os.makedirs(custom_dir, exist_ok=True)
            with open(os.path.join(custom_dir, "DispatchPhrases.xml"), "w", encoding="utf-8") as fh:
                fh.write("<DispatchPhrases><PhraseSet id='ack'><Line>Recibido unidad uno Lincoln dieciocho.</Line></PhraseSet></DispatchPhrases>")
            with open(os.path.join(custom_dir, "Commands.xml"), "w", encoding="utf-8") as fh:
                fh.write("<RadioCommands><Intent id='panic'><Aliases><Alias>10 33</Alias></Aliases><Replies><Reply>Trafico de emergencia.</Reply></Replies></Intent></RadioCommands>")

            svc = PCS.LspdfPartnersCacheService(gta_dir=tmp, partners_dir=partners_dir)
            count, sources = svc.prewarm_phrase_index(custom_radio_dir=custom_dir)
            self.assertEqual(count, 3)
            self.assertIn("DispatchPhrases.xml", sources)
            self.assertIn("Commands.xml", sources)
            self.assertTrue(os.path.isfile(svc.text_cache_path))

            # Verificar guardia ante WAV no 16-bit antes de leer_mono
            bad_wav = os.path.join(partners_dir, "bad_8bit.wav")
            with wave.open(bad_wav, "wb") as w:
                w.setnchannels(1)
                w.setsampwidth(1)
                w.setframerate(16000)
                w.writeframes(b"\x80" * 400)
            st_bad = svc.process_once()
            self.assertEqual(st_bad["failed"], 1)

    def test_prewarm_creates_dir_handles_bad_xml_and_binds_wavs(self):
        from unittest import mock

        with tempfile.TemporaryDirectory() as tmp:
            partners_dir = os.path.join(tmp, "MissingPartnersAudioYet")
            custom_dir = os.path.join(tmp, "custom_xml")
            os.makedirs(custom_dir, exist_ok=True)
            phrase = "Central recibido en camino"
            phrase_hash = PCS.sha256_text(phrase)
            os.makedirs(partners_dir, exist_ok=True)
            hash_wav = os.path.join(partners_dir, f"{phrase_hash[:16]}_dispatch.wav")
            self._write_raw_voice_wav(hash_wav, rate=16000)

            with open(os.path.join(custom_dir, "DispatchPhrases.xml"), "w", encoding="utf-8") as fh:
                fh.write(f"<DispatchPhrases><Line>{phrase}</Line></DispatchPhrases>")
            with open(os.path.join(custom_dir, "Commands.xml"), "w", encoding="utf-8") as fh:
                fh.write("<BrokenXML><unclosed>")

            svc = PCS.LspdfPartnersCacheService(gta_dir=tmp, partners_dir=partners_dir)
            count, sources = svc.prewarm_phrase_index(custom_radio_dir=custom_dir)
            self.assertEqual(count, 1)
            self.assertEqual(sources, ["DispatchPhrases.xml"])
            self.assertEqual(svc.resolve_cached_phrase(phrase), hash_wav)

            svc.bind_phrase_wav("Codigo cuatro limpio", hash_wav)
            self.assertEqual(svc.resolve_cached_phrase("codigo   cuatro limpio"), hash_wav)

            # Locked / PermissionError during process_once(wait_stable=True) must increment failed cleanly, never raise
            locked_wav = os.path.join(partners_dir, "locked_item.wav")
            self._write_raw_voice_wav(locked_wav, rate=16000)
            orig_sha = PCS.sha256_file
            def fake_sha(p):
                if p.endswith("locked_item.wav"):
                    raise PermissionError("Simulated OS file lock")
                return orig_sha(p)

            with mock.patch.object(PCS, "sha256_file", side_effect=fake_sha):
                st_lock = svc.process_once(wait_stable=True)
            self.assertGreaterEqual(st_lock["failed"], 1)


if __name__ == "__main__":
    unittest.main()
