# Feature-preserving smoothing of a weapon's .bin mesh (15 Dec 2026, the HK MG5's crumpled plates).
#
# The generator's mesh folds a flat receiver plate, a grip or a box side into crooked triangles 10-25 degrees off one
# another; in the game every fold catches the sun as a dent, and the bake (bake_weapon_pbr.creases) draws each fold
# sharper than 38 degrees as a worn edge or a dark groove - the "black spots". Real edges (a rail's teeth, a plate's
# corner, a pin's shoulder) meet at 45-90 degrees.
#
# Two steps (Sun et al. 2007, "Fast and effective feature-preserving mesh denoising"):
#   1. the face normals filtered against their neighbours (faces sharing a corner), each neighbour weighted by its
#      area, its distance and how near its normal is to this one's (a Gaussian in the normals' difference): a fold of
#      15 degrees is averaged out, an edge of 60 degrees is left - neither side sees the other
#   2. the corners moved onto the planes of the filtered faces round them (only along those normals, so nothing slides
#      sideways), each corner at most MAXD from where it was: a pin or a tooth keeps its size
# Positions are welded across the UV seams first (the same place, every copy moved alike: no cracks), the UVs and the
# triangles are not touched (the texture stays where it was), and the normals are made again from the new faces:
# smooth over a plate, split where two faces turn more than 40 degrees from the corner's own faces.
#
#   python Tools/mesh_denoise.py <in.bin> <out.bin> [parts=body,cover,mag] [sigma_r=0.30] [iters=12] [maxd_mm=0.7]
import sys, os, struct, numpy as np
RADIUS = float(os.environ.get('DN_RADIUS', '1.6'))      # neighbours within this many sigma_s (0: shared corners only)
FLAT_JOIN = float(os.environ.get('DN_JOIN', '7'))        # degrees between two faces of one plate (0: no plates)
FLAT_MAX = float(os.environ.get('DN_FLAT', '12'))        # no face of a plate further than this from its mean
PLATE_MIN = float(os.environ.get('DN_PLATE', '4e-5'))    # m^2 (0.4 cm^2)
PLATE_MAXD_K = float(os.environ.get('DN_PLATEK', '1'))   # a plate's corners may move this many times maxd

def read(path):
    d = open(path, "rb").read(); assert d[:4] == b"GPMG"; o = 4; n = struct.unpack_from("<i", d, o)[0]; o += 4; parts = []
    for _ in range(n):
        ln = d[o]; nm = d[o + 1:o + 1 + ln].decode(); o += 1 + ln
        piv = np.frombuffer(d, "<f4", 3, o).copy(); o += 12
        nv, nt = struct.unpack_from("<ii", d, o); o += 8
        P = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).astype(np.float64); o += nv * 12
        N = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        U = np.frombuffer(d, "<f4", nv * 2, o).reshape(-1, 2).copy(); o += nv * 8
        T = np.frombuffer(d, "<i4", nt * 3, o).reshape(-1, 3).copy(); o += nt * 12
        parts.append([nm, piv, P, N, U, T])
    assert o == len(d), "trailing bytes"
    return parts

def write(path, parts):
    b = bytearray(b"GPMG") + struct.pack("<i", len(parts))
    for nm, piv, P, N, U, T in parts:
        e = nm.encode(); b += bytes([len(e)]) + e + np.asarray(piv, "<f4").tobytes() + struct.pack("<ii", len(P), len(T))
        b += np.asarray(P, "<f4").tobytes() + np.asarray(N, "<f4").tobytes() + np.asarray(U, "<f4").tobytes() + np.asarray(T, "<i4").tobytes()
    open(path, "wb").write(bytes(b))

def faces(X, W):
    a, b, c = X[W[:, 0]], X[W[:, 1]], X[W[:, 2]]
    n = np.cross(b - a, c - a); ar = np.linalg.norm(n, axis=1)
    return n / np.maximum(ar, 1e-15)[:, None], ar * 0.5, (a + b + c) / 3.0

