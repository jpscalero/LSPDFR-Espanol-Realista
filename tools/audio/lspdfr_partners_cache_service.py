# -*- coding: utf-8 -*-
"""Servicio de caché SHA-256 y post-procesado DSP v3.5 para LSPDFR Partners Audio (v0.3.0).

Objetivos:
1. Indexar por SHA-256 cada WAV generado por IA (Gemini TTS) en `LSPDFR Partners Audio\\`.
2. Guardar respaldo original intacto antes de procesar (`_backup_partners_audio_raw_v030`).
3. Aplicar automáticamente el perfil acústico `DISPATCH_FULL` o `UNIT_GROUND` de `audio_dsp_v3.py`
   para unificar textura radiofónica APCO P25/Consola y cumplir RMS 3000-9000 / silencios 4-120 ms.
4. Pre-indexar respuestas frecuentes de `LSPDFRPartners\\Radio\\Custom\\` por hash de texto
   para reducir llamadas repetidas y evitar bloqueos `HTTP 429` tras sesiones largas.

Uso:
  python tools\\audio\\lspdfr_partners_cache_service.py --once
  python tools\\audio\\lspdfr_partners_cache_service.py --watch --interval 5
"""
import argparse
import datetime
import hashlib
import json
import os
import shutil
import sys
import tempfile
import time
import wave
import xml.etree.ElementTree as ET

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
_pylibs = os.environ.get("PYLIBS_DIR", "")
for _p in (_pylibs, HERE):
    if _p and os.path.isdir(_p) and _p not in sys.path:
        sys.path.insert(0, _p)

import audio_dsp_v3 as DSP  # noqa: E402

DEFAULT_GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        while True:
            chunk = fh.read(65536)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest()


def normalize_phrase_key(text):
    return " ".join((text or "").strip().lower().split())


def sha256_text(text):
    norm = normalize_phrase_key(text)
    return hashlib.sha256(norm.encode("utf-8")).hexdigest()


def select_dsp_profile(filename):
    low = (filename or "").lower()
    if "_dispatch" in low or "central" in low or "dispatch" in low:
        return "DISPATCH_FULL"
    if "_air" in low or "_heli" in low or "angel" in low:
        return "UNIT_AIR"
    if "_ems" in low or "_med" in low or "_fire" in low:
        return "EMS_FIRE"
    return "UNIT_GROUND"


def measure_wav_metrics(path):
    with wave.open(path, "rb") as w:
        rate = w.getframerate()
        ch = w.getnchannels()
        n = w.getnframes()
        sw = w.getsampwidth()
        raw = w.readframes(n)
    arr = np.frombuffer(raw, dtype="<i2").astype(np.float64)
    if ch > 1 and len(arr):
        arr = arr.reshape(-1, ch).mean(axis=1)
    rms = float(np.sqrt(np.mean(arr * arr))) if len(arr) else 0.0
    peak = float(np.max(np.abs(arr))) if len(arr) else 0.0
    dur_ms = int(round(1000.0 * n / float(rate))) if rate > 0 else 0
    return {
        "sample_rate": rate,
        "channels": ch,
        "sampwidth": sw,
        "duration_ms": dur_ms,
        "rms": round(rms, 1),
        "peak": round(peak, 1),
    }


def _find_partners_custom_dir(gta_dir):
    direct = os.path.join(gta_dir, "plugins", "LSPDFR", "LSPDFRPartners", "Radio", "Custom")
    if os.path.isdir(direct):
        return direct
    for d in sorted(os.listdir(gta_dir), reverse=True) if os.path.isdir(gta_dir) else []:
        if d.startswith("_Backup_Mods_Quitados_"):
            cand = os.path.join(gta_dir, d, "plugins", "LSPDFR", "LSPDFRPartners", "Radio", "Custom")
            if os.path.isdir(cand):
                return cand
    return None


