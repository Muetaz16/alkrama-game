# The owner's street animals (Meshy GLBs, Dec 2026: three cats and a Malinois, each one static mesh of 3.5 K to 3 M
# triangles, standing, ~1.9 units on its longest side, no skeleton, no move) made into game animals.
# Run:  blender -b -P Tools/blender/prep_street_animals.py -- <src dir> <out dir> [name ...]
# In:   <src>/<name>.glb   (ASCII copies: cat_a, cat_b, cat_c, dog_malinois)
# Out:  <out>/<name>.fbx            - the low mesh skinned to a quadruped skeleton, five takes: Idle_Sit, Idle_Look,
#                                     Walk_Trot, Startle, Panic_Run (30 fps, in place; the root bobs, never travels)
#       <out>/<name>_base.png, _normal.png - 1K sheets baked from the raw mesh onto the low one's new UVs
#       <out>/<name>.json           - measured: shoulder height, body length, triangles, each take's natural speed (m/s
#                                     the paws stand still at), the scale applied
#       <out>/<name>_<take>.png     - a render of each take at its telling frame, for the audit
# Frame (Blender; Unity +Z forward, +Y up): the nose at -Y, up +Z, the paws on z = 0, the body's middle at x = y = 0.
import bpy, bmesh, sys, os, json, math, time, numpy as np
from mathutils import Vector, Matrix, Quaternion
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from prep_street_pack import load, copy, weld, decimate, activate, tris, vco, gpu, new_uvs

def log(*a): print('[animals]', *a, flush=True)

# shoulder height (withers) and the body without the tail, from the owner's brief: a street cat 0.24-0.28 m at the
# shoulder and 0.42-0.48 m long, the dog 0.50-0.58 m and 0.78-0.88 m
CFG = {
    'cat_a':        dict(kind='cat', shoulder=0.255, lod0=4200, tex=1024),
    'cat_b':        dict(kind='cat', shoulder=0.265, lod0=4500, tex=1024),
    'cat_c':        dict(kind='cat', shoulder=0.250, head='-y', lod0=4500, tex=1024),
    'dog_malinois': dict(kind='dog', shoulder=0.540, shoulder_only=True, lod0=5000, tex=1024),
}
FPS = 30
RANGES = {'cat': ((0.24, 0.28), (0.42, 0.48)), 'dog': ((0.50, 0.58), (0.78, 0.88))}     # shoulder, nose to rump (m)
def nose_rump(V, m):
    hv = V[V[:, 2] > 0.55 * m['back']]; nose = float(hv[:, 1].min())
    ref = np.count_nonzero(np.abs(V[:, 1] - (m['frontY'] + m['hindY']) / 2) < 0.03 * m['span']); y = m['hindY']
    while y < V[:, 1].max():
        if np.count_nonzero((np.abs(V[:, 1] - y) < 0.03 * m['span']) & (V[:, 2] > 0.3 * m['back'])) < 0.18 * ref: break
        y += 0.01 * m['span']
    return float(y - nose)

# ---------------------------------------------------------------- measuring the raw animal
def coords(o):
    n = len(o.data.vertices); a = np.empty(n * 3, np.float64); o.data.vertices.foreach_get('co', a); return a.reshape(-1, 3)

def orient(o, head='auto'):
    """The long side along Y, the head at -Y, the paws on z = 0. The head is the end with the most of the mesh high up:
    a tail is a thin thing even when it stands as tall as the ears (cat_a's)."""
    V = coords(o); ext = V.max(0) - V.min(0)
    if ext[0] > ext[1]: o.data.transform(Matrix.Rotation(math.radians(90), 4, 'Z')); V = coords(o)
    lo, hi = V.min(0), V.max(0); L = hi[1] - lo[1]; H = hi[2] - lo[2]
    high = V[:, 2] > lo[2] + 0.55 * H
    a = np.count_nonzero(high & (V[:, 1] < lo[1] + 0.2 * L)); b = np.count_nonzero(high & (V[:, 1] > hi[1] - 0.2 * L))
    # (cat_c's tail curls up as tall as its ears and denser than its head: its head end is set by hand, as seen in its
    #  renders - a width test instead took the cats' hips for heads)
    if head == '-y': b = -1
    elif head == '+y': a = -1
    if b > a: o.data.transform(Matrix.Rotation(math.radians(180), 4, 'Z'))
    V = coords(o); lo, hi = V.min(0), V.max(0)
    o.data.transform(Matrix.Translation(Vector((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2])))); o.data.update()
    return a, b

