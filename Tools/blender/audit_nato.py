# Forensic audit of the NATO rifle sources (13 Dec 2026): what each .glb is before anything is built from it.
#   blender -b --factory-startup -P Tools/blender/audit_nato.py
# Per file: objects, triangles, materials and their textures, the bounding box and its long axis, non-manifold edges,
# degenerate faces, vertices that sit on each other, the UV sheet's use and the texel density at the rifle's real length,
# and how straight the barrel is: the centre of thin slices across the front 22 % of the length, fitted with a line, the
# largest miss in mm. A left-side picture of each (orthographic, solid) goes to the audit folder for the eye.
import bpy, bmesh, os, sys, json, math
import numpy as np
from mathutils import Vector

SRC = "D:/مصادر اللعبة/بنادق نيتو"
OUT = "D:/Alkarama/nato_source/audit"; os.makedirs(OUT, exist_ok=True)
# real overall lengths (stock extended, m) - the makers' figures
REAL = {"M4A1_Block_II.glb": 0.838, "HK 416 desert color.glb": 0.900, "HK 417 desert color.glb": 0.985, "FN SCAR_FDE.glb": 1.000,
        "HK_437 G39.glb": 0.820, "FAMAS_Tactical_Black.glb": 0.757, "G36K_Original_Black.glb": 0.860, "HK G36K.glb": 0.860}

