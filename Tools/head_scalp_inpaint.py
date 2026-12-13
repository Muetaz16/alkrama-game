# The bare back of the skull painted with his own hair (owner, 12 Dec 2026, the hard reset: "a black hole in the back of
# Bazaza's head"). The scans of hero_0_main and hero_3 have no back to the skull: the build closes the hole, but the bake has
# no colour to read there and leaves it near black. On his scalp (triangles over 55% of the head's height, or behind the
# ears over 40%), each bare patch (his scalp's triangles whose texels average under 20 of 255) is stamped over with his own hair from the nearest place on
# the sheet where a patch of the same shape lies wholly on his hair (14-75), its edge feathered over 4 texels.
# python Tools/head_scalp_inpaint.py D:/Alkarama/heads_build hero_0_main hero_3
import sys, struct, numpy as np, cv2
from PIL import Image
src = sys.argv[1]
for key in sys.argv[2:]:
    f = open(f'{src}/{key}.bin', 'rb'); m, nP, nT = struct.unpack('<4sii', f.read(12))
    P = np.frombuffer(f.read(12 * nP), np.float32).reshape(-1, 3); f.read(12 * nP); UV = np.frombuffer(f.read(8 * nP), np.float32).reshape(-1, 2); T = np.frombuffer(f.read(12 * nT), np.int32).reshape(-1, 3)
    path = f'{src}/{key}_albedo.png'; im = Image.open(path); mode = im.mode; A = np.asarray(im.convert('RGB')).copy(); H, W = A.shape[:2]
    ymin, ymax = P[:, 1].min(), P[:, 1].max(); h = ymax - ymin; zc = np.median(P[:, 2])
    cov = np.zeros((H, W), np.uint8); scalp = np.zeros((H, W), np.uint8)
    for t in T:
        pts = np.round(np.stack([UV[t, 0] * W, (1 - UV[t, 1]) * H], -1) - 0.5).astype(np.int32)
        cv2.fillConvexPoly(cov, pts, 1); c = P[t].mean(0)
        if c[1] > ymin + 0.55 * h or (c[2] < zc and c[1] > ymin + 0.40 * h): cv2.fillConvexPoly(scalp, pts, 1)
    lum = A @ np.array([0.2126, 0.7152, 0.0722]); sk = (scalp > 0) & (cov > 0)
    # (first look: a third of the scalp's median took his real dark hair for bare, and skin for hair. Bare is what the bake
    #  left with nothing - under 10 of 255; hair to stamp from is 14-75 and away from bare)
    #  (third look: the lid's triangles are small islands of their own on the sheet, 60 texels each - no blob test finds
    #  them. Bare is by the triangle: one of his scalp whose texels average under 20 is bare, every texel of it)
    med = np.median(lum[sk & (lum > 14) & (lum < 75)]); dark = np.zeros((H, W), np.uint8); tm = np.zeros((H, W), np.uint8)
    for t in T:
        c = P[t].mean(0)
        if not (c[1] > ymin + 0.55 * h or (c[2] < zc and c[1] > ymin + 0.40 * h)): continue
        pts = np.round(np.stack([UV[t, 0] * W, (1 - UV[t, 1]) * H], -1) - 0.5).astype(np.int32)
        x0, y0 = np.maximum(pts.min(0), 0); x1, y1 = np.minimum(pts.max(0) + 1, [W, H])
        if x1 <= x0 or y1 <= y0: continue
        tm[y0:y1, x0:x1] = 0; cv2.fillConvexPoly(tm, pts, 1); sel = tm[y0:y1, x0:x1] > 0
        if sel.any() and lum[y0:y1, x0:x1][sel].mean() < 20: dark[y0:y1, x0:x1][sel] = 1
    dark = cv2.dilate(dark, np.ones((3, 3), np.uint8)) & cov
    good = sk & (lum > 14) & (lum < 75) & ~cv2.dilate(dark, np.ones((9, 9), np.uint8)).astype(bool)
    n, lab, stats, _ = cv2.connectedComponentsWithStats(dark.astype(np.uint8), 8)
    out = A.astype(np.float32); done = 0; px = 0
    for i in range(1, n):
        x, y, w, hh, area = stats[i]
        if area < 20: continue
        reg = lab[y:y + hh, x:x + w] == i; best = None; bestf = 0.0
        for r in range(8, max(W, H), 8):
            for ang in np.linspace(0, 2 * np.pi, max(8, r // 4), endpoint=False):
                dx, dy = int(r * np.cos(ang)), int(r * np.sin(ang)); x2, y2 = x + dx, y + dy
                if x2 < 0 or y2 < 0 or x2 + w > W or y2 + hh > H: continue
                fr = good[y2:y2 + hh, x2:x2 + w][reg].mean()
                if fr > bestf: bestf, best = fr, (x2, y2)
                if fr > 0.9: break
            if bestf > 0.9 or (r > 600 and bestf > 0.3): break
        if not best: continue
        # (a big patch with no place on the sheet wholly of hair the same shape: the best place found is stamped where it is
        #  hair, and what is left is inpainted from round it afterwards)
        x2, y2 = best; mask = (lab == i).astype(np.float32); srcg = good[y2:y2 + hh, x2:x2 + w].astype(np.float32)
        soft = cv2.GaussianBlur(cv2.dilate(mask, np.ones((5, 5), np.uint8)), (9, 9), 0)[y:y + hh, x:x + w] * srcg; soft = soft[..., None]
        sub = out[y:y + hh, x:x + w]; sub[:] = sub * (1 - soft) + A[y2:y2 + hh, x2:x2 + w].astype(np.float32) * soft
        done += 1; px += int(area)
    left = (dark > 0) & ((out @ np.array([0.2126, 0.7152, 0.0722])) < 20)
    o8 = np.clip(out + 0.5, 0, 255).astype(np.uint8)
    if left.any(): o8 = cv2.inpaint(np.ascontiguousarray(o8[..., ::-1]), left.astype(np.uint8) * 255, 6, cv2.INPAINT_TELEA)[..., ::-1]
    print(f'[scalp] {key}: {int(left.sum())} bare texels left after the stamps, inpainted')
    Image.fromarray(np.ascontiguousarray(o8)).convert(mode).save(path)
    print(f'[scalp] {key}: hair median {med:.0f}; {done} bare patches ({px} texels) stamped with his own hair')
