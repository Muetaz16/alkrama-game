"""The finished sheets of the guns rebuilt by Tools/blender/gun_hd.py (16 Dec 2026, owner: "each part's colour as in the photographs").

  python Tools/gun_hd_paint.py <key> <dir>        -> <key>_base/_normal/_ms.png there

Every part keeps the source's own light and wear (it was made from the photographs) but takes its one colour from them: medians
read off the owner's pictures in C:/(sources)/..., a part at a time - the M4A1's brown rail with its tan stock and magazine, the
green boxes of the PKM and PKP, the tan pouches of the M249 and M240B, the HKs' tan coat with their paler polymer. The lettering is
drawn anew in real letters: "MK" for the HK mark, "MK 4" for "M4A1" (the armoury's list keeps the real names)."""
import sys, os, json, numpy as np, cv2
from scipy.ndimage import gaussian_filter, distance_transform_edt
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import weapon_markings as WM
key, D = sys.argv[1], sys.argv[2]; NATO = key in ("m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k")
J = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Benghazi", "Resources", "Weapons", "NATO" if NATO else "MG", key + ".json")))
base = cv2.cvtColor(cv2.imread(f"{D}/raw_base.png", -1)[..., :3], cv2.COLOR_BGR2RGB).astype(np.float32) / 255; H = base.shape[0]; sg = H / 4096
nrm = np.load(f"{D}/raw_normal.npy").astype(np.float32); ao = np.load(f"{D}/raw_ao.npy").astype(np.float32)[..., 0]; mr = np.load(f"{D}/raw_mr.npy").astype(np.float32)
S = np.load(f"{D}/low.npz"); uv, part, cap, P, t = S["uv"], S["part"], S["cap"], S["P"], S["t"]; names = [str(n) for n in S["names"]]
Q = uv.reshape(-1, 3, 2) * [H, -H] + [0, H]; FN = np.cross(P[t[:, 2]] - P[t[:, 0]], P[t[:, 1]] - P[t[:, 0]]); FN /= np.maximum(np.linalg.norm(FN, axis=1, keepdims=True), 1e-12)
if np.mean((FN * S["N"].reshape(-1, 3, 3).mean(1)).sum(1) > 0) < .5: FN = -FN
pid = np.full((H, H), -1, np.int32); capm = np.zeros((H, H), np.uint8); pos = np.zeros((H, H, 3), np.float32); fnx = np.zeros((H, H), np.float32)
for i in range(len(t)):
    p = np.round(Q[i]).astype(np.int32); cv2.fillConvexPoly(pid, p, int(part[i])); cv2.fillConvexPoly(fnx, p, float(FN[i, 0]))
    if cap[i]: cv2.fillConvexPoly(capm, p, 1)
for i in range(len(t)):
    q = Q[i]; x0, y0 = np.maximum(np.floor(q.min(0)).astype(int) - 1, 0); x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int) + 1, H - 1); d = (q[1, 1] - q[2, 1]) * (q[0, 0] - q[2, 0]) + (q[2, 0] - q[1, 0]) * (q[0, 1] - q[2, 1])
    if abs(d) < 1e-9 or x1 < x0 or y1 < y0: continue
    X, Y = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5); a = ((q[1, 1] - q[2, 1]) * (X - q[2, 0]) + (q[2, 0] - q[1, 0]) * (Y - q[2, 1])) / d; b = ((q[2, 1] - q[0, 1]) * (X - q[2, 0]) + (q[0, 0] - q[2, 0]) * (Y - q[2, 1])) / d; c = 1 - a - b
    g = min(1., 1.2 / max(np.sqrt(abs(d)), 1e-3)); sub = pos[y0:y1 + 1, x0:x1 + 1]; m = (a > -g) & (b > -g) & (c > -g) & ((sub == 0).all(2) | ((a >= 0) & (b >= 0) & (c >= 0))); sub[m] = (a[..., None] * P[t[i, 0]] + b[..., None] * P[t[i, 1]] + c[..., None] * P[t[i, 2]])[m]
