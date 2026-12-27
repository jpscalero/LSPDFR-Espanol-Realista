#!/usr/bin/env python3
"""FASE 1: optimize only technical outliers of audio banks.
- scanner: resample >48k / <16k / stereo files to 24000 Hz 16-bit mono; normalize RMS outliers
  (outside [-17.5,-13.5] dBFS) to -15.2 dBFS with -1.0 dBFS peak ceiling.
- preserves 4 intentional silence WAVs and untouched files byte-for-byte.
- PANIC_BUTTON.wav: trim leading silence to ~20 ms and normalize to -15.2 dBFS RMS.
Backup must exist before running. Usage: optimize_outliers.py <scanner_dir> <panic_wav> <log.json>
"""
import sys, os, wave, json, shutil, math
import numpy as np
from scipy.signal import resample_poly

SILENCE = {'_NO_SOUND_.wav', 'DD_PAUSE.wav', 'GP_DELAY_1S.wav', 'GP_SILENCE.wav',
           'gp_silence.wav', 'stp_radio_click.wav', 'STP_RADIO_CLICK.wav'}
TARGET_RMS = -15.2
LOW = -17.5
HIGH = -13.5
PEAK_CEIL = 10 ** (-1.0 / 20.0)


def read_wav(path):
    with wave.open(path, 'rb') as w:
        ch = w.getnchannels(); sw = w.getsampwidth(); sr = w.getframerate(); n = w.getnframes()
        raw = w.readframes(n)
    if sw != 2:
        raise ValueError('unsupported sampwidth %d' % sw)
    a = np.frombuffer(raw, dtype='<i2').astype(np.float64) / 32768.0
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    return sr, a


def write_wav(path, sr, a):
    q = np.clip(np.round(a * 32767.0), -32768, 32767).astype('<i2')
    tmp = path + '.tmp'
    with wave.open(tmp, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr)
        w.writeframes(q.tobytes())
    os.replace(tmp, path)


def rms_db(a):
    r = float(np.sqrt(np.mean(a * a))) if a.size else 0.0
    return -999.0 if r <= 1e-9 else 20.0 * math.log10(r)


def normalize(a, target=TARGET_RMS):
    r = rms_db(a)
    if r <= -60:
        return a, 0.0
    g = 10 ** ((target - r) / 20.0)
    peak = float(np.max(np.abs(a)))
    if peak > 0 and peak * g > PEAK_CEIL:
        g = PEAK_CEIL / peak
    return np.clip(a * g, -1.0, 1.0), g


def main():
    scanner, panic, logpath = sys.argv[1], sys.argv[2], sys.argv[3]
    changes = []
    files = []
    for dp, dn, fn in os.walk(scanner):
        for f in sorted(fn):
            if f.lower().endswith('.wav'):
                files.append(os.path.join(dp, f))
    files.sort()
    for p in files:
        name = os.path.basename(p)
        if name in SILENCE:
            continue
        sr, a = read_wav(p)
        with wave.open(p, 'rb') as w:
            ch = w.getnchannels(); sw = w.getsampwidth()
        rec = {'file': os.path.relpath(p, scanner), 'before': {'rate': sr, 'ch': ch, 'bits': sw * 8, 'rms': round(rms_db(a), 2)}}
        changed = False
        if sr > 48000 or sr < 16000 or ch > 1:
            g = math.gcd(24000, sr)
            b = resample_poly(a, 24000 // g, sr // g)
            pk = float(np.max(np.abs(b))) if b.size else 0.0
            if pk > PEAK_CEIL:
                b = b * (PEAK_CEIL / pk)
                rec['peak_guard'] = round(20 * math.log10(PEAK_CEIL / pk), 2)
            rec['resampled'] = {'from_rate': sr, 'from_ch': ch, 'to_rate': 24000, 'to_ch': 1}
            sr, a, ch, sw = 24000, b, 1, 2
            changed = True
        r = rms_db(a)
        if r > -60 and (r < LOW or r > HIGH):
            a, gain = normalize(a)
            rec['normalized'] = {'from_rms': round(r, 2), 'to_rms': round(rms_db(a), 2), 'gain_db': round(20 * math.log10(gain), 2)}
            changed = True
        if changed:
            write_wav(p, sr, a)
            rec['after'] = {'rate': sr, 'ch': 1, 'bits': 16, 'rms': round(rms_db(a), 2)}
            changes.append(rec)
    # PANIC_BUTTON
    if panic and os.path.exists(panic):
        sr, a = read_wav(panic)
        rec = {'file': os.path.basename(panic), 'before': {'rate': sr, 'ch': 1, 'bits': 16, 'rms': round(rms_db(a), 2)}}
        thr = 10 ** (-45.0 / 20.0)
        idx = np.where(np.abs(a) > thr)[0]
        if idx.size:
            onset = int(idx[0])
            cut = max(0, onset - int(sr * 0.020))
            a = a[cut:]
            rec['trimmed_leading_ms'] = round((onset - cut) * 1000.0 / sr, 1)
            rec['removed_ms'] = round(cut * 1000.0 / sr, 1)
        a, gain = normalize(a)
        rec['normalized'] = {'to_rms': round(rms_db(a), 2), 'gain_db': round(20 * math.log10(gain), 2)}
        write_wav(panic, sr, a)
        rec['after'] = {'rate': sr, 'ch': 1, 'bits': 16, 'rms': round(rms_db(a), 2)}
        changes.append(rec)
    json.dump(changes, open(logpath, 'w'), indent=1)
    print('changed files:', len(changes), 'log:', logpath)
    print('resampled:', sum(1 for c in changes if 'resampled' in c),
          'normalized:', sum(1 for c in changes if 'normalized' in c))


if __name__ == '__main__':
    main()
