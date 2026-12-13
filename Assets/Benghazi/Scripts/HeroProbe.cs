using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -heroprobe: the player's soldier as the owner asked for him, seen from outside. Writes
// ../unity_shots_urp/heroprobe.log and hero_*.png:
//   his height      1.84 m (the body scaled from the soldier's 1.80), the eye with it; the capsule left at 1.80
//   his dress       the desert three-colour uniform and the coyote plate carrier (Uniform/hero_*), his hair
//   the slings      each long gun's strap: in his hands slack under the gun, on his back round him over the carrier,
//                   hung in front round his neck; how far each lies outside his skin (none inside it)
//   the cost        frame time standing, with the straps on
public class HeroProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-heroprobe")) return;
        on = true; var go = new GameObject("HeroProbe"); DontDestroyOnLoad(go); go.AddComponent<HeroProbe>();
    }

    StreamWriter log; string dir; int exceptions;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); } }

    IEnumerator Render(string file, Vector3 from, Vector3 at, float fov = 32f)
    {
        yield return new WaitForEndOfFrame();
        var main = Camera.main; GameObject go = null; RenderTexture rt = null; Texture2D tex = null;
        try
        {
            go = new GameObject("probe camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.fieldOfView = fov; c.enabled = false; c.nearClipPlane = 0.05f; c.farClipPlane = 2000f;
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            rt = new RenderTexture(1200, 1200, 24); c.targetTexture = rt; HeroLight.From(from); c.Render();
            RenderTexture.active = rt; tex = new Texture2D(1200, 1200, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1200, 1200), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null;
        }
        catch (System.Exception e) { L($"render {file}: failed ({e.Message})"); }
        if (rt) Destroy(rt); if (tex) Destroy(tex); if (go) Destroy(go);
    }

    IEnumerator Around(string tag, Transform me, Animator anim)
    {
        var F = me.forward; var R = me.right; var mid = me.position + Vector3.up * 1.05f;
        yield return Render($"hero_{tag}_front.png", mid + F * 3.0f + Vector3.up * 0.25f, mid);
        yield return Render($"hero_{tag}_back.png", mid - F * 3.0f + Vector3.up * 0.25f, mid);
        yield return Render($"hero_{tag}_side.png", mid - R * 3.0f + Vector3.up * 0.15f, mid);
        yield return Render($"hero_{tag}_backq.png", mid - F * 2.1f + R * 2.1f + Vector3.up * 0.5f, mid);
        var chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
        if (chest) yield return Render($"hero_{tag}_chest.png", chest.position + F * 1.2f + R * 0.35f + Vector3.up * 0.1f, chest.position - Vector3.up * 0.1f, 30f);
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "hero_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "heroprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player - FAIL"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);
        var wc = pc.GetComponent<WeaponController>(); var anim = pc.GetComponentInChildren<Animator>(); var rig = FindFirstObjectByType<ThirdPersonCamera>();
        var gear = wc ? wc.Gear : null; var slings = pc.GetComponent<Slings>();

        // ---- his height ----
        var head = anim.GetBoneTransform(HumanBodyBones.Head); var foot = anim.GetBoneTransform(HumanBodyBones.LeftToes);
        float top = float.MinValue, bottom = float.MaxValue;
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>()) { var m = new Mesh(); r.BakeMesh(m, true); var tm = r.transform.localToWorldMatrix;   /* (12 Dec 2026, the owner's hard-reset brief asks this fix here: row 186) */ foreach (var v in m.vertices) { float y = tm.MultiplyPoint3x4(v).y; top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y); } Destroy(m); }
        float tall = top - bottom;
        L($"his height standing (top of the head to the soles, as he stands): {tall:F3} m; the body scaled x{PlayerBodyPose.StatureScale:F3} for {PlayerBodyPose.Height:F2} m - {P(Mathf.Abs(PlayerBodyPose.StatureScale - PlayerBodyPose.Height / PlayerBodyPose.ModelHeight) < 0.001f && tall > 1.74f && tall < 1.90f)}");
        var cc = pc.GetComponent<CharacterController>();
        L($"   the capsule kept {cc.height:F2} m (doors, stairs, hatches); the eye {(rig ? rig.eyeHeight : -1):F2} m, crouched {(rig ? rig.crouchEye : -1):F2} m");

        // ---- his dress ----
        string tex = string.Join(", ", anim.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : m.mainTexture ? m.mainTexture.name : "-").Distinct());
        L($"his textures: {tex} - {P(tex.Contains("hero_1001") && tex.Contains("hero_1002"))}");
        string sm = string.Join(", ", anim.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.sharedMaterials).Where(m => m && m.HasProperty("_Smoothness")).Select(m => $"{m.name.Replace(" (Instance)", "")} {m.GetFloat("_Smoothness"):F2}").Distinct());
        L($"his surfaces (smoothness): {sm} - {P(!anim.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.sharedMaterials).Any(m => m && m.name.StartsWith("Ch15_body") && m.GetFloat("_Smoothness") > 0.3f))}");
        { var hl = FindFirstObjectByType<HeroLight>(); L($"his portrait light: {(hl ? hl.Describe() : "none")} - {P(hl && HeroLight.Info.Length > 0)}"); }

        // ---- third person, the slings ----
        // The probe alone drives him (Dec 2026: the camera still read the real mouse and, between blocks, the gun the real keyboard -
        // with the owner at work on the same machine his view turned up to 58 deg off his feet in the middle of a stance check and
        // the turn-in-place clip played under it, so the same build passed 24 checks in one run and 19 in the next; once the view
        // went to first person for two outfit pictures)
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true;
        if (wc) wc.SetView(false);
        yield return new WaitForSeconds(1.0f);
        L($"slings measured: {Slings.Measured} ({Slings.BakeReport}) - {P(Slings.Measured)}");
        L($"gear: {(gear ? gear.Describe() : "none")}");
        // the straps are laid in LateUpdate: read them with the body at the end of the frame (Dec 2026: read straight after a
        // wait, before LateUpdate, a running man had moved on ~10 cm and the strap seemed 5 cm into his chest)
        yield return new WaitForEndOfFrame();
        L($"in hand: slot {wc.HeldSlot}, straps drawn {Slings.Shown}; {slings.Clearance()} - {P(Slings.Inside == 0)} ({Slings.Inside} of {Slings.Samples} points inside him)");
        yield return Around("a", pc.transform, anim); { var rsh = anim.GetBoneTransform(HumanBodyBones.RightShoulder); if (rsh) { var F0 = pc.transform.forward; var R0 = pc.transform.right; var at0 = rsh.position - F0 * 0.08f - Vector3.up * 0.08f;
            yield return Render("hero_strap_right.png", at0 + R0 * 0.9f - F0 * 0.15f + Vector3.up * 0.1f, at0, 30f);
            yield return Render("hero_strap_above.png", at0 + Vector3.up * 0.8f - F0 * 0.35f + R0 * 0.15f, at0, 34f);
            yield return Render("hero_strap_behind.png", at0 - F0 * 0.9f + R0 * 0.25f + Vector3.up * 0.25f, at0, 30f); } }

        // both long guns put away (the knife in hand): two straps cross on his chest
        wc.SelectSlot(2); yield return new WaitForSeconds(1.6f);
        yield return new WaitForEndOfFrame();
        L($"knife in hand: straps drawn {Slings.Shown}, guns on him {BodyGear.Stowed}; {slings.Clearance()} - {P(Slings.Inside == 0 && Slings.Shown >= 2)} ({Slings.Inside} of {Slings.Samples} points inside him)");
        yield return Around("b", pc.transform, anim);

        // hung in front (the opening scene)
        wc.SelectSlot(HeroRoster.StartWeapon); yield return new WaitForSeconds(1.6f);
        gear.hang = true; yield return new WaitForSeconds(0.4f);
        yield return new WaitForEndOfFrame();
        L($"hung in front: straps drawn {Slings.Shown}; {slings.Clearance()} - {P(Slings.Inside == 0)} ({Slings.Inside} of {Slings.Samples} points inside him)");
        var F = pc.transform.forward; var mid = pc.transform.position + Vector3.up * 1.15f;
        yield return Render("hero_c_hung.png", mid + F * 2.4f + pc.transform.right * 0.6f + Vector3.up * 0.2f, mid);
        gear.hang = false; yield return new WaitForSeconds(0.4f);

        // his face and hair, close
        if (head) { var hf = pc.transform.forward; yield return Render("hero_face.png", head.position + hf * 0.9f + pc.transform.right * 0.25f + Vector3.up * 0.05f, head.position + Vector3.up * 0.02f, 28f); yield return Render("hero_hair_back.png", head.position - hf * 0.8f + Vector3.up * 0.35f, head.position, 30f);
            yield return Render("hero_over_shoulder.png", head.position - hf * 1.6f + pc.transform.right * 0.45f + Vector3.up * 0.05f, head.position + hf * 3f - Vector3.up * 0.3f, 55f); }

        // ONE MAN, HIS OUTFITS (owner, Dec 2026): each put on him as the set-up screen does, and looked at - the same
        // head, the same body, only the sheets of his cloth and kit differ; then his own back on
        {
            int wasU = HeroRoster.Uniform, wasS = HeroRoster.Sleeves; var body = pc.GetComponentInChildren<Animator>(); var me = pc.transform;
            var seen = new System.Collections.Generic.HashSet<string>(); bool all = true; string names = "";
            foreach (var (u, s, tag) in new[] { (SoldierUniform.Hero, 0, "desert"), (SoldierUniform.Hero, 1, "desert_rolled"), (SoldierUniform.Woodland, 0, "wood"), (SoldierUniform.Woodland, 1, "wood_rolled"), (SoldierUniform.Forest, 0, "forest"), (SoldierUniform.Forest, 1, "forest_rolled") })
            {
                HeroRoster.Uniform = u; HeroRoster.Sleeves = s; SoldierUniform.DressPlayer(); if (wc) wc.SetView(false); yield return new WaitForSeconds(0.5f);      // (third person each time: in one run the view had gone back to first person for two of the five, and the picture was of his arms alone)
                string worn = body ? SoldierUniform.Worn(body.gameObject) : "?"; bool ok = worn.Length > 0 && seen.Add(worn) && worn == ViewModel.ArmsWear; all &= ok; names += $" {tag}={worn}{(ok ? "" : "(!)")}";
                var om = me.position + Vector3.up * 1.0f;
                yield return Render($"hero_outfit_{tag}.png", om + me.forward * 2.9f + me.right * 0.5f + Vector3.up * 0.25f, om, 34f);
            }
            HeroRoster.Uniform = wasU; HeroRoster.Sleeves = wasS; SoldierUniform.DressPlayer(); yield return new WaitForSeconds(0.3f);
            L($"outfits on the one man:{names}; body and first-person arms alike, each its own - {(all ? "PASS" : "FAIL")}");
        }

        // his face at every time of day (owner, Dec 2026: no burnt skin and no black shadow in any of them)
        if (head)
        {
            int was = TimeOfDay.Current; var hf2 = pc.transform.forward;
            for (int k = 0; k < TimeOfDay.Presets.Length; k++)
            {
                TimeOfDay.Set(k, true); yield return new WaitForSeconds(0.6f);
                yield return Render($"hero_face_t{k}_{TimeOfDay.Presets[k].name.ToLower()}.png", head.position + hf2 * 0.9f + pc.transform.right * 0.25f + Vector3.up * 0.05f, head.position + Vector3.up * 0.02f, 28f);
                yield return Render($"hero_face_t{k}_{TimeOfDay.Presets[k].name.ToLower()}_other.png", head.position + hf2 * 0.9f - pc.transform.right * 0.45f + Vector3.up * 0.05f, head.position + Vector3.up * 0.02f, 28f);
                L($"face at {TimeOfDay.Presets[k].name}: sun {(RenderSettings.sun ? RenderSettings.sun.intensity : 0f):F2}, his light {GetComponentInChildren<HeroLight>()?.Describe() ?? FindFirstObjectByType<HeroLight>()?.Describe()}");
            }
            TimeOfDay.Set(was, true); yield return new WaitForSeconds(0.6f);
            // the same face with the scene's screen-space occlusion off, to tell its noise from the skin's own
            {
                var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                var feats = rp ? typeof(UnityEngine.Rendering.Universal.ScriptableRenderer).GetProperty("rendererFeatures", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?.GetValue(rp.scriptableRenderer) as System.Collections.Generic.List<UnityEngine.Rendering.Universal.ScriptableRendererFeature> : null;
                var ao = feats?.Find(f => f && f.GetType().Name.Contains("AmbientOcclusion"));
                L($"occlusion feature: {(ao ? ao.name + " active " + ao.isActive : "not found")}");
                if (ao)
                {
                    yield return Render("hero_face_ao_on.png", head.position + hf2 * 0.9f - pc.transform.right * 0.45f + Vector3.up * 0.05f, head.position + Vector3.up * 0.02f, 28f);
                    bool on = ao.isActive; ao.SetActive(false); yield return null; yield return null;
                    yield return Render("hero_face_ao_off.png", head.position + hf2 * 0.9f - pc.transform.right * 0.45f + Vector3.up * 0.05f, head.position + Vector3.up * 0.02f, 28f);
                    ao.SetActive(on);
                }
            }
        }
        // ---- the grip: ready, the way to the sights, on the sights, sprinting ----
        var handLb = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        pc.externalInput = true; wc.SetView(false);
        foreach (var st in new[] { "ready", "preads", "ads", "sprint" })
        {
            // the gun decides whether he is on the sights (WeaponController.Aiming from aimHeld): setting the player's flag alone, he never was
            wc.externalInput = true; wc.aimHeld = st == "preads" || st == "ads";
            pc.aiming = st == "preads" || st == "ads"; pc.sprint = st == "sprint"; pc.moveInput = st == "sprint" ? Vector2.up : Vector2.zero;
            yield return new WaitForSeconds(st == "preads" ? 0.09f : st == "sprint" ? 1.4f : 0.9f);
            var Fw = pc.transform.forward; var Rt = pc.transform.right; var hand = handLb ? handLb.position : pc.transform.position + Vector3.up * 1.3f;
            yield return new WaitForEndOfFrame();
            L($"grip {st}: sprinting {pc.Sprinting}, palm to handguard {(PlayerBodyPose.SupportGap < 0 ? "free" : (PlayerBodyPose.SupportGap * 100f).ToString("F1") + " cm")}, butt to shoulder {(PlayerBodyPose.LastButtGap < 0 ? "-" : (PlayerBodyPose.LastButtGap * 100f).ToString("F1") + " cm")}; {slings.Clearance()} - {P((st == "sprint" ? PlayerBodyPose.SupportGap < 0 : PlayerBodyPose.SupportGap >= 0 && PlayerBodyPose.SupportGap < 0.015f) && Slings.Inside == 0)} ({Slings.Inside} of {Slings.Samples} sling points inside him)");
            L($"   support hand: {PlayerBodyPose.SupportInfo}");
            if (st != "sprint")
            {
                // on the sights the eye on the line of the sights; the butt in the pocket (not above the shoulder joint by more than a hand); elbows tucked; wrists not broken
                // at the ready he looks over the sights: the eye 3-10 cm above their line (across, the stock stays in the pocket)
                bool okEye = st != "ready" ? PlayerBodyPose.EyeOffLine < 0.03f : PlayerBodyPose.EyeUp > 0.03f && PlayerBodyPose.EyeUp < 0.10f;
                bool okBody = PlayerBodyPose.ButtOverShoulder < 0.10f && PlayerBodyPose.ButtOverShoulder > -0.06f && PlayerBodyPose.ElbowOutR < 32f && PlayerBodyPose.ElbowOutL < 20f && PlayerBodyPose.ElbowUnderL > 0.05f && PlayerBodyPose.WristL < 30f && PlayerBodyPose.WristR < 32f;       // owner, Dec 2026: both elbows low and in, as a boxer guards his ribs
                L($"   stance {st}: {PlayerBodyPose.StanceInfo}; the firing hand eased {PlayerBodyPose.WristEase:F1} deg round the grip - {P(okEye && okBody)}");
                if (head) yield return Render($"hero_grip_{st}_cheek.png", head.position + Rt * 0.75f + Fw * 0.25f - Vector3.up * 0.05f, head.position - Vector3.up * 0.1f + Fw * 0.1f, 30f);
            }
            yield return Render($"hero_grip_{st}_left.png", hand - Rt * 0.75f + Fw * 0.35f + Vector3.up * 0.1f, hand, 30f);
            hand = handLb ? handLb.position : hand;
            yield return Render($"hero_grip_{st}_low.png", hand + Fw * 0.9f - Rt * 0.25f - Vector3.up * 0.35f, hand, 34f);
            yield return Render($"hero_grip_{st}_whole.png", pc.transform.position + Vector3.up * 1.0f - Rt * 3.0f + Fw * 1.2f, pc.transform.position + Vector3.up * 1.0f, 34f);
        }
        // ---- the same stance over 8 s of the standing clip (Dec 2026: is it one stance, or right and wrong by the moment?) ----
        {
            var hipsS = anim.GetBoneTransform(HumanBodyBones.Hips); var chestS = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            wc.aimHeld = false; pc.aiming = false; pc.sprint = false; pc.moveInput = Vector2.zero; pc.crouch = false; yield return new WaitForSeconds(2.0f);
            float l0 = 99, l1 = -99, e0 = 999, e1 = -999, u0 = 99, u1 = -99, y0 = 99, y1 = -99, tw = 0; int nfr = 0; float tEnd = Time.time + 8f;
            while (Time.time < tEnd)
            {
                yield return new WaitForEndOfFrame();
                var sp = chestS.position - hipsS.position; var Fs = pc.transform.forward; float ln = Mathf.Atan2(Vector3.Dot(sp, Fs), Vector3.Dot(sp, Vector3.up)) * Mathf.Rad2Deg;
                l0 = Mathf.Min(l0, ln); l1 = Mathf.Max(l1, ln); e0 = Mathf.Min(e0, PlayerBodyPose.ElbowOutL); e1 = Mathf.Max(e1, PlayerBodyPose.ElbowOutL);
                u0 = Mathf.Min(u0, PlayerBodyPose.ElbowUnderL); u1 = Mathf.Max(u1, PlayerBodyPose.ElbowUnderL); y0 = Mathf.Min(y0, PlayerBodyPose.EyeUp); y1 = Mathf.Max(y1, PlayerBodyPose.EyeUp); tw = Mathf.Max(tw, Mathf.Abs(pc.Twist)); nfr++;
            }
            L($"steady over 8 s standing: trunk {l0:F1} to {l1:F1} deg forward, support elbow {e0:F0} to {e1:F0} deg out and {u0 * 100:F0} to {u1 * 100:F0} cm under the shoulder, eye {y0 * 100:F1} to {y1 * 100:F1} cm over the sights, his view never more than {tw:F1} deg off his feet ({nfr} frames) - {P(l1 - l0 < 3f && e1 - e0 < 8f && u1 - u0 < 0.03f && tw < 1f)}");
        }
        // ---- kneeling, and the machine gun (owner, Dec 2026: elbows in at every firing stance, the lean by the gun, the grenades on his belt) ----
        {
            var hipsB = anim.GetBoneTransform(HumanBodyBones.Hips); var chestB = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            var kneeL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); var kneeR = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            var elbL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); var elbR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            float rifleLean = -1, mgLean = -1;
            foreach (var st in new[] { "rifle_kneel", "mg_stand", "mg_kneel" })
            {
                bool mg = st.StartsWith("mg"), kneel = st.EndsWith("kneel");
                wc.externalInput = true; wc.aimHeld = false; pc.aiming = false; pc.sprint = false; pc.moveInput = Vector2.zero; pc.crouch = kneel;
                wc.SelectSlot(mg ? 3 : 0);
                for (int tries = 0; tries < 30 && wc.current != (mg ? 3 : 0); tries++) { yield return new WaitForSeconds(0.2f); if (wc.current != (mg ? 3 : 0)) wc.SelectSlot(mg ? 3 : 0); }      // (Dec 2026: once in two runs the gun had not changed yet, and the rifle was judged as the machine gun)
                yield return new WaitForSeconds(1.6f);
                wc.aimHeld = true; pc.aiming = true;
                yield return new WaitForSeconds(1.0f); yield return new WaitForEndOfFrame();
                var Fw = pc.transform.forward; var Rt = pc.transform.right;
                var sp = chestB.position - hipsB.position; float lean = Mathf.Atan2(Vector3.Dot(sp, Fw), Vector3.Dot(sp, Vector3.up)) * Mathf.Rad2Deg;
                if (st == "mg_stand") mgLean = lean; var gearNow = gear.Describe();
                // the grenades on his belt: how far each is from his elbows, his knees and the gun on his back
                float nearElbow = 9, nearKnee = 9, nearBack = 9, offHip = 0; int shown = 0;
                foreach (var t in pc.GetComponentsInChildren<Transform>())
                {
                    if (!t.name.StartsWith("Vest grenade") || !t.gameObject.activeInHierarchy) continue; shown++;
                    nearElbow = Mathf.Min(nearElbow, Mathf.Min(Vector3.Distance(t.position, elbL.position), Vector3.Distance(t.position, elbR.position)));
                    nearKnee = Mathf.Min(nearKnee, Mathf.Min(Vector3.Distance(t.position, kneeL.position), Vector3.Distance(t.position, kneeR.position)));
                    offHip = Mathf.Max(offHip, Vector3.Distance(t.position, hipsB.position));
                    for (int gs = 0; gs < 5; gs++) { var bg = wc.GunFor(gs); if (bg && bg.gameObject.activeInHierarchy && gear.Where[gs] != BodyGear.InHand && gear.Where[gs] != BodyGear.NotOn) nearBack = Mathf.Min(nearBack, Vector3.Distance(t.position, bg.position)); }
                }
                bool okArms = (!mg || (PlayerBodyPose.HeavyNow > 0.9f && PlayerBodyPose.LeanNow > 9f)) && PlayerBodyPose.LastButtGap >= 0 && PlayerBodyPose.LastButtGap < 0.03f && PlayerBodyPose.ElbowOutR < 32f && PlayerBodyPose.ElbowOutL < 20f && PlayerBodyPose.WristL < 30f && PlayerBodyPose.WristR < 32f && PlayerBodyPose.SupportGap >= 0 && PlayerBodyPose.SupportGap < 0.015f;
                bool okBelt = shown == 0 || (nearElbow > 0.10f && nearKnee > 0.12f && nearBack > 0.12f && offHip < 0.30f);
                L($"   stance {st}: slot {wc.current}, crouched {pc.crouch}; trunk {lean:F0} deg forward of upright (the stance's own lean {PlayerBodyPose.LeanNow:F1} deg, machine gun {PlayerBodyPose.HeavyNow:F1}); firing elbow {PlayerBodyPose.ElbowOutR:F0} deg out, support elbow {PlayerBodyPose.ElbowOutL:F0} deg out, wrists L {PlayerBodyPose.WristL:F0} R {PlayerBodyPose.WristR:F0} deg, palm to handguard {PlayerBodyPose.SupportGap * 100f:F1} cm, butt to shoulder {PlayerBodyPose.LastButtGap * 100f:F1} cm, eye off the sights {PlayerBodyPose.EyeOffLine * 100f:F1} cm - {P(okArms)}");
                L($"      grenades on his belt: {shown} shown; nearest to an elbow {nearElbow * 100f:F0} cm, to a knee {nearKnee * 100f:F0} cm, to a gun on his back {nearBack * 100f:F0} cm, farthest from the hip joint {offHip * 100f:F0} cm - {P(okBelt)}");
                var at = pc.transform.position + Vector3.up * (kneel ? 0.8f : 1.05f);
                yield return Render($"hero_{st}_side.png", at + Rt * 2.6f + Fw * 0.3f, at, 34f);
                yield return Render($"hero_{st}_front.png", at + Fw * 2.4f - Rt * 0.9f + Vector3.up * 0.2f, at, 34f);
                yield return Render($"hero_{st}_belt.png", hipsB.position + Fw * 0.95f + Rt * 0.45f + Vector3.up * 0.15f, hipsB.position, 34f);
            }
            pc.crouch = false; wc.aimHeld = false; pc.aiming = false; wc.SelectSlot(0);
            yield return new WaitForSeconds(1.2f);
        }
        // ---- on the move (owner, Dec 2026: the elbows low and against the ribs while he advances too): the worst of two strides ----
        string worstCl = null;
        foreach (var st in new[] { "walk", "walkads" })
        {
            wc.externalInput = true; wc.aimHeld = st == "walkads"; pc.aiming = st == "walkads"; pc.sprint = false; pc.moveInput = Vector2.up;
            yield return new WaitForSeconds(1.0f);
            float eR = 0, eL = 0, under = 9, wL = 0, wR = 0, eye = 0, gap = 0, t0 = Time.time; var p0 = pc.transform.position; int inside = 0;
            while (Time.time - t0 < 1.3f)
            {
                yield return new WaitForEndOfFrame();
                eR = Mathf.Max(eR, PlayerBodyPose.ElbowOutR); eL = Mathf.Max(eL, PlayerBodyPose.ElbowOutL); under = Mathf.Min(under, PlayerBodyPose.ElbowUnderL);
                wL = Mathf.Max(wL, PlayerBodyPose.WristL); wR = Mathf.Max(wR, PlayerBodyPose.WristR); eye = Mathf.Max(eye, PlayerBodyPose.EyeOffLine); gap = Mathf.Max(gap, PlayerBodyPose.SupportGap);
                { var cl = slings.Clearance(); if (Slings.Inside > inside || worstCl == null) worstCl = cl; inside = Mathf.Max(inside, Slings.Inside); }
            }
            float went = Vector3.Distance(p0, pc.transform.position); L($"      straps at their worst: {worstCl}"); worstCl = null;
            bool ok = went > 0.5f && eR < 32f && eL < 20f && under > 0.05f && wL < 30f && wR < 32f && gap < 0.015f && (st == "walk" || eye < 0.03f) && inside == 0;
            L($"   moving {st}: went {went:F1} m; worst of the strides - firing elbow {eR:F0} deg out, support elbow {eL:F0} deg out and {under * 100f:F0} cm under the shoulder, wrists L {wL:F0} R {wR:F0} deg, palm to handguard {gap * 100f:F1} cm, eye off the sights {eye * 100f:F1} cm, sling points inside {inside} - {P(ok)}");
            var Fw = pc.transform.forward; var Rt = pc.transform.right; var at = pc.transform.position + Vector3.up * 1.15f;
            yield return Render($"hero_move_{st}_back.png", at - Fw * 2.6f + Vector3.up * 0.3f, at + Fw * 0.5f, 34f);
            at = pc.transform.position + Vector3.up * 1.15f;
            yield return Render($"hero_move_{st}_side.png", at - Rt * 2.6f + Fw * 0.9f, at + Fw * 0.5f, 34f);
            at = pc.transform.position + Vector3.up * 1.15f;
            yield return Render($"hero_move_{st}_front.png", at + Fw * 3.2f + Rt * 0.8f + Vector3.up * 0.2f, at + Fw * 0.6f, 34f);
        }
        wc.aimHeld = false;
        pc.aiming = false; pc.sprint = false; pc.moveInput = Vector2.zero; yield return new WaitForSeconds(0.8f);

        // ---- the cost ----
        foreach (bool fp in new[] { false, true })
        {
            wc.SetView(fp); yield return new WaitForSeconds(0.5f);
            float sum = 0, worst = 0; int n = 0; float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 4f) { float dt = Time.unscaledDeltaTime; sum += dt; worst = Mathf.Max(worst, dt); n++; yield return null; }
            L($"frame time standing, {(fp ? "first" : "third")} person: mean {sum / n * 1000f:F2} ms, worst {worst * 1000f:F1} ms over {n} frames");
        }
        var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 200; i++) slings.Tick(); sw.Stop();
        L($"the straps cost {sw.Elapsed.TotalMilliseconds / 200:F3} ms a frame (all of them) - {P(sw.Elapsed.TotalMilliseconds / 200 < 0.25)}");
        Finish();
    }

    void Finish()
    {
        L($"exceptions {exceptions} - {P(exceptions == 0)}");
        L("done"); log.Close(); Application.Quit();
    }
}
