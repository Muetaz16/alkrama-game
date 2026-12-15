#!/usr/bin/env python3
"""
The HK MG5's rear receiver and the rear of its top cover, sculpted in code (15 Dec 2026).

Owner, after the smoothing pass: "sculpt the MG5's receiver rear in code, like the PKM's top cover". The generated gun is
a decimated scan whose rear receiver - the part nearest the eye - stayed a field of shards under any filter (folds 43 -> 38 %
of its edges). It is cut out of the gun here and made again from its own measures (Tools: the sections at every 15 mm,
D:/Alkarama/mg5rear while it was measured):
  - the end cap at the back (z -172..-127 mm): one machined block 60 mm across over the trigger group's rear, the buffer
    tower over it to the stock (y to 75 mm), the cross pin through it - a hex nut on the right, a domed head on the left -
    and the cap screws; a tapered tang forward under the walls to z -104 (the old wide rear of the trigger group)
  - the receiver walls (z -129..+34): 54 mm across, rounded over to a shoulder, a lip the cover sits on, a channel inside
    with its guide ledges, the bolt carrier and the guide rod in it (seen when the cover lifts); the charging handle's slot
    milled in the right wall (4.5 mm deep, 9 mm high, its rounded end at z -101), a stamped panel 0.5 mm proud on the left
    with its marking, rivets, and a band 0.8 mm proud round the front where the old receiver goes on
  - the top cover's rear (z -135.5..-3.5): its flanks and deck, the Picatinny rail on a 10.0 mm pitch (5.2 mm slots, lugs to
    98.3 mm - the old rail's 9-12 mm pitch was the generator's), the rear sight's clamp base under the CAD diopter, the
    latch on the right flank, rivets, the strap where the old cover goes on (in a slot of the old rail)
Every part is a closed solid: lofted sections or convex hulls (bevelled boxes, cylinders, hex heads, domes), their normals
smooth up to 32 degrees and hard beyond, so each chamfer catches its own line of light.

Their sheet is their own (the gun's 2048 sheet is 99.5 % full): unwrapped per loft and per hull face, packed, and baked
here in the gun's coat - weapon_markings._recolour's "tan coat" on a neutral ground, worn on the real convex edges (not on
shards), dark in the real hollows, the inside in dark steel, the pin and screws in the controls' black. GunCamo lays the
camouflage on it by the place on the gun, the same projection as the rest of the gun, so a pattern runs on across the cut.

Usage:  python Tools/mg5_receiver.py
  in    D:/Alkarama/mg_source/bin_backup/hk_mg5_denoised.bin   (the gun after Tools/mesh_denoise.py; kept as it is)
  out   Assets/Benghazi/Resources/Weapons/MG/hk_mg5.bin        (the gun with the rear receiver and the cover's rear cut out)
        Assets/Benghazi/Resources/Weapons/MG/hk_mg5_rcv.bin    (parts "body" on the gun and "cover" on the cover's hinge)
        Assets/Benghazi/Resources/Weapons/MG/hk_mg5_rcv_{base,normal,ms}.png
Then GpmgBuilder.MeshesAndWindows with GPMG_KEYS=hk_mg5,hk_mg5_rcv.
"""
import os, sys, struct, math
import numpy as np
from scipy.spatial import ConvexHull, cKDTree
from scipy.ndimage import gaussian_filter, distance_transform_edt
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(HERE)
MG = os.path.join(ROOT, "Assets", "Benghazi", "Resources", "Weapons", "MG")
SRC = r"D:\Alkarama\mg_source\bin_backup\hk_mg5_denoised.bin"
sys.path.insert(0, HERE)
import weapon_markings as wm

HINGE = np.array([0.0, 0.066, 0.1602])
SHEET = 2048
COAT, INNER, CTL = 0, 1, 2

# ============================================================== the .bin
def read_bin(path):
    d = open(path, "rb").read(); assert d[:4] == b"GPMG"; o = 4; n = struct.unpack_from("<i", d, o)[0]; o += 4; out = []
    for _ in range(n):
        ln = d[o]; o += 1; nm = d[o:o + ln].decode(); o += ln
        piv = np.frombuffer(d, "<f4", 3, o).astype(np.float64); o += 12
        nv, nt = struct.unpack_from("<ii", d, o); o += 8
        P = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).astype(np.float64); o += nv * 12
        N = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).astype(np.float64); o += nv * 12
        U = np.frombuffer(d, "<f4", nv * 2, o).reshape(-1, 2).astype(np.float64); o += nv * 8
        T = np.frombuffer(d, "<i4", nt * 3, o).reshape(-1, 3).astype(np.int64); o += nt * 12
        out.append([nm, piv, P, N, U, T])
    return out

def write_bin(path, parts):
    b = bytearray(b"GPMG"); b += struct.pack("<i", len(parts))
    for nm, piv, P, N, U, T in parts:
        e = nm.encode(); b += bytes([len(e)]) + e + struct.pack("<3f", *[float(v) for v in piv])
        b += struct.pack("<ii", len(P), len(T))
        b += np.asarray(P, "<f4").tobytes() + np.asarray(N, "<f4").tobytes() + np.asarray(U, "<f4").tobytes() + np.asarray(T, "<i4").tobytes()
    tmp = path + ".tmp"; open(tmp, "wb").write(bytes(b)); os.replace(tmp, path)

def weld(P, N, U):
    """corners (3 per triangle) to vertices shared where position, normal and uv are the same"""
    key = np.concatenate([np.round(P * 1e6), np.round(N * 1e4), np.round(U * 1e6)], axis=1).astype(np.int64)
    _, idx, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    return P[idx], N[idx], U[idx], inv.reshape(-1, 3)

# ============================================================== cutting the old gun
def subtract_box(P, N, U, T, box):
    """the triangles with what lies inside the box taken away, cut exactly on its planes (attributes interpolated);
    box: ((xmin, xmax), (ymin, ymax), (zmin, zmax)) with None for open"""
    A = np.concatenate([P, N, U], axis=1)
    planes = []
    for ax in range(3):
        lo, hi = box[ax]
        if lo is not None: planes.append((ax, lo, 1.0))       # inside: p[ax] >= lo
        if hi is not None: planes.append((ax, hi, -1.0))      # inside: p[ax] <= hi
    def inside_all(p): return all(s * (p[a] - v) >= -1e-12 for a, v, s in planes)
    tri = A[T]                                                  # (nt, 3, 8)
    keep_whole = np.zeros(len(T), bool); gone = np.zeros(len(T), bool)
    # whole triangles fully outside one plane are kept; fully inside all are gone; the rest are cut
    outside_one = np.zeros(len(T), bool); inside_every = np.ones(len(T), bool)
    for a, v, s in planes:
        d = s * (tri[:, :, a] - v)
        outside_one |= (d < 0).all(axis=1)
        inside_every &= (d >= 0).all(axis=1)
    keep_whole = outside_one; gone = inside_every & ~outside_one
    out = [tri[keep_whole]]
    cut = np.nonzero(~keep_whole & ~gone)[0]
    pieces = []
    for t in cut:
        polys = [list(tri[t])]
        for a, v, s in planes:
            nxt = []
            for poly in polys:
                ins, outs = [], []
                n = len(poly)
                for i in range(n):
                    p, q = poly[i], poly[(i + 1) % n]
                    dp, dq = s * (p[a] - v), s * (q[a] - v)
                    if dp >= 0: ins.append(p)
                    if dp < 0: outs.append(p)
                    if (dp >= 0) != (dq >= 0):
                        x = p + (q - p) * (dp / (dp - dq)); ins.append(x); outs.append(x)
                if len(outs) >= 3: pieces.append(outs)
                if len(ins) >= 3: nxt.append(ins)
            polys = nxt
        # what is left in "polys" lies inside every plane: gone
    for poly in pieces:
        for i in range(1, len(poly) - 1):
            out.append(np.array([poly[0], poly[i], poly[i + 1]])[None])
    tri2 = np.concatenate(out, axis=0)
    a, b, c = tri2[:, 0, :3], tri2[:, 1, :3], tri2[:, 2, :3]
    ok = np.linalg.norm(np.cross(b - a, c - a), axis=1) > 1e-13
    tri2 = tri2[ok]
    C = tri2.reshape(-1, 8); n = C[:, 3:6]; n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
    P2, N2, U2, T2 = weld(C[:, :3], n, C[:, 6:8])
    return P2, N2, U2, T2, len(cut)

# ============================================================== building
class Prim:
    """one closed piece: a triangle soup (corners), its charts' uv in metres, a finish class per triangle"""
    def __init__(self, P, UV, chart, cls, smooth=32.0, name=""):
        self.P = np.asarray(P, np.float64).reshape(-1, 3); self.UV = np.asarray(UV, np.float64).reshape(-1, 2)
        self.chart = np.asarray(chart, np.int64); self.cls = np.asarray(cls, np.int64); self.smooth = smooth; self.name = name
        a, b, c = self.P[0::3], self.P[1::3], self.P[2::3]
        ok = np.linalg.norm(np.cross(b - a, c - a), axis=1) > 2e-12
        if not ok.all():
            m = np.repeat(ok, 3); self.P, self.UV = self.P[m], self.UV[m]; self.chart, self.cls = self.chart[ok], self.cls[ok]

def _cross2(a, b): return a[0] * b[1] - a[1] * b[0]

