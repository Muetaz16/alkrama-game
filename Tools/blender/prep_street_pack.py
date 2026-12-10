# The owner's street pack (Meshy GLBs, Dec 2026: wrecked and burnt cars, a bus, concrete barriers whole and broken,
# shipping containers, drums, sandbags, rubble and a telecom mast) made into game pieces.
# Run:  blender -b -P Tools/blender/prep_street_pack.py -- <src dir> <out dir> [name ...]
# In:  <src>/<name>.glb (ASCII copies of the owner's files; one mesh of up to 7.8 M triangles, ~1.9 units on its longest
#      side, its sheets on a Meshy atlas cut into thousands of islands)
# Out: <out>/<name>.glb        - objects LOD0, LOD1, LOD2 on new UVs
#      <out>/<name>_bake_*.png - base colour, normal (tangent space), roughness, metallic: baked from the raw mesh onto
#                                LOD0's new UVs (Cycles, selected to active). Decimating the raw mesh on its own UVs smeared
#                                its sheets across the atlas's seams; baked, the low mesh carries the high one's detail.
#      <out>/<name>_tris.npz   - each LOD0 triangle's UVs, place and normal (for street_pack_sheets.py)
#      <out>/<name>.json       - what was measured: size, triangles per LOD, the cover height, the scale applied
#      <out>/<name>.png        - a render of LOD0 with its baked sheets, from the front three-quarter
# Frame (Blender; Unity: +Z forward, +Y up): the front at -Y, up +Z, the bottom on z = 0, the middle at x = y = 0.
import bpy, bmesh, sys, os, json, math, time, numpy as np
from mathutils import Vector, Matrix

# fit: ('len', L) the longest horizontal side to L, uniform | ('box', W, L, H) to that box | ('h', H) the height, uniform
# front: '-x' where Meshy puts a vehicle's front. cut: drop the slab of ground some stand on (fraction of the height).
# remesh: voxel size (fraction of the longest side) to rebuild a shredded shell before decimating.
# main: keep only the body and what touches its footprint (the bus's tyres and cans strewn round it go).
CFG = {
    'car_accent_burnt':       dict(cat='wreck_cars', fit=('len', 4.38), lod0=12000, tex=2048, front='-x'),
    'car_burnt':              dict(cat='wreck_cars', fit=('len', 4.10), lod0=12000, tex=2048, front='-x'),
    'car_destroyed':          dict(cat='wreck_cars', fit=('len', 4.50), lod0=7400,  tex=2048, front='-x'),
    'car_old_scrap':          dict(cat='wreck_cars', fit=('len', 4.60), lod0=13000, tex=2048, front='-x'),
    'car_opel_white_wrecked': dict(cat='wreck_cars', fit=('len', 4.10), lod0=12000, tex=2048, front='-x'),
    'car_suv_wrecked':        dict(cat='wreck_cars', fit=('len', 4.45), lod0=13000, tex=2048, front='-x'),
    'pickup_wrecked':         dict(cat='wreck_cars', fit=('len', 5.05), lod0=13000, tex=2048, front='-x', src='misc_qala'),
    'van_dirty':              dict(cat='wreck_cars', fit=('len', 5.00), lod0=12000, tex=2048, front='-x'),
    'van_old':                dict(cat='wreck_cars', fit=('len', 5.00), lod0=12000, tex=2048, front='-x'),
    'bus_wreck_rusty':        dict(cat='wreck_cars', fit=('len', 10.2), lod0=16000, tex=2048, front='-x', cut=0.05, main=True),
    'barrier_a':              dict(cat='barriers_intact', fit=('len', 2.00), lod0=3000, tex=1024),
    'barrier_damaged':        dict(cat='barriers_damaged', fit=('h', 1.02), lod0=3500, tex=1024),
    'container':              dict(cat='containers', fit=('box', 2.44, 6.06, 2.59), lod0=5000, tex=2048, walls='x'),
    'container_rusty':        dict(cat='containers', fit=('box', 2.44, 6.06, 2.59), lod0=5500, tex=2048, remesh=0.006),
    'container_rusty_3':      dict(cat='containers', fit=('box', 2.44, 6.06, 2.59), lod0=5000, tex=2048),
    'barrel_a':               dict(cat='barrels', fit=('box', 0.58, 0.58, 0.89), lod0=1000, tex=1024),
    'barrel_blue_rusty':      dict(cat='barrels', fit=('box', 0.58, 0.58, 0.89), lod0=1000, tex=1024),
    'sandbags':               dict(cat='sandbags', fit=('h', 0.95), lod0=3000, tex=1024),
    'rubble':                 dict(cat='rubble', fit=('len', 3.20), lod0=8000, tex=1024, remesh=0.006),
    'telecom_tower':          dict(cat='telecom_tower', fit=('h', 15.0), lod0=16000, tex=2048),
}
LOD_RATIO = (1.0, 0.35, 0.10)

