# Step 1 of the hero rebuild: a metric Blender scene, the 3-view reference sheets lined up on it, and a base proxy.
#   blender --factory-startup -b -P hero_refs_blockout.py -- <refs dir> <out.blend> [arm angle, deg from the body: 35]
# <refs dir> holds refs.json and <sheet>_<front|side|back>.png, cut and measured by Tools/hero_refs_measure.py
# (the backdrop taken off each panel: top of the head, soles, the head's and the feet's middle).
#
# The man: 1.84 m, about 85 kg. Z up, he faces -Y (Blender's Front view looks at his face), his left is +X.
#   Refs_<sheet>      three image empties per sheet, each scaled so ITS OWN head-to-sole height is 1.84 m (the panels of
#                     one sheet differ by up to 6 px), soles on Z = 0, the body's middle on the axis. Seen only in
#                     orthographic views; one sheet shown at a time.
#   Guides            level lines: ground, knee, crotch, hip joint, shoulder (acromion), chin, top of the head.
#   Blockout          one proxy mesh per body part, arms 'angle' degrees out from the body (A-pose), and an empty at each joint.
# Renders blockout_<front|side|back>.png beside the .blend (orthographic, 500 px per metre) for the overlay check.
import bpy, bmesh, sys, json, math, os
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
refs_dir, out_blend = argv[0], argv[1]
ARM = float(argv[2]) if len(argv) > 2 else 35.0
H = 1.84
DENSITY = 1010.0          # kg per cubic metre, a lean man

bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete()
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'; scene.unit_settings.scale_length = 1.0; scene.unit_settings.length_unit = 'METERS'

def collection(name, parent=None):
    c = bpy.data.collections.new(name); (parent or scene.collection).children.link(c); return c

# ---------------------------------------------------------------- the reference sheets
refs = json.load(open(os.path.join(refs_dir, "refs.json")))
refs_root = collection("References")
PLACE = {   # where the picture stands and how it is turned: behind the man in the view that looks at it
    "front": (Vector((0, 0.9, 0)), (math.radians(90), 0, 0)),
    "back": (Vector((0, -0.9, 0)), (math.radians(90), 0, math.radians(180))),
    "side": (Vector((-0.9, 0, 0)), (math.radians(90), 0, math.radians(90))),
}
first = True
for sheet, data in refs.items():
    col = collection("Refs_" + sheet, refs_root); W, Himg = data["size"]
    for view, p in data["panels"].items():
        img = bpy.data.images.load(os.path.join(refs_dir, f"{sheet}_{view}.png"))
        e = bpy.data.objects.new(f"Ref_{sheet}_{view}", None); col.objects.link(e)
        e.empty_display_type = 'IMAGE'; e.data = img
        pw = p["x1"] - p["x0"]; metres_per_px = H / p["height_px"]
        # an image empty's size is its longer side
        e.empty_display_size = max(pw, Himg) * metres_per_px
        mid = (p["head_cx"] + p["feet_cx"]) * 0.5 - p["x0"]
        e.empty_image_offset = (-mid / pw, -(Himg - p["bottom"]) / Himg)          # its origin: the soles, on the body's middle
        loc, rot = PLACE[view]; e.location = loc; e.rotation_euler = rot
        e.empty_image_depth = 'BACK'; e.empty_image_side = 'FRONT'
        e.show_empty_image_perspective = False; e.show_empty_image_orthographic = True
        e.use_empty_image_alpha = True; e.color[3] = 0.75
        e.hide_select = True
        e["px_per_m"] = p["height_px"] / H
    if not first: col.hide_viewport = True; col.hide_render = True
    first = False

# ---------------------------------------------------------------- level lines
LEVELS = [("ground", 0.0), ("knee", 0.515), ("crotch", 0.86), ("hip_joint", 0.955), ("shoulder", 1.50), ("chin", 1.605), ("head_top", H)]
guides = collection("Guides")
for name, z in LEVELS:
    me = bpy.data.meshes.new("Guide_" + name)
    me.from_pydata([(-1.0, 0, z), (1.0, 0, z), (0, -1.0, z), (0, 1.0, z)], [(0, 1), (2, 3)], [])
    o = bpy.data.objects.new(f"Guide_{z:.3f}_{name}", me); guides.objects.link(o); o.hide_select = True; o.show_in_front = True

# ---------------------------------------------------------------- the base proxy
block = collection("Blockout"); joints = collection("Joints", block)
parts = []

def add(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); vol = bm.calc_volume(); bm.free()
    o = bpy.data.objects.new(name, me); block.objects.link(o); parts.append((o, vol)); return o

def ellipsoid(name, centre, radii):
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=1.0)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(centre) @ Matrix.Diagonal((*radii, 1.0)), verts=bm.verts)
    return add(name, bm)

def limb(name, a, b, ra, rb, flat=1.0):
    """A tapered tube from a (radius ra) to b (radius rb); 'flat' squeezes it front to back."""
    a, b = Vector(a), Vector(b); d = b - a
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=ra, radius2=rb, depth=d.length)
    rot = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=Matrix.Translation((a + b) * 0.5) @ rot @ Matrix.Diagonal((1.0, flat, 1.0, 1.0)), verts=bm.verts)
    return add(name, bm)

def box(name, centre, size, rot=None):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    m = Matrix.Translation(centre) @ (rot.to_4x4() if rot else Matrix.Identity(4)) @ Matrix.Diagonal((*size, 1.0))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts); return add(name, bm)

