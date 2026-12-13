using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Benghazi.exe -techprobe: the technical and its crew, and the look of the game. Writes
// ../unity_shots_urp/techprobe.log and tech_*.png:
//   the truck       a ZU-23-2 technical and a KPV one from close (front three-quarter, side, the gun from above and
//                   behind, a wheel, the driver through the windscreen)
//   the driver      shot through the windscreen: what the round met first, the truck stops, the gunner is shaken and
//                   looks round, then fires again, wildly
//   the gunner      shot: the gun is silent; with both dead and the truck whole it is abandoned
//   the capture     E by the bed: the player on the gun, a mate at the wheel; the sight view; firing on the enemy;
//                   the mate driving and stopping on contact; E: down again, the controls his again
//   thrown off      on the gun again, the truck hit by a rocket: wrecked and burning, the player thrown clear
public class TechProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-techprobe")) return;
        on = true; var go = new GameObject("TechProbe"); DontDestroyOnLoad(go); go.AddComponent<TechProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";

    // a picture from the game's own camera (its post-processing and the HUD), placed for the shot
    // a man in the driver's seat, in numbers: the seat rig's distances, the bend of his knees, where his head is
    static float drvKnee = -1f, drvHead = -1f, drvHands = -1f;
    static string AtWheel(Animator a, TechnicalModel.Built M, Transform T, out float knee, out float headUp, out float hands)
    {
        float Bend(HumanBodyBones a1, HumanBodyBones b1, HumanBodyBones c1) { var A = a.GetBoneTransform(a1).position; var B = a.GetBoneTransform(b1).position; var C = a.GetBoneTransform(c1).position; return Vector3.Angle(A - B, C - B); }
        float kl = Bend(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot), kr = Bend(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        string ms = SeatRig.Measure(a, M.driverSeat, M.driverHandL, M.driverHandR, M.driverFootL, M.driverFootR, out _);
        float hl = Vector3.Distance(a.GetBoneTransform(HumanBodyBones.LeftHand).position, M.driverHandL.position) * 100f, hr = Vector3.Distance(a.GetBoneTransform(HumanBodyBones.RightHand).position, M.driverHandR.position) * 100f;
        knee = Mathf.Max(kl, kr); hands = Mathf.Max(hl, hr);
        // (13 Dec 2026, defect 246: measured over the truck's root his head read 14 cm low while the truck drove at 7 m/s - the
        //  body on its springs, his hips as low by the same 14 cm. Against the seat he sits in, both drivers are measured alike)
        headUp = Vector3.Dot(a.GetBoneTransform(HumanBodyBones.Head).position - M.driverSeat.position, M.driverSeat.up);
        return $"{ms}; knees bent {kl:F0}/{kr:F0} deg (a straight leg 180); his head {headUp:F2} m over the seat, head and hips {a.GetBoneTransform(HumanBodyBones.Head).position.y - T.position.y:F2}/{a.GetBoneTransform(HumanBodyBones.Hips).position.y - T.position.y:F2} m over the truck's root";
    }

    IEnumerator Frame(Vector3 from, Vector3 at, string file, float fov = 50f)
    {
        ThirdPersonCamera.Hold = true; MountedGun.ProbeFree = true; float f0 = cam.fieldOfView; var vm = pc.GetComponent<WeaponController>().View; bool vis = vm && vm.visible; if (vm) vm.visible = false;
        for (int i = 0; i < 3; i++) { cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = fov; yield return new WaitForEndOfFrame(); }
        // taken now (CaptureScreenshot writes at the end of a later frame - sometimes after the camera went back to him)
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex); yield return null;
        cam.fieldOfView = f0; ThirdPersonCamera.Hold = false; MountedGun.ProbeFree = false; if (vm) vm.visible = vis;
    }
    static string Chain(Transform t) { var s = ""; for (var p = t.parent; p; p = p.parent) s += $"{p.name}(s{p.localScale.x:F2},{(p.gameObject.activeSelf ? "on" : "OFF")}) "; return s; }
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    // the view behind the gun as it comes round from the tailgate and over the cab, raised: a picture at each pose, then
    // what draws over the upper part of the frame - the share of it each layer covers (each rendered alone on black),
    // the renderers within 3 m of the eye, the particle systems in view, and rows of the frame that are dark right
    // across (a band)
    IEnumerator GunView(MountedGun mg)
    {
        TopBands = 0;
        var poses = new (float y, float p)[] { (180, 0), (110, 5), (45, 10), (0, 0), (0, 20), (0, 40), (-30, 30), (30, 30), (0, 60) };
        int i = 0;
        foreach (var (y, p) in poses)
        {
            mg.ProbeAim(y, p);
            for (float t0 = 0; t0 < 1.4f; t0 += Time.deltaTime) yield return null;
            i++;
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, $"tech_gv_{i}_y{y:F0}_p{p:F0}.png"), shot.EncodeToPNG());
            L($"gun view {i}: laid yaw {y:F0} pitch {p:F0}, shown yaw {mg.ShownYaw:F0} up {mg.ShownUp:F0}; camera at {cam.transform.position:F2} near {cam.nearClipPlane:F2} far {cam.farClipPlane:F0} fov {cam.fieldOfView:F0}; {Bands(shot)}");
            Destroy(shot);
            {   // the same frame with the near plane at 0.2 m instead of 0.02 (depth precision)
                var g2 = new GameObject("near test"); var c2 = g2.AddComponent<Camera>(); c2.CopyFrom(cam); c2.enabled = false; c2.nearClipPlane = 0.2f;
                var rt2 = new RenderTexture(1600, 900, 24); c2.targetTexture = rt2; c2.Render(); RenderTexture.active = rt2;
                var t2 = new Texture2D(1600, 900, TextureFormat.RGB24, false); t2.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); t2.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, $"tech_gv_{i}_near02.png"), t2.EncodeToPNG());
                L($"   (a picture with the near plane at 0.2 m for comparison: {Bands(t2)})");
                c2.targetTexture = null; Destroy(rt2); Destroy(t2); Destroy(g2);
            }
            int tb = TopBands; Layers(i); TopBands = tb;
        }
        L($"the view behind the gun from the tailgate round over the cab, laid 0..60 deg: dark bands across the upper half of the picture {TopBands} - {P(TopBands == 0)}");
    }

    static int TopBands;
    static string Bands(Texture2D t)
    {
        int w = t.width, h = t.height; var px = t.GetPixels32(); var sb = new System.Text.StringBuilder("dark rows (>85% of the width dark) at ");
        int start = -1, n = 0;
        for (int y = h - 1; y >= -1; y--)
        {
            bool dark = false;
            if (y >= 0) { int d = 0; for (int x = 0; x < w; x += 4) { var c = px[y * w + x]; if (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f < 70f) d++; } dark = d > 0.85f * (w / 4); }
            if (dark && start < 0) start = y;
            if (!dark && start >= 0) { if ((h - 1 - start) * 100 / h < 50 && start - y >= h / 50) TopBands++; sb.Append($"{(h - 1 - start) * 100 / h}-{(h - 1 - (y + 1)) * 100 / h}% "); start = -1; n++; }
        }
        return n == 0 ? "no dark band" : sb.ToString() + "(from the top)";
    }

    void Layers(int shotNo)
    {
        var planes = GeometryUtility.CalculateFrustumPlanes(cam);
        var all = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy && r.isVisible && GeometryUtility.TestPlanesAABB(planes, r.bounds)).ToList();
        var go = new GameObject("layer camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.enabled = false;
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Color.black;
        var rt = new RenderTexture(480, 270, 24); var tex = new Texture2D(480, 270, TextureFormat.RGB24, false); c.targetTexture = rt;
        var sb = new System.Text.StringBuilder($"   layers over the upper 45% (share of the area): ");
        foreach (var layer in all.Select(r => r.gameObject.layer).Distinct().OrderBy(l => l))
        {
            c.cullingMask = 1 << layer; c.Render();
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 480, 270), 0, 0); tex.Apply(); RenderTexture.active = null;
            var px = tex.GetPixels32(); int hit = 0, tot = 0;
            for (int y = (int)(270 * 0.55f); y < 270; y++) for (int x = 0; x < 480; x++) { tot++; var q = px[y * 480 + x]; if (q.r + q.g + q.b > 12) hit++; }
            sb.Append($"{LayerMask.LayerToName(layer)}({layer}) {hit * 100f / tot:F0}%, ");
        }
        L(sb.ToString());
        // each candidate alone (on an unused layer for the moment): every particle system in view, anything over 40 m
        // across, and whatever the ray up the middle of the view meets
        var up = cam.ViewportPointToRay(new Vector3(0.5f, 0.85f));
        var cands = all.Where(r => r is ParticleSystemRenderer || r.bounds.size.magnitude > 40f || r.bounds.IntersectRay(up)).Take(400).ToList();
        var cover = new System.Collections.Generic.List<(Renderer r, float share)>();
        c.cullingMask = 1 << 31;
        foreach (var r in cands)
        {
            int keep = r.gameObject.layer; r.gameObject.layer = 31; c.Render(); r.gameObject.layer = keep;
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 480, 270), 0, 0); tex.Apply(); RenderTexture.active = null;
            var px = tex.GetPixels32(); int hit = 0, tot = 0;
            for (int y = (int)(270 * 0.55f); y < 270; y++) for (int x = 0; x < 480; x++) { tot++; var q = px[y * 480 + x]; if (q.r + q.g + q.b > 12) hit++; }
            if (hit > 0) cover.Add((r, hit * 100f / tot));
        }
        foreach (var (r, sh) in cover.OrderByDescending(x => x.share).Take(6))
            L($"   alone over the upper 45%: {sh:F0}% {Path3(r.transform)} [{r.GetType().Name}, {Vector3.Distance(cam.transform.position, r.bounds.center):F0} m, size {r.bounds.size:F0}, mat {(r.sharedMaterial ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name : "-")}{(r is ParticleSystemRenderer pr ? $", align {pr.alignment}, mode {pr.renderMode}, max size {pr.maxParticleSize:F1}" : "")}]");
        c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
        var eye = cam.transform.position;
        foreach (var r in all.Where(r => !(r is ParticleSystemRenderer) && r.bounds.SqrDistance(eye) < 9f).OrderBy(r => r.bounds.SqrDistance(eye)).Take(14))
            L($"   near the eye: {Path3(r.transform)} [{r.GetType().Name}, layer {r.gameObject.layer}, {Mathf.Sqrt(r.bounds.SqrDistance(eye)):F2} m, mat {(r.sharedMaterial ? r.sharedMaterial.name : "-")}, shadows {r.shadowCastingMode}]");
        foreach (var r in all.OfType<ParticleSystemRenderer>().OrderBy(r => r.bounds.SqrDistance(eye)).Take(10))
        {
            var ps = r.GetComponent<ParticleSystem>(); var vp = cam.WorldToViewportPoint(r.bounds.center);
            L($"   particles in view: {Path3(r.transform)} {(ps ? ps.particleCount : 0)} alive, {Vector3.Distance(eye, r.bounds.center):F0} m, size {r.bounds.size.magnitude:F0} m, on screen at ({vp.x:F2},{vp.y:F2}), max size {r.maxParticleSize:F2}, mat {(r.sharedMaterial ? r.sharedMaterial.name : "-")}");
        }
    }
    static string Path3(Transform t) { var s = t.name; for (int k = 0; k < 3 && t.parent; k++) { t = t.parent; s = t.name + "/" + s; } return s; }

    void Put(Vector3 at) { var c2 = pc.GetComponent<CharacterController>(); if (c2) c2.enabled = false; pc.transform.position = at + Vector3.up * 0.05f; if (c2) c2.enabled = true; }

    Technical Spawn(bool aa, Vector3 near, Vector3 face)
    {
        if (!NavMesh.SamplePosition(near, out var nh, 15f, NavMesh.AllAreas)) return null;
        var go = new GameObject(aa ? "Technical (ZU-23-2, probe)" : "Technical (KPV 14.5, probe)");
        go.transform.SetPositionAndRotation(nh.position, Quaternion.LookRotation(face));
        var t = go.AddComponent<Technical>(); t.Init(EnemyThreats.Instance, pc.transform, aa, 1);
        return t;
    }

    // what a round fired from 'from' at 'to' meets first (as the rifle sees it), and its damage given there
    string Fire(Vector3 from, Vector3 to, float damage)
    {
        var dir = (to - from).normalized;
        if (!Physics.Raycast(from, dir, out var h, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return "nothing";
        var d = h.collider.GetComponentInParent<Damageable>();
        string what = $"{h.collider.name} (of {(d ? d.name : "-")}) at {h.distance:F1} m";
        if (d) d.Hit(damage, h.point, dir);
        return what;
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "tech_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "techprobe.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "techprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        L($"deployed: graphics {GraphicsQuality.Name}, anisotropic {QualitySettings.anisotropicFiltering}, lod bias {QualitySettings.lodBias:F1}; player at {pc.transform.position:F1}");
        var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
        L($"camera: anti-aliasing {data.antialiasing} {data.antialiasingQuality}, post-processing {data.renderPostProcessing}, HDR {cam.allowHDR}; sun shadows {(RenderSettings.sun ? RenderSettings.sun.shadows.ToString() : "?")}");

        // ---- the trucks, held still for their portraits ----
        var fwd = Vector3.ProjectOnPlane(pc.transform.forward, Vector3.up).normalized;
        bool kpvMain = System.Environment.CommandLine.Contains("-kpvgun");             // the KPV one is the truck taken (the gun view over its cab)
        var zu = Spawn(!kpvMain, pc.transform.position + fwd * 16f, Quaternion.Euler(0, 90, 0) * fwd);
        var kpv = Spawn(kpvMain, pc.transform.position + fwd * 16f - Quaternion.Euler(0, 90, 0) * fwd * 14f, Quaternion.Euler(0, 90, 0) * fwd);
        L($"spawned: ZU {(zu ? zu.transform.position.ToString("F1") : "NONE")}, KPV {(kpv ? kpv.transform.position.ToString("F1") : "NONE")}; seated crew {SeatedCrew.Seated}, in an enemy character {SeatedCrew.WithLook} of {SeatedCrew.LookBodies} (characters {EnemyLook.Count})");
        if (!zu) { L("no technical - FAIL"); log.Close(); Application.Quit(1); yield break; }
        zu.ProbeHold(true); if (kpv) kpv.ProbeHold(true);
        foreach (var e in EnemyAI.All.ToList()) if (e && !e.IsDead && Vector3.Distance(e.transform.position, zu.transform.position) < 30f) e.Hit(999f, e.transform.position + Vector3.up, Vector3.forward);
        yield return new WaitForSeconds(1.0f);
        L($"models: {(GunFactory.MeshyBuilt > 0 ? "the owner's Meshy trucks" : "the drawn trucks")} ({GunFactory.MeshyBuilt} built)");
        // the frame's time with both trucks in view (VEH_PROCEDURAL=1 gives the drawn ones in the same build, for comparing)
        {
            ThirdPersonCamera.Hold = true; MountedGun.ProbeFree = true;
            var mid = (zu.transform.position + (kpv ? kpv.transform.position : zu.transform.position)) * 0.5f;
            cam.transform.position = mid - fwd * 2f + zu.transform.forward * 12f + Vector3.up * 3.5f;
            cam.transform.LookAt(mid + Vector3.up); yield return new WaitForSecondsRealtime(1.0f);
            var dts = new List<float>(); float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 4f) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
            dts.Sort(); L($"frame time, both trucks in view: mean {dts.Average():F2} ms, median {dts[dts.Count / 2]:F2} ms, 95th {dts[(int)(dts.Count * 0.95f)]:F2} ms over {dts.Count} frames; wheels {VehicleWheels.Ms / Mathf.Max(1, VehicleWheels.Frames):F3} ms a frame");
            ThirdPersonCamera.Hold = false; MountedGun.ProbeFree = false;
        }
        // ---- the eight liveries (the Meshy trucks): each truck in turn on one spot, front and rear three-quarter ----
        if (System.Environment.CommandLine.Contains("-liveries"))
        {
            var spot = zu.transform.position - Quaternion.Euler(0, 90, 0) * fwd * 7f; var face = Quaternion.Euler(0, 90, 0) * fwd;
            zu.gameObject.SetActive(false); if (kpv) kpv.gameObject.SetActive(false);
            foreach (bool aa in new[] { false, true })
                for (int kind = 0; kind < 4; kind++)
                {
                    TechnicalModel.ForceKind = kind; var t = Spawn(aa, spot, face); TechnicalModel.ForceKind = -1;
                    if (!t) { L($"livery {kind} {(aa ? "ZU" : "KPV")}: no room - FAIL"); continue; }
                    t.ProbeHold(true); yield return new WaitForSeconds(0.5f);
                    var tt = t.transform; var c = tt.position + Vector3.up * 1.1f; string nm = $"tech_livery_{(aa ? "zu" : "kpv")}_{kind}";
                    int tr = t.Model.body.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh).Sum(m => (int)(m.sharedMesh.triangles.Length / 3));
                    var paint = t.Model.body.GetComponentsInChildren<MeshRenderer>().Select(r => r.sharedMaterial ? r.sharedMaterial.name : "-").FirstOrDefault(n => n.Contains(" base"));
                    L($"livery {kind} {(aa ? "ZU-23-2" : "KPV")}: paint {paint}, {tr} triangles with crew and cab");
                    yield return Frame(c + tt.forward * 6.2f + tt.right * 4.0f + Vector3.up * 0.6f, c, nm + "_front.png", 50f);
                    yield return Frame(c - tt.forward * 6.2f - tt.right * 4.0f + Vector3.up * 1.2f, c, nm + "_rear.png", 50f);
                    Destroy(t.gameObject); yield return null;
                }
            zu.gameObject.SetActive(true); if (kpv) kpv.gameObject.SetActive(true);
            yield return new WaitForSeconds(0.3f);
        }
        var T = zu.transform; var M = zu.Model;
        int tris = M.body.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh).Sum(m => (int)(m.sharedMesh.triangles.Length / 3));
        L($"ZU technical: {M.body.GetComponentsInChildren<MeshRenderer>().Length} parts, {tris} triangles, shield {M.shield}, wheels {M.wheels?.Length}; driver {(M.driver ? M.driver.name : "none")} ({(M.driver && M.driver.GetComponentInChildren<Animator>() ? "the soldier's model" : "simple figure")}), gunner {(M.gunner ? M.gunner.name : "none")}");
        Vector3 C = T.position + Vector3.up * 1.0f;
        yield return Frame(C + T.forward * 6.5f + T.right * 3.8f + Vector3.up * 0.2f, C + Vector3.up * 0.1f, "tech_1_front_three_quarter.png", 50f);
        yield return Frame(C - T.right * 7.5f + T.forward * 0.6f + Vector3.up * 0.5f, C, "tech_2_side.png", 50f);
        yield return Frame(C - T.forward * 5.5f + T.right * 2.8f + Vector3.up * 2.6f, M.yaw.position, "tech_3_gun_from_behind.png", 50f);
        yield return Frame(C + T.forward * 3.4f - T.right * 1.6f + Vector3.up * 1.0f, M.yaw.position + T.forward * 0.6f, "tech_4_zu_close.png", 45f);
        yield return Frame(T.position + T.forward * 2.3f - T.right * 2.4f + Vector3.up * 0.55f, T.TransformPoint(new Vector3(-0.8f, 0.4f, 1.55f)), "tech_5_wheel.png", 40f);
        yield return Frame(T.TransformPoint(new Vector3(-0.3f, 1.55f, 4.2f)), M.driverSeat.position + Vector3.up * 0.6f, "tech_6_driver_through_windscreen.png", 40f);
        // the crew close: the gunner on his seat from the side and above, the driver through his side window
        if (M.gunnerSeat) yield return Frame(M.gunnerSeat.position - T.right * 2.4f - T.forward * 1.4f + Vector3.up * 1.6f, M.gunnerSeat.position + Vector3.up * 0.55f, "tech_6b_gunner_close.png", 42f);
        if (M.driverSeat) yield return Frame(M.driverSeat.position - T.right * 2.0f + T.forward * 0.5f + Vector3.up * 0.75f, M.driverSeat.position + Vector3.up * 0.55f, "tech_6c_driver_side.png", 45f);
        if (kpv) yield return Frame(kpv.transform.position + Vector3.up + kpv.transform.forward * 5.5f - kpv.transform.right * 4f + Vector3.up * 0.8f, kpv.transform.position + Vector3.up * 1.2f, "tech_7_kpv.png", 50f);
        // the seated gunners measured on their own seats: hips on the seat, hands on the handwheels/grips, feet on the rests
        foreach (var (tq, nm) in new[] { (zu, "ZU-23-2"), (kpv, "KPV") })
        {
            if (!tq || !tq.Model.gunner || !tq.Model.gunnerSeat) continue; var mm = tq.Model; var ga = mm.gunner.GetComponentInChildren<Animator>();
            if (!ga) { L($"seat {nm}: the gunner has no humanoid - FAIL"); continue; }
            string ms = SeatRig.Measure(ga, mm.gunnerSeat, mm.gunnerHandL, mm.gunnerHandR, mm.gunnerFootL, mm.gunnerFootR, out float worst);
            L($"seat {nm}, the enemy gunner: {ms}; worst {worst:F0} cm - {P(worst < 8f)}");
            var st = mm.gunnerSeat; var tt = tq.transform;
            yield return Frame(st.position - tt.right * 3.4f + tt.forward * 0.3f + Vector3.up * 1.5f, st.position + Vector3.up * 0.45f, $"tech_seat_{(tq == zu ? "zu" : "kpv")}_side.png", 40f);
            yield return Frame(st.position + tt.forward * 2.6f - tt.right * 1.6f + Vector3.up * 1.9f, st.position + Vector3.up * 0.5f, $"tech_seat_{(tq == zu ? "zu" : "kpv")}_front.png", 40f);
        }
        // how the seated men hold themselves (they sat hunched on the crouch clip: the gunner asleep on his breech, the
        // driver's head hanging): the back off the upright, the head on the neck, the knees against the hips
        foreach (var (tq, nm) in new[] { (zu, "ZU-23-2"), (kpv, "KPV") })
        {
            if (!tq) continue; var mm = tq.Model;
            var ga = mm.gunner ? mm.gunner.GetComponentInChildren<Animator>() : null;
            if (ga && mm.gunnerSeat)
            {
                string ps = SeatRig.Posture(ga, mm.gunnerSeat, out float back, out float drop, out float knee);
                var hd = ga.GetBoneTransform(HumanBodyBones.Head); float eyeOff = hd && mm.eye ? Vector3.Distance(hd.position + mm.gunnerSeat.up * 0.08f, mm.eye.position) * 100f : -1f;
                L($"posture {nm}, the gunner: {ps}; his eyes {eyeOff:F0} cm from the sight's eye point - {P(back >= 3.5f && back <= 8f && drop > -15f && drop < 40f && knee < 24f)}");
            }
            var da = mm.driver ? mm.driver.GetComponentInChildren<Animator>() : null;
            if (da && mm.driverSeat)
            {
                string ps = SeatRig.Posture(da, mm.driverSeat, out float back, out float drop, out float knee);
                var hd = da.GetBoneTransform(HumanBodyBones.Head); string roof = "no head"; float room = 99f; var dcrew = mm.driver.GetComponent<SeatedCrew>();
                if (hd)
                {
                    var hits = Physics.RaycastAll(hd.position, Vector3.up, 0.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Where(x => x.collider.transform.IsChildOf(tq.transform) && !x.collider.transform.IsChildOf(mm.driver)).ToArray();
                    if (hits.Length > 0) room = hits.Min(x => x.distance) * 100f;
                    roof = hits.Length > 0 ? $"the roof {room:F0} cm above the joint of his head (his skull needs 19; let down into the seat {(dcrew ? dcrew.Sink * 100f : 0f):F0} cm)" : "no roof collider above his head within 80 cm";
                }
                L($"posture {nm}, the driver: {ps}; {roof} - {P(back > -12f && back < 0f && drop > -15f && drop < 36f && knee < 16f && room >= 18.5f)}");
                if (tq == zu) L($"   the enemy driver at the wheel, for the commando to be held against: {AtWheel(da, mm, tq.transform, out drvKnee, out drvHead, out drvHands)}");
            }
        }
        // ---- the crew on watch (Technical.Watch): a man walks up to the truck during the infiltration ----
        {
            var home = pc.transform.position; var cc0 = pc.GetComponent<CharacterController>();
            void PutAt(Vector3 p) { if (cc0) cc0.enabled = false; pc.transform.position = p + Vector3.up * 0.05f; if (cc0) cc0.enabled = true; Physics.SyncTransforms(); }
            foreach (var lvl in new[] { Difficulty.Level.Beginner, Difficulty.Level.Advanced, Difficulty.Level.Expert, Difficulty.Level.NoSurvive })
            {
                Difficulty.Set(lvl, "techprobe watch"); var dp = Difficulty.P;
                // flat on the ground 30 m off for 4 s: nobody's
                pc.prone = true; pc.crouch = false; PutAt(T.position - T.right * 30f + T.forward * 2f);
                zu.ProbeForget(); MissionDirector.Infiltrating = true; zu.ProbeHold(false);
                yield return new WaitForSeconds(4f);
                float far = zu.Awareness; bool farSeen = zu.Spotted;
                // crouched and creeping 9 m off for 3 s: they are making him out
                pc.prone = false; pc.crouch = true; zu.ProbeForget(); PutAt(T.position - T.right * 9f - T.forward * 1f);
                yield return new WaitForSeconds(3f);
                float mid = zu.Awareness; bool midSeen = zu.Spotted;
                // on his feet 5 m from the side of the truck
                pc.crouch = false; zu.ProbeForget(); PutAt(T.position - T.right * 5f - T.forward * 1f); float t0 = Time.time, seen = -1, first = -1;
                for (float w = 0; w < 9f; w += Time.deltaTime) { if (seen < 0 && zu.Spotted) seen = Time.time - t0; if (zu.Spotted && zu.FirstRoundAt >= 0) { first = zu.FirstRoundAt - t0; break; } yield return null; }
                L($"watch, {lvl} (sees x{dp.awarenessRate:F2}, at once inside {dp.instantDetectDist:F1} m, {dp.visionHalfAngle:F0} deg either side, reacts in {dp.heavyReactSec:F2} s, gun {dp.turretYawSpeed:F0} deg/s): prone at 30 m for 4 s -> {far:F2}{(farSeen ? " SEEN" : "")}; crouched at 9 m for 3 s -> {mid:F2}{(midSeen ? " seen" : "")}; on his feet at 5 m -> seen by the {zu.SpottedBy} after {seen:F2} s, first round after {first:F2} s - {P(!farSeen && seen >= 0f && seen < 0.35f && first > 0f)}");
                if (lvl == Difficulty.Level.Beginner || lvl == Difficulty.Level.Expert)
                {
                    yield return new WaitForSeconds(0.3f);
                    yield return Frame(pc.transform.position + Vector3.up * 1.6f - T.right * 1.2f + T.forward * 0.6f, M.gunnerSeat.position + Vector3.up * 0.5f, $"tech_watch_{lvl}_gun_on_him.png", 50f);
                }
                MissionDirector.Infiltrating = false; zu.ProbeHold(true);
            }
            // on watch, nobody about: the gun going round, the heads turning (two looks 2.5 s apart)
            Difficulty.Set(Difficulty.Level.Expert, "techprobe watch"); PutAt(T.position - T.right * 60f); pc.prone = true;
            zu.ProbeForget(); MissionDirector.Infiltrating = true; zu.ProbeHold(false);
            float y0 = M.yaw.localEulerAngles.y, turned = 0f, yPrev = y0;
            for (int k = 0; k < 2; k++)
            {
                for (float w = 0; w < 2.5f; w += Time.deltaTime) { float yy = M.yaw.localEulerAngles.y; turned += Mathf.Abs(Mathf.DeltaAngle(yPrev, yy)); yPrev = yy; yield return null; }
                yield return Frame(M.gunnerSeat.position - T.right * 3.0f + T.forward * 1.6f + Vector3.up * 1.4f, M.gunnerSeat.position + Vector3.up * 0.5f, $"tech_watch_scan_{k}.png", 45f);
            }
            L($"on watch, Expert, nobody about for 5 s: the gun went round {turned:F0} deg, crew aware {zu.Awareness:F2}, spotted {zu.Spotted} - {P(turned > 20f && !zu.Spotted)}");
            MissionDirector.Infiltrating = false; zu.ProbeHold(true); pc.prone = false;
            Difficulty.Set(Difficulty.Level.Advanced, "techprobe"); PutAt(home); zu.ProbeForget();
            yield return null;
        }
        // the cab from inside: the dashboard, the round wheel, the seats
        {   // the gun and its gunner hidden for this one frame (the barrels swing low over the cab)
            var hid = M.yaw.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToList();
            if (M.gunner) hid.AddRange(M.gunner.GetComponentsInChildren<Renderer>().Where(r => r.enabled));
            if (M.driver) hid.AddRange(M.driver.GetComponentsInChildren<Renderer>().Where(r => r.enabled));
            foreach (var r in hid) r.enabled = false;
            var eye = T.TransformPoint(new Vector3(0.25f, 1.42f, -0.45f)); var aim = T.TransformPoint(new Vector3(-0.35f, 1.05f, 0.75f));
            var bl = Physics.Linecast(eye, aim, out var hb) ? $"{hb.collider.name} at {hb.distance:F2} m" : "clear";
            L($"cab frame: eye {eye:F2}, sight to the wheel {bl}; roof {(M.body ? M.body.GetComponentsInChildren<Renderer>().Max(r => r.bounds.max.y) - T.position.y : 0f):F2} m");
            yield return Frame(eye, aim, "tech_cab_inside.png", 55f);
            foreach (var r in hid) if (r) r.enabled = true;
        }
        // the city's cars: the saloon clean, burnt, on its roof; a refitted sedan's cabin
        L($"city cars: {CityCars.Saloons} saloons ({CityCars.Overturned} on their roofs), {CityCars.Refitted} cabins refitted");
        var holder = GameObject.Find("Cars");
        if (holder)
        {
            int n = 0;
            foreach (var key in new[] { "saloon", "saloon shot", "saloon burnt wreck", "saloon burnt overturned" })
            {
                Transform car = null; foreach (Transform c in holder.transform) if (c.name == key && c.gameObject.activeInHierarchy && (!car || (c.position - pc.transform.position).sqrMagnitude < (car.position - pc.transform.position).sqrMagnitude)) car = c;
                if (!car) { L($"no \"{key}\" in the city"); continue; }
                { var lod0 = car.Find("LOD0"); var rr = lod0 ? lod0.GetComponent<MeshRenderer>() : null; var lgd = car.GetComponent<LODGroup>();
                  L($"\"{key}\" at {car.position:F1} scale {car.lossyScale:F2} active {car.gameObject.activeInHierarchy}; LOD0 {(rr ? $"enabled {rr.enabled} visible {rr.isVisible} bounds {rr.bounds.center:F1} size {rr.bounds.size:F1} mats {rr.sharedMaterials.Length} null {rr.sharedMaterials.Count(m => !m)}" : "none")}; lodgroup {(lgd ? $"enabled {lgd.enabled} size {lgd.size:F2}" : "none")}; parent chain {Chain(car)}"); }
                var up = Vector3.up; var f = Vector3.ProjectOnPlane(car.forward, up).normalized; var r = Vector3.Cross(up, f); var mid = car.position + up * 0.6f;
                yield return Frame(mid + f * 4.2f + r * 3.2f + up * 1.0f, mid, $"car_{++n}_{key.Replace(' ', '_')}.png", 50f);
                if (key == "saloon") yield return Frame(car.position + up * 1.12f - f * 0.45f + r * 0.28f, car.position + up * 0.80f + f * 0.75f - r * 0.34f, "car_saloon_inside.png", 64f);
                if (key == "saloon burnt wreck") yield return Frame(car.position + up * 1.6f + r * 1.6f, car.position + up * 0.45f, "car_burnt_inside.png", 55f);
            }
            var byNear = holder.transform.Cast<Transform>().Where(c => c.gameObject.activeInHierarchy).OrderBy(c => (c.position - pc.transform.position).sqrMagnitude).ToList();
            foreach (Transform c in byNear)
                if (c.name.StartsWith("sedan") && !c.name.Contains("burnt") && c.Find("Cabin/Inside dash"))
                {
                    var cab = c.Find("Cabin"); var w = c.Find("Cabin/Inside dash").GetComponent<Renderer>().bounds.center;
                    yield return Frame(w - cab.forward * 0.62f + cab.right * 0.22f + Vector3.up * 0.30f, w + cab.forward * 0.15f - cab.right * 0.2f - Vector3.up * 0.08f, "car_sedan_inside.png", 70f); break;
                }
            foreach (Transform c in byNear)
                if (c.name.StartsWith("sedan") && c.name.Contains("burnt") && c.Find("Inside"))
                { var w = c.Find("Inside").GetComponent<Renderer>().bounds.center; yield return Frame(w + Vector3.up * 1.4f + Vector3.right * 0.8f, w, "car_sedan_burnt_inside.png", 55f); break; }
        }
        yield return Frame(pc.transform.position + Vector3.up * 1.7f - fwd * 2f, pc.transform.position + fwd * 30f + Vector3.up * 2f, "tech_8_street_look.png", 60f);

        // ---- the driver, through the windscreen ----
        zu.ProbeHold(false); if (kpv) kpv.ProbeHold(true);
        yield return new WaitForSeconds(0.5f);
        var head = M.driver.GetComponentInChildren<Animator>()?.GetBoneTransform(HumanBodyBones.Head);
        var dAim = head ? head.position : M.driverSeat.position + Vector3.up * 0.75f;
        var from = T.TransformPoint(new Vector3(-0.35f, 1.6f, 6f));
        string met = Fire(from, dAim, 45f);
        yield return null;
        L($"rifle round at the driver's head through the windscreen from 6 m: met {met}; driver alive {zu.DriverAlive} - {P(!zu.DriverAlive)}");
        if (zu.DriverAlive) { met = Fire(from, M.driverSeat.position + Vector3.up * 0.45f, 200f); L($"   again at his chest: met {met}; driver alive {zu.DriverAlive}"); }
        float stopT = 0; var p0 = T.position; yield return new WaitForSeconds(0.4f);
        L($"after the driver: shaken {zu.Shaken}, the truck moved {Vector3.Distance(p0, T.position):F2} m in 0.4 s - {P(zu.Shaken)}");
        yield return Frame(T.TransformPoint(new Vector3(-3.2f, 1.7f, 0.9f)), M.driverSeat.position + Vector3.up * 0.55f, "tech_9_driver_dead.png", 40f);
        int r0 = EnemyThreats.TechnicalRounds; Vector3 p1 = T.position;
        // (13 Dec 2026, defect 246: with no driver the truck rolls to a stop on its own way - the foot off the pedal, not on the
        //  brake - and from 5 m/s that is 1.5-2.5 m. Counted from the shot it read as "still driving" in one run of two. The
        //  roll is logged; "stopped" is judged on the last 6 s, once it has come to rest)
        Vector3 p2 = p1;
        for (stopT = 0; stopT < 9f; stopT += Time.deltaTime) { if (stopT < 3f) p2 = T.position; yield return null; }
        L($"9 s later: rounds fired {EnemyThreats.TechnicalRounds - r0} (wild {zu.Wild}), the truck rolled {Vector3.Distance(p1, p2):F2} m in the first 3 s, then moved {Vector3.Distance(p2, T.position):F2} m in 6 s - stopped {P(Vector3.Distance(p2, T.position) < 0.5f)}, fires again {P(EnemyThreats.TechnicalRounds > r0)}");

        // ---- the gunner ----
        var gHead = M.gunner.GetComponentInChildren<Animator>()?.GetBoneTransform(HumanBodyBones.Head);
        var gAim = gHead ? gHead.position : M.gunnerSeat.position + Vector3.up * 0.7f;
        met = Fire(gAim + (gAim - T.position).normalized * 12f + Vector3.up * 1.5f, gAim, 45f);
        yield return null;
        L($"rifle round at the gunner's head: met {met}; gun silent {!zu.GunnerAlive} - {P(!zu.GunnerAlive)}; with the driver dead too: abandoned {zu.Abandoned} - {P(zu.Abandoned)}");
        if (!zu.Abandoned) { foreach (var c in zu.GetComponentsInChildren<SeatedCrew>()) c.Die(); yield return null; L($"   (crew killed by hand) abandoned {zu.Abandoned}"); }
        yield return Frame(M.yaw.position + T.forward * -3.2f + T.right * -2.4f + Vector3.up * 1.2f, M.gunnerSeat.position + Vector3.up * 0.4f, "tech_10_gunner_dead.png", 45f);

        // ---- the capture ----
        int mates = SquadManager.Mates.Count(m => m && !m.IsDown);
        // the squad left where it is (it used to be brought to 6 m): a commando must take the wheel however far off he is
        float nearMate = SquadManager.Mates.Where(m => m && !m.IsDown).Select(m => Vector3.Distance(m.transform.position, T.position)).DefaultIfEmpty(-1f).Min();
        Put(M.yaw.position - T.right * 1.9f - Vector3.up * 1.3f);
        yield return new WaitForSeconds(0.4f);
        var mg = pc.GetComponent<MountedGun>();
        L($"by the bed: mounted gun {(mg ? "ready" : "MISSING")}, near {(mg && mg.Near == zu)}; squad standing {mates}");
        yield return Shot("tech_11_prompt.png");
        if (mg) mg.probePress = true;
        // the cinematic: the gunner heaved over the side, the mate at the door, the driver dragged out
        yield return null; float c0 = Time.time; int cs = 0; float[] at = { 1.25f, 1.75f, 2.5f + 1.0f, 2.5f + 1.6f, 2.5f + 2.2f };
        bool seatDone = false; float[] fall = { 0.95f, 1.2f, 1.45f, 1.75f, 2.2f }; int fs = 0;
        while (MountedGun.Cine && Time.time - c0 < 12f)
        {
            float ct = Time.time - c0;
            if (cs < at.Length && ct > at[cs]) { yield return Shot($"tech_cine_{cs + 1}.png"); cs++; }
            // the gunner's fall, four frames from off the truck's side (the cinematic camera left to run between them)
            if (fs < fall.Length && ct > fall[fs])
            {
                var cpos = cam.transform.position; var crot = cam.transform.rotation; float cf = cam.fieldOfView;
                yield return Frame(T.position - T.right * 5.2f + T.forward * 1.2f + Vector3.up * 1.6f, T.position - T.right * 1.2f + Vector3.up * 0.9f, $"tech_fall_{fs + 1}.png", 50f);
                cam.transform.SetPositionAndRotation(cpos, crot); cam.fieldOfView = cf; fs++;
            }
            // you on the gun's seat, as the cinematic hands you the gun: measured and seen from the side and front
            if (!seatDone && ct > 2.3f && pc.GetComponent<SeatPose>())
            {
                seatDone = true; var pa = pc.GetComponentInChildren<Animator>();
                string ms = SeatRig.Measure(pa, M.gunnerSeat, M.gunnerHandL, M.gunnerHandR, M.gunnerFootL, M.gunnerFootR, out float worst);
                L($"seat ZU-23-2, you after the heave: {ms}; worst {worst:F0} cm - {P(worst < 8f)}");
                var cpos = cam.transform.position; var crot = cam.transform.rotation; float cf = cam.fieldOfView;
                yield return Frame(M.gunnerSeat.position - T.right * 3.4f + T.forward * 0.3f + Vector3.up * 1.5f, M.gunnerSeat.position + Vector3.up * 0.45f, "tech_seat_you_side.png", 40f);
                yield return Frame(M.gunnerSeat.position + T.forward * 2.6f - T.right * 1.6f + Vector3.up * 1.9f, M.gunnerSeat.position + Vector3.up * 0.5f, "tech_seat_you_front.png", 40f);
                cam.transform.SetPositionAndRotation(cpos, crot); cam.fieldOfView = cf;
            }
            yield return null;
        }
        // where the two bodies came to rest: beside the truck (1.1-1.6 m off its side wanted), never under it
        foreach (var (rb, who) in new[] { (MountedGun.GunnerBody, "the gunner"), (MountedGun.DriverBody, "the driver") })
        {
            if (!rb) { L($"{who}'s body: no ragdoll - FAIL"); continue; }
            var hp = rb.HipsPos; var lp = T.InverseTransformPoint(hp); float halfW = 0.95f;
            float off = Mathf.Abs(lp.x) - halfW;
            bool under = false; foreach (var h in Physics.RaycastAll(hp + Vector3.up * 0.05f, Vector3.up, 2.5f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.transform.IsChildOf(T)) under = true;
            var ch = rb.Chest ? rb.Chest.position : hp; bool underC = false; foreach (var h in Physics.RaycastAll(ch + Vector3.up * 0.05f, Vector3.up, 2.5f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.transform.IsChildOf(T)) underC = true;
            L($"{who}'s body: hips {off:F2} m off the truck's {(lp.x < 0 ? "left" : "right")} side ({lp.z:F1} m along it), {(hp.y - T.position.y):F2} m up; the truck over his hips {under}, over his chest {underC}; landed {rb.Landed}, frozen {rb.IsFrozen} - {P(!under && !underC && off > 0.3f && off < 2.2f)}");
        }
        if (MountedGun.GunnerBody) { var gp = MountedGun.GunnerBody.HipsPos; yield return Frame(gp - T.right * 2.6f + T.forward * 1.6f + Vector3.up * 1.4f, gp + Vector3.up * 0.2f, "tech_fall_rest.png", 50f); }
        L($"cinematic: {Time.time - c0:F1} s, bodies dropped {MountedGun.BodiesDropped}, the gunner's drop {MountedGun.LastDropHeight:F2} m (heaved over the bed's side: his hips from 1.2-1.5 m), door shut again {(M.doorL ? Quaternion.Angle(M.doorL.localRotation, Quaternion.identity) < 1f : false)} - {P(MountedGun.BodiesDropped >= 2 && MountedGun.LastDropHeight > 0.6f && MountedGun.LastDropHeight < 1.6f)}");
        yield return new WaitForSeconds(0.3f);
        L($"E: on the gun {MountedGun.On}, the camera his {MountedGun.OwnsCamera}, captured {zu.Captured}, driver {(zu.Mate ? zu.Mate.name : "none")}, player controller off {!pc.enabled} - {P(MountedGun.On && zu.Captured)}");
        L($"a commando at the wheel at once: {(zu.Mate ? zu.Mate.name : "NONE")}, he was {MountedGun.DriverFrom:F0} m off (the nearest of the squad {nearMate:F0} m; the old 60 m rule would have {(nearMate >= 0 && nearMate < 60f ? "found him too" : "left the truck with no driver")}) - {P(zu.Mate != null)}");
        var foe = EnemyAI.All.Where(e => e && !e.IsDead).OrderBy(e => Vector3.Distance(e.transform.position, T.position)).FirstOrDefault();
        if (foe && mg) mg.LayOn(foe.transform.position + Vector3.up * 1.0f);
        yield return new WaitForSeconds(0.5f);
        yield return Shot("tech_12_on_the_gun.png");
        if (mg) yield return GunView(mg);
        int k0 = MountedGun.Kills, h0 = MountedGun.HitsOnMen, rnd0 = MountedGun.Rounds;
        if (mg) mg.probeFire = true;
        float rock = 0;
        for (float t = 0; t < 3f; t += Time.deltaTime) { if (foe && mg && !foe.IsDead) mg.LayOn(foe.transform.position + Vector3.up * 1.0f); rock = Mathf.Max(rock, GunClearance.Rock(zu.Model)); if (t > 0.5f && t < 0.6f) yield return Shot("tech_13_firing.png"); if (t > 1.4f && t < 1.5f && zu.Model.muzzleA) { var mz = zu.Model.muzzleA; yield return Frame(mz.position + mz.right * 2.2f - mz.forward * 0.8f + Vector3.up * 0.5f, mz.position + mz.forward * 0.6f, "tech_13c_muzzle.png", 40f); } yield return null; }
        if (mg) mg.probeFire = false;
        L($"the truck on its springs while the gun fires: rocked up to {rock:F1} deg - {P(rock > 0.4f && rock < 3.5f)}");
        // the gun swung right round, level: it must rise over the cab and come down again, never pass through it
        if (mg)
        {
            int bad = 0; float most = 0, minSeen = 99; bool shotCab = false;
            for (float t = 0; t < 6f; t += Time.deltaTime)
            {
                float y = Mathf.Lerp(-180f, 180f, Mathf.Clamp01(t / 4.5f)); mg.ProbeAim(y, 0f);
                yield return null;
                float need = GunClearance.MinUp(zu.Model, mg.ShownYaw);
                if (mg.ShownUp < need - 1.5f) bad++;
                most = Mathf.Max(most, mg.ShownUp); if (Mathf.Abs(Mathf.DeltaAngle(y, 180f)) < 10f) minSeen = Mathf.Min(minSeen, mg.ShownUp);
                if (!shotCab && Mathf.Abs(y) < 4f) { shotCab = true; yield return Frame(T.position + T.right * 6.5f + Vector3.up * 2.4f, T.position + Vector3.up * 1.6f, "tech_13b_over_the_cab.png", 50f); }
            }
            L($"the gun swung 360 deg level: frames through the cab {bad}; over the cab it rose to {most:F0} deg, over the tailgate it stood at {minSeen:F0} deg (lift table: {GunClearance.MinUp(zu.Model, 0):F0} deg ahead, {GunClearance.MinUp(zu.Model, 90):F0} deg abeam) - {P(bad == 0 && most >= Mathf.Min(3f, GunClearance.MinUp(zu.Model, 0) - 1f) && minSeen < 2f)}");
        }
        L($"3 s on the trigger at a man {(foe ? Vector3.Distance(foe.transform.position, T.position).ToString("F0") : "?")} m off: rounds {MountedGun.Rounds - rnd0}, ammo left {(mg ? mg.Ammo : -1)}, men hit {MountedGun.HitsOnMen - h0}, killed {MountedGun.Kills - k0} - {P(MountedGun.Rounds - rnd0 > 20)}");
        foreach (var e in EnemyAI.All.ToList()) if (e && !e.IsDead && Vector3.Distance(e.transform.position, T.position) < 70f) e.Hit(999f, e.transform.position + Vector3.up, Vector3.forward);
        var pd = T.position; for (float t = 0; t < 8f; t += Time.deltaTime) yield return null;
        L($"the street cleared within 70 m: the driver {zu.DriveState}; the truck moved {Vector3.Distance(pd, T.position):F1} m in 8 s (mate {(zu.Mate ? "at the wheel" : "none")}), top pace {Technical.TopPace:F1} m/s, braked for a man {Technical.ManBrakes} frames, our men stepped off its path {VehicleDrive.Yields} times - {P(Vector3.Distance(pd, T.position) > 3f || zu.DriveState.StartsWith("contact") || zu.DriveState.StartsWith("there"))}");
        // the commando who took the wheel: he sits as the enemy driver sat in this seat (the same back, the same bend of
        // the knees, his head at the same height under the roof, his hands as near the wheel) - not standing in the cab;
        // and he is not counted as down while he drives
        if (zu.Mate)
        {
            var ma = zu.Mate.GetComponentInChildren<Animator>(); var mAi = zu.Mate.GetComponent<SquadMateAI>();
            if (!ma || !ma.isHuman) L("the commando at the wheel: no humanoid to measure - FAIL");
            else
            {
                string aw = AtWheel(ma, M, T, out float mKnee, out float mHead, out float mHands);
                string mps = SeatRig.Posture(ma, M.driverSeat, out float mBack, out float mDrop, out float mKneeUp);
                var mHd = ma.GetBoneTransform(HumanBodyBones.Head); float mRoom = 99f;
                foreach (var mh in Physics.RaycastAll(mHd.position, Vector3.up, 0.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) if (mh.collider.transform.IsChildOf(T) && !mh.collider.transform.IsChildOf(zu.Mate.transform)) mRoom = Mathf.Min(mRoom, mh.distance * 100f);
                bool inSeat = zu.Mate.transform.IsChildOf(M.driverSeat);
                bool sat = inSeat && mBack > -12f && mBack < 0f && mKneeUp < 16f && mRoom >= 18.5f && mRoom < 60f && Mathf.Abs(mKnee - drvKnee) < 20f && Mathf.Abs(mHead - drvHead) < 0.06f && mHands < drvHands + 4f;
                L($"the commando at the wheel ({zu.Mate.name}), {Vector3.Distance(pd, T.position):F1} m driven: {aw}; {mps}; the roof {mRoom:F0} cm over the joint of his head; set in the driver's seat {inSeat} - {P(sat)}");
                L($"   against the enemy driver: knees {mKnee:F0} deg (his {drvKnee:F0}), head {mHead:F2} m (his {drvHead:F2}), hands {mHands:F0} cm off the wheel (his {drvHands:F0})");
                if (mAi) L($"the commando at the wheel is not a casualty: down {mAi.IsDown}, his status \"{mAi.StatusText}\", health {mAi.Health:F0} of {mAi.MaxHealth:F0}; his standing hit capsule on {(zu.Mate.GetComponent<CapsuleCollider>() ? zu.Mate.GetComponent<CapsuleCollider>().enabled : false)}, kept from harm at the wheel {mAi.AtWheel} - {P(!mAi.IsDown && mAi.AtWheel)}");
                yield return Frame(M.driverSeat.position - T.right * 2.5f + T.forward * 0.7f + Vector3.up * 0.55f, M.driverSeat.position + Vector3.up * 0.45f, "tech_mate_wheel_side.png", 38f);
                yield return Frame(M.driverSeat.position + T.forward * 3.2f - T.right * 0.5f + Vector3.up * 0.95f, M.driverSeat.position + Vector3.up * 0.5f, "tech_mate_wheel_front.png", 32f);
                // from inside, through the open cab: his legs
                yield return Frame(M.driverSeat.position + T.right * 0.95f + T.forward * 0.55f + Vector3.up * 0.35f, M.driverSeat.position + T.forward * 0.35f + Vector3.up * 0.05f, "tech_mate_wheel_legs.png", 62f);
            }
        }
        // ---- the fist on the cab roof: once, the driver gives them the tail; again, he stops ----
        if (mg && zu.Mate)
        {
            mg.ProbeAim(0f, 6f); yield return new WaitForSeconds(1.2f);                                             // laid ahead over the cab: the roof in the picture
            var fp0 = T.position; int nc0 = CabFist.NearCuts, b0 = CabFist.Blows, pf0 = CabFist.PosedFrames, sf0 = CabFist.SeenFrames; string ans0 = MountedGun.LastFist; float ft = Time.time;
            mg.probeFist = true; yield return null;
            bool s1 = false, s2 = false; float firstBlow = -1f;
            while (Time.time - ft < 1.3f)
            {
                if (firstBlow < 0 && CabFist.Blows > b0) firstBlow = Time.time - ft;
                if (!s1 && Time.time - ft > 0.14f) { s1 = true; yield return Shot("tech_18_fist_raised.png"); }
                if (!s2 && CabFist.Blows > b0) { s2 = true; yield return Shot("tech_19_fist_on_the_roof.png"); }
                yield return null;
            }
            L($"fist on the roof: {CabFist.Blows - b0} blows (first at {firstBlow:F2} s), the fist in the picture {CabFist.SeenFrames - sf0} of {CabFist.PosedFrames - pf0} frames, the sleeve cut open by the near plane in the picture {CabFist.NearCuts - nc0} frames; the arm short of the fist by at most {CabFist.ShortMax * 100f:F0} cm (the shoulder brought up to it); the hand closed {CabFist.FistClosed:F2} (tip to wrist over knuckle to wrist: under 1.3 a fist); the driver's answer \"{MountedGun.LastFist}\", order {zu.Ordered} - {P((MountedGun.LastFist == "tail" || MountedGun.LastFist == "halt") && CabFist.Blows - b0 == 2 && CabFist.SeenFrames - sf0 >= (CabFist.PosedFrames - pf0) * 0.8f && CabFist.NearCuts - nc0 == 0 && CabFist.FistClosed > 0f && CabFist.FistClosed < 1.3f)}");
            float f0 = Time.time; bool shotTurn = false;
            while (Time.time - f0 < 14f && zu.Ordered == Technical.Order.Turning && !zu.DriveState.StartsWith("in position"))
            { if (!shotTurn && Time.time - f0 > 2f) { shotTurn = true; yield return Frame(T.position - T.forward * 9f + T.right * 6f + Vector3.up * 3f, T.position + Vector3.up * 1.0f, "tech_16_fist_turning.png", 50f); } yield return null; }
            float tail = zu.TailAngle();
            L($"   {Time.time - f0:F1} s later: {zu.DriveState}, moved {Vector3.Distance(fp0, T.position):F1} m, the tail {tail:F0} deg off the threat - {P(MountedGun.LastFist == "halt" || (zu.DriveState.StartsWith("in position") && tail < 60f))}");
            yield return Frame(T.position - T.forward * 10f + T.right * 5f + Vector3.up * 3f, T.position + Vector3.up * 1.0f, "tech_17_fist_tail_on.png", 50f);
            // a second order to move, then the hard bang while he is at it
            if (zu.Ordered == Technical.Order.Turning) { mg.probeFist = true; yield return new WaitForSeconds(1.4f); }      // (in position: this one stops him)
            mg.probeFist = true; yield return new WaitForSeconds(1.8f);                                                 // a new order: on the move again
            var agent0 = zu.GetComponent<UnityEngine.AI.NavMeshAgent>(); float movingAt = agent0 ? agent0.velocity.magnitude : 0;
            int hb0 = CabFist.Blows; mg.probeFist = true;                                                              // the hard one, while he drives
            L($"   moving at {movingAt:F1} m/s ({zu.DriveState}) when the hard bang came");
            yield return new WaitForSeconds(0.45f); yield return Shot("tech_20_fist_hard.png");
            yield return new WaitForSeconds(1.05f);
            var hp = T.position; yield return new WaitForSeconds(1.0f);
            var agent = zu.GetComponent<UnityEngine.AI.NavMeshAgent>();
            L($"second bang (hard): order {zu.Ordered}, {zu.DriveState}; moved {Vector3.Distance(hp, T.position):F2} m in the second after, speed {(agent ? agent.velocity.magnitude : 0):F2} m/s; hard blows {CabFist.Blows - hb0} - {P(CabFist.Blows - hb0 == 3)}; bangs {Technical.Bangs}, tail turns {Technical.TailTurns}, halts {Technical.OrderHalts} - {P(zu.Ordered == Technical.Order.Halted && Vector3.Distance(hp, T.position) < 0.3f)}");
        }
        yield return Frame(T.position + T.forward * 7f + T.right * 4f + Vector3.up * 2.2f, T.position + Vector3.up * 1.2f, "tech_14_captured.png", 50f);
        ThirdPersonCamera.Hold = false;
        if (mg) mg.probePress = true;
        yield return new WaitForSeconds(0.5f);
        bool grounded = Physics.Raycast(pc.transform.position + Vector3.up, Vector3.down, out var gh, 2.5f) && !gh.collider.transform.IsChildOf(T);
        L($"E again: on the gun {MountedGun.On}, player controller {pc.enabled}, character controller {pc.GetComponent<CharacterController>().enabled}, {Vector3.Distance(pc.transform.position, T.position):F1} m from the truck, on the ground {grounded} - {P(!MountedGun.On && pc.enabled && grounded)}; {MountedGun.Report}");
        yield return new WaitForSeconds(1.0f);

        // ---- on it again, and a rocket into it ----
        Put(M.yaw.position - T.right * 1.9f - Vector3.up * 1.3f); yield return new WaitForSeconds(0.3f);
        if (mg) mg.probePress = true; yield return new WaitForSeconds(0.5f);
        { float w0 = Time.time; while (MountedGun.Cine && Time.time - w0 < 8f) yield return null; }
        bool onAgain = MountedGun.On; float hp0 = ph.Health;
        PlayerOrdnance.Explode(T.position + Vector3.up * 0.8f + T.forward * 1.5f, 9.5f, 280f, 900f, 0f, null);
        yield return new WaitForSeconds(0.6f);
        L($"rocket into the captured truck (player on the gun {onAgain}): wrecked {zu.Wrecked}, player thrown {(!MountedGun.On)}, ejects {MountedGun.Ejects}, health {hp0:F0} -> {ph.Health:F0} (invulnerable in the probe) - {P(zu.Wrecked && !MountedGun.On && MountedGun.Ejects > 0)}");
        yield return new WaitForSeconds(2.0f);
        yield return Frame(T.position + T.forward * 8f + T.right * 5f + Vector3.up * 2.5f, T.position + Vector3.up, "tech_15_wrecked.png", 50f);
        L($"totals: drivers killed {Technical.DriversKilled}, abandoned {Technical.Abandons}, taken {Technical.Commandeers}, crew killed {SeatedCrew.Killed} (headshots {SeatedCrew.Headshots}), mounts {MountedGun.Mounts}, rounds {MountedGun.Rounds}");
        L("done"); log.Close();
        Application.Quit();
    }
}
