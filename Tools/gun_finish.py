"""The last step over a gun's .bin before it is installed (16 Dec 2026, from the reload pictures):
 - a rifle's magazine was cut off on a plane that runs through the magazine well's lip, so the lip came away with the magazine in
   the hand as a wide dark board. The lip's faces go back to the body; the magazine gets a neck going up into the well - a
   shoulder, feed lips, a follower - and the body a hollow well in place of its closing plate.
 - the PKP's and the M240B's top covers were closed underneath by one flat plate: it is sunk into the cover, a stamped shell.
finish(src, dst, key, meta) -> {'magMouth': [top, rear, front]} for a rifle."""
import os, struct, numpy as np, cv2
def load(p):
    b = open(p, 'rb').read(); n, = struct.unpack_from('<i', b, 4); o = 8; r = {}
    for _ in range(n):
        l = b[o]; nm = b[o + 1:o + 1 + l].decode(); o += 1 + l; pv = np.frombuffer(b, '<f4', 3, o).astype(float); nv, nt = struct.unpack_from('<ii', b, o + 12); o += 20
        P = np.frombuffer(b, '<f4', nv * 3, o).reshape(-1, 3).astype(float) + pv; o += nv * 12; N = np.frombuffer(b, '<f4', nv * 3, o).reshape(-1, 3).astype(float); o += nv * 12
        U = np.frombuffer(b, '<f4', nv * 2, o).reshape(-1, 2).astype(float); o += nv * 8; T = np.frombuffer(b, '<i4', nt * 3, o).reshape(-1, 3).copy(); o += nt * 12; r[nm] = [pv, P, N, U, T]
    assert o == len(b), (o, len(b)); return b[:4], r
def save(p, magic, r):
    out = [magic, struct.pack('<i', len(r))]
    for nm, (pv, P, N, U, T) in r.items():
        u = np.unique(T); m = np.zeros(len(P), int); m[u] = np.arange(len(u)); P, N, U, T = P[u], N[u], U[u], m[T]; q = nm.encode()
        out += [bytes([len(q)]), q, pv.astype('<f4').tobytes(), struct.pack('<ii', len(P), len(T)), (P - pv).astype('<f4').tobytes(), N.astype('<f4').tobytes(), U.astype('<f4').tobytes(), T.astype('<i4').tobytes()]
    put(p, b''.join(out))
def put(p, d):
    import time
    for k in range(60):                      # (another program may hold the file for a moment)
        try:
            with open(p, 'r+b' if os.path.exists(p) else 'wb') as f: f.write(d); f.truncate()
            return
        except OSError:
            if k == 59: raise
            time.sleep(2)
def faces(m): a = m[1][m[4]]; f = np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]); l = np.linalg.norm(f, axis=1); return a, f / np.maximum(l, 1e-14)[:, None], l / 2
def add(m, P, N, U, T): T = np.asarray(T) + len(m[1]); m[1] = np.vstack([m[1], P]); m[2] = np.vstack([m[2], N]); m[3] = np.vstack([m[3], U]); m[4] = np.vstack([m[4], T])
class Patch:
    """faces made in code, all on one small clean spot of the sheet"""
    def __init__(s, uv, px): s.uv, s.px, s.P, s.N, s.U, s.T = uv, px, [], [], [], []
    def quad(s, a, b, c, d, want):
        P = np.array([a, b, c, d], float); n = np.cross(P[1] - P[0], P[2] - P[0]) + np.cross(P[2] - P[0], P[3] - P[0]); L = np.linalg.norm(n)
        if L < 1e-12: return
        n /= L; t = [[0, 1, 2], [0, 2, 3]]
        if n @ np.asarray(want, float) < 0: n = -n; t = [[0, 2, 1], [0, 3, 2]]
        i = len(s.P) * 4; s.P.append(P); s.N.append(np.repeat(n[None], 4, 0)); s.U.append(s.uv + np.array([[0, 0], [1, 0], [1, 1], [0, 1]]) * s.px); s.T += [[i + k for k in q] for q in t]
    def band(s, A, B, out):
        n = len(A); c = (A.mean(0) + B.mean(0)) / 2
        for i in range(n): j = (i + 1) % n; s.quad(A[i], A[j], B[j], B[i], ((A[i] + A[j]) / 2 - c) * [1, 0, 1] * out)
    def flat(s, A, up):
        c = A.mean(0)
        for i in range(len(A)): s.quad(c, A[i], A[(i + 1) % len(A)], A[(i + 1) % len(A)], (0, up, 0))
    def to(s, m): add(m, np.vstack(s.P), np.vstack(s.N), np.vstack(s.U), s.T)
