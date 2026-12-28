"""Generate alternate synthetic seeds for pitch review without changing the original bank."""
import csv, json, pathlib, time, argparse
import torch
from qwen_tts import Qwen3TTSModel
from generate_cast_refs import save_wav, QWEN_MODEL
root=pathlib.Path(__file__).resolve().parent
roster={v["speaker_id"]:v for v in json.loads((root/"voices_roster_v2.json").read_text(encoding="utf-8"))["voices"]}
with (root/"cast_pitch_audit.csv").open(encoding="utf-8-sig") as f:
    ids=[r["speaker_id"] for r in csv.DictReader(f) if r["review"]=="S"]
parser=argparse.ArgumentParser()
parser.add_argument("--only",default="")
args=parser.parse_args()
if args.only: ids=[x for x in args.only.split(",") if x in roster]
out=root/"cast_refs_candidates"; out.mkdir(exist_ok=True)
model=Qwen3TTSModel.from_pretrained(QWEN_MODEL,device_map="cuda:0",dtype=torch.bfloat16,attn_implementation="sdpa")
for sid in ids:
    v=roster[sid]
    pitch="voz femenina adulta de tono medio a medio-agudo" if v["gender"]=="F" else "voz masculina adulta de tono medio-grave"
    for attempt in range(1,4):
        path=out/f"{sid}_{attempt}.wav"
        if path.exists(): continue
        wavs,sr=model.generate_voice_design(text=v["seed_text"],instruct=v["description"]+" "+pitch+". Castellano peninsular, pronunciación clara y natural.",language="Spanish")
        save_wav(str(path),wavs[0],sr)
        print(sid,attempt,flush=True)
