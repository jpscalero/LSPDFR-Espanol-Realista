# -*- coding: utf-8 -*-
"""Verifica los WAV con referencia inglesa: formato, niveles y silencios 4-120 ms.

La cobertura completa de las 16 voces del scanner (704 archivos) se valida en
``tests/test_gtav_integration.py::test_all_16_voice_sets_cover_scanner_union``.
"""
import os
import sys
import wave

_pylibs = os.environ.get("PYLIBS_DIR", "")
if _pylibs and os.path.isdir(_pylibs) and _pylibs not in sys.path:
    sys.path.insert(0, _pylibs)

import numpy as np

AUDIO_LEGACY = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "audio", "legacy"))
if AUDIO_LEGACY not in sys.path:
    sys.path.insert(0, AUDIO_LEGACY)
import auditar_idioma_en as A  # noqa: E402


def leer(path):
    with wave.open(path, "rb") as w:
        rate, ch, n, sw = w.getframerate(), w.getnchannels(), w.getnframes(), w.getsampwidth()
        raw = w.readframes(n)
    a = np.frombuffer(raw, dtype="<i2").astype(np.float64)
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    return rate, ch, sw, a


def extremos(a):
    ini = 0
    while ini < len(a) and abs(a[ini]) < 200.0:
        ini += 1
    fin = len(a)
    while fin > ini and abs(a[fin - 1]) < 200.0:
        fin -= 1
    return ini, fin


def main():
    pares = []
    for nombre, conv in A.BACKUPS:
        raiz = os.path.join(A.JUEGO, nombre)
        if not os.path.isdir(raiz):
            continue
        for root, _d, files in os.walk(raiz):
            for f in files:
                if f.lower().endswith(".wav"):
                    ruta = os.path.join(root, f)
                    rel = os.path.relpath(ruta, raiz).replace(os.sep, "/")
                    pares.append((conv(rel), ruta))
    mal_formato, mal_nivel, mal_silencio, invalidos = [], [], [], []
    vistos = 0
    for rel, ruta_bak in pares:
        act = os.path.join(A.JUEGO, rel)
        if not os.path.exists(act):
            continue
        try:
            rb, cb, swb, ab = leer(ruta_bak)
        except Exception:
            rb = cb = None
        try:
            ra, ca, swa, aa = leer(act)
        except Exception as exc:
            invalidos.append((rel, str(exc)))
            continue
        vistos += 1
        if swa != 2:
            mal_formato.append((rel, "bits=%d" % swa))
        elif rb is not None and (abs(ra - rb) > 4 or ca != cb):
            mal_formato.append((rel, "actual %d/%d, ingles %d/%d" % (ra, ca, rb, cb)))
        efectos = ("CLICK", "SILENCE", "DELAY_1S", "PAUSE", "INSERT_", "NOISE_LOOP", "_BEAT_", "_BLIP_", "_TONE")
        es_efecto = any(e in rel.upper() for e in efectos)
        if not es_efecto and (rb is None or float(np.abs(ab).max()) >= 100):
            ia, fa = extremos(aa)
            lead, cola = ia / float(ra), (len(aa) - fa) / float(ra)
            if not (0.004 <= lead <= 0.120) or not (0.004 <= cola <= 0.120):
                mal_silencio.append((rel, "sil %.0f/%.0f ms" % (lead * 1000, cola * 1000)))
            rms = float(np.sqrt(np.mean(aa * aa)))
            pico = float(np.abs(aa).max())
            if rms < 3000 or rms > 9000 or pico < 8000 or pico > 32767:
                mal_nivel.append((rel, "rms=%.0f pico=%.0f" % (rms, pico)))
    print("Comprobados contra el ingles: %d" % vistos)
    print("Formato incorrecto: %d" % len(mal_formato))
    for x in mal_formato[:8]:
        print("  ", x)
    print("Nivel fuera de rango: %d" % len(mal_nivel))
    for x in mal_nivel[:8]:
        print("  ", x)
    print("Silencios fuera de 4-120 ms: %d" % len(mal_silencio))
    for x in mal_silencio[:8]:
        print("  ", x)
    print("Ilegibles: %d" % len(invalidos))
    for x in invalidos[:8]:
        print("  ", x)
    return 0 if not (mal_formato or mal_nivel or mal_silencio or invalidos) else 1


if __name__ == "__main__":
    raise SystemExit(main())
