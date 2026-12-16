"""The finished sheets of a gun rebuilt from its full source (Tools/blender/gun_hd_*.py), 16 Dec 2026.

  python Tools/gun_hd_sheets.py <key> <dir with raw_*.npy/png and low.npz>      -> <key>_base/_normal/_ms.png there

Base: the source's own colours with its baked-in smears cleaned (a coat is one paint: its colour brought to the photographs',
its broad blotches evened, the fine wear kept), hollows a little darker. MS: R metal, G occlusion, A smoothness by what the
part is made of - painted aluminium, black polymer, phosphated steel, cloth, rubber - never over 0.48 (no sparks)."""
import sys, numpy as np, cv2
from scipy.ndimage import gaussian_filter, distance_transform_edt
key, D = sys.argv[1], sys.argv[2]
rgb = lambda f: cv2.cvtColor(cv2.imread(f, cv2.IMREAD_UNCHANGED)[..., :3], cv2.COLOR_BGR2RGB)
CONF = {
    # the coat as the photographs have it (sRGB, the median of its lit side), and what counts as the coat in the source
    "hk_mg5": dict(coat=(140, 116, 79), cloth=(122, 100, 68)),
}[key]
base = rgb(f"{D}/raw_base.png").astype(np.float32) / 255; H = base.shape[0]
nrm = np.load(f"{D}/raw_normal.npy").astype(np.float32); ao = np.load(f"{D}/raw_ao.npy").astype(np.float32)[..., 0]; mr = np.load(f"{D}/raw_mr.npy").astype(np.float32)
S = np.load(f"{D}/low.npz"); uv, part, cap, P, t = S["uv"], S["part"], S["cap"], S["P"], S["t"]
px = lambda tri: np.round(np.c_[uv[tri * 3 + np.arange(3)][:, 0] * H, (1 - uv[tri * 3 + np.arange(3)][:, 1]) * H]).astype(np.int32)
# what lies where on the sheet: the part, the place on the gun (a triangle's own), the cut faces
pid = np.full((H, H), -1, np.int32); capm = np.zeros((H, H), np.uint8); pos = np.zeros((H, H, 3), np.float32); C = P[t].mean(1)
for i in range(len(t)):
    p = px(i); cv2.fillConvexPoly(pid, p, int(part[i])); 
    if cap[i]: cv2.fillConvexPoly(capm, p, 1)
# the place on the gun of every texel (each triangle's corners carried across it)
for i in range(len(t)):
    q = uv[i * 3:i * 3 + 3] * [H, -H] + [0, H]; x0, y0 = np.maximum(np.floor(q.min(0)).astype(int) - 1, 0); x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int) + 1, H - 1)
    d = (q[1, 1] - q[2, 1]) * (q[0, 0] - q[2, 0]) + (q[2, 0] - q[1, 0]) * (q[0, 1] - q[2, 1])
    if abs(d) < 1e-9 or x1 < x0 or y1 < y0: continue
    X, Y = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5); a = ((q[1, 1] - q[2, 1]) * (X - q[2, 0]) + (q[2, 0] - q[1, 0]) * (Y - q[2, 1])) / d; b = ((q[2, 1] - q[0, 1]) * (X - q[2, 0]) + (q[0, 0] - q[2, 0]) * (Y - q[2, 1])) / d; c = 1 - a - b
    g = min(1., 1.2 / max(np.sqrt(abs(d)), 1e-3)); m = (a > -g) & (b > -g) & (c > -g) & ((pos[y0:y1 + 1, x0:x1 + 1] == 0).all(2) | ((a >= 0) & (b >= 0) & (c >= 0)))
    pos[y0:y1 + 1, x0:x1 + 1][m] = (a[..., None] * P[t[i, 0]] + b[..., None] * P[t[i, 1]] + c[..., None] * P[t[i, 2]])[m]
