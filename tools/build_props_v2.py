import bpy
import bmesh
import math
import os
import struct
import zlib
import numpy as np
from mathutils import Vector, Euler

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
TEMP_DIR = os.environ.get("TEMP", r"C:\Windows\Temp")
PREVIEW_PATH = os.path.join(TEMP_DIR, "tsundere_props_v2_preview.png")


# ==============================================================================
# Pure Stdlib + NumPy Lossless RGBA8 PNG Writer & SDF Helpers
# ==============================================================================

def _png_chunk(tag, data):
    crc = zlib.crc32(tag + data) & 0xFFFFFFFF
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)


def save_rgba_png(path, rgba_u8):
    arr = np.ascontiguousarray(rgba_u8, dtype=np.uint8)
    h, w, ch = arr.shape
    assert ch == 4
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
    y0 = (4 - (row_uv + rowspan)) * tile
    y1 = (4 - row_uv) * tile
    return slice(y0, y1), slice(x0, x1)


# ==============================================================================
# 16-Tile Shaded UV Atlas: tex_absurd_props_v2.png (1024x1024, >=38px margin, 0 #000000)
# ==============================================================================

def build_absurd_props_v2_atlas():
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
        rgb[sy, sx] = np.clip(tile_rgb, 0.045, 1.0)

    # (0, 3) Galvanized Brushed Steel & Threaded Pipe Metal
    aniso = 0.5 + 0.5 * np.sin(tau * 18.0 * u01 + 0.3 * np.sin(tau * 3.0 * v01))
    threads = smoothstep(0.62, 0.85, np.abs(tv)) * (0.5 + 0.5 * np.sin(tau * 26.0 * v01))
    spec_band = np.exp(-(((tu + 0.15) / 0.36) ** 2))
    pipe = lerp_rgb(hex_rgb("#68768A"), hex_rgb("#CFDCE8"), 0.28 + 0.42 * spec_band + 0.30 * aniso)
    pipe = lerp_rgb(pipe, hex_rgb("#485364"), threads * 0.45)
    put(0, 3, pipe)

    # (1, 3) Ornate Golden Za-Warudo Clock Gear & Royal Brass
    spec_g = np.exp(-(((tu * 0.65 + tv * 0.45 - 0.08) / 0.38) ** 2))
    filigree = 0.5 + 0.5 * np.cos(tau * 6.0 * np.hypot(tu, tv))
    gold = lerp_rgb(hex_rgb("#9E5E08"), hex_rgb("#FFE052"), 0.32 + 0.68 * v01)
    gold = lerp_rgb(gold, hex_rgb("#FFF9D2"), spec_g * 0.68 + filigree * 0.10)
    put(1, 3, gold)

    # (2, 3) Electric Golden-Amber Anime Lightning Plasma
    core = smoothstep(0.85, 0.05, np.abs(tu))
    bolt = lerp_rgb(hex_rgb("#FF880C"), hex_rgb("#FFE436"), np.clip(0.4 + 0.6 * v01, 0.0, 1.0))
    bolt = lerp_rgb(bolt, hex_rgb("#FFFFE6"), core * 0.72)
    put(2, 3, bolt)

    # (3, 3) Diagonal Tactical Black-and-Yellow Hazard Stripes (min #222633, NEVER #000000!)
    diag = ((u01 * 5.0 + v01 * 5.0) % 1.0)
    stripe_m = smoothstep(0.46, 0.54, diag) * smoothstep(0.98, 0.90, diag)
    haz = lerp_rgb(hex_rgb("#222634"), hex_rgb("#FFC814"), stripe_m)
    put(3, 3, haz)

    # (0, 2) Glossy Big Red Dome Launch Button & Red Police Beacon
    rr = np.hypot(tu, tv)
    red_b = lerp_rgb(hex_rgb("#8F0620"), hex_rgb("#FF1E48"), smoothstep(1.15, 0.08, rr))
    glint_r = smoothstep(0.42, 0.06, np.hypot(tu + 0.24, tv - 0.24))
    red_b = lerp_rgb(red_b, hex_rgb("#FFD6E0"), glint_r * 0.78)
    put(0, 2, red_b)

    # (1, 2) Glowing Police Sapphire-Blue Siren Beacon
    blue_b = lerp_rgb(hex_rgb("#0A2C96"), hex_rgb("#1C88FF"), smoothstep(1.15, 0.08, rr))
    glint_b = smoothstep(0.42, 0.06, np.hypot(tu - 0.22, tv - 0.24))
    blue_b = lerp_rgb(blue_b, hex_rgb("#DCFAFF"), glint_b * 0.80)
    put(1, 2, blue_b)

    # (2, 2) Festive Candy-Striped & Rainbow Polka-Dot Party Hat
    c_diag = ((u01 * 4.0 - v01 * 3.0) % 1.0)
    c_str = smoothstep(0.42, 0.50, c_diag) * smoothstep(0.96, 0.88, c_diag)
    party = lerp_rgb(hex_rgb("#FFF5FA"), hex_rgb("#FF3D88"), c_str)
    for px_c, py_c, dcol in [
        (-0.42, 0.40, "#24E8FF"), (0.34, 0.44, "#FFD624"), (-0.06, 0.06, "#38F59A"),
        (-0.44, -0.34, "#FFD624"), (0.36, -0.30, "#24E8FF"), (0.04, -0.48, "#FF58C8"),
    ]:
        dm = smoothstep(0.20, 0.14, np.hypot(tu - px_c, tv - py_c))
        party = lerp_rgb(party, hex_rgb(dcol), dm * 0.96)
    put(2, 2, party)

    # (3, 2) Pearlescent Magical-Girl Pink-Gold Butterfly Wing Membrane + Heart Veins
    wing = np.where(
        (v01 > 0.5)[..., None],
        lerp_rgb(hex_rgb("#FF85D8"), hex_rgb("#FFF4C2"), (v01 - 0.5) * 2.0),
        lerp_rgb(hex_rgb("#78E8FF"), hex_rgb("#FF85D8"), v01 * 2.0),
    )
    vein_rings = smoothstep(0.12, 0.03, np.abs(np.sin(rr * math.pi * 3.2)))
    hx_w, hy_w = tu * 2.2, tv * 2.2 + 0.20
    heq_w = (hx_w * hx_w + hy_w * hy_w - 0.36) ** 3 - (hx_w * hx_w) * (hy_w ** 3)
    wing = lerp_rgb(wing, hex_rgb("#FFFDF2"), np.maximum(vein_rings * 0.45, smoothstep(0.03, -0.02, heq_w) * 0.82))
    put(3, 2, wing)

    # (0, 1) Pastel Sakura Baby Pacifier Shield & Fluffy Pink Pom-Pom
    paci = lerp_rgb(hex_rgb("#EB68A0"), hex_rgb("#FFD2E6"), 0.3 + 0.7 * smoothstep(1.1, 0.1, rr))
    put(0, 1, paci)

    # (1, 1) Silicone Honey-Amber Pacifier Nipple
    nip = lerp_rgb(hex_rgb("#D48E38"), hex_rgb("#FFF0C2"), 0.25 + 0.75 * smoothstep(1.0, 0.05, rr))
    put(1, 1, nip)

    # (2, 1) Boombox Ribbed Woofer Speaker Cone & Chrome Dust Cap
    cone_ribs = 0.5 + 0.5 * np.cos(rr * math.pi * 10.0)
    spk = lerp_rgb(hex_rgb("#202432"), hex_rgb("#48516A"), 0.30 + 0.55 * cone_ribs)
    chrome_bezel = smoothstep(0.56, 0.61, rr) * smoothstep(0.70, 0.65, rr)
    dust_cap = smoothstep(0.22, 0.17, rr)
    spk = lerp_rgb(spk, hex_rgb("#DCE6F2"), chrome_bezel * 0.90 + dust_cap * 0.35)
    put(2, 1, spk)

    # (3, 1) Boombox Neon Equalizer Bars & Cyber Deck Panel
    deck = lerp_rgb(hex_rgb("#1D2233"), hex_rgb("#2C334A"), v01)
    for b_i in range(7):
        bx_c = -0.54 + b_i * 0.18
        bh = -0.35 + 0.78 * (0.45 + 0.55 * abs(math.sin(b_i * 1.3 + 0.6)))
        in_x = smoothstep(0.065, 0.045, np.abs(tu - bx_c))
        in_y = smoothstep(-0.48, -0.44, tv) * smoothstep(bh + 0.03, bh - 0.02, tv)
        seg_led = smoothstep(0.18, 0.35, ((v01 * 16.0) % 1.0))
        b_col = lerp_rgb(hex_rgb("#2EFF96"), hex_rgb("#FF38A8"), np.clip((tv + 0.45) / 0.95, 0.0, 1.0))
        deck = lerp_rgb(deck, b_col, in_x * in_y * (0.35 + 0.65 * seg_led))
    put(3, 1, deck)

    # (0, 0) Moody Dark Slate-Blue Stormcloud Billow
    cloud = lerp_rgb(hex_rgb("#354059"), hex_rgb("#7E92B5"), smoothstep(-0.75, 0.75, tv))
    cloud = lerp_rgb(cloud, hex_rgb("#9EB2D4"), smoothstep(0.65, 0.08, np.hypot(tu * 0.8, tv - 0.35)) * 0.45)
    put(0, 0, cloud)

    # (1, 0) Royal Crimson Velvet & Faceted Ruby Gem
    facets = 0.5 + 0.5 * np.cos(4.0 * np.arctan2(tu, tv)) * smoothstep(0.8, 0.1, rr)
    ruby = lerp_rgb(hex_rgb("#780622"), hex_rgb("#F21B54"), 0.25 + 0.75 * smoothstep(1.1, 0.05, rr))
    ruby = lerp_rgb(ruby, hex_rgb("#FFB8D0"), facets * 0.42)
    put(1, 0, ruby)

    # (2, 0) Heavy Forged Blacksmith Cast-Iron:
    # Upper sub-band (tv in [+0.14, +0.66]) = pure dark forged cast-iron for anvil horn/top/base;
    # Lower sub-band (tv in [-0.62, -0.06]) = crisp white "100t" cartoon stencil for anvil waist!
    grain_fe = 0.5 + 0.5 * (np.sin(tau * 19.0 * u01) * np.cos(tau * 17.0 * v01))
    iron = lerp_rgb(hex_rgb("#242936"), hex_rgb("#4E5870"), 0.32 + 0.48 * v01 + 0.20 * grain_fe)
    yc = -0.34
    st_w = 0.032
    # Bold '1' at x = -0.36
    d_1 = np.minimum(
        seg_dist(tu, tv, -0.36, yc - 0.16, -0.36, yc + 0.16),
        np.minimum(seg_dist(tu, tv, -0.43, yc + 0.09, -0.36, yc + 0.16), seg_dist(tu, tv, -0.42, yc - 0.16, -0.30, yc - 0.16)),
    )
    # First '0' at x = -0.14
    d_0a = np.abs(np.hypot((tu + 0.14) / 0.092, (tv - yc) / 0.160) - 1.0) * 0.115
    # Second '0' at x = +0.10
    d_0b = np.abs(np.hypot((tu - 0.10) / 0.092, (tv - yc) / 0.160) - 1.0) * 0.115
    # 't' at x = +0.33
    d_t = np.minimum(seg_dist(tu, tv, +0.33, yc - 0.16, +0.33, yc + 0.15), seg_dist(tu, tv, +0.24, yc + 0.05, +0.42, yc + 0.05))
    d_txt = np.minimum(np.minimum(d_1, d_0a), np.minimum(d_0b, d_t))
    iron = lerp_rgb(iron, hex_rgb("#F7F2EA"), smoothstep(st_w, st_w * 0.42, d_txt) * 0.95)
    put(2, 0, iron)

    # (3, 0) Sci-Fi Holographic Cyan-Pink Radar Sweep Screen
    holo = lerp_rgb(hex_rgb("#102438"), hex_rgb("#1A3F5E"), smoothstep(1.1, 0.0, rr))
    grid_r = smoothstep(0.022, 0.008, np.minimum(np.abs(rr - 0.22), np.minimum(np.abs(rr - 0.42), np.abs(rr - 0.60))))
    cross_h = smoothstep(0.016, 0.005, np.minimum(np.abs(tu), np.abs(tv))) * smoothstep(0.64, 0.58, rr)
    sweep_ang = np.arctan2(tv, tu)
    sweep_trail = np.exp(-(((sweep_ang - 0.65) % tau) / 0.65)) * smoothstep(0.62, 0.56, rr)
    sweep_line = smoothstep(0.022, 0.008, seg_dist(tu, tv, 0.0, 0.0, 0.46, 0.36))
    holo = lerp_rgb(holo, hex_rgb("#2CEEFF"), np.clip(grid_r * 0.75 + cross_h * 0.55 + sweep_trail * 0.48 + sweep_line * 0.95, 0.0, 1.0))
    # Bright pink Tsundere radar blip dot + ring at (0.24, 0.20)
    blip_d = np.hypot(tu - 0.24, tv - 0.20)
    blip = np.maximum(smoothstep(0.065, 0.042, blip_d), smoothstep(0.020, 0.007, np.abs(blip_d - 0.11)))
    holo = lerp_rgb(holo, hex_rgb("#FF45A4"), blip)
    put(3, 0, holo)

    out_rgba = np.concatenate(
        [np.clip(rgb * 255.0, 10.0, 255.0).astype(np.uint8), np.full((N, N, 1), 255, dtype=np.uint8)],
        axis=-1,
    )
    out_path = os.path.join(ASSETS_DIR, "tex_absurd_props_v2.png")
    save_rgba_png(out_path, out_rgba)
    print(f"Saved {out_path} (min RGB byte={int(out_rgba[..., :3].min())} > 0 -> zero #000000!)")
    return out_path


