using UnityEngine;
using UnityEngine.AI;

// The owner's rule: no object passes through another - not a car through a wall, not a man through a shop's rack,
// not a door through a shelf. Only rounds, rockets, grenade fragments and the knife go into things (and do what
// they do there). Three guards keep it:
//   Clearance.Find   a vehicle is set down only where its whole body is clear of walls, railings, kerbs higher than a
//                    wheel, other cars and buildings (searched outwards on the walkable map, turning it if need be)
//   NoClip           on every vehicle and every man while he moves on his own: each frame (every other) what he
//                    overlaps is measured with the physics (ComputePenetration) and he is put back out of it - only
//                    sideways, so floors, kerbs and stairs carry on as before
//   BuildingDoor     the leaf stops where it meets something (see BuildingDoor.Blocked)
public static class Clearance
{
    static readonly Collider[] buf = new Collider[48];
    public static int Checked, Moved, NotFound;

    /// <summary>Is a box of these half extents (centre 'up' metres over the ground point, turned by 'rot') clear of
    /// everything solid but the ground under it, men and what is under 'ignore'?</summary>
    public static bool Fits(Vector3 ground, Quaternion rot, Vector3 half, Vector3 centre, Transform ignore = null)
    {
        // the bottom is raised 0.3 m: the road, the kerb and the slope under the wheels are not in the way
        var c = ground + rot * (centre + new Vector3(0, 0.15f, 0)); var h = new Vector3(half.x, Mathf.Max(0.05f, half.y - 0.15f), half.z);
        int n = Physics.OverlapBoxNonAlloc(c, h, buf, rot, ~(1 << 2), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = buf[i]; if (!col || (ignore && col.transform.IsChildOf(ignore))) continue;
            if (NoClip.IsMan(col)) continue;
            return false;
        }
        return true;
    }

    /// <summary>Do the four corners of the footprint stand on ground at the point's own height (within 25 cm)? The walk
    /// map also runs along the top of the sea wall and of kerbs: a vehicle set there would hang over the edge, half in
    /// the wall (the owner's screenshot of the truck in the Corniche wall).</summary>
    public static bool Level(Vector3 ground, Quaternion rot, Vector3 half, Vector3 centre, Transform ignore = null)
    {
        for (int i = 0; i < 4; i++)
        {
            var c = ground + rot * new Vector3(centre.x + ((i & 1) == 0 ? -1 : 1) * half.x * 0.9f, 0, centre.z + ((i & 2) == 0 ? -1 : 1) * half.z * 0.9f);
            int n = Physics.RaycastNonAlloc(c + Vector3.up * 1.5f, Vector3.down, hits, 3.5f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int k = 0; k < n; k++)
            {
                var col = hits[k].collider; if (ignore && col.transform.IsChildOf(ignore)) continue; if (NoClip.IsMan(col) || col.attachedRigidbody) continue;
                if (hits[k].point.y > best) best = hits[k].point.y;
            }
            if (float.IsNegativeInfinity(best) || Mathf.Abs(best - ground.y) > 0.25f) return false;
        }
        return true;
    }
    static readonly RaycastHit[] hits = new RaycastHit[12];

    /// <summary>The nearest point on the walkable map (from 'p' outwards, up to 'radius') where a vehicle of these
    /// half extents stands clear, turned as 'rot' or, failing that, a little either way. False if there is none.</summary>
    public static bool Find(ref Vector3 p, ref Quaternion rot, Vector3 half, Vector3 centre, Transform ignore, float radius = 24f)
    {
        Checked++;
        var start = p;
        for (float r = 0; r <= radius; r += r < 1f ? 1f : 1.5f)
        {
            int steps = r < 0.5f ? 1 : Mathf.Max(8, Mathf.RoundToInt(2 * Mathf.PI * r / 1.5f));
            for (int i = 0; i < steps; i++)
            {
                float a = i * Mathf.PI * 2f / steps;
                var q = start + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                if (!NavMesh.SamplePosition(q, out var nh, 2f, NavMesh.AllAreas)) continue;
                foreach (float turn in new[] { 0f, 12f, -12f, 25f, -25f, 90f, 180f })
                {
                    var rr = rot * Quaternion.Euler(0, turn, 0);
                    if (!Level(nh.position, rr, half, centre, ignore)) continue;            // all four wheels on the one surface
                    if (!Fits(nh.position, rr, half, centre, ignore)) continue;
                    if ((nh.position - start).sqrMagnitude > 0.04f || turn != 0f) Moved++;
                    p = nh.position; rot = rr; return true;
                }
            }
        }
        NotFound++; return false;
    }
}

