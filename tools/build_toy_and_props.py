import bpy
import bmesh
import math
import os
import struct
import zlib
import numpy as np
from mathutils import Vector, Matrix, Euler

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
TEMP_DIR = os.environ.get("TEMP", r"C:\Windows\Temp")
PREVIEW_PATH = os.path.join(TEMP_DIR, "tsundere_props_preview.png")
ICON_RAW_RENDER_PATH = os.path.join(TEMP_DIR, "tsundere_toy_icon_raw1024.png")


# ==============================================================================
# Pure NumPy + zlib Lossless RGBA8 PNG Writer & SDF / Texture Helpers
# ==============================================================================

def _png_chunk(tag, data):
    crc = zlib.crc32(tag + data) & 0xFFFFFFFF
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)


def save_rgba_png(path, rgba_u8):
    """Write (H, W, 4) uint8 array as standard RGBA8 PNG using pure stdlib."""
    arr = np.ascontiguousarray(rgba_u8, dtype=np.uint8)
    h, w, ch = arr.shape
    assert ch == 4
    # Prepend filter byte 0 to each scanline
    raw_rows = np.concatenate([np.zeros((h, 1), dtype=np.uint8), arr.reshape(h, w * 4)], axis=1)
    comp = zlib.compress(raw_rows.tobytes(), level=6)
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    png_bytes = (
        b"\x89PNG\r\n\x1a\n"
        + _png_chunk(b"IHDR", ihdr)
        + _png_chunk(b"IDAT", comp)
        + _png_chunk(b"IEND", b"")
    )
    with open(path, "wb") as f:
        f.write(png_bytes)


def hex_rgb(h):
    s = h.lstrip("#")
    return np.array([int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16)], dtype=np.float32) / 255.0


