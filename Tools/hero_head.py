# The hero's head, painted on its own texture (owner, Dec 2026, from his photos: front, side, arms out).
#   python Tools/hero_head.py <map.bin from HeroHead.Run> <PlayerBody_Albedo.png> <PlayerHead_Albedo.png out> [preview dir]
# HeroHead.Run (Unity) lays the head's pieces of UV out 4.7 times larger on a texture of their own and writes, for
# every texel, where it was on the old texture and where on his head it is. Here the old picture is carried over
# (bicubic) and what it was too coarse to hold is drawn in, all of it in the head's own space (metres, from the middle
# of his eyes: a across, h up, d forward) so nothing breaks at a UV seam:
#   skin   his own, the room's painted light evened out, the scan's clothes taken off his neck, pores
#   eyes   whites, dark brown iris with its rim, pupil, a catchlight, the lid's line and lashes - looking straight ahead
#   brows  dark, hair by hair, thick at the nose and thinning to the temple
#   beard  light stubble: upper lip, chin, jaw and up the cheek to the sideburn, thinning to nothing at its edges
#   lips   their own muted colour, the line between them
#   hair   natural dark chestnut in strands from the crown, shorter on the sides, a little ash grey - more at the
#          temples - and a hairline that thins out hair by hair
# The mesh is not touched: no vertex, weight or bone.
import sys, os, numpy as np
from PIL import Image
from scipy import ndimage

MAP, SRC, OUT = sys.argv[1:4]; PREV = sys.argv[4] if len(sys.argv) > 4 else None
N = 2048
m = np.fromfile(MAP, np.float32).reshape(N, N, 8)                 # row 0 = v 0
ok = ~np.isnan(m[..., 0]); P = np.nan_to_num(m[..., 2:5]); NR = np.nan_to_num(m[..., 5:8])
src = np.asarray(Image.open(SRC).convert("RGB")).astype(np.float32) / 255; SH, SW, _ = src.shape
cx = np.nan_to_num(m[..., 0]) * SW - 0.5; cy = (1 - np.nan_to_num(m[..., 1])) * SH - 0.5
base = np.stack([ndimage.map_coordinates(src[..., k], [cy, cx], order=3, mode="nearest") for k in range(3)], -1).clip(0, 1)
lum0 = base.mean(-1)

def sstep(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, w): return a * (1 - w[..., None]) + b * w[..., None]

# ---- his head's own frame: from his eyes (the two dark irises of the old picture) ----
front0 = ok & (NR[..., 2] > 0.15)
dk = front0 & (lum0 < 0.16) & (P[..., 1] > 1.66) & (P[..., 1] < 1.75) & (P[..., 2] > 0.06)
lab, n = ndimage.label(dk); sizes = ndimage.sum(dk, lab, range(1, n + 1)); two = np.argsort(sizes)[-2:] + 1
e1, e2 = [P[lab == k].mean(0) for k in two]
if e1[0] < e2[0]: e1, e2 = e2, e1                                  # e1: the eye at the greater x
L = e1 - e2; L[1] = 0; L /= np.linalg.norm(L); U = np.array([0, 1.0, 0]); F = np.cross(L, U); F /= np.linalg.norm(F)
if F[2] < 0: F = -F
E0 = (e1 + e2) / 2
Q = P - E0; A = Q @ L; Hh = Q @ U; D = Q @ F                        # a across (towards e1), h up, d forward
NF = NR @ F; NL = NR @ L; NU = NR @ U
half = np.linalg.norm(e1 - e2) / 2
# The two dark blobs are not his eyes' middles (Dec 2026, measured against his nose: their midpoint stood 9 mm off the
# line of his nose - one eye was painted 12 mm inside its socket, the other 7 mm outside its own, which read as a squint
# and as eyes too close together). His eyes are found again from his face itself: the middle line is the ridge of his
# nose between them, and each eye is the middle of the darkness in the socket on its side of that line.
band = ok & (np.abs(Hh + 0.004) < 0.008) & (D > 0.01) & (np.abs(A) < 0.03)
ridge = band & (D > D[band].max() - 0.004); a_c = float(A[ridge].mean())
new = []
for sign in (1.0, -1.0):
    off = sign * (A - a_c)
    win = ok & (off > 0.017) & (off < 0.042) & (Hh > -0.007) & (Hh < 0.009) & (D > -0.012) & (NF > 0)
    wt = np.clip(0.42 - lum0, 0, 1) ** 2 * win
    new.append((P * wt[..., None]).sum((0, 1)) / max(wt.sum(), 1e-6))
print(f"[hero head] the ridge of his nose {a_c * 1000:+.1f} mm from the blobs' middle; his eyes moved {np.linalg.norm(new[0] - e1) * 1000:.0f} and {np.linalg.norm(new[1] - e2) * 1000:.0f} mm")
e1, e2 = new
if e1[0] < e2[0]: e1, e2 = e2, e1
L = e1 - e2; L[1] = 0; L /= np.linalg.norm(L); F = np.cross(L, U); F /= np.linalg.norm(F)
if F[2] < 0: F = -F
E0 = (e1 + e2) / 2
Q = P - E0; A = Q @ L; Hh = Q @ U; D = Q @ F
NF = NR @ F; NL = NR @ L; NU = NR @ U
half = np.linalg.norm(e1 - e2) / 2
print(f"[hero head] EYES {e1[0]:.4f} {e1[1]:.4f} {e1[2]:.4f} {e2[0]:.4f} {e2[1]:.4f} {e2[2]:.4f}: {half * 2000:.0f} mm apart, turned {np.degrees(np.arctan2(-F[0], F[2])):.0f} deg")
print(f"[hero head] eyes {np.round(e1, 4)} {np.round(e2, 4)}: {half * 2000:.0f} mm apart, his head turned {np.degrees(np.arctan2(-F[0], F[2])):.0f} deg in the bind pose")

# ---- 3-D value noise ----
rng = np.random.default_rng(1977); PERM = rng.permutation(256); PERM = np.concatenate([PERM, PERM]); VAL = rng.random(256).astype(np.float32)
def vnoise(p):
    i = np.floor(p).astype(np.int64); f = (p - i).astype(np.float32); f = f * f * (3 - 2 * f)
    def h(dx, dy, dz): return VAL[PERM[PERM[(i[..., 0] + dx) & 255] + ((i[..., 1] + dy) & 255)] + ((i[..., 2] + dz) & 255) & 255]
    x00 = h(0, 0, 0) * (1 - f[..., 0]) + h(1, 0, 0) * f[..., 0]; x10 = h(0, 1, 0) * (1 - f[..., 0]) + h(1, 1, 0) * f[..., 0]
    x01 = h(0, 0, 1) * (1 - f[..., 0]) + h(1, 0, 1) * f[..., 0]; x11 = h(0, 1, 1) * (1 - f[..., 0]) + h(1, 1, 1) * f[..., 0]
    y0 = x00 * (1 - f[..., 1]) + x10 * f[..., 1]; y1 = x01 * (1 - f[..., 1]) + x11 * f[..., 1]
    return y0 * (1 - f[..., 2]) + y1 * f[..., 2]
def fbm(p, octv=3):
    s, a, t = 0, 0.5, 0
    for k in range(octv): s = s + a * vnoise(p * (2 ** k) + 17.3 * k); t += a; a *= 0.5
    return s / t
HS = np.stack([A, Hh, D], -1)                                       # head space, metres

