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
from scipy import ndimage
from scipy.spatial import cKDTree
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
GLOVE, BOOT, CLOTH, GEAR, KPAD, STRAP = 1, 2, 3, 4, 5, 6
def hexc(h): return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255
SAND, KHAKI, BROWN = hexc("#C8B699"), hexc("#8E896D"), hexc("#6C5443")
COYOTE_D, COYOTE, COYOTE_L = hexc("#3A3026"), hexc("#75613F"), hexc("#A48D69")
BOOT_D, BOOT_L = hexc("#4E3E2D"), hexc("#A88E6B")
GLOVE_D, GLOVE_M, GLOVE_L = hexc("#4A3D2C"), hexc("#9C8862"), hexc("#CDBB95")      # sand-tan gloves (owner, Dec 2026: black ones did not go with the desert cloth)
if CAMO == "wood":          # four-colour woodland (his reference pictures): green, brown, black twigs, a light khaki; kit in coyote brown as on the desert outfit, boots in the print, olive gloves
    W_GREEN, W_BROWN, W_BLACK, W_KHAKI = hexc("#6A7C4C"), hexc("#7D6245"), hexc("#2B2C25"), hexc("#B8AE86")      # (a third lighter than the cloth in the picture: in the game's light the first ones read as black)
    # (owner, Dec 2026, from his eight sheets: the plate carrier, chest rig and pouches stay coyote brown over the woodland cloth too - the ranger green of the first version is gone)
    BOOT_D, BOOT_L = hexc("#363224"), hexc("#857C5A")
    GLOVE_D, GLOVE_M, GLOVE_L = hexc("#30351F"), hexc("#6B7350"), hexc("#A3AB82")
# the knee pad's rubber, the sole, and where the sole ends (bind pose, metres)
PAD_D, PAD, PAD_L = (hexc("#3B3A2B"), hexc("#7C7658"), hexc("#A39C7C")) if CAMO == "desert" else (hexc("#23281B"), hexc("#4A5236"), hexc("#737B58"))
SOLE = hexc("#2A251E"); SOLE_Z = 0.022
HEM = 0.985          # the shirt's lower edge (bind pose, metres)
NECK_Y = -0.02; V_HALF = 50.0; V_LOW = 1.468; V_TOP = 1.553      # the neck's middle (bind pose), and the collar's opening: its half angle, the top button, the top of the stand
SKIN = np.array([0.700, 0.503, 0.398], np.float32)      # (8 Dec 2026, a shade deeper (x0.92): beside his picture the in-game face still read pale and pink) (owner, 8 Dec 2026, his full picture in the desert shirt: olive-brown, G/R 0.70-0.72 and B/R 0.55-0.59 on his cheek and forearm - was 0.760 0.578 0.486 from the lit forehead, and before that 0.841 0.698 0.627)
#      # his face's own colour (warmed with it to his new front photograph, Dec 2026) (Tools/hero_head.py: fair since 7 Dec 2026, when it was matched to his photographs - the forearm had stayed at the old 0.635 0.503 0.435 and read a quarter darker than his neck; owner: "make it one with his face"). It was 0.81 of it ("a shade more sun"): beside the coyote carrier the forearm then read a third darker than his cheek in the game (measured in the set-up screen, Dec 2026)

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

