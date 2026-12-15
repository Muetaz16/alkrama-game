# The Meshy optics and suppressors (D:/مصادر اللعبة/ملحقات بنادق AK) measured before any of them is used, so the copies
# of the same sight are decided by numbers: each file is scaled to the real thing's length, then
#   window   rays along the sight axis (the model's length) on a 2 mm grid across it: a ray that meets only faces turned
#            along the axis (|n.x| > 0.85) passes through GLASS; one that meets nothing inside the outline is OPEN; the
#            largest patch of the two is the sight window (or the tube's bore). Its area, how much of it is open, its middle.
#   axis     the middles of the front and the rear glass: the sight line's tilt against the base, in degrees, and its
#            offset from the base's middle across (mm)
#   base     the lowest 3 mm: faces turned down, how flat (the spread of their heights, mm)
#   shell    open edges (one face) and edges of three faces or more; faces of no area
#   texel    texture pixels per centimetre of surface (the albedo's size x the root of the UV area over the surface area)
# Run:  blender -b --factory-startup -P Tools/blender/optics_audit.py
import bpy, bmesh, os, json, math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SRC = "D:/مصادر اللعبة/ملحقات بنادق AK"
OUT = "D:/Alkarama/unity_shots_urp/optics_audit"
os.makedirs(OUT, exist_ok=True)
# the file, its kind, the real length (m) of what the file shows (the sight with its mount; the can with its collar)
FILES = [("ناظور هيلوغرافي.glb", "holo", 0.100), ("ناظور هيلوغرافي 2.glb", "holo", 0.100),
         ("ناظور الزجاجة والنقطة الحمراء.glb", "reddot", 0.075),
         ("ناظور قناص 800 متر.glb", "sniper", 0.330), ("ناظور قناص.glb", "sniper", 0.330),
         ("كاتم صوت AK.glb", "can", 0.200), ("كاتم صوت.glb", "can", 0.190)]
only = os.environ.get("ONLY", "")

def load(path, L):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    me = ob.data; co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
    lo, hi = co.min(0), co.max(0); k = L / (hi[0] - lo[0]); c = (lo + hi) / 2
    co = (co - c) * k; me.vertices.foreach_set('co', co.ravel()); me.update()
    return ob, k