on = pid >= 0; good = on & ~(((base.sum(2) < .004) & (np.abs(nrm).sum(2) < 1e-4)) | (capm > 0)); print(key, "covered %.0f%%, no source under %.2f%%" % (on.mean() * 100, (on & ~good).sum() / on.sum() * 100))
ix = distance_transform_edt(~good, return_distances=False, return_indices=True); fill = lambda a: a[ix[0], ix[1]]
flat = np.array([.5, .5, 1], np.float32)
if key in ("m249", "pkp", "pkm"):      # the source's sheets are sharpened into a weave on the plain steel: smoothed, the edges and the print kept
    bl = base.copy(); bl[~good] = np.median(base[good], 0); bl = cv2.bilateralFilter(cv2.bilateralFilter(bl, 11, .24 if key == 'm249' else .10, 4), 11 if key == 'm249' else 9, .16 if key == 'm249' else .07, 4); st_ = good & (base.max(2) - base.min(2) < .10); base[st_] = bl[st_]
    nl = nrm.copy(); nl[~good] = flat; nb_ = cv2.bilateralFilter(nl, 11, .26 if key == 'm249' else .16, 4); nrm[st_] = nb_[st_]
base, mr, pid, pos, fnx = map(fill, (base, mr, pid, pos, fnx)); nrm = fill(np.where(np.abs(nrm).sum(2, keepdims=True) < 1e-4, flat, nrm)); nrm[capm > 0] = flat
L3 = np.array([.299, .587, .114], np.float32); lum = base @ L3; mx, mn = base.max(2), base.min(2); sat = (mx - mn) / np.maximum(mx, 1e-3); warm = base[..., 0] - base[..., 2]; x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]; ax = np.abs(x)
out = base.copy(); metal = np.zeros((H, H), np.float32); smooth = np.full((H, H), .22, np.float32); clean = lambda m, k=9: cv2.medianBlur(m.astype(np.uint8), k) > 0; is_ = lambda *n: np.isin(pid, [names.index(q) for q in n if q in names])
def paint(sel, rgb, met, smo, broad=.12, fine=.6, hue=.3):
    """one coat: its broad light and dark evened to `broad` of their swing, its fine marks kept at `fine`"""
    if sel.sum() < 200: return
    w = sel.astype(np.float32); lo = gaussian_filter(lum * w, 26 * sg) / np.maximum(gaussian_filter(w, 26 * sg), 1e-3); med = np.median(lum[sel]); k = np.clip(lum / np.maximum(lo, 1e-3), .5, 1.7) ** fine * np.clip(lo / med, .5, 1.8) ** broad
    hu = base / np.maximum(lum[..., None], 1e-3); hm = np.maximum(np.median(hu[sel], 0), 1e-3); tg = np.array(rgb, np.float32) / 255; c0 = np.median(base[sel], 0) * 255
    out[sel] = np.clip(tg * (1 + hue * np.clip(hu[sel] / hm - 1, -.4, .4)) * k[sel][:, None], 0, 1); metal[sel] = met; smooth[sel] = smo; print("   part %5.1f%%  source %s -> %s" % (sel.mean() * 100, c0.astype(int), rgb))
