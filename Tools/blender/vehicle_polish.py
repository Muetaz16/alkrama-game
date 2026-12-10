# The polish pass on the Meshy vehicles (owner, Dec 2026): their shading, with nothing else of them moved.
# Run:  blender -b -P Tools/blender/vehicle_polish.py -- <Resources/Vehicles dir> <out dir> [kpv zu23 btr]
# In:   <dir>/<k>.glb (prep_vehicles.py's parts: body, wheel_i, gun_yaw, gun_cradle, door_L, the glass; the empties for
#       the muzzles, seats, hands and feet) and <dir>/<k>_normal.jpg (Meshy's normal sheet, on Meshy's own UVs)
# Out:  <out>/<k>.glb        - the same objects, names, origins, places and UVs; new normals: hard where faces meet at
#                              more than SHARP, the rest weighted by face area; MikkTSpace tangents written
#       <out>/<k>_normal.jpg - the normal sheet baked again onto those normals: what the old smooth normals plus Meshy's
#                              sheet drew is drawn the same (the panels' dents, rivets and seams kept), over the new ones
# Why: measured on the first export, 67-77 % of the technicals' faces had a corner normal leaning more than 40 deg off
# the face (Meshy's mesh is smooth all over, decimated after): soft, pillowed doors and bonnets and dark smudges along
# every fold. The positions are not touched - the muzzles, the seats, the wheel centres and the colliders measured off
# them (Resources/Vehicles/<k>.json) stay true.
import bpy, bmesh, sys, os, math, time, numpy as np
from mathutils import Vector, Matrix

SHARP = 40.0
# parts not on the vehicle's own sheet (the glass is the game's glass material; the sports car's cabin has its own sheet):
# shaded the same way, left out of the bakes
OFF_SHEET = ('Pane', 'Inside', 'window', 'windscreen', 'rear window', 'door_hole')
def on_sheet(o): return not o.name.startswith(OFF_SHEET)

def log(*a): print('[vpolish]', *a, flush=True)

def activate(o):
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o

def gpu():
    try:
        pr = bpy.context.preferences.addons['cycles'].preferences
        for kind in ('OPTIX', 'CUDA'):
            try:
                pr.compute_device_type = kind; pr.get_devices()
                if any(d.type == kind for d in pr.devices):
                    for d in pr.devices: d.use = d.type == kind
                    return kind
            except Exception: pass
    except Exception: pass
    return 'CPU'

