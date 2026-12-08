# The hero's outfits on his Meshy body (owner, 8 Dec 2026: the new main character - "Desert Sentinel", three-colour
# desert, sleeves rolled, coyote plate carrier, olive fingerless gloves - "and use these as clothes", seven pictures of
# him in three prints, sleeves rolled or down, the carrier matching each: three-colour desert with the coyote carrier,
# the green four-colour woodland with a plain olive carrier, the brown "forest" woodland with the carrier in that print;
# the separate carrier choice taken away, "it comes with the clothes").
# The Meshy body is one texture, its pieces scattered over the sheet, so:
# 1. every face is sorted by what it is, from the colour of its texels and where it is on him: the uniform's cloth, the
#    rolled cuffs above his elbows, the carrier and its pouches, his forearms' skin, or the rest (head, hands and gloves,
#    boots, knee pads). The sort is written into the mesh as a vertex colour (R = class / 5), for the bake.
# 2. one sheet is baked per outfit: the cloth in that outfit's print (made in his body space, so it runs on across the
#    seams), shaded by the sheet's own ambient occlusion; the carrier recoloured keeping its own light and dark and
#    its olive pouches; sleeves down: cuffs and forearms are cloth too; sleeves rolled: the cuffs are the cloth's pale
#    inside. The desert with the sleeves rolled is the Meshy sheet itself.
#   blender -b --factory-startup -P Tools/blender/hero_outfits.py -- <stood.glb> <out.glb> <out dir> [preview dir]
#   PARTS_ONLY=1: the sort and its preview only
import bpy, bmesh, sys, os, math, numpy as np, colorsys

a = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, DIR = a[0], a[1], a[2]; PREV = a[3] if len(a) > 3 else None
os.makedirs(DIR, exist_ok=True)
TEX = 2048
REST, CLOTH, VEST, FORE, CUFF, KNEE = 0, 1, 2, 3, 4, 5
HAND_X = 0.755            # past this he is glove and fingers (the glove's cuff is at ~0.77 m out)
CUFF_X = (0.41, 0.53)     # the rolled sleeve's band above the elbow (its outer edge ragged: skin from 0.46 m out)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
ob = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
bpy.context.view_layer.objects.active = ob
for o in bpy.context.scene.objects: o.select_set(o == ob)
me = ob.data
mat = me.materials[0]
base = next(nd.image for nd in mat.node_tree.nodes if nd.type == 'TEX_IMAGE' and any(l.to_socket.name == 'Base Color' for l in nd.outputs[0].links))
W, H = base.size
px = np.array(base.pixels[:], np.float32).reshape(H, W, 4)[:, :, :3]

# ---- 1. what each face is
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
uvl = bm.loops.layers.uv.active
nf = len(bm.faces)
def sample(uv):
    x = min(W - 1, max(0, int(uv.x * W))); y = min(H - 1, max(0, int(uv.y * H))); return px[y, x]
def hsv(c): return colorsys.rgb_to_hsv(*np.clip(c, 0, 1))
def skinlike(c): r, g, b = c; return r > g * 1.16 and r > b * 1.25 and max(c) > 0.40 and hsv(c)[1] > 0.22
def vestlike(c):          # coyote and khaki webbing (yellower and stronger than the pinkish sand of the cloth), olive pouches
    h, s, v = hsv(c); return (0.097 <= h < 0.17 and s >= 0.25) or (0.17 <= h < 0.40 and s >= 0.10)