BLK, GUN = (46, 46, 47), (50, 50, 48)
tan = clean(((sat > .20) & (warm > .05) & (lum > .16)) | ((lum > .40) & (warm > .03) & (key == 'scarh') & is_('stock_factory'))); red = (base[..., 0] > 1.9 * base[..., 1]) & (base[..., 0] > .25); white = lum > .55
if NATO:
    sm, (h0, h1), rb, mz = J["stockMount"][2], J["handguardZ"], J["receiverBottomY"], J["magPivot"][2]; bore, rail, butt = J["boreY"], J["railTopY"], J["buttZ"]; body = is_('body')
    barrel = body & ((z > h1 + .003) | ((z > h0) & (np.hypot(x, y - bore) < .0125))); sights = (body & (y > rail + .004)) | is_('sight'); tube = body & (z < sm - .005); grip = body & (y < rb - .008) & (z < mz - .045) & (z > sm - .005) & ~tube; stock = is_('stock_factory'); pad = stock & (z < butt + .012); mag = is_('mag'); rest = body & ~barrel & ~sights & ~tube & ~grip
    paint(np.ones_like(on), BLK, .30, .33, .35, .7)
    paint(barrel, GUN, .55, .35, .3, .7); paint(tube, BLK, .45, .33, .3, .7); paint(sights, (44, 44, 45), .12, .30, .3, .7)
    if key in ("hk416", "hk417"):
        c = (141, 119, 78) if key == "hk416" else (140, 117, 77); paint(rest & tan, c, .08, .33, .08, .6); gs = grip & (tan | (lum > .2)); paint(gs, c, 0, .20, .08, .6); own_ = out.copy(); paint(gs, (148, 125, 92), 0, .20, .1, .7); w_ = np.clip((rb - .010 - y) / .016, 0, 1)[..., None]; out[gs] = (own_ * (1 - w_) + out * w_)[gs]; paint(stock & ~pad & tan, (150, 127, 95), 0, .20, .1, .7)
        paint(rest & ~tan & (lum > .10), (58, 58, 56), .50, .31, .3, .7)
        paint(is_('bolt'), BLK, .30, .33, .3, .7)
        if key == "hk416": paint(mag, (143, 126, 100), 0, .20, .1, .75)
    elif key == "scarh":
        block = (z > .298) & (z < .432) & (y > .0525) & (y < .0815) & (ax > .0232); side = rest & (block | ((z > .262) & (y <= .0525))); lever = rest & ~tan; up = rest & ~side & (y > .040) & ~lever; lw = rest & ~side & (y <= .040) & ~lever
        paint(up, (145, 125, 94), .12, .34, .08, .6); paint(lw, (151, 132, 106), 0, .21, .08, .7); paint(side, BLK, .10, .28, .3, .7); paint(grip | (rest & ~tan & (y < .003) & (z < .036)), BLK, 0, .22, .3, .8); paint(stock & ~pad & tan, (152, 133, 107), 0, .20, .1, .7); paint(mag, (136, 119, 90), .10, .30, .1, .7); paint(is_('bolt'), BLK, .30, .33, .3, .7)
    elif key == "m4a1":
        hg = rest & (z > h0 - .002) & (np.hypot(x, y - bore) > .0135); paint(rest & ~hg, (50, 50, 52), .35, .34, .3, .7); paint(hg, (80, 63, 53), .25, .32, .2, .75); paint(grip, (47, 47, 48), 0, .22, .3, .8); paint(stock & ~pad & (warm > .03), (150, 131, 104), 0, .20, .1, .7); paint(mag & (warm > .03), (139, 122, 97), 0, .20, .1, .75)
    else:
        poly = dict(hk437=grip | stock | mag, g36k=rest | grip | stock, famas=rest | grip | stock)[key]; paint(poly & ~sights & ~barrel & ~tube, (48, 48, 49), .02, .23, .35, .8)
        if key == "hk437": paint(rest, (50, 50, 51), .30, .33, .35, .75)
        if key == "famas": paint(mag, (52, 52, 51), .40, .32, .35, .75)
    if key in ("hk417", "g36k"): paint(mag, (70, 66, 60), 0, .52, .05, .10, .05)
    if key == "hk417": paint(mag & tan & (y < np.nanmin(np.where(mag, y, 9)) + .034), (140, 117, 80), 0, .24, .1, .7)      # (its floor plate in the coat's sand, the smoked walls over it)
    paint(pad, (42, 42, 43), 0, .13, .3, .7)
    trig = None