def smoothstep(e0, e1, x):
    denom = e1 - e0
    safe = np.where(np.abs(denom) < 1e-6, 1e-6, denom)
    t = np.clip((x - e0) / safe, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def seg_dist(px, py, ax, ay, bx, by):
    vx, vy = bx - ax, by - ay
    wx, wy = px - ax, py - ay
    l2 = vx * vx + vy * vy
    if l2 < 1e-8:
        return np.hypot(wx, wy)
    t = np.clip((wx * vx + wy * vy) / l2, 0.0, 1.0)
    return np.hypot(px - (ax + t * vx), py - (ay + t * vy))


def lerp_rgb(a, b, t):
    return a * (1.0 - t[..., None]) + b * t[..., None]


def height_to_normal_png(height, strength, out_path):
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -gx * strength
    ny = gy * strength
    nz = np.ones_like(height, dtype=np.float32)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    r = np.clip((nx * inv * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    g = np.clip((ny * inv * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    b = np.clip((nz * inv * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    a = np.full_like(r, 255, dtype=np.uint8)
    save_rgba_png(out_path, np.stack([r, g, b, a], axis=-1))


# ==============================================================================
# 4x4 UV Tile Helpers (>= 36 px dilated margin around every UV island!)
# ==============================================================================
# Unity UV (u=0..1 left-to-right, v=0..1 bottom-to-top).
# In PNG array (row 0 = top = v=1.0, row N-1 = bottom = v=0.0):
# Tile (col, row_uv) where col in 0..3, row_uv in 0..3 (row_uv=3 is top row of PNG!).

def tile_uv_box(col, row_uv, colspan=1, rowspan=1, margin_px=38.0, tex_size=1024.0):
    m = margin_px / tex_size
    u0 = col * 0.25 + m
    u1 = (col + colspan) * 0.25 - m
    v0 = row_uv * 0.25 + m
    v1 = (row_uv + rowspan) * 0.25 - m
    return (u0, u1), (v0, v1)


def tile_px_slice(col, row_uv, colspan=1, rowspan=1, N=1024):
    tile = N // 4
    x0 = col * tile
    x1 = (col + colspan) * tile
    # row_uv=3 -> y0=0..256; row_uv=0 -> y0=768..1024
    y0 = (4 - (row_uv + rowspan)) * tile
    y1 = (4 - row_uv) * tile
    return slice(y0, y1), slice(x0, x1)


# ==============================================================================
# 1. Toy Textures: tex_tsundere_toy.png (1024x1024) & nrm_tsundere_toy.png
# ==============================================================================

def build_toy_textures():
    N = 1024
    rgb = np.zeros((N, N, 3), dtype=np.float32)
    hgt = np.zeros((N, N), dtype=np.float32)

    # Base warm sakura plush fleece across entire 1024x1024 canvas (ZERO #000000 pixels anywhere!)
    yy = (np.arange(N, dtype=np.float32)[:, None] + 0.5) / N
    xx = (np.arange(N, dtype=np.float32)[None, :] + 0.5) / N
    tau = 2.0 * math.pi

    # Tactile minky plush micro-weave heightmap
    weave = (
        0.35 * np.sin(tau * 128.0 * xx) * np.cos(tau * 128.0 * yy)
        + 0.25 * np.sin(tau * 210.0 * (xx + 0.6 * yy))
        + 0.20 * np.cos(tau * 290.0 * (yy - 0.5 * xx))
    )
    weave01 = weave * 0.5 + 0.5
    rgb[:] = lerp_rgb(hex_rgb("#FF8AB6"), hex_rgb("#EE5490"), np.clip(yy, 0.0, 1.0)) * (0.965 + 0.055 * weave01[..., None])
    hgt[:] = 0.50 + 0.09 * weave

    # --- Hero 512x512 Tile (cols 0..1, rows 2..3): Embroidered Plushie Front Face & Tummy ---
    sy, sx = tile_px_slice(0, 2, colspan=2, rowspan=2, N=N)
    H2, W2 = 512, 512
    # Local coords u_f in [-1..1] (left..right on viewer screen), v_f in [-1..1] (bottom..top)
    uf = ((np.arange(W2, dtype=np.float32)[None, :] + 0.5) / W2) * 2.0 - 1.0
    vf = 1.0 - ((np.arange(H2, dtype=np.float32)[:, None] + 0.5) / H2) * 2.0
    sub_w = weave01[sy, sx]

    # Soft spherical plush gradient from sakura-cream crown (+vf) to strawberry mid to berry-rose bottom (-vf)
    t_vert = np.clip((vf + 1.0) * 0.5, 0.0, 1.0)
    face_bg = np.where(
        (t_vert > 0.5)[..., None],
        lerp_rgb(hex_rgb("#FF7EB0"), hex_rgb("#FFC2DA"), (t_vert - 0.5) * 2.0),
        lerp_rgb(hex_rgb("#D93878"), hex_rgb("#FF7EB0"), t_vert * 2.0),
    )
    face_bg = face_bg * (0.96 + 0.06 * sub_w[..., None])
    face_h = hgt[sy, sx].copy()

    # Cute lighter cream-pink plush tummy oval at lower front (uf ~ 0, vf ~ -0.52)
    d_tummy = np.sqrt((uf / 0.48) ** 2 + ((vf + 0.54) / 0.32) ** 2)
    tummy_m = smoothstep(1.02, 0.72, d_tummy)
    face_bg = lerp_rgb(face_bg, hex_rgb("#FFE6F0") * (0.96 + 0.05 * sub_w[..., None]), tummy_m * 0.85)
    # Stitched tummy seam ring
    tummy_stitch_ring = np.exp(-(((d_tummy - 0.88) / 0.022) ** 2))
    ang_t = np.arctan2(vf + 0.54, uf)
    dash_t = smoothstep(0.15, 0.55, np.sin(ang_t * 26.0))
    face_bg = lerp_rgb(face_bg, hex_rgb("#FFF7FB"), tummy_stitch_ring * dash_t * 0.75)
    face_h += 0.14 * tummy_stitch_ring * dash_t - 0.08 * np.exp(-(((d_tummy - 0.88) / 0.035) ** 2))

    # Airbrushed rosy cheek blush ovals + embroidered /// crimson blush stitches
    for side in (-1.0, 1.0):
        cx_b, cy_b = side * 0.44, -0.06
        db = np.sqrt(((uf - cx_b) / 0.23) ** 2 + ((vf - cy_b) / 0.13) ** 2)
        blush_oval = smoothstep(1.10, 0.15, db)
        face_bg = lerp_rgb(face_bg, hex_rgb("#FF3678"), blush_oval * 0.62)
        for k_h in (-1, 0, 1):
            hx0 = cx_b + k_h * 0.070
            hy0 = cy_b
            d_hash = seg_dist(uf, vf, hx0 - 0.022, hy0 - 0.048, hx0 + 0.022, hy0 + 0.048)
            st_m = smoothstep(0.017, 0.008, d_hash)
            face_bg = lerp_rgb(face_bg, hex_rgb("#BD0B48"), st_m * 0.92)
            face_h += 0.18 * st_m

    # Embroidered Grumpy-Cute Tsundere Anime Eyes (> _ < / bold winged lashes + ruby iris + starlight stitch!)
    for side in (-1.0, 1.0):
        ex, ey = side * 0.36, 0.14
        # Ruby-plum embroidered plush eye oval
        de = np.sqrt(((uf - ex) / 0.125) ** 2 + ((vf - ey) / 0.135) ** 2)
        # Angled tsundere upper eyelid cut (slopes inward toward nose so she glares cutely!)
        brow_line = (ey + 0.055) + (-side * (uf - ex)) * 0.48
        below_brow = smoothstep(brow_line + 0.015, brow_line - 0.018, vf)
        eye_mask = smoothstep(1.03, 0.90, de) * below_brow

        # Inner iris gradient (deep berry top -> bright ruby-orchid bottom)
        iris_t = np.clip((ey + 0.11 - vf) / 0.22, 0.0, 1.0)
        iris_col = lerp_rgb(hex_rgb("#3D0822"), hex_rgb("#E82574"), iris_t ** 1.1)
        # Darker pupil center
        dp = np.sqrt(((uf - ex * 0.97) / 0.062) ** 2 + ((vf - (ey - 0.01)) / 0.072) ** 2)
        iris_col = lerp_rgb(iris_col, hex_rgb("#240313"), smoothstep(1.0, 0.45, dp) * 0.80)
        face_bg = lerp_rgb(face_bg, iris_col, eye_mask)
        face_h += 0.16 * eye_mask

        # Dark berry satin-stitch eye border + winged outer cat-lash
        rim_e = smoothstep(1.06, 0.96, de) * smoothstep(0.76, 0.90, de) * below_brow
        d_lash = seg_dist(uf, vf, ex - side * 0.125, ey - 0.005, ex + side * 0.165, ey + 0.125)
        d_wing = seg_dist(uf, vf, ex + side * 0.120, ey + 0.090, ex + side * 0.195, ey + 0.135)
        lash_m = np.maximum(rim_e, smoothstep(0.030, 0.015, np.minimum(d_lash, d_wing)))
        face_bg = lerp_rgb(face_bg, hex_rgb("#260414"), lash_m)
        face_h += 0.24 * lash_m

        # Expressive angled tsundere eyebrow stitch above eye
        d_eb = seg_dist(uf, vf, ex - side * 0.11, ey + 0.135, ex + side * 0.13, ey + 0.225)
        eb_m = smoothstep(0.024, 0.011, d_eb)
        face_bg = lerp_rgb(face_bg, hex_rgb("#36061C"), eb_m)
        face_h += 0.22 * eb_m

        # Crisp white embroidered catchlight dot + secondary tiny dot
        dc1 = np.hypot(uf - (ex - side * 0.038), vf - (ey + 0.028))
        dc2 = np.hypot(uf - (ex + side * 0.042), vf - (ey - 0.052))
        cl_m = np.maximum(smoothstep(0.038, 0.024, dc1), smoothstep(0.020, 0.011, dc2)) * eye_mask
        face_bg = lerp_rgb(face_bg, hex_rgb("#FFFFFF"), cl_m)
        face_h += 0.14 * cl_m

    # Cute Embroidered Cat-Pout 'ω' Mouth + Tiny White Felt Fang!
    # Left & right 'ω' semi-arcs centered at (-0.068, -0.05) and (+0.068, -0.05)
    my = -0.075
    dl_w = np.abs(np.hypot(uf + 0.066, (vf - my) * 1.15) - 0.066)
    dr_w = np.abs(np.hypot(uf - 0.066, (vf - my) * 1.15) - 0.066)
    w_arc = np.minimum(dl_w, dr_w)
    w_mask = smoothstep(0.021, 0.009, w_arc) * smoothstep(my + 0.015, my - 0.015, vf) * smoothstep(0.165, 0.135, np.abs(uf))

    # Tiny white cute fang tucked under right side of 'ω' pout (strictly bounded between my - 0.010 and my - 0.068!)
    fang_top = smoothstep(my - 0.006, my - 0.016, vf)
    fang_bot = smoothstep(my - 0.072, my - 0.060, vf)
    fang_y = fang_top * fang_bot
    t_fang = np.clip((my - 0.010 - vf) / 0.058, 0.0, 1.0)
    fang_w = np.maximum(0.002, 0.022 * (1.0 - t_fang))
    fang_m = smoothstep(fang_w + 0.006, fang_w - 0.003, np.abs(uf - 0.076)) * fang_y
    face_bg = lerp_rgb(face_bg, hex_rgb("#FFFDF8"), fang_m)
    face_bg = lerp_rgb(face_bg, hex_rgb("#3B061D"), w_mask)
    face_h += 0.24 * w_mask + 0.18 * fang_m

    # Vertical top-forehead plushie stitch seam (vf > 0.42)
    seam_x = smoothstep(0.014, 0.004, np.abs(uf)) * smoothstep(0.42, 0.55, vf)
    cross_ticks = smoothstep(0.012, 0.004, np.abs(((vf * 18.0) % 1.0) - 0.5) * 0.08) * smoothstep(0.038, 0.018, np.abs(uf)) * smoothstep(0.46, 0.56, vf)
    face_bg = lerp_rgb(face_bg, hex_rgb("#C92E6C"), seam_x * 0.75)
    face_bg = lerp_rgb(face_bg, hex_rgb("#FFEAF2"), cross_ticks * 0.85)
    face_h += -0.18 * seam_x + 0.18 * cross_ticks

    rgb[sy, sx] = np.clip(face_bg, 0.02, 1.0)
    hgt[sy, sx] = face_h

    # --- Tile (2, 3): Back & Side Minky Fleece with Center Plushie Seam ---
    sy, sx = tile_px_slice(2, 3, N=N)
    T = 256
    tu = ((np.arange(T, dtype=np.float32)[None, :] + 0.5) / T) * 2.0 - 1.0
    tv = 1.0 - ((np.arange(T, dtype=np.float32)[:, None] + 0.5) / T) * 2.0
    tw = weave01[sy, sx]
    back_col = lerp_rgb(hex_rgb("#DF4280"), hex_rgb("#FFB0CE"), np.clip((tv + 1.0) * 0.5, 0.0, 1.0)) * (0.96 + 0.06 * tw[..., None])
    bseam = smoothstep(0.025, 0.008, np.abs(tu))
    bticks = smoothstep(0.32, 0.08, np.abs(((tv * 11.0) % 1.0) - 0.5)) * smoothstep(0.075, 0.030, np.abs(tu))
    back_col = lerp_rgb(back_col, hex_rgb("#B8225E"), bseam * 0.7)
    back_col = lerp_rgb(back_col, hex_rgb("#FFE8F2"), bticks * 0.8)
    rgb[sy, sx] = back_col
    hgt[sy, sx] += -0.18 * bseam + 0.18 * bticks

    # --- Tile (3, 3): Plush Twin-Tail Curls & Ahoge Ombre Quilted Fleece ---
    sy, sx = tile_px_slice(3, 3, N=N)
    tv01 = np.clip((tv + 1.0) * 0.5, 0.0, 1.0)  # 1=root, 0=tip
    hair_c = np.where(
        (tv01 > 0.45)[..., None],
        lerp_rgb(hex_rgb("#EC3B80"), hex_rgb("#FFA2C6"), (tv01 - 0.45) / 0.55),
        lerp_rgb(hex_rgb("#9E1252"), hex_rgb("#EC3B80"), tv01 / 0.45),
    )
    rib_wave = 0.5 + 0.5 * np.sin(tau * 6.0 * (tu * 0.5 + 0.5))
    hair_c = hair_c * (0.93 + 0.10 * rib_wave[..., None]) * (0.96 + 0.05 * weave01[sy, sx][..., None])
    rgb[sy, sx] = np.clip(hair_c, 0.03, 1.0)
    hgt[sy, sx] += 0.14 * rib_wave

    # --- Tile (2, 2): Crimson Velvet Plush Bows with White Piping Stitch ---
    sy, sx = tile_px_slice(2, 2, N=N)
    vel = lerp_rgb(hex_rgb("#9E0B2B"), hex_rgb("#E31946"), 0.35 + 0.65 * (0.5 + 0.5 * np.cos(tu * math.pi)))
    piping = smoothstep(0.76, 0.84, np.abs(tv)) * smoothstep(0.94, 0.86, np.abs(tv))
    stitch_d = smoothstep(0.28, 0.08, np.abs(((tu * 9.0) % 1.0) - 0.5)) * smoothstep(0.68, 0.74, np.abs(tv)) * smoothstep(0.80, 0.74, np.abs(tv))
    vel = lerp_rgb(vel, hex_rgb("#FFF7FA"), np.maximum(piping * 0.85, stitch_d * 0.90))
    rgb[sy, sx] = vel * (0.96 + 0.05 * weave01[sy, sx][..., None])
    hgt[sy, sx] += 0.18 * np.maximum(piping, stitch_d)

    # --- Tile (3, 2): Brushed Golden Brass Neck Bell ---
    sy, sx = tile_px_slice(3, 2, N=N)
    rad_g = np.hypot(tu * 0.7, tv * 0.7)
    gold_c = lerp_rgb(hex_rgb("#FFE98A"), hex_rgb("#C97C0C"), np.clip(rad_g, 0.0, 1.0))
    slit = smoothstep(0.05, 0.02, np.abs(tv + 0.22)) * smoothstep(0.45, 0.32, np.abs(tu))
    hole = smoothstep(0.11, 0.07, np.hypot(tu, tv + 0.22))
    bell_cut = np.maximum(slit, hole)
    gold_c = lerp_rgb(gold_c, hex_rgb("#5E3204"), bell_cut * 0.9)
    rgb[sy, sx] = gold_c
    hgt[sy, sx] += -0.28 * bell_cut

    # --- Tile (0, 1): Stubby Plush Paw with Rose Toe-Bean Pad ---
    sy, sx = tile_px_slice(0, 1, N=N)
    paw_c = hex_rgb("#FFA4C6") * (0.96 + 0.05 * weave01[sy, sx][..., None])
    bean_main = smoothstep(0.36, 0.28, np.hypot(tu * 0.95, (tv + 0.08) * 1.25))
    bean1 = smoothstep(0.15, 0.10, np.hypot(tu + 0.24, tv - 0.22))
    bean2 = smoothstep(0.15, 0.10, np.hypot(tu, tv - 0.28))
    bean3 = smoothstep(0.15, 0.10, np.hypot(tu - 0.24, tv - 0.22))
    beans = np.maximum(np.maximum(bean_main, bean1), np.maximum(bean2, bean3))
    paw_c = lerp_rgb(paw_c, hex_rgb("#E83A7A"), beans * 0.88)
    rgb[sy, sx] = paw_c
    hgt[sy, sx] += 0.20 * beans

    # --- Tile (1, 1): Woven Cream Satin Tush-Tag with Crimson Heart ---
    sy, sx = tile_px_slice(1, 1, N=N)
    tag_c = hex_rgb("#FFF8EE") * (0.97 + 0.04 * np.sin(tau * 32.0 * tv)[..., None])
    # Little heart motif in center of tag
    hx_t = tu * 2.4
    hy_t = tv * 2.4 + 0.25
    heart_eq = (hx_t * hx_t + hy_t * hy_t - 0.45) ** 3 - (hx_t * hx_t) * (hy_t ** 3)
    h_mark = smoothstep(0.04, -0.02, heart_eq)
    border_t = smoothstep(0.58, 0.64, np.maximum(np.abs(tu), np.abs(tv))) * smoothstep(0.72, 0.66, np.maximum(np.abs(tu), np.abs(tv)))
    tag_c = lerp_rgb(tag_c, hex_rgb("#D91848"), np.maximum(h_mark, border_t * 0.85))
    rgb[sy, sx] = tag_c
    hgt[sy, sx] += 0.12 * h_mark

    out_rgba = np.concatenate(
        [np.clip(rgb * 255.0, 4.0, 255.0).astype(np.uint8), np.full((N, N, 1), 255, dtype=np.uint8)],
        axis=-1,
    )
    tex_path = os.path.join(ASSETS_DIR, "tex_tsundere_toy.png")
    nrm_path = os.path.join(ASSETS_DIR, "nrm_tsundere_toy.png")
    save_rgba_png(tex_path, out_rgba)
    height_to_normal_png(hgt, strength=3.4, out_path=nrm_path)
    print(f"Saved {tex_path} & {nrm_path} (min RGB byte={int(out_rgba[..., :3].min())} > 0 -> zero #000000!)")
    return tex_path, nrm_path


# ==============================================================================
# 2. 16-Tile Shaded Material & Decal Atlas: tex_absurd_props.png (1024x1024)
# ==============================================================================

def build_absurd_props_atlas():
    N = 1024
    T = 256
    rgb = np.full((N, N, 3), 0.5, dtype=np.float32)

    tu = ((np.arange(T, dtype=np.float32)[None, :] + 0.5) / T) * 2.0 - 1.0
    tv = 1.0 - ((np.arange(T, dtype=np.float32)[:, None] + 0.5) / T) * 2.0
    u01 = (tu + 1.0) * 0.5
    v01 = (tv + 1.0) * 0.5
    tau = 2.0 * math.pi

    def put(col, row_uv, tile_rgb):
        sy, sx = tile_px_slice(col, row_uv, N=N)
        rgb[sy, sx] = np.clip(tile_rgb, 0.04, 1.0)

    # (0, 3) Airliner Sakura-Cream Fuselage + Crimson Cheatline + Glossy Cabin Windows
    fuse = lerp_rgb(hex_rgb("#E8D6DF"), hex_rgb("#FFF8FB"), smoothstep(-0.85, 0.65, tv))
    stripe_red = smoothstep(0.14, 0.09, np.abs(tv + 0.14))
    stripe_gold = smoothstep(0.035, 0.015, np.abs(tv + 0.01))
    fuse = lerp_rgb(fuse, hex_rgb("#D61442"), stripe_red)
    fuse = lerp_rgb(fuse, hex_rgb("#FFD046"), stripe_gold)
    for wx in (-0.52, -0.26, 0.0, 0.26, 0.52):
        dw = np.sqrt(((tu - wx) / 0.075) ** 2 + ((tv - 0.19) / 0.105) ** 2)
        win_rim = smoothstep(1.18, 0.98, dw)
        win_in = smoothstep(0.95, 0.78, dw)
        fuse = lerp_rgb(fuse, hex_rgb("#8A96AD"), win_rim)
        win_glass = lerp_rgb(hex_rgb("#164E9E"), hex_rgb("#78E8FF"), np.clip((tv - 0.10) * 5.0 + (tu - wx) * 3.0, 0.0, 1.0))
        fuse = lerp_rgb(fuse, win_glass, win_in)
    put(0, 3, fuse)

    # (1, 3) Crimson Lacquer & Gold Trim (Wings, Mallet Barrel, Ribbon Accents)
    crim = lerp_rgb(hex_rgb("#940B2A"), hex_rgb("#E61948"), 0.35 + 0.65 * np.clip(0.5 + 0.5 * np.cos(tv * 2.2), 0.0, 1.0))
    gband = np.maximum(smoothstep(0.07, 0.03, np.abs(tv - 0.52)), smoothstep(0.07, 0.03, np.abs(tv + 0.52)))
    crim = lerp_rgb(crim, hex_rgb("#FFD44D"), gband * 0.92)
    put(1, 3, crim)

    # (2, 3) Glossy Cyan-Sapphire Cockpit Canopy / UFO Glass Dome
    rad = np.hypot(tu, tv)
    glass = lerp_rgb(hex_rgb("#12489C"), hex_rgb("#4EE4FF"), smoothstep(1.1, 0.05, rad))
    glint = smoothstep(0.22, 0.04, np.abs((tu + tv) - 0.32)) * smoothstep(0.85, 0.25, rad)
    glass = lerp_rgb(glass, hex_rgb("#ECFFFF"), glint * 0.78)
    put(2, 3, glass)

    # (3, 3) Brushed Dark Gunmetal Steel / Tires / Tank Tracks (min #222633, NEVER #000000!)
    ribs = 0.5 + 0.5 * np.sin(tau * 10.0 * u01)
    gun = lerp_rgb(hex_rgb("#222734"), hex_rgb("#4E576E"), 0.25 + 0.55 * ribs + 0.20 * v01)
    put(3, 3, gun)

    # (0, 2) Comic Anime Fireball & Smoke Puff Gradient (v=1 hot core yellow -> orange -> smoky crimson-ash)
    fire_t = np.clip(0.55 * v01 + 0.45 * (1.0 - np.clip(np.hypot(tu, tv) * 0.72, 0.0, 1.0)), 0.0, 1.0)
    fire = np.where(
        (fire_t > 0.55)[..., None],
        lerp_rgb(hex_rgb("#FF7A14"), hex_rgb("#FFF7A8"), (fire_t - 0.55) / 0.45),
        lerp_rgb(hex_rgb("#782838"), hex_rgb("#FF7A14"), fire_t / 0.55),
    )
    put(0, 2, fire)

    # (1, 2) Chibi Cosplay Tank Olive-Steel Armor + Sakura Star Insignia
    armor = lerp_rgb(hex_rgb("#46543E"), hex_rgb("#6F8262"), 0.35 + 0.65 * v01)
    panel = smoothstep(0.03, 0.01, np.minimum(np.abs(np.abs(tu) - 0.58), np.abs(np.abs(tv) - 0.58)))
    armor = lerp_rgb(armor, hex_rgb("#35402E"), panel * 0.65)
    # Cute 5-point sakura star insignia in center
    ang_s = np.arctan2(tu, tv)
    r_star = 0.21 + 0.09 * np.cos(5.0 * ang_s)
    star_m = smoothstep(r_star + 0.02, r_star - 0.02, np.hypot(tu, tv))
    armor = lerp_rgb(armor, hex_rgb("#FF78AE"), star_m * 0.90)
    put(1, 2, armor)

    # (2, 2) Varnished Mahogany Captain's Ship Woodgrain
    grain = 0.5 + 0.5 * np.sin(tau * (7.0 * v01 + 0.08 * np.sin(tau * 3.0 * u01)))
    wood = lerp_rgb(hex_rgb("#54240E"), hex_rgb("#9C4E22"), 0.25 + 0.75 * grain)
    put(2, 2, wood)

    # (3, 2) Gleaming Polished Brass / Alto Saxophone Gold
    spec = np.exp(-(((tu * 0.7 + tv * 0.4 - 0.1) / 0.42) ** 2))
    brass = lerp_rgb(hex_rgb("#A6630A"), hex_rgb("#FFD84D"), 0.35 + 0.65 * v01)
    brass = lerp_rgb(brass, hex_rgb("#FFF8CC"), spec * 0.65)
    put(3, 2, brass)

    # (0, 1) Piko-Piko Hammer End-Cap Yellow & Crimson Star Target
    rc = np.hypot(tu, tv)
    ring_w = 0.5 + 0.5 * np.cos(rc * math.pi * 4.5)
    target = lerp_rgb(hex_rgb("#E01848"), hex_rgb("#FFE14D"), smoothstep(0.35, 0.65, ring_w))
    st_r = 0.26 + 0.12 * np.cos(5.0 * np.arctan2(tu, tv))
    target = lerp_rgb(target, hex_rgb("#FFF8B8"), smoothstep(st_r + 0.02, st_r - 0.02, rc))
    put(0, 1, target)

    # (1, 1) Brushed Aerospace Silver-Chrome (UFO Saucer & Scooter Stem)
    seams = smoothstep(0.025, 0.008, np.abs(((u01 * 6.0) % 1.0) - 0.5) * 0.2)
    chrome = lerp_rgb(hex_rgb("#7C8FA8"), hex_rgb("#ECF4FC"), 0.3 + 0.7 * np.clip(0.5 + 0.5 * np.sin(tu * 2.6 + tv * 1.4), 0.0, 1.0))
    chrome = lerp_rgb(chrome, hex_rgb("#5A6B82"), seams * 0.45)
    put(1, 1, chrome)

    # (2, 1) Glowing Neon Alien Cyan-Mint UFO Beam & Rim Bulbs
    rings = 0.5 + 0.5 * np.sin(tau * 9.0 * v01)
    beam = lerp_rgb(hex_rgb("#12A8E8"), hex_rgb("#96FFF2"), 0.35 + 0.65 * rings)
    put(2, 1, beam)

    # (3, 1) JoJo Menacing 'ゴ' Royal Purple-to-Neon-Magenta Manga Ink Gradient
    halftone = 0.5 + 0.5 * (np.sin(tau * 22.0 * u01) * np.sin(tau * 22.0 * v01))
    jojo = lerp_rgb(hex_rgb("#4A0B82"), hex_rgb("#EB1E9E"), np.clip(0.65 * v01 + 0.35 * u01, 0.0, 1.0))
    jojo = lerp_rgb(jojo, hex_rgb("#FF8CE0"), smoothstep(0.55, 0.85, halftone) * 0.28)
    put(3, 1, jojo)

    # (0, 0) Retro Mechanical Alarm Clock Dial (Cream Face, 12 Hour Ticks, Hands!)
    rc_d = np.hypot(tu, tv)
    dial = lerp_rgb(hex_rgb("#FFFDF2"), hex_rgb("#F2E6CE"), np.clip(rc_d * 0.8, 0.0, 1.0))
    # Outer brass bezel at r > 0.62 (still dilated all the way to tile border so 0 dark bleed!)
    dial = lerp_rgb(dial, hex_rgb("#E3A82B"), smoothstep(0.58, 0.63, rc_d))
    # 12 radial hour tick marks inside r in [0.43..0.54]
    for h_i in range(12):
        ang_h = h_i * (tau / 12.0)
        sx_h, sy_h = math.sin(ang_h), math.cos(ang_h)
        r_in = 0.41 if (h_i % 3 == 0) else 0.45
        w_tk = 0.024 if (h_i % 3 == 0) else 0.014
        dtk = seg_dist(tu, tv, sx_h * r_in, sy_h * r_in, sx_h * 0.53, sy_h * 0.53)
        dial = lerp_rgb(dial, hex_rgb("#1F2438"), smoothstep(w_tk, w_tk * 0.45, dtk))
    # Crisp printed minute hand (pointing 10:10 style -> +2 o'clock) & hour hand (10 o'clock) + red alarm hand
    d_hr = seg_dist(tu, tv, 0.0, 0.0, -0.23, 0.15)
    d_mn = seg_dist(tu, tv, 0.0, 0.0, 0.28, 0.25)
    d_al = seg_dist(tu, tv, 0.0, 0.0, 0.05, -0.34)
    dial = lerp_rgb(dial, hex_rgb("#D91E3E"), smoothstep(0.012, 0.005, d_al))
    dial = lerp_rgb(dial, hex_rgb("#1C2033"), np.maximum(smoothstep(0.026, 0.012, d_hr), smoothstep(0.020, 0.009, d_mn)))
    dial = lerp_rgb(dial, hex_rgb("#D4941A"), smoothstep(0.055, 0.038, rc_d))
    put(0, 0, dial)

    # (1, 0) Glossy Strawberry-Coral Retro Enamel (Scooter Deck & Alarm Clock Shell)
    enam = lerp_rgb(hex_rgb("#C92056"), hex_rgb("#FF6E9C"), 0.25 + 0.75 * v01)
    enam = lerp_rgb(enam, hex_rgb("#FFDCE8"), np.exp(-(((tv - 0.35) / 0.16) ** 2)) * 0.42)
    put(1, 0, enam)

    # (2, 0) Warm Turned Maple Wood (Bonk Hammer Shaft)
    mgrain = 0.5 + 0.5 * np.sin(tau * (9.0 * u01 + 0.06 * np.cos(tau * 2.0 * v01)))
    maple = lerp_rgb(hex_rgb("#A66F38"), hex_rgb("#E3B278"), 0.3 + 0.7 * mgrain)
    put(2, 0, maple)

    # (3, 0) Airline Tailfin Heart Emblem & Warm Golden Headlamp Glow
    emblem = lerp_rgb(hex_rgb("#FFE8F0"), hex_rgb("#FFF9FC"), v01)
    hx_e = tu * 2.1
    hy_e = tv * 2.1 + 0.22
    heq = (hx_e * hx_e + hy_e * hy_e - 0.42) ** 3 - (hx_e * hx_e) * (hy_e ** 3)
    emblem = lerp_rgb(emblem, hex_rgb("#D91648"), smoothstep(0.03, -0.02, heq))
    put(3, 0, emblem)

    out_rgba = np.concatenate(
        [np.clip(rgb * 255.0, 8.0, 255.0).astype(np.uint8), np.full((N, N, 1), 255, dtype=np.uint8)],
        axis=-1,
    )
    out_path = os.path.join(ASSETS_DIR, "tex_absurd_props.png")
    save_rgba_png(out_path, out_rgba)
    print(f"Saved {out_path} (min RGB byte={int(out_rgba[..., :3].min())} > 0 -> zero #000000!)")
    return out_path


# ==============================================================================
# Coordinate Conversion, Watertight Manifold Geometry Primitives & CSM1 Export
# ==============================================================================

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def u2b(v):
    """Unity (X_right, Y_up, Z_fwd) -> Blender Z-up (X, -Z, Y)."""
    return Vector((float(v[0]), float(-v[2]), float(v[1])))


def b2u(v):
    """Blender Z-up (bx, by, bz) -> Unity Y-up (bx, bz, -by)."""
    return (float(v[0]), float(v[2]), float(-v[1]))


def eval_catmull_rom(pts, n_samples):
    p = [pts[0]] + list(pts) + [pts[-1]]
    out, tans = [], []
    segs = len(pts) - 1
    for s in range(n_samples):
        u_tot = (s / max(1, n_samples - 1)) * segs
        idx = min(segs - 1, int(u_tot))
        t = u_tot - idx
        p0, p1, p2, p3 = p[idx], p[idx + 1], p[idx + 2], p[idx + 3]
        t2, t3 = t * t, t * t * t
        pos = 0.5 * ((2.0 * p1) + (-p0 + p2) * t + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2 + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3)
        tan = 0.5 * ((-p0 + p2) + 2.0 * (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t + 3.0 * (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t2)
        if tan.length < 1e-6:
            tan = p2 - p1
        out.append(pos)
        tans.append(tan.normalized())
    return out, tans


def circle_prof(n_seg=20):
    return [(math.cos(2.0 * math.pi * j / n_seg), math.sin(2.0 * math.pi * j / n_seg)) for j in range(n_seg)]


def superellipse_prof(n_seg=20, power=1.6):
    exp = 2.0 / power
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        ca, sa = math.cos(a), math.sin(a)
        pts.append((math.copysign(abs(ca) ** exp, ca), math.copysign(abs(sa) ** exp, sa)))
    return pts


def drill_prof(n_seg=24, lobes=4, depth=0.14):
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        r = 1.0 + depth * (math.cos(lobes * a) - 0.25 * math.cos(2.0 * lobes * a))
        pts.append((r * math.cos(a), r * math.sin(a)))
    return pts


def airfoil_prof(n_seg=20, camber=0.06):
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        x = math.cos(a)  # +1 leading edge, -1 trailing edge
        thick = 0.55 + 0.45 * (0.5 * (x + 1.0)) ** 0.5
        y = math.sin(a) * thick + camber * (1.0 - x * x)
        pts.append((x, y))
    return pts


def add_closed_tube_u(
    bm,
    uv_layer,
    centers_u,
    radii_xy,
    profile_Or_list,
    tile=(0, 3),
    colspan=1,
    rowspan=1,
    up_hint_u=(0.0, 1.0, 0.0),
    twists=None,
    tip_ext=0.004,
    smooth=True,
    end_tile=None,
):
    """100% watertight manifold tube along Unity-space centers_u, UV-mapped inside padded tile box."""
    n_rings = len(centers_u)
    profs = profile_Or_list if isinstance(profile_Or_list[0], list) else [profile_Or_list] * n_rings
    n_seg = len(profs[0])
    u_rng, v_rng = tile_uv_box(tile[0], tile[1], colspan=colspan, rowspan=rowspan)

    centers_b = [u2b(c) for c in centers_u]
    tans_b = []
    for i in range(n_rings):
        i0 = max(0, i - 1)
        i1 = min(n_rings - 1, i + 1)
        tg = centers_b[i1] - centers_b[i0]
        tans_b.append(tg.normalized() if tg.length > 1e-7 else Vector((0, 0, 1)))

    prev_n = u2b(up_hint_u).normalized()
    rings = []
    for i in range(n_rings):
        c = centers_b[i]
        t = tans_b[i]
        n = prev_n - t * prev_n.dot(t)
        if n.length < 1e-5:
            alt = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = alt - t * alt.dot(t)
        n.normalize()
        b = t.cross(n).normalized()
        prev_n = n

        tw = twists[i] if twists is not None else 0.0
        ct, st = math.cos(tw), math.sin(tw)
        nr = n * ct + b * st
        br = -n * st + b * ct

        rx, ry = radii_xy[i]
        prof = profs[i]
        rv = []
        for j in range(n_seg):
            px, py = prof[j]
            rv.append(bm.verts.new(c + nr * (px * rx) + br * (py * ry)))
        rings.append(rv)

    def u_at(j):
        return u_rng[0] + (u_rng[1] - u_rng[0]) * (j / float(n_seg))

    def v_at(i):
        return v_rng[0] + (v_rng[1] - v_rng[0]) * (i / max(1, n_rings - 1))

    for i in range(n_rings - 1):
        r0, r1 = rings[i], rings[i + 1]
        w0, w1 = v_at(i), v_at(i + 1)
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = smooth
            for lp, uv in zip(f.loops, [(u_at(j), w0), (u_at(j + 1), w0), (u_at(j + 1), w1), (u_at(j), w1)]):
                lp[uv_layer].uv = uv

    # Start & end caps (optionally mapped radially onto end_tile, e.g. clock face or hammer bullseye!)
    for is_end in (False, True):
        ring = rings[-1] if is_end else rings[0]
        c_pos = centers_b[-1] + tans_b[-1] * tip_ext if is_end else centers_b[0] - tans_b[0] * tip_ext
        vc = bm.verts.new(c_pos)
        if end_tile is not None:
            eu, ev = tile_uv_box(end_tile[0], end_tile[1])
            cu, cv = 0.5 * (eu[0] + eu[1]), 0.5 * (ev[0] + ev[1])
            ru, rv_rad = 0.48 * (eu[1] - eu[0]), 0.48 * (ev[1] - ev[0])
            for j in range(n_seg):
                jn = (j + 1) % n_seg
                a0 = 2.0 * math.pi * (j / n_seg)
                a1 = 2.0 * math.pi * (jn / n_seg)
                verts_f = (ring[j], ring[jn], vc) if is_end else (ring[jn], ring[j], vc)
                uvs_f = (
                    [(cu + ru * math.cos(a0), cv + rv_rad * math.sin(a0)), (cu + ru * math.cos(a1), cv + rv_rad * math.sin(a1)), (cu, cv)]
                    if is_end
                    else [(cu + ru * math.cos(a1), cv + rv_rad * math.sin(a1)), (cu + ru * math.cos(a0), cv + rv_rad * math.sin(a0)), (cu, cv)]
                )
                f = bm.faces.new(verts_f)
                f.smooth = smooth
                for lp, uv in zip(f.loops, uvs_f):
                    lp[uv_layer].uv = uv
        else:
            w_cap = v_rng[1] if is_end else v_rng[0]
            for j in range(n_seg):
                jn = (j + 1) % n_seg
                u0, u1 = u_at(j), u_at(j + 1)
                verts_f = (ring[j], ring[jn], vc) if is_end else (ring[jn], ring[j], vc)
                uvs_f = [(u0, w_cap), (u1, w_cap), (0.5 * (u0 + u1), w_cap)] if is_end else [(u1, w_cap), (u0, w_cap), (0.5 * (u0 + u1), w_cap)]
                f = bm.faces.new(verts_f)
                f.smooth = smooth
                for lp, uv in zip(f.loops, uvs_f):
                    lp[uv_layer].uv = uv


def add_closed_torus_u(bm, uv_layer, center_u, normal_u, major_r, minor_rx, minor_ry, n_maj=28, n_min=14, tile=(2, 2)):
    """Watertight manifold closed torus ring in Unity space."""
    nrm = Vector(normal_u).normalized()
    ref = Vector((0, 1, 0)) if abs(nrm.y) < 0.9 else Vector((1, 0, 0))
    ax1 = ref.cross(nrm).normalized()
    ax2 = nrm.cross(ax1).normalized()
    cu = Vector(center_u)
    u_rng, v_rng = tile_uv_box(tile[0], tile[1])

    rings = []
    for i in range(n_maj):
        ph = 2.0 * math.pi * (i / n_maj)
        radial = ax1 * math.cos(ph) + ax2 * math.sin(ph)
        rc = cu + radial * major_r
        ring = []
        for j in range(n_min):
            th = 2.0 * math.pi * (j / n_min)
            p_u = rc + radial * (math.cos(th) * minor_rx) + nrm * (math.sin(th) * minor_ry)
            ring.append(bm.verts.new(u2b(p_u)))
        rings.append(ring)

    for i in range(n_maj):
        inxt = (i + 1) % n_maj
        v0 = v_rng[0] + (v_rng[1] - v_rng[0]) * (i / n_maj)
        v1 = v_rng[0] + (v_rng[1] - v_rng[0]) * ((i + 1) / n_maj)
        for j in range(n_min):
            jn = (j + 1) % n_min
            u0 = u_rng[0] + (u_rng[1] - u_rng[0]) * (j / n_min)
            u1 = u_rng[0] + (u_rng[1] - u_rng[0]) * ((j + 1) / n_min)
            f = bm.faces.new((rings[i][j], rings[i][jn], rings[inxt][jn], rings[inxt][j]))
            f.smooth = True
            for lp, uv in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]):
                lp[uv_layer].uv = uv


def add_ellipsoid_u(bm, uv_layer, center_u, radii_u, rot_deg_u=(0.0, 0.0, 0.0), n_lat=14, n_lon=24, tile=(0, 2), flat_bottom=0.0):
    """Watertight manifold ellipsoid / super-cushion in Unity space."""
    cu = Vector(center_u)
    rx, ry, rz = radii_u
    rot = Euler(tuple(math.radians(a) for a in rot_deg_u), "XYZ").to_matrix()
    u_rng, v_rng = tile_uv_box(tile[0], tile[1])

    v_top = bm.verts.new(u2b(cu + rot @ Vector((0.0, ry, 0.0))))
    bot_y = -ry * (1.0 - flat_bottom)
    v_bot = bm.verts.new(u2b(cu + rot @ Vector((0.0, bot_y, 0.0))))

    rings = []
    for i in range(1, n_lat):
        th = math.pi * (i / n_lat)
        st, ct = math.sin(th), math.cos(th)
        ly = ry * ct
        if flat_bottom > 0.0 and ly < bot_y:
            ly = bot_y + 0.15 * (ly - bot_y)
        ring = []
        for j in range(n_lon):
            ph = 2.0 * math.pi * (j / n_lon)
            p_loc = Vector((rx * st * math.sin(ph), ly, rz * st * math.cos(ph)))
            ring.append(bm.verts.new(u2b(cu + rot @ p_loc)))
        rings.append(ring)

    def uv_ij(i_lat, j_lon):
        uu = u_rng[0] + (u_rng[1] - u_rng[0]) * (j_lon / float(n_lon))
        vv = v_rng[1] - (v_rng[1] - v_rng[0]) * (i_lat / float(n_lat))
        return (uu, vv)

    for j in range(n_lon):
        jn = (j + 1) % n_lon
        ft = bm.faces.new((v_top, rings[0][jn], rings[0][j]))
        ft.smooth = True
        for lp, uv in zip(ft.loops, [uv_ij(0, j + 0.5), uv_ij(1, j + 1), uv_ij(1, j)]):
            lp[uv_layer].uv = uv

        fb = bm.faces.new((v_bot, rings[-1][j], rings[-1][jn]))
        fb.smooth = True
        for lp, uv in zip(fb.loops, [uv_ij(n_lat, j + 0.5), uv_ij(n_lat - 1, j), uv_ij(n_lat - 1, j + 1)]):
            lp[uv_layer].uv = uv

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for j in range(n_lon):
            jn = (j + 1) % n_lon
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = True
            for lp, uv in zip(f.loops, [uv_ij(i + 1, j), uv_ij(i + 1, j + 1), uv_ij(i + 2, j + 1), uv_ij(i + 2, j)]):
                lp[uv_layer].uv = uv


def add_beveled_convex_extrusion_xy(bm, uv_layer, poly_xy, z_half, bevel=0.008, tile=(3, 1), xy_bounds=(-0.22, 0.22, -0.22, 0.22)):
    """Watertight beveled 3D extrusion of a convex 2D polygon in XY across [-z_half, +z_half] (for crisp 3D katakana strokes!)."""
    cx = sum(p[0] for p in poly_xy) / len(poly_xy)
    cy = sum(p[1] for p in poly_xy) / len(poly_xy)
    u_rng, v_rng = tile_uv_box(tile[0], tile[1])
    xmin, xmax, ymin, ymax = xy_bounds

    def map_uv(x, y):
        tx = max(0.0, min(1.0, (x - xmin) / max(1e-5, xmax - xmin)))
        ty = max(0.0, min(1.0, (y - ymin) / max(1e-5, ymax - ymin)))
        return (u_rng[0] + (u_rng[1] - u_rng[0]) * tx, v_rng[0] + (v_rng[1] - v_rng[0]) * ty)

    n = len(poly_xy)
    # 4 rings from -z_half (front to FaceCameraRotation -Z!) to +z_half
    ring_specs = [
        (-z_half, 0.86),
        (-z_half + bevel, 1.00),
        (+z_half - bevel, 1.00),
        (+z_half, 0.86),
    ]
    rings = []
    for zv, shrink in ring_specs:
        ring = []
        for px, py in poly_xy:
            sx = cx + (px - cx) * shrink
            sy = cy + (py - cy) * shrink
            ring.append((bm.verts.new(u2b((sx, sy, zv))), sx, sy))
        rings.append(ring)

    vf_c = bm.verts.new(u2b((cx, cy, -z_half - 0.002)))
    vb_c = bm.verts.new(u2b((cx, cy, +z_half + 0.002)))

    for j in range(n):
        jn = (j + 1) % n
        # Front cap (-Z)
        v0, x0, y0 = rings[0][j]
        v1, x1, y1 = rings[0][jn]
        ff = bm.faces.new((vf_c, v1, v0))
        ff.smooth = False
        for lp, uv in zip(ff.loops, [map_uv(cx, cy), map_uv(x1, y1), map_uv(x0, y0)]):
            lp[uv_layer].uv = uv

        # Back cap (+Z)
        w0, bx0, by0 = rings[-1][j]
        w1, bx1, by1 = rings[-1][jn]
        fb = bm.faces.new((vb_c, w0, w1))
        fb.smooth = False
        for lp, uv in zip(fb.loops, [map_uv(cx, cy), map_uv(bx0, by0), map_uv(bx1, by1)]):
            lp[uv_layer].uv = uv

        for r_i in range(len(rings) - 1):
            a0, ax0, ay0 = rings[r_i][j]
            a1, ax1, ay1 = rings[r_i][jn]
            b0, bx0_, by0_ = rings[r_i + 1][j]
            b1, bx1_, by1_ = rings[r_i + 1][jn]
            fs = bm.faces.new((a0, a1, b1, b0))
            fs.smooth = False
            for lp, uv in zip(fs.loops, [map_uv(ax0, ay0), map_uv(ax1, ay1), map_uv(bx1_, by1_), map_uv(bx0_, by0_)]):
                lp[uv_layer].uv = uv


def validate_bmesh(bm, name):
    """Assert 0 non-manifold edges, enforce positive signed volume per island, and report Unity bounds."""
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    bad_edges = [e for e in bm.edges if not e.is_manifold]
    if bad_edges:
        raise RuntimeError(f"{name}: {len(bad_edges)} non-manifold edges!")

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    visited = set()
    islands = 0
    for f in bm.faces:
        if f.index in visited:
            continue
        islands += 1
        comp = []
        stack = [f]
        visited.add(f.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf.index not in visited:
                        visited.add(nf.index)
                        stack.append(nf)
        vol6 = 0.0
        for cf in comp:
            lps = cf.loops
            p0 = lps[0].vert.co
            for k in range(1, len(lps) - 1):
                vol6 += p0.dot(lps[k].vert.co.cross(lps[k + 1].vert.co))
        if vol6 < 0.0:
            for cf in comp:
                cf.normal_flip()

    bm.normal_update()
    u_pts = [b2u(v.co) for v in bm.verts]
    xs = [p[0] for p in u_pts]
    ys = [p[1] for p in u_pts]
    zs = [p[2] for p in u_pts]
    print(
        f"Validated {name:24s}: verts={len(bm.verts):4d}, faces={len(bm.faces):4d}, islands={islands:2d}, "
        f"x=[{min(xs):+.3f},{max(xs):+.3f}] y=[{min(ys):+.3f},{max(ys):+.3f}] z=[{min(zs):+.3f},{max(zs):+.3f}]"
    )
    return bm


def export_static_csm(bm_src, out_path):
    """Export static Mesh (flags=3: normals + UVs, nbp=0) in CSM1 format with 100% outward triangle winding."""
    bm = bm_src.copy()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bm.normal_update()
    uv_layer = bm.loops.layers.uv.active

    out_verts, out_norms, out_uvs, out_tris = [], [], [], []
    vert_map = {}

    for face in bm.faces:
        fn_u = np.array(b2u(face.normal), dtype=np.float64)
        tri_idx = []
        for lp in face.loops:
            bv = lp.vert
            pu = b2u(bv.co)
            nb = bv.normal if face.smooth else face.normal
            nu = b2u(nb)
            nl = math.sqrt(nu[0] ** 2 + nu[1] ** 2 + nu[2] ** 2)
            nu = (nu[0] / nl, nu[1] / nl, nu[2] / nl) if nl > 1e-6 else (0.0, 1.0, 0.0)
            uv = tuple(lp[uv_layer].uv) if uv_layer is not None else (0.5, 0.5)
            key = (bv.index, round(nu[0], 4), round(nu[1], 4), round(nu[2], 4), round(uv[0], 4), round(uv[1], 4))
            idx = vert_map.get(key)
            if idx is None:
                idx = len(out_verts)
                vert_map[key] = idx
                out_verts.append(pu)
                out_norms.append(nu)
                out_uvs.append((float(uv[0]), float(uv[1])))
            tri_idx.append(idx)

        p0 = np.array(out_verts[tri_idx[0]])
        p1 = np.array(out_verts[tri_idx[1]])
        p2 = np.array(out_verts[tri_idx[2]])
        if np.dot(np.cross(p1 - p0, p2 - p0), fn_u) < 0.0:
            tri_idx = [tri_idx[0], tri_idx[2], tri_idx[1]]
        out_tris.extend(tri_idx)

    bm.free()
    nv = len(out_verts)
    ni = len(out_tris)
    flags = 3  # normals (1) | uvs (2)

    with open(out_path, "wb") as f:
        f.write(b"CSM1")
        f.write(struct.pack("<iii", nv, ni, flags))
        for v in out_verts:
            f.write(struct.pack("<3f", *v))
        for n in out_norms:
            f.write(struct.pack("<3f", *n))
        for uv in out_uvs:
            f.write(struct.pack("<2f", *uv))
        f.write(struct.pack(f"<{ni}i", *out_tris))
        f.write(struct.pack("<i", 0))  # nbp = 0


# ==============================================================================
# 3. Mesh Builders: Tsundere Plush Toy + All 12 Absurd Skit Props
# ==============================================================================

def add_plush_bow_u(bm, uv_layer, center_u, rot_deg_u, scale=1.0, tile=(2, 2)):
    rot = Euler(tuple(math.radians(a) for a in rot_deg_u), "XYZ").to_matrix()
    cu = Vector(center_u)
    prof = superellipse_prof(16, power=1.5)
    for sx in (-1.0, 1.0):
        for y_tilt, w_len, w_h in [(0.36, 0.105, 0.056), (-0.34, 0.082, 0.042)]:
            pts = []
            rads = []
            for k in range(10):
                t = k / 9.0
                loc = Vector((sx * w_len * (t ** 0.9), y_tilt * w_h * t, 0.016 * math.sin(t * math.pi))) * scale
                pts.append(cu + rot @ loc)
                env = math.sin(0.18 + 0.82 * math.pi * min(1.0, t * 1.05))
                rads.append((max(0.005, w_h * 0.68 * env * scale), max(0.004, 0.025 * env * scale)))
            add_closed_tube_u(bm, uv_layer, pts, rads, prof, tile=tile, up_hint_u=rot @ Vector((0, 1, 0)))
    # Plump center knot
    add_ellipsoid_u(bm, uv_layer, cu + rot @ Vector((0, 0, 0.008 * scale)), (0.026 * scale, 0.030 * scale, 0.024 * scale), rot_deg_u=rot_deg_u, n_lat=10, n_lon=16, tile=tile)


def build_tsundere_toy_plush():
    """
    tsundere_toy_plush.csm:
    ~0.70m wide sitting 'Baka-Ribbon Tsundere Plushie', centered around origin with bottom near y=-0.32m,
    facing +Z. Front hemisphere maps to 512x512 Hero Embroidered Face+Tummy tile (cols 0..1, rows 2..3).
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Plump sitting mochi-plush body cushion (bottom resting at y = -0.318m, crown at y = +0.205m)
    cy = -0.052
    rx, ry, rz = 0.245, 0.262, 0.232
    n_lat, n_lon = 24, 44
    f_u, f_v = tile_uv_box(0, 2, colspan=2, rowspan=2, margin_px=46.0)
    b_u, b_v = tile_uv_box(2, 3, margin_px=38.0)

    v_top = bm.verts.new(u2b((0.0, cy + ry * 0.985, 0.0)))
    bot_y = -0.318
    v_bot = bm.verts.new(u2b((0.0, bot_y, 0.0)))

    rings = []
    ring_u_coords = []
    for i in range(1, n_lat):
        th = math.pi * (i / n_lat)
        st, ct = math.sin(th), math.cos(th)
        # Superellipsoid chubby cheeks (wider in lower-mid belly!)
        cheek_swell = 1.0 + 0.08 * math.exp(-((ct + 0.22) / 0.42) ** 2)
        ly = cy + ry * (math.copysign(abs(ct) ** 0.90, ct))
        if ly < bot_y:
            ly = bot_y + 0.06 * (ly - bot_y)
        ring, rcoords = [], []
        for j in range(n_lon):
            ph = 2.0 * math.pi * (j / n_lon)  # ph=0 -> +Z front!
            sp, cp = math.sin(ph), math.cos(ph)
            # Subtle plush side-seam pinch at x=+-rx (cp ~ 0)
            seam_indent = 1.0 - 0.022 * math.exp(-((cp) / 0.12) ** 2)
            ux = rx * (st ** 0.92) * sp * cheek_swell * seam_indent
            uz = rz * (st ** 0.92) * cp * cheek_swell * seam_indent
            ring.append(bm.verts.new(u2b((ux, ly, uz))))
            rcoords.append((ux, ly, uz))
        rings.append(ring)
        ring_u_coords.append(rcoords)

    def plush_body_uv(ux, uy, uz, is_front):
        # Remember: looking at +Z front face in Unity, viewer's right on screen is ux < 0!
        if is_front:
            nx = max(-1.0, min(1.0, -ux / (rx * 1.02)))
            ny = max(-1.0, min(1.0, (uy - cy) / (ry * 0.98)))
            return (0.5 * (f_u[0] + f_u[1]) + 0.5 * (f_u[1] - f_u[0]) * nx, 0.5 * (f_v[0] + f_v[1]) + 0.5 * (f_v[1] - f_v[0]) * ny)
        else:
            nx = max(-1.0, min(1.0, ux / (rx * 1.02)))
            ny = max(-1.0, min(1.0, (uy - cy) / (ry * 0.98)))
            return (0.5 * (b_u[0] + b_u[1]) + 0.5 * (b_u[1] - b_u[0]) * nx, 0.5 * (b_v[0] + b_v[1]) + 0.5 * (b_v[1] - b_v[0]) * ny)

    for j in range(n_lon):
        jn = (j + 1) % n_lon
        p0, p1 = ring_u_coords[0][j], ring_u_coords[0][jn]
        isf = (p0[2] + p1[2]) >= 0.0
        ft = bm.faces.new((v_top, rings[0][jn], rings[0][j]))
        ft.smooth = True
        for lp, pt in zip(ft.loops, [(0.0, cy + ry, 0.0), p1, p0]):
            lp[uv_layer].uv = plush_body_uv(*pt, isf)

        q0, q1 = ring_u_coords[-1][j], ring_u_coords[-1][jn]
        isf_b = (q0[2] + q1[2]) >= 0.0
        fb = bm.faces.new((v_bot, rings[-1][j], rings[-1][jn]))
        fb.smooth = True
        for lp, pt in zip(fb.loops, [(0.0, bot_y, 0.0), q0, q1]):
            lp[uv_layer].uv = plush_body_uv(*pt, isf_b)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        c0, c1 = ring_u_coords[i], ring_u_coords[i + 1]
        for j in range(n_lon):
            jn = (j + 1) % n_lon
            pts4 = [c0[j], c0[jn], c1[jn], c1[j]]
            isf = sum(p[2] for p in pts4) >= 0.0
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = True
            for lp, pt in zip(f.loops, pts4):
                lp[uv_layer].uv = plush_body_uv(*pt, isf)

    # 2. Chubby Sitting Plush Paws (2 front feet showing cute rose toe-beans + 2 hugging side arms + 2 top ear-tufts)
    for side in (-1.0, 1.0):
        # Sitting feet resting on floor y ~ -0.315, bean pad facing +Z
        foot_pts = [Vector((side * 0.132, -0.258, 0.125)), Vector((side * 0.145, -0.266, 0.185)), Vector((side * 0.150, -0.268, 0.228))]
        add_closed_tube_u(bm, uv_layer, foot_pts, [(0.056, 0.044), (0.062, 0.048), (0.054, 0.042)], superellipse_prof(16, 1.6), tile=(2, 3), end_tile=(0, 1))
        # Cute stubby side arms hugging tummy
        arm_pts = [Vector((side * 0.215, -0.085, 0.075)), Vector((side * 0.238, -0.115, 0.138)), Vector((side * 0.212, -0.135, 0.182))]
        add_closed_tube_u(bm, uv_layer, arm_pts, [(0.042, 0.036), (0.045, 0.038), (0.036, 0.030)], circle_prof(14), tile=(2, 3), end_tile=(0, 1))
        # Adorable plush hair-ear nubs on upper crown
        add_ellipsoid_u(bm, uv_layer, (side * 0.145, 0.185, 0.02), (0.046, 0.058, 0.036), rot_deg_u=(0.0, 0.0, -side * 24.0), n_lat=10, n_lon=16, tile=(3, 3))

    # 3. Stuffed Chibi Spiral Drill-Curl Twin-Tails (bringing total plush width to ~0.71m!)
    for side in (-1.0, 1.0):
        ctrl_u = [
            Vector((side * 0.175, 0.115, -0.015)),
            Vector((side * 0.265, 0.135, -0.025)),
            Vector((side * 0.315, 0.045, -0.040)),
            Vector((side * 0.305, -0.095, -0.045)),
            Vector((side * 0.280, -0.215, -0.025)),
            Vector((side * 0.295, -0.285, +0.020)),
        ]
        n_s = 34
        cu_list, _ = eval_catmull_rom(ctrl_u, n_s)
        coil_pts, rads, tws = [], [], []
        for i in range(n_s):
            t = i / (n_s - 1)
            p = cu_list[i].copy()
            ang = side * t * 2.6 * 2.0 * math.pi
            cr = 0.018 * math.sin(t * math.pi)
            p.x += math.cos(ang) * cr
            p.z += math.sin(ang) * cr
            coil_pts.append(p)
            tier_w = 1.0 + 0.15 * math.sin(t * 3.0 * 2.0 * math.pi - 0.5)
            env = math.sin(0.22 + 0.78 * math.pi * min(1.0, t * 1.02)) * (1.0 - 0.55 * (t ** 2.2))
            r = max(0.012, 0.072 * env * tier_w)
            rads.append((r, r * 0.94))
            tws.append(side * t * 2.4 * 2.0 * math.pi)
        add_closed_tube_u(bm, uv_layer, coil_pts, rads, drill_prof(22, lobes=4, depth=0.13), tile=(3, 3), twists=tws)

        # Oversized crimson velvet butterfly bow at each twin-tail root
        add_plush_bow_u(bm, uv_layer, (side * 0.225, 0.145, 0.035), (-10.0, side * 38.0, -side * 16.0), scale=0.92, tile=(2, 2))

    # 4. Stuffed Plush Forehead Bangs (strictly y >= +0.115 above embroidered face!) & Heart-Loop Plush Ahoge
    for bx_off, by_tip, bw in [(-0.085, 0.125, 0.042), (0.0, 0.118, 0.046), (0.085, 0.125, 0.042)]:
        b_ctrl = [
            Vector((bx_off * 0.5, 0.205, 0.065)),
            Vector((bx_off * 0.85, 0.188, 0.155)),
            Vector((bx_off, by_tip, 0.212)),
        ]
        bpts, _ = eval_catmull_rom(b_ctrl, 10)
        brads = [(max(0.008, bw * (1.0 - 0.65 * (k / 9.0) ** 1.6)), max(0.006, 0.020 * (1.0 - 0.55 * (k / 9.0)))) for k in range(10)]
        add_closed_tube_u(bm, uv_layer, bpts, brads, superellipse_prof(14, 1.5), tile=(3, 3))

    ah_ctrl = [
        Vector((0.0, 0.190, 0.02)),
        Vector((0.055, 0.265, 0.03)),
        Vector((0.015, 0.335, 0.04)),
        Vector((-0.048, 0.295, 0.05)),
        Vector((-0.015, 0.240, 0.055)),
    ]
    apts, _ = eval_catmull_rom(ah_ctrl, 18)
    arads = [(max(0.006, 0.024 * (1.0 - 0.72 * (k / 17.0))), max(0.005, 0.015 * (1.0 - 0.72 * (k / 17.0)))) for k in range(18)]
    add_closed_tube_u(bm, uv_layer, apts, arads, superellipse_prof(12, 1.5), tile=(3, 3))

    # 5. Crimson Plush Neck Collar Ribbon, Front Sailor Bow & Gleaming Golden Brass Bell!
    col_pts = []
    for k in range(17):
        ph = math.radians(-68.0 + 136.0 * (k / 16.0))
        col_pts.append(Vector((0.212 * math.sin(ph), -0.175, 0.205 * math.cos(ph))))
    add_closed_tube_u(bm, uv_layer, col_pts, [(0.016, 0.011)] * 17, superellipse_prof(12, 1.5), tile=(2, 2))
    add_plush_bow_u(bm, uv_layer, (0.0, -0.180, 0.218), (12.0, 0.0, 0.0), scale=0.68, tile=(2, 2))
    add_ellipsoid_u(bm, uv_layer, (0.0, -0.196, 0.244), (0.030, 0.030, 0.028), n_lat=12, n_lon=18, tile=(3, 2))

    # 6. Cute Woven Satin Tush-Tag on Rear Hip (-Z)
    tag_pts = [Vector((0.11, -0.23, -0.18)), Vector((0.145, -0.235, -0.235)), Vector((0.165, -0.240, -0.268))]
    add_closed_tube_u(bm, uv_layer, tag_pts, [(0.024, 0.005), (0.026, 0.005), (0.025, 0.004)], superellipse_prof(12, 1.3), tile=(1, 1), tip_ext=0.001)

    return validate_bmesh(bm, "tsundere_toy_plush")


def build_prop_airplane_body():
    """~1.50m wingspan sakura-cream/crimson-stripe airliner, nose at +Z, propeller socket at (0, 0, +0.72)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Streamlined fuselage from tail (-0.68) to propeller hub mount (+0.72)
    z_vals = [-0.68, -0.56, -0.38, -0.15, +0.15, +0.42, +0.60, +0.715]
    y_vals = [+0.05, +0.03, +0.01,  0.00,  0.00, -0.005, -0.005, 0.00]
    r_vals = [(0.035, 0.042), (0.085, 0.095), (0.145, 0.155), (0.165, 0.175), (0.165, 0.175), (0.142, 0.148), (0.098, 0.100), (0.052, 0.052)]
    f_ctrl = [Vector((0.0, yv, zv)) for yv, zv in zip(y_vals, z_vals)]
    fc, _ = eval_catmull_rom(f_ctrl, 26)
    fr = []
    for i in range(26):
        u = (i / 25.0) * (len(r_vals) - 1)
        k = min(len(r_vals) - 2, int(u))
        f = u - k
        rx = r_vals[k][0] * (1.0 - f) + r_vals[k + 1][0] * f
        ry = r_vals[k][1] * (1.0 - f) + r_vals[k + 1][1] * f
        fr.append((rx, ry))
    add_closed_tube_u(bm, uv_layer, fc, fr, circle_prof(24), tile=(0, 3), tip_ext=0.005)

    # 2. Raised Tinted-Glass Cockpit Bubble Canopy
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.132, 0.30), (0.108, 0.085, 0.195), rot_deg_u=(8.0, 0.0, 0.0), n_lat=12, n_lon=20, tile=(2, 3))

    # 3. Swept Main Airliner Wings (wingspan = 1.50m -> x in [-0.75, +0.75]) + Upturned Winglets + Jet Turbines!
    wing_prof = airfoil_prof(18, camber=0.05)
    for side in (-1.0, 1.0):
        w_pts = [
            Vector((side * 0.12, -0.03, +0.08)),
            Vector((side * 0.42, -0.005, -0.02)),
            Vector((side * 0.70, +0.035, -0.14)),
            Vector((side * 0.75, +0.135, -0.19)),  # cute upturned winglet tip!
        ]
        wc, _ = eval_catmull_rom(w_pts, 16)
        wr = []
        for i in range(16):
            t = i / 15.0
            chord = 0.21 * (1.0 - 0.62 * t)
            thick = 0.038 * (1.0 - 0.65 * t)
            wr.append((thick, chord))
        add_closed_tube_u(bm, uv_layer, wc, wr, wing_prof, tile=(1, 3), up_hint_u=(0, 1, 0))

        # Under-wing Jet Turbine Pod (gunmetal intake & crimson cowling!)
        turb_pts = [
            Vector((side * 0.34, -0.095, -0.09)),
            Vector((side * 0.34, -0.095, +0.02)),
            Vector((side * 0.34, -0.095, +0.13)),
        ]
        add_closed_tube_u(bm, uv_layer, turb_pts, [(0.052, 0.052), (0.068, 0.068), (0.060, 0.060)], circle_prof(18), tile=(3, 3), end_tile=(1, 3))
        # Pylon strut connecting turbine to wing
        pylon_pts = [Vector((side * 0.34, -0.055, +0.02)), Vector((side * 0.34, -0.010, +0.01))]
        add_closed_tube_u(bm, uv_layer, pylon_pts, [(0.018, 0.055), (0.018, 0.060)], superellipse_prof(12, 1.4), tile=(3, 3))

        # Swept Horizontal Tail Stabilizers
        h_pts = [Vector((side * 0.05, +0.05, -0.52)), Vector((side * 0.29, +0.075, -0.63))]
        add_closed_tube_u(bm, uv_layer, h_pts, [(0.022, 0.105), (0.012, 0.052)], wing_prof, tile=(1, 3), up_hint_u=(0, 1, 0))

    # 4. Swept Vertical Tailfin with Tsundere Heart Airline Emblem (tile 3, 0)
    vfin_pts = [
        Vector((0.0, +0.08, -0.48)),
        Vector((0.0, +0.25, -0.57)),
        Vector((0.0, +0.41, -0.66)),
    ]
    add_closed_tube_u(bm, uv_layer, vfin_pts, [(0.024, 0.145), (0.019, 0.110), (0.012, 0.065)], superellipse_prof(16, 1.5), tile=(3, 0), up_hint_u=(1, 0, 0))

    return validate_bmesh(bm, "prop_airplane_body")


def build_prop_airplane_prop():
    """3-blade propeller + conical nose spinner centered at (0,0,0), spinning around +Z."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Conical crimson-gold nose spinner hub along +Z
    hub_pts = [Vector((0.0, 0.0, -0.045)), Vector((0.0, 0.0, +0.025)), Vector((0.0, 0.0, +0.095))]
    add_closed_tube_u(bm, uv_layer, hub_pts, [(0.055, 0.055), (0.062, 0.062), (0.018, 0.018)], circle_prof(18), tile=(1, 3), tip_ext=0.012)

    # 3 pitched propeller blades in XY plane (r = 0.28m -> 0.56m diameter)
    b_prof = superellipse_prof(14, 1.5)
    for k in range(3):
        ang = math.radians(k * 120.0)
        dx, dy = math.cos(ang), math.sin(ang)
        px, py = -dy, dx
        pts = [Vector((dx * r, dy * r, 0.0)) for r in (0.035, 0.11, 0.20, 0.275)]
        rads = [(0.018, 0.008), (0.036, 0.009), (0.034, 0.008), (0.018, 0.006)]
        add_closed_tube_u(bm, uv_layer, pts, rads, b_prof, tile=(3, 3), end_tile=(3, 2), up_hint_u=(px, py, 0.38))

    return validate_bmesh(bm, "prop_airplane_prop")


def build_prop_explosion_puff():
    """14-lobe billowing comic anime explosion/smoke cloud (~1.0m unit diameter, origin-centered)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Central core sphere
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.0, 0.0), (0.32, 0.30, 0.32), n_lat=12, n_lon=18, tile=(0, 2))

    # 14 Fibonacci-distributed billowing outer cloud puffs
    golden = math.pi * (3.0 - math.sqrt(5.0))
    for i in range(14):
        y = 1.0 - (i / 13.0) * 1.82
        r_ring = math.sqrt(max(0.0, 1.0 - y * y))
        th = golden * i
        dist = 0.24 + 0.05 * ((i * 7) % 3)
        cx = math.cos(th) * r_ring * dist
        cy = y * 0.24
        cz = math.sin(th) * r_ring * dist
        lr = 0.21 + 0.045 * ((i + 1) % 3)
        add_ellipsoid_u(bm, uv_layer, (cx, cy, cz), (lr, lr * 0.92, lr), rot_deg_u=(i * 19.0, i * 31.0, 0.0), n_lat=10, n_lon=16, tile=(0, 2))

    return validate_bmesh(bm, "prop_explosion_puff")


def build_prop_scooter():
    """~1.05m curved retro kick-scooter facing +Z, tires grounded at y=0.0, flat deck at y=+0.11m."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Curved Foot Deck + Swan-Neck Front Gooseneck
    deck_pts = [
        Vector((0.0, 0.115, -0.31)),
        Vector((0.0, 0.105, -0.06)),
        Vector((0.0, 0.110, +0.20)),
        Vector((0.0, 0.215, +0.32)),
        Vector((0.0, 0.335, +0.35)),
    ]
    dc, _ = eval_catmull_rom(deck_pts, 18)
    dr = [(0.088, 0.022) if i < 11 else (0.034, 0.028) for i in range(18)]
    add_closed_tube_u(bm, uv_layer, dc, dr, superellipse_prof(16, 1.35), tile=(1, 0), up_hint_u=(1, 0, 0))

    # Rear curved brake fender over back wheel
    fend_pts = [Vector((0.0, 0.12, -0.26)), Vector((0.0, 0.245, -0.35)), Vector((0.0, 0.235, -0.45))]
    fc, _ = eval_catmull_rom(fend_pts, 10)
    add_closed_tube_u(bm, uv_layer, fc, [(0.048, 0.014)] * 10, superellipse_prof(14, 1.4), tile=(1, 3), up_hint_u=(1, 0, 0))

    # 2. Front & Rear Spoked Wheels + Tires (center y=0.125, outer radius 0.125 -> bottom y=0.000!)
    for wz in (-0.39, +0.39):
        add_closed_torus_u(bm, uv_layer, (0.0, 0.125, wz), (1, 0, 0), major_r=0.093, minor_rx=0.032, minor_ry=0.030, n_maj=22, n_min=12, tile=(3, 3))
        # Hub & 5 wheel spokes
        add_closed_tube_u(bm, uv_layer, [Vector((-0.035, 0.125, wz)), Vector((+0.035, 0.125, wz))], [(0.026, 0.026)] * 2, circle_prof(12), tile=(1, 1))
        for sp in range(5):
            sa = sp * (2.0 * math.pi / 5.0)
            spts = [Vector((0.0, 0.125, wz)), Vector((0.0, 0.125 + 0.085 * math.cos(sa), wz + 0.085 * math.sin(sa)))]
            add_closed_tube_u(bm, uv_layer, spts, [(0.010, 0.010)] * 2, circle_prof(8), tile=(1, 1))

    # Front fork blades
    for sx in (-1.0, 1.0):
        fk = [Vector((sx * 0.040, 0.125, +0.39)), Vector((sx * 0.032, 0.30, +0.355)), Vector((0.0, 0.35, +0.345))]
        add_closed_tube_u(bm, uv_layer, fk, [(0.015, 0.015)] * 3, circle_prof(10), tile=(1, 1))

    # 3. Angled Chrome Steering Stem + T-Bar + Ribbed Grips + Cute Golden Headlamp!
    stem_pts = [Vector((0.0, 0.31, +0.35)), Vector((0.0, 0.83, +0.28))]
    add_closed_tube_u(bm, uv_layer, stem_pts, [(0.024, 0.024), (0.022, 0.022)], circle_prof(14), tile=(1, 1))

    tbar_pts = [Vector((-0.23, 0.83, +0.28)), Vector((0.0, 0.83, +0.28)), Vector((+0.23, 0.83, +0.28))]
    add_closed_tube_u(bm, uv_layer, tbar_pts, [(0.018, 0.018)] * 3, circle_prof(12), tile=(1, 1))
    for sx in (-1.0, 1.0):
        gpts = [Vector((sx * 0.14, 0.83, +0.28)), Vector((sx * 0.255, 0.83, +0.28))]
        add_closed_tube_u(bm, uv_layer, gpts, [(0.027, 0.027)] * 2, circle_prof(12), tile=(1, 3))

    # Headlamp pod facing +Z
    lamp_pts = [Vector((0.0, 0.68, +0.31)), Vector((0.0, 0.68, +0.385))]
    add_closed_tube_u(bm, uv_layer, lamp_pts, [(0.035, 0.035), (0.046, 0.046)], circle_prof(16), tile=(3, 2), end_tile=(3, 0))

    return validate_bmesh(bm, "prop_scooter")


def build_prop_mini_tank():
    """
    ~1.25m chibi cosplay tank facing +Z, treads grounded at y=0.0,
    with low/open commander turret ring around (0, y~0.24, -0.02) so a 1.0x slime sits visibly inside!
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Low beveled armored center hull (y = 0.07..0.27, leaving top center low for commander slime!)
    hull_pts = [
        Vector((0.0, 0.17, -0.49)),
        Vector((0.0, 0.17, -0.25)),
        Vector((0.0, 0.17, +0.25)),
        Vector((0.0, 0.15, +0.50)),
    ]
    add_closed_tube_u(bm, uv_layer, hull_pts, [(0.26, 0.095), (0.31, 0.115), (0.31, 0.115), (0.25, 0.082)], superellipse_prof(20, 1.32), tile=(1, 2), up_hint_u=(1, 0, 0))

    # 2. Left & Right Caterpillar Track Sponsons (y = 0.00..0.29) + 5 Road-Wheels per side + Armored Fenders
    for sx in (-1.0, 1.0):
        trk_pts = [
            Vector((sx * 0.37, 0.155, -0.52)),
            Vector((sx * 0.37, 0.140, -0.32)),
            Vector((sx * 0.37, 0.140, +0.32)),
            Vector((sx * 0.37, 0.160, +0.52)),
        ]
        add_closed_tube_u(bm, uv_layer, trk_pts, [(0.090, 0.115), (0.095, 0.140), (0.095, 0.140), (0.090, 0.115)], superellipse_prof(16, 1.35), tile=(3, 3), up_hint_u=(1, 0, 0))

        # Armored top mudguard fender
        fdr_pts = [Vector((sx * 0.37, 0.275, -0.53)), Vector((sx * 0.37, 0.285, 0.0)), Vector((sx * 0.37, 0.275, +0.53))]
        add_closed_tube_u(bm, uv_layer, fdr_pts, [(0.105, 0.022)] * 3, superellipse_prof(14, 1.3), tile=(1, 2), up_hint_u=(1, 0, 0))

        # 5 sculpted road-wheels protruding slightly on outer side
        for wz in (-0.38, -0.19, 0.0, +0.19, +0.38):
            w_pts = [Vector((sx * 0.36, 0.125, wz)), Vector((sx * 0.475, 0.125, wz))]
            add_closed_tube_u(bm, uv_layer, w_pts, [(0.082, 0.082), (0.078, 0.078)], circle_prof(14), tile=(1, 2), end_tile=(3, 3))

    # 3. Open Ring-Turret Commander Collar (major_r=0.31 at y=0.31, open center bowl so 1.0x slime sits visibly!)
    add_closed_torus_u(bm, uv_layer, (0.0, 0.315, -0.02), (0, 1, 0), major_r=0.305, minor_rx=0.068, minor_ry=0.058, n_maj=28, n_min=14, tile=(1, 2))
    # Cute crimson commander hatch lid flipped open at rear of turret ring!
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.45, -0.34), (0.16, 0.14, 0.032), rot_deg_u=(-28.0, 0.0, 0.0), n_lat=10, n_lon=16, tile=(1, 3))

    # 4. Forward Gun Mantlet + Chunky Cannon Barrel + Muzzle Brake pointing along +Z (tip at z = +0.72)
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.33, +0.30), (0.115, 0.088, 0.095), n_lat=10, n_lon=16, tile=(1, 2))
    gun_pts = [
        Vector((0.0, 0.335, +0.32)),
        Vector((0.0, 0.345, +0.58)),
        Vector((0.0, 0.348, +0.63)),
        Vector((0.0, 0.350, +0.72)),
    ]
    gun_rads = [(0.056, 0.056), (0.048, 0.048), (0.072, 0.072), (0.068, 0.068)]
    add_closed_tube_u(bm, uv_layer, gun_pts, gun_rads, circle_prof(18), tile=(1, 2), end_tile=(3, 3))

    return validate_bmesh(bm, "prop_mini_tank")