def landmarks(V):
    """Where the legs stand and how high the back is: the paws are the points within 3 % of the height off the ground,
    split front and hind by the middle of the body; the back's height is the top of the body halfway between them."""
    H = V[:, 2].max(); g = V[V[:, 2] < 0.03 * H]
    ymid = (V[:, 1].min() + V[:, 1].max()) / 2
    fr = g[g[:, 1] < ymid]; hd = g[g[:, 1] >= ymid]
    frontY = float(np.median(fr[:, 1])); hindY = float(np.median(hd[:, 1]))
    mid = (frontY + hindY) / 2; span = hindY - frontY
    sl = V[np.abs(V[:, 1] - mid) < 0.05 * span]
    back = float(sl[:, 2].max()); belly = float(np.percentile(sl[:, 2], 2))
    return dict(H=float(H), frontY=frontY, hindY=hindY, back=back, belly=belly, span=float(span))

def body_length(V, m):
    """Chest to rump, the tail and head left out: the body's own band (between the belly and the back) from its first
    full slice ahead of the front legs to its last behind the hind ones."""
    band = V[(V[:, 2] > m['belly'] + 0.25 * (m['back'] - m['belly'])) & (V[:, 2] < m['back'] - 0.15 * (m['back'] - m['belly']))]
    ys = np.sort(band[:, 1]); step = m['span'] * 0.02; full = []
    ref = np.count_nonzero(np.abs(band[:, 1] - (m['frontY'] + m['hindY']) / 2) < step)
    y = m['frontY'] - 0.6 * m['span']
    while y < m['hindY'] + 0.6 * m['span']:
        if np.count_nonzero(np.abs(band[:, 1] - y) < step) > 0.35 * ref: full.append(y)
        y += step
    # the run of full slices that holds the middle
    if not full: return 0.0, m['frontY'], m['hindY']
    full = np.array(full); mid = (m['frontY'] + m['hindY']) / 2
    i = int(np.argmin(np.abs(full - mid))); a = b = i
    while a > 0 and full[a] - full[a - 1] < step * 1.6: a -= 1
    while b < len(full) - 1 and full[b + 1] - full[b] < step * 1.6: b += 1
    return float(full[b] - full[a]), float(full[a]), float(full[b])

# ---------------------------------------------------------------- the low mesh and its sheets
def drop_small(o, share=0.004):
    """Loose bits under 0.4 % of the faces (Meshy's whiskers and stray hairs come out as slivers after the collapse)."""
    bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table(); seen = set(); gone = []
    for f in bm.faces:
        if f.index in seen: continue
        isl = []; st = [f]; seen.add(f.index)
        while st:
            x = st.pop(); isl.append(x)
            for e in x.edges:
                for g2 in e.link_faces:
                    if g2.index not in seen: seen.add(g2.index); st.append(g2)
        if len(isl) < share * len(bm.faces): gone.extend(isl)
    bmesh.ops.delete(bm, geom=list(set(gone)), context='FACES'); bm.to_mesh(o.data); bm.free(); o.data.update(); return len(gone)

def bake(hi, lo, res, name, out, size):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; dev = gpu(); sc.cycles.device = 'GPU' if dev != 'CPU' else 'CPU'
    sc.cycles.samples = 4; sc.render.bake.use_selected_to_active = True
    ext = max(size) * 0.015; sc.render.bake.cage_extrusion = ext; sc.render.bake.max_ray_distance = ext * 2.5; sc.render.bake.margin = 8
    mat = bpy.data.materials.new('fur'); mat.use_nodes = True; lo.data.materials.clear(); lo.data.materials.append(mat)
    nt = mat.node_tree; node = nt.nodes.new('ShaderNodeTexImage'); nt.nodes.active = node; imgs = {}
    for kind, btype, cs, kw in (('base', 'DIFFUSE', 'sRGB', dict(pass_filter={'COLOR'})), ('normal', 'NORMAL', 'Non-Color', {})):
        img = bpy.data.images.new(f'{name}_{kind}', res, res, alpha=False); img.colorspace_settings.name = cs; node.image = img
        bpy.ops.object.select_all(action='DESELECT'); hi.select_set(True); lo.select_set(True); bpy.context.view_layer.objects.active = lo
        bpy.ops.object.bake(type=btype, **kw)
        img.filepath_raw = os.path.join(out, f'{name}_{kind}.png'); img.file_format = 'PNG'; img.save(); imgs[kind] = img
    nt.nodes.remove(node); b = next(n for n in nt.nodes if n.bl_idname == 'ShaderNodeBsdfPrincipled')
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = imgs['base']; nt.links.new(t.outputs[0], b.inputs['Base Color'])
    t2 = nt.nodes.new('ShaderNodeTexImage'); t2.image = imgs['normal']; nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(t2.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], b.inputs['Normal'])
    b.inputs['Roughness'].default_value = 0.88; b.inputs['Metallic'].default_value = 0.0
    log(name, f'baked on {dev}')

