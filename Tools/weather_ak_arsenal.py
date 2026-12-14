"""
Matte combat finish for the AK arsenal (4 rifles + 4 stocks), after Tools/blender/build_ak_arsenal.py:

    python Tools/weather_ak_arsenal.py            all          python Tools/weather_ak_arsenal.py ak74 stock_tactical

What the sources give and what is done about it:
  - their metal maps are empty (0 everywhere on the AK-103s, 0.05 on the AK-12, a flat 0.5 on a stock): steel and
    furniture cannot be told apart from them. The build writes, per texture, which UV triangles are furniture (the
    magazine, the stock, the pistol grip, the handguard) - D:/Alkarama/ak_source/zones/<key>.npz - and that is the mask.
  - their smoothness is 0.57-0.78 (polished): parkerised steel and moulded polymer are matte.
  - a generated normal map carries a slow wobble (the clay look): 72 % of it is taken off the steel, the fine relief kept.
  - one stock carries its maker's name moulded in: the build marks those triangles and they are blanked here.

Written (2048 x 2048, over the build's own files; the untouched originals are kept once in
D:/Alkarama/ak_source/tex_backup, so a run can be repeated):
  <key>_base.png    albedo: crushed black lifted to a charcoal that still reads as steel, edge wear, a little dust
  <key>_normal.png  the cleaned normal map (the material uses it at 0.65)
  <key>_ms.png      R metallic  steel 0.22-0.34 (never over 0.38), polymer and wood 0.03-0.05
                    G occlusion
                    A smoothness 0.18-0.23 on steel, up to 0.31 on rubbed edges (the material multiplies by 0.68)
"""
import os, sys, shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from weather_5_gpmgs import smoothstep, tileable_fbm, normal_cavity_and_edge      # the machine guns' own helpers

AK_DIR = r"D:\Alkarama\alkrama-game\Assets\Benghazi\Resources\Weapons\AK"
BAK_DIR = r"D:\Alkarama\ak_source\tex_backup"
ZONE_DIR = r"D:\Alkarama\ak_source\zones"
TEX = 2048
os.makedirs(BAK_DIR, exist_ok=True)
KEYS = ["ak74", "ak12", "ak103b", "ak103g", "stock_ak12_evo", "stock_tactical", "stock_wire_fold", "stock_triangle_fold"]

# wood: the furniture is laminated wood and bakelite (kept in its colours); paint: the steel wears an olive paint
PROFILES = {
    "ak74":   dict(floor=0.170, tint=(0.95, 0.98, 1.02), metal=0.30, smooth=0.21, dust=0.08, wear=0.15, wood=True, paint=False),
    "ak12":   dict(floor=0.150, tint=(0.97, 0.98, 1.00), metal=0.27, smooth=0.20, dust=0.07, wear=0.11, wood=False, paint=False),
    "ak103b": dict(floor=0.160, tint=(0.96, 0.98, 1.01), metal=0.29, smooth=0.21, dust=0.08, wear=0.14, wood=False, paint=False),
    "ak103g": dict(floor=0.160, tint=(0.96, 0.98, 1.01), metal=0.29, smooth=0.21, dust=0.08, wear=0.13, wood=False, paint=True),
    "stock_ak12_evo":      dict(floor=0.150, tint=(0.97, 0.98, 1.00), metal=0.27, smooth=0.20, dust=0.07, wear=0.10, wood=False, paint=False),
    "stock_tactical":      dict(floor=0.165, tint=(0.97, 0.98, 1.00), metal=0.30, smooth=0.22, dust=0.07, wear=0.13, wood=False, paint=False),
    "stock_wire_fold":     dict(floor=0.170, tint=(0.95, 0.98, 1.02), metal=0.31, smooth=0.22, dust=0.08, wear=0.16, wood=False, paint=False),
    "stock_triangle_fold": dict(floor=0.170, tint=(0.95, 0.98, 1.02), metal=0.31, smooth=0.22, dust=0.08, wear=0.16, wood=False, paint=False),
}

