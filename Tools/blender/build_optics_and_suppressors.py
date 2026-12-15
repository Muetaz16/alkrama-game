# The three optics and the two suppressors of the armoury, from the Meshy sources in D:/مصادر اللعبة/ملحقات بنادق AK
# (the copies decided by Tools/blender/optics_audit.py and the pictures of both at the budget: the holographic sight's
# SECOND file - Meshy's own 9,773-triangle remesh, its dials and panels clean - over the first, 2.48 million triangles that
# decimated 250:1 come out with melted dials and creased panels; the "800 m" scope over its copy - the same 838,534-triangle
# mesh, on an 8K texture instead of a 4K one):
#
#   optic_holo       the holographic sight on its quick-detach mount     100 mm long   9,600 triangles (its remesh)
#   optic_reddot     the enclosed red dot on its riser                     75 mm       ~12,000
#   optic_sniper     the variable scope on its cantilever mount           296 mm       ~12,000
#   suppressor_ak    the Russian can, threaded                             200 mm        ~6,000
#   suppressor_nato  the quick-detach can                                  190 mm        ~6,000
#
# Each source is scaled to its real length (the sources are ~2 units long), welded, its GLASS taken out - the faces
# a ray along the sight line meets with nothing else in the window (optics_audit's test; the generated glass is opaque
# and would stand in the sight picture as a wall) - and decimated with the window's rim and the clamp kept. Then:
#
#   optics  y 0 = the roof of the clamp's channel, the face that lies on the rail's top (rays up from under the middle
#           line: the most common first height); x 0 = the window's middle across; z 0 = the clamp's middle along; +z to
#           the muzzle.     cans  (0,0,0) = the muzzle seat: the rear shoulder on the bore (the thread stub, where there
#           is one, behind it - it goes into the muzzle); +z to the can's front.
#
# Written to Assets/Benghazi/Resources/Weapons/Optics: <key>.bin (GPMG, one part "body"), <key>_base/_normal/_ms.png
# (2048: the metal a dull anodised aluminium or a parkerised steel - metallic 0.36-0.52, smoothness 0.22-0.34 - and on
# the cans a burnt-powder soot over their front 15 mm and face), optics_meta.json (the measures the game places them by).
# Assets/Editor/OpticsBuilder.cs makes the meshes and materials of these.
#
#   blender -b --factory-startup -P Tools/blender/build_optics_and_suppressors.py      ONLY=optic_holo,...
import bpy, bmesh, os, sys, json, math, struct
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SRC = "D:/مصادر اللعبة/ملحقات بنادق AK"
OUT = "D:/Alkarama/alkrama-game/Assets/Benghazi/Resources/Weapons/Optics"
SHOT = "D:/Alkarama/unity_shots_urp/optics_build"
os.makedirs(OUT, exist_ok=True); os.makedirs(SHOT, exist_ok=True)
ONLY = [k for k in os.environ.get("ONLY", "").split(",") if k]
SPECS = [
    dict(key="optic_holo", src="ناظور هيلوغرافي 2.glb", kind="optic", L=0.100, tris=10000, flip=True),
    dict(key="optic_reddot", src="ناظور الزجاجة والنقطة الحمراء.glb", kind="optic", L=0.075, tris=12000, flip=True),
    dict(key="optic_sniper", src="ناظور قناص 800 متر.glb", kind="optic", L=0.296, tris=12000, step=0.0025, scope=True),      # (14 Dec 2026: 296 mm - its main tube 33.9 mm, its objective 42.5 mm: a 34 mm-tube x44 scope; at 330 it was a 37.8 mm tube and a 47.5 mm objective, no real scope's)
    dict(key="suppressor_ak", src="كاتم صوت AK.glb", kind="can", L=0.200, tris=6000),
    dict(key="suppressor_nato", src="كاتم صوت.glb", kind="can", L=0.190, tris=6000),
]

def to_unity(v): return Vector((v.y, v.z, -v.x))      # Meshy: muzzle -X, right +Y, up +Z  ->  Unity: right +X, up +Y, muzzle +Z

def load(path, L, flip=False):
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
    co = (co - c) * k
    # (a source facing the other way: turned half round about the upright - its front to -X, its right to +Y. The two
    #  sights are: the holographic sight's battery cap, at the front of the real one, and its window, at the back, lie at
    #  +X and -X; the red dot's window - at the front, its emitter's deck with the buttons behind it - at +X)
    if flip: co[:, 0] *= -1; co[:, 1] *= -1
    me.vertices.foreach_set('co', co.ravel()); me.update()
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=2e-6)
    bm.to_mesh(me); bm.free()
    return ob

