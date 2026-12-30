"""Build Spanish ped uniforms (ES_Peds_Espana) and EUP Spanish badges/jackets/vests/caps (ES_EUP_Espana_Pack)."""
from __future__ import annotations

import shutil
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT / "build") not in sys.path:
    sys.path.insert(0, str(ROOT / "build"))

from dds_codec import save_dds  # noqa: E402
from eup_presets import DEFAULT_INI as EUP_PRESETS_INI, generate as generate_eup_presets, validate as validate_eup_presets  # noqa: E402
from es_gfx import (  # noqa: E402
    draw_battenberg,
    draw_centered_text,
    draw_cnp_crest,
    draw_gc_crest,
    draw_pmm_crest,
    draw_spain_flag,
    load_font,
)

GTA = Path(r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
DOTNET = ROOT / ".local/codewalker_audit/dotnet/dotnet.exe"
RPF_AUDIT = ROOT / "build/rpf_audit/bin/Release/net10.0/rpf_audit.dll"
STAGING_LML = ROOT / ".local/staging_lml"
STAGING_EUP = ROOT / ".local/staging_eup"
BASE_PEDS = ROOT / ".local/base_extract/peds"
UV_INSPECT = ROOT / ".local/uv_inspect"

NAVY = (14, 26, 56, 255)
NAVY_MAD = (16, 44, 108, 255)
COBALT = (20, 74, 174, 255)
GC_GREEN = (24, 72, 44, 255)
GC_DARK = (14, 46, 28, 255)
YELLOW_HV = (224, 242, 24, 255)
YELLOW_GOLD = (240, 198, 36, 255)
RED_ES = (186, 20, 28, 255)
WHITE = (246, 248, 252, 255)


def run_tool(*args: str) -> None:
    cmd = [str(DOTNET), str(RPF_AUDIT), *args, "--gta", str(GTA)]
    r = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if r.returncode != 0:
        raise RuntimeError(f"rpf_audit failed {' '.join(args)}:\n{r.stdout}\n{r.stderr}")


def _paste(dst: Image.Image, src: Image.Image, box: tuple[int, int, int, int]) -> None:
    x0, y0, x1, y1 = box
    w, h = max(4, x1 - x0), max(4, y1 - y0)
    dst.alpha_composite(src.resize((w, h), Image.Resampling.LANCZOS), (x0, y0))


def _recolor_fabric(im: Image.Image, target_rgb: tuple[int, int, int], protect_skin: bool = True, skin_box=(250, 0, 512, 160)) -> Image.Image:
    """Shift cloth shading luminance cleanly toward target Spanish uniform color while keeping folds/creases."""
    arr = np.asarray(im.convert("RGBA")).astype(np.float32)
    h, w, _ = arr.shape
    lum = (arr[..., 0] * 0.299 + arr[..., 1] * 0.587 + arr[..., 2] * 0.114) / 255.0
    # Normalize fold modulation around 1.0
    mean_l = max(0.15, float(np.median(lum)))
    mod = np.clip(lum / mean_l, 0.35, 1.45)

    mask = np.ones((h, w), dtype=bool)
    if protect_skin:
        sx0 = int(skin_box[0] * w / 512.0)
        sy0 = int(skin_box[1] * h / 512.0)
        sx1 = int(skin_box[2] * w / 512.0)
        sy1 = int(skin_box[3] * h / 512.0)
        mask[sy0:sy1, sx0:sx1] = False
        # Also protect obvious flesh tones
        flesh = (arr[..., 0] > 145) & (arr[..., 0] > arr[..., 1] + 20) & (arr[..., 1] > arr[..., 2] + 15)
        mask &= ~flesh

    out = arr.copy()
    for c in range(3):
        out[mask, c] = np.clip(target_rgb[c] * mod[mask], 0, 255)
    return Image.fromarray(out.astype(np.uint8), "RGBA")


def import_ytd(ytd_path: Path, tex_map: dict[str, tuple[Image.Image, str]], tmp_dir: Path) -> None:
    dds_dir = tmp_dir / ytd_path.stem
    if dds_dir.exists():
        shutil.rmtree(dds_dir)
    dds_dir.mkdir(parents=True, exist_ok=True)
    for k, (im, fmt) in tex_map.items():
        save_dds(im, dds_dir / f"{k}.dds", fmt=fmt, mipmaps=True)
    run_tool("ytd-import", str(ytd_path), str(dds_dir))


def import_ydr(ydr_path: Path, tex_map: dict[str, tuple[Image.Image, str]], tmp_dir: Path) -> None:
    dds_dir = tmp_dir / ydr_path.stem
    if dds_dir.exists():
        shutil.rmtree(dds_dir)
    dds_dir.mkdir(parents=True, exist_ok=True)
    for k, (im, fmt) in tex_map.items():
        save_dds(im, dds_dir / f"{k}.dds", fmt=fmt, mipmaps=True)
    run_tool("ydr-import", str(ydr_path), str(dds_dir))


def build_badge_tex(corps: str, size=(1024, 512)) -> Image.Image:
    """Create Spanish badge texture aligned onto EUP prop_*_badge UV (left half leather holder, right half metal crest)."""
    base = Image.open(UV_INSPECT / "badge_lspd/prop_lspd_badge.dds").convert("RGBA").resize(size, Image.Resampling.LANCZOS)
    w, h = size
    d = ImageDraw.Draw(base)
    # Paint dark brushed metal/leather circle over right badge UV island (x: 535..975, y: 20..490)
    d.ellipse([int(w * 0.54), int(h * 0.05), int(w * 0.96), int(h * 0.95)], fill=(28, 32, 40, 255), outline=(218, 178, 44, 255), width=6)
    if corps == "CNP":
        crest = draw_cnp_crest(420)
    elif corps == "GC":
        crest = draw_gc_crest(420, "062")
    else:
        crest = draw_pmm_crest(420)
    _paste(base, crest, (int(w * 0.56), int(h * 0.08), int(w * 0.94), int(h * 0.92)))
    return base


def build_eup_jacket_tex(src_dds: Path, corps: str) -> Image.Image:
    """Re-skin EUP patrol windbreaker/jacket (mp_m_heist3/jbib_011, vinewood/jbib_017, f_vinewood/015, gunrunning/003)."""
    orig = Image.open(src_dds).convert("RGBA")
    w, h = orig.size
    sx, sy = w / 1024.0, h / 1024.0
    if corps == "GC":
        im = _recolor_fabric(orig, (18, 62, 36), protect_skin=False)
        crest = draw_gc_crest(256, "062")
        back_txt, front_txt, accent = "GUARDIA CIVIL", "GUARDIA CIVIL · 062", YELLOW_GOLD
    elif corps == "ATGC":
        im = _recolor_fabric(orig, (195, 212, 22), protect_skin=False)
        crest = draw_gc_crest(256, "TRÁFICO")
        back_txt, front_txt, accent = "TRÁFICO · 062", "GUARDIA CIVIL", GC_DARK
    elif corps == "PMM":
        im = _recolor_fabric(orig, (16, 48, 114), protect_skin=False)
        crest = draw_pmm_crest(256)
        back_txt, front_txt, accent = "POLICÍA MUNICIPAL", "MADRID · 092", YELLOW_MAD if "YELLOW_MAD" in globals() else YELLOW_GOLD
    else:  # CNP
        im = _recolor_fabric(orig, (14, 28, 62), protect_skin=False)
        crest = draw_cnp_crest(256)
        back_txt, front_txt, accent = "POLICÍA", "POLICÍA NACIONAL", WHITE

    d = ImageDraw.Draw(im)
    # In heist3/011 & vinewood/017/015 UV: back POLICE is around (40..360, 480..620), chest patch (450..620, 560..660), sleeve badges top (30..250, 20..220)
    # In gunrunning/003 UV: patch atlas is on right half (x: 512..1024)! Handle both cleanly by filename/aspect!
    if "jbib_diff_003" in src_dds.stem or (orig.getpixel((int(w * 0.75), int(h * 0.25)))[:2] == (12, 12)):
        # Atlas patch layout on right half
        d.rectangle([int(w * 0.54), int(h * 0.04), int(w * 0.96), int(h * 0.30)], fill=(18, 22, 30, 255), outline=accent, width=3)
        draw_centered_text(d, w * 0.75, h * 0.17, back_txt, load_font(int(48 * sy)), fill=WHITE if corps != "ATGC" else GC_DARK)
        d.rectangle([int(w * 0.60), int(h * 0.35), int(w * 0.90), int(h * 0.52)], fill=(18, 22, 30, 255))
        draw_centered_text(d, w * 0.75, h * 0.435, front_txt, load_font(int(24 * sy)), fill=accent)
        _paste(im, crest, (int(w * 0.56), int(h * 0.58), int(w * 0.72), int(h * 0.78)))
        _paste(im, crest, (int(w * 0.78), int(h * 0.58), int(w * 0.94), int(h * 0.78)))
    else:
        # Full wrap jacket UV (heist3 011, vinewood 017, f_vinewood 015)
        col_fill = (12, 26, 56, 255) if corps == "CNP" else (GC_GREEN if corps == "GC" else (YELLOW_HV if corps == "ATGC" else NAVY_MAD))
        d.rectangle([int(w * 0.04), int(h * 0.46), int(w * 0.40), int(h * 0.69)], fill=col_fill)
        draw_centered_text(d, w * 0.215, h * 0.56, back_txt, load_font(int(40 * sy)), fill=WHITE if corps != "ATGC" else GC_DARK)
        d.rectangle([int(w * 0.41), int(h * 0.52), int(w * 0.64), int(h * 0.68)], fill=col_fill)
        draw_centered_text(d, w * 0.525, h * 0.60, front_txt, load_font(int(20 * sy)), fill=WHITE if corps != "ATGC" else GC_DARK)
        _paste(im, crest, (int(w * 0.05), int(h * 0.04), int(w * 0.16), int(h * 0.15)))
        _paste(im, crest, (int(w * 0.31), int(h * 0.04), int(w * 0.42), int(h * 0.15)))
        _paste(im, crest, (int(w * 0.87), int(h * 0.52), int(w * 0.96), int(h * 0.64)))
    return im


def build_eup_polo_tex(src_dds: Path, corps: str) -> Image.Image:
    """Convert vinewood FIB polo (jbib_diff_021 / 022) to CNP / GC / PMM / SAMUR / PJ."""
    orig = Image.open(src_dds).convert("RGBA")
    w, h = orig.size
    sx, sy = w / 1024.0, h / 1024.0
    cfg = {
        "CNP": ((14, 28, 62), "POLICÍA", "CNP 091", WHITE, draw_cnp_crest(160)),
        "GC": ((20, 74, 44), "GUARDIA CIVIL", "062", YELLOW_GOLD, draw_gc_crest(160, "062")),
        "PMM": ((18, 64, 152), "POLICÍA", "MADRID 092", YELLOW_GOLD, draw_pmm_crest(160)),
        "SAMUR": ((210, 120, 18), "SAMUR", "112 PC", WHITE, draw_pmm_crest(160)),
    }[corps]
    col, big, small, fg, crest = cfg
    im = _recolor_fabric(orig, col, protect_skin=False)
    d = ImageDraw.Draw(im)
    # Paint over yellow FIB chest & back
    d.rectangle([int(w * 0.25), int(h * 0.50), int(w * 0.48), int(h * 0.68)], fill=col)
    d.rectangle([int(w * 0.52), int(h * 0.45), int(w * 0.94), int(h * 0.72)], fill=col)
    draw_centered_text(d, w * 0.73, h * 0.55, big, load_font(int(58 * sy)), fill=fg)
    draw_centered_text(d, w * 0.73, h * 0.64, small, load_font(int(36 * sy)), fill=YELLOW_GOLD if corps != "SAMUR" else WHITE)
    _paste(im, crest, (int(w * 0.34), int(h * 0.52), int(w * 0.44), int(h * 0.62)))
    draw_spain_flag(im, (int(w * 0.35), int(h * 0.63), int(w * 0.43), int(h * 0.68)))
    return im


def build_eup_vest_tex(src_dds: Path, corps: str) -> Image.Image:
    """Replace 'POLICE / POLICE' on january2016 tactical plate carrier (task_diff_010)."""
    orig = Image.open(src_dds).convert("RGBA")
    w, h = orig.size
    sy = h / 512.0
    if corps == "GC":
        base_col, fg, label1, label2 = (22, 64, 38), YELLOW_GOLD, "GUARDIA CIVIL", "USECIC · 062"
    elif corps == "PMM":
        base_col, fg, label1, label2 = (16, 48, 114), YELLOW_GOLD, "POLICÍA LOCAL", "MADRID · 092"
    elif corps == "GEO":
        base_col, fg, label1, label2 = (20, 22, 26), WHITE, "G.E.O.", "POLICÍA · 091"
    else:
        base_col, fg, label1, label2 = (14, 24, 52), WHITE, "POLICÍA", "U.I.P. · 091"
    im = _recolor_fabric(orig, base_col, protect_skin=False)
    d = ImageDraw.Draw(im)
    # Right half in task_diff_010 holds upper/lower 'POLICE' patches
    d.rectangle([int(w * 0.51), int(h * 0.04), int(w * 0.99), int(h * 0.96)], fill=(18, 22, 30, 255))
    draw_centered_text(d, w * 0.75, h * 0.25, label1, load_font(int(58 * sy)), fill=fg)
    draw_centered_text(d, w * 0.75, h * 0.74, label2, load_font(int(48 * sy)), fill=fg)
    return im


def build_eup_cap_tex(src_dds: Path, corps: str) -> Image.Image:
    orig = Image.open(src_dds).convert("RGBA")
    w, h = orig.size
    sy = h / 1024.0
    if corps == "GC":
        col, txt, fg = (20, 62, 36), "GUARDIA CIVIL", YELLOW_GOLD
    elif corps == "PMM":
        col, txt, fg = (16, 48, 114), "POLICÍA LOCAL", WHITE
    else:
        col, txt, fg = (14, 24, 52), "POLICÍA", WHITE
    im = _recolor_fabric(orig, col, protect_skin=False)
    d = ImageDraw.Draw(im)
    # Clear 'POLICE' in lower-right panel (x: 520..980, y: 680..950)
    d.rectangle([int(w * 0.52), int(h * 0.65), int(w * 0.98), int(h * 0.96)], fill=(col[0], col[1], col[2], 255))
    draw_centered_text(d, w * 0.74, h * 0.84, txt, load_font(int(64 * sy)), fill=fg)
    return im


def build_belt_badge_tex(src_dds: Path, corps: str) -> Image.Image:
    im = Image.open(src_dds).convert("RGBA")
    w, h = im.size
    d = ImageDraw.Draw(im)
    if corps == "GC":
        crest = draw_gc_crest(int(h * 0.65), "062")
    elif corps == "PMM":
        crest = draw_pmm_crest(int(h * 0.65))
    else:
        crest = draw_cnp_crest(int(h * 0.65))
    # Clear old badge region (right half in task_diff_000 / top-right in 004)
    d.ellipse([int(w * 0.58), int(h * 0.14), int(w * 0.90), int(h * 0.86)], fill=(20, 22, 26, 255))
    _paste(im, crest, (int(w * 0.59), int(h * 0.16), int(w * 0.89), int(h * 0.84)))
    return im


def stage_peds(tmp_dir: Path, previews: list[tuple[str, Image.Image]]) -> None:
    pkg = STAGING_LML / "ES_Peds_Espana"
    if pkg.exists():
        shutil.rmtree(pkg)
    (pkg / "stream").mkdir(parents=True)

    # 1. s_m_y_hwaycop_01 -> Guardia Civil Tráfico (ATGC)
    for ext in ("ydd", "yft", "ymt", "ytd"):
        shutil.copy2(BASE_PEDS / f"s_m_y_hwaycop_01.{ext}", pkg / f"stream/s_m_y_hwaycop_01.{ext}")
    hway_u1 = Image.open(UV_INSPECT / "hway/uppr_diff_001_a_uni.dds").convert("RGBA")
    hway_u1 = _recolor_fabric(hway_u1, (34, 82, 50), protect_skin=False)
    dh1 = ImageDraw.Draw(hway_u1)
    # Paint over old 'Highway Patrol' pocket nametag & badge remnant
    dh1.rectangle([185, 206, 250, 236], fill=(24, 62, 36, 255))
    draw_centered_text(dh1, 217, 221, "GC TRÁFICO", load_font(10), fill=WHITE)
    # High-vis reflective fluorescent yellow panels without crossing tie placket (x ~ 352..386)
    dh1.rectangle([265, 165, 345, 198], fill=YELLOW_HV)
    dh1.rectangle([388, 165, 495, 198], fill=YELLOW_HV)
    dh1.rectangle([265, 435, 345, 472], fill=YELLOW_HV)
    dh1.rectangle([388, 435, 495, 472], fill=YELLOW_HV)
    dh1.rectangle([15, 435, 240, 472], fill=YELLOW_HV)
    dh1.rectangle([35, 225, 215, 265], fill=(24, 62, 36, 255))
    draw_centered_text(dh1, 125, 245, "GUARDIA CIVIL", load_font(18), fill=YELLOW_HV)
    draw_spain_flag(hway_u1, (22, 22, 92, 66))
    hway_u0 = _recolor_fabric(Image.open(UV_INSPECT / "hway/uppr_diff_000_a_bla.dds"), (34, 82, 50), protect_skin=True, skin_box=(250, 0, 512, 160))
    draw_spain_flag(hway_u0, (22, 22, 92, 66))
    hway_d0 = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    _paste(hway_d0, draw_gc_crest(220, "TRÁFICO"), (18, 18, 238, 238))
    hway_l0 = _recolor_fabric(Image.open(UV_INSPECT / "hway/lowr_diff_000_a_uni.dds"), (20, 54, 34), protect_skin=False)
    hway_l1 = _recolor_fabric(Image.open(UV_INSPECT / "hway/lowr_diff_001_a_uni.dds"), (20, 54, 34), protect_skin=False)
    import_ytd(pkg / "stream/s_m_y_hwaycop_01.ytd", {
        "uppr_diff_001_a_uni": (hway_u1, "DXT1"),
        "uppr_diff_000_a_bla": (hway_u0, "DXT1"),
        "uppr_diff_000_b_whi": (hway_u0, "DXT1"),
        "decl_diff_000_a_uni": (hway_d0, "DXT5"),
        "decl_diff_001_a_uni": (hway_d0, "DXT5"),
        "lowr_diff_000_a_uni": (hway_l0, "DXT1"),
        "lowr_diff_001_a_uni": (hway_l1, "DXT1"),
    }, tmp_dir)
    previews.append(("atgc_hwaycop", hway_u1))

    # 2. s_f_y_cop_01 -> Policía Nacional Mujer (CNP)
    for ext in ("ydd", "yft", "ymt", "ytd"):
        shutil.copy2(BASE_PEDS / f"s_f_y_cop_01.{ext}", pkg / f"stream/s_f_y_cop_01.{ext}")
    sf_u0 = _recolor_fabric(Image.open(UV_INSPECT / "sf_cop/uppr_diff_000_a_whi.dds"), (16, 30, 64), protect_skin=True, skin_box=(250, 0, 512, 160))
    ImageDraw.Draw(sf_u0).rectangle([0, 162, 48, 250], fill=(16, 30, 64, 255))  # clear old US sleeve patch
    ImageDraw.Draw(sf_u0).rectangle([322, 158, 455, 252], fill=(16, 30, 64, 255))  # cover US badge + nametag cleanly
    _paste(sf_u0, draw_cnp_crest(76), (344, 160, 420, 236))
    draw_centered_text(ImageDraw.Draw(sf_u0), 382, 260, "POLICÍA", load_font(15), fill=WHITE)
    draw_spain_flag(sf_u0, (12, 24, 72, 64))
    sf_u1 = _recolor_fabric(Image.open(UV_INSPECT / "sf_cop/uppr_diff_001_a_uni.dds"), (16, 30, 64), protect_skin=False)
    ImageDraw.Draw(sf_u1).rectangle([332, 34, 465, 162], fill=(16, 30, 64, 255))
    _paste(sf_u1, draw_cnp_crest(84), (350, 40, 434, 124))
    draw_centered_text(ImageDraw.Draw(sf_u1), 392, 146, "POLICÍA NACIONAL", load_font(15), fill=WHITE)
    sf_u0b = _recolor_fabric(Image.open(UV_INSPECT / "sf_cop/uppr_diff_000_b_bla.dds"), (16, 30, 64), protect_skin=True, skin_box=(250, 0, 512, 160))
    ImageDraw.Draw(sf_u0b).rectangle([0, 162, 48, 250], fill=(16, 30, 64, 255))
    ImageDraw.Draw(sf_u0b).rectangle([322, 158, 455, 252], fill=(16, 30, 64, 255))
    _paste(sf_u0b, draw_cnp_crest(76), (344, 160, 420, 236))
    import_ytd(pkg / "stream/s_f_y_cop_01.ytd", {
        "uppr_diff_000_a_whi": (sf_u0, "DXT1"),
        "uppr_diff_000_b_bla": (sf_u0b, "DXT1"),
        "uppr_diff_001_a_uni": (sf_u1, "DXT1"),
    }, tmp_dir)
    previews.append(("cnp_mujer", sf_u0))

    # 3. s_f_y_sheriff_01 -> Guardia Civil Mujer (062)
    for ext in ("ydd", "yft", "ymt", "ytd"):
        shutil.copy2(BASE_PEDS / f"s_f_y_sheriff_01.{ext}", pkg / f"stream/s_f_y_sheriff_01.{ext}")
    sgc_u0 = _recolor_fabric(Image.open(UV_INSPECT / "sf_sheriff/uppr_diff_000_a_uni.dds"), (36, 86, 52), protect_skin=True, skin_box=(250, 0, 512, 160))
    ImageDraw.Draw(sgc_u0).rectangle([262, 18, 348, 122], fill=(36, 86, 52, 255))  # clear old tan Sheriff patch
    _paste(sgc_u0, draw_gc_crest(76, "062"), (268, 26, 344, 102))
    ImageDraw.Draw(sgc_u0).rectangle([386, 164, 496, 258], fill=(36, 86, 52, 255))  # cover US sheriff star + nametag
    _paste(sgc_u0, draw_gc_crest(76, "062"), (400, 168, 476, 244))
    draw_spain_flag(sgc_u0, (55, 25, 115, 65))
    sgc_u1 = _recolor_fabric(Image.open(UV_INSPECT / "sf_sheriff/uppr_diff_001_a_uni.dds"), (36, 86, 52), protect_skin=False)
    ImageDraw.Draw(sgc_u1).rectangle([262, 18, 348, 122], fill=(36, 86, 52, 255))
    _paste(sgc_u1, draw_gc_crest(76, "062"), (268, 26, 344, 102))
    ImageDraw.Draw(sgc_u1).rectangle([386, 115, 496, 215], fill=(36, 86, 52, 255))
    _paste(sgc_u1, draw_gc_crest(76, "062"), (400, 120, 476, 196))
    draw_spain_flag(sgc_u1, (55, 25, 115, 65))
    sgc_l0 = _recolor_fabric(Image.open(UV_INSPECT / "sf_sheriff/lowr_diff_000_a_uni.dds"), (22, 54, 34), protect_skin=False)
    import_ytd(pkg / "stream/s_f_y_sheriff_01.ytd", {
        "uppr_diff_000_a_uni": (sgc_u0, "DXT1"),
        "uppr_diff_001_a_uni": (sgc_u1, "DXT1"),
        "lowr_diff_000_a_uni": (sgc_l0, "DXT1"),
    }, tmp_dir)
    previews.append(("gc_mujer", sgc_u0))

    # 4. s_m_y_ranger_01 & s_f_y_ranger_01 -> Policía Municipal de Madrid (PMM 092)
    for ext in ("ydd", "yft", "ymt", "ytd"):
        shutil.copy2(BASE_PEDS / f"s_m_y_ranger_01.{ext}", pkg / f"stream/s_m_y_ranger_01.{ext}")
    shutil.copy2(BASE_PEDS / "s_m_y_ranger_01_p.ydd", pkg / "stream/s_m_y_ranger_01_p.ydd")
    shutil.copy2(BASE_PEDS / "s_m_y_ranger_01_p.ytd", pkg / "stream/s_m_y_ranger_01_p.ytd")
    pm_u0 = _recolor_fabric(Image.open(UV_INSPECT / "sm_ranger/uppr_diff_000_a_uni.dds"), (18, 46, 108), protect_skin=False)
    pm_u1 = _recolor_fabric(Image.open(UV_INSPECT / "sm_ranger/uppr_diff_001_a_whi.dds"), (18, 46, 108), protect_skin=True, skin_box=(250, 0, 512, 160))
    ImageDraw.Draw(pm_u0).rectangle([338, 215, 434, 306], fill=(18, 46, 108, 255))  # cover Ranger star
    ImageDraw.Draw(pm_u0).rectangle([372, 306, 405, 372], fill=(18, 46, 108, 255))  # cover RANGER nametag
    _paste(pm_u0, draw_pmm_crest(82), (344, 218, 426, 300))
    draw_battenberg(ImageDraw.Draw(pm_u0), (260, 312, 505, 342), 10, 2, COBALT, YELLOW_GOLD)
    draw_spain_flag(pm_u0, (16, 20, 76, 56))
    ImageDraw.Draw(pm_u1).rectangle([145, 140, 236, 230], fill=(18, 46, 108, 255))
    draw_battenberg(ImageDraw.Draw(pm_u1), (260, 225, 505, 255), 10, 2, COBALT, YELLOW_GOLD)
    _paste(pm_u1, draw_pmm_crest(82), (150, 145, 232, 227))
    pm_l0 = _recolor_fabric(Image.open(UV_INSPECT / "sm_ranger/lowr_diff_000_a_uni.dds"), (14, 24, 52), protect_skin=False)
    pm_d0 = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    _paste(pm_d0, draw_pmm_crest(196), (30, 20, 226, 216))
    draw_centered_text(ImageDraw.Draw(pm_d0), 128, 234, "POLICÍA MUNICIPAL", load_font(20), fill=WHITE)
    import_ytd(pkg / "stream/s_m_y_ranger_01.ytd", {
        "uppr_diff_000_a_uni": (pm_u0, "DXT1"),
        "uppr_diff_001_a_whi": (pm_u1, "DXT1"),
        "lowr_diff_000_a_uni": (pm_l0, "DXT1"),
        "decl_diff_000_a_uni": (pm_d0, "DXT5"),
        "decl_diff_001_a_uni": (pm_d0, "DXT5"),
    }, tmp_dir)

    pm_cap0 = _recolor_fabric(Image.open(UV_INSPECT / "sm_ranger_p/p_head_diff_000_a.dds"), (18, 46, 108), protect_skin=False)
    pm_cap1 = _recolor_fabric(Image.open(UV_INSPECT / "sm_ranger_p/p_head_diff_001_a.dds"), (18, 46, 108), protect_skin=False)
    ImageDraw.Draw(pm_cap1).rectangle([30, 140, 230, 245], fill=(18, 46, 108, 255))
    _paste(pm_cap1, draw_pmm_crest(96), (80, 145, 176, 241))
    pm_cap1b = pm_cap1.copy()
    draw_centered_text(ImageDraw.Draw(pm_cap1b), 128, 195, "POLICÍA LOCAL", load_font(24), fill=YELLOW_GOLD)
    import_ytd(pkg / "stream/s_m_y_ranger_01_p.ytd", {
        "p_head_diff_000_a": (pm_cap0, "DXT1"),
        "p_head_diff_000_b": (pm_cap0, "DXT1"),
        "p_head_diff_001_a": (pm_cap1, "DXT1"),
        "p_head_diff_001_b": (pm_cap1b, "DXT1"),
    }, tmp_dir)
    previews.append(("pmm_hombre", pm_u0))

    # s_f_y_ranger_01 -> PMM Mujer
    for ext in ("ydd", "yft", "ymt", "ytd"):
        shutil.copy2(BASE_PEDS / f"s_f_y_ranger_01.{ext}", pkg / f"stream/s_f_y_ranger_01.{ext}")
    sfr_dir = ROOT / ".local/uv_inspect/sf_ranger"
    run_tool("ytd-export", str(pkg / "stream/s_f_y_ranger_01.ytd"), str(sfr_dir))
    sfr_tex: dict[str, tuple[Image.Image, str]] = {}
    for dds in sfr_dir.glob("*.dds"):
        n = dds.stem
        if n.startswith("uppr_diff_"):
            u = _recolor_fabric(Image.open(dds), (18, 46, 108), protect_skin=True, skin_box=(250, 0, 512, 160))
            _paste(u, draw_pmm_crest(88), (340, 160, 420, 240))
            sfr_tex[n] = (u, "DXT1")
        elif n.startswith("lowr_diff_"):
            sfr_tex[n] = (_recolor_fabric(Image.open(dds), (14, 24, 52), protect_skin=False), "DXT1")
        elif n.startswith("decl_diff_"):
            sfr_tex[n] = (pm_d0, "DXT5")
    import_ytd(pkg / "stream/s_f_y_ranger_01.ytd", sfr_tex, tmp_dir)

    xml_peds = """<EasyInstall>
  <Name>ES_Peds_Espana</Name>
  <Author>EcoSystem ES</Author>
  <Version>6.0</Version>
  <Metadata />
  <Resources>
    <Resource name="ES_Peds_Espana" scriptName="es_peds_espana">
      <StreamingFiles>stream</StreamingFiles>
    </Resource>
  </Resources>
</EasyInstall>
"""
    (pkg / "install.xml").write_text(xml_peds, encoding="utf-8")


def stage_eup_pack(tmp_dir: Path, previews: list[tuple[str, Image.Image]]) -> None:
    pkg = STAGING_LML / "ES_EUP_Espana_Pack"
    if pkg.exists():
        shutil.rmtree(pkg)
    (pkg / "stream/badges").mkdir(parents=True)
    peds_out = pkg / "stream/peds"
    props_out = pkg / "stream/props"

    # 1. Badges (.ydr + +hidr.ytd extracted from EUP Badges)
    badges_rpf = GTA / "lml/EUP Badges/content/eupbadges/dlc.rpf"
    badge_tmp = ROOT / ".local/badges_src"
    if badge_tmp.exists():
        shutil.rmtree(badge_tmp)
    run_tool("rpf-get", str(badges_rpf), "prop_", str(badge_tmp))
    badge_corps = {
        "prop_lspd_badge": "CNP",
        "prop_sasp_badge": "CNP",
        "prop_fibb_badge": "CNP",
        "prop_lssd_badge": "GC",
        "prop_sahp_badge": "GC",
        "prop_bcso_badge": "GC",
        "prop_dppd_badge": "PMM",
        "prop_rhpd_badge": "PMM",
    }
    for base_name, corps in badge_corps.items():
        b_tex = build_badge_tex(corps, (1024, 512))
        b_lod = build_badge_tex(corps, (512, 256))
        ytd_dst = pkg / f"stream/badges/{base_name}+hidr.ytd"
        ydr_dst = pkg / f"stream/badges/{base_name}.ydr"
        shutil.copy2(badge_tmp / f"{base_name}+hidr.ytd", ytd_dst)
        shutil.copy2(badge_tmp / f"{base_name}.ydr", ydr_dst)
        # Inspect internal texture name inside +hidr.ytd (note EUP Badges uses prop_lspd_badge across files!)
        res_hi = subprocess.run([str(DOTNET), str(RPF_AUDIT), "ytd-list", str(ytd_dst), "--gta", str(GTA)], capture_output=True, text=True)
        tex_hi = {ln.split("\t")[2]: (b_tex, "DXT1") for ln in res_hi.stdout.splitlines() if ln.startswith("TEX\t") and "_n" not in ln.split("\t")[2] and "_s" not in ln.split("\t")[2]}
        if tex_hi:
            import_ytd(ytd_dst, tex_hi, tmp_dir)
        res_dr = subprocess.run([str(DOTNET), str(RPF_AUDIT), "ydr-list", str(ydr_dst), "--gta", str(GTA)], capture_output=True, text=True)
        tex_dr = {ln.split("\t")[2]: (b_lod, "DXT1") for ln in res_dr.stdout.splitlines() if ln.startswith("TEX\t") and "_normal" not in ln.split("\t")[2] and "_spec" not in ln.split("\t")[2]}
        if tex_dr:
            import_ydr(ydr_dst, tex_dr, tmp_dir)
    previews.append(("badge_cnp", build_badge_tex("CNP", (1024, 512))))

    # 2. EUP Streamed Jackets, Polos, Plate Carriers & Caps
    eup_peds = GTA / "lml/EUP_L&O_Public/content/stream/peds"
    eup_props = GTA / "lml/EUP_L&O_Public/content/stream/props"

    def copy_mod_ytd(rel_dir: str, fname: str, dst_base: Path, fn, arg: str, fmt: str = "DXT1", inspect_dds: Path | None = None):
        src = (eup_peds if dst_base == peds_out else eup_props) / rel_dir / fname
        if not src.exists():
            return
        dst = dst_base / rel_dir / fname
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)
        if inspect_dds is None:
            exp_dir = tmp_dir / ("exp_" + dst.stem + "_" + rel_dir.replace("/", "_").replace("\\", "_"))
            run_tool("ytd-export", str(dst), str(exp_dir))
            dds_files = list(exp_dir.glob("*.dds"))
            if not dds_files:
                return
            src_img = dds_files[0]
        else:
            src_img = inspect_dds
        im = fn(src_img, arg)
        import_ytd(dst, {src_img.stem: (im, fmt)}, tmp_dir)
        return im

    corps_slots = [("a_uni", "CNP"), ("b_uni", "GC"), ("c_uni", "ATGC"), ("d_uni", "PMM")]
    for suffix, corps in corps_slots:
        im_j = copy_mod_ytd("mp_m_freemode_01_mp_m_heist3", f"jbib_diff_011_{suffix}.ytd", peds_out, build_eup_jacket_tex, corps)
        copy_mod_ytd("mp_m_freemode_01_mp_m_vinewood", f"jbib_diff_017_{suffix}.ytd", peds_out, build_eup_jacket_tex, corps)
        copy_mod_ytd("mp_f_freemode_01_mp_f_vinewood", f"jbib_diff_015_{suffix}.ytd", peds_out, build_eup_jacket_tex, corps)
        copy_mod_ytd("mp_m_freemode_01_mp_m_gunrunning_01", f"jbib_diff_003_{suffix}.ytd", peds_out, build_eup_jacket_tex, corps)
        if suffix == "a_uni" and im_j is not None:
            previews.append(("eup_jacket_cnp", im_j))
        elif suffix == "b_uni" and im_j is not None:
            previews.append(("eup_jacket_gc", im_j))

    for suffix, corps in [("a_uni", "CNP"), ("b_uni", "GC"), ("c_uni", "PMM"), ("d_uni", "SAMUR")]:
        im_p = copy_mod_ytd("mp_m_freemode_01_mp_m_vinewood", f"jbib_diff_021_{suffix}.ytd", peds_out, build_eup_polo_tex, corps)
        copy_mod_ytd("mp_m_freemode_01_mp_m_vinewood", f"jbib_diff_022_{suffix}.ytd", peds_out, build_eup_polo_tex, corps)
        if suffix == "a_uni" and im_p is not None:
            previews.append(("eup_polo_cnp", im_p))

    for suffix, corps in [("a_uni", "CNP"), ("b_uni", "GC"), ("c_uni", "PMM"), ("d_uni", "GEO")]:
        im_v = copy_mod_ytd("mp_m_freemode_01_mp_m_january2016", f"task_diff_010_{suffix}.ytd", peds_out, build_eup_vest_tex, corps)
        if suffix == "a_uni" and im_v is not None:
            previews.append(("eup_vest_cnp", im_v))

    for suffix, corps in [("a", "CNP"), ("b", "GC"), ("c", "PMM")]:
        for rel in ("mp_m_freemode_01_p_mp_m_vinewood", "mp_f_freemode_01_p_mp_f_vinewood"):
            copy_mod_ytd(rel, f"p_head_diff_000_{suffix}.ytd", props_out, build_eup_cap_tex, corps)
            copy_mod_ytd(rel, f"p_head_diff_001_{suffix}.ytd", props_out, build_eup_cap_tex, corps)

    for slot, corps in [("task_diff_000_a_uni.ytd", "CNP"), ("task_diff_001_a_uni.ytd", "GC"), ("task_diff_004_a_uni.ytd", "PMM")]:
        copy_mod_ytd("mp_m_freemode_01_mp_m_vinewood", slot, peds_out, build_belt_badge_tex, corps)

    xml_eup = """<EasyInstall>
  <Name>ES_EUP_Espana_Pack</Name>
  <Author>EcoSystem ES</Author>
  <Version>6.0</Version>
  <Metadata />
  <Resources>
    <Resource name="ES_EUP_Espana_Pack" scriptName="es_eup_espana_pack">
      <StreamingFiles subFolderGamePath="true">stream/peds</StreamingFiles>
      <StreamingFiles subFolderGamePath="true">stream/props</StreamingFiles>
      <StreamingFiles>stream/badges</StreamingFiles>
    </Resource>
  </Resources>
</EasyInstall>
"""
    (pkg / "install.xml").write_text(xml_eup, encoding="utf-8")


