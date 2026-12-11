# De-lighting the hero's uniform sheets (owner, 11 Dec 2026, his close-up over the shoulder: "soot" on the shirt's shoulder,
# under the carrier's straps and in the folds - shading Meshy baked into the colour, darkened again by the game's own light).
#
#   python Tools/delight_sheets.py <sheet.png> [<sheet.png> ...] [--report]          (the shading: measured, nothing to lift on the hero's sheets)
#   python Tools/delight_sheets.py --seams <sheet.png> [...] [--report]              (the dark rims and the black padding round the islands)
#
# The camouflage itself must not be flattened: its dark blotches are colour, not shade. So each texel is first put in its
# colour class (k-means in Lab, 7 classes: the print's three or four colours, skin, the kit's tans and greens) and its
# lightness divided by its class's median - what is left is the shading alone. That is spread over its own UV island
# (a normalised blur, 1/40 of the sheet: no shade crosses an island's edge) and where it falls under 0.85 the texel is
# lifted toward it, never by more than x1.35. Highlights, the print's colours and the fine detail (weave, stitching)
# stay as they are. Black padding between the islands is left alone.
import sys, numpy as np
from PIL import Image
from scipy import ndimage
from scipy.cluster.vq import kmeans2

def srgb_to_lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)

def lab_L(rgb):
    lin = srgb_to_lin(rgb); Y = lin @ np.array([0.2126, 0.7152, 0.0722])
    return np.where(Y > 0.008856, 116 * np.cbrt(Y) - 16, 903.3 * Y), lin

def run(path, report):
    im = Image.open(path).convert('RGBA'); full = np.asarray(im).astype(np.float32) / 255; N = full.shape[0]
    rgb = full[..., :3]; S = 1024; small = np.asarray(im.convert('RGB').resize((S, S), Image.BILINEAR)).astype(np.float32) / 255
    paint = small.max(-1) > 0.05
    L, lin = lab_L(small)
    # colour classes on chroma + lightness (a, b from a cheap opponent transform: enough to part the print's colours)
    a = small[..., 0] - small[..., 1]; b = (small[..., 0] + small[..., 1]) / 2 - small[..., 2]
    feats = np.stack([L / 100, a * 2, b * 2], -1)[paint]
    rng = np.random.default_rng(7); idx = rng.choice(len(feats), min(60000, len(feats)), replace=False)
    cent, _ = kmeans2(feats[idx], 7, minit='++', seed=7)
    lab_ = np.argmin(((feats[:, None, :] - cent[None]) ** 2).sum(-1), 1)
    cls = np.full(paint.shape, -1); cls[paint] = lab_
    norm = np.ones_like(L)
    for k in range(7):
        m = cls == k
        if m.sum() < 50: continue
        norm[m] = L[m] / max(np.median(L[m]), 1e-3)
    # islands, and the shading spread within each
    isl, n = ndimage.label(paint)
    sig = S / 40
    num = ndimage.gaussian_filter(np.where(paint, norm, 0), sig); den = ndimage.gaussian_filter(paint.astype(np.float32), sig)
    shade = num / np.maximum(den, 1e-3)
    lift = np.where(paint & (shade < 0.85), np.clip((0.85 / np.maximum(shade, 1e-3)) ** 0.8, 1, 1.35), 1.0).astype(np.float32)
    lift = ndimage.gaussian_filter(lift, 2)
    liftB = np.asarray(Image.fromarray(lift).resize((N, N), Image.BILINEAR))
    paintB = full[..., :3].max(-1) > 0.05
    out = full.copy(); out[..., :3] = np.where(paintB[..., None], np.clip(rgb * liftB[..., None], 0, 1), rgb)
    lifted = (liftB > 1.02) & paintB
    dark_before = ((rgb.mean(-1) < 0.10) & paintB).mean() / max(paintB.mean(), 1e-6)
    dark_after = ((out[..., :3].mean(-1) < 0.10) & paintB).mean() / max(paintB.mean(), 1e-6)
    print(f"[delight] {path}: {n} islands, {lifted.mean() * 100:.1f}% of the sheet lifted (at most x{liftB.max():.2f}); "
          f"texels under 0.10: {dark_before * 100:.2f}% -> {dark_after * 100:.2f}%; shade p5 {np.percentile(shade[paint], 5):.2f}")
    if not report: Image.fromarray((out * 255 + 0.5).astype(np.uint8), 'RGBA').save(path)

def seams(path, report):
    """THE SEAMS (11 Dec 2026): every island of the sheet is ringed by a line of dark texels and sits in black padding - in the
    game, through the filter and the mip levels, a dark line along every seam (the shoulders, the carrier's edges, the neck).
    A texel within 3 of the island's edge darker than 0.8 of the cloth 4-8 texels in takes that cloth's colour; the
    padding takes its nearest island's, so no level of the mip chain draws black into a seam."""
    im = Image.open(path).convert('RGBA'); px = np.asarray(im).astype(np.float32) / 255; rgb = px[..., :3]
    paint = rgb.max(-1) > 0.05
    d, _ = ndimage.distance_transform_edt(paint), None
    inner = paint & (d >= 4) & (d <= 8)
    _, ind = ndimage.distance_transform_edt(~inner, return_indices=True)
    ref = rgb[ind[0], ind[1]]
    L = rgb.mean(-1); Lr = ref.mean(-1)
    rim = paint & (d <= 3) & (L < 0.8 * Lr)
    out = px.copy(); k = np.clip((0.8 * Lr - L) / np.maximum(0.8 * Lr, 1e-3) * 2.5, 0, 1)[..., None]
    out[..., :3] = np.where(rim[..., None], rgb * (1 - k) + ref * k, rgb)
    _, ind2 = ndimage.distance_transform_edt(~paint, return_indices=True)
    out[..., :3] = np.where(paint[..., None], out[..., :3], out[ind2[0], ind2[1], :3])
    print(f"[seams] {path}: {rim.sum()} rim texels darker than the cloth inside them lifted ({rim.sum() / paint.sum() * 100:.2f}% of the painted), "
          f"{(~paint).sum()} texels of black padding filled from their islands ({(~paint).mean() * 100:.1f}% of the sheet)")
    if not report: Image.fromarray((out * 255 + 0.5).astype(np.uint8), 'RGBA').save(path)

if __name__ == '__main__':
    if '--seams' in sys.argv:
        for p in [a for a in sys.argv[1:] if not a.startswith('--')]: seams(p, '--report' in sys.argv)
        sys.exit(0)
    rep = '--report' in sys.argv
    for p in [a for a in sys.argv[1:] if not a.startswith('--')]: run(p, rep)
