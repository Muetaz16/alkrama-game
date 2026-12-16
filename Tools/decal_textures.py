"""Draws the decal textures (graphics roadmap, 15 Dec 2026) into Assets/Resources/Decals:
  bullet_hole_{base,normal}.png   512 px: a dark crater with a broken rim, a ring of chipped plaster lighter than the wall
                                  round it, radial cracks; alpha falls off over the chipped ring
  soot_{base}.png                 512 px: a blast scorch - a sooty core, broken streaky edge, radial spray
Run: python Tools/decal_textures.py"""
import numpy as np
from PIL import Image
from scipy import ndimage as nd
rng = np.random.default_rng(7)
OUT = "Assets/Resources/Decals/"
S = 512
y, x = np.mgrid[0:S, 0:S].astype(np.float32)
cx = cy = (S - 1) / 2
r = np.hypot(x - cx, y - cy) / (S / 2)          # 0 centre .. 1 edge
a = np.arctan2(y - cy, x - cx)


def noise(scale, octaves=4, seed=0):
    g = np.random.default_rng(seed)
    out = np.zeros((S, S), np.float32); amp = 1.0; tot = 0
    for o in range(octaves):
        n = g.standard_normal((S, S)).astype(np.float32)
        out += nd.gaussian_filter(n, scale / (2 ** o)) * amp * (2 ** o) ** 0.5
        tot += amp; amp *= 0.5
    out /= tot; return (out - out.mean()) / (out.std() + 1e-6)


def save(arr, name, mode="RGBA"):
    Image.fromarray(np.clip(arr * 255 + 0.5, 0, 255).astype(np.uint8), mode).save(OUT + name)


# ---------------- bullet hole (the hole about 12 % of the sheet: on a 0.12 m projector a 15 mm hole)
wob = noise(10, 3, 1) * 0.06 + noise(3, 2, 2) * 0.02
hole_r = 0.12 + wob * 0.5
chip_r = 0.40 + noise(14, 3, 3) * 0.08
hole = 1 - np.clip((r - hole_r) / 0.02, 0, 1)                       # 1 inside the hole
chip = 1 - np.clip((r - chip_r) / 0.05, 0, 1)                        # 1 inside the chipped ring
# cracks: a few radial lines from the rim
cr = np.zeros((S, S), np.float32)
for k in range(7):
    ang = rng.uniform(-np.pi, np.pi); ln = rng.uniform(0.22, 0.46)
    d = np.abs(np.angle(np.exp(1j * (a - ang - 0.04 * noise(20, 2, 10 + k) * r)))) * r * (S / 2)
    cr = np.maximum(cr, np.clip(1 - d / 1.3, 0, 1) * np.clip((ln - r) / 0.08, 0, 1) * (r > hole_r))
depth = np.clip(1 - r / np.maximum(chip_r, 1e-3), 0, 1) ** 1.6     # the crater's slope
base = np.zeros((S, S, 4), np.float32)
plaster = 0.78 + 0.06 * noise(4, 3, 5)                                # the fresh plaster under the paint: lighter than a weathered wall
inner = 0.10 + 0.05 * noise(3, 2, 6)
lum = plaster * (1 - 0.35 * depth) * (1 - 0.5 * cr)
lum = lum * (1 - hole) + inner * hole
base[..., 0] = lum * 1.00; base[..., 1] = lum * 0.96; base[..., 2] = lum * 0.90
alpha = np.maximum(chip * (0.75 + 0.25 * noise(6, 2, 8).clip(-1, 1)), hole) + cr * 0.6
base[..., 3] = np.clip(alpha, 0, 1) * (r < 0.98)
save(base, "bullet_hole_base.png")
h = -depth * 0.8 - hole * 0.6 - cr * 0.15 + noise(2, 2, 9) * 0.03 * chip
gx = nd.sobel(h, 1) * 2.0; gy = nd.sobel(h, 0) * 2.0
nz = np.ones_like(h); nl = np.sqrt(gx * gx + gy * gy + nz)
nrm = np.stack([(-gx / nl) * 0.5 + 0.5, (gy / nl) * 0.5 + 0.5, (nz / nl) * 0.5 + 0.5, base[..., 3]], -1)
save(nrm, "bullet_hole_normal.png")

# ---------------- soot (a blast's scorch on a wall or the ground)
n1 = noise(40, 4, 21); n2 = noise(8, 3, 22)
streak = nd.gaussian_filter(np.abs(np.sin(a * 9 + noise(30, 2, 23) * 1.5)) ** 4, 3) * np.clip((r - 0.15) / 0.25, 0, 1)
reach = 0.55 + 0.18 * n1 + 0.10 * streak
core = np.clip(1 - r / np.maximum(reach, 0.1), 0, 1)
dens = np.clip(core ** 0.8 * (0.85 + 0.15 * n2) + 0.25 * streak * np.clip(1 - r, 0, 1) ** 2, 0, 1)
spray = (np.random.default_rng(24).random((S, S)) > 0.9965).astype(np.float32)
spray = nd.gaussian_filter(nd.binary_dilation(spray, iterations=1).astype(np.float32), 0.8) * np.clip(1.1 - r, 0, 1)
soot = np.zeros((S, S, 4), np.float32)
col = 0.05 + 0.06 * (1 - dens)
soot[..., 0] = col * 1.05; soot[..., 1] = col; soot[..., 2] = col * 0.92
soot[..., 3] = np.clip(dens * 0.92 + spray * 0.8, 0, 1) * (r < 0.99)
save(soot, "soot_base.png")
print("decal textures written")
