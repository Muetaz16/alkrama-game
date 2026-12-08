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
N = int(round((os.path.getsize(MAP) / 32) ** 0.5)); K = N / 2048.0        # (the texture's side: 2048, or 4096 for twice the detail)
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
if os.environ.get("HERO_DUMP"): np.savez(os.environ["HERO_DUMP"], A=A, Hh=Hh, D=D, NL=NL, NF=NF, NU=NU, ok=ok, base=base); sys.exit(0)        # (the head's own frame, for measuring it outside this file)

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
hlF = 0.060 + 0.005 * sstep(0.020, 0.048, np.abs(A)) + 0.0008 * np.sin(A * 260)        # (his photographs, 7 Dec 2026: level over his forehead and drawn back at its corners, then straight down at the temple - not an arch coming down into the temple)
#        # (an arch, as in the owner's six pictures: highest in the middle, rounding down into the temple - level and square it read as a cap)
hlF0 = hlF        # (painted at 64: the strands at its edge and the lift of the hair bring it down to the 57 of his photos)
dE = np.interp(Hh, [-0.040, -0.013, 0.025, 0.050], [-0.066, -0.063, -0.054, -0.036])        # (his own photograph, Dec 2026: the corners of his forehead are bare to the side of his head - further forward the hair lay on his forehead as a fringe)
#        # how far forward it comes at each height
RC = 0.014; bare_sd = RC - np.hypot(np.maximum(RC - (hlF - Hh), 0), np.maximum(RC - (D - dE), 0))        # (the bare corner of his forehead, rounded: a square notch read as a cut-out)
ew = 0.002 + 0.004 * sstep(0.052, 0.022, Hh)        # (wider down the temple: there the cut is a fade, and a sharp front edge to it read as a step)
design = sstep(ew, -ew, bare_sd) * np.maximum(sstep(-0.030, -0.010, Hh), sstep(hlF + 0.000, hlF + 0.004, Hh))        # (a clean line: owner, 7 Dec 2026, "clean his forehead and temples of any darkness, hair or down")
#        # (owner, Dec 2026: "no sharp artificial hair edges" - the hair comes in over 14 mm, thinning hair by hair, not over 6)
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
def gf(x, s): return ndimage.gaussian_filter(x, s * K)       # (widths are written in texels of the 2048 texture)
def blur(x, s): return gf(x * okf, s) / np.maximum(gf(okf, s), 1e-3) * okf      # within the pieces only: nothing leaks in from the empty texture round them
hair = np.maximum(hair, sstep(-0.058, -0.068, D) * sstep(-0.006, 0.004, Hh) * ok).astype(np.float32)        # (the side of his head over the ear: hair by its place - the scan's own pale patches there left holes with straight edges in the fade)
hair = blur(hair, 6.0)
# His ears (owner, 7 Dec 2026: "draw the ear as it is in the photograph, its edges smooth"). Each is an oval seen from
# the side - measured on the mesh: 31 by 58 mm on one side, 38 by 56 on the other - with (u forward, v up) from its
# middle. No hair is painted on them.
def ear_uv(sign, dc, hc_, ru, rv):
    u = (D - dc) / ru; v = (Hh - hc_) / rv
    return u, v, sstep(1.10, 0.96, np.hypot(u, v)) * (A * sign > 0.056) * ok
EARS = [ear_uv(1, -0.0955, -0.0275, 0.0165, 0.0305), ear_uv(-1, -0.0900, -0.0240, 0.0195, 0.0290)]
earm = np.clip(EARS[0][2] + EARS[1][2], 0, 1).astype(np.float32)
hair = hair * (1 - earm)

# ---- skin ----
skinm = ok & (hair < 0.5) & ~green
mean_skin = base[skinm & (NF > 0.3) & (Hh > -0.03) & (Hh < 0.05)].mean(0)
# the room's light, painted into the scan: the skin's own brightness over a few centimetres, evened out by two thirds
# (the old picture has a pale dotted halo a centimetre wide all round his hair - left by the first repainting of it: that is not his skin either)
nearhair = sstep(0.01, 0.10, blur((hair > 0.4).astype(np.float32), 20))
nearhair = np.maximum(nearhair, sstep(0.15, 0.5, blur(old_hair, 5.0)) * (hair < 0.5))        # (and where the old picture had hair that is skin now: his forehead under the raised hairline)
w = (skinm & (nearhair < 0.02)).astype(np.float32); lo = gf(lum0 * w, 28) / np.maximum(gf(w, 28), 1e-3)
lo = np.where(skinm & (gf(w, 28) > 0.05), lo, mean_skin.mean())
dm = float(np.median((lum0 / np.maximum(lo, 1e-3))[w > 0]))             # how the skin's texels sit against their own surroundings, typically
lum_s = lum0 + (lo * dm - lum0) * nearhair         # (skin at the hairline: never darker than the skin beside it - the old picture's hair shadow is not skin)
flat = (lo / mean_skin.mean()) ** -(0.66 + 0.30 * np.clip(np.exp(-((np.abs(A) - half) / 0.020) ** 2 - ((Hh - 0.006) / 0.016) ** 2) * (D > 0), 0, 1))
SKIN = np.array([0.700, 0.503, 0.398], np.float32)      # (8 Dec 2026, a shade deeper (x0.92): beside his picture the in-game face still read pale and pink) (owner, 8 Dec 2026, his full picture in the desert shirt: olive-brown, G/R 0.70-0.72 and B/R 0.55-0.59 on his cheek and forearm - was 0.760 0.578 0.486 from the lit forehead, and before that 0.841 0.698 0.627)
#        # (owner, Dec 2026, "match the skin": beside his front photograph in the game his skin read pink - green 4 % low against red, the photo's g/r 0.80 and b/r 0.74, the game's 0.76 and 0.72; green up 5 %, blue 2.5 %, all 2 % darker)
# (owner, 7 Dec 2026, later: his new front photograph, forehead 205 162 149 - warmer and fuller in colour than the 0.870 0.722 0.648 taken from the first two (246 210 191); its hue at about the old brightness, a little darker; the 0.635 0.503 0.435 olive tan before those was too dark)
#                 # his skin in the photos: light olive, warm, not red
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
skin *= (1 + 0.4 * mott[..., None] * np.array([0.050, -0.030, -0.035], np.float32))        # (one even skin)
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
LIP = np.array([0.640, 0.395, 0.360], np.float32)        # (owner, 8 Dec 2026, his full desert picture: the lips a deeper rose-brown, G/R 0.62-0.65 B/R 0.52-0.60 - at 0.735 0.455 0.450 they read pale beside the olive skin)        # (lighter with his skin)
#        # (rosier: beside clean-shaven skin the old colour did not read as lips at all)
col = mix(col, LIP * (lum0 / np.maximum(lo, 1e-3)).clip(0.7, 1.2)[..., None], lipm * 0.92)
line = np.exp(-((Hh - mh) / 0.0010) ** 2) * sstep(0.023, 0.017, np.abs(A - ma)) * mouthzone          # the line between the lips
col *= (1 - 0.58 * line)[..., None]

# ---- stubble: light, even, thinning at its edges ----
side = sstep(-0.015, -0.075, D)                                     # 0 at the front of the cheek, 1 at the ear
top = -0.046 + 0.050 * side                                         # how high it grows: under the nose at the front, to the sideburn at the ear
beard = sstep(top + 0.012, top - 0.008, Hh) * sstep(-0.128, -0.098, Hh)
beard *= 1 - sstep(-0.085, -0.115, D) * sstep(-0.02, -0.05, Hh)     # not behind the ear, not on the back of the neck
beard *= sstep(-0.090, -0.072, D)
# (his own photograph, Dec 2026: it ends in front of his ear and at the corner of his jaw, and thins out under the jaw - further back it lay on his ear and down the side of his neck in a block)
cheek = sstep(0.022, 0.040, np.abs(A - ma)) * sstep(-0.075, -0.045, Hh) * (1 - side)     # thinner on the cheek than on the chin and lip
beard *= 1 - 0.28 * cheek
beard *= (1 - lipm) * (1 - np.clip(line, 0, 1)) * ok * (hair < 0.5)
STUBBLE = float(os.environ.get("HERO_STUBBLE", "0"))        # (owner, 7 Dec 2026, after seeing the stubble of his photographs on him: "remove the beard completely - the soldier is clean shaven")
#        # (owner, 8 Dec 2026: back to clean-shaven, as his spec has it - the light shadow below is kept for HERO_STUBBLE=0.55)
#        # (owner, later in Dec 2026: "add a light shadow of a beard on the chin" - 0.55 (0.30 could not be seen in the game): a shadow, not a beard; full on the chin, under half that over his lip, jaw and cheek so it reads as a day's growth, not a goatee)
#        # (owner, Dec 2026: "match his real face" - in both his photographs a short even stubble; 0 = clean shaven as before)
chinw = sstep(mh - 0.008, mh - 0.022, Hh) * sstep(0.034, 0.018, np.abs(A - ma)) * (1 - side)
beard = beard * STUBBLE * (0.42 + 0.58 * blur(chinw.astype(np.float32), 6))
#      # CLEAN SHAVEN (owner, Dec 2026): no beard, no stubble, no shadow of one - on the colour, the smoothness or the relief
shaveZone = sstep(top + 0.014, top - 0.006, Hh) * sstep(-0.175, -0.130, Hh) * sstep(-0.13, -0.10, D) * ok
grain = fbm(HS * 2600, 2); patch = fbm(HS * 90, 3)
dens = np.clip(beard * (0.86 + 0.08 * (patch - 0.5)), 0, 1)        # (in his photos: a full dark stubble over lip, chin, jaw and cheek)        # (even: its clouds read as dirt on his cheeks)
STUB = np.array([0.235, 0.205, 0.185], np.float32)        # (cool: a brown one read as dirt)
col = mix(col, STUB * 0.78, dens * 0.80)                                   # the shadow of it under the skin
dots = sstep(0.58, 0.76, grain) * dens                              # the hairs themselves
col = mix(col, STUB * 0.5, dots * 0.50)
greyb = sstep(0.80, 0.86, fbm(HS * 2600 + 91.0, 2)) * dens * sstep(-0.07, -0.10, Hh)       # a few grey ones on the chin
col = mix(col, np.array([0.50, 0.48, 0.46], np.float32), greyb * 0.45)

