using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

// Every ground vehicle's wheels (the owner: "the wheels turn with the road, the front ones steer, and the tyres sit on
// the ground - not in the air, not in it - on the flat, on slopes and over rough ground, on every vehicle"). One
// component for all of them: the BTR (eight wheels, the front two axles steering), the technical, the car bomb's
// saloon (four, the front two steering). None of them has a physics wheel: they are driven by the walk map's agent (or
// by a script), so the wheels are worked out from how the vehicle MOVED this frame, whatever moved it:
//
//   the roll      each wheel turns by the distance ITS hub went along ITS own heading, over its radius - the outer
//                 wheels of a turn faster than the inner, backwards when the vehicle backs, nothing when it pivots on
//                 the spot. The radius is measured on the tyre's own mesh (its outermost tread), so the picture and
//                 the arithmetic are the same wheel: no skating.
//   the steer     from the turn the vehicle is making (its yaw rate over its speed, the curvature): each steering
//                 wheel at its own Ackermann angle about a centre on the line of the rear axle(s) - the inner wheel
//                 turned further than the outer, the BTR's second axle less than its first. Held when it stands.
//   the ground    under each wheel the ground is felt in three places along the tyre (under the hub, a little ahead,
//                 a little behind: a kerb's edge lifts the tyre before the hub is over it). The body is laid on the
//                 wheels' heights (its height, its pitch and its roll fitted through them, eased so it does not
//                 shake) and what the body cannot follow - one wheel on a bump - each wheel takes on its own spring,
//                 up or down, within its travel. The tyre's bottom is then on the ground to the millimetre.
//
// The pivots are made right once, at the start: each wheel gets a steering node at the centre of its tyre (measured on
// the mesh, not taken from where the model's pivot happened to be) and a rotor under it turning about the axle, so a
// wheel whose mesh was off its pivot does not wobble. The body is hung from a "suspension" node of its own, so the
// vehicle's own scripts (the BTR's recoil on its body) are untouched.
//
// The cost: three short rays a wheel (one when the vehicle is far off), no allocation, a few microseconds a vehicle.
public class VehicleWheels : MonoBehaviour
{
    public sealed class Wheel
    {
        public Transform pivot, rotor; public Vector3 rest, restInRoot; public float r, angle, steer, spring; public bool steers; public Vector3 last;
        public float rolled, travelled;               // for the probe: what it turned (as distance) against how far it went
    }

    public readonly List<Wheel> wheels = new();
    public Transform suspension;
    public float travel = 0.14f, maxSteer = 34f, zRef;
    float pitch, roll, lift, lastYaw; Vector3 lastPos; bool primed; int phase;
    public float Curvature { get; private set; }
    public float Speed { get; private set; }

