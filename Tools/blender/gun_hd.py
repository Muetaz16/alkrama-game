"""Any gun of the game from its full source (16 Dec 2026), as Tools/blender/gun_hd_mg5.py does the MG5.

  blender -b -P Tools/blender/gun_hd.py -- <key> <out dir>

The source is laid on the gun the game has now (its scale, its middle, its bore; the last half millimetre by fitting one mesh on
the other), so every anchor - grips, sights, magazine, optics - stays where it is. It is cut on the same planes as before
(build_nato_rifles.py RIFLES, build_5_gpmgs.py SPECS) with the cuts closed, kept at ~100 thousand triangles in place of 35-60,
unwrapped anew, and its base, metal/roughness, normals and occlusion baked at 4K from the full source.
A coarse source (under 35 thousand triangles) is rounded first: Catmull-Clark with every edge of 50 degrees and more kept sharp.
Writes <key>.bin, raw_base.png, raw_mr/normal/ao.npy, low.npz and hd.json."""
import bpy, bmesh, sys, os, json, struct, math, time, re
import numpy as np
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); import cad_sight_cut as CC
key, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; TEX = int(os.environ.get("TEX", 4096)); os.makedirs(OUT, exist_ok=True); T0 = time.time()
def log(*a): print(f"[hd {key} {time.time() - T0:5.0f}s]", *a, flush=True)
def table(f, name): s = open(os.path.join(HERE, f), encoding='utf-8').read(); i = s.index(name + " = ["); return {d["key"]: d for d in eval(re.sub(r'#[^\n"]*', '', s[i + len(name) + 3:s.index("\n]", i) + 2]), dict(dict=dict))}
RIF, MGS = table("build_nato_rifles.py", "RIFLES"), table("build_5_gpmgs.py", "SPECS"); NATO = key in RIF; sp = RIF[key] if NATO else MGS[key]
GAME = os.environ.get("GAME_BIN") or os.path.join(CC.W, "NATO" if NATO else "MG"); SRC = os.path.join("C:/مصادر اللعبة/بنادق نيتو" if NATO else r"D:\Alkarama\mg_source", sp["src"])
OLD = {p[0]: p for p in CC.read_bin(os.path.join(GAME, key + ".bin"))[1]}; META = json.load(open(os.path.join(GAME, key + ".json")))
# triangles: the rest, the top, the two sights, the magazine
BUD = dict(m4a1=(44000, 36000, 11000, 9000), hk437=(44000, 34000, 10000, 9000), g36k=(44000, 34000, 14000, 9000), m249=(50000, 34000, 14000, 10000), pkp=(48000, 32000, 10000, 12000), m240b=(44000, 30000, 10000, 10000)).get(key, (44000, 34000, 10000, 8000))
OWN_SIGHT = ("m4a1", "hk437", "g36k", "m249"); CNC = ("hk416", "scarh")          # their own rear sight, a part that comes off; a machined rail stands in for the source's
toU = lambda B: np.stack([B[:, 1], B[:, 2], -B[:, 0]], 1)
toB = lambda U: np.stack([-U[:, 2], U[:, 0], U[:, 1]], 1)
def co(me): a = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', a); return a.reshape(-1, 3).astype(np.float64)
def setco(me, B): me.vertices.foreach_set('co', B.astype(np.float32).ravel()); me.update()
def active(o): bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o

bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=SRC); sc = bpy.context.scene
obs = [o for o in sc.objects if o.type == 'MESH']; bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in obs]; bpy.context.view_layer.objects.active = obs[0]
if len(obs) > 1: bpy.ops.object.join()
hi = bpy.context.active_object; bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
# the coarse sources' normal maps are drawn against their own vertex normals (they bend the light of the big smooth triangles back
# to flat plates): the normals are baked off a copy that keeps them, not off the mesh shaded anew - that put 30-degree lumps on flat walls
orig = None
if key in ("hk416", "hk417", "hk437", "famas", "pkm", "m240b"): orig = hi.copy(); orig.data = hi.data.copy(); sc.collection.objects.link(orig); orig.name = 'orig'; orig.hide_render = True
bm = bmesh.new(); bm.from_mesh(hi.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=max(hi.dimensions) * 2e-6); bmesh.ops.triangulate(bm, faces=bm.faces[:]); bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.to_mesh(hi.data); bm.free()
if hi.data.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
R = co(hi.data); mn, mx = R.min(0), R.max(0); ctr, size = (mn + mx) / 2, mx - mn; nsrc = len(hi.data.polygons); log("source", nsrc, "triangles, size", size.round(3))

