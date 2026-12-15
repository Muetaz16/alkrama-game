# The fire selector of the four AK rifles turned from SAFE (up) to AUTO (the middle notch, 20 degrees down) in their
# baked meshes (15 Dec 2026, DEFECTS 306).
#   blender -b --factory-startup -P Tools/blender/selector_auto.py -- [key ...]      (run after the rifle builder)
#
# The generated models have the lever moulded into the receiver's right wall, on SAFE. It is a boss on its pivot, then
# a bar and a blade that rise forward to a finger tab. The tab is not even in "body": the build's handle box cut it out
# as the part "bolt". So:
#   1. the "bolt" part's triangles go back into "body" (the part stays in the .bin, empty: its name, its place and its
#      pivot, so that the Bolt node, the "ak handle" knob on it and the rack in the reload are as they were);
#   2. the lever is found on a height map of the right wall: what stands out of it more than `t_mask`, joined to the boss;
#   3. it is cut off the wall on the plane x = wall + `xc` and taken apart from it;
#   4. the hole it leaves in the wall is closed flat on that plane. The patch's UVs are the wall's own: the same UV
#      island as the wall round it, mapped (one affine fit) from a clean, flat piece of that wall a little way off, the
#      piece whose colour, metalness and smoothness match the wall round the hole best;
#   5. the lever's open back is moved down to 0.3 mm inside the wall (its sides drawn longer, no triangle added), so
#      that it stands on the wall wherever it turns to;
#   6. the lever turns about the pivot (the boss's middle, along the gun's x axis), its front end down.
# UVs of the lever and the wall are kept as they were, and so are the textures (Tools/bake_weapon_pbr.py is not run
# again). <key>.json gets a "selector" entry. When that entry is there, or the bolt part is already empty, the pass has
# been made, and it is not made twice. The build writes a fresh .bin and .json, so a rebuilt rifle gets the pass again
# (build_ak_arsenal.py runs it, before the winding test).
import os, sys, json, math, struct
from collections import deque
import numpy as np
import bpy, bmesh
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
AK = os.environ.get("SELECTOR_AK") or os.path.join(HERE, "..", "..", "Assets", "Benghazi", "Resources", "Weapons", "AK")
# per rifle (the game's weapon space, metres): seed = near the middle of the boss (z, y); t_mask = how far a cell of
# the lever stands out of the wall; xc = the cut over the wall; keep_out = (z under, y over) not the lever (a rib of the
# receiver behind the blade's top); deg = the turn to AUTO
SELECTORS = {
    "ak74":   dict(seed=(0.0350, 0.0515), t_mask=0.0009, xc=0.0005, keep_out=(0.047, 0.0665), deg=20.0,
                   take=[(0.1125, 0.1385, 0.0655, 0.0760)]),
    "ak12":   dict(seed=(0.0365, 0.0565), t_mask=0.0026, xc=0.0021, keep_out=(0.045, 0.0700), deg=20.0,
                   stay=[(0.1030, 0.140, 0.0752, 0.0835)], seeds=[(0.0700, 0.0500)]),
    "ak103b": dict(seed=(0.0365, 0.0535), t_mask=0.0010, xc=0.0006, keep_out=(0.046, 0.0685), deg=20.0),
    "ak103g": dict(seed=(0.0365, 0.0535), t_mask=0.0010, xc=0.0006, keep_out=(0.046, 0.0685), deg=20.0),
}
R = 0.00025                                     # the height map's cell
DEBUG_DIR = os.environ.get("SELECTOR_DEBUG", "")

# ---------------------------------------------------------------- the .bin
def read_bin(path):
    d = open(path, "rb").read(); o = 4; n = struct.unpack_from("<i", d, o)[0]; o += 4; parts = []
    for _ in range(n):
        ln = d[o]; o += 1; nm = d[o:o + ln].decode(); o += ln
        piv = np.frombuffer(d, "<f4", 3, o).copy(); o += 12
        nv, nt = struct.unpack_from("<ii", d, o); o += 8
        P = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        N = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        U = np.frombuffer(d, "<f4", nv * 2, o).reshape(-1, 2).copy(); o += nv * 8
        T = np.frombuffer(d, "<i4", nt * 3, o).reshape(-1, 3).copy(); o += nt * 12
        parts.append([nm, piv, P, N, U, T])
    assert o == len(d)
    return d[:4], parts

def write_bin(path, magic, parts):
    out = bytearray(magic) + struct.pack("<i", len(parts))
    for nm, piv, P, N, U, T in parts:
        b = nm.encode(); out += bytes([len(b)]) + b + np.asarray(piv, "<f4").tobytes() + struct.pack("<ii", len(P), len(T))
        out += np.asarray(P, "<f4").tobytes() + np.asarray(N, "<f4").tobytes() + np.asarray(U, "<f4").tobytes() + np.asarray(T, "<i4").tobytes()
    open(path, "wb").write(out)

