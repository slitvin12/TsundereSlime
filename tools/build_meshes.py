import bpy
import bmesh
import math
import os
import struct
import numpy as np
from mathutils import Vector, Matrix, Euler

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
REF_CSM = r"D:\SR2ModDev\ClassicSlimes\src\Assets\slime_default.csm"
TEMP_DIR = os.environ.get("TEMP", r"C:\Windows\Temp")
PREVIEW_PATH = os.path.join(TEMP_DIR, "tsundere_v2_mesh_preview.png")


def read_csm_full(csm_path):
    with open(csm_path, "rb") as f:
        b = f.read()
    nv, ni, fl = struct.unpack_from("<iii", b, 4)
    p = 16
    verts = np.frombuffer(b, "<f4", nv * 3, p).reshape(-1, 3).copy()
    p += nv * 12
    if fl & 1:
        p += nv * 12
    if fl & 2:
        p += nv * 8
    bidx = None
    bw = None
    if fl & 4:
        raw = np.frombuffer(b, "<i4", nv * 8, p).reshape(-1, 8)
        bidx = raw[:, :4].copy()
        bw = raw[:, 4:].view("<f4").copy()
        p += nv * 32
    tris = list(struct.unpack_from(f"<{ni}i", b, p))
    p += ni * 4
    nb = struct.unpack_from("<i", b, p)[0]
    p += 4
    bps = []
    for _ in range(nb):
        mat = struct.unpack_from("<16f", b, p)
        p += 64
        bps.append(list(mat))
    return verts, tris, bidx, bw, bps


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def unity_to_blender(v):
    # Unity: (X_right, Y_up, Z_front) -> Blender Z-up: (X, -Z, Y)
    return Vector((v[0], -v[2], v[1]))


def blender_to_unity_vec(v):
    # Blender Z-up: (bx, by, bz) -> Unity Y-up: (bx, bz, -by)
    return (float(v[0]), float(v[2]), float(-v[1]))


def skin_match_weights(pos_b, ref_verts_u, ref_bidx, ref_bw, k=6):
    """Interpolate exact SR2 skin bone weights from nearest vertices of slime_default.csm so attached parts never clip or separate during jiggle!"""
    pu = np.array(blender_to_unity_vec(pos_b), dtype=np.float32)
    diff = ref_verts_u - pu[None, :]
    d2 = np.sum(diff * diff, axis=1)
    nearest = np.argpartition(d2, k)[:k]
    inv_w = 1.0 / (d2[nearest] + 0.025 * 0.025)
    acc = [0.0] * 6
    for idx, iw in zip(nearest, inv_w):
        for slot in range(4):
            b = int(ref_bidx[idx, slot])
            w = float(ref_bw[idx, slot])
            if 0 <= b < 6 and w > 0.0:
                acc[b] += w * float(iw)
    tot = sum(acc)
    if tot <= 1e-6:
        return [(5, 1.0)]
    pairs = [(b, acc[b] / tot) for b in range(6) if acc[b] > 1e-4]
    pairs.sort(key=lambda x: -x[1])
    return pairs[:4]


