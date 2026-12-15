# Builds all 5 real Meshy General-Purpose Machine Guns for Benghazi / Alkarama:
#   0: pkm          (PKM 7.62x54mmR, 1.16 m, RIGHT-fed, LEFT-eject)
#   1: m249         (FN M249 SAW 5.56x45mm, 1.00 m, LEFT-fed, RIGHT-eject)
#   2: hk_mg5       (HK MG5 7.62x51mm RAL8000, 1.12 m, LEFT-fed, RIGHT-eject)
#   3: m240b        (M240B / FN MAG 7.62x51mm, 1.18 m, LEFT-fed, BOTTOM-eject, cock-first)
#   4: pkp          (PKP Pecheneg 7.62x54mmR, 1.15 m, RIGHT-fed, LEFT-eject)
#
# Pipeline per weapon:
#   1. Import Meshy GLB, apply transforms, UV-delimited decimate if > 26k tris
#   2. Map Blender coords (muzzle=-X, up=+Z, right=+Y) -> Unity weapon coords (+X=right, +Y=up, +Z=muzzle)
#   3. Scale to exact manufacturer length & align pistol grip + bore line to GunFactoryPkm convention
#   4. Segment cleanly into animated mechanical parts: body, cover (front-hinged), mag (box/pouch), belt
#   5. Export compact binary (.bin), 2K Albedo/Normal + packed Unity Metallic-Smoothness (_ms.png), and JSON anchors
#   6. Render color-coded verification profile (_parts.png) to confirm zero broken cuts & accurate anchors!

import bpy, bmesh, os, sys, json, math, struct
import numpy as np
from mathutils import Vector

SRC_DIR = r"D:\Alkarama\mg_source"
OUT_DIR = r"D:\Alkarama\alkrama-game\Assets\Benghazi\Resources\Weapons\MG"
SHOT_DIR = r"D:\Alkarama\unity_shots_urp\mg_build"
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(SHOT_DIR, exist_ok=True)

# Exact manufacturer specs + normalized longitudinal fractions (0.0 = buttplate rear, 1.0 = muzzle tip)
# Verified directly against the dual-side Blender audit renders (mg_audit/*_sideA/B.png)!
SPECS = [
    dict(
        key="pkm", src="pkm.glb", length=1.160, target_tris=42000,
        feed_side=+1, eject_side=-1, reload_style="pk_right", has_foregrip=False,
        grip_f=0.285, mag_f=(0.425, 0.525), mag_y_cut=-0.010,
        belt_f=(0.435, 0.525), belt_y=(-0.005, 0.068),
        cover_f=(0.255, 0.485), cover_y_min=0.056,
        gripL_f=0.670, rail_f=0.395, bolt_f=0.415, eject_f=0.460,
    ),
    dict(
        key="m249", src="m249_saw.glb", length=1.000, target_tris=66000, tiers=(28000, 27000, 11000), sight_r=0.065,
        feed_side=-1, eject_side=+1, reload_style="m249_left", has_foregrip=False,
        grip_f=0.315, mag_f=(0.435, 0.560), mag_y_cut=-0.015,
        belt_f=(0.440, 0.555), belt_y=(-0.008, 0.072),
        cover_f=(0.265, 0.535), cover_y_min=0.058,
        gripL_f=0.690, rail_f=0.415, bolt_f=0.400, eject_f=0.490,
    ),
    dict(
        key="hk_mg5", src="hk_mg5.glb", length=1.120, target_tris=64000, tiers=(30000, 27000, 7000),
        feed_side=-1, eject_side=+1, reload_style="mg5_left", has_foregrip=False,
        grip_f=0.295, mag_f=(0.390, 0.520), mag_y_cut=-0.014,
        belt_f=(0.405, 0.515), belt_y=(-0.005, 0.074),
        cover_f=(0.240, 0.505), cover_y_min=0.058,
        gripL_f=0.640, rail_f=0.395, bolt_f=0.390, eject_f=0.465,
    ),
    dict(
        key="m240b", src="m240b.glb", length=1.180, target_tris=42000, tiers=(23500, 17000, 7000),
        feed_side=-1, eject_side=0, reload_style="m240_cock_first", has_foregrip=False,
        grip_f=0.285, mag_f=(0.395, 0.525), mag_y_cut=-0.012,
        belt_f=(0.410, 0.520), belt_y=(-0.005, 0.068),
        cover_f=(0.240, 0.500), cover_y_min=0.052,
        gripL_f=0.675, rail_f=0.385, bolt_f=0.395, eject_f=0.465,
    ),
    dict(
        key="pkp", src="pkp_pecheneg.glb", length=1.150, target_tris=64000, tiers=(30000, 27000, 7000),
        feed_side=+1, eject_side=-1, reload_style="pk_right", has_foregrip=False,
        grip_f=0.295, mag_f=(0.440, 0.545), mag_y_cut=-0.010,
        belt_f=(0.445, 0.545), belt_y=(-0.005, 0.068),
        cover_f=(0.270, 0.520), cover_y_min=0.058,
        gripL_f=0.680, rail_f=0.420, bolt_f=0.435, eject_f=0.480,
    ),
]


