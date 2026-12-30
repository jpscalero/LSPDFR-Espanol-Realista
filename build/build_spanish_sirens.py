"""Synthesize authentic Spanish sirens & airhorns (AS-320 Wail/Yelp, Bitono Hi-Lo CNP/GC/SAMUR/Bomberos) and pack vehicles.awc."""
from __future__ import annotations

import shutil
import subprocess
import wave
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
GTA = Path(r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
DOTNET = ROOT / ".local/codewalker_audit/dotnet/dotnet.exe"
RPF_AUDIT = ROOT / "build/rpf_audit/bin/Release/net10.0/rpf_audit.dll"
BASE_AWC = ROOT / ".local/base_extract/audio/vehicles.awc"
SIRENS_WAV_DIR = ROOT / ".local/sirens_es"
PKG_DIR = ROOT / ".local/staging_lml/ES_Sirenas_Espanolas"


def _write_wav(path: Path, samples: np.ndarray, sr: int = 32000) -> None:
    # Align length to multiple of 8 samples (ADPCM / PCM encryption alignment)
    n = (len(samples) // 8) * 8
    samples = samples[:n]
    # Short fade at start/end edges (2 ms) so loop boundary is click-free
    fade = min(64, n // 16)
    if fade > 0:
        ramp = np.linspace(0.0, 1.0, fade)
        samples[:fade] *= ramp
        samples[-fade:] *= ramp[::-1]
    pcm = np.clip(samples * 30500.0, -32767.0, 32767.0).astype("<i2")
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


def synth_sweep(f_low: float, f_high: float, duration: float, cycles: int = 1, sr: int = 32000, speaker_drive: float = 1.6) -> np.ndarray:
    """Continuous phase-coherent European/Spanish AS-320 siren sweep (zero click on loop)."""
    n = int(round(duration * sr) // 8) * 8
    t = np.arange(n, dtype=np.float64) / sr
    dur = n / sr
    # Sinusoidal/triangular-like sweep
    mod = 0.5 - 0.5 * np.cos(2.0 * np.pi * cycles * (t / dur))
    freq = f_low + (f_high - f_low) * mod
    phase = 2.0 * np.pi * np.cumsum(freq) / sr
    sig = 0.65 * np.sin(phase) + 0.25 * np.sin(2.0 * phase) + 0.12 * np.sin(3.0 * phase) + 0.05 * np.sin(5.0 * phase)
    sig = np.tanh(sig * speaker_drive)
    return sig / max(1e-6, np.max(np.abs(sig))) * 0.90


def synth_hilo(f1: float, f2: float, tone_dur: float, cycles: int = 1, sr: int = 32000, brass: bool = False) -> np.ndarray:
    """Authentic Spanish/European two-tone Hi-Lo siren (CNP/GC 440/587 Hz, SAMUR 660/880 Hz, Bomberos dual-chord)."""
    half_n = int(round(tone_dur * sr))
    half_n = (half_n // 8) * 8
    chunks = []
    for _ in range(cycles):
        for idx, f in enumerate((f2, f1)):
            t = np.arange(half_n, dtype=np.float64) / sr
            fade = min(96, half_n // 12)
            env = np.ones(half_n, dtype=np.float64)
            env[:fade] = np.linspace(0.0, 1.0, fade)
            env[-fade:] = np.linspace(1.0, 0.0, fade)
            if brass:
                # Martin-Horn style dual reed richness
                w = (
                    0.55 * np.sin(2 * np.pi * f * t)
                    + 0.30 * np.sin(2 * np.pi * (f * 1.25) * t)
                    + 0.22 * np.sin(2 * np.pi * (2 * f) * t)
                    + 0.12 * np.sin(2 * np.pi * (3 * f) * t)
                )
            else:
                # Electronic Vama Bitono Hi-Lo
                w = (
                    0.68 * np.sin(2 * np.pi * f * t)
                    + 0.24 * np.sin(2 * np.pi * (2 * f) * t)
                    + 0.12 * np.sin(2 * np.pi * (3 * f) * t)
                )
            w = np.tanh(w * 1.55) * env
            chunks.append(w)
    sig = np.concatenate(chunks)
    n = (len(sig) // 8) * 8
    sig = sig[:n]
    return sig / max(1e-6, np.max(np.abs(sig))) * 0.90


def synth_horn(f_a: float, f_b: float, duration: float, sr: int = 32000) -> np.ndarray:
    """Pneumatic Spanish police / fire airhorn."""
    n = (int(round(duration * sr)) // 8) * 8
    t = np.arange(n, dtype=np.float64) / sr
    sig = (
        0.55 * np.sin(2 * np.pi * f_a * t)
        + 0.45 * np.sin(2 * np.pi * f_b * t)
        + 0.25 * np.sin(2 * np.pi * (2 * f_a) * t)
        + 0.20 * np.sin(2 * np.pi * (2 * f_b) * t)
        + 0.12 * np.sin(2 * np.pi * (3 * f_a) * t)
    )
    # Slight pneumatic flutter
    sig *= 1.0 + 0.04 * np.sin(2 * np.pi * 24.0 * t)
    sig = np.tanh(sig * 1.8)
    return sig / max(1e-6, np.max(np.abs(sig))) * 0.92


def main() -> int:
    if SIRENS_WAV_DIR.exists():
        shutil.rmtree(SIRENS_WAV_DIR)
    SIRENS_WAV_DIR.mkdir(parents=True)

    # Map verified 29-bit adjusted AWC stream hashes (matching vehicles.awc) -> synthesized Spanish audio
    streams = {
        "0x0D329446": ("SIREN_PA20A_WAIL", synth_sweep(650.0, 1520.0, 3.84, cycles=1, speaker_drive=1.65)),
        "0x1DCB1748": ("SIREN_2", synth_sweep(710.0, 1620.0, 0.36, cycles=1, speaker_drive=1.75)),
        "0x0A76DF50": ("POLICE_WARNING", synth_hilo(440.0, 587.33, 0.42, cycles=1, brass=False)),
        "0x05C844CA": ("AMBULANCE_WARNING", synth_hilo(660.0, 880.0, 0.38, cycles=1, brass=False)),
        "0x14BFBCE3": ("FIRE_TRUCK_HORN", synth_horn(220.0, 277.18, 0.48)),
        "0x0EA58C7C": ("AIRHORN_EQD", synth_horn(262.0, 349.23, 0.32)),
        "0x1C98C4D5": ("SIREN_WAIL_01", synth_sweep(660.0, 1500.0, 3.60, cycles=1, speaker_drive=1.60)),
        "0x0A8960B6": ("SIREN_WAIL_02", synth_hilo(435.0, 580.0, 0.44, cycles=1, brass=False)),
        "0x17DDFB5C": ("SIREN_WAIL_03", synth_hilo(440.0, 587.33, 0.56, cycles=1, brass=True)),
        "0x0E0DA7BC": ("SIREN_WAIL_04", synth_hilo(670.0, 893.0, 0.40, cycles=1, brass=False)),
        "0x144C8602": ("SIREN_QUICK_01", synth_sweep(720.0, 1600.0, 0.34, cycles=1, speaker_drive=1.7)),
        "0x0A49B203": ("SIREN_QUICK_02", synth_sweep(760.0, 1700.0, 0.24, cycles=1, speaker_drive=1.8)),
        "0x013F5FE7": ("SIREN_QUICK_03", synth_sweep(620.0, 1380.0, 0.36, cycles=1, speaker_drive=1.6)),
        "0x16E74B3E": ("SIREN_QUICK_04", synth_sweep(780.0, 1750.0, 0.32, cycles=1, speaker_drive=1.7)),
    }

    for hx, (label, sig) in streams.items():
        _write_wav(SIRENS_WAV_DIR / f"{hx}.wav", sig, sr=32000)

    if PKG_DIR.exists():
        shutil.rmtree(PKG_DIR)
    (PKG_DIR / "audio").mkdir(parents=True)
    out_awc = PKG_DIR / "audio/vehicles.awc"

    cmd = [str(DOTNET), str(RPF_AUDIT), "awc-import", str(BASE_AWC), "", str(SIRENS_WAV_DIR), str(out_awc), "--gta", str(GTA)]
    r = subprocess.run(cmd, capture_output=True, text=True, check=False)
    print(r.stdout)
    if r.returncode != 0 or not out_awc.exists():
        raise RuntimeError(f"awc-import failed:\n{r.stderr}")

    orig_sz = BASE_AWC.stat().st_size
    new_sz = out_awc.stat().st_size
    print(f"AWC size: orig={orig_sz:,} -> new={new_sz:,} bytes")
    if new_sz > orig_sz:
        raise RuntimeError(f"New vehicles.awc ({new_sz}) exceeds vanilla budget ({orig_sz})!")

    # Verify awc-list reads the packed archive cleanly
    chk = subprocess.run([str(DOTNET), str(RPF_AUDIT), "awc-list", str(out_awc), "--gta", str(GTA)], capture_output=True, text=True, check=False)
    if chk.returncode != 0 or "streams=553" not in chk.stdout:
        raise RuntimeError(f"awc-list verification failed:\n{chk.stdout}\n{chk.stderr}")

    (PKG_DIR / "install.xml").write_text(
        """<?xml version='1.0' encoding='utf-8'?>
<EasyInstall>
  <Name>ES_Sirenas_Espanolas</Name>
  <Author>EcoSystem ES</Author>
  <Version>6.0</Version>
  <Metadata />
  <Resources>
    <Resource name="ES_Sirenas_Espanolas" scriptName="es_sirenas_espanolas">
      <FileReplacement>
        <GamePath>audio:/sfx/resident/vehicles.awc</GamePath>
        <FilePath>audio/vehicles.awc</FilePath>
      </FileReplacement>
    </Resource>
  </Resources>
</EasyInstall>
""",
        encoding="utf-8",
    )
    print("SIRENS PACK STAGED OK:", out_awc)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