def clean_loop(pts, eps=1e-7):
    out = []
    for p in pts:
        if not out or np.hypot(p[0] - out[-1][0], p[1] - out[-1][1]) > eps: out.append(p)
    if len(out) > 1 and np.hypot(out[0][0] - out[-1][0], out[0][1] - out[-1][1]) <= eps: out.pop()
    changed = True
    while changed and len(out) > 3:
        changed = False
        for i in range(len(out)):
            a, b, c = np.array(out[i - 1]), np.array(out[i]), np.array(out[(i + 1) % len(out)])
            if abs(_cross2(b - a, c - b)) < 1e-14 and np.dot(b - a, c - b) >= 0:
                out.pop(i); changed = True; break
    return np.array(out)

def earclip(poly):
    """triangles of a simple polygon given counter-clockwise (indices into poly)"""
    idx = list(range(len(poly))); tris = []
    def inside(p, a, b, c):
        d1, d2, d3 = _cross2(b - a, p - a), _cross2(c - b, p - b), _cross2(a - c, p - c)
        return d1 >= -1e-15 and d2 >= -1e-15 and d3 >= -1e-15
    guard = 0
    while len(idx) > 3 and guard < 10000:
        guard += 1; found = False
        for k in range(len(idx)):
            i0, i1, i2 = idx[k - 1], idx[k], idx[(k + 1) % len(idx)]
            a, b, c = poly[i0], poly[i1], poly[i2]
            if _cross2(b - a, c - b) <= 1e-16: continue
            if any(inside(poly[j], a, b, c) for j in idx if j not in (i0, i1, i2)
                   and not (np.allclose(poly[j], a) or np.allclose(poly[j], b) or np.allclose(poly[j], c))): continue
            tris.append((i0, i1, i2)); idx.pop(k); found = True; break
        if not found: break
    if len(idx) == 3: tris.append(tuple(idx))
    return tris

def loop_len(r):
    d = np.linalg.norm(np.diff(np.vstack([r, r[:1]]), axis=0), axis=1); return np.concatenate([[0], np.cumsum(d)])

def loft(rings, ts, seg_cls=None, caps=(True, True), axes=(0, 1, 2), smooth=32.0, name=""):
    """rings (same count, counter-clockwise in their (a, b) plane) at t along axes[2]; quads between them, outward if the
    t's rise; caps on the first and the last ring. One chart for the side (u: length round the ring, v: t), one per cap."""
    rings = [np.asarray(r, np.float64) for r in rings]; n = len(rings[0])
    def to3(r, t):
        p = np.zeros((len(r), 3)); p[:, axes[0]] = r[:, 0]; p[:, axes[1]] = r[:, 1]; p[:, axes[2]] = t; return p
    P, UV, ch, cl = [], [], [], []
    seg_cls = np.zeros(n, np.int64) if seg_cls is None else np.asarray(seg_cls)
    for k in range(len(rings) - 1):
        A3, B3 = to3(rings[k], ts[k]), to3(rings[k + 1], ts[k + 1]); la, lb = loop_len(rings[k]), loop_len(rings[k + 1])
        for i in range(n):
            j = (i + 1) % n
            a, b, c, d = A3[i], A3[j], B3[j], B3[i]
            ua, ub, uc, ud = (la[i], ts[k]), (la[i + 1], ts[k]), (lb[i + 1], ts[k + 1]), (lb[i], ts[k + 1])
            for tri, uv in (((a, b, c), (ua, ub, uc)), ((a, c, d), (ua, uc, ud))):
                P += list(tri); UV += list(uv); ch.append(0); cl.append(seg_cls[i])
    for ci, (k, flip) in enumerate(((0, True), (len(rings) - 1, False))):
        if not caps[ci]: continue
        r = clean_loop(rings[k])
        if len(r) < 3: continue
        for t in earclip(r):
            tt = t[::-1] if flip else t
            for i in tt: P.append(to3(r[i:i + 1], ts[k])[0]); UV.append((r[i, 0], r[i, 1]))
            ch.append(1 + ci); cl.append(COAT if (seg_cls == COAT).all() or True else COAT)
    pr = Prim(P, UV, ch, cl, smooth, name)
    if (axes[0], axes[1], axes[2]) in ((0, 1, 2), (1, 2, 0), (2, 0, 1)): return pr
    pr.P = pr.P.reshape(-1, 3, 3)[:, ::-1].reshape(-1, 3); pr.UV = pr.UV.reshape(-1, 3, 2)[:, ::-1].reshape(-1, 2)   # odd axis order: wound back
    return pr

def hull(points, cls=COAT, smooth=32.0, name=""):
    pts = np.asarray(points, np.float64); h = ConvexHull(pts)
    P, UV, ch, cl = [], [], [], []
    for simp, eq in zip(h.simplices, h.equations):
        a, b, c = pts[simp]
        if np.dot(np.cross(b - a, c - a), eq[:3]) < 0: simp = simp[[0, 2, 1]]; a, b, c = pts[simp]
        nrm = eq[:3]; ax = int(np.argmax(np.abs(nrm))); sgn = nrm[ax] > 0
        u_ax, v_ax = {0: (2, 1), 1: (0, 2), 2: (0, 1)}[ax]
        for p in (a, b, c): P.append(p); UV.append((p[u_ax] * (1 if sgn or ax == 1 else -1), p[v_ax]))
        ch.append(ax * 2 + (1 if sgn else 0)); cl.append(cls)
    return Prim(P, UV, ch, cl, smooth, name)

def basis(axis):
    a = np.asarray(axis, np.float64); a = a / np.linalg.norm(a)
    t = np.array([0.0, 1.0, 0.0]) if abs(a[1]) < 0.9 else np.array([1.0, 0.0, 0.0])
    u = np.cross(t, a); u /= np.linalg.norm(u); v = np.cross(a, u); return a, u, v

def cyl_pts(p0, p1, r, seg=28, ch0=0.0, ch1=0.0, phase=0.0):
    """a cylinder from p0 to p1, its end edges chamfered (ch0 at p0, ch1 at p1)"""
    p0, p1 = np.asarray(p0, float), np.asarray(p1, float); a, u, v = basis(p1 - p0); L = np.linalg.norm(p1 - p0)
    ang = phase + np.arange(seg) * 2 * np.pi / seg; ring = np.cos(ang)[:, None] * u + np.sin(ang)[:, None] * v
    pts = []
    for t, rr in ((0.0, r - ch0), (ch0, r), (L - ch1, r), (L, r - ch1)):
        pts.append(p0 + a * t + ring * rr)
    return np.concatenate(pts)

def hex_pts(p0, p1, af, ch=0.0004):
    """a hex head across flats af, from p0 (seated) to p1 (its face, chamfered)"""
    return cyl_pts(p0, p1, af / np.sqrt(3.0), 6, 0.0, ch, np.pi / 6)

def dome_pts(c, nrm, r, h, seg=24, rings=5):
    """a domed head of radius r and height h standing on the plane at c, facing nrm (embedded 0.2 mm)"""
    c = np.asarray(c, float); a, u, v = basis(nrm); pts = []
    R = (r * r + h * h) / (2 * h)                                   # the sphere through the rim and the top
    for k in range(rings + 1):
        y = h * k / rings; rr = math.sqrt(max(R * R - (R - h + y) ** 2, 0.0))
        if k == rings: pts.append(c + a * h); break
        ang = np.arange(seg) * 2 * np.pi / seg
        pts.extend(c + a * y + (np.cos(ang)[:, None] * u + np.sin(ang)[:, None] * v) * rr)
    ang = np.arange(seg) * 2 * np.pi / seg
    pts.extend(c - a * 0.0002 + (np.cos(ang)[:, None] * u + np.sin(ang)[:, None] * v) * r)
    return np.array(pts)

def box_pts(lo, hi, b=0.0):
    lo, hi = np.asarray(lo, float), np.asarray(hi, float); pts = []
    for sx in (0, 1):
        for sy in (0, 1):
            for sz in (0, 1):
                corner = np.array([hi[0] if sx else lo[0], hi[1] if sy else lo[1], hi[2] if sz else lo[2]])
                inward = np.array([-1 if sx else 1, -1 if sy else 1, -1 if sz else 1], float) * b
                for ax in range(3):
                    q = corner + inward; q[ax] = corner[ax]; pts.append(q)
    return np.array(pts)

def rrect(cx, cy, hx, hy, r, n=6):
    """a rounded rectangle, counter-clockwise"""
    pts = []
    for qx, qy, a0 in ((1, -1, -90), (1, 1, 0), (-1, 1, 90), (-1, -1, 180)):
        ox, oy = cx + qx * (hx - r), cy + qy * (hy - r)
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n); pts.append((ox + r * math.cos(a), oy + r * math.sin(a)))
    return np.array(pts)

def offset_loop(r, mask, d):
    """the ring's vertices under "mask" moved out (d > 0) along their mitred outward normal"""
    r = np.asarray(r, float); n = len(r); out = r.copy()
    if d == 0: return out
    for i in range(n):
        if not mask[i]: continue
        p, a, b = r[i], r[i - 1], r[(i + 1) % n]
        def nrm(e):
            l = np.hypot(*e); return np.array([e[1], -e[0]]) / l if l > 1e-12 else None
        n1, n2 = nrm(p - a), nrm(b - p)
        if n1 is None and n2 is None: continue
        if n1 is None: n1 = n2
        if n2 is None: n2 = n1
        m = n1 + n2; k = 1.0 + float(np.dot(n1, n2))
        out[i] = p + (m / k * d if k > 0.2 else n1 * d)
    return out

