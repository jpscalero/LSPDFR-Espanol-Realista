#!/usr/bin/env python3
"""Offline voice bank generator for EcoComms (Piper es_ES / WinRT OneCore).
Outputs 24000 Hz / 16-bit / mono WAVs, -15.2 dBFS RMS (soft-limited below -1.0 dBFS peak),
leading silence <= 15 ms and trailing silence <= 22 ms, plus voices_manifest.json.

Usage:
  python generate_voices.py --models <dir with onnx> --out <dir> [--winrt-exe WinRtSynth.exe]
  python generate_voices.py --check-out <dir>
"""
import argparse, hashlib, json, os, subprocess, sys, tempfile, wave, math, collections
import numpy as np
from scipy.signal import resample_poly

HERE = os.path.dirname(os.path.abspath(__file__))
TARGET_RMS = -15.2
PEAK_CEIL = 10 ** (-1.0 / 20.0)
SR = 24000
DSP_BY_SERVICE = {"police": "police_room", "fire": "fire_radio", "ems": "ems_dispatch",
                  "forensics": "forensics_phone", "tow": "tow_commercial"}


def read_wav(path):
    with wave.open(path, 'rb') as w:
        ch = w.getnchannels(); sw = w.getsampwidth(); sr = w.getframerate(); n = w.getnframes()
        raw = w.readframes(n)
    if sw != 2:
        raise ValueError('sampwidth must be 16-bit')
    a = np.frombuffer(raw, dtype='<i2').astype(np.float64) / 32768.0
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    return sr, a


def write_wav(path, a):
    q = np.clip(np.round(a * 32767.0), -32768, 32767).astype('<i2')
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(q.tobytes())


def measure_silence(a, sr, threshold_db=-45.0):
    thr = 10 ** (threshold_db / 20.0)
    idx = np.where(np.abs(a) > thr)[0]
    if not idx.size:
        return int(len(a) * 1000 / sr), 0
    lead_ms = int(idx[0] * 1000 / sr)
    tail_ms = int((len(a) - 1 - idx[-1]) * 1000 / sr)
    return lead_ms, tail_ms


def trim_silence(a, sr, lead_ms=10, tail_ms=18, threshold_db=-45.0):
    thr = 10 ** (threshold_db / 20.0)
    idx = np.where(np.abs(a) > thr)[0]
    if not idx.size:
        return a
    start = max(0, idx[0] - int(sr * lead_ms / 1000.0))
    end = min(len(a), idx[-1] + int(sr * tail_ms / 1000.0))
    return a[start:end]


def normalize(a):
    r = float(np.sqrt(np.mean(a * a))) if a.size else 0.0
    if r <= 1e-9:
        return a
    # Soft-limit with tanh so RMS can reach -15.2 dBFS while peak stays below -1.0 dBFS.
    for _ in range(6):
        r = float(np.sqrt(np.mean(a * a)))
        if r <= 1e-9:
            break
        a = a * ((10 ** (TARGET_RMS / 20.0)) / r)
        a = PEAK_CEIL * np.tanh(a / PEAK_CEIL)
    r = float(np.sqrt(np.mean(a * a)))
    if r > 1e-9:
        a = a * ((10 ** (TARGET_RMS / 20.0)) / r)
    pk = float(np.max(np.abs(a))) if a.size else 0.0
    if pk >= PEAK_CEIL:
        a = a * (PEAK_CEIL * 0.999 / pk)
    return a


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(65536), b''):
            h.update(chunk)
    return h.hexdigest()


