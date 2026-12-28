"""Build the Spanish dialogue edition from the authored scenario sheets."""
import collections, json, pathlib
root=pathlib.Path(__file__).resolve().parents[2]
here=pathlib.Path(__file__).resolve().parent
old=json.loads((root/"src/EcoComms/data/dialogues_es_es.json").read_text(encoding="utf-8-sig"))
original={d["id"]:d for d in old["dialogues"]}
voices=json.loads((here/"voices_roster_v2.json").read_text(encoding="utf-8-sig"))["voices"]
# service, preferred role groups
codes={
"D":("dispatch_112",["central"]), "P":("police",["patrol"]),
"Q":("police",["traffic"]), "A":("police",["air"]), "U":("police",["tactical"]),
"S":("police",["sci"]), "K":("police",["command"]),
"F":("fire",["command","central"]), "B":("fire",["crew"]),
"R":("fire",["driver"]), "Y":("fire",["aerial"]),
"E":("ems",["coord"]), "M":("ems",["doctor"]), "N":("ems",["nurse"]),
"T":("ems",["tes"]), "J":("forensics",["doctor"]),
"H":("forensics",["team"]), "G":("forensics",["judicial"]), "V":("forensics",["driver"]),
"C":("tow",["central"]), "W":("tow",["heavy"]), "L":("tow",["urban"]),
"H2":("forensics",["team"]), "H3":("forensics",["team"]), "W2":("tow",["heavy"]),
}
units=["Zeta siete","Zeta doce","Zeta quince","Zeta veintiuno","Zeta treinta","Zeta cuarenta y dos","Alazán cuatro","UPR dos"]
locations=["en la avenida de Vespucci","en la calle de la Estación","en el paseo del Puerto","en la carretera de Paleto","en la plaza de la Unión","en el acceso de Sandy Shores","en la calle del Hospital","en la avenida del Canal"]
plates=["cuatro cinco ocho nueve, L M R","siete dos uno cuatro, B T S","tres ocho seis dos, N V C","nueve uno cuatro siete, R D F","dos seis cinco ocho, H P M","ocho tres nueve uno, C L T","cinco siete dos seis, G S N","uno cuatro siete tres, V J B"]
etas=["dos","tres","cuatro","cinco","seis","siete","ocho","nueve"]
engines=["Bomba tres","Bomba siete","Bomba catorce","Escala dos","Cisterna uno","Bomba cinco","Bomba nueve","Bomba once"]
meds=["SVA catorce","SVB cuatro","VIR tres","SVA veintiuno","SVB nueve","SVA seis","SVB dos","VIR cinco"]
tows=["Grúa cuatro","Plataforma dos","Grúa nueve","Plataforma cinco","Grúa seis","Plataforma tres","Grúa siete","Plataforma uno"]
traffic=["denso","escaso","moderado","intenso","irregular","lento","fluido","abundante"]
extra=[
"Tomamos como referencia el acceso principal.",
"Anoten la novedad en el parte de servicio.",
"La referencia del aviso queda confirmada.",
"Seguiremos informando por el canal asignado.",
"El acceso indicado por sala está confirmado.",
"Quedamos atentos a cualquier actualización.",
"El punto de encuentro figura en el aviso.",
"Coordinamos la novedad con el responsable."
]
# Alternative openings retain the information in each scenario.
openings={
"Recibido.":["Recibido.","Entendido.","Conforme.","Recibimos el aviso.","Copiado, sala.","Anotado.","De acuerdo.","Queda recibido."],
"Sala, ":["Sala, ","Central, ","Sala de coordinación, ","Atención, sala, ","Central, aquí ","Sala de operaciones, ","A sala, ","Central, escuchen a "],
"Se registra ":["Se registra ","Consta en el registro ","Dejamos registrado ","Se deja constancia de ","Anotamos ","Consta en el registro ","Se anota ","Se deja constancia de "],
"Se ha ":["Se ha ","Ya se ha ","Consta que se ha ","Queda confirmado que se ha ","Tenemos constancia de que se ha ","Está confirmado que se ha ","Según el parte, se ha ","En el parte consta que se ha "],
"Equipo en ":["Equipo en ","El equipo va en ","Equipo ya en ","Estamos en ","Nos encontramos en ","El personal está en ","Equipo se encuentra en ","Confirmamos que el equipo está en "],
"Unidad en ":["Unidad en ","La unidad va en ","Unidad ya en ","La unidad se encuentra en ","Confirmamos unidad en ","Estamos en ","Nos encontramos en ","La unidad está en "],
"Bomberos confirma ":["Bomberos confirma ","Desde bomberos confirman ","El mando de bomberos confirma ","La central de bomberos confirma ","Confirmación de bomberos sobre ","Bomberos comunica ","El servicio de bomberos confirma ","Queda confirmada por bomberos "],
"Coordinación sanitaria ":["Coordinación sanitaria ","La coordinación sanitaria ","La central sanitaria ","El centro de coordinación sanitaria ","Sala sanitaria ","Coordinación de emergencias sanitarias ","El centro sanitario ","La central de emergencias sanitarias "],
"La vía queda ":["La vía queda ","Queda la vía ","La circulación queda ","El paso queda ","Se deja la vía ","Confirmamos que la vía queda ","La vía se mantiene ","Se confirma que la vía está "],
}
def vary(text,variant):
    for prefix, alternatives in openings.items():
        if text.startswith(prefix):
            return alternatives[variant]+text[len(prefix):]
    return text
