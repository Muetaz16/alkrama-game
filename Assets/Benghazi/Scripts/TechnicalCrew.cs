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
            if (HasParam(CrouchP)) anim.SetBool(CrouchP, true);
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
        if (health <= 0) Die();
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
            if (spine) spine.rotation = Quaternion.AngleAxis(Driver ? 24f : 18f, right) * Quaternion.AngleAxis(Driver ? 0 : -22f, fwd) * spine.rotation;
            if (chest && chest != spine) chest.rotation = Quaternion.AngleAxis(14f, right) * chest.rotation;
            if (head) head.rotation = Quaternion.AngleAxis(38f, right) * Quaternion.AngleAxis(Driver ? 18f : -25f, fwd) * head.rotation;
            foreach (var (a, b) in new[] { (uaL, faL), (uaR, faR) })
                if (a) a.rotation = Quaternion.AngleAxis(25f, right) * a.rotation;
            return;
        }
        lean = Mathf.MoveTowards(lean, 0f, Time.deltaTime * 2.5f);
        SeatRig.Pose(seat, hL, hR, fL, fR, Driver, lean, headYaw, hips, spine, chest, head, uaL, faL, haL, uaR, faR, haR, ulL, llL, ftL, ulR, llR, ftR);
        if (!collidersMade && !Friendly) MakeColliders();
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
