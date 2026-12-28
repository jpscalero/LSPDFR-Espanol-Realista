import csv, pathlib, shutil
import librosa, numpy as np
from generate_cast_refs import read_wav, mfcc_vec
r=pathlib.Path(__file__).resolve().parent
sid="pol_z_m3"; peer="pol_cmd_m1"
with (r/"cast_pitch_final.csv").open(encoding="utf-8-sig") as f: rows=list(csv.DictReader(f))
peerv=mfcc_vec(str(r/"cast_refs"/(peer+".wav")))
options=[]
for p in sorted((r/"cast_refs_candidates").glob(sid+"_*.wav")):
    sr,a=read_wav(str(p)); a=librosa.resample(a,orig_sr=sr,target_sr=16000)
    f,v,_=librosa.pyin(a,fmin=70,fmax=350,sr=16000,frame_length=2048,hop_length=256)
    vals=f[v & np.isfinite(f)]
    if not len(vals):continue
    med=float(np.median(vals)); sim=float(np.dot(mfcc_vec(str(p)),peerv))
    if med <= 185 and sim < .97: options.append((sim,p,med,vals))
if options:
    sim,p,med,vals=min(options,key=lambda x:x[0])
    src=r/"cast_refs"/(sid+".wav"); bak=r/"cast_refs_bak"/src.name
    if not bak.exists(): shutil.copy2(src,bak)
    shutil.copy2(p,src)
    lo,hi=np.percentile(vals,[10,90])
    row=next(x for x in rows if x["speaker_id"]==sid)
    row.update(median_f0_pyin_hz=round(med,1),p10_p90=f"{lo:.1f}–{hi:.1f}",regenerada="S",candidate=p.name,status="replaced_similarity",voiced_frames=len(vals))
    with (r/"cast_pitch_final.csv").open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.DictWriter(f,fieldnames=rows[0].keys());w.writeheader();w.writerows(rows)
    print("selected",p.name,"F0",med,"MFCC",sim)
else: print("No candidate passed; review pending.")