class LspdfPartnersCacheService:
    def __init__(self, gta_dir=DEFAULT_GTA, partners_dir=None, backup_dir=None):
        self.gta_dir = gta_dir
        self.partners_dir = partners_dir or os.path.join(gta_dir, "LSPDFR Partners Audio")
        self.backup_dir = backup_dir or os.path.join(gta_dir, "_backup_partners_audio_raw_v030")
        self.index_path = os.path.join(self.partners_dir, "cache_index.json")
        self.text_cache_path = os.path.join(self.partners_dir, "text_hash_cache.json")

    def load_index(self):
        if os.path.isfile(self.index_path):
            try:
                with open(self.index_path, encoding="utf-8") as fh:
                    data = json.load(fh)
                if isinstance(data, dict) and isinstance(data.get("files"), dict):
                    return data
            except Exception:
                pass
        return {"version": "0.3.0", "updated_utc": "", "files": {}}

    def save_index(self, data):
        os.makedirs(self.partners_dir, exist_ok=True)
        data["version"] = "0.3.0"
        data["updated_utc"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
        tmp = self.index_path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2, sort_keys=True)
        os.replace(tmp, self.index_path)

    def _backup_raw_once(self, wav_path, rel_name):
        os.makedirs(self.backup_dir, exist_ok=True)
        bk_path = os.path.join(self.backup_dir, rel_name)
        os.makedirs(os.path.dirname(bk_path), exist_ok=True)
        if not os.path.exists(bk_path):
            shutil.copy2(wav_path, bk_path)
        return bk_path

    def _is_file_stable(self, path, wait_sec=0.25):
        try:
            s1 = os.path.getsize(path)
            if wait_sec > 0:
                time.sleep(wait_sec)
            s2 = os.path.getsize(path)
            return s1 > 44 and s1 == s2
        except OSError:
            return False

    def process_once(self, dry_run=False, wait_stable=False):
        stats = {"scanned": 0, "processed": 0, "skipped_cached": 0, "failed": 0}
        if not os.path.isdir(self.partners_dir):
            return stats

        index = self.load_index()
        files_map = index["files"]
        dirty = False

        wavs = []
        for root, _dirs, filenames in os.walk(self.partners_dir):
            for fn in sorted(filenames):
                if fn.lower().endswith(".wav"):
                    wavs.append(os.path.join(root, fn))

        for wav_path in wavs:
            stats["scanned"] += 1
            rel_name = os.path.relpath(wav_path, self.partners_dir).replace("\\", "/")
            if wait_stable and not self._is_file_stable(wav_path):
                continue

            try:
                cur_sha = sha256_file(wav_path)
                entry = files_map.get(rel_name)
                if isinstance(entry, dict) and entry.get("sha256_dsp") == cur_sha:
                    stats["skipped_cached"] += 1
                    continue

                if dry_run:
                    stats["processed"] += 1
                    continue

                sr_info, ch_orig, n_orig, sw_orig = DSP.leer_wav_info(wav_path)
                if sw_orig != 2 or n_orig <= 0 or sr_info <= 0:
                    stats["failed"] += 1
                    continue

                self._backup_raw_once(wav_path, rel_name)
                sr_orig, arr_orig = DSP.leer_mono(wav_path)
                if not len(arr_orig):
                    stats["failed"] += 1
                    continue

                rate_obj = DSP.rate_estandar(sr_orig)
                profile = select_dsp_profile(os.path.basename(wav_path))

                fd, tmp_wav = tempfile.mkstemp(suffix=".wav", dir=os.path.dirname(wav_path))
                os.close(fd)
                try:
                    ok = DSP.procesar_y_escribir(
                        arr_orig,
                        sr_orig,
                        rate_obj,
                        ch_orig,
                        tmp_wav,
                        profile,
                        rel_name,
                        lead_s=0.015,
                        tail_s=0.022,
                        estres=False,
                    )
                    if not ok:
                        stats["failed"] += 1
                        continue
                    os.replace(tmp_wav, wav_path)
                finally:
                    if os.path.exists(tmp_wav):
                        try:
                            os.remove(tmp_wav)
                        except OSError:
                            pass

                dsp_sha = sha256_file(wav_path)
                metrics = measure_wav_metrics(wav_path)
                files_map[rel_name] = {
                    "sha256_raw": cur_sha,
                    "sha256_dsp": dsp_sha,
                    "profile": profile,
                    **metrics,
                    "processed_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
                }
                stats["processed"] += 1
                dirty = True
            except Exception:
                stats["failed"] += 1

        if dirty and not dry_run:
            self.save_index(index)
        return stats

    def _existing_cached_phrases(self):
        existing = {}
        if os.path.isfile(self.text_cache_path):
            try:
                with open(self.text_cache_path, encoding="utf-8") as fh:
                    data = json.load(fh)
                if isinstance(data, dict) and isinstance(data.get("phrases"), dict):
                    existing = data["phrases"]
            except Exception:
                pass
        return existing

    def _discover_hash_named_wavs(self):
        found = {}
        if os.path.isdir(self.partners_dir):
            for root, _dirs, filenames in os.walk(self.partners_dir):
                for fn in sorted(filenames):
                    if fn.lower().endswith(".wav"):
                        stem = os.path.splitext(fn)[0].lower()
                        prefix = stem.split("_", 1)[0]
                        if len(prefix) >= 12 and all(c in "0123456789abcdef" for c in prefix):
                            found.setdefault(prefix, os.path.join(root, fn))
        return found

    def bind_phrase_wav(self, text, wav_path):
        key = sha256_text(text)
        os.makedirs(self.partners_dir, exist_ok=True)
        existing = self._existing_cached_phrases()
        entry = existing.get(key) if isinstance(existing.get(key), dict) else {}
        entry["text"] = text.strip()
        entry.setdefault("source", "runtime")
        entry["cached_wav"] = wav_path
        existing[key] = entry
        payload = {
            "version": "0.3.0",
            "updated_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
            "sources": sorted(set(v.get("source", "") for v in existing.values() if isinstance(v, dict) and v.get("source"))),
            "total_phrases": len(existing),
            "phrases": existing,
        }
        tmp = self.text_cache_path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump(payload, fh, ensure_ascii=False, indent=2, sort_keys=True)
        os.replace(tmp, self.text_cache_path)

    def prewarm_phrase_index(self, custom_radio_dir=None, dry_run=False):
        src_dir = custom_radio_dir or _find_partners_custom_dir(self.gta_dir)
        prev_phrases = self._existing_cached_phrases()
        hash_wavs = self._discover_hash_named_wavs()
        phrases = {}
        sources = []
        if src_dir and os.path.isdir(src_dir):
            for fn in ("DispatchPhrases.xml", "Commands.xml", "PartnerSimpleCommands.xml", "PlayerRadioChecks.xml"):
                xml_path = os.path.join(src_dir, fn)
                if not os.path.isfile(xml_path):
                    continue
                try:
                    root = ET.parse(xml_path).getroot()
                    sources.append(fn)
                    for tag in ("Line", "Reply", "Phrase", "Response", "Alias"):
                        for el in root.iter(tag):
                            txt = (el.text or "").strip()
                            if txt:
                                key = sha256_text(txt)
                                if key not in phrases:
                                    cached = ""
                                    old_entry = prev_phrases.get(key)
                                    if isinstance(old_entry, dict) and old_entry.get("cached_wav") and os.path.isfile(old_entry["cached_wav"]):
                                        cached = old_entry["cached_wav"]
                                    elif hash_wavs:
                                        for pref, path in hash_wavs.items():
                                            if key.startswith(pref):
                                                cached = path
                                                break
                                    phrases[key] = {
                                        "text": txt,
                                        "source": fn,
                                        "cached_wav": cached,
                                    }
                except Exception:
                    pass

        payload = {
            "version": "0.3.0",
            "updated_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
            "sources": sources,
            "total_phrases": len(phrases),
            "phrases": phrases,
        }
        if not dry_run:
            os.makedirs(self.partners_dir, exist_ok=True)
            tmp = self.text_cache_path + ".tmp"
            with open(tmp, "w", encoding="utf-8") as fh:
                json.dump(payload, fh, ensure_ascii=False, indent=2, sort_keys=True)
            os.replace(tmp, self.text_cache_path)
        return len(phrases), sources

    def resolve_cached_phrase(self, text):
        if not os.path.isfile(self.text_cache_path):
            return None
        key = sha256_text(text)
        try:
            with open(self.text_cache_path, encoding="utf-8") as fh:
                data = json.load(fh)
            entry = data.get("phrases", {}).get(key)
            if isinstance(entry, dict):
                wav = entry.get("cached_wav", "")
                if wav and os.path.isfile(wav):
                    return wav
        except Exception:
            pass
        return None


