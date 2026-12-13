# The heads of the four playable heroes and the seven legends (owner, 10 Dec 2026, the AAA heroes-and-legends brief).
# Every source is a Meshy BUST - head, neck and shoulders in a grey T-shirt, ~100K-7M triangles, 4K-8K textures - not a
# body. So each is cut to a head and neck here, made light, and handed to Unity (Assets/Editor/HeroHeads.cs), which fits
# it on the hero's own body (PlayerBodyHero: the same rig, uniforms, kit and clips for everyone) and skins it to his neck.
#   blender -b --factory-startup -P Tools/blender/build_heroes_and_legends.py -- <src dir> <out dir> [keys...]
# For every key (hero_0_main, hero_1..3, legend_00..06) it writes into <out dir>:
#   <key>.bin           the head: points, normals, UVs, triangles, in UNITY's frame (x right of the viewer, y up, the face
#                       toward +z), in the bust's own units - Unity scales it to the body by the measures in the json
#   <key>.json          crown, neck (its narrowest), nose tip, the skin's mean colour (sRGB, linear and CIE LAB) and counts
#   <key>_albedo.png    2048 colour, <key>_normal.png 2048 normal, <key>_gloss.png 1024 (A = smoothness, URP's metallic map)
#   <key>_portrait.png  512 and <key>_portrait256.png: the bust lit as the squad picker shows him
import bpy, bmesh, sys, os, json, math, struct
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
src, out = argv[0], argv[1]; keys = argv[2:]
os.makedirs(out, exist_ok=True)
files = sorted(f[:-4] for f in os.listdir(src) if f.endswith('.glb') and (not keys or f[:-4] in keys))
TARGET_TRIS = 14000
HERO_TRIS = 13800                  # (12 Dec 2026: 13.8K, the closed holes add up to ~1.5K; the four playable heroes: his face and neck held whole, the hair taking the cut; x1.1 at most = 15.95K, under the heroes check's 16K)
FACE_GUARD = {'legend_02'}        # heads whose face the plain decimation leaves nothing of
FACE_MIN, FACE_MAX, FACE_AIM = 3500, 5000, 4400   # (owner, 12 Dec 2026, the closing brief: every hero's face 3,500-5,000 triangles - Hisham had 2,853, Ahmed 7,306)
GUARD_OVER = 1.1                   # ... allowed this much over the budget: the face whole, the curls cut (1.4 left him at 18.9K in the game, over the 16K of the heroes check)

def srgb_to_lin(c): return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
def lin_to_lab(r, g, b):
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047; y = 0.2126 * r + 0.7152 * g + 0.0722 * b; z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883
    f = lambda t: t ** (1 / 3) if t > 0.008856 else 7.787 * t + 16 / 116
    return [116 * f(y) - 16, 500 * (f(x) - f(y)), 200 * (f(y) - f(z))]

def image_of(mat, socket):
    """The image feeding a Principled socket, through a normal map or separate node if there is one."""
    if not mat or not mat.use_nodes: return None
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if not bsdf or not bsdf.inputs[socket].is_linked: return None
    n = bsdf.inputs[socket].links[0].from_node
    for _ in range(4):
        if n.type == 'TEX_IMAGE': return n.image
        ins = [i for i in n.inputs if i.is_linked]
        if not ins: return None
        n = ins[-1 if n.type == 'NORMAL_MAP' else 0].links[0].from_node
    return None

def save_scaled(img, path, size, transform=None):
    """A copy of img at size x size (transform: per-pixel function on the RGBA float list, for the gloss)."""
    im = img.copy(); im.scale(size, size)
    if transform:
        px = list(im.pixels); transform(px); im.pixels = px
    im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)

def region(me, nose, unit, neck_c, neck_z, neck_w):
    """Per point: his face and neck (True) - in front within 1.05 units of the nose tip (the forehead, brows, eyes, nose,
    mouth, cheeks, jaw, ears), and the neck all round from its narrowest up 0.45 and down to the cut - or hair and skull."""
    out = []
    for v in me.vertices:
        d = (v.co - nose).length / unit; front = v.co.y < nose.y + unit * 0.9
        neck = v.co.z < neck_z + unit * 0.45 and (Vector((v.co.x, v.co.y)) - Vector((neck_c.x, neck_c.y))).length < max(neck_w * 0.75, unit * 0.9)
        out.append((front and d < 1.05) or neck)
    return out

def face_tris(ob, nose, unit):
    me = ob.data; return sum(1 for p in me.polygons if (me.vertices[p.vertices[0]].co - nose).length < unit * 1.05 and me.vertices[p.vertices[0]].co.y < nose.y + unit * 0.9)

