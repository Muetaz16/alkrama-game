"""Surface bake (16 Dec 2026): the city's small surfaces at 2K, each from ONE relief.

The shop shutters, railings, air conditioners, manholes, shell holes, sandbags ... were drawn in code at 64-256 pixels, flat colour
only. Here each is modelled as a height field in millimetres at its true size; its normal, its ambient occlusion, its metal, its
roughness and the dirt in its hollows all come from that one relief, so they agree. The scanned stones (PolyHaven) get the maps they
lacked: their height integrated back from their normal map, and from it their occlusion.

  python Tools/surface_bake.py [name ...]      -> Assets/Benghazi/Textures/Baked/<name>_diff / _nrm / _mask
  mask: R metal, G ambient occlusion, B height, A smoothness (URP Lit reads R and A as metal/smoothness, G as occlusion)
The layouts (where the louvres, the fan, the bars are) are those of CityDetail's drawings: the meshes' coordinates still fit.
Then Unity: -executeMethod BakedSurfaces.Run
"""
import os, sys, numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
from scipy.spatial import cKDTree
A = 'D:/Alkarama/alkrama-game/Assets/Benghazi/Textures/'; OUT = A + 'Baked/'
only = sys.argv[1:]
def lerp(a, b, t): return a + (b - a) * t
def sat(x): return np.clip(x, 0, 1)
def step(a, b, x): t = sat((x - a) / (b - a)); return t * t * (3 - 2 * t)
def col(*c): return np.array(c, 'f4')[None, None, :]
def mix(a, b, t): return a + (b - a) * t[..., None]
def noise(h, w, size, seed, beta=1.6, stretch=(1, 1)):
    """tileable fractal noise, mean 0, deviation 1; size = largest blotch in pixels; stretch = (down, across)"""
    r = np.random.default_rng(seed); f = np.fft.rfft2(r.standard_normal((h, w)))
    ky = np.fft.fftfreq(h)[:, None] * stretch[0]; kx = np.fft.rfftfreq(w)[None, :] * stretch[1]; k = np.sqrt(kx * kx + ky * ky)
    k0 = 1.0 / size; a = np.where(k > 0, 1 / np.maximum(k, k0) ** beta, 0); a = np.where(k < k0, a * (k / k0) ** 2, a)
    n = np.fft.irfft2(f * a, s=(h, w)); return ((n - n.mean()) / n.std()).astype('f4')
def cells(h, w, n, seed):
    r = np.random.default_rng(seed); p = r.random((n, 2)) * (h, w); t = cKDTree(p, boxsize=(h, w)); y, x = np.mgrid[0:h, 0:w]
    d, i = t.query(np.stack([y.ravel(), x.ravel()], 1), k=2, workers=-1); return d[:, 0].reshape(h, w).astype('f4'), d[:, 1].reshape(h, w).astype('f4'), i[:, 0].reshape(h, w), p
def blur(a, s, wrap=True): return nd.gaussian_filter(a, s, mode='wrap' if wrap else 'nearest')
def occl(h, wrap=True):
    """how shut in each point is, from its height (pixels) against the mean round it at four sizes"""
    o = np.ones_like(h)
    for s, k in ((2, .9), (6, .8), (18, .7), (50, .55)):
        if s * 4 < min(h.shape): o *= 1 - k * sat((blur(h, s, wrap) - h) / (s * .9))
    return o
def normal(h, wrap=True):
    m = 'wrap' if wrap else 'nearest'; gx = nd.sobel(h, 1, mode=m) / 8; gy = nd.sobel(h, 0, mode=m) / 8
    n = np.stack([-gx, gy, np.ones_like(h)], -1); return n / np.linalg.norm(n, axis=-1, keepdims=True)      # (rows run down, green is up: OpenGL)
def im8(a): return (sat(a) * 255 + .5).astype('u1')
def save(name, rgb, hmm, pxm, metal, rough, alpha=None, wrap=True, size=None):
    """rgb in display colour, hmm the relief in mm, pxm pixels per metre"""
    h = hmm.astype('f4') * pxm / 1000; ao = occl(h, wrap); n = normal(h, wrap); hh = (hmm - hmm.min()) / max(np.ptp(hmm), 1e-6)
    rgb = rgb * lerp(.62, 1, ao)[..., None]; m = np.stack([np.broadcast_to(metal, h.shape), ao, hh, 1 - np.broadcast_to(rough, h.shape)], -1)
    if alpha is None: Image.fromarray(im8(rgb)).save(OUT + name + '_diff.jpg', quality=95, subsampling=0)
    else: Image.fromarray(im8(np.concatenate([rgb, alpha[..., None]], -1))).save(OUT + name + '_diff.png')
    Image.fromarray(im8(n * .5 + .5)).save(OUT + name + '_nrm.png'); Image.fromarray(im8(m)).save(OUT + name + '_mask.png')
    print(f'{name:16} {h.shape[1]}x{h.shape[0]}  relief {np.ptp(hmm):.1f} mm  AO mean {ao.mean():.2f} min {ao.min():.2f}  metal {np.mean(metal):.2f}  rough {np.mean(rough):.2f}', flush=True)
