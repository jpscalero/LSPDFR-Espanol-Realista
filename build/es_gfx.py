"""Crisp vector-like Spanish institutional emblems, flags, Battenberg patterns, and text helpers using Pillow."""
from __future__ import annotations

import math
from pathlib import Path
from typing import Tuple

from PIL import Image, ImageDraw, ImageFont

FONT_CANDIDATES_BOLD = [
    r"C:\Windows\Fonts\arialbd.ttf",
    r"C:\Windows\Fonts\seguisb.ttf",
    r"C:\Windows\Fonts\bahnschrift.ttf",
    r"C:\Windows\Fonts\calibrib.ttf",
    r"C:\Windows\Fonts\impact.ttf",
]
FONT_CANDIDATES_REG = [
    r"C:\Windows\Fonts\arial.ttf",
    r"C:\Windows\Fonts\segoeui.ttf",
    r"C:\Windows\Fonts\calibri.ttf",
]


def load_font(size: int, bold: bool = True) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for path in (FONT_CANDIDATES_BOLD if bold else FONT_CANDIDATES_REG) + FONT_CANDIDATES_BOLD:
        if Path(path).exists():
            try:
                return ImageFont.truetype(path, max(8, int(size)))
            except Exception:
                pass
    return ImageFont.load_default()


def draw_centered_text(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    text: str,
    font,
    fill=(255, 255, 255, 255),
    stroke_width: int = 0,
    stroke_fill=(0, 0, 0, 255),
) -> None:
    bbox = draw.textbbox((0, 0), text, font=font, stroke_width=stroke_width)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    draw.text(
        (cx - tw / 2 - bbox[0], cy - th / 2 - bbox[1]),
        text,
        font=font,
        fill=fill,
        stroke_width=stroke_width,
        stroke_fill=stroke_fill,
    )


def draw_battenberg(
    draw: ImageDraw.ImageDraw,
    box: Tuple[int, int, int, int],
    cols: int,
    rows: int,
    c1: Tuple[int, int, int, int],
    c2: Tuple[int, int, int, int],
) -> None:
    x0, y0, x1, y1 = box
    cw = (x1 - x0) / max(1, cols)
    ch = (y1 - y0) / max(1, rows)
    for r in range(rows):
        for c in range(cols):
            color = c1 if ((r + c) % 2 == 0) else c2
            draw.rectangle(
                [int(x0 + c * cw), int(y0 + r * ch), int(x0 + (c + 1) * cw), int(y0 + (r + 1) * ch)],
                fill=color,
            )


