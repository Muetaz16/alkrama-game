"""Remove the soft dark soot streaks and dark patches from a colour texture, keeping hard detail.

Soot on the city's facades is a soft, neutral darkening laid over the plaster (a multiply); windows, shutters,
exposed brick and small holes are hard-edged, very dark or coloured. The filter estimates, by normalized
convolution over the plaster only (neutral, not very dark, not a hard edge), the low-frequency light level of the
surface, and divides the darkening out where it is soft, so the plaster comes back to its own level while every
hard feature keeps its pixels.

clean(img, mode) -> img.   mode 'facade' (soot streaks over flat plaster) or 'atlas' (an AI atlas of patches:
every island brought to the surface's median level, the small black holes kept).
"""
import numpy as np
from PIL import Image
from scipy import ndimage as nd


def _lum(a):
    return 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]


def _nconv(v, w, s):
    return nd.gaussian_filter(v * w, s) / np.maximum(nd.gaussian_filter(w, s), 1e-4)


def clean(img, mode="facade", strength=1.0, lo=0.6):
    rgb = np.asarray(img.convert("RGB"), np.float32) / 255.0
    alpha = np.asarray(img)[..., 3] if img.mode == "RGBA" else None
    h, w = rgb.shape[:2]
    s = max(h, w) / 2048.0
    L = _lum(rgb)
    mx, mn = rgb.max(-1), rgb.min(-1)
    sat = (mx - mn) / np.maximum(mx, 1e-4)
    if mode == "atlas":
        # the patches' own level, at the scale of an island; the black holes (small, very dark) left out of it and kept
        hole = nd.binary_dilation(L < 0.08, iterations=max(1, int(2 * s)))
        wgt = (~hole).astype(np.float32)
        level = _nconv(L, wgt, 22 * s)
        target = np.median(L[~hole])
        gain = np.clip(target / np.maximum(level, 1e-3), lo, 3.0)      # lo 1.0: only the dark blotches are lifted, the light stone keeps its highlights
        gain = np.where(hole, 1.0, gain)
        gain = 1.0 + (gain - 1.0) * strength
        out = np.clip(rgb * gain[..., None], 0, 1)
        # the maroon islands: their colour pulled half way to the surface's mean hue
        mean = np.array([np.median(rgb[..., c][~hole]) for c in range(3)], np.float32)
        hue = rgb / np.maximum(L[..., None], 1e-3); mhue = mean / max(_lum(mean[None, None])[0, 0], 1e-3)
        lvl = _lum(out)[..., None]
        out = np.where(hole[..., None], out, np.clip(lvl * (0.5 * hue + 0.5 * mhue), 0, 1))
    else:
        # the plaster's own colour: the commonest bright neutral of the sheet
        bright = (L > np.percentile(L, 60)) & (sat < 0.25)
        pc = np.median(rgb[bright], 0); pl = float(_lum(pc[None, None])[0, 0])
        chroma = rgb / np.maximum(L[..., None], 1e-3); pch = pc / max(pl, 1e-3)
        same = np.abs(chroma - pch).max(-1) < 0.12                                  # plaster-coloured (soot keeps the hue)
        usable = same & (L > 0.12)                                                    # not the windows, the holes
        # the darkening field, on a quarter-size grid: a masked median wider than a debris chip, narrower than a streak
        k = 4; Ls = L[::k, ::k]; us = usable[::k, ::k].astype(np.float32)
        ratio = np.clip(Ls / pl, 0.05, 1.2)
        filled = np.where(us > 0, ratio, _nconv(ratio, us, 6))
        med = nd.median_filter(filled, size=int(9 * s) | 1)
        med = nd.gaussian_filter(np.clip(med, 0.2, 1.0), 2.5 * s)
        F = nd.zoom(med, (h / med.shape[0], w / med.shape[1]), order=1)[:h, :w]
        F = np.clip(F, 0.2, 1.0)
        F = 1.0 - (1.0 - F) * strength
        out = np.clip(rgb / F[..., None], 0, 1)
    o = (out * 255 + 0.5).astype(np.uint8)
    res = Image.fromarray(o, "RGB")
    if alpha is not None:
        res = Image.merge("RGBA", (*res.split(), Image.fromarray(alpha)))
    return res
