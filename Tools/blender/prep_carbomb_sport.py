# The owner's second car bomb (Dec 2026): the dusty, rust-streaked sports coupe from Meshy ("سيارة رياضية مقربجة") made into
# a driveable game car beside the old saloon (GunFactory.Saloon, left as it is).
# Run:  blender -b -P Tools/blender/prep_carbomb_sport.py -- <raw glb> <out dir>
# In:  one fused Meshy mesh (888 K triangles, 1.9 units long, the front at -X, windows painted on, plates and a maker's badge)
# Out: <out>/carbomb_sport.glb  - objects: LOD0 (the body), wheel_FL/FR/RL/RR (each tyre and rim, its origin on its own
#                                 axle), Pane windscreen / window L / window R / rear window (the glass, cut out of the shell
#                                 along the painted windows), Inside (a dark cabin: the shell's inner face, floor, dashboard,
#                                 seats, steering wheel, and a dark liner in each wheel arch)
#      <out>/carbomb_sport_bake_*.png - base colour, normal, roughness, metallic baked from the raw mesh onto the body's and
#                                 the wheels' new UVs (one 2K sheet)
#      <out>/carbomb_sport_tris.npz   - each baked triangle's UVs, place and normal (for carbomb_sport_sheets.py)
#      <out>/carbomb_sport.json       - what was measured: size, triangles per part, wheels, glass, the driver's points
#      <out>/carbomb_sport_*.png      - renders of the result
# Frame (Blender; Unity: +Z forward, +Y up, +X right): the front at -Y, up +Z, the car's left +X (the driver's side: Libya
# drives on the right); the tyres' bottoms on z = 0, the middle at x = y = 0.
import bpy, bmesh, sys, os, json, math, time, numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import prep_street_pack as P

NAME = 'carbomb_sport'
L = 4.50                                     # its length, bumper to bumper (the coupe it shows: about 4.6 m)
TEX = 2048
T_BODY, T_WHEEL, T_PANE = 15500, 850, 220

def log(*a): print('[carbomb]', *a, flush=True)

def mesh_np(o):
    me = o.data; V = np.zeros(len(me.vertices) * 3); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3)
    lv = np.zeros(len(me.loops), int); me.loops.foreach_get('vertex_index', lv)
    ls = np.zeros(len(me.polygons), int); me.polygons.foreach_get('loop_start', ls)
    lt = np.zeros(len(me.polygons), int); me.polygons.foreach_get('loop_total', lt)
    assert (lt == 3).all(), 'triangles expected'
    F = np.stack([lv[ls], lv[ls + 1], lv[ls + 2]], 1)
    nr = np.zeros(len(me.polygons) * 3); me.polygons.foreach_get('normal', nr)
    return V, F, V[F].mean(1), nr.reshape(-1, 3), ls

def split(o, faces, name):
    if len(faces) == 0: return None
    bpy.ops.object.select_all(action='DESELECT'); bpy.context.view_layer.objects.active = o; o.select_set(True)
    sel = np.zeros(len(o.data.polygons), bool); sel[faces] = True
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT'); bpy.ops.object.mode_set(mode='OBJECT')
    o.data.polygons.foreach_set('select', sel); o.data.update()
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
    new = [x for x in bpy.context.selected_objects if x != o][0]; new.name = name; new.data.name = name; return new

def set_origin(o, p):
    p = Vector(p); o.data.transform(Matrix.Translation(-p)); o.location = p

def face_rgb(o, ls):
    me = o.data; mat = me.materials[0]; img = None
    for nd in mat.node_tree.nodes:
        if nd.type == 'TEX_IMAGE' and any(l.to_socket.name == 'Base Color' for l in nd.outputs[0].links): img = nd.image
    w, h = img.size; px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(h, w, 4)
    uv = np.zeros(len(me.loops) * 2); me.uv_layers.active.data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
    fu = (uv[ls] + uv[ls + 1] + uv[ls + 2]) / 3
    return px[np.clip((fu[:, 1] % 1) * h, 0, h - 1).astype(int), np.clip((fu[:, 0] % 1) * w, 0, w - 1).astype(int), :3]

def fit_circle(y, z):
    A = np.stack([y, z, np.ones_like(y)], 1); b = -(y * y + z * z)
    D, E, Fc = np.linalg.lstsq(A, b, rcond=None)[0]; cy, cz = -D / 2, -E / 2
    return cy, cz, math.sqrt(max(cy * cy + cz * cz - Fc, 1e-9))