# ============================================================== the parts
XC = -0.0007          # the receiver's middle (its walls -27.7 / +26.3 mm, measured)
XK = -0.0026          # the top cover's and the rail's middle (the old rail's, which goes on in front)
XA = -0.0023          # the end cap's (the trigger group's rear, -31.3 / +26.7 at the cut)

# receiver section
YB, CHB, HW, YW, RC = 0.0232, 0.0025, 0.0270, 0.0470, 0.0045
YS, HL, YT, HI, YF = YW + RC, 0.0188, 0.0585, 0.0170, 0.0300
LEDGE = (0.0455, 0.0475, 0.0015)
G_C, G_H, G_X, G_Z = 0.0380, 0.0045, 0.0225, -0.0965          # the slot: middle, half height, floor x', rear end's middle
P_Y0, P_Y1, P_Z0, P_Z1, P_D, P_R = 0.0285, 0.0440, -0.1180, 0.0190, 0.0005, 0.0040
BAND = (0.0500, 0.0508, 0.0552, 0.0560, 0.0008)          # (the front band, where the wide receiver steps in to the feed housing)
RZ0 = -0.1290

def groove(z):
    if z < G_Z - G_H: return 0.0, False
    dz = G_Z - z
    if dz > 0: return math.sqrt(max(G_H * G_H - dz * dz, 0.0)), True
    return G_H, True

def panel(z):
    if z < P_Z0 or z > P_Z1: return 0.0, 0.5 * (P_Y0 + P_Y1), 0.5 * (P_Y0 + P_Y1)
    dz = max(P_Z0 + P_R - z, z - (P_Z1 - P_R), 0.0); s = P_R - math.sqrt(max(P_R * P_R - dz * dz, 0.0))
    return P_D, P_Y0 + s, P_Y1 - s

def band(z):
    a, b, c, d, o = BAND
    if z <= a or z > d: return 0.0
    if z < b: return o * (z - a) / (b - a)
    if z <= c: return o
    return o - 0.5 * o * (z - c) / (d - c)

def rcv_ring(z):
    gh, gon = groove(z); pd, p0, p1 = panel(z)
    pts, cls, outer = [], [], []
    def add(x, y, c=COAT, o=True): pts.append((XC + x, y)); cls.append(c); outer.append(o)
    add(-(HW - CHB), YB, o=False); add(HW - CHB, YB, o=False); add(HW, YB + CHB)
    # the right wall, the slot in it
    c = min(0.0004, gh); xf = G_X if (gon and gh > 1e-6) else HW
    add(HW, G_C - gh - c); add(HW - c * (xf < HW), G_C - gh, o=False); add(xf, G_C - gh, o=False)
    add(xf, G_C + gh, o=False); add(HW - c * (xf < HW), G_C + gh, o=False); add(HW, G_C + gh + c)
    add(HW, YW)
    for k in range(1, 7):
        a = math.radians(90 * k / 6); add(HW - RC + RC * math.cos(a), YW + RC * math.sin(a))
    add(HL, YS); add(HL, YT - 0.0004); add(HL - 0.0004, YT, o=False)
    add(HI + 0.0004, YT, o=False); add(HI, YT - 0.0004, INNER, o=False)
    add(HI, LEDGE[1], INNER, o=False); add(HI - LEDGE[2], LEDGE[1], INNER, o=False); add(HI - LEDGE[2], LEDGE[0], INNER, o=False); add(HI, LEDGE[0], INNER, o=False)
    add(HI, YF, INNER, o=False); add(-HI, YF, INNER, o=False)
    add(-HI, LEDGE[0], INNER, o=False); add(-(HI - LEDGE[2]), LEDGE[0], INNER, o=False); add(-(HI - LEDGE[2]), LEDGE[1], INNER, o=False); add(-HI, LEDGE[1], INNER, o=False)
    add(-HI, YT - 0.0004, INNER, o=False); add(-(HI + 0.0004), YT, o=False)
    add(-(HL - 0.0004), YT, o=False); add(-HL, YT - 0.0004); add(-HL, YS)
    for k in range(0, 6):
        a = math.radians(90 + 90 * k / 6); add(-(HW - RC) + RC * math.cos(a), YW + RC * math.sin(a))
    add(-HW, YW)
    # the left wall, the stamped panel proud of it
    cp = min(0.0003, 0.5 * (p1 - p0)) if pd > 0 else 0.0
    add(-HW, p1 + cp); add(-HW - pd, p1, o=pd == 0); add(-HW - pd, p0, o=pd == 0); add(-HW, p0 - cp)
    add(-HW, YB + CHB)
    r = np.array(pts); o = band(z)
    if o: r = offset_loop(r, np.array(outer), o)
    return r, np.array(cls)

def receiver():
    zs = {RZ0, -0.1200, -0.0800, -0.0400, 0.0000, 0.0200, 0.0360}
    for k in range(9): zs.add(G_Z - G_H + G_H * (1 - math.cos(math.pi / 2 * k / 8)))
    zs.add(G_Z - G_H - 1e-5)
    for z0, sgn in ((P_Z0, 1), (P_Z1, -1)):
        zs.add(z0 - sgn * 1e-5)
        for k in range(7): zs.add(z0 + sgn * P_R * (1 - math.cos(math.pi / 2 * k / 6)))
    for z in BAND[:4]: zs.add(z)
    zs = sorted(zs)
    rings, cls = zip(*[rcv_ring(z) for z in zs])
    pr = loft(rings, zs, cls[0], caps=(False, True), name="receiver walls")
    return pr

# ---- the top cover's rear
HF, YB2, YD, RD = 0.0170, 0.0585, 0.0830, 0.0020
HP, YP, HN, YN, HD, YDV, HS, SF, LT, HT = 0.0118, 0.0855, 0.0108, 0.0905, 0.0141, 0.0940, 0.0135, 0.0947, 0.0983, 0.0104
HI2, YC = 0.0155, 0.0810
CZ0, CZ1 = -0.1355, -0.0035
FZ1 = 0.1350                       # the feed housing's front and the rail's end
NZ1 = 0.1530                       # the cover's nose (no rail), then its knuckle on the hinge pin (HINGE: z 160.2, y 66 mm)
WZ0, YWIN = 0.0720, 0.0735         # the belt's way in on the left (its rounds z 75.6..145.6 mm): the cover's flank lifted, the wall let down
CBAND = (NZ1 - 0.0080, NZ1 - 0.0072, NZ1 - 0.0008, NZ1, 0.0010)
BASE_Z = (-0.1065, -0.0855)        # the rear sight's base

def lug_spans():
    """the rail's lugs: 10.0 mm pitch, 4.8 mm long, none under the sight's base, the last 3.7 mm short of the front"""
    out = []
    for k in range(-14, 15):
        z1 = -0.0087 + 0.0100 * k; z0 = z1 - 0.0048
        if z0 < -0.1336 or z1 > FZ1 - 0.0035: continue
        if z1 > BASE_Z[0] - 0.001 and z0 < BASE_Z[1] + 0.001: continue
        out.append((z0, z1))
    return out

def cover_ring(z, norail=False):
    pts, cls, outer = [], [], []
    def add(x, y, c=COAT, o=True): pts.append((XK + x, y)); cls.append(c); outer.append(o)
    yl = YWIN if z > WZ0 + 5e-6 else YB2                 # (the left flank's foot)
    add(HF, YB2, o=False); add(HF, YB2 + 0.0005); add(HF, YD - RD)
    for k in range(1, 6):
        a = math.radians(90 * k / 6); add(HF - RD + RD * math.cos(a), YD - RD + RD * math.sin(a))
    add(HF - RD, YD)
    if not norail:
        add(HP + 0.0003, YD); add(HP, YD + 0.0003, o=False)
        add(HP, YP - 0.0003, o=False); add(HP - 0.0003, YP, o=False); add(HN, YP, o=False); add(HN, YN, o=False)
        add(HD, YDV, o=False); add(HS, SF, o=False); add(-HS, SF, o=False); add(-HD, YDV, o=False)
        add(-HN, YN, o=False); add(-HN, YP, o=False); add(-(HP - 0.0003), YP, o=False); add(-HP, YP - 0.0003, o=False)
        add(-HP, YD + 0.0003, o=False); add(-(HP + 0.0003), YD)
    add(-(HF - RD), YD)
    for k in range(1, 6):
        a = math.radians(90 + 90 * k / 6); add(-(HF - RD) + RD * math.cos(a), YD - RD + RD * math.sin(a))
    add(-HF, YD - RD); add(-HF, yl + 0.0005); add(-HF, yl, o=False)
    add(-HI2, yl, INNER, o=False); add(-HI2, YC, INNER, o=False); add(HI2, YC, INNER, o=False); add(HI2, YB2, INNER, o=False)
    r = np.array(pts); outer = np.array(outer)
    a, b, c, d, o = CBAND
    off = 0.0
    if a < z <= d: off = o * min(1.0, (z - a) / (b - a))          # (full to the front, on the old hinge block)
    if off: r = offset_loop(r, outer, off)
    if z <= CZ0 + 1e-9:                                   # the pressed rear end: every outside edge pulled in a millimetre
        allout = np.array([cc == COAT for cc in cls]); allout[0] = allout[-1] = False
        r = offset_loop(r, allout, -0.0010)
    return r, np.array(cls)

