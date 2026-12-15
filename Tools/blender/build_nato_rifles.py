# Builds the NATO rifles for Benghazi / Alkarama (13 Dec 2026), on the AK arsenal's pipeline (build_ak_arsenal.py):
#
#   m4a1   M4A1 Block II        5.56x45   0.838 m      hk416  HK416 (RAL 8000)      5.56x45   0.900 m
#   hk417  HK417 (RAL 8000)     7.62x51   0.985 m      scarh  FN SCAR-H Mk17 (FDE)  7.62x51   0.997 m
#   hk437  HK437                .300 BLK  0.820 m      famas  FAMAS (bullpup)       5.56x45   0.757 m
#   g36k   G36K                 5.56x45   0.860 m      (of the two G36K sources the first, 638k triangles: its barrel straight
#                                                       to 0.73 mm and its texture 2.3x sharper - Tools/blender/compare_g36k.py)
#
#   blender -b --factory-startup -P Tools/blender/build_nato_rifles.py      (ONLY=, SKIP_TEX=1, PICTURES_ONLY=1, NO_PICTURES=1 as the AKs)
#
# As the AKs: every source is ONE fused generated mesh, muzzle at -X, up +Z, about 1.9-2 units long; the parts are CUT on
# planes picked off the raw model's left-side picture (Tools/blender/nato_side_pictures.py: 1600 wide, 1.06 x the length)
# and every cut is capped: body, mag, bolt (the charging handle, where one can be cut clear), stock_factory. What differs:
#   rb      the magazine well's bottom may slant (x0, y0, x1, y1): the M4 family's well is cut along its own line
#   hside   the charging handle's side: R (an AK's), L (the SCAR's), T (on top, the M4's T-handle, the FAMAS lever); none
#   width   the receiver's real width (a generated model is fat: it is drawn in across to this, never widened)
# The rifles keep their own stocks (no stock swap). The first-person zone keeps the most triangles in the decimation;
# normals are area-weighted, split at 62 degrees, then reweighted by area squared (weighted_bin_normals.py).
import bpy, bmesh, os, sys, json, math, struct
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SRC_DIR = "D:/مصادر اللعبة/بنادق نيتو"
OUT_DIR = "D:/Alkarama/alkrama-game/Assets/Benghazi/Resources/Weapons/NATO"
SHOT_DIR = "D:/Alkarama/unity_shots_urp/nato_build"
ZONE_DIR = "D:/Alkarama/nato_source/zones"                 # (outside the repository: what the weathering reads)
os.makedirs(OUT_DIR, exist_ok=True); os.makedirs(SHOT_DIR, exist_ok=True); os.makedirs(ZONE_DIR, exist_ok=True)
BORE_Y, TRIGGER_Z = 0.061, 0.062
ONLY = [k for k in os.environ.get("ONLY", "").split(",") if k]
SKIP_TEX = os.environ.get("SKIP_TEX", "0") == "1"

# Pixels of the raw model's left-side picture (1600 wide; the muzzle to the left, x right, y down).
#   trig      the trigger's front face at finger height (x)
#   rb        the receiver's bottom line under the magazine well (y)
#   mag_r     two points on the line just behind the magazine's rear edge   mag_f  two just ahead of its front edge
#   stock     the receiver's rear face (x): what lies behind it is the stock - but not the pistol grip's heel, which
#             reaches behind that face lower down: grip = the rearmost point of the grip (x)
#   handle    the charging handle's box on the right side: x0, x1 (pixels), y0, y1 (metres above the bore line)
#   rear      the rear sight, front to back (x)      hg  the handguard, front to back (x): furniture, with the grip,
#             the magazine and the stock, for the weathering (Tools/weather_ak_arsenal.py) - the sources' metal maps are empty
RIFLES = [
    dict(key="m4a1", src="M4A1_Block_II.glb", name="M4A1", length=0.838, tris=52000, tiers=(20000, 20000, 8000, 4000), trig=992, rb=(807, 315, 932, 340),
         mag_r=(936, 345, 899, 540), mag_f=(803, 330, 768, 510), stock=1245, grip=1180, handle=(1065, 1120, 0.0145, 0.034), hside="T",
         rear=(1000, 1055), hg=(360, 790), width=0.028),
    dict(key="hk416", src="HK 416 desert color.glb", name="HK416", length=0.900, tris=40000, trig=982, rb=(780, 345, 920, 375),
         mag_r=(924, 377, 889, 590), mag_f=(775, 350, 745, 550), stock=1236, grip=1180, handle=(1070, 1135, 0.016, 0.034), hside="T",
         rear=(1000, 1090), hg=(340, 760), width=0.028),
    dict(key="hk417", src="HK 417 desert color.glb", name="HK417", length=0.985, tris=40000, trig=1007, rb=(792, 327, 947, 345),
         mag_r=(951, 347, 924, 525), mag_f=(790, 335, 767, 500), stock=1224, grip=1195, handle=(1110, 1170, 0.018, 0.041), hside="T",
         rear=(1035, 1095), hg=(360, 770), width=0.030),
    dict(key="scarh", src="FN SCAR_FDE.glb", name="SCAR-H", length=0.997, tris=40000, tiers=(29000, 6000, 3000, 5000), trig=1000, rb=(787, 357, 935, 378),
         mag_r=(937, 380, 937, 528), mag_f=(791, 360, 791, 530), stock=1160, grip=1185, handle=(695, 790, -0.008, 0.015), hside="L",
         rear=(1075, 1145), hg=(440, 760), width=0.034),
    dict(key="hk437", src="HK_437 G39.glb", name="HK437", length=0.820, tris=60000, tiers=(28000, 20000, 8000, 4000), trig=875, rb=(640, 395, 800, 430),
         mag_r=(804, 435, 769, 680), mag_f=(637, 420, 602, 640), stock=1132, grip=1125, handle=None,
         rear=(935, 1000), hg=(220, 640), width=0.032, magw=1.0),
    dict(key="famas", src="FAMAS_Tactical_Black.glb", name="FAMAS", length=0.757, tris=40000, trig=802, rb=(1113, 470, 1247, 428),
         mag_r=(1249, 430, 1199, 705), mag_f=(1108, 472, 1067, 667), stock=1530, grip=1002, handle=(695, 742, 0.018, 0.056), hside="T",
         rear=(910, 970), hg=(190, 560), width=0.060, magw=1.0),
    dict(key="g36k", src="G36K_Original_Black.glb", name="G36K", length=0.860, tris=52000, tiers=(20000, 20000, 8000, 4000), trig=955, rb=(727, 360, 860, 385),
         mag_r=(864, 385, 816, 600), mag_f=(722, 365, 670, 580), stock=1148, grip=1152, handle=None,
         rear=(1000, 1100), hg=(250, 700), width=0.034),
]
STOCKS = []

# ---------------------------------------------------------------- textures
def find_bsdf_image(mat, socket_name):
    if not mat or not mat.use_nodes: return None
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if not bsdf or socket_name not in bsdf.inputs or not bsdf.inputs[socket_name].is_linked: return None
    n = bsdf.inputs[socket_name].links[0].from_node
    for _ in range(6):
        if n.type == 'TEX_IMAGE' and n.image: return n.image
        ins = [i for i in n.inputs if i.is_linked]
        if not ins: return None
        n = next((i for i in ins if i.name in ('Color', 'Image')), ins[0]).links[0].from_node
    return None

def save_image_resized(img, out_path, max_dim=2048, is_srgb=True):
    if img is None: return False
    w, h = img.size; cp = img.copy()
    try:
        if max(w, h) > max_dim:
            sc = max_dim / float(max(w, h)); cp.scale(max(16, int(round(w * sc))), max(16, int(round(h * sc))))
        # (a packed image saves its packed file, whatever it was scaled to: the scaled pixels go into a fresh image)
        w2, h2 = cp.size; buf = np.empty(w2 * h2 * 4, dtype=np.float32); cp.pixels.foreach_get(buf)
        out = bpy.data.images.new("nato_out", w2, h2, alpha=True); out.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
        out.pixels.foreach_set(buf); out.filepath_raw = out_path; out.file_format = 'PNG'; out.save(); bpy.data.images.remove(out); return True
    finally: bpy.data.images.remove(cp)