def audit(fname, kind, L):
    ob, k = load(os.path.join(SRC, fname), L)
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table()
    tris = len(bm.faces)
    bvh = BVHTree.FromBMesh(bm)
    lo = Vector([min(v.co[i] for v in bm.verts) for i in range(3)]); hi = Vector([max(v.co[i] for v in bm.verts) for i in range(3)])
    step = 0.002 if kind != "sniper" else 0.0025
    ny = int((hi.y - lo.y) / step) + 1; nz = int((hi.z - lo.z) / step) + 1
    state = np.zeros((nz, ny), dtype=np.int8)       # 0 nothing, 1 glass only, 2 solid
    hitsF = {}
    for iz in range(nz):
        for iy in range(ny):
            y = lo.y + (iy + 0.5) * step; z = lo.z + (iz + 0.5) * step
            o = Vector((lo.x - 0.01, y, z)); d = Vector((1, 0, 0)); fs = []; glass = True; n = 0
            while n < 64:
                p, nrm, fi, dist = bvh.ray_cast(o, d)
                if p is None: break
                n += 1; fs.append(fi)
                if abs(nrm.x) < 0.85: glass = False
                o = p + d * 1e-5
            state[iz, iy] = 0 if n == 0 else (1 if glass and n <= 8 else 2)
            if state[iz, iy] == 1: hitsF[(iz, iy)] = fs
    # the open cells inside the outline: the empty ones the border cannot reach through empty cells
    outside = np.zeros_like(state, dtype=bool); stack = [(iz, iy) for iz in range(nz) for iy in (0, ny - 1)] + [(iz, iy) for iy in range(ny) for iz in (0, nz - 1)]
    while stack:
        iz, iy = stack.pop()
        if iz < 0 or iy < 0 or iz >= nz or iy >= ny or outside[iz, iy] or state[iz, iy] != 0: continue
        outside[iz, iy] = True; stack += [(iz + 1, iy), (iz - 1, iy), (iz, iy + 1), (iz, iy - 1)]
    win = ((state == 1) | ((state == 0) & ~outside))
    # the largest patch
    lab = np.zeros_like(state, dtype=np.int32); best, bestn, cur = 0, 0, 0
    for iz in range(nz):
        for iy in range(ny):
            if win[iz, iy] and lab[iz, iy] == 0:
                cur += 1; st = [(iz, iy)]; cnt = 0
                while st:
                    a, b = st.pop()
                    if a < 0 or b < 0 or a >= nz or b >= ny or not win[a, b] or lab[a, b]: continue
                    lab[a, b] = cur; cnt += 1; st += [(a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)]
                if cnt > bestn: best, bestn = cur, cnt
    W = lab == best
    cells = np.argwhere(W); area = len(cells) * step * step * 1e6
    open_frac = float(((state == 0) & W).sum()) / max(1, W.sum())
    cz = lo.z + (cells[:, 0].mean() + 0.5) * step if len(cells) else 0; cy = lo.y + (cells[:, 1].mean() + 0.5) * step if len(cells) else 0
    wz = (cells[:, 0].max() - cells[:, 0].min() + 1) * step if len(cells) else 0; wy = (cells[:, 1].max() - cells[:, 1].min() + 1) * step if len(cells) else 0
    # the glass faces and their front / rear middles
    gf = set()
    for (iz, iy), fs in hitsF.items():
        if W[iz, iy]: gf.update(fs)
    gx = [bm.faces[i].calc_center_median() for i in gf]
    tilt = off = None
    if gx:
        xs = np.array([g.x for g in gx]); xm = np.median(xs)
        fr = [g for g in gx if g.x < xm]; rr = [g for g in gx if g.x >= xm]
        if fr and rr:
            a = sum(fr, Vector()) / len(fr); b = sum(rr, Vector()) / len(rr)
            dvec = b - a; tilt = math.degrees(math.atan2(dvec.z, abs(dvec.x))) if abs(dvec.x) > 0.003 else None
    # the base: faces turned down in the lowest 3 mm
    down = [f for f in bm.faces if f.normal.z < -0.9 and f.calc_center_median().z < lo.z + 0.003]
    bz = [f.calc_center_median().z for f in down]; by = [f.calc_center_median().y for f in down]
    base_spread = (max(bz) - min(bz)) * 1000 if bz else None
    base_mid_y = (min(by) + max(by)) / 2 if by else 0
    off = (cy - base_mid_y) * 1000
    # the shell
    open_e = sum(1 for e in bm.edges if len(e.link_faces) == 1); multi = sum(1 for e in bm.edges if len(e.link_faces) > 2)
    zero = sum(1 for f in bm.faces if f.calc_area() < 1e-12)
    surf = sum(f.calc_area() for f in bm.faces)
    uvl = bm.loops.layers.uv.active; uva = 0.0
    if uvl:
        for f in bm.faces:
            a, b, c = [l[uvl].uv for l in f.loops]; uva += abs((b - a).cross(c - a)) / 2
    img = max(bpy.data.images, key=lambda i: i.size[0] * i.size[1]) if bpy.data.images else None
    texel = (img.size[0] * math.sqrt(uva) / math.sqrt(surf) / 100.0) if img and surf > 0 else 0
    texel2k = (2048 * math.sqrt(uva) / math.sqrt(surf) / 100.0) if surf > 0 else 0
    # the mask picture
    px = np.zeros((nz, ny, 4), dtype=np.float32); px[..., 3] = 1
    px[state == 2] = (0.25, 0.25, 0.25, 1); px[(state == 1)] = (0.2, 0.55, 1.0, 1); px[(state == 0) & ~outside] = (0.2, 1.0, 0.3, 1)
    px[W & (state == 1)] = (0.0, 0.8, 1.0, 1); px[W & (state == 0)] = (0.0, 1.0, 0.0, 1)
    im = bpy.data.images.new("mask", ny, nz, alpha=True); im.pixels.foreach_set(px.ravel())
    tag = f"{kind}_{fname.replace('.glb', '')}"
    im.filepath_raw = os.path.join(OUT, f"{tag}_window.png"); im.file_format = 'PNG'; im.save()
    bm.free()
    r = dict(file=fname, kind=kind, length_mm=L * 1000, size_mm=[round((hi[i] - lo[i]) * 1000, 1) for i in range(3)], tris=tris,
             window_mm2=round(area, 1), window_wh_mm=[round(wy * 1000, 1), round(wz * 1000, 1)], window_open=round(open_frac, 3),
             window_mid_up_mm=round((cz - lo.z) * 1000, 1), glass_faces=len(gf), axis_tilt_deg=None if tilt is None else round(tilt, 2),
             axis_off_mm=round(off, 2), base_faces=len(down), base_spread_mm=None if base_spread is None else round(base_spread, 3),
             open_edges=open_e, multi_edges=multi, zero_faces=zero, texture=list(img.size) if img else None,
             texel_px_cm=round(texel, 1), texel_px_cm_at_2k=round(texel2k, 1))
    print("[audit]", json.dumps(r, ensure_ascii=False), flush=True)
    return r

res = []
for f, kd, L in FILES:
    if only and kd not in only.split(","): continue
    res.append(audit(f, kd, L))
json.dump(res, open(os.path.join(OUT, "audit.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("[audit] done", len(res))
