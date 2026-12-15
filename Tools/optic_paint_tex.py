# (15 Dec 2026, owner: "the optic in the same paint as the gun's top rail") the optics' sheets are black anodising - a tint
# on them stays black. Here each optic's base sheet is turned into a neutral one: its light and shade (engraving, wear, the
# darker rubber of an eyecup) kept as a factor round its body's median, stored so that the median reads 0.5 (the project
# draws in gamma space: texture times colour, as stored); the game sets the material's colour to twice the rail's (GunOptics.PaintOpticsLikeRail), and the body comes out in the
# rail's own paint with the optic's own detail on it. 1024 square: the optic is a hand's width on screen.
import os, sys
import numpy as np
from PIL import Image
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Benghazi", "Resources", "Weapons", "Optics")
for key in sys.argv[1:] or ["optic_holo", "optic_reddot", "optic_sniper"]:
    im = np.asarray(Image.open(os.path.join(D, key + "_base.png")).convert("RGB").resize((1024, 1024), Image.Resampling.LANCZOS), np.float32) / 255.0
    lum = im @ np.array([0.299, 0.587, 0.114], np.float32)
    used = im.max(axis=2) > 0.02; med = float(np.median(lum[used]))
    d = np.clip(lum / max(med, 1e-4), 0.35, 1.6)
    out = 0.5 * d
    Image.fromarray(np.clip(out * 255 + 0.5, 0, 255).astype(np.uint8), mode="L").convert("RGB").save(os.path.join(D, key + "_paint.png"))
    print(f"{key}: median {med:.4f}, detail {np.percentile(d[used], 5):.2f}-{np.percentile(d[used], 95):.2f}")