def log(*a): print('[street]', *a, flush=True)
def vco(o): return np.array([tuple(v.co) for v in o.data.vertices], dtype=np.float64)
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
def activate(o):
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o

def gpu():
    try:
        pr = bpy.context.preferences.addons['cycles'].preferences
        for kind in ('OPTIX', 'CUDA'):
            try:
                pr.compute_device_type = kind; pr.get_devices()
                if any(d.type == kind for d in pr.devices):
                    for d in pr.devices: d.use = d.type == kind
                    return kind
            except Exception: pass
    except Exception: pass
    return 'CPU'

def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=path)
    ms = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in ms: o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4); o.parent = None
    if len(ms) > 1:
        bpy.ops.object.select_all(action='DESELECT')
        for o in ms: o.select_set(True)
        bpy.context.view_layer.objects.active = ms[0]; bpy.ops.object.join()
    o = ms[0]
    for x in list(bpy.data.objects):
        if x != o: bpy.data.objects.remove(x)
    o.name = 'HIGH'; return o

def copy(o, name):
    c = o.copy(); c.data = o.data.copy(); c.name = name; bpy.context.scene.collection.objects.link(c); return c

def weld(o, dist):
    bm = bmesh.new(); bm.from_mesh(o.data); n = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=dist); m = len(bm.verts)
    # Meshy's shells overlap themselves: welded, some edges end up shared by three faces or more, and the collapse will
    # not take an edge like that (the decimation stalls far above its target). Those edges are split open again.
    bad = [e for e in bm.edges if len(e.link_faces) > 2]
    if bad: bmesh.ops.split_edges(bm, edges=bad)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=dist * 0.1)
    bm.to_mesh(o.data); bm.free(); o.data.update(); return n - m

def decimate(o, target, unit):
    """Down to the target: welded first (Meshy cuts the mesh along every UV island; unwelded, each island shrinks on its
    own and the shell tears), again coarser if a pass stalls on what the weld left open."""
    d = unit * 0.0004
    for _ in range(4):
        if tris(o) <= target * 1.08: return
        weld(o, d); d *= 3
        m = o.modifiers.new('dec', 'DECIMATE'); m.decimate_type = 'COLLAPSE'; m.ratio = min(1.0, target / max(tris(o), 1)); m.use_collapse_triangulate = True
        activate(o); bpy.ops.object.modifier_apply(modifier='dec')

# ---------------------------------------------------------------- the polish pass (owner, Dec 2026)
# Measured on the first export: every piece shaded smooth all over, so after the decimation a face's corners leaned up
# to 77 deg (median, the burnt car) off the face, and 10-17 % of the faces of the wrecks and the first container had a
# corner turned past 90 deg - the black blotches and the pillowed panels; the normal bake cannot carry a turn that
# large (its sheet holds a hemisphere). Now: hard where the faces meet at more than SHARP, the rest smooth and weighted by
# face area (a flat panel stays flat to its edge, a round drum stays round), and the mesh split along those hard edges
# before its UVs are made (so every hard edge is a seam of the sheet and the bake has no crease to draw across a texel).
SHARP = 40.0
FLOAT_SHARE, FLOAT_SIZE = 0.005, 0.03      # loose bits under 0.5 % of the faces and 3 % of the piece's size: Meshy's chips

