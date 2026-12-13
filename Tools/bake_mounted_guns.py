#!/usr/bin/env python3
"""The guns on the trucks (the KPV and the twin 23) brought to the arsenal's table of metals - 13 Dec 2026.

The trucks are generated models with one sheet for the whole vehicle (Assets/Resources/Vehicles/<k>.glb, four colours
of base sheet, one metal/smoothness sheet). On the gun the generator painted its own lighting into the colour: bright
gold and white flecks all over the receiver that read as chrome glitter under any light. Here only the gun's texels -
the triangles under the model's "gun_yaw" node, found from the .glb itself - are rewritten, in every colour of the
sheet and in the metal/smoothness sheet:

    steel (the dark, grey texels)        colour pressed to a dark neutral 0.11-0.21, flecks gone
                                         metal 0.44-0.58, smoothness 0.24-0.36
    paint (the olive / sand ammo boxes)  colour kept, its flecks pressed; metal 0.03, smoothness 0.14-0.24
    dust                                 #B8A88E 12-22 % in the dark seams only; metal 0, smoothness 0.06

The truck's own texels are not touched (a texel is the gun's only if no triangle of the truck covers it). The
originals are kept outside the repository (D:\\Alkarama\\mg_source\\tex_backup\\veh_<k>_*) and every run starts from
them. `BAKE_OUT=<dir>` writes a trial copy and leaves the game's files.
"""
import os, sys, json, struct, shutil
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, binary_erosion

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIR = os.path.join(ROOT, "Assets", "Resources", "Vehicles")
BAK = r"D:\Alkarama\mg_source\tex_backup"
OUT = os.environ.get("BAKE_OUT")
SIZE = 2048


def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def glb_uv_tris(path):
    """(gun triangles' uv, the rest's uv) as arrays of (n, 3, 2)."""
    b = open(path, "rb").read()
    cl, _ = struct.unpack("<II", b[12:20]); js = json.loads(b[20:20 + cl]); o = 20 + cl
    bl, _ = struct.unpack("<II", b[o:o + 8]); blob = b[o + 8:o + 8 + bl]
    nodes = js["nodes"]

    def acc(i):
        a = js["accessors"][i]; bv = js["bufferViews"][a["bufferView"]]
        n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        dt = np.dtype({5126: "<f4", 5123: "<u2", 5125: "<u4", 5121: "<u1"}[a["componentType"]])
        off = bv.get("byteOffset", 0) + a.get("byteOffset", 0); st = bv.get("byteStride", 0) or dt.itemsize * n
        if st == dt.itemsize * n:
            return np.frombuffer(blob, dtype=dt, count=a["count"] * n, offset=off).reshape(a["count"], n)
        return np.stack([np.frombuffer(blob, dtype=dt, count=n, offset=off + k * st) for k in range(a["count"])])

    def under(i, out):
        out.add(i)
        for c in nodes[i].get("children", []): under(c, out)
        return out
    yaw = [i for i, n in enumerate(nodes) if n.get("name") == "gun_yaw"]
    gun_nodes = under(yaw[0], set()) if yaw else set()
    gun, rest = [], []
    for i, n in enumerate(nodes):
        if "mesh" not in n: continue
        for pr in js["meshes"][n["mesh"]]["primitives"]:
            if "TEXCOORD_0" not in pr["attributes"]: continue                    # (the glass and the holes: no sheet)
            uv = acc(pr["attributes"]["TEXCOORD_0"]).astype(np.float32); idx = acc(pr["indices"]).reshape(-1, 3).astype(np.int64)
            (gun if i in gun_nodes else rest).append(uv[idx])
    return np.concatenate(gun), (np.concatenate(rest) if rest else np.zeros((0, 3, 2), np.float32))


def mask_of(tris, size):
    im = Image.new("L", (size, size), 0); d = ImageDraw.Draw(im)
    for t in tris:
        d.polygon([(float(u) * size, float(v) * size) for u, v in t], fill=255, outline=255)     # (glTF: v runs down, as the picture's rows do)
    return np.asarray(im) > 0


def keep(name):
    os.makedirs(BAK, exist_ok=True)
    b = os.path.join(BAK, "veh_" + name)
    if not os.path.exists(b): shutil.copy2(os.path.join(DIR, name), b)
    return b


