# An enemy character from Meshy / Tripo (owner, Dec 2026: "one character for the enemies - if it works we make five and
# every enemy wears one of them"). A textured T-pose sculpt, no skeleton, ~1.5 M triangles, is made into a game body
# that stands exactly as the soldier's skeleton does in its bind pose, so Editor/EnemyBodies.cs can skin it to that
# skeleton and every enemy clip, gun hold and death plays on it unchanged:
#   blender -b --factory-startup -P Tools/blender/enemy_body.py -- <sculpt.glb> <out.glb> <preview prefix> [tris=30000]
# 1. stood like the soldier (Blender: z up, he faces -y, his left hand at +x): 1.80 m soles to the top of the head,
#    centred on his chest, the arms swung about the shoulders on to the soldier's arm line
# 2. cut to the triangle budget (its own UVs and textures kept), textures down to 2048
# 3. front / side previews and the export
import bpy, sys, os, math, numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, PREV = a[0], a[1], a[2]; BUDGET = int(a[3]) if len(a) > 3 else 30000
HEIGHT = 1.80
TEXMAX = int(os.environ.get("BODY_TEX", "2048"))      # the hero: BODY_TEX=4096 (his Meshy sheet is 8192; 2048 took his face's detail)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
for o in bpy.context.scene.objects: o.select_set(o in meshes)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1: bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active
bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = ob.data; n = len(me.vertices)
v = np.empty(n * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3).astype(np.float64)
print(f"[enemy] sculpt: {n} vertices, {len(me.polygons)} faces, bounds {v.min(0).round(3)} .. {v.max(0).round(3)}")

# ---- 1. stand him like the soldier
v[:, 2] -= v[:, 2].min()
s = HEIGHT / v[:, 2].max(); v *= s
torso = v[(v[:, 2] > 1.05) & (v[:, 2] < 1.25) & (np.abs(v[:, 0]) < 0.3)]
v[:, 0] -= (np.percentile(torso[:, 0], 2) + np.percentile(torso[:, 0], 98)) / 2
v[:, 1] -= (np.percentile(torso[:, 1], 2) + np.percentile(torso[:, 1], 98)) / 2
# an A-pose (owner's older models, Nov 2026: arms some 40 deg down from the shoulders, not straight out) is first
# raised to a T: each arm turned up about the shoulder, all of it whose direction from the shoulder is the arm's own,
# fading out towards straight down (the side of the chest and the hips do not move); the armpit takes the blend
def lift_apose(side):
    out = v[(side * v[:, 0] > 0.45)]
    if len(out) < 50 or out[:, 2].mean() > 1.15: return
    top = v[:, 2].max(); pz = 0.762 * top; px = side * 0.18
    pts = v[(side * v[:, 0] > 0.30) & (v[:, 2] > 0.70) & (v[:, 2] < pz)]
    k = np.polyfit(side * pts[:, 0], pts[:, 2], 1)[0]
    theta = math.atan(-k); want = math.atan((1.427 - 1.387) / (0.690 - 0.194))
    p = v - np.array([px, 0, pz]); h = side * p[:, 0]; dn = -p[:, 2]
    phi = np.arctan2(dn, h); r = np.hypot(h, dn)
    w = np.clip((theta + math.radians(22) - phi) / math.radians(18), 0, 1); w = w * w * (3 - 2 * w)
    w[(r < 0.06) | (h < -0.02)] = 0
    ang = (theta - want) * w                      # up, about the front-back line through the shoulder
    h2 = h * np.cos(ang) + dn * np.sin(ang); dn2 = -h * np.sin(ang) + dn * np.cos(ang)
    v[:, 0] = px + side * h2; v[:, 2] = pz - dn2
    print(f"[enemy] {'left' if side > 0 else 'right'} arm was {math.degrees(theta):.0f} deg down (an A-pose): raised {math.degrees(theta - want):.0f} deg about x {px:+.2f} z {pz:.2f}")
lift_apose(1); lift_apose(-1)

# sized by the shoulders, not the top of his head: a turban or a cap would otherwise make the man under it short,
# and the skeleton's joints would sit in the wrong places in him. His shoulder line goes to the soldier's 1.427 m.
def shoulder_line():
    arm = v[(np.abs(v[:, 0]) > 0.30) & (np.abs(v[:, 0]) < 0.45) & (v[:, 2] > 1.1)]
    return (np.percentile(arm[:, 2], 5) + np.percentile(arm[:, 2], 95)) / 2
k = 1.427 / shoulder_line(); v *= k; s *= k
torso = v[(v[:, 2] > 1.05) & (v[:, 2] < 1.25) & (np.abs(v[:, 0]) < 0.3)]
v[:, 0] -= (np.percentile(torso[:, 0], 2) + np.percentile(torso[:, 0], 98)) / 2
v[:, 1] -= (np.percentile(torso[:, 1], 2) + np.percentile(torso[:, 1], 98)) / 2
print(f"[enemy] scaled x{s:.3f} (by the shoulders): {v[:,2].max():.3f} m to the top; arm span {v[:,0].min():.3f} .. {v[:,0].max():.3f}")

