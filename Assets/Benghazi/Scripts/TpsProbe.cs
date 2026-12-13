using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -tpsprobe: the over-the-shoulder view and his fighting stance, measured and photographed (owner, Dec 2026,
// the third-person brief). Writes ../unity_shots_urp/tpsprobe.log and tps_*.png. For each state - looking round, on the
// sights, crouched behind low cover, prone, running, looking hard up and down, leaning, from either shoulder:
//   the camera     its distance from the pivot, the pivot's height over his feet, the field of view
//   the framing    how much of the picture's height he fills, where its bottom edge cuts him, how much of it is open
//   the feet       each foot forward / out from his middle, its toes' turn off his line, the knee's bend, the sole's
//                  height over the ground under it (a raycast)
//   the body       the chest's turn to the gun (blade), the head's tilt down and over, elbows and wrists
public class TpsProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-tpsprobe")) return;
        on = true; var go = new GameObject("TpsProbe"); DontDestroyOnLoad(go); go.AddComponent<TpsProbe>();
    }

    StreamWriter log; string dir; int exceptions;
    Material wallMat; GameObject Wall() { var w = GameObject.CreatePrimitive(PrimitiveType.Cube); if (wallMat) w.GetComponent<Renderer>().sharedMaterial = wallMat; return w; }
    PlayerController pc; WeaponController wc; ThirdPersonCamera rig; Animator anim; Camera cam;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); } }

    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    IEnumerator Render(string file, Vector3 from, Vector3 at, float fov = 30f)
    {
        yield return new WaitForEndOfFrame();
        GameObject go = null; RenderTexture rt = null; Texture2D tex = null;
        try
        {
            go = new GameObject("tps probe camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.fieldOfView = fov; c.enabled = false; c.nearClipPlane = 0.05f; c.farClipPlane = 2000f;
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            rt = new RenderTexture(900, 1200, 24); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; tex = new Texture2D(900, 1200, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 900, 1200), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null;
        }
        catch (System.Exception e) { L($"render {file}: failed ({e.Message})"); }
        if (rt) Destroy(rt); if (tex) Destroy(tex); if (go) Destroy(go);
    }

    // how much of the player's picture he takes: his renderers alone, drawn by a copy of the camera
    string Framing()
    {
        var rs = pc.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer)).ToArray();
        var layers = rs.Select(r => r.gameObject.layer).ToArray();
        foreach (var r in rs) r.gameObject.layer = 31;
        var go = new GameObject("tps cover probe"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.enabled = false;
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(1, 0, 1, 1); c.cullingMask = 1 << 31; c.allowHDR = false; c.allowMSAA = false;
        var rt = new RenderTexture(320, 180, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tex = new Texture2D(320, 180, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 320, 180), 0, 0); tex.Apply(); RenderTexture.active = null;
        var px = tex.GetPixels32(); int n = 0, top = -1, bot = 999, xmin = 999, xmax = -1, centre = 0;
        for (int i = 0; i < px.Length; i++)
        {
            var q = px[i]; if (q.r > 200 && q.g < 60 && q.b > 200) continue;
            n++; int y = i / 320, x = i % 320; top = Mathf.Max(top, y); bot = Mathf.Min(bot, y); xmin = Mathf.Min(xmin, x); xmax = Mathf.Max(xmax, x);
            if (Mathf.Abs(x - 160) <= 4 && Mathf.Abs(y - 90) <= 4) centre++;
        }
        c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
        for (int i = 0; i < rs.Length; i++) if (rs[i]) rs[i].gameObject.layer = layers[i];
        float hFill = n > 0 ? (top - bot + 1) / 180f : 0;
        // where the bottom edge of the picture cuts him
        string cut = "-";
        var hip = anim.GetBoneTransform(HumanBodyBones.Hips); var knee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); var footb = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        if (hip && knee && footb)
        {
            float yh = cam.WorldToViewportPoint(hip.position).y, yk = cam.WorldToViewportPoint(knee.position).y, yf = cam.WorldToViewportPoint(footb.position).y;
            cut = yf >= 0 ? "whole, feet in the picture" : yk >= 0 ? $"below the knees ({Mathf.InverseLerp(yk, yf, 0) * 100:F0} % down the shin)" : yh >= 0 ? $"at the thighs ({Mathf.InverseLerp(yh, yk, 0) * 100:F0} % down from the hip)" : "above the hips";
        }
        return $"he fills {hFill * 100:F0} % of the height ({bot / 1.8f:F0}-{(top + 1) / 1.8f:F0} % up), across {xmin / 3.2f:F0}-{(xmax + 1) / 3.2f:F0} %, {n * 100f / px.Length:F1} % of the picture (open {100 - n * 100f / px.Length:F0} %); bottom edge cuts him {cut}; the centre {(centre > 8 ? "COVERED by him" : "clear")}";
    }

    // what of him the picture shows: the gun in his hands (as a share of the gun drawn alone, and of the picture), the pack on
    // his back, the rest of him - each counted as the pixels that change when it is left out
    Color32[] Mask(Renderer[] rs)
    {
        var layers = rs.Select(r => r.gameObject.layer).ToArray(); foreach (var r in rs) r.gameObject.layer = 31;
        var shadows = rs.Select(r => r.shadowCastingMode).ToArray(); foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;      // (the gun's own shadow on his arm is not the gun)
        var go = new GameObject("tps vis probe"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.enabled = false;
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(1, 0, 1, 1); c.cullingMask = 1 << 31; c.allowHDR = false; c.allowMSAA = false;
        var rt = new RenderTexture(320, 180, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tex = new Texture2D(320, 180, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 320, 180), 0, 0); tex.Apply(); RenderTexture.active = null;
        var px = tex.GetPixels32(); c.targetTexture = null; DestroyImmediate(rt); DestroyImmediate(tex); DestroyImmediate(go);
        for (int i = 0; i < rs.Length; i++) if (rs[i]) { rs[i].gameObject.layer = layers[i]; rs[i].shadowCastingMode = shadows[i]; }
        return px;
    }
    static bool Bg(Color32 q) => q.r > 200 && q.g < 60 && q.b > 200;
    public float GunSeen, GunShare, PackShare, BodyShare;
    string Visible()
    {
        var all = pc.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly).ToArray();
        var held = wc.GunFor(wc.current == 3 ? 4 : wc.current == 4 ? 3 : wc.current); var pack = wc.RocketPack;
        var gun = all.Where(r => held && r.transform.IsChildOf(held)).ToArray(); var pk = all.Where(r => pack && r.transform.IsChildOf(pack)).ToArray();
        var a = Mask(all); int total = a.Length;
        int Diff(Renderer[] g) { foreach (var r in g) r.enabled = false; var b = Mask(all.Where(r => r.enabled).ToArray()); foreach (var r in g) r.enabled = true; int n = 0; for (int i = 0; i < total; i++) { var p = a[i]; var q = b[i]; if (Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b) > 24) n++; } return n; }
        int gunVis = gun.Length > 0 ? Diff(gun) : 0, packVis = pk.Length > 0 ? Diff(pk) : 0;
        int gunAlone = gun.Length > 0 ? Mask(gun).Count(q => !Bg(q)) : 0, him = a.Count(q => !Bg(q));
        GunSeen = gunAlone > 0 ? gunVis * 100f / gunAlone : 0; GunShare = gunVis * 100f / total; PackShare = packVis * 100f / total; BodyShare = (him - gunVis - packVis) * 100f / total;
        return $"the gun seen {GunSeen:F0} % of itself ({GunShare:F1} % of the picture), the pack {PackShare:F1} %, the rest of him {BodyShare:F1} %";
    }

    string Feet()
    {
        var me = pc.transform; string Foot(HumanBodyBones fb, HumanBodyBones tb, HumanBodyBones thb, HumanBodyBones shb)
        {
            Transform f = anim.GetBoneTransform(fb), t = anim.GetBoneTransform(tb), th = anim.GetBoneTransform(thb), sh = anim.GetBoneTransform(shb);
            if (!f) return "?";
            var l = me.InverseTransformPoint(f.position);
            float yaw = t ? Vector3.SignedAngle(me.forward, Vector3.ProjectOnPlane(t.position - f.position, Vector3.up), Vector3.up) : 0;
            float knee = th && sh ? Vector3.Angle(sh.position - th.position, f.position - sh.position) : -1;
            string g = "no ground";
            if (Physics.Raycast(f.position + Vector3.up * 0.4f, Vector3.down, out var hit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            { float fy = f.position.y - hit.point.y, ty = t ? t.position.y - hit.point.y : -1; g = $"ankle {fy * 100:F1} cm, toes {ty * 100:F1} cm over the ground"; }
            return $"{l.z * 100:+0;-0} cm fwd, {l.x * 100:+0;-0} cm right, toes {yaw:+0;-0} deg, knee {knee:F0} deg, {g}";
        }
        return $"left foot {Foot(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg)}; right foot {Foot(HumanBodyBones.RightFoot, HumanBodyBones.RightToes, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg)}; hips {(anim.GetBoneTransform(HumanBodyBones.Hips).position.y - me.position.y) * 100:F0} cm up";
    }

    string Body() => $"blade {PlayerBodyPose.BladeNow:F0} deg, lean {PlayerBodyPose.LeanNow:F0} deg, head down {PlayerBodyPose.HeadDown:F0} over {PlayerBodyPose.HeadRoll:F0} deg, elbows out R {PlayerBodyPose.ElbowOutR:F0} L {PlayerBodyPose.ElbowOutL:F0} deg, wrists L {PlayerBodyPose.WristL:F0} R {PlayerBodyPose.WristR:F0} deg, support gap {PlayerBodyPose.SupportGap * 100:F1} cm, butt gap {PlayerBodyPose.LastButtGap * 100:F1} cm";

    string Camera3() => $"camera [{rig.TpState}{(rig.Faded ? ", faded" : "")}{(wc.FirstPerson ? ", FIRST PERSON" : "")}] {rig.DistNow:F2} m from the pivot, pivot {rig.PivotH:F2} m over his feet, fov {cam.fieldOfView:F0}";

    IEnumerator State(string tag, float wait = 1.4f, bool shot = true)
    {
        yield return new WaitForSeconds(wait);
        yield return new WaitForEndOfFrame();
        L($"[{tag}] {Camera3()}; {Framing()}");
        L($"[{tag}] seen: {Visible()}");
        L($"[{tag}] feet: {Feet()}");
        L($"[{tag}] stance legs: {PlayerBodyPose.StanceLegs}; trigger finger off {PlayerBodyPose.FingerOffNow:F2}");
        if (PlayerBodyPose.GripInfo != "") L($"[{tag}] grip: {PlayerBodyPose.GripInfo}");
        L($"[{tag}] mirror {PlayerBodyPose.MirroredNow}, pose mirrored {PlayerBodyPose.PoseMirrored} ({PlayerBodyPose.PoseMirrorInfo}); the clip's shoulders {PlayerBodyPose.ClipChestYaw:+0;-0} deg, hips {PlayerBodyPose.ClipHipYaw:+0;-0} deg off his feet");
        L($"[{tag}] body: {Body()}; shoulder {(wc.LeftShoulderNow ? "LEFT" : "right")}; support: {PlayerBodyPose.SupportInfo}");
        if (shot) yield return Shot($"tps_{tag}.png");
    }

    IEnumerator Around(string tag, bool freeze = false)
    {
        // (walking, the game is held still for the pictures so he does not walk out of them)
        float ts = Time.timeScale; if (freeze) Time.timeScale = 0f;
        var me = pc.transform; var F = me.forward; var R = me.right; var mid = me.position + Vector3.up * 0.95f;
        // (the squad out of the picture: a mate stood in him in the G36 shots)
        var mates = FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None).Select(m => m.gameObject).Where(g => g.activeSelf).ToList();
        foreach (var m in mates) m.SetActive(false);
        // the hands on the gun, close, from his right and his left
        var hR = anim.GetBoneTransform(HumanBodyBones.RightHand); var hL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        var gT = wc.GunFor(wc.current == 3 ? 4 : wc.current == 4 ? 3 : wc.current);
        if (hR && hL && gT)
        {
            var rs = gT.GetComponentsInChildren<Renderer>(); var gb = rs.Length > 0 ? rs[0].bounds : new Bounds(gT.position, Vector3.zero);
            foreach (var r in rs) gb.Encapsulate(r.bounds);
            Vector3 gc = gb.center, gf = gT.forward, gu = gT.up, gr = gT.right;
            yield return Render($"tps_body_{tag}_gripR.png", gc + gr * 1.0f + gu * 0.12f, gc, 40f);
            yield return Render($"tps_body_{tag}_gripL.png", gc - gr * 1.0f + gu * 0.12f, gc, 40f);
            yield return Render($"tps_body_{tag}_gripU.png", gc - gu * 0.8f - gr * 0.3f + gf * 0.1f, gc, 40f);
            // the firing hand close, both sides (the thumb's side and the fingers' side)
            var hc = hR.position + gf * 0.03f;
            yield return Render($"tps_body_{tag}_handR.png", hc + gr * 0.45f + gu * 0.05f, hc, 34f);
            yield return Render($"tps_body_{tag}_handL.png", hc - gr * 0.40f - gu * 0.22f - gf * 0.12f, hc, 34f);      // (from his left, under the support arm)
            // the SVD's thumbhole, from the side the thumb comes out on (his left from the right shoulder)
            if (tag.Contains("svd") && gT.childCount > 0)
            {
                var mdl = gT.GetChild(0); float sx = wc.LeftShoulderNow ? 1f : -1f;
                var hole = mdl.TransformPoint(new Vector3(0, -0.01f, -0.15f));
                yield return Render($"tps_body_{tag}_hole.png", mdl.TransformPoint(new Vector3(sx * 0.32f, 0.05f, -0.30f)), hole, 30f);
            }
            var sc = hL.position + gf * 0.03f;
            yield return Render($"tps_body_{tag}_supR.png", sc + gr * 0.45f - gu * 0.10f, sc, 34f);
            yield return Render($"tps_body_{tag}_supL.png", sc - gr * 0.45f - gu * 0.10f, sc, 34f);
        }
        yield return Render($"tps_body_{tag}_front.png", mid + F * 3.2f + Vector3.up * 0.1f, mid);
        yield return Render($"tps_body_{tag}_side.png", mid - R * 3.2f, mid);
        yield return Render($"tps_body_{tag}_q.png", mid + F * 2.2f - R * 2.2f + Vector3.up * 0.2f, mid);
        yield return Render($"tps_body_{tag}_feet.png", me.position + Vector3.up * 1.5f + F * 1.5f - R * 0.3f, me.position + Vector3.up * 0.1f, 40f);
        foreach (var m in mates) if (m) m.SetActive(true);
        if (freeze) Time.timeScale = ts;
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "tps_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "tpsprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic); HeroRoster.Unrestricted = true; PlayerBodyPose.InfoWanted = true;      // every gun to hand (the SVD is not issued on this mission)
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);
        wc = pc.GetComponent<WeaponController>(); anim = pc.GetComponentInChildren<Animator>(); rig = FindFirstObjectByType<ThirdPersonCamera>(); cam = rig.GetComponent<Camera>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true;
        wc.ApplyLoadout(); wc.SetView(false); wc.SelectSlot(0); rig.pitch = 4f;
        // a scene material for the test walls (a bare primitive's default material is not in the build: it drew magenta)
        wallMat = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "Universal Render Pipeline/Lit" && (!r.sharedMaterial.HasProperty("_Surface") || r.sharedMaterial.GetFloat("_Surface") < 0.5f) && r.sharedMaterial.renderQueue < 2450 && !r.transform.IsChildOf(pc.transform)).Select(r => r.sharedMaterial).FirstOrDefault();
        yield return new WaitForSeconds(1.5f);
        L($"screen {Screen.width}x{Screen.height}");
        // -postureonly: the picture of the right hold - lean, cheek on the stock - standing, and walking forward and back
        if (System.Environment.GetCommandLineArgs().Contains("-postureonly"))
        {
            wc.aimHeld = true; yield return State("aim_r"); L($"[aim_r] eye off the sight line {PlayerBodyPose.EyeOffLine * 100:F1} cm; head rolled {PlayerBodyPose.NeckOver:F1}, eyes canted to the stock {PlayerBodyPose.CantNow:F1} (clip {PlayerBodyPose.CantWas:F1}); {PlayerBodyPose.ShiftInfo}"); yield return Around("aim_r");
            wc.supportShoulder = true; yield return State("aim_l", 1.6f); L($"[aim_l] eye off the sight line {PlayerBodyPose.EyeOffLine * 100:F1} cm; head rolled {PlayerBodyPose.NeckOver:F1}, eyes canted to the stock {PlayerBodyPose.CantNow:F1} (clip {PlayerBodyPose.CantWas:F1}); {PlayerBodyPose.ShiftInfo}"); yield return Around("aim_l"); wc.supportShoulder = false; wc.aimHeld = false;
            yield return State("ready_r_body", 1.2f, false); yield return Around("ready_r");
            foreach (var (mv, nm) in new[] { (1f, "walk_fwd"), (-1f, "walk_back") })
            {
                pc.moveInput = new Vector2(0, mv); yield return State(nm, 1.6f);
                L($"[{nm}] speed {pc.Speed:F2} m/s; walk up {PlayerBodyPose.WalkUpNow:F2}; lean {PlayerBodyPose.LeanNow:F1} deg; head down {PlayerBodyPose.HeadDown:F1}, roll {PlayerBodyPose.HeadRoll:F1}, head rolled {PlayerBodyPose.NeckOver:F1}, eyes canted to the stock {PlayerBodyPose.CantNow:F1} (clip {PlayerBodyPose.CantWas:F1}); eye off the sight line {PlayerBodyPose.EyeOffLine * 100:F1} cm ({PlayerBodyPose.EyeUp * 100:+0.0;-0.0} up); {PlayerBodyPose.ShiftInfo}; {PlayerBodyPose.HeadSolve}");
                yield return Around(nm, true);
            }
            wc.supportShoulder = true; pc.moveInput = new Vector2(0, 1); yield return State("walk_fwd_l", 1.6f); yield return Around("walk_fwd_l", true); wc.supportShoulder = false;
            pc.moveInput = Vector2.zero; wc.aimHeld = true; yield return new WaitForSeconds(0.6f);
            pc.moveInput = new Vector2(0, 1); yield return State("aim_walk", 1.6f);
            L($"[aim_walk] speed {pc.Speed:F2} m/s on the sights");
            pc.moveInput = Vector2.zero; wc.aimHeld = false;
            pc.crouch = true; wc.aimHeld = true; yield return State("crouch_aim", 1.6f); yield return Around("crouch_aim"); wc.aimHeld = false; pc.crouch = false;
            Finish(); yield break;
        }
        // -switchonly: the change of shoulder, frame by frame (owner, Dec 2026: smooth, the tactical drill), on the sights and
        // at the ready, right to left and back - the game slowed to a tenth and held still for each picture
        if (System.Environment.GetCommandLineArgs().Contains("-switchonly"))
        {
            var mates = FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None).Select(m => m.gameObject).Where(g => g.activeSelf).ToList();
            foreach (var m in mates) m.SetActive(false);
            // (-switchwalk: the same while he walks - forward, back, and forward on the sights)
            bool walkRuns = System.Environment.GetCommandLineArgs().Contains("-switchwalk");
            var runs = walkRuns ? new[] { ("wf", false, 1f), ("wb", false, -1f), ("wfaim", true, 1f), ("wbaim", true, -1f) } : new[] { ("aim", true, 0f), ("rdy", false, 0f) };
            foreach (var (runName, aimOn, mv) in runs)
            {
                wc.aimHeld = aimOn; wc.supportShoulder = false; pc.moveInput = new Vector2(0, mv); yield return new WaitForSeconds(1.4f);
                foreach (var toLeft in new[] { true, false })
                {
                    Time.timeScale = 0.1f; wc.supportShoulder = toLeft;
                    foreach (var mk in new[] { 0.15f, 0.3f, 0.45f, 0.55f, 0.7f, 0.85f, 1f })
                    {
                        float target = toLeft ? mk : 1f - mk, tw0 = Time.realtimeSinceStartup;
                        while ((toLeft ? PlayerBodyPose.SwitchPhase < target - 1e-4f : PlayerBodyPose.SwitchPhase > target + 1e-4f) && Time.realtimeSinceStartup - tw0 < 12f) yield return null;
                        Time.timeScale = 0f; yield return null; yield return new WaitForEndOfFrame();
                        string tag = $"sw_{runName}_{(toLeft ? "rl" : "lr")}_{(int)(mk * 100f + 0.5f):D3}";
                        var gT = wc.GunFor(wc.current); var look = Quaternion.Euler(rig.pitch, rig.yaw, 0) * Vector3.forward;
                        var me = pc.transform; var hL = anim.GetBoneTransform(HumanBodyBones.LeftHand); var hR = anim.GetBoneTransform(HumanBodyBones.RightHand);
                        L($"[{tag}] phase {PlayerBodyPose.SwitchPhase:F2}; muzzle {Vector3.Angle(gT.forward, look):F1} deg off the aim; gun {Vector3.Dot(gT.position - me.position, me.right) * 100f:+0;-0} cm to his right, {gT.position.y - me.position.y:F2} m up; butt clear of the chest {PlayerBodyPose.TransitClear * 100f:F1} cm; hand-over: to the grip {PlayerBodyPose.HandOverG:F2}, to the handguard {PlayerBodyPose.HandOverS:F2}; hands from the gun L {Vector3.Distance(hL.position, gT.position) * 100f:F0} R {Vector3.Distance(hR.position, gT.position) * 100f:F0} cm, apart {Vector3.Distance(hL.position, hR.position) * 100f:F0} cm; head down {PlayerBodyPose.HeadDown:F1}, cant {PlayerBodyPose.CantNow:F1}; speed {pc.Speed:F2}, walk up {PlayerBodyPose.WalkUpNow:F2}, eye off the sight line {PlayerBodyPose.EyeOffLine * 100:F1} cm; no fire {PlayerBodyPose.ShoulderChanging}; camera side {rig.transform.InverseTransformPoint(me.position).x:+0.00;-0.00}");
                        yield return Shot($"tps_{tag}.png");
                        var mid = me.position + Vector3.up * 1.25f;
                        yield return Render($"tps_body_{tag}_front.png", mid + me.forward * 2.4f + Vector3.up * 0.1f, mid, 34f);
                        yield return Render($"tps_body_{tag}_top.png", mid + me.forward * 0.9f + Vector3.up * 1.6f, mid + me.forward * 0.25f, 40f);
                        Time.timeScale = 0.1f; wc.aimHeld = aimOn; pc.moveInput = new Vector2(0, mv);       // (a paused game lets go of the aim button)
                    }
                    // (how soon after it he is on the sights again: the eye on the sight line 0.1 and 0.2 s after)
                    foreach (var after in new[] { 0.1f, 0.2f })
                    {
                        yield return new WaitForSeconds(0.1f); wc.aimHeld = aimOn;
                        L($"[sw_{runName}_{(toLeft ? "rl" : "lr")}_after{(int)(after * 1000f)}ms] eye off the sight line {PlayerBodyPose.EyeOffLine * 100:F1} cm, cant {PlayerBodyPose.CantNow:F1}, head down {PlayerBodyPose.HeadDown:F1}, butt gap {PlayerBodyPose.LastButtGap * 100:F1} cm, support gap {PlayerBodyPose.SupportGap * 100:F1} cm");
                    }
                    Time.timeScale = 1f; yield return new WaitForSeconds(0.6f);
                }
                pc.moveInput = Vector2.zero; yield return new WaitForSeconds(0.8f);
            }
            wc.aimHeld = false; Finish(); yield break;
        }
        // -gripsonly: the hands on the guns alone (the AK both shoulders, the G36, the SVD at the ready)
        if (System.Environment.GetCommandLineArgs().Contains("-gripsonly"))
        {
            wc.aimHeld = true; yield return State("aim_r"); yield return Around("aim_r");
            wc.supportShoulder = true; yield return State("aim_l", 1.6f); yield return Around("aim_l"); wc.supportShoulder = false; wc.aimHeld = false;
            if (GunFactory.RifleInstalled(GunFactory.RifleAk12))
            {
                int was = HeroRoster.Rifle; HeroRoster.Rifle = GunFactory.RifleAk12; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
                wc.aimHeld = true; yield return State("aim_ak12", 1.4f); yield return Around("aim_ak12");
                wc.supportShoulder = true; yield return State("aim_ak12_l", 1.6f); yield return Around("aim_ak12_l"); wc.supportShoulder = false; wc.aimHeld = false;
                HeroRoster.Rifle = was; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
            }
            wc.SelectSlot(1); yield return new WaitForSeconds(1.2f);
            yield return State("ready_svd", 1.2f, false); yield return Around("ready_svd");
            wc.supportShoulder = true; yield return State("ready_svd_l", 1.6f, false); yield return Around("ready_svd_l"); wc.supportShoulder = false;
            Finish(); yield break;
        }

        // looking round (the ready), from either shoulder
        yield return State("explore_r");
        wc.supportShoulder = true; yield return State("explore_l"); wc.supportShoulder = false;
        // on the sights
        wc.aimHeld = true;
        { float d0 = rig.aimDist, s0 = rig.aimSide, h0 = rig.aimHeight; rig.aimDist = 1.00f; rig.aimSide = 0.46f; rig.aimHeight = 1.42f; rig.fadePackOnSights = false;      // the camera on the sights as it was
          yield return State("aim_r_was"); rig.aimDist = d0; rig.aimSide = s0; rig.aimHeight = h0; rig.fadePackOnSights = true; }
        yield return State("aim_r");
        // (the camera on the sights was chosen by a sweep of distance, side and height, with and without the pack: Dec 2026)
        yield return Around("aim_r");
        wc.supportShoulder = true; yield return State("aim_l", 1.6f);
        yield return Around("aim_l");
        wc.aimHeld = false; yield return State("ready_l_body", 1.2f, false); yield return Around("ready_l");
        wc.supportShoulder = false; yield return State("ready_r_body", 1.2f, false); yield return Around("ready_r");
        // the AK-12 (its own grip and handguard)
        if (GunFactory.RifleInstalled(GunFactory.RifleAk12))
        {
            int was = HeroRoster.Rifle; HeroRoster.Rifle = GunFactory.RifleAk12; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
            wc.aimHeld = true; yield return State("aim_ak12", 1.4f); yield return Around("aim_ak12"); wc.aimHeld = false;
            HeroRoster.Rifle = was; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
        }
        // the other guns on the sights: hands on them
        foreach (var (slot, nm) in new[] { (1, "svd"), (3, "pkm") })
        {
            wc.SelectSlot(slot); yield return new WaitForSeconds(1.2f); wc.aimHeld = true;
            yield return State($"aim_{nm}", 1.4f); if (nm != "svd") yield return Around($"aim_{nm}"); wc.aimHeld = false;
            // (the SVD on the sights is the scope, in first person: his hands on it are seen at the ready)
            if (nm == "svd") { yield return State("ready_svd", 1.2f, false); yield return Around("ready_svd"); }
        }
        wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);

        // crouched behind low cover: a wall 0.80 m high, 0.9 m in front (a kneeling man's cover)
        var wall = Wall(); wall.name = "tps probe low wall";
        wall.transform.SetPositionAndRotation(pc.transform.position + pc.transform.forward * 0.9f + Vector3.up * 0.40f, pc.transform.rotation);
        wall.transform.localScale = new Vector3(2.2f, 0.80f, 0.25f);
        pc.crouch = true; yield return State("crouch_explore", 1.6f);
        wc.aimHeld = true; yield return State("crouch_aim", 1.6f);
        { var mz = wc.Muzzle(); var aimP = cam.transform.position + cam.transform.forward * 30f; bool clear = !Physics.Linecast(mz, aimP, out var bh, ~0, QueryTriggerInteraction.Ignore) || bh.collider.gameObject != wall;
          L($"[crouch_aim] high kneel: pelvis up {PlayerBodyPose.KneelLiftNow * 100:0.0} cm");
          L($"[crouch_aim] the muzzle {(mz.y - wall.transform.position.y - 0.40f) * 100:+0;-0} cm over the wall top; its line to the point of aim {(clear ? "clears the wall" : "HITS the wall")}"); }
        yield return Around("crouch_aim");
        wc.supportShoulder = true; yield return State("crouch_aim_l", 1.6f);
        { var mz = wc.Muzzle(); var aimP = cam.transform.position + cam.transform.forward * 30f; bool clear = !Physics.Linecast(mz, aimP, out var bh, ~0, QueryTriggerInteraction.Ignore) || bh.collider.gameObject != wall;
          L($"[crouch_aim_l] the muzzle {(mz.y - wall.transform.position.y - 0.40f) * 100:+0;-0} cm over the wall top; its line to the point of aim {(clear ? "clears the wall" : "HITS the wall")}"); }
        yield return Around("crouch_aim_l"); wc.supportShoulder = false;
        wc.aimHeld = false; pc.crouch = false; Destroy(wall); yield return new WaitForSeconds(1.0f);

        // looking hard up and down
        rig.pitch = -55f; yield return State("look_up", 1.0f);
        rig.pitch = 65f; yield return State("look_down", 1.0f);
        rig.pitch = 4f;
        // leaning
        pc.leanInput = -1f; yield return State("lean_q", 1.0f);
        pc.leanInput = 1f; yield return State("lean_e", 1.0f);
        pc.leanInput = 0;
        // prone
        pc.prone = true; yield return State("prone", 2.5f); pc.prone = false; yield return new WaitForSeconds(2.0f);
        // running
        pc.moveInput = new Vector2(0, 1); pc.sprint = true; yield return State("sprint", 1.5f); pc.sprint = false; pc.moveInput = Vector2.zero; yield return new WaitForSeconds(1.0f);
        // a wall close on his right and on his left
        foreach (float sd in new[] { 1f, -1f })
        {
            var w2 = Wall(); w2.transform.SetPositionAndRotation(pc.transform.position + pc.transform.right * sd * 0.55f + Vector3.up * 1.5f, pc.transform.rotation);
            w2.transform.localScale = new Vector3(0.2f, 3f, 4f);
            yield return State(sd > 0 ? "wall_right" : "wall_left", 1.0f); Destroy(w2);
        }
        // the SVD's scope, and back
        wc.SelectSlot(1); yield return new WaitForSeconds(1.2f); wc.aimHeld = true; yield return State("svd_scope", 1.2f); wc.aimHeld = false; wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
        // first person and back
        float t0 = Time.realtimeSinceStartup; int f0 = Time.frameCount;
        yield return new WaitForSeconds(2f);
        L($"frame time third person {(Time.realtimeSinceStartup - t0) * 1000f / Mathf.Max(1, Time.frameCount - f0):F1} ms");
        wc.SetView(true); yield return new WaitForSeconds(1.0f); yield return Shot("tps_v_to_fp.png"); wc.SetView(false); yield return new WaitForSeconds(1.0f); yield return Shot("tps_v_back.png");
        L($"exceptions {exceptions}");
        Finish();
    }

    void Finish() { log?.Close(); Application.Quit(); }
}
