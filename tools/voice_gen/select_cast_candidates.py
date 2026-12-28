"""Evaluate alternate seeds using pYIN; preserve originals before selecting replacements."""
import csv, json, pathlib, shutil
import librosa, numpy as np
from generate_cast_refs import read_wav
root=pathlib.Path(__file__).resolve().parent
audit=root/"cast_pitch_audit.csv"
with audit.open(encoding="utf-8-sig") as f: rows=list(csv.DictReader(f))
backup=root/"cast_refs_bak"; backup.mkdir(exist_ok=True)
for row in rows:
    row["original_f0_hz"]=row["median_f0_pyin_hz"]
    row["candidate"]=""; row["status"]="original"
    if row["review"]!="S": continue
    sid=row["speaker_id"]; gender=row["gender"]
    options=[]
    for p in sorted((root/"cast_refs_candidates").glob(sid+"_*.wav")):
        sr,a=read_wav(str(p)); a=librosa.resample(a,orig_sr=sr,target_sr=16000)
        f,voiced,_=librosa.pyin(a,fmin=70,fmax=350,sr=16000,frame_length=2048,hop_length=256)
        vals=f[voiced & np.isfinite(f)]
        if len(vals)<10: continue
        med=float(np.median(vals)); lo,hi=np.percentile(vals,[10,90])
        if (gender=="F" and med>=150) or (gender=="M" and med<=185):
            target=205 if gender=="F" else 125
            options.append((abs(med-target),p,med,lo,hi))
    if not options:
        row["status"]="review_pending"; continue
    _,p,med,lo,hi=min(options,key=lambda x:x[0])
    src=root/"cast_refs"/(sid+".wav")
    bak=backup/src.name
    if not bak.exists(): shutil.copy2(src,bak)
    shutil.copy2(p,src)
    row.update(median_f0_pyin_hz=round(med,1),p10_p90=f"{lo:.1f}–{hi:.1f}",
               regenerada="S",candidate=p.name,status="replaced",review="N")
with (root/"cast_pitch_final.csv").open("w",encoding="utf-8-sig",newline="") as f:
    w=csv.DictWriter(f,fieldnames=rows[0].keys());w.writeheader();w.writerows(rows)
print("replaced",sum(r["regenerada"]=="S" for r in rows),"pending",sum(r["status"]=="review_pending" for r in rows))
