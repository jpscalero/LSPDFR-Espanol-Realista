#!/usr/bin/env python3
"""Smoke test gate for voice bank v2 (48 voices):
1) Qwen3-TTS VoiceDesign seeds (6 services) -> tools/voice_gen/smoke/seeds/*.wav
2) Chatterbox-Multilingual-es-es clones each seed with 2 emotions -> smoke/out/*.wav
Prints per-file seconds, peak VRAM and F0. Exits non-zero on CUDA/load error.
Usage: python smoke_test_v2.py
"""
import json, os, sys, time, math, wave
HERE = os.path.dirname(os.path.abspath(__file__))
os.environ.setdefault("HF_HOME", os.path.join(HERE, "hf_cache"))
os.environ.setdefault("HF_ENDPOINT", "https://hf-mirror.net")
os.environ.setdefault("HF_HUB_DISABLE_XET", "1")
SMOKE = os.path.join(HERE, "smoke")
os.makedirs(os.path.join(SMOKE, "seeds"), exist_ok=True)
os.makedirs(os.path.join(SMOKE, "out"), exist_ok=True)
ROSTER = json.load(open(os.path.join(HERE, "voices_roster_v2.json"), encoding="utf-8"))
VOICES = {v["speaker_id"]: v for v in ROSTER["voices"]}
SAMPLE_IDS = ["disp_f2", "pol_z_m1", "fire_cmd_m1", "ems_doc_f1", "for_doc_m1", "tow_hvy_m1"]
QWEN_MODEL = os.path.join(HERE, "models_qwen", "Qwen3-TTS-12Hz-1.7B-VoiceDesign")
if not os.path.isdir(QWEN_MODEL): QWEN_MODEL = "Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign"


def read_wav(path):
    with wave.open(path, "rb") as w:
        ch, sw, sr, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(n)
    import numpy as np
    a = np.frombuffer(raw, dtype="<i2" if sw == 2 else np.int16).astype(np.float32) / 32768.0
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    return sr, a


def f0_hz(path):
    """Rough autocorrelation F0 median on voiced frames (40-400 Hz)."""
    import numpy as np
    sr, a = read_wav(path)
    if sr != 16000:
        from scipy.signal import resample_poly
        g = math.gcd(16000, sr)
        a = resample_poly(a, 16000 // g, sr // g)
    sr = 16000
    win, hop = 1024, 512
    f0s = []
    for start in range(0, max(1, len(a) - win), hop):
        frame = a[start:start + win]
        if np.sqrt(np.mean(frame * frame)) < 0.01:
            continue
        frame = frame - frame.mean()
        ac = np.correlate(frame, frame, "full")[len(frame) - 1:]
        lo, hi = sr // 400, sr // 40
        if hi >= len(ac):
            continue
        seg = ac[lo:hi]
        if seg.max() <= 0:
            continue
        lag = lo + int(np.argmax(seg))
        if ac[lag] / (ac[0] + 1e-12) > 0.3:
            f0s.append(sr / lag)
    return round(float(np.median(f0s)), 1) if f0s else 0.0


def save_wav(path, audio, sr):
    import numpy as np
    a = np.asarray(audio, dtype=np.float32).reshape(-1)
    if np.max(np.abs(a)) > 1.5:
        a = a / 32768.0
    a = np.clip(a, -1.0, 1.0)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr)
        w.writeframes((a * 32767.0).astype("<i2").tobytes())


