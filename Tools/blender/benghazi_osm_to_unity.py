"""Benghazi Downtown / Al-Sabri OSM city -> Unity-ready .blend + three modular FBX files.

Run headless (the source .blend is only read, never saved over):
  blender.exe -b "C:/Users/nez15/OneDrive/Desktop/Benghazi_Downtown_Sabri.blend" \
      --python Tools/blender/benghazi_osm_to_unity.py

Writes:
  Desktop/Benghazi_Downtown_Sabri_UnityReady.blend
  Desktop/Unity_Export/Benghazi_Terrain.fbx
  Desktop/Unity_Export/Benghazi_Buildings.fbx
  Desktop/Unity_Export/Benghazi_Roads_Water.fbx
  Desktop/Unity_Export/benghazi_export_report.txt

Every modifier (Geometry Nodes terrain, road bevels + shrinkwrap, water booleans) is baked into
plain meshes in world space; all objects keep their origin at the world origin with identity
transforms, so the three FBX files line up when dropped into Unity at (0,0,0).
Buildings and roads are joined into 500 m tiles so Unity can frustum-cull them; each tile keeps
the OSM materials (wall/roof, one per road class).
"""
import bpy, bmesh, os, math
from collections import defaultdict
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

DESKTOP = r"C:\Users\nez15\OneDrive\Desktop"
OUT_BLEND = os.path.join(DESKTOP, "Benghazi_Downtown_Sabri_UnityReady.blend")
EXPORT_DIR = os.path.join(DESKTOP, "Unity_Export")
TILE = 500.0                 # metres per culling tile for buildings/roads
MERGE_DIST = 0.01            # merge-by-distance threshold, metres
FOUNDATION = 0.5             # building base sunk this far below the lowest ground under it
# Road classes drawn slightly above each other so crossings don't z-fight in Unity.
ROAD_LIFT = {"trunk": 0.06, "primary": 0.05, "secondary": 0.04, "tertiary": 0.03,
             "unclassified": 0.025, "residential": 0.02, "service": 0.01}
# The reference photo has no georeference. None = stretch it over the terrain's XY bounds;
# or give its world rectangle (xmin, ymin, xmax, ymax) in the *source* coordinates.
# Benghazi_Late2017.jpg (8192x5545, north-up, ~1.284 m/px) was fitted by hand on two landmarks
# visible in both it and the OSM data: the stadium's oval and the Sidi Younis lake. It extends
# well east and south of the terrain.
IMAGE_RECT = (-2967.7, -4563.6, 7554.3, 2558.4)

os.makedirs(EXPORT_DIR, exist_ok=True)
report = []
def log(*a):
    s = " ".join(str(x) for x in a); print("[benghazi]", s); report.append(s)

scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1.0
scene.unit_settings.length_unit = 'METERS'

def tri_count(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)

def coll_objs(suffix, kind=None):
    c = bpy.data.collections.get("libya.osm.pbf_" + suffix)
    if not c: return []
    return [o for o in c.objects if kind is None or o.type == kind]

# ---------------------------------------------------------------- bake everything to world-space meshes
dg = bpy.context.evaluated_depsgraph_get()

def bake(o):
    """Evaluated mesh of o (all modifiers), in world space, as a new datablock."""
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=False, depsgraph=dg)
    me.transform(o.matrix_world)
    return me

src_terrain = bpy.data.objects["Terrain"]
terrain_me = bake(src_terrain)
log(f"source terrain (geometry nodes evaluated): {len(terrain_me.vertices)} verts, {tri_count(terrain_me)} tris")

groups = {"buildings": [], "roads": [], "water": [], "overlays": []}
for o in coll_objs("buildings", 'MESH'):
    groups["buildings"].append(("buildings", bake(o)))
for c in bpy.data.collections:
    n = c.name
    if not n.startswith("libya.osm.pbf_"): continue
    key = n[len("libya.osm.pbf_"):]
    if key.startswith(("roads_", "paths_")):
        for o in c.objects:
            if o.type == 'CURVE': groups["roads"].append((key, bake(o)))
    elif key == "water":
        for o in c.objects:
            if o.type == 'MESH': groups["water"].append((key, bake(o)))
    elif key in ("vegetation", "areas_pedestrian", "areas_other"):
        for o in c.objects:
            if o.type == 'MESH': groups["overlays"].append((key, bake(o)))
