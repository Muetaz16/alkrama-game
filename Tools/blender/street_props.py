# Street props from the owner's photos, built by script in Blender:
#   dumpster_green  - wheeled municipal bin (Benghazi / Syria style): tapered steel body with ribs, yellow corner
#                     stripes, side handles, four castors, overflowing with rubbish bags
#   dumpster_green_empty - the same, nearly empty
#   skip_orange     - welded steel skip: flat panels between upright ribs, lifting lugs, foot plates
#   trash_pile      - bags and loose rubbish on the ground, to scatter round the bins
#   blender -b --factory-startup -P Tools/blender/street_props.py -- <out.glb>
# Units are metres, z up, each prop stands on z = 0 centred on x/y. Materials are named Prop_* and swapped for
# URP materials in Unity (CityDetail.Props.cs), so only their names matter.
import bpy, bmesh, math, random, sys
from mathutils import Matrix, Vector, noise

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "street_props.glb"
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
MATS = {"Green": (0.12, 0.3, 0.16), "Yellow": (0.85, 0.7, 0.1), "Orange": (0.9, 0.35, 0.08), "Rust": (0.35, 0.18, 0.1),
        "Rubber": (0.03, 0.03, 0.03), "SteelDark": (0.15, 0.15, 0.15), "BagBlack": (0.03, 0.03, 0.035), "BagWhite": (0.85, 0.85, 0.82),
        "BagBlue": (0.2, 0.35, 0.65), "Rubbish": (0.5, 0.45, 0.35), "Inside": (0.05, 0.05, 0.04)}
mats = {}
for n, c in MATS.items():
    m = bpy.data.materials.new("Prop_" + n); m.diffuse_color = (*c, 1)
    try:
        m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*c, 1)
    except Exception: pass
    mats[n] = m

class Piece:
    def __init__(self, name): self.name = name; self.bm = bmesh.new(); self.used = []
    def mi(self, m):
        if m not in self.used: self.used.append(m)
        return self.used.index(m)
    def quad_box(self, corners, mat):
        """8 corners: bottom 4 then top 4, counter-clockwise seen from above"""
        vs = [self.bm.verts.new(Vector(c)) for c in corners]; i = self.mi(mat)
        for f in [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]:
            self.bm.faces.new([vs[k] for k in f]).material_index = i
    def box(self, x0, x1, y0, y1, z0, z1, mat, m=None, about=None):
        c = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        if m is not None:
            o = Vector(about) if about else Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
            c = [tuple(o + m @ (Vector(p) - o)) for p in c]
        self.quad_box(c, mat)
    def cyl(self, cx, cy, cz, r, h, axis, mat, seg=12):
        i = self.mi(mat); ring = []
        for end in (0, 1):
            pts = []
            for k in range(seg):
                a = 2 * math.pi * k / seg
                p = Vector((math.cos(a) * r, math.sin(a) * r, (end - 0.5) * h))
                if axis == "x": p = Vector((p.z, p.x, p.y))
                elif axis == "y": p = Vector((p.x, p.z, p.y))
                pts.append(self.bm.verts.new(Vector((cx, cy, cz)) + p))
            ring.append(pts)
        for k in range(seg):
            self.bm.faces.new([ring[0][k], ring[0][(k + 1) % seg], ring[1][(k + 1) % seg], ring[1][k]]).material_index = i
        self.bm.faces.new(list(reversed(ring[0]))).material_index = i; self.bm.faces.new(ring[1]).material_index = i
    def blob(self, cx, cy, cz, sx, sy, sz, mat, seed, knot=False):
        """a rubbish bag: a lumpy squashed sphere, sagging under its own weight, a tied neck on top"""
        i = self.mi(mat)
        r = bmesh.ops.create_icosphere(self.bm, subdivisions=2, radius=1.0)
        vs = r["verts"]
        for v in vs:
            p = v.co.copy()
            n = noise.noise(p * 1.7 + Vector((seed, seed * 0.7, seed * 1.3)))
            p *= 1 + 0.22 * n
            if p.z < 0: p.z *= 0.65; p.x *= 1.1; p.y *= 1.1                     # sags and spreads at the bottom
            v.co = Vector((cx + p.x * sx, cy + p.y * sy, cz + p.z * sz))
        for f in {f for v in vs for f in v.link_faces}: f.material_index = i; f.smooth = True
        if knot: self.cyl(cx, cy, cz + sz * 0.95, 0.03, 0.12, "z", mat, 6)
    def finish(self):
        bm = self.bm; bm.normal_update()
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        uv = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            n = f.normal; ax = max(range(3), key=lambda k: abs(n[k]))
            for l in f.loops:
                p = l.vert.co; u, v = (p.y, p.z) if ax == 0 else (p.x, p.z) if ax == 1 else (p.x, p.y)
                l[uv].uv = (u, v)
        me = bpy.data.meshes.new(self.name); bm.to_mesh(me); bm.free()
        for n in self.used: me.materials.append(mats[n])
        ob = bpy.data.objects.new(self.name, me); bpy.context.collection.objects.link(ob)
        return ob