def main():
    import argparse
    ap = argparse.ArgumentParser(); ap.add_argument("--stage", default="all", choices=["all","seeds","clones"]); args = ap.parse_args()
    import torch
    print("[smoke] torch", torch.__version__, "cuda", torch.cuda.is_available(), torch.cuda.get_device_name(0) if torch.cuda.is_available() else "CPU")
    if not torch.cuda.is_available():
        print("FAIL: CUDA not available"); sys.exit(2)
    report = {"torch": torch.__version__, "qwen_model": QWEN_MODEL, "seeds": [], "clones": []}
    if args.stage in ("all", "seeds"):
        run_seeds(torch, report)
    if args.stage in ("all", "clones"):
        run_clones(torch, report)
    json.dump(report, open(os.path.join(SMOKE, "smoke_report.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("[smoke] OK")


def run_seeds(torch, report):
    # --- Step 1: Qwen VoiceDesign seeds ---
    from qwen_tts import Qwen3TTSModel
    t0 = time.time()
    qmodel = Qwen3TTSModel.from_pretrained(QWEN_MODEL, device_map="cuda:0", dtype=torch.bfloat16, attn_implementation="sdpa")
    print("[smoke] Qwen loaded in %.1fs" % (time.time() - t0))
    for sid in SAMPLE_IDS:
        v = VOICES[sid]
        out = os.path.join(SMOKE, "seeds", sid + ".wav")
        if not os.path.exists(out):
            ts = time.time()
            instruct = v["description"] + " Habla en espanol de Espana peninsular, castellano, sin acento latinoamericano."
            wavs, sr = qmodel.generate_voice_design(text=v["seed_text"], instruct=instruct, language="Spanish")
            save_wav(out, wavs[0], sr)
            print("[smoke] seed %s sr=%s gen %.1fs" % (sid, sr, time.time() - ts))
        report["seeds"].append({"speaker_id": sid, "file": out, "f0_hz": f0_hz(out)})
    peak_q = torch.cuda.max_memory_allocated() / (1024 * 1024)
    torch.cuda.empty_cache()
    del qmodel
    print("[smoke] Qwen peak VRAM %.0f MiB" % peak_q)
    report["qwen_peak_vram_mib"] = round(peak_q)


def run_clones(torch, report):
    # --- Step 2: Chatterbox es-es clones ---
    sys.path.insert(0, os.path.join(HERE, "vendor", "space_chatterbox", "chatterbox", "src"))
    from chatterbox.tts import ChatterboxTTS
    t0 = time.time()
    ckpt_dir = os.path.join(HERE, "models_chatterbox_es_es")
    if os.path.isdir(ckpt_dir) and os.path.exists(os.path.join(ckpt_dir, "t3_es_es.safetensors")):
        cmodel = ChatterboxTTS.from_local(ckpt_dir, "cuda", t3_filename="t3_es_es.safetensors", s3gen_filename="s3gen_v3.pt")
    else:
        cmodel = ChatterboxTTS.from_pretrained("cuda")
    print("[smoke] Chatterbox loaded in %.1fs, sr=%s" % (time.time() - t0, cmodel.sr))
    sentences = [
        ("calm", 0.35, "Recibido, central. Unidad en camino al lugar indicado."),
        ("urgent", 0.80, "Solicito apoyo inmediato, escena no asegurada en la calle Mayor."),
    ]
    for sid in SAMPLE_IDS:
        ref = os.path.join(SMOKE, "seeds", sid + ".wav")
        for label, exag, text in sentences:
            out = os.path.join(SMOKE, "out", "%s_%s.wav" % (sid, label))
            ts = time.time()
            wav = cmodel.generate(text, audio_prompt_path=ref, exaggeration=exag, cfg_weight=0.5, temperature=0.8, language_id="es")
            import numpy as np
            arr = wav.squeeze(0).cpu().numpy()
            save_wav(out, arr, cmodel.sr)
            dur = len(arr) / cmodel.sr
            print("[smoke] clone %s %s exag=%.2f %.1fs audio=%.1fs gen=%.1fs" % (sid, label, exag, time.time() - ts, dur, time.time() - ts))
            report["clones"].append({"speaker_id": sid, "emotion": label, "exaggeration": exag, "file": out, "seconds": round(time.time() - ts, 2), "audio_s": round(dur, 2), "f0_hz": f0_hz(out)})
    peak_c = torch.cuda.max_memory_allocated() / (1024 * 1024)
    report["chatterbox_peak_vram_mib"] = round(peak_c)
    print("[smoke] clones OK cb_peak=%dMiB" % (peak_c))


if __name__ == "__main__":
    main()
