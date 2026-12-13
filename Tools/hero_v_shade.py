"""The throat in the shirt's V shaded as a real one is (owner, 12 Dec 2026, the hard reset, macro hp147: the body's own skin in
the V stood L* 70 in the render against the head's neck at 35 - it faces the key light, a real throat sits in the chin's
shadow). The skin texels (skinmask) of the body's front neck, 1.44-1.57 m, |x| < 6 cm, are darkened in every sheet:
x0.62 at the top, x0.85 at the foot of the V, feathered. Run once on the sheets as they are; usage:
    python Tools/hero_v_shade.py faces.txt   (faces.txt from Tools/blender/hero_faces_uv.py)"""
import sys, numpy as np, cv2
D = 'Assets/Benghazi/Resources/HeroOutfits/'
P, U = [], []
for l in open(sys.argv[1]):
    a, b = l.split('|'); P.append([list(map(float, t.split(','))) for t in a.split()]); U.append([list(map(float, t.split(','))) for t in b.split()])
P = np.array(P); U = np.array(U); c = P.mean(1)
sel = (c[:, 2] > 1.44) & (c[:, 2] < 1.57) & (np.abs(c[:, 0]) < 0.06) & (c[:, 1] < 0.045)
for sl in ('rolled', 'long'):
    sk = cv2.imread(D + f'skinmask_{sl}.png', -1); sk = sk if sk.ndim == 2 else sk[:, :, 2]          # (red: green is the throat - hero_throat_mask.py); H, W = sk.shape
    f = np.ones((H, W), np.float32); acc = np.zeros((H, W), np.float32)
    for t in np.where(sel)[0]:
        k = 0.85 - 0.23 * np.clip((c[t, 2] - 1.44) / 0.10, 0, 1)
        pts = np.int32([[u * W, (1 - v) * H] for u, v in U[t]])
        m = np.zeros((H, W), np.uint8); cv2.fillPoly(m, [pts], 1)
        f[m > 0] = np.minimum(f[m > 0], k); acc[m > 0] = 1
    f = cv2.GaussianBlur(f, (0, 0), 3); f = 1 - (1 - f) * (sk.astype(np.float32) / 255)
    print(sl, 'texels shaded', int((f < 0.99).sum()))
    for kind in ('desert', 'm81', 'forest'):
        p = D + f'body_{kind}_{sl}.png'; im = cv2.imread(p, cv2.IMREAD_UNCHANGED).astype(np.float32)
        g = cv2.resize(f, (im.shape[1], im.shape[0]), interpolation=cv2.INTER_LINEAR)
        im[:, :, :3] *= g[:, :, None]; cv2.imwrite(p, np.clip(im, 0, 255).astype(np.uint8))
