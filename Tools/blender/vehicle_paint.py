# The paint for the three Meshy vehicles (owner, 10 Dec 2026), after prep_vehicles.py. Plain Python (numpy, OpenCV).
#   python -I Tools/blender/vehicle_paint.py <src dir> <prep out dir> <Assets out dir> [kpv|zu23|btr ...]
# (the Assets out dir: Assets/Resources/Vehicles; prep_vehicles.py's <name>.glb and <name>.json go there too)
# Reads the raw GLB's sheets (base colour, normal, occlusion/roughness/metal) and <name>_tris.npz (each triangle's UVs, its
# place on the vehicle and its part). Writes 2K sheets: the badges and markings painted out, and for the technicals four
# liveries of the body's paint (0 desert-olive camouflage, 1 muddy white, 2 desert tan, 3 gunmetal) - only the paint is
# changed, through a mask of the body's painted texels: the tyres, glass, lamps, chrome, rubber, the gun and the mud
# keep their own colours.
import sys, json, struct, numpy as np, cv2

R = 2048

def glb_images(path):
    """The GLB's images by their material role."""
    b = open(path, 'rb').read(); n = struct.unpack('<I', b[12:16])[0]; js = json.loads(b[20:20 + n]); bin0 = 20 + n + 8
    def img(i):
        bv = js['bufferViews'][js['images'][js['textures'][i]['source']]['bufferView']]
        raw = np.frombuffer(b[bin0 + bv.get('byteOffset', 0): bin0 + bv.get('byteOffset', 0) + bv['byteLength']], np.uint8)
        return cv2.imdecode(raw, cv2.IMREAD_UNCHANGED)
    m = js['materials'][0]; pbr = m['pbrMetallicRoughness']
    out = {'base': img(pbr['baseColorTexture']['index']), 'normal': img(m['normalTexture']['index'])}
    if 'metallicRoughnessTexture' in pbr: out['mr'] = img(pbr['metallicRoughnessTexture']['index'])
    if 'occlusionTexture' in m: out['ao'] = img(m['occlusionTexture']['index'])
    return out

def raster(T):
    """Per texel: the part (-1: none), the place on the vehicle (interpolated across each triangle) and its normal (flat)."""
    part = -np.ones((R, R), np.int16); pos = np.zeros((R, R, 3), np.float32); nrm = np.zeros((R, R, 3), np.float32)
    uv = T['uv']; P = T['pos']; L = T['part']; N = T['normal']
    px = np.stack([uv[..., 0] * R, (1 - uv[..., 1]) * R], -1).astype(np.float64)
    e1 = px[:, 1] - px[:, 0]; e2 = px[:, 2] - px[:, 0]; area = e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]
    order = np.argsort(-np.abs(area))          # big first: small ones win shared texels
    for i in order:
        if abs(area[i]) < 1e-9: continue
        a, b, c = px[i]
        x0 = max(int(np.floor(min(a[0], b[0], c[0]))) - 1, 0); x1 = min(int(np.ceil(max(a[0], b[0], c[0]))) + 1, R)
        y0 = max(int(np.floor(min(a[1], b[1], c[1]))) - 1, 0); y1 = min(int(np.ceil(max(a[1], b[1], c[1]))) + 1, R)
        if x1 <= x0 or y1 <= y0: continue
        X, Y = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        w1 = ((X - a[0]) * e2[i, 1] - (Y - a[1]) * e2[i, 0]) / area[i]
        w2 = ((Y - a[1]) * e1[i, 0] - (X - a[0]) * e1[i, 1]) / area[i]; w0 = 1 - w1 - w2
        t = 0.6 / max(abs(area[i]) ** 0.5, 1.0)          # a little beyond the edges: no texel of an island is left out
        k = (w0 >= -t) & (w1 >= -t) & (w2 >= -t)
        if not k.any(): continue
        part[y0:y1, x0:x1][k] = L[i]
        pos[y0:y1, x0:x1][k] = (w0[k, None] * P[i, 0] + w1[k, None] * P[i, 1] + w2[k, None] * P[i, 2])
        nrm[y0:y1, x0:x1][k] = N[i]
    return part, pos, nrm

def grow(a, mask, n=6):
    """Spread values out of mask into its surroundings (the seams' margins), n texels."""
    a = a.copy(); m = mask.copy()
    for _ in range(n):
        d = cv2.dilate(m.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool) & ~m
        if not d.any(): break
        cnt = cv2.blur(m.astype(np.float32), (3, 3)); s = cv2.blur(np.where(m[..., None] if a.ndim == 3 else m, a, 0).astype(np.float32), (3, 3))
        v = s / np.maximum(cnt[..., None] if a.ndim == 3 else cnt, 1e-6)
        a[d] = v[d]; m = m | d
    return a

