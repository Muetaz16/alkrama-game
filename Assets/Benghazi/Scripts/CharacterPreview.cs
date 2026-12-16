using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The man on show on the "character and uniform" screen (owner, Dec 2026): ONE MAN, six roles and the uniforms that
// change on him - so the player sees what he is putting on before the stage, not a line of text.
// A copy of the player's own body (the same mesh, rig and weights - nothing of his is touched) stands on a turntable
// far above the map, like the weapons in the armoury (WeaponPreview), and is photographed into a texture only while
// the screen asks for it. The copy carries no script of the player's: it only plays the animator's standing state.
// What it wears comes through SoldierUniform.Dress, the same call that dresses the body and the first-person arms.
public static class CharacterPreview
{
    static Transform root, pivot; static Camera cam, maskCam; static RenderTexture rt, maskRt, outRt; static Material alphaMat; static Keeper keeper; static GameObject man; static Animator anim;
    static int kindOn = -1, rolledOn = -1;
    static readonly Vector3 Home = new(60f, 1500f, 0);
    const float Fov = 15f;
    /// <summary>For the tests: what the copy is made of, and the sheets it has on.</summary>
    public static string Info = "", Worn = "";

    // He stands as the player stands: every joint and every piece of kit of the copy is put, each frame it is on show,
    // where the player's own is (after his body has been posed: PlayerBodyPose 200, HeroLight 250, DiverIntro 500) -
    // so the hands close on the weapon exactly as they do in the stage, and the weapon in them is the one he holds.
    static Transform[] from, to; static Renderer[] rFrom, rTo;
    public static bool Mirrors => from != null && to != null && from.Length == to.Length && from.Length > 0;

    // AT EASE (owner, Dec 2026: "fix the hands"). In the menu the game is stopped and the player's body has not taken
    // the rifle up - its hands stood open about a rifle they did not hold. On show he stands at ease instead: arms down
    // at his sides, wrists straight, fingers softly curled, nothing in his hands. Only the copy's arm joints are turned,
    // from the rest pose the mesh was skinned in (its bind poses); what hangs from an arm bone but is no bone (the slung
    // weapons) is put back where it was.
    static WeaponController srcWc; static readonly System.Collections.Generic.Dictionary<Transform, Transform> map = new();
    static readonly Transform[][] arm = { new Transform[4], new Transform[4] };              // shoulder, upper arm, forearm, hand; left then right
    static readonly Transform[][,] finger = { new Transform[5, 3], new Transform[5, 3] };
    static Transform spineB, chestB, upperChestB, neckB, headB;
    static TacticalBreath.Sample liveBreath;
    static readonly System.Collections.Generic.List<(Transform t, Quaternion rest)> chain = new(), trunk = new();
    static readonly System.Collections.Generic.List<Transform> loose = new(); static Vector3[] loosePos; static Quaternion[] looseRot;
    public static string EaseInfo = "";