def tri_area(V, F):
    return 0.5 * np.linalg.norm(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]), axis=1)

# ------------------------------------------------------------------------------------------------------------ the frame
def frame(hi):
    hi.data.transform(Matrix.Rotation(math.radians(90), 4, 'Z'))               # the front from -X to -Y
    V = P.vco(hi); s = L / np.ptp(V[:, 1]); hi.data.transform(Matrix.Scale(s, 4)); V *= s
    hi.data.transform(Matrix.Translation(Vector((-(V[:, 0].max() + V[:, 0].min()) / 2, -(V[:, 1].max() + V[:, 1].min()) / 2, -V[:, 2].min()))))
    hi.data.update(); return s

# ----------------------------------------------------------------------------------------------------------- the wheels
def wheels(hi, out):
    """Each tyre and rim cut out of the shell on its own circle (side view), its origin on its axle."""
    V = P.vco(hi)
    low = V[V[:, 2] < 0.02]; axles = [float(low[low[:, 1] < 0, 1].mean()), float(low[low[:, 1] > 0, 1].mean())]
    found = []
    for ai, ay in enumerate(axles):
        for side in (1, -1):                                                    # +X: the car's left
            # the axle over the middle of the tyre's own contact patch; the tyre's bottom on the ground. Then along the
            # tyre's lowest edge, d off the axle, its height is z = r - sqrt(r^2 - d^2): r = (z^2 + d^2) / 2z, from the
            # slices 10-24 cm off the axle (nearer, z is too small to read; further, the sill and the bumper's lip lie
            # lower than the tyre's edge - a free circle fit took them for a 70 cm wheel)
            cp = low[(low[:, 0] * side > 0) & (np.abs(low[:, 1] - ay) < 0.4)]; cy = float((cp[:, 1].min() + cp[:, 1].max()) / 2); z0 = float(cp[:, 2].min())
            m = (V[:, 0] * side > 0.45) & (np.abs(V[:, 1] - cy) < 0.26) & (V[:, 2] < 0.5)
            Q = V[m]; bins = np.round((Q[:, 1] - cy) / 0.01).astype(int); est = []
            for bb in np.unique(bins):
                q = Q[bins == bb]; k = np.argmin(q[:, 2]); d = abs(q[k, 1] - cy); z = q[k, 2] - z0
                if 0.10 <= d <= 0.24 and z > 0.008: est.append((z * z + d * d) / (2 * z))
            r = float(np.median(est)); cz = z0 + r
            R = V[(V[:, 0] * side > 0.40)]; d = np.hypot(R[:, 1] - cy, R[:, 2] - cz)
            ring = R[(d > r * 0.82) & (d < r * 1.01) & (R[:, 2] < cz)]
            xs = np.abs(ring[:, 0]); xout = float(np.percentile(xs, 99.7)); xin = float(np.percentile(xs, 0.5))
            found.append(dict(name=f"wheel_{'F' if ai == 0 else 'R'}{'L' if side > 0 else 'R'}", y=cy, z=cz, r=r, side=side, xin=xin, xout=xout))
    res = []
    for w in found:
        V, F, C, N, ls = mesh_np(hi)
        fd = np.hypot(V[F][:, :, 1] - w['y'], V[F][:, :, 2] - w['z']).max(1)
        xa = np.abs(V[F][:, :, 0])
        inside = (fd <= w['r'] * 1.012) & (C[:, 0] * w['side'] > 0) & (xa.min(1) >= w['xin'] - 0.10) & (xa.max(1) <= w['xout'] + 0.006)
        ob = split(hi, np.nonzero(inside)[0], w['name'])
        xc = w['side'] * (w['xin'] + w['xout']) / 2; set_origin(ob, (xc, w['y'], w['z']))
        w.update(x=xc, faces=int(inside.sum()))
        log(f"{w['name']}: centre ({xc:+.3f}, {w['y']:+.3f}, {w['z']:.3f}) r {w['r']:.3f} (bottom {w['z'] - w['r']:+.3f}) width {w['xout'] - w['xin']:.3f}, {w['faces']} faces")
        res.append(w)
    out['wheels'] = [dict(name=w['name'], centre=[round(w['x'], 4), round(w['y'], 4), round(w['z'], 4)], r=round(w['r'], 4),
                          width=round(w['xout'] - w['xin'], 4), faces=w['faces']) for w in res]
    out['axles'] = [round(a, 4) for a in axles]
    return res

