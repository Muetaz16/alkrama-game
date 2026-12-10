# Prints each material's node links and the mean colour of each image (what the GLB really carries).
# Run:  blender -b -P Tools/blender/inspect_mats.py -- <glb> [<glb> ...]
import bpy, sys, numpy as np
for path in sys.argv[sys.argv.index('--') + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=path)
    print('==', path)
    for o in bpy.data.objects:
        if o.type == 'MESH': print('  mesh', o.name, len(o.data.polygons), 'polys, mats', [m.name for m in o.data.materials if m], 'uv', len(o.data.uv_layers), 'colattr', len(o.data.color_attributes))
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        for l in m.node_tree.links: print('  ', m.name, ':', l.from_node.bl_idname, getattr(l.from_node, 'image', None) and l.from_node.image.name, '->', l.to_node.bl_idname, l.to_socket.name)
    for im in bpy.data.images:
        if im.size[0] == 0: continue
        px = np.array(im.pixels[:]).reshape(-1, 4)[::97]
        print('  img', im.name, list(im.size), 'mean', np.round(px.mean(0), 3), 'colorspace', im.colorspace_settings.name)
