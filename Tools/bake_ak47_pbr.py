#!/usr/bin/env python3
"""The AK-47's own sheets (the Stein pack, Assets/Benghazi/Models/Weapons/Stein/AK47) brought to the arsenal's table
of metals - 13 Dec 2026.

What the pack's map held: the dark finish as a dielectric (metal 0, smoothness 0.22) and everything rubbed bare as a
mirror (metal 1.0, smoothness 0.77 at the median and 1.0 at the top, albedo 0.55): under the sun the worn edges and
the bolt carrier glared like chrome. What is written here, as what the light sees (the material's scales are 1):

    blued / parkerised steel   metal 0.44-0.58   smoothness 0.24-0.36   (the dark, neutral, non-metal texels)
    wood (laminate)            metal 0           smoothness 0.22-0.34   (the warm ones)
    steel rubbed bare          metal 0.58        smoothness to 0.36     (the pack's metal texels; albedo taken down
                                                                         to a steel grey, not white)
    dust in the hollows        #B8A88E, 12-22 %, only where the pack's occlusion is under 0.45: metal 0, smoothness 0.06

The originals are kept outside the repository (D:\\Alkarama\\ak_source\\tex_backup\\ak47_*_orig.png) and every run
starts from them, so the script can be run again. `BAKE_OUT=<dir>` writes a trial copy and leaves the game's files.
"""
import os, sys, shutil
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIR = os.path.join(ROOT, "Assets", "Benghazi", "Models", "Weapons", "Stein", "AK47")
BAK = r"D:\Alkarama\ak_source\tex_backup"
OUT = os.environ.get("BAKE_OUT")
FILES = {"c": "T_AK47_C.png", "ms": "T_AK47_MetalSmooth.png", "ao": "T_AK47_Occlusion.png"}


def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def main():
    os.makedirs(BAK, exist_ok=True)
    src = {}
    for k, f in FILES.items():
        b = os.path.join(BAK, f"ak47_{k}_orig.png")
        if not os.path.exists(b):
            shutil.copy2(os.path.join(DIR, f), b)
            print("kept the original:", b)
        src[k] = b
    c = np.asarray(Image.open(src["c"]).convert("RGB")).astype(np.float32) / 255
    msi = Image.open(src["ms"]).convert("RGBA")
    ms = np.asarray(msi).astype(np.float32) / 255
    ao = np.asarray(Image.open(src["ao"]).convert("L").resize(msi.size, Image.BILINEAR)).astype(np.float32) / 255
    m0, s0 = ms[..., 0], ms[..., 3]
    luma = c[..., 0] * 0.299 + c[..., 1] * 0.587 + c[..., 2] * 0.114
    rng = np.random.default_rng(47)
    h, w = m0.shape
    low = gaussian_filter(rng.random((h, w)).astype(np.float32), 24, mode="wrap")
    low = (low - low.min()) / (low.max() - low.min() + 1e-6)

    bare = ss(0.35, 0.75, m0)                                                # the pack's metal: steel in the white
    warm = ss(1.25, 1.55, c[..., 0] / np.maximum(c[..., 2], 0.02)) * ss(0.10, 0.16, c[..., 0])
    wood = warm * (1 - bare)
    steel = (1 - wood) * (1 - bare)

    # metal and smoothness, class by class, the pack's own variation kept inside each band
    sv = ss(0.12, 0.34, s0)                                                  # where the finish is in its own range
    metal = steel * (0.44 + 0.08 * (0.35 + 0.65 * low)) + bare * 0.58          # (defect 244: the low end of the band, and worn steel held to 0.58)
    smooth = steel * (0.24 + 0.06 * sv) + wood * (0.22 + 0.12 * sv) + bare * (0.28 + 0.08 * ss(0.3, 1.0, s0))
    smooth += (low - 0.5) * 0.05 * (steel + wood)                            # handling: the grip's shine and the dry places
    # the bare steel's colour: a steel grey (0.26-0.34), not the 0.55 of a mirror
    grey = (luma * 0.56)[..., None] * np.array([0.99, 1.0, 1.03], np.float32)            # (a neutral steel: the pack's warm white read as bronze once it was no mirror)
    cb = c * (1 - bare[..., None]) + (c * 0.56 * 0.3 + grey * 0.7) * bare[..., None]
    # the dark finish held to 0.11-0.21
    f = np.clip(luma, 1e-3, None)
    tgt = np.clip(luma, 0.11, 0.21)
    cb = cb * (1 + ((tgt / f) - 1) * steel)[..., None]
    # dust in the hollows only (the unused corners of the sheet have an occlusion of 0: not those)
    hollow = ss(0.45, 0.22, ao) * ss(0.02, 0.08, ao)
    dust = hollow * (0.12 + 0.10 * low)
    dc = np.array([0xB8, 0xA8, 0x8E], np.float32) / 255
    cb = cb * (1 - dust[..., None]) + dc * dust[..., None]
    k = np.clip(dust / 0.22, 0, 1)
    metal = metal * (1 - k)
    smooth = smooth * (1 - k) + 0.06 * k
    metal = np.clip(metal, 0, 0.72)
    smooth = np.clip(smooth, 0.05, 0.46)

    out = np.zeros((h, w, 4), np.float32)
    out[..., 0] = metal; out[..., 1] = metal; out[..., 2] = metal; out[..., 3] = smooth
    dst = OUT or DIR
    os.makedirs(dst, exist_ok=True)
    Image.fromarray((np.clip(cb, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(os.path.join(dst, FILES["c"]))
    Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(dst, FILES["ms"]))

    def band(name, sel, arr):
        v = arr[sel > 0.5]
        return f"{name} {np.percentile(v, 5):.2f}-{np.percentile(v, 95):.2f}" if v.size else f"{name} -"
    lo = cb[..., 0] * 0.299 + cb[..., 1] * 0.587 + cb[..., 2] * 0.114
    used = ao > 0.02
    print(f"ak47: steel {100 * (steel > 0.5)[used].mean():.0f}% wood {100 * (wood > 0.5)[used].mean():.0f}% bare {100 * (bare > 0.5)[used].mean():.0f}% dust {100 * (dust > 0.06)[used].mean():.1f}%")
    print("  " + band("steel metal", steel, metal) + "  " + band("smooth", steel, smooth) + "  " + band("luma", steel, lo))
    print("  " + band("wood metal", wood, metal) + "  " + band("smooth", wood, smooth))
    print("  " + band("bare metal", bare, metal) + "  " + band("smooth", bare, smooth) + "  " + band("luma", bare, lo))
    print(f"  smoothness max {smooth.max():.2f} (was {s0.max():.2f}), metal max {metal.max():.2f} (was {m0.max():.2f}) -> {dst}")


if __name__ == "__main__":
    main()