# ==============================================================================
# Coordinate Conversion, Watertight Manifold Geometry Primitives & CSM1 Export
# ==============================================================================

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def u2b(v):
    return Vector((float(v[0]), float(-v[2]), float(v[1])))


def b2u(v):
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


def superellipse_prof(n_seg=20, power=4.2):
    # Note: for |x|^p + |y|^p = 1, p=2 is a circle and p>2 (e.g. 3.5..6.0) is a convex rounded squircle!
    p_eff = max(2.2, float(power)) if power < 2.0 else float(power)
    exp = 2.0 / p_eff
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        ca, sa = math.cos(a), math.sin(a)
        pts.append((math.copysign(abs(ca) ** exp, ca), math.copysign(abs(sa) ** exp, sa)))
    return pts


def rounded_rect_xy_pts(hx, hy, r_corner, n_arc=4):
    """Exact flat-sided rounded rectangle perimeter (4*n_arc distinct CCW vertices)."""
    rc = max(1e-4, min(float(r_corner), min(hx, hy) * 0.48))
    cx, cy = hx - rc, hy - rc
    pts = []
    quads = [
        (cx, cy, 0.0, 0.5 * math.pi),
        (-cx, cy, 0.5 * math.pi, math.pi),
        (-cx, -cy, math.pi, 1.5 * math.pi),
        (cx, -cy, 1.5 * math.pi, 2.0 * math.pi),
    ]
    for qx, qy, a0, a1 in quads:
        for k in range(n_arc):
            t = k / max(1, n_arc - 1)
            a = a0 + (a1 - a0) * t
            pts.append((qx + rc * math.cos(a), qy + rc * math.sin(a)))
    return pts


def airfoil_prof(n_seg=18, camber=0.05):
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        x = math.cos(a)
        thick = 0.52 + 0.48 * (0.5 * (x + 1.0)) ** 0.5
        y = math.sin(a) * thick + camber * (1.0 - x * x)
        pts.append((x, y))
    return pts


def add_closed_tube_u(
    bm,
    uv_layer,
    centers_u,
    radii_xy,
    profile_or_list,
    tile=(0, 3),
    up_hint_u=(0.0, 1.0, 0.0),
    twists=None,
    tip_ext=0.003,
    smooth=True,
    start_tile=None,
    end_tile=None,
):
    n_rings = len(centers_u)
    profs = profile_or_list if isinstance(profile_or_list[0], list) else [profile_or_list] * n_rings
    n_seg = len(profs[0])
    u_rng, v_rng = tile_uv_box(tile[0], tile[1])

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

    for is_end, cap_tile in [(False, start_tile), (True, end_tile)]:
        ring = rings[-1] if is_end else rings[0]
        c_pos = centers_b[-1] + tans_b[-1] * tip_ext if is_end else centers_b[0] - tans_b[0] * tip_ext
        vc = bm.verts.new(c_pos)
        if cap_tile is not None:
            eu, ev = tile_uv_box(cap_tile[0], cap_tile[1])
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


def add_closed_torus_u(bm, uv_layer, center_u, normal_u, major_r, minor_rx, minor_ry, n_maj=28, n_min=12, tile=(1, 3)):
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


def add_ellipsoid_u(bm, uv_layer, center_u, radii_u, rot_deg_u=(0.0, 0.0, 0.0), n_lat=12, n_lon=20, tile=(0, 2), flat_bottom=0.0):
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
            ly = bot_y + 0.12 * (ly - bot_y)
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


def resolve_uv_range(tile_spec):
    """Accept either (col, row_uv) or (col, row_uv, v_sub0, v_sub1) within the safe dilated tile box."""
    u_rng, v_rng = tile_uv_box(tile_spec[0], tile_spec[1])
    if len(tile_spec) == 4:
        va = v_rng[0] + (v_rng[1] - v_rng[0]) * tile_spec[2]
        vb = v_rng[0] + (v_rng[1] - v_rng[0]) * tile_spec[3]
        return u_rng, (va, vb)
    return u_rng, v_rng


