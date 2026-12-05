using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// The owner's rule: a military truck or an armoured carrier that drives into a street bench - wood or concrete - breaks
// it to pieces. The truck takes a dent where it struck; the BTR is not marked. In no case does a vehicle ride up on to
// the bench (the walk map is baked over its seat, and the drive used to lift the truck on to it - the owner's picture).
// Two parts, on every vehicle that drives itself (added with its NoClip box):
//   the sweep      ahead of the body, from the road to a metre up: anything small, low and fixed that is not a car,
//                  a rock, a man or a kerb (a bench, a block, a bollard) is smashed - planks or lumps of concrete
//                  thrown forward, dust, the crack of it - and gone
//   the road       the body is kept at the height of the road under its four wheels (the walk map's height over a
//                  bench is not the road): the agent's offset is set so the wheels stay on the asphalt
public class VehicleCrush : MonoBehaviour
{
    public static int Smashed, Dents;
    [System.NonSerialized] public bool Armour;          // armour without a BtrUnit (the wall probe's hull)
    /// <summary>Driven straight on by a script (VehicleRam), its agent off: the speed it is going at.</summary>
    [System.NonSerialized] public float RamSpeed;
    public bool Ramming => RamSpeed > 0.1f;
    /// <summary>Going fast enough to break the low wall (under it, the wall stops it).</summary>
    public bool Breaks => known && RamSpeed >= LowWall.BreakSpeed(kind == Kind.Armour, kind == Kind.Military);
    public static string Last = "";
    enum Kind { Armour, Military, Car }
    Kind kind; bool known; Vector3 centre, size; NavMeshAgent agent; float rideHeight = float.NaN, b0;
    static readonly Collider[] buf = new Collider[24];
    static readonly RaycastHit[] hits = new RaycastHit[12];
    const int Mask = ~(1 << 2);
    readonly Dictionary<MeshFilter, Mesh> dented = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Smashed = Dents = 0; Last = ""; }

    public static void Attach(GameObject g, Vector3 centre, Vector3 size)
    {
        var v = g.GetComponent<VehicleCrush>() ?? g.AddComponent<VehicleCrush>(); v.centre = centre; v.size = size;
    }

    void Start() { agent = GetComponent<NavMeshAgent>(); if (agent) b0 = agent.baseOffset; }

    void LateUpdate()
    {
        if (!known) { kind = GetComponent<BtrUnit>() || Armour ? Kind.Armour : GetComponent<Technical>() ? Kind.Military : Kind.Car; known = true; }
        if (!agent) { agent = GetComponent<NavMeshAgent>(); if (agent) b0 = agent.baseOffset; }
        bool driving = agent && agent.enabled && agent.isOnNavMesh;
        float speed = driving ? agent.velocity.magnitude : RamSpeed;
        if (speed > 0.25f) Sweep(speed);
        if (driving) KeepOnRoad();
    }

    // ---------------------------------------------------------------------------------------------------------
    /// <summary>Street furniture: small, low and fixed - not a car, a rock, a man, a kerb or a building.</summary>
    bool Furniture(Collider c)
    {
        if (!c || c.isTrigger || c.attachedRigidbody || c.transform.IsChildOf(transform) || NoClip.IsMan(c)) return false;
        var b = c.bounds; float lo = transform.position.y;
        if (b.size.y < 0.18f || b.size.y > 1.15f || Mathf.Max(b.size.x, b.size.z) > 3.6f || Mathf.Min(b.size.x, b.size.z) > 1.4f) return false;
        if (b.min.y < lo - 0.35f || b.min.y > lo + 0.45f) return false;
        for (var t = c.transform; t; t = t.parent)
        {
            var n = t.name;
            if (n == "Cars" || n.StartsWith("saloon") || n.StartsWith("sedan") || n.StartsWith("suv") || n.Contains("Boulder") || n.Contains("Rubble") || n.Contains("Sandbag")
                || n.Contains("trash") || n.Contains("Kerb") || n.Contains("Median") || n.Contains("Balustrade") || n.Contains("Wall") || n.Contains("Interior")
                || t.GetComponent<Technical>() || t.GetComponent<BtrUnit>() || t.GetComponent<CarBomb>() || t.GetComponent<Damageable>()) return false;
        }
        return true;
    }

    void Sweep(float speed)
    {
        var rot = transform.rotation;
        float reach = 0.5f + Mathf.Min(1.2f, speed * 0.15f);
        var c = transform.TransformPoint(new Vector3(centre.x, 0.55f, centre.z + size.z * 0.25f + reach * 0.5f));
        var half = new Vector3(size.x * 0.5f, 0.45f, size.z * 0.25f + reach * 0.5f);
        int n = Physics.OverlapBoxNonAlloc(c, half, buf, rot, Mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            // the low wall round the lighthouse field (LowWall): broken at the speed for this kind of vehicle
            var lw = LowWall.Piece(buf[i]);
            if (lw)
            {
                if (lw.Down || speed < LowWall.BreakSpeed(kind == Kind.Armour, kind == Kind.Military)) continue;
                LowWall.Break(lw, transform.forward, speed, name);
                if (kind != Kind.Armour) { Dent(buf[i].ClosestPoint(transform.TransformPoint(new Vector3(centre.x, 0.55f, centre.z + size.z * 0.5f))), 0.07f); if (agent && agent.enabled) agent.velocity *= 0.6f; }
                continue;
            }
            if (Furniture(buf[i])) Smash(buf[i], speed);
        }
    }

    void Smash(Collider c, float speed)
    {
        var go = c.gameObject;
        // the bench is the collider's object, or its parent when that holds just the bench (the mesh beside the collider)
        if (!go.GetComponent<Renderer>() && go.transform.parent && go.transform.parent.GetComponentsInChildren<Renderer>().Length <= 6)
        {
            var pb = new Bounds(c.bounds.center, Vector3.zero); foreach (var r in go.transform.parent.GetComponentsInChildren<Renderer>()) pb.Encapsulate(r.bounds);
            if (pb.size.magnitude < 4.5f) go = go.transform.parent.gameObject;
        }
        var bounds = c.bounds; var at = bounds.center;
        var rend = go.GetComponentInChildren<Renderer>();
        var col = rend && rend.sharedMaterial && rend.sharedMaterial.HasProperty("_BaseColor") ? rend.sharedMaterial.GetColor("_BaseColor") : new Color(0.45f, 0.32f, 0.2f);
        string nm = (go.name + " " + (rend && rend.sharedMaterial ? rend.sharedMaterial.name : "")).ToLowerInvariant();
        bool wood = nm.Contains("wood") || nm.Contains("timber") || (!nm.Contains("concrete") && !nm.Contains("stone") && col.r > col.b * 1.25f);
        go.SetActive(false);
        Smashed++;
        Last = $"{name} ({kind}) smashed {go.name} ({(wood ? "wood" : "concrete")}) at {speed:F1} m/s";
        Debug.Log("[crush] " + Last);
        // the pieces, thrown on ahead of the vehicle
        var fwd = transform.forward; var rnd = new System.Random(Smashed * 7919 + (int)(at.x * 31f + at.z * 17f));
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        var mat = Rp.Lit(wood ? "bench splinters" : "bench lumps", wood ? col * 0.9f : col, 0f, wood ? 0.25f : 0.1f);
        for (int i = 0; i < (wood ? 14 : 10); i++)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cube); p.name = "bench piece"; p.layer = 2;
            p.transform.position = at + new Vector3(R(-bounds.extents.x, bounds.extents.x), R(-0.1f, bounds.extents.y), R(-bounds.extents.z, bounds.extents.z));
            p.transform.rotation = Quaternion.Euler(R(0, 360), R(0, 360), R(0, 360));
            p.transform.localScale = wood ? new Vector3(R(0.05f, 0.1f), R(0.025f, 0.045f), R(0.2f, 0.75f)) : Vector3.one * R(0.09f, 0.26f);
            p.GetComponent<Renderer>().sharedMaterial = mat;
            var rb = p.AddComponent<Rigidbody>(); rb.mass = wood ? 2f : 6f;
            rb.linearVelocity = fwd * speed * R(0.5f, 1.05f) + Vector3.up * R(0.8f, 3.2f) + transform.right * R(-1.6f, 1.6f);
            rb.angularVelocity = new Vector3(R(-9, 9), R(-9, 9), R(-9, 9));
            Destroy(p, R(22f, 30f));
        }
        CombatFx.Impact(wood ? Surface.Wood : Surface.Concrete, at + Vector3.up * 0.2f, Vector3.up, fwd, true, true);
        CombatAudio.Impact(wood ? Surface.Wood : Surface.Concrete, at, true);
        SeatedCrew.Thud(at, 1f);
        // the vehicle: the armour does not notice; the truck is dented where it struck, and checked a moment
        if (kind == Kind.Armour) return;
        Dent(c.ClosestPoint(transform.TransformPoint(new Vector3(centre.x, 0.55f, centre.z + size.z * 0.5f))), wood ? 0.035f : 0.06f);
        if (agent) agent.velocity *= kind == Kind.Military ? 0.7f : 0.6f;
    }

    /// <summary>Press the body in where it struck: the panel nearest the point, its skin pushed back round it.</summary>
    void Dent(Vector3 world, float depth)
    {
        MeshFilter best = null; float bd = 0.9f;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var r = mf.GetComponent<Renderer>(); if (!r || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
            float d = Vector3.Distance(r.bounds.ClosestPoint(world), world); if (d < bd) { bd = d; best = mf; }
        }
        if (!best) return;
        if (!dented.TryGetValue(best, out var m)) { m = Instantiate(best.sharedMesh); m.name = best.sharedMesh.name + " dented"; dented[best] = m; best.sharedMesh = m; }
        var v = m.vertices; var lp = best.transform.InverseTransformPoint(world);
        var back = best.transform.InverseTransformDirection(-transform.forward).normalized;
        float rad = 0.38f / Mathf.Max(1e-3f, best.transform.lossyScale.x); int moved = 0;
        for (int i = 0; i < v.Length; i++)
        {
            float d = Vector3.Distance(v[i], lp); if (d > rad) continue;
            float k = 1f - d / rad; k *= k;
            v[i] += back * depth * k + Vector3.Scale(Random.insideUnitSphere, new Vector3(0.004f, 0.004f, 0.004f)) * k; moved++;
        }
        if (moved == 0) return;
        m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds(); Dents++;
    }

    // ---------------------------------------------------------------------------------------------------------
    /// <summary>The road under the four wheels (benches, blocks and the like are not the road).</summary>
    bool Road(out float y)
    {
        y = float.NegativeInfinity; int got = 0;
        for (int i = 0; i < 4; i++)
        {
            var p = transform.TransformPoint(new Vector3(centre.x + ((i & 1) == 0 ? -1 : 1) * size.x * 0.4f, 0, centre.z + ((i & 2) == 0 ? -1 : 1) * size.z * 0.38f));
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.6f, Vector3.down, hits, 3.6f, Mask, QueryTriggerInteraction.Ignore);
            float top = float.NegativeInfinity;
            for (int k = 0; k < n; k++)
            {
                var c = hits[k].collider; if (c.transform.IsChildOf(transform) || c.attachedRigidbody || NoClip.IsMan(c) || Furniture(c)) continue;
                if (hits[k].point.y > top) top = hits[k].point.y;
            }
            if (float.IsNegativeInfinity(top)) continue;
            y = Mathf.Max(y, top); got++;
        }
        return got >= 2;
    }

    void KeepOnRoad()
    {
        if (!Road(out float road)) return;
        if (float.IsNaN(rideHeight)) { rideHeight = Mathf.Clamp(transform.position.y - road, -0.3f, 0.3f); return; }     // as it was set down, on the level
        float off = road + rideHeight - transform.position.y;
        if (Mathf.Abs(off) < 0.04f) return;
        agent.baseOffset = Mathf.Clamp(agent.baseOffset + off * Mathf.Clamp01(Time.deltaTime * 10f), b0 - 0.9f, b0 + 0.35f);
    }
}
