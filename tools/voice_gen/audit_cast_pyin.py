"""Audit synthetic reference pitch. Thresholds are review flags, not gender identification."""
import csv, json, pathlib
import numpy as np
import librosa
from generate_cast_refs import read_wav
root = pathlib.Path(__file__).resolve().parent
roster = json.loads((root / "voices_roster_v2.json").read_text(encoding="utf-8"))["voices"]
rows = []
for voice in roster:
    sid = voice["speaker_id"]
    sr, samples = read_wav(str(root / "cast_refs" / (sid + ".wav")))
    audio = librosa.resample(samples, orig_sr=sr, target_sr=16000)
    f0, voiced, prob = librosa.pyin(audio, fmin=70, fmax=350, sr=16000, frame_length=2048, hop_length=256)
    values = f0[voiced & np.isfinite(f0)]
    median = float(np.median(values)) if len(values) else None
    p10, p90 = np.percentile(values, [10, 90]) if len(values) else (None, None)
    flag = median is None or (voice["gender"] == "F" and median < 150) or (voice["gender"] == "M" and median > 185)
    row = dict(speaker_id=sid, service=voice["service"], gender=voice["gender"],
               median_f0_pyin_hz=round(median,1) if median is not None else "",
               p10_p90=f"{p10:.1f}–{p90:.1f}" if p10 is not None else "",
               review="S" if flag else "N", regenerada="N", voiced_frames=len(values))
    rows.append(row)
    print(sid, row["median_f0_pyin_hz"], "review", row["review"], flush=True)
with (root / "cast_pitch_audit.csv").open("w", encoding="utf-8-sig", newline="") as f:
    writer=csv.DictWriter(f, fieldnames=rows[0].keys()); writer.writeheader(); writer.writerows(rows)
