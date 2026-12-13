# Generates ultra-crisp 1024x640 embroidered Libyan National Flag Velcro patch (albedo + normal map)
# AND anti-aliases / sharpens the hero glove-to-finger & wrist edges in HeroOutfits masks!
import os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = r"D:\Alkarama\alkrama-game\Assets\Benghazi\Resources\HeroOutfits"
os.makedirs(OUT_DIR, exist_ok=True)

def build_libya_flag_patch():
    W, H = 1024, 640
    border = 28  # stitched merrowed Velcro border

    # Base embroidered canvas
    img = Image.new("RGBA", (W, H), (34, 36, 28, 255))
    draw = ImageDraw.Draw(img)

    # Inner flag bounds (exact official 1:2:1 vertical stripe ratio: Red 25%, Black 50%, Green 25%)
    x0, y0, x1, y1 = border, border, W - border, H - border
    fw, fh = x1 - x0, y1 - y0
    y_red_end = y0 + int(fh * 0.25)
    y_blk_end = y0 + int(fh * 0.75)

    # Slightly desaturated tactical-military embroidered hues (authentic matte fabric under HDR/ACES, never neon!)
    RED   = (176, 22, 34, 255)
    BLACK = (18, 19, 21, 255)
    GREEN = (24, 118, 56, 255)
    WHITE = (232, 232, 226, 255)

    draw.rectangle([x0, y0, x1, y_red_end], fill=RED)
    draw.rectangle([x0, y_red_end, x1, y_blk_end], fill=BLACK)
    draw.rectangle([x0, y_blk_end, x1, y1], fill=GREEN)

    # High-res 4x supersampled White Crescent & 5-pointed Star centered in Black band
    ss = 4
    sw, sh = W * ss, H * ss
    sym = Image.new("L", (sw, sh), 0)
    sd = ImageDraw.Draw(sym)
    cx = (x0 + x1) * 0.5 * ss
    cy = (y_red_end + y_blk_end) * 0.5 * ss
    band_h = (y_blk_end - y_red_end) * ss

    # Official Libyan crescent geometry (outer R = band_h * 0.27, inner R = band_h * 0.22 shifted right)
    r_out = band_h * 0.275
    r_in  = band_h * 0.228
    c_x = cx - band_h * 0.065
    sd.ellipse([c_x - r_out, cy - r_out, c_x + r_out, cy + r_out], fill=255)
    in_cx = c_x + band_h * 0.088
    sd.ellipse([in_cx - r_in, cy - r_in, in_cx + r_in, cy + r_in], fill=0)

    # Official 5-pointed star pointing cleanly toward the crescent opening
    star_cx = c_x + band_h * 0.305
    star_ro = band_h * 0.128
    star_ri = star_ro * 0.382
    pts = []
    # Rotate star so one point faces left toward the crescent horns (standard Libyan flag orientation)
    for k in range(10):
        ang = math.pi + k * math.pi / 5.0
        r = star_ro if k % 2 == 0 else star_ri
        pts.append((star_cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    sd.polygon(pts, fill=255)

    sym_small = sym.resize((W, H), Image.Resampling.LANCZOS)
    white_layer = Image.new("RGBA", (W, H), WHITE)
    img = Image.composite(white_layer, img, sym_small)

    # Add realistic woven embroidery thread texture + stitched merrowed border!
    arr = np.array(img, dtype=np.float32)
    yy, xx = np.mgrid[0:H, 0:W]

    # Fine diagonal/horizontal embroidery stitch ribs across the flag cloth
    stitch_h = np.sin(xx * 0.85 + (yy % 4) * 0.6) * 0.5 + 0.5
    stitch_v = np.sin(yy * 1.45) * 0.5 + 0.5
    weave = 0.93 + 0.07 * (stitch_h * 0.65 + stitch_v * 0.35)

    # Border mask & merrowed-edge perpendicular thread stitching
    in_border = (xx < x0) | (xx >= x1) | (yy < y0) | (yy >= y1)
    dist_edge = np.minimum(np.minimum(xx, W - 1 - xx), np.minimum(yy, H - 1 - yy))
    border_rib = np.where((xx < x0) | (xx >= x1), np.sin(yy * 0.95), np.sin(xx * 0.95))
    border_shade = 0.82 + 0.18 * (border_rib * 0.5 + 0.5)
    # Dark inner seam groove right where the flag meets the stitched border
    inner_groove = (~in_border) & (dist_edge < border + 5)

    for c in range(3):
        arr[:, :, c] = np.where(in_border, arr[:, :, c] * border_shade, arr[:, :, c] * weave)
        arr[:, :, c] = np.where(inner_groove, arr[:, :, c] * 0.62, arr[:, :, c])

    # Subtle fabric grain noise (deterministic)
    rng = np.random.default_rng(2014)
    grain = rng.normal(0.0, 2.2, (H, W, 1))
    arr[:, :, :3] = np.clip(arr[:, :, :3] + grain, 0, 255)

    albedo_path = os.path.join(OUT_DIR, "libya_flag_patch.png")
    Image.fromarray(arr.astype(np.uint8), "RGBA").save(albedo_path)

    # Build matching crisp 1024x640 embroidery Normal Map!
    height = np.zeros((H, W), dtype=np.float32)
    height += (stitch_h * 0.65 + stitch_v * 0.35) * 0.25
    # Raised embroidered crescent & star
    sym_f = np.array(sym_small, dtype=np.float32) / 255.0
    height += sym_f * 0.45
    # Raised stitched merrowed border
    height = np.where(in_border, 0.85 + 0.35 * (border_rib * 0.5 + 0.5), height)
    height = np.where(inner_groove, 0.05, height)

    # Sobel/central difference gradients -> tangent-space normal map
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 2.2
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 2.2
    nz = np.ones_like(gx)
    inv_len = 1.0 / np.sqrt(gx * gx + gy * gy + nz * nz)
    nx = (-gx * inv_len) * 0.5 + 0.5
    ny = (gy * inv_len) * 0.5 + 0.5
    nz_n = (nz * inv_len) * 0.5 + 0.5

    nrm = np.stack([nx * 255, ny * 255, nz_n * 255, np.full_like(nx, 255)], axis=-1)
    normal_path = os.path.join(OUT_DIR, "libya_flag_patch_normal.png")
    Image.fromarray(np.clip(nrm, 0, 255).astype(np.uint8), "RGBA").save(normal_path)
    print(f"[patch] Built crisp 1024x640 embroidered Libyan flag patch: {albedo_path} & {normal_path}")

def polish_skinmasks():
    """Smooth hard binary aliasing on skinmask_long and skinmask_rolled so glove/finger edges are crisp & anti-aliased."""
    for name in ("skinmask_long.png", "skinmask_rolled.png"):
        p = os.path.join(OUT_DIR, name)
        if not os.path.exists(p):
            continue
        im = Image.open(p).convert("RGBA")
        # Gentle 1px Gaussian anti-aliasing on alpha/RGB edges removes staircase pixelation at finger/glove borders
        arr = np.array(im, dtype=np.float32)
        sm = np.array(im.filter(ImageFilter.GaussianBlur(radius=1.1)), dtype=np.float32)
        # Preserve interior 0/255 values while anti-aliasing only the 2px transition edges
        edge = (sm[:, :, 0] > 8) & (sm[:, :, 0] < 247)
        for c in range(3):
            # Clean S-curve contrast on the blurred mask = razor-sharp anti-aliased boundary!
            t = np.clip(sm[:, :, c] / 255.0, 0.0, 1.0)
            sharp = (t * t * (3.0 - 2.0 * t)) * 255.0
            arr[:, :, c] = np.where(edge, sharp, arr[:, :, c])
        Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA").save(p)
        print(f"[mask] Anti-aliased crisp finger/glove edges on {name}")

if __name__ == "__main__":
    build_libya_flag_patch()
    polish_skinmasks()