rnd = random.Random(7)

def green_bin(name, full):
    p = Piece(name)
    L0, W0, L1, W1 = 1.5, 0.95, 1.75, 1.12             # bottom and top outer size (tapered, wider at the top)
    zb, zt, t = 0.28, 1.22, 0.03
    def wall(sign_x, sign_y, axis):
        pass
    # body: four tapered walls with thickness, a floor
    def ring(L, W, z): return [(-L / 2, -W / 2, z), (L / 2, -W / 2, z), (L / 2, W / 2, z), (-L / 2, W / 2, z)]
    ob, ot = ring(L0, W0, zb), ring(L1, W1, zt)
    ib, it = ring(L0 - 2 * t, W0 - 2 * t, zb + t), ring(L1 - 2 * t, W1 - 2 * t, zt)
    for k in range(4):
        a, b = k, (k + 1) % 4
        # outer face, top lip, inner face of each side as one closed slab
        p.quad_box([ob[a], ob[b], ib[b], ib[a], ot[a], ot[b], it[b], it[a]], "Green")
    p.box(-L0 / 2, L0 / 2, -W0 / 2, W0 / 2, zb, zb + t, "Green")
    p.box(-L0 / 2 + t, L0 / 2 - t, -W0 / 2 + t, W0 / 2 - t, zb + t, zb + t + 0.005, "Inside")
    # top rim: a rolled lip
    for k in range(4):
        a, b = ot[k], ot[(k + 1) % 4]
        d = Vector(b) - Vector(a); L = d.length; mid = (Vector(a) + Vector(b)) / 2
        ang = math.atan2(d.y, d.x)
        p.box(mid.x - L / 2 - 0.02, mid.x + L / 2 + 0.02, mid.y - 0.035, mid.y + 0.035, zt - 0.05, zt + 0.02, "Green", Matrix.Rotation(ang, 3, "Z"))
    # yellow stripes down the four corners (the photo), a band round the bottom
    for (sx, sy) in [(-1, -1), (1, -1), (1, 1), (-1, 1)]:
        for side in (0, 1):
            x0 = sx * L0 / 2; x1 = sx * L1 / 2; y0 = sy * W0 / 2; y1 = sy * W1 / 2
            o = 0.012
            if side == 0:   # stripe on the long face, next to the corner
                xs = [x0 - sx * 0.12, x0, x1, x1 - sx * 0.12]; ys = [y0 + sy * o] * 2 + [y1 + sy * o] * 2
                c = [(xs[0], ys[0], zb + 0.04), (xs[1], ys[1], zb + 0.04), (xs[1], ys[1] + sy * 0.008, zb + 0.04), (xs[0], ys[0] + sy * 0.008, zb + 0.04),
                     (xs[3], ys[3], zt - 0.06), (xs[2], ys[2], zt - 0.06), (xs[2], ys[2] + sy * 0.008, zt - 0.06), (xs[3], ys[3] + sy * 0.008, zt - 0.06)]
            else:           # and on the short face
                ys = [y0 - sy * 0.12, y0, y1, y1 - sy * 0.12]; xs = [x0 + sx * o] * 2 + [x1 + sx * o] * 2
                c = [(xs[0], ys[0], zb + 0.04), (xs[1], ys[1], zb + 0.04), (xs[1] + sx * 0.008, ys[1], zb + 0.04), (xs[0] + sx * 0.008, ys[0], zb + 0.04),
                     (xs[3], ys[3], zt - 0.06), (xs[2], ys[2], zt - 0.06), (xs[2] + sx * 0.008, ys[2], zt - 0.06), (xs[3] + sx * 0.008, ys[3], zt - 0.06)]
            p.quad_box(c, "Yellow")
    # stiffening ribs on the long faces, a pressed panel, side handles, a hinge bar along the back
    for x in (-0.45, 0.0, 0.45):
        for sy in (-1, 1):
            p.box(x - 0.03, x + 0.03, sy * W0 / 2 + sy * 0.0, sy * (W0 / 2 + 0.04), zb + 0.05, zb + 0.35, "Green")
    for sx in (-1, 1):
        p.box(sx * (L1 / 2 + 0.0), sx * (L1 / 2 + 0.07), -0.25, 0.25, zt - 0.28, zt - 0.24, "SteelDark")
        for sy in (-0.25, 0.25): p.box(sx * (L1 / 2 - 0.02), sx * (L1 / 2 + 0.07), sy - 0.02, sy + 0.02, zt - 0.32, zt - 0.2, "SteelDark")
    p.box(-L1 / 2, L1 / 2, W1 / 2 + 0.01, W1 / 2 + 0.06, zt - 0.06, zt, "SteelDark")
    # chassis and castors
    p.box(-L0 / 2 + 0.05, L0 / 2 - 0.05, -W0 / 2 + 0.05, W0 / 2 - 0.05, 0.2, zb, "SteelDark")
    for (sx, sy) in [(-1, -1), (1, -1), (1, 1), (-1, 1)]:
        x, y = sx * (L0 / 2 - 0.16), sy * (W0 / 2 - 0.14)
        p.box(x - 0.06, x + 0.06, y - 0.06, y + 0.06, 0.16, 0.22, "SteelDark")              # swivel plate
        p.cyl(x, y, 0.09, 0.09, 0.06, "y", "Rubber", 12)                                     # wheel
        p.box(x - 0.012, x + 0.012, y - 0.05, y + 0.05, 0.09, 0.2, "SteelDark")            # fork
    # rust and dents near the bottom edges
    for k in range(10):
        sx = rnd.choice([-1, 1]); x = rnd.uniform(-L0 / 2, L0 / 2); z = rnd.uniform(zb + 0.02, zb + 0.3)
        p.box(x - rnd.uniform(0.05, 0.15), x + rnd.uniform(0.05, 0.15), sx * (W0 / 2 + 0.004), sx * (W0 / 2 + 0.008), z - 0.05, z + 0.05, "Rust")
    # the rubbish: bags heaped above the rim, some spilling over
    if full:
        cols = ["BagWhite", "BagBlack", "BagBlue", "BagWhite", "Rubbish"]
        for k in range(16):
            x = rnd.uniform(-L1 / 2 + 0.25, L1 / 2 - 0.25); y = rnd.uniform(-W1 / 2 + 0.22, W1 / 2 - 0.22)
            s = rnd.uniform(0.2, 0.34)
            z = zt - 0.15 + rnd.uniform(0, 0.25) + (0.12 if abs(x) < 0.4 else 0)
            p.blob(x, y, z, s * rnd.uniform(1, 1.3), s, s * 0.85, rnd.choice(cols), k * 3.1, knot=rnd.random() < 0.5)
        p.blob(0, 0, zt - 0.05, 0.85, 0.5, 0.18, "Rubbish", 99)                              # the loose mess between the bags
    else:
        p.box(-L0 / 2 + 0.1, L0 / 2 - 0.1, -W0 / 2 + 0.1, W0 / 2 - 0.1, zb + t, zb + 0.15, "Rubbish")
    return p.finish()