def draw_spain_flag(im: Image.Image, box: Tuple[int, int, int, int], with_crest: bool = True) -> None:
    x0, y0, x1, y1 = [int(v) for v in box]
    w, h = max(8, x1 - x0), max(8, y1 - y0)
    d = ImageDraw.Draw(im)
    red = (173, 21, 25, 255)
    yellow = (250, 189, 0, 255)
    b1 = y0 + h // 4
    b2 = y0 + (3 * h) // 4
    d.rectangle([x0, y0, x1, b1], fill=red)
    d.rectangle([x0, b1, x1, b2], fill=yellow)
    d.rectangle([x0, b2, x1, y1], fill=red)
    if with_crest and w >= 24 and h >= 16:
        cx = x0 + int(w * 0.30)
        cy = y0 + h // 2
        cr = max(3, int(h * 0.19))
        # Pillars & small Royal crown & escutcheon
        d.rectangle([cx - cr - max(2, cr // 2), cy - cr, cx - cr, cy + cr], fill=(220, 220, 225, 255))
        d.rectangle([cx + cr, cy - cr, cx + cr + max(2, cr // 2), cy + cr], fill=(220, 220, 225, 255))
        d.rounded_rectangle([cx - cr, cy - cr, cx + cr, cy + cr], radius=max(2, cr // 3), fill=(185, 24, 32, 255), outline=(212, 168, 30, 255), width=max(1, cr // 5))
        d.rectangle([cx - cr // 2, cy - cr // 2, cx + cr // 2, cy + cr // 2], fill=(235, 190, 40, 255))
        d.rectangle([cx - cr // 2, cy - cr - max(2, cr // 2), cx + cr // 2, cy - cr + 1], fill=(215, 170, 35, 255))
    d.rectangle([x0, y0, x1 - 1, y1 - 1], outline=(20, 20, 24, 180), width=max(1, min(w, h) // 48))


def _draw_crown(d: ImageDraw.ImageDraw, cx: float, cy: float, w: float, h: float, gold=(228, 186, 48, 255)) -> None:
    dark = (40, 28, 12, 255)
    crimson = (175, 20, 28, 255)
    d.pieslice([cx - w * 0.45, cy - h * 0.4, cx + w * 0.45, cy + h * 0.7], start=180, end=360, fill=crimson, outline=gold, width=max(1, int(w * 0.06)))
    d.rectangle([cx - w * 0.48, cy + h * 0.25, cx + w * 0.48, cy + h * 0.55], fill=gold, outline=dark, width=max(1, int(w * 0.04)))
    for px in (-0.32, -0.11, 0.11, 0.32):
        d.ellipse([cx + px * w - w * 0.05, cy - h * 0.1, cx + px * w + w * 0.05, cy + h * 0.05], fill=(255, 245, 210, 255))
    d.line([cx, cy - h * 0.55, cx, cy - h * 0.25], fill=gold, width=max(1, int(w * 0.08)))
    d.line([cx - w * 0.1, cy - h * 0.42, cx + w * 0.1, cy - h * 0.42], fill=gold, width=max(1, int(w * 0.07)))


def draw_cnp_crest(size: int = 256) -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = size
    navy = (12, 28, 66, 255)
    cobalt = (20, 62, 148, 255)
    gold = (224, 182, 46, 255)
    white = (248, 250, 255, 255)

    # Outer laurel gold oval
    d.ellipse([int(s * 0.08), int(s * 0.14), int(s * 0.92), int(s * 0.94)], fill=navy, outline=gold, width=max(3, s // 28))
    d.ellipse([int(s * 0.13), int(s * 0.19), int(s * 0.87), int(s * 0.89)], fill=cobalt, outline=gold, width=max(2, s // 64))
    _draw_crown(d, s * 0.5, s * 0.13, s * 0.34, s * 0.18, gold=gold)

    # Central shield with Spain colors & crossed sword/fasces accents
    sx0, sy0, sx1, sy1 = int(s * 0.32), int(s * 0.29), int(s * 0.68), int(s * 0.64)
    d.rounded_rectangle([sx0, sy0, sx1, sy1], radius=max(4, s // 14), fill=navy, outline=gold, width=max(2, s // 48))
    draw_spain_flag(im, (sx0 + s // 18, sy0 + s // 18, sx1 - s // 18, sy1 - s // 18), with_crest=False)
    d.rounded_rectangle([sx0 + s // 18, sy0 + s // 18, sx1 - s // 18, sy1 - s // 18], radius=max(2, s // 24), outline=gold, width=max(1, s // 80))

    draw_centered_text(d, s * 0.5, s * 0.72, "POLICÍA", load_font(int(s * 0.088)), fill=white)
    draw_centered_text(d, s * 0.5, s * 0.805, "NACIONAL · 091", load_font(int(s * 0.048)), fill=gold)
    return im


def draw_gc_crest(size: int = 256, subtitle: str = "062") -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = size
    emerald = (0, 92, 50, 255)
    dark_green = (0, 56, 30, 255)
    gold = (228, 186, 48, 255)
    white = (250, 252, 248, 255)

    # Outer shield with royal crown
    d.ellipse([int(s * 0.08), int(s * 0.16), int(s * 0.92), int(s * 0.94)], fill=dark_green, outline=gold, width=max(3, s // 30))
    d.ellipse([int(s * 0.13), int(s * 0.21), int(s * 0.87), int(s * 0.89)], fill=emerald, outline=gold, width=max(2, s // 70))
    _draw_crown(d, s * 0.5, s * 0.14, s * 0.36, s * 0.19, gold=gold)

    # Crossed Sword & Fasces inside emerald field
    cx, cy = s * 0.5, s * 0.49
    r = s * 0.165
    d.line([cx - r, cy - r, cx + r, cy + r], fill=gold, width=max(3, s // 26))
    d.line([cx + r, cy - r, cx - r, cy + r], fill=(230, 232, 236, 255), width=max(3, s // 32))
    # Central Initials "G C"
    d.ellipse([cx - r * 0.45, cy - r * 0.45, cx + r * 0.45, cy + r * 0.45], fill=(173, 21, 25, 255), outline=gold, width=max(2, s // 70))
    draw_centered_text(d, cx, cy, "GC", load_font(int(s * 0.088)), fill=gold)

    draw_centered_text(d, s * 0.5, s * 0.725, "GUARDIA CIVIL", load_font(int(s * 0.068)), fill=white)
    if subtitle:
        draw_centered_text(d, s * 0.5, s * 0.805, subtitle, load_font(int(s * 0.048)), fill=gold)
    return im


def draw_pmm_crest(size: int = 256) -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = size
    navy = (12, 46, 112, 255)
    sky = (24, 98, 198, 255)
    crimson = (186, 24, 34, 255)
    gold = (228, 186, 48, 255)
    white = (250, 252, 255, 255)

    # Madrid oval crest + mural crown
    d.ellipse([int(s * 0.10), int(s * 0.16), int(s * 0.90), int(s * 0.94)], fill=navy, outline=gold, width=max(3, s // 28))
    # Red mural crown
    d.rectangle([int(s * 0.32), int(s * 0.11), int(s * 0.68), int(s * 0.21)], fill=gold, outline=(60, 40, 12, 255), width=max(1, s // 70))
    for kx in (0.36, 0.45, 0.55, 0.64):
        d.rectangle([int(s * (kx - 0.03)), int(s * 0.06), int(s * (kx + 0.03)), int(s * 0.12)], fill=gold)

    # Blue border with 7 white stars & central white shield with bear + tree
    d.rounded_rectangle([int(s * 0.28), int(s * 0.26), int(s * 0.72), int(s * 0.67)], radius=max(6, s // 10), fill=sky, outline=gold, width=max(2, s // 55))
    d.rounded_rectangle([int(s * 0.34), int(s * 0.32), int(s * 0.66), int(s * 0.61)], radius=max(4, s // 16), fill=white)
    # Stylized Bear + Strawberry tree silhouette
    d.ellipse([int(s * 0.39), int(s * 0.37), int(s * 0.52), int(s * 0.50)], fill=(22, 118, 52, 255))
    d.rectangle([int(s * 0.435), int(s * 0.46), int(s * 0.475), int(s * 0.58)], fill=(110, 62, 28, 255))
    d.polygon([(s * 0.50, s * 0.57), (s * 0.59, s * 0.57), (s * 0.57, s * 0.43), (s * 0.48, s * 0.41)], fill=(28, 28, 32, 255))
    # 7 Madrid stars around inner blue rim
    for st in range(7):
        ang = -math.pi / 2 + (st * 2 * math.pi / 7)
        sx = s * 0.5 + math.cos(ang) * (s * 0.24)
        sy = s * 0.465 + math.sin(ang) * (s * 0.22)
        sr = max(2, s // 44)
        d.ellipse([sx - sr, sy - sr, sx + sr, sy + sr], fill=white)

    draw_centered_text(d, s * 0.5, s * 0.735, "POLICÍA MUNICIPAL", load_font(int(s * 0.058)), fill=white)
    draw_centered_text(d, s * 0.5, s * 0.81, "MADRID · 092", load_font(int(s * 0.048)), fill=gold)
    return im


def draw_madrid_taxi_crest(size: int = 128) -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = size
    red = (206, 28, 36, 255)
    blue = (20, 92, 180, 255)
    gold = (224, 180, 40, 255)
    d.ellipse([4, 4, s - 4, s - 4], fill=(248, 248, 250, 255), outline=red, width=max(2, s // 24))
    d.ellipse([10, 10, s - 10, s - 10], fill=blue, outline=gold, width=max(1, s // 48))
    d.rectangle([12, s // 2 - s // 6, s - 12, s // 2 + s // 6], fill=red)
    draw_centered_text(d, s * 0.5, s * 0.5, "TAXI", load_font(int(s * 0.24)), fill=(255, 255, 255, 255))
    draw_centered_text(d, s * 0.5, s * 0.78, "MADRID", load_font(int(s * 0.13)), fill=gold)
    return im


def draw_bomberos_crest(size: int = 256) -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = size
    red = (182, 20, 26, 255)
    gold = (242, 198, 34, 255)
    d.ellipse([int(s * 0.08), int(s * 0.10), int(s * 0.92), int(s * 0.94)], fill=red, outline=gold, width=max(3, s // 26))
    d.ellipse([int(s * 0.16), int(s * 0.18), int(s * 0.84), int(s * 0.86)], fill=(120, 14, 18, 255), outline=gold, width=max(2, s // 60))
    draw_centered_text(d, s * 0.5, s * 0.44, "BOMBEROS", load_font(int(s * 0.105)), fill=(255, 255, 255, 255))
    draw_centered_text(d, s * 0.5, s * 0.62, "112", load_font(int(s * 0.18)), fill=gold)
    draw_centered_text(d, s * 0.5, s * 0.78, "ESPAÑA", load_font(int(s * 0.08)), fill=(255, 255, 255, 255))
    return im


def draw_es_plate(text: str, w: int = 512, h: int = 128) -> Image.Image:
    """Spanish EU license plate band (blue E strip left + white aluminum background + bold black code)."""
    im = Image.new("RGBA", (w, h), (242, 244, 246, 255))
    d = ImageDraw.Draw(im)
    sw = max(24, w // 9)
    d.rectangle([0, 0, sw, h], fill=(12, 52, 162, 255))
    draw_centered_text(d, sw * 0.5, h * 0.68, "E", load_font(int(h * 0.40)), fill=(255, 255, 255, 255))
    # EU ring of dots
    for i in range(12):
        ang = i * (2 * math.pi / 12)
        px = sw * 0.5 + math.cos(ang) * (sw * 0.25)
        py = h * 0.28 + math.sin(ang) * (sw * 0.25)
        d.ellipse([px - 1, py - 1, px + 1, py + 1], fill=(250, 210, 20, 255))
    draw_centered_text(d, sw + (w - sw) * 0.5, h * 0.52, text, load_font(int(h * 0.60)), fill=(16, 18, 22, 255))
    d.rectangle([0, 0, w - 1, h - 1], outline=(28, 30, 36, 255), width=max(2, h // 32))
    return im