B = {}
def bake(f): B[f.__name__] = f; return f
RUST = [col(.20, .095, .05), col(.43, .215, .10), col(.60, .34, .17)]
def rusty(n): return mix(mix(np.broadcast_to(RUST[0], n.shape + (3,)), RUST[1], step(-1.2, .3, n)), RUST[2], step(.4, 2.2, n))

@bake
def Shutter():      # 2 m of roller shutter: 26 slats, each a shallow curve hooked into the next; dents, zinc gone dull, rust out of the joints
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); t = (y / N * 26) % 1; row = (y / N * 26).astype(int)
    r = np.random.default_rng(3); h = 9 * np.sqrt(sat(1 - ((t - .46) / .5) ** 2)); hook = np.exp(-((t - .965) / .022) ** 2); h -= 5 * hook; h += 1.6 * np.exp(-((t - .90) / .02) ** 2)
    h += (r.random(26)[row] - .5) * 1.2
    for _ in range(26): cy, cx = r.random(2) * N; s = r.uniform(25, 120); dy = (y - cy + N / 2) % N - N / 2; dx = (x - cx + N / 2) % N - N / 2; h -= r.uniform(1, 5) * np.exp(-(dx * dx / (2.2 * s * s) + dy * dy / (s * s)))
    n1 = noise(N, N, 420, 11); n2 = noise(N, N, 60, 12, 1.2); run = noise(N, N, 260, 13, 1.5, (.08, 1)); fine = noise(N, N, 8, 14, .8)
    ru = step(.75, 1.9, n1 * .55 + n2 * .5 + run * .55 + 1.1 * step(.82, .99, t)); edge = step(.3, .5, ru) * (1 - step(.6, .8, ru))
    h += ru * (.25 * n2 + .12 * fine) + .03 * fine; scr = step(2.2, 3.0, noise(N, N, 40, 15, 1.1, (1, .04)))
    c = col(.50, .515, .52) * (1 + .07 * n1 + .04 * run + .025 * fine)[..., None]; c = mix(c, col(.67, .68, .68), scr * .7); c = mix(c, rusty(n2 * .7 + fine * .4), ru); c = mix(c, col(.33, .28, .21), sat(.55 * hook + .22 * step(0, 1.6, run)))
    save('Shutter', c, h, 1024, sat(.30 + .6 * scr) * (1 - ru), sat(.47 + .06 * n2 - .12 * scr + .42 * ru + .2 * hook))
@bake
def AcFront():      # split air conditioner, 0.9 x 0.45 m: pressed louvres on the left, the fan behind its wire guard on the right
    W, H = 2048, 1024; y, x = np.mgrid[0:H, 0:W].astype('f4'); u = x / 16; v = 64 - y / 16; pm = 2275; h = np.zeros((H, W), 'f4')
    lv = step(7.5, 8.5, u) * (1 - step(51.5, 52.5, u)) * step(9.5, 10.2, v) * (1 - step(54, 54.7, v)); tt = (v % 4.5) / 4.5; h += lv * (tt * 7 - 5 * step(.9, 1, tt))
    dx, dy = u - 88, v - 32; r = np.sqrt(dx * dx + dy * dy); inn = 1 - step(23.6, 24.2, r); an = np.arctan2(dy, dx)
    blade = np.sin(an * 5 + r * .12); h = lerp(h, -42 + 14 * step(-.1, .25, blade) * step(5, 7, r) + 18 * (1 - step(5, 6, r)), inn)
    ring = np.exp(-(((r % 2.4) - 1.2) / .22) ** 2) * inn; arm = np.maximum.reduce([np.exp(-(np.sin(an * 2 + k) * r / .75) ** 2) for k in (0.,)]) * inn; wire = sat(np.maximum(ring, arm)); h = np.where(wire > .25, 4 * np.sqrt(wire), h)
    h += 5 * np.exp(-((r - 24.6) / .7) ** 2); ed = np.minimum(np.minimum(u, 128 - u), np.minimum(v, 64 - v)); h -= 6 * (1 - step(0, 1.6, ed))
    n = noise(H, W, 300, 21); f = noise(H, W, 10, 22, .9); run = noise(H, W, 200, 23, 1.5, (.06, 1)); low = step(26, 2, v)
    ru = step(1.1, 2.0, noise(H, W, 70, 24, 1.3) * .6 + run * .4 + low * .9 + .9 * (1 - step(0, 2.5, ed)))
    c = col(.80, .79, .73) * (1 + .035 * n + .015 * f)[..., None]; c = mix(c, col(.46, .40, .30), sat(.16 + .18 * run + .35 * low)); c = mix(c, col(.045, .045, .045), inn * (wire <= .25)); c = mix(c, col(.30, .30, .29), inn * (wire > .25)); c = mix(c, rusty(f * .7), ru)
    save('AcFront', c, h + .15 * ru * f, pm, np.where((wire > .25) & (inn > .5), .6, 0) * (1 - ru), sat(.45 + .08 * n + .4 * ru + .3 * inn), wrap=False)