def zone_masks(key, size, zone_dir=None):
    """(furniture 0..1, blank 0..1) from the build's UV triangles; None when the build left none."""
    path = os.path.join(zone_dir or ZONE_DIR, key + ".npz")
    if not os.path.exists(path): return None, None
    z = np.load(path); uv, zone = z["uv"], z["zone"]
    steel = Image.new("L", (size, size), 0); furn = Image.new("L", (size, size), 0); blank = Image.new("L", (size, size), 0)
    ds, df, db = ImageDraw.Draw(steel), ImageDraw.Draw(furn), ImageDraw.Draw(blank)
    for t, k in zip(uv, zone):
        pts = [(float(p[0]) * size, (1.0 - float(p[1])) * size) for p in t]
        (df if k == 1 else db if k == 2 else ds).polygon(pts, fill=255, outline=255)
    # texels both kinds lie on (shared islands) go to the steel; the furniture then grown 2 texels over the island's edge
    f = np.asarray(furn.filter(ImageFilter.MaxFilter(5)), dtype=np.float32) / 255.0
    s = np.asarray(steel, dtype=np.float32) / 255.0
    f = np.clip(f - s * (np.asarray(furn, dtype=np.float32) < 128), 0.0, 1.0)
    f = np.asarray(Image.fromarray((f * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2)), dtype=np.float32) / 255.0
    b = np.asarray(blank.filter(ImageFilter.MaxFilter(9)).filter(ImageFilter.GaussianBlur(2.0)), dtype=np.float32) / 255.0
    return f, b