# ---------------------------------------------------------------- the skeleton
def trace_leg(V, paw, side, top, step, r):
    """A leg's middle line from the paw up: each band of the height, the middle of the points of this side within r of
    the line so far (a bent leg - cat_c is mid-stride - is followed where it goes)."""
    pts = [paw.copy()]; xy = paw[:2].copy(); z = paw[2]
    while z < top:
        z += step
        sel = V[(np.abs(V[:, 2] - z) < step * 0.6) & (V[:, 0] * side > -0.002) & (np.linalg.norm(V[:, :2] - xy, axis=1) < r)]
        if len(sel) < 3: pts.append(np.array([xy[0], xy[1], z])); continue
        c = sel.mean(0); xy = 0.6 * c[:2] + 0.4 * xy; pts.append(np.array([xy[0], xy[1], z]))
    return np.array(pts)

def at_height(line, z):
    i = int(np.clip(np.searchsorted(line[:, 2], z), 1, len(line) - 1)); a, b = line[i - 1], line[i]
    t = 0 if b[2] == a[2] else (z - a[2]) / (b[2] - a[2]); return a + (b - a) * np.clip(t, 0, 1)

def skeleton(lo, kind):
    V = vco(lo); m = landmarks(V); B = m['back']; H = m['H']
    halfw = float(np.percentile(np.abs(V[np.abs(V[:, 1] - (m['frontY'] + m['hindY']) / 2) < 0.1 * m['span'], 0]), 95))
    # the four paws: the ground points, by side and by front/hind
    g = V[V[:, 2] < 0.04 * B]; ymid = (m['frontY'] + m['hindY']) / 2; paws = {}
    for nm, s, f in (('FL', -1, True), ('FR', 1, True), ('HL', -1, False), ('HR', 1, False)):
        q = g[((g[:, 0] * s) > 0) & ((g[:, 1] < ymid) if f else (g[:, 1] >= ymid))]
        if len(q) < 3: q = g[(g[:, 1] < ymid) if f else (g[:, 1] >= ymid)]
        c = q.mean(0); c[2] = 0.0; tip = q[np.argmin(q[:, 1])].copy(); tip[2] = 0.005
        paws[nm] = (c, tip, s, f)
    def body_mid(y):
        sl = V[(np.abs(V[:, 1] - y) < 0.04 * m['span']) & (V[:, 2] > m['belly'])]
        return float(np.median(sl[:, 2])) if len(sl) else (m['belly'] + B) / 2
    # the tail: from where the body's slices thin behind the hind legs to its farthest point, in four
    ref = np.count_nonzero(np.abs(V[:, 1] - ymid) < 0.03 * m['span'])
    y = m['hindY']; ts = None
    while y < V[:, 1].max():
        n = np.count_nonzero((np.abs(V[:, 1] - y) < 0.03 * m['span']) & (V[:, 2] > 0.3 * B))
        if n < 0.18 * ref: ts = y; break
        y += 0.01 * m['span']
    ymax = float(V[:, 1].max())
    if ts is None or ts > ymax - 0.1 * (ymax - m['hindY']): ts = m['hindY'] + 0.6 * (ymax - m['hindY'])
    rootT = np.array([0.0, ts, body_mid(ts) + 0.15 * (B - m['belly'])])
    # (cat_c's tail stands straight up off its rump and curls forward over it: the tail is also what rises over the back
    #  behind the hind legs)
    # (and high up or on the middle line: cat_a's hind legs stand behind its tail's root and dragged the tail's bones down)
    tv = V[((V[:, 1] > ts) | ((V[:, 2] > B * 1.06) & (V[:, 1] > m['hindY']))) & ((V[:, 2] > 0.5 * B) | (np.abs(V[:, 0]) < 0.25 * halfw))]
    d = np.linalg.norm(tv - rootT, axis=1); dmax = np.percentile(d, 99.5)
    tail = [rootT]
    for k in range(1, 5):
        sel = tv[(d > dmax * (k - 0.5) / 4) & (d <= dmax * min(1.0, (k + 0.5) / 4))]
        tail.append(sel.mean(0) if len(sel) else tail[-1] + (tail[-1] - tail[-2] if len(tail) > 1 else np.array([0, 0.05, 0])))
    tail[-1] = tv[np.argmax(d)]
    # the head: the nose is the point farthest forward high up; the skull, the points near it
    hv = V[V[:, 2] > 0.55 * B]; nose = hv[np.argmin(hv[:, 1])]
    hl = (0.36 if kind == 'cat' else 0.44) * B
    near = V[np.linalg.norm(V - nose, axis=1) < 1.15 * hl]; hc = near.mean(0)
    headBase = hc + (hc - nose) * 0.85
    pelvis = np.array([0.0, m['hindY'], body_mid(m['hindY'])]); chest = np.array([0.0, m['frontY'], body_mid(m['frontY'])])
    neck0 = np.array([0.0, m['frontY'] - 0.06 * m['span'], body_mid(m['frontY']) + 0.25 * (B - m['belly'])])

    arm = bpy.data.armatures.new('Rig'); rig = bpy.data.objects.new('Rig', arm); bpy.context.scene.collection.objects.link(rig)
    activate(rig); bpy.ops.object.mode_set(mode='EDIT'); eb = arm.edit_bones
    def bone(name, h, t, parent=None, roll_to=(0, 0, 1)):
        b = eb.new(name); b.head = Vector(tuple(h)); b.tail = Vector(tuple(t))
        if (b.tail - b.head).length < 1e-4: b.tail = b.head + Vector((0, -0.01, 0))
        if parent: b.parent = eb[parent]; b.use_connect = False
        b.align_roll(Vector(roll_to)); return b
    L = m['span']
    bone('Root', (0, 0, 0), (0, -0.25 * L, 0))
    sp = [pelvis + (chest - pelvis) * t for t in (0, 0.33, 0.66, 1.0)]
    bone('Pelvis', sp[0], sp[1], 'Root'); bone('Spine1', sp[1], sp[2], 'Pelvis'); bone('Spine2', sp[2], sp[3], 'Spine1')
    bone('Chest', sp[3], neck0, 'Spine2'); bone('Neck', neck0, headBase, 'Chest'); bone('Head', headBase, nose, 'Neck')
    prev = 'Pelvis'
    for k in range(4):
        bone(f'Tail{k + 1}', tail[k], tail[k + 1], prev); prev = f'Tail{k + 1}'
    legs = {}
    for nm, (c, tip, s, f) in paws.items():
        line = trace_leg(V, c, s, 0.62 * B, 0.03 * B, (0.16 if kind == 'cat' else 0.13) * B)
        if f: zs = (0.78, 0.48, 0.14)          # shoulder, elbow, wrist
        else: zs = (0.80, 0.52, 0.27)          # hip, stifle, hock
        top = at_height(line, 0.6 * B); top = np.array([top[0] * 0.85, top[1], zs[0] * B])
        j1 = at_height(line, zs[1] * B); j2 = at_height(line, zs[2] * B)
        par = 'Chest' if f else 'Pelvis'
        bone(f'{nm}_Upper', top, j1, par, (0, -1, 0)); bone(f'{nm}_Lower', j1, j2, f'{nm}_Upper', (0, -1, 0))
        bone(f'{nm}_Paw', j2, tip, f'{nm}_Lower', (0, 0, 1))
        legs[nm] = dict(len=float(np.linalg.norm(top - j1) + np.linalg.norm(j1 - j2) + j2[2]), front=f, side=s)
    bpy.ops.object.mode_set(mode='OBJECT')
    return rig, m, legs, halfw

