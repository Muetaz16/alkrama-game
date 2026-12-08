# The marks of the kit taken off the hero (Assets/Editor/HeroKit.cs), cleaned out of the soldier's own sheets - for the
# outfits that are not painted from scratch (the army's olive, the model's urban grey) and for the carrier's back panel
# on every outfit.   python Tools/uniform_clean.py <raster dir from Tools/blender/hero_uniform_raster.py>
#   the carrier's back   the model paints a moulded pad and the spine unit's shadow down the middle of the back panel. The
#                        middle is woven again from the panel's own clean cloth beside it: each texel takes the texel at
#                        the same height in the strip outside the pad, the strip laid across back and forth - so the
#                        webbing rows run on through. Colour and normal map alike.
#   the cloth            the dark print of the belt, the harness and the arm bands on the shirt and trousers takes the
#                        cloth from a hand's width lower on the same garment; the neck piece (the shirt collar's stand)
#                        takes the shirt's cloth from the shoulders, and is his throat in the collar's opening.
# Writes <raster>/Ch15_1002_clean.png (hero_uniform.py paints the kit from it), and into Resources/Uniform:
#   clean_1002_normal.png, desert_c_1001/1002.png (olive on the hero), urban_1001/1002.png (urban grey on the hero).
import sys, numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage
from scipy.spatial import cKDTree
RAS = sys.argv[1]; TEX = "Assets/Benghazi/Characters/Soldier/Textures/"; OUT = "Assets/Benghazi/Resources/Uniform/"
NECK_Y, V_HALF, V_LOW, V_TOP, HEM = -0.02, 50.0, 1.468, 1.553, 0.985          # as in hero_uniform.py
SKIN = np.array([0.700, 0.503, 0.398], np.float32)          # (8 Dec 2026, a shade deeper (x0.92): beside his picture the in-game face still read pale and pink) (owner, 8 Dec 2026, his full picture in the desert shirt: olive-brown, G/R 0.70-0.72 and B/R 0.55-0.59 on his cheek and forearm - was 0.760 0.578 0.486 from the lit forehead, and before that 0.841 0.698 0.627)
def load(path, n): return np.asarray(Image.open(path).convert("RGB").resize((n, n), Image.LANCZOS))[::-1].astype(np.float32) / 255      # row 0 = v 0
def save(a, path): Image.fromarray((np.clip(a[::-1], 0, 1) * 255).astype(np.uint8)).save(path)

pos1 = np.load(f"{RAS}/pos_1.npy"); pid1 = np.load(f"{RAS}/pid_1.npy"); N = pid1.shape[0]
x, z = pos1[..., 0], pos1[..., 2]; back = (pid1 == 37) & (pos1[..., 1] > 0.02)
mid = back & (np.abs(x) < 0.124) & (z > 1.112) & (z < 1.478)
strip = back & (np.abs(x) >= 0.128) & (np.abs(x) < 0.160) & (z > 1.112) & (z < 1.478)
# (not the panel's own edge: round the arm holes it comes in to the strip, dark with its binding - woven across the back it drew dark wedges)
zb = np.clip(((z - 1.10) / 0.004).astype(int), 0, 110); edge = np.zeros(111, np.float32)
np.maximum.at(edge, zb[back], np.abs(x[back])); edge = ndimage.minimum_filter1d(edge, 5)
strip &= np.abs(x) < edge[zb] - 0.022
W0, WW = 0.130, 0.028
def fold(ax): t = np.mod(ax, 2 * WW); return W0 + np.where(t > WW, 2 * WW - t, t)
tree = cKDTree(np.stack([np.abs(x[strip]), z[strip], np.sign(x[strip]) * 0.004], 1))
_, ix = tree.query(np.stack([fold(np.abs(x[mid])), z[mid], np.sign(x[mid]) * 0.004], 1))
def back_panel(img): out = img.copy(); out[mid] = img[strip][ix]; return out
print(f"[clean] carrier back: {mid.sum()} texels woven again from {strip.sum()} beside them")

