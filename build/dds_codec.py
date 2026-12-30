"""Fast vectorized DDS codec (DXT1 / DXT5 / A8R8G8B8 with mipmaps) for GTA V YTD import."""
from __future__ import annotations

import struct
from pathlib import Path
from typing import Tuple

import numpy as np
from PIL import Image


def _generate_mipmaps(im: Image.Image, min_dim: int = 4) -> list[Image.Image]:
    if im.mode != "RGBA":
        im = im.convert("RGBA")
    mips = [im]
    w, h = im.size
    while w > min_dim and h > min_dim and (w % 2 == 0) and (h % 2 == 0):
        nw, nh = max(1, w // 2), max(1, h // 2)
        if nw < min_dim or nh < min_dim:
            break
        im = im.resize((nw, nh), Image.Resampling.LANCZOS)
        mips.append(im)
        w, h = nw, nh
    return mips


def _rgb_to_565(rgb: np.ndarray) -> np.ndarray:
    """rgb shape (..., 3) uint8 -> uint16 RGB565."""
    r = (rgb[..., 0].astype(np.uint16) >> 3) << 11
    g = (rgb[..., 1].astype(np.uint16) >> 2) << 5
    b = rgb[..., 2].astype(np.uint16) >> 3
    return (r | g | b).astype(np.uint16)


def _565_to_rgb(c: np.ndarray) -> np.ndarray:
    """c uint16 (...) -> float32 (..., 3)."""
    r = ((c >> 11) & 31).astype(np.float32)
    g = ((c >> 5) & 63).astype(np.float32)
    b = (c & 31).astype(np.float32)
    r = r * (255.0 / 31.0)
    g = g * (255.0 / 63.0)
    b = b * (255.0 / 31.0)
    return np.stack([r, g, b], axis=-1)


def _encode_bc1_level(rgba: np.ndarray, punchthrough_alpha: bool = False) -> bytes:
    """Vectorized DXT1/BC1 encoder on HxWx4 uint8 array (H, W padded to multiples of 4)."""
    h, w, _ = rgba.shape
    pad_h = (4 - (h % 4)) % 4
    pad_w = (4 - (w % 4)) % 4
    if pad_h or pad_w:
        rgba = np.pad(rgba, ((0, pad_h), (0, pad_w), (0, 0)), mode="edge")
    bh, bw = rgba.shape[0] // 4, rgba.shape[1] // 4
    blocks = rgba.reshape(bh, 4, bw, 4, 4).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 4)

    rgb = blocks[..., :3].astype(np.float32)
    # Use luminance + inset bounding box for crisp gradients without severe banding
    lum = rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114
    idx_max = np.argmax(lum, axis=1)
    idx_min = np.argmin(lum, axis=1)
    n = blocks.shape[0]
    ar = np.arange(n)
    c0_f = rgb[ar, idx_max]
    c1_f = rgb[ar, idx_min]

    # Small inset (1/16) toward mean reduces RMS error on noisy blocks
    mean_f = rgb.mean(axis=1)
    c0_f = np.clip(c0_f * 0.95 + mean_f * 0.05, 0, 255)
    c1_f = np.clip(c1_f * 0.95 + mean_f * 0.05, 0, 255)

    c0 = _rgb_to_565(c0_f.astype(np.uint8))
    c1 = _rgb_to_565(c1_f.astype(np.uint8))

    if punchthrough_alpha:
        has_alpha = (blocks[..., 3] < 128).any(axis=1)
    else:
        has_alpha = np.zeros(n, dtype=bool)

    # Ensure ordering: for opaque mode (4-color), c0 > c1 (unless c0 == c1); for alpha mode, c0 <= c1
    swap_opaque = (~has_alpha) & (c0 < c1)
    swap_alpha = has_alpha & (c0 > c1)
    swap = swap_opaque | swap_alpha
    c0_new = np.where(swap, c1, c0)
    c1_new = np.where(swap, c0, c1)
    c0, c1 = c0_new, c1_new

    p0 = _565_to_rgb(c0)
    p1 = _565_to_rgb(c1)

    # 4-color palette when not has_alpha and c0 > c1; degenerate when c0 == c1
    same = (c0 == c1) & (~has_alpha)
    p2_opaque = (2.0 * p0 + p1) / 3.0
    p3_opaque = (p0 + 2.0 * p1) / 3.0
    p2_alpha = (p0 + p1) * 0.5

    p2 = np.where(has_alpha[:, None], p2_alpha, p2_opaque)
    p3 = np.where(has_alpha[:, None], p1, p3_opaque)  # unused in alpha except placeholder

    palette = np.stack([p0, p1, p2, p3], axis=1)  # (n, 4, 3)
    diff = rgb[:, :, None, :] - palette[:, None, :, :]  # (n, 16, 4, 3)
    dist = np.sum(diff * diff, axis=-1)  # (n, 16, 4)

    if punchthrough_alpha:
        # Mask index 3 from opaque selection when has_alpha
        opaque_mask = np.ones((n, 16, 4), dtype=bool)
        opaque_mask[has_alpha, :, 3] = False
        dist_masked = np.where(opaque_mask, dist, 1e18)
        best = np.argmin(dist_masked, axis=-1).astype(np.uint32)
        trans_px = has_alpha[:, None] & (blocks[..., 3] < 128)
        best = np.where(trans_px, 3, best)
    else:
        best = np.argmin(dist, axis=-1).astype(np.uint32)

    best = np.where(same[:, None] & (~has_alpha[:, None]), 0, best)

    shifts = (np.arange(16, dtype=np.uint32) * 2)[None, :]
    bits = np.bitwise_or.reduce(best << shifts, axis=1).astype(np.uint32)

    out = np.empty((n, 4), dtype="<u2")
    out[:, 0] = c0
    out[:, 1] = c1
    out[:, 2] = (bits & 0xFFFF).astype("<u2")
    out[:, 3] = ((bits >> 16) & 0xFFFF).astype("<u2")
    return out.tobytes()


