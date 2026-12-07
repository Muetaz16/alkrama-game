# Checks the hero's head mesh in an exported .blend - read only, nothing is changed or saved.
#   blender -b --factory-startup -P Tools/blender/hero_mesh_check.py -- <AlKarama_Hero.blend>
# Reports, for the head (above the collar): poles (vertices with 3 or 6+ edges), long thin triangles, non-manifold
# edges, and how far the left side stands from the mirror of the right - to tell whether a patch seen on his face is
# in the mesh (poles, slivers, a lopsided surface) or only in the texture and the light.
import sys, bpy, bmesh
from mathutils import kdtree

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if args: bpy.ops.wm.open_mainfile(filepath=args[0])
ob = next(o for o in bpy.data.objects if o.type == "MESH" and len(o.data.vertices) > 20000)
dg = bpy.context.evaluated_depsgraph_get(); me = ob.evaluated_get(dg).to_mesh()
bm = bmesh.new(); bm.from_mesh(me); bm.transform(ob.matrix_world)
zs = [v.co.z for v in bm.verts]; top = max(zs)
head = [v for v in bm.verts if v.co.z > top - 0.27]                    # crown to under the jaw
face = [v for v in head if v.co.z > top - 0.24 and v.co.z < top - 0.06]
hs = set(head)
val = {}
for v in head: val.setdefault(len(v.link_edges), 0); val[len(v.link_edges)] += 1
poles3 = sum(n for k, n in val.items() if k == 3); poles6 = sum(n for k, n in val.items() if k >= 6)
nonman = sum(1 for e in bm.edges if not e.is_manifold and e.verts[0] in hs and e.verts[1] in hs and not e.is_boundary)
bound = sum(1 for e in bm.edges if e.is_boundary and e.verts[0] in hs)
slivers = 0
for f in bm.faces:
    if len(f.verts) == 3 and f.verts[0] in hs:
        ls = sorted(e.calc_length() for e in f.edges); a = f.calc_area()
        if ls[2] > 0 and a / (ls[2] ** 2) < 0.04: slivers += 1
nf = sum(1 for f in bm.faces if f.verts[0] in hs)
# mirror: across x = middle of the face
xs = [v.co.x for v in face]; xm = (max(xs) + min(xs)) / 2
kd = kdtree.KDTree(len(face))
for i, v in enumerate(face): kd.insert(v.co, i)
kd.balance()
d = sorted(kd.find((2 * xm - v.co.x, v.co.y, v.co.z))[2] for v in face)
print(f"[mesh check] {ob.name}: head {len(head)} vertices, {nf} faces")
print(f"[mesh check] edges per vertex: {dict(sorted(val.items()))}; poles: {poles3} of 3, {poles6} of 6+")
print(f"[mesh check] long thin triangles {slivers} ({100 * slivers / max(nf, 1):.2f} %), non-manifold edges {nonman}, open edges {bound}")
print(f"[mesh check] face against its mirror: median {d[len(d) // 2] * 1000:.2f} mm, 95 % {d[int(len(d) * .95)] * 1000:.2f} mm, worst {d[-1] * 1000:.2f} mm")
bm.free(); ob.evaluated_get(dg).to_mesh_clear()