# ------------------------------------------------------------------------------------------------------------ the glass
def glass(hi, out):
    """The windows: painted dark on the shell. Faces dark and grey above the beltline; joined into pieces (by place:
    Meshy cuts its shells along the UV islands); a piece kept if it is big and in the cabin's box (the mirrors' glass, the
    spoiler's dark edge and the bonnet vents are not windows); dirt specks on the glass taken in with it; each piece given
    to the pane its average normal faces."""
    V, F, C, N, ls = mesh_np(hi); rgb = face_rgb(hi, ls); lum = rgb.mean(1); sat = rgb.max(1) - rgb.min(1)
    key = np.round(V / 0.0008).astype(np.int64); _, vid = np.unique(key, axis=0, return_inverse=True); vid = vid.ravel()
    Fw = vid[F]; nv = vid.max() + 1
    g = (C[:, 2] > 0.80) & (lum < 0.40) & (sat < 0.20)
    zone = (C[:, 2] > 0.78) & (np.abs(C[:, 1]) < 1.75)
    for _ in range(5):                    # specks of dust on the glass: a face whose corners are mostly among glass joins it
        cnt = np.bincount(Fw.ravel(), minlength=nv).astype(float); gc = np.bincount(Fw[g].ravel(), minlength=nv).astype(float)
        frac = gc / np.maximum(cnt, 1); add = ~g & zone & (frac[Fw].min(1) >= 0.5); g |= add
        if not add.any(): break
    # pieces: union of glass faces sharing a (welded) corner
    idx = np.nonzero(g)[0]; parent = np.arange(nv)
    def find(a):
        r = a
        while parent[r] != r: r = parent[r]
        while parent[a] != r: parent[a], a = r, parent[a]
        return r
    for f in idx:
        a, b, c = (find(x) for x in Fw[f]); parent[b] = a; parent[c] = a
    comp = np.array([find(Fw[f, 0]) for f in idx]); A = tri_area(V, F)
    names = ['Pane windscreen', 'Pane rear window', 'Pane window L', 'Pane window R']
    keep = np.zeros(len(F), bool); dropped = 0
    for cid in np.unique(comp):
        fs = idx[comp == cid]; area = A[fs].sum(); cen = (C[fs] * A[fs, None]).sum(0) / area
        if area < 0.03 or abs(cen[1]) > 1.6 or cen[2] < 0.85: dropped += len(fs); continue
        keep[fs] = True
    # each face to the pane its own normal faces most (the windscreen and the side glass are one painted piece over the
    # A-pillar's dark seal), then each face to what most of the faces round it went to (a curved corner flips)
    lab = np.full(len(F), -1); kf = np.nonzero(keep)[0]
    lab[kf] = np.argmax(np.stack([-N[kf, 1], N[kf, 1], N[kf, 0], -N[kf, 0]], 1), 1)
    for _ in range(3):
        votes = np.zeros((nv, 4))
        for j in range(4):
            fj = kf[lab[kf] == j]; np.add.at(votes[:, j], Fw[fj].ravel(), A[fj].repeat(3))
        lab[kf] = np.argmax(votes[Fw[kf]].sum(1), 1)
    panes = {n: kf[lab[kf] == j].tolist() for j, n in enumerate(names)}
    obs = {}
    order = sorted(panes, key=lambda k: -len(panes[k]))
    # split one at a time: the indices are of the shell as it was, so each later pane is found again by its faces' centres
    cents = {k: C[np.array(v, int)] for k, v in panes.items() if v}
    for name in order:
        if name not in cents: continue
        V2, F2, C2, N2, _ = mesh_np(hi)
        kd = {tuple(np.round(c, 5)) for c in cents[name]}
        fs = [i for i, c in enumerate(np.round(C2, 5)) if tuple(c) in kd]
        ob = split(hi, np.array(fs, int), name); obs[name] = ob
        log(f"{name}: {len(fs)} faces")
    out['glass_dropped_faces'] = int(dropped)
    return obs

# ---------------------------------------------------------------------------------------------- the cabin and the arches
def box(bm, c, s, mat=0):
    r = bmesh.ops.create_cube(bm, size=1.0)
    for v in r['verts']: v.co = Vector((c[0] + v.co.x * s[0], c[1] + v.co.y * s[1], c[2] + v.co.z * s[2]))
    for f in {f for v in r['verts'] for f in v.link_faces}: f.material_index = mat

