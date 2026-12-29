"""Build Spanish display templates from local LSPDFR schemas, or apply verified models."""
import argparse, json, re, shutil, time
from pathlib import Path
import xml.etree.ElementTree as ET

FILES={"agency":"lspdfr/data/agency.xml","duty_selection":"lspdfr/data/duty_selection.xml",
       "DefaultRegions":"plugins/LSPDFR/UltimateBackup/DefaultRegions.xml",
       "CustomRegions":"plugins/LSPDFR/UltimateBackup/CustomRegions.xml",
       "SpecialUnits":"plugins/LSPDFR/UltimateBackup/SpecialUnits.xml"}
NAMES={
 "lspd":("Policía Nacional","CNP"),"lssd":("Guardia Civil","GC"),
 "sahp":("Guardia Civil de Tráfico","ATGC"),"lspd_swat":("Policía Nacional UIP","UIP"),
 "lssd_swat":("Guardia Civil GRS","GRS"),"noose":("Policía Nacional GEO","GEO"),
 "lspd_asu":("Servicio Aéreo de Policía Nacional","SMA"),"noose_asu":("Servicio Aéreo","SA"),
 "lsfd":("Servicios Sanitarios SAMUR / SUMMA","112"),"lsfd_fire":("Bomberos","BOM"),
}
VANILLA={"police","police2","police3","policeb","polmav","ambulance","firetruk","towtruck","towtruck2","flatbed","romero","speedo","fbi","fbi2","sheriff","sheriff2","policet"}
REGIONS={"LocalPatrol":"lspd","FemaleLocalPatrol":"lspd","K9LocalPatrol":"lspd",
         "StatePatrol":"sahp","FemaleStatePatrol":"sahp","K9StatePatrol":"sahp",
         "LocalSWAT":"lspd_swat","NooseSWAT":"noose","LocalAir":"lspd_asu","NooseAir":"noose_asu"}
def read(p):return ET.parse(p,parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True)))
def save(tree,p):
    ET.indent(tree,space="  ");tree.write(p,encoding="utf-8",xml_declaration=False)
def fallback(key,old=""):
    old=old.lower()
    if old in VANILLA:return old
    if key in ("fire","lsfd_fire"):return "firetruk"
    if key in ("ems","lsfd"):return "ambulance"
    if key=="tow":return "towtruck"
    if key=="forensics":return "romero"
    if key.endswith("_asu"):return "polmav"
    if key in ("noose","lspd_swat","lssd_swat"):return "fbi2"
    return "police"
def visit(node,key,models,available,apply_models,rotation=None):
    if rotation is None:rotation={}
    if not isinstance(node.tag,str):return
    if node.tag=="Agency" and node.find("ScriptName") is not None:key=node.findtext("ScriptName","").lower()
    elif node.tag in REGIONS:key=REGIONS[node.tag]
    elif node.tag=="SpecialUnit":
        key={"medic":"ems","fireman":"fire"}.get(node.get("role","").lower(),"lspd")
    if node.tag=="Vehicle" and node.text:
        old=node.text.strip().lower()
        chosen=[m.lower() for m in models.get(key,[]) if isinstance(m,str) and re.fullmatch(r"[a-z0-9_]+",m.lower()) and m.lower() in available]
        if apply_models and chosen:
            index=rotation.get(key,0);node.text=chosen[index%len(chosen)];rotation[key]=index+1
        else:node.text=fallback(key,old)
    for child in node:visit(child,key,models,available,apply_models,rotation)
