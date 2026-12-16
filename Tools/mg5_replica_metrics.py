#!/usr/bin/env python3
"""
The HK MG5 measured against its real side view (Docs/weapons/mg5-replica-brief.md, section 0 and 5).

  python Tools/mg5_replica_metrics.py            the gun as it is now (hk_mg5 + hk_mg5_rcv + hk_mg5_parts)
  python Tools/mg5_replica_metrics.py --before   the gun before mg5_parts.py (its kept copy of hk_mg5.bin + hk_mg5_rcv)

Prints, for the brief's gates:
  - the side outline's IoU against the reference picture (D:/Alkarama/refs/mg5/real_left.jpg; light background, the
    gun 1119 mm long in it), best of +-40 px up and down; and the gun's length and height
  - per part of the gun: triangles, the median bend between neighbouring triangles (degrees), the dent (the median,
    by area, of how far each triangle's normal turns from its surroundings' within 3 mm - a bevel's facets turn only
    along their narrow band, a crumpled plate everywhere), the dented share (area turned more than 10 deg), the open edges
    (an edge with one triangle on it, positions welded at 0.01 mm) - the crumpled generated mesh read 8.6-13.2 deg
    and thousands of open edges; the receiver made in code 5.7 and 40
  - the coat's colour (16 Dec 2026): the median of the tan pixels in the armoury's plain shots (D:/Alkarama/mg5replica/
    mg5_plain_y180.png = the left side, mg5_plain_y0.png = the right, from PaintProbe -painttag) against the same in the
    reference pictures - CIEDE2000 as rendered, and after one gain on the luminance that brings the shot's exposure to the
    picture's (the references are generated images under their own unknown light, the armoury lifts every gun 1.3-1.5x:
    the gain takes out the brightness only, never the hue or the chroma); with studio_hk416.png beside it, the same
    measure for the HK416 whose colour was calibrated, as the control
The reference stays outside the repository; without it the IoU is skipped.
"""
import os, sys, struct
import numpy as np
from scipy.spatial import cKDTree
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MG = os.path.join(ROOT, "Assets", "Benghazi", "Resources", "Weapons", "MG")
REF = r"D:\Alkarama\refs\mg5\real_left.jpg"
BACKUP = r"D:\Alkarama\mg_source\bin_backup\hk_mg5_after_rcv.bin"
HINGE = np.array([0.0, 0.066, 0.1602]); MAGPIV = np.array([-0.0085, -0.0090, 0.1019])

def read_bin(path):
    d = open(path, "rb").read(); o = 4; n = struct.unpack_from("<i", d, o)[0]; o += 4; out = []
    for _ in range(n):
        ln = d[o]; o += 1; nm = d[o:o + ln].decode(); o += ln
        piv = np.frombuffer(d, "<f4", 3, o).astype(float); o += 12
        nv, nt = struct.unpack_from("<ii", d, o); o += 8
        P = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).astype(float); o += nv * 32
        T = np.frombuffer(d, "<i4", nt * 3, o).reshape(-1, 3).copy(); o += nt * 12
        out.append((nm, P, T))
    return out

def gun(before):
    files = [(BACKUP if before else os.path.join(MG, "hk_mg5.bin"), "gen"), (os.path.join(MG, "hk_mg5_rcv.bin"), "rcv")]
    if not before: files.append((os.path.join(MG, "hk_mg5_parts.bin"), "parts"))
    parts = []
    for f, tag in files:
        for nm, P, T in read_bin(f):
            if not len(P) or nm == "belt": continue
            if nm == "mag" and tag == "gen" and not before: continue     # (the factory draws the parts' box instead)
            if nm == "cover" and tag == "rcv": P = P + HINGE
            if nm == "mag": P = P + MAGPIV
            parts.append((tag, nm, P, T))
    return parts

def region(c, nm):
    z, y = c[:, 2], c[:, 1]
    r = np.full(len(c), "receiver", object)
    r[z > 0.183] = "handguard/fore"
    r[(z > -0.172) & (z < 0.046) & (y < -0.006)] = "grip/trigger"
    r[z < -0.172] = "stock"
    if nm == "mag": r[:] = "box/pouch"
    return r

