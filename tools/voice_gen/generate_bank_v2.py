#!/usr/bin/env python3
"""Generates the es-ES voice bank v2 with ResembleAI/Chatterbox-Multilingual-es-es.
Reads src/EcoComms/data/dialogues_es_es.json + tools/voice_gen/phrases_es_es_v2.json + cast_refs + roster.
Each turn is rendered twice (2 distinct speaker_ids from the service pool) so EcoDialogueRunner can lock
one voice per role/incident and rotate voices between incidents.
Output: audio/voices_es_es_v2/<file>.wav (24 kHz / 16-bit / mono, RMS -15.2 dBFS, peak <= -1.0 dBFS,
lead <= 15 ms, tail <= 22 ms) + voices_manifest.json. Resumable (skips valid existing files).
Usage (with .venv_chatterbox python):
  python generate_bank_v2.py [--out DIR] [--limit N]
  python generate_bank_v2.py --check-out [DIR]
"""
import argparse, hashlib, json, math, os, sys, time, wave
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
os.environ.setdefault("HF_HOME", os.path.join(HERE, "hf_cache"))
os.environ.setdefault("HF_ENDPOINT", "https://hf-mirror.net")
os.environ.setdefault("HF_HUB_DISABLE_XET", "1")
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "vendor", "space_chatterbox", "chatterbox", "src"))
from generate_voices import read_wav, write_wav, trim_silence, normalize, measure_silence, sha256_file, SR, TARGET_RMS  # noqa: E402

EMOTION_EXAG = {"calm": 0.30, "solemn": 0.28, "routine": 0.48, "urgent": 0.78, "stressed": 0.95}
ENGINE = "Chatterbox-Multilingual-es-es"
REFS = os.path.join(HERE, "cast_refs")
DEFAULT_OUT = os.path.join(REPO, "audio", "voices_es_es_v2")
FROZEN_FIELDS = ("dialogue_id", "variant", "turn_index", "take", "speaker_id", "service", "role", "prefer",
                 "intent", "gender", "emotion", "dsp_profile", "engine", "ref_hash", "text", "pause_after_ms",
                 "duration_ms", "rms_dbfs", "peak_dbfs", "lead_silence_ms", "tail_silence_ms", "sha256")


def pool_for(roster, service, prefer):
    cands = [v for v in roster["voices"] if v["service"] == service]
    if prefer:
        pref = [v for v in cands if v.get("role_group") == prefer]
        if pref:
            return pref
    return cands


