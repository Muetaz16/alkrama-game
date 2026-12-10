# Smoke and fire flipbooks for Benghazi/VolumetricSmoke (Round 4 VFX, 10 Dec 2026).
#
#   "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b --factory-startup -P Tools/blender/make_smoke_vfx.py -- <tiles_dir> [smoke_tile] [fire_tile] [samples]
#
# Renders, frame by frame, a real volume (Cycles, multiple scattering) of one puff's life - a cauliflower of seven lobes
# whose outline is broken by domain-warped 4D noise that boils as it grows, breaks up and thins - and a fireball that
# burns from a white-gold core to broken embers. Each frame is a still with the time value t set in the node tree.
#
# Smoke, two renders a frame under three coloured suns each (light is additive in a volume, so one render carries three
# directions in its three channels):
#   lit_pos_###.png   R: sun from the right (+X)   G: from above (+Z)   B: from the camera's side (front)   A: coverage
#   lit_neg_###.png   R: from the left (-X)        G: from below (-Z)   B: from behind (back light)
# Fire, one render a frame: fire_###.png, the light it gives (linear, scaled into 0..1) and its coverage.
# The atlases (8 x 8) are put together by Tools/blender/pack_smoke_vfx.py; the values are linear ('Raw' view).
import bpy, sys, math, os, random

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.abspath("smoke_tiles")
SMOKE_TILE = int(argv[1]) if len(argv) > 1 else 256
FIRE_TILE = int(argv[2]) if len(argv) > 2 else 128
SAMPLES = int(argv[3]) if len(argv) > 3 else 48
FRAMES = 64
os.makedirs(OUT, exist_ok=True)

sc = bpy.context.scene
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
sc.render.engine = 'CYCLES'
prefs = bpy.context.preferences.addons['cycles'].preferences
for dev in ('OPTIX', 'CUDA', 'HIP', 'NONE'):
    try:
        prefs.compute_device_type = dev; prefs.get_devices()
        if dev == 'NONE' or any(d.type == dev for d in prefs.devices): break
    except Exception: pass