# ---- where the hair is: the old picture's dark brown, in the part of the head where hair grows ----
r, g, b = base[..., 0], base[..., 1], base[..., 2]
alien = ok & (np.nan_to_num(m[..., 0]) > 1.5)                      # the sewn-in triangles: no colour of their own on the old picture
green = (ok & (g > r * 0.98)) | alien | (ok & (lum0 > 0.36) & ((r - b) < 0.13 * r))     # (and the grey cloth under his ear: skin is never that colourless)                                         # the scan's collar and its camouflage, sewn on to his neck and crown
scalp = np.maximum.reduce([sstep(0.030, 0.038, Hh), sstep(-0.044, -0.056, D) * sstep(-0.036, -0.024, Hh), sstep(-0.095, -0.115, D) * sstep(-0.090, -0.060, Hh)])
dark = np.where(green, 0.0, sstep(0.36, 0.26, lum0))               # 1 where the old picture is hair-dark
crown = sstep(0.070, 0.080, Hh) * sstep(0.045, 0.035, D)                                   # the top and back: hair whatever the old picture has there
nape = sstep(-0.105, -0.125, D) * sstep(-0.085, -0.055, Hh) * np.where(green, 1.0, 0.0)     # the back of his head under the scan's collar
hair = (np.maximum.reduce([dark, crown, nape]) * scalp * ok).astype(np.float32)
# the forehead and face are never hair, whatever shadow the old picture has on them
# His hairline, from his photos (Dec 2026) and not from the old picture's shadow (which came down in a point on his
# forehead): level across his forehead 57 mm over his eyes, square at the temple 30 mm behind them, then down the side
# of his face in front of his ear to the sideburn. In front of the ear the hair is this shape and nothing else.
hlF = 0.060 - 0.017 * np.clip(np.abs(A) / 0.064, 0, 1) ** 3 + 0.0012 * np.sin(A * 260)        # (an arch, as in the owner's six pictures: highest in the middle, rounding down into the temple - level and square it read as a cap)
hlF0 = hlF        # (painted at 64: the strands at its edge and the lift of the hair bring it down to the 57 of his photos)
dE = np.interp(Hh, [-0.040, -0.013, 0.025, 0.050], [-0.066, -0.062, -0.050, -0.030])        # how far forward it comes at each height
design = np.maximum(sstep(hlF - 0.004, hlF + 0.010, Hh), sstep(dE + 0.009, dE - 0.005, D) * sstep(-0.046, -0.026, Hh))        # (owner, Dec 2026: "no sharp artificial hair edges" - the hair comes in over 14 mm, thinning hair by hair, not over 6)
frontw = sstep(-0.078, -0.066, D)
old_hair = hair.copy()
hair = (hair * (1 - frontw) + design * frontw * ok).astype(np.float32)
# The nape (owner, Dec 2026: "stray hair low on the right of his hair"): behind the ear the old picture's darkness was
# hair on one side down to 70 mm under his eyes and none on the other, in loose dashes. There too the hair is a shape
# of its own: everything above one level line across the back of his neck, nothing under it.
# (Under it everywhere behind the ear; filled in above it only on the back of the head itself - not on the ears, which
# stand in the same depth and came out hairy. Lowest in the middle, rising to behind each ear, and a taper, not a cut.)
hN = -0.068 + 0.014 * np.clip(np.abs(A) / 0.06, 0, 1) ** 2
backw = sstep(-0.070, -0.085, D); backf = sstep(-0.104, -0.116, D)
napeline = sstep(hN - 0.007, hN + 0.007, Hh)
hair = (np.minimum(hair, 1 - backw * (1 - napeline)) * (1 - backf) + napeline * backf * ok).astype(np.float32)
okf = ok.astype(np.float32)
def blur(x, s): return ndimage.gaussian_filter(x * okf, s) / np.maximum(ndimage.gaussian_filter(okf, s), 1e-3) * okf      # within the pieces only: nothing leaks in from the empty texture round them
hair = blur(hair, 6.0)

# ---- skin ----
skinm = ok & (hair < 0.5) & ~green
mean_skin = base[skinm & (NF > 0.3) & (Hh > -0.03) & (Hh < 0.05)].mean(0)
# the room's light, painted into the scan: the skin's own brightness over a few centimetres, evened out by two thirds
# (the old picture has a pale dotted halo a centimetre wide all round his hair - left by the first repainting of it: that is not his skin either)
nearhair = sstep(0.01, 0.10, blur((hair > 0.4).astype(np.float32), 20))
nearhair = np.maximum(nearhair, sstep(0.15, 0.5, blur(old_hair, 5.0)) * (hair < 0.5))        # (and where the old picture had hair that is skin now: his forehead under the raised hairline)
w = (skinm & (nearhair < 0.02)).astype(np.float32); lo = ndimage.gaussian_filter(lum0 * w, 28) / np.maximum(ndimage.gaussian_filter(w, 28), 1e-3)
lo = np.where(skinm & (ndimage.gaussian_filter(w, 28) > 0.05), lo, mean_skin.mean())
dm = float(np.median((lum0 / np.maximum(lo, 1e-3))[w > 0]))             # how the skin's texels sit against their own surroundings, typically
lum_s = lum0 + (lo * dm - lum0) * nearhair         # (skin at the hairline: never darker than the skin beside it - the old picture's hair shadow is not skin)
flat = (lo / mean_skin.mean()) ** -(0.66 + 0.30 * np.clip(np.exp(-((np.abs(A) - half) / 0.020) ** 2 - ((Hh - 0.006) / 0.016) ** 2) * (D > 0), 0, 1))
SKIN = np.array([0.635, 0.503, 0.435], np.float32)                 # his skin in the photos: light olive, warm, not red
tint = base / np.maximum(lum0, 1e-3)[..., None]; tint_mean = mean_skin / mean_skin.mean()
tint = mix(tint, np.broadcast_to(tint_mean, tint.shape), nearhair)        # (the halo's pale pink is not his colour)
eyezone = np.maximum(np.exp(-((np.abs(A) - half) / 0.020) ** 2 - ((Hh - 0.006) / 0.016) ** 2), 0.75 * sstep(0.012, 0.035, Hh) * sstep(-0.02, 0.03, NF)) * sstep(-0.03, 0.0, D)      # round the eyes and on the forehead the scan's painted shadow and shine go altogether
detail = np.clip(lum_s / np.maximum(lo, 1e-3), 0.80, 1.10); detail = 1 + (detail - 1) * (1 - 0.85 * np.clip(eyezone, 0, 1))          # (the scan's thin bright streaks at the edges of its pieces, and its hard shadows, held in)
skin = SKIN * (detail * lo * flat / mean_skin.mean())[..., None] * (0.35 + 0.65 * tint / tint_mean)       # two thirds of each texel's own hue kept (lips, ears, nose)
# his neck under the scan's clothes, and anything else that is not his: plain skin, a little darker under the jaw
fore = skinm & (NF > 0.3) & (Hh > -0.03) & (Hh < 0.05)
level = float(np.median(skin[fore].mean(-1)) / SKIN.mean())           # as bright as the skin just painted on his face
Ls = skin.mean(-1) / (level * SKIN.mean()); fz = sstep(0.004, 0.016, Hh); skin *= (np.clip(Ls, 0.84 + 0.12 * fz, 1.05 - 0.05 * fz) / np.maximum(Ls, 1e-3))[..., None]; skin = mix(skin, SKIN * skin.mean(-1, keepdims=True) / SKIN.mean(), 0.8 * fz)      # no texel of skin far paler or darker than his face: the scan's pale patches at the temples go
plain = SKIN * (level * (1.0 - 0.10 * sstep(-0.09, -0.16, Hh)))[..., None]
notskin = (green | (ok & ~skinm)).astype(np.float32)
notskin = np.clip(blur(notskin, 3) * 1.6, 0, 1)
notskin = np.maximum(notskin, sstep(-0.095, -0.115, D) * sstep(-0.060, -0.078, Hh))        # (the back of his neck under the hair: the scan had its collar there, a pale patch and a green line)
odd = np.abs(tint / tint_mean - 1).max(-1)                           # how far a texel's hue is from skin: the scan's grey and pale-pink patches at his temples and under his ear
notskin = np.maximum(notskin, blur(sstep(0.07, 0.15, odd) * (D < 0.035), 4))
skin = mix(skin, plain, notskin)
# pores and the small unevenness of a face
skin *= (1 + 0.022 * (fbm(HS * 1400, 2) - 0.5) + 0.028 * (fbm(HS * 160, 3) - 0.5))[..., None]      # (fine: at twice this it read as sandpaper in the game's light)
# One flat colour over the whole face is what made it a mannequin (Dec 2026: unlit, his skin was a single beige from
# hairline to collar). Living skin is zoned: more blood in the cheeks, the nose, the ears and the chin; thinner and
# yellower over the bone of the forehead; cooler and a shade darker in the hollow under the eyes and on the lids; and a
# soft mottle of redder and paler everywhere. Each of these is a few per cent - colour, not shadow.
def zone(a0, h0, ra, rh): return np.exp(-(((np.abs(A) - a0) / ra) ** 2 + ((Hh - h0) / rh) ** 2))
frontz = sstep(-0.02, 0.02, D)
cheekz = zone(0.040, -0.034, 0.020, 0.020) * frontz; nosez = zone(0.0, -0.030, 0.013, 0.013) * frontz; chinz = zone(0.0, -0.090, 0.018, 0.012) * frontz
earz = sstep(-0.065, -0.085, D) * sstep(0.060, 0.070, np.abs(A)) * sstep(-0.045, -0.025, Hh) * sstep(0.030, 0.015, Hh)
blood = np.clip(0.75 * cheekz + 0.85 * nosez + 0.45 * chinz + 0.8 * earz, 0, 1)
skin *= (1 + blood[..., None] * np.array([0.045, -0.050, -0.045], np.float32))
browbone = sstep(0.022, 0.040, Hh) * frontz
skin *= (1 + browbone[..., None] * np.array([0.012, 0.004, -0.040], np.float32))
undereye = zone(0.031, -0.0125, 0.014, 0.0055) * frontz; lidz = zone(0.031, 0.0075, 0.015, 0.0040) * frontz
skin *= (1 - undereye[..., None] * np.array([0.085, 0.080, 0.045], np.float32)) * (1 - 0.06 * lidz[..., None])
mott = fbm(HS * 55 + 3.0, 3) - 0.5
skin *= (1 + mott[..., None] * np.array([0.050, -0.030, -0.035], np.float32))
col = skin.copy()