miss = ((base.sum(2) < .004) & (np.abs(nrm).sum(2) < 1e-4)) | (capm > 0)
on = pid >= 0; good = on & ~miss
print("sheet covered %.0f%%, no source under %.2f%% of it" % (on.mean() * 100, (on & miss).sum() / on.sum() * 100))
ix = distance_transform_edt(~good, return_distances=False, return_indices=True); fill = lambda a: a[ix[0], ix[1]]
base = fill(base); mr = fill(mr); nrm = np.where(np.abs(nrm).sum(2, keepdims=True) < 1e-4, np.array([.5, .5, 1], np.float32), nrm); nrm = fill(nrm) if good.any() else nrm; nrm[capm > 0] = (.5, .5, 1); pid = fill(pid); pos = fill(pos)
lum = base @ np.array([.299, .587, .114], np.float32); mx, mn = base.max(2), base.min(2); sat = (mx - mn) / np.maximum(mx, 1e-3); warm = (base[..., 0] - base[..., 2])
x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
out = base.copy(); metal = np.zeros((H, H), np.float32); smooth = np.full((H, H), .22, np.float32)
names = ['body', 'cover', 'mag', 'belt', 'sight', 'handle']
if key == "hk_mg5":
    red = (base[..., 0] > 1.9 * base[..., 1]) & (base[..., 0] > .25) & (y < .01) & (z > -.11) & (z < .01)
    white = (lum > .5) & (y < .01) & (z > -.11) & (z < .01)
    coat = (sat > .20) & (warm > .05) & (lum > .16) & ~red & ~white; coat = cv2.medianBlur(coat.astype(np.uint8), 9) > 0
    ax = np.abs(x); rad = np.hypot(x, y - .045)
    # what the photographs have in one colour whatever the source's smears: the front sight and its block, the bipod, the side rails, the barrel and gas tube seen through the holes
    coat &= ~((z > .452) | ((z > .186) & (y < -.0222)) | ((z > .283) & (z < .402) & (y < -.0135) & (ax < .02)) | ((z > .300) & (z < .395) & (y > .0025) & (y < .0275) & (ax > .0235)) | ((z > .17) & (rad < .0115)) | ((z > .17) & (np.hypot(x, y - .010) < .0125)))
    chute = (z > .026) & (z < .140) & (y > -.0120) & (y < .060) & (x < -.016); coat |= chute & ((lum > .20) & (sat > .12) | (z < .050) | (z > .132) | (y < .030))
    coat &= ~((pid == 2) & (y > -.0285))
    cloth = (pid == 2) & coat & (y < -.030); snap = (pid == 2) & ~coat & (y < -.030)
    black = ~coat & ~red & ~white
    gasblock = black & (z > .455) & (z < .495) & (y < .078) & (lum > .22)
    rubber = black & (z < -.36)
    barrel = black & (z > .36) & (y > .02) & ~gasblock
    def paint(sel, target, broad, k_fine):
        # one paint: its broad light and dark evened to `broad` of their swing, its fine marks kept at k_fine
        w = sel.astype(np.float32); sg = H / 4096
        lo = gaussian_filter(lum * w, 26 * sg) / np.maximum(gaussian_filter(w, 26 * sg), 1e-3); med = np.median(lum[sel]); f = np.clip(lum / np.maximum(lo, 1e-3), .55, 1.6); g = np.clip(lo / med, .6, 1.4)
        k = (f ** k_fine) * (g ** broad); hue = base / np.maximum(lum[..., None], 1e-3); hm = np.median(hue[sel], 0); tg = np.array(target, np.float32) / 255; tl = tg @ np.array([.299, .587, .114], np.float32)
        c = (tg[None] * (1 + .35 * (hue[sel] / hm - 1))) * k[sel][:, None]; out[sel] = np.clip(c, 0, 1)
    paint(coat & ~cloth & ~chute, CONF["coat"], .10, .62); paint(coat & chute, CONF["coat"], .05, .15)
    paint(cloth, CONF["cloth"], .55, .95)
    paint(black & ~gasblock & ~rubber, (45, 45, 46), .20, .55); paint(gasblock, (88, 84, 78), .5, .8); paint(rubber, (40, 40, 41), .4, .7)
    ink = (pid == 1) & (x < 0) & (z > -.065) & (z < .005) & (y > .062) & (y < .078) & (lum < .40 * 0.85); out[ink] = np.array([56, 45, 31]) / 255
    out[red] = np.clip(base[red] * np.array([.95, .55, .55]), 0, 1)
    metal[black & ~rubber] = .30; smooth[black & ~rubber] = .34; metal[barrel] = .55; smooth[barrel] = .36; metal[gasblock] = .65; smooth[gasblock] = .34
    smooth[coat] = .30; smooth[cloth] = .06; smooth[rubber] = .12; poly = coat & ((z < -.215) | ((y < -.035) & (z < 0))); smooth[poly] = .20
    top = (pid == 2) & ~coat & ~snap; metal[top] = 0; smooth[top] = .30
    grip = black & (z > -.14) & (z < .04) & (y < .004); metal[grip] = 0.05; smooth[grip] = .27