def cover_rear():
    zs = sorted({CZ0, CZ0 + 0.0010, -0.1000, -0.0600, -0.0300, 0.0000, 0.0350, WZ0, WZ0 + 1e-5, 0.1000, FZ1})
    rings, cls = zip(*[cover_ring(z) for z in zs])
    prims = [loft(rings, zs, cls[1], caps=(True, True), name="cover")]
    # the nose ahead of the rail's end (its cap on the rail's end face: none of its own), the band round its front
    zs = sorted({FZ1, FZ1 + 0.0060} | set(CBAND[:4]))
    rings, cls = zip(*[cover_ring(z, True) for z in zs])
    prims.append(loft(rings, zs, cls[1], caps=(False, True), name="cover nose"))
    # the inside closed at the pressed end
    prims.append(hull(box_pts((XK - HI2 - 0.0002, YB2, CZ0), (XK + HI2 + 0.0002, YC + 0.0002, CZ0 + 0.0015), 0.0002), name="cover end plate"))   # (the pressed end, in the coat)
    # the rail's lugs: 10.0 mm pitch, 5.2 mm slots, the last slot running into the old rail's
    base_z = BASE_Z
    for k, (z0, z1) in enumerate(lug_spans()):
        ch = 0.00035; pts = []
        for zz, top in ((z0, False), (z0 + ch, True), (z1 - ch, True), (z1, False)):
            pts += [(XK - HS + 0.0001, SF - 0.0003, zz), (XK + HS - 0.0001, SF - 0.0003, zz)]
            ht = HT if top else HT - ch
            pts += [(XK - ht, LT - (0 if top else ch), zz), (XK + ht, LT - (0 if top else ch), zz)]
            if top: pts += [(XK - HT - ch * 0.8, LT - ch, zz), (XK + HT + ch * 0.8, LT - ch, zz)]
        prims.append(hull(pts, name=f"rail lug {k}"))
    # the rear sight's clamp base on the rail, under the CAD diopter's pad (its foot at 112.5 mm)
    z0, z1 = base_z
    prims.append(hull(box_pts((XK - 0.0150, SF - 0.0002, z0), (XK + 0.0150, 0.1122, z1), 0.0008), name="sight base"))
    for s in (-1, 1):
        x0, x1 = sorted((XK + s * 0.0127, XK + s * 0.0161))
        prims.append(hull(box_pts((x0, 0.0893, z0 + 0.0005), (x1, 0.0990, z1 - 0.0005), 0.0004), name="sight base jaw"))
    prims.append(hull(hex_pts((XK + 0.0159, 0.0927, -0.0960), (XK + 0.0187, 0.0927, -0.0960), 0.0070), CTL, name="sight base nut"))
    prims.append(hull(cyl_pts((XK - 0.0159, 0.0927, -0.0960), (XK - 0.0181, 0.0927, -0.0960), 0.0037, 24, 0, 0.0005), CTL, name="sight base bolt"))
    # the latch on the right flank: a pressed plate, its pivot, its grip ribs
    fx = XK + HF; lz0, lz1, ly, lh, ld = -0.0740, -0.0300, 0.0700, 0.0065, 0.0014
    def stadium(shrink):
        pts = []; r = lh - shrink
        for k in range(13):
            a = math.radians(90 + 180 * k / 12); pts.append((lz0 + lh + r * math.cos(a), ly + r * math.sin(a)))
        for k in range(13):
            a = math.radians(-90 + 180 * k / 12); pts.append((lz1 - lh + r * math.cos(a), ly + r * math.sin(a)))
        return pts
    lp = [(fx - 0.0003, y, z) for z, y in stadium(0)] + [(fx + ld - 0.0004, y, z) for z, y in stadium(0)] + [(fx + ld, y, z) for z, y in stadium(0.0004)]
    prims.append(hull(lp, name="cover latch"))
    prims.append(hull(dome_pts((fx + ld, ly, lz0 + lh), (1, 0, 0), 0.0029, 0.0011), name="latch pivot"))
    for i in range(4):
        z = lz1 - 0.0030 - i * 0.0016
        prims.append(hull(box_pts((fx + ld - 0.0002, ly - 0.0042, z - 0.00035), (fx + ld + 0.0006, ly + 0.0042, z + 0.00035), 0.00015), name="latch rib"))
    for s in (-1, 1):
        for z in (-0.1215, -0.0170):
            prims.append(hull(dome_pts((XK + s * HF, 0.0705, z), (s, 0, 0), 0.0021, 0.0009), name="cover rivet"))
    # the feed cover's catch on the right, just ahead of the cut (the old one was a torn lump out to 22.8 mm, z -3.5..+43):
    # a plate rounded at its front, a rib along it, its pivot pin
    cz0, cz1, cy0, cy1, cx0, cx1, cr = CZ1, 0.0440, 0.0545, 0.0790, 0.0138, 0.0205, 0.0040
    def cplate(shrink):
        pts = [(cz0, cy0 + shrink), (cz0, cy1 - shrink)]
        for k in range(7):
            a = math.radians(90 - 90 * k / 6); pts.append((cz1 - cr + (cr - shrink) * math.cos(a), cy1 - cr + (cr - shrink) * math.sin(a)))
        for k in range(7):
            a = math.radians(-90 * k / 6); pts.append((cz1 - cr + (cr - shrink) * math.cos(a), cy0 + cr + (cr - shrink) * math.sin(a)))
        return pts
    prims.append(hull([(cx0, y, z) for z, y in cplate(0)] + [(cx1 - 0.0006, y, z) for z, y in cplate(0)] + [(cx1, y, z) for z, y in cplate(0.0006)], name="feed cover catch"))
    prims.append(hull(box_pts((cx1 - 0.0002, 0.0660, cz0 + 0.0040), (cx1 + 0.0009, 0.0690, cz1 - 0.0090), 0.0003), name="catch rib"))
    prims.append(hull(dome_pts((cx1, 0.0675, cz1 - 0.0050), (1, 0, 0), 0.0026, 0.0010), CTL, name="catch pin"))
    # ---- the feed cover's wing over the belt's way in on the left (the old one: torn plates at y 75-86, out to -63 mm):
    # a pressed plate rounded at its outer corners, its edge rolled down, three ribs across it, an ear behind it
    XO, XI, WY0, WY1 = -0.0630, XK - HF + 0.0010, 0.0775, 0.0832
    def wing(ins):
        return rect_r(XO + ins, XI - ins, 0.0300 + ins, 0.1300 - ins, 0.0060 - ins, 0.0, 0.0, 0.0060 - ins)
    wp = [(x, y, z) for x, z in wing(0.0) for y in (WY0 + 0.0005, WY1 - 0.0005)] + [(x, y, z) for x, z in wing(0.0005) for y in (WY0, WY1)]
    prims.append(hull(wp, name="feed cover wing"))
    prims.append(hull(box_pts((XO - 0.0006, 0.0712, 0.0360), (XO + 0.0030, WY1 - 0.0004, 0.1240), 0.0006), name="wing edge"))
    for z in (0.0580, 0.0820, 0.1060):
        prims.append(hull(box_pts((XO + 0.0040, WY1 - 0.0004, z - 0.0012), (XI - 0.0030, WY1 + 0.0014, z + 0.0012), 0.0004), name="wing rib"))
    prims.append(hull(box_pts((-0.0400, 0.0600, 0.0300), (XI, WY0 + 0.0015, 0.0520), 0.0012), name="wing ear"))
    for z in (0.0420, 0.1180):
        prims.append(hull(dome_pts((-0.0310, WY1, z), (0, 1, 0), 0.0019, 0.0008), name="wing rivet"))
    for z in (0.0700, 0.1180):
        prims.append(hull(dome_pts((XK + HF, 0.0705, z), (1, 0, 0), 0.0021, 0.0009), name="cover rivet"))
    # ---- the nose down to the knuckle (a wedge), the knuckle round the hinge pin
    hz, hy = HINGE[2], HINGE[1]
    pts = [(XK + sx * (HF - 0.0005), y, NZ1 - 0.0010) for sx in (-1, 1) for y in (YWIN, YD - 0.0006)]
    pts += [(XK + sx * (HF - 0.0012), y, hz) for sx in (-1, 1) for y in (hy - 0.0040, hy + 0.0052)]
    prims.append(hull(pts, name="cover nose wedge"))
    prims.append(hull(cyl_pts((XK - HF + 0.0004, hy, hz), (XK + HF - 0.0004, hy, hz), 0.0052, 32, 0.0005, 0.0005), name="cover knuckle"))
    return prims

def rect_r(x0, x1, z0, z1, r00, r10, r11, r01, n=6):
    """a rectangle (x, z), counter-clockwise, its corners rounded each by its own radius"""
    pts = []
    for cx, cz, r, a0 in ((x0 + r00, z0 + r00, r00, 180), (x1 - r10, z0 + r10, r10, 270), (x1 - r11, z1 - r11, r11, 0), (x0 + r01, z1 - r01, r01, 90)):
        if r <= 1e-6: pts.append((cx, cz)); continue
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n); pts.append((cx + r * math.cos(a), cz + r * math.sin(a)))
    return pts