# ---- lips: where the old picture is reddest below the nose ----
red = r / np.maximum(g, 1e-3)
mouthzone = ok & (NF > 0.2) & (Hh < -0.045) & (Hh > -0.085) & (np.abs(A) < 0.030) & (D > 0.0)
rz = np.where(mouthzone, red, 0); thr = np.quantile(red[mouthzone], 0.80)
lipm = blur((rz > thr).astype(np.float32), 5)
lipm = sstep(0.35, 0.65, lipm) * mouthzone
mh = (Hh * lipm).sum() / max(lipm.sum(), 1); ma = (A * lipm).sum() / max(lipm.sum(), 1)
# (Dec 2026, measured on the mesh: the crease between his lips is level from corner to corner and its middle is on the
# line of his nose. The scan's red is not - its middle stood 4 mm to one side, so the lips, and the brows set out from
# the same middle, were painted 4 mm off his face: one corner of the mouth further round his cheek, a one-sided smile.)
ma_scan = ma; ma = 0.0
# His mouth is straight and closed in his photos, the lips full; the scan's is a thin smile (its red runs up at the
# corners). The lips are drawn to his: 42 mm wide, level, the upper 6 mm deep with its bow, the lower 8 mm.
lx = (A - ma) / 0.021; lxc = np.clip(lx, -1, 1)
lup = 0.0060 * (1 - lxc ** 2) ** 0.8 * (1 - 0.14 * np.exp(-(lx / 0.13) ** 2)); llo = 0.0080 * (1 - lxc ** 2) ** 0.6
lipm = blur((mouthzone & (np.abs(lx) < 1) & (Hh < mh + lup) & (Hh > mh - llo)).astype(np.float32), 1.5) * mouthzone
print(f"[hero head] mouth {-mh * 1000:.0f} mm below the eyes, {ma_scan * 1000:+.0f} mm off the middle in the scan's red (painted on the middle); lips {int(lipm.sum())} texels")
LIP = np.array([0.56, 0.295, 0.285], np.float32)        # (rosier: beside clean-shaven skin the old colour did not read as lips at all)
col = mix(col, LIP * (lum0 / np.maximum(lo, 1e-3)).clip(0.7, 1.2)[..., None], lipm * 0.86)
line = np.exp(-((Hh - mh) / 0.0010) ** 2) * sstep(0.023, 0.017, np.abs(A - ma)) * mouthzone          # the line between the lips
col *= (1 - 0.58 * line)[..., None]

# ---- stubble: light, even, thinning at its edges ----
side = sstep(-0.015, -0.075, D)                                     # 0 at the front of the cheek, 1 at the ear
top = -0.046 + 0.050 * side                                         # how high it grows: under the nose at the front, to the sideburn at the ear
beard = sstep(top + 0.012, top - 0.008, Hh) * sstep(-0.165, -0.125, Hh)
beard *= 1 - sstep(-0.085, -0.115, D) * sstep(-0.02, -0.05, Hh)     # not behind the ear, not on the back of the neck
beard *= sstep(-0.13, -0.10, D)
cheek = sstep(0.022, 0.040, np.abs(A - ma)) * sstep(-0.075, -0.045, Hh) * (1 - side)     # thinner on the cheek than on the chin and lip
beard *= 1 - 0.28 * cheek
beard *= (1 - lipm) * (1 - np.clip(line, 0, 1)) * ok * (hair < 0.5)
beard = beard * 0.0        # CLEAN SHAVEN (owner, Dec 2026): no beard, no stubble, no shadow of one - on the colour, the smoothness or the relief
shaveZone = sstep(top + 0.014, top - 0.006, Hh) * sstep(-0.175, -0.130, Hh) * sstep(-0.13, -0.10, D) * ok
grain = fbm(HS * 2600, 2); patch = fbm(HS * 90, 3)
dens = np.clip(beard * (0.86 + 0.08 * (patch - 0.5)), 0, 1)        # (in his photos: a full dark stubble over lip, chin, jaw and cheek)        # (even: its clouds read as dirt on his cheeks)
STUB = np.array([0.235, 0.205, 0.185], np.float32)        # (cool: a brown one read as dirt)
col = mix(col, STUB * 0.78, dens * 0.50)                                   # the shadow of it under the skin
dots = sstep(0.58, 0.76, grain) * dens                              # the hairs themselves
col = mix(col, STUB * 0.5, dots * 0.50)
greyb = sstep(0.80, 0.86, fbm(HS * 2600 + 91.0, 2)) * dens * sstep(-0.07, -0.10, Hh)       # a few grey ones on the chin
col = mix(col, np.array([0.50, 0.48, 0.46], np.float32), greyb * 0.45)

# clean shaven: where a beard grows, the old picture still has the grey grain of one under the skin (it read as a five
# o'clock shadow on his jaw and cheeks). There the skin is his own even colour, with only its fine grain left.
shave = blur((shaveZone * (1 - lipm) * (hair < 0.5)).astype(np.float32), 4) * (1 - np.clip(line, 0, 1))
col = mix(col, SKIN * (level * (1 + 0.025 * (fbm(HS * 160, 3) - 0.5)))[..., None], shave * 0.88)

# ---- brows ----
def brow(sign):
    a = (A - ma) * sign                                             # outward from the middle of the face
    t = (a - 0.008) / 0.047                                         # 0 at the nose end, 1 at the temple end
    centre = 0.0128 + 0.0018 * np.sin(np.clip(t, 0, 1) * np.pi * 0.62) - 0.0040 * np.clip(t - 0.62, 0, 1) / 0.38
    thick = 0.0064 * (1 - 0.55 * np.clip(t, 0, 1) ** 1.5)        # (his photos: 7 mm deep by the nose, a fine point at the temple - 0.0078 read as two caterpillars)
    w = sstep(1.18, 0.30, np.abs(Hh - centre) / thick) * sstep(-0.06, 0.16, t) * sstep(1.06, 0.62, t)      # (soft all round: thinning to nothing at the nose, the temple, above and below)
    return w * (NF > 0.05) * (D > 0.0)
