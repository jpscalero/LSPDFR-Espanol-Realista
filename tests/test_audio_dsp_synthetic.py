# -*- coding: utf-8 -*-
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
    import audio_dsp_v3 as DSP
    HAS_DSP_DEPS = True
except ImportError:
    HAS_DSP_DEPS = False


@unittest.skipUnless(HAS_DSP_DEPS, "Requiere numpy y scipy instalados")
class TestAudioDspSynthetic(unittest.TestCase):
    def _synthetic_voice(self, rate=24000, seconds=1.3):
        n = int(rate * seconds)
        t = np.arange(n) / float(rate)
        env = 0.55 + 0.45 * np.sin(2 * np.pi * 3.8 * t)
        voice = (
            0.50 * np.sin(2 * np.pi * 165.0 * t)
            + 0.35 * np.sin(2 * np.pi * 420.0 * t)
            + 0.25 * np.sin(2 * np.pi * 1150.0 * t)
            + 0.15 * np.sin(2 * np.pi * 2100.0 * t)
        )
        return env * voice * 9000.0

    def _measure_wav(self, path):
        with wave.open(path, "rb") as w:
            r, ch, n, sw = w.getframerate(), w.getnchannels(), w.getnframes(), w.getsampwidth()
            arr = np.frombuffer(w.readframes(n), dtype="<i2").astype(np.float64)
        rms = float(np.sqrt(np.mean(arr * arr)))
        peak = float(np.max(np.abs(arr)))
        nz = np.flatnonzero(np.abs(arr) >= 200.0)
        self.assertGreater(len(nz), 0)
        lead_ms = 1000.0 * int(nz[0]) / r
        tail_ms = 1000.0 * (len(arr) - 1 - int(nz[-1])) / r
        return r, ch, sw, rms, peak, lead_ms, tail_ms

    def test_all_dsp_profiles_meet_0000_spec(self):
        raw = self._synthetic_voice()
        profiles = [
            ("DISPATCH_PIECE", False, 0.008, 0.009),
            ("DISPATCH_OPEN", False, 0.009, 0.010),
            ("DISPATCH_CLOSER", False, 0.009, 0.010),
            ("DISPATCH_FULL", False, 0.015, 0.022),
            ("DISPATCH_ALERT", True, 0.015, 0.022),
            ("UNIT_PIECE", False, 0.010, 0.012),
            ("UNIT_GROUND", False, 0.015, 0.022),
            ("UNIT_GROUND", True, 0.015, 0.022),
            ("UNIT_AIR", True, 0.015, 0.022),
            ("EMS_FIRE", True, 0.015, 0.022),
        ]
        with tempfile.TemporaryDirectory() as tmp:
            for idx, (perfil, estres, lead_s, tail_s) in enumerate(profiles):
                out_wav = os.path.join(tmp, f"{idx}_{perfil}.wav")
                ok = DSP.procesar_y_escribir(
                    raw, 24000, 24000, 1, out_wav, perfil, f"test_{perfil}_{idx}.wav", lead_s, tail_s, estres
                )
                self.assertTrue(ok, f"Fallo DSP en perfil {perfil}")
                r, ch, sw, rms, peak, lead_ms, tail_ms = self._measure_wav(out_wav)
                self.assertEqual((r, ch, sw), (24000, 1, 2))
                self.assertTrue(3000.0 <= rms <= 9000.0, f"{perfil} RMS fuera de rango: {rms}")
                self.assertTrue(8000.0 <= peak <= 32767.0, f"{perfil} Pico fuera de rango: {peak}")
                self.assertTrue(4.0 <= lead_ms <= 120.0, f"{perfil} lead_ms fuera de rango: {lead_ms}")
                self.assertTrue(4.0 <= tail_ms <= 120.0, f"{perfil} tail_ms fuera de rango: {tail_ms}")
                if "PIECE" in perfil:
                    self.assertLessEqual(lead_ms, 25.0)
                    self.assertLessEqual(tail_ms, 25.0)


    def test_piece_profiles_exclude_ptt_and_squelch_overhead(self):
        raw = self._synthetic_voice(rate=24000, seconds=0.8)
        with tempfile.TemporaryDirectory() as tmp:
            p_piece = os.path.join(tmp, "piece.wav")
            p_full = os.path.join(tmp, "full.wav")
            self.assertTrue(DSP.procesar_y_escribir(raw, 24000, 24000, 1, p_piece, "DISPATCH_PIECE", "p", 0.008, 0.009, False))
            self.assertTrue(DSP.procesar_y_escribir(raw, 24000, 24000, 1, p_full, "DISPATCH_FULL", "f", 0.015, 0.022, False))
            with wave.open(p_piece, "rb") as wp, wave.open(p_full, "rb") as wf:
                dur_piece_ms = 1000.0 * wp.getnframes() / wp.getframerate()
                dur_full_ms = 1000.0 * wf.getnframes() / wf.getframerate()
            # DISPATCH_FULL agrega tono (~112 ms) + PTT (~28 ms) + squelch (~44-62 ms) sobre la pieza base
            self.assertGreater(dur_full_ms - dur_piece_ms, 140.0)

    def test_preserves_target_sample_rate_and_stereo_channels(self):
        raw = self._synthetic_voice(rate=24000, seconds=1.0)
        with tempfile.TemporaryDirectory() as tmp:
            p_stereo = os.path.join(tmp, "stereo_22050.wav")
            self.assertTrue(DSP.procesar_y_escribir(raw, 24000, 22050, 2, p_stereo, "UNIT_GROUND", "s.wav", 0.015, 0.022, True))
            with wave.open(p_stereo, "rb") as ws:
                self.assertEqual(ws.getframerate(), 22050)
                self.assertEqual(ws.getnchannels(), 2)
                self.assertEqual(ws.getsampwidth(), 2)

    def test_deterministic_mic_variation_and_tones_valid(self):
        raw = self._synthetic_voice(rate=24000, seconds=1.0)
        with tempfile.TemporaryDirectory() as tmp:
            a1 = os.path.join(tmp, "a1.wav")
            a2 = os.path.join(tmp, "a2.wav")
            DSP.procesar_y_escribir(raw, 24000, 24000, 1, a1, "UNIT_GROUND", "unit_x.wav", 0.015, 0.022, False)
            DSP.procesar_y_escribir(raw, 24000, 24000, 1, a2, "UNIT_GROUND", "unit_x.wav", 0.015, 0.022, False)
            with open(a1, "rb") as f1, open(a2, "rb") as f2:
                self.assertEqual(f1.read(), f2.read(), "Salida DSP debe ser determinista para la misma clave")

    def test_presence_boost_matches_requested_db(self):
        # Regresión: el refuerzo de presencia debe aplicar los dB pedidos en 2 kHz,
        # no la mitad (error que dejaba el habla apagada y sin inteligibilidad de radio).
        rng = np.random.default_rng(7)
        noise = rng.standard_normal(24000) * 4000.0
        base = DSP.filtrar(noise, 24000, low=500.0, high=3050.0, pres_freq=2000.0, pres_db=0.0)
        boost = DSP.filtrar(noise, 24000, low=500.0, high=3050.0, pres_freq=2000.0, pres_db=12.0)
        from scipy import signal as sig
        f0, p0 = sig.welch(base, fs=24000, nperseg=2048)
        f1, p1 = sig.welch(boost, fs=24000, nperseg=2048)
        i0 = int(np.argmin(np.abs(f0 - 2000.0)))
        i1 = int(np.argmin(np.abs(f1 - 2000.0)))
        delta_db = 10.0 * np.log10((p1[i1] + 1e-12) / (p0[i0] + 1e-12))
        self.assertAlmostEqual(delta_db, 12.0, delta=2.0)

    def test_narrowband_channel_rejects_high_frequencies(self):
        rate = 32000
        t = np.arange(rate) / float(rate)
        tone = 12000.0 * np.sin(2 * np.pi * 6000.0 * t)
        out = DSP.canal_p25_estrecho(tone, rate, bits=9)
        self.assertEqual(len(out), len(tone))
        rms_in = float(np.sqrt(np.mean(tone * tone)))
        rms_out = float(np.sqrt(np.mean(out * out)))
        self.assertLess(rms_out, rms_in * 0.05, "El canal P25 debe eliminar 6 kHz (banda 300-3400 Hz)")

    def test_rejects_digital_silence_and_normalizes_short_utterance(self):
        with tempfile.TemporaryDirectory() as tmp:
            silent_in = np.zeros(4000, dtype=np.float64)
            out_sil = os.path.join(tmp, "sil.wav")
            self.assertFalse(
                DSP.procesar_y_escribir(silent_in, 24000, 24000, 1, out_sil, "DISPATCH_FULL", "sil.wav", 0.015, 0.022, False)
            )
            self.assertFalse(os.path.exists(out_sil))

            short_in = self._synthetic_voice(rate=24000, seconds=0.015)
            out_short = os.path.join(tmp, "short.wav")
            ok_short = DSP.procesar_y_escribir(short_in, 24000, 24000, 1, out_short, "UNIT_GROUND", "short.wav", 0.015, 0.022, False)
            self.assertTrue(ok_short)
            _r, _ch, _sw, rms, peak, _lm, _tm = self._measure_wav(out_short)
            self.assertTrue(3000.0 <= rms <= 9000.0, f"Clip corto RMS fuera de rango: {rms}")
            self.assertTrue(8000.0 <= peak <= 32767.0, f"Clip corto pico fuera de rango: {peak}")


if __name__ == "__main__":
    unittest.main()