# ---- onto the gun as it is in the game
PL = []                                    # the cuts: (point, normal, where) in game space
if NATO:
    Lp = size[0] * 1.06; Hp = int(1600 * max(size[2], .2) / size[0] * 1.15) // 2 * 2; fx = lambda p: ctr[0] + (p - 800.) / 1600. * Lp; fz = lambda p: ctr[2] - (p - Hp / 2.) / 1600. * Lp
    s = sp["length"] / size[0]; m = (R[:, 0] >= mn[0] + size[0] * .005) & (R[:, 0] <= mn[0] + size[0] * .05); bore = (R[m, 2].min() + R[m, 2].max()) / 2; kx = META["lateralScale"]; xt = fx(sp["trig"])
    U = np.stack([(R[:, 1] - ctr[1]) * s * kx, (R[:, 2] - bore) * s + .061, (xt - R[:, 0]) * s + .062], 1)
    gp = lambda px, py: np.array([0, (fz(py) - bore) * s + .061, (xt - fx(px)) * s + .062])
else:
    U = toU(R); U *= sp["length"] / (U[:, 2].max() - U[:, 2].min()); z0 = U[:, 2].min(); L = sp["length"]
    m = (U[:, 2] >= z0 + L * .94) & (U[:, 2] <= z0 + L * .995); b = (U[m, 1].min() + U[m, 1].max()) / 2; m = (U[:, 2] >= z0 + L * .05) & (U[:, 2] <= z0 + L * .35); U += [-np.median(U[m, 0]), .045 - b, -.075 - (z0 + L * sp["grip_f"])]
A = np.vstack([p[2] + p[1] for p in OLD.values() if len(p[2])]).astype(float)
def fit(U, n=7000):
    from mathutils.bvhtree import BVHTree
    rs = np.random.RandomState(3); a = A[rs.permutation(len(A))[:n]]; off = np.zeros(3); t = np.empty(len(hi.data.polygons) * 3, np.int64); hi.data.polygons.foreach_get('vertices', t); bv = BVHTree.FromPolygons(U.tolist(), t.reshape(-1, 3).tolist())
    for it in range(25):
        j = [bv.find_nearest(Vector(p - off)) for p in a]; d = np.array([q[3] for q in j]); near = np.array([tuple(q[0]) for q in j]); w = d < max(.0006, np.percentile(d, 70)); off = off + (a[w] - off - near[w]).mean(0)
    return off, np.percentile(d, [50, 90]) * 1000
off, dd = fit(U); U += off; log("laid on the game's gun: moved", (off * 1000).round(2), "mm; off it (median, 90 %)", dd.round(2), "mm")
setco(hi.data, toB(U))
if orig:
    M_ = np.linalg.lstsq(np.c_[R, np.ones(len(R))], toB(U), rcond=None)[0]; R_ = co(orig.data); setco(orig.data, np.c_[R_, np.ones(len(R_))] @ M_); log("the source's own normals kept:", orig.data.has_custom_normals)
