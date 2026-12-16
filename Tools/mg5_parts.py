#!/usr/bin/env python3
"""
The HK MG5's generated parts made again in code (15 Dec 2026, Docs/weapons/mg5-replica-brief.md).

Owner: "compare every part of the MG5 in the game with the real pictures; fix the deformations and dents in the stock, the
metal rails, the box and the grip; smooth the surfaces and sculpt the corners to match; the belt's way is not as it is
in reality". Measured first (the brief's table): the gun's side outline already matched the reference at IoU 0.914 - its
proportions are right - but every generated part was a crumpled triangle soup: the median bend between neighbouring
triangles 8.6-13.2 deg against 5.7 on the receiver made in code, and thousands of open edges. Filters do not mend that
(the last pass took the folds only from 43 to 38 %), so each part is cut out of the generated gun and made again here
from its own measures (the old mesh's sections at every 10 mm, D:/Alkarama/mg5replica while it was measured) and the
reference pictures (D:/Alkarama/refs/mg5), on the receiver's way (Tools/mg5_receiver.py: lofted sections and convex
hulls, bevelled, their normals smooth to 32 deg and hard beyond):
  - the stock: the black folding hinge behind the end cap (its knuckle on the right, the release on the left), the
    FDE body with its raised comb, the adjustment holes, the QD socket and the long slot through the butt, the black
    rubber pad with its ribs
  - the trigger group: the black housing under the receiver with the selector on both sides (its red and white marks),
    the black guard and trigger, the FDE pistol grip rounded over, its sides stippled
  - the handguard: a shell 2.2 mm thick with its holes cut through (8 over 7, staggered, and 6 small ones under the side
    rail) - the barrel and the gas tube seen through them; its lower front round the gas tube, the barrel's latch
  - the gas block and the front sight's tower (black) under the machined post (GunCadSights), the gas regulator
  - the carrying handle: a black bail of two bent tubes from its pivot block at the handguard's rear down to a tan
    finger-grooved grip on each side, on a tan plate under the shell's rear
  - the bipod (as both reference pictures have it): its hinge at the front under the tan bracket on the lower front, the
    legs folded back along the handguard, their feet turned down at the back; the black gas cylinder ahead of the bracket
  - thin plates over the old mesh's open cut faces (the front one was seen through the handguard's holes)
  - the ammunition pouch: coyote Cordura (its sides soft, a strap down its left face with a black buckle, the hem
    under the top, snaps) under a black polymer top that latches under the receiver, the belt's mouth in its top on
    the left - 100 mm across instead of the generated 197 (it stood 90 mm out on the right)
The belt's way itself is in MgBelt.Paths (the column up the left wall into the tray, from the pouch's mouth at x -63..-39 mm,
the rounds' middles at z 103.5 mm, the feed window's own).

Their sheet is their own (hk_mg5_parts_*), baked here: the coat in the receiver's tan (weapon_markings' "tan coat"),
worn on the real convex edges, dark in the hollows; black parts in the controls' black; the rubber matte; the fabric
coyote with its weave and its stitches; dark steel inside.

Usage:  python Tools/mg5_parts.py
  in    Assets/Benghazi/Resources/Weapons/MG/hk_mg5.bin as Tools/mg5_receiver.py left it - kept once, the first time, at
        D:/Alkarama/mg_source/bin_backup/hk_mg5_after_rcv.bin and read from there afterwards (run mg5_receiver.py again
        and that copy must be deleted, so the new one is kept)
  out   Assets/Benghazi/Resources/Weapons/MG/hk_mg5.bin             (the generated gun with these parts cut out)
        Assets/Benghazi/Resources/Weapons/MG/hk_mg5_parts.bin       (parts "body" on the gun, "mag" on the box's pivot)
        Assets/Benghazi/Resources/Weapons/MG/hk_mg5_parts_{base,normal,ms}.png
Then GpmgBuilder.MeshesAndWindows with GPMG_KEYS=hk_mg5,hk_mg5_parts.
"""
import os, sys, math, shutil
import numpy as np
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter, distance_transform_edt
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import mg5_receiver as R
from mg5_receiver import Prim, loft, hull, cyl_pts, box_pts, dome_pts, offset_loop, clean_loop, earclip, COAT, INNER, CTL
wm = R.wm

MG = R.MG
BACKUP = r"D:\Alkarama\mg_source\bin_backup\hk_mg5_after_rcv.bin"
SHEET = 2048
FAB, RUB = 3, 4                          # the pouch's fabric, the butt's rubber
MAGPIV = np.array([-0.0085, -0.0090, 0.1019])     # hk_mg5.json "magPivot"
XR = R.XR                                # the handguard's middle
BX, BY, BR = R.BX, R.BY, R.BR            # the barrel

# ============================================================== shapes
def ccw(r):
    r = np.asarray(r, float)
    a = 0.5 * np.sum(r[:, 0] * np.roll(r[:, 1], -1) - np.roll(r[:, 0], -1) * r[:, 1])
    return r if a > 0 else r[::-1].copy()

def slab(prof, x0, x1, r=0.002, steps=3, cls=COAT, name="", smooth=32.0):
    """a (z, y) side outline extruded across x from x0 to x1, every edge of its two faces rounded over by r"""
    prof = ccw(clean_loop(np.asarray(prof, float))); n = len(prof); allm = np.ones(n, bool)
    if r <= 0: return loft([prof, prof], [x0, x1], np.full(n, cls), axes=(2, 1, 0), smooth=smooth, name=name)
    xs, rings = [], []
    for k in range(steps + 1):
        th = math.pi / 2 * k / steps
        xs.append(x0 + r * (1 - math.cos(th))); rings.append(offset_loop(prof, allm, -r * (1 - math.sin(th))))
    for k in range(steps, -1, -1):
        th = math.pi / 2 * k / steps
        xs.append(x1 - r * (1 - math.cos(th))); rings.append(offset_loop(prof, allm, -r * (1 - math.sin(th))))
    return loft(rings, xs, np.full(n, cls), axes=(2, 1, 0), smooth=smooth, name=name)

def fillet_loop(loop, rad, max_deg=5.0):
    """a closed (z, y) outline with every corner turned on an arc of radius rad (less where its sides are short), in steps
    of at most max_deg - the slabs' outlines had sharp corners, every one a hard edge along x (the stock read 11 deg)"""
    P = clean_loop(np.asarray(loop, float)); n = len(P); out = []
    for i in range(n):
        a, b, c = P[i - 1], P[i], P[(i + 1) % n]; u = a - b; v = c - b; lu, lv = np.linalg.norm(u), np.linalg.norm(v)
        u, v = u / lu, v / lv; ang = math.acos(np.clip(np.dot(u, v), -1, 1)); turn = math.pi - ang
        if math.degrees(turn) < max_deg: out.append(b); continue
        d = min(rad / math.tan(ang / 2), 0.45 * lu, 0.45 * lv); rr = d * math.tan(ang / 2)
        bis = u + v; bis /= np.linalg.norm(bis); cen = b + bis * (rr / math.sin(ang / 2))
        p0, p1 = b + u * d, b + v * d; e0, e1 = p0 - cen, p1 - cen; m = max(2, math.ceil(math.degrees(turn) / max_deg))
        for k in range(m + 1):
            t = k / m; e = e0 * math.sin((1 - t) * turn) + e1 * math.sin(t * turn); out.append(cen + e / math.sin(turn))
    return clean_loop(np.array(out))

def slab_along(ring, t0, t1, axes, r=0.001, steps=2, cls=COAT, name="", smooth=32.0, r1=None):
    """a ring (counter-clockwise in its (axes[0], axes[1]) plane) drawn from t0 to t1 along axes[2], its ends rounded
    over by r (r1 at t1, if given)"""
    ring = ccw(clean_loop(np.asarray(ring, float))); n = len(ring); allm = np.ones(n, bool); r1 = r if r1 is None else r1
    ts, rings = [], []
    for k in range(steps + 1):
        th = math.pi / 2 * k / steps
        ts.append(t0 + r * (1 - math.cos(th))); rings.append(offset_loop(ring, allm, -r * (1 - math.sin(th))))
    for k in range(steps, -1, -1):
        th = math.pi / 2 * k / steps
        ts.append(t1 - r1 * (1 - math.cos(th))); rings.append(offset_loop(ring, allm, -r1 * (1 - math.sin(th))))
    return loft(rings, ts, np.full(n, cls), axes=axes, smooth=smooth, name=name)

