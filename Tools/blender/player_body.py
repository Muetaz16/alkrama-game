# The main character's own body (owner, Dec 2026): a Tripo scan of him (one textured mesh, about 5 million
# triangles, arms out; since Dec 4 a T-pose in a white T-shirt and jeans) made into a game body that fits the soldier's skeleton and wears
# army camouflage.
#   blender -b --factory-startup -P Tools/blender/player_body.py -- <scan.glb> <out.glb> <preview dir>
# 1. the scan is stood the way the soldier's bind pose stands (Unity mesh space of Ch15: 1.80 m to the top of the
#    head, arms straight out to the sides): scaled to his height, centred, and the arms - which the scan holds
#    swept forward - swung back about the shoulders onto the soldier's arm line
# 2. a light copy (~40k triangles) with its own UVs
# 3. one texture baked from the scan onto it: his own face, neck and hands; the jacket and the jeans repainted as
#    olive/tan/brown field camouflage that keeps the scan's folds and shadows, the shoes darkened to
#    boots
import bpy, bmesh, sys, os, math, numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, PREV = args[0], args[1], args[2]
os.makedirs(PREV, exist_ok=True)

HEIGHT = 1.80                     # the soldier, top of the head
TARGET_TRIS = 40000
TEX = 2048
NECK_Z, HAND_X, BOOT_Z = 1.53, 0.72, 0.10      # skin above the neck line and beyond the wrists; boots below this
SHIRT_Z = 0.98                                  # the hem of his shirt

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
hi = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
bpy.context.view_layer.objects.active = hi
for o in bpy.context.scene.objects: o.select_set(o == hi)
bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = hi.data
n = len(me.vertices)
v = np.empty(n * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3).astype(np.float64)
print(f"[body] scan: {n} vertices, {len(me.polygons)} faces, bounds {v.min(0)} .. {v.max(0)}")

# ---- 1. stand him like the soldier (Blender: z up, he faces -y, his left hand at +x)
s = HEIGHT / v[:, 2].max()
v *= s
torso = v[(v[:, 2] > 1.05) & (v[:, 2] < 1.25)]
v[:, 0] -= (torso[:, 0].min() + torso[:, 0].max()) / 2
v[:, 1] -= (torso[:, 1].min() + torso[:, 1].max()) / 2
print(f"[body] scaled x{s:.3f}; arm span {v[:,0].min():.3f} .. {v[:,0].max():.3f}")

def straighten(side):
    # centre line of the arm (upper arm to wrist), and the shoulder it swings about
    arm = v[(side * v[:, 0] > 0.36) & (side * v[:, 0] < 0.70) & (v[:, 2] > 1.25)]
    xs = np.arange(0.38, 0.70, 0.02); cy, cz = [], []
    for x in xs:
        sl = arm[(side * arm[:, 0] >= x) & (side * arm[:, 0] < x + 0.02)]
        cy.append((sl[:, 1].min() + sl[:, 1].max()) / 2); cz.append((sl[:, 2].min() + sl[:, 2].max()) / 2)
    ky = np.polyfit(xs, cy, 1)[0]; kz = np.polyfit(xs, cz, 1)[0]
    yaw = math.atan(ky)                                   # forward sweep of the arm, per unit out
    pitch = math.atan(kz) - math.atan((1.387 - 1.427) / (0.690 - 0.194))   # the soldier's arm drops a little
    piv = np.array([side * 0.19, np.polyval(np.polyfit(xs, cy, 1), 0.19), 1.43])
    d = side * (v[:, 0] - piv[0])
    w = np.clip((d - 0.0) / 0.12, 0, 1); w = w * w * (3 - 2 * w)    # nothing moves inside the shoulder, all past 12 cm
    w[v[:, 2] < 1.15] = 0                                  # never the hips or legs
    a = -yaw * w * side; b = -pitch * w
    p = v - piv
    # swing about the vertical (sweep), then about the front-back axis (lift)
    x1 = p[:, 0] * np.cos(a) - p[:, 1] * np.sin(a); y1 = p[:, 0] * np.sin(a) + p[:, 1] * np.cos(a); z1 = p[:, 2]
    bb = b * side
    x2 = x1 * np.cos(bb) - z1 * np.sin(bb); z2 = x1 * np.sin(bb) + z1 * np.cos(bb)
    v[:, 0], v[:, 1], v[:, 2] = x2 + piv[0], y1 + piv[1], z2 + piv[2]
    print(f"[body] {'left' if side > 0 else 'right'} arm swung {math.degrees(yaw):+.1f} deg (sweep), {math.degrees(pitch):+.1f} deg (lift) about {piv.round(3)}")

