# The two G36K sources side by side on the owner's six criteria (13 Dec 2026).
#   blender -b --factory-startup -P Tools/blender/compare_g36k.py
import bpy, os, json, math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SRC = "D:/مصادر اللعبة/بنادق نيتو"; OUT = "D:/Alkarama/nato_source/audit"
FILES = ["G36K_Original_Black.glb", "HK G36K.glb"]; REAL_L = 0.860

def load(fn):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, fn))
    o = [x for x in bpy.context.scene.objects if x.type == 'MESH'][0]
    me = o.data; me.calc_loop_triangles(); M = o.matrix_world
    P = np.array([tuple(M @ v.co) for v in me.vertices]); T = np.array([tuple(t.vertices) for t in me.loop_triangles], np.int64)
    uvl = me.uv_layers.active; UVt = np.array([[tuple(uvl.data[i].uv) for i in t.loops] for t in me.loop_triangles])
    imgs = {}
    for s in o.material_slots:
        for n in s.material.node_tree.nodes:
            if n.type == 'TEX_IMAGE' and n.image:
                link = [l.to_socket.name for l in s.material.node_tree.links if l.from_node == n]
                imgs[",".join(link) or n.name] = n.image
    return o, P, T, UVt, imgs

def barrel_miss(P, sc):
    """The bore: from the muzzle face inwards, slice by slice, the points within 9 mm (real) of the last centre found; the
    centre of each slice = the middle of its extent across both axes. A line fitted through the front 14 cm; largest miss."""
    x = P[:, 0]; x0 = x.min(); r = 0.009 / sc
    m = x < x0 + 0.004 / sc; c = np.array([np.median(P[m, 1]), np.median(P[m, 2])]); C = []
    for i in range(1, 36):
        a = x0 + i * 0.004 / sc; m = (x >= a) & (x < a + 0.004 / sc)
        s = P[m][:, 1:]; s = s[np.linalg.norm(s - c, axis=1) < r]
        if len(s) < 6: continue
        c = (s.min(0) + s.max(0)) * 0.5; C.append((a, *c))
    C = np.array(C); A = np.c_[C[:, 0], np.ones(len(C))]
    res = [C[:, k] - A @ np.linalg.lstsq(A, C[:, k], rcond=None)[0] for k in (1, 2)]
    d = np.sqrt(res[0] ** 2 + res[1] ** 2) * sc * 1000
    return float(d.max()), float(np.percentile(d, 95)), len(C)

def topo(P, T, sc):
    L = np.ptp(P[:, 0]); q = np.round(P / (L * 1e-5)).astype(np.int64); _, w = np.unique(q, axis=0, return_inverse=True); w = w.ravel()
    W = w[T]; e = np.sort(np.concatenate([W[:, [0, 1]], W[:, [1, 2]], W[:, [2, 0]]]), 1); e = e[e[:, 0] != e[:, 1]]
    _, cnt = np.unique(e, axis=0, return_counts=True)
    # self-intersections on a sample of 4000 triangles against the whole (BVH overlap of the mesh with itself)
    bvh = BVHTree.FromPolygons([tuple(v) for v in P], [tuple(t) for t in T], all_triangles=True)
    pairs = bvh.overlap(bvh)
    Ts = [set(t) for t in W]
    inter = sum(1 for a, b in pairs if a != b and not (Ts[a] & Ts[b]))
    return int((cnt == 1).sum()), int((cnt > 2).sum()), inter

