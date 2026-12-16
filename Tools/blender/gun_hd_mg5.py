"""The HK MG5 from its full source (16 Dec 2026, owner: "every screw, slot, corner and edge as in the photographs").

The generated source (D:/Alkarama/mg_source/hk_mg5.glb, 1.42 million triangles) already has all the photographs show; the game
had 70 thousand of them with the texture stretched over it, later cut up and replaced by plain blocks made in code. Here the
source itself is the gun: cut into its moving parts along its own seams, brought down to ~100 thousand triangles with the
sights and the rail kept, unwrapped anew, and everything the triangles no longer hold - rivets, slots, the pouch's weave, the
grip's stipple - baked from the full source into one 4K set. The source's own maker's mark, a garbled lump, is laid flat and
"MK" stands there in real letters, "MK MG5" on the top cover's side.

  blender -b -P Tools/blender/gun_hd_mg5.py -- <out dir>
Writes hk_mg5.bin (body, cover, mag, belt (empty: MgBelt draws it), sight (the folding leaf), handle), _base/_normal/_ms.png
and hd_mg5.json (the anchors measured). Weapon space: x right, y up, z to the muzzle, metres; in Blender (-z, x, y).
"""
import bpy, bmesh, sys, os, json, struct, math, time
import numpy as np
from mathutils import Vector
OUT = sys.argv[sys.argv.index('--') + 1]; SRC = r"D:\Alkarama\mg_source\hk_mg5.glb"; TEX = int(os.environ.get("TEX", 4096)); os.makedirs(OUT, exist_ok=True)
T0 = time.time()
def log(*a): print(f"[mg5hd {time.time() - T0:5.0f}s]", *a, flush=True)
L = 1.120; GRIP_F = 0.295
toU = lambda B: np.stack([B[:, 1], B[:, 2], -B[:, 0]], 1)
toB = lambda U: np.stack([-U[:, 2], U[:, 0], U[:, 1]], 1)
def co(me):
    a = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', a); return a.reshape(-1, 3).astype(np.float64)
def setco(me, B): me.vertices.foreach_set('co', B.astype(np.float32).ravel()); me.update()
def active(o): bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o

bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=SRC); sc = bpy.context.scene
hi = next(o for o in sc.objects if o.type == 'MESH'); active(hi); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bm = bmesh.new(); bm.from_mesh(hi.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.to_mesh(hi.data); bm.free()
if hi.data.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
U = toU(co(hi.data)); U *= L / (U[:, 2].max() - U[:, 2].min()); z0 = U[:, 2].min()
m = (U[:, 2] >= z0 + L * .94) & (U[:, 2] <= z0 + L * .995); bore = (U[m, 1].min() + U[m, 1].max()) / 2
m = (U[:, 2] >= z0 + L * .05) & (U[:, 2] <= z0 + L * .35); U += [-np.median(U[m, 0]), .045 - bore, -.075 - (z0 + L * GRIP_F)]
# the muzzle's and the rail's middles: the gun's x = 0 is the barrel's
m = U[:, 2] > .62; bx = (U[m, 0].min() + U[m, 0].max()) / 2; log("barrel x", bx); U[:, 0] -= bx
log("verts", len(U), "bounds", U.min(0).round(4), U.max(0).round(4))

# ---- the charging handle: the generator drew the photograph's end-on view of it 6 cm out of the gun. 14 mm now
h = (U[:, 0] > .036) & (U[:, 2] > .106) & (U[:, 2] < .152) & (U[:, 1] > .022) & (U[:, 1] < .058); U[h, 0] = .036 + (U[h, 0] - .036) * (.014 / (U[h, 0].max() - .036)); HANDLE_TIP = (U[h].min(0) + U[h].max(0)) / 2
# ---- the maker's mark laid flat: the points of its box onto the plane of the wall round it
def flat(side, zr, yr, ring=.004):
    s = U[:, 0] * side > .012; iz = lambda g: (U[:, 2] > zr[0] - g) & (U[:, 2] < zr[1] + g) & (U[:, 1] > yr[0] - g) & (U[:, 1] < yr[1] + g)
    box = s & iz(0); rim = s & iz(ring) & ~box; A = np.c_[U[rim, 1], U[rim, 2], np.ones(rim.sum())]; x = U[rim, 0]; w = np.ones(len(x), bool)
    for _ in range(6): k = np.linalg.lstsq(A[w], x[w], rcond=None)[0]; r = x - A @ k; w = np.abs(r - np.median(r)) < max(.0002, 1.5 * np.abs(r - np.median(r)).mean())
    before = np.abs(U[box, 0] - np.c_[U[box, 1], U[box, 2], np.ones(box.sum())] @ k).max(); U[box, 0] = np.c_[U[box, 1], U[box, 2], np.ones(box.sum())] @ k
    log("mark flattened, side", side, "verts", int(box.sum()), "relief was %.2f mm" % (before * 1000)); return k
KL = flat(-1, (-.0935, -.0625), (-.0035, .0185)); KR = flat(1, (-.0935, -.0625), (-.0035, .0185))
setco(hi.data, toB(U))

# ---- the belt: whole rounds in links are drawn by MgBelt on this very path; the fused ones go
PATH = np.array([[-.013, .0585], [-.023, .057], [-.037, .055], [-.050, .049], [-.056, .038], [-.061, .025], [-.065, .011], [-.066, -.0025], [-.068, -.017]])
PATH = PATH - [bx, 0]
def dpath(p):
    d = np.full(len(p), 9.)
    for a, b in zip(PATH, PATH[1:]): ab = b - a; t = np.clip(((p - a) @ ab) / (ab @ ab), 0, 1); d = np.minimum(d, np.linalg.norm(p - a - t[:, None] * ab, axis=1))
    return d
me = hi.data; nf = len(me.polygons); cen = np.empty(nf * 3, np.float32); me.polygons.foreach_get('center', cen); c = toU(cen.reshape(-1, 3).astype(float))
belt = (c[:, 2] > .040) & (c[:, 2] < .1335) & (dpath(c[:, :2]) < .0088) & (c[:, 1] < .0665) & (c[:, 0] < -.016)
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table(); bmesh.ops.delete(bm, geom=[bm.faces[i] for i in np.nonzero(belt)[0]], context='FACES')
# what the cut left hanging (bits of rounds): loose islands under 3 cm
seen = set(); junk = []
for f in bm.faces:
    if f in seen: continue
    st = [f]; isl = []; seen.add(f)
    while st:
        g = st.pop(); isl.append(g)
        for e in g.edges:
            for k in e.link_faces:
                if k not in seen: seen.add(k); st.append(k)
    if len(isl) < 6000: junk += isl
log("belt faces off", int(belt.sum()), "loose bits off", len(junk)); bmesh.ops.delete(bm, geom=junk, context='FACES'); bm.to_mesh(me); bm.free()

# ---- the sights as they are on the mesh: the ring's hole and the front post
U = toU(co(me)); r = U[(U[:, 2] > -.115) & (U[:, 2] < -.075) & (U[:, 1] > .1215) & (np.abs(U[:, 0]) < .02)]
ring = np.array([(r[:, 0].min() + r[:, 0].max()) / 2, 0, (r[:, 2].min() + r[:, 2].max()) / 2]); w = (r[:, 0].max() - r[:, 0].min()) / 2; ring[1] = r[:, 1].max() - w
f = U[(U[:, 2] > .455) & (U[:, 2] < .51) & (U[:, 1] > .100)]; log("rear ring centre", ring.round(4), "outer r", round(w, 4)); log("front sight box", f.min(0).round(4), f.max(0).round(4))

low = hi.copy(); low.data = hi.data.copy(); sc.collection.objects.link(low); low.name = 'low'; low.data.materials.clear()
while low.data.uv_layers: low.data.uv_layers.remove(low.data.uv_layers[0])
# ---- down in tiers (tier_decimate's way: each class alone, the others frozen)
def classes():
    V = toU(co(low.data)); s = ((np.abs(V[:, 2] + .095) < .030) & (V[:, 1] > .098)) | ((V[:, 2] > .452) & (V[:, 2] < .512) & (V[:, 1] > .074))
    top = (V[:, 1] > .030) & (V[:, 2] > -.175) & (V[:, 2] < .20); return np.where(s, 2, np.where(top, 1, 0))
def counts(cl):
    md = low.data; t = np.empty(len(md.polygons) * 3, np.int64); md.polygons.foreach_get('vertices', t); k = cl[t.reshape(-1, 3)].max(1); return [int((k == i).sum()) for i in range(3)]
active(low); budget = [int(v) for v in os.environ.get("TIERS", "56000,38000,11000").split(',')]
for t in (0, 1, 2):
    cl = classes(); n = counts(cl); tot = sum(n)
    if n[t] <= budget[t]: continue
    vg = low.vertex_groups.new(name='t'); vg.add(np.nonzero(cl == t)[0].tolist(), 1., 'REPLACE'); vg.add(np.nonzero(cl != t)[0].tolist(), 0., 'REPLACE')
    d = low.modifiers.new('d', 'DECIMATE'); d.use_collapse_triangulate = True; d.vertex_group = 't'; d.vertex_group_factor = 1000.; d.ratio = (tot - n[t] + budget[t]) / tot
    bpy.ops.object.modifier_apply(modifier='d'); low.vertex_groups.remove(low.vertex_groups['t']); log("tier", t, n, "->", counts(classes()))

# ---- the parts, cut along the gun's own seams and the cuts closed
CY, CYB = .0535, .0630                      # under the cover's skirt; over the belt's channel
planes = [((0, 1, 0), (0, CY, 0)), ((0, 1, 0), (0, CYB, 0)), ((0, 1, 0), (0, .0785, 0)), ((0, 0, 1), (0, 0, .0430)), ((0, 0, 1), (0, 0, .1360)), ((0, 0, 1), (0, 0, .1500)), ((0, 0, 1), (0, 0, -.1235)), ((0, 0, 1), (0, 0, -.1380)),
          ((0, 1, 0), (0, -.0125, 0)), ((0, 0, 1), (0, 0, .0400)), ((0, 1, 0), (0, .1125, 0))]
BOX = [lambda p: -.14 < p[2] < .152 and .05 < p[1] < .10] * 8 + [lambda p: .036 < p[2] < .155 and p[1] < .0] * 2 + [lambda p: -.115 < p[2] < -.075 and p[1] > .108]
bm = bmesh.new(); bm.from_mesh(low.data)
for (n, q), box in zip(planes, BOX):
    n = Vector((-n[2], n[0], n[1])); q = Vector((-q[2], q[0], q[1])); fs = [f for f in bm.faces if box(lambda_c := (f.calc_center_median().y, f.calc_center_median().z, -f.calc_center_median().x))]
    g = list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs; bmesh.ops.bisect_plane(bm, geom=g, plane_co=q, plane_no=n, dist=1e-7)
bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.faces.ensure_lookup_table()
def part(x, y, z):
    if -.115 < z < -.075 and y > .1125: return 'sight'
    if .040 < z < .155 and y < -.0125: return 'mag'
    if -.1235 < z < .043 and y > CY and abs(x) < .060: return 'cover'
    if .043 <= z < .136 and y > CYB: return 'cover'
    if .136 <= z < .150 and y > CY and -.03 < x < .032: return 'cover'
    if -.138 < z <= -.1235 and y > .0785: return 'cover'
    return 'body'
lay = bm.faces.layers.int.new('part'); NAMES = ['body', 'cover', 'mag', 'belt', 'sight', 'handle']; cap = bm.faces.layers.int.new('cap')
for f in bm.faces: p = f.calc_center_median(); f[lay] = NAMES.index(part(p.y, p.z, -p.x))
# the handle's slide on the right wall
for f in bm.faces:
    p = f.calc_center_median(); x, y, z = p.y, p.z, -p.x
    if f[lay] == 0 and x > .0315 and .036 < z < .142 and .026 < y < .058: f[lay] = 5
from collections import Counter
log("parts", {NAMES[k]: v for k, v in Counter(f[lay] for f in bm.faces).items()})
for pi in (0, 1, 2, 4, 5):
    E = [e for e in bm.edges if len(e.link_faces) == 2 and (e.link_faces[0][lay] == pi) != (e.link_faces[1][lay] == pi)]
    if not E: continue
    vm = {}; es = []
    for e in E:
        vs = []
        for v in e.verts:
            if v not in vm: vm[v] = bm.verts.new(v.co)
            vs.append(vm[v])
        try: es.append(bm.edges.new(vs))
        except ValueError: pass
    # plane by plane: the cut's loops filled with their holes
    done = 0; grp = {}
    for e in es:
        a, b = e.verts; k = None
        for ax, name in ((0, 'z'), (2, 'y')):
            if abs(a.co[ax] - b.co[ax]) < 2e-6: k = (name, round(a.co[ax], 5)); break
        grp.setdefault(k, []).append(e)
    for k, g in grp.items():
        if k is None or len(g) < 3: continue
        nv = Vector((1, 0, 0)) if k[0] == 'z' else Vector((0, 0, 1)); res = bmesh.ops.triangle_fill(bm, edges=g, use_beauty=True, use_dissolve=False, normal=nv); fs = [x for x in res['geom'] if isinstance(x, bmesh.types.BMFace)]
        # facing away from the part
        mid = sum((f.calc_center_median() for f in fs), Vector()) / max(1, len(fs)); ax = 0 if k[0] == 'z' else 2; others = [f.calc_center_median()[ax] for e in E for f in e.link_faces if f[lay] == pi and abs(e.verts[0].co[ax] - (-0 + mid[ax])) < 1e-4]
        out = 1 if (np.mean(others) if others else 0) < mid[ax] else -1
        for f in fs:
            f.normal_update(); f[lay] = pi; f[cap] = 1
            if f.normal[ax] * out < 0: f.normal_flip()
        done += len(fs)
    log("closed", NAMES[pi], done, "faces on", len(E), "cut edges,", len(grp), "planes")
bmesh.ops.split_edges(bm, edges=[e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0][lay] != e.link_faces[1][lay]])
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS'); bm.to_mesh(low.data); bm.free(); log("low triangles", len(low.data.polygons))