if key == "m249":
    # the source hangs a second belt through the right wall, which the photograph of that side does not have: off, cut clean along
    # the box, and the wall made again as photographed - a sunk panel with round ends, two crossed ribs and a rivet in it, the
    # feed's block under it and the pouch's lid closed
    bm = bmesh.new(); bm.from_mesh(hi.data); ul = bm.loops.layers.uv.active; cu = lambda f: (lambda p: (p.y, p.z, -p.x))(f.calc_center_median()); wallf = min(bm.faces, key=lambda f: (lambda c: (c[0] - .0178) ** 2 + (c[1] - .012) ** 2 + (c[2] - .150) ** 2)(cu(f))); wuv = wallf.loops[0][ul].uv.copy(); mi = wallf.material_index
    Z0, Z1, Y0, Y1 = .0500, .1580, .0050, .0325; ZL0, ZL1 = .0655, .1460
    for q_, n_ in (((0, 0, Z0), (0, 0, 1)), ((0, 0, Z1), (0, 0, 1)), ((0, Y0, 0), (0, 1, 0)), ((0, Y1, 0), (0, 1, 0)), ((0, 0, ZL0), (0, 0, 1)), ((0, 0, ZL1), (0, 0, 1)), ((0, -.0195, 0), (0, 1, 0)), ((.0040, 0, 0), (1, 0, 0)), ((.0140, 0, 0), (1, 0, 0))):
        g_ = [f for f in bm.faces for c in (cu(f),) if c[0] > .002 and -.024 < c[1] < .037 and .045 < c[2] < .163]; bmesh.ops.bisect_plane(bm, geom=list({e for f in g_ for e in f.edges}) + list({v for f in g_ for v in f.verts}) + g_, plane_co=(-q_[2], q_[0], q_[1]), plane_no=(-n_[2], n_[0], n_[1]), dist=1e-7)
    d = [f for f in bm.faces for c in (cu(f),) if (Z0 < c[2] < Z1 and Y0 < c[1] < Y1 and c[0] > .0140) or (ZL0 < c[2] < (.1385 if c[1] > -.0075 else ZL1) and ((-.0075 <= c[1] <= Y0 and c[0] > .0140) or (-.0195 < c[1] < -.0075 and c[0] > .004)))]; bmesh.ops.delete(bm, geom=d, context='FACES')
    X = lambda z: .0180 - (z - Z0) / (Z1 - Z0) * .0009           # the wall about it: 18.0 mm out behind, 17.1 in front
    def poly(pts, want):
        f = bm.faces.new([bm.verts.new((-z_, x_, y_)) for x_, y_, z_ in pts]); f.material_index = mi; f.normal_update()
        if f.normal.dot(Vector((-want[2], want[0], want[1]))) < 0: f.normal_flip()
        for l in f.loops: l[ul].uv = wuv
    def outline(zc, yc, hz, hy, r, n=12): return [(zc + sz * (hz - r) + r * math.cos(a), yc + sy * (hy - r) + r * math.sin(a)) for sz, sy, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)) for k in range(n + 1) for a in (math.radians(a0 + 90 * k / n),)]
    zc, yc, hz, hy = .1050, .0185, .0505, .0122; rim, lip, flo = outline(zc, yc, hz, hy, .0085), outline(zc, yc, hz - .0004, hy - .0004, .0081), outline(zc, yc, hz - .0012, hy - .0012, .0073); N_ = len(rim); SUNK = .0016
    def edge(p): # the same ray out to the plate's rectangle
        dz, dy = p[0] - zc, p[1] - yc; k = min((Z1 - zc if dz > 0 else zc - Z0) / max(abs(dz), 1e-9), (Y1 - yc if dy > 0 else yc - Y0) / max(abs(dy), 1e-9)); return zc + dz * k, yc + dy * k
    out_ = [edge(p) for p in rim]
    for k in range(N_):
        a, b = k, (k + 1) % N_
        poly([(X(out_[a][0]), out_[a][1], out_[a][0]), (X(out_[b][0]), out_[b][1], out_[b][0]), (X(rim[b][0]), rim[b][1], rim[b][0]), (X(rim[a][0]), rim[a][1], rim[a][0])], (1, 0, 0))
        poly([(X(rim[a][0]), rim[a][1], rim[a][0]), (X(rim[b][0]), rim[b][1], rim[b][0]), (X(lip[b][0]) - .0004, lip[b][1], lip[b][0]), (X(lip[a][0]) - .0004, lip[a][1], lip[a][0])], (1, 0, 0))
        poly([(X(lip[a][0]) - .0004, lip[a][1], lip[a][0]), (X(lip[b][0]) - .0004, lip[b][1], lip[b][0]), (X(flo[b][0]) - SUNK, flo[b][1], flo[b][0]), (X(flo[a][0]) - SUNK, flo[a][1], flo[a][0])], (1, 0, 0))
        e0, e1 = out_[a], out_[b]
        if abs(e0[0] - e1[0]) > 1e-6 and abs(e0[1] - e1[1]) > 1e-6: cz_, cy_ = (Z1 if e0[0] + e1[0] > 2 * zc else Z0), (Y1 if e0[1] + e1[1] > 2 * yc else Y0); poly([(X(e0[0]), e0[1], e0[0]), (X(cz_), cy_, cz_), (X(e1[0]), e1[1], e1[0])], (1, 0, 0))
    poly([(X(p[0]) - SUNK, p[1], p[0]) for p in flo], (1, 0, 0))
    def dome(path, r, n=10):           # a half-round rib along a path on the panel's floor, its ends round
        P_ = [np.array(p) for p in path]; st = []
        for k, p in enumerate(P_):
            t_ = P_[min(k + 1, len(P_) - 1)] - P_[max(k - 1, 0)]; t_ = t_ / np.linalg.norm(t_); st.append((p, t_))
        e0 = [(st[0][0] - st[0][1] * r * math.sin(a), st[0][1], r * math.cos(a)) for a in (1.5, 1.1, .7, .35)]; e1 = [(st[-1][0] + st[-1][1] * r * math.sin(a), st[-1][1], r * math.cos(a)) for a in (.35, .7, 1.1, 1.5)]; ring = [(p, t_, q_) for p, t_, q_ in e0] + [(p, t_, r) for p, t_ in st] + e1
        pt = lambda s_, k: (lambda p, t_, q_, a: (X(p[0]) - SUNK - .0001 + q_ * math.sin(a), p[1] + t_[0] * q_ * math.cos(a), p[0] - t_[1] * q_ * math.cos(a)))(*ring[s_], math.pi * k / n)
        for s_ in range(len(ring) - 1):
            for k in range(n): c_ = math.pi * (k + .5) / n; t_ = ring[s_][1]; poly([pt(s_, k), pt(s_ + 1, k), pt(s_ + 1, k + 1), pt(s_, k + 1)], (math.sin(c_), t_[0] * math.cos(c_), -t_[1] * math.cos(c_)))
    dome([(.0611, .0187), (.1030, .0275)], .0013); dome([(.0673, .0293), (.1060, .0177), (.1075, .0172), (.1095, .0169), (.1468, .0164)], .0013); dome([(.11455, .0250), (.11465, .0250)], .0017)
    # under the panel: the wall down to its foot, the feed's block, and the lid of the pouch
    XF = .0112; poly([(.0175, -.0042, ZL0), (.0175, -.0042, .1385), (.0175, Y0, .1385), (.0175, Y0, ZL0)], (1, 0, 0)); poly([(.0175, -.0042, ZL0), (.0175, -.0042, .1385), (XF, -.0042, .1385), (XF, -.0042, ZL0)], (0, -1, 0)); poly([(XF, -.0210, ZL0), (XF, -.0210, ZL1), (XF, -.0042, ZL1), (XF, -.0042, ZL0)], (1, 0, 0)); poly([(XF - .003, -.0197, .0600), (XF - .003, -.0197, .1390), (.0350, -.0197, .1390), (.0350, -.0197, .0600)], (0, 1, 0))
    bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if v.co.y > .004 and -.163 < v.co.x < -.045 and -.024 < v.co.z < .036], dist=1e-6)
    bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.to_mesh(hi.data); bm.free(); U = toU(co(hi.data)); log("the right wall made again: stray faces off", len(d))