def stage_eup_presets() -> None:
    """Genera y valida Plugins/EUP/presetoutfits.ini (29 presets ESPANA, Parachute y claves int:int)."""
    src = GTA / "Plugins/EUP/presetoutfits.ini"
    if not src.is_file():
        src = EUP_PRESETS_INI
    if not src.is_file():
        print("EUP presetoutfits.ini no encontrado; se omite staging.")
        return
    text = src.read_bytes().decode("utf-8-sig", errors="replace")
    generated = generate_eup_presets(text)
    errors = validate_eup_presets(generated)
    if errors:
        raise RuntimeError("presetoutfits.ini generado invalido: " + "; ".join(errors[:6]))
    out = STAGING_EUP / "presetoutfits.ini"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(generated.encode("utf-8"))
    print("EUP PRESETS STAGED OK:", out)


def main() -> int:
    STAGING_LML.mkdir(parents=True, exist_ok=True)
    tmp_dir = ROOT / ".local/tmp_uniform_dds"
    if tmp_dir.exists():
        shutil.rmtree(tmp_dir)
    tmp_dir.mkdir(parents=True, exist_ok=True)
    previews: list[tuple[str, Image.Image]] = []

    stage_peds(tmp_dir, previews)
    stage_eup_pack(tmp_dir, previews)
    stage_eup_presets()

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
        sp = ROOT / f".local/uv_png/_sheet_gen_uniforms_{i//6 + 1}.png"
        canvas.save(sp)
        print("UNIFORM_SHEET:", sp)

    if tmp_dir.exists():
        shutil.rmtree(tmp_dir)
    print("UNIFORMS STAGED OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