@bake
def Manhole():      # cast iron, 0.7 m: raised lozenges worn bright, dirt packed between
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); X, Y = (x - N / 2) / (N / 2), (N / 2 - y) / (N / 2); r = np.hypot(X, Y); g = 9.
    a, b = (X + Y) * g, (X - Y) * g; loz = np.minimum(np.abs((a % 1) - .5), np.abs((b % 1) - .5)); chk = ((np.floor(a) + np.floor(b)) % 2); loz = step(.02, .12, .5 - np.maximum(np.abs((a % 1) - .5) / (1. if 1 else 1), np.abs((b % 1) - .5) * 1)) * np.where(chk > 0, 1, .0)
    inside = 1 - step(.83, .835, r); h = 5 * loz * inside; h += 5.5 * step(.875, .885, r); h -= 9 * np.exp(-((r - .855) / .011) ** 2)
    for s in (-1, 1): h -= 26 * (1 - step(.028, .034, np.hypot((X - s * .6) * .5, Y)))
    f = noise(N, N, 12, 31, .9); n = noise(N, N, 260, 32); h += .28 * f; top = step(3, 5, h) ; dirt = sat((1 - top) * (.65 + .25 * n)); wear = top * step(-.4, 1.2, n + .4 * f)
    c = col(.145, .14, .135) * (1 + .12 * f)[..., None]; c = mix(c, rusty(f * .8 + n * .3) * .75, sat(.45 + .2 * n) * (1 - wear * .8)); c = mix(c, col(.40, .385, .37), wear * .65); c = mix(c, col(.36, .30, .22), dirt * .75)
    save('Manhole', c, h, 2926, sat(wear * .9 + .15) * (1 - dirt), sat(.82 - .42 * wear + .06 * f), (1 - step(.975, .98, r)), wrap=False)
@bake
def Railing():      # 4 m x 1 m of balcony rail: square bars, three flats, welds, paint off in flakes
    W, H = 2048, 512; y, x = np.mgrid[0:H, 0:W].astype('f4'); u = x / 8; v = 64 - y / 8; pr = lambda d, w: sat(1 - np.abs(d) / w)
    bx = (u % 16) - 1.5; bar = pr(bx, 1.5); fr = np.maximum(pr(u - 2, 2), pr(u - 254, 2)); rl = np.maximum.reduce([pr(v - 60.2, 3.8), pr(v - 2.5, 2.5), pr(v - 29.5, 1.8)])
    s = np.maximum.reduce([bar, fr, rl]); a = (s > .02).astype('f4'); h = 9 * np.minimum(s * 3, 1) + 5 * np.minimum(rl * 4, 1); n = noise(H, W, 90, 41, 1.4); f = noise(H, W, 7, 42, .9)
    weld = np.minimum(bar, 1) * np.maximum.reduce([np.exp(-((v - k) / .8) ** 2) for k in (56, 5.5, 31.6, 27.4)]); h += 3 * weld
    ru = step(.1, .5, n * .8 + f * .35 + weld * 1.5 - .25); h -= .5 * ru; h += .25 * ru * f; c = np.broadcast_to(col(.155, .165, .165), (H, W, 3)) * (1 + .06 * n)[..., None]; c = mix(c, col(.27, .28, .28), step(.75, 1, s) * .35 * (1 - ru)); c = mix(c, rusty(f * .9), ru)
    save('Railing', c, h, 512, (1 - ru) * .25, sat(.42 + .42 * ru + .05 * f), a, wrap=False)