for d in prefs.devices: d.use = True
sc.cycles.device = 'GPU' if prefs.compute_device_type != 'NONE' else 'CPU'
print("device", prefs.compute_device_type, sc.cycles.device)
sc.cycles.samples = SAMPLES
sc.cycles.use_denoising = True
sc.cycles.volume_bounces = 3
sc.cycles.max_bounces = 6
sc.cycles.volume_step_rate = 0.5
sc.render.film_transparent = True
sc.view_settings.view_transform = 'Raw' if 'Raw' in [i.identifier for i in sc.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Standard'
sc.view_settings.look = 'None'
sc.render.image_settings.file_format = 'PNG'
sc.render.image_settings.color_mode = 'RGBA'
sc.render.image_settings.color_depth = '16'
if sc.world is None: sc.world = bpy.data.worlds.new("World")
sc.world.use_nodes = True
bg = sc.world.node_tree.nodes.get("Background")
if bg: bg.inputs[1].default_value = 0.0

# camera: orthographic, looking along +Y; screen right = +X, screen up = +Z
cam_data = bpy.data.cameras.new("Cam"); cam_data.type = 'ORTHO'; cam_data.ortho_scale = 3.6
cam = bpy.data.objects.new("Cam", cam_data); sc.collection.objects.link(cam)
cam.location = (0, -6, 0); cam.rotation_euler = (math.radians(90), 0, 0); sc.camera = cam

# the domain
bpy.ops.mesh.primitive_cube_add(size=4.0, location=(0, 0, 0)); dom = bpy.context.active_object; dom.name = "Domain"

def tree(name):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    return m, nt

def math_node(nt, op, a=None, b=None, va=0.0, vb=0.0):
    n = nt.nodes.new("ShaderNodeMath"); n.operation = op
    if a is not None: nt.links.new(a, n.inputs[0])
    else: n.inputs[0].default_value = va
    if b is not None: nt.links.new(b, n.inputs[1])
    else: n.inputs[1].default_value = vb
    return n.outputs[0]

def vmath(nt, op, a, b=None, vb=(0, 0, 0)):
    n = nt.nodes.new("ShaderNodeVectorMath"); n.operation = op
    nt.links.new(a, n.inputs[0])
    if b is not None: nt.links.new(b, n.inputs[1])
    else: n.inputs[1].default_value = vb
    return n

def field(nt, lobes, seed, warp_amp, boil_scale, amp0=0.3, amp1=0.45):
    """density field of the puff: a value node 't' drives growth, boiling, breaking up and thinning"""
    tv = nt.nodes.new("ShaderNodeValue"); tv.name = "t"; tv.outputs[0].default_value = 0.0
    t = tv.outputs[0]
    tc = nt.nodes.new("ShaderNodeTexCoord")
    p = tc.outputs["Object"]
    # domain warp, 4D (w = time): the outline folds and rolls as it rises
    nw = nt.nodes.new("ShaderNodeTexNoise"); nw.noise_dimensions = '4D'; nw.inputs["Scale"].default_value = 1.4
    nw.inputs["Detail"].default_value = 3.0; nw.inputs["Roughness"].default_value = 0.5
    nt.links.new(p, nw.inputs["Vector"]); nt.links.new(math_node(nt, 'MULTIPLY', t, None, vb=1.6 + seed * 0.13), nw.inputs["W"])
    wc = vmath(nt, 'SUBTRACT', nw.outputs["Color"], vb=(0.5, 0.5, 0.5))
    wamp = math_node(nt, 'MULTIPLY_ADD', t, None, vb=warp_amp * 0.8); wamp.node.inputs[2].default_value = warp_amp
    ws = nt.nodes.new("ShaderNodeVectorMath"); ws.operation = 'SCALE'; nt.links.new(wc.outputs[0], ws.inputs[0]); nt.links.new(wamp, ws.inputs["Scale"])
    pw = vmath(nt, 'ADD', p, ws.outputs[0])
    # growth: the lobes swell from 55 % to 100 % of their size over the life
    grow = math_node(nt, 'MULTIPLY_ADD', t, None, vb=0.3); grow.node.inputs[2].default_value = 0.52
    rnd = random.Random(seed); m = None
    for i in range(lobes):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0.12, 0.5) if i else 0.0
        c = (math.cos(a) * r, rnd.uniform(-0.15, 0.15), math.sin(a) * r * 0.9 + rnd.uniform(-0.05, 0.25))
        rad = rnd.uniform(0.36, 0.56) if i else 0.66
        d = vmath(nt, 'DISTANCE', pw.outputs[0], vb=c)
        q = math_node(nt, 'DIVIDE', d.outputs["Value"], math_node(nt, 'MULTIPLY', grow, None, vb=rad))
        m = q if m is None else math_node(nt, 'MINIMUM', m, q)
    # boiling detail: fine 4D noise, stronger as the puff ages and breaks up
    nb = nt.nodes.new("ShaderNodeTexNoise"); nb.noise_dimensions = '4D'; nb.inputs["Scale"].default_value = boil_scale
    nb.inputs["Detail"].default_value = 8.0; nb.inputs["Roughness"].default_value = 0.58
    nt.links.new(pw.outputs[0], nb.inputs["Vector"]); nt.links.new(math_node(nt, 'MULTIPLY', t, None, vb=2.3 + seed * 0.07), nb.inputs["W"])
    amp = math_node(nt, 'MULTIPLY_ADD', t, None, vb=amp1); amp.node.inputs[2].default_value = amp0
    detail = math_node(nt, 'MULTIPLY', math_node(nt, 'SUBTRACT', nb.outputs["Fac"], None, vb=0.5), amp)
    raw = math_node(nt, 'ADD', math_node(nt, 'SUBTRACT', None, m, va=1.0), detail)
    return t, raw

def smoothstep(nt, x, e0, e1):
    mr = nt.nodes.new("ShaderNodeMapRange"); mr.interpolation_type = 'SMOOTHSTEP'
    mr.inputs["From Min"].default_value = e0; mr.inputs["From Max"].default_value = e1
    nt.links.new(x, mr.inputs["Value"]); return mr.outputs["Result"]

