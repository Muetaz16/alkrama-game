"""Edge shimmer from GfxBench's pans (graphics roadmap, 15 Dec 2026).
For each quality tier's 180 frames (unity_shots_hdrp/gfxbench/shimmer_t<q>/f###.png): the shift between two frames is
found by phase correlation (the pan), the earlier frame is moved onto the later, and on the edges (the 12 % of pixels
with the strongest gradient) the difference that is left is flicker - a thin edge that comes and goes as it crosses the
pixels. Reported: the mean left-over difference on the edges (8-bit levels), the share of edge pixels that jump by more
than 24 levels, and the same off the edges for scale. Writes shimmer.mp4 (the four tiers in a 2 x 2 grid, 2x).
Run: python Tools/shimmer.py <gfxbench dir>"""
import sys, os, glob
import numpy as np, cv2

root = sys.argv[1]
tiers = sorted(glob.glob(os.path.join(root, "shimmer_t*")))
names = {0: "LOW", 1: "MEDIUM", 2: "HIGH", 3: "ULTRA"}
seqs = {}
for d in tiers:
    q = int(d[-1]); fs = sorted(glob.glob(os.path.join(d, "f*.png")))
    seqs[q] = [cv2.imread(f) for f in fs]
    edge_d, flat_d, jump = [], [], []
    for a, b in zip(seqs[q][:-1], seqs[q][1:]):
        ga, gb = (cv2.cvtColor(x, cv2.COLOR_BGR2GRAY).astype(np.float32) for x in (a, b))
        (dx, dy), _ = cv2.phaseCorrelate(ga, gb)
        M = np.float32([[1, 0, dx], [0, 1, dy]])
        wa = cv2.warpAffine(ga, M, (ga.shape[1], ga.shape[0]), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT)
        g = cv2.magnitude(cv2.Sobel(gb, cv2.CV_32F, 1, 0), cv2.Sobel(gb, cv2.CV_32F, 0, 1))
        m = 8
        core = np.zeros_like(gb, bool); core[m:-m, m:-m] = True
        thr = np.percentile(g[core], 88)
        e = core & (g >= thr); f = core & (g < np.percentile(g[core], 50))
        d = np.abs(gb - wa)
        edge_d.append(d[e].mean()); flat_d.append(d[f].mean()); jump.append((d[e] > 24).mean())
    print(f"tier {q} {names.get(q, q)}: edge flicker {np.mean(edge_d):.2f} levels (p95 frame {np.percentile(edge_d, 95):.2f}), "
          f"edge pixels jumping > 24: {100 * np.mean(jump):.2f} %, flat areas {np.mean(flat_d):.2f} levels, {len(seqs[q])} frames")
if seqs:
    n = min(len(s) for s in seqs.values()); h, w = seqs[min(seqs)][0].shape[:2]
    out = cv2.VideoWriter(os.path.join(root, "shimmer.mp4"), cv2.VideoWriter_fourcc(*"mp4v"), 60, (w * 4, h * 4))
    for i in range(n):
        tiles = []
        for q in range(4):
            fr = seqs[q][i] if q in seqs else np.zeros((h, w, 3), np.uint8)
            fr = cv2.resize(fr, (w * 2, h * 2), interpolation=cv2.INTER_NEAREST)
            cv2.putText(fr, names[q], (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (255, 255, 255), 2)
            tiles.append(fr)
        out.write(np.vstack([np.hstack(tiles[:2]), np.hstack(tiles[2:])]))
    out.release(); print("video:", os.path.join(root, "shimmer.mp4"))
