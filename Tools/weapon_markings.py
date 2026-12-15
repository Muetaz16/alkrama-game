# (15 Dec 2026, owner, with his reference photographs of the HK417, SCAR-H, M4A1, M249 and MG5: "the details, engravings and
# writing on the bodies printed on the game's guns; the colours the same shade, 100 %")
#
# Called by bake_weapon_pbr.py on the finished sheet, before it is written:
#  1. PALETTE: each part painted by its place on the gun (the bake's own classes follow the generated source's patches - the
#     HK417's and SCAR-H's handguards came out as dark steel, the M4A1's rail grey): the part's texels take the reference's
#     colour, measured off the photographs as the median of the part's mid-tones (Tools: refclass.py in the session notes),
#     keeping a part of the sheet's own light and shade (wear, edges) round it; small near-black details (screws, holes,
#     slots) stay as they were. Coatings (Cerakote, polymer) lose the metal; anodised black keeps its own finish.
#  2. MARKS: the engravings, drawn in the texels of the gun's side faces by a flat projection along x: the model and the
#     calibre on the magazine well, the fire selector's markings round its pivot. The makers' logos and names (the HK and FN
#     marks, the Colt horse, "FN HERSTAL") are left off, as no brand is put on a vehicle or a weapon in this game.
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, label

FONT = r"C:\Windows\Fonts\arial.ttf"; FONT_B = r"C:\Windows\Fonts\arialbd.ttf"

def _c(*rgb): return np.array(rgb, dtype=np.float32) / 255.0

def _desert(c):
    """(15 Dec 2026, owner: "set the desert shade") a tan from the photographs taken a step deeper for the game's sun: the
    photograph's median is a lit surface, and in the game's light the same albedo read washed and yellow - 6 % darker, 10 %
    more of its own colour (a grey or a black is left as it is)"""
    l = float(c @ np.array([0.299, 0.587, 0.114], np.float32)); sat = float(c.max() - c.min())
    if sat < 0.06 or (c[0] - c[2]) / max(float(c[0]), 1e-3) > 0.55: return c       # (a grey, a black; a wood or a red-brown bakelite)
    return np.clip((l + (c - l) * 1.10) * 0.94, 0, 1).astype(np.float32)

STAMPED = []                    # the texels each printed mark covered (bake_weapon_pbr keeps the source's own lettering off there)
TS = 1.0                        # the sheet's texels per 2K texel (bake_weapon_pbr sets it: 2 on a 4K sheet)
BARE = _c(128, 126, 120)        # the aluminium / steel under a worn coat
_warm = None

# the references' colours (sRGB), per gun and part; the HK416 is the HK417's sister in the same RAL 8000 finish
HK = dict(body=_c(141, 118, 78), stock=_c(153, 129, 99), grip=_c(140, 115, 83), black=_c(60, 60, 57), ctl=_c(46, 46, 45), sight=_c(52, 52, 50),
          barrel=_c(54, 55, 56))
# (15 Dec 2026, owner's brief: "HK416 / HK417 / MG5 in RAL 8000 desert with dark matte barrel steel; the SCAR-H a two-tone FDE;
# the M4A1, G36K, HK437, FAMAS, M249 and M240B black anodised aluminium and textured polymer") the barrels ahead of the
# handguard a dark phosphated steel (metal 0.50 / smoothness 0.27) instead of the anodised black
# (15 Dec 2026, owner: "the NATO guns' safety buttons as the real ones"; "the desert guns' optics the black of their sights,
# that looks like black plastic") on every photograph of a tan HK416, HK417 and SCAR-H the selector levers, the bolt catch,
# the magazine release, the charging handle's latch and the trigger are black steel, and the sights black: "ctl" and "sight"
CTL_KEYS = ("hk416", "hk417", "scarh")
# (15 Dec 2026, owner: "the clear plastic magazines empty when they come out, and the rounds going down in them with every
# shot") the HK417's and the G36's smoked translucent magazines: their sheet had the rounds printed on it - one smoke-grey
# polymer now, and the rounds real (ViewModel.BuildRounds) behind a see-through wall
SMOKE = _c(70, 66, 60)
REF = {
    "hk417": dict(HK, mag=SMOKE), "hk416": HK, "g36k": dict(mag=SMOKE),
    "scarh": dict(upper=_c(156, 137, 109), lower=_c(140, 124, 96), barrel=HK["barrel"], stock=_c(163, 143, 116), mag=_c(136, 119, 90), grip=_c(58, 58, 57), siderail=_c(42, 42, 40), black=_c(61, 62, 57),
                  ctl=HK["ctl"], sight=HK["sight"]),
    # (15 Dec 2026, owner's brief: the M4A1 black anodised and polymer - was the photograph's tan stock, brown rail and tan magazine)
    "m4a1": dict(receiver=_c(52, 52, 52), rail=_c(50, 50, 50), stock=_c(47, 47, 46), mag=_c(52, 52, 50), grip=_c(47, 47, 46), black=_c(52, 52, 51), barrel=HK["barrel"]),
    "m249": dict(receiver=_c(63, 63, 62), stock=_c(55, 55, 54), pouch=_c(104, 86, 60)),
    # (15 Dec 2026, owner: "the AK-74 must look a real weapon, not a cartoon - each metal as it really is") the 1970s AK-74:
    # laminated birch stock and handguards under a red-brown varnish, the "plum" bakelite magazine and grip (no grain), a
    # phosphated (parkerised) stamped receiver, a blued barrel, front sight and muzzle brake - darker and a touch blue
    "ak74": dict(wood=_c(118, 58, 33), mag=_c(96, 46, 38), grip=_c(88, 42, 34), receiver=_c(58, 58, 60), blued=_c(43, 45, 51)),
}