bw = (brow(1) + brow(-1)) * ok
# hairs: fine, lying outward and a little up
bh = fbm(np.stack([(A - ma) * 700, Hh * 3600 + np.abs(A - ma) * 1100, D * 300], -1), 2)
bden = sstep(0.34, 0.52, bh + 0.42 * (bw - 0.5)) * sstep(0.02, 0.30, bw)       # separate hairs, the skin between them; fewer towards the edges
BROW = np.array([0.125, 0.088, 0.064], np.float32)
col = mix(col, BROW * 1.6, bw * 0.36); col = mix(col, BROW, bden * 0.78)

# ---- eyes: looking straight ahead ----
SCL = np.array([0.74, 0.715, 0.685], np.float32); IRIS = np.array([0.125, 0.078, 0.048], np.float32)
eyes_w = np.zeros((N, N), np.float32)
# THE SCULPT (Dec 2026): the fine form the game mesh is too coarse to carry (its points are 4 mm apart) - lids, the fold
# over them, the wings of his nose, the groove of his lip, the lips themselves, the locks of his hair - as height in
# metres over the mesh, at the texture's 0.4 mm. It is baked below into the normal map and into a cavity shade.
sculpt = np.zeros((N, N), np.float32)
def G(x, w): return np.exp(-(x / w) ** 2)
for ec in (e1, e2):
    q = P - ec; a = q @ L; h = q @ U
    dd = q @ F
    near = ok & (np.abs(a) < 0.022) & (np.abs(h) < 0.014) & (np.abs(dd) < 0.016)        # (every texel there, whichever way its triangle faces: the scan's eye is a rough pit, and the ones facing sideways stayed skin - patches in the iris, and half of one eye missing)
    s = 1.0 if (ec - E0) @ L > 0 else -1.0                          # +1: this eye's outer corner is at +a
    ao = a * s                                                     # outward
    # the opening: an almond, its outer corner a little higher
    wdt = 0.0138; x = ao / wdt
    upper = 0.0049 * (1 - np.clip(x, -1, 1) ** 2) ** 0.75 + 0.0003 * x; lower = -0.0036 * (1 - np.clip(x, -1, 1) ** 2) ** 0.9 + 0.0003 * x
    inside = near & (np.abs(x) < 1) & (h < np.nan_to_num(upper)) & (h > np.nan_to_num(lower))
    opn = ndimage.gaussian_filter(inside.astype(np.float32), 1.2)
    rr = np.hypot(a, h - 0.0004)
    eye = SCL * (1 - 0.22 * np.abs(x) ** 2)[..., None] * (1 - 0.30 * sstep(0.0015, 0.0048, h - 0.0002))[..., None]   # whites: greyer to the corners, shaded under the lid
    eye = mix(eye, np.array([0.62, 0.42, 0.38], np.float32), sstep(0.78, 1.0, -x) * 0.5)             # the inner corner
    ir = sstep(0.0060, 0.0052, rr)
    iris = IRIS * (0.75 + 0.9 * sstep(0.0, 0.0058, rr) * (1 - sstep(0.0046, 0.0060, rr)))[..., None]   # lighter round the pupil's ring, a dark rim
    iris *= (0.9 + 0.35 * (fbm(np.stack([np.arctan2(h, a) * 9, rr * 500, a * 0], -1), 2) - 0.5))[..., None]
    eye = mix(eye, iris, ir)
    eye = mix(eye, np.array([0.02, 0.016, 0.014], np.float32), sstep(0.0026, 0.0021, rr))            # pupil
    cl = np.hypot(a - 0.0016, h - 0.0017); eye = mix(eye, np.array([0.93, 0.93, 0.91], np.float32), sstep(0.0008, 0.0004, cl) * 0.85)   # the light in it
    col = mix(col, eye, opn)
    # the lid's line and lashes above, a fine line below, the fold of the lid
    ux = np.clip(x, -1, 1); up = 0.0049 * (1 - ux ** 2) ** 0.75 + 0.0003 * ux; lw = -0.0036 * (1 - ux ** 2) ** 0.9 + 0.0003 * ux
    inx = near & (np.abs(x) < 1.08)
    lash = np.exp(-((h - up - 0.0003) / 0.0008) ** 2) * inx; col *= (1 - 0.72 * lash)[..., None]
    sock = np.exp(-(a / 0.019) ** 2 - ((h - 0.004) / 0.009) ** 2) * near; col *= (1 - 0.20 * sock * (1 - opn))[..., None]       # the socket's own soft shade
    lowl = np.exp(-((h - lw + 0.0002) / 0.0006) ** 2) * inx; col *= (1 - 0.30 * lowl)[..., None]
    fold = np.exp(-((h - up - 0.0036) / 0.0010) ** 2) * inx * sstep(1.05, 0.6, np.abs(x)); col *= (1 - 0.22 * fold)[..., None]
    eyes_w = np.maximum(eyes_w, opn)
    # sculpt of the eye: the ball set back behind the lids (their thickness), a rim on each lid, the fold over the
    # upper lid, the soft hollow under the lower one towards the nose, the corner by the nose
    inxs = ndimage.gaussian_filter(inx.astype(np.float32), 2.0)
    sculpt += (-0.0007 * opn + 0.00030 * G(h - up, 0.0007) * inxs + 0.00022 * G(h - lw, 0.0007) * inxs
               - 0.00050 * G(h - up - 0.0036, 0.0009) * inxs * sstep(1.05, 0.6, np.abs(x))
               + 0.00020 * G(h - up - 0.0058, 0.0016) * inxs * sstep(1.05, 0.5, np.abs(x))
               - 0.00028 * G(h - lw + 0.0050, 0.0020) * near * sstep(0.6, -0.9, x) * sstep(-1.15, -0.8, x)
               - 0.00030 * G(x + 1.06, 0.07) * G(h, 0.0016) * near)