def bends(P, T):
    key = np.round(P * 1e5).astype(np.int64); _, w = np.unique(key, axis=0, return_inverse=True); w = w.reshape(-1)[T]
    good = (w[:, 0] != w[:, 1]) & (w[:, 1] != w[:, 2]) & (w[:, 0] != w[:, 2]); w = w[good]; Tg = T[good]
    n = np.cross(P[Tg[:, 1]] - P[Tg[:, 0]], P[Tg[:, 2]] - P[Tg[:, 0]]); ln = np.linalg.norm(n, axis=1); ok = ln > 1e-14
    n = n / np.maximum(ln, 1e-14)[:, None]
    e = np.concatenate([w[:, [0, 1]], w[:, [1, 2]], w[:, [2, 0]]]); f = np.tile(np.arange(len(w)), 3)
    s = np.sort(e, 1); order = np.lexsort((s[:, 1], s[:, 0])); s, f = s[order], f[order]
    same = np.all(s[1:] == s[:-1], 1)
    _, cnt = np.unique(s, axis=0, return_counts=True); open_e = int((cnt == 1).sum())
    i = np.nonzero(same)[0]; fa, fb = f[i], f[i + 1]; k = ok[fa] & ok[fb]
    ang = np.degrees(np.arccos(np.clip(np.einsum("ij,ij->i", n[fa[k]], n[fb[k]]), -1, 1)))
    mid = 0.5 * (P[Tg[fa[k]]].mean(1) + P[Tg[fb[k]]].mean(1))
    # dents: each triangle's normal against its surroundings' (area-weighted, within 3 mm, the same side) - a bevel's
    # facets turn only along their narrow band, a crumpled plate everywhere
    cen = P[Tg].mean(1); area = 0.5 * ln; nw = n * area[:, None]
    tree = cKDTree(cen); dev = np.zeros(len(cen))
    for i, nb in enumerate(tree.query_ball_point(cen, 0.003, workers=-1)):
        nb = np.asarray(nb); same = (n[nb] @ n[i]) > 0.0; m = nw[nb[same]].sum(0); lm = np.linalg.norm(m)
        dev[i] = np.degrees(np.arccos(np.clip(m @ n[i] / max(lm, 1e-18), -1, 1))) if lm > 0 else 0.0
    return ang, mid, open_e, cen, dev, area

