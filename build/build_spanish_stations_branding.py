"""Rebrand Mission Row, Paleto Bay, Del Perro MLOs and all base GTA police stations to 100% Spanish CNP/GC."""
from __future__ import annotations

import shutil
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT / "build") not in sys.path:
    sys.path.insert(0, str(ROOT / "build"))

from dds_codec import save_dds  # noqa: E402
from es_gfx import (  # noqa: E402
    draw_centered_text,
    draw_cnp_crest,
    draw_gc_crest,
    draw_spain_flag,
    load_font,
)

GTA = Path(r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
DOTNET = ROOT / ".local/codewalker_audit/dotnet/dotnet.exe"
RPF_AUDIT = ROOT / "build/rpf_audit/bin/Release/net10.0/rpf_audit.dll"
STAGING_LML = ROOT / ".local/staging_lml"
BASE_STATIONS = ROOT / ".local/base_extract/stations"
UV_INSPECT = ROOT / ".local/uv_inspect"

NAVY = (12, 26, 56, 255)
COBALT = (20, 72, 168, 255)
GC_GREEN = (0, 86, 46, 255)
GOLD = (224, 184, 48, 255)
WHITE = (246, 248, 252, 255)
RED_ES = (186, 20, 28, 255)
GREY_SIGN = (128, 132, 136, 255)


def run_tool(*args: str) -> None:
    cmd = [str(DOTNET), str(RPF_AUDIT), *args, "--gta", str(GTA)]
    r = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if r.returncode != 0:
        raise RuntimeError(f"rpf_audit failed {' '.join(args)}:\n{r.stdout}\n{r.stderr}")


def _paste(dst: Image.Image, src: Image.Image, box: tuple[int, int, int, int]) -> None:
    x0, y0, x1, y1 = box
    w, h = max(4, x1 - x0), max(4, y1 - y0)
    dst.alpha_composite(src.resize((w, h), Image.Resampling.LANCZOS), (x0, y0))


def _make_plaque_grid(rows_cols: list[list[str]], size=(512, 512), font_sz: int = 34) -> Image.Image:
    """Create crisp Spanish station room/door sign grid matching Mission Row 2x6 plaque UV."""
    im = Image.new("RGBA", size, GREY_SIGN)
    d = ImageDraw.Draw(im)
    w, h = size
    rows = len(rows_cols)
    cols = len(rows_cols[0])
    cw, ch = w / cols, h / rows
    for r_idx, row in enumerate(rows_cols):
        for c_idx, txt in enumerate(row):
            x0, y0 = int(c_idx * cw), int(r_idx * ch)
            x1, y1 = int((c_idx + 1) * cw), int((r_idx + 1) * ch)
            d.rectangle([x0, y0, x1 - 1, y1 - 1], fill=(134, 138, 142, 255), outline=(42, 46, 52, 255), width=2)
            # Small dark navy top border strip
            d.rectangle([x0 + 2, y0 + 2, x1 - 3, y0 + 8], fill=NAVY)
            draw_centered_text(d, (x0 + x1) / 2, (y0 + y1) / 2 + 2, txt, load_font(font_sz), fill=(18, 22, 28, 255))
    return im


def build_cnp_vertical_banner(size=(512, 1024)) -> Image.Image:
    im = Image.new("RGBA", size, (14, 30, 68, 255))
    d = ImageDraw.Draw(im)
    w, h = size
    _paste(im, draw_cnp_crest(int(w * 0.78)), (int(w * 0.11), int(h * 0.04), int(w * 0.89), int(h * 0.44)))
    d.rectangle([0, int(h * 0.46), w, int(h * 0.49)], fill=RED_ES)
    d.rectangle([0, int(h * 0.49), w, int(h * 0.51)], fill=GOLD)
    draw_centered_text(d, w * 0.5, h * 0.59, "POLICÍA", load_font(int(w * 0.21)), fill=WHITE)
    draw_centered_text(d, w * 0.5, h * 0.69, "NACIONAL", load_font(int(w * 0.16)), fill=GOLD)
    draw_centered_text(d, w * 0.5, h * 0.79, "«Servicio y Seguridad»", load_font(int(w * 0.085)), fill=WHITE)
    draw_centered_text(d, w * 0.5, h * 0.90, "C. N. P. · 091", load_font(int(w * 0.15)), fill=WHITE)
    return im


def build_cnp_round_crest(size=(512, 512), transparent_bg: bool = True) -> Image.Image:
    im = Image.new("RGBA", size, (0, 0, 0, 0) if transparent_bg else NAVY)
    d = ImageDraw.Draw(im)
    w, h = size
    _paste(im, draw_cnp_crest(int(w * 0.78)), (int(w * 0.11), int(h * 0.02), int(w * 0.89), int(h * 0.80)))
    d.rounded_rectangle([int(w * 0.04), int(h * 0.81), int(w * 0.96), int(h * 0.99)], radius=max(8, int(w * 0.03)), fill=NAVY, outline=GOLD, width=max(2, w // 128))
    draw_centered_text(d, w * 0.5, h * 0.868, "POLICÍA NACIONAL", load_font(int(w * 0.088)), fill=WHITE)
    draw_centered_text(d, w * 0.5, h * 0.945, "COMISARÍA DE DISTRITO · 091", load_font(int(w * 0.052)), fill=GOLD)
    return im


def build_es_files_folder(corps: str = "CNP", size=(512, 512)) -> Image.Image:
    im = Image.new("RGBA", size, (224, 206, 152, 255))
    d = ImageDraw.Draw(im)
    d.line([0, 256, 512, 256], fill=(160, 142, 96, 255), width=3)
    d.line([256, 0, 256, 512], fill=(160, 142, 96, 255), width=3)
    hd = "D.G.P. · C.N.P." if corps == "CNP" else "GUARDIA CIVIL"
    draw_centered_text(d, 128, 70, hd, load_font(30), fill=(32, 36, 48, 255))
    draw_centered_text(d, 384, 52, "CONFIDENCIAL", load_font(22), fill=RED_ES)
    draw_centered_text(d, 384, 86, "REGISTRO GENERAL DE DILIGENCIAS", load_font(12), fill=(36, 36, 36, 255))
    draw_centered_text(d, 384, 290, "PRUEBAS / ATESTADO", load_font(20), fill=(26, 34, 48, 255))
    for y in range(320, 480, 24):
        d.line([276, y, 492, y], fill=(140, 130, 100, 255), width=1)
        d.line([20, y, 236, y], fill=(140, 130, 100, 255), width=1)
    return im


def build_ph_signs02(corps: str = "CNP", size=(512, 512)) -> Image.Image:
    im = Image.new("RGBA", size, (238, 236, 228, 255))
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, 512, 56], fill=NAVY if corps == "CNP" else GC_GREEN)
    draw_centered_text(d, 256, 28, "COMISARÍA DE DISTRITO · 091" if corps == "CNP" else "PUESTO GUARDIA CIVIL · 062", load_font(22), fill=WHITE)
    d.rectangle([0, 56, 512, 92], fill=(220, 224, 228, 255))
    draw_centered_text(d, 128, 74, "Planta Baja / ODAC", load_font(16), fill=(24, 28, 36, 255))
    draw_centered_text(d, 384, 74, "Primera Planta / Mando", load_font(16), fill=(24, 28, 36, 255))
    for y in range(120, 290, 28):
        d.line([16, y, 496, y], fill=(180, 182, 188, 255), width=1)
    d.rectangle([0, 300, 512, 512], fill=(244, 238, 222, 255))
    draw_centered_text(d, 165, 390, "COLABORE\nMANTENGA LIMPIAS\nESTAS DEPENDENCIAS", load_font(16), fill=(42, 46, 52, 255))
    d.rectangle([310, 300, 512, 512], fill=(226, 40, 44, 255))
    draw_centered_text(d, 411, 355, "RECOMPENSA", load_font(24), fill=WHITE)
    draw_centered_text(d, 411, 425, "COLABORACIÓN\nCIUDADANA\nTEL. 091 / 062", load_font(18), fill=GOLD)
    return im


def build_ph_signs04(corps: str = "CNP", size=(512, 512)) -> Image.Image:
    im = Image.new("RGBA", size, (236, 232, 220, 255))
    d = ImageDraw.Draw(im)
    d.line([256, 0, 256, 512], fill=(120, 120, 120, 255), width=2)
    d.line([0, 256, 512, 256], fill=(120, 120, 120, 255), width=2)
    draw_centered_text(d, 128, 65, "IMPRESORA\nEN MANTENIMIENTO", load_font(18), fill=(30, 30, 34, 255))
    draw_centered_text(d, 384, 65, "¡ATENCIÓN!\nIDENTIFICACIÓN\nEN RECEPCIÓN", load_font(18), fill=(30, 30, 34, 255))
    draw_centered_text(d, 128, 340, "SERVICIO DE", load_font(18), fill=(26, 30, 36, 255))
    draw_centered_text(d, 128, 388, "CNP · 091" if corps == "CNP" else "GC · 062", load_font(42), fill=NAVY if corps == "CNP" else GC_GREEN)
    draw_centered_text(d, 128, 442, "OPOSICIONES ESPAÑA", load_font(16), fill=(48, 52, 58, 255))
    d.rectangle([266, 266, 502, 316], fill=RED_ES)
    draw_centered_text(d, 384, 291, "REQUISITORIA JUDICIAL", load_font(18), fill=WHITE)
    _paste(im, draw_cnp_crest(96) if corps == "CNP" else draw_gc_crest(96, "062"), (336, 336, 432, 432))
    draw_centered_text(d, 384, 465, "AVISO OFICIAL · C.N.P." if corps == "CNP" else "AVISO OFICIAL · G.C.", load_font(14), fill=(24, 28, 36, 255))
    return im


def build_mrpd_exterior_sign(size=(1024, 1024)) -> Image.Image:
    im = Image.open(UV_INSPECT / "mlo_dt1_19/dt1_19_rsn_cmk_sign.dds").convert("RGBA").resize(size, Image.Resampling.LANCZOS)
    d = ImageDraw.Draw(im)
    w, h = size
    # Parking banner center (y=480..700)
    d.rectangle([int(w * 0.28), int(h * 0.48), int(w * 0.97), int(h * 0.70)], fill=(182, 186, 194, 255), outline=NAVY, width=3)
    draw_centered_text(d, w * 0.625, h * 0.59, "APARCAMIENTO", load_font(int(h * 0.078)), fill=NAVY)
    # Bottom right blue/red customer parking signs (cover down to h so no original English line remains)
    d.rectangle([int(w * 0.48), int(h * 0.73), int(w * 0.78), h], fill=NAVY, outline=WHITE, width=3)
    draw_centered_text(d, w * 0.63, h * 0.80, "SOLO VEHÍCULOS", load_font(int(h * 0.028)), fill=WHITE)
    draw_centered_text(d, w * 0.63, h * 0.86, "POLICÍA NACIONAL", load_font(int(h * 0.028)), fill=GOLD)
    draw_centered_text(d, w * 0.63, h * 0.93, "GRÚA MUNICIPAL · 092", load_font(int(h * 0.022)), fill=WHITE)
    d.rectangle([int(w * 0.79), int(h * 0.73), int(w * 0.99), h], fill=RED_ES, outline=WHITE, width=3)
    draw_centered_text(d, w * 0.89, h * 0.81, "PROHIBIDO", load_font(int(h * 0.026)), fill=WHITE)
    draw_centered_text(d, w * 0.89, h * 0.87, "ACCESO NO", load_font(int(h * 0.026)), fill=WHITE)
    draw_centered_text(d, w * 0.89, h * 0.94, "AUTORIZADO", load_font(int(h * 0.024)), fill=GOLD)
    return im


def build_paleto_mural(size=(1024, 512)) -> Image.Image:
    im = Image.new("RGBA", size, GC_GREEN)
    w, h = size
    draw_spain_flag(im, (0, 0, w, h), with_crest=False)
    d = ImageDraw.Draw(im)
    d.rectangle([int(w * 0.04), int(h * 0.14), int(w * 0.96), int(h * 0.86)], fill=(12, 54, 30, 228), outline=GOLD, width=5)
    _paste(im, draw_gc_crest(320, "062"), (int(w * 0.08), int(h * 0.18), int(w * 0.39), int(h * 0.82)))
    draw_centered_text(d, w * 0.67, h * 0.38, "GUARDIA CIVIL", load_font(int(h * 0.15)), fill=WHITE)
    draw_centered_text(d, w * 0.67, h * 0.57, "PUESTO DE PALETO BAY · 062", load_font(int(h * 0.068)), fill=GOLD)
    draw_centered_text(d, w * 0.67, h * 0.72, "EL HONOR ES MI DIVISA", load_font(int(h * 0.052)), fill=WHITE)
    return im


def build_paleto_interior_emblem(size=(1024, 1024)) -> Image.Image:
    """Replace Sheriff Blaine County wall/window sign (xj_v_lspdpaletoxj_v_lspdpaleto_a)."""
    im = Image.new("RGBA", size, (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    w, h = size
    _paste(im, draw_gc_crest(380, "062"), (int(w * 0.04), int(h * 0.08), int(w * 0.36), int(h * 0.40)))
    draw_centered_text(d, w * 0.66, h * 0.21, "GUARDIA CIVIL", load_font(int(h * 0.082)), fill=WHITE, stroke_width=3, stroke_fill=(12, 34, 20, 255))
    draw_centered_text(d, w * 0.66, h * 0.31, "Puesto Principal · 062", load_font(int(h * 0.045)), fill=GOLD, stroke_width=2, stroke_fill=(12, 34, 20, 255))
    return im


def import_to_target(mode: str, target_path: Path, tex_map: dict[str, tuple[Image.Image, str]], filter_name: str, tmp_dir: Path) -> None:
    dds_dir = tmp_dir / (target_path.stem + "_" + (filter_name or "all"))
    if dds_dir.exists():
        shutil.rmtree(dds_dir)
    dds_dir.mkdir(parents=True, exist_ok=True)
    for k, (im, fmt) in tex_map.items():
        save_dds(im, dds_dir / f"{k}.dds", fmt=fmt, mipmaps=True)
    args = [mode, str(target_path), str(dds_dir)]
    if filter_name:
        args.append(filter_name)
    run_tool(*args)


def main() -> int:
    STAGING_LML.mkdir(parents=True, exist_ok=True)
    tmp_dir = ROOT / ".local/tmp_station_dds"
    if tmp_dir.exists():
        shutil.rmtree(tmp_dir)
    tmp_dir.mkdir(parents=True, exist_ok=True)
    previews: list[tuple[str, Image.Image]] = []

    cnp_banner = build_cnp_vertical_banner((512, 1024))
    cnp_round_tr = build_cnp_round_crest((512, 512), transparent_bg=True)
    cnp_round_solid = build_cnp_round_crest((256, 256), transparent_bg=False)
    es_flag = Image.new("RGBA", (512, 256))
    draw_spain_flag(es_flag, (0, 0, 512, 256), with_crest=True)
    cnp_files = build_es_files_folder("CNP", (512, 512))
    gc_files = build_es_files_folder("GC", (512, 512))
    mrpd_sign = build_mrpd_exterior_sign((1024, 1024))

    signs1 = _make_plaque_grid([
        ["IMPRESORA", "COMISARIO"], ["OFICINA", "DESPACHO"], ["ZONA 1", "ZONA 2"],
        ["PLANTA", "CONSERJE"], ["PLANTA", "ESCALERA"], ["VESTÍBULO", "OFICINA"],
    ])
    signs2 = _make_plaque_grid([
        ["SALA A", "SALA B"], ["REUNIONES", "OFICINA"], ["SALA C", "SALA D"],
        ["ASEOS", "ZONA E"], ["ARCHIVO", "OFICINA"], ["SALA F", "SALA G"],
    ])
    signs_dn1 = _make_plaque_grid([
        ["SERVIDOR", "REUNIONES"], ["ENFERMERÍA", "LABORATORIO"], ["ATENCIÓN\nMÉDICA", "SUBCOMISARIO\nJEFE"],
        ["OFICINA", "DEPÓSITO"], ["ALMACÉN", "LABORATORIO"], ["BRIEFING", "SERVIDOR"],
    ], font_sz=24)
    signs_dn2 = _make_plaque_grid([
        ["CALABOZO 3", "ODAC"], ["DECLARACIONES", "CALABOZO 2"], ["← SALIDA", "VESTÍBULO →"],
        ["CALABOZOS", "VESTÍBULO"], ["DECLARACIONES", "CALABOZOS"], ["CALABOZO 1", "CALABOZO 4"],
        ["DECLARACIONES", "DECLARACIONES"],
    ], font_sz=24)

    previews += [("cnp_banner", cnp_banner), ("cnp_round", cnp_round_tr), ("spain_flag", es_flag), ("paleto_mural", build_paleto_mural()), ("mrpd_sign", mrpd_sign), ("signs_dn2", signs_dn2)]

    # 1. MissionRowPD_MLO staged dlc.rpf
    mrpd_dst = STAGING_LML / "MissionRowPD_MLO/content/dlc.rpf"
    mrpd_dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(GTA / "lml/MissionRowPD_MLO/content/dlc.rpf", mrpd_dst)
    shutil.copy2(GTA / "lml/MissionRowPD_MLO/install.xml", STAGING_LML / "MissionRowPD_MLO/install.xml")

    import_to_target("ytd-import", mrpd_dst, {
        "tl_v_bank2_flag": (es_flag, "DXT1"),
        "logo_floor_2og": (cnp_banner, "DXT5"),
        "vb04_policelogos2_dvb04_policelogos2_a": (cnp_banner, "DXT5"),
        "logo_wall_2og": (cnp_round_tr, "DXT5"),
        "xj_v_lspd_logoxj_v_lspd_logo_a": (cnp_round_tr, "DXT5"),
        "xj_v_lspd_files": (cnp_files, "DXT1"),
        "signs1_dif": (signs1, "DXT1"),
        "signs2_dif": (signs2, "DXT1"),
        "signs_downstairs_dif": (signs_dn1, "DXT1"),
        "signs_downstairs_2_dif": (signs_dn2, "DXT1"),
    }, "hei_heist_dlc_police_txd.ytd", tmp_dir)

    bcklit = Image.new("RGBA", (256, 256), (20, 46, 98, 255))
    draw_centered_text(ImageDraw.Draw(bcklit), 128, 128, "POLICÍA NACIONAL", load_font(22), fill=(180, 235, 255, 255))
    import_to_target("ytd-import", mrpd_dst, {
        "vb04_policelogos2_dvb04_policelogos2_a": (cnp_banner, "DXT5"),
        "dt1_19_rsn_cmk_sign": (mrpd_sign, "DXT1"),
        "dt1_19_bcklitpolice_ddt1_19_bcklitpolice_a": (bcklit, "DXT5"),
    }, "dt1_19.ytd", tmp_dir)

    import_to_target("ydr-import", mrpd_dst, {
        "XJ_V_LSPD_LOGOXJ_V_LSPD_LOGO_A": (cnp_round_tr.resize((256, 256)), "DXT5"),
        "XJ_V_LSPDROUND": (cnp_round_solid, "DXT1"),
    }, "slb2k11_mrpd_2og_details.ydr", tmp_dir)

    # 2. PaletoSheriff_MLO staged dlc.rpf
    pal_dst = STAGING_LML / "PaletoSheriff_MLO/content/dlc.rpf"
    pal_dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(GTA / "lml/PaletoSheriff_MLO/content/dlc.rpf", pal_dst)
    shutil.copy2(GTA / "lml/PaletoSheriff_MLO/install.xml", STAGING_LML / "PaletoSheriff_MLO/install.xml")

    pal_mural = build_paleto_mural((512, 260))
    pal_patrol = Image.new("RGBA", (512, 256), (222, 224, 228, 255))
    draw_centered_text(ImageDraw.Draw(pal_patrol), 256, 95, "SOLO VEHÍCULOS", load_font(44), fill=(36, 40, 44, 255))
    draw_centered_text(ImageDraw.Draw(pal_patrol), 256, 165, "GUARDIA CIVIL · 062", load_font(42), fill=GC_GREEN)
    pal_notice = Image.new("RGBA", (256, 256), (236, 232, 218, 255))
    draw_centered_text(ImageDraw.Draw(pal_notice), 128, 48, "PUESTO PALETO", load_font(24), fill=GC_GREEN)
    draw_centered_text(ImageDraw.Draw(pal_notice), 128, 128, "GUARDIA CIVIL\nTABLÓN OFICIAL\nURGENCIAS: 062", load_font(18), fill=(26, 30, 36, 255))

    import_to_target("ydr-import", pal_dst, {
        "cs1_06_rsl_dr_policemural_0001cs1_06_rsl_dr_policemural_0001_a": (pal_mural, "DXT5"),
        "cs1_16_rsl_bw_patrol_only": (pal_patrol, "DXT1"),
        "cs1_05_rsl_dr_noticeboard_0001": (pal_notice, "DXT1"),
    }, "cs1_16_police_building.ydr", tmp_dir)

    pal_emb = build_paleto_interior_emblem((1024, 1024))
    import_to_target("ydr-import", pal_dst, {"xj_v_lspdpaletoxj_v_lspdpaleto_a": (pal_emb, "DXT5")}, "v_47_sheriff2_shell.ydr", tmp_dir)
    import_to_target("ydr-import", pal_dst, {"xj_v_lspdpaletoxj_v_lspdpaleto_a": (pal_emb, "DXT5")}, "v_47_sahp_shell.ydr", tmp_dir)

    search_s = Image.new("RGBA", (256, 256), (242, 240, 232, 255))
    ds = ImageDraw.Draw(search_s)
    ds.rectangle([14, 14, 242, 66], fill=NAVY)
    draw_centered_text(ds, 128, 40, "ATENCIÓN", load_font(34), fill=WHITE)
    draw_centered_text(ds, 128, 152, "CONTROL DE ACCESO\nPERSONAS Y BULTOS\nPUEDEN SER REVISADOS", load_font(18), fill=NAVY)
    smoke_s = Image.new("RGBA", (256, 256), (242, 240, 232, 255))
    dsm = ImageDraw.Draw(smoke_s)
    dsm.rectangle([14, 14, 242, 66], fill=RED_ES)
    draw_centered_text(dsm, 128, 40, "PROHIBIDO FUMAR", load_font(22), fill=WHITE)
    draw_centered_text(dsm, 128, 152, "PROHIBIDO FUMAR\nEN TODO EL RECINTO\nLEY 42/2010", load_font(18), fill=RED_ES)
    import_to_target("ydr-import", pal_dst, {"xj_v_searchsign": (search_s, "DXT1"), "XJ_V_SMOKINGSIGN": (smoke_s, "DXT1")}, "v_47_frames02.ydr", tmp_dir)

    # 3. ES_Comisarias_CNP_Branding (Global streaming override for all vanilla police/sheriff stations!)
    pkg_br = STAGING_LML / "ES_Comisarias_CNP_Branding"
    if pkg_br.exists():
        shutil.rmtree(pkg_br)
    (pkg_br / "stream").mkdir(parents=True)

    cnp_ph02 = build_ph_signs02("CNP")
    cnp_ph04 = build_ph_signs04("CNP")
    gc_ph02 = build_ph_signs02("GC")
    gc_ph04 = build_ph_signs04("GC")
    cash_s = Image.open(UV_INSPECT / "v20/tl_v_cashdepot_signs.dds").convert("RGBA")
    dcs = ImageDraw.Draw(cash_s)
    dcs.rectangle([282, 165, 505, 222], fill=NAVY)
    draw_centered_text(dcs, 393, 193, "VIDEOVIGILANCIA", load_font(20), fill=WHITE)
    dcs.rectangle([282, 224, 425, 315], fill=NAVY)
    draw_centered_text(dcs, 353, 270, "SOLO\nPERSONAL", load_font(20), fill=WHITE)
    dcs.rectangle([282, 412, 425, 500], fill=(18, 124, 48, 255))
    draw_centered_text(dcs, 353, 456, "SALIDA", load_font(30), fill=WHITE)

    for suffix in ("", "+hi"):
        ytd_name = f"v_20_policehtxd{suffix}.ytd"
        dst = pkg_br / f"stream/{ytd_name}"
        shutil.copy2(BASE_STATIONS / ytd_name, dst)
        import_to_target("ytd-import", dst, {
            "xj_v_lspd_logoxj_v_lspd_logo_a": (cnp_round_tr, "DXT5"),
            "xj_v_lspd_files": (cnp_files, "DXT1"),
            "xj_v_ph_signs02": (cnp_ph02, "DXT1"),
            "xj_v_ph_signs04": (cnp_ph04, "DXT1"),
            "tl_v_cashdepot_signs": (cash_s, "DXT1"),
        }, "", tmp_dir)

        sh_name = f"v_47_sheriff_txd{suffix}.ytd"
        sh_dst = pkg_br / f"stream/{sh_name}"
        shutil.copy2(BASE_STATIONS / sh_name, sh_dst)
        import_to_target("ytd-import", sh_dst, {"xj_v_ph_signs02": (gc_ph02, "DXT1"), "xj_v_ph_signs04": (gc_ph04, "DXT1")}, "", tmp_dir)

    # Vespucci Beach / Civic Center PD (vb_34_policestation)
    vb_dst = pkg_br / "stream/vb_34_policestation+hidr.ytd"
    shutil.copy2(BASE_STATIONS / "vb_34_policestation+hidr.ytd", vb_dst)
    vb08 = Image.open(UV_INSPECT / "vb34/vb34_police_tpage_08_d.dds").convert("RGBA")
    dvb = ImageDraw.Draw(vb08)
    dvb.rectangle([20, 20, 1000, 320], fill=(12, 34, 96, 255), outline=WHITE, width=6)
    draw_centered_text(dvb, 510, 170, "POLICÍA NACIONAL", load_font(96), fill=WHITE)
    dvb.rectangle([20, 360, 1000, 620], fill=(12, 34, 96, 255), outline=WHITE, width=6)
    draw_centered_text(dvb, 510, 490, "OFICINA DE DENUNCIAS", load_font(76), fill=WHITE)
    dvb.rectangle([20, 640, 500, 1020], fill=(224, 228, 236, 255), outline=NAVY, width=4)
    draw_centered_text(dvb, 260, 820, "VIDEOVIGILANCIA\nZONA POLICIAL\nTEL. 091", load_font(38), fill=NAVY)
    import_to_target("ytd-import", vb_dst, {"vb34_police_tpage_08_d": (vb08, "DXT1")}, "", tmp_dir)
    previews.append(("vespucci_vb08", vb08))

    # Davis Sheriff -> Guardia Civil Cuartel Rural (sc1_19_sheriff+hidr.ytd & .ydr)
    sc_dst = pkg_br / "stream/sc1_19_sheriff+hidr.ytd"
    shutil.copy2(BASE_STATIONS / "sc1_19_sheriff+hidr.ytd", sc_dst)
    sc3 = Image.open(UV_INSPECT / "sc1_19/sc1_19_t_page3.dds").convert("RGBA")
    dsc3 = ImageDraw.Draw(sc3)
    dsc3.rectangle([0, 1660, 1140, 2048], fill=(238, 236, 224, 255), outline=GC_GREEN, width=8)
    _paste(sc3, draw_gc_crest(260, "062"), (30, 1680, 230, 1880))
    _paste(sc3, draw_gc_crest(260, "062"), (900, 1680, 1100, 1880))
    draw_centered_text(dsc3, 565, 1780, "CUARTEL DE LA", load_font(62), fill=(26, 36, 30, 255))
    draw_centered_text(dsc3, 565, 1935, "GUARDIA CIVIL · 062", load_font(96), fill=GC_GREEN)
    import_to_target("ytd-import", sc_dst, {"sc1_19_t_page3": (sc3, "DXT1")}, "", tmp_dir)
    previews.append(("davis_sc3", sc3))

    # dt1_19_lspd02+hidr & cs1_16_police_building+hidr global fallback
    dt_dst = pkg_br / "stream/dt1_19_lspd02+hidr.ytd"
    shutil.copy2(BASE_STATIONS / "dt1_19_lspd02+hidr.ytd", dt_dst)
    import_to_target("ytd-import", dt_dst, {"vb04_policelogos2_dvb04_policelogos2_a": (cnp_banner, "DXT5")}, "", tmp_dir)
    cs_dst = pkg_br / "stream/cs1_16_police_building+hidr.ytd"
    shutil.copy2(BASE_STATIONS / "cs1_16_police_building+hidr.ytd", cs_dst)
    import_to_target("ytd-import", cs_dst, {"cs1_06_rsl_dr_policemural_0001cs1_06_rsl_dr_policemural_0001_a": (build_paleto_mural((1024, 512)), "DXT5")}, "", tmp_dir)

    (pkg_br / "install.xml").write_text(
        """<EasyInstall>
  <Name>ES_Comisarias_CNP_Branding</Name>
  <Author>EcoSystem ES</Author>
  <Version>6.0</Version>
  <Metadata />
  <Resources>
    <Resource name="ES_Comisarias_CNP_Branding" scriptName="es_comisarias_cnp_branding">
      <StreamingFiles>stream</StreamingFiles>
    </Resource>
  </Resources>
</EasyInstall>
""",
        encoding="utf-8",
    )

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
        sp = ROOT / f".local/uv_png/_sheet_gen_stations_{i//6 + 1}.png"
        canvas.save(sp)
        print("STATION_SHEET:", sp)

    if tmp_dir.exists():
        shutil.rmtree(tmp_dir)
    print("STATIONS BRANDING STAGED OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