def orange_skip():
    p = Piece("skip_orange")
    L, W, H, z0, t = 3.3, 1.6, 1.25, 0.18, 0.04
    # floor and four panel walls
    p.box(-L / 2, L / 2, -W / 2, W / 2, z0, z0 + t, "Orange")
    p.box(-L / 2 + t, L / 2 - t, -W / 2 + t, W / 2 - t, z0 + t, z0 + t + 0.005, "Inside")
    p.box(-L / 2, L / 2, -W / 2, -W / 2 + t, z0, z0 + H, "Orange"); p.box(-L / 2, L / 2, W / 2 - t, W / 2, z0, z0 + H, "Orange")
    p.box(-L / 2, -L / 2 + t, -W / 2, W / 2, z0, z0 + H, "Orange"); p.box(L / 2 - t, L / 2, -W / 2, W / 2, z0, z0 + H, "Orange")
    # top channel round the rim
    for sy in (-1, 1): p.box(-L / 2 - 0.04, L / 2 + 0.04, sy * W / 2 - 0.05, sy * W / 2 + 0.05, z0 + H - 0.08, z0 + H, "Orange")
    for sx in (-1, 1): p.box(sx * L / 2 - 0.05, sx * L / 2 + 0.05, -W / 2 - 0.04, W / 2 + 0.04, z0 + H - 0.08, z0 + H, "Orange")
    # upright ribs (the photo: five along the side, the corners taller as posts)
    for x in [-L / 2 + 0.05, -0.85, 0.0, 0.85, L / 2 - 0.05]:
        corner = abs(abs(x) - (L / 2 - 0.05)) < 0.01
        for sy in (-1, 1):
            top = z0 + H + (0.12 if corner else 0)
            p.box(x - 0.06, x + 0.06, sy * W / 2, sy * (W / 2 + 0.07), z0 - 0.02, top, "Orange")
    for y in (-0.4, 0.4):
        for sx in (-1, 1): p.box(sx * L / 2, sx * (L / 2 + 0.07), y - 0.06, y + 0.06, z0 - 0.02, z0 + H, "Orange")
    # lifting lugs on the long sides and foot plates under the corners
    for sy in (-1, 1):
        for x in (-0.55, 0.55):
            p.box(x - 0.1, x + 0.1, sy * (W / 2 + 0.07), sy * (W / 2 + 0.17), z0 + H - 0.4, z0 + H - 0.32, "Orange", Matrix.Rotation(math.radians(sy * 25), 3, "X"))
    for (sx, sy) in [(-1, -1), (1, -1), (1, 1), (-1, 1)]:
        x, y = sx * (L / 2 - 0.15), sy * (W / 2 - 0.12)
        p.box(x - 0.14, x + 0.14, y - 0.12, y + 0.12, 0, 0.03, "Orange")
        p.box(x - 0.05, x + 0.05, y - 0.05, y + 0.05, 0.03, z0, "Orange")
    # wear: rust streaks down from the ribs and the rim, chipped paint at the bottom
    for k in range(16):
        sy = rnd.choice([-1, 1]); x = rnd.uniform(-L / 2 + 0.1, L / 2 - 0.1); z = rnd.uniform(z0 + 0.05, z0 + H - 0.2); h = rnd.uniform(0.08, 0.4)
        p.box(x - rnd.uniform(0.01, 0.06), x + rnd.uniform(0.01, 0.06), sy * (W / 2 + 0.002), sy * (W / 2 + 0.006), z - h, z, "Rust")
    # some rubble and bags inside
    p.blob(0.3, 0.1, z0 + 0.25, 1.1, 0.6, 0.25, "Rubbish", 41)
    for k in range(4): p.blob(rnd.uniform(-1.2, 1.2), rnd.uniform(-0.5, 0.5), z0 + 0.35, 0.25, 0.22, 0.2, rnd.choice(["BagBlack", "BagWhite"]), 50 + k)
    return p.finish()

