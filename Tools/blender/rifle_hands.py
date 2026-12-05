# Polishes the player's Mixamo clips in Blender and renders them for review.
#
#   blender -b --factory-startup -P Tools/blender/rifle_hands.py -- <Soldier.fbx> <out_dir> <render_dir> <clip.fbx>:<role> ...
#
# role is one of
#   grip     both hands on the rifle (idle, walk, run): the firing hand wrapped round the pistol grip with the
#            trigger finger laid straight along the frame (trigger discipline), the thumb round the other side;
#            the support hand in a C under the handguard, thumb along its side
#   sprint   the firing hand on the grip as above, the free hand a runner's hand - loose, fingers lightly curled,
#            thumb resting on the index finger (not a clenched fist, not flat)
#
# The finger rotations of the clip are replaced by the held grip, with a little life left in them (a fraction of the
# clip's own finger motion is kept on top, so the hands are not frozen). Everything else in the clip is untouched.
# Each polished clip is written to <out_dir>/<clip name>.fbx (armature only, mixamorig: bone names, 30 fps), and a
# strip of close-ups of both hands, before and after, to <render_dir>/hands_<clip name>.png.
import bpy, sys, os, re, math
from mathutils import Vector, Euler, Quaternion

args = sys.argv[sys.argv.index("--") + 1:]
soldier, out_dir, render_dir, jobs = args[0], args[1], args[2], args[3:]
os.makedirs(out_dir, exist_ok=True); os.makedirs(render_dir, exist_ok=True)

FINGERS = ("Thumb", "Index", "Middle", "Ring", "Pinky")
KEEP = 0.15          # how much of the clip's own finger motion stays on top of the grip

# Curl per joint, in degrees about the finger's own bend axis (Mixamo finger bones bend about local X; positive
# closes towards the palm on both hands once the side is accounted for). Spread is about local Z.
#                      joint1 joint2 joint3   spread
GRIP_FIRING = {"Index": ((8, 4, 2), -4),            # straight along the receiver, off the trigger
               "Middle": ((62, 78, 40), 2),        # round the pistol grip
               "Ring": ((66, 82, 42), 5),
               "Pinky": ((70, 80, 40), 9),
               "Thumb": ((18, 32, 22), 0)}         # round the other side of the grip
GRIP_SUPPORT = {"Index": ((40, 46, 22), -3),        # a C under the handguard
                "Middle": ((48, 52, 26), 0),
                "Ring": ((52, 56, 28), 3),
                "Pinky": ((56, 58, 28), 7),
                "Thumb": ((10, 14, 10), 0)}         # along the side of the handguard
RUNNER = {"Index": ((22, 34, 16), -2),              # loose, lightly curled
          "Middle": ((28, 40, 20), 0),
          "Ring": ((32, 44, 22), 2),
          "Pinky": ((36, 46, 22), 5),
          "Thumb": ((12, 18, 12), 0)}


def clear():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    for a in list(bpy.data.actions): bpy.data.actions.remove(a)


def load(clip):
    """The soldier with the clip's motion on it (bone names brought to mixamorig:)."""
    clear()
    bpy.ops.import_scene.fbx(filepath=soldier)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=clip)
    src = next(o for o in set(bpy.data.objects) - before if o.type == "ARMATURE")
    act = src.animation_data.action
    for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o, do_unlink=True)
    act = rename(act)
    arm.animation_data_create(); arm.animation_data.action = act
    slot = getattr(act, "slots", None)
    if slot and len(slot): arm.animation_data.action_slot = act.slots[0]
    f0, f1 = (int(round(v)) for v in act.frame_range)
    bpy.context.scene.frame_start, bpy.context.scene.frame_end = f0, f1
    return arm, act, f0, f1


def fcurves(act):
    # Blender 4.4+ keeps curves in layered channelbags; older ones on the action
    if hasattr(act, "layers") and len(act.layers):
        for layer in act.layers:
            for strip in layer.strips:
                for bag in strip.channelbags: yield from bag.fcurves
    else:
        yield from act.fcurves


def rename(act):
    for fc in fcurves(act):
        fc.data_path = re.sub(r'mixamorig\d*:', 'mixamorig:', fc.data_path)
    return act


def bend_axes(arm, side, finger, j):
    """The finger joint's local bend and spread axes, found from the rest pose: bend is the local axis most nearly
    perpendicular to both the finger and the palm normal's... in practice Mixamo fingers bend about local X."""
    return Vector((1, 0, 0)), Vector((0, 0, 1))