def wob(N, seed, amp=.14): return noise(N, N, N / 14, seed, 1.5) * amp * .28
@bake
def ShellHole():      # a shell through plaster and block wall: 1.5 m, the blocks' courses broken back to a black core
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); X, Y = (x - N / 2) / (N / 2), (N / 2 - y) / (N / 2); an = np.arctan2(Y, X); r = np.hypot(X, Y) + .05 * np.sin(an * 3 + 1.3) + .03 * np.sin(an * 7 + .4) + wob(N, 51)
    f = noise(N, N, 10, 52, .9); m = noise(N, N, 70, 53, 1.3); u, v = x / 8, 256 - y / 8; row = np.floor(v / 22); bx = (u + (row % 2) * 20) % 40; by = v % 22; jt = np.minimum(np.minimum(bx, 40 - bx), np.minimum(by, 22 - by)); joint = 1 - step(1.1, 2.0, jt + .25 * f)
    bid = (np.floor((u + (row % 2) * 20) / 40) * 7.13 + row * 3.7); rb = np.sin(bid * 91.7) * .5 + .5; brick = (np.sin(bid * 37.1) > .1).astype('f4')
    rw = r + (rb - .5) * .11; deep = 1 - step(.27, .36, rw); wall = 1 - step(.575, .60, r + .02 * m)
    h = np.where(wall > .5, -22 - 8 * joint + 2.2 * m + 1.0 * f + (rb - .5) * 9, -2 + 1.2 * m + .6 * f); h = lerp(h, -150 + 20 * m, deep); ring = step(.58, .95, r); h += 2 * ring
    c = mix(np.broadcast_to(col(.54, .52, .48), (N, N, 3)), col(.56, .33, .235), brick) * (1 + .10 * m + .07 * f)[..., None]; c = mix(c, col(.40, .37, .33), joint); c = c * lerp(.55, 1, step(.3, .56, rw))[..., None]
    pl = col(.60, .565, .50) * (1 + .06 * m + .05 * f)[..., None]; c = mix(c, pl, 1 - wall); c = mix(c, col(.035, .032, .03), deep)
    a = np.where(r < .6, 1, (m * .16 + .5 + .06 * f > (r - .58) * 2.6)).astype('f4') * (r < .95)
    save('ShellHole', c, h, 1365, 0, sat(.9 - .03 * f), a, wrap=False)
@bake
def Pocks():      # a burst on a wall, 2 m: each pit a cone with a chipped, paler rim
    N = 2048; r = np.random.default_rng(61); h = np.zeros((N, N), 'f4'); a = np.zeros((N, N), 'f4'); core = np.zeros((N, N), 'f4'); f = noise(N, N, 9, 62, .9); m = noise(N, N, 46, 63, 1.2)
    for _ in range(140):
        an, d = r.random() * 6.283, r.random() ** .6 * 120; cx, cy = (128 + np.cos(an) * d) * 8, (128 + np.sin(an) * d) * 8; pit = (1.2 + r.random() * 1.8) * 8; chip = pit + (1 + r.random() * 3.5) * 8; R = int(chip * 1.7) + 4
        x0, x1, y0, y1 = int(max(cx - R, 0)), int(min(cx + R, N)), int(max(cy - R, 0)), int(min(cy + R, N))
        if x1 <= x0 or y1 <= y0: continue
        Y, X = np.mgrid[y0:y1, x0:x1].astype('f4'); s = np.s_[y0:y1, x0:x1]; rr = np.hypot(X - cx, Y - cy) + m[s] * chip * .16 + f[s] * 1.6
        h[s] = np.minimum(h[s], -26 * sat(1 - rr / pit) ** .7 * (pit / 24) - 5 * (1 - step(chip * .72, chip, rr))); a[s] = np.maximum(a[s], 1 - step(chip * .94, chip, rr)); core[s] = np.maximum(core[s], 1 - step(pit * .25, pit, rr))
    c = col(.50, .47, .42) * (1 + .08 * m + .10 * f)[..., None]; c = mix(c, col(.055, .05, .045), core); save('Pocks', c, h + .4 * f * (a > 0), 1024, 0, .92, sat(a * (.82 + .18 * core)), wrap=False)
def strokes(N, fn, ss=2): im = Image.new('L', (N * ss, N * ss), 0); fn(ImageDraw.Draw(im), ss); return np.asarray(im.resize((N, N), Image.LANCZOS)).astype('f4') / 255
@bake
def Crack():      # cracks in paving: 2 m, from 9 mm to a hair, branching
    N = 2048; r = np.random.default_rng(7)
    def dr(d, ss):
        def walk(x, y, a, w, n, lv):
            for s in range(n):
                a += r.normal(0, .26); nx, ny = x + np.cos(a) * 7, y + np.sin(a) * 7
                if not (40 < nx < N - 40 and 40 < ny < N - 40): return
                ww = max(1.2, w * (1 - s / n) ** .7); d.line([x * ss, y * ss, nx * ss, ny * ss], fill=255, width=int(ww * ss + .5)); x, y = nx, ny
                if lv < 3 and r.random() < .035: walk(x, y, a + r.choice([-1, 1]) * r.uniform(.6, 1.2), ww * .6, n // 2, lv + 1)
        for _ in range(6): walk(N / 2 + r.uniform(-400, 400), N / 2 + r.uniform(-400, 400), r.random() * 6.28, r.uniform(5, 10), 190, 0)
    c = strokes(N, dr); lip = blur(c, 5); h = -9 * blur(c, 1.2) - 2.5 * lip; f = noise(N, N, 8, 72, .9); a = (np.maximum(c, lip * 1.4) > .38).astype('f4')
    save('Crack', mix(np.broadcast_to(col(.24, .225, .20), (N, N, 3)), col(.035, .03, .027), step(.2, .7, c)) * (1 + .08 * f)[..., None], h, 1024, 0, .95, a, wrap=False)
@bake
def Crater():      # a mortar's scorch: 3 m, black core, burnt streaks thrown outward, dust
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); X, Y = (x - N / 2) / (N / 2), (y - N / 2) / (N / 2); r = np.hypot(X, Y); an = np.arctan2(Y, X); f = noise(N, N, 12, 82, 1.); m = noise(N, N, 200, 81, 1.5)
    ray = noise(64, N, 120, 83, 1.2)[(r * 9).astype(int) % 64, ((an / 6.2832 + .5) * (N - 1)).astype(int)]; ray = blur(ray, 1.5, False); rr = r + m * .07 + ray * .055 * step(.1, .7, r)
    a = sat(1.06 - rr * 1.12) ** 1.15 * sat(.86 + .10 * f + .08 * ray); h = -55 * np.exp(-(rr / .2) ** 2) + 9 * np.exp(-((rr - .33) / .09) ** 2) + (1.2 * f + 3 * m) * np.exp(-(r / .5) ** 2)
    c = mix(np.broadcast_to(col(.032, .029, .026), (N, N, 3)), col(.115, .10, .085), step(.12, .75, rr + .05 * f)) * (1 + .16 * f)[..., None]; save('Crater', c, h, 683, 0, .96, sat(a) * (r < .995), wrap=False)
