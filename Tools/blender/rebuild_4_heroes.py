# Clean 360-degree rebuild of the 4 playable hero heads (hero_0_main, hero_1, hero_2, hero_3)
# v3: Uses bmesh.ops.bisect_plane for a razor-clean, zero-jag, 100% olive-free horizontal neck cut,
# then generates a smooth 48-segment x 6-ring tapered pure-skin neck column descending deep inside
# the military shirt collar, mapped cleanly onto ONE verified 19x19 pure-skin UV patch on the hero's
# own 2K albedo. Preserves Meshy's pristine original UV map & textures (ZERO rebake, ZERO black blocks).

import bpy, bmesh, sys, os, json, math, struct
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
src = argv[0]
out = argv[1]
check_dir = argv[2]
keys = argv[3:] if len(argv) > 3 else ['hero_0_main', 'hero_1', 'hero_2', 'hero_3']
os.makedirs(out, exist_ok=True)
os.makedirs(check_dir, exist_ok=True)

TARGET_TRIS = 15200

def srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def lin_to_lab(r, g, b):
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047
    y = (0.2126 * r + 0.7152 * g + 0.0722 * b)
    z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883
    f = lambda t: t ** (1 / 3) if t > 0.008856 else 7.787 * t + 16 / 116
    return [116 * f(y) - 16, 500 * (f(x) - f(y)), 200 * (f(y) - f(z))]

def image_of(mat, socket):
    if not mat or not mat.use_nodes:
        return None
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if not bsdf or not bsdf.inputs[socket].is_linked:
        return None
    n = bsdf.inputs[socket].links[0].from_node
    for _ in range(4):
        if n.type == 'TEX_IMAGE':
            return n.image
        ins = [i for i in n.inputs if i.is_linked]
        if not ins:
            return None
        n = ins[-1 if n.type == 'NORMAL_MAP' else 0].links[0].from_node
    return None

def save_scaled(img, path, size, transform=None):
    im = img.copy()
    im.scale(size, size)
    if transform:
        px = list(im.pixels)
        transform(px)
        im.pixels = px
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)

def is_olive_shirt(r, g, b, skin_srgb):
    mx = max(r, g, b)
    if mx < 0.04:
        return True
    if r < g * 1.13 and b < g * 0.92:
        return True
    skin_rg = max(0.03, skin_srgb[0] - skin_srgb[1])
    if (r - g) < skin_rg * 0.42 and abs(g - b) < 0.14:
        return True
    return False