def main():
    before = "--before" in sys.argv
    parts = gun(before)
    print(f"== the MG5 {'before mg5_parts.py' if before else 'now'}")
    # the outline
    # the machined sights the game adds (GunCadSights, "hk_mg5"), as boxes in the side view: the rear's ears, the front
    # post's column and hood
    for lo, hi in (((-0.006, 0.1125, -0.1027), (0.006, 0.1342, -0.0897)), ((-0.004, 0.0900, 0.4706), (0.004, 0.1083, 0.4876)),
                   ((-0.0075, 0.1083, 0.4761), (0.0075, 0.1233, 0.4821))):
        q = np.array([[x, y, z] for x in (lo[0], hi[0]) for y in (lo[1], hi[1]) for z in (lo[2], hi[2])])
        parts.append(("sights", "sights", q, np.array([[0, 1, 3], [0, 3, 2], [4, 5, 7], [4, 7, 6], [0, 1, 5], [0, 5, 4], [2, 3, 7], [2, 7, 6]])))
    A = np.vstack([P for _, _, P, _ in parts]); b0, b1 = A.min(0), A.max(0); L = b1[2] - b0[2]
    print(f"length {L * 1000:.0f} mm, height {(b1[1] - b0[1]) * 1000:.0f} mm, height/length {(b1[1] - b0[1]) / L:.3f} (real picture 0.276)")
    if os.path.exists(REF):
        W = 1241; s = W / L; Hh = int((b1[1] - b0[1]) * s) + 4; im = Image.new("L", (W + 4, Hh), 0); dr = ImageDraw.Draw(im)
        for _, _, P, T in parts:
            X = (b1[2] - P[:, 2]) * s; Y = (b1[1] - P[:, 1]) * s
            for t in T: dr.polygon([(X[i], Y[i]) for i in t], fill=255)
        m = np.asarray(im) > 0
        a = np.asarray(Image.open(REF).convert("RGB")).astype(int); bg = np.median(a[:20, :20].reshape(-1, 3), 0)
        r = (np.abs(a - bg).sum(2) > 60); r[int(a.shape[0] * 0.74):] = False; ys, xs = np.nonzero(r)
        r = r[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
        h = max(r.shape[0], m.shape[0]) + 80; Rm = np.zeros((h, 1245), bool); G0 = np.zeros((h, 1245), bool)
        Rm[40:40 + r.shape[0], :r.shape[1]] = r; G0[40:40 + m.shape[0], :m.shape[1]] = m
        best = max(((Rm & np.roll(G0, dy, 0)).sum() / (Rm | np.roll(G0, dy, 0)).sum(), dy) for dy in range(-40, 41))
        print(f"side outline IoU against the real picture: {best[0]:.3f} (shift {best[1]} px)")
        if "--overlay" in sys.argv:
            G = np.roll(G0, best[1], 0); out = sys.argv[sys.argv.index("--overlay") + 1]
            Image.fromarray(np.stack([Rm * 255, G * 255, np.zeros_like(Rm, np.uint8)], 2).astype(np.uint8)).save(out)
    else:
        print("side outline IoU: skipped (no reference picture at", REF, ")")
    # the surfaces
    rows = {}
    for tag, nm, P, T in parts:
        if tag == "sights": continue
        ang, mid, open_e, cen, dev, area = bends(P, T)
        rg_e = region(mid, nm); rg_t = region(cen, nm)
        for rg in np.unique(np.concatenate([rg_e, rg_t])):
            d = rows.setdefault(rg, {"ang": [], "dev": [], "area": [], "tris": 0, "open": 0, "src": set()})
            d["ang"].append(ang[rg_e == rg]); d["dev"].append(dev[rg_t == rg]); d["area"].append(area[rg_t == rg]); d["tris"] += int((rg_t == rg).sum()); d["src"].add(tag)
        # open edges counted on the part as a whole, given to its biggest region
        if open_e:
            u, c = np.unique(rg_t, return_counts=True); rows[u[np.argmax(c)]]["open"] += open_e
    tot = 0
    print(f"{'part':16s} {'triangles':>9s} {'median bend':>11s} {'dent':>6s} {'dented':>7s} {'open edges':>10s}  from")
    for rg in ("stock", "grip/trigger", "receiver", "box/pouch", "handguard/fore"):
        if rg not in rows: continue
        d = rows[rg]; a = np.concatenate(d["ang"]); dv = np.concatenate(d["dev"]); w = np.concatenate(d["area"]); tot += d["tris"]
        o = np.argsort(dv); cw = np.cumsum(w[o]); dmed = dv[o][np.searchsorted(cw, 0.5 * cw[-1])]; share = w[dv > 10].sum() / w.sum()
        print(f"{rg:16s} {d['tris']:9d} {np.median(a):10.1f}d {dmed:5.1f}d {share * 100:6.1f}% {d['open']:10d}  {'+'.join(sorted(d['src']))}")
    print(f"{'all':16s} {tot:9d}")

def _lab(rgb):
    c = np.asarray(rgb, float) / 255.0; c = np.where(c > 0.04045, ((c + 0.055) / 1.055) ** 2.4, c / 12.92)
    xyz = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]]) @ c
    xyz = xyz / np.array([0.95047, 1.0, 1.08883]); f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.array([116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])])


