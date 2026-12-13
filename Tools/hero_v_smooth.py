"""The throat in the V smooth (owner's macro, hp149: the body's own throat, now kept still in the V, read as wavy plastic -
Meshy bakes its folds and light into the albedo). The skin texels of the front neck, 1.44-1.58 m, |x| < 6.5 cm, take a wide
blur of the skin alone (normalised over the skin mask, sigma 14 px at 4096: no cloth bleeds in), feathered at the edge,
in every sheet. Run after hero_v_shade.py; usage: python Tools/hero_v_smooth.py faces.txt"""
import sys, numpy as np, cv2
D = 'Assets/Benghazi/Resources/HeroOutfits/'
P, U = [], []
for l in open(sys.argv[1]):
    a, b = l.split('|'); P.append([list(map(float, t.split(','))) for t in a.split()]); U.append([list(map(float, t.split(','))) for t in b.split()])
P = np.array(P); U = np.array(U); c = P.mean(1)
sel = (c[:, 2] > 1.44) & (c[:, 2] < 1.58) & (np.abs(c[:, 0]) < 0.065) & (c[:, 1] < 0.05)
for sl in ('rolled', 'long'):
    m0 = cv2.imread(D + f'skinmask_{sl}.png', -1); sk0 = m0 if m0.ndim == 2 else m0[:, :, 0]; th0 = None if m0.ndim == 2 else m0[:, :, 1]          # (the colour from the skin texels, red; the region the throat's, green)          # (red: green is the throat)
    for kind in ('desert', 'm81', 'forest'):
        p = D + f'body_{kind}_{sl}.png'; im = cv2.imread(p, cv2.IMREAD_UNCHANGED); H, W = im.shape[:2]
        sk = cv2.resize(sk0, (W, H)).astype(np.float32) / 255
        reg = np.zeros((H, W), np.uint8)
        for t in np.where(sel)[0]:
            cv2.fillPoly(reg, [np.int32([[u * W, (1 - v) * H] for u, v in U[t]])], 1)
        reg = cv2.GaussianBlur(cv2.dilate(reg, np.ones((9, 9), np.uint8)).astype(np.float32), (0, 0), 6)
        # (hp151: every texel of the throat, not the skin mask's alone - the mask is cellular there and the throat's skin is
        #  now all of it, hero_throat_mask.py: the texels between took the skin's blur too, or the cloth's flecks showed)
        if th0 is not None: reg = np.maximum(reg * np.clip(cv2.GaussianBlur(sk, (0, 0), 6.0 * W / 1024) * 2.2, 0, 1), cv2.resize(th0, (W, H)).astype(np.float32) / 255)
        f = im[:, :, :3].astype(np.float32); sg = 14 * W / 4096
        num = cv2.GaussianBlur(f * sk[:, :, None], (0, 0), sg); den = cv2.GaussianBlur(sk, (0, 0), sg)[:, :, None]
        sm = num / np.maximum(den, 1e-3)
        f = f * (1 - reg[:, :, None]) + sm * reg[:, :, None]
        im[:, :, :3] = np.clip(f, 0, 255).astype(np.uint8); cv2.imwrite(p, im)
        print(kind, sl, 'texels smoothed', int((reg > 0.05).sum()))