def _encode_bc3_alpha_level(alpha: np.ndarray) -> np.ndarray:
    """Vectorized 8-byte BC3/BC4 alpha block for (n, 16) uint8 alpha -> uint8 (n, 8)."""
    a0 = alpha.max(axis=1).astype(np.uint8)
    a1 = alpha.min(axis=1).astype(np.uint8)
    # Use 8-value interpolation (a0 > a1); if equal, index=0 encodes exact value
    a0_f = a0.astype(np.float32)
    a1_f = a1.astype(np.float32)
    weights = np.array([0.0, 1.0, 1/7, 2/7, 3/7, 4/7, 5/7, 6/7], dtype=np.float32)
    # Standard BC3 alpha table when a0 > a1:
    # 0: a0, 1: a1, 2: (6a0+1a1)/7, 3: (5a0+2a1)/7, ..., 7: (1a0+6a1)/7
    pal = np.empty((alpha.shape[0], 8), dtype=np.float32)
    pal[:, 0] = a0_f
    pal[:, 1] = a1_f
    for k in range(2, 8):
        pal[:, k] = ((8 - k) * a0_f + (k - 1) * a1_f) / 7.0
    dist = np.abs(alpha.astype(np.float32)[:, :, None] - pal[:, None, :])
    idx = np.argmin(dist, axis=-1).astype(np.uint64)
    same = a0 == a1
    idx[same, :] = 0

    shifts = (np.arange(16, dtype=np.uint64) * 3)[None, :]
    packed = np.bitwise_or.reduce(idx << shifts, axis=1)  # 48 bits
    out = np.empty((alpha.shape[0], 8), dtype=np.uint8)
    out[:, 0] = a0
    out[:, 1] = a1
    for b in range(6):
        out[:, 2 + b] = ((packed >> (8 * b)) & 0xFF).astype(np.uint8)
    return out


