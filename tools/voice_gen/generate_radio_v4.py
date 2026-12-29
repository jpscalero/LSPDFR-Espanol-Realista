#!/usr/bin/env python3
"""Offline additive radio bank. Never writes to v1, v2 or v3."""
import argparse
import collections
import hashlib
import json
import math
import os
import pathlib
import subprocess
import sys
import time

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUT = ROOT / "audio" / "voices_es_es_v4_extra"
os.environ.setdefault("HF_HOME", str(HERE / "hf_cache"))
os.environ.setdefault("HF_HUB_DISABLE_XET", "1")
sys.path.insert(0, str(HERE / "vendor" / "space_chatterbox" / "chatterbox" / "src"))
from generate_voices import SR, TARGET_RMS, trim_silence, normalize, write_wav, measure_silence, sha256_file

# Each line is a separate transmission. Service pools retain the original casting.
AMBIENT = {
    "police": """Zeta veintiuno en Vinewood, sin novedad.
Zeta catorce termina la comprobación en La Mesa.
Patrulla seis disponible junto al parque de espejos.
Sala, nos incorporamos a la ronda de Rockford Hills.
Unidad nueve en el acceso norte de Del Perro.
Zeta treinta y dos, tráfico fluido en Mission Row.
Patrulla once revisa el aviso de la plaza.
Ya estamos en Strawberry, continuamos el recorrido.
Unidad cuatro confirma llegada a la estación.
Sala, hemos localizado al informante en Burton.
Zeta dieciocho regresa a su demarcación.
Patrulla dos solicita relevo en el cruce.
En West Vinewood queda libre el carril derecho.
Unidad veintisiete atendiendo una incidencia menor.
Zeta cinco queda pendiente de instrucciones.
Nos retiramos de Vespucci, servicio finalizado.""",
    "dispatch_112": """Central a unidad siete, aviso en Hawick.
Se recibe una llamada desde la zona portuaria.
Equipo de apoyo, confirmen disponibilidad en el norte.
Queda anulada la salida anterior por aviso duplicado.
Nueva ubicación en la carretera de Paleto.
Se informa de retenciones en la circunvalación sur.
Prioridad normal para la incidencia de Alta.
El responsable solicita contacto con coordinación.
Central mantiene el aviso en seguimiento.
A las unidades de Del Perro, revisen el acceso oeste.
La llamada corresponde a la calle del taller.
Servicio coordinado con el equipo sanitario.
Se actualiza el punto de encuentro al aparcamiento.
El recurso más próximo puede confirmar su llegada.
Por favor, indiquen si necesitan otro recurso.
El aviso queda asignado a la unidad del sector.""",
    "fire": """Bomba tres regresa al parque de La Mesa.
Escala dos disponible en el distrito oeste.
Dotación cinco inspecciona el humo de Cypress Flats.
Sala, la alarma del almacén ha cesado.
Bomba siete revisa la toma de agua.
Unidad de rescate llega al acceso sur.
El equipo de bomberos confirma la evacuación.
Escala cuatro permanece en reserva en Burton.
Dotación seis informa de ventilación terminada.
Bomba uno sale hacia el polígono industrial.
El responsable pide mantener libre la entrada.
Sala, comprobación del edificio completada.
Equipo tres releva a la dotación anterior.
Se prepara el regreso desde Vinewood Hills.
La dotación revisa el cuadro eléctrico del local.
Rescate dos continúa la inspección exterior.""",
    "ems": """SVB cuatro en traslado al hospital.
UVI dos disponible en el área de urgencias.
Equipo sanitario siete confirma llegada a Davis.
Sala, iniciamos valoración del paciente.
La ambulancia tres regresa a su base.
VIR uno solicita acceso por la entrada lateral.
SVB seis espera confirmación del centro receptor.
Equipo cuatro termina la asistencia en Burton.
UVI cinco sale hacia el aviso de Hawick.
El traslado se coordina con el hospital del centro.
Sanitarios dos disponen de una camilla adicional.
Sala, estamos junto al punto de encuentro.
Ambulancia ocho queda libre para otro servicio.
El equipo solicita unos minutos de observación.
VIR tres confirma el relevo de la unidad anterior.
SVB nueve termina el traslado en urgencias.""",
    "tow": """Plataforma dos en la circunvalación sur.
Grúa cuatro llega al taller de La Mesa.
Asistencia seis confirma que la vía queda libre.
Plataforma uno sale hacia el puerto.
Grúa tres espera al conductor en Del Perro.
Sala, retirada completada en la avenida.
Asistencia siete circula hacia el punto indicado.
La plataforma cinco queda disponible en base.
Grúa dos termina el traslado al depósito.
Unidad ocho solicita acceso al aparcamiento.
Asistencia cuatro confirma recepción del vehículo.
Plataforma seis continúa por la carretera del norte.
El servicio de grúa necesita espacio en el arcén.
Grúa nueve regresa después de la retirada.
Asistencia uno localiza el vehículo averiado.
Plataforma tres confirma el destino del traslado.""",
    "forensics": """Equipo de inspección llega al punto acordado.
Coordinación forense confirma el acceso al recinto.
Sala, iniciamos la documentación de la escena.
El equipo solicita mantener el perímetro despejado.
Inspección dos informa de que está preparada.
Forense tres se dirige al lugar del aviso.
El responsable confirma la recepción del expediente.
Documentación de la escena en curso.
Equipo de inspección espera a coordinación.
Sala, hemos finalizado la revisión exterior.
La diligencia continúa en el acceso principal.
Equipo forense disponible para otro aviso.
Se coordina el traslado con el servicio asignado.
Forense uno confirma el punto de encuentro.
Inspección cuatro termina la toma de referencias.
El equipo regresa a la sede de coordinación.""",
}