Q = {}          # the pattern's thresholds, taken from the cloth (the first sheet) and used again wherever the same print goes on
def camo(p, learn=False):
    """The camouflage at body positions p (bind pose, metres): its colours, and the desert print's two masks."""
    g = fbm(p * 2.4 + 3.1); e = fbm(p * 4.0 + 41.0); s = fbm(p * np.array([7.0, 7.0, 2.6]) + 77.0)
    if learn: Q.update(tg=np.quantile(g, 0.62), s955=np.quantile(s, 0.955), g52=np.quantile(g, 0.52), s93=np.quantile(s, 0.93))
    tg = Q["tg"]                                                    # khaki-green over about 38 % of the cloth
    green = g > tg
    brown = ((np.abs(g - tg) < 0.028) & (e > 0.50)) | (s > Q["s955"])      # streaks: on blob edges, and a few free
    c = np.where(green[:, None], KHAKI, SAND); c = np.where(brown[:, None], BROWN, c)
    if CAMO == "wood":
        k2 = fbm(p * 3.1 + 11.0); b2 = fbm(p * np.array([5.5, 5.5, 3.0]) + 59.0)
        if learn: Q.update(k80=np.quantile(k2, 0.80), b50=np.quantile(b2, 0.5))
        c = np.where((g > Q["g52"])[:, None], W_BROWN, W_GREEN)                        # green and brown in large shapes, about half and half
        c = np.where((k2 > Q["k80"])[:, None], W_KHAKI, c)                            # light khaki patches over a fifth of it
        c = np.where((((np.abs(b2 - Q["b50"]) < 0.020) & (e > 0.42)) | (s > Q["s93"]))[:, None], W_BLACK, c)      # black: thin branching shapes
    c = c * (1 + 0.05 * (fbm(p * 22.0 + 5.0, 2)[:, None] - 0.5))              # the cloth's own mottling
    return c, green, brown