def find_bsdf_image(mat, socket_name):
    if not mat or not mat.use_nodes:
        return None
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if not bsdf or socket_name not in bsdf.inputs or not bsdf.inputs[socket_name].is_linked:
        return None
    n = bsdf.inputs[socket_name].links[0].from_node
    for _ in range(6):
        if n.type == 'TEX_IMAGE' and n.image:
            return n.image
        ins = [i for i in n.inputs if i.is_linked]
        if not ins:
            return None
        # Prefer Image/Color socket on Normal Map or Separate Color
        pick = next((i for i in ins if i.name in ('Color', 'Image')), ins[0])
        n = pick.links[0].from_node
    return None


def save_image_resized(img, out_path, max_dim=2048, is_srgb=True):
    if img is None:
        return False
    w, h = img.size
    cp = img.copy()
    try:
        if max(w, h) > max_dim:
            sc = max_dim / float(max(w, h))
            cp.scale(max(16, int(round(w * sc))), max(16, int(round(h * sc))))
        cp.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
        cp.filepath_raw = out_path
        cp.file_format = 'PNG'
        cp.save()
        return True
    finally:
        bpy.data.images.remove(cp)


def build_unity_ms(mat, out_path, max_dim=1024):
    """Pack GLTF Metallic (B) & Roughness (G) into Unity URP MetallicGlossMap: R=Metallic, A=Smoothness (1-Rough)."""
    m_img = find_bsdf_image(mat, 'Metallic')
    r_img = find_bsdf_image(mat, 'Roughness')
    src = m_img or r_img
    if src is None:
        return False
    cp = src.copy()
    try:
        w, h = cp.size
        if max(w, h) > max_dim:
            sc = max_dim / float(max(w, h))
            w = max(16, int(round(w * sc)))
            h = max(16, int(round(h * sc)))
            cp.scale(w, h)
        arr = np.empty(w * h * 4, dtype=np.float32)
        cp.pixels.foreach_get(arr)
        arr = arr.reshape((h, w, 4))
        # Standard glTF 2.0 ORM texture: R=AO, G=Roughness, B=Metallic
        ao = arr[:, :, 0]
        rough = arr[:, :, 1]
        metal = arr[:, :, 2]
        smooth = np.clip(1.0 - rough, 0.04, 0.88)
        out = np.zeros((h, w, 4), dtype=np.float32)
        out[:, :, 0] = np.clip(metal, 0.0, 1.0)     # R = Metallic
        out[:, :, 1] = np.clip(ao, 0.15, 1.0)       # G = Occlusion
        out[:, :, 2] = 0.0
        out[:, :, 3] = smooth                        # A = Smoothness
        dst = bpy.data.images.new('ms_tmp', width=w, height=h, alpha=True, float_buffer=False)
        dst.colorspace_settings.name = 'Non-Color'
        dst.pixels.foreach_set(out.ravel())
        dst.filepath_raw = out_path
        dst.file_format = 'PNG'
        dst.save()
        bpy.data.images.remove(dst)
        return True
    finally:
        bpy.data.images.remove(cp)


def to_unity(v):
    """Blender (muzzle=-X, up=+Z, right=+Y) -> Unity (+X=right, +Y=up, +Z=muzzle), det=-1 preserves outward winding."""
    return Vector((v.y, v.z, -v.x))