def add_beveled_box_u(
    bm,
    uv_layer,
    center_u,
    half_extents_u,
    rot_deg_u=(0.0, 0.0, 0.0),
    bevel_frac=0.14,
    corner_frac=0.14,
    tile=(3, 3),
    front_tile=None,
    back_tile=None,
    smooth=False,
):
    """Watertight architectural chamfered/rounded rectangular 3D box (flat rectangular faces + uniform 3D corner/edge bevels!) with un-mirrored +Z/-Z decal UVs."""
    cu = Vector(center_u)
    hx, hy, hz = half_extents_u
    rot = Euler(tuple(math.radians(a) for a in rot_deg_u), "XYZ").to_matrix()

    b = min(hx, hy, hz) * max(0.03, min(0.42, bevel_frac))
    rc_base = min(hx, hy) * max(0.04, min(0.42, corner_frac))
    z_slices = [
        (-hz, max(1e-4, hx - b), max(1e-4, hy - b), max(1e-4, rc_base * 0.75)),
        (-hz + b, hx, hy, rc_base),
        (+hz - b, hx, hy, rc_base),
        (+hz, max(1e-4, hx - b), max(1e-4, hy - b), max(1e-4, rc_base * 0.75)),
    ]
    n_arc = 4
    n_seg = 4 * n_arc
    u_rng, v_rng = resolve_uv_range(tile)

    rings = []
    ring_xy = []
    for zv, shx, shy, src in z_slices:
        pts_xy = rounded_rect_xy_pts(shx, shy, src, n_arc=n_arc)
        rv = [bm.verts.new(u2b(cu + rot @ Vector((lx, ly, zv)))) for lx, ly in pts_xy]
        rings.append(rv)
        ring_xy.append(pts_xy)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        w0 = v_rng[0] + (v_rng[1] - v_rng[0]) * (i / 3.0)
        w1 = v_rng[0] + (v_rng[1] - v_rng[0]) * ((i + 1) / 3.0)
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            u0 = u_rng[0] + (u_rng[1] - u_rng[0]) * (j / float(n_seg))
            u1 = u_rng[0] + (u_rng[1] - u_rng[0]) * ((j + 1) / float(n_seg))
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = smooth
            for lp, uv in zip(f.loops, [(u0, w0), (u1, w0), (u1, w1), (u0, w1)]):
                lp[uv_layer].uv = uv

    for is_front, c_tile in [(False, back_tile if back_tile is not None else tile), (True, front_tile if front_tile is not None else tile)]:
        ring = rings[-1] if is_front else rings[0]
        rxy = ring_xy[-1] if is_front else ring_xy[0]
        zc = +hz + 0.0015 if is_front else -hz - 0.0015
        vc = bm.verts.new(u2b(cu + rot @ Vector((0.0, 0.0, zc))))
        cu_rng, cv_rng = resolve_uv_range(c_tile)

        def planar_uv(lx, ly, front=is_front):
            # Un-mirrored in Left-Handed Unity when viewed from +Z (front=True -> viewer's right on screen is -lx) or -Z (front=False -> viewer's right is +lx)
            nx = (-lx / max(1e-5, hx - b)) if front else (+lx / max(1e-5, hx - b))
            ny = ly / max(1e-5, hy - b)
            tu_p = max(0.0, min(1.0, 0.5 + 0.48 * nx))
            tv_p = max(0.0, min(1.0, 0.5 + 0.48 * ny))
            return (cu_rng[0] + (cu_rng[1] - cu_rng[0]) * tu_p, cv_rng[0] + (cv_rng[1] - cv_rng[0]) * tv_p)

        for j in range(n_seg):
            jn = (j + 1) % n_seg
            p0, p1 = rxy[j], rxy[jn]
            verts_f = (ring[j], ring[jn], vc) if is_front else (ring[jn], ring[j], vc)
            uvs_f = [planar_uv(*p0), planar_uv(*p1), planar_uv(0.0, 0.0)] if is_front else [planar_uv(*p1), planar_uv(*p0), planar_uv(0.0, 0.0)]
            f = bm.faces.new(verts_f)
            f.smooth = smooth
            for lp, uv in zip(f.loops, uvs_f):
                lp[uv_layer].uv = uv


def add_faceted_bolt_u(bm, uv_layer, tip_bottom_u, stations, tip_top_u, tile=(2, 3)):
    """Watertight razor-sharp 3D faceted diamond-ridge anime lightning bolt (glowing center ridge + crisp zig-zag edges)."""
    u_rng, v_rng = tile_uv_box(tile[0], tile[1])
    u_mid = 0.5 * (u_rng[0] + u_rng[1])
    u_left = u_rng[0] + 0.06 * (u_rng[1] - u_rng[0])
    u_right = u_rng[1] - 0.06 * (u_rng[1] - u_rng[0])

    v_bot = bm.verts.new(u2b(tip_bottom_u))
    v_top = bm.verts.new(u2b(tip_top_u))

    rings = []
    n_st = len(stations)
    for lx, ly, rx, ry, z_th, z_off in stations:
        cx, cy = 0.5 * (lx + rx), 0.5 * (ly + ry)
        vL = bm.verts.new(u2b((lx, ly, z_off)))
        vF = bm.verts.new(u2b((cx, cy, z_off + z_th)))
        vR = bm.verts.new(u2b((rx, ry, z_off)))
        vB = bm.verts.new(u2b((cx, cy, z_off - z_th)))
        rings.append((vL, vF, vR, vB))

    ring_u = [u_left, u_mid, u_right, u_mid]

    def w_of(idx):
        return v_rng[0] + (v_rng[1] - v_rng[0]) * (idx / float(n_st + 1))

    # Bottom tip triangles
    r0 = rings[0]
    for k in range(4):
        kn = (k + 1) % 4
        f = bm.faces.new((v_bot, r0[kn], r0[k]))
        f.smooth = False
        for lp, uv in zip(f.loops, [(u_mid, w_of(0)), (ring_u[kn], w_of(1)), (ring_u[k], w_of(1))]):
            lp[uv_layer].uv = uv

    # Faceted zig-zag body quads
    for i in range(n_st - 1):
        ra, rb = rings[i], rings[i + 1]
        wa, wb = w_of(i + 1), w_of(i + 2)
        for k in range(4):
            kn = (k + 1) % 4
            f = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.smooth = False
            for lp, uv in zip(f.loops, [(ring_u[k], wa), (ring_u[kn], wa), (ring_u[kn], wb), (ring_u[k], wb)]):
                lp[uv_layer].uv = uv

    # Top crown cap triangles
    rl = rings[-1]
    for k in range(4):
        kn = (k + 1) % 4
        f = bm.faces.new((v_top, rl[k], rl[kn]))
        f.smooth = False
        for lp, uv in zip(f.loops, [(u_mid, w_of(n_st + 1)), (ring_u[k], w_of(n_st)), (ring_u[kn], w_of(n_st))]):
            lp[uv_layer].uv = uv


def add_beveled_star_polygon_xy(bm, uv_layer, poly_xy, z_center, z_half, bevel=0.008, tile=(3, 2), xy_bounds=None, smooth=False):
    """Watertight beveled 3D extrusion of any star-shaped 2D polygon in XY around its interior centroid."""
    cx = sum(p[0] for p in poly_xy) / len(poly_xy)
    cy = sum(p[1] for p in poly_xy) / len(poly_xy)
    if xy_bounds is None:
        xs = [p[0] for p in poly_xy]
        ys = [p[1] for p in poly_xy]
        xy_bounds = (min(xs), max(xs), min(ys), max(ys))
    xmin, xmax, ymin, ymax = xy_bounds
    u_rng, v_rng = tile_uv_box(tile[0], tile[1])

    def map_uv(x, y):
        tx = max(0.0, min(1.0, (x - xmin) / max(1e-5, xmax - xmin)))
        ty = max(0.0, min(1.0, (y - ymin) / max(1e-5, ymax - ymin)))
        return (u_rng[0] + (u_rng[1] - u_rng[0]) * tx, v_rng[0] + (v_rng[1] - v_rng[0]) * ty)

    n = len(poly_xy)
    slices = [
        (z_center - z_half, 0.85),
        (z_center - z_half + bevel, 1.00),
        (z_center + z_half - bevel, 1.00),
        (z_center + z_half, 0.85),
    ]
    rings = []
    for zv, shrink in slices:
        ring = []
        for px, py in poly_xy:
            sx = cx + (px - cx) * shrink
            sy = cy + (py - cy) * shrink
            ring.append((bm.verts.new(u2b((sx, sy, zv))), sx, sy))
        rings.append(ring)

    vf = bm.verts.new(u2b((cx, cy, z_center - z_half - 0.002)))
    vb = bm.verts.new(u2b((cx, cy, z_center + z_half + 0.002)))

    for j in range(n):
        jn = (j + 1) % n
        v0, x0, y0 = rings[0][j]
        v1, x1, y1 = rings[0][jn]
        ff = bm.faces.new((vf, v1, v0))
        ff.smooth = smooth
        for lp, uv in zip(ff.loops, [map_uv(cx, cy), map_uv(x1, y1), map_uv(x0, y0)]):
            lp[uv_layer].uv = uv

        w0, bx0, by0 = rings[-1][j]
        w1, bx1, by1 = rings[-1][jn]
        fb = bm.faces.new((vb, w0, w1))
        fb.smooth = smooth
        for lp, uv in zip(fb.loops, [map_uv(cx, cy), map_uv(bx0, by0), map_uv(bx1, by1)]):
            lp[uv_layer].uv = uv

        for ri in range(len(rings) - 1):
            a0, ax0, ay0 = rings[ri][j]
            a1, ax1, ay1 = rings[ri][jn]
            b0, bx0_, by0_ = rings[ri + 1][j]
            b1, bx1_, by1_ = rings[ri + 1][jn]
            fs = bm.faces.new((a0, a1, b1, b0))
            fs.smooth = smooth
            for lp, uv in zip(fs.loops, [map_uv(ax0, ay0), map_uv(ax1, ay1), map_uv(bx1_, by1_), map_uv(bx0_, by0_)]):
                lp[uv_layer].uv = uv


def validate_bmesh(bm, name):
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
            bv = loop_v = lp.vert
            pu = b2u(loop_v.co)
            nb = loop_v.normal if face.smooth else face.normal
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
    flags = 3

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
        f.write(struct.pack("<i", 0))


# ==============================================================================
# 14 Wave A Prop Mesh Builders
# ==============================================================================