def de2000(rgb1, rgb2):
    (L1, a1, b1), (L2, a2, b2) = _lab(rgb1), _lab(rgb2)
    C1, C2 = np.hypot(a1, b1), np.hypot(a2, b2); Cb = (C1 + C2) / 2; G = 0.5 * (1 - np.sqrt(Cb ** 7 / (Cb ** 7 + 25 ** 7)))
    a1p, a2p = (1 + G) * a1, (1 + G) * a2; C1p, C2p = np.hypot(a1p, b1), np.hypot(a2p, b2)
    h1, h2 = np.degrees(np.arctan2(b1, a1p)) % 360, np.degrees(np.arctan2(b2, a2p)) % 360
    dL, dC, dh = L2 - L1, C2p - C1p, h2 - h1
    if abs(dh) > 180: dh -= 360 * np.sign(dh)
    dH = 2 * np.sqrt(C1p * C2p) * np.sin(np.radians(dh / 2)); Lb, Cbp = (L1 + L2) / 2, (C1p + C2p) / 2
    hb = (h1 + h2) / 2 if abs(h1 - h2) <= 180 else (h1 + h2 + 360) / 2
    T = 1 - 0.17 * np.cos(np.radians(hb - 30)) + 0.24 * np.cos(np.radians(2 * hb)) + 0.32 * np.cos(np.radians(3 * hb + 6)) - 0.2 * np.cos(np.radians(4 * hb - 63))
    SL = 1 + 0.015 * (Lb - 50) ** 2 / np.sqrt(20 + (Lb - 50) ** 2); SC = 1 + 0.045 * Cbp; SH = 1 + 0.015 * Cbp * T
    RT = -2 * np.sqrt(Cbp ** 7 / (Cbp ** 7 + 25 ** 7)) * np.sin(np.radians(60 * np.exp(-((hb - 275) / 25) ** 2)))
    return float(np.sqrt((dL / SL) ** 2 + (dC / SC) ** 2 + (dH / SH) ** 2 + RT * (dC / SC) * (dH / SH)))


def tan_median(path, top=None):
    a = np.asarray(Image.open(path).convert("RGB")).astype(int)
    if top: a = a[:top]
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    m = (r > 60) & (r > g) & (g > b) & ((r - b) > 25) & ((r - b) < 120) & (r < 250)
    return np.median(a[m], 0) if m.sum() > 500 else None


def matched(game, ref):
    """game's colour with its linear luminance brought to ref's by one gain on all three channels"""
    lin = lambda c: np.where(np.asarray(c, float) / 255 > 0.04045, ((np.asarray(c, float) / 255 + 0.055) / 1.055) ** 2.4, np.asarray(c, float) / 255 / 12.92)
    srgb = lambda l: 255 * np.where(l > 0.0031308, 1.055 * np.clip(l, 0, None) ** (1 / 2.4) - 0.055, 12.92 * l)
    w = np.array([0.2126, 0.7152, 0.0722]); lg, lr = lin(game), lin(ref)
    k = (w @ lr) / max(1e-6, w @ lg); return srgb(lg * k), k


def colour():
    shots = r"D:\Alkarama\mg5replica"; refs = os.path.dirname(REF)
    pairs = (("left", "mg5_plain_y180.png", "real_left.jpg"), ("right", "mg5_plain_y0.png", "real_right.jpg"))
    if not all(os.path.exists(os.path.join(shots, g)) for _, g, _ in pairs):
        print("coat colour: skipped (no armoury shots in", shots, ")"); return
    print(f"{'coat colour':16s} {'picture':>15s} {'armoury':>15s} {'dE2000':>7s} {'gain':>5s} {'dE matched':>10s}")
    for side, g, r in pairs:
        rc, gc = tan_median(os.path.join(refs, r), 560), tan_median(os.path.join(shots, g))
        mc, k = matched(gc, rc)
        print(f"{side:16s} {'/'.join(f'{v:.0f}' for v in rc):>15s} {'/'.join(f'{v:.0f}' for v in gc):>15s} {de2000(rc, gc):7.1f} {k:5.2f} {de2000(rc, mc):10.1f}")
    hk = os.path.join(shots, "studio_hk416.png")
    if os.path.exists(hk):
        hc = tan_median(hk); alb = np.array([126.0, 105.0, 68.0])           # hk416_base.png's coat, the calibrated colour
        mc, k = matched(hc, alb)
        print(f"{'HK416 (control)':16s} {'/'.join(f'{v:.0f}' for v in alb):>15s} {'/'.join(f'{v:.0f}' for v in hc):>15s} {de2000(alb, hc):7.1f} {k:5.2f} {de2000(alb, mc):10.1f}")


if __name__ == "__main__":
    main()
    if "--before" not in sys.argv: colour()