def round_skull(bm, key, nose, unit):
    # (owner, 12 Dec 2026, the hard reset, the back views of the first fill: Bazaza's and Hisham's scans end at the back of the
    #  skull in a flat slab with the hole in it - closed, the hole is a lid on a slab. The skull is rounded: an ellipsoid on his
    #  own axes is fitted to the parts of his head the scan has right - the sides, the crown, the forehead - and every point of
    #  the back of the head inside it, from the ear's bottom up, goes out onto it (all of it over the ear's bottom, easing to
    #  nothing 0.3 of a unit lower, so the nape stays his), then is eased among its neighbours)
    import numpy as np
    vs = [v for v in bm.verts if v.link_faces]; top = [v for v in vs if v.co.z > nose.z]
    if len(top) < 200: return 0
    xs = sorted(v.co.x for v in top); cx = xs[len(xs) // 2]; half = max(abs(x - cx) for x in xs)
    ys = [v.co.y for v in top]; cy = (min(ys) + max(ys)) * 0.5; zmax = max(v.co.z for v in top)
    good = [v for v in top if abs(v.co.x - cx) > 0.6 * half or v.co.z > zmax - 0.15 * unit or (v.co.y < cy and v.co.z > nose.z + 0.35 * unit)]
    if len(good) < 100: return 0
    # (the free fit of a half skull came out with a negative axis: the axes are read off the head instead - across from its
    #  widest band, up from that band to the crown, forward from the sides' middle to the forehead at that height)
    bands = {}
    for v in top: bands.setdefault(int((v.co.z - nose.z) / (0.04 * unit)), []).append(v)
    zb = max(bands, key=lambda k: max(abs(v.co.x - cx) for v in bands[k]) if len(bands[k]) > 20 else 0); band = bands[zb]
    zw = nose.z + (zb + 0.5) * 0.04 * unit; a = max(abs(v.co.x - cx) for v in band)
    side = [v for v in band if abs(v.co.x - cx) > 0.85 * a]; cyy = sum(v.co.y for v in side) / max(1, len(side))
    front = [v for v in band if abs(v.co.x - cx) < 0.25 * a]
    if not side or not front: print(f"[heads] {key}: the skull fit failed", flush=True); return 0
    c = Vector((cx, cyy, zw)); ax = Vector((a, cyy - min(v.co.y for v in front), zmax - zw))
    lo = nose.z - 0.3 * unit; moved = []
    for v in vs:
        if v.co.y < c.y or v.co.z < lo: continue
        d = v.co - c; s = math.sqrt((d.x / ax.x) ** 2 + (d.y / ax.y) ** 2 + (d.z / ax.z) ** 2)
        if s >= 1 or s < 1e-6: continue
        w = min(1.0, (v.co.z - lo) / (0.3 * unit)); w = w * w * (3 - 2 * w)
        v.co = v.co.lerp(c + d / s, w); moved.append(v)
    ms = set(moved)
    for it in range(4):
        for v in moved:
            nb = [e.other_vert(v).co for e in v.link_edges]
            if nb: v.co = v.co.lerp(sum(nb, Vector()) / len(nb), 0.5)
    bm.normal_update()
    print(f"[heads] {key}: the skull rounded - {len(moved)} points of the back of the head out onto its ellipsoid (axes {ax.x:.3f} {ax.y:.3f} {ax.z:.3f})", flush=True)
    return len(moved)

def close_holes(bm, key, foot):
    # every ring of open edges not touching the foot (z < foot) is filled; faces on edges shared by 3+ faces, and at points
    # where two holes touch, go first so each hole is a clean ring; each new corner takes its point's UV from the faces round it
    uvl = bm.loops.layers.uv.active; before = set(bm.faces)
    for _ in range(6):
        bad = set(f for e in bm.edges if len(e.link_faces) > 2 for f in e.link_faces)
        for v in bm.verts:
            if v.co.z < foot: continue
            be = [e for e in v.link_edges if len(e.link_faces) == 1]
            if len(be) > 2: bad.update(v.link_faces)
        if not bad: break
        bmesh.ops.delete(bm, geom=list(bad), context='FACES_ONLY')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        bmesh.ops.delete(bm, geom=[e for e in bm.edges if not e.link_faces], context='EDGES')
    open_e = [e for e in bm.edges if len(e.link_faces) == 1]; seen = set(); rings = []
    for e0 in open_e:
        if e0 in seen: continue
        ring = []; st = [e0]; seen.add(e0)
        while st:
            e = st.pop(); ring.append(e)
            for v in e.verts:
                for e2 in v.link_edges:
                    if e2 not in seen and len(e2.link_faces) == 1: seen.add(e2); st.append(e2)
        rings.append(ring)
    holes = [r for r in rings if min(min(e.verts[0].co.z, e.verts[1].co.z) for e in r) > foot]
    for r in holes:
        bmesh.ops.holes_fill(bm, edges=r, sides=0)
        left = [e for e in r if e.is_valid and len(e.link_faces) == 1]
        if not left: continue
        # (a ring holes_fill will not take - it crosses itself: closed by a fan from its middle when every point of it has two
        #  of its edges, else the faces at its odd points go and the next pass sees a cleaner ring)
        vs = set(v for e in left for v in e.verts); deg = {v: sum(1 for e in v.link_edges if e in left) for v in vs}
        if all(d == 2 for d in deg.values()) and len(vs) >= 3:
            c = bm.verts.new(sum((v.co for v in vs), Vector()) / len(vs))
            for e in left:
                f0 = e.link_faces[0]; l0 = next(l for l in f0.loops if l.edge == e); a0, b0 = l0.vert, l0.link_loop_next.vert
                try: bm.faces.new((b0, a0, c))
                except ValueError: pass
        else:
            odd = [v for v, d in deg.items() if d != 2]
            if odd: bmesh.ops.delete(bm, geom=list(set(f for v in odd for f in v.link_faces)), context='FACES_ONLY')
    print(f"[heads] {key}: {len(rings)} rings of open edges, {len(holes)} clear of the foot", flush=True)
    filled = [f for f in bm.faces if f not in before]
    if uvl is not None:
        for f in filled:
            for l in f.loops:
                other = next((o for o in l.vert.link_loops if o.face not in filled), None)
                if other is not None: l[uvl].uv = other[uvl].uv.copy()
    if filled: bmesh.ops.triangulate(bm, faces=filled)
    # (owner, 12 Dec 2026, the game's back view after the first fill: the back of Bazaza's skull - missing in the scan - came
    #  back as a flat black lid with shards sticking up from it. Each patch is cut finer (its inner edges over 6% of a unit halved,
    #  up to three times - finer took hero_3 over his 16K budget), its inner points laid on the sphere that best fits the skull round the hole (the ring and two rows of points
    #  beyond it) and eased, and their UVs spread evenly from the ring's (each the mean of its neighbours', 80 rounds), so
    #  the bake reads a curve of his own hair, not a lid)
    import numpy as np
    for _ in range(3):
        new = set(f for f in bm.faces if f not in before)
        inner = [e for e in bm.edges if len(e.link_faces) == 2 and all(f in new for f in e.link_faces) and e.calc_length() > unit * 0.06]
        if not inner: break
        bmesh.ops.subdivide_edges(bm, edges=inner, cuts=1, use_grid_fill=False)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if f not in before and len(f.verts) > 3])
    new = set(f for f in bm.faces if f not in before)
    ins = [v for v in bm.verts if v.link_faces and all(f in new for f in v.link_faces)]
    seen = set(); pieces = []
    for v0 in ins:
        if v0 in seen: continue
        pc = []; st = [v0]; seen.add(v0)
        while st:
            v = st.pop(); pc.append(v)
            for e in v.link_edges:
                o = e.other_vert(v)
                if o not in seen and o.link_faces and all(f in new for f in o.link_faces): seen.add(o); st.append(o)
        pieces.append(pc)
    for pc in pieces:
        pcs = set(pc); ring = set(o for v in pc for e in v.link_edges for o in [e.other_vert(v)] if o not in pcs)
        # (second look: a sphere fitted to the ring alone - a near-flat circle - came out on either side of it: the lid dished
        #  in. A hole in the top of the head is laid on the sphere of the whole skull cap - every point of the head over half
        #  a unit under its crown; one lower down is only eased flat between its edges)
        zmax = max(v.co.z for v in bm.verts); rz = sum(v.co.z for v in ring) / max(1, len(ring))
        band = [v for v in bm.verts if v.co.z > zmax - 0.5 * unit and v not in pcs and v.link_faces and not all(f in new for f in v.link_faces)] if rz > zmax - 0.6 * unit else []
        if not band:
            for it in range(12):
                for v in pc: v.co = sum((e.other_vert(v).co for e in v.link_edges), Vector()) / max(1, len(v.link_edges))
        if len(ring) >= 8 and len(band) >= 20:
            A = np.array([[*(2 * np.array(v.co)), 1.0] for v in band]); bb = np.array([v.co.length_squared for v in band])
            sol = np.linalg.lstsq(A, bb, rcond=None)[0]; c = Vector(sol[:3]); R = math.sqrt(max(1e-9, sol[3] + c.length_squared))
            if 0.25 * unit < R < 2.5 * unit:
                for it in range(12):
                    for v in pc: v.co = sum((e.other_vert(v).co for e in v.link_edges), Vector()) / max(1, len(v.link_edges))
                    for v in pc:
                        d = v.co - c
                        if d.length > 1e-9: v.co = c + d.normalized() * R * 1.05          # (5% out: the hair round the hole stands proud of the skull)
        if uvl is not None:
            uv = {v: sum((l[uvl].uv for l in v.link_loops), Vector((0, 0))) / max(1, len(v.link_loops)) for v in pc}
            ruv = {}
            for v in ring:
                ol = [l for l in v.link_loops if l.face not in new]; ruv[v] = (ol[0][uvl].uv.copy() if ol else v.link_loops[0][uvl].uv.copy())
            for it in range(80):
                for v in pc:
                    acc = Vector((0, 0)); n = 0
                    for e in v.link_edges:
                        o = e.other_vert(v); acc += uv[o] if o in uv else ruv.get(o, Vector((0, 0))); n += 1
                    if n: uv[v] = acc / n
            for v in pc:
                for l in v.link_loops: l[uvl].uv = uv[v]
            for f in new:
                for l in f.loops:
                    if l.vert in ruv: l[uvl].uv = ruv[l.vert]
    bm.normal_update()
    return [f for f in bm.faces if f not in before]

