using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// A man seated in a technical: the driver behind the wheel, the gunner on the gun's seat. He is a soldier of the
// enemy's own model (the same body, kit and animation as the men in the streets), seated by hand after his animation
// each frame: his hips on the seat, his feet on the pedals or the footrest, his hands on the steering wheel or the
// gun's handwheels / spade grips (two-bone reach for each limb). He is a target of his own: a hit in the body hurts
// him, one in the head kills him. Dead, he slumps where he sat - over the wheel, against the gun.
// Squad mates are seated the same way (driving a captured truck): then he is not a target here.
public class SeatedCrew : Damageable
{
    public bool Dead { get; private set; }
    public bool Driver { get; private set; }
    public bool Friendly { get; private set; }
    public System.Action<SeatedCrew> onDeath;
    public float headYaw;                         // turns his head (the gunner looking round, lost, when the driver is hit)
    public float headPitch;                       // his head down (+) / up (-), degrees: the gunner's follows his barrels
    public Vector3? look;                         // a place his head turns to (a noise, the man he has seen); null: where headYaw says
    public float steer;                           // the driver: the wheel turned under his hands, degrees (+ to the right)
    public float sway;                            // the driver: thrown forward braking (+), back pulling away (-), degrees
    public bool working;                          // the gunner: at the feed with his left hand, changing the belt
    public Transform feed, sight;                 // where that hand goes; the gun's sight (his eye is brought behind it)
    public System.Action<SeatedCrew> onWound;      // he is hit (and may live): the crew know they are in a fight
    float kick, work, seed, sink; int posed; SeatRig.Rest rest;
    /// <summary>How far the driver is let down into his seat so that his head is under the roof (m).</summary>
    public float Sink => sink;
    /// <summary>A round goes off under his hands: his shoulders and chest take it.</summary>
    public void Kick() { kick = 1f; }
    /// <summary>His eyes, and the way his head is turned (the crew's watch: Technical).</summary>
    public Vector3 EyePos => head ? head.position + (seat ? seat.up : Vector3.up) * 0.08f : transform.position + Vector3.up * 0.75f;
    public Vector3 LookDir { get; private set; } = Vector3.forward;
    public Animator Body => anim;
    Transform seat, hL, hR, fL, fR;
    Animator anim; Transform hips, spine, chest, head, uaL, faL, haL, uaR, faR, haR, ulL, llL, ftL, ulR, llR, ftR;
    bool collidersMade, slumped; float lean; Transform headBox;
    static readonly int VelX = Animator.StringToHash("VelX"), VelZ = Animator.StringToHash("VelZ"), CrouchP = Animator.StringToHash("Crouch"), RaiseP = Animator.StringToHash("Raise");
    public static int Seated, Killed, Headshots, LookBodies, WithLook;
    static GameObject prefab;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Seated = Killed = Headshots = LookBodies = WithLook = 0; prefab = null; thud = doorOpen = doorShut = null; }

    static GameObject Prefab()
    {
        if (prefab) return prefab;
        var sp = FindAnyObjectByType<EnemySpawner>(); prefab = sp ? sp.enemyPrefab : null; return prefab;
    }

    /// <summary>An enemy soldier put in a seat; with no soldier model in the scene, a figure of simple shapes.</summary>
    public static SeatedCrew Place(string name, Transform seat, Transform handL, Transform handR, Transform footL, Transform footR, bool driver, float health)
    {
        var p = Prefab(); GameObject go;
        if (p)
        {
            go = Instantiate(p, seat.position, seat.rotation, seat);
            var ai = go.GetComponent<EnemyAI>(); if (ai) DestroyImmediate(ai);
            var cc = go.GetComponent<CharacterController>(); if (cc) DestroyImmediate(cc);
            var ag = go.GetComponent<NavMeshAgent>(); if (ag) DestroyImmediate(ag);
            foreach (var t in go.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Rifle").ToList()) Destroy(t.gameObject);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            // one of the enemy characters on him, as on the men in the streets (EnemyLook). EnemyAI's Start puts it on
            // them; here EnemyAI is gone before it runs, so he kept the bare prefab: the jalabiya never coloured (white)
            // and stretched over a seated pose it was never skinned for.
            var body = EnemyLook.Apply(go);
            if (!body) { var robe = go.GetComponent<EnemyRobe>(); if (robe) robe.Colour(); }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r != body) foreach (var m in r.materials) SoldierUniform.Matte(m);
            LookBodies++;
            if (body) WithLook++;
        }
        else
        {
            go = TechnicalModel.Gunner(seat, Vector3.zero, handL ? seat.InverseTransformPoint(handL.position) : new Vector3(0, 0.36f, 0.48f)).gameObject;
            go.transform.localRotation = Quaternion.identity;
        }
        go.name = name;
        var s = go.AddComponent<SeatedCrew>(); s.health = health; s.fallsOver = false;
        s.seat = seat; s.hL = handL; s.hR = handR; s.fL = footL; s.fR = footR; s.Driver = driver;
        s.Init(); Seated++;
        return s;
    }

    /// <summary>A squad mate taking the wheel of a captured truck: he sits as the driver did, and is no target here.</summary>
    public static SeatedCrew Mate(GameObject mate, Transform seat, Transform handL, Transform handR, Transform footL, Transform footR)
    {
        var s = mate.AddComponent<SeatedCrew>(); s.health = 1e6f; s.fallsOver = false; s.Friendly = true;
        var ai = mate.GetComponent<SquadMateAI>(); if (ai) ai.AtWheel = true;
        mate.transform.SetParent(seat, false); mate.transform.localPosition = Vector3.zero; mate.transform.localRotation = Quaternion.identity;
        s.seat = seat; s.hL = handL; s.hR = handR; s.fL = footL; s.fR = footR; s.Driver = true; s.Init();
        return s;
    }

    void Init()
    {
        anim = GetComponentInChildren<Animator>();
        if (anim)
        {
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.applyRootMotion = false;
            // He sat on the crouch clip: its curled back and neck stayed under the seat pose (only his hips-to-chest
            // line was straightened), so the gunner lay asleep over the breech and the driver hung his head. Now his
            // back, neck, head and shoulders are set from the bind pose each frame (SeatRig.Rest), on the plain idle;
            // the crouch stays only for a body whose bind pose cannot be read.
            rest = SeatRig.Rest.Of(anim); seed = Random.Range(0f, 14f);
            if (HasParam(CrouchP)) anim.SetBool(CrouchP, rest == null);
            if (HasParam(RaiseP)) anim.SetFloat(RaiseP, 0f);
            if (HasParam(VelX)) anim.SetFloat(VelX, 0); if (HasParam(VelZ)) anim.SetFloat(VelZ, 0);
            hips = anim.GetBoneTransform(HumanBodyBones.Hips); spine = anim.GetBoneTransform(HumanBodyBones.Spine); chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? spine; head = anim.GetBoneTransform(HumanBodyBones.Head);
            uaL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); faL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); haL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            uaR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); faR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); haR = anim.GetBoneTransform(HumanBodyBones.RightHand);
            ulL = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg); llL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); ftL = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            ulR = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg); llR = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg); ftR = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        if (!anim || !hips) MakeColliders();          // the simple figure: one capsule
    }

    bool HasParam(int hash) { foreach (var p in anim.parameters) if (p.nameHash == hash) return true; return false; }

    // hit boxes: chest and belly, the head, the hips and thighs - built once he is first seated, in world sizes
    void MakeColliders()
    {
        collidersMade = true;
        if (!hips || !head)
        {
            var cap = gameObject.AddComponent<CapsuleCollider>(); cap.center = new Vector3(0, 0.5f, 0.08f); cap.radius = 0.24f; cap.height = 1.0f; return;
        }
        void Box(string n, Transform bone, Vector3 world, float radius, float length, Vector3 axisWorld)
        {
            var g = new GameObject(n); g.layer = 0; var t = g.transform; t.SetParent(bone, false);
            var ls = bone.lossyScale; t.localScale = new Vector3(1f / Mathf.Max(1e-4f, ls.x), 1f / Mathf.Max(1e-4f, ls.y), 1f / Mathf.Max(1e-4f, ls.z));
            t.position = world; t.rotation = Quaternion.FromToRotation(Vector3.up, axisWorld.normalized);
            if (length <= radius * 2.01f) { var sc = g.AddComponent<SphereCollider>(); sc.radius = radius; }
            else { var c = g.AddComponent<CapsuleCollider>(); c.radius = radius; c.height = length; c.direction = 1; }
        }
        var neck = anim.GetBoneTransform(HumanBodyBones.Neck) ?? head;
        Vector3 hp = hips.position, nk = neck.position;
        Box("hit torso", chest ? chest : hips, (hp + nk) * 0.5f - (nk - hp).normalized * 0.04f, 0.17f, Vector3.Distance(hp, nk) + 0.06f, nk - hp);
        Box("hit head", head, head.position + (head.position - nk).normalized * 0.08f, 0.125f, 0f, Vector3.up); headBox = head.Find("hit head");
        if (ulL && llL) Box("hit thigh L", ulL, (ulL.position + llL.position) * 0.5f, 0.09f, Vector3.Distance(ulL.position, llL.position) + 0.1f, llL.position - ulL.position);
        if (ulR && llR) Box("hit thigh R", ulR, (ulR.position + llR.position) * 0.5f, 0.09f, Vector3.Distance(ulR.position, llR.position) + 0.1f, llR.position - ulR.position);
    }

    public override void Hit(float damage, Vector3 point, Vector3 dir)
    {
        if (Dead || Friendly) return;
        bool headshot = headBox ? Vector3.Distance(point, headBox.position) < 0.2f : head && Vector3.Distance(point, head.position) < 0.17f;
        if (headshot) { damage = Mathf.Max(damage, health + 1f); Headshots++; }
        lean = Mathf.Min(1f, lean + 0.6f);             // knocked back by it
        base.Hit(damage, point, dir);
        if (health <= 0) Die(); else onWound?.Invoke(this);
    }

    public void Die()
    {
        if (Dead) return;
        Dead = true; Killed++;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        onDeath?.Invoke(this);
    }

    /// <summary>For the cinematic: free of the seat, the dead pose kept, moved by hand from here on.</summary>
    public void TakeOut()
    {
        if (!Dead) { Dead = true; }
        if (anim) anim.enabled = false;
        slumped = true; enabled = false; seat = null; transform.SetParent(null, true);
    }

    // a body dropped from about 80 cm to the road: the deep thump of the weight, the slap of cloth and kit, the
    // rifle's sling buckle and a magazine pouch rattling a moment after
    static AudioClip thud, doorOpen, doorShut;
    public static void Thud(Vector3 at, float volume)
    {
        if (!thud) thud = Synth("body fall", 0.75f, (t, r) =>
        {
            float body = Mathf.Sin(2 * Mathf.PI * (52f + 40f * Mathf.Exp(-t * 30f)) * t) * Mathf.Exp(-t * 16f) * 0.95f;
            float slap = ((float)r.NextDouble() * 2 - 1) * Mathf.Exp(-t * 55f) * 0.55f;
            float cloth = ((float)r.NextDouble() * 2 - 1) * Mathf.Exp(-Mathf.Abs(t - 0.05f) * 30f) * 0.18f;
            float rattle = t > 0.09f ? Mathf.Sin(2 * Mathf.PI * 2350f * t) * Mathf.Exp(-(t - 0.09f) * 60f) * 0.12f + Mathf.Sin(2 * Mathf.PI * 3100f * t) * Mathf.Exp(-(t - 0.16f) * 70f) * (t > 0.16f ? 0.08f : 0f) : 0f;
            float settle = t > 0.22f ? Mathf.Sin(2 * Mathf.PI * 70f * t) * Mathf.Exp(-(t - 0.22f) * 25f) * 0.25f : 0f;
            return body + slap + cloth + rattle + settle;
        });
        Play(thud, at, volume);
    }
    public static void DoorSound(Vector3 at, bool shut)
    {
        if (!doorOpen) doorOpen = Synth("door open", 0.45f, (t, r) => Mathf.Sin(2 * Mathf.PI * 1900f * t) * Mathf.Exp(-t * 45f) * 0.25f + ((float)r.NextDouble() * 2 - 1) * Mathf.Exp(-t * 35f) * 0.2f + Mathf.Sin(2 * Mathf.PI * 140f * t) * Mathf.Exp(-t * 20f) * 0.3f);
        if (!doorShut) doorShut = Synth("door shut", 0.6f, (t, r) => Mathf.Sin(2 * Mathf.PI * (90f + 60f * Mathf.Exp(-t * 40f)) * t) * Mathf.Exp(-t * 14f) * 0.9f + ((float)r.NextDouble() * 2 - 1) * Mathf.Exp(-t * 60f) * 0.6f + Mathf.Sin(2 * Mathf.PI * 820f * t) * Mathf.Exp(-t * 22f) * 0.15f);
        Play(shut ? doorShut : doorOpen, at, shut ? 1f : 0.8f);
    }
    static AudioClip Synth(string name, float seconds, System.Func<float, System.Random, float> f)
    {
        const int rate = 44100; int n = (int)(seconds * rate); var d = new float[n]; var r = new System.Random(name.Length * 7919);
        float peak = 0; for (int i = 0; i < n; i++) { d[i] = f(i / (float)rate, r); peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
        if (peak > 0) for (int i = 0; i < n; i++) d[i] = d[i] / peak * 0.9f * Mathf.Min(1f, (n - i) / 800f);
        var c = AudioClip.Create(name, n, 1, rate, false); c.SetData(d, 0); return c;
    }
    static void Play(AudioClip c, Vector3 at, float v)
    {
        var g = new GameObject(c.name); g.transform.position = at;
        var a = g.AddComponent<AudioSource>(); a.clip = c; a.volume = v; a.spatialBlend = 1f; a.minDistance = 3f; a.maxDistance = 60f; a.rolloffMode = AudioRolloffMode.Linear; a.Play();
        Destroy(g, c.length + 0.1f);
    }

    /// <summary>Out of the seat: the dead thrown down beside the truck, a mate getting out.</summary>
    public void Unseat(Vector3 at, Quaternion rot, bool lying)
    {
        enabled = false; transform.SetParent(null, true); transform.SetPositionAndRotation(at, rot);
        if (lying)
        {
            if (anim) anim.enabled = false;
            transform.rotation = rot * Quaternion.Euler(-90f, 0, 0); transform.position = at + Vector3.up * 0.15f;
        }
        else if (anim && HasParam(CrouchP)) anim.SetBool(CrouchP, false);
    }

    void LateUpdate()
    {
        if (!seat) return;
        if (!anim || !hips) { if (Dead && !slumped) { slumped = true; transform.localRotation = Quaternion.Euler(38f, 0, Driver ? 0 : 50f); } return; }
        if (Dead)
        {
            if (slumped) return;
            // the last pose stays; the body goes: forward over the wheel, or over against the gun
            slumped = true; anim.enabled = false;
            var right = seat.right; var fwd = seat.forward;
            // (from the upright seat he now keeps alive: further over than it was from the old hunch)
            if (spine) spine.rotation = Quaternion.AngleAxis(Driver ? 30f : 26f, right) * Quaternion.AngleAxis(Driver ? 0 : -22f, fwd) * spine.rotation;
            if (chest && chest != spine) chest.rotation = Quaternion.AngleAxis(18f, right) * chest.rotation;
            if (head) head.rotation = Quaternion.AngleAxis(38f, right) * Quaternion.AngleAxis(Driver ? 18f : -25f, fwd) * head.rotation;
            foreach (var (a, b) in new[] { (uaL, faL), (uaR, faR) })
                if (a) a.rotation = Quaternion.AngleAxis(25f, right) * a.rotation;
            return;
        }
        float dt = Time.deltaTime;
        lean = Mathf.MoveTowards(lean, 0f, dt * 2.5f); kick = Mathf.MoveTowards(kick, 0f, dt * 9f); work = Mathf.MoveTowards(work, working ? 1f : 0f, dt * 2.2f);
        if (rest != null)
        {
            var how = new SeatRig.How { driver = Driver, lean = lean, headYaw = headYaw, headPitch = headPitch, look = look, steer = steer, sway = sway, kick = kick, work = work,
                                        feed = feed ? feed.position : (Vector3?)null, sight = sight ? sight.position : (Vector3?)null, sink = sink, breathSeed = seed, exertion = Friendly ? 0f : 0.15f };
            LookDir = SeatRig.Pose(rest, seat, hL, hR, fL, fR, how, uaL, faL, haL, uaR, faR, haR, ulL, llL, ftL, ulR, llR, ftR);
            // Sat up straight, the driver's head came through the cab roof (hunched, it had been under it): once he is
            // posed the roof over his head is measured, and he is let down into the seat by what his skull needs
            // (measured on his third frame and again a little later: on the frame the truck is built its colliders are
            // not yet where it stands, and the first measure met the wrong thing or nothing - 2 cm in one truck, 25 in the other)
            if (Driver && head && ++posed <= 45 && (posed == 3 || posed == 20 || posed == 45)) sink = HeadRoom();
        }
        else
        {
            SeatRig.Pose(seat, hL, hR, fL, fR, Driver, lean, headYaw, hips, spine, chest, head, uaL, faL, haL, uaR, faR, haR, ulL, llL, ftL, ulR, llR, ftR);
            LookDir = Quaternion.AngleAxis(headYaw, seat.up) * seat.forward;
        }
        if (!collidersMade && !Friendly) MakeColliders();
    }

    // The roof over the joint of his head (the top of his skull is 19 cm above it, and 3 cm to spare): how much is
    // missing. Looked for both ways - up from his head to the roof's underside, and down from a metre above it to the
    // lowest thing over the joint (a low coupe's roof is below the top of his skull: a ray upward starts beyond it).
    float HeadRoom()
    {
        Physics.SyncTransforms();
        var up = seat.up; var at = head.position + up * sink; float roof = 9f;        // (where his head would be, not let down)
        bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
        foreach (var h in Physics.RaycastAll(at - up * 0.04f, up, 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && !NoClip.IsMan(h.collider)) roof = Mathf.Min(roof, h.distance - 0.04f);
        Physics.queriesHitBackfaces = back;
        foreach (var h in Physics.RaycastAll(at + up * 1.0f, -up, 1.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && !NoClip.IsMan(h.collider)) roof = Mathf.Min(roof, 1.0f - h.distance);
        return roof > 8f ? 0f : Mathf.Clamp(0.22f - roof, 0f, 0.30f);
    }

    internal static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
        if (!a || !b || !c) return;
        Vector3 pa = a.position, pb = b.position;
        float l1 = (pb - pa).magnitude, l2 = (c.position - pb).magnitude;
        var toT = target - pa;
        float dist = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f);
        var dir = toT.normalized;
        float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist), -1, 1);
        var perp = pole - dir * Vector3.Dot(pole, dir); if (perp.sqrMagnitude < 1e-6f) perp = Vector3.down; perp.Normalize();
        var elbow = pa + dir * (l1 * cosA) + perp * (l1 * Mathf.Sqrt(1 - cosA * cosA));
        var hand = pa + dir * dist;
        a.rotation = Quaternion.FromToRotation(pb - pa, elbow - pa) * a.rotation;
        b.rotation = Quaternion.FromToRotation(c.position - b.position, hand - elbow) * b.rotation;
    }
}

