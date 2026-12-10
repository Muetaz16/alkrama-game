# The three Meshy vehicles made into game parts (owner, 10 Dec 2026: the 14.5 KPV technical, the ZU-23-2 technical, the
# BTR). Run:  blender -b -P Tools/blender/prep_vehicles.py -- <src dir> <out dir> [kpv|zu23|btr ...]
# In:  <src>/tech_kpv_raw.glb, tech_zu23_raw.glb, btr_raw.glb (Meshy: one fused mesh, one material, ~1.9 units long, the
#      front at -X)
# Out: <out>/<name>.glb  - objects: body, wheel_<i> (one per tyre, its origin on the axle), gun_yaw (origin on the turning
#      axis) and gun_cradle (origin on the trunnions, the barrel levelled onto the forward axis), door_L (origin on its front
#      hinge; technicals), glass panes (technicals)
#      <out>/<name>.json - what was measured: wheel centres and radii, pivots, muzzles, the cab and bed, the door, the glass
#      <out>/<name>_texmap.npz - per texel of the sheet: the part it belongs to and its place on the vehicle (for the paint)
# Frame (Blender, exported to Unity as +Z forward, +Y up, +X right): front -Y, up +Z, the vehicle's right -X; the tyres on
# z = 0, the middle of the body at x = y = 0. Lengths from the body without the gun (the BTR's barrel reaches past its bow).
import bpy, bmesh, sys, json, math, numpy as np
from mathutils import Vector, Matrix

CFG = {
    'kpv':  dict(src='tech_kpv_raw.glb',  L=5.30, ratio=1.0, cabspan=(-1.15, 0.78), axles=[-1.75, 1.37], wheel_x=0.55, glass='light', cab=(-1.05, 0.75, 1.05, 1.80),
                 door=(-0.98, -0.04, 0.62, 1.66), gun='kpv', target_tris=45000),
    'zu23': dict(src='tech_zu23_raw.glb', L=5.25, ratio=0.80, cabspan=(-1.20, 0.08), axles=[-1.95, 1.30], wheel_x=0.55, glass='dark',  cab=(-1.10, -0.02, 1.10, 2.00),
                 door=(-1.00, -0.05, 0.62, 1.85), gun='zu', target_tris=45000),
    'btr':  dict(src='btr_raw.glb',       L=7.60, ratio=0.235, axles=[-2.45, -1.05, 1.00, 2.40], wheel_x=0.80, glass=None, cab=None,
                 door=None, gun='btr', target_tris=55000),
}

def log(*a): print('[prep]', *a, flush=True)

def place(path, L):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=path)
    o = [o for o in bpy.data.objects if o.type == 'MESH'][0]
    o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4); o.parent = None
    o.data.transform(Matrix.Rotation(math.radians(90), 4, 'Z'))          # the front from -X to -Y
    V = vco(o); h = V[:, 2]; low = h < h.min() + 0.62 * (h.max() - h.min())
    s = L / (V[low, 1].max() - V[low, 1].min()); o.data.transform(Matrix.Scale(s, 4)); V *= s
    off = Vector((-(V[:, 0].max() + V[:, 0].min()) / 2, -(V[low, 1].max() + V[low, 1].min()) / 2, -V[:, 2].min()))
    o.data.transform(Matrix.Translation(off)); o.data.update(); o.name = 'body'
    for x in list(bpy.data.objects):
        if x != o: bpy.data.objects.remove(x)
    return o, s

def vco(o): return np.array([tuple(v.co) for v in o.data.vertices], dtype=np.float64)

def split(o, faces, name):
    """Faces (indices) of o moved into a new object."""
    if len(faces) == 0: return None
    bpy.ops.object.select_all(action='DESELECT'); bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT'); bpy.ops.object.mode_set(mode='OBJECT')
    sel = np.zeros(len(o.data.polygons), bool); sel[faces] = True
    o.data.polygons.foreach_set('select', sel); o.data.update()
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
    new = [x for x in bpy.context.selected_objects if x != o][0]; new.name = name; return new

def face_data(o):
    me = o.data; n = len(me.polygons)
    c = np.zeros(n * 3); me.polygons.foreach_get('center', c); c = c.reshape(-1, 3)
    nr = np.zeros(n * 3); me.polygons.foreach_get('normal', nr); nr = nr.reshape(-1, 3)
    V = vco(o); fv = [list(p.vertices) for p in me.polygons]
    lo = np.array([V[f].min(0) for f in fv]); hi = np.array([V[f].max(0) for f in fv])
    return c, nr, lo, hi, fv, V