def ring(hw, z0, z1, y, r=.003, k=4):
    c = []
    for sx, sz, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        for i in range(k + 1): a = np.radians(a0 + 90 * i / k); c.append((sx * (hw - r) + r * np.cos(a), (z1 - r if sz > 0 else z0 + r) + r * np.sin(a)))
    return np.array([(x, y(z) if callable(y) else y, z) for x, z in c])
def rifle(r, key, j, lum):
    body, mag = r['body'], r['mag']; rr, fr = np.array(j['magRear'], float), np.array(j['magFront'], float); sl = (fr[1] - rr[1]) / (fr[2] - rr[2]); co = 1 / np.hypot(1, sl)
    # the plane it was cut on, off the closing plate itself: the most area on one slope and offset
    a, fn, ar = faces(mag); c = a.mean(1); q = np.where((fn[:, 1] > .85) & (np.abs(fn[:, 0]) < .06) & (c[:, 1] > mag[1][:, 1].max() - .035) & (np.abs(-fn[:, 2] / np.maximum(fn[:, 1], .1) - sl) < .25))[0]; best = (0, sl, rr[1])
    for i in q[np.argsort(-ar[q])[:60]]:
        s_ = -fn[i, 2] / fn[i, 1]; y_ = c[i, 1] - s_ * (c[i, 2] - rr[2]); w_ = ar[q][(np.abs(c[q, 1] - y_ - s_ * (c[q, 2] - rr[2])) < .0004) & (fn[q] @ fn[i] > .9995)].sum()
        if w_ > best[0]: best = (w_, s_, y_)
    print(f"  plane: slope {sl:.3f} -> {best[1]:.3f}, rear {rr[1]:.4f} -> {best[2]:.4f}, {best[0] * 1e6:.0f} mm2"); sl = best[1]; rr = np.array([0, best[2], rr[2]]); fr = np.array([0, best[2] + sl * (fr[2] - rr[2]), fr[2]]); co = 1 / np.hypot(1, sl)
    a, fn, ar = faces(mag); dep = lambda p: (rr[1] + sl * (p[..., 2] - rr[2]) - p[..., 1]) * co           # depth under the cut
    cap = (fn @ [0, co, -sl * co] > .97) & (np.abs(dep(a)).max(1) < .0012); off = 0
    D = dep(mag[1]); hx0 = np.percentile(np.abs(mag[1][(D > .030) & (D < .060), 0]), 98)
    wide = np.abs(a[..., 0]).max(1) > hx0 + .0012; lipd = np.percentile(dep(a)[wide & (dep(a).max(1) < .035)].max(1), 98) if wide.any() else 0
    ds = np.arange(lipd + .004, lipd + .040, .003); lo, hi = [], []
    for d in ds: s = np.abs(D - d) < .0025; lo.append(np.percentile(mag[1][s, 2], 1)); hi.append(np.percentile(mag[1][s, 2], 99))
    zl, zh = np.polyfit(ds, lo, 1), np.polyfit(ds, hi, 1); Z0, Z1 = (lambda d: np.polyval(zl, d)), (lambda d: np.polyval(zh, d))
    da = dep(a); ends = (a[..., 2] < Z0(da) - .0012) | (a[..., 2] > Z1(da) + .0012); lip = ~cap & (wide | ends.any(1)) & (da.max(1) < max(lipd, 0) + .0015)
    ds_ = np.arange(lipd + .004, D.max() - .003, .004); lo_, hi_ = (np.array([np.percentile(mag[1][np.abs(D - d) < .003, 2], q_) for d in ds_]) for q_ in (1, 99))
    # the neck no wider than the well's own walls allow
    b, bn, ba = faces(body); bc = b.mean(1); hw = []; xc = float(np.median(mag[1][D > .03, 0]))      # (a ray out to each side at every 2 mm: the thinnest place counts, a pressed panel too)
    for sx in (1, -1):
        w_ = np.where((bn[:, 0] * sx > .3) & (bc[:, 0] * sx > .006) & (b[..., 1].max(1) > min(rr[1], fr[1])) & (b[..., 1].min(1) < max(rr[1], fr[1]) + .034))[0]; B2 = b[w_][:, :, 1:]
        e0, e1 = B2[:, 1] - B2[:, 0], B2[:, 2] - B2[:, 0]; den = e0[:, 0] * e1[:, 1] - e0[:, 1] * e1[:, 0]; den = np.where(np.abs(den) < 1e-14, 1e-14, den)
        for z in np.arange(Z0(0) + .006, Z1(0) - .006, .002):
            for y in np.arange(rr[1] + sl * (z - rr[2]) + .003, max(rr[1], fr[1]) + .029, .002):
                q = np.array([y, z]) - B2[:, 0]; u = (q[:, 0] * e1[:, 1] - q[:, 1] * e1[:, 0]) / den; v = (e0[:, 0] * q[:, 1] - e0[:, 1] * q[:, 0]) / den; h_ = (u >= -.001) & (v >= -.001) & (u + v <= 1.001)
                if h_.any(): x_ = b[w_[h_]][:, :, 0]; hw.append(float((x_[:, 0] + u[h_] * (x_[:, 1] - x_[:, 0]) + v[h_] * (x_[:, 2] - x_[:, 0])).__mul__(sx).max()) - sx * xc)
    print("  walls, mm", np.round(np.percentile(hw, [0, .5, 2, 5, 10, 50]) * 1e3, 1)); hw = [np.percentile(hw, 2)] if hw else []
    wall = min(hw) if hw else hx0 + .004; hn = min(hx0 - .0010, wall - .0010); top = max(rr[1], fr[1]) + .026
    # and no longer than its rear and front walls: rays fore and aft at the neck's height
    def ends_(sgn, zc):
        w_ = np.where((bn[:, 2] * sgn > .3) & (np.abs(bc[:, 2] - zc) < .02) & (b[..., 1].max(1) > min(rr[1], fr[1])) & (b[..., 1].min(1) < top + .006))[0]; B2 = b[w_][:, :, :2]; out_ = []
        e0, e1 = B2[:, 1] - B2[:, 0], B2[:, 2] - B2[:, 0]; den = e0[:, 0] * e1[:, 1] - e0[:, 1] * e1[:, 0]; den = np.where(np.abs(den) < 1e-14, 1e-14, den)
        for x in np.linspace(-hn, hn, 7) + xc:
            for y in np.arange(rr[1] + sl * (zc - rr[2]) + .002, top + .004, .0015):
                q = np.array([x, y]) - B2[:, 0]; u = (q[:, 0] * e1[:, 1] - q[:, 1] * e1[:, 0]) / den; v = (e0[:, 0] * q[:, 1] - e0[:, 1] * q[:, 0]) / den; h_ = (u >= -.001) & (v >= -.001) & (u + v <= 1.001)
                if h_.any(): z_ = b[w_[h_]][:, :, 2]; z_ = z_[:, 0] + u[h_] * (z_[:, 1] - z_[:, 0]) + v[h_] * (z_[:, 2] - z_[:, 0]); out_.append(z_.max() if sgn > 0 else z_.min())
        return np.percentile(out_, 3 if sgn > 0 else 97) if len(out_) > 5 else None
    zr, zf = ends_(-1, Z0(0)), ends_(1, Z1(0)); ir = max(.0015, (zr or -9) + .0018 - min(Z0(-.026), Z0(0))); if_ = max(.0015, max(Z1(-.026), Z1(0)) - (zf or 9) + .0018); print(f"  rear wall {zr}, front {zf}: neck in by {ir * 1e3:.1f} and {if_ * 1e3:.1f} mm")
    bcap = (bn @ [0, -co, sl * co] > .97) & (np.abs(dep(b)).max(1) < .0012) & (bc[:, 2] > Z0(0) - .03) & (bc[:, 2] < Z1(0) + .03)
    T = mag[4]; L = T[lip]; mag[4] = T[~cap & ~lip]; body[4] = body[4][~bcap]; add(body, mag[1], mag[2], mag[3], L)
    # a sliver of the magazine's own back edge was left with the body, behind the cutting plane: it goes with the magazine
    K = np.unique(np.round(body[1] / 5e-5).astype(np.int64), axis=0, return_inverse=True)[1].ravel(); par = np.arange(K.max() + 1)
    def root(i):
        while par[i] != i: par[i] = par[par[i]]; i = par[i]
        return i
    db = dep(body[1]); low = np.where((dep(body[1][body[4]]).min(1) > lipd + .004) & (np.abs(body[1][body[4]][..., 0]).max(1) < hx0 + .003) & (body[1][body[4]][..., 2].min(1) > mag[1][:, 2].min() - .015) & (body[1][body[4]][..., 2].max(1) < mag[1][:, 2].max() + .01))[0]
    f = np.ones(len(body[4]), bool); f[low] = False; high = set(K[body[4][f]].ravel().tolist())
    for t in low: x, y, z = (root(K[v]) for v in body[4][t]); par[y] = x; par[root(z)] = root(x)
    bad = {}; size = {}
    for t in low:
        q = root(K[body[4][t][0]]); V_ = body[1][body[4][t]]; z0m = np.interp(dep(V_.mean(0)), ds_, lo_); bad[q] = bad.get(q, 0) + (V_.mean(0)[2] < z0m - .004 or V_.mean(0)[2] > np.interp(dep(V_.mean(0)), ds_, hi_) + .004); size[q] = size.get(q, 0) + 1
    mv = np.array([t for t in low if bad[root(K[body[4][t][0]])] < .25 * size[root(K[body[4][t][0]])]], int)
    if len(mv): T = body[4][mv]; k = np.ones(len(body[4]), bool); k[mv] = False; body[4] = body[4][k]; add(mag, body[1], body[2], body[3], T)
    print(f"  {len(mv)} of {len(low)} low faces given to the magazine")
    # a clean spot for the neck: the biggest flat side faces' middle colour; for the well: the darkest
    h, w = lum.shape; at = lambda uv: lum[np.clip(((1 - uv[:, 1]) * h).astype(int), 0, h - 1), np.clip((uv[:, 0] * w).astype(int), 0, w - 1)]
    a, fn, ar = faces(mag); uvc = mag[3][mag[4]].mean(1); q = np.where((np.abs(fn[:, 0]) > .9) & (ar > np.percentile(ar, 90)))[0]; l = at(uvc[q]); q = q[np.argsort(np.abs(l - np.median(l)))[0]]; mu = uvc[q]
    b, bn, ba = faces(body); uvb = body[3][body[4]].mean(1); q = np.where(ba > np.percentile(ba, 60))[0]; l = at(uvb[q]); bu = uvb[q[np.argmin(l)]]; px = 2 / w
    pl = lambda d: (lambda z: rr[1] + sl * (z - rr[2]) - d / co); S = np.array([1, 1, 1.]); X = np.array([xc, 0, 0])
    R = lambda hw_, g, d, y, rad=.003: ring(hw_, Z0(d) - g, Z1(d) + g, y, rad) + X; N_ = lambda hw_, g, d, y, rad=.003: ring(hw_, Z0(d) + ir - g, Z1(d) - if_ + g, y, rad) + X
    m = Patch(mu, px); A, B = R(hx0 - .0006, -.0004, lipd + .006, pl(lipd + .006)), R(hx0 - .0006, -.0004, -.001, pl(-.001)); C, E = N_(hn, 0, -.001, pl(-.001)), N_(hn, 0, -.026, top - .0015)
    m.band(A, B, 1); m.band(B, C, 1); [m.quad(B[i], B[(i + 1) % len(B)], C[(i + 1) % len(B)], C[i], (0, 1, 0)) for i in range(len(B))] if 0 else None; m.band(C, E, 1)
    I, F = N_(hn - .0008, -.0010, -.026, top - .0015, .002), N_(hn - .0008, -.0010, -.026, top - .014, .002); [m.quad(E[i], E[(i + 1) % len(E)], I[(i + 1) % len(E)], I[i], (0, 1, 0)) for i in range(len(E))]; m.band(F, I, -1)
    if key not in ('hk417', 'g36k'): m.flat(F, 1)                                    # (the follower; the clear magazines show their whole column)
    z0, z1 = Z0(-.026) + ir + .003, Z0(-.026) + (Z1(-.026) - Z0(-.026)) * .62                 # the feed lips: folded in over the top rounds from both sides
    for sx in (1, -1):
        p = [(hn, top - .0035), (hn - .0006, top - .0008), (hn - .0022, top), (hn - .0046, top - .0003)]; i_ = [(x - .0009 if k < 2 else x, y - .0011) for k, (x, y) in enumerate(p)]
        v = lambda t, z: (xc + sx * t[0], t[1], z)
        for k in range(3): m.quad(v(p[k], z0), v(p[k], z1), v(p[k + 1], z1), v(p[k + 1], z0), (sx * (1 - k / 2), k, 0)); m.quad(v(i_[k], z0), v(i_[k], z1), v(i_[k + 1], z1), v(i_[k + 1], z0), (-sx, -k, 0)); m.quad(v(p[k], z1), v(p[k + 1], z1), v(i_[k + 1], z1), v(i_[k], z1), (0, 0, 1)); m.quad(v(p[k], z0), v(p[k + 1], z0), v(i_[k + 1], z0), v(i_[k], z0), (0, 0, -1))
        m.quad(v(p[3], z0), v(p[3], z1), v(i_[3], z1), v(i_[3], z0), (-sx, 0, 0))
    m.to(mag)
    g = Patch(bu, px); A, B = R(hx0 + .0004, .0004, lipd - .0022, pl(max(lipd - .0022, 0))), R(hx0 + .0004, .0004, -.0005, pl(-.0005)); C, E = N_(hn + .0005, .0008, -.0005, pl(-.0005)), N_(hn + .0005, .0008, -.026, top + .003)
    g.band(A, B, -1); [g.quad(B[i], B[(i + 1) % len(B)], C[(i + 1) % len(B)], C[i], (0, -1, 0)) for i in range(len(B))]; g.band(C, E, -1); g.flat(E, -1); g.to(body)
    print(f"  {key}: lip {lip.sum()} faces back to the body ({lipd * 1e3:.1f} mm deep), caps {cap.sum()}/{bcap.sum()} off, magazine half {hx0 * 1e3:.1f}, well wall {wall * 1e3:.1f}, neck {hn * 1e3:.1f} mm, top {top:.4f}")
    return {'magMouth': [round(float(top), 4), round(float(Z0(-.026) + ir), 4), round(float(Z1(-.026) - if_), 4), round(float(hn - .0008), 4)]}