# clean shaven: where a beard grows, the old picture still has the grey grain of one under the skin (it read as a five
# o'clock shadow on his jaw and cheeks). There the skin is his own even colour, with only its fine grain left.
shave = blur((shaveZone * (1 - lipm) * (hair < 0.5)).astype(np.float32), 4) * (1 - np.clip(line, 0, 1))
col = mix(col, SKIN * (level * (1 + 0.025 * (fbm(HS * 160, 3) - 0.5)))[..., None], shave * 0.88 * (1 - STUBBLE))

# ---- brows ----
def brow(sign):
    a = (A - ma) * sign                                             # outward from the middle of the face
    t = (a - 0.008) / 0.047                                         # 0 at the nose end, 1 at the temple end
    centre = 0.0128 + 0.0018 * np.sin(np.clip(t, 0, 1) * np.pi * 0.62) - 0.0040 * np.clip(t - 0.62, 0, 1) / 0.38
    thick = 0.0072 * (1 - 0.55 * np.clip(t, 0, 1) ** 1.5)        # (his photos: 7 mm deep by the nose, a fine point at the temple - 0.0078 read as two caterpillars)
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
eyes_w = np.zeros((N, N), np.float32); eyepaint = np.zeros((N, N, 3), np.float32); lidmul = np.ones((N, N), np.float32)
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
    nb_ = sstep(-0.0190, -0.0150, ao)        # (the socket's shade and hollows fade out towards his nose: cut off at a line they left a seam down the side of the bridge - owner, 7 Dec 2026: "the scar on his nose")
    #        # (by place alone - by the way each triangle faces, one triangle of the bridge was left out by itself and showed as a dark four-sided patch)        # (not the wall of his nose beside the inner corner: it stands in the same box, and the lid's line and lashes drawn on it were a brown smear beside his nose)
    # the opening: an almond, its outer corner a little higher
    wdt = 0.0138; x = ao / wdt
    upper = 0.0049 * (1 - np.clip(x, -1, 1) ** 2) ** 0.75 + 0.0003 * x; lower = -0.0036 * (1 - np.clip(x, -1, 1) ** 2) ** 0.9 + 0.0003 * x
    inside = near & (np.abs(x) < 1) & (h < np.nan_to_num(upper)) & (h > np.nan_to_num(lower))
    opn = gf(inside.astype(np.float32), 1.2)
    rr = np.hypot(a, h - 0.0004)
    eye = SCL * (1 - 0.22 * np.abs(x) ** 2)[..., None] * (1 - 0.30 * sstep(0.0015, 0.0048, h - 0.0002))[..., None]   # whites: greyer to the corners, shaded under the lid
    eye = mix(eye, np.array([0.62, 0.42, 0.38], np.float32), sstep(0.78, 1.0, -x) * 0.5)             # the inner corner
    ir = sstep(0.0060, 0.0052, rr)
    iris = IRIS * (0.75 + 0.9 * sstep(0.0, 0.0058, rr) * (1 - sstep(0.0046, 0.0060, rr)))[..., None]   # lighter round the pupil's ring, a dark rim
    iris *= (0.9 + 0.60 * (fbm(np.stack([np.arctan2(h, a) * 9, rr * 500, a * 0], -1), 2) - 0.5))[..., None]
    eye = mix(eye, iris, ir)
    eye = mix(eye, np.array([0.02, 0.016, 0.014], np.float32), sstep(0.0026, 0.0021, rr))            # pupil
    cl = np.hypot(a - 0.0016, h - 0.0017); eye = mix(eye, np.array([0.93, 0.93, 0.91], np.float32), sstep(0.0008, 0.0004, cl) * 0.85)   # the light in it
    col = mix(col, eye, opn); eyepaint = np.where((opn > 0.01)[..., None], eye, eyepaint)
    # the lid's line and lashes above, a fine line below, the fold of the lid
    ux = np.clip(x, -1, 1); up = 0.0049 * (1 - ux ** 2) ** 0.75 + 0.0003 * ux; lw = -0.0036 * (1 - ux ** 2) ** 0.9 + 0.0003 * ux
    inx = near & (np.abs(x) < 1.08)
    lash = np.exp(-((h - up - 0.0003) / 0.0008) ** 2) * inx; col *= (1 - 0.72 * lash)[..., None]
    sock = np.exp(-(a / 0.019) ** 2 - ((h - 0.004) / 0.009) ** 2) * near * nb_; col *= (1 - 0.32 * sock * (1 - opn))[..., None]       # the socket's own soft shade (0.20 -> 0.32, 8 Dec 2026: in his full desert picture the lid is 60 % of his cheek's brightness - deep-set eyes)
    under_e = np.exp(-(a / 0.017) ** 2 - ((h + 0.0085) / 0.0055) ** 2) * near * nb_ * (1 - opn); col *= (1 - 0.16 * under_e[..., None] * np.array([1.0, 1.04, 1.02], np.float32))       # and the skin under each eye a little darker and cooler (40 % of his cheek there in the picture, light and pigment together)
    lowl = np.exp(-((h - lw + 0.0002) / 0.0006) ** 2) * inx; col *= (1 - 0.30 * lowl)[..., None]
    fold = np.exp(-((h - up - 0.0036) / 0.0010) ** 2) * inx * sstep(1.05, 0.6, np.abs(x)); col *= (1 - 0.22 * fold)[..., None]
    eyes_w = np.maximum(eyes_w, opn)
    # (the lashes one by one, for the drawing over the photograph below: fine strokes fanning out from the lid's edge, longer and thicker on the upper)
    lsk = fbm(np.stack([(ao + 0.35 * (h - up) * x) * 5200, h * 260, a * 0], -1), 2)
    lsh = sstep(0.44, 0.60, lsk) * G(h - up - 0.0009, 0.0013) * (h > up - 0.0004) * inx * sstep(-1.0, -0.55, x) + 0.55 * sstep(0.50, 0.64, lsk) * G(h - lw + 0.0006, 0.0007) * (h < lw + 0.0003) * inx * sstep(-0.9, -0.2, x)
    lidmul *= (1 - 0.60 * lash) * (1 - 0.55 * np.clip(lsh, 0, 1)) * (1 - 0.26 * lowl) * (1 - 0.20 * fold)
    # sculpt of the eye: the ball set back behind the lids (their thickness), a rim on each lid, the fold over the
    # upper lid, the soft hollow under the lower one towards the nose, the corner by the nose
    inxs = gf(inx.astype(np.float32), 2.0)
    sculpt += (-0.0007 * opn + 0.00030 * G(h - up, 0.0007) * inxs + 0.00022 * G(h - lw, 0.0007) * inxs
               - 0.00050 * G(h - up - 0.0036, 0.0009) * inxs * sstep(1.05, 0.6, np.abs(x))
               + 0.00020 * G(h - up - 0.0058, 0.0016) * inxs * sstep(1.05, 0.5, np.abs(x))
               - 0.00028 * G(h - lw + 0.0050, 0.0020) * near * nb_ * sstep(0.6, -0.9, x) * sstep(-1.15, -0.8, x)
               - 0.00030 * G(x + 1.06, 0.07) * G(h, 0.0016) * near * nb_)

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
CHEST = np.array([0.120, 0.103, 0.098], np.float32)        # (his photographs: near black, neutral - not chestnut)
#                 # natural dark chestnut (owner: chestnut with a little grey - not black)
hc = CHEST * (0.62 + 0.70 * strand + 0.22 * (fine - 0.5) + 0.20 * (clump - 0.5))[..., None] * shade0[..., None]
# shorter on the sides and the nape: the scalp shows through a little
sides = sstep(0.045, 0.0, Hh) * sstep(0.02, -0.03, D) + sstep(-0.02, -0.06, Hh) * 0.5
sides = np.clip(sides, 0, 1)

# the top swept back in long strands that catch the light; the sides cut short and faded: more scalp the lower it is
topw = sstep(0.050, 0.075, Hh)
hc *= (1 + float(os.environ.get("HERO_TOPSHINE", "0.22")) * topw * sstep(0.50, 0.85, strand))[..., None]        # (0.7: pale stripes on a dark top, a plastic wig; 0.42 until 8 Dec 2026 - long swept strands catching the light, where his desert picture has a short even top)
fadeS = sstep(0.050, 0.0, Hh) * sstep(0.0, -0.035, D)
        # (his sides are clipped nearly to the skin in the pictures)
fadeN = backw * sstep(hN + 0.034, hN + 0.002, Hh)                 # the nape: clipped shorter and shorter down to the neck, the skin showing through - a taper, not the edge of a cap