def weights(lo, rig, halfw, belly):
    """Each point to the bones nearest it (inverse fourth power of the distance to each bone's segment, the four
    nearest kept): a leg's bones never reach the other side of the body, the tail's never reach the legs, the head's
    never reach behind the neck. Blender's bone heat fails on Meshy's open shells; this never does."""
    V = vco(lo); bones = [b for b in rig.data.bones if b.name != 'Root']
    H = np.array([tuple(b.head_local) for b in bones]); T = np.array([tuple(b.tail_local) for b in bones])
    seg = T - H; ll = np.maximum((seg ** 2).sum(1), 1e-10)
    t = np.clip(((V[:, None, :] - H[None]) * seg[None]).sum(2) / ll[None], 0, 1)
    D = np.linalg.norm(V[:, None, :] - (H[None] + t[..., None] * seg[None]), axis=2) + 1e-4
    for j, b in enumerate(bones):
        n = b.name
        if n[:2] in ('FL', 'FR', 'HL', 'HR'):
            s = -1 if n[1] == 'L' else 1
            D[(V[:, 0] * s) < -0.15 * halfw, j] = 1e3
    # the tail and the rest kept apart by the nearest bone (a tail hanging by the hind legs, hind legs standing behind the
    # tail's root: every rule by height or by side failed one of the four): a point nearest a tail bone moves with the tail
    # alone (Tail1's may share with the pelvis), a point nearest any other bone never with the tail (the pelvis's own, at
    # the tail's root, may share with Tail1 - the rump's skin softly into the tail)
    names = [b.name for b in bones]; tail = np.array([x.startswith('Tail') for x in names]); ip = names.index('Pelvis'); it1 = names.index('Tail1')
    nb = np.argmin(D, axis=1); nt = tail[nb]
    keep1 = (nb == it1)
    D[np.ix_(nt & ~keep1, ~tail)] = 1e3
    D[np.ix_(nt & keep1, ~tail & (np.arange(len(names)) != ip))] = 1e3
    D[np.ix_(~nt & (nb != ip), tail)] = 1e3
    D[np.ix_(~nt & (nb == ip), tail & (np.arange(len(names)) != it1))] = 1e3
    W = 1.0 / D ** 4; idx = np.argsort(-W, axis=1)[:, :4]
    for b in bones: lo.vertex_groups.new(name=b.name)
    for i in range(len(V)):
        w = W[i, idx[i]]; w = w / w.sum()
        for k in range(4):
            if w[k] > 0.01: lo.vertex_groups[bones[idx[i, k]].name].add([i], float(w[k]), 'REPLACE')
    md = lo.modifiers.new('Armature', 'ARMATURE'); md.object = rig; lo.parent = rig

