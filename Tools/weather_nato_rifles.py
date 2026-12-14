#!/usr/bin/env python3
"""
Field finish for the seven NATO rifles (Resources/Weapons/NATO), after Tools/blender/build_nato_rifles.py:

    python Tools/weather_nato_rifles.py            all seven        python Tools/weather_nato_rifles.py m4a1 famas

The finish is the one every baked weapon of the game gets (Tools/bake_weapon_pbr.py, which this runs on the NATO keys),
with the NATO rifles' own classes:

    class                                   metal        smoothness
    steel (barrel, bolt, muzzle device)     0.44-0.58    0.24-0.36
    anodised aluminium (receiver, rails)    0.38-0.50    0.22-0.33     the AR family, the SCAR, the HK437; the G36K's and
                                                                       the FAMAS's top rail
    polymer (G36K and FAMAS bodies,         0.00-0.04    0.14-0.24
      magazines, grips, stocks)
    tan coating (Cerakote / FDE)            0.03         0.14-0.24     kept in its own colour: HK416, HK417, SCAR-H, the M4's tan parts
    rubber (butt pads)                      0.00         0.08-0.15

and the wear of use: edge wear on the metal's sharp edges (metal 0.58 / smoothness 0.22 - not the brief's 0.65 / 0.40,
which sparkles along every rail tooth: defects 244 and 247), soot at the muzzle and the ejection port (smoothness
0.08), limestone dust #B8A88E in the hollows only, a +-0.05 drift of the smoothness for oil and hands. The engravings
and numbers keep their edge: the finest band of the albedo (under 2 texels) is lifted 35 % - a frequency split, so
no halo grows round an outline. Nothing is transparent: base and normal are RGB, ms is R metal / G occlusion /
A smoothness, and the material (Assets/Editor/NatoRiflesBuilder.cs) is opaque, no alpha clip, both faces drawn.

The untouched sheets the build wrote are kept once in D:/Alkarama/nato_source/tex_backup: every run starts from them.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bake_weapon_pbr as bake

if __name__ == "__main__":
    want = sys.argv[1:] or bake.NATO_KEYS
    bad = [k for k in want if k not in bake.NATO_KEYS]
    if bad: sys.exit(f"not a NATO rifle: {', '.join(bad)} (the keys: {', '.join(bake.NATO_KEYS)})")
    for k in want: bake.bake(k, (bake.MG_KEYS + bake.AK_KEYS + bake.NATO_KEYS).index(k))
    print("NATO rifles weathered.")