# the grey: ash, in strands, more at the temples
temple = sstep(0.07, 0.02, Hh) * sstep(-0.07, 0.0, D) * sstep(0.045, 0.062, np.abs(A - ma))
gn = fbm(st * np.array([1.9, 1.9, 0.5]) + 31.0, 2)             # (long along the strand: grey hairs, not specks)
temple0 = temple          # the temples themselves (owner, Dec 2026: "light grey strands at the temples" - they did not read in the game)
temple = np.maximum(temple, 1.0 * sides)                          # (grey all round the sides, not only at the temples)
grey = sstep(0.62 - 0.21 * temple, 0.73 - 0.21 * temple, gn)          # (8 Dec 2026, his full desert picture: salt and pepper through the top too - 0.72/0.80 left 12 % of it grey)
temple0 = np.maximum(temple0, sstep(0.080, 0.035, Hh) * sstep(-0.085, -0.02, D) * sstep(0.048, 0.060, np.abs(A - ma)))          # (the side of his head over and in front of the ear: where the hair is)
grey = np.maximum(grey, sstep(0.52, 0.64, gn) * temple0)          # more of them at the temple, still in strands
hc = mix(hc, np.array([0.40, 0.385, 0.37], np.float32) * (0.75 + 0.5 * fine)[..., None], grey * (0.50 + 0.22 * np.clip(sides, 0, 1) + 0.45 * temple0))        # (temples 0.30 -> 0.45, 8 Dec 2026: the grey at his temples in the desert picture)
# the hairline: thins out hair by hair
hairS = hair  # blur(hair, 16.0): no - a wide blur runs across the texture's pieces and left skin triangles in his hair                                          # (the old picture's hairline is a saw edge: taken wide, then broken up by the strands)
naped = 1 - 0.75 * backw * sstep(-0.030, -0.045, Hh)        # (at the nape the edge is a clean taper: no single hairs standing out of it)
edge = np.clip(hairS + (strand - 0.5) * 0.55 * naped * sstep(0.02, 0.5, hairS) * sstep(0.98, 0.5, hairS) + (fine - 0.5) * 0.35 * naped * sstep(0.02, 0.5, hairS) * sstep(0.98, 0.5, hairS), 0, 1)
hw = sstep(0.30, 0.70, hairS + (fine - 0.5) * 0.16 * sstep(0.05, 0.5, hairS) * sstep(0.95, 0.5, hairS)) * (1 - eyes_w) * (1 - earm)        # (one clean edge, a little uneven - no single hairs out on the skin)
# The cut of his photographs: long on top, brushed up and back; the sides and the back clipped and faded - bare skin at
# the top of his ear, darkening evenly to the full hair four centimetres higher, lower round the back down to the nape.
# A fade is even: the skin's own colour showing through a fine grain of clipped hair, not strands.
tb = sstep(-0.080, -0.115, D)
f_bot = -0.004 * (1 - tb) + (hN + 0.002) * tb; f_top = float(os.environ.get("HERO_FADETOP", "0.030")) * (1 - tb) + (hN + 0.046) * tb        # (0.048 until 8 Dec 2026)
fadew = np.clip((f_top - Hh) / (f_top - f_bot), 0, 1)
shortc = (CHEST * 1.25 + 0.035) * (0.86 + 0.28 * fbm(HS * 1500 + 3.0, 2))[..., None]
hc = mix(hc, shortc, sstep(0.10, 0.55, fadew))
cover = (1 - fadew) ** 1.25
# (owner, 8 Dec 2026, his desert picture: the sides short and dark with grey in them, not cut to the skin - a band of
# bare scalp over each ear read as a fashion fade. Round the sides the hair now keeps 45 % of its cover at the bottom
# of the cut; the nape keeps its taper.)
cover = np.maximum(cover, float(os.environ.get("HERO_SIDECOVER", "0.45")) * (1 - tb) * sstep(f_bot - 0.004, f_bot + 0.004, Hh))
col = mix(col, hc, hw * cover)
hw_full = hw; hw = hw * cover
# The hair's edge on his forehead and temple (owner, Dec 2026: "no sharp artificial hair edges"): outside the cut line
# the hair does not stop, it thins - a band 9 mm wide of fine short hairs with skin between, strongest at the line.
haloF = sstep(hlF - 0.011, hlF + 0.001, Hh)
haloS = sstep(dE + 0.013, dE + 0.001, D) * sstep(-0.046, -0.026, Hh)
halo = np.maximum(haloF, haloS) * frontw * (1 - hw) * (1 - eyes_w) * ok
halo = halo * halo * (0.25 + 0.75 * sstep(0.35, 0.75, strand))
col = mix(col, hc, 0.0 * np.clip(halo, 0, 1))        # (none: nothing on the skin outside the hair)

# ---- sculpt of the nose, mouth and chin (heights in metres) ----
nz = ok & (np.abs(A) < 0.012) & (Hh < -0.012) & (Hh > -0.050) & (D > 0.02)
tipH = float(Hh[nz][np.argmax(D[nz])]) if nz.any() else -0.030
face = (NF > 0.0) * (D > 0.0) * ok
for sgn in (1.0, -1.0):
    ax = sgn * A                                                    # outward from the line of his nose
    # the crease round the wing of the nostril: a groove on its outer and upper side
    rr = np.hypot(ax - 0.0105, Hh - (tipH - 0.0035)); wing = G(rr - 0.0068, 0.0010) * sstep(0.0105, 0.0135, ax) * sstep(tipH - 0.0090, tipH - 0.0055, Hh)
    sculpt -= 0.00026 * wing * face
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
# the fine creases down his lips (owner, same day: "bring out the finest detail of every part of his face")
lipl = sstep(0.52, 0.80, fbm(np.stack([A * 1100, Hh * 140, D * 0], -1), 2)) * np.clip(lipm, 0, 1)
sculpt -= 0.00007 * lipl; col *= (1 - 0.10 * lipl)[..., None]
sculpt -= 0.00050 * sstep(1.0, 0.50, np.hypot((np.abs(A) - 0.0072) / 0.0044, (Hh - (tipH - 0.0066)) / 0.0026)) * sstep(-0.05, -0.50, NU) * ok        # his nostrils, a millimetre in
# the lines of his age (owner, Dec 2026: "strengthen the age on his face"): beside his photograph his skin had the
# broad shade of a grown face but not one fine line, and read ten years young. Drawn in the relief and, after his
# photograph is laid on, in the tone: three faint lines across his forehead, the fans at the outer corners of his
# eyes, the line under each lower lid, a short crease between his brows. Shallow and soft - a man of his thirties
# and forties, not an old one; nothing on his chin or jaw.
AGE = float(os.environ.get("HERO_AGE_LINES", "1.0"))
aam = np.abs(am)
def _ray(x0, y0, ang, ln, wd):
    dx, dy = np.cos(ang), np.sin(ang); px, py = aam - x0, Hh - y0; t = np.clip(px * dx + py * dy, 0, ln)
    return G(np.hypot(px - t * dx, py - t * dy), wd) * (1 - t / ln) * sstep(0.0, 0.0015, px * dx + py * dy)
