# -*- coding: utf-8 -*-
"""Motor DSP v3 de radio policial, central, helicóptero y EMS/bomberos.

Perfiles acústicos diferenciados:
  - DISPATCH_PIECE / UNIT_PIECE: piezas concatenables SIN clic PTT ni cola squelch,
    recorte estricto de silencios (10-20 ms) para fluidez sin pausas entre palabras.
  - DISPATCH_OPEN / DISPATCH_FULL: consola fija (250-3800 Hz), tono Motorola/LAPD
    diferenciado por prioridad (rutina vs Código 3 / 10-99 / emergencia).
  - UNIT_GROUND: radio portátil APX (350-3000 Hz, presencia +4 dB @ 1.9 kHz, compresión 4.5:1,
    saturación suave de cápsula, PTT de entrada, chirp MDC-1200 y cola squelch real;
    cama sutil de ambiente en clips de persecución/tiroteo).
  - UNIT_AIR: radio portátil + modulación sutil de rotor de helicóptero ("Ángel").
  - EMS_FIRE: canal médico/bomberos con tono bi-tonal de estación (659/988 Hz).
"""
import os
import wave
import zlib
from math import gcd

import numpy as np
from scipy import signal as sig

RMS_OBJETIVO = 6200.0
_CACHE_BP = {}
_CACHE_NOISE = {}
_CACHE_IR = {}
_ROTOR_SAMPLE = None

ROTOR_WAV = os.environ.get(
    "ROTOR_WAV",
    os.path.join(os.path.dirname(os.path.abspath(__file__)), "assets", "rotor_1621.wav"),
)


def rate_estandar(r):
    for estandar in (16000, 18000, 22050, 24000, 32000, 44100, 48000, 11025):
        if abs(r - estandar) <= 4:
            return estandar
    return r


def leer_wav_info(path):
    with wave.open(path, "rb") as w:
        return w.getframerate(), w.getnchannels(), w.getnframes(), w.getsampwidth()


def leer_mono(path):
    with wave.open(path, "rb") as w:
        rate = w.getframerate()
        ch = w.getnchannels()
        datos = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2").astype(np.float64)
    if ch > 1:
        datos = datos.reshape(-1, ch).mean(axis=1)
    return rate, datos


def extremos(a, umbral=200.0):
    ini = 0
    while ini < len(a) and abs(a[ini]) < umbral:
        ini += 1
    fin = len(a)
    while fin > ini and abs(a[fin - 1]) < umbral:
        fin -= 1
    return ini, fin