# ---- unwrap, shade
active(low); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=math.radians(76), island_margin=0.0012, area_weight=0.6, correct_aspect=True, scale_to_bounds=False)
bpy.ops.uv.average_islands_scale()
# the receiver, the cover and the sights - the part before the eye - a quarter finer than the rest
b2 = bmesh.from_edit_mesh(low.data); ul = b2.loops.layers.uv.active; seen = set()
for f0 in b2.faces:
    if f0 in seen: continue
    st = [f0]; isl = []; seen.add(f0)
    while st:
        g = st.pop(); isl.append(g)
        for l in g.loops:
            o = l.link_loop_radial_next
            if o is l or o.face in seen: continue
            if (l[ul].uv - o.link_loop_next[ul].uv).length < 1e-6 and (l.link_loop_next[ul].uv - o[ul].uv).length < 1e-6: seen.add(o.face); st.append(o.face)
    m = sum((g.calc_center_median() for g in isl), Vector()) / len(isl); k = 1.28 if (-.215 < -m.x < .20 and m.z > -.002) else (.85 if m.z < -.02 and -m.x > .17 else 1.)
    for g in isl:
        for l in g.loops: l[ul].uv *= k
bmesh.update_edit_mesh(low.data); bpy.ops.uv.pack_islands(margin_method='FRACTION', margin=0.0012, rotate=True, rotate_method='ANY', shape_method='CONCAVE', scale=True); bpy.ops.object.mode_set(mode='OBJECT')
low.data.shade_smooth(); low.data.set_sharp_from_angle(angle=math.radians(50)); wn = low.modifiers.new('w', 'WEIGHTED_NORMAL'); wn.keep_sharp = True; bpy.ops.object.modifier_apply(modifier='w')
uvp = np.empty(len(low.data.loops) * 2, np.float32); low.data.uv_layers[0].data.foreach_get('uv', uvp); q = uvp.reshape(-1, 3, 2); a = np.abs(np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])).sum() / 2; log("sheet used %.0f %%" % (a * 100))

