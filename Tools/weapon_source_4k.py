#!/usr/bin/env python3
"""
(15 Dec 2026) The NATO rifles' untouched texture sources at the generator's own 4K, for bake_weapon_pbr.py's 4K sheets.

The Blender build (build_nato_rifles.py) copies each rifle's textures out of its GLB at 2048, and the bake starts from those
copies (D:/Alkarama/nato_source/tex_backup/<key>_{base,normal,ms}_orig.png). The GLBs hold the base colour and (all but
the FAMAS) the normal map at 4096: this reads them straight out of the GLB - the same images, the same UVs - and writes them
as the bake's sources, the 2K copies kept beside them as <key>_*_orig2k.png. The metal-roughness map is 2048 in every GLB:
it is turned into the Unity layout as the build does (R metal, G occlusion 0.15-1, A smoothness 0.04-0.88) and read up to
4096 (it only sets the classes' metal and the occlusion floor, both soft).

    python Tools/weapon_source_4k.py [key ...]        (then python Tools/bake_weapon_pbr.py <key ...>)
"""
import os, sys, io, json, struct, shutil
import numpy as np
from PIL import Image

SRC_DIR = "D:/مصادر اللعبة/بنادق نيتو"
BAK = r"D:\Alkarama\nato_source\tex_backup"
SRC = {"m4a1": "M4A1_Block_II.glb", "hk416": "HK 416 desert color.glb", "hk417": "HK 417 desert color.glb", "scarh": "FN SCAR_FDE.glb",
       "hk437": "HK_437 G39.glb", "famas": "FAMAS_Tactical_Black.glb", "g36k": "G36K_Original_Black.glb"}
SIZE = 4096

def glb_images(path):
    d = open(path, "rb").read(); n = struct.unpack_from("<I", d, 12)[0]; j = json.loads(d[20:20 + n]); b0 = 20 + n + 8
    m = j["materials"][0]; pb = m.get("pbrMetallicRoughness", {})
    def get(ti):
        if ti is None: return None
        bv = j["bufferViews"][j["images"][j["textures"][ti["index"]]["source"]]["bufferView"]]; o = b0 + bv.get("byteOffset", 0)
        return Image.open(io.BytesIO(d[o:o + bv["byteLength"]]))
    return get(pb.get("baseColorTexture")), get(m.get("normalTexture")), get(pb.get("metallicRoughnessTexture"))

def run(keys):
    Image.MAX_IMAGE_PIXELS = None
    for key in keys:
        base, norm, mr = glb_images(os.path.join(SRC_DIR, SRC[key]))
        old = {k: os.path.join(BAK, f"{key}_{k}_orig.png") for k in ("base", "normal", "ms")}
        keep = {k: os.path.join(BAK, f"{key}_{k}_orig2k.png") for k in old}
        for k in old:
            if os.path.exists(old[k]) and not os.path.exists(keep[k]): shutil.copy2(old[k], keep[k])
        b = base.convert("RGB").resize((SIZE, SIZE), Image.Resampling.LANCZOS) if base.size[0] != SIZE else base.convert("RGB")
        nm = norm.convert("RGB").resize((SIZE, SIZE), Image.Resampling.BICUBIC) if norm.size[0] != SIZE else norm.convert("RGB")
        a = np.asarray(mr.convert("RGB").resize((SIZE, SIZE), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0
        ms = np.zeros((SIZE, SIZE, 4), np.float32)
        ms[:, :, 0] = a[:, :, 2]; ms[:, :, 1] = np.clip(a[:, :, 0], 0.15, 1.0); ms[:, :, 3] = np.clip(1.0 - a[:, :, 1], 0.04, 0.88)
        # (a check that it is the same picture as the build's copy: the 4K read down to 2K against it)
        if os.path.exists(keep["base"]):
            ref = np.asarray(Image.open(keep["base"]).convert("RGB"), np.float32)
            dn = np.asarray(b.resize(ref.shape[1::-1], Image.Resampling.LANCZOS), np.float32)
            print(f"[{key}] base 4K read down vs the build's 2K copy: mean |diff| {np.abs(dn - ref).mean():.2f} / 255")
        b.save(old["base"]); nm.save(old["normal"]); Image.fromarray(np.clip(ms * 255 + 0.5, 0, 255).astype(np.uint8), "RGBA").save(old["ms"])
        print(f"[{key}] sources {base.size[0]} / {norm.size[0]} / {mr.size[0]} -> {SIZE}")

if __name__ == "__main__":
    run(sys.argv[1:] or list(SRC))