    static void BuildEase(Animator src)
    {
        chain.Clear(); trunk.Clear(); loose.Clear(); EaseInfo = "not built";
        var smr = man.GetComponentInChildren<SkinnedMeshRenderer>(true); if (!smr || !smr.sharedMesh) return;
        var bones = smr.bones; var bind = smr.sharedMesh.bindposes; if (bones.Length != bind.Length) return;
        var idx = new System.Collections.Generic.Dictionary<Transform, int>(); for (int i = 0; i < bones.Length; i++) if (bones[i]) idx[bones[i]] = i;
        Transform B(HumanBodyBones b) { var t = src.GetBoneTransform(b); return t && map.TryGetValue(t, out var c) ? c : null; }
        for (int s = 0; s < 2; s++)
        {
            arm[s][0] = B(s == 0 ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder); arm[s][1] = B(s == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            arm[s][2] = B(s == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); arm[s][3] = B(s == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            int f0 = (int)(s == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
            for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) finger[s][f, j] = B((HumanBodyBones)(f0 + f * 3 + j));
            if (!arm[s][1] || !arm[s][2] || !arm[s][3]) { chain.Clear(); trunk.Clear(); loose.Clear(); return; }
            // (owner, 9 Dec 2026: "shrunk, the shoulders pressed in, the arms stuck to the trunk" - the copy took the player's
            // collarbones and chest as he holds a rifle in the stage, rolled forward, and only the arm below was stood at
            // ease. The collarbones and the chest go back to the rest pose too, and are then squared: see AtEase)
            if (arm[s][0] && idx.TryGetValue(arm[s][0], out int ci) && arm[s][0].parent && idx.TryGetValue(arm[s][0].parent, out int cpi)) trunk.Add((arm[s][0], (bind[cpi] * bind[ci].inverse).rotation));
            if (s == 0)
            {
                spineB = B(HumanBodyBones.Spine); chestB = B(HumanBodyBones.Chest); upperChestB = B(HumanBodyBones.UpperChest);
                neckB = B(HumanBodyBones.Neck); headB = B(HumanBodyBones.Head);
                foreach (var hb in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head })
                { var tb = B(hb); if (tb && idx.TryGetValue(tb, out int ti) && tb.parent && idx.TryGetValue(tb.parent, out int tpi)) trunk.Add((tb, (bind[tpi] * bind[ti].inverse).rotation)); }
            }
            foreach (var t in arm[s][1].GetComponentsInChildren<Transform>(true))
            {
                if (idx.TryGetValue(t, out int bi)) { if (t.parent && idx.TryGetValue(t.parent, out int pi)) chain.Add((t, (bind[pi] * bind[bi].inverse).rotation)); }
                else if (t.parent && idx.ContainsKey(t.parent)) loose.Add(t);
            }
        }
        loosePos = new Vector3[loose.Count]; looseRot = new Quaternion[loose.Count];
        EaseInfo = $"{chain.Count} arm joints and {trunk.Count} of the chest and collarbones from their rest pose, {loose.Count} things hanging from them kept in place";
    }

    static void Aim(Transform bone, Transform child, Vector3 dir) { if (bone && child) bone.rotation = Quaternion.FromToRotation(child.position - bone.position, dir) * bone.rotation; }

    static void AtEase()
    {
        if (chain.Count == 0) return;
        for (int i = 0; i < loose.Count; i++) if (loose[i]) loose[i].GetPositionAndRotation(out loosePos[i], out looseRot[i]);
        foreach (var (t, rest) in trunk) if (t) t.localRotation = rest;
        foreach (var (t, rest) in chain) if (t) t.localRotation = rest;
        Vector3 R = man.transform.right, U = man.transform.up, F = man.transform.forward;
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? -1f : 1f; var a = arm[s];
            // THE STANCE (owner, 9 Dec 2026, his picture: a fighter standing easy - shoulders broad and a little back, the
            // arms hanging clear of the trunk, the elbow a touch bent, the hand by the trouser seam with its palm to the
            // thigh and the thumb forward). The collarbone squared: up 8 deg and back 6 from its rest, so the shoulder
            // does not slope and the chest opens. The upper arm 15 deg out from the vertical - air between the arm and
            // the carrier's side - and a shade back; the forearm back in toward the thigh and forward, the elbow bent.
            if (a[0]) { var cd = (a[1].position - a[0].position).normalized; Aim(a[0], a[1], (cd + U * 0.14f - F * 0.10f).normalized); }
            Aim(a[1], a[2], -U + R * side * 0.26f - F * 0.04f);
            Aim(a[2], a[3], -U + R * side * 0.06f + F * 0.15f);
            var fg = finger[s]; var hand = a[3]; var idxK = fg[1, 0]; var litK = fg[4, 0]; var midK = fg[2, 0];
            if (!idxK || !litK || !midK) continue;
            Vector3 axis = (idxK.position - litK.position).normalized, along = (midK.position - hand.position).normalized;
            var palm = Vector3.Cross(along, axis).normalized;
            // (which of the two it is: the thumb's root is on the palm's side of the hand's plane or level with it; at his side the palm faces his thigh)
            if (Vector3.Dot(palm, -R * side) < 0) palm = -palm;
            // the wrist's turn set outright (it was left to fall where the arm's turns put it, and the back of the hand came
            // round to the lens, the fingers behind the glove): the palm to the thigh and a little forward, the turn shared
            // between the forearm and the hand so neither twists like a wrung cloth
            Vector3 fa = (a[3].position - a[2].position).normalized, want = (-R * side + F * 0.35f).normalized;
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, fa), Vector3.ProjectOnPlane(want, fa), fa); roll = Mathf.Clamp(roll, -40f, 40f);
            a[2].rotation = Quaternion.AngleAxis(roll * 0.5f, fa) * a[2].rotation; a[3].rotation = Quaternion.AngleAxis(roll * 0.5f, fa) * a[3].rotation;
            axis = (idxK.position - litK.position).normalized; along = (midK.position - hand.position).normalized; palm = Vector3.Cross(along, axis).normalized;
            if (Vector3.Dot(palm, -R * side) < 0) palm = -palm;
            // the fingers all but straight - a hand at rest, each finger whole out of the glove (owner, 9 Dec 2026, his close
            // pictures of the glove): the thumb as it is, the others curled 10, 14 and 7 degrees, the little finger most
            for (int f = 1; f < 5; f++)
            {
                var p0 = fg[f, 0]; if (!p0) continue; var tip = fg[f, 2] ? fg[f, 2] : fg[f, 1] ? fg[f, 1] : p0; if (tip == p0) continue;
                float c = 0.85f + 0.08f * f;
                var before = p0.rotation; p0.rotation = Quaternion.AngleAxis(30f, axis) * before;
                float plus = Vector3.Dot(tip.position - p0.position, palm); p0.rotation = Quaternion.AngleAxis(-30f, axis) * before;
                float minus = Vector3.Dot(tip.position - p0.position, palm); p0.rotation = before;
                float sgn = plus >= minus ? 1f : -1f;
                for (int j = 0; j < 3; j++) if (fg[f, j]) fg[f, j].rotation = Quaternion.AngleAxis((j == 0 ? 10f : j == 1 ? 14f : 7f) * c * sgn, axis) * fg[f, j].rotation;
            }
        }
        // Upright Special Forces cervical balance: neutralize Mixamo rest-pose neck forward lean
        // while keeping the head & gaze dead-level (0 deg pitch) and bringing the nape cleanly to the back collar.
        if (neckB) neckB.rotation = Quaternion.AngleAxis(-4.5f, R) * neckB.rotation;
        if (headB) headB.rotation = Quaternion.AngleAxis(4.5f, R) * headB.rotation;
        // Living tactical breathing, clavicle rise, subtle weight balance & calm watchful micro-glance on the preview hero
        float gazeK = 1f - Mathf.SmoothStep(0f, 1f, zoom) * 0.72f;
        liveBreath = TacticalBreath.Evaluate(Time.unscaledTime, seed: CharacterRoster.Selected * 1.37f, exertion: 0.08f, gazeScale: gazeK);
        TacticalBreath.ApplyToUpperBody(man.transform, spineB, chestB, upperChestB, arm[0][0], arm[1][0], neckB, headB, in liveBreath, intensity: 1.0f, shoulderWeight: 1.0f);
        for (int i = 0; i < loose.Count; i++) if (loose[i]) loose[i].SetPositionAndRotation(loosePos[i], looseRot[i]);
    }

    // AT THE READY (owner, 10 Dec 2026, the AAA brief: "the rifle in his hands on its sling at 45 degrees, low ready"): the
    // butt by his right breast, outboard of the knife on the carrier, the muzzle down and to his left, in front of his
    // left hip; the right hand on the pistol grip with the index finger straight along the receiver, off the trigger;
    // the left hand under the handguard, the elbows down. Only the copy is posed; the gun keeps its own seat in the right
    // hand (the player's: the same grip as in the stage), and is laid with the hand. Off with ReadyWanted = false.
    public static bool ReadyWanted = true;
    // (owner, 12 Dec 2026, with a photograph of a soldier at the ready: the gun lies ACROSS his chest at 40-45 deg, the butt
    //  high on the right of his chest, the muzzle down to his left hip, close to the carrier - not out toward the lens, as
    //  the forward low ready of 11 Dec had it, which the lens saw as a gun stood upright at his right side)
    // Reference-locked to real soldier photo (Reference Image 7: ~45° diagonal across chest):
    // Buttstock high on right pectoral/collarbone, right hand at mid-chest on pistol grip (ONLY index finger on trigger),
    // left hand seated squarely underneath FORWARD wooden handguard / gas tube (or around G36 vertical foregrip)!
    public static Vector3 ReadyButt = new(0.152f, 1.500f, 0.160f), ReadyDir = new(-0.67f, -0.71f, 0.19f);
    public static string ReadyInfo = "";
    /// <summary>For the probes: the head the man on show wears, and how often it was put on him.</summary>
    public static string CopyHead = ""; public static int HeadsPutOnCopy; static string headWant; static GameObject headMan;
    static Animator srcAnim; static Transform readyGun, readySrc, copySheath;
    // HIS SLINGS ON SHOW (owner, 10 Dec 2026: "the sling in the uniform's camo"; then "the slings on the man on show are
    // off"): the straps are drawn on the player's root as the stage poses him, so a copy of those meshes stood 5-10 cm off
    // the copy's shoulders as loops. Now Slings lays its own straps on the copy (Slings.Mirror: the player's measure, the
    // copy's bones and guns), ticked here after the copy is posed - at ease or at the ready, they lie on him.
    static Slings slingMirror;
    static void CopySlings(Slings sl, Transform body)
    {
        if (slingMirror) { foreach (Transform c in slingMirror.transform) if (c.name.StartsWith("Sling ")) Object.Destroy(c.gameObject); Object.Destroy(slingMirror); }
        slingMirror = sl ? Slings.Mirror(sl, man, t => map.TryGetValue(t, out var c) ? c : null) : null;
    }
    public static bool SlingsOnShow = true;
    public static int SlingsShownOnShow => slingMirror ? slingMirror.ShownHere : 0;
    /// <summary>For the probes: how far the straps on the man on show are off him (Slings.Clearance).</summary>
    public static string SlingClearanceOnShow => slingMirror ? slingMirror.Clearance() : "";
    static void FollowSlings(int heldSlot)
    {
        if (!slingMirror) return;
        if (!SlingsOnShow) { foreach (var r in slingMirror.GetComponentsInChildren<MeshRenderer>()) if (r.name.StartsWith("Sling ") && r.enabled) r.enabled = false; return; }
        slingMirror.ReadyStrapOnly = readyGun;
        slingMirror.Tick();
    }
    static readonly Transform[] keepG = new Transform[5]; static readonly Vector3[] keepP = new Vector3[5]; static readonly Quaternion[] keepR = new Quaternion[5];
    // the knife in its sheath on his carrier on show (in the menu the player counts as in first person, where it is not drawn)
    static void SeatCopyKnife()
    {
        if (!srcWc || srcWc.current == 2) return;
        var sk = srcWc.GunFor(2); if (!sk || !map.TryGetValue(sk, out var ck)) return;
        if (!copySheath) foreach (var t in man.GetComponentsInChildren<Transform>(true)) if (t.name == "chest knife sheath") { copySheath = t; break; }
        if (!copySheath) return;
        if (!ck.gameObject.activeSelf) ck.gameObject.SetActive(true);
        foreach (var r in ck.GetComponentsInChildren<Renderer>(true)) if (r.shadowCastingMode != ShadowCastingMode.On) r.shadowCastingMode = ShadowCastingMode.On;
        foreach (var r in copySheath.GetComponentsInChildren<Renderer>(true)) if (r.shadowCastingMode != ShadowCastingMode.On) r.shadowCastingMode = ShadowCastingMode.On;
        BodyGear.SeatKnife(ck, copySheath);
    }
    static void Curl(Transform[,] fg, int s, int f, Vector3 axis, Vector3 palm, float a0, float a1, float a2)
    {
        var p0 = fg[f, 0]; if (!p0) return; var tip = fg[f, 2] ? fg[f, 2] : fg[f, 1] ? fg[f, 1] : p0; if (tip == p0) return;
        var before = p0.rotation; p0.rotation = Quaternion.AngleAxis(30f, axis) * before;
        float plus = Vector3.Dot(tip.position - p0.position, palm); p0.rotation = Quaternion.AngleAxis(-30f, axis) * before;
        float minus = Vector3.Dot(tip.position - p0.position, palm); p0.rotation = before;
        float sgn = plus >= minus ? 1f : -1f; float[] an = { a0, a1, a2 };
        for (int j = 0; j < 3; j++) if (fg[f, j]) fg[f, j].rotation = Quaternion.AngleAxis(an[j] * sgn, axis) * fg[f, j].rotation;
    }
    static void StraightenFinger(Transform[,] fg, int f, Vector3 targetDir, float tipCurlDeg = 0f, Vector3 curlAxis = default, Vector3 curlPalm = default)
    {
        targetDir.Normalize();
        for (int j = 0; j < 2; j++)
        {
            var b = fg[f, j];
            var nxt = fg[f, j + 1];
            if (!b || !nxt) continue;
            Vector3 cur = (nxt.position - b.position);
            if (cur.sqrMagnitude < 1e-7f) continue;
            b.rotation = Quaternion.FromToRotation(cur.normalized, targetDir) * b.rotation;
        }
        if (fg[f, 2])
        {
            fg[f, 2].localRotation = Quaternion.Slerp(fg[f, 2].localRotation, Quaternion.identity, 0.85f);
            if (tipCurlDeg > 1f && curlAxis.sqrMagnitude > 0.5f && fg[f, 1])
            {
                var before = fg[f, 2].rotation;
                fg[f, 2].rotation = Quaternion.AngleAxis(tipCurlDeg, curlAxis) * before;
                float pPlus = Vector3.Dot((fg[f, 2].rotation * Vector3.forward), curlPalm);
                fg[f, 2].rotation = Quaternion.AngleAxis(-tipCurlDeg, curlAxis) * before;
                float pMinus = Vector3.Dot((fg[f, 2].rotation * Vector3.forward), curlPalm);
                fg[f, 2].rotation = Quaternion.AngleAxis(pPlus >= pMinus ? tipCurlDeg : -tipCurlDeg, curlAxis) * before;
            }
        }
    }
    static void ReadyPose()
    {
        if (!readyGun.gameObject.activeSelf) readyGun.gameObject.SetActive(true);
        var sHand = srcAnim ? srcAnim.GetBoneTransform(HumanBodyBones.RightHand) : null; var aR = arm[1]; var aL = arm[0];
        if (!sHand || !aR[3] || !aL[3]) return;
        var rel = sHand.worldToLocalMatrix * readySrc.localToWorldMatrix;          // the gun in the right hand, as the player holds it
        var mt = man.transform; Vector3 U = Vector3.up;
        // his own frame from his shoulders (the copy's root may be turned or mirrored from the mesh's)
        Vector3 R = Vector3.ProjectOnPlane(aR[1].position - aL[1].position, U).normalized, F = Vector3.Cross(R, U);
        Vector3 Pt(Vector3 l) => mt.position + R * l.x + U * l.y + F * l.z;
        // the other long guns hang from the same hand bone: kept where they are
        int n0 = 0; for (int s = 0; s < 5; s++) { var sg = srcWc ? srcWc.GunFor(s) : null; if (sg && map.TryGetValue(sg, out var cg) && cg != readyGun && cg.IsChildOf(aR[3])) { keepG[n0] = cg; cg.GetPositionAndRotation(out keepP[n0], out keepR[n0]); n0++; } }
        BodyGear.MeasureLocal(readyGun, out var c, out var size);
        var sc = readyGun.lossyScale; float half = size.z * 0.5f / Mathf.Max(1e-4f, sc.z);
        // Heavy machine guns (PKM / M249) & long rifles (SVD) are carried lower & more horizontal across the lower chest/waist
        // so the long buttstock rests cleanly at the right ribs and NEVER rises up in front of the hero's face!
        bool isG36Top = srcWc && srcWc.current == 0 && GunFactory.G36;
        // Only slot 1 (SVD sniper) and slot 4 (Heavy GPMGs) use low-heavy carriage; slot 0 assault rifles (AK-47, AK-74, FAL, G36)
        // ALWAYS use the crisp high diagonal low-ready pose so the left hand reaches the forward gas tube/handguard/foregrip at 0.0 cm!
        bool longHeavy = srcWc && srcWc.current != 0;
        Vector3 useButt = isG36Top
            ? new Vector3(0.155f, 1.502f, 0.158f) // G36 carried cleanly on right chest at ~43° so black vertical foregrip sits DEAD-CENTER in left fist!
            : longHeavy
                ? new Vector3(0.135f, 1.275f, 0.148f) // Heavy GPMGs / SVD carried low & close to carrier so they NEVER clip face macro camera!
                : ReadyButt;
        Vector3 useDir = isG36Top
            ? new Vector3(-0.71f, -0.68f, 0.19f)
            : longHeavy
                ? new Vector3(-0.55f, -0.81f, 0.18f)
                : ReadyDir;
        // Organic breathing & weight-shift coupling: held weapon rides smoothly on the expanding chest & settles with soft inertia
        float massK = longHeavy ? 0.72f : 1.0f;
        useButt += new Vector3(
            liveBreath.weightX * 0.0038f,
            liveBreath.chest * 0.0092f * massK + liveBreath.gearLagLift * 0.55f,
            liveBreath.chest * 0.0044f * massK);
        var dir = (R * useDir.x + U * useDir.y + F * useDir.z).normalized;
        var breathTilt = Quaternion.AngleAxis(liveBreath.gearLagPitch * 0.65f * massK, R)
                       * Quaternion.AngleAxis(liveBreath.gearLagRoll * 0.55f * massK, U)
                       * Quaternion.AngleAxis(liveBreath.gearLagRoll * 0.35f * massK, F);
        dir = (breathTilt * dir).normalized;
        // its left side to his chest, its right side to the lens, the magazine down and a little to his right (the photograph)
        var upW = Vector3.ProjectOnPlane(Vector3.Cross(dir, F), dir).normalized; if (Vector3.Dot(upW, U) < 0f) upW = -upW;
        var gRot = Quaternion.LookRotation(dir, upW);
        var buttW = Pt(useButt);
        var gPos = buttW - gRot * Vector3.Scale(c - new Vector3(0, 0, half), sc);
        var gM = Matrix4x4.TRS(gPos, gRot, sc); var hM = gM * rel.inverse;
        Vector3 hPos = hM.GetColumn(3); var hRot = hM.rotation;
        // Cap upward slide to 8 cm max so long buttstocks never slide up across the hero's chin or face!
        float armR = Vector3.Distance(aR[1].position, aR[2].position) + Vector3.Distance(aR[2].position, aR[3].position);
        float over = Vector3.Distance(aR[1].position, hPos) - armR * 0.95f; ReadyShift = 0f;
        for (int it = 0; it < 20 && over > 0f && ReadyShift < 0.08f; it++)
        {
            var step = -dir * Mathf.Min(over, 0.008f); gPos += step; hPos += step; ReadyShift += step.magnitude;
            over = Vector3.Distance(aR[1].position, hPos) - armR * 0.95f;
        }
        // (owner, 11 Dec 2026: "the right hand closed on the pistol grip": the wrist was bent 117 deg off the forearm.) The hand's
        // turn is the player's own hold on the grip (rel: 23 deg at his wrist in the game), but the gun at the low ready is turned
        // otherwise to his body than at his aim, and the hand turned with it: the forearm in its line would have needed an elbow
        // 54 cm from a shoulder whose upper arm is 24. Now: the elbow on the circle the arm's two lengths allow, the one nearest
        // the hand's own line and low by the ribs; and gun and hand turned together about the grip, as far as is needed to
        // bring the wrist within 15 deg of that forearm (the gun keeps the hold, its line moves the least it must)
        Vector3 poleR = R * 0.18f - U * 1.0f - F * 0.35f; var kR = finger[1][2, 0]; WristDiag = "";
        if (kR)
        {
            Vector3 S = aR[1].position; float l1 = Vector3.Distance(S, aR[2].position), l2 = Vector3.Distance(aR[2].position, aR[3].position);
            var axL = aR[3].InverseTransformDirection(kR.position - aR[3].position).normalized; var axW = hRot * axL;
            float d = Mathf.Clamp(Vector3.Distance(S, hPos), Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f); var nn = (hPos - S).normalized;
            float x = (l1 * l1 - l2 * l2 + d * d) / (2f * d); float rr = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - x * x)); var cc = S + nn * x;
            var want = hPos - axW * l2;
            Vector3 best = Vector3.zero; float bestCost = float.MaxValue, bestAng = float.MaxValue;
            for (int k = 0; k < 72; k++)
            {
                var u0 = Vector3.ProjectOnPlane(U, nn).normalized; var u = Quaternion.AngleAxis(k * 5f, nn) * (-u0);
                var e = cc + u * rr;
                float drop = Vector3.Dot(e - S, U);
                if (drop > -0.17f) continue;          // keep right elbow firmly tucked low beside ribs (zero horizontal chicken-wing!)
                float outR = Mathf.Max(0f, Vector3.Dot(e - S, R) - 0.008f);
                float fwdF = Mathf.Max(0f, Vector3.Dot(e - S, F) - 0.005f);
                float ang = Vector3.Angle(axW, (hPos - e).normalized);
                float cost = ang + outR * 620f + fwdF * 150f;
                if (cost < bestCost) { bestCost = cost; bestAng = ang; best = e; }
            }
            if (bestCost < float.MaxValue)
            {
                var aStar = (hPos - best).normalized; float turn = Mathf.Clamp(bestAng - 15f, 0f, 20f);
                if (turn > 0f) { var q = Quaternion.AngleAxis(turn, Vector3.Cross(axW, aStar).normalized); hRot = q * hRot; }
                poleR = best - S;
                var sEl = srcAnim.GetBoneTransform(HumanBodyBones.RightLowerArm); var sK = srcAnim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                WristDiag = $"player's own wrist {Bend(sEl, sHand, sK):F0} deg; the hand's line {bestAng:F0} deg off the nearest forearm, gun and hand turned {turn:F0} deg about the grip; the elbow {Vector3.Dot(best - S, U) * 100f:F0} cm under the shoulder, {Vector3.Dot(best - S, R) * 100f:F0} cm out";
                ReadyRoll = turn;
            }
        }
        TwoBone(aR[1], aR[2], aR[3], hPos, poleR);
        aR[3].rotation = hRot;
        var g = aR[3].localToWorldMatrix * rel; readyGun.SetPositionAndRotation(g.GetColumn(3), g.rotation);
        var gr = readyGun.rotation;
        Vector3 gU = gr * Vector3.up, gRt = gr * Vector3.right, gF = gr * Vector3.forward;

        // Seat right (firing) hand flush around the pistol grip tang (eliminates any backward gap behind the wooden/polymer grip!)
        var gripRNode = GunFactory.Find(readyGun, "GripR");
        Vector3 gripSeatShift = gripRNode
            ? (gripRNode.position - readyGun.TransformPoint(new Vector3(0f, -0.048f, -0.008f))) * 0.55f + gF * 0.026f
            : (gF * 0.030f + gU * 0.006f);
        Vector3 hPosSeated = hPos + gripSeatShift;
        TwoBone(aR[1], aR[2], aR[3], hPosSeated, poleR);
        aR[3].rotation = hRot;
        // Keep weapon firmly anchored at its reference diagonal pose while the firing palm hugs the grip
        readyGun.SetPositionAndRotation(g.GetColumn(3), g.rotation);

        // Support (left) hand:
        //  - If weapon has a vertical foregrip (GripFore / Foregrip or G36): find its exact 3D center and wrap tightly around it!
        //  - Otherwise (AK-47 / AK-74 / FAL / SVD / all 5 GPMGs): grip FORWARD beneath the gas tube / wooden handguard
        //    (at z ~ +0.34m on AK, well AHEAD of the curved magazine at z ~ 0.18m — NEVER on the magazine or receiver!)
        var gFore = GunFactory.Find(readyGun, "GripFore") ?? GunFactory.Find(readyGun, "foregrip") ?? GunFactory.Find(readyGun, "Foregrip");
        bool isG36Rifle = srcWc && srcWc.current == 0 && GunFactory.G36;
        bool hasForegrip = (gFore && gFore.gameObject.activeInHierarchy) || isG36Rifle;
        var gl = (gFore && gFore.gameObject.activeInHierarchy) ? gFore : GunFactory.Find(readyGun, "GripL");
        Vector3 mark;
        if (gFore && gFore.gameObject.activeInHierarchy)
            mark = gFore.position;
        else if (isG36Rifle)
        {
            // Measure the actual black vertical foregrip cluster on the G36 mesh (lowest vertices ahead of the magazine!)
            Vector3 fgLocal = new Vector3(0f, -0.072f, 0.44f);
            float minY = 9f; Vector3 acc = Vector3.zero; int cnt = 0;
            var toGun = readyGun.worldToLocalMatrix;
            foreach (var mf in readyGun.GetComponentsInChildren<MeshFilter>(false))
            {
                var mm = mf.sharedMesh; if (!mm || !mm.isReadable) continue;
                var m2g = toGun * mf.transform.localToWorldMatrix;
                foreach (var vv in mm.vertices)
                {
                    var lp = m2g.MultiplyPoint3x4(vv);
                    if (lp.z > 0.22f && lp.z < 0.68f && Mathf.Abs(lp.x) < 0.045f && lp.y < minY) minY = lp.y;
                }
            }
            if (minY < -0.03f)
            {
                foreach (var mf in readyGun.GetComponentsInChildren<MeshFilter>(false))
                {
                    var mm = mf.sharedMesh; if (!mm || !mm.isReadable) continue;
                    var m2g = toGun * mf.transform.localToWorldMatrix;
                    foreach (var vv in mm.vertices)
                    {
                        var lp = m2g.MultiplyPoint3x4(vv);
                        if (lp.z > 0.22f && lp.z < 0.68f && Mathf.Abs(lp.x) < 0.045f && lp.y < minY + 0.075f)
                        { acc += lp; cnt++; }
                    }
                }
                if (cnt > 4) fgLocal = acc / cnt + new Vector3(0f, 0.022f, 0f);
            }
            mark = readyGun.TransformPoint(fgLocal);
        }
        else if (srcWc && srcWc.current == 0)
        {
            // Assault/battle rifles without foregrip (AK-47 / AK-74 / FAL): center of forward wooden handguard / gas tube!
            Vector3 hgLocal = new Vector3(0f, 0.006f, 0.345f);
            if (gl)
            {
                var glL = readyGun.InverseTransformPoint(gl.position);
                hgLocal = new Vector3(0f, Mathf.Max(glL.y, 0.004f), Mathf.Max(glL.z, 0.345f));
            }
            mark = readyGun.TransformPoint(hgLocal);
        }
        else if (gl)
            mark = gl.position;
        else
            mark = readyGun.TransformPoint(new Vector3(0f, 0.006f, 0.345f));

        // Exact biomechanically-aligned wrist & palm target for vertical foregrip vs forward gas-tube/handguard!
        var palmW = hasForegrip
            ? (gF * 0.72f - gRt * 0.68f).normalized      // palm hugs vertical foregrip; Cross(palmW, alongW) == +gU (index top, pinky bottom!)
            : (gU * 0.90f - gRt * 0.42f).normalized;     // palm cups directly underneath wooden handguard / gas tube!
        var alongW = hasForegrip
            ? Vector3.ProjectOnPlane(gF * 0.68f + gRt * 0.72f, palmW).normalized
            : Vector3.ProjectOnPlane(gRt * 0.42f + gF * 0.90f, palmW).normalized;

        var wrist = hasForegrip
            ? mark - alongW * 0.048f - palmW * 0.022f
            : mark - gU * 0.032f - gRt * 0.014f - gF * 0.026f;

        // Gentle natural left-clavicle reach assist (up to 14 deg) so left arm reaches forward handguard/foregrip comfortably
        float reach = Vector3.Distance(aL[1].position, aL[2].position) + Vector3.Distance(aL[2].position, aL[3].position);
        if (aL[0] && Vector3.Distance(aL[1].position, wrist) > reach * 0.86f)
        {
            var c2s = aL[1].position - aL[0].position;
            var toW = (wrist - aL[0].position).normalized;
            var clavRot = Quaternion.FromToRotation(c2s.normalized, Vector3.RotateTowards(c2s.normalized, toW, 14f * Mathf.Deg2Rad, 0f));
            aL[0].rotation = clavRot * aL[0].rotation;
        }
        int back = 0;
        while (back < 3 && Vector3.Distance(aL[1].position, wrist) > reach * 0.97f) { wrist -= gF * 0.01f; back++; }
        TwoBone(aL[1], aL[2], aL[3], wrist, -R * 0.16f - U * 1.0f - F * 0.22f);
        var fL = finger[0]; var fR = finger[1];
        if (fL[1, 0] && fL[4, 0] && fL[2, 0])
        {
            Vector3 along0 = (fL[2, 0].position - aL[3].position).normalized, axis0 = (fL[1, 0].position - fL[4, 0].position).normalized;
            var palm0 = -Vector3.Cross(along0, axis0).normalized;
            aL[3].rotation = Quaternion.LookRotation(alongW, palmW) * Quaternion.Inverse(Quaternion.LookRotation(along0, palm0)) * aL[3].rotation;
            Vector3 axis = (fL[1, 0].position - fL[4, 0].position).normalized, along = (fL[2, 0].position - aL[3].position).normalized;
            // Ensure curl direction ALWAYS bends INWARD toward the weapon surface (palmW), NEVER outward into empty air!
            var palmIn = Vector3.Cross(along, axis).normalized;
            if (Vector3.Dot(palmIn, palmW) < 0f) palmIn = -palmIn;
            if (hasForegrip)
                for (int f = 1; f < 5; f++) Curl(fL, 0, f, axis, palmIn, 66f + f * 2f, 92f + f * 2f, 52f);
            else
                for (int f = 1; f < 5; f++) Curl(fL, 0, f, axis, palmIn, 56f + f * 3f, 84f + f * 3f, 48f);
            // Left thumb: wrap snugly INWARD along the top/chest side of the gas tube or vertical foregrip (ZERO sticking-out thumb!)
            if (fL[0, 0])
            {
                Vector3 thumbLTarget = hasForegrip
                    ? mark + gU * 0.026f - gRt * 0.022f - gF * 0.012f
                    : mark + gU * 0.024f - gRt * 0.018f + gF * 0.048f;
                Vector3 toThumbL = (thumbLTarget - fL[0, 0].position).normalized;
                StraightenFinger(fL, 0, toThumbL, 20f, Vector3.Cross(palmIn, along).normalized, palmIn);
            }
        }
        if (fR[1, 0] && fR[4, 0] && fR[2, 0])
        {
            Vector3 axis = (fR[1, 0].position - fR[4, 0].position).normalized, along = (fR[2, 0].position - aR[3].position).normalized; var palm = Vector3.Cross(along, axis).normalized;
            // Trigger discipline (owner, 14 Dec 2026, as in the game): at the ready the index lies straight along the side of the
            // receiver, a finger's width over the trigger guard and outside it - not on the trigger (it was, from an older brief,
            // against this function's own words above); the middle, ring and little fingers round the grip, the thumb over it
            Vector3 frameLocal = gripRNode
                ? (readyGun.InverseTransformPoint(gripRNode.position) + new Vector3(0.019f, 0.064f, 0.090f))
                : new Vector3(0.019f, -0.002f, 0.074f);
            Vector3 frameW = readyGun.TransformPoint(frameLocal);
            Vector3 toFrame = (frameW - fR[1, 0].position).normalized;
            StraightenFinger(fR, 1, toFrame, 4f, axis, palm);
            for (int f = 2; f < 5; f++) Curl(fR, 1, f, axis, palm, 66f + f * 2f, 94f, 52f);
            if (fR[0, 0])
            {
                Vector3 thumbRTarget = gripRNode
                    ? gripRNode.position + gU * 0.030f - gRt * 0.022f + gF * 0.028f
                    : readyGun.TransformPoint(new Vector3(-0.022f, -0.020f, 0.024f));
                Vector3 toThumbR = (thumbRTarget - fR[0, 0].position).normalized;
                StraightenFinger(fR, 0, toThumbR, 18f, Vector3.Cross(palm, along).normalized, palm);
            }
        }
        // Back-slung secondary weapons follow the breathing chest & exhibit subtle damped inertial settle
        Vector3 pivotBack = chestB ? chestB.position : mt.position + U * 1.32f;
        Quaternion backSway = Quaternion.AngleAxis(liveBreath.gearLagPitch * 0.85f, R)
                            * Quaternion.AngleAxis(liveBreath.gearLagRoll * 0.80f, F);
        Vector3 backLift = U * (liveBreath.chest * 0.0052f + liveBreath.gearLagLift * 0.65f)
                         + R * (liveBreath.weightX * 0.0022f);
        for (int i = 0; i < n0; i++)
        {
            if (!keepG[i]) continue;
            Vector3 pOut = pivotBack + backSway * (keepP[i] - pivotBack) + backLift;
            Quaternion rOut = backSway * keepR[i];
            keepG[i].SetPositionAndRotation(pOut, rOut);
        }
        SeatCopyKnife();
        WristBendR = Bend(aR[2], aR[3], fR[2, 0]); WristBendL = Bend(aL[2], aL[3], fL[2, 0]);
        var lw = aL[3].position; ReadyInfo = $"root right . shoulders {Vector3.Dot(mt.right, R):F2}, slid back {back} cm, gun drawn up {ReadyShift * 100f:F0} cm; " + $"butt at {ReadyButt}, the gun {Vector3.Angle(dir, Vector3.ProjectOnPlane(dir, U)):F0} deg down; right hand {Vector3.Distance(aR[3].position, hPos) * 100f:F1} cm from its seat, left wrist {Vector3.Distance(lw, wrist) * 100f:F1} cm from the handguard, mark {(gl ? "found" : "none")}";
    }
    /// <summary>For the probes: how far each wrist is bent off the forearm's line at the ready (degrees).</summary>
    public static float WristBendR, WristBendL, ReadyRoll, ReadyShift; public static string WristDiag = "";
    static float Bend(Transform elbow, Transform wrist, Transform knuckle) => elbow && wrist && knuckle ? Vector3.Angle(wrist.position - elbow.position, knuckle.position - wrist.position) : -1f;
    static readonly MaterialPropertyBlock twinBlock = new();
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

    [DefaultExecutionOrder(600)]
    class Keeper : MonoBehaviour
    {
        public int lastAsked;
        void LateUpdate()
        {
            // nobody asked for the picture this frame or the last: stop photographing
            if (cam && cam.enabled && Time.frameCount > lastAsked + 2) cam.enabled = false;
            if (cam && cam.enabled) AdaptLight();
            // facing the lens, turning slowly a little either way: the front, and each side of the kit in turn
            // standing on his feet at rest: the animator's own parameters, which the player's scripts would have set
            if (Mirrors && cam && cam.enabled)
            {
                // Hold the weapon currently seated in the player's hand (ApplyLoadout ensures StartWeapon is held in menu!)
                Transform heldNow = null;
                int cur = srcWc ? srcWc.current : -1;
                int heldSlot = cur == 3 ? 4 : cur == 4 ? 3 : cur;
                var hf = srcWc ? srcWc.GunFor(heldSlot) : null; if (hf) map.TryGetValue(hf, out heldNow);
                bool ready = ReadyWanted && heldNow && hf && (cur == 0 || cur == 1 || cur == 3) && hf.childCount > 0;
                if (ready) { readyGun = heldNow; readySrc = hf; heldNow = null; } else readyGun = null;
                for (int i = 1; i < from.Length; i++)
                {
                    var f = from[i]; var t = to[i]; if (!f || !t) continue;
                    if (t == heldNow) { if (t.gameObject.activeSelf) t.gameObject.SetActive(false); continue; }
                    f.GetLocalPositionAndRotation(out var lp, out var lr); t.SetLocalPositionAndRotation(lp, lr);
                    if (t.localScale != f.localScale) t.localScale = f.localScale;
                    if (t.gameObject.activeSelf != f.gameObject.activeSelf && !(t.GetComponent<ParticleSystem>())) t.gameObject.SetActive(f.gameObject.activeSelf);
                }
                // Strictly hide any gun on the preview copy that is NOT in the player's selected loadout!
                if (srcWc && !HeroRoster.Unrestricted)
                {
                    for (int s = 0; s < 5; s++)
                    {
                        if (s == 2) continue;
                        var sg = srcWc.GunFor(s);
                        if (sg && map.TryGetValue(sg, out var cg) && !HeroRoster.Carries(BodyGear.WeaponOf(s)))
                            if (cg.gameObject.activeSelf) cg.gameObject.SetActive(false);
                    }
                }
                for (int i = 0; i < rFrom.Length; i++)
                {
                    if (!rFrom[i] || !rTo[i]) continue;
                    bool wantEn = rTo[i].name == "HeroLongCuffs" ? (rolledOn == 0 && rFrom[i].enabled) : rFrom[i].enabled;
                    if (rTo[i].enabled != wantEn) rTo[i].enabled = wantEn;
                }
                // (owner, 11 Dec 2026, the heads-and-collar brief, Ahmed's picture: a pale triangle of skin in his shirt's V, pale
                //  forearms under his dark face. His tone is the body renderer's property block (CharacterHeads.Wear), and a copy
                //  made with Instantiate does not carry a property block: the man on show had the sheet's own pale skin everywhere
                //  but his own head. Each skinned renderer of the copy now takes its player twin's block - his tone with it)
                // (owner, 12 Dec 2026, the Bazaza brief: "the old hero's dark-haired head still shows when Bazaza is chosen". The copy
                //  is made once, with whatever head the player had then - often none yet, his body's own head showing - and a hero
                //  chosen afterwards went onto the player, never onto the copy. Now every frame both wear the chosen man's head:
                //  the player's first (his body's tone with it, taken below), then the copy the same)
                // (only when the choice or the copy is new: another head put on him on purpose - the legends' parade - stays)
                var want = CharacterRoster.Current.head;
                if (want != headWant || man != headMan)
                {
                    headWant = want; headMan = man;
                    if (srcAnim && CharacterHeads.Worn(srcAnim.gameObject) != want) CharacterHeads.Wear(srcAnim.gameObject, want);
                    if (CharacterHeads.Worn(man) != want) { CharacterHeads.Wear(man, want); HeadsPutOnCopy++; }
                }
                CopyHead = CharacterHeads.Worn(man);
                // (15 Dec 2026, SetupProbe: a NullReferenceException in GetPropertyBlock when the menu gives way to the stage - a head
                //  put on the player afterwards destroys a renderer listed in rFrom when the copy was made; "is" still matches a destroyed one)
                for (int i = 0; i < rFrom.Length; i++) if (rFrom[i] && rFrom[i] is SkinnedMeshRenderer && rTo[i]) { rFrom[i].GetPropertyBlock(twinBlock); rTo[i].SetPropertyBlock(twinBlock); }
                AtEase();
                if (readyGun) ReadyPose(); else SeatCopyKnife();
                FollowSlings(cur == 3 ? 4 : cur == 4 ? 3 : cur);
            }
            if (pending.Count > 0) MakeThumb();
            else if (anim && anim.enabled) { anim.SetBool("Grounded", true); anim.SetBool("Crouch", false); anim.SetBool("Prone", false); anim.SetFloat("VelX", 0f); anim.SetFloat("VelZ", 0f); anim.SetFloat("AnimSpeed", 1f); }
            curYaw = !float.IsNaN(HoldYaw) ? HoldYaw : !float.IsNaN(userYaw) ? userYaw : 14f + Mathf.Sin(Time.unscaledTime * 0.45f) * 36f;
            if (pivot) pivot.localRotation = Quaternion.Euler(0, curYaw, 0);
            if (cam && cam.enabled && !aimed) PlaceLens(Time.unscaledDeltaTime);
            if (maskCam && cam)
            {
                maskCam.enabled = cam.enabled; maskCam.fieldOfView = cam.fieldOfView; maskCam.nearClipPlane = cam.nearClipPlane; maskCam.farClipPlane = cam.farClipPlane; maskCam.cullingMask = cam.cullingMask;
                if (cam.enabled) Composite(rt, maskRt, outRt);      // (last frame's pair: both drawn in the same frame, after this)
            }
        }
    }

    static void Stand()
    {
        root = new GameObject("Character preview stand").transform; root.position = Home;
        keeper = root.gameObject.AddComponent<Keeper>();
        pivot = new GameObject("Turntable").transform; pivot.SetParent(root, false);
        var cg = new GameObject("Character preview camera"); cg.transform.SetParent(root, false);
        cam = cg.AddComponent<Camera>();
        // a long lens at chest height: a standing man head to boot, proportions true
        cam.fieldOfView = Fov; cam.nearClipPlane = 0.5f; cam.farClipPlane = 16f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.030f, 0.034f, 0.040f, 1f);
        cam.allowHDR = Graded; cam.depth = -51; cam.enabled = false;
        float half = WholeHalf, dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        cg.transform.localPosition = new Vector3(0, WholeHeight + 0.06f, dist); cg.transform.LookAt(root.position + Vector3.up * WholeHeight);
        if (rt) rt.Release();
        // (owner, 10 Dec 2026, the AAA brief: "a sharper picture"): half again as fine where the graphics card has the memory for
        // it - 1200 x 1920, the picture's own size on a 1440p screen - and as it was on a phone or a small card (the brief asked
        // 2000 x 3200 with 8 x MSAA: 200 MB for one picture in a menu; this is 37)
        bool fine = !Application.isMobilePlatform && SystemInfo.graphicsMemorySize >= 3000;
        // Crisp 2K portrait resolution (1280 x 2048) on desktop GPUs
        rt = new RenderTexture(fine ? 1280 : 800, fine ? 2048 : 1280, 24, RenderTextureFormat.ARGB32) { name = "Character preview", antiAliasing = 4 };
        cam.targetTexture = rt;
        // NOTHING BEHIND HIM (owner, 11 Dec 2026, the cinema-polish brief: "the black square behind the player - make it
        // transparent, the city behind him"). The graded picture has no alpha to give - HDR in the pipeline's 32-bit buffer
        // (URP_PC) holds none, and 64-bit for the whole game to free one menu picture is not worth its cost - so a second
        // camera on the same lens draws him plain, no grade, on alpha 0; the two are put together (Resources/Look/PreviewAlpha):
        // the colour of the graded one, how much of him there is in each pixel from the plain one. Corner alpha 0.
        if (maskRt) maskRt.Release(); if (outRt) outRt.Release();
        maskRt = new RenderTexture(rt.width, rt.height, 24, RenderTextureFormat.ARGB32) { name = "Character preview mask", antiAliasing = 4 };
        outRt = new RenderTexture(rt.width, rt.height, 0, RenderTextureFormat.ARGB32) { name = "Character preview (alpha)" };
        var sh = Resources.Load<Shader>("Look/PreviewAlpha"); alphaMat = sh && sh.isSupported ? new Material(sh) : null;
        var mg = new GameObject("Character preview mask camera"); mg.transform.SetParent(cg.transform, false);
        maskCam = mg.AddComponent<Camera>(); maskCam.CopyFrom(cam); mg.transform.localPosition = Vector3.zero; mg.transform.localRotation = Quaternion.identity;
        maskCam.clearFlags = CameraClearFlags.SolidColor; maskCam.backgroundColor = new Color(0, 0, 0, 0); maskCam.allowHDR = false; maskCam.allowMSAA = true;
        maskCam.depth = -52; maskCam.enabled = false; maskCam.targetTexture = maskRt;
        { var md = maskCam.GetUniversalAdditionalCameraData(); md.SetRenderer(1); md.renderPostProcessing = false; md.antialiasing = AntialiasingMode.None; md.renderShadows = false; }
        // drawn without the stage's ambient occlusion (owner, 9 Dec 2026: the sides of his jaw dark whatever the lamps): its
        // reach (0.9 m, made for streets and rooms) is four heads wide, so on a man seen this close everything that turns
        // away from the lens - his cheeks, his jaw - went dark in hard wedges. The pipeline's second renderer is the
        // first without it (Settings/URP_Renderer_Preview); the stage keeps its own
        cam.GetUniversalAdditionalCameraData().SetRenderer(1);
        if (Graded) Grade();
        // the stage's sun stays out of his light (owner, 9 Dec 2026: the sides of his jaw dark however the lamps were set):
        // the stand hangs over the city in full sun, and the sun - from in front and above, far stronger than the lamps -
        // lit the middle of his face and left its sides in its own terminator. Off for this camera's frame only, on again after.
        if (!sunHooked) { sunHooked = true; RenderPipelineManager.beginCameraRendering += SunOff; RenderPipelineManager.endCameraRendering += SunOn; }
        // a warm key over the lens, a cold rim from behind that draws his outline, a low fill on the far side
        // (owner, 9 Dec 2026: "light his face better, take the black off his skin": the key came from far to the side with a
        // hard shadow and the fills were held down, so half his face went near black. The key now more in front, its
        // shadow softer, and a broad warm fill from the lens's side)
        lamps.Clear(); litFor = "?";
        Lamp(new Vector3(1.2f, 2.3f, 3.0f), new Color(1f, 0.955f, 0.90f), 4.6f, true);          // (owner, 7 Dec 2026: lit as a film would light a fighter's face - the key warmer and more from the side, the fills held down so his face has a lit side and a shaded one)
        Lamp(new Vector3(-1.6f, 2.1f, -2.3f), new Color(0.70f, 0.82f, 1f), 5.0f);
        // (owner, 9 Dec 2026: the sides of his cheeks and jaw stayed dark - the fills were in the middle, in front, and
        // URP lights a body with 4 lamps besides the sun, so of the five here the weakest was dropped anyway. Now two
        // fills from either side in front, at his jaw's height and a little under it - each lights its own side of the
        // jaw, together they fill the front and under the chin; the side away from the key a little stronger)
        // (the dark wedges on his jaw were the stage's ambient occlusion, not the lamps - see Stand: with it gone, the lamps
        // that had been pushed up against it washed him out flat; all back down, the key over the fills as a film lights a face)
        // (owner, Dec 2026, the documentary-look brief: "three-point light, key to fill 3:1 to 4:1"): the two fills together
        // were near the key's strength (2.4 + 1.4 against 4.6) - a flat, waxy face lit from everywhere. With the skin that
        // lets light in (CharacterSkin) the shaded side no longer goes to black at the turning line, so the fills come down:
        // the far one is the fill proper, the near one only opens the jaw under the key
        bool film = !LookStandard.Before;
        Lamp(new Vector3(-1.8f, 1.4f, 1.9f), new Color(1f, 0.95f, 0.88f), film ? 1.45f : 2.4f);
        Lamp(new Vector3(1.8f, 1.4f, 1.9f), new Color(1f, 0.94f, 0.87f), film ? 0.55f : 1.4f);
        // the catchlight (owner, 10 Dec 2026: "wet eyes, a light in them"): a small soft lamp just above the lens at his eyes'
        // height, too weak and too near to light anything but the wet of his eyes and lips - a point of light in each eye
        { Lamp(new Vector3(0.18f, 1.78f, 1.25f), new Color(1f, 0.97f, 0.93f), 0.35f); var cl = root.GetChild(root.childCount - 1).GetComponent<Light>(); if (cl) cl.range = 1.9f; }
    }

    static bool sunHooked; static Light sunHeld;
    static void SunOff(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam) return;
        var sun = RenderSettings.sun;
        if (!sun) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
        if (sun && sun.enabled) { sun.enabled = false; sunHeld = sun; }
    }
    static void SunOn(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam || !sunHeld) return;
        sunHeld.enabled = true; sunHeld = null;
    }

    // THE FILM LOOK (owner, 10 Dec 2026, the AAA brief: "HDR and ACES"): drawn in HDR and brought down to the screen by the
    // ACES curve, so the lamps' hot spots on his cheek and the carrier roll off instead of clipping flat white. Only this
    // camera's: the stage's own volumes (the time of day, the hit's red, the wet lens) are on other layers and this
    // camera does not see them; its own volume is a box round the stand, a mile up, where no other camera goes.
    public static bool Graded = true;
    public static float GradeExposure = 0.55f;
    const int GradeLayer = 26;                              // (29 is HeroLight's, 28 the first-person gun's, 31 TechProbe's)
    static void Grade()
    {
        var cd = cam.GetUniversalAdditionalCameraData(); cd.renderPostProcessing = true; cd.volumeLayerMask = 1 << GradeLayer; cd.antialiasing = AntialiasingMode.None;
        var vg = new GameObject("Character preview grade") { layer = GradeLayer }; vg.transform.SetParent(root, false);
        var box = vg.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = new Vector3(24f, 24f, 24f); box.center = new Vector3(0, 2f, 0);
        var vol = vg.AddComponent<Volume>(); vol.isGlobal = false; vol.blendDistance = 0f; vol.priority = 100;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); vol.sharedProfile = prof;
        var tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
        var ca = prof.Add<ColorAdjustments>(true); ca.postExposure.Override(GradeExposure); ca.contrast.Override(6f); ca.saturation.Override(-4f);
        var bl = prof.Add<Bloom>(true); bl.intensity.Override(0.06f); bl.threshold.Override(1.1f); bl.scatter.Override(0.6f);
        if (LookStandard.Before) return;
        // a portrait lens (the documentary-look brief): the frame's edges a little down, and a shallow focus on what the lens
        // is looking at - his eyes close up, all of him when he is seen whole (PlaceLens keeps the distance)
        var vgn = prof.Add<Vignette>(true); vgn.intensity.Override(0.2f); vgn.smoothness.Override(LookStandard.VignetteSmoothness);
        dof = prof.Add<DepthOfField>(true); dof.mode.Override(DepthOfFieldMode.Bokeh); dof.focusDistance.Override(3f);
        dof.focalLength.Override(85f); dof.aperture.Override(2.8f); dof.bladeCount.Override(7); dof.bladeCurvature.Override(1f);
    }
    static DepthOfField dof;
    /// <summary>The set-up screen's camera (CharacterLook draws the street's own light off for it).</summary>
    public static Camera Cam => cam;

    // THE LIGHT FOR HIS SKIN (the cinema-polish brief: "an adaptive studio key and rim"; owner's screenshot, Ahmed's face a dark
    // mass on the card): the lamps were set on the lighter faces, and a dark skin under them - L* 29 against 52-56 - lost its
    // planes, his jaw into his neck and his head into the night behind. By his face's L*, from 0 at 56 to 1 at 30 and under:
    // the key up to x1.3, the fills x1.8 (his shaded side opened, the ratio about 2.5:1), the cold rim x1.5 (his outline
    // drawn off the dark behind), the catchlight as it is. The lamps' own strengths are kept, so a lighter face is lit as before
    static readonly System.Collections.Generic.List<(Light l, float p)> lamps = new();
    static string litFor;
    public static float LightDark;
    static void AdaptLight()
    {
        string k = srcAnim ? CharacterHeads.Worn(srcAnim.gameObject) : null; if (k == litFor) return; litFor = k;
        float d = Mathf.Clamp01((56f - CharacterHeads.SkinL(k)) / 26f); LightDark = d;
        for (int i = 0; i < lamps.Count; i++)
        {
            var (l, p) = lamps[i]; if (!l) continue;
            float f = i == 0 ? 1f + 0.3f * d : i == 1 ? 1f + 0.5f * d : i == 4 ? 1f : 1f + 0.8f * d;
            l.intensity = p * f;
        }
    }
    static void Lamp(Vector3 at, Color c, float power, bool key = false)
    {
        var g = new GameObject("Character preview lamp"); g.transform.SetParent(root, false); g.transform.localPosition = at;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.color = c; l.intensity = power; l.shadows = LightShadows.None;
        lamps.Add((l, power));
        // the key throws a shadow (owner, Dec 2026: "flat"): with none, his brow, nose and chin shaded nothing below them and
        // the face had no depth whatever the lamps' strengths. A cone on his head and chest, soft, not full black.
        if (key) { l.type = LightType.Spot; l.spotAngle = 46f; l.innerSpotAngle = 30f; g.transform.LookAt(root.TransformPoint(new Vector3(0, 1.35f, 0))); l.shadows = LightShadows.Soft; l.shadowStrength = 0.45f; l.shadowBias = 0.02f; l.shadowNormalBias = 0.25f; l.shadowNearPlane = 0.3f; }
    }

    // WHAT HE CARRIES, AS ONE STRING (owner, 10 Dec 2026, the AAA brief: "any change in the armoury at once in the big picture
    // and on the uniform cards"). The armoury only sets HeroRoster's choices; the player's guns were built anew at the start of
    // the mission (WeaponController.ApplyLoadout), so the man on show kept the guns he was copied with - type, sight, finish,
    // suppressor, laser or light. Any change of this string: the player's guns are built to it, and he is copied again.
    // The hero chosen and the head he wears are in it too (another man is another copy).
    public static string WeaponFingerprint =>
        $"mg{HeroRoster.MachineGun} o{HeroRoster.PkmOptic} c{HeroRoster.MgCamo}{(HeroRoster.MgCamoFull ? "f" : "")} | 2nd{HeroRoster.SecondWeapon} | rifle{HeroRoster.Rifle} o{HeroRoster.RifleOptic} c{HeroRoster.RifleCamo}{(HeroRoster.RifleCamoFull ? "f" : "")} s{(HeroRoster.RifleSuppressed ? 1 : 0)} side{HeroRoster.RifleSide} | svd c{HeroRoster.SvdCamo}{(HeroRoster.SvdCamoFull ? "f" : "")} s{(HeroRoster.SvdSuppressed ? 1 : 0)} | nade{HeroRoster.Grenade} | in hand {HeroRoster.PrimaryWeapon} | hero{CharacterRoster.Selected} {CharacterHeads.Worn(srcAnim ? srcAnim.gameObject : null)}";
    static string printOn;
    public static int Recopies { get; private set; }

    static bool Ensure()
    {
        // the armoury or the hero changed since the copy was made: the player's guns built to the choice, the copy made again
        if (man && srcWc)
        {
            var fp = WeaponFingerprint;
            if (fp != printOn)
            {
                srcWc.ApplyLoadout(); printOn = WeaponFingerprint;
                Object.Destroy(man); man = null; readyGun = null; copySheath = null; foreach (var t in thumbs.Values) if (t) t.Release(); thumbs.Clear(); pending.Clear(); Recopies++;
            }
        }
        // (a gun he was given after the copy was made - the armoury's choice changed - is not in it: the copy is made again)
        if (man && srcWc)
        {
            bool stale = false;
            for (int s = 0; s < 5 && !stale; s++) { var g = srcWc.GunFor(s); if (g && (!map.ContainsKey(g) || (g.childCount > 0 && !map.ContainsKey(g.GetChild(0))))) stale = true; }
            if (stale) { Object.Destroy(man); man = null; readyGun = null; copySheath = null; foreach (var t in thumbs.Values) if (t) t.Release(); thumbs.Clear(); }
        }
        if (man) return true;
        var pc = Object.FindFirstObjectByType<PlayerController>(); var an = pc ? pc.GetComponentInChildren<Animator>() : null;
        if (!an) return false;
        if (!root) Stand();
        // copied under a switched-off holder, so none of the player's scripts wakes on the copy before it is taken off
        var hold = new GameObject("Character preview hold"); hold.SetActive(false);
        man = Object.Instantiate(an.gameObject, hold.transform, false); man.name = "Preview man";
        // the copy's transforms and renderers, one for one with the player's (same tree, same order)
        from = an.GetComponentsInChildren<Transform>(true); to = man.GetComponentsInChildren<Transform>(true);
        var rf = new System.Collections.Generic.List<Renderer>(); var rt2 = new System.Collections.Generic.List<Renderer>();
        var ra = an.GetComponentsInChildren<Renderer>(true); var rb2 = man.GetComponentsInChildren<Renderer>(true);
        if (ra.Length == rb2.Length) for (int i = 0; i < ra.Length; i++) if (!(ra[i] is ParticleSystemRenderer || ra[i] is TrailRenderer || ra[i] is LineRenderer)) { rf.Add(ra[i]); rt2.Add(rb2[i]); }
        rFrom = rf.ToArray(); rTo = rt2.ToArray();
        map.Clear(); if (from.Length == to.Length) for (int i = 0; i < from.Length; i++) map[from[i]] = to[i];
        srcWc = pc.GetComponent<WeaponController>(); srcAnim = an;
        for (int pass = 0; pass < 3; pass++)
            foreach (var b in man.GetComponentsInChildren<MonoBehaviour>(true)) if (b) Object.DestroyImmediate(b);
        foreach (var b in man.GetComponentsInChildren<Behaviour>(true)) if (b && !(b is Animator)) b.enabled = false;
        foreach (var rb in man.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; }
        foreach (var c in man.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var ps in man.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
        int skinned = 0, rigid = 0; var names = new System.Text.StringBuilder();
        foreach (var r in man.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) { r.enabled = false; continue; }
            // in first person the player's body only casts its shadow: the copy is always seen
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (r is SkinnedMeshRenderer s) { s.updateWhenOffscreen = true; skinned++; }
            else { rigid++; if (r.enabled && r.gameObject.activeSelf && names.Length < 300) names.Append(r.name).Append(' '); }
        }
        man.transform.SetParent(pivot, false); man.transform.localPosition = Vector3.zero; man.transform.localRotation = Quaternion.identity;
        Object.Destroy(hold);
        anim = man.GetComponent<Animator>();
        if (anim) { anim.applyRootMotion = false; anim.updateMode = AnimatorUpdateMode.UnscaledTime; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.SetBool("Grounded", true); anim.Play("Locomotion", 0, 0f); if (Mirrors) anim.enabled = false; }
        kindOn = rolledOn = -1;
        if (Mirrors) BuildEase(an);
        CopySlings(pc.GetComponent<Slings>(), an.transform);
        // Ensure the player holds their selected StartWeapon before mirroring!
        if (srcWc && !HeroRoster.Unrestricted && srcWc.current != 2 && !HeroRoster.Carries(srcWc.current))
            srcWc.ApplyLoadout();
        printOn = WeaponFingerprint;
        Info = $"copy of {an.name}: follows the player's pose {Mirrors} ({to.Length} of {from.Length} transforms), at ease: {EaseInfo}, {skinned} skinned, {rigid} rigid ({names.ToString().Trim()})";
        return true;
    }

    // THE VIEWPORT (owner, 8 Dec 2026: "a large preview, turned all the way round by hand, zoom, the face"): the player
    // drags him round (any angle), tilts the lens a little up or down, and brings it in from head to boot to his face.
    // The lens moves on an orbit about the point it looks at; the lamps stay where they are, as a studio's would.
    public const float Aspect = 0.625f;                                   // the picture: 800 x 1280
    const float FaceHeight = 1.62f, FaceHalf = 0.19f, WholeHeight = 0.965f, WholeHalf = 1.0f;          // (owner, 9 Dec 2026: "the fighter bigger": head to boot with a hand's room, no more)
    static float userYaw = float.NaN, pitch, zoom, curYaw; static bool aimed;
    /// <summary>Where the lens is going: 0 the whole man, 1 his face.</summary>
    public static float ZoomTarget { get; private set; }
    /// <summary>Turning by itself (nobody has taken the turntable).</summary>
    public static bool Spinning => float.IsNaN(userYaw);
    public static float Pitch => pitch;
    public static float Yaw => curYaw;
    public static float ZoomNow => zoom;
    /// <summary>The player's drag: this much round him, this much up or down.</summary>
    public static void Turn(float dYaw, float dPitch)
    {
        if (float.IsNaN(userYaw)) userYaw = curYaw;
        userYaw = Mathf.Repeat(userYaw + dYaw, 360f); pitch = Mathf.Clamp(pitch + dPitch, -12f, 28f);
    }
    public static void ZoomBy(float d) => ZoomTarget = Mathf.Clamp01(ZoomTarget + d);
    /// <summary>The lens on his face; if he was turning by himself he stops, facing it.</summary>
    public static void FocusFace() { ZoomTarget = 1f; if (Spinning) userYaw = 8f; pitch = Mathf.Clamp(pitch, -6f, 10f); }
    public static void FocusWhole() => ZoomTarget = 0f;
    public static void ResetView() { userYaw = float.NaN; pitch = 0f; ZoomTarget = 0f; }

    static void PlaceLens(float dt)
    {
        zoom = Mathf.Lerp(zoom, ZoomTarget, 1f - Mathf.Exp(-Mathf.Max(0f, dt) * 6f));
        if (Mathf.Abs(zoom - ZoomTarget) < 0.0005f) zoom = ZoomTarget;
        // in evenly: each step of the wheel takes the same share off what is in the frame
        float half = WholeHalf * Mathf.Pow(FaceHalf / WholeHalf, zoom), height = Mathf.Lerp(WholeHeight, FaceHeight, zoom);
        float dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), lift = Mathf.Lerp(0.06f, 0.02f, zoom);
        var at = Vector3.up * height;
        var off = Quaternion.AngleAxis(-pitch, Vector3.right) * new Vector3(0, lift, dist);
        cam.transform.localPosition = at + off; cam.transform.LookAt(root.TransformPoint(at));
        if (dof) dof.focusDistance.value = off.magnitude;
    }

    /// <summary>For the probes: the turntable held at this angle (NaN: it turns as it does on the screen).</summary>
    public static float HoldYaw = float.NaN;
    /// <summary>For the probes: the man in the picture.</summary>
    public static GameObject Man => man;
    /// <summary>For the probes: the lens on a part of him - its middle this high off his feet, this much of him above and below it (0: the whole man again).</summary>
    public static void Aim(float height, float half, float across = 0f)
    {
        if (!cam) return; bool whole = half <= 0f; aimed = !whole; if (whole) { half = WholeHalf; height = WholeHeight; across = 0f; }
        float dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        cam.transform.localPosition = new Vector3(across, height + (whole ? 0.06f : half * 0.25f), dist); cam.transform.LookAt(root.position + Vector3.up * height + root.right * across); if (dof) dof.focusDistance.value = Vector3.Distance(cam.transform.localPosition, new Vector3(across, height, 0));
    }
    /// <summary>For the probes: the picture as it is now, written to a file.</summary>
    public static void Save(string path)
    {
        if (!cam || !rt) return; cam.Render();
        var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = was;
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG()); Object.Destroy(t);
    }
    static void Composite(RenderTexture color, RenderTexture mask, RenderTexture to)
    {
        if (!alphaMat || !color || !mask || !to) return;
        alphaMat.SetTexture("_Mask", mask); Graphics.Blit(color, to, alphaMat);
    }
    /// <summary>The alpha of the picture's corner (the cinema-polish gate: under 0.05 - nothing drawn behind him).</summary>
    public static float CornerAlpha()
    {
        if (!outRt) return -1;
        var was = RenderTexture.active; RenderTexture.active = outRt;
        var px = new Texture2D(4, 4, TextureFormat.RGBA32, false); px.ReadPixels(new Rect(2, 2, 4, 4), 0, 0); px.Apply();
        RenderTexture.active = was; float a = px.GetPixel(1, 1).a; Object.Destroy(px); return a;
    }
    // EVERY OUTFIT AT ONCE (owner, 9 Dec 2026: "the page shows all the suits"): a small picture of him in each, made once
    // with the same lens and lamps, then the man put back in what is chosen.
    static readonly System.Collections.Generic.Dictionary<int, RenderTexture> thumbs = new();
    public static Texture Thumb(int kind, bool rolled)
    {
        int key = kind * 2 + (rolled ? 1 : 0);
        if (thumbs.TryGetValue(key, out var t) && t) return t;
        if (!Ensure() || !cam) return null;
        if (!pending.Contains(key)) pending.Add(key);
        if (keeper) keeper.lastAsked = Time.frameCount;
        return null;
    }
    static readonly System.Collections.Generic.List<int> pending = new();
    // (in LateUpdate, after his pose: one picture a frame)
    static void MakeThumb()
    {
        if (pending.Count == 0 || !cam || !man) return;
        int key = pending[0]; pending.RemoveAt(0); int kind = key / 2; bool rolled = (key & 1) == 1;
        var t = new RenderTexture(320, 512, 24, RenderTextureFormat.ARGB32) { name = "Outfit " + key, antiAliasing = 4 };
        SoldierUniform.Dress(man, kind, rolled); kindOn = -1;
        if (Mirrors) { AtEase(); if (readyGun) ReadyPose(); if (slingMirror && SlingsOnShow) { slingMirror.ReadyStrapOnly = readyGun; slingMirror.Tick(); } }
        var keepPos = cam.transform.localPosition; var keepRot = cam.transform.localRotation; var keepYaw = pivot ? pivot.localRotation : Quaternion.identity;
        if (pivot) pivot.localRotation = Quaternion.Euler(0, 12f, 0);
        float dist = WholeHalf / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        cam.transform.localPosition = new Vector3(0, WholeHeight + 0.06f, dist); cam.transform.LookAt(root.position + Vector3.up * WholeHeight);
        cam.targetTexture = t; cam.Render(); cam.targetTexture = rt;
        if (maskCam && alphaMat)
        {
            var tm = RenderTexture.GetTemporary(new RenderTextureDescriptor(t.width, t.height, RenderTextureFormat.ARGB32, 24) { msaaSamples = 4 });
            maskCam.fieldOfView = cam.fieldOfView; maskCam.targetTexture = tm; maskCam.Render(); maskCam.targetTexture = maskRt;
            var o = new RenderTexture(t.width, t.height, 0, RenderTextureFormat.ARGB32) { name = "Outfit " + key + " (alpha)" };
            Composite(t, tm, o); RenderTexture.ReleaseTemporary(tm); t.Release(); Object.Destroy(t); t = o;
        }
        cam.transform.localPosition = keepPos; cam.transform.localRotation = keepRot; if (pivot) pivot.localRotation = keepYaw;
        thumbs[key] = t;
    }

    /// <summary>The picture of the man in uniform 'kind', sleeves rolled or down. Call it every frame the picture is on
    /// the screen; null when there is no player to copy.</summary>
    public static Texture Picture(int kind, bool rolled)
    {
        if (!Ensure()) return null;
        int r = rolled ? 1 : 0;
        if (kind != kindOn || r != rolledOn) { SoldierUniform.Dress(man, kind, rolled); kindOn = kind; rolledOn = r; Worn = SoldierUniform.Worn(man); }
        keeper.lastAsked = Time.frameCount; cam.enabled = true;
        if (maskCam) maskCam.enabled = true;
        return alphaMat && outRt ? outRt : rt;
    }
}
