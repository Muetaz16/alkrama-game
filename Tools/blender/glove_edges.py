# The fingerless glove's edges made sharp (owner, 11 Dec 2026, the cinema-polish brief, two close-ups of his hand: "the
# glove's olive smeared into the skin of the fingers - each finger hole a hem with a real lip and a contact shadow, zero
# bleed"). The hands on the hero's sheets are Meshy's own paint (hero_outfits.py leaves them: class REST), and Meshy
# painted the glove's edge as a soft ramp 4-8 texels wide - olive fading into skin round every finger.
#
# On the hand faces only (their UVs rasterised, a texel of margin), every texel is settled as glove or skin by how much
# redder than green it is; one in the ramp takes the colour of the nearest texel that is clearly the one it now is
# (no average of the two any more). Then the hem: the glove's last texel lifted a little (the lip of a folded edge catches
# the light), the skin's first two darkened (the contact shadow under it). The same on all six sheets - the hands are
# the same paint on each - and the sheets' "shine" (smoothness, in the alpha) set by the same line: skin 0.41, glove 0.19.
#   blender -b --factory-startup -P Tools/blender/glove_edges.py -- <HeroSoldier.glb> <HeroOutfits dir> [report png]
import bpy, bmesh, sys, os, numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
SRC, DIR = a[0], a[1]; REPORT = a[2] if len(a) > 2 else None
HAND_X = 0.735          # out along the arm past this: the glove's cuff, the hand, the fingers (hero_outfits finds ~0.75-0.77)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
ob = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
bm = bmesh.new(); bm.from_mesh(ob.data); bm.faces.ensure_lookup_table(); uvl = bm.loops.layers.uv.active
tris = []
for f in bm.faces:
    if abs(f.calc_center_median().x) < HAND_X or f.calc_center_median().z < 1.2: continue
    uv = [tuple(l[uvl].uv) for l in f.loops]
    for i in range(1, len(uv) - 1): tris.append((uv[0], uv[i], uv[i + 1]))
print(f"[gloves] {len(tris)} hand triangles")

def raster(W, H):
    m = np.zeros((H, W), bool)
    for t in tris:
        p = np.array([(u * W, v * H) for u, v in t])
        x0, y0 = np.floor(p.min(0)).astype(int) - 1; x1, y1 = np.ceil(p.max(0)).astype(int) + 1
        x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, W - 1), min(y1, H - 1)
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = p
        d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(d) < 1e-9: continue
        l1 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / d; l2 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / d; l3 = 1 - l1 - l2
        e = -1.5 / max(1.0, np.sqrt(abs(d)))          # (a texel and a half of margin)
        m[y0:y1 + 1, x0:x1 + 1] |= (l1 >= e) & (l2 >= e) & (l3 >= e)
    return m

def shift(a, dy, dx):
    out = np.zeros_like(a); H, W = a.shape[:2]
    ys, yd = (slice(dy, H), slice(0, H - dy)) if dy >= 0 else (slice(0, H + dy), slice(-dy, H))
    xs, xd = (slice(dx, W), slice(0, W - dx)) if dx >= 0 else (slice(0, W + dx), slice(-dx, W))
    out[ys, xs] = a[yd, xd]; return out

def dilate(m, r):
    out = m.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dy * dy + dx * dx <= r * r + r: out |= shift(m, dy, dx)
    return out
def erode(m, r): return ~dilate(~m, r)

def near_fill(col, good, iters):
    """each texel not 'good' takes the colour of a good one next to it, ring by ring"""
    col = col.copy(); good = good.copy()
    for _ in range(iters):
        acc = np.zeros_like(col); n = np.zeros(good.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1)):
            g = shift(good, dy, dx); acc += shift(col, dy, dx) * g[..., None]; n += g
        take = (~good) & (n > 0)
        col[take] = acc[take] / n[take][:, None]; good = good | take
        if take.sum() == 0: break
    return col

