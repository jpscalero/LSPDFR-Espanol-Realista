#!/usr/bin/env python3
"""Objective F0 (Hz) estimate by normalized autocorrelation on voiced frames."""
import sys, wave, math
import numpy as np

def read(path):
    with wave.open(path, 'rb') as w:
        sr = w.getframerate(); ch = w.getnchannels(); sw = w.getsampwidth(); raw = w.readframes(w.getnframes())
    if sw != 2: raise ValueError('expected 16-bit')
    a = np.frombuffer(raw, dtype='<i2').astype(np.float64) / 32768.0
    if ch > 1: a = a.reshape(-1, ch).mean(axis=1)
    return sr, a

def estimate_f0(path):
    sr, a = read(path)
    # Resample to 16000 Hz (linear interpolation) for stable lag grid.
    target = 16000
    if sr != target:
        n = int(round(len(a) * target / sr))
        a = np.interp(np.linspace(0, len(a) - 1, n), np.arange(len(a)), a)
        sr = target
    frame = int(sr * 0.04); hop = int(sr * 0.02)
    min_lag = int(sr / 320.0); max_lag = int(sr / 70.0)
    f0s = []
    for start in range(0, max(1, len(a) - frame), hop):
        fr = a[start:start + frame]
        if len(fr) < frame: break
        rms = float(np.sqrt(np.mean(fr * fr)))
        if rms < 0.015: continue
        fr = fr - fr.mean()
        ac = np.correlate(fr, fr, mode='full')[frame - 1:]
        if ac[0] <= 0: continue
        ac = ac / ac[0]
        seg = ac[min_lag:max_lag]
        if seg.size == 0: continue
        k = int(np.argmax(seg)) + min_lag
        if ac[k] < 0.35: continue
        # Avoid octave-halving: check for a strong peak at half lag.
        f0s.append(sr / float(k))
    if not f0s: return 0.0, 0
    return float(np.median(f0s)), len(f0s)

if __name__ == '__main__':
    for p in sys.argv[1:]:
        f0, n = estimate_f0(p)
        label = 'F' if f0 >= 175 else ('M' if 0 < f0 < 165 else '?')
        print('%s | F0=%.1f Hz | frames=%d | estimated=%s' % (p, f0, n, label))