# ---------------------------------------------------------------- the right wall's height map
class Grid:
    def __init__(self, z0, z1, y0, y1):
        self.z0, self.y0 = z0, y0; self.nz, self.ny = int(round((z1 - z0) / R)), int(round((y1 - y0) / R))
    def cell(self, z, y): return int(math.floor((z - self.z0) / R)), int(math.floor((y - self.y0) / R))
    def inside(self, i, j): return 0 <= i < self.nz and 0 <= j < self.ny
    def zc(self, i): return self.z0 + (i + 0.5) * R
    def yc(self, j): return self.y0 + (j + 0.5) * R

def height_map(g, V):
    """The highest x of the triangles V (n x 3 x 3) over each cell (z, y); NaN where there is none."""
    H = np.full((g.ny, g.nz), np.nan); zs = g.z0 + (np.arange(g.nz) + 0.5) * R; ys = g.y0 + (np.arange(g.ny) + 0.5) * R
    for t in V:
        a, b, c = t[:, [2, 1]]
        lo = np.floor((np.minimum(np.minimum(a, b), c) - [g.z0, g.y0]) / R).astype(int); hi = np.ceil((np.maximum(np.maximum(a, b), c) - [g.z0, g.y0]) / R).astype(int)
        lo = np.clip(lo, 0, [g.nz, g.ny]); hi = np.clip(hi, 0, [g.nz, g.ny])
        if (hi <= lo).any(): continue
        d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(d) < 1e-14: continue
        gz, gy = np.meshgrid(zs[lo[0]:hi[0]], ys[lo[1]:hi[1]])
        w0 = ((b[1] - c[1]) * (gz - c[0]) + (c[0] - b[0]) * (gy - c[1])) / d; w1 = ((c[1] - a[1]) * (gz - c[0]) + (a[0] - c[0]) * (gy - c[1])) / d; w2 = 1 - w0 - w1
        x = np.where((w0 >= -1e-9) & (w1 >= -1e-9) & (w2 >= -1e-9), w0 * t[0, 0] + w1 * t[1, 0] + w2 * t[2, 0], np.nan)
        H[lo[1]:hi[1], lo[0]:hi[0]] = np.fmax(H[lo[1]:hi[1], lo[0]:hi[0]], x)
    return H

def component(M, seed):
    out = np.zeros_like(M); i, j = seed
    if not M[j, i]: return out
    q = deque([(i, j)]); out[j, i] = True
    while q:
        i, j = q.popleft()
        for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            a, b = i + di, j + dj
            if 0 <= a < M.shape[1] and 0 <= b < M.shape[0] and M[b, a] and not out[b, a]: out[b, a] = True; q.append((a, b))
    return out

def dilate(M, n):
    out = M.copy()
    for _ in range(n):
        o = out.copy(); o[1:, :] |= out[:-1, :]; o[:-1, :] |= out[1:, :]; o[:, 1:] |= out[:, :-1]; o[:, :-1] |= out[:, 1:]; out = o
    return out

def load_pixels(path):
    img = bpy.data.images.load(path, check_existing=False); w, h = img.size
    a = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(a); bpy.data.images.remove(img)
    return a.reshape(h, w, 4)

def sample(img, uv):
    h, w = img.shape[:2]; u = np.clip((uv[:, 0] % 1.0) * w, 0, w - 1).astype(int); v = np.clip((uv[:, 1] % 1.0) * h, 0, h - 1).astype(int)
    return img[v, u]