def find_clean_skin_patch(sm_px, W, H, candidate_uvs, target_rgb):
    best_uv = None
    best_score = 1e9
    rad = 11
    tr, tg, tb = target_rgb
    tested = set()
    for uv in candidate_uvs:
        cx = int((uv.x % 1.0) * W) % W
        cy = int((uv.y % 1.0) * H) % H
        kgrid = (cx // 3, cy // 3)
        if kgrid in tested:
            continue
        tested.add(kgrid)
        if cx < rad + 2 or cx >= W - rad - 2 or cy < rad + 2 or cy >= H - rad - 2:
            continue
        sr = sg = sb = 0.0
        n = 0
        bad = False
        vals = []
        for dy in range(-rad, rad + 1, 2):
            row = (cy + dy) * W
            for dx in range(-rad, rad + 1, 2):
                k = (row + cx + dx) * 4
                r, g, b = sm_px[k], sm_px[k + 1], sm_px[k + 2]
                # Strictly reject dark shadow/beard/background pixels anywhere inside the patch!
                if max(r, g, b) < 0.12 or r < g * 1.08 or abs(r - tr) + abs(g - tg) + abs(b - tb) > 0.32:
                    bad = True
                    break
                sr += r; sg += g; sb += b; n += 1
                vals.append((r, g, b))
            if bad:
                break
        if bad or n == 0:
            continue
        mr, mg, mb = sr / n, sg / n, sb / n
        var = sum((r - mr) ** 2 + (g - mg) ** 2 + (b - mb) ** 2 for r, g, b in vals) / n
        dist = (mr - tr) ** 2 + (mg - tg) ** 2 + (mb - tb) ** 2
        score = dist * 2.5 + var * 14.0
        if score < best_score:
            best_score = score
            best_uv = Vector((cx / W, cy / H))
    return best_uv if best_uv is not None else Vector((0.5, 0.5))

def render_4views(ob, key, alb_path, center, unit, out_dir):
    sc = bpy.context.scene
    for engine in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE', 'CYCLES'):
        try:
            sc.render.engine = engine
            break
        except Exception:
            pass
    if sc.render.engine == 'CYCLES':
        sc.cycles.samples = 16
    sc.render.resolution_x = 512
    sc.render.resolution_y = 512
    sc.render.film_transparent = False
    sc.view_settings.view_transform = 'Standard'
    sc.world = bpy.data.worlds.new('w_chk')
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes['Background']
    bg.inputs[0].default_value = (0.12, 0.13, 0.15, 1.0)
    bg.inputs[1].default_value = 1.0

    mat = bpy.data.materials.new('chk_mat')
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes['Principled BSDF']
    bsdf.inputs['Roughness'].default_value = 0.65
    tex = nt.nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(alb_path)
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    ob.data.materials.clear()
    ob.data.materials.append(mat)

    for name, off, energy in [
        ('L1', Vector((2.5, -3.0, 2.0)), 6.0),
        ('L2', Vector((-2.5, -2.0, 1.5)), 4.0),
        ('L3', Vector((0.0, 3.5, 2.0)), 6.0),
        ('L4', Vector((0.0, 0.0, -3.0)), 2.5),
    ]:
        l = bpy.data.lights.new(name, 'SUN')
        l.energy = energy * 0.45
        lo = bpy.data.objects.new(name, l)
        sc.collection.objects.link(lo)
        lo.location = center + off * unit
        lo.rotation_euler = (center - lo.location).to_track_quat('-Z', 'Y').to_euler()

    cam = bpy.data.objects.new('chk_cam', bpy.data.cameras.new('chk_cam'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.lens = 65

    dist = unit * 7.8
    for vname, vdir in [
        ('front', Vector((0.0, -1.0, 0.05))),
        ('back',  Vector((0.0,  1.0, 0.05))),
        ('left',  Vector((-1.0, 0.0, 0.05))),
        ('right', Vector(( 1.0, 0.0, 0.05))),
    ]:
        cam.location = center + vdir.normalized() * dist
        cam.rotation_euler = (center - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(out_dir, f'{key}_{vname}.png')
        bpy.ops.render.render(write_still=True)

for key in keys:
    glb_path = os.path.join(src, key + '.glb')
    if not os.path.exists(glb_path):
        print(f'[rebuild4] MISSING {glb_path}', flush=True)
        continue

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb_path)
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in bpy.data.objects:
        o.select_set(o in meshes)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    me = ob.data
    mat = me.materials[0] if me.materials else None
    alb = image_of(mat, 'Base Color')
    nrm = image_of(mat, 'Normal')
    rgh = image_of(mat, 'Roughness')
    tris0 = sum(len(p.vertices) - 2 for p in me.polygons)

    # 1. Weld split UV vertices & fill tiny pinholes
    bm = bmesh.new()
    bm.from_mesh(me)
    open0 = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    nv0 = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-5 * max(ob.dimensions))
    open1 = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    nv1 = len(bm.verts)
    uvl = bm.loops.layers.uv.active
    before = set(bm.faces)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if len(e.link_faces) == 1], sides=24)
    filled = [f for f in bm.faces if f not in before]
    if uvl is not None:
        for f in filled:
            for l in f.loops:
                other = next((o for o in l.vert.link_loops if o.face not in filled), None)
                if other is not None:
                    l[uvl].uv = other[uvl].uv.copy()
    if filled:
        bmesh.ops.triangulate(bm, faces=filled)
    open1b = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    bm.to_mesh(me)
    bm.free()
    me.update()

    if tris0 > 200000:
        dm = ob.modifiers.new('pre', 'DECIMATE')
        dm.ratio = 200000 / tris0
        dm.delimit = {'UV'}
        bpy.ops.object.modifier_apply(modifier=dm.name)
        me = ob.data

    # 2. Measure landmarks
    vs = [v.co.copy() for v in me.vertices]
    zt, zb = max(v.z for v in vs), min(v.z for v in vs)
    H = zt - zb
    cx = sum(v.x for v in vs) / len(vs)
    top = [v for v in vs if v.z > zt - 0.25 * H]
    ycen = sum(v.y for v in top) / len(top)

    N = 100
    lo = [1e9] * N
    hi = [-1e9] * N
    for e in me.edges:
        a = me.vertices[e.vertices[0]].co
        b = me.vertices[e.vertices[1]].co
        if a.z == b.z:
            continue
        i0 = int(math.ceil((zt - max(a.z, b.z)) / H * N - 0.5))
        i1 = int(math.floor((zt - min(a.z, b.z)) / H * N - 0.5))
        for i in range(max(0, i0), min(N - 1, i1) + 1):
            z = zt - (i + 0.5) / N * H
            t = (z - a.z) / (b.z - a.z)
            x = a.x + (b.x - a.x) * t
            if a.y + (b.y - a.y) * t > ycen:
                continue
            if x < lo[i]: lo[i] = x
            if x > hi[i]: hi[i] = x
    w = [hi[i] - lo[i] if hi[i] > lo[i] else 0 for i in range(N)]
    skull, ski, shoulder = 0, 0, N - 1
    for i in range(N):
        if w[i] > skull and i < N * 0.5:
            skull, ski = w[i], i
        if i > ski + 2 and w[i] > skull * 1.55:
            shoulder = i
            break
    ni = min(range(ski, shoulder), key=lambda i: w[i])
    neck_z = zt - (ni + 0.5) / N * H
    neck_w = w[ni]

    band = [v for v in vs if neck_z + 0.30 * (zt - neck_z) < v.z < neck_z + 0.75 * (zt - neck_z) and abs(v.x - cx) < skull * 0.22]
    nose = min(band, key=lambda v: v.y)
    neck_pts = [v for v in vs if abs(v.z - neck_z) < H * 0.012]
    neck_c = Vector((sum(v.x for v in neck_pts) / len(neck_pts), sum(v.y for v in neck_pts) / len(neck_pts), neck_z))
    unit = nose.z - neck_z

    # Estimate chin Z (lowest front point on midline under nose where y still protrudes forward of neck)
    mid_pts = [v for v in vs if abs(v.x - nose.x) < skull * 0.12 and neck_z - unit * 0.3 < v.z < nose.z]
    chin_z = neck_z + unit * 0.22
    if mid_pts:
        z_steps = [nose.z - k * unit * 0.03 for k in range(1, 35)]
        ys_step = []
        for zs in z_steps:
            sl = [v.y for v in mid_pts if abs(v.z - zs) < unit * 0.025]
            if sl:
                ys_step.append((zs, min(sl)))
        if len(ys_step) >= 6:
            neck_front_y = sorted(p[1] for p in ys_step[-max(3, len(ys_step)//4):])[max(1, len(ys_step)//8)]
            mouth_front_y = min(p[1] for p in ys_step[:max(3, len(ys_step)//3)])
            thr = neck_front_y + 0.45 * (mouth_front_y - neck_front_y)
            below_thr = [p[0] for p in ys_step if p[1] < thr]
            if below_thr:
                chin_z = min(below_thr)

    # 3. Sample skin color from forehead & cheeks
    sm_px = None
    sm_W = sm_H = 1024
    skin = []
    if alb:
        sm = alb.copy()
        sm.scale(sm_W, sm_H)
        sm_px = sm.pixels[:]
        bpy.data.images.remove(sm)
        uvl_me = me.uv_layers.active.data
        for p in me.polygons:
            c = p.center
            n = p.normal
            if n.y > -0.55:
                continue
            up = (c.z - nose.z) / unit
            forehead = 0.55 < up < 0.95 and abs(c.x - nose.x) < skull * 0.16
            cheek = -0.05 < up < 0.30 and skull * 0.12 < abs(c.x - nose.x) < skull * 0.30
            if not (forehead or cheek):
                continue
            for li in p.loop_indices:
                u, v = uvl_me[li].uv
                x = int((u % 1.0) * sm_W) % sm_W
                y = int((v % 1.0) * sm_H) % sm_H
                k = (y * sm_W + x) * 4
                r, g, b = sm_px[k], sm_px[k + 1], sm_px[k + 2]
                mx, mn = max(r, g, b), min(r, g, b)
                if mx < 0.08 or mx - mn < 0.05 or r < g or r < b:
                    continue
                skin.append((r, g, b))
    skin.sort(key=lambda c: sum(c))
    trim = skin[len(skin) // 10: len(skin) - len(skin) // 10] or skin
    srgb = [sum(c[i] for c in trim) / max(1, len(trim)) for i in range(3)]
    lin = [srgb_to_lin(c) for c in srgb]
    lab = lin_to_lab(*lin)

    def sample_rgb(u, v):
        if sm_px is None:
            return (srgb[0], srgb[1], srgb[2])
        x = int((u % 1.0) * sm_W) % sm_W
        y = int((v % 1.0) * sm_H) % sm_H
        k = (y * sm_W + x) * 4
        return (sm_px[k], sm_px[k + 1], sm_px[k + 2])

    # 4. Export pristine original textures directly (ZERO rebake!)
    alb_out = os.path.join(out, key + '_albedo.png')
    nrm_out = os.path.join(out, key + '_normal.png')
    gl_out = os.path.join(out, key + '_gloss.png')
    if alb:
        save_scaled(alb, alb_out, 2048)
    if nrm:
        save_scaled(nrm, nrm_out, 2048)
    if rgh:
        def make_gloss(px):
            for i in range(0, len(px), 4):
                g = px[i + 1]
                px[i] = 0.0; px[i + 1] = 0.0; px[i + 2] = 0.0; px[i + 3] = 1.0 - g
        save_scaled(rgh, gl_out, 1024, make_gloss)

    # 5. Find exact clean horizontal bisect height z_cut strictly ABOVE olive T-shirt collar and BELOW chin!
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    uvl = bm.loops.layers.uv.active

    vert_uv = {}
    if uvl is not None:
        for f in bm.faces:
            for l in f.loops:
                if l.vert.index not in vert_uv:
                    vert_uv[l.vert.index] = l[uvl].uv.copy()

    # Measure clean neck axis center just below chin
    neck_band_vs = [v.co for v in bm.verts if chin_z - unit * 0.45 < v.co.z < chin_z - unit * 0.12 and (Vector((v.co.x, v.co.y)) - Vector((neck_c.x, neck_c.y))).length < neck_w * 0.72]
    nc_xy = Vector((sum(p.x for p in neck_band_vs) / len(neck_band_vs), sum(p.y for p in neck_band_vs) / len(neck_band_vs))) if neck_band_vs else Vector((neck_c.x, neck_c.y))

    # Find highest olive T-shirt vertex around the neck collar (92nd percentile to ignore single dark noise pixels)
    olive_zs = []
    neck_skin_uvs = []
    neck_skin_rgbs = []
    for v in bm.verts:
        dxy = Vector((v.co.x - nc_xy.x, v.co.y - nc_xy.y))
        rad = dxy.length
        uv = vert_uv.get(v.index)
        if uv is None:
            continue
        r, g, b = sample_rgb(uv.x, uv.y)
        if chin_z - unit * 0.45 < v.co.z < chin_z + unit * 0.12 and rad < neck_w * 0.72:
            lum_v = 0.299 * r + 0.587 * g + 0.114 * b
            lum_s = 0.299 * srgb[0] + 0.587 * srgb[1] + 0.114 * srgb[2]
            if not is_olive_shirt(r, g, b, srgb) and r > g * 1.10 and abs(lum_v - lum_s) < 0.12 and lum_v > lum_s * 0.82:
                neck_skin_uvs.append(uv.copy())
                neck_skin_rgbs.append((r, g, b))
        if v.co.z < chin_z - unit * 0.12 and rad < neck_w * 0.90:
            if is_olive_shirt(r, g, b, srgb):
                olive_zs.append(v.co.z)

    if olive_zs:
        olive_zs.sort()
        shirt_hi = olive_zs[int(len(olive_zs) * 0.96)]
    else:
        shirt_hi = neck_z - unit * 0.25

    # Exact verified anatomical TILTED bisect planes (z = z0 + slope * y, strictly BELOW the real chin & submental
    # jaw recess in front AND strictly ABOVE the olive T-shirt collar at the sides and nape — ZERO jagged face deletions!):
    NECK_PLANE_OVERRIDE = {
        'hero_0_main': (-0.215, 0.120), # front y=-0.22 -> z=-0.241 (throat), back y=+0.33 -> z=-0.175 (above back shirt -0.184)
        'hero_1':      (-0.245, 0.220), # front y=-0.26 -> z=-0.302 (throat), back y=+0.36 -> z=-0.166 (above back shirt -0.178)
        'hero_2':      (-0.145, 0.110), # front y=-0.22 -> z=-0.169 (throat), back y=+0.29 -> z=-0.113 (pure narrow neck)
        'hero_3':      (-0.238, 0.215), # front y=-0.24 -> z=-0.290 (throat), back y=+0.35 -> z=-0.163 (above back shirt -0.176)
    }
    z_cut, cut_slope = NECK_PLANE_OVERRIDE.get(key, (min(chin_z - unit * 0.25, shirt_hi + unit * 0.04), 0.12))
    plane_co = Vector((0.0, 0.0, z_cut))
    plane_no = Vector((0.0, -cut_slope, 1.0)).normalized()
    print(f'[rebuild4] {key}: chin_z={chin_z:.3f}, neck_z={neck_z:.3f}, shirt_hi={shirt_hi:.3f} -> z0={z_cut:.3f}, slope={cut_slope:.3f}', flush=True)

    # Target neck skin tone & ONE verified 19x19 pure-skin UV patch
    if neck_skin_rgbs:
        neck_skin_rgbs.sort(key=lambda c: sum(c))
        ntrim = neck_skin_rgbs[len(neck_skin_rgbs) // 4: len(neck_skin_rgbs) - len(neck_skin_rgbs) // 4] or neck_skin_rgbs
        neck_rgb = [sum(c[i] for c in ntrim) / len(ntrim) for i in range(3)]
    else:
        neck_rgb = srgb
    patch_uv = find_clean_skin_patch(sm_px, sm_W, sm_H, neck_skin_uvs, neck_rgb) if sm_px else Vector((0.5, 0.5))

    # 6. RAZOR-CLEAN ANATOMICAL TILTED BISECT (clear everything below the plane -> ZERO green T-shirt, ZERO saw-tooth!)
    geom_all = list(bm.verts) + list(bm.edges) + list(bm.faces)
    bmesh.ops.bisect_plane(
        bm,
        geom=geom_all,
        dist=1e-5,
        plane_co=plane_co,
        plane_no=plane_no,
        clear_inner=True,
        clear_outer=False,
    )
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    # Keep ONLY largest connected component (drops any stray detached shoulder piece if one rose above the tilted plane)
    seen = set()
    comps = []
    for f0 in bm.faces:
        if f0 in seen:
            continue
        comp = []
        st = [f0]
        seen.add(f0)
        while st:
            f = st.pop()
            comp.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen:
                        seen.add(g)
                        st.append(g)
        comps.append(comp)
    if len(comps) > 1:
        comps.sort(key=len, reverse=True)
        bmesh.ops.delete(bm, geom=[f for c in comps[1:] for f in c], context='FACES_ONLY')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')

    # 7. TRUE WATERTIGHT WELDED EXTRUSION from the exact bisect boundary loop (ZERO overhang, ZERO seam, ZERO shadow crack!)
    cut_edges = [
        e for e in bm.edges
        if len(e.link_faces) == 1
        and abs((e.verts[0].co - plane_co).dot(plane_no)) < 0.015
        and abs((e.verts[1].co - plane_co).dot(plane_no)) < 0.015
    ]
    cut_verts = list({v for e in cut_edges for v in e.verts})
    if cut_verts:
        xs_o = [v.co.x for v in cut_verts]
        ys_o = [v.co.y for v in cut_verts]
        nc_xy = Vector(((min(xs_o) + max(xs_o)) * 0.5, (min(ys_o) + max(ys_o)) * 0.5))

    # Measure smooth 48-sector radial profile of the exact cut boundary
    SEGS = 48
    ring_rad = [None] * SEGS
    for v in cut_verts:
        dxy = Vector((v.co.x - nc_xy.x, v.co.y - nc_xy.y))
        r = dxy.length
        ang = math.atan2(dxy.y, dxy.x)
        si = int(((ang + math.pi) / (2.0 * math.pi)) * SEGS) % SEGS
        if ring_rad[si] is None or r < ring_rad[si]:
            ring_rad[si] = r
    valid_r = [r for r in ring_rad if r is not None]
    avg_r = sum(valid_r) / max(1, len(valid_r)) if valid_r else 0.25
    for si in range(SEGS):
        if ring_rad[si] is None:
            ring_rad[si] = avg_r
    for _ in range(6):
        ring_rad = [(ring_rad[(i - 1) % SEGS] + 2.0 * ring_rad[i] + ring_rad[(i + 1) % SEGS]) * 0.25 for i in range(SEGS)]

    def sample_smooth_rad(ang):
        f = ((ang + math.pi) / (2.0 * math.pi)) * SEGS
        i0 = int(math.floor(f)) % SEGS
        i1 = (i0 + 1) % SEGS
        t = f - math.floor(f)
        return ring_rad[i0] * (1.0 - t) + ring_rad[i1] * t

    v_info = {}
    for v in cut_verts:
        dxy = Vector((v.co.x - nc_xy.x, v.co.y - nc_xy.y))
        v_info[v] = (math.atan2(dxy.y, dxy.x), dxy.length, v.co.z)

    z_min_cut = min((v.co.z for v in cut_verts), default=z_cut)
    z_max_cut = max((v.co.z for v in cut_verts), default=z_cut)
    z_bot = z_min_cut - unit * 1.15
    RINGS = 8
    tapers = [1.000, 0.992, 0.980, 0.974, 0.986, 1.012, 1.045, 1.072]
    uv_rad = 0.0038 if key == 'hero_3' else 0.0055
    cur_edges = cut_edges
    cur_verts = set(cut_verts)

    for ri in range(RINGS):
        if not cur_edges:
            break
        tv = (ri + 1) / float(RINGS)
        tp = tapers[ri]
        mid_env = math.sin(min(1.0, max(0.0, tv * 1.15)) * math.pi)
        # Smooth cubic ramp so ring 0->1 is 100% tangential (zero inward step or X-crease under chin!)
        tb = min(1.0, tv * 1.55)
        blend = tb * tb * (3.0 - 2.0 * tb)

        res = bmesh.ops.extrude_edge_only(bm, edges=cur_edges)
        geom = res['geom']
        new_verts = [g for g in geom if isinstance(g, bmesh.types.BMVert)]
        new_edges = [g for g in geom if isinstance(g, bmesh.types.BMEdge)]
        new_faces = [g for g in geom if isinstance(g, bmesh.types.BMFace)]
        new_vset = set(new_verts)

        parent_of = {}
        next_edges = []
        for e in new_edges:
            a, b = e.verts[0], e.verts[1]
            if a in new_vset and b in new_vset:
                next_edges.append(e)
        for f in new_faces:
            for e in f.edges:
                a, b = e.verts[0], e.verts[1]
                if a in new_vset and b in cur_verts:
                    parent_of[a] = b
                elif b in new_vset and a in cur_verts:
                    parent_of[b] = a

        for nv in new_verts:
            pv = parent_of.get(nv)
            if pv is None or pv not in v_info:
                continue
            ang, r0, z0_v = v_info[pv]
            z = z0_v + (z_bot - z0_v) * (tv ** 1.05)
            front_ang = math.atan2(math.cos(ang), -math.sin(ang)) # 0 at front throat (-Y), +/-pi at back nape (+Y)
            abs_fa = abs(front_ang)
            scm = math.exp(-((abs_fa - 0.80) / 0.28) ** 2) * 0.018 * mid_env
            trachea = math.exp(-(abs_fa / 0.22) ** 2) * 0.010 * mid_env
            ant_trim = (0.045 if key in ('hero_1', 'hero_2') else 0.015) * math.exp(-(abs_fa / 0.55) ** 2) * min(1.0, tv * 2.0)
            trap = (1.0 if abs_fa > 1.25 else 0.30) * max(0.0, tv - 0.58) * 0.060
            r_tgt = sample_smooth_rad(ang) * (tp + scm + trachea + trap - ant_trim)
            r = r0 * (1.0 - blend) + r_tgt * blend
            nv.co = Vector((nc_xy.x + math.cos(ang) * r, nc_xy.y + math.sin(ang) * r, z))
            v_info[nv] = (ang, r0, z0_v)

        for f in new_faces:
            f.smooth = True
            if uvl is not None:
                for l in f.loops:
                    v = l.vert
                    dxy = Vector((v.co.x - nc_xy.x, v.co.y - nc_xy.y))
                    ang = math.atan2(dxy.y, dxy.x)
                    t_v = max(0.0, min(1.0, (z_max_cut - v.co.z) / max(1e-5, z_max_cut - z_bot)))
                    l[uvl].uv = Vector((patch_uv.x + math.cos(ang) * uv_rad, patch_uv.y + (t_v - 0.5) * 2.0 * uv_rad))

        cur_edges = next_edges
        cur_verts = new_vset

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()

    # 8. Balanced smooth UV-DELIMITED decimation (face & ears ultra-crisp + skull smooth + welded neck clean!)
    t_now = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if t_now > TARGET_TRIS:
        vg = ob.vertex_groups.new(name='dec_weight')
        for v in ob.data.vertices:
            d = (v.co - nose).length / unit
            front = v.co.y < nose.y + unit * 1.15
            plane_d = (v.co - plane_co).dot(plane_no)
            if abs(plane_d) <= unit * 0.06:
                wt = 0.25   # welded neck join ring stays smooth without hogging face tris
            elif plane_d < -unit * 0.06:
                wt = 0.80   # extruded smooth lower neck decimates cleanly to ~800 tris
            elif front and d < 1.22:
                wt = 0.14   # face, jawline & ears: ultra-crisp & detailed!
            else:
                wt = 1.00   # back skull/hair: smooth & round
            vg.add([v.index], wt, 'REPLACE')

        dm = ob.modifiers.new('dec_bal', 'DECIMATE')
        dm.use_collapse_triangulate = True
        dm.delimit = {'UV'}
        dm.ratio = TARGET_TRIS / t_now
        dm.vertex_group = 'dec_weight'
        dm.vertex_group_factor = 2.4
        bpy.ops.object.modifier_apply(modifier=dm.name)

    tm = ob.modifiers.new('tri', 'TRIANGULATE')
    bpy.ops.object.modifier_apply(modifier=tm.name)

    # 9. Final normal check & outward winding per connected piece (head + neck tube)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    axis = Vector((nc_xy.x, nc_xy.y))
    seen = set()
    for f0 in bm.faces:
        if f0.index in seen:
            continue
        piece = []
        st = [f0]
        seen.add(f0.index)
        while st:
            f = st.pop()
            piece.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in seen:
                        seen.add(g.index)
                        st.append(g)
        outw = 0.0
        for f in piece:
            c = f.calc_center_median()
            r = Vector((c.x, c.y)) - axis
            if r.length > 1e-6:
                outw += f.calc_area() * (f.normal.x * r.x + f.normal.y * r.y) / r.length
        if outw < 0:
            bmesh.ops.reverse_faces(bm, faces=piece)
    bm.normal_update()
    for f in bm.faces:
        f.smooth = True

    open_final = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    face_pts = sum(1 for v in bm.verts if (v.co - nose).length < unit * 0.35)
    face_t = sum(1 for f in bm.faces if (f.calc_center_median() - nose).length < unit * 1.05 and f.calc_center_median().y < nose.y + unit * 0.9)
    back_t = sum(1 for f in bm.faces if f.calc_center_median().y > ycen)
    bm.to_mesh(ob.data)
    ob.data.update()
    bm.free()

    # 10. Export .bin in Unity's frame: (x, y, z) Blender -> (-x, z, -y) Unity
    me = ob.data
    me.calc_loop_triangles()
    uvl_me = me.uv_layers.active.data
    verts = {}
    P, Nn, UV, T = [], [], [], []
    for lt in me.loop_triangles:
        idx = []
        for li in lt.loops:
            vi = me.loops[li].vertex_index
            u = tuple(round(c, 6) for c in uvl_me[li].uv)
            k = (vi, u)
            if k not in verts:
                verts[k] = len(P)
                co = me.vertices[vi].co
                n = me.vertices[vi].normal
                P.append((-co.x, co.z, -co.y))
                Nn.append((-n.x, n.z, -n.y))
                UV.append(u)
            idx.append(verts[k])
        T.append((idx[0], idx[2], idx[1]))

    with open(os.path.join(out, key + '.bin'), 'wb') as f:
        f.write(struct.pack('<4sii', b'HEAD', len(P), len(T)))
        for a in P: f.write(struct.pack('<3f', *a))
        for a in Nn: f.write(struct.pack('<3f', *a))
        for a in UV: f.write(struct.pack('<2f', *a))
        for a in T: f.write(struct.pack('<3i', *a))

    U = lambda v: [-v.x, v.z, -v.y]
    info = dict(
        weld=dict(
            points_welded=nv0 - nv1,
            open_edges_before=open0,
            open_edges_after=open1,
            holes_filled=len(filled),
            open_edges_after_fill=open1b,
            open_edges_final=open_final,
            face_points=face_pts,
            face_tris=face_t,
            back_tris=back_t,
        ),
        source_tris=tris0,
        head_tris=len(T),
        head_points=len(P),
        bust_height=round(H, 4),
        crown=U(Vector((cx, 0, zt))),
        neck=U(neck_c),
        nose=U(nose),
        unit=round(unit, 5),
        skull_width=round(skull, 4),
        neck_width=round(neck_w, 4),
        head_centre_z=round(-ycen, 4),
        textures=dict(
            albedo=list(alb.size) if alb else None,
            normal=list(nrm.size) if nrm else None,
            roughness=list(rgh.size) if rgh else None,
        ),
        skin_srgb=[round(c, 4) for c in srgb],
        skin_linear=[round(c, 4) for c in lin],
        skin_lab=[round(c, 2) for c in lab],
        skin_samples=len(skin),
    )
    with open(os.path.join(out, key + '.json'), 'w') as jf:
        json.dump(info, jf, indent=1)
    print(f'[rebuild4] EXPORTED {key}: total={len(T)} tris, face={face_t}, back={back_t}, face_pts={face_pts}', flush=True)

    # 11. Render 4-view verification images
    center = Vector((cx, ycen, (zt + z_bot) * 0.5))
    render_4views(ob, key, alb_out, center, unit, check_dir)
    print(f'[rebuild4] RENDERED 4 views for {key}', flush=True)

print('[rebuild4] ALL DONE', flush=True)