straighten(1); straighten(-1)
me.vertices.foreach_set("co", v.astype(np.float32).ravel()); me.update()
for side in (1, -1):
    arm = v[(side * v[:, 0] > 0.60) & (side * v[:, 0] < 0.70)]
    print(f"[body] {'left' if side > 0 else 'right'} wrist now: y {arm[:,1].mean():+.3f} z {arm[:,2].mean():.3f} (soldier y {0.035:+.3f}, z 1.387); fingertips at {side * v[:,0].max() if side > 0 else v[:,0].min():.3f}")

# ---- 2. the light copy
lo = hi.copy(); lo.data = hi.data.copy(); lo.name = "PlayerBody"; bpy.context.collection.objects.link(lo)
bpy.context.view_layer.objects.active = lo
for o in bpy.context.scene.objects: o.select_set(o == lo)
# the scan's vertices are split along its UV seams: weld them first, or the decimation stops at the seams
bm = bmesh.new(); bm.from_mesh(lo.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
loose = [vv for vv in bm.verts if not vv.link_faces]; bmesh.ops.delete(bm, geom=loose, context='VERTS')
bm.to_mesh(lo.data); bm.free(); lo.data.update()
print(f"[body] welded: {len(lo.data.vertices)} vertices, {len(lo.data.polygons)} faces")
dec = lo.modifiers.new("dec", 'DECIMATE'); dec.ratio = TARGET_TRIS / max(1, len(hi.data.polygons)); dec.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=dec.name)
if len(lo.data.polygons) > TARGET_TRIS * 1.3:
    dec = lo.modifiers.new("dec2", 'DECIMATE'); dec.ratio = TARGET_TRIS / len(lo.data.polygons); dec.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=dec.name)
print(f"[body] light copy: {len(lo.data.vertices)} vertices, {len(lo.data.polygons)} faces")
while lo.data.uv_layers: lo.data.uv_layers.remove(lo.data.uv_layers[0])
lo.data.uv_layers.new(name="UVMap")
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.003)
bpy.ops.object.mode_set(mode='OBJECT')
bpy.ops.object.shade_smooth()

# ---- 3. what the bake sees on the scan: his texture, or camouflage keeping the texture's light and dark
scan_mat = hi.data.materials[0]
base_img = next(nd.image for nd in scan_mat.node_tree.nodes if nd.type == 'TEX_IMAGE' and nd.image and
                any(l.to_socket.name == 'Base Color' for l in nd.outputs[0].links))
m = bpy.data.materials.new("BakeSource"); m.use_nodes = True
nt = m.node_tree; N = nt.nodes; L = nt.links; N.clear()
out = N.new('ShaderNodeOutputMaterial'); em = N.new('ShaderNodeEmission'); L.new(em.outputs[0], out.inputs['Surface'])
tex = N.new('ShaderNodeTexImage'); tex.image = base_img
tc = N.new('ShaderNodeTexCoord'); sep = N.new('ShaderNodeSeparateXYZ'); L.new(tc.outputs['Object'], sep.inputs[0])
def math_node(op, a, b=None, clamp=False):
    nd = N.new('ShaderNodeMath'); nd.operation = op; nd.use_clamp = clamp
    (L.new(a, nd.inputs[0]) if not isinstance(a, (int, float)) else nd.inputs[0].__setattr__('default_value', a))
    if b is not None: (L.new(b, nd.inputs[1]) if not isinstance(b, (int, float)) else nd.inputs[1].__setattr__('default_value', b))
    return nd.outputs[0]
