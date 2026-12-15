using System.Collections.Generic;
using UnityEngine;

// (15 Dec 2026, owner's casing brief, corrected) the spent cases and belt links in flight.
//
// Each calibre throws its own case (GunFactory.Calibres): one pool of 64 per calibre, made the first time that calibre fires
// and used again after (nothing made or destroyed while firing). A case flies on a kinematic arc stepped with a ray each
// frame, as the old KinematicDropProp did, NOT a Rigidbody: it must never touch or push the player's CharacterController,
// and six calibres x 128 bodies (the brief's number) would be PhysX work on every one for nothing the eye sees. It bounces
// off what it meets (the ray's hit and its normal), rings on its first three bounces by the surface it hit and what it is
// made of (CombatAudio.CaseBounce), and comes to rest lying on its side on the ground, not 25 mm over it.
public class SpentCase : MonoBehaviour
{
    Vector3 vel, angVel; Transform ignoreRoot; float rad; int cal, bounces; bool settled, link;

    // what the probes read (AutoTest -pkmonly): cases and links thrown, cases landed, bounce sounds by surface
    public static int Thrown, Links, Landed, LastCal = -1; public static readonly int[] Rings = new int[7];
    public static void ResetStats() { Thrown = Links = Landed = 0; LastCal = -1; System.Array.Clear(Rings, 0, Rings.Length); }

    const int PoolSize = 64;
    static readonly Dictionary<int, Queue<SpentCase>> pools = new();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { pools.Clear(); ResetStats(); }

    /// <summary>A case of that calibre (or, link true, one belt link) let go at pos, turned rot, flying at vel.</summary>
    public static SpentCase Throw(int cal, bool link, Vector3 pos, Quaternion rot, Vector3 vel, Vector3 angVel, Transform ignore)
    {
        int key = cal * 2 + (link ? 1 : 0);
        if (!pools.TryGetValue(key, out var q)) pools[key] = q = new Queue<SpentCase>();
        SpentCase sc = q.Count >= PoolSize ? q.Dequeue() : null;          // the oldest of the 64 picked up again
        if (!sc)
        {
            var g = link ? GunFactory.Link(cal) : GunFactory.Shell(cal);
            g.layer = 2; foreach (Transform t in g.transform) t.gameObject.layer = 2;
            foreach (var col in g.GetComponentsInChildren<Collider>(true)) DestroyImmediate(col);
            sc = g.AddComponent<SpentCase>();
        }
        q.Enqueue(sc);
        var cb = GunFactory.Calibres[Mathf.Clamp(cal, 0, GunFactory.Calibres.Length - 1)];
        sc.cal = cal; sc.link = link; sc.rad = link ? cb.rad + 0.0008f : cb.rad * cb.rim;
        sc.vel = vel; sc.angVel = angVel; sc.ignoreRoot = ignore; sc.bounces = 0; sc.settled = false;
        sc.transform.SetPositionAndRotation(pos, rot); sc.gameObject.SetActive(true);
        if (link) Links++; else { Thrown++; LastCal = cal; }
        return sc;
    }

    void Update()
    {
        if (settled) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        vel += Physics.gravity * dt;
        Vector3 step = vel * dt; float dist = step.magnitude;
        if (dist > 1e-4f && Physics.Raycast(transform.position, step / dist, out var h, dist + rad, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && (!ignoreRoot || !h.collider.transform.IsChildOf(ignoreRoot)))
        {
            float speed = vel.magnitude;
            if (bounces < 3 && speed > 0.5f)
            {
                var s = CombatSurface.Of(h); Rings[(int)s]++;
                CombatAudio.CaseBounce(h.point, s, cal, link, speed, bounces);
            }
            bounces++;
            transform.position = h.point + h.normal * rad;
            // brass off concrete keeps a third of its speed; sand takes nearly all of it
            float keep = CombatSurface.Of(h) == Surface.Sand ? 0.12f : 0.32f;
            vel = Vector3.Reflect(vel, h.normal) * keep; angVel *= 0.45f;
            if (vel.sqrMagnitude < 0.12f || bounces >= 6)
            {
                // at rest on its side: its length (z) along the ground, turned about the ground's normal as it fell
                var along = Vector3.ProjectOnPlane(transform.forward, h.normal); if (along.sqrMagnitude < 1e-6f) along = Vector3.ProjectOnPlane(transform.up, h.normal);
                transform.rotation = Quaternion.LookRotation(along.normalized, h.normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f));
                transform.position = h.point + h.normal * rad;
                vel = angVel = Vector3.zero; settled = true; if (!link) Landed++;
                return;
            }
        }
        else transform.position += step;
        transform.Rotate(angVel * dt, Space.World);
    }
}