@bake
def Patch():      # a mended square of road, 2.5 m: its own chippings, tar bled out round the edge
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); s = np.maximum(np.abs(x / N * 2 - 1), np.abs(y / N * 2 - 1)) + wob(N, 91, .16); d1, d2, i, _ = cells(N, N, 26000, 92); g = np.random.default_rng(93).random(26000)[i]; f = noise(N, N, 10, 94, .9); m = noise(N, N, 330, 95)
    st = step(1.2, 5, d2 - d1); ed = step(.80, .845, s); c = col(.30, .29, .275) * (.72 + .55 * g * st + .06 * m)[..., None]; c = mix(c, col(.10, .095, .09), ed * .8); save('Patch', c, 2.4 * st * (.5 + g) + .5 * m - 4 * ed + .2 * f, 820, 0, sat(.86 - .22 * ed + .04 * f), (s < .85).astype('f4'), wrap=False)
def sandy(N, M, seed): f = noise(N, M, 5, seed, .6); m = noise(N, M, 260, seed + 1); rip = np.sin((np.mgrid[0:N, 0:M][0] + 34 * noise(N, M, 420, seed + 2)) * 2 * np.pi / 73.14 * 1.0); return f, m, rip
@bake
def SandSheet():      # sand blown over asphalt, 4 m
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); f, m, rip = sandy(N, N, 101); r = np.hypot(x / N * 2 - 1, y / N * 2 - 1) + wob(N, 104, .5); thick = sat((.95 - r) * 2.2) * sat(.62 + .24 * m + .10 * rip); a = sat(thick * .95 + .05 * f * step(0, .3, thick)) * .86
    save('SandSheet', col(.64, .55, .405) * (1 + .05 * f + .04 * m + .03 * rip)[..., None], (5 * rip + 1.0 * f) * thick + 8 * thick, 512, 0, .97, a, wrap=False)
@bake
def Sand():      # a drift along a kerb: deep at the left, feathering out
    N, M = 2048, 512; y, x = np.mgrid[0:N, 0:M].astype('f4'); f, m, rip = sandy(N, M, 111); u = x / M + .05 * m; a = sat(1 - u * 1.1) ** 1.5 * sat(.80 + .14 * m + .08 * f); save('Sand', col(.69, .595, .44) * (1 + .05 * f + .04 * m)[..., None], 45 * sat(1 - u) ** 2 + 2.5 * rip * sat(1 - u) + .8 * f, 512, 0, .97, sat(a * .9), wrap=False)
def stain(name, N, M, c, a, seed): f = noise(N, M, 6, seed, .7); save(name, np.broadcast_to(col(*c), (N, M, 3)) * (1 + .10 * f)[..., None], .25 * f * a, 1024, 0, .93, sat(a), wrap=False)
@bake
def Grime():      # splash and damp along a wall's foot; tiles sideways
    N = 1024; v = 1 - np.mgrid[0:N, 0:N][0] / N; run = noise(N, N, 150, 121, 1.4, (.1, 1)); m = noise(N, N, 220, 122, 1.4); f = noise(N, N, 9, 123, .9); top = sat(1 - v * lerp(1.0, 1.35, sat(.5 + .25 * run))); stain('Grime', N, N, (.19, .155, .115), top ** 1.7 * .74 * sat(.80 + .14 * run + .12 * m + .05 * f) + .14 * (1 - step(.05, .12, v + .02 * m)), 124)
@bake
def Streak():      # a rain run below a sill
    N, M = 2048, 1024; y, x = np.mgrid[0:N, 0:M].astype('f4'); d = y / N; u = x / M * 2 - 1; run = noise(N, M, 110, 131, 1.3, (.04, 1)); run2 = noise(N, M, 26, 132, 1.1, (.03, 1)); f = noise(N, M, 8, 133, .8); a = sat(1 - np.abs(u) * (1.1 - d * .3)) * (1 - d) ** 1.3 * sat(.42 + .26 * run + .16 * run2 + .04 * f); stain('Streak', N, M, (.155, .127, .098), a * .95, 134)