def set_origin(o, p):
    p = Vector(p); o.data.transform(Matrix.Translation(-p)); o.location = p

# ---------------------------------------------------------------------------------------------------------- the wheels
def loose(o):
    """Each vertex's loose part, and each part's box."""
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    lab = -np.ones(len(bm.verts), int); n = 0
    for v in bm.verts:
        if lab[v.index] >= 0: continue
        st = [v]; lab[v.index] = n
        while st:
            x = st.pop()
            for e in x.link_edges:
                w = e.other_vert(x)
                if lab[w.index] < 0: lab[w.index] = n; st.append(w)
        n += 1
    V = vco(o); mn = np.full((n, 3), 1e9); mx = np.full((n, 3), -1e9)
    np.minimum.at(mn, lab, V); np.maximum.at(mx, lab, V)
    return lab, mn, mx

def fit_circle(y, z):
    """Least squares circle through points (y, z)."""
    A = np.stack([y, z, np.ones_like(y)], 1); b = -(y * y + z * z)
    D, E, F = np.linalg.lstsq(A, b, rcond=None)[0]; cy, cz = -D / 2, -E / 2
    return cy, cz, math.sqrt(max(cy * cy + cz * cz - F, 1e-9))

def wheels(o, cfg, out):
    V = vco(o); found = []
    for ay in cfg['axles']:
        for side in (-1, 1):
            # the tyre's lower edge in side view (nothing hangs below a tyre near its axle): per slice along the length,
            # the lowest point; a circle through those, refined on the points near it
            m = (V[:, 0] * side > cfg['wheel_x']) & (np.abs(V[:, 1] - ay) < 0.75) & (V[:, 2] < 0.45 * (0.8 if cfg['gun'] != 'btr' else 1.25))
            P = V[m]; bins = np.round(P[:, 1] / 0.02).astype(int); ys, zs = [], []
            for bb in np.unique(bins):
                q = P[bins == bb]; k = np.argmin(q[:, 2]); ys.append(q[k, 1]); zs.append(q[k, 2])
            ys, zs = np.array(ys), np.array(zs)
            cy, cz, r = fit_circle(ys, zs)
            for _ in range(3):          # keep the slices on the circle (a step, a mud flap or the chassis leave it)
                d = np.abs(np.hypot(ys - cy, zs - cz) - r); k = d < max(0.01, np.percentile(d, 60))
                cy, cz, r = fit_circle(ys[k], zs[k])
            # its width: the points of the tread and the outer sidewall (the ring near the rim of the circle, below the axle)
            Q = V[(V[:, 0] * side > cfg['wheel_x'] * 0.8)]; d = np.hypot(Q[:, 1] - cy, Q[:, 2] - cz)
            ring = Q[(d > r * 0.80) & (d < r * 1.01) & (Q[:, 2] < cz)]
            xs = np.abs(ring[:, 0]); xout = np.percentile(xs, 99.5); xin = np.percentile(xs, 1.0)
            found.append(dict(y=cy, z=cz, r=r, side=side, xin=xin, xout=xout))
    out_w = []
    for i, w in enumerate(found):
        c, nr, flo, fhi, fv, V = face_data(o)
        fd = np.array([np.max(np.hypot(V[f, 1] - w['y'], V[f, 2] - w['z'])) for f in fv])
        inside = (fd <= w['r'] * 1.01) & (c[:, 0] * w['side'] > 0) & (np.abs(flo[:, 0]) >= w['xin'] - 0.06) & (np.abs(fhi[:, 0]) <= w['xout'] + 0.005)
        ob = split(o, np.nonzero(inside)[0], f'wheel_{i}')
        xc = w['side'] * (w['xin'] + w['xout']) / 2
        set_origin(ob, (xc, w['y'], w['z']))
        out_w.append(dict(name=ob.name, centre=[xc, w['y'], w['z']], r=w['r'], width=w['xout'] - w['xin'], faces=int(inside.sum())))
        log(f"wheel {i}: centre ({xc:.3f}, {w['y']:.3f}, {w['z']:.3f}) r {w['r']:.3f} (lowest {w['z']-w['r']:+.3f}) width {w['xout']-w['xin']:.3f}, {int(inside.sum())} faces")
    out['wheels'] = out_w

