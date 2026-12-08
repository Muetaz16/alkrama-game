# SUPERSEDED (8 Dec 2026) by Tools/hero_hands.py, which paints the hands from their positions (nails, creases, the sleeve's cuff) - do not run this after it.
# His hands bare (owner, Dec 2026: his picture of the uniform - no gloves). The gloves are the soldier model's own hands,
# one piece with the sleeves; a new hand is not made here. Their texels on the kit sheet (1002) of every outfit are
# painted his skin instead of the glove's leather, shaded only by the glove's large-scale light and dark (the palm, the
# back, the fingers' sides) - the seams, knuckle pads and stitching are not carried over - and the shared kit normal
# map is smoothed there, so the leather's grain and seams do not catch the light.
#   python Tools/hero_bare_hands.py <raster dir from Tools/blender/hero_uniform_raster.py>
# Run after Tools/hero_uniform.py and Tools/uniform_clean.py (they paint the gloves); it reads the glove's shading from
# the model's own texture, so the colour comes out the same when it is run again (the normal map is smoothed a little
# further each time: run Tools/uniform_clean.py first to start it afresh).
import sys, numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage
RAS = sys.argv[1]; TEX = "Assets/Benghazi/Characters/Soldier/Textures/"; OUT = "Assets/Benghazi/Resources/Uniform/"
GLOVE = 1
SKIN = np.array([0.841, 0.698, 0.627], np.float32)      # his face's colour (Tools/hero_head.py)
lab = np.load(f"{RAS}/lab_1.npy")[::-1]; pos = np.load(f"{RAS}/pos_1.npy")[::-1]      # (image rows: top = v 1)
gl = (lab == GLOVE)
N = 2048
m = ndimage.binary_dilation(np.asarray(Image.fromarray((gl * 255).astype(np.uint8)).resize((N, N), Image.NEAREST)) > 127, iterations=3)          # (a few texels past the edge: no tan line round the hand where the GPU filters)
soft = np.asarray(Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.5))).astype(np.float32)[..., None] / 255
orig = np.asarray(Image.open(TEX + "Ch15_1002_Diffuse.png").convert("L").resize((N, N), Image.LANCZOS)).astype(np.float32) / 255
lo = ndimage.gaussian_filter(np.where(m, orig, 0), 10) / np.maximum(ndimage.gaussian_filter(m.astype(np.float32), 10), 1e-3)
ref = np.median(lo[m]); shade = np.clip(lo / max(ref, 1e-3), 0.70, 1.12) ** 0.7
# the skin's own grain and the knuckles a touch redder: a hand, not a painted glove
grain = 1 + 0.035 * (ndimage.gaussian_filter(np.random.default_rng(7).random((N, N)).astype(np.float32), 1.2) - 0.5) * 6
skin = SKIN[None, None, :] * (shade * grain)[..., None]
for stem in ("hero", "wood", "desert_c", "urban"):
    path = OUT + f"{stem}_1002.png"
    try: img = np.asarray(Image.open(path).convert("RGB").resize((N, N), Image.LANCZOS)).astype(np.float32) / 255
    except FileNotFoundError: continue
    out = img * (1 - soft) + skin * soft
    Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).save(path); print(f"[bare hands] {path}: {int(m.sum())} texels of glove painted skin")
nm = np.asarray(Image.open(OUT + "clean_1002_normal.png").convert("RGB").resize((N, N), Image.LANCZOS)).astype(np.float32) / 255
smooth = np.dstack([ndimage.gaussian_filter(nm[..., k], 6) for k in range(3)])
smooth = smooth * 0.85 + np.array([0.5, 0.5, 1.0], np.float32) * 0.15          # (gentler still: skin is not leather)
n2 = nm * (1 - soft) + smooth * soft
Image.fromarray((np.clip(n2, 0, 1) * 255).astype(np.uint8)).save(OUT + "clean_1002_normal.png"); print("[bare hands] clean_1002_normal.png: smoothed on the hands")