# ---- a coarse source rounded: rings and barrels of 8-10 sides become round, plates and machined corners stay as they are
if nsrc < 35000:
    active(hi); bm = bmesh.new(); bm.from_mesh(hi.data); bm.normal_update(); c50 = math.cos(math.radians(50)); cr = np.array([1. if len(e.link_faces) != 2 or e.link_faces[0].normal.dot(e.link_faces[1].normal) < c50 else 0. for e in bm.edges], np.float32); bm.free()
    at = hi.data.attributes.get("crease_edge") or hi.data.attributes.new("crease_edge", 'FLOAT', 'EDGE'); at.data.foreach_set("value", cr)
    md = hi.modifiers.new('s', 'SUBSURF'); md.levels = 2 if nsrc < 8000 else 1; md.subdivision_type = 'CATMULL_CLARK'; md.uv_smooth = 'PRESERVE_BOUNDARIES'; bpy.ops.object.modifier_apply(modifier='s'); md = hi.modifiers.new('t', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier='t'); log("rounded to", len(hi.data.polygons))
hi.data.shade_smooth(); hi.data.set_sharp_from_angle(angle=math.radians(50))

low = hi.copy(); low.data = hi.data.copy(); sc.collection.objects.link(low); low.name = 'low'; low.data.materials.clear()
while low.data.uv_layers: low.data.uv_layers.remove(low.data.uv_layers[0])
# ---- the cuts' places
BODY, MAG = 0, None
if NATO:
    o3 = off; rb = sp["rb"]; rbpx = max(rb[1], rb[3]); pA, pB = gp(rb[0], rb[1]) + o3, gp(rb[2], rb[3]) + o3
    def nrm(a, b, toward): d = (b - a) / np.linalg.norm(b - a); n = np.array([0, d[2], -d[1]]); return n if (toward - a) @ n > 0 else -n
    r1, r2 = gp(*sp["mag_r"][:2]) + o3, gp(*sp["mag_r"][2:]) + o3; f1, f2 = gp(*sp["mag_f"][:2]) + o3, gp(*sp["mag_f"][2:]) + o3; mid = (r1 + f1) / 2 + [0, -.05, 0]
    nb, nr, nf = nrm(pA, pB, mid), nrm(r1, r2, mid), nrm(f1, f2, mid); zst = gp(sp["stock"], 0)[2] + o3[2]; zgr = gp(sp["grip"], 0)[2] + o3[2]; yh = gp(0, rbpx + 45)[1] + o3[1]
    hs = sp.get("hside", "R") if sp.get("handle") else None; NAMES = ['body', 'mag', 'bolt', 'stock_factory']
    half = META["halfWidth"]; wall = half + .0008 * kx
    if hs: hz1, hz0 = [gp(q, 0)[2] + o3[2] for q in sp["handle"][:2]]; hy0, hy1 = .061 + sp["handle"][2] + o3[1], .061 + sp["handle"][3] + o3[1]
    if key == "scarh": hz0, hz1, hy0, hy1, wall = .2483, .2680, .0925, .1116, .0258      # (the knob in the upper slot, as on the photograph; the old box took the fixed oval plate)
    def part(x, y, z):
        c = np.array([x, y, z])
        if z < zst and (y > yh or z < zgr): return 3
        if (c - pA) @ nb > 0 and (c - r1) @ nr > 0 and (c - f1) @ nf > 0 and z > zst: return 1
        if hs and hz0 <= z <= hz1 and hy0 <= y <= hy1 and (x > wall if hs == 'R' else x < -wall if hs == 'L' else True): return 2
        return 0
    PL += [((0, 0, zst), (0, 0, 1), lambda c: c[1] > yh - .004), (pA, nb, lambda c: f1[2] + .05 > c[2] > r1[2] - .02), (r1, nr, lambda c: (c - pA) @ nb > -1e-4 and abs((c - r1) @ nr) < .04), (f1, nf, lambda c: (c - pA) @ nb > -1e-4 and abs((c - f1) @ nf) < .04)]
    if hs:
        nh = lambda c: hz0 - .01 < c[2] < hz1 + .01 and hy0 - .01 < c[1] < hy1 + .01 and (c[0] > 0 if hs == 'R' else c[0] < 0 if hs == 'L' else True)
        if hs != 'T': PL.append(((wall if hs == 'R' else -wall, 0, 0), (1, 0, 0), nh))
        PL += [((0, 0, hz0), (0, 0, 1), nh), ((0, 0, hz1), (0, 0, 1), nh), ((0, hy0, 0), (0, 1, 0), nh), ((0, hy1, 0), (0, 1, 0), nh)]
