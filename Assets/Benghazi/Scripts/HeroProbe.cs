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
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>()) { var m = new Mesh(); r.BakeMesh(m, true); var tm = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one); foreach (var v in m.vertices) { float y = tm.MultiplyPoint3x4(v).y; top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y); } Destroy(m); }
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
        if (wc) wc.SetView(false);
        yield return new WaitForSeconds(1.0f);
        L($"slings measured: {Slings.Measured} ({Slings.BakeReport}) - {P(Slings.Measured)}");
        L($"gear: {(gear ? gear.Describe() : "none")}");
        // the straps are laid in LateUpdate: read them with the body at the end of the frame (Dec 2026: read straight after a
        // wait, before LateUpdate, a running man had moved on ~10 cm and the strap seemed 5 cm into his chest)
        yield return new WaitForEndOfFrame();
        L($"in hand: slot {wc.HeldSlot}, straps drawn {Slings.Shown}; {slings.Clearance()} - {P(Slings.Inside == 0)} ({Slings.Inside} of {Slings.Samples} points inside him)");
        yield return Around("a", pc.transform, anim);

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
                bool okBody = PlayerBodyPose.ButtOverShoulder < 0.10f && PlayerBodyPose.ButtOverShoulder > -0.06f && PlayerBodyPose.ElbowOutR < 55f && PlayerBodyPose.WristL < 30f && PlayerBodyPose.WristR < 30f;
                L($"   stance {st}: {PlayerBodyPose.StanceInfo} - {P(okEye && okBody)}");
                if (head) yield return Render($"hero_grip_{st}_cheek.png", head.position + Rt * 0.75f + Fw * 0.25f - Vector3.up * 0.05f, head.position - Vector3.up * 0.1f + Fw * 0.1f, 30f);
            }
            yield return Render($"hero_grip_{st}_left.png", hand - Rt * 0.75f + Fw * 0.35f + Vector3.up * 0.1f, hand, 30f);
            hand = handLb ? handLb.position : hand;
            yield return Render($"hero_grip_{st}_low.png", hand + Fw * 0.9f - Rt * 0.25f - Vector3.up * 0.35f, hand, 34f);
            yield return Render($"hero_grip_{st}_whole.png", pc.transform.position + Vector3.up * 1.0f - Rt * 3.0f + Fw * 1.2f, pc.transform.position + Vector3.up * 1.0f, 34f);
        }
        wc.aimHeld = false; wc.externalInput = false;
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