# ---- hair ----
C = E0 - F * 0.085 + U * 0.035                                      # the middle of his skull
pole = (U * 0.94 - F * 0.34); pole /= np.linalg.norm(pole)          # the crown: up and a little back
v = P - C; rad = np.linalg.norm(v, axis=-1) + 1e-6; vn = v / rad[..., None]
ct = np.clip(vn @ pole, -1, 1); theta = np.arccos(ct)               # 0 at the crown
ex = np.cross(pole, L); ex /= np.linalg.norm(ex); ey = np.cross(pole, ex)
phi = np.arctan2(vn @ ey, vn @ ex)
phi = phi + 0.10 * (fbm(HS * 22 + 7.0, 2) - 0.5)        # (a little wave in them: ruled straight they read as a wig)
# strands run from the crown outward: fine across (round the crown), long along
k = 20.0                                                            # (broad locks: at 46 the top read as speckle, not as combed hair)
st = np.stack([np.cos(phi) * k * 1.6, np.sin(phi) * k * 1.6, theta * 2.2], -1)        # (across the strand only by its direction from the crown: along it, slowly - long locks, not blobs)
strand = fbm(st, 3); fine = fbm(st * 2.7 + 5.0, 2); clump = fbm(HS * 70, 2)
shade0 = np.clip(lum0 / max(lum0[hair > 0.7].mean(), 1e-3), 0.6, 1.5) ** 0.45        # the cut's own light and dark, kept
CHEST = np.array([0.100, 0.072, 0.054], np.float32)                 # natural dark chestnut (owner: chestnut with a little grey - not black)
hc = CHEST * (0.62 + 0.70 * strand + 0.22 * (fine - 0.5) + 0.20 * (clump - 0.5))[..., None] * shade0[..., None]
# shorter on the sides and the nape: the scalp shows through a little
sides = sstep(0.045, 0.0, Hh) * sstep(0.02, -0.03, D) + sstep(-0.02, -0.06, Hh) * 0.5
sides = np.clip(sides, 0, 1)
hc = mix(hc, SKIN * 0.62, sides * 0.34 * (0.6 + 0.8 * (1 - strand)))
# the top swept back in long strands that catch the light; the sides cut short and faded: more scalp the lower it is
topw = sstep(0.050, 0.075, Hh)
hc *= (1 + 0.42 * topw * sstep(0.50, 0.85, strand))[..., None]        # (0.7: pale stripes on a dark top, a plastic wig)
fadeS = sstep(0.050, 0.0, Hh) * sstep(0.0, -0.035, D)
hc = mix(hc, SKIN * 0.50 + 0.04, fadeS * 0.55)        # (his sides are clipped nearly to the skin in the pictures)
fadeN = backw * sstep(hN + 0.034, hN + 0.002, Hh)                 # the nape: clipped shorter and shorter down to the neck, the skin showing through - a taper, not the edge of a cap
hc = mix(hc, SKIN * 0.62 + 0.03, fadeN * 0.62)
# the grey: ash, in strands, more at the temples
temple = sstep(0.07, 0.02, Hh) * sstep(-0.07, 0.0, D) * sstep(0.045, 0.062, np.abs(A - ma))
gn = fbm(st * np.array([1.9, 1.9, 0.5]) + 31.0, 2)             # (long along the strand: grey hairs, not specks)
temple0 = temple          # the temples themselves (owner, Dec 2026: "light grey strands at the temples" - they did not read in the game)
temple = np.maximum(temple, 1.0 * sides)                          # (grey all round the sides, not only at the temples)
grey = sstep(0.72 - 0.21 * temple, 0.80 - 0.21 * temple, gn)
temple0 = np.maximum(temple0, sstep(0.080, 0.035, Hh) * sstep(-0.085, -0.02, D) * sstep(0.048, 0.060, np.abs(A - ma)))          # (the side of his head over and in front of the ear: where the hair is)
grey = np.maximum(grey, sstep(0.52, 0.64, gn) * temple0)          # more of them at the temple, still in strands
hc = mix(hc, np.array([0.40, 0.385, 0.37], np.float32) * (0.75 + 0.5 * fine)[..., None], grey * (0.46 + 0.16 * np.clip(sides, 0, 1) + 0.30 * temple0))
# the hairline: thins out hair by hair
hairS = hair  # blur(hair, 16.0): no - a wide blur runs across the texture's pieces and left skin triangles in his hair                                          # (the old picture's hairline is a saw edge: taken wide, then broken up by the strands)
naped = 1 - 0.75 * backw * sstep(-0.030, -0.045, Hh)        # (at the nape the edge is a clean taper: no single hairs standing out of it)
edge = np.clip(hairS + (strand - 0.5) * 0.55 * naped * sstep(0.02, 0.5, hairS) * sstep(0.98, 0.5, hairS) + (fine - 0.5) * 0.35 * naped * sstep(0.02, 0.5, hairS) * sstep(0.98, 0.5, hairS), 0, 1)
hw = sstep(0.26, 0.80, edge) * (1 - eyes_w)
hw = np.maximum(hw * sstep(0.02, 0.30, hw + (fine - 0.5) * 0.5), sstep(0.75, 0.95, hw))        # (at its edge: single hairs with skin between, not a cut line)
col = mix(col, hc, hw)
# The hair's edge on his forehead and temple (owner, Dec 2026: "no sharp artificial hair edges"): outside the cut line
# the hair does not stop, it thins - a band 9 mm wide of fine short hairs with skin between, strongest at the line.
haloF = sstep(hlF - 0.011, hlF + 0.001, Hh)
haloS = sstep(dE + 0.013, dE + 0.001, D) * sstep(-0.046, -0.026, Hh)
halo = np.maximum(haloF, haloS) * frontw * (1 - hw) * (1 - eyes_w) * ok
halo = halo * halo * (0.25 + 0.75 * sstep(0.35, 0.75, strand))
col = mix(col, hc, 0.62 * np.clip(halo, 0, 1))

# ---- sculpt of the nose, mouth and chin (heights in metres) ----
nz = ok & (np.abs(A) < 0.012) & (Hh < -0.012) & (Hh > -0.050) & (D > 0.02)
tipH = float(Hh[nz][np.argmax(D[nz])]) if nz.any() else -0.030
face = (NF > 0.0) * (D > 0.0) * ok
for sgn in (1.0, -1.0):
    ax = sgn * A                                                    # outward from the line of his nose
    # the crease round the wing of the nostril: a groove on its outer and upper side
    rr = np.hypot(ax - 0.0105, Hh - (tipH - 0.0035)); wing = G(rr - 0.0068, 0.0010) * sstep(0.0105, 0.0135, ax) * sstep(tipH - 0.0090, tipH - 0.0055, Hh)
    sculpt -= 0.00042 * wing * face
    # from the wing down to outside the corner of the mouth: the faint fold of the cheek
    x0, y0, x1, y1 = 0.0175, tipH - 0.0050, 0.0265, mh - 0.0015
    tt = np.clip(((ax - x0) * (x1 - x0) + (Hh - y0) * (y1 - y0)) / ((x1 - x0) ** 2 + (y1 - y0) ** 2), 0, 1)
    dseg = np.hypot(ax - (x0 + (x1 - x0) * tt), Hh - (y0 + (y1 - y0) * tt))
    sculpt -= 0.00013 * G(dseg, 0.0022) * np.sin(np.pi * np.clip(tt, 0.02, 0.98)) * face
am = A - ma
lipTop = mh + 0.0060; noseBase = tipH - 0.0080
ph = sstep(lipTop - 0.001, lipTop + 0.002, Hh) * sstep(noseBase + 0.002, noseBase - 0.002, Hh) * face
sculpt += (-0.00032 * G(am, 0.0022) + 0.00016 * G(np.abs(am) - 0.0042, 0.0016)) * ph          # the groove under his nose and its two ridges
lxs = np.clip(am / 0.021, -1, 1)
upv = sstep(0.0, 1.0, (Hh - mh) / np.maximum(lup, 1e-4)); lov = sstep(0.0, 1.0, (mh - Hh) / np.maximum(llo, 1e-4))
sculpt += lipm * (0.00055 * np.sin(np.pi * np.clip(upv, 0, 1)) * (Hh > mh) + 0.00075 * np.sin(np.pi * np.clip(lov, 0, 1)) * (Hh <= mh)) * (1 - lxs ** 2) ** 0.5      # the body of each lip
sculpt += 0.00006 * (fbm(np.stack([am * 2600, Hh * 260, D * 0], -1), 2) - 0.5) * lipm        # the fine creases down the lips
sculpt -= 0.00045 * line                                                                    # the line between them, deeper
sculpt -= 0.00035 * G(np.abs(am) - 0.0225, 0.0016) * G(Hh - mh, 0.0020) * face              # the corners
sculpt -= 0.00038 * G(Hh - (mh - 0.0150), 0.0030) * sstep(0.017, 0.008, np.abs(am)) * face  # the hollow between his lower lip and his chin
# his hair in locks: broad clumps a millimetre proud, the strands on them
lock = fbm(st * np.array([0.42, 0.42, 0.8]) + 11.0, 2)
sculpt += hw * (0.0011 * (lock - 0.5) + 0.00030 * (strand - 0.5))

# ---- his neck under the jaw and down to the collar: one even skin (the neck stitched on under the scan's cut takes its
# colour from these texels - with stubble, scan seams and patches in them it showed as blocks and stripes)
neckw = np.maximum(sstep(-0.118, -0.140, Hh), sstep(-0.35, -0.65, NU) * sstep(-0.080, -0.100, Hh)) * (1 - hw) * ok
neckw = blur(neckw.astype(np.float32), 5)
col = mix(col, SKIN * (level * (0.97 - 0.07 * sstep(-0.10, -0.16, Hh)) * (1 + 0.02 * (fbm(HS * 160, 3) - 0.5)))[..., None], neckw)
dens = dens * (1 - neckw); dots = dots * (1 - neckw)