log("coastlines skipped: edge-only polylines (no faces), nothing Unity can render; the sea edge is in the terrain")
log("Terrain_envelope skipped: helper solid under the terrain used by the water booleans (underground, never visible)")

# ---------------------------------------------------------------- recentre X/Y, ground at Z=0
mn = Vector((1e18,) * 3); mx = Vector((-1e18,) * 3)
for me in [terrain_me] + [m for g in groups.values() for _, m in g]:
    for v in me.vertices:
        mn = Vector(map(min, mn, v.co)); mx = Vector(map(max, mx, v.co))
# Sea level = the terrain height along the OSM coastlines (the DEM's Z=0 points are only its
# edge skirt; its shoreline sits ~21.5 m up and downtown ~24 m).
_bm = bmesh.new(); _bm.from_mesh(terrain_me); _bvh = BVHTree.FromBMesh(_bm)
shore = []
for o in coll_objs("coastlines", 'MESH'):
    for v in o.data.vertices:
        w = o.matrix_world @ v.co
        h = _bvh.ray_cast(Vector((w.x, w.y, 1e4)), Vector((0, 0, -1)))
        if h[0]: shore.append(h[0].z)
_bm.free()
shore.sort()
tz = shore[len(shore) // 2] if shore else min(v.co.z for v in terrain_me.vertices)
offset = Vector((-(mn.x + mx.x) / 2, -(mn.y + mx.y) / 2, -tz))
log(f"source bounds X[{mn.x:.1f},{mx.x:.1f}] Y[{mn.y:.1f},{mx.y:.1f}] Z[{mn.z:.1f},{mx.z:.1f}]")
log(f"recentre offset applied to everything: ({offset.x:.2f}, {offset.y:.2f}, {offset.z:.2f}) m "
    f"(X/Y bounds centred on 0; median shoreline height from {len(shore)} coastline points -> Z=0)")
T = Matrix.Translation(offset)
for me in [terrain_me] + [m for g in groups.values() for _, m in g]:
    me.transform(T)

tbm = bmesh.new(); tbm.from_mesh(terrain_me)
bvh = BVHTree.FromBMesh(tbm)
def ground(x, y):
    h = bvh.ray_cast(Vector((x, y, 10000.0)), Vector((0, 0, -1)))
    return h[0].z if h[0] else None

# ---------------------------------------------------------------- per-mesh cleanup
def clean(me, kind):
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=MERGE_DIST)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=0.001)
    loose = [e for e in bm.edges if not e.link_faces]
    if loose: bmesh.ops.delete(bm, geom=loose, context='EDGES')
    lv = [v for v in bm.verts if not v.link_faces]
    if lv: bmesh.ops.delete(bm, geom=lv, context='VERTS')
    stats = {"sunk": 0, "bottoms": 0}
    if kind == "buildings" and bm.faces:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        # interior/underground: any downward-facing floor slab at the base
        zmin = min(v.co.z for v in bm.verts)
        bottoms = [f for f in bm.faces if f.normal.z < -0.9 and all(v.co.z < zmin + 0.05 for v in f.verts)]
        if bottoms:
            bmesh.ops.delete(bm, geom=bottoms, context='FACES_ONLY'); stats["bottoms"] = len(bottoms)
        # walls rest on OSM's single base height; sink the base ring below the lowest ground under it
        base = [v for v in bm.verts if v.co.z < zmin + 0.01]
        gs = [ground(v.co.x, v.co.y) for v in base]
        cx = sum(v.co.x for v in base) / len(base); cy = sum(v.co.y for v in base) / len(base)
        gs.append(ground(cx, cy)); gs = [g for g in gs if g is not None]
        if gs:
            target = min(gs) - FOUNDATION
            if target < zmin:
                for v in base: v.co.z = target
                stats["sunk"] = 1
        bm.normal_update()
    else:
        # open surfaces (roads, water, overlays): every face points up
        for f in bm.faces:
            if f.normal.z < 0: f.normal_flip()
        if kind.startswith(("roads_", "paths_")):
            bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.5), verts=bm.verts, edges=bm.edges)
            lift = ROAD_LIFT.get(kind.split("_", 1)[1], 0.0)
            for v in bm.verts: v.co.z += lift
    bm.to_mesh(me); bm.free()
    return stats