else:
    body = is_('body', 'cover', 'belt'); mag = is_('mag'); st = -.17 if key != "m240b" else -.145; stock = body & (z < st); grip = body & (y < -.005) & (z < -.01) & (z > -.16); bar = body & (z > .30) & (np.hypot(x, y - .045) < .016)
    dark = np.ones_like(on)
    tgt = dict(m249=(58, 57, 54), m240b=(58, 58, 55), pkp=(46, 46, 46), pkm=(48, 48, 47))[key]; paint(dark, tgt, .45, .33, .75, .8, .5)
    paint(bar, GUN, .55, .35, .6, .8)
    if key in ("m249", "m240b"):
        cloth = mag & clean((sat > .18) & (warm > .04)); paint(cloth, (118, 98, 68) if key == "m249" else (120, 101, 72), 0, .07, .6, 1.); paint(mag & ~cloth, BLK, .05, .30, .4, .7)
        hs = body & (y > .052) & (z > .17) & (z < .42) & ~bar; paint(hs | (is_('cover') & (y > .07)), BLK, .10, .28, .4, .75)
        light = body & (z > .40) & (lum > 1.5 * np.median(lum[body])) & (sat < .2); paint(clean(light), (104, 101, 94), .62, .34, .6, .8)
    else:
        green = mag & (base[..., 1] >= base[..., 0] * .97) & (base[..., 1] > base[..., 2] * 1.08); paint(mag, (62, 65, 49), .10, .28, .35, .8); strap = mag & clean((warm > .10) & (sat > .3) & (base[..., 0] > base[..., 1] * 1.08)); paint(strap, (112, 92, 62), 0, .08, .5, .9)
    paint((stock | grip), BLK, 0, .22, .4, .8)
    # the round that lies in the box's mouth, as the rest of the belt: brass, its bullet in copper, the links left dark
    rb_ = dict(m249=(.072, .146, -.0260, 1.120e-1), m240b=(.082, .166, -.0270, 1.300e-1), pkp=(.100, .186, -.0185, 1.560e-1)).get(key)
    if rb_: rd = (mag | (is_('body') & (y < -.0065))) & (z > rb_[0]) & (z < rb_[1]) & (y > rb_[2]) & (warm > .05) & (sat > .18) & (lum > .12) & ((x < -.012) if key != "pkp" else (x > .030) & (warm > .12) & (base[..., 0] > base[..., 1] * 1.12)); paint(rd & (z < rb_[3]), (186, 138, 66), .85, .45, .2, .5, .1); paint(rd & (z >= rb_[3]), (150, 88, 58), .80, .42, .2, .5, .1)
    if key == "pkm":
        wood = clean((sat > .38) & (warm > .12)); paint(wood & (stock | ((z < -.06) & (y > -.004) & (y < .085))), (146, 84, 44), 0, .36, .5, .75, .6); paint((wood | (warm > .05)) & ~(stock | ((z < -.06) & (y > -.004) & (y < .085))) & ~mag & ((y > .085) | grip), (70, 39, 33), 0, .36, .5, .9, .4)
        metal_st = stock & ~wood & (lum < .2); paint(metal_st, BLK, .40, .32, .5, .8)
# ---------------------------------------------------------------- the marks, in real letters
# each the source's own garbled print wiped where it stood (read off the walls in millimetres: z from, z to, y from, y to) and
# the same thing written there in letters that can be read. what: words, "@safe/@semi/@auto" the selector's pictograms,
# "#MK" the maker's mark in outline, "" only wiped, "~" only its colour quietened (a scribble on a lever)
def draw(what, w_mm, h_mm, k=60):
    """the print filling a box w x h mm, k texels a millimetre: 0..1"""
    W, Hh = int(w_mm * k), int(h_mm * k)
    if what[0] == "@": a = WM._icon(what[1:], h_mm, k)[0]
    else:
        wd = what.lstrip("#"); f = ImageFont.truetype(WM.FONT_B, int(h_mm * k * 1.38)); bb = f.getbbox(wd); im = Image.new("L", (bb[2] - bb[0] + 8, bb[3] - bb[1] + 8), 0); ImageDraw.Draw(im).text((4 - bb[0], 4 - bb[1]), wd, 255, font=f); a = np.asarray(im, np.float32) / 255
        if what[0] == "#":
            a = cv2.resize(a, (W, Hh), interpolation=cv2.INTER_AREA); d = distance_transform_edt(a > .5) - distance_transform_edt(a <= .5); a = np.clip(1.3 - np.abs(d - .55 * k * .5) / (.42 * k * .5), 0, 1).astype(np.float32)
    r_ = min(W / a.shape[1], Hh / a.shape[0] * 1.02); w2 = int(a.shape[1] * np.clip(W / a.shape[1], r_ * .8, r_ * 1.3)); h2 = int(a.shape[0] * r_) if what[0] == "@" else Hh
    return cv2.resize(a, (max(8, min(w2, W)), max(8, min(h2, Hh))), interpolation=cv2.INTER_AREA), k
