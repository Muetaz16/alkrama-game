"""Rewrite a .glb with some of its embedded images replaced (same index, same mime type), the binary chunk
rebuilt with every buffer view moved to its new offset (4-byte aligned). Usage from Python:
    replace(path_in, path_out, {index: PIL.Image})"""
import io, json, struct


def read(path):
    f = open(path, "rb").read()
    jl = struct.unpack("<I", f[12:16])[0]
    j = json.loads(f[20:20 + jl])
    bo = 20 + jl
    bl = struct.unpack("<I", f[bo:bo + 4])[0]
    return j, f[bo + 8:bo + 8 + bl]


def image_bytes(j, B, i):
    bv = j["bufferViews"][j["images"][i]["bufferView"]]
    o = bv.get("byteOffset", 0)
    return B[o:o + bv["byteLength"]]


def replace(src, dst, new_images, jpeg_quality=95):
    j, B = read(src)
    repl = {}
    for i, img in new_images.items():
        mime = j["images"][i].get("mimeType", "image/png")
        buf = io.BytesIO()
        if mime == "image/jpeg":
            img.convert("RGB").save(buf, "JPEG", quality=jpeg_quality, subsampling=0)
        else:
            img.save(buf, "PNG", optimize=True)
        repl[j["images"][i]["bufferView"]] = buf.getvalue()
    out = bytearray()
    for vi, bv in enumerate(j["bufferViews"]):
        o = bv.get("byteOffset", 0)
        data = repl.get(vi, B[o:o + bv["byteLength"]])
        while len(out) % 4: out.append(0)
        bv["byteOffset"] = len(out); bv["byteLength"] = len(data)
        out += data
    while len(out) % 4: out.append(0)
    j["buffers"][0]["byteLength"] = len(out)
    js = json.dumps(j, separators=(",", ":")).encode()
    while len(js) % 4: js += b" "
    total = 12 + 8 + len(js) + 8 + len(out)
    with open(dst, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total))
        f.write(struct.pack("<II", len(js), 0x4E4F534A)); f.write(js)
        f.write(struct.pack("<II", len(out), 0x004E4942)); f.write(out)