def rrect_r(cx, cy, hx, hy, r, n=6):
    return R.rrect(cx, cy, hx, hy, max(min(r, hx - 1e-5, hy - 1e-5), 1e-5), n)

def fillet_path(pts, rad, n=6):
    """a polyline with its inner corners turned on arcs of radius rad"""
    P = [np.asarray(p, float) for p in pts]; out = [P[0]]
    for i in range(1, len(P) - 1):
        a, b, c = P[i - 1], P[i], P[i + 1]; u = a - b; v = c - b; lu, lv = np.linalg.norm(u), np.linalg.norm(v)
        u, v = u / lu, v / lv; ang = math.acos(np.clip(np.dot(u, v), -1, 1))
        if ang > math.radians(175): out.append(b); continue
        d = min(rad / math.tan(ang / 2), 0.45 * lu, 0.45 * lv); rr = d * math.tan(ang / 2)
        p0, p1 = b + u * d, b + v * d; bis = u + v; bis /= np.linalg.norm(bis); cen = b + bis * (rr / math.sin(ang / 2))
        e0, e1 = p0 - cen, p1 - cen
        for k in range(n + 1):
            t = k / n; e = e0 * math.sin((1 - t) * (math.pi - ang)) + e1 * math.sin(t * (math.pi - ang))
            e /= math.sin(math.pi - ang); out.append(cen + e)
    out.append(P[-1]); return np.array(out)

def sweep(path, section, up=(1.0, 0.0, 0.0), cls=CTL, name="", smooth=40.0, caps=(True, True)):
    """a section (counter-clockwise in its (n, b) plane, b along "up") carried along a path, square to it"""
    P = np.asarray(path, float); S = ccw(np.asarray(section, float)); m = len(S)
    Tn = np.gradient(P, axis=0); Tn /= np.linalg.norm(Tn, axis=1, keepdims=True); b0 = np.asarray(up, float)
    rings = []; nn = np.cross(b0, Tn[0]); nn /= np.linalg.norm(nn)        # (frames carried along: no twist, no flip)
    for i in range(len(P)):
        t = Tn[i]
        if i:
            a_ = Tn[i - 1]; ax = np.cross(a_, t); sn = np.linalg.norm(ax); cs = float(np.dot(a_, t))
            if sn > 1e-9:
                ax /= sn; ang = math.atan2(sn, cs)
                nn = nn * math.cos(ang) + np.cross(ax, nn) * math.sin(ang) + ax * np.dot(ax, nn) * (1 - math.cos(ang))
            nn = nn - t * np.dot(nn, t); nn /= np.linalg.norm(nn)
        bb = np.cross(t, nn)
        rings.append(P[i] + S[:, 0, None] * nn + S[:, 1, None] * bb)
    sl = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); per = R.loop_len(S)
    Pc, UV, ch, cl = [], [], [], []
    for k in range(len(P) - 1):
        A, B = rings[k], rings[k + 1]
        for i in range(m):
            j = (i + 1) % m
            for tri, uv in (((A[i], A[j], B[j]), ((per[i], sl[k]), (per[i + 1], sl[k]), (per[i + 1], sl[k + 1]))),
                            ((A[i], B[j], B[i]), ((per[i], sl[k]), (per[i + 1], sl[k + 1]), (per[i], sl[k + 1])))):
                Pc += list(tri); UV += list(uv); ch.append(0); cl.append(cls)
    for ci, (k, flip) in enumerate(((0, True), (len(P) - 1, False))):
        if not caps[ci]: continue
        for t in earclip(S):
            tt = t[::-1] if flip else t
            for i in tt: Pc.append(rings[k][i]); UV.append((S[i, 0], S[i, 1]))
            ch.append(1 + ci); cl.append(cls)
    return Prim(Pc, UV, ch, cl, smooth, name)

def orient(tris, want):
    """triangles (n, 3, 3) wound so their normals point along want(centroid, normal) > 0"""
    out = []
    for t in tris:
        nrm = np.cross(t[1] - t[0], t[2] - t[0])
        out.append(t if want(t.mean(0), nrm) else t[[0, 2, 1]])
    return out

# ============================================================== the handguard: a shell with its holes cut through
HG_Z0, HG_Z1 = 0.1830, 0.4000
HG_HW, HG_YT, HG_YB, HG_RT, HG_RB, HG_T = 0.0222, 0.0750, -0.0062, 0.0080, 0.0040, 0.0022
# rows of holes: (y of their middles on the side walls, radius, z of each) - the reference's 8 over 7, staggered at 19.3 mm,
# and the 6 small ones under the side rail
ROW1 = (0.0650, 0.0047, [0.3720 - 0.0193 * k for k in range(8)])
ROW2 = (0.0510, 0.0047, [0.3624 - 0.0193 * k for k in range(7)])
ROW3 = (0.0010, 0.0026, [0.3810 - 0.0200 * k for k in range(6)])

def hg_curve(inset=0.0, step=0.0015):
    """the shell's section (x, y), counter-clockwise from the bottom's middle, sampled about every 1.5 mm, inset inward"""
    hw, yt, yb = HG_HW - inset, HG_YT - inset, HG_YB + inset
    rt, rb = max(HG_RT - inset, 0.0015), max(HG_RB - inset, 0.0010)
    segs = []
    def line(p, q):                                    # (straight: one span - the holes' own lines cut it where they need)
        L = math.hypot(q[0] - p[0], q[1] - p[1]); n = 1
        for k in range(n): t = k / n; segs.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t))
    def arc(c, r, a0, a1):
        n = max(3, int(math.ceil(abs(a1 - a0) * r / step)))
        for k in range(n): a = a0 + (a1 - a0) * k / n; segs.append((c[0] + r * math.cos(a), c[1] + r * math.sin(a)))
    x0 = XR
    line((x0, yb), (x0 + hw - rb, yb)); arc((x0 + hw - rb, yb + rb), rb, -math.pi / 2, 0)
    line((x0 + hw, yb + rb), (x0 + hw, yt - rt)); arc((x0 + hw - rt, yt - rt), rt, 0, math.pi / 2)
    line((x0 + hw - rt, yt), (x0 - hw + rt, yt)); arc((x0 - hw + rt, yt - rt), rt, math.pi / 2, math.pi)
    line((x0 - hw, yt - rt), (x0 - hw, yb + rb)); arc((x0 - hw + rb, yb + rb), rb, math.pi, 1.5 * math.pi)
    line((x0 - hw + rb, yb), (x0, yb))
    C = np.array(segs); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.vstack([C, C[:1]]), axis=0), axis=1))])
    return C, s

def curve_at(C, s, q):
    """the point and the outward normal at arc length q (wrapped); the normal blended along each span from its corners'
    (the mean of the two spans at each), so the shell's inside, set in along it, never folds back at a corner"""
    L = s[-1]; q = q % L; i = int(np.searchsorted(s, q, side="right") - 1); i = min(i, len(C) - 1)
    a, b = C[i], C[(i + 1) % len(C)]; t = (q - s[i]) / max(s[i + 1] - s[i], 1e-12); p = a + (b - a) * t
    def seg_n(k):
        e = C[(k + 1) % len(C)] - C[k]; e = e / np.linalg.norm(e); return np.array([e[1], -e[0]])
    def vert_n(k):
        v = seg_n(k - 1) + seg_n(k); return v / np.linalg.norm(v)
    nn = vert_n(i) * (1 - t) + vert_n((i + 1) % len(C)) * t
    return p, nn / np.linalg.norm(nn)

def s_on_wall(C, s, side, y):
    """arc length of the point at height y on the right (+1) or left (-1) wall (projected on the section's spans)"""
    q = np.array([XR + side * HG_HW, y]); best = (1e9, 0.0)
    for i in range(len(C)):
        a, b = C[i], C[(i + 1) % len(C)]; e = b - a; L2 = float(e @ e)
        t = 0.0 if L2 < 1e-18 else float(np.clip((q - a) @ e / L2, 0, 1)); d = float(np.linalg.norm(a + e * t - q))
        if d < best[0]: best = (d, s[i] + t * (s[i + 1] - s[i]))
    return best[1]