# ============================================================== ahead of the feed housing, below it, the handguard's rails, the barrel
XR = -0.0018                          # the handguard's middle (its side rails' tops -39.5 / +35.9 mm)
LB0 = -0.0060                         # the lower housing's band: its foot
SIDE_LUGS = [0.2734 + 0.01121 * k for k in range(11)]       # the side rails' teeth (measured: 11.2 mm pitch)
BOT_LUGS = [0.2643 + 0.0112 * k for k in range(12)]         # the bottom rail's
BX, BY, BR = -0.0025, 0.0452, 0.0108                         # the barrel (measured r 10.5-12.0 over z 510-630 mm)
TZ1 = 0.1830                          # the trunnion's front: the handguard's shell from here
CUTS2 = [
    ((-0.0320, 0.0285), (LB0, 0.0950), (FZ1, 0.1600)),                      # the hinge block
    ((-0.0320, 0.0320), (0.0585, 0.0950), (0.1600, 0.1720)),                # the old hinge ears
    ((-0.0340, 0.0330), (-0.0260, 0.0585), (0.1600, TZ1)),                  # the trunnion
    ((-0.0240, 0.0190), (0.0585, 0.0740), (0.1600, TZ1)),                   # (its top, under the knuckle)
    ((-0.0320, 0.0285), (LB0, 0.0235), (-0.1040, FZ1)),                     # the lower housing's band
    ((-0.0600, XR - 0.0195), (-0.0245, 0.0400), (0.1830, 0.2625)),          # the bipod yoke's arms
    ((XR + 0.0195, 0.0600), (-0.0245, 0.0400), (0.1830, 0.2625)),
    ((-0.0600, XR - 0.0232), (-0.0015, 0.0345), (0.2650, 0.3940)),          # the left rail
    ((XR + 0.0232, 0.0600), (-0.0015, 0.0345), (0.2650, 0.3940)),           # the right rail
    ((-0.0175, 0.0120), (-0.0215, -0.0062), (0.2560, 0.3960)),              # the bottom rail
    ((-0.0175, 0.0125), (0.0300, 0.0605), (0.4900, 0.7200)),                # the barrel and the flash hider
]

def smooth_rest(P, N, T, cuts, label):
    """the old mesh that is left, smoothed again (the dents under 0.6 mm: the plates put on their planes), its corners
    on the cut planes held where they are (the new parts close on them)"""
    for k_, v_ in (("DN_JOIN", "9"), ("DN_FLAT", "14"), ("DN_PLATEK", "1.5")): os.environ.setdefault(k_, v_)     # (plates joined a little wider)
    import mesh_denoise as dn
    pin = np.zeros(len(P), bool)
    for box in cuts:
        for ax in range(3):
            for bnd in box[ax]:
                if bnd is None: continue
                on = np.abs(P[:, ax] - bnd) < 2e-6
                for a2 in range(3):
                    if a2 == ax: continue
                    lo, hi = box[a2]
                    if lo is not None: on &= P[:, a2] > lo - 1e-4
                    if hi is not None: on &= P[:, a2] < hi + 1e-4
                pin |= on
    e0, f0, s0 = dn.fold_stats(P, T)
    Pn, W, moved, n0, nn = dn.denoise(P.astype(np.float64), T, 0.35, 16, maxd=0.0006)
    Pn[pin] = P[pin]
    Nn = dn.normals(Pn, T, face_n=nn)
    e1, f1, s1 = dn.fold_stats(Pn, T)
    print(f"{label}: folds (8-35 deg) {f0 * 100:.1f}% -> {f1 * 100:.1f}% of {e0} edges; corners moved median {np.median(moved) * 1000:.3f} mm, "
          f"99th {np.percentile(moved, 99) * 1000:.3f}; {pin.sum()} held on the cuts")
    return Pn.astype(P.dtype), Nn

def pic_rail(base, o, w, z0, z1, D, lugs, L=0.0058, name="rail"):
    """a Picatinny rail of the gun's own section (as its top rail): a pad, its neck, the dovetail, the spine and the teeth -
    base (x, y) its foot's middle, o the way out, w across it, D the teeth's height over the foot"""
    WP, WN, WD, WS, WL, ch = 0.0112, 0.0094, 0.0128, 0.0122, 0.0105, 0.00035
    base, o, w = np.asarray(base, float), np.asarray(o, float), np.asarray(w, float)
    prof = [(0.0, WP), (max(D - 0.0085, 0.0004), WP), (D - 0.0080, WN), (D - 0.0068, WN), (D - 0.0042, WD), (D - 0.0034, WD), (D - 0.0030, WS)]
    ring = [base + o * d + w * h for d, h in prof] + [base + o * d - w * h for d, h in reversed(prof)]
    ring = np.array(ring)
    if 0.5 * np.sum(ring[:, 0] * np.roll(ring[:, 1], -1) - np.roll(ring[:, 0], -1) * ring[:, 1]) < 0: ring = ring[::-1]
    prims = [loft([ring, ring], [z0, z1], name=name + " spine")]
    for k, zc in enumerate(lugs):
        pts = []
        for zz, top in ((zc - L / 2, False), (zc - L / 2 + ch, True), (zc + L / 2 - ch, True), (zc + L / 2, False)):
            q = [(D - 0.0033, WS - 0.0001), (D - (0 if top else ch), WL if top else WL - ch)]
            if top: q.append((D - ch, WL + ch * 0.8))
            for d, h in q:
                for sg in (-1, 1): xy = base + o * d + w * h * sg; pts.append((xy[0], xy[1], zz))
        prims.append(hull(pts, name=f"{name} tooth {k}"))
    return prims

def front_parts():
    prims = []
    FXL, FXR = -0.0212, 0.0178
    # ---- the lower housing's band under the walls, the tang to the hinge block, its two cross pins
    prims.append(hull(box_pts((FXL - 0.0003, LB0, -0.1045), (FXR + 0.0003, 0.0234, FZ1 + 0.0005), 0.0008), name="lower band"))
    for z in (-0.0880, 0.0320):
        for sx, x in ((-1, FXL - 0.0003), (1, FXR + 0.0003)):
            prims.append(hull(dome_pts((x, 0.0090, z), (sx, 0, 0), 0.0034, 0.0010), CTL, name="cross pin"))
    # ---- the hinge block: the feed housing's front, low under the belt (its tray's height), its right lip under the
    # cover's flank, a band where it meets the trunnion, the ears round the cover's knuckle and their pin
    hz, hy = HINGE[2], HINGE[1]
    prims.append(hull(box_pts((FXL - 0.0003, LB0, FZ1 - 0.0005), (FXR + 0.0003, 0.0545, 0.1610), 0.0006), name="hinge block"))
    prims.append(hull(box_pts((0.0125, 0.0540, FZ1 - 0.0005), (FXR + 0.0003, YT, 0.1610), 0.0004), name="hinge block lip"))
    prims.append(hull(box_pts((FXL - 0.0011, LB0, 0.1560), (FXR + 0.0011, 0.0545, 0.1615), 0.0004), name="hinge band"))
    for x0, x1 in ((XK - HF - 0.0036, XK - HF - 0.0004), (XK + HF + 0.0004, XK + HF + 0.0036)):
        ring = [(0.1520, 0.0540), (0.1684, 0.0540)] + [(hz + 0.0082 * math.cos(math.radians(a)), hy + 0.0082 * math.sin(math.radians(a))) for a in range(0, 181, 15)]
        prims.append(hull([(x, y, z) for z, y in ring for x in (x0 + 0.0003, x1 - 0.0003)] + [(x, y, z) for z, y in ring for x in (x0, x1) if y < hy + 0.0075], name="hinge ear"))
    prims.append(hull(cyl_pts((XK - HF - 0.0040, hy, hz), (XK + HF + 0.0040, hy, hz), 0.0022, 20, 0.0003, 0.0003), CTL, name="hinge pin"))
    prims.append(hull(dome_pts((XK - HF - 0.0036, hy, hz), (-1, 0, 0), 0.0036, 0.0011), CTL, name="hinge pin head"))
    # ---- the trunnion ahead of it: a tombstone (flat flanks, the round top under the knuckle) to the handguard's shell,
    # its two cross bolts
    TX = XR; pts = []
    for z, sh in ((0.1610, 0.0006), (0.1618, 0.0), (TZ1 - 0.0008, 0.0), (TZ1, 0.0006)):
        for sx in (-1, 1): pts += [(TX + sx * (0.0268 - sh), -0.0228 + sh, z), (TX + sx * (0.0268 - sh), 0.0480, z)]
        zt = max(z, 0.1662)
        for a in range(0, 181, 10):
            pts.append((TX + (0.0268 - sh) * math.cos(math.radians(a)), 0.0480 + (0.0225 - sh) * math.sin(math.radians(a)), zt))
    prims.append(hull(pts, name="trunnion"))
    for z in (0.1680, 0.1770):
        for sx in (-1, 1):
            prims.append(hull(dome_pts((TX + sx * 0.0268, 0.0060, z), (sx, 0, 0), 0.0030, 0.0009), CTL, name="trunnion bolt"))
    # ---- the bipod's yoke round the handguard: on each side an arm out over the folded leg and a strut down to its hinge
    arm = [(17, 23), (17, 36), (32, 36), (42, 33), (47, 27), (48, 20), (45, 14), (40, 14), (36, 22), (20, 23)]
    strut = [(48, 18), (40, 19), (19, -3), (18, -21), (25, -21), (27, -14)]
    for sx in (-1, 1):
        for nm, poly in (("yoke arm", arm), ("yoke strut", strut)):
            pts = []
            for z, sh in ((0.1835, 0.6), (0.1843, 0.0), (0.2597, 0.0), (0.2605, 0.6)):
                cx, cy = np.mean([q[0] for q in poly]), np.mean([q[1] for q in poly])
                for qx, qy in poly:
                    d = math.hypot(qx - cx, qy - cy); f = (d - sh) / d
                    pts.append((XR + sx * (cx + (qx - cx) * f) / 1000.0, (cy + (qy - cy) * f) / 1000.0, z))
            prims.append(hull(pts, name=nm))
        prims.append(hull(cyl_pts((XR + sx * 0.0485, 0.0205, 0.1860), (XR + sx * 0.0485, 0.0205, 0.2580), 0.0040, 20, 0.0004, 0.0004), CTL, name="yoke pin"))
    # ---- the handguard's rails: left and right at 3 and 9 o'clock, one under it
    prims += pic_rail((XR - 0.0220, 0.0170), (-1, 0), (0, 1), 0.2670, 0.3919, 0.0157, SIDE_LUGS, name="left rail")
    prims += pic_rail((XR + 0.0220, 0.0170), (1, 0), (0, 1), 0.2670, 0.3919, 0.0157, SIDE_LUGS, name="right rail")
    prims += pic_rail((-0.0028, LB0), (0, -1), (1, 0), 0.2579, 0.3939, 0.0118, BOT_LUGS, name="bottom rail")
    # ---- the barrel from the front sight's base, the flash hider (five prongs), the bore dark inside it
    prims.append(hull(cyl_pts((BX, BY, 0.4880), (BX, BY, 0.6870), BR, 40), INNER, name="barrel"))
    prims.append(hull(cyl_pts((BX, BY, 0.6852), (BX, BY, 0.6965), 0.0136, 40, 0.0006, 0.0), CTL, name="flash hider base"))
    for k in range(5):
        a0 = math.radians(90 + 72 * k - 22); a1 = math.radians(90 + 72 * k + 22); pts = []
        for a in np.linspace(a0, a1, 7):
            for r, z in ((0.0082, 0.6960), (0.0136, 0.6960), (0.0082, 0.7140), (0.0128, 0.7143), (0.0136, 0.7130)):
                pts.append((BX + r * math.cos(a), BY + r * math.sin(a), z))
        prims.append(hull(pts, CTL, name="flash hider prong"))
    prims.append(hull(cyl_pts((BX, BY, 0.6860), (BX, BY, 0.7132), 0.0081, 28), INNER, name="flash hider bore"))
    return prims

