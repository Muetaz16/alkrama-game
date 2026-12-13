using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// (its own file: Unity keeps a component on a prefab only by the file named for it)
/// <summary>One animal: calm (sitting, looking about, walking its little route), startled, running for cover, gone.</summary>
public class StreetAnimal : MonoBehaviour
{
    public enum Calm { Sit, Look, Walk }
    public enum State { Calm, Startle, Flee, Gone }
    public Calm calm; public State state; public Vector3 home; public Vector3[] route; public float walkWhenNear;
    public bool dog; public float runSpeed, walkSpeed, natRun = 5f, natWalk = 0.4f, length = 0.45f;
    public string LastWhy = "";
    Animator anim; Transform head, neck; Vector3 threat; float stateT; readonly List<Vector3> path = new(); int corner; int routeI; float lookW;
    Camera cam; PlayerController pc; float unseen; Vector3 jumpFrom, jumpTo; bool perched;

    void Awake()
    {
        anim = GetComponentInChildren<Animator>(); dog = name.StartsWith("dog");
        foreach (var t in GetComponentsInChildren<Transform>()) { if (t.name == "Head") head = t; else if (t.name == "Neck") neck = t; }
        var meta = GetComponent<StreetAnimalInfo>();
        if (meta) { natRun = meta.runSpeed; natWalk = meta.walkSpeed; length = meta.length; }
        runSpeed = dog ? Random.Range(7.8f, 8.8f) : Random.Range(6.6f, 7.6f); walkSpeed = dog ? 1.1f : 0.45f;
    }

    void Start()
    {
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>();
        perched = StreetAnimals.Ground(transform.position, out var g) && !NavMesh.SamplePosition(transform.position, out _, 0.3f, NavMesh.AllAreas);
        Play(calm == Calm.Sit ? "Idle_Sit" : calm == Calm.Walk && walkWhenNear <= 0 ? "Walk_Trot" : "Idle_Look", Random.value);
        if (calm == Calm.Sit) StartCoroutine(SitOnGround());
    }

    /// <summary>The sitting pose set on the ground by its own lowest point, once (the haunches came down 2 cm under it on two
    /// of the cats: Blender's sit is made from bone lengths, not from the fur): 4,500 points read once, 0.1 ms.</summary>
    System.Collections.IEnumerator SitOnGround()
    {
        yield return new WaitForSeconds(0.4f);
        if (state != State.Calm || !anim) yield break;
        var smr = GetComponentInChildren<SkinnedMeshRenderer>(); if (!smr || !StreetAnimals.Ground(transform.position, out var g)) yield break;
        var m = new Mesh(); smr.BakeMesh(m, true); float lo = float.MaxValue; var tr = smr.transform;
        foreach (var v in m.vertices) lo = Mathf.Min(lo, tr.TransformPoint(v).y);
        Destroy(m);
        var model = anim.transform; model.localPosition += Vector3.up * Mathf.Clamp(g.y - lo, -0.05f, 0.05f);
    }

    void Play(string clip, float at = 0f, float speed = 1f)
    {
        if (!anim) return; anim.speed = speed; anim.CrossFadeInFixedTime(clip, 0.12f, 0, at * 0.5f);
    }

    public void Scare(Vector3 from)
    {
        // already running: a new noise nearer than the one it runs from turns it away from the new one
        if (state != State.Calm)
        {
            float dn = (transform.position - from).sqrMagnitude, dold = (transform.position - threat).sqrMagnitude;
            if (state == State.Flee && (dn < 36f || dn < dold * 0.64f)) { threat = from; Plan(); }
            return;
        }
        threat = from; state = State.Startle; stateT = Time.time; StreetAnimals.Startled++;
        if (anim) anim.transform.localPosition = Vector3.zero;
        LastWhy = $"heard it {Vector3.Distance(transform.position, from):F0} m off";
        Play("Startle", 0f, 1f);
        Plan();
        // a cat on a barrier jumps down on the side away from it
        if (perched) { jumpFrom = transform.position; var d = (transform.position - from).Flat().normalized; jumpTo = path.Count > 1 ? path[0] : transform.position + d * 1.2f; if (StreetAnimals.Ground(jumpTo, out var g)) jumpTo = g; }
        Turn((transform.position - from).Flat(), 1f);
    }

