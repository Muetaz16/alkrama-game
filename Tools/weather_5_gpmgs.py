"""
Combat Weathering & Matte Parkerized Steel PBR Baker for all 5 Real GPMGs:
  - pkm, m249, hk_mg5, m240b, pkp

Fixes two critical visual flaws caught in Armory inspection:
  1. High glTF metallic (0.65-1.00) + dark albedo caused URP diffuse = albedo*(1-metallic) -> 0,
     making steel receivers/barrels reflect black and appear hollow/transparent in WeaponPreview.
  2. Overly glossy smoothness (0.62-0.86) looked like polished chrome instead of matte military
     parkerized/phosphated combat steel weathered by Benghazi urban-desert dust.

Saves untouched originals once to D:/Alkarama/mg_source/tex_backup/ so every run is repeatable
and non-destructive, then outputs calibrated 2K sRGB Albedo (*_base.png) + 1K Linear MS (*_ms.png).
"""
import os
import shutil
import numpy as np
from PIL import Image

MG_DIR = r"D:\Alkarama\alkrama-game\Assets\Benghazi\Resources\Weapons\MG"
BAK_DIR = r"D:\Alkarama\mg_source\tex_backup"
os.makedirs(BAK_DIR, exist_ok=True)

KEYS = ["pkm", "m249", "hk_mg5", "m240b", "pkp"]

