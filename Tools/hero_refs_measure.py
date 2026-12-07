import sys, json, math, numpy as np
from PIL import Image
src, out = sys.argv[1], sys.argv[2]
names = {270:'desert_rolled',271:'desert_rolled_belt',272:'woodland_rolled',274:'woodland_long',275:'desert_long_a',276:'desert_long_b',277:'woodland_combat'}
res = {}
for n, name in names.items():
    im = Image.open(f'{src}/{n}.jpg').convert('RGB'); a = np.asarray(im).astype(np.int32); H, W, _ = a.shape
    lum = a.sum(2) / 3; chroma = a.max(2) - a.min(2)
    bg = np.median(lum[:, :12], axis=1)[:, None]                    # the backdrop's grey, row by row
    fig = (chroma > 26) | (lum < bg - 42)
    sheet = {'size': [W, H], 'panels': {}}
    for k, view in enumerate(('front', 'side', 'back')):
        x0, x1 = k * W // 3, (k + 1) * W // 3; m = fig[:, x0:x1].copy()
        # keep columns/rows with real mass (drops specks)
        rows = np.where(m.sum(1) > 6)[0]; top, bot = int(rows[0]), int(rows[-1]); h = bot - top
        head = m[top:top + int(h * 0.07)]; cols = np.where(head.sum(0) > 0)[0]; cx = float(cols.mean()); headw = int(cols[-1] - cols[0])
        feet = m[bot - int(h * 0.03):bot]; fc = np.where(feet.sum(0) > 0)[0]
        p = {'x0': x0, 'x1': x1, 'top': top, 'bottom': bot, 'height_px': h, 'head_cx': round(cx + x0, 1), 'head_w': headw, 'feet_cx': round(float(fc.mean()) + x0, 1), 'px_per_m': round(h / 1.84, 2)}
        if view != 'side':
            width = m.sum(1)
            sh = next((r for r in range(top + int(h * 0.08), bot) if width[r] > headw * 2.1), None)
            p['shoulder_m'] = round((bot - sh) / h * 1.84, 3) if sh else None
            c = int(round(cx)); col = m[:, c]
            cr = next((r for r in range(bot - int(h * 0.05), top, -1) if col[r] and col[r - 3]), None)
            p['crotch_m'] = round((bot - cr) / h * 1.84, 3) if cr else None
            cs = np.where(m.sum(0) > 0)[0]; p['span_m'] = round((cs[-1] - cs[0]) / h * 1.84, 3)
            ang = []
            for sgn in (-1, 1):
                tip = cs[0] if sgn < 0 else cs[-1]; half = abs(tip - cx)
                xs, ys = [], []
                for x in range(int(cx + sgn * half * 0.55), int(cx + sgn * half * 0.92), sgn):
                    r = np.where(m[:, x])[0]; r = r[r < top + h * 0.62]
                    if len(r) > 3: xs.append(x); ys.append((r[0] + r[-1]) / 2)
                if len(xs) > 8:
                    s = np.polyfit(xs, ys, 1)[0]; ang.append(round(90 - math.degrees(math.atan(abs(s))), 1))
            p['arm_from_vertical_deg'] = ang
        sheet['panels'][view] = p
        im.crop((x0, 0, x1, H)).save(f'{out}/{name}_{view}.png')
    res[name] = sheet
json.dump(res, open(f'{out}/refs.json', 'w'), indent=1)
for name, s in res.items():
    for v, p in s['panels'].items():
        print(name, v, 'top', p['top'], 'bot', p['bottom'], 'h', p['height_px'], 'headcx', round(p['head_cx'] - p['x0']), 'feetcx', round(p['feet_cx'] - p['x0']), 'sh', p.get('shoulder_m'), 'crotch', p.get('crotch_m'), 'span', p.get('span_m'), 'arm', p.get('arm_from_vertical_deg'))
