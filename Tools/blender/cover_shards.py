# (15 Dec 2026) the long body triangles left standing in the cover's room when build_5_gpmgs.py split the cover off by
# face centres: hidden under the shut cover, they stood up as jagged shards in the feed tray as soon as the reload lifted
# it (the MG5's worst: 32 of them, up to 57 mm). Taken out of the body: a body face with a corner inside the cover's box
# (its z span, |x| <= 0.044, 2 mm over its floor) and an edge over 7 mm. The vertices stay (unused), the UVs untouched.
#   python Tools/blender/cover_shards.py hk_mg5 [out.bin]
import os, sys, numpy as np
sys.path.insert(0, os.path.dirname(__file__)); from cad_sight_cut import read_bin, write_bin
W = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Benghazi", "Resources", "Weapons", "MG")
LONG = float(os.environ.get("SHARD_MM", "7")) / 1000.0
FLOOR = {"pkm": 0.056, "m249": 0.058, "hk_mg5": 0.058, "m240b": 0.052, "pkp": 0.058}     # build_5_gpmgs.py cover_y_min

def run(key, out=None):
    path = os.path.join(W, key + ".bin"); magic, parts = read_bin(path)
    cov = [p for p in parts if p[0] == "cover"][0]; CP = cov[2] + cov[1]; lo, hi = CP.min(0), CP.max(0)
    for p in parts:
        if p[0] != "body": continue
        nm, piv, P, N, U, T = p; V = P + piv
        inbox = (V[:, 2] > lo[2]) & (V[:, 2] < hi[2]) & (np.abs(V[:, 0]) <= 0.044) & (V[:, 1] > FLOOR[key] + 0.002)
        tri = V[T]; e = np.stack([np.linalg.norm(tri[:, i] - tri[:, (i + 1) % 3], axis=1) for i in range(3)], 1).max(1)
        gone = inbox[T].any(1) & (e > LONG)
        p[5] = T[~gone]
        print(f"{key}: {gone.sum()} shards out of the body (longest {e[gone].max() * 1000 if gone.any() else 0:.0f} mm), {len(T) - gone.sum()} faces left")
    write_bin(out or path, magic, parts)

if __name__ == "__main__":
    run(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