def encode_dds_bytes(im: Image.Image, fmt: str = "DXT5", mipmaps: bool = True) -> bytes:
    """Encode PIL Image to DDS bytes in 'DXT1', 'DXT5', or 'A8R8G8B8'."""
    fmt = fmt.upper()
    if im.mode != "RGBA":
        im = im.convert("RGBA")
    w, h = im.size
    if fmt in ("DXT1", "DXT5"):
        levels = _generate_mipmaps(im, min_dim=4) if mipmaps else [im]
        fourcc = b"DXT1" if fmt == "DXT1" else b"DXT5"
        block_bytes = 8 if fmt == "DXT1" else 16
        bw = max(1, (w + 3) // 4)
        bh = max(1, (h + 3) // 4)
        pitch_or_linear = bw * bh * block_bytes
        flags = 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000 | (0x20000 if len(levels) > 1 else 0)
        caps = 0x1000 | (0x400008 if len(levels) > 1 else 0)
        header = struct.pack(
            "<4s7I11I",
            b"DDS ", 124, flags, h, w, pitch_or_linear, 0, len(levels),
            *([0] * 11),
        )
        ddspf = struct.pack("<II4sIIIII", 32, 0x4, fourcc, 0, 0, 0, 0, 0)
        tail = struct.pack("<5I", caps, 0, 0, 0, 0)
        chunks = [header, ddspf, tail]
        for lvl in levels:
            arr = np.asarray(lvl, dtype=np.uint8)
            if fmt == "DXT1":
                chunks.append(_encode_bc1_level(arr, punchthrough_alpha=False))
            else:
                lh, lw, _ = arr.shape
                pad_h = (4 - (lh % 4)) % 4
                pad_w = (4 - (lw % 4)) % 4
                if pad_h or pad_w:
                    arr_p = np.pad(arr, ((0, pad_h), (0, pad_w), (0, 0)), mode="edge")
                else:
                    arr_p = arr
                blocks = arr_p.reshape(arr_p.shape[0] // 4, 4, arr_p.shape[1] // 4, 4, 4).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 4)
                a_blk = _encode_bc3_alpha_level(blocks[..., 3])
                c_blk = np.frombuffer(_encode_bc1_level(arr_p, punchthrough_alpha=False), dtype=np.uint8).reshape(-1, 8)
                inter = np.concatenate([a_blk, c_blk], axis=1)
                chunks.append(inter.tobytes())
        return b"".join(chunks)

    if fmt == "A8R8G8B8":
        levels = _generate_mipmaps(im, min_dim=1) if mipmaps else [im]
        flags = 0x1 | 0x2 | 0x4 | 0x8 | 0x1000 | (0x20000 if len(levels) > 1 else 0)
        caps = 0x1000 | (0x400008 if len(levels) > 1 else 0)
        header = struct.pack(
            "<4s7I11I",
            b"DDS ", 124, flags, h, w, w * 4, 0, len(levels),
            *([0] * 11),
        )
        ddspf = struct.pack("<IIIIIIIII", 32, 0x41, 0, 32, 0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000)
        tail = struct.pack("<5I", caps, 0, 0, 0, 0)
        chunks = [header, ddspf, tail]
        for lvl in levels:
            arr = np.asarray(lvl, dtype=np.uint8)
            bgra = arr[..., [2, 1, 0, 3]]
            chunks.append(np.ascontiguousarray(bgra).tobytes())
        return b"".join(chunks)

    raise ValueError(f"Unsupported DDS format: {fmt}")


def save_dds(im: Image.Image, path: Path | str, fmt: str = "DXT5", mipmaps: bool = True) -> None:
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_bytes(encode_dds_bytes(im, fmt=fmt, mipmaps=mipmaps))


def dds_to_png(dds_path: Path | str, png_path: Path | str) -> Tuple[int, int]:
    im = Image.open(dds_path)
    Path(png_path).parent.mkdir(parents=True, exist_ok=True)
    im.save(png_path)
    return im.size
