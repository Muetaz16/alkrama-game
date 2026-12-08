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
    Transform armL, foreL, handL, neck, head;
    Transform[] spine; float twist, leanF, leanS, breath, clipChestSm = 16f, keepAim;
    Transform armR, foreR, legL, legR, shinL, shinR, hips; Vector3 modelPos; Quaternion modelRot; bool modelKept;
    Transform[] guns; Transform[] models;
    float ikW, lookPitch, blade, heavyT; WeaponController wcRef; bool holdSet; Vector3 holdPos; Quaternion holdRot;
    public static float LeanNow, HeavyNow;          // for HeroProbe: the stance's lean forward (deg) and how much of it is the machine gun's

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        var p = FindFirstObjectByType<PlayerController>();
        if (p && !p.GetComponent<PlayerBodyPose>()) p.gameObject.AddComponent<PlayerBodyPose>();
    }

    void Start()
    {
        player = GetComponent<PlayerController>(); rig = FindFirstObjectByType<ThirdPersonCamera>();
        anim = GetComponentInChildren<Animator>();
        if (!anim) { enabled = false; return; }
        SoldierUniform.Dress(anim.gameObject, SoldierUniform.PlayerKind, SoldierUniform.PlayerRolled);     // his own: three-colour desert, coyote kit (the squad: olive)
        Stature();
        armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); foreL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        neck = anim.GetBoneTransform(HumanBodyBones.Neck); head = anim.GetBoneTransform(HumanBodyBones.Head);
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
        if (guns != null) return guns.Length > 0;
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

    void LateUpdate()
    {
        Pose();
        if (armL && armR) ChestYaw = LineYaw(armL, armR);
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
        if (armL && armR) ClipChestYaw = LineYaw(armL, armR);
        if (legL && legR) ClipHipYaw = LineYaw(legL, legR);
        if (Swim(dt)) return;
        if (spine != null && spine.Length > 0)
        {
            float still = 1 - Mathf.Clamp01(player.Speed / 1.5f);
            // lying down the chest is on the ground: only a little of the turn is taken in the back, and no lean
            float upright = player.prone ? 0f : 1f;
            twist = Mathf.Lerp(twist, player.Twist * (player.prone ? 0.4f : 1f), 1 - Mathf.Exp(-14 * dt));
            leanF = Mathf.Lerp(leanF, Mathf.Clamp(player.AccelForward * 0.45f, -5f, 6f) * upright, 1 - Mathf.Exp(-6 * dt));
            leanS = Mathf.Lerp(leanS, Mathf.Clamp(player.Strafe * 9f, -5f, 5f) * upright, 1 - Mathf.Exp(-6 * dt));
            breath += dt * (1.5f + 2.5f * Mathf.Clamp01(player.Speed / PlayerController.SprintMove));
            float chestUp = Mathf.Sin(breath) * 0.7f * still;
            float n = spine.Length;
            // On the aim while he moves (owner, Dec 2026: "sideways and back feel wrong - only forward is good, make it feel
            // like real war"). Running forward the clip turns his shoulders 16 deg off his feet - his rifle stance; running
            // sideways or back it turns them 42-53 deg, hips and all, and the rifle swung 40 deg off where he looks. A
            // soldier moving off his line keeps the chest and the muzzle on the threat and lets the hips and legs go
            // where they are going: so the hips stay as the clip has them and the back turns the shoulders back to the
            // forward stance. Only the clip's steady turn is taken out (low-passed); the swing of each stride stays.
            clipChestSm = Mathf.Lerp(clipChestSm, ClipChestYaw, 1 - Mathf.Exp(-5f * dt));
            bool onFeet = !player.prone && !player.Swimming && !player.Sprinting;
            float keepWant = onFeet ? -(clipChestSm - 16f) * Mathf.Clamp01((player.Speed - 0.3f) / 1.2f) : 0f;
            keepAim = Mathf.Lerp(keepAim, Mathf.Clamp(keepWant, -60f, 60f), 1 - Mathf.Exp(-8f * dt));
            // the fighting stance with the rifle up: the weight forward, nose over the toes, 7 deg (it takes the recoil,
            // and brings the support shoulder towards the handguard)
            // owner, Dec 2026: how far by the gun - a rifle 6 deg (balance, and the recoil of a 7.62x39 taken without a
            // show of it); the belt-fed machine gun 11 (its push is longer and it weighs 8-10 kg out in front of him).
            // And it is a hinge at the hips with the back held straight: 70 % of it turns the whole trunk at the lowest
            // joint of the spine, only 30 % is shared up the back (all of it shared, 7 deg read as a rounded back)
            if (!wcRef) wcRef = GetComponent<WeaponController>(); bool heavy = wcRef && wcRef.current == 3;        // (weapon 3 is the machine gun)
            heavyT = Mathf.MoveTowards(heavyT, heavy ? 1 : 0, dt * 3f);
            float stanceLean = Mathf.Lerp(6f * LeanTune, 11f, Mathf.SmoothStep(0, 1, heavyT)) * Mathf.Max(Mathf.SmoothStep(0, 1, shoulderW), Mathf.SmoothStep(0, 1, heavyT) * (player.Sprinting || player.ArmsBusy ? 0f : 1f)) * (1 - Mathf.SmoothStep(0, 1, carryT)) * upright;
            float hinge = stanceLean * 0.7f; stanceLean -= hinge; LeanNow = hinge + stanceLean; HeavyNow = heavyT;
            spine[0].rotation = Quaternion.AngleAxis(hinge, transform.right) * spine[0].rotation;
            foreach (var b in spine)
            {
                b.rotation = Quaternion.AngleAxis((twist + blade + keepAim) / n, Vector3.up) * b.rotation;
                b.rotation = Quaternion.AngleAxis((leanF + chestUp + stanceLean) / n, transform.right) * b.rotation;
                b.rotation = Quaternion.AngleAxis(-leanS / n, transform.forward) * b.rotation;
            }
        }
        // bladed to the gun: with the rifle shouldered and the support hand on it, the chest turns ~22 deg to the
        // right, the support shoulder forward, the firing shoulder back (Dec 2026: square to the target, the left
        // hand could not reach the handguard - 0.64 m from the shoulder for an arm of 0.48 - and the arm locked
        // straight with the hand open in the air). The head stays on the target.
        float bladeWant = 22f * shoulderW * (1 - Mathf.SmoothStep(0, 1, carryT)) * (player.Sprinting ? 0 : 1) * (player.prone ? 0.4f : 1f);
        blade = Mathf.Lerp(blade, bladeWant, 1 - Mathf.Exp(-10 * dt));
        if (head && Mathf.Abs(blade) > 0.01f) { if (neck) neck.rotation = Quaternion.AngleAxis(-blade * 0.4f, Vector3.up) * neck.rotation; head.rotation = Quaternion.AngleAxis(-blade * 0.6f, Vector3.up) * head.rotation; }
        // head follows the eyes: the chest already takes about half of the pitch, the neck and head the rest
        if (rig && head)
        {
            lookPitch = Mathf.Lerp(lookPitch, rig.pitch * 0.4f, 1 - Mathf.Exp(-10 * dt));
            var q = Quaternion.AngleAxis(lookPitch * 0.5f, transform.right);
            if (neck) neck.rotation = q * neck.rotation;
            head.rotation = q * head.rotation;
        }
        if (!armL || !foreL || !handL || !armR || !foreR || !FindGuns()) return;
        Shoulder(dt);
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
    Vector3 sightGun, eyeLocal, eyeLeftLocal; bool eyeSet, eyesMeasured; Transform midR;
    public static float FaceOff; public static string EyeSource = "eye guessed";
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
    public static float WristGive = 6f, WristEase; Transform idxR, litR, easedGun;       // how far the firing hand may turn round the grip to spare its wrist (deg), and how far it did this frame
    public static Vector3 PoleTune = new Vector3(1.12f, 0.90f, -0.11f);        // (swept Dec 2026, on the sights: the elbow's angle out and the wrist's sideways break always add to about 60 deg - 25 with 34, 33 with 29. This is the middle: about 29.5 and 31, both under their 32)
     public static float PoleFwd = 0f, LeanTune = 1f;        // the firing elbow's pole (along the wrist's line, down, right) and the stance lean's share - the probe sweeps them
    void Shoulder(float dt)
    {
        Transform gun = null, model = null;
        if (!wcRef) wcRef = GetComponent<WeaponController>();
        // (the one in his hands: a gun carried on his back is active too, and stays a child of his hand)
        var held = wcRef ? wcRef.GunFor(wcRef.current == 3 ? 4 : wcRef.current == 4 ? 3 : wcRef.current) : null;
        for (int i = 0; i < guns.Length; i++) if (guns[i] && guns[i].gameObject.activeInHierarchy && (!held || guns[i] == held)) { gun = guns[i]; model = models[i]; break; }
        if (!handR) handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        bool on = gun && model && handR && !player.frozen && !player.Swimming && gun.parent == handR && ScriptW < 0.5f
            // the clip has the arms: reloading, throwing, vaulting, getting down or up, crawling
            && !player.ArmsBusy && !player.Vaulting && player.StanceBusy <= 0 && !(player.prone && player.Speed > 0.15f);
        shoulderW = Mathf.MoveTowards(shoulderW, on ? 1 : 0, dt * 5f);
        if (easedGun) { if (holdSet && easedGun == gun && gun.parent == handR) { easedGun.localPosition = holdPos; easedGun.localRotation = holdRot; } easedGun = null; }        // (the gun back to its own place in the hand: the wrist's ease below turns the hand under it)
        if (!on || shoulderW < 0.01f) { LastButtGap = -1; return; }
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
        }
        carryT = Mathf.MoveTowards(carryT, player.Sprinting ? 1 : 0, dt / 0.22f);
        aimT = Mathf.MoveTowards(aimT, player.aiming && !player.Sprinting ? 1 : 0, dt / 0.16f);
        float carry = Mathf.SmoothStep(0, 1, carryT), w = Mathf.SmoothStep(0, 1, shoulderW);
        float sights = Mathf.SmoothStep(0, 1, aimT) * (1 - carry), ready = w * (1 - carry);
        Vector3 fwd = transform.forward, right = transform.right, up = Vector3.up;
        // his right eye, in the head's frame: measured once with the head as the clip holds it (upright)
        if (head && !eyeSet)
        {
            eyeSet = true; Transform top = null;
            foreach (var t in head.GetComponentsInChildren<Transform>()) if (t.name.Contains("HeadTop")) { top = t; break; }
            float h = top ? Mathf.Max(0.12f, Vector3.Dot(top.position - head.position, up)) : 0.19f;
            eyeLocal = head.InverseTransformPoint(head.position + up * (h * 0.42f) + fwd * 0.085f + right * 0.032f);
            // his own eyes, where they are on his own head (Tools/hero_head.py finds the irises on the mesh, bind pose):
            // the guess above put the eye where the soldier's would be, and his head is not set square on that neck
            foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.sharedMesh || r.sharedMesh.name != "PlayerBody") continue;
                int bi = System.Array.IndexOf(r.bones, head); if (bi < 0) continue;
                var bp = r.sharedMesh.bindposes[bi];
                Vector3 e1 = bp.MultiplyPoint3x4(new Vector3(0.0032f, 1.6860f, 0.1035f)), e2 = bp.MultiplyPoint3x4(new Vector3(-0.0507f, 1.6863f, 0.0750f));
                bool firstRight = Vector3.Dot(head.TransformVector(e1 - e2), right) > 0;
                var guess = eyeLocal; eyeLocal = firstRight ? e1 : e2; eyeLeftLocal = firstRight ? e2 : e1; eyesMeasured = true;
                EyeSource = $"his eyes from his own mesh ({Vector3.Distance(head.TransformPoint(guess), head.TransformPoint(eyeLocal)) * 100f:F1} cm from the guess)";
            }
        }
        // where he is looking (the body may still be turning to it)
        var look = rig ? Quaternion.Euler(rig.pitch, rig.yaw, 0) : transform.rotation;
        var aim = Quaternion.AngleAxis(Mathf.Lerp(9f, 0f, sights), look * Vector3.right) * (look * Vector3.forward);       // low ready when not on the sights
        var carryDir = (up * 0.72f + fwd * 0.66f - right * 0.06f).normalized;        // muzzle up and forward, a touch in towards the centre line
        var dir = Vector3.Slerp(aim, carryDir, carry).normalized;
        var rot = Quaternion.LookRotation(dir, Vector3.Slerp(up, -fwd * 0.6f + up * 0.6f, carry)) * Quaternion.Euler(0, 0, Mathf.Lerp(-4f, -18f, carry));
        // on the sights the firing shoulder comes up into the stock a little (the collarbone, 6 deg)
        var clavR = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
        if (clavR) clavR.rotation = Quaternion.AngleAxis(9f * sights * w, fwd) * clavR.rotation;
        // the pocket of the right shoulder; for the carry the heel of the stock rides on top of it
        var pocket = armR.position - right * 0.075f + fwd * 0.07f - up * 0.015f;     // inside the shoulder joint, between it and the collarbone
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
        float under = Mathf.Lerp(0.05f, 0f, sights);
        // his face square to where he aims (his head sits turned on the soldier's neck, and the rifle clips turn it more)
        FaceOff = 0;
        if (head && eyesMeasured)
        {
            var across = Vector3.ProjectOnPlane(head.TransformVector(eyeLocal - eyeLeftLocal), up); var want = Vector3.Cross(up, Vector3.ProjectOnPlane(dir, up));
            FaceOff = Vector3.SignedAngle(across, want, up);
            float yw = Mathf.Clamp(FaceOff, -40f, 40f) * w * (1 - carry);
            if (neck) neck.rotation = Quaternion.AngleAxis(yw * 0.4f, up) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(yw * (neck ? 0.6f : 1f), up) * head.rotation;
        }
        var eye = head ? head.TransformPoint(eyeLocal) : transform.position + up * 1.7f;
        if (head)
        {
            var d0 = Vector3.ProjectOnPlane(eye - sightW, dir);
            float needDown = Mathf.Max(0, Vector3.Dot(d0, gunUp) - under - 0.04f), needRight = Mathf.Max(0, -Vector3.Dot(d0, gunRight) - 0.03f);
            // only on the sights; at the ready the head stays up and looks over them (Dec 2026: 15 deg of roll at the
            // ready, and the head lay on his shoulder as if his neck were broken)
            float a = Mathf.Clamp(Mathf.Atan2(needDown, 0.13f) * Mathf.Rad2Deg, 0, 21f) * sights * w, b = Mathf.Clamp(Mathf.Asin(Mathf.Clamp01(needRight / 0.18f)) * Mathf.Rad2Deg, 0, 12f) * sights * w;
            if (neck) neck.rotation = Quaternion.AngleAxis(a * 0.55f, right) * Quaternion.AngleAxis(-b * 0.5f, fwd) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(a * (neck ? 0.45f : 1f), right) * Quaternion.AngleAxis(-b * (neck ? 0.5f : 1f), fwd) * head.rotation;
            var eyeBefore = eye; eye = head.TransformPoint(eyeLocal);
            HeadSolve = $"head down {a:F0} rolled {b:F0} deg for {needDown * 100f:F1} cm down, {needRight * 100f:F1} cm to the right; the eye moved {Vector3.Dot(eye - eyeBefore, gunRight) * 100f:+0.0;-0.0} cm right, {Vector3.Dot(eye - eyeBefore, gunUp) * 100f:+0.0;-0.0} up; the eye {Vector3.Dot(eye - head.position, right) * 100f:+0.0;-0.0} cm right of the head bone; his face was {FaceOff:F0} deg off his aim; {EyeSource}";
        }
        // the rifle up to the eye by at most 7 cm at the ready, 14 on the sights; across towards it only on the sights
        // and by at most 5 cm (Dec 2026: taken all the way across, the butt left the shoulder for his breastbone)
        var toEye = Vector3.ProjectOnPlane(eye - sightW, dir) - gunUp * under;
        var shift = (gunUp * Mathf.Clamp(Vector3.Dot(toEye, gunUp), -0.05f, Mathf.Lerp(0.085f, 0.14f, sights))
                   + gunRight * (Mathf.Clamp(Vector3.Dot(toEye, gunRight), -0.05f, 0.05f) * sights)) * (1 - carry);
        gunPos += shift;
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
                float push = Mathf.Min(-clear, 0.10f) * w; gunPos += outw * push; GunTorsoPushes++;
                SegClosest(t0, t1, g0 + outw * push, g1 + outw * push, out pt, out pg); clear = Vector3.Distance(pt, pg) - TrunkRadius;
            }
            GunTorsoClear = Mathf.Min(GunTorsoClear, clear);
        }
        // the right hand goes where it has to be for the rifle to lie like that
        var handRot = rot * Quaternion.Inverse(gunLocalRot);
        var handPos = gunPos - handRot * Vector3.Scale(gunLocalPos, handR.lossyScale);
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
        TwoBone(armR, foreR, handR, Vector3.Lerp(handR.position, handPos, w), poleR);
        handR.rotation = Quaternion.Slerp(handR.rotation, handRot, w);
        // The firing hand gives a little round the grip (Dec 2026, measured with the probe alone driving him: at the ready his
        // firing wrist stood 32 deg sideways and on the way to the sights 34, a wrist gives 20-30; tucking the elbow further
        // only moved the break into the elbow's angle - the two always add to about 60). The hand itself turns in the plane of
        // its palm, about the middle of the palm where it holds the grip, by what the wrist has over 26 deg and at most 6: the
        // fist stays on the grip, the wrist moves under a centimetre, and the arm is laid again to the new wrist.
        WristEase = 0;
        if (WristGive > 0 && midR && w > 0.5f)
        {
            if (!idxR) idxR = anim.GetBoneTransform(HumanBodyBones.RightIndexProximal); if (!litR) litR = anim.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            if (idxR && litR)
            {
                var hd2 = (midR.position - handR.position).normalized; var pn2 = Vector3.Cross(hd2, (idxR.position - litR.position).normalized).normalized;
                var fp2 = Vector3.ProjectOnPlane((handR.position - foreR.position).normalized, pn2); float side2 = Vector3.Angle(fp2, hd2);
                float give = Mathf.Clamp(side2 - 26f, 0f, WristGive) * Mathf.InverseLerp(0.5f, 1f, w);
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
        ikW = Mathf.MoveTowards(ikW, player.Sprinting ? 0 : 1, dt * 5f);
        if (ikW > 0.01f) Support(model, Mathf.SmoothStep(0, 1, ikW) * w, right, up, fwd);
        else SupportGap = -1;
        Stance(gun, plateLocal, eye, right, up, fwd, shift);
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
        string Wrist(Transform fore, Transform hand, HumanBodyBones mid, HumanBodyBones idx, HumanBodyBones lit, out float side)
        {
            side = -1; Transform m = anim.GetBoneTransform(mid), i = anim.GetBoneTransform(idx), l = anim.GetBoneTransform(lit);
            if (!m || !i || !l) return "?";
            var hd = (m.position - hand.position).normalized; var pn = Vector3.Cross(hd, (i.position - l.position).normalized).normalized;
            var f = (hand.position - fore.position).normalized; var fp = Vector3.ProjectOnPlane(f, pn);
            side = Vector3.Angle(fp, hd); return $"{side:F0} sideways {Vector3.Angle(f, fp):F0} bent";
        }
        string wl = Wrist(foreL, handL, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal, out WristL);
        string wr = Wrist(foreR, handR, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal, out WristR);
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
        Vector3 n = model.TransformDirection(new Vector3(0.30f, 0.954f, 0)).normalized;                 // palm normal, towards the gun
        Vector3 contact = model.TransformPoint(hgC + new Vector3(-hgR.x * 0.30f, -hgR.y * 0.954f, 0)) - n * 0.006f;      // owner, Dec 2026: the palm UNDER the handguard, so the elbow can hang below it against the ribs (on its lower left the forearm had to come down at it from shoulder height)
        Vector3 across = model.TransformDirection(new Vector3(0.954f, -0.30f, 0)).normalized;           // round under the handguard
        Vector3 aF = Vector3.ProjectOnPlane(across * 0.40f + model.forward * 0.92f, n).normalized;    // the fingers, angled forward (Dec 2026: at 30 deg the wrist was broken 50 deg to meet the forearm)
        if (!midL || !idxL || !litL) { TwoBone(armL, foreL, handL, Vector3.Lerp(handL.position, contact - n * 0.03f, k), -right * 0.55f - up - fwd * 0.2f); return; }
        float palmLen = Vector3.Distance(midL.position, handL.position);
        float reach = (Vector3.Distance(foreL.position, armL.position) + Vector3.Distance(handL.position, foreL.position)) * 0.985f;
        // 1) the wrist where the palm then lies on the contact point; the elbow down and a little out
        var wrist = contact - aF * palmLen * 0.62f - n * 0.018f;
        // out of reach: the support shoulder comes forward (the collarbone, up to 14 deg), then the hand takes the
        // handguard further back, up to 9 cm, towards the receiver - never the arm locked straight
        var clav = anim.GetBoneTransform(HumanBodyBones.LeftShoulder);
        if (clav && Vector3.Distance(armL.position, wrist) > reach)
        {
            var c2a = armL.position - clav.position; var ax2 = Vector3.Cross(c2a, fwd).normalized;
            float need = Vector3.Distance(armL.position, wrist) - reach, ang = Mathf.Min(14f, need / Mathf.Max(0.05f, c2a.magnitude) * Mathf.Rad2Deg);
            clav.rotation = Quaternion.AngleAxis(ang * k, ax2) * clav.rotation;
        }
        // and the elbow is given a bend: the hand slides back along the handguard (up to 9 cm) until the arm is no more
        // than 9/10 of its reach - not locked out straight at shoulder height (Dec 2026)
        for (int step = 1; step <= (heavyT > 0.5f ? 22 : 9) && Vector3.Distance(armL.position, wrist) > reach * 0.86f; step++)       // (the machine gun's handguard is further out than his arm: the hand comes back under the receiver, ahead of the box, as far as 22 cm)
        {
            contact -= model.forward * 0.01f; wrist -= model.forward * 0.01f;
        }
        // the elbow down and behind the wrist on the line of the hand, so the forearm runs straight on into it
        float l2 = Vector3.Distance(handL.position, foreL.position);
        var elbowWant = wrist - aF * l2;
        TwoBone(armL, foreL, handL, Vector3.Lerp(handL.position, wrist, k), (elbowWant - armL.position).normalized * 0.5f - up * 1.0f);     // (the support elbow under the rifle and in, not winged out level with the shoulder)
        // 2) the hand turned: fingers along aF, palm onto the handguard
        Vector3 curF = (midL.position - handL.position).normalized, curAx = (idxL.position - litL.position).normalized;
        var curPalm = -Vector3.Cross(curF, curAx).normalized;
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
            var thumbWant = (model.forward * 0.85f + across * -0.25f + n * 0.2f).normalized;          // along the left side, at the target
            var cur = th[1].position - th[0].position;
            th[0].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, thumbWant), k) * th[0].rotation;
        }
        // how far the palm is from the handguard's skin (HeroProbe: under 1.5 cm)
        var palmAt = handL.position + (midL.position - handL.position) * 0.62f - Vector3.Cross((midL.position - handL.position).normalized, (idxL.position - litL.position).normalized).normalized * 0.018f;
        SupportGap = Vector3.Distance(palmAt, contact);
        SupportInfo = $"handguard at {hgC.ToString("F3")} half {hgR.ToString("F3")} ({hgHits} pts), model scale {model.lossyScale.x:F3}, reach {Vector3.Distance(foreL.position, armL.position) + Vector3.Distance(handL.position, foreL.position):F3} m, shoulder to wrist target {Vector3.Distance(armL.position, wrist):F3} m, wrist off target {Vector3.Distance(handL.position, wrist) * 100f:F1} cm, palm length {palmLen:F3}";
    }

    void MeasureHandguard(Transform model)
    {
        hgModel = model;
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