# --------------------------------------------------------------------------------------------------- the badges, out
# Boxes on the vehicle (Blender frame: front -Y, +X its left, up +Z) round each maker's badge and marking; inside them the
# texels that are not the paint (the letters, the chrome, the white digits) are painted over from the paint around them.
# 'all': every texel in the box (a badge on a grille or a lamp, with no paint round it to tell it from).
BADGES = {
    'kpv': [dict(box=((-0.30, 0.30), (2.45, 2.80), (1.24, 1.34)), keep='paint'),          # the name plate on the tailgate
            dict(box=((-0.60, 0.60), (2.45, 2.80), (1.05, 1.24)), keep='paint')],         # the round badge beside the handle
    'zu23': [dict(box=((-0.16, 0.16), (-2.80, -2.30), (0.94, 1.10)), keep='all'),        # the oval in the grille
             dict(box=((0.70, 1.20), (-2.40, -1.40), (1.00, 1.36)), keep='paint'),        # the script on the wings
             dict(box=((-1.20, -0.70), (-2.40, -1.40), (1.00, 1.36)), keep='paint'),
             dict(box=((0.70, 1.20), (-0.55, -0.15), (1.24, 1.38)), keep='paint'),        # the badges on the doors
             dict(box=((-1.20, -0.70), (-0.55, -0.15), (1.24, 1.38)), keep='paint')],
    'btr': [dict(box=((1.0, 2.0), (-2.30, -1.30), (1.50, 2.15)), keep='digits'),           # "88" and a flag, both flanks
            dict(box=((-2.0, -1.0), (-2.30, -1.30), (1.50, 2.15)), keep='digits')],
}

def hsv(img):
    f = img.astype(np.float32) / 255; mx = f.max(-1); mn = f.min(-1)
    return f, f.mean(-1), np.where(mx > 1e-3, (mx - mn) / np.maximum(mx, 1e-3), 0)

def in_box(pos, b):
    (x0, x1), (y0, y1), (z0, z1) = b
    return (pos[..., 0] >= x0) & (pos[..., 0] <= x1) & (pos[..., 1] >= y0) & (pos[..., 1] <= y1) & (pos[..., 2] >= z0) & (pos[..., 2] <= z1)

def unbadge(k, base, nrm_map, part, pos, paint_like):
    hole = np.zeros(part.shape, bool)
    f, lum, sat = hsv(base[..., ::-1])
    for b in BADGES.get(k, []):
        m = in_box(pos, b['box']) & (part >= 0)
        if b['keep'] == 'digits':
            # painted numbers and a flag on camouflage: the strokes are a cold light grey (the camouflage's light is
            # creamy), the flag's colours strong; closed over so the dark counters inside the digits go too
            d = m & ((lum > 0.58) & (sat < 0.13) | (sat > 0.35) & ((f[..., 0] > 0.45) | (f[..., 2] > 0.40)))
            d = cv2.morphologyEx(d.astype(np.uint8), cv2.MORPH_CLOSE, np.ones((13, 13), np.uint8)).astype(bool) & m
            m = cv2.dilate(d.astype(np.uint8), np.ones((5, 5), np.uint8)).astype(bool) & m
        elif b['keep'] != 'all': m &= ~paint_like
        hole |= m
    hole = cv2.dilate(hole.astype(np.uint8), np.ones((5, 5), np.uint8)).astype(bool)
    if hole.any():
        base = cv2.inpaint(base, hole.astype(np.uint8), 6, cv2.INPAINT_TELEA)
        flat = nrm_map.copy(); flat[hole] = (255, 128, 128)            # BGR: a flat normal
        nrm_map = cv2.inpaint(flat, hole.astype(np.uint8), 3, cv2.INPAINT_TELEA)
    print(k, 'badge texels painted out:', int(hole.sum()))
    return base, nrm_map, hole

