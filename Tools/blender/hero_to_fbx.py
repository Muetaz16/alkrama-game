# The hero for sculpting (owner, Dec 2026), step 2 of 2: from what Unity wrote (Assets/Editor/HeroExport.cs ->
# <out>/source/hero.json + <out>/textures/) build him in Blender - the armature in the bind pose (T-pose), the mesh
# skinned to it with every weight, his UVs and materials - and write
#   <out>/AlKarama_Hero.fbx     FBX Binary, textures embedded (and beside it in textures/), for Unity or any tool
#   <out>/AlKarama_Hero.blend   the same, ready to sculpt
#   <out>/preview_front.png, preview_side.png
# then open the FBX again in an empty scene and check it (height, bones, weights, UVs, textures).
#   blender -b --factory-startup -P Tools/blender/hero_to_fbx.py -- <out dir>
# Unity is left-handed, Y up, facing +Z; Blender right-handed, Z up, facing -Y: (x, y, z) -> (-x, -z, y), and every
# triangle's winding turned over with it. The UV seams Unity splits are welded again (by position) so a brush does
# not tear him open along them.
import bpy, bmesh, json, os, sys
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index("--") + 1]
J = json.load(open(os.path.join(OUT, "source", "hero.json"), encoding="utf-8"))
HEIGHT = J.get("game_height", 1.84)

def cv(x, y, z): return Vector((-x, -z, y))

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.unit_settings.system = 'METRIC'; sc.unit_settings.scale_length = 1.0

# ---- his size: as he stands in the game (the body is scaled there to 1.84 m, soles to the top of the head) ----
P = J["positions"]; pts = [cv(P[i], P[i + 1], P[i + 2]) for i in range(0, len(P), 3)]
zmin = min(p.z for p in pts); zmax = max(p.z for p in pts)
k = HEIGHT / (zmax - zmin)
pts = [Vector((p.x * k, p.y * k, (p.z - zmin) * k)) for p in pts]
print(f"[hero] mesh as exported {zmax - zmin:.3f} m tall, scaled x{k:.4f} to {HEIGHT:.2f} m, soles on the ground")

# ---- the armature ----
B = J["bones"]
def bone_world(b):
    m = b["m"]; M = Matrix([m[0:4], m[4:8], m[8:12], m[12:16]])
    head = cv(M[0][3], M[1][3], M[2][3]); head = Vector((head.x * k, head.y * k, (head.z - zmin) * k))
    ay = cv(M[0][1], M[1][1], M[2][1]).normalized(); az = cv(M[0][2], M[1][2], M[2][2]).normalized()
    return head, ay, az
W = [bone_world(b) for b in B]
arm_data = bpy.data.armatures.new("AlKarama_Hero_Armature"); arm_data.display_type = 'STICK'
arm = bpy.data.objects.new("AlKarama_Hero_Armature", arm_data); sc.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
children = {i: [j for j, c in enumerate(B) if c["parent"] == i] for i in range(len(B))}
ebs = []
for i, b in enumerate(B):
    eb = arm_data.edit_bones.new(b["name"]); head, ay, az = W[i]
    ch = [W[j][0] for j in children[i] if (W[j][0] - head).length > 1e-4]
    if ch:
        tgt = sum(ch, Vector()) / len(ch); ln = (tgt - head).length; d = (tgt - head).normalized()
    else:
        p = b["parent"]; ln = max(0.03, ((head - W[p][0]).length * 0.5) if p >= 0 else 0.1); d = ay
    eb.head = head; eb.tail = head + d * max(ln, 0.01); eb.align_roll(az)
    ebs.append(eb)
for i, b in enumerate(B):
    if b["parent"] >= 0: ebs[i].parent = ebs[b["parent"]]; ebs[i].use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')

# ---- the mesh: faces per material, UVs per corner, then the seams welded ----
UV = J["uv"]; faces = []; fmat = []
for s, tri in enumerate(J["submeshes"]):
    for t in range(0, len(tri), 3):
        faces.append((tri[t], tri[t + 2], tri[t + 1])); fmat.append(s)
me = bpy.data.meshes.new("AlKarama_Hero"); me.from_pydata([tuple(p) for p in pts], [], faces)
uvl = me.uv_layers.new(name="UVMap")
for poly in me.polygons:
    poly.material_index = fmat[poly.index]
    for li in poly.loop_indices:
        vi = me.loops[li].vertex_index; uvl.data[li].uv = (UV[vi * 2], UV[vi * 2 + 1])
ob = bpy.data.objects.new("AlKarama_Hero", me); sc.collection.objects.link(ob)

# weights: one group per bone
Wt = J["weights"]; groups = {}
for vi in range(len(pts)):
    for q in range(4):
        bi = Wt[vi * 8 + q * 2]; w = Wt[vi * 8 + q * 2 + 1]
        if w <= 0 or bi < 0 or bi >= len(B): continue
        g = groups.get(bi) or ob.vertex_groups.new(name=B[bi]["name"]); groups[bi] = g
        g.add([vi], w, 'REPLACE')
for b in B:
    if b["name"] not in ob.vertex_groups: ob.vertex_groups.new(name=b["name"])      # every bone, for the way back to Unity

# shape keys, if any
if J["shapes"]:
    ob.shape_key_add(name="Basis")
    for s in J["shapes"]:
        sk = ob.shape_key_add(name=s["name"]); d = s["d"]
        for vi in range(len(pts)):
            sk.data[vi].co = Vector(pts[vi]) + cv(d[vi * 3], d[vi * 3 + 1], d[vi * 3 + 2]) * k

