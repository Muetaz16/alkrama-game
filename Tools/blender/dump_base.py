# Saves the base-colour sheet of each GLB as a small JPEG (for a look at what is painted on it).
# Run:  blender -b -P Tools/blender/dump_base.py -- <out dir> <glb> [<glb> ...]
import bpy, sys, os
a = sys.argv[sys.argv.index('--') + 1:]; out = a[0]
for path in a[1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=path)
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        for l in m.node_tree.links:
            if l.to_socket.name == 'Base Color' and l.from_node.bl_idname == 'ShaderNodeTexImage':
                im = l.from_node.image; im.scale(1024, 1024)
                im.filepath_raw = os.path.join(out, os.path.basename(path)[:-4] + '_base.png'); im.file_format = 'PNG'; im.save()
                print('[dump]', im.filepath_raw, flush=True)