# ---- low on his neck, inside the collar: its shadow (the scan's collar band is sewn in here; plain skin, darker downward) ----
col *= (1 - 0.28 * sstep(-0.155, -0.195, Hh))[..., None]        # (lower and lighter, Dec 2026: with his chin lifted it began just under the jaw and blacked the neck the collar does not cover)

# ---- his face from the owner's picture (Dec 2026: the six pictures of the one man in his uniforms; the painted face read as a
# drawing beside them). The picture is taken square on from far off, so it is laid on straight from the front: across by the
# distance between his eyes, up and down piece by piece between his hairline, eyes, nose tip, mouth and chin - each feature of
# the picture lands on the same feature of the head. Only its detail is taken: the broad light and colour stay the painted
# ones (the picture's own side light and beard shadow go), so ears, neck and sides join without a line.
FACE = os.environ.get("HERO_FACE", "D:/Alkarama/hero_head/face_ref.jpg")
if os.path.exists(FACE) and os.environ.get("HERO_FACE_W", "1") != "0":
    ph = np.asarray(Image.open(FACE).convert("RGB")).astype(np.float32) / 255
    ph = (ph ** 2.2)                                                 # work in light, not in the picture's gamma
    EL, ER, MY, TY, HY, CY = (646.0, 251.0), (712.5, 249.5), 322.5, 284.0, 174.0, 356.0      # in the picture: his two pupils, mouth line, nose tip, hairline, chin point
    ipd = np.hypot(ER[0] - EL[0], ER[1] - EL[1]); sx = ipd / (2 * half); mx, my = (EL[0] + ER[0]) / 2, (EL[1] + ER[1]) / 2
    chz = ok & (np.abs(A - ma) < 0.008) & (Hh < mh - 0.018) & (Hh > mh - 0.050) & (NF > 0.2)
    chinH = float(Hh[chz][np.argmax(D[chz])]) if chz.any() else mh - 0.030
    kh = [chinH, mh, tipH, 0.0, 0.058]; ky = [CY, MY, TY, my, HY]
    sl0 = (ky[1] - ky[0]) / (kh[1] - kh[0]); sl1 = (ky[4] - ky[3]) / (kh[4] - kh[3])
    py = np.interp(Hh, kh, ky); py = np.where(Hh < kh[0], ky[0] + (Hh - kh[0]) * sl0, py); py = np.where(Hh > kh[4], ky[4] + (Hh - kh[4]) * sl1, py)
    px = mx - A * sx + (py - my) * ((682.0 - mx) / (MY - my))        # (his head is turned a hair in the picture: the middle line leans by it)
    sgp = 0.012 * 1000 * sx / 1000 * 1000 if False else 0.012 * sx      # 12 mm of his face, in the picture's pixels
    phl = np.stack([ndimage.gaussian_filter(ph[..., k], sgp) for k in range(3)], -1)       # the picture's broad light, taken in the picture itself (in the texture it broke at every edge of a piece of UV - patches beside his nose and under his chin)
    proj = np.stack([ndimage.map_coordinates(ph[..., k], [py, px], order=3, mode="nearest") for k in range(3)], -1).clip(0, 1)
    plf = np.stack([ndimage.map_coordinates(phl[..., k], [py, px], order=1, mode="nearest") for k in range(3)], -1).clip(1e-3, 1)
    fwt = sstep(0.42, 0.74, NF) * sstep(-0.030, -0.012, D) * sstep(chinH - 0.020, chinH - 0.004, Hh) * (1 - np.clip(hw * 1.5, 0, 1)) * sstep(hlF0 - 0.002, hlF0 - 0.014, Hh) * ok        # (from the front only: on the turn of his temple and the side of his nose the picture was drawn out into streaks)
    fwt = fwt * float(os.environ.get("HERO_FACE_W", "1"))
    ratio = np.clip(proj / plf, 0.15, 2.2)
    shave = sstep(tipH - 0.004, tipH - 0.014, Hh) * (1 - np.clip(lipm * 1.5, 0, 1))       # clean-shaven: under his nose the picture's grain of stubble is halved
    ratio = 1 + (ratio - 1) * (1 - 0.5 * shave)[..., None]
    featw = np.clip(blur(np.clip(eyes_w + bw + lipm, 0, 1), 3) * 1.5, 0, 1)
    rm = ratio.mean(-1, keepdims=True)
    soft = np.where(rm > 1, 1 + (rm - 1) * 0.45, rm ** 0.75)          # on plain skin the picture's shine is held to half and its shadows eased (they are that day's light, not his face: baked in they showed as brown rings round his eyes and a wet forehead)
    plainr = soft * (1 + (ratio / np.maximum(rm, 1e-3) - 1) * 0.5)    # (and half its colour swings: the orange of the eye sockets)
    ratio = mix(plainr, ratio, featw)
    cl = col.clip(0, 1) ** 2.2
    plain = fwt * (1 - np.clip(eyes_w + bw + lipm, 0, 1))
    skinc = (cl * plain[..., None]).sum((0, 1)) / max(plain.sum(), 1e-6)                    # his painted skin, one colour
    gain = skinc / np.maximum((plf * plain[..., None]).sum((0, 1)) / max(plain.sum(), 1e-6), 1e-6)
    keep = 0.12 * (1 - 0.8 * shave)                                   # how much of the picture's own broad shading stays (the hollows of his eyes, the side of his nose; not the shadow of a beard)
    lf = skinc * (1 - keep)[..., None] + plf * gain * keep[..., None]
    newl = ratio * lf
    hue = skinc * (newl.mean(-1) / skinc.mean())[..., None]            # (the grey-blue of a shaved beard in the picture: there his skin's own colour at the picture's brightness)
    newl = mix(newl, hue, 0.75 * shave)
    newc = np.clip(newl, 0, 1) ** (1 / 2.2)
    col = mix(col, newc, fwt)
    print(f"[hero head] face from the picture: {sx / 1000:.3f} px/mm across, chin {chinH * 1000:.0f} mm, mouth {mh * 1000:.0f} mm, nose tip {tipH * 1000:.0f} mm under his eyes; gain {np.round(gain, 2)}; {int((fwt > 0.5).sum())} texels")