def torus(bm, c, rot, R, r, n, m, mat):
    vs = [[bm.verts.new(c + rot @ Vector(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b))))
           for b in [2 * math.pi * j / m for j in range(m)]] for a in [2 * math.pi * i / n for i in range(n)]]
    for i in range(n):
        for j in range(m):
            f = bm.faces.new((vs[i][j], vs[(i + 1) % n][j], vs[(i + 1) % n][(j + 1) % m], vs[i][(j + 1) % m])); f.material_index = mat

def cabin(body, panes, wl, out):
    """'Inside': what is seen through the glass. The shell's own faces round the cabin turned inside out and set in by
    2 cm (the doors' and the roof's inner face), a floor, the dashboard, two sport seats and a bench, the steering wheel,
    and in each wheel arch a dark liner over the tyre (the shell was open behind where the tyre was cut out)."""
    PV = np.concatenate([P.vco(o) + np.array(o.location) for o in panes.values()])
    ws = P.vco(panes['Pane windscreen']) + np.array(panes['Pane windscreen'].location) if 'Pane windscreen' in panes else PV
    rw = P.vco(panes['Pane rear window']) + np.array(panes['Pane rear window'].location) if 'Pane rear window' in panes else PV
    y_ws = float(np.percentile(ws[:, 1], 2))                                         # the windscreen's foot (its front edge)
    y_rw = float(np.percentile(rw[:, 1], 98))                                        # the rear window's foot (its back edge)
    side = [P.vco(panes[k]) for k in ('Pane window L', 'Pane window R') if k in panes]
    belt = float(np.percentile(np.concatenate(side)[:, 2], 3)) if side else 0.92
    BV = P.vco(body); roof = float(np.percentile(BV[np.abs(BV[:, 0]) < 0.3, 2], 99.5))
    half = float(np.percentile(np.abs(BV[(BV[:, 2] > 0.5) & (BV[:, 2] < belt) & (np.abs(BV[:, 1]) < 0.4), 0]), 97))
    log(f"cabin: windscreen foot y {y_ws:+.3f}, rear window foot y {y_rw:+.3f}, beltline {belt:.3f}, roof {roof:.3f}, half width {half:.3f}")
    # the shell's faces round the cabin, turned in
    V, F, C, N, _ = mesh_np(body)
    m = (C[:, 1] > y_ws - 0.10) & (C[:, 1] < y_rw + 0.10) & (C[:, 2] > 0.30) & (np.abs(C[:, 0]) > 0.05)
    shell = split_copy(body, np.nonzero(m)[0], 'Inside')
    bm = bmesh.new(); bm.from_mesh(shell.data)
    bmesh.ops.reverse_faces(bm, faces=bm.faces); bm.normal_update()
    for v in bm.verts: v.co += v.normal * 0.02                       # turned, its normals face into the cabin: 2 cm in
    bm.normal_update()
    for f in bm.faces: f.material_index = 0
    fl = 0.27; ih = half - 0.05; yf, yb = y_ws - 0.20, y_rw + 0.05
    box(bm, (0, (yf + yb) / 2, fl - 0.02), (ih * 2, yb - yf, 0.04))                                  # the floor
    box(bm, (0, (yf + yb) / 2 + 0.05, fl + 0.10), (0.24, (yb - yf) * 0.85, 0.20))                    # the tunnel
    # the dashboard and the bulkhead under it, as wide as the body is where they stand (the shell narrows at the
    # windscreen's foot: the cabin's own width put their ends through it, by the mirrors)
    def half_at(y0, y1, z0, z1):
        q = BV[(BV[:, 1] > y0) & (BV[:, 1] < y1) & (BV[:, 2] > z0) & (BV[:, 2] < z1)]
        if len(q) == 0: return ih
        zb = np.floor(q[:, 2] / 0.03).astype(int)               # the skin's side in each 3 cm of height; the narrowest
        return float(min(np.abs(q[zb == b, 0]).max() for b in np.unique(zb) if (zb == b).sum() > 3))
    hd = min(ih, half_at(y_ws, y_ws + 0.45, belt - 0.30, belt - 0.02) - 0.06)
    hb = min(ih, half_at(y_ws - 0.05, y_ws + 0.10, belt - 0.50, belt - 0.12) - 0.06)
    hd = max(hd, 0.5); hb = max(hb, 0.5)
    box(bm, (0, y_ws + 0.24, belt - 0.13), (hd * 2, 0.40, 0.22))                                     # the dashboard
    box(bm, (0, y_ws + 0.06, belt - 0.32), (hb * 2, 0.10, 0.34))                                     # the bulkhead
    log(f"dashboard half width {hd:.3f}, bulkhead {hb:.3f}")
    xs = 0.37; ys = y_ws + 1.02
    for sx in (1, -1):                                                                                # the two seats
        box(bm, (sx * xs, ys, fl + 0.05), (0.50, 0.52, 0.10), 1)
        bs = bmesh.ops.create_cube(bm, size=1.0)
        for v in bs['verts']:
            p = Vector((v.co.x * 0.50, v.co.y * 0.12, v.co.z * 0.62)); p.rotate(Matrix.Rotation(math.radians(-14), 3, 'X'))
            v.co = Vector((sx * xs, ys + 0.30, fl + 0.48)) + p
        for f in {f for v in bs['verts'] for f in v.link_faces}: f.material_index = 1
        box(bm, (sx * xs, ys + 0.36, fl + 0.86), (0.28, 0.10, 0.18), 1)                              # the head rest
    box(bm, (0, y_rw - 0.30, fl + 0.12), (ih * 1.7, 0.50, 0.16), 1)                                  # the rear bench
    box(bm, (0, y_rw - 0.08, fl + 0.40), (ih * 1.7, 0.14, 0.50), 1)
    box(bm, (0, y_rw + 0.05, belt - 0.06), (ih * 1.8, 0.45, 0.04))                                   # the parcel shelf
    # the steering wheel: a ring facing the driver, on its column
    wc = Vector((xs, y_ws + 0.52, belt - 0.05)); tilt = Matrix.Rotation(math.radians(-62), 3, 'X')
    torus(bm, wc, tilt, 0.17, 0.018, 20, 6, 1)
    box(bm, (xs, y_ws + 0.36, belt - 0.12), (0.07, 0.32, 0.07), 1)
    # the arches: half a drum over each tyre, open downwards, facing in
    for w in wl:
        x0, x1 = w['side'] * (w['xin'] - 0.08), w['side'] * (w['xout'] - 0.01); rr = w['r'] + 0.035; segs = 14
        a = [math.radians(-20 + 220 * i / segs) for i in range(segs + 1)]
        ro = [bm.verts.new((x0, w['y'] + rr * math.cos(t), w['z'] + rr * math.sin(t))) for t in a]
        ri = [bm.verts.new((x1, w['y'] + rr * math.cos(t), w['z'] + rr * math.sin(t))) for t in a]
        for i in range(segs):
            f = bm.faces.new((ro[i], ri[i], ri[i + 1], ro[i + 1]) if w['side'] > 0 else (ro[i], ro[i + 1], ri[i + 1], ri[i])); f.material_index = 0
        back = bm.verts.new((x0, w['y'], w['z']))                                                    # its inner wall
        for i in range(segs):
            f = bm.faces.new((back, ro[i + 1], ro[i]) if w['side'] > 0 else (back, ro[i], ro[i + 1])); f.material_index = 0
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(shell.data); bm.free(); shell.data.update()
    shell.data.materials.clear()
    for nm, col in (('cabin', (0.035, 0.034, 0.033, 1)), ('seat', (0.06, 0.055, 0.05, 1))):
        mm = bpy.data.materials.get(nm) or bpy.data.materials.new(nm); mm.diffuse_color = col; shell.data.materials.append(mm)
    # the driver's places (SeatedCrew.Place): his hips on the seat, his hands on the wheel's rim, his feet on the pedals
    rimL = wc + tilt @ Vector((0.16, 0.02, 0)); rimR = wc + tilt @ Vector((-0.16, 0.02, 0))
    out['driver'] = {
        'seat': [xs, ys + 0.06, fl + 0.12], 'hand L': list(rimL), 'hand R': list(rimR),
        'foot L': [xs + 0.10, y_ws - 0.12, fl + 0.06], 'foot R': [xs - 0.08, y_ws - 0.12, fl + 0.06]}
    out['driver'] = {k: [round(float(c), 4) for c in v] for k, v in out['driver'].items()}
    out['cabin'] = dict(windscreen_foot=round(y_ws, 4), rear_window_foot=round(y_rw, 4), belt=round(belt, 4), roof=round(roof, 4), half=round(half, 4))
    return shell