def run_piper(model_path, speaker, text, rate, tmp_wav):
    cmd = [sys.executable, '-m', 'piper', '-m', model_path, '-f', tmp_wav]
    if speaker is not None:
        cmd += ['-s', str(speaker)]
    if rate and abs(rate - 1.0) > 0.001:
        cmd += ['--length-scale', '%.3f' % (1.0 / rate)]
    p = subprocess.run(cmd, input=text.encode('utf-8'), stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if p.returncode != 0 or not os.path.exists(tmp_wav):
        raise RuntimeError('piper failed: ' + p.stderr.decode('utf-8', 'replace')[:300])


def run_winrt(winrt_exe, voice, rate, text, tmp_wav):
    with tempfile.NamedTemporaryFile('w', suffix='.txt', delete=False, encoding='utf-8') as f:
        f.write(text)
        txt_path = f.name
    try:
        exe = os.path.abspath(winrt_exe)
        p = subprocess.run([exe, voice, '%.3f' % (rate or 1.0), txt_path, os.path.abspath(tmp_wav)],
                           stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    finally:
        try: os.remove(txt_path)
        except OSError: pass
    if p.returncode != 0 or not os.path.exists(tmp_wav):
        raise RuntimeError('winrt failed: ' + p.stderr.decode('utf-8', 'replace')[:300])


def choose_assignments(phrases, voices):
    """Explicit speaker_id/role/gender wins; otherwise guarantees every role has WAVs,
    gives winrt voices up to 4 phrases each, and spreads the rest deterministically."""
    assign = [None] * len(phrases)
    used = collections.Counter()
    winrt_quota = {}
    for v in voices:
        if v.get('engine') == 'winrt':
            winrt_quota[v['speaker_id']] = 4
    # Explicit assignments first.
    for i, item in enumerate(phrases):
        want = item.get('speaker_id')
        if want:
            for v in voices:
                if v['speaker_id'] == want and v['service'] == item['service']:
                    assign[i] = v; used[want] += 1; break
    # Guarantee at least one phrase per voice (round-robin within its service).
    for v in voices:
        if used[v['speaker_id']] > 0:
            continue
        for i, item in enumerate(phrases):
            if assign[i] is not None or item['service'] != v['service']:
                continue
            if any(f.get('speaker_id') == v['speaker_id'] for f in [assign[i]] if f):
                continue
            assign[i] = v; used[v['speaker_id']] += 1; break
    svc_voices = collections.defaultdict(list)
    for v in voices:
        svc_voices[v['service']].append(v)
    for i, item in enumerate(phrases):
        if assign[i] is not None:
            continue
        service = item['service']
        cands = svc_voices.get(service, [])
        if not cands:
            raise RuntimeError('no voice for service ' + service)
        explicit_filters = [v for v in cands if
                            (not item.get('gender') or v.get('gender') == item.get('gender')) and
                            (not item.get('role') or v.get('role') == item.get('role'))]
        if explicit_filters and (item.get('gender') or item.get('role')):
            cands = explicit_filters
        avail_winrt = [v for v in cands if v.get('engine') == 'winrt' and used[v['speaker_id']] < winrt_quota[v['speaker_id']]]
        if avail_winrt:
            v = sorted(avail_winrt, key=lambda x: (used[x['speaker_id']], x['speaker_id']))[0]
        else:
            piper = [v for v in cands if v.get('engine') == 'piper'] or cands
            h = int(hashlib.sha256(('%s|%s|%s' % (service, item.get('intent', ''), item['text'])).encode('utf-8')).hexdigest()[:12], 16)
            v = piper[h % len(piper)]
        assign[i] = v; used[v['speaker_id']] += 1
    return assign


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--models'); ap.add_argument('--out')
    ap.add_argument('--winrt-exe', default=os.path.join(HERE, 'WinRtSynth.exe'))
    ap.add_argument('--bank', default=os.path.join(HERE, 'phrases_es_es.json'))
    ap.add_argument('--roster', default=os.path.join(HERE, 'voices_roster.json'))
    ap.add_argument('--check-out')
    args = ap.parse_args()
    if args.check_out:
        check(args.check_out); return
    if not (args.models and args.out):
        ap.error('--models and --out are required')
    roster = json.load(open(args.roster, encoding='utf-8'))
    bank = json.load(open(args.bank, encoding='utf-8'))
    voices = roster['voices']
    phrases = bank['phrases']
    os.makedirs(args.out, exist_ok=True)
    plan = choose_assignments(phrases, voices)
    manifest = []
    failures = []
    for item, v in zip(phrases, plan):
        service = item['service']; intent = item['intent']; text = item['text']
        name = '%s_%s_%s_%s.wav' % (service, intent, v['speaker_id'], hashlib.sha1(text.encode('utf-8')).hexdigest()[:8])
        dst = os.path.join(args.out, name)
        try:
            with tempfile.TemporaryDirectory() as td:
                tmp = os.path.join(td, 'raw.wav')
                if v.get('engine') == 'winrt':
                    if not os.path.exists(args.winrt_exe):
                        raise RuntimeError('WinRtSynth.exe not found: ' + args.winrt_exe)
                    run_winrt(args.winrt_exe, v.get('voice', 'Laura'), v.get('rate', 1.0), text, tmp)
                else:
                    model_path = os.path.join(args.models, v['model'] + '.onnx')
                    if not os.path.exists(model_path):
                        raise RuntimeError('missing model ' + v['model'])
                    run_piper(model_path, v.get('speaker'), text, v.get('rate', 1.0), tmp)
                sr, a = read_wav(tmp)
            if sr != SR:
                g = math.gcd(SR, sr)
                a = resample_poly(a, SR // g, sr // g)
                a = np.asarray(a, dtype=np.float64)
            a = trim_silence(a, SR)
            a = normalize(a)
            write_wav(dst, a)
            rms = 20 * math.log10(max(1e-9, float(np.sqrt(np.mean(a * a)))))
            peak = 20 * math.log10(max(1e-9, float(np.max(np.abs(a)))))
            lead, tail = measure_silence(a, SR)
            manifest.append({
                'file': name, 'sha256': sha256_file(dst), 'speaker_id': v['speaker_id'],
                'service': service, 'role': v.get('role', ''), 'gender': v.get('gender', ''),
                'engine': v.get('engine', 'piper'), 'model': v.get('model', ''),
                'voice': v.get('voice', ''), 'speaker': v.get('speaker'),
                'dsp': item.get('dsp', DSP_BY_SERVICE.get(service, '')),
                'intent': intent, 'text': text,
                'duration_ms': int(len(a) * 1000 / SR),
                'rms_dbfs': round(rms, 2), 'peak_dbfs': round(peak, 2),
                'lead_silence_ms': lead, 'tail_silence_ms': tail,
            })
        except Exception as ex:
            failures.append((name, str(ex)))
            print('FAIL', name, ex)
    out_manifest = {
        'language': 'es_ES', 'sample_rate': SR, 'bits': 16, 'channels': 1,
        'target_rms_dbfs': TARGET_RMS, 'peak_ceiling_dbfs': -1.0,
        'phrases': len(phrases), 'generated': len(manifest), 'failed': len(failures),
        'entries': manifest,
    }
    with open(os.path.join(args.out, 'voices_manifest.json'), 'w', encoding='utf-8') as f:
        json.dump(out_manifest, f, ensure_ascii=False, indent=1)
    print('generated %d/%d WAVs in %s (failed=%d)' % (len(manifest), len(phrases), args.out, len(failures)))
    if failures:
        sys.exit(1)


def check(out):
    man = json.load(open(os.path.join(out, 'voices_manifest.json'), encoding='utf-8'))
    bad = 0; reasons = []
    stats = collections.defaultdict(list)
    roles = collections.defaultdict(set)
    for e in man['entries']:
        p = os.path.join(out, e['file'])
        if not os.path.exists(p):
            bad += 1; reasons.append((e.get('file'), 'missing')); continue
        with wave.open(p, 'rb') as w:
            fmt_ok = (w.getframerate() == SR and w.getnchannels() == 1 and w.getsampwidth() == 2)
        sr, a = read_wav(p)
        r = 20 * math.log10(max(1e-9, float(np.sqrt(np.mean(a * a)))))
        pk = 20 * math.log10(max(1e-9, float(np.max(np.abs(a)))))
        lead, tail = measure_silence(a, sr)
        sha_ok = sha256_file(p) == e.get('sha256')
        rms_ok = abs(r - TARGET_RMS) <= 1.5 and pk <= -0.99
        sil_ok = lead <= 15 and tail <= 22
        if not (fmt_ok and sha_ok and rms_ok and sil_ok):
            bad += 1
            reasons.append((e['file'], 'fmt=%s sha=%s rms=%.2f peak=%.2f lead=%d tail=%d' % (fmt_ok, sha_ok, r, pk, lead, tail)))
        stats[(e.get('service', ''), e.get('role', ''), e.get('engine', ''))].append(r)
        roles[(e.get('service', ''), e.get('role', ''), e.get('engine', ''))].add(e.get('speaker_id'))
    print('manifest phrases=%s generated=%s entries=%d' % (man.get('phrases'), man.get('generated'), len(man['entries'])))
    for key in sorted(stats):
        vals = stats[key]
        print('%-10s | %-34s | %-5s | count=%3d | roles=%d | rms %.2f..%.2f dBFS' % (
            key[0], key[1][:34], key[2], len(vals), len(roles[key]), min(vals), max(vals)))
    print('entries=%d bad=%d' % (len(man['entries']), bad))
    for r in reasons[:20]:
        print('BAD', r)
    if bad:
        sys.exit(1)


if __name__ == '__main__':
    main()