def build_prop_metal_pipe():
    """1. ~1.25m galvanized steel pipe with flared threaded collars, centered at (0,0,0) along X."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Profile along X from -0.625 to +0.625 with recessed hollow dark bore cavities at both ends & flared couplings!
    xs = [-0.575, -0.623, -0.618, -0.535, -0.520, -0.460, 0.000, +0.460, +0.520, +0.535, +0.618, +0.623, +0.575]
    rs = [ 0.050,  0.064,  0.084,  0.084,  0.064,  0.062, 0.062,  0.062,  0.064,  0.084,  0.084,  0.064,  0.050]
    # Build main cylinder body (-0.622 .. +0.622) with dark recessed end caps
    xs_main = [-0.623, -0.618, -0.535, -0.520, -0.460, 0.000, +0.460, +0.520, +0.535, +0.618, +0.623]
    rs_main = [ 0.066,  0.084,  0.084,  0.064,  0.062, 0.062,  0.062,  0.064,  0.084,  0.084,  0.066]
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((x, 0.0, 0.0)) for x in xs_main],
        [(r, r) for r in rs_main],
        circle_prof(26), tile=(0, 3), start_tile=(2, 1), end_tile=(2, 1), tip_ext=-0.032,
    )
    # 3 raised thread rings on each flared coupling collar + center pipe union ring!
    for sx in (-1.0, 1.0):
        for tx in (0.552, 0.578, 0.604):
            add_closed_torus_u(bm, uv_layer, (sx * tx, 0.0, 0.0), (1, 0, 0), major_r=0.085, minor_rx=0.006, minor_ry=0.006, n_maj=24, n_min=8, tile=(0, 3))
        add_closed_torus_u(bm, uv_layer, (sx * 0.621, 0.0, 0.0), (1, 0, 0), major_r=0.072, minor_rx=0.012, minor_ry=0.006, n_maj=24, n_min=10, tile=(0, 3))
    add_closed_torus_u(bm, uv_layer, (0.0, 0.0, 0.0), (1, 0, 0), major_r=0.068, minor_rx=0.011, minor_ry=0.024, n_maj=24, n_min=10, tile=(0, 3))

    return validate_bmesh(bm, "prop_metal_pipe")


def build_prop_zawarudo_clock():
    """2. ~1.15m ornate golden Roman clock gear halo ring + 12 notches + clock hands + 3 suspended throwing knives, centered at (0,0,0)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Outer golden halo ring (r=0.43) + inner Roman ring (r=0.25) + central ornate hub
    add_closed_torus_u(bm, uv_layer, (0.0, 0.0, 0.0), (0, 0, 1), major_r=0.43, minor_rx=0.036, minor_ry=0.028, n_maj=42, n_min=12, tile=(1, 3))
    add_closed_torus_u(bm, uv_layer, (0.0, 0.0, 0.0), (0, 0, 1), major_r=0.25, minor_rx=0.020, minor_ry=0.020, n_maj=32, n_min=10, tile=(1, 3))
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.0, 0.0), (0.072, 0.072, 0.042), n_lat=10, n_lon=16, tile=(1, 3))

    # 12 bold golden cogwheel gear teeth / Roman hour markers + 4 cardinal filigree spokes
    for k in range(12):
        ang = k * (math.pi / 6.0)
        dx, dy = math.cos(ang), math.sin(ang)
        is_card = (k % 3 == 0)
        r_in = 0.06 if is_card else 0.38
        r_out = 0.525 if is_card else 0.500
        w = 0.028 if is_card else 0.024
        add_closed_tube_u(
            bm, uv_layer,
            [Vector((dx * r_in, dy * r_in, 0.0)), Vector((dx * r_out, dy * r_out, 0.0))],
            [(w, 0.020), (w * 0.78, 0.016)],
            superellipse_prof(12, 4.5), tile=(1, 3), smooth=False,
        )

    # Bold Ornate Spade Clock Hands (Minute hand pointing ~11:05, Hour hand ~2:00)
    for ang_deg, h_len, hw in [(112.0, 0.37, 0.034), (24.0, 0.24, 0.038)]:
        ar = math.radians(ang_deg)
        dx, dy = math.cos(ar), math.sin(ar)
        pts = [
            Vector((-dx * 0.06, -dy * 0.06, 0.026)),
            Vector((dx * h_len * 0.62, dy * h_len * 0.62, 0.026)),
            Vector((dx * h_len, dy * h_len, 0.026)),
        ]
        add_closed_tube_u(bm, uv_layer, pts, [(hw * 0.55, 0.012), (hw, 0.014), (0.006, 0.007)], superellipse_prof(10, 3.8), tile=(1, 3), smooth=False)

    # 3 Bold Iconic Suspended Silver/Crimson DIO Throwing Knives poised around the clock halo (~1.16m total span!)
    for k_ang, z_off in [(36.0, +0.052), (154.0, -0.052), (270.0, +0.048)]:
        ar = math.radians(k_ang)
        dir_in = Vector((-math.cos(ar), -math.sin(ar), 0.0)).normalized()
        perp = Vector((-dir_in.y, dir_in.x, 0.0))
        pommel_p = -dir_in * 0.575 + Vector((0.0, 0.0, z_off))
        hilt_end = -dir_in * 0.545 + Vector((0.0, 0.0, z_off))
        guard_p = -dir_in * 0.405 + Vector((0.0, 0.0, z_off))
        blade_mid = -dir_in * 0.255 + Vector((0.0, 0.0, z_off))
        blade_tip = -dir_in * 0.135 + Vector((0.0, 0.0, z_off))

        # Golden pommel ring
        add_closed_torus_u(bm, uv_layer, pommel_p, (0, 0, 1), major_r=0.026, minor_rx=0.008, minor_ry=0.008, n_maj=16, n_min=8, tile=(1, 3))
        # Crimson-wrapped knife grip
        add_closed_tube_u(bm, uv_layer, [hilt_end, guard_p], [(0.026, 0.016), (0.030, 0.018)], superellipse_prof(12, 4.2), tile=(1, 0), up_hint_u=(0, 0, 1))
        # Wide golden crossguard
        add_closed_tube_u(bm, uv_layer, [guard_p - perp * 0.072, guard_p + perp * 0.072], [(0.016, 0.020)] * 2, superellipse_prof(10, 4.5), tile=(1, 3), up_hint_u=(0, 0, 1))
        # Wide gleaming double-edged steel dagger blade (diamond cross-section!)
        diamond_4 = [(0.0, 1.0), (-1.0, 0.0), (0.0, -1.0), (1.0, 0.0)]
        add_closed_tube_u(
            bm, uv_layer,
            [guard_p, blade_mid, blade_tip],
            [(0.016, 0.046), (0.014, 0.040), (0.003, 0.004)],
            diamond_4, tile=(0, 3), up_hint_u=(0, 0, 1), smooth=False,
        )

    return validate_bmesh(bm, "prop_zawarudo_clock")


def build_prop_lightning_bolt():
    """3. ~2.40m sharp multi-segment beveled golden anime lightning bolt, tip at y=0.0 up to y=+2.40."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Classic bold 3-tier comic/anime thunderbolt silhouette with glowing 3D diamond center ridge (y = 0.000 .. 2.400)!
    # Each zig-zag step-back keeps a solid >=14cm overlapping shaft core while jutting sharp 15..20cm horizontal barbs!
    main_stations = [
        (-0.045, 0.22, +0.065, 0.20, 0.038, 0.00),
        (+0.010, 0.85, +0.265, 0.81, 0.068, 0.00),
        (-0.175, 0.89, +0.145, 0.85, 0.072, 0.00),
        (+0.020, 1.62, +0.325, 1.58, 0.086, 0.00),
        (-0.195, 1.66, +0.175, 1.62, 0.090, 0.00),
        (-0.025, 2.38, +0.305, 2.32, 0.094, 0.00),
    ]
    add_faceted_bolt_u(bm, uv_layer, (0.00, 0.000, 0.00), main_stations, (+0.135, 2.400, 0.00), tile=(2, 3))

    # Right branching crackling plasma fork anchored deep inside tier-2 trunk
    fork_r = [
        (+0.30, 1.10, +0.38, 1.07, 0.026, +0.01),
        (+0.18, 1.32, +0.28, 1.29, 0.036, +0.005),
        (+0.08, 1.50, +0.20, 1.47, 0.048,  0.00),
    ]
    add_faceted_bolt_u(bm, uv_layer, (+0.42, 0.90, +0.02), fork_r, (+0.12, 1.56, 0.00), tile=(2, 3))

    # Left branching crackling plasma fork anchored deep inside tier-1/2 notch
    fork_l = [
        (-0.29, 0.58, -0.21, 0.55, 0.024, -0.01),
        (-0.18, 0.76, -0.08, 0.73, 0.034, -0.005),
        (-0.10, 0.88, +0.04, 0.85, 0.044,  0.00),
    ]
    add_faceted_bolt_u(bm, uv_layer, (-0.35, 0.42, -0.02), fork_l, (-0.02, 0.93, 0.00), tile=(2, 3))

    return validate_bmesh(bm, "prop_lightning_bolt")


def build_prop_nuke_briefcase():
    """4. ~0.78m open black-and-yellow hazard-striped tactical briefcase grounded at y=0, lid angled +115 deg, Big Red Launch Button in center."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Lower hazard-striped tactical rectangular briefcase base grounded at y = 0.00 (x in [-0.39, +0.39], y in [0.00, 0.14])
    add_beveled_box_u(bm, uv_layer, (0.0, 0.072, 0.0), (0.390, 0.072, 0.255), bevel_frac=0.16, corner_frac=0.10, tile=(3, 3), smooth=False)

    # Recessed dark gunmetal inner control deck plate on top of lower case
    add_beveled_box_u(bm, uv_layer, (0.0, 0.146, 0.01), (0.345, 0.014, 0.215), bevel_frac=0.16, corner_frac=0.08, tile=(2, 0, 0.62, 0.92), smooth=False)

    # Front carry handle + 2 golden security latches facing +Z + 2 rear hinges
    h_pts = [Vector((-0.11, 0.075, +0.250)), Vector((-0.10, 0.075, +0.308)), Vector((+0.10, 0.075, +0.308)), Vector((+0.11, 0.075, +0.250))]
    add_closed_tube_u(bm, uv_layer, h_pts, [(0.016, 0.014)] * 4, circle_prof(10), tile=(0, 3))
    for sx in (-1.0, 1.0):
        add_beveled_box_u(bm, uv_layer, (sx * 0.245, 0.095, +0.258), (0.034, 0.028, 0.015), tile=(1, 3))
        add_closed_tube_u(bm, uv_layer, [Vector((sx * 0.25 - 0.04, 0.145, -0.245)), Vector((sx * 0.25 + 0.04, 0.145, -0.245))], [(0.022, 0.022)] * 2, circle_prof(12), tile=(0, 3))

    # 2. Hazard Guard Collar + Massive Glowing Glossy Big Red Dome Launch Button in center!
    add_closed_torus_u(bm, uv_layer, (0.0, 0.166, 0.02), (0, 1, 0), major_r=0.158, minor_rx=0.024, minor_ry=0.024, n_maj=28, n_min=10, tile=(3, 3))
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.155, 0.02), (0.144, 0.102, 0.144), n_lat=14, n_lon=24, tile=(0, 2), flat_bottom=0.82)

    # Armed brass key-switch cylinders + status beacon LEDs beside the Big Red Button
    for sx, led_tile in [(-1.0, (0, 2)), (1.0, (1, 2))]:
        add_closed_tube_u(bm, uv_layer, [Vector((sx * 0.265, 0.15, -0.05)), Vector((sx * 0.265, 0.210, -0.03))], [(0.018, 0.018), (0.014, 0.014)], circle_prof(10), tile=(1, 3))
        add_ellipsoid_u(bm, uv_layer, (sx * 0.265, 0.162, +0.09), (0.024, 0.018, 0.024), n_lat=8, n_lon=12, tile=led_tile)

    # 3. Hinged Upper Rectangular Briefcase Lid opened +115 deg (pitched 25 deg back from vertical!) with inset holographic target screen!
    lid_c = (0.0, 0.145 + 0.215, -0.245 - 0.100)
    add_beveled_box_u(bm, uv_layer, lid_c, (0.386, 0.225, 0.034), rot_deg_u=(-25.0, 0.0, 0.0), bevel_frac=0.18, corner_frac=0.10, tile=(3, 3), smooth=False)
    scr_c = (0.0, 0.145 + 0.215 - 0.016 * math.sin(math.radians(25.0)), -0.245 - 0.100 + 0.026 * math.cos(math.radians(25.0)))
    add_beveled_box_u(bm, uv_layer, scr_c, (0.315, 0.165, 0.018), rot_deg_u=(-25.0, 0.0, 0.0), bevel_frac=0.18, corner_frac=0.08, tile=(2, 0, 0.62, 0.92), front_tile=(3, 0), smooth=False)

    return validate_bmesh(bm, "prop_nuke_briefcase")