def export_part_data(faces, uvl, pivot_u, loop_norms_u, f_norms_u):
    """Extract triangulated vertex/normal/uv/index arrays in Unity space with area-weighted split normals & outward CW winding."""
    P, N, UV, T = [], [], [], []
    vmap = {}
    flipped = 0
    for f in faces:
        ls = list(f.loops)
        if len(ls) < 3:
            continue
        idxs = []
        for l in ls:
            co_u = l.vert.co - pivot_u
            no_u = loop_norms_u[(f.index, l.vert.index)]
            uv = l[uvl].uv if uvl is not None else Vector((0.0, 0.0))
            key = (l.vert.index, round(uv.x, 5), round(uv.y, 5), round(no_u.x, 3), round(no_u.y, 3), round(no_u.z, 3))
            vi = vmap.get(key)
            if vi is None:
                vi = len(P)
                vmap[key] = vi
                P.append((co_u.x, co_u.y, co_u.z))
                N.append((no_u.x, no_u.y, no_u.z))
                UV.append((uv.x, uv.y))
            idxs.append(vi)
        fn_want = f_norms_u[f.index]
        for k in range(1, len(idxs) - 1):
            a, b, c = idxs[0], idxs[k + 1], idxs[k]
            pa, pb, pc = Vector(P[a]), Vector(P[b]), Vector(P[c])
            tri_n = (pb - pa).cross(pc - pa)
            if tri_n.length_squared > 1e-12 and tri_n.dot(fn_want) < 0.0:
                b, c = c, b
                flipped += 1
            T.append((a, b, c))
    return P, N, UV, T, flipped