cls = np.zeros(nf, int); pos = np.zeros((nf, 3))
for f in bm.faces:
    uvs = [l[uvl].uv for l in f.loops]; cu = sum(uvs, uvs[0] * 0) / len(uvs)
    cols = [sample(u * 0.7 + cu * 0.3) for u in uvs] + [sample(cu)] * 2
    p = f.calc_center_median(); pos[f.index] = p
    x, y, z = p; ax = abs(x)
    nskin = sum(skinlike(q) for q in cols); nvest = sum(vestlike(q) for q in cols)
    # (the desert print's red-brown worms are as red as skin: skin is told by where it is, the forearms past the cuffs and the neck)
    front_box = y < 0 and ((ax < 0.27 and 1.0 < z < 1.27) or (ax < 0.19 and 1.27 <= z < 1.45))
    back_box = y > 0 and ax < 0.22 and 1.07 < z < 1.44
    if z > 1.60 or z < 0.10 or ax > HAND_X: k = REST                            # head and hair; soles and toes; hands and gloves (the boots above take the print, as in the pictures)
    elif z > 1.2 and (ax >= CUFF_X[1] or (ax > 0.46 and nskin >= 3)): k = FORE           # bare forearms
    elif CUFF_X[0] < ax < CUFF_X[1] and z > 1.25: k = CUFF
    elif z > 1.45 and nskin >= 3: k = REST                                       # the neck
    elif front_box or back_box: k = VEST                                          # the carrier's plates and cummerbund
    elif nvest >= 3 and 0.88 < z < 1.62 and ax < 0.36: k = VEST                  # its straps and webbing
    elif nvest >= 1 and 0.42 < z < 0.57 and y < -0.02 and 0.09 < ax < 0.22: k = KNEE
    else: k = CLOTH
    cls[f.index] = k
# a face here and there the wrong side of the carrier's edge (a dark fold of the shirt, a pale patch of webbing): the
# trunk's faces follow most of their neighbours
nb = [[g.index for e in f.edges for g in e.link_faces if g.index != f.index] for f in bm.faces]
for it in range(3):
    new = cls.copy()
    for i in range(nf):
        x, y, z = pos[i]
        other = VEST if (0.88 < z < 1.62 and abs(x) < 0.36) else KNEE if (0.42 < z < 0.57 and y < -0.02 and 0.09 < abs(x) < 0.22) else None
        if other is None or cls[i] not in (CLOTH, other): continue
        n = [cls[j] for j in nb[i] if cls[j] in (CLOTH, other)]
        if len(n) >= 2:
            v = sum(1 for q in n if q == other) / len(n)
            if cls[i] == CLOTH and v > 0.6: new[i] = other
            elif cls[i] == other and v < 0.34: new[i] = CLOTH
    cls = new
cls[cls == KNEE] = REST                                                             # the knee pads keep their own olive
bm.free()
area = np.array([p.area for p in me.polygons])
print("[outfits] area by class (rest, cloth, vest, forearm, cuff):", [round(area[cls == k].sum(), 3) for k in range(5)])
ca = me.color_attributes.new("Part", 'BYTE_COLOR', 'CORNER')
for poly in me.polygons:
    v = cls[poly.index] * 0.2
    for li in poly.loop_indices: ca.data[li].color = (v, 0, 0, 1)
me.update()