    public static int Vehicles; public static double Ms; public static long Frames;
    public static bool AlwaysNear;              // the probe: every vehicle measured as if close to the camera
    static readonly RaycastHit[] hits = new RaycastHit[16];
    const int Mask = ~(1 << 2);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Vehicles = 0; Ms = 0; Frames = 0; }

    /// <summary>Put the wheels of 'chassis' (a child of 'vehicle') on the ground. 'spinners' are the transforms that
    /// hold each tyre's mesh. Returns null if there are none.</summary>
    public static VehicleWheels Attach(GameObject vehicle, Transform chassis, Transform[] spinners, float travel = 0.14f, float maxSteer = 34f)
    {
        if (!vehicle || !chassis || spinners == null || spinners.Length == 0) return null;
        var v = vehicle.GetComponent<VehicleWheels>(); if (v) return v;
        v = vehicle.AddComponent<VehicleWheels>(); v.travel = travel; v.maxSteer = maxSteer;
        // the body hung from a node of its own, at the vehicle's origin
        var sus = new GameObject("suspension").transform; sus.SetParent(vehicle.transform, false);
        chassis.SetParent(sus, true); v.suspension = sus;
        foreach (var s in spinners) if (s) v.wheels.Add(Rig(s, vehicle.transform));
        if (v.wheels.Count == 0) { Destroy(v); return null; }
        // the rear axle(s): the centre the steering is about; the wheels ahead of the middle steer
        float zMin = float.MaxValue, zMax = float.MinValue; foreach (var w in v.wheels) { zMin = Mathf.Min(zMin, w.restInRoot.z); zMax = Mathf.Max(zMax, w.restInRoot.z); }
        float mid = (zMin + zMax) * 0.5f, sum = 0; int n = 0;
        foreach (var w in v.wheels) { w.steers = w.restInRoot.z > mid + 0.1f; if (!w.steers) { sum += w.restInRoot.z; n++; } }
        v.zRef = n > 0 ? sum / n : zMin;
        v.phase = Random.Range(0, 3); Vehicles++;
        return v;
    }

    /// <summary>A wheel's steering node at the centre of its tyre, a rotor under it on the axle, the mesh under that.</summary>
    static Wheel Rig(Transform spin, Transform root)
    {
        // the steering node: the model's own wheel pivot ("wheel L/R"), or a new one where the mesh's holder is
        Transform pivot = spin.parent;
        if (!pivot || !pivot.name.StartsWith("wheel "))
        {
            pivot = new GameObject("wheel pivot " + spin.name).transform; pivot.SetParent(spin.parent, false);
            pivot.localPosition = spin.localPosition; pivot.localRotation = Quaternion.identity;
            spin.SetParent(pivot, true);
        }
        var rotor = new GameObject("rotor").transform; rotor.SetParent(pivot, false);
        spin.SetParent(rotor, true);
        // the tyre measured in the pivot's space: its centre (the true axle) and its outer radius about the axle (x)
        var pts = new List<Vector3>(); Bounds b = default; bool any = false;
        foreach (var mf in spin.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m) continue;
            if (m.isReadable)
            {
                var vs = m.vertices; int step = Mathf.Max(1, vs.Length / 4000);
                for (int i = 0; i < vs.Length; i += step) { var p = pivot.InverseTransformPoint(mf.transform.TransformPoint(vs[i])); pts.Add(p); if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
            }
            else
            {
                var mb = m.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = pivot.InverseTransformPoint(mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
        }
        Vector3 c = any ? new Vector3(b.center.x, b.center.y, b.center.z) : Vector3.zero;
        float r = 0;
        if (pts.Count > 0) foreach (var p in pts) r = Mathf.Max(r, new Vector2(p.y - c.y, p.z - c.z).magnitude);
        else r = any ? Mathf.Max(b.extents.y, b.extents.z) : 0.35f;
        // the pivot moved onto the tyre's centre (the mesh kept where it was)
        if (c.sqrMagnitude > 1e-6f)
        {
            var world = spin.position; var wr = spin.rotation;
            pivot.localPosition += pivot.localRotation * Vector3.Scale(c, pivot.localScale);
            spin.SetPositionAndRotation(world, wr);
        }
        var w = new Wheel { pivot = pivot, rotor = rotor, rest = pivot.localPosition, r = Mathf.Max(0.1f, r) };
        w.restInRoot = root.InverseTransformPoint(pivot.position); w.last = pivot.position;
        return w;
    }

    /// <summary>Teleported (warped, set down elsewhere): start the motion afresh, nothing rolled for the jump.</summary>
    public void Snap() { primed = false; }

    void LateUpdate()
    {
        if (!suspension || wheels.Count == 0 || !wheels[0].pivot) { enabled = false; return; }     // its body gone (a wreck put in its place)
        var sw = Stopwatch.StartNew();
        float dt = Mathf.Max(1e-4f, Time.deltaTime);
        var t = transform;
        // how the vehicle moved: its speed along itself and its yaw rate -> the curvature of its path
        float yaw = t.eulerAngles.y;
        if (!primed) { lastPos = t.position; lastYaw = yaw; primed = true; foreach (var w in wheels) w.last = w.pivot.position; }
        var d = t.position - lastPos; lastPos = t.position;
        bool jump = d.sqrMagnitude > 9f;
        float v = jump ? 0 : Vector3.Dot(d, t.forward) / dt, wy = jump ? 0 : Mathf.DeltaAngle(lastYaw, yaw) * Mathf.Deg2Rad / dt; lastYaw = yaw;
        Speed = Mathf.Lerp(Speed, v, 1 - Mathf.Exp(-dt * 12f));
        if (Mathf.Abs(Speed) > 0.4f) Curvature = Mathf.Lerp(Curvature, Mathf.Clamp(wy / Speed, -0.5f, 0.5f), 1 - Mathf.Exp(-dt * 8f));
        else if (Mathf.Abs(wy) > 0.15f) Curvature = Mathf.Lerp(Curvature, Mathf.Sign(wy) * Mathf.Sign(Speed == 0 ? 1 : Speed) * 0.5f, 1 - Mathf.Exp(-dt * 4f));   // turning on the spot: full lock

        // the ground: near the camera every frame and three points a tyre; far off every third frame, one point
        var cam = Camera.main; float far = cam ? (cam.transform.position - t.position).sqrMagnitude : 0f;
        bool near = AlwaysNear || far < 90f * 90f;
        if (near || (Time.frameCount + phase) % 3 == 0) Ground(near, dt);

        foreach (var w in wheels)
        {
            // the steer: Ackermann about the rear axle line, the inner wheel further round
            if (w.steers)
            {
                float k = Curvature, x = w.restInRoot.x, z = w.restInRoot.z - zRef;
                float target = Mathf.Abs(k) < 1e-4f ? 0f : Mathf.Atan2(z * k, 1f - x * k) * Mathf.Rad2Deg;
                if (target > 90f) target -= 180f; else if (target < -90f) target += 180f;
                target = Mathf.Clamp(target, -maxSteer, maxSteer);
                w.steer = Mathf.MoveTowards(w.steer, target, 110f * dt);
            }
            w.pivot.localRotation = Quaternion.Euler(0, w.steer, 0);
            // the roll: the hub's own way along its own heading, over the tyre's radius
            var p = w.pivot.position; var step = p - w.last; w.last = p;
            if (step.sqrMagnitude < 9f)
            {
                float along = Vector3.Dot(step, w.pivot.forward);
                w.angle = Mathf.Repeat(w.angle + along / w.r * Mathf.Rad2Deg, 360f);
                w.rolled += along; w.travelled += Vector3.Dot(step, t.forward);
            }
            w.rotor.localRotation = Quaternion.AngleAxis(w.angle, Vector3.right);
        }
        sw.Stop(); Ms += sw.Elapsed.TotalMilliseconds; Frames++;
    }

    // ---------------------------------------------------------------------------------------------------------
    readonly List<float> need = new();
    /// <summary>The height each hub has to be at for its tyre to stand on the ground (NaN: nothing under it).</summary>
    float HubNeed(Wheel w, bool three)
    {
        var t = transform; float r = w.r, best = float.NaN;
        var hub = t.TransformPoint(w.restInRoot); var fwd = Quaternion.AngleAxis(w.steer, t.up) * t.forward;
        for (int s = three ? -1 : 0; s <= (three ? 1 : 0); s++)
        {
            float off = s * 0.55f * r, lift = Mathf.Sqrt(r * r - off * off);
            var from = hub + fwd * off + Vector3.up * (travel + 0.9f);
            int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, travel * 2f + r + 1.6f, Mask, QueryTriggerInteraction.Ignore);
            float top = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c.transform.IsChildOf(t) || (c.attachedRigidbody && !c.attachedRigidbody.isKinematic) || NoClip.IsMan(c)) continue;
                if (hits[i].point.y > top) top = hits[i].point.y;
            }
            if (float.IsNegativeInfinity(top)) continue;
            float h = top + lift; if (float.IsNaN(best) || h > best) best = h;
        }
        return best;
    }

    void Ground(bool three, float dt)
    {
        var t = transform; need.Clear();
        // the body fitted through the hubs' heights: lift + pitch along + roll across, by least squares
        double s1 = 0, sx = 0, sz = 0, sxx = 0, szz = 0, sxz = 0, sy = 0, sxy = 0, szy = 0;
        foreach (var w in wheels)
        {
            float h = HubNeed(w, three); need.Add(h); if (float.IsNaN(h)) continue;
            float baseY = t.TransformPoint(w.restInRoot).y, e = h - baseY, x = w.restInRoot.x, z = w.restInRoot.z;
            s1++; sx += x; sz += z; sxx += x * x; szz += z * z; sxz += x * z; sy += e; sxy += x * e; szy += z * e;
        }
        if (s1 >= 3)
        {
            // [s1 sz sx; sz szz sxz; sx sxz sxx] [c a b] = [sy szy sxy]
            double D = Det(s1, sz, sx, sz, szz, sxz, sx, sxz, sxx);
            if (System.Math.Abs(D) > 1e-9)
            {
                float c = (float)(Det(sy, sz, sx, szy, szz, sxz, sxy, sxz, sxx) / D);
                float a = (float)(Det(s1, sy, sx, sz, szy, sxz, sx, sxy, sxx) / D);
                float b = (float)(Det(s1, sz, sy, sz, szz, szy, sx, sxz, sxy) / D);
                float tp = -Mathf.Atan(a) * Mathf.Rad2Deg, tr = Mathf.Atan(b) * Mathf.Rad2Deg;
                float ease = 1 - Mathf.Exp(-dt * 14f);
                lift = Mathf.Lerp(lift, Mathf.Clamp(c, -0.6f, 0.6f), ease);
                pitch = Mathf.Lerp(pitch, Mathf.Clamp(tp, -22f, 22f), ease);
                roll = Mathf.Lerp(roll, Mathf.Clamp(tr, -22f, 22f), ease);
            }
        }
        suspension.localPosition = new Vector3(0, lift, 0);
        suspension.localRotation = Quaternion.Euler(pitch, 0, roll);
        // what the body did not take, each wheel on its own spring
        for (int i = 0; i < wheels.Count; i++)
        {
            var w = wheels[i]; float h = need[i];
            if (float.IsNaN(h)) { w.spring = Mathf.MoveTowards(w.spring, -travel, dt * 0.8f); }
            else
            {
                var hubNow = suspension.TransformPoint(w.restInRoot);        // where the hub is with the body as it now lies
                float up = Mathf.Max(0.5f, suspension.up.y);
                w.spring = Mathf.Clamp((h - hubNow.y) / up, -travel, travel);
            }
            w.pivot.localPosition = w.rest + Vector3.up * w.spring;
        }
    }

    static double Det(double a, double b, double c, double d, double e, double f, double g, double h, double i) => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);

    /// <summary>For the probe: how far the bottom of each tyre is from the ground under it now (+ in the air, - in it).</summary>
    public float Gap(Wheel w)
    {
        float need = HubNeed(w, true); if (float.IsNaN(need)) return float.NaN;
        return w.pivot.position.y - need;
    }
}