sunk = bottoms = 0
for g in groups.values():
    for kind, me in g:
        s = clean(me, kind); sunk += s["sunk"]; bottoms += s["bottoms"]
log(f"buildings: {sunk} base rings sunk to {FOUNDATION} m under the lowest ground (no floating walls); "
    f"{bottoms} underground floor faces removed")

# terrain: merge, faces up
bmesh.ops.remove_doubles(tbm, verts=tbm.verts, dist=MERGE_DIST)
for f in tbm.faces:
    if f.normal.z < 0: f.normal_flip()
tbm.to_mesh(terrain_me); tbm.free()

# ---------------------------------------------------------------- build the clean scene
# Delete the raw OSM content (nothing is written back to the source file).
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for c in list(bpy.data.collections):
    bpy.data.collections.remove(c)
for cu in list(bpy.data.curves):
    bpy.data.curves.remove(cu)

def new_coll(name):
    c = bpy.data.collections.new(name); scene.collection.children.link(c); return c
C_T, C_B, C_R = new_coll("Benghazi_Terrain"), new_coll("Benghazi_Buildings"), new_coll("Benghazi_Roads_Water")

def mat_for(name):
    m = bpy.data.materials.get(name)
    if m is None: m = bpy.data.materials.new(name)
    return m

def join_meshes(name, parts, coll):
    """Join (kind, mesh) parts into one object; materials merged by name."""
    bm = bmesh.new(); mats = []
    for kind, me in parts:
        names = [m.name if m else kind for m in me.materials] or [kind]
        remap = []
        for n in names:
            if n not in mats: mats.append(n)
            remap.append(mats.index(n))
        off = len(bm.faces)
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        for f in bm.faces[off:]:
            f.material_index = remap[min(f.material_index, len(remap) - 1)]
    out = bpy.data.meshes.new(name); bm.to_mesh(out); bm.free()
    for n in mats: out.materials.append(mat_for(n))
    for p in out.polygons: p.use_smooth = False
    ob = bpy.data.objects.new(name, out); coll.objects.link(ob)
    return ob

def tiled(prefix, parts, coll):
    tiles = defaultdict(list)
    for kind, me in parts:
        if not me.vertices: continue
        c = sum((v.co for v in me.vertices), Vector()) / len(me.vertices)
        tiles[(math.floor(c.x / TILE), math.floor(c.y / TILE))].append((kind, me))
    obs = []
    for (ix, iy), ps in sorted(tiles.items()):
        obs.append(join_meshes(f"{prefix}_{ix:+03d}_{iy:+03d}".replace("+", "p").replace("-", "m"), ps, coll))
    return obs

terrain_ob = bpy.data.objects.new("Benghazi_Terrain", terrain_me); C_T.objects.link(terrain_ob)
for p in terrain_me.polygons: p.use_smooth = True
bld_obs = tiled("Buildings", groups["buildings"], C_B)
road_obs = tiled("Roads", groups["roads"], C_R)
water_ob = join_meshes("Water", groups["water"], C_R)
over_ob = join_meshes("Ground_Overlays", groups["overlays"], C_R)
for g in groups.values():
    for _, me in g: bpy.data.meshes.remove(me)
for me in list(bpy.data.meshes):
    if me.users == 0: bpy.data.meshes.remove(me)

# ---------------------------------------------------------------- terrain material + top-down UVs
img_path = next((os.path.join(DESKTOP, f"Benghazi_Late2017.{e}") for e in ("jpg", "png", "jpeg")
                 if os.path.exists(os.path.join(DESKTOP, f"Benghazi_Late2017.{e}"))), None)