def dihedral(P, T, sc):
    """Bevel cleanliness: of the edges between faces turned 20-80 deg (bevels and chamfers), how many are short slivers
    (< 0.3 mm real) - the jagged remesh staircase - and the share of sharp edges with a normal flip (> 150 deg, a fold)."""
    a, b, c = P[T[:, 0]], P[T[:, 1]], P[T[:, 2]]; fn = np.cross(b - a, c - a); ar = np.linalg.norm(fn, axis=1)
    fn = fn / np.maximum(ar, 1e-20)[:, None]
    L = np.ptp(P[:, 0]); q = np.round(P / (L * 1e-5)).astype(np.int64); _, w = np.unique(q, axis=0, return_inverse=True); W = w.ravel()[T]
    E = {}
    for f, t in enumerate(W):
        for k in range(3):
            u, v = sorted((t[k], t[(k + 1) % 3]))
            E.setdefault((u, v), []).append(f)
    ang = []; ln = []
    Pw = np.zeros((W.max() + 1, 3)); Pw[W.ravel()] = P[T.ravel()]
    for (u, v), fs in E.items():
        if len(fs) != 2: continue
        d = math.degrees(math.acos(max(-1, min(1, float(fn[fs[0]] @ fn[fs[1]])))))
        ang.append(d); ln.append(np.linalg.norm(Pw[u] - Pw[v]) * sc * 1000)
    ang = np.array(ang); ln = np.array(ln)
    bev = (ang > 20) & (ang < 80)
    return float((ln[bev] < 0.3).mean() * 100) if bev.any() else 0, float((ang > 150).mean() * 100), float(np.median(ln))

def tex_sharp(img):
    w, h = img.size; a = np.array(img.pixels[:], np.float32).reshape(h, w, -1)[..., :3].mean(2)
    lap = a[1:-1, 1:-1] * 4 - a[:-2, 1:-1] - a[2:, 1:-1] - a[1:-1, :-2] - a[1:-1, 2:]
    return float(lap.var() * 1e4), (w, h)

def rail_render(o, fn, sc):
    """Close-up of the top rail and the rear sight: the eye-level part of the rifle."""
    sce = bpy.context.scene; cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sce.collection.objects.link(cam)
    P = np.array([tuple(o.matrix_world @ v.co) for v in o.data.vertices]); lo, hi = P.min(0), P.max(0); L = hi[0] - lo[0]
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = L * 0.36
    tgt = Vector((lo[0] + L * 0.42, (lo[1] + hi[1]) / 2, lo[2] + (hi[2] - lo[2]) * 0.18))
    cam.location = tgt + Vector((0, -L, -L * 0.35)); cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Z').to_euler()
    sce.camera = cam; sce.render.engine = 'BLENDER_WORKBENCH'; sce.display.shading.light = 'STUDIO'; sce.display.shading.color_type = 'TEXTURE'
    sce.render.resolution_x, sce.render.resolution_y = 1200, 700
    p = os.path.join(OUT, "g36k_rail_" + fn.split(".")[0].replace(" ", "_") + ".png"); sce.render.filepath = p; bpy.ops.render.render(write_still=True)
    sce.display.shading.color_type = 'SINGLE'; sce.display.shading.single_color = (0.6, 0.6, 0.6)
    p2 = p.replace(".png", "_clay.png"); sce.render.filepath = p2; bpy.ops.render.render(write_still=True)
    return p, p2

rows = []
for fn in FILES:
    o, P, T, UVt, imgs = load(fn); sc = REAL_L / np.ptp(P[:, 0])
    bmax, b95, nsl = barrel_miss(P, sc)
    op, nm, inter = topo(P, T, sc)
    sliver, folds, medlen = dihedral(P, T, sc)
    a3 = np.linalg.norm(np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]]), axis=1).sum() * 0.5 * sc * sc
    uv = np.abs(np.cross(UVt[:, 1] - UVt[:, 0], UVt[:, 2] - UVt[:, 0])).sum() * 0.5
    tex = {k: tex_sharp(v) for k, v in imgs.items()}
    res = max(v[1][0] for v in tex.values())
    rr = rail_render(o, fn, sc)
    rows.append(dict(file=fn, tris=len(T), barrel_max_mm=round(bmax, 2), barrel_p95_mm=round(b95, 2), slices=nsl, open_edges=op, nonmanifold=nm,
                     self_intersect_pairs=inter, bevel_sliver_pct=round(sliver, 2), fold_pct=round(folds, 3), median_edge_mm=round(medlen, 2),
                     texel_per_m=round(math.sqrt(uv * res * res / a3)), tex_sharp={k: (round(v[0], 2), v[1]) for k, v in tex.items()},
                     size_mm=[round(float(s * sc * 1000)) for s in np.ptp(P, 0)], rail=rr))
    print("G36K", json.dumps(rows[-1], ensure_ascii=False), flush=True)
json.dump(rows, open(os.path.join(OUT, "g36k_compare.json"), "w"), indent=1, ensure_ascii=False)