def bm_of(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table(); return bm

def window(bm, step):
    """The sight window (optics_audit's test): its cells, its middle, the faces of its glass."""
    bvh = BVHTree.FromBMesh(bm)
    lo = Vector([min(v.co[i] for v in bm.verts) for i in range(3)]); hi = Vector([max(v.co[i] for v in bm.verts) for i in range(3)])
    ny = int((hi.y - lo.y) / step) + 1; nz = int((hi.z - lo.z) / step) + 1
    state = np.zeros((nz, ny), dtype=np.int8); hitsF = {}
    for iz in range(nz):
        for iy in range(ny):
            o = Vector((lo.x - 0.01, lo.y + (iy + 0.5) * step, lo.z + (iz + 0.5) * step)); d = Vector((1, 0, 0)); fs = []; glass = True; n = 0
            while n < 64:
                p, nrm, fi, dist = bvh.ray_cast(o, d)
                if p is None: break
                n += 1; fs.append(fi)
                if abs(nrm.x) < 0.85: glass = False
                o = p + d * 1e-5
            state[iz, iy] = 0 if n == 0 else (1 if glass and n <= 8 else 2)
            if state[iz, iy] == 1: hitsF[(iz, iy)] = fs
    outside = np.zeros_like(state, dtype=bool); st = [(iz, iy) for iz in range(nz) for iy in (0, ny - 1)] + [(iz, iy) for iy in range(ny) for iz in (0, nz - 1)]
    while st:
        iz, iy = st.pop()
        if iz < 0 or iy < 0 or iz >= nz or iy >= ny or outside[iz, iy] or state[iz, iy] != 0: continue
        outside[iz, iy] = True; st += [(iz + 1, iy), (iz - 1, iy), (iz, iy + 1), (iz, iy - 1)]
    win = (state == 1) | ((state == 0) & ~outside)
    lab = np.zeros_like(state, dtype=np.int32); best, bestn, cur = 0, 0, 0
    for iz in range(nz):
        for iy in range(ny):
            if win[iz, iy] and lab[iz, iy] == 0:
                cur += 1; s2 = [(iz, iy)]; cnt = 0
                while s2:
                    a, b = s2.pop()
                    if a < 0 or b < 0 or a >= nz or b >= ny or not win[a, b] or lab[a, b]: continue
                    lab[a, b] = cur; cnt += 1; s2 += [(a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)]
                if cnt > bestn: best, bestn = cur, cnt
    W = lab == best; cells = np.argwhere(W)
    cz = lo.z + (cells[:, 0].mean() + 0.5) * step; cy = lo.y + (cells[:, 1].mean() + 0.5) * step
    wh = ((cells[:, 1].max() - cells[:, 1].min() + 1) * step, (cells[:, 0].max() - cells[:, 0].min() + 1) * step)
    gf = set()
    for (iz, iy), fs in hitsF.items():
        if W[iz, iy]: gf.update(fs)
    return dict(W=W, lo=lo, step=step, cy=cy, cz=cz, wh=wh, glass=gf, open=float(((state == 0) & W).sum()) / max(1, W.sum()))

def seat(bm, cy):
    """The clamp's channel roof: rays up from under the middle line, every millimetre along; the most common first height."""
    bvh = BVHTree.FromBMesh(bm)
    lo = Vector([min(v.co[i] for v in bm.verts) for i in range(3)]); hi = Vector([max(v.co[i] for v in bm.verts) for i in range(3)])
    hs = []
    for i in range(int((hi.x - lo.x) / 0.001)):
        x = lo.x + (i + 0.5) * 0.001
        for dy in (-0.002, 0.0, 0.002):
            p, n, fi, d = bvh.ray_cast(Vector((x, cy + dy, lo.z - 0.01)), Vector((0, 0, 1)))
            if p is not None and n.z < -0.8: hs.append((x, p.z))
    z = np.array([h[1] for h in hs]); bins = np.round(z / 0.00025).astype(int)
    vals, cnt = np.unique(bins, return_counts=True)
    # the lowest height that a sixth of the rays or more meet: the channel's roof (not the jaws' edges, not the lug)
    order = np.argsort(vals); thr = max(cnt) / 6.0
    zb = next(vals[i] for i in order if cnt[i] >= thr) * 0.00025
    xs = [h[0] for h in hs if abs(h[1] - zb) < 0.0006]
    return zb, min(xs), max(xs), len(hs)

def can_axis(bm):
    """A can: its axis (the middle of its round section), its radius along it, its seat behind the shoulder."""
    co = np.array([v.co[:] for v in bm.verts]); lo, hi = co.min(0), co.max(0)
    cy, cz = (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2
    r = np.hypot(co[:, 1] - cy, co[:, 2] - cz); nb = 200; edges = np.linspace(lo[0], hi[0], nb + 1)
    prof = np.array([r[(co[:, 0] >= edges[i]) & (co[:, 0] < edges[i + 1])].max() if ((co[:, 0] >= edges[i]) & (co[:, 0] < edges[i + 1])).any() else 0 for i in range(nb)])
    rmax = prof.max()
    # the front is -X (Meshy); the rear end at +X: walk in from it to the first slice of three-quarters of the full radius
    i = nb - 1
    while i > 0 and prof[i] < 0.75 * rmax: i -= 1
    seat_x = edges[i + 1]
    stub = (hi[0] - seat_x)
    return dict(cy=cy, cz=cz, rmax=rmax, seat_x=seat_x, stub=stub, front_x=lo[0], prof_front=float(prof[:5].max()), prof_rear=float(prof[-5:].max()))

def decimate(ob, target, protect=None):
    t0 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if t0 > target * 1.08:
        dm = ob.modifiers.new('dec', 'DECIMATE'); dm.use_collapse_triangulate = True; dm.delimit = {'UV'}
        if protect is not None:
            vg = ob.vertex_groups.new(name="keep")
            for v in ob.data.vertices: vg.add([v.index], 0.05 if protect(v.co) else 1.0, 'REPLACE')
            dm.vertex_group = "keep"; dm.vertex_group_factor = 1.0
        dm.ratio = target / float(t0)
        bpy.context.view_layer.objects.active = ob; bpy.ops.object.modifier_apply(modifier=dm.name)
    tm = ob.modifiers.new('tri', 'TRIANGULATE'); bpy.context.view_layer.objects.active = ob; bpy.ops.object.modifier_apply(modifier=tm.name)
    return t0

def split_normals(bm):
    cos_split = math.cos(math.radians(62.0))
    areas = [max(1e-12, f.calc_area()) for f in bm.faces]; fn = [f.normal.copy() for f in bm.faces]; out = {}
    for f in bm.faces:
        n0 = fn[f.index]
        for l in f.loops:
            acc = Vector((0.0, 0.0, 0.0))
            for f2 in l.vert.link_faces:
                if n0.dot(fn[f2.index]) >= cos_split: acc += fn[f2.index] * areas[f2.index]
            out[(f.index, l.vert.index)] = (acc if acc.length_squared > 1e-16 else n0).normalized()
    return out, fn

def arrays(bm, xf):
    loop_n, face_n = split_normals(bm); uvl = bm.loops.layers.uv.active
    P, N, UV, T, vmap = [], [], [], [], {}
    for f in bm.faces:
        idx = []
        for l in f.loops:
            co = xf(l.vert.co); no = to_unity(loop_n[(f.index, l.vert.index)]).normalized()
            uv = l[uvl].uv if uvl is not None else Vector((0.0, 0.0))
            k = (l.vert.index, round(uv.x, 5), round(uv.y, 5), round(no.x, 3), round(no.y, 3), round(no.z, 3))
            vi = vmap.get(k)
            if vi is None: vi = len(P); vmap[k] = vi; P.append(tuple(co)); N.append(tuple(no)); UV.append((uv.x, uv.y))
            idx.append(vi)
        want = to_unity(face_n[f.index])
        for k in range(1, len(idx) - 1):
            a, b, c = idx[0], idx[k + 1], idx[k]
            tn = (Vector(P[b]) - Vector(P[a])).cross(Vector(P[c]) - Vector(P[a]))
            if tn.length_squared > 1e-18 and tn.dot(want) < 0.0: b, c = c, b       # (Unity is left-handed: clockwise seen from outside)
            T.append((a, b, c))
    return dict(P=P, N=N, UV=UV, T=T)

def write_bin(path, parts):
    with open(path, 'wb') as bf:
        bf.write(b'GPMG'); bf.write(struct.pack('<i', len(parts)))
        for name, d in parts:
            nb = name.encode('ascii'); bf.write(struct.pack('<B', len(nb)) + nb)
            bf.write(struct.pack('<3f', 0, 0, 0)); bf.write(struct.pack('<2i', len(d['P']), len(d['T'])))
            bf.write(np.asarray(d['P'], dtype='<f4').reshape((-1, 3)).tobytes()); bf.write(np.asarray(d['N'], dtype='<f4').reshape((-1, 3)).tobytes())
            bf.write(np.asarray(d['UV'], dtype='<f4').reshape((-1, 2)).tobytes()); bf.write(np.asarray(d['T'], dtype='<i4').reshape((-1, 3)).tobytes())

def bsdf_image(mat, sock):
    if not mat or not mat.use_nodes: return None
    b = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if not b or not b.inputs[sock].is_linked: return None
    n = b.inputs[sock].links[0].from_node
    for _ in range(6):
        if n.type == 'TEX_IMAGE' and n.image: return n.image
        ins = [i for i in n.inputs if i.is_linked]
        if not ins: return None
        n = next((i for i in ins if i.name in ('Color', 'Image')), ins[0]).links[0].from_node
    return None

def px_of(img, size=2048):
    cp = img.copy(); w, h = cp.size
    if max(w, h) != size: cp.scale(size, size)
    a = np.empty(size * size * 4, dtype=np.float32); cp.pixels.foreach_get(a); bpy.data.images.remove(cp)
    return a.reshape(size, size, 4)

def save_px(arr, path, srgb):
    h, w = arr.shape[:2]; im = bpy.data.images.new("out", w, h, alpha=True); im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    im.pixels.foreach_set(np.ascontiguousarray(arr, dtype=np.float32).ravel()); im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)

def uv_raster(bm, val, size=512):
    """A value per vertex (a function of its place), laid out over the texture by the UVs: size x size, -1 where nothing."""
    uvl = bm.loops.layers.uv.active; img = np.full((size, size), -1.0, dtype=np.float32)
    for f in bm.faces:
        uv = np.array([[l[uvl].uv.x * size, l[uvl].uv.y * size] for l in f.loops]); vv = np.array([val(l.vert.co) for l in f.loops])
        x0, y0 = np.floor(uv.min(0)).astype(int); x1, y1 = np.ceil(uv.max(0)).astype(int)
        x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, size - 1), min(y1, size - 1)
        if x1 < x0 or y1 < y0: continue
        (ax, ay), (bx, by), (cx, cy) = uv; den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den; w1 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den; w2 = 1 - w0 - w1
        m = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
        img[y0:y1 + 1, x0:x1 + 1][m] = (w0 * vv[0] + w1 * vv[1] + w2 * vv[2])[m]
    return img