def receiver_parts():
    prims = [receiver()]
    # rivets: under the slot on the right, over the marking on the left panel
    for z in (-0.1120, -0.0600, -0.0080):
        prims.append(hull(dome_pts((XC + HW, 0.0290, z), (1, 0, 0), 0.0020, 0.0009), name="wall rivet"))
    for z in (-0.1080, -0.0540, 0.0080):
        prims.append(hull(dome_pts((XC - HW - P_D, 0.0413, z), (-1, 0, 0), 0.0020, 0.0009), name="wall rivet"))
    # the front band's rivets
    for s in (-1, 1):
        prims.append(hull(dome_pts((XC + s * (HW + BAND[4]), 0.0300, 0.5 * (BAND[1] + BAND[2])), (s, 0, 0), 0.0017, 0.0008), name="band rivet"))   # (z: the band's middle)
    # inside: the guide rod, the bolt carrier, the buffer plate (dark steel)
    prims.append(hull(cyl_pts((XC, 0.0420, -0.1268), (XC, 0.0420, -0.0400), 0.0035, 24, 0, 0.0005), INNER, name="guide rod"))
    prims.append(hull(box_pts((XC - 0.0120, 0.0302, -0.0400), (XC + 0.0120, 0.0498, 0.0300), 0.0010), INNER, name="bolt carrier"))
    prims.append(hull(cyl_pts((XC, 0.0420, -0.0420), (XC, 0.0420, -0.0390), 0.0068, 28, 0.0004, 0.0004), INNER, name="carrier collar"))
    prims.append(hull(box_pts((XC - 0.0150, 0.0302, -0.1270), (XC + 0.0150, 0.0560, -0.1252), 0.0004), INNER, name="buffer plate"))
    # ---- the end cap
    ax0, ax1, ay0, ay1, az0, az1 = XA - 0.0300, XA + 0.0300, -0.0125, 0.0590, -0.1720, -0.1270
    pts = []
    for y, sh in ((ay0, 0.0015), (ay0 + 0.0015, 0.0), (ay1 - 0.0015, 0.0), (ay1, 0.0015)):
        for x, z in rrect(XA, 0.5 * (az0 + az1), 0.0300 - sh, 0.5 * (az1 - az0) - sh, 0.0040 - min(sh, 0.0035), 6):
            pts.append((x, y, z))
    prims.append(hull(pts, name="end cap"))
    # the buffer tower over it, back to the stock: its top rounded across, its front edge chamfered
    tx, th = -0.0048, 0.0195; ty0, ty1, tz0, tz1 = 0.0550, 0.0750, -0.1720, -0.1460
    def tprof(top):
        p = [(tx - th, ty0), (tx + th, ty0)]
        for k in range(7):
            a = math.radians(90 * k / 6); p.append((tx + th - 0.005 + 0.005 * math.cos(a), top - 0.005 + 0.005 * math.sin(a)))
        for k in range(7):
            a = math.radians(90 + 90 * k / 6); p.append((tx - th + 0.005 + 0.005 * math.cos(a), top - 0.005 + 0.005 * math.sin(a)))
        return p
    pts = [(x, y, tz0) for x, y in tprof(ty1 - 0.0012)] + [(x, y, tz0 + 0.0012) for x, y in tprof(ty1)]
    pts += [(x, y, tz1 - 0.0030) for x, y in tprof(ty1)] + [(x, y, tz1) for x, y in tprof(ty1 - 0.0030)]
    prims.append(hull(pts, name="buffer tower"))
    # the tang forward under the walls (the trigger group's wide rear, to z -104)
    pts = []
    for z, hx0, hx1, sh in ((-0.1285, XA - 0.0300, XA + 0.0300, 0.0), (-0.1050, XA - 0.0257, XA + 0.0257, 0.0), (-0.1040, XA - 0.0247, XA + 0.0247, 0.0010)):
        pts += [(hx0 + sh, -0.0125 + sh, z), (hx1 - sh, -0.0125 + sh, z), (hx0 + sh, 0.0265 - sh, z), (hx1 - sh, 0.0265 - sh, z)]
    prims.append(hull(pts, name="end cap tang"))
    # the cross pin: a hex nut on the right (13 mm), a domed head on the left; the cap screws
    py, pz = 0.0405, -0.1490
    prims.append(hull(cyl_pts((ax1 - 0.0003, py, pz), (ax1 + 0.0009, py, pz), 0.0083, 32), CTL, name="pin washer"))
    prims.append(hull(hex_pts((ax1 + 0.0008, py, pz), (ax1 + 0.0058, py, pz), 0.0130, 0.0008), CTL, name="pin nut"))
    prims.append(hull(cyl_pts((ax1 + 0.0055, py, pz), (ax1 + 0.0068, py, pz), 0.0032, 20, 0, 0.0004), CTL, name="pin end"))
    prims.append(hull(cyl_pts((ax0 + 0.0003, py, pz), (ax0 - 0.0030, py, pz), 0.0068, 32, 0, 0.0), CTL, name="pin head"))
    prims.append(hull(dome_pts((ax0 - 0.0030, py, pz), (-1, 0, 0), 0.0068, 0.0016, 32), CTL, name="pin head dome"))
    for s, x in ((1, ax1), (-1, ax0)):
        for y, z in ((0.0480, -0.1335), (0.0060, -0.1600)):
            prims.append(hull(hex_pts((x - s * 0.0003, y, z), (x + s * 0.0016, y, z), 0.0060, 0.0004), CTL, name="cap screw"))
    # ---- the feed housing, the wide receiver's front band to the old hinge block (the old one: crumpled walls, a lip
    # torn off the belt guide): its walls with the belt's way in let down to a sill on the left, the feed tray and its
    # rails inside, the case and link port's bracket on the right, a band where it meets the old front
    FXL, FXR, FZ0 = -0.0212, 0.0178, BAND[3] - 0.0005
    fr = 0.0030; ring = [(FZ0, YB), (FZ1, YB), (FZ1, 0.0500)]
    for k in range(7):
        a = math.radians(-90 - 90 * k / 6); ring.append((WZ0 + fr + fr * math.cos(a), 0.0500 + fr + fr * math.sin(a)))
    ring += [(WZ0, YT), (FZ0, YT)]
    prims.append(loft([ring, ring], [FXL, FXL + 0.0020], axes=(2, 1, 0), name="feed wall left"))
    prims.append(hull(box_pts((FXR - 0.0020, YB, FZ0), (FXR, YT, FZ1), 0.0004), name="feed wall right"))
    prims.append(hull(box_pts((0.0125, 0.0560, FZ0), (FXR - 0.0019, YT, FZ1), 0.0003), name="feed wall ledge"))
    prims.append(hull(box_pts((FXL + 0.0019, 0.0520, FZ0), (FXR - 0.0019, 0.0545, FZ1), 0.0003), INNER, name="feed tray"))
    for x in (0.0000, 0.0080):
        prims.append(hull(box_pts((x, 0.0544, WZ0), (x + 0.0016, 0.0556, FZ1 - 0.0020), 0.0003), INNER, name="tray rail"))
    prims.append(hull(box_pts((FXL + 0.0019, YB, FZ0), (FXR - 0.0019, YB + 0.0025, FZ1), 0.0002), INNER, name="feed floor"))
    prims.append(hull(box_pts((FXR - 0.0005, 0.0300, BAND[3]), (0.0370, 0.0500, 0.1045), 0.0012), name="port bracket"))
    prims.append(hull(box_pts((0.0362, 0.0340, 0.0860), (0.0374, 0.0460, 0.1015), 0.0002), INNER, name="case port"))
    prims.append(hull(box_pts((FXR - 0.0005, 0.0300, 0.1040), (0.0300, 0.0455, FZ1 - 0.0005), 0.0006), name="handle mount"))
    prims.append(hull(box_pts((FXL - 0.0008, YB, FZ1 - 0.0050), (FXL + 0.0005, 0.0500, FZ1 + 0.0005), 0.0003), name="feed band"))
    prims.append(hull(box_pts((FXR - 0.0005, YB, FZ1 - 0.0050), (FXR + 0.0008, YT, FZ1 + 0.0005), 0.0003), name="feed band"))
    for z in (0.0640, 0.0900, 0.1150):
        prims.append(hull(dome_pts((FXL, 0.0300, z), (-1, 0, 0), 0.0019, 0.0008), name="feed rivet"))
    for z in (0.0700, 0.0950):
        prims.append(hull(dome_pts((FXR, 0.0265, z), (1, 0, 0), 0.0019, 0.0008), name="feed rivet"))
    return prims

