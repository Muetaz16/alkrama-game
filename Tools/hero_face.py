# The hero's face (owner, Dec 2026, with his photos: front, side, arms out). The scan's texture has the light of the
# room it was taken in painted into it - dark sockets, a dark underside to the jaw and nose, a red cast, pink nose -
# and under the game's own sun that reads twice, as a flat dark mask. This takes the painted light out of his skin,
# gives it back the colour of his skin in the photos (warm olive, not red), and puts his dark brown eyes where the
# scan left a pale grey-green smudge. His stubble keeps its grain; his hair (Tools/blender/hero_hair.py) is untouched.
# It works on the texture alone: the scan has no triangles over his eyes (the smudge shows through the gap), so the
# mesh cannot find them - an eye is a small grey-green spot ringed by skin, on one of the islands of his head.
#   python Tools/hero_face.py <albedo in> <hair mask from hero_hair.py> <albedo out> [preview]
# Run after hero_hair.py, on its output.
import sys
import numpy as np
from PIL import Image
from scipy import ndimage

SRC, HAIR, OUT = sys.argv[1:4]
PREV = sys.argv[4] if len(sys.argv) > 4 else None
# his skin in the photos (forehead and cheeks under a near-white light: the wall reads 0.86 0.86 0.84), as a tint
# about its own mean
SKIN_TINT = np.array([0.53, 0.39, 0.33]); SKIN_TINT /= SKIN_TINT.mean()
IRIS = np.array([0.17, 0.11, 0.075])             # dark brown
PUPIL = np.array([0.05, 0.04, 0.035])

a = np.asarray(Image.open(SRC).convert("RGB")).astype(np.float32) / 255
hair = ndimage.binary_dilation(np.asarray(Image.open(HAIR).convert("L")).astype(np.float32) / 255 > 0.04, iterations=2)   # the hair and its soft edge
H, W, _ = a.shape
r, g, b = a[..., 0], a[..., 1], a[..., 2]
lum = 0.3 * r + 0.59 * g + 0.11 * b

# his head: this texture is only drawn on his head and neck in the game (the body is the soldier's own), so every
# skin-coloured texel may be treated as skin; near the hair (within 30 cm of texture at ~2.5 mm a texel) is his face
drawn = a.max(-1) > 0.03
hairDist = ndimage.distance_transform_edt(~hair)
head = drawn & (hairDist < 120)
skin = head & ~hair & (r - g > 0.04) & (r - b > 0.06) & (r > 0.12)     # dark too: the shadowed jaw and neck
# stubble: the darker, browner skin texels (his jaw, chin and upper lip)
stub = skin & (lum < np.percentile(lum[skin], 30))
print(f"[face] near his hair {int(head.sum())} texels; skin {int(skin.sum())}, of it stubble {int(stub.sum())}")

# 1. the painted light out: the skin's brightness over a couple of cm (a blur that only looks at skin) brought
#    towards the face's middle brightness - by a little over half on bare skin, a little under on the stubble
s = skin.astype(np.float32)
lo = ndimage.gaussian_filter(lum * s, 9) / np.maximum(ndimage.gaussian_filter(s, 9), 1e-3)
bare = skin & ~stub
ref = float(np.median(lum[bare]))
k = np.where(stub, 0.45, 0.55)      # (in the photos his stubble is light and short, and his neck light: the scan's dark jaw and neck are its room's shadow)
gain = np.clip((ref / np.maximum(lo, 1e-3)) ** k, 0.85, 1.9)
new = a * np.where(skin, gain, 1.0)[..., None]
print(f"[face] bare skin brightness: median {ref:.3f}, 10th..90th {np.percentile(lum[bare], 10):.3f}..{np.percentile(lum[bare], 90):.3f}; "
      f"lifted most {float(gain[skin].max()):.2f}x, on average {float(gain[skin].mean()):.2f}x")

# 2. his colour: each skin texel's tint about its own mean pulled towards the photos' (brightness kept) - 70% on
#    bare skin 85% (the scan's nose and forehead were pink), the stubble 50% (it is greyer in the photos)
m3 = new.mean(-1, keepdims=True)
tint = new / np.maximum(m3, 1e-4)
w = (np.where(stub, 0.5, 0.85) * skin)[..., None]
new = new * (1 - w) + (tint * (1 - 0.7) + SKIN_TINT * 0.7) * m3 * w + (0 * w)
pink = skin & (r - g > 0.2)
print(f"[face] strongly pink texels (red over green by 0.2) before {int(pink.sum())}, after {int((skin & (new[..., 0] - new[..., 1] > 0.2)).sum())}")

# 3. his eyes. The scan's layout is fixed, and its two eyes were found on it by eye (a search for grey-green spots
#    finds the camouflage's too): each is checked to still be a grey-green spot ringed by skin before it is painted.
EYES = [(529, 692), (1483, 1491)]               # texel (x, y from the top) of the middle of each smudge
yy, xx = np.mgrid[0:H, 0:W]
for ex, ey in EYES:
    win = (slice(ey - 8, ey + 9), slice(ex - 8, ex + 9))
    spot = np.zeros((H, W), bool)
    spot[win] = (g[win] - r[win] > -0.075) & (lum[win] > 0.28)
    ringSkin = float(skin[ey - 14:ey + 15, ex - 14:ex + 15].mean())
    if spot.sum() < 8 or ringSkin < 0.3:
        print(f"[face] WARNING: no eye at ({ex}, {ey}) - grey-green {int(spot.sum())} texels, skin round it {ringSkin:.2f}"); continue
    cy, cx = ndimage.center_of_mass(spot)
    rad = max(2.5, np.sqrt(spot.sum() / np.pi))           # the smudge is the iris with the white round it
    d = np.hypot(yy - cy, xx - cx)
    new[spot] = new[spot] * 0.35 + np.array([0.50, 0.46, 0.42]) * 0.65     # a shaded white, never paper white
    iris = np.clip((rad * 0.95 - d) / 1.5, 0, 1)[..., None]   # the iris fills most of an eye seen at this size
    pupil = np.clip((rad * 0.3 - d) / 1.0, 0, 1)[..., None] * 0.7
    col = IRIS * (1 - pupil) + PUPIL * pupil
    new = new * (1 - iris * 0.9) + col * iris * 0.9
    print(f"[face] eye at ({cx:.0f}, {cy:.0f}): the scan's smudge {int(spot.sum())} texels, skin round it {ringSkin:.2f}, iris {rad * 1.9:.1f} texels across")

out = np.clip(new, 0, 1)
Image.fromarray((out * 255 + 0.5).astype(np.uint8)).save(OUT)
if PREV:
    pv = np.stack([skin & ~stub, stub, hair], -1).astype(np.uint8) * 200 + (drawn[..., None] * 30).astype(np.uint8)
    Image.fromarray(pv).save(PREV)
print("[face] written", OUT)