def _regions(key, meta, X, Y, Z, on, valid):
    """(name, mask, finish) for each part of the gun by its place; finish: paint, poly, black (anodised: albedo only), cloth,
    wood, bakelite, steel (phosphate), blued"""
    R = []
    if key == "g36k":
        return [("mag", on("mag") & valid, "smoke")]
    if key == "ak74":
        body = on("body") & valid; h0, h1 = meta["handguardZ"]; rb = meta["receiverBottomY"]
        warm = _warm                                                        # (set by apply: the wood-and-bakelite of the sheet)
        hg = body & warm & (Z > h0 - 0.012) & (Z < h1 + 0.012)
        grip = body & warm & (Y < rb) & (Z < meta["magRear"][2])
        R += [("wood", (on("stock_factory") & valid) | hg, "wood"), ("grip", grip, "bakelite"), ("mag", on("mag") & valid, "bakelite"),
              ("blued", body & ~warm & (Z > h1 - 0.004), "blued"), ("receiver", body & ~warm & ~hg & ~grip & (Z <= h1 - 0.004), "steel")]
        return R
    if key in ("hk417", "hk416", "scarh", "m4a1"):
        sm = meta["stockMount"][2]; h0, h1 = meta["handguardZ"]; rb = meta["receiverBottomY"]; mz = meta["magPivot"][2]
        bore = meta["boreY"]; rail = meta["railTopY"]; bz = meta.get("buttZ", meta.get("zMin"))
        body = on("body") & valid
        barrel = body & (Z > h1 + 0.003)                                   # the barrel, its gas block and the muzzle device
        sights = body & (Y > rail + 0.004)                                 # what stands over the rail: the sights' own steel
        tube = body & (Z < sm - 0.005)                                     # the buffer tube and its castle nut
        grip = body & (Y < rb - 0.008) & (Z < mz - 0.045) & (Z > sm - 0.005)
        stock = on("stock_factory") & valid & (Z > bz + 0.013)              # (its butt pad, the last 13 mm, stays rubber)
        rest = body & ~barrel & ~sights & ~tube & ~grip
        if key in ("hk417", "hk416"):
            R += [("body", rest, "paint"), ("grip", grip, "poly"), ("stock", stock, "poly"), ("barrel", barrel, "steel"), ("black", tube, "black"), ("sight", sights, "matte")]
            if key == "hk417": R += [("mag", on("mag") & valid, "smoke")]
        elif key == "scarh":
            # the black rails low on the front of the handguard. (15 Dec 2026, row 333) Not "below a height" any more: that plane
            # (y 67 mm) ran through the rail blocks' middle and over the handguard's wall behind them, and the sheet's shards
            # crossing it left black drips on the tan. The blocks by their own measures off the mesh: z 298..432 mm, y 52.5..
            # 81.5 mm, outside x +-23.2 mm: their faces, the slots' floors and the screws in them (the handguard's wall is +-22.4
            # behind them); and under them the slope
            # and the bottom rail as before (z over 262 mm, y under 52.5)
            block = (Z > 0.298) & (Z < 0.432) & (Y > 0.0525) & (Y < 0.0815) & (np.abs(X) > 0.0232)
            siderail = rest & (block | ((Z > 0.262) & (Y <= 0.0525)))
            upper = rest & ~siderail & (Y > 0.040); lower = rest & ~siderail & (Y <= 0.040)
            R += [("upper", upper, "paint"), ("lower", lower, "poly"), ("siderail", siderail, "black"), ("grip", grip, "poly"),
                  ("stock", stock, "poly"), ("mag", on("mag") & valid, "paint"), ("barrel", barrel, "steel"), ("sight", sights, "matte")]
        else:
            rl = rest & (Z > h0) & (Y > bore - 0.035)                       # the free-float rail, its front sight base excepted
            rec = rest & ~rl
            R += [("receiver", rec, "black"), ("rail", rl, "black"), ("grip", grip, "poly"), ("stock", stock, "poly"),
                  ("mag", on("mag") & valid, "poly"), ("barrel", barrel, "steel"), ("black", tube, "black")]
    elif key == "m249":
        b = (on("body") | on("cover")) & valid
        R += [("receiver", b & (Z >= -0.17), "black"), ("stock", b & (Z < -0.17), "black")]
        pm = on("mag") & valid; py = meta["magPivot"][1]
        R += [("pouch", pm & (Y < py - 0.030), "cloth"), ("receiver", pm & (Y >= py - 0.030), "black")]
    return R

def wear_paint(out, m_out, s_out, sel, wear, cav, bare_k=0.90, metal=True, bare=None):
    """(15 Dec 2026, owner: "more polish and bake, and bring the gun's metal out") the coat worn through to the metal on the
    sharp convex edges (the bake's own crease and normal-map edges, broken into runs), and darkened a little in the hollows"""
    if wear is None: return
    c = cav[sel][:, None] if cav is not None else 0.0
    out[sel] = out[sel] * (1.0 - np.clip(c * 0.16, 0, 0.16))
    w = (wear[sel] * bare_k)[:, None]
    out[sel] = out[sel] * (1.0 - w) + (BARE if bare is None else bare) * w
    if metal:
        m_out[sel] = m_out[sel] * (1.0 - w[:, 0]) + 0.58 * w[:, 0]        # (the defect-244 ceiling: no sparks on the edges)
        s_out[sel] = s_out[sel] * (1.0 - w[:, 0]) + 0.30 * w[:, 0]