def drop_floaters(o, cat):
    """Meshy's chips floating round a piece (bits of bumper, flakes round the wheels) - not the rubble's stones, nor the
    sandbags' own bags, which are loose pieces by nature."""
    if cat in ('rubble', 'sandbags'): return 0
    bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table()
    V = np.array([tuple(v.co) for v in bm.verts]); size = float(np.linalg.norm(V.max(0) - V.min(0))); nf = len(bm.faces)
    seen = set(); gone = []; small = []
    for f in bm.faces:
        if f.index in seen: continue
        isl = []; st = [f]; seen.add(f.index)
        while st:
            x = st.pop(); isl.append(x)
            for e in x.edges:
                for g in e.link_faces:
                    if g.index not in seen: seen.add(g.index); st.append(g)
        if len(isl) < FLOAT_SHARE * nf:
            P = np.array([tuple(v.co) for g in isl for v in g.verts])
            if np.linalg.norm(P.max(0) - P.min(0)) < FLOAT_SIZE * size: small.append(isl)
    # only what floats free: an island the weld cut out of the shell (Meshy's shells have edges shared by three faces; the
    # weld splits them) lies against the rest and is part of the shell - taking those out tore 23 % of the SUV away. A
    # chip is one more than 1 % of the piece's size from everything else
    from mathutils import kdtree
    mine = {g.index: i for i, isl in enumerate(small) for g in isl}
    rest = [v for v in bm.verts if not any(f.index in mine for f in v.link_faces)]
    kd = kdtree.KDTree(len(rest))
    for i, v in enumerate(rest): kd.insert(v.co, i)
    kd.balance()
    for isl in small:
        vs = {v for g in isl for v in g.verts}
        if all(kd.find(v.co)[2] > 0.01 * size for v in vs): gone.extend(isl)
    n = len(gone)
    if gone: bmesh.ops.delete(bm, geom=gone, context='FACES')
    bm.to_mesh(o.data); bm.free(); o.data.update(); return n

def hard_surface(o, split=True):
    """Hard over SHARP, weighted normals elsewhere; then split along the hard edges (the UV seams)."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    lim = math.radians(SHARP); nsharp = 0
    for e in bm.edges:
        lf = e.link_faces
        hard = len(lf) != 2 or lf[0].normal.angle(lf[1].normal, 0.0) > lim
        e.smooth = not hard; nsharp += hard
    for f in bm.faces: f.smooth = True
    bm.to_mesh(o.data); bm.free(); o.data.update()
    m = o.modifiers.new('wn', 'WEIGHTED_NORMAL'); m.mode = 'FACE_AREA'; m.weight = 50; m.keep_sharp = True; m.thresh = 0.01
    activate(o); bpy.ops.object.modifier_apply(modifier='wn')
    if split:
        m = o.modifiers.new('es', 'EDGE_SPLIT'); m.use_edge_angle = False; m.use_edge_sharp = True
        bpy.ops.object.modifier_apply(modifier='es')
    return nsharp

def cut_ground(o, frac):
    V = vco(o); z0 = V[:, 2].min(); zc = z0 + frac * (V[:, 2].max() - z0)
    bm = bmesh.new(); bm.from_mesh(o.data)
    gone = [f for f in bm.faces if all(v.co.z < zc for v in f.verts)]
    bmesh.ops.delete(bm, geom=gone, context='FACES'); bm.to_mesh(o.data); bm.free(); o.data.update(); return len(gone)

def keep_main(o):
    """The body and what lies within its footprint; loose bits strewn round it (tyres, cans, scrap) go."""
    activate(o); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
    parts = [x for x in bpy.data.objects if x.type == 'MESH' and x.name != 'HIGH']
    big = max(parts, key=lambda x: len(x.data.vertices)); V = vco(big); lo = V.min(0); hi = V.max(0)
    keep, drop = [], 0
    for x in parts:
        W = vco(x); c = (W.min(0) + W.max(0)) / 2
        if x == big or (lo[0] <= c[0] <= hi[0] and lo[1] <= c[1] <= hi[1]): keep.append(x)
        else: bpy.data.objects.remove(x); drop += 1
    bpy.ops.object.select_all(action='DESELECT')
    for x in keep: x.select_set(True)
    bpy.context.view_layer.objects.active = big; bpy.ops.object.join(); big.name = 'LOD0'
    return big, drop

def frame(lo, cfg):
    """The matrix that puts the piece in the game's frame: its long side along Y, the size wanted, standing on z = 0."""
    V = vco(lo); size = V.max(0) - V.min(0)
    R = Matrix.Identity(4)
    if not cfg.get('front') and size[0] > size[1]: R = Matrix.Rotation(math.radians(90), 4, 'Z'); size = np.array([size[1], size[0], size[2]])
    f = cfg['fit']
    if f[0] == 'len': s = (f[1] / max(size[0], size[1]),) * 3
    elif f[0] == 'h': s = (f[1] / size[2],) * 3
    else: s = (f[1] / size[0], f[2] / size[1], f[3] / size[2])
    mid = [None, None]
    if cfg.get('walls') and f[0] == 'box':
        # its width and length from its walls, not its bounds (the first container's doors stand open, swung flat against
        # its sides, and bars stick out of two corners)
        rot = R != Matrix.Identity(4); s = list(s)
        for ax in (0, 1):
            src = (1 - ax) if rot else ax
            lo_, hi_ = side_walls(lo, src); s[ax] = f[1 + ax] / (hi_ - lo_)
            c = (lo_ + hi_) / 2
            mid[ax] = (c if not rot else (-c if ax == 0 else c)) * s[ax]      # the 90 degree turn: x' = -y, y' = x
        s = tuple(s)
    SR_ = Matrix.Diagonal((s[0], s[1], s[2], 1.0)) @ R
    A = np.array(SR_.to_3x3()); W = V @ A.T; a, b = W.min(0), W.max(0)
    cx = (a[0] + b[0]) / 2 if mid[0] is None else mid[0]; cy = (a[1] + b[1]) / 2 if mid[1] is None else mid[1]
    return Matrix.Translation(Vector((-cx, -cy, -a[2]))) @ SR_, s

