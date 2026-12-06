# The hero's hair (owner, Dec 2026): natural chestnut with a little grey, in place of the scan's dark grey - painted on
# the head's own texture (Characters/Player/PlayerBody_Albedo.png), nothing else touched.
#   blender -b --factory-startup -P Tools/blender/hero_hair.py -- <PlayerBody.glb> <albedo in> <albedo out> <mask preview>
# Which texels are hair: those of the head (above the collar) whose place on the head is above the hairline - high at
# the forehead, lower at the temples and over the ears, lowest at the nape - AND whose colour is hair, not skin (hair
# is grey and unsaturated; the forehead, ears and neck are warm). Face, ears, stubble and neck keep their colours.
# The new colour keeps the scan's light and dark (each texel's brightness against the hair's average), so the cut,
# the parting and the shading stay; about one strand in nine is grey, more at the temples, as at forty.
# Second pass (owner, Dec 2026: "the hair reads as a painted cap"): the strands are drawn in 3D, not per texel - a fine
# grain across the way the hair lies (combed forward and down from the crown) and long along it, the same on both sides
# of every UV seam; the grey hairs are short strands of that grain, ash not white (single bright texels read as
# specks); the hairline thins out hair by hair instead of a soft band; the scan's white scratches are taken out first.
import bpy, sys, math, numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
GLB, SRC, OUT, MASK = a[:4]
CHESTNUT = np.array([0.215, 0.152, 0.112])     # natural chestnut, a dark one (sRGB 0..1): the hair's average after
GREY = np.array([0.43, 0.42, 0.405])            # the grey hairs: ash, about the hair's own light, so they read as grey and not as specks
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=GLB)
o = [x for x in bpy.data.objects if x.type == "MESH"][0]
me = o.data; mw = o.matrix_world
img = bpy.data.images.load(SRC); W, H = img.size
px = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[:, :, :3]          # bottom row first

P = np.array([mw @ v.co for v in me.vertices]); top = P[:, 2].max()
head = P[P[:, 2] > top - 0.24]; cx, cy = np.median(head[:, 0]), np.median(head[:, 1])
front = -1.0                                     # the face looks down -Y (glTF import: +Y up -> Blender -Y forward)
def hairline(x, y):
    # angle round the head from the face (0) to the nape (pi): the hairline drops from the forehead to the nape
    ang = np.arccos(np.clip(((y - cy) * front) / np.maximum(1e-6, np.hypot(x - cx, y - cy)), -1, 1))
    t = ang / math.pi
    return top - 0.085 - 0.10 * np.clip((t - 0.15) / 0.55, 0, 1) - 0.05 * np.clip((t - 0.7) / 0.3, 0, 1)

