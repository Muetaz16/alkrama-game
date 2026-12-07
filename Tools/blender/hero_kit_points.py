# The extra kit on the soldier (Assets/Editor/HeroKit.cs takes it off the player's body): where its vertices are.
#   blender -b --factory-startup -P Tools/blender/hero_kit_points.py -- <Soldier.fbx> <out .bytes> <piece ids, comma separated>
# The mesh's loose pieces are numbered as Tools/blender/hero_uniform_raster.py numbers them. Writes the bind-pose
# texture coordinate and bind-pose position (float32 u, v, x, y, z; Blender's axes, metres) of every corner of the named
# pieces, after a count of them and of their triangles. (The player's body is the soldier re-measured to the hero's
# height: its positions are not the model's to the millimetre, its texture coordinates are.)
import bpy, bmesh, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]; FBX, OUT = a[0], a[1]; DROP = set(int(x) for x in a[2].split(","))
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
o = [x for x in bpy.data.objects if x.type == "MESH" and x.name.startswith("Ch15")][0]; mw = o.matrix_world
bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table()
part = [-1] * len(bm.faces); n = 0
for f in bm.faces:
    if part[f.index] >= 0: continue
    st = [f]; part[f.index] = n
    while st:
        g = st.pop()
        for v in g.verts:
            for h in v.link_faces:
                if part[h.index] < 0: part[h.index] = n; st.append(h)
    n += 1
uvl = bm.loops.layers.uv.active; rows = set(); tris = 0
for f in bm.faces:
    if part[f.index] in DROP:
        tris += len(f.verts) - 2
        for l in f.loops: w = mw @ l.vert.co; rows.add((round(l[uvl].uv[0], 6), round(l[uvl].uv[1], 6), round(w[0], 4), round(w[1], 4), round(w[2], 4)))
P = np.array(sorted(rows), np.float32)
with open(OUT, "wb") as fh: fh.write(np.array([len(P), tris], np.int32).tobytes()); fh.write(P.tobytes())
print(f"[kit] {n} pieces, {len(DROP)} named: {len(P)} corners, {tris} triangles -> {OUT}")