def main():
    p=argparse.ArgumentParser()
    p.add_argument("--gta",type=Path,required=True);p.add_argument("--templates",type=Path,required=True)
    p.add_argument("--apply",action="store_true");p.add_argument("--refresh-templates",action="store_true")
    x=p.parse_args();g=x.gta.resolve();t=x.templates.resolve()
    if x.apply and x.refresh_templates:raise SystemExit("Selecciona una sola operación")
    if x.apply:
        import os,subprocess
        if os.name=="nt" and "gta5.exe" in subprocess.run(["tasklist","/FI","IMAGENAME eq GTA5.exe","/NH"],capture_output=True,text=True).stdout.lower():
            raise SystemExit("GTA5.exe activo")
    if x.refresh_templates:
        t.mkdir(parents=True,exist_ok=True)
        for key,rel in FILES.items():
            tree=read(g/rel);root=tree.getroot()
            if key=="agency":
                for ag in root.findall("Agency"):
                    script=ag.findtext("ScriptName","").lower()
                    if script in NAMES:
                        for tag,value in zip(("Name","ShortName"),NAMES[script]):
                            el=ag.find(tag)
                            if el is not None:el.text=value
            visit(root,"lspd",{},set(),False)
            save(tree,t/(key+".es.xml"))
        print("Plantillas actualizadas en",t);return
    models=json.loads((t/"models.json").read_text(encoding="utf-8-sig"))
    available=set()
    enabled=[]
    for mod in read(g/"lml/mods.xml").getroot().findall("./Mods/Mod"):
        folder=mod.get("folder","")
        if folder and Path(folder).name==folder and mod.findtext("Enabled","").lower()=="true":
            enabled.append(g/"lml"/folder)
    for folder in enabled:
        # Add-on models may exist only inside an unencrypted DLC archive.
        from inspect_open_rpf import entries, read_binary
        for rpf in folder.rglob("dlc.rpf"):
            try:
                with rpf.open("rb") as stream:
                    meta = next((e for e in entries(stream) if e[0].lower()=="vehicles.meta"),None)
                    if meta:
                        available.update((e.text or "").strip().lower() for e in ET.fromstring(read_binary(stream,meta)).iter("modelName"))
            except (OSError,ValueError,ET.ParseError,StopIteration):
                pass
        for f in folder.rglob("vehicles.meta"):
            try:available.update((e.text or "").strip().lower() for e in ET.parse(f).iter("modelName"))
            except (OSError,ET.ParseError):pass
        for f in folder.rglob("*.yft"):
            if not f.stem.lower().endswith("_hi"):available.add(f.stem.lower())
    for key,items in models.items():
        for m in items:
            if m.lower() not in available:print("Reserva vanilla para modelo ausente:",key,m)
    stamp=time.strftime("%Y%m%d_%H%M%S");backups=[]
    for key,rel in FILES.items():
        target=g/rel;tree=read(t/(key+".es.xml"));visit(tree.getroot(),"lspd",models,available,True)
        print("APLICAR" if x.apply else "SIMULAR",target)
        if x.apply:
            if not target.is_file():raise SystemExit("Destino inexistente: "+str(target))
            backup=target.with_name(target.name+".bak_es_"+stamp)
            if backup.exists():raise SystemExit("Backup existente: "+str(backup))
            shutil.copy2(target,backup);backups.append((backup,target));save(tree,target)
    if x.apply:
        cfg=g/"plugins/LSPDFR/EcoSystem/Resources/EcoEmergencyDispatch/config.json"
        if cfg.exists():
            backup=cfg.with_name(cfg.name+".bak_es_"+stamp);shutil.copy2(cfg,backup);backups.append((backup,cfg))
            data=json.loads(cfg.read_text(encoding="utf-8-sig"))
            defaults={"fire":["firetruk"],"ems":["ambulance"],"tow":["towtruck","towtruck2","flatbed"],"forensics":["romero","speedo"]}
            for key,van in defaults.items():
                valid=[m for m in models.get(key,[]) if m.lower() in available]
                data[key+"Models"]=valid+van
            cfg.write_text(json.dumps(data,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
        for b,d in backups:print('Rollback: Copy-Item -LiteralPath "'+str(b)+'" -Destination "'+str(d)+'" -Force')
if __name__=="__main__":main()