# ---------------------------------------------------------------- the pass
def turn(key, write=True):
    sp = SELECTORS[key]; path = os.path.join(AK, key + ".bin"); jpath = os.path.join(AK, key + ".json")
    meta = json.load(open(jpath))
    if meta.get("selector", {}).get("state") == "auto":
        print(f"[selector] {key}: already on AUTO, nothing done", flush=True); return None
    magic, parts = read_bin(path)
    names = [p[0] for p in parts]; ib, il = names.index("body"), names.index("bolt")
    if len(parts[il][5]) == 0:                                          # (the bolt part already empty: the pass was made, and
        print(f"[selector] {key}: the bolt part is empty - already on AUTO, nothing done", flush=True); return None   # a .json written again since lost the mark)
    hw = float(meta["halfWidth"]); x_wall = hw
    body, bolt = parts[ib], parts[il]
    tris0 = {p[0]: len(p[5]) for p in parts}

    # ---- 1. one mesh of the body and the bolt, in the gun's space (float64)
    PB = body[2].astype(np.float64) + body[1]; PL = bolt[2].astype(np.float64) + bolt[1]
    P = np.concatenate([PB, PL]); N = np.concatenate([body[3], bolt[3]]).astype(np.float64); U = np.concatenate([body[4], bolt[4]]).astype(np.float64)
    T = np.concatenate([body[5], bolt[5] + len(PB)]); from_bolt = np.r_[np.zeros(len(body[5]), bool), np.ones(len(bolt[5]), bool)]
    bz0, bz1 = PL[:, 2].min(), PL[:, 2].max(); by0, by1 = PL[:, 1].min(), PL[:, 1].max(); y_wall = PL[:, 0].min() if len(PL) else hw + 0.0008
    # the two caps the build laid on the cut between them (where it made them): inside the lever once it is whole
    # (the build closed each part's side of the box's five cuts with its own cap: back to back, inside the lever now)
    VT = P[T]; inbox = (VT[:, :, 2].min(1) > bz0 - 1e-4) & (VT[:, :, 2].max(1) < bz1 + 1e-4) & (VT[:, :, 1].min(1) > by0 - 1e-4) & (VT[:, :, 1].max(1) < by1 + 1e-4) & (VT[:, :, 0].min(1) > y_wall - 1e-5)
    on_cut = np.zeros(len(T), bool)
    for ax, c in ((0, y_wall), (2, bz0), (2, bz1), (1, by0), (1, by1)): on_cut |= (np.abs(VT[:, :, ax] - c) < 2e-5).all(1)
    on_cut &= inbox
    T, from_bolt = T[~on_cut], from_bolt[~on_cut]
    print(f"[selector] {key}: bolt part ({len(bolt[5])} tris, z {bz0:.4f}..{bz1:.4f}) joined to the body; {int(on_cut.sum())} cap triangles between them dropped", flush=True)

    # ---- 2. the lever on the height map
    g = Grid(sp["seed"][0] - 0.030, bz1 + 0.012, 0.015, 0.095)
    V = P[T]; right = V[:, :, 0].max(1) > 0.0
    H0 = height_map(g, V[right & ~from_bolt]) - x_wall                 # the wall as the body had it
    H = height_map(g, V[right]) - x_wall
    zz = g.z0 + (np.arange(g.nz) + 0.5) * R; yy = g.y0 + (np.arange(g.ny) + 0.5) * R; GZ, GY = np.meshgrid(zz, yy)
    allowed = (GZ >= sp["seed"][0] - 0.016) & (GZ <= bz1 + 0.0005) & (GY >= 0.030) & (GY <= 0.0815) & ~((GZ < sp["keep_out"][0]) & (GY > sp["keep_out"][1]))
    M = (np.nan_to_num(H, nan=-1.0) > sp["t_mask"]) & allowed
    lev = component(M, g.cell(*sp["seed"]))
    for sd in sp.get("seeds", ()): lev |= component(M, g.cell(*sd))
    for z0, z1, y0, y1 in sp.get("take", ()): lev |= (GZ >= z0) & (GZ <= z1) & (GY >= y0) & (GY <= y1)
    lev |= (GZ >= bz0 - 0.0005) & (GZ <= bz1 + 0.0005) & (GY >= by0 - 0.0005) & (GY <= by1 + 0.0005)
    mask = dilate(lev, 3)
    # the pivot: the middle of the boss's top
    near = (np.hypot(GZ - sp["seed"][0], GY - sp["seed"][1]) < 0.007) & lev
    top = np.nan_to_num(H, nan=-1.0); hm = top[near].max(); m2 = near & (top >= hm - 0.0008)
    pz, py = float(GZ[m2].mean()), float(GY[m2].mean())
    print(f"[selector] {key}: lever {int(lev.sum())} cells ({lev.sum() * R * R * 1e4:.1f} cm2), boss {hm * 1000:.1f} mm out, pivot z {pz:.4f} y {py:.4f}", flush=True)
    if DEBUG_DIR: debug_picture(key, g, H0, lev, mask, pz, py)

    # ---- the bmesh: one vertex per position, UVs and normals on the corners
    q = np.round(P / 1e-7).astype(np.int64); uq, inv = np.unique(q, axis=0, return_inverse=True); inv = inv.ravel()
    pos = np.zeros((len(uq), 3)); pos[inv] = P
    bm = bmesh.new(); bv = [bm.verts.new(tuple(p)) for p in pos]; bm.verts.ensure_lookup_table()
    uvl = bm.loops.layers.uv.new("uv"); n1 = bm.loops.layers.uv.new("n1"); n2 = bm.loops.layers.uv.new("n2")
    tag = bm.faces.layers.int.new("bolt")
    raw, twins = [], []                                                 # (triangles bmesh cannot hold: kept as they are)
    for ti, t in enumerate(T):
        vs = [bv[inv[k]] for k in t]
        if len(set(vs)) < 3: raw.append(t); continue
        try: f = bm.faces.new(vs)
        except ValueError:
            c = P[t].mean(0)
            if not (c[0] > 0.004 and g.z0 < c[2] < g.z0 + g.nz * R and g.y0 < c[1] < g.y0 + g.ny * R): raw.append(t); continue
            # near the lever: the same triangle twice. Back to back, it is a wall between two parts: both go; the same
            # way round, it is the same face twice: one stays
            ex = bm.faces.get(vs); o = [l.vert for l in ex.loops]; k = o.index(vs[0])
            if o[(k + 1) % 3] is not vs[1]: twins.append(ex)
            continue
        f[tag] = int(from_bolt[ti])
        for l, k in zip(f.loops, t):
            l[uvl].uv = (U[k, 0], U[k, 1]); l[n1].uv = (N[k, 0], N[k, 1]); l[n2].uv = (N[k, 2], 0.0)
    tw = list({f for f in twins if f.is_valid}); bmesh.ops.delete(bm, geom=tw, context='FACES_ONLY')
    # (the body and the bolt part were written each with its own pivot: their common edge is a few float steps apart)
    zone =[v for v in bm.verts if v.co.x > 0.004 and g.z0 <= v.co.z <= g.z0 + g.nz * R and g.y0 <= v.co.y <= g.y0 + g.ny * R]
    nv0 = len(bm.verts); bmesh.ops.remove_doubles(bm, verts=zone, dist=3e-6); nv1 = len(bm.verts)
    bm.faces.ensure_lookup_table(); bm.normal_update()
    print(f"[selector] {key}: {nv0 - nv1} vertices welded near the lever", flush=True)
    print(f"[selector] {key}: {len(bm.faces)} faces in the bmesh, {len(raw)} kept aside, {len(tw)} back-to-back pairs dropped, {sum(1 for f in bm.faces if f[tag])} from the bolt part", flush=True)
    # the winding the game's meshes have (Unity: clockwise), against their normals: new faces are made to it
    sgn = []
    for f in list(bm.faces)[:2000]:
        ls = f.loops; a, b, c = (l.vert.co for l in ls); n = Vector((ls[0][n1].uv.x, ls[0][n1].uv.y, ls[0][n2].uv.x))
        sgn.append(1 if (b - a).cross(c - a).dot(n) > 0 else -1)
    wind = 1 if sum(sgn) > 0 else -1

    def in_mask(c):
        i, j = g.cell(c.z, c.y); return g.inside(i, j) and mask[j, i]
    xc = x_wall + sp["xc"]
    # ---- 3. cut on the plane x = xc and take the lever apart
    cut = [f for f in bm.faces if f.calc_center_median().x > 0.0 and in_mask(f.calc_center_median())]
    geom = list({v for f in cut for v in f.verts} | {e for f in cut for e in f.edges} | set(cut))
    bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-7, plane_co=(xc, 0, 0), plane_no=(1, 0, 0), clear_inner=False, clear_outer=False)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    bm.faces.ensure_lookup_table()
    def stays(c): return any(z0 <= c.z <= z1 and y0 <= c.y <= y1 for z0, z1, y0, y1 in sp.get("stay", ()))
    for f in bm.faces:
        if f[tag] and stays(f.calc_center_median()): f[tag] = 0
    def takes(c): return c.x > x_wall - 0.002 and any(z0 <= c.z <= z1 and y0 <= c.y <= y1 for z0, z1, y0, y1 in sp.get("take", ()))
    cand = {f for f in bm.faces if not stays(f.calc_center_median()) and (f[tag] or takes(f.calc_center_median()) or (in_mask(f.calc_center_median()) and f.calc_center_median().x > xc + 1e-6))}
    # the lever: the candidates joined to the boss or to the old bolt part
    seeds = [f for f in cand if f[tag] or (f.calc_center_median() - Vector((x_wall + hm, py, pz))).length < 0.004
             or any(abs(f.calc_center_median().z - z) < 0.002 and abs(f.calc_center_median().y - y) < 0.0015 for z, y in sp.get("seeds", ()))]
    lever = set(seeds); qf = deque(seeds)
    while qf:
        f = qf.popleft()
        for e in f.edges:
            for f2 in e.link_faces:
                if f2 in cand and f2 not in lever: lever.add(f2); qf.append(f2)
    print(f"[selector] {key}: {len(lever)} lever triangles of {len(cand)} over the cut ({len(cand) - len(lever)} left on the wall)", flush=True)
    lever = list(lever)
    def ekey(e): return tuple(sorted(tuple(round(c, 8) for c in v.co) for v in e.verts))
    pre = {ekey(e) for e in bm.edges if e.is_boundary}                  # (the source's own open edges: not the cut's)
    sr = bmesh.ops.split(bm, geom=lever, use_only_faces=False)
    lever = [f for f in sr['geom'] if isinstance(f, bmesh.types.BMFace)]       # (the lever's faces are made anew)
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    lever_set = set(lever)

    # ---- 4. the hole in the wall: closed flat on the cut's plane
    def new_open(e):                                                    # (open in the zone: the cut's, and the box's own seams)
        if not e.is_boundary: return False
        if ekey(e) not in pre: return True
        c = (e.verts[0].co + e.verts[1].co) * 0.5; return c.x > 0.004 and in_mask(c)
    hole = [e for e in bm.edges if new_open(e) and e.link_faces[0] not in lever_set]
    back = [e for e in bm.edges if new_open(e) and e.link_faces[0] in lever_set]
    off = sum(1 for e in hole if any(abs(v.co.x - xc) > 2e-6 for v in e.verts))
    deg = {}
    for e in hole:
        for v in e.verts: deg[v] = deg.get(v, 0) + 1
    if DEBUG_DIR:
        for v, d in deg.items():
            if d != 2: print(f"[selector]   hole vertex with {d} edges at x {v.co.x:.5f} y {v.co.y:.5f} z {v.co.z:.5f}; its faces: {len(v.link_faces)}, edges open {sum(1 for e in v.link_edges if e.is_boundary)}", flush=True)
        rc = P[np.asarray(raw)].mean(1) if raw else np.zeros((0, 3))
        inr = [c for c in rc if c[0] > 0.004 and g.z0 < c[2] < g.z0 + g.nz * R and g.y0 < c[1] < g.y0 + g.ny * R]
        print(f"[selector]   raw triangles in the zone: {len(inr)}: " + " ".join(f"({c[0]:.4f},{c[1]:.4f},{c[2]:.4f})" for c in inr[:12]), flush=True)
    print(f"[selector] {key}: hole vertices by edge count: { {d: sum(1 for x in deg.values() if x == d) for d in set(deg.values())} }", flush=True)
    # each loop of the hole's edges becomes one face, then triangles (what will not walk round is closed by triangle fill)
    nb = {}
    for e in hole:
        for v in e.verts: nb.setdefault(v, []).append(e)
    used, faces_new, stray = set(), [], []
    for e0 in hole:
        if e0 in used: continue
        loop, e, v = [e0.verts[0]], e0, e0.verts[1]; used.add(e0); ok = True
        while v is not loop[0]:
            loop.append(v); nxt = [x for x in nb.get(v, []) if x not in used]
            if len(nxt) != 1 and not (len(nxt) > 1 and nb[v]): ok = False; break
            if not nxt: ok = False; break
            e = nxt[0]; used.add(e); v = e.other_vert(v)
        if ok and len(loop) >= 3:
            try: faces_new.append(bm.faces.new(loop)); continue
            except ValueError: pass
        stray += [x for x in hole if x in used and all(x not in f.edges for f in faces_new)]
    patch = bmesh.ops.triangulate(bm, faces=faces_new, quad_method='BEAUTY', ngon_method='BEAUTY')['faces']
    left0 = [e for e in hole if e.is_valid and e.is_boundary]
    if left0:
        r = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=left0, normal=(1, 0, 0))
        patch += [f for f in r['geom'] if isinstance(f, bmesh.types.BMFace)]
    for f in patch:
        a, b, c = (l.vert.co for l in f.loops)
        if ((b - a).cross(c - a).x > 0) != (wind > 0): f.normal_flip()
        for l in f.loops: l[n1].uv = (1.0, 0.0); l[n2].uv = (0.0, 0.0)
    left = [e for e in bm.edges if new_open(e) and e.link_faces[0] not in lever_set and e.link_faces[0] not in patch]
    print(f"[selector] {key}: the hole: {len(hole)} edges ({off} off the cut's plane), {len(patch)} patch triangles; open edges left round it: {len(left)}", flush=True)

    # the patch's UVs (and the wall's ring round it, up to the mask's edge): the wall's own island, from a clean piece of it
    ring = [f for f in bm.faces if f not in lever_set and f.calc_center_median().x > 0 and in_mask(f.calc_center_median()) and f not in patch]
    isl = uv_islands(bm, uvl, lever_set | set(patch))
    near_hole = {}
    for e in hole:
        for f in e.link_faces:
            if f not in lever_set and f not in patch: near_hole[isl[f]] = near_hole.get(isl[f], 0.0) + f.calc_area()
    base = load_pixels(os.path.join(AK, key + "_base.png")); ms = load_pixels(os.path.join(AK, key + "_ms.png"))
    best = None
    for I in sorted(near_hole, key=lambda k: -near_hole[k])[:4]:
        fit = island_fit(bm, uvl, isl, I, lever_set | set(patch), pz, py, wind)
        if fit is None: continue
        A, res, faces_I = fit
        ring_I = [f for f in ring if isl.get(f) == I]
        pick = clone_offset(key, g, lev, H0, faces_I, A, patch + ring_I, base, ms)
        if pick and (best is None or pick[0] < best[0]): best = (pick[0], pick[1], A, I, res, near_hole[I], ring_I, pick[2], pick[3], pick[4])
    if best is None:                                                    # (a wall of small islands, the AK-12's: less of it flat)
        for I in sorted(near_hole, key=lambda k: -near_hole[k])[:4]:
            fit = island_fit(bm, uvl, isl, I, lever_set | set(patch), pz, py, wind)
            if fit is None: continue
            A, res, faces_I = fit; ring_I = [f for f in ring if isl.get(f) == I]
            pick = clone_offset(key, g, lev, H0, faces_I, A, patch + ring_I, base, ms, need=0.65, shrinks=(0.5, 0.35, 0.25, 0.15))
            if pick and (best is None or pick[0] < best[0]): best = (pick[0], pick[1], A, I, res, near_hole[I], ring_I, pick[2], pick[3], pick[4])
    if best is None: raise RuntimeError(f"{key}: no clean piece of the wall's own island for the patch")
    print(f"[selector] {key}: the patch's texels (base r g b, metal, smoothness) {np.round(best[8], 3).tolist()} against the wall round the hole {np.round(best[9], 3).tolist()}", flush=True)
    best = best[:8]
    score, (k_, sh, dz, dy, zc0, yc0), A, I, res, area_I, ring, dcol = best
    def clone(co): return A @ np.array([zc0 + k_ * (co.z - zc0) + dz, yc0 + k_ * (co.y - yc0) + sh * k_ * (co.z - zc0) + dy, 1.0])
    for f in patch + ring:
        for l in f.loops: l[uvl].uv = tuple(clone(l.vert.co))
    print(f"[selector] {key}: patch and ring ({len(patch)} + {len(ring)} tris) mapped from the wall's island {I} ({area_I * 1e6:.0f} mm2 of it round the hole; fit residual {res * 2048:.2f} px) "
          f"{dz * 1000:+.1f} mm along, {dy * 1000:+.1f} mm up, shrunk to {k_:.2f}, sheared {sh:+.2f} (score {score:.4f}; largest difference of a channel's mean from the wall round it {dcol:.3f})", flush=True)

    # ---- 5. the lever's back drawn down into the wall: its open edge's vertices (the lever's own, since the split)
    x_low = x_wall - 0.0003
    rim = {v for e in back for v in e.verts}
    for v in rim: v.co.x = x_low
    print(f"[selector] {key}: the lever's open back ({len(back)} edges, {len(rim)} vertices) moved down to {(x_low - x_wall) * 1000:+.1f} mm, into the wall", flush=True)

    # ---- 6. the turn, the front end down
    th = -math.radians(sp["deg"]); c, s = math.cos(th), math.sin(th)
    lv = {v for f in lever_set for v in f.verts}
    for v in lv:
        dz_, dy_ = v.co.z - pz, v.co.y - py
        v.co.z, v.co.y = pz + dz_ * c - dy_ * s, py + dz_ * s + dy_ * c
    for f in lever_set:
        for l in f.loops:
            ny_, nz_ = l[n1].uv.y, l[n2].uv.x
            l[n1].uv.y, l[n2].uv.x = ny_ * c + nz_ * s, -ny_ * s + nz_ * c
    bm.normal_update()

    # ---- what stands of the wall through the lever where it is now (a rivet, a shelf): measured, for the report
    Vl = np.array([[tuple(l.vert.co) for l in f.loops] for f in lever_set if len(f.loops) == 3])
    Hl = height_map(g, Vl) - x_wall; through = (np.nan_to_num(H0, nan=-1) > np.nan_to_num(Hl, nan=9)) & ~np.isnan(Hl) & ~lev
    print(f"[selector] {key}: wall over the turned lever: {int(through.sum())} cells ({through.sum() * R * R * 1e6:.1f} mm2)", flush=True)

    # ---- write: the body, the bolt part empty (its name and pivot kept)
    vmap, OP, ON, OU, OT = {}, [], [], [], []
    def vid(co, n, uv):
        k = (round(co[0], 7), round(co[1], 7), round(co[2], 7), round(uv[0], 6), round(uv[1], 6), round(n[0], 4), round(n[1], 4), round(n[2], 4))
        i = vmap.get(k)
        if i is None: i = vmap[k] = len(OP); OP.append(co); ON.append(n); OU.append(uv)
        return i
    for f in bm.faces:
        ls = list(f.loops)
        for k in range(1, len(ls) - 1):
            tri = []
            for l in (ls[0], ls[k], ls[k + 1]):
                n = np.array([l[n1].uv.x, l[n1].uv.y, l[n2].uv.x]); n /= max(np.linalg.norm(n), 1e-9)
                tri.append(vid(tuple(l.vert.co), tuple(n), (l[uvl].uv.x, l[uvl].uv.y)))
            OT.append(tri)
    for t in raw: OT.append([vid(tuple(P[k]), tuple(N[k]), tuple(U[k])) for k in t])
    bm.free()
    body[2] = np.asarray(OP, np.float64) - body[1]; body[3] = np.asarray(ON); body[4] = np.asarray(OU); body[5] = np.asarray(OT, np.int32)
    bolt[2] = np.zeros((0, 3)); bolt[3] = np.zeros((0, 3)); bolt[4] = np.zeros((0, 2)); bolt[5] = np.zeros((0, 3), np.int32)
    tris1 = {p[0]: len(p[5]) for p in parts}
    t0, t1 = sum(tris0.values()), sum(tris1.values())
    print(f"[selector] {key}: triangles {tris0} = {t0} -> {tris1} = {t1} ({(t1 - t0) / t0 * 100:+.2f} %)", flush=True)
    if write:
        write_bin(path, magic, parts)
        meta["selector"] = dict(state="auto", deg=sp["deg"], pivot=[0.0, round(py, 4), round(pz, 4)], patchFrom=dict(island=int(I), shrink=k_, shear=sh, offset=[round(dz, 4), round(dy, 4)]),
                                note="the lever turned to AUTO in the mesh (Tools/blender/selector_auto.py); the bolt part's lever tab joined to the body")
        with open(jpath, "w") as jf: json.dump(meta, jf, indent=1)
    return dict(key=key, tris0=t0, tris1=t1)