@bake
def Soot():      # above a burnt window
    N, M = 2048, 1024; y, x = np.mgrid[0:N, 0:M].astype('f4'); v = 1 - y / N; u = x / M * 2 - 1; m = noise(N, M, 240, 141, 1.5, (.6, 1)); f = noise(N, M, 14, 142, 1.); a = sat(1 - np.abs(u + .05 * m) / (.35 + v * .65 + .10 * m)) * (1 - v) ** .8 * sat(.80 + .18 * m + .05 * f); stain('Soot', N, M, (.042, .038, .034), a * 1.3 * step(0, .03, 1 - v), 143)
@bake
def WornPaint():      # road paint worn to the asphalt, 2 m
    N = 2048; a = noise(N, N, 260, 151, 1.5) * .55 + noise(N, N, 40, 152, 1.1) * .5 + noise(N, N, 9, 153, .8) * .35; f = noise(N, N, 7, 154, .7); k = (a > .02).astype('f4'); save('WornPaint', col(.86, .835, .77) * (1 + .05 * f)[..., None] * lerp(.72, 1, step(0, .5, a))[..., None], .9 * blur(k, 1.2) + .25 * f, 1024, 0, sat(.62 + .05 * f), k)
@bake
def Sign():      # a shop's enamelled sheet-steel board, 2 x 0.5 m: folded edge, screws, rust round them, faded
    H, W = 512, 2048; y, x = np.mgrid[0:H, 0:W].astype('f4'); e = np.minimum(np.minimum(x, W - x), np.minimum(y, H - y)); n = noise(H, W, 240, 161); f = noise(H, W, 8, 162, .9); run = noise(H, W, 160, 163, 1.4, (.08, 1)); h = 7 * np.exp(-((e - 22) / 13) ** 2) + .6 * n; sc = np.full((H, W), 1e9, 'f4')
    for sx in (60, 700, 1348, 1988):
        for sy in (56, 456): sc = np.minimum(sc, np.hypot(x - sx, y - sy))
    h += 3 * (1 - step(9, 13, sc)); ru = step(.9, 1.7, n * .4 + noise(H, W, 40, 164, 1.2) * .6 + 1.6 * np.exp(-sc / 26) + .9 * np.exp(-e / 9) + .25 * run); band = step(20, 24, e) * (1 - step(34, 38, e))
    c = np.ones((H, W, 3), 'f4') * (.80 + .05 * n + .05 * run + .02 * f)[..., None]; c = mix(c, col(.98, .97, .93), band * .5); c = mix(c, rusty(f * .9) * 1.1, ru); save('Sign', c, h + .25 * ru * f, 1024, 0, sat(.36 + .06 * n + .5 * ru), wrap=False)
@bake
def DryGrass():      # a tuft, 0.6 m: 170 blades, each tapering and bending, pale at the tip
    N = 2048; r = np.random.default_rng(171); ss = 1; im = Image.new('RGBA', (N, N), (118, 103, 66, 0)); d = ImageDraw.Draw(im); ht = Image.new('L', (N, N), 0); dh = ImageDraw.Draw(ht)
    for k in range(170):
        x0 = r.normal(N / 2, N * .17); lean = r.normal(0, .34) + (x0 - N / 2) / N * .9; L = r.uniform(.35, .97) * N; w = r.uniform(9, 19); b = r.uniform(-.5, .5); c0 = np.array([.36, .31, .18]) * r.uniform(.8, 1.15); c1 = np.array([.72, .63, .42]) * r.uniform(.8, 1.12); P = []
        for s in np.linspace(0, 1, 26): P.append((x0 + lean * L * s + b * L * .35 * s * s * (1 if lean > 0 else -1), N - 1 - L * s * (1 - .12 * s * abs(lean)), w * (1 - s) ** .75 + 1.5))
        for (xa, ya, wa), (xb, yb, wb), s in zip(P, P[1:], np.linspace(0, 1, 25)): q = [(xa - wa / 2, ya), (xa + wa / 2, ya), (xb + wb / 2, yb), (xb - wb / 2, yb)]; c = lerp(c0, c1, s); d.polygon(q, fill=tuple(int(255 * min(v, 1)) for v in c) + (255,)); dh.polygon(q, fill=int(60 + 190 * k / 170))
    a = np.asarray(im).astype('f4') / 255; f = noise(N, N, 60, 172, 1.2, (.1, 1)); save('DryGrass', a[..., :3] * (1 + .10 * f)[..., None], np.asarray(ht).astype('f4') / 255 * 5, 3400, 0, .85, a[..., 3], wrap=False)