def textures(ob, key, soot=None):
    mat = ob.data.materials[0] if ob.data.materials else None
    base = px_of(bsdf_image(mat, 'Base Color')); nrm = bsdf_image(mat, 'Normal'); orm = bsdf_image(mat, 'Metallic') or bsdf_image(mat, 'Roughness')
    ms = np.zeros_like(base); ms[..., 3] = 1
    if orm is not None:
        o = px_of(orm); metal = o[..., 2]; rough = o[..., 1]; occ = o[..., 0]
    else:
        metal = np.ones(base.shape[:2]); rough = np.full(base.shape[:2], 0.7); occ = np.ones(base.shape[:2])
    m = metal > 0.5
    # dull metal: anodised aluminium / parkerised steel 0.36-0.52 metallic, 0.22-0.34 smooth; what was not metal (rubber,
    # plastic) stays dielectric and duller still
    ms[..., 0] = np.where(m, 0.36 + 0.16 * np.clip(metal, 0, 1), 0.0)
    ms[..., 1] = np.clip(occ, 0.15, 1.0)
    ms[..., 3] = np.where(m, np.clip(0.22 + 0.12 * (1 - rough), 0.22, 0.34), np.clip(0.10 + 0.20 * (1 - rough), 0.10, 0.30))
    base[..., :3] = base[..., :3] * 0.94                                    # (no bright factory black: a little worn down)
    if soot is not None:
        s = np.clip(soot, 0, 1); big = np.kron(s, np.ones((4, 4)))[:2048, :2048]
        k = 1.0 - 0.55 * big[..., None]; base[..., :3] *= k; ms[..., 3] = ms[..., 3] * (1 - 0.6 * big)
    save_px(base, os.path.join(OUT, f"{key}_base.png"), True)
    if nrm is not None: save_px(px_of(nrm), os.path.join(OUT, f"{key}_normal.png"), False)
    save_px(ms, os.path.join(OUT, f"{key}_ms.png"), False)

