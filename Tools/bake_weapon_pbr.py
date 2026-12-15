#!/usr/bin/env python3
"""
Per-part 2K PBR bake for every baked weapon of the game: the five machine guns (Resources/Weapons/MG) and the AK
arsenal's four rifles and four stocks (Resources/Weapons/AK).   python Tools/bake_weapon_pbr.py [key ...]

For each texture set: the weapon's own mesh (.bin) is drawn into its UV sheet, so every texel knows the part it lies on
(body, cover, magazine, belt, stock) and where on the gun it is (metres, the gun's own axes). From the part, the place and
the source's colour each texel gets one material class, and each class its own response to light:

    class                     metal        smoothness    (what the light sees: the material's own scales are 1)
    steel, parkerized/blued   0.44-0.58    0.24-0.36     luminance 0.11-0.21, fine grain
    anodized aluminium        0.36-0.48    0.22-0.32     rails, alloy stocks
    polymer, paint            0.00-0.04    0.14-0.24
    wood, bakelite            0.00         0.22-0.34
    brass                     0.62-0.72    0.36-0.46     belts and cases
    rubber                    0.00         0.08-0.15     butt pads

and over them the wear of use, each laid where it comes from and nowhere else:
    edge wear     bright steel on the sharp convex edges of the metal (from the normal map's relief)
    soot          matte carbon round the muzzle device and the ejection port (from the place on the gun)
    heat patina   a faint bronze-blue on a machine gun's barrel ahead of the handguard
    dust          pale limestone dust in the hollows only (from the relief), the proud surfaces clean
    handling      a slow +-0.05 drift of the smoothness (oil, hands)
The normal map loses 70 % of its slow wobble on metal (the generator's clay ripples), its fine relief kept.
Nothing is ever transparent: the sheets are RGB (base, normal) and R metal / G occlusion / A smoothness (ms).

The untouched sources are kept in D:/Alkarama/mg_source/tex_backup and D:/Alkarama/ak_source/tex_backup (made by the
two earlier weathering scripts, whose masks and noise this one uses): every run starts from them.
"""
import os, sys, json, struct, shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import gaussian_filter

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
from weather_5_gpmgs import smoothstep, tileable_fbm, normal_cavity_and_edge
import weather_ak_arsenal as akw
import weapon_markings

ROOT = os.path.dirname(HERE)
MG_DIR = os.path.join(ROOT, "Assets", "Benghazi", "Resources", "Weapons", "MG"); MG_BAK = r"D:\Alkarama\mg_source\tex_backup"
AK_DIR = os.path.join(ROOT, "Assets", "Benghazi", "Resources", "Weapons", "AK"); AK_BAK = akw.BAK_DIR
NATO_DIR = os.path.join(ROOT, "Assets", "Benghazi", "Resources", "Weapons", "NATO"); NATO_BAK = r"D:\Alkarama\nato_source\tex_backup"; NATO_ZONES = r"D:\Alkarama\nato_source\zones"
TEX = 2048
# (15 Dec 2026, owner: "polish and bake the metals ... FHD -> 4K") a set whose untouched source is 4K or more is baked at 4096
# (the NATO rifles' from their GLBs: Tools/weapon_source_4k.py), the rest at 2048; BAKE_TEX=2048 holds every set at 2K.
# TS: the sheet's texels per 2K texel - every blur, spread and line width below that was tuned on 2K sheets is scaled by it,
# so a 4K sheet has the same masks, only twice as sharp
TS = 1.0
MG_KEYS = ["pkm", "m249", "hk_mg5", "m240b", "pkp"]
AK_KEYS = ["ak74", "ak12", "ak103b", "ak103g", "stock_ak12_evo", "stock_tactical", "stock_wire_fold", "stock_triangle_fold"]
NATO_KEYS = ["m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k"]
# what each set's furniture is made of, and its steel's own cast
KIND = {
    "pkm": dict(wood=True, olive=True), "m249": dict(olive=True, tan=True), "hk_mg5": dict(olive=True, tan=True, ral8000=True), "m240b": dict(), "pkp": dict(),
    "ak74": dict(wood=True), "ak12": dict(rail=True), "ak103b": dict(), "ak103g": dict(paint=True),
    "stock_ak12_evo": dict(pad=True), "stock_tactical": dict(alloy=True, pad=True), "stock_wire_fold": dict(), "stock_triangle_fold": dict(),
    # the NATO rifles: an anodised aluminium receiver and rail (ar), or a polymer body (the G36K's, the FAMAS's); tan
    # Cerakote/FDE where the source is tan (a coating: no metal); every one with its rubber butt pad
    "m4a1": dict(nato=True, ar=True), "hk416": dict(nato=True, ar=True, tan=True), "hk417": dict(nato=True, ar=True, tan=True),
    "scarh": dict(nato=True, ar=True, tan=True), "hk437": dict(nato=True, ar=True), "famas": dict(nato=True, polybody=True), "g36k": dict(nato=True, polybody=True),
}

def read_bin(path):
    d = open(path, "rb").read(); o = 4; n = struct.unpack_from("<i", d, o)[0]; o += 4; out = []
    for _ in range(n):
        ln = d[o]; o += 1; nm = d[o:o + ln].decode(); o += ln
        piv = np.frombuffer(d, "<f4", 3, o); o += 12
        nv, nt = struct.unpack_from("<ii", d, o); o += 8
        P = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3) + piv; o += nv * 12 + nv * 12
        U = np.frombuffer(d, "<f4", nv * 2, o).reshape(-1, 2); o += nv * 8
        T = np.frombuffer(d, "<i4", nt * 3, o).reshape(-1, 3); o += nt * 12
        out.append((nm, P, U, T))
    return out

def raster(parts, size):
    """Per texel: the part it lies on (0: none, i + 1) and the place on the gun of the triangle it is in."""
    pid = Image.new("L", (size, size), 0); ims = [Image.new("F", (size, size), 0.0) for _ in range(3)]
    dp = ImageDraw.Draw(pid); dd = [ImageDraw.Draw(i) for i in ims]
    for i, (nm, P, U, T) in enumerate(parts):
        px = U[T].astype(np.float64); px[:, :, 0] *= size; px[:, :, 1] = (1.0 - px[:, :, 1]) * size
        cen = P[T].mean(axis=1)
        for t in range(len(T)):
            pts = [(px[t, 0, 0], px[t, 0, 1]), (px[t, 1, 0], px[t, 1, 1]), (px[t, 2, 0], px[t, 2, 1])]
            dp.polygon(pts, fill=i + 1, outline=i + 1)
            for a in range(3): dd[a].polygon(pts, fill=float(cen[t, a]), outline=float(cen[t, a]))
    pid = np.asarray(pid); pos = np.stack([np.asarray(i, dtype=np.float32) for i in ims], axis=2)
    return pid, pos