def stamp(side, z0_, z1_, y0_, y1_, what, how, left=True):
    z0_, z1_ = min(z0_, z1_) / 1000, max(z0_, z1_) / 1000; y0_, y1_ = min(y0_, y1_) / 1000, max(y0_, y1_) / 1000; m = .0007; wall = (fnx * side > .35) & is_('body', 'cover'); box = wall & (z > z0_ - m) & (z < z1_ + m) & (y > y0_ - m) & (y < y1_ + m)
    if box.sum() < 60: print("   mark", what, "met no wall"); return
    xm = np.percentile(x[box] * side, 85); box &= x * side > xm - .0035; ring = wall & (z > z0_ - .004) & (z < z1_ + .004) & (y > y0_ - .004) & (y < y1_ + .004) & ~box & (x * side > xm - .003) & (out @ L3 < .62); g = np.median(out[ring if ring.sum() > 150 else box], 0)
    if what == "~": l = out[box] @ L3; c = l > 1.25 * (g @ L3); q = out[box]; q[c] = g; out[box] = q; return
    # the coat round it carried over it: each texel from the ring's, the near ones more, with the coat's own grain
    if ring.sum() > 150:
        from scipy.spatial import cKDTree
        rp = np.c_[z[ring], y[ring]]; rc = out[ring]; o_ = np.abs(rc @ L3 - g @ L3) < .30 * (g @ L3) + .01; rp, rc = rp[o_], rc[o_]; d_, j_ = cKDTree(rp).query(np.c_[z[box], y[box]], k=min(160, len(rp))); w_0 = 1 / (d_ + .0012) ** 2; fl = (rc[j_] * w_0[..., None]).sum(1) / w_0.sum(1)[:, None]
        gr = rc[np.random.RandomState(5).randint(0, len(rc), box.sum())] @ L3 / max(np.median(rc @ L3), 1e-3); out[box] = fl * (1 + .35 * (np.clip(gr, .85, 1.15) - 1))[:, None]
    else: out[box] = g
    nrm[box] = nrm[box] * .25 + (nrm[ring].mean(0) if ring.sum() > 150 else flat) * .75      # (to the wall's own turn there: laid flat, the box showed at a grazing light)
    if not what: return
    a, k = draw(what, (z1_ - z0_) * 1000, (y1_ - y0_) * 1000); px = k * 1000.; w_, h_ = a.shape[1], a.shape[0]
    lz = (z1_ - z) if side < 0 else (z - z0_); off = 0 if left and side < 0 else ((z1_ - z0_) * px - w_) if left and side > 0 and what[0] not in "@#" else ((z1_ - z0_) * px - w_) / 2      # the line starts at the muzzle's end of the box on the left, ends there on the right
    u = lz * px - off; v = (y1_ - y) * px - ((y1_ - y0_) * px - h_) / 2; ok = box & (u >= 0) & (u < w_ - 1) & (v >= 0) & (v < h_ - 1); t_ = max(1., px * 1.0 / TEXM); aa = gaussian_filter(a, t_ * .45) if t_ > 1.5 else a; kk = aa[v[ok].astype(int), u[ok].astype(int)][:, None]
    col = dict(white=(.82, .82, .79), red=(.74, .09, .06), dark=tuple(g * .40), light=tuple(np.clip(g * 1.35 + .17, 0, .86)), grey=(.50, .50, .50))[how]; out[ok] = out[ok] * (1 - kk * .94) + np.array(col, np.float32) * kk * .94