def side_walls(o, ax):
    """Where the two walls facing along an axis stand: the most face area on each side of the middle."""
    me = o.data; me.calc_loop_triangles()
    P = np.array([[tuple(me.vertices[v].co) for v in t.vertices] for t in me.loop_triangles]); N = np.array([tuple(t.normal) for t in me.loop_triangles])
    c = P.mean(1); A = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) / 2
    m = np.abs(N[:, ax]) > 0.6; mid = (c[:, ax].min() + c[:, ax].max()) / 2
    def peak(sel):
        h, b = np.histogram(c[sel, ax], bins=40, weights=A[sel]); k = h.argmax(); return (b[k] + b[k + 1]) / 2
    return peak(m & (c[:, ax] < mid)), peak(m & (c[:, ax] > mid))

def new_uvs(o):
    activate(o)
    # (the mesh comes split along its hard edges: an island never runs across one)
    while o.data.uv_layers: o.data.uv_layers.remove(o.data.uv_layers[0])
    o.data.uv_layers.new(name='UVMap')
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(72), island_margin=0.002, area_weight=0.0, scale_to_bounds=True)
    # packed again tighter (rotated, by their real outline): the sheet's texels go to the piece, not the gaps
    bpy.ops.uv.select_all(action='SELECT')
    try: bpy.ops.uv.pack_islands(rotate=True, margin=0.0025, shape_method='CONCAVE', margin_method='FRACTION')
    except TypeError: bpy.ops.uv.pack_islands(rotate=True, margin=0.0025)
    bpy.ops.object.mode_set(mode='OBJECT')
    me = o.data; me.calc_loop_triangles(); uvl = me.uv_layers.active.data
    area = sum(abs((uvl[t.loops[1]].uv - uvl[t.loops[0]].uv).cross(uvl[t.loops[2]].uv - uvl[t.loops[0]].uv)) / 2 for t in me.loop_triangles)
    return area