    /// <summary>The way out: a walkable point 14-30 m off, away from the threat (within 70 deg of straight away), out of its
    /// sight behind something if one is to be had, out of the player's too; the path there on the walkable map.</summary>
    void Plan()
    {
        var away = (transform.position - threat).Flat(); if (away.sqrMagnitude < 0.01f) away = -transform.forward; away.Normalize();
        float bestS = float.MinValue; Vector3 best = transform.position + away * 15f; var np = new NavMeshPath(); var tmp = new List<Vector3>();
        Vector3 from = transform.position; if (NavMesh.SamplePosition(from, out var fh, 2.5f, NavMesh.AllAreas)) from = fh.position;
        foreach (float d in new[] { 16f, 23f, 30f })
            foreach (float a in new[] { 0f, 30f, -30f, 60f, -60f })
            {
                var c = from + Quaternion.Euler(0, a, 0) * away * d;
                if (!NavMesh.SamplePosition(c, out var h, 3f, NavMesh.AllAreas)) continue;
                if (!NavMesh.CalculatePath(from, h.position, NavMesh.AllAreas, np) || np.status != NavMeshPathStatus.PathComplete) continue;
                float len = 0; for (int i = 1; i < np.corners.Length; i++) len += Vector3.Distance(np.corners[i - 1], np.corners[i]);
                if (len > d * 1.9f) continue;
                // the first leg must not run at the threat
                var first = np.corners.Length > 1 ? (np.corners[1] - from).Flat() : away;
                if (first.sqrMagnitude > 0.01f && Vector3.Dot(first.normalized, away) < -0.1f) continue;
                bool hid = Physics.Linecast(threat + Vector3.up * 1.0f, h.position + Vector3.up * 0.3f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                bool hidP = cam && Physics.Linecast(cam.transform.position, h.position + Vector3.up * 0.3f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                float s = (hid ? 3f : 0f) + (hidP ? 1f : 0f) + Vector3.Distance(h.position, threat) * 0.08f - Mathf.Abs(a) * 0.01f - len * 0.02f;
                if (s > bestS) { bestS = s; best = h.position; tmp.Clear(); tmp.AddRange(np.corners); }
            }
        path.Clear(); path.AddRange(tmp.Count > 1 ? tmp.GetRange(1, tmp.Count - 1) : new List<Vector3> { best }); corner = 0;
        LastWhy += $"; runs {Vector3.Distance(transform.position, best):F0} m for cover {(bestS >= 3f ? "behind something" : "in the open")}";
    }

    void Update()
    {
        if (!cam) cam = Camera.main;
        if (cam && state == State.Calm)
        {
            float cull = GraphicsQuality.WildlifeCullDistance;
            bool far = (cam.transform.position - transform.position).sqrMagnitude > cull * cull;
            if (anim && anim.enabled == far) anim.enabled = !far;
            if (far) return;
        }
        else if (anim && !anim.enabled) anim.enabled = true;
        switch (state)
        {
            case State.Calm: CalmStep(); break;
            case State.Startle:
            {
                float u = (Time.time - stateT) / 0.33f;
                if (perched) { var p = Vector3.Lerp(jumpFrom, jumpTo, Mathf.Clamp01(u)); p.y += Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI) * 0.25f; transform.position = p; }
                if (u >= 1f) { state = State.Flee; stateT = Time.time; perched = false; StreetAnimals.Fled++; Play("Panic_Run", 0f, Mathf.Clamp(runSpeed / Mathf.Max(0.5f, natRun), 0.8f, 1.6f)); }
                break;
            }
            case State.Flee: FleeStep(); break;
        }
    }

    void CalmStep()
    {
        // the cat crossing starts across when the player comes within its distance; the stray paces its two points
        if (route != null && route.Length > 1 && (walkWhenNear <= 0 || pc && Vector3.Distance(pc.transform.position, transform.position) < walkWhenNear))
        {
            var to = route[routeI]; var d = (to - transform.position).Flat();
            if (d.magnitude < 0.25f)
            {
                routeI = (routeI + 1) % route.Length;
                if (walkWhenNear > 0 && routeI == 0) { route = null; Play("Idle_Sit"); return; }          // (the crossing done: it sits in the shade)
                Play("Idle_Look"); stateT = Time.time + Random.Range(2.5f, 5f); return;
            }
            if (Time.time < stateT) return;
            if (!walking) { walking = true; Play("Walk_Trot", 0f, walkSpeed / Mathf.Max(0.1f, natWalk)); }
            Turn(d, 4f); Move(transform.forward * walkSpeed * Time.deltaTime);
            if (d.magnitude < walkSpeed * Time.deltaTime * 2f) walking = false;
        }
    }
    bool walking;

    void FleeStep()
    {
        if (corner < path.Count)
        {
            var d = (path[corner] - transform.position).Flat();
            if (d.magnitude < 0.6f) corner++;
            else { Turn(d, 12f); Move(transform.forward * runSpeed * Mathf.Clamp01(Vector3.Dot(transform.forward, d.normalized) + 0.3f) * Time.deltaTime); }
        }
        else if (Time.time - stateT > 0.5f)
        {
            // out of the way and out of sight: keep going the same way a little, then gone
            Move(transform.forward * runSpeed * 0.8f * Time.deltaTime);
        }
        bool seen = Seen();
        unseen = seen ? 0f : unseen + Time.deltaTime;
        float far = pc ? Vector3.Distance(pc.transform.position, transform.position) : 99f;
        if ((unseen > 1.2f && (corner >= path.Count || far > 30f)) || far > 55f || Time.time - stateT > 14f) { state = State.Gone; StreetAnimals.Gone++; gameObject.SetActive(false); }
    }

    bool Seen()
    {
        if (!cam) return false; var p = transform.position + Vector3.up * 0.2f; var v = cam.WorldToViewportPoint(p);
        if (v.z < 0 || v.x < -0.05f || v.x > 1.05f || v.y < -0.05f || v.y > 1.05f) return false;
        return !Physics.Linecast(cam.transform.position, p, ~(1 << 2), QueryTriggerInteraction.Ignore);
    }

    void Turn(Vector3 d, float rate)
    {
        if (d.sqrMagnitude < 1e-4f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d.normalized), 1f - Mathf.Exp(-rate * Time.deltaTime));
    }

