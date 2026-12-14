using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// -postureprobe (owner's V2 brief, M5): the fighting stances one after another - standing at the ready, firing standing,
// kneeling, lying on the machine gun's bipod, leaning out, and urban prone (rolled on his side beside a parked car) with a
// burst fired from under the car at a man's legs on its far side. Then the room over him: under a table (top at 0.72 m)
// he cannot get up, but can roll from his side back on to his front; under a slab at 0.36 m he cannot even do that.
// Writes unity_shots_urp/postures/postures.log and the pictures there (sheet: audit_postures_7.png, made outside).
[DefaultExecutionOrder(32000)]
public class PostureProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-postureprobe")) return;
        on = true; var go = new GameObject("PostureProbe"); DontDestroyOnLoad(go); go.AddComponent<PostureProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; CharacterController pcc; WeaponController wc; ThirdPersonCamera rig; PlayerBodyPose body;
    GameObject target; int fails;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void Check(bool ok, string s) { if (!ok) fails++; L($"{s} - {(ok ? "PASS" : "FAIL")}"); }
    void Update()
    {
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--) { var x = EnemyAI.All[i]; if (x && x.gameObject != target && x.gameObject.activeSelf) x.gameObject.SetActive(false); }
    }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    static Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.point : p;
    void PutAt(Vector3 p, float yaw)
    {
        pcc.enabled = false; pc.transform.position = Ground(p) + Vector3.up * 0.05f; pc.transform.rotation = Quaternion.Euler(0, yaw, 0); pcc.enabled = true; Physics.SyncTransforms();
        rig.yaw = yaw; pc.yaw = yaw;
    }
    void LookAt(Vector3 p)
    {
        var eye = cam.transform.position; var d = p - eye;
        rig.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; rig.pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
    }
    IEnumerator Shot(string file)
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
    }
    // a picture of him from beside (a camera of its own; the game's view goes on underneath)
    IEnumerator Side(string file, Vector3 from, Vector3 at, float fov = 40f)
    {
        yield return new WaitForEndOfFrame();
        var go = new GameObject("posture camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.fieldOfView = fov; c.nearClipPlane = 0.03f; c.enabled = false;
        var t = pc.transform; go.transform.position = t.TransformPoint(from); go.transform.rotation = Quaternion.LookRotation(t.TransformPoint(at) - go.transform.position, Vector3.up);
        var rt = new RenderTexture(1280, 720, 24); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
    }
    // the arms' share of the picture, in pixels: the picture with them and without them, a frame apart (a third picture with them
    // again, a frame later still, takes off what moves from frame to frame)
    IEnumerator ArmPixels(System.Action<float> got)
    {
        // (the time all but stopped - not stopped: at time scale 0 the game is in its menu and lets go of the aim)
        float ts = Time.timeScale; bool aim0 = wc.aimHeld; Time.timeScale = 0.0005f; yield return null; yield return null;
        yield return new WaitForEndOfFrame(); var a = ScreenCapture.CaptureScreenshotAsTexture();
        yield return null; yield return new WaitForEndOfFrame(); var a2 = ScreenCapture.CaptureScreenshotAsTexture();
        ViewModel.DebugHideArm = 2; yield return null; yield return new WaitForEndOfFrame(); var b = ScreenCapture.CaptureScreenshotAsTexture();
        ViewModel.DebugHideArm = -1; yield return null;
        Time.timeScale = ts; wc.aimHeld = aim0;
        var pa = a.GetPixels32(); var pa2 = a2.GetPixels32(); var pb = b.GetPixels32(); int d = 0, n0 = 0;
        static int Df(Color32 x, Color32 y) => Mathf.Abs(x.r - y.r) + Mathf.Abs(x.g - y.g) + Mathf.Abs(x.b - y.b);
        for (int i = 0; i < pa.Length && i < pb.Length && i < pa2.Length; i++) { if (Df(pa[i], pb[i]) > 36) d++; if (Df(pa[i], pa2[i]) > 36) n0++; }
        L($"  (arms pixels {d}, still moving {n0} of {pa.Length})");
        got(Mathf.Max(0, d - n0) / (float)Mathf.Max(1, pa.Length)); Destroy(a); Destroy(a2); Destroy(b); yield return null; yield return null;
    }
    IEnumerator Calm()
    {
        float t = 0; while ((pc.frozen || BattleSupport.Cine || MissionDirector.CineCam) && t < 30f) { t += Time.deltaTime; yield return null; }
        if (t > 0) { L($"waited {t:F1} s for a cinematic to end (frozen {pc.frozen})"); yield return new WaitForSeconds(0.5f); }
    }
    IEnumerator Third(bool on) { wc.SetView(!on); yield return new WaitForSeconds(0.5f); }
    string Shape() => $"capsule {pcc.height:F2} m x r {pcc.radius:F2}";
    // the opening under a car along a line across it: the lowest and highest heights over the ground at which a ray (as a
    // bullet flies: the raycast layers) crosses the whole car without meeting any part of it (-1, -1: none)
    static (float, float) Gap(Transform car, Vector3 near, Vector3 across, float width)
    {
        var g = Ground(near - across * 0.8f); float lo = -1, hi = -1;
        for (float y = 0.04f; y <= 0.8f; y += 0.01f)
        {
            bool clear = true;
            foreach (var x in Physics.RaycastAll(g + Vector3.up * y, across, width + 1.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) if (x.collider.transform.IsChildOf(car)) { clear = false; break; }
            if (clear) { if (lo < 0) lo = y; hi = y; } else if (lo >= 0) break;
        }
        return (lo, hi);
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/postures")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "postures.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "postureprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); pcc = pc.GetComponent<CharacterController>(); wc = pc.GetComponent<WeaponController>();
        rig = FindFirstObjectByType<ThirdPersonCamera>(); body = pc.GetComponent<PlayerBodyPose>(); var ph = pc.GetComponent<PlayerHealth>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var s in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) s.enabled = false;
        foreach (var m in FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        // (no air support or other cinematic in the middle of the checks: one froze him on his front - "RPG! get down!" - and
        //  the roll, the pictures and the burst were all of a man who could not move)
        foreach (var b in FindObjectsByType<BattleSupport>(FindObjectsSortMode.None)) b.enabled = false;
        MissionDirector.Infiltrating = false; EnemyAI.Stealth = false;
        var home = pc.transform.position; float homeYaw = rig.yaw;
        L($"standing: {Shape()}");

        // ---- a parked car with room beside it for a man lying down, and room beyond it for the target ----
        Transform holder = null; foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name == "Cars" && t.childCount > 0) { holder = t; break; }
        Collider bodyCol = null; Vector3 near = default, far = default, across = default; float bestD = 1e9f;
        int nCars = 0, noBody = 0, noNear = 0, noFar = 0, notLevel = 0, noRoom = 0, farBusy = 0, shut = 0; float maxGap = 0;
        if (holder)
            foreach (Transform car in holder)
            {
                if (car.name.Contains("burnt") || !CityCars.InPlay(car.position)) continue;
                nCars++;
                var bt = car.Find("Body collider"); var col = bt ? bt.GetComponent<Collider>() : null; if (!col) { noBody++; continue; }
                foreach (var axis in new[] { car.right, car.forward })
                foreach (float side in new[] { 1f, -1f })
                {
                    var dirIn = -Flat(axis).normalized * side; var c0 = col.bounds.center;
                    // the car's sides, where a man meets them (the people box counts too): the nearest part of this car on the way in
                    var gc = Ground(c0 - dirIn * 3.5f);        // (the ground beside it: straight down from its middle is its roof)
                    RaycastHit hn = default, hf = default; bool gotN = false, gotF = false;
                    foreach (var x in Physics.RaycastAll(new Vector3(c0.x, gc.y + 0.8f, c0.z) - dirIn * 4f, dirIn, 4f, ~0, QueryTriggerInteraction.Ignore))
                        if (x.collider.transform.IsChildOf(car) && (!gotN || x.distance < hn.distance)) { hn = x; gotN = true; }
                    foreach (var x in Physics.RaycastAll(new Vector3(c0.x, gc.y + 0.8f, c0.z) + dirIn * 4f, -dirIn, 4f, ~0, QueryTriggerInteraction.Ignore))
                        if (x.collider.transform.IsChildOf(car) && (!gotF || x.distance < hf.distance)) { hf = x; gotF = true; }
                    if (!gotN) { noNear++; continue; }
                    if (!gotF) { noFar++; continue; }
                    if (Vector3.Distance(Flat(hn.point), Flat(hf.point)) > 2.4f) continue;           // across its width, not its length
                    var g0 = Ground(hn.point - dirIn * 1.2f); if (Mathf.Abs(g0.y - gc.y) > 0.15f) { notLevel++; continue; }
                    // room to lie: 2.4 m back from the car, 0.9 m wide, 0.12-0.9 m up; and the far side open for 4 m
                    var lieC = hn.point - dirIn * 1.35f; lieC.y = g0.y + 0.51f;
                    if (Physics.CheckBox(lieC, new Vector3(0.45f, 0.39f, 1.15f), Quaternion.LookRotation(dirIn), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { noRoom++; continue; }
                    var farC = hf.point + dirIn * 2.3f; farC.y = Ground(farC).y + 1.0f;
                    if (Physics.CheckBox(farC, new Vector3(0.6f, 0.85f, 1.5f), Quaternion.LookRotation(dirIn), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { farBusy++; continue; }
                    float d = Vector3.Distance(g0, home);
                    if (d >= bestD) continue;
                    var (glo, ghi) = Gap(car, hn.point, dirIn, Vector3.Distance(Flat(hn.point), Flat(hf.point)));
                    if (ghi < 0.30f || glo > 0.22f) { shut++; maxGap = Mathf.Max(maxGap, ghi); continue; }
                    bestD = d; bodyCol = col; near = hn.point; far = hf.point; across = dirIn;
                }
            }
        L($"cars: {(holder ? holder.childCount : 0)} under 'Cars', {nCars} in play and not burnt; no body collider {noBody}, side not met {noNear}/{noFar}, ground not level {notLevel}, no room to lie {noRoom}, far side busy {farBusy}, no opening at 22-30 cm under it {shut} (the highest opening top among those {maxGap * 100:F0} cm) (sides)");
        if (!bodyCol) { L("no parked car with room beside it - FAIL"); fails++; }
        else
        {
            var car = bodyCol.transform.parent; float width = Vector3.Distance(Flat(near), Flat(far));
            L($"the car: {car.name}, {width:F2} m across where he lies, {bestD:F0} m from the start");
            var (lo, hi) = Gap(car, near, across, width);
            L(lo < 0 ? "under the car: no gap a bullet can cross" : $"under the car: open to a bullet from {lo * 100:F0} to {hi * 100:F0} cm over the ground");
            // the man on the far side, stood still (his legs are what shows under the car)
            var spn = FindFirstObjectByType<EnemySpawner>(FindObjectsInactive.Include);
            if (spn && spn.enemyPrefab)
            {
                var at = Ground(far + across * 2.3f);
                target = Instantiate(spn.enemyPrefab, at, Quaternion.LookRotation(-across)); yield return null; yield return null;
                foreach (var mb in target.GetComponents<MonoBehaviour>()) if (!(mb is Damageable)) mb.enabled = false;
                var ag = target.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag) ag.enabled = false;
                if (target.TryGetComponent<EnemyAI>(out var eai)) eai.enabled = false;
                var an = target.GetComponentInChildren<Animator>(); if (an) an.enabled = true;
            }

            // where he lies: his head a hand's breadth off the car's side (measured from the lying pose: how far the head is ahead of his feet' point)
            float yawIn = Mathf.Atan2(across.x, across.z) * Mathf.Rad2Deg;
            PutAt(near - across * 2.0f, yawIn); pc.prone = true; yield return new WaitForSeconds(2.2f);
            var hb = body.Bone(HumanBodyBones.Head); float headAhead = hb ? Vector3.Dot(Flat(hb.position - pc.transform.position), across) : 0.8f;
            L($"lying on his front: {Shape()}; his head {headAhead:F2} m ahead of where he stands, the eye {ThirdPersonCamera.EyeOverGround:F2} m over the ground");
            Check(Mathf.Abs(pcc.height - PlayerController.ProneH) < 0.01f && Mathf.Abs(pcc.radius - PlayerController.ProneR) < 0.01f, "on his front the capsule is 0.62 m x r 0.30");
            pc.prone = false; yield return new WaitForSeconds(1.6f);

            // ---- 1-5: the stances, with the rifle, out in the open beside the car ----
            var standAt = near - across * (Mathf.Max(0.7f, headAhead + 0.22f));
            PutAt(standAt - across * 0.6f, yawIn); yield return new WaitForSeconds(1.2f);
            if (target) LookAt(target.transform.position + Vector3.up * 1.2f); yield return new WaitForSeconds(0.8f);
            yield return Shot("1_stand_ready_fp.png"); yield return Third(true); yield return Side("1_stand_ready.png", new Vector3(2.6f, 1.2f, 0.8f), new Vector3(0, 1.0f, 0.3f)); yield return Third(false);
            wc.fireHeld = true; yield return new WaitForSeconds(0.12f); yield return Shot("2_stand_fire_fp.png"); wc.fireHeld = false;
            yield return Third(true); wc.fireHeld = true; yield return new WaitForSeconds(0.12f); yield return Side("2_stand_fire.png", new Vector3(2.6f, 1.2f, 0.8f), new Vector3(0, 1.0f, 0.3f)); wc.fireHeld = false; yield return Third(false);
            pc.crouch = true; yield return new WaitForSeconds(1.0f);
            yield return Shot("3_kneel_fp.png"); yield return Third(true); yield return Side("3_kneel.png", new Vector3(2.4f, 0.9f, 0.8f), new Vector3(0, 0.7f, 0.3f)); yield return Third(false);
            pc.crouch = false; yield return new WaitForSeconds(0.8f);
            pc.leanInput = 1; yield return new WaitForSeconds(0.8f);
            L($"leaning out right: the view tilted {cam.transform.eulerAngles.z:F1} deg, lean {pc.Lean:F2}");
            yield return Shot("5_lean_fp.png"); yield return Third(true); yield return Side("5_lean.png", new Vector3(-0.5f, 1.55f, -2.7f), new Vector3(0.25f, 1.25f, 0.6f)); yield return Third(false);
            pc.leanInput = 0; yield return new WaitForSeconds(0.6f);
            // 4: on the machine gun, lying on its bipod
            wc.switchTo = 3; yield return new WaitForSeconds(1.4f);
            pc.prone = true; yield return new WaitForSeconds(2.4f);
            if (target) LookAt(target.transform.position + Vector3.up * 1.0f); yield return new WaitForSeconds(0.4f);
            yield return Shot("4_prone_bipod_fp.png"); yield return Third(true); yield return Side("4_prone_bipod.png", new Vector3(2.3f, 0.7f, 1.0f), new Vector3(0, 0.25f, 0.6f)); yield return Third(false);
            // rolled on his side with the machine gun: no bipod
            pc.leanInput = -1; yield return new WaitForSeconds(1.0f);
            Check(pc.Urban && wc.current == 3, "with the machine gun he rolls on his side too (no bipod under it)");
            { float pm = 0; yield return ArmPixels(v => pm = v); yield return Shot("6_urban_mg_fp.png"); L($"the machine gun on his side: the arms take {pm * 100:F1} % of the picture"); Check(pm <= 0.12f, $"with the machine gun on his side the arms stay out of the middle of the picture ({pm * 100:F1} % of the pixels, 12 at most)"); }
            pc.leanInput = 0; yield return new WaitForSeconds(1.0f);
            pc.prone = false; yield return new WaitForSeconds(1.4f);
            wc.switchTo = 0; yield return new WaitForSeconds(1.4f);

            // ---- 6-7: urban prone beside the car, and the burst from under it ----
            yield return Calm();
            PutAt(standAt, yawIn); pc.prone = true; yield return new WaitForSeconds(2.4f);
            // the arms on his front, for the picture on his side to be held against
            var tv0 = target ? target.transform.position + Vector3.up * 0.28f : far + across * 2.3f;
            LookAt(tv0); yield return new WaitForSeconds(0.4f); float coverReady0 = wc.View ? wc.View.ArmCover() : 0f;
            float pixReady0 = 0, pixAds0 = 0, pixReady1 = 0, pixAds1 = 0; yield return ArmPixels(v => pixReady0 = v);
            wc.aimHeld = true; yield return new WaitForSeconds(0.7f); LookAt(tv0); yield return null; yield return null;
            float coverAds0 = wc.View ? wc.View.ArmCover() : 0f; yield return ArmPixels(v => pixAds0 = v); string parts0 = wc.View ? wc.View.ArmParts() : ""; string bones0 = wc.View ? wc.View.VisibleBones() : ""; yield return Shot("6_prone_ads_fp.png"); wc.aimHeld = false; yield return new WaitForSeconds(0.5f);
            L($"on his front on the sights, the arms:{parts0}; by bone:{bones0}");
            L($"on his front with the AK: the arms cover {coverReady0 * 100:F1} % of the picture at the ready, {coverAds0 * 100:F1} % on the sights");
            pc.leanInput = -1; yield return new WaitForSeconds(0.25f);
            bool busyMid = pc.StanceBusy > 0; yield return new WaitForSeconds(0.9f);
            Check(busyMid, "no shot in the middle of the roll");
            L($"after Q: urban t {pc.UrbanT:F2} side {pc.UrbanSide} lean input {pc.leanInput:F1} prone {pc.prone} swimming {pc.Swimming} blocked at {pc.StandBlockedAt:F1} ({pc.RoomBlocker}); at {pc.transform.position}, the stance busy {pc.StanceBusy:F2}");
            Check(pc.Urban && pc.UrbanSide == -1 && pc.UrbanT >= 1f, "Q lying down: rolled on to his left side");
            Check(Mathf.Abs(pcc.height - PlayerController.UrbanH) < 0.01f && Mathf.Abs(pcc.radius - PlayerController.UrbanR) < 0.01f, $"on his side: {Shape()} (0.30 x 0.15)");
            var tv = target ? target.transform.position + Vector3.up * 0.28f : far + across * 2.3f;
            LookAt(tv); yield return new WaitForSeconds(0.5f); LookAt(tv); yield return null;
            float camRoll = Mathf.DeltaAngle(0, cam.transform.eulerAngles.z), eyeH = ThirdPersonCamera.EyeOverGround;
            float worldCant = camRoll + (wc.View ? wc.View.UrbanCant : 0f);
            Check(camRoll >= 12f && camRoll <= 16f, $"the view tilts {camRoll:F1} deg (12-16)");
            Check(worldCant >= 70f && worldCant <= 85f, $"the rifle rolled {worldCant:F1} deg in all (70-85): {camRoll:F1} with the view and {(wc.View ? wc.View.UrbanCant : 0f):F1} on its own");
            Check(eyeH >= 0.24f && eyeH <= 0.28f, $"the eye {eyeH * 100:F1} cm over the ground (24-28)");
            Check(cam.nearClipPlane <= 0.03f && eyeH > cam.nearClipPlane + 0.1f, $"the near plane {cam.nearClipPlane:F2} m stays clear of the ground");
            // the line of the shot: from the eye, under the car, to his legs
            bool under = Physics.Raycast(cam.transform.position, cam.transform.forward, out var lh, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            string first = under ? (target && lh.collider.transform.IsChildOf(target.transform) ? "the man's legs" : lh.collider.name + (lh.collider.transform.IsChildOf(bodyCol.transform.parent) ? " (the car)" : "")) : "nothing";
            L($"the line of the shot from the eye meets: {first} at {(under ? lh.distance : 0):F1} m");
            float coverReady1 = wc.View ? wc.View.ArmCover() : 0f; yield return ArmPixels(v => pixReady1 = v);
            if (wc.View) L($"on his side at the ready, the arms:{wc.View.ArmParts()}; by bone:{wc.View.VisibleBones()}");
            yield return Shot("6_urban_prone_fp.png");
            wc.aimHeld = true; yield return new WaitForSeconds(0.7f); LookAt(tv); yield return null; yield return null;
            float coverAds1 = wc.View ? wc.View.ArmCover() : 0f; yield return ArmPixels(v => pixAds1 = v);
            if (wc.View)
            {
                L($"on his side on the sights, the arms:{wc.View.ArmParts()}; the body copy moved {ViewModel.UrbanArmsMoved * 100:F1} cm, the hands {ViewModel.UrbanHandsOff * 100:F2} cm off their places on the rifle");
                Check(ViewModel.UrbanHandsOff < 0.01f, "on his side both hands stay on the rifle (under 1 cm)");
                L($"on his side on the sights, the arms' vertices in the picture by bone:{wc.View.VisibleBones()}");
            }
            yield return Shot("6_urban_prone_ads_fp.png");
            L($"on his side: the arms cover {coverReady1 * 100:F1} % at the ready, {coverAds1 * 100:F1} % on the sights");
            L($"the arms in the picture, pixels (drawn and not drawn): on his front {pixReady0 * 100:F1} % at the ready, {pixAds0 * 100:F1} % on the sights; on his side {pixReady1 * 100:F1} %, {pixAds1 * 100:F1} %");
            Check(pixAds1 <= pixAds0 + 0.04f, $"on the sights on his side the arms take no more of the picture than on his front ({pixAds1 * 100:F1} against {pixAds0 * 100:F1} % of the pixels, 4 points either way)");
            Check(pixReady1 <= pixReady0 + 0.04f, $"at the ready on his side no more either ({pixReady1 * 100:F1} against {pixReady0 * 100:F1} %)");
            int h0 = wc.hits; wc.fireHeld = true; yield return new WaitForSeconds(0.14f); yield return Shot("7_urban_fire_fp.png"); yield return new WaitForSeconds(0.4f); wc.fireHeld = false; wc.aimHeld = false;
            int burst = wc.hits - h0;
            Check(burst > 0, $"the burst from under the car: {burst} hits on the man beyond it");
            yield return new WaitForSeconds(0.6f);
            yield return Third(true); yield return new WaitForSeconds(0.4f);
            L($"third person: body rolled {PlayerBodyPose.UrbanRollDeg:F1} deg (the part that set the height: {PlayerBodyPose.UrbanLowBone}), the bore {PlayerBodyPose.UrbanBoreH * 100:F1} cm and the head {PlayerBodyPose.UrbanHeadH * 100:F1} cm over the ground, the lowest part {PlayerBodyPose.UrbanLowest * 100:F1} cm clear; the rifle's line moved {PlayerBodyPose.UrbanAimErr:F2} deg by the roll");
            Check(PlayerBodyPose.UrbanAimErr >= 0f && PlayerBodyPose.UrbanAimErr < 1f, "the roll leaves the rifle laid where it was (under 1 deg)");
            Check(Mathf.Abs(PlayerBodyPose.UrbanRollDeg) >= 70f && Mathf.Abs(PlayerBodyPose.UrbanRollDeg) <= 85f, "the body rolled 70-85 deg");
            Check(PlayerBodyPose.UrbanBoreH >= 0.22f && PlayerBodyPose.UrbanBoreH <= 0.30f, $"the bore {PlayerBodyPose.UrbanBoreH * 100:F1} cm over the ground (24-28, 2 cm either way for the body's flesh)");
            Check(PlayerBodyPose.UrbanLowest >= -0.01f, "no part of him in the ground");
            yield return Shot("6_urban_prone_tps.png");
            yield return Side("6_urban_prone_side.png", new Vector3(2.4f, 0.55f, 0.2f), new Vector3(0, 0.25f, 0.5f));
            yield return Side("6_urban_prone_back.png", new Vector3(0.25f, 0.7f, -2.4f), new Vector3(0, 0.25f, 0.6f));
            // the other side
            pc.leanInput = 1; yield return new WaitForSeconds(2.0f);
            Check(pc.Urban && pc.UrbanSide == 1, "E lying down: from the left side through his front on to the right");
            yield return Side("6_urban_prone_right_back.png", new Vector3(0.25f, 0.7f, -2.4f), new Vector3(0, 0.25f, 0.6f));
            yield return Third(false);
            pc.leanInput = 0; yield return new WaitForSeconds(1.0f);
            Check(!pc.Urban && pc.UrbanT <= 0f && Mathf.Abs(pcc.height - PlayerController.ProneH) < 0.01f, "let go: back on his front beside the car (room for it)");
            pc.prone = false; yield return new WaitForSeconds(1.6f);
            Check(!pc.prone && Mathf.Abs(pcc.height - 1.8f) < 0.05f, $"up again beside the car: {Shape()}");
            if (target) Destroy(target);
        }

        yield return Calm();
        // ---- the room over him: a table, then a low slab ----
        PutAt(home, homeYaw); yield return new WaitForSeconds(0.6f);
        pc.prone = true; yield return new WaitForSeconds(2.2f);
        var p0 = pc.transform.position; var fw = Flat(pc.transform.forward).normalized; var rt0 = Quaternion.LookRotation(fw);
        var table = new GameObject("probe table"); var tc = p0 + fw * 0.2f;
        // (a material of the scene's own: the cube's default one is not in the build and it drew magenta)
        Material mat = null; foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (mr.sharedMaterial && mr.sharedMaterial.HasProperty("_BaseMap") && mr.gameObject.name.ToLower().Contains("wall")) { mat = mr.sharedMaterial; break; }
        if (!mat) foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (mr.sharedMaterial && mr.sharedMaterial.HasProperty("_BaseMap")) { mat = mr.sharedMaterial; break; }
        void Part(Transform parent, Vector3 c, Vector3 size, Quaternion r) { var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.transform.SetParent(parent, true); b.transform.SetPositionAndRotation(c, r); b.transform.localScale = size; if (mat) b.GetComponent<Renderer>().sharedMaterial = mat; }
        Part(table.transform, tc + Vector3.up * 0.74f, new Vector3(1.0f, 0.04f, 1.6f), rt0);
        foreach (var o in new[] { new Vector3(-0.46f, 0, -0.76f), new Vector3(0.46f, 0, -0.76f), new Vector3(-0.46f, 0, 0.76f), new Vector3(0.46f, 0, 0.76f) })
            Part(table.transform, tc + rt0 * o + Vector3.up * 0.36f, new Vector3(0.05f, 0.72f, 0.05f), rt0);
        Physics.SyncTransforms(); yield return new WaitForSeconds(0.3f);
        int r0 = PlayerController.StandRefused;
        pc.prone = false; yield return new WaitForSeconds(0.5f);
        Check(pc.prone && PlayerController.StandRefused > r0, $"under the table (top 0.72 m): Z does not stand him up: {pc.RoomBlocker}");
        yield return Shot("8_table_refused_fp.png");
        pc.prone = false; pc.crouch = true; yield return new WaitForSeconds(0.5f);
        Check(pc.prone && !pc.crouch, "under the table: C does not kneel him up either");
        yield return Third(true); yield return Side("8_under_table.png", new Vector3(2.6f, 0.9f, 0.6f), new Vector3(0, 0.35f, 0.4f)); yield return Third(false);
        pc.leanInput = 1; yield return new WaitForSeconds(0.9f);
        Check(pc.Urban, "under the table he can roll on to his side");
        pc.leanInput = 0; yield return new WaitForSeconds(0.9f);
        Check(!pc.Urban && pc.prone, $"and back on to his front (0.62 m under 0.72 m){(pc.Urban ? "; refused by " + pc.RoomBlocker : "")}");
        Destroy(table); yield return null; Physics.SyncTransforms();
        // a slab between his side (0.30) and his front (0.62)
        pc.leanInput = 1; yield return new WaitForSeconds(0.9f);
        var slab = GameObject.CreatePrimitive(PrimitiveType.Cube); slab.name = "probe slab"; if (mat) slab.GetComponent<Renderer>().sharedMaterial = mat; slab.transform.SetPositionAndRotation(p0 + fw * 0.2f + Vector3.up * 0.385f, rt0); slab.transform.localScale = new Vector3(1.6f, 0.05f, 2.2f);
        Physics.SyncTransforms(); yield return new WaitForSeconds(0.3f);
        r0 = PlayerController.StandRefused;
        pc.leanInput = 0; yield return new WaitForSeconds(0.9f);
        Check(pc.Urban && PlayerController.StandRefused > r0, $"under a slab at 0.36 m: he stays on his side (no room to roll on to his front): {pc.RoomBlocker}");
        pc.prone = false; yield return new WaitForSeconds(0.5f);
        Check(pc.prone && pc.Urban, "and cannot get up from there");
        yield return Third(true); yield return Side("9_under_slab.png", new Vector3(2.6f, 0.7f, 0.6f), new Vector3(0, 0.25f, 0.4f)); yield return Third(false);
        Destroy(slab); yield return null; Physics.SyncTransforms(); yield return new WaitForSeconds(0.3f);
        pc.leanInput = 0; yield return new WaitForSeconds(1.0f);
        Check(!pc.Urban, $"the slab gone: back on his front{(pc.Urban ? "; refused by " + pc.RoomBlocker : "")}");
        pc.prone = false; yield return new WaitForSeconds(1.6f);
        Check(!pc.prone && Mathf.Abs(pcc.height - 1.8f) < 0.05f, $"and up: {Shape()}");
        L($"posture checks: {fails} FAIL");
        L("done"); log.Close(); Application.Quit(0);
    }
}