# Native zone codes, checked against Cfx's GTA V zone reference.
ZONES = {
    "ALTA":"Alta", "AIRP":"aeropuerto de Los Santos", "ARMYB":"Fort Zancudo",
    "BEACH":"playa de Vespucci", "BHAMCA":"Banham Canyon", "BURTON":"Burton",
    "CHAMH":"Chamberlain Hills", "CHIL":"Vinewood Hills", "CHU":"Chumash",
    "CYPRE":"Cypress Flats", "DAVIS":"Davis", "DELBE":"playa de Del Perro",
    "DELPE":"Del Perro", "DELSOL":"La Puerta", "DESRT":"desierto de Senora",
    "DOWNT":"centro de Los Santos", "DTVINE":"Downtown Vinewood", "EAST_V":"East Vinewood",
    "EBURO":"El Burro Heights", "ELYSIAN":"Elysian Island", "GRAPES":"Grapeseed",
    "GREATC":"Great Chaparral", "HAWICK":"Hawick", "HORS":"hipódromo de Vinewood",
    "JAIL":"Bolingbroke", "KOREAT":"Little Seoul", "LAGO":"Lago Zancudo",
    "LMESA":"La Mesa", "LOSPUER":"La Puerta", "MIRR":"Mirror Park",
    "MORN":"Morningwood", "MTCHIL":"monte Chiliad", "MURRI":"Murrieta Heights",
    "NCHU":"North Chumash", "PALETO":"Paleto Bay", "PALFOR":"bosque de Paleto",
    "PBLUFF":"Pacific Bluffs", "PBOX":"Pillbox Hill", "RANCHO":"Rancho",
    "RICHM":"Richman", "ROCKF":"Rockford Hills", "SANDY":"Sandy Shores",
    "SKID":"Mission Row", "STRAW":"Strawberry", "VESP":"Vespucci",
    "VINE":"Vinewood", "VCANA":"canales de Vespucci", "WVINE":"West Vinewood",
    "ZANCUDO":"río Zancudo", "TEXTI":"Textile City",
}
LETTERS = dict(zip("abcdefghijklmnopqrstuvwxyz", [
    "alfa","bravo","charlie","delta","eco","foxtrot","golf","hotel","india",
    "juliett","kilo","lima","mike","noviembre","óscar","papá","quebec",
    "romeo","sierra","tango","uniforme","víctor","whisky","equis","yanki","zulú"]))