fhead = sum(G(Hh - h - 0.0010 * np.sin(aam * 70 + h * 400), 0.00065) * (1 - 0.3 * k) for k, h in enumerate((0.034, 0.041, 0.048)))
fhead = fhead * sstep(0.30, 0.62, fbm(np.stack([am * 160, Hh * 40, D * 0], -1), 2) + 0.15 * np.sin(aam * 90)) * sstep(0.047, 0.030, aam)        # (broken along their length: whole and parallel they read as drawn on)
fhead = fhead * sstep(0.004, 0.010, aam) * sstep(hlF0 - 0.003, hlF0 - 0.009, Hh)
crow = _ray(0.046, 0.0015, 0.40, 0.009, 0.00050) + _ray(0.047, -0.001, 0.0, 0.010, 0.00050) + _ray(0.046, -0.0035, -0.42, 0.009, 0.00050)
under = G(Hh - (-0.0100 - 0.0035 * ((aam - 0.030) / 0.014) ** 2), 0.00075) * sstep(0.015, 0.021, aam) * sstep(0.045, 0.037, aam)
glab = G(aam - 0.0042, 0.00055) * sstep(0.009, 0.012, Hh) * sstep(0.025, 0.021, Hh)
agel = np.clip((0.85 * fhead + crow + 0.75 * under + 0.7 * glab) * face * (1 - np.clip(eyes_w * 3, 0, 1)) * (1 - np.clip(hw_full * 2, 0, 1)), 0, 1).astype(np.float32)
agel = blur(agel, 0.6)
sculpt -= 0.00012 * AGE * agel
print(f"[hero head] the lines of his age: {int((agel > 0.3).sum())} texels")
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
FACE = os.environ.get("HERO_FACE", "D:/Alkarama/hero_head/refs3/front.png")
if not os.path.exists(FACE): FACE = "D:/Alkarama/hero_head/face_ref.jpg"
if os.path.exists(FACE) and os.environ.get("HERO_FACE_W", "1") != "0":
    ph = np.asarray(Image.open(FACE).convert("RGB")).astype(np.float32) / 255
    ph = (ph ** 2.2)                                                 # work in light, not in the picture's gamma
    OWN = os.path.basename(FACE).startswith("front")                 # his own photograph (Dec 2026), not the drawn sheet of six
    if OWN:
        # in the photograph: his two pupils; then, along his face from the middle of his eyes (pixels): chin point, mouth line, nose tip, hairline; how far the mouth's middle stands off that line
        EL, ER = (83.8, 106.5), (145.6, 102.1); KV = [88.0, 57.7, 28.5, 0.0, -56.0]; OFFM = -2.3; KEEP = 0.34
    else:
        EL, ER = (646.0, 251.0), (712.5, 249.5); KV = [106.0, 72.5, 34.0, 0.0, -76.0]; OFFM = 2.7; KEEP = 0.12
    ipd = np.hypot(ER[0] - EL[0], ER[1] - EL[1]); sx = ipd / (2 * half); mx, my = (EL[0] + ER[0]) / 2, (EL[1] + ER[1]) / 2
    roll = np.arctan2(ER[1] - EL[1], ER[0] - EL[0]); ce, se = np.cos(roll), np.sin(roll)      # his head leans a few degrees in the picture: its own across and down
    chz = ok & (np.abs(A - ma) < 0.008) & (Hh < mh - 0.018) & (Hh > mh - 0.050) & (NF > 0.2)
    chinH = float(Hh[chz][np.argmax(D[chz])]) if chz.any() else mh - 0.030
    kh = [chinH, mh, tipH, 0.0, 0.058]
    sl0 = (KV[1] - KV[0]) / (kh[1] - kh[0]); sl1 = (KV[4] - KV[3]) / (kh[4] - kh[3])
    pv = np.interp(Hh, kh, KV); pv = np.where(Hh < kh[0], KV[0] + (Hh - kh[0]) * sl0, pv); pv = np.where(Hh > kh[4], KV[4] + (Hh - kh[4]) * sl1, pv)
    pu = -A * sx + pv * (OFFM / KV[1])
    px = mx + pu * ce - pv * se; py = my + pu * se + pv * ce
    sgp = 0.012 * 1000 * sx / 1000 * 1000 if False else 0.012 * sx      # 12 mm of his face, in the picture's pixels
    phl = np.stack([ndimage.gaussian_filter(ph[..., k], sgp) for k in range(3)], -1)       # the picture's broad light, taken in the picture itself (in the texture it broke at every edge of a piece of UV - patches beside his nose and under his chin)
    proj = np.stack([ndimage.map_coordinates(ph[..., k], [py, px], order=3, mode="nearest") for k in range(3)], -1).clip(0, 1)
    plf = np.stack([ndimage.map_coordinates(phl[..., k], [py, px], order=1, mode="nearest") for k in range(3)], -1).clip(1e-3, 1)
    fwt = sstep(0.42, 0.74, NF) * sstep(-0.030, -0.012, D) * sstep(chinH - 0.020, chinH - 0.004, Hh) * (1 - np.clip(hw_full * 1.5, 0, 1)) * sstep(hlF0 - 0.002, hlF0 - 0.014, Hh) * ok        # (from the front only: on the turn of his temple and the side of his nose the picture was drawn out into streaks)
    fwt = fwt * float(os.environ.get("HERO_FACE_W", "1"))
    ratio = np.clip(proj / plf, 0.15, 2.2)
    nosez = G(A, 0.020) * sstep(-0.010, -0.018, Hh) * sstep(tipH - 0.016, tipH - 0.008, Hh)        # (the wings of his nose in the photograph do not lie on the scan's: drawn in full they read as a second, bent nose)
    ratio = 1 + (ratio - 1) * (1 - 0.6 * nosez)[..., None]
    shave = (1 - STUBBLE) * sstep(tipH - 0.004, tipH - 0.014, Hh) * (1 - np.clip(lipm * 1.5, 0, 1))       # clean-shaven: under his nose the picture's grain of stubble is halved
    ratio = 1 + (ratio - 1) * (1 - 0.8 * shave)[..., None]
    featw = np.clip(blur(np.clip(eyes_w + bw + lipm, 0, 1), 3) * 1.5, 0, 1)
    rm = ratio.mean(-1, keepdims=True)
    soft = np.where(rm > 1, 1 + (rm - 1) * 0.45, rm ** 0.75)          # on plain skin the picture's shine is held to half and its shadows eased (they are that day's light, not his face: baked in they showed as brown rings round his eyes and a wet forehead)
    plainr = soft * (1 + (ratio / np.maximum(rm, 1e-3) - 1) * 0.5)    # (and half its colour swings: the orange of the eye sockets)
    ratio = mix(plainr, ratio, featw)
    cl = col.clip(0, 1) ** 2.2
    plain = fwt * (1 - np.clip(eyes_w + bw + lipm, 0, 1))
    skinc = (cl * plain[..., None]).sum((0, 1)) / max(plain.sum(), 1e-6)                    # his painted skin, one colour
    gain = skinc / np.maximum((plf * plain[..., None]).sum((0, 1)) / max(plain.sum(), 1e-6), 1e-6)
    keep = KEEP * (1 - 0.8 * shave) + 0.80 * STUBBLE * sstep(tipH - 0.004, tipH - 0.014, Hh) * (1 - np.clip(lipm * 1.5, 0, 1))        # (and the shade of his stubble, where it grows)
    keep = np.clip(keep, 0, 0.85)
    #                                   # how much of the picture's own broad shading stays (the hollows of his eyes, the side of his nose; not the shadow of a beard)
    lf = skinc * (1 - keep)[..., None] + plf * gain * keep[..., None]
    newl = ratio * lf
    hue = skinc * (newl.mean(-1) / skinc.mean())[..., None]            # (the grey-blue of a shaved beard in the picture: there his skin's own colour at the picture's brightness)
    newl = mix(newl, hue, 0.75 * shave)
    newc = np.clip(newl, 0, 1) ** (1 / 2.2)
    col = mix(col, newc, fwt)
    print(f"[hero head] face from the picture: {sx / 1000:.3f} px/mm across, chin {chinH * 1000:.0f} mm, mouth {mh * 1000:.0f} mm, nose tip {tipH * 1000:.0f} mm under his eyes; gain {np.round(gain, 2)}; {int((fwt > 0.5).sum())} texels")

# ---- clean skin (owner, 7 Dec 2026: "clean his neck, forehead, ears and under his eyes of any darkness or leftover
# hair"). On his forehead and temples, under his eyes, round his neck and on his ears nothing is darker than the skin
# beside it: what is - the old picture's hair shadow, the photograph's faded side hair and the rings under his eyes,
# the scan's smudge in his ear - is lifted to the colour of the plain skin round it. Lighter detail stays.
aa_ = np.abs(A); lumc = col.mean(-1)
plainm = (ok & (hw < 0.05) & (eyes_w < 0.05) & (bw < 0.05) & (lipm < 0.05)).astype(np.float32)
medl = float(np.median(lumc[plainm > 0])); wgt = plainm * (lumc > 0.88 * medl)
den = gf(wgt, 30)
local = np.stack([gf(col[..., k] * wgt, 30) / np.maximum(den, 1e-3) for k in range(3)], -1)
local = np.where((den > 0.05)[..., None], local, np.median(col[plainm > 0], 0))
z_fore = np.maximum(sstep(0.028, 0.036, Hh), sstep(-0.036, -0.026, Hh) * sstep(0.046, 0.054, aa_)) * sstep(-0.086, -0.074, D) * (1 - earm)        # (and his temples down to the cheekbone)
#
z_eye = sstep(-0.006, -0.010, Hh) * sstep(-0.036, -0.026, Hh) * sstep(0.008, 0.014, aa_) * sstep(0.060, 0.050, aa_) * (D > -0.02)
z_neck = sstep(-0.092, -0.104, Hh) * sstep(-0.200, -0.186, Hh)
z_nose = sstep(0.003, 0.008, aa_) * sstep(0.020, 0.014, aa_) * sstep(0.000, -0.004, Hh) * sstep(-0.034, -0.026, Hh) * (D > 0)        # (the sides of his nose: the corner of his eye in the photograph was drawn out along them as a brown smear)
z_ear = sstep(0.064, 0.070, aa_) * sstep(-0.052, -0.042, Hh) * sstep(0.036, 0.026, Hh) * sstep(-0.050, -0.060, D)
z_bridge = sstep(0.003, 0.006, aa_) * sstep(0.0150, 0.0125, aa_) * sstep(0.010, 0.006, Hh) * sstep(-0.006, -0.002, Hh) * (D > -0.004)        # (the side of the bridge of his nose between his eyes)
soft = np.clip(np.maximum.reduce([z_fore, z_eye, z_neck, z_nose, z_bridge]) * (1 - np.clip(hw_full * 2, 0, 1)) * (1 - np.clip((eyes_w + bw + lipm) * 2, 0, 1)), 0, 1) * ok
col = mix(col, np.maximum(col, local * 0.97), blur(soft.astype(np.float32), 2))
col = mix(col, np.maximum(col, local * 0.90), blur((z_ear * (1 - np.clip(hw_full * 2, 0, 1)) * ok).astype(np.float32), 2))
z_temple = sstep(-0.040, -0.030, Hh) * sstep(0.046, 0.054, aa_) * sstep(-0.086, -0.074, D) * sstep(-0.004, -0.016, D) * (1 - earm) * (1 - np.clip(hw_full * 2, 0, 1)) * ok        # (his temples and the skin round his ears: the scan's pale dotted patches too - there the plain skin beside it, lighter or darker)
col = mix(col, local, 0.85 * blur(z_temple.astype(np.float32), 3))
print(f"[hero head] clean skin: forehead {int((z_fore * ok > 0.5).sum())}, under the eyes {int((z_eye * ok > 0.5).sum())}, neck {int((z_neck * ok > 0.5).sum())}, ears {int((z_ear * ok > 0.5).sum())} texels")

