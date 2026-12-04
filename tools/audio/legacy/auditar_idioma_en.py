# -*- coding: utf-8 -*-
"""Audita el audio: compara cada WAV actual con su original ingles.
Si el audio es identico (o casi identico) al ingles, el archivo NO fue redoblado.
Tambien marca WAV actuales sin tocar desde antes del redoblado (mtime antiguo).
"""
import os
import sys
import wave
import hashlib
import datetime
import numpy as np

JUEGO = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
# backup -> funcion que convierte ruta relativa del backup a ruta relativa del juego
BACKUPS = [
    ("_backup_audio_en_2026-11-30", lambda r: (
        "lspdfr/audio/scanner/" + r[len("scanner/"):] if r.startswith("scanner/")
        else r)),
    ("_backup_audio_en_resto_2026-12-02", lambda r: "lspdfr/audio/scanner/" + r),
    ("_backup_audio_en_plugins_2026-12-02", lambda r: (
        "plugins/LSPDFR/StopThePed/Audio/" + r[len("StopThePed/"):]
        if r.startswith("StopThePed/") else r)),
]
RAICES = [
    "lspdfr/audio",
    "plugins",
    "LSPDFR Partners Audio",
]
UMBRAL_CORR = 0.99
CORTE_DUB = datetime.datetime(2026, 12, 1, 0, 0)


def leer(path):
    with wave.open(path, "rb") as w:
        rate, ch, n, sw = w.getframerate(), w.getnchannels(), w.getnframes(), w.getsampwidth()
        raw = w.readframes(n)
    if sw != 2:
        return rate, ch, sw, None
    a = np.frombuffer(raw, dtype="<i2").astype(np.float64)
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    return rate, ch, sw, a


def firma(a, rate, ch, sw):
    h = hashlib.md5()
    h.update(str((rate, ch, sw)).encode())
    h.update(np.ascontiguousarray(a.astype(np.int16)).tobytes())
    return h.hexdigest()


def corr(x, y):
    n = min(len(x), len(y))
    if n < 100:
        return 0.0
    x = x[:n] - x[:n].mean()
    y = y[:n] - y[:n].mean()
    nx = float(np.sqrt(np.dot(x, x)))
    ny = float(np.sqrt(np.dot(y, y)))
    if nx < 1e-9 or ny < 1e-9:
        return 0.0
    return float(np.dot(x, y) / (nx * ny))


def main():
    pares = []          # (rel_juego, ruta_backup)
    sin_mapear = []
    for nombre, conv in BACKUPS:
        raiz = os.path.join(JUEGO, nombre)
        if not os.path.isdir(raiz):
            print("FALTA BACKUP:", raiz)
            continue
        for root, _d, files in os.walk(raiz):
            for f in files:
                if not f.lower().endswith(".wav"):
                    continue
                ruta = os.path.join(root, f)
                rel = os.path.relpath(ruta, raiz).replace(os.sep, "/")
                pares.append((conv(rel), ruta))

    print("Referencias inglesas:", len(pares))

    actuales = {}
    for raiz in RAICES:
        base = os.path.join(JUEGO, raiz)
        if not os.path.isdir(base):
            continue
        for root, _d, files in os.walk(base):
            for f in files:
                if not f.lower().endswith(".wav"):
                    continue
                ruta = os.path.join(root, f)
                actuales[os.path.relpath(ruta, JUEGO).replace(os.sep, "/")] = ruta

    print("WAV actuales en juego:", len(actuales))

    en_ingles = []
    distintos = 0
    faltan = []
    antiguos = []

    for rel, ruta_bak in pares:
        ruta_act = os.path.join(JUEGO, rel)
        if not os.path.exists(ruta_act):
            faltan.append((rel, ruta_bak))
            continue
        try:
            rb, cb, swb, ab = leer(ruta_bak)
        except Exception as exc:
            en_ingles.append((rel, "backup ilegible: %s" % exc))
            continue
        try:
            ra, ca, swa, aa = leer(ruta_act)
        except Exception as exc:
            en_ingles.append((rel, "actual ilegible: %s" % exc))
            continue
        if ab is not None and aa is not None and rb == ra and cb == ca and swb == swa:
            if firma(ab, rb, cb, swb) == firma(aa, ra, ca, swa):
                en_ingles.append((rel, "identico al ingles"))
                continue
            if len(ab) == len(aa):
                c = corr(ab, aa)
                if c >= UMBRAL_CORR:
                    en_ingles.append((rel, "casi identico corr=%.4f" % c))
                    continue
        distintos += 1
        mt = datetime.datetime.fromtimestamp(os.path.getmtime(ruta_act))
        if mt < CORTE_DUB:
            antiguos.append((rel, mt))

    sin_referencia = [rel for rel in actuales if rel not in {p[0] for p in pares}]

    print()
    print("=== RESULTADO ===")
    print("Comparados con ingles:", len(pares))
    print("Redoblados (distintos):", distintos)
    print("SIGUEN EN INGLES:", len(en_ingles))
    for rel, nota in en_ingles:
        print("  ING  %s  (%s)" % (rel, nota))
    print()
    print("Distintos pero con fecha ANTERIOR al redoblado (sospechosos):", len(antiguos))
    for rel, mt in antiguos:
        print("  VIEJO  %s  (mtime %s)" % (rel, mt.strftime("%Y-%m-%d %H:%M")))
    print()
    print("Sin referencia inglesa (no comparables):", len(sin_referencia))
    for rel in sorted(sin_referencia):
        print("  SINREF  %s" % rel)
    print()
    print("En backup ingles pero NO en el juego:", len(faltan))
    for rel, _ in faltan:
        print("  FALTA  %s" % rel)
    return 1 if (en_ingles or faltan) else 0


if __name__ == "__main__":
    sys.exit(main())