else:
    HB = dict(m249=(.0262, .0325, .0522, .1316, .1522, (.044, .0424, .1418)), m240b=(.0262, -.0065, .0148, .0410, .0626, (.044, .0042, .0518)), pkm=(.0285, .0236, .0376, .0512, .0632, (.044, .0305, .0590))).get(key)      # the charging handle, a part that is racked: past x, in y and z; and where it hangs
    NAMES = ['body', 'cover', 'mag', 'belt'] + (['handle'] if HB else []); zb, zt = U[:, 2].min(), U[:, 2].max(); za = lambda f: zb + (zt - zb) * f; mz = [za(v) for v in sp["mag_f"]]; bz = [za(v) for v in sp["belt_f"]]; cz = [za(v) for v in sp["cover_f"]]; my, by, cy, fs = sp["mag_y_cut"], sp["belt_y"], sp["cover_y_min"], sp["feed_side"]
    def part(x, y, z):
        if HB and x > HB[0] and HB[1] < y < HB[2] and HB[3] < z < HB[4]: return 4
        if mz[0] <= z <= mz[1] and y < my: return 2
        if bz[0] <= z <= bz[1] and by[0] <= y <= by[1] and x * fs > .022: return 3
        if cz[0] <= z <= cz[1] and y >= cy and abs(x) <= .044: return 1
        return 0
    g = .012; PL += [((0, my, 0), (0, 1, 0), lambda c: mz[0] - g < c[2] < mz[1] + g)] + [((0, 0, v), (0, 0, 1), lambda c: c[1] < my + g) for v in mz] + [((0, cy, 0), (0, 1, 0), lambda c: cz[0] - g < c[2] < cz[1] + g and abs(c[0]) < .05)] + [((0, 0, v), (0, 0, 1), lambda c: c[1] > cy - g) for v in cz]
    side = lambda c: c[0] * fs > .015 and by[0] - g < c[1] < by[1] + g; PL += [((.022 * fs, 0, 0), (1, 0, 0), lambda c: side(c) and bz[0] - g < c[2] < bz[1] + g)] + [((0, 0, v), (0, 0, 1), side) for v in bz] + [((0, v, 0), (0, 1, 0), lambda c: side(c) and bz[0] - g < c[2] < bz[1] + g) for v in by]
    if HB:
        nh = lambda c: c[0] > HB[0] - .010 and HB[1] - .006 < c[1] < HB[2] + .006 and HB[3] - .006 < c[2] < HB[4] + .006
        PL += [((HB[0], 0, 0), (1, 0, 0), nh)] + [((0, v, 0), (0, 1, 0), lambda c: nh(c) and c[0] > HB[0] - .001) for v in HB[1:3]] + [((0, 0, v), (0, 0, 1), lambda c: nh(c) and c[0] > HB[0] - .001) for v in HB[3:5]]
# the boxes cut away (a machined sight or rail stands there) and the gun's own rear sight, a part of its own
boxes = [b[:4] for b in CC.CUTS.get(key, (0, []))[1]]; rail = CC.RAILS.get(key)
if rail: boxes = [b for b in boxes if tuple(b) != tuple(rail)]
SB, GONE = ([], boxes) if key not in OWN_SIGHT else (boxes, [])
if rail and key in CNC: GONE = GONE + [rail]
inb = lambda b, c, e=0.: abs(c[0]) < b[0] + e and c[1] > b[1] - e and b[2] - e < c[2] < b[3] + e
if SB: NAMES.append('sight')
for b in SB + GONE: PL.append(((0, b[1], 0), (0, 1, 0), lambda c, b=b: inb(b, c, .004)))
for b in GONE: PL += [((0, 0, b[2]), (0, 0, 1), lambda c, b=b: inb(b, c, .004)), ((0, 0, b[3]), (0, 0, 1), lambda c, b=b: inb(b, c, .004))]

