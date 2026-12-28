import json,pathlib,numpy as np
from generate_cast_refs import mfcc_vec
r=pathlib.Path("tools/voice_gen")
vs=json.loads((r/"voices_roster_v2.json").read_text(encoding="utf-8-sig"))["voices"]
vec={v["speaker_id"]:mfcc_vec(str(r/"cast_refs"/(v["speaker_id"]+".wav"))) for v in vs}
pairs=[]
for i,a in enumerate(vs):
 for b in vs[i+1:]:
  if a["service"]==b["service"] and a["gender"]==b["gender"]:
   sim=float(np.dot(vec[a["speaker_id"]],vec[b["speaker_id"]]))
   if sim>.97:pairs.append((a["speaker_id"],b["speaker_id"],round(sim,4)))
print("MFCC pairs > .97",pairs)