def build_prop_ship_helm():
    """~0.95m ornate 8-spoke mahogany & brass captain's wheel centered at (0,0,0), spinning around Z."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Central brass hub + mahogany boss
    add_closed_tube_u(bm, uv_layer, [Vector((0.0, 0.0, -0.062)), Vector((0.0, 0.0, +0.062))], [(0.098, 0.098), (0.098, 0.098)], circle_prof(20), tile=(3, 2))
    # Inner brass ring (r=0.17) & Main outer mahogany wheel rim (r=0.32)
    add_closed_torus_u(bm, uv_layer, (0.0, 0.0, 0.0), (0, 0, 1), major_r=0.175, minor_rx=0.018, minor_ry=0.020, n_maj=28, n_min=10, tile=(3, 2))
    add_closed_torus_u(bm, uv_layer, (0.0, 0.0, 0.0), (0, 0, 1), major_r=0.320, minor_rx=0.036, minor_ry=0.036, n_maj=36, n_min=14, tile=(2, 2))

    # 8 turned baluster spokes + outer protruding captain handles (radius out to 0.475m -> 0.95m diameter!)
    for k in range(8):
        ang = k * (math.pi * 0.25)
        dx, dy = math.cos(ang), math.sin(ang)
        rs = [0.08, 0.14, 0.22, 0.31, 0.36, 0.43, 0.475]
        w_r = [0.022, 0.028, 0.019, 0.025, 0.020, 0.032, 0.022]
        pts = [Vector((dx * r, dy * r, 0.0)) for r in rs]
        rads = [(w, w) for w in w_r]
        add_closed_tube_u(bm, uv_layer, pts, rads, circle_prof(12), tile=(2, 2), end_tile=(3, 2))

    return validate_bmesh(bm, "prop_ship_helm")


def build_prop_bonk_hammer():
    """
    ~1.40m oversized crimson-gold Piko-Piko squeaky mallet.
    Pivot (0,0,0) near lower handle grip (y in [-0.10, +1.30]), barrel along Z so +X rotation swings +Z face down!
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Turned Maple Wooden Handle Shaft (y = -0.10 .. +0.88, grip centered right at y=0.0!)
    h_ys = [-0.10, -0.05, 0.00, +0.22, +0.58, +0.82, +0.90]
    h_rs = [0.054, 0.038, 0.042, 0.038, 0.040, 0.048, 0.052]
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, y, 0.0)) for y in h_ys],
        [(r, r) for r in h_rs],
        circle_prof(16), tile=(2, 0), end_tile=(3, 2),
    )
    # Brass collar ring below mallet barrel
    add_closed_torus_u(bm, uv_layer, (0.0, 0.84, 0.0), (0, 1, 0), major_r=0.056, minor_rx=0.016, minor_ry=0.018, n_maj=20, n_min=10, tile=(3, 2))

    # 2. Oversized Crimson-Gold Piko-Piko Barrel Head (centered at y=+1.06, Z in [-0.37, +0.37], radius 0.24m -> top y=+1.30m)
    b_zs = [-0.365, -0.335, -0.305, -0.275, -0.22, 0.0, +0.22, +0.275, +0.305, +0.335, +0.365]
    # Accordion squeaker ridges at both ends!
    b_rs = [0.195, 0.225, 0.185, 0.232, 0.242, 0.246, 0.242, 0.232, 0.185, 0.225, 0.195]
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, 1.06, z)) for z in b_zs],
        [(r, r) for r in b_rs],
        circle_prof(26), tile=(1, 3), end_tile=(0, 1), tip_ext=0.012,
    )
    # Golden center belly band around barrel
    add_closed_torus_u(bm, uv_layer, (0.0, 1.06, 0.0), (0, 0, 1), major_r=0.244, minor_rx=0.014, minor_ry=0.040, n_maj=26, n_min=10, tile=(3, 2))

    return validate_bmesh(bm, "prop_bonk_hammer")