# ============================================================== normals, edges
def prim_normals(pr):
    P = pr.P; nt = len(P) // 3; a, b, c = P[0::3], P[1::3], P[2::3]
    fn = np.cross(b - a, c - a); ar = np.linalg.norm(fn, axis=1); fn = fn / np.maximum(ar, 1e-15)[:, None]
    key = np.round(P * 1e7).astype(np.int64); _, wid = np.unique(key, axis=0, return_inverse=True); wid = wid.reshape(-1)
    face = np.repeat(np.arange(nt), 3); order = np.argsort(wid, kind="stable"); ws = wid[order]
    starts = np.concatenate([[0], np.nonzero(np.diff(ws))[0] + 1, [len(ws)]])
    N = np.zeros_like(P); cosd = math.cos(math.radians(pr.smooth))
    for g in range(len(starts) - 1):
        cs = order[starts[g]:starts[g + 1]]; fs = face[cs]; F = fn[fs]; Wt = ar[fs]
        dots = F @ F.T; m = dots > cosd
        acc = (m[:, :, None] * (F * Wt[:, None])[None]).sum(1)
        N[cs] = acc / np.maximum(np.linalg.norm(acc, axis=1, keepdims=True), 1e-15)
    return N, fn, wid

def prim_edges(pr, fn, wid, deg=30.0):
    """the sharp edges: (convex segments, concave segments) as point pairs"""
    P = pr.P; nt = len(P) // 3; W = wid.reshape(-1, 3); cosd = math.cos(math.radians(deg))
    e = np.concatenate([W[:, [0, 1]], W[:, [1, 2]], W[:, [2, 0]]]); f = np.tile(np.arange(nt), 3)
    pe = np.concatenate([np.stack([P[0::3], P[1::3]], 1), np.stack([P[1::3], P[2::3]], 1), np.stack([P[2::3], P[0::3]], 1)])
    key = np.minimum(e[:, 0], e[:, 1]) * (int(wid.max()) + 1) + np.maximum(e[:, 0], e[:, 1])
    o = np.argsort(key, kind="stable"); key, f, pe = key[o], f[o], pe[o]
    pair = np.nonzero(key[1:] == key[:-1])[0]; fa, fb = f[pair], f[pair + 1]
    sharp = (fn[fa] * fn[fb]).sum(1) < cosd
    cen = (P[0::3] + P[1::3] + P[2::3]) / 3.0
    convex = ((cen[fb] - cen[fa]) * fn[fa]).sum(1) < 0
    segs = pe[pair]
    return segs[sharp & convex], segs[sharp & ~convex]

def sample_segs(segs, step=0.0001):
    if len(segs) == 0: return np.zeros((0, 3))
    out = []
    for a, b in segs:
        n = max(1, int(np.linalg.norm(b - a) / step)); t = np.linspace(0, 1, n + 1)[:, None]; out.append(a + (b - a) * t)
    return np.concatenate(out)

def contact_lines():
    """where one solid stands on another without a shared edge: the dust lines (concave)"""
    L = []
    def line(p, q, n=2): L.append((np.array(p, float), np.array(q, float)))
    def loop(pts):
        for i in range(len(pts)): line(pts[i - 1], pts[i])
    # the cover's flanks on the receiver's lip, the receiver's walls into the end cap, the tower on the cap
    for s in (-1, 1):
        line((XK + s * HF, YB2, CZ0), (XK + s * HF, YB2, FZ1 if s > 0 else WZ0))
        line((XC + s * HL, YT, RZ0), (XC + s * HL, YT, BAND[0]))
    r, _ = rcv_ring(-0.1270)
    loop([(x, y, -0.1270) for x, y in r if y < YT - 0.0001 and abs(x - XC) > HI + 0.0001])
    for x in (-0.0048 - 0.0195, -0.0048 + 0.0195): line((x, 0.0590, -0.1720), (x, 0.0590, -0.1460))
    line((-0.0048 - 0.0195, 0.0590, -0.1460), (-0.0048 + 0.0195, 0.0590, -0.1460))
    for s in (-1, 1):
        line((XC + s * HW, 0.0265, -0.1270), (XC + s * HW, 0.0265, -0.1045))
    # the lugs and the sight base on the rail
    for z0, z1 in lug_spans():
        loop([(XK - HS, SF, z0), (XK + HS, SF, z0), (XK + HS, SF, z1), (XK - HS, SF, z1)])
    for s in (-1, 1):
        line((XK + s * 0.0161, 0.0893, -0.1060), (XK + s * 0.0161, 0.0893, -0.0860))
    return L

# ============================================================== packing and the sheet
def charts_of(prims, T):
    """(prim index, chart id) -> its triangles' corners in texels, before placing"""
    out = []
    for pi, pr in enumerate(prims):
        for cid in np.unique(pr.chart):
            tri = np.nonzero(pr.chart == cid)[0]
            idx = (tri[:, None] * 3 + np.arange(3)).reshape(-1)
            uv = pr.UV[idx] * T
            lo = uv.min(0); uv = uv - lo
            out.append(dict(prim=pi, idx=idx, uv=uv, w=uv[:, 0].max(), h=uv[:, 1].max()))
    return out

def pack(charts, size, pad=6):
    order = sorted(range(len(charts)), key=lambda i: -charts[i]["h"])
    x = y = rowh = 0
    for i in order:
        c = charts[i]; w, h = int(math.ceil(c["w"])) + pad, int(math.ceil(c["h"])) + pad
        if w > size: return False
        if x + w > size: x = 0; y += rowh; rowh = 0
        if y + h > size: return False
        c["ox"], c["oy"] = x + pad / 2, y + pad / 2; x += w; rowh = max(rowh, h)
    return True

def noise3(P, scale, seed):
    rs = np.random.RandomState(seed); G = rs.rand(32, 32, 32).astype(np.float32)
    q = P * scale; i0 = np.floor(q).astype(np.int64); f = (q - i0).astype(np.float32); f = f * f * (3 - 2 * f)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out = out + w * G[(i0[:, 0] + dx) % 32, (i0[:, 1] + dy) % 32, (i0[:, 2] + dz) % 32]
    return out

