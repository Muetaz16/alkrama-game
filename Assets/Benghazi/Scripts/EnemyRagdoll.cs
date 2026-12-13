using System.Collections.Generic;
using UnityEngine;

// A dead man's body under physics (owner, Dec 2026: "not a sack of rubbish or a stiff wooden doll"): eleven bodies on
// the humanoid's bones - hips, chest, head, upper and lower arms, thighs, shins - about 82 kg as a man is weighted,
// held by joints that bend only as a man bends (the knee and the elbow one way only, the neck never round past what a
// neck turns). Built when he dies, never before (a live man carries no physics): his bones are put in the bind pose
// for a moment so each joint's zero is the anatomical one, the joints made, his pose put back the same frame.
//   Activate: the animation hands over to physics in the frame it stops - each bone keeps the speed it was moving at
//   (measured over the death clip's first frames), plus the shot or the blast.
//   Carry / Release: held by the chest (the cinematic: heaved over the rail, dragged from the cab) - arms, legs and
//   head hang and swing under their own weight; let go with the throw's speed.
// A body still for half a second (or 3.5 s after it went down, whatever it is doing) is frozen where it lies:
// kinematic, no colliders - nothing left for the physics. At most five move at once; a sixth freezes the oldest.
// The colliders are on Ignore Raycast: the ground, walls and trucks stop the body; rounds, the AI's eyes and the
// ground checks of the living go through it.
public class EnemyRagdoll : MonoBehaviour
{
    public const int MaxActive = 5;
    public const float FreezeAfter = 3.0f;           // (from his taking over; the death clip's 0.25-0.45 s before it: 3.5 s at most from the round)
    static readonly List<EnemyRagdoll> live = new();
    public static int Made, Activated, Frozen, MaxConcurrent, Exploded;
    public static float WorstSpeed, BuildMs;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); CutShort = 0; Corrected = 0; Made = Activated = Frozen = MaxConcurrent = Exploded = 0; WorstSpeed = BuildMs = 0; }

    public static int ActiveCount { get { live.RemoveAll(r => !r); return live.Count; } }

    // the parts: bone, parent part, mass (kg), the joint (hinge axis = bone x the way it bends; flexion limits; the
    // two swings: about the bone, and about the third axis)
    enum P { Hips, Chest, Head, ArmL, ForeL, ArmR, ForeR, ThighL, ShinL, ThighR, ShinR }
    static readonly HumanBodyBones[] BoneOf = { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg };
    static readonly P[] ParentOf = { P.Hips, P.Hips, P.Chest, P.Chest, P.ArmL, P.Chest, P.ArmR, P.Hips, P.ThighL, P.Hips, P.ThighR };
    static readonly float[] Mass = { 15f, 22f, 6f, 2.4f, 1.9f, 2.4f, 1.9f, 9.5f, 5.3f, 9.5f, 5.3f };      // 81.2 kg
    // flexion range (deg, + = the way the joint bends), swing about the bone (axial twist), swing about the third axis
    static readonly (float lo, float hi, float axial, float side)[] Limit = {
        (0, 0, 0, 0),
        (-18f, 32f, 22f, 16f),          // the spine: forward 32, back 18; turning 22; to the side 16
        (-30f, 42f, 40f, 22f),          // the neck: chin down 42, back 30; turning 40; tilting 22
        (-40f, 95f, 55f, 75f),          // shoulder (from the T-pose): forward 95, back 40; rolling 55; up/down 75
        (0f, 140f, 50f, 3f),            // elbow: one way only, 0..140; the forearm's roll 50
        (-40f, 95f, 55f, 75f),
        (0f, 140f, 50f, 3f),
        (-18f, 100f, 22f, 32f),         // hip: forward 100, back 18; turning 22; out and in 32
        (0f, 135f, 4f, 3f),             // knee: one way only, 0..135
        (-18f, 100f, 22f, 32f),
        (0f, 135f, 4f, 3f) };
    // PhysX measures a twist the other way round from the joint's own body (Unity's ragdoll wizard: the knee -80..0)
    public static float TwistSign = -1f;

    Animator anim; SkinnedMeshRenderer skin;
    readonly Transform[] bone = new Transform[11];
    readonly Rigidbody[] rb = new Rigidbody[11];
    readonly List<Collider> cols = new();
    readonly Vector3[] lastPos = new Vector3[11], vel = new Vector3[11];
    readonly Vector3[] hingeLocal = new Vector3[11];          // each joint's hinge in its parent's frame (for the probe)
    bool built, on, frozen, tracking, carried; float onAt, stillFor, lastT;
    Rigidbody carryBody; readonly List<(Collider a, Collider b)> ignored = new();
    public System.Action<EnemyRagdoll, Vector3, float> onLand; bool landed;
    public bool On => on; public bool IsFrozen => frozen; public bool Landed => landed; public bool Carried => carried;
    public float TopSpeed { get; private set; }
    public Vector3 HipsPos => bone[0] ? bone[0].position : transform.position;
    public Transform Hips => bone[0];
    public Transform Chest => bone[1];
    public IEnumerable<Collider> Colliders => cols;

    public static EnemyRagdoll For(GameObject man)
    {
        var r = man.GetComponent<EnemyRagdoll>(); if (r) return r;
        r = man.AddComponent<EnemyRagdoll>(); return r.Init() ? r : null;
    }

    bool Init()
    {
        anim = GetComponentInChildren<Animator>(); if (!anim || !anim.isHuman) { Destroy(this); return false; }
        for (int i = 0; i < 11; i++) bone[i] = anim.GetBoneTransform(BoneOf[i]);
        if (!bone[1]) bone[1] = anim.GetBoneTransform(HumanBodyBones.Spine);
        for (int i = 0; i < 11; i++) if (!bone[i]) { Destroy(this); return false; }
        foreach (var s in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s.enabled && s.bones != null && System.Array.IndexOf(s.bones, bone[0]) >= 0 && (!skin || s.sharedMesh && skin.sharedMesh && s.sharedMesh.vertexCount > skin.sharedMesh.vertexCount)) skin = s;
        return true;
    }

    /// <summary>Starts recording the bones' speeds (call when the death clip starts; Activate hands them on).</summary>
    public void Track() { tracking = true; lastT = -1f; }

    void LateUpdate()
    {
        if (!tracking || on) return;
        float dt = Time.deltaTime;
        for (int i = 0; i < 11; i++)
        {
            var p = bone[i].position;
            if (lastT >= 0 && dt > 1e-4f) vel[i] = Vector3.Lerp(vel[i], (p - lastPos[i]) / dt, 0.6f);
            lastPos[i] = p;
        }
        lastT = Time.time;
    }

    // ---------- building ----------
    void Build()
    {
        if (built) return; built = true;
        float t0 = Time.realtimeSinceStartup;
        // his pose now, to put back
        var all = skin ? skin.bones : anim.GetComponentsInChildren<Transform>();
        var keepP = new Vector3[all.Length]; var keepR = new Quaternion[all.Length];
        for (int i = 0; i < all.Length; i++) if (all[i]) { keepP[i] = all[i].localPosition; keepR[i] = all[i].localRotation; }
        var rootP = transform.position; var rootR = transform.rotation;
        // the bind pose (the T-pose the soldier's skin was made in), upright in his own frame: the joints' zero
        bool tpose = skin && skin.sharedMesh && skin.sharedMesh.bindposes.Length == all.Length;
        if (tpose)
        {
            var bp = skin.sharedMesh.bindposes; var l2w = skin.transform.localToWorldMatrix;
            // parents before children: the skin's bone list is in hierarchy order for the soldier's model; set world
            // poses top-down by depth to be safe
            var order = new List<int>(); for (int i = 0; i < all.Length; i++) if (all[i]) order.Add(i);
            order.Sort((a, b) => Depth(all[a]).CompareTo(Depth(all[b])));
            foreach (int i in order)
            {
                var m = l2w * bp[i].inverse;
                all[i].SetPositionAndRotation(m.GetColumn(3), m.rotation);
            }
        }
        Physics.SyncTransforms();
        // the body's frame in the T-pose: his up, forward, right (from the hips and the legs)
        var up = (bone[1].position - bone[0].position).normalized;
        var right = (bone[9].position - bone[7].position); right = (right - up * Vector3.Dot(right, up)).normalized;     // left thigh to right thigh
        var fwd = Vector3.Cross(right, up);
        float s = Vector3.Distance(bone[0].position, bone[2].position) / 0.72f;   // his size against a 1.8 m man's hips-to-head
        int layer = 2;
        for (int i = 0; i < 11; i++)
        {
            var b = bone[i];
            var r = b.gameObject.AddComponent<Rigidbody>(); rb[i] = r;
            r.mass = Mass[i]; r.isKinematic = true; r.linearDamping = 0.08f; r.angularDamping = 1.2f;
            r.maxDepenetrationVelocity = 2.5f; r.maxAngularVelocity = i >= 3 ? 12f : 18f; r.solverIterations = 12; r.solverVelocityIterations = 4;
            r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            r.detectCollisions = false;
        }
        // colliders, sized off his bones (world sizes, on children that undo the bones' scale)
        Vector3 J(int i) => bone[i].position;
        var handL = anim.GetBoneTransform(HumanBodyBones.LeftHand); var handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot); var footR = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        var neck = anim.GetBoneTransform(HumanBodyBones.Neck) ?? bone[2];
        float hipW = Vector3.Distance(J(7), J(9));
        Cap(0, (J(0) + J(1)) * 0.5f * 0.6f + J(0) * 0.4f, right, 0.12f * s, hipW + 0.22f * s, layer);
        Box(1, (J(1) + neck.position) * 0.5f + fwd * 0.01f * s, up, fwd, new Vector3(Vector3.Distance(J(3), J(5)) * 0.78f, Vector3.Distance(J(1), neck.position) + 0.1f * s, 0.24f * s), layer);
        Sphere(2, J(2) + up * 0.09f * s + fwd * 0.02f * s, 0.11f * s, layer);
        Limb(3, J(3), J(4), 0.055f * s, layer); Limb(4, J(4), handL ? handL.position + (handL.position - J(4)).normalized * 0.09f * s : J(4), 0.045f * s, layer);
        Limb(5, J(5), J(6), 0.055f * s, layer); Limb(6, J(6), handR ? handR.position + (handR.position - J(6)).normalized * 0.09f * s : J(6), 0.045f * s, layer);
        Limb(7, J(7), J(8), 0.085f * s, layer); Limb(8, J(8), footL ? footL.position - up * 0.04f * s : J(8), 0.06f * s, layer);
        Limb(9, J(9), J(10), 0.085f * s, layer); Limb(10, J(10), footR ? footR.position - up * 0.04f * s : J(10), 0.06f * s, layer);
        if (footL) Box(8, footL.position - up * 0.03f * s + fwd * 0.07f * s, up, fwd, new Vector3(0.1f, 0.08f, 0.24f) * s, layer);
        if (footR) Box(10, footR.position - up * 0.03f * s + fwd * 0.07f * s, up, fwd, new Vector3(0.1f, 0.08f, 0.24f) * s, layer);
        // the joints, in the T-pose: hinge = bone x the way it bends
        for (int i = 1; i < 11; i++)
        {
            var parent = rb[(int)ParentOf[i]];
            Vector3 boneDir, flexDir;
            int child = i switch { 1 => -1, 2 => -1, 3 => 4, 4 => -2, 5 => 6, 6 => -3, 7 => 8, 8 => -4, 9 => 10, 10 => -5, _ => -1 };
            Vector3 end = child >= 0 ? J(child) : child == -2 ? (handL ? handL.position : J(4)) : child == -3 ? (handR ? handR.position : J(6)) : child == -4 ? (footL ? footL.position : J(8)) : child == -5 ? (footR ? footR.position : J(10)) : J(i) + up;
            boneDir = (end - J(i)).normalized;
            switch ((P)i)
            {
                case P.Chest: case P.Head: boneDir = up; flexDir = fwd; break;         // bending forward
                case P.ArmL: case P.ArmR: flexDir = fwd; break;                        // the arm swung forward
                case P.ForeL: case P.ForeR: flexDir = fwd; break;                      // the elbow (palms down in the T-pose: it folds forward)
                case P.ThighL: case P.ThighR: flexDir = fwd; break;                    // the thigh raised forward
                default: flexDir = -fwd; break;                                        // the knee: the shin goes back
            }
            var hinge = Vector3.Cross(boneDir, flexDir).normalized;
            var j = bone[i].gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parent; j.anchor = Vector3.zero; j.autoConfigureConnectedAnchor = true;
            j.axis = bone[i].InverseTransformDirection(hinge);
            j.swingAxis = bone[i].InverseTransformDirection(boneDir);
            var L = Limit[i];
            float lo = TwistSign > 0 ? L.lo : -L.hi, hi = TwistSign > 0 ? L.hi : -L.lo;
            j.lowTwistLimit = new SoftJointLimit { limit = lo }; j.highTwistLimit = new SoftJointLimit { limit = hi };
            j.swing1Limit = new SoftJointLimit { limit = L.axial }; j.swing2Limit = new SoftJointLimit { limit = L.side };
            j.twistLimitSpring = new SoftJointLimitSpring { spring = 0, damper = 0 }; j.swingLimitSpring = new SoftJointLimitSpring { spring = 0, damper = 0 };
            bool hingeJ = i == 4 || i == 6 || i == 8 || i == 10;          // elbows and knees: held to their limit harder (a blast bent a knee 16 deg back)
            j.enableProjection = true; j.projectionDistance = hingeJ ? 0.02f : 0.04f; j.projectionAngle = hingeJ ? 3f : 8f; j.enablePreprocessing = false;
            hingeLocal[i] = parent.transform.InverseTransformDirection(hinge);
        }
        // the parts of one body never push each other apart
        for (int a = 0; a < cols.Count; a++) for (int b = a + 1; b < cols.Count; b++) Physics.IgnoreCollision(cols[a], cols[b]);
        // each hinge's bend in the bind pose (the joint's zero): the probe measures from it
        foreach (int h in Hinges)
        {
            flex0[h] = RawFlexion(h);
            var end = h switch { 4 => anim.GetBoneTransform(HumanBodyBones.LeftHand), 6 => anim.GetBoneTransform(HumanBodyBones.RightHand), 8 => anim.GetBoneTransform(HumanBodyBones.LeftFoot), _ => anim.GetBoneTransform(HumanBodyBones.RightFoot) };
            endLocal[h] = Quaternion.Inverse(bone[h].rotation) * (end.position - bone[h].position);      // (world-scaled, in the bone's turn)
        }
        // his pose back
        transform.SetPositionAndRotation(rootP, rootR);
        for (int i = 0; i < all.Length; i++) if (all[i]) { all[i].localPosition = keepP[i]; all[i].localRotation = keepR[i]; }
        Physics.SyncTransforms();
        Made++; BuildMs = Mathf.Max(BuildMs, (Time.realtimeSinceStartup - t0) * 1000f);
    }

    static int Depth(Transform t) { int d = 0; while (t.parent) { d++; t = t.parent; } return d; }

    GameObject Holder(int i, Vector3 world, Quaternion rot, int layer)
    {
        var g = new GameObject("ragdoll " + bone[i].name); g.layer = layer; var t = g.transform; t.SetParent(bone[i], false);
        var ls = bone[i].lossyScale; t.localScale = new Vector3(1f / Mathf.Max(1e-5f, ls.x), 1f / Mathf.Max(1e-5f, ls.y), 1f / Mathf.Max(1e-5f, ls.z));
        t.SetPositionAndRotation(world, rot); return g;
    }
    void Cap(int i, Vector3 c, Vector3 axis, float r, float len, int layer)
    {
        var g = Holder(i, c, Quaternion.FromToRotation(Vector3.up, axis), layer);
        var cc = g.AddComponent<CapsuleCollider>(); cc.direction = 1; cc.radius = r; cc.height = Mathf.Max(len, r * 2.01f); cc.enabled = false; cols.Add(cc);
    }
    void Limb(int i, Vector3 a, Vector3 b, float r, int layer) => Cap(i, (a + b) * 0.5f, (b - a).normalized, r, (b - a).magnitude + r * 0.6f, layer);
    void Sphere(int i, Vector3 c, float r, int layer) { var g = Holder(i, c, Quaternion.identity, layer); var sc = g.AddComponent<SphereCollider>(); sc.radius = r; sc.enabled = false; cols.Add(sc); }
    void Box(int i, Vector3 c, Vector3 up, Vector3 fwd, Vector3 size, int layer)
    {
        var g = Holder(i, c, Quaternion.LookRotation(fwd, up), layer);
        var bc = g.AddComponent<BoxCollider>(); bc.size = size; bc.enabled = false; cols.Add(bc);
    }

    // ---------- under physics ----------
    /// <summary>Hands him to physics now: the bones keep the speed they had, plus `inherited` (the truck under him, his
    /// own run), plus the blow at `hitPoint`. False: no humanoid to build on.</summary>
    public bool Activate(Vector3 impulse, Vector3 hitPoint, Vector3 inherited)
    {
        if (on) { if (!frozen && impulse.sqrMagnitude > 0) Nearest(hitPoint).AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse); return true; }
        Build();
        MakeRoom();
        on = true; frozen = false; onAt = Time.time; stillFor = 0; Activated++;
        if (anim) anim.enabled = false;
        if (skin) skin.updateWhenOffscreen = true;
        foreach (var c in cols) c.enabled = true;
        for (int i = 0; i < 11; i++)
        {
            var r = rb[i]; r.isKinematic = false; r.detectCollisions = true;
            // thrown whole (a blast): every part the hips' speed - the clip's first violent moments, taken bone by
            // bone, wrenched the elbows and knees past their limits as physics took him
            var v = tracking ? (Thrown ? vel[0] : vel[i]) : Vector3.zero;
            if (v.magnitude > 6f) v = v.normalized * 6f;
            r.linearVelocity = v + inherited; r.angularVelocity = Vector3.zero;
        }
        tracking = false;
        if (impulse.sqrMagnitude > 0) Nearest(hitPoint).AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse);
        live.Add(this); MaxConcurrent = Mathf.Max(MaxConcurrent, ActiveCount);

        return true;
    }

    /// <summary>Activate after `delay` s (the death clip's first moments), then `after` (the rifle let go).</summary>
    public void ActivateAfter(float delay, Vector3 impulse, Vector3 hitPoint, Vector3 inherited, System.Action after = null)
    {
        Track(); StartCoroutine(Later());
        System.Collections.IEnumerator Later()
        {
            // the clip's first moments - cut short if his hips, chest or head meet something solid (falling back on to a
            // kerb, a block, a car): the clip knows nothing of them and would take him through
            float end = Time.time + delay;
            while (Time.time < end)
            {
                yield return null;
                if (Solid(bone[0].position, 0.13f) || Solid(bone[1].position, 0.14f) || Solid(bone[2].position, 0.11f)) { CutShort++; break; }
            }
            if (Activate(impulse, hitPoint, inherited)) after?.Invoke();
        }
    }

    bool Solid(Vector3 p, float r)
    {
        foreach (var h in Physics.OverlapSphere(p, r, Physics.DefaultRaycastLayers & ~(1 << 2), QueryTriggerInteraction.Ignore))
            if (!h.transform.IsChildOf(transform) && h.enabled) return true;
        return false;
    }
    public static int CutShort;
    /// <summary>Set before Activate for a blast: the body taken as one, not bone by bone.</summary>
    [System.NonSerialized] public bool Thrown;

    /// <summary>A loose thing of his (the rifle) frozen with him.</summary>
    public void AddLoose(Rigidbody r) { if (r) loose.Add(r); }
    readonly List<Rigidbody> loose = new();

    /// <summary>Held by the chest (moved by hand: MoveCarry); the rest hangs under physics. Collisions with `ignore`
    /// (the truck he is pulled out of) are off until he is clear of each of its parts.</summary>
    public bool Carry(IEnumerable<Collider> ignore)
    {
        if (!Activate(Vector3.zero, HipsPos, Vector3.zero)) return false;
        carried = true; carryBody = rb[1]; carryBody.isKinematic = true;
        if (ignore != null) foreach (var t in ignore) if (t && t.enabled) foreach (var c in cols) { Physics.IgnoreCollision(c, t, true); ignored.Add((c, t)); }
        return true;
    }
    public void MoveCarry(Vector3 chestPos, Quaternion chestRot) { if (carried && carryBody) { carryBody.MovePosition(chestPos); carryBody.MoveRotation(chestRot); } }
    public Vector3 ChestPos => bone[1].position;
    public Quaternion ChestRot => bone[1].rotation;

    /// <summary>Let go: thrown with `velocity`; the truck's parts he is clear of take him again at once, the rest as he
    /// comes clear of them.</summary>
    public void Release(Vector3 velocity, Vector3 spin = default)
    {
        if (!carried) return;
        carried = false; carryBody.isKinematic = false;
        foreach (var r in rb) r.linearVelocity = velocity + (r == carryBody ? Vector3.zero : r.linearVelocity * 0.3f);
        if (spin != default) { carryBody.angularVelocity = spin; rb[0].angularVelocity = spin * 0.8f; }      // he rolls over the rail, he doesn't drop on his feet
        onAt = Time.time; stillFor = 0; landed = false; props = 0;
    }

    /// <summary>Ignore the collisions between his body and these (the living carrying him).</summary>
    public void IgnoreWith(Collider c) { if (!c) return; Build(); foreach (var x in cols) Physics.IgnoreCollision(x, c, true); }

    Rigidbody Nearest(Vector3 p)
    {
        Rigidbody best = rb[1]; float bd = float.MaxValue;
        for (int i = 0; i < 11; i++) { float d = (rb[i].worldCenterOfMass - p).sqrMagnitude; if (d < bd) { bd = d; best = rb[i]; } }
        return best;
    }

    // a sixth body moving: the oldest still moving is laid still where it is
    static void MakeRoom()
    {
        live.RemoveAll(r => !r || r.frozen);
        while (live.Count >= MaxActive) { var o = live[0]; live.RemoveAt(0); o.Freeze(); }
    }

    void FixedUpdate()
    {
        if (!on || frozen) return;
        if (!carried) HardLimits();
        float top = 0, ang = 0;
        for (int i = 0; i < 11; i++) { top = Mathf.Max(top, rb[i].linearVelocity.magnitude); ang = Mathf.Max(ang, rb[i].angularVelocity.magnitude); }
        TopSpeed = Mathf.Max(TopSpeed, top); WorstSpeed = Mathf.Max(WorstSpeed, top);
        if (top > 25f) { Exploded++; foreach (var r in rb) { r.linearVelocity = Vector3.ClampMagnitude(r.linearVelocity, 8f); r.angularVelocity = Vector3.ClampMagnitude(r.angularVelocity, 8f); } }
        // the truck's parts he has come clear of take him again
        if (!carried && ignored.Count > 0)
            for (int k = ignored.Count - 1; k >= 0; k--)
            {
                var (a, b) = ignored[k];
                if (!a || !b) { ignored.RemoveAt(k); continue; }
                if (!Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out _, out _)
                    && !a.bounds.Intersects(b.bounds)) { Physics.IgnoreCollision(a, b, false); ignored.RemoveAt(k); }
            }
        if (carried) return;
        float since = Time.time - onAt;
        if (top < 0.15f && ang < 0.8f) stillFor += Time.fixedDeltaTime; else stillFor = 0;
        if ((since > 1.0f && stillFor > 0.5f) || since > FreezeAfter)
        {
            // Not frozen propped up. (Measured, -heaveprobe: 3 bodies of 30 heaved off a truck stopped balanced on the head
            // and the forearms, the hips 0.45-0.65 m over the road and the legs in the air - still for half a second, or
            // still tipping when the 3 s ran out - and were frozen so.) His hips that high over what is under them: pushed
            // over, twice at most, and given 1.5 s more to come down; after that he is frozen as he is.
            if (props < 2 && since < FreezeAfter + ProppedGrace && Propped())
            {
                props++; Toppled++; stillFor = 0;
                var away = bone[0].position - bone[1].position; away.y = 0;
                if (away.sqrMagnitude < 0.01f) away = transform.right; away.Normalize();
                for (int i = 0; i < 11; i++) if (rb[i] && !rb[i].isKinematic) rb[i].WakeUp();
                rb[0].AddForce(away * 1.7f + Vector3.down * 0.4f, ForceMode.VelocityChange);
                rb[1].AddForce(-away * 0.5f, ForceMode.VelocityChange);
            }
            else if (!(props > 0 && since < FreezeAfter + ProppedGrace && stillFor <= 0.5f)) Freeze();
        }
    }

    public const float ProppedGrace = 1.5f, ProppedOver = 0.36f; public static int Toppled; int props;
    static readonly RaycastHit[] under = new RaycastHit[12];
    /// <summary>His hips more than 0.36 m over whatever is under them (a body lying has them 0.05-0.2 m up).</summary>
    bool Propped()
    {
        var from = bone[0].position; int n = Physics.RaycastNonAlloc(from, Vector3.down, under, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        float d = 3f;
        for (int i = 0; i < n; i++)
        {
            var c = under[i].collider; bool mine = false; foreach (var x in cols) if (c == x) { mine = true; break; }
            if (!mine && under[i].distance < d) d = under[i].distance;
        }
        return d > ProppedOver && d < 2.9f;
    }

    // the first touch of the ground by the hips or the chest: the thud (and the cinematic's count)
    internal void Touched(Collision c, int part)
    {
        if (landed || carried || !on || part > 1) return;
        foreach (var x in cols) if (c.collider == x) return;
        if (c.contactCount == 0) return;
        var n = c.GetContact(0).normal; if (n.y < 0.5f) return;            // a wall, the truck's side: not the ground yet
        landed = true; onLand?.Invoke(this, c.GetContact(0).point, c.relativeVelocity.magnitude);
    }

    /// <summary>Still now: kinematic where he lies, no colliders (nothing left for the physics to do).</summary>
    public void Freeze()
    {
        if (!on || frozen) return;
        frozen = true; carried = false; Frozen++;
        foreach (var r in rb) { if (!r.isKinematic) { r.linearVelocity = Vector3.zero; r.angularVelocity = Vector3.zero; } r.isKinematic = true; r.detectCollisions = false; r.interpolation = RigidbodyInterpolation.None; }
        foreach (var c in cols) c.enabled = false;
        foreach (var r in loose) if (r) { if (!r.isKinematic) { r.linearVelocity = Vector3.zero; r.angularVelocity = Vector3.zero; } r.isKinematic = true; r.detectCollisions = false; }
        foreach (var (a, b) in ignored) if (a && b) Physics.IgnoreCollision(a, b, false);
        ignored.Clear();
        if (skin) skin.updateWhenOffscreen = false;
        live.Remove(this);
    }

    void OnDestroy() { live.Remove(this); }

    void Start()
    {
        // the touch relays on the hips and the chest
        if (bone[0]) bone[0].gameObject.AddComponent<RagdollTouch>().Set(this, 0);
        if (bone[1]) bone[1].gameObject.AddComponent<RagdollTouch>().Set(this, 1);
    }

    // ---------- for the probe ----------
    /// <summary>Each hinge joint's bend now (deg, + = the way it bends; knees and elbows must stay above about -5).</summary>
    /// <summary>The bend of an elbow or knee from his bind pose, degrees: positive the way it bends, negative the wrong way.</summary>
    public float Flexion(int part) => built ? Mathf.DeltaAngle(flex0[part], RawFlexion(part)) : 0;
    readonly float[] flex0 = new float[11]; readonly Vector3[] endLocal = new Vector3[11];
    public static int Corrected;
    // (tried after each physics step instead, Dec 2026: it fought the solver - 157 corrections, an elbow -148 - so before it)

    // the elbows' and knees' hard stop: the soft limit gave way under a hard landing (a blast threw him at 10 m/s and an
    // elbow bent 80 deg back). After each step, from the bodies themselves: past its limit by more than 8 deg, the
    // forearm or shin is turned back about the joint and given its parent's spin
    void HardLimits()
    {
        foreach (int h in Hinges)
        {
            var child = rb[h]; var parent = rb[(int)ParentOf[h]];
            var hingeW = parent.rotation * hingeLocal[h];
            var pdir = Vector3.ProjectOnPlane(child.position - parent.position, hingeW);
            var cdir = Vector3.ProjectOnPlane(child.rotation * endLocal[h], hingeW);
            if (pdir.sqrMagnitude < 1e-6f || cdir.sqrMagnitude < 1e-6f) continue;
            float f = Mathf.DeltaAngle(flex0[h], Vector3.SignedAngle(pdir, cdir, hingeW));
            float lo = -8f, hi = Limit[h].hi + 8f;
            float d = f < lo ? lo - f : f > hi ? hi - f : 0f;
            if (d == 0f) continue;
            var q = Quaternion.AngleAxis(d, hingeW);
            child.rotation = q * child.rotation; child.angularVelocity = parent.angularVelocity; Corrected++;
        }
    }
    float RawFlexion(int part)
    {
        if (part <= 0 || part > 10) return 0;
        var parent = rb[(int)ParentOf[part]].transform; var hinge = parent.TransformDirection(hingeLocal[part]);
        Vector3 pdir, cdir;
        if (part == 4 || part == 6 || part == 8 || part == 10) { pdir = bone[part].position - bone[part - 1].position; var c = part switch { 4 => anim.GetBoneTransform(HumanBodyBones.LeftHand), 6 => anim.GetBoneTransform(HumanBodyBones.RightHand), 8 => anim.GetBoneTransform(HumanBodyBones.LeftFoot), _ => anim.GetBoneTransform(HumanBodyBones.RightFoot) }; cdir = c.position - bone[part].position; }
        else return 0;
        pdir = Vector3.ProjectOnPlane(pdir, hinge); cdir = Vector3.ProjectOnPlane(cdir, hinge);
        return Vector3.SignedAngle(pdir, cdir, hinge);
    }
    public static readonly int[] Hinges = { 4, 6, 8, 10 };
    public static string PartName(int i) => ((P)i).ToString();
    public float NeckTurn()
    {
        if (!built) return 0;
        return Quaternion.Angle(bone[1].rotation, bone[2].rotation);
    }
}

/// <summary>Tells the ragdoll when its hips or chest touch something.</summary>
public class RagdollTouch : MonoBehaviour
{
    EnemyRagdoll owner; int part;
    public void Set(EnemyRagdoll o, int p) { owner = o; part = p; }
    void OnCollisionEnter(Collision c) { if (owner) owner.Touched(c, part); }
}
