# The hero's skin close up (owner, Dec 2026: "pores and a skin shader in the game"): a small picture that repeats over his
# face - the skin's own fine relief, which the head's texture (0.4 mm a texel) is too coarse to hold: furrows a third of
# a millimetre apart in a net, a pore where they meet. It tiles without a seam, 14 mm of skin to a tile.
#   python Tools/hero_skin_detail.py <out dir>      ->  PlayerHead_DetailNormal.png, PlayerHead_DetailAlbedo.png
# The material (HeroHead.Bind) lays it over the head's own relief through the mask Tools/hero_head.py writes; its mip
# levels flatten it with distance, so it shows at arm's length and is gone across a room - no sandpaper far off.
import numpy as np, sys, os
from PIL import Image
from scipy import ndimage
OUT = sys.argv[1]; N = 512; C = 34; TILE = 0.014
rng = np.random.default_rng(7)
pts = (np.stack(np.meshgrid(np.arange(C), np.arange(C), indexing="ij"), -1) + rng.uniform(0.15, 0.85, (C, C, 2))) / C        # one point to a cell, in 0..1
yy, xx = np.meshgrid((np.arange(N) + 0.5) / N, (np.arange(N) + 0.5) / N, indexing="ij"); cy = (yy * C).astype(int); cx = (xx * C).astype(int)
f1 = np.full((N, N), 9.0); f2 = np.full((N, N), 9.0)
for dy in (-1, 0, 1):
    for dx in (-1, 0, 1):
        q = pts[(cy + dy) % C, (cx + dx) % C]
        ddy = q[..., 0] + np.floor_divide(cy + dy, C) - yy; ddx = q[..., 1] + np.floor_divide(cx + dx, C) - xx
        d = np.hypot(ddy, ddx) * C; f2 = np.where(d < f1, f1, np.minimum(f2, d)); f1 = np.minimum(f1, d)
edge = f2 - f1                                                       # 0 on the furrow between two cells
furrow = 1 - np.clip(edge / 0.22, 0, 1) ** 0.7                       # the net of fine lines
big = ndimage.gaussian_filter(rng.standard_normal((N, N)), 22, mode="wrap"); big /= np.abs(big).max()
pore = np.exp(-(f1 / 0.30) ** 2) * (rng.uniform(0, 1, (C, C))[cy, cx] > 0.45)                    # a pit in the middle of about half of them
h = -(0.55 * furrow + 0.45 * pore) * (0.75 + 0.25 * big)
h = ndimage.gaussian_filter(h, 0.7, mode="wrap")
gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2; gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / 2
k = np.tan(np.radians(15.0)) / np.quantile(np.hypot(gx, gy), 0.99); gx *= k; gy *= k        # its steepest slopes 15 degrees (at full strength)
nm = np.dstack([-gx, gy, np.ones_like(gx)]); nm /= np.linalg.norm(nm, axis=-1, keepdims=True)
os.makedirs(OUT, exist_ok=True)
Image.fromarray(((nm * 0.5 + 0.5) * 255).astype(np.uint8)).save(os.path.join(OUT, "PlayerHead_DetailNormal.png"))
alb = 0.5 + 0.045 * (h - h.mean()) / np.abs(h - h.mean()).max()           # (x2 over the skin's colour: the furrows a shade darker)
Image.fromarray((np.dstack([alb, alb, alb]) * 255).astype(np.uint8)).save(os.path.join(OUT, "PlayerHead_DetailAlbedo.png"))
print(f"[skin detail] {N} px to {TILE * 1000:.0f} mm: {C * C} cells {TILE / C * 1000:.2f} mm apart, {int((rng.uniform(0, 1, 4) > 2).sum())}; steepest {np.degrees(np.arctan(np.hypot(gx, gy).max())):.0f} deg; colour {alb.min():.3f} to {alb.max():.3f}")