@bake
def Grass():      # the median's thin grass over dirt, 1 m: short blades laid every way, tiling
    N = 2048; r = np.random.default_rng(181); cov = noise(N, N, 420, 182, 1.5); im = Image.new('RGB', (N, N), (104, 86, 62)); d = ImageDraw.Draw(im); ht = Image.new('L', (N, N), 20); dh = ImageDraw.Draw(ht)
    for k in range(60000):
        x, y = r.random(2) * N
        if cov[int(y) % N, int(x) % N] < r.normal(-.25, .5): continue
        an, L, w = r.random() * 6.283, r.uniform(22, 80), r.uniform(2.5, 5.5); g = r.random(); dry = r.random() < .4; c = lerp(np.array([62, 80, 30.]), np.array([128, 136, 66.]), g) if not dry else lerp(np.array([120, 104, 60.]), np.array([182, 162, 106.]), g); x2, y2 = x + np.cos(an) * L, y + np.sin(an) * L; px, py = -np.sin(an) * w, np.cos(an) * w
        for ox in ((0, N, -N) if min(x, x2) < 0 or max(x, x2) > N else (0,)):
            for oy in ((0, N, -N) if min(y, y2) < 0 or max(y, y2) > N else (0,)): q = [(x + px + ox, y + py + oy), (x - px + ox, y - py + oy), (x2 + ox, y2 + oy)]; d.polygon(q, fill=tuple(int(v) for v in c)); dh.polygon(q, fill=int(70 + 180 * k / 60000))
    f = noise(N, N, 12, 183, .9); m = noise(N, N, 70, 184, 1.2); hh = np.asarray(ht).astype('f4') / 255; save('Grass', np.asarray(im).astype('f4') / 255 * (1 + .08 * f + .04 * m)[..., None], blur(hh, .8) * 9 + (hh < .1) * (1.2 * m + .6 * f), 2048, 0, .93)

# ---- surfaces laid by the place in the world (Benghazi/CityStone): the colour is the material's, these only vary it
@bake
def MetalPainted():      # 1 m of painted steel: orange-peel, chips to bare steel with a rust halo, rust runs
    N = 2048; n = noise(N, N, 300, 201); m = noise(N, N, 46, 202, 1.2); f = noise(N, N, 7, 203, .8); run = noise(N, N, 200, 204, 1.4, (.08, 1)); q = m * .62 + n * .42 + f * .14; chip = step(1.62, 1.74, q); halo = step(1.25, 1.7, q) * (1 - chip); bare = chip * step(-.1, .6, noise(N, N, 22, 205, 1.1)); ru = sat(chip - bare + halo * .65 + .3 * step(1.3, 2.4, run))
    c = np.ones((N, N, 3), 'f4') * (.60 * (1 + .045 * n + .02 * f + .03 * run))[..., None]; c = mix(c, rusty(f * .8 + m * .3) * 1.15, ru); c = mix(c, col(.66, .65, .63), bare); save('MetalPainted', c, -.45 * chip + .10 * f + .22 * ru * f, 2048, bare, sat(.46 + .04 * n + .40 * ru - .1 * bare))
@bake
def MetalRust():      # 1 m of steel rusted through: scale, pits, flakes
    N = 2048; n = noise(N, N, 260, 211); m = noise(N, N, 60, 212, 1.2); f = noise(N, N, 8, 213, .9); d1, d2, i, _ = cells(N, N, 900, 214); fl = np.random.default_rng(215).random(900)[i]; sc = step(.45, .55, fl) * step(1, 6, d2 - d1 + 3 * f); pit = step(1.5, 2.2, m + .4 * f)
    c = rusty(m * .6 + f * .5 + .4 * n) ; c = mix(c, col(.16, .115, .095), sc * .55); save('MetalRust', c, .8 * sc - 1.3 * pit + .35 * f + .4 * m, 2048, sat(.18 * sc), sat(.86 + .05 * f - .12 * sc))
@bake
def Burlap():      # 0.4 m of sacking: a plain weave of round threads, slubs, dust
    N = 2048; y, x = np.mgrid[0:N, 0:N].astype('f4'); K = 128; w1 = noise(N, N, 120, 221, 1.3) * .22; w2 = noise(N, N, 120, 222, 1.3) * .22; u, v = x / N * K + w1, y / N * K + w2; pu, pv = np.abs(np.sin(np.pi * u)), np.abs(np.sin(np.pi * v)); par = (np.floor(u) + np.floor(v)) % 2; over = np.where(par > 0, pu ** .6 * (.55 + .45 * pv), pv ** .6 * (.55 + .45 * pu)); f = noise(N, N, 6, 223, .7, (1, 1)); m = noise(N, N, 300, 224)
    save('Burlap', col(.62, .57, .47) * (.62 + .48 * over + .06 * f + .05 * m)[..., None], .9 * over + .12 * f + .5 * m, 5120, 0, .96)