def main(argv=None):
    parser = argparse.ArgumentParser(description="Servicio de caché SHA-256 y DSP para LSPDFR Partners Audio v0.3.0")
    parser.add_argument("--gta-dir", default=DEFAULT_GTA)
    parser.add_argument("--dir", dest="partners_dir", default=None)
    parser.add_argument("--backup-dir", dest="backup_dir", default=None)
    parser.add_argument("--once", action="store_true", help="Procesar WAVs pendientes y salir")
    parser.add_argument("--prewarm", action="store_true", help="Construir índice SHA-256 de frases frecuentes")
    parser.add_argument("--watch", action="store_true", help="Vigilar en bucle continuo anti-429 / post-DSP")
    parser.add_argument("--interval", type=float, default=5.0, help="Intervalo en segundos para --watch")
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args(argv)

    svc = LspdfPartnersCacheService(
        gta_dir=args.gta_dir,
        partners_dir=args.partners_dir,
        backup_dir=args.backup_dir,
    )

    if args.prewarm or args.once:
        n_phr, srcs = svc.prewarm_phrase_index(dry_run=args.dry_run)
        print(f"[CACHE PREWARM] frases_indexadas={n_phr} fuentes={srcs}")

    stats = svc.process_once(dry_run=args.dry_run)
    print(f"[PARTNERS DSP] scanned={stats['scanned']} processed={stats['processed']} cached={stats['skipped_cached']} failed={stats['failed']}")

    if args.watch and not args.dry_run:
        print(f"[WATCH] Vigilando {svc.partners_dir} cada {args.interval:.1f}s (Ctrl+C para salir)...")
        try:
            while True:
                time.sleep(max(1.0, args.interval))
                st = svc.process_once(dry_run=False, wait_stable=True)
                if st["processed"] or st["failed"]:
                    print(f"[WATCH] processed={st['processed']} cached={st['skipped_cached']} failed={st['failed']}")
        except KeyboardInterrupt:
            pass
    return 0 if stats["failed"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