A3 = np.linalg.norm(np.cross(P[t[:, 1]] - P[t[:, 0]], P[t[:, 2]] - P[t[:, 0]]), axis=1).sum(); e1, e2 = Q[:, 1] - Q[:, 0], Q[:, 2] - Q[:, 0]; U3 = np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]).sum(); TEXM = np.sqrt(U3 / A3); print("   %.1f texels a millimetre" % (TEXM / 1000))
ICON = {"w": ("@safe", "white"), "s": ("@semi", "red"), "a": ("@auto", "red")}
MARK = {
    "hk416": [(-1, 147, 139.5, -3, -8, "", ""), (-1, 171.7, 154, 33.8, 20.5, "#MK", "light"), (-1, 171.7, 140.5, 5.6, .4, "MK416 A5", "light"), (-1, 171.7, 146, -3.2, -7.2, "5.56 mm x 45", "light"), (-1, 187, 162, 87.5, 81.7, "", ""), (-1, 186, 166, 86, 83, "DE  26-9", "light"), (-1, 126, 102.5, 87, 82, "", ""), (-1, 125, 105, 85.8, 83, "11 100 416", "light"), (-1, 71.7, 46, 38.3, 33, "", ""), (-1, 71, 47, 37, 34, "MK 240-07260", "light"),
              (-1, 26.3, 16.3, 38, 32.7, *ICON["s"]), (-1, 43.3, 33, 23, 16.3, *ICON["w"]), (-1, 10.6, -2.8, 22, 15.8, *ICON["a"]),
              (1, 153.3, 171.3, 30.5, 17.5, "#MK", "light"), (1, 135.3, 172, 6.6, -9.9, "", ""), (1, 141, 171.7, 5.6, .4, "MK416 A5", "light"), (1, 146, 171.7, -3.2, -7.2, "5.56 mm x 45", "light"), (1, 117.5, 140, 87.2, 82, "", ""), (1, 154.5, 183.3, 87.2, 82, "", ""), (1, 44.5, 69.2, 38.4, 32.3, "", ""), (1, 46, 68.5, 37, 34, "MK 240-07260", "light"),
              (1, 15, 26.7, 38.8, 32.8, *ICON["s"]), (1, -3.6, 10.2, 22.6, 15.7, *ICON["a"]), (1, 32, 44, 22.9, 15.7, *ICON["w"])],
    "hk417": [(-1, 184.5, 164.2, 25.2, 10.6, "#MK", "light"), (-1, 184.6, 148, 4.8, -12.6, "", ""), (-1, 184, 150, 4, -1.6, "MK417 A2", "light"), (-1, 184, 157, -5, -9, "7.62 mm x 51", "light"), (-1, 75.3, 45.5, 39.6, 30.2, "", ""), (-1, 74.5, 48, 38.4, 35.6, "MK 221-04170", "dark"), (-1, 74.5, 52, 34, 31.4, "CAL 7.62x51", "dark"), (-1, 207, 183.6, 95.8, 88.7, "", ""), (-1, 206, 186, 93.6, 90.6, "DE  26-9", "light"),
              (-1, 25.8, 15.3, 37.5, 32, *ICON["s"]), (-1, 43.6, 31.2, 20.9, 13.6, *ICON["w"]), (-1, 9.6, -3.2, 20.6, 14.4, *ICON["a"]),
              (1, 161.3, 183, 24.9, 8.2, "#MK", "light"), (1, 146, 183, 1.2, -13.8, "", ""), (1, 148, 182, .4, -5.2, "MK417 A2", "light"), (1, 155, 182, -8, -12, "7.62 mm x 51", "light"), (1, 43.4, 74.6, 40.4, 30.2, "", ""), (1, 47.5, 74, 38.8, 36, "MK 221-04170", "dark"), (1, 51.5, 74, 34.4, 31.8, "CAL 7.62x51", "dark"), (1, 182.3, 207, 97, 90, "", ""),
              (1, 13.8, 26.3, 36.6, 31, *ICON["s"]), (1, -3.5, 9.4, 20.2, 13.6, *ICON["a"]), (1, 30.6, 42.2, 20.9, 13.6, *ICON["w"])],
    "m4a1": [(-1, 151, 133, 40.8, 22.8, "", ""), (-1, 150, 134, 37, 26.5, "#MK", "grey"), (-1, 159.2, 125.4, 19.2, 13.9, "", ""), (-1, 157, 127, 18.4, 14.6, "MK 4 CARBINE", "grey"), (-1, 153.6, 129.4, 13.2, 9.4, "", ""), (-1, 152, 131, 12.6, 9.9, "CAL 5.56MM", "grey"), (-1, 153.6, 138, 6, 3.2, "MK4-10262", "white"), (-1, 153.6, 138, 2.4, .2, "SOPMOD II", "white"), (-1, 80.2, 49.8, 42.4, 34.8, "", ""), (-1, 79, 52, 41.6, 38.9, "MK 4 CARBINE", "grey"), (-1, 76, 55, 37.4, 35.2, "US PROPERTY", "grey"), (-1, 49.6, 40.4, 25.7, 22.3, "SAFE", "grey"), (-1, 36, 25.6, 43, 34.6, "", ""), (-1, 35.5, 26.5, 41.4, 38.4, "SEMI", "grey"),
             (1, 133.2, 151.2, 41, 23, "", ""), (1, 134.2, 150.2, 37.3, 26.8, "#MK", "grey"), (1, 127.2, 155.3, 18.8, 13.8, "", ""), (1, 129, 154.5, 18.2, 14.6, "MK 4 CARBINE", "grey"), (1, 129.6, 154.4, 13.6, 9.2, "", ""), (1, 135, 154, 12.6, 9.9, "CAL 5.56MM", "grey"), (1, 139, 154.2, 5.4, 2.6, "MK4-10262", "white"), (1, 139, 154.2, 1.8, -.6, "SOPMOD II", "white"), (1, 51.4, 79.6, 43.2, 35.4, "", ""), (1, 41.4, 50.2, 26.2, 22.8, "SAFE", "grey"), (1, 27.2, 39, 43.6, 34.8, "", ""), (1, 28.5, 37.5, 41.4, 38.4, "SEMI", "grey")],
    "hk437": [(-1, 42.2, 30.8, 18.3, 11.3, *ICON["w"]), (-1, 8, -3.3, 30.8, 23.8, *ICON["s"]), (-1, -5.6, -13, 19.8, 12.9, "@semi", "red"), (-1, 15, -3.6, 8.6, .3, "", ""), (-1, 14, -3, 8, 1.2, *ICON["a"]), (-1, 29.4, 10.5, 30.2, 7.8, "~", ""), (-1, 20.5, -8.5, -10.2, -14.4, "", ""), (-1, 20, -7, -10.8, -13.6, "MK437  .300 BLK", "grey"),
              (1, 29.2, 40.8, 18.8, 11.2, *ICON["w"]), (1, -4.2, 7.8, 30.4, 23.2, *ICON["s"]), (1, -14.8, -4.4, 19.6, 12.4, "@semi", "red"), (1, -4.4, 19.6, 9.4, -.2, "", ""), (1, 17, 19.6, 12.4, 6, "", ""), (1, -4, 13, 7.8, 1, *ICON["a"]), (1, 13, 27, 28, 12, "~", ""), (1, -9.4, 20.3, -9.8, -14, "", ""), (1, -7, 19.5, -10.6, -13.4, "MK437  .300 BLK", "grey")],
    "g36k": [(-1, 24.2, 12.6, 52.8, 46, *ICON["w"]), (-1, 34, 26.4, 48, 31.4, "~", ""), (-1, 9, -2.2, 39, 32.3, *ICON["s"]), (-1, 36.2, -2.3, 31.4, 21.4, "", ""), (-1, 30, -2, 28.8, 22, *ICON["a"]),
             (1, 12, 25, 52, 45.4, *ICON["w"]), (1, 25, 33, 50.4, 43.4, "~", ""), (1, -3.2, 8.4, 39.4, 32.3, *ICON["s"]), (1, -3.2, 33, 32, 22.2, "", ""), (1, -3, 28, 29.4, 22.6, *ICON["a"])],
    "scarh": [(-1, 54.2, 14.6, 110.4, 98.8, "", ""), (-1, 53.8, 17, 109.6, 105, "MK 17 MOD 0", "white"), (-1, 53.8, 37, 103.2, 99.8, "7.62x51", "white"), (-1, -8, -30.4, 105.4, 100.8, "", ""), (-1, -9, -29, 104.4, 102, "MK17-0417", "white"), (-1, 195.8, 160.4, 77.2, 59.8, "", ""), (-1, 195.3, 161.5, 76.2, 71.8, "MK 17 MOD 0", "white"), (-1, 195.3, 179, 69.8, 66.6, "7.62x51", "white"), (-1, 195.3, 170, 64.2, 61.2, "FN HERSTAL", "white"),
              (1, 14, 56.2, 112, 99.4, "", ""), (1, 18, 55, 111, 106.4, "MK 17 MOD 0", "white"), (1, 38.5, 55, 104.4, 101, "7.62x51", "white"), (1, -32, -9, 106.6, 101.4, "", ""), (1, -30, -10, 105, 102.6, "MK17-0417", "white"), (1, 160.6, 196, 77.8, 60.8, "", ""), (1, 161.5, 195, 76.8, 72.4, "MK 17 MOD 0", "white"), (1, 178.5, 195, 70.6, 67.4, "7.62x51", "white"), (1, 170, 195, 65, 62, "FN HERSTAL", "white")],
}
if key == "m4a1": paint(rest & (x > 0) & (fnx > .6) & (z > .0865) & (z < .1605) & (y > .0595) & (y < .0735), (92, 92, 89), .60, .36, .4, .8)      # (the bolt in the ejection port: bare steel, as on the photograph)
for q in MARK.get(key, []): stamp(*q)
if key == "m240b":      # rounds printed flat on the right wall, where the photograph has none: the wall's own coat along the gun in their place
    from scipy.spatial import cKDTree
    wl = (body | (mag & (y > -.0225))) & (fnx > .3) & (z > .070) & (z < .200) & (y > -.0240) & (y < .0300) & (x > .015); gone = wl & (z > .0845) & (z < .1690) & (((y > .0150) & (y < .0275)) | ((y > -.0030) & (y < .0118)) | ((y > -.0235) & (y < -.0040)))
    rv = np.hypot(z - .0880, y - .0125) < .0042; rv |= np.hypot(z - .1285, y - .0125) < .0042; rv |= (np.hypot(z - .0880, y + .0088) < .0038) | (np.hypot(z - .1300, y + .0088) < .0038); gone |= wl & (y < .0275) & clean(warm > .05)
    dn = wl & body & ~gone & (warm < .04); ol = out @ L3; q1, q3 = np.percentile(ol[dn], [20, 72]); dn &= (ol > q1) & (ol < q3); q_ = lambda m: np.c_[z[m], y[m] * 8, x[m] * 8]; d_, j_ = cKDTree(q_(dn)).query(q_(gone), k=24); out[gone] = np.median(out[dn][j_], 1); metal[gone] = metal[dn][j_[:, 0]]; smooth[gone] = smooth[dn][j_[:, 0]]; nrm[gone] = nrm[gone] * .35 + flat * .65
