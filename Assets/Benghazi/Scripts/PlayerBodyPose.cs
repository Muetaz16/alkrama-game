using System.Linq;
using System.Collections.Generic;
using UnityEngine;

// The soldier's own body (what you see in third person, and his shadow in first person), layered on top of
// the motion capture after the animator has run:
//   - the support hand is put on the rifle's handguard (the mocap was made with another rifle, so the left
//     hand hung in the air beside this one), released while he sprints and for the knife
//   - head and neck follow where he is looking instead of staring straight ahead
//   - standing still the torso turns with the eyes while the feet stay put (PlayerController.Twist)
//   - the body leans into a start, back into a stop and into a sidestep, and breathes when it stands
// Starts itself on the player; nothing in the scene refers to it.
[DefaultExecutionOrder(200)]            // after WeaponController has leaned the chest
public class PlayerBodyPose : MonoBehaviour
{
    PlayerController player; ThirdPersonCamera rig; Animator anim;
    public Animator BodyAnimator => anim;
    Transform armL, foreL, handL, neck, head, shoulderL, shoulderR;
    Transform[] spine; float twist, leanF, leanS, breathClock, exertion, clipChestSm = 16f, keepAim, keepAimU, clipChestRaw = 16f;
    public static TacticalBreath.Sample BreathSampleNow { get; private set; }
    public static float ExertionNow { get; private set; }
    Transform armR, foreR, legL, legR, shinL, shinR, hips; Vector3 modelPos; Quaternion modelRot; bool modelKept;
    Transform[] guns; Transform[] models;
    float ikW, lookPitch, blade, heavyT; WeaponController wcRef; bool holdSet; Vector3 holdPos; Quaternion holdRot;
    public static float LeanNow, HeavyNow, BladeNow, HeadDown, HeadRoll;
    /// <summary>The chest turned to the gun (owner, Dec 2026, the third-person brief: 6-10 deg, it was 22), and how far the head may
    /// come down onto the stock and over to it on the sights (6-10 and 2-4; it was 21 and 12 - the head lay on the stock).</summary>
    static readonly Vector3 MeshyEyeR = new Vector3(0.03804f, 1.71152f, 0.04880f), MeshyEyeL = new Vector3(-0.03720f, 1.71152f, 0.04874f);   // his iris centres, mesh space
    public static float ShoulderSwapTime = 0.3f, TransDrop = 0.05f, TransClear = 0.03f, TransitU, SwitchPhase, TransitClear, HandOverG, HandOverS; public static bool ShoulderChanging;
    float transK; Transform shGun; bool hoRec; int hoSide; Vector3 hoPL, hoPR, hoEL, hoER; Quaternion hoRL, hoRR; readonly Quaternion[] hoFL = new Quaternion[15], hoFR = new Quaternion[15];
    // Standing to shoot (owner, 16 Dec 2026, with the stance chart and two photographs of real hands on an AK): the butt in the
    // pocket of the shoulder and not up beside the neck, the head brought forward and down to the stock instead of the rifle
    // carried up to the head, the chest a little more bladed so the support hand reaches the wood of the handguard with its
    // elbow down and in, and both fists closed on the gun (GripFiring, Support). The probe sweeps these: -pose name=value,...
    public static float ClavUp = 18f, NeckFwd = 16f, NeckBack = 0.7f, LiftReady = 0.030f, LiftAds = 0.14f, BladeTps = 20f, SupReach = 0.92f, SupClav = 28f, FireAlign = 0.5f, SupCross = 0.62f, SupElbowIn = 0.35f, FireElbowOut = 0.45f, FireElbowBack = 0.15f, FistYaw = -4f, FistYawArm = 0.15f, FistUp = 0.050f, ThumbUp = 0.018f, FistFwd = 0.006f, FistTipMax = 30f, IndexLean = 24f, IndexLeanL = 12f, IndexLeanR = 12f;
    public static void PoseTune(string args)
    {
        foreach (var kv in args.Split(','))
        {
            var p = kv.Split('='); if (p.Length != 2 || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) continue;
            var fi = typeof(PlayerBodyPose).GetField(p[0]); if (fi != null && fi.IsStatic && fi.FieldType == typeof(float)) fi.SetValue(null, v);
        }
    }
    public static float NeckOver, CantNow, CantWas, CheekCantMin = 12f, CheekCantMax = 18f;
    public static float BladeDeg = 8f, HeadDownMax = 9f, HeadRollMax = 3f, CheekDownDeg = 9f, CheekRollDeg = 3f, RifleLeanTps = 13f;
    float walkUp; public static float WalkUpNow => inst ? inst.walkUp : 0f; static PlayerBodyPose inst;          // for HeroProbe: the stance's lean forward (deg) and how much of it is the machine gun's

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        var p = FindFirstObjectByType<PlayerController>();
        if (p && !p.GetComponent<PlayerBodyPose>()) p.gameObject.AddComponent<PlayerBodyPose>();
        if (p && !p.GetComponent<HandAnatomyLate>()) p.gameObject.AddComponent<HandAnatomyLate>();      // (his hands held to a hand's range after everything has posed them)
    }

    void Start()
    {
        player = GetComponent<PlayerController>(); rig = FindFirstObjectByType<ThirdPersonCamera>(); inst = this;
        anim = GetComponentInChildren<Animator>();
        if (!anim) { enabled = false; return; }
        SoldierUniform.Dress(anim.gameObject, SoldierUniform.PlayerKind, SoldierUniform.PlayerRolled);     // his own: three-colour desert, coyote kit (the squad: olive)
        CharacterHeads.Wear(anim.gameObject, CharacterRoster.Current.head);      // (his head from the first frame, not only once a mission starts from the menu - the old face showed until then)
        Stature();
        armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); foreL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        neck = anim.GetBoneTransform(HumanBodyBones.Neck); head = anim.GetBoneTransform(HumanBodyBones.Head);
        shoulderL = anim.GetBoneTransform(HumanBodyBones.LeftShoulder); shoulderR = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
        armR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); foreR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        legL = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg); legR = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        shinL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); shinR = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        modelPos = anim.transform.localPosition; modelRot = anim.transform.localRotation; modelKept = true;
        var list = new System.Collections.Generic.List<Transform>();
        foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest }) { var t = anim.GetBoneTransform(b); if (t) list.Add(t); }
        spine = list.ToArray();
        if (!GetComponent<HeroLight>()) gameObject.AddComponent<HeroLight>();     // his portrait fill and rim (third person only)
    }

    // His height (owner, Dec 2026): 1.84 m, where the soldier's model was made 1.80 m (SoldierSetup). The model is
    // scaled up 2.2 % in one piece - every bone, so the clips, the IK and the hand grips work as before; then whatever
    // is attached to a bone and is not part of the skeleton (the guns in his hands, the RPG pack, the vest kit: made
    // by WeaponController.Start, which ran before this) is scaled back down, so the guns keep their real size; and the
    // camera's eye goes up with him. The capsule stays 1.80 m: doorways, stair headroom and hatches were measured for it.
    public const float Height = 1.84f, ModelHeight = 1.80f;
    public static float StatureScale { get; private set; } = 1f;
    void Stature()
    {
        float k = Height / ModelHeight;
        var bones = new System.Collections.Generic.HashSet<Transform>();
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true)) foreach (var b in r.bones) if (b) bones.Add(b);
        var attached = new System.Collections.Generic.List<Transform>();
        foreach (var b in bones) foreach (Transform c in b) if (!bones.Contains(c)) attached.Add(c);
        anim.transform.localScale *= k;
        foreach (var c in attached) c.localScale /= k;
        if (rig) { rig.eyeHeight *= k; rig.crouchEye *= k; }
        StatureScale = k;
    }

    // the gun objects are made by WeaponController.Start: look for them once they exist
    bool FindGuns()
    {
        // (a loadout change mid-mission builds the rifle anew: the one found before is gone, and he never shouldered a gun again)
        if (guns != null && System.Array.TrueForAll(guns, g => g && g.childCount > 0) && System.Array.TrueForAll(models, m => m)) return guns.Length > 0;
        guns = null; poseGun = null;
        Transform rifle = null;
        foreach (var t in anim.GetComponentsInChildren<Transform>(true)) if (t.name == "Rifle") { rifle = t; break; }
        if (!rifle || rifle.childCount == 0) return false;
        var list = new System.Collections.Generic.List<Transform>(); var ms = new System.Collections.Generic.List<Transform>();
        foreach (Transform s in rifle.parent)
            if ((s.name == "Rifle" || s.name == "Sniper" || s.name == "PKM") && s.childCount > 0) { list.Add(s); ms.Add(s.GetChild(0)); }
        guns = list.ToArray(); models = ms.ToArray();
        return guns.Length > 0;
    }

    // Scripted hands (the opening scene: the diver takes off his mask and his rebreather): while ScriptW > 0 both
    // hands are taken to ScriptL / ScriptR on top of whatever pose he is in, palms facing each other.
    public static float ScriptW; public static Vector3 ScriptL, ScriptR;
    public Transform Bone(HumanBodyBones b) => anim ? anim.GetBoneTransform(b) : null;

    // Urban prone (PlayerController.UrbanT, owner's V2 brief M5): the lying pose the clips and everything above made is
    // rolled, whole, 78 deg on to the side of the shoulder the rifle is in (Q: the left, E: the right - WeaponController puts
    // the rifle in that shoulder), about his own middle line through the hips and parallel to the bore - the same turn as one
    // about the bore, so the rifle stays laid on what he aims at and only turns about itself; only where it lies is different.
    // (Rolled about the bore line itself, the hips and the legs swung a third of a metre into the ground and the body had to be
    // lifted until the bore was 69 cm up.) Then both arms are laid again: the hands stay on the rifle where they were, and
    // the elbows - one of them now pointing into the ground - come up and back off it. Last, the body is let down until the
    // bore is at the eye's height (26 cm), but no lower than lets the hips and chest clear the ground by 13 cm, the head 10,
    // the limbs 5-9 (the bones are the middle of each part: that is the flesh round them).
    public static float UrbanBoreH = -1f, UrbanHeadH = -1f, UrbanRollDeg, UrbanLowest = -1f;
    static readonly HumanBodyBones[] lieBones = { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
    static readonly float[] lieClear = { 0.13f, 0.13f, 0.13f, 0.13f, 0.10f, 0.10f, 0.06f, 0.06f, 0.05f, 0.05f, 0.09f, 0.09f, 0.06f, 0.06f, 0.05f, 0.05f };
    public static string UrbanLowBone = ""; public static float UrbanAimErr;
    void UrbanRoll()
    {
        float k = player ? Mathf.SmoothStep(0, 1, player.UrbanT) : 0f;
        if (k <= 0f || !anim || !hips) { UrbanBoreH = UrbanHeadH = UrbanLowest = -1f; UrbanRollDeg = 0f; return; }
        if (!wcRef) wcRef = GetComponent<WeaponController>();
        if (!handR) handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var g = wcRef ? wcRef.HandGunNow : null; var mz = g ? GunFactory.Find(g, "Muzzle") : null;
        Vector3 ax = g ? g.forward : transform.forward;
        float ang = -player.UrbanSide * PlayerController.UrbanBodyRoll * k;
        // the legs laid out first: the lying clip has them spread wide and one knee drawn up to the side (the feet half a metre
        // off his middle line) - rolled on his side that knee stood up in the air and the lower foot went into the ground, and
        // the body had to be lifted 50-90 cm. On his side the legs lie straight back along his body, one on the other, the
        // knees a little bent, the feet a hand's breadth apart.
        var nk0 = anim.GetBoneTransform(HumanBodyBones.Neck);
        var back = -Vector3.ProjectOnPlane((nk0 ? nk0.position : hips.position + transform.forward) - hips.position, Vector3.up).normalized;
        if (back.sqrMagnitude < 0.5f) back = -Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        var rt = Vector3.Cross(Vector3.up, back).normalized;
        foreach (var (up, kn, ft, s) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 1f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -1f) })
        {
            var u = anim.GetBoneTransform(up); var kb = anim.GetBoneTransform(kn); var f = anim.GetBoneTransform(ft); if (!u || !kb || !f) continue;
            float len = Vector3.Distance(u.position, kb.position) + Vector3.Distance(kb.position, f.position);
            var hipSide = Vector3.Dot(u.position - hips.position, rt);
            var want = hips.position + rt * (hipSide * 0.5f) + back * (len * 0.94f) + Vector3.down * 0.04f;
            var fr = f.rotation;
            TwoBone(u, kb, f, Vector3.Lerp(f.position, want, k), Vector3.Lerp(kb.position - u.position, Vector3.down - back * 0.2f, k));
            f.rotation = Quaternion.Slerp(fr, Quaternion.FromToRotation(fr * Vector3.forward, back) * fr, k * 0.5f);
        }
        // the hips and legs roll about his own long line (lying, he is at an angle to the rifle - rolled about the bore line the
        // feet swung a third of a metre into the ground); the back then turns at the waist by the difference, so the chest, the
        // arms and the rifle have rolled about the bore after all and the aim is where it was
        var nk = anim.GetBoneTransform(HumanBodyBones.Neck); var sp = anim.GetBoneTransform(HumanBodyBones.Spine);
        var bodyAx = Vector3.ProjectOnPlane((nk ? nk.position : hips.position + transform.forward) - hips.position, Vector3.up);
        bodyAx = bodyAx.sqrMagnitude > 1e-4f ? bodyAx.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        hips.RotateAround(hips.position, bodyAx, ang);
        if (sp) { (Quaternion.AngleAxis(ang, ax) * Quaternion.Inverse(Quaternion.AngleAxis(ang, bodyAx))).ToAngleAxis(out float da, out Vector3 dax); if (da > 0.01f && dax.sqrMagnitude > 0.5f) sp.RotateAround(sp.position, dax, da); }
        // the elbows laid again, up and back off the ground; the hands stay where the roll put them on the rifle
        var pole = (Vector3.up - ax * 0.35f).normalized;
        if (armL && foreL && handL) { var t = handL.position; var r = handL.rotation; var cur = (foreL.position - armL.position).normalized; TwoBone(armL, foreL, handL, t, Vector3.Slerp(cur, pole, k)); handL.rotation = r; }
        if (armR && foreR && handR) { var t = handR.position; var r = handR.rotation; var cur = (foreR.position - armR.position).normalized; TwoBone(armR, foreR, handR, t, Vector3.Slerp(cur, pole, k)); handR.rotation = r; }
        float gy = player.transform.position.y;
        foreach (var gh in Physics.RaycastAll(player.transform.position + Vector3.up * 0.3f, Vector3.down, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!gh.collider.transform.IsChildOf(transform) && gh.point.y < player.transform.position.y + 0.3f) { gy = gh.point.y; break; }
        float need = -1f; UrbanLowBone = "";
        for (int i = 0; i < lieBones.Length; i++) { var b = anim.GetBoneTransform(lieBones[i]); if (!b) continue; float n = lieClear[i] * StatureScale - (b.position.y - gy); if (n > need) { need = n; UrbanLowBone = lieBones[i].ToString(); } }
        float boreNow = (mz ? mz.position.y : g ? g.position.y : hips.position.y) - gy;
        float lift = Mathf.Max(PlayerController.UrbanEye - boreNow, need) * k;
        hips.position += Vector3.up * lift;
        UrbanRollDeg = ang; UrbanBoreH = boreNow + lift; UrbanAimErr = g ? Vector3.Angle(ax, g.forward) : -1f;
        var head = anim.GetBoneTransform(HumanBodyBones.Head); UrbanHeadH = head ? head.position.y - gy : -1f;
        UrbanLowest = 9f; for (int i = 0; i < lieBones.Length; i++) { var b = anim.GetBoneTransform(lieBones[i]); if (b) UrbanLowest = Mathf.Min(UrbanLowest, b.position.y - gy - lieClear[i] * StatureScale); }
    }

    // (the body pose's own time a frame, for the test's median, as the arms-and-gun's)
    public static bool CostCount; public static readonly float[] CostSamples = new float[512]; public static int CostN;
    static readonly System.Diagnostics.Stopwatch poseWatch = new System.Diagnostics.Stopwatch();
    void LateUpdate()
    {
        if (CostCount) poseWatch.Restart();
        try { LateUpdatePose(); } finally { if (CostCount) { poseWatch.Stop(); if (CostN < CostSamples.Length) CostSamples[CostN++] = (float)poseWatch.Elapsed.TotalMilliseconds; } }
    }
    void LateUpdatePose()
    {
        Pose();
        if (armL && armR) ChestYaw = LineYaw(armL, armR);
        UrbanRoll();
        if (ScriptW > 0.001f && armL && foreL && handL && armR && foreR)
        {
            if (!handR) handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
            if (!handR) return;
            Vector3 right = transform.right, up = Vector3.up, fwd = transform.forward;
            float w = Mathf.SmoothStep(0, 1, Mathf.Clamp01(ScriptW));
            TwoBone(armL, foreL, handL, Vector3.Lerp(handL.position, ScriptL, w), -right * 0.8f - up * 0.7f - fwd * 0.1f);
            TwoBone(armR, foreR, handR, Vector3.Lerp(handR.position, ScriptR, w), right * 0.8f - up * 0.7f - fwd * 0.1f);
        }
    }

    // How the motion capture itself turns him (deg about the vertical, + to his right, against the way his feet
    // face): the line of the shoulders and of the hips, as the clip left them, before anything here touches them.
    // And the shoulders once everything here has run. (owner, Dec 2026: "moving sideways and back does not feel good")
    public static float ClipChestYaw, ClipHipYaw, ChestYaw;
    float LineYaw(Transform l, Transform r) { var d = Vector3.ProjectOnPlane(r.position - l.position, Vector3.up); return d.sqrMagnitude < 1e-6f ? 0 : Vector3.SignedAngle(transform.right, d, Vector3.up); }

    void Pose()
    {
        if (!anim || !player) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        // From the left shoulder in third person (X, or leaning out left) he is a left-handed shooter: the clip's whole pose -
        // legs, hips, back, head - is first seen in the mirror (owner, Dec 2026: kneeling, the clip's right-shoulder kneel
        // kept the left knee up and the chest turned right, the right hand fell 4 cm short of the handguard and his back hid
        // the gun), then the shouldering below is run with the sides swapped.
        // The change of shoulder (owner, Dec 2026: "smooth, with a tactical beauty, as special forces are taught"): it took
        // 0.52 s and let go of the gun half way - the rifle fell to the clip's hold and came back up on the other side. Now
        // it is the drill: the muzzle stays on the threat, the butt comes off the shoulder and across in front of the chest,
        // clear of it, the head comes up off the one cheek; on the far shoulder the hands change over on the gun - the old
        // firing hand forward under the handguard, then the old support hand back to the grip - and the head goes down onto
        // the other cheek. No shot leaves the gun until it is in the shoulder again. 0.3 s (owner, Dec 2026: at 0.6 s "smooth,
        // but that slowness means being hit or killed in a room entry" - a trained man changes shoulders in a quarter to a
        // third of a second).
        if (!wcRef) wcRef = GetComponent<WeaponController>();
        sideT = Mathf.MoveTowards(sideT, rig && !rig.firstPerson && wcRef && wcRef.LeftShoulderNow && wcRef.current != 4 && !player.Swimming && !player.frozen ? -1f : 1f, dt * 2f / ShoulderSwapTime);
        SideFade = 1f;
        TransitU = 0.5f * (1f - Mathf.Abs(sideT)); SwitchPhase = 0.5f * (1f - sideT);
        ShoulderChanging = TransitU > 0.0005f;
        mirW = Mathf.SmoothStep(0, 1, (1f - sideT) * 0.5f);
        PoseMirrored = mirW > 0.001f && BuildMirror() && BuildPoseMirror();
        if (armL && armR) clipChestRaw = LineYaw(armL, armR);         // (the clip's own turn, before the mirror: see keepAim)
        if (PoseMirrored) MirrorPose(mirW);
        if (armL && armR) ClipChestYaw = LineYaw(armL, armR);
        if (legL && legR) ClipHipYaw = LineYaw(legL, legR);
        if (Swim(dt)) return;
        CombatStanceLegs(dt);
        KneelLift(dt);
        if (spine != null && spine.Length > 0)
        {
            float still = 1 - Mathf.Clamp01(player.Speed / 1.5f);
            // lying down the chest is on the ground: only a little of the turn is taken in the back, and no lean
            float upright = player.prone ? 0f : 1f;
            twist = Mathf.Lerp(twist, player.Twist * (player.prone ? 0.4f : 1f), 1 - Mathf.Exp(-14 * dt));
            leanF = Mathf.Lerp(leanF, Mathf.Clamp(player.AccelForward * 0.45f, rig && !rig.firstPerson && shoulderW > 0.5f ? -1.5f : -5f, 6f) * upright, 1 - Mathf.Exp(-6 * dt));      // (the rifle up, he does not sit back as he steps back)
            leanS = Mathf.Lerp(leanS, Mathf.Clamp(player.Strafe * 9f, -5f, 5f) * upright, 1 - Mathf.Exp(-6 * dt));
            // Physiological exertion & respiratory cycle: sprints build breathing demand that decays naturally over ~5 s
            float exTarget = Mathf.Clamp01(Mathf.Max(player.Sprinting ? 1f : player.Speed / PlayerController.SprintMove * 0.65f, 1f - player.Stamina));
            exertion = Mathf.MoveTowards(exertion, exTarget, dt * (exTarget > exertion ? 0.55f : 0.16f));
            ExertionNow = exertion;
            breathClock += dt;
            bool aimingNow = player.aiming || (wcRef && wcRef.aimHeld);
            float gazeScale = (!aimingNow && !ShoulderChanging && upright > 0.5f) ? still : 0f;
            var bSample = TacticalBreath.Evaluate(breathClock, 0f, exertion, gazeScale);
            BreathSampleNow = bSample;
            float breathScale = still * (aimingNow ? 0.35f : 1f) * upright;
            float chestUp = (-bSample.chest * 1.95f + bSample.weightZ * 0.42f) * breathScale;
            float breathRoll = (-bSample.weightX * 0.72f) * still * (aimingNow ? 0.25f : 1f) * upright;
            float breathYaw  = (bSample.weightX * 0.85f) * still * (aimingNow ? 0.20f : 1f) * upright;
            float n = spine.Length;
            // On the aim while he moves (owner, Dec 2026: "sideways and back feel wrong - only forward is good, make it feel
            // like real war"). Running forward the clip turns his shoulders 16 deg off his feet - his rifle stance; running
            // sideways or back it turns them 42-53 deg, hips and all, and the rifle swung 40 deg off where he looks. A
            // soldier moving off his line keeps the chest and the muzzle on the threat and lets the hips and legs go
            // where they are going: so the hips stay as the clip has them and the back turns the shoulders back to the
            // forward stance. Only the clip's steady turn is taken out (low-passed); the swing of each stride stays.
            // (the clip's own turn is what is low-passed, and the mirror is put on after: low-passed after the mirror, the turn
            // flipped sign in the 0.3 s of a change of shoulder and the filter took a fifth of a second to follow - walking
            // back his chest swung off the target and the eye was 5-6 cm off the sights 0.1 s after the change)
            clipChestSm = Mathf.Lerp(clipChestSm, clipChestRaw, 1 - Mathf.Exp(-5f * dt));
            bool onFeet = !player.prone && !player.Swimming && !player.Sprinting;
            float keepWant = onFeet ? -(clipChestSm - 16f) * Mathf.Clamp01((player.Speed - 0.3f) / 1.2f) : 0f;
            keepAimU = Mathf.Lerp(keepAimU, Mathf.Clamp(keepWant, -60f, 60f), 1 - Mathf.Exp(-8f * dt));
            keepAim = keepAimU * (1f - 2f * mirW);
            // the fighting stance with the rifle up: the weight forward, nose over the toes, 7 deg (it takes the recoil,
            // and brings the support shoulder towards the handguard)
            // owner, Dec 2026: how far by the gun - a rifle 6 deg (balance, and the recoil of a 7.62x39 taken without a
            // show of it); the belt-fed machine gun 11 (its push is longer and it weighs 8-10 kg out in front of him).
            // And it is a hinge at the hips with the back held straight: 70 % of it turns the whole trunk at the lowest
            // joint of the spine, only 30 % is shared up the back (all of it shared, 7 deg read as a rounded back)
            if (!wcRef) wcRef = GetComponent<WeaponController>(); bool heavy = wcRef && wcRef.current == 3;        // (weapon 3 is the machine gun)
            heavyT = Mathf.MoveTowards(heavyT, heavy ? 1 : 0, dt * 3f);
            float stanceLean = Mathf.Lerp((rig && !rig.firstPerson ? RifleLeanTps : 6f) * LeanTune, 11f, Mathf.SmoothStep(0, 1, heavyT)) * Mathf.Max(Mathf.SmoothStep(0, 1, shoulderW), Mathf.SmoothStep(0, 1, heavyT) * (player.Sprinting || player.ArmsBusy ? 0f : 1f)) * (1 - Mathf.SmoothStep(0, 1, carryT)) * upright;
            float hinge = stanceLean * 0.7f; stanceLean -= hinge; LeanNow = hinge + stanceLean; HeavyNow = heavyT;
            spine[0].rotation = Quaternion.AngleAxis(hinge, transform.right) * spine[0].rotation;
            for (int si = 0; si < spine.Length; si++)
            {
                var b = spine[si];
                // Weight ribcage breath expansion more heavily on chest/upper-chest than lower lumbar spine
                float ribW = spine.Length == 3 ? (si == 0 ? 0.22f : si == 1 ? 0.36f : 0.42f) : (1f / n);
                b.rotation = Quaternion.AngleAxis((twist + blade + keepAim) / n + breathYaw * ribW, Vector3.up) * b.rotation;
                b.rotation = Quaternion.AngleAxis((leanF + stanceLean) / n + chestUp * ribW, transform.right) * b.rotation;
                b.rotation = Quaternion.AngleAxis((-leanS) / n + breathRoll * ribW, transform.forward) * b.rotation;
            }
            // Subtle clavicle inhalation lift when standing upright (softened during ADS so sights stay locked steady)
            float shW = still * upright * (aimingNow ? 0.25f : 0.75f) * (1f - TransitU * 2f);
            if (shW > 0.01f)
            {
                if (shoulderL) shoulderL.rotation = Quaternion.AngleAxis(-bSample.shoulderL * shW, transform.forward) * shoulderL.rotation;
                if (shoulderR) shoulderR.rotation = Quaternion.AngleAxis(bSample.shoulderR * shW, transform.forward) * shoulderR.rotation;
            }
        }
        // bladed to the gun: with the rifle shouldered and the support hand on it, the chest turns ~22 deg to the
        // right, the support shoulder forward, the firing shoulder back (Dec 2026: square to the target, the left
        // hand could not reach the handguard - 0.64 m from the shoulder for an arm of 0.48 - and the arm locked
        // straight with the hand open in the air). The head stays on the target.
        float bladeWant = ((rig && !rig.firstPerson && wcRef && wcRef.current != 1 && wcRef.current != 4 ? BladeTps : BladeDeg) + (vfg && GunFactory.G36 && wcRef && wcRef.current == 0 ? VfgBladeAdd : 0f)) * shoulderW * (1 - Mathf.SmoothStep(0, 1, carryT)) * (player.Sprinting ? 0 : 1) * (player.prone ? 0.4f : 1f) * (1f - 2f * mirW);       // (to the left from the left shoulder)
        blade = Mathf.Lerp(blade, bladeWant, 1 - Mathf.Exp(-10 * dt)); BladeNow = blade;
        if (head && Mathf.Abs(blade) > 0.01f) { if (neck) neck.rotation = Quaternion.AngleAxis(-blade * 0.4f, Vector3.up) * neck.rotation; head.rotation = Quaternion.AngleAxis(-blade * 0.6f, Vector3.up) * head.rotation; }
        // head follows the eyes: the chest already takes about half of the pitch, the neck and head the rest
        // Also gently counter-correct any residual forward turtle-neck/hunch from the locomotion idle clip when standing upright at ease!
        if (rig && head)
        {
            lookPitch = Mathf.Lerp(lookPitch, rig.pitch * 0.4f, 1 - Mathf.Exp(-10 * dt));
            float uprightStill = (!player.prone && !player.crouch && !player.Sprinting && !player.Swimming && !player.aiming && !(wcRef && wcRef.aimHeld))
                ? (1f - Mathf.Clamp01(player.Speed / 1.2f)) * (1f - Mathf.SmoothStep(0f, 1f, shoulderW * 0.6f)) : 0f;
            float erectFix = -4.5f * uprightStill;
            var bsHead = BreathSampleNow;
            float idleLife = (!player.prone && !player.Sprinting && !player.Swimming && !player.aiming && !(wcRef && wcRef.aimHeld) && !ShoulderChanging && rig && !rig.firstPerson)
                ? (1f - Mathf.Clamp01(player.Speed / 1.0f)) : 0f;
            float lifePitch = bsHead.headPitch * 0.75f * idleLife;
            float lifeYaw   = bsHead.headYaw * 0.55f * idleLife;
            float lifeRoll  = bsHead.headRoll * 0.60f * idleLife;
            var qNeck = Quaternion.AngleAxis(lifeYaw * 0.42f, Vector3.up)
                      * Quaternion.AngleAxis(lookPitch * 0.5f + erectFix * 0.65f + lifePitch * 0.45f, transform.right)
                      * Quaternion.AngleAxis(lifeRoll * 0.40f, transform.forward);
            var qHead = Quaternion.AngleAxis(lifeYaw * 0.58f, Vector3.up)
                      * Quaternion.AngleAxis(lookPitch * 0.5f + erectFix * 0.35f + lifePitch * 0.55f, transform.right)
                      * Quaternion.AngleAxis(lifeRoll * 0.60f, transform.forward);
            if (neck) neck.rotation = qNeck * neck.rotation;
            head.rotation = qHead * head.rotation;
        }
        if (!armL || !foreL || !handL || !armR || !foreR || !FindGuns()) return;
        // From the left shoulder in third person (X, or leaning out left): the same shouldering mirrored - the gun on his
        // left shoulder, the left hand on the grip, the right under the handguard (owner, Dec 2026, the third-person brief:
        // the camera went over to the left and showed his back, the gun still on the right). The same code runs with the
        // sides swapped; the gun, still the right hand's child, is set where the mirrored hands hold it. The change of
        // shoulder takes 0.26 s: the pose eases off the one shoulder and onto the other.
        if (!wcRef) wcRef = GetComponent<WeaponController>();
        bool mir = sideT < 0f && BuildMirror();
        if (mir) SwapSides();
        try { Shoulder(dt); } finally { if (mir) SwapSides(); }
        MirroredNow = mir;
        HandOver(mir);
        RpgHold(dt);
        wcRef.PackHang();
    }

    // The RPG-7 in his hands over the shoulder (owner, Dec 2026, the TPS-aim brief: the tube's own line on the crosshair, the
    // hands on it). WeaponController lays the tube on his right shoulder on the aim point; it is laid again here, after the
    // back has taken its share of the pitch (the tube is the right hand's child), and the hands go to its two grips - the
    // firing hand on the trigger grip, the other on the grip behind it - the tube put back where it was laid after each arm
    // moves under it. The launcher is fired from the right shoulder only (the backblast and the sight are on that side):
    // from the left shoulder the change of shoulder is not made with it.
    float rpgW; public static float RpgGapL = -1, RpgGapR = -1; public static string RpgWhy = "";
    void RpgHold(float dt)
    {
        RpgGapL = RpgGapR = -1; RpgReloadOn = false;
        if (!wcRef) { RocketProp(false); return; }
        wcRef.PoseLauncher();
        bool reloadOwn = wcRef.LauncherReloading && !(rig && rig.firstPerson);          // (first person: the view model loads it)
        bool want = wcRef.LauncherPosed && (!wcRef.Reloading || reloadOwn) && !player.ArmsBusy && !player.frozen && !player.Swimming && !player.Vaulting && player.StanceBusy <= 0 && !player.Sprinting && sideT > 0.99f;
        rpgW = Mathf.MoveTowards(rpgW, want ? 1f : 0f, dt * 5f);
        if (!want && InfoWanted) RpgWhy = $"posed {wcRef.LauncherPosed}, reloading {wcRef.Reloading}, arms busy {player.ArmsBusy}, frozen {player.frozen}, vaulting {player.Vaulting}, stance {player.StanceBusy:F2}, sprinting {player.Sprinting}, side {sideT:F2}";
        if (!want || !reloadOwn || rig && rig.firstPerson) RocketProp(false);          // (first person: the view model carries its own round; the body's floated in front of the camera)
        if (rpgW < 0.01f || !armL || !foreL || !handL || !armR || !foreR || !handR) return;
        var L = wcRef.GunFor(3); if (!L) return;
        var gr = GunFactory.Find(L, "GripR"); var gl = GunFactory.Find(L, "GripL"); if (!gr || !gl) return;
        Vector3 lp = L.position; Quaternion lr = L.rotation; float k = Mathf.SmoothStep(0, 1, rpgW);
        Vector3 up = Vector3.up, right = transform.right;
        if (!midR) midR = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        if (!midL) midL = anim.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        void Hand(Transform arm, Transform fore, Transform hand, Transform mid, Vector3 grip, Vector3 pole, Vector3 across)
        {
            // the fist round the grip: the fingers across it, the palm on its back; then the wrist moved so the palm is on it
            var fingers = Vector3.ProjectOnPlane(across, L.up).normalized; var back = -L.forward;
            if (mid)
            {
                var curF = (mid.position - hand.position).normalized;
                hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(curF, (fingers * 0.6f - L.up * 0.8f).normalized), k) * hand.rotation;
            }
            for (int it = 0; it < 2; it++)
            {
                var palm = mid ? Vector3.Lerp(hand.position, mid.position, 0.55f) + back * 0.012f : hand.position;
                var rot = hand.rotation;
                TwoBone(arm, fore, hand, Vector3.Lerp(hand.position, hand.position + (grip - palm), k), pole);
                hand.rotation = rot;
                L.SetPositionAndRotation(lp, lr);
            }
        }
        if (reloadOwn && want) { RpgReload(L, gr, gl, k, (a, f, h, m, g, p2, c) => { lp = L.position; lr = L.rotation; Hand(a, f, h, m, g, p2, c); }); return; }
        // (from the left shoulder - owner, 11 Dec 2026, "the hands change grips 100%": the left hand on the trigger grip, the
        //  right on the one behind it, each elbow down and in under the tube on its own side)
        // THE CHEEK ON THE TUBE (owner, 11 Dec 2026, two pictures: aiming, his head stood straight up beside it): on the sights
        // or firing in third person the head leans to the tube - 40 % at the neck, 60 % at the head, a little down - until
        // its nearest point is RpgCheekGap from it (RpgHeadClear finds the angle from his own skinned head, each frame);
        // the tube is not pushed out meanwhile. At rest the head stands clear of it as before.
        bool cheekWant = rig && !rig.firstPerson && (player.aiming || wcRef.aimHeld || wcRef.fireHeld) && !(wcRef.Reloading && wcRef.ReloadU > 0.02f);
        cheekK = Mathf.MoveTowards(cheekK, cheekWant ? 1f : 0f, dt * 6f);
        if (!cheekWant && cheekK <= 0f) cheekTilt = Mathf.MoveTowards(cheekTilt, 0f, dt * 40f);
        if (!cheekWant) wcRef.cheekIn = Mathf.MoveTowards(wcRef.cheekIn, 0f, dt * 0.2f);          // (the tube back out to its place by his ear)
        if (head && cheekK * cheekTilt > 0.01f)
        {
            var hp0 = head.position;
            float side = wcRef.LauncherLeft ? -1f : 1f, a = cheekTilt * cheekK; var Fh = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            // (the head's share of the look up or down given back: on the sights his cheek stays down on the tube, which is
            //  pitched itself - at +30 the look lifted his face 2.4 cm off it)
            var unLook = Quaternion.AngleAxis(-lookPitch * 0.5f * cheekK, transform.right);
            if (neck) neck.rotation = unLook * neck.rotation; head.rotation = unLook * head.rotation;
            if (neck) neck.rotation = Quaternion.AngleAxis(-a * 0.4f * side, Fh) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(-a * 0.6f * side, Fh) * Quaternion.AngleAxis((4f + 0.35f * a) * cheekK, transform.right) * head.rotation;          // (and down onto it: the cheekbone to the bore's height)
            wcRef.cheekShift = head.position - hp0; wcRef.cheekFrame = Time.frameCount;          // (the tube, laid again after this, keeps its place by the head as it stood)
        }
        CheekNow = cheekTilt * cheekK;
        // (twice when the shelf had to lift it: on the shot the recoil pitches the tube about the point over his shoulder and
        //  its back end dipped 3.8 cm into him for the one frame before the shelf caught up - now it is laid again on the
        //  same frame and the hands follow it)
        float Gap(Transform hand, Transform mid, Vector3 grip) => Vector3.Distance(mid ? Vector3.Lerp(hand.position, mid.position, 0.55f) - L.forward * 0.012f : hand.position, grip);
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1) { wcRef.PoseLauncher(); lp = L.position; lr = L.rotation; }
            if (!wcRef.LauncherLeft)
            {
                Hand(armR, foreR, handR, midR, gr.position, right * 0.4f - up * 1.0f, -right);
                Hand(armL, foreL, handL, midL, gl.position, -right * 0.5f - up * 1.0f, right);
            }
            else
            {
                Hand(armL, foreL, handL, midL, gr.position, -right * 0.4f - up * 1.0f, right);
                Hand(armR, foreR, handR, midR, gl.position, right * 0.5f - up * 1.0f, -right);
            }
            L.SetPositionAndRotation(lp, lr);
            if (!wcRef.LauncherLeft) { RpgGapR = Gap(handR, midR, gr.position); RpgGapL = Gap(handL, midL, gl.position); }
            else { RpgGapR = Gap(handL, midL, gr.position); RpgGapL = Gap(handR, midR, gl.position); }          // (R: the firing hand on its grip, L: the other)
            ShelfWhy = $"k {k:F2}, first person {(rig ? rig.firstPerson : false)}, left {wcRef.LauncherLeft}";
            if (!(k > 0.99f && rig && !rig.firstPerson)) break;
            float was = wcRef.rpgLiftNow; RpgShelf(L); RpgHeadClear(L); ShelfFrame = Time.frameCount; ShelfPasses = pass + 1;
            if (wcRef.rpgLiftNow - was < 0.004f) break;
        }
    }
    public static int ShelfPasses; public static float RpgCheekGap = 0.004f, CheekNow, CheekAbove, RpgCheekMax = 18f; float cheekK, cheekTilt;

    // ---- THE TUBE ON HIS SHOULDER, NOT IN IT (owner, 11 Dec 2026, his picture: the heat guard 2-3 cm into the top of the
    // shoulder and the strap of the carrier). Measured, not guessed: with the arm up on the grip his shoulder stands 21-23 cm
    // over the upper arm's joint (TpsAimProbe), and how high depends on the pitch and on how high the grips are. So each
    // frame the points of his own skin that can come under the tube - the collarbone's, the upper arm's, the neck's and the
    // upper chest's, high on him at rest - are skinned here as the renderer skins them (the bones and their weights: a few
    // thousand points, the launcher's side only, only while it is on his shoulder in third person) and the bore is raised or
    // lowered until the underside of the tube - the heat guard's 3.95 cm, the tube's 3.1, the venturi's cone - lies
    // WeaponController.RpgGap (4 mm) over the highest of them along its whole length behind the grips: on it, not in it, not
    // over it. The arms follow the grips, the grips the tube: the shoulder rises a quarter of what the tube does, so it settles
    // in a few frames. The probe checks it on the whole baked body.
    SkinnedMeshRenderer shelfR; Transform[] shelfBones; Matrix4x4[] shelfBind, shelfM; Vector3[][] shelfP = new Vector3[2][]; BoneWeight[][] shelfW = new BoneWeight[2][]; int[][] shelfI = new int[2][];
    // every weight of each point, not Mesh.boneWeights' four: this quality skins with all of them (skinWeights Unlimited) and
    // the shoulder's points have five and six - with four the shelf put them 6.8 cm under where they are drawn
    int[][] shelfWo = new int[2][]; int[][] shelfWb = new int[2][]; float[][] shelfWw = new float[2][];
    readonly Dictionary<int, Vector3[][]> shelfShape = new(); Vector3[] shelfV;          // (the blend shapes on him - HeadOff, the sleeves down, the shoulder's pivot: 3.6 cm at the shoulder without them)
    bool shelfInit; public static float ShelfDelta, ShelfPts; public static int ShelfN, ShelfDbgIdx = -1, ShelfFrame; public static string ShelfWhy = ""; public static Vector3 ShelfDbgPos; public static SkinnedMeshRenderer ShelfDbgR;
    void ShelfInit()
    {
        shelfInit = true;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!r.sharedMesh || r.name.StartsWith("Head ") || r.name.StartsWith("Sling")) continue;
            if (r.GetComponent<HeroShoulder>()) { shelfR = r; break; }
            if (!shelfR || r.sharedMesh.vertexCount > shelfR.sharedMesh.vertexCount) shelfR = r;
        }
        if (!shelfR || !shelfR.sharedMesh.isReadable) { shelfR = null; return; }
        var mesh = shelfR.sharedMesh; shelfBones = shelfR.bones; shelfBind = mesh.bindposes; shelfM = new Matrix4x4[shelfBones.Length];
        var v = mesh.vertices; var bw = mesh.boneWeights; if (bw.Length != v.Length || shelfBind.Length != shelfBones.Length) { shelfR = null; return; }
        var bpv = mesh.GetBonesPerVertex(); var allNa = mesh.GetAllBoneWeights(); var allW = allNa.ToArray();
        var bpvCount = new int[v.Length]; var bpvStart = new int[v.Length]; { int acc = 0; for (int i = 0; i < v.Length; i++) { bpvStart[i] = acc; bpvCount[i] = bpv[i]; acc += bpv[i]; } }
        int Ix(HumanBodyBones b) { var t = anim.GetBoneTransform(b); return t ? System.Array.IndexOf(shelfBones, t) : -2; }
        int[][] side = { new[] { Ix(HumanBodyBones.LeftShoulder), Ix(HumanBodyBones.LeftUpperArm) }, new[] { Ix(HumanBodyBones.RightShoulder), Ix(HumanBodyBones.RightUpperArm) } };
        int[] mid = { Ix(HumanBodyBones.Neck), Ix(HumanBodyBones.UpperChest), Ix(HumanBodyBones.Chest) };
        float W(BoneWeight w, int[] set)
        {
            float t = 0;
            foreach (var i in set) { if (i < 0) continue; if (w.boneIndex0 == i) t += w.weight0; if (w.boneIndex1 == i) t += w.weight1; if (w.boneIndex2 == i) t += w.weight2; if (w.boneIndex3 == i) t += w.weight3; }
            return t;
        }
        // high on him at rest: within 14 cm under the top of what the upper arms carry (the shoulder caps)
        float capTop = -9f; for (int i = 0; i < v.Length; i++) if (W(bw[i], side[0]) + W(bw[i], side[1]) > 0.5f) capTop = Mathf.Max(capTop, v[i].y);
        for (int sd = 0; sd < 2; sd++)
        {
            var ps = new List<Vector3>(); var ws = new List<BoneWeight>(); var ix = new List<int>();
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i].y < capTop - 0.14f) continue;
                if (W(bw[i], side[sd]) < 0.15f && W(bw[i], mid) < 0.5f) continue;
                ps.Add(v[i]); ws.Add(bw[i]); ix.Add(i);
            }
            shelfP[sd] = ps.ToArray(); shelfW[sd] = ws.ToArray(); shelfI[sd] = ix.ToArray();
            int lim = (int)QualitySettings.skinWeights; if (lim <= 0 || lim > 32) lim = 32;
            var wo = new int[ix.Count + 1]; var wb = new List<int>(); var ww = new List<float>();
            for (int j = 0; j < ix.Count; j++)
            {
                int i = ix[j], c = Mathf.Min(bpvCount[i], lim); float sum = 0; for (int q = 0; q < c; q++) sum += allW[bpvStart[i] + q].weight;
                wo[j] = wb.Count;
                for (int q = 0; q < c; q++) { wb.Add(allW[bpvStart[i] + q].boneIndex); ww.Add(allW[bpvStart[i] + q].weight / Mathf.Max(1e-6f, sum)); }
            }
            wo[ix.Count] = wb.Count; shelfWo[sd] = wo; shelfWb[sd] = wb.ToArray(); shelfWw[sd] = ww.ToArray();
        }
    }
    void RpgShelf(Transform L)
    {
        if (!shelfInit) ShelfInit();
        if (!shelfR || !shelfR.enabled) return;
        int sd = wcRef.LauncherLeft ? 0 : 1; var P = shelfP[sd]; var Wt = shelfW[sd]; if (P == null || P.Length == 0) return;
        for (int i = 0; i < shelfBones.Length; i++) shelfM[i] = shelfBones[i] ? shelfBones[i].localToWorldMatrix * shelfBind[i] : Matrix4x4.identity;
        // the shapes as they are set now (their last frame, linear in the weight as Unity blends a one-frame shape)
        var mesh = shelfR.sharedMesh; if (shelfV == null || shelfV.Length != P.Length) shelfV = new Vector3[P.Length];
        System.Array.Copy(P, shelfV, P.Length);
        for (int b = 0; b < mesh.blendShapeCount; b++)
        {
            float bwt = shelfR.GetBlendShapeWeight(b); if (bwt < 0.01f) continue;
            if (!shelfShape.TryGetValue(b, out var dd))
            {
                var all = new Vector3[mesh.vertexCount]; int fr = mesh.GetBlendShapeFrameCount(b) - 1; mesh.GetBlendShapeFrameVertices(b, fr, all, null, null);
                float fw = mesh.GetBlendShapeFrameWeight(b, fr); dd = new Vector3[2][];
                for (int s2 = 0; s2 < 2; s2++) { var ii = shelfI[s2]; dd[s2] = new Vector3[ii.Length]; for (int j = 0; j < ii.Length; j++) dd[s2][j] = all[ii[j]] / Mathf.Max(1f, fw); }
                shelfShape[b] = dd;
            }
            var d1 = dd[sd]; for (int j = 0; j < d1.Length; j++) shelfV[j] += d1[j] * bwt;
        }
        P = shelfV;
        float sc = Mathf.Max(1e-4f, L.lossyScale.x), gap = WeaponController.RpgGap / sc, need = -9f; var w2l = L.worldToLocalMatrix; int n = 0;
        for (int i = 0; i < P.Length; i++)
        {
            var v = P[i]; var p = Vector3.zero; var wo = shelfWo[sd]; var wb = shelfWb[sd]; var ww = shelfWw[sd];
            for (int q = wo[i]; q < wo[i + 1]; q++) p += shelfM[wb[q]].MultiplyPoint3x4(v) * ww[q];
            var lp = w2l.MultiplyPoint3x4(p);
            if (lp.z < -0.605f || lp.z > -0.16f || lp.y > 0.02f) continue;
            float r = TubeR(lp.z) + gap; if (lp.x * lp.x >= r * r) continue;
            n++; float nd = lp.y + Mathf.Sqrt(r * r - lp.x * lp.x); if (nd > need) { need = nd; ShelfDbgIdx = shelfI[sd][i]; ShelfDbgPos = p; ShelfDbgR = shelfR; }
        }
        ShelfN = n; ShelfPts = P.Length;
        if (n == 0) { ShelfDelta = 0; return; }
        float d = need * sc / Mathf.Max(0.5f, L.up.y); ShelfDelta = d;
        float cur = wcRef.rpgLiftNow > 0f ? wcRef.rpgLiftNow : WeaponController.RpgLift;
        wcRef.rpgLiftNow = Mathf.Clamp(cur + (d > 0f ? Mathf.Min(d, 0.08f) : Mathf.Max(d, -0.02f) * 0.8f), 0.10f, 0.36f);          // (up at once - on the shot his shoulder comes up in a frame and the tube was 1.5 cm in it; down slowly)
    }
    // ... and off his head: 2 cm from his ear and cheek along the whole tube (owner: "2-3 cm outside the ear"). A fixed half-width
    // of the head put it 1.7-2.6 cm off; so his head's own points (every third, skinned with all their weights) push the tube out
    // along his shoulder until the nearest is 2.3 cm from its surface - and let it back in when they are further.
    SkinnedMeshRenderer headR; Transform[] headBones; Matrix4x4[] headBind, headM; Vector3[] headP; int[] headWo, headWb; float[] headWw; bool headInit;
    public static float HeadClear = 9f, RpgSwU = 0.8f, RpgSwF = 0.6f, RpgSwO = 0f, RpgPoleSide = 1f, RpgLoadO = 0.06f, RpgLoadU = 0.37f, RpgLoadF = 0.29f, RpgRise = 0.15f, RpgGripDown = 0.035f;          // (stood up: the fist 3.5 cm down its 9 cm grip - higher, the back of his wrist lay on the tube 0.3-1.4 cm)          // (the launcher at the load: out from the hips, in reach of the firing hand)
    void HeadInit()
    {
        headInit = true;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh && r.name.StartsWith("Head ") && r.gameObject.activeInHierarchy) { headR = r; break; }
        if (!headR || !headR.sharedMesh.isReadable) { headR = null; return; }
        var mesh = headR.sharedMesh; headBones = headR.bones; headBind = mesh.bindposes; headM = new Matrix4x4[headBones.Length]; if (headBind.Length != headBones.Length) { headR = null; return; }
        var v = mesh.vertices; var bpv = mesh.GetBonesPerVertex(); var all = mesh.GetAllBoneWeights();
        var ps = new List<Vector3>(); var wo = new List<int>(); var wb = new List<int>(); var ww = new List<float>(); int at = 0;
        for (int i = 0; i < v.Length; i++)
        {
            int c = bpv[i];
            if (i % 3 == 0 && c > 0)
            {
                ps.Add(v[i]); wo.Add(wb.Count); float sum = 0; for (int q = 0; q < c; q++) sum += all[at + q].weight;
                for (int q = 0; q < c; q++) { wb.Add(all[at + q].boneIndex); ww.Add(all[at + q].weight / Mathf.Max(1e-6f, sum)); }
            }
            at += c;
        }
        wo.Add(wb.Count); headP = ps.ToArray(); headWo = wo.ToArray(); headWb = wb.ToArray(); headWw = ww.ToArray();
    }
    void RpgHeadClear(Transform L)
    {
        if (!headInit || headR && !headR.gameObject.activeInHierarchy) { headInit = false; HeadInit(); }
        if (!headR) return;
        for (int i = 0; i < headBones.Length; i++) headM[i] = headBones[i] ? headBones[i].localToWorldMatrix * headBind[i] : Matrix4x4.identity;
        float sc = Mathf.Max(1e-4f, L.lossyScale.x), worst = 9f, above = 9f; var w2l = L.worldToLocalMatrix;
        for (int i = 0; i < headP.Length; i++)
        {
            var p = Vector3.zero; for (int q = headWo[i]; q < headWo[i + 1]; q++) p += headM[headWb[q]].MultiplyPoint3x4(headP[i]) * headWw[q];
            var lp = w2l.MultiplyPoint3x4(p); if (lp.z < -0.61f || lp.z > 0.36f) continue;
            float c = (new Vector2(lp.x, lp.y).magnitude - TubeR(lp.z)) * sc; worst = Mathf.Min(worst, c);
            if (lp.y > 0.01f) above = Mathf.Min(above, c);          // (the cheek: his face over the bore's line - the neck under it stays where it is)
        }
        HeadClear = worst; if (worst > 8f) return;
        if (cheekK > 0.95f)
        {
            // on the sights: the head to the tube, the tube where it is (12 cm from the neck to the cheek: 1 deg ~ 2 mm)
            // the tube in toward his face as far as his neck lets it (3 mm), then the head over and down onto it - a man brings the
            // launcher to his cheek and lays his cheek on it; neither alone (22 deg of roll left his face 4.6 cm off the tube)
            float e = Mathf.Min(above - RpgCheekGap, (worst - 0.001f) * 3f);          // (the cheek to RpgCheekGap; nothing of him into the tube)
            wcRef.cheekIn = Mathf.Clamp(wcRef.cheekIn + Mathf.Clamp(Mathf.Min(worst - 0.003f, above - RpgCheekGap), -0.004f, 0.004f) * 0.7f, 0f, 0.06f);
            cheekTilt = Mathf.Clamp(cheekTilt + Mathf.Clamp(e / 0.12f * Mathf.Rad2Deg * 0.6f, -1.5f, 2f), 0f, RpgCheekMax); CheekAbove = above;
            return;
        }
        if (cheekK > 0f) return;
        float d = 0.023f - worst;          // (> 0: too near - out; < 0: room - back in, never past where the shoulder alone puts it)
        wcRef.rpgOutNow = Mathf.Clamp(wcRef.rpgOutNow + Mathf.Clamp(d, -0.004f, 0.01f) * 0.7f, 0f, 0.08f);
    }
    /// <summary>The launcher's outer radius at z along it (its own frame): the venturi's cone, the tube, the heat guard.</summary>
    public static float TubeR(float z) => z < -0.59f ? 0.05f : z < -0.5f ? Mathf.Lerp(0.05f, 0.0275f, (z + 0.59f) / 0.09f) : z < -0.44f ? 0.031f : z < -0.185f ? RpgModel.GuardR : z < -0.16f ? 0.031f : 0.0355f;

    // ---- THE LAUNCHER LOADED AT THE MUZZLE (owner, 11 Dec 2026: "the rifle's clip took his left hand to his belt as if for an
    // AK magazine, the launcher frozen over his neck, the rounds on his back never moving"). One timeline with the first-person
    // view (ViewModel.LauncherReload): 0-0.18 the launcher comes off the shoulder - out and forward first, clear of his arm and
    // his back - and is stood muzzle-up (75 deg) in front of him, leaning in, the firing hand never off its grip, the venturi
    // outside his leg; 0.16-0.36 the trunk turns 14 deg and the support hand goes up over its shoulder to the warhead of the
    // nearest round in the pack; 0.36 the round is in his hand and gone from the pack; 0.36-0.62 drawn straight up out of its
    // pocket, then round the outside of the shoulder to stand over the muzzle on the bore's line; 0.62-0.80 down the bore
    // while the launcher rises 22 cm along itself to meet it (the hand cannot reach a muzzle half a round's length away
    // otherwise: 0.57 m from the shoulder at the start, 0.62 is his reach) - seated at 0.80 with the lock, the round in his
    // hand gone and the tube's own shown in the same frame, the launcher kicked 1.5 cm by it; 0.84-1 the hand back to its
    // grip and the launcher back on the shoulder, on the aim. Mirrored from the left shoulder.
    Transform rocketProp, rocketBooster; public static bool RpgReloadOn; public static float RpgReloadU, RpgPropHandGap = -1; public static string RpgReloadPhase = "";
    void RocketProp(bool on)
    {
        if (!on) { if (rocketProp && rocketProp.gameObject.activeSelf) rocketProp.gameObject.SetActive(false); return; }
        if (!rocketProp)
        {
            rocketProp = RpgModel.Round(transform, true); rocketProp.name = "Round in hand";
            rocketBooster = rocketProp.Find("booster");
            foreach (var c in rocketProp.GetComponentsInChildren<Collider>()) Destroy(c);
        }
        if (!rocketProp.gameObject.activeSelf) rocketProp.gameObject.SetActive(true);
    }
    const float HoldZ = 0.03f;          // (where on the round the hand is going down the bore: its nozzle block, just behind the warhead)
    static float Sm(float x, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
    static Vector3 Arc(Vector3 a, Vector3 c, Vector3 b, float t) => (1 - t) * (1 - t) * a + 2 * t * (1 - t) * c + t * t * b;
    public static float RpgDrawLen = 0.60f, RpgClavDeg = 22f, RpgTwistDeg = 15f, RpgNeckR = 0.045f;
    public static string RpgHandOff = "";
    Transform[][] fistL; Transform thumbL0, thumbL1; HandAnatomy anatL;
    // the left hand closed round something: each finger bent toward it a knuckle at a time (55, 70, 45 deg), the thumb across
    void FistL(Vector3 at, float w)
    {
        if (w < 0.01f) return;
        if (fistL == null)
        {
            HumanBodyBones[][] ids = {
                new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
                new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
                new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
                new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal } };
            fistL = new Transform[4][]; for (int i = 0; i < 4; i++) { fistL[i] = new Transform[3]; for (int j = 0; j < 3; j++) fistL[i][j] = anim.GetBoneTransform(ids[i][j]); }
            thumbL0 = anim.GetBoneTransform(HumanBodyBones.LeftThumbProximal); thumbL1 = anim.GetBoneTransform(HumanBodyBones.LeftThumbIntermediate);
        }
        var idx = fistL[0][0]; var lit = fistL[3][0]; var mid = fistL[1][0]; if (!idx || !lit || !mid) return;
        // (15 Dec 2026: each joint about its own hinge to a fist's bends, the thumb bent toward the palm and kept off the index
        //  finger by HandAnatomyLate - before, every bone turned about the knuckle row by the shortest way: twisted 16-25 deg
        //  about its length, leaning 13-25, the thumb 11 mm into the index finger)
        if (anatL == null) anatL = HandAnatomy.Of(anim, true);
        if (anatL != null)
        {
            for (int i = 0; i < 4; i++) anatL.Finger(i, 55f, 70f, 45f, w);
            anatL.Set(4, 0, 20f, w); anatL.Set(4, 1, 30f, w); anatL.Set(4, 2, 25f, w);
            return;
        }
        Vector3 ax = (idx.position - lit.position).normalized, f0 = (mid.position - handL.position).normalized;
        var n = Vector3.ProjectOnPlane(at - mid.position, ax).normalized;
        float sgn = Vector3.Dot(Quaternion.AngleAxis(30f, ax) * f0, n) > Vector3.Dot(Quaternion.AngleAxis(-30f, ax) * f0, n) ? 1f : -1f;
        float[] bend = { 55f, 70f, 45f };
        for (int i = 0; i < 4; i++)
        {
            float acc = 0f;
            for (int j = 0; j < 3; j++)
            {
                var b = fistL[i][j]; if (!b) break; acc += bend[j];
                var want = Quaternion.AngleAxis(acc * sgn, ax) * f0;
                var next = j < 2 ? fistL[i][j + 1] : null;
                var cur = next ? next.position - b.position : b.rotation * Vector3.forward;
                if (!next) { b.rotation = Quaternion.AngleAxis(bend[j] * sgn * w, ax) * b.rotation; continue; }
                b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, want), w) * b.rotation;
            }
        }
        if (thumbL0 && thumbL1)
        {
            var cur = thumbL1.position - thumbL0.position; var want = (f0 * 0.55f + n * 0.6f + ax * 0.25f).normalized;
            thumbL0.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, want), w) * thumbL0.rotation;
        }
    }
    // ---- THE RPG RELOAD (owner, 11 Dec 2026, twice: the second time with the two-round pack and five pictures - an arm bent
    // behind his back, a shoulder broken, the trunk stiff as a mannequin). The rounds stand in a pouch on the pack's LEFT side,
    // behind his left shoulder, so the LEFT hand loads, from either shoulder:
    //  - from the right shoulder: the right hand keeps the trigger grip and brings the launcher down in front of him, muzzle
    //    up; the left hand goes up over its own shoulder - the collarbone up RpgClavDeg, the trunk turned RpgTwistDeg to the
    //    left over three vertebrae, the head with it, the elbow up and forward as one draws from a quiver - closes on the
    //    round's neck, draws it straight up out of its pocket, swings it round outside the left shoulder over the muzzle,
    //    slides it down the bore (the lock at 0.80) and comes back to the rear grip as the launcher goes back up;
    //  - from the left shoulder: a hand-off first - the left hand leaves the trigger grip for the front of the tube, the right
    //    hand goes from the rear grip to the trigger grip and holds it in front of him as from the right shoulder; then the
    //    same load; then back: the right hand to the rear grip, the left to the trigger grip, the launcher up onto the left
    //    shoulder. No hand ever crosses behind his back.
    void RpgReload(Transform L, Transform gr, Transform gl, float k, System.Action<Transform, Transform, Transform, Transform, Vector3, Vector3, Vector3> hand)
    {
        float u = wcRef.ReloadU; RpgReloadOn = true; RpgReloadU = u; RpgHandOff = "";
        bool lft = wcRef.LauncherLeft;
        Vector3 U = Vector3.up, F = Vector3.ProjectOnPlane(transform.forward, U).normalized, Rt = transform.right, Lw = -Rt;
        float sc = L.lossyScale.x;
        // the trunk: to the left as the hand goes back for the round (over Spine, Chest, UpperChest), a little the other way
        // as it brings it to the muzzle; the head with it; the left collarbone up while the hand is over the shoulder
        float tw = RpgTwistDeg * Sm(u, 0.12f, 0.30f) * (1 - Sm(u, 0.46f, 0.60f)) - 7f * Sm(u, 0.52f, 0.64f) * (1 - Sm(u, 0.80f, 0.92f));
        foreach (var hb in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
        { var b = anim.GetBoneTransform(hb); if (b && Mathf.Abs(tw) > 0.01f) b.rotation = Quaternion.AngleAxis(-tw / 3f, U) * b.rotation; }
        var headB = anim.GetBoneTransform(HumanBodyBones.Head);
        if (headB) headB.rotation = Quaternion.AngleAxis(-0.6f * tw, U) * Quaternion.AngleAxis(8f * Sm(u, 0.55f, 0.66f) * (1 - Sm(u, 0.84f, 0.95f)), Rt) * headB.rotation;          // (and down to the muzzle as the round goes in)
        float clavK = Sm(u, 0.12f, 0.30f) * (1 - Sm(u, 0.50f, 0.66f));
        var clav = anim.GetBoneTransform(HumanBodyBones.LeftShoulder);
        if (clav && clavK > 0.001f)
        {
            var d = armL.position - clav.position;
            clav.rotation = Quaternion.FromToRotation(d, Vector3.RotateTowards(d, U, RpgClavDeg * clavK * Mathf.Deg2Rad, 0f)) * clav.rotation;
        }
        Vector3 J = armR.position, S = armL.position;
        // the launcher: off the shoulder it was on, stood up in front of his right side, muzzle up and a little to his left
        Vector3 p0 = L.position; Quaternion q0 = L.rotation; var gl0 = gl.position;
        float slide = Sm(u, 0.62f, ViewModel.RpgSeatAt), kick = u >= ViewModel.RpgSeatAt ? Mathf.Sin(Sm(u, ViewModel.RpgSeatAt, 0.86f) * Mathf.PI) : 0f;
        var dir = (U * 0.985f + F * 0.17f).normalized; dir = (dir + Lw * 0.21f).normalized;
        var qLoad = Quaternion.LookRotation(dir, Vector3.ProjectOnPlane(Lw, dir).normalized);          // (its grips out to his right)
        var gLoad = J + Rt * RpgLoadO - U * RpgLoadU + F * RpgLoadF + dir * (RpgRise * slide - 0.015f * kick);
        var pLoad = gLoad - qLoad * new Vector3(0, -0.105f, -0.035f) * sc;          // (GripR's place in the launcher)
        float off = Sm(u, 0f, 0.08f) * (1 - Sm(u, 0.9f, 1f)), stand = Sm(u, 0.04f, 0.18f) * (1 - Sm(u, 0.84f, 0.95f));
        var outSh = lft ? Lw : Rt;
        var pOff = p0 + outSh * 0.16f + F * 0.18f - U * 0.06f;
        var lp = Vector3.Lerp(Vector3.Lerp(p0, pOff, off), pLoad, stand); var lq = Quaternion.Slerp(q0, qLoad, stand);
        L.SetPositionAndRotation(lp, lq);
        Vector3 grDown = gr.position - L.up * (RpgGripDown * stand * sc), barrel = L.TransformPoint(new Vector3(0f, -0.055f, 0.08f));
        // the right hand: the trigger grip the whole time from the right shoulder; from the left it comes to it from the rear
        // grip once the left hand has let go (0.07-0.16), and goes back at the end (0.88-0.95)
        float onR = lft ? Sm(u, 0.07f, 0.16f) * (1 - Sm(u, 0.88f, 0.95f)) : 1f;
        var rTarget = Vector3.Lerp(gl.position, grDown, onR);
        hand(armR, foreR, handR, midR, rTarget, Rt * (0.5f + 0.8f * stand) - U * 1.0f - F * 0.3f * stand, -Rt);
        L.SetPositionAndRotation(lp, lq);
        grDown = gr.position - L.up * (RpgGripDown * stand * sc); barrel = L.TransformPoint(new Vector3(0f, -0.055f, 0.08f));
        var muzzle = L.TransformPoint(new Vector3(0, 0, RpgModel.MuzzleZ)); var bore = L.forward;
        // the round: the next one in the pack (outer first), its neck and its axis
        int slot = wcRef.PackSlotNext; var gp = wcRef.PackGrab(slot); var tp = wcRef.PackTop(slot); var bp = wcRef.PackBottom(slot);
        bool inHand = u >= ViewModel.RpgTakeAt && u < ViewModel.RpgSeatAt;
        RocketProp(inHand);
        Vector3 hold, pole; float fist = 0f; Vector3 fistAt = barrel;
        // where the left hand starts its reach and ends its return: the rear grip from the right shoulder; the front of the tube
        // from the left (it has given the trigger grip to the right hand)
        Vector3 start = lft ? barrel : gl0, end = lft ? barrel : gl.position;
        if (u < ViewModel.RpgTakeAt)
        {
            Vector3 g = gp ? gp.position : S + U * 0.05f - F * 0.12f, a = tp && bp ? (tp.position - bp.position).normalized : U;
            var grip = g + Vector3.ProjectOnPlane(F * 0.6f + Lw * 0.4f, a).normalized * RpgNeckR;          // (the palm on the front of the neck, out of the pouch's way)
            float go = lft ? Sm(u, 0.15f, 0.34f) : Sm(u, 0.03f, 0.34f);
            if (lft && u < 0.15f) { start = Vector3.Lerp(gr.position, barrel, Sm(u, 0.02f, 0.08f)); fist = Sm(u, 0.06f, 0.1f); RpgHandOff = "the left hand to the front of the tube, the right to the trigger grip"; }
            hold = Arc(start, S + U * 0.32f + Lw * 0.04f + F * 0.14f, grip, go);          // (up over its own shoulder, in front of it)
            pole = Vector3.Lerp(Lw * 0.5f - U * 1.0f, U * 0.85f + F * 0.65f + Lw * 0.15f, Sm(go, 0f, 0.5f));          // (the elbow up and forward - a quiver, not behind the back)
            if (go > 0.85f) { fist = Sm(go, 0.85f, 1f); fistAt = g; }
            RpgReloadPhase = u < 0.16f ? (lft ? "the hand-off" : "launcher down") : "reaching for the round";
        }
        else if (inHand)
        {
            float rsc = sc * WeaponController.PackRoundScale;          // (the round 0.8 of a PG-7, as in the pack)
            Vector3 top = tp ? tp.position : S + U * 0.25f - F * 0.1f, a = tp && bp ? (tp.position - bp.position).normalized : U;
            float neckZ = 0.374f - (gp && tp ? Vector3.Distance(tp.position, gp.position) : 0.265f) / rsc;          // (the neck on the round in hand)
            var r0 = Quaternion.LookRotation(a, Vector3.ProjectOnPlane(-F, a).normalized);
            var o0 = top - a * 0.374f * rsc;          // (its tip where the pack's round's tip was)
            float lift = Sm(u, ViewModel.RpgTakeAt, 0.47f), swing = Sm(u, 0.47f, 0.62f), push = slide;
            var oLift = o0 + a * RpgDrawLen;          // (straight up out of the pocket, its tail clear of the rim)
            var oReady = muzzle + bore * (0.5f + 0.03f) * rsc;
            var o = lift < 1f ? Vector3.Lerp(o0, oLift, lift) : Arc(oLift, S + Lw * 0.45f + U * 0.42f + F * 0.30f, oReady, swing);          // (round the outside of his left shoulder)
            o = Vector3.Lerp(o, muzzle, push);
            var rq = Quaternion.Slerp(r0, Quaternion.LookRotation(bore, L.up), swing);
            float tiltK = Sm(u, 0.45f, 0.52f) * (1 - Sm(u, 0.56f, 0.62f));
            var pivot = o + rq * new Vector3(0, 0, neckZ) * rsc;
            var dSw = (U * RpgSwU + F * RpgSwF).normalized;
            var tq = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(rq * Vector3.forward, dSw), tiltK);
            rq = tq * rq; o = pivot + tq * (o - pivot);
            rocketProp.SetPositionAndRotation(o, rq); rocketProp.localScale = Vector3.one * (rsc / Mathf.Max(1e-4f, transform.lossyScale.x));
            if (rocketBooster) rocketBooster.gameObject.SetActive(lift > 0.5f);          // (in its pocket the booster is under the cloth)
            // the hand: on the neck as it comes out and round, down to the motor before the push, up to the nozzle block going in
            float hz = push > 0f ? Mathf.Lerp(-0.20f, HoldZ, push) : Mathf.Lerp(neckZ, -0.20f, Sm(u, 0.55f, 0.62f));
            var palmDir = Vector3.Slerp((F * 0.6f + Lw * 0.4f).normalized, (Lw + F * 0.3f).normalized, Sm(u, 0.47f, 0.62f));
            var ax = rq * Vector3.forward;
            hold = o + ax * hz * rsc + Vector3.ProjectOnPlane(palmDir, ax).normalized * (RpgNeckR + 0.022f * Sm(u, 0.4f, 0.47f) * (1 - Sm(u, 0.58f, 0.64f)));
            pole = Vector3.Lerp(U * 0.85f + F * 0.65f + Lw * 0.15f, Lw * 0.7f - U * 0.8f, swing);
            fist = 1f; fistAt = o + ax * hz * rsc;
            RpgReloadPhase = swing <= 0f ? "drawn out of the pack" : push <= 0f ? "brought round to the muzzle" : "going down the bore";
        }
        else
        {
            // seated: from the warhead back - to the rear grip (right shoulder), or to the front of the tube and then the
            // trigger grip as the right hand goes back to the rear one (left shoulder)
            var at = muzzle + bore * HoldZ * sc + Vector3.ProjectOnPlane(Lw + F * 0.3f, bore).normalized * 0.06f;
            if (!lft) hold = Vector3.Lerp(at, end, Sm(u, 0.84f, 0.96f));
            else
            {
                hold = Vector3.Lerp(Vector3.Lerp(at, barrel, Sm(u, 0.82f, 0.88f)), gr.position, Sm(u, 0.92f, 0.98f));
                fist = Sm(u, 0.84f, 0.88f) * (1 - Sm(u, 0.92f, 0.96f)); fistAt = barrel;
                RpgHandOff = "the right hand back to the rear grip, the left to the trigger grip";
            }
            pole = Vector3.Lerp(Lw * 0.7f - U * 0.8f, Lw * 0.5f - U * 1.0f, Sm(u, 0.84f, 0.96f));
            RpgReloadPhase = u < 0.9f ? "seated" : "back on the shoulder";
        }
        hand(armL, foreL, handL, midL, hold, pole, Rt);
        L.SetPositionAndRotation(lp, lq);
        FistL(fistAt, fist);
        RpgPropHandGap = Vector3.Distance(midL ? Vector3.Lerp(handL.position, midL.position, 0.55f) : handL.position, hold);
        RpgGapR = Vector3.Distance(midR ? Vector3.Lerp(handR.position, midR.position, 0.55f) : handR.position, rTarget); RpgGapL = RpgPropHandGap;
    }

    // The change of hands on the gun at the far shoulder (see Pose): until the gun is half way across the hands keep their
    // places on it, and where they hold it is remembered, in the gun's own frame; once the other shoulder's hold is solved,
    // each hand is taken from its old place to its new one along the gun - the old firing hand first, forward and under
    // the handguard, then the old support hand back to the grip, a little out to its side so they pass - its elbow with it.
    void HandOver(bool mirNow)
    {
        HandOverG = HandOverS = 0f;
        var g = shGun;
        if (!g || shoulderW < 0.99f || !handL || !handR || !armL || !armR || !foreL || !foreR || TransitU < 0.0005f) { hoRec = false; return; }
        int side = mirNow ? -1 : 1;
        if (!hoRec || side == hoSide)
        {
            var gi0 = Quaternion.Inverse(g.rotation);
            hoPL = g.InverseTransformPoint(handL.position); hoRL = gi0 * handL.rotation; hoEL = g.InverseTransformPoint(foreL.position);
            hoPR = g.InverseTransformPoint(handR.position); hoRR = gi0 * handR.rotation; hoER = g.InverseTransformPoint(foreR.position);
            RecFingers(fingRealL, hoFL); RecFingers(fingRealR, hoFR);
            hoRec = true; hoSide = side; return;
        }
        float q = Mathf.Clamp01(1f - 2f * TransitU);         // 0 as the gun crosses the middle, 1 on the new shoulder
        float sS = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.6f, q)), sG = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, q));
        HandOverG = sG; HandOverS = sS;
        var gp = g.position; var gr = g.rotation; var gs = g.lossyScale;
        // from the left shoulder the left hand goes to the grip and the right one to the handguard; and the other way round
        bool leftToGrip = side < 0;
        Move(armL, foreL, handL, hoPL, hoRL, hoEL, leftToGrip ? sG : sS, leftToGrip, -1f); EaseFingers(fingRealL, hoFL, leftToGrip ? sG : sS);
        Move(armR, foreR, handR, hoPR, hoRR, hoER, leftToGrip ? sS : sG, !leftToGrip, 1f); EaseFingers(fingRealR, hoFR, leftToGrip ? sS : sG);
        g.SetPositionAndRotation(gp, gr); easedGun = g;      // (the gun is the right hand's child: it stays where the shoulder has it, and goes back to its place in the hand next frame - left moved, it pointed 75 deg off)
        void Move(Transform arm, Transform fore, Transform hand, Vector3 oP, Quaternion oR, Vector3 oE, float s, bool toGrip, float sideSign)
        {
            if (s >= 0.999f) return;
            var M = Matrix4x4.TRS(gp, gr, gs);
            Vector3 cP = M.inverse.MultiplyPoint3x4(hand.position), cE = M.inverse.MultiplyPoint3x4(fore.position); Quaternion cR = Quaternion.Inverse(gr) * hand.rotation;
            float arc = Mathf.Sin(s * Mathf.PI);
            // (to the grip: back along the gun a little out to its own side; to the handguard: forward, under it)
            var off = (toGrip ? new Vector3(sideSign * 0.035f, -0.015f, 0f) : new Vector3(0f, -0.055f, 0f)) * arc;
            var wp = M.MultiplyPoint3x4(Vector3.Lerp(oP, cP, s)) + gr * off; var we = M.MultiplyPoint3x4(Vector3.Lerp(oE, cE, s));
            TwoBone(arm, fore, hand, wp, (we - Vector3.Lerp(arm.position, wp, 0.5f)).normalized);
            hand.rotation = gr * Quaternion.Slerp(oR, cR, s);
        }
    }

    // (the fingers of a hand on its way close to their new hold as it gets there, not all at once)
    static void RecFingers(Transform[][] f, Quaternion[] to)
    {
        if (f == null) return;
        for (int i = 0; i < 5 && i < f.Length; i++) for (int j = 0; j < 3 && j < f[i].Length; j++) if (f[i][j]) to[i * 3 + j] = f[i][j].localRotation;
    }
    static void EaseFingers(Transform[][] f, Quaternion[] from, float s)
    {
        if (f == null || s >= 0.999f) return;
        for (int i = 0; i < 5 && i < f.Length; i++) for (int j = 0; j < 3 && j < f[i].Length; j++) if (f[i][j]) f[i][j].localRotation = Quaternion.Slerp(from[i * 3 + j], f[i][j].localRotation, s);
    }

    // The rifle, shouldered the way he is taught to shoulder it - not the way the motion capture happened to
    // carry another rifle. Each frame the rifle is put where it belongs and the arms are bent onto it:
    //   ready / firing   butt plate in the pocket of the right shoulder, the rifle along the line of sight
    //                    (muzzle a little low when he is not aiming), cheek down on the stock, right hand on
    //                    the grip, left hand under the handguard, elbows in
    //   sprinting        carried by the right hand alone: muzzle up, the stock by the side of his face with
    //                    its heel on the shoulder; the left arm free to run with
    // Dead, swimming or with the knife out, it is left to what is already there.
    Transform handR; Vector3 gunLocalPos; Quaternion gunLocalRot; Transform poseGun; float carryT, aimT, buttZ, shoulderW;
    Vector3 sightGun, eyeLocal, eyeLeftLocal, eyeFp, eyeFpLeft; bool eyeSet, eyesMeasured, meshyEyes; Transform midR;
    public static float FaceOff; public static string EyeSource = "eye guessed";
    float sideT = 1f, SideFade = 1f; bool swapped; float Side => swapped ? -1f : 1f;
    public static bool MirroredNow; public static string MirrorInfo = "";
    Transform[][] fingR, fingRealL, fingRealR; Transform handRealL, handRealR; Transform[] idxLB; bool mirBuilt, mirOk;
    readonly System.Collections.Generic.Dictionary<Transform, Quaternion> mirC = new System.Collections.Generic.Dictionary<Transform, Quaternion>();
    // a rotation seen in a mirror across the x = 0 plane of its own frame
    static Quaternion Mx(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);
    Transform[][] Fingers(bool left)
    {
        HumanBodyBones[] b = left
            ? new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal, HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal }
            : new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal, HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal, HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal };
        var f = new Transform[5][]; for (int i = 0; i < 5; i++) { f[i] = new Transform[3]; for (int j = 0; j < 3; j++) f[i][j] = anim.GetBoneTransform(b[i * 3 + j]); }
        return f;
    }
    // How each left bone's own axes stand to its right twin's seen in the mirror: from the bind pose of his mesh (the
    // body is modelled symmetric about its x = 0 plane), so L = mirror(R) * C for any pose mirrored
    bool BuildMirror()
    {
        if (mirBuilt) return mirOk;
        if (!eyeSet || !holdSet) return false;
        mirBuilt = true;
        handRealL = anim.GetBoneTransform(HumanBodyBones.LeftHand); handRealR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        fingRealL = Fingers(true); fingRealR = Fingers(false);
        if (fingL == null) fingL = fingRealL; fingR = fingRealR;
        if (!handR) handR = handRealR;
        midL = anim.GetBoneTransform(HumanBodyBones.LeftMiddleProximal); idxL = anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal); litL = anim.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
        midR = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal); idxR = anim.GetBoneTransform(HumanBodyBones.RightIndexProximal); litR = anim.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        idxRB = new[] { fingRealR[0][0], fingRealR[0][1], fingRealR[0][2] }; idxLB = new[] { fingRealL[0][0], fingRealL[0][1], fingRealL[0][2] };
        SkinnedMeshRenderer body = null;
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))      // (his body: the mesh skinned to both hands)
            if (r.sharedMesh && r.bones != null && System.Array.IndexOf(r.bones, handRealL) >= 0 && System.Array.IndexOf(r.bones, handRealR) >= 0 && System.Array.IndexOf(r.bones, fingRealL[0][0]) >= 0) { body = r; if (r.sharedMesh.name.StartsWith("PlayerBody")) break; }
        if (!body || !handRealL || !handRealR || !midL || !midR || !idxL || !idxR || !litL || !litR) { MirrorInfo = $"no mirror: body {(body ? body.sharedMesh.name : "none")}, hands {(bool)handRealL}/{(bool)handRealR}, fingers {(bool)midL}{(bool)midR}{(bool)idxL}{(bool)idxR}{(bool)litL}{(bool)litR}"; return mirOk = false; }
        var bp = body.sharedMesh.bindposes; var bones = body.bones;
        Quaternion Bind(Transform t, out Vector3 at) { int i = System.Array.IndexOf(bones, t); if (i < 0) { at = Vector3.zero; return Quaternion.identity; } var m = bp[i].inverse; at = m.GetColumn(3); return Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1)); }
        void Pair(Transform r, Transform l) { if (!r || !l) return; var r0 = Bind(r, out _); var l0 = Bind(l, out _); mirC[l] = Quaternion.Inverse(Mx(r0)) * l0; }
        Pair(handRealR, handRealL);
        for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) Pair(fingRealR[i][j], fingRealL[i][j]);
        Bind(handRealR, out var pR); Bind(handRealL, out var pL);
        MirrorInfo = $"body {body.sharedMesh.name}: bind hands R {pR.ToString("F3")} L {pL.ToString("F3")} (symmetric to {Mathf.Abs(pR.x + pL.x) * 100f:F1} cm across, {Mathf.Abs(pR.y - pL.y) * 100f:F1} up, {Mathf.Abs(pR.z - pL.z) * 100f:F1} fwd), {mirC.Count} bones paired";
        return mirOk = mirC.ContainsKey(handRealL);
    }
    // ---- the whole pose in the mirror ----
    // Every humanoid bone takes its twin's local turn seen in the mirror (a bone on the middle line, its own): for a pose and
    // its mirror image, local(b) = C(parent)^-1 * mirror(local(twin)) * C(b), C from the bind pose as above; the hips (the
    // root) are mirrored whole in the frame of his mesh, place and turn.
    Transform[] pmB; int[] pmTwin; Quaternion[] pmC, pmCP, pmSnap; Transform pmFrame, pmHips; Quaternion pmCHips; bool pmBuilt, pmOk; float mirW;
    public static bool PoseMirrored; public static string PoseMirrorInfo = "";
    bool BuildPoseMirror()
    {
        if (pmBuilt) return pmOk; pmBuilt = true;
        SkinnedMeshRenderer body = null;
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh && r.bones != null && System.Array.IndexOf(r.bones, handRealL) >= 0 && System.Array.IndexOf(r.bones, handRealR) >= 0) { body = r; if (r.sharedMesh.name.StartsWith("PlayerBody")) break; }
        pmHips = anim.GetBoneTransform(HumanBodyBones.Hips);
        if (!body || !pmHips) { PoseMirrorInfo = "no pose mirror: body or hips missing"; return pmOk = false; }
        var bp = body.sharedMesh.bindposes; var bones = body.bones; pmFrame = body.transform;
        bool Bind(Transform t, out Quaternion q) { int i = System.Array.IndexOf(bones, t); q = Quaternion.identity; if (i < 0) return false; var m = bp[i].inverse; q = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1)); return true; }
        if (!Bind(pmHips, out var h0)) { PoseMirrorInfo = "no pose mirror: hips not skinned"; return pmOk = false; }
        pmCHips = Quaternion.Inverse(Mx(h0)) * h0;
        var list = new System.Collections.Generic.List<Transform>(); var twins = new System.Collections.Generic.List<Transform>(); var cs = new System.Collections.Generic.List<Quaternion>();
        var cOf = new System.Collections.Generic.Dictionary<Transform, Quaternion> { [pmHips] = pmCHips };
        // (parents before children: the HumanBodyBones order runs down from the hips)
        for (int hb = 0; hb < (int)HumanBodyBones.LastBone; hb++)
        {
            var b = (HumanBodyBones)hb; if (b == HumanBodyBones.Hips) continue;
            string n = b.ToString(); var twinB = n.StartsWith("Left") ? (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), "Right" + n.Substring(4)) : n.StartsWith("Right") ? (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), "Left" + n.Substring(5)) : b;
            Transform t = anim.GetBoneTransform(b), tw = anim.GetBoneTransform(twinB);
            if (!t || !tw || !Bind(t, out var q0) || !Bind(tw, out var qt)) continue;
            var c = Quaternion.Inverse(Mx(qt)) * q0; cOf[t] = c; list.Add(t); twins.Add(tw); cs.Add(c);
        }
        // keep only bones whose parent is mirrored too (and whose twin is kept)
        var keep = new System.Collections.Generic.List<int>();
        for (int i = 0; i < list.Count; i++) if (list[i].parent && cOf.ContainsKey(list[i].parent) && list.Contains(twins[i])) keep.Add(i);
        pmB = keep.Select(i => list[i]).ToArray(); pmC = keep.Select(i => cs[i]).ToArray(); pmCP = keep.Select(i => cOf[list[i].parent]).ToArray();
        pmTwin = keep.Select(i => System.Array.IndexOf(pmB, twins[i])).ToArray(); pmSnap = new Quaternion[pmB.Length];
        if (System.Array.IndexOf(pmTwin, -1) >= 0) { PoseMirrorInfo = "no pose mirror: a twin left out"; return pmOk = false; }
        PoseMirrorInfo = $"{pmB.Length + 1} bones mirrored ({list.Count - pmB.Length} left as they are)";
        return pmOk = true;
    }
    void MirrorPose(float m)
    {
        for (int i = 0; i < pmB.Length; i++) pmSnap[i] = pmB[i].localRotation;
        var F = pmFrame.rotation; var hm = Quaternion.Inverse(F) * pmHips.rotation;
        var pm = pmFrame.InverseTransformPoint(pmHips.position); pm.x = -pm.x;
        pmHips.SetPositionAndRotation(Vector3.Lerp(pmHips.position, pmFrame.TransformPoint(pm), m), Quaternion.Slerp(pmHips.rotation, F * Mx(hm) * pmCHips, m));
        for (int i = 0; i < pmB.Length; i++)
            pmB[i].localRotation = Quaternion.Slerp(pmSnap[i], Quaternion.Inverse(pmCP[i]) * Mx(pmSnap[pmTwin[i]]) * pmC[i], m);
    }

    void SwapSides()
    {
        (armL, armR) = (armR, armL); (foreL, foreR) = (foreR, foreL); (handL, handR) = (handR, handL);
        (midL, midR) = (midR, midL); (idxL, idxR) = (idxR, idxL); (litL, litR) = (litR, litL);
        (fingL, fingR) = (fingR, fingL); (eyeLocal, eyeLeftLocal) = (eyeLeftLocal, eyeLocal); (eyeFp, eyeFpLeft) = (eyeFpLeft, eyeFp); (idxRB, idxLB) = (idxLB, idxRB);
        swapped = !swapped;
    }
    // the firing hand's fingers (left, from the left shoulder) curled as the right hand's are on the grip, mirrored
    void MirrorFingers(float w)
    {
        for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++)
        {
            Transform src = fingRealR[i][j], dst = fingRealL[i][j], par = j == 0 ? handRealL : fingRealL[i][j - 1];
            if (!src || !dst || !par || !mirC.TryGetValue(dst, out var cb) || !mirC.TryGetValue(par, out var cp)) continue;
            dst.localRotation = Quaternion.Slerp(dst.localRotation, Quaternion.Inverse(cp) * Mx(src.localRotation) * cb, w);
        }
    }
    public static float LastButtGap { get; private set; } = -1;
    /// <summary>The trunk's radius with the plate carrier on it, for keeping the rifle out of it.</summary>
    public const float TrunkRadius = 0.16f;
    /// <summary>For the probe: the least room between the rifle and his trunk since it was last reset (negative: it went
    /// in, and was pushed out by that much), and how many frames it had to be pushed.</summary>
    public static float GunTorsoClear = 9f, GunTorsoDeep = 9f; public static int GunTorsoPushes;
    /// <summary>For the probe: how he stood on the frame the rifle came nearest his trunk (the view's pitch and turn from his body, the sights, the carry and the shoulder's weight).</summary>
    public static string GunTorsoAt = "";
    static void SegClosest(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2; float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t;
        if (a <= 1e-8f && e <= 1e-8f) { c1 = p1; c2 = p2; return; }
        if (a <= 1e-8f) { s = 0; t = Mathf.Clamp01(f / e); }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-8f) { t = 0; s = Mathf.Clamp01(-c / a); }
            else
            {
                float b = Vector3.Dot(d1, d2), den = a * e - b * b;
                s = den != 0 ? Mathf.Clamp01((b * f - c * e) / den) : 0f; t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Mathf.Clamp01(-c / a); } else if (t > 1) { t = 1; s = Mathf.Clamp01((b - c) / a); }
            }
        }
        c1 = p1 + d1 * s; c2 = p2 + d2 * t;
    }
    public static string StanceInfo = "", HeadSolve = "";                   // for HeroProbe: eye to the sight line, the butt on the shoulder, elbows and wrists
    public static float EyeUp, EyeOffLine = -1, ButtOverShoulder, ElbowOutR, WristL, WristR;
    public static float WristGive = 10f, WristEase; Transform idxR, litR, easedGun;       // how far the firing hand may turn round the grip to spare its wrist (deg), and how far it did this frame
    public static Vector3 PoleTune = new Vector3(1.12f, 0.90f, -0.11f);        // (swept Dec 2026, on the sights: the elbow's angle out and the wrist's sideways break always add to about 60 deg - 25 with 34, 33 with 29. This is the middle: about 29.5 and 31, both under their 32)
     public static float PoleFwd = 0f, LeanTune = 1f;        // the firing elbow's pole (along the wrist's line, down, right) and the stance lean's share - the probe sweeps them
    public static float HoldDrift, HoldDriftMax, MuzzleOff = -1f, MuzzleOffEnd = -1f, AimDist; public static Vector3 AimAtNow; public static string OffWhy = "";
    // the low ready's dip this frame (WeaponController holds the first round for it); a value not set in the last two frames
    // is none - the pose not run must never keep the trigger from working
    static float droopNow; static int droopFrame = -10;
    public static float DroopNow { get => Time.frameCount - droopFrame <= 2 ? droopNow : 0f; private set { droopNow = value; droopFrame = Time.frameCount; } }
    static Vector3 DroopAxis(Vector3 d, Quaternion look) { var a = Vector3.Cross(Vector3.up, d); return a.sqrMagnitude > 1e-4f ? a.normalized : look * Vector3.right; }
    Vector3 muzzleGun; float aimLogD = float.NaN, aimLogV, fireK;
    void Shoulder(float dt)
    {
        Transform gun = null, model = null;
        if (!wcRef) wcRef = GetComponent<WeaponController>();
        // (the one in his hands: a gun carried on his back is active too, and stays a child of his hand)
        var held = wcRef ? wcRef.GunFor(wcRef.current == 3 ? 4 : wcRef.current == 4 ? 3 : wcRef.current) : null;
        for (int i = 0; i < guns.Length; i++) if (guns[i] && guns[i].gameObject.activeInHierarchy && (!held || guns[i] == held)) { gun = guns[i]; model = models[i]; break; }
        if (!handR) handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var handRight = swapped ? handRealR : handR;
        bool on = gun && model && handR && !player.frozen && !player.Swimming && gun.parent == handRight && ScriptW < 0.5f
            // the clip has the arms: reloading, throwing, vaulting, getting down or up, crawling
            && !player.ArmsBusy && !player.Vaulting && player.StanceBusy <= 0 && !(player.prone && player.Speed > 0.15f);
        shoulderW = Mathf.MoveTowards(shoulderW, on ? 1 : 0, dt * 5f);
        if (easedGun) { if (holdSet && easedGun == gun && gun.parent == handRight) { easedGun.localPosition = holdPos; easedGun.localRotation = holdRot; } easedGun = null; }        // (the gun back to its own place in the hand: the wrist's ease below turns the hand under it)
        // Every gun in his hand sits where the rifle's hold puts it, whatever was last done to it (owner, Dec 2026: the M249
        // taken as the second gun pointed 35-45 deg right of the crosshair). Only the gun eased THIS frame was put back above:
        // a gun eased (from the left shoulder, the SVD, the wrist's give) in the frame it was put away kept that pose - BodyGear,
        // after this, took it as the gun's place in the hand, and gave it back so when the gun was drawn again: the hand on the
        // grip where the hold wants it, the gun turned off it by the mirrored hold's difference.
        HoldDrift = 0f;
        if (holdSet && gun && gun.parent == handRight)
        {
            float da = Quaternion.Angle(gun.localRotation, holdRot), dp = Vector3.Distance(gun.localPosition, holdPos);
            if (da > 0.01f || dp > 1e-5f) { HoldDrift = da; HoldDriftMax = Mathf.Max(HoldDriftMax, da); gun.SetLocalPositionAndRotation(holdPos, holdRot); }
        }
        if (!on && InfoWanted) OffWhy = $"gun {(gun ? gun.name : "none")} (held {(held ? held.name : "none")}, found [{string.Join(",", System.Array.ConvertAll(guns, x => x ? x.name + (x.gameObject.activeInHierarchy ? "" : "-off") : "null"))}]), model {(bool)model}, parent {(gun && gun.parent ? gun.parent.name : "-")}, frozen {player.frozen}, script {ScriptW:F2}, arms busy {player.ArmsBusy}, vaulting {player.Vaulting}, stance {player.StanceBusy:F2}";
        if (!on || shoulderW < 0.01f) { LastButtGap = -1; SupportGap = -1; MuzzleOff = -1; DroopNow = 0f; return; }
        if (poseGun != gun)
        {
            // how the rifle sits in the hand (WeaponController measured it once), and where its butt plate is
            poseGun = gun;
            // (every gun is held as the rifle is - WeaponController makes each a copy of the rifle's place in the hand -
            // and that place is read once, from the gun he starts with: a gun just taken off his back is still where
            // BodyGear had it, and read then, the machine gun's butt stood 45 cm off his shoulder)
            if (!holdSet) { holdSet = true; holdPos = gun.localPosition; holdRot = gun.localRotation; }
            gunLocalPos = holdPos; gunLocalRot = holdRot;
            float minZ = 0;
            foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue; var mb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++) minZ = Mathf.Min(minZ, gun.InverseTransformPoint(mf.transform.TransformPoint(new Vector3((c & 1) != 0 ? mb.max.x : mb.min.x, (c & 2) != 0 ? mb.max.y : mb.min.y, (c & 4) != 0 ? mb.max.z : mb.min.z))).z);
            }
            buttZ = minZ + 0.012f;
            var sn = GunFactory.Find(model, "Sight");
            sightGun = sn ? gun.InverseTransformPoint(sn.position) : new Vector3(0, 0.08f, 0.2f);
            var mzn = GunFactory.Find(model, "Muzzle");
            muzzleGun = mzn ? gun.InverseTransformPoint(mzn.position) : new Vector3(0, 0.05f, 0.6f);
        }
        carryT = Mathf.MoveTowards(carryT, player.Sprinting ? 1 : 0, dt / 0.22f);
        aimT = Mathf.MoveTowards(aimT, player.aiming && !player.Sprinting ? 1 : 0, dt / 0.16f);
        float carry = Mathf.SmoothStep(0, 1, carryT), w = Mathf.SmoothStep(0, 1, shoulderW) * SideFade;
        Vector3 gunClipPos = gun.position; Quaternion gunClipRot = gun.rotation;        // (where the clip's right hand has it: from the left shoulder the gun is eased from here)
        float sights = Mathf.SmoothStep(0, 1, aimT) * (1 - carry), ready = w * (1 - carry);
        // firing from the hip he brings the gun up into the shoulder as on the sights, and holds it there a moment after the
        // burst (owner, Dec 2026: "0.0 deg of droop when aiming or firing")
        bool firing = wcRef && !player.Sprinting && (wcRef.fireHeld || Time.time - WeaponController.LastShotTime < 0.5f);
        fireK = Mathf.MoveTowards(fireK, firing ? 1f : 0f, dt / (firing ? 0.08f : 0.35f));
        sights = Mathf.Max(sights, Mathf.SmoothStep(0, 1, fireK) * (1 - carry));
        // Walking forward or back with the rifle in third person he goes as on the owner's picture of the right hold (Dec
        // 2026): the rifle up in the shoulder, the cheek on the stock, the muzzle level - not the low ready of standing.
        // Only the posture: the finger stays off the trigger until he is really on the sights or firing.
        bool walkUpWant = rig && !rig.firstPerson && !player.prone && !player.Sprinting && !player.Swimming && player.Speed > 0.35f;
        walkUp = Mathf.MoveTowards(walkUp, walkUpWant ? 1f : 0f, dt / (walkUpWant ? 0.25f : 0.4f));
        float poseSights = Mathf.Max(sights, Mathf.SmoothStep(0, 1, walkUp) * (1 - carry));
        bool tpsHead = rig && !rig.firstPerson;
        transK = Mathf.SmoothStep(0f, 1f, TransitU * 2f); shGun = gun;       // (0 on a shoulder, 1 half way across)
        Vector3 fwd = transform.forward, right = transform.right * Side, up = Vector3.up;      // (right: towards the firing side)
        // his right eye, in the head's frame: measured once with the head as the clip holds it (upright)
        if (head && !eyeSet)
        {
            eyeSet = true; Transform top = null;
            foreach (var t in head.GetComponentsInChildren<Transform>()) if (t.name.Contains("HeadTop")) { top = t; break; }
            float h = top ? Mathf.Max(0.12f, Vector3.Dot(top.position - head.position, up)) : 0.19f;
            eyeLocal = head.InverseTransformPoint(head.position + up * (h * 0.42f) + fwd * 0.085f + right * 0.032f); eyeFp = eyeLocal; eyeFpLeft = eyeLeftLocal;
            // his own eyes, where they are on his own head (Tools/hero_head.py finds the irises on the mesh, bind pose):
            // the guess above put the eye where the soldier's would be, and his head is not set square on that neck
            foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // (the Meshy hero, Dec 2026: his irises found on a flat front render of his own face, HeroSoldier.glb, and cast
                // onto his mesh - until then his eye was the guess, 2-3 cm off, and the head was laid to the stock for an eye
                // that was not his)
                bool meshy = r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName);
                if (!r.sharedMesh || (!meshy && r.sharedMesh.name != "PlayerBody")) continue;
                int bi = System.Array.IndexOf(r.bones, head); if (bi < 0) continue;
                var bp = r.sharedMesh.bindposes[bi];
                Vector3 e1 = bp.MultiplyPoint3x4(meshy ? MeshyEyeR : new Vector3(0.0032f, 1.6860f, 0.1035f)), e2 = bp.MultiplyPoint3x4(meshy ? MeshyEyeL : new Vector3(-0.0507f, 1.6863f, 0.0750f));
                var mb = r.sharedMesh.bounds;
                bool firstRight = Vector3.Dot(head.TransformVector(e1 - e2), right) > 0;
                var guess = eyeLocal; eyeLocal = firstRight ? e1 : e2; eyeLeftLocal = firstRight ? e2 : e1; eyesMeasured = true; meshyEyes = meshy;
                EyeSource = $"his eyes from his own mesh {r.sharedMesh.name} ({Vector3.Distance(head.TransformPoint(guess), head.TransformPoint(eyeLocal)) * 100f:F1} cm from the guess; mesh bounds {mb.min.ToString("F3")}..{mb.max.ToString("F3")})";
                break;
            }
        }
        // where he is looking (the body may still be turning to it)
        var look = rig ? Quaternion.Euler(rig.pitch, rig.yaw, 0) : transform.rotation;
        // Over the shoulder the gun is aimed at what the crosshair is on, not along the camera's line (owner, Dec 2026, the
        // TPS-aim brief): the camera is a metre behind and half a metre out to the side, so a barrel laid parallel to its line
        // crossed the reticle's line nowhere - 4 deg off at 8 m, 13-17 deg looking down at the ground 4 m off. The point is the
        // one WeaponController sends the round to (the middle of the screen, him left out, never nearer than 3 m); its
        // distance is eased (on the log) so the barrel does not jump at the edge of a building, its direction never is.
        // The low ready is a 2.5 deg dip at most, at full calm; none on the sights or firing (it was 9).
        bool conv = false; Vector3 aimAt = default;
        if (rig && !rig.firstPerson && wcRef && wcRef.TpsAimRay(out var ro, out var rd, out var rdist))
        {
            float ld = Mathf.Log(Mathf.Max(0.5f, rdist));
            aimLogD = float.IsNaN(aimLogD) ? ld : Mathf.SmoothDamp(aimLogD, ld, ref aimLogV, 0.05f, Mathf.Infinity, dt);
            AimDist = Mathf.Exp(aimLogD); aimAt = ro + rd * AimDist; conv = true;
        }
        float droop = Mathf.Lerp(conv ? 2.5f : 9f, 0f, poseSights);       // (first person keeps its own hold)
        if (conv && wcRef.fireHeld) droop = 0f;                            // (on the trigger: on the line at once - the first round waits for it, WeaponController)
        DroopNow = conv ? droop * w : 0f;
        var aimFwd = conv ? (aimAt - (armR.position + look * Vector3.forward * 0.6f)).normalized : look * Vector3.forward;
        var aim = Quaternion.AngleAxis(droop, DroopAxis(aimFwd, look)) * aimFwd;       // low ready when not on the sights
        var carryDir = (up * 0.72f + fwd * 0.66f - right * 0.06f).normalized;        // muzzle up and forward, a touch in towards the centre line
        var dir = Vector3.Slerp(aim, carryDir, carry).normalized;
        var rot = Quaternion.LookRotation(dir, Vector3.Slerp(up, -fwd * 0.6f + up * 0.6f, carry)) * Quaternion.Euler(0, 0, Mathf.Lerp(-4f, -18f, carry) * Side);
        // on the sights the firing shoulder comes up into the stock a little (the collarbone, 6 deg)
        var clavR = anim.GetBoneTransform(swapped ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
        if (clavR) clavR.rotation = Quaternion.AngleAxis((tpsHead ? ClavUp : 9f) * poseSights * w * Side, fwd) * clavR.rotation;
        // the pocket of the right shoulder; for the carry the heel of the stock rides on top of it
        var pocket = armR.position - right * 0.085f + fwd * 0.07f + up * 0.005f;     // inside the shoulder joint, between it and the collarbone (owner, Dec 2026: high and in - the butt 2 cm higher and 1 in, so the sights come to the eye with the head up)
        pocket = Vector3.Lerp(pocket, armR.position - right * 0.05f + fwd * 0.16f - up * 0.07f, carry);    // owner, Dec 2026: the heel of the stock against the front of the shoulder, not up on top of it - the firing hand rides at chin height, not above the head (0.16 forward: at 0.13 the butt sat 4 cm inside the plate carrier)
        var plateLocal = new Vector3(0, 0, buttZ);
        var gunPos = pocket - rot * Vector3.Scale(plateLocal, gun.lossyScale);
        // Cheek weld. On the sights the rear sight is on the line of his right eye; at the ready it is 5 cm under it,
        // so he looks over the sights. The rifle comes up to the eye by no more than the pocket allows (the butt plate
        // flush with the top of the shoulder, 4 cm up, 3 in); the head meets it for the rest - forward and down onto
        // the comb, and over to the right. (Dec 2026: the rifle stayed down at his chest, its sights a hand and a half
        // under his eye, and the head was tilted to the left, away from the stock; brought all the way up to the eye
        // the butt went 10 cm over the shoulder and 16 cm in, onto his breastbone.)
        var gunUp = rot * Vector3.up; var gunRight = rot * Vector3.right;
        var sightW = gunPos + rot * Vector3.Scale(sightGun, gun.lossyScale);
        float under = Mathf.Lerp(0.05f, 0f, poseSights);
        // his face square to where he aims (his head sits turned on the soldier's neck, and the rifle clips turn it more)
        FaceOff = 0;
        // (first person keeps the eye it always had: the Meshy hero's own eyes, Dec 2026, are for third person - the
        // first-person hold and its numbers are not to move)
        bool fpEye = meshyEyes && rig && rig.firstPerson; var eyeL = fpEye ? eyeFp : eyeLocal;
        if (head && eyesMeasured && !fpEye)
        {
            var across = Vector3.ProjectOnPlane(head.TransformVector(eyeLocal - eyeLeftLocal), up) * Side; var want = Vector3.Cross(up, Vector3.ProjectOnPlane(dir, up));
            FaceOff = Vector3.SignedAngle(across, want, up);
            float yw = Mathf.Clamp(FaceOff, -40f, 40f) * w * (1 - carry);
            if (neck) neck.rotation = Quaternion.AngleAxis(yw * 0.4f, up) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(yw * (neck ? 0.6f : 1f), up) * head.rotation;
        }
        var eye = head ? head.TransformPoint(eyeL) : transform.position + up * 1.7f;
        if (head)
        {
            var d0 = Vector3.ProjectOnPlane(eye - sightW, dir);
            float needDown = Mathf.Max(0, Vector3.Dot(d0, gunUp) - under - 0.04f), needRight = Mathf.Max(0, -Vector3.Dot(d0, gunRight * Side) - 0.03f);
            // only on the sights; at the ready the head stays up and looks over them (Dec 2026: 15 deg of roll at the
            // ready, and the head lay on his shoulder as if his neck were broken)
            float a = Mathf.Clamp(Mathf.Atan2(needDown, 0.13f) * Mathf.Rad2Deg, 0, HeadDownMax) * poseSights * w, b = Mathf.Clamp(Mathf.Asin(Mathf.Clamp01(needRight / 0.18f)) * Mathf.Rad2Deg, 0, HeadRollMax) * poseSights * w;
            // in third person the head comes down and over onto the stock whether the sights need it or not (owner, Dec 2026,
            // with the picture of the right hold: "the head bowed at a fine angle to the stock so the cheek is on it") - the
            // rifle then comes up to the eye where the head has put it
            if (tpsHead) { a = Mathf.Max(a, CheekDownDeg * poseSights * w); b = 0f; }      // (the roll for third person is below)
            a *= 1f - transK; b *= 1f - transK;          // (the head comes up off the cheek as the butt leaves the shoulder)
            if (neck) neck.rotation = Quaternion.AngleAxis(a * 0.55f * Side, right) * Quaternion.AngleAxis(-b * 0.5f * Side, fwd) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(a * (neck ? 0.45f : 1f) * Side, right) * Quaternion.AngleAxis(-b * (neck ? 0.5f : 1f) * Side, fwd) * head.rotation;
            // the neck forward with the face kept to the front: the eye comes forward and down to the rear sight
            if (tpsHead && neck)
            {
                float nf = NeckFwd * poseSights * w * (1f - transK);
                neck.rotation = Quaternion.AngleAxis(nf * Side, right) * neck.rotation;
                head.rotation = Quaternion.AngleAxis(-nf * NeckBack * Side, right) * head.rotation;
            }
            var eyeBefore = eye; eye = head.TransformPoint(eyeL);
            HeadDown = a; HeadRoll = b;
            // the head canted over onto the stock, to the right on the right shoulder and to the left on the left (owner,
            // Dec 2026, twice, with the picture of the right hold: the cheek on the stock, the head leaning to it). The 3 deg
            // above did not show and walking back left the eye 10 cm to the side of the sights; the rifle may come only 5 cm
            // across or the butt leaves the shoulder. So in third person the head rolls on the aim's axis - neck and head
            // together, as a man lays his head over - until his aiming eye is over the sights, his eyes' line canted at least
            // 12 deg to the stock as in the picture, never past 18. Which way round takes the eye to the stock is tried on the bones, so both shoulders come out alike.
            NeckOver = 0f;
            if (tpsHead && poseSights * w > 0.001f)
            {
                var ax = dir.normalized;
                var nr0 = neck ? neck.rotation : Quaternion.identity; var hr0 = head.rotation;
                float Lat(float t)                                  // the eye's distance across from the sight line, rolled t deg
                {
                    if (neck) neck.rotation = Quaternion.AngleAxis(t * 0.55f, ax) * nr0;
                    head.rotation = Quaternion.AngleAxis(t * (neck ? 0.45f : 1f), ax) * (neck ? Quaternion.AngleAxis(t * 0.55f, ax) * hr0 : hr0);
                    var dd = Vector3.ProjectOnPlane(head.TransformPoint(eyeLocal) - sightW, ax);
                    return Vector3.Dot(dd, Vector3.Cross(up, ax).normalized);
                }
                // how far his head is canted: the aiming eye below the other, in degrees (0 = level, + = over to the stock)
                float Cant() { if (!eyesMeasured) return 0f; var oe = head.TransformPoint(eyeLeftLocal) - head.TransformPoint(eyeLocal); return Mathf.Asin(Mathf.Clamp(Vector3.Dot(oe, up) / Mathf.Max(1e-4f, oe.magnitude), -1f, 1f)) * Mathf.Rad2Deg; }
                float l0 = Lat(0f), c0 = Cant(), lp = Lat(10f), cp = Cant(), lm = Lat(-10f), cm = Cant();
                float sg = eyesMeasured ? (cp > cm ? 1f : -1f) : (Mathf.Abs(lp) < Mathf.Abs(lm) ? 1f : -1f);
                float per = (l0 - (sg > 0 ? lp : lm)) / 10f, cper = ((sg > 0 ? cp : cm) - c0) / 10f;
                // the eye to the sight line (Newton on the bones), and never less than the cant of the picture, nor past the most
                float th = Mathf.Abs(per) > 1e-5f ? l0 / per : 0f;
                for (int k = 0; k < 4 && Mathf.Abs(per) > 1e-5f; k++)
                {
                    float tt = Mathf.Clamp(th, 0f, 30f), lt = Lat(sg * tt), l2 = Lat(sg * (tt + 1f)), pk = lt - l2;
                    if (Mathf.Abs(pk) < 1e-6f) break;
                    th = tt + lt / pk;
                }
                if (cper > 1e-3f)
                    th = Mathf.Clamp(th, (CheekCantMin - c0) / cper, (CheekCantMax - c0) / cper);
                th = Mathf.Clamp(th, 0f, 30f);
                th *= poseSights * w * (1f - transK);
                Lat(sg * th);
                NeckOver = th; HeadRoll = th; b = th; CantNow = Cant(); CantWas = c0; eye = head.TransformPoint(eyeLocal);
            }
            HeadSolve = $"head down {a:F0} rolled {b:F0} deg for {needDown * 100f:F1} cm down, {needRight * 100f:F1} cm to the right; the eye moved {Vector3.Dot(eye - eyeBefore, gunRight) * 100f:+0.0;-0.0} cm right, {Vector3.Dot(eye - eyeBefore, gunUp) * 100f:+0.0;-0.0} up; the eye {Vector3.Dot(eye - head.position, right) * 100f:+0.0;-0.0} cm right of the head bone; his face was {FaceOff:F0} deg off his aim; {EyeSource}";
        }
        // the rifle up to the eye by at most 7 cm at the ready, 14 on the sights; across towards it only on the sights
        // and by at most 5 cm (Dec 2026: taken all the way across, the butt left the shoulder for his breastbone)
        var toEye = Vector3.ProjectOnPlane(eye - sightW, dir) - gunUp * under;
        var shift = (gunUp * Mathf.Clamp(Vector3.Dot(toEye, gunUp), -0.05f, tpsHead ? Mathf.Lerp(LiftReady, LiftAds, poseSights) : Mathf.Lerp(0.085f, 0.14f, poseSights))
                   + gunRight * (Mathf.Clamp(Vector3.Dot(toEye, gunRight), -0.05f, 0.05f) * poseSights)) * (1 - carry);
        gunPos += shift;
        float pushNow = 0f;
        // the rifle kept out of his own trunk (Dec 2026, the defects log: only fixed limits held it, so turned hard across
        // his body the receiver could pass into the plate carrier): the trunk is a capsule from the hips to the top of the
        // chest, the carrier on it; where the rifle's line from a hand in front of the butt to the muzzle comes inside it,
        // the rifle goes out along the line of his shoulders by the difference, 10 cm at most
        if (spine != null && spine.Length > 0)
        {
            // (the axis through the middle of the chest, a little in front of the spine bones; the rifle's line from a
            //  hand's length past the cheek - from the butt to there it lies on the shoulder and the face by design)
            Vector3 t0 = spine[0].position - up * 0.10f + fwd * 0.06f, t1 = spine[spine.Length - 1].position + up * 0.12f + fwd * 0.06f;
            Vector3 g0 = gunPos + rot * Vector3.Scale(plateLocal, gun.lossyScale) + dir * 0.30f, g1 = g0 + dir * 0.55f;
            SegClosest(t0, t1, g0, g1, out var pt, out var pg);
            float clear = Vector3.Distance(pt, pg) - TrunkRadius;
            if (clear < GunTorsoDeep) GunTorsoAt = $"pitch {(rig ? rig.pitch : 0f):F0} deg, view {Vector3.SignedAngle(fwd, Vector3.ProjectOnPlane(dir, up), up):+0;-0} deg off his chest, sights {sights:F2}, carry {carry:F2}, shoulder {w:F2}, frame {Time.frameCount}";
            GunTorsoDeep = Mathf.Min(GunTorsoDeep, clear);
            if (clear < -0.02f)
            {
                var outw = Vector3.ProjectOnPlane(pg - pt, up); if (outw.sqrMagnitude < 1e-6f) outw = right; outw.Normalize();
                if (Vector3.Dot(outw, right) < 0f) outw = Vector3.ProjectOnPlane(right, dir).normalized;    // out on the firing side, never across
                float push = Mathf.Min(-clear, 0.10f) * w; gunPos += outw * push; GunTorsoPushes++; pushNow = push;
                SegClosest(t0, t1, g0 + outw * push, g1 + outw * push, out pt, out pg); clear = Vector3.Distance(pt, pg) - TrunkRadius;
            }
            GunTorsoClear = Mathf.Min(GunTorsoClear, clear);
        }
        // the way across: the rifle to the middle of the chest and a little down, the cant of the hold taken off, the muzzle
        // on the line all the way; the butt kept clear of the chest and the carrier as it crosses
        TransitClear = -1f;
        if (transK > 0.0005f)
        {
            var n0 = transform.right; gunPos -= n0 * (Vector3.Dot(gunPos - transform.position, n0) * transK);
            gunPos -= up * (TransDrop * Mathf.Sin(transK * Mathf.PI * 0.5f));
            rot = rot * Quaternion.Euler(0, 0, -Mathf.Lerp(-4f, -18f, carry) * Side * transK);
            if (spine != null && spine.Length > 0)
            {
                Vector3 t0 = spine[0].position - up * 0.10f + fwd * 0.06f, t1 = spine[spine.Length - 1].position + up * 0.12f + fwd * 0.06f, seg = t1 - t0;
                // (out from the trunk's axis, level - walking the chest is turned off his feet and straight forward along
                // the feet could leave the butt in it: walking back it went 6.8 cm into the chest)
                var ff = Vector3.ProjectOnPlane(fwd, up).normalized;
                for (int k = 0; k < 4; k++)
                {
                    var bp = gunPos + rot * Vector3.Scale(plateLocal, gun.lossyScale);
                    float s01 = Mathf.Clamp01(Vector3.Dot(bp - t0, seg) / Mathf.Max(1e-6f, seg.sqrMagnitude));
                    var c = t0 + seg * s01;
                    TransitClear = Vector3.Distance(bp, c) - TrunkRadius;
                    if (TransitClear >= TransClear - 0.002f) break;
                    var outw = Vector3.ProjectOnPlane(bp - c, up); outw = outw.sqrMagnitude > 1e-6f ? outw.normalized : ff;
                    if (Vector3.Dot(outw, ff) < 0.2f) outw = (outw + ff).normalized;        // (never back into him)
                    gunPos += outw * (TransClear - TransitClear);
                }
                { var bp = gunPos + rot * Vector3.Scale(plateLocal, gun.lossyScale); float s01 = Mathf.Clamp01(Vector3.Dot(bp - t0, seg) / Mathf.Max(1e-6f, seg.sqrMagnitude)); TransitClear = Vector3.Distance(bp, t0 + seg * s01) - TrunkRadius; }
            }
        }
        if (InfoWanted) ShiftInfo = $"the eye from the sight {Vector3.Dot(toEye, gunUp) * 100f:+0.0;-0.0} cm up {Vector3.Dot(toEye, gunRight) * 100f * Side:+0.0;-0.0} cm to the firing side; the rifle taken {Vector3.Dot(shift, gunUp) * 100f:+0.0;-0.0} up {Vector3.Dot(shift, gunRight) * 100f * Side:+0.0;-0.0} across (limits up {Mathf.Lerp(0.085f, 0.14f, poseSights) * 100f:F1}, across 5.0 x {poseSights:F2}); out of the trunk {pushNow * 100f:F1} cm; pose sights {poseSights:F2}, carry {carry:F2}";
        // The muzzle laid on the aim point last (the shifts above - up to the eye, out of the trunk, across - each moved the gun a
        // few cm, and at 3 m 5 cm is a degree): the gun turned about its butt plate, so the butt stays in the pocket, until the
        // bore from the muzzle runs to the point (dipped by the low ready's 2.5 deg at most). Twice: the muzzle moves as it turns.
        MuzzleOff = -1f;
        if (conv)
        {
            float k = (1f - carry);
            var sc = gun.lossyScale;
            // (solved on the bore line itself: it runs along the gun's forward a few cm off the plate - the turn is about the
            //  plate, and the line from that point on the bore to the aim point is what the bore must lie along. Pointed from the
            //  muzzle instead, a metre out on the lever, it did not settle on a near point: 2 deg off at 4 m, 24 at 3 m below him)
            var off = Vector3.Scale(muzzleGun - plateLocal, sc); off.z = 0f;
            var plateW = gunPos + rot * Vector3.Scale(plateLocal, sc);
            for (int it = 0; it < 4; it++)
            {
                var onBore = plateW + rot * off;
                var want = (aimAt - onBore).normalized; want = Quaternion.AngleAxis(droop, DroopAxis(want, look)) * want;
                var bore = rot * Vector3.forward;
                if (it == 0) MuzzleOff = Vector3.Angle(bore, want);
                rot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(bore, want), k) * rot;
            }
            gunPos = plateW - rot * Vector3.Scale(plateLocal, sc);
        }
        // the right hand goes where it has to be for the rifle to lie like that
        Quaternion handRot; Vector3 handPos;
        if (!swapped) { handRot = rot * Quaternion.Inverse(gunLocalRot); handPos = gunPos - handRot * Vector3.Scale(gunLocalPos, handR.lossyScale); }
        else
        {
            // the left hand where the right one holds the grip, seen in the mirror of the gun's own upright plane
            var rRot = rot * Quaternion.Inverse(gunLocalRot); var rPos = gunPos - rRot * Vector3.Scale(gunLocalPos, handRealR.lossyScale);
            var gx = rot * Vector3.right; var mid = gunPos + rot * Vector3.Scale(sightGun, gun.lossyScale);
            handPos = rPos - 2f * Vector3.Dot(rPos - mid, gx) * gx;
            handRot = rot * Mx(Quaternion.Inverse(gunLocalRot)) * mirC[handRealL];
            gun.SetPositionAndRotation(Vector3.Lerp(gunClipPos, gunPos, w), Quaternion.Slerp(gunClipRot, rot, w)); easedGun = gun;
        }
        // the SVD (owner, Dec 2026): its pistol grip is part of the skeleton stock, 8 cm further back than the AK's under the
        // same hold - the firing hand goes back onto it, its web under the stock's top bar, and the gun stays where it lies
        bool svdHeld = wcRef && wcRef.current == 1 && model;
        bool mgHeld = wcRef && wcRef.current == 3 && model;
        if (svdHeld) handPos += model.TransformVector(SvdHandShift);
        else if (mgHeld)
        {
            var gr = GunFactory.Find(model, "GripR");
            if (gr)
            {
                var gl = model.InverseTransformPoint(gr.position);
                handPos += model.TransformVector(new Vector3(0f, gl.y + 0.04f, gl.z));
            }
        }
        // the fist laid on the gun's own pistol grip (GripSection): where the clip had the hand was another rifle's grip
        Sec gs = default; bool gripped = tpsHead && !svdHeld && w > 0.01f && GripSection(model, out gs);
        if (gripped)
        {
            gun.SetPositionAndRotation(Vector3.Lerp(gunClipPos, gunPos, w), Quaternion.Slerp(gunClipRot, rot, w)); easedGun = gun;
            GripSection(model, out gs);          // (measured on the gun where it lies now)
            GripHand(gs, Vector3.zero, out handPos, out handRot);
        }
        // the firing elbow tucked, down and a little out, not winged up level with the shoulder - and behind the
        // wrist on the line of the hand, so the wrist is not broken to meet the grip
        if (!midR) midR = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        var poleR = right * 0.4f - up * 1.0f - fwd * 0.1f;
        if (midR)
        {
            var hd = (handRot * (Quaternion.Inverse(handR.rotation) * (midR.position - handR.position))).normalized;
            var ew = handPos - hd * Vector3.Distance(handR.position, foreR.position);
            poleR = (ew - armR.position).normalized * PoleTune.x - up * PoleTune.y + right * PoleTune.z + fwd * PoleFwd;        // (further in, the firing wrist broke 35 deg on the stride)        // owner, Dec 2026: both elbows low and in against the ribs, as a boxer guards them - shooting and moving alike (it was 45 deg out)
        }
        // (on the measured grip the elbow hangs under the shoulder, a little out and behind the hand)
        if (gripped) poleR = -up + right * FireElbowOut - fwd * FireElbowBack;
        var hand0R = handR.position;
        TwoBone(armR, foreR, handR, Vector3.Lerp(hand0R, handPos, w), poleR);
        if (gripped)
        {
            // the hand's line turned part of the way to the forearm's about the grip, and the arm laid again: a straight wrist
            GripHand(gs, (handR.position - foreR.position).normalized, out handPos, out handRot);
            TwoBone(armR, foreR, handR, Vector3.Lerp(hand0R, handPos, w), poleR);
        }
        handR.rotation = Quaternion.Slerp(handR.rotation, handRot, w);
        if (swapped) { if (!PoseMirrored) MirrorFingers(w); gun.SetPositionAndRotation(Vector3.Lerp(gunClipPos, gunPos, w), Quaternion.Slerp(gunClipRot, rot, w)); }
        else if (svdHeld || mgHeld || conv) { gun.SetPositionAndRotation(Vector3.Lerp(gunClipPos, gunPos, w), Quaternion.Slerp(gunClipRot, rot, w)); easedGun = gun; }      // (the gun is the hand's child; over the shoulder it is set on the aim point where it was laid, not where the arm's reach left the hand - looking down the arm fell 2-4 deg short)
        // The firing hand gives a little round the grip (Dec 2026, measured with the probe alone driving him: at the ready his
        // firing wrist stood 32 deg sideways and on the way to the sights 34, a wrist gives 20-30; tucking the elbow further
        // only moved the break into the elbow's angle - the two always add to about 60). The hand itself turns in the plane of
        // its palm, about the middle of the palm where it holds the grip, by what the wrist has over 26 deg and at most 6: the
        // fist stays on the grip, the wrist moves under a centimetre, and the arm is laid again to the new wrist.
        WristEase = 0;
        if (WristGive > 0 && !gripped && midR && w > 0.5f)
        {
            if (!idxR) idxR = anim.GetBoneTransform(HumanBodyBones.RightIndexProximal); if (!litR) litR = anim.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            if (idxR && litR)
            {
                var hd2 = (midR.position - handR.position).normalized; var pn2 = Vector3.Cross(hd2, (idxR.position - litR.position).normalized).normalized;
                var fp2 = Vector3.ProjectOnPlane((handR.position - foreR.position).normalized, pn2); float side2 = Vector3.Angle(fp2, hd2);
                float give = Mathf.Clamp(side2 - 20f, 0f, WristGive) * Mathf.InverseLerp(0.5f, 1f, w);
                if (give > 0.05f)
                {
                    var q = Quaternion.AngleAxis(give, Vector3.Cross(hd2, fp2).normalized); var palm = (handR.position + midR.position) * 0.5f;
                    var rot2 = q * handR.rotation; var pos2 = palm + q * (handR.position - palm);
                    var gp0 = gun.position; var gr0 = gun.rotation;
                    TwoBone(armR, foreR, handR, pos2, poleR); handR.rotation = rot2; WristEase = give;
                    gun.SetPositionAndRotation(gp0, gr0); easedGun = gun;        // (the gun is the hand's child: it stays on the line of his eye, the hand turns round its grip)
                }
            }
        }
        TwistR = SpreadTwist(foreR, handR);
        LastButtGap = Vector3.Distance(gun.TransformPoint(plateLocal), pocket + shift);
        // support hand under the handguard (free on the run)
        ikW = Mathf.MoveTowards(ikW, player.Sprinting ? 0 : 1, dt * 5f); GripInfo = "";
        if (ikW > 0.01f) Support(model, Mathf.SmoothStep(0, 1, ikW) * w, right, up, fwd);
        else SupportGap = -1;
        if (swapped) gun.SetPositionAndRotation(Vector3.Lerp(gunClipPos, gunPos, w), Quaternion.Slerp(gunClipRot, rot, w));        // (the right hand, its parent, has gone to the handguard)
        if (gripped) GripFingers(gs, model, w);
        TriggerFinger(gun, w, sights * (1f - transK), dt);
        if (svdHeld) SvdThumb(model, w);
        Stance(gun, plateLocal, eye, right, up, fwd, shift);
        if (conv) { var mzEnd = gun.TransformPoint(muzzleGun); MuzzleOffEnd = Vector3.Angle(gun.forward, aimAt - mzEnd); AimAtNow = aimAt; }
    }

    // ---------- the fist on the pistol grip (third person) ----------
    // (owner, 16 Dec 2026, close up: "his thumb either goes through the stock or stands outside the grip, so the grip is not
    // held". The man's fingers were the motion capture's, closed on another rifle's grip, and the hand sat where that grip was.
    // The first person has had it right since 15 Dec: the fist laid round the grip's own measured section - ViewModel.Firing and
    // WrapFingers. The same here, on the man himself: the knuckle of the middle finger under the trigger guard on the firing
    // side, three fingers round the front and up the far side, the thumb round the back and down the far side over the middle
    // finger, the index finger straight along the frame or with its pad on the trigger.)
    float gripSide = 1f;
    struct Sec { public Vector3 c, ga, gd, rs, knuckle, thumbJoint, thumbTip, trigger; public float ax, ey; }
    HandAnatomy anR, anL; public static string FistInfo = ""; public static float ThumbOff = -1f, ThumbIn = -1f;
    const float FingerHalf = 0.0078f;
    bool GripSection(Transform model, out Sec g, float side = 0f)
    {
        g = default; if (side == 0f) side = gripSide = Side; if (!wcRef) return false; int cur = wcRef.current;
        if (cur != 0 && cur != 3) return false;
        Vector3 f, u, rs = model.right * side, gc, trig; float rk, hx, hy, kn, th; f = model.forward; u = model.up;
        if (cur == 3)
        {
            var gr = GunFactory.GpmgInfo(HeroRoster.MachineGun).GripRV; rk = 12.8f; hx = 0.030f; hy = 0.017f; gc = new Vector3(0f, gr.y + 0.014f, gr.z - 0.008f); kn = 0.026f; th = kn + ThumbUp;
            trig = new Vector3(0f, gr.y + 0.050f, gr.z + 0.060f);
        }
        else
        {
            if (!GunFactory.RealAK) return false;
            bool ars = GunFactory.Ak74; var m = ars ? GunFactory.AkInfo(GunFactory.Rifle) : null;
            rk = ars ? m.GripRake : 24f; hx = ars ? m.GripHalfDepth : 0.019f; hy = ars ? m.GripHalfWidth : 0.012f; gc = new Vector3(0f, -0.060f, ars ? m.GripZ : 0f); kn = FistUp; th = kn + ThumbUp;
            trig = new Vector3(0f, 0.006f, 0.070f);
        }
        float c = Mathf.Cos(rk * Mathf.Deg2Rad), s = Mathf.Sin(rk * Mathf.Deg2Rad);
        g.rs = rs; g.ga = u * c + f * s; g.gd = f * c - u * s; g.c = model.TransformPoint(gc); g.ax = hx + FingerHalf; g.ey = hy + FingerHalf;
        g.knuckle = g.c + g.ga * kn + rs * (hy + 0.0090f) + g.gd * FistFwd;
        // (worked out on his own hand's bones, 16 Dec 2026: the thumb's last joint at the BACK corner of the far side - put level with
        // the middle of the grip it was out of the thumb's reach, and the thumb went at it straight through the wood)
        g.thumbJoint = g.c + g.ga * th - rs * (hy + 0.0090f) - g.gd * (hx - 0.002f);
        g.thumbTip = g.thumbJoint + g.gd * 0.026f - g.ga * 0.010f;
        g.trigger = model.TransformPoint(trig);
        return true;
    }
    // where the hand has to be for the knuckle of its middle finger to lie at its place, its line turned towards the forearm's
    void GripHand(Sec g, Vector3 fore, out Vector3 pos, out Quaternion rot)
    {
        if (!midR) midR = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        if (!idxR) idxR = anim.GetBoneTransform(HumanBodyBones.RightIndexProximal); if (!litR) litR = anim.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        // the hand's line: square to the grip, tipped up the grip part of the way to the forearm that rises to it, and the web of
        // the hand kept right behind the grip (its yaw follows the forearm only a little): so the thumb comes round the back
        float tip = 0f, yaw = FistYaw;
        if (fore.sqrMagnitude > 0.5f)
        {
            float fd = Vector3.Dot(fore, g.gd), fa = Vector3.Dot(fore, g.ga), fr = -Vector3.Dot(fore, g.rs);
            tip = Mathf.Clamp(Mathf.Atan2(fa, Mathf.Max(0.05f, fd)) * Mathf.Rad2Deg * FireAlign, -10f, FistTipMax);
            yaw += Mathf.Clamp(Mathf.Asin(Mathf.Clamp(fr, -1f, 1f)) * Mathf.Rad2Deg * FistYawArm, -8f, 10f);
        }
        tip *= Mathf.Deg2Rad; yaw *= Mathf.Deg2Rad;
        var mc = ((g.gd * Mathf.Cos(tip) + g.ga * Mathf.Sin(tip)) * Mathf.Cos(yaw) - g.rs * Mathf.Sin(yaw)).normalized;
        var inv = Quaternion.Inverse(handR.rotation); Vector3 toMid = inv * (midR.position - handR.position), ax = inv * (idxR.position - litR.position);
        rot = Quaternion.LookRotation(mc, Vector3.ProjectOnPlane(g.ga, mc)) * Quaternion.Inverse(Quaternion.LookRotation(toMid, Vector3.ProjectOnPlane(ax, toMid)));
        pos = g.knuckle - rot * toMid;
    }
    HandAnatomy Anat(bool leftHand)
    {
        if (leftHand) { if (anL == null) anL = HandAnatomy.Of(anim, true); return anL; }
        if (anR == null) anR = HandAnatomy.Of(anim, false); return anR;
    }
    static void AimBone(Transform b, Vector3 from, Vector3 to) { if (from.sqrMagnitude > 1e-9f && to.sqrMagnitude > 1e-9f) b.rotation = Quaternion.FromToRotation(from, to) * b.rotation; }
    static Vector3 TipOf(Transform[] f) => f[2].childCount > 0 ? f[2].GetChild(0).position : f[2].position + (f[2].position - f[1].position) * 0.9f;
    readonly Quaternion[] keepF = new Quaternion[3];
    // the fingers first..little laid round an oval, bone after bone: centre line 'line' through c, the section's two half
    // axes ax along ex and ey along eyd (the finger's half thickness in them), each finger in its own plane square to 'a'
    void WrapRound(HandAnatomy an, int first, Vector3 c, Vector3 line, Vector3 a, Vector3 ex, Vector3 eyd, float ax, float ey, float stop, Vector3 palmOut, Vector3 aF, float w)
    {
        for (int i = first; i < 4; i++)
        {
            var f = an.f[i]; for (int j = 0; j < 3; j++) keepF[j] = f[j].localRotation;
            an.Finger(i, 0f, 0f, 0f);
            Vector3 M = f[0].position; float la = Vector3.Dot(line, a); var cp = c + line * (Vector3.Dot(M - c, a) / (Mathf.Abs(la) > 0.05f ? la : 1f));
            Vector3 P(float t) => cp + ex * (Mathf.Cos(t) * ax) + eyd * (Mathf.Sin(t) * ey);
            var v = M - cp; float t0 = Mathf.Atan2(Vector3.Dot(v, eyd) / ey, Vector3.Dot(v, ex) / ax);
            float sgn = Vector3.Dot(P(t0 + 0.2f) - P(t0 - 0.2f), aF + palmOut) >= 0f ? 1f : -1f, lim = t0 + sgn * stop;
            float Walk(Vector3 from, float t, float len)
            {
                float l2 = len * len;
                for (int s = 0; s < 100; s++)
                {
                    float tn = t + sgn * 0.05f; if ((tn - lim) * sgn > 0f) return lim;
                    if ((P(tn) - from).sqrMagnitude >= l2)
                    {
                        float lo = t, hi = tn; for (int b = 0; b < 4; b++) { float mid = (lo + hi) * 0.5f; if ((P(mid) - from).sqrMagnitude >= l2) hi = mid; else lo = mid; }
                        return hi;
                    }
                    t = tn;
                }
                return t;
            }
            float t1 = Walk(M, t0, Vector3.Distance(M, f[1].position)), t2 = Walk(P(t1), t1, Vector3.Distance(f[1].position, f[2].position)), t3 = Walk(P(t2), t2, Vector3.Distance(f[2].position, TipOf(f)));
            AimBone(f[0], f[1].position - f[0].position, P(t1) - f[0].position);
            AimBone(f[1], f[2].position - f[1].position, P(t2) - f[1].position);
            AimBone(f[2], TipOf(f) - f[2].position, P(t3) - f[2].position);
            an.ClampFinger(i);
            if (w < 0.999f) for (int j = 0; j < 3; j++) f[j].localRotation = Quaternion.Slerp(keepF[j], f[j].localRotation, w);
        }
    }
    // the thumb: its last joint to its place (no further than it reaches), bent the way a thumb bends, its tip on along the line
    void LayThumb(HandAnatomy an, Vector3 joint, Vector3 tip, float w)
    {
        var t = an.f[4]; for (int j = 0; j < 3; j++) keepF[j] = t[j].localRotation;
        an.Finger(4, 0f, 0f, 0f);
        var dors = -Vector3.Cross(an.Hinge(4, 1), (t[2].position - t[1].position).normalized); var tipWas = tip - joint;
        float reach = (Vector3.Distance(t[0].position, t[1].position) + Vector3.Distance(t[1].position, t[2].position)) * 0.97f; var tj = joint - t[0].position;
        if (tj.magnitude > reach) joint = t[0].position + tj.normalized * reach;
        TwoBone(t[0], t[1], t[2], joint, dors);
        AimBone(t[2], TipOf(t) - t[2].position, joint + tipWas - t[2].position);
        if (w < 0.999f) for (int j = 0; j < 3; j++) t[j].localRotation = Quaternion.Slerp(keepF[j], t[j].localRotation, w);
    }
    readonly Vector3[] trigBend = { new Vector3(5f, 35f, 0f), new Vector3(5f, 35f, 0f) }; int trigSolved; static readonly float[] TrigSteps = { -6f, 6f, -1.5f, 1.5f, -0.3f, 0.3f };
    void GripFingers(Sec g, Transform model, float w)
    {
        var an = Anat(swapped); if (an == null || !midR || !idxR || !litR) return;
        // (the gun as it is laid now)
        if (!GripSection(model, out g)) return;
        Vector3 aF = (midR.position - handR.position).normalized, palm = Vector3.Cross(aF, (idxR.position - litR.position).normalized).normalized * Side;
        WrapRound(an, 1, g.c, g.ga, g.ga, g.gd, Vector3.Cross(g.ga, g.gd), g.ax, g.ey, 4.1f, palm, aF, w);
        LayThumb(an, g.thumbJoint, g.thumbTip, w);
        // the index finger's pad on the trigger (TriggerFinger lays it straight along the frame over this until he fires)
        an.indexLean = IndexLean; if (swapped) { IndexLeanL = IndexLean; IndexLeanR = 12f; } else { IndexLeanR = IndexLean; IndexLeanL = 12f; }
        var ix = an.f[0]; for (int j = 0; j < 3; j++) keepF[j] = ix[j].localRotation;
        an.Finger(0, 0f, 0f, 0f);
        // (16 Dec 2026, seen close up: solved as a free two-bone arm it folded UP beside the receiver, 99 deg at the middle joint.
        //  A finger bends only about its own hinges: its knuckle, its middle joint - the last one with it - and a little lean are
        //  stepped towards the pad on the trigger's face, from where they stood the frame before, so it never jumps)
        float Miss(Vector3 q)
        {
            an.Finger(0, q.x, q.y, q.y * 0.55f);
            if (Mathf.Abs(q.z) > 0.01f) ix[0].rotation = Quaternion.AngleAxis(q.z, Vector3.Cross(an.Hinge(0, 0), (ix[1].position - ix[0].position).normalized)) * ix[0].rotation;
            var pad = Vector3.Lerp(ix[2].position, TipOf(ix), 0.6f); return (pad - g.trigger - model.forward * 0.009f).sqrMagnitude + 1e-9f * (q.x * q.x * 0.2f + q.z * q.z);
        }
        ref var sol = ref trigBend[swapped ? 1 : 0]; float best = Miss(sol); int rounds = trigSolved < 40 ? 8 : 1; trigSolved++;
        for (int n = 0; n < rounds; n++)
            for (int ax = 0; ax < 3; ax++)
                foreach (float st in TrigSteps)
                {
                    var q = sol; q[ax] += st; q.x = Mathf.Clamp(q.x, -5f, 60f); q.y = Mathf.Clamp(q.y, 4f, 88f); q.z = Mathf.Clamp(q.z, 1f - IndexLean, IndexLean - 1f);
                    float m = Miss(q); if (m < best) { best = m; sol = q; }
                }
        Miss(sol);
        if (w < 0.999f) for (int j = 0; j < 3; j++) ix[j].localRotation = Quaternion.Slerp(keepF[j], ix[j].localRotation, w);
    }
    /// <summary>For the probe, after everything: the firing thumb on the grip - its last joint off its place, how deep its joints and tip are in the grip's section (mm, under 0 clear), and where they stand in the gun's space.</summary>
    public string FistCheck()
    {
        Transform model = null; for (int i = 0; i < guns.Length; i++) if (guns[i] && guns[i].gameObject.activeInHierarchy && guns[i] == shGun) model = models[i];
        if (!model || !GripSection(model, out var g, gripSide)) return "no measured grip";
        var an = Anat(gripSide < 0f); if (an == null) return "no hand"; var sb = new System.Text.StringBuilder(); string[] nm = { "index", "middle", "ring", "little", "thumb" };
        float Off(Vector3 p) { var v = p - g.c; v -= g.ga * Vector3.Dot(v, g.ga); float x = Vector3.Dot(v, g.gd) / (g.ax - FingerHalf), y = Vector3.Dot(v, g.rs) / (g.ey - FingerHalf), e = Mathf.Sqrt(x * x + y * y); return e < 1e-3f ? -99f : v.magnitude * (1f - 1f / e) * 1000f; }
        ThumbOff = Vector3.Distance(an.f[4][2].position, g.thumbJoint) * 1000f; sb.Append($"thumb joint {ThumbOff:F0} mm from its place; centre lines off the grip's skin (mm, ~8 is touching):");
        for (int i = 1; i < 5; i++) sb.Append($" {nm[i]} {Off(an.f[i][1].position):F0}/{Off(an.f[i][2].position):F0}/{Off(TipOf(an.f[i])):F0}");
        { var t = an.f[4]; sb.Append($"; along the thumb {Off((t[0].position + t[1].position) * 0.5f):F0}/{Off(t[1].position):F0}/{Off((t[1].position + t[2].position) * 0.5f):F0}/{Off(t[2].position):F0}/{Off((t[2].position + TipOf(t)) * 0.5f):F0}"); for (int j = 0; j < 3; j++) { var tp = model.InverseTransformPoint(t[j].position) * 1000f; sb.Append($" ({tp.x * gripSide:F0},{tp.y:F0},{tp.z:F0})"); } }
        var mm = model.InverseTransformPoint(TipOf(an.f[4])) * 1000f; sb.Append($"; thumb tip at ({mm.x * gripSide:F0}, {mm.y:F0}, {mm.z:F0}) in the gun; knuckle {Vector3.Distance(an.f[1][0].position, g.knuckle) * 1000f:F0} mm off; index pad {Vector3.Distance(TipOf(an.f[0]), g.trigger) * 1000f:F0} mm from the trigger, off it {model.InverseTransformVector(Vector3.Lerp(an.f[0][2].position, TipOf(an.f[0]), 0.6f) - g.trigger) * 1000f:F0}, knuckle {model.InverseTransformPoint(an.f[0][0].position) * 1000f:F0}; {an.Check(out _, out _, out _)}");
        return sb.ToString();
    }

    // The SVD's thumbhole (owner, Dec 2026, the third-person brief): the firing thumb does not lie along the receiver - it
    // goes from the right of the grip through the opening behind it, under the stock's top bar, and comes out on the left
    // side of the stock, so the hand closes round the grip's back as a fist (from the left shoulder, mirrored).
    public static Vector3 SvdHandShift = new Vector3(0f, 0.004f, -0.080f), SvdHoleIn = new Vector3(0.016f, -0.008f, -0.148f), SvdHoleOut = new Vector3(-0.030f, -0.012f, -0.152f);
    public static string GripInfo = "", ShiftInfo = ""; public static bool InfoWanted;       // (the grip's numbers are written only for a probe that asks: a string a frame is garbage for the collector)
    void SvdThumb(Transform model, float w)
    {
        if (fingR == null) fingR = Fingers(!swapped ? false : true);
        var th = fingR[4]; if (!th[0] || !th[1] || !th[2]) return;
        Vector3 S(Vector3 p) => model.TransformPoint(new Vector3(p.x * Side, p.y, p.z));
        Vector3 inP = S(SvdHoleIn), outP = S(SvdHoleOut);
        th[0].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(th[1].position - th[0].position, inP - th[0].position), w) * th[0].rotation;
        th[1].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(th[2].position - th[1].position, outP - th[1].position), w) * th[1].rotation;
        if (!InfoWanted) return;
        var tip = th[2].position + (th[2].position - th[1].position) * 0.8f;
        Vector3 L(Vector3 p) { var q = model.InverseTransformPoint(p); q.x *= Side; return q; }
        var web = (fingR[0][0].position + th[0].position) * 0.5f;
        var ik = model.InverseTransformPoint(fingR[0][0].position); ik.x *= Side; var it = fingR[0][2] ? model.InverseTransformPoint(fingR[0][2].position) : Vector3.zero; it.x *= Side;
        GripInfo = $"SVD thumbhole: index knuckle {ik.ToString("F3")}, its last joint {it.ToString("F3")} (the trigger at z -0.030 y -0.015); web at {L(web).ToString("F3")}, thumb base {L(th[0].position).ToString("F3")}, joint {L(th[1].position).ToString("F3")}, tip {L(tip).ToString("F3")} (the opening z -0.137..-0.258, y -0.040..+0.012; the top bar y +0.012..+0.033; the grip's back z -0.137)";
    }

    // Trigger discipline (owner, Dec 2026, the third-person brief): the firing index lies straight along the frame, over the
    // trigger guard, until he is on the sights or firing; then it goes in to the trigger (the clip's own curl)
    Transform[] idxRB; float fingerOff;
    public static float FingerOffNow;
    void TriggerFinger(Transform gun, float w, float sights, float dt)
    {
        if (idxRB == null) idxRB = new[] { anim.GetBoneTransform(HumanBodyBones.RightIndexProximal), anim.GetBoneTransform(HumanBodyBones.RightIndexIntermediate), anim.GetBoneTransform(HumanBodyBones.RightIndexDistal) };
        var idx = idxRB;      // (the firing hand's: swapped with the left one's from the left shoulder, SwapSides)
        if (!idx[0] || !idx[1] || !idx[2]) return;
        // (owner, 14 Dec 2026: out of the guard on the sights too, until the moment he fires; back out 0.45 s after the last shot)
        bool firing = wcRef && (wcRef.fireHeld || Time.time - WeaponController.LastShotTime < 0.45f);
        fingerOff = Mathf.MoveTowards(fingerOff, firing ? 0f : 1f, dt / 0.08f);
        float k = Mathf.SmoothStep(0, 1, fingerOff) * w; FingerOffNow = k;
        if (k < 0.01f) return;
        var along = gun.forward;
        for (int j = 0; j < 2; j++)
        {
            var cur = idx[j + 1].position - idx[j].position;
            idx[j].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, along), k) * idx[j].rotation;
        }
    }

    // how far the elbow stands out sideways from the shoulder joint above it (0: straight under it, against the ribs)
    float ElbowGap(Transform arm, Transform fore, Vector3 outward) => Vector3.Dot(fore.position - arm.position, outward);
    // for the probe: what the eye sees along, where the butt is on the shoulder, the elbows and the wrists
    void Stance(Transform gun, Vector3 plateLocal, Vector3 eyeWas, Vector3 right, Vector3 up, Vector3 fwd, Vector3 shift)
    {
        var eye = head ? head.TransformPoint(eyeLocal) : eyeWas;
        var s = gun.TransformPoint(sightGun); var d = Vector3.ProjectOnPlane(eye - s, gun.forward);
        EyeOffLine = d.magnitude; EyeUp = Vector3.Dot(d, gun.up);
        var butt = gun.TransformPoint(plateLocal) - armR.position;
        ButtOverShoulder = Vector3.Dot(butt, up);
        float Bend(Transform a, Transform b, Transform c) => Vector3.Angle(b.position - a.position, c.position - b.position);
        // the wrist: sideways in the plane of the palm (it gives 20-30 deg) and bent up or down (60-70)
        string Wrist(Transform fore, Transform hand, Transform m, Transform i, Transform l, out float side)
        {
            side = -1;
            if (!m || !i || !l) return "?";
            var hd = (m.position - hand.position).normalized; var pn = Vector3.Cross(hd, (i.position - l.position).normalized).normalized;
            var f = (hand.position - fore.position).normalized; var fp = Vector3.ProjectOnPlane(f, pn);
            side = Vector3.Angle(fp, hd); return $"{side:F0} sideways {Vector3.Angle(f, fp):F0} bent";
        }
        // (from the left shoulder the sides are swapped: L is the support hand, R the firing hand, whichever they are)
        string wl = Wrist(foreL, handL, midL ? midL : anim.GetBoneTransform(HumanBodyBones.LeftMiddleProximal), idxL ? idxL : anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal), litL ? litL : anim.GetBoneTransform(HumanBodyBones.LeftLittleProximal), out WristL);
        string wr = Wrist(foreR, handR, midR ? midR : anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal), idxR ? idxR : anim.GetBoneTransform(HumanBodyBones.RightIndexProximal), litR ? litR : anim.GetBoneTransform(HumanBodyBones.RightLittleProximal), out WristR);
        var eR = foreR.position - armR.position; ElbowOutR = Mathf.Atan2(Vector3.Dot(eR, right), -Vector3.Dot(eR, up)) * Mathf.Rad2Deg;
        var eL = foreL.position - armL.position; ElbowUnderL = -Vector3.Dot(eL, up); ElbowOutL = Mathf.Atan2(-Vector3.Dot(eL, right), -Vector3.Dot(eL, up)) * Mathf.Rad2Deg;
        StanceInfo = $"eye off the sight line {EyeOffLine * 100f:F1} cm ({Vector3.Dot(d, gun.up) * 100f:+0.0;-0.0} up, {Vector3.Dot(d, gun.right) * 100f:+0.0;-0.0} right), the rifle lifted {Vector3.Dot(shift, up) * 100f:F1} cm and {Vector3.Dot(shift, -right) * 100f:F1} cm in; " +
            $"butt plate from the shoulder joint {ButtOverShoulder * 100f:+0.0;-0.0} up {Vector3.Dot(butt, right) * 100f:+0.0;-0.0} right {Vector3.Dot(butt, fwd) * 100f:+0.0;-0.0} fwd; " +
            $"elbows bent L {Bend(armL, foreL, handL):F0} R {Bend(armR, foreR, handR):F0} deg, firing elbow {ElbowOutR:F0} deg out from straight down, support elbow {-Vector3.Dot(eL, up) * 100f:F0} cm under the shoulder and {ElbowOutL:F0} deg out, elbows off the ribs L {ElbowGap(armL, foreL, -right) * 100f:F0} R {ElbowGap(armR, foreR, right) * 100f:F0} cm, forearm turn found L {TwistL:F0} R {TwistR:F0} deg; wrists L {wl}, R {wr} deg; eyes {player.Twist:F0} deg off the feet; {HeadSolve}";
    }

    // The support hand ON the handguard, not beside it (Dec 2026: the wrist was put near GripL and the hand left as
    // the mocap had it, open, the palm turned away and the fingers in the air). The handguard is measured once per
    // gun from its own mesh at GripL - its middle and how wide and deep it is - and the hand is laid on it the way
    // it is taught: palm against the lower left of the handguard, fingers under it and round its right side, the
    // thumb along the left side pointing at the target, the wrist behind and below, the elbow down.
    Transform hgModel; Vector3 hgC, hgR; Transform[][] fingL; Transform midL, idxL, litL;
    public static float SupportGap { get; private set; } = -1;
    public static string SupportInfo = ""; int hgHits;     // palm to handguard, cm-checked by HeroProbe
    static readonly float[][] Wrap = { new[] { 38f, 88f }, new[] { 44f, 100f }, new[] { 48f, 108f }, new[] { 52f, 112f } };    // index..little: proximal, intermediate (degrees from the back of the hand)
    bool vfgTooFar;
    void Support(Transform model, float k, Vector3 right, Vector3 up, Vector3 fwd)
    {
        if (hgModel != model) MeasureHandguard(model);
        if (fingL == null)
        {
            midL = anim.GetBoneTransform(HumanBodyBones.LeftMiddleProximal); idxL = anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal); litL = anim.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
            HumanBodyBones[][] ids = { new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal }, new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
                new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal }, new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
                new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal } };
            fingL = new Transform[5][]; for (int i = 0; i < 5; i++) { fingL[i] = new Transform[3]; for (int j = 0; j < 3; j++) fingL[i][j] = anim.GetBoneTransform(ids[i][j]); }
        }
        // where the palm goes: on the lower left of the handguard, facing up and in
        Vector3 n = model.TransformDirection(new Vector3(0.30f * Side, 0.954f, 0)).normalized;                 // palm normal, towards the gun
        Vector3 contact = model.TransformPoint(hgC + new Vector3(-hgR.x * 0.30f * Side, -hgR.y * 0.954f, 0)) - n * 0.006f;      // owner, Dec 2026: the palm UNDER the handguard, so the elbow can hang below it against the ribs (on its lower left the forearm had to come down at it from shoulder height)
        Vector3 across = model.TransformDirection(new Vector3(0.954f * Side, -0.30f, 0)).normalized;           // round under the handguard
        bool tps = rig && !rig.firstPerson; float crossK = tps ? SupCross : 0.40f;
        Vector3 aF = Vector3.ProjectOnPlane(across * crossK + model.forward * Mathf.Sqrt(1f - crossK * crossK), n).normalized;    // the fingers, angled forward (Dec 2026: at 30 deg the wrist was broken 50 deg to meet the forearm)
        // the G36's vertical foregrip, held HIGH (owner, Dec 2026, the third-person brief): the palm on its near side right up
        // under the handguard, the index against the handguard's underside, the fingers round its front, the thumb laid
        // forward along the handguard's side above the index - not on the magazine well behind it
        bool onVfg = vfg; var n0 = n; var contact0 = contact; var across0 = across; var aF0 = aF;
        if (onVfg)
        {
            n = model.TransformDirection(new Vector3(0.71f * Side, 0f, 0.71f)).normalized;                       // into the grip, from its near side and behind
            contact = model.TransformPoint(new Vector3(vfgC.x - vfgHalfX * 0.71f * Side, vfgTop - 0.030f, vfgC.z - vfgHalfZ * 0.71f)) - n * 0.004f;
            across = model.TransformDirection(new Vector3(0f, 0f, 1f));                                           // round its front
            aF = Vector3.ProjectOnPlane(model.forward * 0.90f - model.up * 0.25f, n).normalized;                  // the fingers forward, a little down: the fist across the grip
        }
        if (!midL || !idxL || !litL) { TwoBone(armL, foreL, handL, Vector3.Lerp(handL.position, contact - n * 0.03f, k), -right * 0.55f - up - fwd * 0.2f); return; }
        float palmLen = Vector3.Distance(midL.position, handL.position);
        float reach = (Vector3.Distance(foreL.position, armL.position) + Vector3.Distance(handL.position, foreL.position)) * 0.985f;
        // 1) the wrist where the palm then lies on the contact point; the elbow down and a little out
        var wrist = contact - aF * palmLen * 0.62f - n * 0.018f;
        // out of reach: the support shoulder comes forward (the collarbone, up to 14 deg), then the hand takes the
        // handguard further back, up to 9 cm, towards the receiver - never the arm locked straight
        var clav = anim.GetBoneTransform(swapped ? HumanBodyBones.RightShoulder : HumanBodyBones.LeftShoulder);
        if (clav && Vector3.Distance(armL.position, wrist) > reach)
        {
            var c2a = armL.position - clav.position; var ax2 = Vector3.Cross(c2a, fwd).normalized;
            float need = Vector3.Distance(armL.position, wrist) - reach, ang = Mathf.Min(onVfg ? 40f : tps ? SupClav : 18f, need / Mathf.Max(0.05f, c2a.magnitude) * Mathf.Rad2Deg);
            clav.rotation = Quaternion.AngleAxis(ang * k, ax2) * clav.rotation;
        }
        // The G36's foregrip past his reach even with the shoulder forward (owner, Dec 2026, the TPS-aim brief: on the sights 30 deg
        // down and 25 up the hand hung 4-6 cm short of it - 0.52 m from the shoulder for an arm of 0.48): the hand goes back off
        // the foregrip onto the handguard behind it, as a man does when the grip is too far out, and slides back along it as on
        // the rifles; it takes the foregrip again once it is a centimetre inside his reach (not flickering between the two).
        if (onVfg)
        {
            float over = Vector3.Distance(armL.position, wrist) - reach;
            vfgTooFar = over > (vfgTooFar ? -0.01f : 0.004f);
            if (vfgTooFar) { onVfg = false; n = n0; contact = contact0; across = across0; aF = aF0; wrist = contact - aF * palmLen * 0.62f - n * 0.018f; }
        }
        // and the elbow is given a bend: the hand slides back along the handguard (up to 9 cm) until the arm is no more
        // than 9/10 of its reach - not locked out straight at shoulder height (Dec 2026)
        float slid = 0f;
        for (int step = 1; !onVfg && step <= (heavyT > 0.5f ? 30 : 25) && Vector3.Distance(armL.position, wrist) > reach * (tps ? SupReach : 0.86f); step++)       // (the machine gun's handguard is further out than his arm: the hand comes back under the receiver, ahead of the box, as far as 22 cm)
        {
            contact -= model.forward * 0.01f; wrist -= model.forward * 0.01f; slid += 0.01f;
        }
        // the elbow down and behind the wrist on the line of the hand, so the forearm runs straight on into it
        float l2 = Vector3.Distance(handL.position, foreL.position);
        var elbowWant = wrist - aF * l2;
        var hand0 = handL.position;
        TwoBone(armL, foreL, handL, Vector3.Lerp(hand0, wrist, k), (elbowWant - armL.position).normalized * 0.5f - up * 1.0f + right * (tps ? SupElbowIn : 0f));     // (the support elbow under the rifle and in, not winged out level with the shoulder)
        // the wrist no more than 15 deg sideways (owner, Dec 2026, the third-person brief: 28-31 on the sights): where the
        // forearm comes in at more, the fingers are turned in the plane of the palm towards its line and the arm laid again
        {
            var fa = Vector3.ProjectOnPlane(handL.position - foreL.position, n).normalized; float off = Vector3.Angle(fa, aF);
            float offMax = tps ? 22f : 15f;
            if (off > offMax && k > 0.3f && fa.sqrMagnitude > 0.5f)
            {
                aF = Vector3.RotateTowards(aF, fa, (off - offMax) * Mathf.Deg2Rad, 0f).normalized;
                wrist = contact - aF * palmLen * 0.62f - n * 0.018f; elbowWant = wrist - aF * l2;
                TwoBone(armL, foreL, handL, Vector3.Lerp(hand0, wrist, k), (elbowWant - armL.position).normalized * 0.5f - up * 1.0f + right * (tps ? SupElbowIn : 0f));
            }
        }
        // 2) the hand turned: fingers along aF, palm onto the handguard
        Vector3 curF = (midL.position - handL.position).normalized, curAx = (idxL.position - litL.position).normalized;
        var curPalm = -Vector3.Cross(curF, curAx).normalized * Side;
        // (one rotation from the hand's frame as it is to the frame it should have: two swings one after the other
        // turned the palm over when the first came near a half turn - on the sights the hand hung 7 cm off the handguard)
        var qHand = Quaternion.LookRotation(aF, n) * Quaternion.Inverse(Quaternion.LookRotation(curF, curPalm));
        handL.rotation = Quaternion.Slerp(Quaternion.identity, qHand, k) * handL.rotation;
        TwistL = SpreadTwist(foreL, handL);
        // 3) the fingers wrapped round it, set outright (the mocap's own curl was for another grip)
        Vector3 ax = (idxL.position - litL.position).normalized, f0 = (midL.position - handL.position).normalized;
        float sgn = Vector3.Dot(Quaternion.AngleAxis(30f, ax) * f0, n) > Vector3.Dot(Quaternion.AngleAxis(-30f, ax) * f0, n) ? 1 : -1;
        for (int i = 0; i < 4; i++)
        {
            var f = fingL[i];
            for (int j = 0; j < 2; j++)
            {
                if (!f[j] || !f[j + 1]) break;
                var cur = f[j + 1].position - f[j].position; var want = Quaternion.AngleAxis(Wrap[i][j] * sgn, ax) * f0;
                f[j].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, want), k) * f[j].rotation;
            }
        }
        var th = fingL[4];
        if (th[0] && th[1])
        {
            var thumbWant = onVfg ? (model.forward * 0.92f + model.up * 0.20f - n * 0.25f).normalized                // forward along the handguard's side, over the index
                                  : (model.forward * 0.85f + across * -0.25f + n * 0.2f).normalized;          // along the left side, at the target
            var cur = th[1].position - th[0].position;
            th[0].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, thumbWant), k) * th[0].rotation;
        }
        // the fingers round the handguard's own section, in the planes they lie in (oblique across it), up its far side, and the
        // thumb along the near side - the same way as the firing hand's
        if (tps && !onVfg && Anat(!swapped) != null)
        {
            var an = Anat(!swapped); Vector3 f1 = (midL.position - handL.position).normalized, ay = Vector3.ProjectOnPlane(idxL.position - litL.position, n).normalized, e1 = Vector3.Cross(ay, n).normalized; if (Vector3.Dot(e1, f1) < 0f) e1 = -e1;
            float cr = Mathf.Max(0.35f, Mathf.Abs(Vector3.Dot(e1, model.right))); var hc = model.TransformPoint(hgC);
            WrapRound(an, 0, hc, model.forward, ay, e1, n, hgR.x / cr + FingerHalf, hgR.y + FingerHalf, 2.6f, n, f1, k);
            var tj = hc + model.forward * (Vector3.Dot(contact - hc, model.forward) + 0.030f) - model.right * Side * (hgR.x + 0.0095f) + model.up * hgR.y * 0.10f;
            LayThumb(an, tj, tj + model.forward * 0.028f + model.up * 0.008f + model.right * Side * 0.002f, k);
        }
        // how far the palm is from the handguard's skin (HeroProbe: under 1.5 cm)
        var palmAt = handL.position + (midL.position - handL.position) * 0.62f - Vector3.Cross((midL.position - handL.position).normalized, (idxL.position - litL.position).normalized).normalized * 0.018f * Side;
        SupportGap = Vector3.Distance(palmAt, contact);
        if (onVfg && InfoWanted) { var ix = idxL ? model.InverseTransformPoint(idxL.position) : Vector3.zero; ix.x *= Side; GripInfo = $"G36 foregrip at {vfgC.ToString("F3")} top {vfgTop:F3} bottom {vfgBot:F3} half z {vfgHalfZ:F3} x {vfgHalfX:F3}; support index knuckle {ix.ToString("F3")} ({(vfgTop - ix.y) * 100:F1} cm under the handguard, {(vfgC.z - vfgHalfZ - ix.z) * 100:F1} cm behind the grip's back); shoulder to the grip {Vector3.Distance(armL.position, contact):F3} m"; }
        SupportInfo = $"slid back {slid * 100f:F0} cm; handguard at {hgC.ToString("F3")} half {hgR.ToString("F3")} ({hgHits} pts), model scale {model.lossyScale.x:F3}, reach {Vector3.Distance(foreL.position, armL.position) + Vector3.Distance(handL.position, foreL.position):F3} m, shoulder to wrist target {Vector3.Distance(armL.position, wrist):F3} m, wrist off target {Vector3.Distance(handL.position, wrist) * 100f:F1} cm, palm length {palmLen:F3}";
    }

    void MeasureHandguard(Transform model)
    {
        hgModel = model; vfg = false;
        var gl = GunFactory.Find(model, "GripL");
        Vector3 g = gl ? model.InverseTransformPoint(gl.position) : new Vector3(0, 0.02f, 0.3f);
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue; int hits = 0;
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable) continue;
            var toModel = model.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in m.vertices)
            {
                var p = toModel.MultiplyPoint3x4(v);
                if (Mathf.Abs(p.z - g.z) > 0.03f || Mathf.Abs(p.x) > 0.06f || Mathf.Abs(p.y - g.y) > 0.07f) continue;
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); hits++;
            }
        }
        hgHits = hits;
        if (hits < 8) { hgC = new Vector3(0, g.y + 0.02f, g.z); hgR = new Vector3(0.022f, 0.026f, 0); return; }
        hgC = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, g.z);
        hgR = new Vector3(Mathf.Clamp((maxX - minX) * 0.5f, 0.012f, 0.045f), Mathf.Clamp((maxY - minY) * 0.5f, 0.012f, 0.06f), 0);
        MeasureForegrip(model, g);
    }

    // A vertical foregrip under the handguard (the G36): found in the gun's own mesh near GripL - a short run along the
    // bore where the lowest point drops well under the handguard's underside on either side of it.
    // (the foregrip stands 36 cm in front of the pistol grip, past his arm's reach with the chest square: on it the
    // support shoulder is brought forward - the chest turned further - as a shooter extends to a foregrip)
    public static float VfgBladeAdd = 12f;
    bool vfg; Vector3 vfgC; float vfgTop, vfgBot, vfgHalfZ, vfgHalfX;
    void MeasureForegrip(Transform model, Vector3 g)
    {
        // Support vertical foregrip on G36 OR any future rifle/GPMG carrying an explicit GripFore/Foregrip anchor;
        // weapons without a foregrip (all 5 current GPMGs) fall through to under-gas-tube/handguard grip!
        var fgNode = GunFactory.Find(model, "GripFore") ?? GunFactory.Find(model, "Foregrip");
        bool isG36 = GunFactory.G36 && wcRef && wcRef.current == 0;
        if (!isG36 && !fgNode) return;
        if (fgNode && !isG36)
        {
            var fc = model.InverseTransformPoint(fgNode.position);
            vfg = true; vfgC = fc; vfgTop = fc.y + 0.045f; vfgBot = fc.y - 0.055f; vfgHalfZ = 0.018f; vfgHalfX = 0.017f;
            return;
        }
        const int N = 14; const float z0 = -0.05f, bin = 0.01f;
        var lo = new float[N]; for (int i = 0; i < N; i++) lo[i] = float.MaxValue;
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable) continue;
            var toModel = model.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in m.vertices)
            {
                var p = toModel.MultiplyPoint3x4(v); float dz = p.z - g.z;
                if (dz < z0 || dz >= z0 + N * bin || Mathf.Abs(p.x) > 0.04f || p.y > g.y + 0.06f) continue;
                int b = (int)((dz - z0) / bin); lo[b] = Mathf.Min(lo[b], p.y);
            }
        }
        int cnt = 0; for (int i = 0; i < N; i++) if (lo[i] < float.MaxValue) cnt++; if (cnt < 10) return;
        var sorted = new float[cnt]; cnt = 0; for (int i = 0; i < N; i++) if (lo[i] < float.MaxValue) sorted[cnt++] = lo[i]; System.Array.Sort(sorted);
        float under = sorted[sorted.Length * 2 / 3];                                   // the handguard's underside: most of the run
        int a = -1, e = -1;
        for (int i = 0; i < N; i++) if (lo[i] < under - 0.045f) { if (a < 0) a = i; e = i; }
        if (a < 1 || e > N - 2 || e - a > 6 || lo[a - 1] < under - 0.02f || lo[e + 1] < under - 0.02f) return;       // (nothing hangs under it, too long to be a grip, or running on into a magazine)
        float za = g.z + z0 + a * bin, ze = g.z + z0 + (e + 1) * bin, bot = float.MaxValue, xmin = float.MaxValue, xmax = float.MinValue;
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable) continue;
            var toModel = model.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in m.vertices)
            {
                var p = toModel.MultiplyPoint3x4(v);
                if (p.z >= za && p.z <= ze && Mathf.Abs(p.x) <= 0.04f && p.y < under - 0.01f) { bot = Mathf.Min(bot, p.y); xmin = Mathf.Min(xmin, p.x); xmax = Mathf.Max(xmax, p.x); }
            }
        }
        vfg = true; vfgTop = under; vfgBot = bot; vfgC = new Vector3((xmin + xmax) * 0.5f, (under + bot) * 0.5f, (za + ze) * 0.5f);
        vfgHalfZ = Mathf.Clamp((ze - za) * 0.5f, 0.010f, 0.030f); vfgHalfX = Mathf.Clamp((xmax - xmin) * 0.5f, 0.010f, 0.025f);
    }

    // Front crawl, built on the body each frame (no swimming was ever motion-captured for him), the way it is
    // coached:
    //   body     long and flat at the surface, hips up; it ROLLS about its long axis with every stroke - the
    //            shoulder of the recovering arm comes clear of the water, the other drives down and forward
    //   arms     half a cycle apart. Entry fingertips first in front of the shoulder, reach, catch with a high
    //            elbow, pull back under the body in a shallow S to a finish past the hip; recovery over the
    //            water with the elbow leading and the hand relaxed below it
    //   legs     long and straight behind him, close together, toes pointed. Six-beat flutter from the HIPS: three
    //            kicks to each arm stroke, small (heels just breaking the surface), the knee only giving a little
    //            as the leg starts down. Timed to the arms: as a hand enters, the opposite leg kicks down - that
    //            is what drives the body roll. The legs are placed outright, not added to the walking pose
    //            underneath (that left them striding and bent in the water).
    //   head     in line with the spine, face in the water; every second cycle it turns with the body roll to
    //            breathe on the side of the recovering arm, one goggle still in the water
    //   still    treading water: upright, hands sculling, legs working under him
    // with a little white water where the hands go in and where the feet kick.
    //
    // That crawl is the SPRINT. At his ordinary pace in the water he swims the combat side stroke, the stroke
    // taught to US Navy combat swimmers for distance in kit - low in the water, almost no splash, nothing
    // lifted over the surface:
    //   glide    streamlined, face down, both arms out in front, legs together
    //   top arm  pulls first, right through to the thigh; the body rolls onto its side with it and the face
    //            comes round to breathe
    //   lead arm then pulls, down and in to the chest
    //   recover  both hands go forward together UNDER the water, close along the body, while the legs snap
    //            shut from a scissor - top leg forward, bottom leg back - and he rolls back onto his front
    //   and glides again. One of these takes as long as two crawl strokes.
    Transform footL, footR; float swimMove; ParticleSystem splash; readonly float[] lastT = { 0.5f, 0.5f }; float lastKick;
    bool Swim(float dt)
    {
        var model = anim.transform; float k = Mathf.SmoothStep(0, 1, player.SwimBlend);
        if (k <= 0.001f) { if (modelKept) { model.localPosition = modelPos; model.localRotation = modelRot; } swimMove = 0; return false; }
        if (!hips || !armL || !armR || !handL) return false;
        if (!handR) handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        if (!footL) { footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot); footR = anim.GetBoneTransform(HumanBodyBones.RightFoot); }
        Vector3 fwd = transform.forward, right = transform.right, up = Vector3.up;
        swimMove = Mathf.Lerp(swimMove, Mathf.Clamp01(player.Speed / (PlayerController.SwimSpeed * 0.75f)), 1 - Mathf.Exp(-3.5f * dt));
        float mv = Mathf.SmoothStep(0, 1, swimMove), ph = player.SwimPhase, cycle = ph / (2 * Mathf.PI);
        float tR = Mathf.Repeat(cycle, 1f), tL = Mathf.Repeat(cycle + 0.5f, 1f);
        // which stroke: side stroke at his ordinary pace, crawl when he sprints
        cssT = Mathf.MoveTowards(cssT, player.Speed < (PlayerController.SwimSpeed + PlayerController.SwimSprint) * 0.5f ? 1 : 0, dt / 0.7f);
        float css = Mathf.SmoothStep(0, 1, cssT), c = Mathf.Repeat(cycle * 0.5f, 1f);
        float onSide = Ramp(c, 0.04f, 0.3f) * (1 - Ramp(c, 0.5f, 0.72f));              // 0 on his front .. 1 on his side
        float scissor = Ramp(c, 0.3f, 0.52f) * (1 - Ramp(c, 0.52f, 0.66f));            // legs apart

        // flat on the water when he swims, upright when he treads
        model.localRotation = modelRot; model.localPosition = modelPos;
        model.RotateAround(hips.position, right, Mathf.Lerp(24f, 85f, mv) * k);
        float roll = Mathf.Lerp(-Mathf.Sin(ph) * 40f, 8f + 58f * onSide, css) * mv * k;      // right shoulder up while the right arm recovers; on his left side in the side stroke
        model.RotateAround(hips.position, fwd, roll * 0.45f);                              // the hips roll about half as far as the shoulders
        // high in the water: the back of the head, the shoulder blades and the seat at the surface
        float wantY = PlayerController.WaterLevel + SeaWaves.Surface(hips.position.x, hips.position.z) - Mathf.Lerp(0.46f, Mathf.Lerp(0.115f, 0.135f, css), mv) + Mathf.Sin(ph * 2f) * 0.012f;
        model.position += up * ((wantY - hips.position.y) * k) + fwd * (0.32f * k * mv);
        if (spine != null) foreach (var b in spine) b.rotation = Quaternion.AngleAxis(roll * 0.55f / spine.Length, fwd) * b.rotation;

        // head: in line and face down; turned to breathe on the right every second cycle
        float breathe = 0;
        if (Mathf.FloorToInt(cycle) % 2 == 0 && tR > 0.48f && tR < 0.98f) breathe = Mathf.Sin((tR - 0.48f) / 0.5f * Mathf.PI);
        breathe = Mathf.Lerp(breathe, Ramp(c, 0.12f, 0.3f) * (1 - Ramp(c, 0.46f, 0.6f)) * 0.7f, css);
        float lift = Mathf.Lerp(-22f, -9f, mv) * k;                                         // treading: chin up out of the water
        if (neck) neck.rotation = Quaternion.AngleAxis(lift * 0.5f, right) * Quaternion.AngleAxis(breathe * 30f * mv * k, fwd) * neck.rotation;
        if (head) head.rotation = Quaternion.AngleAxis(lift * 0.5f, right) * Quaternion.AngleAxis(breathe * 48f * mv * k, fwd) * head.rotation;

        // arms
        CrawlArm(armR, foreR, handR, tR, 1, fwd, right, up, k, mv, ph, css, c);
        CrawlArm(armL, foreL, handL, tL, -1, fwd, right, up, k, mv, ph, css, c);

        // legs: see the notes above. Angles are about the hips' own side-to-side axis, + is the leg up towards
        // the surface. Treading water they hang under him and scissor slowly.
        if (!toesL) { toesL = anim.GetBoneTransform(HumanBodyBones.LeftToes); toesR = anim.GetBoneTransform(HumanBodyBones.RightToes); }
        float beat = ph * 3f;
        float flutter = Mathf.Cos(beat) * 8.5f, tread = Mathf.Sin(ph * 1.5f) * 22f;
        // side stroke: the top (right) leg goes forward with the knee bent, the bottom one back, and they snap shut
        float angR = Mathf.Lerp(tread, Mathf.Lerp(-2f + flutter, -2f - 34f * scissor, css), mv), angL = Mathf.Lerp(-tread, Mathf.Lerp(-2f - flutter, -2f + 16f * scissor, css), mv);
        // the knee gives only while that leg is on its way down
        float kneeR = Mathf.Lerp(8f + Mathf.Max(0, tread) * 0.9f, Mathf.Lerp(Mathf.Max(0, Mathf.Sin(beat)) * 12f, 48f * scissor, css), mv), kneeL = Mathf.Lerp(8f + Mathf.Max(0, -tread) * 0.9f, Mathf.Lerp(Mathf.Max(0, -Mathf.Sin(beat)) * 12f, 30f * scissor, css), mv);
        Vector3 legAxis = -model.up, hipSide = model.right; float point = Mathf.Lerp(-75f, -22f, mv);
        SwimLeg(legR, shinR, footR, toesR, angR, kneeR, point, legAxis, hipSide, 0.035f, k);
        SwimLeg(legL, shinL, footL, toesL, angL, kneeL, point, legAxis, hipSide, -0.035f, k);

        // white water: where each hand goes in, and at the feet on every beat
        if (mv > 0.4f && k > 0.9f && css < 0.5f)          // the side stroke puts nothing over the water: no white water
        {
            if (lastT[0] > 0.8f && tR < 0.2f && handR) Splash(handR.position, fwd, 9);
            if (lastT[1] > 0.8f && tL < 0.2f) Splash(handL.position, fwd, 9);
            float kb = Mathf.Floor(beat / Mathf.PI);
            if (kb != lastKick && footL && footR) { lastKick = kb; Splash((footL.position + footR.position) * 0.5f, -fwd, 4); }
        }
        lastT[0] = tR; lastT[1] = tL;
        return true;
    }

    // one leg in the water, placed outright: thigh, shin and foot each turned onto the line they should lie along
    Transform toesL, toesR;

    // ---------- the fighting stance (owner, Dec 2026, the third-person brief) ----------
    // Standing still with the gun up (under 0.35 m/s, not crouched, prone, swimming, running or in the air) the feet are
    // set as a rifleman sets them, not side by side as the idle clip has them: the foot on the support side a step
    // forward and out, the foot on the firing side back and out, its toes opened 15-25 deg; the knees a little bent,
    // the hips down 3-5 cm, ~60 % of the weight on the front foot. From the left shoulder (X, or leaning out left) the
    // stance is mirrored, the feet stepping round in about a quarter second. Each foot is PLANTED: it stays where it is
    // on the ground until the body has turned or moved off it by a step, then steps (a short arc), one foot at a time -
    // never sliding, never in the air or in the ground (a ray finds the ground under each foot). Third person only.
    public static float StanceLegsW; public static string StanceLegs = "";
    float stanceW, ankleH = -1f, stanceSide = 1f, dropNow; CharacterController ccRef;
    readonly Vector3[] plant = new Vector3[2], stepFrom = new Vector3[2]; readonly float[] stepT = { 1f, 1f }, plantYaw = new float[2]; bool planted;
    readonly RaycastHit[] groundHits = new RaycastHit[8];
    bool Ground(Vector3 p, out Vector3 point, out Vector3 normal)
    {
        point = p; normal = Vector3.up; float best = float.MaxValue; bool any = false;
        int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.7f, Vector3.down, groundHits, 1.6f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i]; if (h.collider.transform.IsChildOf(transform) || h.distance >= best) continue;
            best = h.distance; point = h.point; normal = h.normal; any = true;
        }
        return any;
    }
    // ---- the high kneel ----
    // Aiming down on one knee in third person he comes up off his heel (owner's picture 3, Dec 2026: on the clip's low kneel
    // the muzzle was 1-4 cm over a 0.8 m wall and the shot's line hit its edge): the pelvis goes up and forward round the
    // knee on the ground, that knee and its shin and foot stay where they are, the front foot stays planted.
    public static float KneelLiftM = 0.07f, KneelLiftNow;
    float kneelW;
    void KneelLift(float dt)
    {
        if (!legL || !legR || !shinL || !shinR || !hips) return;
        if (!footL) { footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot); footR = anim.GetBoneTransform(HumanBodyBones.RightFoot); }
        if (!ccRef) ccRef = GetComponent<CharacterController>();
        bool want = rig && !rig.firstPerson && player.crouch && !player.prone && !player.Swimming && !player.Sprinting && !player.frozen && !player.Vaulting
            && player.StanceBusy <= 0 && player.Speed < 0.35f && (!ccRef || ccRef.isGrounded) && wcRef && wcRef.Aiming && shoulderW > 0.5f && ScriptW < 0.01f;
        kneelW = Mathf.MoveTowards(kneelW, want ? 1f : 0f, dt / 0.2f);
        KneelLiftNow = 0f;
        if (kneelW < 0.001f || !footL || !footR) return;
        // the knee on the ground is the lower one
        bool leftDown = shinL.position.y < shinR.position.y;
        Transform rT = leftDown ? legL : legR, rS = leftDown ? shinL : shinR, fT = leftDown ? legR : legL, fS = leftDown ? shinR : shinL, fF = leftDown ? footR : footL;
        Vector3 knee = rS.position, v = rT.position - knee; var shinRot = rS.rotation;
        Vector3 fAnk = fF.position, fKnee = fS.position; var fFootRot = fF.rotation;
        float len = v.magnitude; if (len < 0.05f) return;
        float lift = KneelLiftM * Mathf.SmoothStep(0, 1, kneelW);
        float e0 = Mathf.Asin(Mathf.Clamp(v.y / len, -1f, 1f)), e1 = Mathf.Asin(Mathf.Clamp((v.y + lift) / len, -1f, 0.985f));
        var axis = Vector3.Cross(v, Vector3.up); if (axis.sqrMagnitude < 1e-6f) return;
        var va = Quaternion.AngleAxis((e1 - e0) * Mathf.Rad2Deg, axis.normalized) * v; var vb = Quaternion.AngleAxis((e1 - e0) * Mathf.Rad2Deg, -axis.normalized) * v;
        var v1 = va.y > vb.y ? va : vb;       // (the turn that takes the hip up)
        var delta = (knee + v1) - rT.position;
        hips.position += delta;
        rT.rotation = Quaternion.FromToRotation(rS.position - rT.position, knee - rT.position) * rT.rotation;
        rS.rotation = shinRot;
        TwoBone(fT, fS, fF, fAnk, (fKnee - (fT.position + fAnk) * 0.5f).normalized);
        fF.rotation = fFootRot;
        KneelLiftNow = delta.y;
    }

    void CombatStanceLegs(float dt)
    {
        if (!legL || !legR || !shinL || !shinR) return;
        if (!footL) { footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot); footR = anim.GetBoneTransform(HumanBodyBones.RightFoot); }
        if (!toesL) { toesL = anim.GetBoneTransform(HumanBodyBones.LeftToes); toesR = anim.GetBoneTransform(HumanBodyBones.RightToes); }
        if (!footL || !footR || !hips) return;
        if (!ccRef) ccRef = GetComponent<CharacterController>();
        if (!wcRef) wcRef = GetComponent<WeaponController>();
        bool want = rig && !rig.firstPerson && !player.prone && !player.crouch && !player.Swimming && !player.Sprinting && !player.frozen && !player.Vaulting
            && player.StanceBusy <= 0 && player.Speed < 0.35f && (!ccRef || ccRef.isGrounded) && shoulderW > 0.5f && ScriptW < 0.01f;
        stanceW = Mathf.MoveTowards(stanceW, want ? 1f : 0f, dt / (want ? 0.22f : 0.15f));
        StanceLegsW = stanceW;
        if (stanceW < 0.001f) { planted = false; StanceLegs = ""; return; }
        float w = Mathf.SmoothStep(0, 1, stanceW);
        Vector3 up = Vector3.up, fwd = transform.forward, right = transform.right;
        Transform[] foot = { footL, footR }, thigh = { legL, legR }, shin = { shinL, shinR }, toes = { toesL, toesR };
        // how high his ankle stands over the sole, from the clip standing (measured once)
        if (ankleH < 0)
        {
            float sum = 0; int c = 0;
            for (int i = 0; i < 2; i++) if (Ground(foot[i].position, out var gp, out _)) { sum += foot[i].position.y - gp.y; c++; }
            ankleH = c > 0 ? Mathf.Clamp(sum / c, 0.06f, 0.22f) : 0.12f;
        }
        // which side leads: the support side's foot forward
        float sideWant = wcRef && wcRef.LeftShoulderNow ? -1f : 1f;
        bool flipped = !Mathf.Approximately(sideWant, stanceSide); stanceSide = sideWant;
        // where each foot belongs, in his frame (scaled to his height), and its toes' turn off his line
        float sc = transform.lossyScale.y * StatureScale;
        int lead = stanceSide > 0 ? 0 : 1;
        Vector3[] local = new Vector3[2]; float[] yawW = new float[2];
        local[lead] = new Vector3(-0.19f * stanceSide, 0, 0.23f) * sc; yawW[lead] = 5f * stanceSide;
        local[1 - lead] = new Vector3(0.20f * stanceSide, 0, -0.19f) * sc; yawW[1 - lead] = 20f * stanceSide;
        var flat = Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, up).normalized, up);
        float bodyYaw = flat.eulerAngles.y;
        for (int i = 0; i < 2; i++)
        {
            var desired = transform.position + flat * local[i];
            if (!planted) { plant[i] = desired; plantYaw[i] = bodyYaw; stepT[i] = 1f; continue; }
            if (flipped) { stepFrom[i] = plant[i]; stepT[i] = i == lead ? 0f : -0.35f; }          // (the new front foot first, the other after it)
            bool off = Vector3.ProjectOnPlane(plant[i] - desired, up).magnitude > 0.10f * sc || Mathf.Abs(Mathf.DeltaAngle(plantYaw[i], bodyYaw)) > 22f;
            if (stepT[i] >= 1f && off && stepT[1 - i] >= 0.5f) { stepFrom[i] = plant[i]; stepT[i] = 0f; }
        }
        planted = true;
        // the steps: each foot from where it stood to where it belongs, lifted on a short arc, 0.2 s
        var target = new Vector3[2]; var lift = new float[2];
        for (int i = 0; i < 2; i++)
        {
            var desired = transform.position + flat * local[i];
            if (stepT[i] < 1f)
            {
                stepT[i] += dt / 0.2f; float t = Mathf.Clamp01(stepT[i]), e = t * t * (3 - 2 * t);
                plant[i] = Vector3.Lerp(stepFrom[i], desired, e); lift[i] = Mathf.Sin(t * Mathf.PI) * 0.06f * sc;
                if (stepT[i] >= 1f) plantYaw[i] = bodyYaw;
            }
            target[i] = plant[i];
        }
        // the ground under each foot, and the hips let down until the longer leg has its knee bent ~13 deg
        var gpt = new Vector3[2]; var gn = new Vector3[2];
        for (int i = 0; i < 2; i++) { if (!Ground(target[i], out gpt[i], out gn[i])) { gpt[i] = new Vector3(target[i].x, transform.position.y, target[i].z); gn[i] = up; } }
        float drop = 0.03f * sc;
        for (int i = 0; i < 2; i++)
        {
            float l1 = Vector3.Distance(thigh[i].position, shin[i].position), l2 = Vector3.Distance(shin[i].position, foot[i].position);
            float chord = Mathf.Sqrt(l1 * l1 + l2 * l2 - 2 * l1 * l2 * Mathf.Cos((180f - 13f) * Mathf.Deg2Rad));
            var ank = gpt[i] + up * ankleH; var hj = thigh[i].position;
            float h2 = Vector3.ProjectOnPlane(hj - ank, up).sqrMagnitude;
            if (chord * chord > h2) drop = Mathf.Max(drop, (hj.y - ank.y) - Mathf.Sqrt(chord * chord - h2));
        }
        drop = Mathf.Clamp(drop, 0.03f * sc, 0.05f * sc);
        dropNow = Mathf.Lerp(dropNow, drop, 1 - Mathf.Exp(-12f * dt));
        hips.position -= up * dropNow * w;
        // the weight: the hips over a point 60 % of the way to the front foot (about 2-3 cm forward of the middle)
        var mid = Vector3.Lerp(gpt[1 - lead], gpt[lead], 0.6f) - Vector3.Lerp(gpt[0], gpt[1], 0.5f);
        hips.position += Vector3.ProjectOnPlane(mid, up) * 0.5f * w;
        string info = "";
        for (int i = 0; i < 2; i++)
        {
            var ank = gpt[i] + up * (ankleH + lift[i]);
            var outw = (i == 0 ? -right : right);
            var footRot0 = foot[i].rotation;
            TwoBone(thigh[i], shin[i], foot[i], Vector3.Lerp(foot[i].position, ank, w), fwd + outw * 0.25f);
            // the foot flat on the ground and turned as it should be (the clip's turn of it off his line replaced)
            foot[i].rotation = footRot0;
            var td = Vector3.ProjectOnPlane(toes[i] ? toes[i].position - foot[i].position : fwd, up);
            float yawNow = Vector3.SignedAngle(fwd, td, up);
            float st01 = Mathf.Clamp01(stepT[i]), planted01 = stepT[i] >= 1f ? 1f : 1f - st01 * st01 * (3 - 2 * st01);
            var q = Quaternion.FromToRotation(up, gn[i]) * Quaternion.AngleAxis(Mathf.DeltaAngle(yawNow, yawW[i] + Mathf.DeltaAngle(bodyYaw, plantYaw[i]) * planted01), up);
            foot[i].rotation = Quaternion.Slerp(Quaternion.identity, q, w) * foot[i].rotation;
            var lp = transform.InverseTransformPoint(foot[i].position);
            info += $"{(i == 0 ? "L" : "R")} {lp.z * 100:+0;-0} fwd {lp.x * 100:+0;-0} right, ankle {(foot[i].position.y - gpt[i].y - ankleH) * 100:+0.0;-0.0} cm off its height{(stepT[i] < 1f ? " (stepping)" : "")}; ";
        }
        StanceLegs = $"{(stanceSide > 0 ? "right" : "LEFT")} shoulder, weight {w:F2}, hips down {dropNow * w * 100:F1} cm, ankle {ankleH * 100:F1} cm; {info}";
    }
    void SwimLeg(Transform thigh, Transform shin, Transform foot, Transform toes, float ang, float knee, float point, Vector3 axis, Vector3 side, float apart, float k)
    {
        if (!thigh || !shin || !foot) return;
        Vector3 Dir(float a) => (Quaternion.AngleAxis(a, side) * axis + side * apart).normalized;
        void Aim(Transform b, Vector3 from, Vector3 to) { if (from.sqrMagnitude > 1e-8f) b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), k) * b.rotation; }
        Aim(thigh, shin.position - thigh.position, Dir(ang));
        Aim(shin, foot.position - shin.position, Dir(ang + knee));
        if (toes) Aim(foot, toes.position - foot.position, Dir(ang + knee + point));          // toes pointed back, as far as a boot lets them
    }

    // one arm of the crawl: the hand is taken round its path and the arm bent onto it (two-bone IK), so the
    // elbow is where a swimmer's is - high and outside the hand in the catch, leading the hand in the recovery
    float cssT = 1;
    static float Ramp(float x, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
    void CrawlArm(Transform upper, Transform fore, Transform hand, float t, float side, Vector3 fwd, Vector3 right, Vector3 up, float k, float mv, float ph, float css, float c)
    {
        if (!upper || !fore || !hand) return;
        var S = upper.position;
        Vector3 L(float f, float u, float r) => S + fwd * f + up * u + right * (side * r);
        Vector3 p, pole;
        if (t < 0.52f)
        {
            // under water: entry -> reach -> catch -> through under the chest -> finish past the hip
            float e = t / 0.52f; e = e * e * (3 - 2 * e);
            p = Bezier(L(0.6f, -0.05f, 0.02f), L(0.5f, -0.3f, 0.06f), L(-0.02f, -0.44f, -0.12f), L(-0.5f, -0.1f, 0.1f), e);
            pole = right * (side * 0.9f) + up * 0.7f - fwd * 0.1f;
        }
        else
        {
            // over the water: elbow leads up and forward, hand hanging under it, then reaches for the entry
            float e = (t - 0.52f) / 0.48f; e = e * e * (3 - 2 * e);
            p = Bezier(L(-0.5f, -0.1f, 0.1f), L(-0.34f, 0.2f, 0.24f), L(0.22f, 0.2f, 0.2f), L(0.6f, -0.05f, 0.02f), e);
            pole = up * 1f + right * (side * 0.75f) - fwd * 0.15f;
        }
        if (css > 0.001f)
        {
            // combat side stroke: everything under the water (see the notes above Swim)
            Vector3 front = L(0.6f, -0.07f, 0f), q;
            if (side > 0)
            {
                // top arm: full pull to the thigh, rests there, then forward close along the body
                var thigh = L(-0.5f, -0.07f, 0.08f);
                if (c < 0.3f) q = Bezier(front, L(0.42f, -0.36f, 0.05f), L(-0.05f, -0.42f, 0f), thigh, Ramp(c, 0.02f, 0.3f));
                else if (c < 0.5f) q = thigh;
                else q = Bezier(thigh, L(-0.2f, -0.2f, -0.06f), L(0.3f, -0.16f, -0.05f), front, Ramp(c, 0.5f, 0.72f));
            }
            else
            {
                // lead arm: stays out in front while the top arm pulls, then down and in to the chest, then shoots forward
                var chest = L(0.06f, -0.22f, 0.1f);
                if (c < 0.25f) q = front;
                else if (c < 0.5f) q = Bezier(front, L(0.46f, -0.36f, 0f), L(0.22f, -0.42f, 0.04f), chest, Ramp(c, 0.25f, 0.5f));
                else q = Bezier(chest, L(0.2f, -0.18f, 0.06f), L(0.4f, -0.1f, 0.02f), front, Ramp(c, 0.5f, 0.72f));
            }
            p = Vector3.Lerp(p, q, css); pole = Vector3.Slerp(pole, right * (side * 0.9f) - up * 0.5f - fwd * 0.2f, css);
        }
        // treading water: wide figure-of-eight sculls just under the surface
        var scull = L(0.24f + Mathf.Sin(ph * 1.5f + (side > 0 ? 0 : Mathf.PI)) * 0.05f, -0.2f, 0.36f + Mathf.Cos(ph * 1.5f) * 0.1f);
        p = Vector3.Lerp(scull, p, mv); pole = Vector3.Slerp(right * side - up * 0.4f, pole, mv);
        TwoBone(upper, fore, hand, Vector3.Lerp(hand.position, p, k), pole);
        // the hand: flat, in line with the forearm, palm to the water behind it
        hand.rotation = Quaternion.Slerp(hand.rotation, fore.rotation, 0.75f * k);
    }

    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1 - t;
        return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    }

    void Splash(Vector3 at, Vector3 dir, int count)
    {
        if (!splash)
        {
            var sh = Rp.Fx; if (!sh) return;
            var go = new GameObject("Swim splash"); splash = go.AddComponent<ParticleSystem>();
            splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = splash.main; main.loop = false; main.playOnAwake = false; main.maxParticles = 160; main.gravityModifier = 1.3f; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = splash.emission; em.enabled = false; var shp = splash.shape; shp.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = new Material(sh) { mainTexture = Dot(32) }; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var ep = new ParticleSystem.EmitParams { startColor = new Color(0.93f, 0.97f, 1f, 0.75f) };
        at.y = PlayerController.WaterLevel + 0.02f;
        for (int i = 0; i < count; i++)
        {
            ep.position = at + Random.insideUnitSphere * 0.06f; ep.velocity = dir * Random.Range(0.3f, 1.2f) + Vector3.up * Random.Range(0.7f, 1.9f) + Random.insideUnitSphere * 0.5f;
            ep.startSize = Random.Range(0.025f, 0.07f); ep.startLifetime = Random.Range(0.3f, 0.55f);
            splash.Emit(ep, 1);
        }
    }

    static Texture2D Dot(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }; var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * n * 0.5f) / (n * 0.5f); px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(1 - d * d)); }
        t.SetPixels32(px); t.Apply(); return t;
    }

    /// <summary>The turn of the hand about the forearm's own length, shared with the forearm (owner, Dec 2026: "the wrist is
    /// thin and twisted"). The arm is bent on to its target with the forearm left turned however the clip had it, and the
    /// hand is then turned outright on to the gun - so all of the turn fell in the one joint and the skin of the wrist
    /// wrung in to a neck. A real forearm turns along its whole length (the radius over the ulna): here it takes
    /// <paramref name="share"/> of it, the wrist the rest. The hand stays exactly where and how it was.</summary>
    public static float SpreadTwist(Transform fore, Transform hand, float share = 0.55f)
    {
        if (!fore || !hand || hand.parent != fore) return 0;
        var a = hand.localPosition; if (a.sqrMagnitude < 1e-8f) return 0; a.Normalize();
        var q = hand.localRotation; float d = q.x * a.x + q.y * a.y + q.z * a.z;
        var tw = new Quaternion(a.x * d, a.y * d, a.z * d, q.w); float m = Mathf.Sqrt(d * d + q.w * q.w); if (m < 1e-5f) return 0;
        tw = new Quaternion(tw.x / m, tw.y / m, tw.z / m, tw.w / m); if (tw.w < 0) tw = new Quaternion(-tw.x, -tw.y, -tw.z, -tw.w);
        float ang = 2f * Mathf.Acos(Mathf.Clamp(tw.w, -1f, 1f)) * Mathf.Rad2Deg;
        var keep = hand.rotation;
        fore.rotation = fore.rotation * Quaternion.Slerp(Quaternion.identity, tw, share * Mathf.Clamp01(110f / Mathf.Max(ang, 1f)));
        hand.rotation = keep;
        return ang;
    }
    public static float TwistL, TwistR, ElbowOutL, ElbowUnderL;       // ElbowOutL: + out to his left, - in under the rifle
    static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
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