def uv_islands(bm, uvl, skip):
    """UV islands of the faces: faces joined across an edge whose two ends have the same UVs on both sides."""
    par = {f: f for f in bm.faces if f not in skip}
    def find(x):
        while par[x] is not x: par[x] = par[par[x]]; x = par[x]
        return x
    for e in bm.edges:
        fs = [f for f in e.link_faces if f in par]
        if len(fs) != 2: continue
        def uvs(f): return {l.vert: l[uvl].uv.copy() for l in f.loops if l.vert in e.verts}
        u0, u1 = uvs(fs[0]), uvs(fs[1])
        if all((u0[v] - u1[v]).length < 1e-5 for v in e.verts):
            a, b = find(fs[0]), find(fs[1])
            if a is not b: par[b] = a
    roots = {}
    return {f: roots.setdefault(find(f), len(roots)) for f in par}

def island_fit(bm, uvl, isl, I, skip, pz, py, wind):
    """UV = A (z, y, 1) over the island's flat faces near the pivot (within 9 cm)."""
    rows, uvs, faces = [], [], []
    for f in bm.faces:
        if f in skip or isl.get(f) != I or f.normal.x * wind < 0.80 or f.calc_center_median().x < 0: continue
        c = f.calc_center_median()
        if abs(c.z - pz) > 0.09 or abs(c.y - py) > 0.05: continue
        faces.append(f)
        for l in f.loops: rows.append((l.vert.co.z, l.vert.co.y, 1.0)); uvs.append(tuple(l[uvl].uv))
    if len(faces) < 20: print(f"[selector]   island {I}: {len(faces)} flat faces only", flush=True); return None
    X, Y = np.asarray(rows), np.asarray(uvs); A, *_ = np.linalg.lstsq(X, Y, rcond=None); A = A.T
    res = float(np.sqrt(((X @ A.T - Y) ** 2).sum(1)).mean())
    print(f"[selector]   island {I}: {len(faces)} flat faces near the lever, affine fit residual {res * 2048:.2f} px", flush=True)
    if res > 0.0025: return None                                       # (not one flat projection: 5 texels on a 2048 sheet)
    return A, res, faces