# ---- the marks, in real letters on the walls (baked with the rest)
def mat(name, col, rough, metal):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*[(v / 255) ** 2.2 for v in col], 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal; return m
font = bpy.data.fonts.load(r"C:\Windows\Fonts\arialbd.ttf")
marks = []
def text(s, size, side, z, y, x, depth, m, sx=1., bev=.00008):
    cu = bpy.data.curves.new(s, 'FONT'); cu.body = s; cu.font = font; cu.size = size; cu.extrude = depth; cu.bevel_depth = bev; cu.bevel_resolution = 2; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.resolution_u = 8
    o = bpy.data.objects.new(s, cu); sc.collection.objects.link(o); o.location = (-z, x, y); o.rotation_euler = (math.pi / 2, 0, 0 if side < 0 else math.pi); o.scale = (sx, 1, 1)
    active(o); bpy.ops.object.convert(target='MESH'); o = bpy.context.active_object; o.data.materials.clear(); o.data.materials.append(m); marks.append(o)
tan = mat('tan', (146, 116, 74), .62, 0.); ink = mat('ink', (58, 47, 32), .7, 0.)
for side, K in ((-1, KL), (1, KR)): text("MK", .0162, side, -.078, .0075, float(K @ [.0075, -.078, 1]), .00035, tan, 1.12, .00015)
ch = U[(np.abs(U[:, 2] + .015) < .04) & (np.abs(U[:, 1] - .0705) < .004)]; xl = np.median(ch[ch[:, 0] < -.012][:, 0]); log("cover's left wall", xl)
text("MK MG5", .0078, -1, -.030, .0722, float(xl), .00022, ink, 1.1); text("7.62 x 51 mm  NATO", .0040, -1, -.030, .0655, float(xl), .00020, ink, 1.05)