# ---- the maker's mark, drawn as the photographs' raised letters are seen: a dark line round each, the face a little worn
def mark(text, side, zc, yc, h, wide=1.12):
    from PIL import Image, ImageDraw, ImageFont
    k = 40000; f = ImageFont.truetype(r"C:\Windows\Fonts\arialbd.ttf", int(h * k * 1.39)); bb = f.getbbox(text); W = int((bb[2] - bb[0]) * wide) + 160; Hh = bb[3] - bb[1] + 160
    im = Image.new("L", (bb[2] - bb[0] + 4, bb[3] - bb[1] + 4), 0); ImageDraw.Draw(im).text((2 - bb[0], 2 - bb[1]), text, 255, font=f); im = im.resize((W - 160, Hh - 160)); a = np.zeros((Hh, W), np.float32); a[80:80 + im.size[1], 80:80 + im.size[0]] = np.asarray(im) / 255.
    d = distance_transform_edt(a < .5) - distance_transform_edt(a >= .5); sel = (x * side > .012) & (pid != 2); u = (z - zc) * (1 if side > 0 else -1) * k + W / 2; v = (yc - y) * k + Hh / 2
    ok = sel & (u >= 0) & (u < W - 1) & (v >= 0) & (v < Hh - 1); dd = d[v[ok].astype(int), u[ok].astype(int)] / k * 1000.       # mm from the letter's edge, + outside
    line = np.exp(-((dd - .10) / .26) ** 2); face = np.clip(-dd / .5, 0, 1); out[ok] *= (1 - .52 * line + .10 * face)[:, None]
if key == "hk_mg5":
    for side in (-1, 1): mark("MK", side, -.078, .0075, .0118)
# the source's own fine roughness, as a small swing round the part's value
r = mr[..., 1]; rl = gaussian_filter(r, 20 * H / 4096); smooth = np.clip(smooth - np.clip(.4 * (r - rl), -.035, .035), .03, .46)
cavity = np.clip(ao, 0, 1); out *= (1 - .22 * (1 - cavity))[..., None]
inner = capm > 0; out[inner] = np.array([44, 43, 42]) / 255; metal[inner] = .4; smooth[inner] = .25
w = lambda n, a: cv2.imwrite(f"{D}/{key}_{n}.png", a)
w("base", cv2.cvtColor((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8), cv2.COLOR_RGB2BGR))
n = nrm * 2 - 1; n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-4); w("normal", cv2.cvtColor(((n * .5 + .5) * 255 + .5).astype(np.uint8), cv2.COLOR_RGB2BGR))
ms = np.zeros((H, H, 4), np.uint8); ms[..., 2] = metal * 255; ms[..., 1] = np.clip(.15 + .85 * cavity, 0, 1) * 255; ms[..., 3] = smooth * 255; w("ms", ms)
print("done")