def build_prop_ufo_saucer():
    """~1.35m flying saucer + tinted cyan cockpit dome + 8 glowing rim bulbs, centered at (0,0,0)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Double-beveled chrome saucer hull disc (diameter 1.35m -> r_max = 0.675m)
    s_ys = [-0.135, -0.105, -0.045, 0.000, +0.052, +0.105, +0.135]
    s_rs = [0.22,   0.38,   0.58,   0.675, 0.56,   0.40,   0.32]
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, y, 0.0)) for y in s_ys],
        [(r, r) for r in s_rs],
        circle_prof(32), tile=(1, 1), end_tile=(2, 1), tip_ext=0.005,
    )

    # Upper cyan-glass alien dome + antenna finial
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.11, 0.0), (0.33, 0.22, 0.33), n_lat=14, n_lon=24, tile=(2, 3))
    add_closed_tube_u(bm, uv_layer, [Vector((0.0, 0.30, 0.0)), Vector((0.0, 0.38, 0.0))], [(0.016, 0.016), (0.008, 0.008)], circle_prof(10), tile=(1, 1))
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.395, 0.0), (0.028, 0.028, 0.028), n_lat=8, n_lon=12, tile=(2, 1))

    # 8 glowing neon rim bulbs around saucer perimeter
    for k in range(8):
        ang = k * (math.pi * 0.25)
        add_ellipsoid_u(bm, uv_layer, (0.585 * math.cos(ang), 0.025, 0.585 * math.sin(ang)), (0.052, 0.036, 0.052), n_lat=8, n_lon=12, tile=(2, 1))

    return validate_bmesh(bm, "prop_ufo_saucer")


def build_prop_ufo_beam():
    """2.20m flared tractor-beam cone extending from y=0.00 (r=0.22m) down to y=-2.20 (r=0.78m)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    n_r = 14
    ys = [-2.20 + 2.20 * (i / (n_r - 1)) for i in range(n_r)]
    rads = []
    for i in range(n_r):
        tf = i / (n_r - 1)  # 0 at bottom (-2.20), 1 at top (0.00)
        r = 0.78 * (1.0 - tf) + 0.22 * tf
        rads.append((r, r))
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, y, 0.0)) for y in ys],
        rads, circle_prof(28), tile=(2, 1), tip_ext=0.002,
    )
    return validate_bmesh(bm, "prop_ufo_beam")