def creases(parts, size, deg=38.0):
    """The mesh's own sharp edges drawn into the sheet: (convex 0..1, concave 0..1). Two faces that meet at more than
    "deg" make an edge; it is convex if each lies behind the other's plane. From the shape itself, so a set whose
    normal map is flat (a clean source) still wears on its corners and gathers dust in its grooves."""
    cv = Image.new("L", (size, size), 0); cc = Image.new("L", (size, size), 0); dv, dc = ImageDraw.Draw(cv), ImageDraw.Draw(cc)
    cosd = np.cos(np.radians(deg))
    for nm, P, U, T in parts:
        if len(T) == 0: continue
        _, weld = np.unique(np.round(P * 20000.0).astype(np.int64), axis=0, return_inverse=True); weld = weld.reshape(-1)
        W = weld[T]; a, b, c = P[T[:, 0]], P[T[:, 1]], P[T[:, 2]]
        fn = np.cross(b - a, c - a); ar = np.linalg.norm(fn, axis=1); fn = fn / np.maximum(ar, 1e-12)[:, None]; cen = (a + b + c) / 3.0
        e0 = np.concatenate([W[:, [0, 1]], W[:, [1, 2]], W[:, [2, 0]]]); f = np.tile(np.arange(len(T)), 3)
        loc = np.concatenate([np.tile([0, 1], (len(T), 1)), np.tile([1, 2], (len(T), 1)), np.tile([2, 0], (len(T), 1))])
        key = np.minimum(e0[:, 0], e0[:, 1]).astype(np.int64) * (int(weld.max()) + 1) + np.maximum(e0[:, 0], e0[:, 1])
        o = np.argsort(key, kind="stable"); key, f, loc = key[o], f[o], loc[o]
        pair = np.nonzero(key[1:] == key[:-1])[0]
        fa, fb = f[pair], f[pair + 1]
        sharp = ((fn[fa] * fn[fb]).sum(1) < cosd) & (ar[fa] > 1e-12) & (ar[fb] > 1e-12)
        convex = ((cen[fb] - cen[fa]) * fn[fa]).sum(1) < 0
        uv = U[T].astype(np.float64); uv[:, :, 0] *= size; uv[:, :, 1] = (1.0 - uv[:, :, 1]) * size
        for i in np.nonzero(sharp)[0]:
            d = dv if convex[i] else dc; wd = max(1, int(round((3 if convex[i] else 5) * TS)))
            for ff, ll in ((fa[i], loc[pair[i]]), (fb[i], loc[pair[i] + 1])):
                d.line([(uv[ff, ll[0], 0], uv[ff, ll[0], 1]), (uv[ff, ll[1], 0], uv[ff, ll[1], 1])], fill=255, width=wd)
    return (gaussian_filter(np.asarray(cv, dtype=np.float32) / 255.0, 1.1 * TS), gaussian_filter(np.asarray(cc, dtype=np.float32) / 255.0, 1.6 * TS))

def spread(mask, valid, r=5.0):
    """A mask known only on the drawn texels, carried a few texels over the islands' edges (the mips read there)."""
    r = r * TS; v = valid.astype(np.float32); ext = gaussian_filter(mask * v, r) / np.maximum(gaussian_filter(v, r), 1e-4)
    return np.where(valid, mask, ext)

def safe_save(im, path, tries=6):
    """(15 Dec 2026) written beside it and swapped in, again after a pause if Windows has the file held a moment (the 12-gun
    bake stopped twice on "Errno 22 Invalid argument" on its second gun's sheets while another program read them)"""
    import time
    for i in range(tries):
        tmp = path + ".tmp"
        try:
            im.save(tmp, format="PNG", compress_level=3); os.replace(tmp, path); return
        except OSError as e:
            if i == tries - 1: raise
            print(f"    (the sheet {os.path.basename(path)} could not be written: {e}; again in 2 s)"); time.sleep(2.0)

def soft(mask, r=2.0):
    return gaussian_filter(np.clip(mask, 0, 1).astype(np.float32), r * TS)

def sources(key, folder, bak):
    paths = {k: os.path.join(folder, f"{key}_{k}.png") for k in ("base", "normal", "ms")}
    baks = {k: os.path.join(bak, f"{key}_{k}_orig.png") for k in paths}
    stamps = {k: os.path.join(bak, f"{key}_{k}.stamp") for k in paths}
    os.makedirs(bak, exist_ok=True)
    for k in paths:
        # the file in the game is a script's own output (its time is in the stamp, or a source is already kept) or a
        # fresh one from the Blender build (taken as the new source)
        mine = os.path.exists(stamps[k]) and open(stamps[k]).read().strip() == repr(os.path.getmtime(paths[k]))
        if not os.path.exists(baks[k]) or (os.path.exists(stamps[k]) and not mine): shutil.copy2(paths[k], baks[k])
    return paths, baks, stamps

