#!/usr/bin/env python3
"""Additive Spanish Voice Pack v5 generator (Chatterbox CUDA + cast_refs).
Outputs 100 natural Peninsular Spanish WAVs (24 kHz / 16-bit / mono, -15.2 dBFS RMS)
under audio/voices_es_es_v5/ plus src/EcoComms/data/dialogues_es_es_v5.json.
Never touches v1, v2, v3, or v4 audio banks.
"""
import argparse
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
OUT = ROOT / "audio" / "voices_es_es_v5"
DIALOGUES_OUT = ROOT / "src" / "EcoComms" / "data" / "dialogues_es_es_v5.json"

os.environ.setdefault("HF_HOME", str(HERE / "hf_cache"))
os.environ.setdefault("HF_HUB_DISABLE_XET", "1")
sys.path.insert(0, str(HERE / "vendor" / "space_chatterbox" / "chatterbox" / "src"))
from generate_voices import SR, TARGET_RMS, trim_silence, normalize, write_wav, measure_silence, sha256_file


DIALOGUES_V5 = [
    {
        "id": "gc_patrol_assign",
        "services": ["dispatch_112", "police"],
        "trigger": "CalloutStartedEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("central", "dispatch_112", "central", "routine", "disp_f1", 280,
                     "COS 062 a Sierra catorce, nos entra llamada por vehículo sospechoso merodeando en una finca de Grapeseed."),
                    ("police_1", "police", "patrol", "routine", "pol_z_m3", 260,
                     "Sierra catorce, recibido, central. Salimos por la comarcal norte, llegamos en tres minutos."),
                    ("central", "dispatch_112", "central", "routine", "disp_f1", 260,
                     "Afirmativo, Sierra. El propietario indica que van dos ocupantes con linternas."),
                    ("police_1", "police", "patrol", "calm", "pol_z_m3", 300,
                     "Entendido, nos aproximamos sin rotativos para no alertarles. Mantengo el canal."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("central", "dispatch_112", "central", "routine", "disp_m2", 280,
                     "COS a Sierra veintiuno, reyerta en el exterior del área de servicio de Paleto."),
                    ("police_1", "police", "patrol", "urgent", "pol_z_f3", 260,
                     "Sierra veintiuno, copiado. Vamos en prioritario desde la salida sur."),
                    ("central", "dispatch_112", "central", "routine", "disp_m2", 260,
                     "Recibido, Sierra. Hay otro indicativo de apoyo en camino."),
                    ("police_1", "police", "patrol", "calm", "pol_z_f3", 300,
                     "Muy bien, avisamos al llegar para confirmar situación."),
                ],
            },
        ],
    },
    {
        "id": "gc_traffic_stop_highway",
        "services": ["dispatch_112", "police"],
        "trigger": "TrafficStopStartedEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("police_1", "police", "traffic", "routine", "pol_traf_m1", 280,
                     "COS 062 de Tráfico doce. Damos el alto a un turismo en el arcén de la autovía del este, exceso de velocidad."),
                    ("central", "dispatch_112", "central", "routine", "disp_f2", 260,
                     "Adelante Tráfico doce, deme matrícula cuando pueda y asegure el arcén."),
                    ("police_1", "police", "traffic", "routine", "pol_traf_m1", 280,
                     "Señalización activada y chaleco puesto. Pedimos permiso de conducir y comprobamos etilometría."),
                    ("central", "dispatch_112", "central", "routine", "disp_f2", 300,
                     "Correcto, indicativo. Quedamos a la escucha por si solicita grúa o refuerzo."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("police_1", "police", "traffic", "routine", "pol_traf_f1", 280,
                     "Central Tráfico ocho, control preventivo en la incorporación de Great Ocean."),
                    ("central", "dispatch_112", "central", "routine", "disp_m1", 260,
                     "Recibido, Tráfico ocho. ¿Necesita confirmación de seguro e ITV del vehículo retenido?"),
                    ("police_1", "police", "traffic", "routine", "pol_traf_f1", 260,
                     "Sí, por favor, el conductor no lleva la documentación encima. Mantengo contacto visual."),
                    ("central", "dispatch_112", "central", "routine", "disp_m1", 300,
                     "Enseguida le paso filiación y titularidad por terminal."),
                ],
            },
        ],
    },
    {
        "id": "gc_pursuit_county",
        "services": ["dispatch_112", "police"],
        "trigger": "EmergencyRadioEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("police_1", "police", "traffic", "urgent", "pol_traf_m1", 240,
                     "¡COS 062, seguimiento en autovía! El turismo hace caso omiso a las señales y circula en sentido contrario."),
                    ("central", "dispatch_112", "central", "urgent", "disp_m1", 260,
                     "¡Atención a las unidades de la comarca! Cóndor dos sube a zona y USECIC corta la salida siguiente."),
                    ("air", "police", "air", "urgent", "pol_air_m1", 260,
                     "Cóndor en visual sobre el fugado, supera los ciento sesenta por el carril izquierdo."),
                    ("tactical", "police", "tactical", "urgent", "pol_uip_m1", 300,
                     "USECIC en posición en el enlace, preparamos dispositivo de detención controlada."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("police_1", "police", "traffic", "urgent", "pol_traf_f1", 240,
                     "¡Central, el conductor acelera hacia la carretera de Sandy Shores! Mantenemos distancia de seguridad."),
                    ("central", "dispatch_112", "central", "urgent", "disp_f3", 260,
                     "Copiado, Tráfico ocho. Se autoriza cierre preventivo del cruce norte."),
                    ("air", "police", "air", "routine", "pol_air_m1", 280,
                     "Cóndor confirma que toma el desvío de tierra hacia el embalse."),
                ],
            },
        ],
    },
    {
        "id": "pol_local_disturbance",
        "services": ["dispatch_112", "police"],
        "trigger": "CalloutStartedEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("central", "dispatch_112", "central", "routine", "disp_f1", 280,
                     "Emisora 092 a indicativo Alfa cinco, quejas vecinales por música alta y discusiones en Del Perro."),
                    ("police_1", "police", "patrol", "routine", "pol_z_m1", 260,
                     "Alfa cinco, copiado. Estamos a dos manzanas, nos acercamos ahora mismo."),
                    ("central", "dispatch_112", "central", "routine", "disp_f1", 260,
                     "El requirente espera en el portal número cuatro, solicitan mediación policial."),
                    ("police_1", "police", "patrol", "calm", "pol_z_m1", 300,
                     "En el punto, central. Hablamos con los implicados para restablecer la convivencia."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("central", "dispatch_112", "central", "routine", "disp_m3", 280,
                     "092 a patrulla municipal nueve, vehículo mal estacionado bloqueando salida de emergencias en Rockford."),
                    ("police_1", "police", "patrol", "routine", "pol_z_f1", 260,
                     "Recibido, 092. Vamos hacia allá; si no aparece el titular pediremos grúa municipal."),
                    ("central", "dispatch_112", "central", "routine", "disp_m3", 280,
                     "Perfecto, indiquen cuando queden libres para nuevo cometido."),
                ],
            },
        ],
    },
    {
        "id": "pol_pursuit_visual_update",
        "services": ["dispatch_112", "police"],
        "trigger": "EmergencyRadioEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("police_1", "police", "patrol", "urgent", "pol_z_m2", 240,
                     "¡Sala 091, Zeta diez en seguimiento por la avenida de Alta! Se salta semáforo en rojo hacia el centro."),
                    ("central", "dispatch_112", "central", "urgent", "disp_m1", 260,
                     "Canal prioritario abierto, Zeta diez. Cierres en las transversales, Cóndor actualiza rumbo."),
                    ("air", "police", "air", "urgent", "pol_air_m1", 260,
                     "Cóndor en vertical, el vehículo gira bruscamente hacia el callejón de Mission Row."),
                    ("police_1", "police", "patrol", "urgent", "pol_z_m2", 300,
                     "¡En visual! Acaba de detener la marcha, nos bajamos con armas prevenidas."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("police_1", "police", "patrol", "urgent", "pol_z_f2", 240,
                     "¡Zeta cuatro, el sospechoso toma sentido prohibido por Vespucci! Solicito unidades de cierre."),
                    ("central", "dispatch_112", "central", "urgent", "disp_f3", 260,
                     "Recibido, Zeta cuatro, indicativos próximos acudan al sector de canales sin invadir trayectoria."),
                    ("command", "police", "command", "urgent", "pol_cmd_m1", 280,
                     "Jefe de sala, confirmo autorización de bloqueo si reduce la velocidad por debajo de cuarenta."),
                ],
            },
        ],
    },
    {
        "id": "pol_contraband_found",
        "services": ["dispatch_112", "police"],
        "trigger": "EmergencyRadioEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("police_1", "police", "patrol", "routine", "pol_z_m3", 280,
                     "Sala 091 de Zeta seis, durante el registro hemos intervenido sustancia estupefaciente y un arma blanca."),
                    ("central", "dispatch_112", "central", "routine", "disp_f2", 260,
                     "Recibido, Zeta seis. Procedan a la detención y mantengan cadena de custodia de los efectos."),
                    ("sci", "police", "sci", "routine", "pol_sci_f1", 260,
                     "Policía Científica anotando precinto e indicios para el acta de intervención."),
                    ("police_1", "police", "patrol", "calm", "pol_z_m3", 300,
                     "Informado de derechos al detenido, pasamos a redactar atestado en comisaría."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("police_1", "police", "patrol", "routine", "pol_z_f3", 280,
                     "Central, localizamos munición sin guía y documentación manipulada en la guantera."),
                    ("central", "dispatch_112", "central", "routine", "disp_m2", 260,
                     "Queda registrado en sala. ¿Requieren indicativo de traslado o grúa para inmovilizar el turismo?"),
                    ("police_1", "police", "patrol", "routine", "pol_z_f3", 300,
                     "Afirmativo, solicito grúa para depósito municipal, al detenido lo trasladamos nosotros."),
                ],
            },
        ],
    },
    {
        "id": "pol_backup_responding",
        "services": ["dispatch_112", "police"],
        "trigger": "EmergencyRadioEvent",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("police_1", "police", "patrol", "urgent", "pol_z_m1", 260,
                     "Zeta cinco en apoyo hacia su posición, estamos entrando por la avenida principal a menos de un minuto."),
                    ("police_2", "police", "tactical", "urgent", "pol_uip_m1", 260,
                     "Indicativo UPR también se incorpora para asegurar el perímetro exterior."),
                    ("central", "dispatch_112", "central", "routine", "disp_f1", 280,
                     "Confirmado por sala, dos patrullas convergiendo en el punto."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("police_1", "police", "patrol", "urgent", "pol_z_f1", 260,
                     "Indicativo de apoyo en camino con prioritarios, comuniquen si hay heridos o fuga a pie."),
                    ("command", "police", "command", "routine", "pol_cmd_f1", 260,
                     "Mando de dispositivo, acudan por el acceso sur y dejen paso libre a ambulancias."),
                    ("central", "dispatch_112", "central", "routine", "disp_m1", 280,
                     "Recibido por todas las unidades en el canal."),
                ],
            },
        ],
    },
    {
        "id": "eco_station_greeting",
        "services": ["dispatch_112", "police"],
        "trigger": "StationEntered",
        "requires_dead": False,
        "variants": [
            {
                "variant": 1,
                "turns": [
                    ("police_1", "police", "command", "calm", "pol_cmd_f1", 240,
                     "Buenas compañero, sala de turnos lista. Tiene el vestuario a su derecha y la armería abierta para recoger servicio."),
                    ("central", "dispatch_112", "central", "routine", "disp_f1", 280,
                     "Sala 091 activa en el distrito, en cuanto marque disponibilidad le pasamos los avisos de zona."),
                ],
            },
            {
                "variant": 2,
                "turns": [
                    ("police_1", "police", "command", "calm", "pol_cmd_m1", 240,
                     "Bienvenido al puesto de mando. Puede cambiar de vehículo oficial en el garaje o ponerse el uniforme en vestuarios."),
                    ("central", "dispatch_112", "central", "routine", "disp_m2", 280,
                     "Canal operativo comprobado, compañero. Buen servicio."),
                ],
            },
        ],
    },
]