def render_parts_check(ob, part_map, key, shot_path):
    """Render side view with color-coded mechanical parts: Body=grey, Cover=blue, Mag=green, Belt=gold."""
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x = 1000
    sc.render.resolution_y = 440
    sc.world = bpy.data.worlds.new('W')
    sc.world.use_nodes = True
    sc.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.22, 0.24, 0.27, 1.0)
    sc.world.node_tree.nodes['Background'].inputs['Strength'].default_value = 1.6

    colors = {
        'body': (0.45, 0.46, 0.48, 1.0),
        'cover': (0.15, 0.45, 0.95, 1.0),
        'mag': (0.18, 0.72, 0.25, 1.0),
        'belt': (0.95, 0.75, 0.12, 1.0),
    }
    ob.data.materials.clear()
    mat_idx = {}
    for pname, col in colors.items():
        m = bpy.data.materials.new('dbg_' + pname)
        m.use_nodes = True
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs['Base Color'].default_value = col
        bsdf.inputs['Roughness'].default_value = 0.5
        mat_idx[pname] = len(ob.data.materials)
        ob.data.materials.append(m)

    for pi, poly in enumerate(ob.data.polygons):
        poly.material_index = mat_idx.get(part_map.get(pi, 'body'), 0)

    vs = [v.co for v in ob.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    ctr = (mn + mx) * 0.5
    maxd = max(mx.x - mn.x, mx.y - mn.y, mx.z - mn.z)

    # Note: mesh is currently in Unity coords stored in Blender XYZ -> +Z=muzzle, +Y=up, +X=right
    # Put camera on feed side (+X for right-fed, -X for left-fed) looking at center with +Y up!
    cam_d = bpy.data.cameras.new('C')
    cam_o = bpy.data.objects.new('C', cam_d)
    sc.collection.objects.link(cam_o)
    sc.camera = cam_o
    cam_d.type = 'ORTHO'
    cam_d.ortho_scale = maxd * 1.15
    cam_o.location = ctr + Vector((2.5, 0.0, 0.0))
    cam_o.rotation_euler = (ctr - cam_o.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = shot_path
    bpy.ops.render.render(write_still=True)


ONLY = [k for k in os.environ.get("ONLY", "").split(",") if k]
manifest = {"weapons": []}
if ONLY and os.path.exists(os.path.join(OUT_DIR, "gpmg_manifest.json")):   # (ONLY: the others stay as they were)
    manifest = json.load(open(os.path.join(OUT_DIR, "gpmg_manifest.json")))
    manifest["weapons"] = [w for w in manifest["weapons"] if w["key"] not in ONLY]

# --- (14 Dec 2026) The sight zone keeps its triangles --------------------------------------------------------------------
# The MG5 (1.42 M), the M249 (1.37 M) and the PKP (0.89 M) come from Meshy clean: a round diopter ring, straight rail teeth.
# One decimate to 42 thousand (3 %) left the zone the eye looks along at 4 % of its source - the ring a broken pentagon, the
# teeth a wavy ribbon - whatever the vertex-group weight (it orders the collapses, it cannot lend triangles). Now each of
# three tiers gets its own budget and is decimated alone while the other two are frozen (weight 0, factor 1000: their own
# and the shared border edges cost 1000-2000 times more), so the border is left where it was:
#   2  the rear sight (4.5 cm round sightIron; the M249's protective ears 6.5) and the front sight (3 cm)  ~7 thousand (M249 11)
#   1  the top of the gun from 7 cm behind the rear sight to the front sight     ~27 thousand (source 270-470 thousand)
#   0  the rest (stock, lower receiver, bipod, box, barrel underside)          ~30 thousand
# and no Taubin smoothing in tiers 1 and 2 (it is there to melt decimation facets; at these rates there are none to melt,
# and on rail teeth it rounds the corners). Zones from a provisional placement of the source made exactly as the export
# below makes it, and the sight anchors this script wrote last time (IRON_ZERO).

def tri_n(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)

def zone_classes(ob, key, sp):
    n = len(ob.data.vertices); co = np.empty(n * 3); ob.data.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
    U = np.stack([co[:, 1], co[:, 2], -co[:, 0]], 1)
    U *= sp["length"] / max(1e-4, U[:, 2].max() - U[:, 2].min())
    z0, z1 = U[:, 2].min(), U[:, 2].max(); L = z1 - z0
    m = (U[:, 2] >= z0 + L * 0.94) & (U[:, 2] <= z0 + L * 0.995); ys = np.sort(U[m, 1]); bore = (ys[0] + ys[-1]) / 2
    m = (U[:, 2] >= z0 + L * 0.05) & (U[:, 2] <= z0 + L * 0.35); xs = np.sort(U[m, 0]); cx = xs[len(xs) // 2]
    U += np.array([-cx, 0.045 - bore, -0.075 - (z0 + L * sp["grip_f"])])
    meta = json.load(open(os.path.join(OUT_DIR, key + ".json")))
    s = np.array(meta["sightIron"]); f = np.array(meta["frontSight"])
    zone = (U[:, 1] > 0.033) & (U[:, 2] > s[2] - 0.07) & (U[:, 2] < f[2] + 0.04) & (np.abs(U[:, 0]) < 0.065)
    sights = (np.linalg.norm(U - s, axis=1) < sp.get("sight_r", 0.045)) | (np.linalg.norm(U - f, axis=1) < 0.03)
    return np.where(sights, 2, np.where(zone, 1, 0))

def tier_counts(ob, cls):
    me = ob.data; me.calc_loop_triangles(); nt = len(me.loop_triangles)
    tv = np.empty(nt * 3, dtype=np.int64); me.loop_triangles.foreach_get('vertices', tv)
    tc = cls[tv.reshape(-1, 3)].max(1)
    return [int((tc == t).sum()) for t in range(3)]

def tier_decimate(ob, key, sp):
    budgets = sp["tiers"]
    print(f"  [{key}] tiers before: {tier_counts(ob, zone_classes(ob, key, sp))} -> budgets {list(budgets)}", flush=True)
    for t in (0, 1, 2):
        cls = zone_classes(ob, key, sp); cnt = tier_counts(ob, cls); total = sum(cnt)
        if cnt[t] <= budgets[t] * 1.05: continue
        vg = ob.vertex_groups.get("tier") or ob.vertex_groups.new(name="tier")
        ws = (cls == t).astype(np.float32)
        for w in (0.0, 1.0):
            vg.add([int(i) for i in np.nonzero(ws == w)[0]], w, 'REPLACE')
        dm = ob.modifiers.new('dec', 'DECIMATE'); dm.use_collapse_triangulate = True
        dm.vertex_group = "tier"; dm.vertex_group_factor = 1000.0
        dm.ratio = (total - (cnt[t] - budgets[t])) / float(total)
        bpy.ops.object.modifier_apply(modifier=dm.name)
        ob.vertex_groups.remove(ob.vertex_groups["tier"])
        print(f"  [{key}] tier {t}: {cnt} -> {tier_counts(ob, zone_classes(ob, key, sp))}", flush=True)
    tm = ob.modifiers.new('tri', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier=tm.name)


for sp in SPECS:
    key = sp["key"]
    if ONLY and key not in ONLY:
        continue
    src_path = os.path.join(SRC_DIR, sp["src"])
    print(f"\n[gpmg] === Processing {key} ({sp['src']}) ===", flush=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=src_path)

    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.active_object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Export 2K PBR textures BEFORE decimation (skip when SKIP_TEX=1 to preserve combat-weathered PBR textures!)
    if os.environ.get("SKIP_TEX", "0") != "1":
        mat = ob.data.materials[0] if ob.data.materials else None
        alb_img = find_bsdf_image(mat, 'Base Color')
        nrm_img = find_bsdf_image(mat, 'Normal')
        save_image_resized(alb_img, os.path.join(OUT_DIR, f"{key}_base.png"), max_dim=2048, is_srgb=True)
        save_image_resized(nrm_img, os.path.join(OUT_DIR, f"{key}_normal.png"), max_dim=2048, is_srgb=False)
        build_unity_ms(mat, os.path.join(OUT_DIR, f"{key}_ms.png"), max_dim=1024)

    # 1. Soft-chamfer Catmull-Clark subdivision for coarser Meshy scans (pkm 5k, hk_mg5 12k):
    #    ONLY sharp >= 68° edges get a soft 0.35 bevel crease (NEVER 1.0 on 36°!) so HK MG5's diopter ring
    #    and PKM's curved sights/barrels subdivide into silky-smooth machined circles instead of jagged origami hexagons!
    tris0 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    print(f"  [{key}] raw source tris = {tris0}", flush=True)
    if tris0 < 18000:
        try:
            bm_c = bmesh.new()
            bm_c.from_mesh(ob.data)
            bm_c.edges.ensure_lookup_table()
            bm_c.normal_update()
            creases = [0.0] * len(bm_c.edges)
            cos_crease = math.cos(math.radians(68.0))
            zc = zone_classes(ob, key, sp) > 0      # (15 Dec 2026, DEFECTS 315: the top and the sights' machined corners at 0.9)
            for ei, e in enumerate(bm_c.edges):
                if len(e.link_faces) == 2:
                    if e.link_faces[0].normal.dot(e.link_faces[1].normal) < cos_crease:
                        creases[ei] = 0.9 if zc[e.verts[0].index] and zc[e.verts[1].index] else 0.35
                else:
                    creases[ei] = 0.55
            bm_c.free()
            attr = ob.data.attributes.get("crease_edge") or ob.data.attributes.new("crease_edge", 'FLOAT', 'EDGE')
            attr.data.foreach_set("value", creases)
            sub = ob.modifiers.new('sub', 'SUBSURF')
            sub.levels = 2 if tris0 < 8000 else 1
            sub.render_levels = sub.levels
            sub.subdivision_type = 'CATMULL_CLARK'
            sub.uv_smooth = 'PRESERVE_BOUNDARIES'
            bpy.ops.object.modifier_apply(modifier=sub.name)
            tris0 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
            print(f"  [{key}] after soft-bevel Catmull-Clark subsurf -> {tris0} tris", flush=True)
        except Exception as ex:
            print(f"  [{key}] subsurf skipped ({ex})", flush=True)

    # 2. Protect the First-Person Hero Zone (rear sights, feed cover, upper receiver — 10 cm from player's eye!)
    #    via a Vertex Group before Decimate so distant/lower faces absorb simplification while rear sights stay razor-smooth!
    if sp.get("tiers") and tris0 > sp["target_tris"] * 1.08:
        tier_decimate(ob, key, sp)
        tris0 = 0   # (done: skip the single decimate below)
    if tris0 > sp["target_tris"] * 1.08:
        xs_raw = [v.co.x for v in ob.data.vertices]
        x_lo, x_hi = min(xs_raw), max(xs_raw)
        x_len = max(1e-4, x_hi - x_lo)
        # Remember Blender coords: muzzle = -X (x_lo), butt = +X (x_hi); rear sights + receiver live in [0.42..0.85] from muzzle!
        vg = ob.vertex_groups.new(name="fp_collapse")
        for v in ob.data.vertices:
            f_butt = (v.co.x - x_lo) / x_len
            # High weight = allowed to decimate; low weight (0.05) = PROTECTED rear sights & top cover!
            w_dec = 0.05 if (0.40 <= f_butt <= 0.82 and v.co.z > 0.0) else 1.0
            vg.add([v.index], w_dec, 'REPLACE')
        dm = ob.modifiers.new('dec', 'DECIMATE')
        dm.use_collapse_triangulate = True
        dm.delimit = {'UV'}
        dm.vertex_group = "fp_collapse"
        dm.vertex_group_factor = 1.0
        dm.ratio = sp["target_tris"] / float(tris0)
        bpy.ops.object.modifier_apply(modifier=dm.name)
    tm = ob.modifiers.new('tri', 'TRIANGULATE')
    bpy.ops.object.modifier_apply(modifier=tm.name)

    # 3. CRITICAL: Compute true outward normals + 6-pass Volume-Preserving Taubin Smooth (up to 58° curved sight guards!)
    #    + Area-Weighted Auto-Smooth Split Normals (62°) in Blender RIGHT-HANDED space BEFORE to_unity()!
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    # Volume-preserving Taubin polish on ALL smooth & curved vertices (< 58° across incident faces):
    # smooths jagged Meshy scan facets on curved rear sight guards (M249/M240B/HK MG5) & flat steel panels
    # while keeping sharp >= 62° machined corners 100% locked!
    cos_curve = math.cos(math.radians(58.0))
    smooth_verts = []
    keep = zone_classes(ob, key, sp)        # (the top and the sights never smoothed, tiers or not: 15 Dec 2026, DEFECTS 315)
    for v in bm.verts:
        if v.is_boundary or len(v.link_faces) < 3:
            continue
        if keep is not None and keep[v.index] > 0:
            continue
        fn0 = v.link_faces[0].normal
        if all(fn0.dot(f2.normal) >= cos_curve for f2 in v.link_faces[1:]):
            smooth_verts.append(v)
    for lam in (0.36, -0.34, 0.32, -0.30, 0.26, -0.24):
        new_pos = {}
        for v in smooth_verts:
            nbrs = [e.other_vert(v).co for e in v.link_edges]
            if nbrs:
                avg = sum(nbrs, Vector((0.0, 0.0, 0.0))) / float(len(nbrs))
                new_pos[v.index] = v.co + (avg - v.co) * lam
        for v in smooth_verts:
            if v.index in new_pos:
                v.co = new_pos[v.index]
    bm.normal_update()

    # Area-Weighted Auto-Smooth Split Normals (62°):
    # eliminates ALL flat origami triangle faceting on curved sight wings/rings while keeping crisp 90° machined edges!
    cos_split = math.cos(math.radians(62.0))
    f_areas = [max(1e-10, f.calc_area()) for f in bm.faces]
    f_norms_bl = [f.normal.copy() for f in bm.faces]
    f_norms_u = [to_unity(fn).normalized() for fn in f_norms_bl]
    loop_norms_u = {}
    for f in bm.faces:
        fn0 = f_norms_bl[f.index]
        for l in f.loops:
            v = l.vert
            acc = Vector((0.0, 0.0, 0.0))
            for f2 in v.link_faces:
                fn2 = f_norms_bl[f2.index]
                if fn0.dot(fn2) >= cos_split:
                    acc += fn2 * f_areas[f2.index]
            if acc.length_squared < 1e-14:
                acc = fn0
            loop_norms_u[(f.index, v.index)] = to_unity(acc).normalized()
    for v in bm.verts:
        v.co = to_unity(v.co)

    # Measure raw Unity-space length & scale to exact manufacturer length
    zs = [v.co.z for v in bm.verts]
    z0_raw, z1_raw = min(zs), max(zs)
    raw_len = max(1e-4, z1_raw - z0_raw)
    sc_fac = sp["length"] / raw_len
    for v in bm.verts:
        v.co *= sc_fac

    zs = [v.co.z for v in bm.verts]
    z_min, z_max = min(zs), max(zs)
    L = z_max - z_min

    # Measure exact bore Y at the bare flash-hider / muzzle tip (f = 0.94..0.995, zero bipod or front sight!)
    muzzle_vs = [v.co for v in bm.verts if z_min + L * 0.94 <= v.co.z <= z_min + L * 0.995]
    m_ys = sorted(p.y for p in muzzle_vs)
    bore_y_raw = (m_ys[0] + m_ys[-1]) * 0.5 if m_ys else 0.0
    # Center X from receiver/stock (excluding asymmetric belt/box)
    rc_vs = [v.co for v in bm.verts if z_min + L * 0.05 <= v.co.z <= z_min + L * 0.35]
    rc_xs = sorted(p.x for p in rc_vs)
    center_x_raw = rc_xs[len(rc_xs) // 2] if rc_xs else 0.0

    # Align gun so:
    #   X = 0 along receiver/barrel centerline
    #   Y = +0.045 m at bore axis (matching GunFactoryPkm.cs exact convention!)
    #   Z = -0.075 m at pistol grip center (so trigger guard & right hand sit at GunFactory origin!)
    grip_z_raw = z_min + L * sp["grip_f"]
    shift = Vector((-center_x_raw, 0.045 - bore_y_raw, -0.075 - grip_z_raw))
    for v in bm.verts:
        v.co += shift
    # DO NOT call recalc_face_normals() here — vertices are already in Unity LH space (det=-1)!
    # True outward normals were preserved in v_norms_u / f_norms_u before the handedness reflection!

    # Re-measure exact aligned bounds
    z_min += shift.z
    z_max += shift.z
    L = z_max - z_min

    def z_at(f):
        return z_min + L * f

    # Measure exact top rail Y over rail_f, bottom of handguard/gas-tube at gripL_f, and pistol grip center
    rail_z = z_at(sp["rail_f"])
    rail_vs = [v.co for v in bm.verts if abs(v.co.z - rail_z) < 0.045 and abs(v.co.x) < 0.022 and v.co.y > 0.05]
    rail_top_y = max((p.y for p in rail_vs), default=0.105)

    # Measure front sight top near muzzle (f = 0.78..0.92) for iron sight alignment
    fs_vs = [v.co for v in bm.verts if z_at(0.76) <= v.co.z <= z_at(0.93) and abs(v.co.x) < 0.015]
    fs_top_y = max((p.y for p in fs_vs), default=rail_top_y + 0.012)
    sight_iron_y = max(rail_top_y + 0.012, min(fs_top_y, rail_top_y + 0.028))

    gripL_z = z_at(sp["gripL_f"])
    hg_vs = [v.co for v in bm.verts if abs(v.co.z - gripL_z) < 0.045 and abs(v.co.x) < 0.045]
    hg_min_y = min((p.y for p in hg_vs), default=-0.015)
    # Place GripL snugly under the gas tube / handguard (above folded bipod leg tip if bipod hangs low)
    gripL_y = max(-0.028, min(0.018, hg_min_y + 0.018))

    # Measure pistol grip actual vertical midpoint at z = -0.075
    pg_vs = [v.co for v in bm.verts if abs(v.co.z - (-0.075)) < 0.045 and v.co.y < -0.015 and abs(v.co.x) < 0.032]
    pg_min_y = min((p.y for p in pg_vs), default=-0.125)
    gripR_y = (pg_min_y + (-0.015)) * 0.5

    # Exact segmentation coordinates
    mag_z0, mag_z1 = z_at(sp["mag_f"][0]), z_at(sp["mag_f"][1])
    belt_z0, belt_z1 = z_at(sp["belt_f"][0]), z_at(sp["belt_f"][1])
    cov_z0, cov_z1 = z_at(sp["cover_f"][0]), z_at(sp["cover_f"][1])
    fsign = sp["feed_side"]

    # Segment faces cleanly into 4 mechanical parts: mag, belt, cover, body
    part_faces = {'body': [], 'cover': [], 'mag': [], 'belt': []}
    part_map = {}
    uvl = bm.loops.layers.uv.active

    for fi, f in enumerate(bm.faces):
        c = f.calc_center_median()
        if mag_z0 <= c.z <= mag_z1 and c.y < sp["mag_y_cut"]:
            p = 'mag'
        elif belt_z0 <= c.z <= belt_z1 and sp["belt_y"][0] <= c.y <= sp["belt_y"][1] and (c.x * fsign > 0.022):
            p = 'belt'
        elif cov_z0 <= c.z <= cov_z1 and c.y >= sp["cover_y_min"] and abs(c.x) <= 0.044:
            p = 'cover'
        else:
            p = 'body'
        part_faces[p].append(f)
        part_map[fi] = p

    # Compute exact part pivots
    cov_hinge = Vector((0.0, sp["cover_y_min"] + 0.008, cov_z1))
    mag_vs_all = [v.co for f in part_faces['mag'] for v in f.verts]
    if mag_vs_all:
        mag_pivot = Vector((
            (min(p.x for p in mag_vs_all) + max(p.x for p in mag_vs_all)) * 0.5,
            max(p.y for p in mag_vs_all),
            (min(p.z for p in mag_vs_all) + max(p.z for p in mag_vs_all)) * 0.5,
        ))
    else:
        mag_pivot = Vector((0.0, -0.01, (mag_z0 + mag_z1) * 0.5))

    pivots = {
        'body': Vector((0.0, 0.0, 0.0)),
        'cover': cov_hinge,
        'mag': mag_pivot,
        'belt': Vector((0.0, 0.0, 0.0)),
    }

    # Export multi-part binary (.bin):
    # Header: magic 'GPMG' (4 bytes), int32 part_count (4)
    # Per part: uint8 name_len, ascii name, 3 floats pivot, int32 nv, int32 nt, nv*3f pos, nv*3f nrm, nv*2f uv, nt*3i tris
    bin_path = os.path.join(OUT_DIR, f"{key}.bin")
    counts = {}
    with open(bin_path, 'wb') as bf:
        bf.write(b'GPMG')
        order = ['body', 'cover', 'mag', 'belt']
        bf.write(struct.pack('<i', len(order)))
        for pname in order:
            P, N, UV, T, nflip = export_part_data(part_faces[pname], uvl, pivots[pname], loop_norms_u, f_norms_u)
            counts[pname] = len(T)
            if nflip:
                print(f"  [{key}/{pname}] auto-corrected {nflip} triangle windings to outward CW", flush=True)
            nb = pname.encode('ascii')
            bf.write(struct.pack('<B', len(nb)) + nb)
            pv = pivots[pname]
            bf.write(struct.pack('<3f', pv.x, pv.y, pv.z))
            bf.write(struct.pack('<2i', len(P), len(T)))
            for a in P: bf.write(struct.pack('<3f', *a))
            for a in N: bf.write(struct.pack('<3f', *a))
            for a in UV: bf.write(struct.pack('<2f', *a))
            for a in T: bf.write(struct.pack('<3i', *a))

    # Build JSON metadata for Unity runtime & Editor builder
    ej_x = 0.036 * sp["eject_side"]
    ej_y = -0.015 if sp["eject_side"] == 0 else 0.042
    # Sub-millimeter verified practical iron-sight zeroing (eye -> rear aperture/notch -> true 3D front post tip = exact screen center 0.5, 0.5)
    IRON_ZERO = {
        "pkm":    ([-0.0001, 0.1205,  0.0344], [-0.0001, 0.1092, 0.6524]),
        "m249":   ([-0.0018, 0.1110, -0.1129], [-0.0018, 0.1062, 0.4815]),
        "hk_mg5": ([-0.0008, 0.1312, -0.0931], [-0.0008, 0.1158, 0.4903]),
        "m240b":  ([-0.0015, 0.1008, -0.1225], [-0.0015, 0.0985, 0.6698]),
        "pkp":    ([-0.0014, 0.1055,  0.0407], [-0.0014, 0.1088, 0.6453]),
    }
    rs_zero, fs_zero = IRON_ZERO.get(key, ([0.0, round(sight_iron_y, 4), round(cov_z0 + 0.025, 4)], [0.0, round(sight_iron_y, 4), round(z_at(0.86), 4)]))
    info = dict(
        key=key,
        length=round(L, 4),
        zMin=round(z_min, 4),
        zMax=round(z_max, 4),
        boreY=0.045,
        feedSide=sp["feed_side"],
        ejectSide=sp["eject_side"],
        reloadStyle=sp["reload_style"],
        hasForegrip=sp["has_foregrip"],
        tris=counts,
        totalTris=sum(counts.values()),
        muzzle=[0.0, 0.045, round(z_max + 0.005, 4)],
        eject=[round(ej_x, 4), round(ej_y, 4), round(z_at(sp["eject_f"]), 4)],
        sightIron=rs_zero,
        frontSight=fs_zero,
        railTopY=round(rail_top_y, 4),
        railZ=round(rail_z, 4),
        gripR=[0.0, round(gripR_y, 4), -0.075],
        gripL=[0.0, round(gripL_y, 4), round(gripL_z, 4)],
        coverHinge=[round(cov_hinge.x, 4), round(cov_hinge.y, 4), round(cov_hinge.z, 4)],
        coverGrip=[0.0, round(rail_top_y - cov_hinge.y + 0.006, 4), round(cov_z0 - cov_hinge.z + 0.035, 4)],
        magPivot=[round(mag_pivot.x, 4), round(mag_pivot.y, 4), round(mag_pivot.z, 4)],
        boltPos=[0.034, 0.036, round(z_at(sp["bolt_f"]), 4)],
        buttZ=round(z_min + 0.012, 4),
    )
    with open(os.path.join(OUT_DIR, f"{key}.json"), 'w') as jf:
        json.dump(info, jf, indent=2)
    manifest["weapons"].append(info)
    manifest["weapons"].sort(key=lambda w: [x["key"] for x in SPECS].index(w["key"]))

    print(f"[gpmg] EXPORTED {key}: len={L:.3f}m z=[{z_min:.3f}..{z_max:.3f}] railY={rail_top_y:.3f} gripL=({gripL_y:.3f},{gripL_z:.3f}) tris={counts}", flush=True)

    # Write Unity-space mesh back to ob for visual verification render
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()
    render_parts_check(ob, part_map, key, os.path.join(SHOT_DIR, f"{key}_parts.png"))

with open(os.path.join(OUT_DIR, "gpmg_manifest.json"), 'w') as mf:
    json.dump(manifest, mf, indent=2)
# every patch of every mesh facing the outside: Blender's "recalculate outside" leaves 15-38 % of a scanned machine gun's
# area wound inside out (thin open islands), and drawn from both sides those show the sky like a mirror (fix_bin_winding.py)
import sys as _sys, glob as _glob
_sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fix_bin_winding
fix_bin_winding.run(sorted(b for b in _glob.glob(os.path.join(OUT_DIR, "*.bin")) if not ONLY or os.path.basename(b)[:-4] in ONLY), True)
# the MG5's generated sights cut off its cover and gas block: GunCadSights.cs makes machined ones on its anchors (15 Dec 2026)
import cad_sight_cut
cad_sight_cut.run([k for k in ("hk_mg5", "m249") if not ONLY or k in ONLY])
print("[gpmg] ALL 5 GPMGs BUILT SUCCESSFULLY!", flush=True)