# the marks' ground: plain paint there, without the old mark's print and bump in the source's own sheets
plain = mat('plain', (146, 116, 74), .62, 0.); hi.data.materials.append(plain); pi_ = len(hi.data.materials) - 1
me = hi.data; nf = len(me.polygons); cen = np.empty(nf * 3, np.float32); me.polygons.foreach_get('center', cen); c = toU(cen.reshape(-1, 3).astype(float)); mi = np.zeros(nf, np.int32)
mi[(np.abs(c[:, 0]) > .012) & (c[:, 2] > -.0935) & (c[:, 2] < -.0625) & (c[:, 1] > -.0035) & (c[:, 1] < .0185)] = pi_; me.polygons.foreach_set('material_index', mi); me.update()

# ---- the bake
for m_ in hi.data.materials: log("material nodes", [n.type for n in m_.node_tree.nodes])
sc.render.engine = 'CYCLES'
try:
    p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'OPTIX'; p.get_devices(); [setattr(d, 'use', True) for d in p.devices]; sc.cycles.device = 'GPU'
except Exception as e: log("gpu:", e)
lm = bpy.data.materials.new('low'); lm.use_nodes = True; low.data.materials.append(lm); tn = lm.node_tree.nodes.new('ShaderNodeTexImage'); lm.node_tree.nodes.active = tn
def image(n, data): im = bpy.data.images.new(n, TEX, TEX, alpha=True, float_buffer=data); im.colorspace_settings.name = 'Non-Color' if data else 'sRGB'; im.generated_color = (0, 0, 0, 0); return im
def emit(which):
    for m_ in {m for o in [hi] + marks for m in o.data.materials}:
        nt = m_.node_tree; b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'); out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
        e = nt.nodes.get('EM') or nt.nodes.new('ShaderNodeEmission'); e.name = 'EM'; col = e.inputs['Color']
        for l in list(col.links): nt.links.remove(l)
        def src(k, c):
            if b.inputs[k].is_linked: nt.links.new(b.inputs[k].links[0].from_socket, c)
            else: v = b.inputs[k].default_value; c.default_value = v
        if which == 'base': src('Base Color', col)
        else:
            cb = nt.nodes.get('CB') or nt.nodes.new('ShaderNodeCombineColor'); cb.name = 'CB'; src('Metallic', cb.inputs[0]); src('Roughness', cb.inputs[1]); nt.links.new(cb.outputs[0], col)
        nt.links.new(e.outputs[0], out.inputs['Surface'])
def restore():
    for m_ in {m for o in [hi] + marks for m in o.data.materials}: nt = m_.node_tree; nt.links.new(next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED').outputs[0], next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL').inputs['Surface'])
