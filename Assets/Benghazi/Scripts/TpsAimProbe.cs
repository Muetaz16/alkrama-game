using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -tpsaimprobe [-aimtag <tag>]: over the shoulder, does the gun point where the crosshair is, and does the round
// go there (owner, Dec 2026: "the M249 pointed 35-45 deg to the right of the crosshair"). Writes
// ../unity_shots_urp/tpsaim_<tag>.log and tpsaim_<tag>_*.png. For every gun - AK-47, AK-74, FAL, G36, PKM, M249, SVD,
// RPG-7 - from either shoulder, the eyes level, 30 deg down and 25 up, a board 8, 20 and 50 m off along the crosshair's
// line, at the ready, on the sights and firing from the hip:
//   aim point   what the crosshair (the middle of the screen) hits, him left out
//   muzzle      the angle between the gun's bore (its forward) and the line from its muzzle to the aim point
//   shot        the round's own line (WeaponController.ShotFrom/ShotLine, before the spread and the zero's lift): its angle
//               to the aim point and how far past it it goes
//   hands       the support hand off its place on the gun (PlayerBodyPose.SupportGap); the butt off the shoulder
// and, standing still, with the eyes turned 40 deg off the feet: the same, and how far his chest is turned off the aim.
public class TpsAimProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-tpsaimprobe")) return;
        on = true; var go = new GameObject("TpsAimProbe"); DontDestroyOnLoad(go); go.AddComponent<TpsAimProbe>();
    }

    StreamWriter log; string dir, tag = "now"; int exceptions, errors;
    PlayerController pc; WeaponController wc; ThirdPersonCamera rig; Camera cam; Animator anim; Material wallMat; GameObject board;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); }
        else if (t == LogType.Error) { errors++; if (errors <= 5) L("ERROR " + msg); }
    }
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    Transform Held() => wc.GunFor(wc.current == 3 ? 4 : wc.current == 4 ? 3 : wc.current);
    bool Ray(Vector3 o, Vector3 d, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue; bool any = false;
        foreach (var h in Physics.RaycastAll(o, d, 400f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.distance < bd && !h.collider.transform.IsChildOf(pc.transform)) { bd = h.distance; best = h; any = true; }
        return any;
    }
    Vector3 AimPoint(out float dist)
    {
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        if (Ray(ray.origin, ray.direction, out var h)) { dist = h.distance; return h.point; }
        dist = 400f; return ray.origin + ray.direction * 400f;
    }
    void Board(float d)
    {
        // the board square to the crosshair's line, d metres off his eye (the camera's line, from the pivot over his shoulder)
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        board.SetActive(true);
        board.transform.SetPositionAndRotation(ray.origin + ray.direction * d, Quaternion.LookRotation(ray.direction));
        board.transform.localScale = new Vector3(Mathf.Max(2f, d * 0.12f), Mathf.Max(2f, d * 0.12f), 0.1f);
        Physics.SyncTransforms();          // (the board's collider where the board is, for the raycasts of this same frame)
    }

    public class Row { public string gun, side, state; public float pitch, dist, muzzle, shot = -1, miss = -1, support, butt, chest; public bool shoulderOn, frozen, scope; }
    readonly List<Row> rows = new();

    IEnumerator Measure(string gun, string side, string state, float pitch, float d)
    {
        rig.pitch = pitch; Board(d);
        // (a reload has the gun in the clip's hands: not what is measured; the launcher is loaded by its own drill - waited for,
        //  never filled by hand: filled in the middle of it, its hands stayed off it for 10 s)
        wc.W.reserve = Mathf.Max(wc.W.reserve, 50);
        { float tw = Time.time; while ((wc.Reloading || pc.ArmsBusy || wc.W.mag <= 0 || pc.frozen) && Time.time - tw < 10f) yield return null; }       // (frozen: the game holds him for a scene)
        if (gun != "rpg" && wc.W.mag < 5) wc.W.mag = wc.W.magSize;
        wc.aimHeld = state == "ads"; wc.fireHeld = false; pc.aiming = state == "ads";
        yield return new WaitForSeconds(state == "ads" ? 0.7f : 0.6f);
        Board(d); yield return null;
        var r = new Row { gun = gun, side = side, state = state, pitch = pitch };
        // firing: the gun as it was when the round left it - the pose at the end of the frame before the shot (the shot is
        // fired in Update from that pose; the frame after, the recoil has the muzzle up)
        Vector3 fFwd = default, fMz = default, fAim = default; float fDist = 0f; bool fGot = false;
        if (state == "fire")
        {
            int was = WeaponController.ShotAt; wc.fireHeld = true;
            float t0 = Time.time;
            while (Time.time - t0 < 1.5f)
            {
                yield return new WaitForEndOfFrame();
                if (WeaponController.ShotAt != was) { fGot = true; break; }
                var g0 = Held(); var m0 = g0 ? GunFactory.Find(g0, "Muzzle") : null;
                if (g0) { fFwd = g0.forward; fMz = m0 ? m0.position : wc.Muzzle(); fAim = AimPoint(out fDist); }
                Board(d);
            }
            wc.fireHeld = false;
        }
        var aim = AimPoint(out r.dist);
        var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var mz = m ? m.position : wc.Muzzle();
        r.muzzle = g ? Vector3.Angle(g.forward, aim - mz) : -1f;
        if (fGot && fFwd != Vector3.zero) { r.muzzle = Vector3.Angle(fFwd, fAim - fMz); aim = fAim; r.dist = fDist; }
        if (state == "fire" && fGot)
        {
            r.shot = Vector3.Angle(WeaponController.ShotLine, aim - WeaponController.ShotFrom);
            var off = Vector3.ProjectOnPlane(aim - WeaponController.ShotFrom, WeaponController.ShotLine); r.miss = off.magnitude;
        }
        r.support = PlayerBodyPose.SupportGap; r.butt = PlayerBodyPose.LastButtGap; r.shoulderOn = PlayerBodyPose.LastButtGap >= 0f; r.frozen = pc.frozen; r.scope = rig.firstPerson;      // (the SVD on the sights is its scope: a first-person view, the third-person gun not seen)
        string rpgHands = "";
        if (gun == "rpg" && g)
        {
            float dl = PlayerBodyPose.RpgGapL, dr = PlayerBodyPose.RpgGapR;
            rpgHands = $"hands from the grips L {dl * 100f:F1} R {dr * 100f:F1} cm{(dl < 0 ? " [" + PlayerBodyPose.RpgWhy + "]" : "")}; "; r.support = Mathf.Max(dl, dr); r.butt = 0f; r.shoulderOn = true;
        }
        r.chest = Mathf.DeltaAngle(PlayerBodyPose.ChestYaw + pc.transform.eulerAngles.y, rig.yaw);
        rows.Add(r);
        L($"  {gun,-7} {side,-5} {(r.scope ? "scope" : state),-5} pitch {pitch,4:+0;-0} board {d,3:F0} m: aim at {r.dist,5:F1} m; muzzle {r.muzzle,5:F1} deg off it; " +
          (r.shot >= 0 ? $"shot {r.shot:F2} deg, passes {r.miss * 100f:F1} cm from it; " : "") +
          $"[pose: {PlayerBodyPose.MuzzleOffEnd:F1} deg to its own point {PlayerBodyPose.AimDist:F1} m, {Vector3.Distance(PlayerBodyPose.AimAtNow, aim) * 100f:F0} cm from the probe's] " + rpgHands + (r.butt < 0 && gun != "rpg" ? $"[off: {PlayerBodyPose.OffWhy}; reloading {wc.Reloading}] " : "") + $"drift {PlayerBodyPose.HoldDrift:F1} deg; support hand {(r.support < 0 ? "off" : (r.support * 100f).ToString("F1") + " cm")}{(r.support > 0.015f && gun != "rpg" ? " [" + PlayerBodyPose.SupportInfo + "]" : "")}; butt {(r.butt < 0 ? "OFF THE SHOULDER" : (r.butt * 100f).ToString("F1") + " cm")}; chest {r.chest:+0;-0} deg off the aim; held {(g ? g.name + " in " + (g.parent ? g.parent.name : "-") : "none")}");
    }

    // a row the game froze him in (a scene) is measured again, up to three times
    IEnumerator M(string gun, string side, string state, float pitch, float d)
    {
        for (int t = 0; t < 3; t++)
        {
            yield return Measure(gun, side, state, pitch, d);
            if (!rows[rows.Count - 1].frozen) yield break;
            rows.RemoveAt(rows.Count - 1); L("  (held frozen by the game: measured again)");
            float tw = Time.time; while (pc.frozen && Time.time - tw < 15f) yield return null;
        }
    }
    IEnumerator Gun(string gun, int slot)
    {
        wc.SelectSlot(slot); yield return new WaitForSeconds(1.4f);
        L($"[{gun}] {wc.W.name}: held {Held()?.name}");
        foreach (var side in new[] { "right", "left" })
        {
            wc.supportShoulder = side == "left"; yield return new WaitForSeconds(0.5f);
            foreach (var pitch in new[] { 0f, 30f, -25f })
                foreach (var d in new[] { 8f, 20f, 50f })
                    foreach (var st in new[] { "ready", "ads", "fire" })
                        yield return M(gun, side, st, pitch, d);
            // the pictures: 20 m, level, firing and on the sights
            rig.pitch = 0f; wc.aimHeld = false; pc.aiming = false; yield return new WaitForSeconds(0.6f); Board(20f);
            wc.fireHeld = true; yield return new WaitForSeconds(0.12f); Board(20f); yield return Shot($"tpsaim_{tag}_{gun}_{side}_fire.png"); wc.fireHeld = false;
            wc.aimHeld = true; pc.aiming = true; yield return new WaitForSeconds(0.7f); Board(20f); yield return null; yield return Shot($"tpsaim_{tag}_{gun}_{side}_ads.png");
            wc.aimHeld = false; pc.aiming = false;
            wc.W.mag = wc.W.magSize;
        }
        wc.supportShoulder = false; yield return new WaitForSeconds(0.4f);
    }

    IEnumerator Start()
    {
        var args = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(args, "-aimtag"); if (ti >= 0 && ti + 1 < args.Length) tag = args[ti + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, $"tpsaim_{tag}_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, $"tpsaim_{tag}.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic); HeroRoster.Unrestricted = true; PlayerBodyPose.InfoWanted = true;
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        bool shots = args.Contains("-aimshots");
        if (!shots) foreach (var e in EnemyAI.All.ToList()) if (e) Destroy(e.gameObject);        // (taken away, not switched off: a switched-off man had the game start coroutines on him - 5 console errors)
        foreach (var m in FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        wc = pc.GetComponent<WeaponController>(); rig = FindFirstObjectByType<ThirdPersonCamera>(); cam = rig.GetComponent<Camera>(); anim = pc.GetComponentInChildren<Animator>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true;
        wc.ApplyLoadout(); wc.SetView(false); wc.SelectSlot(0); rig.pitch = 0f;
        wallMat = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "Universal Render Pipeline/Lit" && (!r.sharedMaterial.HasProperty("_Surface") || r.sharedMaterial.GetFloat("_Surface") < 0.5f) && r.sharedMaterial.renderQueue < 2450 && !r.transform.IsChildOf(pc.transform)).Select(r => r.sharedMaterial).FirstOrDefault();
        board = GameObject.CreatePrimitive(PrimitiveType.Cube); board.name = "aim probe board"; if (wallMat) board.GetComponent<Renderer>().sharedMaterial = wallMat;
        // (out over the open: turned to the longest clear line from where he stands)
        float best = 0, bestYaw = rig.yaw;
        for (int a = 0; a < 360; a += 15) { var dd = Quaternion.Euler(0, a, 0) * Vector3.forward; float far = Physics.Raycast(pc.transform.position + Vector3.up * 1.5f, dd, out var hh, 200f) ? hh.distance : 200f; if (far > best) { best = far; bestYaw = a; } }
        rig.yaw = bestYaw; pc.yaw = bestYaw; yield return new WaitForSeconds(2f);
        L($"screen {Screen.width}x{Screen.height}; facing {bestYaw:F0} deg, {best:F0} m clear");

        if (shots) { yield return Pictures(); Finish(); yield break; }
        var guns = new List<(string, System.Action, int)>();
        foreach (var (rifle, nm) in new[] { (GunFactory.RifleAk47, "ak47"), (GunFactory.RifleAk74, "ak74"), (GunFactory.RifleFal, "fal"), (GunFactory.RifleG36, "g36") })
            if (GunFactory.RifleInstalled(rifle)) guns.Add((nm, () => { HeroRoster.Rifle = rifle; }, 0));
        guns.Add(("pkm", () => { HeroRoster.MachineGun = 0; }, 3));
        guns.Add(("m249", () => { HeroRoster.MachineGun = 1; }, 3));
        guns.Add(("svd", () => { }, 1));
        guns.Add(("rpg", () => { }, 4));
        var only = System.Array.IndexOf(args, "-aimguns"); var want = only >= 0 && only + 1 < args.Length ? args[only + 1].Split(',') : null;
        foreach (var (nm, set, slot) in guns)
        {
            if (want != null && !want.Contains(nm)) continue;
            set(); wc.ApplyLoadout(); yield return new WaitForSeconds(0.5f);
            yield return Gun(nm, slot);
        }
        // the owner's case: the M249 drawn as the second gun after the rifle was carried from the left shoulder (the gun put away
        // while the pose had it eased kept that place in the hand)
        HeroRoster.Rifle = GunFactory.RifleAk47; HeroRoster.MachineGun = 1; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
        wc.supportShoulder = true; yield return new WaitForSeconds(1.0f);
        wc.SelectSlot(3); yield return new WaitForSeconds(1.4f); wc.SelectSlot(0); yield return new WaitForSeconds(1.4f);
        wc.supportShoulder = false; yield return new WaitForSeconds(1.0f);
        wc.SelectSlot(3); yield return new WaitForSeconds(1.4f);
        L($"[second gun] the M249 drawn after the left shoulder: the hold had drifted {PlayerBodyPose.HoldDriftMax:F1} deg at most (put back each frame)");
        foreach (var st in new[] { "ready", "ads", "fire" }) yield return M("m249", "right", st, 0f, 20f);
        { var sl = pc.GetComponent<Slings>(); var bg = pc.GetComponent<BodyGear>();
          L($"[sling] the M249 in his hands, on the sights: the rifle on his back {(bg ? (bg.Where[0] == BodyGear.BackFirst ? "over the RIGHT shoulder" : bg.Where[0] == BodyGear.BackSecond ? "over the left shoulder" : "where " + bg.Where[0]) : "?")}; straps {(sl ? sl.Clearance() : "none")}");
          wc.aimHeld = true; pc.aiming = true; yield return new WaitForSeconds(0.7f); rig.pitch = 0f; yield return Shot($"tpsaim_{tag}_second_gun_sling.png"); wc.aimHeld = false; pc.aiming = false; }
        // steep: the gun stays in the shoulder and the support hand on it, 50 deg up and down
        foreach (var p2 in new[] { 50f, -50f }) foreach (var sd in new[] { "right", "left" }) { wc.supportShoulder = sd == "left"; yield return new WaitForSeconds(0.5f); yield return M("m249", sd, "ads", p2, 20f); }
        wc.supportShoulder = false;
        // standing still, the eyes 40 deg off his feet, the M249: the body turns to the aim?
        HeroRoster.MachineGun = 1; wc.ApplyLoadout(); wc.SelectSlot(3); yield return new WaitForSeconds(1.4f);
        float feet = pc.transform.eulerAngles.y; rig.yaw = feet + 40f; yield return new WaitForSeconds(0.25f);
        L($"[turn] the eyes 40 deg right of the feet, still, at ease: 0.25 s later the feet {Mathf.DeltaAngle(pc.transform.eulerAngles.y, rig.yaw):+0;-0} deg off the eyes");
        wc.aimHeld = true; yield return new WaitForSeconds(0.35f);
        L($"[turn] then on the sights: 0.35 s later the feet {Mathf.DeltaAngle(pc.transform.eulerAngles.y, rig.yaw):+0;-0} deg off the eyes"); wc.aimHeld = false;
        rig.yaw = pc.transform.eulerAngles.y + 40f; yield return new WaitForSeconds(0.3f); wc.fireHeld = true; yield return new WaitForSeconds(0.35f); wc.fireHeld = false;
        L($"[turn] 40 deg again, firing from the hip: 0.35 s later the feet {Mathf.DeltaAngle(pc.transform.eulerAngles.y, rig.yaw):+0;-0} deg off the eyes");
        foreach (var st in new[] { "ready", "ads", "fire" }) yield return M("m249", "right", st, 0f, 20f);
        rig.yaw = feet;

        // the verdict
        var scoped = rows.Count(r => r.scope); rows.RemoveAll(r => r.scope);
        L($"(the SVD on the sights is its scope, in first person - {scoped} rows left out of the third-person gate)");
        var hot = rows.Where(r => r.state != "ready").ToList();
        foreach (var g in rows.Select(r => r.gun).Distinct())
        {
            var gr = rows.Where(r => r.gun == g).ToList(); var gh = gr.Where(r => r.state != "ready").ToList();
            L($"[{g}] on the sights and firing: muzzle off the aim worst {gh.Max(r => r.muzzle):F1} deg (median {Med(gh.Select(r => r.muzzle)):F1}); at the ready worst {gr.Where(r => r.state == "ready").Max(r => r.muzzle):F1}; " +
              $"shot worst {gr.Where(r => r.shot >= 0).Select(r => r.shot).DefaultIfEmpty(-1).Max():F2} deg, {gr.Where(r => r.miss >= 0).Select(r => r.miss).DefaultIfEmpty(-1).Max() * 100f:F1} cm; support hand worst {gh.Where(r => r.support >= 0).Select(r => r.support).DefaultIfEmpty(-1).Max() * 100f:F1} cm (off {gh.Count(r => r.support < 0)}x); butt off the shoulder {gr.Count(r => !r.shoulderOn)}x");
        }
        int fails = hot.Count(r => r.muzzle > 1.5f) + rows.Count(r => r.shot > 1.5f) + hot.Count(r => r.support > 0.015f);
        L($"VERDICT: {hot.Count(r => r.muzzle <= 1.5f)}/{hot.Count} on the sights or firing within 1.5 deg; shots within 1.5 deg {rows.Count(r => r.shot >= 0 && r.shot <= 1.5f)}/{rows.Count(r => r.shot >= 0)}; support hand within 1.5 cm {hot.Count(r => r.support >= 0 && r.support <= 0.015f)}/{hot.Count(r => r.support >= 0)}; {fails} failures; console {exceptions} exceptions, {errors} errors");
        Finish();
    }
    // -aimshots: the pictures of the brief - each gun on a man on the Corniche, on the sights and firing, from either shoulder;
    // up at a rooftop and down at a man close and low. The man is held where he stands (his AI off) so each gun sees the same.
    IEnumerator Pictures()
    {
        board.SetActive(false);
        EnemyAI Pick()
        {
            EnemyAI best = null; float bd = float.MaxValue; var eye = pc.transform.position + Vector3.up * 1.6f;
            foreach (var e in EnemyAI.All) if (e && e.isActiveAndEnabled)
            {
                var to = e.transform.position + Vector3.up * 1.2f - eye; float d = to.magnitude;
                if (d < 12f || d > 70f || d > bd) continue;
                if (Physics.Raycast(eye, to.normalized, out var h, d - 0.5f) && !h.collider.transform.IsChildOf(pc.transform) && !h.collider.transform.IsChildOf(e.transform)) continue;
                best = e; bd = d;
            }
            return best;
        }
        EnemyAI man = null; float t0 = Time.time;
        while (!man && Time.time - t0 < 40f) { man = Pick(); if (!man) yield return new WaitForSeconds(0.5f); }
        bool brought = false;
        if (!man)
        {
            // none in sight: the nearest one is brought out 25 m in front of him, on the ground of the Corniche
            t0 = Time.time; while (Time.time - t0 < 30f && !EnemyAI.All.Exists(e => e && e.isActiveAndEnabled)) yield return new WaitForSeconds(0.5f);
            man = EnemyAI.All.Where(e => e && e.isActiveAndEnabled).OrderBy(e => Vector3.Distance(e.transform.position, pc.transform.position)).FirstOrDefault();
            if (!man) { L("[pictures] no man to aim at"); yield break; }
            brought = true;
        }
        man.enabled = false; var nav = man.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (nav) { nav.isStopped = true; nav.enabled = false; }
        if (brought)
        {
            var spot = pc.transform.position + Quaternion.Euler(0, rig.yaw, 0) * Vector3.forward * 25f + Vector3.up * 20f;
            if (Physics.Raycast(spot, Vector3.down, out var gh, 60f)) spot = gh.point; else spot.y = pc.transform.position.y;
            var cc2 = man.GetComponent<CharacterController>(); if (cc2) cc2.enabled = false;
            man.transform.SetPositionAndRotation(spot, Quaternion.LookRotation(Vector3.ProjectOnPlane(pc.transform.position - spot, Vector3.up)));
            if (cc2) cc2.enabled = true;
        }
        foreach (var e in EnemyAI.All.ToList()) if (e && e != man) Destroy(e.gameObject);
        // (he stays on his feet for every gun: his health set out of reach - a private field of EnemyAI, set from here only)
        var hf = typeof(EnemyAI).GetField("health", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        void Keep() { if (hf != null && man) hf.SetValue(man, hf.FieldType == typeof(int) ? (object)1000000 : 1e6f); }
        Keep();
        L($"[pictures] the man at {Vector3.Distance(pc.transform.position, man.transform.position):F0} m");
        IEnumerator Face(Vector3 at)
        {
            for (int i = 0; i < 40; i++)
            {
                var cr = cam.transform.position; var d = at - cr;
                rig.yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(d, Vector3.up)).eulerAngles.y; pc.yaw = rig.yaw;
                rig.pitch = -Mathf.Atan2(d.y, Vector3.ProjectOnPlane(d, Vector3.up).magnitude) * Mathf.Rad2Deg;
                yield return null;
            }
        }
        var list = new List<(string, System.Action, int)> { ("ak47", () => HeroRoster.Rifle = GunFactory.RifleAk47, 0), ("m249", () => HeroRoster.MachineGun = 1, 3), ("pkm", () => HeroRoster.MachineGun = 0, 3), ("svd", () => { }, 1), ("rpg", () => { }, 4) };
        foreach (var (nm, set, slot) in list)
        {
            set(); wc.ApplyLoadout(); wc.SelectSlot(slot); yield return new WaitForSeconds(1.4f);
            foreach (var side in new[] { "right", "left" })
            {
                wc.supportShoulder = side == "left"; yield return new WaitForSeconds(0.6f);
                var at = man.transform.position + Vector3.up * 1.25f;
                Keep();
                foreach (var st in new[] { "ads", "fire" })
                {
                    { float tw = Time.time; while ((wc.Reloading || pc.ArmsBusy || wc.W.mag <= 0 || pc.frozen) && Time.time - tw < 10f) yield return null; }
                    wc.aimHeld = pc.aiming = st == "ads"; yield return Face(at); yield return new WaitForSeconds(0.5f);
                    if (st == "fire" && nm != "rpg") { wc.fireHeld = true; yield return new WaitForSeconds(0.09f); }
                    else if (st == "fire") { wc.fireHeld = true; yield return null; yield return null; wc.fireHeld = false; yield return new WaitForSeconds(0.06f); }
                    var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var aim = AimPoint(out var ad);
                    L($"[pictures] {nm} {side} {st}: the man {Vector3.Distance(cam.transform.position, at):F0} m off, the crosshair on {(Ray(cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)).origin, cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)).direction, out var hh) ? hh.collider.name : "nothing")} at {ad:F1} m; muzzle {(g && m ? Vector3.Angle(g.forward, aim - m.position) : -1):F1} deg off it; support {PlayerBodyPose.SupportGap * 100f:F1} cm");
                    yield return Shot($"tpsaim_{tag}_pic_{nm}_{side}_{st}.png");
                    wc.fireHeld = false; wc.aimHeld = pc.aiming = false;
                }
            }
            wc.supportShoulder = false;
        }
        // up at a rooftop, down at a man close and low (the M249 and the AK, both shoulders)
        HeroRoster.Rifle = GunFactory.RifleAk47; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
        var me = pc.transform.position;
        // up at a sniper on a real rooftop (owner, Dec 2026: the open sky was no proof): the roof is found by dropping rays on
        // the buildings round him - flat, 6-25 m above his feet, 15-60 m off, in sight of the camera - and the man set on it
        {
            Vector3 roof = default, spot = default; float bestUp = 0f, bestH = 0f; var eye0 = cam.transform.position;
            for (int yd = 0; yd < 360; yd += 8)
                for (float d = 15f; d <= 60f; d += 3f)
                {
                    var dir = Quaternion.Euler(0, yd, 0) * Vector3.forward; var top = me + dir * d + Vector3.up * 60f;
                    if (!Physics.Raycast(top, Vector3.down, out var rh, 80f) || rh.normal.y < 0.9f) continue;
                    float hgt = rh.point.y - me.y; if (hgt < 6f || hgt > 25f) continue;
                    // (to the roof's edge on his side: from a point in the middle of a roof the front of the building hides the man -
                    //  the crosshair stopped on its balconies at 29 m. Walked toward him until the roof drops away, 0.8 m back from there)
                    var toMe = Vector3.ProjectOnPlane(me - rh.point, Vector3.up).normalized; var edge = rh.point; bool found = false;
                    for (float st = 0.4f; st < 12f; st += 0.4f)
                    {
                        var q = rh.point + toMe * st;
                        if (!Physics.Raycast(q + Vector3.up * 3f, Vector3.down, out var qh, 6f) || qh.point.y < rh.point.y - 1.5f) { edge = rh.point + toMe * Mathf.Max(0f, st - 0.5f); found = true; break; }
                    }
                    if (!found || !Physics.Raycast(edge + Vector3.up * 3f, Vector3.down, out var eh, 6f)) continue;
                    rh = eh;
                    // (he walks to where the roof's edge is 28 deg over his eye, on the open ground in front of the building: from
                    //  where he stood every roof in sight was either hidden by its own front or past the camera's 50 deg)
                    float hd = (rh.point.y + 1.25f - (me.y + 1.6f)) / Mathf.Tan(28f * Mathf.Deg2Rad);
                    var stand = rh.point + toMe * hd;
                    if (!Physics.Raycast(stand + Vector3.up * 40f, Vector3.down, out var gh, 80f) || Mathf.Abs(gh.point.y - me.y) > 1.5f || gh.normal.y < 0.85f) continue;
                    if (Physics.CheckCapsule(gh.point + Vector3.up * 0.5f, gh.point + Vector3.up * 1.7f, 0.4f, ~0, QueryTriggerInteraction.Ignore) &&
                        Physics.OverlapCapsule(gh.point + Vector3.up * 0.5f, gh.point + Vector3.up * 1.7f, 0.4f, ~0, QueryTriggerInteraction.Ignore).Any(c => !c.transform.IsChildOf(pc.transform) && !c.transform.IsChildOf(man.transform))) continue;
                    eye0 = gh.point + Vector3.up * 1.6f;
                    var head = rh.point + Vector3.up * 1.25f; var to = head - eye0;
                    if (Physics.Raycast(eye0, to.normalized, out var lh, to.magnitude - 0.6f) && !lh.collider.transform.IsChildOf(pc.transform) && lh.distance < to.magnitude - 1f) continue;      // (a parapet within 1 m of him is allowed: his head shows over it)
                    float up = Mathf.Atan2(to.y, Vector3.ProjectOnPlane(to, Vector3.up).magnitude) * Mathf.Rad2Deg;
                    if (up < 12f || up > 40f) continue;            // (the camera looks no more than 50 deg up; 52 left him over the crosshair)
                    if (bestUp == 0f || Mathf.Abs(up - 28f) + Mathf.Abs(hgt - 12f) * 0.3f < Mathf.Abs(bestUp - 28f) + Mathf.Abs(bestH - 12f) * 0.3f) { bestUp = up; bestH = hgt; roof = rh.point; spot = gh.point; }
                }
            if (bestUp == 0f) L("[pictures] no rooftop in sight of him");
            else
            {
                var pcc = pc.GetComponent<CharacterController>(); if (pcc) pcc.enabled = false;
                var back = pc.transform.position; pc.transform.position = spot; if (pcc) pcc.enabled = true;
                yield return new WaitForSeconds(0.8f);
                var cc3 = man.GetComponent<CharacterController>(); if (cc3) cc3.enabled = false;
                man.transform.SetPositionAndRotation(roof, Quaternion.LookRotation(Vector3.ProjectOnPlane(spot - roof, Vector3.up)));
                if (cc3) cc3.enabled = true;          // (his collider back: off, the crosshair's ray went through him)
                Physics.SyncTransforms();
                L($"[pictures] the sniper on a roof {roof.y - spot.y:F1} m above him, {Vector3.ProjectOnPlane(roof - spot, Vector3.up).magnitude:F0} m off, {bestUp:F0} deg up (he walked {Vector3.Distance(back, spot):F0} m to see him)");
                foreach (var side in new[] { "right", "left" })
                    foreach (var st in new[] { "ads", "fire" })
                    {
                        Keep(); wc.supportShoulder = side == "left"; var at = man.transform.position + Vector3.up * 1.25f;
                        wc.aimHeld = pc.aiming = true; yield return Face(at); yield return new WaitForSeconds(0.6f);
                        if (st == "fire") { wc.fireHeld = true; yield return new WaitForSeconds(0.09f); }
                        var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var aim = AimPoint(out var ad);
                        var cr = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)); bool onHim = Physics.Raycast(cr.origin, cr.direction, out var ch, 200f) && ch.collider.transform.IsChildOf(man.transform);
                        L($"[pictures] ak47 {side} roof {st} (pitch {rig.pitch:+0;-0}): the crosshair {(onHim ? "on the sniper" : "OFF the sniper")} at {ad:F1} m; muzzle {(g && m ? Vector3.Angle(g.forward, aim - m.position) : -1):F1} deg off it; support {PlayerBodyPose.SupportGap * 100f:F1} cm");
                        yield return Shot($"tpsaim_{tag}_pic_ak47_{side}_roof_{st}.png"); wc.fireHeld = false; wc.aimHeld = pc.aiming = false;
                    }
                if (pcc) pcc.enabled = false; pc.transform.position = back; if (pcc) pcc.enabled = true; yield return new WaitForSeconds(0.5f);
            }
        }
        foreach (var (nm, pitch) in new[] { ("down", 40f) })
            foreach (var side in new[] { "right", "left" })
            {
                wc.supportShoulder = side == "left"; rig.pitch = pitch; wc.aimHeld = pc.aiming = true; yield return new WaitForSeconds(1.0f);
                wc.fireHeld = true; yield return new WaitForSeconds(0.09f);
                var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var aim = AimPoint(out var ad);
                L($"[pictures] ak47 {side} {nm} (pitch {pitch:+0;-0}): aim at {ad:F1} m; muzzle {(g && m ? Vector3.Angle(g.forward, aim - m.position) : -1):F1} deg off it; support {PlayerBodyPose.SupportGap * 100f:F1} cm; butt {PlayerBodyPose.LastButtGap * 100f:F1} cm");
                yield return Shot($"tpsaim_{tag}_pic_ak47_{side}_{nm}.png"); wc.fireHeld = false; wc.aimHeld = pc.aiming = false;
            }
        wc.supportShoulder = false; rig.pitch = 0f;
    }
    static float Med(IEnumerable<float> v) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? -1 : a[a.Length / 2]; }
    void Finish() { log?.Close(); Application.Quit(); }
}
