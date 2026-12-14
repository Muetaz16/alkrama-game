# Which way every shell of a weapon's .bin faces, tested from outside (13 Dec 2026).
#   blender -b --python Tools/blender/fix_bin_winding.py -- [--write] <file.bin> ...
# A shell wound inside out is drawn (the weapons' materials draw both sides) but lit by a normal that points into the gun:
# it shows the sky like a mirror, in the shade too - the pale barrels and trays of the machine guns. Blender's own
# "recalculate outside" decides by each island's outermost face and is wrong for thin, open islands.
# The test: from every triangle a fan of rays along its normal and a fan against it; the side whose rays leave the gun is
# the outside. A patch (triangles wound alike across their shared edges) whose area says "inside out" by 2 to 1 is turned:
# its triangles' winding and its normals.
import sys, struct, math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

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
    assert o == len(d), (o, len(d))
    return d[:4], parts

def write_bin(path, magic, parts):
    out = bytearray(magic) + struct.pack("<i", len(parts))
    for nm, piv, P, N, U, T in parts:
        b = nm.encode(); out += bytes([len(b)]) + b + piv.astype("<f4").tobytes() + struct.pack("<ii", len(P), len(T))
        out += P.astype("<f4").tobytes() + N.astype("<f4").tobytes() + U.astype("<f4").tobytes() + T.astype("<i4").tobytes()
    open(path, "r+b").write(out) if False else open(path, "wb").write(out)

def patches(P, T):
    """Triangles joined across an edge they walk in opposite directions - one consistently wound patch. A shell fused from
    pieces wound both ways (the M240B is 5 shells) falls into its pieces here."""
    q = np.round(P / 2e-5).astype(np.int64); _, inv = np.unique(q, axis=0, return_inverse=True); inv = inv.ravel(); W = inv[T]
    par = list(range(len(T)))
    def find(x):
        while par[x] != x: par[x] = par[par[x]]; x = par[x]
        return x
    edges = {}
    for ti, (a, b, c) in enumerate(W.tolist()):
        for u, v in ((a, b), (b, c), (c, a)):
            if u != v: edges.setdefault((u, v), []).append(ti)
    for (u, v), ts in edges.items():
        if u < v or (v, u) not in edges:
            back = edges.get((v, u))
            if back and len(ts) == 1 and len(back) == 1:
                ra, rb = find(ts[0]), find(back[0])
                if ra != rb: par[rb] = ra
    root = np.array([find(x) for x in range(len(T))]); _, lab = np.unique(root, return_inverse=True)
    return lab                                          # per triangle

def run(files, write):
    fan = [(0.0, 0.0)] + [(math.radians(38.0), math.radians(a)) for a in (0, 72, 144, 216, 288)] + [(math.radians(65.0), math.radians(a)) for a in (36, 108, 180, 252, 324)]
    for path in files:
        magic, parts = read_bin(path)
        verts = []; polys = []; base = 0
        for nm, piv, P, N, U, T in parts:
            W = P + piv
            verts += [Vector(v) for v in W.tolist()]; polys += (T + base).tolist(); base += len(P)
        bvh = BVHTree.FromPolygons(verts, polys, all_triangles=True, epsilon=0.0)
        print(path.replace("\\", "/").split("/")[-1], flush=True)
        changed = False
        for part in parts:
            nm, piv, P, N, U, T = part; W = P + piv
            if len(T) == 0: continue                      # (a part the build left empty: a rifle with no handle cut clear)
            a, b, c = W[T[:, 0]], W[T[:, 1]], W[T[:, 2]]; fn = np.cross(b - a, c - a); area = np.linalg.norm(fn, axis=1) * 0.5
            # (Unity's winding is clockwise: the face's outward side is the one its vertex normals point to)
            vn = N[T].sum(1); sgn = np.where((fn * vn).sum(1) >= 0, 1.0, -1.0); fnu = fn * sgn[:, None]
            ln = np.linalg.norm(fnu, axis=1); ok = ln > 1e-12; fnu[ok] /= ln[ok, None]
            cen = (a + b + c) / 3.0
            vote = np.zeros(len(T))                      # +: the normal's side is open; -: the other side is
            for i in np.nonzero(ok)[0]:
                n = Vector(fnu[i].tolist()); t = n.orthogonal().normalized(); bt = n.cross(t); o = Vector(cen[i].tolist()); s = 0
                for th, ph in fan:
                    d = (n * math.cos(th) + (t * math.cos(ph) + bt * math.sin(ph)) * math.sin(th)).normalized()
                    if bvh.ray_cast(o + d * 2e-4, d)[0] is None: s += 1
                    if bvh.ray_cast(o - d * 2e-4, -d)[0] is None: s -= 1
                vote[i] = s
            tl = patches(W, T); nc = tl.max() + 1
            out_a = np.bincount(tl, weights=area * (vote >= 3), minlength=nc); in_a = np.bincount(tl, weights=area * (vote <= -3), minlength=nc); tot_a = np.bincount(tl, weights=area, minlength=nc)
            turn = (in_a > 2.0 * out_a) & (in_a > 0.15 * tot_a)
            mixed = (in_a > 0.15 * tot_a) & (out_a > 0.15 * tot_a) & ~turn
            face_in = area[vote <= -3].sum() / area.sum() * 100; ft = turn[tl]; left = area[(vote <= -3) & ~ft].sum() / area.sum() * 100
            print(f"  {nm:14s} tris {len(T):6d} patches {nc:5d} | faces whose back is the open side {face_in:5.1f}% of area | patches to turn {int(turn.sum()):4d} = {tot_a[turn].sum() / area.sum() * 100:5.1f}% | left facing in after it {left:4.1f}% (in patches that face both ways {in_a[mixed].sum() / area.sum() * 100:4.1f}%)", flush=True)
            if write and turn.any():
                # (a vertex used by a turned triangle and by one that stays: the turned one takes its own copy)
                used_stay = np.zeros(len(P), bool); used_stay[T[~ft].ravel()] = True
                used_turn = np.zeros(len(P), bool); used_turn[T[ft].ravel()] = True
                both = np.nonzero(used_stay & used_turn)[0]
                if len(both):
                    remap = np.arange(len(P)); remap[both] = len(P) + np.arange(len(both))
                    P = np.concatenate([P, P[both]]); N = np.concatenate([N, N[both]]); U = np.concatenate([U, U[both]])
                    T[ft] = remap[T[ft]]; used_turn = np.zeros(len(P), bool); used_turn[T[ft].ravel()] = True
                T[ft] = T[ft][:, [0, 2, 1]]; N[used_turn] *= -1.0
                part[2] = P; part[3] = N; part[4] = U; part[5] = T; changed = True
        if write and changed: write_bin(path, magic, parts); print("  written", flush=True)

def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    run([a for a in args if not a.startswith("--")], "--write" in args)

if __name__ == "__main__": main()
