import bpy
import bmesh
import math
import os
import struct
import numpy as np
from mathutils import Vector, Matrix, Euler

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
REF_SLIME_CSM = r"D:\SR2ModDev\ClassicSlimes\src\Assets\slime_default.csm"
TEMP_DIR = os.environ.get("TEMP", r"C:\Windows\Temp")
PREVIEW_PATH = os.path.join(TEMP_DIR, "tsundere_emote_props_preview.png")


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def unity_to_blender(v):
    # Unity (X_right, Y_up, Z_depth) -> Blender Z-up (X_right, -Z_depth, Y_up)
    return Vector((float(v[0]), float(-v[2]), float(v[1])))


def blender_to_unity_vec(v):
    # Blender Z-up (bx, by, bz) -> Unity Y-up (bx, bz, -by)
    return (float(v[0]), float(v[2]), float(-v[1]))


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


def add_watertight_lofted_tube(
    bm,
    uv_layer,
    centers_b,
    tangents_b,
    normal_ref_b,
    radii_xy,
    profiles,
    uv_u_range=(0.06, 0.94),
    uv_v_range=(0.06, 0.94),
    tip_extend_start=0.004,
    tip_extend_end=0.004,
):
    """
    Creates a 100% watertight, manifold, shared-vertex closed tube (no duplicate seam vertices
    in bmesh; UV seam lives strictly on face loops so bmesh manifold checks and outward normal
    recalculation succeed with zero boundary edges).
    """
    n_rings = len(centers_b)
    n_seg = len(profiles[0])
    rings = []

    prev_n = normal_ref_b.normalized()
    for i in range(n_rings):
        c = centers_b[i]
        t = tangents_b[i].normalized()
        n = prev_n - t * prev_n.dot(t)
        if n.length < 1e-5:
            alt = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = alt - t * alt.dot(t)
        n.normalize()
        b = t.cross(n).normalized()
        prev_n = n

        rx, ry = radii_xy[i]
        prof = profiles[i]
        ring_verts = []
        for j in range(n_seg):
            px, py = prof[j]
            pos = c + n * (px * rx) + b * (py * ry)
            ring_verts.append(bm.verts.new(pos))
        rings.append(ring_verts)

    def u_at(j):
        return uv_u_range[0] + (uv_u_range[1] - uv_u_range[0]) * (j / float(n_seg))

    def v_at(i):
        tf = i / max(1, n_rings - 1)
        return uv_v_range[0] + (uv_v_range[1] - uv_v_range[0]) * tf

    created_faces = []
    for i in range(n_rings - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        w0 = v_at(i)
        w1 = v_at(i + 1)
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            u0 = u_at(j)
            u1 = u_at(j + 1)
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = True
            for loop, uv in zip(f.loops, [(u0, w0), (u1, w0), (u1, w1), (u0, w1)]):
                loop[uv_layer].uv = uv
            created_faces.append(f)

    # Start cap apex
    c0_pos = centers_b[0] - tangents_b[0].normalized() * tip_extend_start
    v_start = bm.verts.new(c0_pos)
    w_start = uv_v_range[0]
    w_r0 = v_at(0)
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        u0 = u_at(j)
        u1 = u_at(j + 1)
        f = bm.faces.new((rings[0][jn], rings[0][j], v_start))
        f.smooth = True
        for loop, uv in zip(f.loops, [(u1, w_r0), (u0, w_r0), (0.5 * (u0 + u1), w_start)]):
            loop[uv_layer].uv = uv
        created_faces.append(f)

    # End cap apex
    c1_pos = centers_b[-1] + tangents_b[-1].normalized() * tip_extend_end
    v_end = bm.verts.new(c1_pos)
    w_end = uv_v_range[1]
    w_rl = v_at(n_rings - 1)
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        u0 = u_at(j)
        u1 = u_at(j + 1)
        f = bm.faces.new((rings[-1][j], rings[-1][jn], v_end))
        f.smooth = True
        for loop, uv in zip(f.loops, [(u0, w_rl), (u1, w_rl), (0.5 * (u0 + u1), w_end)]):
            loop[uv_layer].uv = uv
        created_faces.append(f)

    return created_faces


def recenter_and_validate_bmesh(bm, name, target_radius=None):
    """
    Recenters mesh bounding-box origin to (0,0,0), optionally normalizes max radius,
    enforces 100% outward normals via bmesh recalc + positive signed volume check per island,
    and asserts 0 non-manifold edges.
    """
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    # Check manifoldness BEFORE triangulation
    non_manifold = [e for e in bm.edges if not e.is_manifold]
    if non_manifold:
        raise RuntimeError(f"{name}: found {len(non_manifold)} non-manifold edges!")

    # Recenter bounding box in Unity space (equivalent to Blender space)
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    center = Vector((0.5 * (min(xs) + max(xs)), 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs))))
    for v in bm.verts:
        v.co -= center

    if target_radius is not None:
        cur_r = max(v.co.length for v in bm.verts)
        if cur_r > 1e-6:
            scale = target_radius / cur_r
            for v in bm.verts:
                v.co *= scale

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    # Verify positive signed volume on every connected face component
    visited = set()
    for f in bm.faces:
        if f.index in visited:
            continue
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
        # Signed volume of closed triangulated component
        vol6 = 0.0
        for cf in comp:
            loops = cf.loops
            p0 = loops[0].vert.co
            for k in range(1, len(loops) - 1):
                p1 = loops[k].vert.co
                p2 = loops[k + 1].vert.co
                vol6 += p0.dot(p1.cross(p2))
        if vol6 < 0.0:
            for cf in comp:
                cf.normal_flip()

    bm.normal_update()
    max_r = max(v.co.length for v in bm.verts)
    print(f"Validated {name}: verts={len(bm.verts)}, faces={len(bm.faces)}, non_manifold=0, max_r={max_r:.4f}m")
    return bm