def process(key, idx):
    prof = PROFILES[key]
    paths = {k: os.path.join(AK_DIR, f"{key}_{k}.png") for k in ("base", "normal", "ms")}
    baks = {k: os.path.join(BAK_DIR, f"{key}_{k}_orig.png") for k in paths}
    if not os.path.exists(paths["base"]): print(f"[{key}] no textures - skipped"); return
    stamps = {k: os.path.join(BAK_DIR, f"{key}_{k}.stamp") for k in paths}
    for k in paths:
        # the file in the game is either this script's own last output (its time is in the stamp: the original kept is
        # used again) or a fresh one from the build (taken as the new original)
        mine = os.path.exists(stamps[k]) and open(stamps[k]).read().strip() == repr(os.path.getmtime(paths[k]))
        if not os.path.exists(baks[k]) or not mine: shutil.copy2(paths[k], baks[k])
    Image.MAX_IMAGE_PIXELS = None
    base_im = Image.open(baks["base"]).convert("RGB")
    if max(base_im.size) > TEX: base_im = base_im.resize((TEX, TEX), Image.Resampling.LANCZOS)      # (a source comes at up to 8192)
    w, h = base_im.size
    base = np.asarray(base_im, dtype=np.float32) / 255.0
    norm = np.asarray(Image.open(baks["normal"]).convert("RGB").resize((w, h), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    ms = np.asarray(Image.open(baks["ms"]).convert("RGBA").resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0
    orig_metal, orig_ao, orig_smooth = ms[:, :, 0], ms[:, :, 1], ms[:, :, 3]
    r, g, b = base[:, :, 0], base[:, :, 1], base[:, :, 2]
    lum = 0.299 * r + 0.587 * g + 0.114 * b

    furniture, blank = zone_masks(key, w)
    if furniture is None:
        furniture = np.zeros_like(lum); blank = np.zeros_like(lum); print(f"[{key}] no zones from the build: all of it taken as steel")
    if prof["wood"]:
        # the one source with a true metal map (0 or 1): what it calls metal is steel wherever the zones say furniture too
        # (a retainer on the handguard, the butt plate), and warm wood and bakelite are furniture wherever they are
        warm = smoothstep(0.03, 0.10, r - b) * smoothstep(0.20, 0.34, r)
        furniture = np.clip(np.maximum(furniture * (1.0 - smoothstep(0.5, 0.9, orig_metal) * (1.0 - warm)), warm * (1.0 - smoothstep(0.5, 0.9, orig_metal))), 0.0, 1.0)
    # olive paint on the steel (the green AK-103): its own colour kept, its metal low (a coat of paint is not a metal)
    paint = smoothstep(0.02, 0.07, g - b) * smoothstep(0.10, 0.20, g) * (1.0 - furniture) if prof["paint"] else np.zeros_like(lum)
    is_steel = np.clip(1.0 - furniture - paint, 0.0, 1.0)
    is_wood = furniture * (smoothstep(0.03, 0.10, r - b) if prof["wood"] else 0.0)
    is_poly = furniture - is_wood

    # the maker's name: the colour and the relief under it levelled
    if blank.max() > 0.01:
        soft = np.asarray(Image.fromarray((base * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(14)), dtype=np.float32) / 255.0
        base = base * (1 - blank[:, :, None]) + soft * blank[:, :, None]
        flat = np.array([0.5, 0.5, 1.0], dtype=np.float32)
        norm = norm * (1 - blank[:, :, None]) + flat * blank[:, :, None]
        r, g, b = base[:, :, 0], base[:, :, 1], base[:, :, 2]; lum = 0.299 * r + 0.587 * g + 0.114 * b

    cavity, edge = normal_cavity_and_edge(norm)
    fbm_macro = tileable_fbm(h, w, seed=131 + idx * 37); fbm_micro = tileable_fbm(h, w, seed=419 + idx * 53)

    # ---- albedo: the steel lifted off pitch black (its own detail kept), the polymer a deep matte charcoal
    floor = prof["floor"]; tint = np.array(prof["tint"], dtype=np.float32); grain = (fbm_micro - 0.5) * 0.030
    steel_l = np.clip(floor * 0.42 + np.power(np.clip(lum, 0.0, 1.0), 0.72) * (0.58 - floor * 0.20), 0.09, 0.54)
    poly_l = np.clip(0.055 + np.power(np.clip(lum, 0.0, 1.0), 0.80) * 0.46, 0.06, 0.42)
    steel_rgb = np.empty_like(base); poly_rgb = np.empty_like(base)
    for c in range(3):
        d = base[:, :, c] - lum
        steel_rgb[:, :, c] = np.clip((steel_l + grain) * tint[c] + d * 0.45, 0.07, 0.62)
        poly_rgb[:, :, c] = np.clip(poly_l + grain * 0.5 + d * 0.60, 0.05, 0.50)
    out = base * (is_wood + paint)[:, :, None] + steel_rgb * is_steel[:, :, None] + poly_rgb * is_poly[:, :, None]
    # rubbed edges: bright steel under the finish on the steel, a paler scuff on the paint; nothing on the furniture
    edge_mask = edge * (is_steel + paint * 0.8) * (0.55 + 0.45 * fbm_micro)
    wear_k = np.clip(edge_mask * prof["wear"], 0.0, 0.24)
    out = out * (1.0 - wear_k[:, :, None]) + np.array([0.46, 0.48, 0.51], dtype=np.float32) * wear_k[:, :, None]
    # the dust of the town in the hollows
    out = out * (1.0 - np.clip(cavity * 0.15, 0.0, 0.15)[:, :, None])
    dust_pattern = (cavity * 0.78 + 0.22) * (0.45 + 0.55 * fbm_macro) * (0.70 + 0.30 * fbm_micro)
    dust_k = np.clip(dust_pattern * (is_steel * 1.0 + paint * 0.9 + is_poly * 0.75 + is_wood * 0.30) * prof["dust"], 0.0, 0.26)
    out = out * (1.0 - dust_k[:, :, None]) + np.array([0.72, 0.66, 0.56], dtype=np.float32) * dust_k[:, :, None]
    blur = np.asarray(Image.fromarray(np.clip(out * 255.0, 0, 255).astype(np.uint8)).resize((max(16, w // 3), max(16, h // 3)), Image.Resampling.BILINEAR).resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0
    out = np.clip(out + (out - blur) * 0.20, 0.0, 1.0)

    # ---- metal and smoothness
    m_steel = np.clip(prof["metal"] * (0.86 + 0.14 * np.clip(orig_metal, 0, 1)) + edge_mask * 0.08 + (fbm_macro - 0.5) * 0.04, 0.22, 0.34)
    m_out = is_steel * m_steel + paint * 0.10 + is_poly * 0.04 + is_wood * 0.035
    m_out = np.clip(m_out * (1.0 - dust_k * 1.2), 0.03, 0.38)
    m_out = np.where(is_steel > 0.6, np.clip(m_out, 0.22, 0.34), m_out)                 # steel, dusty or not: 0.22-0.34
    m_out = np.where(furniture > 0.6, np.clip(m_out, 0.03, 0.05), m_out)                # polymer and wood: 0.03-0.05
    s_steel = np.clip(prof["smooth"] + edge_mask * 0.09 - (fbm_micro - 0.5) * 0.03, 0.18, 0.31)
    s_steel = np.where(edge_mask > 0.25, s_steel, np.clip(s_steel, 0.18, 0.23))
    s_out = is_steel * s_steel + paint * 0.20 + is_poly * 0.19 + is_wood * 0.22
    s_out = np.clip(s_out * (1.0 - dust_k * 1.6) + 0.08 * dust_k, 0.07, 0.31)
    s_out = np.where((is_steel > 0.6) & (edge_mask <= 0.25), np.clip(s_out, 0.18, 0.23), s_out)
    ao_out = np.clip(np.minimum(np.maximum(orig_ao, 0.5), 1.0 - cavity * 0.28), 0.66, 1.0)

    # ---- the normal map: the slow wobble off the steel (72 %) and half of it off the furniture; the fine relief kept
    nx, ny = norm[:, :, 0] * 2.0 - 1.0, norm[:, :, 1] * 2.0 - 1.0
    def low(a):
        im = Image.fromarray(np.clip((a * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L")
        return np.asarray(im.resize((max(16, w // 12), max(16, h // 12)), Image.Resampling.BILINEAR).resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0 * 2.0 - 1.0
    nx_lo, ny_lo = low(nx), low(ny)
    rng = np.random.default_rng(709 + idx * 41)
    fine = rng.normal(0.0, 1.0, (h // 2, w // 2)).astype(np.float32)
    fine = np.asarray(Image.fromarray(np.clip((fine * 0.16 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L").resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0 - 0.5
    gx = (np.roll(fine, -1, axis=1) - np.roll(fine, 1, axis=1)) * 0.14; gy = (np.roll(fine, -1, axis=0) - np.roll(fine, 1, axis=0)) * 0.16
    flat_k = is_steel * 0.72 + paint * 0.72 + is_poly * 0.50 + is_wood * 0.30
    nxc = np.clip(nx_lo * (1.0 - flat_k) + (nx - nx_lo) * 0.85 + gx * (is_steel + paint), -0.92, 0.92)
    nyc = np.clip(ny_lo * (1.0 - flat_k) + (ny - ny_lo) * 0.85 + gy * (is_steel + paint), -0.92, 0.92)
    nzc = np.sqrt(np.clip(1.0 - nxc * nxc - nyc * nyc, 0.08, 1.0))
    Image.fromarray(np.clip(np.stack([nxc * 0.5 + 0.5, nyc * 0.5 + 0.5, nzc * 0.5 + 0.5], axis=2) * 255.0 + 0.5, 0, 255).astype(np.uint8), mode="RGB").save(paths["normal"], compress_level=3)
    Image.fromarray(np.clip(out * 255.0 + 0.5, 0, 255).astype(np.uint8), mode="RGB").save(paths["base"], compress_level=3)
    rgba = np.zeros((h, w, 4), dtype=np.float32); rgba[:, :, 0] = m_out; rgba[:, :, 1] = ao_out; rgba[:, :, 3] = s_out
    Image.fromarray(np.clip(rgba * 255.0 + 0.5, 0, 255).astype(np.uint8), mode="RGBA").save(paths["ms"], compress_level=3)
    for k in paths: open(stamps[k], "w").write(repr(os.path.getmtime(paths[k])))
    st = is_steel > 0.6; fu = furniture > 0.6
    def rng3(a, m): return "%.2f-%.2f" % (float(np.percentile(a[m], 2)), float(np.percentile(a[m], 98))) if m.any() else "-"
    print(f"[{key:20s}] {w}x{h}; steel {is_steel.mean() * 100:.0f} %, furniture {furniture.mean() * 100:.0f} %, paint {paint.mean() * 100:.0f} %, blanked {blank.mean() * 100:.2f} %; "
          f"metal: steel {rng3(m_out, st)} (max {m_out.max():.2f}), furniture {rng3(m_out, fu)}; smoothness: steel {rng3(s_out, st)}, furniture {rng3(s_out, fu)} (max {s_out.max():.2f}); "
          f"albedo luminance steel {rng3(out.mean(axis=2), st)}")

if __name__ == "__main__":
    want = sys.argv[1:] or KEYS
    for i, k in enumerate(KEYS):
        if k in want: process(k, i)
    print("AK arsenal weathered.")
    # (13 Dec 2026) What the game ships is the per-part bake (Tools/bake_weapon_pbr.py: steel, aluminium, polymer, wood,
    # brass and rubber each with its own metal and smoothness, written as what the light sees, the material's scales 1).
    # This older pass on its own leaves sheets meant for a smoothness scale of 0.68 - too matte under the new materials -
    # so the bake is always run after it, from the same kept originals.
    import bake_weapon_pbr
    bake_weapon_pbr.main(list([k for k in KEYS if k in want]))
