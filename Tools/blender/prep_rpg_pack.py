# The two-round RPG pack (owner, 11 Dec 2026: "حقيبة الRBG.glb" - a Meshy pack, one 93k-triangle mesh, 4K PBR, the two
# PG-7V rounds standing in a pouch on its LEFT side). Split, sized and marked for WeaponController.BuildRocketPack:
#   - PackBody, RocketSlot_0 (the outer round, away from his back), RocketSlot_1 (the inner one): the rounds cut from the
#     pouch at its rim (z 0.225 in the source's units: above it, at x < -0.29, there is nothing but the two rounds), split
#     where the two meet (y 0.043);
#   - EmptyPocket_0/1: a cloth floor at each pocket's mouth (the pouch's own colour), hidden inside the round while it is there;
#   - GrabPoint_i (the neck under the warhead, where his fist closes), RocketTop_i / RocketBottom_i (its axis),
#     BackCenter / BackUp / Front (the back panel's middle, up along it, and the outer face): Unity orients and lays the
#     pack on his carrier from these, whatever the axes become on the way in;
#   - scaled so the warhead is the PG-7V's 85 mm (0.20 units across here -> 0.425), the origin at BackCenter.
# Also writes the three maps for URP/Lit: <name>_base.png, <name>_normal.png, <name>_ms.png (metallic R, smoothness A).
# Run: blender -b -P Tools/blender/prep_rpg_pack.py -- <src.glb> <out dir>
import bpy, bmesh, sys, os
import numpy as np
from mathutils import Vector

src, out = sys.argv[sys.argv.index('--') + 1:][:2]
os.makedirs(out, exist_ok=True)
NAME = 'rpg_pack_2'
RIM, XCUT, SCALE = 0.225, -0.29, 0.425

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
o = [x for x in bpy.data.objects if x.type == 'MESH'][0]
bpy.context.view_layer.objects.active = o; o.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = o.data
V = np.array([v.co[:] for v in me.vertices])

# the rounds' two axes: the centre of each in bands up its length
rk = V[(V[:, 0] < XCUT) & (V[:, 2] > RIM + 0.02)]
YS = 0.5 * (rk[:, 1].min() + rk[:, 1].max())
def axis(sel):
    pts = rk[sel(rk)]
    cs = []
    for z in (0.30, 0.45, 0.60, 0.75):
        b = pts[np.abs(pts[:, 2] - z) < 0.02]
        cs.append(((b[:, 0].min() + b[:, 0].max()) / 2, (b[:, 1].min() + b[:, 1].max()) / 2, z, (b[:, 0].max() - b[:, 0].min()) / 2))
    cs = np.array(cs)
    top = pts[:, 2].max()
    # a straight line through the centres
    A = np.vstack([cs[:, 2], np.ones(len(cs))]).T
    kx, bx = np.linalg.lstsq(A, cs[:, 0], rcond=None)[0]; ky, by = np.linalg.lstsq(A, cs[:, 1], rcond=None)[0]
    at = lambda z: Vector((kx * z + bx, ky * z + by, z))
    rim_r = np.max(np.hypot(pts[np.abs(pts[:, 2] - (RIM + 0.03)) < 0.02][:, 0] - at(RIM + 0.03).x, pts[np.abs(pts[:, 2] - (RIM + 0.03)) < 0.02][:, 1] - at(RIM + 0.03).y))
    return at, top, cs[:, 3].max(), rim_r
ax0 = axis(lambda p: p[:, 1] < YS); ax1 = axis(lambda p: p[:, 1] >= YS)
print('[pack] split y %.3f; round 0 belly r %.3f rim r %.3f top %.3f; round 1 belly r %.3f rim r %.3f top %.3f' % (YS, ax0[2], ax0[3], ax0[1], ax1[2], ax1[3], ax1[1]), flush=True)

# the faces of each round: centroid above the rim, out past the cut
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
slot = {}
for f in bm.faces:
    c = f.calc_center_median()
    if c.z > RIM and c.x < XCUT: slot[f.index] = 0 if c.y < YS else 1
bm.free()
# three copies of the mesh, each keeping only its own faces
names = {0: 'PackBody', 1: 'RocketSlot_0', 2: 'RocketSlot_1'}
byix = {}
for k in (0, 1, 2):
    ob = o if k == 0 else o.copy()
    if k: ob.data = o.data.copy(); bpy.context.collection.objects.link(ob)
    byix[k] = ob
for k, ob in byix.items():
    bmk = bmesh.new(); bmk.from_mesh(ob.data); bmk.faces.ensure_lookup_table()
    kill = [f for f in bmk.faces if (slot.get(f.index, -1) + 1) != k]
    bmesh.ops.delete(bmk, geom=kill, context='FACES')
    bmk.to_mesh(ob.data); bmk.free()
    ob.name = names[k]; ob.data.name = names[k]
body = byix[0]
print('[pack] faces: body %d, round 0 %d, round 1 %d' % (len(body.data.polygons), len(byix[1].data.polygons), len(byix[2].data.polygons)), flush=True)

