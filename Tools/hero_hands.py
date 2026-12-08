# His bare hands, painted as hands (owner, 8 Dec 2026: "the hands look flattened and swollen, not a fighter's hands").
# The soldier model's hands are a padded glove, one piece with the sleeve; Tools/hero_bare_hands.py had painted the
# glove's texels one flat skin colour - so the glove's cuff over the wrist read as a swollen bare forearm, and the hand
# had no nails, no knuckles, no creases: a smooth pink mitt. Here every glove texel is painted from where it is on the
# hand (the bind pose, metres, from Tools/blender/hero_uniform_raster.py), so the paint follows the hand whatever the
# UV layout:
#   the cuff (the glove's gauntlet, from the end of the sleeve to the wrist) is the SLEEVE: the cloth of the same outfit,
#     taken from the sleeve 4.5 cm further up the arm so the print runs on, with the hem's shadow at the wrist. With the
#     sleeves rolled the cuff is his wrist's skin instead (the <stem>_r_1002 sheets).
#   the hand: his skin (the colour of his face), redder over the knuckles and at the finger tips, paler on the palm;
#     a nail on the end of each finger and the thumb (paler, with its free edge); the creases across each finger at its
#     two joints, at its root on the palm side, and the palm's own lines; the skin's grain.
#   the normal map: the creases cut in and the nails' edges, everything else of the glove's leather smoothed.
# The hand's shape itself is thinned in the game (SoldierUniform.SlimHands) - this paints it.
#   python Tools/hero_hands.py <raster dir from Tools/blender/hero_uniform_raster.py>
# Idempotent: the glove's texels are painted outright, nothing of an earlier run is read there. The normal map is
# taken from Tools/uniform_clean.py's output each time (clean_1002_normal_base.png, written on the first run).
import sys, os, numpy as np
from PIL import Image
from scipy import ndimage
from scipy.spatial import cKDTree
RAS = sys.argv[1]; TEX = "Assets/Benghazi/Characters/Soldier/Textures/"; OUT = "Assets/Benghazi/Resources/Uniform/"
GLOVE, CLOTH = 1, 3
SKIN = np.array([0.700, 0.503, 0.398], np.float32)      # (8 Dec 2026, a shade deeper (x0.92): beside his picture the in-game face still read pale and pink) (owner, 8 Dec 2026, his full picture in the desert shirt: olive-brown, G/R 0.70-0.72 and B/R 0.55-0.59 on his cheek and forearm - was 0.760 0.578 0.486 from the lit forehead, and before that 0.841 0.698 0.627)
#      # his face's colour (Tools/hero_head.py)
WRIST = 0.692                                            # |x| in the bind pose where the sleeve's cuff ends and the hand begins
N = 2048
rng = np.random.default_rng(11)

lab1 = np.load(f"{RAS}/lab_1.npy")[::-1]; pos1 = np.load(f"{RAS}/pos_1.npy")[::-1]       # image rows: top = v 1
lab0 = np.load(f"{RAS}/lab_0.npy")[::-1]; pos0 = np.load(f"{RAS}/pos_0.npy")[::-1]
R = lab1.shape[0]
gl = lab1 == GLOVE
P = pos1[gl].astype(np.float64); A = np.abs(P[:, 0]); Y = P[:, 1]; Z = P[:, 2]
# the left hand is the right's mirror in x: one set of rules for both

# --- where each texel is on its hand ---
# (measured on the raster: palms down in the bind pose, the back of the hand up (+z); the four fingers run out along x
# from 0.797, side by side across y - index, middle, ring, little - each about 2 cm thick; the thumb hangs below the
# index finger's side, out to about 0.79. The same y for both hands: they are each other's mirror in x)
def g(x, s): return np.exp(-0.5 * (x / s) ** 2)
side = np.sign(P[:, 0]).astype(np.int64)
hand = A >= WRIST
thumb = (Y < -0.026) & (Z < 1.332) & (A > 0.715) & (A < 0.80)
finger = (A > 0.797) & ~thumb
fid = np.digitize(Y, [-0.004, 0.0235, 0.0465])                       # 0 index .. 3 little
dtip = np.full(len(A), 9.0); crownk = np.zeros(len(A))
for sd in (-1, 1):
    for f in range(4):
        k = finger & (side == sd) & (fid == f)
        if not k.any(): continue
        tipA = np.quantile(A[k], 0.998); dtip[k] = tipA - A[k]
        # the finger's round, slice by slice: how far up it a texel is (1 the top of the round, -1 its underside)
        ab = np.round(A[k] / 0.002).astype(np.int64); u, inv = np.unique(ab, return_inverse=True)
        zx = np.full(len(u), -9.0); zn = np.full(len(u), 9.0); np.maximum.at(zx, inv, Z[k]); np.minimum.at(zn, inv, Z[k])
        mid = (zx + zn)[inv] * 0.5; half = np.maximum((zx - zn)[inv] * 0.5, 1e-4); crownk[k] = (Z[k] - mid) / half
    k = thumb & (side == sd)
    if k.any():
        q = np.stack([A[k], Y[k], Z[k]], 1); c = q.mean(0); _, _, vt = np.linalg.svd(q - c, full_matrices=False); ax = vt[0]
        t = (q - c) @ ax
        if np.mean(t > 0) > 0.5: pass
        far = t if (q[np.argmax(t)] - c)[0] > (q[np.argmin(t)] - c)[0] else -t       # its end: the way that goes out along the hand
        dtip[k] = far.max() - far
        rad = (q - c) - np.outer(t, ax); out = np.array([0.0, -1.0, -0.35]); out -= ax * (out @ ax); out /= np.linalg.norm(out)
        r = np.linalg.norm(rad, axis=1); crownk[k] = (rad @ out) / np.maximum(r.max() * 0.8, 1e-4)