AMBIENT_V5 = [
    ("police", "pol_z_m1", "Zeta veinte entrando en La Mesa en turno de tarde, sin novedad."),
    ("police", "pol_z_m2", "Sala 091, indicativo Zeta ocho vigilando los accesos a Del Perro."),
    ("police", "pol_z_m3", "Sierra tres en patrulla rural por Sandy Shores, carreteras despejadas."),
    ("police", "pol_z_m4", "Sierra nueve finaliza ronda en Paleto Bay y regresa hacia la comarcal."),
    ("police", "pol_z_f1", "Alfa dos de Policía Local revisando la zona peatonal de Vespucci."),
    ("police", "pol_z_f2", "Zeta diecisiete comprueba vehículo abandonado en Mirror Park, todo correcto."),
    ("police", "pol_z_f3", "Sierra quince en el puerto comercial, sin incidencias."),
    ("police", "pol_traf_m1", "Tráfico nueve finaliza control preventivo en el túnel oeste, sin positivos."),
    ("police", "pol_traf_f1", "Tráfico cuatro en la incorporación sur, circulación fluida en ambos sentidos."),
    ("police", "pol_uip_m1", "UPR cuatro cerrando dispositivo en la plaza del ayuntamiento, sin incidentes."),
    ("police", "pol_cmd_m1", "Mando de guardia en central, se recuerda revisar el estado de los chalecos en cambio de turno."),
    ("police", "pol_air_m1", "Cóndor uno sobrevolando Vinewood Hills, visibilidad óptima."),
    ("dispatch_112", "disp_f1", "COS 062 a indicativos de zona norte, precaución por niebla densa en la comarcal."),
    ("dispatch_112", "disp_f2", "Sala 091 recuerda mantener geolocalización activa al cambiar de cuadrante."),
    ("dispatch_112", "disp_f3", "Central 092 solicita un coche libre para corte puntual en Davis."),
    ("dispatch_112", "disp_m1", "Aviso de 091 a todas las patrullas, control rutinario en estación central finalizado."),
    ("dispatch_112", "disp_m2", "COS 062 confirma tráfico lento en el enlace de la autovía de Paleto."),
    ("dispatch_112", "disp_m3", "Sala 091, turno de noche operativo y escuchando en el canal principal."),
    ("dispatch_112", "disp_f1", "Central 112 coordina con grúa municipal retirada de turismo averiado."),
    ("dispatch_112", "disp_m1", "Atención a patrullas del distrito oeste, queda restablecido el tráfico en la avenida principal."),
    ("fire", "fire_cent_f1", "Parque de bomberos cuatro confirma revisión de bocas de riego en Hawick."),
    ("fire", "fire_cmd_m1", "Jefe de guardia de bomberos en base, bomba urbana pesada lista para salida."),
    ("fire", "fire_crew_f1", "Dotación dos regresando al parque tras falsa alarma de humo."),
    ("fire", "fire_crew_m1", "Autoescala tres comprobando accesos de emergencia en el polígono este."),
    ("ems", "ems_coord_f1", "Centro coordinador SAMUR 112, UVI móvil tres disponible en zona centro."),
    ("ems", "ems_doc_m1", "UVI móvil dos realiza relevo en urgencias, operativos en cinco minutos."),
    ("ems", "ems_tes_f1", "SVB siete en camino a base tras traslado estable al hospital general."),
    ("ems", "ems_tes_m2", "VIR cuatro de SAMUR cubre el distrito de Vespucci hasta nuevo aviso."),
    ("tow", "tow_cent_f1", "Central de grúas MAPFRE, unidad doce libre en la circunvalación sur."),
    ("tow", "tow_urb_m1", "Grúa urbana cinco terminando servicio en La Mesa, quedamos disponibles."),
    ("tow", "tow_urb_f1", "Asistencia siete entrando en Rockford Hills para recogida de vehículo."),
    ("tow", "tow_hvy_m1", "Plataforma pesada uno regresando a base tras despejar carril derecho."),
]

