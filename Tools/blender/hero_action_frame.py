# The hero as a frame from an action film (owner, Dec 2026): a LOOK-DEV scene of the whole man, not a change to the game.
#   blender -b --factory-startup -P Tools/blender/hero_action_frame.py -- <AlKarama_Hero.blend> <out dir> [samples: 128] [arms down, degrees: 35] [only shots starting: face]
# <AlKarama_Hero.blend> is what Assets/Editor/HeroExport.cs + Tools/blender/hero_to_fbx.py write (the game's own mesh,
# bones, weights, UVs and textures; give Unity  -heroOut <folder>  so the Desktop export is not written over).
# Nothing here goes back into the game and no point of his mesh is moved: the file is opened, posed with his own
# bones, lit, shaded and SAVED UNDER A NEW NAME in <out dir>. What the game shows comes, as before, from
# Tools/hero_head.py (face), Tools/hero_uniform.py (cloth, forearms) and Assets/Editor/HeroFit.cs (body).
#   pose      his arms lowered from the bind pose (a T) to an A, by his own upper-arm bones: the weights do the rest
#   skin      (the head's material) subsurface, thin and red-weighted, never on hair; roughness from the game's own
#             smoothness map (the head texture's alpha: a little glossier on the nose, cheekbones and forehead, wet
#             lips and eyes, dull hair and under the nose) with a faint break-up on top; pores as a bump; no coat
#   cloth     (every other material) matt ripstop: roughness 0.82-0.92 with a 2.5 mm grid of ribs as a bump, a little sheen
#   light     key from the side and above (warm), a low cool fill held far under it, a hard rim from behind on the key's
#             far side and a soft kicker on the other: head, shoulders and arms stand off the dark behind him
#   picture   Cycles, AgX with a medium-high contrast look, depth of field on the eyes
#   face      two 85 mm shots of his head for checking against his photographs: straight on and at 90 deg (from the fill's side: the key models the profile)
# Writes <out>/action_full.png, action_medium.png, action_close.png, face_front.png, face_side.png and
# <out>/hero_action_frame.blend.
import bpy, sys, os, math
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = a[0], a[1]
SAMPLES = int(a[2]) if len(a) > 2 else 128
ARMS = float(a[3]) if len(a) > 3 else 35.0
ONLY = a[4] if len(a) > 4 else ""          # e.g. "face": only the shots whose name starts with it
os.makedirs(OUT, exist_ok=True)
if os.path.abspath(os.path.dirname(SRC)) == os.path.abspath(OUT): raise SystemExit("[action] the out dir must not be the export's own folder")
bpy.ops.wm.open_mainfile(filepath=SRC)
sc = bpy.context.scene
body = max((o for o in bpy.data.objects if o.type == 'MESH'), key=lambda o: len(o.data.vertices))
arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)

# his face at rest: every shape key at nothing (a key left on by the export would shut his eyes)
if body.data.shape_keys:
    for kb in body.data.shape_keys.key_blocks[1:]: kb.value = 0.0
    print('[action] shape keys at rest:', [kb.name for kb in body.data.shape_keys.key_blocks[1:]])
# ---- the pose: T to A ----
if arm and ARMS:
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='POSE'); done = []
    for pb in arm.pose.bones:
        n = pb.name.lower().replace("mixamorig:", "")
        if n not in ("leftarm", "rightarm"): continue
        head = arm.matrix_world @ pb.head; along = (arm.matrix_world @ pb.tail) - head
        ang = math.radians(ARMS) * (1.0 if along.x > 0 else -1.0)          # (about the axis that runs front to back: the hand goes down)
        R = Matrix.Translation(head) @ Matrix.Rotation(ang, 4, 'Y') @ Matrix.Translation(-head)
        pb.matrix = arm.matrix_world.inverted() @ R @ arm.matrix_world @ pb.matrix; bpy.context.view_layer.update(); done.append(pb.name)
    bpy.ops.object.mode_set(mode='OBJECT'); print(f"[action] arms lowered {ARMS:.0f} deg by {done}")
dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); pts = [ev.matrix_world @ v.co for v in ev.data.vertices]
top = max(p.z for p in pts); low = min(p.z for p in pts); cx = sum(p.x for p in pts) / len(pts)
eye = Vector((cx, min(p.y for p in pts if p.z > top - 0.2), top - 0.115))
print(f"[action] {body.name}: {len(pts)} points, {low:.3f} to {top:.3f} m ({top - low:.3f} m tall)")
# which way his face looks: from the middle of his head to the tip of his nose (the scan's head is not square to the body)
hd = [p for p in pts if p.z > top - 0.26]; hc = sum(hd, Vector()) / len(hd)
nose = min((p for p in hd if eye.z - 0.07 < p.z < eye.z + 0.01 and abs(p.x - hc.x) < 0.06), key=lambda p: p.y)
face_yaw = math.degrees(math.atan2(nose.x - hc.x, hc.y - nose.y))
eye = Vector((nose.x, nose.y, eye.z))
print(f"[action] his face looks {face_yaw:+.1f} deg off straight ahead")

# ---- materials ----
def bsdf_of(m): return next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None) if m and m.node_tree else None
def base_tex(m):
    b = bsdf_of(m)
    if not b or not b.inputs["Base Color"].is_linked: return None
    n = b.inputs["Base Color"].links[0].from_node
    return n if n.type == 'TEX_IMAGE' and n.image else None
def put(b, name, v):
    if name in b.inputs:
        try: b.inputs[name].default_value = v
        except Exception: pass