DIGITS = ["cero","uno","dos","tres","cuatro","cinco","seis","siete","ocho","nueve"]
FRAGMENTS = {
    "prefix_plate":"Sala, compruebo matrícula.",
    "suffix_confirm":"¿Confirmado?",
    "status_clean":"Sin requisitorias ni incidentes.",
    "status_stolen":"Figura con alerta activa.",
    "status_bolo":"Consta un aviso activo.",
    "status_warrant":"Consta una orden activa.",
    "context_night":"En horario nocturno.",
    "context_wet":"Con calzada mojada.",
}
for i, word in enumerate(DIGITS): FRAGMENTS["digit_"+str(i)] = word
for letter, word in LETTERS.items(): FRAGMENTS["letter_"+letter] = word
for code, word in ZONES.items(): FRAGMENTS["zone_"+code] = word
for key, word in zip(["turismo","furgoneta","todoterreno","moto","camion"],
                     ["turismo","furgoneta","todoterreno","moto","camión"]): FRAGMENTS["type_"+key] = word
for key in ["negro","blanco","gris","rojo","azul","verde","amarillo"]: FRAGMENTS["color_"+key] = key

BOILERPLATE = {
    "La referencia del aviso queda confirmada", "El acceso indicado por sala está confirmado",
    "Seguiremos informando por el canal asignado", "Quedamos atentos a cualquier actualización",
    "El punto de encuentro figura en el aviso", "Coordinamos la novedad con el responsable",
    "Tomamos como referencia el acceso principal", "Anoten la novedad en el parte de servicio",
}
SHORT = ["Copiado.", "Enterado.", "En ello.", "Voy saliendo.", "Recibido, sala.",
         "Un momento, lo compruebo.", "Perdón, carril izquierdo.", "De acuerdo.",
         "Afirmativo.", "Lo tengo.", "Seguimos.", "Nos acercamos.", "Adelante.", "Entendido.",
         "Ya vamos.", "Queda anotado.", "Lo reviso.", "Sin cambios.", "Permanezca a la escucha.",
         "Un segundo.", "Correcto.", "Vale, continuamos.", "Procedemos.", "Aviso recibido.",
         "A ver, confirmado.", "Disculpe, ya le oigo.", "Sí, adelante.", "Gracias, sala.",
         "Enseguida.", "Acusamos recibo.", "Salimos ahora.", "Lo comunicaremos."]

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def save(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + ".tmp")
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    os.replace(tmp, path)

def gta_running():
    if os.name != "nt": return False
    result = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/FO", "CSV", "/NH"],
                            capture_output=True, text=True, check=True, creationflags=0x08000000)
    return '"GTA5.exe"' in result.stdout

