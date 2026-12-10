# Packs the frames of make_smoke_vfx.py into the 8 x 8 flipbooks Benghazi/VolumetricSmoke reads (Round 4 VFX).
#   python Tools/blender/pack_smoke_vfx.py <tiles_dir> <out_dir> [preview.png]
# smoke_billow_8x8_albedo_alpha.png  RGB: the light from the LEFT, from BELOW and from BEHIND (back light);  A: coverage
# smoke_billow_8x8_lightmap.png      RGB: the light from the RIGHT, from ABOVE and from the FRONT;           A: optical thickness
#   (the six directions of a "6-way" lit smoke; all linear. The shader weighs each channel by how the sun stands to the
#    particle's own right / up / view axes, and darkens the deep core by the thickness: there no sun gets through)
# fire_explosion_8x8.png             RGB: the fire's light (linear, scaled into 0..1; the shader gives it back its HDR)  A: coverage
# Each frame is put on black where it is not covered (no colour bleeding at the edges into the mip levels), and its edge pixels
# kept 3 px clear of the tile's border (mip levels of neighbouring frames do not touch).
import sys, os, glob
import numpy as np
from PIL import Image

src, dst = sys.argv[1], sys.argv[2]; prev = sys.argv[3] if len(sys.argv) > 3 else None
os.makedirs(dst, exist_ok=True)

def load(p):
    im = Image.open(p); a = np.asarray(im).astype(np.float32)
    return a / (65535.0 if a.max() > 255 else 255.0)

ZOOM = 1.5          # the volume fills about a third of a frame: blown up about its middle to use the texels

def zoom(f):
    t = f.shape[0]; out = np.zeros_like(f)
    for c in range(f.shape[2]):
        im = Image.fromarray(f[..., c].astype(np.float32), "F").resize((int(t * ZOOM), int(t * ZOOM)), Image.BICUBIC)
        a = np.asarray(im); o = (a.shape[0] - t) // 2; out[..., c] = a[o:o + t, o:o + t]
    return np.clip(out, 0, 1)

# the late, thinned puffs come out with straight sides: a soft round mask, its edge broken by noise, takes the corners off
rng = np.random.default_rng(7)
def rounded(frames):
    t = frames[0].shape[0]; yy, xx = np.mgrid[0:t, 0:t].astype(np.float32)
    ang = np.arctan2(yy - t / 2, xx - t / 2)
    wob = sum(rng.uniform(0.02, 0.06) * np.cos(k * ang + rng.uniform(0, 6.3)) for k in (3, 5, 7, 11))
    out = []
    for f in frames:
        a = f[..., 3]; w = a.sum() + 1e-6
        cy, cx = (yy * a).sum() / w, (xx * a).sum() / w
        r = np.sqrt((a > 0.3).sum() / np.pi) + 1e-3
        d = np.sqrt((yy - cy) ** 2 + (xx - cx) ** 2) / r * (1 + wob)
        m = np.clip((1.12 - d) / 0.42, 0, 1); m = m * m * (3 - 2 * m)
        g = f.copy(); g[..., 3] *= m; g[..., :3] *= m[..., None]; out.append(g)
    return out

def atlas(frames, fn):
    t = frames[0].shape[0]; out = np.zeros((t * 8, t * 8, 4), np.float32)
    for i, f in enumerate(frames):
        r, c = divmod(i, 8); f = fn(f)
        m = 3; f[:m] = 0; f[-m:] = 0; f[:, :m] = 0; f[:, -m:] = 0
        out[r * t:(r + 1) * t, c * t:(c + 1) * t] = f
    return out

def save(a, p, bits16=False):
    a = np.clip(a, 0, 1)
    Image.fromarray((a * 255 + 0.5).astype(np.uint8), "RGBA").save(p, optimize=True)
    print("wrote", p, a.shape)

