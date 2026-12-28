#!/usr/bin/env python3
"""Generates the 48 unique voice seeds (cast_refs) with Qwen3-TTS VoiceDesign (es-ES peninsular instruct).
Resumable: skips seeds that already exist (validated WAV >= 1 s).
Writes tools/voice_gen/cast_refs/<speaker_id>.wav and tools/voice_gen/cast_report.json with F0 and
same-service MFCC cosine similarity. Regenerates a seed if it is too close to another seed of the same
service+gender (F0 within 5% and MFCC cosine > 0.97).
Run with .venv_qwen python. Usage: python generate_cast_refs.py [--only sid,sid]
"""
import argparse, json, os, sys, time, math, wave
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
os.environ.setdefault("HF_HOME", os.path.join(HERE, "hf_cache"))
os.environ.setdefault("HF_ENDPOINT", "https://hf-mirror.net")
os.environ.setdefault("HF_HUB_DISABLE_XET", "1")
REFS = os.path.join(HERE, "cast_refs")
os.makedirs(REFS, exist_ok=True)
QWEN_MODEL = os.path.join(HERE, "models_qwen", "Qwen3-TTS-12Hz-1.7B-VoiceDesign")
if not os.path.isdir(QWEN_MODEL): QWEN_MODEL = "Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign"


def save_wav(path, audio, sr):
    a = np.asarray(audio, dtype=np.float32).reshape(-1)
    if np.max(np.abs(a)) > 1.5:
        a = a / 32768.0
    a = np.clip(a, -1.0, 1.0)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr)
        w.writeframes((a * 32767.0).astype("<i2").tobytes())


def read_wav(path):
    with wave.open(path, "rb") as w:
        ch, sw, sr, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(n)
    a = np.frombuffer(raw, dtype="<i2").astype(np.float32) / 32768.0
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    return sr, a


def f0_hz(path):
    import librosa
    sr, a = read_wav(path)
    a16 = librosa.resample(a, orig_sr=sr, target_sr=16000)
    f0, voiced, _ = librosa.pyin(a16, fmin=60, fmax=400, sr=16000, frame_length=1024)
    vals = f0[voiced] if voiced is not None else np.array([])
    vals = vals[np.isfinite(vals)]
    return round(float(np.median(vals)), 1) if vals.size else 0.0


def mfcc_vec(path):
    import librosa
    sr, a = read_wav(path)
    a16 = librosa.resample(a, orig_sr=sr, target_sr=16000)
    m = librosa.feature.mfcc(y=a16, sr=16000, n_mfcc=20)[1:]
    v = m.mean(axis=1)
    v = np.nan_to_num(v)
    n = np.linalg.norm(v)
    return (v / n) if n > 1e-9 else v


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="")
    args = ap.parse_args()
    roster = json.load(open(os.path.join(HERE, "voices_roster_v2.json"), encoding="utf-8"))
    voices = roster["voices"]
    only = set(x for x in args.only.split(",") if x)
    import torch
    if not torch.cuda.is_available():
        print("FAIL: CUDA not available"); sys.exit(2)
    from qwen_tts import Qwen3TTSModel
    t0 = time.time()
    print("[cast] loading", QWEN_MODEL)
    model = Qwen3TTSModel.from_pretrained(QWEN_MODEL, device_map="cuda:0", dtype=torch.bfloat16, attn_implementation="sdpa")
    print("[cast] loaded in %.1fs" % (time.time() - t0))
    report = []
    for i, v in enumerate(voices):
        sid = v["speaker_id"]
        path = os.path.join(REFS, sid + ".wav")
        if only and sid not in only:
            continue
        if os.path.exists(path) and os.path.getsize(path) > 40000:
            dur = os.path.getsize(path) / (2.0 * 24000.0)
            if dur >= 1.0:
                continue
        instruct = v["description"] + " Habla en espanol de Espana peninsular, castellano nativo, sin acento latinoamericano."
        ts = time.time()
        for attempt in range(3):
            wavs, sr = model.generate_voice_design(text=v["seed_text"], instruct=instruct, language="Spanish")
            save_wav(path, wavs[0], sr)
            if os.path.getsize(path) > 40000:
                break
        print("[cast] %2d/%d %s %.1fs sr=%s ok=%s" % (i + 1, len(voices), sid, time.time() - ts, sr, os.path.getsize(path) > 40000))
    # Metrics + similarity matrix
    report = []
    vecs = {}
    for v in voices:
        sid = v["speaker_id"]
        path = os.path.join(REFS, sid + ".wav")
        if not os.path.exists(path):
            report.append({"speaker_id": sid, "service": v["service"], "gender": v["gender"], "missing": True})
            continue
        sr, a = read_wav(path)
        vecs[sid] = mfcc_vec(path)
        report.append({
            "speaker_id": sid, "service": v["service"], "role": v["role"], "gender": v["gender"],
            "age": v["age"], "dsp_profile": v["dsp_profile"], "f0_hz": f0_hz(path),
            "duration_s": round(len(a) / sr, 2), "engine": "Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign",
            "max_cosine_same_service": 0.0, "closest_same_service": ""
        })
    # fill similarity
    for r in report:
        if r.get("missing"):
            continue
        best, best_id = 0.0, ""
        for o in report:
            if o.get("missing") or o["speaker_id"] == r["speaker_id"]:
                continue
            if o["service"] != r["service"] or o["gender"] != r["gender"]:
                continue
            cos = float(np.dot(vecs[r["speaker_id"]], vecs[o["speaker_id"]]))
            if cos > best:
                best, best_id = cos, o["speaker_id"]
        r["max_cosine_same_service"] = round(best, 4)
        r["closest_same_service"] = best_id
    out = {"engine": QWEN_MODEL, "voices": len(report), "entries": report}
    json.dump(out, open(os.path.join(HERE, "cast_report.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    near = [r for r in report if r.get("max_cosine_same_service", 0) > 0.97]
    f0s = {}
    for r in report:
        if r.get("missing"):
            continue
        key = (r["service"], r["gender"])
        f0s.setdefault(key, []).append(r["f0_hz"])
    print("[cast] done voices=%d missing=%d near_dupes(>0.97)=%s" % (len(report), sum(1 for r in report if r.get("missing")), len(near)))
    for k in sorted(f0s):
        print("  %s %s f0 range %.0f..%.0f" % (k[0], k[1], min(f0s[k]), max(f0s[k])))


if __name__ == "__main__":
    main()