def rebake(lo, hi, nose, unit, neck_c, neck_z, neck_w, out, key):
    """His own UVs (the face and neck islands scaled up before the packing, so they take >= 60% of the sheet) and his
    colour, normal and roughness baked onto them from the full head (hi). Returns the face and neck's share of the sheet."""
    me = lo.data; reg = region(me, nose, unit, neck_c, neck_z, neck_w)
    for o in bpy.context.view_layer.objects: o.select_set(False)
    bpy.context.view_layer.objects.active = lo; lo.select_set(True)
    while me.uv_layers: me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name='UVMap')
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.003, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    bm = bmesh.new(); bm.from_mesh(me); uvl = bm.loops.layers.uv.active; bm.faces.ensure_lookup_table()
    # the islands: faces joined across an edge whose two corners keep their UVs on both sides
    def same(a, b): return (a - b).length < 1e-6
    isl = [-1] * len(bm.faces); n = 0
    for f0 in bm.faces:
        if isl[f0.index] >= 0: continue
        st = [f0]; isl[f0.index] = n
        while st:
            f = st.pop()
            for l in f.loops:
                e = l.edge
                for g in e.link_faces:
                    if g is f or isl[g.index] >= 0: continue
                    lg = next((x for x in g.loops if x.vert is l.vert), None); lg2 = next((x for x in g.loops if x.vert is l.link_loop_next.vert), None)
                    if lg and lg2 and same(lg[uvl].uv, l[uvl].uv) and same(lg2[uvl].uv, l.link_loop_next[uvl].uv): isl[g.index] = n; st.append(g)
        n += 1
    votes = [[0.0, 0.0] for _ in range(n)]
    for f in bm.faces:
        r = sum(1 for v in f.verts if reg[v.index]) * 2 >= len(f.verts); votes[isl[f.index]][1 if r else 0] += f.calc_area()
    isface = [v[1] >= v[0] for v in votes]
    Af = sum(v[0] + v[1] for i, v in enumerate(votes) if isface[i]); Ar = sum(v[0] + v[1] for i, v in enumerate(votes) if not isface[i])
    k = math.sqrt(max(1.0, 0.64 / 0.36 * Ar / max(Af, 1e-9)))
    # (scaled, packed, measured; again with more if short of 60%: the packing does not keep 3D areas - Hisham's curls are
    #  hundreds of little islands that pack loose - so the share is measured on the sheet itself)
    base = None
    for attempt in range(4):
        bm = bmesh.new(); bm.from_mesh(me); uvl = bm.loops.layers.uv.active; bm.faces.ensure_lookup_table()
        if base is None: base = [[l[uvl].uv.copy() for l in f.loops] for f in bm.faces]
        else:
            for f, uvs in zip(bm.faces, base):
                for l, u in zip(f.loops, uvs): l[uvl].uv = u.copy()
        cen = [Vector((0, 0)) for _ in range(n)]; cnt = [0] * n
        for f in bm.faces:
            for l in f.loops: cen[isl[f.index]] += l[uvl].uv; cnt[isl[f.index]] += 1
        for f in bm.faces:
            i = isl[f.index]
            if not isface[i]: continue
            c = cen[i] / cnt[i]
            for l in f.loops: l[uvl].uv = c + (l[uvl].uv - c) * k
        bm.to_mesh(me); bm.free(); me.update()
        bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
        try: bpy.ops.uv.pack_islands(rotate=True, scale=True, margin=0.004, shape_method='CONCAVE', margin_method='FRACTION')
        except TypeError: bpy.ops.uv.pack_islands(rotate=True, margin=0.004)
        bpy.ops.object.mode_set(mode='OBJECT')
        me.calc_loop_triangles(); uvd = me.uv_layers.active.data; fa = ra = 0.0
        for t in me.loop_triangles:
            a = abs((uvd[t.loops[1]].uv - uvd[t.loops[0]].uv).cross(uvd[t.loops[2]].uv - uvd[t.loops[0]].uv)) / 2
            if sum(1 for vi in t.vertices if reg[vi]) >= 2: fa += a
            else: ra += a
        share = fa / max(fa + ra, 1e-9)
        if share >= 0.62: break
        k *= math.sqrt(0.66 / 0.34 * (1 - share) / max(share, 1e-3))
    print(f"[heads] {key}: his own UVs - face and neck islands x{k:.2f}, {share * 100:.0f}% of the sheet's used area (sheet {(fa + ra) * 100:.0f}% filled)", flush=True)
    # the bake: selected (hi) to active (lo)
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 4
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences; prefs.compute_device_type = 'OPTIX'; prefs.get_devices()
        for d in prefs.devices: d.use = True
        sc.cycles.device = 'GPU'
    except Exception: pass
    bk = sc.render.bake; bk.use_selected_to_active = True; bk.cage_extrusion = unit * 0.06; bk.max_ray_distance = unit * 0.2; bk.margin = 16
    mat = bpy.data.materials.new('baked'); mat.use_nodes = True; me.materials.clear(); me.materials.append(mat)
    nt = mat.node_tree; node = nt.nodes.new('ShaderNodeTexImage'); nt.nodes.active = node
    def one(kind, btype, size, cs, **kw):
        img = bpy.data.images.new(f'{key}_{kind}', size, size, alpha=False); img.colorspace_settings.name = cs; node.image = img
        for o in bpy.context.view_layer.objects: o.select_set(False)
        hi.select_set(True); lo.select_set(True); bpy.context.view_layer.objects.active = lo
        bpy.ops.object.bake(type=btype, **kw); return img
    alb = one('albedo', 'DIFFUSE', 2048, 'sRGB', pass_filter={'COLOR'})
    alb.filepath_raw = os.path.join(out, key + '_albedo.png'); alb.file_format = 'PNG'; alb.save()
    nrm = one('normal', 'NORMAL', 2048, 'Non-Color')
    nrm.filepath_raw = os.path.join(out, key + '_normal.png'); nrm.file_format = 'PNG'; nrm.save()
    rg = one('rough', 'ROUGHNESS', 1024, 'Non-Color')
    px = list(rg.pixels)
    for i in range(0, len(px), 4): r = px[i]; px[i] = 0; px[i + 1] = 0; px[i + 2] = 0; px[i + 3] = 1 - r
    gl = bpy.data.images.new(f'{key}_gloss', 1024, 1024, alpha=True); gl.pixels = px
    gl.filepath_raw = os.path.join(out, key + '_gloss.png'); gl.file_format = 'PNG'; gl.save()
    bpy.data.objects.remove(hi, do_unlink=True)
    return round(share, 3)

