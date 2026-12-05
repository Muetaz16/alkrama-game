# The pale patches left on the player body's albedo after the bake (player_body.py): the Dec 4 scan's white T-shirt
# still shows on the shoulders and the upper arms - a near-white island the shirt toning does not reach. In first
# person they filled the bottom of the view with the arms spread on a machine gun's bipod; in third person a white
# lump sat on the right shoulder.
# Each such pixel (bright, hardly any colour, not skin) is laid over with the uniform's own camouflage, taken from
# the largest piece of plain camo on the same sheet and mirror-tiled so no seam shows; the edge of the patch is
# blended over a few pixels. Run after every bake:
#   python Tools/blender/albedo_pale_fix.py Assets/Benghazi/Characters/Player/PlayerBody_Albedo.png
import sys
import numpy as np
from PIL import Image, ImageFilter


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def fix(path, out=None):
    a = np.asarray(Image.open(path).convert('RGB')).astype(np.float32)
    H, W = a.shape[:2]
    lum = a.mean(2); mx = a.max(2); mn = a.min(2); sat = (mx - mn) / np.maximum(mx, 1)
    skin = (a[..., 0] > a[..., 1] + 25) & (a[..., 0] > a[..., 2] + 35)
    cloth = (lum > 40) & (lum < 165) & ~skin
    # the swatch: a square that is all camo cloth (no empty sheet, no skin, nothing pale)
    N = 200; best = None
    for y in range(0, H - N, 40):
        for x in range(0, W - N, 40):
            f = cloth[y:y + N, x:x + N].mean()
            if f > 0.995 and (best is None or f > best[0]): best = (f, y, x)
    if best is None: raise SystemExit('no plain camouflage on the sheet to take a swatch from')
    _, y0, x0 = best; sw = a[y0:y0 + N, x0:x0 + N]
    sw = np.concatenate([sw, sw[:, ::-1]], 1); sw = np.concatenate([sw, sw[::-1]], 0)
    tile = np.tile(sw, (H // (2 * N) + 1, W // (2 * N) + 1, 1))[:H, :W]
    # the pale cloth, grown a little over its pale rim and feathered
    w = smooth(140, 180, lum) * (1 - smooth(0.18, 0.26, sat)) * (~skin)
    m = Image.fromarray((w * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(9)).filter(ImageFilter.GaussianBlur(3))
    w = np.asarray(m).astype(np.float32) / 255 * (lum > 40) * (~skin)
    b = a * (1 - w[..., None]) + tile * w[..., None]
    Image.fromarray(np.clip(b, 0, 255).astype(np.uint8)).save(out or path)
    return int((w > 0.05).sum())


if __name__ == '__main__':
    n = fix(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
    print(f'pale cloth laid over with camouflage: {n} pixels')
