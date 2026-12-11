using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -grenadeprobe [-nadetag <tag>]: the hand grenade taken out, armed and thrown (owner, 11 Dec 2026, the grenade
// brief), seen and measured. Writes ../unity_shots_urp/nade_<tag>.log and nade_<tag>_*.png:
//   first person, the M67 and the M84 (and the M18's grip): the grip; the pin pulled, the ring on the other hand's finger;
//   held overarm and underarm; the release with the spoon in the air; the quick throw (6 7 8); from the left shoulder
//   third person, standing / crouched behind a concrete barrier / lying down: held, released - the game camera and a side view
//   measured: each phase's length; where it left from against where the hand was; its speed; the barrier cleared; the
//   release never inside a wall; the ring on the finger; the spoons; the sounds; the cost; console errors
public class GrenadeProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-grenadeprobe")) return;
        on = true; var go = new GameObject("GrenadeProbe"); DontDestroyOnLoad(go); go.AddComponent<GrenadeProbe>();
    }

    StreamWriter log; string dir; new string tag = "now"; int exceptions, errors, warnings, fails;
    PlayerController pc; WeaponController wc; BodyGear gear; TacticalMechanics tm; GrenadeThrow gt; ThirdPersonCamera rig; Camera cam, side; RenderTexture rt;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void Check(bool ok, string what) { if (!ok) fails++; L($"  [{(ok ? "PASS" : "FAIL")}] {what}"); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception) { exceptions++; if (exceptions <= 8) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); }
        else if (t == LogType.Error) { errors++; if (errors <= 8) L("ERROR " + msg); }
        else if (t == LogType.Warning && msg.Contains("rena")) { warnings++; if (warnings <= 5) L("WARNING " + msg); }
    }
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"nade_{tag}_{file}.png")); yield return null; }
    // the side view: a camera of its own, 2.4 m off his throwing side, level with his chest
    void Side(string file, float sideSign = 1f)
    {
        var t = pc.transform; var F = Vector3.ProjectOnPlane(rig.transform.forward, Vector3.up).normalized; var R = Vector3.Cross(Vector3.up, F);
        float h = pc.prone ? 0.5f : pc.crouch ? 0.95f : 1.25f;
        var at = t.position + Vector3.up * h;
        side.transform.position = at + R * (2.3f * sideSign) + F * 0.6f + Vector3.up * 0.25f;
        side.transform.LookAt(at + F * 0.35f);
        side.Render();
        var was = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        RenderTexture.active = was;
        File.WriteAllBytes(Path.Combine(dir, $"nade_{tag}_{file}.png"), tex.EncodeToPNG()); Destroy(tex);
    }

    // phase lengths seen
    readonly Dictionary<GrenadeThrow.Phase, float> began = new(); readonly List<string> lengths = new();
    GrenadeThrow.Phase lastPh = GrenadeThrow.Phase.None; float lastAt;
    void Update()
    {
        if (!gt) return;
        if (gt.phase != lastPh) { if (lastPh != GrenadeThrow.Phase.None) lengths.Add($"{lastPh} {(Time.time - lastAt) * 1000f:F0} ms"); lastPh = gt.phase; lastAt = Time.time; }
    }
    IEnumerator Until(System.Func<bool> c, float max = 6f) { float t0 = Time.time; while (!c() && Time.time - t0 < max) yield return null; }
    IEnumerator Freeze(System.Func<IEnumerator> shots) { Time.timeScale = 0f; yield return null; yield return shots(); Time.timeScale = 1f; }
    void Refill() { tm.Resupply(); }
    void Release() { wc.nadeL = wc.nadeR = false; }

    IEnumerator Start()
    {
        var args = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(args, "-nadetag"); if (ti >= 0 && ti + 1 < args.Length) tag = args[ti + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, $"nade_{tag}_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, $"nade_{tag}.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic); HeroRoster.Unrestricted = true;
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) Destroy(e.gameObject);
        foreach (var m in FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        wc = pc.GetComponent<WeaponController>(); tm = pc.GetComponent<TacticalMechanics>(); gt = pc.GetComponent<GrenadeThrow>();
        rig = FindFirstObjectByType<ThirdPersonCamera>(); cam = rig.GetComponent<Camera>(); gear = pc.GetComponent<BodyGear>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true;
        var sc = new GameObject("probe side camera"); side = sc.AddComponent<Camera>(); side.enabled = false; side.fieldOfView = 40f; side.nearClipPlane = 0.05f;
        rt = new RenderTexture(1200, 900, 24); side.targetTexture = rt;
        if (!gt) { L("no GrenadeThrow on the player"); Finish(); yield break; }
        // out over the open, the longest clear line
        float best = 0, bestYaw = rig.yaw;
        for (int a = 0; a < 360; a += 15) { var dd = Quaternion.Euler(0, a, 0) * Vector3.forward; float far = Physics.Raycast(pc.transform.position + Vector3.up * 1.5f, dd, out var hh, 200f) ? hh.distance : 200f; if (far > best) { best = far; bestYaw = a; } }
        rig.yaw = bestYaw; pc.yaw = bestYaw; rig.pitch = 0f;
        wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.5f);
        var home = pc.transform.position;
        L($"screen {Screen.width}x{Screen.height}; facing {bestYaw:F0} deg, {best:F0} m clear");

        // ---------------- first person ----------------
        wc.SetView(true); yield return new WaitForSeconds(0.6f);
        foreach (int kind in new[] { 0, 1, 2 })
        {
            HeroRoster.Grenade = kind; HeroRoster.Unrestricted = false; tm.ApplyLoadoutGear(); Refill();
            string k = kind == 0 ? "m67" : kind == 1 ? "m84" : "m18";
            L($"FP {k}");
            wc.SelectSlot(0); yield return new WaitForSeconds(1.0f);
            wc.SelectSlot(WeaponController.Nade); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready); yield return new WaitForSeconds(0.5f);
            yield return Shot($"fp_{k}_1_grip");
            L($"  grip: {ViewModel.KnifeFistDebug}");
            if (kind == 2) { wc.SelectSlot(0); yield return new WaitForSeconds(1f); continue; }
            // the pin: held overarm, caught at the twist and after the pull
            lengths.Clear(); wc.nadeL = true;
            yield return Until(() => gt.phase == GrenadeThrow.Phase.Pin && gt.U >= 0.45f);
            yield return Freeze(() => Shot($"fp_{k}_2a_pin_twist"));
            yield return Until(() => gt.phase == GrenadeThrow.Phase.Pin && gt.U >= 0.85f || gt.phase == GrenadeThrow.Phase.Hold);
            yield return Freeze(() => Shot($"fp_{k}_2b_pin_out"));
            L($"  pin: {ViewModel.NadeDebug}");
            Check(gt.pinOut && wc.View.NadeRingOnFinger, $"{k}: the ring off the grenade and on the other hand's finger");
            yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold); yield return new WaitForSeconds(0.45f);
            yield return Shot($"fp_{k}_3a_hold_over");
            // the other button: underarm
            wc.nadeR = true; wc.nadeL = false; yield return null; wc.nadeR = true; yield return new WaitForSeconds(0.45f);
            Check(gt.under, $"{k}: the right button turns it to the underarm throw");
            { var vc = wc.View.ViewCamera; var nm = wc.View.NadeModel; var vp = vc && nm ? vc.WorldToViewportPoint(nm.TransformPoint(new Vector3(0, 0, GunFactory.FuzeTop))) : new Vector3(-1, -1, 0);
              Check(vp.z > 0 && vp.x > 0.02f && vp.x < 0.98f && vp.y > 0.02f && vp.y < 0.5f, $"{k}: held underarm, the fuze in the picture at {vp.x:F2}, {vp.y:F2}"); }
            yield return Shot($"fp_{k}_3b_hold_under");
            wc.nadeL = true; wc.nadeR = false; yield return new WaitForSeconds(0.35f);
            Check(!gt.under, $"{k}: the left button back to overarm");
            // let go: the release, the spoon in the air
            int spoons = GrenadeThrow.Spoons, sounds = GrenadeAudio.Played; Release();
            yield return Until(() => gt.gone); yield return new WaitForSeconds(0.07f);
            yield return Freeze(() => Shot($"fp_{k}_4_release_spoon"));
            var hand = GrenadeThrow.LastHand; var from = GrenadeThrow.LastFrom;
            L($"  release: from {from - pc.transform.position} (hand {hand - pc.transform.position}), {(from - hand).magnitude * 100f:F1} cm apart [{GrenadeThrow.LastWhy}]; speed {GrenadeThrow.LastVel.magnitude:F1} m/s; phases {string.Join(", ", lengths)}");
            Check(GrenadeThrow.Spoons > spoons, $"{k}: the spoon flew off");
            Check(GrenadeAudio.Played > sounds + 1, $"{k}: the ping and the whoosh ({GrenadeAudio.Played - sounds} sounds since the pin)");
            float v = GrenadeThrow.LastVel.magnitude; Check(v > 17f && v < 25f, $"{k}: overarm release {v:F1} m/s (18-23)");
            yield return new WaitForSeconds(1.2f);
            // the underarm throw, let go: its speed
            Refill(); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready, 3f);
            wc.nadeR = true; yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold); yield return new WaitForSeconds(0.3f); Release();
            yield return Until(() => gt.gone); float vu = GrenadeThrow.LastVel.magnitude;
            Check(vu > 8.5f && vu < 13f, $"{k}: underarm release {vu:F1} m/s (9-12)");
            yield return new WaitForSeconds(1.2f);
            // a click: thrown as soon as the pin is out
            Refill(); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready, 3f); lengths.Clear();
            float c0 = Time.time; wc.nadeL = true; yield return null; yield return null; Release();
            yield return Until(() => gt.gone); Check(gt.gone && Time.time - c0 < 0.55f, $"{k}: a click throws it, {(Time.time - c0) * 1000f:F0} ms (the pin and the arm)");
            yield return new WaitForSeconds(0.8f);
            wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
            // the quick throw: the gun dropped, the pin, the throw, the gun back
            Refill(); lengths.Clear(); float q0 = Time.time; bool ok = wc.QuickNade(kind);
            yield return Until(() => gt.phase == GrenadeThrow.Phase.Pin && gt.U >= 0.7f, 3f);
            yield return Freeze(() => Shot($"fp_{k}_5a_quick_pin"));
            yield return Until(() => gt.gone, 3f); float qr = Time.time - q0;
            yield return Until(() => !wc.GrenadeInHand && wc.current == 0, 3f); yield return Until(() => !wc.View.Busy, 2f); float qb = Time.time - q0;
            Check(ok && qr < 0.65f, $"{k}: quick throw out of the hand in {qr * 1000f:F0} ms; the gun back up at {qb * 1000f:F0} ms; phases {string.Join(", ", lengths)}");
            yield return new WaitForSeconds(0.8f);
            // from the left shoulder: the mirror
            wc.supportShoulder = true; yield return new WaitForSeconds(0.8f); Refill();
            wc.SelectSlot(WeaponController.Nade); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready); yield return new WaitForSeconds(0.5f);
            Check(wc.View.NadeSide < 0, $"{k}: from the left shoulder the left hand holds it (side {wc.View.NadeSide})");
            yield return Shot($"fp_{k}_5b_left_grip");
            wc.nadeL = true; yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold); yield return new WaitForSeconds(0.4f);
            yield return Shot($"fp_{k}_5c_left_hold_over");
            Release(); yield return Until(() => gt.gone); yield return new WaitForSeconds(0.8f);
            wc.SelectSlot(0); yield return new WaitForSeconds(1.0f); wc.supportShoulder = false; yield return new WaitForSeconds(0.6f);
        }
        // the wall in his face: never let go inside it
        {
            L("FP the wall 0.45 m in front");
            var F = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "probe wall"; wall.transform.position = pc.transform.position + F * 0.75f + Vector3.up * 1.5f;
            wall.transform.rotation = Quaternion.LookRotation(F); wall.transform.localScale = new Vector3(3f, 3f, 0.3f); Physics.SyncTransforms();
            HeroRoster.Grenade = 0; tm.ApplyLoadoutGear(); Refill();
            foreach (bool under in new[] { false, true })
            {
                wc.SelectSlot(WeaponController.Nade); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready); yield return new WaitForSeconds(0.3f);
                if (under) wc.nadeR = true; else wc.nadeL = true;
                yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold); yield return new WaitForSeconds(0.2f); Release(); yield return Until(() => gt.gone);
                var from = GrenadeThrow.LastFrom; bool inside = Physics.CheckSphere(from, 0.03f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Physics.OverlapSphere(from, 0.03f).Any(c => !c.transform.IsChildOf(pc.transform));
                bool beyond = Vector3.Dot(from - wall.transform.position, F) > -0.15f;
                Check(!inside && !beyond, $"wall, {(under ? "underarm" : "overarm")}: let go {Vector3.Dot(wall.transform.position - from, F) * 100f - 15f:F0} cm short of its face [{GrenadeThrow.LastWhy}]");
                yield return new WaitForSeconds(0.6f); Refill();
            }
            wc.SelectSlot(0); yield return new WaitForSeconds(1f); Destroy(wall);
            // (the frag in the wall's foot goes off: the test is the release point, he is invulnerable)
            yield return new WaitForSeconds(3.5f);
        }

        // ---------------- third person ----------------
        wc.SetView(false); yield return new WaitForSeconds(0.8f);
        pc.transform.position = home; Physics.SyncTransforms();
        foreach (int kind in new[] { 0, 1 })
        {
            HeroRoster.Grenade = kind; tm.ApplyLoadoutGear();
            string k = kind == 0 ? "m67" : "m84";
            foreach (var stance in new[] { "stand", "crouch", "prone" })
            {
                L($"TPS {k} {stance}");
                pc.crouch = stance == "crouch"; pc.prone = stance == "prone"; yield return new WaitForSeconds(1.2f);
                GameObject barrier = null; var F = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                if (stance == "crouch")
                {
                    // a concrete barrier a metre high, 0.9 m in front of him
                    barrier = GameObject.CreatePrimitive(PrimitiveType.Cube); barrier.name = "probe barrier";
                    barrier.transform.position = pc.transform.position + F * 0.9f + Vector3.up * 0.5f; barrier.transform.rotation = Quaternion.LookRotation(F);
                    barrier.transform.localScale = new Vector3(2.4f, 1.0f, 0.35f); barrier.GetComponent<Renderer>().sharedMaterial = Rp.Lit("probe concrete", new Color(0.55f, 0.54f, 0.5f), 0f, 0.8f);
                    Physics.SyncTransforms();
                }
                foreach (bool under in stance == "stand" ? new[] { false, true } : new[] { false })
                {
                    string u = under ? "under" : "over";
                    Refill(); wc.SelectSlot(WeaponController.Nade); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready); yield return new WaitForSeconds(0.5f);
                    if (!under) { yield return Shot($"tps_{k}_{stance}_0_ready"); Side($"tps_{k}_{stance}_0_ready_side"); }
                    if (under) wc.nadeR = true; else wc.nadeL = true;
                    yield return Until(() => gt.phase == GrenadeThrow.Phase.Pin && gt.U >= 0.5f);
                    if (!under) yield return Freeze(() => { Side($"tps_{k}_{stance}_1_pin_side"); return Shot($"tps_{k}_{stance}_1_pin"); });
                    yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold); yield return new WaitForSeconds(0.4f);
                    yield return Shot($"tps_{k}_{stance}_2_hold_{u}"); Side($"tps_{k}_{stance}_2_hold_{u}_side");
                    L($"  held {u}: {GrenadeBody.Debug}; the gun on the sling: {(wc.SlungForNade >= 0 && gear ? gear.Where[wc.SlungForNade] : -9)}");
                    Check(wc.SlungForNade >= 0 && gear && gear.Where[wc.SlungForNade] == BodyGear.Hung, $"{k} {stance}: the rifle hangs on its sling across his chest, not gone");
                    if (!under && stance == "stand") Check(Mathf.Abs(GrenadeBody.CoilNow) > 25f && Mathf.Abs(GrenadeBody.CoilNow) < 40f, $"{k}: the trunk coiled {GrenadeBody.CoilNow:F0} deg (28-38)");
                    Release(); yield return Until(() => gt.gone); yield return new WaitForSeconds(0.05f);
                    yield return Freeze(() => { Side($"tps_{k}_{stance}_3_release_{u}_side"); return Shot($"tps_{k}_{stance}_3_release_{u}"); });
                    var hand = GrenadeThrow.LastHand; var from = GrenadeThrow.LastFrom;
                    L($"  release {u}: {(from - hand).magnitude * 100f:F1} cm from the hand [{GrenadeThrow.LastWhy}; from the {GrenadeThrow.LastSrc}], {GrenadeThrow.LastVel.magnitude:F1} m/s; hand {Vector3.Distance(hand, GrenadeBody.HandNow) * 100f:F0} cm from the hand bone");
                    if (stance == "prone") { float up = hand.y - pc.transform.position.y; Check(up > 0.4f, $"{k} prone: let go {up * 100f:F0} cm off the ground (over the head, not along it)"); }
                    Check((from - hand).magnitude < 0.12f, $"{k} {stance} {u}: let go from the hand (a {(from - hand).magnitude * 100f:F0} cm move; the hand lifted {GrenadeBody.LiftNow * 100f:F0} cm over the cover)");
                    if (barrier)
                    {
                        // where did it go: past the barrier, not into it
                        var g = FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Where(r => r && (r.name == "Frag grenade" || r.name == "Flashbang")).OrderBy(r => Vector3.Distance(r.position, from)).FirstOrDefault();
                        float far = 0f; float t0 = Time.time; while (g && Time.time - t0 < 1.2f) { far = Mathf.Max(far, Vector3.Dot(g.position - barrier.transform.position, F)); yield return null; }
                        Check(far > 0.6f, $"{k} crouched: over the barrier - {far:F1} m past its face [{GrenadeThrow.LastWhy}]");
                    }
                    yield return new WaitForSeconds(0.7f);
                    wc.SelectSlot(0); yield return new WaitForSeconds(1.0f);
                    yield return new WaitForSeconds(kind == 0 ? 2.6f : 0.6f);
                }
                if (barrier) Destroy(barrier);
                pc.crouch = pc.prone = false; yield return new WaitForSeconds(0.8f);
            }
        }
        // a change of view half way through: held overarm in third person, through his eyes, let go
        {
            Refill(); HeroRoster.Grenade = 0; tm.ApplyLoadoutGear(); Refill();
            wc.SelectSlot(WeaponController.Nade); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready);
            wc.nadeL = true; yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold); var p0 = gt.phase;
            wc.SetView(true); yield return new WaitForSeconds(0.3f); var p1 = gt.phase;
            yield return Shot("switch_tps_to_fp_hold");
            Release(); yield return Until(() => gt.gone);
            Check(p0 == p1 && gt.gone, $"the view changed while held: still {p1}, then thrown");
            wc.SelectSlot(0); yield return new WaitForSeconds(1f); wc.SetView(false);
        }
        // the cost: the body pose and the throw, while held
        {
            Refill(); wc.SelectSlot(WeaponController.Nade); yield return Until(() => gt.phase == GrenadeThrow.Phase.Ready);
            wc.nadeL = true; yield return Until(() => gt.phase == GrenadeThrow.Phase.Hold);
            float dtSum = 0; int n = 0; float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 1.5f) { dtSum += Time.unscaledDeltaTime; n++; yield return null; }
            L($"frame while held: {dtSum / Mathf.Max(1, n) * 1000f:F2} ms average over {n} frames; GrenadeBody + arc {GrenadeBody.CostMs:F3} ms");
            Release(); yield return Until(() => gt.gone); wc.SelectSlot(0); yield return new WaitForSeconds(4f);
        }
        Finish();
    }
    void Finish()
    {
        L($"SUMMARY: {fails} checks failed; thrown {GrenadeThrow.Thrown}, lifted over cover {GrenadeThrow.Lifted}, spoons {GrenadeThrow.Spoons}, sounds {GrenadeAudio.Played}; exceptions {exceptions}, errors {errors}, warnings {warnings}");
        log.Close(); Time.timeScale = 1f; Application.Quit();
    }
}
