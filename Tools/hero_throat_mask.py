"""The throat's own mask (owner, 12 Dec 2026: "fix the seam" - the body's throat in the shirt's V, his skin by the body's sheet
times his tone, rendered redder and lighter or darker than the head's neck over it: a colour line where the head ends).
The skin mask sheets keep their skin in red (and blue); green is the throat: the front of the body's neck, 1.43-1.61 m,
|x| < 7.5 cm, feathered, times the skin. CharacterSkin puts the man's _NeckToneShift on it (CharacterHeads, per hero).
usage: python Tools/hero_throat_mask.py faces.txt   (faces.txt from Tools/blender/hero_faces_uv.py)"""
import sys, numpy as np, cv2
D = 'Assets/Benghazi/Resources/HeroOutfits/'
P, U = [], []
for l in open(sys.argv[1]):
    a, b = l.split('|'); P.append([list(map(float, t.split(','))) for t in a.split()]); U.append([list(map(float, t.split(','))) for t in b.split()])
P = np.array(P); U = np.array(U); c = P.mean(1)
sel = (c[:, 2] > 1.43) & (c[:, 2] < 1.61) & (np.abs(c[:, 0]) < 0.075) & (c[:, 1] < 0.06)
for sl in ('rolled', 'long'):
    p = D + f'skinmask_{sl}.png'; im = cv2.imread(p, cv2.IMREAD_UNCHANGED)
    sk = im if im.ndim == 2 else im[:, :, 0]          # (blue keeps the sheets' own skin, before any raising: re-runnable)
    H, W = sk.shape; th = np.zeros((H, W), np.float32)
    for t in np.where(sel)[0]:
        k = np.clip((c[t, 2] - 1.43) / 0.05, 0, 1)          # (eased in over the V's bottom 5 cm)
        m = np.zeros((H, W), np.uint8); cv2.fillPoly(m, [np.int32([[u * W, (1 - v) * H] for u, v in U[t]])], 1)
        th[m > 0] = np.maximum(th[m > 0], k)
    # (hp151: times the skin mask itself the throat came out marbled - the mask is cellular there, half its texels skin,
    #  the sheets' agreement test - and the tone with it. The skin's share is read smooth, and inside the throat the skin
    #  mask is raised to it: one even skin, one even shift)
    sks = np.clip(cv2.GaussianBlur(sk.astype(np.float32) / 255, (0, 0), 6.0) * 2.2, 0, 1)
    th = cv2.GaussianBlur(th, (0, 0), 3.0) * sks
    skn = np.maximum(sk.astype(np.float32), th * 255).astype(np.uint8)
    out = np.dstack([sk, np.clip(th * 255, 0, 255).astype(np.uint8), skn])          # B: the sheets' own skin, G: the throat, R: the skin as drawn
    cv2.imwrite(p, out); print(sl, 'throat texels', int((th > 0.05).sum()))