# ------------------------------------------------------------------------------------------------- the gun and turret
# Regions on the face centres (the vehicle placed as above). Small loose pieces go whole to the region most of their faces
# fall in, so a bolt or a handle is not cut; the big fused shells are cut along the region's edge.
def ax(c): return np.abs(c[:, 0])
def inr(v, a, b): return (v >= a) & (v <= b)
REGIONS = {
    'kpv': dict(
        yaw=lambda c: (ax(c) < 0.45) & inr(c[:, 1], -0.2, 2.35) & (c[:, 2] > 1.93)
                      | (ax(c) < 0.40) & inr(c[:, 1], 1.65, 2.75) & inr(c[:, 2], 1.45, 2.10),
        cradle=lambda c: (c[:, 2] > 2.12) | (c[:, 1] < 1.25) | (c[:, 1] > 1.62) & (c[:, 2] > 1.99),
        axis=(0.0, 1.43), trunnion=(0.0, 1.45, 2.17), barrel=lambda c: (c[:, 1] < 1.0) & (c[:, 2] > 2.2) & (ax(c) < 0.1)),
    'zu23': dict(
        yaw=lambda c: (ax(c) < 1.08) & inr(c[:, 1], 0.12, 2.45) & (c[:, 2] > 1.56)
                      | (ax(c) < 0.40) & inr(c[:, 1], -1.4, 0.15) & (c[:, 2] > 2.12),
        cradle=lambda c: (c[:, 1] < 0.95) & (c[:, 2] > 1.98) | (c[:, 1] < 0.15),
        axis=(0.0, 1.40), trunnion=(0.0, 0.58, 2.22), barrel=lambda c: (c[:, 1] < 0.2) & (c[:, 2] > 2.25)),
    'btr': dict(
        yaw=lambda c: (ax(c) < 1.05) & inr(c[:, 1], -2.15, 0.10) & (c[:, 2] > 2.17)
                      | (ax(c) < 0.40) & (c[:, 1] < -2.0) & inr(c[:, 2], 2.15, 2.55),
        cradle=lambda c: (ax(c) < 0.40) & (c[:, 1] < -1.70) & inr(c[:, 2], 2.15, 2.55),
        trunnion=(0.0, -1.85, 2.33), barrel=lambda c: (c[:, 1] < -2.3) & (ax(c) < 0.15)),
}

def face_parts(o):
    """Each face's loose part."""
    lab, mn, mx = loose(o); fv0 = np.zeros(len(o.data.polygons), int)
    o.data.polygons.foreach_get('loop_start', fv0)
    lv = np.zeros(len(o.data.loops), int); o.data.loops.foreach_get('vertex_index', lv)
    return lab[lv[fv0]]

def assign(o, test, big=4000):
    c, nr, lo, hi, fv, V = face_data(o); fp = face_parts(o); t = test(c)
    cnt = np.bincount(fp); hit = np.bincount(fp, weights=t.astype(float), minlength=len(cnt))
    whole = cnt[fp] < big; maj = hit[fp] / cnt[fp] > 0.5
    return np.where(whole, maj, t)

def gun(o, k, out):
    R = REGIONS[k]
    yaw = split(o, np.nonzero(assign(o, R['yaw']))[0], 'gun_yaw')
    cr = split(yaw, np.nonzero(assign(yaw, R['cradle']))[0], 'gun_cradle')
    # the turning axis: the middle of the yaw part's foot (its lowest tenth)
    V = vco(yaw)
    if 'axis' in R:      # given (the KPV's seat hangs below its mount): the lowest point of the mount on that axis
        ax_ = R['axis']; near = np.hypot(V[:, 0] - ax_[0], V[:, 1] - ax_[1]) < 0.15; piv = (ax_[0], ax_[1], V[near, 2].min())
    else:
        zb = V[:, 2].min(); foot = V[V[:, 2] < zb + 0.10 * (V[:, 2].max() - zb)]
        piv = ((foot[:, 0].max() + foot[:, 0].min()) / 2, (foot[:, 1].max() + foot[:, 1].min()) / 2, zb)
    # the barrel's line, and the cradle turned on its trunnions until the barrel is level
    W = vco(cr); B = W[R['barrel'](W)]; m = B.mean(0); d = np.linalg.svd(B - m)[2][0]
    if d[1] > 0: d = -d
    elev = math.degrees(math.atan2(d[2], -d[1]))
    t = Vector(R['trunnion']); rot = Matrix.Translation(t) @ Matrix.Rotation(math.radians(elev), 4, 'X') @ Matrix.Translation(-t)
    cr.data.transform(rot); cr.data.update()
    W = vco(cr); B = W[R['barrel'](W)] if R['barrel'](W).any() else W
    tipy = B[:, 1].min(); tips = B[B[:, 1] < tipy + 0.03]
    if k == 'zu23':
        mz = [tips[tips[:, 0] * sd > 0] for sd in (-1, 1)]
        muz = [[float(q[:, 0].mean()), float(q[:, 1].min()), float(q[:, 2].mean())] for q in mz if len(q)]
    else:
        muz = [[float(tips[:, 0].mean()), float(tipy), float(tips[:, 2].mean())]]
    set_origin(yaw, piv); set_origin(cr, R['trunnion'])
    out['gun'] = dict(yaw_pivot=list(piv), trunnion=list(R['trunnion']), elevation_removed=elev, muzzles=muz,
                      yaw_faces=len(yaw.data.polygons), cradle_faces=len(cr.data.polygons))
    log(f"{k}: yaw pivot ({piv[0]:.3f},{piv[1]:.3f},{piv[2]:.3f}) faces {len(yaw.data.polygons)}; cradle faces {len(cr.data.polygons)};"
        f" barrel was {elev:+.1f} deg, levelled; muzzles {np.round(muz,3).tolist()}")
    return yaw, cr

