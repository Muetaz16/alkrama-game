# The hero's outfits on his Meshy body (owner, 8 Dec 2026: "make the clothes work" - the uniforms on the character
# screen: three-colour desert, army olive, urban grey, woodland; sleeves rolled or down; and the two plate carriers of
# his pictures, coyote tan and woodland). The Meshy body is one texture, its pieces scattered over the sheet, so:
# 1. every piece of the sheet (a UV island) is sorted by what it is - his skin, the uniform cloth, the plate carrier,
#    or the rest (face, hair, boots, knee pads, buckles) - from its colour and where it is on him; the sort is written
#    into the mesh as a vertex colour (R: 0 rest, 0.25 cloth, 0.5 carrier, 0.75 forearm skin), so Unity can give the
#    carrier its own material
# 2. one sheet is baked per outfit: the cloth in that outfit's print (made in his own body space, so it runs on across
#    the seams), shaded by the sheet's own ambient occlusion; with the sleeves down the forearms are cloth too; the
#    rest is the Meshy sheet itself. One more sheet for the woodland carrier.
#   blender -b --factory-startup -P Tools/blender/hero_outfits.py -- <stood.glb> <out.glb> <out dir> [preview dir]
import bpy, bmesh, sys, os, math, numpy as np, colorsys

a = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, DIR = a[0], a[1], a[2]; PREV = a[3] if len(a) > 3 else None
os.makedirs(DIR, exist_ok=True)
TEX = 2048
REST, CLOTH, VEST, FORE = 0, 1, 2, 3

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

# ---- 1. the islands and what each one is
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
uvl = bm.loops.layers.uv.active
nf = len(bm.faces); parent = list(range(nf))
def find(x):
    while parent[x] != x: parent[x] = parent[parent[x]]; x = parent[x]
    return x
for e in bm.edges:
    if len(e.link_faces) != 2: continue
    f0, f1 = e.link_faces
    def uvs(f):
        d = {}
        for l in f.loops: d[l.vert.index] = l[uvl].uv.copy()
        return d
    u0, u1 = uvs(f0), uvs(f1)
    if all((u0[v.index] - u1[v.index]).length < 1e-5 for v in e.verts): parent[find(f0.index)] = find(f1.index)
def sample(uv):
    x = min(W - 1, max(0, int(uv.x * W))); y = min(H - 1, max(0, int(uv.y * H))); return px[y, x]
fcol = np.zeros((nf, 3)); fpos = np.zeros((nf, 3)); farea = np.zeros(nf)
for f in bm.faces:
    c = sum((sample(l[uvl].uv) for l in f.loops), np.zeros(3)) / len(f.loops)
    cu = sum((l[uvl].uv for l in f.loops), f.loops[0][uvl].uv * 0) / len(f.loops)
    fcol[f.index] = (c + sample(cu)) / 2; fpos[f.index] = f.calc_center_median(); farea[f.index] = f.calc_area()
root = np.array([find(i) for i in range(nf)])
def hsv(c): return colorsys.rgb_to_hsv(*np.clip(c, 0, 1))
def skinlike(c): r, g, b = c; return r > g * 1.18 and r > b * 1.22 and max(c) > 0.42
def tanlike(c):
    h, s, v = hsv(c); return 0.06 < h < 0.16 and 0.12 < s < 0.50 and 0.30 < v < 0.80
cls = np.zeros(nf, int); counts = {}
for r in np.unique(root):
    idx = np.where(root == r)[0]; w = farea[idx] + 1e-9
    col = (fcol[idx] * w[:, None]).sum(0) / w.sum(); pos = (fpos[idx] * w[:, None]).sum(0) / w.sum()
    std = np.sqrt((((fcol[idx] - col) ** 2).sum(1) * w).sum() / w.sum())
    skin = (np.array([skinlike(c) for c in fcol[idx]]) * w).sum() / w.sum()
    tan = (np.array([tanlike(c) for c in fcol[idx]]) * w).sum() / w.sum()
    x, y, z = pos
    if skin > 0.5: k = FORE if (abs(x) > 0.36 and z > 1.2) else REST
    elif z > 1.60 or z < 0.20: k = REST                                              # head and hair; boots
    elif tan > 0.55 and 0.92 < z < 1.56 and abs(x) < 0.32: k = VEST                  # the carrier: tan, on the trunk
    elif 0.38 < z < 0.64 and y < -0.02 and std < 0.06: k = REST                      # knee pads: one plain colour, in front of the knee
    else: k = CLOTH
    cls[idx] = k; counts[k] = counts.get(k, 0) + w.sum()
print("[outfits] islands:", len(np.unique(root)), "area by class (rest, cloth, vest, forearm):", [round(counts.get(k, 0), 3) for k in range(4)])

# the sort into the mesh: a face-corner colour (the export splits points where it changes)
bm.free()
ca = me.color_attributes.new("Part", 'BYTE_COLOR', 'CORNER')
for poly in me.polygons:
    v = cls[poly.index] * 0.25
    for li in poly.loop_indices: ca.data[li].color = (v, 0, 0, 1)
me.update()