def cover(r, key, yc, up):
    m = r['cover']; a, fn, ar = faces(m); cap = (fn[:, 1] < -.97) & (np.abs(a[..., 1] - yc).max(1) < .0012); T = m[4][cap]; V = m[1]
    K = np.round(V / 2e-5).astype(np.int64); _, inv = np.unique(K, axis=0, return_inverse=True); inv = inv.ravel(); cnt = {}
    for t in T:
        for i in range(3): e = (t[i], t[(i + 1) % 3]); k = tuple(sorted((inv[e[0]], inv[e[1]]))); cnt.setdefault(k, []).append((e, t[(i + 2) % 3]))
    u = np.unique(T); mp = np.zeros(len(V), int); mp[u] = np.arange(len(u)); P = V[u] + [0, up, 0]; m[4] = m[4][~cap]; U0 = m[3].copy(); add(m, P, m[2][u], m[3][u], mp[T]); p = Patch(U0[u].mean(0) * 0 + U0[T[np.argmax(ar[cap])]].mean(0), 1 / 2048); n = 0
    for L in cnt.values():
        if len(L) != 1: continue
        (e, o) = L[0]; A, B = V[e[0]], V[e[1]]; d = (V[o] - A); p.quad(A, B, B + [0, up, 0], A + [0, up, 0], d * [1, 0, 1]); n += 1
    p.to(m); print(f"  {key}: {cap.sum()} faces of the cover's plate sunk {up * 1e3:.0f} mm, {n} edges walled")
def finish(src, dst, key, j, base):
    magic, r = load(src); out = {}
    if key in ('m4a1', 'hk416', 'hk417', 'scarh', 'hk437', 'g36k'): lum = cv2.imread(base).max(2); out = rifle(r, key, j, lum)
    elif key == 'pkp': cover(r, key, .058, .008)
    elif key == 'm240b': cover(r, key, .052, .008)
    save(dst, magic, r); out['tris'] = {k: len(v[4]) for k, v in r.items()}; return out