def eval_catmull_rom(pts, n_samples):
    p = [pts[0]] + list(pts) + [pts[-1]]
    out = []
    tangents = []
    segs = len(pts) - 1
    for s in range(n_samples):
        u_total = (s / max(1, n_samples - 1)) * segs
        idx = min(segs - 1, int(u_total))
        t = u_total - idx
        p0, p1, p2, p3 = p[idx], p[idx + 1], p[idx + 2], p[idx + 3]
        t2, t3 = t * t, t * t * t
        pos = 0.5 * (
            (2.0 * p1)
            + (-p0 + p2) * t
            + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2
            + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3
        )
        tan = 0.5 * (
            (-p0 + p2)
            + 2.0 * (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t
            + 3.0 * (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t2
        )
        if tan.length < 1e-6:
            tan = p2 - p1
        out.append(pos)
        tangents.append(tan.normalized())
    return out, tangents


def create_tube_along_frames(
    bm,
    centers,
    tangents,
    normals_ref,
    radii,
    profiles,
    uv_v_vals,
    cap_start=True,
    cap_end=True,
    uv_u_range=(0.0, 1.0),
    twist_angles=None,
    bone_fn=None,
    uv_layer=None,
    bone_data=None,
):
    n_rings = len(centers)
    n_seg = len(profiles[0])
    rings = []

    prev_n = normals_ref
    for i in range(n_rings):
        c = centers[i]
        t = tangents[i].normalized()
        n = prev_n - t * prev_n.dot(t)
        if n.length < 1e-5:
            alt = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = alt - t * alt.dot(t)
        n.normalize()
        b = t.cross(n).normalized()
        prev_n = n

        tw = twist_angles[i] if twist_angles is not None else 0.0
        ct, st = math.cos(tw), math.sin(tw)
        n_rot = n * ct + b * st
        b_rot = -n * st + b * ct

        rx, ry = radii[i]
        prof = profiles[i]
        ring_verts = []
        v_coord = uv_v_vals[i]
        for j in range(n_seg):
            px, py = prof[j]
            pos = c + n_rot * (px * rx) + b_rot * (py * ry)
            vert = bm.verts.new(pos)
            u_coord = uv_u_range[0] + (uv_u_range[1] - uv_u_range[0]) * (j / float(n_seg))
            if bone_data is not None and bone_fn is not None:
                bone_data[vert] = bone_fn(i, pos, v_coord)
            ring_verts.append((vert, u_coord, v_coord))

        v0, _, _ = ring_verts[0]
        seam_pos = v0.co.copy()
        vert_seam = bm.verts.new(seam_pos)
        if bone_data is not None and bone_fn is not None:
            bone_data[vert_seam] = bone_fn(i, seam_pos, v_coord)
        ring_verts.append((vert_seam, uv_u_range[1], v_coord))
        rings.append(ring_verts)

    for i in range(n_rings - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        for j in range(n_seg):
            v00, u00, w00 = r0[j]
            v01, u01, w01 = r0[j + 1]
            v10, u10, w10 = r1[j]
            v11, u11, w11 = r1[j + 1]
            f = bm.faces.new((v00, v01, v11, v10))
            f.smooth = True
            if uv_layer is not None:
                for loop, uv in zip(f.loops, [(u00, w00), (u01, w01), (u11, w11), (u10, w10)]):
                    loop[uv_layer].uv = uv

    if cap_start:
        r0 = rings[0]
        c0 = bm.verts.new(centers[0])
        if bone_data is not None and bone_fn is not None:
            bone_data[c0] = bone_fn(0, centers[0], uv_v_vals[0])
        for j in range(n_seg):
            v00, u00, w00 = r0[j]
            v01, u01, w01 = r0[j + 1]
            f = bm.faces.new((v01, v00, c0))
            f.smooth = True
            if uv_layer is not None:
                for loop, uv in zip(f.loops, [(u01, w01), (u00, w00), (0.5 * (u00 + u01), w00)]):
                    loop[uv_layer].uv = uv

    if cap_end:
        rl = rings[-1]
        cl = bm.verts.new(centers[-1])
        if bone_data is not None and bone_fn is not None:
            bone_data[cl] = bone_fn(n_rings - 1, centers[-1], uv_v_vals[-1])
        for j in range(n_seg):
            v00, u00, w00 = rl[j]
            v01, u01, w01 = rl[j + 1]
            f = bm.faces.new((v00, v01, cl))
            f.smooth = True
            if uv_layer is not None:
                for loop, uv in zip(f.loops, [(u00, w00), (u01, w01), (0.5 * (u00 + u01), w00)]):
                    loop[uv_layer].uv = uv


def drill_curl_profile_v2(n_seg=32, lobes=4, depth=0.16, asym=0.08):
    """v2.0 deeper sculpted spiral drill-curl profile with crisp overlapping ribbon crests & soft valleys."""
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        # Sharper valleys & plush rounded crests (sawtooth-softened cosine)
        c1 = math.cos(lobes * a)
        s1 = math.sin(lobes * a)
        groove = c1 - 0.28 * math.cos(2.0 * lobes * a) + 0.25 * s1
        r = 1.0 + depth * groove + asym * math.cos(a)
        pts.append((r * math.cos(a), r * math.sin(a)))
    return pts


def hair_blade_profile(n_seg=18, flat=0.46, ridge=0.14):
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        x = math.cos(a)
        y_base = math.sin(a) * flat
        if math.sin(a) > 0:
            y_base += ridge * (math.cos(a * 0.5) ** 2) * math.sin(a)
        pts.append((x, y_base))
    return pts


def hime_flat_profile(n_seg=20, flat=0.34):
    """Sleek rectangular-rounded anime hime-cut cheek lock cross section."""
    pts = []
    for j in range(n_seg):
        a = 2.0 * math.pi * j / n_seg
        ca, sa = math.cos(a), math.sin(a)
        # Superellipse exponent ~0.72 -> flat silky ribbon face with rounded edges!
        sx = math.copysign(abs(ca) ** 0.72, ca)
        sy = math.copysign(abs(sa) ** 0.85, sa) * flat
        pts.append((sx, sy))
    return pts


def local_slime_radius(dir_u, ref_verts_u):
    """For any unit ray dir_u from (0, 0.5, 0), take the 6 directionally nearest vertices
    of slime_default.csm and return their interpolated/max radius floored at 0.4955."""
    d = np.array([float(dir_u[0]), float(dir_u[1]), float(dir_u[2])], dtype=np.float64)
    dn = float(np.linalg.norm(d))
    if dn < 1e-8:
        d = np.array([0.0, 1.0, 0.0], dtype=np.float64)
    else:
        d /= dn
    rel = ref_verts_u.astype(np.float64) - np.array([[0.0, 0.5, 0.0]], dtype=np.float64)
    r_all = np.linalg.norm(rel, axis=1)
    u_all = rel / np.maximum(1e-8, r_all[:, None])
    d2 = np.sum((u_all - d[None, :]) ** 2, axis=1)
    idx6 = np.argpartition(d2, 6)[:6]
    w = 1.0 / (d2[idx6] + 1e-3)
    r_interp = float(np.sum(w * r_all[idx6]) / np.sum(w))
    r_max6 = float(np.max(r_all[idx6]))
    return max(0.4955, r_interp, r_max6)


def on_sphere_u(x, y, extra_r=0.022):
    R = 0.496 + extra_r
    dy = y - 0.5
    rem = max(0.001, R * R - x * x - dy * dy)
    return Vector((x, y, math.sqrt(rem)))


def build_twintails(ref_verts_u, ref_bidx, ref_bw):
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    bone_data = {}
    crown_tf_map = {}
    bang_verts_set = set()
    hime_verts_set = set()

    # 1. v3.0 Lifted multi-bone contoured crown hair-part cap (n_lat=16, n_lon=42, theta=tf*0.82)
    #    Keeps all visible crown hair (tf <= 0.86) well outside r_local and tucks rim tf > 0.90 under skin,
    #    skinned via skin_match_weights (bones 0..5) so dome pulsation moves hair & body in lockstep!
    center_u = Vector((0.0, 0.5, 0.0))
    n_lat, n_lon = 16, 42
    cap_rings = []
    for i in range(n_lat):
        tf = i / (n_lat - 1)
        theta = tf * 0.82
        swell = (
            0.036 * (math.cos(tf * math.pi * 0.5) ** 1.15)
            + 0.014 * (1.0 - (tf ** 3.6))
            - 0.019 * (max(0.0, (tf - 0.88) / 0.12) ** 2)
        )
        ring = []
        for j in range(n_lon + 1):
            phi = 2.0 * math.pi * (j / n_lon)
            dx = math.sin(theta) * math.cos(phi)
            dy = math.cos(theta)
            dz = math.sin(theta) * math.sin(phi)
            dir_u = Vector((dx, dy, dz))
            r_local = local_slime_radius(dir_u, ref_verts_u)
            part_dip = -0.008 * math.exp(-((dx - 0.04) / 0.06) ** 2) * (1.0 - tf)
            rr = r_local + swell + part_dip
            upos = center_u + dir_u * rr
            v = bm.verts.new(unity_to_blender(upos))
            skin_ref_b = unity_to_blender(center_u + dir_u * r_local)
            bone_data[v] = skin_match_weights(skin_ref_b, ref_verts_u, ref_bidx, ref_bw, k=6)
            crown_tf_map[v] = tf
            u_uv = 0.02 + 0.24 * (j / n_lon)
            v_uv = 0.98 - 0.22 * tf
            ring.append((v, u_uv, v_uv))
        cap_rings.append(ring)

    for i in range(n_lat - 1):
        for j in range(n_lon):
            v00, u00, w00 = cap_rings[i][j]
            v01, u01, w01 = cap_rings[i][j + 1]
            v10, u10, w10 = cap_rings[i + 1][j]
            v11, u11, w11 = cap_rings[i + 1][j + 1]
            f = bm.faces.new((v00, v10, v11, v01))
            f.smooth = True
            for loop, uv in zip(f.loops, [(u00, w00), (u10, w10), (u11, w11), (u01, w01)]):
                loop[uv_layer].uv = uv

    # 2. v2.0 4-Tier Plush Anime Drill-Curls with Deeper Spiral Grooves (Left -X, Right +X)
    #    Skinned to dynamic physics curl bones 6 (-X) & 7 (+X) past root cuff (t > 0.10)!
    def make_tail_weight_fn(n_tot, curl_b, base_sb):
        def _fn(idx, pos_b, v_coord):
            t = idx / max(1, n_tot - 1)
            if t <= 0.10:
                return [(5, 0.86), (base_sb, 0.14)]
            u = min(1.0, (t - 0.10) / 0.62)
            s = (u * u * (3.0 - 2.0 * u)) ** 0.85
            rem = 1.0 - s
            out = []
            if s > 1e-4:
                out.append((curl_b, s))
            if rem * 0.86 > 1e-4:
                out.append((5, rem * 0.86))
            if rem * 0.14 > 1e-4:
                out.append((base_sb, rem * 0.14))
            return out if out else [(curl_b, 1.0)]
        return _fn

    for side in (-1.0, 1.0):
        base_side = 0 if side < 0 else 3
        curl_bone = 6 if side < 0 else 7

        ctrl_u = [
            Vector((side * 0.27, 0.80, -0.02)),   # deep anchor inside upper-side head (r=0.41 < 0.488)
            Vector((side * 0.395, 0.84, -0.03)),  # neat cuff inside butterfly ribbon knot
            Vector((side * 0.535, 0.81, -0.06)),  # Tier 1 upper arch outward
            Vector((side * 0.650, 0.68, -0.10)),  # Tier 1->2 full swell
            Vector((side * 0.690, 0.51, -0.13)),  # Tier 2->3 wide drill cascade
            Vector((side * 0.675, 0.35, -0.14)),  # Tier 3->4 plush lower drill bell
            Vector((side * 0.625, 0.23, -0.11)),  # Tier 4 spiral taper
            Vector((side * 0.665, 0.175, -0.04)), # bouncy curled-up drill tip!
        ]
        n_samp = 58
        centers_u, _ = eval_catmull_rom(ctrl_u, n_samp)

        coil_centers_b = []
        coil_tans_b = []
        radii = []
        twists = []
        profs = []
        uv_vs = []

        for i in range(n_samp):
            t = i / (n_samp - 1)
            p = centers_u[i].copy()

            u_drill = max(0.0, (t - 0.14) / 0.86)
            # 3.1-turn helical drill coil for unmistakable 4-tier anime drill silhouette!
            ang = side * (u_drill * 3.1 * 2.0 * math.pi)
            coil_r = 0.042 * math.sin(math.pi * (u_drill ** 0.82))
            p.x += math.cos(ang) * coil_r
            p.z += math.sin(ang) * coil_r
            coil_centers_b.append(unity_to_blender(p))

            if t < 0.14:
                r = 0.066 - 0.013 * math.sin((t / 0.14) * math.pi)
            else:
                # 4 distinct cascading bell-curl tiers with crisp tier indents!
                bell_env = math.sin(math.pi * min(1.0, (u_drill ** 0.64) * 0.96 + 0.04))
                # Sawtooth-shaped 4-tier bell wave: wide rounded tier top -> pinched waist between tiers
                ph4 = u_drill * 4.0 * 2.0 * math.pi - 0.65
                tier4_wave = 1.0 + 0.165 * math.sin(ph4) - 0.055 * math.cos(2.0 * ph4)
                taper = 1.0 - 0.16 * (u_drill ** 1.55)
                r = 0.022 + 0.146 * bell_env * tier4_wave * taper
                if u_drill > 0.87:
                    tip_f = (u_drill - 0.87) / 0.13
                    r *= (1.0 - 0.88 * (tip_f ** 1.32))
            r = max(0.007, r)
            radii.append((r, r * 0.93))

            twists.append(side * u_drill * 2.85 * 2.0 * math.pi)
            flute_d = 0.155 * math.sin(math.pi * min(1.0, u_drill * 1.15))
            profs.append(drill_curl_profile_v2(32, lobes=4, depth=flute_d, asym=0.07 * math.sin(u_drill * math.pi)))
            uv_vs.append(1.0 - 0.96 * t)

        for i in range(n_samp):
            if i == 0:
                tg = coil_centers_b[1] - coil_centers_b[0]
            elif i == n_samp - 1:
                tg = coil_centers_b[-1] - coil_centers_b[-2]
            else:
                tg = coil_centers_b[i + 1] - coil_centers_b[i - 1]
            coil_tans_b.append(tg.normalized())

        create_tube_along_frames(
            bm, coil_centers_b, coil_tans_b, Vector((0, -1, 0)),
            radii, profs, uv_vs,
            cap_start=True, cap_end=True,
            uv_u_range=(0.03, 0.47) if side < 0 else (0.53, 0.97),
            twist_angles=twists,
            bone_fn=make_tail_weight_fn(n_samp, curl_bone, base_side),
            uv_layer=uv_layer, bone_data=bone_data,
        )

        # Delicate outer flyaway drill wisp
        wisp_u = [
            Vector((side * 0.40, 0.835, -0.02)),
            Vector((side * 0.60, 0.79, +0.02)),
            Vector((side * 0.75, 0.61, -0.05)),
            Vector((side * 0.75, 0.42, -0.16)),
            Vector((side * 0.68, 0.28, -0.17)),
        ]
        nw = 20
        wc_u, wt_u = eval_catmull_rom(wisp_u, nw)
        wc_b = [unity_to_blender(p) for p in wc_u]
        wt_b = [Vector(unity_to_blender(t)).normalized() for t in wt_u]
        wradii = []
        wprofs = []
        wvs = []
        for i in range(nw):
            tf = i / (nw - 1)
            env = math.sin(math.pi * (0.12 + 0.88 * tf)) * (1.0 - 0.65 * tf)
            wradii.append((max(0.005, 0.029 * env), max(0.004, 0.016 * env)))
            wprofs.append(hair_blade_profile(14, flat=0.55, ridge=0.10))
            wvs.append(0.92 - 0.78 * tf)
        create_tube_along_frames(
            bm, wc_b, wt_b, Vector((0, -1, 0)),
            wradii, wprofs, wvs,
            cap_start=True, cap_end=True,
            uv_u_range=(0.12, 0.24) if side < 0 else (0.62, 0.74),
            twist_angles=[side * (i / (nw - 1)) * 2.4 for i in range(nw)],
            bone_fn=make_tail_weight_fn(nw, curl_bone, base_side),
            uv_layer=uv_layer, bone_data=bone_data,
        )

        # 3. v2.0/v3.0 Sleek Aristocratic Anime Hime-Cut Cheek Side-Locks (|x| >= 0.38..0.46, strictly outside eyes & blush!)
        hime_ctrl_u = [
            on_sphere_u(side * 0.250, 0.946, 0.024),
            on_sphere_u(side * 0.365, 0.825, 0.024),
            on_sphere_u(side * 0.425, 0.700, 0.028),
            on_sphere_u(side * 0.455, 0.560, 0.030),
            on_sphere_u(side * 0.450, 0.440, 0.030),
            Vector((side * 0.425, 0.345, +0.235)),  # crisp hime-cut straight cheek-framing fringe end!
        ]
        nh = 22
        hc_u, ht_u = eval_catmull_rom(hime_ctrl_u, nh)
        hc_b = [unity_to_blender(p) for p in hc_u]
        ht_b = [Vector(unity_to_blender(t)).normalized() for t in ht_u]
        hradii = []
        hprofs = []
        hvs = []
        for i in range(nh):
            tf = i / (nh - 1)
            # Hime cut keeps sleek even width down the cheek, then cleanly bevels at the blunt-cut bottom 10%!
            if tf < 0.20:
                ws = 0.65 + 0.35 * (tf / 0.20)
            elif tf < 0.89:
                ws = 1.0 + 0.06 * math.sin(((tf - 0.20) / 0.69) * math.pi)
            else:
                # Crisp blunt hime-cut edge taper over final 11%
                s = (tf - 0.89) / 0.11
                ws = max(0.16, 1.0 - 0.84 * (s ** 2.2))
            hradii.append((0.056 * ws, 0.020 * min(1.0, ws + 0.15)))
            hprofs.append(hime_flat_profile(20, flat=0.38))
            hvs.append(0.96 - 0.88 * tf)

        mid_hu = hc_u[nh // 2]
        rad_hu = (mid_hu - Vector((0, 0.5, 0))).normalized()
        lat_hu = ht_u[nh // 2].cross(rad_hu).normalized()
        lat_hb = Vector(unity_to_blender(lat_hu)).normalized()

        before_hime = set(bm.verts)
        create_tube_along_frames(
            bm, hc_b, ht_b, lat_hb,
            hradii, hprofs, hvs,
            cap_start=True, cap_end=True,
            uv_u_range=(0.26, 0.38) if side < 0 else (0.76, 0.88),
            bone_fn=lambda idx, pos_b, vc: skin_match_weights(pos_b, ref_verts_u, ref_bidx, ref_bw),
            uv_layer=uv_layer, bone_data=bone_data,
        )
        hime_verts_set.update(set(bm.verts) - before_hime)

    # 4. v2.0/v3.0 Fuller Heart-Loop Ahoge + Baby Companion Wisp on Crown
    #    Base (1.0 - w_ah) portion blended across multi-bone crown skin_match_weights at (0.01, 0.995, 0.05)!
    ahoge_base_weights = skin_match_weights(
        unity_to_blender(Vector((0.01, 0.995, 0.05))),
        ref_verts_u, ref_bidx, ref_bw, k=6,
    )
    ahoge_base3 = ahoge_base_weights[:3]
    ahoge_base3_sum = sum(w for _, w in ahoge_base3)
    if ahoge_base3_sum > 1e-6:
        ahoge_base3 = [(b, w / ahoge_base3_sum) for b, w in ahoge_base3]
    else:
        ahoge_base3 = [(5, 1.0)]

    def make_ahoge_weight_fn(n_tot):
        def _fn(idx, pos, vc):
            t = idx / max(1, n_tot - 1)
            if t <= 0.12:
                return list(ahoge_base_weights)
            u = min(1.0, (t - 0.12) / 0.68)
            w_ah = 0.85 * (u * u * (3.0 - 2.0 * u))
            rem = 1.0 - w_ah
            out = [(8, w_ah)]
            for b, bw_val in ahoge_base3:
                if rem * bw_val > 1e-4:
                    out.append((b, rem * bw_val))
            return out
        return _fn

    ahoge_ctrl_u = [
        Vector((0.01, 0.985, 0.05)),
        Vector((0.04, 1.045, 0.065)),
        Vector((0.125, 1.140, 0.085)),
        Vector((0.045, 1.228, 0.095)),
        Vector((-0.075, 1.188, 0.115)),
        Vector((-0.095, 1.098, 0.130)),
        Vector((-0.020, 1.055, 0.140)),
    ]
    n_ah = 28
    ah_c_u, ah_t_u = eval_catmull_rom(ahoge_ctrl_u, n_ah)
    ah_c_b = [unity_to_blender(p) for p in ah_c_u]
    ah_t_b = [Vector(unity_to_blender(t)).normalized() for t in ah_t_u]
    ah_radii = []
    ah_profs = []
    ah_vs = []
    for i in range(n_ah):
        t = i / (n_ah - 1)
        swell = math.sin(0.25 + 0.75 * math.pi * min(1.0, t * 1.12))
        taper = 1.0 - 0.86 * (t ** 1.45)
        w = max(0.006, 0.052 * (0.48 + 0.52 * swell) * taper)
        h = max(0.004, 0.026 * (0.48 + 0.52 * swell) * taper)
        ah_radii.append((w, h))
        ah_profs.append(hair_blade_profile(16, flat=0.54, ridge=0.15))
        ah_vs.append(1.0 - 0.95 * t)
    create_tube_along_frames(
        bm, ah_c_b, ah_t_b, Vector((0, -1, 0)),
        ah_radii, ah_profs, ah_vs,
        cap_start=True, cap_end=True,
        uv_u_range=(0.45, 0.55),
        bone_fn=make_ahoge_weight_fn(n_ah),
        uv_layer=uv_layer, bone_data=bone_data,
    )

    # Secondary dainty baby ahoge flick completing the heart cleft
    baby_ah_u = [
        Vector((0.00, 0.990, 0.06)),
        Vector((-0.04, 1.038, 0.09)),
        Vector((-0.085, 1.082, 0.11)),
        Vector((-0.055, 1.120, 0.12)),
    ]
    nb_ah = 12
    bc_ah, bt_ah = eval_catmull_rom(baby_ah_u, nb_ah)
    create_tube_along_frames(
        bm,
        [unity_to_blender(p) for p in bc_ah],
        [Vector(unity_to_blender(t)).normalized() for t in bt_ah],
        Vector((0, -1, 0)),
        [(max(0.004, 0.024 * (1.0 - 0.82 * (i / (nb_ah - 1)))), max(0.003, 0.012 * (1.0 - 0.82 * (i / (nb_ah - 1))))) for i in range(nb_ah)],
        [hair_blade_profile(12, flat=0.5, ridge=0.1)] * nb_ah,
        [0.95 - 0.75 * (i / (nb_ah - 1)) for i in range(nb_ah)],
        cap_start=True, cap_end=True, uv_u_range=(0.46, 0.54),
        bone_fn=make_ahoge_weight_fn(nb_ah),
        uv_layer=uv_layer, bone_data=bone_data,
    )

    # 5. v3.0 Double-Layered Feathered Forehead Bangs (All 9 roots on_sphere_u(x, y, 0.030..0.038) inside lifted crown cap r >= 0.526!)
    bang_specs = [
        # Base fringe layer
        ([on_sphere_u(0.030, 1.004, 0.030), on_sphere_u(-0.005, 0.928, 0.022), on_sphere_u(-0.045, 0.858, 0.025), on_sphere_u(-0.055, 0.776, 0.020)], 0.084, 0.023),
        ([on_sphere_u(0.050, 1.002, 0.030), on_sphere_u(0.082, 0.924, 0.022), on_sphere_u(0.110, 0.858, 0.024), on_sphere_u(0.102, 0.782, 0.019)], 0.078, 0.022),
        ([on_sphere_u(-0.060, 0.994, 0.030), on_sphere_u(-0.132, 0.912, 0.021), on_sphere_u(-0.182, 0.842, 0.024), on_sphere_u(-0.192, 0.772, 0.018)], 0.076, 0.022),
        ([on_sphere_u(0.080, 0.994, 0.030), on_sphere_u(0.160, 0.912, 0.022), on_sphere_u(0.210, 0.845, 0.025), on_sphere_u(0.212, 0.774, 0.019)], 0.078, 0.023),
        ([on_sphere_u(-0.150, 0.984, 0.030), on_sphere_u(-0.245, 0.888, 0.021), on_sphere_u(-0.295, 0.822, 0.024), on_sphere_u(-0.305, 0.762, 0.019)], 0.066, 0.021),
        ([on_sphere_u(0.150, 0.984, 0.030), on_sphere_u(0.245, 0.888, 0.021), on_sphere_u(0.295, 0.822, 0.024), on_sphere_u(0.305, 0.762, 0.019)], 0.066, 0.021),
        # Soft upper layered feather wisps adding plush anime fringe depth!
        ([on_sphere_u(0.010, 1.010, 0.036), on_sphere_u(-0.105, 0.922, 0.032), on_sphere_u(-0.125, 0.858, 0.034), on_sphere_u(-0.118, 0.798, 0.028)], 0.048, 0.016),
        ([on_sphere_u(0.040, 1.012, 0.038), on_sphere_u(0.032, 0.926, 0.033), on_sphere_u(0.026, 0.864, 0.035), on_sphere_u(0.022, 0.802, 0.028)], 0.046, 0.016),
        ([on_sphere_u(0.070, 1.006, 0.036), on_sphere_u(0.145, 0.920, 0.032), on_sphere_u(0.165, 0.862, 0.034), on_sphere_u(0.158, 0.804, 0.028)], 0.046, 0.016),
    ]

    def bang_skin_fn(idx, pos_b, vc):
        pu = Vector(blender_to_unity_vec(pos_b))
        rel = pu - center_u
        rl = rel.length
        if rl > 1e-6:
            dir_u = rel / rl
            r_loc = local_slime_radius(dir_u, ref_verts_u)
            proj_b = unity_to_blender(center_u + dir_u * r_loc)
            return skin_match_weights(proj_b, ref_verts_u, ref_bidx, ref_bw, k=6)
        return skin_match_weights(pos_b, ref_verts_u, ref_bidx, ref_bw, k=6)

    before_bangs = set(bm.verts)
    for bi_idx, (ctrl, bw, bt) in enumerate(bang_specs):
        n_b = 16
        bc_u, bt_u = eval_catmull_rom(ctrl, n_b)
        bc_b = [unity_to_blender(p) for p in bc_u]
        bt_b = [Vector(unity_to_blender(t)).normalized() for t in bt_u]
        bradii = []
        bprofs = []
        bvs = []
        for i in range(n_b):
            t = i / (n_b - 1)
            if t < 0.42:
                w_scale = 0.55 + 0.45 * math.sin((t / 0.42) * math.pi * 0.5)
            else:
                s = (t - 0.42) / 0.58
                w_scale = 1.0 - 0.90 * (s ** 1.42)
            t_scale = 0.72 + 0.28 * math.sin(t * math.pi)
            bradii.append((max(0.005, bw * w_scale), max(0.004, bt * t_scale * max(0.25, w_scale))))
            bprofs.append(hair_blade_profile(16, flat=0.48, ridge=0.13))
            bvs.append(1.0 - 0.86 * t)

        mid_u = ctrl[2]
        rad_out_u = (mid_u - Vector((0, 0.5, 0))).normalized()
        tan_u = bt_u[len(bt_u) // 2]
        lat_u = tan_u.cross(rad_out_u).normalized()
        lat_b = Vector(unity_to_blender(lat_u)).normalized()

        u0 = 0.05 + 0.095 * (bi_idx % 9)
        create_tube_along_frames(
            bm, bc_b, bt_b, lat_b,
            bradii, bprofs, bvs,
            cap_start=True, cap_end=True,
            uv_u_range=(u0, u0 + 0.085),
            bone_fn=bang_skin_fn,
            uv_layer=uv_layer, bone_data=bone_data,
        )
    bang_verts_set.update(set(bm.verts) - before_bangs)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.verts.ensure_lookup_table()
    qa_groups = {
        "crown_vis": [v.index for v, tf in crown_tf_map.items() if tf <= 0.87],
        "bangs": [v.index for v in bang_verts_set],
        "hime": [v.index for v in hime_verts_set],
    }
    return bm, bone_data, qa_groups


def add_puffed_bow_wing(bm, uv_layer, bone_data, local_to_b, rot_u, side_sign, y_tilt, wing_len, wing_h, wing_thick, weight_fn, uv_u_range, pleat_strength=0.28):
    """Build a solid, crisp-pleated 3D silk bow wing."""
    n_s = 15
    centers = []
    tans = []
    radii = []
    profs = []
    vs = []

    pts_b = []
    for i in range(n_s):
        t = i / (n_s - 1)
        x = side_sign * wing_len * (t ** 0.88)
        y = y_tilt * wing_h * (t ** 1.1) + 0.012 * math.sin(t * math.pi)
        z = 0.022 * math.sin(t * math.pi * 0.85)
        pts_b.append(local_to_b((x, y, z)))

    for i in range(n_s):
        t = i / (n_s - 1)
        centers.append(pts_b[i])
        if i == 0:
            tg = pts_b[1] - pts_b[0]
        elif i == n_s - 1:
            tg = pts_b[-1] - pts_b[-2]
        else:
            tg = pts_b[i + 1] - pts_b[i - 1]
        tans.append(tg.normalized())

        if t < 0.82:
            s = t / 0.82
            h_rad = wing_h * (0.16 + 0.84 * (s ** 0.72))
            z_rad = wing_thick * (0.28 + 0.72 * math.sin(s * math.pi * 0.75))
        else:
            s = (t - 0.82) / 0.18
            curl = math.cos(s * math.pi * 0.5)
            h_rad = wing_h * (0.20 + 0.80 * curl)
            z_rad = wing_thick * 0.85 * (0.22 + 0.78 * curl)

        radii.append((max(0.004, h_rad), max(0.003, z_rad)))

        # Crisp double silk accordion pleats pinched near the knot and fanning toward the outer fold!
        n_seg = 24
        prof = []
        pleat = math.sin(t * math.pi * 0.92) * pleat_strength
        for j in range(n_seg):
            a = 2.0 * math.pi * j / n_seg
            px = math.cos(a)
            py = math.sin(a)
            if py > 0:
                py *= (1.0 - pleat * (math.cos(2.5 * px * math.pi) * 0.5 + 0.5))
            prof.append((px, py))
        profs.append(prof)
        vs.append(0.10 + 0.80 * t)

    up_ref = Vector(unity_to_blender(rot_u @ Vector((0, 1, 0)))).normalized()
    create_tube_along_frames(
        bm, centers, tans, up_ref,
        radii, profs, vs,
        cap_start=True, cap_end=True,
        uv_u_range=uv_u_range,
        bone_fn=weight_fn,
        uv_layer=uv_layer, bone_data=bone_data,
    )


def make_butterfly_bow(bm, uv_layer, bone_data, center_u, side, yaw_deg, pitch_deg, roll_deg, scale=1.0):
    rot_u = Euler((math.radians(pitch_deg), math.radians(yaw_deg), math.radians(roll_deg)), "XYZ").to_matrix()

    def local_to_b(p_loc):
        p_u = center_u + (rot_u @ (Vector(p_loc) * scale))
        return unity_to_blender(p_u)

    sb = 0 if side < 0 else 3

    def bow_weights(idx, pos_b, vc):
        return [(5, 0.72), (sb, 0.28)]

    for sx in (-1.0, 1.0):
        add_puffed_bow_wing(
            bm, uv_layer, bone_data, local_to_b, rot_u,
            side_sign=sx, y_tilt=0.42, wing_len=0.145, wing_h=0.074, wing_thick=0.034,
            weight_fn=bow_weights, uv_u_range=(0.04, 0.46), pleat_strength=0.30,
        )
        add_puffed_bow_wing(
            bm, uv_layer, bone_data, local_to_b, rot_u,
            side_sign=sx * 0.88, y_tilt=-0.38, wing_len=0.110, wing_h=0.053, wing_thick=0.026,
            weight_fn=bow_weights, uv_u_range=(0.04, 0.46), pleat_strength=0.25,
        )

    knot_pts = [
        local_to_b((0.0, -0.036, -0.010)),
        local_to_b((0.0, 0.0, 0.028)),
        local_to_b((0.0, 0.036, -0.010)),
    ]
    c_k, t_k = eval_catmull_rom(knot_pts, 10)
    k_radii = []
    for i in range(10):
        s = math.sin((i / 9.0) * math.pi)
        k_radii.append((0.022 + 0.017 * s, 0.018 + 0.015 * s))
    create_tube_along_frames(
        bm, c_k, t_k,
        Vector(unity_to_blender(rot_u @ Vector((1, 0, 0)))).normalized(),
        k_radii,
        [hair_blade_profile(16, flat=0.82, ridge=0.06)] * 10,
        [0.15 + 0.70 * (i / 9.0) for i in range(10)],
        cap_start=True, cap_end=True,
        uv_u_range=(0.50, 0.70),
        bone_fn=bow_weights,
        uv_layer=uv_layer, bone_data=bone_data,
    )

    for sx in (-1.0, 1.0):
        tail_pts = [
            local_to_b((sx * 0.015, -0.020, 0.014)),
            local_to_b((sx * 0.055, -0.085, 0.040)),
            local_to_b((sx * 0.095, -0.155, 0.048)),
            local_to_b((sx * 0.125, -0.220, 0.062)),
        ]
        n_t = 14
        c_t, t_t = eval_catmull_rom(tail_pts, n_t)
        t_radii = []
        for i in range(n_t):
            tf = i / (n_t - 1)
            w = 0.020 + 0.025 * math.sin(tf * math.pi * 0.78) * (1.0 - 0.35 * (tf ** 3))
            if tf > 0.85:
                w *= max(0.18, 1.0 - (tf - 0.85) / 0.15 * 0.82)
            t_radii.append((w, 0.007))
        create_tube_along_frames(
            bm, c_t, t_t,
            Vector(unity_to_blender(rot_u @ Vector((1, 0, 0)))).normalized(),
            t_radii,
            [hair_blade_profile(14, flat=0.32, ridge=0.04)] * n_t,
            [0.92 - 0.84 * (i / (n_t - 1)) for i in range(n_t)],
            cap_start=True, cap_end=True,
            uv_u_range=(0.04, 0.46),
            bone_fn=bow_weights,
            uv_layer=uv_layer, bone_data=bone_data,
        )


def add_puffed_gold_charm(bm, uv_layer, bone_data, pt_fn, radius_fn, n_pts, z_front, z_mid, z_back, weight_fn):
    """Generic 3D puffed bevelled golden charm (heart, star, or heart-bell) mapped into UV [0.80..0.94, 0.80..0.94]."""
    ring_top = []
    ring_mid = []
    ring_bot = []
    for j in range(n_pts):
        th = 2.0 * math.pi * (j / n_pts)
        lx, ly = radius_fn(th)
        vt = bm.verts.new(pt_fn(lx * 0.70, ly * 0.70, z_front))
        vm = bm.verts.new(pt_fn(lx, ly, z_mid))
        vb = bm.verts.new(pt_fn(lx * 0.78, ly * 0.78, z_back))
        for vv in (vt, vm, vb):
            if bone_data is not None and weight_fn is not None:
                bone_data[vv] = weight_fn(vv.co)
        uu = 0.87 + 0.065 * math.cos(th)
        vv_uv = 0.87 + 0.065 * math.sin(th)
        ring_top.append((vt, uu, vv_uv))
        ring_mid.append((vm, uu, vv_uv))
        ring_bot.append((vb, uu, vv_uv))

    vc_top = bm.verts.new(pt_fn(0.0, 0.0, z_front + 0.006))
    vc_bot = bm.verts.new(pt_fn(0.0, 0.0, z_back - 0.002))
    if bone_data is not None and weight_fn is not None:
        bone_data[vc_top] = weight_fn(vc_top.co)
        bone_data[vc_bot] = weight_fn(vc_bot.co)

    for j in range(n_pts):
        jn = (j + 1) % n_pts
        vt0, ut0, wt0 = ring_top[j]
        vt1, ut1, wt1 = ring_top[jn]
        vm0, um0, wm0 = ring_mid[j]
        vm1, um1, wm1 = ring_mid[jn]
        vb0, ub0, wb0 = ring_bot[j]
        vb1, ub1, wb1 = ring_bot[jn]

        f1 = bm.faces.new((vt0, vt1, vc_top))
        f2 = bm.faces.new((vm0, vm1, vt1, vt0))
        f3 = bm.faces.new((vb0, vb1, vm1, vm0))
        f4 = bm.faces.new((vb1, vb0, vc_bot))
        for f in (f1, f2, f3, f4):
            f.smooth = True
        for loop, uv in zip(f1.loops, [(ut0, wt0), (ut1, wt1), (0.87, 0.87)]):
            loop[uv_layer].uv = uv
        for loop, uv in zip(f2.loops, [(um0, wm0), (um1, wm1), (ut1, wt1), (ut0, wt0)]):
            loop[uv_layer].uv = uv
        for loop, uv in zip(f3.loops, [(ub0, wb0), (ub1, wb1), (um1, wm1), (um0, wm0)]):
            loop[uv_layer].uv = uv
        for loop, uv in zip(f4.loops, [(ub1, wb1), (ub0, wb0), (0.87, 0.87)]):
            loop[uv_layer].uv = uv


def make_surface_tangent_frame(center_u, tilt_deg=0.0):
    nrm_u = (center_u - Vector((0, 0.5, 0))).normalized()
    up_t = (Vector((0, 1, 0)) - nrm_u * nrm_u.y).normalized()
    right_t = up_t.cross(nrm_u).normalized()
    ca, sa = math.cos(math.radians(tilt_deg)), math.sin(math.radians(tilt_deg))
    ax_x = right_t * ca + up_t * sa
    ax_y = -right_t * sa + up_t * ca
    ax_z = nrm_u

    def pt_b(lx, ly, lz):
        return unity_to_blender(center_u + ax_x * lx + ax_y * ly + ax_z * lz)

    return pt_b, ax_x, ax_y, ax_z


def build_ribbons(ref_verts_u, ref_bidx, ref_bw):
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    bone_data = {}

    # 1. Left & right crisp pleated silk butterfly twin-tail bows
    make_butterfly_bow(
        bm, uv_layer, bone_data,
        center_u=Vector((-0.425, 0.880, +0.038)),
        side=-1.0, yaw_deg=-42.0, pitch_deg=-14.0, roll_deg=16.0, scale=1.38,
    )
    make_butterfly_bow(
        bm, uv_layer, bone_data,
        center_u=Vector((+0.425, 0.880, +0.038)),
        side=+1.0, yaw_deg=+42.0, pitch_deg=-14.0, roll_deg=-16.0, scale=1.38,
    )

    def skin_w(pos_b):
        return skin_match_weights(pos_b, ref_verts_u, ref_bidx, ref_bw)

    # 2. v3.0 Double Heart + Star Golden Hairpins on lifted front bangs!
    # 2a. Golden Heart Hairpin + Bar Clip on right-front bang
    heart_pin_u = on_sphere_u(+0.212, 0.840, 0.032)
    pt_hp, _, hp_y, _ = make_surface_tangent_frame(heart_pin_u, tilt_deg=-18.0)
    bar_pts = [pt_hp(-0.046, -0.003, 0.003), pt_hp(0.034, 0.003, 0.003)]
    bc_b, bt_b = eval_catmull_rom(bar_pts, 6)
    create_tube_along_frames(
        bm, bc_b, bt_b, Vector(unity_to_blender(hp_y)).normalized(),
        [(0.0075, 0.0038)] * 6, [hair_blade_profile(10, flat=0.5, ridge=0.05)] * 6,
        [0.82 + 0.10 * (i / 5.0) for i in range(6)],
        cap_start=True, cap_end=True, uv_u_range=(0.80, 0.94),
        bone_fn=lambda i, p, v: skin_w(p), uv_layer=uv_layer, bone_data=bone_data,
    )
    add_puffed_gold_charm(
        bm, uv_layer, bone_data, pt_hp,
        lambda th: (
            0.0022 * (16.0 * (math.sin(th) ** 3)),
            0.0020 * (13.0 * math.cos(th) - 5.0 * math.cos(2 * th) - 2.0 * math.cos(3 * th) - math.cos(4 * th)),
        ),
        n_pts=24, z_front=0.016, z_mid=0.008, z_back=0.001, weight_fn=skin_w,
    )

    # 2b. Companion 5-Point Golden Star Hairpin + Bar Clip right beside it
    star_pin_u = on_sphere_u(+0.142, 0.868, 0.033)
    pt_sp, _, sp_y, _ = make_surface_tangent_frame(star_pin_u, tilt_deg=-14.0)
    sbar_pts = [pt_sp(-0.038, -0.002, 0.003), pt_sp(0.028, 0.002, 0.003)]
    sbc_b, sbt_b = eval_catmull_rom(sbar_pts, 6)
    create_tube_along_frames(
        bm, sbc_b, sbt_b, Vector(unity_to_blender(sp_y)).normalized(),
        [(0.0065, 0.0035)] * 6, [hair_blade_profile(10, flat=0.5, ridge=0.05)] * 6,
        [0.82 + 0.10 * (i / 5.0) for i in range(6)],
        cap_start=True, cap_end=True, uv_u_range=(0.80, 0.94),
        bone_fn=lambda i, p, v: skin_w(p), uv_layer=uv_layer, bone_data=bone_data,
    )
    add_puffed_gold_charm(
        bm, uv_layer, bone_data, pt_sp,
        lambda th: (
            (0.021 + 0.011 * math.cos(5.0 * th)) * math.sin(th),
            (0.021 + 0.011 * math.cos(5.0 * th)) * math.cos(th),
        ),
        n_pts=30, z_front=0.015, z_mid=0.008, z_back=0.001, weight_fn=skin_w,
    )

    # 3. v2.0 Sculpted Anime Sailor Neck-Choker Ribbon Bow + Tiny Golden Heart Bell!
    #    Snugly conforms to front lower chin/chest curvature (y ~ 0.14..0.28, z ~ +0.34..+0.47, NEVER clipping floor y=0.012!)
    # 3a. Crimson velvet choker collar band hugging front lower neck arc (-52 deg .. +52 deg at y=0.255)
    n_col = 22
    col_pts_b = []
    for i in range(n_col):
        tf = i / (n_col - 1)
        phi = math.radians(-50.0 + 100.0 * tf)
        # Slight graceful V-dip at center front (y=0.242 at center, rising to y=0.275 at sides)
        yc = 0.242 + 0.032 * (abs(tf - 0.5) * 2.0) ** 1.4
        dy = yc - 0.5
        # Sink ends slightly inside skin (r=0.478) so collar emerges seamlessly from neck; proud (+0.010) across front!
        end_sink = 0.010 - 0.022 * ((abs(tf - 0.5) * 2.0) ** 4)
        rc = math.sqrt(max(0.01, (0.488 + end_sink) ** 2 - dy * dy))
        col_pts_b.append(unity_to_blender(Vector((rc * math.sin(phi), yc, rc * math.cos(phi)))))

    col_tans_b = []
    for i in range(n_col):
        i0 = max(0, i - 1)
        i1 = min(n_col - 1, i + 1)
        col_tans_b.append((col_pts_b[i1] - col_pts_b[i0]).normalized())

    create_tube_along_frames(
        bm, col_pts_b, col_tans_b, Vector((0, 0, 1)),
        [(0.022, 0.010)] * n_col,
        [hair_blade_profile(14, flat=0.45, ridge=0.06)] * n_col,
        [0.10 + 0.80 * (i / (n_col - 1)) for i in range(n_col)],
        cap_start=True, cap_end=True, uv_u_range=(0.04, 0.46),
        bone_fn=lambda i, p, v: skin_w(p), uv_layer=uv_layer, bone_data=bone_data,
    )

    # 3b. Pleated Sailor Butterfly Bow centered at front chin/neck (0.0, 0.242, +0.428)
    sailor_c_u = on_sphere_u(0.0, 0.242, 0.014)
    # Orient tangent to lower-front chin normal, pitched slightly upward (+14 deg) so bow faces forward proudly!
    sailor_rot_u = Euler((math.radians(18.0), 0.0, 0.0), "XYZ").to_matrix()

    def sailor_to_b(p_loc):
        return unity_to_blender(sailor_c_u + (sailor_rot_u @ Vector(p_loc)))

    for sx in (-1.0, 1.0):
        add_puffed_bow_wing(
            bm, uv_layer, bone_data, sailor_to_b, sailor_rot_u,
            side_sign=sx, y_tilt=0.22, wing_len=0.135, wing_h=0.058, wing_thick=0.024,
            weight_fn=lambda i, p, v: skin_w(p), uv_u_range=(0.04, 0.46), pleat_strength=0.32,
        )
        # Sailor collar V-tails draping tangent along lower front chest (y=0.23 -> y=0.145, well above floor y=0.012!)
        stail_u = [
            on_sphere_u(sx * 0.018, 0.232, 0.018),
            on_sphere_u(sx * 0.052, 0.198, 0.022),
            on_sphere_u(sx * 0.082, 0.165, 0.024),
            on_sphere_u(sx * 0.102, 0.142, 0.025),
        ]
        nst = 12
        stc_u, stt_u = eval_catmull_rom(stail_u, nst)
        stc_b = [unity_to_blender(p) for p in stc_u]
        stt_b = [Vector(unity_to_blender(t)).normalized() for t in stt_u]
        strad = []
        for i in range(nst):
            tf = i / (nst - 1)
            w = 0.020 + 0.016 * tf
            if tf > 0.82:
                w *= max(0.20, 1.0 - (tf - 0.82) / 0.18 * 0.80)
            strad.append((w, 0.006))
        create_tube_along_frames(
            bm, stc_b, stt_b, Vector((1, 0, 0)),
            strad, [hair_blade_profile(12, flat=0.35, ridge=0.04)] * nst,
            [0.90 - 0.82 * (i / (nst - 1)) for i in range(nst)],
            cap_start=True, cap_end=True, uv_u_range=(0.04, 0.46),
            bone_fn=lambda i, p, v: skin_w(p), uv_layer=uv_layer, bone_data=bone_data,
        )

    # Plump crimson knot behind golden heart bell
    sknot_pts = [sailor_to_b((0.0, -0.024, -0.006)), sailor_to_b((0.0, 0.0, 0.020)), sailor_to_b((0.0, 0.024, -0.006))]
    sck, stk = eval_catmull_rom(sknot_pts, 8)
    create_tube_along_frames(
        bm, sck, stk, Vector((1, 0, 0)),
        [(0.022, 0.016)] * 8, [hair_blade_profile(14, flat=0.8, ridge=0.05)] * 8,
        [0.2 + 0.6 * (i / 7.0) for i in range(8)],
        cap_start=True, cap_end=True, uv_u_range=(0.50, 0.70),
        bone_fn=lambda i, p, v: skin_w(p), uv_layer=uv_layer, bone_data=bone_data,
    )

    # 3c. Tiny Gleaming Golden Heart Bell dangling right at center of Sailor choker knot!
    bell_c_u = on_sphere_u(0.0, 0.228, 0.036)
    pt_bell, _, _, _ = make_surface_tangent_frame(bell_c_u, tilt_deg=0.0)
    add_puffed_gold_charm(
        bm, uv_layer, bone_data, pt_bell,
        lambda th: (
            0.0021 * (16.0 * (math.sin(th) ** 3)),
            0.0019 * (13.0 * math.cos(th) - 5.0 * math.cos(2 * th) - 2.0 * math.cos(3 * th) - math.cos(4 * th)),
        ),
        n_pts=24, z_front=0.018, z_mid=0.009, z_back=0.000, weight_fn=skin_w,
    )
    # Tiny golden suspension ring above heart bell
    ring_pts = [pt_bell(-0.010, 0.020, 0.008), pt_bell(0.0, 0.030, 0.010), pt_bell(0.010, 0.020, 0.008)]
    rc_b, rt_b = eval_catmull_rom(ring_pts, 7)
    create_tube_along_frames(
        bm, rc_b, rt_b, Vector((0, 0, 1)),
        [(0.0045, 0.0045)] * 7, [hair_blade_profile(10, flat=0.9, ridge=0.0)] * 7,
        [0.85] * 7, cap_start=True, cap_end=True, uv_u_range=(0.82, 0.92),
        bone_fn=lambda i, p, v: skin_w(p), uv_layer=uv_layer, bone_data=bone_data,
    )

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, bone_data


def build_plort():
    """Watertight, crisp-faceted Heart-Crystal Plort matching plort.csm scale (~[-0.68,0.68] x [-0.75,0.76] x [-0.51,0.56])
    with a snugly conforming sculpted silk ribbon sash & front butterfly bow."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    n_seg = 20
    v_apex_f = bm.verts.new(unity_to_blender(Vector((0.0, 0.08, 0.50))))
    v_apex_b = bm.verts.new(unity_to_blender(Vector((0.0, 0.08, -0.50))))

    ring_if, ring_bf, ring_out, ring_bb, ring_ib = [], [], [], [], []
    for j in range(n_seg):
        th = 2.0 * math.pi * (j / n_seg)
        hx = 0.042 * (16.0 * (math.sin(th) ** 3))
        hy = 0.052 * (13.0 * math.cos(th) - 5.0 * math.cos(2 * th) - 2.0 * math.cos(3 * th) - math.cos(4 * th)) + 0.14
        ring_out.append(bm.verts.new(unity_to_blender(Vector((hx, hy, 0.0)))))
        ring_bf.append(bm.verts.new(unity_to_blender(Vector((hx * 0.76, hy * 0.76 + 0.02, 0.27)))))
        ring_bb.append(bm.verts.new(unity_to_blender(Vector((hx * 0.76, hy * 0.76 + 0.02, -0.27)))))
        ring_if.append(bm.verts.new(unity_to_blender(Vector((hx * 0.38, hy * 0.40 + 0.05, 0.44)))))
        ring_ib.append(bm.verts.new(unity_to_blender(Vector((hx * 0.38, hy * 0.40 + 0.05, -0.44)))))

    def map_heart_uv(f):
        for loop in f.loops:
            pu = blender_to_unity_vec(loop.vert.co)
            u = 0.34 + pu[0] * 0.40
            v = 0.50 + pu[1] * 0.48
            loop[uv_layer].uv = (max(0.03, min(0.65, u)), max(0.04, min(0.96, v)))

    crystal_faces = []
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        f_list = [
            bm.faces.new((v_apex_f, ring_if[j], ring_if[jn])),
            bm.faces.new((ring_if[j], ring_bf[j], ring_bf[jn], ring_if[jn])),
            bm.faces.new((ring_bf[j], ring_out[j], ring_out[jn], ring_bf[jn])),
            bm.faces.new((ring_out[j], ring_bb[j], ring_bb[jn], ring_out[jn])),
            bm.faces.new((ring_bb[j], ring_ib[j], ring_ib[jn], ring_bb[jn])),
            bm.faces.new((v_apex_b, ring_ib[jn], ring_ib[j])),
        ]
        for f in f_list:
            f.smooth = False
            map_heart_uv(f)
            crystal_faces.append(f)

    bmesh.ops.recalc_face_normals(bm, faces=crystal_faces)
    core_b = unity_to_blender(Vector((0.0, 0.08, 0.0)))
    for f in crystal_faces:
        if (f.calc_center_median() - core_b).dot(f.normal) < 0:
            f.normal_flip()

    n_sash = 29
    sash_centers = []
    sash_tans = []
    for i in range(n_sash):
        phi = 2.0 * math.pi * (i / (n_sash - 1))
        cx, cz = math.sin(phi), math.cos(phi)
        rx = 0.50
        rz = 0.49 * (1.0 - 0.24 * (cx * cx))
        sash_centers.append(unity_to_blender(Vector((cx * rx, 0.02 + 0.03 * cz, cz * rz))))
    for i in range(n_sash):
        ip = (i - 1) % (n_sash - 1)
        inxt = (i + 1) % (n_sash - 1)
        sash_tans.append((sash_centers[inxt] - sash_centers[ip]).normalized())

    create_tube_along_frames(
        bm, sash_centers, sash_tans, Vector((0, 0, 1)),
        [(0.075, 0.026)] * n_sash,
        [hair_blade_profile(14, flat=0.55, ridge=0.08)] * n_sash,
        [i / (n_sash - 1) for i in range(n_sash)],
        cap_start=False, cap_end=False, uv_u_range=(0.72, 0.96), uv_layer=uv_layer,
    )

    rot_bow = Matrix.Identity(3)
    bow_c = Vector((0.0, 0.04, 0.50))

    def plort_bow_b(p_loc):
        return unity_to_blender(bow_c + Vector(p_loc) * 1.45)

    for sx in (-1.0, 1.0):
        add_puffed_bow_wing(
            bm, uv_layer, None, plort_bow_b, rot_bow,
            side_sign=sx, y_tilt=0.25, wing_len=0.14, wing_h=0.075, wing_thick=0.032,
            weight_fn=None, uv_u_range=(0.72, 0.96),
        )

    bm.normal_update()
    return bm


def index_bone_weights(bm, bone_data):
    bm.verts.ensure_lookup_table()
    return {v.index: w for v, w in bone_data.items()}


def export_csm(bm, out_path, bindposes=None, bone_idx_data=None):
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bm.normal_update()

    uv_layer = bm.loops.layers.uv.active

    out_verts = []
    out_norms = []
    out_uvs = []
    out_bw = []
    out_tris = []
    vert_map = {}

    for face in bm.faces:
        face_norm_u = np.array(blender_to_unity_vec(face.normal), dtype=np.float64)
        tri_indices = []
        for loop in face.loops:
            bv = loop.vert
            pos_u = blender_to_unity_vec(bv.co)
            nrm_b = bv.normal if face.smooth else face.normal
            nrm_u = blender_to_unity_vec(nrm_b)
            nlen = math.sqrt(nrm_u[0] ** 2 + nrm_u[1] ** 2 + nrm_u[2] ** 2)
            if nlen > 1e-6:
                nrm_u = (nrm_u[0] / nlen, nrm_u[1] / nlen, nrm_u[2] / nlen)
            else:
                nrm_u = (0.0, 1.0, 0.0)
            uv = tuple(loop[uv_layer].uv) if uv_layer is not None else (0.0, 0.0)

            key = (
                bv.index,
                round(nrm_u[0], 4), round(nrm_u[1], 4), round(nrm_u[2], 4),
                round(uv[0], 4), round(uv[1], 4),
            )
            idx = vert_map.get(key)
            if idx is None:
                idx = len(out_verts)
                vert_map[key] = idx
                out_verts.append(pos_u)
                out_norms.append(nrm_u)
                out_uvs.append((float(uv[0]), float(uv[1])))
                if bindposes is not None and bone_idx_data is not None:
                    wlist = list(bone_idx_data.get(bv.index, [(5, 1.0)]))
                    wlist.sort(key=lambda x: -x[1])
                    wlist = wlist[:4]
                    while len(wlist) < 4:
                        wlist.append((0, 0.0))
                    s = sum(w for _, w in wlist)
                    if s > 1e-6:
                        wlist = [(b, w / s) for b, w in wlist]
                    else:
                        wlist = [(5, 1.0), (0, 0.0), (0, 0.0), (0, 0.0)]
                    out_bw.append(wlist)
            tri_indices.append(idx)

        p0 = np.array(out_verts[tri_indices[0]])
        p1 = np.array(out_verts[tri_indices[1]])
        p2 = np.array(out_verts[tri_indices[2]])
        cr = np.cross(p1 - p0, p2 - p0)
        if np.dot(cr, face_norm_u) < 0:
            tri_indices = [tri_indices[0], tri_indices[2], tri_indices[1]]
        out_tris.extend(tri_indices)

    nv = len(out_verts)
    ni = len(out_tris)
    flags = 1 | 2 | (4 if bindposes is not None else 0)

    with open(out_path, "wb") as f:
        f.write(b"CSM1")
        f.write(struct.pack("<iii", nv, ni, flags))
        for v in out_verts:
            f.write(struct.pack("<3f", *v))
        for n in out_norms:
            f.write(struct.pack("<3f", *n))
        for uv in out_uvs:
            f.write(struct.pack("<2f", *uv))
        if flags & 4:
            for wl in out_bw:
                f.write(struct.pack("<4i", *[b for b, _ in wl]))
                f.write(struct.pack("<4f", *[w for _, w in wl]))
        f.write(struct.pack(f"<{ni}i", *out_tris))
        nbp = len(bindposes) if bindposes is not None else 0
        f.write(struct.pack("<i", nbp))
        if bindposes is not None:
            for mat in bindposes:
                f.write(struct.pack("<16f", *mat))

    xs = [v[0] for v in out_verts]
    ys = [v[1] for v in out_verts]
    zs = [v[2] for v in out_verts]
    print(
        f"Exported {os.path.basename(out_path)}: nv={nv}, tris={ni//3}, flags={flags}, nbp={nbp}, "
        f"x=[{min(xs):.3f},{max(xs):.3f}] y=[{min(ys):.3f},{max(ys):.3f}] z=[{min(zs):.3f},{max(zs):.3f}]"
    )


def bmesh_to_obj_split_gold(bm, name, base_color, gold_color=None, metallic=0.0, roughness=0.36):
    """Create preview object, coloring UV quadrant u>0.75, v>0.75 in metallic gold so hairpins & heart bell stand out in QA!"""
    mesh = bpy.data.meshes.new(name)
    bm_copy = bm.copy()
    uv_layer = bm_copy.loops.layers.uv.active
    if gold_color is not None and uv_layer is not None:
        for f in bm_copy.faces:
            avg_u = sum(l[uv_layer].uv[0] for l in f.loops) / len(f.loops)
            avg_v = sum(l[uv_layer].uv[1] for l in f.loops) / len(f.loops)
            f.material_index = 1 if (avg_u > 0.75 and avg_v > 0.75) else 0
    bm_copy.to_mesh(mesh)
    bm_copy.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    mat0 = bpy.data.materials.new(name + "_Mat0")
    bsdf0 = mat0.node_tree.nodes.get("Principled BSDF")
    bsdf0.inputs["Base Color"].default_value = (*base_color, 1.0)
    bsdf0.inputs["Metallic"].default_value = metallic
    bsdf0.inputs["Roughness"].default_value = roughness
    mat0.use_backface_culling = True
    obj.data.materials.append(mat0)

    if gold_color is not None:
        mat1 = bpy.data.materials.new(name + "_Gold")
        bsdf1 = mat1.node_tree.nodes.get("Principled BSDF")
        bsdf1.inputs["Base Color"].default_value = (*gold_color, 1.0)
        bsdf1.inputs["Metallic"].default_value = 0.85
        bsdf1.inputs["Roughness"].default_value = 0.18
        mat1.use_backface_culling = True
        obj.data.materials.append(mat1)

    return obj


def build_ref_slime_bmesh(ref_verts, ref_tris):
    bm = bmesh.new()
    bverts = [bm.verts.new(unity_to_blender(v)) for v in ref_verts]
    for k in range(0, len(ref_tris), 3):
        v0, v1, v2 = bverts[ref_tris[k]], bverts[ref_tris[k + 1]], bverts[ref_tris[k + 2]]
        try:
            f = bm.faces.new((v0, v1, v2))
            f.smooth = True
        except ValueError:
            pass
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def _ray_tri_radii(origin, dirs, verts, tris):
    """Exact ray-triangle intersection distances from origin along unit dirs against (verts, tris)."""
    v0 = verts[tris[:, 0]]
    v1 = verts[tris[:, 1]]
    v2 = verts[tris[:, 2]]
    e1 = v1 - v0
    e2 = v2 - v0
    out_r = np.zeros(len(dirs), dtype=np.float64)
    for i, d in enumerate(dirs):
        h = np.cross(d[None, :], e2)
        a = np.einsum("ij,ij->i", e1, h)
        mask = np.abs(a) > 1e-8
        f_inv = np.zeros_like(a)
        f_inv[mask] = 1.0 / a[mask]
        s = origin[None, :] - v0
        u = f_inv * np.einsum("ij,ij->i", s, h)
        mask &= (u >= -1e-5) & (u <= 1.0 + 1e-5)
        q = np.cross(s, e1)
        v = f_inv * np.einsum("j,ij->i", d, q)
        mask &= (v >= -1e-5) & (u + v <= 1.0 + 1e-5)
        t = f_inv * np.einsum("ij,ij->i", e2, q)
        mask &= (t > 0.0)
        out_r[i] = float(np.max(t[mask])) if np.any(mask) else 0.0
    return out_r


def get_pulsation_deltas():
    """Pulsation deformation test: bone 5 (0, -0.06, 0), bones 0/1/3/4 +0.045 radially outward
    (with child curl/ahoge proxy bones 6/7/8 inheriting their parent jiggle bone translation)."""
    return np.array([
        [-0.045,  0.000,  0.000],  # 0: JIGGLE_RIGHT (-X)
        [ 0.000,  0.000, -0.045],  # 1: JIGGLE_FRONT (-Z)
        [ 0.000,  0.000,  0.000],  # 2: JIGGLE_BOTTOM (-Y)
        [+0.045,  0.000,  0.000],  # 3: JIGGLE_LEFT (+X)
        [ 0.000,  0.000, +0.045],  # 4: JIGGLE_BACK (+Z)
        [ 0.000, -0.060,  0.000],  # 5: JIGGLE_TOP (+Y)
        [-0.045,  0.000,  0.000],  # 6: -X curl proxy (parent bone 0)
        [+0.045,  0.000,  0.000],  # 7: +X curl proxy (parent bone 3)
        [ 0.000, -0.060,  0.000],  # 8: ahoge proxy (parent bone 5)
    ], dtype=np.float64)


def verify_pulsation_clearance(bm_hair, bw_hair_idx, qa_groups, ref_verts_u, ref_tris, ref_bidx, ref_bw):
    """Automated rest + pulsation deformation check verifying 0 visible crown/bang/hime penetrations!"""
    deltas = get_pulsation_deltas()
    tris_arr = np.array(ref_tris, dtype=np.int32).reshape(-1, 3)
    ref_rest = ref_verts_u.astype(np.float64)
    ref_def = ref_rest.copy()
    for s in range(4):
        bi = ref_bidx[:, s]
        w = ref_bw[:, s][:, None]
        ref_def += w * deltas[bi]

    bm_hair.verts.ensure_lookup_table()
    n_hv = len(bm_hair.verts)
    hair_rest = np.zeros((n_hv, 3), dtype=np.float64)
    hair_def = np.zeros((n_hv, 3), dtype=np.float64)

    for v in bm_hair.verts:
        pu = np.array(blender_to_unity_vec(v.co), dtype=np.float64)
        wlist = list(bw_hair_idx.get(v.index, [(5, 1.0)]))
        wlist.sort(key=lambda x: -x[1])
        wlist = wlist[:4]
        ws = sum(w for _, w in wlist)
        if ws > 1e-6:
            wlist = [(b, w / ws) for b, w in wlist]
        else:
            wlist = [(5, 1.0)]
        dp = np.zeros(3, dtype=np.float64)
        for b, w in wlist:
            dp += w * deltas[b]
        hair_rest[v.index] = pu
        hair_def[v.index] = pu + dp

    origin_rest = np.array([0.0, 0.500, 0.0], dtype=np.float64)
    origin_def = np.array([0.0, 0.480, 0.0], dtype=np.float64)

    for gname in ("crown_vis", "bangs", "hime"):
        idxs = np.array(qa_groups[gname], dtype=np.int32)
        pts_r = hair_rest[idxs]
        rel_r = pts_r - origin_rest[None, :]
        rad_r = np.linalg.norm(rel_r, axis=1)
        dir_r = rel_r / np.maximum(1e-8, rad_r[:, None])
        body_r = _ray_tri_radii(origin_rest, dir_r, ref_rest, tris_arr)
        clr_r = (rad_r - body_r) * 1000.0
        pen_r = int(np.sum(clr_r <= 0.0))

        pts_d = hair_def[idxs]
        rel_d = pts_d - origin_def[None, :]
        rad_d = np.linalg.norm(rel_d, axis=1)
        dir_d = rel_d / np.maximum(1e-8, rad_d[:, None])
        body_d = _ray_tri_radii(origin_def, dir_d, ref_def, tris_arr)
        clr_d = (rad_d - body_d) * 1000.0
        pen_d = int(np.sum(clr_d <= 0.0))

        print(
            f"[Pulsation QA] {gname} (n={len(idxs)}): "
            f"rest_min={clr_r.min():+.2f}mm (pen={pen_r}) | "
            f"pulsation_min={clr_d.min():+.2f}mm (pen={pen_d})"
        )
        if gname in ("crown_vis", "bangs") and (pen_r > 0 or pen_d > 0):
            raise RuntimeError(f"Pulsation QA FAILED for {gname}: rest_pen={pen_r}, pulsation_pen={pen_d}")

    # Also check face centroids of all visible crown & bang faces so triangle chords never clip either!
    vis_set = set(qa_groups["crown_vis"]) | set(qa_groups["bangs"])
    fc_rest, fc_def = [], []
    for f in bm_hair.faces:
        vidxs = [v.index for v in f.verts]
        if all(vi in vis_set for vi in vidxs):
            fc_rest.append(np.mean(hair_rest[vidxs], axis=0))
            fc_def.append(np.mean(hair_def[vidxs], axis=0))
    fc_rest = np.array(fc_rest, dtype=np.float64)
    fc_def = np.array(fc_def, dtype=np.float64)
    rel_fr = fc_rest - origin_rest[None, :]
    rad_fr = np.linalg.norm(rel_fr, axis=1)
    clr_fr = (rad_fr - _ray_tri_radii(origin_rest, rel_fr / np.maximum(1e-8, rad_fr[:, None]), ref_rest, tris_arr)) * 1000.0
    rel_fd = fc_def - origin_def[None, :]
    rad_fd = np.linalg.norm(rel_fd, axis=1)
    clr_fd = (rad_fd - _ray_tri_radii(origin_def, rel_fd / np.maximum(1e-8, rad_fd[:, None]), ref_def, tris_arr)) * 1000.0
    pen_fr = int(np.sum(clr_fr <= 0.0))
    pen_fd = int(np.sum(clr_fd <= 0.0))
    print(
        f"[Pulsation QA] crown+bang_faces (n={len(fc_rest)}): "
        f"rest_min={clr_fr.min():+.2f}mm (pen={pen_fr}) | "
        f"pulsation_min={clr_fd.min():+.2f}mm (pen={pen_fd})"
    )
    if pen_fr > 0 or pen_fd > 0:
        raise RuntimeError(f"Pulsation Face-Centroid QA FAILED: rest_pen={pen_fr}, pulsation_pen={pen_fd}")


def deform_bmesh_pulsation(bm_src, bw_idx=None, ref_bidx=None, ref_bw=None):
    """Return a deformed copy of bm_src in the extreme pulsating squash pose for visual preview verification."""
    deltas = get_pulsation_deltas()
    bm_d = bm_src.copy()
    bm_d.verts.ensure_lookup_table()
    for v in bm_d.verts:
        pu = np.array(blender_to_unity_vec(v.co), dtype=np.float64)
        dp = np.zeros(3, dtype=np.float64)
        if bw_idx is not None:
            wlist = list(bw_idx.get(v.index, [(5, 1.0)]))
            wlist.sort(key=lambda x: -x[1])
            wlist = wlist[:4]
            ws = sum(w for _, w in wlist)
            if ws > 1e-6:
                for b, w in wlist:
                    dp += (w / ws) * deltas[b]
            else:
                dp += deltas[5]
        elif ref_bidx is not None and ref_bw is not None:
            for s in range(4):
                dp += float(ref_bw[v.index, s]) * deltas[int(ref_bidx[v.index, s])]
        v.co = unity_to_blender(pu + dp)
    bm_d.normal_update()
    return bm_d


def render_preview(bm_ref, bm_hair, bm_rib, bm_plort, bm_ref_def=None, bm_hair_def=None, bm_rib_def=None):
    clear_scene()
    scene = bpy.context.scene
    engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x = 2240
    scene.render.resolution_y = 680
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("Studio")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.12, 0.12, 0.16, 1.0)
    bg.inputs["Strength"].default_value = 0.95

    # Thin floor plane at z=0.00 (Unity y=0.00) so we visually verify Sailor choker bow & drill curls NEVER clip floor!
    bpy.ops.mesh.primitive_plane_add(size=12.0, location=(0.5, 0.0, 0.0))
    fl = bpy.context.active_object
    fl.scale = (1.3, 0.25, 1.0)
    fl_mat = bpy.data.materials.new("FloorMat")
    fl_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.18, 0.17, 0.23, 1.0)
    fl_mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.65
    fl.data.materials.append(fl_mat)

    def make_ref_slime(offset_x, rot_z_deg, name_sfx, b_ref=bm_ref, b_hair=bm_hair, b_rib=bm_rib, eye_z=0.535, eye_y=-0.442):
        rig = bpy.data.objects.new("Rig_" + name_sfx, None)
        bpy.context.collection.objects.link(rig)
        rig.location = (offset_x, 0.0, 0.0)
        rig.rotation_euler = (0.0, 0.0, math.radians(rot_z_deg))

        sph = bmesh_to_obj_split_gold(b_ref, "RefBody_" + name_sfx, (1.0, 0.56, 0.74), roughness=0.28)
        sph.parent = rig

        eye_mat = bpy.data.materials.new("EyeMat_" + name_sfx)
        eye_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.20, 0.03, 0.11, 1.0)
        for ex in (-0.20, 0.20):
            bpy.ops.mesh.primitive_uv_sphere_add(segments=14, ring_count=10, radius=0.048, location=(0, 0, 0))
            eo = bpy.context.active_object
            eo.data.materials.append(eye_mat)
            eo.parent = rig
            eo.location = (ex, eye_y, eye_z)

        hair_o = bmesh_to_obj_split_gold(b_hair, "Hair_" + name_sfx, (0.95, 0.29, 0.55), roughness=0.33)
        rib_o = bmesh_to_obj_split_gold(b_rib, "Rib_" + name_sfx, (0.80, 0.05, 0.18), gold_color=(1.0, 0.78, 0.18), roughness=0.36)
        hair_o.parent = rig
        rib_o.parent = rig

    make_ref_slime(-3.85, 0.0, "Front")
    make_ref_slime(-2.20, -36.0, "ThreeQuarter")
    make_ref_slime(-0.58, -90.0, "Side")
    make_ref_slime(1.02, 180.0, "Back")
    if bm_ref_def is not None and bm_hair_def is not None and bm_rib_def is not None:
        make_ref_slime(2.68, -28.0, "PulsatingSquash", b_ref=bm_ref_def, b_hair=bm_hair_def, b_rib=bm_rib_def, eye_z=0.515, eye_y=-0.472)

    for px, prot, psfx in [(4.05, -20.0, "Plort34"), (4.92, 0.0, "PlortFront")]:
        p_o = bmesh_to_obj_split_gold(bm_plort, psfx, (1.0, 0.32, 0.58), metallic=0.08, roughness=0.14)
        p_o.scale = (0.48, 0.48, 0.48)
        p_o.location = (px, 0.0, 0.54)
        p_o.rotation_euler = (0.0, 0.0, math.radians(prot))

    for lname, loc, rot, energy in [
        ("KeyLight", (1.5, -5.5, 3.8), (56, 0, 14), 390.0),
        ("FillLight", (-3.5, -4.5, 2.0), (68, 0, -35), 170.0),
        ("RimLight", (0.0, 4.5, 3.2), (-50, 0, 180), 250.0),
    ]:
        ld = bpy.data.lights.new(lname, type="AREA")
        ld.energy = energy
        ld.size = 4.5
        lo = bpy.data.objects.new(lname, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot)
        bpy.context.collection.objects.link(lo)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 10.6
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0.48, -5.5, 0.63)
    cam.rotation_euler = (math.radians(87.5), 0.0, 0.0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.filepath = PREVIEW_PATH
    bpy.ops.render.render(write_still=True)
    print("Rendered v3.0 preview:", PREVIEW_PATH)


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    clear_scene()
    ref_verts_u, ref_tris, ref_bidx, ref_bw, bindposes = read_csm_full(REF_CSM)
    bm_ref = build_ref_slime_bmesh(ref_verts_u, ref_tris)

    bm_hair, bw_hair, qa_groups = build_twintails(ref_verts_u, ref_bidx, ref_bw)
    bw_hair_idx = index_bone_weights(bm_hair, bw_hair)
    verify_pulsation_clearance(bm_hair, bw_hair_idx, qa_groups, ref_verts_u, ref_tris, ref_bidx, ref_bw)
    hair_bindposes = bindposes + [bindposes[0], bindposes[3], bindposes[5]]
    export_csm(bm_hair.copy(), os.path.join(ASSETS_DIR, "tsundere_twintails.csm"), bindposes=hair_bindposes, bone_idx_data=bw_hair_idx)

    bm_rib, bw_rib = build_ribbons(ref_verts_u, ref_bidx, ref_bw)
    bw_rib_idx = index_bone_weights(bm_rib, bw_rib)
    export_csm(bm_rib.copy(), os.path.join(ASSETS_DIR, "tsundere_ribbons.csm"), bindposes=bindposes, bone_idx_data=bw_rib_idx)

    bm_plort = build_plort()
    plort_path = os.path.join(ASSETS_DIR, "tsundere_plort.csm")
    if not os.path.exists(plort_path):
        export_csm(bm_plort.copy(), plort_path, bindposes=None, bone_idx_data=None)

    bm_ref_def = deform_bmesh_pulsation(bm_ref, ref_bidx=ref_bidx, ref_bw=ref_bw)
    bm_hair_def = deform_bmesh_pulsation(bm_hair, bw_idx=bw_hair_idx)
    bm_rib_def = deform_bmesh_pulsation(bm_rib, bw_idx=bw_rib_idx)
    render_preview(bm_ref, bm_hair, bm_rib, bm_plort, bm_ref_def, bm_hair_def, bm_rib_def)


if __name__ == "__main__":
    main()