# The back and sides of his neck, one colour by height alone (owner, 7 Dec 2026: a faint line across the nape - the edge
# between two ways of painting plain skin, following the scan's ledge there).
# (7 Dec 2026, the line across his nape traced texel by texel through this file: it is in the skin's first colour, from
# the scan's old picture - the shadow its hair threw on his neck, 7 % darker under a clean edge 68 mm under his eyes.
# Making the skin one colour began just there and so left 3 % of it. It now begins 25 mm higher, under the clipped
# hair, is whole well above the edge, and the hair that shows is laid back over it.)
backneck = sstep(-0.040, -0.070, D) * sstep(-0.034, -0.052, Hh) * (1 - earm) * ok
oneskin = SKIN * (level * (1 - 0.03 * sstep(-0.070, -0.095, Hh) - 0.07 * sstep(-0.10, -0.16, Hh)) * (1 - 0.28 * sstep(-0.155, -0.195, Hh)) * (1 + 0.02 * (fbm(HS * 160, 3) - 0.5)))[..., None]
col = mix(col, mix(oneskin, hc, np.clip(hw, 0, 1)), blur(backneck.astype(np.float32), 4))

# Under his nose (owner, 7 Dec 2026: "no holes, no edges standing out on his nose"): the scan's nostrils were a few dark
# and bluish texels that stood on the wings as specks. The underside of his nose is plain skin in a soft warm shade, and
# each nostril one soft oval in it.
z_nost = sstep(0.019, 0.014, aa_) * sstep(tipH - 0.014, tipH - 0.009, Hh) * sstep(tipH + 0.004, tipH - 0.001, Hh) * sstep(0.008, 0.016, D) * ok
undn = sstep(-0.05, -0.50, NU)
nost = sstep(1.0, 0.50, np.hypot((aa_ - 0.0072) / 0.0044, (Hh - (tipH - 0.0066)) / 0.0026)) * undn        # (owner, same day: "make his two nostrils clear" - each a dark oval, 9 by 5 mm, its edge soft)
col = mix(col, local * ((1 - 0.10 * undn - 0.66 * nost)[..., None] * (np.array([1.0, 0.94, 0.93], np.float32) * (1 - nost[..., None]) + np.array([1.0, 0.80, 0.76], np.float32) * nost[..., None])), blur(z_nost.astype(np.float32), 2) * 0.92)

# ---- his ears, drawn (see EARS above): the rim round the back and over the top, the groove inside it, the inner ridge
# that forks at the top, the hollow of the shell deepest at the canal, the small flap in front of it, a plain soft lobe.
# Shade is warm, as light through an ear is; every edge is soft.
ear_h = np.zeros_like(Hh)
for u, v, em in EARS:
    r_ = np.hypot(u, v); em = em.astype(np.float32)
    col = mix(col, np.broadcast_to(SKIN * level * np.array([1.03, 0.955, 0.955], np.float32), col.shape), blur(em, 2) * 0.90)
    upper = sstep(-0.62, -0.30, v)
    helix = G(r_ - 0.90, 0.11) * np.maximum(sstep(0.50, 0.15, u), sstep(0.25, 0.55, v)) * upper
    scapha = G(r_ - 0.66, 0.10) * sstep(0.30, -0.05, u) * upper * sstep(0.80, 0.55, v)
    anti = G(r_ - 0.44, 0.10) * sstep(0.28, 0.00, u) * sstep(-0.55, -0.30, v) * sstep(0.62, 0.40, v) + G(np.hypot(u + 0.10, v - 0.62), 0.13) * 0.8 + G(np.hypot(u - 0.22, v - 0.42), 0.12) * 0.7
    fossa = G(np.hypot(u - 0.05, v - 0.55), 0.11)
    concha = np.exp(-(((u - 0.20) / 0.30) ** 2 + ((v + 0.12) / 0.30) ** 2))
    canal = G(np.hypot(u - 0.46, v + 0.08), 0.13)
    tragus = G(np.hypot(u - 0.74, v + 0.06), 0.14)
    shade = np.clip(0.42 * concha + 0.40 * canal + 0.20 * scapha + 0.14 * fossa - 0.10 * anti - 0.12 * helix - 0.10 * tragus, -0.15, 0.75) * blur(em, 3)
    col = col * (1 - shade[..., None] * np.array([0.55, 0.78, 0.80], np.float32))
    col = mix(col, col * np.array([1.05, 0.95, 0.95], np.float32), em * sstep(-0.45, -0.85, v) * 0.6)
    ear_h += blur(em, 3) * (0.00055 * helix + 0.00040 * anti + 0.00035 * tragus - 0.00110 * concha - 0.00060 * canal - 0.00035 * scapha - 0.00025 * fossa)
ear_h = 0.6 * blur(ear_h, 2.5)

# ---- a fighter of thirty-five, as a film would shoot him (owner, 7 Dec 2026: "treat the skin and its light so his face
# reads as a cinema close-up of a fighter of 35"). The face laid on from the photograph is one even colour; skin under
# sun is not. A tan (warmer, a little darker, least where his hair shades his forehead), blood near the surface on his
# cheeks, nose, chin and ears, a faint mottle a few centimetres wide, and the lines of his age a shade deeper.
skinw = (ok * (1 - np.clip(hw * 2, 0, 1)) * (1 - np.clip((eyes_w + lipm) * 2, 0, 1))).astype(np.float32)
tan = 1 - float(os.environ.get("HERO_TAN", "0.0")) * (1 - np.array([0.975, 0.925, 0.855], np.float32))        # (no tan: fair, as in his photographs)
col = mix(col, col * tan, skinw * (0.75 + 0.25 * sstep(0.050, 0.020, Hh)))
col = mix(col, col * (1 + 0.70 * blood[..., None] * np.array([0.060, -0.035, -0.040], np.float32)), skinw)
mot2 = fbm(HS * 38 + 11.0, 3) - 0.5
col = mix(col, col * (1 + 0.50 * mot2[..., None] * np.array([0.060, 0.030, 0.020], np.float32)), skinw)

