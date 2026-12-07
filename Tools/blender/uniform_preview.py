# A quick look at a uniform's two sheets on the soldier, without building the game:
#   blender -b --factory-startup -P Tools/blender/uniform_preview.py -- <Soldier.fbx> <sheet 1001> <sheet 1002> <out stem>
# Writes <stem>_front.png, _back.png, _side.png (whole man) and _legs.png (knees and boots, three-quarter).
import bpy, sys, math
a = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=a[0])
o = [x for x in bpy.data.objects if x.type == "MESH" and x.name.startswith("Ch15")][0]
for i, path in enumerate(a[1:3]):
    m = bpy.data.materials.new(f"sheet{i}"); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(path); nt.links.new(t.outputs["Color"], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = 0.8
    o.material_slots[i].material = m
for ob in bpy.data.objects:
    if ob.type == "MESH" and ob != o: ob.hide_render = True
sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in type(sc.render).bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
sc.render.resolution_x = 700; sc.render.resolution_y = 1000; sc.render.film_transparent = False
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.20, 0.20, 0.21, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 1.2
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(sun); sun.data.energy = 3.0; sun.rotation_euler = (math.radians(55), 0, math.radians(-30))
cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
def shot(name, loc, at, lens=70, ortho=None):
    from mathutils import Vector
    cam.location = loc; d = Vector(at) - Vector(loc); cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); cd.lens = lens
    sun.rotation_euler = (math.radians(55), 0, math.atan2(-d.x, d.y) + math.radians(-30) if False else sun.rotation_euler[2])
    sc.render.filepath = a[3] + "_" + name + ".png"; bpy.ops.render.render(write_still=True)
sun.rotation_euler = (math.radians(55), 0, math.radians(-30)); shot("front", (0, -6.5, 1.0), (0, 0, 0.92))
sun.rotation_euler = (math.radians(55), 0, math.radians(150)); shot("back", (0, 6.5, 1.0), (0, 0, 0.92))
sun.rotation_euler = (math.radians(55), 0, math.radians(60)); shot("side", (6.5, 0, 1.0), (0, 0, 0.92))
sun.rotation_euler = (math.radians(50), 0, math.radians(-10)); shot("legs", (1.6, -2.6, 0.75), (0, 0, 0.36), 60)
shot("legs_back", (1.2, 2.8, 0.75), (0, 0, 0.36), 60)
