# The sports car bomb's sheets for Unity, after prep_carbomb_sport.py. Plain Python (numpy, OpenCV).
#   python -I Tools/blender/carbomb_sport_sheets.py <prep dir> <Assets out dir>
# From the baked sheets (carbomb_sport_bake_base/normal/rough/metal.png, on the body's and the wheels' new UVs):
#   carbomb_sport_base.jpg   - base colour with no maker's name on it (the owner: never a logo or a brand on a vehicle):
#                              the plates front and back left as plain black plates (their white lettering filled from the
#                              plate's own black), the badge in the middle of the grille filled from the grille round it;
#                              a light coat of the Corniche's dust on what faces up
#   carbomb_sport_normal.jpg - the normal map (the lettering's relief flattened with it)
#   carbomb_sport_ms.png     - URP's metallic map: R metallic, G occlusion (1), A smoothness - held matte (weathered,
#                              dusty paint: never the plastic shine of a new car)
#   carbomb_sport_holes.jpg  - the base colour with what was painted out outlined (for the review; not for Unity)
import sys, os, json, numpy as np, cv2
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import vehicle_paint as vp
from street_pack_sheets import fill, DUST

NAME = 'carbomb_sport'
# Blender frame (front -Y, the car's left +X), measured on the framed car: the plates and the grille's badge
FRONT_PLATE = ((-0.16, 0.13), (-9, -2.0), (0.375, 0.53))
REAR_PLATE = ((-0.21, 0.21), (2.0, 9), (0.38, 0.60))
BADGE = ((-0.05, 0.045), (-9, -1.9), (0.585, 0.675))
SMOOTH_TOP = 0.45

def run(prep, dst):
    info = json.load(open(f'{prep}/{NAME}.json')); R = info['tex']; vp.R = R
    rd = lambda k, flag=cv2.IMREAD_COLOR: cv2.imread(f'{prep}/{NAME}_bake_{k}.png', flag)
    base = rd('base'); nmap = rd('normal'); rough = rd('rough', cv2.IMREAD_GRAYSCALE); metal = rd('metal', cv2.IMREAD_GRAYSCALE)
    T = dict(np.load(f'{prep}/{NAME}_tris.npz')); part, pos, nrm = vp.raster(T)
    used = part >= 0
    f, lum, sat = vp.hsv(base[..., ::-1])
    painted = np.zeros((R, R), bool)
    # the plates: each one painted over whole with its own worn black (filling only the lettering left its ghost where
    # the plate is not quite black), a little of the noise's grain on it so it is no flat swatch. The boxes are tight on
    # the plates as an orthographic look at the framed car shows them (front: x -0.15..0.12, z 0.385..0.52; back:
    # x +-0.20, z 0.39..0.59)
    # (the grain from noise: a high pass of the sheet itself carried the lettering's ghost into the black)
    grain = cv2.GaussianBlur(np.random.RandomState(5).rand(R, R).astype(np.float32), (0, 0), 2) - 0.5
    for box, face in ((FRONT_PLATE, nrm[..., 1] < -0.5), (REAR_PLATE, nrm[..., 1] > 0.5)):
        plate = vp.in_box(pos, box) & used & face
        if not plate.any(): print('no plate texels in', box); continue
        plate = cv2.dilate(plate.astype(np.uint8), np.ones((5, 5), np.uint8)).astype(bool) & used
        col = np.array([22, 22, 24], np.float32)                                                   # BGR worn black
        base = base.copy(); base[plate] = np.clip(col[None, :] * (1 + 2.0 * grain[plate, None]) + 4, 0, 255).astype(np.uint8)
        painted |= plate
        print('plate', box, 'texels', int(plate.sum()))
    # the badge: its box, from the grille's dark mesh round it
    badge = vp.in_box(pos, BADGE) & used & (nrm[..., 1] < -0.2)
    badge = cv2.dilate(badge.astype(np.uint8), np.ones((7, 7), np.uint8)).astype(bool) & used
    if badge.any(): base = fill(base, badge, used & (lum < 0.30)); painted |= badge
    print('badge texels', int(badge.sum()))
    if painted.any():
        flat = nmap.copy(); flat[painted] = (255, 128, 128); nmap = cv2.inpaint(flat, painted.astype(np.uint8), 3, cv2.INPAINT_TELEA)
    # the dust (as on the street pack: one street)
    up = np.clip(nrm[..., 2], 0, 1)
    ns = cv2.resize(np.random.RandomState(11).rand(R // 16, R // 16).astype(np.float32), (R, R), interpolation=cv2.INTER_CUBIC)
    w = (0.03 + 0.12 * up ** 1.5) * (0.6 + 0.8 * ns) * used
    rgb = base[..., ::-1].astype(np.float32) / 255; rgb = rgb * (1 - w[..., None]) + DUST * w[..., None]
    base = np.clip(rgb[..., ::-1] * 255 + 0.5, 0, 255).astype(np.uint8)
    smooth = np.clip((1 - rough.astype(np.float32) / 255) * 0.85 * (1 - 0.8 * w), 0, SMOOTH_TOP)
    met = metal.astype(np.float32) / 255
    ms = np.clip(np.dstack([np.zeros_like(met), np.ones_like(met), met, smooth]) * 255 + 0.5, 0, 255).astype(np.uint8)
    os.makedirs(dst, exist_ok=True)
    cv2.imwrite(f'{dst}/{NAME}_base.jpg', base, [cv2.IMWRITE_JPEG_QUALITY, 92])
    cv2.imwrite(f'{dst}/{NAME}_normal.jpg', nmap, [cv2.IMWRITE_JPEG_QUALITY, 95])
    cv2.imwrite(f'{dst}/{NAME}_ms.png', ms)
    review = base.copy(); cnt, _ = cv2.findContours(painted.astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
    cv2.drawContours(review, cnt, -1, (0, 0, 255), 2); cv2.imwrite(f'{prep}/{NAME}_holes.jpg', review, [cv2.IMWRITE_JPEG_QUALITY, 85])
    print(NAME, R, 'texels used', round(float(used.mean()), 3), 'painted out', int(painted.sum()), 'smoothness mean', round(float(smooth[used].mean()), 3),
          'max', round(float(smooth[used].max()), 3), 'metal', round(float(met[used].mean()), 3), flush=True)

if __name__ == '__main__':
    run(sys.argv[1], sys.argv[2])
