# The hero's head under a cinematic light (owner, Dec 2026): a LOOK-DEV scene, not a change to the game's mesh.
#   blender -b --factory-startup -P Tools/blender/hero_face_lookdev.py -- <AlKarama_Hero.blend> <out dir> [head albedo png] [samples: 96]
# <AlKarama_Hero.blend> is what Tools/blender/hero_to_fbx.py writes (the game's own mesh, UVs, weights, textures).
# Nothing here goes back into the game: the head's faces are COPIED into a new object, the copy is what is subdivided,
# shaded and lit. His features are the scan's own - no point of the copy is moved (identity locked), the subdivision
# only rounds the silhouette; what the game shows comes from Tools/hero_head.py (texture, relief) as before.
#   Hero_Head_Sculpt   the copy, Multires 2 levels (ready for a hand sculpt; baked back by hand, never by this script)
#   skin               base colour from the head's texture; subsurface (thin, red-weighted); roughness zoned by the
#                      texture's own relief plus fine pores; pores as a bump under the head's normal map
#   hair               where the texture is hair-dark: no subsurface, rougher, no pores
#   light              key / fill / rim, AgX view transform
# Writes <out>/lookdev_front.png, lookdev_34.png, lookdev_side.png and <out>/hero_face_lookdev.blend.
import bpy, bmesh, sys, os, math
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = a[0], a[1]
ALBEDO = a[2] if len(a) > 2 and a[2] else None
SAMPLES = int(a[3]) if len(a) > 3 else 96
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=SRC)
sc = bpy.context.scene

body = max((o for o in bpy.data.objects if o.type == 'MESH'), key=lambda o: len(o.data.vertices))
# the head's material: the one whose picture is the head's own texture
def base_image(m):
    if not m or not m.node_tree: return None
    b = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if not b or not b.inputs["Base Color"].is_linked: return None
    n = b.inputs["Base Color"].links[0].from_node
    return n.image if n.type == 'TEX_IMAGE' else None
head_slot = next((i for i, m in enumerate(body.data.materials) if base_image(m) and ("head" in base_image(m).name.lower() or m.name == "PlayerBody")), None)        # (the export names the head's material PlayerBody)
if head_slot is None: raise SystemExit("[lookdev] no head material found: " + ", ".join(m.name for m in body.data.materials if m))
head_mat = body.data.materials[head_slot]
print(f"[lookdev] body {body.name}: {len(body.data.vertices)} points; head material '{head_mat.name}' (slot {head_slot}), picture {base_image(head_mat).name}")

# ---- the copy: the head's faces only (the game's object is left as it is, and hidden from the render) ----
bm = bmesh.new(); bm.from_mesh(body.data)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index != head_slot], context='FACES')
me = bpy.data.meshes.new("Hero_Head_Sculpt"); bm.to_mesh(me); bm.free()
head = bpy.data.objects.new("Hero_Head_Sculpt", me); sc.collection.objects.link(head); head.matrix_world = body.matrix_world.copy()
for p in me.polygons: p.use_smooth = True
# The game shades the scan with normals smoothed over its facets (the mesh itself is a decimated scan, 3 mm to an
# edge): the same here, on the copy's shading only - no point is moved.
import numpy as np
nv = len(me.vertices); nrm = np.zeros((nv, 3)); me.vertices.foreach_get("normal", nrm.ravel())
ed = np.zeros((len(me.edges), 2), dtype=np.int64); me.edges.foreach_get("vertices", ed.ravel())
for _ in range(6):
    acc = nrm.copy(); np.add.at(acc, ed[:, 0], nrm[ed[:, 1]]); np.add.at(acc, ed[:, 1], nrm[ed[:, 0]])
    nrm = acc / np.maximum(np.linalg.norm(acc, axis=1, keepdims=True), 1e-9)
me.normals_split_custom_set_from_vertices([tuple(n) for n in nrm])
zs = [(head.matrix_world @ v.co) for v in me.vertices]
top = max(p.z for p in zs); low = min(p.z for p in zs); mid = Vector((sum(p.x for p in zs) / len(zs), min(p.y for p in zs), 0))
print(f"[lookdev] head copy: {len(me.vertices)} points, {len(me.polygons)} faces, {low:.3f} to {top:.3f} m")
for o in bpy.data.objects:
    if o.type == 'MESH' and o != head: o.hide_render = True
bpy.context.view_layer.objects.active = head; head.select_set(True)
mr = head.modifiers.new("Sculpt_Multires", 'MULTIRES')
for _ in range(2): bpy.ops.object.multires_subdivide(modifier=mr.name, mode='CATMULL_CLARK')
mr.render_levels = 0; mr.levels = 0        # (the stills are of the game's own surface: the levels are there for a hand sculpt)