def bake_images(hi, lo, res, name, out, size):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; dev = gpu(); sc.cycles.device = 'GPU' if dev != 'CPU' else 'CPU'
    sc.cycles.samples = 4; sc.render.bake.use_selected_to_active = True
    ext = max(size) * 0.012; sc.render.bake.cage_extrusion = ext; sc.render.bake.max_ray_distance = ext * 2.5; sc.render.bake.margin = 12
    mat = bpy.data.materials.new('baked'); mat.use_nodes = True; lo.data.materials.clear(); lo.data.materials.append(mat)
    nt = mat.node_tree; node = nt.nodes.new('ShaderNodeTexImage'); nt.nodes.active = node
    hm = hi.data.materials[0] if hi.data.materials else None
    bsdf = next((n for n in hm.node_tree.nodes if n.bl_idname == 'ShaderNodeBsdfPrincipled'), None) if hm else None
    imgs = {}
    def bake(kind, btype, colorspace, prep=None, undo=None, **kw):
        img = bpy.data.images.new(f'{name}_{kind}', res, res, alpha=False, float_buffer=False); img.colorspace_settings.name = colorspace
        node.image = img
        if prep: prep()
        bpy.ops.object.select_all(action='DESELECT'); hi.select_set(True); lo.select_set(True); bpy.context.view_layer.objects.active = lo
        bpy.ops.object.bake(type=btype, **kw)
        if undo: undo()
        img.filepath_raw = os.path.join(out, f'{name}_bake_{kind}.png'); img.file_format = 'PNG'; img.save(); imgs[kind] = img
    t0 = time.time()
    bake('base', 'DIFFUSE', 'sRGB', pass_filter={'COLOR'})
    bake('normal', 'NORMAL', 'Non-Color')
    bake('rough', 'ROUGHNESS', 'Non-Color')
    # the occlusion: the creases, the wheel arches, the inside of a burnt shell - from the raw mesh's shape (the occlusion
    # channel of the sheets was 1 everywhere: nothing darkened where light cannot reach)
    # (the rays reach 6 % of the piece's longest side - 27 cm on a car, 60 cm on the bus: Blender's default 10 m had the
    # whole inside of every shell occluded, the sheets' mean occlusion 0.26)
    sc.world = sc.world or bpy.data.worlds.new('ao'); sc.world.light_settings.distance = max(size) * 0.06
    sc.cycles.samples = 64; bake('ao', 'AO', 'Non-Color'); sc.cycles.samples = 4
    # metallic: Cycles has no metallic pass - the metal input led into the emission for one bake
    saved = []
    def metal_on():
        if not bsdf: return
        links = hm.node_tree.links
        for l in list(links):
            if l.to_node == bsdf and l.to_socket.name in ('Emission Color', 'Emission Strength'): saved.append((l.from_socket, l.to_socket)); links.remove(l)
        src = next((l.from_socket for l in links if l.to_node == bsdf and l.to_socket.name == 'Metallic'), None)
        bsdf.inputs['Emission Strength'].default_value = 1.0
        if src: links.new(src, bsdf.inputs['Emission Color'])
        else: v = bsdf.inputs['Metallic'].default_value; bsdf.inputs['Emission Color'].default_value = (v, v, v, 1)
    def metal_off():
        if not bsdf: return
        links = hm.node_tree.links
        for l in list(links):
            if l.to_node == bsdf and l.to_socket.name == 'Emission Color': links.remove(l)
        for a, b in saved: links.new(a, b)
        bsdf.inputs['Emission Color'].default_value = (0, 0, 0, 1)
    bake('metal', 'EMIT', 'Non-Color', metal_on, metal_off)
    log(name, f'baked 5 sheets at {res} on {dev} in {time.time() - t0:.0f} s')
    nt.nodes.remove(node); b = next(n for n in nt.nodes if n.bl_idname == 'ShaderNodeBsdfPrincipled')
    def tex(img, sock):
        n = nt.nodes.new('ShaderNodeTexImage'); n.image = img
        if sock == 'Normal':
            nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(n.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], b.inputs['Normal'])
        else: nt.links.new(n.outputs[0], b.inputs[sock])
    tex(imgs['base'], 'Base Color'); tex(imgs['normal'], 'Normal'); tex(imgs['rough'], 'Roughness'); tex(imgs['metal'], 'Metallic')

def dump(o, path):
    me = o.data; me.calc_loop_triangles(); uvl = me.uv_layers.active.data
    UV = np.array([[tuple(uvl[l].uv) for l in t.loops] for t in me.loop_triangles], np.float32)
    P = np.array([[tuple(me.vertices[v].co) for v in t.vertices] for t in me.loop_triangles], np.float32)
    N = np.array([tuple(t.normal) for t in me.loop_triangles], np.float32)
    np.savez_compressed(path, uv=UV, pos=P, normal=N, part=np.zeros(len(P), np.int16), names=np.array(['body']))

