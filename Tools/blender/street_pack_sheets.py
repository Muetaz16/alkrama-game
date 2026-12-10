# The street pack's sheets for Unity, after prep_street_pack.py. Plain Python (numpy, OpenCV).
#   python -I Tools/blender/street_pack_sheets.py <prep dir> <Assets out dir> [name ...]
# From each piece's baked sheets (<name>_bake_base/normal/rough/metal.png, on LOD0's new UVs):
#   <name>_base.jpg   - base colour: makers' badges painted out (the middle of every vehicle's grille and tail), the
#                       slogans and foreign script sprayed on the first container painted out, and a light coat of the
#                       Corniche's dust on what faces up (the same dust on every piece: they stand in one street)
#   <name>_normal.jpg - the normal map (tangent space, Y up: as Unity reads it)
#   <name>_ms.png     - URP's metallic map: R metallic, G occlusion (1: none baked), A smoothness; the dust dulls it
import sys, os, json, numpy as np, cv2
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import vehicle_paint as vp

DUST = np.array([0.66, 0.60, 0.50], np.float32)        # Benghazi's pale sand (RGB)

# ---------------------------------------------------------------- the polish pass (owner, Dec 2026)
# What each kind of surface is, as PBR: smoothness (lowest, highest) once the bake's own spread is laid across it, and
# whether any of it may be metal. Measured before: the barriers' concrete ran to 0.55 smooth (plastic), the burnt wrecks
# 0.33 (a wet shine on char), the drums 62 % metal (painted steel is paint), car_destroyed 69 % metal (rust is not metal).
SURF = {
    'barriers_intact': (0.05, 0.13, False), 'barriers_damaged': (0.05, 0.13, False), 'rubble': (0.05, 0.12, False),
    'sandbags': (0.05, 0.15, False), 'containers': (0.14, 0.28, True), 'barrels': (0.14, 0.28, True),
    'wreck_cars': (0.10, 0.26, True), 'telecom_tower': (0.30, 0.48, True),
}
BURNT = ('car_burnt', 'car_accent_burnt', 'car_destroyed', 'bus_wreck_rusty')      # char and rust: (0.04, 0.12), no metal

def delight(rgb, ao, used):
    """The light Meshy painted into the colour taken back out, gently: what the baked occlusion says is shadow lifted by
    half of it; then a soft knee at each end - nothing under 0.045 (a dead black, not a burnt panel: char is 0.04-0.05),
    nothing past 0.80 (a studio's white highlight, not paint) - each texel scaled as a whole, so its hue stays."""
    L = rgb @ np.array([0.2126, 0.7152, 0.0722], np.float32)
    lift = 1.0 / np.clip(1.0 - 0.5 * (1.0 - ao), 0.55, 1.0)
    L1 = L * lift
    lo_k, hi_k = 0.09, 0.70
    L2 = np.where(L1 < lo_k, 0.045 + L1 * 0.5, L1)
    L2 = np.where(L2 > hi_k, hi_k + (L2 - hi_k) * 0.5, L2); L2 = np.minimum(L2, 0.80)
    k = np.where(used, L2 / np.maximum(L, 1e-4), 1.0)
    out = rgb * k[..., None]
    # the chroma held a little under the camera's: a documentary street, not a toy box
    g = out @ np.array([0.2126, 0.7152, 0.0722], np.float32); out = g[..., None] + (out - g[..., None]) * 0.9
    return np.clip(out, 0, 1), float((L[used] < 0.045).mean()), float((L2[used] < 0.045).mean()), float((L[used] > 0.80).mean())

def badge_boxes(info):
    """A vehicle's badge places (Blender frame: front -Y): the middle of the grille and of the tail."""
    if info['cat'] != 'wreck_cars': return []
    W, L, H = info['size']; y0, y1 = -L / 2, L / 2
    return [((-0.22, 0.22), (y0 - 0.05, y0 + 0.30), (0.30 * H, 0.75 * H)),
            ((-0.30, 0.30), (y1 - 0.30, y1 + 0.05), (0.35 * H, 0.80 * H))]