# ---- the skin ----
skin = head_mat.copy(); skin.name = "Hero_Skin_Lookdev"; me.materials.clear(); me.materials.append(skin)
nt = skin.node_tree; N = nt.nodes; L = nt.links
bsdf = next(n for n in N if n.type == 'BSDF_PRINCIPLED')
tex = bsdf.inputs["Base Color"].links[0].from_node
tex.image.alpha_mode = 'CHANNEL_PACKED'        # (its alpha is the game's smoothness, not coverage: read as coverage it greyed his whole face)
if ALBEDO and os.path.exists(ALBEDO): tex.image = bpy.data.images.load(ALBEDO); tex.image.alpha_mode = 'CHANNEL_PACKED'; print("[lookdev] head picture from", ALBEDO)
def node(kind, x, y, **kw):
    n = N.new(kind); n.location = (x, y)
    for k, v in kw.items(): setattr(n, k, v)
    return n
# hair or skin: the picture's own darkness (his hair is the only thing that dark on the head)
lum = node("ShaderNodeRGBToBW", -900, 500); L.new(tex.outputs["Color"], lum.inputs[0])
hairm = node("ShaderNodeMapRange", -700, 500); hairm.interpolation_type = 'SMOOTHSTEP'
hairm.inputs["From Min"].default_value = 0.09; hairm.inputs["From Max"].default_value = 0.035; L.new(lum.outputs[0], hairm.inputs["Value"])        # 1 on hair, 0 on skin
skinm = node("ShaderNodeMath", -500, 500, operation='SUBTRACT'); skinm.inputs[0].default_value = 1.0; L.new(hairm.outputs[0], skinm.inputs[1])
# pores: cells a third of a millimetre across, in the head's own space (no stretch at a UV seam)
co = node("ShaderNodeTexCoord", -1500, -500)
vor = node("ShaderNodeTexVoronoi", -1250, -500); vor.feature = 'DISTANCE_TO_EDGE'; vor.inputs["Scale"].default_value = 2600.0; L.new(co.outputs["Object"], vor.inputs["Vector"])
pore = node("ShaderNodeMapRange", -1050, -500); pore.inputs["From Min"].default_value = 0.0; pore.inputs["From Max"].default_value = 0.18; L.new(vor.outputs["Distance"], pore.inputs["Value"])
# ... and the larger unevenness of living skin (a few millimetres)
noi = node("ShaderNodeTexNoise", -1250, -750); noi.inputs["Scale"].default_value = 260.0; noi.inputs["Detail"].default_value = 6.0; L.new(co.outputs["Object"], noi.inputs["Vector"])
mixh = node("ShaderNodeMath", -850, -600, operation='ADD'); L.new(pore.outputs[0], mixh.inputs[0])
half = node("ShaderNodeMath", -1050, -750, operation='MULTIPLY'); half.inputs[1].default_value = 0.6; L.new(noi.outputs[0], half.inputs[0]); L.new(half.outputs[0], mixh.inputs[1])
bump = node("ShaderNodeBump", -450, -350); bump.inputs["Distance"].default_value = 0.00012
st = node("ShaderNodeMath", -650, -450, operation='MULTIPLY'); st.inputs[1].default_value = 0.55; L.new(skinm.outputs[0], st.inputs[0]); L.new(st.outputs[0], bump.inputs["Strength"])
L.new(mixh.outputs[0], bump.inputs["Height"])
nimg_path = os.path.join(os.path.dirname(bpy.path.abspath(tex.image.filepath)), tex.image.name.replace('BaseColor', 'Normal'))
if not bsdf.inputs["Normal"].is_linked and os.path.exists(nimg_path):
    ni = node("ShaderNodeTexImage", -900, -200); ni.image = bpy.data.images.load(nimg_path); ni.image.colorspace_settings.name = 'Non-Color'
    nm = node("ShaderNodeNormalMap", -650, -200); L.new(ni.outputs["Color"], nm.inputs["Color"]); L.new(nm.outputs["Normal"], bsdf.inputs["Normal"]); print('[lookdev] head relief from', nimg_path)
if bsdf.inputs["Normal"].is_linked:        # the head's own relief (Tools/hero_head.py) first, the pores on top of it
    L.new(bsdf.inputs["Normal"].links[0].from_socket, bump.inputs["Normal"])