def trash_pile():
    p = Piece("trash_pile")
    cols = ["BagWhite", "BagBlack", "BagBlue", "BagWhite", "Rubbish", "Rubbish"]
    for k in range(9):
        a = rnd.uniform(0, 6.28); r = rnd.uniform(0, 0.9); s = rnd.uniform(0.16, 0.3)
        p.blob(math.cos(a) * r, math.sin(a) * r, s * 0.6, s * rnd.uniform(1, 1.4), s, s * 0.8, rnd.choice(cols), 200 + k, knot=rnd.random() < 0.4)
    p.blob(0, 0, 0.02, 1.2, 0.9, 0.08, "Rubbish", 300)                                     # flattened litter underneath
    for k in range(14):                                                                         # paper, cans, bottles
        a = rnd.uniform(0, 6.28); r = rnd.uniform(0.6, 1.8); x, y = math.cos(a) * r, math.sin(a) * r
        if rnd.random() < 0.5: p.box(x - 0.1, x + 0.1, y - 0.07, y + 0.07, 0.005, 0.012, "BagWhite", Matrix.Rotation(rnd.uniform(0, 3), 3, "Z"))
        else: p.cyl(x, y, 0.035, 0.035, 0.13 if rnd.random() < 0.6 else 0.25, "x", rnd.choice(["BagBlue", "SteelDark", "BagWhite"]), 8)
    return p.finish()

objs = [green_bin("dumpster_green", True), green_bin("dumpster_green_empty", False), orange_skip(), trash_pile()]
bpy.ops.object.select_all(action="DESELECT")
for o in objs: o.select_set(True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_yup=True)
for o in objs: print(f"[props] {o.name}: {sum(len(f.vertices) - 2 for f in o.data.polygons)} tris, {[m.name for m in o.data.materials]}")
print("[props] ->", OUT)

# preview
s = bpy.context.scene; s.render.engine = "BLENDER_WORKBENCH"
s.display.shading.light = "STUDIO"; s.display.shading.color_type = "MATERIAL"; s.display.shading.show_shadows = True; s.display.shading.show_cavity = True
for i, o in enumerate(objs): o.location = Vector(((i - 1.5) * 3.8, 0, 0))
cam = bpy.data.cameras.new("c"); co = bpy.data.objects.new("c", cam); s.collection.objects.link(co); s.camera = co
co.location = Vector((0, -11, 4.2)); co.rotation_euler = (math.radians(72), 0, 0); cam.lens = 30
s.render.resolution_x, s.render.resolution_y = 1600, 700
s.render.filepath = OUT.replace(".glb", "_preview.png"); bpy.ops.render.render(write_still=True)