# ---- 2. the sheets
def nodes_for(kind, down):
    """kind: desert / m81 / forest"""
    m = bpy.data.materials.new("bake_" + kind); m.use_nodes = True; nt = m.node_tree; N = nt.nodes; L = nt.links; N.clear()
    out = N.new('ShaderNodeOutputMaterial'); em = N.new('ShaderNodeEmission'); L.new(em.outputs[0], out.inputs['Surface'])
    tex = N.new('ShaderNodeTexImage'); tex.image = base; tex.interpolation = 'Closest'
    ao = N.new('ShaderNodeTexImage'); ao.image = ao_img
    tc = N.new('ShaderNodeTexCoord'); attr = N.new('ShaderNodeVertexColor'); attr.layer_name = "Part"
    sep = N.new('ShaderNodeSeparateColor'); L.new(attr.outputs['Color'], sep.inputs[0]); part = sep.outputs[0]
    def M(op, x, y=None, clamp=False):
        nd = N.new('ShaderNodeMath'); nd.operation = op; nd.use_clamp = clamp
        for i, v in enumerate((x, y)):
            if v is None: continue
            if isinstance(v, (int, float)): nd.inputs[i].default_value = v
            else: L.new(v, nd.inputs[i])
        return nd.outputs[0]
    def mix(fac, p, q, blend='MIX'):
        nd = N.new('ShaderNodeMix'); nd.data_type = 'RGBA'; nd.blend_type = blend
        for s, v in ((nd.inputs[0], fac), (nd.inputs[6], p), (nd.inputs[7], q)):
            if isinstance(v, (int, float)): s.default_value = v
            elif isinstance(v, tuple): s.default_value = (*v, 1)
            else: L.new(v, s)
        return nd.outputs[2]
    def isk(k): return M('LESS_THAN', M('ABSOLUTE', M('SUBTRACT', part, k * 0.2)), 0.08)
    def anyk(*ks):
        r = isk(ks[0])
        for k in ks[1:]: r = M('MAXIMUM', r, isk(k))
        return r
    def noise(scale, seed, detail=2.0, warp=0.0):
        nz = N.new('ShaderNodeTexNoise'); nz.noise_dimensions = '4D'; nz.inputs['Scale'].default_value = scale
        nz.inputs['Detail'].default_value = detail; nz.inputs['Roughness'].default_value = 0.5; nz.inputs['W'].default_value = seed
        if 'Distortion' in nz.inputs: nz.inputs['Distortion'].default_value = warp
        L.new(tc.outputs['Object'], nz.inputs['Vector']); return nz.outputs['Fac']
    def ramp(fac, stops):
        r = N.new('ShaderNodeValToRGB'); r.color_ramp.interpolation = 'CONSTANT'; el = r.color_ramp.elements
        while len(el) < len(stops): el.new(0.5)
        for e, (p, c) in zip(el, stops): e.position = p; e.color = (*c, 1)
        L.new(fac, r.inputs[0]); return r.outputs[0]
    def srgb(c): return tuple((x / 255.0) ** 2.2 for x in c)
    def band(fac, lo, hi): return M('MULTIPLY', M('GREATER_THAN', fac, lo), M('LESS_THAN', fac, hi))
    # the prints, in linear colour, the colours read off the owner's pictures
    if kind == 'desert':        # three-colour desert: pinkish sand, light brown blotches, thin red-brown worms
        sand, light, worm = srgb((186, 167, 150)), srgb((158, 142, 120)), srgb((122, 84, 68))
        c1 = ramp(noise(6.0, 2.1), [(0, sand), (0.56, light)])
        print_ = mix(band(noise(8.0, 7.3, 2.0, 0.6), 0.505, 0.545), c1, worm)
    elif kind == 'm81':         # the green woodland: khaki, leaf green, brown, black streaks
        c1 = ramp(noise(10.0, 5.5, 2.0, 0.3), [(0, srgb((146, 136, 102))), (0.42, srgb((66, 82, 52))), (0.57, srgb((94, 72, 50)))])
        print_ = mix(M("GREATER_THAN", noise(14.0, 8.8, 1.0, 0.4), 0.62), c1, srgb((34, 33, 28)))
    else:                       # the forest woodland: big sand-tan, green and brown blotches, black patches
        c1 = ramp(noise(6.5, 9.1, 2.0, 0.3), [(0, srgb((168, 150, 116))), (0.43, srgb((80, 90, 56))), (0.57, srgb((100, 76, 56)))])
        print_ = mix(M("GREATER_THAN", noise(9.0, 3.7, 1.0, 0.3), 0.63), c1, srgb((38, 35, 30)))
    shade = M('ADD', M('MULTIPLY', ao.outputs['Color'], 0.75), 0.25)
    cs = N.new('ShaderNodeCombineColor')
    for i in range(3): L.new(shade, cs.inputs[i])
    cloth = mix(1.0, print_, cs.outputs[0], 'MULTIPLY')
    orig = tex.outputs['Color']
    # the sheet's own light and dark about a mean: the folds of the cuff, the carrier's webbing and pouches
    bw = N.new('ShaderNodeRGBToBW'); L.new(orig, bw.inputs[0])
    def keep_shade(colour, mean):
        rel = M('MINIMUM', M('DIVIDE', bw.outputs[0], mean), 1.5); cr = N.new('ShaderNodeCombineColor')
        for i in range(3): L.new(rel, cr.inputs[i])
        return mix(1.0, colour, cr.outputs[0], 'MULTIPLY')
    hs = N.new('ShaderNodeSeparateColor'); hs.mode = 'HSV'; L.new(orig, hs.inputs[0])
    green = M('MULTIPLY', M('GREATER_THAN', hs.outputs[0], 0.17), M('GREATER_THAN', hs.outputs[1], 0.10))   # the olive pouches keep their own
    col = orig
    if kind != 'desert':
        col = mix(isk(CLOTH), col, cloth)
        vest = keep_shade(srgb((96, 100, 66)), 0.13) if kind == 'm81' else keep_shade(print_, 0.17)
        col = mix(M('MULTIPLY', isk(VEST), M('SUBTRACT', 1.0, green)), col, vest)
    if down: col = mix(anyk(CUFF, FORE), col, cloth)
    elif kind != 'desert': col = mix(isk(CUFF), col, keep_shade(srgb((168, 156, 124)) if kind == 'm81' else srgb((176, 160, 128)), 0.36))
    L.new(col, em.inputs['Color'])
    return m

sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'
for o in sc.objects: o.select_set(o == ob)
bpy.context.view_layer.objects.active = ob
# ambient occlusion, once (the folds and the shade under the carrier, for the new prints)
ao_img = bpy.data.images.new("ao", TEX, TEX, alpha=False)
it = mat.node_tree.nodes.new('ShaderNodeTexImage'); it.image = ao_img; mat.node_tree.nodes.active = it
if not os.environ.get("PARTS_ONLY"): sc.cycles.samples = 48; bpy.ops.object.bake(type='AO')
mat.node_tree.nodes.remove(it)
sc.cycles.samples = 1
jobs = [("body_desert_long", "desert", True), ("body_m81_rolled", "m81", False), ("body_m81_long", "m81", True),
        ("body_forest_rolled", "forest", False), ("body_forest_long", "forest", True)]
for name, kind, down in ([] if os.environ.get("PARTS_ONLY") else jobs):
    m = nodes_for(kind, down)
    img = bpy.data.images.new(name, TEX, TEX, alpha=False)
    t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = img; m.node_tree.nodes.active = t
    me.materials.clear(); me.materials.append(m)
    bpy.ops.object.bake(type='EMIT')
    img.filepath_raw = os.path.join(DIR, name + ".png"); img.file_format = 'PNG'; img.save()
    print("[outfits] baked", name)
me.materials.clear(); me.materials.append(mat)

sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
if PREV:
    os.makedirs(PREV, exist_ok=True)
    sc.render.resolution_x, sc.render.resolution_y = 700, 900
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.7, 0.7, 0.7, 1)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.0
    def shots(tag):
        for nm, (x, y, rz) in {"front": (0, -4, 0), "back": (0, 4, 180)}.items():
            cam.location = (x, y, 0.95); cam.rotation_euler = (math.radians(90), 0, math.radians(rz))
            sc.render.filepath = os.path.join(PREV, f"{tag}_{nm}.png"); bpy.ops.render.render(write_still=True)
    pm = bpy.data.materials.new("part"); pm.use_nodes = True; nt = pm.node_tree
    vc = nt.nodes.new('ShaderNodeVertexColor'); vc.layer_name = "Part"
    r = nt.nodes.new('ShaderNodeValToRGB'); r.color_ramp.interpolation = 'CONSTANT'; el = r.color_ramp.elements
    while len(el) < 5: el.new(0.5)
    for e, (p, c) in zip(el, [(0, (0.5, 0.5, 0.5)), (0.1, (0.1, 0.6, 0.1)), (0.3, (0.9, 0.6, 0.1)), (0.5, (0.9, 0.2, 0.6)), (0.7, (0.1, 0.3, 0.9))]): e.position = p; e.color = (*c, 1)
    sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(vc.outputs['Color'], sp.inputs[0]); nt.links.new(sp.outputs[0], r.inputs[0])
    nt.links.new(r.outputs[0], nt.nodes["Principled BSDF"].inputs['Base Color'])
    me.materials.clear(); me.materials.append(pm); shots("parts")
    me.materials.clear(); me.materials.append(mat)
    if not os.environ.get("PARTS_ONLY"):
        bt = next(nd for nd in mat.node_tree.nodes if nd.type == 'TEX_IMAGE' and nd.image == base)
        for name, _, _ in jobs:
            bt.image = bpy.data.images[name]; shots(name)
        bt.image = base

for o in sc.objects: o.select_set(o == ob)
bpy.ops.export_scene.gltf(filepath=OUT, use_selection=True, export_format='GLB', export_image_format='JPEG', export_jpeg_quality=92)
print("[outfits] exported", OUT)