def handguard():
    C, s = hg_curve(); L = s[-1]
    holes = []                                       # (z, s, radius)
    for side in (-1, 1):
        for y, rad, zs in (ROW1, ROW2, ROW3):
            sc = s_on_wall(C, s, side, y)
            for z in zs: holes.append((z, sc, rad))
    N = 4                                            # each hole's tile: a square round it, 4 cuts a side
    tiles = []
    for z, sc, rad in holes:
        th = 0.0068 if rad > 0.003 else 0.0050
        tiles.append((z - th, z + th, sc - th, sc + th, z, sc, rad))
    # the lines across the sheet (constant s): the section's own corners and every tile's cuts
    sl = set(float(v) for v in s[:-1]) | {float(L)}
    for t in tiles:
        for k in range(N + 1): sl.add(t[2] + (t[3] - t[2]) * k / N)
    sl = np.array(sorted(sl))
    zg = [HG_Z0 + (HG_Z1 - HG_Z0) * k / 8 for k in range(9)]
    def zset(q):
        """the points along the line at arc length q: the sheet's own every 27 mm and the cuts of each tile it crosses"""
        out = set(zg)
        for t in tiles:
            if t[2] - 1e-9 <= q <= t[3] + 1e-9:
                for k in range(N + 1): out.add(t[0] + (t[1] - t[0]) * k / N)
        return np.array(sorted(out))
    Z = [zset(q) for q in sl]
    def covered(z0, z1, q0, q1):
        zc, qc = 0.5 * (z0 + z1), 0.5 * (q0 + q1)
        return any(t[0] - 1e-9 <= zc <= t[1] + 1e-9 and t[2] - 1e-9 <= qc <= t[3] + 1e-9 for t in tiles)
    def map_out(z, q): p, _ = curve_at(C, s, q); return np.array([p[0], p[1], z])
    def map_in(z, q):
        p, nrm = curve_at(C, s, q); return np.array([p[0] - nrm[0] * HG_T, p[1] - nrm[1] * HG_T, z])
    outer, inner, wall = [], [], []
    ouv, iuv = [], []
    def emit(tri):
        # wound in the sheet's own (z, s) plane, never from a sliver's normal: clockwise there is out of the shell
        (z0_, q0_), (z1_, q1_), (z2_, q2_) = tri
        if (z1_ - z0_) * (q2_ - q0_) - (q1_ - q0_) * (z2_ - z0_) > 0: tri = (tri[0], tri[2], tri[1])
        outer.append(np.array([map_out(*p) for p in tri])); ouv.append(tri)
        ti = (tri[0], tri[2], tri[1])
        inner.append(np.array([map_in(*p) for p in ti])); iuv.append(ti)
    # each strip between two lines: cut at the tiles' edges, the stretches outside them zipped from one line's points
    # to the other's
    for k in range(len(sl) - 1):
        q0, q1 = sl[k], sl[k + 1]; A, B = Z[k], Z[k + 1]
        cuts = sorted(set(A) & set(B))
        for a_, b_ in zip(cuts[:-1], cuts[1:]):
            if covered(a_, b_, q0, q1): continue
            la = [v for v in A if a_ - 1e-12 <= v <= b_ + 1e-12]; lb = [v for v in B if a_ - 1e-12 <= v <= b_ + 1e-12]
            i = j = 0
            while i < len(la) - 1 or j < len(lb) - 1:
                if j >= len(lb) - 1 or (i < len(la) - 1 and la[i + 1] <= lb[j + 1]):
                    emit(((la[i], q0), (la[i + 1], q0), (lb[j], q1))); i += 1
                else:
                    emit(((la[i], q0), (lb[j + 1], q1), (lb[j], q1))); j += 1
    # the tiles: the square's border (every point the lines put on it) to the hole's rim, and the hole's wall
    for hi, (z0, z1, s0, s1, zc, sc_, rad) in enumerate(tiles):
        i0 = int(np.argmin(np.abs(sl - s0))); i1 = int(np.argmin(np.abs(sl - s1)))
        zs0 = [v for v in Z[i0] if z0 - 1e-9 <= v <= z1 + 1e-9]; zs1 = [v for v in Z[i1] if z0 - 1e-9 <= v <= z1 + 1e-9]
        ss = list(sl[i0:i1 + 1])
        sq = [(v, s0) for v in zs0[:-1]] + [(z1, v) for v in ss[:-1]] + [(v, s1) for v in zs1[::-1][:-1]] + [(z0, v) for v in ss[::-1][:-1]]
        M = len(sq); circ = []
        for (pz, ps) in sq:
            a = math.atan2(ps - sc_, pz - zc); circ.append((zc + rad * math.cos(a), sc_ + rad * math.sin(a)))
        for k in range(M):
            j = (k + 1) % M
            emit((sq[k], sq[j], circ[j])); emit((sq[k], circ[j], circ[k]))
            a0, a1 = map_out(*circ[k]), map_out(*circ[j]); b0, b1 = map_in(*circ[k]), map_in(*circ[j])
            u0, u1 = k / M * 2 * math.pi * rad, (k + 1) / M * 2 * math.pi * rad
            for tri, uv in (((a0, a1, b1), ((u0, 0), (u1, 0), (u1, HG_T))), ((a0, b1, b0), ((u0, 0), (u1, HG_T), (u0, HG_T)))):
                wall.append((np.array(tri), uv, hi))
    # orientation: the outer sheet out from the barrel's axis, the inner in, the holes' walls toward their own axis
    def axis_pt(p): return np.array([XR, 0.5 * (HG_YT + HG_YB), p[2]])
    P, UV, ch, cl = [], [], [], []
    for t, uv in zip(outer, ouv):
        P += list(t); UV += list(uv); ch.append(0); cl.append(COAT)
    for t, uv in zip(inner, iuv):
        P += list(t); UV += list(uv); ch.append(1); cl.append(INNER)
    for t, uv, hi in wall:
        z, sc_, rad = tiles[hi][4], tiles[hi][5], tiles[hi][6]
        pm, nm_ = curve_at(C, s, sc_); hc = np.array([pm[0] - nm_[0] * HG_T * 0.5, pm[1] - nm_[1] * HG_T * 0.5, z])
        cen = t.mean(0); nrm = np.cross(t[1] - t[0], t[2] - t[0])
        if np.dot(nrm, hc - cen) < 0: t = t[[0, 2, 1]]; uv = (uv[0], uv[2], uv[1])
        P += list(t); UV += list(uv); ch.append(2 + hi); cl.append(COAT)
    # the two ends: rings from the outer section to the inner, the front one rounded a little (two steps)
    for zend, sgn in ((HG_Z0, -1), (HG_Z1, 1)):
        for k in range(len(sl) - 1):
            q0, q1 = sl[k], sl[k + 1]
            a0, a1, b0, b1 = map_out(zend, q0), map_out(zend, q1), map_in(zend, q0), map_in(zend, q1)
            quad = np.array([a0, a1, b1, b0]); qn = np.zeros(3)                 # (Newell: the quad's own turn, not a sliver's)
            for i_ in range(4):
                u_, v_ = quad[i_], quad[(i_ + 1) % 4]; qn += np.array([(u_[1] - v_[1]) * (u_[2] + v_[2]), (u_[2] - v_[2]) * (u_[0] + v_[0]), (u_[0] - v_[0]) * (u_[1] + v_[1])])
            flip = qn[2] * sgn < 0
            for tri, uv in (((a0, a1, b1), ((q0, 0), (q1, 0), (q1, HG_T))), ((a0, b1, b0), ((q0, 0), (q1, HG_T), (q0, HG_T)))):
                tri = np.array(tri)
                if flip: tri = tri[[0, 2, 1]]; uv = (uv[0], uv[2], uv[1])
                P += list(tri); UV += list(uv); ch.append(500 + (sgn > 0)); cl.append(COAT)
    return Prim(P, UV, ch, cl, 30.0, "handguard shell"), len(holes)

