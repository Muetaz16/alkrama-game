using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// -tacticsprobe: the tactics of the heavy gun and of the men with the special weapons, each put in the one situation
// that calls for it and counted: the machine gunner on the place you went behind, the marksman moving after two
// rounds, the lean out of tall cover; the technical's bursts, its one burst into your cover, the men who came with
// you, and the driver pulling the truck away when you are under the barrels.
// -tacticsprobe -hitrate: instead of those, how well the gunner of the twin 23 shoots at each of the four levels -
// at a man stood in the open, at one down on a knee, at one sprinting across his front (and how far behind the
// runner his misses fall). The man who does not move is shot at with the clock four times as fast, to have rounds
// enough to tell the levels apart; the runner at the clock's own pace (faster, his body in the physics falls behind
// his place between two steps of it, and four in ten of the rounds that were on him went by: measured).
// With "-hitmodes 34": the same gun 60 and 120 m off (3), and the 14.5 near, at 60 and at 120 m (4) - a man stood
// in the open, the four levels, against what the level writes for that distance.
[DefaultExecutionOrder(32000)]
public class TacticsProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-tacticsprobe")) return;
        on = true; var go = new GameObject("TacticsProbe"); DontDestroyOnLoad(go); go.AddComponent<TacticsProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; GameObject prefab; CharacterController pcc; WeaponController wcon;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";

    // the camera held where the shot wants it (as EnemyProbe holds it)
    bool holding; Vector3 hFrom, hAt; float hFov;
    void Hold(Vector3 from, Vector3 at, float fov) { ThirdPersonCamera.Hold = true; holding = true; hFrom = from; hAt = at; hFov = fov; Apply(); }
    void Release() { holding = false; ThirdPersonCamera.Hold = false; }
    void Apply() { if (!holding || !cam) return; cam.transform.position = hFrom; cam.transform.LookAt(hAt); cam.fieldOfView = hFov; if (wcon && wcon.View) wcon.View.visible = false; }
    void LateUpdate() => Apply();
    // the scene's own man alone: the stage keeps sending men (riders, garrisons), and their rounds would be counted as his
    bool alone; int putAway;
    void Update()
    {
        if (!alone) return;
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--) { var x = EnemyAI.All[i]; if (x && x != last && x.gameObject.activeSelf) { x.gameObject.SetActive(false); putAway++; } }
    }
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
    static Material blockMat;
    static GameObject Block(string name, Vector3 centre, Vector3 size, Vector3 facing)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; if (blockMat) g.GetComponent<MeshRenderer>().sharedMaterial = blockMat;
        g.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(Flat(facing).normalized)); g.transform.localScale = size; Physics.SyncTransforms();
        return g;
    }
    EnemyAI last;
    IEnumerator Man(Vector3 at, Vector3 facing, EnemyThreats.Role role)
    {
        last = Instantiate(prefab, Ground(at), Quaternion.LookRotation(Flat(facing).normalized)).GetComponent<EnemyAI>();
        last.NoFlank();                                          // (two in five go wide round his side instead: not what is measured here)
        EnemyThreats.ProbeRole(last, role);                      // at once: the armoury of his block gives him a weapon on the next frame
        yield return null; yield return null;
        L($"   a man with the {EnemyThreats.Instance.RoleOf(last)} ({role} asked) at {last.transform.position:F1}, {Flat(last.transform.position - pc.transform.position).magnitude:F0} m from the player at {pc.transform.position:F1}; the camera {Vector3.Distance(cam.transform.position, pc.transform.position + Vector3.up * 1.6f):F2} m from his eyes");
    }
    static float HeadUp(EnemyAI e) { var a = e.GetComponentInChildren<Animator>(); var h = a ? a.GetBoneTransform(HumanBodyBones.Head) : null; return h ? h.position.y - e.transform.position.y : 0f; }
    // his trunk off the upright, to his own right (+) or left (-): the line from his hips to his neck
    static float Roll(EnemyAI e)
    {
        var a = e.GetComponentInChildren<Animator>(); if (!a) return 0f;
        var hips = a.GetBoneTransform(HumanBodyBones.Hips); var neck = a.GetBoneTransform(HumanBodyBones.Neck); if (!hips || !neck) return 0f;
        var v = neck.position - hips.position; return Mathf.Atan2(Vector3.Dot(v, e.transform.right), Mathf.Max(0.01f, v.y)) * Mathf.Rad2Deg;
    }
    readonly Dictionary<string, float> tally = new();
    void Tally(EnemyAI e) { var k = e ? e.ProbeState : "gone"; tally.TryGetValue(k, out var v); tally[k] = v + Time.deltaTime; }
    string Told() { var r = string.Join(", ", tally.OrderByDescending(x => x.Value).Take(5).Select(x => $"{x.Key} {x.Value:F1} s")); tally.Clear(); return r; }
    Vector3 OnMesh(Vector3 p) => NavMesh.SamplePosition(p, out var h, 6f, NavMesh.AllAreas) ? h.position : Ground(p);
    void Quiet() { MissionDirector.Infiltrating = false; EnemyAI.Stealth = false; }

    // ---------------------------------------------------------------------------------------------------------
    // -hitrate: the gunner's shooting, level by level
    // ---------------------------------------------------------------------------------------------------------
    bool hitOnly; int hrMode, hrN, hrStruck, hrMeant, hrLuck, hrStopped, hrSlow, hrLagN; float hrLag, hrSpeed, hrDist;
    Transform hrGun, hrA, hrB; string hrWhy = ""; float hrScale = 4f, hrDur = 90f, hrRunDur = 70f; string hrModes = "012";
    static string Arg(string name, string or) { var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1]; return or; }
    void OnRound(Vector3 end, bool meant, bool struck)
    {
        float sp = pc.Speed;
        if (hrMode == 2 && sp <= 3f) { hrSlow++; return; }      // the sprint: only the rounds fired while he is at a run (not as he turns at the ends)
        hrN++; if (struck) hrStruck++; if (meant) hrMeant++; if (struck && !meant) hrLuck++; if (meant && !struck) hrStopped++;
        if (meant && !struck && hrWhy.Length < 1100)
        {
            // a round rolled a hit that did not meet him: what did it meet, and was his body where he is?
            var tg = pc.transform.position + Vector3.up * 1.0f; string w = "";
            foreach (var mz in new[] { hrA, hrB }) { var dv = tg - mz.position; w += (Physics.Raycast(mz.position, dv.normalized, out var rh, 260f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? $"{rh.collider.name} at {rh.distance:F1} of {dv.magnitude:F1} m" : "nothing") + " | "; }
            hrWhy += $"[{w}his body {Flat(pcc.bounds.center - pc.transform.TransformPoint(pcc.center)).magnitude:F2} m from his place, frame {Time.deltaTime * 1000f:F0} ms] ";
        }
        hrSpeed += sp; if (hrGun) hrDist += Flat(pc.transform.position - hrGun.position).magnitude;
        // a miss on a running man: how far behind him it was sent, in seconds of his run (the scatter round it averages out)
        if (hrMode == 2 && !meant) { var v = Flat(pcc.velocity); if (v.magnitude > 3f) { hrLag += Vector3.Dot(pc.transform.position + Vector3.up * 1.0f - end, v.normalized) / v.magnitude; hrLagN++; } }
    }
    static readonly System.Reflection.PropertyInfo stamP = typeof(PlayerController).GetProperty("Stamina"), exhP = typeof(PlayerController).GetProperty("Exhausted");
    IEnumerator HitRates(Technical zu, Vector3 home, ThirdPersonCamera rig)
    {
        var T = zu.transform; var M = zu.Model; hrGun = M.yaw; hrA = M.muzzleA; hrB = M.muzzleB;
        float.TryParse(Arg("-hitscale", "4"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hrScale); float.TryParse(Arg("-hitdur", "90"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hrDur); float.TryParse(Arg("-hitrundur", "70"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hrRunDur); hrModes = Arg("-hitmodes", "012");
        var eye0 = M.yaw.position + Vector3.up * 0.25f;
        // where he runs: the longest straight line through the place he stands that the gun sees from end to end and
        // that comes no nearer to it than 10 m
        Vector3 runA = home, runB = home; float best = 0; string lines = "";
        for (int i = 0; i < 8; i++)
        {
            var d = Quaternion.Euler(0, i * 22.5f, 0) * Flat(home - M.yaw.position).normalized; var ends = new Vector3[2];
            for (int k = 0; k < 2; k++)
            {
                var dd = k == 0 ? d : -d; float len = 18f;
                if (NavMesh.Raycast(home, home + dd * 18f, out var nr, NavMesh.AllAreas)) len = nr.distance;
                if (Physics.Raycast(home + Vector3.up * 0.7f, dd, out var pr, 18f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) len = Mathf.Min(len, pr.distance);
                len = Mathf.Max(0, len - 1.5f);
                for (; len > 0; len -= 1f)
                {
                    var p = home + dd * len;
                    bool seen = !Physics.Linecast(eye0, Ground(p) + Vector3.up * 1.0f, out var bh, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || bh.collider.transform.IsChildOf(T) || bh.collider.transform.IsChildOf(pc.transform);
                    if (seen && Flat(p - M.yaw.position).magnitude >= 10f) break;
                }
                ends[k] = home + dd * Mathf.Max(0, len);
            }
            float total = Vector3.Distance(ends[0], ends[1]); lines += $"{i * 22.5f:F0}:{total:F0} ";
            if (total > best + 0.5f) { best = total; runA = ends[0]; runB = ends[1]; }
        }
        L($"the line he sprints: {best:F1} m ({lines}m by direction, from the line to the gun round), its ends {Flat(runA - M.yaw.position).magnitude:F0} and {Flat(runB - M.yaw.position).magnitude:F0} m from the gun; he stands {Flat(home - M.yaw.position).magnitude:F1} m from it");
        Technical.ProbeRound += OnRound; L($"the clock x{hrScale:F0} and {hrDur:F0} s a scene for the man who does not move, x1 and {hrRunDur:F0} s for the runner, scenes {hrModes}; physics kept with the transforms each frame: {Physics.autoSyncTransforms}; his body a capsule {pcc.radius:F2} m round, {pcc.height:F2} m high");
        var levels = new[] { Difficulty.Level.Beginner, Difficulty.Level.Advanced, Difficulty.Level.Expert, Difficulty.Level.NoSurvive };
        string[] what = { "stood in the open", "down on a knee", "sprinting across" };
        var rate = new float[3, 4]; var cnt = new int[3, 4]; var hits = new int[3, 4]; var firstAt = new float[4]; var lag = new float[4]; var perSec = new float[3, 4]; var luck = new int[3, 4]; var rolled = new int[3, 4];
        float dur = hrDur, fought = 0; float real0 = Time.realtimeSinceStartup; bool stamOk = true;
        for (int li = 0; li < 4; li++)
        {
            Difficulty.Set(levels[li], "tacticsprobe hit rate"); var dp = Difficulty.P;
            for (int mode = 0; mode < 3; mode++)
            {
                if ((mode == 2 && best < 14f) || !hrModes.Contains((char)('0' + mode))) { cnt[mode, li] = 0; continue; }
                dur = mode == 2 ? hrRunDur : hrDur; Time.timeScale = mode == 2 ? 1f : hrScale; fought += dur;
                zu.ProbeHold(true); zu.ProbeForget(); pc.moveInput = Vector2.zero; pc.sprint = false; pc.crouch = mode == 1; pc.prone = false;
                PutAt(mode == 2 ? runA : home); yield return new WaitForSeconds(0.6f);
                hrMode = mode; hrN = hrStruck = hrMeant = hrLuck = hrStopped = hrSlow = hrLagN = 0; hrLag = hrSpeed = hrDist = 0; hrWhy = "";
                int r0 = EnemyThreats.TechnicalRounds; float t0 = Time.time, first = -1; bool toB = true, snap = false; float offGun = Vector3.Angle(Flat((M.muzzleA.position + M.muzzleB.position) * 0.5f - M.yaw.position), Flat(pc.transform.position - M.yaw.position));
                zu.ProbeHold(false);
                while (Time.time - t0 < dur)
                {
                    if (mode == 2)
                    {
                        var to = Flat((toB ? runB : runA) - pc.transform.position);
                        if (to.magnitude < 1.5f) { toB = !toB; to = Flat((toB ? runB : runA) - pc.transform.position); }
                        float y = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; pc.yaw = y; if (rig) rig.yaw = y; pc.moveInput = new Vector2(0, 1); pc.sprint = true;
                        // (he would be blown after 11 s of it: the probe gives him his breath back, the gunner is what is measured)
                        try { stamP.SetValue(pc, 1f); exhP.SetValue(pc, false); } catch { stamOk = false; }
                    }
                    if (first < 0 && EnemyThreats.TechnicalRounds > r0) first = Time.time - t0;
                    if (!snap && mode == 2 && (li == 0 || li == 3) && hrN >= 24 && hrMeant < hrN && pc.Speed > 5f)
                    {
                        snap = true; var mid = (runA + runB) * 0.5f; var back = Flat(mid - M.yaw.position).normalized;
                        yield return Frame(mid + back * 9f + Vector3.up * 5.5f, Vector3.Lerp(mid, M.yaw.position, 0.35f) + Vector3.up * 1f, $"tactics_H_sprint_{dp.name.Split(' ')[0].ToLowerInvariant()}.png", 62f);
                    }
                    yield return null;
                }
                zu.ProbeHold(true); pc.moveInput = Vector2.zero; pc.sprint = false;
                int n = hrN; cnt[mode, li] = n; hits[mode, li] = hrStruck; luck[mode, li] = hrLuck; rolled[mode, li] = hrMeant; rate[mode, li] = n > 0 ? (float)hrStruck / n : 0; perSec[mode, li] = (EnemyThreats.TechnicalRounds - r0) / dur;
                if (mode == 0) firstAt[li] = first; if (mode == 2) lag[li] = hrLagN > 0 ? hrLag / hrLagN : 0;
                float toDie = hrStruck > 0 ? 100f / (hrStruck / dur * 20f) : -1;        // 16 to 24 a round of 23 mm, 100 of health, no cover and no rest
                L($"H {dp.name,-20} {what[mode],-17} {(n > 0 ? hrDist / n : 0):F0} m off: {EnemyThreats.TechnicalRounds - r0} rounds in {dur:F0} s ({perSec[mode, li]:F2} a second{(mode == 2 ? $", {hrSlow} of them as he turned, not counted; his speed {(n > 0 ? hrSpeed / n : 0):F1} m/s" : "")}), {n} counted: {hrStruck} met him = {rate[mode, li] * 100f:F1} % ({hrMeant} rolled a hit, {hrLuck} of the misses met him all the same, {hrStopped} of the hits were stopped short){(mode == 0 ? $"; the gun {offGun:F0} deg off him, its first round after {first:F2} s (his reaction {dp.heavyReactSec:F2} s, the gun round at {dp.turretYawSpeed:F0} deg/s)" : "")}{(mode == 2 ? $"; his misses sent {lag[li]:F2} s of the run behind him ({hrLagN} of them)" : "")}; with nothing done about it, on his feet to dead in {(toDie < 0 ? "never" : $"{toDie:F0} s")}");
                if (hrWhy != "") L($"     the hits stopped short: {hrWhy}");
            }
        }
        Technical.ProbeRound -= OnRound; Time.timeScale = 1f; pc.crouch = false; PutAt(home);
        L($"   ({fought:F0} s of fight in {Time.realtimeSinceStartup - real0:F0} s; his breath given back as he ran: {(stamOk ? "yes" : "NO - the reflection failed")})");
        string Row(int m) => string.Join(" / ", Enumerable.Range(0, 4).Select(i => $"{rate[m, i] * 100f:F1}"));
        int Sum(int[,] a, int m) => Enumerable.Range(0, 4).Sum(i => a[m, i]);
        bool Ran(int m) => hrModes.Contains((char)('0' + m)) && Sum(cnt, m) > 0;
        float st = (float)Sum(hits, 0) / Mathf.Max(1, Sum(cnt, 0)), kn = (float)Sum(hits, 1) / Mathf.Max(1, Sum(cnt, 1)), ru = (float)Sum(hits, 2) / Mathf.Max(1, Sum(cnt, 2));
        if (Ran(0))
        {
            // what the level writes: 20 rounds in 100 inside 25 m, x the share the strays used to add, x heavyAccScale; and three standard deviations of that many rounds either way
            bool near = true; string want = "";
            for (int i = 0; i < 4; i++) { float p = 0.2f * Technical.HitShare * Difficulty.Profiles[i].heavyAccScale, sd = Mathf.Sqrt(p * (1 - p) / Mathf.Max(1, cnt[0, i])); want += $"{p * 100f:F1}+-{sd * 300f:F0} "; if (Mathf.Abs(rate[0, i] - p) > 3f * sd) near = false; }
            L($"H1 stood in the open, the four levels: {Row(0)} % of his rounds met the man ({string.Join(" / ", Enumerable.Range(0, 4).Select(i => cnt[0, i]))} rounds); the levels write {want}% - each as its level writes, the expert above the beginner, the last above the advanced and twice the first or more - {P(near && rate[0, 0] < rate[0, 2] && rate[0, 1] < rate[0, 3] && rate[0, 3] >= rate[0, 0] * 2f && cnt[0, 0] >= 80)}");
            bool quicker = firstAt[0] > firstAt[1] && firstAt[1] > firstAt[2] && firstAt[2] > firstAt[3] && firstAt[3] > 0;
            L($"H2 the first round on a man who shows off the gun's line: {string.Join(" / ", firstAt.Select(f => f.ToString("F2")))} s - sooner at every level - {P(quicker)}");
        }
        if (Ran(0) && Ran(1)) L($"H3 down on a knee: {Row(1)} %; over the four levels {kn * 100f:F1} % against {st * 100f:F1} % on his feet (six tenths asked: {st * 60f:F1} %) - the knee is worth a third or more - {P(kn < st * 0.75f && Sum(cnt, 1) >= 300)}");
        if (hrModes.Contains('2') && best < 14f) L($"H4 no straight line of 14 m in the gun's sight to sprint along ({best:F1} m) - FAIL");
        else if (Ran(2))
        {
            bool behind = lag[0] > lag[1] && lag[1] > lag[2] && lag[2] > lag[3] && lag[0] >= 0.3f && Mathf.Abs(lag[3]) <= 0.07f;
            if (Ran(0)) L($"H4 sprinting across his front: {Row(2)} % ({string.Join(" / ", Enumerable.Range(0, 4).Select(i => cnt[2, i]))} rounds); over the four levels {ru * 100f:F1} % against {st * 100f:F1} % stood still - the run is worth something - {P(ru < st && Sum(cnt, 2) >= 300)}");
            else L($"H4 sprinting across his front: {Row(2)} % ({string.Join(" / ", Enumerable.Range(0, 4).Select(i => cnt[2, i]))} rounds) - the man stood still was not run: no verdict");
            L($"H5 where his misses go on the runner: {string.Join(" / ", lag.Select(f => f.ToString("F2")))} s of the run behind him - a beginner's fire falls behind (0.3 s or more), the best gunner's is on him (within 0.07 s), less at every level - {P(behind)}");
        }
        int strays = Sum(luck, 0) + Sum(luck, 1) + Sum(luck, 2), misses = Sum(cnt, 0) + Sum(cnt, 1) + Sum(cnt, 2) - (Sum(rolled, 0) + Sum(rolled, 1) + Sum(rolled, 2));
        if (misses > 0) L($"H6 a miss is a miss: of {misses} rounds that were not to hit him, {strays} met him all the same (one in nine did) - none - {P(strays == 0 && misses >= 300)}");
    }

    // ---- the gun far off, and the other gun
    // a place on the walkable map that far from where he stands (here, or further along the open way) from which the
    // gun sees him, with room for the truck: the one with the most ground round it
    bool FarPlace(Vector3 home, Vector3 ow, float D, out Vector3 stand, out Vector3 at)
    {
        stand = home; at = home; float bestEdge = -1; bool found = false;
        for (int sI = 0; sI <= 4 && !(found && bestEdge >= 3f); sI++)
        {
            var from = OnMesh(home + ow * (sI * 10f));
            for (int i = 0; i < 36; i++)
            {
                var d = Quaternion.Euler(0, i * 10f, 0) * ow;
                if (!NavMesh.SamplePosition(from + d * D, out var nh, 8f, NavMesh.AllAreas) || Mathf.Abs(Flat(nh.position - from).magnitude - D) > 6f) continue;
                bool clear = true;
                foreach (float up in new[] { 1.3f, 1.6f, 1.9f })
                    if (Physics.Linecast(nh.position + Vector3.up * up, Ground(from) + Vector3.up * 1.0f, out var bh, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !bh.collider.transform.IsChildOf(pc.transform)) { clear = false; break; }
                if (!clear || Physics.CheckBox(nh.position + Vector3.up * 1.7f, new Vector3(2.6f, 1.0f, 2.6f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                float edge = NavMesh.FindClosestEdge(nh.position, out var eh, NavMesh.AllAreas) ? eh.distance : 0;
                if (edge > bestEdge) { bestEdge = edge; stand = from; at = nh.position; found = true; }
            }
        }
        return found;
    }
    IEnumerator FarRates(Technical zu, Vector3 home, Vector3 ow)
    {
        var nearAt = zu.transform.position; var nearRot = zu.transform.rotation;
        Destroy(zu.gameObject); yield return null; yield return null;
        Technical.ProbeRound += OnRound;
        var levels = new[] { Difficulty.Level.Beginner, Difficulty.Level.Advanced, Difficulty.Level.Expert, Difficulty.Level.NoSurvive };
        var sets = new List<(string name, bool aa, float D, char mode)>();
        if (hrModes.Contains('3')) { sets.Add(("the twin 23", true, 60f, '3')); sets.Add(("the twin 23", true, 120f, '3')); }
        if (hrModes.Contains('4')) { sets.Add(("the 14.5", false, 0f, '4')); sets.Add(("the 14.5", false, 60f, '4')); sets.Add(("the 14.5", false, 120f, '4')); }
        var pooled = new List<(string name, float D, float rate, int n)>(); int no = 7, strayAll = 0, stoppedAll = 0;
        foreach (var (name, aa, D, _) in sets)
        {
            Vector3 stand = home, at = nearAt; Quaternion rot = nearRot;
            if (D > 0)
            {
                if (!FarPlace(home, ow, D, out stand, out at)) { L($"H{no++} {name} {D:F0} m off: no place on the walkable map that far from which a gun sees him - FAIL"); continue; }
                rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, Flat(stand - at).normalized));          // broadside on, as it stands to fire
            }
            Time.timeScale = 1f; PutAt(stand); pc.crouch = pc.prone = false; pc.moveInput = Vector2.zero; pc.sprint = false;
            var go = new GameObject($"Technical ({name}, tactics probe {D:F0} m)"); go.transform.SetPositionAndRotation(at, rot);
            var t = go.AddComponent<Technical>(); t.Posted = true; t.Init(EnemyThreats.Instance, pc.transform, aa, 1);
            yield return new WaitForSeconds(1.0f);
            var M = t.Model; hrGun = M.yaw; hrA = M.muzzleA; hrB = M.muzzleB; float moved = 0; var p0 = t.transform.position; bool snap = false;
            L($"   {name} at {at:F1}, he at {pc.transform.position:F1}: {Flat(pc.transform.position - M.yaw.position).magnitude:F1} m from the gun, the gun {M.yaw.position.y - pc.transform.position.y:F2} m above his feet");
            var r = new float[4]; var c = new int[4]; var w = new float[4]; int hitsAll = 0, nAll = 0, strays = 0, stopped = 0; bool near = true; string row = "", want = "", why = "";
            for (int li = 0; li < 4; li++)
            {
                Difficulty.Set(levels[li], "tacticsprobe hit rate"); var dp = Difficulty.P;
                t.ProbeHold(true); t.ProbeForget(); yield return new WaitForSeconds(0.6f);
                hrMode = 0; hrN = hrStruck = hrMeant = hrLuck = hrStopped = hrSlow = hrLagN = 0; hrLag = hrSpeed = hrDist = 0; hrWhy = "";
                int r0 = EnemyThreats.TechnicalRounds; float t0 = Time.time, first = -1; Time.timeScale = hrScale;
                t.ProbeHold(false);
                while (Time.time - t0 < hrDur)
                {
                    if (first < 0 && EnemyThreats.TechnicalRounds > r0) first = Time.time - t0; moved = Mathf.Max(moved, Flat(t.transform.position - p0).magnitude);
                    if (!snap && li == 1 && EnemyThreats.TechnicalRounds - r0 >= 4)
                    {
                        // from beside him, through a long lens when it is far off: the truck, its gun, the round on its way
                        snap = true; var to = Flat(M.yaw.position - pc.transform.position); float far = to.magnitude;
                        yield return Frame(pc.transform.position + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, to.normalized) * 1.2f, M.yaw.position, $"tactics_H_{(aa ? "23" : "145")}_{(D > 0 ? $"{D:F0}m" : "near")}.png", Mathf.Clamp(Mathf.Atan2(7f, far) * Mathf.Rad2Deg * 2f, 6f, 45f));
                    }
                    yield return null;
                }
                t.ProbeHold(true); Time.timeScale = 1f;
                int n = hrN; float dist = n > 0 ? hrDist / n : Flat(stand - M.yaw.position).magnitude;
                // what the level writes for that distance: 20 rounds in 100 inside 25 m down to 4 in 100 at 150 m, x the share the strays used to add, x heavyAccScale
                float p = Mathf.Lerp(0.2f, 0.04f, Mathf.InverseLerp(25f, 150f, dist)) * Technical.HitShare * dp.heavyAccScale, sd = Mathf.Sqrt(p * (1 - p) / Mathf.Max(1, n));
                r[li] = n > 0 ? (float)hrStruck / n : 0; c[li] = n; w[li] = p; hitsAll += hrStruck; nAll += n; strays += hrLuck; stopped += hrStopped; if (hrWhy != "" && why == "") why = hrWhy;
                if (n < 80 || Mathf.Abs(r[li] - p) > 3f * sd) near = false;
                row += $"{r[li] * 100f:F1} "; want += $"{p * 100f:F1}+-{sd * 300f:F0} ";
                float toDie = hrStruck > 0 ? 100f / (hrStruck / hrDur * (aa ? 20f : 13f)) : -1;
                L($"H {name,-11} {dp.name,-20} stood in the open {dist:F0} m off: {EnemyThreats.TechnicalRounds - r0} rounds in {hrDur:F0} s ({(EnemyThreats.TechnicalRounds - r0) / hrDur:F2} a second), {n} at him: {hrStruck} met him = {r[li] * 100f:F1} % ({hrMeant} rolled a hit, {hrLuck} of the misses met him all the same, {hrStopped} of the hits were stopped short); its first round after {first:F2} s; with nothing done about it, on his feet to dead in {(toDie < 0 ? "never" : $"{toDie:F0} s")}");
            }
            float mean = nAll > 0 ? (float)hitsAll / nAll : 0; pooled.Add((name, D, mean, nAll)); strayAll += strays; stoppedAll += stopped;
            L($"H{no++} {name} {(D > 0 ? $"{D:F0} m off" : "near")} (the truck moved {moved:F1} m), the four levels: {row}% of its rounds met the man ({string.Join(" / ", c)} rounds); the levels write {want}% - each as its level writes for that distance, none of its misses on him ({strays}), none of its hits stopped on the way ({stopped}) - {P(near && strays == 0 && stopped == 0)}");
            if (why != "") L($"     the hits stopped short: {why}");
            Destroy(go); yield return null; yield return null;
        }
        Technical.ProbeRound -= OnRound; Time.timeScale = 1f; PutAt(home);
        // further off, fewer: each gun's sets in the order they were run (nearer first)
        foreach (var g in pooled.GroupBy(x => x.name))
        {
            var a = g.ToList(); if (a.Count < 2) continue; bool falls = true; for (int i = 1; i < a.Count; i++) if (a[i].rate >= a[i - 1].rate) falls = false;
            L($"H{no++} {g.Key}, over the four levels: {string.Join(", ", a.Select(x => $"{(x.D > 0 ? $"{x.D:F0} m" : "near")} {x.rate * 100f:F1} % of {x.n}"))} - fewer the further off - {P(falls)}");
        }
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "tactics_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "tacticsprobe.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "tacticsprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); pcc = pc.GetComponent<CharacterController>(); var wc = pc.GetComponent<WeaponController>(); wcon = wc; var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) { wc.externalInput = true; if (wc.View) wc.View.visible = false; } if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        var sp = FindAnyObjectByType<EnemySpawner>(); prefab = sp ? sp.enemyPrefab : null;
        foreach (var s in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) s.enabled = false;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
        var mates = FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None).ToList();
        foreach (var e in mates) e.gameObject.SetActive(false);
        foreach (var t in Technical.All.ToList()) if (t) t.ProbeHold(true);
        Quiet(); EnemyAI.ProbeWhy = true; alone = true; hitOnly = System.Environment.CommandLine.Contains("-hitrate");
        if (!prefab) { L("no enemy prefab - FAIL"); log.Close(); Application.Quit(1); yield break; }
        var fw = Flat(pc.transform.forward).normalized; var rt = Vector3.Cross(Vector3.up, fw);
        var home = pc.transform.position; pc.crouch = pc.prone = false;
        // the infantry scenes along the open pavement: the longest straight way a man can walk from here
        var ow = fw; float longest = 0;
        for (int i = 0; i < 16; i++)
        {
            var d = Quaternion.Euler(0, i * 22.5f, 0) * fw; float len = 50f;
            if (NavMesh.Raycast(home, home + d * 50f, out var nr, NavMesh.AllAreas)) len = nr.distance;
            if (Physics.Raycast(home + Vector3.up * 0.7f, d, out var pr, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) len = Mathf.Min(len, pr.distance);
            if (len > longest + 0.5f) { longest = len; ow = d; }
        }
        var ot = Vector3.Cross(Vector3.up, ow); float far = Mathf.Min(42f, longest - 3f);
        blockMat = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.shader && m.shader.name.Contains("Lit") && !m.name.Contains("Glass"));
        L($"the open way from here: {longest:F0} m clear, {Vector3.SignedAngle(fw, ow, Vector3.up):F0} deg from the way he faces");
        L($"deployed: {Difficulty.Current}, player at {home:F1}, {mates.Count} squad mates put aside, {Technical.All.Count} trucks of the stage held");

        // ================================================================ I1. the machine gunner on the place you went behind
        if (!hitOnly) {
            yield return Man(OnMesh(home + ow * 26f), -ow, EnemyThreats.Role.MachineGun); var e = last; e.Alert(home);
            int shots0 = EnemyAI.ShotsFired; float t0 = Time.time, sawAt = -1;
            for (float w = 0; w < 8f; w += Time.deltaTime) { if (sawAt < 0 && e.SeesPlayer) sawAt = Time.time - t0; if (sawAt >= 0 && Time.time - t0 - sawAt > 2.5f && EnemyAI.ShotsFired > shots0) break; yield return null; }
            int aimed = EnemyAI.ShotsFired - shots0; float kneelSeen = HeadUp(e), crouchSeen = e.ProbeCrouch;
            var wall = Block("probe wall", Ground(home + ow * 2.5f) + Vector3.up * 2f, new Vector3(16f, 4f, 0.5f), ow);
            int s0 = EnemyAI.SuppressShots, a0 = EnemyAI.ShotsFired; float tw = Time.time, first = -1, lastAt = -1, headSum = 0, crouchSum = 0; int n = 0, prev = s0; bool shot = false; var from = e.transform.position; string f1 = "", f2 = "";
            while (Time.time - tw < 10.5f)
            {
                if (f1 == "" && Time.time - tw > 1.5f) f1 = e.ProbeFire; if (f2 == "" && Time.time - tw > 4f) f2 = e.ProbeFire;
                int sNow = EnemyAI.SuppressShots; Tally(e);
                if (sNow != prev) { if (first < 0) first = Time.time - tw; lastAt = Time.time - tw; headSum += HeadUp(e); crouchSum += e.ProbeCrouch; n++; prev = sNow; }
                if (!shot && sNow - s0 >= 3)
                {
                    shot = true; var ep = e.transform.position;
                    yield return Frame(ep + ow * 3.2f + ot * 2.4f + Vector3.up * 1.5f, ep + Vector3.up * 1.0f, "tactics_I1_mg_suppressing.png", 50f);
                }
                yield return null;
            }
            int sup = EnemyAI.SuppressShots - s0, other = EnemyAI.ShotsFired - a0 - sup;
            L($"I1 the machine gunner, 26 m off: saw him after {sawAt:F2} s and fired {aimed} aimed rounds (his head {kneelSeen:F2} m up, crouch {crouchSeen:F2}); a wall put between them -> {sup} rounds into the place he went behind, the first {first:F2} s after he lost him, the last at {lastAt:F2} s (he keeps it up 6 s); rounds of any other kind {other}; his head {(n > 0 ? headSum / n : 0):F2} m above his feet as he fired them (crouch {(n > 0 ? crouchSum / n : 0):F2}: 1 is on a knee), in cover {e.ProbeHasCover}, moved {Vector3.Distance(from, e.transform.position):F1} m; his states: {Told()} - {P(sup >= 4 && first >= 0 && first < 4f && lastAt < 7.2f && other == 0)}");
            L($"I1 1.5 s after the wall: {f1}"); L($"I1 4 s after the wall: {f2}");
            Destroy(wall); e.gameObject.SetActive(false); yield return new WaitForSeconds(0.5f);
        }

        // ================================================================ I2. the marksman: two rounds, then he is somewhere else
        if (!hitOnly) {
            Quiet(); PutAt(home);
            yield return Man(OnMesh(home + ow * far), -ow, EnemyThreats.Role.Sniper); var e = last; e.Alert(home);
            int m0 = EnemyAI.MarksmanShifts, a0 = EnemyAI.ShotsFired; float t0 = Time.time, shiftAt = -1; Vector3 at = e.transform.position; int roundsAtShift = 0; bool cover = false;
            string g1 = "", g2 = "";
            for (float w = 0; w < 26f; w += Time.deltaTime) { Tally(e); if (g1 == "" && w > 3f) g1 = e.ProbeFire; if (g2 == "" && w > 15f) g2 = e.ProbeFire; if (EnemyAI.MarksmanShifts > m0) { shiftAt = Time.time - t0; at = e.transform.position; roundsAtShift = EnemyAI.ShotsFired - a0; cover = e.ProbeHasCover; break; } yield return null; }
            float low = 9f, moved = 0f, tMove = -1; float ts = Time.time; int a1 = EnemyAI.ShotsFired; float nextShot = -1;
            while (shiftAt >= 0 && Time.time - ts < 8f)
            {
                low = Mathf.Min(low, HeadUp(e)); float d = Flat(e.transform.position - at).magnitude; if (d > moved) moved = d; if (tMove < 0 && d >= 2f) tMove = Time.time - ts;
                if (nextShot < 0 && EnemyAI.ShotsFired > a1) nextShot = Time.time - ts;
                yield return null;
            }
            if (shiftAt >= 0) yield return Frame(e.transform.position - ow * 6f + Vector3.up * 1.5f, e.transform.position + Vector3.up * 1.0f, "tactics_I2_marksman_after_shift.png", 40f);
            if (shiftAt < 0) yield return Frame(e.transform.position - ow * 6f + Vector3.up * 1.5f, e.transform.position + Vector3.up * 1.0f, "tactics_I2_marksman.png", 40f);
            L($"I2 the marksman, {far:F0} m off: {(shiftAt < 0 ? $"never shifted in 26 s ({EnemyAI.ShotsFired - a0} rounds; his states: {Told()})" : $"after {roundsAtShift} rounds ({shiftAt:F1} s) he left his place (he had cover: {cover}): within 8 s he was {moved:F1} m from it (2 m of it after {tMove:F1} s), his head down to {low:F2} m; his next round {(nextShot < 0 ? "not within 8 s" : $"{nextShot:F1} s later")}")} - {P(shiftAt >= 0 && roundsAtShift == 2 && moved >= 2f)}");
            tally.Clear(); L($"I2 at 3 s: {g1}"); L($"I2 at 15 s: {g2}"); L($"I2 the last shot held: {EnemyAI.BlockWhy}");
            e.gameObject.SetActive(false); yield return new WaitForSeconds(0.5f);
        }

        // ================================================================ I3. out of tall cover: the lean to the side he steps to
        if (!hitOnly) {
            Quiet(); PutAt(home);
            var pillarAt = Ground(home + ow * 16f);
            var pillar = Block("probe pillar", pillarAt + Vector3.up * 1.2f, new Vector3(1.3f, 2.4f, 0.8f), ow);
            yield return Man(OnMesh(pillarAt + ow * 7f + ot * 1.6f), -ow, EnemyThreats.Role.Rifle); var e = last; e.Alert(home);      // (he never goes back for cover: it stands between them)
            float t0 = Time.time, maxLean = 0, rollAtMax = 0, baseSum = 0, peekT = 0, coverT = 0; int baseN = 0, peeks = 0; bool was = false, snapped = false; double pairSum = 0; int pairN = 0; float prevRoll = 0, prevLean = 0; bool prevOk = false;
            while (Time.time - t0 < 26f && !(peeks >= 3 && !e.ProbePeeking))
            {
                Tally(e); bool pk = e.ProbePeeking; if (pk && !was) peeks++; was = pk; if (pk) peekT += Time.deltaTime; if (e.ProbeHasCover) coverT += Time.deltaTime;
                float lean = e.ProbeLean, roll = Roll(e);
                if (Mathf.Abs(lean) < 0.5f && !pk) { baseSum += roll; baseN++; }
                // the pose read here is last frame's: with the lean or without it, turn about (on one frame, off the next),
                // so each pair of frames gives what the lean alone does to the line from his hips to his neck
                bool poseOff = EnemyAI.ProbeLeanSkip;
                if (prevOk && Mathf.Abs(lean) > 8f && Mathf.Abs(prevLean) > 8f) { pairSum += (poseOff ? prevRoll - roll : roll - prevRoll) * Mathf.Sign(lean); pairN++; }
                prevRoll = roll; prevLean = lean; prevOk = true; EnemyAI.ProbeLeanSkip = !poseOff;
                if (Mathf.Abs(lean) > Mathf.Abs(maxLean)) { maxLean = lean; rollAtMax = roll; }
                if (!snapped && Mathf.Abs(lean) > 7.5f)
                {
                    snapped = true; var ep = e.transform.position; EnemyAI.ProbeLeanSkip = false; prevOk = false;
                    yield return Frame(ep - ow * 5f - ot * Mathf.Sign(lean) * 2.2f + Vector3.up * 1.45f, ep + Vector3.up * 1.15f, "tactics_I3_lean_out_of_cover.png", 36f);
                }
                yield return null;
            }
            if (!snapped) yield return Frame(e.transform.position - ow * 6f + ot * 2f + Vector3.up * 1.5f, e.transform.position + Vector3.up * 1.0f, "tactics_I3_no_lean.png", 40f);
            EnemyAI.ProbeLeanSkip = false; float body = pairN > 0 ? (float)(pairSum / pairN) : 0f;
            L($"I3 a rifleman 7 m beyond a 2.4 m pillar that stands 16 m off, {Time.time - t0:F0} s: in cover {coverT:F1} s, stepped out to its side {peeks} times ({peekT:F1} s); the lean asked of him at most {maxLean:F1} deg (9 is the whole of it, shared through his spine); with it and without it on {pairN} pairs of frames, the line from his hips to his neck stands {body:F1} deg further to the side he has stepped to; his states: {Told()} - {P(peeks > 0 && Mathf.Abs(maxLean) >= 6f && pairN >= 20 && body >= 3f)}");
            L($"I3 the last shot held: {EnemyAI.BlockWhy}");
            Destroy(pillar); e.gameObject.SetActive(false); yield return new WaitForSeconds(0.5f);
        }

        // ================================================================ I4. on a knee in the open behind something low: he gets up to fire over it
        if (!hitOnly) {
            Quiet(); PutAt(home);
            var at = OnMesh(home + ow * 24f);
            var low = Block("probe low wall", Ground(at - ow * 2f) + Vector3.up * 0.525f, new Vector3(9f, 1.05f, 0.4f), ow);     // (9 m long: not a thing he takes for cover; over his muzzle on a knee, under his eyes)
            yield return Man(at, -ow, EnemyThreats.Role.MachineGun); var e = last; e.Alert(home);
            EnemyAI.BlockWhy = ""; int a0 = EnemyAI.ShotsFired, s0 = EnemyAI.SuppressShots, b0 = EnemyAI.BlockedWallShots, prev = a0; float t0 = Time.time, first = -1, headSum = 0, lowHead = 9f; int n = 0; bool snap = false;
            while (Time.time - t0 < 10f)
            {
                Tally(e); lowHead = Mathf.Min(lowHead, HeadUp(e)); int aNow = EnemyAI.ShotsFired;
                if (aNow != prev) { if (first < 0) first = Time.time - t0; headSum += HeadUp(e); n++; prev = aNow; }
                if (!snap && aNow - a0 >= 3) { snap = true; var ep = e.transform.position; yield return Frame(ep - ow * 6.5f + ot * 3.5f + Vector3.up * 1.5f, ep + Vector3.up * 0.9f, "tactics_I4_up_to_fire_over_it.png", 45f); }
                yield return null;
            }
            int fired = EnemyAI.ShotsFired - a0 - (EnemyAI.SuppressShots - s0), held = EnemyAI.BlockedWallShots - b0;
            L($"I4 the machine gunner in the open with a wall 1.05 m high 2 m in front of him, the player {Flat(at - home).magnitude:F0} m off, 10 s: his head down to {lowHead:F2} m (on a knee); {held} shots held with the wall in front of his muzzle ({EnemyAI.BlockWhy}); then {fired} rounds at the player, the first after {first:F1} s, his head {(n > 0 ? headSum / n : 0):F2} m up as he fired them (on his feet 1.3 or more); his states: {Told()} - {P(fired >= 4 && n > 0 && headSum / n > 1.2f)}");
            Destroy(low); e.gameObject.SetActive(false); yield return new WaitForSeconds(0.5f);
        }

        // ================================================================ the technical (the ZU-23-2), posted as the Corniche one is
        Quiet(); PutAt(home); last = null;
        Technical zu = null;
        if (NavMesh.SamplePosition(home + fw * 18f, out var nh, 15f, NavMesh.AllAreas))
        {
            var go = new GameObject("Technical (ZU-23-2, tactics probe)"); go.transform.SetPositionAndRotation(nh.position, Quaternion.LookRotation(rt));
            zu = go.AddComponent<Technical>(); zu.Posted = true; zu.Init(EnemyThreats.Instance, pc.transform, true, 1);
        }
        if (!zu) { L("no technical - FAIL"); log.Close(); Application.Quit(1); yield break; }
        yield return new WaitForSeconds(1.0f);
        var T = zu.transform; var M = zu.Model;
        Vector3 GunDir() => Flat((M.muzzleA.position + M.muzzleB.position) * 0.5f - M.yaw.position).normalized;
        float Off(Vector3 p) => Vector3.Angle(GunDir(), Flat(p - M.yaw.position));
        var side = Flat(home - T.position).normalized;                       // from the truck to where he stands
        float gunUp = M.yaw.position.y - T.position.y;

        if (hitOnly) { yield return HitRates(zu, home, rig); if (hrModes.Contains('3') || hrModes.Contains('4')) yield return FarRates(zu, home, ow); L($"men of the stage put aside while the scenes ran: {putAway}"); L("done"); log.Close(); Application.Quit(0); yield break; }

        // ---- T1. in the open, 18 m off its side: his bursts
        {
            zu.ProbeForget(); zu.ProbeHold(false);
            int prev = EnemyThreats.TechnicalRounds, cur = 0; float lastShot = -1, t0 = Time.time, first = -1; var sizes = new List<int>(); var gaps = new List<float>();
            while (Time.time - t0 < 11f)
            {
                int r = EnemyThreats.TechnicalRounds;
                if (r != prev)
                {
                    if (first < 0) first = Time.time - t0;
                    if (lastShot >= 0 && Time.time - lastShot > 0.3f) { sizes.Add(cur); gaps.Add(Time.time - lastShot); cur = 0; }
                    cur += r - prev; prev = r; lastShot = Time.time;
                }
                yield return null;
            }
            bool ok = sizes.Count >= 2 && sizes.Min() >= 3 && sizes.Max() <= 6;
            L($"T1 the twin 23 on a man in the open {Flat(home - M.yaw.position).magnitude:F0} m off, {Difficulty.Current}, 11 s: first round after {first:F2} s; whole bursts {sizes.Count}: {string.Join(" ", sizes)} rounds (3 to 6 asked), the pauses after them {string.Join(" ", gaps.Select(g => g.ToString("F1")))} s - {P(ok)}");
        }

        // ---- T2. he goes behind a wall and along it: one short burst where he went, then the gun stays there
        GameObject wall2;
        {
            var seenAt = pc.transform.position;
            wall2 = Block("probe wall", Ground(home - side * 2.5f) + Vector3.up * 2f, new Vector3(18f, 4f, 0.5f), side);
            PutAt(home + T.forward * 6f);
            int s0 = Technical.SuppressRounds, r0 = EnemyThreats.TechnicalRounds; float tw = Time.time, first = -1, lastAt = -1; int prev = r0; bool shot = false;
            while (Time.time - tw < 8f)
            {
                int r = EnemyThreats.TechnicalRounds; if (r != prev) { if (first < 0) first = Time.time - tw; lastAt = Time.time - tw; prev = r; }
                if (!shot && Technical.SuppressRounds - s0 >= 2) { shot = true; yield return Frame(M.yaw.position - side * 5f + T.forward * 2.5f + Vector3.up * 1.6f, seenAt + Vector3.up * 1.0f, "tactics_T2_burst_into_his_cover.png", 50f); }
                yield return null;
            }
            int blind = Technical.SuppressRounds - s0, all = EnemyThreats.TechnicalRounds - r0; float onSeen = Off(seenAt), onHim = Off(pc.transform.position);
            L($"T2 a wall between the gun and him, and he 6 m along behind it: {all} rounds in 8 s, {blind} of them the burst into the place he was last seen (4 at most), the first {first:F2} s after he was lost, the last at {lastAt:F2} s; the gun then {onSeen:F1} deg off that place and {onHim:F1} deg off where he really is (it used to follow him through the wall) - {P(blind >= 1 && blind <= 4 && all == blind && onSeen < 6f && onHim > 8f)}");
        }

        // ---- T3. one of the men who came with him, in the open: the gun turns on him
        {
            SquadMateAI mate = mates.FirstOrDefault(x => x && !x.IsDown); Vector3 spot = Vector3.zero; bool found = false;
            var eye = M.yaw.position + Vector3.up * 0.25f;
            string why = "";
            foreach (var c in new[] { side * 13f - T.forward * 13f, side * 12f - T.forward * 16f, side * 5f - T.forward * 19f, -T.forward * 20f, -side * 8f - T.forward * 16f, -side * 14f - T.forward * 10f, -side * 17f, side * 13f + T.forward * 14f })
            {
                if (!NavMesh.SamplePosition(T.position + c, out var mh, 4f, NavMesh.AllAreas)) { why += "no ground; "; continue; }
                if (Physics.Linecast(eye, mh.position + Vector3.up * 1.1f, out var bh, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !bh.collider.transform.IsChildOf(T)) { why += $"{bh.collider.name} in the way; "; continue; }
                if (!Physics.Linecast(eye, pc.transform.position + Vector3.up * 1.0f, out _, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { why += "the player in sight; "; break; }
                spot = mh.position; found = true; break;
            }
            if (!mate || !found) L($"T3 no squad mate ({(mate ? "one" : "none")}) or no open place for him in the gun's sight ({found}: {why}) - FAIL");
            else
            {
                mate.gameObject.SetActive(true); mate.WarpTo(spot, Flat(T.position - spot).normalized); yield return null; mate.enabled = false;      // (stood there: he neither moves nor fires)
                float h0 = mate.Health; int m0 = Technical.MateRounds, hit0 = Technical.MateHits, r0 = EnemyThreats.TechnicalRounds; float tw = Time.time, first = -1, offAtFirst = -1; bool shot = false;
                while (Time.time - tw < 10f)
                {
                    if (first < 0 && Technical.MateRounds > m0) { first = Time.time - tw; offAtFirst = Off(mate.transform.position); }
                    if (!shot && Technical.MateRounds - m0 >= 3) { shot = true; yield return Frame(mate.transform.position + Flat(mate.transform.position - T.position).normalized * 4f + Vector3.up * 1.7f + T.forward * 1.5f, M.yaw.position, "tactics_T3_gun_on_his_mate.png", 45f); }
                    yield return null;
                }
                int mr = Technical.MateRounds - m0, mhits = Technical.MateHits - hit0, all = EnemyThreats.TechnicalRounds - r0;
                L($"T3 a squad mate stood in the open {Flat(spot - M.yaw.position).magnitude:F0} m from the gun, the player still behind the wall: the first round at the mate {first:F2} s after he showed (the gun {offAtFirst:F1} deg off him then), {mr} rounds at him in 10 s of {all} fired, {mhits} hits, his health {h0:F0} -> {mate.Health:F0}{(mate.IsDown ? " (down)" : "")} - {P(mr > 0 && all == mr && offAtFirst >= 0 && offAtFirst < 6f)}");
                mate.Heal(999f); mate.gameObject.SetActive(false);
            }
        }
        Destroy(wall2); yield return null;

        // ---- T4. right under the barrels: the driver pulls the truck away
        {
            zu.ProbeHold(true); zu.ProbeForget(); yield return new WaitForSeconds(0.3f);
            var sNow = Vector3.Dot(T.right, side) >= 0 ? T.right : -T.right;
            float d = 2.0f; pc.crouch = true;                                  // (on his feet the angle passes the cradle's 12 degrees only inside 1.3 m of the pedestal: the truck's own bed)
            var yawGround = new Vector3(M.yaw.position.x, T.position.y, M.yaw.position.z);
            PutAt(yawGround + sNow * d - T.forward * 0.6f); yield return null;
            var tgt = pc.transform.position + Vector3.up * 0.6f; float dep = Mathf.Atan2(M.yaw.position.y - tgt.y, Flat(tgt - M.yaw.position).magnitude) * Mathf.Rad2Deg;
            int sh0 = Technical.Shifts, r0 = EnemyThreats.TechnicalRounds; var p0 = T.position; float tw = Time.time, shiftAt = -1; int before = 0;
            zu.ProbeHold(false);
            while (Time.time - tw < 6f) { if (Technical.Shifts > sh0) { shiftAt = Time.time - tw; before = EnemyThreats.TechnicalRounds - r0; break; } yield return null; }
            float moved = 0, firstAfter = -1, ts = Time.time; int r1 = EnemyThreats.TechnicalRounds;
            while (shiftAt >= 0 && Time.time - ts < 11f)
            {
                moved = Mathf.Max(moved, Flat(T.position - p0).magnitude);
                if (firstAfter < 0 && EnemyThreats.TechnicalRounds > r1) firstAfter = Time.time - ts;
                if (Time.time - ts > 6f && firstAfter >= 0) break;
                yield return null;
            }
            float distNow = Flat(pc.transform.position - M.yaw.position).magnitude;
            if (shiftAt >= 0) yield return Frame(pc.transform.position + Vector3.up * 1.6f + sNow * 2.5f, M.yaw.position, "tactics_T4_truck_pulled_away.png", 50f);
            L($"T4 crouched {d:F1} m from the gun's pedestal (the gun {gunUp:F2} m up: {dep:F0} deg down to his chest, the barrels go no lower than 12): {(shiftAt < 0 ? $"the driver did NOT move in 6 s; rounds fired {EnemyThreats.TechnicalRounds - r0}" : $"the driver moved after {shiftAt:F2} s, {before} rounds fired before it; the truck {moved:F1} m along its own line, he then {distNow:F0} m from the gun; the first round after the move {(firstAfter < 0 ? "not within 11 s" : $"{firstAfter:F1} s")}")} - {P(shiftAt >= 0 && shiftAt < 3f && before == 0 && moved >= 6f && firstAfter >= 0)}");
            zu.ProbeHold(true); pc.crouch = false;
        }
        L($"men of the stage put aside while the scenes ran: {putAway}");
        L("done"); log.Close(); Application.Quit(0);
    }
}
