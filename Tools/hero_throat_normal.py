"""The throat's normal flat (owner, 12 Dec 2026, "fix the seam" - hp155: the body's throat in the V lit in a web of veins and
cords, the Meshy normal map's neck, under the head's neck that has none). The body's own normal map (inside HeroSoldier.glb)
is written out as HeroOutfits/normal_rolled.png, and in it and in normal_long.png the throat - the skin mask's green,
Tools/hero_throat_mask.py - eases to flat. usage: python Tools/hero_throat_normal.py"""
import json, struct, numpy as np, cv2
D = 'Assets/Benghazi/Resources/HeroOutfits/'
f = open('Assets/Benghazi/Characters/Player/HeroSoldier.glb', 'rb').read()
n = struct.unpack('<I', f[12:16])[0]; j = json.loads(f[20:20 + n]); bin0 = 20 + n + 8
img = next(im for im in j['images'] if im.get('name') == 'Hero_normal'); bv = j['bufferViews'][img['bufferView']]
own = cv2.imdecode(np.frombuffer(f[bin0 + bv.get('byteOffset', 0): bin0 + bv.get('byteOffset', 0) + bv['byteLength']], np.uint8), cv2.IMREAD_COLOR)
for sl, src in (('rolled', own), ('long', None)):
    im = src if src is not None else cv2.imread(D + 'normal_long.png', cv2.IMREAD_COLOR)
    m = cv2.imread(D + f'skinmask_{sl}.png', -1)[:, :, 1].astype(np.float32) / 255
    m = cv2.resize(cv2.GaussianBlur(m, (0, 0), 2), (im.shape[1], im.shape[0]))
    flat = np.array([255, 128, 128], np.float32)          # (B G R of a flat tangent normal)
    out = im.astype(np.float32) * (1 - m[:, :, None]) + flat * m[:, :, None]
    cv2.imwrite(D + f'normal_{sl}.png', np.clip(out, 0, 255).astype(np.uint8)); print(sl, im.shape, 'flattened', int((m > 0.05).sum()))