def fore_parts():
    prims = []
    sh, nh = handguard(); prims.append(sh)
    # inside it: the barrel and the gas tube (dark steel), seen through the holes
    prims.append(hull(cyl_pts((BX, BY, HG_Z0 - 0.002), (BX, BY, 0.4890), BR, 32), INNER, name="barrel in the handguard"))
    prims.append(hull(cyl_pts((XR, 0.0200, HG_Z0 - 0.002), (XR, 0.0200, 0.4620), 0.0068, 24), INNER, name="gas tube"))
    # the rod over the barrel from the shell's front into the gas block
    prims.append(hull(cyl_pts((XR, 0.0592, HG_Z1 - 0.004), (XR, 0.0592, 0.4600), 0.0032, 16), CTL, name="rod over the barrel"))
    # the lower front round the gas tube, ahead of the shell to the gas block (y -8..28 mm), rounded at its nose
    # (16 Dec 2026, the reference's two sides: the tan lower front ends at 427 mm; ahead of it the black gas cylinder to the gas
    # block, and under its end the tan bracket the bipod hangs from, on a pin)
    ring = rrect_r(XR, 0.0100, 0.0175, 0.0180, 0.0065, 6)
    prims.append(slab_along(ring, HG_Z1 - 0.0040, 0.4273, (0, 1, 2), r=0.0005, r1=0.0040, steps=3, cls=COAT, name="handguard front"))
    prims.append(hull(cyl_pts((XR, 0.0095, 0.4260), (XR, 0.0095, 0.4590), 0.0150, 32, 0.0008, 0.0), CTL, name="gas cylinder"))
    prims.append(hull(cyl_pts((XR, 0.0095, 0.4440), (XR, 0.0095, 0.4490), 0.0160, 32, 0.0006, 0.0006), CTL, name="gas cylinder ring"))
    brk = [(0.4045, 0.0020), (0.4273, 0.0020), (0.4273, -0.0120), (0.4180, -0.0220), (0.4090, -0.0220), (0.4045, -0.0160)]
    prims.append(slab(brk, XR - 0.0185, XR + 0.0185, 0.0012, 3, COAT, "bipod bracket"))
    prims.append(hull(cyl_pts((XR - 0.0198, -0.0143, 0.4136), (XR + 0.0198, -0.0143, 0.4136), 0.0028, 20, 0.0005, 0.0005), CTL, name="bracket pin"))
    # the barrel's latch on its left: a round knob
    prims.append(hull(cyl_pts((XR - 0.0172, 0.0300, 0.4100), (XR - 0.0230, 0.0300, 0.4100), 0.0058, 28, 0.0, 0.0007), CTL, name="barrel latch"))
    prims.append(hull(dome_pts((XR - 0.0230, 0.0300, 0.4100), (-1, 0, 0), 0.0050, 0.0016), CTL, name="barrel latch dome"))
    # the gas block round the barrel and the gas tube (z 456-498 mm, down to -4), the front sight's tower on it up to
    # the machined post's column (GunCadSights: its column at frontSight z 490 from y 90)
    ring = rrect_r(XR, 0.0292, 0.0158, 0.0333, 0.0045, 6)
    prims.append(slab_along(ring, 0.4560, 0.4980, (0, 1, 2), r=0.0012, cls=CTL, name="gas block"))
    # (16 Dec 2026) the tower where the reference has it: 460.6-487.7 mm at its foot (y 70), 470.5-487.7 at the top - it
    # stood 11 mm ahead (the post at frontSight z 490.3, now 479.1)
    pts = []
    for z, w in ((0.4606, 0.0100), (0.4877, 0.0100)):
        for y, ww in ((0.0600, w), (0.0905, 0.0058)):
            for sx in (-1, 1): pts.append((-0.0008 + sx * ww, y, z if y < 0.07 or z > 0.47 else 0.4705))
    for z in (0.4705, 0.4877):
        for sx in (-1, 1): pts.append((-0.0008 + sx * 0.0050, 0.0912, z))
    prims.append(hull(pts, CTL, name="front sight tower"))
    # the gas regulator ahead of the gas block: its stem, the fluted knob, the screw in it
    prims.append(hull(cyl_pts((XR, 0.0085, 0.4975), (XR, 0.0085, 0.5075), 0.0104, 28), CTL, name="gas regulator"))
    star = [(XR + (0.0160 if k % 2 == 0 else 0.0146) * math.cos(math.pi * k / 12), 0.0090 + (0.0160 if k % 2 == 0 else 0.0146) * math.sin(math.pi * k / 12)) for k in range(24)]
    prims.append(slab_along(star, 0.5060, 0.5150, (0, 1, 2), r=0.0006, cls=CTL, name="regulator knob", smooth=50.0))
    prims.append(hull(cyl_pts((XR, 0.0090, 0.5145), (XR, 0.0090, 0.5185), 0.0036, 16, 0.0, 0.0006), CTL, name="regulator screw"))
    # the carrying handle: its pivot block on the shell's rear, the pivot across it, a bail of two tubes forward over
    # the top that turn down both sides at its front into the side grips (the reference: its top 80-88 mm)
    prims.append(hull(box_pts((XR - 0.0130, HG_YT - 0.0050, 0.1880), (XR + 0.0130, 0.0840, 0.2240), 0.0020), CTL, name="handle block"))
    prims.append(hull(cyl_pts((XR - 0.0150, 0.0865, 0.2060), (XR + 0.0150, 0.0865, 0.2060), 0.0066, 32, 0.0008, 0.0008), CTL, name="handle pivot"))
    # (16 Dec 2026) the bail's rear end cap over the block, back to z 183 mm and up to 94, as the reference has it
    prims.append(hull(cyl_pts((XR, 0.0820, 0.1830), (XR, 0.0820, 0.2080), 0.0115, 32, 0.0012, 0.0012), CTL, name="handle end"))
    sec = [(0.0040 * math.cos(a_), 0.0040 * math.sin(a_)) for a_ in np.linspace(0, 2 * math.pi, 18, endpoint=False)]
    for sx in (-1, 1):
        path = fillet_path([(XR + sx * 0.0100, 0.0843, 0.2060), (XR + sx * 0.0100, 0.0843, 0.2760), (XR + sx * 0.0272, 0.0800, 0.2880),
                            (XR + sx * 0.0272, 0.0640, 0.2900), (XR + sx * 0.0272, 0.0280, 0.2900), (XR + sx * 0.0290, 0.0225, 0.2760)], 0.0070, 8)
        prims.append(sweep(path, sec, up=(0, 1, 0), cls=CTL, name="handle tube"))
        # (16 Dec 2026) the bail's grip on each side, as both reference pictures show it: tan, 100 mm long (z 180-280) and 23 mm
        # tall, four finger dips along its top
        top = [(z, 0.0322 + 0.0012 * math.cos(2 * math.pi * (z - 0.1802) / 0.0250)) for z in np.linspace(0.2802, 0.1802, 17)]
        gp = fillet_loop([(0.1802, 0.0107), (0.2802, 0.0107)] + top, 0.0060, 8.0)
        x0, x1 = sorted((XR + sx * 0.0248, XR + sx * 0.0362))
        prims.append(slab(gp, x0, x1, 0.0025, 3, COAT, "handle grip"))
    # the tan plate under the shell's rear that holds the bail's grips (z 163-286 mm, down to -22, its front edge slanted)
    plate = [(0.1632, 0.0243), (0.2859, 0.0243), (0.2677, -0.0223), (0.1632, -0.0223)]
    prims.append(slab(fillet_loop(plate, 0.0030, 8.0), XR - 0.0245, XR + 0.0245, 0.0015, 3, COAT, "grip plate"))
    # the bipod (16 Dec 2026, from the reference: it was drawn the wrong way round): its hinge's knuckle at the front under
    # the bracket (z 440, y -32.5, 22 mm across), the legs folded back along the handguard (y -23..-43), their feet turned
    # down at the back (z 188-208, to -53)
    prims.append(hull(cyl_pts((XR - 0.0280, -0.0325, 0.4398), (XR + 0.0280, -0.0325, 0.4398), 0.0110, 32, 0.0010, 0.0010), CTL, name="bipod hinge"))
    prims.append(hull(box_pts((XR - 0.0130, -0.0260, 0.4280), (XR + 0.0130, -0.0040, 0.4560), 0.0020), CTL, name="bipod hinge block"))
    for sx in (-1, 1):
        x = XR + sx * 0.0215
        ring = rrect_r(x, -0.0330, 0.0046, 0.0096, 0.0025, 4)
        prims.append(slab_along(ring, 0.2050, 0.4400, (0, 1, 2), r=0.0012, cls=CTL, name="bipod leg"))
        prims.append(hull(box_pts((x - 0.0052, -0.0300, 0.2700), (x + 0.0052, -0.0240, 0.2950), 0.0010), CTL, name="bipod leg latch"))
        foot = [(0.1880, -0.0240), (0.2080, -0.0240), (0.2080, -0.0500), (0.2030, -0.0530), (0.1920, -0.0530), (0.1880, -0.0490)]
        prims.append(slab(foot, x - 0.0050, x + 0.0050, 0.0012, 2, CTL, "bipod foot"))
    return prims, nh