def build_unity_ms(mat, out_path, max_dim=2048):
    """glTF ORM (R = occlusion, G = roughness, B = metal) -> Unity: R = metal, G = occlusion, A = smoothness."""
    src = find_bsdf_image(mat, 'Metallic') or find_bsdf_image(mat, 'Roughness')
    if src is None: return False
    cp = src.copy()
    try:
        w, h = cp.size
        if max(w, h) > max_dim:
            sc = max_dim / float(max(w, h)); w = max(16, int(round(w * sc))); h = max(16, int(round(h * sc))); cp.scale(w, h)
        arr = np.empty(w * h * 4, dtype=np.float32); cp.pixels.foreach_get(arr); arr = arr.reshape((h, w, 4))
        out = np.zeros((h, w, 4), dtype=np.float32)
        out[:, :, 0] = np.clip(arr[:, :, 2], 0.0, 1.0); out[:, :, 1] = np.clip(arr[:, :, 0], 0.15, 1.0); out[:, :, 3] = np.clip(1.0 - arr[:, :, 1], 0.04, 0.88)
        dst = bpy.data.images.new('ms_tmp', width=w, height=h, alpha=True, float_buffer=False)
        dst.colorspace_settings.name = 'Non-Color'; dst.pixels.foreach_set(out.ravel())
        dst.filepath_raw = out_path; dst.file_format = 'PNG'; dst.save(); bpy.data.images.remove(dst); return True
    finally: bpy.data.images.remove(cp)

def export_textures(ob, key):
    if SKIP_TEX: return
    mat = ob.data.materials[0] if ob.data.materials else None
    ok = [save_image_resized(find_bsdf_image(mat, 'Base Color'), os.path.join(OUT_DIR, f"{key}_base.png"), 2048, True),
          save_image_resized(find_bsdf_image(mat, 'Normal'), os.path.join(OUT_DIR, f"{key}_normal.png"), 2048, False),
          build_unity_ms(mat, os.path.join(OUT_DIR, f"{key}_ms.png"), 2048)]
    print(f"  [{key}] textures written: base {ok[0]}, normal {ok[1]}, metal-smoothness {ok[2]}", flush=True)

# ---------------------------------------------------------------- mesh steps (shared with the machine guns' build)
def to_unity(v):
    """Blender (muzzle -X, up +Z, right +Y) -> Unity (+X right, +Y up, +Z muzzle)."""
    return Vector((v.y, v.z, -v.x))

def tri_count(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)

def import_join(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    ob = bpy.context.active_object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # the importer leaves every UV seam and hard edge as two rows of vertices: one skin again (UVs live on the corners
    # and stay), so that a cut makes closed loops, the subdivision does not open seams and the smoothing sees neighbours
    bm = bmesh.new(); bm.from_mesh(ob.data); n0 = len(bm.verts)
    size = max(ob.dimensions)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=size * 2e-6)
    bm.to_mesh(ob.data); n1 = len(bm.verts); bm.free(); ob.data.update()
    print(f"  welded {n0} -> {n1} vertices", flush=True)
    return ob

class Frame:
    """The raw model's box and its side picture: pixels <-> model."""
    def __init__(self, ob):
        vs = [v.co for v in ob.data.vertices]
        self.mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
        self.mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
        self.ctr = (self.mn + self.mx) * 0.5; self.size = self.mx - self.mn
        self.L = self.size.x * 1.06; self.H = int(1600 * max(self.size.z, 0.2) / self.size.x * 1.15) // 2 * 2
    def x(self, px): return self.ctr.x + (px - 800.0) / 1600.0 * self.L
    def z(self, py): return self.ctr.z - (py - self.H / 2.0) / 1600.0 * self.L
    def p(self, px, py): return Vector((self.x(px), 0.0, self.z(py)))

def soft_subsurf(ob, key, crease=0.35, deg=68.0, zone=None):
    """Catmull-Clark for a coarse source: edges of `deg` degrees and more get the crease (0.35 = a soft bevel; 1 = kept)."""
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.edges.ensure_lookup_table(); bm.normal_update()
    cos_c = math.cos(math.radians(deg)); creases = [0.0] * len(bm.edges)
    zv = zone() if zone else None           # (15 Dec 2026) the top and the sights: their machined corners kept, 0.9 not 0.35
    for ei, e in enumerate(bm.edges):
        if len(e.link_faces) == 2:
            sharp = e.link_faces[0].normal.dot(e.link_faces[1].normal) < cos_c
            creases[ei] = (max(crease, 0.9) if zv is not None and zv[e.verts[0].index] and zv[e.verts[1].index] else crease) if sharp else 0.0
        else: creases[ei] = max(0.55, crease)
    bm.free()
    attr = ob.data.attributes.get("crease_edge") or ob.data.attributes.new("crease_edge", 'FLOAT', 'EDGE')
    attr.data.foreach_set("value", creases)
    t0 = tri_count(ob)
    sub = ob.modifiers.new('sub', 'SUBSURF'); lv = 2 if t0 < 8000 else 1; sub.levels = lv; sub.render_levels = lv
    sub.subdivision_type = 'CATMULL_CLARK'; sub.uv_smooth = 'PRESERVE_BOUNDARIES'
    bpy.ops.object.modifier_apply(modifier=sub.name)
    print(f"  [{key}] Catmull-Clark x{lv}, crease {crease} on edges of {deg:.0f} deg and more: {t0} -> {tri_count(ob)} tris", flush=True)

def decimate(ob, target, protect=None):
    t0 = tri_count(ob)
    if t0 > target * 1.08:
        dm = ob.modifiers.new('dec', 'DECIMATE'); dm.use_collapse_triangulate = True; dm.delimit = {'UV'}
        if protect:
            vg = ob.vertex_groups.new(name="fp_collapse")
            for v in ob.data.vertices:
                wv = protect(v.co); vg.add([v.index], (0.05 if wv else 1.0) if isinstance(wv, bool) else float(wv), 'REPLACE')
            dm.vertex_group = "fp_collapse"; dm.vertex_group_factor = 1.0
        dm.ratio = target / float(t0)
        bpy.ops.object.modifier_apply(modifier=dm.name)
    tm = ob.modifiers.new('tri', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier=tm.name)
    return t0

def taubin(bm, keep=None):
    """Six volume-keeping passes on the smooth, curved vertices (all faces round one within 58 degrees)."""
    cos_curve = math.cos(math.radians(58.0)); smooth = []
    for v in bm.verts:
        if v.is_boundary or len(v.link_faces) < 3: continue
        if keep is not None and keep[v.index]: continue
        n0 = v.link_faces[0].normal
        if all(n0.dot(f.normal) >= cos_curve for f in v.link_faces[1:]): smooth.append(v)
    for lam in (0.36, -0.34, 0.32, -0.30, 0.26, -0.24):
        new = {}
        for v in smooth:
            nb = [e.other_vert(v).co for e in v.link_edges]
            if nb: new[v.index] = v.co + (sum(nb, Vector((0.0, 0.0, 0.0))) / float(len(nb)) - v.co) * lam
        for v in smooth:
            if v.index in new: v.co = new[v.index]
    bm.normal_update()

def split_normals(bm):
    """Area-weighted normals, split at 62 degrees: per (face, vertex), in Blender space."""
    cos_split = math.cos(math.radians(62.0))
    areas = [max(1e-10, f.calc_area()) for f in bm.faces]; fn = [f.normal.copy() for f in bm.faces]
    out = {}
    for f in bm.faces:
        n0 = fn[f.index]
        for l in f.loops:
            acc = Vector((0.0, 0.0, 0.0))
            for f2 in l.vert.link_faces:
                if n0.dot(fn[f2.index]) >= cos_split: acc += fn[f2.index] * areas[f2.index]
            out[(f.index, l.vert.index)] = (acc if acc.length_squared > 1e-14 else n0).normalized()
    return out, fn

def bisect(bm, faces, co, no):
    faces = [f for f in faces if f.is_valid]
    if not faces: return
    geom = list({v for f in faces for v in f.verts} | {e for f in faces for e in f.edges} | set(faces))
    bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-7, plane_co=co, plane_no=no, clear_inner=False, clear_outer=False)