# ---------------------------------------------------------------- the takes
# Every rotation is given about the armature's own axes (X across the body, Y along it toward the tail, Z up) and turned
# into the bone's rest frame: R(bone) = rest^-1 * R(axis) * rest - so a "swing the leg forward 20 deg" means the same on
# every bone however Blender rolled it. A swing forward (the paw toward -Y) is a negative turn about +X.
def qx(d): return Quaternion((1, 0, 0), math.radians(d))
def qy(d): return Quaternion((0, 1, 0), math.radians(d))
def qz(d): return Quaternion((0, 0, 1), math.radians(d))

class Take:
    def __init__(self, rig, name, frames, loop):
        self.rig = rig; self.name = name; self.n = frames; self.loop = loop
        self.act = bpy.data.actions.new(name); rig.animation_data_create(); rig.animation_data.action = self.act
    def pose(self, f, rots, root=(0, 0, 0)):
        pb = self.rig.pose.bones
        for b in pb: b.rotation_mode = 'QUATERNION'; b.rotation_quaternion = Quaternion(); b.location = Vector()
        for n, q in rots.items():
            rest = self.rig.data.bones[n].matrix_local.to_quaternion()
            pb[n].rotation_quaternion = rest.inverted() @ q @ rest
        # the root lies along -Y, Z up: its local (x, y, z) is (across, forward, up)... in the bone's frame
        rest = self.rig.data.bones['Root'].matrix_local.to_quaternion()
        pb['Root'].location = rest.inverted() @ Vector(root)
        for b in pb:
            b.keyframe_insert('rotation_quaternion', frame=f);
            if b.name == 'Root': b.keyframe_insert('location', frame=f)
    def done(self):
        tr = self.rig.animation_data.nla_tracks.new(); tr.name = self.name
        st = tr.strips.new(self.name, 1, self.act); st.name = self.name
        self.rig.animation_data.action = None

def lift_tail(rig, to_dir, share):
    """The turn that brings the tail from its rest line toward a direction (armature axes), spread on its four bones."""
    a = Vector(tuple(rig.data.bones['Tail1'].head_local)); b = Vector(tuple(rig.data.bones['Tail4'].tail_local))
    q = (b - a).normalized().rotation_difference(Vector(to_dir).normalized())
    ang = q.angle * share; ax = q.axis
    return {f'Tail{k + 1}': Quaternion(ax, ang * w) for k, w in enumerate((0.55, 0.2, 0.15, 0.1))}

def leg_swing(ph, duty, amp, lift, front):
    """One leg's turn at phase ph (0..1): on the ground from +amp (forward) to -amp in a straight line under the hip (the
    paw stands still while the body passes over it), then up and forward with the joints folded."""
    if ph < duty:
        u = ph / duty; s = math.sin(math.radians(amp)) * (1 - 2 * u); up = math.degrees(math.asin(max(-1, min(1, s))))
        return -up, 0.0, 0.0
    u = (ph - duty) / (1 - duty); e = 0.5 - 0.5 * math.cos(math.pi * u)
    up = -amp + 2 * amp * e; fold = lift * math.sin(math.pi * u)
    return -up, fold, fold

def legs_pose(t, T, duty, amp, lift, phase, legs, extra=None):
    r = {}
    for nm, p in phase.items():
        ph = ((t / T) + p) % 1.0; sw, f1, f2 = leg_swing(ph, duty, amp, lift, legs[nm]['front'])
        if legs[nm]['front']:
            r[f'{nm}_Upper'] = qx(sw - 0.3 * f1); r[f'{nm}_Lower'] = qx(0.2 * f1); r[f'{nm}_Paw'] = qx(1.1 * f2)
        else:
            r[f'{nm}_Upper'] = qx(sw - 0.5 * f1); r[f'{nm}_Lower'] = qx(1.0 * f1); r[f'{nm}_Paw'] = qx(-0.9 * f2)
    return r