def picture(ob, key, views):
    sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'TEXTURE'
    sc.render.resolution_x = 900; sc.render.resolution_y = 600
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    lo = Vector([min((ob.matrix_world @ Vector(c))[i] for c in ob.bound_box) for i in range(3)]); hi = Vector([max((ob.matrix_world @ Vector(c))[i] for c in ob.bound_box) for i in range(3)])
    ctr = (lo + hi) / 2; L = max(hi - lo)
    for name, d, ortho in views:
        d = Vector(d).normalized(); cam.data.type = 'ORTHO' if ortho else 'PERSP'; cam.data.ortho_scale = L * 1.15; cam.data.lens = 50
        cam.location = ctr + d * L * (3 if ortho else 2.2); cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(SHOT, f"{key}_{name}.png"); bpy.ops.render.render(write_still=True)

meta = {}
mp = os.path.join(OUT, "optics_meta.json")
if os.path.exists(mp): meta = {it["key"]: it for it in json.load(open(mp, encoding="utf-8")).get("items", [])}
for sp in SPECS:
    key = sp["key"]
    if ONLY and key not in ONLY: continue
    print(f"[opt] {key}: {sp['src']}", flush=True)
    ob = load(os.path.join(SRC, sp["src"]), sp["L"], sp.get("flip", False))
    bm = bm_of(ob); t_src = len(bm.faces)
    if sp["kind"] == "optic":
        w = window(bm, sp.get("step", 0.002))
        # the front: the larger end (the scope's objective bell); Meshy puts the muzzle at -X
        co = np.array([v.co[:] for v in bm.verts]); lo, hi = co.min(0), co.max(0); Lx = hi[0] - lo[0]
        ef = np.ptp(co[co[:, 0] < lo[0] + 0.08 * Lx][:, 1:], axis=0).max(); er = np.ptp(co[co[:, 0] > hi[0] - 0.08 * Lx][:, 1:], axis=0).max()
        print(f"  window {w['wh'][0]*1000:.1f} x {w['wh'][1]*1000:.1f} mm at {w['cz']*1000:.1f} up, {w['open']*100:.0f} % open, {len(w['glass'])} glass faces; ends -X {ef*1000:.1f} / +X {er*1000:.1f} mm", flush=True)
        gx = [bm.faces[i].calc_center_median().x for i in w["glass"]]
        # all of the glass, not only the faces the 2 mm rays met (a source of millions of faces has its glass in thousands of
        # slivers between them): every face turned along the sight line whose middle lies in the window, in the glass's depth
        Wm0, wlo0, st0 = w["W"], w["lo"], w["step"]; gx0, gx1 = min(gx) - 0.0015, max(gx) + 0.0015
        def in_win(c):
            iy = int((c.y - wlo0.y) / st0); iz = int((c.z - wlo0.z) / st0)
            return 0 <= iz < Wm0.shape[0] and 0 <= iy < Wm0.shape[1] and Wm0[iz, iy]
        dead = [f for f in bm.faces if abs(f.normal.x) > 0.85 and gx0 <= f.calc_center_median().x <= gx1 and in_win(f.calc_center_median())]
        print(f"  glass faces out: {len(dead)} (the rays met {len(w['glass'])})", flush=True)
        bmesh.ops.delete(bm, geom=dead, context='FACES')
        bm.to_mesh(ob.data); bm.free(); ob.data.update()
        ends = None
        if sp.get("scope"):
            # (owner, 14 Dec 2026: "the scope's opening must not be closed") a scope's two lenses are domes, not flat panes -
            # the window's rays leave most of them: each end's cap is taken out to the lens's edge (0.82 of the housing's
            # radius at that end, the last 12 mm), so the tube is open through; GunFactory lays clear glass a little inside
            bm = bm_of(ob); co = np.array([v.co[:] for v in bm.verts]); lo2, hi2 = co.min(0), co.max(0); ends = {}
            for nm_, xe in (("front", lo2[0]), ("rear", hi2[0])):
                near = np.abs(co[:, 0] - xe) < 0.005
                Rend = float(np.hypot(co[near, 1] - w["cy"], co[near, 2] - w["cz"]).max()); rl = 0.82 * Rend
                cap = [f for f in bm.faces if abs(f.calc_center_median().x - xe) < 0.012 and math.hypot(f.calc_center_median().y - w["cy"], f.calc_center_median().z - w["cz"]) < rl]
                bmesh.ops.delete(bm, geom=cap, context='FACES'); ends[nm_] = rl
                print(f"  {nm_} cap out: {len(cap)} faces within {rl*1000:.1f} mm of the axis (housing {Rend*1000:.1f} mm)", flush=True)
            bm.to_mesh(ob.data); bm.free(); ob.data.update()
        bm = bm_of(ob); w2 = window(bm, sp.get("step", 0.002))
        print(f"  after the glass is out: {w2['open']*100:.0f} % open, {len(w2['glass'])} glass faces left", flush=True)
        zs, cx0, cx1, nh = seat(bm, w["cy"]); bm.free()
        # keep: the window's rim (within 3 mm of its outline, across the whole length) and the clamp
        Wm, wlo, st = w["W"], w["lo"], w["step"]
        def near_rim(c):
            iy = int((c.y - wlo.y) / st); iz = int((c.z - wlo.z) / st)
            for a in range(-2, 3):
                for b in range(-2, 3):
                    j, k = iz + a, iy + b
                    if 0 <= j < Wm.shape[0] and 0 <= k < Wm.shape[1] and Wm[j, k] != (Wm[iz, iy] if 0 <= iz < Wm.shape[0] and 0 <= iy < Wm.shape[1] else False): return True
            return c.z < zs + 0.004
        t0 = decimate(ob, sp["tris"], near_rim)
        xm = (cx0 + cx1) / 2
        def xf(c): return to_unity(Vector((c.x - xm, c.y - w["cy"], c.z - zs)))
        bm = bm_of(ob); d = arrays(bm, xf)
        P = np.array(d["P"]); gz = [-(x - xm) for x in gx]
        m = dict(kind="optic", src=sp["src"], tris=len(d["T"]), srcTris=t_src, opticCenterY=round(w["cz"] - zs, 5),
                 windowW=round(w["wh"][0], 5), windowH=round(w["wh"][1], 5),
                 lensFrontZ=round(float(max(gz)), 5), lensRearZ=round(float(min(gz)), 5),
                 rearZ=round(float(P[:, 2].min()), 5), frontZ=round(float(P[:, 2].max()), 5),
                 eyeZ=round(float(P[:, 2].min()) - 0.008, 5), railClampY=0.0, clampLen=round(cx1 - cx0, 5),
                 width=round(float(np.ptp(P[:, 0])), 5), height=round(float(P[:, 1].max()), 5), bottomY=round(float(P[:, 1].min()), 5), seatRays=nh)
        if ends:
            m.update(lensFrontZ=round(m["frontZ"] - 0.004, 5), lensRearZ=round(m["rearZ"] + 0.004, 5), lensFrontR=round(ends["front"], 5), lensRearR=round(ends["rear"], 5))
        textures(ob, key)
    else:
        c = can_axis(bm)
        print(f"  can: radius {c['rmax']*1000:.1f} mm, ends -X {c['prof_front']*1000:.1f} / +X {c['prof_rear']*1000:.1f} mm, thread stub {c['stub']*1000:.1f} mm", flush=True)
        t0 = decimate(ob, sp["tris"], None); bm.free()
        def xf(v): return to_unity(Vector((v.x - c["seat_x"], v.y - c["cy"], v.z - c["cz"])))
        bm = bm_of(ob); d = arrays(bm, xf); P = np.array(d["P"])
        front = float(P[:, 2].max())
        m = dict(kind="can", src=sp["src"], tris=len(d["T"]), srcTris=t_src, canLength=round(front, 5), canFrontZ=round(front, 5),
                 canRadius=round(float(c["rmax"]), 5), stub=round(float(c["stub"]), 5), rearZ=round(float(P[:, 2].min()), 5))
        soot = uv_raster(bm, lambda v: max(0.0, 1.0 - (front - xf(v).z) / 0.015))
        soot[soot < 0] = 0; textures(ob, key, soot)
    write_bin(os.path.join(OUT, f"{key}.bin"), [("body", d)])
    m["key"] = key; meta[key] = m; bm.free()
    print(f"  [{key}] {json.dumps(m)}", flush=True)
    # check pictures, in the game's axes (the object turned as it will stand)
    ob.rotation_euler = (0, 0, 0)
    picture(ob, key, [("side", (0, 1, 0.0001), True), ("rear", (1, 0.0001, 0.0001), True), ("three_quarter", (0.8, 0.9, 0.5), False)])
# (a list, for Unity's JsonUtility: GunFactory.OpticInfo reads it)
json.dump({"items": [meta[k] for k in sorted(meta)]}, open(mp, "w", encoding="utf-8"), indent=1)
print("[opt] done", list(meta.keys()), flush=True)