# ------------------------------------------------------------------------------------------------- the paint and liveries
def lattice_noise(p, freq, seed):
    """Smooth value noise in 3D (trilinear over a random lattice), about 0..1."""
    rs = np.random.RandomState(seed); G = rs.rand(64, 64, 64).astype(np.float32)
    q = p * freq + 17.3; i = np.floor(q).astype(int); f = q - i; f = f * f * (3 - 2 * f)
    def g(dx, dy, dz): return G[(i[..., 0] + dx) % 64, (i[..., 1] + dy) % 64, (i[..., 2] + dz) % 64]
    x00 = g(0, 0, 0) * (1 - f[..., 0]) + g(1, 0, 0) * f[..., 0]; x10 = g(0, 1, 0) * (1 - f[..., 0]) + g(1, 1, 0) * f[..., 0]
    x01 = g(0, 0, 1) * (1 - f[..., 0]) + g(1, 0, 1) * f[..., 0]; x11 = g(0, 1, 1) * (1 - f[..., 0]) + g(1, 1, 1) * f[..., 0]
    y0 = x00 * (1 - f[..., 1]) + x10 * f[..., 1]; y1 = x01 * (1 - f[..., 1]) + x11 * f[..., 1]
    return y0 * (1 - f[..., 2]) + y1 * f[..., 2]

def fbm(p, freq, seed, oct=3):
    t = 0; a = 1; s = 0
    for o in range(oct): t += a * lattice_noise(p, freq * 2 ** o, seed + o); s += a; a *= 0.5
    return t / s