for mat, name in ((0, "1001"), (1, "1002")):
    pos = np.load(f"{RAS}/pos_{mat}.npy"); lab = np.load(f"{RAS}/lab_{mat}.npy"); N = lab.shape[0]
    # (the kit sheet as Tools/uniform_clean.py leaves it: the carrier's back panel woven again where the spine unit stood)
    big = Image.open(TEX + f"Ch15_{name}_Diffuse.png").convert("RGB"); W = big.size[0]
    if mat == 1 and os.path.exists(f"{RAS}/Ch15_1002_clean.png"): big = Image.open(f"{RAS}/Ch15_1002_clean.png").convert("RGB").resize((W, W), Image.LANCZOS)
    orig = np.asarray(big.resize((N, N), Image.BILINEAR))[::-1].astype(np.float32) / 255           # row 0 = v 0
    L = Image.fromarray((orig[::-1].mean(-1) * 255).astype(np.uint8))
    l6 = np.asarray(L.filter(ImageFilter.GaussianBlur(6)))[::-1].astype(np.float32) / 255
    l24 = np.asarray(L.filter(ImageFilter.GaussianBlur(24)))[::-1].astype(np.float32) / 255
    l96 = np.asarray(L.filter(ImageFilter.GaussianBlur(96)))[::-1].astype(np.float32) / 255
    lum = orig.mean(-1)
    # the plate carrier's panels are in the cloth texture too: dark there (the cloth's camouflage is light)
    # ...but not on the shirt, the sleeves and the trousers themselves (the mesh's loose pieces 17, 15, 16): the dark there is
    # the print of kit the game no longer draws (owner, Dec 2026: the waist belt and its pods, the hip harness, the arm
    # bands - Assets/Editor/HeroKit.cs). It stays cloth, and the shadow they left is taken out of its shading.
    pid = np.load(f"{RAS}/pid_{mat}.npy"); body = (pid == 17) | (pid == 15) | (pid == 16); stand = (pid == 14) | (pid == 128)          # (and the neck piece: the shirt collar's stand, in the shirt's print)
    ghost = ndimage.binary_dilation(body & (lab == CLOTH) & (l6 < 0.24), iterations=14) & body | stand
    if mat == 0: lab = np.where((lab == CLOTH) & (l6 < 0.20) & ~body & ~stand, GEAR, lab)
    mark = np.zeros_like(body)
    # THE SHIRT ENDS, THE TROUSERS BEGIN (owner, Dec 2026: "one piece from the carrier to the boots"). The model's shirt
    # and trousers are one skin; the shirt's lower edge is a mesh of its own over it (Assets/Editor/HeroCollar.cs, at HEM).
    # Below that edge the cloth is the trousers': cut from another place on the bolt (the print does not run on from the
    # shirt), in the edge's shadow just under it, and with the creases a trouser front has where the leg meets the trunk.
    zc = pos[..., 2]; trousers = (pid == 17) & (zc < HEM)
    hips = ((pid == 17) * np.clip((zc - 0.70) / 0.03, 0, 1) * np.clip((1.135 - zc) / 0.02, 0, 1)).astype(np.float32)
    col = np.zeros((N, N, 3), np.float32)
    cl = lab == CLOTH
    if cl.any():
        p = pos[cl].astype(np.float64); p[trousers[cl]] += np.array([3.7, 1.9, 0.6])
        c, green, brown = camo(p, learn=True)
        shade = np.clip(l24[cl] / np.maximum(l96[cl], 1e-3), 0.72, 1.15) ** 0.8     # folds and creases, large scale only
        shade = np.where(ghost[cl], 1.0, shade); shade = shade + (1 - shade) * hips[cl]          # (the harness's print between his legs was wider than its dark middle)
        shade = shade * (1 - 0.30 * (np.clip((zc[cl] - (HEM - 0.05)) / 0.05, 0, 1) * trousers[cl]))
        col[cl] = c * shade[:, None]
        # CARGO POCKETS (owner, Dec 2026: his picture of the uniform - a bellows pocket with a flap on the outside of each
        # thigh). Drawn on the trousers' own cloth: the pocket's seams, the flap over its top with the shadow it throws, and
        # (below, in the normal map) the cloth standing a little proud where the pocket and the flap lie on it. On the
        # outside of each thigh (bind pose: the thigh's middle 0.118 m out, the pocket where it is more than 0.168 out),
        # 11 cm across, from 56 to 71 cm up, the flap the top 5 cm.
        ax0 = np.abs(pos[..., 0]); yy0 = pos[..., 1]
        def box(lo, hi, v, soft=0.004): return np.clip((v - lo) / soft, 0, 1) * np.clip((hi - v) / soft, 0, 1)
        side = np.clip((ax0 - 0.168) / 0.006, 0, 1) * trousers
        pocket = side * box(-0.060, 0.050, yy0) * box(0.560, 0.710, zc)
        flap = side * box(-0.064, 0.054, yy0) * box(0.655, 0.718, zc)
        def edge(m, w=0.0035):
            g = ndimage.gaussian_filter(m.astype(np.float32), 1.0); return np.clip(g * (1 - g) * 4, 0, 1)
        seam = np.maximum(edge(pocket > 0.5), edge(flap > 0.5))
        under_flap = side * box(-0.060, 0.050, yy0) * np.clip((0.655 - zc) / 0.012, 0, 1) * np.clip((zc - 0.630) / 0.004, 0, 1)
        col = col * (1 - 0.30 * seam[..., None]) * (1 - 0.22 * under_flap[..., None])
        POCKETH = (0.0012 * pocket + 0.0010 * flap).astype(np.float32)
        print(f"[hero uniform] {name}: cargo pockets {int((pocket > 0.5).sum())} texels, flaps {int((flap > 0.5).sum())}")
        if ROLLED:
            ax = np.abs(pos[..., 0])                              # the arms run out along x in the bind pose: elbow pad about 0.43, glove from 0.63
            skinw = np.clip((ax - 0.475) / 0.005, 0, 1) * cl; cuff = np.clip((ax - 0.415) / 0.004, 0, 1) * np.clip((0.478 - ax) / 0.004, 0, 1) * cl      # (8 Dec 2026, his full desert picture: the roll sits just above the elbow, a band as deep as a hand is wide - it ended halfway up his upper arm and read as a short sleeve; was skin from 0.395, cuff 0.362-0.398. Measured on him in the game against his forearm: the elbow's point is at 0.495 on this sheet, not 0.445 - the roll is set 2 cm above it)      # (rolled above the elbow, as in his pictures: the pad sits on the bare arm; under it the roll was hidden)
            pp = pos.reshape(-1, 3).astype(np.float64)
            mott = (1 + 0.05 * (fbm(pp * 60.0 + 3.0, 3) - 0.5) + 0.03 * (fbm(pp * 400.0, 2) - 0.5)).reshape(pos.shape[:2])
            under = 1 - 0.10 * np.clip(-(pos[..., 2] - 1.39) / 0.03, 0, 1)                             # the under-side of the forearm a little paler-shadowed
            # the skin of a forearm, not a painted tube (owner, 7 Dec 2026: "forearm skin detail was not added"): its grain,
            # the veins that run down the inside toward the wrist, the tendons at the wrist, the short dark hair lying along
            # the outside, the elbow a little redder and rougher. Each also as a height, for the normal map below.
            yy = pos[..., 1]; out_side = np.clip((yy - 1.385) / 0.03, 0, 1); along = np.clip((ax - 0.44) / 0.04, 0, 1)
            grain = (fbm(pp * 900.0 + 5.0, 2) - 0.5).reshape(pos.shape[:2])
            vein = ((1 - np.abs(2 * fbm(pp * np.array([7.0, 38.0, 38.0]) + 51.0, 2) - 1)) ** 7).reshape(pos.shape[:2]) * (1 - out_side) * np.clip((ax - 0.47) / 0.05, 0, 1)
            tend = ((1 - np.abs(2 * fbm(pp * np.array([3.0, 70.0, 70.0]) + 77.0, 1) - 1)) ** 4).reshape(pos.shape[:2]) * np.clip((ax - 0.60) / 0.04, 0, 1)
            hairn = fbm(pp * np.array([55.0, 700.0, 700.0]) + 23.0, 2).reshape(pos.shape[:2])
            hair = np.clip((hairn - 0.60) / 0.08, 0, 1) * (0.35 + 0.65 * out_side) * along
            elbow = np.exp(-((ax - 0.495) / 0.022) ** 2) * np.clip(-(pos[..., 2] + 0.035) / 0.03, 0, 1)
            tone = mott * under * (1 + 0.05 * grain) * (1 - 0.05 * vein) * (1 - 0.16 * hair) * (1 - 0.08 * elbow)
            sk = SKIN[None, None, :] * tone[..., None]
            sk = sk * (1 + (np.array([-0.030, 0.006, 0.045], np.float32) * vein[..., None]) + (np.array([0.035, -0.010, -0.025], np.float32) * elbow[..., None]))
            SKINH = (0.00006 * grain + 0.00045 * vein + 0.00035 * tend + 0.00012 * elbow * (fbm(pp * 250.0, 2).reshape(pos.shape[:2]) - 0.5)).astype(np.float32) * skinw
            print(f"[hero uniform] {name}: forearm skin - veins over {(vein * skinw > 0.3).mean() * 100:.2f} % of the sheet, hair {(hair * skinw > 0.3).mean() * 100:.2f} %, elbow {(elbow * skinw > 0.3).mean() * 100:.2f} %")
            col = col * (1 - skinw[..., None]) + sk * skinw[..., None]
            # the cuff: the cloth turned inside out, so its print is pale and plain; three turns, each shaded where it folds
            # under the next, the lowest edge throwing a shadow on the skin below (it read as a few dark lines on the print)
            cm = cuff > 0.5; plain = (col[cm].mean(0) * 1.10 + 0.03) if cm.any() else col.mean((0, 1))
            plain = plain.mean() * 0.35 + plain * 0.65
            turn = 0.5 + 0.5 * np.cos((ax - 0.415) / 0.063 * 3 * 2 * np.pi)
            col = col * (1 - 0.75 * cuff[..., None]) + (plain[None, None, :] * (mott * (0.86 + 0.14 * turn))[..., None]) * (0.75 * cuff[..., None])
            col = col * (1 - 0.22 * cuff * np.clip(1 - turn, 0, 1) ** 3)[..., None]
            below = np.clip((ax - 0.478) / 0.004, 0, 1) * np.clip((0.492 - ax) / 0.014, 0, 1) * cl
            col = col * (1 - 0.25 * below)[..., None]
            SKINH = SKINH + (0.0016 * cuff * (0.55 + 0.45 * turn)).astype(np.float32)
            print(f"[hero uniform] {name}: rolled sleeve - skin from 0.475, the cuff 0.415-0.478 in {int(cm.sum())} texels")
            ROLLMASK = np.maximum(skinw, cuff)          # (the cuff too: its own folds, not the sleeve's print relief, in the normal map)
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
        v = lum[ge]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97); t = np.clip((v - q0) / max(q1 - q0, 1e-3), 0, 1)
        col[ge] = ramp(t, COYOTE_D, COYOTE, COYOTE_L)
        # THE CARRIER IN THE UNIFORM'S PRINT (owner, Dec 2026: his picture of the uniform - the plate carrier and its
        # pouches cut from the same three-colour desert cloth as the shirt). The print at each texel's place on the body,
        # cut from another part of the bolt, a little darker than the shirt (a heavier, coated cloth), with the carrier's
        # own light and dark: its webbing, seams and edges. (The woodland outfit keeps its coyote carrier.)
        if CAMO == "desert" and Q:
            c, _, _ = camo(pos[ge].astype(np.float64) + np.array([1.3, -2.2, 0.9])); col[ge] = c * (0.58 + 0.50 * t)[:, None]
    # KNEE PADS BUILT INTO THE TROUSERS (owner's sheets, Dec 2026: rubber pads moulded into the trouser knee - no pad
    # strapped on over it). The pad is the model's own shell (the raster step names it, and the straps and buckles
    # that hold it); only their paint changes: the pad in the trousers' rubber (khaki on the desert cloth, olive drab
    # on the woodland), the straps in the trousers' own print, so they read as cloth, not as webbing.
    pd = lab == KPAD
    if pd.any():
        v = l6[pd]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97)
        col[pd] = ramp(0.25 + 0.6 * (v - q0) / max(q1 - q0, 1e-3), PAD_D, PAD, PAD_L)
    st = lab == STRAP
    if st.any() and Q:
        c, _, _ = camo(pos[st].astype(np.float64)); col[st] = c * 0.90
    if pd.any() or st.any(): print(f"[hero uniform] {name}: knee pad {pd.sum()} texels in rubber, its straps {st.sum()} texels in the trousers' print")
    # BOOTS IN THE UNIFORM'S PRINT (the same sheets: camouflage tactical boots, a dark sole). The upper takes the
    # cloth's pattern, a little darker and with the boot's own light and dark (laces, seams, toe cap); the sole
    # stays dark rubber.
    bo = lab == BOOT
    if bo.any():
        v = lum[bo]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97); t = np.clip((v - q0) / max(q1 - q0, 1e-3), 0, 1)
        plain = ramp(t, BOOT_D, (BOOT_D + BOOT_L) / 2, BOOT_L)
        if Q:
            c, _, _ = camo(pos[bo].astype(np.float64)); upper = c * (0.62 + 0.46 * t)[:, None]
            sole = np.clip((SOLE_Z - pos[bo][:, 2]) / 0.008, 0, 1)[:, None]
            col[bo] = upper * (1 - sole) + (SOLE * (0.7 + 0.6 * t)[:, None]) * sole
        else: col[bo] = plain
    gl = lab == GLOVE
    if gl.any():                                                                # the gloves in sand tan, their own light and dark kept (seams, knuckle pads, palm)
        v = lum[gl]; q0, q1 = np.percentile(v, 3), np.percentile(v, 97)
        col[gl] = ramp((v - q0) / max(q1 - q0, 1e-3), GLOVE_D, GLOVE_M, GLOVE_L)
    # THE SHIRT'S COLLAR (owner, Dec 2026: "keep to the uniform's own collar"). His sheets show a shirt collar turned down,
    # open at the throat. The soldier's neck piece is a tube closed up to the jaw: it stays as the collar's stand round
    # the sides and the back, and in front it is his throat - skin above a line that falls from the top of the stand, 50
    # degrees either side of the middle, to the top button at the pit of the throat. The turned-down leaves are a mesh
    # of their own along that line (Assets/Editor/HeroCollar.cs, which uses the same line).
    flat = np.zeros(lab.shape, np.float32)
    if mat == 0:
        tube = ((pid == 14) | (pid == 128)) & (np.hypot(pos[..., 0], pos[..., 1] - NECK_Y) < 0.10) & (pos[..., 2] > 1.44)
        ang = np.degrees(np.arctan2(np.abs(pos[..., 0]), -(pos[..., 1] - NECK_Y)))
        t = np.clip(ang / V_HALF, 0, 1); line = V_LOW + (V_TOP - V_LOW) * (t * t * (3 - 2 * t))
        over = pos[..., 2] - line; throat = np.clip(over / 0.003, 0, 1) * tube * (ang < V_HALF)
        pp = pos.reshape(-1, 3).astype(np.float64); mott = (1 + 0.05 * (fbm(pp * 60.0 + 3.0, 3) - 0.5)).reshape(lab.shape)
        sk = SKIN[None, None, :] * (mott * (0.97 - 0.14 * np.exp(-np.clip(over, 0, 1) / 0.014)))[..., None]          # the collar's shadow along its edge
        col = col * (1 - throat[..., None]) + sk * throat[..., None]
        # the normal map: smooth where the kit's print was (the belt and the harness pressed into the trousers, the bands
        # into the sleeves), on his throat, and on the stand (the tube's wrinkles are a neck gaiter's, not a pressed collar's)
        flat = np.maximum.reduce([ndimage.gaussian_filter(ghost.astype(np.float32), 3), hips * 0.95, throat.astype(np.float32), tube * 0.8])
        print(f"[hero uniform] {name}: his throat {int((throat > 0.5).sum())} texels of skin in the collar's opening; normals smoothed over {int((flat > 0.5).sum())} texels")
    col = dilate(col, lab)
    # THE COLLAR'S OWN PATCH (Assets/Editor/HeroCollar.cs: U0 0.752, V0 0.006, 0.4 of the sheet a metre). A pressed collar in
    # the shirt's print: no folds, the print from another part of the bolt, a little shade along the fold where it turns
    # down. An empty corner of the sheet, so nothing else is drawn there.
    if mat == 0:
        cu0, cv0, cpm = 0.752, 0.006, 0.4; r0, r1 = int(cv0 * N) - 4, int((cv0 + 0.045) * N); c0, c1 = int(cu0 * N) - 4, int((cu0 + 0.093) * N)
        rr, cc = np.mgrid[r0:r1, c0:c1]; run = (cc / N - cu0) / cpm; down = (rr / N - cv0) / cpm
        pc = np.stack([run, np.full_like(run, 0.62), 1.48 - down], -1).reshape(-1, 3).astype(np.float64) + np.array([5.1, 0.0, 2.3])
        cc_, _, _ = camo(pc); fold_sh = 1 - 0.16 * np.exp(-np.clip(down, 0, None) / 0.004)
        col[r0:r1, c0:c1] = cc_.reshape(rr.shape + (3,)) * fold_sh[..., None]
        COLLAR = np.zeros(lab.shape, np.float32); COLLAR[r0:r1, c0:c1] = 1
        lab = lab.copy(); lab[r0:r1, c0:c1] = CLOTH          # (so the full-size sheet keeps it as cloth)
    # full size: the colour field up, and the original's fine detail (stitching, webbing, buckles) on the gear back on
    colB = np.asarray(Image.fromarray((np.clip(col[::-1], 0, 1) * 255).astype(np.uint8)).resize((W, W), Image.BILINEAR)).astype(np.float32) / 255
    labB = np.asarray(Image.fromarray(dilate(lab[..., None].astype(np.float32), lab)[::-1, :, 0].astype(np.uint8)).resize((W, W), Image.NEAREST))
    o = np.asarray(big).astype(np.float32) / 255; ol = o.mean(-1)
    olb = np.asarray(Image.fromarray((ol * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(3))).astype(np.float32) / 255
    fine = np.clip(ol / np.maximum(olb, 1e-3), 0.6, 1.5)
    gearlike = (labB == GEAR) | (labB == BOOT) | (labB == GLOVE) | (labB == KPAD)
    res = np.where(gearlike[..., None], colB * fine[..., None], colB)
    os.makedirs(OUT, exist_ok=True)
    if ROLLED and mat == 1: continue                              # (the kit, gloves and boots are the long-sleeved outfit's)
    Image.fromarray((np.clip(res, 0, 1) * 255).astype(np.uint8)).resize((2048, 2048), Image.LANCZOS).save(f"{OUT}/{STEM}_{name}.png")       # (the game imports them at 2048)
    if PREV: Image.fromarray((np.clip(res, 0, 1) * 255).astype(np.uint8)).resize((768, 768)).save(f"{PREV}/{STEM}_{name}_small.png")
    # the normal map that goes with it (the game imports them at 2048); the kit sheet's is Tools/uniform_clean.py's
    if mat == 0:
        nm = np.asarray(Image.open(TEX + f"Ch15_{name}_Normal.png").convert("RGB").resize((2048, 2048), Image.LANCZOS)).astype(np.float32) / 255
        # where the map is smoothed on the trousers' top it is given a trouser front's own creases instead of nothing: the
        # pull lines that fan out from between the legs, and the short folds across the lap - a height over the body (bind
        # pose), turned into a normal on the sheet by its slope there
        pp = pos.reshape(-1, 3).astype(np.float64)
        r = np.hypot(pp[:, 0], (pp[:, 2] - 0.84) * 1.6); fan = np.arctan2(np.abs(pp[:, 0]), pp[:, 2] - 0.80)
        # (shallow, and fading out where the lines meet between his legs: at 3 mm they drew a black star there)
        hgt = 0.0003 * np.clip((r - 0.09) / 0.12, 0, 1) * (1 - np.abs(2 * fbm(np.stack([fan * 5.0, r * 6.0, pp[:, 1] * 3.0], 1) + 9.0, 2) - 1)) ** 2 + 0.0009 * (1 - np.abs(2 * fbm(pp * np.array([7.0, 7.0, 30.0]) + 31.0, 2) - 1)) ** 2
        hgt = (hgt.reshape(lab.shape) * hips * (zc < HEM + 0.01)).astype(np.float32) + POCKETH
        if ROLLED: hgt = hgt + SKINH
        near = ndimage.distance_transform_edt(lab == 0, return_distances=False, return_indices=True); hgt = hgt[near[0], near[1]]
        gv, gu = np.gradient(ndimage.gaussian_filter(hgt, 1.2)); texel = 0.00085          # metres a texel on the trousers
        nrm = np.stack([-gu / texel, -gv / texel, np.ones_like(gu)], -1); nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
        tgt = (nrm * 0.5 + 0.5)[::-1]
        mk = np.maximum.reduce([flat, 0.75 * ndimage.gaussian_filter((POCKETH > 0).astype(np.float32), 2), COLLAR])[::-1]          # (the collar's patch: flat)          # (the pocket's own relief over the cloth's there)
        if ROLLED: mk = np.maximum(mk, np.clip(ROLLMASK[::-1], 0, 1))
        mk = np.asarray(Image.fromarray((np.clip(mk, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(2))).astype(np.float32)[..., None] / 255
        Image.fromarray((np.clip(nm * (1 - mk) + tgt * mk, 0, 1) * 255).astype(np.uint8)).save(f"{OUT}/" + ("rolled_1001_normal.png" if ROLLED else "clean_1001_normal.png"))
    print(f"[hero uniform] {name}: written ({W} px); texels cloth {(lab == CLOTH).sum()}, gear {(lab == GEAR).sum()}, boot {(lab == BOOT).sum()}, glove {(lab == GLOVE).sum()}")