STATUS_CUES_V5 = [
    ("status_on_duty", "dispatch_112", "disp_f1", "Sala 091, alta en el servicio confirmada. Queda en escucha en canal principal."),
    ("status_on_duty", "police", "pol_z_m2", "Central, nos incorporamos a la patrulla, indicativo operativo y disponible."),
    ("status_available", "dispatch_112", "disp_m1", "Recibido, anotado como disponible para nuevos avisos."),
    ("status_available", "police", "pol_z_f1", "Quedamos libres en zona, disponibles en el canal."),
    ("status_busy", "dispatch_112", "disp_f2", "Anotado no disponible temporalmente por gestiones internas."),
    ("status_busy", "police", "pol_z_m3", "Ocupados momentáneamente con diligencias, avisamos al liberar."),
    ("status_enroute", "dispatch_112", "disp_m2", "Confirmado en camino, tiempo estimado actualizado en pantalla."),
    ("status_enroute", "police", "pol_z_m1", "Salimos en camino hacia el punto indicado."),
    ("status_on_scene", "dispatch_112", "disp_f3", "Recibida llegada al lugar, nos mantienen informados."),
    ("status_on_scene", "police", "pol_z_f2", "Ya estamos en el punto, procedemos a valorar la incidencia."),
    ("status_code4", "dispatch_112", "disp_m3", "Comprendido, incidencia finalizada sin novedad y cerrada."),
    ("status_code4", "police", "pol_z_m4", "Situación controlada en el lugar, volvemos a patrulla ordinaria."),
    ("pursuit", "police", "pol_cmd_m1", "¡Atención en la malla, seguimiento activo, extremen precauciones!"),
    ("pursuit", "police", "pol_z_f2", "¡Central, vehículo emprendiendo la huida, inicio seguimiento!"),
]


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def save_json(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + ".tmp")
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    os.replace(tmp, path)