def build_prop_saxophone():
    """~0.78m J-curved golden brass alto saxophone with flared bell, mouthpiece, and pearl keys."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Classic J-curve alto sax centerline in YZ plane (total height ~0.78m: y in [-0.38, +0.40])
    sax_ctrl = [
        Vector((0.0, +0.38, -0.15)),  # dark ebonite mouthpiece tip
        Vector((0.0, +0.39, -0.07)),  # neck crook arch
        Vector((0.0, +0.31, +0.00)),  # upper body joint
        Vector((0.0, +0.08, -0.02)),  # mid body
        Vector((0.0, -0.18, -0.04)),  # lower body
        Vector((0.0, -0.34, +0.01)),  # bottom U-bow
        Vector((0.0, -0.31, +0.12)),  # upward bell bend
        Vector((0.0, -0.14, +0.18)),  # bell throat
        Vector((0.0, -0.04, +0.21)),  # wide flared acoustic bell rim!
    ]
    n_s = 38
    sc, _ = eval_catmull_rom(sax_ctrl, n_s)
    sr = []
    for i in range(n_s):
        t = i / (n_s - 1)
        if t < 0.08:
            r = 0.014 + 0.006 * (t / 0.08)
        elif t < 0.84:
            u = (t - 0.08) / 0.76
            r = 0.019 + 0.036 * (u ** 1.15)
        else:
            u = (t - 0.84) / 0.16
            r = 0.055 + 0.058 * (u ** 2.1)
        sr.append((r, r))
    add_closed_tube_u(bm, uv_layer, sc, sr, circle_prof(22), tile=(3, 2), end_tile=(3, 3), tip_ext=0.003)

    # Flared brass bell lip torus ring at bell opening
    add_closed_torus_u(bm, uv_layer, (0.0, -0.04, +0.21), (0.0, 0.94, 0.30), major_r=0.108, minor_rx=0.011, minor_ry=0.011, n_maj=24, n_min=10, tile=(3, 2))

    # Ebonite dark mouthpiece cap over start
    mp_pts = [Vector((0.0, +0.375, -0.165)), Vector((0.0, +0.386, -0.105))]
    add_closed_tube_u(bm, uv_layer, mp_pts, [(0.012, 0.010), (0.018, 0.018)], circle_prof(14), tile=(3, 3))

    # 7 sculpted pearl-button tone keys along the front (+Z) side of the sax body + bell brace!
    for idx_k in range(7):
        yk = +0.24 - idx_k * 0.068
        zk = -0.018 - idx_k * 0.003 + 0.036
        add_ellipsoid_u(bm, uv_layer, (0.0, yk, zk), (0.016, 0.016, 0.012), n_lat=8, n_lon=12, tile=(0, 3))
    # Brace strut between body and bell
    add_closed_tube_u(bm, uv_layer, [Vector((0.0, -0.14, 0.00)), Vector((0.0, -0.14, +0.14))], [(0.010, 0.010)] * 2, circle_prof(8), tile=(3, 2))

    return validate_bmesh(bm, "prop_saxophone")


def build_prop_jojo_go():
    """
    ~0.42m bold beveled 3D extruded katakana 'ゴ' (with dakuten '゛'), zero TextMesh!
    Oriented for FaceCameraRotation (local -Z faces camera, local +X = viewer right, local +Y = up;
    and symmetric in Z thickness so it reads sharply in full 3D!).
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    bounds = (-0.21, 0.22, -0.21, 0.21)

    # Bold manga brush-angled strokes of katakana 'コ' + 2 dakuten '゛' ticks at top-right (+X, +Y):
    # 1. Top horizontal stroke (slight upward dynamic manga slant left -> right)
    top_bar = [(-0.195, +0.105), (+0.115, +0.125), (+0.125, +0.185), (-0.205, +0.165)]
    # 2. Right vertical stroke descending from top-right to bottom-right
    right_bar = [(+0.055, -0.165), (+0.122, -0.175), (+0.130, +0.175), (+0.062, +0.170)]
    # 3. Bottom horizontal stroke closing 'コ' cleanly
    bot_bar = [(-0.185, -0.185), (+0.122, -0.170), (+0.115, -0.110), (-0.195, -0.125)]
    # 4. Inner dakuten tick 1 (top-right)
    dak1 = [(+0.132, +0.135), (+0.164, +0.122), (+0.185, +0.192), (+0.152, +0.205)]
    # 5. Outer dakuten tick 2 (far top-right)
    dak2 = [(+0.176, +0.112), (+0.208, +0.098), (+0.226, +0.168), (+0.195, +0.182)]

    for poly, zh in [(top_bar, 0.042), (right_bar, 0.044), (bot_bar, 0.042), (dak1, 0.038), (dak2, 0.038)]:
        add_beveled_convex_extrusion_xy(bm, uv_layer, poly, z_half=zh, bevel=0.010, tile=(3, 1), xy_bounds=bounds)

    return validate_bmesh(bm, "prop_jojo_go")