def cells_of(g, faces):
    out = np.zeros((g.ny, g.nz), bool)
    for f in faces:
        vs = [l.vert.co for l in f.loops]; zs = [v.z for v in vs]; ys = [v.y for v in vs]
        i0, j0 = g.cell(min(zs), min(ys)); i1, j1 = g.cell(max(zs), max(ys))
        for j in range(max(j0, 0), min(j1 + 1, g.ny)):
            for i in range(max(i0, 0), min(i1 + 1, g.nz)):
                if not out[j, i] and point_in_tri(g.zc(i), g.yc(j), vs): out[j, i] = True
    return out

def clone_offset(key, g, lev, H0, faces_I, A, foot_faces, base, ms, need=0.92, shrinks=(1.0, 0.7, 0.5, 0.35, 0.25)):
    """Where the patch takes its texels from, on the same island: the hole's footprint, shrunk by s (1, 0.7, 0.5, 0.35 or
    0.25 - the steel's grain stretched, its colour the same) and moved by (dz, dy), lands on the island's flat wall
    (within 0.5 mm of it: no rivet, no hole, no lever) for 92 % of it at least, and the texels there match the wall
    round the hole (base colour, metal, smoothness) best; nearer and less shrunk is better."""
    cover = cells_of(g, faces_I)
    lvl = float(np.nanmedian(np.where(cover & ~dilate(lev, 4), H0, np.nan)))          # the island's own wall level
    flat = cover & (np.abs(np.nan_to_num(H0, nan=9.0) - lvl) < 0.0005) & ~dilate(lev, 4)
    if DEBUG_DIR:
        img = bpy.data.images.new("dbg", g.nz, g.ny); a = np.zeros((g.ny, g.nz, 4), np.float32); a[..., 3] = 1
        a[..., 0] = cover; a[..., 1] = flat; a[..., 2] = cells_of(g, foot_faces)
        img.pixels.foreach_set(a.ravel()); img.filepath_raw = os.path.join(DEBUG_DIR, f"{key}_island{len(faces_I)}.png"); img.file_format = 'PNG'; img.save(); bpy.data.images.remove(img)
    edge = dilate(lev, 40) & ~dilate(lev, 12) & flat                   # the wall round the hole (3-10 mm off it: clear of its shading), on this island
    jj, ii = np.nonzero(edge)
    if len(ii) < 50: print(f"[selector] {key}:   too little of this island round the hole ({len(ii)} cells)", flush=True); return None
    ref_uv = (A @ np.stack([g.z0 + (ii + 0.5) * R, g.y0 + (jj + 0.5) * R, np.ones(len(ii))])).T
    ref = np.concatenate([sample(base, ref_uv)[:, :3], sample(ms, ref_uv)[:, [0, 3]]], 1)
    want_m, want_s = ref.mean(0), ref.std(0)
    hj, hi_ = np.nonzero(cells_of(g, foot_faces)); hj, hi_ = hj[::8], hi_[::8]
    ci, cj = float(hi_.mean()), float(hj.mean())
    best = None; bestfl = 0.0; per = {}
    wch = np.array([1.0, 1.0, 1.0, 3.0, 3.0])                           # (the metal and the smoothness weigh most: the class)
    for sc_, sh in [(a_, b_) for a_ in shrinks for b_ in (0.0, -0.12, -0.24)]:
        fi, fj = ci + sc_ * (hi_ - ci), cj + sc_ * (hj - cj) + sh * sc_ * (hi_ - ci)
        for dyc in range(-160, 161, 8):
            for dzc in range(-240, 241, 8):
                a, b = np.round(fi + dzc).astype(int), np.round(fj + dyc).astype(int)
                if a.min() < 0 or b.min() < 0 or a.max() >= g.nz or b.max() >= g.ny: continue
                fl = flat[b, a]; m = fl.mean(); bestfl = max(bestfl, m)
                if m < need: continue
                uv = (A @ np.stack([g.z0 + (a[fl] + 0.5) * R, g.y0 + (b[fl] + 0.5) * R, np.ones(int(fl.sum()))])).T
                got = np.concatenate([sample(base, uv)[:, :3], sample(ms, uv)[:, [0, 3]]], 1)
                sc = float((np.abs(got.mean(0) - want_m) * wch).sum() + 0.5 * (np.abs(got.std(0) - want_s) * wch).sum()) \
                    + 0.004 * math.hypot(dzc, dyc) * R / 0.01 + 0.03 * (1.0 - sc_) + 0.5 * (1.0 - m)
                if sc < per.get((sc_, sh), (9,))[0]: per[(sc_, sh)] = (sc, dzc, dyc, m)
                if best is None or sc < best[0]:
                    best = (sc, (sc_, sh, dzc * R, dyc * R, g.zc(0) + ci * R, g.yc(0) + cj * R), float(np.abs(got.mean(0) - want_m).max()), got.mean(0), want_m)
    for k, v in sorted(per.items()): print(f"[selector]     shrink {k[0]:.2f} shear {k[1]:+.2f}: score {v[0]:.4f} at {v[1] * R * 1000:+.0f}, {v[2] * R * 1000:+.0f} mm, flat {v[3]:.2f}", flush=True)
    if best is None: print(f"[selector] {key}:   no place on this island takes the patch (island {int(cover.sum())} cells, flat {int(flat.sum())}, footprint {len(hi_) * 8}, best flat share {bestfl:.2f})", flush=True)
    return best

