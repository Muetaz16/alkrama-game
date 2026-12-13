using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// -heaveprobe: the dead gunner heaved over the side of a captured gun truck, to each side in turn and with the gun
// left at different bearings (the twin 23's seat is beside its pedestal and turns with it; the 14.5's is behind it).
// Where the body comes to rest is measured each time: on the road beside the truck, on the side asked - never left
// in the bed. "-heavereps N": each case N times (2). "-heaveonly left": only the cases whose name holds that.
// "-heavevalve": the gunner let go level with his seat again (near the driver's door), to see the driver put down clear
// of him. "-heavemate": one of the squad left to drag the driver out (one man a heave: no more heaves than men).
[DefaultExecutionOrder(32000)]
public class HeaveProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-heaveprobe")) return;
        on = true; var go = new GameObject("HeaveProbe"); DontDestroyOnLoad(go); go.AddComponent<HeaveProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; CharacterController pcc; WeaponController wcon;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";
    bool holding; Vector3 hFrom, hAt; float hFov;
    void Hold(Vector3 from, Vector3 at, float fov) { ThirdPersonCamera.Hold = true; holding = true; hFrom = from; hAt = at; hFov = fov; Apply(); }
    void Release() { holding = false; ThirdPersonCamera.Hold = false; }
    void Apply() { if (!holding || !cam) return; cam.transform.position = hFrom; cam.transform.LookAt(hAt); cam.fieldOfView = hFov; if (wcon && wcon.View) wcon.View.visible = false; }
    void LateUpdate() => Apply();
    void Update() { for (int i = EnemyAI.All.Count - 1; i >= 0; i--) { var x = EnemyAI.All[i]; if (x && x.gameObject.activeSelf) x.gameObject.SetActive(false); } }
    void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeDraw;
    void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeDraw;
    void BeforeDraw(UnityEngine.Rendering.ScriptableRenderContext c, Camera k) { if (k == cam) Apply(); }
    IEnumerator Frame(Vector3 from, Vector3 at, string file, float fov = 45f)
    {
        for (int i = 0; i < 3; i++) { Hold(from, at, fov); yield return new WaitForEndOfFrame(); }
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
        Release();
    }
    static Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var h, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.point : p;
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    void PutAt(Vector3 p) { if (pcc) pcc.enabled = false; pc.transform.position = Ground(p) + Vector3.up * 0.05f; if (pcc) pcc.enabled = true; Physics.SyncTransforms(); }
    static string Arg(string name, string or) { var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1]; return or; }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "heave_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "heaveprobe.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "heaveprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); pcc = pc.GetComponent<CharacterController>(); wcon = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wcon) { wcon.externalInput = true; if (wcon.View) wcon.View.visible = false; } if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var s in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) s.enabled = false;
        var cl = System.Environment.GetCommandLineArgs(); bool valve = cl.Contains("-heavevalve"), withMate = cl.Contains("-heavemate");
        var men = FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None).ToList(); MountedGun.ProbeNearDoor = valve;
        foreach (var e in men) e.gameObject.SetActive(false);      // (nobody to take the wheel: the driver stays, the cinematic ends with the gunner)
        foreach (var t in Technical.All.ToList()) if (t) t.ProbeHold(true);
        MissionDirector.Infiltrating = false; EnemyAI.Stealth = false;
        var home = pc.transform.position; var fw = Flat(pc.transform.forward).normalized;
        // a place with open, level ground all round it: both sides of the truck must be free
        Vector3 spot = home; Vector3 heading = fw; float bestEdge = -1;
        for (float r = 8f; r <= 32f; r += 4f)
            for (int i = 0; i < 16; i++)
            {
                var d = Quaternion.Euler(0, i * 22.5f, 0) * fw;
                if (!NavMesh.SamplePosition(home + d * r, out var nh, 3f, NavMesh.AllAreas)) continue;
                float edge = NavMesh.FindClosestEdge(nh.position, out var eh, NavMesh.AllAreas) ? eh.distance : 0;
                if (edge <= bestEdge || Mathf.Abs(nh.position.y - home.y) > 0.4f) continue;
                // (nothing standing there and nothing lying there, triggers too: a body must come down on bare ground)
                if (Physics.CheckBox(nh.position + Vector3.up * 1.45f, new Vector3(5f, 1.25f, 5f), Quaternion.identity, ~0, QueryTriggerInteraction.Collide)) continue;
                bestEdge = edge; spot = nh.position; heading = d;
            }
        L($"the place: {spot:F1}, {Flat(spot - home).magnitude:F0} m from where he starts, {bestEdge:F1} m of walkable ground round it{(bestEdge < 3.5f ? " - TOO LITTLE" : "")}");
        int reps = int.TryParse(Arg("-heavereps", "2"), out var rp) ? Mathf.Clamp(rp, 1, 30) : 2; string only = Arg("-heaveonly", "");
        var cases = new (bool aa, float yaw, int side)[] { (true, 0, 1), (true, 0, -1), (true, 90, 1), (true, 90, -1), (true, 180, 1), (true, 180, -1), (false, 0, 1), (false, 0, -1) };
        int pass = 0, n = 0, onOne = 0, withDriver = 0, late = 0, moved = 0; float nearest = 99f, lateUp = 0f, longest = 0f; MountedGun.ProbeFree = true;
        L($"   (the gunner let go {(valve ? "level with his seat, as before the fix" : "from the rear half of the bed over the door side")}; {(withMate ? $"one of {men.Count} men at the door each time" : "nobody to take the wheel")})");
        foreach (var (aa, yaw, side) in cases)
            for (int k = 0; k < reps; k++)
            {
                if (only != "" && !$"{(aa ? "23" : "145")}_gun{yaw:F0}_{(side > 0 ? "right" : "left")}".Contains(only)) continue;
                string tag = $"{(aa ? "23" : "145")}_gun{yaw:F0}_{(side > 0 ? "right" : "left")}_{k + 1}"; n++;
                var go = new GameObject($"Technical (heave probe {tag})"); go.transform.SetPositionAndRotation(spot, Quaternion.LookRotation(heading));
                var t = go.AddComponent<Technical>(); t.Posted = true; t.Init(EnemyThreats.Instance, pc.transform, aa, 1); t.ProbeHold(true);
                PutAt(spot - heading * 9f); yield return new WaitForSeconds(0.7f);
                var T = t.transform; var M = t.Model;
                M.yaw.localRotation = Quaternion.Euler(0, yaw, 0); if (M.cradle) M.cradle.localRotation = Quaternion.identity;
                yield return null; yield return null;                                      // (the crew follow the gun round)
                foreach (var c in t.GetComponentsInChildren<SeatedCrew>()) c.Die();
                t.ProbeHold(false); yield return null; yield return null;
                if (!t.Abandoned) { L($"{tag}: the truck not abandoned with its crew dead - FAIL"); Destroy(go); yield return null; continue; }
                MountedGun.ProbeSide = side; MountedGun.GunnerBody = null;
                PutAt(M.yaw.position - T.right * 1.9f); yield return new WaitForSeconds(0.4f);
                var mg = pc.GetComponent<MountedGun>();
                SquadMateAI man = null; if (withMate) { man = men.FirstOrDefault(x => x); if (!man) { L($"{tag}: no man of the squad left for the door - skipped"); Destroy(go); n--; yield return null; continue; } man.gameObject.SetActive(true); yield return null; }
                if (!mg || mg.Near != t) { L($"{tag}: the gun not within reach (mounted gun {(mg ? "there" : "missing")}) - FAIL"); Destroy(go); yield return null; continue; }
                mg.probePress = true; yield return null;
                float c0 = Time.time, top = -9f, letAt = -1; bool s1 = false, s2 = false; Vector3 atLet = default;
                var camFrom = T.position - T.forward * 6.2f + Vector3.up * 2.6f; var camAt = T.position - T.forward * 1.2f + Vector3.up * 0.9f;
                while (MountedGun.Cine && Time.time - c0 < 12f)
                {
                    float ct = Time.time - c0; var b = MountedGun.GunnerBody;
                    if (b && b.On) { var lp = T.InverseTransformPoint(b.HipsPos); top = Mathf.Max(top, lp.y); if (b.Carried) { letAt = ct; atLet = T.InverseTransformPoint(b.ChestPos); } }
                    if (!s1 && ct > 1.35f && k == 0) { s1 = true; yield return Frame(camFrom, camAt, $"heave_{tag}_a_carried.png", 50f); }
                    if (!s2 && ct > 2.0f && k == 0) { s2 = true; yield return Frame(camFrom, camAt, $"heave_{tag}_b_falling.png", 50f); }
                    yield return null;
                }
                float cine = Time.time - c0; string laid = MountedGun.ProbeHeave;
                yield return new WaitForSeconds(3.0f);
                var rb = MountedGun.GunnerBody; bool ok = false; string res = "no body under physics";
                // still moving 3 s after the cinematic: how high his hips then, and how long until he lies still (7 s at most)
                string settle = "";
                if (rb && !rb.Landed)
                {
                    float up3 = rb.HipsPos.y - T.position.y, w = 0f; while (!rb.Landed && w < 4f) { w += Time.deltaTime; yield return null; }
                    late++; lateUp = Mathf.Max(lateUp, rb.HipsPos.y - T.position.y); longest = Mathf.Max(longest, 3f + w);
                    settle = $"; 3 s after it his hips were {up3:F2} m up and he had not come to rest - at rest {(rb.Landed ? $"{3f + w:F1} s after it" : "NOT within 7 s")}";
                    // how he lies then: each part's height over the road and its pace, and what he rests against
                    var parts = rb.GetComponentsInChildren<Rigidbody>();
                    settle += "; his parts (m up, m/s): " + string.Join(", ", parts.Select(p => $"{p.name.Replace("mixamorig:", "")} {p.position.y - T.position.y:F2} {p.linearVelocity.magnitude:F2}{(p.isKinematic ? " held" : "")}{(p.IsSleeping() ? " asleep" : "")}"));
                    var by = Physics.OverlapSphere(rb.HipsPos, 0.7f, ~0, QueryTriggerInteraction.Ignore).Where(c => !c.transform.IsChildOf(rb.transform) && !(c is MeshCollider) && !(c is TerrainCollider)).Select(c => $"{c.transform.root.name}/{c.name}").Distinct().Take(5).ToArray();
                    settle += $"; within 0.7 m of his hips: {(by.Length > 0 ? string.Join(", ", by) : "nothing but the ground")}; frozen {rb.IsFrozen}";
                    var hp2 = rb.HipsPos; yield return Frame(hp2 - T.right * 2.4f - T.forward * 1.2f + Vector3.up * 1.1f, hp2 + Vector3.up * 0.1f, $"heave_{tag}_unsettled.png", 45f);
                }
                if (rb)
                {
                    var hp = rb.HipsPos; var lp = T.InverseTransformPoint(hp); float off = Mathf.Abs(lp.x) - 0.95f, up = hp.y - T.position.y;
                    bool under = false; foreach (var h in Physics.RaycastAll(hp + Vector3.up * 0.05f, Vector3.up, 2.5f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.transform.IsChildOf(T)) under = true;
                    ok = !under && off > 0.3f && off < 2.2f && up < 0.35f && (lp.x > 0) == (side > 0);
                    res = $"his hips {off:F2} m off the truck's {(lp.x < 0 ? "left" : "right")} side ({lp.z:F1} m along it), {up:F2} m up (on the road: under 0.35), the truck over him {under}; his chest was at {atLet:F2} in the truck when the hands had him last ({letAt:F2} s); landed {rb.Landed}";
                }
                var db = MountedGun.DriverBody; if (MountedGun.ProbeDriverShift > 0.01f) moved++;
                if (rb && db)
                {
                    // the driver's body is put out of the left door after it: the two must not lie on one another
                    float gap = 99f; foreach (var a in rb.GetComponentsInChildren<Rigidbody>()) foreach (var b2 in db.GetComponentsInChildren<Rigidbody>()) gap = Mathf.Min(gap, Vector3.Distance(a.position, b2.position));
                    var dl = T.InverseTransformPoint(db.HipsPos); withDriver++; nearest = Mathf.Min(nearest, gap); bool lying = gap < 0.3f; if (lying) onOne++;
                    res += $"; the driver's body at ({dl.x:F1}, {dl.z:F1}) in the truck, {dl.y:F2} m up, the two bodies {gap:F2} m apart at their nearest, bone to bone (on one another: under 0.3), the driver put {MountedGun.ProbeDriverShift:F1} m further along{(man ? ", dragged out by " + man.name : "")}"; ok &= !lying;
                }
                res += settle; if (ok) pass++;
                if (k == 0) yield return Frame(camFrom, camAt, $"heave_{tag}_c_rest.png", 50f);
                L($"{tag}: {(aa ? "the twin 23" : "the 14.5")}, its gun left {yaw:F0} deg round, the dead gunner to go over the {(side > 0 ? "right" : "left")}: {laid}; the cinematic {cine:F1} s; {res} - {P(ok)}");
                if (mg) mg.Dismount(); yield return new WaitForSeconds(0.4f);
                // nothing of this heave left lying where the next body will come down
                int left = 0; foreach (var r in FindObjectsByType<EnemyRagdoll>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { Destroy(r.gameObject); left++; }
                foreach (var c in FindObjectsByType<SeatedCrew>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (!c.transform.IsChildOf(go.transform)) { Destroy(c.gameObject); left++; }
                Destroy(go); PutAt(spot - heading * 9f); yield return new WaitForSeconds(0.3f);
                if (left > 1) L($"   ({left} bodies cleared away after it)");
            }
        MountedGun.ProbeSide = 0; MountedGun.ProbeFree = false;
        L($"the dead gunner beside the truck, on the side asked, never left in the bed, never on the driver's body: {pass} of {n} heaves - {P(pass == n && n > 0)}");
        L($"the gunner's body and the driver's: on one another in {onOne} of {withDriver}, at their nearest {nearest:F2} m apart; the driver put further along the truck in {moved} - {P(onOne == 0 && withDriver > 0)}");
        L($"bodies found propped up and pushed over before they were frozen: {EnemyRagdoll.Toppled}");
        L($"still moving 3 s after the cinematic: {late} of {n}; the longest to lie still {longest:F1} s, his hips then at most {lateUp:F2} m up - {P(lateUp < 0.35f)}");
        L("done"); log.Close(); Application.Quit(0);
    }
}
