# Writes every face of the hero body (HeroSoldier.glb) as its points (Blender frame) and UVs, one face a line: used by Tools/hero_collar_cloth.py.
# blender -b -P Tools/blender/hero_faces_uv.py -- out.txt
import bpy, sys, math
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath="D:/Alkarama/alkrama-game/Assets/Benghazi/Characters/Player/HeroSoldier.glb")
ob=[o for o in bpy.data.objects if o.type=='MESH'][0]
dg=bpy.context.evaluated_depsgraph_get(); me=ob.evaluated_get(dg).to_mesh()
M=ob.matrix_world
P=[M@v.co for v in me.vertices]
zs=[p.z for p in P]; print("bounds z",min(zs),max(zs))
uvl=me.uv_layers.active.data
out=open(sys.argv[sys.argv.index("--")+1],"w")
for poly in me.polygons:
    vs=[P[i] for i in poly.vertices]
    out.write(" ".join(f"{P[i].x:.4f},{P[i].y:.4f},{P[i].z:.4f}" for i in poly.vertices)+"|"+" ".join(f"{uvl[li].uv.x:.5f},{uvl[li].uv.y:.5f}" for li in poly.loop_indices)+"\n")
out.close()