def part_mesh(bm, layer, pid, caps, uvl_name, key, pname):
    """A copy of the mesh with only this part's faces, its cuts closed: caps = [(point on plane, outward normal)]."""
    bp = bm.copy(); lay = bp.faces.layers.int[layer]
    bmesh.ops.delete(bp, geom=[f for f in bp.faces if f[lay] != pid], context='FACES')
    uvl = bp.loops.layers.uv.get(uvl_name) if uvl_name else None
    made = 0
    for co, no in caps:
        n = no.normalized(); tol = 2e-5
        es = [e for e in bp.edges if e.is_boundary and all(abs((v.co - co).dot(n)) < tol for v in e.verts)]
        if len(es) < 3: continue
        uv0 = None
        if uvl:
            for l in es[0].link_loops: uv0 = l[uvl].uv.copy(); break
        try:
            r = bmesh.ops.triangle_fill(bp, use_beauty=True, use_dissolve=False, edges=es, normal=n)
        except Exception as ex:
            print(f"  [{key}/{pname}] cap not made ({ex})", flush=True); continue
        for f in [g for g in r['geom'] if isinstance(g, bmesh.types.BMFace)]:
            if f.normal.dot(n) < 0: f.normal_flip()
            if uvl and uv0 is not None:
                for l in f.loops: l[uvl].uv = uv0
            made += 1
    def on_cut(e): return any(all(abs((v.co - co).dot(no.normalized())) < 2e-5 for v in e.verts) for co, no in caps)
    rest = [e for e in bp.edges if e.is_boundary and on_cut(e)]
    if rest:
        mid = sum((v.co for e in rest for v in e.verts), Vector((0, 0, 0))) / (2.0 * len(rest))
        inside = sum((f.calc_center_median() for f in bp.faces), Vector((0, 0, 0))) / max(1, len(bp.faces))
        r = bmesh.ops.holes_fill(bp, edges=rest, sides=0)
        for f in r['faces']:
            if f.normal.dot(mid - inside) < 0: f.normal_flip()
            if uvl:
                uv0 = next((l[uvl].uv.copy() for v in f.verts for l in v.link_loops if l.face is not f), None)
                if uv0 is not None:
                    for l in f.loops: l[uvl].uv = uv0
            made += 1
    bmesh.ops.triangulate(bp, faces=bp.faces[:])
    bp.normal_update()
    bp.verts.index_update(); bp.faces.index_update(); bp.verts.ensure_lookup_table(); bp.faces.ensure_lookup_table()
    left = sum(1 for e in bp.edges if e.is_boundary); cut = sum(1 for e in bp.edges if e.is_boundary and on_cut(e))
    per = [sum(1 for e in bp.edges if e.is_boundary and all(abs((v.co - co).dot(no.normalized())) < 2e-5 for v in e.verts)) for co, no in caps]
    print(f"  [{key}/{pname}] {len(bp.faces)} tris, {made} cap faces, open edges left: {cut} on the cuts {per if cut else ''}, {left - cut} the source's own", flush=True)
    return bp

def part_arrays(bp, uvl_name, xf, pivot, kx=1.0):
    """Vertex / normal / uv / triangle arrays in Unity space; triangles wound to their true outward normal."""
    loop_n, face_n = split_normals(bp)
    uvl = bp.loops.layers.uv.get(uvl_name) if uvl_name else None
    P, N, UV, T, vmap = [], [], [], [], {}
    for f in bp.faces:
        idx = []
        for l in f.loops:
            co = xf(l.vert.co) - pivot; no = to_unity(loop_n[(f.index, l.vert.index)]); no.x /= kx; no.normalize()
            uv = l[uvl].uv if uvl is not None else Vector((0.0, 0.0))
            k = (l.vert.index, round(uv.x, 5), round(uv.y, 5), round(no.x, 3), round(no.y, 3), round(no.z, 3))
            vi = vmap.get(k)
            if vi is None:
                vi = len(P); vmap[k] = vi; P.append((co.x, co.y, co.z)); N.append((no.x, no.y, no.z)); UV.append((uv.x, uv.y))
            idx.append(vi)
        want = to_unity(face_n[f.index]); want.x /= kx
        for k in range(1, len(idx) - 1):
            a, b, c = idx[0], idx[k + 1], idx[k]
            tn = (Vector(P[b]) - Vector(P[a])).cross(Vector(P[c]) - Vector(P[a]))
            if tn.length_squared > 1e-14 and tn.dot(want) < 0.0: b, c = c, b
            T.append((a, b, c))
    return dict(P=P, N=N, UV=UV, T=T, pivot=pivot)

def write_bin(path, parts):
    """'GPMG', int32 parts; per part: uint8 name length, name, 3f pivot, int32 nv, int32 nt, nv x 3f, nv x 3f, nv x 2f, nt x 3i."""
    with open(path, 'wb') as bf:
        bf.write(b'GPMG'); bf.write(struct.pack('<i', len(parts)))
        for name, d in parts:
            nb = name.encode('ascii'); bf.write(struct.pack('<B', len(nb)) + nb)
            bf.write(struct.pack('<3f', *d['pivot'])); bf.write(struct.pack('<2i', len(d['P']), len(d['T'])))
            bf.write(np.asarray(d['P'], dtype='<f4').reshape((-1, 3)).tobytes()); bf.write(np.asarray(d['N'], dtype='<f4').reshape((-1, 3)).tobytes())
            bf.write(np.asarray(d['UV'], dtype='<f4').reshape((-1, 2)).tobytes()); bf.write(np.asarray(d['T'], dtype='<i4').reshape((-1, 3)).tobytes())

def write_zones(key, pieces, uvl_name):
    """UV triangles and what each is made of (0 steel, 1 furniture, 2 to be blanked), for the weathering."""
    uv, zone = [], []
    for bp, fn in pieces:
        uvl = bp.loops.layers.uv.get(uvl_name) if uvl_name else None
        if uvl is None: continue
        for f in bp.faces:
            ls = list(f.loops)
            if len(ls) != 3: continue
            uv.append([(l[uvl].uv.x, l[uvl].uv.y) for l in ls]); zone.append(fn(f.calc_center_median()))
    np.savez_compressed(os.path.join(ZONE_DIR, key + ".npz"), uv=np.asarray(uv, dtype=np.float32), zone=np.asarray(zone, dtype=np.uint8))
    z = np.asarray(zone); print(f"  [{key}] zones: {len(z)} triangles, furniture {int((z == 1).sum())}, blanked {int((z == 2).sum())}", flush=True)

