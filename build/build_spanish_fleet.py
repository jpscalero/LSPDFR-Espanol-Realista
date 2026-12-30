"""Build all Spanish emergency fleet LML packages, Taxi de Madrid, and Bomberos/Tow replacements."""
from __future__ import annotations

import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT / "build") not in sys.path:
    sys.path.insert(0, str(ROOT / "build"))

from dds_codec import save_dds  # noqa: E402
from es_gfx import (  # noqa: E402
    draw_battenberg,
    draw_bomberos_crest,
    draw_centered_text,
    draw_cnp_crest,
    draw_es_plate,
    draw_gc_crest,
    draw_madrid_taxi_crest,
    draw_pmm_crest,
    draw_spain_flag,
    load_font,
)

GTA = Path(r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
DOTNET = ROOT / ".local/codewalker_audit/dotnet/dotnet.exe"
RPF_AUDIT = ROOT / "build/rpf_audit/bin/Release/net10.0/rpf_audit.dll"
STAGING_LML = ROOT / ".local/staging_lml"
STAGING_ELS = ROOT / ".local/staging_els"
UV_INSPECT = ROOT / ".local/uv_inspect"
BASE_EXTRACT = ROOT / ".local/base_extract"

NAVY = (12, 26, 58, 255)
COBALT = (18, 72, 168, 255)
WHITE = (244, 246, 250, 255)
YELLOW_HV = (226, 244, 24, 255)
YELLOW_MAD = (250, 206, 18, 255)
BLUE_MAD = (16, 78, 174, 255)
GC_GREEN = (0, 86, 46, 255)
GC_DARK = (0, 52, 28, 255)
RED_ES = (186, 20, 28, 255)
AMBER_UI = (232, 128, 16, 255)


def run_ytd_import(ytd_path: Path, dds_dir: Path) -> None:
    cmd = [str(DOTNET), str(RPF_AUDIT), "ytd-import", str(ytd_path), str(dds_dir), "--gta", str(GTA)]
    r = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if r.returncode != 0:
        raise RuntimeError(f"ytd-import failed on {ytd_path}:\n{r.stdout}\n{r.stderr}")


def _paint_box(draw: ImageDraw.ImageDraw, x0: int, y0: int, x1: int, y1: int, fill) -> None:
    draw.rectangle([x0, y0, x1, y1], fill=fill)


def _paste_rgba(dst: Image.Image, src: Image.Image, box: tuple[int, int, int, int]) -> None:
    x0, y0, x1, y1 = box
    w, h = max(4, x1 - x0), max(4, y1 - y0)
    resized = src.resize((w, h), Image.Resampling.LANCZOS)
    dst.alpha_composite(resized, (x0, y0))


def build_cnp_c4_or_pmm_c4(agency: str, unit: str, plate: str, out_size=(2048, 2048)) -> Image.Image:
    """Repaint C4 Picasso UV (rotulacion_sign_1 / 2) cleanly for PMM or CNP variant."""
    base = Image.open(UV_INSPECT / "cnp_c4/rotulacion_sign_1.dds").convert("RGBA").resize(out_size, Image.Resampling.LANCZOS)
    w, h = out_size
    sx, sy = w / 4096.0, h / 4096.0

    # Replace white hood text, left door panel, right door panel, roof number, and plates cleanly
    d = ImageDraw.Draw(base)
    if agency == "PMM":
        # Clean full white body panels where CNP dark navy sat + crisp Madrid Battenberg
        base = Image.new("RGBA", out_size, WHITE)
        d = ImageDraw.Draw(base)
        crest = draw_pmm_crest(256)
        title, sub, accent, accent2 = "POLICÍA MUNICIPAL", "MADRID · 092", BLUE_MAD, YELLOW_MAD
    else:
        crest = draw_cnp_crest(256)
        title, sub, accent, accent2 = "POLICÍA", "NACIONAL · 091", COBALT, RED_ES

    # Left & Right side body strips + text (exact verified UV zones from _sheet_extra_1 cnp_c4)
    for y_band in [(int(750 * sy), int(1520 * sy)), (int(1640 * sy), int(2380 * sy))]:
        yb0, yb1 = y_band
        if agency == "PMM":
            draw_battenberg(d, (int(280 * sx), yb1 - int(190 * sy), int(2180 * sx), yb1 - int(90 * sy)), 16, 2, BLUE_MAD, YELLOW_MAD)
            d.rectangle([int(280 * sx), yb1 - int(90 * sy), int(2180 * sx), yb1 - int(50 * sy)], fill=BLUE_MAD)
            draw_centered_text(d, 1130 * sx, yb0 + 230 * sy, title, load_font(int(108 * sy)), fill=BLUE_MAD)
            draw_centered_text(d, 1130 * sx, yb0 + 375 * sy, sub, load_font(int(88 * sy)), fill=(22, 26, 36, 255))
            _paste_rgba(base, crest, (int(1740 * sx), yb0 + int(120 * sy), int(2060 * sx), yb0 + int(440 * sy)))
            draw_spain_flag(base, (int(310 * sx), yb0 + int(190 * sy), int(530 * sx), yb0 + int(340 * sy)))
        else:
            d.rectangle([int(320 * sx), yb0 + int(120 * sy), int(1980 * sx), yb1 - int(120 * sy)], fill=NAVY)
            d.rectangle([int(320 * sx), yb1 - int(160 * sy), int(1980 * sx), yb1 - int(110 * sy)], fill=RED_ES)
            d.rectangle([int(320 * sx), yb1 - int(110 * sy), int(1980 * sx), yb1 - int(75 * sy)], fill=YELLOW_MAD)
            draw_centered_text(d, 1080 * sx, yb0 + 240 * sy, title, load_font(int(145 * sy)), fill=WHITE)
            draw_centered_text(d, 1080 * sx, yb0 + 400 * sy, sub, load_font(int(90 * sy)), fill=YELLOW_MAD)
            _paste_rgba(base, crest, (int(1640 * sx), yb0 + int(110 * sy), int(1960 * sx), yb0 + int(430 * sy)))

    # Hood text (top center-left & top right mirror)
    d.rectangle([int(420 * sx), int(380 * sy), int(1640 * sx), int(700 * sy)], fill=WHITE if agency == "PMM" else NAVY)
    draw_centered_text(d, 1030 * sx, 515 * sy, "POLICÍA" if agency == "CNP" else "POLICÍA MUNICIPAL", load_font(int(95 * sy)), fill=BLUE_MAD if agency == "PMM" else WHITE)
    _paste_rgba(base, crest, (int(900 * sx), int(160 * sy), int(1160 * sx), int(400 * sy)))
    draw_spain_flag(base, (int(1660 * sx), int(470 * sy), int(1900 * sx), int(630 * sy)))

    # Trunk text (top right)
    d.rectangle([int(2480 * sx), int(620 * sy), int(3980 * sx), int(1150 * sy)], fill=WHITE if agency == "PMM" else NAVY)
    draw_centered_text(d, 3230 * sx, 820 * sy, "092 · MADRID" if agency == "PMM" else "POLICÍA · 091", load_font(int(115 * sy)), fill=BLUE_MAD if agency == "PMM" else WHITE)
    if agency == "PMM":
        draw_battenberg(d, (int(2480 * sx), int(1020 * sy), int(3980 * sx), int(1130 * sy)), 14, 2, BLUE_MAD, YELLOW_MAD)

    # Roof unit ID box (right lower white panel)
    d.rectangle([int(2420 * sx), int(1180 * sy), int(3980 * sx), int(3120 * sy)], fill=WHITE)
    draw_centered_text(d, 3200 * sx, 2900 * sy, unit, load_font(int(260 * sy)), fill=BLUE_MAD if agency == "PMM" else (18, 24, 42, 255))

    # Plates
    pl_im = draw_es_plate(plate, int(1100 * sx), int(270 * sy))
    _paste_rgba(base, pl_im, (int(2750 * sx), int(3300 * sy), int(3850 * sx), int(3570 * sy)))
    _paste_rgba(base, pl_im, (int(2750 * sx), int(3610 * sy), int(3850 * sx), int(3880 * sy)))
    return base


def build_altea_livery(agency: str, unit: str, plate: str, out_size=(2048, 2048)) -> Image.Image:
    """Repaint SEAT Altea XL UV (cnp_altea/rotulacion_sign_1) keeping exact white vehicle silhouette bounds."""
    orig = Image.open(UV_INSPECT / "cnp_altea/rotulacion_sign_1.dds").convert("RGBA").resize(out_size, Image.Resampling.LANCZOS)
    w, h = out_size
    sx, sy = w / 4096.0, h / 4096.0
    arr = np.asarray(orig).copy()

    # For PMM / GC, clean body panels and preserve trim cleanly
    if agency == "PMM":
        # Lighten dark navy paint to crisp white/ice white on hood & trunk panels
        dark_mask = (arr[..., 0] < 35) & (arr[..., 1] < 45) & (arr[..., 2] < 70)
        # Apply white on outer body areas (left/right silhouette wraps), keep bumper/trim zones dark near top-left
        arr[dark_mask] = [244, 246, 250, 255]
        base = Image.fromarray(arr, "RGBA")
        crest = draw_pmm_crest(256)
        brand_fg = BLUE_MAD
        stripe_fn = lambda d, bx: draw_battenberg(d, bx, 16, 2, BLUE_MAD, YELLOW_MAD)
        title, sub = "POLICÍA MUNICIPAL", "MADRID · 092"
    elif agency == "GC":
        dark_mask = (arr[..., 0] < 35) & (arr[..., 1] < 45) & (arr[..., 2] < 70)
        arr[dark_mask] = [244, 246, 244, 255]
        base = Image.fromarray(arr, "RGBA")
        crest = draw_gc_crest(256, "062")
        brand_fg = GC_GREEN
        stripe_fn = lambda d, bx: d.rectangle(list(bx), fill=GC_GREEN)
        title, sub = "GUARDIA CIVIL", "SEGURIDAD CIUDADANA · 062"
    else:
        base = orig
        crest = draw_cnp_crest(256)
        brand_fg = WHITE
        stripe_fn = lambda d, bx: d.rectangle(list(bx), fill=COBALT)
        title, sub = "POLICÍA", "NACIONAL · 091"

    d = ImageDraw.Draw(base)
    bg_hood = (12, 24, 52, 255) if agency == "CNP" else WHITE

    # Clear donor lower red/yellow swooshes & side logos completely on Altea
    d.rectangle([int(50 * sx), int(2260 * sy), int(2560 * sx), int(2560 * sy)], fill=WHITE)
    d.rectangle([int(50 * sx), int(3200 * sy), int(2560 * sx), int(3600 * sy)], fill=WHITE)
    for y0, y1 in [(int(1900 * sy), int(2300 * sy)), (int(2840 * sy), int(3240 * sy))]:
        d.rectangle([int(560 * sx), y0, int(2350 * sx), y1], fill=WHITE)
        stripe_fn(d, (int(560 * sx), y0 + int(20 * sy), int(2320 * sx), y0 + int(95 * sy)))
        if agency == "GC":
            d.rectangle([int(560 * sx), y0 + int(100 * sy), int(2320 * sx), y1 - int(35 * sy)], fill=GC_GREEN)
            draw_centered_text(d, 1360 * sx, y0 + 215 * sy, title, load_font(int(110 * sy)), fill=WHITE)
            draw_centered_text(d, 1360 * sx, y0 + 325 * sy, "062", load_font(int(80 * sy)), fill=YELLOW_MAD)
        else:
            draw_centered_text(d, 1360 * sx, y0 + 195 * sy, title, load_font(int(105 * sy)), fill=brand_fg if agency != "CNP" else NAVY)
            draw_centered_text(d, 1360 * sx, y0 + 315 * sy, sub, load_font(int(68 * sy)), fill=(28, 34, 46, 255))
        _paste_rgba(base, crest, (int(1975 * sx), y0 + int(115 * sy), int(2255 * sx), y0 + int(390 * sy)))
        draw_spain_flag(base, (int(600 * sx), y0 + int(165 * sy), int(830 * sx), y0 + int(315 * sy)))

    # Trunk & Roof (right panel)
    d.rectangle([int(2620 * sx), int(200 * sy), int(3980 * sx), int(1220 * sy)], fill=bg_hood if agency == "CNP" else (GC_GREEN if agency == "GC" else WHITE))
    draw_centered_text(d, 3300 * sx, 850 * sy, f"{title} · {'062' if agency=='GC' else ('092' if agency=='PMM' else '091')}", load_font(int(96 * sy)), fill=WHITE if agency != "PMM" else BLUE_MAD)
    draw_spain_flag(base, (int(2660 * sx), int(340 * sy), int(3000 * sx), int(560 * sy)))

    # Hood left top (mirrored in donor UV; clean paint + crest + title)
    d.rectangle([int(620 * sx), int(620 * sy), int(1840 * sx), int(980 * sy)], fill=bg_hood)
    draw_centered_text(d, 1230 * sx, 800 * sy, "POLICÍA MUNICIPAL" if agency == "PMM" else ("GUARDIA CIVIL" if agency == "GC" else "POLICÍA"), load_font(int(105 * sy)), fill=BLUE_MAD if agency == "PMM" else (GC_GREEN if agency == "GC" else WHITE))
    draw_spain_flag(base, (int(660 * sx), int(360 * sy), int(960 * sx), int(560 * sy)))
    _paste_rgba(base, crest, (int(1560 * sx), int(260 * sy), int(1840 * sx), int(540 * sy)))

    # Roof unit ID
    d.rectangle([int(2620 * sx), int(2520 * sy), int(3980 * sx), int(3360 * sy)], fill=WHITE)
    draw_centered_text(d, 3300 * sx, 2940 * sy, unit, load_font(int(280 * sy)), fill=BLUE_MAD if agency == "PMM" else (GC_GREEN if agency == "GC" else NAVY))

    # Plates
    pl_im = draw_es_plate(plate, int(1120 * sx), int(260 * sy))
    _paste_rgba(base, pl_im, (int(2750 * sx), int(3440 * sy), int(3870 * sx), int(3700 * sy)))
    _paste_rgba(base, pl_im, (int(2750 * sx), int(3740 * sy), int(3870 * sx), int(4000 * sy)))
    return base


def build_jumpy_livery(agency: str, unit: str, plate: str, out_size=(2048, 2048)) -> Image.Image:
    """Repaint Citroën Jumpy Van UV (cnp_jumpy/rotulacion_sign_1) for UIP, PMM, GC, or ATGC."""
    orig = Image.open(UV_INSPECT / "cnp_jumpy/rotulacion_sign_1.dds").convert("RGBA").resize(out_size, Image.Resampling.LANCZOS)
    w, h = out_size
    sx, sy = w / 4096.0, h / 4096.0
    arr = np.asarray(orig).copy()

    if agency == "ATGC":
        # High-vis fluorescent yellow van upper/doors + emerald green lower accent
        dark_mask = (arr[..., 0] < 35) & (arr[..., 1] < 45) & (arr[..., 2] < 70)
        arr[dark_mask] = [226, 244, 24, 255]
        base = Image.fromarray(arr, "RGBA")
        body_bg, accent, fg = YELLOW_HV, GC_GREEN, GC_DARK
        crest = draw_gc_crest(256, "TRÁFICO")
        title, sub = "GUARDIA CIVIL · TRÁFICO", "ATESTADOS · 062"
    elif agency == "GC":
        dark_mask = (arr[..., 0] < 35) & (arr[..., 1] < 45) & (arr[..., 2] < 70)
        arr[dark_mask] = [0, 78, 42, 255]
        base = Image.fromarray(arr, "RGBA")
        body_bg, accent, fg = GC_GREEN, YELLOW_MAD, WHITE
        crest = draw_gc_crest(256, "USECIC")
        title, sub = "GUARDIA CIVIL", "USECIC · 062"
    elif agency == "PMM":
        dark_mask = (arr[..., 0] < 35) & (arr[..., 1] < 45) & (arr[..., 2] < 70)
        arr[dark_mask] = [244, 246, 250, 255]
        base = Image.fromarray(arr, "RGBA")
        body_bg, accent, fg = WHITE, BLUE_MAD, BLUE_MAD
        crest = draw_pmm_crest(256)
        title, sub = "POLICÍA MUNICIPAL", "MADRID · 092"
    else:  # UIP CNP
        base = orig
        body_bg, accent, fg = NAVY, AMBER_UI, WHITE
        crest = draw_cnp_crest(256)
        title, sub = "POLICÍA NACIONAL", "U.I.P. · INTERVENCIÓN · 091"

    d = ImageDraw.Draw(base)
    # Clean donor red/yellow swooshes & text completely on Jumpy
    d.rectangle([int(80 * sx), int(2240 * sy), int(2460 * sx), int(2800 * sy)], fill=body_bg)
    d.rectangle([int(80 * sx), int(3350 * sy), int(2650 * sx), int(4060 * sy)], fill=body_bg)
    for y0, y1 in [(int(1760 * sy), int(2280 * sy)), (int(2860 * sy), int(3380 * sy))]:
        d.rectangle([int(380 * sx), y0, int(2380 * sx), y1], fill=body_bg)
        if agency == "PMM":
            draw_battenberg(d, (int(380 * sx), y1 - int(140 * sy), int(2380 * sx), y1 - int(45 * sy)), 16, 2, BLUE_MAD, YELLOW_MAD)
        elif agency == "UIP":
            d.rectangle([int(380 * sx), y1 - int(120 * sy), int(2380 * sx), y1 - int(60 * sy)], fill=RED_ES)
            d.rectangle([int(380 * sx), y1 - int(60 * sy), int(2380 * sx), y1 - int(25 * sy)], fill=AMBER_UI)
        else:
            d.rectangle([int(380 * sx), y1 - int(120 * sy), int(2380 * sx), y1 - int(40 * sy)], fill=accent)
        draw_centered_text(d, 1340 * sx, y0 + 165 * sy, title, load_font(int(105 * sy)), fill=fg)
        draw_centered_text(d, 1340 * sx, y0 + 295 * sy, sub, load_font(int(68 * sy)), fill=GC_DARK if agency == "ATGC" else (YELLOW_MAD if agency in ("GC", "UIP") else (30, 36, 52, 255)))
        _paste_rgba(base, crest, (int(1990 * sx), y0 + int(60 * sy), int(2300 * sx), y0 + int(370 * sy)))
        draw_spain_flag(base, (int(410 * sx), y0 + int(115 * sy), int(650 * sx), y0 + int(275 * sy)))

    # Hood & Back doors top-right
    d.rectangle([int(2480 * sx), int(580 * sy), int(3980 * sx), int(1200 * sy)], fill=body_bg)
    draw_centered_text(d, 3230 * sx, 850 * sy, f"{title}", load_font(int(95 * sy)), fill=fg)
    if agency == "PMM" or agency == "ATGC":
        draw_battenberg(d, (int(2480 * sx), int(1020 * sy), int(3980 * sx), int(1170 * sy)), 14, 2, BLUE_MAD if agency == "PMM" else YELLOW_HV, YELLOW_MAD if agency == "PMM" else GC_GREEN)
    d.rectangle([int(260 * sx), int(680 * sy), int(1820 * sx), int(1050 * sy)], fill=body_bg)
    draw_centered_text(d, 1040 * sx, 860 * sy, "U.I.P. 091" if agency == "UIP" else title, load_font(int(100 * sy)), fill=fg)
    _paste_rgba(base, crest, (int(1420 * sx), int(300 * sy), int(1720 * sx), int(600 * sy)))

    # Roof unit ID
    d.rectangle([int(2540 * sx), int(2020 * sy), int(3440 * sx), int(2980 * sy)], fill=WHITE)
    draw_centered_text(d, 2990 * sx, 2500 * sy, unit, load_font(int(260 * sy)), fill=BLUE_MAD if agency == "PMM" else (GC_DARK if agency in ("GC", "ATGC") else NAVY))

    # Plate
    pl_im = draw_es_plate(plate, int(920 * sx), int(230 * sy))
    _paste_rgba(base, pl_im, (int(2880 * sx), int(3600 * sy), int(3800 * sx), int(3830 * sy)))
    return base


def build_mondeo_livery(agency: str, unit: str, plate: str, out_size=(2048, 2048)) -> Image.Image:
    """Repaint Ford Mondeo UV (pm_mondeo/fus_sign_1) cleanly for CNP, GC, or ATGC."""
    w, h = out_size
    sx, sy = w / 2048.0, h / 2048.0
    if agency == "ATGC":
        bg, accent, txt = YELLOW_HV, GC_GREEN, GC_DARK
        crest = draw_gc_crest(256, "TRÁFICO")
        title, sub = "GUARDIA CIVIL", "TRÁFICO · 062"
    elif agency == "GC":
        bg, accent, txt = WHITE, GC_GREEN, GC_DARK
        crest = draw_gc_crest(256, "062")
        title, sub = "GUARDIA CIVIL", "SEGURIDAD CIUDADANA · 062"
    else:  # CNP
        bg, accent, txt = WHITE, NAVY, NAVY
        crest = draw_cnp_crest(256)
        title, sub = "POLICÍA", "NACIONAL · 091"

    base = Image.new("RGBA", out_size, bg)
    d = ImageDraw.Draw(base)
    # Hood panel top-center/right (x: 1120..1760, y: 120..620)
    d.rectangle([int(1140 * sx), int(120 * sy), int(1740 * sx), int(620 * sy)], fill=accent if agency == "CNP" else bg)
    _paste_rgba(base, crest, (int(1340 * sx), int(180 * sy), int(1540 * sx), int(380 * sy)))
    draw_centered_text(d, 1440 * sx, 445 * sy, "POLICÍA · 091" if agency == "CNP" else "GUARDIA CIVIL", load_font(int(58 * sy)), fill=WHITE if agency == "CNP" else txt)
    draw_spain_flag(base, (int(1375 * sx), int(510 * sy), int(1505 * sx), int(595 * sy)))

    # Left/Right side body (exact fus_sign_1 coordinates: y=1160..1460 & y=1600..1920)
    for y0, y1 in [(int(1150 * sy), int(1460 * sy)), (int(1590 * sy), int(1910 * sy))]:
        if agency == "ATGC":
            draw_battenberg(d, (int(280 * sx), y0, int(1760 * sx), y0 + int(65 * sy)), 16, 2, YELLOW_HV, GC_GREEN)
            d.rectangle([int(320 * sx), y1 - int(60 * sy), int(1740 * sx), y1], fill=GC_GREEN)
        elif agency == "GC":
            d.rectangle([int(280 * sx), y0, int(1760 * sx), y0 + int(50 * sy)], fill=GC_GREEN)
            d.rectangle([int(320 * sx), y0 + int(60 * sy), int(1740 * sx), y1 - int(20 * sy)], fill=GC_GREEN)
        else:
            d.rectangle([int(280 * sx), y0, int(1760 * sx), y0 + int(50 * sy)], fill=NAVY)
            d.rectangle([int(320 * sx), y1 - int(70 * sy), int(1740 * sx), y1 - int(35 * sy)], fill=RED_ES)
            d.rectangle([int(320 * sx), y1 - int(35 * sy), int(1740 * sx), y1], fill=YELLOW_MAD)
        fg = WHITE if agency == "GC" else txt
        draw_centered_text(d, 980 * sx, y0 + 140 * sy, title, load_font(int(96 * sy)), fill=fg)
        draw_centered_text(d, 980 * sx, y0 + 235 * sy, sub, load_font(int(56 * sy)), fill=YELLOW_MAD if agency == "GC" else accent)
        _paste_rgba(base, crest, (int(1420 * sx), y0 + int(75 * sy), int(1640 * sx), y0 + int(285 * sy)))
        draw_spain_flag(base, (int(340 * sx), y0 + int(125 * sy), int(500 * sx), y0 + int(230 * sy)))

    # Roof unit ID top-right (x=1790..1990, y=380..540)
    draw_centered_text(d, 1890 * sx, 460 * sy, unit, load_font(int(92 * sy)), fill=txt)
    # Plates center (x=890..1240, y=790..870)
    pl_im = draw_es_plate(plate, int(170 * sx), int(48 * sy))
    _paste_rgba(base, pl_im, (int(895 * sx), int(805 * sy), int(1065 * sx), int(853 * sy)))
    _paste_rgba(base, pl_im, (int(1090 * sx), int(805 * sy), int(1260 * sx), int(853 * sy)))
    return base


def build_leon_livery(agency: str, unit: str, plate: str, out_size=(2048, 2048)) -> Image.Image:
    """Repaint SEAT León Cupra (gc_leon/car_sign_1) cleanly for CNP, PMM, or ATGC."""
    orig = Image.open(UV_INSPECT / "gc_leon/car_sign_1.dds").convert("RGBA").resize(out_size, Image.Resampling.LANCZOS)
    w, h = out_size
    sx, sy = w / 4096.0, h / 4096.0
    arr = np.asarray(orig).copy()

    # In gc_leon/car_sign_1: mint green (99, 190, 132) is background, dark green (0..40) is hood/trunk/door strips
    dark = (arr[..., 0] < 45) & (arr[..., 1] < 60) & (arr[..., 2] < 45)
    mint = (arr[..., 1] > 160) & (arr[..., 0] < 130)
    if agency == "PMM":
        arr[dark] = [16, 78, 174, 255]
        arr[mint] = [244, 246, 250, 255]
        base = Image.fromarray(arr, "RGBA")
        crest = draw_pmm_crest(256)
        panel_fill, title, sub = WHITE, "POLICÍA MUNICIPAL", "MADRID · 092"
        fg = BLUE_MAD
    elif agency == "ATGC":
        arr[dark] = [0, 86, 46, 255]
        arr[mint] = [226, 244, 24, 255]
        base = Image.fromarray(arr, "RGBA")
        crest = draw_gc_crest(256, "TRÁFICO")
        panel_fill, title, sub = YELLOW_HV, "GUARDIA CIVIL", "TRÁFICO · 062"
        fg = GC_DARK
    else:  # CNP
        arr[dark] = [12, 26, 58, 255]
        arr[mint] = [244, 246, 250, 255]
        base = Image.fromarray(arr, "RGBA")
        crest = draw_cnp_crest(256)
        panel_fill, title, sub = NAVY, "POLICÍA", "NACIONAL · 091"
        fg = WHITE

    d = ImageDraw.Draw(base)
    # Clean donor (062 / GUARDIA CIVIL strips) completely around León UV zones
    d.rectangle([int(700 * sx), int(1780 * sy), int(3600 * sx), int(3980 * sy)], fill=WHITE if agency != "ATGC" else YELLOW_HV)
    for yb0, yb1 in [(int(2060 * sy), int(2720 * sy)), (int(2980 * sy), int(3640 * sy))]:
        d.rectangle([int(920 * sx), yb0, int(2980 * sx), yb1], fill=WHITE if agency != "ATGC" else YELLOW_HV)
        if agency == "PMM":
            draw_battenberg(d, (int(920 * sx), yb0, int(2980 * sx), yb0 + int(115 * sy)), 16, 2, BLUE_MAD, YELLOW_MAD)
        elif agency == "ATGC":
            draw_battenberg(d, (int(920 * sx), yb0, int(2980 * sx), yb0 + int(115 * sy)), 16, 2, YELLOW_HV, GC_GREEN)
            d.rectangle([int(920 * sx), yb1 - int(115 * sy), int(2980 * sx), yb1], fill=GC_GREEN)
        else:
            d.rectangle([int(920 * sx), yb0, int(2980 * sx), yb0 + int(125 * sy)], fill=NAVY)
            d.rectangle([int(920 * sx), yb1 - int(115 * sy), int(2980 * sx), yb1 - int(58 * sy)], fill=RED_ES)
            d.rectangle([int(920 * sx), yb1 - int(58 * sy), int(2980 * sx), yb1], fill=YELLOW_MAD)
        draw_centered_text(d, 1780 * sx, yb0 + 275 * sy, title, load_font(int(145 * sy)), fill=NAVY if agency == "CNP" else fg)
        draw_centered_text(d, 1780 * sx, yb0 + 440 * sy, sub, load_font(int(88 * sy)), fill=(28, 34, 48, 255))
        _paste_rgba(base, crest, (int(2380 * sx), yb0 + int(145 * sy), int(2760 * sx), yb0 + int(525 * sy)))
        draw_spain_flag(base, (int(960 * sx), yb0 + int(220 * sy), int(1260 * sx), yb0 + int(420 * sy)))

    # Clear top 062 / Guardia Civil hood/trunk text & paste authentic crest
    d.rectangle([int(240 * sx), int(80 * sy), int(1520 * sx), int(480 * sy)], fill=BLUE_MAD if agency == "PMM" else (GC_GREEN if agency == "ATGC" else NAVY))
    d.rectangle([int(2150 * sx), int(100 * sy), int(3200 * sx), int(750 * sy)], fill=BLUE_MAD if agency == "PMM" else (GC_GREEN if agency == "ATGC" else NAVY))
    _paste_rgba(base, crest, (int(780 * sx), int(130 * sy), int(1040 * sx), int(390 * sy)))
    _paste_rgba(base, crest, (int(2520 * sx), int(280 * sy), int(2840 * sx), int(600 * sy)))
    draw_centered_text(d, 1980 * sx, 1620 * sy, unit, load_font(int(190 * sy)), fill=BLUE_MAD if agency == "PMM" else (GC_DARK if agency == "ATGC" else NAVY))
    return base


def build_pathfinder_pmm(plate: str, out_size=(2048, 2048)) -> Image.Image:
    """Repaint Nissan Pathfinder UV (gc_pathf/guardiacivil_sign_1) into Policía Municipal de Madrid 092."""
    orig = Image.open(UV_INSPECT / "gc_pathf/guardiacivil_sign_1.dds").convert("RGBA").resize(out_size, Image.Resampling.LANCZOS)
    w, h = out_size
    sx, sy = w / 2048.0, h / 2048.0
    arr = np.asarray(orig).copy()
    # Replace emerald green panels with Madrid royal blue / white
    green = (arr[..., 1] > arr[..., 0] + 15) & (arr[..., 1] > arr[..., 2])
    arr[green] = [16, 78, 174, 255]
    base = Image.fromarray(arr, "RGBA")
    d = ImageDraw.Draw(base)
    crest = draw_pmm_crest(256)

    for y0, y1 in [(int(1140 * sy), int(1410 * sy)), (int(1640 * sy), int(1910 * sy))]:
        d.rectangle([int(320 * sx), y0, int(1540 * sx), y1], fill=WHITE)
        draw_battenberg(d, (int(320 * sx), y0, int(1540 * sx), y0 + int(60 * sy)), 16, 2, BLUE_MAD, YELLOW_MAD)
        draw_centered_text(d, 860 * sx, y0 + 135 * sy, "POLICÍA MUNICIPAL", load_font(int(76 * sy)), fill=BLUE_MAD)
        draw_centered_text(d, 860 * sx, y0 + 215 * sy, "MADRID · 092", load_font(int(52 * sy)), fill=(28, 34, 48, 255))
        _paste_rgba(base, crest, (int(1260 * sx), y0 + int(68 * sy), int(1480 * sx), y0 + int(288 * sy)))
        draw_spain_flag(base, (int(340 * sx), y0 + int(105 * sy), int(480 * sx), y0 + int(200 * sy)))

    d.rectangle([int(620 * sx), int(320 * sy), int(1120 * sx), int(480 * sy)], fill=BLUE_MAD)
    draw_centered_text(d, 870 * sx, 400 * sy, "POLICÍA MUNICIPAL · 092", load_font(int(48 * sy)), fill=WHITE)
    _paste_rgba(base, crest, (int(1160 * sx), int(250 * sy), int(1310 * sx), int(400 * sy)))
    d.rectangle([int(1160 * sx), int(830 * sy), int(1620 * sx), int(940 * sy)], fill=BLUE_MAD)
    draw_centered_text(d, 1390 * sx, 885 * sy, "MADRID · 092", load_font(int(48 * sy)), fill=WHITE)
    return base


def write_install_xml(pkg_dir: Path, name: str, script_name: str, has_stream: bool, has_data: bool) -> None:
    parts = [
        "<EasyInstall>",
        f"  <Name>{name}</Name>",
        "  <Author>EcoSystem ES</Author>",
        "  <Version>6.0</Version>",
        "  <Metadata />",
        "  <Resources>",
        f'    <Resource name="{name}" scriptName="{script_name}">',
    ]
    if has_stream:
        parts.append("      <StreamingFiles>stream</StreamingFiles>")
    if has_data:
        parts.append("      <DataFiles>data</DataFiles>")
    parts += [
        "    </Resource>",
        "  </Resources>",
        "</EasyInstall>",
    ]
    (pkg_dir / "install.xml").write_text("\n".join(parts) + "\n", encoding="utf-8")


ATTRIBUTE_META_KEYS = frozenset({"diffuseTint"})

# Diccionario interior compartido que referencia cada addon segun su .yft donante.
MODEL_TXD_PARENT = {
    "cnpleon": "vehicles_poltax_interior",
    "cnpmondeo": "vehicles_poltax_interior",
    "cnpjumpyuip": "vehicles_poltax_interior",
    "pmmc4": "vehicles_poltax_interior",
    "pmmaltea": "vehicles_poltax_interior",
    "pmmjumpy": "vehicles_poltax_interior",
    "pmmpathf": "vehicles_cav_interior",
    "gcaltea": "vehicles_poltax_interior",
    "gcjumpy": "vehicles_poltax_interior",
    "gcmondeo": "vehicles_poltax_interior",
    "atgcleon": "vehicles_poltax_interior",
    "atgcmond": "vehicles_poltax_interior",
    "atgcjumpy": "vehicles_poltax_interior",
    "gcheli": "vehicles_flyer_interior",
}
# Cadena padre->hijo de diccionarios compartidos (igual que el vehicles.meta vanilla).
TXD_PARENT_CHAIN = {
    "vehicles_poltax_interior": "vehshare",
    "vehicles_cav_interior": "vehshare",
    "vehicles_flyer_interior": "vehshare",
    "vehicles_van_interior": "vehshare_truck",
    "vehicles_chopperbk_interior": "vehshare",
    "vehshare_truck": "vehshare",
}
# audioNameHash explicito: vacio obliga al juego a buscar un banco con el nombre del addon (sonido mudo).
ADDON_MODELS_AUDIO = {
    "cnpleon": "POLICE",
    "cnpmondeo": "POLICE2",
    "cnpjumpyuip": "POLICET",
    "pmmc4": "POLICE",
    "pmmaltea": "POLICE",
    "pmmjumpy": "POLICET",
    "pmmpathf": "PRANGER",
    "gcaltea": "POLICE",
    "gcjumpy": "POLICET",
    "gcmondeo": "POLICE2",
    "atgcleon": "POLICE",
    "atgcmond": "POLICE2",
    "atgcjumpy": "POLICET",
    "gcheli": "POLMAV",
}
FLEET_LIGHTING_TXD = {
    "police": "vehicles_poltax_interior",
    "police2": "vehicles_poltax_interior",
    "police3": "vehicles_poltax_interior",
    "police4": "vehicles_poltax_interior",
    "sheriff": "vehicles_poltax_interior",
    "c4stella": "vehicles_poltax_interior",
    "policeb": "vehicles_chopperbk_interior",
    "fbi2": "vehicles_cav_interior",
}


def set_cloned_meta_field(el: ET.Element, key: str, value: str) -> None:
    """Asigna un campo de vehicles.meta segun su tipo XML real en GTA V (texto o atributo value)."""
    if key in ATTRIBUTE_META_KEYS or (el.get("value") is not None and not (el.text or "").strip()):
        el.set("value", value)
        el.text = None
    else:
        el.text = value


def clone_vehicles_meta_item(base_meta: Path, donor_model: str, new_model: str, overrides: dict[str, str]) -> ET.Element:
    merged = dict(overrides)
    if new_model.lower() in ADDON_MODELS_AUDIO and not merged.get("audioNameHash"):
        merged["audioNameHash"] = ADDON_MODELS_AUDIO[new_model.lower()]
    root = ET.parse(base_meta).getroot()
    for it in root.findall(".//InitDatas/Item"):
        if (it.findtext("modelName") or "").strip().lower() == donor_model.lower():
            cloned = ET.fromstring(ET.tostring(it, encoding="unicode"))
            fields = [("modelName", new_model), ("txdName", new_model), ("gameName", new_model.upper())] + list(merged.items())
            for k, v in fields:
                el = cloned.find(k)
                if el is None:
                    el = ET.SubElement(cloned, k)
                set_cloned_meta_field(el, k, v)
            return cloned
    raise KeyError(f"Donor {donor_model} not found in {base_meta}")


def meta_txd_relationships(items: list[ET.Element]) -> list[tuple[str, str]]:
    """Pares (hijo, padre) de txdRelationships para modelos addon y sus cadenas de diccionarios."""
    result: list[tuple[str, str]] = []
    seen = set()

    def add(child: str, parent: str) -> None:
        key = (child.lower(), parent.lower())
        if key not in seen:
            seen.add(key)
            result.append((child, parent))

    parents: list[str] = []
    for item in items:
        model = (item.findtext("modelName") or "").strip().lower()
        parent = MODEL_TXD_PARENT.get(model)
        if parent:
            add(model, parent)
            if parent not in parents:
                parents.append(parent)
    for parent in parents:
        chain = TXD_PARENT_CHAIN.get(parent)
        node = parent
        while chain:
            add(node, chain)
            node, chain = chain, TXD_PARENT_CHAIN.get(chain)
    return result


def write_txd_relationships(root: ET.Element, relations: list[tuple[str, str]]) -> int:
    rels = root.find("txdRelationships")
    if rels is None:
        rels = ET.SubElement(root, "txdRelationships")
    for child in list(rels):
        rels.remove(child)
    for child, parent in relations:
        item = ET.SubElement(rels, "Item")
        ET.SubElement(item, "parent").text = parent
        ET.SubElement(item, "child").text = child
    return len(relations)


def make_meta_file(items: list[ET.Element], out_path: Path, txd_relationships: list[tuple[str, str]] | None = None) -> None:
    root = ET.Element("CVehicleModelInfo__InitDataList")
    ET.SubElement(root, "residentTxd").text = "vehshare"
    ET.SubElement(root, "residentAnims")
    init = ET.SubElement(root, "InitDatas")
    for it in items:
        init.append(it)
    relations = list(txd_relationships) if txd_relationships is not None else meta_txd_relationships(items)
    ET.SubElement(root, "txdRelationships")
    write_txd_relationships(root, relations)
    tree = ET.ElementTree(root)
    ET.indent(tree, space="  ")
    out_path.parent.mkdir(parents=True, exist_ok=True)
    tree.write(out_path, encoding="utf-8", xml_declaration=True)


def stage_fleet_lighting_meta() -> None:
    """Stagea ES_Fleet_Lighting/data/vehicles.meta restaurando txdRelationships (interiores + RealisticCarDamage)."""
    src = GTA / "lml/ES_Fleet_Lighting/data/vehicles.meta"
    if not src.is_file():
        print("ES_Fleet_Lighting/data/vehicles.meta no encontrado; se omite staging.")
        return
    root = ET.parse(src).getroot()
    items = root.findall("./InitDatas/Item")
    models = {(it.findtext("modelName") or "").strip().lower() for it in items}
    relations: list[tuple[str, str]] = []
    seen = set()

    def add(child: str, parent: str) -> None:
        key = (child.lower(), parent.lower())
        if key not in seen:
            seen.add(key)
            relations.append((child, parent))

    parents: list[str] = []
    for model, parent in FLEET_LIGHTING_TXD.items():
        if model not in models:
            continue
        add(model, parent)
        if parent not in parents:
            parents.append(parent)
    for parent in parents:
        chain = TXD_PARENT_CHAIN.get(parent)
        node = parent
        while chain:
            add(node, chain)
            node, chain = chain, TXD_PARENT_CHAIN.get(chain)
    write_txd_relationships(root, relations)
    for it in items:
        tint = it.find("diffuseTint")
        if tint is not None and tint.get("value") is not None:
            tint.text = None
    out = STAGING_LML / "ES_Fleet_Lighting/data/vehicles.meta"
    out.parent.mkdir(parents=True, exist_ok=True)
    tree = ET.ElementTree(root)
    ET.indent(tree, space="  ")
    tree.write(out, encoding="utf-8", xml_declaration=True)
    install = GTA / "lml/ES_Fleet_Lighting/install.xml"
    if install.is_file():
        shutil.copy2(install, STAGING_LML / "ES_Fleet_Lighting/install.xml")
    print(f"FLEET LIGHTING META STAGED OK: {len(relations)} txdRelationships")


def selftest() -> int:
    import tempfile

    donor_xml = """<?xml version="1.0" encoding="utf-8"?>
<CVehicleModelInfo__InitDataList>
  <residentTxd>vehshare</residentTxd>
  <InitDatas>
    <Item>
      <modelName>police4</modelName>
      <txdName>police4</txdName>
      <handlingId>POLICE</handlingId>
      <gameName>POLICE4</gameName>
      <audioNameHash />
      <diffuseTint value="0xAA0A0A0A" />
      <flags>FLAG_HAS_LIVERY</flags>
    </Item>
    <Item>
      <modelName>police2</modelName>
      <txdName>police2</txdName>
      <handlingId>POLICE2</handlingId>
      <gameName>POLICE2</gameName>
      <audioNameHash />
      <diffuseTint value="0x00FFFFFF" />
      <flags>FLAG_LAW_ENFORCEMENT</flags>
    </Item>
    <Item>
      <modelName>police3</modelName>
      <txdName>police3</txdName>
      <handlingId>POLICE3</handlingId>
      <gameName>POLICE</gameName>
      <audioNameHash />
      <diffuseTint value="0x00FFFFFF" />
      <flags>FLAG_LAW_ENFORCEMENT</flags>
    </Item>
  </InitDatas>
  <txdRelationships />
</CVehicleModelInfo__InitDataList>
"""
    with tempfile.TemporaryDirectory() as tmp:
        td = Path(tmp)
        base = td / "vehicles.meta"
        base.write_text(donor_xml, encoding="utf-8")
        altea = clone_vehicles_meta_item(base, "police4", "pmmaltea", {"diffuseTint": "0x00FFFFFF", "audioNameHash": "POLICE", "flags": "FLAG_LAW_ENFORCEMENT"})
        tint = altea.find("diffuseTint")
        assert tint is not None and tint.get("value") == "0x00FFFFFF" and not (tint.text or "").strip(), "diffuseTint debe ir en value y sin texto"
        assert altea.findtext("audioNameHash") == "POLICE"
        assert altea.findtext("flags") == "FLAG_LAW_ENFORCEMENT"
        mondeo = clone_vehicles_meta_item(base, "police2", "cnpmondeo", {"diffuseTint": "0x00FFFFFF"})
        assert mondeo.findtext("audioNameHash") == "POLICE2", "audioNameHash por defecto del addon"
        jumpy = clone_vehicles_meta_item(base, "police3", "pmmjumpy", {})
        assert jumpy.findtext("audioNameHash") == "POLICET"
        assert jumpy.find("diffuseTint").get("value") == "0x00FFFFFF"
        out = td / "out.meta"
        make_meta_file([altea, mondeo, jumpy], out)
        parsed = ET.parse(out).getroot()
        rels = {(i.findtext("child"), i.findtext("parent")) for i in parsed.findall("./txdRelationships/Item")}
        for pair in (("pmmaltea", "vehicles_poltax_interior"), ("cnpmondeo", "vehicles_poltax_interior"),
                     ("pmmjumpy", "vehicles_poltax_interior"), ("vehicles_poltax_interior", "vehshare")):
            assert pair in rels, pair
        text = out.read_text(encoding="utf-8")
        assert '<diffuseTint value="0x00FFFFFF">' not in text, "diffuseTint no debe conservar texto interior"
        fleet = ET.fromstring("<CVehicleModelInfo__InitDataList><residentTxd>vehshare</residentTxd><InitDatas><Item><modelName>police</modelName></Item><Item><modelName>c4stella</modelName></Item><Item><modelName>policeb</modelName></Item><Item><modelName>fbi2</modelName></Item></InitDatas></CVehicleModelInfo__InitDataList>")
        write_txd_relationships(fleet, [("c4stella", "vehicles_poltax_interior"), ("policeb", "vehicles_chopperbk_interior"), ("fbi2", "vehicles_cav_interior")])
        assert len(fleet.findall("./txdRelationships/Item")) == 3
    for model, audio in ADDON_MODELS_AUDIO.items():
        assert audio and audio.isupper(), (model, audio)
    print("SELFTEST OK: diffuseTint(value sin texto), audioNameHash explicito y txdRelationships validos")
    return 0


def make_carvariations_file(entries: list[tuple[str, list[int], int, int, int]], out_path: Path) -> None:
    """entries: [(modelName, [col0,col1,col2,col3], lightSettings, sirenSettings, numLiveries)]"""
    root = ET.Element("CVehicleModelInfoVariation")
    vd = ET.SubElement(root, "variationData")
    for model, cols, light_s, siren_s, n_liv in entries:
        it = ET.SubElement(vd, "Item")
        ET.SubElement(it, "modelName").text = model
        c_node = ET.SubElement(it, "colors")
        c_item = ET.SubElement(c_node, "Item")
        ind = ET.SubElement(c_item, "indices", {"content": "char_array"})
        ind.text = "\n          " + "\n          ".join(str(x) for x in cols) + "\n        "
        liv = ET.SubElement(c_item, "liveries")
        for idx in range(max(1, n_liv)):
            ET.SubElement(liv, "Item", {"value": "true" if idx == 0 else "false"})
        ET.SubElement(it, "kits")
        ET.SubElement(it, "windowsWithExposedEdges")
        pp = ET.SubElement(it, "plateProbabilities")
        ET.SubElement(pp, "Probabilities")
        ET.SubElement(it, "lightSettings", {"value": str(light_s)})
        ET.SubElement(it, "sirenSettings", {"value": str(siren_s)})
    tree = ET.ElementTree(root)
    ET.indent(tree, space="  ")
    out_path.parent.mkdir(parents=True, exist_ok=True)
    tree.write(out_path, encoding="utf-8", xml_declaration=True)


def clone_ytd_with_textures(src_ytd: Path, dst_ytd: Path, tex_map: dict[str, tuple[Image.Image, str]], tmp_dir: Path) -> None:
    shutil.copy2(src_ytd, dst_ytd)
    dds_dir = tmp_dir / dst_ytd.stem
    if dds_dir.exists():
        shutil.rmtree(dds_dir)
    dds_dir.mkdir(parents=True, exist_ok=True)
    for name, (im, fmt) in tex_map.items():
        save_dds(im, dds_dir / f"{name}.dds", fmt=fmt, mipmaps=True)
    run_ytd_import(dst_ytd, dds_dir)


def main() -> int:
    for d in (STAGING_LML, STAGING_ELS):
        d.mkdir(parents=True, exist_ok=True)
    tmp_dds = ROOT / ".local/tmp_fleet_dds"
    if tmp_dds.exists():
        shutil.rmtree(tmp_dds)
    tmp_dds.mkdir(parents=True, exist_ok=True)

    vanilla_vm = BASE_EXTRACT / "vanilla_meta/vehicles.meta"
    stella_vm = GTA / "lml/ES_CNP_C4_Stella"
    # Note: vanilla_vm has police, police2, police3, police4, sheriff, taxi, sheriff2, pranger, policet, firetruk, towtruck2!
    # Also mpapt_meta/vehicles.meta has supervolito!
    mpapt_vm = BASE_EXTRACT / "mpapt_meta/vehicles.meta"

    cnp_dir = GTA / "lml"
    els_src = ROOT / "config/els_es"
    previews: list[tuple[str, Image.Image]] = []

    # ------------------------------------------------------------------
    # 1. ES_Taxi_Madrid
    # ------------------------------------------------------------------
    pkg_taxi = STAGING_LML / "ES_Taxi_Madrid"
    if pkg_taxi.exists():
        shutil.rmtree(pkg_taxi)
    (pkg_taxi / "stream").mkdir(parents=True)
    (pkg_taxi / "data").mkdir(parents=True)
    shutil.copy2(BASE_EXTRACT / "taxi/taxi.yft", pkg_taxi / "stream/taxi.yft")
    shutil.copy2(BASE_EXTRACT / "taxi/taxi_hi.yft", pkg_taxi / "stream/taxi_hi.yft")

    t_det2 = Image.new("RGBA", (512, 512), (244, 246, 250, 255))
    dd = ImageDraw.Draw(t_det2)
    dd.rectangle([0, 0, 512, 220], fill=(24, 32, 48, 255))
    draw_centered_text(dd, 256, 70, "TAXI DE MADRID", load_font(48), fill=WHITE)
    draw_centered_text(dd, 256, 130, "TELE-TAXI · 915 478 200", load_font(28), fill=YELLOW_MAD)
    draw_centered_text(dd, 315, 285, "AYUNTAMIENTO DE MADRID", load_font(22), fill=(24, 28, 36, 255))
    draw_centered_text(dd, 315, 330, "TRANSPORTE PÚBLICO OFICIAL", load_font(18), fill=RED_ES)
    _paste_rgba(t_det2, draw_madrid_taxi_crest(128), (32, 360, 148, 476))
    # Roof TAXI / LIBRE light box at bottom-right (matching vanilla UV x=215..445, y=420..505 in 512x512!)
    dd.rectangle([215, 420, 445, 505], fill=(250, 252, 255, 255), outline=(22, 24, 28, 255), width=4)
    dd.rectangle([215, 420, 275, 505], fill=(24, 152, 54, 255))
    draw_centered_text(dd, 245, 462, "LIBRE", load_font(18), fill=WHITE)
    draw_centered_text(dd, 360, 462, "TAXI", load_font(42), fill=(18, 24, 36, 255))

    t_ng = Image.open(UV_INSPECT / "taxi/taxi_ng_detail2.dds").convert("RGBA")
    nd = ImageDraw.Draw(t_ng)
    # Left half (x:0..310) holds fare table in vanilla 512x256
    nd.rectangle([8, 8, 305, 248], fill=(242, 244, 248, 255), outline=BLUE_MAD, width=3)
    nd.rectangle([8, 8, 305, 52], fill=BLUE_MAD)
    draw_centered_text(nd, 156, 30, "TARIFAS TAXI MADRID", load_font(22), fill=WHITE)
    for idx, line in enumerate(["Bajada de bandera .... 2,55 €", "Precio por km ........ 1,35 €", "Hora de servicio ..... 26,50 €", "Supl. Aeropuerto ..... 30,00 €", "IVA INCLUIDO · 915 478 200"]):
        draw_centered_text(nd, 156, 82 + idx * 32, line, load_font(16), fill=(20, 24, 30, 255))

    t_det3 = Image.new("RGBA", (256, 256), (242, 244, 248, 255))
    d3 = ImageDraw.Draw(t_det3)
    d3.rectangle([0, 0, 256, 52], fill=(20, 24, 32, 255))
    draw_centered_text(d3, 128, 26, "TARIFA OFICIAL (€)", load_font(22), fill=WHITE)
    for idx, line in enumerate(["B. Bandera: 2,55 €", "Km Urbana: 1,35 €", "Nocturna: 1,60 €", "Aeropuerto: 30,00 €"]):
        draw_centered_text(d3, 128, 92 + idx * 38, line, load_font(20), fill=(20, 24, 30, 255))

    t_signs2 = Image.new("RGBA", (512, 256), (245, 246, 250, 255))
    ds2 = ImageDraw.Draw(t_signs2)
    panels = [
        ((0, 0, 256, 128), BLUE_MAD, "METRO DE MADRID", "CONECTA TU CIUDAD"),
        ((256, 0, 512, 128), RED_ES, "MADRID ES CULTURA", "MUSEOS Y TEATROS"),
        ((0, 128, 256, 256), (18, 92, 54, 255), "TELE-TAXI MADRID", "PIDELO AL 915 478 200"),
        ((256, 128, 512, 256), (34, 42, 60, 255), "TURISMO EN ESPAÑA", "ARTE · HISTORIA · VIDA"),
    ]
    for (bx0, by0, bx1, by1), bgc, l1, l2 in panels:
        ds2.rectangle([bx0, by0, bx1, by1], fill=bgc, outline=WHITE, width=2)
        draw_centered_text(ds2, (bx0 + bx1) / 2, by0 + 44, l1, load_font(20), fill=WHITE)
        draw_centered_text(ds2, (bx0 + bx1) / 2, by0 + 82, l2, load_font(15), fill=YELLOW_MAD)

    taxi_tex = {"taxi_detail2": (t_det2, "DXT5"), "taxi_ng_detail2": (t_ng, "DXT1"), "taxi_detail3": (t_det3, "DXT5"), "taxi_signs_2": (t_signs2, "DXT1")}
    clone_ytd_with_textures(BASE_EXTRACT / "taxi/taxi.ytd", pkg_taxi / "stream/taxi.ytd", taxi_tex, tmp_dds)
    clone_ytd_with_textures(BASE_EXTRACT / "taxi/taxi+hi.ytd", pkg_taxi / "stream/taxi+hi.ytd", taxi_tex, tmp_dds)
    # Madrid White Taxi with Red badge trim (111 Ice White primary, 27 Red secondary)
    make_carvariations_file([("taxi", [111, 27, 0, 156], 0, 0, 0)], pkg_taxi / "data/carvariations.meta")
    write_install_xml(pkg_taxi, "ES_Taxi_Madrid", "es_taxi_madrid", True, True)
    previews.append(("taxi_detail2", t_det2))

    # ------------------------------------------------------------------
    # 2. ES_CNP_Flota_Addon (cnpleon, cnpmondeo, cnpjumpyuip, policet)
    # ------------------------------------------------------------------
    pkg_cnp = STAGING_LML / "ES_CNP_Flota_Addon"
    if pkg_cnp.exists():
        shutil.rmtree(pkg_cnp)
    (pkg_cnp / "stream").mkdir(parents=True)
    (pkg_cnp / "data").mkdir(parents=True)

    cnp_vm_items: list[ET.Element] = []
    cnp_cv_items: list[tuple[str, list[int], int, int, int]] = []

    # cnpleon <- ES_GC_Leon/sheriff
    im_cnpleon = build_leon_livery("CNP", "Z-32", "CNP 3201 L")
    previews.append(("cnpleon", im_cnpleon))
    shutil.copy2(cnp_dir / "ES_GC_Leon/replace/sheriff.yft", pkg_cnp / "stream/cnpleon.yft")
    shutil.copy2(cnp_dir / "ES_GC_Leon/replace/sheriff_hi.yft", pkg_cnp / "stream/cnpleon_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_GC_Leon/replace/sheriff.ytd", pkg_cnp / "stream/cnpleon.ytd", {"car_sign_1": (im_cnpleon, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_GC_Leon/replace/sheriff+hi.ytd", pkg_cnp / "stream/cnpleon+hi.ytd", {"car_sign_1": (im_cnpleon, "DXT5")}, tmp_dds)
    cnp_vm_items.append(clone_vehicles_meta_item(vanilla_vm, "sheriff", "cnpleon", {"handlingId": "POLICE", "audioNameHash": "POLICE", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    cnp_cv_items.append(("cnpleon", [134, 141, 0, 156], 13, 13, 1))
    shutil.copy2(els_src / "sheriff.xml", STAGING_ELS / "CNPLEON.xml")

    # cnpmondeo <- ES_PM_Mondeo/police2
    im_cnpmon1 = build_mondeo_livery("CNP", "Z-41", "CNP 4109 Z")
    im_cnpmon2 = build_mondeo_livery("CNP", "Z-42", "CNP 4218 Z")
    previews.append(("cnpmondeo", im_cnpmon1))
    shutil.copy2(cnp_dir / "ES_PM_Mondeo/replace/police2.yft", pkg_cnp / "stream/cnpmondeo.yft")
    shutil.copy2(cnp_dir / "ES_PM_Mondeo/replace/police2_hi.yft", pkg_cnp / "stream/cnpmondeo_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_PM_Mondeo/replace/police2.ytd", pkg_cnp / "stream/cnpmondeo.ytd", {"fus_sign_1": (im_cnpmon1, "DXT5"), "fus_sign_2": (im_cnpmon2, "DXT5"), "fus_sign_3": (im_cnpmon1, "DXT5")}, tmp_dds)
    cnp_vm_items.append(clone_vehicles_meta_item(vanilla_vm, "police2", "cnpmondeo", {"audioNameHash": "POLICE2", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    cnp_cv_items.append(("cnpmondeo", [134, 141, 0, 156], 13, 13, 3))
    shutil.copy2(els_src / "POLICE2.xml", STAGING_ELS / "CNPMONDEO.xml")

    # cnpjumpyuip <- ES_CNP_Jumpy/police3
    im_uip = build_jumpy_livery("UIP", "UIP-07", "CNP 8204 UIP")
    previews.append(("cnpjumpyuip", im_uip))
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3.yft", pkg_cnp / "stream/cnpjumpyuip.yft")
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3_hi.yft", pkg_cnp / "stream/cnpjumpyuip_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3.ytd", pkg_cnp / "stream/cnpjumpyuip.ytd", {"rotulacion_sign_1": (im_uip, "DXT1"), "rotulacion_sign_2": (im_uip, "DXT1")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3+hi.ytd", pkg_cnp / "stream/cnpjumpyuip+hi.ytd", {"rotulacion_sign_1": (im_uip, "DXT1"), "rotulacion_sign_2": (im_uip, "DXT1")}, tmp_dds)
    cnp_vm_items.append(clone_vehicles_meta_item(vanilla_vm, "police3", "cnpjumpyuip", {"audioNameHash": "POLICET", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    cnp_cv_items.append(("cnpjumpyuip", [141, 141, 0, 156], 13, 13, 2))
    shutil.copy2(els_src / "POLICE3.xml", STAGING_ELS / "CNPJUMPYUIP.xml")

    # policet base replacement (CNP Conducciones)
    burrito_b = Image.new("RGBA", (256, 128), (0, 0, 0, 0))
    db = ImageDraw.Draw(burrito_b)
    db.rounded_rectangle([4, 14, 252, 114], radius=12, fill=NAVY, outline=YELLOW_MAD, width=3)
    draw_centered_text(db, 128, 48, "POLICÍA NACIONAL", load_font(22), fill=WHITE)
    draw_centered_text(db, 128, 86, "CONDUCCIONES · 091", load_font(16), fill=YELLOW_MAD)
    shutil.copy2(BASE_EXTRACT / "policet/policet.yft", pkg_cnp / "stream/policet.yft")
    shutil.copy2(BASE_EXTRACT / "policet/policet_hi.yft", pkg_cnp / "stream/policet_hi.yft")
    clone_ytd_with_textures(BASE_EXTRACT / "policet/policet.ytd", pkg_cnp / "stream/policet.ytd", {"burrito_badges": (burrito_b, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(BASE_EXTRACT / "policet/policet+hi.ytd", pkg_cnp / "stream/policet+hi.ytd", {"burrito_badges": (burrito_b, "DXT5")}, tmp_dds)
    cnp_cv_items.append(("policet", [141, 146, 0, 156], 13, 13, 0))

    make_meta_file(cnp_vm_items, pkg_cnp / "data/vehicles.meta")
    make_carvariations_file(cnp_cv_items, pkg_cnp / "data/carvariations.meta")
    write_install_xml(pkg_cnp, "ES_CNP_Flota_Addon", "es_cnp_flota_addon", True, True)

    # ------------------------------------------------------------------
    # 3. ES_PMM_Flota_Addon (pmmc4, pmmaltea, pmmjumpy, pmmpathf)
    # ------------------------------------------------------------------
    pkg_pmm = STAGING_LML / "ES_PMM_Flota_Addon"
    if pkg_pmm.exists():
        shutil.rmtree(pkg_pmm)
    (pkg_pmm / "stream").mkdir(parents=True)
    (pkg_pmm / "data").mkdir(parents=True)
    pmm_vm: list[ET.Element] = []
    pmm_cv: list[tuple[str, list[int], int, int, int]] = []

    im_pmmc4_1 = build_cnp_c4_or_pmm_c4("PMM", "PM-12", "PMM 0921 M")
    im_pmmc4_2 = build_cnp_c4_or_pmm_c4("PMM", "PM-14", "PMM 0922 M")
    previews.append(("pmmc4", im_pmmc4_1))
    shutil.copy2(cnp_dir / "ES_CNP_C4/replace/police.yft", pkg_pmm / "stream/pmmc4.yft")
    shutil.copy2(cnp_dir / "ES_CNP_C4/replace/police_hi.yft", pkg_pmm / "stream/pmmc4_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_C4/replace/police.ytd", pkg_pmm / "stream/pmmc4.ytd", {"rotulacion_sign_1": (im_pmmc4_1, "DXT5"), "rotulacion_sign_2": (im_pmmc4_2, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_C4/replace/police+hi.ytd", pkg_pmm / "stream/pmmc4+hi.ytd", {"rotulacion_sign_1": (im_pmmc4_1, "DXT5"), "rotulacion_sign_2": (im_pmmc4_2, "DXT5")}, tmp_dds)
    pmm_vm.append(clone_vehicles_meta_item(vanilla_vm, "police", "pmmc4", {"audioNameHash": "POLICE", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    pmm_cv.append(("pmmc4", [134, 64, 0, 156], 13, 13, 2))
    shutil.copy2(els_src / "POLICE.xml", STAGING_ELS / "PMMC4.xml")

    im_pmmalt = build_altea_livery("PMM", "PM-24", "PMM 0924 A")
    previews.append(("pmmaltea", im_pmmalt))
    shutil.copy2(cnp_dir / "ES_CNP_Altea/replace/police4.yft", pkg_pmm / "stream/pmmaltea.yft")
    shutil.copy2(cnp_dir / "ES_CNP_Altea/replace/police4_hi.yft", pkg_pmm / "stream/pmmaltea_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Altea/replace/police4.ytd", pkg_pmm / "stream/pmmaltea.ytd", {"rotulacion_sign_1": (im_pmmalt, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Altea/replace/police4+hi.ytd", pkg_pmm / "stream/pmmaltea+hi.ytd", {"rotulacion_sign_1": (im_pmmalt, "DXT5")}, tmp_dds)
    pmm_vm.append(clone_vehicles_meta_item(vanilla_vm, "police4", "pmmaltea", {"audioNameHash": "POLICE", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    pmm_cv.append(("pmmaltea", [134, 64, 0, 156], 13, 13, 1))
    shutil.copy2(els_src / "POLICE4.xml", STAGING_ELS / "PMMALTEA.xml")

    im_pmmjmp = build_jumpy_livery("PMM", "PM-60", "PMM 0926 J")
    previews.append(("pmmjumpy", im_pmmjmp))
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3.yft", pkg_pmm / "stream/pmmjumpy.yft")
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3_hi.yft", pkg_pmm / "stream/pmmjumpy_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3.ytd", pkg_pmm / "stream/pmmjumpy.ytd", {"rotulacion_sign_1": (im_pmmjmp, "DXT1"), "rotulacion_sign_2": (im_pmmjmp, "DXT1")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3+hi.ytd", pkg_pmm / "stream/pmmjumpy+hi.ytd", {"rotulacion_sign_1": (im_pmmjmp, "DXT1"), "rotulacion_sign_2": (im_pmmjmp, "DXT1")}, tmp_dds)
    pmm_vm.append(clone_vehicles_meta_item(vanilla_vm, "police3", "pmmjumpy", {"audioNameHash": "POLICET", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    pmm_cv.append(("pmmjumpy", [134, 64, 0, 156], 13, 13, 2))
    shutil.copy2(els_src / "POLICE3.xml", STAGING_ELS / "PMMJUMPY.xml")

    # pmmpathf <- ES_GC_Pathfinder/pathfigc
    pathf_ext = ROOT / ".local/pathf_donor"
    pathf_ext.mkdir(parents=True, exist_ok=True)
    subprocess.run([str(DOTNET), str(RPF_AUDIT), "rpf-get", str(cnp_dir / "ES_GC_Pathfinder/content/dlc.rpf"), "pathfigc", str(pathf_ext), "--gta", str(GTA)], check=True, capture_output=True)
    im_pmmpath = build_pathfinder_pmm("PMM 0928 P")
    previews.append(("pmmpathf", im_pmmpath))
    shutil.copy2(pathf_ext / "pathfigc.yft", pkg_pmm / "stream/pmmpathf.yft")
    shutil.copy2(pathf_ext / "pathfigc_hi.yft", pkg_pmm / "stream/pmmpathf_hi.yft")
    clone_ytd_with_textures(pathf_ext / "pathfigc.ytd", pkg_pmm / "stream/pmmpathf.ytd", {"guardiacivil_sign_1": (im_pmmpath, "DXT5")}, tmp_dds)
    pmm_vm.append(clone_vehicles_meta_item(vanilla_vm, "pranger", "pmmpathf", {"handlingId": "PRANGER", "audioNameHash": "PRANGER", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_IS_OFFROAD_VEHICLE FLAG_DONT_SPAWN_IN_CARGEN"}))
    pmm_cv.append(("pmmpathf", [134, 64, 0, 156], 13, 13, 1))
    shutil.copy2(els_src / "pathfigc.xml", STAGING_ELS / "PMMPATHF.xml")

    make_meta_file(pmm_vm, pkg_pmm / "data/vehicles.meta")
    make_carvariations_file(pmm_cv, pkg_pmm / "data/carvariations.meta")
    write_install_xml(pkg_pmm, "ES_PMM_Flota_Addon", "es_pmm_flota_addon", True, True)

    # ------------------------------------------------------------------
    # 4. ES_GC_Flota_Addon (gcaltea, gcjumpy, gcmondeo, sheriff2, pranger, gcheli, atgcleon, atgcmond, atgcjumpy)
    # ------------------------------------------------------------------
    pkg_gc = STAGING_LML / "ES_GC_Flota_Addon"
    if pkg_gc.exists():
        shutil.rmtree(pkg_gc)
    (pkg_gc / "stream").mkdir(parents=True)
    (pkg_gc / "data").mkdir(parents=True)
    gc_vm: list[ET.Element] = []
    gc_cv: list[tuple[str, list[int], int, int, int]] = []

    im_gcalt = build_altea_livery("GC", "GC-12", "PGC 3104 G")
    previews.append(("gcaltea", im_gcalt))
    shutil.copy2(cnp_dir / "ES_CNP_Altea/replace/police4.yft", pkg_gc / "stream/gcaltea.yft")
    shutil.copy2(cnp_dir / "ES_CNP_Altea/replace/police4_hi.yft", pkg_gc / "stream/gcaltea_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Altea/replace/police4.ytd", pkg_gc / "stream/gcaltea.ytd", {"rotulacion_sign_1": (im_gcalt, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Altea/replace/police4+hi.ytd", pkg_gc / "stream/gcaltea+hi.ytd", {"rotulacion_sign_1": (im_gcalt, "DXT5")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(vanilla_vm, "police4", "gcaltea", {"audioNameHash": "POLICE", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("gcaltea", [134, 53, 0, 156], 13, 13, 1))
    shutil.copy2(els_src / "POLICE4.xml", STAGING_ELS / "GCALTEA.xml")

    im_gcjmp = build_jumpy_livery("GC", "GC-40", "PGC 5502 U")
    previews.append(("gcjumpy", im_gcjmp))
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3.yft", pkg_gc / "stream/gcjumpy.yft")
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3_hi.yft", pkg_gc / "stream/gcjumpy_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3.ytd", pkg_gc / "stream/gcjumpy.ytd", {"rotulacion_sign_1": (im_gcjmp, "DXT1"), "rotulacion_sign_2": (im_gcjmp, "DXT1")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3+hi.ytd", pkg_gc / "stream/gcjumpy+hi.ytd", {"rotulacion_sign_1": (im_gcjmp, "DXT1"), "rotulacion_sign_2": (im_gcjmp, "DXT1")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(vanilla_vm, "police3", "gcjumpy", {"audioNameHash": "POLICET", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("gcjumpy", [53, 134, 0, 156], 13, 13, 2))
    shutil.copy2(els_src / "POLICE3.xml", STAGING_ELS / "GCJUMPY.xml")

    im_gcmon = build_mondeo_livery("GC", "GC-22", "PGC 2410 G")
    previews.append(("gcmondeo", im_gcmon))
    shutil.copy2(cnp_dir / "ES_PM_Mondeo/replace/police2.yft", pkg_gc / "stream/gcmondeo.yft")
    shutil.copy2(cnp_dir / "ES_PM_Mondeo/replace/police2_hi.yft", pkg_gc / "stream/gcmondeo_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_PM_Mondeo/replace/police2.ytd", pkg_gc / "stream/gcmondeo.ytd", {"fus_sign_1": (im_gcmon, "DXT5"), "fus_sign_2": (im_gcmon, "DXT5"), "fus_sign_3": (im_gcmon, "DXT5")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(vanilla_vm, "police2", "gcmondeo", {"audioNameHash": "POLICE2", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("gcmondeo", [134, 53, 0, 156], 13, 13, 3))
    shutil.copy2(els_src / "POLICE2.xml", STAGING_ELS / "GCMONDEO.xml")

    # ATGC Trio (High-vis yellow + GC green)
    im_atgc_l = build_leon_livery("ATGC", "905", "PGC 9051 T")
    previews.append(("atgcleon", im_atgc_l))
    shutil.copy2(cnp_dir / "ES_GC_Leon/replace/sheriff.yft", pkg_gc / "stream/atgcleon.yft")
    shutil.copy2(cnp_dir / "ES_GC_Leon/replace/sheriff_hi.yft", pkg_gc / "stream/atgcleon_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_GC_Leon/replace/sheriff.ytd", pkg_gc / "stream/atgcleon.ytd", {"car_sign_1": (im_atgc_l, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_GC_Leon/replace/sheriff+hi.ytd", pkg_gc / "stream/atgcleon+hi.ytd", {"car_sign_1": (im_atgc_l, "DXT5")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(vanilla_vm, "sheriff", "atgcleon", {"handlingId": "POLICE", "audioNameHash": "POLICE", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("atgcleon", [88, 53, 0, 156], 13, 13, 1))
    shutil.copy2(els_src / "sheriff.xml", STAGING_ELS / "ATGCLEON.xml")

    im_atgc_m = build_mondeo_livery("ATGC", "AT-12", "PGC 9054 T")
    previews.append(("atgcmond", im_atgc_m))
    shutil.copy2(cnp_dir / "ES_PM_Mondeo/replace/police2.yft", pkg_gc / "stream/atgcmond.yft")
    shutil.copy2(cnp_dir / "ES_PM_Mondeo/replace/police2_hi.yft", pkg_gc / "stream/atgcmond_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_PM_Mondeo/replace/police2.ytd", pkg_gc / "stream/atgcmond.ytd", {"fus_sign_1": (im_atgc_m, "DXT5"), "fus_sign_2": (im_atgc_m, "DXT5"), "fus_sign_3": (im_atgc_m, "DXT5")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(vanilla_vm, "police2", "atgcmond", {"audioNameHash": "POLICE2", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("atgcmond", [88, 53, 0, 156], 13, 13, 3))
    shutil.copy2(els_src / "POLICE2.xml", STAGING_ELS / "ATGCMOND.xml")

    im_atgc_j = build_jumpy_livery("ATGC", "AT-90", "PGC 9058 F")
    previews.append(("atgcjumpy", im_atgc_j))
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3.yft", pkg_gc / "stream/atgcjumpy.yft")
    shutil.copy2(cnp_dir / "ES_CNP_Jumpy/replace/police3_hi.yft", pkg_gc / "stream/atgcjumpy_hi.yft")
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3.ytd", pkg_gc / "stream/atgcjumpy.ytd", {"rotulacion_sign_1": (im_atgc_j, "DXT1"), "rotulacion_sign_2": (im_atgc_j, "DXT1")}, tmp_dds)
    clone_ytd_with_textures(cnp_dir / "ES_CNP_Jumpy/replace/police3+hi.ytd", pkg_gc / "stream/atgcjumpy+hi.ytd", {"rotulacion_sign_1": (im_atgc_j, "DXT1"), "rotulacion_sign_2": (im_atgc_j, "DXT1")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(vanilla_vm, "police3", "atgcjumpy", {"audioNameHash": "POLICET", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_HAS_LIVERY FLAG_EXTRAS_REQUIRE FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("atgcjumpy", [88, 53, 0, 156], 13, 13, 2))
    shutil.copy2(els_src / "POLICE3.xml", STAGING_ELS / "ATGCJUMPY.xml")

    # sheriff2 base replacement (Guardia Civil Rural 4x4)
    im_sh2 = Image.new("RGBA", (1024, 512), WHITE)
    dsh2 = ImageDraw.Draw(im_sh2)
    gc_crest = draw_gc_crest(256, "062")
    # Top white zone & bottom dark zone match sheriff2.dds UV exactly!
    dsh2.rectangle([0, 256, 1024, 512], fill=GC_DARK)
    dsh2.rectangle([280, 175, 980, 240], fill=GC_GREEN)
    dsh2.rectangle([280, 245, 980, 260], fill=YELLOW_MAD)
    draw_centered_text(dsh2, 630, 82, "GUARDIA CIVIL", load_font(76), fill=GC_GREEN)
    draw_centered_text(dsh2, 630, 145, "SEGURIDAD CIUDADANA · 062", load_font(26), fill=(24, 30, 34, 255))
    _paste_rgba(im_sh2, gc_crest, (24, 18, 256, 250))
    draw_spain_flag(im_sh2, (280, 188, 360, 232))
    draw_centered_text(dsh2, 390, 365, "GUARDIA CIVIL", load_font(62), fill=WHITE)
    draw_centered_text(dsh2, 390, 425, "PUESTO RURAL · 062", load_font(28), fill=YELLOW_MAD)
    _paste_rgba(im_sh2, gc_crest, (710, 285, 895, 470))
    draw_centered_text(dsh2, 955, 385, "0\n6\n2", load_font(40), fill=YELLOW_MAD)
    previews.append(("sheriff2", im_sh2))
    sh2_badges = Image.new("RGBA", (256, 128), (0, 0, 0, 0))
    draw_centered_text(ImageDraw.Draw(sh2_badges), 128, 64, "GUARDIA CIVIL 4x4", load_font(22), fill=WHITE)
    shutil.copy2(BASE_EXTRACT / "sheriff2/sheriff2.yft", pkg_gc / "stream/sheriff2.yft")
    shutil.copy2(BASE_EXTRACT / "sheriff2/sheriff2_hi.yft", pkg_gc / "stream/sheriff2_hi.yft")
    clone_ytd_with_textures(BASE_EXTRACT / "sheriff2/sheriff2.ytd", pkg_gc / "stream/sheriff2.ytd", {"sheriff2": (im_sh2, "DXT1"), "granger_badges": (sh2_badges, "DXT5")}, tmp_dds)
    gc_cv.append(("sheriff2", [134, 53, 0, 156], 13, 13, 4))

    # pranger base replacement (Guardia Civil SEPRONA 4x4)
    im_pr = Image.new("RGBA", (1024, 512), WHITE)
    dpr = ImageDraw.Draw(im_pr)
    dpr.rectangle([0, 300, 1024, 375], fill=GC_GREEN)
    dpr.rectangle([0, 375, 1024, 392], fill=YELLOW_MAD)
    draw_centered_text(dpr, 380, 110, "GUARDIA CIVIL · SEPRONA", load_font(54), fill=GC_GREEN)
    draw_centered_text(dpr, 260, 185, "PROTECCIÓN NATURALEZA · 062", load_font(26), fill=(26, 36, 30, 255))
    _paste_rgba(im_pr, gc_crest, (480, 235, 720, 475))
    draw_centered_text(dpr, 895, 340, "SEPRONA\n062", load_font(42), fill=WHITE)
    previews.append(("pranger", im_pr))
    shutil.copy2(BASE_EXTRACT / "pranger/pranger.yft", pkg_gc / "stream/pranger.yft")
    shutil.copy2(BASE_EXTRACT / "pranger/pranger_hi.yft", pkg_gc / "stream/pranger_hi.yft")
    clone_ytd_with_textures(BASE_EXTRACT / "pranger/pranger.ytd", pkg_gc / "stream/pranger.ytd", {"pranger_livery": (im_pr, "DXT1"), "granger_badges": (sh2_badges, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(BASE_EXTRACT / "pranger/pranger+hi.ytd", pkg_gc / "stream/pranger+hi.ytd", {"pranger_livery": (im_pr, "DXT1"), "granger_badges": (sh2_badges, "DXT5")}, tmp_dds)
    gc_cv.append(("pranger", [134, 53, 0, 156], 13, 13, 1))

    # gcheli <- supervolito + 75b8e1 GC EC-145 textures (paint out upside-down GENDARMERIE!)
    im_1351 = Image.open(UV_INSPECT / "gc_heli/ec1351.dds").convert("RGBA")
    d1351 = ImageDraw.Draw(im_1351)
    # Upper panel is rotated 180 deg in SuperVolito UV; lower panel is mirrored horizontally!
    d1351.rectangle([180, 320, 880, 560], fill=GC_GREEN)
    d1351.rectangle([180, 620, 880, 860], fill=GC_GREEN)
    top_lbl = Image.new("RGBA", (620, 140), GC_GREEN)
    draw_centered_text(ImageDraw.Draw(top_lbl), 270, 70, "GUARDIA CIVIL · 062", load_font(38), fill=WHITE)
    draw_spain_flag(top_lbl, (510, 35, 610, 105))
    im_1351.alpha_composite(top_lbl.rotate(180), (220, 370))
    bot_lbl = Image.new("RGBA", (620, 140), GC_GREEN)
    draw_centered_text(ImageDraw.Draw(bot_lbl), 340, 70, "SERVICIO AÉREO · 062", load_font(36), fill=WHITE)
    draw_spain_flag(bot_lbl, (15, 35, 115, 105))
    im_1351.alpha_composite(bot_lbl.transpose(Image.Transpose.FLIP_LEFT_RIGHT), (220, 670))
    previews.append(("gcheli_1351", im_1351))
    shutil.copy2(BASE_EXTRACT / "supervolito/supervolito.yft", pkg_gc / "stream/gcheli.yft")
    shutil.copy2(BASE_EXTRACT / "supervolito/supervolito_hi.yft", pkg_gc / "stream/gcheli_hi.yft")
    clone_ytd_with_textures(ROOT / ".local/spanish_downloads/75b8e1/supervolito.ytd", pkg_gc / "stream/gcheli.ytd", {"ec1351": (im_1351, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(ROOT / ".local/spanish_downloads/75b8e1/supervolito+hi.ytd", pkg_gc / "stream/gcheli+hi.ytd", {"ec1351": (im_1351, "DXT5")}, tmp_dds)
    gc_vm.append(clone_vehicles_meta_item(mpapt_vm, "supervolito", "gcheli", {"audioNameHash": "POLMAV", "diffuseTint": "0x00FFFFFF", "flags": "FLAG_LAW_ENFORCEMENT FLAG_EMERGENCY_SERVICE FLAG_NO_BOOT FLAG_DRIVER_NO_DRIVE_BY FLAG_NO_RESPRAY FLAG_DONT_SPAWN_IN_CARGEN"}))
    gc_cv.append(("gcheli", [53, 134, 0, 156], 1, 0, 1))

    make_meta_file(gc_vm, pkg_gc / "data/vehicles.meta")
    make_carvariations_file(gc_cv, pkg_gc / "data/carvariations.meta")
    write_install_xml(pkg_gc, "ES_GC_Flota_Addon", "es_gc_flota_addon", True, True)

    # ES_Fleet_Lighting: mismo meta (RealisticCarDamage + c4stella) con txdRelationships restaurados.
    stage_fleet_lighting_meta()

    # ------------------------------------------------------------------
    # 5. ES_Bomberos_Mapfre_Addon (firetruk, towtruck2)
    # ------------------------------------------------------------------
    pkg_bm = STAGING_LML / "ES_Bomberos_Mapfre_Addon"
    if pkg_bm.exists():
        shutil.rmtree(pkg_bm)
    (pkg_bm / "stream").mkdir(parents=True)
    (pkg_bm / "data").mkdir(parents=True)

    im_ft = Image.new("RGBA", (1024, 512), (186, 18, 24, 255))
    dft = ImageDraw.Draw(im_ft)
    _paste_rgba(im_ft, draw_bomberos_crest(256), (48, 36, 236, 224))
    draw_centered_text(dft, 520, 72, "BOMBEROS · EMERGENCIAS 112", load_font(48), fill=WHITE)
    draw_centered_text(dft, 520, 135, "CUERPO DE BOMBEROS DE ESPAÑA", load_font(28), fill=YELLOW_MAD)
    draw_centered_text(dft, 520, 215, "BOMBA URBANA PESADA · 112", load_font(34), fill=WHITE)
    draw_centered_text(dft, 520, 295, "RESCATE Y EXTINCIÓN", load_font(36), fill=YELLOW_MAD)
    draw_battenberg(dft, (28, 355, 420, 440), 10, 2, RED_ES, YELLOW_HV)
    draw_centered_text(dft, 720, 395, "112", load_font(120), fill=WHITE)
    previews.append(("firetruk", im_ft))
    ft_badges = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    draw_centered_text(ImageDraw.Draw(ft_badges), 128, 128, "BOMBEROS 112", load_font(30), fill=YELLOW_MAD)

    shutil.copy2(BASE_EXTRACT / "firetruk/firetruk.yft", pkg_bm / "stream/firetruk.yft")
    shutil.copy2(BASE_EXTRACT / "firetruk/firetruk_hi.yft", pkg_bm / "stream/firetruk_hi.yft")
    clone_ytd_with_textures(BASE_EXTRACT / "firetruk/firetruk.ytd", pkg_bm / "stream/firetruk.ytd", {"firetruck_liveries": (im_ft, "DXT1"), "firetruck_badges": (ft_badges, "DXT5")}, tmp_dds)
    clone_ytd_with_textures(BASE_EXTRACT / "firetruk/firetruk+hi.ytd", pkg_bm / "stream/firetruk+hi.ytd", {"firetruck_liveries": (im_ft, "DXT1"), "firetruck_badges": (ft_badges, "DXT5")}, tmp_dds)

    shutil.copy2(BASE_EXTRACT / "towtruck/towtruck2.yft", pkg_bm / "stream/towtruck2.yft")
    shutil.copy2(BASE_EXTRACT / "towtruck/towtruck2_hi.yft", pkg_bm / "stream/towtruck2_hi.yft")
    shutil.copy2(BASE_EXTRACT / "towtruck/towtruck2.ytd", pkg_bm / "stream/towtruck2.ytd")
    make_carvariations_file([("firetruk", [27, 27, 0, 156], 13, 13, 1), ("towtruck2", [27, 88, 0, 156], 1, 0, 0)], pkg_bm / "data/carvariations.meta")
    write_install_xml(pkg_bm, "ES_Bomberos_Mapfre_Addon", "es_bomberos_mapfre_addon", True, True)

    # Preview contact sheets for all generated liveries
    for i in range(0, len(previews), 6):
        ch = previews[i : i + 6]
        canvas = Image.new("RGB", (1600, 1100), (26, 30, 36))
        dc = ImageDraw.Draw(canvas)
        for j, (lbl, img) in enumerate(ch):
            th = img.copy()
            th.thumbnail((510, 490))
            bg = Image.new("RGB", th.size, (45, 50, 58))
            bg.paste(th, mask=th.split()[3] if th.mode == "RGBA" else None)
            x0, y0 = 20 + (j % 3) * 530, 20 + (j // 3) * 540
            canvas.paste(bg, (x0, y0 + 28))
            dc.text((x0, y0 + 4), lbl, fill=(245, 240, 180))
        sp = ROOT / f".local/uv_png/_sheet_gen_fleet_{i//6 + 1}.png"
        canvas.save(sp)
        print("PREVIEW_SHEET:", sp)

    if tmp_dds.exists():
        shutil.rmtree(tmp_dds)
    print("FLEET STAGED OK: pkgs=5, els=", len(list(STAGING_ELS.glob("*.xml"))))
    return 0


if __name__ == "__main__":
    if "--selftest" in sys.argv[1:]:
        raise SystemExit(selftest())
    raise SystemExit(main())
