using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Works out, from the map itself, where an enemy may be standing when he comes into the fight (EnemySpawner):
//   behind a car      the four sides of every parked car (children of "Cars", one BoxCollider each)
//   behind a barrier  round the concrete barriers, sandbag walls and rubble heaps of "City Detail"
//   behind a corner   where a building's street wall ends: one step round the corner, against the side wall
//   elevated          the edge of a roof or balcony 3-24 m up that looks down on the street
// Only physics and the walkable map are used, so the same code runs when the scene is generated (GameplaySetup)
// and, for a scene saved without spawn points, once when the game starts.
public static class EnemySpawnScan
{
    const int Mask = Physics.DefaultRaycastLayers;
    const QueryTriggerInteraction NoTrig = QueryTriggerInteraction.Ignore;
    const float Low = 0.45f;                    // a crouching man's cover must be solid at this height

    public static EnemySpawner.Point[] Build(Vector3[] street, out string summary)
    {
        Physics.SyncTransforms();
        var pts = new List<EnemySpawner.Point>();
        street ??= new Vector3[0];
        int car = Cars(pts), bar = Barriers(pts), cor = Corners(street, pts), up = Roofs(street, pts);
        summary = $"spawn points: {car + cor + bar} cover ({car} car, {cor} corner, {bar} barrier), {up} elevated, doorways at runtime";
        return pts.ToArray();
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    // a cover point: on the walkable map at street level, room to stand up, something solid close in front of
    // him at crouching height, and not on top of another point
    static bool Add(List<EnemySpawner.Point> pts, Vector3 p, Vector3 facing, EnemySpawner.Kind kind, float spacing)
    {
        if (!NavMesh.SamplePosition(p, out var h, 1.5f, NavMesh.AllAreas)) return false;
        var q = h.position;
        if (Flat(q, p) > 0.45f || q.y < -0.3f || q.y > 0.8f) return false;
        if (Physics.CheckCapsule(q + Vector3.up * 0.5f, q + Vector3.up * 1.5f, 0.28f, Mask, NoTrig)) return false;
        facing.y = 0; if (facing.sqrMagnitude < 1e-4f) return false; facing.Normalize();
        if (!Physics.Raycast(q + Vector3.up * Low, facing, 1.7f, Mask, NoTrig)) return false;
        foreach (var o in pts) if (o.kind != EnemySpawner.Kind.Elevated && (o.pos - q).sqrMagnitude < spacing * spacing) return false;
        pts.Add(new EnemySpawner.Point { pos = q, facing = facing, kind = kind });
        return true;
    }

    static int Cars(List<EnemySpawner.Point> pts)
    {
        Transform holder = null;
        var detail = GameObject.Find("City Detail"); if (detail) holder = detail.transform.Find("Cars");
        if (!holder) { var g = GameObject.Find("Cars"); if (g) holder = g.transform; }
        if (!holder) return 0;
        int n = 0;
        foreach (Transform c in holder)
        {
            if (!c.gameObject.activeInHierarchy || !c.TryGetComponent<BoxCollider>(out var bc)) continue;
            var ctr = c.TransformPoint(bc.center); var half = Vector3.Scale(bc.size, c.lossyScale) * 0.5f;
            var right = c.right; right.y = 0; right.Normalize(); var fwd = c.forward; fwd.y = 0; fwd.Normalize();
            float ground = ctr.y - Mathf.Abs(half.y) + 0.2f;
            for (int k = 0; k < 4; k++)
            {
                var dir = k == 0 ? right : k == 1 ? -right : k == 2 ? fwd : -fwd;
                float ext = Mathf.Abs(k < 2 ? half.x : half.z);
                var p = ctr + dir * (ext + 0.6f); p.y = ground;
                if (Add(pts, p, -dir, EnemySpawner.Kind.CoverCar, 1.6f)) n++;
            }
        }
        return n;
    }

    // the barriers, sandbag walls and rubble heaps are merged into one collider per 64 m square: walk a 1 m grid
    // over each and keep the places that have the thing within arm's reach at crouching height
    static int Barriers(List<EnemySpawner.Point> pts)
    {
        var root = GameObject.Find("City Detail"); if (!root) return 0;
        int n = 0;
        foreach (var mc in root.GetComponentsInChildren<MeshCollider>())
        {
            var nm = mc.name;
            if (!nm.StartsWith("Detail_Barrier") && !nm.StartsWith("Detail_Sandbag") && !nm.StartsWith("Detail_RubbleHeap")) continue;
            var b = mc.bounds;
            for (float x = b.min.x - 1f; x <= b.max.x + 1f; x += 1f)
                for (float z = b.min.z - 1f; z <= b.max.z + 1f; z += 1f)
                {
                    var p = new Vector3(x, b.center.y, z);
                    if (!NavMesh.SamplePosition(p, out var h, b.extents.y + 0.8f, NavMesh.AllAreas) || Flat(h.position, p) > 0.4f) continue;
                    var o = h.position + Vector3.up * Low;
                    for (int k = 0; k < 8; k++)
                    {
                        var dir = Quaternion.Euler(0, k * 45f, 0) * Vector3.forward;
                        if (!mc.Raycast(new Ray(o, dir), out var hit, 1.3f) || hit.distance < 0.35f) continue;
                        if (Add(pts, h.position, dir, EnemySpawner.Kind.CoverBarrier, 3f)) n++;
                        break;
                    }
                }
        }
        return n;
    }

    // from every street spot look round for building walls; follow each wall both ways to where it ends; the
    // place one step round that corner, against the side wall, is hidden from most of the street
    static int Corners(Vector3[] street, List<EnemySpawner.Point> pts)
    {
        int n = 0;
        foreach (var s in street)
            for (int k = 0; k < 12; k++)
            {
                var d = Quaternion.Euler(0, k * 30f, 0) * Vector3.forward;
                var o = s + Vector3.up * 1.2f;
                if (!Physics.Raycast(o, d, out var w, 30f, Mask, NoTrig) || Mathf.Abs(w.normal.y) > 0.3f) continue;
                // a building, not a car or a kiosk: the wall goes on up
                if (!Physics.Raycast(o + Vector3.up * 2.3f, d, out var w2, w.distance + 1.5f, Mask, NoTrig) || Mathf.Abs(w2.distance - w.distance) > 1.5f) continue;
                var nrm = w.normal; nrm.y = 0; nrm.Normalize(); var t = new Vector3(-nrm.z, 0, nrm.x);
                for (int sign = -1; sign <= 1; sign += 2)
                    for (float a = 0.5f; a <= 14f; a += 0.5f)
                    {
                        var q = w.point + t * (sign * a) + nrm * 0.6f;
                        if (Physics.Raycast(q, -nrm, 1.2f, Mask, NoTrig)) continue;          // still wall
                        var c = w.point + t * (sign * (a + 0.55f)) - nrm * 1.0f; c.y = s.y + 0.2f;
                        if (Add(pts, c, -t * sign, EnemySpawner.Kind.CoverCorner, 4f)) n++;
                        break;
                    }
            }
        return n;
    }

    // from every street spot walk outwards in twelve directions, looking straight down: the first thing 3-24 m
    // above the street is a roof or balcony edge. A man can stand 0.7 m in from it if the surface is flat and
    // clear there and he can see at least two street spots from it
    static int Roofs(Vector3[] street, List<EnemySpawner.Point> pts)
    {
        int n = 0;
        foreach (var s in street)
            for (int k = 0; k < 12; k++)
            {
                var d = Quaternion.Euler(0, k * 30f + 15f, 0) * Vector3.forward;
                for (float a = 3f; a <= 30f; a += 0.75f)
                {
                    float hgt = Height(s + d * a, s.y);
                    if (hgt < 3f) continue;                     // street, a car, a low wall
                    if (hgt > 24f) break;                       // too high to fight from
                    float lo = a - 0.75f, hi = a;               // the edge is between these two: close in on it
                    for (int i = 0; i < 3; i++) { float mid = (lo + hi) / 2; if (Height(s + d * mid, s.y) < 3f) lo = mid; else hi = mid; }
                    float up = Height(s + d * (hi + 0.7f), s.y), top = s.y + up;
                    var side = new Vector3(-d.z, 0, d.x) * 0.35f;
                    if (up >= 3f && up <= 24f && RoofAt(s + d * (hi + 0.7f), top, out var r) && RoofAt(r + side, r.y, out _) && RoofAt(r - side, r.y, out _)
                        && !Physics.CheckCapsule(r + Vector3.up * 0.45f, r + Vector3.up * 1.6f, 0.3f, Mask, NoTrig) && Overlooks(r, street))
                    {
                        bool near = false;
                        foreach (var o in pts) if (o.kind == EnemySpawner.Kind.Elevated && (o.pos - r).sqrMagnitude < 36f) { near = true; break; }
                        if (!near) { pts.Add(new EnemySpawner.Point { pos = r, facing = -d, kind = EnemySpawner.Kind.Elevated }); n++; }
                    }
                    break;
                }
            }
        return n;
    }

    // how high the first thing under the sky stands above the street at p (0 if nothing)
    static float Height(Vector3 p, float street)
    {
        return Physics.Raycast(new Vector3(p.x, street + 40f, p.z), Vector3.down, out var hit, 60f, Mask, NoTrig) ? hit.point.y - street : 0f;
    }

    // a flat surface at about height y under p
    static bool RoofAt(Vector3 p, float y, out Vector3 on)
    {
        on = default;
        if (!Physics.Raycast(new Vector3(p.x, y + 2.5f, p.z), Vector3.down, out var hit, 4f, Mask, NoTrig)) return false;
        if (Mathf.Abs(hit.point.y - y) > 0.3f || hit.normal.y < 0.9f) return false;
        on = hit.point; return true;
    }

    static bool Overlooks(Vector3 r, Vector3[] street)
    {
        int seen = 0; var from = r + Vector3.up * 1.55f;
        foreach (var s in street)
        {
            float d = Flat(s, r); if (d < 10f || d > 55f) continue;
            if (!Physics.Linecast(from, s + Vector3.up * 1.2f, Mask, NoTrig) && ++seen >= 2) return true;
        }
        return false;
    }
}