def fill(img, hole, used):
    """The holes filled from the clean texels round them only (a blur weighted by what is clean, finer first): neither
    what was painted out nor the bake's margins bleed back in."""
    src = (used & ~hole).astype(np.float32); out = img.astype(np.float32); left = hole.copy()
    for sg in (4, 12, 36, 100):
        num = cv2.GaussianBlur(img.astype(np.float32) * src[..., None], (0, 0), sg); den = cv2.GaussianBlur(src, (0, 0), sg)
        ok = left & (den > 0.08); out[ok] = num[ok] / den[ok, None]; left &= ~ok
    return np.clip(out + 0.5, 0, 255).astype(np.uint8)

def run(name, prep, dst):
    info = json.load(open(f'{prep}/{name}.json')); R = info['tex']; vp.R = R
    rd = lambda k, flag=cv2.IMREAD_COLOR: cv2.imread(f'{prep}/{name}_bake_{k}.png', flag)
    base = rd('base'); nmap = rd('normal'); rough = rd('rough', cv2.IMREAD_GRAYSCALE); metal = rd('metal', cv2.IMREAD_GRAYSCALE)
    aop = f'{prep}/{name}_bake_ao.png'
    ao = cv2.imread(aop, cv2.IMREAD_GRAYSCALE).astype(np.float32) / 255 if os.path.exists(aop) else np.ones(rough.shape, np.float32)
    T = dict(np.load(f'{prep}/{name}_tris.npz')); part, pos, nrm = vp.raster(T)
    used = part >= 0
    f, lum, sat = vp.hsv(base[..., ::-1])
    hole = np.zeros((R, R), bool)
    for b in badge_boxes(info): hole |= vp.in_box(pos, b) & used
    if name == 'car_opel_white_wrecked':
        # a crown sprayed on the left rear door: grey strokes on the white skin (the black rubbing strip across it, darker
        # than the paint, stays)
        box = vp.in_box(pos, ((-9, -0.55), (0.38, 1.25), (0.22, 0.97))) & used & (nrm[..., 0] < -0.5)
        box &= np.hypot(pos[..., 1] - 1.22, pos[..., 2] - 0.30) > 0.42            # not the rear wheel and its arch
        d = box & (lum < 0.55) & (lum > 0.2)
        hole |= cv2.dilate(d.astype(np.uint8), np.ones((5, 5), np.uint8)).astype(bool) & box
    if name == 'container':
        # sprayed slogans and foreign script: pale strokes on the dark steel (and red ones; the rust is orange-brown)
        r, g, bl = f[..., 0], f[..., 1], f[..., 2]
        d = used & (((lum > 0.36) & (sat < 0.28)) | ((sat > 0.5) & (r > 0.45) & (g < 0.25) & (bl < 0.25)))
        d = cv2.morphologyEx(d.astype(np.uint8), cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8)).astype(bool) & used
        # the strokes, and the bake's margins round them (the bake carries every island's edge 12 texels outward: left
        # there, the white comes back at the seams)
        hole |= cv2.dilate(d.astype(np.uint8), np.ones((7, 7), np.uint8)).astype(bool)
        near = cv2.dilate(hole.astype(np.uint8), np.ones((29, 29), np.uint8)).astype(bool)
        hole |= near & ~used
    if hole.any():
        base = fill(base, hole, used)
        flat = nmap.copy(); flat[hole] = (255, 128, 128); nmap = cv2.inpaint(flat, hole.astype(np.uint8), 3, cv2.INPAINT_TELEA)
    # the dust: upward faces most, sides a little, never the underside; broken up so it is not a flat wash
    up = np.clip(nrm[..., 2], 0, 1)
    ns = cv2.resize(np.random.RandomState(7).rand(R // 16, R // 16).astype(np.float32), (R, R), interpolation=cv2.INTER_CUBIC)
    w = (0.04 + 0.15 * up ** 1.5) * (0.6 + 0.8 * ns) * used
    rgb = base[..., ::-1].astype(np.float32) / 255
    rgb, dark0, dark1, bright0 = delight(rgb, ao, used)
    rgb = rgb * (1 - w[..., None]) + DUST * w[..., None]
    base = np.clip(rgb[..., ::-1] * 255 + 0.5, 0, 255).astype(np.uint8)
    # matte: weathered steel, concrete and burnt paint under the coast's dust (the bake's roughness from Meshy runs glossy;
    # in the street a wreck shone like a new car) - scaled down and held under a ceiling, lower still for the wrecks
    # each kind's own range (SURF): the bake's spread kept (where it was rougher stays rougher), laid across the range
    lo_s, hi_s, metal_ok = SURF.get(info['cat'], (0.10, 0.30, True))
    if name in BURNT: lo_s, hi_s, metal_ok = 0.04, 0.12, False
    s0 = 1 - rough.astype(np.float32) / 255; a, b = np.percentile(s0[used], 5), np.percentile(s0[used], 95)
    smooth = lo_s + np.clip((s0 - a) / max(b - a, 1e-3), 0, 1) * (hi_s - lo_s)
    smooth *= (1 - 0.6 * w)                                                   # the dust dulls it
    # the tyres: dark, grey rubber - matte (0.08-0.18) whatever the bake said
    L = rgb @ np.array([0.2126, 0.7152, 0.0722], np.float32); mx, mn = rgb.max(-1), rgb.min(-1); sat = (mx - mn) / np.maximum(mx, 1e-3)
    if info['cat'] == 'wreck_cars': tyre = (L < 0.11) & (sat < 0.25) & (nrm[..., 2] < 0.5) & (pos[..., 2] < 0.75); smooth = np.where(tyre, np.clip(smooth, 0.08, 0.18), smooth)
    met = metal.astype(np.float32) / 255
    # metal only where it is bare steel: pale, grey and marked metal by the bake (painted drums, rust and char are not)
    met = met * (metal_ok * (L > 0.30) * (sat < 0.22)) if info['cat'] != 'telecom_tower' else np.full_like(met, 0.8) * used
    smooth = np.where(met > 0.5, np.maximum(smooth, 0.42 if info['cat'] != 'telecom_tower' else 0.30), smooth)
    occ = np.clip(ao, 0, 1) ** 0.8 * used + (1 - used)
    ms = np.dstack([np.zeros_like(met), occ, met, smooth])          # BGRA: R metal, G occlusion, A smoothness
    ms = np.clip(ms * 255 + 0.5, 0, 255).astype(np.uint8)
    cv2.imwrite(f'{dst}/{name}_base.jpg', base, [cv2.IMWRITE_JPEG_QUALITY, 92])
    cv2.imwrite(f'{dst}/{name}_normal.jpg', nmap, [cv2.IMWRITE_JPEG_QUALITY, 95])
    cv2.imwrite(f'{dst}/{name}_ms.png', ms)
    print(name, R, 'texels used', round(float(used.mean()), 3), 'painted out', int(hole.sum()), 'smoothness', round(float(smooth[used].mean()), 3),
          'p10/p90', round(float(np.percentile(smooth[used], 10)), 3), round(float(np.percentile(smooth[used], 90)), 3), 'metal', round(float(met[used].mean()), 3),
          'occlusion', round(float(occ[used].mean()), 3), f'black {dark0 * 100:.1f} -> {dark1 * 100:.1f} %, white {bright0 * 100:.1f} %', flush=True)

if __name__ == '__main__':
    prep, dst = sys.argv[1:3]; os.makedirs(dst, exist_ok=True)
    names = sys.argv[3:] or sorted(n[:-5] for n in os.listdir(prep) if n.endswith('.json'))
    for n in names: run(n, prep, dst)