    /// <summary>Along the ground: the step, then the feet on what is under them, the body tilted with the slope between the
    /// front and the hind paws (a ramp, a kerb's drop), never up a wall (a step over 25 cm stops it).</summary>
    void Move(Vector3 step)
    {
        var p = transform.position + step;
        if (!StreetAnimals.Ground(p, out var g) || g.y - transform.position.y > 0.25f) return;
        if (NavMesh.SamplePosition(g, out var h, 0.6f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - g.y) < 0.4f) { } else if (state != State.Flee) return;
        transform.position = g;
        var f = transform.forward.Flat().normalized * (length * 0.45f);
        if (StreetAnimals.Ground(g + f, out var gf) && StreetAnimals.Ground(g - f, out var gb))
        {
            var along = gf - gb; if (Mathf.Abs(along.y) < length * 0.6f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(along.normalized, Vector3.up), 1f - Mathf.Exp(-10f * Time.deltaTime));
        }
    }

    void LateUpdate()
    {
        // calm: the head turned to a man passing within 4 m (half the turn in the neck), up to 55 deg
        if (!head || state != State.Calm) { lookW = 0f; return; }
        Transform who = null; float bd = 16f;
        if (pc && (pc.transform.position - transform.position).sqrMagnitude < bd) { who = pc.transform; bd = (pc.transform.position - transform.position).sqrMagnitude; }
        foreach (var m in SquadManager.Mates) if (m && (m.transform.position - transform.position).sqrMagnitude < bd) { who = m.transform; bd = (m.transform.position - transform.position).sqrMagnitude; }
        lookW = Mathf.MoveTowards(lookW, who ? 1f : 0f, Time.deltaTime * 1.5f);
        if (lookW <= 0f || !who) return;
        var to = (who.position + Vector3.up * 1.4f - head.position).normalized;
        var fwd = transform.forward; float yaw = Mathf.Clamp(Vector3.SignedAngle(fwd.Flat(), to.Flat(), Vector3.up), -55f, 55f);
        float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(to.y, -1f, 1f)) * Mathf.Rad2Deg, -35f, 10f);
        var q = Quaternion.AngleAxis(yaw * 0.5f * lookW, Vector3.up) * Quaternion.AngleAxis(pitch * 0.5f * lookW, transform.right);
        if (neck) neck.rotation = q * neck.rotation;
        head.rotation = q * head.rotation;
    }
}
