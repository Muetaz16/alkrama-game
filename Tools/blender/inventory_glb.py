# A quick look at each raw GLB before it is used: triangles, objects, materials and texture sizes, the bounding box (as
# imported, glTF +Y up) and a small render from the front three-quarter, so every asset is classified from what it is.
# Run:  blender -b -P Tools/blender/inventory_glb.py -- <src dir> <out dir> [names...]
import bpy, sys, os, json, math
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
src, out = argv[0], argv[1]; names = argv[2:]
os.makedirs(out, exist_ok=True)
files = sorted(f for f in os.listdir(src) if f.endswith('.glb') and (not names or f[:-4] in names))
report = {}
for f in files:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, f))
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    tris = 0; lo = Vector((1e9,) * 3); hi = Vector((-1e9,) * 3)
    for o in meshes:
        me = o.data; me.calc_loop_triangles(); tris += len(me.loop_triangles)
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c); lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
    imgs = [(i.name, list(i.size)) for i in bpy.data.images]
    size = hi - lo
    report[f[:-4]] = dict(tris=tris, objects=len(meshes), materials=len(bpy.data.materials), images=imgs,
                          size_xyz=[round(v, 3) for v in size], min=[round(v, 3) for v in lo])
    print('[inv]', f, tris, [round(v, 2) for v in size], imgs, flush=True)
    # the render: workbench with the textures, camera fitted to the box
    sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'TEXTURE'
    sc.render.resolution_x = 640; sc.render.resolution_y = 480; sc.render.film_transparent = False
    sc.world = bpy.data.worlds.new('w') if not sc.world else sc.world
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    mid = (lo + hi) / 2; r = max(size.length / 2, 0.01)
    d = Vector((1.0, -1.25, 0.7)).normalized()
    cam.location = mid + d * r * 2.6; cam.data.lens = 50; cam.data.clip_end = r * 20
    cam.rotation_euler = (mid - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(out, f[:-4] + '.png'); bpy.ops.render.render(write_still=True)
json.dump(report, open(os.path.join(out, 'inventory.json'), 'w'), indent=1)
print('[inv] done', len(report), flush=True)