# the back panel and the outer face (the straps' side is +y: against his back)
B = np.array([v.co[:] for v in body.data.vertices])
core = B[B[:, 0] > -0.25]
xc, zc = (core[:, 0].min() + core[:, 0].max()) / 2, (core[:, 2].min() + core[:, 2].max()) / 2
mid = core[(np.abs(core[:, 0] - xc) < 0.12) & (np.abs(core[:, 2] - zc) < 0.15)]
back_y = np.percentile(mid[:, 1], 97); front_y = np.percentile(mid[:, 1], 3)
back_c = Vector((xc, back_y, zc))

# the pocket floors: a shallow cup at each mouth, the pouch's colour (UV of a pouch point just under the rim)
uvl = body.data.uv_layers.active.data
pouch_uv = None
for poly in body.data.polygons:
    c = poly.center
    if c.x < XCUT - 0.05 and RIM - 0.10 < c.z < RIM - 0.04:
        pouch_uv = uvl[poly.loop_indices[0]].uv.copy(); break
def floor(name, at, r):
    bmf = bmesh.new(); n = 20
    ctr = at(RIM - 0.04); ring = []
    cv = bmf.verts.new(ctr)
    for i in range(n):
        a = 2 * np.pi * i / n
        ring.append(bmf.verts.new(at(RIM) + Vector((np.cos(a) * r, np.sin(a) * r, 0))))
    for i in range(n): bmf.faces.new((cv, ring[(i + 1) % n], ring[i]))
    m = bpy.data.meshes.new(name); bmf.to_mesh(m); bmf.free()
    ob = bpy.data.objects.new(name, m); bpy.context.collection.objects.link(ob)
    m.materials.append(body.data.materials[0]); m.uv_layers.new()
    for l in m.uv_layers.active.data: l.uv = pouch_uv if pouch_uv is not None else (0.5, 0.5)
    return ob
floor('EmptyPocket_0', ax0[0], ax0[3] * 0.92); floor('EmptyPocket_1', ax1[0], ax1[3] * 0.92)

def empty(name, p):
    e = bpy.data.objects.new(name, None); e.location = p; bpy.context.collection.objects.link(e); return e
for i, a in enumerate((ax0, ax1)):
    empty(f'GrabPoint_{i}', a[0](0.30)); empty(f'RocketTop_{i}', a[0](a[1])); empty(f'RocketBottom_{i}', a[0](RIM))
empty('BackCenter', back_c); empty('BackUp', back_c + Vector((0, 0, 0.25))); empty('Front', Vector((xc, front_y, zc)))
empty('Right', back_c + Vector((0.25, 0, 0)))          # (the wearer's right: the rounds are at -x, his left)

# to the PG-7V's size, the origin on the back panel
for ob in list(bpy.data.objects):
    ob.location = (ob.location - back_c) * SCALE
    if ob.type == 'MESH':
        for v in ob.data.vertices: v.co = v.co * SCALE
    else: pass
for ob in bpy.data.objects:
    if ob.type == 'MESH':
        # the mesh coordinates were scaled about 0; move them so the object sits where it was relative to back_c
        for v in ob.data.vertices: v.co = v.co - back_c * SCALE
        ob.location = (0, 0, 0)
B2 = np.array([v.co[:] for v in body.data.vertices])
print('[pack] scaled: body %.3f x %.3f x %.3f m; the rounds stand %.3f m over its top' % (*(B2.max(0) - B2.min(0)), (max(ax0[1], ax1[1]) - core[:, 2].max()) * SCALE), flush=True)

# the maps for URP/Lit
img = {i.name: i for i in bpy.data.images}
def px(im):
    a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], im.channels); return a
def save(arr, path):
    h, w, c = arr.shape
    im = bpy.data.images.new(os.path.basename(path), w, h, alpha=(c == 4)); im.pixels = arr.astype(np.float32).ravel()
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
base = px(img['texture_0'])
L = base[..., :3].mean(-1)
print('[pack] albedo: mean %.3f, under 0.05: %.2f %%, under 0.10: %.2f %%' % (L.mean(), (L < 0.05).mean() * 100, (L < 0.10).mean() * 100), flush=True)
save(base, os.path.join(out, NAME + '_base.png'))
save(px(img['normal']), os.path.join(out, NAME + '_normal.png'))
mr = px(img['texture_0_metallic_roughness'])
ms = np.zeros_like(mr if mr.shape[2] == 4 else np.concatenate([mr, np.ones_like(mr[..., :1])], -1))
ms[..., 0] = mr[..., 2]; ms[..., 1] = mr[..., 2]; ms[..., 2] = mr[..., 2]; ms[..., 3] = 1.0 - mr[..., 1]
print('[pack] metallic mean %.3f, smoothness mean %.3f' % (mr[..., 2].mean(), (1 - mr[..., 1]).mean()), flush=True)
save(ms, os.path.join(out, NAME + '_ms.png'))
bpy.ops.export_scene.gltf(filepath=os.path.join(out, NAME + '.glb'), export_format='GLB', export_yup=True, export_extras=False)
print('[pack] wrote', os.path.join(out, NAME + '.glb'), flush=True)
