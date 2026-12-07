# The hero's uniform, step 1 (Blender): for every texel of the soldier's two textures (Ch15 1001 / 1002), where that
# texel lies on the body in the bind pose and what it is - cloth, gear (plate carrier, chest rig, pouches, belts,
# straps), glove or boot - written as arrays for step 2 (Tools/hero_uniform.py), which paints the camouflage.
#   blender -b --factory-startup -P Tools/blender/hero_uniform_raster.py -- <Soldier.fbx> <out dir> [size]
# A pattern painted on the texture breaks at every seam of the UV layout; one computed from where each texel is on the
# body runs on across the seams the way printed cloth does.
import bpy, bmesh, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
FBX, OUT = a[0], a[1]; N = int(a[2]) if len(a) > 2 else 2048
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
o = [x for x in bpy.data.objects if x.type == "MESH" and x.name.startswith("Ch15")][0]
mw = o.matrix_world
bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table()
uvl = bm.loops.layers.uv.active
P = np.array([mw @ v.co for v in bm.verts])
# the mesh in its loose pieces, each with its box: gloves (out past the wrists in the T-pose), boots (on the ground)
part = -np.ones(len(bm.faces), int); boxes = []
for f in bm.faces:
    if part[f.index] >= 0: continue
    st = [f]; part[f.index] = len(boxes); idx = []
    while st:
        g = st.pop(); idx.append(g.index)
        for v in g.verts:
            for h in v.link_faces:
                if part[h.index] < 0: part[h.index] = len(boxes); st.append(h)
    vs = np.array([P[v.index] for i in idx for v in bm.faces[i].verts])
    boxes.append((vs.min(0), vs.max(0)))
GLOVE, BOOT, CLOTH, GEAR, PAD, STRAP = 1, 2, 3, 4, 5, 6
# the loose pieces about the knee, listed (which is the pad, which its straps): python reads them from the log
pmat = {}
for f in bm.faces: pmat.setdefault(part[f.index], set()).add(f.material_index)
for i, (lo, hi) in enumerate(boxes):
    if lo[2] > 0.15 and hi[2] < 0.72: print(f"[uni] piece {i}: materials {sorted(pmat[i])}, x {lo[0]:.2f}..{hi[0]:.2f}, y {lo[1]:.2f}..{hi[1]:.2f}, z {lo[2]:.2f}..{hi[2]:.2f}")
def kind(f):
    lo, hi = boxes[part[f.index]]
    # the knee pad (a shell of its own over the trouser knee) and the straps that hold it: pieces that lie wholly about the knee
    # (measured on Soldier.fbx: the pad with its shin plate is one shell in front of the leg, z 0.31-0.58, in both
    # materials; the straps and their buckles are material 1 pieces between z 0.34 and 0.57 on one leg)
    if lo[0] * hi[0] > 0 and lo[2] > 0.28 and hi[2] < 0.62:
        if hi[1] < 0.0 and hi[0] - lo[0] > 0.10: return PAD
        if f.material_index == 1 and lo[2] > 0.30 and hi[2] < 0.60: return STRAP
    if lo[0] * hi[0] > 0 and min(abs(lo[0]), abs(hi[0])) > 0.60: return GLOVE          # wholly out past the wrist
    if hi[2] < 0.16: return BOOT
    return CLOTH if f.material_index == 0 else GEAR
for mat in (0, 1):
    pos = np.zeros((N, N, 3), np.float32); lab = np.zeros((N, N), np.uint8); pid = np.full((N, N), -1, np.int16)          # (which loose piece of the mesh: hero_uniform.py cleans the marks left on the cloth by pieces the game no longer draws)
    nf = 0
    for f in bm.faces:
        if f.material_index != mat: continue
        k = kind(f); loops = f.loops
        uv = np.array([l[uvl].uv[:] for l in loops]) * N; ps = np.array([P[l.vert.index] for l in loops])
        for t in range(1, len(loops) - 1):
            tri = uv[[0, t, t + 1]]; pp = ps[[0, t, t + 1]]
            x0, y0 = np.floor(tri.min(0)).astype(int) - 1; x1, y1 = np.ceil(tri.max(0)).astype(int) + 1
            x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, N - 1), min(y1, N - 1)
            if x1 < x0 or y1 < y0: continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            d = (tri[1, 1] - tri[2, 1]) * (tri[0, 0] - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (tri[0, 1] - tri[2, 1])
            if abs(d) < 1e-12: continue
            l0 = ((tri[1, 1] - tri[2, 1]) * (gx - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (gy - tri[2, 1])) / d
            l1 = ((tri[2, 1] - tri[0, 1]) * (gx - tri[2, 0]) + (tri[0, 0] - tri[2, 0]) * (gy - tri[2, 1])) / d
            l2 = 1 - l0 - l1; ins = (l0 >= -0.02) & (l1 >= -0.02) & (l2 >= -0.02)
            if not ins.any(): continue
            q = l0[..., None] * pp[0] + l1[..., None] * pp[1] + l2[..., None] * pp[2]
            sl = (slice(y0, y1 + 1), slice(x0, x1 + 1))
            pos[sl][ins] = q[ins]; lab[sl][ins] = k; pid[sl][ins] = part[f.index]
        nf += 1
    np.save(f"{OUT}/pos_{mat}.npy", pos); np.save(f"{OUT}/lab_{mat}.npy", lab); np.save(f"{OUT}/pid_{mat}.npy", pid)
    print(f"[uni] material {mat}: {nf} faces, texels cloth {(lab == CLOTH).sum()}, gear {(lab == GEAR).sum()}, glove {(lab == GLOVE).sum()}, boot {(lab == BOOT).sum()}, knee pad {(lab == PAD).sum()}, pad straps {(lab == STRAP).sum()}")