bpy.ops.object.select_all(action='DESELECT')
for o in [hi] + marks: o.select_set(True)
low.select_set(True); bpy.context.view_layer.objects.active = low; B = sc.render.bake; B.margin = 12; B.margin_type = 'EXTEND'
def save(im):
    if not im.is_float: im.filepath_raw = f"{OUT}/raw_{im.name}.png"; im.file_format = 'PNG'; im.save(); return
    a = np.empty(TEX * TEX * 4, np.float32); im.pixels.foreach_get(a); np.save(f"{OUT}/raw_{im.name}.npy", a.reshape(TEX, TEX, 4)[::-1, :, :3].astype(np.float16))
def bake(kind, im, spp, **k): tn.image = im; sc.cycles.samples = spp; bpy.ops.object.bake(type=kind, use_selected_to_active=True, cage_extrusion=.0011, max_ray_distance=.0030, use_clear=True, **k); save(im); log("baked", im.name)
emit('base'); bake('EMIT', image('base', False), 4); emit('ms'); bake('EMIT', image('mr', True), 4); restore(); bake('NORMAL', image('normal', True), 8, normal_space='TANGENT')
# occlusion on the parts as they stand together, from the finished low mesh
for o in [hi] + marks: o.hide_render = True
bpy.ops.object.select_all(action='DESELECT'); low.select_set(True); im = image('ao', True); tn.image = im; sc.cycles.samples = 96
w = sc.world or bpy.data.worlds.new('w'); sc.world = w; w.light_settings.distance = .03; bpy.ops.object.bake(type='AO', use_clear=True); save(im); log("baked ao")

# ---- out: the parts
md = low.data; n = len(md.polygons); t = np.empty(n * 3, np.int64); md.polygons.foreach_get('vertices', t); P = toU(co(md)); N = np.empty(n * 9, np.float32); md.corner_normals.foreach_get('vector', N); N = toU(N.reshape(-1, 3).astype(float)); uv = uvp.reshape(-1, 2)
pt = np.empty(n, np.int32); md.attributes['part'].data.foreach_get('value', pt); cp = np.empty(n, np.int32); md.attributes['cap'].data.foreach_get('value', cp)
HINGE = np.array([0, .0745, .1427]); mp = P[t.reshape(-1, 3)[pt == 2].ravel()]; MAG = np.array([-.0085, -.009, .1019])      # (the node the reload's hand knows); hp = P[t.reshape(-1, 3)[pt == 5].ravel()]
piv = dict(body=np.zeros(3), cover=HINGE, mag=MAG, belt=np.zeros(3), sight=np.array([ring[0], .1135, ring[2]]), handle=HANDLE_TIP); js = dict(tris={}, pivots={k: v.round(5).tolist() for k, v in piv.items()}, ring=ring.round(5).tolist(), front_box=[f.min(0).round(4).tolist(), f.max(0).round(4).tolist()] if hasattr(f, 'min') else None, path=PATH.round(4).tolist())
with open(f"{OUT}/hk_mg5.bin", 'wb') as o:
    o.write(b'GPMG' + struct.pack('<i', len(NAMES)))
    for i, nm in enumerate(NAMES):
        sel = np.nonzero(pt == i)[0]; js['tris'][nm] = int(len(sel)); lp = (sel[:, None] * 3 + [0, 2, 1]).ravel(); A = np.c_[P[t[lp]] - piv[nm], N[lp], uv[lp]].astype('<f4') if len(sel) else np.zeros((0, 8), '<f4')
        V, inv = np.unique(np.round(A, 5), axis=0, return_inverse=True) if len(A) else (A, np.zeros(0, int)); V = V.astype('<f4'); b = nm.encode()
        o.write(bytes([len(b)]) + b + piv[nm].astype('<f4').tobytes() + struct.pack('<ii', len(V), len(sel)) + V[:, :3].tobytes() + V[:, 3:6].tobytes() + V[:, 6:].tobytes() + inv.reshape(-1).astype('<i4').tobytes())
np.savez(f"{OUT}/low.npz", P=P, t=t.reshape(-1, 3), uv=uv, part=pt, cap=cp, N=N); json.dump(js, open(f"{OUT}/hd_mg5.json", 'w'), indent=1); bpy.ops.wm.save_as_mainfile(filepath=f"{OUT}/mg5.blend"); log("done", js['tris'])
