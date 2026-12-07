# The hero's uniform, step 2 (numpy + Pillow): three-colour desert camouflage on his cloth, coyote brown on his plate
# carrier, chest rig and pouches, desert-tan boots, sand-tan gloves. Writes Resources/Uniform/hero_1001.png and
# hero_1002.png (the player only: the squad keeps its olive, the enemy his flat pale khaki - see SoldierUniform).
#   python Tools/hero_uniform.py <raster dir from Tools/blender/hero_uniform_raster.py> <out dir> [preview dir]
# The pattern is computed from where each texel is on the body (bind pose, metres), so it runs on across the seams:
# a light sand base; large pale khaki-green blobs; dark brown streaks lying mostly along the blobs' edges, as on the
# three-colour desert cloth in the owner's reference. Colours from that photo (k-means), lifted out of its pink cast.
# The cloth keeps the original's large-scale shading (folds and creases, from its brightness averaged over a few
# centimetres - the original's small digital pattern averages away); fine detail stays in the normal map.
import sys, os, numpy as np
from PIL import Image, ImageFilter
RAS, OUT = sys.argv[1], sys.argv[2]; PREV = sys.argv[3] if len(sys.argv) > 3 and sys.argv[3] != "-" else None
# The outfits (owner, Dec 2026: one man, uniforms that change on him): which camouflage, and the sleeves down or
# rolled above the elbow.   python Tools/hero_uniform.py <raster> <out> <preview or -> [desert|wood] [long|rolled]
#   desert long   -> hero_1001 / hero_1002          desert rolled -> hero_r_1001 (and rolled_1001_normal, shared)
#   wood long     -> wood_1001 / wood_1002          wood rolled   -> wood_r_1001
# Rolled: below the elbow pad the sleeve's texels are his forearm - skin, with the turned-up cuff as a band over the
# elbow - and the cloth's folds are taken out of the normal map there (wrinkled skin read as a tight sleeve).
CAMO = sys.argv[4] if len(sys.argv) > 4 else "desert"; ROLLED = len(sys.argv) > 5 and sys.argv[5] == "rolled"
STEM = ("hero" if CAMO == "desert" else "wood") + ("_r" if ROLLED else "")
TEX = "Assets/Benghazi/Characters/Soldier/Textures/"
GLOVE, BOOT, CLOTH, GEAR = 1, 2, 3, 4
def hexc(h): return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255
SAND, KHAKI, BROWN = hexc("#C8B699"), hexc("#8E896D"), hexc("#6C5443")
COYOTE_D, COYOTE, COYOTE_L = hexc("#3A3026"), hexc("#75613F"), hexc("#A48D69")
BOOT_D, BOOT_L = hexc("#4E3E2D"), hexc("#A88E6B")
GLOVE_D, GLOVE_M, GLOVE_L = hexc("#4A3D2C"), hexc("#9C8862"), hexc("#CDBB95")      # sand-tan gloves (owner, Dec 2026: black ones did not go with the desert cloth)
if CAMO == "wood":          # four-colour woodland (his reference pictures): green, brown, black twigs, a light khaki; kit in ranger green, olive boots and gloves
    W_GREEN, W_BROWN, W_BLACK, W_KHAKI = hexc("#6A7C4C"), hexc("#7D6245"), hexc("#2B2C25"), hexc("#B8AE86")      # (a third lighter than the cloth in the picture: in the game's light the first ones read as black)
    COYOTE_D, COYOTE, COYOTE_L = hexc("#2A2F20"), hexc("#5E6846"), hexc("#98A27A")
    BOOT_D, BOOT_L = hexc("#363224"), hexc("#857C5A")
    GLOVE_D, GLOVE_M, GLOVE_L = hexc("#30351F"), hexc("#6B7350"), hexc("#A3AB82")
SKIN = np.array([0.635, 0.503, 0.435], np.float32) * 0.86 * 0.94      # his face's (Tools/hero_head.py, with its material's tint), a shade more sun on the forearm

# 3-D value noise (a hashed lattice, smoothstep between), and its octaves
rng = np.random.default_rng(1977); PERM = rng.permutation(256); PERM = np.concatenate([PERM, PERM]); VAL = rng.random(256).astype(np.float32)
def vnoise(p):
    i = np.floor(p).astype(np.int64); f = p - i; f = f * f * (3 - 2 * f)
    def h(dx, dy, dz): return VAL[PERM[PERM[(i[:, 0] + dx) & 255] + ((i[:, 1] + dy) & 255)] + ((i[:, 2] + dz) & 255) & 255]
    x00 = h(0, 0, 0) * (1 - f[:, 0]) + h(1, 0, 0) * f[:, 0]; x10 = h(0, 1, 0) * (1 - f[:, 0]) + h(1, 1, 0) * f[:, 0]
    x01 = h(0, 0, 1) * (1 - f[:, 0]) + h(1, 0, 1) * f[:, 0]; x11 = h(0, 1, 1) * (1 - f[:, 0]) + h(1, 1, 1) * f[:, 0]
    y0 = x00 * (1 - f[:, 1]) + x10 * f[:, 1]; y1 = x01 * (1 - f[:, 1]) + x11 * f[:, 1]
    return y0 * (1 - f[:, 2]) + y1 * f[:, 2]