uv = terrain_me.uv_layers.new(name="UVMap")
if IMAGE_RECT:
    x0, y0, x1, y1 = (IMAGE_RECT[0] + offset.x, IMAGE_RECT[1] + offset.y, IMAGE_RECT[2] + offset.x, IMAGE_RECT[3] + offset.y)
else:
    xs = [v.co.x for v in terrain_me.vertices]; ys = [v.co.y for v in terrain_me.vertices]
    x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
for loop in terrain_me.loops:
    co = terrain_me.vertices[loop.vertex_index].co
    uv.data[loop.index].uv = ((co.x - x0) / (x1 - x0), (co.y - y0) / (y1 - y0))
tm = bpy.data.materials.new("Benghazi_Terrain_Late2017"); tm.use_nodes = True
bsdf = tm.node_tree.nodes.get("Principled BSDF")
bsdf.inputs["Roughness"].default_value = 0.95
if "Specular IOR Level" in bsdf.inputs: bsdf.inputs["Specular IOR Level"].default_value = 0.2
if img_path:
    img = bpy.data.images.load(img_path, check_existing=True)
    # Crop the photo to the part the terrain uses, sides multiples of 4 (BC7/DXT need it; else
    # Unity falls back to uncompressed RGBA32), and remap the UVs onto the crop.
    import numpy as np
    W, H = img.size
    us = [d.uv.x for d in uv.data]; vs = [d.uv.y for d in uv.data]
    def span(lo, hi, n):
        a = max(0, math.floor(lo * n)); b = min(n, math.ceil(hi * n))
        w = (b - a + 3) // 4 * 4
        if w > n: w = n // 4 * 4
        b = min(n, a + w); a = b - w
        return a, b
    px0, px1 = span(min(us), max(us), W); py0, py1 = span(min(vs), max(vs), H)
    cw, ch = px1 - px0, py1 - py0
    if (cw, ch) != (W, H):
        buf = np.empty(W * H * 4, dtype=np.float32); img.pixels.foreach_get(buf)
        crop = np.ascontiguousarray(buf.reshape(H, W, 4)[py0:py1, px0:px1]).ravel()
        cimg = bpy.data.images.new("Benghazi_Late2017_Terrain", cw, ch)
        cimg.pixels.foreach_set(crop)
        cpath = os.path.join(EXPORT_DIR, "Benghazi_Late2017_Terrain.jpg")
        cimg.file_format = 'JPEG'
        cimg.save(filepath=cpath, quality=92)      # raw pixels, no view transform
        bpy.data.images.remove(cimg); img = bpy.data.images.load(cpath)
        for d in uv.data:
            d.uv = ((d.uv.x * W - px0) / cw, (d.uv.y * H - py0) / ch)
        log(f"terrain photo cropped to the terrain's footprint: {cw}x{ch} px of {W}x{H} -> {cpath}")
    tex = tm.node_tree.nodes.new("ShaderNodeTexImage"); tex.image = img; tex.extension = 'EXTEND'
    tex.location = (-400, 200)
    tm.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    ia = img.size[0] / img.size[1]; ta = (x1 - x0) / (y1 - y0)
    log(f"terrain texture: {img_path} ({img.size[0]}x{img.size[1]}), top-down UVs, image spans X[{x0:.1f},{x1:.1f}] Y[{y0:.1f},{y1:.1f}]")
    if not IMAGE_RECT and abs(ia - ta) / ta > 0.05:
        log(f"WARNING: image aspect {ia:.3f} vs terrain aspect {ta:.3f}; no georeference in the photo, so it is "
            f"stretched over the terrain bounds. Set IMAGE_RECT to the photo's real extent to align it.")
else:
    bsdf.inputs["Base Color"].default_value = (0.62, 0.55, 0.44, 1)
    log("no Benghazi_Late2017.jpg/.png on Desktop: terrain gets a plain sand material")
terrain_me.materials.clear()          # the geometry-nodes bake leaves an empty slot 0
terrain_me.materials.append(tm)
for p in terrain_me.polygons: p.material_index = 0