def nat_speed(legs, duty, amp, T):
    L = np.mean([v['len'] for v in legs.values()])
    return 2 * L * math.sin(math.radians(amp)) / (duty * T)

def takes(rig, m, legs, kind):
    B = m['back']; spans = {}
    cat = kind == 'cat'
    # --- Walk_Trot: a cat walks (lateral sequence, a leg every quarter), the dog trots (diagonal pairs)
    if cat: T, duty, amp, lift = 0.70, 0.62, 24.0, 36.0; phase = {'HL': 0.0, 'FL': 0.75, 'HR': 0.5, 'FR': 0.25}
    else:   T, duty, amp, lift = 0.56, 0.52, 21.0, 38.0; phase = {'FL': 0.0, 'HR': 0.0, 'FR': 0.5, 'HL': 0.5}
    n = int(round(T * FPS)); tk = Take(rig, 'Walk_Trot', n, True)
    for f in range(n + 1):
        t = f / FPS; w = 2 * math.pi * t / T
        r = legs_pose(t, T, duty, amp, lift, phase, legs)
        r['Spine1'] = qz(2.5 * math.sin(w)); r['Chest'] = qz(-2.5 * math.sin(w))
        r['Neck'] = qx(2.0 * math.sin(2 * w)); r['Head'] = qx(-2.0 * math.sin(2 * w)) @ qz(-1.5 * math.sin(w))
        r.update({k: q @ qz(7 * math.sin(w + 0.6 * i)) for i, (k, q) in enumerate(lift_tail(rig, (0, 1, 0.55) if cat else (0, 1, -0.25), 0.35 if cat else 0.25).items())})
        tk.pose(f + 1, r, (0, 0, 0.012 * B * math.cos(2 * w)))
    tk.done(); spans['Walk_Trot'] = dict(frames=n, loop=True, speed=round(nat_speed(legs, duty, amp, T), 3))
    # --- Panic_Run: a rotary gallop, the back gathering and stretching, the tail out behind
    # (the owner's speeds, a cat 6.5-8 m/s and the dog 7.5-9: a sprint's paw is down a fifth of the stride - the body flies
    #  the rest - so the paws stand still at 5-8 m/s and Unity plays the take a little faster, never sliding)
    if cat: T, duty, amp, lift = 0.30, 0.20, 45.0, 75.0
    else:   T, duty, amp, lift = 0.40, 0.22, 42.0, 66.0
    phase = {'HL': 0.0, 'HR': 0.07, 'FL': 0.5, 'FR': 0.58}
    n = int(round(T * FPS * 2)); Tf = n / FPS / 2      # two strides a loop (a whole number of frames)
    tk = Take(rig, 'Panic_Run', n, True)
    for f in range(n + 1):
        t = f / FPS; w = 2 * math.pi * t / Tf
        r = legs_pose(t, Tf, duty, amp, lift, phase, legs)
        flex = math.sin(w + 0.4)          # + gathered (the back up, hind paws under), - stretched
        r['Pelvis'] = qx(9 * flex); r['Spine1'] = qx(-7 * flex); r['Spine2'] = qx(-5 * flex); r['Chest'] = qx(6 * flex)
        r['Neck'] = qx(-6 * math.sin(w)); r['Head'] = qx(5 * math.sin(w) + 6)
        r.update(lift_tail(rig, (0, 1, 0.05), 0.85))
        tk.pose(f + 1, r, (0, 0, 0.07 * B * max(0.0, math.sin(w - 0.6)) - 0.03 * B))
    tk.done(); spans['Panic_Run'] = dict(frames=n, loop=True, speed=round(nat_speed(legs, duty, amp, Tf), 3))
    # --- Idle_Look: standing, the head turned one way and the other, the tail swaying, a breath
    n = 4 * FPS; tk = Take(rig, 'Idle_Look', n, True)
    def ease(x): x = max(0.0, min(1.0, x)); return x * x * (3 - 2 * x)
    for f in range(n + 1):
        t = f / FPS
        yaw = 28 * (ease((t - 0.4) / 0.5) - ease((t - 1.6) / 0.5)) - 22 * (ease((t - 2.2) / 0.5) - ease((t - 3.3) / 0.5))
        br = math.sin(2 * math.pi * t / 2.0)
        r = {'Neck': qz(yaw * 0.45) @ qx(-3 * ease((t - 0.4) / 0.5)), 'Head': qz(yaw * 0.55) @ qy(4 * math.sin(2 * math.pi * t / 4)),
             'Spine2': qx(0.8 * br), 'Chest': qx(-0.8 * br)}
        r.update({k: q @ qz(10 * math.sin(2 * math.pi * t / 4 + 0.7 * i)) for i, (k, q) in enumerate(lift_tail(rig, (0, 1, 0.8) if cat else (0, 0.6, -1), 0.3).items())})
        tk.pose(f + 1, r)
    tk.done(); spans['Idle_Look'] = dict(frames=n, loop=True, speed=0.0)
    # --- Idle_Sit: the haunches down, the front legs straight under the chest, the head level, the tail round the paws
    Lh = legs['HL']['len']; Lf = legs['FL']['len']
    hip = Vector(tuple(rig.data.bones['Pelvis'].head_local)); sh = Vector(tuple(rig.data.bones['Chest'].head_local))
    D = (sh - hip).length; zr = 0.30 * B
    phi = math.degrees(math.asin(max(0.0, min(math.sin(math.radians(35)), (Lf * 0.98 + 0.06 * B - zr) / D))))
    # turning the whole body up about the hip, then down so the hip is zr off the ground and the front paws where they stood
    Rp = qx(-phi); sh2 = hip + (Rp @ (sh - hip))
    drop = Vector((0, sh.y - sh2.y, zr - hip.z))
    n = 4 * FPS; tk = Take(rig, 'Idle_Sit', n, True)
    for f in range(n + 1):
        t = f / FPS; br = math.sin(2 * math.pi * t / 2.4); look = 14 * math.sin(2 * math.pi * t / 4)
        r = {'Pelvis': Rp, 'Spine1': qx(1.0 * br),
             'FL_Upper': qx(phi), 'FR_Upper': qx(phi), 'FL_Paw': qx(-4), 'FR_Paw': qx(-4),
             'HL_Upper': qx(-(80 - phi)), 'HR_Upper': qx(-(80 - phi)), 'HL_Lower': qx(135), 'HR_Lower': qx(135), 'HL_Paw': qx(-62), 'HR_Paw': qx(-62),
             'Neck': qx(phi * 0.55) @ qz(look * 0.4), 'Head': qx(phi * 0.35) @ qz(look * 0.6)}
        r.update({f'Tail{i + 1}': qz(6 * math.sin(2 * math.pi * t / 4 + i)) for i in range(4)})          # (laid on the ground it dragged the rump into a fan: it sways where it is)
        tk.pose(f + 1, r, tuple(drop))
    tk.done(); spans['Idle_Sit'] = dict(frames=n, loop=True, speed=0.0, pitch=round(phi, 1))
    # --- Startle: a 0.33 s jump - crouched, up with the back arched and the tail up, down ready to run
    n = 10; tk = Take(rig, 'Startle', n, False)
    keys = [(0, 0.0, 0.0, 0.0), (3, -1.0, 0.0, 0.0), (6, 0.2, 1.0, 1.0), (10, -0.45, 0.3, 0.2)]     # frame, crouch(-)/up(+), arch, tail
    for f in range(n + 1):
        i = max(k for k in range(len(keys)) if keys[k][0] <= f); j = min(i + 1, len(keys) - 1)
        u = 0 if keys[j][0] == keys[i][0] else ease((f - keys[i][0]) / (keys[j][0] - keys[i][0]))
        c, a, tl = [keys[i][k] + (keys[j][k] - keys[i][k]) * u for k in (1, 2, 3)]
        bend = max(0.0, -c)
        r = {'Spine1': qx(-14 * a), 'Spine2': qx(-4 * a), 'Chest': qx(12 * a), 'Neck': qx(10 * a - 8 * bend), 'Head': qx(-8 * a + 10 * bend)}
        for nm in legs:
            fr = legs[nm]['front']
            r[f'{nm}_Upper'] = qx((-18 if fr else -28) * bend + (6 if fr else -6) * max(0, c))
            r[f'{nm}_Lower'] = qx((22 if fr else 48) * bend); r[f'{nm}_Paw'] = qx((-6 if fr else -24) * bend)
        r.update(lift_tail(rig, (0, 0.25, 1), 0.9 * tl))
        tk.pose(f + 1, r, (0, 0, (0.16 * max(0, c) - 0.14 * bend) * B))
    tk.done(); spans['Startle'] = dict(frames=n, loop=False, speed=0.0)
    return spans