def fbm(p, oct=3):
    s, a, t = 0, 0.5, 0
    for k in range(oct): s += a * vnoise(p * (2 ** k) + 17.3 * k); t += a; a *= 0.5
    return s / t

def dilate(img, lab, it=8):
    """texels outside the islands take their neighbours' colour (no seam lines where the GPU filters across an edge)"""
    img = img.copy(); have = lab > 0
    for _ in range(it):
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            src = np.roll(have, (dy, dx), (0, 1)); fill = src & ~have
            img[fill] = np.roll(img, (dy, dx), (0, 1))[fill]; have = have | fill
    return img

for mat, name in ((0, "1001"), (1, "1002")):
    pos = np.load(f"{RAS}/pos_{mat}.npy"); lab = np.load(f"{RAS}/lab_{mat}.npy"); N = lab.shape[0]
    big = Image.open(TEX + f"Ch15_{name}_Diffuse.png").convert("RGB"); W = big.size[0]
    orig = np.asarray(big.resize((N, N), Image.BILINEAR))[::-1].astype(np.float32) / 255           # row 0 = v 0
    L = Image.fromarray((orig[::-1].mean(-1) * 255).astype(np.uint8))
    l6 = np.asarray(L.filter(ImageFilter.GaussianBlur(6)))[::-1].astype(np.float32) / 255
    l24 = np.asarray(L.filter(ImageFilter.GaussianBlur(24)))[::-1].astype(np.float32) / 255
    l96 = np.asarray(L.filter(ImageFilter.GaussianBlur(96)))[::-1].astype(np.float32) / 255
    lum = orig.mean(-1)
    # the plate carrier's panels are in the cloth texture too: dark there (the cloth's camouflage is light)
    if mat == 0: lab = np.where((lab == CLOTH) & (l6 < 0.20), GEAR, lab)
    col = np.zeros((N, N, 3), np.float32)
    cl = lab == CLOTH
    if cl.any():
        p = pos[cl].astype(np.float64)
        g = fbm(p * 2.4 + 3.1); e = fbm(p * 4.0 + 41.0); s = fbm(p * np.array([7.0, 7.0, 2.6]) + 77.0)
        tg = np.quantile(g, 0.62)                                   # khaki-green over about 38 % of the cloth
        green = g > tg
        brown = ((np.abs(g - tg) < 0.028) & (e > 0.50)) | (s > np.quantile(s, 0.955))      # streaks: on blob edges, and a few free
        c = np.where(green[:, None], KHAKI, SAND); c = np.where(brown[:, None], BROWN, c)
        if CAMO == "wood":
            k2 = fbm(p * 3.1 + 11.0); b2 = fbm(p * np.array([5.5, 5.5, 3.0]) + 59.0)
            c = np.where((g > np.quantile(g, 0.52))[:, None], W_BROWN, W_GREEN)                        # green and brown in large shapes, about half and half
            c = np.where((k2 > np.quantile(k2, 0.80))[:, None], W_KHAKI, c)                            # light khaki patches over a fifth of it
            c = np.where((((np.abs(b2 - np.quantile(b2, 0.5)) < 0.020) & (e > 0.42)) | (s > np.quantile(s, 0.93)))[:, None], W_BLACK, c)      # black: thin branching shapes
        c = c * (1 + 0.05 * (fbm(p * 22.0 + 5.0, 2)[:, None] - 0.5))              # the cloth's own mottling
        shade = np.clip(l24[cl] / np.maximum(l96[cl], 1e-3), 0.72, 1.15) ** 0.8     # folds and creases, large scale only
        col[cl] = c * shade[:, None]
        if ROLLED:
            ax = np.abs(pos[..., 0])                              # the arms run out along x in the bind pose: elbow pad about 0.43, glove from 0.63
            skinw = np.clip((ax - 0.395) / 0.006, 0, 1) * cl; cuff = np.clip((ax - 0.362) / 0.004, 0, 1) * np.clip((0.398 - ax) / 0.004, 0, 1) * cl      # (rolled above the elbow, as in his pictures: the pad sits on the bare arm; under it the roll was hidden)
            pp = pos.reshape(-1, 3).astype(np.float64)
            mott = (1 + 0.05 * (fbm(pp * 60.0 + 3.0, 3) - 0.5) + 0.03 * (fbm(pp * 400.0, 2) - 0.5)).reshape(pos.shape[:2])
            under = 1 - 0.10 * np.clip(-(pos[..., 2] - 1.39) / 0.03, 0, 1)                             # the under-side of the forearm a little paler-shadowed
            sk = SKIN[None, None, :] * (mott * under)[..., None]
            col = col * (1 - skinw[..., None]) + sk * skinw[..., None]
            col = col * (1 - 0.38 * cuff[..., None] * (0.5 + 0.5 * np.sin(ax * 1400.0))[..., None])        # the cuff: the roll's turns, darker in their folds
            ROLLMASK = skinw
        # the soldier's own neck and head under the scan: where a bit of it shows at the nape (behind the scan's
        # neck) it must read as the shadow under his hair, not as light camouflage
        nape = np.clip((pos[..., 2] - 1.555) / 0.03, 0, 1) * cl
        col = col * (1 - nape[..., None]) + np.array([0.17, 0.12, 0.085], np.float32) * nape[..., None]
        print(f"[hero uniform] {name}: cloth sand {(~green & ~brown).mean() * 100:.0f} %, khaki {(green & ~brown).mean() * 100:.0f} %, brown {brown.mean() * 100:.0f} %")
    def ramp(v, lo, mid, hi):
        v = np.clip(v, 0, 1)[:, None]
        return np.where(v < 0.5, lo + (mid - lo) * (v / 0.5), mid + (hi - mid) * ((v - 0.5) / 0.5))
    ge = lab == GEAR
    if ge.any():
        v = lum[ge]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97)
        col[ge] = ramp((v - q0) / max(q1 - q0, 1e-3), COYOTE_D, COYOTE, COYOTE_L)
    bo = lab == BOOT
    if bo.any():
        v = lum[bo]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97)
        col[bo] = ramp((v - q0) / max(q1 - q0, 1e-3), BOOT_D, (BOOT_D + BOOT_L) / 2, BOOT_L)
    gl = lab == GLOVE
    if gl.any():                                                                # the gloves in sand tan, their own light and dark kept (seams, knuckle pads, palm)
        v = lum[gl]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97)
        col[gl] = ramp((v - q0) / max(q1 - q0, 1e-3), GLOVE_D, GLOVE_M, GLOVE_L)
    col = dilate(col, lab)
    # full size: the colour field up, and the original's fine detail (stitching, webbing, buckles) on the gear back on
    colB = np.asarray(Image.fromarray((np.clip(col[::-1], 0, 1) * 255).astype(np.uint8)).resize((W, W), Image.BILINEAR)).astype(np.float32) / 255
    labB = np.asarray(Image.fromarray(dilate(lab[..., None].astype(np.float32), lab)[::-1, :, 0].astype(np.uint8)).resize((W, W), Image.NEAREST))
    o = np.asarray(big).astype(np.float32) / 255; ol = o.mean(-1)
    olb = np.asarray(Image.fromarray((ol * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(3))).astype(np.float32) / 255
    fine = np.clip(ol / np.maximum(olb, 1e-3), 0.6, 1.5)
    gearlike = (labB == GEAR) | (labB == BOOT) | (labB == GLOVE)
    res = np.where(gearlike[..., None], colB * fine[..., None], colB)
    os.makedirs(OUT, exist_ok=True)
    if ROLLED and mat == 1: continue                              # (the kit, gloves and boots are the long-sleeved outfit's)
    Image.fromarray((np.clip(res, 0, 1) * 255).astype(np.uint8)).resize((2048, 2048), Image.LANCZOS).save(f"{OUT}/{STEM}_{name}.png")       # (the game imports them at 2048)
    if PREV: Image.fromarray((np.clip(res, 0, 1) * 255).astype(np.uint8)).resize((768, 768)).save(f"{PREV}/{STEM}_{name}_small.png")
    if ROLLED and mat == 0:
        nm = np.asarray(Image.open(TEX + "Ch15_1001_Normal.png").convert("RGB").resize((2048, 2048), Image.LANCZOS)).astype(np.float32) / 255
        mk = np.asarray(Image.fromarray((np.clip(ROLLMASK[::-1], 0, 1) * 255).astype(np.uint8)).resize((2048, 2048), Image.BILINEAR).filter(ImageFilter.GaussianBlur(2))).astype(np.float32)[..., None] / 255
        flat = np.array([0.5, 0.5, 1.0], np.float32)
        Image.fromarray((np.clip(nm * (1 - mk) + flat * mk, 0, 1) * 255).astype(np.uint8)).save(f"{OUT}/rolled_1001_normal.png")
    print(f"[hero uniform] {name}: written ({W} px); texels cloth {(lab == CLOTH).sum()}, gear {(lab == GEAR).sum()}, boot {(lab == BOOT).sum()}, glove {(lab == GLOVE).sum()}")