if key == "scarh":      # the maker's ring: white lines on the coat, not a dark plate
    for s_, zc, yc in ((-1, .031, .0686), (1, .0306, .0692)):
        el = ((z - zc) / .0118) ** 2 + ((y - yc) / .0097) ** 2; pl = body & (fnx * s_ > .35) & (el < 1) & (ax > .0215); rg = body & (fnx * s_ > .35) & (el > 1.15) & (el < 2) & tan; l_ = gaussian_filter(lum, .8); lv = l_[pl & ~tan]; c_ = np.median(out[rg], 0)
        k_ = np.clip((l_ - np.percentile(lv, 45)) / max(np.percentile(lv, 88) - np.percentile(lv, 45), .01), 0, 1) * (~tan) ; k_ = np.maximum(k_, np.clip(1 - np.abs(el - .90) / .10, 0, 1)); out[pl] = (c_ * (1 - k_[..., None] * .8) + np.array((.82, .82, .79)) * k_[..., None] * .8)[pl]; metal[pl] = .12; smooth[pl] = .34
r = mr[..., 1]; rl = gaussian_filter(r, 20 * sg); smooth = np.clip(smooth - np.clip(.4 * (r - rl), -.035, .035), .03, .54); cavity = np.clip(ao, 0, 1); out *= (1 - .22 * (1 - cavity))[..., None]
inner = capm > 0; out[inner] = np.array([44, 43, 42]) / 255; metal[inner] = .4; smooth[inner] = .25
w = lambda n, a: cv2.imwrite(f"{D}/{key}_{n}.png", a); w("base", cv2.cvtColor((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8), cv2.COLOR_RGB2BGR))
n = nrm * 2 - 1; n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-4); w("normal", cv2.cvtColor(((n * .5 + .5) * 255 + .5).astype(np.uint8), cv2.COLOR_RGB2BGR))
ms = np.zeros((H, H, 4), np.uint8); ms[..., 2] = metal * 255; ms[..., 1] = np.clip(.15 + .85 * cavity, 0, 1) * 255; ms[..., 3] = smooth * 255; w("ms", ms)