# ----------------------------------------------------------------------------------------------- the door and the glass
# Frame: Blender +X is the vehicle's left (Unity -X), where the driver's door is. Rectangles are (y0, y1, z0, z1).
CAB = {
    'kpv': dict(door=(-1.02, -0.12, 0.58, 1.80), door_x=0.60, hinge_y=-1.02,
                # the glass is painted into the body's sheet: the panes are the bright, bluish faces inside each window
                glass={'windscreen': lambda c: inr(c[:, 1], -1.80, -0.85) & inr(c[:, 2], 1.30, 1.84) & (ax(c) < 0.84),
                       'window L': lambda c: (c[:, 0] > 0.55) & inr(c[:, 1], -0.98, -0.14) & inr(c[:, 2], 1.22, 1.80),
                       'window R': lambda c: (c[:, 0] < -0.55) & inr(c[:, 1], -0.98, -0.14) & inr(c[:, 2], 1.22, 1.80),
                       'window rear L': lambda c: (c[:, 0] > 0.55) & inr(c[:, 1], -0.10, 0.62) & inr(c[:, 2], 1.22, 1.80),
                       'window rear R': lambda c: (c[:, 0] < -0.55) & inr(c[:, 1], -0.10, 0.62) & inr(c[:, 2], 1.22, 1.80),
                       'rear window': lambda c: inr(c[:, 1], 0.55, 0.90) & inr(c[:, 2], 1.42, 1.88) & (ax(c) < 0.78)}),
    'zu23': dict(door=(-1.00, -0.13, 0.60, 1.98), door_x=0.62, hinge_y=-1.00,
                 # open frames: a pane is set in each opening; corners (along, z), its depth found on the frame around it
                 # the windscreen's rake read off the A-pillar in the side view (rays through it catch the dash and roof)
                 screen=[(-0.70, -1.160, 1.47), (0.70, -1.160, 1.47), (0.66, -0.935, 1.90), (-0.66, -0.935, 1.90)],
                 panes={
                        'window L': ('left', [(-0.93, 1.50), (-0.27, 1.50), (-0.27, 1.93), (-0.72, 1.93)], (0.70, 1.00)),
                        'window R': ('right', [(-0.93, 1.50), (-0.27, 1.50), (-0.27, 1.93), (-0.72, 1.93)], (-1.00, -0.70)),
                        'rear window': ('back', [(-0.60, 1.52), (0.60, 1.52), (0.60, 1.90), (-0.60, 1.90)], (-0.15, 0.25))}),
}

def texture_rgb(o):
    """The base colour sheet as an array, and each face's colour at its UV centre."""
    mat = o.data.materials[0]; img = None
    for n in mat.node_tree.nodes:
        if n.type == 'TEX_IMAGE' and any(l.to_socket.name == 'Base Color' for l in n.outputs[0].links): img = n.image
    w, h = img.size; px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(h, w, 4)
    uv = np.zeros(len(o.data.loops) * 2); o.data.uv_layers.active.data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
    ls = np.zeros(len(o.data.polygons), int); lt = np.zeros(len(o.data.polygons), int)
    o.data.polygons.foreach_get('loop_start', ls); o.data.polygons.foreach_get('loop_total', lt)
    fu = np.array([uv[a:a + b].mean(0) for a, b in zip(ls, lt)])
    xi = np.clip((fu[:, 0] % 1) * w, 0, w - 1).astype(int); yi = np.clip((fu[:, 1] % 1) * h, 0, h - 1).astype(int)
    return px[yi, xi, :3]

def glass_mat():
    m = bpy.data.materials.get('glass') or bpy.data.materials.new('glass')
    m.diffuse_color = (0.18, 0.22, 0.24, 0.55); return m