def is_head(m): t = base_tex(m); return bool(t) and ("head" in t.image.name.lower() or m.name == "PlayerBody")
skins = cloths = 0
for m in body.data.materials:
    b = bsdf_of(m)
    if not b: continue
    N = m.node_tree.nodes; L = m.node_tree.links; t = base_tex(m)
    def node(kind, x, y, **kw):
        n = N.new(kind); n.location = (x, y)
        for k, v in kw.items(): setattr(n, k, v)
        return n
    co = node("ShaderNodeTexCoord", -1500, -500)
    old_normal = b.inputs["Normal"].links[0].from_socket if b.inputs["Normal"].is_linked else None
    for l in list(b.inputs["Roughness"].links): L.remove(l)
    if is_head(m):
        t.image.alpha_mode = 'CHANNEL_PACKED'          # (its alpha is the game's smoothness, not coverage)
        lum = node("ShaderNodeRGBToBW", -900, 500); L.new(t.outputs["Color"], lum.inputs[0])
        hair = node("ShaderNodeMapRange", -700, 500); hair.interpolation_type = 'SMOOTHSTEP'; hair.inputs["From Min"].default_value = 0.09; hair.inputs["From Max"].default_value = 0.035; L.new(lum.outputs[0], hair.inputs["Value"])
        skin = node("ShaderNodeMath", -500, 500, operation='SUBTRACT'); skin.inputs[0].default_value = 1.0; L.new(hair.outputs[0], skin.inputs[1])
        vor = node("ShaderNodeTexVoronoi", -1250, -500); vor.feature = 'DISTANCE_TO_EDGE'; vor.inputs["Scale"].default_value = 2600.0; L.new(co.outputs["Object"], vor.inputs["Vector"])
        noi = node("ShaderNodeTexNoise", -1250, -750); noi.inputs["Scale"].default_value = 260.0; noi.inputs["Detail"].default_value = 6.0; L.new(co.outputs["Object"], noi.inputs["Vector"])
        bump = node("ShaderNodeBump", -450, -350); bump.inputs["Distance"].default_value = 0.00012
        st = node("ShaderNodeMath", -650, -450, operation='MULTIPLY'); st.inputs[1].default_value = 0.55; L.new(skin.outputs[0], st.inputs[0]); L.new(st.outputs[0], bump.inputs["Strength"]); L.new(vor.outputs["Distance"], bump.inputs["Height"])
        if old_normal: L.new(old_normal, bump.inputs["Normal"])
        L.new(bump.outputs["Normal"], b.inputs["Normal"])
        # the game's smoothness (alpha) to roughness: skin's 0.29-0.39 to 0.52-0.44, the lips' and eyes' wet to 0.30-0.10
        sm = node("ShaderNodeMapRange", -850, 250); sm.inputs["From Min"].default_value = 0.25; sm.inputs["From Max"].default_value = 0.85
        sm.inputs["To Min"].default_value = 0.55; sm.inputs["To Max"].default_value = 0.08; L.new(t.outputs["Alpha"], sm.inputs["Value"])
        jit = node("ShaderNodeMapRange", -850, 50); jit.inputs["To Min"].default_value = -0.03; jit.inputs["To Max"].default_value = 0.03; L.new(noi.outputs[0], jit.inputs["Value"])
        rs = node("ShaderNodeMath", -650, 150, operation='ADD', use_clamp=True); L.new(sm.outputs[0], rs.inputs[0]); L.new(jit.outputs[0], rs.inputs[1])
        rm = node("ShaderNodeMix", -450, 150); rm.data_type = 'FLOAT'; L.new(hair.outputs[0], rm.inputs[0]); L.new(rs.outputs[0], rm.inputs[2]); rm.inputs[3].default_value = 0.74; L.new(rm.outputs[0], b.inputs["Roughness"])
        ss = node("ShaderNodeMath", -450, 350, operation='MULTIPLY'); ss.inputs[1].default_value = 0.07; L.new(skin.outputs[0], ss.inputs[0])
        if "Subsurface Weight" in b.inputs: L.new(ss.outputs[0], b.inputs["Subsurface Weight"])
        put(b, "Subsurface Radius", (1.0, 0.35, 0.18)); put(b, "Subsurface Scale", 0.003); put(b, "Specular IOR Level", 0.42); put(b, "Coat Weight", 0.0); put(b, "Metallic", 0.0)
        try: b.subsurface_method = 'RANDOM_WALK_SKIN'
        except Exception: pass
        skins += 1
    else:
        # ripstop: a square grid of ribs every 2.5 mm, in the body's own space; matt, with the faint sheen of woven cloth
        sep = node("ShaderNodeSeparateXYZ", -1300, -500); L.new(co.outputs["Object"], sep.inputs[0]); ribs = []
        for k, ax in enumerate("XYZ"):
            w = node("ShaderNodeTexWave", -1100, -400 - 200 * k); w.wave_type = 'BANDS'; w.bands_direction = ax; w.inputs["Scale"].default_value = 400.0; w.inputs["Distortion"].default_value = 0.0
            L.new(co.outputs["Object"], w.inputs["Vector"]); ribs.append(w)
        mx1 = node("ShaderNodeMath", -900, -500, operation='MAXIMUM'); L.new(ribs[0].outputs["Fac"], mx1.inputs[0]); L.new(ribs[1].outputs["Fac"], mx1.inputs[1])
        mx2 = node("ShaderNodeMath", -750, -500, operation='MAXIMUM'); L.new(mx1.outputs[0], mx2.inputs[0]); L.new(ribs[2].outputs["Fac"], mx2.inputs[1])
        bump = node("ShaderNodeBump", -450, -350); bump.inputs["Distance"].default_value = 0.00008; bump.inputs["Strength"].default_value = 0.35; L.new(mx2.outputs[0], bump.inputs["Height"])
        if old_normal: L.new(old_normal, bump.inputs["Normal"])
        L.new(bump.outputs["Normal"], b.inputs["Normal"])
        noi = node("ShaderNodeTexNoise", -1100, 150); noi.inputs["Scale"].default_value = 40.0; L.new(co.outputs["Object"], noi.inputs["Vector"])
        rs = node("ShaderNodeMapRange", -650, 150); rs.inputs["To Min"].default_value = 0.82; rs.inputs["To Max"].default_value = 0.92; L.new(noi.outputs[0], rs.inputs["Value"]); L.new(rs.outputs[0], b.inputs["Roughness"])
        put(b, "Sheen Weight", 0.25); put(b, "Sheen Roughness", 0.5); put(b, "Specular IOR Level", 0.30); put(b, "Coat Weight", 0.0); put(b, "Metallic", 0.0)
        if "Subsurface Weight" in b.inputs and not b.inputs["Subsurface Weight"].is_linked: put(b, "Subsurface Weight", 0.0)
        cloths += 1
for p in body.data.polygons: p.use_smooth = True
print(f"[action] materials: {skins} skin, {cloths} cloth and kit")

# ---- the picture ----
sc.render.engine = 'CYCLES'; sc.cycles.samples = SAMPLES; sc.cycles.use_denoising = True
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for kind in ('OPTIX', 'CUDA', 'HIP', 'ONEAPI'):
        try:
            prefs.compute_device_type = kind; prefs.get_devices()
            if any(d.type == kind for d in prefs.devices):
                for d in prefs.devices: d.use = d.type == kind
                sc.cycles.device = 'GPU'; print("[action] rendering on", kind); break
        except Exception: continue
except Exception as ex: print("[action] CPU render:", ex)
sc.view_settings.view_transform = 'AgX'
for look in ('AgX - Medium High Contrast', 'Medium High Contrast'):
    try: sc.view_settings.look = look; break
    except Exception: pass