def build_prop_siren_beacon():
    """5. ~0.46m twin red+blue police/fire emergency lightbar with metallic divider & base at y=0."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Brushed chrome/steel mounting base grounded at y = 0.00 (width ~0.46m: x in [-0.23, +0.23])
    add_beveled_box_u(bm, uv_layer, (0.0, 0.032, 0.0), (0.230, 0.032, 0.115), bevel_frac=0.22, tile=(0, 3), smooth=True)
    # Central chrome siren speaker housing divider
    add_beveled_box_u(bm, uv_layer, (0.0, 0.115, 0.0), (0.042, 0.075, 0.098), bevel_frac=0.22, tile=(0, 3), front_tile=(2, 1), smooth=True)

    # Left Red Beacon Dome (-X, tile (0, 2)) & Right Blue Police Beacon Dome (+X, tile (1, 2))
    for sx, b_tile in [(-1.0, (0, 2)), (+1.0, (1, 2))]:
        cx = sx * 0.132
        add_closed_torus_u(bm, uv_layer, (cx, 0.066, 0.0), (0, 1, 0), major_r=0.082, minor_rx=0.012, minor_ry=0.012, n_maj=22, n_min=8, tile=(0, 3))
        pts = [Vector((cx, 0.062, 0.0)), Vector((cx, 0.145, 0.0)), Vector((cx, 0.205, 0.0)), Vector((cx, 0.232, 0.0))]
        rads = [(0.082, 0.082), (0.078, 0.078), (0.064, 0.064), (0.032, 0.032)]
        add_closed_tube_u(bm, uv_layer, pts, rads, circle_prof(22), tile=b_tile, tip_ext=0.008)

    return validate_bmesh(bm, "prop_siren_beacon")


def build_prop_party_hat():
    """6. ~0.52m festive candy-striped party cone hat with rainbow polka-dots & fluffy pink pom-pom on top, base at y=0."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Fluffy ruffled pastel-pink base trim ring resting at y = 0.00
    for k in range(14):
        ang = 2.0 * math.pi * (k / 14.0)
        add_ellipsoid_u(bm, uv_layer, (0.162 * math.cos(ang), 0.026, 0.162 * math.sin(ang)), (0.038, 0.026, 0.038), n_lat=8, n_lon=12, tile=(0, 1))

    # Festive candy-striped & polka-dot cone (y = 0.015 .. 0.435)
    n_c = 14
    c_pts = [Vector((0.0, 0.015 + 0.420 * (i / (n_c - 1)), 0.0)) for i in range(n_c)]
    c_rads = [((0.165 * (1.0 - 0.89 * (i / (n_c - 1)))), (0.165 * (1.0 - 0.89 * (i / (n_c - 1))))) for i in range(n_c)]
    add_closed_tube_u(bm, uv_layer, c_pts, c_rads, circle_prof(26), tile=(2, 2), tip_ext=0.005)

    # Multi-puff fluffy sakura pom-pom at apex (y = 0.43 .. 0.52m!)
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.465, 0.0), (0.052, 0.052, 0.052), n_lat=10, n_lon=16, tile=(0, 1))
    golden = math.pi * (3.0 - math.sqrt(5.0))
    for i in range(8):
        yy = 1.0 - (i / 7.0) * 1.6
        rr = math.sqrt(max(0.0, 1.0 - yy * yy))
        th = golden * i
        add_ellipsoid_u(
            bm, uv_layer,
            (math.cos(th) * rr * 0.036, 0.468 + yy * 0.032, math.sin(th) * rr * 0.036),
            (0.028, 0.028, 0.028), n_lat=8, n_lon=10, tile=(0, 1),
        )

    return validate_bmesh(bm, "prop_party_hat")


def build_prop_fairy_wings():
    """7. ~1.48m symmetrical pearlescent pink-gold magical-girl butterfly wings with scalloped veins & heart motifs, spine pivot at (0,0,0)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Central golden magical-girl heart brooch at spine pivot (0, 0, 0)
    heart_poly = []
    for k in range(28):
        th = 2.0 * math.pi * (k / 28.0)
        hx = 0.0055 * (16.0 * (math.sin(th) ** 3))
        hy = 0.0052 * (13.0 * math.cos(th) - 5.0 * math.cos(2 * th) - 2.0 * math.cos(3 * th) - math.cos(4 * th))
        heart_poly.append((hx, hy))
    add_beveled_star_polygon_xy(bm, uv_layer, heart_poly, z_center=0.0, z_half=0.028, bevel=0.008, tile=(1, 0), smooth=True)
    add_closed_torus_u(bm, uv_layer, (0.0, -0.005, 0.0), (0, 0, 1), major_r=0.088, minor_rx=0.012, minor_ry=0.016, n_maj=24, n_min=10, tile=(1, 3))

    # Left & Right Upper Forewings (spanning out to +-0.74m -> 1.48m wingspan!) & Lower Hindwings, swept gracefully -12 deg back
    for side in (-1.0, 1.0):
        # Upper magical butterfly forewing contour + raised golden filigree rim tube
        up_pts_3d = [
            Vector((side * 0.06, +0.05, 0.00)),
            Vector((side * 0.24, +0.34, -0.04)),
            Vector((side * 0.54, +0.52, -0.10)),
            Vector((side * 0.735, +0.43, -0.14)),
            Vector((side * 0.70, +0.20, -0.13)),
            Vector((side * 0.48, +0.04, -0.09)),
            Vector((side * 0.20, -0.01, -0.03)),
            Vector((side * 0.06, +0.05, 0.00)),
        ]
        uc, _ = eval_catmull_rom(up_pts_3d, 30)
        # Raised golden filigree rim frame around forewing
        add_closed_tube_u(bm, uv_layer, uc, [(0.014, 0.014)] * 30, circle_prof(10), tile=(1, 3))

        # Watertight pearlescent forewing membrane cushion inside the frame!
        poly_up = [(p.x, p.y) for p in uc[:-1]]
        if side < 0:
            poly_up = list(reversed(poly_up))
        # Build membrane in XY then shear Z slightly (-0.18 * |x|) so membrane stays centered right inside the swept golden rim!
        before_v = set(bm.verts)
        add_beveled_star_polygon_xy(bm, uv_layer, poly_up, z_center=0.0, z_half=0.010, bevel=0.004, tile=(3, 2), smooth=True)
        for v in set(bm.verts) - before_v:
            pu = b2u(v.co)
            v.co = u2b((pu[0], pu[1], pu[2] - 0.19 * max(0.0, abs(pu[0]) - 0.06)))

        # Lower scalloped hindwing + golden filigree rim
        lo_pts_3d = [
            Vector((side * 0.06, -0.03, 0.00)),
            Vector((side * 0.28, -0.04, -0.05)),
            Vector((side * 0.52, -0.16, -0.10)),
            Vector((side * 0.46, -0.36, -0.09)),
            Vector((side * 0.25, -0.43, -0.05)),
            Vector((side * 0.11, -0.25, -0.02)),
            Vector((side * 0.06, -0.03, 0.00)),
        ]
        lc, _ = eval_catmull_rom(lo_pts_3d, 26)
        add_closed_tube_u(bm, uv_layer, lc, [(0.012, 0.012)] * 26, circle_prof(10), tile=(1, 3))

        poly_lo = [(p.x, p.y) for p in lc[:-1]]
        if side < 0:
            poly_lo = list(reversed(poly_lo))
        before_vl = set(bm.verts)
        add_beveled_star_polygon_xy(bm, uv_layer, poly_lo, z_center=0.0, z_half=0.009, bevel=0.004, tile=(3, 2), smooth=True)
        for v in set(bm.verts) - before_vl:
            pu = b2u(v.co)
            v.co = u2b((pu[0], pu[1], pu[2] - 0.19 * max(0.0, abs(pu[0]) - 0.06)))

        # Decorative ruby heart gem + inner golden filigree swirl veins inside upper & lower wings!
        add_ellipsoid_u(bm, uv_layer, (side * 0.44, +0.26, -0.072), (0.048, 0.048, 0.024), n_lat=8, n_lon=14, tile=(1, 0))
        v_up = [Vector((side * 0.08, +0.05, 0.00)), Vector((side * 0.28, +0.20, -0.04)), Vector((side * 0.56, +0.34, -0.10))]
        add_closed_tube_u(bm, uv_layer, v_up, [(0.009, 0.011), (0.007, 0.009), (0.004, 0.005)], circle_prof(8), tile=(1, 3))
        v_lo = [Vector((side * 0.08, -0.03, 0.00)), Vector((side * 0.24, -0.14, -0.04)), Vector((side * 0.38, -0.28, -0.07))]
        add_closed_tube_u(bm, uv_layer, v_lo, [(0.008, 0.010), (0.006, 0.008), (0.004, 0.005)], circle_prof(8), tile=(1, 3))

    return validate_bmesh(bm, "prop_fairy_wings")


def build_prop_pacifier():
    """8. ~0.46m oversized cute pastel-pink baby pacifier with heart shield (z=0), nipple toward -Z, golden ring handle toward +Z."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Curved Scalloped Heart-Butterfly Pastel-Pink Mouth Shield centered at z = 0.00 (exact ~0.46m width: x in [-0.230, +0.230]!)
    shield_poly = []
    n_sp = 44
    for k in range(n_sp):
        th = 2.0 * math.pi * (k / n_sp)
        rx = 0.261 * math.sin(th) * (1.0 + 0.12 * math.cos(2.0 * th))
        ry = 0.175 * math.cos(th) - 0.030 * math.cos(2.0 * th) + 0.012
        shield_poly.append((rx, ry))
    before_s = set(bm.verts)
    add_beveled_star_polygon_xy(bm, uv_layer, shield_poly, z_center=0.0, z_half=0.019, bevel=0.007, tile=(0, 1), smooth=True)
    for v in set(bm.verts) - before_s:
        pu = b2u(v.co)
        v.co = u2b((pu[0], pu[1], pu[2] - 0.32 * (pu[0] * pu[0])))

    # Cute raised rim tube around shield perimeter + central front plug boss (+Z) + ruby heart accents
    rim_3d = [Vector((px, py, -0.32 * (px * px))) for px, py in shield_poly] + [Vector((shield_poly[0][0], shield_poly[0][1], -0.32 * (shield_poly[0][0] ** 2)))]
    add_closed_tube_u(bm, uv_layer, rim_3d, [(0.012, 0.012)] * len(rim_3d), circle_prof(8), tile=(0, 1))
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.005, +0.034), (0.074, 0.068, 0.038), n_lat=10, n_lon=18, tile=(0, 1))
    for sx in (-1.0, 1.0):
        add_ellipsoid_u(bm, uv_layer, (sx * 0.148, 0.012, -0.004), (0.028, 0.022, 0.024), n_lat=8, n_lon=12, tile=(1, 0))

    # 2. Plump Silicone Honey-Amber Bulb Nipple extending toward -Z (z = -0.01 .. -0.205)
    n_zs = [-0.010, -0.048, -0.090, -0.138, -0.180, -0.204]
    n_rs = [ 0.050,  0.038,  0.042,  0.068,  0.060,  0.030]
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, 0.005, z)) for z in n_zs],
        [(r, r) for r in n_rs],
        circle_prof(20), tile=(1, 1), tip_ext=0.008,
    )

    # 3. Hinged Gleaming Golden Ring Handle extending toward +Z (z = +0.045 .. +0.195)
    add_closed_torus_u(bm, uv_layer, (0.0, -0.038, +0.118), (0.0, 0.82, -0.57), major_r=0.090, minor_rx=0.016, minor_ry=0.016, n_maj=28, n_min=10, tile=(1, 3))

    return validate_bmesh(bm, "prop_pacifier")