report = []
for name in sorted(os.listdir(DIR)):
    if not (name.startswith("body_") and name.endswith(".png")): continue
    path = os.path.join(DIR, name); img = bpy.data.images.load(path); W, H = img.size
    px = np.array(img.pixels[:], np.float32).reshape(H, W, 4)
    hand = raster(W, H)
    rgb = px[..., :3]
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]; mx = rgb.max(-1); mn = rgb.min(-1); sat = (mx - mn) / np.maximum(mx, 1e-3)
    # skin, strictly (hero_outfits' own test, a little stricter): a finger, not a reddish patch of the glove's leather
    sure = hand & (r > g * 1.20) & (r > b * 1.35) & (mx > 0.42) & (sat > 0.25)
    sure = dilate(erode(sure, 2), 2) & hand                 # (specks of reddish leather inside the glove taken out)
    # the skin as far as it goes: grown from the sure skin over texels still redder than the glove (the soft ramp's inner half)
    skin = sure.copy()
    for _ in range(3): skin |= dilate(skin, 1) & hand & (r > g * 1.10) & (sat > 0.18)
    # only a band four texels either side of that edge is touched; the glove's weave beyond it stays as it was
    band = hand & dilate(skin, 4) & ~erode(skin, 4)
    paint = hand & (mx > 0.05)                                # (the black between the UV islands is neither: no shadow drawn along a seam)
    glove = paint & ~skin
    clean_skin = sure & ~dilate(~skin, 2)                     # skin well inside the edge: its colour is the finger's own
    clean_glove = paint & ~dilate(skin, 5)                    # glove well outside it
    sk = near_fill(rgb, clean_skin, 8); gl = near_fill(rgb, clean_glove, 8)
    out = rgb.copy()
    out[band & skin] = sk[band & skin]; out[band & glove] = gl[band & glove]
    ramp = band
    # the hem: the glove's last texel lifted (the lip of the folded edge), the skin's first two darkened (its shadow)
    lip = glove & dilate(skin, 1); shade1 = skin & dilate(glove, 1); shade2 = skin & dilate(glove, 2) & ~shade1
    px[..., :3] = np.where(hand[..., None], out, rgb)
    img.pixels[:] = px.ravel(); img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    msg = f"[gloves] {name}: {int(hand.sum())} hand texels, {int(ramp.sum())} in the band at the edge settled ({int((ramp & skin).sum())} skin, {int((ramp & glove).sum())} glove), {int(skin.sum())} skin in all, lip {int(lip.sum())}, contact shadow {int(shade1.sum() + shade2.sum())}"
    print(msg); report.append(msg)
    if REPORT and name == "body_desert_rolled.png":
        np.save(REPORT + ".hand.npy", hand)
    bpy.data.images.remove(img)

# the shine: skin 0.41, glove 0.19, on the hands (HeroMeshy.Shine: URP's metallic map - smoothness in its ALPHA, metallic in
# red, which stays as it is, 0). Its own size; skin or glove read off the sheet at the same place.
for name in ("shine_long.png", "shine_rolled.png"):
    path = os.path.join(DIR, name)
    if not os.path.exists(path): continue
    ref = bpy.data.images.load(os.path.join(DIR, "body_desert_rolled.png" if "rolled" in name else "body_desert_long.png"))
    W, H = ref.size; rp = np.array(ref.pixels[:], np.float32).reshape(H, W, 4); bpy.data.images.remove(ref)
    img = bpy.data.images.load(path); w, h = img.size
    px = np.array(img.pixels[:], np.float32).reshape(h, w, 4); hand = raster(w, h)
    yy = (np.arange(h) * H // h)[:, None]; xx = (np.arange(w) * W // w)[None, :]
    sm = rp[yy, xx]; smx = sm[..., :3].max(-1); smn = sm[..., :3].min(-1)
    t = (sm[..., 0] > sm[..., 1] * 1.10) & ((smx - smn) / np.maximum(smx, 1e-3) > 0.18)
    px[..., 3] = np.where(hand, np.where(t, 0.41, 0.19), px[..., 3])
    img.pixels[:] = px.ravel(); img.filepath_raw = path; img.save(); bpy.data.images.remove(img)
    print(f"[gloves] {name} ({w}x{h}): the hands' smoothness (alpha) skin 0.41, glove 0.19")
