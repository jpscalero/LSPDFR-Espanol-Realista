"""Install supported local LML vehicle packages. Dry-run unless --apply is given."""
import argparse, hashlib, os, re, shutil, tempfile, time, zipfile
from pathlib import Path, PurePosixPath
import xml.etree.ElementTree as ET

def parse(path):
    return ET.parse(path, parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True)))

def safe_name(name):
    return re.sub(r"[^A-Za-z0-9_]+","_",name).strip("_")[:55]

def extract(z, dest):
    total=0
    with zipfile.ZipFile(z) as archive:
        for info in archive.infolist():
            name=info.filename.replace("\\","/")
            p=PurePosixPath(name)
            if p.is_absolute() or ".." in p.parts or any(":" in x for x in p.parts) or ((info.external_attr>>16)&0o170000)==0o120000:
                raise ValueError("Ruta no segura en ZIP: "+name)
            total+=info.file_size
            if total>8*1024**3: raise ValueError("ZIP supera 8 GiB descomprimidos")
            target=dest.joinpath(*p.parts)
            if info.is_dir(): target.mkdir(parents=True,exist_ok=True)
            else:
                target.parent.mkdir(parents=True,exist_ok=True)
                with archive.open(info) as src, target.open("wb") as out: shutil.copyfileobj(src,out)

def digest(folder):
    h=hashlib.sha256()
    for p in sorted(x for x in folder.rglob("*") if x.is_file()):
        h.update(p.relative_to(folder).as_posix().encode());h.update(p.read_bytes())
    return h.hexdigest()

def write_xml(root,path):
    ET.indent(root,space="  ")
    ET.ElementTree(root).write(path,encoding="utf-8",xml_declaration=True)

def vcf(p):
    try:return ET.parse(p).getroot().tag.lower()=="vcfroot"
    except (ET.ParseError,OSError):return False

def installed_models(lml):
    result=set()
    for p in lml.rglob("vehicles.meta"):
        try:
            result.update((x.text or "").strip().lower() for x in ET.parse(p).iter("modelName"))
        except (ET.ParseError,OSError):pass
    return result

def siren_ids(folder):
    ids=set()
    for p in folder.rglob("carcols.meta"):
        try:
            text=p.read_text(encoding="utf-8-sig",errors="replace")
            ids.update(re.findall(r"<Sirens>\s*<id\s+value=[\"'](\d+)[\"']",text,re.I))
        except OSError:pass
    return ids