def line_hits(A, o, axis):
    """Where the line through o along an axis (0 x, 1 y, 2 z) crosses the triangles A (n x 3 x 3): its coordinates, sorted."""
    u, v = [i for i in range(3) if i != axis]
    a, b, c = A[:, 0], A[:, 1], A[:, 2]
    d = (b[:, v] - c[:, v]) * (a[:, u] - c[:, u]) + (c[:, u] - b[:, u]) * (a[:, v] - c[:, v])
    ok = np.abs(d) > 1e-14; d = np.where(ok, d, 1.0)
    w0 = ((b[:, v] - c[:, v]) * (o[u] - c[:, u]) + (c[:, u] - b[:, u]) * (o[v] - c[:, v])) / d
    w1 = ((c[:, v] - a[:, v]) * (o[u] - c[:, u]) + (a[:, u] - c[:, u]) * (o[v] - c[:, v])) / d
    w2 = 1.0 - w0 - w1; m = ok & (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
    return np.sort(w0[m] * a[m, axis] + w1[m] * b[m, axis] + w2[m] * c[m, axis])

def measure_sights(A, rz0, rz1, fz):
    """The line of the open sights, off the finished body (game space, triangles n x 3 x 3).
    The rear sight is looked through along the bore, as the eye does: the heights that are clear on the centre line and
    to the sides give an open notch (its bottom, its shoulders) or an aperture (a clear hole with a ring over it).
    The front post is what stands highest on the centre line under that line. The generated models put their posts
    2-9 mm under their own rear sights (a real AK's line of sight runs about level with its bore): the game stands a
    steel post on the model's, its tip level with the notch's shoulders or the middle of the aperture."""
    zlo, zhi, ytop = A[:, :, 2].min(axis=1), A[:, :, 2].max(axis=1), A[:, :, 1].max(axis=1)
    R = A[(zhi > rz0 - 0.02) & (zlo < rz1 + 0.02) & (ytop > BORE_Y + 0.030)]
    ys = np.arange(BORE_Y + 0.035, BORE_Y + 0.140, 0.00025)                            # (an AR's sights stand 70-90 mm over its bore, the FAMAS's 70 in its handle)
    def clear(x): return np.array([line_hits(R, (x, y, 0.0), 2).size == 0 for y in ys])
    def open_above(c):                                                                   # the height above which all is clear
        b = np.where(~c)[0]; return float(ys[min(b[-1] + 1, len(ys) - 1)]) if b.size else float(ys[0])
    c0 = clear(0.0); top0 = open_above(c0); aperture = None
    i = 0
    while i < len(ys):                                                                   # a clear run with a thin ring over it
        if c0[i]:
            j = i
            while j + 1 < len(ys) and c0[j + 1]: j += 1
            if j + 1 < len(ys):
                k = j + 1
                while k + 1 < len(ys) and not c0[k + 1]: k += 1
                if (j - i + 1) * 0.00025 >= 0.0015 and (k - j) * 0.00025 <= 0.004 and i > 0: aperture = (float(ys[i]), float(ys[j]))
            i = j + 1
        else: i += 1
    if aperture:
        sight_y = (aperture[0] + aperture[1]) * 0.5; bottom = aperture[0]; zs = line_hits(R, (0.0, aperture[1] + 0.0006, 0.0), 2)
    else:
        bottom = top0; sides = sorted(open_above(clear(x)) for x in (-0.005, -0.004, -0.003, 0.003, 0.004, 0.005))
        sight_y = (sides[2] + sides[3]) * 0.5
        if sight_y - bottom < 0.0004 or sight_y - bottom > 0.006: sight_y = bottom
        zs = np.concatenate([line_hits(R, (x, max(bottom, sight_y - 0.0006), 0.0), 2) for x in (-0.004, 0.004)])
    sight_z = float(zs.mean()) if zs.size else (rz0 + rz1) * 0.5
    F = A[(zhi > fz - 0.045) & (zlo < fz + 0.045) & (ytop > BORE_Y + 0.030)]
    tops = []
    for z in np.arange(fz - 0.035, fz + 0.0351, 0.001):
        h = line_hits(F, (0.0, 0.0, z), 1); h = h[(h > BORE_Y + 0.030) & (h <= sight_y + 0.0015)]
        if h.size: tops.append((float(h[-1]), float(z)))
    if tops:
        post_y = max(t[0] for t in tops); near = [t[1] for t in tops if t[0] > post_y - 0.0025]; post_z = float(np.mean(near))
    else: post_y, post_z = sight_y - 0.004, fz
    return dict(sight=[0.0, round(sight_y, 4), round(sight_z, 4)], aperture=bool(aperture), rearOpeningBottomY=round(bottom, 4),
                frontTipModel=[0.0, round(post_y, 4), round(post_z, 4)], frontSight=[0.0, round(sight_y, 4), round(post_z, 4)],
                frontPost=[round(post_z, 4), round(post_y - 0.003, 4), round(sight_y, 4)])

def measure_grip(A):
    """The pistol grip where the fingers lie (game space): its middle at 60 mm under the trigger line, its rake, half its
    depth (across its rake) and half its width - what the firing hand is wrapped round."""
    G = A[(A[:, :, 1].min(axis=1) < -0.03) & (A[:, :, 2].max(axis=1) > -0.09) & (A[:, :, 2].min(axis=1) < 0.05)]
    # (an AR's lower receiver hangs 20-40 mm lower than an AK's: its grip is read under the trigger guard, 50 and 75 mm
    #  down; a grip too short for that - the FAMAS's - at the AK's 30 and 55. The middle is given at 60 mm down either way)
    def levels(ya, yb):
        out = []
        for y0 in (ya, yb):
            z = np.zeros(0)
            for xo in (0.0, 0.002, -0.002, 0.004, -0.004):   # (a seam on the centre line lets the ray through: a hair to the side)
                z = line_hits(G, (xo, y0, 0.0), 2); z = z[(z > -0.110) & (z < 0.036)]
                if z.size >= 2: break
            if z.size < 2: return None
            zc = float((z[0] + z[-1]) * 0.5); x = line_hits(G, (0.0, y0, zc), 0)
            out.append((zc, float(z[-1] - z[0]), float((x[-1] - x[0]) * 0.5) if x.size >= 2 else 0.013))
        return out
    ya, yb = -0.050, -0.075; out = levels(ya, yb)
    if out is None: ya, yb = -0.030, -0.055; out = levels(ya, yb)
    if out is None: print("    (grip: none met: the defaults)", flush=True); return dict(grip=[0.0015, 16.0, 0.020, 0.013], handguardAt=[0.0335, 0.015])
    rake = math.degrees(math.atan2(out[0][0] - out[1][0], ya - yb)); c = math.cos(math.radians(rake))
    zc = out[0][0] + (out[1][0] - out[0][0]) * ((-0.060 - ya) / (yb - ya))
    # the lower handguard under the support hand (z 0.32-0.34): its bottom on the centre line, half its width at 53 mm up
    H = A[(A[:, :, 2].max(axis=1) > 0.30) & (A[:, :, 2].min(axis=1) < 0.36)]; hb, hw = [], []
    for z in (0.32, 0.33, 0.34):
        y = line_hits(H, (0.0, 0.0, z), 1); y = y[y > 0.0]
        x = line_hits(H, (0.0, 0.053, z), 0)
        if y.size: hb.append(float(y[0]))
        if x.size >= 2: hw.append(float(max(-x[0], x[-1])))
    hand = [round(float(np.median(hb)), 4) if hb else 0.0335, round(float(np.median(hw)), 4) if hw else 0.015]
    return dict(grip=[round(zc, 4), round(rake, 1), round((out[0][1] + out[1][1]) * 0.25 * c, 4), round((out[0][2] + out[1][2]) * 0.5, 4)], handguardAt=hand)

def r4(v): return [round(float(v[0]), 4), round(float(v[1]), 4), round(float(v[2]), 4)]

# ---------------------------------------------------------------- the rifles
def build_rifle(sp):
    key = sp["key"]; print(f"\n[nato] === {key} ({sp['src']}) ===", flush=True)
    ob = import_join(os.path.join(SRC_DIR, sp["src"]))
    export_textures(ob, key)
    fr = Frame(ob); raw_tris = tri_count(ob)
    print(f"  [{key}] source: {raw_tris} tris, {fr.size.x:.3f} x {fr.size.y:.3f} x {fr.size.z:.3f} units, picture 1600 x {fr.H}", flush=True)
    # the first-person zone (rear sight, receiver top, 10 cm from the eye) gives up the fewest triangles
    # and the magazine keeps a share of its own (13 Dec 2026: left to the free rate it came out at 272-616 triangles on the
    # M4, the FAMAS and the G36K - a faceted box in the reload and from the third person): weight 0.3 inside its outline
    # (1.0 - none - on the HK437 and the FAMAS: at 0.3 their magazines took 6-10 thousand, at 0.7 still 5-9, and their
    #  bodies went faceted; theirs stay as the free rate leaves them, 1.6 and 0.6 thousand)
    rb0 = sp["rb"] if isinstance(sp["rb"], (tuple, list)) else (0, sp["rb"], 1600, sp["rb"])
    mx0 = fr.x(min(sp["mag_f"][0], sp["mag_f"][2]) - 12); mx1 = fr.x(max(sp["mag_r"][0], sp["mag_r"][2]) + 12); mz1 = fr.z(min(rb0[1], rb0[3]) - 10)
    def dec_weight(c):
        if 0.40 <= (c.x - fr.mn.x) / fr.size.x <= 0.80 and c.z > fr.ctr.z: return 0.05
        if mx0 <= c.x <= mx1 and c.z < mz1: return sp.get("magw", 0.30)
        return 1.0
    # (15 Dec 2026, DEFECTS 315) The top of the gun and its sights are never Taubin-smoothed, whether the gun is built in tiers or
    # not: on the guns without tiers the six passes had run over the rail teeth and the sight posts too. On a coarse source the
    # Catmull-Clark creases the machined corners there (68 deg and more: rail teeth, the receiver's edges) at 0.9, not the soft
    # 0.35 - a ring of 8-16 sides (22-45 deg between faces) is under 68 and still comes out round.
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import tier_decimate as TD
    meta0 = json.load(open(os.path.join(OUT_DIR, key + ".json")))
    rs0 = meta0.get("sight") or meta0.get("rearSight");   # (the eye's anchor: rearSight is re-measured each build)
    fs0 = meta0["frontSight"]; kx0 = meta0.get("lateralScale", 1.0)
    sc0 = sp["length"] / fr.size.x; xt0 = fr.x(sp["trig"])
    def classes(o):
        co = TD.coords(o)
        m = (co[:, 0] >= fr.mn.x + fr.size.x * 0.005) & (co[:, 0] <= fr.mn.x + fr.size.x * 0.05)
        b0 = (co[m, 2].min() + co[m, 2].max()) * 0.5
        U = np.stack([(co[:, 1] - fr.ctr.y) * sc0 * kx0, (co[:, 2] - b0) * sc0 + BORE_Y, (xt0 - co[:, 0]) * sc0 + TRIGGER_Z], 1)
        c = TD.unity_classes(U, rs0, fs0)
        mag = (co[:, 0] >= mx0) & (co[:, 0] <= mx1) & (co[:, 2] < mz1); c = np.where((c == 0) & mag, 3, c)
        return c
    if raw_tris < 18000: soft_subsurf(ob, key, sp.get("crease", 0.35), sp.get("crease_deg", 68.0), zone=lambda: (classes(ob) == 1) | (classes(ob) == 2))
    if sp.get("tiers"):                     # (14 Dec 2026) budgets per zone, the sights and the top kept: tier_decimate.py
        TD.run(ob, key, classes, sp["tiers"])
    else:
        decimate(ob, sp["tris"], dec_weight)
    cl = classes(ob); keep = (cl == 1) | (cl == 2)

    bm = bmesh.new(); bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
    taubin(bm, keep)

    # ---- where it goes in the game's weapon space
    sc = sp["length"] / fr.size.x
    mz = [v.co.z for v in bm.verts if fr.mn.x + fr.size.x * 0.005 <= v.co.x <= fr.mn.x + fr.size.x * 0.05]
    bore = (min(mz) + max(mz)) * 0.5
    # the receiver's two flat walls: rays from each side onto its lower half (under the cover, over the bottom line);
    # the median hit is the wall - what stands on it (handle, selector, side rail) is the lesser part of that area
    bvh = BVHTree.FromBMesh(bm); hits = {1: [], -1: []}
    rbp = sp["rb"] if isinstance(sp["rb"], (tuple, list)) else (0, sp["rb"], 1600, sp["rb"])
    rb_px = max(rbp[1], rbp[3])                                                 # (the well's lowest point: what the AK code called rb)
    z_lo, z_hi = fr.z(rb_px) + 0.004 / sc, bore - 0.004 / sc
    for i in range(40):
        for j in range(8):
            px = fr.x(sp["trig"] - 150) + (fr.x(sp["trig"] + 60) - fr.x(sp["trig"] - 150)) * (i + 0.5) / 40.0; pz = z_lo + (z_hi - z_lo) * (j + 0.5) / 8.0
            for sgn in (1, -1):
                h = bvh.ray_cast(Vector((px, sgn * 2.0, pz)), Vector((0, -sgn, 0)))
                if h[0] is not None: hits[sgn].append(h[0].y)
    pr = [float(np.percentile(hits[1], q)) for q in (5, 25, 50, 75, 95)]; pl = [float(np.percentile(hits[-1], q)) for q in (95, 75, 50, 25, 5)]
    wr, wl = pr[1], pl[1]                                                       # (the quarter nearest the middle: a side rail or the selector may cover half a wall)
    cy = (wr + wl) * 0.5                                                        # the receiver's own middle
    print(f"  [{key}] wall hits, mm from the middle at 5/25/50/75/95 %: right " + " ".join(f"{(q - cy) * sc * 1000:.1f}" for q in pr) + "; left " + " ".join(f"{(cy - q) * sc * 1000:.1f}" for q in pl), flush=True)
    half = (wr - wl) * 0.5
    kx = max(0.60, min(1.0, sp.get("width", 0.033) * 0.5 / (half * sc)))       # across: the receiver to its real 33 mm (a generated model is fat)
    x_trig = fr.x(sp["trig"])
    def xf(c): return Vector(((c.y - cy) * sc * kx, (c.z - bore) * sc + BORE_Y, (x_trig - c.x) * sc + TRIGGER_Z))
    def hy(y_unity): return bore + (y_unity - BORE_Y) / sc                       # a height in the game -> raw model
    print(f"  [{key}] scale {sc:.4f}, bore at raw z {bore:.4f}, receiver middle y {cy:.4f}, half width {half * sc * 1000:.1f} mm as modelled, x {kx:.3f} across -> {half * sc * kx * 1000:.1f} mm", flush=True)

    # ---- the cuts (raw model space), each on a plane, so its loop can be closed
    z_rb = fr.z(rb_px); x_st = fr.x(sp["stock"])
    pA, pB = fr.p(rbp[0], rbp[1]), fr.p(rbp[2], rbp[3])
    dA = (pB - pA).normalized(); n_rb = Vector((dA.z, 0.0, -dA.x))
    if n_rb.z > 0: n_rb = -n_rb                                                 # (pointing down, into the magazine)
    def below_rb(c, tol=0.0): return (c - pA).dot(n_rb) > -tol
    r1, r2 = fr.p(sp["mag_r"][0], sp["mag_r"][1]), fr.p(sp["mag_r"][2], sp["mag_r"][3])
    f1, f2 = fr.p(sp["mag_f"][0], sp["mag_f"][1]), fr.p(sp["mag_f"][2], sp["mag_f"][3])
    def side_normal(a, b, toward):                       # the plane through a, b (and across the gun), its normal toward a point
        d = (b - a).normalized(); n = Vector((d.z, 0.0, -d.x))
        return n if (toward - a).dot(n) > 0 else -n
    mid = (r1 + f1) * 0.5 + Vector((0, 0, -0.1))
    n_r, n_f = side_normal(r1, r2, mid), side_normal(f1, f2, mid)
    def in_mag(c): return below_rb(c) and (c - r1).dot(n_r) > 0 and (c - f1).dot(n_f) > 0 and c.x < x_st
    z_heel, x_heel = fr.z(rb_px + 45), fr.x(sp["grip"])       # (the stock meets the receiver above this; the grip's heel is below it)
    def in_stock(c): return c.x > x_st and (c.z > z_heel or c.x > x_heel)
    hside = sp.get("hside", "R") if sp.get("handle") else None
    hd = sp.get("handle") or (0, 0, 0.0, 0.0)
    hx0, hx1 = fr.x(hd[0]), fr.x(hd[1]); hz0, hz1 = hy(BORE_Y + hd[2]), hy(BORE_Y + hd[3])
    y_wall = cy + half + 0.0008 / sc if hside != "L" else cy - half - 0.0008 / sc       # 0.8 mm outside the wall the handle is on
    def in_handle(c):
        if hside is None: return False
        if not (hx0 <= c.x <= hx1 and hz0 <= c.z <= hz1): return False
        return c.y > y_wall if hside == "R" else c.y < y_wall if hside == "L" else True

    def cen(f): return f.calc_center_median()
    bisect(bm, [f for f in bm.faces if cen(f).z > z_heel], Vector((x_st, 0, 0)), Vector((1, 0, 0)))
    bisect(bm, [f for f in bm.faces if min(fr.x(sp["mag_f"][2]), f1.x) - 0.05 <= cen(f).x <= r1.x + 0.03], pA, n_rb)
    bisect(bm, [f for f in bm.faces if below_rb(cen(f), 1e-4) and abs((cen(f) - r1).dot(n_r)) < 0.06], r1, n_r)
    bisect(bm, [f for f in bm.faces if below_rb(cen(f), 1e-4) and abs((cen(f) - f1).dot(n_f)) < 0.06], f1, n_f)
    # what stands out of the right wall, by centimetre along the gun (to see the charging handle and the selector)
    prot = {}
    for v in bm.verts:
        if v.co.y > y_wall and fr.x(840) <= v.co.x <= fr.x(1180) and v.co.z > z_rb:
            b = int(math.floor(((x_trig - v.co.x) * sc + TRIGGER_Z) / 0.01)); e = prot.setdefault(b, [0.0, 9.0, -9.0])
            e[0] = max(e[0], (v.co.y - cy - half) * sc * kx); e[1] = min(e[1], (v.co.z - bore) * sc); e[2] = max(e[2], (v.co.z - bore) * sc)
    print(f"  [{key}] out of the right wall (game z in cm: mm out, mm above the bore from..to): " +
          " ".join(f"{b}:{e[0] * 1000:.0f}({e[1] * 1000:.0f}..{e[2] * 1000:.0f})" for b, e in sorted(prot.items())), flush=True)
    def near_handle(f):
        c = cen(f); return hx0 - 0.02 <= c.x <= hx1 + 0.02 and hz0 - 0.02 <= c.z <= hz1 + 0.02
    def handle_side(c): return c.y > y_wall if hside == "R" else c.y < y_wall if hside == "L" else True
    if hside in ("R", "L"):
        bisect(bm, [f for f in bm.faces if near_handle(f) and ((cen(f).y > cy) == (hside == "R"))], Vector((0, y_wall, 0)), Vector((0, 1, 0)))
    if hside:
        for co, no in ((Vector((hx0, 0, 0)), Vector((1, 0, 0))), (Vector((hx1, 0, 0)), Vector((1, 0, 0))), (Vector((0, 0, hz0)), Vector((0, 0, 1))), (Vector((0, 0, hz1)), Vector((0, 0, 1)))):
            bisect(bm, [f for f in bm.faces if handle_side(cen(f)) and near_handle(f)], co, no)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
    bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table(); bm.faces.index_update(); bm.verts.index_update()

    lay = bm.faces.layers.int.new("part"); BODY, MAG, BOLT, STOCK = 0, 1, 2, 3
    for f in bm.faces:
        c = cen(f)
        f[lay] = STOCK if in_stock(c) else MAG if in_mag(c) else BOLT if in_handle(c) else BODY
    uvn = bm.loops.layers.uv.active.name if bm.loops.layers.uv.active else None
    X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
    WY = Y if hside != "L" else -Y
    hb_caps = [(Vector((hx0, 0, 0)), X), (Vector((hx1, 0, 0)), -X), (Vector((0, 0, hz0)), Z), (Vector((0, 0, hz1)), -Z)] if hside else []
    if hside in ("R", "L"): hb_caps = [(Vector((0, y_wall, 0)), WY)] + hb_caps
    bps = {
        'body': part_mesh(bm, "part", BODY, [(Vector((x_st, 0, 0)), X), (pA, n_rb), (r1, n_r), (f1, n_f)] + hb_caps, uvn, key, 'body'),
        'mag': part_mesh(bm, "part", MAG, [(pA, -n_rb), (r1, -n_r), (f1, -n_f)], uvn, key, 'mag'),
        'bolt': part_mesh(bm, "part", BOLT, [(co, -no) for co, no in hb_caps], uvn, key, 'bolt'),
        'stock_factory': part_mesh(bm, "part", STOCK, [(Vector((x_st, 0, 0)), -X)], uvn, key, 'stock_factory'),
    }
    def box(bp):
        ps = [xf(v.co) for v in bp.verts]
        if not ps: return None
        return Vector((min(p.x for p in ps), min(p.y for p in ps), min(p.z for p in ps))), Vector((max(p.x for p in ps), max(p.y for p in ps), max(p.z for p in ps)))
    bb = {k: box(v) for k, v in bps.items()}
    # the pivots: the magazine about the top middle of its mouth, the bolt about its own middle, the stock about the mount
    z_cut = xf(Vector((x_st, 0, 0))).z
    rear = [xf(v.co) for v in bps['body'].verts if abs(v.co.x - x_st) < 2e-5 and v.co.z > z_heel]
    mount = Vector((0.0, (min(p.y for p in rear) + max(p.y for p in rear)) * 0.5 if rear else BORE_Y - 0.01, z_cut))
    rear_h = (max(p.y for p in rear) - min(p.y for p in rear)) if rear else 0.04
    mag_p = Vector(((bb['mag'][0].x + bb['mag'][1].x) * 0.5, bb['mag'][1].y, (xf(r1).z + xf(f1).z) * 0.5)) if bb['mag'] else Vector((0, 0.02, 0.15))
    bolt_p = (bb['bolt'][0] + bb['bolt'][1]) * 0.5 if bb['bolt'] else Vector((half * sc * kx + 0.006, BORE_Y + 0.012, 0.14))
    pivots = {'body': Vector((0, 0, 0)), 'mag': mag_p, 'bolt': Vector((0.0, bolt_p.y, bolt_p.z)), 'stock_factory': mount}
    parts = [(n, part_arrays(bps[n], uvn, xf, pivots[n], kx)) for n in ('body', 'mag', 'bolt', 'stock_factory')]
    write_bin(os.path.join(OUT_DIR, f"{key}.bin"), parts)
    counts = {n: len(d['T']) for n, d in parts}
    rb_y = xf(Vector((0, 0, z_rb))).y; hz0g, hz1g = xf(Vector((fr.x(sp["hg"][1]), 0, 0))).z, xf(Vector((fr.x(sp["hg"][0]), 0, 0))).z
    def body_zone(c):
        g = xf(c)
        if g.y < rb_y - 0.003 and z_cut - 0.03 < g.z < TRIGGER_Z - 0.016: return 1            # the pistol grip
        return 1 if hz0g <= g.z <= hz1g and abs(g.y - BORE_Y) < 0.060 else 0                  # the handguard, upper and lower
    write_zones(key, [(bps['body'], body_zone), (bps['mag'], lambda c: 1), (bps['bolt'], lambda c: 0), (bps['stock_factory'], lambda c: 1)], uvn)

    # ---- measured off the finished body (game space): sights, handguard, muzzle
    B = np.asarray([tuple(xf(v.co)) for v in bps['body'].verts], dtype=np.float64)
    z_max = float(B[:, 2].max()); z_butt = float(bb['stock_factory'][0].z) if bb['stock_factory'] else z_cut - 0.23
    def top(z0, z1, xw=0.003):
        m = (B[:, 2] >= z0) & (B[:, 2] <= z1) & (np.abs(B[:, 0]) < xw)
        return (float(B[m, 1].max()), float(B[m][B[m, 1].argmax(), 2])) if m.any() else (BORE_Y + 0.04, (z0 + z1) * 0.5)
    front_y, front_z = top(z_max - 0.30, z_max - 0.10)                       # the front post: the highest thing on the centre line near the muzzle
    # the top line every centimetre from the receiver's rear to the front sight, on the centre line and 6 mm off it
    prof = []
    for zc in np.arange(z_cut + 0.005, front_z, 0.01):
        m = (np.abs(B[:, 2] - zc) < 0.005)
        c = B[m & (np.abs(B[:, 0]) < 0.0025), 1]; s = B[m & (np.abs(np.abs(B[:, 0]) - 0.006) < 0.0025), 1]
        prof.append((float(zc), float(c.max()) if c.size else -1.0, float(s.max()) if s.size else -1.0))
    # the rear sight: the highest point of the top line between the receiver cover and the handguard
    rz0, rz1 = xf(Vector((fr.x(sp["rear"][1]), 0, 0))).z, xf(Vector((fr.x(sp["rear"][0]), 0, 0))).z
    rear_cands = [p for p in prof if rz0 <= p[0] <= rz1 and p[1] > 0]
    rs = max(rear_cands, key=lambda p: max(p[1], p[2])) if rear_cands else (0.25, front_y, front_y)
    cover = [p[1] for p in prof if z_cut + 0.02 <= p[0] <= 0.12 and p[1] > 0 and not rz0 - 0.01 <= p[0] <= rz1 + 0.01]
    cover_y = float(np.median(cover)) if cover else BORE_Y + 0.045
    def band(z0, z1):
        m = (B[:, 2] >= z0) & (B[:, 2] <= z1)
        return (float(B[m, 1].min()), float(B[m, 1].max()), float(np.abs(B[m, 0]).max())) if m.any() else (0.0, 0.1, 0.02)
    hg_lo, hg_hi, hg_half = band(0.29, 0.35)
    lowm = (B[:, 2] >= 0.29) & (B[:, 2] <= 0.35) & (B[:, 1] < BORE_Y - 0.005)
    hg_half_low = float(np.percentile(np.abs(B[lowm, 0]), 98)) if lowm.any() else hg_half
    grip_m = (B[:, 2] >= -0.03) & (B[:, 2] <= 0.045) & (B[:, 1] < 0.0)
    grip_bottom = float(B[grip_m, 1].min()) if grip_m.any() else -0.083
    info = dict(
        key=key, name=sp["name"], length=round(z_max - z_butt, 4), zMin=round(z_butt, 4), zMax=round(z_max, 4), boreY=BORE_Y,
        tris=counts, totalTris=sum(counts.values()), sourceTris=raw_tris, lateralScale=round(kx, 4), halfWidth=round(half * sc * kx, 4),
        muzzle=[0.0, BORE_Y, round(z_max, 4)], eject=[round(half * sc * kx + 0.004, 4), round(BORE_Y + 0.020, 4), round(bolt_p.z, 4)],
        rearSight=[0.0, round(max(rs[1], rs[2]), 4), round(rs[0], 4)],
        rearNotchY=round(rs[1], 4), rearEarsY=round(rs[2], 4), rearZ=[round(rz0, 4), round(rz1, 4)], coverTopY=round(cover_y, 4), handguardZ=[round(hz0g, 4), round(hz1g, 4)],
        stockMount=r4(mount), stockMountHeight=round(rear_h, 4), receiverBottomY=round(xf(Vector((0, 0, z_rb))).y, 4), buttZ=round(z_butt, 4),
        magPivot=r4(mag_p), magRear=[0.0, round(xf(r1).y, 4), round(xf(r1).z, 4)], magFront=[0.0, round(xf(f1).y, 4), round(xf(f1).z, 4)],
        magBottom=r4(Vector(((bb['mag'][0].x + bb['mag'][1].x) * 0.5, bb['mag'][0].y, (bb['mag'][0].z + bb['mag'][1].z) * 0.5))) if bb['mag'] else [0, -0.2, 0.2],
        boltPos=r4(pivots['bolt']), boltHandle=r4(Vector((bb['bolt'][1].x - 0.003, bolt_p.y, bolt_p.z))) if bb['bolt'] else r4(bolt_p),
        boltOut=round((bb['bolt'][1].x - half * sc * kx) if bb['bolt'] else 0.0, 4),
        handguardBottomY=round(hg_lo, 4), handguardTopY=round(hg_hi, 4), handguardHalf=round(hg_half_low, 4),
        gripL=[-0.03, 0.04, 0.32], gripBottomY=round(grip_bottom, 4),
        topLine=[[round(p[0], 3), round(p[1], 4), round(p[2], 4)] for p in prof],
    )
    bd = parts[0][1]; Atri = (np.asarray(bd['P'], dtype=np.float64) + np.asarray(tuple(bd['pivot']), dtype=np.float64))[np.asarray(bd['T'], dtype=np.int64)]
    info.update(measure_sights(Atri, rz0, rz1, front_z)); info.update(measure_grip(Atri))
    print(f"  [{key}] sights: rear {'aperture' if info['aperture'] else 'notch'} at {info['sight']}, opening from y {info['rearOpeningBottomY']}; the model's post {info['frontTipModel']}; post stood to {info['frontPost']}", flush=True)
    with open(os.path.join(OUT_DIR, f"{key}.json"), 'w') as jf: json.dump(info, jf, indent=1)
    print(f"[nato] EXPORTED {key}: {info['length']:.3f} m, z {z_butt:.3f}..{z_max:.3f}, tris {counts} = {info['totalTris']}; mount {r4(mount)} ({rear_h * 1000:.0f} mm tall); "
          f"front post y {front_y:.4f} z {front_z:.3f}; rear sight z {rs[0]:.3f} centre {rs[1]:.4f} ears {rs[2]:.4f}; cover top {cover_y:.4f}; "
          f"handguard y {hg_lo:.3f}..{hg_hi:.3f} half {hg_half_low:.3f}; bolt out {info['boltOut'] * 1000:.1f} mm; grip bottom {grip_bottom:.3f}", flush=True)
    for b in bps.values(): b.free()
    bm.free()
    return info

# ---------------------------------------------------------------- the stocks
def build_stock(sp):
    key = sp["key"]; print(f"\n[nato] === stock {key} ({sp['src']}) ===", flush=True)
    ob = import_join(os.path.join(SRC_DIR, sp["src"]))
    export_textures(ob, "stock_" + key)
    fr = Frame(ob); raw_tris = tri_count(ob)
    print(f"  [{key}] source: {raw_tris} tris, {fr.size.x:.3f} x {fr.size.y:.3f} x {fr.size.z:.3f} units, picture 1600 x {fr.H}", flush=True)
    decimate(ob, sp["tris"])
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
    taubin(bm)
    x_m, z_m = fr.x(sp["mount"][0]), fr.z(sp["mount"][1])
    sc = sp["reach"] / (fr.mx.x - x_m)
    by = sorted(v.co.y for v in bm.verts if v.co.x > fr.mx.x - fr.size.x * 0.12)        # the butt: on the bore line
    cy = (by[0] + by[-1]) * 0.5
    def xf(c): return Vector(((c.y - cy) * sc, (c.z - z_m) * sc, (x_m - c.x) * sc))
    bm.faces.layers.int.new("part")
    bm.faces.index_update(); bm.verts.index_update()
    uvn = bm.loops.layers.uv.active.name if bm.loops.layers.uv.active else None
    bp = part_mesh(bm, "part", 0, [], uvn, key, 'stock')
    d = part_arrays(bp, uvn, xf, Vector((0, 0, 0)))
    write_bin(os.path.join(OUT_DIR, f"stock_{key}.bin"), [('stock', d)])
    blank = sp.get("blank")                                                                    # a maker's name moulded into the source: off
    def stock_zone(c):
        g = xf(c)
        if blank and fr.x(blank[0]) <= c.x <= fr.x(blank[1]) and fr.z(blank[3]) <= c.z <= fr.z(blank[2]): return 2
        if key == "ak12_evo": return 1 if g.z < -0.050 else 0                                 # polymer behind its steel hinge
        if key == "tactical": return 1 if g.z < -(sp["reach"] - 0.035) or g.y > 0.022 else 0  # the rubber pad and the cheek rest on the alloy
        return 0
    write_zones("stock_" + key, [(bp, stock_zone)], uvn)
    P = np.asarray(d['P'], dtype=np.float64)
    tang = P[P[:, 2] > 0.0]
    info = dict(key=key, name=sp["name"], tris=len(d['T']), sourceTris=raw_tris, reach=sp["reach"], pivot=sp["pivot"],
                min=r4(P.min(axis=0)), max=r4(P.max(axis=0)), tangLength=round(float(P[:, 2].max()), 4),
                tangHalfX=round(float(np.abs(tang[:, 0]).max()) if tang.size else 0.0, 4),
                tangY=[round(float(tang[:, 1].min()), 4), round(float(tang[:, 1].max()), 4)] if tang.size else [0, 0])
    with open(os.path.join(OUT_DIR, f"stock_{key}.json"), 'w') as jf: json.dump(info, jf, indent=1)
    print(f"[nato] EXPORTED stock {key}: {info['tris']} tris, box {info['min']} .. {info['max']}, tang {info['tangLength'] * 1000:.0f} mm into the receiver, half {info['tangHalfX'] * 1000:.0f} mm, y {info['tangY']}", flush=True)
    bp.free(); bm.free()
    return info

# ---------------------------------------------------------------- pictures of what was written (read back from the .bin)
def read_bin(path):
    out = []
    with open(path, 'rb') as f:
        assert f.read(4) == b'GPMG'; n = struct.unpack('<i', f.read(4))[0]
        for _ in range(n):
            ln = struct.unpack('<B', f.read(1))[0]; name = f.read(ln).decode('ascii'); pv = struct.unpack('<3f', f.read(12)); nv, nt = struct.unpack('<2i', f.read(8))
            P = np.frombuffer(f.read(nv * 12), dtype='<f4').reshape((nv, 3)); f.read(nv * 12); f.read(nv * 8)
            T = np.frombuffer(f.read(nt * 12), dtype='<i4').reshape((nt, 3)); out.append((name, pv, P, T))
    return out

COLORS = {'body': (0.42, 0.43, 0.45, 1), 'mag': (0.18, 0.72, 0.25, 1), 'bolt': (0.95, 0.25, 0.2, 1), 'stock_factory': (0.15, 0.45, 0.95, 1), 'stock': (0.95, 0.72, 0.12, 1), 'mark': (1, 0, 1, 1)}
def picture(name, pieces, marks=()):
    """pieces: [(part name, offset in game space, P, T)]; marks: points in game space. Left, right and top views."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene; sc.render.engine = 'BLENDER_EEVEE'
    sc.world = bpy.data.worlds.new('W'); sc.world.use_nodes = True
    sc.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.75, 0.76, 0.78, 1.0); sc.world.node_tree.nodes['Background'].inputs['Strength'].default_value = 1.2
    sun = bpy.data.objects.new('S', bpy.data.lights.new('S', 'SUN')); sun.data.energy = 2.5; sun.rotation_euler = (math.radians(55), 0, math.radians(25)); sc.collection.objects.link(sun)
    mats = {}
    def mat(n):
        if n not in mats:
            m = bpy.data.materials.new('dbg_' + n); m.use_nodes = True
            b = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED'); b.inputs['Base Color'].default_value = COLORS.get(n, COLORS['body']); b.inputs['Roughness'].default_value = 0.6
            mats[n] = m
        return mats[n]
    lo, hi = Vector((9, 9, 9)), Vector((-9, -9, -9))
    def back(p): return Vector((-p[2], p[0], p[1]))                          # game space -> Blender, as the sources lie
    for pn, off, P, T in pieces:
        if len(P) == 0: continue
        me = bpy.data.meshes.new(pn); vs = [back(Vector(p) + off) for p in P.tolist()]
        me.from_pydata(vs, [], [tuple(t) for t in T.tolist()]); me.update()
        o = bpy.data.objects.new(pn, me); o.data.materials.append(mat(pn)); sc.collection.objects.link(o)
        for v in vs:
            lo = Vector((min(lo.x, v.x), min(lo.y, v.y), min(lo.z, v.z))); hi = Vector((max(hi.x, v.x), max(hi.y, v.y), max(hi.z, v.z)))
    for mk in marks:
        me = bpy.data.meshes.new('mark'); c = back(Vector(mk)); s = 0.004
        me.from_pydata([c + Vector((0, -0.06, -s)), c + Vector((0, 0.06, -s)), c + Vector((0, 0.06, s)), c + Vector((0, -0.06, s)),
                        c + Vector((-s, -0.06, 0)), c + Vector((-s, 0.06, 0)), c + Vector((s, 0.06, 0)), c + Vector((s, -0.06, 0))], [], [(0, 1, 2, 3), (4, 5, 6, 7)]); me.update()
        o = bpy.data.objects.new('mark', me); o.data.materials.append(mat('mark')); sc.collection.objects.link(o)
    ctr = (lo + hi) * 0.5; size = hi - lo
    cd = bpy.data.cameras.new('C'); co = bpy.data.objects.new('C', cd); sc.collection.objects.link(co); sc.camera = co; cd.type = 'ORTHO'; cd.ortho_scale = size.x * 1.05
    for tag, eul, frm, hgt in (("left", (math.radians(90), 0, 0), Vector((0, -3, 0)), size.z), ("right", (math.radians(90), 0, math.radians(180)), Vector((0, 3, 0)), size.z), ("top", (0, 0, 0), Vector((0, 0, 3)), size.y)):
        co.location = ctr + frm; co.rotation_euler = eul
        sc.render.resolution_x = 1400; sc.render.resolution_y = max(160, int(1400 * hgt / size.x * 1.12) // 2 * 2)
        sc.render.filepath = os.path.join(SHOT_DIR, f"{name}_{tag}.png"); bpy.ops.render.render(write_still=True)

def pictures(manifest):
    stocks = {s["key"]: read_bin(os.path.join(OUT_DIR, f"stock_{s['key']}.bin"))[0] for s in manifest["stocks"] if os.path.exists(os.path.join(OUT_DIR, f"stock_{s['key']}.bin"))}
    for w in manifest["rifles"]:
        if ONLY and w["key"] not in ONLY and not any(k in stocks for k in ONLY): continue
        parts = read_bin(os.path.join(OUT_DIR, f"{w['key']}.bin"))
        base = [(n, Vector(pv), P, T) for n, pv, P, T in parts]
        marks = [w["muzzle"], w["frontSight"], w["sight"], w["stockMount"], w["magPivot"], w["boltHandle"], [0, BORE_Y, TRIGGER_Z]]
        if not ONLY or w["key"] in ONLY: picture(f"{w['key']}_parts", base, marks)
        m = Vector(w["stockMount"])
        for s in manifest["stocks"]:
            if s["key"] not in stocks or (ONLY and w["key"] not in ONLY and s["key"] not in ONLY): continue
            off = m + (Vector((0, w["receiverBottomY"] + 0.020 - m.y, 0.022)) if s["pivot"] else Vector((0, 0, 0)))
            n, pv, P, T = stocks[s["key"]]
            picture(f"{w['key']}_{s['key']}", [x for x in base if x[0] != 'stock_factory'] + [('stock', off, P, T)])

# ---------------------------------------------------------------- run
man_path = os.path.join(OUT_DIR, "nato_manifest.json")
manifest = json.load(open(man_path)) if os.path.exists(man_path) else {"rifles": [], "stocks": []}
def put(lst, info):
    for i, x in enumerate(lst):
        if x["key"] == info["key"]: lst[i] = info; return
    lst.append(info)
if os.environ.get("REMEASURE", "0") == "1":                # the sights measured again off the built files (no rebuild)
    for w in manifest["rifles"]:
        if ONLY and w["key"] not in ONLY: continue
        for name, pv, P, T in read_bin(os.path.join(OUT_DIR, w["key"] + ".bin")):
            if name == 'body':
                Atri = (P.astype(np.float64) + np.asarray(pv, dtype=np.float64))[T]
                w.update(measure_sights(Atri, w["rearZ"][0], w["rearZ"][1], w.get("frontTipModel", w.get("frontSight"))[2])); w.update(measure_grip(Atri))
                print(f"  [{w['key']}] grip (z at -60 mm, rake, half depth, half width): {w['grip']}; handguard under the hand (bottom y, half width at 53 mm up): {w['handguardAt']}", flush=True)
                print(f"  [{w['key']}] sights: rear {'aperture' if w['aperture'] else 'notch'} at {w['sight']}, opening from y {w['rearOpeningBottomY']}; the model's post {w['frontTipModel']}; post stood to {w['frontPost']}", flush=True)
        with open(os.path.join(OUT_DIR, w["key"] + ".json"), 'w') as jf: json.dump(w, jf, indent=1)
    with open(man_path, 'w') as mf: json.dump(manifest, mf, indent=1)
elif os.environ.get("PICTURES_ONLY", "0") != "1":
    for sp in RIFLES:
        if not ONLY or sp["key"] in ONLY: put(manifest["rifles"], build_rifle(sp))
    for sp in STOCKS:
        if not ONLY or sp["key"] in ONLY: put(manifest["stocks"], build_stock(sp))
    manifest["rifles"].sort(key=lambda w: [r["key"] for r in RIFLES].index(w["key"])); manifest["stocks"].sort(key=lambda w: [r["key"] for r in STOCKS].index(w["key"]))
    with open(man_path, 'w') as mf: json.dump(manifest, mf, indent=1)
# every patch of every mesh facing the outside: Blender's "recalculate outside" leaves 15-38 % of a scanned machine gun's
# area wound inside out (thin open islands), and drawn from both sides those show the sky like a mirror (fix_bin_winding.py)
import sys as _sys, glob as _glob
_sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fix_bin_winding
fix_bin_winding.run(sorted(_glob.glob(os.path.join(OUT_DIR, "*.bin"))), True)
# the coarse sources' sights cut off: GunCadSights.cs makes machined ones on the same anchors (cad_sight_cut.py, 14 Dec 2026)
import cad_sight_cut
cad_sight_cut.run(list(cad_sight_cut.CUTS))
import weighted_bin_normals as _wbn
for _p in sorted(_glob.glob(os.path.join(OUT_DIR, "*.bin"))):
    if ONLY and os.path.splitext(os.path.basename(_p))[0] not in ONLY: continue
    _m, _parts = _wbn.read_bin(_p)
    for _pt in _parts:
        if len(_pt[5]): _pt[3] = _wbn.weighted(_pt[2], _pt[3], _pt[5], 2.0, 62.0)[0].astype(np.float32)
    _wbn.write_bin(_p, _m, _parts); print("[nato] weighted normals", os.path.basename(_p), flush=True)
# each rifle's own top rail, where its optic stands (the game's RailFor): the lugs' top on the centre line, read in 1 cm
# steps from 3 cm ahead of the rear sight to 3 cm short of the front sight (the sights themselves stand above it) - the
# median of those tops, and the optic's middle 9.5 cm ahead of the rear sight, inside that flat run
for w in manifest["rifles"]:
    if ONLY and w["key"] not in ONLY: continue
    jp = os.path.join(OUT_DIR, w["key"] + ".json"); meta = json.load(open(jp))
    for name, pv, P, T in read_bin(os.path.join(OUT_DIR, w["key"] + ".bin")):
        if name != 'body': continue
        V = P.astype(np.float64) + np.asarray(pv, dtype=np.float64)
        sz, fz = meta["sight"][2], meta["frontPost"][0]; tops = []
        for z in np.arange(sz + 0.03, fz - 0.03, 0.01):
            sel = V[(np.abs(V[:, 0]) < 0.005) & (V[:, 2] >= z) & (V[:, 2] < z + 0.01)]
            if len(sel): tops.append(float(sel[:, 1].max()))
        top = float(np.median(tops)) if tops else float(meta.get("coverTopY", 0.11))
        flat = [t for t in tops if abs(t - top) < 0.0015]
        meta["railTopY"] = round(top, 4); meta["railZ"] = round(min(sz + 0.095, (sz + fz) * 0.5), 4)
        print(f"  [{w['key']}] rail top y {top:.4f} ({len(flat)}/{len(tops)} cm flat), optic at z {meta['railZ']:.3f}", flush=True)
    with open(jp, 'w') as jf: json.dump(meta, jf, indent=1)
if os.environ.get("NO_PICTURES", "0") != "1": pictures(manifest)
print("[nato] done", flush=True)