def build_prop_alarm_clock():
    """
    ~0.68m twin-bell retro mechanical alarm clock standing on brass legs at y=0.00, dial facing +Z!
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    cy = 0.315
    # 1. Plump Enamel Drum Body (z in [-0.11, +0.10], radius 0.245m), front cap (+Z) mapped to Clock Dial tile (0, 0)!
    # Note: add_closed_tube_u maps end_tile with (cos(a), sin(a)). Let's build the drum & front dial explicitly so
    # 12 is strictly +Y and 3 o'clock is viewer's right (-X when looking at +Z front face)!
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, cy, -0.115)), Vector((0.0, cy, -0.095)), Vector((0.0, cy, +0.085)), Vector((0.0, cy, +0.105))],
        [(0.220, 0.220), (0.248, 0.248), (0.248, 0.248), (0.236, 0.236)],
        circle_prof(32), tile=(1, 0), tip_ext=0.004,
    )
    # Front (+Z) & Back (-Z) Brass Bezel Rings + Double-Sided Clock Dials so both slime AND camera see the clock face!
    n_d = 32
    du_rng, dv_rng = tile_uv_box(0, 0, margin_px=36.0)
    cu_uv, cv_uv = 0.5 * (du_rng[0] + du_rng[1]), 0.5 * (dv_rng[0] + dv_rng[1])
    half_u = 0.48 * (du_rng[1] - du_rng[0])
    half_v = 0.48 * (dv_rng[1] - dv_rng[0])
    r_dial = 0.222

    for z_sign in (+1.0, -1.0):
        add_closed_torus_u(bm, uv_layer, (0.0, cy, z_sign * 0.102), (0, 0, 1), major_r=0.236, minor_rx=0.022, minor_ry=0.020, n_maj=32, n_min=12, tile=(3, 2))

        z_outer = z_sign * 0.114
        z_inner = z_sign * 0.095
        v_df = bm.verts.new(u2b((0.0, cy, z_outer)))
        v_db = bm.verts.new(u2b((0.0, cy, z_inner)))
        dring_f = [bm.verts.new(u2b((r_dial * math.cos(2 * math.pi * j / n_d), cy + r_dial * math.sin(2 * math.pi * j / n_d), z_sign * 0.113))) for j in range(n_d)]
        dring_b = [bm.verts.new(u2b((r_dial * math.cos(2 * math.pi * j / n_d), cy + r_dial * math.sin(2 * math.pi * j / n_d), z_sign * 0.096))) for j in range(n_d)]

        def dial_uv_ang(ang_rad, zs=z_sign):
            # From +Z side looking -Z: viewer right is -X; from -Z side looking +Z: viewer right is +X!
            nx = (-math.cos(ang_rad)) if zs > 0 else (+math.cos(ang_rad))
            ny = math.sin(ang_rad)
            return (cu_uv + half_u * nx, cv_uv + half_v * ny)

        for j in range(n_d):
            jn = (j + 1) % n_d
            a0 = 2.0 * math.pi * (j / n_d)
            a1 = 2.0 * math.pi * (jn / n_d)
            f_verts = (v_df, dring_f[j], dring_f[jn]) if z_sign > 0 else (v_df, dring_f[jn], dring_f[j])
            f_uvs = [(cu_uv, cv_uv), dial_uv_ang(a0), dial_uv_ang(a1)] if z_sign > 0 else [(cu_uv, cv_uv), dial_uv_ang(a1), dial_uv_ang(a0)]
            ff = bm.faces.new(f_verts)
            ff.smooth = False
            for lp, uv in zip(ff.loops, f_uvs):
                lp[uv_layer].uv = uv

            s_verts = (dring_b[j], dring_b[jn], dring_f[jn], dring_f[j]) if z_sign > 0 else (dring_f[j], dring_f[jn], dring_b[jn], dring_b[j])
            fs = bm.faces.new(s_verts)
            fs.smooth = True
            for lp in fs.loops:
                lp[uv_layer].uv = (cu_uv, cv_uv)

            b_verts = (v_db, dring_b[jn], dring_b[j]) if z_sign > 0 else (v_db, dring_b[j], dring_b[jn])
            fb = bm.faces.new(b_verts)
            fb.smooth = False
            for lp in fb.loops:
                lp[uv_layer].uv = (cu_uv, cv_uv)

        # Physical 3D Brass Center Pin & Hands on both faces
        add_ellipsoid_u(bm, uv_layer, (0.0, cy, z_sign * 0.122), (0.022, 0.022, 0.012), n_lat=8, n_lon=12, tile=(3, 2))
        hx_s = 1.0 if z_sign > 0 else -1.0
        add_closed_tube_u(bm, uv_layer, [Vector((0.0, cy, z_sign * 0.120)), Vector((hx_s * 0.095, cy + 0.065, z_sign * 0.120))], [(0.011, 0.005), (0.006, 0.004)], circle_prof(8), tile=(3, 3))
        add_closed_tube_u(bm, uv_layer, [Vector((0.0, cy, z_sign * 0.122)), Vector((-hx_s * 0.118, cy + 0.105, z_sign * 0.122))], [(0.009, 0.005), (0.005, 0.004)], circle_prof(8), tile=(3, 3))

    # 2. Two Stubby Brass Peg Legs grounded at y = 0.000
    for sx in (-1.0, 1.0):
        leg_pts = [Vector((sx * 0.165, 0.004, 0.0)), Vector((sx * 0.130, 0.115, 0.0))]
        add_closed_tube_u(bm, uv_layer, leg_pts, [(0.026, 0.026), (0.022, 0.022)], circle_prof(12), tile=(3, 2), tip_ext=0.004)

    # 3. Twin Shiny Brass Hemisphere Bells on Top (y ~ 0.54..0.66) + Central Striker Hammer + Top Loop Ring (y up to 0.68m!)
    for sx in (-1.0, 1.0):
        ang_b = math.radians(sx * 35.0)
        bx = math.sin(ang_b) * 0.30
        by = cy + math.cos(ang_b) * 0.30
        # Post
        add_closed_tube_u(bm, uv_layer, [Vector((bx * 0.72, cy + math.cos(ang_b) * 0.22, 0.0)), Vector((bx * 1.05, cy + math.cos(ang_b) * 0.33, 0.0))], [(0.014, 0.014)] * 2, circle_prof(10), tile=(3, 2))
        # Bell dome
        add_ellipsoid_u(bm, uv_layer, (bx, by, 0.0), (0.105, 0.072, 0.105), rot_deg_u=(0.0, 0.0, -sx * 35.0), n_lat=12, n_lon=18, tile=(3, 2), flat_bottom=0.85)

    # Central T-striker hammer + top carry handle loop reaching y = 0.680m
    add_closed_tube_u(bm, uv_layer, [Vector((0.0, cy + 0.23, 0.0)), Vector((0.0, 0.615, 0.0))], [(0.013, 0.013)] * 2, circle_prof(10), tile=(3, 2))
    add_closed_tube_u(bm, uv_layer, [Vector((-0.055, 0.615, 0.0)), Vector((+0.055, 0.615, 0.0))], [(0.018, 0.018)] * 2, circle_prof(10), tile=(3, 2))
    add_closed_torus_u(bm, uv_layer, (0.0, 0.632, 0.0), (0, 0, 1), major_r=0.040, minor_rx=0.008, minor_ry=0.008, n_maj=18, n_min=8, tile=(3, 2))

    return validate_bmesh(bm, "prop_alarm_clock")


# ==============================================================================
# 4. Blender 5.2 Textured Materials, 256x256 Icon Render & Multi-Prop QA Sheet
# ==============================================================================

def make_textured_mat(name, img_path, nrm_path=None, roughness=0.38, metallic=0.05, alpha=1.0):
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = alpha
    mat.use_backface_culling = True

    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = bpy.data.images.load(img_path, check_existing=True)
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])

    if nrm_path is not None and os.path.exists(nrm_path):
        nrm_tex = nt.nodes.new("ShaderNodeTexImage")
        nrm_img = bpy.data.images.load(nrm_path, check_existing=True)
        nrm_img.colorspace_settings.name = "Non-Color"
        nrm_tex.image = nrm_img
        nrm_map = nt.nodes.new("ShaderNodeNormalMap")
        nrm_map.inputs["Strength"].default_value = 0.85
        nt.links.new(nrm_tex.outputs["Color"], nrm_map.inputs["Color"])
        nt.links.new(nrm_map.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def bmesh_to_scene_obj(bm, name, mat, loc=(0.0, 0.0, 0.0), rot_deg=(0.0, 0.0, 0.0), scale=1.0):
    mesh = bpy.data.meshes.new(name)
    bm_c = bm.copy()
    bm_c.to_mesh(mesh)
    bm_c.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    obj.location = loc
    obj.rotation_euler = tuple(math.radians(a) for a in rot_deg)
    obj.scale = (scale, scale, scale)
    return obj


def render_toy_icon_256(bm_toy, toy_tex, toy_nrm):
    """Render supersampled 1024x1024 transparent studio portrait of 3D plushie -> crisp 256x256 sticker icon!"""
    clear_scene()
    scene = bpy.context.scene
    engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 1024
    scene.render.film_transparent = True

    world = bpy.data.worlds.new("IconWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (1.0, 0.88, 0.94, 1.0)
    bg.inputs["Strength"].default_value = 0.72

    mat_toy = make_textured_mat("ToyIconMat", toy_tex, toy_nrm, roughness=0.52, metallic=0.02)
    # Note: in Blender Z-up, our mesh front (+Z Unity) faces -Y Blender. Slight -16 deg Z turn gives adorable 3/4 view!
    bmesh_to_scene_obj(bm_toy, "PlushHero", mat_toy, loc=(0.0, 0.0, 0.01), rot_deg=(0.0, 0.0, -16.0), scale=1.0)

    for lname, loc, rot, energy, col in [
        ("Key", (1.4, -2.6, 1.8), (60, 0, 26), 190.0, (1.0, 0.97, 0.98)),
        ("Fill", (-1.8, -2.2, 0.9), (74, 0, -38), 95.0, (1.0, 0.90, 0.96)),
        ("Rim", (0.0, 2.4, 1.9), (-52, 0, 180), 155.0, (1.0, 0.82, 0.92)),
    ]:
        ld = bpy.data.lights.new(lname, type="AREA")
        ld.energy = energy
        ld.size = 2.4
        ld.color = col
        lo = bpy.data.objects.new(lname, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot)
        bpy.context.collection.objects.link(lo)

    cam_d = bpy.data.cameras.new("IconCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = 0.80
    cam = bpy.data.objects.new("IconCam", cam_d)
    cam.location = (0.0, -2.5, 0.36)
    cam.rotation_euler = (math.radians(82.0), 0.0, 0.0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.filepath = ICON_RAW_RENDER_PATH
    bpy.ops.render.render(write_still=True)

    # Read 1024x1024 RGBA via Blender image API (note: image.pixels is bottom-to-top in OpenGL order -> flipud for top-to-bottom PNG!)
    r_img = bpy.data.images.load(ICON_RAW_RENDER_PATH, check_existing=False)
    px = np.array(r_img.pixels[:], dtype=np.float32).reshape(1024, 1024, 4)
    px = np.flipud(px)  # row 0 = top

    # Boost colorfulness slightly & add crisp dark-berry SR2 sticker outline around silhouette!
    alpha = px[..., 3]
    rgb_f = np.clip(px[..., :3] * 1.06, 0.0, 1.0)

    # 4x4 box downsample to 256x256 premultiplied alpha
    premul = rgb_f * alpha[..., None]
    pre256 = premul.reshape(256, 4, 256, 4, 3).mean(axis=(1, 3))
    a256 = alpha.reshape(256, 4, 256, 4).mean(axis=(1, 3))
    fg_rgb = pre256 / np.maximum(1e-4, a256[..., None])

    # Dilate alpha by 5px radius in 256x256 space for crisp SR2 sticker outline (#4A0A26 -> #FFF5FA inner halo)
    dil = a256.copy()
    for r_step in range(5):
        nb = dil.copy()
        for dy, dx in [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)]:
            shifted = np.zeros_like(dil)
            sy_s = slice(max(0, dy), 256 + min(0, dy))
            sy_d = slice(max(0, -dy), 256 + min(0, -dy))
            sx_s = slice(max(0, dx), 256 + min(0, dx))
            sx_d = slice(max(0, -dx), 256 + min(0, -dx))
            shifted[sy_d, sx_d] = dil[sy_s, sx_s] * (0.95 if (dx == 0 or dy == 0) else 0.88)
            nb = np.maximum(nb, shifted)
        dil = nb
    outline_a = np.clip((dil - 0.15) / 0.35, 0.0, 1.0)
    outline_col = hex_rgb("#4A0826")

    comp_rgb = outline_col[None, None, :] * (1.0 - a256[..., None]) + fg_rgb * a256[..., None]
    comp_a = np.maximum(a256, outline_a * 0.94)

    # Add compact crisp 4-point golden-white diamond sparkle inside upper-right (x=208, y=48), 0 edge bleed!
    yy_i = np.arange(256, dtype=np.float32)[:, None]
    xx_i = np.arange(256, dtype=np.float32)[None, :]
    dx_s = (xx_i - 208.0) / 14.0
    dy_s = (yy_i - 48.0) / 14.0
    r_s = np.hypot(dx_s, dy_s)
    astroid = (np.abs(dx_s) ** 0.55 + np.abs(dy_s) ** 0.55)
    spark = smoothstep(1.05, 0.18, astroid) * smoothstep(1.15, 0.65, r_s)
    spark_outline = smoothstep(1.30, 0.90, astroid) * smoothstep(1.35, 0.85, r_s) * (1.0 - spark)
    comp_rgb = lerp_rgb(comp_rgb, outline_col, spark_outline * 0.85)
    comp_rgb = lerp_rgb(comp_rgb, hex_rgb("#FFF9D2"), spark)
    comp_a = np.maximum(comp_a, np.maximum(spark, spark_outline * 0.90))

    icon_u8 = np.concatenate(
        [np.clip(comp_rgb * 255.0, 0, 255).astype(np.uint8), np.clip(comp_a * 255.0, 0, 255).astype(np.uint8)[..., None]],
        axis=-1,
    )
    icon_path = os.path.join(ASSETS_DIR, "iconToyTsundere.png")
    save_rgba_png(icon_path, icon_u8)
    print(f"Saved {icon_path} (256x256 transparent RGBA, corner alpha={int(icon_u8[0,0,3])}, center alpha={int(icon_u8[128,128,3])})")
    return icon_path


def render_all_props_preview(meshes_dict, toy_tex, toy_nrm, props_tex):
    """Render 2200x1240 multi-row textured studio showcase sheet of plushie + all 12 absurd theater props."""
    clear_scene()
    scene = bpy.context.scene
    engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x = 2200
    scene.render.resolution_y = 1240
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("QASheetWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.14, 0.14, 0.19, 1.0)
    bg.inputs["Strength"].default_value = 0.95

    mat_toy = make_textured_mat("QAToyMat", toy_tex, toy_nrm, roughness=0.50, metallic=0.02)
    mat_prop = make_textured_mat("QAPropMat", props_tex, None, roughness=0.34, metallic=0.18)

    # Top Row (z = +1.35): Toy Front-3/4, Toy Back-3/4, Airplane + Mounted Propeller, Explosion Puff, Scooter, Mini Tank
    bmesh_to_scene_obj(meshes_dict["tsundere_toy_plush"], "ToyFront", mat_toy, loc=(-4.35, 0.0, 1.38), rot_deg=(0, 0, -20), scale=1.35)
    bmesh_to_scene_obj(meshes_dict["tsundere_toy_plush"], "ToyBack", mat_toy, loc=(-2.95, 0.0, 1.38), rot_deg=(0, 0, 155), scale=1.35)

    plane_o = bmesh_to_scene_obj(meshes_dict["prop_airplane_body"], "Plane", mat_prop, loc=(-1.15, 0.0, 1.38), rot_deg=(12, 0, -34), scale=0.92)
    # Attach propeller right at Unity (0, 0, +0.72) -> Blender (0, -0.72, 0) child of Plane to verify exact hub socket fit!
    prop_o = bmesh_to_scene_obj(meshes_dict["prop_airplane_prop"], "PlaneProp", mat_prop, loc=(0.0, -0.72, 0.0), rot_deg=(0, 25, 0), scale=1.0)
    prop_o.parent = plane_o

    bmesh_to_scene_obj(meshes_dict["prop_explosion_puff"], "Explosion", mat_prop, loc=(+0.65, 0.0, 1.38), rot_deg=(10, 0, -25), scale=0.95)
    bmesh_to_scene_obj(meshes_dict["prop_scooter"], "Scooter", mat_prop, loc=(+2.25, 0.0, 0.98), rot_deg=(0, 0, -52), scale=1.05)
    bmesh_to_scene_obj(meshes_dict["prop_mini_tank"], "Tank", mat_prop, loc=(+4.05, 0.0, 1.05), rot_deg=(8, 0, -35), scale=1.02)

    # Bottom Row (z = -0.95): Ship Helm, Bonk Hammer, UFO Saucer + Beam, Saxophone, JoJo 'ゴ', Alarm Clock
    bmesh_to_scene_obj(meshes_dict["prop_ship_helm"], "Helm", mat_prop, loc=(-4.25, 0.0, -0.82), rot_deg=(0, 0, -18), scale=1.05)
    bmesh_to_scene_obj(meshes_dict["prop_bonk_hammer"], "Bonk", mat_prop, loc=(-2.65, 0.0, -1.35), rot_deg=(0, 0, -38), scale=0.88)
    bmesh_to_scene_obj(meshes_dict["prop_ufo_saucer"], "UFO", mat_prop, loc=(-0.95, 0.0, -0.22), rot_deg=(14, 0, -20), scale=0.82)
    bmesh_to_scene_obj(meshes_dict["prop_ufo_beam"], "UFOBeam", mat_prop, loc=(-0.95, 0.0, -0.32), rot_deg=(0, 0, 0), scale=0.52)
    bmesh_to_scene_obj(meshes_dict["prop_saxophone"], "Sax", mat_prop, loc=(+0.75, 0.0, -0.82), rot_deg=(0, 0, -68), scale=1.25)
    # Note: in Unity LookRotation(camFwd), +X is cam.right and +Y is cam.up; in Blender (+X right, +Z up), rot_z=0 shows that exact orientation!
    bmesh_to_scene_obj(meshes_dict["prop_jojo_go"], "JoJoGo", mat_prop, loc=(+2.35, 0.0, -0.82), rot_deg=(0, -10, -8), scale=2.15)
    bmesh_to_scene_obj(meshes_dict["prop_alarm_clock"], "Clock", mat_prop, loc=(+4.05, 0.0, -1.25), rot_deg=(0, 0, -18), scale=1.45)

    for lname, loc, rot, energy in [
        ("Key", (2.0, -7.5, 4.5), (62, 0, 14), 560.0),
        ("Fill", (-4.5, -6.5, 2.2), (72, 0, -32), 260.0),
        ("Rim", (0.0, 6.0, 4.0), (-55, 0, 180), 340.0),
    ]:
        ld = bpy.data.lights.new(lname, type="AREA")
        ld.energy = energy
        ld.size = 6.5
        lo = bpy.data.objects.new(lname, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot)
        bpy.context.collection.objects.link(lo)

    cam_d = bpy.data.cameras.new("SheetCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = 10.6
    cam = bpy.data.objects.new("SheetCam", cam_d)
    cam.location = (-0.10, -7.0, 0.22)
    cam.rotation_euler = (math.radians(88.0), 0.0, 0.0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.filepath = PREVIEW_PATH
    bpy.ops.render.render(write_still=True)
    print("Rendered full textured QA sheet:", PREVIEW_PATH)


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    toy_tex, toy_nrm = build_toy_textures()
    props_tex = build_absurd_props_atlas()

    builders = [
        ("tsundere_toy_plush", build_tsundere_toy_plush),
        ("prop_airplane_body", build_prop_airplane_body),
        ("prop_airplane_prop", build_prop_airplane_prop),
        ("prop_explosion_puff", build_prop_explosion_puff),
        ("prop_scooter", build_prop_scooter),
        ("prop_mini_tank", build_prop_mini_tank),
        ("prop_ship_helm", build_prop_ship_helm),
        ("prop_bonk_hammer", build_prop_bonk_hammer),
        ("prop_ufo_saucer", build_prop_ufo_saucer),
        ("prop_ufo_beam", build_prop_ufo_beam),
        ("prop_saxophone", build_prop_saxophone),
        ("prop_jojo_go", build_prop_jojo_go),
        ("prop_alarm_clock", build_prop_alarm_clock),
    ]

    meshes = {}
    for name, fn in builders:
        bm = fn()
        csm_path = os.path.join(ASSETS_DIR, name + ".csm")
        export_static_csm(bm, csm_path)
        meshes[name] = bm

    render_toy_icon_256(meshes["tsundere_toy_plush"], toy_tex, toy_nrm)
    render_all_props_preview(meshes, toy_tex, toy_nrm, props_tex)

    for bm in meshes.values():
        bm.free()


if __name__ == "__main__":
    main()