def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def audit(fn):
    clear()
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, fn))
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    imgs = {}
    mats = set()
    for o in obs:
        for s in o.material_slots:
            if not s.material: continue
            mats.add(s.material.name)
            if s.material.use_nodes:
                for n in s.material.node_tree.nodes:
                    if n.type == 'TEX_IMAGE' and n.image: imgs[n.image.name] = tuple(n.image.size)
    # one world-space mesh of everything
    P = []; T = []; UVs = []; off = 0; uv_area = 0.0; surf = 0.0
    for o in obs:
        dg = bpy.context.evaluated_depsgraph_get(); me = o.evaluated_get(dg).to_mesh()
        me.calc_loop_triangles(); M = o.matrix_world
        v = np.array([tuple(M @ x.co) for x in me.vertices]); P.append(v)
        tri = np.array([tuple(t.vertices) for t in me.loop_triangles], dtype=np.int64)
        T.append(tri + off); off += len(v)
        uvl = me.uv_layers.active
        if uvl:
            for t in me.loop_triangles:
                a, b, c = (Vector(uvl.data[i].uv) for i in t.loops)
                uv_area += abs((b - a).cross(c - a)) * 0.5
        o.evaluated_get(dg).to_mesh_clear()
    P = np.concatenate(P); T = np.concatenate(T)
    a, b, c = P[T[:, 0]], P[T[:, 1]], P[T[:, 2]]
    ar = np.linalg.norm(np.cross(b - a, c - a), axis=1) * 0.5; surf = ar.sum()
    lo, hi = P.min(0), P.max(0); size = hi - lo; ax = int(np.argmax(size)); L = size[ax]
    sc = REAL.get(fn, 0.9) / L
    # topology on the welded mesh
    q = np.round(P / (L * 1e-5)).astype(np.int64); _, weld = np.unique(q, axis=0, return_inverse=True); weld = weld.ravel()
    dup = len(P) - weld.max() - 1
    W = weld[T]; e = np.sort(np.concatenate([W[:, [0, 1]], W[:, [1, 2]], W[:, [2, 0]]]), axis=1)
    e = e[e[:, 0] != e[:, 1]]
    _, cnt = np.unique(e, axis=0, return_counts=True)
    open_e = int((cnt == 1).sum()); nonman = int((cnt > 2).sum())
    degen = int((ar < (L * 1e-6) ** 2).sum())
    # the barrel's straightness: slices across the front 22 % along the long axis - which end is the muzzle? the end whose
    # cross-section is the smaller (a barrel, not a stock)
    x = P[:, ax]; o1, o2 = [i for i in range(3) if i != ax]
    def sect(t0, t1):
        m = (x >= lo[ax] + t0 * L) & (x <= lo[ax] + t1 * L); s = P[m]
        return (s[:, [o1, o2]].max(0) - s[:, [o1, o2]].min(0)).prod() if len(s) else 1e9
    front_lo = sect(0.0, 0.08) < sect(0.92, 1.0)
    cen = []
    for i in range(12):
        t = 0.01 + i * 0.018
        t0, t1 = (t, t + 0.012) if front_lo else (1 - t - 0.012, 1 - t)
        m = (x >= lo[ax] + t0 * L) & (x <= lo[ax] + t1 * L)
        s = P[m]
        if len(s) < 8: continue
        # the barrel: the slice's smallest blob - take the points within the median distance of the slice's lowest-variance core
        cy, cz = np.median(s[:, o1]), np.median(s[:, o2])
        cen.append((x[m].mean(), cy, cz))
    miss = -1.0
    if len(cen) >= 4:
        C = np.array(cen); A = np.c_[C[:, 0], np.ones(len(C))]
        r1 = C[:, 1] - A @ np.linalg.lstsq(A, C[:, 1], rcond=None)[0]; r2 = C[:, 2] - A @ np.linalg.lstsq(A, C[:, 2], rcond=None)[0]
        miss = float(np.sqrt(r1 ** 2 + r2 ** 2).max() * sc * 1000)
    texres = max([max(s) for s in imgs.values()] or [0])
    td = math.sqrt(uv_area * texres * texres / max(surf * sc * sc, 1e-9)) if texres else 0     # texels per metre
    res = dict(file=fn, mb=round(os.path.getsize(os.path.join(SRC, fn)) / 1e6, 1), objects=len(obs), tris=int(len(T)), verts=int(len(P)),
               materials=sorted(mats), textures=imgs, size_m=[round(float(s * sc), 3) for s in size], long_axis="XYZ"[ax],
               muzzle_at=("-" if front_lo else "+") + "XYZ"[ax], scale_to_real=round(float(sc), 4), open_edges=open_e, nonmanifold_edges=nonman,
               degenerate_tris=degen, stacked_verts=int(dup), uv_used=round(uv_area, 3), texel_per_m=round(td), barrel_line_miss_mm=round(miss, 2))
    # the picture: left side, orthographic, the long axis across
    bpy.ops.object.select_all(action='DESELECT')
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); bpy.context.scene.collection.objects.link(cam)
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = L * 1.06
    mid = (lo + hi) * 0.5; d = np.zeros(3); d[[i for i in range(3) if i != ax and size[i] == min(size[o1], size[o2])][0]] = 1
    cam.location = Vector(mid + d * L * 2); cam.rotation_euler = (Vector(-d)).to_track_quat('-Z', 'Z' if ax != 2 else 'Y').to_euler()
    sc_ = bpy.context.scene; sc_.camera = cam; sc_.render.engine = 'BLENDER_WORKBENCH'; sc_.display.shading.light = 'STUDIO'; sc_.display.shading.color_type = 'TEXTURE'
    sc_.render.resolution_x, sc_.render.resolution_y = 1600, int(1600 * max(size[o1], size[o2]) / L * 1.2) + 40
    sc_.render.filepath = os.path.join(OUT, os.path.splitext(fn)[0].replace(" ", "_") + "_side.png"); bpy.ops.render.render(write_still=True)
    return res

rows = []
for fn in sorted(f for f in os.listdir(SRC) if f.lower().endswith(".glb")):
    try: r = audit(fn); rows.append(r); print("AUDIT", json.dumps(r, ensure_ascii=False), flush=True)
    except Exception as ex: print("AUDIT-FAIL", fn, ex, flush=True)
json.dump(rows, open(os.path.join(OUT, "audit.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