def bake(key, idx):
    mg = key in MG_KEYS; nato = key in NATO_KEYS; kind = KIND[key]
    folder, bak = (MG_DIR, MG_BAK) if mg else (NATO_DIR, NATO_BAK) if nato else (AK_DIR, AK_BAK)
    if not os.path.exists(os.path.join(folder, key + "_base.png")): print(f"[{key}] no textures - skipped"); return
    paths, baks, stamps = sources(key, folder, bak)
    trial = os.environ.get("BAKE_OUT")          # a trial run: the sheets written there, the game's left as they are
    if trial: os.makedirs(trial, exist_ok=True); paths = {k: os.path.join(trial, f"{key}_{k}.png") for k in paths}
    meta = json.load(open(os.path.join(folder, key + ".json")))
    Image.MAX_IMAGE_PIXELS = None
    global TS
    w = h = 4096 if (os.environ.get("BAKE_TEX", "auto") != "2048" and max(Image.open(baks["base"]).size) >= 4096) else TEX
    TS = w / 2048.0; weapon_markings.TS = TS
    base = np.asarray(Image.open(baks["base"]).convert("RGB").resize((w, h), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    norm = np.asarray(Image.open(baks["normal"]).convert("RGB").resize((w, h), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    ms = np.asarray(Image.open(baks["ms"]).convert("RGBA").resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0
    orig_metal, orig_ao = ms[:, :, 0], ms[:, :, 1]
    # the engravings and numbers: the source read to the sheet's size - its finest band (under 2 texels) lifted 35 %, the
    # slow light and shade left alone (a frequency split, not a sharpen of everything: no halos on the outlines).
    # (15 Dec 2026, owner: "bring out the engravings") on every set now, not the NATO rifles' only
    fine = base - gaussian_filter(base, (1.1 * TS, 1.1 * TS, 0))
    base = np.clip(base + fine * 0.35, 0.0, 1.0)
    # and the engraved band itself (2-6 texels of 2K: the letters, the pins, the panel lines, the knurling), kept apart: the
    # palette pass below paints each part one even coat with 12 % of the source's swing, which takes them off with the
    # patches - they go back on over it (engrave, after weapon_markings.apply)
    lum_s = base @ np.array([0.299, 0.587, 0.114], np.float32)
    lo_s = gaussian_filter(lum_s, 3.0 * TS)
    engrave = np.clip((gaussian_filter(lum_s, 0.6 * TS) - lo_s) / np.maximum(lo_s, 0.06), -0.6, 0.6)
    r, g, b = base[:, :, 0], base[:, :, 1], base[:, :, 2]; lum = 0.299 * r + 0.587 * g + 0.114 * b

    parts = [p for p in read_bin(os.path.join(folder, key + ".bin")) if len(p[3])]; names = [p[0] for p in parts]      # (an empty part: a rifle with no handle cut clear)
    pid, pos = raster(parts, w); valid = pid > 0
    X, Y, Z = pos[:, :, 0], pos[:, :, 1], pos[:, :, 2]
    def on(name): return (pid == names.index(name) + 1) if name in names else np.zeros_like(valid)
    zmin = min(float(p[1][:, 2].min()) for p in parts); zmax = max(float(p[1][:, 2].max()) for p in parts)
    boreY = float(meta.get("boreY", 0.061)); muzzle = meta.get("muzzle"); eject = meta.get("eject")

    # ---------------- the classes
    zero = np.zeros_like(lum)
    brass = wood = paint = rubber = alu = zero; blank = zero; tip = zero
    if mg:
        brass = (smoothstep(0.32, 0.52, r) * smoothstep(0.24, 0.42, g) * smoothstep(0.10, 0.24, r - b) * smoothstep(0.06, 0.18, g - b) * (1.0 - smoothstep(0.12, 0.28, r - g)))
        # (brass is cartridges: on the belt, and in the box where rounds show - not the MG5's and the M249's sand furniture,
        #  whose colour is the same: that came out as 23 % of the MG5's sheet in metal 0.66)
        brass = brass * spread((on("belt") | (on("mag") & (not kind.get("tan")))).astype(np.float32), valid)
        # (15 Dec 2026) on the belt every lit round is a cartridge, whatever colour the source gave it: the PKP's are copper-pink
        # (r - g over 0.28, which the test above turns away as not brass) and came out dark steel; the M240B's and some of the
        # M249's an unlit grey-white. Warm or bright on the belt part is a case or a bullet; the links stay dark steel
        belt_k = spread(on("belt").astype(np.float32), valid)
        warm = smoothstep(0.22, 0.34, r) * smoothstep(0.03, 0.10, r - b) * smoothstep(0.17, 0.26, lum)
        bright = smoothstep(0.44, 0.56, lum)
        brass = np.maximum(brass, np.clip(warm + bright, 0.0, 1.0) * belt_k)
        tip = smoothstep(0.16, 0.26, r - g) * brass                                     # the bullets' gilding metal (tombac), not the case
        if kind.get("wood"): wood = smoothstep(0.24, 0.42, r) * smoothstep(0.12, 0.26, r - b) * smoothstep(0.05, 0.16, r - g) * (1.0 - brass)
        olive = smoothstep(0.16, 0.30, g) * smoothstep(0.03, 0.12, g - b) * smoothstep(0.00, 0.08, g - r * 0.92) * (1.0 - brass) * (1.0 - wood)
        tan = smoothstep(0.34, 0.50, r) * smoothstep(0.28, 0.44, g) * smoothstep(0.16, 0.30, b) * smoothstep(0.12, 0.22, r - b) * (1.0 - brass) * (1.0 - wood) * (1.0 - olive)
        # (paint only on the guns that carry it - the PKM's olive box, the M249's and the MG5's sand furniture and pouches.
        #  The sources also show pale, greyish patches of 'worn' steel: left as paint they stayed twice as light as the rest
        #  and the barrels read as bare silver in the sun. They are steel, and take the steel's dark finish)
        if not kind.get("olive"): olive = zero
        if not kind.get("tan"): tan = zero
        paint = np.clip(olive + tan, 0, 1)                                    # painted boxes, coloured polymer: their own colour, no metal
        gr = meta.get("gripR", [0, -0.08, -0.075]); body = on("body")
        # black polymer by its place: the stock behind the receiver and the pistol grip under it (the wooden gun's are wood by colour)
        stock = body & (Z < gr[2] - 0.095); grip = body & (np.abs(Z - gr[2]) < 0.034) & (Y < -0.028)
        if kind.get("wood"): stock = stock & False                           # (its stock is wood by colour, with a steel butt plate and hinge)
        poly = spread(((stock | grip) & valid).astype(np.float32), valid) * (1.0 - wood) * (1.0 - brass) * (1.0 - paint)
        rubber = zero if kind.get("wood") else spread((body & (Z < zmin + 0.012)).astype(np.float32), valid)
        rail_y = float(meta.get("railTopY", 9)); alu = spread((on("cover") & (Y > rail_y - 0.004) & (np.abs(X) < 0.013)).astype(np.float32), valid) * (1.0 - paint) if not kind.get("wood") else zero
        poly = np.clip(poly - rubber, 0, 1)
        if kind.get("ral8000"):
            # (15 Dec 2026, owner: "it has lost its desert paint - not mottled yellow"; the reference photograph's furniture is
            #  one even tan, 140/115/78) The Meshy source is a patchwork of tan and dark grey, and the colour test above followed
            #  the patches: 51 % of the sheet came out as dark steel in blotches over the receiver, the cover and the stock.
            #  Here the colours go by their place, as on the gun: black steel for the barrel ahead of the handguard, the muzzle
            #  and the front sight, the bipod, the rear sight, the carrying handle and the butt pad; the rest of the body, the
            #  cover and the pouch one tan; only what is near-black in the source (screws, holes, slots) stays dark
            sI = np.array(meta.get("sightIron", [0, 0.13, -0.09])); railY = float(meta.get("railTopY", 0.0985)); zmn = float(meta.get("zMin", zmin))
            black = (Z > 0.425) | (on("body") & (Y < -0.035) & (Z > 0.20)) | ((np.abs(X - sI[0]) < 0.03) & (np.abs(Y - sI[1]) < 0.035) & (np.abs(Z - sI[2]) < 0.03))
            black |= on("body") & (Y > railY + 0.012) & (Z > 0.17) & (Z < 0.33)
            pad = (on("body") | on("cover")) & (Z < zmn + 0.035)
            dark_src = lum < 0.085
            # (the source's black blotches are big; its screws, holes and slots small: only what an opening of 7 texels takes
            #  away - under ~2 mm on the gun - stays dark, the blotches go to tan)
            from scipy.ndimage import binary_opening
            dark_src = dark_src & ~binary_opening(dark_src, structure=np.ones((7, 7), bool))
            tanzone = (on("body") | on("cover") | on("mag")) & ~black & ~pad & ~dark_src
            paint = spread((tanzone & valid).astype(np.float32), valid) * (1.0 - brass)
            rubber = spread((pad & valid).astype(np.float32), valid); poly = zero; alu = zero
    else:
        furn, blank = akw.zone_masks(key, w, NATO_ZONES if nato else None)
        if furn is None: furn = zero; blank = zero
        if kind.get("wood"):
            warm = smoothstep(0.03, 0.10, r - b) * smoothstep(0.20, 0.34, r)
            furn = np.clip(np.maximum(furn * (1.0 - smoothstep(0.5, 0.9, orig_metal) * (1.0 - warm)), warm * (1.0 - smoothstep(0.5, 0.9, orig_metal))), 0.0, 1.0)
            wood = furn * smoothstep(0.03, 0.10, r - b)
        if kind.get("paint"): paint = smoothstep(0.02, 0.07, g - b) * smoothstep(0.10, 0.20, g) * (1.0 - furn)
        poly = np.clip(furn - wood, 0, 1)
        if kind.get("alloy"): alu = np.clip(1.0 - furn, 0, 1)                 # the tactical stock: an alloy body, a polymer cheek rest
        if kind.get("rail"): alu = spread((on("body") & (Y > float(meta["coverTopY"]) - 0.0035) & (np.abs(X) < 0.012)).astype(np.float32), valid) * (1.0 - furn)
        pad_from = zmin + 0.014
        if kind.get("pad"): rubber = spread((Z < pad_from).astype(np.float32) * valid, valid)
        elif "stock_factory" in names and not kind.get("wood"): rubber = spread((on("stock_factory") & (Z < pad_from)).astype(np.float32), valid)
        if nato:
            hgz = meta.get("handguardZ", [0.2, 0.42]); rear_z = float(meta.get("stockMount", [0, 0, -0.08])[2]) - 0.012
            body = on("body"); recv = body & (Z > rear_z) & (Z < hgz[1] + 0.006)
            grip_zone = body & (Z < hgz[0] - 0.004) & (Y < 0.022)                       # the pistol grip and the trigger guard under the receiver
            if kind.get("tan"):                                                          # tan coating (Cerakote / FDE): kept in its colour, no metal
                paint = (smoothstep(0.30, 0.44, r) * smoothstep(0.26, 0.40, g) * smoothstep(0.16, 0.28, b) * smoothstep(0.05, 0.12, r - b)).astype(np.float32)
            if kind.get("ar"):
                alu = spread(recv.astype(np.float32), valid) * (1.0 - spread(grip_zone.astype(np.float32), valid))
                poly = np.clip(furn * (1.0 - alu), 0, 1)
            if kind.get("polybody"):
                poly = np.clip(np.maximum(furn, spread((body & (Z < hgz[1] + 0.006)).astype(np.float32), valid)), 0, 1)
                rail = spread((body & (Y > float(meta.get("coverTopY", 0.11)) - 0.004) & (np.abs(X) < 0.012) & (Z > rear_z)).astype(np.float32), valid)
                alu = rail; poly = np.clip(poly - rail, 0, 1)                            # (the optic rail on top: alloy)
            paint = paint * valid; alu = np.clip(alu - paint, 0, 1); poly = np.clip(poly - paint, 0, 1)
            rubber = spread((on("stock_factory") & (Z < zmin + 0.014)).astype(np.float32), valid)
        poly = np.clip(poly - rubber, 0, 1); alu = np.clip(alu - rubber, 0, 1)
    brass, wood, paint, rubber, alu, poly = [soft(np.clip(m, 0, 1), 1.2) for m in (brass, wood, paint, rubber, alu, poly)]
    steel = np.clip(1.0 - brass - wood - paint - rubber - alu - poly, 0.0, 1.0)
    metalish = np.clip(steel + alu, 0, 1)

    # the maker's name: the colour and the relief under it levelled
    if blank.max() > 0.01:
        sm = np.asarray(Image.fromarray((base * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(14 * TS)), dtype=np.float32) / 255.0
        base = base * (1 - blank[:, :, None]) + sm * blank[:, :, None]
        norm = norm * (1 - blank[:, :, None]) + np.array([0.5, 0.5, 1.0], dtype=np.float32) * blank[:, :, None]
        r, g, b = base[:, :, 0], base[:, :, 1], base[:, :, 2]; lum = 0.299 * r + 0.587 * g + 0.114 * b

    if w > 2048:
        # (the cavity and edge masks at the 2K texel they were tuned on, read up: a 4K sheet's own +-2 texel slope is half
        #  the size on the gun and turned every grain into wear) - and the 4K relief's own hollows kept as the micro cavity
        n2 = np.asarray(Image.fromarray(np.clip(norm * 255.0 + 0.5, 0, 255).astype(np.uint8)).resize((2048, 2048), Image.Resampling.LANCZOS), np.float32) / 255.0
        cavity, edge = (np.asarray(Image.fromarray(a.astype(np.float32), mode="F").resize((w, h), Image.Resampling.BILINEAR), np.float32) for a in normal_cavity_and_edge(n2))
        cav_hi = normal_cavity_and_edge(norm)[0]
    else:
        cavity, edge = normal_cavity_and_edge(norm); cav_hi = cavity
    micro = np.clip(cav_hi - gaussian_filter(cav_hi, 2.0 * TS), 0.0, 1.0)            # the micro cavities: hollows under ~1 mm
    # (15 Dec 2026) the MG5's generated mesh folds its flat plates 10-50 degrees (smoothed by Tools/mesh_denoise.py, not all
    # of it): at 38 degrees every fold left was drawn as a worn edge or a dark groove - its real edges meet at 60-90
    geo_edge, geo_cav = creases(parts, w, deg=55.0 if key == "hk_mg5" else 38.0)
    edge = np.maximum(edge, np.clip(geo_edge * 1.35, 0, 1)); cavity = np.maximum(cavity, np.clip(geo_cav * 1.25, 0, 1))
    fbm_macro = tileable_fbm(h, w, seed=131 + idx * 37); fbm_micro = tileable_fbm(h, w, seed=419 + idx * 53); fbm_slow = tileable_fbm(h, w, seed=877 + idx * 29)

    # ---------------- the places on the gun
    soot = zero; patina = zero
    if muzzle is not None and (mg or not key.startswith("stock_")):
        rad = np.sqrt(X * X + (Y - boreY) ** 2)
        soot = smoothstep(muzzle[2] - 0.085, muzzle[2] - 0.020, Z) * (1.0 - smoothstep(0.030, 0.045, rad))
        if eject is not None:
            de = np.sqrt((X - eject[0]) ** 2 + (Y - eject[1]) ** 2 + (Z - eject[2]) ** 2)
            soot = np.maximum(soot, (1.0 - smoothstep(0.018, 0.046, de)) * 0.75)
        soot = soft(spread(soot * valid, valid) * (0.55 + 0.45 * fbm_macro), 3.0) * metalish
        if mg:
            gl = meta.get("gripL", [0, 0, 0.3])
            patina = smoothstep(gl[2] + 0.07, gl[2] + 0.16, Z) * (1.0 - smoothstep(muzzle[2] - 0.12, muzzle[2] - 0.06, Z)) * (1.0 - smoothstep(0.016, 0.022, rad))
            patina = soft(spread(patina * valid, valid), 3.0) * steel * (0.5 + 0.5 * fbm_slow)

    # ---------------- albedo
    grain = (fbm_micro - 0.5) * 0.026
    st_l = np.clip(0.070 + np.power(np.clip(lum, 0.0, 1.0), 0.72) * 0.50, 0.06, 0.50)
    sel = (steel > 0.6) & valid
    k = 0.160 / max(float(np.median(st_l[sel])) if sel.any() else 0.16, 0.05)      # the steel's middle at 0.16 (0.11-0.21 about it)
    st_l = np.clip(0.160 + (st_l * k - 0.160) * 0.75, 0.105, 0.212)
    cast = np.array((0.96, 0.99, 1.03), dtype=np.float32)                           # a cold slate, not a brown
    if key in ("pkm", "pkp") or key.startswith("ak"):
        cast = np.array((0.97, 1.00, 0.99), dtype=np.float32)                       # (owner: Russian parkerised steel - a grey phosphate, a breath of green)
    steel_rgb = np.empty_like(base); alu_rgb = np.empty_like(base); poly_rgb = np.empty_like(base)
    po_l = np.clip(0.050 + np.power(np.clip(lum, 0.0, 1.0), 0.80) * 0.34, 0.05, 0.30)
    for c in range(3):
        d = base[:, :, c] - lum
        steel_rgb[:, :, c] = np.clip((st_l + grain) * cast[c] + d * 0.15, 0.06, 0.235)
        alu_rgb[:, :, c] = np.clip(st_l * 0.92 + grain * 0.6 + d * 0.20, 0.06, 0.24)
        poly_rgb[:, :, c] = np.clip(po_l + grain * 0.4 + d * 0.60, 0.04, 0.36)
    wood_rgb = np.clip(base * np.array((0.86, 0.80, 0.74), dtype=np.float32), 0, 1)          # chestnut, not orange
    bsel = (brass > 0.9) & valid; bk = min(1.0, 0.40 / max(float(np.median(lum[bsel])) if bsel.sum() > 200 else 0.40, 0.05))
    brass_rgb = np.clip((base * 0.86 + lum[:, :, None] * 0.10) * bk * np.array((0.98, 0.95, 0.90), dtype=np.float32), 0, 0.62)   # field brass: dulled, never a white glint
    if mg:
        # (15 Dec 2026) the machine guns' rounds in true cartridge brass, not the source's hue (copper-pink, grey or near-black):
        # the shade from the source's own light and shadow, between a dark warm brass #8B732A and a lit one #B5A642, and the
        # bullets in a dull gilding-metal (tombac) red-brown
        if bsel.sum() > 200: l0, l1 = float(np.percentile(lum[bsel], 10)), float(np.percentile(lum[bsel], 90))
        else: l0, l1 = 0.2, 0.6
        tb = np.clip((lum - l0) / max(l1 - l0, 0.05), 0.0, 1.0)[:, :, None]
        # (15 Dec 2026, owner: "not yellow brass nor gold - the dark, oily, brown copper of real rounds") #4A3418 -> #7A5A30
        dark = np.array((0.290, 0.204, 0.094), dtype=np.float32); lit = np.array((0.478, 0.353, 0.188), dtype=np.float32)
        case_rgb = dark + (lit - dark) * tb
        tomb = np.array((0.44, 0.25, 0.15), dtype=np.float32) * (0.85 + 0.25 * tb)
        # (the bullet: redder than this belt's own rounds, not than brass in general - the PKP's cases are pink all over)
        rg = r - g; m_rg = float(np.median(rg[bsel])) if bsel.sum() > 200 else 0.08
        tip = smoothstep(max(0.16, m_rg + 0.06), max(0.26, m_rg + 0.14), rg) * brass
        brass_rgb = case_rgb * (1.0 - tip[:, :, None]) + tomb * tip[:, :, None]
    paint_rgb = base * np.array((0.96, 0.95, 0.93), dtype=np.float32)
    paint_rgb = paint_rgb * np.minimum(1.0, 0.60 / np.maximum(lum, 0.05))[:, :, None]                # (sand cloth and paint in the sun: never a white)
    if nato and kind.get("tan"):
        # (13 Dec 2026: the NATO rifles' FDE read salmon in the low sun - the source's tan is a warm pink-sand. A dull khaki:
        #  25 % of the way to its own grey, 15 % darker, and the pins and screws inked near-black on it lifted to a dark grey)
        pl = (0.299 * paint_rgb[:, :, 0] + 0.587 * paint_rgb[:, :, 1] + 0.114 * paint_rgb[:, :, 2])[:, :, None]
        paint_rgb = (paint_rgb * 0.75 + pl * 0.25) * np.array((0.86, 0.85, 0.82), dtype=np.float32)
        paint_rgb = np.maximum(paint_rgb, 0.075)
    if kind.get("ral8000"):
        # (15 Dec 2026, owner's reference photographs) one even tan, 128/105/67 (the second set, four views: 126-131 / 103-108 /
        # 65-70), the pouch's cloth a step darker (107/88/58):
        # the source's own light and shade kept at a quarter of its swing, so the patchwork does not come back as blotches
        psel = (paint > 0.9) & valid; pm = float(np.median(lum[psel])) if psel.sum() > 400 else 0.4
        k = np.clip(1.0 + 0.14 * (lum / max(pm, 0.05) - 1.0), 0.89, 1.09)[:, :, None]      # (15 Dec 2026: 0.10 / 0.92-1.06 read flat; 0.18 brought the blotches back)      # (the source's island-by-island tones read as mottling: 0.25 / 0.80-1.15 before)
        tan_t = weapon_markings._desert(np.array((128, 105, 67), dtype=np.float32) / 255.0); pouch_t = np.array((107, 88, 58), dtype=np.float32) / 255.0
        pouch = spread(on("mag").astype(np.float32), valid)[:, :, None]
        paint_rgb = (tan_t * (1.0 - pouch) + pouch_t * pouch) * k
    rubber_rgb = np.clip(0.055 + lum * 0.10, 0.05, 0.11)[:, :, None] * np.ones(3, dtype=np.float32)
    out = (steel_rgb * steel[:, :, None] + alu_rgb * alu[:, :, None] + poly_rgb * poly[:, :, None] + wood_rgb * wood[:, :, None]
           + brass_rgb * brass[:, :, None] + paint_rgb * paint[:, :, None] + rubber_rgb * rubber[:, :, None])
    # heat patina on a machine gun's barrel: bronze toward the gas block, steel blue toward the muzzle
    if patina.max() > 0.01:
        tone = np.array((1.16, 1.02, 0.84), dtype=np.float32) * fbm_macro[:, :, None] + np.array((0.86, 0.96, 1.18), dtype=np.float32) * (1.0 - fbm_macro[:, :, None])
        out = out * (1.0 + (tone - 1.0) * (patina * 0.55)[:, :, None])
    # edge wear: only the sharp convex edges of the metal
    # (not every edge: wear comes where hands, slings and the ground rub - about half of them, in runs, never an outline)
    # (15 Dec 2026, owner's brief: "edge wear where the curvature is over 0.72") was 0.50-0.90
    edge_k = smoothstep(0.72, 0.95, edge) * metalish * (0.55 + 0.45 * fbm_micro) * smoothstep(0.40, 0.60, tileable_fbm(h, w, seed=613 + idx * 17))
    out = out + (np.array((0.092, 0.094, 0.098), dtype=np.float32) * edge_k[:, :, None])
    wood_rub = smoothstep(0.55, 0.95, edge) * wood * 0.10                                    # varnish rubbed pale at the corners
    out = out * (1.0 + wood_rub[:, :, None])
    # soot: matte carbon
    out = out * (1.0 - soot[:, :, None] * 0.62) + np.array((0.030, 0.030, 0.032), dtype=np.float32) * (soot[:, :, None] * 0.62)
    # dust: in the hollows only (deep relief), 12-22 %
    deep = smoothstep(0.55, 0.85, cavity)                  # (owner's brief: dust only where the occlusion is under 0.45; was 0.50)
    dust_k = np.clip(deep * (0.12 + 0.10 * fbm_macro) * (1.0 - soot) * (1.0 - rubber * 0.5), 0.0, 0.22)
    out = out * (1.0 - np.clip(cavity * 0.12, 0, 0.12)[:, :, None])
    out = out * (1.0 - dust_k[:, :, None]) + np.array((0.722, 0.659, 0.557), dtype=np.float32) * dust_k[:, :, None]      # #B8A88E
    out = np.clip(out, 0.0, 1.0)

    # ---------------- metal and smoothness (what the light sees)
    hand = (fbm_slow - 0.5) * 0.10                                                           # +-0.05: oil and hands
    m_out = (steel * np.clip(0.465 + (fbm_macro - 0.5) * 0.06 + (np.clip(orig_metal, 0, 1) - 0.5) * 0.03, 0.44, 0.58)
             + alu * (np.clip(0.44 + (fbm_macro - 0.5) * 0.08, 0.38, 0.50) if nato else np.clip(0.42 + (fbm_macro - 0.5) * 0.08, 0.36, 0.48)) + brass * np.clip(0.685 + (fbm_micro - 0.5) * 0.06, 0.65, 0.72)
             + poly * 0.02 + paint * 0.03)
    s_out = (steel * np.clip(0.255 + hand * 0.6 - (fbm_micro - 0.5) * 0.03, 0.24, 0.36) + alu * np.clip(0.27 + hand * 0.8, 0.22, 0.32)
             + brass * np.clip(0.43 + hand * 0.6, 0.40, 0.46) + poly * np.clip(0.19 + hand * 0.8, 0.14, 0.24) + paint * np.clip(0.19 + hand * 0.8, 0.14, 0.24)
             + wood * np.clip(0.28 + hand, 0.22, 0.34) + rubber * np.clip(0.115 + hand * 0.5, 0.08, 0.15))
    # (13 Dec 2026, defect 244: the brief's worn edge, metal 0.65 / smooth 0.42, is the brightest thing URP can show at a grazing
    #  angle - a run of white sparks along every rail tooth. The edge keeps its paler colour; its finish is held to the top of the
    #  steel band, 0.58 / 0.36. And the steel itself sits at the low end of the table, 0.44-0.50 / 0.24-0.30: a broad cover seen
    #  along its length on the sights (the AK-74's, the AK-103's) took the sky like a mirror at 0.49 / 0.285)
    m_out = m_out * (1.0 - edge_k) + 0.58 * edge_k * metalish + m_out * edge_k * (1.0 - metalish)
    s_out = s_out * (1.0 - edge_k) + 0.22 * edge_k * metalish + s_out * edge_k * (1.0 - metalish)      # (defect 247: 0.36 sparkled; under the flat steel now)
    m_out = m_out * (1.0 - soot) + 0.05 * soot; s_out = s_out * (1.0 - soot) + 0.08 * soot
    dk = dust_k / 0.22 * 0.85
    m_out = m_out * (1.0 - dk); s_out = s_out * (1.0 - dk) + 0.06 * dk
    m_out = np.clip(m_out, 0.0, 0.72); s_out = np.clip(s_out, 0.05, 0.46)
    # (15 Dec 2026, owner's reference photographs) each part in the reference's colour by its place, and the engravings
    # (15 Dec 2026) the coat's wear for the palette pass: the sharp convex edges, in runs (never an outline), on any part
    paint_wear = smoothstep(0.72, 0.95, edge) * (0.5 + 0.5 * fbm_micro) * smoothstep(0.42, 0.62, tileable_fbm(h, w, seed=877 + idx * 13))
    mk_rep = weapon_markings.apply(key, meta, out, m_out, s_out, valid, X, Y, Z, on, parts, wear=paint_wear * valid, cav=cavity, paint=paint)
    for r_ in mk_rep: print(f"    [{key}] {r_}")
    # (15 Dec 2026, owner: "bring out the engravings ... micro-cavity darkening") the engraved band back over the even coats:
    # a letter, a pin's ring, a panel line, a knurl 0.6-1.4x the coat's light (+-25 % at most), and the micro hollows up to
    # 14 % darker - not on the brass, the rubber or the smoke polymer (a moulding: no engraving on it)
    eng_k = valid * (1.0 - brass) * (1.0 - rubber)
    if weapon_markings.STAMPED:
        # (not round the printed marks: the source's own blurred lettering - "HK416 A8" under the printed "HK416 A5" - came
        #  back under them as a double text. 12 mm-ish (24 2K texels) round each mark the coat stays even, as before)
        from scipy.ndimage import maximum_filter
        sm_ = np.zeros(h * w, np.float32); sm_[np.concatenate(weapon_markings.STAMPED)] = 1.0
        zone = gaussian_filter(maximum_filter(sm_.reshape(h, w), size=int(48 * TS) | 1), 4.0 * TS)
        eng_k = eng_k * (1.0 - np.clip(zone * 1.5, 0.0, 1.0))
    out = np.clip(out * (1.0 + np.clip(engrave * 0.85, -0.25, 0.25) * eng_k)[:, :, None], 0.0, 1.0)
    out = out * (1.0 - np.clip(micro * 0.9, 0.0, 0.14) * eng_k)[:, :, None]
    ao_out = np.clip(np.minimum(np.maximum(orig_ao, 0.45), 1.0 - cavity * 0.42), 0.50, 1.0)

    # ---------------- the normal map: 70 % of the slow wobble off the metal, half off the polymer, the fine relief kept
    nx, ny = norm[:, :, 0] * 2.0 - 1.0, norm[:, :, 1] * 2.0 - 1.0
    def low(a):
        im = Image.fromarray(np.clip((a * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L")
        return np.asarray(im.resize((max(16, w // 12), max(16, h // 12)), Image.Resampling.BILINEAR).resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0 * 2.0 - 1.0
    nx_lo, ny_lo = low(nx), low(ny)
    rng = np.random.default_rng(709 + idx * 41)
    fine = rng.normal(0.0, 1.0, (h // 2, w // 2)).astype(np.float32)
    fine = np.asarray(Image.fromarray(np.clip((fine * 0.16 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L").resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0 - 0.5
    gx = (np.roll(fine, -1, axis=1) - np.roll(fine, 1, axis=1)) * 0.20; gy = (np.roll(fine, -1, axis=0) - np.roll(fine, 1, axis=0)) * 0.20      # (a peened grain that breaks a grazing reflection up; was 0.12)
    flat_k = metalish * 0.78 + (paint + poly + rubber) * (0.90 if key == "hk_mg5" else 0.65) + (wood + brass) * 0.50      # (the MG5's sheet: its lumps are the generator's, not the gun's)
    # (15 Dec 2026, owner: "textured polymer") the polymer's moulded stipple: the same grain at 60 %
    grain_k = metalish + 0.6 * poly
    nxc = np.clip(nx_lo * (1.0 - flat_k) + (nx - nx_lo) * 0.88 + gx * grain_k, -0.92, 0.92)
    nyc = np.clip(ny_lo * (1.0 - flat_k) + (ny - ny_lo) * 0.88 + gy * grain_k, -0.92, 0.92)
    nzc = np.sqrt(np.clip(1.0 - nxc * nxc - nyc * nyc, 0.08, 1.0))
    safe_save(Image.fromarray(np.clip(np.stack([nxc * 0.5 + 0.5, nyc * 0.5 + 0.5, nzc * 0.5 + 0.5], axis=2) * 255.0 + 0.5, 0, 255).astype(np.uint8), mode="RGB"), paths["normal"])
    safe_save(Image.fromarray(np.clip(out * 255.0 + 0.5, 0, 255).astype(np.uint8), mode="RGB"), paths["base"])
    # ---------------- specular anti-aliasing (13 Dec 2026, defect 247): a texel whose normals turn sharply within a few
    # texels (a chamfer, a rail tooth, a screw head) is a spread of directions once mipped - one of them always meets the
    # sun or the sky and the edge sparkles in a macro view. Toksvig: the shorter the mean normal of the neighbourhood, the
    # rougher the texel; and on the mesh's own sharp convex edges (geo_edge) the worn steel is held under the flat steel
    # beside it (it was over it, 0.36 against 0.24-0.30, and that was the sparkle). The colour of the wear is kept.
    nbx, nby, nbz = (gaussian_filter(a, 1.6 * TS) for a in (nxc, nyc, nzc))
    nlen = np.sqrt(nbx * nbx + nby * nby + nbz * nbz)
    toks = np.clip(1.0 - (1.0 - nlen) * 10.0, 0.45, 1.0)
    geo_k = np.clip(spread(geo_edge, valid, 2.0) * 1.4, 0.0, 1.0) * metalish
    s_pre = s_out.copy()
    s_out = np.clip(s_out * toks * (1.0 - 0.42 * geo_k), 0.05, 0.46)
    sharp_sel = valid & (metalish > 0.5) & (geo_k > 0.5)
    if sharp_sel.any(): print(f"    specular AA: smoothness on the sharp metal edges {float(np.median(s_pre[sharp_sel])):.2f} -> {float(np.median(s_out[sharp_sel])):.2f}, Toksvig cut on {100.0 * float((toks[valid] < 0.95).mean()):.1f}% of the sheet")
    rgba = np.zeros((h, w, 4), dtype=np.float32); rgba[:, :, 0] = m_out; rgba[:, :, 1] = ao_out; rgba[:, :, 3] = s_out
    safe_save(Image.fromarray(np.clip(rgba * 255.0 + 0.5, 0, 255).astype(np.uint8), mode="RGBA"), paths["ms"])
    if not trial:
        for kk in paths: open(stamps[kk], "w").write(repr(os.path.getmtime(paths[kk])))
    # (15 Dec 2026, owner: "the optic in the same paint as the gun's top rail") the colour of the rail's top as baked - the
    # flats of its teeth over the clamps' place, the median of the sheet there - into Weapons/rail_paint.json, which the game
    # reads to paint each gun's optics, risers and mount (GunOptics.PaintOpticsLikeRail)
    # (15 Dec 2026, owner: "every optic repainted in the metal of the gun's rail; the desert guns' in the black of their
    # sights, that looks like black plastic") with the rail's metal and smoothness too ("ms"); a gun with no top rail of
    # its own (the AKs' and the PKM's side mounts) the receiver's side wall by the ejection port, where the mount clamps
    # (a tan gun's optics take its sights' black in the game: GunOptics.PaintOpticsLikeRail)
    rsel = np.zeros_like(valid)
    if "railTopY" in meta and "railZ" in meta:
        ry, rz = float(meta["railTopY"]), float(meta["railZ"])
        rsel = valid & (on("body") | on("cover")) & (Y > ry - 0.0025) & (Y < ry + 0.0008) & (np.abs(X) < 0.009) & (np.abs(Z - rz) < 0.05)
    where = "top rail"
    if rsel.sum() <= 200 and "eject" in meta:
        ex, ey, ez = (float(v) for v in meta["eject"]); hwid = float(meta.get("halfWidth", abs(ex) * 0.8))
        rsel = valid & on("body") & (np.abs(X) > hwid * 0.80) & (np.abs(Y - ey) < 0.012) & (np.abs(Z - ez) < 0.035)
        where = "receiver wall"
    if rsel.sum() > 200:
        rail_rgb = [round(float(v), 4) for v in np.median(out[rsel], axis=0)]
        item = {"key": key, "rgb": rail_rgb, "ms": [round(float(np.median(m_out[rsel])), 3), round(float(np.median(s_out[rsel])), 3)]}
        print(f"    {where} colour rgb {' '.join(str(int(v * 255)) for v in rail_rgb)} metal {item['ms'][0]} smooth {item['ms'][1]} ({int(rsel.sum())} texels)")
        if not trial:
            rp = os.path.join(os.path.dirname(folder), "rail_paint.json")
            rj = json.load(open(rp)) if os.path.exists(rp) else {"items": []}
            rj["items"] = [it for it in rj["items"] if it["key"] != key] + [item]
            rj["items"].sort(key=lambda it: it["key"]); json.dump(rj, open(rp, "w"), indent=1)

    def rng2(a, m): return "%.2f-%.2f" % (float(np.percentile(a[m], 2)), float(np.percentile(a[m], 98))) if m.any() else "-"
    olum = out.mean(axis=2); rep = []
    if paint.max() > 0:
        psel = (paint > 0.97) & valid & (edge_k < 0.05) & (soot < 0.05) & (dust_k < 0.01)
        if psel.sum() > 400: rep.append("paint colour median rgb " + " ".join(f"{int(v * 255)}" for v in np.median(out[psel], axis=0)))
    bs2 = (brass > 0.97) & valid
    if bs2.sum() > 400: rep.append(f"brass on the belt and box {100.0 * bs2.sum() / max(valid.sum(), 1):.1f}% of the sheet, median rgb " + " ".join(f"{int(v * 255)}" for v in np.median(out[bs2], axis=0)))
    for nm, mk in (("steel", steel), ("aluminium", alu), ("polymer", poly), ("paint", paint), ("wood", wood), ("brass", brass), ("rubber", rubber)):
        sel = (mk > 0.97) & valid & (edge_k < 0.05) & (soot < 0.05) & (dust_k < 0.01)
        if sel.sum() < 400: continue
        rep.append(f"{nm} {100.0 * (mk * valid).sum() / max(valid.sum(), 1):.0f}% metal {rng2(m_out, sel)} smooth {rng2(s_out, sel)} luma {rng2(olum, sel)}")
    mv = valid & (metalish > 0.97); mv = mv if mv.sum() > 400 else valid
    wob0 = float(np.sqrt((nx_lo[mv] ** 2 + ny_lo[mv] ** 2).mean())); nx2 = low(nxc); ny2 = low(nyc); wob1 = float(np.sqrt((nx2[mv] ** 2 + ny2[mv] ** 2).mean()))
    print(f"[{key:20s}] {w}x{h}, {int(valid.mean() * 100)}% of the sheet used, parts {'/'.join(names)}\n    " + "\n    ".join(rep)
          + f"\n    edge wear {100.0 * (edge_k * valid > 0.3).sum() / max(valid.sum(), 1):.1f}% soot {100.0 * (soot * valid > 0.3).sum() / max(valid.sum(), 1):.1f}% patina {100.0 * (patina * valid > 0.2).sum() / max(valid.sum(), 1):.1f}% dust {100.0 * (dust_k * valid > 0.05).sum() / max(valid.sum(), 1):.1f}%"
          + f"; smoothness max {float(s_out[valid].max()):.2f}, metal max {float(m_out[valid].max()):.2f}; slow wobble of the normals on the metal {wob0:.3f} -> {wob1:.3f} ({100.0 * (1 - wob1 / max(wob0, 1e-6)):.0f}% off)")

def main(want):
    keys = MG_KEYS + AK_KEYS + NATO_KEYS
    for i, k in enumerate(keys):
        if not want or k in want: bake(k, i)
    print("weapons baked.")

if __name__ == "__main__":
    main(sys.argv[1:])