def bake(prims, offsets, T, size, out_dir, key="hk_mg5_rcv"):
    """every prim's corners have their final uv (0..1); the sheet in the gun's coat"""
    tid = Image.new("I", (size, size), -1); d = ImageDraw.Draw(tid)
    Pall, Nall, UVall, CLS = [], [], [], []
    for pr, off in zip(prims, offsets):
        Pall.append(pr.P + off); Nall.append(pr.N); UVall.append(pr.uv01); CLS.append(pr.cls)
    P = np.concatenate(Pall); N = np.concatenate(Nall); UV = np.concatenate(UVall); cls = np.concatenate(CLS)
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
    tcl = cls[t]
    # ---- edges, hollows, the dust where one part stands on another
    conv, conc = [], []
    for pr, off in zip(prims, offsets):
        cv, cc = prim_edges(pr, pr.fn, pr.wid); conv.append(sample_segs(cv + off)); conc.append(sample_segs(cc + off))
    for a_, b_ in contact_lines():
        conc.append(sample_segs(np.array([[a_, b_]])))
    conv = np.concatenate(conv); conc = np.concatenate(conc)
    dv = cKDTree(conv).query(pos, workers=-1)[0]; dc = cKDTree(conc).query(pos, workers=-1)[0]
    brk = noise3(pos, 900.0, 7) * 0.6 + noise3(pos, 2600.0, 9) * 0.4
    wear = np.exp(-(dv / 0.00034) ** 2) * np.clip((brk - 0.32) * 2.6, 0, 1)
    cav = np.exp(-(dc / 0.0008) ** 2)
    ao = 1.0 - 0.28 * np.exp(-(dc / 0.0030) ** 2)
    ao = np.where(tcl == INNER, ao * 0.62, ao)
    def full(v, fill=0.0):
        a_ = np.full((size, size) + np.shape(v)[1:], fill, np.float32); a_[yy, xx] = v; return a_
    # ---- the coat: the gun's own recolour on a neutral ground (its swing on a faint mottle, as the sheet's own)
    g = 0.42 * (1.0 + 0.05 * (noise3(pos, 400.0, 3) - 0.5))
    out = full(np.stack([g, g * 0.97, g * 0.93], 1)); m_out = full(np.full(len(pos), 0.1)); s_out = full(np.full(len(pos), 0.36))
    lum = out @ np.array([0.299, 0.587, 0.114], np.float32)
    W, C, CLSF = full(wear), full(cav), full(tcl.astype(np.float32), -1)
    rep = []
    wm._recolour(out, m_out, s_out, valid & (CLSF == COAT), wm.HK["body"], "paint", lum, rep, "tan coat", W * 0.55, C * 0.35, keep_dark=0)
    wm._recolour(out, m_out, s_out, valid & (CLSF == INNER), wm._c(62, 62, 60), "steel", lum, rep, "inside (dark steel)", W * 0.5, C)
    wm._recolour(out, m_out, s_out, valid & (CLSF == CTL), wm.HK["ctl"], "ctl", lum, rep, "pin, nut, screws", W, C)
    # ---- the marking on the left panel: engraved, read with the muzzle to the left
    mask, mw, mh = wm._text_img([("HK  MG5", 3.6), ("Kal. 7,62 mm x 51", 2.2)], 24)
    fz, fy = -0.0300, 0.0372                                          # its top right (muzzle side) corner on the panel
    on_panel = valid & (np.abs(full(nrm[:, 0], 0) + 1.0) < 0.05) & (np.abs(full(pos[:, 0], 0) - (XC - HW - P_D)) < 0.0002)
    Zm, Ym = full(pos[:, 2], 0), full(pos[:, 1], 0)
    u = (fz - Zm) / mw; v = (fy - Ym) / mh
    insd = on_panel & (u >= 0) & (u < 1) & (v >= 0) & (v < 1)
    eng = np.zeros((size, size), np.float32)
    mi = np.clip((v[insd] * mask.shape[0]).astype(int), 0, mask.shape[0] - 1); mj = np.clip((u[insd] * mask.shape[1]).astype(int), 0, mask.shape[1] - 1)
    eng[insd] = mask[mi, mj]
    out *= (1.0 - 0.42 * eng)[:, :, None]; s_out = s_out * (1.0 - 0.35 * eng); rep.append(f"marking: {int((eng > 0.5).sum())} texels")
    # ---- the normal map: flat (the shape is in the mesh) with the coat's faint orange peel and the marking cut in
    hgt = full(noise3(pos, 3000.0, 21) * 0.5 + noise3(pos, 9000.0, 23) * 0.5) * 0.15 - gaussian_filter(eng, 0.7) * 1.2
    gy_, gx_ = np.gradient(hgt); nx, ny = -gx_ * 0.6, gy_ * 0.6; nz = np.ones_like(nx); ln = np.sqrt(nx * nx + ny * ny + 1)
    nmap = np.stack([nx / ln, ny / ln, nz / ln], 2) * 0.5 + 0.5
    # ---- the specular kept off the sharp edges' sparkle (the gun's bake does the same)
    geo_k = np.clip(full(np.exp(-(dv / 0.0005) ** 2)) * 1.4, 0, 1)
    s_out = np.clip(s_out * (1.0 - 0.25 * geo_k), 0.05, 0.46)
    AO = full(ao, 1.0)
    # ---- carried over the charts' edges (the mips read there)
    _, (iy, ix) = distance_transform_edt(~valid, return_indices=True)
    def ext(a_): return a_[iy, ix]
    out, m_out, s_out, AO, nmap = ext(out), ext(m_out), ext(s_out), ext(AO), ext(nmap)
    base = np.clip(out * 255 + 0.5, 0, 255).astype(np.uint8)
    rgba = np.zeros((size, size, 4), np.float32); rgba[:, :, 0] = m_out; rgba[:, :, 1] = AO; rgba[:, :, 3] = s_out
    Image.fromarray(base, "RGB").save(os.path.join(out_dir, f"{key}_base.png"), compress_level=3)
    Image.fromarray(np.clip(nmap * 255 + 0.5, 0, 255).astype(np.uint8), "RGB").save(os.path.join(out_dir, f"{key}_normal.png"), compress_level=3)
    Image.fromarray(np.clip(rgba * 255 + 0.5, 0, 255).astype(np.uint8), "RGBA").save(os.path.join(out_dir, f"{key}_ms.png"), compress_level=3)
    return rep, float(valid.mean())

# ============================================================== main
def main():
    parts = read_bin(SRC)
    names = [p[0] for p in parts]
    body, cover = parts[names.index("body")], parts[names.index("cover")]
    # ---- the old receiver's rear and the old cover's rear cut out, exactly on the planes the new parts close over
    P, N, U, T = body[2], body[3], body[4], body[5]; nt0 = len(T)
    P, N, U, T, c1 = subtract_box(P, N, U, T, ((None, None), (-0.0125, None), (-0.1720, -0.1280)))
    P, N, U, T, c2 = subtract_box(P, N, U, T, ((None, None), (0.0235, None), (-0.1280, BAND[3])))
    P, N, U, T, c5 = subtract_box(P, N, U, T, ((-0.0700, 0.0285), (0.0235, 0.0950), (BAND[3], FZ1)))       # (the feed housing)
    P, N, U, T, c6 = subtract_box(P, N, U, T, ((0.0285, 0.0500), (0.0250, 0.0560), (BAND[3], 0.1045))); c2 += c5 + c6   # (the port bracket)
    for box in CUTS2: P, N, U, T, c = subtract_box(P, N, U, T, box); c2 += c
    P, N = smooth_rest(P, N, T, [((None, None), (-0.0125, None), (-0.1720, -0.1280)), ((None, None), (0.0235, None), (-0.1280, BAND[3])),
                                 ((-0.0700, 0.0285), (0.0235, 0.0950), (BAND[3], FZ1)), ((0.0285, 0.0500), (0.0250, 0.0560), (BAND[3], 0.1045))] + CUTS2, "body")
    body[2:] = [P, N, U, T]
    print(f"body: {nt0} -> {len(T)} triangles ({c1 + c2} cut on the planes)")
    P, N, U, T = cover[2], cover[3], cover[4], cover[5]; nt0 = len(T)
    P, N, U, T, c3 = subtract_box(P, N, U, T, ((None, None), (None, None), (None, None)))      # (all of it: the nose, the knuckle and the ears are new)
    pv = cover[1]                                               # (and the torn lump on its right flank, under the new catch)
    P, N, U, T, c4 = subtract_box(P, N, U, T, ((0.0146 - pv[0], None), (0.0540 - pv[1], 0.0795 - pv[1]), (CZ1 - pv[2], 0.0440 - pv[2]))); c3 += c4
    cover[2:] = [P, N, U, T]
    print(f"cover: {nt0} -> {len(T)} triangles ({c3} cut)")
    # ---- the new parts
    mg = parts[names.index("mag")]; mg[2], mg[3] = smooth_rest(mg[2], mg[3], mg[5], [], "box")
    body_prims = receiver_parts() + front_parts(); cover_prims = cover_rear()
    prims = body_prims + cover_prims
    offsets = [np.zeros(3)] * len(body_prims) + [np.zeros(3)] * len(cover_prims)
    for pr in prims: pr.N, pr.fn, pr.wid = prim_normals(pr)
    area = sum(float(np.abs(np.cross(pr.UV[1::3] - pr.UV[0::3], pr.UV[2::3] - pr.UV[0::3])).sum() * 0.5) for pr in prims)
    T_ = min(4200.0, math.sqrt(0.62 * SHEET * SHEET / area))
    while True:
        ch = charts_of(prims, T_)
        if pack(ch, SHEET): break
        T_ *= 0.95
    for c in ch:
        pr = prims[c["prim"]]
        if not hasattr(pr, "uv01"): pr.uv01 = np.zeros_like(pr.UV)
        q = c["uv"] + np.array([c["ox"], c["oy"]]); pr.uv01[c["idx"]] = np.stack([q[:, 0] / SHEET, 1.0 - q[:, 1] / SHEET], 1)
    print(f"{len(prims)} pieces, {sum(len(p.P) // 3 for p in prims)} triangles, {len(ch)} charts, {area * 1e4:.0f} cm2 of surface at {T_:.0f} texels a metre")
    rep, fill = bake(prims, offsets, T_, SHEET, MG)
    for r in rep: print("   ", r)
    print(f"    sheet {SHEET}: {fill * 100:.0f}% drawn")
    # ---- the new parts' .bin: "body" on the gun, "cover" from the cover's hinge
    out = []
    for nm, group, piv in (("body", body_prims, np.zeros(3)), ("cover", cover_prims, HINGE)):
        Pc = np.concatenate([p.P for p in group]) - piv; Nc = np.concatenate([p.N for p in group]); Uc = np.concatenate([p.uv01 for p in group])
        Pw, Nw, Uw, Tw = weld(Pc, Nc, Uc); out.append([nm, piv, Pw, Nw, Uw, Tw])
        print(f"  {nm}: {len(Pw)} corners, {len(Tw)} triangles")
    write_bin(os.path.join(MG, "hk_mg5_rcv.bin"), out)
    write_bin(os.path.join(MG, "hk_mg5.bin"), parts)
    # a preview of the whole gun (the new parts on the old) for the renders
    prev = [list(p) for p in parts] + [["rcv_" + o[0]] + o[1:] for o in out]
    if os.path.isdir(r"D:\Alkarama\mg5rear"): write_bin(r"D:\Alkarama\mg5rear\merged.bin", prev)

if __name__ == "__main__":
    main()