# ============================================================== the stock
def stock_parts():
    prims = []
    xs0, xs1 = -0.0265, 0.0165                                   # 43 mm across, its middle 5 mm left (the old one's)
    # the folding hinge behind the end cap (black): the block, the knuckle on the right, the release on the left
    prims.append(slab([(-0.1718, -0.0082), (-0.1960, -0.0082), (-0.1960, 0.0600), (-0.1718, 0.0680)], xs0 + 0.0005, xs1 - 0.0005, 0.0018, 3, CTL, "stock hinge"))
    for y0, y1 in ((-0.0020, 0.0245), (0.0265, 0.0525)):
        prims.append(hull(cyl_pts((xs1 + 0.0010, y0, -0.1840), (xs1 + 0.0010, y1, -0.1840), 0.0056, 28, 0.0006, 0.0006), CTL, name="hinge knuckle"))
    prims.append(hull(cyl_pts((xs0 + 0.0004, 0.0300, -0.1840), (xs0 - 0.0030, 0.0300, -0.1840), 0.0052, 28, 0.0, 0.0008), CTL, name="hinge release"))
    # the stock's body in the coat: the beam, the raised comb, the butt dropping to the pad
    # (the reference's side view: the comb's top at 68.5 mm, its dip at the butt, the beam's foot at -8 mm, the butt's
    # front edge steep from -306 to -348 mm)
    prof = [(-0.1955, -0.0080), (-0.3060, -0.0080), (-0.3130, -0.0150), (-0.3210, -0.0340), (-0.3300, -0.0700), (-0.3360, -0.0860),
            (-0.3420, -0.0925), (-0.3480, -0.0955), (-0.3870, -0.0966), (-0.3870, 0.0630), (-0.3640, 0.0608), (-0.3575, 0.0565),
            (-0.3545, 0.0600), (-0.3500, 0.0685), (-0.2110, 0.0685), (-0.2040, 0.0665), (-0.1955, 0.0600)]
    # (16 Dec 2026) the outline's corners on 5 mm arcs in 8 deg steps, the faces' round-over 3.5 mm: the stock's median bend was
    # 11.1 deg (the brief's gate 6) - every corner of the outline a hard edge along x, every step of the bevel 15 deg; now 4.6 deg for 3400 more triangles
    prims.append(slab(fillet_loop(prof, 0.0050, 8.0), xs0, xs1, 0.0035, 6, COAT, "stock"))
    # the adjustment holes, the QD socket and the slot through the butt (dark, set in their own rims)
    for sx, xf in ((-1, xs0), (1, xs1)):
        for z0, z1 in ((-0.2125, -0.2185), (-0.2225, -0.2285), (-0.2325, -0.2385), (-0.2760, -0.2880)):
            xa, xb = sorted((xf - sx * 0.0004, xf + sx * 0.0002))
            prims.append(hull(box_pts((xa, 0.0095, z1), (xb, 0.0290, z0), 0.0005), INNER, name="stock window"))
        cz, cy = -0.3610, 0.0225
        prims.append(hull(cyl_pts((xf - sx * 0.0006, cy, cz), (xf + sx * 0.0012, cy, cz), 0.0068, 32, 0.0, 0.0004), CTL, name="qd socket"))
        prims.append(hull(cyl_pts((xf + sx * 0.0010, cy, cz), (xf + sx * 0.0014, cy, cz), 0.0040, 24), INNER, name="qd hole"))
        # the slot: a stadium along the butt's front edge
        a, b = np.array([-0.3350, -0.0470]), np.array([-0.3440, -0.0790]); d = b - a; L = np.linalg.norm(d); d /= L; n = np.array([-d[1], d[0]])
        st = [a + 0.0026 * (n * math.cos(th) - d * math.sin(th)) for th in np.linspace(0, math.pi, 9)]
        st += [b + 0.0026 * (n * math.cos(th) - d * math.sin(th)) for th in np.linspace(math.pi, 2 * math.pi, 9)]
        st = np.array(st)
        pts = [(xf - sx * 0.0003, y, z) for z, y in st] + [(xf + sx * 0.0003, y, z) for z, y in st]
        prims.append(hull(pts, INNER, name="stock slot"))
    # the rubber pad, its back leaning (the reference: -398 mm at the foot, -404 at the top); its ribs are in the sheet
    # (16 Dec 2026) its back as the reference draws it, row by row: -394 mm from the foot up to y -20, -397 at 0, -401.4 at 30,
    # -405 at 50 (it leaned 6 mm too far back below the middle)
    pad = [(-0.3865, -0.0966), (-0.3950, -0.0950), (-0.3942, -0.0700), (-0.3940, -0.0300), (-0.3969, 0.0000), (-0.4014, 0.0300),
           (-0.4048, 0.0500), (-0.4020, 0.0610), (-0.3865, 0.0630)]
    prims.append(slab(fillet_loop(pad, 0.0040, 8.0), xs0 - 0.0008, xs1 + 0.0008, 0.0030, 6, RUB, "butt pad"))
    return prims

def grip_loft(prof, xc, n_sl=28, seg=40):
    """the pistol grip in slices from its top (level, hidden in the trigger housing) to its foot (along the slanted
    bottom): each slice runs from the front edge to the back one at the same fraction of their lengths, a rounded
    oval across (superellipse, n 2.6) 29-31.5 mm wide; the foot domed under in four shrinking rings"""
    prof = np.asarray(prof, float)
    front = prof[:9]                                                # (-0.040, -0.030) down to (-0.081, -0.158)
    back = prof[9:]                                                 # (-0.090, -0.030) down to (-0.136, -0.136)
    back = back[np.argsort(-back[:, 1])]
    def along(poly, f):
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(poly, axis=0), axis=1))]); q = f * L[-1]
        i = min(int(np.searchsorted(L, q, side="right") - 1), len(poly) - 2); t = (q - L[i]) / max(L[i + 1] - L[i], 1e-12)
        return poly[i] + (poly[i + 1] - poly[i]) * t
    ang = np.linspace(0, 2 * math.pi, seg, endpoint=False)
    def ring(F, B, f, scale=1.0, drop=0.0):
        c = 0.5 * (F + B); d = F - B; a_ = 0.5 * np.linalg.norm(d); d /= np.linalg.norm(d)
        down = np.array([d[1], -d[0]]);  down = down if down[1] < 0 else -down
        b_ = 0.0146 + 0.0012 * math.sin(math.pi * min(max(f, 0.0), 1.0))
        pts = []
        for th in ang:
            cs, sn = math.cos(th), math.sin(th)
            pu = a_ * scale * math.copysign(abs(cs) ** (2 / 2.6), cs); pb = b_ * scale * math.copysign(abs(sn) ** (2 / 2.6), sn)
            zy = c + d * pu + down * drop; pts.append((xc + pb, zy[1], zy[0]))
        return np.array(pts)
    rings = []
    for k in range(n_sl):
        f = k / (n_sl - 1); rings.append(ring(along(front, f), along(back, f), f))
    F, B = along(front, 1.0), along(back, 1.0)
    for drop, sc in ((0.0018, 0.93), (0.0031, 0.78), (0.0039, 0.55), (0.0043, 0.25)):
        rings.append(ring(F, B, 1.0, sc, drop))
    Pc, UV, ch, cl = [], [], [], []
    per = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.vstack([rings[0], rings[0][:1]]), axis=0), axis=1))])
    vs = [0.0]
    for k in range(1, len(rings)): vs.append(vs[-1] + float(np.linalg.norm(rings[k].mean(0) - rings[k - 1].mean(0))) + 1e-4)
    for k in range(len(rings) - 1):
        A, B_ = rings[k], rings[k + 1]
        for i in range(seg):
            j = (i + 1) % seg
            for tri, uv in (((A[i], B_[i], B_[j]), ((per[i], vs[k]), (per[i], vs[k + 1]), (per[i + 1], vs[k + 1]))),
                            ((A[i], B_[j], A[j]), ((per[i], vs[k]), (per[i + 1], vs[k + 1]), (per[i + 1], vs[k])))):
                Pc += list(tri); UV += list(uv); ch.append(0); cl.append(COAT)
    for k, flip in ((0, False), (len(rings) - 1, True)):
        cen = rings[k].mean(0)
        for i in range(seg):
            j = (i + 1) % seg; tri = (cen, rings[k][i], rings[k][j]) if not flip else (cen, rings[k][j], rings[k][i])
            Pc += list(tri); ch.append(1 + (k > 0)); cl.append(COAT)
            for p_ in tri: UV.append((p_[0], p_[2]))
    pr = Prim(Pc, UV, ch, cl, 40.0, "pistol grip")
    T_ = pr.P.reshape(-1, 3, 3); n_ = np.cross(T_[:, 1] - T_[:, 0], T_[:, 2] - T_[:, 0]); cc = T_.mean(1); side = pr.chart == 0
    mid = np.stack([np.full(len(cc), xc), cc[:, 1], cc[:, 2]], 1)
    if (np.einsum("ij,ij->i", n_[side], (cc - mid)[side]) > 0).mean() < 0.5:
        pr.P = T_[:, ::-1].reshape(-1, 3); pr.UV = pr.UV.reshape(-1, 3, 2)[:, ::-1].reshape(-1, 2)
    return pr

