"""lighting_metrics.py - numbers for a game shot of a time of day, and for a reference picture, side by side
(owner's lighting brief, 15 Dec 2026: "no judgement by eye alone").

    python Tools/lighting_metrics.py shot.png [shot2.png ...] [--ref ref.png] [--box name=x0,y0,x1,y1 ...] [--hud] [--md out.md]

Per picture:
  clipped   share of pixels with a channel at 254 or more, the sun's disc left out (the largest clipped blob in the top half
            of the frame, if it is under 2 % of the frame), target < 0.5 %
  crushed   share of pixels whose luma is 3/255 or less, target < 1 %
  sky       mean sRGB of the sky band: the top 12 % of the rows (the minimap's quarter on the left left out with --hud)
  lit/shade mean sRGB of the sunlit and the shaded stone: under the horizon and left of the first-person gun (x < 55 %, y 45-88 %),
            the pixels of low saturation (stone, plaster, asphalt) split at their luma's 85th and 20th percentiles - a proxy
            for sun against shade, not a mask of the shadows; or the
            boxes given as --box lit=... --box shade=... (fractions of the width and height)
  sun/shade stops   log2 of the linear luminance of lit over shade (the brief's table: dawn 1.0-1.5, noon 2.0-2.5,
            late afternoon ~2.0, sunset 1.5-2.0)
With --ref, the same numbers for the reference and the difference of each region's colour as CIE76 delta E (Lab, D65).
A delta E under ~5 reads as the same colour side by side, over ~12 as a different one.
"""
import sys, argparse
import numpy as np
from PIL import Image
from scipy import ndimage

def srgb_to_lin(c):
    c = np.asarray(c, float) / 255.0
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)

def lab(rgb):
    l = srgb_to_lin(rgb)
    M = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = M @ l / np.array([0.95047, 1.0, 1.08883])
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.array([116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])])

def box_mask(shape, b):
    h, w = shape; m = np.zeros((h, w), bool)
    m[int(b[1] * h):int(b[3] * h), int(b[0] * w):int(b[2] * w)] = True
    return m

def measure(path, boxes, hud):
    im = np.asarray(Image.open(path).convert("RGB")).astype(np.float32); h, w, _ = im.shape
    mx = im.max(2); luma = 0.2126 * im[..., 0] + 0.7152 * im[..., 1] + 0.0722 * im[..., 2]
    valid = np.ones((h, w), bool)
    if hud:   # the minimap, the squad list and the ammo counter
        valid &= ~box_mask((h, w), (0, 0, 0.27, 0.40)); valid &= ~box_mask((h, w), (0, 0.80, 0.35, 1)); valid &= ~box_mask((h, w), (0, 0.88, 1, 1))
        valid &= ~box_mask((h, w), (0.72, 0, 1, 0.09))      # (the kill counter; the help line across the bottom)
    clip = (mx >= 254) & valid
    lab_, n = ndimage.label(clip & box_mask((h, w), (0, 0, 1, 0.5)))
    sun = 0
    if n:
        sizes = ndimage.sum(np.ones_like(lab_), lab_, range(1, n + 1)); k = int(np.argmax(sizes))
        if sizes[k] < 0.02 * h * w: clip &= lab_ != k + 1; sun = int(sizes[k])
    r = {"file": path.replace("\\", "/").split("/")[-1], "size": f"{w}x{h}",
         "clipped %": 100 * clip.sum() / valid.sum(), "sun px": sun,
         "crushed %": 100 * ((luma <= 3) & valid).sum() / valid.sum()}
    sky = box_mask((h, w), (0.27 if hud else 0, 0, 1, 0.12)) & valid
    r["sky"] = im[sky].mean(0)
    if "lit" in boxes and "shade" in boxes:
        lit, shade = box_mask((h, w), boxes["lit"]), box_mask((h, w), boxes["shade"])
    else:
        sat = (mx - im.min(2)) / np.maximum(mx, 1)
        # (the ground and the walls left of the first-person gun, under the horizon)
        area = box_mask((h, w), (0, 0.45, 0.55, 0.88)) | box_mask((h, w), (0.55, 0.45, 1, 0.55))
        cand = area & valid & (sat < 0.30) & (mx < 254) & (luma > 3)
        if cand.sum() < 100: cand = area & valid
        lo, hi = np.percentile(luma[cand], [20, 85])
        lit, shade = cand & (luma >= hi), cand & (luma <= lo)
    r["lit"], r["shade"] = im[lit].mean(0), im[shade].mean(0)
    Y = lambda c: float(np.dot(srgb_to_lin(c), [0.2126, 0.7152, 0.0722]))
    r["stops"] = float(np.log2(max(Y(r["lit"]), 1e-6) / max(Y(r["shade"]), 1e-6)))
    return r

def fmt(c): return "%d/%d/%d" % tuple(np.round(c).astype(int))

def main():
    ap = argparse.ArgumentParser(); ap.add_argument("shots", nargs="+"); ap.add_argument("--ref"); ap.add_argument("--box", action="append", default=[])
    ap.add_argument("--hud", action="store_true"); ap.add_argument("--md")
    a = ap.parse_args()
    boxes = {k: tuple(float(v) for v in s.split(",")) for k, s in (b.split("=") for b in a.box)}
    ref = measure(a.ref, boxes, False) if a.ref else None
    rows = ["| picture | size | clipped % (sun px) | crushed % | sky | lit stone | shaded stone | sun/shade stops |" + (" dE sky / lit / shade |" if ref else ""),
            "|---|---|---|---|---|---|---|---|" + ("---|" if ref else "")]
    for p in ([a.ref] if ref else []) + a.shots:
        r = ref if (ref and p == a.ref) else measure(p, boxes, a.hud)
        line = f"| {r['file']}{' (reference)' if r is ref else ''} | {r['size']} | {r['clipped %']:.2f} ({r['sun px']}) | {r['crushed %']:.2f} | {fmt(r['sky'])} | {fmt(r['lit'])} | {fmt(r['shade'])} | {r['stops']:.2f} |"
        if ref: line += " - |" if r is ref else " %.1f / %.1f / %.1f |" % tuple(float(np.linalg.norm(lab(r[k]) - lab(ref[k]))) for k in ("sky", "lit", "shade"))
        rows.append(line)
    out = "\n".join(rows); print(out)
    if a.md: open(a.md, "w", encoding="utf-8", newline="\n").write(out + "\n")

if __name__ == "__main__":
    main()