@bake
def Cloth():      # 0.5 m of upholstery / carpet: a fine pile, worn and stained
    N = 2048; f = noise(N, N, 5, 231, .5); g = noise(N, N, 22, 232, 1., (1, .35)); n = noise(N, N, 400, 233, 1.5); w = noise(N, N, 160, 234, 1.6); save('Cloth', col(.60, .59, .57) * (1 + .13 * f + .07 * g + .08 * n)[..., None] * lerp(1, .78, step(1., 2.2, n))[..., None], .35 * f + .4 * g + 2.2 * w, 4096, 0, .97)
@bake
def Plastic():      # 0.5 m of moulded plastic / enamel / packaging: faint grain, scuffs, dust
    N = 2048; f = noise(N, N, 6, 241, .6); n = noise(N, N, 380, 242, 1.5); s = step(2.1, 2.9, noise(N, N, 70, 243, 1.1, (1, .05))) + step(2.2, 3., noise(N, N, 60, 244, 1.1, (.05, 1))); s = sat(s); save('Plastic', col(.62, .62, .61) * (1 + .03 * n + .012 * f + .10 * s)[..., None], .02 * f - .06 * s + .15 * n, 4096, 0, sat(.42 + .05 * n + .22 * s + .10 * step(.6, 1.8, n)))
@bake
def Clay():      # 0.4 m of fired brick: pores, chips, sand faces
    N = 2048; f = noise(N, N, 8, 251, .8); m = noise(N, N, 50, 252, 1.2); n = noise(N, N, 320, 253, 1.5); pore = step(1.7, 2.3, noise(N, N, 14, 254, 1.)); save('Clay', np.stack([.63 + .03 * n, .60 - .01 * n, .58 - .02 * n], -1) * (1 + .09 * m + .08 * f - .35 * pore)[..., None], .35 * f + .8 * m - 1.6 * pore, 5120, 0, .95)
@bake
def Rubber():      # 0.5 m of tyre rubber: perished, dusty
    N = 2048; d1, d2, i, _ = cells(N, N, 2600, 261); f = noise(N, N, 7, 262, .7); n = noise(N, N, 260, 263); ck = (1 - step(.6, 3.2, d2 - d1 + f)) * step(.2, 1.2, n); save('Rubber', np.ones((N, N, 3), 'f4') * (.55 * (1 + .10 * n + .07 * f - .4 * ck))[..., None], .12 * f - .7 * ck, 4096, 0, sat(.80 + .05 * n + .1 * ck))

# ---- the scans: height integrated from their normals (Frankot and Chellappa 1988: exact for a tile), occlusion from that
def scan(name, folder, res):
    n = np.asarray(Image.open(f'{A}{folder}/{name}_nor_gl_{res}.jpg').convert('RGB')).astype('f4') / 127.5 - 1; nz = np.maximum(n[..., 2], .15); p, q = -n[..., 0] / nz, n[..., 1] / nz      # dh/dx, dh/d(row)
    H, W = p.shape; wx = 2 * np.pi * np.fft.fftfreq(W)[None, :]; wy = 2 * np.pi * np.fft.fftfreq(H)[:, None]; d = wx * wx + wy * wy; d[0, 0] = 1; Z = (-1j * wx * np.fft.fft2(p) - 1j * wy * np.fft.fft2(q)) / d; Z[0, 0] = 0; h = np.real(np.fft.ifft2(Z)).astype('f4')
    h -= blur(h, W / 8); ao = occl(h * 1.3); rp = f'{A}{folder}/{name}_rough_{res}.jpg'; df = np.asarray(Image.open(f'{A}{folder}/{name}_diff_{res}.jpg').convert('L')).astype('f4') / 255
    if os.path.exists(rp): ro = np.asarray(Image.open(rp).convert('L')).astype('f4') / 255; src = 'scanned'
    else: ro = sat(.88 - .25 * (df - blur(df, 24)) - .10 * (ao - ao.mean())); src = 'from the relief'
    lo, hi = np.percentile(h, [1, 99]); m = np.stack([np.zeros_like(h), ao, sat((h - lo) / (hi - lo)), 1 - ro], -1); Image.fromarray(im8(m)).save(f'{OUT}{name}_mask.png'); print(f'{name:28} {W}  AO mean {ao.mean():.2f} 5% {np.percentile(ao, 5):.2f}  rough {ro.mean():.2f} ({src})', flush=True)
def scans():
    two = {f[:-len('_nor_gl_2k.jpg')] for f in os.listdir(A + 'PolyHaven2k') if f.endswith('_nor_gl_2k.jpg')}; one = {f[:-len('_nor_gl_1k.jpg')] for f in os.listdir(A + 'PolyHaven') if f.endswith('_nor_gl_1k.jpg')} - two
    for n in sorted(two): scan(n, 'PolyHaven2k', '2k')
    for n in sorted(one): scan(n, 'PolyHaven', '1k')
B['scans'] = scans
for k, f in B.items():
    if not only or k in only: f()
