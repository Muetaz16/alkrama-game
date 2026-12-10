# The polish pass on the Meshy vehicles' sheets (owner, Dec 2026), after vehicle_polish.py. Plain Python (numpy, OpenCV).
#   python -I Tools/blender/vehicle_polish_sheets.py <sheets dir> <polish dir> <out dir> [kpv zu23 btr carbomb_sport]
# In:  <sheets>/<k>_base*.jpg, <k>_ms.png (vehicle_paint.py's, or the sports car's own); <polish>/<k>.glb, <k>_normal.png,
#      <k>_ao.png (vehicle_polish.py's)
# Out: <out>/<k>_base*.jpg - the light Meshy painted in taken back out (as street_pack_sheets.delight)
#      <out>/<k>_normal.jpg - the re-baked normal sheet
#      <out>/<k>_ms.png     - R metal, G the baked occlusion, A smoothness, each part as what it is:
#        the gun (the cradle: barrels, receiver, mantlet)  bare or blued steel, oiled: metal 0.85, smoothness 0.42-0.60
#                                                          (paint on it - saturated texels - stays paint)
#        the tyres (dark rubber on the wheels)             no metal, 0.08-0.18
#        the paint (body, door, turret, rims)              no metal, 0.14-0.28; mud and dust (earthy, matte) 0.05-0.12
# Measured before: the BTR's whole hull 0.60 smooth (wet plastic), the technicals' guns under 4 % metal (grey plastic).
import sys, os, re, json, struct, numpy as np, cv2
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from street_pack_sheets import delight

def glb_parts(path):
    """Each mesh part's name and its triangles' UVs (glTF: v down from the top - as a picture's rows)."""
    b = open(path, 'rb').read(); n = struct.unpack_from('<I', b, 12)[0]; js = json.loads(b[20:20 + n]); off = 20 + n; bl = struct.unpack_from('<I', b, off)[0]; bin_ = b[off + 8:off + 8 + bl]
    def acc(i):
        a = js['accessors'][i]; bv = js['bufferViews'][a['bufferView']]; o = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
        ct = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}[a['componentType']]; nc = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
        st = bv.get('byteStride'); it = np.dtype(ct).itemsize
        if st and st != it * nc: return np.frombuffer(bin_, np.uint8, a['count'] * st, o).reshape(a['count'], st)[:, :it * nc].copy().view(ct).reshape(a['count'], nc)
        return np.frombuffer(bin_, ct, a['count'] * nc, o).reshape(a['count'], nc)
    out = []
    for node in js['nodes']:
        if 'mesh' not in node: continue
        for pr in js['meshes'][node['mesh']]['primitives']:
            if 'TEXCOORD_0' not in pr['attributes']: continue
            out.append((node.get('name', '?'), acc(pr['attributes']['TEXCOORD_0']).astype(np.float32), acc(pr['indices']).reshape(-1, 3)))
    return out

def part_map(parts, R):
    names = []; pm = -np.ones((R, R), np.int16)
    for name, uv, I in parts:
        if name.startswith(('Pane', 'Inside', 'window', 'windscreen', 'rear window', 'door_hole')): continue
        names.append(name); k = len(names) - 1
        tri = (uv[I] * R).astype(np.int32)
        cv2.fillPoly(pm, list(tri), int(k))  # one call: all its triangles
    return pm, names