# ---- 2. the sheets
def nodes_for(kind, sleeves_down, vest=None):
    """kind: desert / olive / urban / wood (wood keeps the sheet's own print); vest: 'wood' bakes the carrier alone"""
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
    def isk(k): return M('LESS_THAN', M('ABSOLUTE', M('SUBTRACT', part, k * 0.25)), 0.1)
    def noise(scale, seed, detail=2.0):
        nz = N.new('ShaderNodeTexNoise'); nz.noise_dimensions = '4D'; nz.inputs['Scale'].default_value = scale
        nz.inputs['Detail'].default_value = detail; nz.inputs['Roughness'].default_value = 0.5; nz.inputs['W'].default_value = seed
        L.new(tc.outputs['Object'], nz.inputs['Vector']); return nz.outputs['Fac']
    def ramp(fac, stops):
        r = N.new('ShaderNodeValToRGB'); r.color_ramp.interpolation = 'CONSTANT'; el = r.color_ramp.elements
        while len(el) < len(stops): el.new(0.5)
        for e, (p, c) in zip(el, stops): e.position = p; e.color = (*c, 1)
        L.new(fac, r.inputs[0]); return r.outputs[0]
    def srgb(c): return tuple((x / 255.0) ** 2.2 for x in c)
    # the prints (blotches 10-30 cm, as the real ones), in linear colour
    if kind == 'desert':        # three-colour desert: sand, light brown, dark brown
        sand, khaki, brown = srgb((196, 170, 126)), srgb((150, 128, 90)), srgb((105, 82, 58))
        cloth = ramp(noise(5.5, 2.1), [(0, sand), (0.50, khaki), (0.62, brown)])
    elif kind == 'olive':
        cloth = mix(M('MULTIPLY', noise(30, 4.4, 4), 0.25), srgb((88, 92, 62)), srgb((70, 74, 48)))
    elif kind == 'urban':       # grey, light grey, charcoal
        cloth = ramp(noise(6.0, 3.3), [(0, srgb((150, 150, 148))), (0.47, srgb((108, 109, 108))), (0.60, srgb((62, 63, 64)))])
    else:                       # woodland (the carrier, and the forearms when the sleeves are down): green, brown, black, khaki
        c1 = ramp(noise(6.5, 5.5), [(0, srgb((128, 118, 80))), (0.44, srgb((62, 78, 50))), (0.58, srgb((84, 62, 42)))])
        cloth = mix(M('GREATER_THAN', noise(9.0, 8.8), 0.62), c1, srgb((30, 30, 26)))
    shade = M('ADD', M('MULTIPLY', ao.outputs['Color'], 0.75), 0.25)
    cs = N.new('ShaderNodeCombineColor')
    for i in range(3): L.new(shade, cs.inputs[i])
    cloth_shaded = mix(1.0, cloth, cs.outputs[0], 'MULTIPLY')
    orig = tex.outputs['Color']
    if vest:
        # the carrier in the woodland print, keeping its own light and dark (webbing, pouches) about its mean tan
        bw = N.new('ShaderNodeRGBToBW'); L.new(orig, bw.inputs[0]); rel = M('MINIMUM', M('DIVIDE', bw.outputs[0], 0.30), 1.6)
        cr = N.new('ShaderNodeCombineColor')
        for i in range(3): L.new(rel, cr.inputs[i])
        col = mix(isk(VEST), orig, mix(1.0, cloth, cr.outputs[0], 'MULTIPLY'))
    else:
        cl = isk(CLOTH) if kind != 'wood' else 0.0
        if sleeves_down: cl = M('MAXIMUM', cl, isk(FORE)) if not isinstance(cl, float) else isk(FORE)
        col = mix(cl, orig, cloth_shaded) if not isinstance(cl, float) else orig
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
jobs = [("body_desert_rolled", "desert", False, None), ("body_desert_long", "desert", True, None), ("body_olive_long", "olive", True, None),
        ("body_urban_long", "urban", True, None), ("body_wood_long", "wood", True, None), ("vest_wood", "wood", False, "wood")]
for name, kind, down, vest in ([] if os.environ.get("PARTS_ONLY") else jobs):
    m = nodes_for(kind, down, vest)
    img = bpy.data.images.new(name, TEX, TEX, alpha=False)
    t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = img; m.node_tree.nodes.active = t
    me.materials.clear(); me.materials.append(m)
    bpy.ops.object.bake(type='EMIT')
    img.filepath_raw = os.path.join(DIR, name + ".png"); img.file_format = 'PNG'; img.save()
    print("[outfits] baked", name)
me.materials.clear(); me.materials.append(mat)

if PREV:
    os.makedirs(PREV, exist_ok=True)
    pm = bpy.data.materials.new("part"); pm.use_nodes = True; nt = pm.node_tree
    vc = nt.nodes.new('ShaderNodeVertexColor'); vc.layer_name = "Part"
    r = nt.nodes.new('ShaderNodeValToRGB'); r.color_ramp.interpolation = 'CONSTANT'; el = r.color_ramp.elements
    while len(el) < 4: el.new(0.5)
    for e, (p, c) in zip(el, [(0, (0.5, 0.5, 0.5)), (0.2, (0.1, 0.6, 0.1)), (0.45, (0.9, 0.6, 0.1)), (0.7, (0.9, 0.2, 0.6))]): e.position = p; e.color = (*c, 1)
    sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(vc.outputs['Color'], sp.inputs[0]); nt.links.new(sp.outputs[0], r.inputs[0])
    nt.links.new(r.outputs[0], nt.nodes["Principled BSDF"].inputs['Base Color'])
    me.materials.clear(); me.materials.append(pm)
    sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x, sc.render.resolution_y = 700, 900
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.7, 0.7, 0.7, 1)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.0
    for nm, (x, y, rz) in {"front": (0, -4, 0), "back": (0, 4, 180)}.items():
        cam.location = (x, y, 0.95); cam.rotation_euler = (math.radians(90), 0, math.radians(rz))
        sc.render.filepath = os.path.join(PREV, f"parts_{nm}.png"); bpy.ops.render.render(write_still=True)
    me.materials.clear(); me.materials.append(mat)

for o in sc.objects: o.select_set(o == ob)
bpy.ops.export_scene.gltf(filepath=OUT, use_selection=True, export_format='GLB', export_image_format='JPEG', export_jpeg_quality=92,
                          export_vertex_color='ACTIVE')
print("[outfits] exported", OUT)
