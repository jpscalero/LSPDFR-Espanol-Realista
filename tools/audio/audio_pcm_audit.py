#!/usr/bin/env python3
"""PCM audit for WAV files: format distribution, RMS spread, clipping, corruption.
Read-only. Usage: audio_pcm_audit.py <root> [<root> ...]
"""
import sys, os, wave, struct, json, hashlib
import numpy as np


def read_wav(path):
    with wave.open(path, 'rb') as w:
        ch = w.getnchannels(); sw = w.getsampwidth(); sr = w.getframerate()
        n = w.getnframes(); raw = w.readframes(n)
    if sw == 2:
        a = np.frombuffer(raw, dtype='<i2').astype(np.float64) / 32768.0
    elif sw == 1:
        a = (np.frombuffer(raw, dtype=np.uint8).astype(np.float64) - 128.0) / 128.0
    elif sw == 3:
        b = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3)
        v = b[:, 0].astype(np.int32) | (b[:, 1].astype(np.int32) << 8) | (b[:, 2].astype(np.int8).astype(np.int32) << 16)
        a = v.astype(np.float64) / 8388608.0
    elif sw == 4:
        a = np.frombuffer(raw, dtype='<i4').astype(np.float64) / 2147483648.0
    else:
        raise ValueError('sampwidth %d' % sw)
    if ch > 1:
        a = a.reshape(-1, ch)
    return sr, ch, sw, a


def rms_dbfs(a):
    if a.size == 0:
        return -999.0
    r = float(np.sqrt(np.mean(a * a)))
    return -999.0 if r <= 1e-9 else 20.0 * np.log10(r)


def audit_root(root):
    files = []
    for dp, dn, fn in os.walk(root):
        for f in sorted(fn):
            if f.lower().endswith('.wav'):
                files.append(os.path.join(dp, f))
    files.sort()
    records = []
    bad = []
    for p in files:
        try:
            with wave.open(p, 'rb') as w:
                ch = w.getnchannels(); sw = w.getsampwidth(); sr = w.getframerate(); n = w.getnframes()
            if n == 0 or sw not in (1, 2, 3, 4):
                raise ValueError('empty/invalid')
            sr2, ch2, sw2, a = read_wav(p)
            r = rms_dbfs(a)
            peak = float(np.max(np.abs(a))) if a.size else 0.0
            clipped = int(np.sum(np.abs(a) >= 0.9999)) if sw2 == 2 else 0
            rec = {'path': p, 'rate': sr2, 'ch': ch2, 'bits': sw2 * 8, 'rms': round(r, 2),
                   'peak': round(float(20 * np.log10(peak)) if peak > 0 else -999.0, 2),
                   'clip': clipped, 'dur': round(n / float(sr2), 3)}
            records.append(rec)
        except Exception as ex:
            bad.append({'path': p, 'error': str(ex)})
    rates = {}
    chans = {}
    for r in records:
        rates[r['rate']] = rates.get(r['rate'], 0) + 1
        chans[r['ch']] = chans.get(r['ch'], 0) + 1
    voiced = [r for r in records if r['rms'] > -60 and r['dur'] > 0.05]
    rms_vals = [r['rms'] for r in voiced]
    return {'root': root, 'files': len(files), 'ok': len(records), 'bad': bad,
            'rates': rates, 'channels': chans,
            'rms_min': min(rms_vals) if rms_vals else None,
            'rms_max': max(rms_vals) if rms_vals else None,
            'rms_median': float(np.median(rms_vals)) if rms_vals else None,
            'rms_spread': (max(rms_vals) - min(rms_vals)) if rms_vals else None,
            'outliers_fmt': sum(1 for r in records if r['rate'] not in (24000,) or r['bits'] != 16 or r['ch'] != 1),
            'outliers_rate_gt48k': sum(1 for r in records if r['rate'] > 48000),
            'outliers_rate_lt16k': sum(1 for r in records if r['rate'] < 16000),
            'stereo': sum(1 for r in records if r['ch'] > 1),
            'outliers_rms': sum(1 for r in voiced if r['rms'] < -17.5 or r['rms'] > -13.5),
            'silent': sum(1 for r in records if r['rms'] <= -60),
            'clipped_files': sum(1 for r in records if r['clip'] > 0),
            'records': records}


if __name__ == '__main__':
    out = sys.argv[2] if len(sys.argv) > 2 and sys.argv[1] == '--json' else None
    roots = sys.argv[3:] if out else sys.argv[1:]
    res = [audit_root(r) for r in roots]
    if out:
        json.dump(res, open(out, 'w'), indent=1)
        print('wrote', out)
    for r in res:
        print('==', r['root'])
        print(' files=%d ok=%d bad=%d' % (r['files'], r['ok'], len(r['bad'])))
        print(' rates=%s channels=%s' % (r['rates'], r['channels']))
        print(' rms min/max/median/spread = %s / %s / %s / %s' % (r['rms_min'], r['rms_max'], r['rms_median'], r['rms_spread']))
        print(' outliers_fmt=%d rate>48k=%d rate<16k=%d stereo=%d rms_outliers=%d silent=%d clipped=%d' % (
            r['outliers_fmt'], r['outliers_rate_gt48k'], r['outliers_rate_lt16k'], r['stereo'], r['outliers_rms'], r['silent'], r['clipped_files']))
        if r['bad']:
            print(' bad:', r['bad'][:5])