sc.view_settings.exposure = 0.0
w = sc.world or bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes.get("Background")
if bg: bg.inputs[0].default_value = (0.010, 0.013, 0.018, 1); bg.inputs[1].default_value = 1.0          # a cold near-black: the rim reads against it
for o in [o for o in bpy.data.objects if o.type in ('LIGHT', 'CAMERA')]: bpy.data.objects.remove(o, do_unlink=True)
# the ground he stands on: dark, rough, only there to take his shadow and give the frame a floor
bpy.ops.mesh.primitive_plane_add(size=30, location=(cx, 0, low)); gr = bpy.context.active_object; gr.name = "Ground"
gm = bpy.data.materials.new("Ground"); gm.use_nodes = True; gb = bsdf_of(gm); gb.inputs["Base Color"].default_value = (0.035, 0.034, 0.032, 1); gb.inputs["Roughness"].default_value = 0.85; gr.data.materials.append(gm)

chest = Vector((cx, 0, low + (top - low) * 0.74))
def lamp(name, loc, power, size, colour, at=None, spread=None):
    d = bpy.data.lights.new(name, 'AREA'); d.energy = power; d.size = size; d.color = colour
    if spread is not None:
        try: d.spread = math.radians(spread)
        except Exception: pass
    o = bpy.data.objects.new(name, d); sc.collection.objects.link(o); o.location = loc
    o.rotation_euler = ((at or chest) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); return o
# (he faces -Y; the camera stands in front of him)
lamp("Key", (cx + 1.7, -1.9, top + 0.55), 120, 0.9, (1.0, 0.94, 0.86), at=eye)                 # 45 deg to his side, above: one side of his face lit, the other falling off
lamp("Fill", (cx - 2.2, -2.0, low + 1.1), 12, 2.4, (0.78, 0.88, 1.0))                          # a tenth of the key, cool, large: the shadows keep their depth
lamp("Rim", (cx - 1.4, 2.1, top + 0.5), 105, 0.35, (0.80, 0.90, 1.0), at=eye, spread=70)       # hard, from behind on the fill's side: the line of his head, shoulder and arm
lamp("Kicker", (cx + 1.9, 1.7, low + 1.3), 55, 0.8, (1.0, 0.90, 0.78), spread=90)             # soft, warm, from behind on the key's side: the other arm off the dark

cd = bpy.data.cameras.new("Action"); cam = bpy.data.objects.new("Action", cd); sc.collection.objects.link(cam); sc.camera = cam
cd.dof.use_dof = True
sc.render.resolution_percentage = 100; sc.render.film_transparent = False
shots = (("full", 50, Vector((cx, 0, low + (top - low) * 0.52)), 4.6, -14.0, 0.00, 5.6, (900, 1400)),
         ("medium", 85, Vector((cx, 0, low + (top - low) * 0.80)), 3.4, 22.0, 0.05, 4.0, (1100, 1100)),
         ("close", 110, eye + Vector((0, 0, -0.03)), 1.9, 28.0, 0.02, 2.8, (1000, 1200)),
         # for checking against his photographs: 85 mm, level with his eyes, straight on and at 90 deg from the fill's side;
         # stopped down so the whole head is sharp
         ("face_front", 85, eye + Vector((0, 0.06, -0.04)), 1.45, face_yaw, 0.0, 8.0, (1000, 1200)),
         ("face_side", 85, eye + Vector((0, 0.09, -0.04)), 1.45, face_yaw - 90.0, 0.0, 8.0, (1000, 1200)))
for name, lens, aim, dist, yaw, up, fstop, res in shots:
    if ONLY and not name.startswith(ONLY): continue
    sc.view_settings.exposure = -0.5 if name.startswith("face") else 0.0          # (close and square on, the key fills more of the face)
    r = math.radians(yaw); cd.lens = lens; cam.location = aim + Vector((math.sin(r) * dist, -math.cos(r) * dist, up))
    cam.rotation_euler = (aim - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cd.dof.focus_distance = (eye - cam.location).length; cd.dof.aperture_fstop = fstop
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = os.path.join(OUT, (name if name.startswith("face") else f"action_{name}") + ".png")
    bpy.ops.render.render(write_still=True); print("[action] wrote", sc.render.filepath)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "hero_action_frame.blend"))
print(f"[action] saved {os.path.join(OUT, 'hero_action_frame.blend')}; the export '{SRC}' and the game's mesh were not changed")