def pane_obj(name, P):
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(p) for p in P], [], [list(range(len(P)))]); me.update()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); ob.data.materials.append(glass_mat())
    return ob

def cab(o, k, out):
    C = CAB[k]; panes = {}
    if 'glass' in C:
        rgb = texture_rgb(o); lum = rgb.mean(1)
        for name, test in C['glass'].items():
            c, nr, lo, hi, fv, V = face_data(o)
            rgb = texture_rgb(o); lum = rgb.mean(1)
            g = test(c) & (lum > 0.22) & (rgb[:, 2] >= rgb[:, 0] * 0.97)
            ob = split(o, np.nonzero(g)[0], name)
            if ob: ob.data.materials.clear(); ob.data.materials.append(glass_mat()); panes[name] = ob
            log(f"{k} {name}: {int(g.sum())} faces")
    else:
        from mathutils.bvhtree import BVHTree
        bvh = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
        for name, (side, pts, rng) in C['panes'].items():
            # the frame's depth: rays from outside onto the frame all round the opening, a plane through the hits
            pts = np.array(pts, float); cen = pts.mean(0); hits = []
            for i in range(len(pts)):
                for t in np.linspace(0, 1, 8, endpoint=False):
                    q = pts[i] + (pts[(i + 1) % len(pts)] - pts[i]) * t; q = q + (q - cen) / np.linalg.norm(q - cen) * 0.07
                    if side in ('front', 'back'):
                        sy = -1 if side == 'front' else 1; h = bvh.ray_cast(Vector((q[0], sy * 4, q[1])), Vector((0, -sy, 0)))
                        dep = h[0].y if h[0] else None
                    else:
                        sx = 1 if side == 'left' else -1; h = bvh.ray_cast(Vector((sx * 3, q[0], q[1])), Vector((-sx, 0, 0)))
                        dep = h[0].x if h[0] else None
                    if dep is not None and rng[0] <= dep <= rng[1]: hits.append((q[0], q[1], dep))
            H = np.array(hits); A = np.c_[np.ones(len(H)), H[:, 0], H[:, 1]]
            coef = np.linalg.lstsq(A, H[:, 2], rcond=None)[0]
            for _ in range(2):      # drop the hits off the plane (a mirror, a hinge) and fit again
                r = np.abs(A @ coef - H[:, 2]); keep = r < max(0.01, np.percentile(r, 70)); coef = np.linalg.lstsq(A[keep], H[keep, 2], rcond=None)[0]
            inset = {'front': 0.015, 'back': -0.015, 'left': -0.012, 'right': 0.012}[side]
            P = []
            for u, z in pts:
                dep = coef[0] + coef[1] * u + coef[2] * z + inset
                P.append((u, dep, z) if side in ('front', 'back') else (dep, u, z))
            log(f"{k} {name}: {len(H)} frame hits")
            ob = pane_obj(name, P); panes[name] = ob
            log(f"{k} {name}: pane {np.round(P, 3).tolist()}")
        if 'screen' in C: panes['windscreen'] = pane_obj('windscreen', C['screen'])
    # the driver's door: the side's skin in its outline (the window in it goes with it). The skin is cut along the outline
    # first: the shell's big triangles would otherwise leave a ragged edge.
    y0, y1, z0, z1 = C['door']
    bm = bmesh.new(); bm.from_mesh(o.data)
    for co, no in (((0, y0, 0), (0, 1, 0)), ((0, y1, 0), (0, 1, 0)), ((0, 0, z0), (0, 0, 1))):
        geom = [f for f in bm.faces if f.calc_center_median().x > C['door_x'] - 0.05]
        geom = list({e for f in geom for e in f.edges}) + list({v for f in geom for v in f.verts}) + geom
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=co, plane_no=no)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(o.data); bm.free(); o.data.update()
    c, nr, lo, hi, fv, V = face_data(o)
    d = (c[:, 0] > C['door_x']) & inr(c[:, 1], y0, y1) & inr(c[:, 2], z0, z1) & (lo[:, 1] >= y0 - 0.01) & (hi[:, 1] <= y1 + 0.01)
    door = split(o, np.nonzero(d)[0], 'door_L')
    DV = vco(door); xo = DV[:, 0].max(); hinge = (float(np.percentile(DV[:, 0], 60)), y0, (z0 + z1) / 2)
    set_origin(door, hinge)
    if 'window L' in panes:
        bpy.context.view_layer.update(); w = panes['window L']; w.parent = door; w.matrix_parent_inverse = door.matrix_world.inverted()
    # the hole behind it, shown while it is open: a dark sheet just inside the skin
    xi = float(np.percentile(DV[:, 0], 10)) - 0.03
    hole = pane_obj('door_hole_L', [(xi, y0 + 0.02, z0 + 0.02), (xi, y1 - 0.02, z0 + 0.02), (xi, y1 - 0.02, z1 - 0.25), (xi, y0 + 0.02, z1 - 0.25)])
    hm = bpy.data.materials.new('cab_dark'); hm.diffuse_color = (0.02, 0.02, 0.02, 1); hole.data.materials.clear(); hole.data.materials.append(hm)
    out['door'] = dict(hinge=list(hinge), rect=[y0, y1, z0, z1], outer_x=float(xo), faces=len(door.data.polygons))
    out['glass'] = {n: dict(faces=len(p.data.polygons), centre=list(np.round(vco(p).mean(0), 3))) for n, p in panes.items()}
    log(f"{k} door: hinge {np.round(hinge, 3).tolist()} faces {len(door.data.polygons)}")

