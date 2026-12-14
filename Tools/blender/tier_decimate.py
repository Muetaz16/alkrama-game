# Decimation in tiers, each with its own triangle budget (14 Dec 2026).
# A Meshy weapon of 0.5-1.4 M triangles cut to ~40 thousand in one decimate leaves the zone the eye looks along at 3-4 % of
# its source: the diopter ring a broken pentagon, the rail teeth a wavy ribbon, the cover crumpled - and a vertex-group weight
# cannot help (it orders the collapses, it cannot lend triangles). Here every vertex gets a class, each class a budget, and
# each class is decimated alone while the others are frozen (weight 0 with factor 1000: their own edges and the shared border
# cost 1000-2000 times more), so the borders stay where they were. Classes in use:
#   0 the rest of the gun      1 the top, from behind the rear sight to the front sight      2 the two sights
#   3 the magazine (the NATO rifles: left to the free rate it came out at 300-600 triangles, a faceted box in the reload)
# `classes(ob)` returns an int per vertex of ob.data, from its current coordinates; it is called again before every pass.
import bpy
import numpy as np

def unity_classes(U, rear, front, sight_r=0.045, front_r=0.03, half=0.065, top_y=None):
    """Classes from game-space positions U (n x 3, x right, y up, z muzzle) and the two sight anchors."""
    rear = np.asarray(rear, float); front = np.asarray(front, float)
    ty = (rear[1] - 0.05) if top_y is None else top_y
    zone = (U[:, 1] > ty) & (U[:, 2] > rear[2] - 0.07) & (U[:, 2] < front[2] + 0.04) & (np.abs(U[:, 0]) < half)
    sights = (np.linalg.norm(U - rear, axis=1) < sight_r) | (np.linalg.norm(U - front, axis=1) < front_r)
    return np.where(sights, 2, np.where(zone, 1, 0))

def coords(ob):
    n = len(ob.data.vertices); co = np.empty(n * 3); ob.data.vertices.foreach_get('co', co); return co.reshape(-1, 3)

def counts(ob, cls, n_cls):
    me = ob.data; me.calc_loop_triangles(); nt = len(me.loop_triangles)
    tv = np.empty(nt * 3, dtype=np.int64); me.loop_triangles.foreach_get('vertices', tv)
    tc = cls[tv.reshape(-1, 3)].max(1)
    return [int((tc == t).sum()) for t in range(n_cls)]

def run(ob, key, classes, budgets):
    n_cls = len(budgets)
    print(f"  [{key}] tiers before: {counts(ob, classes(ob), n_cls)} -> budgets {list(budgets)}", flush=True)
    for t in range(n_cls):
        cls = classes(ob); cnt = counts(ob, cls, n_cls); total = sum(cnt)
        if cnt[t] <= budgets[t] * 1.05: continue
        vg = ob.vertex_groups.get("tier") or ob.vertex_groups.new(name="tier")
        vg.add([int(i) for i in np.nonzero(cls != t)[0]], 0.0, 'REPLACE')
        vg.add([int(i) for i in np.nonzero(cls == t)[0]], 1.0, 'REPLACE')
        dm = ob.modifiers.new('dec', 'DECIMATE'); dm.use_collapse_triangulate = True
        dm.vertex_group = "tier"; dm.vertex_group_factor = 1000.0
        dm.ratio = (total - (cnt[t] - budgets[t])) / float(total)
        bpy.ops.object.modifier_apply(modifier=dm.name)
        ob.vertex_groups.remove(ob.vertex_groups["tier"])
        print(f"  [{key}] tier {t}: {cnt} -> {counts(ob, classes(ob), n_cls)}", flush=True)
    tm = ob.modifiers.new('tri', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier=tm.name)