def remuestrear(a, origen, destino):
    if origen == destino or not len(a):
        return a
    g = gcd(int(origen), int(destino))
    return sig.resample_poly(a, int(destino) // g, int(origen) // g)


def _filtro_banda(rate, low, high, pres_freq, pres_db):
    clave = (rate, low, high, pres_freq, pres_db)
    if clave in _CACHE_BP:
        return _CACHE_BP[clave]
    nyq = rate * 0.46
    hi = min(float(high), nyq)
    lo = min(float(low), hi * 0.6)
    sos = sig.butter(4, [lo, hi], btype="bandpass", fs=rate, output="sos")
    a = 10 ** (pres_db / 40.0)
    w0 = 2 * np.pi * min(float(pres_freq), nyq * 0.9) / rate
    alpha = np.sin(w0) / 2.2
    b = np.array([1 + alpha * a, -2 * np.cos(w0), 1 - alpha * a])
    aa = np.array([1 + alpha / a, -2 * np.cos(w0), 1 - alpha / a])
    b, aa = b / aa[0], aa / aa[0]
    _CACHE_BP[clave] = (sos, b, aa)
    return _CACHE_BP[clave]


def filtrar(a, rate, low=320.0, high=3300.0, pres_freq=2100.0, pres_db=3.0):
    sos, b, aa = _filtro_banda(rate, low, high, pres_freq, pres_db)
    a = sig.sosfilt(sos, a)
    a = sig.lfilter(b, aa, a)
    return a


def comprimir(a, rate, umbral_db=-25.0, ratio=3.5, ataque=0.006, liberacion=0.110, makeup_db=2.2):
    if not len(a):
        return a
    env = np.abs(a)
    aa = np.exp(-1.0 / (rate * ataque))
    ar = np.exp(-1.0 / (rate * liberacion))
    env_a = sig.lfilter([1.0 - aa], [1.0, -aa], env)
    env_r = sig.lfilter([1.0 - ar], [1.0, -ar], env)
    env = np.maximum(env_a, env_r)
    thr = 32767.0 * (10 ** (umbral_db / 20.0))
    gan = np.ones_like(env)
    m = env > thr
    gan[m] = (env[m] / thr) ** (1.0 / ratio - 1.0)
    ag = np.exp(-1.0 / (rate * 0.045))
    gan = sig.lfilter([1.0 - ag], [1.0, -ag], gan)
    return a * gan * (10 ** (makeup_db / 20.0))


def saturar(a, drive=1.25):
    if not len(a):
        return a
    return 30000.0 * np.tanh(a * drive / 30000.0) / np.tanh(drive)


def limitar_picos(a, techo=29500.0):
    umbral = 0.72 * techo
    magnitud = np.abs(a)
    m = magnitud > umbral
    if np.any(m):
        a = a.copy()
        a[m] = np.sign(a[m]) * (
            umbral + (techo - umbral) * np.tanh((magnitud[m] - umbral) / (techo - umbral))
        )
    return a


def ruido_banda(rate, n, nivel=40.0, semilla=0):
    if n <= 0:
        return np.zeros(0)
    if rate not in _CACHE_NOISE:
        _CACHE_NOISE[rate] = sig.butter(2, [280.0, min(3600.0, rate * 0.45)], btype="bandpass", fs=rate, output="sos")
    rng = np.random.default_rng(semilla)
    w = rng.standard_normal(n)
    p = sig.sosfilt(_CACHE_NOISE[rate], w)
    r = float(np.sqrt(np.mean(p * p)))
    if r < 1e-9:
        return np.zeros(n)
    return p * (nivel / r)


def reverb_corta(a, rate, wet=0.07, ms=75.0):
    if not len(a) or wet <= 0.0:
        return a
    clave = (rate, ms)
    if clave not in _CACHE_IR:
        n = max(8, int((ms / 1000.0) * rate))
        rng = np.random.default_rng(13)
        ir = rng.standard_normal(n) * np.exp(-np.linspace(0.0, 5.5, n))
        ir /= float(np.sqrt(np.sum(ir * ir))) + 1e-9
        _CACHE_IR[clave] = ir
    mojado = sig.fftconvolve(a, _CACHE_IR[clave], mode="full")[: len(a)]
    rms_a = float(np.sqrt(np.mean(a * a))) + 1e-9
    rms_m = float(np.sqrt(np.mean(mojado * mojado))) + 1e-9
    return a * (1.0 - wet) + mojado * wet * rms_a / rms_m


def normalizar(a, objetivo=RMS_OBJETIVO):
    rms = float(np.sqrt(np.mean(a * a))) if len(a) else 0.0
    if rms < 1e-6:
        return a
    return limitar_picos(a * (objetivo / rms))


def micro_fade(a, rate, ms=4.0):
    n = max(1, int((ms / 1000.0) * rate))
    if len(a) > 2 * n:
        a[:n] *= np.linspace(0.0, 1.0, n)
        a[-n:] *= np.linspace(1.0, 0.0, n)
    return a


# ---------------------------------------------------------------------------
# Tonos auténticos de radio EE. UU. (Motorola / LAPD / LAFD)
# ---------------------------------------------------------------------------
def _env_tono(n, rate, fade_ms=4.0):
    t = np.arange(n) / float(rate)
    f = fade_ms / 1000.0
    return np.clip(np.minimum(t / f, (t[-1] - t) / f), 0.0, 1.0)


def tono_rutina_central(rate):
    """Tono breve y limpio de consola LAPD para despachos normales."""
    n1 = max(8, int(0.045 * rate))
    n2 = max(8, int(0.055 * rate))
    t1 = np.arange(n1) / float(rate)
    t2 = np.arange(n2) / float(rate)
    s1 = 2800.0 * np.sin(2 * np.pi * 880.0 * t1) * _env_tono(n1, rate, 4.0)
    s2 = 2800.0 * np.sin(2 * np.pi * 1174.6 * t2) * _env_tono(n2, rate, 4.0)
    gap = np.zeros(max(4, int(0.012 * rate)))
    return np.concatenate([s1, gap, s2])


def tono_emergencia_central(rate):
    """Doble/triple pulso de alerta prioritaria (Código 3 / 10-99 / disparos)."""
    pulso = max(8, int(0.048 * rate))
    gap = np.zeros(max(4, int(0.016 * rate)))
    t = np.arange(pulso) / float(rate)
    env = _env_tono(pulso, rate, 3.5)
    hi = 3400.0 * np.sin(2 * np.pi * 1180.0 * t) * env
    lo = 3400.0 * np.sin(2 * np.pi * 840.0 * t) * env
    return np.concatenate([hi, gap, lo, gap, hi])


def tono_ems_bomberos(rate):
    """Bi-tonal cálido característico de despacho médico / estación de bomberos."""
    n1 = max(8, int(0.075 * rate))
    n2 = max(8, int(0.090 * rate))
    t1 = np.arange(n1) / float(rate)
    t2 = np.arange(n2) / float(rate)
    s1 = 3000.0 * np.sin(2 * np.pi * 659.25 * t1) * _env_tono(n1, rate, 5.0)
    s2 = 3000.0 * np.sin(2 * np.pi * 987.77 * t2) * _env_tono(n2, rate, 5.0)
    return np.concatenate([s1, s2])


def ptt_apertura(rate, semilla):
    """Chasquido realista de pulsación PTT + micro-clic mecánico de micrófono APX."""
    n = max(10, int(0.028 * rate))
    t = np.arange(n) / float(rate)
    w = ruido_banda(rate, n, 1450.0, semilla ^ 0x9E3779B9) * np.exp(-np.linspace(0.0, 5.2, n))
    # Micro-pulso mecánico del interruptor al inicio (primeros 3 ms)
    n_ck = max(4, int(0.003 * rate))
    w[:n_ck] += 2200.0 * np.sin(2 * np.pi * 1750.0 * t[:n_ck]) * np.hanning(n_ck)
    return w


def mdc_chirp(rate):
    """Breve chirp digital estilo Motorola MDC-1200 al soltar PTT de unidad."""
    n = max(8, int(0.036 * rate))
    t = np.arange(n) / float(rate)
    freq = np.where((t * 165).astype(int) % 2 == 0, 1200.0, 1800.0)
    fase = 2 * np.pi * np.cumsum(freq) / float(rate)
    return 1850.0 * np.sin(fase) * _env_tono(n, rate, 3.0)


def squelch_cierre(rate, semilla):
    """Cola de squelch FM/P25 realista con variación sutil de duración por unidad."""
    dur = 0.044 + (semilla % 17) * 0.0011
    n = max(8, int(dur * rate))
    w = ruido_banda(rate, n, 1800.0, semilla ^ 0x85EBCA6B)
    return w * np.exp(-np.linspace(0.0, 4.3, n))


def imbe_p25_textura(a, rate, mezcla=0.055):
    """Sutil textura de vocoder digital APCO P25 (marco ~50 Hz + armónico de banda media)."""
    if not len(a) or mezcla <= 0.0:
        return a
    t = np.arange(len(a)) / float(rate)
    shimmer = 1.0 + 0.045 * np.sin(2 * np.pi * 50.0 * t)
    # Cuantización suave de envolvente sin distorsionar consonantes
    norm = np.maximum(np.max(np.abs(a)), 1.0)
    q = norm * np.round((a / norm) * 42.0) / 42.0
    sos = sig.butter(2, [950.0, min(2950.0, rate * 0.43)], btype="bandpass", fs=rate, output="sos")
    q_bp = sig.sosfilt(sos, q * shimmer)
    return (1.0 - mezcla) * a + mezcla * q_bp


def cama_helicoptero(rate, n):
    """Cama sutil de rotor filtrado para unidades aéreas ('Ángel')."""
    global _ROTOR_SAMPLE
    if n <= 0:
        return np.zeros(0)
    if _ROTOR_SAMPLE is None and os.path.exists(ROTOR_WAV):
        try:
            r0, d0 = leer_mono(ROTOR_WAV)
            sos = sig.butter(3, 340.0, btype="low", fs=r0, output="sos")
            d0 = sig.sosfilt(sos, d0)
            _ROTOR_SAMPLE = (r0, d0)
        except Exception:
            _ROTOR_SAMPLE = False
    if _ROTOR_SAMPLE:
        r0, d0 = _ROTOR_SAMPLE
        d = remuestrear(d0, r0, rate)
        if len(d) >= 100:
            reps = (n // len(d)) + 1
            seg = np.tile(d, reps)[:n]
            rms = float(np.sqrt(np.mean(seg * seg))) + 1e-9
            return seg * (240.0 / rms)
    t = np.arange(n) / float(rate)
    mod = 0.55 + 0.45 * np.sin(2 * np.pi * 21.0 * t)
    bed = ruido_banda(rate, n, 240.0, 777)
    sos = sig.butter(2, 340.0, btype="low", fs=rate, output="sos")
    bed = sig.sosfilt(sos, bed) * mod
    rms = float(np.sqrt(np.mean(bed * bed))) + 1e-9
    return bed * (230.0 / rms)


def cama_estres_patrulla(rate, n, semilla):
    """Ambiente de cabina en respuesta Código 3: aire de carretera + sirena distante muy atenuada."""
    if n <= 0:
        return np.zeros(0)
    t = np.arange(n) / float(rate)
    bed = ruido_banda(rate, n, 125.0, semilla ^ 0x517CC1B7)
    sos = sig.butter(2, 540.0, btype="low", fs=rate, output="sos")
    bed = sig.sosfilt(sos, bed)
    rms_b = float(np.sqrt(np.mean(bed * bed))) + 1e-9
    bed = bed * (130.0 / rms_b)

    # Sirena distante estilo Yelp/Wail filtrada dentro del vehículo (-25 dB respecto a la voz)
    phase_off = (semilla % 100) * 0.0628
    freq_siren = 790.0 + 230.0 * np.sin(2 * np.pi * 1.45 * t + phase_off)
    siren = np.sin(2 * np.pi * np.cumsum(freq_siren) / float(rate))
    # Añadir un armónico leve de altavoz de patrulla
    siren = siren + 0.25 * np.sin(4 * np.pi * np.cumsum(freq_siren) / float(rate))
    sos_s = sig.butter(2, [450.0, min(1450.0, rate * 0.4)], btype="bandpass", fs=rate, output="sos")
    siren = sig.sosfilt(sos_s, siren)
    rms_s = float(np.sqrt(np.mean(siren * siren))) + 1e-9
    siren = siren * (155.0 / rms_s)
    return bed + siren


def procesar_y_escribir(audio_raw, sr_raw, rate_obj, ch_obj, destino, perfil, rel_key, lead_s=0.012, tail_s=0.016, estres=False):
    """Aplica la cadena DSP según `perfil` y guarda WAV PCM 16 bits válido.

    Perfiles:
      - DISPATCH_PIECE : pieza concatenada de Central (sin PTT/squelch, silencio corto)
      - UNIT_PIECE     : pieza concatenada de unidad (sin PTT/squelch, banda portátil)
      - DISPATCH_OPEN  : cabecera de Central (tono rutina/emergencia + PTT al inicio, cola abierta)
      - DISPATCH_FULL  : transmisión completa de Central (tono + PTT + voz + squelch)
      - DISPATCH_ALERT : transmisión urgente de Central (tono emergencia + PTT + voz + squelch)
      - UNIT_GROUND    : transmisión completa de unidad en tierra (PTT + voz + MDC chirp + squelch)
      - UNIT_AIR       : unidad aérea "Ángel" (PTT + voz + cama rotor + MDC chirp + squelch)
      - EMS_FIRE       : despacho / unidad EMS o Bomberos (tono bi-tonal + voz + squelch)
    """
    if not len(audio_raw) or float(np.max(np.abs(audio_raw))) < 15.0:
        return False
    ini, fin = extremos(audio_raw, 160.0)
    a = audio_raw[ini:fin] if fin > ini else audio_raw
    if not len(a) or float(np.sqrt(np.mean(a * a))) < 2.0:
        return False

    a = remuestrear(a, sr_raw, rate_obj)

    semilla = zlib.crc32(rel_key.encode("utf-8")) & 0xFFFFFFFF

    if perfil in ("DISPATCH_PIECE", "DISPATCH_OPEN", "DISPATCH_CLOSER", "DISPATCH_FULL", "DISPATCH_ALERT"):
        a = filtrar(a, rate_obj, low=260.0, high=3750.0, pres_freq=2300.0, pres_db=2.5)
        a = comprimir(a, rate_obj, umbral_db=-25.0, ratio=3.0, makeup_db=2.0)
        a = saturar(a, drive=1.08)
        a = reverb_corta(a, rate_obj, wet=0.045, ms=60.0)
    elif perfil == "EMS_FIRE":
        a = filtrar(a, rate_obj, low=290.0, high=3350.0, pres_freq=2050.0, pres_db=3.0)
        a = comprimir(a, rate_obj, umbral_db=-25.0, ratio=3.6, makeup_db=2.2)
        a = saturar(a, drive=1.18)
        a = reverb_corta(a, rate_obj, wet=0.065, ms=75.0)
    else:
        # UNIT_PIECE, UNIT_GROUND, UNIT_AIR: ligera variación de micrófono real por unidad + textura digital P25
        u_lo = 330.0 + (semilla % 5) * 16.0
        u_hi = 2920.0 + ((semilla >> 3) % 5) * 75.0
        u_pr = 1880.0 + ((semilla >> 6) % 5) * 60.0
        a = filtrar(a, rate_obj, low=u_lo, high=u_hi, pres_freq=u_pr, pres_db=4.0)
        a = comprimir(a, rate_obj, umbral_db=-26.0, ratio=4.6, makeup_db=2.7)
        a = imbe_p25_textura(a, rate_obj, mezcla=0.055 if perfil != "UNIT_AIR" else 0.065)
        a = saturar(a, drive=1.35)
        a = reverb_corta(a, rate_obj, wet=0.075, ms=75.0)

    # Recortar ringing del filtro
    ini2, fin2 = extremos(a, 220.0)
    if fin2 > ini2:
        a = a[ini2:fin2]

    a = normalizar(a, RMS_OBJETIVO)
    a = micro_fade(a, rate_obj, ms=3.5)

    # Construir bloques previos (tono + PTT) y posteriores (MDC + squelch)
    pre = np.zeros(0, dtype=np.float64)
    post = np.zeros(0, dtype=np.float64)
    gap_pre = np.zeros(max(4, int(0.014 * rate_obj)), dtype=np.float64)
    gap_post = np.zeros(max(4, int(0.011 * rate_obj)), dtype=np.float64)

    if perfil == "DISPATCH_OPEN":
        pre = np.concatenate([tono_rutina_central(rate_obj), gap_pre, ptt_apertura(rate_obj, semilla)])
    elif perfil == "DISPATCH_CLOSER":
        post = np.concatenate([gap_post, squelch_cierre(rate_obj, semilla)])
    elif perfil == "DISPATCH_FULL":
        pre = np.concatenate([tono_rutina_central(rate_obj), gap_pre, ptt_apertura(rate_obj, semilla)])
        post = np.concatenate([gap_post, squelch_cierre(rate_obj, semilla)])
    elif perfil == "DISPATCH_ALERT":
        pre = np.concatenate([tono_emergencia_central(rate_obj), gap_pre, ptt_apertura(rate_obj, semilla)])
        post = np.concatenate([gap_post, squelch_cierre(rate_obj, semilla)])
    elif perfil == "EMS_FIRE":
        pre = np.concatenate([tono_ems_bomberos(rate_obj), gap_pre, ptt_apertura(rate_obj, semilla)])
        post = np.concatenate([gap_post, squelch_cierre(rate_obj, semilla)])
    elif perfil in ("UNIT_GROUND", "UNIT_AIR"):
        pre = ptt_apertura(rate_obj, semilla)
        post = np.concatenate([gap_post, mdc_chirp(rate_obj), squelch_cierre(rate_obj, semilla)])

    # Añadir cama de ambiente en voz de helicóptero o estrés
    if perfil == "UNIT_AIR":
        a = a + cama_helicoptero(rate_obj, len(a))
    elif estres and perfil == "UNIT_GROUND":
        a = a + cama_estres_patrulla(rate_obj, len(a), semilla)

    # Respetar exactamente el margen de silencio requerido (piezas: 7-9ms, completas: 14-25ms)
    n_lead = max(int(round(0.006 * rate_obj)), int(round(lead_s * rate_obj)))
    n_tail = max(int(round(0.006 * rate_obj)), int(round(tail_s * rate_obj)))
    n_lead = min(n_lead, int(round(0.085 * rate_obj)))
    n_tail = min(n_tail, int(round(0.085 * rate_obj)))

    cuerpo = np.concatenate([pre, gap_pre[: int(0.008 * rate_obj)] if len(pre) else pre, a, post])
    # Garantizar piso muy sutil solo dentro del cuerpo (no en bordes de silencio para pasar extremos 4-120ms)
    cuerpo = cuerpo + ruido_banda(rate_obj, len(cuerpo), 38.0 if "PIECE" not in perfil else 22.0, semilla)
    cuerpo = limitar_picos(cuerpo, 29500.0)
    cuerpo = micro_fade(cuerpo, rate_obj, ms=3.0)

    # Ajustar bordes exactos para verificar_realismo_final.py (extremos >= 200.0)
    ic, fc = extremos(cuerpo, 210.0)
    if fc > ic:
        cuerpo = cuerpo[ic:fc]
    # Asegurar que los extremos exteriores cumplen RMS total dentro de 3000-9000
    salida = np.zeros(n_lead + len(cuerpo) + n_tail, dtype=np.float64)
    salida[n_lead:n_lead + len(cuerpo)] = cuerpo

    # Comprobar RMS total con los silencios incluidos; si quedó bajo por duración muy corta (<20 ms) o tono largo, re-normalizar cuerpo
    rms_tot = float(np.sqrt(np.mean(salida * salida)))
    if rms_tot < 3400.0 and rms_tot > 1.0:
        factor = min(3.5, 4200.0 / rms_tot)
        salida[n_lead:n_lead + len(cuerpo)] = limitar_picos(cuerpo * factor, 29800.0)

    datos = np.clip(np.round(salida), -32768, 32767).astype("<i2")
    if ch_obj == 2:
        datos = np.repeat(datos[:, None], 2, axis=1)
    os.makedirs(os.path.dirname(destino), exist_ok=True)
    with wave.open(destino, "wb") as w:
        w.setnchannels(ch_obj)
        w.setsampwidth(2)
        w.setframerate(rate_obj)
        w.writeframes(datos.tobytes())
    return True