# the bake: the sculpt's hollows a little darker, its ridges a little lighter (a cavity shade - what a baked occlusion of the
# high-detail head gives the game mesh), within the pieces only
pxm = float(np.median(np.linalg.norm(np.diff(P, axis=1), axis=-1)[ok[:, 1:] & ok[:, :-1]]))
cav = sculpt - blur(sculpt, 0.0022 / pxm)
cavity = np.clip(1 + cav / 0.0005 * 0.16, 0.74, 1.07) * (1 - eyes_w) + eyes_w
col *= cavity[..., None]
print(f"[hero head] sculpt: {sculpt[ok].min() * 1000:.2f} to {sculpt[ok].max() * 1000:.2f} mm; cavity shade {cavity[ok].min():.2f} to {cavity[ok].max():.2f}; tip of his nose {-tipH * 1000:.0f} mm under his eyes")
col = np.clip(col, 0, 1); col[~ok] = 0
# texels outside the pieces take their neighbours' colour (no dark line where the GPU filters across an edge)
fi = ndimage.distance_transform_edt(~ok, return_distances=False, return_indices=True); out = col[fi[0], fi[1]]      # (all of them: the small mip levels reach far past an edge)
# how smooth each texel is, in the texture's alpha (the material reads it): skin a soft sheen, never plastic; lips and
# the eyes wet; hair, brows and stubble dull
pore = fbm(HS * 1400, 2)
sm = 0.30 + 0.04 * (pore - 0.5) + 0.05 * sstep(0.02, 0.05, D) * sstep(-0.05, 0.02, Hh)        # (a little more on the nose, cheekbones and forehead)
sm = sm * (1 - 0.35 * dens) + 0.16 * lipm
sm = sm * (1 - bw * 0.5); sm = sm * (1 - hw) + (0.20 + 0.16 * (fine - 0.5) + 0.10 * (strand - 0.5)) * hw
sm = sm * (1 - eyes_w) + 0.82 * eyes_w
smo = np.clip(sm, 0.04, 0.95); smo = smo[fi[0], fi[1]]
Image.fromarray((np.dstack([out, smo])[::-1] * 255).astype(np.uint8), "RGBA").save(OUT)
# and its relief, as a normal map: the strands of his hair, each hair of his brows and stubble, pores (metres of height,
# differenced along the texture - the pieces of UV are all one size, and each keeps its own shape)
hgt = 0.00035 * hw * (strand + 0.6 * fine) + 0.00020 * bden + 0.00012 * dots + 0.000007 * (pore - 0.5) * (1 - hw) * (1 - eyes_w)        # (pores are finer than a texel: at 0.02 mm they tilted the skin 3 deg, and where the light grazes it that read as sandpaper) - 0.0004 * line + sculpt
# THE FINE SCULPT, BAKED (owner, Dec 2026: "high-density sculpt and bake"). The mesh carries the sculpt down to its own
# points (under a millimetre); what is finer than that - the crisp edge of a lid, of the nostril's wing, of the lips and
# the groove over them - goes into the relief here, with the lines a face of his age has and the scan had rubbed away:
# three short ones from the outer corner of each eye, two faint ones across the forehead. Heights in metres, tenths of
# a millimetre at most: nothing of his features moves.
micro = np.zeros((N, N), np.float32)
for ec in (e1, e2):
    q = P - ec; a_ = q @ L; h_ = q @ U; s_ = 1.0 if (ec - E0) @ L > 0 else -1.0
    ao_ = a_ * s_ - 0.0165; hh_ = h_ - 0.0012; r_ = np.hypot(ao_, hh_); an_ = np.arctan2(hh_, ao_)
    for dg, dp in ((-0.50, 0.8), (0.0, 1.0), (0.46, 0.75)):
        micro -= 0.000045 * dp * G(np.sin(an_ - dg) * r_, 0.00040) * (np.cos(an_ - dg) > 0) * sstep(0.0015, 0.0035, r_) * sstep(0.0125, 0.0070, r_) * (np.abs(q @ F) < 0.03) * ok
frontf = sstep(0.0, 0.03, D) * sstep(0.052, 0.034, np.abs(A - ma))
for h0, dp in ((0.031, 1.0), (0.041, 0.7)):
    micro -= 0.000035 * dp * G(Hh - (h0 + 0.0014 * np.sin(A * 75.0 + h0 * 900)), 0.00045) * frontf * (0.55 + 0.45 * fbm(np.stack([A * 180, Hh * 40, D * 0], -1), 2)) * ok
crisp = sculpt - blur(sculpt, 0.0012 / pxm)
hgt = hgt + (0.6 * crisp + micro) * (1 - hw) * (1 - eyes_w)
print(f"[hero head] fine sculpt baked into the relief: crisp edges {crisp[ok].min() * 1000:.3f} to {crisp[ok].max() * 1000:.3f} mm, lines to {micro.min() * 1000:.3f} mm")
# where the skin's pores are drawn (the material's detail map: hero_skin_detail.py): skin only - not hair, brows, eyes; less on the lips
dm = np.clip((1 - hw) * (1 - eyes_w) * (1 - 0.7 * lipm) * (1 - np.clip(bw, 0, 1)), 0, 1) * ok
dm = dm[fi[0], fi[1]] * ndimage.binary_dilation(ok, iterations=6)
Image.fromarray((np.dstack([dm, dm, dm, dm])[::-1] * 255).astype(np.uint8), "RGBA").resize((1024, 1024), Image.LANCZOS).save(OUT.replace("_Albedo", "_DetailMask"))
hgt = hgt[fi[0], fi[1]]
# and the sculpt itself, for the mesh: HeroHead.Sculpt (Unity) splits each triangle of his head in sixteen and moves the
# new points along their normals by this (metres, row 0 = v 0). GEO is how much deeper than the painted relief the real
# forms are - a lid, a lip and a nostril are millimetres, not tenths.
GEO = float(os.environ.get("HERO_GEO", "2.0"))
geo = blur(sculpt, 0.0006 / pxm) * GEO
# the forms of the bone and the flesh under his skin, which a painted relief cannot give and the scan had rubbed away
# (it read as a face of dough): the ridge of the brow, the hollow over the lid and beside the nose, the hollow under
# the eye, the cheekbone and the hollow of the cheek under it, the temple, the ball of the chin
aa = np.abs(A); fw = sstep(-0.03, 0.0, D) * sstep(-0.1, 0.2, NF)
forms = (0.0016 * G(Hh - 0.014, 0.006) * G(aa - 0.028, 0.026)
         - 0.0022 * G(Hh - 0.0075, 0.0035) * G(aa - 0.031, 0.016)
         - 0.0018 * G(Hh - 0.002, 0.007) * G(aa - 0.014, 0.005)
         - 0.0012 * G(Hh + 0.012, 0.005) * G(aa - 0.028, 0.014)
         + 0.0018 * G(Hh + 0.022, 0.010) * G(aa - 0.048, 0.014)
         - 0.0016 * G(Hh + 0.052, 0.014) * G(aa - 0.044, 0.012)
         - 0.0010 * G(Hh - 0.018, 0.014) * G(aa - 0.060, 0.010)
         + 0.0012 * G(Hh + 0.090, 0.010) * G(A, 0.014)) * fw
