# The raw NATO models' left-side pictures in the frame build_nato_rifles.py reads its cut pixels off (13 Dec 2026):
# 1600 wide, 1.06 x the length across, the box's centre in the middle, the camera on -Y looking +Y, +Z up.
#   blender -b --factory-startup -P Tools/blender/nato_side_pictures.py -- <file.glb> <out.png> [rx ry rz degrees]
import bpy, sys, math
from mathutils import Vector, Euler
a = sys.argv[sys.argv.index("--") + 1:]; src, out = a[0], a[1]; rot = [float(x) for x in a[2:5]] if len(a) >= 5 else [0, 0, 0]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=src)
obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
for o in obs:
    o.matrix_world = Euler([math.radians(r) for r in rot]).to_matrix().to_4x4() @ o.matrix_world
vs = [o.matrix_world @ v.co for o in obs for v in o.data.vertices]
mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs))); mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
ctr = (mn + mx) * 0.5; size = mx - mn; L = size.x * 1.06; H = int(1600 * max(size.z, 0.2) / size.x * 1.15) // 2 * 2
sc = bpy.context.scene; cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam)
cam.data.type = 'ORTHO'; cam.data.ortho_scale = L; cam.data.sensor_fit = 'HORIZONTAL'
cam.location = ctr + Vector((0, -5, 0)); cam.rotation_euler = (math.radians(90), 0, 0)
sc.camera = cam; sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'TEXTURE'
sc.render.resolution_x, sc.render.resolution_y = 1600, H; sc.render.filepath = out; bpy.ops.render.render(write_still=True)
print("SIDE", out, "size", tuple(round(s, 4) for s in size), "H", H, flush=True)
