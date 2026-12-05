# Preview: the owner's scanned head on the soldier's complete body (Mixamo Ch15 in our desert uniform).
#   blender -b --factory-startup -P Tools/blender/head_on_soldier.py -- <Soldier.fbx> <PlayerBody.glb> <desert_1001.png> <desert_1002.png> <out_prefix>
# The soldier keeps everything up to his collar (1.555 m); the helmet and masked face above it go. The scan keeps
# only its head and neck (above 1.545 m and within 10 cm of the line of its neck - not its shoulders), moved so
# its neck stands in the middle of the soldier's collar. Renders front, three-quarter and back.
import bpy, bmesh, sys, math
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
soldier_fbx, scan_glb, d1, d2, out = a[:5]
COLLAR, NECK = 1.555, 1.545
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=soldier_fbx)
before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=scan_glb)
sol = [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("Ch15")][0]
scan = [o for o in set(bpy.data.objects) - before if o.type == "MESH"][0]

def world_cut(o, keep):
    """Delete the faces of o whose world-space vertices fail keep(points)."""
    bm = bmesh.new(); bm.from_mesh(o.data); mw = o.matrix_world
    dead = [f for f in bm.faces if not keep([mw @ v.co for v in f.verts])]
    bmesh.ops.delete(bm, geom=dead, context="FACES"); bm.to_mesh(o.data); bm.free()
    return len(dead)

def centre(o, z0, z1):
    mw = o.matrix_world; p = [mw @ v.co for v in o.data.vertices]; p = [q for q in p if z0 <= q.z < z1 and abs(q.x) < 0.12]
    return Vector((sum(q.x for q in p) / len(p), sum(q.y for q in p) / len(p), 0))

sc = centre(sol, 1.53, 1.56)          # the soldier's collar
nc = centre(scan, 1.57, 1.60)         # the scan's neck
off = Vector((sc.x - nc.x, sc.y - nc.y, 0))
print(f"[head] collar at {sc.x:.3f},{sc.y:.3f}; scan neck at {nc.x:.3f},{nc.y:.3f}; head moved {off.x*100:.1f} / {off.y*100:.1f} cm")
def drop_scifi(o):
    """The exoskeleton's loose pieces (same rules as PlayerBody.cs): across, up, backwards from each piece's box."""
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table(); mw = o.matrix_world
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    seen, dead = set(), []
    for f in bm.faces:
        if f.index in seen: continue
        stack, piece = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop(); piece.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen: seen.add(h.index); stack.append(h)
        p = [mw @ v.co for g in piece for v in g.verts]
        lx, hx = min(abs(q.x) for q in p), max(abs(q.x) for q in p); ly, hy = min(q.z for q in p), max(q.z for q in p); lz, hz = min(q.y for q in p), max(q.y for q in p)
        cx = (lx + hx) / 2
        sci = (lz >= 0.06 and ly >= 0.84 and hy <= 1.52 and cx < 0.32) or (lz >= 0.02 and hz >= 0.12 and ly >= 0.84 and hy <= 0.96) \
            or (lx >= 0.15 and hx <= 0.28 and ly >= 0.15 and hy <= 1.0 and hy - ly >= 0.3) \
            or (lx >= 0.38 and hx <= 0.65 and lz >= 0.02 and hz - lz <= 0.05 and hy - ly <= 0.06)
        if sci: dead += piece
    bmesh.ops.delete(bm, geom=list(set(dead)), context="FACES"); bm.to_mesh(o.data); bm.free()
    return len(dead)
print(f"[head] sci-fi kit off: {drop_scifi(sol)} faces")
gone_s = world_cut(sol,lambda ps: max(q.z for q in ps) <= COLLAR or min(q.z for q in ps) < 1.2)
gone_h = world_cut(scan, lambda ps: min(q.z for q in ps) > NECK and all((Vector((q.x, q.y, 0)) - nc).length < 0.075 or (q.z > 1.565 and abs(q.x - nc.x) < (0.08 if q.z < 1.60 else 0.10)) for q in ps))
scan.location += off
print(f"[head] soldier: {gone_s} faces of helmet and mask off; scan: {gone_h} faces below the neck off")

# the soldier in our desert camouflage
for m in sol.data.materials:
    if not m or not m.use_nodes: continue
    for n in m.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image:
            nm = (n.image.name + " " + n.image.filepath).lower()
            if "normal" in nm or "specular" in nm or "gloss" in nm: continue
            if "1001" in nm: n.image = bpy.data.images.load(d1)
            elif "1002" in nm: n.image = bpy.data.images.load(d2)
            print("[head] texture", nm, "->", n.image.name)
        bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf: bsdf.inputs["Roughness"].default_value = 0.85; [l for l in list(m.node_tree.links) if l.to_socket == bsdf.inputs["Roughness"] and m.node_tree.links.remove(l)]

s = bpy.context.scene
s.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
s.render.resolution_x, s.render.resolution_y = 700, 1000
w = bpy.data.worlds.new("w"); s.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.57, 0.6, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
sun = bpy.data.lights.new("sun", "SUN"); sun.energy = 3.5; so = bpy.data.objects.new("sun", sun); s.collection.objects.link(so); so.rotation_euler = (math.radians(50), 0, math.radians(30))
cam = bpy.data.cameras.new("c"); cam.lens = 70; co = bpy.data.objects.new("c", cam); s.collection.objects.link(co); s.camera = co
for name, ang, z, look, dist in (("front", 0, 1.0, 0.95, 4.6), ("three_quarter", 35, 1.0, 0.95, 4.6), ("back", 180, 1.0, 0.95, 4.6), ("head", 25, 1.62, 1.6, 1.3)):
    d = Vector((math.sin(math.radians(ang)), -math.cos(math.radians(ang)), 0))
    co.location = Vector((0, 0, z)) + d * dist
    co.rotation_euler = (Vector((0, 0, look)) - co.location).to_track_quat("-Z", "Y").to_euler()
    s.render.filepath = f"{out}_{name}.png"; bpy.ops.render.render(write_still=True)
print("[head] done")