# ------------------------------------------------------------------------------- the crew's places and the other points
# Read off gridded close views of the prepared models (Blender frame, +X the vehicle's left). Parent: the part they move
# with. The muzzles come from the barrels themselves (gun()).
POINTS = {
    'kpv': {'gunner seat': ('gun_yaw', (0, 2.38, 1.75)), 'gunner eye': ('gun_cradle', (0, 2.40, 2.59)),
            'gunner hand L': ('gun_cradle', (0.07, 2.08, 2.10)), 'gunner hand R': ('gun_cradle', (-0.07, 2.08, 2.10)),
            'gunner foot L': ('gun_yaw', (0.12, 1.68, 1.63)), 'gunner foot R': ('gun_yaw', (-0.12, 1.68, 1.63)),
            'driver seat': ('body', (0.40, -0.30, 1.02)), 'driver hand L': ('body', (0.58, -0.72, 1.36)),
            'driver hand R': ('body', (0.22, -0.72, 1.36)), 'driver foot L': ('body', (0.50, -1.10, 0.76)),
            'driver foot R': ('body', (0.30, -1.12, 0.76))},
    'zu23': {'gunner seat': ('gun_yaw', (0, 2.24, 1.66)), 'gunner eye': ('gun_cradle', (0.45, 1.33, 2.84)),
             'gunner hand L': ('gun_yaw', (0.33, 1.80, 2.07)), 'gunner hand R': ('gun_yaw', (-0.33, 1.80, 2.07)),
             'gunner foot L': ('gun_yaw', (0.22, 1.90, 1.58)), 'gunner foot R': ('gun_yaw', (-0.22, 1.90, 1.58)),
             'driver seat': ('body', (0.40, -0.35, 1.10)), 'driver hand L': ('body', (0.58, -0.80, 1.45)),
             'driver hand R': ('body', (0.22, -0.80, 1.45)), 'driver foot L': ('body', (0.50, -1.15, 0.84)),
             'driver foot R': ('body', (0.30, -1.17, 0.84))},
    'btr': {'btr coax muzzle': ('gun_cradle', (-0.20, -2.30, 2.30)), 'btr sight': ('gun_yaw', (-0.35, -1.45, 2.78)),
            'btr door L': ('body', (1.95, -0.05, 0.0)), 'btr door R': ('body', (-1.95, -0.05, 0.0)),
            'btr exhaust': ('body', (-1.50, 2.60, 1.62))},
}

def empty(name, parent, p):
    e = bpy.data.objects.new(name, None); bpy.context.scene.collection.objects.link(e)
    bpy.context.view_layer.update(); e.parent = parent; e.matrix_parent_inverse = parent.matrix_world.inverted()
    e.location = Vector(p); e.empty_display_size = 0.05; return e

def slab(V, y0, y1, xin=0.55, zw=9.0):
    """The body's top and half width over a stretch of its length (the width below zw: the mirrors stand out above it)."""
    m = (V[:, 1] >= y0) & (V[:, 1] <= y1); q = V[m]; mid = q[np.abs(q[:, 0]) < xin]
    return float(np.percentile(mid[:, 2], 98)), float(np.percentile(np.abs(q[q[:, 2] < zw, 0]), 99)), float(np.percentile(q[:, 2], 2))