def build_prop_boombox():
    """9. ~0.95m retro street stereo boombox grounded at y=0, dual woofer cones, equalizer bars, chrome handle on top, facing +Z."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Main Stereo Cabinet grounded at y = 0.00 (x in [-0.475, +0.475], y in [0.00, 0.43], z in [-0.14, +0.14])
    add_beveled_box_u(bm, uv_layer, (0.0, 0.215, 0.0), (0.475, 0.215, 0.140), bevel_frac=0.14, tile=(0, 3), smooth=False)

    # Central Neon LED Equalizer & Cassette Deck Faceplate on +Z front
    add_beveled_box_u(bm, uv_layer, (0.0, 0.205, +0.142), (0.125, 0.145, 0.016), bevel_frac=0.15, tile=(0, 3), front_tile=(3, 1), smooth=False)

    # 2. Dual Deep Sculpted 3D Woofer Cones + Chrome Bezels + Upper Tweeters on +Z front!
    for sx in (-1.0, 1.0):
        wx = sx * 0.295
        add_closed_torus_u(bm, uv_layer, (wx, 0.195, +0.145), (0, 0, 1), major_r=0.135, minor_rx=0.018, minor_ry=0.018, n_maj=28, n_min=10, tile=(0, 3))
        add_closed_tube_u(
            bm, uv_layer,
            [Vector((wx, 0.195, +0.125)), Vector((wx, 0.195, +0.152))],
            [(0.128, 0.128), (0.132, 0.132)],
            circle_prof(24), tile=(2, 1), end_tile=(2, 1), tip_ext=0.003,
        )
        # Upper tweeter ring
        add_closed_tube_u(
            bm, uv_layer,
            [Vector((wx, 0.368, +0.132)), Vector((wx, 0.368, +0.154))],
            [(0.036, 0.036), (0.036, 0.036)],
            circle_prof(16), tile=(1, 3), end_tile=(2, 1),
        )

    # Top Equalizer / Volume Knobs + Angled Telescoping Whip Antenna
    for kx in (-0.18, -0.09, 0.0, +0.09, +0.18):
        add_closed_tube_u(bm, uv_layer, [Vector((kx, 0.425, +0.04)), Vector((kx, 0.462, +0.04))], [(0.020, 0.020)] * 2, circle_prof(12), tile=(1, 3))
    add_closed_tube_u(bm, uv_layer, [Vector((+0.38, 0.425, -0.08)), Vector((+0.46, 0.68, -0.08))], [(0.009, 0.009), (0.005, 0.005)], circle_prof(8), tile=(0, 3))

    # 3. Chunky Brushed-Chrome Carry Handle Bar across Top (y = 0.43 .. 0.56)
    handle_pts = [
        Vector((-0.34, 0.425, 0.0)),
        Vector((-0.34, 0.545, 0.0)),
        Vector(( 0.00, 0.555, 0.0)),
        Vector((+0.34, 0.545, 0.0)),
        Vector((+0.34, 0.425, 0.0)),
    ]
    add_closed_tube_u(bm, uv_layer, handle_pts, [(0.022, 0.018)] * 5, superellipse_prof(12, 1.35), tile=(0, 3), up_hint_u=(0, 0, 1))

    return validate_bmesh(bm, "prop_boombox")


def build_prop_rain_cloud():
    """10. ~1.18m sculpted dark slate-blue fluffy stormcloud with small golden bolt tucked below, centered at (0,0,0)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 11 overlapping plump slate-blue stormcloud lobes (total width ~1.18m: x in [-0.59, +0.59])
    lobes = [
        (( 0.00, +0.10,  0.00), (0.32, 0.24, 0.28)),
        ((-0.26, +0.06, +0.04), (0.26, 0.20, 0.24)),
        ((+0.26, +0.07, +0.03), (0.27, 0.21, 0.24)),
        ((-0.42, -0.01,  0.00), (0.17, 0.14, 0.18)),
        ((+0.42, -0.01,  0.00), (0.17, 0.14, 0.18)),
        ((-0.13, +0.20, -0.02), (0.22, 0.18, 0.20)),
        ((+0.15, +0.18, -0.03), (0.21, 0.17, 0.20)),
        (( 0.02, +0.02, +0.18), (0.24, 0.16, 0.18)),
        ((-0.18, +0.01, -0.16), (0.22, 0.15, 0.18)),
        ((+0.18, +0.01, -0.15), (0.22, 0.15, 0.18)),
    ]
    for c_pos, c_rad in lobes:
        add_ellipsoid_u(bm, uv_layer, c_pos, c_rad, n_lat=12, n_lon=18, tile=(0, 0), flat_bottom=0.28)

    # Tucked crisp 3D faceted golden zig-zag lightning bolt underneath center (y = -0.36 .. -0.01)!
    mini_bolt = [
        (-0.020, -0.27, +0.045, -0.28, 0.024, +0.03),
        (-0.005, -0.17, +0.105, -0.18, 0.034, +0.03),
        (-0.075, -0.15, +0.055, -0.16, 0.036, +0.03),
        (-0.015, -0.04, +0.090, -0.05, 0.040, +0.03),
    ]
    add_faceted_bolt_u(bm, uv_layer, (+0.02, -0.36, +0.03), mini_bolt, (+0.03, -0.01, +0.03), tile=(2, 3))

    # 3 cute plump falling raindrop teardrops beside the mini bolt
    for rx_d, ry_d, rz_d in [(-0.24, -0.22, +0.06), (+0.25, -0.24, -0.03), (-0.10, -0.30, -0.06)]:
        d_pts = [Vector((rx_d, ry_d - 0.050, rz_d)), Vector((rx_d, ry_d - 0.018, rz_d)), Vector((rx_d, ry_d + 0.052, rz_d))]
        add_closed_tube_u(bm, uv_layer, d_pts, [(0.022, 0.022), (0.032, 0.032), (0.004, 0.004)], circle_prof(12), tile=(1, 2))

    return validate_bmesh(bm, "prop_rain_cloud")


