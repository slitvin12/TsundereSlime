import math
import os
import struct
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
REF_CSM = r"D:\SR2ModDev\ClassicSlimes\src\Assets\slime_default.csm"
TEMP_DIR = os.environ.get("TEMP", r"C:\Windows\Temp")


def smoothstep(e0, e1, x):
    denom = e1 - e0
    safe_denom = np.where(np.abs(denom) < 1e-6, 1e-6, denom)
    t = np.clip((x - e0) / safe_denom, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def seg_dist(px, py, ax, ay, bx, by):
    vx, vy = bx - ax, by - ay
    wx, wy = px - ax, py - ay
    l2 = vx * vx + vy * vy
    if l2 < 1e-8:
        return np.hypot(wx, wy)
    t = np.clip((wx * vx + wy * vy) / l2, 0.0, 1.0)
    dx = px - (ax + t * vx)
    dy = py - (ay + t * vy)
    return np.hypot(dx, dy)


def polyline_dist(px, py, pts):
    d = np.full_like(px, 1e9, dtype=np.float32)
    for i in range(len(pts) - 1):
        ax, ay = pts[i]
        bx, by = pts[i + 1]
        d = np.minimum(d, seg_dist(px, py, ax, ay, bx, by))
    return d


def height_to_normal_png(height, strength, out_path):
    """Convert [0..1] float heightmap to tangent-space RGBA normal map."""
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -gx * strength
    # Note: image y goes down, Unity UV v goes up -> dy_v = -gy -> normal.y = +gy * strength
    ny = gy * strength
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    r = np.clip((nx * inv_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    g = np.clip((ny * inv_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    b = np.clip((nz * inv_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    a = np.full_like(r, 255)
    Image.fromarray(np.stack([r, g, b, a], axis=-1), "RGBA").save(out_path)


def build_body_mask():
    """Bake 1024x1024 linear _ColorMask onto slime_default.csm front-hemisphere UV layout:
    R = soft anime cheek blush ovals (+Z, +-X below eyes)
    G = soft sakura crown highlight (+Y > 0.72, wrapping 360 deg via Clamp)
    B = crisp diagonal cute anime blush hash-lines (///) over front cheeks"""
    with open(REF_CSM, "rb") as f:
        raw = f.read()
    nv, ni, fl = struct.unpack_from("<iii", raw, 4)
    p = 16
    verts = np.frombuffer(raw, "<f4", nv * 3, p).reshape(-1, 3)
    p += nv * 12 + nv * 12
    uvs = np.frombuffer(raw, "<f4", nv * 2, p).reshape(-1, 2)
    p += nv * 8 + nv * 32
    tris = np.frombuffer(raw, "<i4", ni, p).reshape(-1, 3)

    N = 1024
    pos_img = np.zeros((N, N, 3), dtype=np.float32)
    has_img = np.zeros((N, N), dtype=bool)

    # Rasterize front hemisphere triangles (where u intersects [0, 1] and z >= -0.02)
    for i0, i1, i2 in tris:
        u0, u1, u2 = uvs[i0], uvs[i1], uvs[i2]
        if max(u0[0], u1[0], u2[0]) < -0.02 or min(u0[0], u1[0], u2[0]) > 1.02:
            continue
        if min(verts[i0, 2], verts[i1, 2], verts[i2, 2]) < -0.08:
            continue
        # Unity UV (u, v) -> PNG pixel (x = u*N, y = (1 - v)*N)
        ax, ay = u0[0] * N, (1.0 - u0[1]) * N
        bx, by = u1[0] * N, (1.0 - u1[1]) * N
        cx, cy = u2[0] * N, (1.0 - u2[1]) * N
        area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax)
        if abs(area) < 1e-5:
            continue
        x0 = max(0, int(math.floor(min(ax, bx, cx))) - 1)
        x1 = min(N - 1, int(math.ceil(max(ax, bx, cx))) + 1)
        y0 = max(0, int(math.floor(min(ay, by, cy))) - 1)
        y1 = min(N - 1, int(math.ceil(max(ay, by, cy))) + 1)
        if x0 > x1 or y0 > y1:
            continue
        xs = np.arange(x0, x1 + 1, dtype=np.float32)[None, :] + 0.5
        ys = np.arange(y0, y1 + 1, dtype=np.float32)[:, None] + 0.5
        wa = ((bx - xs) * (cy - ys) - (by - ys) * (cx - xs)) / area
        wb = ((cx - xs) * (ay - ys) - (cy - ys) * (ax - xs)) / area
        wc = 1.0 - wa - wb
        inside = (wa >= -0.015) & (wb >= -0.015) & (wc >= -0.015)
        if not np.any(inside):
            continue
        p3 = (
            wa[..., None] * verts[i0]
            + wb[..., None] * verts[i1]
            + wc[..., None] * verts[i2]
        )
        sub_has = has_img[y0 : y1 + 1, x0 : x1 + 1]
        sub_pos = pos_img[y0 : y1 + 1, x0 : x1 + 1]
        write_mask = inside & (~sub_has | (p3[..., 2] > sub_pos[..., 2]))
        sub_pos[write_mask] = p3[write_mask]
        sub_has[write_mask] = True

    px = pos_img[..., 0]
    py = pos_img[..., 1]
    pz = pos_img[..., 2]

    r_ch = np.zeros((N, N), dtype=np.float32)
    g_ch = np.zeros((N, N), dtype=np.float32)
    b_ch = np.zeros((N, N), dtype=np.float32)

    valid_front = has_img & (pz > 0.12)

    # Soft anime cheek blush ovals at (+-0.235, 0.425, +0.41) — below eyes (y~0.53) and framing mouth (x=0, y~0.46)
    for side in (-1.0, 1.0):
        cx3 = side * 0.235
        cy3 = 0.425
        dx = (px - cx3) / 0.105
        dy = (py - cy3) / 0.062
        d2 = dx * dx + dy * dy
        oval = np.exp(-d2 * 1.45) * smoothstep(1.35, 0.25, np.sqrt(d2))
        r_ch = np.maximum(r_ch, np.where(valid_front, oval, 0.0))

        # 3 cute diagonal anime blush hash-lines (///) inside each cheek oval
        for k_idx, x_off in enumerate((-0.044, 0.0, 0.044)):
            hx = cx3 + x_off
            hy = cy3 + 0.002 * (k_idx - 1)
            # Slanted /// direction (~22 deg tilt)
            ax, ay = hx - 0.011, hy - 0.024
            bx_p, by_p = hx + 0.011, hy + 0.024
            dist = seg_dist(px, py, ax, ay, bx_p, by_p)
            stroke = smoothstep(0.0095, 0.0042, dist)
            b_ch = np.maximum(b_ch, np.where(valid_front, stroke, 0.0))

    # Sakura crown highlight (+Y > 0.72), evaluated on mesh AND smoothly filled horizontally to u=0/1 so Clamp wraps cleanly
    crown = smoothstep(0.70, 0.96, py) * 0.85
    g_ch = np.where(has_img, crown, 0.0)
    # Also fill top border rows above rasterized triangles so top pole / Clamp edges have zero dark seam
    yy_norm = 1.0 - (np.arange(N, dtype=np.float32)[:, None] / N)  # Unity v (1 at top)
    crown_uv_fallback = smoothstep(0.68, 0.96, yy_norm) * 0.85
    g_ch = np.where(has_img, g_ch, crown_uv_fallback)

    # Dilate R & B slightly across front UV boundary, while strictly zeroing left/right 12px columns for Clamp back-safety!
    mask_rgb = np.stack([r_ch, g_ch, b_ch], axis=-1)
    mask_rgb[:, :16, 0] = 0.0
    mask_rgb[:, -16:, 0] = 0.0
    mask_rgb[:, :16, 2] = 0.0
    mask_rgb[:, -16:, 2] = 0.0

    out = np.concatenate([np.clip(mask_rgb, 0.0, 1.0), np.ones((N, N, 1), dtype=np.float32)], axis=-1)
    out_path = os.path.join(ASSETS_DIR, "tex_tsundere_body_mask.png")
    Image.fromarray((out * 255.0).astype(np.uint8), "RGBA").save(out_path)
    print("Saved", out_path)


def build_hair_textures():
    """1024x1024 silky hair strand normal map & strawberry-rose to deep berry-magenta tip gradient mask.
    In tsundere_twintails.csm: Unity v=1 (top of PNG, y=0) is ROOT, Unity v=0 (bottom of PNG, y=N-1) is TIP, u wraps strands."""
    N = 1024
    u = (np.arange(N, dtype=np.float32)[None, :] + 0.5) / N
    v = 1.0 - (np.arange(N, dtype=np.float32)[:, None] + 0.5) / N  # 1=root, 0=tip

    tau = 2.0 * math.pi
    # Silky multi-harmonic longitudinal hair fiber grooves (strictly periodic in u)
    s1 = np.sin(tau * 18.0 * u + 0.35 * np.sin(tau * 2.0 * v))
    s2 = np.sin(tau * 42.0 * u - 0.25 * np.cos(tau * 3.0 * v))
    s3 = np.sin(tau * 88.0 * u + 0.7)
    s4 = np.sin(tau * 156.0 * u + 1.4)
    fiber = 0.42 * s1 + 0.30 * s2 + 0.18 * s3 + 0.10 * s4  # [-1..1]
    fiber01 = np.clip(fiber * 0.5 + 0.5, 0.0, 1.0)

    # Heightmap for normal map
    height = fiber01 * (0.35 + 0.65 * smoothstep(0.02, 0.25, v))
    height_to_normal_png(height, strength=5.5, out_path=os.path.join(ASSETS_DIR, "nrm_tsundere_hair.png"))

    # Anime zig-zag glossy angel-ring highlight band near upper-mid locks (v ~ 0.68)
    zig = 0.032 * np.sin(tau * 14.0 * u) + 0.016 * np.sin(tau * 29.0 * u + 0.8)
    angel_ring = np.exp(-(((v - (0.68 + zig)) / 0.055) ** 2)) * (0.55 + 0.45 * fiber01)
    crown_soft = smoothstep(0.72, 0.98, v) * 0.45

    # R = sakura-cream highlight sheen, G = silky strand depth variation, B = deep berry-magenta tip ombre!
    r_ch = np.clip(angel_ring * 0.90 + crown_soft, 0.0, 1.0)
    g_ch = np.clip((fiber01 ** 1.4) * 0.55 * smoothstep(0.05, 0.85, v), 0.0, 1.0)
    b_ch = np.clip(smoothstep(0.56, 0.04, v) * (0.82 + 0.18 * fiber01), 0.0, 1.0)

    out = np.stack([r_ch, g_ch, b_ch, np.ones_like(r_ch)], axis=-1)
    out_path = os.path.join(ASSETS_DIR, "tex_tsundere_hair_mask.png")
    Image.fromarray((out * 255.0).astype(np.uint8), "RGBA").save(out_path)
    print("Saved hair mask & normal map")


def build_ribbon_textures():
    """1024x1024 crimson velvet ribbon mask & normal map:
    - Bow wings & tails occupy u in [0.04, 0.46] (ribbon edges at u~0.04, u~0.25, u~0.46)
    - Center knot occupies u in [0.50, 0.70]
    - Golden heart hairpin occupies u in [0.76, 0.98], v in [0.76, 0.98]
    Mask channels:
      Base (black): Crimson velvet (#BD1036)
      R: Pearl-white satin trim along ribbon edges & tail hem
      G: Golden hairpin accent (metallic warm gold)
      B: Rich ruby velvet sheen fold highlights"""
    N = 1024
    u = (np.arange(N, dtype=np.float32)[None, :] + 0.5) / N
    v = 1.0 - (np.arange(N, dtype=np.float32)[:, None] + 0.5) / N

    in_bow = (u >= 0.02) & (u <= 0.48)
    in_knot = (u > 0.48) & (u <= 0.73)
    in_pin = (u >= 0.75) & (v >= 0.75)

    # Pearl-white double-stitched satin trim along the two flat edges of the almond ribbon profile (u=0.04, 0.25, 0.46)
    d_edge1 = np.abs(u - 0.055)
    d_edge2 = np.abs(u - 0.250)
    d_edge3 = np.abs(u - 0.445)
    d_edge = np.minimum(d_edge1, np.minimum(d_edge2, d_edge3))
    trim_band = smoothstep(0.022, 0.012, d_edge) * smoothstep(0.003, 0.008, d_edge)
    hem_band = smoothstep(0.115, 0.088, v) * smoothstep(0.055, 0.072, v)
    r_ch = np.where(in_bow & (~in_pin), np.maximum(trim_band, hem_band * 0.85), 0.0)

    # Golden heart hairpin region (G = 1)
    g_ch = np.where(in_pin, 1.0, 0.0).astype(np.float32)

    # Velvet fold sheen on bow loops & knot (B)
    fold = 0.5 + 0.5 * np.sin(2.0 * math.pi * (v * 2.0 + 0.15))
    b_ch = np.where((in_bow | in_knot) & (~in_pin), (fold ** 1.8) * 0.55 * (1.0 - r_ch), 0.0).astype(np.float32)

    out = np.stack([np.clip(r_ch, 0, 1), g_ch, np.clip(b_ch, 0, 1), np.ones((N, N), dtype=np.float32)], axis=-1)
    Image.fromarray((out * 255.0).astype(np.uint8), "RGBA").save(os.path.join(ASSETS_DIR, "tex_tsundere_ribbon_mask.png"))

    # Woven velvet micro-twill normal map + embossed trim seam + smooth polished hairpin dome
    tau = 2.0 * math.pi
    twill = 0.5 + 0.25 * np.sin(tau * (96.0 * u + 96.0 * v)) + 0.25 * np.sin(tau * (96.0 * u - 96.0 * v))
    rib_height = twill * 0.22 + r_ch * 0.65 + b_ch * 0.25
    # Smooth domed bevel on hairpin
    pin_r = np.hypot((u - 0.87) / 0.08, (v - 0.87) / 0.08)
    pin_h = np.clip(1.0 - pin_r * pin_r, 0.0, 1.0)
    height = np.where(in_pin, pin_h * 0.8, rib_height)
    height_to_normal_png(height.astype(np.float32), strength=4.2, out_path=os.path.join(ASSETS_DIR, "nrm_tsundere_ribbon.png"))
    print("Saved ribbon mask & normal map")


def draw_star_mask(px, py, cx, cy, rad):
    """Crisp 4-point anime sparkle star SDF mask [0..1]."""
    dx = np.abs(px - cx) / rad
    dy = np.abs(py - cy) / rad
    # Astroid / 4-point star distance: dx^0.55 + dy^0.55 <= 1
    val = (dx ** 0.58) + (dy ** 0.58)
    return smoothstep(1.12, 0.72, val)


def build_face_atlas(filename, expr):
    """Build 512x512 RGBA _FaceAtlas matching SR2's exact Eyes Default & Mouth Default encoding:
    - Background everywhere: (R=0, G=0, B=0, A=255)
    - R: overall eye + winged cat-lashes + angled tsundere brows + outer iris ring (>0.5 visible via _EyeSmoothStepBase=0.5)
    - G: inner ruby-violet anime iris gradient (_EyeGreen)
    - B: crisp white anime star/circle/teardrop catchlights (_EyeBlue, with R=1 underneath so never alpha-clipped)
    - A: 255 outside mouth, 0 inside mouth shape (SR2 Mouth Default uses inverted alpha!)"""
    S = 512
    px = np.arange(S, dtype=np.float32)[None, :] + 0.5
    py = np.arange(S, dtype=np.float32)[:, None] + 0.5

    R = np.zeros((S, S), dtype=np.float32)
    G = np.zeros((S, S), dtype=np.float32)
    B = np.zeros((S, S), dtype=np.float32)

    # Exact SR2 eye centers: (0.262, 0.466) and (0.738, 0.466)
    eye_centers = [(134.0, 239.0, -1.0), (378.0, 239.0, +1.0)]  # side=-1 left on image, +1 right on image

    for ecx, ecy, side in eye_centers:
        # Local coords where +lx points OUTWARD toward temple, -lx points INWARD toward nose, +ly points DOWN
        lx = (px - ecx) * side
        ly = py - ecy

        if expr == "blink":
            # Sassy curved winged closed-lash arch with calligraphic taper + twin outer lash ticks
            yc = 1.5 + 0.0088 * (lx * lx)
            in_span = smoothstep(32.5, 27.0, np.abs(lx))
            thick = 3.8 + 1.0 * smoothstep(-22.0, 12.0, lx)
            lash = smoothstep(thick + 3.2, thick, np.abs(ly - yc)) * in_span
            wing = smoothstep(5.6, 2.3, seg_dist(lx, ly, 19.5, 5.2, 35.0, -4.5))
            lower_tick = smoothstep(4.0, 1.6, seg_dist(lx, ly, 22.0, 7.8, 32.5, 9.8))
            brow = smoothstep(4.8, 2.1, polyline_dist(lx, ly, [(-18.0, -23.5), (2.0, -29.0), (21.5, -33.0)]))
            R = np.maximum(R, np.maximum(np.maximum(lash, wing), np.maximum(lower_tick, brow)))

        elif expr == "shock":
            # Wide O_O shocked anime iris rings + tiny pinpoint pupils + raised shock brows!
            ew, eh = 24.2, 24.4
            ly_s = ly - 2.5  # +2.5px downward eye shift keeps crisp skin separation under high raised shock brows!
            ed = np.hypot(lx / ew, ly_s / eh)
            eye_oval = smoothstep(1.05, 0.91, ed)

            # Startled upper lash rim + crisp outer lash flick (never touching floating shock brow!)
            upper_arch_y = -eh * np.sqrt(np.maximum(0.0, 1.0 - np.clip(lx / (ew + 2.5), -1.0, 1.0) ** 2)) + 2.5
            upper_lash = smoothstep(5.2, 2.4, np.abs(ly - upper_arch_y)) * smoothstep(ew + 3.0, ew - 2.0, np.abs(lx))
            flick1 = smoothstep(4.4, 1.8, seg_dist(lx, ly, ew - 2.5, -5.0, ew + 10.5, -11.5))
            # High-arched startled shock brow floating cleanly above eye (ly ~ -33..-40.5 -> py >= 198)
            brow = smoothstep(4.8, 2.1, polyline_dist(lx, ly, [(-18.5, -33.0), (-1.0, -40.5), (19.0, -33.0)]))

            eye_total_r = np.maximum(np.maximum(eye_oval, upper_lash), np.maximum(flick1, brow))

            # Wide shocked anime iris ring (ed in [0.19..0.83]) surrounding a stark tiny dark pinpoint pupil (ed < 0.16)!
            ang_spoke = np.arctan2(ly_s, lx)
            spokes = 0.86 + 0.14 * np.cos(16.0 * ang_spoke)
            outer_ring_cut = smoothstep(0.84, 0.74, ed)
            pinpoint_cut = smoothstep(0.13, 0.20, ed)  # 0 inside tiny pinpoint pupil -> stark dark _EyeRed center!
            iris_ring = outer_ring_cut * pinpoint_cut * eye_oval
            iris_g = np.clip(iris_ring * 0.96 * spokes, 0.0, 1.0)

            # Crisp bright inner & outer shock rings + twin trembling white shock glints in B channel
            outer_hi_ring = smoothstep(0.83, 0.78, ed) * smoothstep(0.69, 0.75, ed) * 0.65
            pupil_halo_ring = smoothstep(0.35, 0.22, ed) * smoothstep(0.14, 0.20, ed) * 0.58
            dot_hi1 = smoothstep(3.9, 1.8, np.hypot(px - (ecx - 8.5), py - (ecy - 4.5)))
            dot_hi2 = smoothstep(3.0, 1.4, np.hypot(px - (ecx + 8.5), py - (ecy + 9.5)))
            catch = np.clip(np.maximum(np.maximum(dot_hi1, dot_hi2), outer_hi_ring + pupil_halo_ring), 0.0, 1.0)
            catch *= smoothstep(0.98, 0.86, ed) * pinpoint_cut

            eye_total_r = np.maximum(eye_total_r, catch)
            iris_g = iris_g * (1.0 - dot_hi1 * 0.85) * (1.0 - dot_hi2 * 0.85)

            R = np.maximum(R, eye_total_r)
            G = np.maximum(G, iris_g)
            B = np.maximum(B, catch)

        elif expr == "smug":
            # Half-lidded ultra-smug teasing '¬ω¬' eyes!
            ew, eh = 25.0, 20.5
            # Heavy flat teasing half-lid cutting across upper half of eye
            lid_y = -3.0 + 0.05 * lx
            ed = np.hypot(lx / ew, (ly - 1.5) / eh)
            below_lid = smoothstep(lid_y - 1.2, lid_y + 2.4, ly)
            eye_semi = smoothstep(1.05, 0.90, ed) * below_lid

            # Bold horizontal-swept smug upper lash bar ('¬') + razor-sharp sassy outer cat-wing
            lid_bar = smoothstep(6.2, 3.0, np.abs(ly - (lid_y - 1.0))) * smoothstep(ew + 4.5, ew - 1.0, np.abs(lx))
            lid_y_out = -3.0 + 0.05 * ew
            cat_wing = smoothstep(5.6, 2.3, seg_dist(lx, ly, ew - 1.0, lid_y_out + 0.5, ew + 14.5, lid_y_out - 8.5))
            lower_rim = (
                smoothstep(1.06, 0.94, ed)
                * smoothstep(0.82, 0.92, ed)
                * smoothstep(8.0, 15.0, ly)
                * smoothstep(4.0, 16.0, lx)
            )
            # Low relaxed cocky teasing brow
            brow = smoothstep(4.8, 2.1, polyline_dist(lx, ly, [(-20.0, -21.5), (-1.0, -26.5), (22.0, -21.0)]))

            eye_total_r = np.maximum(np.maximum(eye_semi, lid_bar), np.maximum(np.maximum(cat_wing, lower_rim), brow))

            # Sly sideways-tucked ruby-violet iris & half-veiled dark pupil right under the heavy lid
            gaze_x = (px - (ecx + 2.5))  # subtle +2.5px sly side-glance in screen space!
            iris_inner = smoothstep(0.90, 0.72, ed) * eye_semi
            lower_grad = smoothstep(-2.0, 12.0, ly)
            pupil_core = smoothstep(5.8, 10.4, np.hypot(gaze_x * 1.08, ly - 1.8))
            crescent = smoothstep(0.84, 0.68, ed) * smoothstep(0.45, 0.64, ed) * smoothstep(6.0, 16.5, ly) * 0.35
            iris_g = iris_inner * np.clip((lower_grad * 0.92 + 0.25 * pupil_core) * (0.42 + 0.58 * pupil_core) + crescent, 0.0, 1.0)

            # Crisp sly glint tucked right under the flat upper lid + small lower-right sparkle dot
            glint1 = draw_star_mask(px, py, ecx - 5.5, ecy + 2.5, 6.2)
            glint2 = smoothstep(3.6, 1.7, np.hypot(px - (ecx + 8.5), py - (ecy + 9.5)))
            catch = np.maximum(glint1, glint2) * smoothstep(1.00, 0.85, ed) * smoothstep(lid_y - 0.5, lid_y + 3.0, ly)

            eye_total_r = np.maximum(eye_total_r, catch)
            iris_g = iris_g * (1.0 - catch * 0.85)

            R = np.maximum(R, eye_total_r)
            G = np.maximum(G, iris_g)
            B = np.maximum(B, catch)

        elif expr == "cry":
            # Shimmering T_T teary puppy-eyes with lower-lid droplet highlights!
            ew, eh = 24.6, 24.2
            ly_c = ly - 1.5  # slight +1.5px downward shift gives clean separation under sad pleading brows!
            ed = np.hypot(lx / ew, ly_c / eh)
            eye_oval = smoothstep(1.06, 0.90, ed)

            # Soft sad-drooped upper lash + downward-angled outer puppy-lash wing
            upper_arch_y = -eh * np.sqrt(np.maximum(0.0, 1.0 - np.clip(lx / (ew + 3.0), -1.0, 1.0) ** 2)) + 1.5
            upper_lash = smoothstep(6.0, 2.9, np.abs(ly - upper_arch_y)) * smoothstep(ew + 3.5, ew - 2.0, np.abs(lx))
            sad_wing = smoothstep(5.4, 2.2, seg_dist(lx, ly, ew - 2.5, 1.5, ew + 11.5, 7.5))
            # Deeply sad inner-raised pleading anime brows ('八'), cleanly separated above upper lash!
            brow = smoothstep(4.8, 2.1, polyline_dist(lx, ly, [(-19.0, -40.5), (-3.0, -35.8), (21.5, -24.8)]))

            # Single iconic plump outer-lower corner teardrop clinging to lower eyelashes (lx ~ +16.8, ly ~ +21.5)
            td_x = (lx - 16.8) / 6.4
            td_y = (ly - 21.8) / 8.0
            td_taper = 0.82 + 0.34 * np.clip(td_y, -1.0, 1.0)
            td_dist = np.hypot(td_x / td_taper, td_y)
            tear_outline_r = smoothstep(1.16, 0.90, td_dist)
            tear_inner_g = smoothstep(0.86, 0.45, td_dist) * 0.65
            tear_hi_b = smoothstep(0.76, 0.32, np.hypot((lx - 16.2) / 4.3, (ly - 22.4) / 5.4))

            eye_total_r = np.maximum(
                np.maximum(np.maximum(eye_oval, upper_lash), np.maximum(sad_wing, brow)),
                tear_outline_r,
            )

            # Extra-watery ruby-violet lower iris pool
            iris_inner = smoothstep(0.91, 0.72, ed) * eye_oval
            lower_grad = smoothstep(-6.0, 9.0, ly_c)
            pupil_core = smoothstep(5.5, 10.2, np.hypot(lx * 1.1, ly_c + 1.5))
            water_crescent = smoothstep(0.86, 0.68, ed) * smoothstep(0.42, 0.62, ed) * smoothstep(5.5, 18.0, ly_c) * 0.44
            iris_g = iris_inner * np.clip((lower_grad * 0.95 + 0.28 * pupil_core) * (0.48 + 0.52 * pupil_core) + water_crescent, 0.0, 1.0)
            iris_g = np.maximum(iris_g, tear_inner_g)

            # Shimmering multi-star puppy catchlights + brimming lower-lid tear meniscus arc + outer droplet gleam!
            star_big = draw_star_mask(px, py, ecx - 7.5, ecy - 5.5, 9.2)
            bub1 = smoothstep(4.3, 2.0, np.hypot(px - (ecx + 7.8), py - (ecy - 3.2)))
            bub2 = smoothstep(3.5, 1.6, np.hypot(px - (ecx - 8.8), py - (ecy + 7.8)))
            meniscus = (
                smoothstep(0.91, 0.81, ed)
                * smoothstep(0.66, 0.77, ed)
                * smoothstep(10.5, 17.5, ly_c)
                * 0.94
            )
            in_eye_catch = np.maximum(np.maximum(star_big, bub1), np.maximum(bub2, meniscus)) * smoothstep(1.02, 0.86, ed)
            catch = np.clip(np.maximum(in_eye_catch, tear_hi_b), 0.0, 1.0)

            eye_total_r = np.maximum(eye_total_r, catch)
            iris_g = iris_g * (1.0 - catch * 0.82)

            R = np.maximum(R, eye_total_r)
            G = np.maximum(G, iris_g)
            B = np.maximum(B, catch)

        else:
            # Polished expressive anime eye for happy, angry, blush, elated!
            ew = 24.0
            eh = 23.8
            if expr == "angry":
                ew, eh = 24.2, 19.8
            elif expr == "blush":
                ew, eh = 24.5, 25.0
            elif expr == "elated":
                ew, eh = 24.8, 25.6

            ed = np.hypot(lx / ew, ly / eh)
            eye_oval = smoothstep(1.06, 0.90, ed)

            if expr == "angry":
                angry_clip = smoothstep(-2.8, 2.4, ly - (-10.5 - 0.38 * lx))
                eye_oval *= angry_clip

            # Sculpted winged cat-eyelash arching along upper rim + crisp outer cat-wing + delicate lower corner tick
            upper_arch_y = -eh * np.sqrt(np.maximum(0.0, 1.0 - np.clip(lx / (ew + 3.2), -1.0, 1.0) ** 2))
            lash_thick = 3.1 + 0.8 * np.clip(lx / ew, 0.0, 1.0)
            upper_lash = smoothstep(lash_thick + 3.1, lash_thick, np.abs(ly - upper_arch_y)) * smoothstep(ew + 4.2, ew - 2.0, np.abs(lx))
            if expr == "angry":
                upper_lash *= smoothstep(-4.0, 2.0, ly - (-12.5 - 0.38 * lx))
            wing_tip_y = -11.5 if expr not in ("blush",) else -6.5
            if expr == "angry":
                wing_tip_y = -13.5
            cat_wing = smoothstep(5.8, 2.4, seg_dist(lx, ly, ew - 3.0, -5.0, ew + 13.5, wing_tip_y))
            lower_tick = smoothstep(3.8, 1.5, seg_dist(lx, ly, ew - 1.5, 4.5, ew + 7.5, 7.0))

            # Expressive anime brow above eye (safely inside UV quad!)
            if expr == "angry":
                brow_w = 2.4 + 0.9 * smoothstep(18.0, -18.0, lx)
                brow = smoothstep(brow_w + 2.8, brow_w, seg_dist(lx, ly, -21.0, -18.5, 23.0, -36.5))
            elif expr == "blush":
                brow = smoothstep(4.8, 2.0, polyline_dist(lx, ly, [(-19.5, -37.5), (0.0, -31.0), (21.5, -26.5)]))
            elif expr == "elated":
                brow = smoothstep(4.8, 2.1, polyline_dist(lx, ly, [(-19.0, -31.0), (0.0, -38.0), (20.0, -30.0)]))
            else:
                brow = smoothstep(4.9, 2.2, polyline_dist(lx, ly, [(-19.5, -24.5), (2.0, -30.5), (22.0, -35.0)]))

            eye_total_r = np.maximum(np.maximum(eye_oval, upper_lash), np.maximum(cat_wing, np.maximum(lower_tick, brow)))

            # Ruby-violet luminous lower/inner anime iris crescent + dark central pupil core + lower gem rim
            iris_inner = smoothstep(0.90, 0.72, ed) * eye_oval
            lower_grad = smoothstep(-5.5, 9.5, ly)
            pupil_r = 5.2 if expr == "angry" else 5.8
            pupil_core = smoothstep(pupil_r, pupil_r + 4.8, np.hypot(lx * 1.12, ly + 1.0))
            crescent = smoothstep(0.84, 0.68, ed) * smoothstep(0.45, 0.64, ed) * smoothstep(5.5, 18.0, ly) * 0.36
            iris_g = iris_inner * np.clip((lower_grad * 0.95 + 0.25 * pupil_core) * (0.44 + 0.56 * pupil_core) + crescent, 0.0, 1.0)

            # Crisp white anime catchlights (B channel, screen-consistent lighting!)
            star_rad = 9.0 if expr == "elated" else (8.6 if expr == "blush" else (7.0 if expr == "angry" else 7.8))
            star = draw_star_mask(px, py, ecx - 7.5, ecy - 6.8, star_rad)
            if expr == "elated":
                dot2 = draw_star_mask(px, py, ecx + 8.0, ecy + 7.5, 5.6)
            else:
                dot2 = smoothstep(4.3, 2.2, np.hypot(px - (ecx + 7.8), py - (ecy + 7.8)))
            pin_glint = smoothstep(2.5, 1.1, np.hypot(px - (ecx + 8.5), py - (ecy - 7.2)))

            if expr == "blush":
                dot3 = smoothstep(3.4, 1.6, np.hypot(px - (ecx - 8.5), py - (ecy + 6.8)))
                catch = np.maximum(np.maximum(star, dot2), np.maximum(dot3, pin_glint))
            else:
                catch = np.maximum(star, np.maximum(dot2, pin_glint))
            catch *= smoothstep(1.02, 0.86, ed)

            eye_total_r = np.maximum(eye_total_r, catch)
            iris_g = iris_g * (1.0 - catch * 0.85)

            R = np.maximum(R, eye_total_r)
            G = np.maximum(G, iris_g)
            B = np.maximum(B, catch)

    # ---- Mouth (encoded in Alpha: A=1 outside mouth, A=0 inside mouth, R=G=B=0 around mouth!) ----
    mcx, mcy = 256.0, 266.0
    mx = px - mcx
    my = py - mcy

    if expr in ("happy", "blink"):
        # Sculpted closed 'ω' (omega / :3) tsundere cat-pout stroke with calligraphic taper!
        lobe_r = 18.0
        dl = np.abs(np.hypot(mx + lobe_r, my + 4.0) - lobe_r)
        dr = np.abs(np.hypot(mx - lobe_r, my + 4.0) - lobe_r)
        arc_d = np.where(mx < 0, dl, dr)
        cap_l = np.hypot(mx + 2.0 * lobe_r, my + 4.0)
        cap_r = np.hypot(mx - 2.0 * lobe_r, my + 4.0)
        cap_mid = np.hypot(mx, my + 4.0)
        d_omega = np.where(my >= -4.0, arc_d, np.minimum(cap_mid, np.minimum(cap_l, cap_r)))
        taper = 5.0 - 1.1 * smoothstep(22.0, 36.0, np.abs(mx))
        mouth_mask = smoothstep(taper + 3.2, taper, d_omega)

    elif expr == "blush":
        # Cute quivering wavy flustered '〰' squiggle mouth!
        in_x = np.clip(mx, -31.0, 31.0)
        wave_y = 5.2 * np.sin(in_x / 31.0 * 2.5 * math.pi)
        d_wave = np.hypot(mx - in_x, my - (wave_y + 3.0))
        taper = 4.6 - 1.0 * smoothstep(22.0, 31.0, np.abs(mx))
        mouth_mask = smoothstep(taper + 3.1, taper, d_wave)

    elif expr == "angry":
        # Fierce tsundere open trapezoid/cat-frown shout with crisp sharp upper canine fang!
        top_y = -7.0 + 0.011 * (mx * mx)
        bot_y = 20.5 + 0.0055 * (mx * mx)
        side_w = 27.5 + 0.22 * (my + 7.0)
        in_mouth = (
            smoothstep(-2.8, 2.0, my - top_y)
            * smoothstep(-2.8, 2.0, bot_y - my)
            * smoothstep(-2.8, 2.0, side_w - np.abs(mx))
        )
        fang_w = np.maximum(0.0, 6.4 * (1.0 - (my - (-4.2)) / 13.0))
        in_fang = smoothstep(2.0, 0.4, np.abs(mx - 12.0) - fang_w) * smoothstep(-6.0, -3.0, my) * smoothstep(10.5, 8.0, my)
        mouth_mask = np.clip(in_mouth * (1.0 - in_fang), 0.0, 1.0)

    elif expr == "shock":
        # Gasped open rounded-triangle anime shock mouth ('△')!
        # Apex at (0, -11.5), widening smoothly to +-25 at my=+22, with gently concave arched lower lip
        t_vert = np.clip((my + 11.5) / 33.5, 0.0, 1.0)
        half_w = 3.5 + 22.0 * (t_vert ** 0.86)
        bot_arch = 22.0 - 3.2 * (1.0 - np.clip(mx / 25.5, -1.0, 1.0) ** 2)
        in_tri = (
            smoothstep(-2.4, 2.0, my - (-11.5))
            * smoothstep(-2.4, 2.0, bot_arch - my)
            * smoothstep(-2.4, 2.0, half_w - np.abs(mx))
        )
        mouth_mask = np.clip(in_tri, 0.0, 1.0)

    elif expr == "smug":
        # Cocky crooked fang smirk ('¬ω¬'): true smug 'ω' left cat-lobe dipping down, rising to center cusp,
        # and sweeping UP into a cocky open right grin pocket with a sharp white canine fang!
        in_lx = np.clip(mx, -30.0, 0.0)
        stroke_y = -2.0 + 9.2 * np.sin(((-in_lx) / 30.0) * math.pi)
        d_left_stroke = np.hypot(mx - in_lx, my - stroke_y)
        left_smirk = smoothstep(7.4, 4.2, d_left_stroke) * smoothstep(4.0, -2.0, mx)

        # Right open cocky smirk wedge: mx in [-3..+37], sweeping UP to (+37, -11.0)
        u_r = np.clip((mx + 3.0) / 40.0, 0.0, 1.0)
        top_smirk = -1.8 - 9.5 * (u_r ** 1.10)
        pocket_depth = 23.0 * np.sin(math.pi * (u_r ** 0.78)) * (1.0 - 0.15 * u_r)
        bot_smirk = top_smirk + pocket_depth
        open_wedge = (
            smoothstep(-2.2, 1.8, my - top_smirk)
            * smoothstep(-2.2, 1.8, bot_smirk - my)
            * smoothstep(-4.5, -1.0, mx)
            * smoothstep(38.0, 35.0, mx)
        )
        # Sharp cocky white canine fang jutting down from the angled upper smirk lip at mx=+19.0!
        fang_top = -1.8 - 9.5 * (((19.0 + 3.0) / 40.0) ** 1.10)
        fang_rel_y = my - fang_top
        fang_w = np.maximum(0.0, 5.8 * (1.0 - fang_rel_y / 12.8))
        in_fang = (
            smoothstep(1.9, 0.35, np.abs(mx - 19.0) - fang_w)
            * smoothstep(-2.0, 0.5, fang_rel_y)
            * smoothstep(13.8, 11.6, fang_rel_y)
        )
        right_wedge = open_wedge * (1.0 - in_fang)
        mouth_mask = np.clip(np.maximum(left_smirk, right_wedge), 0.0, 1.0)

    elif expr == "cry":
        # Trembling wavy downturning sad pout ('~︵~')!
        in_x = np.clip(mx, -32.0, 32.0)
        frown_arch = -4.5 + 0.0175 * (in_x * in_x)
        tremble = 2.6 * np.cos(in_x / 32.0 * 3.0 * math.pi)
        d_pout = np.hypot(mx - in_x, my - (frown_arch + tremble + 3.0))
        taper = 4.8 - 1.1 * smoothstep(22.0, 32.0, np.abs(mx))
        mouth_mask = smoothstep(taper + 3.1, taper, d_pout)

    else:  # elated / dere
        # Joyful open ':3' cat-smile mouth (ω upper lip + rounded happy D-bowl lower lip + cute tiny fang!)
        top_y = -3.5 + 6.8 * np.exp(-((mx / 7.8) ** 2)) - 0.004 * (mx * mx)
        bot_y = 28.5 * np.sqrt(np.maximum(0.0, 1.0 - np.clip(mx / 36.5, -1.0, 1.0) ** 2)) - 2.0
        in_mouth = (
            smoothstep(-2.5, 2.0, my - top_y)
            * smoothstep(-2.5, 2.0, bot_y - my)
            * smoothstep(37.5, 34.0, np.abs(mx))
        )
        fang_w = np.maximum(0.0, 5.0 * (1.0 - (my - (-3.8)) / 10.2))
        in_fang = smoothstep(2.0, 0.4, np.abs(mx - 15.5) - fang_w) * smoothstep(-5.5, -3.0, my) * smoothstep(8.2, 5.8, my)
        mouth_mask = np.clip(in_mouth * (1.0 - in_fang), 0.0, 1.0)

    # Guarantee zero R/G/B bleed into mouth area
    R = R * (1.0 - mouth_mask)
    G = G * (1.0 - mouth_mask)
    B = B * (1.0 - mouth_mask)
    A = 1.0 - mouth_mask

    rgba = np.stack([
        np.clip(R * 255.0, 0, 255).astype(np.uint8),
        np.clip(G * 255.0, 0, 255).astype(np.uint8),
        np.clip(B * 255.0, 0, 255).astype(np.uint8),
        np.clip(A * 255.0, 0, 255).astype(np.uint8),
    ], axis=-1)
    out_path = os.path.join(ASSETS_DIR, filename)
    Image.fromarray(rgba, "RGBA").save(out_path)
    print("Saved", filename)


def add_white_sticker_outline(img, radius_px=10, color=(255, 246, 250, 245)):
    """Soft crisp SR2-style sticker outline around alpha silhouette."""
    alpha = img.split()[3]
    dilated = alpha.filter(ImageFilter.MaxFilter(radius_px * 2 + 1)).filter(ImageFilter.GaussianBlur(2.2))
    outline = Image.new("RGBA", img.size, color)
    a_np = (np.array(dilated, dtype=np.float32) * (color[3] / 255.0)).clip(0, 255).astype(np.uint8)
    outline.putalpha(Image.fromarray(a_np, "L"))
    return Image.alpha_composite(outline, img)


def build_slime_portrait(out_size, out_name, pedia_mode=False, radiant=False):
    """Supersampled 1024x1024 stylized SR2 anime Tsundere Slime illustration -> downsampled Lanczos.
    When radiant=True, renders her SR2 1.3.0 Celestial Radiant variant (Champagne-Gold #FFF5C4 -> Prismatic
    Rose-Magenta #FF5ED2 -> Astral Turquoise-Cyan #2CE6FF body, pearlescent platinum-lavender drill curls
    with rainbow highlights, royal sapphire-cyan #1E62FF & diamond-gold bows + Sailor choker, starry
    cyan-gold anime eyes, and 4-point prismatic Radiant sparkles)."""
    W = 1024
    canvas = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    px = np.arange(W, dtype=np.float32)[None, :]
    py = np.arange(W, dtype=np.float32)[:, None]

    def layer_from_mask(mask, rgb_arr):
        rgba = np.zeros((W, W, 4), dtype=np.uint8)
        rgba[..., :3] = np.clip(rgb_arr, 0, 255).astype(np.uint8)
        rgba[..., 3] = np.clip(mask * 255.0, 0, 255).astype(np.uint8)
        return Image.fromarray(rgba, "RGBA")

    def rainbow_pastel(phase_arr):
        r_rb = 0.5 + 0.5 * np.cos(phase_arr)
        g_rb = 0.5 + 0.5 * np.cos(phase_arr - 2.094395)
        b_rb = 0.5 + 0.5 * np.cos(phase_arr + 2.094395)
        # Luminous celestial pastel rainbow (champagne-gold / sakura-magenta / astral-cyan / mint-opal)
        return np.stack([145.0 + 110.0 * r_rb, 140.0 + 115.0 * g_rb, 165.0 + 90.0 * b_rb], axis=-1)

    # Slight sassy 5.5 deg tilt!
    ang = math.radians(-5.5)
    ca, sa = math.cos(ang), math.sin(ang)
    cx, cy = 512.0, 558.0 if pedia_mode else 548.0
    tx = (px - cx) * ca - (py - cy) * sa
    ty = (px - cx) * sa + (py - cy) * ca

    # ---- 1. Richer 4-Tier Sculpted Spiral Drill-Curl Twin-Tails + Delicate Flyaway Wisps ----
    for side in (-1.0, 1.0):
        tail_mask = np.zeros((W, W), dtype=np.float32)
        tail_col = np.zeros((W, W, 3), dtype=np.float32)

        # Delicate outer flyaway hair wisp arcing gracefully outside upper-mid drill
        w_pts = [
            (side * 285.0, -170.0),
            (side * 442.0, -95.0),
            (side * 474.0, +25.0),
            (side * 444.0, +135.0),
        ]
        wisp_m = np.zeros((W, W), dtype=np.float32)
        for s_i in range(22):
            tf = s_i / 21.0
            u1 = 1.0 - tf
            wx = (u1 ** 3) * w_pts[0][0] + 3 * (u1 ** 2) * tf * w_pts[1][0] + 3 * u1 * (tf ** 2) * w_pts[2][0] + (tf ** 3) * w_pts[3][0]
            wy = (u1 ** 3) * w_pts[0][1] + 3 * (u1 ** 2) * tf * w_pts[1][1] + 3 * u1 * (tf ** 2) * w_pts[2][1] + (tf ** 3) * w_pts[3][1]
            wrad = 14.0 * math.sin(math.pi * (0.12 + 0.86 * tf)) * (1.0 - 0.55 * tf)
            wisp_m = np.maximum(wisp_m, smoothstep(wrad + 2.0, wrad - 1.5, np.hypot(tx - wx, ty - wy)))
        wisp_rgb = [202.0, 174.0, 252.0] if radiant else [218.0, 56.0, 122.0]
        wisp_col = np.full((W, W, 3), wisp_rgb, dtype=np.float32)
        tail_col = wisp_col * wisp_m[..., None]
        tail_mask = np.maximum(tail_mask, wisp_m)

        # 4 cascading sculpted tulip/conical spiral drill-curl bell tiers per side!
        tiers = [
            (side * 316, -138, 124, 96, -side * 0.34),
            (side * 376, -30, 134, 105, -side * 0.16),
            (side * 386, +88, 115, 95, +side * 0.06),
            (side * 356, +194, 84, 78, +side * 0.24),
        ]
        prev_tier_m = np.zeros((W, W), dtype=np.float32)
        for ti, (bx, by, rx, ry, rot_t) in enumerate(tiers):
            ct, st = math.cos(rot_t), math.sin(rot_t)
            lx = (tx - bx) * ct - (ty - by) * st
            ly = (tx - bx) * st + (ty - by) * ct
            yn = np.clip(ly / ry, -1.2, 1.2)
            pinch = 1.04 - 0.27 * yn + 0.045 * np.sin(yn * 3.6 + side * 0.5)
            xn = lx / (rx * np.maximum(0.38, pinch))
            d = np.hypot(xn, ly / ry)
            m = smoothstep(1.03, 0.96, d)

            t_grad = np.clip((ti + 0.52 * (yn + 1.0)) / 4.25, 0.0, 1.0)
            if radiant:
                # Pearlescent champagne-platinum -> lilac-lavender -> astral aqua-periwinkle curl tips!
                c_top = np.array([255.0, 248.0, 232.0])
                c_mid_h = np.array([216.0, 180.0, 255.0])
                c_bot = np.array([108.0, 198.0, 255.0])
            else:
                c_top = np.array([255.0, 154.0, 198.0])
                c_mid_h = np.array([232.0, 68.0, 136.0])
                c_bot = np.array([156.0, 18.0, 76.0])
            base_c = np.where(
                (t_grad < 0.5)[..., None],
                c_top * (1.0 - t_grad * 2.0)[..., None] + c_mid_h * (t_grad * 2.0)[..., None],
                c_mid_h * (1.0 - (t_grad - 0.5) * 2.0)[..., None] + c_bot * ((t_grad - 0.5) * 2.0)[..., None],
            )

            helical_phase = xn * 4.2 + side * yn * 2.1
            spiral_wave = 0.5 + 0.5 * np.sin(helical_phase)
            fine_fibers = 0.5 + 0.5 * np.sin(xn * 16.0 + side * yn * 5.0)

            col = base_c * (0.88 + 0.12 * spiral_wave)[..., None]
            if radiant:
                rb_strands = rainbow_pastel(xn * 3.2 - yn * 2.0 + ti * 1.15)
                col = col * (1.0 - 0.24 * (spiral_wave ** 1.8))[..., None] + rb_strands * (0.28 * (spiral_wave ** 1.8) + 0.07 * fine_fibers)[..., None]
            else:
                col = col + np.array([255.0, 210.0, 232.0]) * (((spiral_wave ** 2.2) * 0.20 + fine_fibers * 0.06) * (1.0 - 0.30 * t_grad))[..., None]

            crescent_shad = np.clip(np.roll(prev_tier_m, 16, axis=0) - prev_tier_m, 0.0, 1.0) * m
            rim_dark = smoothstep(0.74, 1.0, d) * 0.28 + smoothstep(-0.96, -0.55, yn) * 0.16 + crescent_shad * 0.26
            if radiant:
                # Cool lavender-indigo shadow tint instead of muddy grey-black on pearlescent curls
                shad_w = np.clip(rim_dark, 0.0, 0.54)[..., None]
                col = col * (1.0 - shad_w * 0.72) + np.array([118.0, 88.0, 196.0]) * (shad_w * 0.72)
            else:
                col = col * (1.0 - np.clip(rim_dark, 0.0, 0.58))[..., None]

            zig_y = -0.26 + 0.08 * np.sin(xn * 5.5)
            shine = smoothstep(0.46, 0.12, np.hypot((xn + side * 0.18) / 0.48, (yn - zig_y) / 0.22))
            if radiant:
                rb_shine = rainbow_pastel(xn * 4.5 + ti * 1.4) * 0.55 + np.array([255.0, 252.0, 242.0]) * 0.45
                col = np.clip(col + rb_shine * (shine * (0.64 - 0.07 * ti))[..., None], 0, 255)
            else:
                col = np.clip(col + np.array([255.0, 234.0, 245.0]) * (shine * (0.56 - 0.08 * ti))[..., None], 0, 255)

            rim_line = smoothstep(1.025, 0.965, d) * smoothstep(0.885, 0.95, d)
            hair_line_rgb = np.array([62.0, 32.0, 134.0]) if radiant else np.array([96.0, 10.0, 44.0])
            col = col * (1.0 - rim_line * 0.64)[..., None] + hair_line_rgb * (rim_line * 0.64)[..., None]

            tail_col = tail_col * (1.0 - m)[..., None] + col * m[..., None]
            tail_mask = np.maximum(tail_mask, m)
            prev_tier_m = m

        # Bouncy tapered spiral J-hook curl tip at bottom of 4th drill tier!
        tip_pts = [(side * 342.0, 244.0), (side * 366.0, 286.0), (side * 402.0, 272.0)]
        tip_m = np.zeros((W, W), dtype=np.float32)
        for s_i in range(16):
            tf = s_i / 15.0
            qx = (1 - tf) ** 2 * tip_pts[0][0] + 2 * (1 - tf) * tf * tip_pts[1][0] + (tf ** 2) * tip_pts[2][0]
            qy = (1 - tf) ** 2 * tip_pts[0][1] + 2 * (1 - tf) * tf * tip_pts[1][1] + (tf ** 2) * tip_pts[2][1]
            trad = 25.0 * (1.0 - 0.84 * (tf ** 1.25))
            tip_m = np.maximum(tip_m, smoothstep(trad + 2.0, trad - 1.5, np.hypot(tx - qx, ty - qy)))
        tip_er = np.array(Image.fromarray((tip_m * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(7)), dtype=np.float32) / 255.0
        tip_rim = np.clip(tip_m - tip_er, 0.0, 1.0)
        tip_base_rgb = [108.0, 186.0, 250.0] if radiant else [152.0, 18.0, 74.0]
        tip_rim_rgb = np.array([58.0, 30.0, 128.0]) if radiant else np.array([92.0, 8.0, 42.0])
        tip_c = np.full((W, W, 3), tip_base_rgb, dtype=np.float32)
        tip_c = tip_c * (1.0 - 0.62 * tip_rim)[..., None] + tip_rim_rgb * (0.62 * tip_rim)[..., None]
        new_tip = tip_m * (1.0 - tail_mask * 0.75)
        tail_col = tail_col * (1.0 - new_tip)[..., None] + tip_c * new_tip[..., None]
        tail_mask = np.maximum(tail_mask, tip_m)
        canvas = Image.alpha_composite(canvas, layer_from_mask(tail_mask, tail_col))

    # ---- 2. Bouncy Squash-Pear Jelly Slime Body ----
    squish = 1.0 + 0.08 * np.clip(ty / 270.0, -1.0, 1.0)
    bd = np.hypot(tx / (278.0 * squish), ty / 258.0)
    body_m = smoothstep(1.015, 0.985, bd)

    vy = np.clip((ty + 258.0) / 516.0, 0.0, 1.0)
    if radiant:
        # Celestial Opal-Sakura / Champagne-Gold (#FFF5C4) -> Prismatic Rose-Magenta (#FF5ED2) -> Astral Turquoise-Cyan (#2CE6FF)!
        c_hi = np.array([255.0, 245.0, 196.0])
        c_mid = np.array([255.0, 94.0, 210.0])
        c_lo = np.array([44.0, 230.0, 255.0])
    else:
        c_hi = np.array([255.0, 162.0, 202.0])
        c_mid = np.array([242.0, 82.0, 144.0])
        c_lo = np.array([178.0, 32.0, 92.0])
    b_col = np.where(
        (vy < 0.52)[..., None],
        c_hi * (1.0 - vy / 0.52)[..., None] + c_mid * (vy / 0.52)[..., None],
        c_mid * (1.0 - (vy - 0.52) / 0.48)[..., None] + c_lo * ((vy - 0.52) / 0.48)[..., None],
    )
    if radiant:
        # Iridescent opal subsurface shimmer + prismatic fresnel rim sheen!
        inner_glow = smoothstep(0.88, 0.18, np.hypot((tx + 28.0) / 210.0, (ty + 42.0) / 185.0))
        b_col = b_col * (1.0 - 0.28 * inner_glow)[..., None] + np.array([255.0, 244.0, 214.0]) * (0.28 * inner_glow)[..., None]
        fresnel = smoothstep(0.62, 0.95, bd) * smoothstep(1.01, 0.96, bd)
        rb_fres = rainbow_pastel(tx / 95.0 - ty / 120.0 + 0.8)
        b_col = b_col * (1.0 - 0.34 * fresnel)[..., None] + rb_fres * (0.34 * fresnel)[..., None]
    else:
        inner_glow = smoothstep(0.88, 0.20, np.hypot((tx + 25.0) / 210.0, (ty + 30.0) / 190.0))
        b_col = b_col * (1.0 - 0.25 * inner_glow)[..., None] + np.array([255.0, 195.0, 218.0]) * (0.25 * inner_glow)[..., None]

    jelly_spot = smoothstep(1.0, 0.85, np.hypot((tx + 145.0) / 46.0, (ty + 150.0) / 26.0))
    b_col = b_col * (1.0 - 0.62 * jelly_spot)[..., None] + np.array([255.0, 252.0, 250.0]) * (0.62 * jelly_spot)[..., None]
    b_edge = smoothstep(1.01, 0.985, bd) * smoothstep(0.945, 0.98, bd)
    body_edge_rgb = np.array([68.0, 28.0, 136.0]) if radiant else np.array([118.0, 14.0, 56.0])
    b_col = b_col * (1.0 - 0.55 * b_edge)[..., None] + body_edge_rgb * (0.55 * b_edge)[..., None]
    canvas = Image.alpha_composite(canvas, layer_from_mask(body_m, b_col))

    # Helper for shading silk ribbon parts (Crimson + Pearl-White normally; Royal Sapphire-Cyan #1E62FF + Diamond-Gold when Radiant!)
    def shade_ribbon_part(part_m, base_rgb, sheen_cx, sheen_cy, sheen_rx, sheen_ry, trim_mask=None, pleat_field=None):
        col = np.full((W, W, 3), base_rgb, dtype=np.float32)
        sh = smoothstep(1.0, 0.2, np.hypot((tx - sheen_cx) / sheen_rx, (ty - sheen_cy) / sheen_ry))
        sheen_add = np.array([64.0, 148.0, 95.0]) if radiant else np.array([62.0, 26.0, 38.0])
        pleat_add = np.array([38.0, 96.0, 62.0]) if radiant else np.array([48.0, 14.0, 24.0])
        trim_rgb = np.array([255.0, 236.0, 138.0]) if radiant else np.array([255.0, 244.0, 249.0])
        rim_rgb = np.array([12.0, 26.0, 108.0]) if radiant else np.array([82.0, 4.0, 20.0])
        col = np.clip(col + sheen_add * (sh * 0.80)[..., None], 0, 255)
        if pleat_field is not None:
            col = np.clip(col + pleat_field[..., None] * pleat_add, 0, 255)
        if trim_mask is not None:
            col = col * (1.0 - trim_mask * 0.92)[..., None] + trim_rgb * (trim_mask * 0.92)[..., None]
        er = np.array(Image.fromarray((part_m * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(7)), dtype=np.float32) / 255.0
        rim = np.clip(part_m - er, 0.0, 1.0)
        col = col * (1.0 - 0.66 * rim)[..., None] + rim_rgb * (0.66 * rim)[..., None]
        return layer_from_mask(part_m, col)

    rib_wing_rgb = [30.0, 98.0, 255.0] if radiant else [214.0, 20.0, 58.0]
    rib_knot_rgb = [44.0, 124.0, 255.0] if radiant else [226.0, 24.0, 64.0]
    rib_tail_rgb = [22.0, 74.0, 224.0] if radiant else [176.0, 13.0, 46.0]
    rib_shad_rgb = [24, 56, 136] if radiant else [105, 8, 44]

    # ---- 2.5. Pleated Sailor Neck-Choker Bow with Golden Heart Bell (Under Chin!) ----
    ccx, ccy = 0.0, 192.0
    choker_y_curve = ccy - 6.0 + 0.0017 * (tx * tx)
    collar_span = smoothstep(182.0, 150.0, np.abs(tx))
    collar_m = smoothstep(13.5, 10.0, np.abs(ty - choker_y_curve)) * collar_span * body_m
    collar_trim = (
        (smoothstep(10.5, 8.2, np.abs(ty - (choker_y_curve - 6.8))) + smoothstep(10.5, 8.2, np.abs(ty - (choker_y_curve + 6.8))))
        * collar_m
    )
    collar_trim = np.clip(collar_trim, 0.0, 1.0)
    collar_shad = np.roll(collar_m, 10, axis=0) * body_m * 0.30
    canvas = Image.alpha_composite(canvas, layer_from_mask(collar_shad, np.full((W, W, 3), rib_shad_rgb)))
    canvas = Image.alpha_composite(canvas, shade_ribbon_part(collar_m, rib_tail_rgb, 0.0, ccy - 8.0, 110.0, 16.0, collar_trim))

    # Sailor bow fluttering V-notched short tails (tucked neatly at lower chin)
    for side in (-1.0, 1.0):
        st_x, st_y, st_rot = ccx + side * 42.0, ccy + 40.0, -side * 0.34
        cb, sb = math.cos(st_rot), math.sin(st_rot)
        lx = (tx - st_x) * cb - (ty - st_y) * sb
        ly = (tx - st_x) * sb + (ty - st_y) * cb
        flare = 0.62 + 0.48 * np.clip((ly + 38.0) / 76.0, 0.0, 1.0)
        notch = smoothstep(-5.0, 5.0, (32.0 - np.abs(lx) * 1.15) - ly)
        stm = smoothstep(21.0 * flare, 17.5 * flare, np.abs(lx)) * smoothstep(40.0, 35.0, np.abs(ly)) * notch
        shem = smoothstep(7.5, 3.2, np.abs((25.0 - np.abs(lx) * 1.12) - ly)) * stm
        canvas = Image.alpha_composite(canvas, shade_ribbon_part(stm, rib_tail_rgb, st_x, st_y, 20.0, 28.0, shem))

    # Pleated Sailor Bow Wings
    for side in (-1.0, 1.0):
        wx, wy, wrot = ccx + side * 66.0, ccy + 2.0, -side * 0.14
        cb, sb = math.cos(wrot), math.sin(wrot)
        lx = (tx - wx) * cb - (ty - wy) * sb
        ly = (tx - wx) * sb + (ty - wy) * cb
        dir_out = lx * side
        taper_y = 0.36 + 0.72 * np.clip((dir_out + 66.0) / 132.0, 0.0, 1.0)
        pleat_scallop = 1.0 + 0.045 * np.cos(ly / (36.0 * np.maximum(0.3, taper_y)) * math.pi * 2.0) * smoothstep(-10.0, 40.0, dir_out)
        wd = np.hypot(lx / (66.0 * pleat_scallop), ly / (40.0 * taper_y))
        wm = smoothstep(1.03, 0.95, wd)
        ang_p = ly / np.maximum(18.0, 38.0 * taper_y)
        pleat_groove1 = np.exp(-(((ang_p - 0.28) / 0.13) ** 2))
        pleat_groove2 = np.exp(-(((ang_p + 0.28) / 0.13) ** 2))
        pleat_ridge = np.exp(-((ang_p / 0.18) ** 2))
        pleat_f = (0.55 * pleat_ridge - 0.85 * (pleat_groove1 + pleat_groove2)) * smoothstep(-45.0, 25.0, dir_out)
        tip_trim = smoothstep(0.85, 0.78, wd) * smoothstep(0.66, 0.73, wd) * smoothstep(4.0, 24.0, dir_out) * wm
        w_shad = np.roll(wm, 8, axis=0) * body_m * 0.22
        canvas = Image.alpha_composite(canvas, layer_from_mask(w_shad, np.full((W, W, 3), rib_shad_rgb)))
        canvas = Image.alpha_composite(canvas, shade_ribbon_part(wm, rib_wing_rgb, wx, wy - 10.0, 44.0, 22.0, tip_trim, pleat_f))

    # Plump Center Knot of Sailor Choker Bow
    ck_d = np.hypot((tx - ccx) / 23.0, (ty - ccy) / 21.0)
    ck_m = smoothstep(1.04, 0.92, ck_d)
    canvas = Image.alpha_composite(canvas, shade_ribbon_part(ck_m, rib_knot_rgb, ccx - 4.0, ccy - 6.0, 15.0, 14.0))

    # Gleaming 3D Golden Heart Bell hanging right beneath the Sailor bow center knot!
    bcx_bell, bcy_bell = ccx, ccy + 27.0
    ring_d = np.abs(np.hypot((tx - ccx) / 8.5, (ty - (ccy + 10.0)) / 7.5) - 1.0)
    ring_m = smoothstep(0.42, 0.16, ring_d)
    canvas = Image.alpha_composite(canvas, layer_from_mask(ring_m, np.full((W, W, 3), [252, 208, 64] if radiant else [245, 188, 38])))

    bhx = (tx - bcx_bell) / 27.0
    bhy = -(ty - bcy_bell) / 25.0 + 0.22
    bh_eq = (bhx * bhx + bhy * bhy - 0.66) ** 3 - (bhx * bhx) * (np.maximum(0.0, bhy + 0.35) ** 3) * 1.85
    bell_m = smoothstep(0.07, -0.04, bh_eq) * smoothstep(1.42, 1.02, np.hypot(bhx, bhy))
    bell_shad = np.roll(bell_m, 7, axis=0) * 0.35
    canvas = Image.alpha_composite(canvas, layer_from_mask(bell_shad, np.full((W, W, 3), [18, 42, 108] if radiant else [78, 8, 26])))
    bell_grad = np.clip((ty - (bcy_bell - 22.0)) / 46.0, 0.0, 1.0)
    bell_hi_c = np.array([255.0, 248.0, 172.0]) if radiant else np.array([255.0, 236.0, 124.0])
    bell_lo_c = np.array([245.0, 178.0, 32.0]) if radiant else np.array([235.0, 156.0, 22.0])
    bell_col = bell_hi_c * (1.0 - bell_grad)[..., None] + bell_lo_c * bell_grad[..., None]
    bell_spec = smoothstep(1.0, 0.2, np.hypot((tx - (bcx_bell - 8.5)) / 9.5, (ty - (bcy_bell - 7.5)) / 8.0))
    bell_col = np.clip(bell_col + np.array([255.0, 254.0, 240.0]) * (bell_spec * 0.72)[..., None], 0, 255)
    bell_hole = smoothstep(5.4, 3.4, np.hypot(tx - bcx_bell, ty - (bcy_bell + 4.5)))
    bell_slit = smoothstep(3.0, 1.4, seg_dist(tx, ty, bcx_bell - 11.5, bcy_bell + 5.0, bcx_bell + 11.5, bcy_bell + 5.0))
    bell_vslit = smoothstep(2.8, 1.3, seg_dist(tx, ty, bcx_bell, bcy_bell + 5.0, bcx_bell, bcy_bell + 18.0))
    slit_mask = np.clip(np.maximum(bell_hole, np.maximum(bell_slit, bell_vslit)), 0.0, 1.0)
    bell_er = np.array(Image.fromarray((bell_m * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(7)), dtype=np.float32) / 255.0
    bell_rim = np.clip(bell_m - bell_er, 0.0, 1.0)
    dark_bronze = np.array([104.0, 48.0, 6.0])
    bell_col = bell_col * (1.0 - 0.72 * bell_rim)[..., None] + dark_bronze * (0.72 * bell_rim)[..., None]
    bell_col = bell_col * (1.0 - 0.88 * slit_mask)[..., None] + np.array([76.0, 30.0, 2.0]) * (0.88 * slit_mask)[..., None]
    canvas = Image.alpha_composite(canvas, layer_from_mask(bell_m, bell_col))

    # ---- 3. Cheek Blush Ovals & Diagonal '///' Anime Hash-Lines ----
    blush_m = np.zeros((W, W), dtype=np.float32)
    hash_m = np.zeros((W, W), dtype=np.float32)
    for side in (-1.0, 1.0):
        bcx, bcy = side * 144.0, 50.0
        od = np.hypot((tx - bcx) / 60.0, (ty - bcy) / 35.0)
        blush_m = np.maximum(blush_m, np.exp(-od * od * 1.4) * smoothstep(1.25, 0.3, od) * body_m)
        for h_off in (-25.0, 0.0, 25.0):
            hd = seg_dist(tx, ty, bcx + h_off - 7.0, bcy + 14.0, bcx + h_off + 7.0, bcy - 14.0)
            hash_m = np.maximum(hash_m, smoothstep(5.5, 2.8, hd) * body_m)
    blush_rgb = [255, 76, 182] if radiant else [255, 68, 128]
    hash_rgb = [206, 20, 128] if radiant else [205, 16, 78]
    canvas = Image.alpha_composite(canvas, layer_from_mask(blush_m * 0.76, np.full((W, W, 3), blush_rgb)))
    canvas = Image.alpha_composite(canvas, layer_from_mask(hash_m * 0.92, np.full((W, W, 3), hash_rgb)))

    # ---- 4. Big Sparkling Winged Anime Eyes, Sassy Angled Tsundere Brows, & Cute 'ω' Fang-Pout ----
    for side in (-1.0, 1.0):
        ecx, ecy = side * 114.0, -12.0
        lx = (tx - ecx) * side
        ly = ty - ecy
        ed = np.hypot(lx / 43.0, ly / 46.0)
        e_m = smoothstep(1.03, 0.95, ed)
        ig = smoothstep(-8.0, 24.0, ly) * smoothstep(0.95, 0.78, ed)
        pupil = smoothstep(12.0, 20.5, np.hypot(lx * 1.1, ly + 2.0))
        if radiant:
            # Starry Cyan-Gold Anime Eyes: midnight-indigo top -> luminous Astral Cyan mid -> gleaming Champagne-Gold lower crescent!
            ecol = np.array([24.0, 14.0, 74.0]) * (1.0 - ig)[..., None] + np.array([28.0, 224.0, 255.0]) * ig[..., None]
            ecol = ecol * (0.50 + 0.50 * pupil)[..., None]
            gold_cres = smoothstep(0.88, 0.68, ed) * smoothstep(0.46, 0.68, ed) * smoothstep(6.0, 26.0, ly)
            ecol = np.clip(ecol * (1.0 - gold_cres * 0.78)[..., None] + np.array([255.0, 236.0, 118.0]) * (gold_cres * 0.95)[..., None], 0, 255)
        else:
            ecol = np.array([46.0, 7.0, 27.0]) * (1.0 - ig)[..., None] + np.array([228.0, 42.0, 130.0]) * ig[..., None]
            ecol = ecol * (0.54 + 0.46 * pupil)[..., None]
            cres = smoothstep(0.86, 0.71, ed) * smoothstep(0.54, 0.71, ed) * smoothstep(10.0, 28.0, ly)
            ecol = np.clip(ecol + np.array([255.0, 158.0, 220.0]) * (cres * 0.70)[..., None], 0, 255)
        canvas = Image.alpha_composite(canvas, layer_from_mask(e_m, ecol))

        arch_y = -45.0 * np.sqrt(np.maximum(0.0, 1.0 - np.clip(lx / 47.0, -1.0, 1.0) ** 2))
        lash = smoothstep(9.8, 5.6, np.abs(ly - arch_y)) * smoothstep(49.0, 41.0, np.abs(lx))
        wing = smoothstep(8.6, 4.6, seg_dist(lx, ly, 37.0, -12.0, 64.0, -27.0))
        ltick = smoothstep(6.0, 2.8, seg_dist(lx, ly, 40.0, 8.0, 54.0, 13.0))
        brow = smoothstep(7.8, 4.2, seg_dist(lx, ly, -34.0, -53.0, 39.0, -73.0))
        lash_rgb = [24, 12, 64] if radiant else [42, 6, 24]
        canvas = Image.alpha_composite(canvas, layer_from_mask(np.maximum(np.maximum(lash, wing), np.maximum(ltick, brow)), np.full((W, W, 3), lash_rgb)))

        st_m = draw_star_mask(tx, ty, ecx - 14.5, ecy - 14.5, 18.5 if radiant else 17.0)
        if radiant:
            # Golden halo around main star catchlight + secondary 4-point diamond star in lower-right!
            st_halo = draw_star_mask(tx, ty, ecx - 14.5, ecy - 14.5, 22.5) * e_m
            canvas = Image.alpha_composite(canvas, layer_from_mask(st_halo * 0.75, np.full((W, W, 3), [255, 236, 132])))
            dt_m = draw_star_mask(tx, ty, ecx + 15.0, ecy + 15.0, 12.0)
        else:
            dt_m = smoothstep(8.2, 5.2, np.hypot(tx - (ecx + 15.5), ty - (ecy + 15.5)))
        pt_m = smoothstep(4.6, 2.2, np.hypot(tx - (ecx + 16.5), ty - (ecy - 14.0)))
        canvas = Image.alpha_composite(canvas, layer_from_mask(np.maximum(st_m, np.maximum(dt_m, pt_m)), np.full((W, W, 3), [255, 255, 255])))

    # Cute 'ω' cat-pout mouth + tiny white tsundere fang!
    mx, my = tx, ty - 38.0
    lr = 28.0
    dl = np.abs(np.hypot(mx + lr, my + 8.0) - lr)
    dr = np.abs(np.hypot(mx - lr, my + 8.0) - lr)
    arc_d = np.where(mx < 0, dl, dr)
    d_om = np.where(my >= -8.0, arc_d, np.minimum(np.hypot(mx, my + 8.0), np.minimum(np.hypot(mx + 2 * lr, my + 8.0), np.hypot(mx - 2 * lr, my + 8.0))))
    m_line = smoothstep(7.4, 4.3, d_om)
    fang_y0 = 18.0
    fw = np.maximum(0.0, 8.8 * (1.0 - (my - fang_y0) / 18.5))
    fang_m = smoothstep(2.5, 0.5, np.abs(mx - 26.0) - fw) * smoothstep(fang_y0 - 2.0, fang_y0 + 1.0, my) * smoothstep(fang_y0 + 19.5, fang_y0 + 16.5, my)
    canvas = Image.alpha_composite(canvas, layer_from_mask(fang_m, np.full((W, W, 3), [255, 252, 254])))
    canvas = Image.alpha_composite(canvas, layer_from_mask(m_line, np.full((W, W, 3), [68, 18, 96] if radiant else [88, 10, 42])))

    # ---- 5. Sleek Hime-Cut Cheek Side-Locks + Swept Forehead Bangs + Fuller Heart-Loop Ahoge ----
    hair_m = np.zeros((W, W), dtype=np.float32)

    for side in (-1.0, 1.0):
        h_pts = [(side * 206.0, -168.0), (side * 246.0, -65.0), (side * 236.0, +46.0)]
        for s_i in range(24):
            tf = s_i / 23.0
            qx = (1 - tf) ** 2 * h_pts[0][0] + 2 * (1 - tf) * tf * h_pts[1][0] + (tf ** 2) * h_pts[2][0]
            qy = (1 - tf) ** 2 * h_pts[0][1] + 2 * (1 - tf) * tf * h_pts[1][1] + (tf ** 2) * h_pts[2][1]
            hrad = 24.0 * (1.0 - 0.16 * tf) * (1.0 - 0.35 * (max(0.0, (tf - 0.85) / 0.15) ** 2))
            dy_h = (ty - qy) * (1.45 if s_i == 23 else 1.0)
            hair_m = np.maximum(hair_m, smoothstep(hrad + 2.2, hrad - 1.5, np.hypot(tx - qx, dy_h)))

    crown_d = np.hypot(tx / 248.0, (ty + 176.0) / 100.0)
    crown_band = smoothstep(1.02, 0.97, crown_d) * smoothstep(-106.0, -136.0, ty + 0.0012 * tx * tx)
    hair_m = np.maximum(hair_m, crown_band)
    bang_locks = [
        [(-196, -206), (-232, -148), (-222, -88)],
        [(-108, -240), (-120, -170), (-102, -120)],
        [(-28, -248), (-42, -176), (-30, -122)],
        [(28, -252), (18, -178), (24, -120)],
        [(102, -242), (116, -172), (102, -122)],
        [(190, -208), (230, -150), (222, -88)],
    ]
    for pts in bang_locks:
        p0, p1, p2 = pts
        for s_i in range(18):
            tf = s_i / 17.0
            qx = (1 - tf) ** 2 * p0[0] + 2 * (1 - tf) * tf * p1[0] + tf ** 2 * p2[0]
            qy = (1 - tf) ** 2 * p0[1] + 2 * (1 - tf) * tf * p1[1] + tf ** 2 * p2[1]
            rad = 42.0 * (1.0 - 0.85 * (tf ** 1.35))
            hair_m = np.maximum(hair_m, smoothstep(rad + 2.5, rad - 1.5, np.hypot(tx - qx, ty - qy)))

    ah_ctrl = [(8.0, -245.0), (58.0, -328.0), (24.0, -406.0), (-52.0, -396.0), (-72.0, -338.0), (-24.0, -310.0)]
    ah_dense = []
    ah_ext = [ah_ctrl[0]] + ah_ctrl + [ah_ctrl[-1]]
    for seg_i in range(len(ah_ctrl) - 1):
        p0, p1, p2, p3 = ah_ext[seg_i], ah_ext[seg_i + 1], ah_ext[seg_i + 2], ah_ext[seg_i + 3]
        for sub in range(10):
            u_s = sub / 10.0
            u2, u3 = u_s * u_s, u_s * u_s * u_s
            qx = 0.5 * ((2 * p1[0]) + (-p0[0] + p2[0]) * u_s + (2 * p0[0] - 5 * p1[0] + 4 * p2[0] - p3[0]) * u2 + (-p0[0] + 3 * p1[0] - 3 * p2[0] + p3[0]) * u3)
            qy = 0.5 * ((2 * p1[1]) + (-p0[1] + p2[1]) * u_s + (2 * p0[1] - 5 * p1[1] + 4 * p2[1] - p3[1]) * u2 + (-p0[1] + 3 * p1[1] - 3 * p2[1] + p3[1]) * u3)
            ah_dense.append((qx, qy))
    ah_dense.append(ah_ctrl[-1])
    for s_i in range(len(ah_dense) - 1):
        tf = s_i / max(1, len(ah_dense) - 2)
        rad = 26.0 * (1.0 - 0.82 * (tf ** 1.25))
        d_ah = seg_dist(tx, ty, ah_dense[s_i][0], ah_dense[s_i][1], ah_dense[s_i + 1][0], ah_dense[s_i + 1][1])
        hair_m = np.maximum(hair_m, smoothstep(rad + 2.0, rad - 1.5, d_ah))

    hy_t = np.clip((ty + 390.0) / 450.0, 0.0, 1.0)
    halo_bang = np.exp(-(((ty + 188.0 + 10.0 * np.sin(tx / 22.0)) / 16.0) ** 2)) * smoothstep(235.0, 160.0, np.abs(tx))
    halo_hime = np.exp(-(((ty + 35.0) / 18.0) ** 2)) * smoothstep(205.0, 228.0, np.abs(tx))
    halo = np.maximum(halo_bang, halo_hime * 0.75)
    if radiant:
        # Pearlescent champagne-platinum -> pastel lavender-iris bangs & hime locks + rainbow prismatic angel-ring!
        h_col = np.array([255.0, 249.0, 232.0]) * (1.0 - hy_t)[..., None] + np.array([196.0, 164.0, 255.0]) * hy_t[..., None]
        rb_bang = rainbow_pastel(tx / 46.0 + 0.5)
        h_col = h_col * (1.0 - 0.22 * smoothstep(-260.0, 40.0, ty))[..., None] + rb_bang * (0.22 * smoothstep(-260.0, 40.0, ty))[..., None]
        halo_rgb = rb_bang * 0.45 + np.array([255.0, 254.0, 246.0]) * 0.55
        h_col = np.clip(h_col + halo_rgb * (halo * 0.68)[..., None], 0, 255)
        bang_shad_rgb = [148, 92, 168]
        h_rim_rgb = np.array([62.0, 32.0, 134.0])
    else:
        h_col = np.array([255.0, 158.0, 200.0]) * (1.0 - hy_t)[..., None] + np.array([218.0, 50.0, 118.0]) * hy_t[..., None]
        h_col = np.clip(h_col + np.array([255.0, 228.0, 242.0]) * (halo * 0.56)[..., None], 0, 255)
        bang_shad_rgb = [135, 18, 66]
        h_rim_rgb = np.array([106.0, 12.0, 50.0])
    bang_shad = np.roll(hair_m, 14, axis=0) * body_m * (1.0 - hair_m) * 0.26
    canvas = Image.alpha_composite(canvas, layer_from_mask(bang_shad, np.full((W, W, 3), bang_shad_rgb)))
    h_erode = np.array(Image.fromarray((hair_m * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(9)), dtype=np.float32) / 255.0
    h_rim = np.clip(hair_m - h_erode, 0.0, 1.0)
    h_col = h_col * (1.0 - 0.58 * h_rim)[..., None] + h_rim_rgb * (0.58 * h_rim)[..., None]
    canvas = Image.alpha_composite(canvas, layer_from_mask(hair_m, h_col))

    # ---- 6. Pleated Silk Twin-Tail Butterfly Bows & Double Golden Heart+Star Hairpins ----
    for side in (-1.0, 1.0):
        rcx, rcy = side * 248.0, -184.0
        for t_dx, t_dy, t_rot in [(-24.0 * side, 56.0, 0.24 * side), (30.0 * side, 62.0, -0.32 * side)]:
            cb, sb = math.cos(t_rot), math.sin(t_rot)
            lx = (tx - (rcx + t_dx)) * cb - (ty - (rcy + t_dy)) * sb
            ly = (tx - (rcx + t_dx)) * sb + (ty - (rcy + t_dy)) * cb
            flare = 0.55 + 0.55 * np.clip((ly + 52.0) / 104.0, 0.0, 1.0)
            notch = smoothstep(-6.0, 6.0, (44.0 - np.abs(lx) * 1.15) - ly)
            tm = smoothstep(23.0 * flare, 19.0 * flare, np.abs(lx)) * smoothstep(54.0, 48.0, np.abs(ly)) * notch
            hem = smoothstep(9.0, 4.0, np.abs((36.0 - np.abs(lx) * 1.1) - ly)) * tm
            canvas = Image.alpha_composite(canvas, shade_ribbon_part(tm, rib_tail_rgb, rcx + t_dx, rcy + t_dy, 22.0, 38.0, hem))

        for w_sign, wx, wy, wrot in [(-1.0, -side * 54.0, -22.0, side * 0.32), (+1.0, +side * 56.0, +6.0, -side * 0.24)]:
            cb, sb = math.cos(wrot), math.sin(wrot)
            lx = (tx - (rcx + wx)) * cb - (ty - (rcy + wy)) * sb
            ly = (tx - (rcx + wx)) * sb + (ty - (rcy + wy)) * cb
            dir_out = lx * (-side * w_sign)
            taper_y = 0.42 + 0.68 * np.clip((dir_out + 62.0) / 124.0, 0.0, 1.0)
            wd = np.hypot(lx / 62.0, ly / (42.0 * taper_y))
            wm = smoothstep(1.03, 0.95, wd)
            ang_p = ly / np.maximum(16.0, 38.0 * taper_y)
            pleat_f = (-0.75 * np.exp(-(((ang_p - 0.18) / 0.14) ** 2)) + 0.45 * np.exp(-(((ang_p + 0.22) / 0.18) ** 2))) * smoothstep(-40.0, 20.0, dir_out)
            tip_trim = smoothstep(0.84, 0.77, wd) * smoothstep(0.65, 0.72, wd) * smoothstep(5.0, 24.0, dir_out) * wm
            canvas = Image.alpha_composite(canvas, shade_ribbon_part(wm, rib_wing_rgb, rcx + wx, rcy + wy - 10.0, 40.0, 22.0, tip_trim, pleat_f))

        kd = np.hypot((tx - rcx) / 26.0, (ty - rcy) / 25.0)
        km = smoothstep(1.04, 0.92, kd)
        canvas = Image.alpha_composite(canvas, shade_ribbon_part(km, rib_knot_rgb, rcx - 5.0, rcy - 6.0, 16.0, 16.0))

    # Double Golden Heart + Star Hairpins on right bang with metallic gold sheen & crisp bronze outline!
    pcx, pcy = 104.0, -160.0
    hx = (tx - pcx) / 22.0
    hy = -(ty - pcy) / 22.0 + 0.25
    h_eq = (hx * hx + hy * hy - 0.65) ** 3 - (hx * hx) * (np.maximum(0.0, hy + 0.35) ** 3) * 1.8
    heart_pin_m = smoothstep(0.08, -0.04, h_eq) * smoothstep(1.4, 1.0, np.hypot(hx, hy))

    scx, scy = 144.0, -148.0
    sang = np.arctan2(ty - scy, tx - scx) - 0.25
    srad = 15.0 * (0.68 + 0.32 * np.cos(5.0 * sang))
    star_pin_m = smoothstep(srad + 1.8, srad - 1.5, np.hypot(tx - scx, ty - scy))

    pins_m = np.clip(np.maximum(heart_pin_m, star_pin_m), 0.0, 1.0)
    pin_er = np.array(Image.fromarray((pins_m * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(5)), dtype=np.float32) / 255.0
    pin_rim = np.clip(pins_m - pin_er, 0.0, 1.0)
    pin_grad = np.clip((ty - (pcy - 18.0)) / 38.0, 0.0, 1.0)
    pin_hi = np.array([255.0, 250.0, 176.0]) if radiant else np.array([255.0, 240.0, 132.0])
    pin_lo = np.array([246.0, 182.0, 32.0]) if radiant else np.array([238.0, 162.0, 24.0])
    pcol = pin_hi * (1.0 - pin_grad)[..., None] + pin_lo * pin_grad[..., None]
    pcol = pcol * (1.0 - 0.68 * pin_rim)[..., None] + np.array([108.0, 48.0, 6.0]) * (0.68 * pin_rim)[..., None]
    canvas = Image.alpha_composite(canvas, layer_from_mask(pins_m, pcol))

    # Crisp SR2 sticker outline hugging her exact character silhouette!
    outline_col = (255, 252, 244, 248) if radiant else (255, 246, 250, 245)
    canvas = add_white_sticker_outline(canvas, radius_px=8 if not pedia_mode else 10, color=outline_col)

    # Subtle prismatic halo composited BEHIND the crisp sticker-outlined character so sticker outline never bloats!
    if radiant and pedia_mode:
        sil_a = np.array(canvas.split()[3], dtype=np.float32) / 255.0
        halo_a = np.array(
            Image.fromarray((sil_a * 255.0).astype(np.uint8)).filter(ImageFilter.MaxFilter(25)).filter(ImageFilter.GaussianBlur(14.0)),
            dtype=np.float32,
        ) / 255.0
        aura_ang = np.arctan2(ty + 10.0, tx)
        aura_rgb = rainbow_pastel(aura_ang * 2.0 + 0.6)
        canvas = Image.alpha_composite(layer_from_mask(halo_a * 0.24, aura_rgb), canvas)

    if radiant:
        # 4-Point Prismatic Radiant Sparkles (Champagne-Gold, Astral-Cyan, Prismatic-Magenta halos + pure white diamond cores!)
        spark_specs = [
            (-336.0, -218.0, 34.0, [255, 224, 72]),
            (+344.0, -198.0, 30.0, [44, 236, 255]),
            (-392.0, +132.0, 26.0, [255, 94, 218]),
            (+374.0, +168.0, 28.0, [255, 228, 84]),
        ]
        if pedia_mode:
            spark_specs.extend([
                (-112.0, -345.0, 25.0, [56, 238, 255]),
                (+118.0, -332.0, 22.0, [255, 112, 224]),
            ])
        for sx_p, sy_p, s_r, halo_c in spark_specs:
            s_halo = draw_star_mask(tx, ty, sx_p, sy_p, s_r * 1.38)
            s_core = draw_star_mask(tx, ty, sx_p, sy_p, s_r * 0.92)
            canvas = Image.alpha_composite(canvas, layer_from_mask(s_halo * 0.92, np.full((W, W, 3), halo_c)))
            canvas = Image.alpha_composite(canvas, layer_from_mask(s_core, np.full((W, W, 3), [255, 255, 255])))
    elif pedia_mode:
        sp_gold = np.maximum(
            draw_star_mask(tx, ty, -328.0, -215.0, 26.0),
            np.maximum(draw_star_mask(tx, ty, +338.0, -195.0, 22.0), draw_star_mask(tx, ty, +365.0, +165.0, 20.0)),
        )
        sp_er = np.array(Image.fromarray((sp_gold * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(5)), dtype=np.float32) / 255.0
        canvas = Image.alpha_composite(canvas, layer_from_mask(sp_er * 0.85, np.full((W, W, 3), [255, 118, 174])))
        canvas = Image.alpha_composite(canvas, layer_from_mask(sp_gold, np.full((W, W, 3), [255, 250, 240])))

    out = canvas.resize((out_size, out_size), Image.Resampling.LANCZOS)
    if pedia_mode:
        # Crop transparent padding around visible alpha (>12) first, then center inside >=22px safe margin
        bbox = out.split()[3].point(lambda a: 255 if a > 12 else 0).getbbox()
        cropped = out.crop(bbox) if bbox else out
        cw, ch = cropped.size
        max_dim = max(16, int(round(out_size * 0.88)))
        scale_k = min(max_dim / float(cw), max_dim / float(ch))
        nw, nh = max(1, int(round(cw * scale_k))), max(1, int(round(ch * scale_k)))
        framed = Image.new("RGBA", (out_size, out_size), (0, 0, 0, 0))
        framed.paste(cropped.resize((nw, nh), Image.Resampling.LANCZOS), ((out_size - nw) // 2, (out_size - nh) // 2))
        out = framed
    out.save(os.path.join(ASSETS_DIR, out_name))
    print("Saved", out_name, out.size)


def build_radiant_portrait(out_size, out_name, pedia_mode=False):
    """Build SR2 1.3.0 Celestial Radiant Tsundere Slime UI icon (256x256) or Slimepedia portrait (512x512)."""
    build_slime_portrait(out_size, out_name, pedia_mode=pedia_mode, radiant=True)


def build_plort_icon():
    """Supersampled 1024x1024 stylized SR2 Faceted Heart-Crystal Plort icon -> 256x256 PNG."""
    W = 1024
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    cx, cy = 512, 515
    ang = math.radians(-14.0)
    ca, sa = math.cos(ang), math.sin(ang)

    def pt(x, y):
        return (cx + x * ca - y * sa, cy + x * sa + y * ca)

    # Outer faceted heart crystal polygon vertices
    cleft = pt(0, -195)
    l_top1, l_top2, l_side, l_low = pt(-145, -315), pt(-295, -245), pt(-320, -65), pt(-185, +145)
    r_top1, r_top2, r_side, r_low = pt(+145, -315), pt(+295, -245), pt(+320, -65), pt(+185, +145)
    tip = pt(0, +355)

    # Inner crystal facet vertices
    ic = pt(0, -15)
    il_up, ir_up = pt(-155, -155), pt(+155, -155)
    il_mid, ir_mid = pt(-165, +15), pt(+165, +15)
    i_low = pt(0, +165)

    facets = [
        # Upper left crystal facets (bright sakura specular)
        ([cleft, l_top1, il_up], (255, 198, 224, 255)),
        ([l_top1, l_top2, il_up], (255, 168, 206, 255)),
        ([l_top2, l_side, il_mid, il_up], (250, 122, 174, 255)),
        ([cleft, il_up, ic], (255, 218, 236, 255)),
        # Center table facets (luminous strawberry crystal)
        ([il_up, il_mid, i_low, ic], (246, 94, 154, 255)),
        ([ic, i_low, ir_mid, ir_up], (232, 68, 134, 255)),
        # Upper right crystal facets (rich rose-magenta)
        ([cleft, ic, ir_up], (252, 144, 188, 255)),
        ([cleft, ir_up, r_top1], (244, 112, 166, 255)),
        ([r_top1, ir_up, r_top2], (222, 58, 124, 255)),
        ([r_top2, ir_up, ir_mid, r_side], (198, 38, 102, 255)),
        # Lower V-point facets (deep ruby-berry crystal)
        ([l_side, l_low, i_low, il_mid], (218, 52, 118, 255)),
        ([l_low, tip, i_low], (194, 34, 96, 255)),
        ([r_side, ir_mid, i_low, r_low], (172, 24, 82, 255)),
        ([r_low, i_low, tip], (146, 16, 68, 255)),
    ]
    for poly, col in facets:
        d.polygon(poly, fill=col)

    # Soft luminous facet edge lines
    for a, b in [
        (cleft, ic), (ic, i_low), (i_low, tip), (il_up, il_mid), (il_mid, i_low),
        (ir_up, ir_mid), (ir_mid, i_low), (cleft, il_up), (cleft, ir_up),
    ]:
        d.line([a, b], fill=(255, 230, 242, 175), width=7)

    # Sculpted Crimson Velvet Ribbon Sash + Pearl Trim + Cute Center Bow across waist!
    sash_poly = [pt(-268, +12), pt(+268, +12), pt(+244, +72), pt(-244, +72)]
    d.polygon(sash_poly, fill=(192, 16, 52, 255))
    d.line([pt(-265, +20), pt(+265, +20)], fill=(255, 244, 248, 235), width=8)
    d.line([pt(-247, +64), pt(+247, +64)], fill=(255, 244, 248, 235), width=8)

    # Cute butterfly bow on front of plort sash + tiny gold heart pin in center!
    d.polygon([pt(0, +42), pt(-105, -12), pt(-112, +78)], fill=(214, 22, 62, 255), outline=(255, 242, 248, 240), width=7)
    d.polygon([pt(0, +42), pt(+105, -12), pt(+112, +78)], fill=(186, 14, 50, 255), outline=(255, 242, 248, 240), width=7)
    bx, by = pt(0, +42)
    d.ellipse([bx - 28, by - 26, bx + 28, by + 26], fill=(255, 212, 64, 255), outline=(145, 78, 10, 255), width=6)

    # Crisp 4-point diamond star glints (like vanilla SR2 plort icons!)
    px = np.arange(W, dtype=np.float32)[None, :]
    py = np.arange(W, dtype=np.float32)[:, None]
    glints = np.maximum(
        draw_star_mask(px, py, *pt(-165, -215), 76.0),
        draw_star_mask(px, py, *pt(+145, +168), 44.0),
    )
    g_rgba = np.zeros((W, W, 4), dtype=np.uint8)
    g_rgba[..., :3] = 255
    g_rgba[..., 3] = np.clip(glints * 255.0, 0, 255).astype(np.uint8)
    img = Image.alpha_composite(img, Image.fromarray(g_rgba, "RGBA"))

    img = add_white_sticker_outline(img, radius_px=10)
    out = img.resize((256, 256), Image.Resampling.LANCZOS)
    out.save(os.path.join(ASSETS_DIR, "iconPlortTsundere.png"))
    print("Saved iconPlortTsundere.png", out.size)


def build_contact_sheet():
    """Render diagnostic preview contact sheet %TEMP%\\tsundere_v2_faces_sheet.png showing:
    1) All 8 _FaceAtlas textures simulated with SR2's Eyes Default + Mouth Default shader math on pink slime skin (4x2 grid)
       plus raw RGBA channel encoding preview strip underneath each face!
    2) Upgraded pediaSlimeTsundere (512x512), iconSlimeTsundere (256x256), iconPlortTsundere (256x256) over checkerboard!
    3) Body mask, Hair mask + normal, Ribbon mask + normal!"""
    sheet = Image.new("RGB", (1920, 1280), (26, 24, 33))
    draw = ImageDraw.Draw(sheet)

    eye_red = np.array([0.16, 0.02, 0.09])
    eye_green = np.array([0.88, 0.15, 0.50])
    eye_blue = np.array([1.00, 0.98, 1.00])
    mouth_top = np.array([0.28, 0.02, 0.14])
    mouth_mid = np.array([0.58, 0.06, 0.25])
    mouth_bot = np.array([0.88, 0.26, 0.46])
    skin_bg = np.array([0.98, 0.56, 0.74])

    face_names = [
        ("face_tsundere_happy.png", "1. HAPPY (Proud cat-pout)"),
        ("face_tsundere_angry.png", "2. ANGRY (Fierce Fang)"),
        ("face_tsundere_blush.png", "3. BLUSH (Flustered wavy)"),
        ("face_tsundere_blink.png", "4. BLINK (Sassy Arch)"),
        ("face_tsundere_elated.png", "5. ELATED (Starry :3)"),
        ("face_tsundere_shock.png", "6. SHOCK (O_O Pinpoint)"),
        ("face_tsundere_smug.png", "7. SMUG (Half-lid Fang Smirk)"),
        ("face_tsundere_cry.png", "8. CRY (T_T Teardrop Pout)"),
    ]

    for i, (fn, label) in enumerate(face_names):
        col_i = i % 4
        row_i = i // 4
        x0 = 24 + col_i * 472
        y0 = 20 + row_i * 356

        fa = np.array(Image.open(os.path.join(ASSETS_DIR, fn)), dtype=np.float32) / 255.0
        r, g, b, a = fa[..., 0], fa[..., 1], fa[..., 2], fa[..., 3]
        S = fa.shape[0]
        yy_n = np.linspace(0.0, 1.0, S, dtype=np.float32)[:, None]

        # Simulate SR2 Eyes Default & Mouth Default vertical gradient + smoothstep cutout
        eye_a = smoothstep(0.45, 0.55, r)
        ecol = eye_red[None, None, :] * (1.0 - g[..., None]) + eye_green[None, None, :] * g[..., None]
        ecol = ecol * (1.0 - b[..., None]) + eye_blue[None, None, :] * b[..., None]

        m_t = np.clip((yy_n - 0.46) / 0.14, 0.0, 1.0)
        mcol = np.where(
            (m_t < 0.5)[..., None],
            mouth_top[None, None, :] * (1.0 - m_t[..., None] * 2.0) + mouth_mid[None, None, :] * (m_t[..., None] * 2.0),
            mouth_mid[None, None, :] * (1.0 - (m_t[..., None] - 0.5) * 2.0) + mouth_bot[None, None, :] * ((m_t[..., None] - 0.5) * 2.0),
        )
        mouth_a = smoothstep(0.40, 0.50, 1.0 - a)
        comp = skin_bg[None, None, :] * (1.0 - mouth_a[..., None]) + mcol * mouth_a[..., None]
        comp = comp * (1.0 - eye_a[..., None]) + ecol * eye_a[..., None]

        crop = comp[int(0.29 * S) : int(0.68 * S), int(0.14 * S) : int(0.86 * S)]
        im_c = Image.fromarray((np.clip(crop, 0, 1) * 255).astype(np.uint8), "RGB").resize((448, 236), Image.Resampling.BILINEAR)
        sheet.paste(im_c, (x0, y0 + 22))

        # Mini raw channel strip (RGB + inverted Alpha white mouth) on right-bottom below simulated face
        raw_vis = np.stack([
            np.clip(r + (1.0 - a), 0.0, 1.0),
            np.clip(g + (1.0 - a), 0.0, 1.0),
            np.clip(b + (1.0 - a), 0.0, 1.0),
        ], axis=-1)
        raw_crop = raw_vis[int(0.29 * S) : int(0.68 * S), int(0.14 * S) : int(0.86 * S)]
        im_raw = Image.fromarray((raw_crop * 255).astype(np.uint8), "RGB").resize((448, 76), Image.Resampling.BILINEAR)
        sheet.paste(im_raw, (x0, y0 + 264))
        draw.text((x0 + 4, y0 + 2), label, fill=(255, 224, 240))

    # Bottom Row: Pedia portrait (512->480), Slime Icon (256), Plort Icon (256), and 5 Masks/Normals (176x176)
    def paste_alpha(path, size, pos, light_bg=False):
        im = Image.open(path).convert("RGBA").resize((size, size), Image.Resampling.LANCZOS)
        yy, xx = np.mgrid[0:size, 0:size]
        chk = (((xx // 16) + (yy // 16)) % 2 == 0)
        if light_bg:
            bg = np.where(chk[..., None], np.array([228, 222, 234], dtype=np.uint8), np.array([204, 196, 212], dtype=np.uint8))
        else:
            bg = np.where(chk[..., None], np.array([56, 52, 66], dtype=np.uint8), np.array([42, 38, 50], dtype=np.uint8))
        bg_im = Image.fromarray(bg, "RGB").convert("RGBA")
        comp = Image.alpha_composite(bg_im, im).convert("RGB")
        sheet.paste(comp, pos)

    y_bot = 748
    draw.text((24, y_bot - 18), "pediaSlimeTsundere.png (512x512)", fill=(255, 224, 240))
    paste_alpha(os.path.join(ASSETS_DIR, "pediaSlimeTsundere.png"), 504, (24, y_bot))

    draw.text((552, y_bot - 18), "iconSlimeTsundere (256, dark & light)", fill=(255, 224, 240))
    paste_alpha(os.path.join(ASSETS_DIR, "iconSlimeTsundere.png"), 244, (552, y_bot), light_bg=False)
    paste_alpha(os.path.join(ASSETS_DIR, "iconSlimeTsundere.png"), 244, (808, y_bot), light_bg=True)

    draw.text((1076, y_bot - 18), "iconPlort (256) & Radiant Icon/Pedia", fill=(255, 224, 240))
    paste_alpha(os.path.join(ASSETS_DIR, "iconPlortTsundere.png"), 244, (1076, y_bot), light_bg=False)
    paste_alpha(os.path.join(ASSETS_DIR, "iconSlimeTsundereRadiant.png"), 244, (1340, y_bot), light_bg=False)
    paste_alpha(os.path.join(ASSETS_DIR, "pediaSlimeTsundereRadiant.png"), 244, (1604, y_bot), light_bg=True)

    tex_files = [
        ("tex_tsundere_body_mask.png", "body_mask"),
        ("tex_tsundere_hair_mask.png", "hair_mask"),
        ("nrm_tsundere_hair.png", "nrm_hair"),
        ("tex_tsundere_ribbon_mask.png", "ribbon_mask"),
        ("nrm_tsundere_ribbon.png", "nrm_ribbon"),
    ]
    for i, (fn, short_lbl) in enumerate(tex_files):
        tx0 = 552 + i * 268
        ty0 = y_bot + 272
        draw.text((tx0, ty0 - 18), short_lbl, fill=(210, 200, 220))
        im = Image.open(os.path.join(ASSETS_DIR, fn)).convert("RGB").resize((232, 232), Image.Resampling.BILINEAR)
        sheet.paste(im, (tx0, ty0))

    out_sheet = os.path.join(TEMP_DIR, "tsundere_v2_faces_sheet.png")
    sheet.save(out_sheet)
    print("Saved contact sheet:", out_sheet)


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    build_body_mask()
    build_hair_textures()
    build_ribbon_textures()
    for fn, ex in [
        ("face_tsundere_happy.png", "happy"),
        ("face_tsundere_angry.png", "angry"),
        ("face_tsundere_blush.png", "blush"),
        ("face_tsundere_blink.png", "blink"),
        ("face_tsundere_elated.png", "elated"),
        ("face_tsundere_shock.png", "shock"),
        ("face_tsundere_smug.png", "smug"),
        ("face_tsundere_cry.png", "cry"),
    ]:
        build_face_atlas(fn, ex)
    build_slime_portrait(256, "iconSlimeTsundere.png", pedia_mode=False)
    build_slime_portrait(512, "pediaSlimeTsundere.png", pedia_mode=True)
    build_radiant_portrait(256, "iconSlimeTsundereRadiant.png", pedia_mode=False)
    build_radiant_portrait(512, "pediaSlimeTsundereRadiant.png", pedia_mode=True)
    build_plort_icon()
    build_contact_sheet()


if __name__ == "__main__":
    main()