def finish(k, out, cfg):
    ob = {o.name: o for o in bpy.data.objects}
    body = ob['body']; yaw = ob.get('gun_yaw'); cr = ob.get('gun_cradle')
    bpy.context.view_layer.update()
    cr.parent = yaw; cr.matrix_parent_inverse = yaw.matrix_world.inverted()
    for o in list(bpy.data.objects):
        if o is not body and o.parent is None and o.type in ('MESH', 'EMPTY') and o is not yaw: o.parent = body; o.matrix_parent_inverse = body.matrix_world.inverted()
    yaw.parent = body; yaw.matrix_parent_inverse = body.matrix_world.inverted()
    for i, mz in enumerate(out['gun']['muzzles']): empty('muzzle' if k != 'zu23' else f'muzzle {"AB"[i]}', cr, mz)
    for n, (par, p) in POINTS[k].items(): empty(n, ob[par], p)
    # the boxes rounds meet (Blender frame; centre and size), measured off the body
    V = vco(body); out['bbox'] = [V.min(0).tolist(), V.max(0).tolist()]
    if k == 'btr':
        top, hw, bot = slab(V, -3.6, 3.6, 1.0)
        out['boxes'] = {'hull': [0, (V[:, 1].min() + V[:, 1].max()) / 2, (0.45 + top) / 2, 2 * hw, V[:, 1].max() - V[:, 1].min(), top - 0.45]}
        TV = vco(yaw) + np.array(yaw.matrix_world.translation)
        out['boxes']['turret'] = [0, float(np.median(TV[:, 1])), float((TV[:, 2].min() + np.percentile(TV[:, 2], 95)) / 2),
                                  float(np.percentile(TV[:, 0], 99) - np.percentile(TV[:, 0], 1)), float(np.percentile(TV[:, 1], 99) - np.percentile(TV[:, 1], 1)),
                                  float(np.percentile(TV[:, 2], 95) - TV[:, 2].min())]
        # where the "88" and the foreign flag were: the flank there, for the Libyan flag (a ray onto each side)
        from mathutils.bvhtree import BVHTree
        bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get()); out['flags'] = []
        for sx, nm in ((1, 'flag L'), (-1, 'flag R')):
            h = bvh.ray_cast(Vector((sx * 3.0, -1.80, 1.83)), Vector((-sx, 0, 0)))
            if h[0] is not None: out['flags'].append(dict(n=nm, at=list(h[0]), normal=list(h[1])))
        log('flags', out['flags'])
    else:
        C = cfg['cabspan']; front, rear = V[:, 1].min(), V[:, 1].max()
        b = {}
        t, hw, lo = slab(V, front + 0.25, C[0]); b['bonnet'] = [0, (front + C[0]) / 2, (0.45 + t) / 2, 2 * hw, C[0] - front, t - 0.45]
        roof = slab(V, C[0], C[1])[0]
        # the sill: the lowest edge of the side windows; the bed's floor: a ray down the middle of the bed
        sill = min(float((vco(ob[n]) + np.array(ob[n].matrix_world.translation))[:, 2].min()) for n in ('window L', 'window R') if n in ob)
        from mathutils.bvhtree import BVHTree
        bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
        hw = slab(V, C[0], C[1], zw=sill - 0.12)[1]
        b['cab'] = [0, (C[0] + C[1]) / 2, (0.45 + sill) / 2, 2 * hw, C[1] - C[0], sill - 0.45]
        b['roof'] = [0, (C[0] + 0.35 + C[1]) / 2, roof - 0.035, 2 * hw - 0.12, C[1] - C[0] - 0.35, 0.07]
        b['glasshouse'] = [0, (C[0] + C[1]) / 2 + 0.15, (sill + roof) / 2, 2 * hw - 0.2, C[1] - C[0] - 0.3, roof - sill]
        bed0, bed1 = C[1] + 0.05, rear - 0.12; hw = slab(V, bed0 + 0.2, bed1 - 0.2, 0.9, zw=sill - 0.12)[1]
        # the walls' top: the highest of the outer fifth of the bed's width at its tail; the floor: rays down either side of the middle at the
        # tail (the gun's base stands on the middle)
        q = V[(V[:, 1] > bed1 - 0.6) & (V[:, 1] < bed1 - 0.2) & (np.abs(V[:, 0]) > hw - 0.20)]; t = float(np.percentile(q[:, 2], 99.5))
        fls = [bvh.ray_cast(Vector((x, y, 3.0)), Vector((0, 0, -1)))[0] for x in (-0.5, 0.5) for y in np.linspace(bed1 - 0.45, bed1 - 0.2, 3)]
        fl = float(np.median([h.z for h in fls if h is not None]))
        b['bed floor'] = [0, (bed0 + bed1) / 2, fl - 0.06, 2 * hw, bed1 - bed0, 0.12]
        for sd, nm in ((1, 'bed wall L'), (-1, 'bed wall R')): b[nm] = [sd * (hw - 0.04), (bed0 + bed1) / 2, (fl + t) / 2, 0.08, bed1 - bed0, t - fl]
        b['tailgate'] = [0, bed1 - 0.04, (fl - 0.1 + t) / 2, 2 * hw, 0.08, t - fl + 0.1]
        b['bulkhead'] = [0, bed0 + 0.04, (fl + t) / 2, 2 * hw, 0.08, t - fl]
        out['boxes'] = b; out['bed_centre'] = [0, (bed0 + bed1) / 2, fl]; out['sill'] = sill; out['bed_floor'] = fl
    log(k, 'boxes', {n: np.round(v, 2).tolist() for n, v in out['boxes'].items()})