digit = finger | thumb
top = np.where(digit, crownk > 0.0, Z > 1.352)                       # the back of the hand and of each digit
# nails: on the top of each digit's round, its last 11 mm (the thumb's 12)
nl = np.where(thumb, 0.012, 0.011)
nail = digit & (crownk > 0.42) & (dtip > 0.0012) & (dtip < nl)
nail_root = digit & (crownk > 0.42) & (np.abs(dtip - nl) < 0.0010)
free_edge = nail & (dtip < 0.0028)
# creases across each finger at its two joints (from the tip: 24 and 49 mm; the thumb's one at 30); at its root on the palm side
j1 = np.where(thumb, 0.030, 0.024); j2 = np.where(thumb, 9.0, 0.049)
fold = digit * (g(dtip - j1, 0.0009) + g(dtip - j2, 0.0010)) * np.where(top, 0.45, 1.0)
fold += finger * (~top) * g(A - 0.799, 0.0010)
# the palm's lines: two across it, one round the thumb's root
palm = (~top) & hand & (A < 0.797) & ~thumb
pline = palm * (g(A - (0.752 + 2.0 * (Y - 0.02) ** 2), 0.0008) * (Y > -0.025) + g(A - (0.774 - 0.12 * Y), 0.0008) * (Y > 0.002)
                + g(np.hypot(A - 0.738, (Y + 0.028) * 1.2) - 0.028, 0.0009) * (Y < 0.008))
knuck = 0.5 * top * g(A - 0.795, 0.0075) * ~thumb                          # over the knuckles
tipred = digit * g(dtip, 0.008)
# the back of the hand: its tendons a shade lighter between the wrist and each knuckle
tend = (top & hand & ~digit) * (A < 0.793) * (A > WRIST + 0.012) * (0.5 + 0.5 * np.cos((Y - 0.006) / 0.025 * 2 * np.pi)) * 0.6

# the glove's own large-scale light and dark (its shading of the palm, the back, the fingers' sides)
orig = np.asarray(Image.open(TEX + "Ch15_1002_Diffuse.png").convert("L").resize((R, R), Image.LANCZOS)).astype(np.float32) / 255
m = gl.astype(np.float32)
lo = ndimage.gaussian_filter(np.where(gl, orig, 0), 6 * R / 2048) / np.maximum(ndimage.gaussian_filter(m, 6 * R / 2048), 1e-3)
shade = np.clip(lo[gl] / max(np.median(lo[gl]), 1e-3), 0.86, 1.06) ** 0.5

grain = ndimage.gaussian_filter(rng.random((R, R)).astype(np.float32), 0.8)[gl] - 0.5
sk = np.tile(SKIN, (len(A), 1)).astype(np.float32)
sk *= (1 + 0.10 * grain)[:, None]
sk *= np.where(top, 0.965, 1.0)[:, None]                                                       # a shade more sun on the back
sk = sk * (1 - palm[:, None] * 0.0) + palm[:, None] * (sk * np.array([1.05, 1.0, 0.985]) - sk) * 1.0
sk *= (1 + knuck[:, None] * np.array([0.04, -0.05, -0.06])) * (1 + tipred[:, None] * np.array([0.05, -0.03, -0.04]))
sk *= (1 + 0.035 * tend)[:, None]
sk *= (1 - 0.20 * np.clip(fold, 0, 1))[:, None] * (1 - 0.14 * np.clip(pline, 0, 1))[:, None]
nailc = SKIN * np.array([1.10, 0.99, 0.99]); sk = np.where(nail[:, None], nailc * (1 + 0.03 * grain[:, None]), sk)
sk = np.where(free_edge[:, None], np.array([0.93, 0.88, 0.84]), sk)
sk *= (1 - 0.25 * nail_root)[:, None]
sk *= shade[:, None]

