# -*- coding: utf-8 -*-
"""Completa la cobertura de frases de las 16 voces de oficial.

LSPDFR elige una carpeta ``s_*`` según el modelo/outfit del oficial y pide la
frase dentro de esa carpeta. Si la variante no existe, cae a una voz aleatoria
(puede mezclar inglés y español). Esta herramienta calcula la unión de frases
de las 16 carpetas y genera únicamente las que faltan, conservando el rate de
las variantes ya existentes para esa misma frase.

Uso:
    python tools/audio/completar_cobertura_voces.py --dry-run
    python tools/audio/completar_cobertura_voces.py --limit 2
    python tools/audio/completar_cobertura_voces.py
"""
from __future__ import annotations

import argparse
import asyncio
import os
import sys
import tempfile
import wave
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "tools" / "audio"))
PYLIBS = os.environ.get("PYLIBS_DIR")
if PYLIBS and PYLIBS not in sys.path:
    sys.path.insert(0, PYLIBS)

try:
    import edge_tts
    import miniaudio
    import numpy as np
except Exception as exc:  # pragma: no cover - depende del entorno local
    raise SystemExit(
        "Faltan edge_tts/miniaudio/numpy. Define PYLIBS_DIR o instala las "
        f"dependencias de tools/audio. Detalle: {exc}"
    )

import audio_dsp_v3 as DSP
import redoblar_maestro_es as R


def _wav_rate(path: str) -> int:
    with wave.open(path, "rb") as w:
        return w.getframerate()


def reference_rate(fname: str) -> int:
    """Rate de una variante ya existente de la misma frase (16 o 24 kHz)."""
    for folder in R.COP_FOLDER_VOICE:
        p = os.path.join(R.SCANNER, folder, fname)
        if os.path.isfile(p):
            return _wav_rate(p)
    return 24000


def missing_items(only: str | None = None):
    folders = sorted(R.COP_FOLDER_VOICE)
    if only:
        folders = [f for f in folders if f == only]
    union = set()
    for folder in R.COP_FOLDER_VOICE:
        d = os.path.join(R.SCANNER, folder)
        union |= {f for f in os.listdir(d) if f.lower().endswith(".wav")}
    out = []
    for folder in folders:
        for fname in sorted(union):
            dest = os.path.join(R.SCANNER, folder, fname)
            if not os.path.isfile(dest):
                rel = f"{folder}/{fname}"
                texto = R.text_for_wav(rel, fname)
                if not texto:
                    raise SystemExit(f"Sin texto español para {rel}")
                voz, perfil, estres = R.classify_voice_and_profile(rel, fname)
                out.append(
                    {
                        "rel": rel,
                        "fname": fname,
                        "dest": dest,
                        "texto": texto,
                        "voz": voz,
                        "perfil": perfil,
                        "estres": estres,
                        "rate": reference_rate(fname),
                    }
                )
    return out


async def synth_one(sem, item, tmpdir):
    async with sem:
        voz, perfil = item["voz"], item["perfil"]
        last = ""
        for attempt in range(4):
            mp3 = os.path.join(tmpdir, f"{item['rel'].replace('/', '_')}.{attempt}.mp3")
            try:
                await edge_tts.Communicate(
                    item["texto"], voz[0], rate=voz[1], pitch=voz[2]
                ).save(mp3)
                if not os.path.exists(mp3) or os.path.getsize(mp3) <= 600:
                    raise RuntimeError("mp3 vacío")
                d = miniaudio.decode_file(
                    mp3, output_format=miniaudio.SampleFormat.SIGNED16, nchannels=1
                )
                arr = np.frombuffer(d.samples, dtype="<i2").astype(np.float64)
                lead_s = 0.008 if "PIECE" in perfil else 0.015
                tail_s = 0.009 if "PIECE" in perfil else 0.022
                ok = DSP.procesar_y_escribir(
                    arr,
                    d.sample_rate,
                    item["rate"],
                    1,
                    item["dest"],
                    perfil,
                    item["rel"],
                    lead_s=lead_s,
                    tail_s=tail_s,
                    estres=item["estres"],
                )
                if not ok:
                    raise RuntimeError("DSP no escribió el WAV")
                return item, True, ""
            except Exception as exc:
                last = f"{type(exc).__name__}: {exc}"
                await asyncio.sleep(1.0 + attempt)
        return item, False, last


async def main_async(items, jobs=4):
    tmpdir = tempfile.mkdtemp(prefix="cobertura_voces_")
    sem = asyncio.Semaphore(jobs)
    results = await asyncio.gather(*[synth_one(sem, it, tmpdir) for it in items])
    ok = 0
    for item, good, err in results:
        if good:
            ok += 1
            print(f"OK   {item['rel']} | {item['voz'][0]} | {item['perfil']}", flush=True)
        else:
            print(f"FALLO {item['rel']} | {err}", flush=True)
    return ok, len(results)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--only", help="carpeta s_* concreta")
    ap.add_argument("--jobs", type=int, default=4)
    args = ap.parse_args()

    items = missing_items(args.only)
    print(f"Variantes ausentes: {len(items)}", flush=True)
    for it in items[:8]:
        print(
            f"  {it['rel']} | {it['rate']} Hz | {it['voz'][0]} | "
            f"{it['perfil']} | {it['texto'][:60]}",
            flush=True,
        )
    if args.dry_run:
        return 0
    if args.limit:
        items = items[: args.limit]
    ok, total = asyncio.run(main_async(items, args.jobs))
    print(f"Completadas: {ok}/{total}", flush=True)
    return 0 if ok == total else 1


if __name__ == "__main__":
    raise SystemExit(main())