def mix(fac, a, b, blend='MIX'):
    """colour mix; the Mix node has float/vector/colour sockets of the same names, so by index"""
    nd = N.new('ShaderNodeMix'); nd.data_type = 'RGBA'; nd.blend_type = blend
    for sock, val in ((nd.inputs[0], fac), (nd.inputs[6], a), (nd.inputs[7], b)):
        if isinstance(val, (int, float)): sock.default_value = val
        elif isinstance(val, tuple): sock.default_value = (*val[:3], 1)
        else: L.new(val, sock)
    return nd.outputs[2]
def step(x, edge, width):        # 0 below edge, 1 above, over width
    return math_node('MULTIPLY', math_node('SUBTRACT', x, edge - width / 2), 1 / width, clamp=True)
# camouflage: two noises in body space, cut into four colours (blotches ~20-30 cm, as field camo)
def noise(scale, seed):
    nz = N.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = scale; nz.inputs['Detail'].default_value = 3.0
    nz.noise_dimensions = '4D'; nz.inputs['Roughness'].default_value = 0.55; nz.inputs['W'].default_value = seed
    L.new(tc.outputs['Object'], nz.inputs['Vector']); return nz.outputs['Fac']
def ramp(fac, stops):
    r = N.new('ShaderNodeValToRGB'); r.color_ramp.interpolation = 'CONSTANT'
    el = r.color_ramp.elements
    while len(el) < len(stops): el.new(0.5)
    for e, (pos, col) in zip(el, stops): e.position = pos; e.color = (*col, 1)
    L.new(fac, r.inputs[0]); return r.outputs[0]
tan, olive, brown, green = (0.42, 0.37, 0.26), (0.25, 0.26, 0.15), (0.25, 0.18, 0.11), (0.12, 0.15, 0.09)
c1 = ramp(noise(6.0, 1.3), [(0.0, tan), (0.46, olive), (0.60, green)])
blot = step(noise(8.0, 7.7), 0.59, 0.01)
camo = mix(blot, c1, brown)
# the scan's light and dark (folds, shadow under the arms) carried on to the camouflage
bw = N.new('ShaderNodeRGBToBW'); L.new(tex.outputs['Color'], bw.inputs[0])
shade = math_node('MINIMUM', math_node('ADD', math_node('MULTIPLY', bw.outputs[0], 1.25), 0.36), 1.15)
# a white shirt over the hips (the Dec 4 scan) would wash the top out against the jeans: up there the scan's
# light and dark are squeezed (white as dark as the jeans, his bare arms not much darker), the folds kept
shirt = step(sep.outputs['Z'], SHIRT_Z, 0.04)
shade = mix(shirt, shade, math_node('MINIMUM', math_node('ADD', math_node('MULTIPLY', bw.outputs[0], 0.6), 0.32), 0.86))
cs = N.new('ShaderNodeCombineColor')
for i in range(3): L.new(shade, cs.inputs[i])
cloth = mix(1.0, camo, cs.outputs[0], 'MULTIPLY')
# boots: the shoes, darker and browner
boots = math_node('SUBTRACT', 1, step(sep.outputs['Z'], BOOT_Z, 0.02))
cloth = mix(boots, cloth, mix(1.0, tex.outputs['Color'], (0.55, 0.45, 0.35), 'MULTIPLY'))
# his own skin: above the neck line and past the wrists
ax = math_node('ABSOLUTE', sep.outputs['X'])
skin = math_node('MAXIMUM', step(sep.outputs['Z'], NECK_Z, 0.02), step(ax, HAND_X, 0.02))
# the jacket's ochre collar and cuffs reach into those parts: they are cloth, told from skin by colour (ochre has
# much less blue in it than skin); the top of the head is always his own
rgb = N.new('ShaderNodeSeparateColor'); L.new(tex.outputs['Color'], rgb.inputs[0])
ratio = math_node('DIVIDE', rgb.outputs[2], math_node('MAXIMUM', rgb.outputs[0], 0.02))
ochre = math_node('SUBTRACT', 1, step(ratio, 0.5, 0.08))
below_face = math_node('SUBTRACT', 1, step(sep.outputs['Z'], 1.64, 0.02))
# but not his beard and chin (the front, above the collar line) nor his hands (past the cuffs)
front = math_node('SUBTRACT', 1, step(sep.outputs['Y'], -0.03, 0.02))
below_face = math_node('MULTIPLY', below_face, math_node('SUBTRACT', 1, math_node('MULTIPLY', front, step(sep.outputs['Z'], 1.52, 0.02))))
below_face = math_node('MULTIPLY', below_face, math_node('SUBTRACT', 1, step(ax, 0.775, 0.02)))
skin = math_node('MULTIPLY', skin, math_node('SUBTRACT', 1, math_node('MULTIPLY', ochre, below_face)))
L.new(mix(skin, cloth, tex.outputs['Color']), em.inputs['Color'])
hi.data.materials.clear(); hi.data.materials.append(m)