# ---- down in tiers
sys.path.insert(0, HERE); import tier_decimate as TD
rs0 = META.get("sight") or META.get("sightIron"); fs0 = META["frontSight"]; magbox = [A0 for A0 in ((OLD['mag'][2] + OLD['mag'][1]).min(0), (OLD['mag'][2] + OLD['mag'][1]).max(0))]
def classes(o):
    V = toU(co(o.data)); c = TD.unity_classes(V, rs0, fs0, sight_r=.065 if key == "m249" else .045)
    return np.where((c == 0) & (V[:, 1] < magbox[1][1]) & (V[:, 2] > magbox[0][2] - .003) & (V[:, 2] < magbox[1][2] + .003), 3, c)
active(low); TD.run(low, key, classes, BUD)

bm = bmesh.new(); bm.from_mesh(low.data); tob = lambda v: Vector((-v[2], v[0], v[1])); cen = lambda f: (lambda p: np.array([p.y, p.z, -p.x]))(f.calc_center_median())
for q, n, wh in PL:
    fs_ = [f for f in bm.faces if wh(cen(f))]
    if fs_: bmesh.ops.bisect_plane(bm, geom=list({e for f in fs_ for e in f.edges}) + list({v for f in fs_ for v in f.verts}) + fs_, plane_co=tob(q), plane_no=tob(n), dist=1e-7)
bmesh.ops.triangulate(bm, faces=bm.faces[:])
if GONE:
    d = [f for f in bm.faces if any(inb(b, cen(f)) for b in GONE)]; bmesh.ops.delete(bm, geom=d, context='FACES'); log("cut away for the machined sights and rail", len(d))
lay = bm.faces.layers.int.new('part'); cap = bm.faces.layers.int.new('cap'); PIV = {n: OLD[n][1].astype(float) for n in NAMES if n in OLD}
if key == "scarh": PIV['bolt'] = np.array([0, .102, .2582])
if not NATO and HB: PIV['handle'] = np.array(HB[5])
for f in bm.faces:
    c = cen(f); f[lay] = len(NAMES) - 1 if SB and any(inb(b, c) for b in SB) else part(*c)
from collections import Counter
if key in ("hk416", "hk417"):
    # the charging handle's box takes the receiver's wall with it: what is the coat's sand in the source stays on the body
    from mathutils.bvhtree import BVHTree
    tri = np.empty(len(hi.data.polygons) * 3, np.int64); hi.data.polygons.foreach_get('vertices', tri); bv = BVHTree.FromPolygons([tuple(v.co) for v in hi.data.vertices], tri.reshape(-1, 3).tolist())
    huv = np.empty(len(hi.data.loops) * 2, np.float32); hi.data.uv_layers.active.data.foreach_get('uv', huv); huv = huv.reshape(-1, 3, 2); bs = next(n for n in hi.data.materials[0].node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); im_ = bs.inputs['Base Color'].links[0].from_node.image
    W_, H_ = im_.size; px_ = np.empty(W_ * H_ * im_.channels, np.float32); im_.pixels.foreach_get(px_); px_ = px_.reshape(H_, W_, -1)
    def sandy(f):
        j = bv.find_nearest(f.calc_center_median())[2]; u = huv[j].mean(0) % 1; c = px_[int(u[1] * (H_ - 1)), int(u[0] * (W_ - 1))]; return c[0] - c[2] > .10 and c[0] > .22
    fb = [f for f in bm.faces if f[lay] == 2]; sand = {f: sandy(f) for f in fb}
    for _ in range(4): sand = {f: (lambda a: sum(a) * 2 > len(a))([sand[f]] * 2 + [sand[g] for e in f.edges for g in e.link_faces if g is not f and g in sand]) for f in fb}
    for f in fb:
        if sand[f]: f[lay] = 0
    log("charging handle", sum(not v for v in sand.values()), "faces; the wall's given back", sum(sand.values()))