def joint(name, at):
    e = bpy.data.objects.new("Joint_" + name, None); joints.objects.link(e); e.empty_display_type = 'PLAIN_AXES'; e.empty_display_size = 0.05; e.location = at

def build(g):
    """The proxy with girth factor g on the trunk and limbs (the height, the joints and the lengths do not change)."""
    for o, _ in parts: bpy.data.objects.remove(o, do_unlink=True)
    parts.clear()
    for o in list(joints.objects): bpy.data.objects.remove(o, do_unlink=True)
    ellipsoid("Head", (0, -0.01, 1.725), (0.078, 0.098, 0.115))
    limb("Neck", (0, 0.005, 1.50), (0, -0.005, 1.63), 0.060 * g, 0.056 * g)
    ellipsoid("Chest", (0, 0, 1.33), (0.185 * g, 0.122 * g, 0.185))
    ellipsoid("Abdomen", (0, -0.005, 1.13), (0.158 * g, 0.108 * g, 0.14))
    ellipsoid("Pelvis", (0, 0.005, 0.975), (0.178 * g, 0.118 * g, 0.125))
    a = math.radians(ARM)
    for s, side in ((1, "L"), (-1, "R")):
        d = Vector((s * math.sin(a), 0, -math.cos(a)))
        sh = Vector((s * 0.200, 0, 1.49)); el = sh + d * 0.315; wr = el + d * 0.275; tip = wr + d * 0.19
        ellipsoid("Shoulder_" + side, sh, (0.062 * g, 0.062 * g, 0.062 * g))
        limb("UpperArm_" + side, sh, el, 0.052 * g, 0.044 * g)
        limb("Forearm_" + side, el, wr, 0.045 * g, 0.031 * g, 0.9)
        box("Hand_" + side, (wr + tip) * 0.5, (0.085, 0.032, 0.19), Vector((0, 0, -1)).rotation_difference(d).to_matrix())
        hip = Vector((s * 0.095, 0, 0.955)); knee = Vector((s * 0.128, -0.005, 0.515)); ankle = Vector((s * 0.160, 0.015, 0.085))      # (the sheets' stance: heels about 32 cm apart)
        limb("Thigh_" + side, hip, knee, 0.094 * g, 0.064 * g)
        limb("Shin_" + side, knee, ankle, 0.062 * g, 0.043 * g)
        box("Foot_" + side, (s * 0.165, -0.065, 0.04), (0.10, 0.27, 0.08))
        for n, at in (("Shoulder", sh), ("Elbow", el), ("Wrist", wr), ("Hip", hip), ("Knee", knee), ("Ankle", ankle)): joint(f"{n}_{side}", at)
    return sum(v for _, v in parts)

g = 1.0
for _ in range(4):
    vol = build(g); mass = vol * DENSITY
    if abs(mass - 85.0) < 0.5: break
    g *= math.sqrt(85.0 / mass) ** 0.9
print(f"[blockout] girth factor {g:.3f}, volume {vol * 1000:.1f} litres, about {mass:.1f} kg at {DENSITY:.0f} kg/m3 (the parts overlap a little: an upper bound)")
zs = [(o.matrix_world @ v.co).z for o, _ in parts for v in o.data.vertices]
xs = [(o.matrix_world @ v.co).x for o, _ in parts for v in o.data.vertices]
print(f"[blockout] height {max(zs) - min(zs):.4f} m (soles {min(zs):.4f}, top {max(zs):.4f}), span {max(xs) - min(xs):.3f} m, arms {ARM:.0f} deg from the body")
print(f"[scene] units {scene.unit_settings.system} scale {scene.unit_settings.scale_length}, {len(refs)} sheets, {len(LEVELS)} level lines")

mat = bpy.data.materials.new("Blockout_grey"); mat.diffuse_color = (0.62, 0.64, 0.68, 1.0)
for o, _ in parts: o.data.materials.append(mat)

# ---------------------------------------------------------------- the check renders: orthographic, 500 px per metre
out_dir = os.path.dirname(out_blend); cams = collection("Check_cameras")
VIEWS = {"front": ((0, -6, 1.0), (math.radians(90), 0, 0)), "back": ((0, 6, 1.0), (math.radians(90), 0, math.radians(180))), "side": ((6, 0, 1.0), (math.radians(90), 0, math.radians(90)))}
scene.render.engine = 'BLENDER_WORKBENCH'; scene.render.film_transparent = True
scene.render.resolution_x = 1100; scene.render.resolution_y = 1100; scene.render.resolution_percentage = 100
scene.display.shading.light = 'STUDIO'; scene.display.shading.color_type = 'MATERIAL'
for view, (loc, rot) in VIEWS.items():
    cd = bpy.data.cameras.new("Check_" + view); cd.type = 'ORTHO'; cd.ortho_scale = 2.2
    c = bpy.data.objects.new("Check_" + view, cd); cams.objects.link(c); c.location = loc; c.rotation_euler = rot
    scene.camera = c; scene.render.filepath = os.path.join(out_dir, f"blockout_{view}.png")
    try: bpy.ops.render.render(write_still=True)
    except Exception as ex: print(f"[render] {view} failed: {ex}")
scene.camera = bpy.data.objects["Check_front"]
bpy.ops.wm.save_as_mainfile(filepath=out_blend)
print("[saved]", out_blend)