public class NoClip : MonoBehaviour
{
    public enum Kind { Man, Vehicle }
    public Kind kind;
    public static int Pushes; public static float Deepest;
    Collider probe; NavMeshAgent agent; int phase;
    static readonly Collider[] buf = new Collider[32];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Pushes = 0; Deepest = 0; Clearance.Checked = Clearance.Moved = Clearance.NotFound = 0; }

    public static bool IsMan(Collider c) => c.GetComponentInParent<EnemyAI>() || c.GetComponentInParent<SeatedCrew>() || c.GetComponentInParent<SquadMateAI>() || c.GetComponentInParent<PlayerController>() || c is CharacterController;

    /// <summary>A man: a capsule of 0.28 m, from knee height to the top of the head.</summary>
    public static NoClip ForMan(GameObject g)
    {
        var n = g.GetComponent<NoClip>() ?? g.AddComponent<NoClip>(); n.kind = Kind.Man;
        var go = new GameObject("no-clip probe"); go.layer = 2; go.transform.SetParent(g.transform, false);
        var cap = go.AddComponent<CapsuleCollider>(); cap.isTrigger = true; cap.radius = 0.28f; cap.height = 1.25f; cap.center = new Vector3(0, 0.38f + 0.625f, 0);
        n.probe = cap; return n;
    }

    /// <summary>A vehicle: a box over its body, from wheel-hub height up.</summary>
    public static NoClip ForVehicle(GameObject g, Vector3 centre, Vector3 size)
    {
        var n = g.GetComponent<NoClip>() ?? g.AddComponent<NoClip>(); n.kind = Kind.Vehicle;
        var go = new GameObject("no-clip probe"); go.layer = 2; go.transform.SetParent(g.transform, false);
        var bc = go.AddComponent<BoxCollider>(); bc.isTrigger = true;
        bc.center = centre + new Vector3(0, 0.18f, 0); bc.size = new Vector3(size.x, Mathf.Max(0.2f, size.y - 0.36f), size.z);
        n.probe = bc;
        VehicleCrush.Attach(g, centre, size);          // benches and the like smashed, the wheels kept on the road
        return n;
    }

    VehicleCrush ram;
    void Awake() { agent = GetComponent<NavMeshAgent>(); phase = Random.Range(0, 2); }

    /// <summary>A vehicle's box from its own meshes (its gun and anything under 'skip' left out), in its own space.</summary>
    public static NoClip ForVehicle(GameObject g, Transform skip = null)
    {
        var t = g.transform; bool any = false; var b = new Bounds();
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh || (skip && mf.transform.IsChildOf(skip))) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var lp = t.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!any) { b = new Bounds(lp, Vector3.zero); any = true; } else b.Encapsulate(lp);
            }
        }
        if (!any) b = new Bounds(new Vector3(0, 0.9f, 0), new Vector3(1.9f, 1.6f, 4.6f));
        var size = Vector3.Scale(b.size, new Vector3(0.94f, 1f, 0.95f));           // mirrors and bumpers may brush past
        return ForVehicle(g, b.center, size);
    }

    /// <summary>Set the vehicle down where its body is clear of everything (searched outwards from where it is).</summary>
    public bool Settle(float radius = 24f)
    {
        if (kind != Kind.Vehicle || !(probe is BoxCollider bc)) return true;
        var p = transform.position; var rot = transform.rotation;
        bool ok = Clearance.Find(ref p, ref rot, bc.size * 0.5f, bc.center, transform, radius);
        if (!ok) { Debug.LogWarning($"[noclip] no clear ground for {name} within {radius} m of {transform.position}"); return false; }
        if (agent && agent.enabled) agent.Warp(p);
        transform.SetPositionAndRotation(p, rot);
        return true;
    }

    void LateUpdate()
    {
        if (!probe || ((Time.frameCount + phase) & 1) != 0) return;
        if (!agent) agent = GetComponent<NavMeshAgent>();
        if (kind == Kind.Vehicle && !ram) ram = GetComponent<VehicleCrush>();
        if (kind == Kind.Man)
        {
            // not while he is carried by something else: seated in a truck, in a scripted move, dead
            if (!agent || !agent.enabled || !agent.isOnNavMesh || GetComponent<SeatedCrew>()) return;
            var e = GetComponent<EnemyAI>(); if (e && e.IsDead) return;
        }
        var b = probe.bounds;
        int n = Physics.OverlapBoxNonAlloc(b.center, b.extents, buf, Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore);
        Vector3 push = Vector3.zero; float deep = 0;
        for (int i = 0; i < n; i++)
        {
            var c = buf[i]; if (!c || c.transform.IsChildOf(transform)) continue;
            if (IsMan(c)) continue;                                                 // men keep apart by their own steering
            if (kind == Kind.Vehicle && ram && ram.Breaks && LowWall.Piece(c)) continue;   // going through the low wall on purpose: it breaks (VehicleCrush)
            if (kind == Kind.Man && c.attachedRigidbody && !c.attachedRigidbody.isKinematic) continue;   // loose things he kicks
            if (!Physics.ComputePenetration(probe, probe.transform.position, probe.transform.rotation, c, c.transform.position, c.transform.rotation, out var dir, out float dist)) continue;
            dir.y = 0; if (dir.sqrMagnitude < 0.25f || dist < 0.015f) continue;     // floor and steps: not this guard's
            dir.Normalize();
            if (Vector3.Dot(push, dir) < dist) push += dir * (dist - Mathf.Max(0f, Vector3.Dot(push, dir)));
            deep = Mathf.Max(deep, dist);
        }
        if (push.sqrMagnitude < 0.0001f) return;
        push = Vector3.ClampMagnitude(push, 0.35f);
        if (agent && agent.enabled && agent.isOnNavMesh) agent.Move(push);
        else transform.position += push;
        Pushes++; Deepest = Mathf.Max(Deepest, deep);
    }
}