log("parts", {NAMES[k]: v for k, v in sorted(Counter(f[lay] for f in bm.faces).items())})
PB = [(np.array(q, float), np.array(n, float) / np.linalg.norm(n)) for q, n, _ in PL]
uv3 = lambda v: np.array([v.co.y, v.co.z, -v.co.x])
for pi in range(len(NAMES)):
    E = [e for e in bm.edges if len(e.link_faces) == 2 and (e.link_faces[0][lay] == pi) != (e.link_faces[1][lay] == pi)] + ([e for e in bm.edges if GONE and len(e.link_faces) == 1 and e.link_faces[0][lay] == pi and any(inb(b, cen(e.link_faces[0]), .006) for b in GONE)] if pi < 2 else [])
    grp = {}; offp = []
    for e in E:
        a, b = uv3(e.verts[0]), uv3(e.verts[1])
        for i, (q, n) in enumerate(PB):
            if abs((a - q) @ n) < 2e-6 * 5 and abs((b - q) @ n) < 2e-6 * 5: grp.setdefault(i, []).append(e); break
        else: offp.append(e)
    done = 0; vm = {}; rest = []; wants = []
    def own(v):
        if v not in vm: vm[v] = bm.verts.new(v.co)
        return vm[v]
    def finish(fs_, want):
        global_n = 0
        for f in fs_:
            f.normal_update(); f[lay] = pi; f[cap] = 1; global_n += 1
            if f.normal.dot(want) < 0: f.normal_flip()
        return global_n
    for i, g in grp.items():
        q, n = PB[i]; es = []; side_ = sum((cen(f) - q) @ n for e in g for f in e.link_faces if f[lay] == pi)
        for e in g:
            try: es.append(bm.edges.new([own(v) for v in e.verts]))
            except ValueError: pass
        want = tob(n * (-1 if side_ > 0 else 1)); fs_ = []; deg = Counter(v for e in es for v in e.verts)
        if len(es) >= 3 and all(d >= 2 for d in deg.values()): fs_ = [x for x in bmesh.ops.triangle_fill(bm, edges=es, use_beauty=True, use_dissolve=False, normal=want)['geom'] if isinstance(x, bmesh.types.BMFace)]
        if fs_: done += finish(fs_, want)
        else: rest += es; wants.append(want * len(es))
    for e in (offp if key in ("hk416", "hk417") and pi in (0, 2) else []):
        try: rest.append(bm.edges.new([own(v) for v in e.verts])); wants.append(Vector((0, 0, 1e-6)))
        except ValueError: pass
    rest = [e for e in rest if e.is_valid]
    if len(rest) >= 3:
        # chains left open (the cut met the source's own edge): their ends joined, nearest first
        ends = [v for v, d in Counter(v for e in rest for v in e.verts).items() if d == 1]
        while len(ends) > 1:
            a_ = ends.pop(); j = min(range(len(ends)), key=lambda k: (ends[k].co - a_.co).length); b_ = ends[j]
            if (a_.co - b_.co).length > .03: continue
            ends.pop(j)
            try: rest.append(bm.edges.new((a_, b_)))
            except ValueError: pass
        fs_ = bmesh.ops.holes_fill(bm, edges=rest, sides=0)['faces']; fs_ = bmesh.ops.triangulate(bm, faces=fs_)['faces'] if fs_ else []; done += finish(fs_, sum(wants, Vector()))
    log("closed", NAMES[pi], done, "faces on", len(E), "cut edges,", sum(map(len, grp.values())), "on the planes")
bmesh.ops.split_edges(bm, edges=[e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0][lay] != e.link_faces[1][lay]])
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS'); bm.to_mesh(low.data); bm.free(); log("low triangles", len(low.data.polygons))

# ---- unwrap, shade
active(low); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=math.radians(76), island_margin=.0012, area_weight=.6, correct_aspect=True, scale_to_bounds=False); bpy.ops.uv.average_islands_scale()
bpy.ops.uv.pack_islands(margin_method='FRACTION', margin=.0012, rotate=True, rotate_method='ANY', shape_method='CONCAVE', scale=True); bpy.ops.object.mode_set(mode='OBJECT')
low.data.shade_smooth(); low.data.set_sharp_from_angle(angle=math.radians(50)); wn = low.modifiers.new('w', 'WEIGHTED_NORMAL'); wn.keep_sharp = True; bpy.ops.object.modifier_apply(modifier='w')
uvp = np.empty(len(low.data.loops) * 2, np.float32); low.data.uv_layers[0].data.foreach_get('uv', uvp); q = uvp.reshape(-1, 3, 2); log("sheet used %.0f %%" % (np.abs(np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])).sum() * 50))

# ---- the bake
sc.render.engine = 'CYCLES'
try: p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'OPTIX'; p.get_devices(); [setattr(d, 'use', True) for d in p.devices]; sc.cycles.device = 'GPU'
except Exception as e: log("gpu:", e)
lm = bpy.data.materials.new('low'); lm.use_nodes = True; low.data.materials.append(lm); tn = lm.node_tree.nodes.new('ShaderNodeTexImage'); lm.node_tree.nodes.active = tn
def image(n, data): im = bpy.data.images.new(n, TEX, TEX, alpha=True, float_buffer=data); im.colorspace_settings.name = 'Non-Color' if data else 'sRGB'; im.generated_color = (0, 0, 0, 0); return im
def emit(which):
    for m_ in set(hi.data.materials):
        nt = m_.node_tree; b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'); out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'); e = nt.nodes.get('EM') or nt.nodes.new('ShaderNodeEmission'); e.name = 'EM'; col = e.inputs['Color']
        for l in list(col.links): nt.links.remove(l)
        def src(k, c):
            if b.inputs[k].is_linked: nt.links.new(b.inputs[k].links[0].from_socket, c)
            else: c.default_value = b.inputs[k].default_value
        if which == 'base': src('Base Color', col)
        else: cb = nt.nodes.get('CB') or nt.nodes.new('ShaderNodeCombineColor'); cb.name = 'CB'; src('Metallic', cb.inputs[0]); src('Roughness', cb.inputs[1]); nt.links.new(cb.outputs[0], col)
        nt.links.new(e.outputs[0], out.inputs['Surface'])