def build_prop_royal_crown():
    """11. ~0.48m ornate 5-point golden princess crown with crimson ruby heart gems & velvet cushion inside, base at y=0."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Golden jeweled lower brow band grounded at y = 0.00 (outer spire span ~0.48m)
    add_closed_torus_u(bm, uv_layer, (0.0, 0.020, 0.0), (0, 1, 0), major_r=0.196, minor_rx=0.020, minor_ry=0.020, n_maj=32, n_min=10, tile=(1, 3))
    add_closed_torus_u(bm, uv_layer, (0.0, 0.102, 0.0), (0, 1, 0), major_r=0.204, minor_rx=0.014, minor_ry=0.014, n_maj=32, n_min=8, tile=(1, 3))
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, 0.010, 0.0)), Vector((0.0, 0.105, 0.0))],
        [(0.196, 0.196), (0.204, 0.204)],
        circle_prof(32), tile=(1, 3),
    )

    # Plush Royal-Crimson Velvet Inner Cushion Dome inside the crown
    add_ellipsoid_u(bm, uv_layer, (0.0, 0.095, 0.0), (0.184, 0.148, 0.184), n_lat=12, n_lon=22, tile=(1, 0), flat_bottom=0.60)

    # 5 Ornate Flaring Golden Princess Spires + Scalloped Filigree Arches + Top Pearls + Ruby Heart/Oval Gems (spire 0 facing +Z!)
    for k in range(5):
        ang = k * (2.0 * math.pi / 5.0)
        sx, sz = math.sin(ang), math.cos(ang)
        sp_pts = [
            Vector((sx * 0.192, 0.088, sz * 0.192)),
            Vector((sx * 0.212, 0.195, sz * 0.212)),
            Vector((sx * 0.224, 0.305, sz * 0.224)),
        ]
        add_closed_tube_u(bm, uv_layer, sp_pts, [(0.056, 0.020), (0.036, 0.016), (0.011, 0.011)], superellipse_prof(12, 3.8), tile=(1, 3), up_hint_u=(-sz, 0, sx))
        add_ellipsoid_u(bm, uv_layer, (sx * 0.225, 0.322, sz * 0.225), (0.023, 0.023, 0.023), n_lat=8, n_lon=12, tile=(1, 3))

        # Scalloped golden arch connecting spire k to spire k+1
        ang_next = (k + 1) * (2.0 * math.pi / 5.0)
        arch_pts = []
        for s_i in range(9):
            t = s_i / 8.0
            a_m = ang + (ang_next - ang) * t
            r_m = 0.204 + 0.010 * math.sin(math.pi * t)
            y_m = 0.185 - 0.055 * math.sin(math.pi * t)
            arch_pts.append(Vector((math.sin(a_m) * r_m, y_m, math.cos(a_m) * r_m)))
        add_closed_tube_u(bm, uv_layer, arch_pts, [(0.012, 0.012)] * 9, circle_prof(8), tile=(1, 3))

        # Crimson Ruby Gem set into brow band under each spire
        gem_r = (0.038, 0.042, 0.022) if k == 0 else (0.028, 0.032, 0.018)
        add_ellipsoid_u(bm, uv_layer, (sx * 0.210, 0.060, sz * 0.210), gem_r, rot_deg_u=(0.0, math.degrees(ang), 0.0), n_lat=8, n_lon=12, tile=(1, 0))

    return validate_bmesh(bm, "prop_royal_crown")


def build_prop_helicopter_rotor():
    """12. ~1.38m twin-blade red-tipped helicopter rotor + brass beanie hub mast, base at y=0, spins around Y."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Flanged Brass Beanie Mounting Cap & Rotor Mast grounded at y = 0.00
    m_ys = [0.002, 0.026, 0.058, 0.165, 0.215, 0.246]
    m_rs = [0.118, 0.108, 0.044, 0.038, 0.060, 0.034]
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((0.0, y, 0.0)) for y in m_ys],
        [(r, r) for r in m_rs],
        circle_prof(20), tile=(1, 3), tip_ext=0.002,
    )
    # Swashplate ring + stabilizer flybar paddles along Z
    add_closed_torus_u(bm, uv_layer, (0.0, 0.135, 0.0), (0, 1, 0), major_r=0.064, minor_rx=0.011, minor_ry=0.011, n_maj=20, n_min=8, tile=(0, 3))
    add_closed_tube_u(bm, uv_layer, [Vector((0.0, 0.185, -0.22)), Vector((0.0, 0.185, +0.22))], [(0.009, 0.009)] * 2, circle_prof(8), tile=(0, 3))
    for sz in (-1.0, 1.0):
        add_beveled_box_u(bm, uv_layer, (0.0, 0.185, sz * 0.22), (0.030, 0.007, 0.045), tile=(1, 3))

    # Twin Airfoil Rotor Blades along +-X spanning [-0.69, +0.69] (1.38m total span!) with collective pitch & crimson warning tips!
    b_prof = airfoil_prof(16, camber=0.05)
    for sx in (-1.0, 1.0):
        pitch_tw = [sx * math.radians(9.0)] * 3
        in_pts = [Vector((sx * 0.05, 0.212, 0.0)), Vector((sx * 0.28, 0.214, 0.0)), Vector((sx * 0.545, 0.215, 0.0))]
        add_closed_tube_u(bm, uv_layer, in_pts, [(0.013, 0.048), (0.013, 0.068), (0.012, 0.068)], b_prof, twists=pitch_tw, tile=(0, 3), up_hint_u=(0, 1, 0))
        tip_pts = [Vector((sx * 0.535, 0.215, 0.0)), Vector((sx * 0.690, 0.215, 0.0))]
        add_closed_tube_u(bm, uv_layer, tip_pts, [(0.012, 0.069), (0.009, 0.058)], b_prof, twists=pitch_tw[:2], tile=(0, 2), end_tile=(1, 3), up_hint_u=(0, 1, 0))

    return validate_bmesh(bm, "prop_helicopter_rotor")


def build_prop_anvil():
    """13. ~0.88m classic heavy dark-iron blacksmith anvil ('100t' silhouette with tapered horn, waist & base grounded at y=0)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Cohesive pure dark forged cast-iron UV sub-band: tile (2, 0) upper region [0.58, 0.94] (above "100t" stencil!)
    dark_iron_uv = (2, 0, 0.58, 0.94)
    stencil_100t_uv = (2, 0, 0.06, 0.54)

    # 1. Heavy Cast-Iron Splayed 2-Bridge Footed Pedestal Base grounded at y = 0.00 (x in [-0.27, +0.23], y in [0.00, 0.095])
    for fx, hx_f in [(-0.185, 0.085), (+0.145, 0.085)]:
        add_beveled_box_u(bm, uv_layer, (fx, 0.042, 0.0), (hx_f, 0.042, 0.175), bevel_frac=0.20, corner_frac=0.14, tile=dark_iron_uv, smooth=False)
    add_beveled_box_u(bm, uv_layer, (-0.020, 0.072, 0.0), (0.235, 0.036, 0.152), bevel_frac=0.18, corner_frac=0.12, tile=dark_iron_uv, smooth=False)

    # 2. Forged Waist Block (y = 0.095..0.285) with bold crisp white "100t" stencil on BOTH +Z and -Z faces!
    add_beveled_box_u(
        bm, uv_layer,
        (-0.025, 0.192, 0.0), (0.195, 0.102, 0.124),
        bevel_frac=0.14, corner_frac=0.10, tile=dark_iron_uv, front_tile=stencil_100t_uv, back_tile=stencil_100t_uv, smooth=False,
    )

    # 3. Hardened Flat Rectangular Top Working Face + Rear Hardy Heel Overhang (-X out to -0.42) + Stepped Cutting Table (+0.16)
    add_beveled_box_u(bm, uv_layer, (-0.130, 0.348, 0.0), (0.290, 0.068, 0.148), bevel_frac=0.14, corner_frac=0.08, tile=dark_iron_uv, smooth=False)
    # Stepped cutting shelf bridging face to horn
    add_beveled_box_u(bm, uv_layer, (+0.155, 0.330, 0.0), (0.055, 0.056, 0.126), bevel_frac=0.16, corner_frac=0.12, tile=dark_iron_uv, smooth=False)

    # 4. Smooth Conical Tapered Blacksmith Horn projecting out to +X (+0.16 .. +0.46 -> total X span [-0.42, +0.46] = 0.88m!)
    h_xs = [+0.16, +0.25, +0.34, +0.42, +0.460]
    h_ys = [ 0.332, 0.340, 0.348, 0.356, 0.360]
    h_rs = [(0.112, 0.072), (0.092, 0.060), (0.064, 0.044), (0.034, 0.026), (0.012, 0.010)]
    u_ir, v_ir = resolve_uv_range(dark_iron_uv)
    before_h = set(bm.verts)
    add_closed_tube_u(
        bm, uv_layer,
        [Vector((x, y, 0.0)) for x, y in zip(h_xs, h_ys)],
        h_rs, circle_prof(22), tile=(2, 0), up_hint_u=(0, 0, 1), tip_ext=0.004,
    )
    # Clamp horn UVs strictly into dark_iron_uv upper band so zero "100t" pixels ever touch the horn!
    for f in bm.faces:
        if any(v not in before_h for v in f.verts):
            for lp in f.loops:
                ou, ov = lp[uv_layer].uv
                lp[uv_layer].uv = (ou, v_ir[0] + (v_ir[1] - v_ir[0]) * 0.5)

    return validate_bmesh(bm, "prop_anvil")


def build_prop_radar_holo():
    """14. ~0.88m high-tech pink/cyan sci-fi radar dish + mini holographic monitor screen on tripod grounded at y=0, facing +Z."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Three Splayed Sci-Fi Tripod Legs grounded cleanly at y = 0.000 converging to central hub at y = 0.33
    for k in range(3):
        ang = math.radians(60.0 + k * 120.0)
        fx, fz = 0.27 * math.sin(ang), 0.27 * math.cos(ang)
        add_closed_tube_u(bm, uv_layer, [Vector((fx, 0.014, fz)), Vector((fx * 0.22, 0.33, fz * 0.22))], [(0.020, 0.020), (0.024, 0.024)], circle_prof(10), tile=(0, 3))
        add_ellipsoid_u(bm, uv_layer, (fx, 0.016, fz), (0.036, 0.018, 0.036), n_lat=8, n_lon=12, tile=(0, 1), flat_bottom=0.12)

    # Central Pink-Chrome Tech Pedestal Column (y = 0.30 .. 0.58)
    add_closed_tube_u(bm, uv_layer, [Vector((0.0, 0.29, 0.0)), Vector((0.0, 0.58, 0.0))], [(0.052, 0.052), (0.042, 0.042)], circle_prof(16), tile=(0, 1))

    # 2. Rectangular Angled Mini Holographic Radar Sweep Monitor Screen facing +Z (y ~ 0.34..0.50, z = +0.105)
    add_beveled_box_u(
        bm, uv_layer,
        (0.0, 0.41, +0.105), (0.165, 0.110, 0.022),
        rot_deg_u=(-22.0, 0.0, 0.0), bevel_frac=0.18, corner_frac=0.10, tile=(0, 1), front_tile=(3, 0), smooth=False,
    )

    # 3. Upper Tilted Parabolic Sci-Fi Radar Dish (top rim at y ~ 0.880m!, facing +Z/+Y at -28 deg elevation)
    dish_rot = Euler((math.radians(-28.0), 0.0, 0.0), "XYZ").to_matrix()
    dish_hub = Vector((0.0, 0.625, -0.02))

    d_steps = [(-0.025, 0.05), (-0.010, 0.12), (+0.025, 0.19), (+0.075, 0.232), (+0.090, 0.225)]
    d_pts = [dish_hub + dish_rot @ Vector((0.0, 0.0, dz)) for dz, _ in d_steps]
    d_rads = [(dr, dr) for _, dr in d_steps]
    add_closed_tube_u(bm, uv_layer, d_pts, d_rads, circle_prof(28), tile=(0, 3), end_tile=(3, 0), up_hint_u=(0, 1, 0), tip_ext=0.002)
    rim_c = dish_hub + dish_rot @ Vector((0.0, 0.0, +0.082))
    rim_n = dish_rot @ Vector((0.0, 0.0, 1.0))
    add_closed_torus_u(bm, uv_layer, rim_c, rim_n, major_r=0.230, minor_rx=0.015, minor_ry=0.015, n_maj=28, n_min=10, tile=(0, 1))

    probe_pos = dish_hub + dish_rot @ Vector((0.0, 0.0, +0.225))
    for k in range(3):
        ang = k * (2.0 * math.pi / 3.0)
        base_p = dish_hub + dish_rot @ Vector((0.175 * math.cos(ang), 0.175 * math.sin(ang), +0.05))
        add_closed_tube_u(bm, uv_layer, [base_p, probe_pos], [(0.008, 0.008), (0.006, 0.006)], circle_prof(8), tile=(0, 3))
    add_ellipsoid_u(bm, uv_layer, probe_pos, (0.032, 0.032, 0.032), n_lat=10, n_lon=14, tile=(1, 2))

    return validate_bmesh(bm, "prop_radar_holo")