# Dull PBR defaults on OSM materials so they read in Blender and import cleanly into Unity.
TINTS = {"wall": (0.72, 0.66, 0.56), "roof": (0.55, 0.52, 0.48), "water": (0.10, 0.22, 0.28),
         "vegetation": (0.30, 0.38, 0.20)}
for m in bpy.data.materials:
    if m is tm: continue
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    if not b: continue
    col = next((v for k, v in TINTS.items() if k in m.name), (0.28, 0.28, 0.27) if ("road" in m.name or "path" in m.name) else None)
    if col: b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Roughness"].default_value = 0.4 if "water" in m.name else 0.9
    b.inputs["Metallic"].default_value = 0.0

# ---------------------------------------------------------------- overview camera + sun, viewport clip
tx = [v.co.x for v in terrain_me.vertices]; ty = [v.co.y for v in terrain_me.vertices]
half = max(max(tx) - min(tx), max(ty) - min(ty)) / 2
cam_d = bpy.data.cameras.new("Overview_Camera"); cam_d.clip_start = 1.0; cam_d.clip_end = 25000.0; cam_d.lens = 35
cam = bpy.data.objects.new("Overview_Camera", cam_d); scene.collection.objects.link(cam)
cam.location = (0.0, -half * 1.55, half * 1.25)
cam.rotation_euler = (math.radians(52), 0.0, 0.0)
scene.camera = cam
sun_d = bpy.data.lights.new("Sun", 'SUN'); sun_d.energy = 2.5
sun = bpy.data.objects.new("Sun", sun_d); scene.collection.objects.link(sun)
sun.location = (0, 0, 500); sun.rotation_euler = (math.radians(45), 0, math.radians(35))
if scene.world is None: scene.world = bpy.data.worlds.new("World")
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes.get("Background")
if bg: bg.inputs["Color"].default_value = (0.55, 0.65, 0.78, 1); bg.inputs["Strength"].default_value = 0.35
scene.render.engine = 'BLENDER_EEVEE'
scene.view_settings.view_transform = 'AgX'
scene.render.resolution_x, scene.render.resolution_y = 1920, 1080
for scr in bpy.data.screens:
    for area in scr.areas:
        for sp in area.spaces:
            if sp.type == 'VIEW_3D':
                sp.clip_start = 1.0; sp.clip_end = 25000.0
                if sp.region_3d:
                    sp.region_3d.view_perspective = 'CAMERA'

for o in scene.objects:
    o.location = (0, 0, 0) if o.type == 'MESH' else o.location
    if o.type == 'MESH':
        o.rotation_euler = (0, 0, 0); o.scale = (1, 1, 1)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND, compress=True)
log(f"saved {OUT_BLEND}")

# ---------------------------------------------------------------- export
def counts(obs):
    v = sum(len(o.data.vertices) for o in obs); t = sum(tri_count(o.data) for o in obs)
    return v, t

def export(name, obs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    path = os.path.join(EXPORT_DIR, name)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', global_scale=1.0,
        axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False,
        add_leaf_bones=False, bake_anim=False,
        path_mode='COPY', embed_textures=False)
    v, t = counts(obs)
    log(f"exported {path}: {len(obs)} objects, {v} verts, {t} tris, {os.path.getsize(path)/1e6:.1f} MB")
    return v, t

tot = [0, 0]
for name, obs in (("Benghazi_Terrain.fbx", [terrain_ob]),
                  ("Benghazi_Buildings.fbx", bld_obs),
                  ("Benghazi_Roads_Water.fbx", road_obs + [water_ob, over_ob])):
    v, t = export(name, obs); tot[0] += v; tot[1] += t
log(f"TOTAL exported: {tot[0]} verts, {tot[1]} tris")
log(f"roads tiles {len(road_obs)}, building tiles {len(bld_obs)}, roads {counts(road_obs)}, water {counts([water_ob])}, overlays {counts([over_ob])}")
with open(os.path.join(EXPORT_DIR, "benghazi_export_report.txt"), "w", encoding="utf-8") as f:
    f.write("\n".join(report) + "\n")
