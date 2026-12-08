# The "forest" woodland on the old soldier body's cloth sheets (the first-person arms: FirstPersonBody), made from the
# green four-colour woodland ones (wood_1001, wood_r_1001) as the owner's pictures differ (8 Dec 2026): the green duller
# and darker, the light patches a warmer sand-tan.
#   blender -b --factory-startup -P Tools/blender/forest_uniform.py -- <in.png> <out.png>
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
im = bpy.data.images.load(a[0]); W, H = im.size
p = np.array(im.pixels[:], np.float32).reshape(-1, 4); c = p[:, :3]
r, g, b = c[:, 0], c[:, 1], c[:, 2]; lum = c @ np.array([0.2126, 0.7152, 0.0722], np.float32)
green = np.clip((g - np.maximum(r, b)) / 0.03, 0, 1)[:, None]
dull = (c * 0.55 + lum[:, None] * 0.45) * np.array([1.02, 0.86, 0.80], np.float32)
c = c * (1 - green) + dull * green
light = (np.clip((lum - 0.25) / 0.15, 0, 1) * (1 - green[:, 0]))[:, None]
c = c * (1 - light) + c * np.array([1.05, 0.96, 0.82], np.float32) * light
p[:, :3] = np.clip(c, 0, 1)
out = bpy.data.images.new("o", W, H, alpha=True); out.pixels[:] = p.ravel()
out.filepath_raw = a[1]; out.file_format = 'PNG'; out.save()
print("[forest]", a[1])