def hard_surface(o):
    """Hard over SHARP, weighted by face area elsewhere (custom split normals; the vertices stay where they are)."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    lim = math.radians(SHARP); n = 0
    for e in bm.edges:
        lf = e.link_faces
        hard = len(lf) != 2 or lf[0].normal.angle(lf[1].normal, 0.0) > lim
        e.smooth = not hard; n += hard
    for f in bm.faces: f.smooth = True
    bm.to_mesh(o.data); bm.free(); o.data.update()
    m = o.modifiers.new('wn', 'WEIGHTED_NORMAL'); m.mode = 'FACE_AREA'; m.weight = 50; m.keep_sharp = True; m.thresh = 0.01
    activate(o); bpy.ops.object.modifier_apply(modifier='wn')
    return n

def lean(o):
    """The share of faces with a corner normal more than 40 deg off the face (the measure of the pillowing)."""
    me = o.data; me.calc_loop_triangles(); bad = 0; tot = 0
    try: cn = [Vector(l.normal) for l in me.loops]
    except Exception: return -1
    for t in me.loop_triangles:
        tot += 1
        if any(cn[l].dot(t.normal) < math.cos(math.radians(40)) for l in t.loops): bad += 1
    return bad / max(tot, 1)

def joined_copy(objs, name):
    cs = []
    for o in objs:
        c = o.copy(); c.data = o.data.copy(); bpy.context.scene.collection.objects.link(c)
        c.parent = None; c.matrix_world = o.matrix_world.copy(); cs.append(c)
    for c in cs: c.data.transform(c.matrix_world); c.matrix_world = Matrix.Identity(4)
    bpy.ops.object.select_all(action='DESELECT')
    for c in cs: c.select_set(True)
    bpy.context.view_layer.objects.active = cs[0]
    if len(cs) > 1: bpy.ops.object.join()
    j = bpy.context.view_layer.objects.active; j.name = name; return j

def run(k, src, out):
    t0 = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=f'{src}/{k}.glb')
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    before = {o.name: (len(o.data.vertices) if o.type == 'MESH' else 0, tuple(round(v, 5) for v in o.matrix_world.translation)) for o in bpy.data.objects}
    lean0 = {o.name: lean(o) for o in meshes}
    nimg = bpy.data.images.load(f'{src}/{k}_normal.jpg'); nimg.colorspace_settings.name = 'Non-Color'
    res = nimg.size[0]
    # the old shading: every part joined (in place), its smooth normals and Meshy's sheet on them
    sheet = [o for o in meshes if on_sheet(o)]
    old = joined_copy(sheet, 'OLD')
    mo = bpy.data.materials.new('old'); mo.use_nodes = True; nt = mo.node_tree; b = nt.nodes['Principled BSDF']
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = nimg; nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(tn.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], b.inputs['Normal'])
    old.data.materials.clear(); old.data.materials.append(mo)
    # the new shading on the parts themselves
    hard = {o.name: hard_surface(o) for o in meshes}
    new = joined_copy(sheet, 'NEW')
    mn = bpy.data.materials.new('new'); mn.use_nodes = True; ntn = mn.node_tree
    bimg = bpy.data.images.new(f'{k}_normal_new', res, res, alpha=False, float_buffer=False); bimg.colorspace_settings.name = 'Non-Color'
    bn = ntn.nodes.new('ShaderNodeTexImage'); bn.image = bimg; ntn.nodes.active = bn
    new.data.materials.clear(); new.data.materials.append(mn)
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; dev = gpu(); sc.cycles.device = 'GPU' if dev != 'CPU' else 'CPU'; sc.cycles.samples = 4
    rb = sc.render.bake; rb.use_selected_to_active = True; rb.cage_extrusion = 0.004; rb.max_ray_distance = 0.012; rb.margin = 6
    bpy.ops.object.select_all(action='DESELECT'); old.select_set(True); new.select_set(True); bpy.context.view_layer.objects.active = new
    bpy.ops.object.bake(type='NORMAL')
    bimg.filepath_raw = f'{out}/{k}_normal.png'; bimg.file_format = 'PNG'; bimg.save()
    # texels the bake did not reach (none of the old surface within reach - a gap between parts): the old sheet kept there
    px = np.array(bimg.pixels[:], np.float32).reshape(res, res, 4); op = np.array(nimg.pixels[:], np.float32).reshape(res, res, 4)
    # (a texel the bake wrote nothing to stays black; one where the ray found nothing is flat. Both: the old sheet there)
    miss = (px[..., :3].sum(-1) < 0.02) | ((np.abs(px[..., 0] - 0.5) < 0.004) & (np.abs(px[..., 1] - 0.5) < 0.004) & (px[..., 2] > 0.99))
    oldflat = (np.abs(op[..., 0] - 0.5) < 0.01) & (np.abs(op[..., 1] - 0.5) < 0.01)
    px[miss] = op[miss]; bimg.pixels.foreach_set(px.ravel()); bimg.save()
    log(k, f'baked {res} on {dev}; texels the bake left (the old sheet kept): {miss.mean() * 100:.2f} % (of them, flat in the old sheet too {(miss & oldflat).sum() / max(miss.sum(), 1) * 100:.0f} %)')
    # the occlusion of the vehicle's own shape (wheel arches, the bed, under the bumpers, the turret ring): the sheets'
    # occlusion channel was 1 everywhere (Meshy gave none)
    bpy.data.objects.remove(old)
    aimg = bpy.data.images.new(f'{k}_ao', res, res, alpha=False, float_buffer=False); aimg.colorspace_settings.name = 'Non-Color'; bn.image = aimg
    rb.use_selected_to_active = False; sc.cycles.samples = 64; sc.world = sc.world or bpy.data.worlds.new('ao')
    dims = new.dimensions; sc.world.light_settings.distance = max(dims) * 0.06     # (6 % of its length: Blender's 10 m darkened all of it)
    # (the parts themselves hidden from the rays: they lie exactly on the joined copy, and half of every ray met its twin -
    # a flat grey 0.5 on open panels)
    for o in meshes: o.hide_render = True
    activate(new); bpy.ops.object.bake(type='AO')
    for o in meshes: o.hide_render = False
    aimg.filepath_raw = f'{out}/{k}_ao.png'; aimg.file_format = 'PNG'; aimg.save()
    bpy.data.objects.remove(new)
    lean1 = {o.name: lean(o) for o in meshes}
    after = {o.name: (len(o.data.vertices) if o.type == 'MESH' else 0, tuple(round(v, 5) for v in o.matrix_world.translation)) for o in bpy.data.objects}
    moved = [n for n in before if before[n] != after.get(n)]
    for o in bpy.data.objects: o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=f'{out}/{k}.glb', export_format='GLB', use_selection=True, export_image_format='NONE',
                              export_materials='PLACEHOLDER', export_apply=True, export_yup=True, export_extras=False,
                              export_normals=True, export_tangents=True)
    log(k, 'parts', len(meshes), 'hard edges', sum(hard.values()), 'moved or changed', moved or 'none',
        'leaning faces', {n: f'{lean0[n] * 100:.0f}->{lean1[n] * 100:.0f}%' for n in lean0}, f'{time.time() - t0:.0f} s')

if __name__ == '__main__':
    a = sys.argv[sys.argv.index('--') + 1:]; src, out = a[0], a[1]; os.makedirs(out, exist_ok=True)
    for k in (a[2:] or ['kpv', 'zu23', 'btr']):
        try: run(k, src, out)
        except Exception as e:
            import traceback; log(k, 'FAILED', e); traceback.print_exc()