def _recolour(out, m_out, s_out, mask, target, finish, lum, rep, name, wear=None, cav=None, keep_dark=40):
    if mask.sum() < 300: return
    target = _desert(target)
    med = float(np.median(lum[mask])); medc = np.median(out[mask], axis=0)
    # the source's near-black details smaller than ~2 mm (screws, holes, slots) stay as they are
    # (counted by area: a screw's head is ~12 texels; the source's long thin strokes - the drips over the SCAR-H's side rail -
    # passed a 7x7 opening as "small" and stayed black)
    # keep_dark 0: none kept (a coat whose screws and holes are all in the mesh: the dark islands are the sheet's smears)
    dk = mask & (lum < 0.45 * med); lab, nlab = label(dk); area = np.bincount(lab.ravel()); dk = dk & (area[lab] <= keep_dark * TS * TS)
    if keep_dark < 40: rep.append(f"{name}: {int((mask & (lum < 0.45 * med)).sum())} texels of the sheet's black under the coat")
    sel = mask & ~dk
    if finish in ("steel", "blued"):
        # bare steel's own finishes: the sheet's tone kept at a third of its swing (the stamping, the welds, the pins), metal
        # and smoothness of a parkerised receiver (0.50 / 0.27) or a blued barrel (0.60 / 0.34), and its sharp edges rubbed
        # through to the white steel under the finish
        k = np.clip(1.0 + 0.30 * (lum[sel] / max(med, 1e-3) - 1.0), 0.80, 1.16)[:, None]      # (the source's pale scuffs: never white blotches)
        out[sel] = np.clip(target * k, 0, 1)
        mt, sm = (0.50, 0.27) if finish == "steel" else (0.58, 0.33)
        m_out[sel] = mt; s_med = float(np.median(s_out[sel]))
        s_out[sel] = np.clip(sm + (s_out[sel] - s_med) * 0.5, sm - 0.06, sm + 0.06)
        wear_paint(out, m_out, s_out, sel, wear, cav, 0.70, bare=_c(112, 112, 110))
    elif finish in ("wood", "bakelite"):
        # wood: the grain kept at 45 % of the sheet's swing under a satin varnish; bakelite: a moulded plum with none of the
        # source's wood grain (it was printed with it), a little glossier. Their corners rubbed paler, never to a metal
        swing, lo, hi = (0.45, 0.62, 1.40) if finish == "wood" else (0.14, 0.88, 1.12)
        k = np.clip(1.0 + swing * (lum[sel] / max(med, 1e-3) - 1.0), lo, hi)[:, None]
        out[sel] = np.clip(target * k, 0, 1)
        m_out[sel] = 0.0; sm = 0.34 if finish == "wood" else 0.40
        s_med = float(np.median(s_out[sel])); s_out[sel] = np.clip(sm + (s_out[sel] - s_med) * 0.3, sm - 0.05, sm + 0.05)
        wear_paint(out, m_out, s_out, sel, None if wear is None else wear * 0.6, cav, 0.5, metal=False, bare=np.clip(target * 1.45, 0, 1))
    elif finish in ("ctl", "matte"):
        # ctl: the controls' black phosphated steel - a little of the sheet's relief, metal 0.45 under a satin 0.30, its
        # edges rubbed to a dark steel; matte: the sights' black anodising, read as a black polymer (metal 0.06, 0.30)
        k = np.clip(1.0 + 0.25 * (lum[sel] / max(med, 1e-3) - 1.0), 0.85, 1.20)[:, None]
        out[sel] = np.clip(target * k, 0, 1)
        m_out[sel] = 0.45 if finish == "ctl" else 0.06; s_out[sel] = 0.30
        wear_paint(out, m_out, s_out, sel, wear, cav, 0.45 if finish == "ctl" else 0.25, metal=finish == "ctl", bare=_c(96, 96, 94))
    elif finish == "smoke":
        # a moulded smoke polymer: none of the printed rounds' light and shade, only a whisper of the sheet's relief
        k = np.clip(1.0 + 0.06 * (lum[sel] / max(med, 1e-3) - 1.0), 0.95, 1.05)[:, None]
        out[sel] = np.clip(target * k, 0, 1); m_out[sel] = 0.0; s_out[sel] = 0.52
    elif finish == "black":
        # anodised black: the reference's grey with more of the sheet's own wear round it than a coat keeps (a tan patch of
        # the source is not scaled up - it takes the black too); its metal and smoothness as the bake made them
        k = np.clip(1.0 + 0.55 * (lum[sel] / max(med, 1e-3) - 1.0), 0.55, 1.6)[:, None]
        out[sel] = np.clip(target * k, 0, 1)
        wear_paint(out, m_out, s_out, sel, wear, cav, 0.55)
    else:
        # the source's patches (a generated sheet's tones differ island by island) kept down: an even coat, its wear and
        # its edges from the bake's own crease and cavity terms in the sheet's light
        # (15 Dec 2026, owner: "the paint must show the guns' metal as it is, not a cartoon's") the source sheets' broad light
        # and dark patches - the SCAR's zigzags, the HK's diagonal smears - were a quarter of the coat's tone and read as
        # a cartoon's flat fills: 12 % of them now; the relief comes from the bake's own cavity (the panel lines, the pins'
        # holes, the edges of every cut - up to 18 % darker, the cavity's texel noise smoothed) and a sprayed ceramic's soft mottle
        # (+-0.6 % over ~1 cm: a finer, stronger one read as sand on the coat, +-1.5 % as water stains)
        swing = 0.12 if finish != "cloth" else 0.35
        k = np.clip(1.0 + swing * (lum[sel] / max(med, 1e-3) - 1.0), 0.88, 1.12)[:, None]
        rs = np.random.RandomState(4111); mot = gaussian_filter(rs.rand(*lum.shape).astype(np.float32), 7.0 * TS)
        mot = (mot - mot.mean()) / max(float(mot.std()), 1e-6)
        k = k * (1.0 + 0.006 * np.clip(mot[sel], -2.0, 2.0))[:, None]
        if cav is not None and finish != "cloth": k = k * (1.0 - np.clip(gaussian_filter(cav, 1.2 * TS)[sel] * 0.18, 0, 0.18))[:, None]
        out[sel] = np.clip(target * k, 0, 1)
        # (15 Dec 2026, owner: "polish the desert metallic paint - its beauty and its elegance") the coat a satin ceramic over
        # steel with a little metal in its light (0.10: the sun's glint along a flat, never a mirror - the defect-244 ceiling
        # is 0.58) and smoother (0.36): it was a chalky 0.30 / 0.04 that read as dry plastic
        m_out[sel] = 0.02 if finish != "paint" else 0.10
        s_med = float(np.median(s_out[sel]))
        base_s = {"paint": 0.36, "poly": 0.19, "cloth": 0.12}[finish]
        # (15 Dec 2026, owner's brief: polymer 0.14-0.24 - it was 0.24 +- 0.08)
        s_out[sel] = np.clip(base_s + (s_out[sel] - s_med) * 0.4, base_s - (0.05 if finish == "poly" else 0.08), base_s + (0.05 if finish == "poly" else 0.08))
        # a painted metal part wears to its metal; a polymer one only scuffs paler; cloth not at all
        if finish == "paint": wear_paint(out, m_out, s_out, sel, wear, cav)
        elif finish == "poly": wear_paint(out, m_out, s_out, sel, None if wear is None else wear * 0.35, cav, 0.6, metal=False)
    got = np.median(out[sel], axis=0) if sel.sum() else medc
    rep.append(f"{name} {' '.join(str(int(v * 255)) for v in medc)} -> {' '.join(str(int(v * 255)) for v in got)} (reference {' '.join(str(int(round(v * 255))) for v in target)})")