# Per-weapon authentic military tuning (subtle differences preserving each weapon's real-world identity)
PROFILES = {
    "pkm": dict(
        steel_floor=0.168,      # Deep smooth Soviet parkerized charcoal steel (ZERO blotches, ZERO extra shine)
        steel_tint=(0.95, 0.98, 1.02),
        steel_metal=0.30,
        steel_smooth=0.22,
        dust_strength=0.09,
        edge_wear=0.16,
        has_wood=True,
    ),
    "m249": dict(
        steel_floor=0.175,      # Smooth US/FN matte bead-blasted dark-charcoal parkerized steel
        steel_tint=(0.96, 0.98, 1.01),
        steel_metal=0.29,
        steel_smooth=0.21,
        dust_strength=0.09,
        edge_wear=0.15,
        has_wood=False,
    ),
    "hk_mg5": dict(
        steel_floor=0.180,      # Smooth German HK RAL8000 polymer + deep matte anodized charcoal steel
        steel_tint=(0.96, 0.98, 1.01),
        steel_metal=0.28,
        steel_smooth=0.21,
        dust_strength=0.08,
        edge_wear=0.14,
        has_wood=False,
    ),
    "m240b": dict(
        steel_floor=0.178,      # Smooth heavy US/FN manganese-phosphated dark gunmetal steel
        steel_tint=(0.95, 0.98, 1.02),
        steel_metal=0.31,
        steel_smooth=0.22,
        dust_strength=0.09,
        edge_wear=0.16,
        has_wood=False,
    ),
    "pkp": dict(
        steel_floor=0.172,      # Smooth modern Russian matte graphite-black combat steel
        steel_tint=(0.95, 0.98, 1.02),
        steel_metal=0.30,
        steel_smooth=0.21,
        dust_strength=0.09,
        edge_wear=0.15,
        has_wood=False,
    ),
}


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / max(1e-6, (e1 - e0)), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def tileable_fbm(h, w, seed):
    """Fast multi-octave organic dust/grime noise in [0, 1] using bilinearly upsampled grids."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 0.50
    total = 0.0
    for grid in (16, 40, 96, 224):
        g = rng.random((grid, grid), dtype=np.float32)
        im = Image.fromarray((g * 255.0).astype(np.uint8), mode="L").resize((w, h), Image.Resampling.BILINEAR)
        acc += (np.asarray(im, dtype=np.float32) / 255.0) * amp
        total += amp
        amp *= 0.52
    return np.clip(acc / total, 0.0, 1.0)


def normal_cavity_and_edge(norm_rgb):
    """
    Extract physically grounded cavity (crevices/grooves where desert dust settles)
    and convex edge-wear (sharp receiver corners/rivets/ribs) from tangent-space normal map.
    """
    nx = norm_rgb[:, :, 0] * 2.0 - 1.0
    ny = norm_rgb[:, :, 1] * 2.0 - 1.0
    # Divergence of tangent normal field: positive = convex edge, negative = concave crevice
    dnx = np.roll(nx, -2, axis=1) - np.roll(nx, 2, axis=1)
    dny = np.roll(ny, -2, axis=0) - np.roll(ny, 2, axis=0)
    div = (dnx + dny) * 0.5
    # High-frequency micro-relief magnitude (screws, vents, knurling, Picatinny grooves)
    slope = np.sqrt(np.clip(nx * nx + ny * ny, 0.0, 1.0))
    cavity = np.clip(-div * 1.85 + slope * 0.35, 0.0, 1.0)
    edge = np.clip(div * 1.95 + np.maximum(0.0, slope - 0.32) * 0.55, 0.0, 1.0)
    # Soften slightly via 3x3 box blur for organic dust settling
    for _ in range(2):
        cavity = (
            cavity
            + np.roll(cavity, 1, 0) + np.roll(cavity, -1, 0)
            + np.roll(cavity, 1, 1) + np.roll(cavity, -1, 1)
        ) * 0.2
    return np.clip(cavity, 0.0, 1.0), np.clip(edge, 0.0, 1.0)


def process_weapon(key, idx):
    prof = PROFILES[key]
    base_path = os.path.join(MG_DIR, f"{key}_base.png")
    norm_path = os.path.join(MG_DIR, f"{key}_normal.png")
    ms_path = os.path.join(MG_DIR, f"{key}_ms.png")

    bak_base = os.path.join(BAK_DIR, f"{key}_base_orig.png")
    bak_norm = os.path.join(BAK_DIR, f"{key}_normal_orig.png")
    bak_ms = os.path.join(BAK_DIR, f"{key}_ms_orig.png")
    if not os.path.exists(bak_base):
        shutil.copy2(base_path, bak_base)
    if not os.path.exists(bak_norm):
        shutil.copy2(norm_path, bak_norm)
    if not os.path.exists(bak_ms):
        shutil.copy2(ms_path, bak_ms)

    base_im = Image.open(bak_base).convert("RGB")
    w, h = base_im.size
    base = np.asarray(base_im, dtype=np.float32) / 255.0

    norm_im = Image.open(bak_norm).convert("RGB").resize((w, h), Image.Resampling.LANCZOS)
    norm = np.asarray(norm_im, dtype=np.float32) / 255.0

    ms_orig_im = Image.open(bak_ms).convert("RGBA")
    mw, mh = ms_orig_im.size
    ms_full = np.asarray(ms_orig_im.resize((w, h), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0
    orig_metal = ms_full[:, :, 0]
    orig_ao = ms_full[:, :, 1]
    orig_smooth = ms_full[:, :, 3]

    r, g, b = base[:, :, 0], base[:, :, 1], base[:, :, 2]
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    mx = np.maximum(np.maximum(r, g), b)
    mn = np.minimum(np.minimum(r, g), b)
    sat = (mx - mn) / np.maximum(mx, 1e-4)

    # ---- Material segmentation masks (soft, seamless transitions — zero harsh pixel halos) ----
    # 1. Brass ammunition belt: warm gold/yellow with moderate-high brightness
    is_brass = (
        smoothstep(0.32, 0.52, r)
        * smoothstep(0.24, 0.42, g)
        * smoothstep(0.10, 0.24, r - b)
        * smoothstep(0.06, 0.18, g - b)
        * (1.0 - smoothstep(0.12, 0.28, r - g))  # yellow-gold, not reddish wood
    )

    # 2. Oiled wood (PKM laminate buttstock & Bakelite pistol grip)
    if prof["has_wood"]:
        is_wood = (
            smoothstep(0.24, 0.42, r)
            * smoothstep(0.12, 0.26, r - b)
            * smoothstep(0.05, 0.16, r - g)
            * (1.0 - is_brass)
        )
    else:
        is_wood = np.zeros_like(lum)

    # 3. Matte olive-drab ammo boxes (PKM / PKP)
    is_olive = (
        smoothstep(0.16, 0.30, g)
        * smoothstep(0.03, 0.12, g - b)
        * smoothstep(0.00, 0.08, g - r * 0.92)
        * (1.0 - is_brass)
        * (1.0 - is_wood)
    )

    # 4. Desert RAL8000 / Coyote tan polymer & ammo pouches (HK MG5, M249, M240B)
    is_tan = (
        smoothstep(0.34, 0.50, r)
        * smoothstep(0.28, 0.44, g)
        * smoothstep(0.16, 0.30, b)
        * smoothstep(0.05, 0.15, r - b)
        * (1.0 - is_brass)
        * (1.0 - is_wood)
        * (1.0 - is_olive)
    )

    # 5. Combat steel / dark parkerized gunmetal (everything else!)
    non_steel = np.clip(is_brass + is_wood + is_olive + is_tan, 0.0, 1.0)
    is_steel = 1.0 - non_steel

    # ---- Geometric cavity (dust traps), convex edge-wear, and organic Benghazi dust noise ----
    cavity, edge = normal_cavity_and_edge(norm)
    fbm_macro = tileable_fbm(h, w, seed=101 + idx * 37)
    fbm_micro = tileable_fbm(h, w, seed=409 + idx * 53)

    # ---- 1. Lift crushed pitch-black steel -> solid weighty matte parkerized gunmetal ----
    # Preserves micro-contrast & dark vents/slots while preventing metal from vanishing into black!
    floor = prof["steel_floor"]
    # Smooth S-lift: deep true shadows (lum < 0.05) stay recessed (~0.11), mid-steel lifts to [0.23..0.40]
    steel_lifted = np.empty_like(base)
    # Desaturate slight muddy color casts on dark steel and apply subtle parkerized slate-gunmetal tint
    steel_base_l = np.clip(floor * 0.42 + np.power(np.clip(lum, 0.0, 1.0), 0.72) * (0.58 - floor * 0.20), 0.09, 0.54)
    # Modulate gently with original chromatic detail + micro-phosphate grain
    grain = (fbm_micro - 0.5) * 0.032
    tint = np.array(prof["steel_tint"], dtype=np.float32)
    for c in range(3):
        orig_delta = (base[:, :, c] - lum) * 0.45
        steel_lifted[:, :, c] = np.clip((steel_base_l + grain) * tint[c] + orig_delta, 0.07, 0.62)

    out_rgb = base * non_steel[:, :, None] + steel_lifted * is_steel[:, :, None]

    # Slightly deepen overly bright tan/wood saturation so nothing looks plastic/cartoonish
    # Matte tactical film grade on tan polymer & olive boxes
    tan_toned = out_rgb * np.array([0.96, 0.95, 0.93], dtype=np.float32)
    out_rgb = out_rgb * (1.0 - is_tan[:, :, None] * 0.35) + tan_toned * (is_tan[:, :, None] * 0.35)

    # ---- 2. Subtle metallic edge-wear along convex steel corners, rivets & cooling ribs ----
    edge_mask = edge * is_steel * (0.55 + 0.45 * fbm_micro)
    wear_col = np.array([0.46, 0.48, 0.51], dtype=np.float32)
    wear_k = np.clip(edge_mask * prof["edge_wear"], 0.0, 0.24)
    out_rgb = out_rgb * (1.0 - wear_k[:, :, None]) + wear_col * wear_k[:, :, None]

    # ---- 3. Subtle, tasteful Benghazi Limestone/Sand Combat Dust Weathering ----
    # Warm Mediterranean limestone dust (desaturated sandy beige — matches Benghazi rubble & desert uniform)
    dust_col = np.array([0.72, 0.66, 0.56], dtype=np.float32)
    # Dust gathers naturally in crevices/grooves (cavity) + soft organic patches across steel & pouches
    # Strictly kept OFF brass rounds and kept very light on wood!
    dust_pattern = (cavity * 0.78 + 0.22) * (0.45 + 0.55 * fbm_macro) * (0.70 + 0.30 * fbm_micro)
    # Subtle localized grime darkening inside the deepest crevices before dust settles on top
    crevice_dark = np.clip(cavity * 0.16 * (1.0 - is_brass), 0.0, 0.16)
    out_rgb = out_rgb * (1.0 - crevice_dark[:, :, None])

    dust_weight = (
        is_steel * 1.00
        + is_olive * 0.85
        + is_tan * 0.42
        + is_wood * 0.32
        + is_brass * 0.06
    )
    dust_k = np.clip(dust_pattern * dust_weight * prof["dust_strength"], 0.0, 0.28)
    out_rgb = out_rgb * (1.0 - dust_k[:, :, None]) + dust_col * dust_k[:, :, None]

    # ---- 4. Strictly Matte-Velvet Forged Steel PBR (ZERO extra glare, ZERO chrome sparkle, ZERO transparency!) ----
    m_steel = np.clip(
        prof["steel_metal"] * (0.76 + 0.24 * orig_metal) + edge_mask * 0.08,
        0.20, 0.38
    )
    m_out = (
        is_steel * m_steel
        + is_brass * 0.58
        + is_olive * 0.14
        + is_tan * 0.04
        + is_wood * 0.03
    )
    m_out = np.clip(m_out * (1.0 - dust_k * 2.0), 0.02, 0.60)

    # Smoothness (A): Uniform matte bead-blasted gunmetal [0.18..0.27], rubbed edges max 0.31 — ZERO extra shine!
    s_steel = np.clip(
        prof["steel_smooth"] * (0.76 + 0.24 * orig_smooth) + edge_mask * 0.07 - (fbm_micro - 0.5) * 0.03,
        0.16, 0.31
    )
    s_out = (
        is_steel * s_steel
        + is_brass * 0.44
        + is_olive * 0.18
        + is_tan * 0.14
        + is_wood * 0.18
    )
    s_out = np.clip(s_out * (1.0 - dust_k * 1.8) + 0.08 * dust_k, 0.07, 0.46)

    # Clean Occlusion (G): subtle crevice depth without blotchy dark patches
    ao_out = np.clip(np.minimum(orig_ao, 1.0 - cavity * 0.28), 0.66, 1.0)

    # Gentle local smoothing of AI scan color blotches on flat steel + crisp fine detail preservation
    blur_im = Image.fromarray(np.clip(out_rgb * 255.0, 0, 255).astype(np.uint8), mode="RGB")
    blur_s = blur_im.resize((max(16, w // 3), max(16, h // 3)), Image.Resampling.BILINEAR).resize((w, h), Image.Resampling.BILINEAR)
    blur_arr = np.asarray(blur_s, dtype=np.float32) / 255.0
    out_rgb = np.clip(out_rgb + (out_rgb - blur_arr) * 0.20, 0.0, 1.0)

    # ---- 5. Ultra-Clean 2K Tangent-Space Normal Map (*_normal.png): Kill 72% of Lumpy Meshy Clay Ripples! ----
    nx = norm[:, :, 0] * 2.0 - 1.0
    ny = norm[:, :, 1] * 2.0 - 1.0
    nx_lo = np.asarray(
        Image.fromarray(np.clip((nx * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L")
        .resize((max(16, w // 12), max(16, h // 12)), Image.Resampling.BILINEAR)
        .resize((w, h), Image.Resampling.BILINEAR),
        dtype=np.float32,
    ) / 255.0 * 2.0 - 1.0
    ny_lo = np.asarray(
        Image.fromarray(np.clip((ny * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L")
        .resize((max(16, w // 12), max(16, h // 12)), Image.Resampling.BILINEAR)
        .resize((w, h), Image.Resampling.BILINEAR),
        dtype=np.float32,
    ) / 255.0 * 2.0 - 1.0
    nx_hi = nx - nx_lo
    ny_hi = ny - ny_lo
    # Very fine, uniform bead-blasted steel micro-texture (zero coarse noise or lumpy clay!)
    rng_g = np.random.default_rng(701 + idx * 41)
    fine_h = rng_g.normal(0.0, 1.0, (h // 2, w // 2)).astype(np.float32)
    fine_h = np.asarray(
        Image.fromarray(np.clip((fine_h * 0.16 + 0.5) * 255.0, 0, 255).astype(np.uint8), mode="L")
        .resize((w, h), Image.Resampling.BILINEAR),
        dtype=np.float32,
    ) / 255.0 - 0.5
    gx = (np.roll(fine_h, -1, axis=1) - np.roll(fine_h, 1, axis=1)) * 0.14
    gy = (np.roll(fine_h, -1, axis=0) - np.roll(fine_h, 1, axis=0)) * 0.16
    flat_k = is_steel * 0.72
    nx_clean = np.clip((nx_lo * (1.0 - flat_k) + nx_hi * 0.85) + gx * is_steel, -0.92, 0.92)
    ny_clean = np.clip((ny_lo * (1.0 - flat_k) + ny_hi * 0.85) + gy * is_steel, -0.92, 0.92)
    nz_clean = np.sqrt(np.clip(1.0 - nx_clean * nx_clean - ny_clean * ny_clean, 0.08, 1.0))
    norm_out = np.stack([nx_clean * 0.5 + 0.5, ny_clean * 0.5 + 0.5, nz_clean * 0.5 + 0.5], axis=2)
    norm_u8 = np.clip(norm_out * 255.0 + 0.5, 0, 255).astype(np.uint8)
    Image.fromarray(norm_u8, mode="RGB").save(norm_path, compress_level=3)

    # Save 2K Albedo (fast compress_level=3)
    out_u8 = np.clip(out_rgb * 255.0 + 0.5, 0, 255).astype(np.uint8)
    Image.fromarray(out_u8, mode="RGB").save(base_path, compress_level=3)

    # Save FULL 2K Packed MS (R=Metallic, G=AO, B=0, A=Smoothness)
    ms_rgba = np.zeros((h, w, 4), dtype=np.float32)
    ms_rgba[:, :, 0] = m_out
    ms_rgba[:, :, 1] = ao_out
    ms_rgba[:, :, 2] = 0.0
    ms_rgba[:, :, 3] = s_out
    ms_u8 = np.clip(ms_rgba * 255.0 + 0.5, 0, 255).astype(np.uint8)
    Image.fromarray(ms_u8, mode="RGBA").save(ms_path, compress_level=3)

    print(
        f"[{key:6s}] BASE mean={out_u8.mean(axis=(0,1)).round(1)} | "
        f"MS(M,AO,Sm) mean=({m_out.mean():.2f}, {ao_out.mean():.2f}, {s_out.mean():.2f}) "
        f"p90=({np.percentile(m_out,90):.2f}, {np.percentile(s_out,90):.2f}) | "
        f"steel={is_steel.mean()*100:.0f}% dust_mean={dust_k.mean()*100:.1f}%"
    )


if __name__ == "__main__":
    for i, k in enumerate(KEYS):
        process_weapon(k, i)
    print("Done weathering all 5 GPMGs.")
    # (13 Dec 2026) What the game ships is the per-part bake (Tools/bake_weapon_pbr.py: steel, aluminium, polymer, wood,
    # brass and rubber each with its own metal and smoothness, written as what the light sees, the material's scales 1).
    # This older pass on its own leaves sheets meant for a smoothness scale of 0.68 - too matte under the new materials -
    # so the bake is always run after it, from the same kept originals.
    import bake_weapon_pbr
    bake_weapon_pbr.main(list(KEYS))