def gta_running():
    if os.name != "nt":
        return False
    res = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTA5.exe", "/FO", "CSV", "/NH"],
                         capture_output=True, text=True, encoding="utf-8", errors="replace",
                         check=True, creationflags=0x08000000)
    return '"GTA5.exe"' in (res.stdout or "")


def build_plan():
    roster = {v["speaker_id"]: v for v in read_json(HERE / "voices_roster_v2.json")["voices"]}
    jobs = []
    dialogues_json = {"version": 5, "locale": "es_es", "dialogues": []}

    for d in DIALOGUES_V5:
        d_out = {
            "id": d["id"],
            "services": d["services"],
            "trigger": d["trigger"],
            "requires_dead": d["requires_dead"],
            "variants": [],
        }
        for v in d["variants"]:
            v_out = {"variant": v["variant"], "turns": []}
            for t_idx, (role, svc, prefer, emotion, spk_id, pause_ms, text) in enumerate(v["turns"]):
                voice = roster[spk_id]
                v_out["turns"].append({
                    "role": role,
                    "service": svc,
                    "prefer": prefer,
                    "emotion": emotion,
                    "text": text,
                    "pause_after_ms": pause_ms,
                })
                fname = f"v5_dlg_{d['id']}_v{v['variant']}_t{t_idx}_k1.wav"
                jobs.append({
                    "file": fname,
                    "dialogue_id": d["id"],
                    "variant": v["variant"],
                    "turn_index": t_idx,
                    "take": 1,
                    "speaker_id": spk_id,
                    "service": svc,
                    "role": role,
                    "prefer": prefer,
                    "intent": "",
                    "gender": voice["gender"],
                    "emotion": emotion,
                    "dsp_profile": voice["dsp_profile"],
                    "exaggeration": 0.54 if emotion == "urgent" else voice["base_exaggeration"],
                    "cfg_weight": voice["cfg_weight"],
                    "text": text,
                    "pause_after_ms": pause_ms,
                })
            d_out["variants"].append(v_out)
        dialogues_json["dialogues"].append(d_out)

    for idx, (svc, spk_id, text) in enumerate(AMBIENT_V5):
        voice = roster[spk_id]
        jobs.append({
            "file": f"v5_amb_{svc}_{idx:02d}.wav",
            "dialogue_id": "",
            "variant": 0,
            "turn_index": 0,
            "take": 1,
            "speaker_id": spk_id,
            "service": svc,
            "role": voice["role_group"],
            "prefer": voice["role_group"],
            "intent": "ambient",
            "gender": voice["gender"],
            "emotion": "routine",
            "dsp_profile": voice["dsp_profile"],
            "exaggeration": voice["base_exaggeration"],
            "cfg_weight": voice["cfg_weight"],
            "text": text,
            "pause_after_ms": 0,
        })

    for idx, (intent, svc, spk_id, text) in enumerate(STATUS_CUES_V5):
        voice = roster[spk_id]
        jobs.append({
            "file": f"v5_cue_{intent}_{idx:02d}.wav",
            "dialogue_id": "",
            "variant": 0,
            "turn_index": 0,
            "take": 1,
            "speaker_id": spk_id,
            "service": svc,
            "role": voice["role_group"],
            "prefer": voice["role_group"],
            "intent": intent,
            "gender": voice["gender"],
            "emotion": "urgent" if intent == "pursuit" else "routine",
            "dsp_profile": voice["dsp_profile"],
            "exaggeration": 0.54 if intent == "pursuit" else voice["base_exaggeration"],
            "cfg_weight": voice["cfg_weight"],
            "text": text,
            "pause_after_ms": 0,
        })

    return jobs, dialogues_json


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--plan", action="store_true")
    ap.add_argument("--check-out", action="store_true")
    args = ap.parse_args()

    jobs, dialogues_json = build_plan()
    if args.plan:
        for job in jobs:
            ref = HERE / "cast_refs" / (job["speaker_id"] + ".wav")
            if not ref.is_file():
                raise SystemExit(f"Falta cast_ref: {ref}")
        save_json(DIALOGUES_OUT, dialogues_json)
        print("v5 plan OK:", len(jobs), "WAVs ->", DIALOGUES_OUT, flush=True)
        return

    manifest_path = OUT / "voices_manifest.json"
    if args.check_out:
        if not manifest_path.is_file():
            raise SystemExit(f"Falta manifiesto: {manifest_path}")
        entries = read_json(manifest_path).get("entries", [])
        by_file = {e["file"]: e for e in entries}
        bad = 0
        for job in jobs:
            e = by_file.get(job["file"])
            wav = OUT / job["file"]
            if not e or not wav.is_file() or e.get("text") != job["text"] or e.get("sha256") != sha256_file(str(wav)):
                bad += 1
        print("v5 check-out expected", len(jobs), "valid", len(jobs) - bad,
              "voices", len({e["speaker_id"] for e in entries}), flush=True)
        sys.exit(1 if bad else 0)

    if gta_running():
        raise SystemExit("GTA5.exe activo. No se inicia Chatterbox.")

    save_json(DIALOGUES_OUT, dialogues_json)
    OUT.mkdir(parents=True, exist_ok=True)

    import numpy as np
    import torch
    if not torch.cuda.is_available():
        raise SystemExit("CUDA no disponible.")
    from chatterbox.tts import ChatterboxTTS

    ckpt = HERE / "models_chatterbox_es_es"
    if not (ckpt / "t3_es_es.safetensors").is_file():
        raise SystemExit("Falta el modelo local de Chatterbox.")
    model = ChatterboxTTS.from_local(
        str(ckpt), "cuda", t3_filename="t3_es_es.safetensors", s3gen_filename="s3gen_v3.pt"
    )

    previous = {e["file"]: e for e in read_json(manifest_path).get("entries", [])} if manifest_path.is_file() else {}

    def checkpoint():
        ordered = [previous[j["file"]] for j in jobs if j["file"] in previous]
        save_json(manifest_path, {
            "version": 5,
            "language": "es_ES",
            "sample_rate": SR,
            "bits": 16,
            "channels": 1,
            "target_rms_dbfs": TARGET_RMS,
            "peak_ceiling_dbfs": -1.0,
            "expected_turns": len(jobs),
            "generated": len(ordered),
            "failed": len(jobs) - len(ordered),
            "speaker_count": len({e["speaker_id"] for e in ordered}),
            "speakers": sorted({e["speaker_id"] for e in ordered}),
            "entries": ordered,
        })

    generated_now = 0
    for job in jobs:
        wav_path = OUT / job["file"]
        ref = HERE / "cast_refs" / (job["speaker_id"] + ".wav")
        ref_hash = sha256_file(str(ref))
        old = previous.get(job["file"])
        if old and wav_path.is_file() and old.get("text") == job["text"] and old.get("ref_hash") == ref_hash and old.get("sha256") == sha256_file(str(wav_path)):
            continue
        if gta_running():
            checkpoint()
            raise SystemExit("GTA5.exe iniciado. Generación detenida limpiamente.")
        seed = int(hashlib.sha256(job["file"].encode("utf-8")).hexdigest()[:8], 16)
        torch.manual_seed(seed)
        t0 = time.time()
        wav = model.generate(
            job["text"],
            audio_prompt_path=str(ref),
            exaggeration=float(job["exaggeration"]),
            cfg_weight=float(job["cfg_weight"]),
            temperature=0.8,
            language_id="es",
        )
        a = np.asarray(wav.squeeze(0).detach().cpu().numpy(), dtype=np.float64)
        if model.sr != SR:
            from scipy.signal import resample_poly
            g = math.gcd(SR, model.sr)
            a = resample_poly(a, SR // g, model.sr // g)
        a = normalize(trim_silence(a, SR))
        tmp = str(wav_path) + ".tmp"
        write_wav(tmp, a)
        os.replace(tmp, wav_path)
        lead, tail = measure_silence(a, SR)
        previous[job["file"]] = dict(
            job,
            engine="Chatterbox-Multilingual-es-es",
            ref_hash=ref_hash,
            sha256=sha256_file(str(wav_path)),
            duration_ms=int(len(a) * 1000 / SR),
            rms_dbfs=round(20 * math.log10(float(np.sqrt(np.mean(a * a)))), 2),
            peak_dbfs=round(20 * math.log10(float(np.max(np.abs(a)))), 2),
            lead_silence_ms=lead,
            tail_silence_ms=tail,
        )
        generated_now += 1
        print("[v5]", len(previous), "/", len(jobs), job["file"], "seconds", round(time.time() - t0, 1), flush=True)
        if generated_now % 10 == 0:
            checkpoint()
    checkpoint()
    torch.cuda.empty_cache()
    print("[v5] DONE", len(previous), "/", len(jobs), flush=True)


if __name__ == "__main__":
    main()