nv0 = len(me.vertices)
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bm.to_mesh(me); bm.free()
for p in me.polygons: p.use_smooth = True
print(f"[hero] mesh {nv0} vertices -> {len(me.vertices)} after welding the UV seams, {len(me.polygons)} triangles, {len(ob.vertex_groups)} vertex groups, {len(J['shapes'])} shape keys")

ob.parent = arm
mod = ob.modifiers.new("Armature", 'ARMATURE'); mod.object = arm

# ---- materials: Principled BSDF with his textures ----
def img(rel, noncolor=False):
    if not rel: return None
    p = os.path.join(OUT, rel)
    if not os.path.exists(p): return None
    im = bpy.data.images.load(p, check_existing=True)
    if noncolor: im.colorspace_settings.name = 'Non-Color'
    return im
for md in J["materials"]:
    m = bpy.data.materials.new(md["name"]); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
    c = md.get("color", [1, 1, 1, 1]); bsdf.inputs["Base Color"].default_value = c
    bsdf.inputs["Roughness"].default_value = md.get("roughness", 0.5); bsdf.inputs["Metallic"].default_value = md.get("metallic", 0)
    im = img(md.get("base_color"))
    if im:
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = im; n.location = (-500, 300)
        # straight into Base Color: the FBX exporter follows only a direct link (through a Mix node the uniform's two
        # textures were left out of the file); the material's tint, if any, stays on the node's own colour
        nt.links.new(n.outputs["Color"], bsdf.inputs["Base Color"])
    im = img(md.get("normal"), True)
    if im:
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = im; n.location = (-500, -200)
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.location = (-200, -200)
        nt.links.new(n.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    im = img(md.get("metallic_smoothness"), True)
    if im:   # Unity packs metallic in red, smoothness in alpha
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = im; n.location = (-800, 0)
        sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(n.outputs["Color"], sep.inputs[0]); nt.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
        inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
        nt.links.new(n.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    ob.data.materials.append(m)

# ---- write ----
fbx = os.path.join(OUT, "AlKarama_Hero.fbx"); blend = os.path.join(OUT, "AlKarama_Hero.blend")
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.export_scene.fbx(filepath=fbx, object_types={'ARMATURE', 'MESH'}, use_mesh_modifiers=False, mesh_smooth_type='FACE',
                         add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                         bake_anim=False, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                         path_mode='COPY', embed_textures=True)
bpy.ops.wm.save_as_mainfile(filepath=blend, relative_remap=True)
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_as_mainfile(filepath=blend, relative_remap=True)
print(f"[hero] wrote {fbx} ({os.path.getsize(fbx) / 1e6:.1f} MB) and {blend}")

# ---- previews ----
def shot(name, loc, rot):
    cam = bpy.data.objects.get("cam") or bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    if cam.name not in sc.collection.objects: sc.collection.objects.link(cam)
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.1; cam.location = loc; cam.rotation_euler = rot; sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.color_type = 'TEXTURE'; sc.display.shading.light = 'STUDIO'
    sc.render.resolution_x = 900; sc.render.resolution_y = 1100; sc.render.filepath = os.path.join(OUT, name)
    bpy.ops.render.render(write_still=True)
import math
shot("preview_front.png", (0, -4, 0.92), (math.radians(90), 0, 0))
shot("preview_side.png", (4, 0, 0.92), (math.radians(90), 0, math.radians(90)))
c = bpy.data.objects.get("cam")
if c: bpy.data.objects.remove(c)
bpy.ops.wm.save_as_mainfile(filepath=blend, relative_remap=True)
if os.path.exists(blend + "1"): os.remove(blend + "1")       # Blender's backup of the first save

# ---- the check: the FBX opened in an empty scene ----
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
arms = [o for o in bpy.data.objects if o.type == 'ARMATURE']; meshes = [o for o in bpy.data.objects if o.type == 'MESH']
mo = meshes[0] if meshes else None
if mo:
    zs = [(mo.matrix_world @ v.co).z for v in mo.data.vertices]
    unweighted = sum(1 for v in mo.data.vertices if not any(g.weight > 0 for g in v.groups))
    imgs = sorted({n.image.name for m in mo.data.materials if m and m.node_tree for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image})
    # which way he faces: the face (top 15 cm of the head, front half) against the back of the head
    top = max(zs); hd = [mo.matrix_world @ v.co for v in mo.data.vertices if (mo.matrix_world @ v.co).z > top - 0.15]
    yc = sum(p.y for p in hd) / max(1, len(hd)); ymn = min(p.y for p in hd); ymx = max(p.y for p in hd)
    facing = '-Y (front view shows his face)' if (yc - ymn) > (ymx - yc) else '+Y'
    print(f"[hero] check (FBX opened again): {len(arms)} armature with {len(arms[0].data.bones) if arms else 0} bones; mesh {len(mo.data.vertices)} vertices, "
          f"{len(mo.data.polygons)} faces, {len(mo.vertex_groups)} vertex groups, {unweighted} vertices with no weight, UV layers {len(mo.data.uv_layers)}, "
          f"materials {len(mo.data.materials)}, textures found {len(imgs)} ({', '.join(imgs)}); height {max(zs) - min(zs):.3f} m, soles at {min(zs):.3f}; "
          f"object scale {tuple(round(s, 3) for s in mo.matrix_world.to_scale())}; facing {facing}")