def point_in_tri(z, y, vs):
    (az, ay), (bz, by), (cz, cy) = [(v.z, v.y) for v in vs[:3]]
    d = (by - cy) * (az - cz) + (cz - bz) * (ay - cy)
    if abs(d) < 1e-14: return False
    w0 = ((by - cy) * (z - cz) + (cz - bz) * (y - cy)) / d; w1 = ((cy - ay) * (z - cz) + (az - cz) * (y - cy)) / d
    return w0 >= 0 and w1 >= 0 and w0 + w1 <= 1

def debug_picture(key, g, H0, lev, mask, pz, py):
    img = bpy.data.images.new("dbg", g.nz, g.ny); a = np.zeros((g.ny, g.nz, 4), np.float32); a[..., 3] = 1
    h = np.clip((np.nan_to_num(H0, nan=-0.002) + 0.002) / 0.006, 0, 1); a[..., 0] = a[..., 1] = a[..., 2] = h
    a[mask, 2] = 1.0; a[lev, 0] = 1.0
    i, j = g.cell(pz, py); a[max(j - 2, 0):j + 3, max(i - 2, 0):i + 3] = (0, 1, 0, 1)
    img.pixels.foreach_set(a.ravel()); img.filepath_raw = os.path.join(DEBUG_DIR, f"{key}_mask.png"); img.file_format = 'PNG'; img.save(); bpy.data.images.remove(img)

def run(keys=None, write=True):
    out = []
    for k in keys or list(SELECTORS):
        if k in SELECTORS: out.append(turn(k, write))
    return out

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    run([a for a in args if not a.startswith("--")] or None, "--dry" not in args)