# ==============================================================================
# Blender 5.2 Multi-Angle Textured Studio QA Sheet (%TEMP%\tsundere_props_v2_preview.png)
# ==============================================================================

def make_textured_mat(name, img_path, roughness=0.34, metallic=0.18):
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    mat.use_backface_culling = True

    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = bpy.data.images.load(img_path, check_existing=True)
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def bmesh_to_scene_obj(bm, name, mat, loc=(0.0, 0.0, 0.0), rot_deg=(0.0, 0.0, 0.0), scale=1.0):
    mesh = bpy.data.meshes.new(name)
    bm_c = bm.copy()
    # Map (ux, -uz, uy) -> (-ux, -uz, uy) (det = -1) in the preview copy ONLY so Right-Handed Blender's +Y camera renders
    # the EXACT Left-Handed Unity +Z front view without horizontal mirror reversal, while keeping backface culling active!
    for v in bm_c.verts:
        v.co.x = -v.co.x
    for f in bm_c.faces:
        f.normal_flip()
    bm_c.normal_update()
    bm_c.to_mesh(mesh)
    bm_c.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    obj.location = loc
    obj.rotation_euler = tuple(math.radians(a) for a in rot_deg)
    obj.scale = (scale, scale, scale)
    return obj


def render_v2_preview(meshes, atlas_path):
    clear_scene()
    scene = bpy.context.scene
    engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x = 2400
    scene.render.resolution_y = 1280
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("V2World")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.13, 0.14, 0.18, 1.0)
    bg.inputs["Strength"].default_value = 0.95

    mat = make_textured_mat("V2AtlasMat", atlas_path, roughness=0.32, metallic=0.16)

    # Row 1 (7 props, z = +1.35): metal_pipe, zawarudo_clock, lightning_bolt, nuke_briefcase, siren_beacon, party_hat, fairy_wings
    bmesh_to_scene_obj(meshes["prop_metal_pipe"], "Pipe", mat, loc=(-4.65, 0.0, 1.38), rot_deg=(18, 14, -28), scale=1.02)
    bmesh_to_scene_obj(meshes["prop_zawarudo_clock"], "ZaWarudo", mat, loc=(-3.12, 0.0, 1.38), rot_deg=(0, 0, -14), scale=1.05)
    bmesh_to_scene_obj(meshes["prop_lightning_bolt"], "Lightning", mat, loc=(-1.68, 0.0, 0.56), rot_deg=(0, 0, -8), scale=0.68)
    bmesh_to_scene_obj(meshes["prop_nuke_briefcase"], "NukeCase", mat, loc=(-0.25, 0.0, 1.05), rot_deg=(12, 0, -24), scale=1.35)
    bmesh_to_scene_obj(meshes["prop_siren_beacon"], "Siren", mat, loc=(+1.30, 0.0, 1.15), rot_deg=(8, 0, -18), scale=2.10)
    bmesh_to_scene_obj(meshes["prop_party_hat"], "PartyHat", mat, loc=(+2.80, 0.0, 0.96), rot_deg=(6, 0, -18), scale=1.85)
    bmesh_to_scene_obj(meshes["prop_fairy_wings"], "FairyWings", mat, loc=(+4.45, 0.0, 1.38), rot_deg=(6, 0, -12), scale=0.98)

    # Row 2 (7 props, z = -1.05): pacifier, boombox, rain_cloud, royal_crown, helicopter_rotor, anvil, radar_holo
    bmesh_to_scene_obj(meshes["prop_pacifier"], "Pacifier", mat, loc=(-4.65, 0.0, -0.95), rot_deg=(10, 0, -35), scale=2.15)
    bmesh_to_scene_obj(meshes["prop_boombox"], "Boombox", mat, loc=(-3.10, 0.0, -1.32), rot_deg=(8, 0, -22), scale=1.22)
    bmesh_to_scene_obj(meshes["prop_rain_cloud"], "RainCloud", mat, loc=(-1.50, 0.0, -0.88), rot_deg=(8, 0, -16), scale=1.05)
    bmesh_to_scene_obj(meshes["prop_royal_crown"], "Crown", mat, loc=(-0.05, 0.0, -1.25), rot_deg=(12, 0, -18), scale=2.05)
    bmesh_to_scene_obj(meshes["prop_helicopter_rotor"], "Rotor", mat, loc=(+1.50, 0.0, -1.15), rot_deg=(20, 0, -28), scale=0.98)
    bmesh_to_scene_obj(meshes["prop_anvil"], "Anvil", mat, loc=(+3.08, 0.0, -1.32), rot_deg=(8, 0, -24), scale=1.35)
    bmesh_to_scene_obj(meshes["prop_radar_holo"], "RadarHolo", mat, loc=(+4.58, 0.0, -1.42), rot_deg=(8, 0, -22), scale=1.32)

    for lname, loc, rot, energy in [
        ("Key", (2.2, -8.0, 4.8), (62, 0, 14), 620.0),
        ("Fill", (-4.8, -6.8, 2.4), (72, 0, -32), 290.0),
        ("Rim", (0.0, 6.5, 4.2), (-55, 0, 180), 380.0),
    ]:
        ld = bpy.data.lights.new(lname, type="AREA")
        ld.energy = energy
        ld.size = 7.0
        lo = bpy.data.objects.new(lname, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot)
        bpy.context.collection.objects.link(lo)

    cam_d = bpy.data.cameras.new("V2Cam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = 11.4
    cam = bpy.data.objects.new("V2Cam", cam_d)
    cam.location = (-0.05, -7.2, 0.16)
    cam.rotation_euler = (math.radians(88.0), 0.0, 0.0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.filepath = PREVIEW_PATH
    bpy.ops.render.render(write_still=True)
    print("Rendered Wave A v2 14-prop QA sheet:", PREVIEW_PATH)


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    atlas_path = build_absurd_props_v2_atlas()

    builders = [
        ("prop_metal_pipe", build_prop_metal_pipe),
        ("prop_zawarudo_clock", build_prop_zawarudo_clock),
        ("prop_lightning_bolt", build_prop_lightning_bolt),
        ("prop_nuke_briefcase", build_prop_nuke_briefcase),
        ("prop_siren_beacon", build_prop_siren_beacon),
        ("prop_party_hat", build_prop_party_hat),
        ("prop_fairy_wings", build_prop_fairy_wings),
        ("prop_pacifier", build_prop_pacifier),
        ("prop_boombox", build_prop_boombox),
        ("prop_rain_cloud", build_prop_rain_cloud),
        ("prop_royal_crown", build_prop_royal_crown),
        ("prop_helicopter_rotor", build_prop_helicopter_rotor),
        ("prop_anvil", build_prop_anvil),
        ("prop_radar_holo", build_prop_radar_holo),
    ]

    meshes = {}
    for name, fn in builders:
        bm = fn()
        export_static_csm(bm, os.path.join(ASSETS_DIR, name + ".csm"))
        meshes[name] = bm

    render_v2_preview(meshes, atlas_path)
    for bm in meshes.values():
        bm.free()


if __name__ == "__main__":
    main()