def sst(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# the four paints (linear-ish 0..1 RGB) and the camouflage's patches
PAINT = {0: (0.31, 0.31, 0.21), 1: (0.74, 0.72, 0.66), 2: (0.66, 0.56, 0.40), 3: (0.205, 0.205, 0.20)}
CAMO_TAN, CAMO_BROWN = (0.62, 0.53, 0.37), (0.27, 0.21, 0.15)
MUD, DUST = np.array((0.34, 0.27, 0.19)), np.array((0.64, 0.57, 0.46))

def paint_mask(k, base, part, pos, nrm, names):
    """How much each texel is the body's paint (0..1), and how much of it is mud or dust over the paint (kept as it is)."""
    f, lum, sat = hsv(base[..., ::-1])
    r, g, b = f[..., 0], f[..., 1], f[..., 2]
    body = np.isin(part, [names.index(n) for n in ('body', 'door_L') if n in names])
    brown = (r - b) / np.maximum(lum, 0.05)            # mud and rust: red over blue
    if k == 'kpv':      # black paint, the dust on it light and brownish
        paint = sst(0.42, 0.30, lum) * sst(0.45, 0.30, sat)
        mud = np.clip(sst(0.16, 0.36, lum) * sst(0.05, 0.25, brown) + sst(0.30, 0.45, lum), 0, 1)
        ref = 0.11
    else:               # a warm off-white paint (its own saturation ~0.2), the mud and rust on it brown and darker
        paint = sst(0.38, 0.55, lum) * sst(0.40, 0.30, sat)
        mud = np.clip(sst(0.62, 0.38, lum) * sst(0.12, 0.28, brown), 0, 1)
        ref = 0.74
        paint = np.maximum(paint, mud * sst(0.25, 0.40, lum))          # muddy paint is still paint under the mud
    # not paint: lamps (strong colour or very bright), the underside, the tyres and everything off the body
    lamp = (sat > 0.45) & (lum > 0.25) | (lum > 0.86)
    under = (pos[..., 2] < 0.42) | (nrm[..., 2] < -0.55)
    w = np.where(body & ~lamp & ~under, np.maximum(paint, mud * 0.999), 0).astype(np.float32)
    return w, mud.astype(np.float32), lum, ref

def livery(kind, k, base, w, mud, lum, ref, pos, nrm):
    f = base[..., ::-1].astype(np.float32) / 255
    col = np.empty_like(f); col[:] = PAINT[kind]
    if kind == 0:       # olive with tan and brown patches, soft-edged as a spray gun leaves them
        n1 = fbm(pos, 1.25, 11 + (k == 'zu23')); n2 = fbm(pos + 5.1, 1.4, 23 + (k == 'zu23'))
        t1 = sst(0.53, 0.57, n1)[..., None]; t2 = sst(0.58, 0.62, n2)[..., None] * (1 - t1)
        col = col * (1 - t1 - t2) + np.array(CAMO_TAN) * t1 + np.array(CAMO_BROWN) * t2
    # the paint's own light and dark (panel shading, scratches) carried over from the original
    shade = np.clip((lum / ref) ** (0.55 if k == 'kpv' else 1.0), 0.55, 1.45)[..., None]
    shade = cv2.GaussianBlur(shade[..., 0], (0, 0), 0.6)[..., None]
    new = col * shade
    # dirt of the road: mud thrown up low on the sides, dust settled on what faces up; the white truck gets the most
    low = sst(0.95, 0.50, pos[..., 2]) * (0.55 + 0.45 * fbm(pos * np.array([1, 0.6, 2.5]), 2.2, 41))
    up = cv2.GaussianBlur((sst(0.55, 0.9, nrm[..., 2]) * (0.35 + 0.4 * fbm(pos, 1.8, 43))).astype(np.float32), (0, 0), 2.0)
    dirt = {0: 0.55, 1: 1.0, 2: 0.6, 3: 0.7}[kind]
    new = new * (1 - (low * dirt)[..., None] * 0.65) + MUD * (low * dirt * 0.65)[..., None]
    new = new * (1 - (up * dirt)[..., None] * 0.45) + DUST * (up * dirt * 0.45)[..., None]
    # the original mud and dust stay on top, the paint goes under them
    keep = np.clip(mud, 0, 1)[..., None] * (0.85 if k == 'kpv' else 0.9)
    new = new * (1 - keep) + f * keep
    out = f * (1 - w[..., None]) + new * w[..., None]
    return np.clip(out[..., ::-1] * 255 + 0.5, 0, 255).astype(np.uint8)

if __name__ == '__main__':
    src, prep, dst = sys.argv[1:4]; which = sys.argv[4:] or ['kpv', 'zu23', 'btr']
    raw = {'kpv': 'tech_kpv_raw.glb', 'zu23': 'tech_zu23_raw.glb', 'btr': 'btr_raw.glb'}
    for k in which:
        T = dict(np.load(f'{prep}/{k}_tris.npz')); names = list(T['names'])
        im = glb_images(f'{src}/{raw[k]}')
        for n, a in im.items(): print(k, n, a.shape, a.dtype)
        part, pos, nrm = raster(T)
        np.savez_compressed(f'{prep}/{k}_texmap.npz', part=part, pos=pos, nrm=nrm, names=np.array(names))
        # a picture of the parts in the sheet, to look at
        col = np.random.RandomState(3).randint(60, 255, (len(names) + 1, 3)).astype(np.uint8); col[-1] = 0
        base = cv2.resize(im['base'][..., :3], (R, R), interpolation=cv2.INTER_AREA)
        vis = (0.5 * base + 0.5 * col[part]).astype(np.uint8); cv2.imwrite(f'{prep}/{k}_parts.png', cv2.resize(vis, (1024, 1024)))
        print(k, {n: int((part == i).sum()) for i, n in enumerate(names)})
        nrm_map = cv2.resize(im['normal'][..., :3], (R, R), interpolation=cv2.INTER_AREA)
        mr = cv2.resize(im['mr'][..., :3], (R, R), interpolation=cv2.INTER_AREA) if 'mr' in im else None
        ao = cv2.resize(im['ao'][..., :3], (R, R), interpolation=cv2.INTER_AREA)[..., 2] if 'ao' in im else (mr[..., 2] if mr is not None else None)
        if k == 'btr':
            base, nrm_map, hole = unbadge(k, base, nrm_map, part, pos, None)
            outs = {'base': base}
        else:
            w, mud, lum, ref = paint_mask(k, base, part, pos, nrm, names)
            base, nrm_map, hole = unbadge(k, base, nrm_map, part, pos, w > 0.5)
            w, mud, lum, ref = paint_mask(k, base, part, pos, nrm, names)
            cv2.imwrite(f'{prep}/{k}_mask.png', cv2.resize((w * 255).astype(np.uint8), (1024, 1024)))
            outs = {f'base{kind}': livery(kind, k, base, w, mud, lum, ref, pos, nrm) for kind in range(4)}
        # URP's metal/smoothness sheet: R metal, G occlusion (the same sheet serves as the occlusion map), A smoothness
        ms = np.zeros((R, R, 4), np.uint8)
        if mr is not None: ms[..., 2] = mr[..., 0]; ms[..., 3] = 255 - mr[..., 1]      # BGR order: R = metal (glTF B), A = 1 - roughness (glTF G)
        else: ms[..., 3] = 90
        ms[..., 1] = ao if ao is not None else 255
        import os; os.makedirs(dst, exist_ok=True)
        # colour and normal sheets as JPEG (a fifth of the PNG's size in the repository; Unity compresses them anyway)
        for n, a in outs.items(): cv2.imwrite(f'{dst}/{k}_{n}.jpg', a, [cv2.IMWRITE_JPEG_QUALITY, 93])
        cv2.imwrite(f'{dst}/{k}_normal.jpg', nrm_map, [cv2.IMWRITE_JPEG_QUALITY, 95]); cv2.imwrite(f'{dst}/{k}_ms.png', ms)
        print(k, 'written', list(outs) + ['normal', 'ms'])