# the bake: the sculpt's hollows a little darker, its ridges a little lighter (a cavity shade - what a baked occlusion of the
# high-detail head gives the game mesh), within the pieces only
pxm = float(np.median(np.linalg.norm(np.diff(P, axis=1), axis=-1)[ok[:, 1:] & ok[:, :-1]]))
# The back and sides of his neck (owner, 7 Dec 2026: "fix the bumps on the neck, behind and at the sides"): the scan's
# rolls across the nape and the lumps under his ears, and on top of them the painted muscles and vein, stood out as
# knots under the game's light. There his neck is plain: no painted forms, no relief, no cavity shade, and the mesh
# itself eased smooth (the same easing as the scan's closed hole under the collar).
neckz = (sstep(-0.070, -0.090, Hh) * sstep(-0.028, -0.052, D) * ok).astype(np.float32)
neckall = (sstep(-0.092, -0.108, Hh) * ok).astype(np.float32)        # (owner, 7 Dec 2026: "polish and soften the detail of his neck" - all the way round, the front too)
cav = (sculpt - blur(sculpt, 0.0022 / pxm / K)) * (1 - neckz) * (1 - 0.7 * neckall) * (1 - earm)
cavity = np.clip(1 + cav / 0.0005 * 0.16, 0.74, 1.07) * (1 - eyes_w) + eyes_w
col *= cavity[..., None]
print(f"[hero head] sculpt: {sculpt[ok].min() * 1000:.2f} to {sculpt[ok].max() * 1000:.2f} mm; cavity shade {cavity[ok].min():.2f} to {cavity[ok].max():.2f}; tip of his nose {-tipH * 1000:.0f} mm under his eyes")
# ---- the fine drawing over the photograph (owner, 7 Dec 2026: "the finest detail of his brows, eyes, nose, ears,
# forehead, hair, mouth, cheeks and neck - a documentary film's picture, not a cartoon"). His photograph is 62 pixels
# from pupil to pupil - a millimetre a pixel: laid on his face it gave the likeness and took the sharpness, the drawn
# eye and the brow's hairs lost under its blur. What a lens would resolve is drawn again over it, in its places:
if os.environ.get("HERO_FINE", "1") != "0":
    col = mix(col, eyepaint, np.clip(eyes_w, 0, 1) * 0.78)                    # the eye itself: the iris's rim and fibres, the pupil, the light in it
    col = col * lidmul[..., None]                                              # the lids' lines and the lashes, hair by hair
    lumf = col.mean(-1); reff = np.maximum(local.mean(-1), 1e-3)
    bzone = sstep(0.003, 0.008, Hh) * sstep(0.028, 0.021, Hh) * sstep(0.064, 0.054, aa_) * sstep(0.003, 0.009, aa_) * (D > 0) * (NF > 0.05) * (1 - np.clip(eyes_w * 3, 0, 1)) * (1 - np.clip(hw_full * 2, 0, 1))
    bph = blur((sstep(0.95, 0.70, lumf / reff) * bzone).astype(np.float32), 1.6 * K)        # (edges softened: thick and hard-edged they read as two blocks laid on)
    bph = bph                               # his brows where the photograph has them
    #     # (owner, Dec 2026, "the eyes, the brows and the age - fix them": beside his photograph his brows read thin and pale - taken a little wider of the photograph's dark, the hairs denser and darker)
    bh2 = fbm(np.stack([(A - ma) * 420 + Hh * 260 * np.sign(A - ma), Hh * 5200 - np.abs(A - ma) * 1500, D * 0], -1), 2)        # (finer and longer than the first drawing's, lying outward and up: those read as stubble)
    bhair = sstep(0.40, 0.50, bh2)
    col = mix(col, BROW * 0.75, np.clip(bph * 1.15, 0, 1) * bhair * 0.86); col = mix(col, np.minimum(col * 1.06, local), bph * (1 - bhair) * 0.25)      # hairs, and the skin between them
    bden = bph * bhair                                                         # (the relief follows these, not the old drawn brow: its hairs stood as grains on the bare skin round the photograph's)
    col = col * (1 - 0.13 * lipl * np.clip(lipm, 0, 1))[..., None]             # the fine creases down his lips
    col = col * (1 - 0.16 * np.clip(line, 0, 1) * G(Hh - mh, 0.0006))[..., None]        # the line between them, a hair's breadth
    fz = np.clip(fwt, 0, 1) * (1 - np.clip(eyes_w + lipm, 0, 1)) * (1 - bph)
    col = col * (1 + fz * (0.034 * (fbm(HS * 1400, 2) - 0.5) + 0.030 * (fbm(HS * 420 + 9.0, 3) - 0.5)))[..., None]        # the skin's own grain: pores and the faint mottle a lens sees
    # the depth a lens sees in a grown man's face (owner, Dec 2026: "childish, flat"): his skin was one even tone from brow
    # to jaw, so every lamp found the same face. A little shade where the bone turns under - the socket under the brow, the
    # side of the nose, the trough under the eye, the fold beside the mouth, the hollow under the cheekbone, under the lower
    # lip - and the blood nearer the skin on his cheeks and the end of his nose. Tone only, a few parts in a hundred: no
    # line is drawn, and nothing on his chin or jaw (it must never read as the shadow of a beard).
    def _fold(ax, ay, bx, by, wd):
        t = np.clip(((aa_ - ax) * (bx - ax) + (Hh - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
        return G(np.hypot(aa_ - ax - t * (bx - ax), Hh - ay - t * (by - ay)), wd) * np.sin(np.pi * np.clip(t, 0.06, 0.94))
    MAT = float(os.environ.get("HERO_MATURE", "2.0"))        # (1.5 since Dec 2026: "the age": at 1 he still read ten years younger than his photograph; 2.0 with the lines of his age, "strengthen it")
    deep = (0.075 * G(Hh - 0.0095, 0.0055) * G(aa_ - 0.028, 0.019) + 0.060 * G(Hh + 0.016, 0.012) * G(aa_ - 0.0125, 0.0045)
            + 0.060 * _fold(0.011, -0.011, 0.034, -0.021, 0.0035) + 0.070 * _fold(0.019, mh + 0.027, 0.034, mh - 0.006, 0.0032)
            + 0.060 * G(Hh + 0.052, 0.014) * G(aa_ - 0.046, 0.012) + 0.050 * G(Hh - (mh - 0.0125), 0.0035) * G(aa_, 0.012))
    deep = blur((deep * 3.1).astype(np.float32), 3 * K)          # (at 7 % it could not be seen in the game at all: the lamps there are brighter than the shade was deep)
    col = col * (1 - min(MAT, 1.3) * (fz * np.clip(deep, 0, 0.28))[..., None] * np.array([0.80, 1.0, 1.08], np.float32))        # (Dec 2026, the owner's look-dev review: at 2.0 the shade beside his nose and under his cheekbone read as grey smudges - in the flat-lit texture too, so not the mesh. Held at 1.3 in the tone (the folds' forms stay at 2.0), and warm: shade in skin deepens its colour, it does not grey it)
    col = col * (1 - 0.045 * AGE * agel * (1 - bph))[..., None]                 # (the lines of his age, in the tone: the photograph laid on had covered them)
    flush = np.clip(G(Hh + 0.026, 0.016) * G(aa_ - 0.036, 0.018) + 0.8 * G(Hh + 0.028, 0.008) * G(aa_, 0.011), 0, 1) * fz * MAT
    col = col * (1 + flush[..., None] * np.array([0.015, -0.010, -0.012], np.float32))        # (halved, Dec 2026: the end of his nose read pink beside his photograph)
    print(f"[hero head] depth of tone: shade to {float((fz * np.clip(deep, 0, 0.28)).max()) * 100:.1f} %, over {float((fz * deep > 0.02).mean()) * 100:.2f} % of the sheet")
if os.environ.get("HERO_RULER"):        # (a measuring picture, never installed: a dark line every 10 mm of height on the back of his neck, a thick one every 50; the sewn-on piece reddened, the eased part greened)
    rz = (D < -0.03) & (Hh < -0.03)
    tick = (np.abs(Hh * 100 - np.round(Hh * 100)) < 0.04) | (np.abs(Hh * 20 - np.round(Hh * 20)) < 0.03)
    col = np.where((rz & alien)[..., None], col * np.array([1.0, 0.6, 0.6], np.float32), col)
    col = np.where((rz & ~alien & (sstep(-0.058, -0.074, Hh) * sstep(-0.045, -0.065, D) > 0.5))[..., None], col * np.array([0.7, 1.0, 0.7], np.float32), col)
    col = np.where((rz & tick)[..., None], col * 0.35, col)
# the lips' tone, last (owner, 8 Dec 2026, his full desert picture: lips a deeper rose-brown than his skin; on him the
# lower lip came out lighter than the skin round it - the scan's highlight on it, brought back by the steps above)
lm = lipm > 0.5
if lm.any():
    ringm = ok & (lipm < 0.05) & (G(Hh - mh, 0.012) * G(A - ma, 0.030) > 0.4) & (hw < 0.1)
    skinL = float(col[ringm].mean()) if ringm.any() else float(SKIN.mean())
    lipL = col.mean(-1); lipL0 = float(lipL[lm].mean())
    want = LIP / LIP.mean() * (0.82 * skinL) * np.clip(lipL / max(lipL0, 1e-3), 0.85, 1.10)[..., None]
    print(f"[hero head] lips: {lipL0:.3f} against the skin round them {skinL:.3f} - now {0.82 * skinL:.3f}, rose-brown")
    col = mix(col, want, np.clip(lipm, 0, 1) * 0.90)
col = np.clip(col, 0, 1); col[~ok] = 0
# texels outside the pieces take their neighbours' colour (no dark line where the GPU filters across an edge)
fi = ndimage.distance_transform_edt(~ok, return_distances=False, return_indices=True); out = col[fi[0], fi[1]]      # (all of them: the small mip levels reach far past an edge)
# how smooth each texel is, in the texture's alpha (the material reads it): skin a soft sheen, never plastic; lips and
# the eyes wet; hair, brows and stubble dull
pore = fbm(HS * 1400, 2)
sm = 0.29 + 0.04 * (pore - 0.5) + 0.10 * sstep(0.02, 0.05, D) * sstep(-0.05, 0.02, Hh)        # (a little more on the nose, cheekbones and forehead)
sm = sm * (1 - 0.35 * dens) + 0.06 * lipm          # (0.16: a white glint along them in the light - in his picture they are soft, not wet)
sm = sm * (1 - bw * 0.5); sm = sm * (1 - hw) + (0.20 + 0.16 * (fine - 0.5) + 0.10 * (strand - 0.5)) * hw
sm = sm * (1 - eyes_w) + 0.82 * eyes_w
sm = sm * (1 - 0.6 * blur(z_nost.astype(np.float32), 2))        # (dull under his nose: the scan's nostril pits caught the back light as blue specks)
smo = np.clip(sm, 0.04, 0.95); smo = smo[fi[0], fi[1]]
Image.fromarray((np.dstack([out, smo])[::-1] * 255).astype(np.uint8), "RGBA").save(OUT)
# and its relief, as a normal map: the strands of his hair, each hair of his brows and stubble, pores (metres of height,
# differenced along the texture - the pieces of UV are all one size, and each keeps its own shape)
hgt = 0.00050 * hw * (strand + 0.6 * fine) + 0.00030 * bden + 0.00012 * dots + (0.000011 if K < 1.5 else 0.000020) * (pore - 0.5) * (1 - hw) * (1 - eyes_w)        # (pores are finer than a texel: at 0.02 mm they tilted the skin 3 deg, and where the light grazes it that read as sandpaper) - 0.0004 * line + sculpt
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
        micro -= 0.000075 * dp * G(np.sin(an_ - dg) * r_, 0.00040) * (np.cos(an_ - dg) > 0) * sstep(0.0015, 0.0035, r_) * sstep(0.0125, 0.0070, r_) * (np.abs(q @ F) < 0.03) * ok
frontf = sstep(0.0, 0.03, D) * sstep(0.052, 0.034, np.abs(A - ma))
for h0, dp in ((0.031, 1.0), (0.041, 0.7)):
    micro -= 0.000060 * dp * G(Hh - (h0 + 0.0014 * np.sin(A * 75.0 + h0 * 900)), 0.00045) * frontf * (0.55 + 0.45 * fbm(np.stack([A * 180, Hh * 40, D * 0], -1), 2)) * ok
crisp = sculpt - blur(sculpt, 0.0012 / pxm / K)
hgt = hgt + (0.6 * crisp + micro) * (1 - hw) * (1 - eyes_w) * (1 - neckz) * (1 - 0.7 * neckall) * (1 - earm) + ear_h
print(f"[hero head] fine sculpt baked into the relief: crisp edges {crisp[ok].min() * 1000:.3f} to {crisp[ok].max() * 1000:.3f} mm, lines to {micro.min() * 1000:.3f} mm")
# where the skin's pores are drawn (the material's detail map: hero_skin_detail.py): skin only - not hair, brows, eyes; less on the lips
dm = np.clip((1 - hw) * (1 - eyes_w) * (1 - 0.7 * lipm) * (1 - np.clip(bw, 0, 1)), 0, 1) * ok * (1 - sstep(-0.085, -0.108, Hh))        # (no pores low on his neck: the sewn-on piece has its own scale of UV, and the pores changed size along the seam)
dm = dm[fi[0], fi[1]] * ndimage.binary_dilation(ok, iterations=int(6 * K))
Image.fromarray((np.dstack([dm, dm, dm, dm])[::-1] * 255).astype(np.uint8), "RGBA").resize((1024, 1024), Image.LANCZOS).save(OUT.replace("_Albedo", "_DetailMask"))
hgt = hgt[fi[0], fi[1]]
# and the sculpt itself, for the mesh: HeroHead.Sculpt (Unity) splits each triangle of his head in sixteen and moves the
# new points along their normals by this (metres, row 0 = v 0). GEO is how much deeper than the painted relief the real
# forms are - a lid, a lip and a nostril are millimetres, not tenths.
GEO = float(os.environ.get("HERO_GEO", "2.0"))
geo = blur(sculpt, 0.0006 / pxm / K) * GEO
# the forms of the bone and the flesh under his skin, which a painted relief cannot give and the scan had rubbed away
# (it read as a face of dough): the ridge of the brow, the hollow over the lid and beside the nose, the hollow under
# the eye, the cheekbone and the hollow of the cheek under it, the temple, the ball of the chin
aa = np.abs(A); fw = sstep(-0.03, 0.0, D) * sstep(-0.1, 0.2, NF)
forms = (0.0016 * G(Hh - 0.014, 0.006) * G(aa - 0.028, 0.026)
         - 0.0022 * G(Hh - 0.0075, 0.0035) * G(aa - 0.031, 0.016)
         - 0.0007 * G(Hh - 0.002, 0.008) * G(aa - 0.015, 0.008)        # (was 1.8 mm deep and 5 mm wide: a pit beside the bridge of his nose that read as a hole)
         - 0.0012 * G(Hh + 0.012, 0.005) * G(aa - 0.028, 0.014)
         + 0.0018 * G(Hh + 0.022, 0.010) * G(aa - 0.048, 0.014)
         - 0.0016 * G(Hh + 0.052, 0.014) * G(aa - 0.044, 0.012)
         - 0.0010 * G(Hh - 0.018, 0.014) * G(aa - 0.060, 0.010)
         + 0.0012 * G(Hh + 0.090, 0.010) * G(A, 0.014)) * fw
# second pass (owner: "deeper" - jaw, neck, cheek): the flesh under the jaw drawn up so the jaw has an edge, the
# muscle at its angle, the larynx, and the two muscles down the sides of the neck from behind the ear to the collar
under = blur(sstep(-0.25, -0.60, NU) * sstep(-0.150, -0.125, Hh) * sstep(-0.078, -0.092, Hh) * sstep(-0.075, -0.045, D), 0.003 / pxm / K)      # (under the jaw only: at first this took his nostrils too)
def seg(sign):
    ax, ay, bx, by = sign * 0.060, -0.060, sign * 0.018, -0.160
    t = np.clip(((A - ax) * (bx - ax) + (Hh - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
    return G(np.hypot(A - ax - t * (bx - ax), Hh - ay - t * (by - ay)), 0.008) * np.sin(np.pi * np.clip(t, 0.03, 0.97))
forms2 = (-0.0014 * under
          + 0.0013 * G(Hh + 0.075, 0.014) * G(aa - 0.056, 0.010) * sstep(-0.06, -0.02, D)
          + 0.0005 * G(Hh + 0.128, 0.014) * G(A, 0.013) * sstep(0.4, 0.7, NF)
          )
# the back of his neck: the two muscles either side of the spine and the groove between them
backn = sstep(-0.095, -0.125, D) * sstep(-0.085, -0.105, Hh)
# his face against his photos, third pass: the brow heavier over deeper-set eyes, a slight rise on the bridge of his
# nose, a fuller lower lip
# (owner, 7 Dec 2026: "treat the bend in the cartilage of his nose" - from the side its ridge stood 2.6 mm proud of the straight line from between his eyes to its tip, a hump; most of it is taken off, and the painted rise on the bridge with it)
NOSE_HUMP = float(os.environ.get("HERO_NOSE_HUMP", "0.0022"))
forms3 = (0.0007 * G(Hh - 0.014, 0.006) * G(aa - 0.028, 0.026) - 0.0008 * G(Hh - 0.0075, 0.0035) * G(aa - 0.031, 0.016)
          - NOSE_HUMP * np.sin(np.pi * np.clip((0.003 - Hh) / 0.030, 0, 1)) * G(A, 0.0075) + 0.0008 * G(Hh - (mh - 0.0065), 0.0035) * G(A, 0.012)) * fw
forms2 = forms2 + forms3
# a man in his mid-thirties, not a boy (owner, Dec 2026: "the face reads childish and flat"): the fold from the wing of
# the nose down past the corner of the mouth with the cheek full beside it, the shallow trough under each eye from its
# inner corner outward, the angle of the jaw a little squarer. Forms only - no line is drawn on his skin, nothing of his
# features moves, and his chin and jaw stay bare.
def fold(ax, ay, bx, by, wd):
    t = np.clip(((aa - ax) * (bx - ax) + (Hh - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
    return G(np.hypot(aa - ax - t * (bx - ax), Hh - ay - t * (by - ay)), wd) * np.sin(np.pi * np.clip(t, 0.06, 0.94))
nlf = fold(0.019, mh + 0.027, 0.034, mh - 0.006, 0.0030); trough = fold(0.011, -0.011, 0.034, -0.021, 0.0030)
forms4 = (-0.0010 * nlf + 0.0005 * fold(0.027, mh + 0.027, 0.042, mh - 0.004, 0.0060) - 0.0006 * trough
          + 0.0006 * G(Hh - (mh - 0.018), 0.010) * G(aa - 0.058, 0.008) * sstep(-0.06, -0.01, D)) * fw * float(os.environ.get("HERO_MATURE", "2.0"))
print(f"[hero head] a face of his age: fold beside the mouth to {forms4.min() * 1000:.2f} mm, cheek and jaw to +{forms4.max() * 1000:.2f} mm")
forms2 = forms2 + forms4
# his face against his two new photographs (owner, Dec 2026: "match them"): what differed, front and profile, as
# forms of a few millimetres - nothing of the scan's proportions is redrawn:
#   - the inner brow lower and heavier, the brow straight across rather than raised over the nose (a calm look, not a worried one)
#   - the upper lid fuller under the brow: a heavier lid, the eye less wide open
#   - the nose longer: its tip a little further out and lower
#   - the chin fuller and a little lower (the face longer), the jaw line under it kept
ntip = (ok & (np.abs(A) < 0.006) & (Hh < -0.015) & (Hh > -0.07)); ntH = float(Hh[ntip][np.argmax(D[ntip])]) if ntip.any() else -0.045
forms5 = (0.0011 * G(Hh - 0.013, 0.0045) * G(aa - 0.020, 0.012)                          # inner brow forward and down over the eye
          - 0.0005 * G(Hh - 0.021, 0.004) * G(aa - 0.016, 0.010)                         # (its raised inner end let down)
          + 0.0013 * G(Hh - 0.0075, 0.0030) * G(aa - 0.032, 0.013)                       # the lid's fold filled: a heavier upper lid
          + 0.0000 * G(Hh - (ntH - 0.003), 0.006) * G(A, 0.0075) * sstep(0.2, 0.6, NF)   # (the tip of the nose further out: taken back, Dec 2026 - measured in his profile it stands only 13 mm ahead of his chin, the head's 18)
          + 0.0032 * G(Hh - 0.007, 0.0065) * G(A, 0.0065) * sstep(0.2, 0.6, NF)          # the root of his nose filled: in his profile the bridge runs straight out of the forehead,
          + 0.0018 * G(Hh + 0.008, 0.0075) * G(A, 0.0060) * sstep(0.2, 0.6, NF)          # the head's sank 23 mm behind the tip between his eyes; its upper bridge with it
          + 0.0014 * G(Hh + 0.092, 0.011) * G(A, 0.016) * sstep(0.1, 0.5, NF)            # the ball of the chin forward
          + 0.0018 * G(Hh + 0.104, 0.008) * G(A, 0.020) * sstep(-0.2, -0.6, NU)) * fw     # and its underside lower: the face a little longer
print(f"[hero head] his face to his new photographs: nose tip at {ntH * 1000:.0f} mm under his eyes; brow, lid, nose and chin out by up to {forms5.max() * 1000:.2f} mm")
geo = geo + forms5 * float(os.environ.get("HERO_MATCH", "1.0"))
# (owner, 8 Dec 2026, his full desert picture: a lean face - the cheek falls in under the cheekbone toward the jaw's
# corner; on him it ran full and round from the cheekbone to the jaw. A soft hollow there, nothing on the bone above or the jaw's edge below.)
hollow = -0.0013 * G(Hh + 0.046, 0.011) * G(aa - 0.050, 0.011) * fw
print(f"[hero head] the hollow under his cheekbones: to {hollow.min() * 1000:.2f} mm")
geo = geo + hollow * float(os.environ.get("HERO_HOLLOW", "1.0"))
# (owner, 8 Dec 2026, his full desert picture: full lips - the upper with its bow, the lower rounder and deeper - on him
# they lay flat in the face; and the corner of his jaw square under the ear, where his ran round. Lips forward a
# millimetre or so, nothing at their corners; the jaw's corner out to the side, nothing on the chin or under the ear.)
lipx = G(A - ma, 0.015)
lips = (0.0009 * G(Hh - (mh + 0.0030), 0.0028) + 0.0013 * G(Hh - (mh - 0.0045), 0.0032)) * lipx * fw
jawc = 0.0011 * G(Hh + 0.090, 0.011) * G(aa - 0.058, 0.010) * sstep(0.25, 0.65, np.abs(NL)) * ok
print(f"[hero head] lips forward to {lips.max() * 1000:.2f} mm, the corner of the jaw out to {jawc.max() * 1000:.2f} mm")
geo = geo + lips * float(os.environ.get("HERO_LIPS", "1.0")) + jawc * float(os.environ.get("HERO_JAWC", "1.0"))
geo = geo + (forms * 1.85 + forms2 + 0.5 * forms4) * float(os.environ.get("HERO_FORMS", "1.0"))          # (the bone under his face a quarter stronger, the folds of his age half again: at 1.5 he still read as a boy in the game)
# his hair lies closer to his head (owner's pictures: a short cut, 1-2 cm on top; the scan's hair stood up as a tall block
# with a quiff over his forehead): the top taken in, from nothing at the hairline, most at the front
# (owner, Dec 2026, his two new photographs: the top is fuller than that - dense, standing a little, the sides faded
# short. Taken in by nothing now, and the top raised a little instead, most over the crown's front.)
# (owner, 8 Dec 2026, his desert picture: a short neat cut. Measured from between his eyes the top of his head stands
# 118 mm high, a man's skull and 1.5-2 cm of hair - not too tall; but the front of the hair rose straight up from the
# hairline to 104 mm right over his eyes, a wall with a flat top: the quiff. The lift is taken off and that front
# corner rounded back toward the skull, most at the corner, nothing at the hairline or over the crown.)
geo = geo - float(os.environ.get("HERO_HAIRROUND", "0.0110")) * sstep(-0.050, -0.005, D) * sstep(hlF0 + 0.012, hlF0 + 0.040, Hh) * hw * ok
geo = geo + float(os.environ.get("HERO_HAIRLIFT", "0.0")) * sstep(hlF0 + 0.004, hlF0 + 0.030, Hh) * sstep(-0.10, -0.02, D) * hw * ok
geo = geo - float(os.environ.get("HERO_HAIRDROP", "0.0")) * sstep(hlF0 + 0.002, hlF0 + 0.030, Hh) * (0.65 + 0.35 * sstep(-0.09, 0.0, D)) * ok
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
HT, HB = -0.084, -0.165; rT, rB = ring(HT), ring(HB)
cen = (bins[:-1] + bins[1:]) / 2                                   # (between the directions' middles, not in steps: the steps drew as pleats down his neck)
tt = np.clip((HT - Hh) / (HT - HB), 0, 1); want = np.interp(th, cen, rT, period=2 * np.pi) * (1 - tt) + np.interp(th, cen, rB, period=2 * np.pi) * tt
# (owner, 7 Dec 2026: "draw and sculpt his neck even and matched on both sides"): between the two rings his neck is the
# same on his left as on his right - each ring's outline averaged with its own mirror image about the neck's axis -
# most in the middle of its length, easing to the scan's own outline at the jaw above and at the collar below.
rTs, rBs = 0.5 * (rT + rT[::-1]), 0.5 * (rB + rB[::-1])
want_s = np.interp(th, cen, rTs, period=2 * np.pi) * (1 - tt) + np.interp(th, cen, rBs, period=2 * np.pi) * tt
sy = sstep(0.0, 0.30, tt) * sstep(1.0, 0.80, tt)
print(f"[hero head] his neck's two sides differed by up to {np.abs(rT - rT[::-1])[np.abs(cen) < 2.0].max() * 1000:.1f} mm at the jaw ring and {np.abs(rB - rB[::-1])[np.abs(cen) < 2.0].max() * 1000:.1f} mm at the collar ring")
want = want * (1 - sy) + want_s * sy
lump = np.clip(rr - want, -0.008, 0.022) * sstep(2.10, 1.60, np.abs(th)) * ok * sstep(HT, HT - 0.022, Hh) * (Hh > HB)        # (eased in over 22 mm under the upper ring - begun at the ring itself it left a step there, level, with an upright end each side: the line across his nape that outlived every other cure) (owner, 7 Dec 2026: "a bump on the nape - level the back of his neck": the whole back of it now lies on the straight run between the two rings, hollows filled as well as lumps taken off; 5 mm of the lump had been left)
#       # (no easing out at the bottom: the collar's lower rim is the last of it, and under it the sewn neck is already on the line)
lump = blur(lump, 0.004 / pxm / K)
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
geo = geo * (1 - 0.9 * neckz)
# simple muscles, polished, not overdone (same request): the one from behind each ear forward and down to the pit of his
# throat, a millimetre proud and 2 cm wide, and the two that run down the back of his neck with the shallow groove of
# his spine between them. The same on both sides.
xb = th * 0.058
neckm = (0.00045 * along(1.15, -0.070, 2.60, -0.160, 0.0150)
         + (0.0005 * G(np.abs(xb) - 0.022, 0.014) - 0.0003 * G(xb, 0.008)) * sstep(-0.090, -0.104, Hh) * sstep(-0.166, -0.150, Hh) * sstep(1.3, 0.9, np.abs(th)) * ok)
geo = geo + neckm
geo = np.where(ok, geo, 0)[fi[0], fi[1]].astype(np.float32)
print(f"[hero head] the lump on the back of his neck: taken in by up to {lump.max() * 1000:.1f} mm (neck axis a {Ac * 1000:+.0f} d {Dc * 1000:+.0f} mm)")
hole = sstep(-0.090, -0.115, D) * sstep(-0.095, -0.110, Hh)
relax = (np.maximum.reduce([hole * sstep(-0.150, -0.165, Hh), 0.25 * hole, 0.40 * neckz, 0.40 * neckall, 0.80 * neckall * sstep(-0.060, -0.040, D), 0.80 * sstep(-0.058, -0.074, Hh) * sstep(-0.045, -0.065, D) * (1 - earm)]) * ok)[fi[0], fi[1]]        # (the front of his neck most: its lumps shaded grey under the lamps. Only his neck: eased, his ears and then his face and nose broke into shards - tried twice, 7 Dec 2026)
#        # (a quarter where his neck shows: enough to take out what is finer than a muscle, not the muscles)
#      # where the mesh is then eased smooth: the scan's closed hole under its collar (a fan of long thin triangles: pleats, a ledge and a spur)
# (owner, 7 Dec 2026: "the edge of the shade down the side of the bridge of his nose is still there". The ridge of his
# nose is a crease in the scan, so the lamp's shade ends on it at a line. Where this channel is below zero the mesh
# is not moved: only its normals are eased, each towards its neighbours' - the shade then turns over a few millimetres.)
nsoft = np.maximum(0.34 * sstep(0.026, 0.016, aa_) * sstep(0.022, 0.012, Hh) * sstep(tipH - 0.014, tipH - 0.006, Hh) * (D > -0.010),
                   0.07 * sstep(-0.040, -0.020, D) * sstep(-0.095, -0.080, Hh)) * (1 - np.clip(eyes_w * 2, 0, 1)) * (1 - earm) * ok
nsoft = nsoft[fi[0], fi[1]]
# (same day, the face drawn outside the game from the mesh alone: the scan's head is 3433 triangles, his nose a prism of
# a dozen flat faces - no lamp or texture makes that a living face. Easing it was tried twice and "shattered" it; the
# level lines on his nape showed why - eased points slid along the skin and took the picture with them. They no longer
# slide, so the face is eased too: lightly, his nose more, his eyes and ears not at all.)
fsoft = np.maximum(0.26 * sstep(0.028, 0.018, aa_) * sstep(0.024, 0.014, Hh) * sstep(tipH - 0.016, tipH - 0.008, Hh) * (D > -0.010),
                   0.12 * sstep(-0.045, -0.025, D) * sstep(-0.100, -0.085, Hh)) * (1 - np.clip(blur(eyes_w, 3) * 3, 0, 1)) * (1 - earm) * (1 - 0.5 * np.clip(lipm, 0, 1)) * ok
fsoft = float(os.environ.get("HERO_FSOFT", "1")) * fsoft[fi[0], fi[1]]
relax = np.where(relax > 0.004, relax, np.where(fsoft > 0.004, fsoft, -nsoft))
np.dstack([geo, np.where(ok[..., None], vec, 0)[fi[0], fi[1]], relax]).astype(np.float32).tofile(os.path.join(os.path.dirname(MAP), "sculpt.bin"))      # height along the normal, then a move in x y z
print(f"[hero head] sculpt for the mesh: {geo.min() * 1000:.2f} to {geo.max() * 1000:.2f} mm (x{GEO})")
px = float(np.median(np.linalg.norm(np.diff(P, axis=1), axis=-1)[ok[:, 1:] & ok[:, :-1]]))          # metres per texel
gx = ndimage.sobel(hgt, axis=1) / 8 / px; gy = ndimage.sobel(hgt, axis=0) / 8 / px
inner = ndimage.binary_erosion(ok, iterations=int(2 * K))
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
        o = np.where((hole & (ndimage.distance_transform_edt(hole) < 2.5 * K))[..., None], o2, o)
        Image.fromarray((o * 255).astype(np.uint8)).save(f"{PREV}/{name}")
    for nm, img in (("new", col), ("old", base)):
        splat(img, ok & (NF > 0.12), -A, Hh, (-0.10, 0.10), (-0.13, 0.11), f"face_{nm}.png")
        splat(img, ok & (NL > 0.12), D, Hh, (-0.20, 0.07), (-0.16, 0.11), f"side_{nm}.png")
        splat(img, ok & (NU > 0.12), -A, D, (-0.11, 0.11), (-0.19, 0.07), f"top_{nm}.png")
        splat(img, ok & (NF < -0.12), A, Hh, (-0.12, 0.12), (-0.20, 0.10), f"back_{nm}.png")