# ---------------------------------------------------------------- smoke material
sm, nt = tree("Smoke")
t_s, raw = field(nt, 7, 11, 0.32, 3.6, amp0=0.3, amp1=0.35)
# thins out with age: dense to 35 % at the end; the edge softens as it breaks up
dens_scale = math_node(nt, 'MULTIPLY_ADD', t_s, None, vb=-0.65); dens_scale.node.inputs[2].default_value = 1.0
den = math_node(nt, 'MULTIPLY', math_node(nt, 'MULTIPLY', smoothstep(nt, raw, 0.02, 0.5), dens_scale), None, vb=16.0)
pv = nt.nodes.new("ShaderNodeVolumePrincipled")
pv.inputs["Color"].default_value = (0.9, 0.9, 0.9, 1); pv.inputs["Anisotropy"].default_value = 0.35
nt.links.new(den, pv.inputs["Density"])
out = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(pv.outputs[0], out.inputs["Volume"])

# ---------------------------------------------------------------- fire material
fm, ft = tree("Fire")
t_f, rawf = field(ft, 6, 23, 0.45, 5.2, amp0=0.55, amp1=0.35)
# the heat: a hot core, cooling with age; the emission falls off from white-gold to dull orange embers
heat = smoothstep(ft, rawf, 0.12, 0.7)
cool = math_node(ft, 'MULTIPLY_ADD', t_f, None, vb=-2200.0); cool.node.inputs[2].default_value = 3400.0
temp = math_node(ft, 'MULTIPLY_ADD', heat, cool, vb=0.0); temp.node.inputs[2].default_value = 700.0
bb = ft.nodes.new("ShaderNodeBlackbody"); ft.links.new(temp, bb.inputs["Temperature"])
life = math_node(ft, 'POWER', math_node(ft, 'SUBTRACT', None, t_f, va=1.0), None, vb=1.6)
estr = math_node(ft, 'MULTIPLY', math_node(ft, 'MULTIPLY', heat, life), None, vb=2.5)
pvf = ft.nodes.new("ShaderNodeVolumePrincipled")
pvf.inputs["Color"].default_value = (0.05, 0.04, 0.035, 1)
ft.links.new(math_node(ft, 'MULTIPLY', smoothstep(ft, rawf, 0.0, 0.25), None, vb=6.0), pvf.inputs["Density"])
ft.links.new(bb.outputs[0], pvf.inputs["Emission Color"]); ft.links.new(estr, pvf.inputs["Emission Strength"])
outf = ft.nodes.new("ShaderNodeOutputMaterial"); ft.links.new(pvf.outputs[0], outf.inputs["Volume"])

# ---------------------------------------------------------------- the suns
def sun(name, direction, color):
    ld = bpy.data.lights.new(name, 'SUN'); ld.energy = 3.0; ld.color = color; ld.angle = math.radians(4)
    o = bpy.data.objects.new(name, ld); sc.collection.objects.link(o)
    # a sun shines along its own -Z: point -Z along 'direction' (the way the light travels)
    import mathutils
    o.rotation_euler = mathutils.Vector(direction).to_track_quat('-Z', 'Y').to_euler()
    return o
suns_pos = [sun("R+X", (-1, 0, 0), (1, 0, 0)), sun("G+Z", (0, 0, -1), (0, 1, 0)), sun("B front", (0, 1, 0), (0, 0, 1))]
suns_neg = [sun("R-X", (1, 0, 0), (1, 0, 0)), sun("G-Z", (0, 0, 1), (0, 1, 0)), sun("B back", (0, -1, 0), (0, 0, 1))]

def show(group, on):
    for o in group: o.hide_render = not on

def render(path):
    sc.render.filepath = path; bpy.ops.render.render(write_still=True)

dom.data.materials.clear(); dom.data.materials.append(sm)
sc.render.resolution_x = sc.render.resolution_y = SMOKE_TILE
tnode = nt.nodes["t"]
for i in range(FRAMES):
    tnode.outputs[0].default_value = i / (FRAMES - 1)
    show(suns_pos, True); show(suns_neg, False); render(os.path.join(OUT, f"lit_pos_{i:03d}.png"))
    show(suns_pos, False); show(suns_neg, True); render(os.path.join(OUT, f"lit_neg_{i:03d}.png"))
    print("smoke frame", i, flush=True)

show(suns_pos, False); show(suns_neg, False)
dom.data.materials.clear(); dom.data.materials.append(fm)
sc.render.resolution_x = sc.render.resolution_y = FIRE_TILE
tf = ft.nodes["t"]
for i in range(FRAMES):
    tf.outputs[0].default_value = i / (FRAMES - 1)
    render(os.path.join(OUT, f"fire_{i:03d}.png"))
    print("fire frame", i, flush=True)
print("done", OUT)