def superellipse_profile(n_seg=20, power=1.55, ridge=0.10):
    """Puffed anime comic-bevel cross section: smooth rounded cushion with subtle front/back sheen ridge."""
    pts = []
    exp = 2.0 / power
    for j in range(n_seg):
        a = 2.0 * math.pi * (j / n_seg)
        ca, sa = math.cos(a), math.sin(a)
        x = math.copysign(abs(ca) ** exp, ca)
        y = math.copysign(abs(sa) ** exp, sa)
        # Subtle anime comic ridge along front/back (y axis of profile)
        y *= (1.0 + ridge * (sa * sa))
        pts.append((x, y))
    return pts


def build_prop_anger():
    """
    tsundere_prop_anger.csm:
    3D puffed anime 4-arc cross-vein anger mark (💢), origin-centered, radius ~0.20 m.
    Four crisp separated curved L/C-arcs in the 4 quadrants with dramatic swollen inner elbows
    and tapered comic points so the cross gap reads unmistakably at any distance.
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    prof = superellipse_profile(n_seg=20, power=1.45, ridge=0.14)
    n_samp = 28

    # Slight 6-degree dynamic manga tilt so the cross-vein feels lively and energetic!
    tilt = math.radians(6.0)
    ct, st = math.cos(tilt), math.sin(tilt)

    def rot_xy(x, y, z):
        return Vector((x * ct - y * st, x * st + y * ct, z))

    quadrants = [
        (+1.0, +1.0, (0.06, 0.46), (0.54, 0.94)),
        (-1.0, +1.0, (0.54, 0.94), (0.54, 0.94)),
        (-1.0, -1.0, (0.54, 0.94), (0.06, 0.46)),
        (+1.0, -1.0, (0.06, 0.46), (0.06, 0.46)),
    ]

    for sx, sy, u_rng, v_rng in quadrants:
        # Classic manga 💢 quadrant vein: tapers out along +Y arm, bows tightly inward at 45 deg elbow, tapers out along +X arm
        ctrl_u = [
            rot_xy(sx * 0.056, sy * 0.194, 0.0),
            rot_xy(sx * 0.054, sy * 0.132, 0.0),
            rot_xy(sx * 0.068, sy * 0.068, 0.0),  # swollen inner vein elbow
            rot_xy(sx * 0.132, sy * 0.054, 0.0),
            rot_xy(sx * 0.194, sy * 0.056, 0.0),
        ]
        centers_u, tans_u = eval_catmull_rom(ctrl_u, n_samp)
        centers_b = [unity_to_blender(p) for p in centers_u]
        tans_b = [unity_to_blender(t).normalized() for t in tans_u]

        radii = []
        profs = []
        for i in range(n_samp):
            tf = i / (n_samp - 1)
            # Envelope: fine comic point at both ends (tf=0, tf=1), bold puffed vein swell at elbow (tf=0.5)
            end_env = math.sin(math.pi * tf) ** 0.72
            elbow_boost = 1.0 + 0.36 * math.exp(-((tf - 0.5) / 0.22) ** 2)
            r_inplane = max(0.0045, 0.0225 * end_env * elbow_boost)
            r_depth = max(0.0050, 0.0285 * end_env * elbow_boost)
            radii.append((r_inplane, r_depth))
            profs.append(prof)

        # Reference normal along Blender +Y (Unity -Z, perpendicular to XY plane) so rx is in-plane and ry is Z-depth!
        add_watertight_lofted_tube(
            bm,
            uv_layer,
            centers_b,
            tans_b,
            Vector((0.0, 1.0, 0.0)),
            radii,
            profs,
            uv_u_range=u_rng,
            uv_v_range=v_rng,
            tip_extend_start=0.006,
            tip_extend_end=0.006,
        )

    return recenter_and_validate_bmesh(bm, "tsundere_prop_anger", target_radius=0.200)


def build_prop_heart():
    """
    tsundere_prop_heart.csm:
    Plump beveled glossy 3D anime heart, origin-centered, radius ~0.190 m.
    Uniform arc-length resampled heart contour lofted from front cushion peak (-Z) across a
    superellipsoid glossy bevel rim (Z=0) to back cushion peak (+Z) with plush upper lobe fullness.
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Sample dense smooth anime heart contour and resample to uniform arc length (zero cleft bunching!)
    n_dense = 1024
    dense_pts = []
    for k in range(n_dense):
        th = 2.0 * math.pi * (k / n_dense)
        # Classic heart curve softened slightly at top cleft & bottom tip for plump anime appeal
        hx = 16.0 * (math.sin(th) ** 3)
        hy = 13.0 * math.cos(th) - 4.7 * math.cos(2.0 * th) - 1.85 * math.cos(3.0 * th) - 0.75 * math.cos(4.0 * th)
        dense_pts.append(Vector((hx, hy)))

    cum_len = [0.0]
    for k in range(n_dense):
        nxt = dense_pts[(k + 1) % n_dense]
        cum_len.append(cum_len[-1] + (nxt - dense_pts[k]).length)
    total_len = cum_len[-1]

    n_lon = 64
    contour = []
    idx_d = 0
    for j in range(n_lon):
        target_s = total_len * (j / n_lon)
        while idx_d + 1 < n_dense and cum_len[idx_d + 1] < target_s:
            idx_d += 1
        seg_l = max(1e-8, cum_len[idx_d + 1] - cum_len[idx_d])
        frac = (target_s - cum_len[idx_d]) / seg_l
        p = dense_pts[idx_d].lerp(dense_pts[(idx_d + 1) % n_dense], frac)
        contour.append((p, j / n_lon))

    # Normalize 2D contour around visual interior centroid (0, -1.2) so radial rays never cross boundary
    interior_c = Vector((0.0, -1.2))
    contour_rel = [p - interior_c for p, _ in contour]

    # Scale XY so half-extent is ~0.185 m
    xy_scale = 0.0112
    z_half = 0.086

    # Latitude rings from front cushion pole (phi=0, Unity -Z) to back cushion pole (phi=pi, Unity +Z)
    # Using strictly convex superellipsoid dome z_dome(s) = (1 - s^2.25)^0.56 so dz/ds = 0 at s=0 (ZERO center dimple!)
    # and tapering Z thickness smoothly toward the sharp bottom heart point so 3/4 view has zero bottom bulge!
    n_lat = 28  # excluding the 2 poles
    v_front = bm.verts.new(unity_to_blender((0.0, 0.015, -z_half)))
    v_back = bm.verts.new(unity_to_blender((0.0, 0.015, +z_half)))

    min_rel_y = min(p.y for p in contour_rel)
    max_rel_y = max(p.y for p in contour_rel)

    lat_rings = []
    for i in range(1, n_lat + 1):
        phi = math.pi * (i / (n_lat + 1))
        sin_p = math.sin(phi)
        cos_p = math.cos(phi)
        z_sign = -1.0 if cos_p >= 0.0 else 1.0

        # Radial coordinate s in (0..1], strictly monotonic convex cushion dome z_dome in [0..1)
        s = sin_p ** 0.82
        z_dome = max(0.0, 1.0 - (s ** 2.25)) ** 0.56

        ring = []
        for j in range(n_lon):
            rel = contour_rel[j]
            # Normalized vertical position along heart [0 at bottom tip .. 1 at upper lobes]
            yn = (rel.y - min_rel_y) / max(1e-6, max_rel_y - min_rel_y)
            yn_smooth = yn * yn * (3.0 - 2.0 * yn)
            # Taper Z thickness toward the pointed bottom tip, blending smoothly to 1.0 at pole (s=0)
            rim_z_taper = 0.46 + 0.54 * yn_smooth
            eff_z_taper = 1.0 - (s ** 1.6) * (1.0 - rim_z_taper)

            ux = rel.x * xy_scale * s
            uy = 0.015 * (1.0 - s * s) + rel.y * xy_scale * s
            uz = z_sign * z_half * z_dome * eff_z_taper
            ring.append(bm.verts.new(unity_to_blender((ux, uy, uz))))
        lat_rings.append(ring)

    def heart_uv(vert, back_side=False):
        pu = blender_to_unity_vec(vert.co)
        # Front maps to left UV half [0.05..0.48], Back maps to right UV half [0.52..0.95] -> zero UV overlap!
        u_center = 0.735 if back_side else 0.265
        u = u_center + pu[0] * 1.05
        v = 0.50 + pu[1] * 2.15
        return (max(0.04, min(0.96, u)), max(0.04, min(0.96, v)))

    # Front pole cap
    for j in range(n_lon):
        jn = (j + 1) % n_lon
        f = bm.faces.new((v_front, lat_rings[0][jn], lat_rings[0][j]))
        f.smooth = True
        for loop in f.loops:
            loop[uv_layer].uv = heart_uv(loop.vert, back_side=False)

    # Quad bands across beveled rim
    mid_idx = n_lat // 2
    for i in range(n_lat - 1):
        r0 = lat_rings[i]
        r1 = lat_rings[i + 1]
        is_back = i >= mid_idx
        for j in range(n_lon):
            jn = (j + 1) % n_lon
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = True
            for loop in f.loops:
                loop[uv_layer].uv = heart_uv(loop.vert, back_side=is_back)

    # Back pole cap
    for j in range(n_lon):
        jn = (j + 1) % n_lon
        f = bm.faces.new((v_back, lat_rings[-1][j], lat_rings[-1][jn]))
        f.smooth = True
        for loop in f.loops:
            loop[uv_layer].uv = heart_uv(loop.vert, back_side=True)

    return recenter_and_validate_bmesh(bm, "tsundere_prop_heart", target_radius=0.190)