def main():
    a=argparse.ArgumentParser()
    a.add_argument("--gta",type=Path,required=True);a.add_argument("--inbox",type=Path,required=True)
    for k in ("apply","disable-us","allow-stations","allow-els-overwrite"):a.add_argument("--"+k,action="store_true")
    x=a.parse_args();g=x.gta.resolve();inbox=x.inbox.resolve();lml=g/"lml";mods=lml/"mods.xml"
    if not mods.is_file():raise SystemExit("No se encuentra lml/mods.xml")
    if x.apply and os.name=="nt":
        import subprocess
        r=subprocess.run(["tasklist","/FI","IMAGENAME eq GTA5.exe","/NH"],capture_output=True,text=True)
        if "gta5.exe" in r.stdout.lower():raise SystemExit("GTA5.exe activo")
    tree=parse(mods);root=tree.getroot(); modlist=root.find("Mods")
    if modlist is None:raise SystemExit("Formato mods.xml desconocido")
    existing={m.get("folder","").lower():m for m in modlist.findall("Mod")}
    models=installed_models(lml); used_sirens=siren_ids(lml); stamp=time.strftime("%Y%m%d_%H%M%S")
    changed=False; planned=set(); manual=[]; els=[]; packs=[]
    def inspect(folder,label):
        files=[p for p in folder.rglob("*") if p.is_file() and p.name!=".gitkeep"]
        if not files:return
        for p in files:
            if p.suffix.lower()==".xml" and vcf(p):els.append(p)
            elif p.suffix.lower() in (".awc",".rpf") and p.name.lower()!="dlc.rpf":manual.append(p)
            elif p.suffix.lower() in (".rar",".7z"):print("AVISO descomprimir con 7-Zip:",p)
        installs=[p for p in files if p.name.lower()=="install.xml"]
        if installs:
            for p in installs:
                try:
                    doc=ET.parse(p).getroot()
                    if doc.tag!="EasyInstall" or doc.find("Resources") is None:raise ValueError("install.xml inválido")
                    packs.append((p.parent,label+"_"+p.parent.name,True))
                except (ET.ParseError,ValueError) as e:print("AVISO",p,e)
            return
        if any(p.suffix.lower() in (".yft",".ytd",".meta") for p in files):
            if not any(p.name.lower()=="vehicles.meta" for p in files) or not any(p.suffix.lower()==".yft" for p in files):
                print("MANUAL paquete sin vehicles.meta o YFT:",label);return
            packs.append((folder,label,False))
        for p in files:
            if p.name.lower()=="dlc.rpf":manual.append(p)
    with tempfile.TemporaryDirectory(prefix="eco_spanish_") as tmp:
        tmp=Path(tmp)
        if inbox.exists():
            for cat in sorted(inbox.iterdir()):
                if not cat.is_dir() or cat.name.startswith("_"):continue
                for item in sorted(cat.iterdir()):
                    if item.name.startswith("."):continue
                    if item.is_dir():inspect(item,item.name)
                    elif item.suffix.lower()==".zip":
                        dest=tmp/safe_name(cat.name+"_"+item.stem);dest.mkdir(exist_ok=True)
                        try:extract(item,dest);inspect(dest,item.stem)
                        except (ValueError,zipfile.BadZipFile) as e:print("AVISO",item,e)
                    elif item.suffix.lower() in (".rar",".7z"):print("AVISO descomprimir con 7-Zip:",item)
                    elif item.suffix.lower()==".xml" and vcf(item):els.append(item)
                    elif item.suffix.lower() in (".awc",".rpf"):manual.append(item)
                    else:print("MANUAL colocar archivos sueltos en carpeta de paquete:",item)
        # Compare actual vehicle model names with the installed LML inventory.
        for folder,label,structured in packs:
            name="ES_"+safe_name(label)
            if name=="ES_" or name.lower() in planned:print("AVISO nombre duplicado:",name);continue
            planned.add(name.lower())
            station=bool(re.search(r"station|comisaria|cuartel|mlo",name,re.I))
            if station and not x.allow_stations:print("OMITIDO retextura/MLO:",name);continue
            incoming_sirens=siren_ids(folder)
            if incoming_sirens & used_sirens:
                print("AVISO SirenSettings duplicados:",name,sorted(incoming_sirens & used_sirens))
            target=lml/name
            if target.exists() or name.lower() in existing:
                print("OMITIDO ya existe:",name);continue
            found=set()
            for meta in folder.rglob("vehicles.meta"):
                try:found.update((n.text or "").strip().lower() for n in ET.parse(meta).iter("modelName"))
                except ET.ParseError:pass
            collision=found & models
            if collision:print("OMITIDO modelos ya instalados:",name,sorted(collision));continue
            if not structured and not found:print("MANUAL vehicles.meta sin modelos válidos:",name);continue
            print(("INSTALAR " if x.apply else "SIMULAR ")+name,"modelos",sorted(found))
            if not x.apply:continue
            target.mkdir()
            try:
                if structured:
                    shutil.copytree(folder,target,dirs_exist_ok=True)
                else:
                    stream=target/"stream";data=target/"data";stream.mkdir();data.mkdir()
                    for p in folder.rglob("*"):
                        if not p.is_file():continue
                        if p.suffix.lower() not in (".yft",".ytd",".meta"):continue
                        out=(data if p.suffix.lower()==".meta" else stream)/p.name
                        if out.exists():raise ValueError("Archivo duplicado "+p.name)
                        shutil.copy2(p,out)
                    doc=ET.Element("EasyInstall")
                    for key,val in (("Name",name),("Author","Local"),("Version","1.0"),("Link",""),("Metadata","")):ET.SubElement(doc,key).text=val
                    res=ET.SubElement(ET.SubElement(doc,"Resources"),"Resource",name=name,scriptName=name)
                    ET.SubElement(res,"StreamingFiles").text="stream";ET.SubElement(res,"DataFiles").text="data"
                    write_xml(doc,target/"install.xml")
                mod=ET.SubElement(modlist,"Mod",folder=name)
                for key,val in (("Name",name),("Enabled","true"),("Overwrite","false")):ET.SubElement(mod,key).text=val
                ET.SubElement(mod,"DisabledGroups");changed=True;models.update(found);used_sirens.update(incoming_sirens)
            except Exception:
                print("ERROR paquete parcial; revisar manualmente:",target)
                raise
        seen_els=set()
        for p in els:
            if p.name.lower() in seen_els:print("AVISO VCF duplicado en entrada:",p.name);continue
            seen_els.add(p.name.lower())
            dest=g/"ELS"/"pack_default"/p.name
            if dest.exists() and not x.allow_els_overwrite:print("AVISO VCF existente, omitido:",p.name);continue
            print(("COPIAR VCF " if x.apply else "SIMULAR VCF ")+p.name)
            if x.apply:
                dest.parent.mkdir(parents=True,exist_ok=True)
                if dest.exists():shutil.copy2(dest,dest.with_name(dest.name+".bak_es_"+stamp))
                shutil.copy2(p,dest)
        for p in manual:
            print("MANUAL audio/RPF:",p.name)
            if x.apply:
                dest=inbox/"_manual_openiv_o_lml"/safe_name(p.parent.name)
                dest.mkdir(parents=True,exist_ok=True)
                target=dest/p.name
                if not target.exists():shutil.copy2(p,target)
        if x.disable_us:
            spanish=any(k.startswith("es_") and m.findtext("Enabled","").lower()=="true" and
                any((lml/m.get("folder","")).rglob("*.yft")) for k,m in existing.items())
            if not spanish:
                print("OMITIDO DisableUSPacks. Instala y verifica primero una flota española ES_.")
            else:
                for k,m in existing.items():
                    if k in ("jedlspd","rabbitghost22charger","wecanx_2026_charger","wecanx_2026_f250") or k.startswith("gl_"):
                        print("DESACTIVAR" if x.apply else "SIMULAR desactivar",k)
                        if x.apply:
                            e=m.find("Enabled")
                            if e is not None:e.text="false";changed=True
        if changed:
            backup=mods.with_name(mods.name+".bak_es_"+stamp)
            if backup.exists():raise SystemExit("Backup ya existe: "+str(backup))
            shutil.copy2(mods,backup);write_xml(root,mods)
            print("Rollback:",'Copy-Item -LiteralPath "'+str(backup)+'" -Destination "'+str(mods)+'" -Force')
        print("Modo", "APPLY" if x.apply else "DRY-RUN", "| cambios mods.xml",changed)
if __name__=="__main__":main()
