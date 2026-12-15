# Cut the generated sights off the five rifles whose Meshy sources are too coarse for them (14 Dec 2026).
#   python Tools/blender/cad_sight_cut.py [key ...]        (no Blender needed; run after the rifle builders)
# HK416 (10 thousand triangles in the source), HK417 (29), SCAR-H (51), FAMAS (5) and AK-74 (4) have their diopter rings,
# ears and posts as 8-10 sided lumps in the source itself: no gentler decimation brings back what is not there. Their rear
# sight above its base block and their front sight above its column are cut out of the body here; GunFactoryAk.CadSights
# makes machined ones in their place at the game's start (40-sided rings, flat-topped posts, symmetric ears), every one on
# the rifle's own sight anchors, so the zero is the same by construction. A box per sight in the game's weapon space (m):
# half width in x, the lowest y cut, z from - to; a triangle goes when its middle is inside. Cutting twice cuts nothing.
import os, sys, struct
import numpy as np

W = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Benghazi", "Resources", "Weapons")
CUTS = {
    # (each sight from its base up, 14 Dec 2026: the bases were as coarse as the sights; the rail, the gas block and the
    # handle under them stay - the cut starts a millimetre over the rail's teeth)
    "hk416": ("NATO", [(0.0235, 0.1075, -0.004, 0.051), (0.0235, 0.1075, 0.397, 0.442)]),
    "hk417": ("NATO", [(0.0200, 0.1085, -0.005, 0.045), (0.0200, 0.1085, 0.439, 0.471)]),
    "scarh": ("NATO", [(0.0220, 0.1278, -0.033, 0.013), (0.0120, 0.1265, 0.436, 0.462)]),
    "famas": ("NATO", [(0.0185, 0.1610, -0.024, 0.013), (0.0180, 0.1610, 0.237, 0.271)]),
    "ak74":  ("AK",   [(0.0200, 0.1050, 0.200, 0.262), (0.0120, 0.0720, 0.565, 0.602)]),   # (the leaf too: it rose to the notch)
    # (15 Dec 2026, owner: the MG5's ring and post were not on the line) its diopter ring and tower stood 2.0 mm left of the
    # sight line and 2.3 mm over it, the front ears and post 2.7 mm left, and the ring was a lump: both cut, the ring off the
    # top cover (it lifts with it) above its base block, the front sight above its column; GunCadSights.cs makes them again
    # on the anchors. A fifth value names the part when it is not the body
    "hk_mg5": ("MG",  [(0.0125, 0.1125, -0.1050, -0.0870, "cover"), (0.0160, 0.0900, 0.4720, 0.4925)]),
    # (15 Dec 2026, owner: "a NATO gun's rear sight must fold or come off under any optic") the rear sights that were part
    # of the mesh - the M4A1's and HK437's towers and rings, the G36K's housing with its wings, the M249's guarded leaf on
    # its cover - cut off above their bases; GunCadSights.cs stands a machined one there that folds flat under an optic.
    # Their front sights stay as they were
    "m4a1":  ("NATO", [(0.0075, 0.1080, 0.0270, 0.0440)]),
    "hk437": ("NATO", [(0.0075, 0.1260, -0.0065, 0.0095)]),
    "g36k":  ("NATO", [(0.0145, 0.1458, -0.0240, 0.0365)]),
    "m249":  ("MG",   [(0.0225, 0.0995, -0.1320, -0.0690, "cover"), (0.0225, 0.0995, -0.1370, -0.1170),
                       (0.0360, 0.0995, -0.1320, -0.1040, "cover"), (0.0360, 0.0995, -0.1370, -0.1040)]),   # (its drums, 3 cm left)
}
# (15 Dec 2026, owner: "CNC-cut MIL-STD-1913 Picatinny rails") the generated top rails of five rifles are 20-28 mm wide
# lumps with wavy teeth (the standard: 21.2 mm, a slot every 10.01 mm, 45-degree flanks): cut off down to their neck, 9 mm
# under the rail's top, where the receiver or the handguard begins; GunCncRails.cs lays a machined rail
# on the same top in their place. The HK417's top steps up and down along its length and the FAMAS's rail is its carrying
# handle's own top (no neck to cut at): both keep theirs
RAILS = {
    "m4a1":  (0.0160, 0.0858, 0.056, 0.364),
    "hk416": (0.0160, 0.0977, 0.051, 0.392),
    "scarh": (0.0160, 0.1178, 0.014, 0.412),
    "hk437": (0.0160, 0.1040, 0.030, 0.362),
    "g36k":  (0.0160, 0.1360, 0.036, 0.286),
}
for _k, _b in RAILS.items(): CUTS[_k] = (CUTS[_k][0], CUTS[_k][1] + [_b])

def read_bin(path):
    d = open(path, "rb").read(); o = 4; n = struct.unpack_from("<i", d, o)[0]; o += 4; parts = []
    for _ in range(n):
        ln = d[o]; o += 1; nm = d[o:o + ln].decode(); o += ln
        piv = np.frombuffer(d, "<f4", 3, o).copy(); o += 12
        nv, nt = struct.unpack_from("<ii", d, o); o += 8
        P = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        N = np.frombuffer(d, "<f4", nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        U = np.frombuffer(d, "<f4", nv * 2, o).reshape(-1, 2).copy(); o += nv * 8
        T = np.frombuffer(d, "<i4", nt * 3, o).reshape(-1, 3).copy(); o += nt * 12
        parts.append([nm, piv, P, N, U, T])
    assert o == len(d)
    return d[:4], parts

def write_bin(path, magic, parts):
    out = bytearray(magic) + struct.pack("<i", len(parts))
    for nm, piv, P, N, U, T in parts:
        b = nm.encode(); out += bytes([len(b)]) + b + piv.astype("<f4").tobytes() + struct.pack("<ii", len(P), len(T))
        out += P.astype("<f4").tobytes() + N.astype("<f4").tobytes() + U.astype("<f4").tobytes() + T.astype("<i4").tobytes()
    open(path, "wb").write(out)

def run(keys):
    for key in keys:
        if key not in CUTS: continue
        fam, boxes = CUTS[key]; path = os.path.join(W, fam, key + ".bin")
        magic, parts = read_bin(path); total = 0
        for p in parts:
            mine = [bx[:4] for bx in boxes if (bx[4] if len(bx) > 4 else "body") == p[0]]
            if not mine: continue
            nm, piv, P, N, U, T = p; C = (P[T] + piv).mean(1); gone = np.zeros(len(T), bool)
            V = P[T] + piv; top = V[:, :, 1].max(1)
            for hx, y0, z0, z1 in mine:
                inside = lambda Q: (np.abs(Q[..., 0]) < hx) & (Q[..., 1] > y0) & (Q[..., 2] > z0) & (Q[..., 2] < z1)
                # its middle in the box, or a corner in it and the triangle standing 2 mm over the cut (the slivers that rose into the old sight)
                gone |= inside(C) | (inside(V).any(1) & (top > y0 + 0.002))
            T = T[~gone]; used = np.unique(T); remap = -np.ones(len(P), np.int64); remap[used] = np.arange(len(used))
            p[2], p[3], p[4], p[5] = P[used], N[used], U[used], remap[T].astype(np.int32); total += int(gone.sum())
        write_bin(path, magic, parts)
        print(f"[cad] {key}: {total} triangles of the generated sights cut", flush=True)

if __name__ == "__main__":
    run(sys.argv[1:] or list(CUTS))