def add_tilted_ellipsoid(bm, uv_layer, center_u, radii_u, tilt_z_deg, uv_box):
    """Adds a watertight smooth 3D tilted ellipsoid notehead."""
    n_lat = 18
    n_lon = 28
    rot = Euler((0.0, 0.0, math.radians(tilt_z_deg)), "XYZ").to_matrix()

    def pt_b(lx, ly, lz):
        p_u = center_u + (rot @ Vector((lx * radii_u[0], ly * radii_u[1], lz * radii_u[2])))
        return unity_to_blender(p_u)

    v_bot = bm.verts.new(pt_b(0.0, -1.0, 0.0))
    v_top = bm.verts.new(pt_b(0.0, +1.0, 0.0))

    rings = []
    for i in range(1, n_lat):
        th = math.pi * (i / n_lat)
        sy = -math.cos(th)
        sr = math.sin(th)
        ring = []
        for j in range(n_lon):
            ph = 2.0 * math.pi * (j / n_lon)
            ring.append(bm.verts.new(pt_b(sr * math.cos(ph), sy, sr * math.sin(ph))))
        rings.append(ring)

    u0, u1, w0, w1 = uv_box

    def uv_at(j_idx, lat_f):
        return (u0 + (u1 - u0) * (j_idx / float(n_lon)), w0 + (w1 - w0) * lat_f)

    for j in range(n_lon):
        jn = (j + 1) % n_lon
        f = bm.faces.new((v_bot, rings[0][jn], rings[0][j]))
        f.smooth = True
        for loop, uv in zip(f.loops, [uv_at(j + 0.5, 0.0), uv_at(j + 1, 1.0 / n_lat), uv_at(j, 1.0 / n_lat)]):
            loop[uv_layer].uv = uv

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        lf0, lf1 = (i + 1) / float(n_lat), (i + 2) / float(n_lat)
        for j in range(n_lon):
            jn = (j + 1) % n_lon
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = True
            for loop, uv in zip(f.loops, [uv_at(j, lf0), uv_at(j + 1, lf0), uv_at(j + 1, lf1), uv_at(j, lf1)]):
                loop[uv_layer].uv = uv

    lf_last = (n_lat - 1) / float(n_lat)
    for j in range(n_lon):
        jn = (j + 1) % n_lon
        f = bm.faces.new((v_top, rings[-1][j], rings[-1][jn]))
        f.smooth = True
        for loop, uv in zip(f.loops, [uv_at(j + 0.5, 1.0), uv_at(j, lf_last), uv_at(j + 1, lf_last)]):
            loop[uv_layer].uv = uv