def restore():
    for m_ in set(hi.data.materials): nt = m_.node_tree; nt.links.new(next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED').outputs[0], next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL').inputs['Surface'])
def save(im):
    if not im.is_float: im.filepath_raw = f"{OUT}/raw_{im.name}.png"; im.file_format = 'PNG'; im.save(); return
    a = np.empty(TEX * TEX * 4, np.float32); im.pixels.foreach_get(a); np.save(f"{OUT}/raw_{im.name}.npy", a.reshape(TEX, TEX, 4)[::-1, :, :3].astype(np.float16))
bpy.ops.object.select_all(action='DESELECT'); hi.select_set(True); low.select_set(True); bpy.context.view_layer.objects.active = low; B = sc.render.bake; B.margin = 12; B.margin_type = 'EXTEND'
def bake(kind, im, spp, **k): tn.image = im; sc.cycles.samples = spp; bpy.ops.object.bake(type=kind, use_selected_to_active=True, cage_extrusion=.0011, max_ray_distance=.0030, use_clear=True, **k); save(im); log("baked", im.name)
emit('base'); bake('EMIT', image('base', False), 4); emit('ms'); bake('EMIT', image('mr', True), 4); restore(); bake('NORMAL', image('normal', True), 8, normal_space='TANGENT')
if orig:
    a_ = np.load(f"{OUT}/raw_normal.npy"); hi.hide_render = True; hi.select_set(False); orig.hide_render = False; orig.select_set(True); bpy.context.view_layer.objects.active = low
    bake('NORMAL', image('normal_own', True), 8, normal_space='TANGENT'); b_ = np.load(f"{OUT}/raw_normal_own.npy"); m_ = np.abs(b_).sum(2, keepdims=True) > 1e-4; np.save(f"{OUT}/raw_normal.npy", np.where(m_, b_, a_)); log("normals off the source's own: %.1f%%" % (m_.mean() * 100 / max((np.abs(a_).sum(2) > 1e-4).mean(), 1e-6))); orig.hide_render = True
hi.hide_render = True; bpy.ops.object.select_all(action='DESELECT'); low.select_set(True); im = image('ao', True); tn.image = im; sc.cycles.samples = 96; w = sc.world or bpy.data.worlds.new('w'); sc.world = w; w.light_settings.distance = .03; bpy.ops.object.bake(type='AO', use_clear=True); save(im); log("baked ao")

# ---- out
md = low.data; n = len(md.polygons); t = np.empty(n * 3, np.int64); md.polygons.foreach_get('vertices', t); P = toU(co(md)); N = np.empty(n * 9, np.float32); md.corner_normals.foreach_get('vector', N); N = toU(N.reshape(-1, 3).astype(float)); uv = uvp.reshape(-1, 2)
pt = np.empty(n, np.int32); md.attributes['part'].data.foreach_get('value', pt); cp = np.empty(n, np.int32); md.attributes['cap'].data.foreach_get('value', cp)
if SB: PIV['sight'] = np.array([rs0[0], max(b[1] for b in SB), rs0[2]])
js = dict(tris={}, pivots={k: v.round(5).tolist() for k, v in PIV.items()}, sourceTris=nsrc)
with open(f"{OUT}/{key}.bin", 'wb') as o:
    o.write(b'GPMG' + struct.pack('<i', len(NAMES)))
    for i, nm in enumerate(NAMES):
        sel = np.nonzero(pt == i)[0]; js['tris'][nm] = int(len(sel)); lp = (sel[:, None] * 3 + [0, 2, 1]).ravel(); Q = np.c_[P[t[lp]] - PIV[nm], N[lp], uv[lp]].astype('<f4') if len(sel) else np.zeros((0, 8), '<f4')
        V, inv = np.unique(np.round(Q, 5), axis=0, return_inverse=True) if len(Q) else (Q, np.zeros(0, int)); V = V.astype('<f4'); b = nm.encode()
        o.write(bytes([len(b)]) + b + PIV[nm].astype('<f4').tobytes() + struct.pack('<ii', len(V), len(sel)) + V[:, :3].tobytes() + V[:, 3:6].tobytes() + V[:, 6:].tobytes() + inv.reshape(-1).astype('<i4').tobytes())
np.savez(f"{OUT}/low.npz", P=P, t=t.reshape(-1, 3), uv=uv, part=pt, cap=cp, N=N, names=NAMES); json.dump(js, open(f"{OUT}/hd.json", 'w'), indent=1); log("done", js['tris'], "total", sum(js['tris'].values()))
