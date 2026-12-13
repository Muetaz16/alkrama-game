using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Benghazi.exe -carbombprobe: the two car bombs (EnemyThreats: the old saloon, GunFactory.Saloon; the owner's sports
// coupe, Resources/Vehicles/CarBombSport). Writes ../unity_shots_urp/carbombprobe.log and carbomb_*.png:
//   side by side   the two standing on the Corniche in daylight, a man at the coupe's wheel; their triangles
//   the coupe      sent at the player: pictures beside it as it comes (the wheels turning and steering, the glass with
//                  the man behind it), its wheels' log (turned against travelled, ~1.0; each tyre's bottom on the road)
//   the glass      a round from in front of the windscreen at the driver's chest: the first thing it meets must be him
//   the driver     shot: the coupe rolls to a stop and goes off where it stands; pictures of what the fire leaves
//   the saloon     sent the same way, its wheels logged (it must be as it was)
//   by turns       four car bombs sent one after another with nothing forced: both kinds, never the same twice running
//   the console    every error and warning while it ran
public class CarBombProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-carbombprobe")) return;
        on = true; var go = new GameObject("CarBombProbe"); DontDestroyOnLoad(go); go.AddComponent<CarBombProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; int errors, warnings; readonly List<string> msgs = new();
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";

    bool forcing; Vector3 fFrom, fAt; float fFov; Transform follow; Vector3 fOff, fAtOff;
    void OnEnable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Force; Application.logMessageReceivedThreaded += OnLog; }
    void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Force; Application.logMessageReceivedThreaded -= OnLog; }
    void OnLog(string m, string st, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; lock (msgs) msgs.Add("ERROR " + m); }
        else if (t == LogType.Warning) { warnings++; lock (msgs) msgs.Add("WARNING " + m); }
    }
    void Force(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        if (follow) { fFrom = follow.TransformPoint(fOff); fAt = follow.TransformPoint(fAtOff); }
        cam.transform.position = fFrom; cam.transform.LookAt(fAt); cam.fieldOfView = fFov;
        var vm = pc ? pc.GetComponent<WeaponController>().View : null; if (vm) vm.visible = false;
    }

    IEnumerator Frame(Vector3 from, Vector3 at, string file, float fov = 50f)
    {
        ThirdPersonCamera.Hold = true; float f0 = cam.fieldOfView;
        fFrom = from; fAt = at; fFov = fov; forcing = true;
        for (int i = 0; i < 4; i++) { if (!follow) { cam.transform.position = from; cam.transform.LookAt(at); } cam.fieldOfView = fov; yield return new WaitForEndOfFrame(); }
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
        forcing = false; yield return null;
        cam.fieldOfView = f0; ThirdPersonCamera.Hold = false;
    }
    IEnumerator Follow(Transform t, Vector3 off, Vector3 atOff, string file, float fov = 45f)
    {
        // the side of the car with nothing between it and the camera (a wall beside the road put the first one in the plaster)
        bool Clear(Vector3 o) { var a = t.TransformPoint(atOff); var b = t.TransformPoint(o); return !Physics.Linecast(a + (b - a).normalized * 2.6f, b, ~(1 << 2), QueryTriggerInteraction.Ignore); }
        if (!Clear(off)) { var m = new Vector3(-off.x, off.y, off.z); if (Clear(m)) off = m; else { var r = new Vector3(off.x * 0.6f, off.y + 1.2f, off.z); if (Clear(r)) off = r; } }
        follow = t; fOff = off; fAtOff = atOff;
        yield return Frame(t.TransformPoint(off), t.TransformPoint(atOff), file, fov);
        follow = null;
    }

    static float Ground(Vector3 p, Transform skip)
    {
        // from half a metre over the hub (from higher, a lamp's arm or a sign over the road was taken for the ground)
        var hs = Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 2.5f, ~(1 << 2), QueryTriggerInteraction.Ignore).OrderBy(h => h.distance);
        foreach (var h in hs) if (!skip || !h.transform.IsChildOf(skip)) return h.point.y;
        return float.NaN;
    }

    static int Tris(GameObject g)
    {
        int n = 0;
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) { var m = mf.sharedMesh; if (!m) continue; for (int i = 0; i < m.subMeshCount; i++) n += (int)m.GetIndexCount(i) / 3; }
        return n;
    }

    // the wheels as they go: turned against travelled, the steer, each tyre's bottom over the road under it
    float worstGap, worstSink; float maxSteer; readonly List<float> gaps = new();
    void Wheels(CarBomb cb, string tag)
    {
        var vw = cb ? cb.GetComponent<VehicleWheels>() : null; if (!vw) { L($"   {tag}: no wheels component"); return; }
        var parts = new List<string>();
        foreach (var w in vw.wheels)
        {
            if (!w.pivot) continue;
            float g = Ground(w.pivot.position, cb.transform), gap = w.pivot.position.y - w.r - g;
            if (!float.IsNaN(g) && Mathf.Abs(w.travelled) > 1f) { worstGap = Mathf.Max(worstGap, gap); worstSink = Mathf.Min(worstSink, gap); gaps.Add(gap); }
            maxSteer = Mathf.Max(maxSteer, Mathf.Abs(w.steer));
            parts.Add($"{w.pivot.name.Replace("wheel pivot ", "")}: r {w.r:F3} turned/went {(Mathf.Abs(w.travelled) > 0.5f ? w.rolled / w.travelled : 0):F3} ({w.travelled:F1} m) steer {w.steer:+0.0;-0.0} gap {gap * 100:+0.0;-0.0} cm");
        }
        L($"   {tag}: speed {vw.Speed:F1} m/s | " + string.Join(" | ", parts));
    }

    static float Ratio(CarBomb cb)
    {
        var vw = cb ? cb.GetComponent<VehicleWheels>() : null; if (!vw) return 0;
        var ws = vw.wheels.Where(w => Mathf.Abs(w.travelled) > 1f).ToList(); return ws.Count == 0 ? 0 : ws.Average(w => w.rolled / w.travelled);
    }

    // the one just sent: the car bomb that was not there before (EnemyThreats keeps its own as private)
    readonly HashSet<CarBomb> seen = new();
    CarBomb Newest() { var n = FindObjectsByType<CarBomb>(FindObjectsSortMode.None).FirstOrDefault(c => !seen.Contains(c)); if (n) seen.Add(n); return n; }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "carbomb_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "carbombprobe.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "carbombprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        // the enemies held off - all but the spawner's own man (a template in the scene, not an asset: put out, every
        // man SeatedCrew copies from it came out put out too - an unseen driver, and console errors)
        var templates = new HashSet<GameObject>();
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) { sp.enabled = false; if (sp.enemyPrefab) templates.Add(sp.enemyPrefab); }
        // (taken out, not put out: a man put out is still on EnemyAI's list, and a car bomb's blast or a crash that reaches
        // him starts his flinch on an inactive object - console errors that were the probe's, not the game's)
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) if (!templates.Contains(e.gameObject)) Destroy(e.gameObject);
        var threats = EnemyThreats.Instance; if (threats) threats.enabled = false;            // nothing sent on its own clock
        VehicleWheels.AlwaysNear = true;
        errors = warnings = 0; lock (msgs) msgs.Clear();
        var player = pc.transform;
        L($"player at {player.position}, sport prefab {(EnemyThreats.SportPrefab ? "loaded" : "MISSING")}, saloon ready {GunFactory.SaloonReady}");

        // ---------------------------------------------------------------- side by side
        var fwd = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, fwd);
        var rot = Quaternion.LookRotation(-right);                                                 // both broadside to the player, nose to his left
        // a clear piece of road for the two of them (11 m by 3): no street prop, wall or rail under or in them
        Vector3 basePos = player.position + fwd * 14f; bool found = false;
        for (int ring = 0; ring < 8 && !found; ring++)
            for (int k = 0; k < 16 && !found; k++)
            {
                var c = player.position + Quaternion.Euler(0, k * 22.5f, 0) * fwd * (10f + ring * 4f);
                if (!NavMesh.SamplePosition(c, out var h, 2f, NavMesh.AllAreas)) continue;
                var mid0 = h.position - rot * Vector3.forward * 2.8f;
                if (Physics.CheckBox(mid0 + Vector3.up * 1.0f, new Vector3(2.4f, 0.85f, 6.6f), rot, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                basePos = h.position; found = true;
            }
        L($"the pair's place: {basePos} ({(found ? "clear" : "NOT clear - the first guess")})");
        var show = new GameObject("probe pair").transform;
        var sport = Instantiate(EnemyThreats.SportPrefab, show); sport.name = "sport car bomb";
        var sPos = basePos - right * 0.0f; sport.transform.SetPositionAndRotation(sPos, rot);
        var sal = GunFactory.Saloon(show, GunFactory.SaloonState.Clean, 5, 17);
        var aPos = basePos + fwd * 0f - rot * Vector3.forward * 5.6f; sal.transform.SetPositionAndRotation(aPos, rot);
        foreach (var g in new[] { sport, sal }) { var y = Ground(g.transform.position, g.transform); if (!float.IsNaN(y)) g.transform.position = new Vector3(g.transform.position.x, y, g.transform.position.z); }
        var seat = sport.transform.Find("driver seat"); Physics.SyncTransforms();
        var shown = SeatedCrew.Place("probe driver", seat, sport.transform.Find("driver hand L"), sport.transform.Find("driver hand R"), sport.transform.Find("driver foot L"), sport.transform.Find("driver foot R"), true, 60f);
        int tSport = Tris(sport), tSportNoCrew = tSport - Tris(shown.gameObject);
        L($"the man at the wheel: shown {shown.gameObject.activeInHierarchy}, renderers {shown.GetComponentsInChildren<Renderer>().Length}");
        L($"triangles: sport coupe {tSportNoCrew} (the man at the wheel not counted) {P(tSportNoCrew <= 25000)}; saloon {Tris(sal)}");
        var sb = sport.GetComponent<BoxCollider>(); var ab = sal.GetComponent<BoxCollider>();
        L($"boxes: sport {sb.size} at {sb.center}, saloon {ab.size} at {ab.center}");
        yield return new WaitForSecondsRealtime(0.6f);
        Vector3 mid = (sport.transform.position + sal.transform.position) / 2f + Vector3.up * 0.7f;
        var sideA = Vector3.ProjectOnPlane(rot * Vector3.right, Vector3.up).normalized;
        Vector3 CamAt(Vector3 dir, float up) { foreach (var dd in new[] { 11f, 8f, 6f }) { var c = mid + dir * dd + Vector3.up * up; if (!Physics.Linecast(mid, c, ~(1 << 2), QueryTriggerInteraction.Ignore)) return c; } return mid + dir * 5f + Vector3.up * up; }
        yield return Frame(CamAt((-sideA + rot * Vector3.forward * 0.25f).normalized, 1.5f), mid, "carbomb_1_side_by_side.png", 45f);
        yield return Frame(CamAt((sideA - rot * Vector3.forward * 0.3f).normalized, 2.0f), mid, "carbomb_1b_side_by_side_other.png", 45f);
        var st = sport.transform;
        yield return Frame(st.TransformPoint(new Vector3(-2.4f, 1.25f, 0.6f)), seat.position + Vector3.up * 0.55f, "carbomb_2_driver_through_side_glass.png", 45f);
        yield return Frame(st.TransformPoint(new Vector3(0.2f, 1.45f, 5.2f)), seat.position + Vector3.up * 0.5f, "carbomb_2b_driver_through_windscreen.png", 40f);
        { var pAnim = shown.GetComponentInChildren<Animator>(); string pSeat = SeatRig.Posture(pAnim, seat, out float pBack, out float pDrop, out float pKnee); var pHead = pAnim ? pAnim.GetBoneTransform(HumanBodyBones.Head) : null; float pTop = 9f; if (pHead) foreach (var pHit in Physics.RaycastAll(pHead.position + Vector3.up * 1.0f, Vector3.down, 1.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) if (!pHit.collider.transform.IsChildOf(shown.transform)) pTop = Mathf.Min(pTop, 1.0f - pHit.distance); L($"the man at the wheel of the coupe: {pSeat}; the roof {(pTop > 8f ? "not met" : (pTop * 100f).ToString("F0") + " cm")} above the joint of his head (his skull needs 19), let down into the seat {shown.Sink * 100f:F0} cm - {P(pTop > 8f || pTop >= 0.19f)}"); }
        yield return Frame(st.TransformPoint(new Vector3(-3.6f, 1.6f, 3.6f)), st.position + Vector3.up * 0.6f, "carbomb_2c_sport_three_quarter.png", 45f);
        Destroy(show.gameObject); yield return null;

        // ---------------------------------------------------------------- the coupe sent at the player
        EnemyThreats.CarBombsSent = 0; EnemyThreats.ForceKind = EnemyThreats.CarBombKind.Sport;
        bool ok = threats && threats.SendCarBomb(); var cb = ok ? Newest() : null;
        L($"sport car bomb sent: {ok} ({EnemyThreats.StartWhy}) body {(cb ? cb.Body.name : "-")}, {(cb ? Vector3.Distance(cb.transform.position, player.position) : 0):F0} m off");
        worstGap = -9; worstSink = 9; maxSteer = 0;
        float t0 = Time.time; int shot = 0; bool glassTested = false, killed = false; float ratioSport = 0;
        while (cb && Time.time - t0 < 25f)
        {
            float d = Vector3.Distance(cb.transform.position, player.position);
            if (Time.time - t0 > 1.0f && shot < 3 && (Time.time - t0) > 1.0f + shot * 1.3f)
            {
                var offs = new[] { new Vector3(-5.5f, 1.1f, 2.5f), new Vector3(4.5f, 1.4f, 6.5f), new Vector3(-4.0f, 0.7f, -1.5f) };
                yield return Follow(cb.transform, offs[shot], new Vector3(0, 0.6f, 0), $"carbomb_3_{shot}_sport_charging.png", 45f); shot++;
                Wheels(cb, $"t {Time.time - t0:F1} s, {d:F0} m"); continue;
            }
            if (!glassTested && Time.time - t0 > 4.5f && cb.Driver)
            {
                glassTested = true; Physics.SyncTransforms();     // the hit boxes where the moving car is this frame
                var ds = cb.transform.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == "driver seat");
                var chest = ds.position + Vector3.up * 0.45f; var from = chest + cb.transform.forward * 4.5f + Vector3.up * 0.55f;
                bool hit = Physics.Raycast(from, (chest - from).normalized, out var rh, 8f);
                bool him = hit && rh.transform.IsChildOf(cb.Driver.transform);
                L($"a round through the windscreen at the driver's chest: met {(hit ? rh.collider.name + " (" + rh.transform.root.name + ")" : "nothing")} - {P(him)}");
                // from the side: his chest is under the low coupe's beltline (the door takes it); his head is in the window
                var hd = cb.Driver.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == "hit head");
                var head = hd ? hd.position : chest + Vector3.up * 0.4f;
                var fromSide = head - cb.transform.right * 3.5f + Vector3.up * 0.1f;
                bool hit2 = Physics.Raycast(fromSide, (head - fromSide).normalized, out var rh2, 8f);
                L($"a round through the driver's side window at his head ({head.y - cb.transform.position.y:F2} m up, beltline 0.90): met {(hit2 ? rh2.collider.name : "nothing")} - {P(hit2 && rh2.transform.IsChildOf(cb.Driver.transform))}");
                ratioSport = Ratio(cb);
                // the driver shot: the car must stop and go off where it stands
                var dv = cb.Driver; var killedAt = cb.transform.position; dv.Hit(500f, chest, -cb.transform.forward); killed = true;
                L($"driver shot dead at {d:F0} m from the player: drivers killed {CarBomb.DriversKilled}");
                yield return Follow(cb.transform, new Vector3(-3.2f, 1.5f, 3.2f), new Vector3(0, 0.6f, 0), "carbomb_4_driver_dead_coasting.png", 45f);
                continue;
            }
            Wheels(cb, $"t {Time.time - t0:F1} s, {d:F0} m");
            yield return new WaitForSeconds(0.5f);
        }
        var gs = gaps.OrderBy(x => x).ToList(); float q(float f) => gs.Count == 0 ? 0 : gs[Mathf.Clamp((int)(f * (gs.Count - 1)), 0, gs.Count - 1)];
        L($"sport: wheels turned/went mean {ratioSport:F3} {P(Mathf.Abs(ratioSport - 1f) < 0.06f)}; tyre bottoms over the road (rolling): median {q(0.5f) * 100:F1} cm, 10-90% {q(0.1f) * 100:F1}..{q(0.9f) * 100:F1}, 5-95% {q(0.05f) * 100:F1}..{q(0.95f) * 100:F1}, all {worstSink * 100:F1}..{worstGap * 100:F1} cm ({gs.Count} readings) {P(Mathf.Abs(q(0.5f)) < 0.02f && q(0.9f) < 0.04f && q(0.1f) > -0.04f)}; most steer {maxSteer:F1} deg {P(maxSteer > 2f)}");
        gaps.Clear();
        var wreck = FindObjectsByType<CarFire>(FindObjectsSortMode.None).Select(f => f.transform).FirstOrDefault(t => t.name.StartsWith("sport"));
        L($"blown: {EnemyThreats.CarBombsBlown} blown, {EnemyThreats.CarBombsStopped} stopped (driver killed {killed}); the coupe's wreck {(wreck ? "burning" : "MISSING")} {P(wreck && EnemyThreats.CarBombsStopped == 1)}");
        if (wreck)
        {
            var panes = wreck.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Pane ")).ToList();
            var sootOk = wreck.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "LOD0").All(r => r.sharedMaterial && r.sharedMaterial.name.StartsWith("Technical burnt"));
            L($"   panes {panes.Count}, shown {panes.Count(p => p.gameObject.activeInHierarchy)} {P(panes.Count == 4 && panes.All(p => !p.gameObject.activeInHierarchy))}; shell charred {P(sootOk)}; driver left {(wreck.GetComponentInChildren<SeatedCrew>() ? "YES" : "no")}");
            yield return new WaitForSeconds(1.2f);
            yield return Frame(wreck.TransformPoint(new Vector3(-3.4f, 1.7f, 3.0f)), wreck.position + Vector3.up * 0.6f, "carbomb_5_after_blow_close.png", 45f);
            yield return new WaitForSeconds(2.5f);
            yield return Frame(wreck.TransformPoint(new Vector3(3.0f, 2.2f, -4.0f)), wreck.position + Vector3.up * 0.6f, "carbomb_5b_after_blow_rear.png", 45f);
        }

        // ---------------------------------------------------------------- the saloon, as it was
        EnemyThreats.ForceKind = EnemyThreats.CarBombKind.Saloon;
        ok = threats.SendCarBomb(); cb = ok ? Newest() : null; worstGap = -9; worstSink = 9; maxSteer = 0;
        L($"saloon car bomb sent: {ok} body {(cb ? cb.Body.name : "-")}");
        t0 = Time.time;
        while (cb && Time.time - t0 < 5f) { Wheels(cb, $"saloon t {Time.time - t0:F1} s"); yield return new WaitForSeconds(0.5f); }
        if (cb) { yield return Follow(cb.transform, new Vector3(-5.5f, 1.1f, 2.5f), new Vector3(0, 0.6f, 0), "carbomb_6_saloon_charging.png", 45f); L($"saloon: wheels turned/went mean {Ratio(cb):F3} {P(Mathf.Abs(Ratio(cb) - 1f) < 0.06f)}"); Destroy(cb.gameObject); }
        yield return null;

        // ---------------------------------------------------------------- by turns, nothing forced
        EnemyThreats.ForceKind = null; EnemyThreats.CarBombsSent = 0; var kinds = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            ok = threats.SendCarBomb(); cb = ok ? Newest() : null;
            var name = cb ? cb.Body.name : "-"; kinds.Add(name.StartsWith("sport") ? "sport" : name.StartsWith("saloon") ? "saloon" : name);
            yield return new WaitForSeconds(0.8f);
            if (cb && i < 2) yield return Follow(cb.transform, new Vector3(-4.5f, 1.4f, 4.5f), new Vector3(0, 0.6f, 0), $"carbomb_7_{i}_in_turn_{kinds[i]}.png", 45f);
            if (cb) Destroy(cb.gameObject); yield return null;
        }
        bool turns = kinds.Distinct().Count() == 2 && Enumerable.Range(1, kinds.Count - 1).All(i => kinds[i] != kinds[i - 1]);
        L($"four sent in turn: {string.Join(", ", kinds)} {P(turns)}");

        L($"console: {errors} errors, {warnings} warnings {P(errors == 0 && warnings == 0)}");
        lock (msgs) foreach (var m in msgs.Distinct().Take(30)) L("   " + m.Split('\n')[0]);
        L("done"); log.Close();
        Application.Quit();
    }
}