def grip_rot(side, finger, j, table):
    curl, spread = table[finger]
    c = math.radians(curl[j - 1])
    s = math.radians(spread if j == 1 else 0)
    if finger == "Thumb":
        # the thumb closes across the palm: about its local Z on Mixamo rigs, mirrored per side
        q = Euler((0, 0, (-c if side == "Right" else c)), 'XYZ').to_quaternion()
    else:
        q = Euler((c, 0, (s if side == "Right" else -s)), 'XYZ').to_quaternion()
    return q


def polish(arm, act, f0, f1, role):
    """Replace the finger curves with the held grip (keeping KEEP of the clip's own motion)."""
    tables = {"Right": GRIP_FIRING, "Left": GRIP_SUPPORT if role == "grip" else RUNNER}
    pb = arm.pose.bones
    names = [f"mixamorig:{side}Hand{fi}{j}" for side in ("Left", "Right") for fi in FINGERS for j in (1, 2, 3)]
    # the clip's own finger rotations, frame by frame
    own = {n: [] for n in names if n in pb}
    for f in range(f0, f1 + 1):
        bpy.context.scene.frame_set(f)
        for n in own: own[n].append(pb[n].rotation_quaternion.copy())
    # their average: the clip's held hand shape, taken away so only its motion is kept
    mean = {}
    for n, qs in own.items():
        acc = Quaternion((0, 0, 0, 0))
        for q in qs: acc = Quaternion([a + (b if q.dot(qs[0]) >= 0 else -b) for a, b in zip(acc, q)])
        acc.normalize(); mean[n] = acc
    # the new curves
    for fc in list(fcurves(act)):
        if any(f'"{n}"' in fc.data_path for n in own) and "rotation" in fc.data_path:
            fc.keyframe_points.clear()
    for n, qs in own.items():
        side = "Right" if ":Right" in n else "Left"
        m = re.match(r"mixamorig:(Left|Right)Hand(\w+?)(\d)$", n); finger, j = m.group(2), int(m.group(3))
        g = grip_rot(side, finger, j, tables[side])
        b = pb[n]; b.rotation_mode = "QUATERNION"
        for i, f in enumerate(range(f0, f1 + 1)):
            life = Quaternion().slerp(mean[n].inverted() @ qs[i], KEEP)
            b.rotation_quaternion = g @ life
            b.keyframe_insert("rotation_quaternion", frame=f)


def hands_strip(arm, f0, f1, path):
    """Close-ups of the right and left hand at three moments of the clip (workbench, matcap-free studio light)."""
    s = bpy.context.scene
    s.render.engine = "BLENDER_WORKBENCH"
    s.display.shading.light = "STUDIO"; s.display.shading.color_type = "MATERIAL"
    s.display.shading.show_shadows = True; s.display.shading.show_cavity = True
    s.render.resolution_x, s.render.resolution_y = 420, 420
    s.render.film_transparent = False
    cam = bpy.data.cameras.new("c"); co = bpy.data.objects.new("c", cam); s.collection.objects.link(co); s.camera = co
    cam.lens = 85
    tiles = []
    for k, f in enumerate((f0, (f0 + f1) // 2, f0 + (f1 - f0) * 3 // 4)):
        s.frame_set(f)
        for side in ("Right", "Left"):
            hb = arm.pose.bones[f"mixamorig:{side}Hand"]
            mid = arm.matrix_world @ ((hb.head + arm.pose.bones[f"mixamorig:{side}HandMiddle2"].head) / 2)
            out = (arm.matrix_world.to_3x3() @ (hb.x_axis if side == "Right" else -hb.x_axis)).normalized()
            co.location = mid + out * 0.45 + Vector((0, 0, 0.05))
            co.rotation_euler = (mid - co.location).to_track_quat('-Z', 'Y').to_euler()
            p = f"{path}_{k}{side[0]}.png"; s.render.filepath = p
            bpy.ops.render.render(write_still=True); tiles.append(p)
    bpy.data.objects.remove(co, do_unlink=True)
    return tiles


def export(arm, path):
    for o in bpy.data.objects: o.select_set(o == arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE"}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0)


for job in jobs:
    clip, role = job.rsplit(":", 1)
    name = os.path.splitext(os.path.basename(clip))[0]
    arm, act, f0, f1 = load(clip)
    before = hands_strip(arm, f0, f1, os.path.join(render_dir, f"_b_{name}"))
    polish(arm, act, f0, f1, role)
    after = hands_strip(arm, f0, f1, os.path.join(render_dir, f"_a_{name}"))
    export(arm, os.path.join(out_dir, name + ".fbx"))
    print(f"[hands] {name}: {role}, frames {f0}-{f1}, before {len(before)} after {len(after)} tiles")
print("[hands] done")
