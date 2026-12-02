# The owner's Urban_Ruins_v3.blend -> the big apartment block only (collections BUILDING_00..03), for the game.
# Leaves out the ground, debris, street details, the burnt car, lights/cameras and the distant blocks.
# The thousands of small parts are joined into one mesh (one draw per material), the block is stood on z = 0
# with its street face (-y in the .blend) kept as the front, centred on x, and exported with its textures.
#   blender -b <Urban_Ruins_v3.blend> -P Tools/blender/export_urban_ruin.py -- <out.glb> <preview.png>
import bpy, sys, math
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
OUT, PNG = a[0], a[1]
keep = {c.name for c in bpy.data.collections if c.name.startswith("BUILDING_")}
objs = [o for o in bpy.data.objects if o.type == "MESH" and any(c.name in keep for c in o.users_collection)]
for o in list(bpy.data.objects):
    if o not in objs: bpy.data.objects.remove(o, do_unlink=True)
print(f"[ruin] keeping {len(objs)} parts from {sorted(keep)}")
bpy.ops.object.select_all(action="DESELECT")
for o in objs:
    o.hide_set(False); o.hide_viewport = False; o.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.object.make_single_user(object=True, obdata=True)
bpy.ops.object.convert(target="MESH")                       # apply modifiers (bevels, arrays) as they look
# one UV map on every part, under one name: parts named theirs differently, and joining then made two UV sets
# where half the walls had empty coordinates in the first - they rendered as one flat colour in the game
names = {}
for o in objs:
    me = o.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    keep_uv = me.uv_layers.active_render if hasattr(me.uv_layers, "active_render") and me.uv_layers.active_render else me.uv_layers.active
    for l in [l for l in me.uv_layers if l != keep_uv]: me.uv_layers.remove(l)
    names[keep_uv.name] = names.get(keep_uv.name, 0) + 1
    keep_uv.name = "UVMap"
print(f"[ruin] uv maps before: {names}")
bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
vs = [v.co for v in ob.data.vertices]
mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs))); mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
ob.data.transform(__import__("mathutils").Matrix.Translation(Vector((-(mn.x + mx.x) / 2, -mn.y, -mn.z))))   # front face at y = 0, building behind it at +y
ob.data.update(); ob.name = "urban_ruin"; ob.data.name = "urban_ruin"
size = mx - mn
tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
print(f"[ruin] joined: {tris} triangles, {len(ob.data.materials)} materials {[m.name for m in ob.data.materials if m]}, size x {size.x:.1f} (length) y {size.y:.1f} (depth) z {size.z:.1f} (height)")
bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_yup=True, export_image_format="JPEG", export_jpeg_quality=90)
print("[ruin] ->", OUT)

s = bpy.context.scene; s.render.engine = "BLENDER_WORKBENCH"
s.display.shading.light = "STUDIO"; s.display.shading.color_type = "TEXTURE"; s.display.shading.show_shadows = True; s.display.shading.show_cavity = True
cam = bpy.data.cameras.new("c"); co = bpy.data.objects.new("c", cam); s.collection.objects.link(co); s.camera = co
co.location = Vector((0, -55, 10)); co.rotation_euler = (math.radians(85), 0, 0); cam.lens = 35
s.render.resolution_x, s.render.resolution_y = 1600, 800; s.render.filepath = PNG
bpy.ops.render.render(write_still=True)