L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
# roughness: skin 0.38-0.52 (oilier where the pores are open: forehead, nose), hair 0.62
for l in list(bsdf.inputs["Roughness"].links): L.remove(l)
rs = node("ShaderNodeMapRange", -650, 150); rs.inputs["To Min"].default_value = 0.38; rs.inputs["To Max"].default_value = 0.52; L.new(noi.outputs[0], rs.inputs["Value"])
rmix = node("ShaderNodeMix", -450, 150); rmix.data_type = 'FLOAT'; L.new(hairm.outputs[0], rmix.inputs[0]); L.new(rs.outputs[0], rmix.inputs[2]); rmix.inputs[3].default_value = 0.62
L.new(rmix.outputs[0], bsdf.inputs["Roughness"])
# subsurface: thin, red goes furthest; none in the hair
def put(name, v):
    if name in bsdf.inputs:
        try: bsdf.inputs[name].default_value = v; return True
        except Exception: return False
    return False
ss = node("ShaderNodeMath", -450, 350, operation='MULTIPLY'); ss.inputs[1].default_value = 0.06; L.new(skinm.outputs[0], ss.inputs[0])
if "Subsurface Weight" in bsdf.inputs: L.new(ss.outputs[0], bsdf.inputs["Subsurface Weight"])
put("Subsurface Radius", (1.0, 0.35, 0.18)); put("Subsurface Scale", 0.003); put("Specular IOR Level", 0.42); put("Coat Weight", 0.0); put("Sheen Weight", 0.0); put("Metallic", 0.0)
try: bsdf.subsurface_method = 'RANDOM_WALK_SKIN'
except Exception: pass

# ---- light and view ----
sc.render.engine = 'CYCLES'; sc.cycles.samples = SAMPLES; sc.cycles.use_denoising = True
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for kind in ('OPTIX', 'CUDA', 'HIP', 'ONEAPI'):
        try:
            prefs.compute_device_type = kind; prefs.get_devices()
            if any(d.type == kind for d in prefs.devices):
                for d in prefs.devices: d.use = d.type == kind
                sc.cycles.device = 'GPU'; print("[lookdev] rendering on", kind); break
        except Exception: continue
except Exception as ex: print("[lookdev] CPU render:", ex)
sc.view_settings.view_transform = 'AgX'
for look in ('AgX - Medium High Contrast', 'Medium High Contrast'):
    try: sc.view_settings.look = look; break
    except Exception: pass
sc.view_settings.exposure = 0.0
w = sc.world or bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes.get("Background")
if bg: bg.inputs[0].default_value = (0.012, 0.014, 0.018, 1); bg.inputs[1].default_value = 1.0
for o in [o for o in bpy.data.objects if o.type in ('LIGHT', 'CAMERA')]: bpy.data.objects.remove(o, do_unlink=True)
eye = Vector((mid.x, 0, top - 0.115))          # about the level of his eyes
def lamp(name, loc, power, size, colour):
    d = bpy.data.lights.new(name, 'AREA'); d.energy = power; d.size = size; d.color = colour
    o = bpy.data.objects.new(name, d); sc.collection.objects.link(o); o.location = loc
    o.rotation_euler = (eye - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); return o
lamp("Key", (eye.x + 0.75, -1.05, eye.z + 0.45), 70, 0.55, (1.0, 0.95, 0.88))
lamp("Fill", (eye.x - 1.0, -0.8, eye.z + 0.05), 14, 1.1, (0.82, 0.90, 1.0))
lamp("Rim", (eye.x - 0.5, 1.0, eye.z + 0.5), 60, 0.4, (1.0, 0.97, 0.92))
cd = bpy.data.cameras.new("Lookdev"); cd.lens = 85; cd.dof.use_dof = False
cam = bpy.data.objects.new("Lookdev", cd); sc.collection.objects.link(cam); sc.camera = cam
sc.render.resolution_x = 900; sc.render.resolution_y = 1100; sc.render.resolution_percentage = 100; sc.render.film_transparent = False
aim = eye + Vector((0, 0, -0.035))
# (he stands turned a little in the export: these are full face, three-quarter and profile)
for name, yaw in (("front", 20.0), ("34", -20.0), ("side", 100.0)):
    r = math.radians(yaw); cam.location = aim + Vector((math.sin(r) * 1.05, -math.cos(r) * 1.05, 0.02))
    cam.rotation_euler = (aim - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, f"lookdev_{name}.png")
    bpy.ops.render.render(write_still=True); print("[lookdev] wrote", sc.render.filepath)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "hero_face_lookdev.blend"))
print(f"[lookdev] saved {os.path.join(OUT, 'hero_face_lookdev.blend')}: the copy has {len(head.data.vertices)} base points, Multires {mr.total_levels} levels; the game's mesh '{body.name}' was not changed")