def denoise(P, T, sigma_r=0.30, iters=12, vsteps=16, maxd=0.0007):
    _, weld, = np.unique(np.round(P * 200000.0).astype(np.int64), axis=0, return_inverse=True)[0:2]
    weld = weld.reshape(-1); nw = weld.max() + 1
    X0 = np.zeros((nw, 3)); X0[weld] = P; X = X0.copy()
    W = weld[T]; nf = len(W)
    # faces round each welded corner, and each face's neighbours (faces sharing a corner with it)
    vf_v = W.reshape(-1); vf_f = np.repeat(np.arange(nf), 3)
    o = np.argsort(vf_v, kind="stable"); vf_v, vf_f = vf_v[o], vf_f[o]
    start = np.searchsorted(vf_v, np.arange(nw + 1))
    pi, pj = [], []
    for k in range(3):
        v = W[:, k]; cnt = start[v + 1] - start[v]
        fi = np.repeat(np.arange(nf), cnt); idx = np.repeat(start[v], cnt) + (np.arange(cnt.sum()) - np.repeat(np.cumsum(cnt) - cnt, cnt))
        pi.append(fi); pj.append(vf_f[idx])
    pi = np.concatenate(pi); pj = np.concatenate(pj)
    n, ar, c = faces(X, W)
    ok = ar > 1e-14
    el = np.linalg.norm(X[W[:, 0]] - X[W[:, 1]], axis=1); sigma_s = max(float(np.median(el[ok])), 1e-5) * 1.5
    if RADIUS:
        # neighbours by place, not by shared corners: the generator's mesh is cracked between its pieces (half its edges
        # open), and a filter that only follows shared corners stops at every crack. A sheet's two faces are near each
        # other but face away: their normals' difference keeps them apart.
        from scipy.spatial import cKDTree
        pr = cKDTree(c).query_pairs(sigma_s * RADIUS, output_type="ndarray")
        pi = np.concatenate([pi, pr[:, 0], pr[:, 1]]); pj = np.concatenate([pj, pr[:, 1], pr[:, 0]])
    key = np.unique(pi.astype(np.int64) * nf + pj); pi = key // nf; pj = key % nf
    ws = ar[pj] * np.exp(-np.sum((c[pi] - c[pj]) ** 2, 1) / (2 * sigma_s ** 2)) * ok[pj]
    nn = n.copy()
    for _ in range(iters):
        wr = np.exp(-np.sum((nn[pi] - nn[pj]) ** 2, 1) / (2 * sigma_r ** 2))
        acc = np.zeros((nf, 3)); np.add.at(acc, pi, (ws * wr)[:, None] * nn[pj])
        L = np.linalg.norm(acc, axis=1); nn = np.where((L > 1e-12)[:, None], acc / np.maximum(L, 1e-12)[:, None], nn)
    cnt = np.bincount(vf_v, minlength=nw).astype(np.float64)
    # the flat plates: faces joined (by shared corners or by place) whose filtered normals agree within FLAT_JOIN degrees;
    # a group is a plate if every face in it lies within FLAT_MAX of the group's mean and it is over PLATE_MIN m^2 -
    # its corners then go to one plane fitted through it (a cylinder's faces chain up but fail the test and are left)
    plane_of = -np.ones(nf, np.int64); pn = np.zeros((0, 3)); pd = np.zeros(0)
    if FLAT_JOIN > 0:
        j = (np.sum(nn[pi] * nn[pj], 1) > np.cos(np.radians(FLAT_JOIN))) & (pi < pj)
        from scipy.sparse import coo_matrix
        from scipy.sparse.csgraph import connected_components
        ncomp, lab = connected_components(coo_matrix((np.ones(j.sum()), (pi[j], pj[j])), shape=(nf, nf)), directed=False)
        wsum = np.zeros((ncomp, 3)); np.add.at(wsum, lab, nn * ar[:, None]); mean = wsum / np.maximum(np.linalg.norm(wsum, axis=1), 1e-15)[:, None]
        area = np.bincount(lab, weights=ar, minlength=ncomp); nfa = np.bincount(lab, minlength=ncomp)
        dev = np.zeros(ncomp); np.maximum.at(dev, lab, np.degrees(np.arccos(np.clip(np.sum(nn * mean[lab], 1), -1, 1))))
        isplate = (area > PLATE_MIN) & (nfa >= 6) & (dev < FLAT_MAX)
        ids = -np.ones(ncomp, np.int64); ids[isplate] = np.arange(isplate.sum())
        plane_of = ids[lab]; pn = mean[isplate]
        # the plane's offset: the area-weighted mean of its faces' centres along its normal
        sel = plane_of >= 0; num = np.bincount(plane_of[sel], weights=ar[sel] * np.sum(c[sel] * pn[plane_of[sel]], 1), minlength=len(pn))
        pd = num / np.maximum(np.bincount(plane_of[sel], weights=ar[sel], minlength=len(pn)), 1e-15)
        nn = np.where(sel[:, None], pn[np.maximum(plane_of, 0)], nn)
        print(f"    plates: {len(pn)} ({sel.sum()} of {nf} faces, {ar[sel].sum() / ar.sum() * 100:.0f}% of the area)")
    inplate = np.zeros(nw, bool)
    for k in range(3): inplate[W[plane_of >= 0, k]] = True
    lim = np.where(inplate, maxd * PLATE_MAXD_K, maxd)
    # a corner moves at most a fifth of its shortest edge: a small part (a pin, a sight's drum, a tooth) keeps its shape
    # and no thin triangle folds over
    emin = np.full(nw, np.inf)
    for a_, b_ in ((0, 1), (1, 2), (2, 0)):
        L_ = np.linalg.norm(X0[W[:, a_]] - X0[W[:, b_]], axis=1); np.minimum.at(emin, W[:, a_], L_); np.minimum.at(emin, W[:, b_], L_)
    lim = np.minimum(lim, 0.2 * emin)
    for _ in range(vsteps):
        _, ar2, c = faces(X, W)
        d = np.zeros((nw, 3))
        for k in range(3):
            v = W[:, k]; off = np.sum(nn * (c - X[v]), 1)
            if len(pn): off = np.where(plane_of >= 0, pd[np.maximum(plane_of, 0)] - np.sum(nn * X[v], 1), off)
            np.add.at(d, v, nn * off[:, None] * (ar2 > 1e-14)[:, None])
        X = X + d / np.maximum(cnt, 1)[:, None]
        m = X - X0; L = np.linalg.norm(m, axis=1); over = L > lim
        X[over] = X0[over] + m[over] * (lim[over] / L[over])[:, None]
    moved = np.linalg.norm(X - X0, axis=1)
    # the faces that still turned over (a corner pulled by two planes): their corners put back where they were
    for _ in range(4):
        n1, _, _ = faces(X, W); bad = np.sum(n1 * n, 1) < 0.5
        if not bad.any(): break
        X[np.unique(W[bad])] = X0[np.unique(W[bad])]
    moved = np.linalg.norm(X - X0, axis=1)
    # the light's normal per face: a small face (under 2 mm across) keeps its own, a large one takes the filtered one
    el3 = np.max([np.linalg.norm(X[W[:, a_]] - X[W[:, b_]], axis=1) for a_, b_ in ((0, 1), (1, 2), (2, 0))], axis=0)
    k_ = np.clip((el3 - 0.002) / 0.003, 0, 1)[:, None]; n1, _, _ = faces(X, W)
    nn = n1 * (1 - k_) + nn * k_; nn /= np.maximum(np.linalg.norm(nn, axis=1), 1e-15)[:, None]
    nn = np.where((np.sum(nn * n1, 1) < 0.3)[:, None], n1, nn)
    return X[weld], W, moved, n, nn