# ============================================================== the trigger group and the grip
def grip_parts():
    prims = []
    hx0, hx1 = -0.0205, 0.0170                                 # (the receiver's lower band's own sides)
    # the receiver's foot over the box and the trunnion's foot ahead of it (the reference: -8.5 mm, -23.5 at 166-188 mm)
    foot = [(0.0460, -0.0040), (0.0460, -0.0085), (0.1580, -0.0085), (0.1660, -0.0235), (0.1885, -0.0235), (0.1885, -0.0040)]
    prims.append(slab(foot, hx0, hx1, 0.0015, 3, COAT, "receiver foot"))
    house = [(0.0440, -0.0050), (-0.1035, -0.0050), (-0.1035, -0.0125), (-0.1400, -0.0125), (-0.1400, -0.0235), (-0.1080, -0.0300),
             (-0.0980, -0.0360), (-0.0880, -0.0380), (0.0120, -0.0380), (0.0200, -0.0200), (0.0400, -0.0150), (0.0440, -0.0110)]
    prims.append(slab(house, hx0, hx1, 0.0012, 2, CTL, "trigger housing"))
    # (16 Dec 2026) the tan lug ahead of the housing that the guard hangs from, a pin through it (the reference: z 9-42 mm,
    #  down to -33 mm, the pin at z 21, y -22)
    lug = fillet_loop([(0.0420, -0.0045), (0.0420, -0.0270), (0.0360, -0.0330), (0.0160, -0.0330), (0.0090, -0.0260), (0.0090, -0.0045)], 0.0040, 8.0)
    prims.append(slab(lug, hx0 - 0.0010, hx1 + 0.0010, 0.0015, 3, COAT, "guard lug"))
    for sx, xf in ((-1, hx0 - 0.0010), (1, hx1 + 0.0010)):
        prims.append(hull(cyl_pts((xf - sx * 0.0004, -0.0215, 0.0215), (xf + sx * 0.0006, -0.0215, 0.0215), 0.0040, 24, 0.0, 0.0), INNER, name="guard lug hole"))
    # the selector on both sides: its drum and the lever to the front, and the pins
    for sx, xf in ((-1, hx0), (1, hx1)):
        prims.append(hull(cyl_pts((xf, -0.0245, -0.0700), (xf + sx * 0.0030, -0.0245, -0.0700), 0.0068, 28, 0.0, 0.0006), CTL, name="selector drum"))
        lev = [(-0.0700, -0.0215), (-0.0530, -0.0228), (-0.0510, -0.0250), (-0.0530, -0.0272), (-0.0700, -0.0275)]
        prims.append(hull([(xf + sx * 0.0028, y, z) for z, y in lev] + [(xf + sx * 0.0052, y, z) for z, y in lev], CTL, name="selector lever"))
        for z, y in ((0.0300, -0.0110), (-0.1250, -0.0180)):
            prims.append(hull(dome_pts((xf, y, z), (sx, 0, 0), 0.0028, 0.0008), CTL, name="housing pin"))
    # the guard: a band from the housing's front down and back into the grip
    # (16 Dec 2026) its rear turned up into the grip's front, as the reference's (it ended low, short of the grip)
    gp = fillet_path([(0.0290, -0.0150, -0.0018), (0.0290, -0.0690, -0.0018), (0.0200, -0.0760, -0.0018), (-0.0250, -0.0745, -0.0018),
                      (-0.0385, -0.0690, -0.0018), (-0.0425, -0.0560, -0.0018), (-0.0430, -0.0420, -0.0018)], 0.0085, 8)
    gp = np.array([(p[2], p[1], p[0]) for p in gp])          # (z, y, x) -> (x, y, z)
    sec = rrect_r(0.0, 0.0, 0.0026, 0.0064, 0.0016, 3)        # 5.2 mm in its plane, 12.8 mm across
    prims.append(sweep(gp, sec, cls=CTL, name="trigger guard"))
    # the trigger: a curved blade
    # (16 Dec 2026) 6 mm further back, where the reference has its blade (z -9..-25 mm)
    tp = [(-0.0018, -0.0350, -0.0100), (-0.0018, -0.0440, -0.0120), (-0.0018, -0.0530, -0.0150), (-0.0018, -0.0610, -0.0190), (-0.0018, -0.0665, -0.0240)]
    tp = fillet_path(tp, 0.012, 6)
    prims.append(sweep(tp, rrect_r(0.0, 0.0, 0.0034, 0.0030, 0.0014, 3), cls=CTL, name="trigger"))
    # the pistol grip, rounded over to an oval across
    gprof = [(-0.0400, -0.0300), (-0.0430, -0.0500), (-0.0470, -0.0720), (-0.0520, -0.0850), (-0.0580, -0.1000), (-0.0650, -0.1180),
             (-0.0720, -0.1370), (-0.0770, -0.1520), (-0.0810, -0.1580), (-0.1360, -0.1360), (-0.1390, -0.1310), (-0.1300, -0.1160),
             (-0.1230, -0.1020), (-0.1160, -0.0890), (-0.1080, -0.0770), (-0.1000, -0.0640), (-0.0940, -0.0500), (-0.0900, -0.0300)]
    pr = grip_loft(gprof, -0.0020); pr.stipple = True; prims.append(pr)
    return prims

# ============================================================== the pouch (in the box's own space)
PZ0, PZ1, PX0, PX1 = 0.0400, 0.1420, -0.0660, 0.0360      # the black top (world)
FY0, FY1 = -0.0345, -0.1720                                 # the fabric: from under the top's hem to its bottom

def pouch_parts():
    prims = []
    cx, cz = 0.5 * (PX0 + PX1), 0.5 * (PZ0 + PZ1)
    # the black polymer top: its vertical corners rounded, its top edge rounded over, a lip round its foot
    ring = rrect_r(cx, cz, 0.5 * (PX1 - PX0), 0.5 * (PZ1 - PZ0), 0.0140, 8)        # (corners 14 mm: the top's 13 mm round-over inside them)
    # (16 Dec 2026) its top edge rounded over on 13 mm, as the reference shows it (it stood square 18 mm out at the front corner)
    prims.append(slab_along(ring, -0.0365, -0.0095, (0, 2, 1), r=0.0008, r1=0.0130, steps=6, cls=CTL, name="pouch top"))
    ring2 = rrect_r(cx, cz, 0.5 * (PX1 - PX0) + 0.0010, 0.5 * (PZ1 - PZ0) + 0.0010, 0.0150, 8)
    prims.append(slab_along(ring2, -0.0375, -0.0325, (0, 2, 1), r=0.0008, cls=CTL, name="pouch top lip"))
    # the belt's mouth in its top on the left: dark, set in a raised rim
    prims.append(hull(box_pts((PX0 + 0.0030, -0.0098, 0.0640), (PX0 + 0.0270, -0.0090, 0.1400), 0.0006), INNER, name="pouch mouth"))
    for z in (0.0470, 0.0910, 0.1350):
        for sx, x in ((-1, PX0), (1, PX1)):
            prims.append(hull(dome_pts((x, -0.0230, z), (sx, 0, 0), 0.0024, 0.0009), CTL, name="pouch top screw"))
    # the fabric: rounded corners, its sides bowed out softly, a few slack folds near the bottom, the hem under the top,
    # the strap down the left face standing out of it - all one surface (no seams to open)
    hx0, hz0 = 0.0465, 0.0480; cxx = cx + 0.0005; H = FY0 - FY1
    ys = list(np.linspace(FY0, FY1 + 0.016, 22)) + [FY1 + 0.016 - 0.016 * math.sin(math.pi / 2 * k / 5) for k in range(1, 6)]
    rings = []
    for y in ys:
        u = (FY0 - y) / H
        bow = 0.0032 * math.sin(math.pi * min(u, 1.0)) + (0.0007 * math.sin(u * math.pi * 9.0) * max(0.0, (u - 0.55) / 0.45))
        if y < FY1 + 0.016:                                              # the bottom rounded under
            t = (FY1 + 0.016 - y) / 0.016; shrink = 0.016 * (1 - math.sqrt(max(1 - t * t, 0)))
        else: shrink = 0.0
        hem = 0.0012 if y > FY0 - 0.0085 else 0.0
        hx, hz = hx0 + bow + hem - shrink, hz0 + bow * 0.8 + hem - shrink
        r = rrect_r(cxx, cz, max(hx, 0.004), max(hz, 0.004), min(0.0120, max(hx, hz) - 0.001), 8)
        # resample to a fixed count (rrect has one), push the strap out on the left face
        pts = []
        for (px, pz) in r:
            pts.append((px, pz))
        rings.append(np.array(pts))
    prims.append(loft(rings[::-1], ys[::-1], np.full(len(rings[0]), FAB), caps=(True, True), axes=(0, 2, 1), smooth=40.0, name="pouch fabric"))
    # the strap down the middle of the left face and its flap over it, laid on the face as it bows; a snap under the
    # flap; two snaps at the top corners
    def face_x(y):
        u = (FY0 - y) / H; bow = 0.0032 * math.sin(math.pi * min(u, 1.0)); hem = 0.0012 if y > FY0 - 0.0085 else 0.0
        return cxx - (hx0 + bow + hem)
    for nm_, y0, y1, hz, th in (("pouch strap", FY0 - 0.0060, FY1 + 0.0300, 0.0125, 0.0013), ("pouch flap", FY0 - 0.0040, -0.0820, 0.0150, 0.0027)):
        yy_ = np.linspace(y0, y1, 14); rr = []
        for y in yy_:
            fx = face_x(y) + 0.0004
            rr.append(rrect_r(fx - th * 0.5, cz - 0.0040, th * 0.5, hz, th * 0.45, 3))
        pr = loft(rr, list(yy_), np.full(len(rr[0]), FAB), caps=(True, True), axes=(0, 2, 1), smooth=40.0, name=nm_)
        T_ = pr.P.reshape(-1, 3, 3); n_ = np.cross(T_[:, 1] - T_[:, 0], T_[:, 2] - T_[:, 0])
        if (n_[pr.chart == 0][:, 0] < 0).mean() < 0.4 and (n_[pr.chart == 0][:, 2] ** 2).sum() < 1e9:
            pass
        prims.append(pr)
    prims.append(hull(dome_pts((face_x(-0.0760) - 0.0031, -0.0760, cz - 0.0040), (-1, 0, 0), 0.0032, 0.0012), CTL, name="pouch flap snap"))
    for z in (cz - 0.036, cz + 0.036):
        prims.append(hull(dome_pts((face_x(-0.0430) - 0.0002, -0.0430, z), (-1, 0, 0), 0.0030, 0.0011), CTL, name="pouch snap"))
    return prims