# ---------------------------------------------------------------- the audit renders
def render_takes(rig, lo, name, out, spans, m):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x = 640; sc.render.resolution_y = 420; sc.render.fps = FPS
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0.62, 0.66, 0.72, 1)
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 3.5; sun.rotation_euler = (math.radians(50), 0, math.radians(35)); sc.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=6 * m['back'] + 2); pl = bpy.context.active_object; pl.name = 'ground'
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    r = float(max(vco(lo)[:, 1].max() - vco(lo)[:, 1].min(), 0.3)) * 1.7
    cam.location = Vector((r * 1.35, -r * 0.6, m['back'] * 1.1)); cam.rotation_euler = (Vector((0, 0, m['back'] * 0.62)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    for tr in rig.animation_data.nla_tracks: tr.mute = True
    for tr in rig.animation_data.nla_tracks:
        tr.mute = False; s = spans[tr.name]
        frames = {'Walk_Trot': [1, 1 + s['frames'] // 4], 'Panic_Run': [1, 1 + s['frames'] // 4, 1 + s['frames'] // 2], 'Idle_Look': [30], 'Idle_Sit': [30], 'Startle': [4, 7]}[tr.name]
        for k, f in enumerate(frames):
            sc.frame_set(f); sc.render.filepath = os.path.join(out, f'{name}_{tr.name}_{k}.png'); bpy.ops.render.render(write_still=True)
        tr.mute = True
    bpy.data.objects.remove(pl)

# ---------------------------------------------------------------- the run
def run(name, src, out):
    t0 = time.time(); cfg = CFG[name]
    hi = load(os.path.join(src, name + '.glb')); raw = tris(hi)
    a, b = orient(hi, cfg.get('head', 'auto')); Vh = coords(hi); m0 = landmarks(Vh)
    # the size: the shoulder height and the nose-to-rump length both within the owner's ranges if the animal's own
    # proportions allow it (Meshy's cats are short in the body for their legs: the length range wins its lower end)
    r = nose_rump(Vh, m0) / m0['back']; (a0, b0), (c0, d0) = RANGES[cfg['kind']]
    lo_s, hi_s = max(a0, c0 / r), min(b0, d0 / r)
    want = (lo_s + hi_s) / 2 if lo_s <= hi_s else (b0 if c0 / r > b0 else a0)
    if cfg.get('shoulder_only'): want = cfg['shoulder']          # (the dog: its nose-to-rump counts the head the brief's length leaves out)
    s = want / m0['back']; hi.data.transform(Matrix.Scale(s, 4)); hi.data.update()
    Vh = coords(hi); m = landmarks(Vh); blen, chestY, rumpY = body_length(Vh, m); nr = nose_rump(Vh, m)
    log(name, f'raw {raw} tris; head end {a} vs {b} high points; scaled x{s:.4f}: shoulder {m["back"]:.3f} m, nose to rump {nr:.3f} m, legs {m["frontY"]:.3f} / {m["hindY"]:.3f}')
    lo = copy(hi, 'LOD0'); unit = float((Vh.max(0) - Vh.min(0)).max())
    weld(lo, unit * 0.0004)          # (Meshy cuts the mesh along every UV island: unwelded, each island is a 'loose bit')
    decimate(lo, cfg['lod0'], unit); weld(lo, unit * 0.0004); dropped = drop_small(lo)
    for p in lo.data.polygons: p.use_smooth = True
    uv = new_uvs(lo); V = vco(lo); size = (V.max(0) - V.min(0)).tolist()
    bake(hi, lo, cfg['tex'], name, out, size)
    bpy.data.objects.remove(hi)
    rig, m2, legs, halfw = skeleton(lo, cfg['kind'])
    weights(lo, rig, halfw, m2['belly'])
    spans = takes(rig, m2, legs, cfg['kind'])
    info = dict(name=name, kind=cfg['kind'], raw_tris=raw, tris=tris(lo), scale=round(s, 5), shoulder=round(m2['back'], 3), nose_rump=round(nr, 3),
                size=[round(v, 3) for v in size], legs={k: round(v['len'], 3) for k, v in legs.items()}, dropped=dropped, uv_fill=round(uv, 3), takes=spans,
                bones=len(rig.data.bones))
    # every take a strip of its own: the FBX gets one take each (Unity: one clip each)
    for o in bpy.data.objects: o.select_set(o in (rig, lo))
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=os.path.join(out, name + '.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                             add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=True,
                             bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0,
                             armature_nodetype='NULL', primary_bone_axis='Y', secondary_bone_axis='X', mesh_smooth_type='FACE',
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP', embed_textures=False)
    json.dump(info, open(os.path.join(out, name + '.json'), 'w'), indent=1)
    log(name, info, f'{time.time() - t0:.0f} s')
    try: render_takes(rig, lo, name, out, spans, m2)
    except Exception as e:
        import traceback; log(name, 'render failed', e); traceback.print_exc()

if __name__ == '__main__':
    a = sys.argv[sys.argv.index('--') + 1:]; src, out = a[0], a[1]; os.makedirs(out, exist_ok=True)
    for n in (a[2:] or list(CFG)):
        try: run(n, src, out)
        except Exception as e:
            import traceback; log(n, 'FAILED', e); traceback.print_exc()