def bake(k):
    gun, rest = glb_uv_tris(os.path.join(DIR, k + ".glb"))
    g = mask_of(gun, SIZE) & ~binary_erosion(mask_of(rest, SIZE), iterations=1)
    if g.mean() < 1e-4:
        print(f"[{k}] no gun texels found"); return
    rng = np.random.default_rng(23 if k == "zu23" else 14)
    low = gaussian_filter(rng.random((SIZE, SIZE)).astype(np.float32), 20, mode="wrap"); low = (low - low.min()) / (low.max() - low.min() + 1e-6)
    dst = OUT or DIR; os.makedirs(dst, exist_ok=True)
    msi = Image.open(keep(k + "_ms.png")).convert("RGBA"); ms = np.asarray(msi).astype(np.float32) / 255
    ref = np.asarray(Image.open(keep(k + "_base0.jpg")).convert("RGB")).astype(np.float32) / 255
    luma0 = ref @ np.array([0.299, 0.587, 0.114], np.float32)
    sat = ref.max(-1) - ref.min(-1)
    # the slow shape of the colour, without the flecks: what the part is; the flecks are what is brighter than it
    base = gaussian_filter(luma0, 6); fleck = np.clip(luma0 - base, 0, None)
    olive = ss(0.05, 0.10, gaussian_filter(sat, 3)) * ss(0.16, 0.24, base)                 # the painted boxes and the seat: coloured and not dark
    steel = 1 - olive
    seam = ss(0.10, 0.04, base) * (1 - ss(0.0, 0.02, fleck))                               # the dark seams
    dust = seam * (0.12 + 0.10 * low)
    dc = np.array([0xB8, 0xA8, 0x8E], np.float32) / 255
    for c in range(4):
        f = f"{k}_base{c}.jpg"; p = os.path.join(DIR, f)
        if not os.path.exists(p): continue
        a = np.asarray(Image.open(keep(f)).convert("RGB")).astype(np.float32) / 255
        l = a @ np.array([0.299, 0.587, 0.114], np.float32); bl = gaussian_filter(l, 6)
        # steel: a dark neutral in 0.11-0.21, the shape kept at a third of its contrast, the flecks at a tenth
        ls = np.clip(0.16 + (bl - np.median(bl[g & (steel > 0.5)])) * 0.35 + (l - bl) * 0.10, 0.09, 0.23)
        grey = np.repeat(ls[..., None], 3, -1) * np.array([0.98, 1.0, 1.04], np.float32)
        # paint: its own colour from the slow picture, the flecks pressed
        pc = gaussian_filter(a, (3, 3, 0)); pc = pc * np.clip(1 + (l - bl)[..., None] * 0.6, 0.8, 1.15)
        n = grey * steel[..., None] + pc * olive[..., None]
        n = n * (1 - dust[..., None]) + dc * dust[..., None]
        out = np.where(g[..., None], n, a)
        Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(os.path.join(dst, f), quality=95, subsampling=0)
    kd = np.clip(dust / 0.22, 0, 1)
    metal = (steel * (0.44 + 0.14 * (0.3 + 0.7 * low)) + olive * 0.03) * (1 - kd)
    smooth = (steel * (0.24 + 0.12 * low) + olive * (0.14 + 0.10 * low)) * (1 - kd) + 0.06 * kd
    o = ms.copy()
    o[..., 0] = np.where(g, metal, ms[..., 0]); o[..., 3] = np.where(g, smooth, ms[..., 3])
    Image.fromarray((np.clip(o, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(dst, k + "_ms.png"))
    sel = g & (steel > 0.5)
    was = luma0[sel]; print(f"[{k}] gun texels {100 * g.mean():.1f}% of the sheet: steel {100 * (steel > 0.5)[g].mean():.0f}%, paint {100 * (olive > 0.5)[g].mean():.0f}%, dust {100 * (dust > 0.06)[g].mean():.1f}%")
    print(f"    steel colour was {np.percentile(was, 5):.2f}-{np.percentile(was, 95):.2f} (max {was.max():.2f}); metal was {np.percentile(ms[..., 0][sel], 5):.2f}-{np.percentile(ms[..., 0][sel], 95):.2f}, smoothness {np.percentile(ms[..., 3][sel], 5):.2f}-{np.percentile(ms[..., 3][sel], 95):.2f}")
    print(f"    now metal {np.percentile(metal[sel], 5):.2f}-{np.percentile(metal[sel], 95):.2f}, smoothness {np.percentile(smooth[sel], 5):.2f}-{np.percentile(smooth[sel], 95):.2f}, max {smooth[g].max():.2f} -> {dst}")


if __name__ == "__main__":
    for k in (sys.argv[1:] or ["kpv", "zu23"]): bake(k)
