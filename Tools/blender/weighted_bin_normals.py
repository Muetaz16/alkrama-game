# Weighted normals on a weapon's .bin (13 Dec 2026, defect 247).
#   python Tools/blender/weighted_bin_normals.py [--write] [--power 2] [--split 62] <file.bin> ...
# The build's normals are area-weighted over the faces within 62 deg of each face: a 45-deg chamfer between two big flat
# faces is within reach of both and keeps its own 45-deg direction - a flat band that faces the sky and sparkles in a
# close sunlit view (the M249's rail teeth, its covers' edges). Weighted normals (as Blender's Weighted Normal modifier,
# "face area"): every corner takes its normal from the faces at its vertex weighted by area to a power, so where a small
# chamfer meets a big face its corner takes the big face's normal and the chamfer turns smoothly from one big face to the
# other instead of standing flat. Corners more than 'split' degrees from a face are never mixed in (a 90-deg edge stays
# a 90-deg edge). Positions, UVs and triangles are untouched; only the normals are rewritten.
import sys, struct
import numpy as np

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
    open(path, "wb").write(out)

def weighted(P, N, T, power=2.0, split=62.0):
    """New per-vertex normals (the .bin's vertices are already split where the normals break: one normal per vertex)."""
    a, b, c = P[T[:, 0]], P[T[:, 1]], P[T[:, 2]]
    fn = np.cross(b - a, c - a); ar = np.linalg.norm(fn, axis=1); fnu = fn / np.maximum(ar, 1e-20)[:, None]
    # the .bin's winding is clockwise seen from outside (Unity): the cross product points in; follow the stored normals
    sgn = np.sign((fnu * (N[T[:, 0]] + N[T[:, 1]] + N[T[:, 2]])).sum(1)); sgn[sgn == 0] = 1; fnu *= sgn[:, None]
    w = np.power(np.maximum(ar * 0.5, 1e-20), power)
    q = np.round(P / 2e-5).astype(np.int64); _, weld = np.unique(q, axis=0, return_inverse=True); weld = weld.ravel()
    # every (welded vertex, face) incidence
    vi = T.ravel(); fi = np.repeat(np.arange(len(T)), 3); wv = weld[vi]
    order = np.argsort(wv, kind="stable"); wv_s, fi_s, vi_s = wv[order], fi[order], vi[order]
    starts = np.r_[0, np.nonzero(np.diff(wv_s))[0] + 1, len(wv_s)]
    cos_s = np.cos(np.radians(split)); newN = N.copy(); changed = 0; turn = []
    for s, e in zip(starts[:-1], starts[1:]):
        fs = fi_s[s:e]; vs = vi_s[s:e]
        F = fnu[fs]; W = w[fs]
        for k in range(e - s):
            v = vs[k]
            ref = N[v] / max(np.linalg.norm(N[v]), 1e-12)
            m = (F @ ref) >= cos_s                       # the faces this vertex's own smoothing group takes in
            if not m.any(): continue
            acc = (F[m] * W[m, None]).sum(0); ln = np.linalg.norm(acc)
            if ln < 1e-20: continue
            nn = acc / ln
            d = float(np.degrees(np.arccos(np.clip(nn @ ref, -1, 1))))
            if d > 0.5: changed += 1; turn.append(d)
            newN[v] = nn
    return newN, changed, (np.percentile(turn, [50, 95, 100]) if turn else [0, 0, 0])

if __name__ == "__main__":
    args = sys.argv[1:]; write = "--write" in args; power, split = 2.0, 62.0
    if "--power" in args: power = float(args[args.index("--power") + 1])
    if "--split" in args: split = float(args[args.index("--split") + 1])
    files = [x for x in args if x.endswith(".bin")]
    for path in files:
        magic, parts = read_bin(path)
        for p in parts:
            newN, ch, (p50, p95, pmx) = weighted(p[2], p[3], p[5], power, split)
            print(f"{path.split('/')[-1]} {p[0]:8s} {len(p[2]):6d} verts: {ch} normals turned (median {p50:.1f}, 95th {p95:.1f}, most {pmx:.1f} deg)")
            p[3] = newN.astype(np.float32)
        if write: write_bin(path, magic, parts); print("  written", path)