def split_copy(o, faces, name):
    c = P.copy(o, name + '_src'); ob = split(c, faces, name); bpy.data.objects.remove(c); return ob

# ---------------------------------------------------------------------------------------------------------------- run
def run(src, out_dir):
    t0 = time.time(); out = {}
    hi = P.load(src); out['raw_tris'] = P.tris(hi); s = frame(hi); out['scale'] = round(float(s), 5)
    V = P.vco(hi); out['size'] = [round(float(v), 3) for v in np.ptp(V, 0)]
    out['body_width'] = round(float(np.ptp(V[V[:, 2] < 0.8, 0])), 3)
    log('raw', out['raw_tris'], 'tris, framed', out['size'])
    # stage 1 on the raw mesh: the wheels and the glass out of the shell
    wl = wheels(hi, out)
    panes = glass(hi, out)
    hi.name = 'HIGH body'
    # stage 2: low meshes
    unit = L
    body = P.copy(hi, 'LOD0'); P.decimate(body, T_BODY, unit)
    lw = []
    for w in wl:
        src_w = bpy.data.objects[w['name']]; src_w.name = w['name'] + ' HIGH'; src_w.data.name = w['name'] + ' HIGH'
        c = P.copy(src_w, w['name']); c.location = src_w.location; P.decimate(c, T_WHEEL, unit); lw.append((c, src_w))
    for name, p in panes.items():
        P.decimate(p, T_PANE, unit)
        p.data.materials.clear(); gm = bpy.data.materials.get('glass') or bpy.data.materials.new('glass'); gm.diffuse_color = (0.2, 0.22, 0.23, 0.45); p.data.materials.append(gm)
    inside = cabin(body, panes, wl, out)
    # stage 3: one sheet for the body and the wheels, baked from the raw ones
    for o, i in [(body, 0)] + [(c, k + 1) for k, (c, _) in enumerate(lw)]:
        a = o.data.attributes.new('part', 'INT', 'FACE'); a.data.foreach_set('value', [i] * len(o.data.polygons))
        o.data.transform(Matrix.Translation(o.location)); o.location = (0, 0, 0)
    bpy.ops.object.select_all(action='DESELECT')
    for o in [body] + [c for c, _ in lw]: o.select_set(True)
    bpy.context.view_layer.objects.active = body; bpy.ops.object.join()
    P.activate(body); bpy.ops.object.shade_smooth()
    hib = P.copy(hi, 'HIGH bake')
    for _, sw in lw:
        sw.data.transform(Matrix.Translation(sw.location)); sw.location = (0, 0, 0)
    bpy.ops.object.select_all(action='DESELECT'); hib.select_set(True)
    for _, sw in lw: sw.select_set(True)
    bpy.context.view_layer.objects.active = hib; bpy.ops.object.join()
    uv_fill = P.new_uvs(body)
    VB = P.vco(body); size = (VB.max(0) - VB.min(0)).tolist()
    P.bake_images(hib, body, TEX, NAME, out_dir, size)
    bpy.data.objects.remove(hib); bpy.data.objects.remove(hi)
    P.dump(body, os.path.join(out_dir, NAME + '_tris.npz'))
    # the wheels split off again, each with its origin on its axle
    parts = np.zeros(len(body.data.polygons), int); body.data.attributes['part'].data.foreach_get('value', parts)
    for k, w in enumerate(wl):
        ob = split(body, np.nonzero(parts == k + 1)[0], w['name']); set_origin(ob, (w['x'], w['y'], w['z']))
        parts = np.zeros(len(body.data.polygons), int); body.data.attributes['part'].data.foreach_get('value', parts)
    body.name = 'LOD0'; body.data.name = 'LOD0'
    for o in bpy.data.objects:
        if o.type == 'MESH' and 'part' in o.data.attributes: o.data.attributes.remove(o.data.attributes['part'])
    out['tris'] = {o.name: P.tris(o) for o in bpy.data.objects if o.type == 'MESH'}
    out['tris_total'] = sum(out['tris'].values()); out['uv_fill'] = round(uv_fill, 3); out['tex'] = TEX
    log('triangles', out['tris'], 'total', out['tris_total'])
    for x in bpy.data.objects: x.select_set(x.type == 'MESH')
    bpy.ops.export_scene.gltf(filepath=os.path.join(out_dir, NAME + '.glb'), export_format='GLB', use_selection=True, export_image_format='NONE',
                              export_materials='PLACEHOLDER', export_apply=True, export_yup=True, export_extras=False)
    json.dump(out, open(os.path.join(out_dir, NAME + '.json'), 'w'), indent=1)
    log('done', f'{time.time() - t0:.0f} s')
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, NAME + '.blend'))

if __name__ == '__main__':
    a = sys.argv[sys.argv.index('--') + 1:]; os.makedirs(a[1], exist_ok=True); run(a[0], a[1])