def build_prop_note():
    """
    tsundere_prop_note.csm:
    Sculpted 3D beamed eighth musical note (♫), origin-centered, radius ~0.205 m.
    Two plump tilted oval noteheads, two beveled vertical stems, and a bold arched anime top beam.
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # 1. Two plump tilted oval noteheads (classic +24 deg engraving tilt)
    add_tilted_ellipsoid(
        bm, uv_layer,
        center_u=Vector((-0.102, -0.112, 0.0)),
        radii_u=(0.064, 0.047, 0.045),
        tilt_z_deg=24.0,
        uv_box=(0.05, 0.46, 0.05, 0.45),
    )
    add_tilted_ellipsoid(
        bm, uv_layer,
        center_u=Vector((+0.076, -0.074, 0.0)),
        radii_u=(0.064, 0.047, 0.045),
        tilt_z_deg=24.0,
        uv_box=(0.54, 0.95, 0.05, 0.45),
    )

    # 2. Two sleek rounded beveled stems anchored deep inside noteheads and terminating flush inside top beam spine
    stem_prof = superellipse_profile(n_seg=18, power=1.55, ridge=0.06)
    stem_specs = [
        (Vector((-0.052, -0.104, 0.0)), Vector((-0.052, +0.116, 0.0)), (0.06, 0.24)),
        (Vector((+0.126, -0.066, 0.0)), Vector((+0.126, +0.156, 0.0)), (0.28, 0.46)),
    ]
    for p_bot, p_top, u_rng in stem_specs:
        n_s = 14
        pts_u = [p_bot.lerp(p_top, i / (n_s - 1)) for i in range(n_s)]
        c_b = [unity_to_blender(p) for p in pts_u]
        t_b = [unity_to_blender(Vector((0.0, 1.0, 0.0))).normalized() for _ in range(n_s)]
        radii = []
        for i in range(n_s):
            tf = i / (n_s - 1)
            cap_f = min(1.0, min(tf, 1.0 - tf) / 0.08) ** 0.45 if min(tf, 1.0 - tf) < 0.08 else 1.0
            r = max(0.008, 0.0185 * cap_f)
            radii.append((r, r * 1.12))
        add_watertight_lofted_tube(
            bm, uv_layer, c_b, t_b,
            Vector((0.0, 1.0, 0.0)),
            radii,
            [stem_prof] * n_s,
            uv_u_range=u_rng,
            uv_v_range=(0.50, 0.94),
            tip_extend_start=0.002,
            tip_extend_end=0.002,
        )

    # 3. Bold sculpted arched anime top beam enveloping both stem tops with seamless flush corners
    beam_prof = superellipse_profile(n_seg=22, power=1.80, ridge=0.10)
    beam_ctrl_u = [
        Vector((-0.066, +0.115, 0.0)),
        Vector((-0.005, +0.134, 0.0)),
        Vector((+0.068, +0.151, 0.0)),
        Vector((+0.140, +0.159, 0.0)),
    ]
    n_b = 24
    bc_u, bt_u = eval_catmull_rom(beam_ctrl_u, n_b)
    bc_b = [unity_to_blender(p) for p in bc_u]
    bt_b = [unity_to_blender(t).normalized() for t in bt_u]
    b_radii = []
    for i in range(n_b):
        tf = i / (n_b - 1)
        end_round = min(1.0, min(tf, 1.0 - tf) / 0.10) ** 0.50 if min(tf, 1.0 - tf) < 0.10 else 1.0
        h_r = max(0.010, 0.0275 * end_round)
        z_r = max(0.010, 0.0255 * end_round)
        b_radii.append((h_r, z_r))

    # Reference normal in Blender +Y (Unity -Z) -> profile X is vertical beam thickness, profile Y is Z depth?
    # Wait: along beam tangent (~+X), normal_ref=(0, 0, 1) in Blender (= Unity +Y) puts rx along vertical +Y and ry along depth Z!
    add_watertight_lofted_tube(
        bm, uv_layer, bc_b, bt_b,
        Vector((0.0, 0.0, 1.0)),
        b_radii,
        [beam_prof] * n_b,
        uv_u_range=(0.52, 0.94),
        uv_v_range=(0.52, 0.94),
        tip_extend_start=0.004,
        tip_extend_end=0.004,
    )

    return recenter_and_validate_bmesh(bm, "tsundere_prop_note", target_radius=0.205)


def build_prop_sweat():
    """
    tsundere_prop_sweat.csm:
    Sculpted 3D anime teardrop / sweatdrop (💧), origin-centered, radius ~0.188 m.
    Hemispherical glossy lower droplet belly tapering smoothly with a subtle organic anime flick
    at the top apex, 100% watertight manifold with poles.
    """
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    n_lat = 30
    n_lon = 36

    r_bulb_x = 0.116
    r_bulb_z = 0.096
    h_half = 0.188

    def sweat_ring_params(theta):
        # theta = 0: spherical bottom pole; theta = pi: fine tapered top apex
        u = theta / math.pi
        # Vertical position: smooth spherical bottom -> elongated graceful upper taper
        y_u = -h_half * math.cos(theta) + 0.020 * math.sin(theta) * (u ** 1.4)
        # Radius: behaves like sin(theta) at theta->0 (true round hemisphere!), pinches smoothly as theta->pi
        taper = math.cos(theta * 0.5) ** 1.28
        rx = r_bulb_x * math.sin(theta) * taper * 1.32
        rz = r_bulb_z * math.sin(theta) * taper * 1.32
        # Subtle anime flick at the upper tip so it feels hand-drawn rather than rigid lathe
        flick_x = 0.018 * (u ** 3.2)
        return y_u, rx, rz, flick_x

    y_bot, _, _, fx_bot = sweat_ring_params(0.0)
    y_top, _, _, fx_top = sweat_ring_params(math.pi)
    v_bot = bm.verts.new(unity_to_blender((fx_bot, y_bot, 0.0)))
    v_top = bm.verts.new(unity_to_blender((fx_top, y_top + 0.004, 0.0)))

    rings = []
    for i in range(1, n_lat):
        theta = math.pi * (i / n_lat)
        y_u, rx, rz, fx = sweat_ring_params(theta)
        ring = []
        for j in range(n_lon):
            ph = 2.0 * math.pi * (j / n_lon)
            px = fx + rx * math.cos(ph)
            pz = rz * math.sin(ph)
            ring.append(bm.verts.new(unity_to_blender((px, y_u, pz))))
        rings.append(ring)

    def uv_at(j_idx, lat_f):
        return (0.05 + 0.90 * (j_idx / float(n_lon)), 0.05 + 0.90 * lat_f)

    # Bottom cap
    for j in range(n_lon):
        jn = (j + 1) % n_lon
        f = bm.faces.new((v_bot, rings[0][jn], rings[0][j]))
        f.smooth = True
        for loop, uv in zip(f.loops, [uv_at(j + 0.5, 0.0), uv_at(j + 1, 1.0 / n_lat), uv_at(j, 1.0 / n_lat)]):
            loop[uv_layer].uv = uv

    # Body quads
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        lf0, lf1 = (i + 1) / float(n_lat), (i + 2) / float(n_lat)
        for j in range(n_lon):
            jn = (j + 1) % n_lon
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            f.smooth = True
            for loop, uv in zip(f.loops, [uv_at(j, lf0), uv_at(j + 1, lf0), uv_at(j + 1, lf1), uv_at(j, lf1)]):
                loop[uv_layer].uv = uv

    # Top apex cap
    lf_last = (n_lat - 1) / float(n_lat)
    for j in range(n_lon):
        jn = (j + 1) % n_lon
        f = bm.faces.new((v_top, rings[-1][j], rings[-1][jn]))
        f.smooth = True
        for loop, uv in zip(f.loops, [uv_at(j + 0.5, 1.0), uv_at(j, lf_last), uv_at(j + 1, lf_last)]):
            loop[uv_layer].uv = uv

    return recenter_and_validate_bmesh(bm, "tsundere_prop_sweat", target_radius=0.188)


def export_static_csm(bm, out_path):
    """
    Exports static CSM1 binary file (flags=3, nbp=0):
      "CSM1" + int32(nv, ni, 3) + nv*float3 pos + nv*float3 nrm + nv*float2 uv + ni*int32 tris + int32(0)
    Enforces exact Unity clockwise front-face triangle winding against outward normals.
    """
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bm.normal_update()

    uv_layer = bm.loops.layers.uv.active

    out_verts = []
    out_norms = []
    out_uvs = []
    out_tris = []
    vert_map = {}

    for face in bm.faces:
        if face.calc_area() < 1e-11:
            continue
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
            uv = tuple(loop[uv_layer].uv) if uv_layer is not None else (0.5, 0.5)

            key = (
                bv.index,
                round(nrm_u[0], 4),
                round(nrm_u[1], 4),
                round(nrm_u[2], 4),
                round(uv[0], 4),
                round(uv[1], 4),
            )
            idx = vert_map.get(key)
            if idx is None:
                idx = len(out_verts)
                vert_map[key] = idx
                out_verts.append(pos_u)
                out_norms.append(nrm_u)
                out_uvs.append((float(uv[0]), float(uv[1])))
            tri_indices.append(idx)

        p0 = np.array(out_verts[tri_indices[0]], dtype=np.float64)
        p1 = np.array(out_verts[tri_indices[1]], dtype=np.float64)
        p2 = np.array(out_verts[tri_indices[2]], dtype=np.float64)
        cr = np.cross(p1 - p0, p2 - p0)
        if np.dot(cr, face_norm_u) < 0.0:
            tri_indices = [tri_indices[0], tri_indices[2], tri_indices[1]]
        out_tris.extend(tri_indices)

    nv = len(out_verts)
    ni = len(out_tris)
    flags = 3  # 1 (normals) | 2 (uv), static (no bone weights)
    nbp = 0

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
        f.write(struct.pack("<i", nbp))

    # Binary round-trip verification
    expected_bytes = 4 + 12 + nv * 12 + nv * 12 + nv * 8 + ni * 4 + 4
    actual_bytes = os.path.getsize(out_path)
    if actual_bytes != expected_bytes:
        raise RuntimeError(f"CSM1 size mismatch for {out_path}: {actual_bytes} != {expected_bytes}")

    xs = [v[0] for v in out_verts]
    ys = [v[1] for v in out_verts]
    zs = [v[2] for v in out_verts]
    rmax = max(math.sqrt(v[0] ** 2 + v[1] ** 2 + v[2] ** 2) for v in out_verts)
    print(
        f"Exported {os.path.basename(out_path)} ({actual_bytes} B): nv={nv}, tris={ni // 3}, flags={flags}, nbp={nbp}, "
        f"r={rmax:.3f}m, x=[{min(xs):.3f},{max(xs):.3f}] y=[{min(ys):.3f},{max(ys):.3f}] z=[{min(zs):.3f},{max(zs):.3f}]"
    )


def load_csm_as_bmesh(csm_path):
    if not os.path.exists(csm_path):
        return None
    with open(csm_path, "rb") as f:
        b = f.read()
    if b[:4] != b"CSM1":
        return None
    nv, ni, fl = struct.unpack_from("<iii", b, 4)
    p = 16
    verts = [struct.unpack_from("<3f", b, p + 12 * i) for i in range(nv)]
    p += nv * 12
    if fl & 1:
        p += nv * 12
    if fl & 2:
        p += nv * 8
    if fl & 4:
        p += nv * 32
    tris = list(struct.unpack_from(f"<{ni}i", b, p))

    bm = bmesh.new()
    bverts = [bm.verts.new(unity_to_blender(v)) for v in verts]
    for k in range(0, len(tris), 3):
        v0, v1, v2 = bverts[tris[k]], bverts[tris[k + 1]], bverts[tris[k + 2]]
        if v0 == v1 or v1 == v2 or v0 == v2:
            continue
        try:
            f = bm.faces.new((v0, v1, v2))
            f.smooth = True
        except ValueError:
            pass
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bmesh_to_obj(bm, name, base_color, roughness=0.22, metallic=0.0, emission=None, emission_strength=0.0):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    mat = bpy.data.materials.new(name + "_Mat")
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission is not None and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    mat.use_backface_culling = True
    obj.data.materials.append(mat)
    return obj


def render_preview(bm_anger, bm_heart, bm_note, bm_sweat):
    clear_scene()
    scene = bpy.context.scene
    engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 900
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("EmoteStudio")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.11, 0.11, 0.15, 1.0)
    bg.inputs["Strength"].default_value = 0.90

    props = [
        ("Anger", bm_anger, (0.82, 0.02, 0.12), 0.18, 0.0, (0.90, 0.02, 0.12), 0.28, -1.95),
        ("Heart", bm_heart, (1.00, 0.24, 0.56), 0.14, 0.0, (1.00, 0.20, 0.52), 0.28, -1.15),
        ("Note", bm_note, (1.00, 0.78, 0.12), 0.18, 0.10, (1.00, 0.72, 0.08), 0.30, -0.35),
        ("Sweat", bm_sweat, (0.20, 0.70, 1.00), 0.10, 0.0, (0.18, 0.64, 1.00), 0.28, +0.45),
    ]

    # Top row: crisp Front orthographic inspection (scale 1.65x so silhouette & bevel details fill frame)
    # Bottom row: 3/4 tilted inspection (-36 deg Z, +16 deg X) proving full 3D plumpness & outward normals!
    for label, bm_p, col, rough, met, em_c, em_s, x_pos in props:
        o_front = bmesh_to_obj(bm_p, f"{label}_Front", col, roughness=rough, metallic=met, emission=em_c, emission_strength=em_s)
        o_front.scale = (1.68, 1.68, 1.68)
        o_front.location = (x_pos, 0.0, 0.42)
        o_front.rotation_euler = (0.0, 0.0, 0.0)

        o_34 = bmesh_to_obj(bm_p, f"{label}_34", col, roughness=rough, metallic=met, emission=em_c, emission_strength=em_s)
        o_34.scale = (1.68, 1.68, 1.68)
        o_34.location = (x_pos, 0.0, -0.38)
        o_34.rotation_euler = (math.radians(16.0), math.radians(-10.0), math.radians(-38.0))

    # Right column: live scale-context showcase around Tsundere reference body!
    bm_ref = load_csm_as_bmesh(REF_SLIME_CSM)
    if bm_ref is not None:
        rig = bpy.data.objects.new("SlimeContextRig", None)
        bpy.context.collection.objects.link(rig)
        rig.location = (1.65, 0.0, -0.52)
        rig.rotation_euler = (0.0, 0.0, math.radians(-16.0))

        body_o = bmesh_to_obj(bm_ref, "RefSlime", (1.0, 0.56, 0.74), roughness=0.28)
        body_o.parent = rig

        # Load existing twintails/ribbons if present for full silhouette context (read-only!)
        bm_hair = load_csm_as_bmesh(os.path.join(ASSETS_DIR, "tsundere_twintails.csm"))
        if bm_hair is not None:
            ho = bmesh_to_obj(bm_hair, "RefHair", (0.95, 0.29, 0.55), roughness=0.34)
            ho.parent = rig
        bm_rib = load_csm_as_bmesh(os.path.join(ASSETS_DIR, "tsundere_ribbons.csm"))
        if bm_rib is not None:
            ro = bmesh_to_obj(bm_rib, "RefRib", (0.80, 0.05, 0.18), roughness=0.36)
            ro.parent = rig

        # Pose all 4 props + tiny food crumbs around the reference slime at real game scale!
        anger_ctx = bmesh_to_obj(bm_anger, "Ctx_Anger", (0.82, 0.02, 0.12), roughness=0.18, emission=(0.90, 0.02, 0.12), emission_strength=0.35)
        anger_ctx.parent = rig
        anger_ctx.location = unity_to_blender((0.38, 0.96, 0.28))
        anger_ctx.scale = (0.78, 0.78, 0.78)

        sweat_ctx = bmesh_to_obj(bm_sweat, "Ctx_Sweat", (0.24, 0.72, 1.00), roughness=0.10, emission=(0.20, 0.65, 1.00), emission_strength=0.35)
        sweat_ctx.parent = rig
        sweat_ctx.location = unity_to_blender((-0.37, 0.84, 0.30))
        sweat_ctx.scale = (0.82, 0.82, 0.82)

        for hi, (hx, hy, hz, hsc) in enumerate([(-0.26, 1.24, 0.12, 0.74), (0.04, 1.36, -0.06, 0.84), (0.30, 1.22, 0.08, 0.70)]):
            hc = bmesh_to_obj(bm_heart, f"Ctx_Heart_{hi}", (1.00, 0.30, 0.62), roughness=0.14, emission=(1.0, 0.25, 0.55), emission_strength=0.35)
            hc.parent = rig
            hc.location = unity_to_blender((hx, hy, hz))
            hc.scale = (hsc, hsc, hsc)

        note_cols = [(1.00, 0.80, 0.14), (0.18, 0.92, 1.00), (1.00, 0.24, 0.82)]
        for ni_idx, ((nx, ny, nz), ncol) in enumerate(zip([(-0.56, 0.76, 0.22), (0.58, 0.70, 0.18), (0.48, 1.16, -0.05)], note_cols)):
            nc = bmesh_to_obj(bm_note, f"Ctx_Note_{ni_idx}", ncol, roughness=0.18, emission=ncol, emission_strength=0.35)
            nc.parent = rig
            nc.location = unity_to_blender((nx, ny, nz))
            nc.scale = (0.78, 0.78, 0.78)

        # Miniature ballistic eating crumbs bursting from mouth (0, 0.46, 0.52)
        for ci, (cx, cy, cz) in enumerate([(-0.14, 0.52, 0.60), (-0.05, 0.58, 0.64), (0.06, 0.56, 0.63), (0.15, 0.49, 0.59), (0.0, 0.42, 0.66)]):
            cc = bmesh_to_obj(bm_heart, f"Ctx_Crumb_{ci}", (1.00, 0.42, 0.58), roughness=0.20, emission=(1.0, 0.35, 0.50), emission_strength=0.3)
            cc.parent = rig
            cc.location = unity_to_blender((cx, cy, cz))
            cc.scale = (0.20, 0.20, 0.20)
            cc.rotation_euler = (ci * 0.5, ci * 0.7, ci * 0.9)

    # Studio 3-point lighting
    for lname, loc, rot, energy in [
        ("KeyLight", (1.2, -5.2, 3.2), (60, 0, 12), 420.0),
        ("FillLight", (-3.4, -4.4, 1.4), (72, 0, -32), 185.0),
        ("RimLight", (0.0, 4.2, 2.8), (-52, 0, 180), 260.0),
    ]:
        ld = bpy.data.lights.new(lname, type="AREA")
        ld.energy = energy
        ld.size = 4.5
        lo = bpy.data.objects.new(lname, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot)
        bpy.context.collection.objects.link(lo)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 5.15
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    cam.location = (-0.05, -5.0, 0.04)
    cam.rotation_euler = (math.radians(90.0), 0.0, 0.0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.filepath = PREVIEW_PATH
    bpy.ops.render.render(write_still=True)
    print("Rendered preview PNG:", PREVIEW_PATH)


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    clear_scene()

    bm_anger = build_prop_anger()
    export_static_csm(bm_anger.copy(), os.path.join(ASSETS_DIR, "tsundere_prop_anger.csm"))

    bm_heart = build_prop_heart()
    export_static_csm(bm_heart.copy(), os.path.join(ASSETS_DIR, "tsundere_prop_heart.csm"))

    bm_note = build_prop_note()
    export_static_csm(bm_note.copy(), os.path.join(ASSETS_DIR, "tsundere_prop_note.csm"))

    bm_sweat = build_prop_sweat()
    export_static_csm(bm_sweat.copy(), os.path.join(ASSETS_DIR, "tsundere_prop_sweat.csm"))

    render_preview(bm_anger, bm_heart, bm_note, bm_sweat)


if __name__ == "__main__":
    main()