def straighten(side):
    # the arm's centre line (upper arm to wrist) and the shoulder it swings about, on to the soldier's: shoulder at
    # x 0.194 z 1.427, wrist at x 0.690 z 1.387, y +0.035 (the soldier's bind pose, as player_body.py measured it)
    arm = v[(side * v[:, 0] > 0.34) & (side * v[:, 0] < 0.70) & (v[:, 2] > 1.2)]
    xs = np.arange(0.36, 0.68, 0.02); cy, cz, xk = [], [], []
    for x in xs:
        sl = arm[(side * arm[:, 0] >= x) & (side * arm[:, 0] < x + 0.02)]
        if len(sl) < 20: continue
        cy.append((sl[:, 1].min() + sl[:, 1].max()) / 2); cz.append((sl[:, 2].min() + sl[:, 2].max()) / 2); xk.append(x)
    xk = np.array(xk); fy = np.polyfit(xk, cy, 1); fz = np.polyfit(xk, cz, 1)
    yaw = math.atan(fy[0]); pitch = math.atan(fz[0]) - math.atan((1.387 - 1.427) / (0.690 - 0.194))
    piv = np.array([side * 0.19, np.polyval(fy, 0.19), np.polyval(fz, 0.19)])
    d = side * (v[:, 0] - piv[0])
    w = np.clip(d / 0.12, 0, 1); w = w * w * (3 - 2 * w); w[v[:, 2] < 1.15] = 0
    aa = -yaw * w * side; bb = -pitch * w * side
    p = v - piv
    x1 = p[:, 0] * np.cos(aa) - p[:, 1] * np.sin(aa); y1 = p[:, 0] * np.sin(aa) + p[:, 1] * np.cos(aa); z1 = p[:, 2]
    x2 = x1 * np.cos(bb) - z1 * np.sin(bb); z2 = x1 * np.sin(bb) + z1 * np.cos(bb)
    v[:, 0], v[:, 1], v[:, 2] = x2 + piv[0], y1 + piv[1], z2 + piv[2]
    # then the whole arm on to the soldier's arm bones (up / back), fading in over the shoulder like the swing
    sl = v[(side * v[:, 0] > 0.60) & (side * v[:, 0] < 0.68)]
    off = np.array([0.0, 0.035 - (sl[:, 1].min() + sl[:, 1].max()) / 2, 1.387 - (sl[:, 2].min() + sl[:, 2].max()) / 2])
    v[:] += w[:, None] * off[None, :]
    # and the shoulder itself to the soldier's height (the whole arm, fading in over the shoulder)
    dz = 1.427 - np.polyval(fz, 0.19) + (np.polyval(fz, 0.19) - piv[2])
    print(f"[enemy] {'left' if side > 0 else 'right'} arm swung {math.degrees(yaw):+.1f} deg (sweep), {math.degrees(pitch):+.1f} deg (lift) about {piv.round(3)}; shoulder line {piv[2]:.3f} (soldier 1.427)")
straighten(1); straighten(-1)
me.vertices.foreach_set("co", v.astype(np.float32).ravel()); me.update()
for side in (1, -1):
    arm = v[(side * v[:, 0] > 0.62) & (side * v[:, 0] < 0.70)]
    print(f"[enemy] {'left' if side > 0 else 'right'} wrist: y {arm[:,1].mean():+.3f} z {arm[:,2].mean():.3f} (soldier +0.035, 1.387)")

# ---- 2. the light copy: welded at its UV seams (UVs live on the corners and survive), then collapsed to the budget
import bmesh
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bm.to_mesh(me); bm.free()
tris0 = sum(len(p.vertices) - 2 for p in me.polygons)
m = ob.modifiers.new("dec", 'DECIMATE'); m.ratio = min(1.0, BUDGET / tris0); m.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=m.name)
print(f"[enemy] {tris0} -> {sum(len(p.vertices) - 2 for p in me.polygons)} triangles, {len(me.vertices)} vertices")
for img in bpy.data.images:
    if img.size[0] > TEXMAX: img.scale(TEXMAX, TEXMAX); print(f"[enemy] texture {img.name} -> {TEXMAX}")
ob.name = os.path.splitext(os.path.basename(OUT))[0]

# ---- 3. previews and the export
sc = bpy.context.scene
sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
sc.render.resolution_x, sc.render.resolution_y = 800, 900
world = bpy.data.worlds.new("w"); sc.world = world; world.use_nodes = True; world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); sc.collection.objects.link(sun); sun.data.energy = 3.0
sun.rotation_euler = (math.radians(50), 0, math.radians(30))
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.0
for name, (px, py, rz) in {"front": (0, -4, 0), "side": (-4, 0, -90)}.items():
    cam.location = (px, py, 0.95); cam.rotation_euler = (math.radians(90), 0, math.radians(rz))
    sc.render.filepath = f"{PREV}_{name}.png"; bpy.ops.render.render(write_still=True)
for o in sc.objects: o.select_set(o == ob)
bpy.ops.export_scene.gltf(filepath=OUT, use_selection=True, export_format='GLB', export_image_format='JPEG', export_jpeg_quality=90)
print("[enemy] exported", OUT, os.path.getsize(OUT) // 1024, "KB")