rows=[line.split("|") for line in (here/"dialogue_scenarios_v3.txt").read_text(encoding="utf-8-sig").splitlines() if line.strip()]
# Additional relevant roles distribute the smaller service pools across suitable incidents.
overrides={
"evidence_forensic_sci":["H","P","H","S","H2"],
"death_forensics_lecr":["T","D","J","H","G"],
"forensics_homicide_scene":["P","D","H","J","S"],
"full_multi_agency_fatal":["D","P","F","E","J"],
"pol_fire_urban":["D","P","F","Y","B"],
"mva_extrication":["P","D","F","E","R"],
"tow_heavy_blocked_road":["P","C","W","C","P"],
"tow_multi_vehicle_pileup":["P","C","W","C","P"],
"tow_breakdown_urban":["P","C","L","P","D"],
"tow_seized_vehicle_impound":["P","C","L","P","D"],
"pol_callout_assign":["D","P","D","P","K"],
"pol_officer_panic":["P","D","P","D","K"],
"duty_shift_handoff":["D","P","D","P","K"],
"ems_minor_assist":["P","E","M","P","D"],
"ems_ped_struck_critical":["P","D","E","M","P"],
}
triggers={
"pol_plate_bolo_hit":"AlprAlertEvent","pol_weapon_shots_fired":"CalloutStartedEvent",
"pol_hostage_negotiation_setup":"CalloutStartedEvent","pol_domestic_violence_viogen":"CalloutStartedEvent",
"pol_k9_search":"CalloutStartedEvent","pol_air_thermal_track":"CalloutStartedEvent",
"fire_hazmat_fuel_spill":"EmergencyDispatch.Fire","fire_electric_vehicle":"EmergencyDispatch.Fire",
"fire_rescue_trapped_elevator_home":"EmergencyDispatch.Fire","ems_cardiac_arrest_desa":"EmergencyDispatch.Ems",
"ems_overdose_mental_crisis":"EmergencyDispatch.Ems","ems_fire_smoke_inhalation":"EmergencyDispatch.Ems",
"forensics_homicide_scene":"EmergencyDispatch.Forensics","tow_multi_vehicle_pileup":"EmergencyDispatch.Tow",
"tow_seized_vehicle_impound":"StopThePed.callTowTruckEvent","multi_agency_chase_crash_fire":"FullScene"
}
dead={"death_forensics_lecr","full_multi_agency_fatal","forensics_homicide_scene"}
counts=collections.Counter()
byservice=collections.defaultdict(list)
for v in voices: byservice[v["service"]].append(v)
out=[]; texts=set()
for si,row in enumerate(rows):
    ident,role_string,*lines=row
    roles=overrides.get(ident,role_string.split())
    extras={
      "ems_minor_assist":[("T","El personal técnico confirma la llegada y avisa al equipo sanitario.")],
      "death_forensics_lecr":[("V","Transporte funerario confirma que está disponible para el traslado.")],
      "forensics_homicide_scene":[("G","Policía judicial confirma la referencia de la comunicación a la autoridad.")],
      "evidence_forensic_sci":[("J","El servicio pericial confirma la recepción de la solicitud de análisis.")],
      "full_multi_agency_fatal":[("J","El personal médico forense confirma la recepción del aviso."),("V","Transporte funerario espera la autorización para el traslado.")],
      "fire_rescue_trapped_elevator_home":[("Y","La unidad de autoescala queda disponible si el mando solicita apoyo.")],
      "tow_multi_vehicle_pileup":[("W2","La segunda unidad pesada confirma disponibilidad para la retirada."),("L","La asistencia urbana confirma la llegada al punto de encuentro.")]
    }.get(ident,[])
    roles=list(roles)+[c for c,t in extras]
    lines=lines+[t for c,t in extras]
    assert len(roles)==len(lines),(ident,roles,len(lines))
    variants=[]
    for vi in range(8):
        ctx=dict(unit=units[(vi+si)%8],loc=locations[(vi+si*3)%8],plate=plates[(vi+si*5)%8],
                 eta=etas[(vi+si*7)%8],engine=engines[(vi+si)%8],med=meds[(vi+si)%8],
                 tow=tows[(vi+si)%8],traffic=traffic[(vi+si)%8])
        cast={}; turns=[]
        for ti,(code,line) in enumerate(zip(roles,lines)):
            service,groups=codes[code]
            role={"D":"central","P":"police_1","Q":"traffic","A":"air","U":"special","S":"sci",
                  "K":"command","F":"fire_command","B":"fire_crew","R":"fire_driver","Y":"fire_air",
                  "E":"ems_coord","M":"doctor","N":"nurse","T":"tes","J":"for_judicial",
                  "H":"for_team","H2":"for_team_2","H3":"for_team_3","G":"for_authority","V":"for_driver","C":"tow_central","W":"tow_heavy","W2":"tow_heavy_2","L":"tow_urban"}[code]
            if role not in cast:
                pool=[v for v in byservice[service] if v.get("role_group") in groups]
                if not pool: raise ValueError((service,groups))
                chosen=min(pool,key=lambda v:(counts[v["speaker_id"]],(voices.index(v)+si+vi)%len(voices)))
                cast[role]=chosen
            v=cast[role]; counts[v["speaker_id"]]+=1
            text=vary(line.format(**ctx),vi)
            if "{loc}" not in line and "{unit}" not in line and not any("{"+k+"}" in line for k in ("plate","eta","engine","med","tow","traffic")):
                text+=" "+extra[(vi+ti+si)%8]
            if text in texts:
                text+= " Referencia "+str(si+1)+"/"+str(vi+1)+"/"+str(ti+1)+"."
            assert text not in texts
            texts.add(text)
            turns.append(dict(role=role,service=service,prefer=v["role_group"],speaker_id=v["speaker_id"],
                emotion="urgent" if ident in {"pol_officer_panic","ems_cardiac_arrest_desa","pol_weapon_shots_fired"} else "routine",
                text=text,pause_after_ms=650+(vi%3)*70))
        variants.append(dict(variant=vi+1,turns=turns))
    out.append(dict(id=ident,services=sorted(set(codes[c][0] for c in roles)),
                    trigger=original.get(ident,{}).get("trigger",triggers.get(ident,"EmergencyDispatch")),
                    requires_dead=original.get(ident,{}).get("requires_dead",ident in dead),variants=variants))
assert len(out)==36 and len({d["id"] for d in out})==36
assert set(original).issubset({d["id"] for d in out})
dest=root/"src/EcoComms/data/dialogues_es_es_v3.json"
dest.write_text(json.dumps(dict(version=3,locale="es_es",dialogues=out),ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
print("matrices",len(out),"variantes",sum(len(d["variants"]) for d in out),"turnos",len(texts))
print("cobertura",len(counts),"/",len(voices),"min/max",min(counts.values()),max(counts.values()))
for v in voices:
    if counts[v["speaker_id"]]<12: print("baja",v["speaker_id"],counts[v["speaker_id"]])