def run(k, sheets, polish, out):
    bases = sorted(f for f in os.listdir(sheets) if re.fullmatch(rf'{re.escape(k)}_base\d?\.jpg', f))
    ms0 = cv2.imread(f'{sheets}/{k}_ms.png', cv2.IMREAD_UNCHANGED)
    R = ms0.shape[0]
    ao = cv2.imread(f'{polish}/{k}_ao.png', cv2.IMREAD_GRAYSCALE); ao = cv2.resize(ao, (R, R), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
    pm, names = part_map(glb_parts(f'{polish}/{k}.glb'), R)
    used = pm >= 0
    pm = cv2.dilate((pm + 1).astype(np.uint16), np.ones((5, 5), np.uint8)).astype(np.int32) - 1     # into the bake's margins
    is_ = lambda *ns: np.isin(pm, [i for i, n in enumerate(names) if n.startswith(ns)])
    gun = is_('gun_cradle'); wheel = is_('wheel'); paint = (pm >= 0) & ~gun & ~wheel
    stats = {}
    for f in bases:
        rgb = cv2.imread(f'{sheets}/{f}')[..., ::-1].astype(np.float32) / 255
        new, d0, d1, w0 = delight(rgb, ao, used)
        cv2.imwrite(f'{out}/{f}', np.clip(new[..., ::-1] * 255 + 0.5, 0, 255).astype(np.uint8), [cv2.IMWRITE_JPEG_QUALITY, 93])
        stats[f] = f'black {d0 * 100:.1f} -> {d1 * 100:.1f} %, white {w0 * 100:.1f} %'
    rgb = cv2.imread(f'{sheets}/{bases[0]}')[..., ::-1].astype(np.float32) / 255
    L = rgb @ np.array([0.2126, 0.7152, 0.0722], np.float32); mx, mn = rgb.max(-1), rgb.min(-1); sat = (mx - mn) / np.maximum(mx, 1e-3)
    hue = (rgb[..., 1] - rgb[..., 2]) / np.maximum(mx - mn, 1e-3)
    s0 = ms0[..., 3].astype(np.float32) / 255
    def lay(mask, lo, hi):
        if not mask.any(): return np.zeros_like(s0)
        a, b = np.percentile(s0[mask], 5), np.percentile(s0[mask], 95)
        return lo + np.clip((s0 - a) / max(b - a, 1e-3), 0, 1) * (hi - lo)
    sm = np.zeros_like(s0); met = np.zeros_like(s0)
    steel = gun & (sat < 0.25)
    sm = np.where(steel, lay(steel, 0.42, 0.60), sm); met = np.where(steel, 0.85, met)
    gunpaint = gun & ~steel; sm = np.where(gunpaint, lay(gunpaint, 0.14, 0.28), sm)
    tyre = wheel & (L < 0.16) & (sat < 0.3); rim = wheel & ~tyre
    sm = np.where(tyre, lay(tyre, 0.08, 0.18), sm); sm = np.where(rim, lay(rim, 0.14, 0.28), sm)
    sm = np.where(paint, lay(paint, 0.14, 0.28), sm)
    # mud and dust: earthy (orange-brown hue, some colour, not bright) on the paint - matte
    earth = (paint | rim) & (sat > 0.12) & (sat < 0.55) & (hue > 0.15) & (hue < 0.75) & (L < 0.55) & (rgb[..., 0] > rgb[..., 2])
    if k == 'btr': earth &= L < 0.40          # the BTR's own sand paint is earthy all over: only its darker dirt
    sm = np.where(earth, np.minimum(sm, 0.05 + (sm - 0.14) / 0.14 * 0.07), sm)
    sm = np.where(pm < 0, s0, sm)
    occ = np.where(pm >= 0, np.clip(ao, 0, 1) ** 0.8, 1.0)
    ms = np.zeros((R, R, 4), np.uint8)
    ms[..., 2] = np.clip(met * 255 + 0.5, 0, 255); ms[..., 1] = np.clip(occ * 255 + 0.5, 0, 255); ms[..., 3] = np.clip(sm * 255 + 0.5, 0, 255)
    cv2.imwrite(f'{out}/{k}_ms.png', ms)
    nrm = cv2.imread(f'{polish}/{k}_normal.png'); nrm = cv2.resize(nrm, (R, R), interpolation=cv2.INTER_AREA) if nrm.shape[0] != R else nrm
    cv2.imwrite(f'{out}/{k}_normal.jpg', nrm, [cv2.IMWRITE_JPEG_QUALITY, 95])
    q = lambda m: f'{np.percentile(sm[m], 10):.2f}-{np.percentile(sm[m], 90):.2f} ({m.mean() * 100:.0f} %)' if m.any() else '-'
    print(k, 'parts', names, '| steel', q(steel), 'tyres', q(tyre), 'paint', q(paint & ~earth), 'mud', q(earth),
          '| metal on the sheet', f'{(met > 0.5).mean() * 100:.1f} %', '| occlusion', f'{occ[used].mean():.3f}', '|', stats, flush=True)

if __name__ == '__main__':
    sheets, polish, out = sys.argv[1:4]; os.makedirs(out, exist_ok=True)
    for k in (sys.argv[4:] or ['kpv', 'zu23', 'btr']): run(k, sheets, polish, out)