def plans():
    roster = read(HERE / "voices_roster_v2.json")["voices"]
    pools = {service:[v for v in roster if v["service"] == service] for service in AMBIENT}
    ambient = []
    for service, lines in AMBIENT.items():
        for i, line in enumerate(lines.splitlines()):
            voice = pools[service][i % len(pools[service])]
            ambient.append(dict(file=f"ambient_{service}_{i:02}.wav", text=line, speaker_id=voice["speaker_id"]))
    central = pools["dispatch_112"][:2]
    patrol = pools["police"][:2]
    stitch = []
    for key, text in FRAGMENTS.items():
        for voice in central + patrol:
            sid = voice["speaker_id"]
            stitch.append(dict(key=key, file=f"{key}_{sid}.wav", text=text, speaker_id=sid))
    bank = read(ROOT / "audio" / "voices_es_es_v3" / "voices_manifest.json")["entries"]
    patch = []
    for entry in bank:
        old = entry["text"]
        if ". " not in old: continue
        prefix, suffix = old.rsplit(". ", 1)
        if suffix.rstrip(".!?") not in BOILERPLATE: continue
        # Most utterances need no ending. Short confirmations occur at most four times.
        index = len(patch)
        ending = SHORT[index // 8] if index % 8 == 0 and index // 8 < len(SHORT) else ""
        text = prefix + "." + (" " + ending if ending else "")
        patch.append(dict(file="v4_" + entry["file"], dialogue_id=entry["dialogue_id"],
                          variant=entry["variant"], turn_index=entry["turn_index"],
                          speaker_id=entry["speaker_id"], old_text=old, text=text))
    return {"ambient":ambient, "stitch":stitch, "patch":patch}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--plan", action="store_true")
    ap.add_argument("--check-out", action="store_true")
    ap.add_argument("--group", choices=["all","ambient","stitch","patch"], default="all")
    args = ap.parse_args()
    plan = plans()
    groups = list(plan) if args.group == "all" else [args.group]
    print("plan", {k:len(v) for k,v in plan.items()}, flush=True)
    if args.plan:
        save(ROOT / "src" / "EcoComms" / "data" / "dialogues_es_es_v4_patch.json",
             {"version":4, "entries":plan["patch"]})
        return
    if args.check_out:
        failed = 0
        for group in groups:
            folder = OUT / group
            name = "dialogues_es_es_v4_patch.json" if group == "patch" else "voices_manifest.json"
            manifest = folder / name
            entries = read(manifest)["entries"] if manifest.exists() else []
            by_file = {e["file"]:e for e in entries}
            bad = 0
            for job in plan[group]:
                e = by_file.get(job["file"])
                path = folder / job["file"]
                if not e or not path.exists() or e.get("text") != job["text"] or e.get("sha256") != sha256_file(str(path)):
                    bad += 1
            print(group, "expected", len(plan[group]), "valid", len(plan[group])-bad,
                  "voices", len({e["speaker_id"] for e in entries}), flush=True)
            failed += bad
        sys.exit(1 if failed else 0)
    if gta_running(): raise SystemExit("GTA5.exe activo. No se inicia Chatterbox.")
    import numpy as np
    import torch
    if not torch.cuda.is_available(): raise SystemExit("CUDA no disponible.")
    from chatterbox.tts import ChatterboxTTS
    ckpt = HERE / "models_chatterbox_es_es"
    if not (ckpt / "t3_es_es.safetensors").exists(): raise SystemExit("Falta el modelo local.")
    model = ChatterboxTTS.from_local(str(ckpt), "cuda", t3_filename="t3_es_es.safetensors",
                                    s3gen_filename="s3gen_v3.pt")
    count = 0
    for group in groups:
        folder = OUT / group
        folder.mkdir(parents=True, exist_ok=True)
        manifest = folder / ("dialogues_es_es_v4_patch.json" if group == "patch" else "voices_manifest.json")
        previous = {e["file"]:e for e in read(manifest)["entries"]} if manifest.exists() else {}
        def checkpoint():
            save(manifest, {"version":4, "language":"es_ES", "target_rms_dbfs":TARGET_RMS,
                            "entries":[previous[j["file"]] for j in plan[group] if j["file"] in previous]})
        for job in plan[group]:
            path = folder / job["file"]
            ref = HERE / "cast_refs" / (job["speaker_id"] + ".wav")
            ref_hash = sha256_file(str(ref))
            e = previous.get(job["file"])
            if e and path.exists() and e.get("text")==job["text"] and e.get("ref_hash")==ref_hash and e.get("sha256")==sha256_file(str(path)):
                continue
            if gta_running():
                checkpoint()
                raise SystemExit("GTA5.exe iniciado. Generación detenida sin modificar v3.")
            seed = int(hashlib.sha256(job["file"].encode()).hexdigest()[:8],16)
            torch.manual_seed(seed)
            start = time.time()
            wav = model.generate(job["text"], audio_prompt_path=str(ref), exaggeration=.48,
                                 cfg_weight=.5, temperature=.8, language_id="es")
            a = np.asarray(wav.squeeze(0).detach().cpu().numpy(), dtype=np.float64)
            if model.sr != SR:
                from scipy.signal import resample_poly
                g = math.gcd(SR, model.sr)
                a = resample_poly(a, SR//g, model.sr//g)
            a = normalize(trim_silence(a, SR))
            tmp = str(path) + ".tmp"
            write_wav(tmp, a)
            os.replace(tmp, path)
            lead, tail = measure_silence(a, SR)
            previous[job["file"]] = dict(job, ref_hash=ref_hash, sha256=sha256_file(str(path)),
                duration_ms=int(len(a)*1000/SR), rms_dbfs=round(20*math.log10(float(np.sqrt(np.mean(a*a)))),2),
                peak_dbfs=round(20*math.log10(float(np.max(np.abs(a)))),2),
                lead_silence_ms=lead, tail_silence_ms=tail)
            count += 1
            print("[v4]", group, len(previous), "/", len(plan[group]), job["file"],
                  "seconds", round(time.time()-start,1), flush=True)
            if count % 10 == 0: checkpoint()
        checkpoint()
    torch.cuda.empty_cache()

if __name__ == "__main__": main()