report = {}
for key in files:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, key + '.glb'))
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in bpy.data.objects: o.select_set(o in meshes)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1: bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM'); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    me = ob.data
    mat = me.materials[0] if me.materials else None
    alb, nrm, rgh = image_of(mat, 'Base Color'), image_of(mat, 'Normal'), image_of(mat, 'Roughness')
    tris0 = sum(len(p.vertices) - 2 for p in me.polygons)

    # (11 Dec 2026, the gate's pictures: glTF comes in with every point split where its UV is, so each UV island is a shell
    # of its own, and Decimate collapsed every shell on its own - their edges drew apart and the faces in the game were crazed
    # with holes along the islands' borders. The shells are welded into one surface first: the UVs stay, per corner.)
    bm = bmesh.new(); bm.from_mesh(me)
    open0 = sum(1 for e in bm.edges if len(e.link_faces) == 1); nv0 = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6 * max(ob.dimensions))          # (2e-5 welds no more: the edges left open are the source's own)
    open1 = sum(1 for e in bm.edges if len(e.link_faces) == 1); nv1 = len(bm.verts)
    # (and the source's own holes - an eyelid's corner, a pore of the forehead: up to 12 edges round, never the bust's open
    # foot - are filled, each new corner taking the UV its point has in the faces round it, so the patch is his own skin)
    uvl = bm.loops.layers.uv.active
    before = set(bm.faces)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if len(e.link_faces) == 1], sides=12)
    filled = [f for f in bm.faces if f not in before]
    if uvl is not None:
        for f in filled:
            for l in f.loops:
                other = next((o for o in l.vert.link_loops if o.face not in filled), None)
                if other is not None: l[uvl].uv = other[uvl].uv.copy()
    open1b = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    bm.to_mesh(me); bm.free(); me.update()
    print(f'[heads] {key}: welded {nv0 - nv1} points of {nv0}; open edges {open0} -> {open1}; {len(filled)} holes filled -> {open1b} open')
    weld = {'points_welded': nv0 - nv1, 'open_edges_before': open0, 'open_edges_after': open1, 'holes_filled': len(filled), 'open_edges_after_fill': open1b}

    # (a bust of millions of triangles - the curls of one - is brought to 300K first: the measures and the cut need no more)
    if tris0 > 300000:
        dm = ob.modifiers.new('pre', 'DECIMATE'); dm.ratio = 300000 / tris0; bpy.ops.object.modifier_apply(modifier=dm.name); me = ob.data

    # ---- the measures, in Blender's frame (z up, the face toward -y) ----
    vs = [v.co.copy() for v in me.vertices]
    zt, zb = max(v.z for v in vs), min(v.z for v in vs); H = zt - zb
    cx = sum(v.x for v in vs) / len(vs)
    # the width (x) of every 1% slice from the crown down, where the mesh's edges cross its plane (not its points: on a
    # light mesh a thin slice holds a few points and reads too narrow): the skull, the narrowest of the neck, the shoulders
    # (only the FRONT half of the head counts - the face, the jaw, the throat: long hair falls at the sides and behind and hid
    #  the narrowing of one neck altogether, curls doubled one skull's width; Unity measures the body's the same way)
    top = [v for v in vs if v.z > zt - 0.25 * H]; ycen = sum(v.y for v in top) / len(top)
    N = 100; lo = [1e9] * N; hi = [-1e9] * N
    for e in me.edges:
        a = me.vertices[e.vertices[0]].co; b = me.vertices[e.vertices[1]].co
        if a.z == b.z: continue
        i0 = int(math.ceil((zt - max(a.z, b.z)) / H * N - 0.5)); i1 = int(math.floor((zt - min(a.z, b.z)) / H * N - 0.5))
        for i in range(max(0, i0), min(N - 1, i1) + 1):
            z = zt - (i + 0.5) / N * H; t = (z - a.z) / (b.z - a.z); x = a.x + (b.x - a.x) * t
            if a.y + (b.y - a.y) * t > ycen: continue
            if x < lo[i]: lo[i] = x
            if x > hi[i]: hi[i] = x
    w = [hi[i] - lo[i] if hi[i] > lo[i] else 0 for i in range(N)]
    skull, ski, shoulder = 0, 0, N - 1
    for i in range(N):
        if w[i] > skull and i < N * 0.5: skull, ski = w[i], i
        if i > ski + 2 and w[i] > skull * 1.55: shoulder = i; break
    ni = min(range(ski, shoulder), key=lambda i: w[i])
    neck_z = zt - (ni + 0.5) / N * H
    # the nose tip: the most forward point (least y) of the face's middle, between the neck and the crown
    band = [v for v in vs if neck_z + 0.30 * (zt - neck_z) < v.z < neck_z + 0.75 * (zt - neck_z) and abs(v.x - cx) < skull * 0.22]
    nose = min(band, key=lambda v: v.y)
    neck_pts = [v for v in vs if abs(v.z - neck_z) < H * 0.012]
    neck_c = Vector((sum(v.x for v in neck_pts) / len(neck_pts), sum(v.y for v in neck_pts) / len(neck_pts), neck_z))
    unit = nose.z - neck_z                                         # nose tip over the narrowest of the neck: the scale Unity matches

    # ---- the skin's colour: the forehead and the cheekbones, faces toward the lens, through the albedo ----
    skin = []
    if alb:
        sm = alb.copy(); sm.scale(1024, 1024); W, Hh = sm.size; px = sm.pixels[:]; bpy.data.images.remove(sm)          # (an 8K texture as a Python list is 268M floats: out of memory)
        uvl = me.uv_layers.active.data
        for p in me.polygons:
            c = p.center; n = p.normal
            if n.y > -0.55: continue
            up = (c.z - nose.z) / unit
            forehead = 0.55 < up < 0.95 and abs(c.x - nose.x) < skull * 0.16
            cheek = -0.05 < up < 0.30 and skull * 0.12 < abs(c.x - nose.x) < skull * 0.30
            if not (forehead or cheek): continue
            for li in p.loop_indices:
                u, v = uvl[li].uv; x = int(u % 1 * W); y = int(v % 1 * Hh); k = (y * W + x) * 4
                r, g, b = px[k], px[k + 1], px[k + 2]
                mx, mn = max(r, g, b), min(r, g, b)
                if mx < 0.08 or mx - mn < 0.05 or r < g or r < b: continue        # hair, brows, beard, grey cloth: not skin
                skin.append((r, g, b))
    skin.sort(key=lambda c: sum(c)); trim = skin[len(skin) // 10: len(skin) - len(skin) // 10] or skin
    srgb = [sum(c[i] for c in trim) / max(1, len(trim)) for i in range(3)]
    lin = [srgb_to_lin(c) for c in srgb]; lab = lin_to_lab(*lin)

    # ---- the portrait: the whole bust, lit as a studio would ----
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 48; sc.cycles.use_denoising = True
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences; prefs.compute_device_type = 'OPTIX'; prefs.get_devices()
        for d in prefs.devices: d.use = True
        sc.cycles.device = 'GPU'
    except Exception: pass
    sc.render.resolution_x = sc.render.resolution_y = 512; sc.render.film_transparent = False
    sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Medium High Contrast'
    sc.world = bpy.data.worlds.new('w'); sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.035, 0.04, 0.05, 1); bg.inputs[1].default_value = 1.0
    face_mid = Vector((nose.x, nose.y + unit * 0.55, (nose.z + zt) * 0.5 - unit * 0.25))
    def lamp(name, at, power, color, size):
        l = bpy.data.lights.new(name, 'AREA'); l.energy = power; l.color = color; l.size = size
        o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = face_mid + at * unit
        o.rotation_euler = (face_mid - o.location).to_track_quat('-Z', 'Y').to_euler()
    s = unit * unit * 700
    lamp('key', Vector((1.6, -2.6, 1.4)), s * 1.0, (1, 0.95, 0.88), unit * 2.5)
    lamp('fill', Vector((-2.4, -1.8, 0.2)), s * 0.32, (0.9, 0.95, 1), unit * 3)
    lamp('rim', Vector((-1.2, 2.4, 1.8)), s * 0.8, (0.75, 0.85, 1), unit * 1.5)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 85; cam.data.sensor_width = 36
    look = face_mid + Vector((0, 0, -unit * 0.42))
    cam.location = look + Vector((0.32, -1.0, 0.06)).normalized() * unit * 10.5
    cam.rotation_euler = (look - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(out, key + '_portrait.png'); bpy.ops.render.render(write_still=True)
    p = bpy.data.images.load(sc.render.filepath); p.scale(256, 256); p.filepath_raw = os.path.join(out, key + '_portrait256.png'); p.save()

    # ---- the head and neck alone: everything below the neck's narrowest by 0.62 of a unit goes (Unity cuts it finer) ----
    cut = neck_z - unit * 0.62
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < cut], context='VERTS')
    # (owner, 12 Dec 2026, the hard reset: "a big black hole in the back of Bazaza's head" - the source's own holes over 12
    #  edges round were left open: 543 open edges over his neck. Every hole clear of the foot - the cut's own ring - is
    #  filled now, any size, each new corner taking the UV of its point in the faces round it, and the patch triangulated)
    #  (second look, the same day: nothing was filled - the open edges run into edges shared by 3-4 faces and points where two
    #  holes touch, so no hole was a clean ring. Those faces go first, then every ring of open edges not touching the foot is
    #  filled on its own)
    filled = close_holes(bm, key, cut + unit * 0.03)
    # (round_skull, tried 12 Dec 2026: the scans have no colour there, and a rounder back only showed more of the bare lid - off)
    # if key.startswith('hero_'): round_skull(bm, key, nose, unit)
    print(f"[heads] {key}: {len(filled)} holes over the foot filled; {sum(1 for e in bm.edges if len(e.link_faces) == 1)} open edges left (the foot's ring)", flush=True)
    bm.to_mesh(me); bm.free()
    t1 = sum(len(p.vertices) - 2 for p in me.polygons)
    # (owner, 12 Dec 2026, the Bazaza brief: "107 points for the whole face" - the four heroes went through the plain even
    #  decimation, 300K to 14K, and the hair took the budget; and their texture is Meshy's own, 85% of it hair, the face in
    #  scraps. Now a hero keeps the full head as it is here to bake from (hi), is decimated with his face and neck held, and
    #  gets UVs of his own where the face and neck take over 60% of the sheet - baked from hi: colour, normal, roughness)
    hero = key.startswith('hero_'); hi = None
    if hero:
        hi = ob.copy(); hi.data = ob.data.copy(); hi.name = 'hi'; bpy.context.scene.collection.objects.link(hi)
        hi.hide_render = False
    budget = HERO_TRIS if hero else TARGET_TRIS
    if t1 > budget:
        # (a head whose curls would take the whole budget - legend_02: 0 points left round the nose - keeps his face: the
        # points within 0.45 of a unit of the nose tip, in front, are held out of the collapse (a vertex group, weight 0
        # there, 1 elsewhere, a soft step between), the hair and the back of the head take the cut; then the whole once
        # more, up to three rounds, to the budget or a little over it - the face is never cut)
        guard = key in FACE_GUARD or hero
        if guard:
            print(f"[heads] {key}: before the cut {t1} triangles, {sum(1 for v in me.vertices if (v.co - nose).length < unit * 0.35)} points round the nose", flush=True)
            # (what is skin is told by the albedo under the point: not dark, warmer red than blue - the face, the ears, the
            # neck; the curls and the beard are dark. Skin within 1.8 units of the nose is held - the face, the ears, the neck all
            # round; held to 1.1 in front only, the round of curls took his neck down to slivers - all else is cut)
            skinpt = set()
            if alb:
                sm2 = alb.copy(); sm2.scale(512, 512); W2, H2 = sm2.size; px2 = sm2.pixels[:]; bpy.data.images.remove(sm2)
                uvd = me.uv_layers.active.data
                for p in me.polygons:
                    for li, vi in zip(p.loop_indices, p.vertices):
                        uu, vv = uvd[li].uv; k = (int(vv % 1 * H2) * W2 + int(uu % 1 * W2)) * 4
                        r, g, bb = px2[k], px2[k + 1], px2[k + 2]
                        if max(r, g, bb) > 0.16 and r > bb: skinpt.add(vi)
            # (his nape stands 0.54-1.2 units behind the neck's middle at its narrowest: held out to 1.2 behind, 0.7 of the neck's width in front)
            vg = ob.vertex_groups.new(name='cut')
            held = 0
            for v in me.vertices:
                d = (v.co - nose).length / unit
                front = v.co.y < nose.y + unit * 0.9
                wgt = 1.0
                if front and d < 0.45: wgt = 0.0
                elif neck_z - unit * 0.3 < v.co.z < neck_z + unit * 0.45 and (Vector((v.co.x, v.co.y)) - Vector((neck_c.x, neck_c.y))).length < (unit * 1.2 if v.co.y > neck_c.y else w[ni] * 0.7): wgt = 0.0   # (his nape and neck all round, whatever its colour - under the curls it is dark - but not the shirt's shoulders)
                elif v.index in skinpt and d < 1.8: wgt = 0.0            # (the neck too, all round: 1-1.6 units off the nose)
                elif front and d < 0.8: wgt = (d - 0.45) / 0.35
                if wgt == 0.0: held += 1
                vg.add([v.index], wgt, 'REPLACE')
            print(f"[heads] {key}: {held} points held as his face ({len(skinpt)} on skin)", flush=True)
            # (then, the curls cut as far as they go, the face itself thinned too - its skin at the 300K density is more
            # than the budget - all but the nose's own 0.45 of a unit)
            vg2 = ob.vertex_groups.new(name='cut2')
            for v in me.vertices:
                d = (v.co - nose).length / unit
                vg2.add([v.index], 0.0 if (v.co.y < nose.y + unit * 0.9 and d < (0.8 if hero else 0.45)) else 1.0, 'REPLACE')          # (a hero's face held to 0.8 of a unit: at 0.45 the later rounds thinned Hisham's to 2.9K triangles)
            for rnd in range(6):
                if t1 <= budget * GUARD_OVER: break
                dm = ob.modifiers.new('dec_hair', 'DECIMATE'); dm.use_collapse_triangulate = True
                dm.ratio = budget / t1 if rnd == 0 else budget * GUARD_OVER / t1
                dm.vertex_group = 'cut' if rnd == 0 else 'cut2'; dm.vertex_group_factor = 1000.0
                bpy.ops.object.modifier_apply(modifier=dm.name)
                t1 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
                fp = sum(1 for v in ob.data.vertices if (v.co - nose).length < unit * 0.35)
                print(f"[heads] {key}: the hair cut, the face held (round {rnd + 1}): {t1} triangles, {fp} points round the nose", flush=True)
            # (the held rounds stall near 17K - the cut group's weights hold back what is left; the last tenth is taken
            #  evenly, the face by now coarse enough that a light even pass does not take it away)
            if t1 > budget * GUARD_OVER:
                dm = ob.modifiers.new('dec_last', 'DECIMATE'); dm.use_collapse_triangulate = True; dm.ratio = budget * GUARD_OVER / t1
                bpy.ops.object.modifier_apply(modifier=dm.name)
                t1 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
                fp = sum(1 for v in ob.data.vertices if (v.co - nose).length < unit * 0.35)
                print(f"[heads] {key}: the last even pass: {t1} triangles, {fp} points round the nose", flush=True)
        if hero:
            # (and the face brought into 3.5-5K: too many - Ahmed's face is wide - is thinned on the face alone, the rest kept)
            ft = face_tris(ob, nose, unit)
            if ft > FACE_MAX:
                vg3 = ob.vertex_groups.new(name='face_only')
                for v in ob.data.vertices:
                    d = (v.co - nose).length / unit
                    vg3.add([v.index], 1.0 if (v.co.y < nose.y + unit * 0.9 and d < 1.05) else 0.0, 'REPLACE')
                for rnd in range(4):
                    ft = face_tris(ob, nose, unit)
                    if ft <= FACE_MAX: break
                    dm = ob.modifiers.new('dec_face', 'DECIMATE'); dm.use_collapse_triangulate = True
                    dm.ratio = max(0.05, (t1 - (ft - FACE_AIM)) / t1); dm.vertex_group = 'face_only'; dm.vertex_group_factor = 1000.0
                    bpy.ops.object.modifier_apply(modifier=dm.name)
                    t1 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
                print(f"[heads] {key}: the face thinned to {face_tris(ob, nose, unit)} triangles, {t1} in all", flush=True)
            print(f"[heads] {key}: face {face_tris(ob, nose, unit)} triangles (wanted {FACE_MIN}-{FACE_MAX})", flush=True)
        if not guard and t1 > TARGET_TRIS:
            dm = ob.modifiers.new('dec', 'DECIMATE'); dm.ratio = TARGET_TRIS / t1; dm.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=dm.name)
    tm = ob.modifiers.new('tri', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier=tm.name)
    # (Decimate turns a few triangles over - wound against their neighbours, culled in the game: black triangles on a face.
    # Every face is wound the way the faces round it are.)
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.normal_update(); was = {f.index: f.normal.copy() for f in bm.faces}
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
    weld['faces_turned'] = sum(1 for f in bm.faces if f.normal.dot(was[f.index]) < 0)
    # (recalc_face_normals turns each connected piece its own way, guessing outward; on a head open at the neck and full of
    # curls it can guess inward - legend_02: every face of his face turned in, the game drawing the inside of the back of
    # his head over it. Each piece is checked on its own: its faces, by their area, must point away from the head's upright
    # axis (through the neck); a piece that points in is turned round)
    axis = Vector((neck_c.x, neck_c.y))
    seen = set(); turned_pieces = 0; turned_faces = 0
    for f0 in bm.faces:
        if f0.index in seen: continue
        piece = []; stack = [f0]; seen.add(f0.index)
        while stack:
            f = stack.pop(); piece.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in seen: seen.add(g.index); stack.append(g)
        outw = 0.0
        for f in piece:
            c = f.calc_center_median(); r = Vector((c.x, c.y)) - axis
            if r.length < 1e-6: continue
            outw += f.calc_area() * (f.normal.x * r.x + f.normal.y * r.y) / r.length
        if outw < 0:
            bmesh.ops.reverse_faces(bm, faces=piece); turned_pieces += 1; turned_faces += len(piece)
    bm.normal_update(); weld['pieces_turned_outward'] = turned_pieces
    if turned_pieces: print(f"[heads] {key}: {turned_pieces} pieces ({turned_faces} faces) pointed inward - turned outward", flush=True)
    # (the hair cut and the thinning open new holes: closed again, the foot being the lowest 3% of a unit)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=unit * 0.002)
    for _ in range(5): close_holes(bm, key, min(v.co.z for v in bm.verts) + unit * 0.03)
    bm.normal_update()
    weld['open_edges_final'] = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    # (the face that is left: points within 0.35 of a unit round the nose tip. legend_02's curls take every triangle of the
    # budget - 314 such points at 300K triangles, 15 at 18K, 0 at 14K - and a head with no face is not put on a man)
    weld['face_points'] = sum(1 for v in bm.verts if (v.co - nose).length < unit * 0.35)
    # (legend_02 comes wound inside out - 14688 of its 15064 faces: left as it came, the game drew the inside of the back of
    # his head where his face should be. Turned like the rest.)
    bm.to_mesh(ob.data); ob.data.update(); bm.free()
    print(f"[heads] {key}: {weld['faces_turned']} faces turned the way their neighbours face", flush=True)
    if hero: face_share = rebake(ob, hi, nose, unit, neck_c, neck_z, w[ni], out, key); weld['face_uv_share'] = face_share; weld['face_tris'] = face_tris(ob, nose, unit)
    me = ob.data; me.calc_loop_triangles()

    # ---- written in Unity's frame: (x, y, z) Blender -> (-x, z, -y) Unity - turned to face +z, mirrored for the other
    #      hand of the axes (so the triangles' winding is turned round too); one point per corner, split where the UV is ----
    uvl = me.uv_layers.active.data; nrm_split = [l.normal.copy() for l in me.loops] if hasattr(me.loops[0], 'normal') else None
    verts = {}; P = []; Nn = []; UV = []; T = []
    for lt in me.loop_triangles:
        idx = []
        for li in lt.loops:
            vi = me.loops[li].vertex_index; u = tuple(round(c, 6) for c in uvl[li].uv)
            k = (vi, u)
            if k not in verts:
                verts[k] = len(P); co = me.vertices[vi].co; n = me.vertices[vi].normal if not nrm_split else nrm_split[li]
                P.append((-co.x, co.z, -co.y)); Nn.append((-n.x, n.z, -n.y)); UV.append(u)
            idx.append(verts[k])
        T.append((idx[0], idx[2], idx[1]))
    with open(os.path.join(out, key + '.bin'), 'wb') as f:
        f.write(struct.pack('<4sii', b'HEAD', len(P), len(T)))
        for a in P: f.write(struct.pack('<3f', *a))
        for a in Nn: f.write(struct.pack('<3f', *a))
        for a in UV: f.write(struct.pack('<2f', *a))
        for a in T: f.write(struct.pack('<3i', *a))
    U = lambda v: [-v.x, v.z, -v.y]
    # ---- the textures, made light: colour and normal 2048, the gloss 1024 (A = 1 - roughness, R = 0: not metal) ----
    if hero: pass          # (rebake wrote his own three)
    elif alb: save_scaled(alb, os.path.join(out, key + '_albedo.png'), 2048)
    if nrm and not hero: save_scaled(nrm, os.path.join(out, key + '_normal.png'), 2048)
    if rgh and not hero:
        def gloss(px):
            for i in range(0, len(px), 4): g = px[i + 1]; px[i] = 0; px[i + 1] = 0; px[i + 2] = 0; px[i + 3] = 1 - g
        save_scaled(rgh, os.path.join(out, key + '_gloss.png'), 1024, gloss)
    report[key] = dict(weld=weld, 
        source_tris=tris0, head_tris=len(T), head_points=len(P),
        bust_height=round(H, 4), crown=U(Vector((cx, 0, zt))), neck=U(neck_c), nose=U(nose), unit=round(unit, 5),
        skull_width=round(skull, 4), neck_width=round(w[ni], 4), head_centre_z=round(-ycen, 4),
        textures=dict(albedo=list(alb.size) if alb else None, normal=list(nrm.size) if nrm else None, roughness=list(rgh.size) if rgh else None),
        skin_srgb=[round(c, 4) for c in srgb], skin_linear=[round(c, 4) for c in lin], skin_lab=[round(c, 2) for c in lab], skin_samples=len(skin))
    json.dump(report[key], open(os.path.join(out, key + '.json'), 'w'), indent=1)
    print('[heads]', key, json.dumps(report[key]), flush=True)
print('[heads] done', len(report), flush=True)