def decimate(k, ratio):
    if ratio >= 0.999: return
    for o in bpy.data.objects:
        if o.type != 'MESH' or o.name.startswith(('window', 'windscreen', 'rear window', 'door_hole')): continue
        m = o.modifiers.new('dec', 'DECIMATE'); m.decimate_type = 'COLLAPSE'; m.ratio = ratio; m.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier='dec')

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

def dump(k, dst):
    """Every triangle's UVs, its place on the vehicle (rest pose, Blender frame) and the part it belongs to (for the paint)."""
    UV, P, L, N = [], [], [], []; names = []
    dg = bpy.context.evaluated_depsgraph_get()
    for o in bpy.data.objects:
        if o.type != 'MESH': continue
        names.append(o.name); li = len(names) - 1; me = o.data; me.calc_loop_triangles(); mw = o.matrix_world
        uvl = me.uv_layers.active.data if me.uv_layers.active else None
        for t in me.loop_triangles:
            P.append([tuple(mw @ me.vertices[v].co) for v in t.vertices])
            UV.append([tuple(uvl[l].uv) if uvl else (0, 0) for l in t.loops]); L.append(li)
            N.append(tuple((mw.to_3x3() @ t.normal).normalized()))
    np.savez_compressed(f'{dst}/{k}_tris.npz', uv=np.array(UV, np.float32), pos=np.array(P, np.float32), part=np.array(L, np.int16),
                        normal=np.array(N, np.float32), names=np.array(names))

def export(k, dst):
    for o in bpy.data.objects: o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=f'{dst}/{k}.glb', export_format='GLB', use_selection=True, export_image_format='NONE',
                              export_materials='PLACEHOLDER', export_apply=True, export_yup=True, export_extras=False)

def unity(k, out, dst):
    """What the game reads, in Unity's frame (x right, y up, z forward): a Blender point (x, y, z) is (-x, z, -y)."""
    def P(v): return [round(-v[0], 4), round(v[2], 4), round(-v[1], 4)]
    def B(n, b): return {'n': n, 'c': P(b[:3]), 's': [round(b[3], 4), round(b[5], 4), round(b[4], 4)]}
    u = {'boxes': [B(n, b) for n, b in out['boxes'].items()],
         'wheels': [{'c': P(w['centre']), 'r': round(w['r'], 4)} for w in out['wheels']],
         'tris': out['tris_total']}
    if 'bed_centre' in out: u['bed'] = P(out['bed_centre'])
    u['clear'] = [B(n, out['boxes'][n]) for n in ('bonnet', 'cab', 'glasshouse', 'roof') if n in out['boxes']]
    u['flags'] = [{'n': f['n'], 'c': P(f['at']), 's': P(f['normal'])} for f in out.get('flags', [])]
    json.dump(u, open(f'{dst}/{k}.json', 'w'), indent=1)

if __name__ == '__main__':
    argv = sys.argv[sys.argv.index('--') + 1:]
    src, dst = argv[0], argv[1]; which = argv[2:] or list(CFG)
    for k in which:
        cfg = CFG[k]; out = {'name': k}
        o, s = place(src + '/' + cfg['src'], cfg['L']); out['scale'] = s
        log(k, 'scale', round(s, 4), 'tris', sum(len(p.vertices) - 2 for p in o.data.polygons))
        wheels(o, cfg, out)
        gun(o, k, out)
        if k in CAB: cab(o, k, out)
        decimate(k, cfg['ratio'])
        finish(k, out, cfg)
        out['tris'] = {o.name: tris(o) for o in bpy.data.objects if o.type == 'MESH'}; out['tris_total'] = sum(out['tris'].values())
        log(k, 'tris after', out['tris_total'])
        dump(k, dst); export(k, dst)
        json.dump(out, open(dst + f'/{k}_measured.json', 'w'), indent=1); unity(k, out, dst)
        bpy.ops.wm.save_as_mainfile(filepath=dst + f'/{k}_stage1.blend')