# the sleeve's cloth on the cuff: for each outfit, the colour of its sleeve 4.5 cm further up the arm
cl0 = (lab0 == CLOTH); arm0 = cl0 & (np.abs(pos0[..., 0]) > 0.52) & (np.abs(pos0[..., 0]) < 0.66)
P0 = pos0[arm0].astype(np.float64); tree = cKDTree(P0)
cuff = ~hand
q = P[cuff].copy(); q[:, 0] -= np.sign(q[:, 0]) * 0.045
_, near = tree.query(q)
rows0, cols0 = np.nonzero(arm0)
hem = cuff * g(A - (WRIST - 0.0025), 0.0018)                     # the hem turned in at the wrist, and its shadow on the skin
hem_sh = hand * np.clip(1 - (A - WRIST) / 0.008, 0, 1)

def soft_mask():
    mk = np.asarray(Image.fromarray((gl * 255).astype(np.uint8)).resize((N, N), Image.NEAREST)) > 127
    return ndimage.binary_dilation(mk, iterations=3)

def paint(stem, rolled):
    src = OUT + f"{stem}_1002.png"; cloth_src = OUT + f"{stem}{'_r' if rolled else ''}_1001.png"
    if not os.path.exists(src) or not os.path.exists(cloth_src): return
    img = np.asarray(Image.open(src).convert("RGB").resize((R, R), Image.LANCZOS)).astype(np.float32) / 255
    c1 = np.asarray(Image.open(cloth_src).convert("RGB").resize((R, R), Image.LANCZOS)).astype(np.float32) / 255
    col = sk.copy()
    if rolled:
        col[cuff] = (SKIN * (1 + 0.10 * grain[cuff, None]) * shade[cuff, None])          # his wrist
    else:
        cc = c1[rows0[near], cols0[near]]
        col[cuff] = cc * (1 - 0.35 * hem[cuff, None]) * np.clip(shade[cuff, None] ** 0.6, 0.85, 1.05)
        col[hand] *= (1 - 0.22 * hem_sh[hand])[:, None]
    out = img.copy(); out[gl] = col
    # past the islands' edges a few texels, so the GPU's filtering does not pull in the glove's old colour
    full = np.zeros((R, R, 3), np.float32); full[gl] = col
    have = gl.copy()
    for _ in range(4):
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            s = np.roll(have, (dy, dx), (0, 1)); fill = s & ~have
            full[fill] = np.roll(full, (dy, dx), (0, 1))[fill]; have |= fill
    ring = have & ~gl & (lab1 == 0)
    out[ring] = full[ring]
    dst = OUT + f"{stem}{'_r' if rolled else ''}_1002.png"
    big = Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).resize((N, N), Image.LANCZOS)
    big.save(dst); print(f"[hands] {dst}: {int(gl.sum())} texels - nails {int(nail.sum())}, creases {int((fold > 0.3).sum())}, palm lines {int((pline > 0.3).sum())}, cuff {'skin' if rolled else 'sleeve'} {int(cuff.sum())}")

for stem, can_roll in (("hero", True), ("wood", True), ("desert_c", False), ("urban", False)):
    paint(stem, False)
    if can_roll: paint(stem, True)

# the normal map: the glove's leather smoothed out (from the clean base), the creases and the nails' edges cut in
base = os.path.join(os.path.dirname(os.path.abspath(RAS)), "hero_head", "clean_1002_normal_base.png")          # (kept out of the game's folders: D:/Alkarama/hero_head)
if not os.path.exists(base): Image.open(OUT + "clean_1002_normal.png").save(base)
nm = np.asarray(Image.open(base).convert("RGB").resize((R, R), Image.LANCZOS)).astype(np.float32) / 255
smooth = np.dstack([ndimage.gaussian_filter(nm[..., k], 6) for k in range(3)]) * 0.85 + np.array([0.5, 0.5, 1.0], np.float32) * 0.15
H = np.zeros((R, R), np.float32); Hv = (-0.6 * np.clip(fold, 0, 1) - 0.4 * np.clip(pline, 0, 1) + 0.5 * nail - 0.6 * nail_root + 0.15 * knuck).astype(np.float32)
H[gl] = Hv; H = ndimage.gaussian_filter(H, 0.7)
gy, gx = np.gradient(H)
k = 3.0; nx, ny = -gx * k, gy * k                       # (rows run down the image: v up is -row)
hn = np.dstack([nx, ny, np.ones_like(nx)]); hn /= np.linalg.norm(hn, axis=2, keepdims=True)
hn = hn * 0.5 + 0.5
mk = gl[..., None].astype(np.float32)
detail = smooth * 0 + hn
n2 = nm * (1 - mk) + (smooth * 0.5 + detail * 0.5) * mk
Image.fromarray((np.clip(n2, 0, 1) * 255).astype(np.uint8)).resize((N, N), Image.LANCZOS).save(OUT + "clean_1002_normal.png"); print("[hands] clean_1002_normal.png: leather smoothed, creases and nails cut in")
