using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Benghazi.exe -wallprobe: the low wall round the lighthouse field (LowWall) under an armoured vehicle. Writes
// ../unity_shots_urp/wallprobe.log and wall_*.png. At the lighthouse (stage 6), a BTR-90 hull on its wheels:
//   at speed   set 18 m back from a stretch of the wall, square to it, and sent straight through (VehicleDrive.Ram,
//              as the BTR does when a change of position takes it across the wall): the pieces it broke, whether it
//              came out on the far side, how far its hull left the ground, its top speed, the frame time
//   at a walk  sent into another stretch at 1.5 m/s: the wall must hold (under the speed for armour) and stop it
public class WallProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-wallprobe")) return;
        on = true; var go = new GameObject("WallProbe"); DontDestroyOnLoad(go); go.AddComponent<WallProbe>();
    }

    StreamWriter log; string dir; int exceptions;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); } }

    IEnumerator Render(string file, Vector3 from, Vector3 at, float fov = 50f)
    {
        yield return new WaitForEndOfFrame();
        var main = Camera.main; GameObject go = null; RenderTexture rt = null; Texture2D tex = null;
        try
        {
            go = new GameObject("probe camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.fieldOfView = fov; c.enabled = false; c.nearClipPlane = 0.1f; c.farClipPlane = 3000f;
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null;
        }
        catch (System.Exception e) { L($"render {file}: failed ({e.Message})"); }
        if (rt) Destroy(rt); if (tex) Destroy(tex); if (go) Destroy(go);
    }

    // a BTR hull as the support's own: its model, its body box, its wheels, the crush sweep (NoClip adds it), an agent
    static GameObject Btr(Vector3 at, Quaternion rot)
    {
        var go = new GameObject("BTR-90 (wall probe)"); go.transform.SetPositionAndRotation(at, rot);
        var b = GunFactory.Btr(go.transform);
        var col = new GameObject("Body collider"); col.transform.SetParent(go.transform, false);
        var bc = col.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.30f, 0.05f); bc.size = new Vector3(3.0f, 1.5f, 7.6f);
        var ag = go.AddComponent<NavMeshAgent>(); ag.radius = 1.6f; ag.height = 2.6f; ag.Warp(at);
        go.transform.rotation = rot;
        NoClip.ForVehicle(go, b.turret); go.GetComponent<VehicleCrush>().Armour = true;
        VehicleWheels.Attach(go, b.root, b.wheels, 0.18f, 26f);
        return go;
    }

    // a stretch of the wall with level ground and the walk map 'back' m on one side and 'beyond' m on the other
    bool Approach(LowWallPiece p, float back, float beyond, out Vector3 from, out Vector3 to, out Quaternion rot)
    {
        from = to = Vector3.zero; rot = Quaternion.identity;
        foreach (var s in new[] { 1f, -1f })
        {
            var n = p.transform.right * s; n.y = 0; n.Normalize();
            var a = p.transform.position - n * back; var b = p.transform.position + n * beyond;
            if (!NavMesh.SamplePosition(a, out var ha, 1.5f, NavMesh.AllAreas) || !NavMesh.SamplePosition(b, out var hb, 2.5f, NavMesh.AllAreas)) continue;
            var r = Quaternion.LookRotation(n);
            if (!Clearance.Fits(ha.position, r, BattleSupport.BtrHalf, BattleSupport.BtrCentre)) continue;
            if (LowWall.Crossing(ha.position, hb.position, BattleSupport.BtrHalf.x, null, out float first) == 0 || first < 6f) continue;
            from = ha.position; to = hb.position; rot = r; return true;
        }
        return false;
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "wall_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "wallprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc ? pc.GetComponent<PlayerHealth>() : null; if (ph) ph.invulnerable = true;
        L($"the low wall: {LowWall.Report}; pillars and panels each a collider of their own - {P(LowWall.Pieces > 20)}");
        // the enemy kept off the probe: it is the wall under test, not the fight
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);

        // ---- at speed ----
        var lh = MissionDirector.Active ? MissionDirector.Active.LighthouseAt : pc.transform.position;
        var panels = LowWall.All.Where(p => p && !p.Pillar && !p.Down).OrderBy(p => Vector3.Distance(p.transform.position, lh)).ToList();
        LowWallPiece fast = null; Vector3 from = default, to = default; Quaternion rot = default;
        foreach (var p in panels) if (Approach(p, 14f, 9f, out from, out to, out rot)) { fast = p; break; }
        if (!fast) { L("no stretch of the wall with level ground on both sides for the run - FAIL"); Finish(); yield break; }
        var go = Btr(from, rot); var agent = go.GetComponent<NavMeshAgent>();
        if (pc) { pc.GetComponent<CharacterController>().enabled = false; pc.transform.position = to + (to - from).normalized * 25f + Vector3.Cross(Vector3.up, (to - from).normalized) * 14f; pc.GetComponent<CharacterController>().enabled = true; }
        yield return new WaitForSeconds(1f);
        var side = Vector3.Cross(Vector3.up, (to - from).normalized);
        var camAt = fast.transform.position + side * 15f + Vector3.up * 3.2f - (to - from).normalized * 4f;
        yield return Render("wall_1_before.png", camAt, fast.transform.position + Vector3.up * 0.6f);
        int broken0 = LowWall.Broken; float worst = 0, sum = 0; int frames = 0; bool midShot = false;
        var run = StartCoroutine(VehicleDrive.Ram(go.transform, agent, to, 5.5f, BattleSupport.BtrHalf.z, BattleSupport.BtrHalf.x, null));
        float t0 = Time.time;
        while (Time.time - t0 < 14f)
        {
            float dt = Time.unscaledDeltaTime; worst = Mathf.Max(worst, dt); sum += dt; frames++;
            if (!midShot && LowWall.Broken > broken0) { midShot = true; yield return Render("wall_2_impact.png", camAt, fast.transform.position + Vector3.up * 0.6f); }
            if (Vector3.Distance(go.transform.position, to) < 1.2f && go.GetComponent<VehicleCrush>().RamSpeed < 0.05f) break;
            yield return null;
        }
        yield return new WaitForSeconds(1.2f);
        yield return Render("wall_3_after.png", camAt, fast.transform.position + Vector3.up * 0.6f);
        float through = Vector3.Distance(go.transform.position, to);
        L($"at speed: broke {LowWall.Broken - broken0} pieces ({LowWall.Report}) - {P(LowWall.Broken - broken0 >= 1)}; came out on the far side {through:F1} m from its mark - {P(through < 2.5f)}");
        L($"   top speed {VehicleDrive.RamTop:F1} m/s (armour breaks it from {LowWall.BreakSpeed(true, false):F1}); the hull off the ground at most {VehicleDrive.RamMaxLift:F2} m - {P(VehicleDrive.RamMaxLift < 0.25f)}; back on the walk map {(agent && agent.isOnNavMesh)} - {P(agent && agent.isOnNavMesh)}");
        L($"   lumps in the air at most now {LowWall.Debris}; frame time over the run: mean {sum / Mathf.Max(1, frames) * 1000f:F1} ms, worst {worst * 1000f:F0} ms (pictures included)");
        Destroy(go);
        yield return new WaitForSeconds(13f);
        L($"   the lumps cleared after 13 s: {LowWall.Debris} left - {P(LowWall.Debris == 0)}");

        // ---- at a walk ----
        LowWallPiece slow = null;
        foreach (var p in panels.Where(p => !p.Down && Vector3.Distance(p.transform.position, fast.transform.position) > 25f)) if (Approach(p, 10f, 6f, out from, out to, out rot)) { slow = p; break; }
        if (!slow) L("at a walk: no second stretch found - skipped");
        else
        {
            go = Btr(from, rot); agent = go.GetComponent<NavMeshAgent>();
            var near = LowWall.All.Where(p => p && !p.Down && Vector3.Distance(p.transform.position, slow.transform.position) < 4f).ToList(); var start = go.transform.position;
            yield return VehicleDrive.Ram(go.transform, agent, to, 1.5f, BattleSupport.BtrHalf.z, BattleSupport.BtrHalf.x, null);
            float wallD = Vector3.Distance(new Vector3(go.transform.position.x, 0, go.transform.position.z), new Vector3(slow.transform.position.x, 0, slow.transform.position.z));
            int broke = near.Count(p => p.Down);
            L($"at a walk (1.5 m/s): broke {broke} pieces of the stretch - {P(broke == 0)}; stopped {wallD:F1} m short of the wall's line after {Vector3.Distance(start, go.transform.position):F1} m - {P(wallD > BattleSupport.BtrHalf.z - 0.6f)}");
            Destroy(go);
        }
        Finish();
    }

    void Finish()
    {
        L($"exceptions {exceptions} - {P(exceptions == 0)}");
        L("done"); log.Close(); Application.Quit();
    }
}
