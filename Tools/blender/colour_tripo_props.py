# The owner's Tripo street props come untextured (grey). This colours them by their shape with the same Prop_*
# materials as street_props.py, shrinks them and exports them for the game:
#   skip  : orange paint, rust patches and streaks low down and on the feet, dark inside floor
#   bin   : green body, yellow stripes down the four corners, dark wheels and chassis, and everything above the rim
#           is rubbish - bags in white, black and blue, loose rubbish between them
#   blender -b --factory-startup -P Tools/blender/colour_tripo_props.py -- <skip.glb> <bin.glb> <out.glb> <preview.png>
import bpy, bmesh, math, sys
from mathutils import Vector, noise

a = sys.argv[sys.argv.index("--") + 1:]
SKIP, BIN, OUT, PNG = a
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
COL = {"Green": (0.12, 0.3, 0.16), "Yellow": (0.85, 0.7, 0.1), "Orange": (0.9, 0.35, 0.08), "Rust": (0.35, 0.18, 0.1),
       "Rubber": (0.03, 0.03, 0.03), "SteelDark": (0.15, 0.15, 0.15), "BagBlack": (0.03, 0.03, 0.035), "BagWhite": (0.85, 0.85, 0.82),
       "BagBlue": (0.2, 0.35, 0.65), "Rubbish": (0.5, 0.45, 0.35), "Inside": (0.05, 0.05, 0.04)}
mats = {}
for n, c in COL.items():
    m = bpy.data.materials.new("Prop_" + n); m.diffuse_color = (*c, 1)
    try: m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*c, 1)
    except Exception: pass
    mats[n] = m

def load(path, name, length):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for o in new: o.select_set(True)
    bpy.context.view_layer.objects.active = new[0]
    if len(new) > 1: bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for o in [o for o in bpy.data.objects if o not in before and o != ob]: bpy.data.objects.remove(o, do_unlink=True)
    m = ob.modifiers.new("dec", "DECIMATE"); m.ratio = 14000 / max(1, len(ob.data.polygons)); m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=m.name)
    vs = [v.co for v in ob.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs))); mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    # long side along x, standing on z = 0, centred, real size
    s = length / (mx.x - mn.x)
    for v in ob.data.vertices: v.co = Vector(((v.co.x - (mn.x + mx.x) / 2) * s, (v.co.y - (mn.y + mx.y) / 2) * s, (v.co.z - mn.z) * s))
    ob.data.update(); ob.name = name; ob.data.name = name
    ob.data.materials.clear()
    for k in COL: ob.data.materials.append(mats[k])
    return ob

idx = {k: i for i, k in enumerate(COL)}

def colour(ob, rule):
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.faces.ensure_lookup_table()
    vs = [v.co for v in bm.verts]
    lo = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs))); hi = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    counts = {}
    for f in bm.faces:
        k = rule(f.calc_center_median(), f.normal, lo, hi)
        f.material_index = idx[k]; counts[k] = counts.get(k, 0) + 1
        f.smooth = k.startswith("Bag") or k == "Rubbish"
    # box-projected UVs in metres (for the weathering detail map)
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            p = l.vert.co; l[uv].uv = (p.y, p.z) if ax == 0 else (p.x, p.z) if ax == 1 else (p.x, p.y)
    bm.to_mesh(ob.data); bm.free(); ob.data.update()
    print(f"[tripo-props] {ob.name}: {len(ob.data.polygons)} faces, size {hi - lo}, colours {counts}")

def skip_rule(c, n, lo, hi):
    h = (c.z - lo.z) / (hi.z - lo.z)
    if h < 0.1: return "Rust" if noise.noise(c * 3.0) > 0.0 else "Orange"          # feet: worn
    inside = abs(c.x) < (hi.x - 0.12) and abs(c.y) < (hi.y - 0.12)
    if inside and n.z > 0.7 and h < 0.4: return "Inside"                                 # the floor inside
    rust = noise.noise(Vector((c.x * 2.2, c.y * 2.2, c.z * 0.6))) + (0.35 - h) * 0.9     # streaks run down, more low down
    return "Rust" if rust > 0.55 else "Orange"

rim = {}
def bin_rule(c, n, lo, hi):
    h = c.z - lo.z
    if h < rim["wheel"]: return "Rubber" if abs(n.y) > 0.6 or abs(n.x) > 0.6 else "SteelDark"
    if h < rim["chassis"]: return "SteelDark"
    if h > rim["top"]:                                                                    # above the rim: the rubbish
        if n.z < -0.2: return "Rubbish"
        k = noise.noise(c * 2.4 + Vector((3.1, 7.7, 1.3)))
        return "BagWhite" if k > 0.18 else "BagBlack" if k < -0.25 else "BagBlue" if k < -0.1 else "Rubbish" if k < 0.02 else "BagWhite"
    # the body: yellow stripes beside the four vertical corners
    ex, ey = hi.x - abs(c.x), hi.y - abs(c.y)
    if abs(n.y) > abs(n.x) and ex < 0.17: return "Yellow"                                 # long faces: a narrow band at each corner
    if abs(n.x) >= abs(n.y) and ey < 0.13: return "Yellow"                                 # short faces too
    if h < rim["chassis"] + 0.08 and noise.noise(c * 4) > 0.25: return "Rust"
    return "Green"

skip = load(SKIP, "tripo_skip_orange", 3.3)
colour(skip, skip_rule)
binob = load(BIN, "tripo_dumpster_green", 1.75)
vs = [v.co for v in binob.data.vertices]; H = max(v.z for v in vs)
# the rim: the highest point of the steep outer end walls (garbage sits inside, its faces are not vertical walls there)
endwall = [binob.matrix_world @ p.center for p in binob.data.polygons if abs(p.normal.x) > 0.85 and abs(p.center.x) > 0.8 * max(abs(v.x) for v in vs)]
rim["top"] = max((c.z for c in endwall), default=H * 0.75) - 0.02
rim["wheel"] = 0.2; rim["chassis"] = 0.3
print(f"[tripo-props] bin height {H:.2f} m, rim at {rim['top']:.2f} m")
colour(binob, bin_rule)

bpy.ops.object.select_all(action="DESELECT")
for o in (skip, binob): o.select_set(True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_yup=True)
print("[tripo-props] ->", OUT)

s = bpy.context.scene; s.render.engine = "BLENDER_WORKBENCH"
s.display.shading.light = "STUDIO"; s.display.shading.color_type = "MATERIAL"; s.display.shading.show_shadows = True; s.display.shading.show_cavity = True
skip.location = Vector((-2.2, 0, 0)); binob.location = Vector((2.0, 0, 0))
cam = bpy.data.cameras.new("c"); co = bpy.data.objects.new("c", cam); s.collection.objects.link(co); s.camera = co
co.location = Vector((0, -8.5, 3.4)); co.rotation_euler = (math.radians(72), 0, 0); cam.lens = 32
s.render.resolution_x, s.render.resolution_y = 1600, 800; s.render.filepath = PNG
bpy.ops.render.render(write_still=True)