pos0 = np.load(f"{RAS}/pos_0.npy"); pid0 = np.load(f"{RAS}/pid_0.npy")
ref = load(TEX + "Ch15_1001_Diffuse.png", N).mean(-1)
l6 = ndimage.gaussian_filter(ref, 6)
body = (pid0 == 17) | (pid0 == 15) | (pid0 == 16); stand = ((pid0 == 14) | (pid0 == 128)) & (pos0[..., 2] > 1.44)
ghost = ndimage.binary_dilation(body & (l6 < 0.24), iterations=14) & body
# (the print of the harness between his legs and under his seat is wider than its dark middle)
ghost |= (pid0 == 17) & (pos0[..., 2] > 0.74) & (pos0[..., 2] < 0.90) & (np.abs(pos0[..., 0]) < 0.10) & (ndimage.gaussian_filter(ref, 20) < 0.9 * np.median(ref[pid0 == 17]))
clean = body & ~ndimage.binary_dilation(ghost, iterations=4) & (l6 > 0.30)
ctree = cKDTree(pos0[clean]); 
_, gi = ctree.query(pos0[ghost] + np.array([0, 0, -0.17], np.float32))
sh = (pid0 == 15) | (pid0 == 16); stree = cKDTree(pos0[clean & sh] * np.array([1, 1, 1]))
q = pos0[stand].copy(); q[:, 0] = np.sign(q[:, 0]) * (np.abs(q[:, 0]) + 0.12); q[:, 2] -= 0.06
_, si = stree.query(q)
ang = np.degrees(np.arctan2(np.abs(pos0[..., 0]), -(pos0[..., 1] - NECK_Y))); t = np.clip(ang / V_HALF, 0, 1)
over = pos0[..., 2] - (V_LOW + (V_TOP - V_LOW) * (t * t * (3 - 2 * t)))
throat = np.clip(over / 0.003, 0, 1) * stand * (ang < V_HALF) * (np.hypot(pos0[..., 0], pos0[..., 1] - NECK_Y) < 0.10)
hemsh = (pid0 == 17) * np.clip((pos0[..., 2] - (HEM - 0.05)) / 0.05, 0, 1) * (pos0[..., 2] < HEM)          # under the shirt's edge
def cloth(img):
    out = img.copy(); out[ghost] = img[clean][gi]; out[stand] = img[clean & sh][si]
    out = out * (1 - 0.28 * hemsh[..., None])
    sk = SKIN[None, None, :] * (0.97 - 0.14 * np.exp(-np.clip(over, 0, 1) / 0.014))[..., None]
    out = out * (1 - throat[..., None]) + sk * throat[..., None]
    # the collar's own patch (Assets/Editor/HeroCollar.cs U0 0.752, V0 0.006): the thigh's cloth it was drawn from before
    r0, c0, h, w = int(0.006 * N) - 4, int(0.752 * N) - 4, int(0.045 * N) + 4, int(0.093 * N) + 4; ro, co = int(0.497 * N), int(0.337 * N)
    out[r0:r0 + h, c0:c0 + w] = out[ro:ro + h, co:co + w]
    return out
print(f"[clean] cloth: {ghost.sum()} texels of kit print taken from clean cloth, the collar's stand {stand.sum()}, his throat {(throat > 0.5).sum()}")

save(back_panel(load(TEX + "Ch15_1002_Diffuse.png", N)), f"{RAS}/Ch15_1002_clean.png")
save(back_panel(load(TEX + "Ch15_1002_Normal.png", N)), OUT + "clean_1002_normal.png")
save(back_panel(load(OUT + "desert_1002.png", N)), OUT + "desert_c_1002.png"); save(cloth(load(OUT + "desert_1001.png", N)), OUT + "desert_c_1001.png")
save(back_panel(load(TEX + "Ch15_1002_Diffuse.png", N)), OUT + "urban_1002.png"); save(cloth(load(TEX + "Ch15_1001_Diffuse.png", N)), OUT + "urban_1001.png")
print("[clean] written")