uvl = me.uv_layers.active.data
deep = np.zeros((H, W), np.float32)              # well inside the hair (2.5 cm above the hairline): hair whatever the scan's colour
PX = np.zeros((H, W, 3), np.float32)              # each hair texel's place on the head, for the strands
mask = np.zeros((H, W), np.float32); temple = np.zeros((H, W), np.float32); nape = np.zeros((H, W), np.float32)
n = 0
for poly in me.polygons:
    vs = [P[i] for i in poly.vertices]
    if max(v[2] for v in vs) < top - 0.30: continue
    uv = np.array([uvl[li].uv[:] for li in poly.loop_indices]) * [W, H]
    for k in range(1, len(vs) - 1):
        tri = np.array([uv[0], uv[k], uv[k + 1]]); pos = np.array([vs[0], vs[k], vs[k + 1]])
        x0, y0 = np.floor(tri.min(0)).astype(int); x1, y1 = np.ceil(tri.max(0)).astype(int)
        x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, W - 1), min(y1, H - 1)
        if x1 < x0 or y1 < y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        d = (tri[1, 1] - tri[2, 1]) * (tri[0, 0] - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (tri[0, 1] - tri[2, 1])
        if abs(d) < 1e-9: continue
        l0 = ((tri[1, 1] - tri[2, 1]) * (gx - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (gy - tri[2, 1])) / d
        l1 = ((tri[2, 1] - tri[0, 1]) * (gx - tri[2, 0]) + (tri[0, 0] - tri[2, 0]) * (gy - tri[2, 1])) / d
        l2 = 1 - l0 - l1; inside = (l0 >= -0.01) & (l1 >= -0.01) & (l2 >= -0.01)
        if not inside.any(): continue
        X = l0 * pos[0, 0] + l1 * pos[1, 0] + l2 * pos[2, 0]; Y = l0 * pos[0, 1] + l1 * pos[1, 1] + l2 * pos[2, 1]; Z = l0 * pos[0, 2] + l1 * pos[1, 2] + l2 * pos[2, 2]
        hl = hairline(X, Y)
        geo = np.clip((Z - hl) / 0.015 + 0.5, 0, 1) * inside                    # 1.5 cm over which the hair thins out (by strand, below)
        dsub = deep[y0:y1 + 1, x0:x1 + 1]; np.maximum(dsub, np.clip((Z - hl - 0.025) / 0.01, 0, 1) * np.clip((Z - (top - 0.10)) / 0.01, 0, 1) * inside, out=dsub)   # the top only: the ears stand above the side hairline
        psub = PX[y0:y1 + 1, x0:x1 + 1]; w = inside > 0
        psub[..., 0][w] = X[w]; psub[..., 1][w] = Y[w]; psub[..., 2][w] = Z[w]
        sub = mask[y0:y1 + 1, x0:x1 + 1]; np.maximum(sub, geo, out=sub)
        side = np.abs(X - cx) / 0.08 * np.clip(((Y - cy) * front) / 0.05 + 1, 0, 1)    # the temples: out to the side, towards the face
        tsub = temple[y0:y1 + 1, x0:x1 + 1]; np.maximum(tsub, np.clip(side - 0.6, 0, 1) * inside, out=tsub)
        # the middle of the nape, above the hairline: hair whatever the scan's colour (it had light skin-coloured faces there)
        bk = np.clip(((Y - cy) * -front - 0.03) / 0.02, 0, 1) * np.clip((0.065 - np.abs(X - cx)) / 0.02, 0, 1) * (Z > hl + 0.01) * inside
        bsub = nape[y0:y1 + 1, x0:x1 + 1]; np.maximum(bsub, bk, out=bsub)
        n += 1
# every texel any triangle of him uses (the gaps between UV islands are padding nobody draws)
used = np.zeros((H, W), bool)
for poly in me.polygons:
    uv = np.array([uvl[li].uv[:] for li in poly.loop_indices]) * [W, H]
    for k in range(1, len(uv) - 1):
        tri = np.array([uv[0], uv[k], uv[k + 1]]); a0, b0 = np.floor(tri.min(0)).astype(int); a1, b1 = np.ceil(tri.max(0)).astype(int)
        a0, b0 = max(a0, 0), max(b0, 0); a1, b1 = min(a1, W - 1), min(b1, H - 1)
        if a1 < a0 or b1 < b0: continue
        gx, gy = np.meshgrid(np.arange(a0, a1 + 1) + 0.5, np.arange(b0, b1 + 1) + 0.5)
        d = (tri[1, 1] - tri[2, 1]) * (tri[0, 0] - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (tri[0, 1] - tri[2, 1])
        if abs(d) < 1e-9: continue
        l0 = ((tri[1, 1] - tri[2, 1]) * (gx - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (gy - tri[2, 1])) / d
        l1 = ((tri[2, 1] - tri[0, 1]) * (gx - tri[2, 0]) + (tri[0, 0] - tri[2, 0]) * (gy - tri[2, 1])) / d
        used[b0:b1 + 1, a0:a1 + 1] |= (l0 >= -0.01) & (l1 >= -0.01) & (1 - l0 - l1 >= -0.01)
print(f"[hair] {n} head triangles rasterised; texels above the hairline {int((mask > 0.5).sum())}")

# hair by colour: unsaturated and not skin-warm
r, g, b = px[..., 0], px[..., 1], px[..., 2]
mx = px.max(-1); mn = px.min(-1); sat = (mx - mn) / np.maximum(mx, 1e-4); lum = 0.3 * r + 0.59 * g + 0.11 * b
warm = np.clip((r - b) / np.maximum(mx, 1e-4) * 3.0 - 0.6, 0, 1)                    # skin: red well over blue
hairc = np.maximum(np.maximum(np.clip(1.0 - warm, 0, 1), nape), deep)   # deep: the scan's pale crescents in the scalp read as white scratches                                        # bright unsaturated texels above the hairline too (the scan's pale holes at the nape)
m = mask * hairc
print(f"[hair] nape middle texels {int((nape > 0.5).sum())}, of them skin-coloured before {int(((nape > 0.5) & (warm > 0.5)).sum())}")
sel = m > 0.5
print(f"[hair] hair texels {int(sel.sum())} ({sel.sum() / max(1, (mask > 0.5).sum()) * 100:.0f}% of those above the hairline); their mean brightness {lum[sel].mean() if sel.any() else 0:.3f}")
# the scan's white scratches over the scalp: a texel much lighter than its neighbours is taken down to their median
lp = np.pad(lum.astype(np.float32), 1, mode="edge")
lum_med = np.median(np.lib.stride_tricks.sliding_window_view(lp, (3, 3)).reshape(H, W, 9), axis=-1)   # Blender has no scipy
lum = np.where(lum > lum_med * 1.25, lum_med, lum)
mean = lum[sel].mean() if sel.any() else 0.3
rel = np.clip(lum / max(mean, 1e-3), 0.5, 1.25)[..., None]

# strands in 3D: a frame on the head at each texel - n out of the head, d the way the hair lies (away from the crown,
# so forward over the top and down over the sides and the nape), b across it
def vnoise(q):                                    # value noise in 3D, smooth, about 0..1
    i = np.floor(q).astype(np.int64); f = q - i; f = f * f * (3 - 2 * f)
    def h(dx, dy, dz):
        k = (i[..., 0] + dx) * 73856093 ^ (i[..., 1] + dy) * 19349663 ^ (i[..., 2] + dz) * 83492791
        k = (k ^ (k >> 13)) * 1274126177; return ((k ^ (k >> 16)) & 0xFFFF) / 65535.0
    x0 = h(0,0,0) * (1 - f[..., 0]) + h(1,0,0) * f[..., 0]; x1 = h(0,1,0) * (1 - f[..., 0]) + h(1,1,0) * f[..., 0]
    x2 = h(0,0,1) * (1 - f[..., 0]) + h(1,0,1) * f[..., 0]; x3 = h(0,1,1) * (1 - f[..., 0]) + h(1,1,1) * f[..., 0]
    y0 = x0 * (1 - f[..., 1]) + x1 * f[..., 1]; y1 = x2 * (1 - f[..., 1]) + x3 * f[..., 1]
    return y0 * (1 - f[..., 2]) + y1 * f[..., 2]
hz = np.nonzero(mask > 0.01)
p3 = PX[hz].astype(np.float64)
crown = np.array([cx, cy - front * 0.06, top - 0.03])                  # the crown: back of the top of the head
c3 = np.array([cx, cy, top - 0.11])
nrm = p3 - c3; nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-6)
dv = p3 - crown; dv -= (dv * nrm).sum(1, keepdims=True) * nrm
dv /= np.maximum(np.linalg.norm(dv, axis=1, keepdims=True), 1e-6)
bv = np.cross(nrm, dv)
loc = np.stack([(p3 * bv).sum(1) / 0.0011, (p3 * dv).sum(1) / 0.012, (p3 * nrm).sum(1) / 0.0011], -1)
grain = 0.6 * vnoise(loc) + 0.4 * vnoise(loc * [2.1, 1.7, 2.1] + 17.0)          # 0..1: across the strands fine, along them long
clump = vnoise(p3 / 0.006 + 41.0)                                              # where strands bunch, a few mm
def ranked(v):                                     # value noise bunches round a half: spread it evenly over 0..1
    r_ = np.empty(len(v)); r_[np.argsort(v)] = np.linspace(0, 1, len(v)); return r_
grain = ranked(grain)
S = np.zeros((H, W), np.float32); S[hz] = grain
C = np.zeros((H, W), np.float32); C[hz] = clump
G = np.zeros((H, W), np.float32); G[hz] = ranked(vnoise(loc * [1.0, 0.6, 1.0] + 101.0))   # which strands are grey
# the hairline by strand: at the edge only the strands whose grain is high are there, so it thins hair by hair
# (only across the 1.5 cm band of the hairline itself - the colour test stays soft, as before - and blended, not
# dithered: at 2-3 mm a texel, hard single texels read as dots)
dens = np.clip((mask - (1 - S)) / 0.35 + 0.5, 0, 1)
m = np.where(mask >= 0.999, m, m * dens)
strand = (0.82 + 0.36 * S * (0.7 + 0.6 * C))[..., None]                            # light and dark strands
# the grey: at 2-3 mm a texel a single grey hair cannot be drawn, so it is a share of grey mixed into every texel -
# about one hair in twelve, a quarter at the temples - with the strand grain moving it a little (no dots)
greyp = 0.08 + 0.17 * temple
grey = np.clip(greyp * (0.75 + 0.5 * G), 0, 0.35)[..., None]
tint = CHESTNUT * rel * strand
lumv = lum[..., None]
tint = tint * 0.85 + lumv * 0.15 * (CHESTNUT / CHESTNUT.mean())       # some of the scan's own tone kept: hair, not paint
new = tint * (1 - grey) + GREY * np.clip(rel, 0.7, 1.2) * strand * grey
print(f"[hair] strands: grey mixed in {float(grey[..., 0][m > 0.5].mean() * 100):.1f}% on average, deep scalp forced to hair {int(((deep > 0.5) & (warm > 0.5)).sum())} texels; scratches taken down {int(((lum_med * 1.25 < 0.3 * r + 0.59 * g + 0.11 * b) & (m > 0.5)).sum())}")
out = px * (1 - m[..., None]) + np.clip(new, 0, 1) * m[..., None]
# the padding round the hair's islands takes the hair's colour (it was the scan's pale grey, and the texture's
# filtering bled it into thin white lines along the seams over his scalp)
hm = (m > 0.5).astype(np.float32); acc = out * hm[..., None]; filled = 0
for it in range(6):
    sh = lambda a, dy, dx: np.roll(np.roll(a, dy, 0), dx, 1)
    nsum = sum(sh(acc, dy, dx) for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)))
    ncnt = sum(sh(hm, dy, dx) for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)))
    grow = (ncnt > 0) & (hm == 0) & ~used
    acc[grow] = nsum[grow] / ncnt[grow][:, None]; hm[grow] = 1; out[grow] = acc[grow]; filled += int(grow.sum())
print(f"[hair] padding round the hair filled: {filled} texels")
full = np.concatenate([out, np.ones((H, W, 1), np.float32)], -1)
img.pixels[:] = full.ravel(); img.filepath_raw = OUT; img.file_format = "PNG"; img.save()
mk = bpy.data.images.new("mask", W, H); mk.pixels[:] = np.concatenate([np.repeat(m[..., None], 3, -1), np.ones((H, W, 1), np.float32)], -1).ravel()
mk.filepath_raw = MASK; mk.file_format = "PNG"; mk.save()
print("[hair] written", OUT)