# ---------------------------------------------------------------- the engravings
def _text_img(lines, px_mm=24):
    """the lines (text, cap height mm) set one under another, left-aligned; returns (mask 0..1, width m, height m)"""
    fonts = [ImageFont.truetype(FONT_B if i == 0 else FONT, int(cap * px_mm / 0.72)) for i, (t, cap) in enumerate(lines)]
    w = max(int(f.getlength(t)) for (t, cap), f in zip(lines, fonts)) + 8
    hs = [int(cap * px_mm * 1.45) for t, cap in lines]; H = sum(hs) + 8
    im = Image.new("L", (w, H), 0); d = ImageDraw.Draw(im); y = 4
    for (t, cap), f, hh in zip(lines, fonts, hs): d.text((4, y), t, font=f, fill=255); y += hh
    return np.asarray(im, np.float32) / 255.0, w / px_mm / 1000.0, H / px_mm / 1000.0

def _icon(kind, mm=4.4, px_mm=24, colour="red"):
    """the HK selector's pictograms as on the owner's photographs (and the guns): a long box with the rounds lying in it,
    their points to the left (the muzzle's way on the left side; the right side's are mirrored by apply) - one round crossed
    out (safe, white), one round (single shots, red), a row of four (automatic, red); mm is the box's height; (mask, w, h)"""
    n = {"safe": 1, "semi": 1, "auto": 4}[kind]
    H = int(mm * px_mm); W = int(H * (1.8 if n == 1 else 2.7)); im = Image.new("L", (W, H), 0); d = ImageDraw.Draw(im)
    lw = max(2, int(H * 0.10)); d.rectangle((lw // 2, lw // 2, W - 1 - lw // 2, H - 1 - lw // 2), outline=255, width=lw)
    pad = lw * 2.2; L = (W - 2 * pad) / n; bh = H * 0.36; yc = H / 2
    for i in range(n):
        x0 = pad + i * L + L * 0.06; x1 = pad + (i + 1) * L - L * 0.06; xt = x0 + (x1 - x0) * 0.42      # point, case mouth, base
        d.polygon([(x0, yc), (x0 + (xt - x0) * 0.35, yc - bh * 0.42), (xt, yc - bh * 0.5), (xt, yc + bh * 0.5), (x0 + (xt - x0) * 0.35, yc + bh * 0.42)], fill=255)
        d.rectangle((xt + lw * 0.6, yc - bh * 0.5, x1, yc + bh * 0.5), fill=255)
    if kind == "safe":
        d.line((pad * 0.8, H - pad * 0.8, W - pad * 0.8, pad * 0.8), fill=255, width=lw); d.line((pad * 0.8, pad * 0.8, W - pad * 0.8, H - pad * 0.8), fill=255, width=lw)
    return np.asarray(im, np.float32) / 255.0, W / px_mm / 1000.0, H / px_mm / 1000.0

# the makers' marks, at the owner's request (15 Dec 2026, after the photographs 412-423): "hk" the letters H and K joined
# by a swept bar; "fn" the letters FN in a ring; "colt" a rearing horse in a ring. Drawn here, not taken from a picture
def _horse(d, m, k):
    """a horse rearing on its hind legs, facing left, in the box (m, m)-(m+k, m+k): body, neck, head, four legs, tail"""
    P = lambda x, y: (m + x * k, m + y * k)
    th = np.radians(35); e = [P(0.55 + 0.22 * np.cos(t) * np.cos(th) - 0.11 * np.sin(t) * np.sin(th), 0.55 + 0.22 * np.cos(t) * np.sin(th) + 0.11 * np.sin(t) * np.cos(th)) for t in np.linspace(0, 2 * np.pi, 40)]
    d.polygon(e, fill=255)
    d.polygon([P(0.36, 0.50), P(0.47, 0.40), P(0.36, 0.17), P(0.27, 0.22)], fill=255)                         # the neck
    d.polygon([P(0.27, 0.13), P(0.36, 0.19), P(0.24, 0.31), P(0.13, 0.31), P(0.12, 0.26)], fill=255)          # the head
    d.polygon([P(0.29, 0.08), P(0.33, 0.17), P(0.27, 0.16)], fill=255)                                         # the ear
    for pts, w in [([(0.40, 0.48), (0.27, 0.46), (0.23, 0.57)], 0.05), ([(0.44, 0.53), (0.33, 0.57), (0.31, 0.68)], 0.05),
                   ([(0.67, 0.66), (0.70, 0.80), (0.65, 0.94)], 0.06), ([(0.72, 0.62), (0.79, 0.79), (0.81, 0.94)], 0.06),
                   ([(0.74, 0.47), (0.86, 0.55), (0.89, 0.72)], 0.045)]:
        d.line([P(x, y) for x, y in pts], fill=255, width=max(2, int(w * k)), joint="curve")

def _logo(kind, mm, px_mm=24):
    """returns (mask, w, h): mm is the mark's height (the ring's width for fn / colt)"""
    if kind == "hk":
        f = ImageFont.truetype(r"C:\Windows\Fonts\ARIALNB.TTF", int(mm * px_mm * 1.05))
        w = int(f.getlength("HK")) + 12; H = int(mm * px_mm * 1.25); im = Image.new("L", (w, H), 0); d = ImageDraw.Draw(im)
        d.text((6, -int(mm * px_mm * 0.12)), "HK", font=f, fill=255)
        lw = max(2, int(mm * px_mm * 0.09)); d.line((6, H - lw, w - 4, H - int(lw * 2.6)), fill=255, width=lw)
        return np.asarray(im, np.float32) / 255.0, w / px_mm / 1000.0, H / px_mm / 1000.0
    s = int(mm * px_mm); im = Image.new("L", (s, s), 0); d = ImageDraw.Draw(im); lw = max(2, s // 16)
    d.ellipse((lw, lw, s - lw, s - lw), outline=255, width=lw)
    if kind == "fn":
        f = ImageFont.truetype(r"C:\Windows\Fonts\timesbi.ttf", int(s * 0.50))
        tw = f.getlength("FN"); d.text(((s - tw) / 2, s * 0.20), "FN", font=f, fill=255)
    else:
        m = s * 0.15; _horse(d, m, s - 2 * m)
    return np.asarray(im, np.float32) / 255.0, s / px_mm / 1000.0, s / px_mm / 1000.0

# per gun: (side -1 left / +1 right, z middle, y middle, what, how): what is ("text", [(line, cap mm)]) or ("icon", kind, mm);
# how: "light" (an engraving cut through the coat, paler), "white" (filled white), "red" (filled red)
def _sel(side, zc, yc, r, marks, cap=2.6):
    """a fire selector's marks round its pivot (zc, yc): each (mark, angle deg, how), the angle from the muzzle's way (0)
    up (90) and back (180); a mark is a word, or "@safe" / "@semi" / "@auto" for the HK pictograms"""
    out = []
    for nm, ang, how in marks:
        a = np.radians(ang); z = zc + r * np.cos(a); y = yc + r * np.sin(a)
        out.append((side, z, y, ("icon", nm[1:], 5.2) if nm.startswith("@") else ("text", [(nm, cap)]), how))
    return out

# where each mark is, as on the owner's photographs (left side: the muzzle to the left; right side: to the right)
# (15 Dec 2026, after the owner's photographs of the HK416 / 417 / 437 and the real lowers: the lever at SAFE points to the
#  muzzle, at single shots up, at automatic back - the white crossed-out round ahead of the pivot, the red one over it,
#  the red row behind it; 4.4 mm boxes, not the 5.5 mm squares of rounds standing on end)
HK_SEL = [("@safe", 0, "white"), ("@semi", 80, "red"), ("@auto", 180, "red")]
MARKS = {
    # HK417 (412/413): the model and calibre on the magazine well's left, light engraved through the coat; the selector's
    # white "safe" pictogram ahead and below the lever, the red ones behind it, both sides (an ambidextrous lever)
    "hk417": [(-1, 0.166, -0.004, ("text", [("HK417 A2", 4.2), ("7.62 mm x 51", 2.9)]), "light"), (-1, 0.172, 0.0085, ("logo", "hk", 7.0), "light")]
             + _sel(-1, 0.021, 0.024, 0.014, HK_SEL) + _sel(1, 0.016, 0.024, 0.014, HK_SEL),
    "hk416": [(-1, 0.162, 0.000, ("text", [("HK416 A5", 4.2), ("5.56 mm x 45", 2.9)]), "light"), (-1, 0.168, 0.0125, ("logo", "hk", 7.0), "light")]
             + _sel(-1, 0.021, 0.025, 0.014, HK_SEL) + _sel(1, 0.017, 0.025, 0.014, HK_SEL),
    # HK437 (the owner's G39 photographs): the same HK pictograms round its ambidextrous lever, their print in its sheet faint
    "hk437": _sel(-1, 0.017, 0.019, 0.015, HK_SEL) + _sel(1, 0.015, 0.019, 0.015, HK_SEL),
    # SCAR-H (414/415): "MK 17 MOD 0 / 7.62x51" white on the upper receiver over the selector and ahead of it behind the
    # charging handle's cover; "S" ahead and below the lever, "1" over it
    "scarh": [(-1, 0.032, 0.103, ("text", [("MK 17 MOD 0", 3.6), ("7.62x51", 2.6)]), "white"),
              (-1, 0.180, 0.071, ("text", [("MK 17 MOD 0", 3.6), ("7.62x51", 2.6), ("FN HERSTAL", 2.6)]), "white"),
              (-1, 0.026, 0.071, ("logo", "fn", 14.0), "white")]
             + _sel(-1, 0.029, 0.034, 0.016, [("S", -30, "dark"), ("1", 35, "dark")], 3.6),
    # M4A1 (416/417): "M4A1 CARBINE / CAL 5.56MM" white on the magazine well's left; "SAFE" over and behind the lever,
    # "SEMI" ahead and below it
    "m4a1": [(-1, 0.138, 0.013, ("text", [("M4A1 CARBINE", 3.4), ("CAL 5.56MM", 2.8)]), "white"), (-1, 0.138, 0.029, ("logo", "colt", 12.0), "white")]
            + _sel(-1, 0.024, 0.028, 0.015, [("SAFE", 0, "white"), ("SEMI", 90, "white"), ("AUTO", 180, "white")], 2.4),
    # MG5 (419-421): the red and white pictograms round the selector over the grip, both sides
    "hk_mg5": _sel(-1, -0.050, -0.020, 0.016, [("@safe", 40, "white"), ("@semi", 140, "red"), ("@auto", 220, "red")])
              + _sel(1, -0.050, -0.020, 0.016, [("@safe", 40, "white"), ("@semi", 140, "red"), ("@auto", 220, "red")])
              + [(1, -0.072, 0.015, ("logo", "hk", 8.0), "light")],
}

def _control_islands(meta, P, T, verbose=False):
    """(15 Dec 2026, owner: "the NATO guns' safety buttons and the guidance round them as the real ones") the small parts a
    painted rifle carries in black steel - the selector levers, the bolt catch, the magazine release, the charging handle's
    latch, the forward assist, the trigger: the sheet's own islands (the source cut each part apart) that are small, lie in
    the receiver's stretch, and stand out of its wall by 1.5 mm or more (the trigger: one between the walls under them)"""
    from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components
    n = len(P); r = np.concatenate([T[:, 0], T[:, 1], T[:, 2]]); c = np.concatenate([T[:, 1], T[:, 2], T[:, 0]])
    k, lab = connected_components(coo_matrix((np.ones(len(r)), (r, c)), shape=(n, n)), directed=False); tl = lab[T[:, 0]]
    hw = float(meta["halfWidth"]); rb = float(meta["receiverBottomY"]); h0 = float(meta["handguardZ"][0])
    z0 = float(meta["stockMount"][2]) - 0.02; top = float(meta.get("coverTopY", meta["boreY"] + 0.045)) + 0.012
    mr, mf = meta["magRear"][2], meta["magFront"][2]
    lo = np.full((k, 3), 9.0); hi = np.full((k, 3), -9.0)
    tv = P[T]; np.minimum.at(lo, tl, tv.min(1)); np.maximum.at(hi, tl, tv.max(1))
    ext = (hi - lo).max(1); cz = (lo[:, 2] + hi[:, 2]) / 2; cy = (lo[:, 1] + hi[:, 1]) / 2
    zone = (ext < 0.05) & (cz > z0) & (cz < h0) & (cy > rb - 0.07) & (cy < top)
    # (15 Dec 2026, owner: "take away the black spots") the decimated sheets left shards that pass every test above: the
    # HK417 had 130 "controls", most of them pieces of the magazine well's front (z 160-215 mm, one of them 48 mm long - the
    # black triangle by the magazine) and of the receiver's top. The controls of these rifles all sit behind the magazine
    # well's front (the selector, the bolt catch, the magazine release, the forward assist), or are the charging handle's
    # latch at the back of the top; and none is longer than 35 mm
    zone &= (ext < 0.035) & (cz < 0.135) & ((cy < 0.095) | (cz < -0.005))
    out_ = zone & ((lo[:, 0] > hw - 0.0006) & (hi[:, 0] > hw + 0.0015) | (hi[:, 0] < -hw + 0.0006) & (lo[:, 0] < -hw - 0.0015))
    trig = zone & (np.abs(lo[:, 0]) < 0.0075) & (np.abs(hi[:, 0]) < 0.0075) & (hi[:, 1] - lo[:, 1] > 0.012) & (cz > mr - 0.07) & (cz < mr - 0.02) \
        & (lo[:, 1] > rb - 0.012) & (hi[:, 1] < rb + 0.045)
    pick = np.flatnonzero(out_ | trig)
    if verbose:
        for i in pick: print(f"  island {i}: {'trigger' if trig[i] else 'control'} x {lo[i,0]:.4f} {hi[i,0]:.4f} y {lo[i,1]:.4f} {hi[i,1]:.4f} z {lo[i,2]:.4f} {hi[i,2]:.4f}")
    return np.flatnonzero(np.isin(tl, pick))

def _side_faces(X, Y, Z, valid):
    """|n.x| of each texel's surface, from its position's change across the sheet (the side faces: over 0.75)"""
    def g(a): gy, gx = np.gradient(a); return gx, gy
    xu, xv = g(X); yu, yv = g(Y); zu, zv = g(Z)
    nx = yu * zv - zu * yv; ny = zu * xv - xu * zv; nz = xu * yv - yu * xv
    n = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-12
    v4 = valid & np.roll(valid, 1, 0) & np.roll(valid, -1, 0) & np.roll(valid, 1, 1) & np.roll(valid, -1, 1)
    return np.where(v4, np.abs(nx) / n, 0.0)

def _tri_texels(P, U, T, tris, size):
    """the texels of the given triangles with each one's own place on the gun (interpolated, not the triangle's middle):
    (flat texel index, x, y, z, triangle)"""
    fi, xs, ys, zs, ts = [], [], [], [], []
    for t in tris:
        uv = U[T[t]].astype(np.float64) * [size, -size] + [0.0, size]; p3 = P[T[t]].astype(np.float64)
        x0, x1 = int(np.floor(uv[:, 0].min())), int(np.ceil(uv[:, 0].max())); y0, y1 = int(np.floor(uv[:, 1].min())), int(np.ceil(uv[:, 1].max()))
        x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, size - 1), min(y1, size - 1)
        if x1 < x0 or y1 < y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = uv; den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-9: continue
        w0 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den; w1 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den; w2 = 1 - w0 - w1
        e = -0.02; ins = (w0 >= e) & (w1 >= e) & (w2 >= e)
        if not ins.any(): continue
        q = np.stack([w0[ins], w1[ins], w2[ins]], 1) @ p3
        fi.append((gy[ins].astype(int)) * size + gx[ins].astype(int)); xs.append(q[:, 0]); ys.append(q[:, 1]); zs.append(q[:, 2]); ts.append(np.full(ins.sum(), t))
    if not fi: return [np.zeros(0)] * 5
    return [np.concatenate(a) for a in (fi, xs, ys, zs, ts)]

def _stamp(out, parts, names, side, zc, yc, mask, wm, hm, how, rep, label):
    """the mark drawn on the outer skin of that side, through the texels' own places; a texel the sheet shares with
    another face (a mirrored island: the other side's) is left alone, so nothing is printed back to front"""
    mask = gaussian_filter(mask, 0.8); h, w = out.shape[:2]; done = 0; shared = 0; got_any = False
    for nm in ("body", "cover"):
        if nm not in names: continue
        _, P, U, T = parts[names.index(nm)]
        a, b, c = P[T[:, 0]], P[T[:, 1]], P[T[:, 2]]; fn = np.cross(b - a, c - a); fn /= np.maximum(np.linalg.norm(fn, axis=1), 1e-12)[:, None]
        cen = (a + b + c) / 3.0; lo = np.minimum(np.minimum(a, b), c); hi = np.maximum(np.maximum(a, b), c)
        near = (hi[:, 2] > zc - wm / 2) & (lo[:, 2] < zc + wm / 2) & (hi[:, 1] > yc - hm / 2) & (lo[:, 1] < yc + hm / 2) & (side * cen[:, 0] > 0.003)
        cand = np.flatnonzero(near & (side * fn[:, 0] > 0.6))
        if not len(cand): continue
        fi, X, Y, Z, tt = _tri_texels(P, U, T, cand, w)
        u = ((zc + wm / 2 - Z) / wm) if side < 0 else ((Z - (zc - wm / 2)) / wm); v = (yc + hm / 2 - Y) / hm
        k = (u >= 0) & (u < 1) & (v >= 0) & (v < 1)
        fi, X, Y, Z, u, v = fi[k], X[k], Y[k], Z[k], u[k], v[k]
        if not len(fi): continue
        got_any = True
        # the outer skin: in each 1 mm cell of the mark, the texels within 2.5 mm of the outermost
        nc = int(hm / 0.001) + 1; cell = np.clip((u * wm / 0.001).astype(int), 0, 10 ** 4) * nc + np.clip((v * hm / 0.001).astype(int), 0, nc - 1)
        sx = side * X; top = np.full(cell.max() + 1, -1.0); np.maximum.at(top, cell, sx); keep = sx >= top[cell] - 0.0025
        # every other triangle of the gun drawn: a texel under one of them too is a shared one
        others = Image.new("L", (w, h), 0); d = ImageDraw.Draw(others)
        oth_ok = np.ones(len(T), bool); oth_ok[cand] = False
        for pn, (_, P2, U2, T2) in enumerate(parts):
            uv2 = U2[T2].astype(np.float64); uv2[:, :, 0] *= w; uv2[:, :, 1] = (1.0 - uv2[:, :, 1]) * h
            # only those whose box in the sheet meets the mark's texels
            fy, fx = fi // w, fi % w; bx0, bx1, by0, by1 = fx.min(), fx.max(), fy.min(), fy.max()
            m2 = (uv2[:, :, 0].max(1) >= bx0) & (uv2[:, :, 0].min(1) <= bx1) & (uv2[:, :, 1].max(1) >= by0) & (uv2[:, :, 1].min(1) <= by1)
            if parts[pn][0] == nm: m2 &= oth_ok
            for tri in uv2[m2]: d.polygon([tuple(p) for p in tri], fill=255)
        own = np.asarray(others).reshape(-1)[fi] > 0
        shared += int((keep & own).sum()); keep &= ~own
        fi, u, v = fi[keep], u[keep], v[keep]
        Hh, Ww = mask.shape; al_m = mask[np.clip((v * Hh).astype(int), 0, Hh - 1), np.clip((u * Ww).astype(int), 0, Ww - 1)]
        on = al_m > 0.02; fi, al_m = fi[on], al_m[on]
        flat = out.reshape(-1, 3); o = flat[fi]; STAMPED.append(fi.copy())
        if how == "light": col = np.clip(o + (1.0 - o) * 0.34, 0, 1); al = 0.95
        elif how == "white": col = np.broadcast_to(_c(205, 205, 198), o.shape); al = 0.85
        elif how == "dark": col = o * 0.42; al = 0.95
        else: col = np.broadcast_to(_c(190, 30, 26), o.shape); al = 0.9
        flat[fi] = o * (1 - al_m[:, None] * al) + col * al_m[:, None] * al
        done += int((al_m > 0.5).sum())
    if not got_any: rep.append(f"mark {label}: no outer face there - NOT PRINTED"); return
    rep.append(f"mark {label}: {done} texels" + (f" ({shared} texels the sheet shares with another face left alone)" if shared else "") + (" - NOT PRINTED" if done == 0 else ""))

def apply(key, meta, out, m_out, s_out, valid, X, Y, Z, on, parts=None, wear=None, cav=None, paint=None):
    """the palette and the marks on the finished sheet (in place); returns the report lines"""
    rep = []; STAMPED.clear()
    if key in REF:
        lum = out @ np.array([0.299, 0.587, 0.114], np.float32); ref = REF[key]
        global _warm
        _warm = ((out[:, :, 0] - out[:, :, 2]) > 0.05) & (out[:, :, 0] > 0.10)
        for name, mask, finish in _regions(key, meta, X, Y, Z, on, valid):
            if name in ref: _recolour(out, m_out, s_out, mask, ref[name], finish, lum, rep, name, wear, cav)
    elif key == "hk_mg5" and paint is not None and wear is not None:
        # the MG5's one tan coat (the bake's ral8000) worn the same way
        # (15 Dec 2026, owner: "polish the MG5's desert metallic paint, take away the black spots") it kept the generated
        # sheet's own patches - brown-black smears and streaks a third of the coat's tone - under the wear: now the same
        # even coat as the HK rifles' (it is the same RAL 8000), the sheet's swing at 12 %, the relief from the bake's cavity
        lum0 = out @ np.array([0.299, 0.587, 0.114], np.float32)
        # the coat by its place, not by the sheet's colour (the smears are dark: the colour test left them out): all of the
        # body and the top cover but the barrel and its front sight ahead of the handguard (z over 405 mm) and the bipod folded
        # under the handguard (y under 12 mm there), which are black steel
        black = (Z > 0.405) | ((Y < 0.012) & (Z > 0.19))
        sel = (((on("body") | on("cover")) & ~black) | on("mag") | (paint > 0.9)) & valid       # (the ammo box too: black strokes on its side)
        # (its bake's edges and hollows come from a decimated mesh's shards: at full strength every shard's edge read as worn
        # bare and every crease as dirt - a camouflage of streaks: 45 % of the wear, half the hollows)
        _recolour(out, m_out, s_out, sel, HK["body"], "paint", lum0, rep, "tan coat", wear * 0.35, None if cav is None else cav * 0.3, keep_dark=0)
        # (15 Dec 2026, owner's list: "the MG5's buttons and trigger still in the paint's colour") the decimated sheet has no
        # parts of its own to find (6270 shards), so by their place, measured off its mesh: the selector's hub (r 8.5 mm round
        # z -50, y -16 mm) and its lever back to z -80 mm on each side, where they stand out of the receiver's walls (right
        # +16.0 mm, left -18.3 mm; the right hub sits 4 mm into the wall, its face at +12: all its disc), and the trigger blade between the walls
        lum = out @ np.array([0.299, 0.587, 0.114], np.float32); body = on("body") & valid
        disc = ((Z + 0.050) ** 2 + (Y + 0.016) ** 2) < 0.0085 ** 2
        lever = (Z > -0.080) & (Z < -0.050) & (Y > -0.0225) & (Y < -0.0115)
        sel_ = body & ((disc & ((X > 0.0110) | (X < -0.0188))) | (lever & ((X > 0.0165) | (X < -0.0188))))
        trig = body & (Z > -0.030) & (Z < -0.010) & (Y > -0.0700) & (Y < -0.0380) & (np.abs(X) < 0.0095)
        _recolour(out, m_out, s_out, sel_ | trig, HK["ctl"], "ctl", lum, rep, "controls (selector, trigger)", wear, cav)
    if key in CTL_KEYS and parts is not None:
        names = [p[0] for p in parts]
        if "body" in names:
            _, P, U, T = parts[names.index("body")]; h, w = out.shape[:2]
            fi = _tri_texels(P, U, T, _control_islands(meta, P, T), w)[0].astype(int)
            cm = np.zeros(h * w, bool); cm[fi] = True; cm = cm.reshape(h, w) & valid
            lum = out @ np.array([0.299, 0.587, 0.114], np.float32)
            _recolour(out, m_out, s_out, cm, REF[key]["ctl"], "ctl", lum, rep, "controls", wear, cav)
    if key in MARKS:
        names = [p[0] for p in parts]
        for i, (sd, zc, yc, what, how) in enumerate(MARKS[key]):
            if what[0] == "text": m, wm, hm = _text_img(what[1]); label = f"'{what[1][0][0]}'"
            elif what[0] == "logo": m, wm, hm = _logo(what[1], what[2]); label = f"logo {what[1]}"
            else:
                m, wm, hm = _icon(what[1], what[2]); label = f"icon {what[1]}"
                if sd > 0: m = m[:, ::-1].copy()                 # (the right side: its rounds' points to the muzzle too)
            _stamp(out, parts, names, sd, zc, yc, m, wm, hm, how, rep, f"{label} {'L' if sd < 0 else 'R'}")
    return rep