// A man posed in a seat after his animation each frame: hips on the seat, upright from the waist and a little forward,
// feet to the pedals or the footrest, hands to the wheel or the gun's handwheels (two-bone reach). The seated crew
// (SeatedCrew) and you in the cinematic of taking a truck (on the gunner's seat behind the gun) are put in it alike.
public static class SeatRig
{
    /// <summary>A body's back, neck, head and shoulders as they are in its bind pose (the T-pose its skin was made in),
    /// each in the body's own frame there - up his spine, forward out of his chest. With it a bone can be SET, whatever
    /// the clip playing has done to it: "upright, leaning this much, looking that way" is the frame times the bone's
    /// rest. Null where the skin's bind pose cannot be read (then the seat falls back on bending the clip's pose).</summary>
    public class Rest
    {
        public Transform hips, spine, chest, upper, neck, head, shL, shR, haL, haR;
        public Quaternion rHips, rSpine, rChest, rUpper, rNeck, rHead, rShL, rShR, rHaL, rHaR;
        public Transform[] fgL, fgR; public Quaternion[] rFgL, rFgR;       // the four fingers of each hand, three joints each (index first)

        public static Rest Of(Animator a)
        {
            if (!a || !a.isHuman) return null;
            Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
            var r = new Rest { hips = B(HumanBodyBones.Hips), spine = B(HumanBodyBones.Spine), chest = B(HumanBodyBones.Chest), upper = B(HumanBodyBones.UpperChest),
                               neck = B(HumanBodyBones.Neck), head = B(HumanBodyBones.Head), shL = B(HumanBodyBones.LeftShoulder), shR = B(HumanBodyBones.RightShoulder) };
            Transform uaL = B(HumanBodyBones.LeftUpperArm), uaR = B(HumanBodyBones.RightUpperArm);
            if (!r.hips || !r.spine || !r.head || !uaL || !uaR) return null;
            if (r.chest == r.spine) r.chest = null; if (r.upper == r.chest) r.upper = null;
            // the skin that carries these bones, and where each stood when it was bound
            foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh; var bones = smr.bones; if (!mesh || bones == null) continue;
                var bp = mesh.bindposes; if (bp.Length != bones.Length || bp.Length == 0) continue;
                var l2w = smr.transform.localToWorldMatrix;
                bool Bind(Transform t, out Vector3 pos, out Quaternion rot)
                {
                    pos = default; rot = Quaternion.identity; if (!t) return false;
                    int i = System.Array.IndexOf(bones, t); if (i < 0) return false;
                    var m = l2w * bp[i].inverse; pos = m.GetColumn(3); rot = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1)); return true;
                }
                if (!Bind(r.hips, out var pH, out var qH) || !Bind(r.spine, out _, out var qS) || !Bind(r.head, out var pHd, out var qHd) || !Bind(uaL, out var pL, out _) || !Bind(uaR, out var pR, out _)) continue;
                var up = (pHd - pH).normalized; var right = Vector3.ProjectOnPlane(pR - pL, up).normalized; var fwd = Vector3.Cross(right, up);
                if (up.sqrMagnitude < 0.5f || right.sqrMagnitude < 0.5f) continue;
                var inv = Quaternion.Inverse(Quaternion.LookRotation(fwd, up));
                r.rHips = inv * qH; r.rSpine = inv * qS; r.rHead = inv * qHd;
                if (Bind(r.chest, out _, out var q)) r.rChest = inv * q; else r.chest = null;
                if (Bind(r.upper, out _, out q)) r.rUpper = inv * q; else r.upper = null;
                if (Bind(r.neck, out _, out q)) r.rNeck = inv * q; else r.neck = null;
                if (Bind(r.shL, out _, out q)) r.rShL = inv * q; else r.shL = null;
                if (Bind(r.shR, out _, out q)) r.rShR = inv * q; else r.shR = null;
                // his hands and fingers, to close them on a steering wheel
                r.haL = B(HumanBodyBones.LeftHand); r.haR = B(HumanBodyBones.RightHand);
                if (Bind(r.haL, out _, out q)) r.rHaL = inv * q; else r.haL = null;
                if (Bind(r.haR, out _, out q)) r.rHaR = inv * q; else r.haR = null;
                r.fgL = new Transform[12]; r.fgR = new Transform[12]; r.rFgL = new Quaternion[12]; r.rFgR = new Quaternion[12];
                for (int i = 0; i < 12; i++)
                {
                    var fl = B((HumanBodyBones)((int)HumanBodyBones.LeftIndexProximal + i)); var fr = B((HumanBodyBones)((int)HumanBodyBones.RightIndexProximal + i));
                    if (Bind(fl, out _, out q)) { r.fgL[i] = fl; r.rFgL[i] = inv * q; }
                    if (Bind(fr, out _, out q)) { r.fgR[i] = fr; r.rFgR[i] = inv * q; }
                }
                return r;
            }
            return null;
        }
    }

    /// <summary>How he sits this frame.</summary>
    public struct How
    {
        public bool driver; public float lean, headYaw, headPitch, steer, sway, kick, work, sink, breathSeed, exertion;
        public Vector3? look, feed, sight;
    }

    // The seated man, set bone by bone (see Rest):
    //   the driver   back against his seat, 5 degrees off the upright; chest, neck and head level, his eyes in the
    //                middle of the glass; hands at nine and three, going round with the wheel; knees low in front of
    //                the seat, feet on the pedals; thrown a little forward braking, back pulling away
    //   the gunner   upright and into his sight: 4-8 degrees forward, as far as brings his eye behind it; chest open,
    //                head up and along his barrels (it goes up and down with them); knees apart either side of the
    //                mount, feet on the rests; his shoulders take each round; one hand to the feed for a new belt
    // Both breathe (TacticalBreath) and look about them. Returns the way his head is turned.
    public static Vector3 Pose(Rest r, Transform seat, Transform hL, Transform hR, Transform fL, Transform fR, in How h,
        Transform uaL, Transform faL, Transform haL, Transform uaR, Transform faR, Transform haR,
        Transform ulL, Transform llL, Transform ftL, Transform ulR, Transform llR, Transform ftR)
    {
        Vector3 up = seat.up, fwd = seat.forward, right = seat.right;
        var basis = Quaternion.LookRotation(fwd, up);
        Quaternion F(float pitch, float yaw = 0f, float roll = 0f) => Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(pitch, right) * Quaternion.AngleAxis(roll, fwd) * basis;
        // (a roof too low for him: down into the seat by up to 20 cm, and for the rest he lies back in it, as a man does in a low car)
        var hipAt = seat.position + up * (0.10f - Mathf.Min(h.sink, 0.20f)) - fwd * 0.02f;
        // his back: off the upright by so much (forward is +)
        float lean = h.driver ? -5f - Mathf.Max(0f, h.sink - 0.20f) * 220f : 8.5f, roll = 0f;                 // (the chest; from his hips to his head it comes to 4-6 degrees)
        if (!h.driver && h.sight.HasValue)
        {
            // as far forward (and to the side) as brings his eye behind the sight - within what a man sits like
            var to = seat.InverseTransformDirection(h.sight.Value - (hipAt + up * 0.52f)); to.y = Mathf.Max(0.15f, to.y + 0.52f);
            lean = Mathf.Clamp(Mathf.Atan2(to.z, to.y) * Mathf.Rad2Deg, 7.5f, 10f); roll = Mathf.Clamp(-Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg, -5f, 5f);
        }
        lean += -h.lean * 20f + h.sway - h.kick * 2.2f + h.work * 7f;
        float pelvis = h.driver ? -9f : 0f;                      // the driver's pelvis is rolled back in his seat; the gunner sits up on his
        r.hips.rotation = F(pelvis) * r.rHips; r.hips.position = hipAt;
        r.spine.rotation = F(Mathf.Lerp(pelvis, lean, 0.6f), 0f, roll * 0.5f) * r.rSpine;
        if (r.chest) r.chest.rotation = F(lean, 0f, roll) * r.rChest;
        if (r.upper) r.upper.rotation = F(lean - h.kick * 1.5f, 0f, roll) * r.rUpper;
        float top = lean - h.kick * 1.5f;
        if (r.shL) r.shL.rotation = F(top, 0f, roll - h.kick * 2f) * r.rShL;
        if (r.shR) r.shR.rotation = F(top, 0f, roll + h.kick * 2f) * r.rShR;
        // his head: level, looking where he is told (a place, or so far round), the neck taking part of it
        float yaw = h.headYaw, pitch = h.headPitch;
        Vector3? look = h.work > 0.5f && h.feed.HasValue ? h.feed : h.look;
        if (look.HasValue)
        {
            var l = seat.InverseTransformDirection((look.Value - r.head.position).normalized);
            yaw = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(Mathf.Clamp(l.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
        yaw = Mathf.Clamp(yaw, -85f, 85f); pitch = Mathf.Clamp(pitch, -32f, 38f);
        if (r.neck) r.neck.rotation = F(top * (h.driver ? 0.4f : 0.8f) + pitch * 0.4f, yaw * 0.4f) * r.rNeck;      // the gunner's neck goes forward with his chest, to the sight
        r.head.rotation = F(pitch, yaw) * r.rHead;
        var dir = Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(pitch, right) * fwd;
        // alive: the chest, the shoulders, the small movements of a man on watch
        var b = TacticalBreath.Evaluate(Time.time, h.breathSeed, h.exertion, look.HasValue ? 0.25f : 1f);
        TacticalBreath.ApplyToUpperBody(seat, r.spine, r.chest, r.upper, r.shL, r.shR, r.neck, r.head, b, 1f, 1f);
        // legs: the knees in front of the seat (the gunner's apart, the mount between them), feet on the pedals / rests
        var knee = h.driver ? fwd * 0.92f + up * 0.14f : fwd * 0.95f + up * 0.18f; float apart = h.driver ? 0.10f : 0.22f;
        if (fL && ulL) SeatedCrew.TwoBone(ulL, llL, ftL, fL.position, knee - right * apart);
        if (fR && ulR) SeatedCrew.TwoBone(ulR, llR, ftR, fR.position, knee + right * apart);
        // arms: the driver's hands go round with the wheel; the gunner's left leaves its handwheel for the feed
        Vector3? tL = hL ? hL.position : (Vector3?)null, tR = hR ? hR.position : (Vector3?)null;
        bool wheel = h.driver && tL.HasValue && tR.HasValue; var turn = Quaternion.identity; var axis = (-fwd * 0.866f + up * 0.5f).normalized;      // the wheel's face is to his chest
        if (wheel)
        {
            var c = (tL.Value + tR.Value) * 0.5f;
            turn = Quaternion.AngleAxis(Mathf.Clamp(h.steer, -65f, 65f), axis);
            tL = c + turn * (tL.Value - c); tR = c + turn * (tR.Value - c);
            // his wrists a hand's depth this side of the rim and just outside it: the fingers go round it (Grip, below)
            if (r.haL && r.haR) { tL += axis * 0.07f - turn * right * 0.025f; tR += axis * 0.07f + turn * right * 0.025f; }
        }
        if (!h.driver && h.work > 0.01f && h.feed.HasValue && tL.HasValue) tL = Vector3.Lerp(tL.Value, h.feed.Value, Mathf.SmoothStep(0f, 1f, h.work));
        if (tL.HasValue && uaL) SeatedCrew.TwoBone(uaL, faL, haL, tL.Value, -up - right * 0.6f);
        if (tR.HasValue && uaR) SeatedCrew.TwoBone(uaR, faR, haR, tR.Value, -up + right * 0.6f);
        if (wheel && r.haL && r.haR)
        {
            Grip(r.haL, r.rHaL, r.fgL, r.rFgL, basis, turn, -axis, right, up, -1f);
            Grip(r.haR, r.rHaR, r.fgR, r.rFgR, basis, turn, -axis, right, up, 1f);
        }
        return dir;
    }

    // A hand closed on the rim of the wheel at nine / three: set from the bind pose (there his fingers point out to
    // his side, palm down) - the fingers through the wheel past the rim, the palm to the wheel's centre, the thumb up
    // the rim, and the four fingers curled round it. The clip's hand (open, palm up, holding a rifle that is not
    // there) is not used.
    static readonly float[] Curl = { 48f, 112f, 150f };
    static void Grip(Transform hand, Quaternion rHand, Transform[] fg, Quaternion[] rFg, Quaternion basis, Quaternion turn, Vector3 through, Vector3 right, Vector3 up, float side)
    {
        Vector3 fs = right * side, ns = -up;
        var qw = Quaternion.LookRotation(turn * through, turn * (-right * side)) * Quaternion.Inverse(Quaternion.LookRotation(fs, ns));
        hand.rotation = qw * (basis * rHand);
        var flex = qw * Vector3.Cross(fs, ns);
        for (int i = 0; i < fg.Length; i++) if (fg[i]) fg[i].rotation = Quaternion.AngleAxis(Curl[i % 3], flex) * qw * (basis * rFg[i]);
    }

    /// <summary>How he holds himself, for the probes: the line from his hips to his head off the upright (degrees,
    /// forward +; zero in the bind pose), his head over his hips (cm forward), the line of his neck off the upright
    /// (about 20 degrees in a level head on this skeleton), his higher knee above his hip joints (cm).</summary>
    public static string Posture(Animator a, Transform seat, out float backDeg, out float headDrop, out float kneeUp)
    {
        backDeg = headDrop = kneeUp = 0;
        if (!a || !seat) return "no body";
        Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
        Transform hips = B(HumanBodyBones.Hips), neck = B(HumanBodyBones.Neck) ?? B(HumanBodyBones.Head), head = B(HumanBodyBones.Head), kL = B(HumanBodyBones.LeftLowerLeg), kR = B(HumanBodyBones.RightLowerLeg);
        if (!hips || !head) return "no body";
        var back = seat.InverseTransformDirection(head.position - hips.position);
        backDeg = Mathf.Atan2(back.z, back.y) * Mathf.Rad2Deg;
        // the head's own up: from the neck to the crown is not a bone, so by the line from the neck joint to the head joint
        var hd = seat.InverseTransformDirection(head.position - neck.position);
        headDrop = neck != head ? Mathf.Atan2(hd.z, hd.y) * Mathf.Rad2Deg : 0f;
        float ky = Mathf.Max(kL ? seat.InverseTransformPoint(kL.position).y : -9f, kR ? seat.InverseTransformPoint(kR.position).y : -9f) - seat.InverseTransformPoint(hips.position).y;
        kneeUp = ky * 100f;
        float fwdCm = seat.InverseTransformPoint(head.position).z * 100f - seat.InverseTransformPoint(hips.position).z * 100f;
        return $"hips to head {backDeg:F1} deg off the upright, head {fwdCm:F0} cm forward of his hips, neck line {headDrop:F0} deg forward, knees {kneeUp:F0} cm above his hips";
    }

    public static void Pose(Transform seat, Transform hL, Transform hR, Transform fL, Transform fR, bool driver, float lean, float headYaw,
        Transform hips, Transform spine, Transform chest, Transform head, Transform uaL, Transform faL, Transform haL, Transform uaR, Transform faR, Transform haR,
        Transform ulL, Transform llL, Transform ftL, Transform ulR, Transform llR, Transform ftR)
    {
        if (!seat || !hips) return;
        var up = seat.up;
        // the hips on the seat (the hip joints stand about 10 cm above what he sits on)
        hips.position = seat.position + up * 0.10f - seat.forward * 0.02f;
        // upright from the waist, a little forward into the gun or the wheel; knocked back for a moment when hit
        if (spine)
        {
            var spineUp = (chest ? chest.position : spine.position) - hips.position;
            var tilt = Quaternion.FromToRotation(spineUp, Quaternion.AngleAxis(driver ? 6f : 14f, seat.right) * up);
            spine.rotation = Quaternion.AngleAxis(-lean * 20f, seat.right) * tilt * spine.rotation;
        }
        if (head && Mathf.Abs(headYaw) > 0.1f) head.rotation = Quaternion.AngleAxis(headYaw, up) * head.rotation;
        // legs: knees up and forward, feet on the floor
        var knee = seat.forward + up * 0.6f;
        if (fL && ulL) SeatedCrew.TwoBone(ulL, llL, ftL, fL.position, knee - seat.right * 0.15f);
        if (fR && ulR) SeatedCrew.TwoBone(ulR, llR, ftR, fR.position, knee + seat.right * 0.15f);
        // arms: hands to the wheel or the gun, elbows down and out
        if (hL && uaL) SeatedCrew.TwoBone(uaL, faL, haL, hL.position, -up - seat.right * 0.6f);
        if (hR && uaR) SeatedCrew.TwoBone(uaR, faR, haR, hR.position, -up + seat.right * 0.6f);
    }

    public static void Pose(Animator a, Transform seat, Transform hL, Transform hR, Transform fL, Transform fR, bool driver)
    {
        if (!a || !a.isHuman) return;
        Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
        var spine = B(HumanBodyBones.Spine);
        Pose(seat, hL, hR, fL, fR, driver, 0f, 0f, B(HumanBodyBones.Hips), spine, B(HumanBodyBones.Chest) ?? spine, B(HumanBodyBones.Head),
             B(HumanBodyBones.LeftUpperArm), B(HumanBodyBones.LeftLowerArm), B(HumanBodyBones.LeftHand), B(HumanBodyBones.RightUpperArm), B(HumanBodyBones.RightLowerArm), B(HumanBodyBones.RightHand),
             B(HumanBodyBones.LeftUpperLeg), B(HumanBodyBones.LeftLowerLeg), B(HumanBodyBones.LeftFoot), B(HumanBodyBones.RightUpperLeg), B(HumanBodyBones.RightLowerLeg), B(HumanBodyBones.RightFoot));
    }

    /// <summary>How well a seated man sits: hips from the seat, each hand and foot from its place (cm).</summary>
    public static string Measure(Animator a, Transform seat, Transform hL, Transform hR, Transform fL, Transform fR, out float worst)
    {
        worst = 0;
        if (!a || !seat) return "no body";
        float D(HumanBodyBones b, Transform t, Vector3 off = default) { var x = a.GetBoneTransform(b); if (!x || !t) return 0; float d = Vector3.Distance(x.position, t.position + off) * 100f; return d; }
        float hp = D(HumanBodyBones.Hips, seat, seat.up * 0.10f - seat.forward * 0.02f), l = D(HumanBodyBones.LeftHand, hL), r = D(HumanBodyBones.RightHand, hR), fl = D(HumanBodyBones.LeftFoot, fL), fr = D(HumanBodyBones.RightFoot, fR);
        worst = Mathf.Max(hp, l, r, fl, fr);
        return $"hips {hp:F0} cm from the seat, hands {l:F0}/{r:F0} cm, feet {fl:F0}/{fr:F0} cm";
    }
}

/// <summary>You on the gunner's seat for the rest of the cinematic of taking a truck (your body is hidden once you are
/// behind the sight): after every other pose of the frame.</summary>
[DefaultExecutionOrder(2000)]
public class SeatPose : MonoBehaviour
{
    public Transform seat, hL, hR, fL, fR; Animator a;
    void Start() { a = GetComponentInChildren<Animator>(); }
    void LateUpdate()
    {
        if (!seat) return;
        transform.SetPositionAndRotation(seat.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.forward, Vector3.up).normalized + Vector3.forward * 1e-4f));
        SeatRig.Pose(a, seat, hL, hR, fL, fR, false);
    }
}
