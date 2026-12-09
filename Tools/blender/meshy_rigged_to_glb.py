# The newest hero from Meshy as a plain textured sculpt (owner, 9 Dec 2026: "delete the old hero and put the newest one
# in his place" - his Meshy body remeshed to 100k triangles and rigged in Meshy, downloaded as an FBX with a move on it).
# The body is taken out at its bind pose (the T-pose Meshy rigged it in), the skeleton and the move dropped, and his
# colour and fold maps put back on (Meshy's sheets, saved once beside the clips), so it goes into the same road as the
# first Meshy body: enemy_body.py stands it in the soldier's bind pose, hero_outfits.py bakes his outfits, and
# Editor/HeroMeshy.cs skins it to the soldier's skeleton.
#   blender -b --factory-startup -P Tools/blender/meshy_rigged_to_glb.py -- <rigged.fbx> <texture prefix> <out.glb>
#   (texture prefix: <prefix>.png colour, <prefix>_normal.png folds)
import bpy, sys, os

a = sys.argv[sys.argv.index("--") + 1:]
SRC, TEX, OUT = a[0], a[1], a[2]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC, use_anim=False)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
arms = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
print(f"[rigged] {len(meshes)} meshes, {len(arms)} skeletons")
for ob in meshes:
    for m in list(ob.modifiers):
        if m.type == 'ARMATURE': ob.modifiers.remove(m)          # the bind shape, as Meshy rigged it
    ob.vertex_groups.clear()
    mw = ob.matrix_world.copy(); ob.parent = None; ob.matrix_world = mw
for o in arms: bpy.data.objects.remove(o, do_unlink=True)
for o in list(bpy.context.scene.objects):
    if o.type not in ('MESH',): bpy.data.objects.remove(o, do_unlink=True)
for o in bpy.context.scene.objects: o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1: bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
import numpy as np
v = np.array([p.co[:] for p in ob.data.vertices])
print(f"[rigged] {len(ob.data.vertices)} vertices, {len(ob.data.polygons)} faces, bounds {v.min(0).round(3)} .. {v.max(0).round(3)}")

mat = bpy.data.materials.new("HeroMeshy"); mat.use_nodes = True
nt = mat.node_tree; bsdf = nt.nodes["Principled BSDF"]
col = nt.nodes.new('ShaderNodeTexImage'); col.image = bpy.data.images.load(TEX + ".png")
nt.links.new(col.outputs[0], bsdf.inputs["Base Color"])
nrm = nt.nodes.new('ShaderNodeTexImage'); nrm.image = bpy.data.images.load(TEX + "_normal.png"); nrm.image.colorspace_settings.name = 'Non-Color'
nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(nrm.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], bsdf.inputs["Normal"])
bsdf.inputs["Metallic"].default_value = 0.0; bsdf.inputs["Roughness"].default_value = 0.8
ob.data.materials.clear(); ob.data.materials.append(mat)
print(f"[rigged] colour {col.image.size[:]} folds {nrm.image.size[:]}")
ob.select_set(True)
bpy.ops.export_scene.gltf(filepath=OUT, use_selection=True, export_format='GLB', export_image_format='JPEG', export_jpeg_quality=92)
print("[rigged] exported", OUT, os.path.getsize(OUT) // 1024, "KB")