def pick_two(pool, key):
    if len(pool) == 1:
        return pool[0], pool[0]
    h = int(hashlib.sha256(key.encode("utf-8")).hexdigest()[:12], 16)
    i = h % len(pool)
    j = (i + 1 + (h // 7) % (len(pool) - 1)) % len(pool)
    if j == i:
        j = (i + 1) % len(pool)
    return pool[i], pool[j]


def build_jobs(roster, dialogues, phrases):
    jobs = []
    for d in dialogues["dialogues"]:
        for variant in d["variants"]:
            vnum = variant["variant"]
            for ti, turn in enumerate(variant["turns"]):
                pool = pool_for(roster, turn["service"], turn.get("prefer", ""))
                if not pool:
                    raise RuntimeError("sin voces para servicio %s" % turn["service"])
                p, a = pick_two(pool, "%s|%d|%s|%s" % (d["id"], vnum, turn["role"], turn.get("prefer", "")))
                for take, v in ((1, p), (2, a)):
                    jobs.append({
                        "file": "dlg_%s_v%d_t%d_k%d.wav" % (d["id"], vnum, ti, take),
                        "dialogue_id": d["id"], "variant": vnum, "turn_index": ti, "take": take,
                        "speaker_id": v["speaker_id"], "service": turn["service"], "role": turn["role"],
                        "prefer": turn.get("prefer", ""), "intent": "", "gender": v["gender"],
                        "emotion": turn["emotion"], "dsp_profile": v["dsp_profile"], "cfg_weight": v.get("cfg_weight", 0.5),
                        "exaggeration": EMOTION_EXAG.get(turn["emotion"], 0.48),
                        "text": turn["text"], "pause_after_ms": turn["pause_after_ms"],
                    })
    for idx, ph in enumerate(phrases["phrases"]):
        pool = pool_for(roster, ph["service"], "")
        if not pool:
            raise RuntimeError("sin voces para servicio %s" % ph["service"])
        p, a = pick_two(pool, "unit|%s|%s|%s" % (ph["service"], ph["intent"], ph["text"]))
        h8 = hashlib.sha1(ph["text"].encode("utf-8")).hexdigest()[:8]
        for take, v in ((1, p), (2, a)):
            jobs.append({
                "file": "unit_%s_%s_k%d_%s.wav" % (ph["service"], ph["intent"], take, h8),
                "dialogue_id": "", "variant": 0, "turn_index": idx, "take": take,
                "speaker_id": v["speaker_id"], "service": ph["service"], "role": v.get("role_group", ""),
                "prefer": "", "intent": ph["intent"], "gender": v["gender"],
                "emotion": "routine", "dsp_profile": v["dsp_profile"], "cfg_weight": v.get("cfg_weight", 0.5),
                "exaggeration": EMOTION_EXAG["routine"], "text": ph["text"], "pause_after_ms": 550,
            })
    return jobs


def load_manifest(out):
    path = os.path.join(out, "voices_manifest.json")
    entries = {}
    if os.path.exists(path):
        try:
            for e in json.load(open(path, encoding="utf-8")).get("entries", []):
                if e.get("file"):
                    entries[e["file"]] = e
        except Exception:
            entries = {}
    return entries


def write_manifest(out, entries, jobs):
    ordered = [entries[j["file"]] for j in jobs if j["file"] in entries]
    extra = [e for f, e in entries.items() if f not in set(j["file"] for j in jobs)]
    all_entries = ordered + extra
    speakers = sorted(set(e.get("speaker_id") for e in all_entries if e.get("speaker_id")))
    man = {
        "version": 2, "language": "es_ES", "sample_rate": SR, "bits": 16, "channels": 1,
        "target_rms_dbfs": TARGET_RMS, "peak_ceiling_dbfs": -1.0,
        "engine": ENGINE, "seed_engine": "Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign",
        "expected_turns": len(jobs), "generated": len(all_entries), "failed": max(0, len(jobs) - len(ordered)),
        "speaker_count": len(speakers), "speakers": speakers,
        "entries": all_entries,
    }
    tmp = os.path.join(out, "voices_manifest.json.tmp")
    json.dump(man, open(tmp, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    os.replace(tmp, os.path.join(out, "voices_manifest.json"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=DEFAULT_OUT)
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--check-out", action="store_true")
    ap.add_argument("--only-dialogue", default="")
    args = ap.parse_args()
    if args.check_out:
        check(args.out); return
    roster = json.load(open(os.path.join(HERE, "voices_roster_v2.json"), encoding="utf-8"))
    dialogues = json.load(open(os.path.join(REPO, "src", "EcoComms", "data", "dialogues_es_es.json"), encoding="utf-8"))
    phrases = json.load(open(os.path.join(HERE, "phrases_es_es_v2.json"), encoding="utf-8"))
    jobs = build_jobs(roster, dialogues, phrases)
    if args.only_dialogue:
        jobs = [j for j in jobs if j["dialogue_id"] == args.only_dialogue]
    os.makedirs(args.out, exist_ok=True)
    entries = load_manifest(args.out)
    voices = {v["speaker_id"]: v for v in roster["voices"]}
    for j in jobs:
        if j["speaker_id"] not in voices:
            raise RuntimeError("speaker_id desconocido: " + j["speaker_id"])
        if not os.path.exists(os.path.join(REFS, j["speaker_id"] + ".wav")):
            raise RuntimeError("falta semilla cast_refs/%s.wav (ejecuta generate_cast_refs.py)" % j["speaker_id"])
    # What is pending?
    pending = []
    for j in jobs:
        dst = os.path.join(args.out, j["file"])
        if os.path.exists(dst) and os.path.getsize(dst) > 2000 and j["file"] in entries:
            old = entries[j["file"]]
            try:
                if old.get("sha256") == sha256_file(dst) and old.get("speaker_id") == j["speaker_id"]:
                    continue
            except Exception:
                pass
        pending.append(j)
    print("[bank] jobs=%d pending=%d existing=%d" % (len(jobs), len(pending), len(jobs) - len(pending)), flush=True)
    if not pending:
        write_manifest(args.out, entries, jobs); print("[bank] nothing to do"); return
    if args.limit > 0:
        pending = pending[:args.limit]
    import torch
    if not torch.cuda.is_available():
        print("FAIL: CUDA not available"); sys.exit(2)
    from chatterbox.tts import ChatterboxTTS
    t0 = time.time()
    print("[bank] loading %s ..." % ENGINE, flush=True)
    ckpt_dir = os.path.join(HERE, "models_chatterbox_es_es")
    if os.path.isdir(ckpt_dir) and os.path.exists(os.path.join(ckpt_dir, "t3_es_es.safetensors")):
        model = ChatterboxTTS.from_local(ckpt_dir, "cuda", t3_filename="t3_es_es.safetensors", s3gen_filename="s3gen_v3.pt")
    else:
        model = ChatterboxTTS.from_pretrained("cuda")
    print("[bank] model loaded in %.1fs sr=%s torch=%s" % (time.time() - t0, model.sr, torch.__version__), flush=True)
    ref_hashes = {}
    for sid in sorted(set(j["speaker_id"] for j in pending)):
        ref_hashes[sid] = sha256_file(os.path.join(REFS, sid + ".wav"))
    failures = []
    done = 0
    for idx, j in enumerate(pending):
        dst = os.path.join(args.out, j["file"])
        ref = os.path.join(REFS, j["speaker_id"] + ".wav")
        ts = time.time()
        try:
            wav = model.generate(j["text"], audio_prompt_path=ref, exaggeration=float(j["exaggeration"]),
                                 cfg_weight=float(j["cfg_weight"]), temperature=0.8, language_id="es")
            a = np.asarray(wav.squeeze(0).detach().cpu().numpy(), dtype=np.float64)
            sr = model.sr
            if sr != SR:
                from scipy.signal import resample_poly
                g = math.gcd(SR, sr)
                a = resample_poly(a, SR // g, sr // g)
                a = np.asarray(a, dtype=np.float64)
            a = trim_silence(a, SR)
            a = normalize(a)
            tmp = dst + ".tmp"
            write_wav(tmp, a)
            os.replace(tmp, dst)
            rms = 20 * math.log10(max(1e-9, float(np.sqrt(np.mean(a * a)))))
            peak = 20 * math.log10(max(1e-9, float(np.max(np.abs(a)))))
            lead, tail = measure_silence(a, SR)
            entry = {
                "file": j["file"], "dialogue_id": j["dialogue_id"], "variant": j["variant"],
                "turn_index": j["turn_index"], "take": j["take"], "speaker_id": j["speaker_id"],
                "service": j["service"], "role": j["role"], "prefer": j["prefer"], "intent": j["intent"],
                "gender": j["gender"], "emotion": j["emotion"], "dsp_profile": j["dsp_profile"],
                "engine": ENGINE, "ref_hash": ref_hashes[j["speaker_id"]],
                "exaggeration": j["exaggeration"], "cfg_weight": j["cfg_weight"],
                "text": j["text"], "pause_after_ms": j["pause_after_ms"],
                "duration_ms": int(len(a) * 1000 / SR),
                "rms_dbfs": round(rms, 2), "peak_dbfs": round(peak, 2),
                "lead_silence_ms": lead, "tail_silence_ms": tail,
                "sha256": sha256_file(dst),
            }
            entries[j["file"]] = entry
            done += 1
            print("[bank] %d/%d %s %s exag=%.2f gen=%.1fs dur=%.1fs" % (
                idx + 1, len(pending), j["file"], j["speaker_id"], j["exaggeration"], time.time() - ts,
                entry["duration_ms"] / 1000.0), flush=True)
            if done % 20 == 0:
                write_manifest(args.out, entries, jobs)
        except Exception as ex:
            failures.append((j["file"], str(ex)))
            print("[bank] FAIL", j["file"], repr(ex), flush=True)
        if done % 10 == 0:
            write_manifest(args.out, entries, jobs)
    write_manifest(args.out, entries, jobs)
    torch.cuda.empty_cache()
    print("[bank] done new=%d failures=%d out=%s" % (done, len(failures), args.out), flush=True)
    if failures:
        sys.exit(1)


def check(out):
    man = json.load(open(os.path.join(out, "voices_manifest.json"), encoding="utf-8"))
    roster = json.load(open(os.path.join(HERE, "voices_roster_v2.json"), encoding="utf-8"))
    expected = set(v["speaker_id"] for v in roster["voices"])
    bad = 0; reasons = []
    stats = {}
    per_speaker = {}
    per_service = {}
    rms_vals = []
    seen = set()
    for e in man["entries"]:
        p = os.path.join(out, e["file"])
        if not os.path.exists(p):
            bad += 1; reasons.append((e.get("file"), "missing")); continue
        with wave.open(p, "rb") as w:
            fmt_ok = (w.getframerate() == SR and w.getnchannels() == 1 and w.getsampwidth() == 2)
        sr, a = read_wav(p)
        r = 20 * math.log10(max(1e-9, float(np.sqrt(np.mean(a * a)))))
        pk = 20 * math.log10(max(1e-9, float(np.max(np.abs(a)))))
        lead, tail = measure_silence(a, sr)
        clip = int(np.sum(np.abs(a) >= 0.999))
        sha_ok = sha256_file(p) == e.get("sha256")
        rms_ok = abs(r - TARGET_RMS) <= 1.5 and pk <= -0.99
        sil_ok = lead <= 15 and tail <= 22
        if not (fmt_ok and sha_ok and rms_ok and sil_ok and clip == 0):
            bad += 1
            reasons.append((e["file"], "fmt=%s sha=%s rms=%.2f peak=%.2f lead=%d tail=%d clip=%d" % (fmt_ok, sha_ok, r, pk, lead, tail, clip)))
        rms_vals.append(r)
        seen.add(e.get("speaker_id"))
        per_speaker[e.get("speaker_id")] = per_speaker.get(e.get("speaker_id"), 0) + 1
        per_service[e.get("service")] = per_service.get(e.get("service"), 0) + 1
        stats[e.get("dsp_profile")] = stats.get(e.get("dsp_profile"), 0) + 1
    missing_speakers = sorted(expected - seen)
    print("entries=%d bad=%d missing_speakers=%d/%d wavs_on_disk=%d" % (
        len(man["entries"]), bad, len(missing_speakers), len(expected),
        len([f for f in os.listdir(out) if f.lower().endswith(".wav")])))
    print("rms spread: %.2f..%.2f dBFS (mean %.2f)" % (min(rms_vals) if rms_vals else 0, max(rms_vals) if rms_vals else 0, float(np.mean(rms_vals)) if rms_vals else 0))
    print("by service:", json.dumps(per_service, sort_keys=True))
    print("by dsp_profile:", json.dumps(stats, sort_keys=True))
    print("speakers with WAVs: %d ; min per speaker=%d max=%d" % (len(per_speaker), min(per_speaker.values()) if per_speaker else 0, max(per_speaker.values()) if per_speaker else 0))
    if missing_speakers:
        print("MISSING SPEAKERS:", ",".join(missing_speakers)); bad += 1
    for r in reasons[:25]:
        print("BAD", r)
    if bad:
        sys.exit(1)


if __name__ == "__main__":
    main()