def normals(Pn, T, deg=40.0, face_n=None):
    """Per corner: the faces round its place that turn less than deg from the corner's own faces, area-weighted.
    face_n: the faces' filtered normals (a plate's faces all its one normal: it lights as one flat plate)."""
    _, weld = np.unique(np.round(Pn * 200000.0).astype(np.int64), axis=0, return_inverse=True); weld = weld.reshape(-1)
    nw = weld.max() + 1; W = weld[T]
    a, b, c = Pn[T[:, 0]], Pn[T[:, 1]], Pn[T[:, 2]]; fn = np.cross(b - a, c - a)        # area-weighted
    if face_n is not None: fn = face_n * np.linalg.norm(fn, axis=1)[:, None]
    own = np.zeros((len(Pn), 3))
    for k in range(3): np.add.at(own, T[:, k], fn)
    own /= np.maximum(np.linalg.norm(own, axis=1), 1e-15)[:, None]
    # every (corner copy, face round its place) pair
    vf_v = W.reshape(-1); vf_f = np.repeat(np.arange(len(T)), 3); o = np.argsort(vf_v, kind="stable"); vf_v, vf_f = vf_v[o], vf_f[o]
    start = np.searchsorted(vf_v, np.arange(nw + 1)); cnt = start[weld + 1] - start[weld]
    ci = np.repeat(np.arange(len(Pn)), cnt); idx = np.repeat(start[weld], cnt) + (np.arange(cnt.sum()) - np.repeat(np.cumsum(cnt) - cnt, cnt))
    f = vf_f[idx]; fu = fn[f] / np.maximum(np.linalg.norm(fn[f], axis=1), 1e-15)[:, None]
    keep = np.sum(fu * own[ci], 1) > np.cos(np.radians(deg))
    acc = np.zeros((len(Pn), 3)); np.add.at(acc, ci[keep], fn[f[keep]])
    L = np.linalg.norm(acc, axis=1); acc = np.where((L > 1e-15)[:, None], acc / np.maximum(L, 1e-15)[:, None], own)
    return acc.astype(np.float32)