pos = [load(p) for p in sorted(glob.glob(os.path.join(src, "lit_pos_*.png")))]
neg = [load(p) for p in sorted(glob.glob(os.path.join(src, "lit_neg_*.png")))]
fire = [load(p) for p in sorted(glob.glob(os.path.join(src, "fire_*.png")))]
assert len(pos) == len(neg) == len(fire) == 64, (len(pos), len(neg), len(fire))
pos = [zoom(f) for f in pos]; neg = [zoom(f) for f in neg]; fire = [zoom(f) for f in fire]
# the same mask on both halves of the smoke (they are the same volume, lit two ways)
mp = rounded(pos)
neg = [np.concatenate([n[..., :3] * (m[..., 3:4] / np.maximum(p[..., 3:4], 1e-4)).clip(0, 1), m[..., 3:4]], -1) for n, p, m in zip(neg, pos, mp)]
pos = mp; fire = rounded(fire)

# one scale for all the lit channels (the same sun everywhere): the brightest 0.5 % of covered pixels at 1
lit = np.concatenate([np.concatenate([f[..., :3][f[..., 3] > 0.05] for f in pos]), np.concatenate([f[..., :3][f[..., 3] > 0.05] for f in neg])])
k = 1.0 / max(1e-4, np.percentile(lit, 99.5))
print("lit scale", k)

def lit_frame(f):
    g = f.copy(); g[..., :3] = np.clip(g[..., :3] * k, 0, 1) * (g[..., 3:4] > 0.004); return g

def thick(f):
    g = lit_frame(f); a = np.clip(f[..., 3], 0, 0.999)
    # optical depth -ln(1 - alpha), 0..~5, laid into 0..1 (soft: a smoke whose alpha is 0.99 has depth 4.6)
    g[..., 3] = np.clip(-np.log(1 - a) / 4.6, 0, 1); return g

save(atlas(neg, lambda f: (lambda g: (g.__setitem__((Ellipsis, 3), f[..., 3]), g)[1])(lit_frame(f))), os.path.join(dst, "smoke_billow_8x8_albedo_alpha.png"))
save(atlas(pos, thick), os.path.join(dst, "smoke_billow_8x8_lightmap.png"))

fl = np.concatenate([f[..., :3][f[..., 3] > 0.05] for f in fire]); kf = 1.0 / max(1e-4, np.percentile(fl, 99.7)); print("fire scale", kf)
save(atlas(fire, lambda f: (lambda g: (g.__setitem__((Ellipsis, slice(0, 3)), np.clip(f[..., :3] * kf, 0, 1)), g)[1])(f.copy())), os.path.join(dst, "fire_explosion_8x8.png"))
with open(os.path.join(dst, "vfx_scales.txt"), "w") as fh: fh.write(f"lit {k:.4f}\nfire {kf:.4f}\n")

if prev:
    # what it looks like: frames 0, 9, 18 ... 63 of the smoke lit from the upper right as dark smoke would be, and the fire
    sel = [0, 9, 18, 27, 36, 45, 54, 63]; t = pos[0].shape[0]; tf = fire[0].shape[0]
    sheet = np.zeros((t * 2, t * 8, 3), np.float32) + 0.55
    for j, i in enumerate(sel):
        p, n = lit_frame(pos[i]), lit_frame(neg[i]); a = pos[i][..., 3:4]
        light = 0.65 * p[..., 0:1] * 0 + 0.7 * p[..., 0:1] + 0.6 * p[..., 1:2] + 0.15 * n[..., 2:3]
        col = np.clip(0.06 + light * np.array([1.0, 0.8, 0.55]) * 0.5, 0, 1)
        sheet[:t, j * t:(j + 1) * t] = sheet[:t, j * t:(j + 1) * t] * (1 - a) + col * a
        f = fire[i]; fr = np.asarray(Image.fromarray((np.clip(f[..., :3] * kf, 0, 1) * 255).astype(np.uint8)).resize((t, t))).astype(np.float32) / 255
        fa = np.asarray(Image.fromarray((f[..., 3] * 255).astype(np.uint8)).resize((t, t))).astype(np.float32)[..., None] / 255
        sheet[t:, j * t:(j + 1) * t] = 0.1 * (1 - fa) + fr * fa + 0.1 * fa * 0
    Image.fromarray((np.clip(sheet, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)).save(prev); print("preview", prev)
