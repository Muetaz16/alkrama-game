using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -supportprobe: the owner's support of the commandos, played through quickly (BattleSupport.ProbeFast)
// from the start of the Al-Sabri streets. Writes ../unity_shots_urp/supportprobe.log and support_*.png:
//   the models   the BTR-90, the Mi-24 and the MiG-23 against the sky, side on and three-quarter
//   the BTR      called up, drives in and stops, eight men out, two files behind it, the advance, the 2A42 at the enemy and at the facades, the coax
//   lost         two rockets: wrecked and burning; most of its men fall, the rest fight on
//   the Mi-24    the shot of it coming in over the wreck, its two rockets, the nose gun
//   the MiG-23s  the pilots on the radio, the salute from the ground, the dive through the sound barrier, the bombs
//                on the rear, the ground shaking
//   the lull     the enemy's fire and the far-off battle dying down
public class SupportProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-supportprobe")) return;
        on = true; var go = new GameObject("SupportProbe"); DontDestroyOnLoad(go); go.AddComponent<SupportProbe>();
    }

    StreamWriter log; string dir; int exceptions;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";
    IEnumerator Shot(string f) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, f)); yield return null; }

    // a picture through a camera of its own (no HUD), copied from the main one
    IEnumerator Render(string file, Vector3 from, Vector3 at, float fov = 40f)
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

    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); } }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "support_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "supportprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 3);
        BattleSupport.ProbeFast = true; BattleSupport.ProbeManoeuvre = true;
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        BattleSupport.ShotTaken = n => StartCoroutine(Shot($"{n}.png"));
        float t0 = Time.time;
        while (SquadManager.Mates.Count == 0 && Time.time - t0 < 10f) yield return null;
        yield return new WaitForSeconds(2f);
        var md = MissionDirector.Active;
        L($"deployed at phase 3: stage {(md ? md.Current.ToString() : "none")}, squad {SquadManager.Mates.Count}, enemies {EnemyAI.All.Count(e => e && !e.IsDead)}, player at {pc.transform.position:F0} (progress {(md ? md.Progress(pc.transform.position) : 0):F2})");

        // ---- the models, high over the town against the sky ----
        var show = new GameObject("support showroom").transform; show.position = pc.transform.position + Vector3.up * 120f;
        var b = GunFactory.Btr(show); var h = GunFactory.Mi24(show); var j = GunFactory.MiG23(show);
        h.root.localPosition = new Vector3(30f, 0, 0); j.root.localPosition = new Vector3(70f, 0, 0);
        h.rotor.localRotation = Quaternion.Euler(0, 20f, 0);
        int tris(Transform t) => t.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh).Sum(m => m.sharedMesh.triangles.Length / 3);
        L($"models: BTR-90 {tris(b.root)} triangles, wheels {b.wheels.Length}; Mi-24 {tris(h.root)} triangles, pods {h.pods.Length}; MiG-23 {tris(j.root)} triangles, bombs {j.bombs.Length}; flags {show.GetComponentsInChildren<MeshRenderer>().Count(r => r.name.Contains("flag"))}");
        var S = show.position;
        yield return Render("support_model_btr_side.png", S + new Vector3(-14f, 2.0f, 0.3f), S + new Vector3(0, 1.4f, 0.3f), 36f);
        yield return Render("support_model_btr_front.png", S + new Vector3(-8.5f, 4.5f, 9.5f), S + new Vector3(0, 1.3f, 0), 38f);
        yield return Render("support_model_btr_rear.png", S + new Vector3(7.5f, 4.0f, -9.5f), S + new Vector3(0, 1.3f, 0), 38f);
        yield return Render("support_model_mi24_side.png", S + new Vector3(30f - 26f, 3.0f, 0f), S + new Vector3(30f, 2.0f, 0), 40f);
        yield return Render("support_model_mi24_front.png", S + new Vector3(30f - 13f, 5.0f, 17f), S + new Vector3(30f, 2.0f, 1f), 42f);
        yield return Render("support_model_mig23_side.png", S + new Vector3(70f - 22f, 1.0f, 0f), S + new Vector3(70f, 0.6f, 0), 42f);
        yield return Render("support_model_mig23_top.png", S + new Vector3(70f - 10f, 15f, 10f), S + new Vector3(70f, 0f, 0), 44f);
        Destroy(show.gameObject);

        // ---- the BTR ----
        var bs = BattleSupport.Instance; bool forced = false;
        t0 = Time.time;
        while (BattleSupport.Now == BattleSupport.Phase.Waiting && Time.time - t0 < 6f) yield return null;
        if (BattleSupport.Now == BattleSupport.Phase.Waiting) { forced = bs && bs.ForceBtr(); }
        L($"BTR: called {(BattleSupport.BtrAt > 0 ? "yes" : "NO")} ({(forced ? "forced by the probe: the squad's ground was not open enough for it on its own" : "by the fighting")}); {BattleSupport.Log.Trim().Split('\n').LastOrDefault()}");
        var u = bs ? bs.Btr : null;
        if (u) yield return Render("support_btr_coming.png", pc.transform.position + Vector3.up * 2.2f - pc.transform.forward * 3f, u.transform.position + Vector3.up * 1.5f, 50f);
        t0 = Time.time; while (u && !u.Stopped && Time.time - t0 < 40f) yield return null;
        L($"BTR stopped {(u && u.Stopped ? "yes" : "NO")} after {Time.time - t0:F1} s, {(u ? Vector3.Distance(u.transform.position, pc.transform.position) : -1):F0} m from the player - {P(u && u.Stopped)}");
        if (u)
        {
            // where it stood when it stopped, and what its hull was against (a stall on the way shows here)
            var touching = Physics.OverlapBox(u.transform.position + u.transform.rotation * new Vector3(0, 1.4f, 0), new Vector3(2.1f, 0.9f, 4.5f), u.transform.rotation, ~(1 << 2), QueryTriggerInteraction.Ignore)
                .Where(c => !c.transform.IsChildOf(u.transform) && !NoClip.IsMan(c)).Select(c => c.transform.parent ? c.transform.parent.name + "/" + c.name : c.name).Distinct().Take(6);
            L($"   it stopped at {u.transform.position:F0}; against it (hull + 0.5 m): {string.Join(", ", touching)}; {string.Join(" | ", BattleSupport.Log.Trim().Split('\n').Where(x => x.Contains("approach")).Take(1))}");
        }
        { float te = Time.time; while (!BattleSupport.BtrEntryShot && Time.time - te < 8f) yield return null; }
        L($"BTR entry: the 3-second shot {(BattleSupport.BtrEntryShot ? "played" : "NOT played")} - {P(BattleSupport.BtrEntryShot)}");
        t0 = Time.time; while (BattleSupport.TroopsOut < 8 && Time.time - t0 < 15f) yield return null;
        L($"gun before the doors: {BattleSupport.BtrFiredBeforeOut:F0} rounds - {P(BattleSupport.BtrFiredBeforeOut > 0)}; troops out {BattleSupport.TroopsOut} (of 8) - {P(BattleSupport.TroopsOut == 8)}");
        {
            // our uniform, not the enemy's: no robe or head cloth left on any of the BTR's men, the desert camouflage on, the friendly band on
            var men = SquadManager.Troopers.Where(x => x).ToList();
            int robed = men.Count(x => x.GetComponent<EnemyRobe>() || x.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.name.ToLower().Contains("robe") || r.name.ToLower().Contains("wrap")));
            int camo = men.Count(x => x.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.sharedMaterials.Any(m => m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") && m.GetTexture("_BaseMap").name.StartsWith("desert_"))));
            int band = men.Count(x => x.GetComponentsInChildren<Transform>(true).Any(t => t.name == "SwatBand"));
            int foesRobed = EnemyAI.All.Count(e => e && e.GetComponent<EnemyRobe>());
            L($"the BTR's men dressed as ours: in the enemy's robe {robed} of {men.Count} - {P(men.Count > 0 && robed == 0)}; our camouflage {camo} - {P(SoldierUniform.Desert ? camo == men.Count : true)}; friendly band {band} - {P(band == men.Count)}; the enemy still in robes {foesRobed} of {EnemyAI.All.Count(e => e)}");
        }
        yield return new WaitForSeconds(2.5f);
        if (u) yield return Render("support_btr_dismount.png", u.transform.position - u.transform.forward * 16f + u.transform.right * 7f + Vector3.up * 3.2f, u.transform.position - u.transform.forward * 4f + Vector3.up * 0.8f, 48f);
        t0 = Time.time; while (u && !u.Advancing && !u.Ready && Time.time - t0 < 10f) yield return null;
        L($"two files behind the hull: {BattleSupport.TroopsInFiles} men in place - {P(BattleSupport.TroopsInFiles >= 6)}");
        yield return new WaitForSeconds(3f);
        if (u && u.Advancing) yield return Render("support_btr_advance.png", u.transform.position - u.transform.forward * 18f - u.transform.right * 6f + Vector3.up * 2.6f, u.transform.position - u.transform.forward * 3f + Vector3.up * 1.0f, 50f);
        t0 = Time.time; while (u && !u.Ready && Time.time - t0 < 40f) yield return null;
        L($"advance: {BattleSupport.BtrAdvanceM:F0} m - {P(BattleSupport.BtrAdvanceM > 8f)}; men in its lee {BattleSupport.BtrLeeShare:P0} of the time - {P(BattleSupport.BtrLeeShare > 0.6f)}; in the fight now {SquadManager.Troopers.Count}");
        yield return new WaitForSeconds(3f);
        if (u) yield return Render("support_btr_firing.png", u.transform.position - u.transform.forward * 9f + u.transform.right * 4f + Vector3.up * 3.6f, u.Built.muzzle.position + u.Built.muzzle.forward * 12f, 50f);
        {
            // the fight: it changes position east, west and south inside its ground, the gun working; the frame time meanwhile
            float worst = 0, sum = 0; int frames = 0, shot = 0, legs0 = 0; float lift = 0; Vector3 last = u ? u.transform.position : Vector3.zero;
            while (BattleSupport.Now == BattleSupport.Phase.BtrFighting)
            {
                float dt = Time.unscaledDeltaTime; worst = Mathf.Max(worst, dt); sum += dt; frames++;
                if (u && !u.Wrecked)
                {
                    float g = LowWall.Ground(u.transform.position, u.transform);
                    if (!float.IsNaN(g)) lift = Mathf.Max(lift, Mathf.Abs(u.transform.position.y - g));
                    if (u.Advancing && BtrUnit.Legs >= legs0 && shot < 2 && Vector3.Distance(last, u.transform.position) > 4f)
                    { shot++; legs0 = BtrUnit.Legs + 1; last = u.transform.position; yield return Render($"support_btr_manoeuvre_{shot}.png", u.transform.position - u.transform.forward * 14f + u.transform.right * 9f + Vector3.up * 5f, u.transform.position + Vector3.up * 1.2f, 52f); }
                }
                yield return null;
            }
            int dirs = (BtrUnit.LegsEast > 0 ? 1 : 0) + (BtrUnit.LegsWest > 0 ? 1 : 0) + (BtrUnit.LegsSouth > 0 ? 1 : 0);
            L($"BTR under fire changed position {BtrUnit.Legs} times - east {BtrUnit.LegsEast}, west {BtrUnit.LegsWest}, south {BtrUnit.LegsSouth} (no room {BtrUnit.LegsSkipped}, through the low wall {BtrUnit.LegsRam}); {BtrUnit.LegLog}");
            L($"   its ground: at most {BtrUnit.Farthest:F0} m from where it settled (the edge {BtrUnit.AreaRadius:F0} m) - {P(BtrUnit.Farthest <= BtrUnit.AreaRadius + 3f)}; legs {P(BtrUnit.Legs >= 2 && dirs >= 2)}; braked for a man {BtrUnit.ManBrakes} frames; the hull off the ground at most {lift:F2} m - {P(lift < 0.9f)}");
            L($"   frame time while it fought and moved: mean {sum / Mathf.Max(1, frames) * 1000f:F1} ms, worst {worst * 1000f:F0} ms over {frames} frames (the probe's pictures included)");
        }
        L($"BTR fought: 30 mm rounds {BattleSupport.BtrRounds} (at facades {BattleSupport.BtrFacadeRounds}), coax {BattleSupport.CoaxRounds}, killed {BattleSupport.BtrKills} - {P(BattleSupport.BtrRounds > 0)}");
        t0 = Time.time; while (BattleSupport.BtrLostAt < 0 && Time.time - t0 < 20f) yield return null;
        if (u) yield return Render("support_btr_destroyed.png", u.transform.position + u.transform.right * 12f + Vector3.up * 3f, u.transform.position + Vector3.up * 1.4f, 46f);
        L($"BTR lost: wrecked {(u && u.Wrecked)} - {P(u && u.Wrecked)}");

        // ---- the Mi-24 ----
        t0 = Time.time; while (BattleSupport.Now != BattleSupport.Phase.Heli && Time.time - t0 < 30f) yield return null;
        t0 = Time.time; while (BattleSupport.HeliRockets == 0 && Time.time - t0 < 40f) yield return null;
        var hu = FindFirstObjectByType<HeliUnit>();
        if (hu) yield return Render("support_heli_dive.png", hu.transform.position - hu.transform.forward * 22f + hu.transform.right * 14f + Vector3.up * 4f, hu.transform.position, 45f);
        t0 = Time.time; while (BattleSupport.HeliFlares == 0 && Time.time - t0 < 20f) yield return null;
        yield return new WaitForSeconds(0.6f);
        hu = FindFirstObjectByType<HeliUnit>();
        if (hu) yield return Render("support_heli_break.png", hu.transform.position - hu.transform.forward * 40f + hu.transform.right * 25f + Vector3.up * 6f, hu.transform.position - hu.transform.forward * 6f, 50f);
        t0 = Time.time; while (BattleSupport.Now != BattleSupport.Phase.Between && Time.time - t0 < 90f) yield return null;
        L($"Mi-24 flying: runs {BattleSupport.HeliPasses} - {P(BattleSupport.HeliPasses == 2)}; rockets from {BattleSupport.HeliRocketRange:F0} m - {P(BattleSupport.HeliRocketRange > 120f && BattleSupport.HeliRocketRange < 260f)}; flares {BattleSupport.HeliFlares} - {P(BattleSupport.HeliFlares >= 8)}; lowest {BattleSupport.HeliMinAlt:F0} m - {P(BattleSupport.HeliMinAlt > 20f)}; hardest bank {BattleSupport.HeliMaxBank:F0} deg - {P(BattleSupport.HeliMaxBank > 20f && BattleSupport.HeliMaxBank < 60f)}");
        int alive = SquadManager.Troopers.Count(x => x && !x.IsDown);
        L($"Mi-24: rockets {BattleSupport.HeliRockets} - {P(BattleSupport.HeliRockets == 2)}; nose-gun rounds {BattleSupport.HeliRounds} - {P(BattleSupport.HeliRounds > 0)}; killed {BattleSupport.HeliKills}");
        L($"the BTR's men: out {BattleSupport.TroopsOut}, fallen {BattleSupport.TroopsLost}, still fighting {alive} - most fell {P(BattleSupport.TroopsLost >= 5 && alive >= 1)}");

        // ---- the MiG-23s ----
        t0 = Time.time; while (BattleSupport.Now != BattleSupport.Phase.Lull && Time.time - t0 < 90f) yield return null;
        L($"jets: pilots {BattleSupport.Pilots}; salutes {BattleSupport.Salutes} - {P(BattleSupport.Salutes > 0)}; sonic booms {BattleSupport.Booms}; bombs {BattleSupport.BombsDropped} - {P(BattleSupport.BombsDropped >= 4)}; targets hit {BattleSupport.TargetsHit}, killed {BattleSupport.StrikeKills}");
        if (BattleSupport.StrikePoints.Count > 0)
        {
            var sp = BattleSupport.StrikePoints[0];
            L($"strikes: {BattleSupport.StrikePoints.Count}, nearest to the player {BattleSupport.StrikePoints.Min(p => Vector3.Distance(p, pc.transform.position)):F0} m (must be 60+) - {P(BattleSupport.StrikePoints.Min(p => Vector3.Distance(p, pc.transform.position)) > 55f)}");
            yield return Render("support_after_strike.png", pc.transform.position + Vector3.up * 6f, sp + Vector3.up * 10f, 45f);
        }
        // ---- the lull ----
        float lt = Time.time; while (BattleSupport.Lull < 0.9f && Time.time - lt < 12f) yield return null;
        L($"lull: {BattleSupport.Lull:F2} after {Time.time - lt:F1} s - {P(BattleSupport.Lull > 0.5f)}");
        L($"sounds generated: {SupportAudio.Generated} of 8 - {P(SupportAudio.Generated == 8)}");
        L($"air shots: {AirCine.Frames} frames, {(AirCine.Frames > 0 ? AirCine.FrameMs / AirCine.Frames : 0):F2} ms a frame, worst {AirCine.WorstMs:F1} ms ({AirCine.WorstAt}); most haze over a subject {AirCine.MaxSubjectFog:P0} (must be under 35 %) - {P(AirCine.MaxSubjectFog < 0.35f)}; fog put back {RenderSettings.fogDensity:F4}, operator gone {P(!AirCine.Running)}");
        L($"support log:\n{BattleSupport.Log}");
        L($"exceptions: {exceptions}");
        L("done");
        log.Close();
        Application.Quit();
    }
}