def fold_stats(P, T):
    """Share of the interior edges whose faces meet at 8-35 degrees (folds) and over 35 (edges)."""
    _, weld = np.unique(np.round(P * 200000.0).astype(np.int64), axis=0, return_inverse=True); weld = weld.reshape(-1); W = weld[T]
    X = np.zeros((weld.max() + 1, 3)); X[weld] = P
    n, ar, _ = faces(X, W)
    e = np.concatenate([W[:, [0, 1]], W[:, [1, 2]], W[:, [2, 0]]]); f = np.tile(np.arange(len(W)), 3)
    k = np.minimum(e[:, 0], e[:, 1]).astype(np.int64) * (W.max() + 1) + np.maximum(e[:, 0], e[:, 1]); o = np.argsort(k, kind="stable"); k, f = k[o], f[o]
    p = np.nonzero(k[1:] == k[:-1])[0]; ang = np.degrees(np.arccos(np.clip(np.sum(n[f[p]] * n[f[p + 1]], 1), -1, 1)))
    return len(ang), float(np.mean((ang > 8) & (ang < 35))), float(np.mean(ang >= 35))

if __name__ == "__main__":
    src, dst = sys.argv[1], sys.argv[2]
    want = (sys.argv[3] if len(sys.argv) > 3 else "body,cover,mag").split(",")
    sr = float(sys.argv[4]) if len(sys.argv) > 4 else 0.30; it = int(sys.argv[5]) if len(sys.argv) > 5 else 12
    md = (float(sys.argv[6]) if len(sys.argv) > 6 else 0.7) / 1000.0
    parts = read(src)
    for p in parts:
        nm, piv, P, N, U, T = p
        if nm not in want or len(T) == 0: continue
        e0, f0, s0 = fold_stats(P, T)
        Pn, W, moved, n0, nn = denoise(P, T, sr, it, maxd=md)
        p[2] = Pn; p[3] = normals(Pn, T, face_n=nn)
        e1, f1, s1 = fold_stats(Pn, T)
        print(f"{nm}: {len(T)} tris; folds (8-35 deg) {f0 * 100:.1f}% -> {f1 * 100:.1f}% of {e0} edges, edges over 35 deg {s0 * 100:.1f}% -> {s1 * 100:.1f}%; "
              f"corners moved median {np.median(moved) * 1000:.3f} mm, 99th {np.percentile(moved, 99) * 1000:.3f}, max {moved.max() * 1000:.3f} mm")
    write(dst, parts)