# second pass (owner: "deeper" - jaw, neck, cheek): the flesh under the jaw drawn up so the jaw has an edge, the
# muscle at its angle, the larynx, and the two muscles down the sides of the neck from behind the ear to the collar
under = blur(sstep(-0.25, -0.60, NU) * sstep(-0.150, -0.125, Hh) * sstep(-0.078, -0.092, Hh) * sstep(-0.075, -0.045, D), 0.003 / pxm)      # (under the jaw only: at first this took his nostrils too)
def seg(sign):
    ax, ay, bx, by = sign * 0.060, -0.060, sign * 0.018, -0.160
    t = np.clip(((A - ax) * (bx - ax) + (Hh - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
    return G(np.hypot(A - ax - t * (bx - ax), Hh - ay - t * (by - ay)), 0.008) * np.sin(np.pi * np.clip(t, 0.03, 0.97))
forms2 = (-0.0022 * under
          + 0.0013 * G(Hh + 0.075, 0.014) * G(aa - 0.056, 0.010) * sstep(-0.06, -0.02, D)
          + 0.0018 * G(Hh + 0.128, 0.012) * G(A, 0.011) * sstep(0.4, 0.7, NF)
          )
# the back of his neck: the two muscles either side of the spine and the groove between them
backn = sstep(-0.095, -0.125, D) * sstep(-0.085, -0.105, Hh)
forms2 = forms2 + (0.0013 * G(aa - 0.024, 0.012) - 0.0009 * G(A, 0.007)) * backn
# his face against his photos, third pass: the brow heavier over deeper-set eyes, a slight rise on the bridge of his
# nose, a fuller lower lip
forms3 = (0.0007 * G(Hh - 0.014, 0.006) * G(aa - 0.028, 0.026) - 0.0008 * G(Hh - 0.0075, 0.0035) * G(aa - 0.031, 0.016)
          + 0.0008 * G(Hh + 0.010, 0.007) * G(A, 0.0055) + 0.0008 * G(Hh - (mh - 0.0065), 0.0035) * G(A, 0.012)) * fw
forms2 = forms2 + forms3
geo = geo + (forms * 1.5 + forms2) * float(os.environ.get("HERO_FORMS", "1.0"))
# his hair lies closer to his head (owner's pictures: a short cut, 1-2 cm on top; the scan's hair stood up as a tall block
# with a quiff over his forehead): the top taken in, from nothing at the hairline, most at the front
geo = geo - float(os.environ.get("HERO_HAIRDROP", "0.012")) * sstep(hlF0 + 0.002, hlF0 + 0.030, Hh) * (0.65 + 0.35 * sstep(-0.09, 0.0, D)) * ok
# The lump on the back of his neck (owner, Dec 2026; measured: between 95 and 130 mm under his eyes the scan stands 6-8
# mm further back than the line from his skull to the collar - the scan's own collar, under which the neck was sewn
# on). Round the back half of the neck the surface is brought in to the straight run between the ring above the lump
# and the ring under it, each direction by its own measure.
Ac = float(A[ok & (np.abs(Hh + 0.135) < 0.004)].mean()); Dc = float(D[ok & (np.abs(Hh + 0.135) < 0.004)].mean())
th = np.arctan2(A - Ac, -(D - Dc)); rr = np.hypot(A - Ac, D - Dc)            # 0 = straight back
bins = np.linspace(-np.pi, np.pi, 73); bi = np.clip(np.digitize(th, bins) - 1, 0, 71)
def ring(h0):
    sel = ok & (np.abs(Hh - h0) < 0.003); out = np.full(72, np.nan)
    for b in range(72):
        z = sel & (bi == b)
        if z.sum() > 30: out[b] = np.median(rr[z])
    idx = np.arange(72); good = ~np.isnan(out); out = np.interp(idx, idx[good], out[good], period=72)
    return ndimage.uniform_filter1d(out, 5, mode="wrap")
HT, HB = -0.088, -0.160; rT, rB = ring(HT), ring(HB)
cen = (bins[:-1] + bins[1:]) / 2                                   # (between the directions' middles, not in steps: the steps drew as pleats down his neck)
tt = np.clip((HT - Hh) / (HT - HB), 0, 1); want = np.interp(th, cen, rT, period=2 * np.pi) * (1 - tt) + np.interp(th, cen, rB, period=2 * np.pi) * tt
lump = np.clip(rr - want, 0, 0.012) * sstep(0.0, 0.10, tt) * sstep(1.2, 0.9, np.abs(th)) * ok * (Hh < HT) * (Hh > HB)       # (no easing out at the bottom: the collar's lower rim is the last of it, and under it the sewn neck is already on the line)
lump = blur(lump, 0.004 / pxm)
# (not along the normal like the rest: the lump was the scan's collar, and its under-side faces the ground - moved along
# its normal it went down and stood out as a ledge with a spur. Every point of it moves straight in towards the neck's axis.)
rad = (A - Ac)[..., None] * L + (D - Dc)[..., None] * F; rad /= np.maximum(np.linalg.norm(rad, axis=-1, keepdims=True), 1e-6)
vec = -(lump[..., None] * rad).astype(np.float32)
# Round the neck (the angle th from straight back, and the height): the muscle from behind each ear forward and down
# to the collar, and over it one fine vein, wavering - it runs across the muscle, not along it. In these coordinates
# they keep their width all the way round; laid out by a and h alone they smeared where the neck turns away.
def along(th0, h0, th1, h1, width, wob=0.0):
    out = np.zeros_like(geo)
    for sg in (1.0, -1.0):
        x = sg * th * 0.058; x0, x1 = th0 * 0.058, th1 * 0.058                       # metres round a neck of 58 mm
        t = np.clip(((x - x0) * (x1 - x0) + (Hh - h0) * (h1 - h0)) / ((x1 - x0) ** 2 + (h1 - h0) ** 2), 0, 1)
        w = wob * (np.sin(t * 9.0 + sg) + 0.45 * np.sin(t * 23.0))
        out += G(np.hypot(x - w - x0 - t * (x1 - x0), Hh - h0 - t * (h1 - h0)), width) * np.sin(np.pi * np.clip(t, 0.02, 0.98)) ** 0.6
    return out * ok * (Hh < -0.055)
neckf = 0.0017 * along(1.15, -0.062, 2.75, -0.165, 0.0085) + 0.00055 * along(1.45, -0.090, 2.05, -0.160, 0.0015, 0.0020)
geo = geo + neckf
geo = np.where(ok, geo, 0)[fi[0], fi[1]].astype(np.float32)
print(f"[hero head] the lump on the back of his neck: taken in by up to {lump.max() * 1000:.1f} mm (neck axis a {Ac * 1000:+.0f} d {Dc * 1000:+.0f} mm)")
relax = (sstep(-0.090, -0.115, D) * sstep(-0.095, -0.110, Hh) * ok)[fi[0], fi[1]]      # where the mesh is then eased smooth: the scan's closed hole under its collar (a fan of long thin triangles: pleats, a ledge and a spur)
np.dstack([geo, np.where(ok[..., None], vec, 0)[fi[0], fi[1]], relax]).astype(np.float32).tofile(os.path.join(os.path.dirname(MAP), "sculpt.bin"))      # height along the normal, then a move in x y z
print(f"[hero head] sculpt for the mesh: {geo.min() * 1000:.2f} to {geo.max() * 1000:.2f} mm (x{GEO})")
px = float(np.median(np.linalg.norm(np.diff(P, axis=1), axis=-1)[ok[:, 1:] & ok[:, :-1]]))          # metres per texel
gx = ndimage.sobel(hgt, axis=1) / 8 / px; gy = ndimage.sobel(hgt, axis=0) / 8 / px
inner = ndimage.binary_erosion(ok, iterations=2)
gx = np.where(inner, gx, 0); gy = np.where(inner, gy, 0)
nm = np.dstack([-gx, -gy, np.ones_like(gx)]); nm /= np.linalg.norm(nm, axis=-1, keepdims=True)
Image.fromarray(((nm[::-1] * 0.5 + 0.5) * 255).astype(np.uint8)).save(OUT.replace("_Albedo", "_Normal"))
print(f"[hero head] smoothness: skin {smo[ok & (hw < 0.1) & (eyes_w < 0.1)].mean():.2f}, hair {smo[ok & (hw > 0.9)].mean():.2f}; relief {px * 1000:.2f} mm a texel, steepest {np.degrees(np.arctan(np.quantile(np.hypot(gx, gy)[inner], 0.99))):.0f} deg")
print(f"[hero head] {OUT}: hair {hw[ok].mean() * 100:.0f} % of the head, grey {(grey * hw)[ok].sum() / max(hw[ok].sum(), 1) * 100:.0f} % of the hair, stubble {dens[ok].mean() * 100:.0f} %, brows {int(bw.sum())} texels")

if PREV:
    os.makedirs(PREV, exist_ok=True)
    def splat(img, mask, X, Y, rx, ry, name, S=900):
        ys, xs = np.nonzero(mask); px = ((X[ys, xs] - rx[0]) / (rx[1] - rx[0]) * S).astype(int); py = ((ry[1] - Y[ys, xs]) / (ry[1] - ry[0]) * S).astype(int)
        gd = (px >= 0) & (px < S) & (py >= 0) & (py < S); acc = np.zeros((S, S, 3), np.float32); cnt = np.zeros((S, S), np.float32)
        np.add.at(acc, (py[gd], px[gd]), img[ys[gd], xs[gd]]); np.add.at(cnt, (py[gd], px[gd]), 1)
        o = acc / np.maximum(cnt, 1)[..., None]; hole = cnt == 0
        f = ndimage.distance_transform_edt(hole, return_distances=False, return_indices=True); o2 = o[f[0], f[1]]
        o = np.where((hole & (ndimage.distance_transform_edt(hole) < 2.5))[..., None], o2, o)
        Image.fromarray((o * 255).astype(np.uint8)).save(f"{PREV}/{name}")
    for nm, img in (("new", col), ("old", base)):
        splat(img, ok & (NF > 0.12), -A, Hh, (-0.10, 0.10), (-0.13, 0.11), f"face_{nm}.png")
        splat(img, ok & (NL > 0.12), D, Hh, (-0.20, 0.07), (-0.16, 0.11), f"side_{nm}.png")
        splat(img, ok & (NU > 0.12), -A, D, (-0.11, 0.11), (-0.19, 0.07), f"top_{nm}.png")