def render(o, png):
    for x in bpy.data.objects: x.hide_render = x.name != 'LOD0'
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x = 900; sc.render.resolution_y = 600
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0.55, 0.6, 0.66, 1); w.node_tree.nodes['Background'].inputs[1].default_value = 0.9
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 3.5; sun.rotation_euler = (math.radians(50), 0, math.radians(35)); sc.collection.objects.link(sun)
    V = vco(o); lo = V.min(0); hi = V.max(0); mid = Vector(((lo + hi) / 2).tolist()); r = float(np.linalg.norm(hi - lo)) / 2
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = mid + Vector((-1.1, -1.5, 0.75)).normalized() * r * 2.7; cam.data.lens = 50; cam.data.clip_end = r * 30
    cam.rotation_euler = (mid - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = png; bpy.ops.render.render(write_still=True)

def run(name, src, out):
    t0 = time.time()
    cfg = CFG[name]; path = os.path.join(src, cfg.get('src', name) + '.glb')
    hi = load(path); raw = tris(hi)
    if cfg.get('front') == '-x': hi.data.transform(Matrix.Rotation(math.radians(90), 4, 'Z'))     # the front from -X to -Y
    V = vco(hi); unit = float((V.max(0) - V.min(0)).max())
    lo = copy(hi, 'LOD0')
    cut = cut_ground(lo, cfg['cut']) if cfg.get('cut') else 0
    if cfg.get('remesh'):
        # shells so overlapped that welding shreds them: a closed voxel shell of the same shape instead (the bake brings
        # the detail back from the raw mesh)
        m = lo.modifiers.new('vox', 'REMESH'); m.mode = 'VOXEL'; m.voxel_size = unit * cfg['remesh']; m.adaptivity = 0
        activate(lo); bpy.ops.object.modifier_apply(modifier='vox')
    decimate(lo, cfg['lod0'], unit)
    dropped = 0
    if cfg.get('main'): lo, dropped = keep_main(lo)
    floaters = drop_floaters(lo, cfg['cat'])
    M, s = frame(lo, cfg)
    hi.data.transform(M); lo.data.transform(M); hi.data.update(); lo.data.update()
    nsharp = hard_surface(lo)
    uv_fill = new_uvs(lo)
    V = vco(lo); size = (V.max(0) - V.min(0)).tolist()
    bake_images(hi, lo, cfg['tex'], name, out, size)
    bpy.data.objects.remove(hi)
    lods = [lo]
    for i in (1, 2):
        c = copy(lo, f'LOD{i}'); decimate(c, max(int(cfg['lod0'] * LOD_RATIO[i]), 150), max(size)); hard_surface(c, split=False); lods.append(c)
    top = float(np.percentile(V[:, 2], 97)); peak = float(V[:, 2].max())
    dump(lo, os.path.join(out, name + '_tris.npz'))
    for x in bpy.data.objects: x.select_set(x.name.startswith('LOD'))
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, name + '.glb'), export_format='GLB', use_selection=True, export_image_format='NONE',
                              export_materials='PLACEHOLDER', export_apply=True, export_yup=True, export_extras=False,
                              export_normals=True, export_tangents=True)      # MikkTSpace tangents, the ones the bake used
    info = dict(name=name, cat=cfg['cat'], src=cfg.get('src', name), raw_tris=raw, ground_faces_cut=cut, loose_dropped=dropped, floaters_dropped=floaters, hard_edges=nsharp,
                scale=[round(float(v), 4) for v in s], size=[round(v, 3) for v in size],
                body=list(cfg['fit'][1:]) if cfg.get('walls') else [round(v, 3) for v in size], tris=[tris(x) for x in lods],
                cover=round(top, 3), peak=round(peak, 3), tex=cfg['tex'], baked=True, uv_fill=round(uv_fill, 3))
    json.dump(info, open(os.path.join(out, name + '.json'), 'w'), indent=1)
    log(name, info, f'{time.time() - t0:.0f} s')
    try: render(lo, os.path.join(out, name + '.png'))
    except Exception as e: log(name, 'render failed', e)

if __name__ == '__main__':
    a = sys.argv[sys.argv.index('--') + 1:]; src, out = a[0], a[1]; os.makedirs(out, exist_ok=True)
    for n in (a[2:] or list(CFG)):
        try: run(n, src, out)
        except Exception as e:
            import traceback; log(n, 'FAILED', e); traceback.print_exc()