# ---- bake it on to the light copy
img = bpy.data.images.new("PlayerBody_Albedo", TEX, TEX, alpha=False)
lm = bpy.data.materials.new("PlayerBody"); lm.use_nodes = True
it = lm.node_tree.nodes.new('ShaderNodeTexImage'); it.image = img
bsdf = lm.node_tree.nodes["Principled BSDF"]; lm.node_tree.links.new(it.outputs['Color'], bsdf.inputs['Base Color'])
bsdf.inputs['Roughness'].default_value = 0.85
lo.data.materials.clear(); lo.data.materials.append(lm)
lm.node_tree.nodes.active = it
sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 1; sc.cycles.device = 'CPU'
bk = sc.render.bake; bk.use_selected_to_active = True; bk.cage_extrusion = 0.03; bk.max_ray_distance = 0.08; bk.margin = 8
for o in sc.objects: o.select_set(o in (hi, lo))
bpy.context.view_layer.objects.active = lo
bpy.ops.object.bake(type='EMIT')
img.filepath_raw = os.path.join(PREV, "PlayerBody_Albedo.png"); img.file_format = 'PNG'; img.save()
# then: python Tools/blender/albedo_pale_fix.py <that png> - the white T-shirt still shows on the shoulders and upper arms
print("[body] baked", img.filepath_raw)

# ---- previews of the light body (front, back, side) and the export
bpy.data.objects.remove(hi, do_unlink=True)
sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
sc.render.resolution_x, sc.render.resolution_y = 900, 1100
world = bpy.data.worlds.new("w"); sc.world = world; world.use_nodes = True; world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
world.node_tree.nodes["Background"].inputs[0].default_value = (0.8, 0.8, 0.82, 1)
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); sc.collection.objects.link(sun); sun.data.energy = 3.0
sun.rotation_euler = (math.radians(50), 0, math.radians(30))
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.1
for name, (px, py, rz) in {"front": (0, -4, 0), "back": (0, 4, 180), "side": (-4, 0, -90)}.items():
    cam.location = (px, py, 0.95); cam.rotation_euler = (math.radians(90), 0, math.radians(rz))
    sc.render.filepath = os.path.join(PREV, f"body_{name}.png"); bpy.ops.render.render(write_still=True)
for o in sc.objects: o.select_set(o == lo)
bpy.ops.export_scene.gltf(filepath=OUT, use_selection=True, export_format='GLB', export_image_format='JPEG', export_jpeg_quality=92)
print("[body] exported", OUT)