# ============================================================== the sheet
def bake(prims, T, size, out_dir, key="hk_mg5_parts"):
    tid = Image.new("I", (size, size), -1); d = ImageDraw.Draw(tid)
    P = np.concatenate([p.P for p in prims]); N = np.concatenate([p.N for p in prims]); UV = np.concatenate([p.uv01 for p in prims])
    cls = np.concatenate([p.cls for p in prims]); stip = np.concatenate([np.full(len(p.P) // 3, getattr(p, "stipple", False)) for p in prims])
    nt = len(P) // 3
    px = UV.copy(); px[:, 0] *= size; px[:, 1] = (1.0 - px[:, 1]) * size
    for t in range(nt):
        q = px[t * 3:t * 3 + 3]; d.polygon([(q[0, 0], q[0, 1]), (q[1, 0], q[1, 1]), (q[2, 0], q[2, 1])], fill=t, outline=t)
    tid = np.asarray(tid, np.int64); valid = tid >= 0
    yy, xx = np.nonzero(valid); t = tid[yy, xx]
    a, b, c = px[t * 3], px[t * 3 + 1], px[t * 3 + 2]; p = np.stack([xx + 0.5, yy + 0.5], 1)
    v0, v1, v2 = b - a, c - a, p - a; den = v0[:, 0] * v1[:, 1] - v1[:, 0] * v0[:, 1]; den = np.where(np.abs(den) < 1e-12, 1e-12, den)
    l1 = (v2[:, 0] * v1[:, 1] - v1[:, 0] * v2[:, 1]) / den; l2 = (v0[:, 0] * v2[:, 1] - v2[:, 0] * v0[:, 1]) / den
    l1, l2 = np.clip(l1, 0, 1), np.clip(l2, 0, 1); s = l1 + l2; over = s > 1; l1[over] /= s[over]; l2[over] /= s[over]; l0 = 1 - l1 - l2
    pos = P[t * 3] * l0[:, None] + P[t * 3 + 1] * l1[:, None] + P[t * 3 + 2] * l2[:, None]
    nrm = N[t * 3] * l0[:, None] + N[t * 3 + 1] * l1[:, None] + N[t * 3 + 2] * l2[:, None]
    nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
    tcl = cls[t]; tst = stip[t]
    conv, conc = [], []
    for pr in prims:
        cv, cc = R.prim_edges(pr, pr.fn, pr.wid); conv.append(R.sample_segs(cv)); conc.append(R.sample_segs(cc))
    conv = np.concatenate([c_ for c_ in conv if len(c_)]); conc = np.concatenate([c_ for c_ in conc if len(c_)])
    dv = cKDTree(conv).query(pos, workers=-1)[0]; dc = cKDTree(conc).query(pos, workers=-1)[0]
    brk = R.noise3(pos, 900.0, 7) * 0.6 + R.noise3(pos, 2600.0, 9) * 0.4
    wear = np.exp(-(dv / 0.00034) ** 2) * np.clip((brk - 0.32) * 2.6, 0, 1)
    cav = np.exp(-(dc / 0.0008) ** 2)
    ao = 1.0 - 0.28 * np.exp(-(dc / 0.0030) ** 2); ao = np.where(tcl == INNER, ao * 0.62, ao)
    def full(v, fill=0.0):
        a_ = np.full((size, size) + np.shape(v)[1:], fill, np.float32); a_[yy, xx] = v; return a_
    g = 0.42 * (1.0 + 0.05 * (R.noise3(pos, 400.0, 3) - 0.5))
    out = full(np.stack([g, g * 0.97, g * 0.93], 1)); m_out = full(np.full(len(pos), 0.1)); s_out = full(np.full(len(pos), 0.36))
    lum = out @ np.array([0.299, 0.587, 0.114], np.float32)
    W, Cv, CL = full(wear), full(cav), full(tcl.astype(np.float32), -1)
    rep = []
    wm._recolour(out, m_out, s_out, valid & (CL == COAT), wm.HK["body"], "paint", lum, rep, "tan coat", W * 0.55, Cv * 0.35, keep_dark=0)
    wm._recolour(out, m_out, s_out, valid & (CL == INNER), wm._c(62, 62, 60), "steel", lum, rep, "inside (dark steel)", W * 0.5, Cv)
    wm._recolour(out, m_out, s_out, valid & (CL == CTL), wm.HK["ctl"], "ctl", lum, rep, "black parts", W, Cv)
    # the rubber: a flat black, no wear, matte
    rub = valid & (CL == RUB)
    out[rub] = np.array([0.155, 0.152, 0.148], np.float32) * (1.0 + 0.06 * (full(R.noise3(pos, 5000.0, 31))[rub, None] - 0.5)); m_out[rub] = 0.0; s_out[rub] = 0.16
    # the fabric: coyote Cordura (the reference's 115/96/66), its weave and slubs, the stitching along its edges
    fab = valid & (CL == FAB)
    Pf, Nf = full(pos, 0), full(nrm, 0)
    weave = 0.5 + 0.5 * np.sin(Pf[..., 0] * 2 * math.pi / 0.0011 + Pf[..., 2] * 2 * math.pi / 0.0011) * np.sin(Pf[..., 1] * 2 * math.pi / 0.0011)
    slub = full(R.noise3(pos, 700.0, 41))
    col = np.array([118, 99, 69], np.float32) / 255.0
    shade = (0.92 + 0.08 * weave + 0.10 * (slub - 0.5))[..., None]
    out[fab] = (col * shade)[fab]; m_out[fab] = 0.0; s_out[fab] = 0.12
    # the stitches: a dashed line 3 mm in from the fabric's vertical corners and its hem
    cxx, cz = 0.5 * (PX0 + PX1) + 0.0005, 0.5 * (PZ0 + PZ1)
    lx, lz = full(np.abs(pos[:, 0] - cxx), 0), full(np.abs(pos[:, 2] - cz), 0)
    dash = (np.sin(Pf[..., 1] * 2 * math.pi / 0.0045) > 0.1) | (np.sin((Pf[..., 0] + Pf[..., 2]) * 2 * math.pi / 0.0045) > 0.1)
    corner = (np.abs(lx - 0.040) < 0.0005) & (lz > 0.040) | (np.abs(lz - 0.048) < 0.0005) & (lx > 0.032)
    hemline = np.abs(Pf[..., 1] - (FY0 - 0.0095 - MAGPIV[1] + MAGPIV[1])) < 0.0005
    st = fab & dash & (corner | hemline)
    out[st] *= 0.62
    # the selector's marks: a red dot to the front (fire), a white one behind (safe), on both sides
    for zc, colr in ((-0.0470, (0.62, 0.10, 0.08)), (-0.0735, (0.86, 0.85, 0.82))):
        for xf in (-0.0205, 0.0170):
            dmask = valid & (np.abs(Pf[..., 0] - xf) < 0.0004) & ((Pf[..., 2] - zc) ** 2 + (Pf[..., 1] + 0.0140) ** 2 < 0.0018 ** 2)
            out[dmask] = np.array(colr, np.float32); s_out[dmask] = 0.30
    # the normal map: flat (the shape is in the mesh) with the coat's faint orange peel; the grip's sides stippled;
    # the fabric's weave
    hgt = full(R.noise3(pos, 3000.0, 21) * 0.5 + R.noise3(pos, 9000.0, 23) * 0.5) * 0.15
    stipm = full(tst.astype(np.float32)) * (np.abs(Nf[..., 0]) > 0.75)
    hgt += stipm * full(R.noise3(pos, 14000.0, 51)) * 1.6
    hgt += fab * (weave - 0.5) * 0.5
    hgt -= st * 0.8
    hgt += (CL == RUB) * (Pf[..., 2] < -0.4000) * np.clip(np.sin(Pf[..., 1] * 2 * math.pi / 0.0090) * 3.0, -1, 1) * 0.9
    gy_, gx_ = np.gradient(hgt); nx, ny = -gx_ * 0.6, gy_ * 0.6; nz = np.ones_like(nx); ln = np.sqrt(nx * nx + ny * ny + 1)
    nmap = np.stack([nx / ln, ny / ln, nz / ln], 2) * 0.5 + 0.5
    geo_k = np.clip(full(np.exp(-(dv / 0.0005) ** 2)) * 1.4, 0, 1)
    s_out = np.clip(s_out * (1.0 - 0.25 * geo_k), 0.05, 0.46)
    AO = full(ao, 1.0)
    _, (iy, ix) = distance_transform_edt(~valid, return_indices=True)
    def ext(a_): return a_[iy, ix]
    out, m_out, s_out, AO, nmap = ext(out), ext(m_out), ext(s_out), ext(AO), ext(nmap)
    base = np.clip(out * 255 + 0.5, 0, 255).astype(np.uint8)
    rgba = np.zeros((size, size, 4), np.float32); rgba[:, :, 0] = m_out; rgba[:, :, 1] = AO; rgba[:, :, 3] = s_out
    Image.fromarray(base, "RGB").save(os.path.join(out_dir, f"{key}_base.png"), compress_level=3)
    Image.fromarray(np.clip(nmap * 255 + 0.5, 0, 255).astype(np.uint8), "RGB").save(os.path.join(out_dir, f"{key}_normal.png"), compress_level=3)
    Image.fromarray(np.clip(rgba * 255 + 0.5, 0, 255).astype(np.uint8), "RGBA").save(os.path.join(out_dir, f"{key}_ms.png"), compress_level=3)
    return rep, float(valid.mean())

# ============================================================== cutting the old gun
CUTS = [
    ((None, None), (None, None), (None, -0.1720)),          # the stock
    ((None, None), (None, -0.0060), (-0.1720, 0.0460)),     # the trigger group, the guard and the grip
    ((None, None), (None, -0.0040), (0.0460, 0.1830)),     # under the receiver over the box (the old box's shards)
    ((None, None), (None, None), (0.1830, None)),           # the handguard, the handle, the bipod, the gas block and ahead
]

def cut_caps(P, T):
    """thin convex plates over the remnant's open cut faces (16 Dec 2026): the cut at z 0.183 was an open end seen through
    the handguard's holes, the two under the receiver open from below between the new parts - each plate the hull of the
    open edges on its plane, 0.3 mm thick, laid on the cut side so its outer face is the plane itself"""
    key = np.round(P * 1e5).astype(np.int64); _, w = np.unique(key, axis=0, return_inverse=True); w = w.reshape(-1)[T]
    e = np.concatenate([w[:, [0, 1]], w[:, [1, 2]], w[:, [2, 0]]]); ev = np.concatenate([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]])
    srt = np.sort(e, 1); _, inv, cnt = np.unique(srt, axis=0, return_inverse=True, return_counts=True)
    op = cnt[inv.reshape(-1)] == 1; A, B = P[ev[op, 0]], P[ev[op, 1]]
    caps = []
    for ax, v, inward, cls, nm in ((2, 0.1830, -1.0, COAT, "cut cap front"), (1, -0.0060, 1.0, INNER, "cut cap under trigger"),
                                    (1, -0.0040, 1.0, INNER, "cut cap under feed")):
        m = (np.abs(A[:, ax] - v) < 2e-6) & (np.abs(B[:, ax] - v) < 2e-6)
        if m.sum() < 3: continue
        q = np.vstack([A[m], B[m]]); q2 = q.copy(); q2[:, ax] = v + inward * 0.0003
        caps.append(hull(np.vstack([q, q2]), cls, name=nm))
        print(f"  {nm}: {int(m.sum())} open edges on {'xyz'[ax]} {v:+.4f} under a plate")
    return caps

def main():
    src = os.path.join(MG, "hk_mg5.bin")
    if not os.path.exists(BACKUP):
        os.makedirs(os.path.dirname(BACKUP), exist_ok=True); shutil.copy2(src, BACKUP); print("kept", BACKUP)
    parts = R.read_bin(BACKUP); names = [p[0] for p in parts]
    body = parts[names.index("body")]
    P, N, U, T = body[2], body[3], body[4], body[5]; nt0 = len(T); cut = 0
    for box in CUTS: P, N, U, T, c = R.subtract_box(P, N, U, T, box); cut += c
    body[2:] = [P, N, U, T]
    print(f"generated body: {nt0} -> {len(T)} triangles ({cut} cut on the planes)")
    fp, nholes = fore_parts()
    body_prims = fp + stock_parts() + grip_parts() + cut_caps(P, T); mag_prims = pouch_parts()
    prims = body_prims + mag_prims
    for pr in prims: pr.N, pr.fn, pr.wid = R.prim_normals(pr)
    area = sum(float(np.abs(np.cross(pr.UV[1::3] - pr.UV[0::3], pr.UV[2::3] - pr.UV[0::3])).sum() * 0.5) for pr in prims)
    T_ = min(4200.0, math.sqrt(0.60 * SHEET * SHEET / area))
    while True:
        ch = R.charts_of(prims, T_)
        if R.pack(ch, SHEET): break
        T_ *= 0.95
    for c in ch:
        pr = prims[c["prim"]]
        if not hasattr(pr, "uv01"): pr.uv01 = np.zeros_like(pr.UV)
        q = c["uv"] + np.array([c["ox"], c["oy"]]); pr.uv01[c["idx"]] = np.stack([q[:, 0] / SHEET, 1.0 - q[:, 1] / SHEET], 1)
    print(f"{len(prims)} pieces ({nholes} holes through the handguard), {sum(len(p.P) // 3 for p in prims)} triangles, {len(ch)} charts, "
          f"{area * 1e4:.0f} cm2 at {T_:.0f} texels a metre")
    rep, fill = bake(prims, T_, SHEET, MG)
    for r in rep: print("   ", r)
    print(f"    sheet {SHEET}: {fill * 100:.0f}% drawn")
    out = []
    for nm, group, piv in (("body", body_prims, np.zeros(3)), ("mag", mag_prims, MAGPIV)):
        Pc = np.concatenate([p.P for p in group]) - piv; Nc = np.concatenate([p.N for p in group]); Uc = np.concatenate([p.uv01 for p in group])
        Pw, Nw, Uw, Tw = R.weld(Pc, Nc, Uc); out.append([nm, piv, Pw, Nw, Uw, Tw])
        print(f"  {nm}: {len(Pw)} corners, {len(Tw)} triangles")
    R.write_bin(os.path.join(MG, "hk_mg5_parts.bin"), out)
    R.write_bin(src, parts)

if __name__ == "__main__":
    main()
