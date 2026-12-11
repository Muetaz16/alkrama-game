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
FACE_GUARD = {'legend_02'}        # heads whose face the plain decimation leaves nothing of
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
    bm.to_mesh(me); bm.free()
    t1 = sum(len(p.vertices) - 2 for p in me.polygons)
    if t1 > TARGET_TRIS:
        # (a head whose curls would take the whole budget - legend_02: 0 points left round the nose - keeps his face: the
        # points within 0.45 of a unit of the nose tip, in front, are held out of the collapse (a vertex group, weight 0
        # there, 1 elsewhere, a soft step between), the hair and the back of the head take the cut; then the whole once
        # more, up to three rounds, to the budget or a little over it - the face is never cut)
        guard = key in FACE_GUARD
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
                vg2.add([v.index], 0.0 if (v.co.y < nose.y + unit * 0.9 and d < 0.45) else 1.0, 'REPLACE')
            for rnd in range(6):
                if t1 <= TARGET_TRIS * GUARD_OVER: break
                dm = ob.modifiers.new('dec_hair', 'DECIMATE'); dm.use_collapse_triangulate = True
                dm.ratio = TARGET_TRIS / t1 if rnd == 0 else TARGET_TRIS * GUARD_OVER / t1
                dm.vertex_group = 'cut' if rnd == 0 else 'cut2'; dm.vertex_group_factor = 1000.0
                bpy.ops.object.modifier_apply(modifier=dm.name)
                t1 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
                fp = sum(1 for v in ob.data.vertices if (v.co - nose).length < unit * 0.35)
                print(f"[heads] {key}: the hair cut, the face held (round {rnd + 1}): {t1} triangles, {fp} points round the nose", flush=True)
            # (the held rounds stall near 17K - the cut group's weights hold back what is left; the last tenth is taken
            #  evenly, the face by now coarse enough that a light even pass does not take it away)
            if t1 > TARGET_TRIS * GUARD_OVER:
                dm = ob.modifiers.new('dec_last', 'DECIMATE'); dm.use_collapse_triangulate = True; dm.ratio = TARGET_TRIS * GUARD_OVER / t1
                bpy.ops.object.modifier_apply(modifier=dm.name)
                t1 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
                fp = sum(1 for v in ob.data.vertices if (v.co - nose).length < unit * 0.35)
                print(f"[heads] {key}: the last even pass: {t1} triangles, {fp} points round the nose", flush=True)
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
    weld['open_edges_final'] = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    # (the face that is left: points within 0.35 of a unit round the nose tip. legend_02's curls take every triangle of the
    # budget - 314 such points at 300K triangles, 15 at 18K, 0 at 14K - and a head with no face is not put on a man)
    weld['face_points'] = sum(1 for v in bm.verts if (v.co - nose).length < unit * 0.35)
    # (legend_02 comes wound inside out - 14688 of its 15064 faces: left as it came, the game drew the inside of the back of
    # his head where his face should be. Turned like the rest.)
    bm.to_mesh(ob.data); ob.data.update(); bm.free()
    print(f"[heads] {key}: {weld['faces_turned']} faces turned the way their neighbours face", flush=True)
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
    if alb: save_scaled(alb, os.path.join(out, key + '_albedo.png'), 2048)
    if nrm: save_scaled(nrm, os.path.join(out, key + '_normal.png'), 2048)
    if rgh:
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
