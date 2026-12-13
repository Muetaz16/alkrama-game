# The hero shirt's collar given back its cloth (owner, 12 Dec 2026, the hard reset): the Meshy body wears a real turned-down
# collar standing to 1.59-1.62 m round the back and sides, but its texels were painted in his skin's pink in all six outfit
# sheets and taken into the skin mask - in the game the collar showed as torn pink and white teeth at every nape.
# The faces of the collar - every point between 1.53 and 1.66 m, their middle over 4.7 cm from the neck's line and more than
# 50 degrees round from the front (the V at the throat is his skin and stays so) - have their never-recoloured texels - the
# desert colour mapped to each other sheet's camouflage (a table learnt from the rest of the shirt), and are taken out of both skin masks.
# python Tools/hero_collar_cloth.py faces.txt   (faces.txt from Tools/blender/hero_faces_uv.py)
import sys, math, numpy as np, cv2
from PIL import Image, ImageDraw
D = 'Assets/Benghazi/Resources/HeroOutfits/'
cx, cy = 0.006, 0.082          # the neck's line, Blender frame (Unity (-0.006, z -0.082)); the front is Blender -y
# the shirt's own collar top round the neck, 24 sectors of 15 degrees from the front (Assets/Editor/CollarMap.cs, 12 Dec 2026)
TOP = [1.511,1.537,1.561,1.575,1.588,1.599,1.602,1.600,1.600,1.591,1.583,1.600,1.590,1.605,1.599,1.600,1.594,1.586,1.598,1.593,1.579,1.547,1.543,1.528]
N = 4096; region = Image.new('L', (N, N), 0); dr = ImageDraw.Draw(region); nf = 0
for line in open(sys.argv[1]):
    a, b = line.split('|'); P = [tuple(map(float, t.split(','))) for t in a.split()]; U = [tuple(map(float, t.split(','))) for t in b.split()]
    mx = sum(p[0] for p in P) / len(P) - cx; my = sum(p[1] for p in P) / len(P) - cy; r = math.hypot(mx, my)
    if r < 0.047 or r > 0.24: continue
    a = math.degrees(math.atan2(-mx, -my)) % 360.0                  # Unity's angle round the neck: 0 the front, 90 his +x
    k = int(a // 15) % 24; f = (a - k * 15) / 15; top = TOP[k] * (1 - f) + TOP[(k + 1) % 24] * f
    if not all(1.36 < p[2] < top + 0.003 for p in P): continue
    dr.polygon([(u * N, (1 - v) * N) for u, v in U], fill=255); nf += 1
reg = cv2.dilate(np.asarray(region), np.ones((5, 5), np.uint8)) > 0
# (first look: inpainting skin texels. Wrong: the collar's texels were never recoloured - they are the desert sheet's own
#  cloth in the m81 and forest sheets too, so the three agree there, read as skin to the mask and to HeroHeads' cloth test.
#  Now: on the collar, where the three sheets agree, the desert texel is kept and each other sheet gets the colour that
#  desert colour has everywhere the sheets do differ - a table learnt from the rest of the shirt)
from scipy.spatial import cKDTree
def load(n): return np.asarray(Image.open(D + n + '.png').convert('RGB')).astype(np.float32)
def lum(a): return a[..., 0] * 0.2126 + a[..., 1] * 0.7152 + a[..., 2] * 0.0722
for sl in ['long', 'rolled']:
    t = {k: load(f'body_{k}_{sl}') for k in ['desert', 'm81', 'forest']}
    diff = np.maximum(np.abs(t['desert'] - t['m81']).max(-1), np.abs(t['desert'] - t['forest']).max(-1))
    same = reg & (diff < 14)
    # (third look, the game's own back view: the yoke under the collar, down to the carrier, kept torn pink and white teeth -
    #  the desert's light cloth never recoloured there either. The region runs from 1.36 m up to the collar's top in each
    #  sector, and only light, greyish texels are taken - the desert's pale cloth: never his skin (saturated), the leather
    #  straps or the dark chips)
    dsk = t['desert']; mxc = dsk.max(-1); sat = (mxc - dsk.min(-1)) / np.maximum(mxc, 1)
    same &= (lum(dsk) > 130) & (sat < 0.32)
    cloth = diff > 40
    # (second look: a table by colour gave every collar one flat olive - the other sheets' camouflage does not follow the
    #  desert's blobs. Now by rank: a collar texel as light as the q-th quantile of the desert shirt takes the colour of the
    #  q-th quantile of the other sheet's shirt (the mean of the texels round that rank), so the desert's blobs stay blobs,
    #  drawn in the other sheet's own colours and in its own shares; the rank read through a 9-texel median, so the weave's grain
    #  does not speckle)
    dl = lum(t['desert'][cloth]); dsort = np.sort(dl); q = np.searchsorted(dsort, lum(cv2.medianBlur(t['desert'].astype(np.uint8), 9).astype(np.float32))[same]) / len(dsort)
    print(sl, 'collar texels never recoloured', int(same.sum()))
    for k in ['m81', 'forest']:
        src = t[k][cloth]; o = np.argsort(lum(src)); srt = src[o]; cs = np.cumsum(np.vstack([np.zeros((1, 3)), srt]), 0)
        w = max(1, len(srt) // 400); ix = np.clip((q * (len(srt) - 1)).astype(np.int64), 0, len(srt) - 1)
        lo = np.clip(ix - w, 0, len(srt)); hi = np.clip(ix + w + 1, 0, len(srt))
        col = (cs[hi] - cs[lo]) / (hi - lo)[:, None]
        out = t[k].copy(); out[same] = col
        im = Image.open(D + f'body_{k}_{sl}.png'); mode = im.mode
        Image.fromarray(np.clip(out + 0.5, 0, 255).astype(np.uint8)).convert(mode).save(D + f'body_{k}_{sl}.png')
    mk = Image.open(D + f'skinmask_{sl}.png'); mm = np.asarray(mk.split()[0] if mk.mode in ('RGB', 'RGBA') else mk.convert('L')).copy()          # (red; run hero_throat_mask.py after: this writes one channel)
    small = cv2.resize(cv2.dilate(same.astype(np.uint8), np.ones((5, 5), np.uint8)), mk.size, interpolation=cv2.INTER_NEAREST) > 0
    mm[small] = 0; Image.fromarray(mm).save(D + f'skinmask_{sl}.png')
