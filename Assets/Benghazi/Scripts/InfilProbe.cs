using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -infilprobe [-level N]: plays the opening of the story the way the owner asked for it and writes
// ../unity_shots_urp/infilprobe.log and infil_*.png:
//   the first menu    the soldier on watch behind it (two pictures a few seconds apart: the view has moved)
//   the start         he is crouched behind a boulder on the beach, the first line of the Corniche in front of him,
//                     none of them looking for him; he stays there a while and nobody sees him
//   his first shot    the fight begins only then; the boat is called in after it, comes in and beaches
//   the pause menu    the menu march comes back, and goes when the game is taken up again
//   car bombs         how many this level plans (one on the open Corniche; 2-4 more later above the beginner level)
//   the armouries     what the blocks of the district are armed with
public class InfilProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-infilprobe")) return;
        on = true; var go = new GameObject("InfilProbe"); DontDestroyOnLoad(go); go.AddComponent<InfilProbe>();
    }

    StreamWriter log; string dir;
    IEnumerator Outside2(Camera c, Vector3 from, Vector3 at, string file)
    {
        bool h0 = ThirdPersonCamera.Hold; ThirdPersonCamera.Hold = true; var p0 = c.transform.position; var r0 = c.transform.rotation;
        yield return null; c.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); yield return Shot(file);
        c.transform.SetPositionAndRotation(p0, r0); ThirdPersonCamera.Hold = h0;
    }
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    IEnumerator Shot(string f) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, f)); yield return null; }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "infil_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "infilprobe.log"));
        // (8 Dec 2026: runs ended part-way, cleanly and at different times - who asked: a script's Application.Quit shows
        //  its caller here; a window closed from outside shows none)
        Application.wantsToQuit += () => { try { L($"quitting at {Time.realtimeSinceStartup:F0} s; asked by: {System.Environment.StackTrace.Replace("\n", " | ").Substring(0, Mathf.Min(700, System.Environment.StackTrace.Length))}"); log?.Flush(); } catch { } return true; };
        int level = 0; var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-level") int.TryParse(args[i + 1], out level);

        // ---- the first menu: the soldier on watch ----
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.OpenScreenForTest(GameStart.ScreenState.MainMenu);
        yield return new WaitForSecondsRealtime(2.5f);
        var cam = Camera.main; var rig = FindFirstObjectByType<ThirdPersonCamera>();
        var q0 = cam.transform.rotation; float y0 = rig ? rig.WatchYaw : 0;
        yield return Shot("infil_menu_watch_a.png");
        yield return new WaitForSecondsRealtime(5.5f);
        float y1 = rig ? rig.WatchYaw : 0;
        yield return Shot("infil_menu_watch_b.png");
        var wcm = FindFirstObjectByType<WeaponController>();
        L($"menu watch: {(rig && rig.Watching ? "on" : "OFF")}, the view turned {Quaternion.Angle(q0, cam.transform.rotation):F1} deg in 5.5 s (watch yaw {y0:F1} -> {y1:F1}); the rifle dead-drop {(wcm && wcm.View ? wcm.View.DeadT : -1):F2} s (must be 0: not dying in the menu) - {(rig && rig.Watching && Quaternion.Angle(q0, cam.transform.rotation) > 0.5f && (!wcm || !wcm.View || wcm.View.DeadT <= 0) ? "PASS" : "FAIL")}");
        L($"menu music playing: {MenuMusic.Playing}");

        // ---- deploy the story ----
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 1);
        Difficulty.Set((Difficulty.Level)level, "infilprobe");
        L($"story deployed at {Difficulty.Name} (level {level}); car bombs planned: {EnemyThreats.CarBombsPlanned} (one on the open Corniche, {EnemyThreats.ExtraCarBombs(level)} more later)");
        var pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var md = FindFirstObjectByType<MissionDirector>();
        if (ph) ph.invulnerable = true;
        // ---- the opening scene: from the sea to the rock in one take ----
        float t = 0; string phase = ""; float phaseAt = 0; var lastPos = pc.transform.position; float bigJump = 0; int jumps = 0;
        var startCorniche = pc.transform.position;
        while (!DiverIntro.Running && t < 5f) { t += Time.unscaledDeltaTime; yield return null; }
        yield return new WaitForEndOfFrame(); t = 0;
        L($"first frame of the scene: the camera {Vector3.Distance(cam.transform.position, startCorniche):F0} m from where he stood on the Corniche, the player {Vector3.Distance(pc.transform.position, startCorniche):F0} m from it (swimming {pc.Swimming}); {DiverIntro.Report}");
        lastPos = pc.transform.position;
        var shots = new System.Collections.Generic.List<(string ph, float at, string file)>
        {
            ("sea", 2.5f, "infil_intro_1_sea_a.png"), ("sea", 6f, "infil_intro_2_sea_b.png"), ("beach", 1.4f, "infil_intro_3_beach.png"),
            ("kit", 1.35f, "infil_intro_4_mask_off.png"), ("kit", 2.4f, "infil_intro_5_over_head.png"), ("kit", 2.75f, "infil_intro_6_kit_down.png"),
            ("eyes", 0.95f, "infil_intro_7_looks_right.png"), ("eyes", 2.3f, "infil_intro_8_looks_up.png"),
        };
        var taken = new System.Collections.Generic.HashSet<string>();
        while (md && md.Current != MissionDirector.Stage.Infiltration && t < 80f)
        {
            if (DiverIntro.Phase != phase) { phase = DiverIntro.Phase; phaseAt = t; L($"scene: '{phase}' at {t:F1} s - the player at {pc.transform.position}, swimming {pc.Swimming}, crouched {pc.crouch}, water {pc.WaterDepth:F2} m"); }
            float step = Vector3.Distance(pc.transform.position, lastPos); lastPos = pc.transform.position;
            if (step > 0.6f && step > Time.deltaTime * 9f) { jumps++; bigJump = Mathf.Max(bigJump, step); }    // faster than a man can move (a long frame while a picture is saved is not a jump)
            foreach (var s in shots) if (s.ph == phase && t - phaseAt >= s.at && taken.Add(s.file)) { yield return Shot(s.file); lastPos = pc.transform.position; }
            t += Time.deltaTime; yield return null;
        }
        L($"scene over at {t:F1} s: {jumps} jumps of the player (largest {bigJump:F2} m) - {(jumps == 0 ? "one take, PASS" : "FAIL")}; {DiverIntro.Report}");
        // from here the probe alone drives the gun: a stray click on the desktop while it runs must not count as his shot
        wc.externalInput = true; wc.fireHeld = false; wc.aimHeld = false;
        yield return new WaitForSeconds(1.0f);
        L($"stage {md?.Current}, infiltrating {MissionDirector.Infiltrating}, stealth {EnemyAI.Stealth}; player at {pc.transform.position}, crouched {pc.crouch}, in water {pc.Swimming}");
        var men = EnemyAI.All.Where(e => e && !e.IsDead).ToList();
        L($"men alive {men.Count}: " + string.Join(", ", men.Select(e => $"{Vector3.Distance(e.transform.position, pc.transform.position):F0} m{(e.Posted ? " (roof)" : "")}{(e.Alerted ? " ALERTED" : "")}")));
        L($"squad ashore before the fight: {SquadManager.Mates.Count} mates, boat {(SquadManager.Instance && SquadManager.Instance.AssaultBoat ? "on the water" : "not yet")} - {(SquadManager.Mates.Count == 0 ? "PASS" : "FAIL")}");
        // how hidden is he: of the men, how many have a clear line to his crouched eye
        var eye = cam.transform.position; int clear = 0;
        foreach (var e in men) if (!Physics.Linecast(e.transform.position + Vector3.up * 1.6f, eye, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) clear++;
        L($"crouched behind the rock: {clear} of {men.Count} men have a clear line to his eye");
        // look at the line: what he sees from behind his rock
        var line = men.Count > 0 ? men.OrderBy(e => Vector3.Distance(e.transform.position, pc.transform.position)).First().transform.position : pc.transform.position + pc.transform.forward * 30f;
        Aim(rig, cam, line + Vector3.up * 1.2f);
        yield return new WaitForSeconds(0.5f);
        yield return Shot("infil_from_the_rocks.png");
        // from outside: the rock, the man behind it, the seawall
        yield return Outside(pc, "infil_behind_the_rock.png");
        L($"hiding place: {MissionDirector.HideReport}; ground {pc.transform.position.y - PlayerController.WaterLevel:F2} m above the water - {(pc.transform.position.y - PlayerController.WaterLevel < 1.0f ? "on the sand, PASS" : "up on the rocks, FAIL")}");
        L($"on him: {BodyGear.Stowed} gun(s) put away on his back, holding slot {wc.HeldSlot}; loadout second weapon {HeroRoster.SecondWeapon}, grenades kind {HeroRoster.Grenade}");
        L($"gear: {(wc.Gear ? wc.Gear.Describe() : "none")}");
        // the gear on the body: seen in third person (in first person the body only casts its shadow)
        wc.SetView(false); yield return null; yield return null;
        yield return Outside(pc, "infil_gear_back.png", -2.0f, 0.9f, 1.25f, 1.05f, 50f);
        yield return Outside(pc, "infil_gear_front.png", -0.4f, -1.9f, 1.3f, 0.95f, 50f);
        wc.SetView(true); yield return null;
        if (System.Environment.CommandLine.Contains("-hideonly")) { L("done (hide only)"); log.Close(); Application.Quit(); yield break; }
        // he waits, crouched and still, for 12 s: nobody may see him
        float worst = 0; for (float w = 0; w < 12f; w += Time.deltaTime) { foreach (var e in EnemyAI.All) if (e && !e.IsDead) worst = Mathf.Max(worst, e.Suspicion); worst = Mathf.Max(worst, Technical.Worry); yield return null; }
        bool unseen = MissionDirector.Infiltrating && !EnemyAI.All.Any(e => e && !e.IsDead && e.Alerted);
        L($"12 s crouched and still behind the rock: highest suspicion {worst:F2}, {(unseen ? "nobody has seen him - PASS" : "SEEN - FAIL")}");
        if (!unseen) L("  alerted: " + string.Join("; ", EnemyAI.All.Where(e => e && !e.IsDead && e.Alerted).Take(8).Select(e => $"{e.name} {Vector3.Distance(e.transform.position, pc.transform.position):F0} m, suspicion {e.Suspicion:F2}")) + $" (infiltrating {MissionDirector.Infiltrating})");

        // ---- his first shot starts the fight ----
        var target = EnemyAI.All.Where(e => e && !e.IsDead).OrderBy(e => Vector3.Distance(e.transform.position, pc.transform.position)).FirstOrDefault();
        wc.externalInput = true;
        if (target) Aim(rig, cam, target.transform.position + Vector3.up * 1.3f);
        yield return new WaitForSeconds(0.3f);
        float shotAt = Time.time; wc.fireHeld = true; yield return new WaitForSeconds(0.35f); wc.fireHeld = false;
        t = 0; while (MissionDirector.Infiltrating && t < 3f) { t += Time.deltaTime; yield return null; }
        int alerted = EnemyAI.All.Count(e => e && !e.IsDead && e.Alerted);
        L($"first shot: the fight {(MissionDirector.Infiltrating ? "has NOT begun - FAIL" : $"began {Time.time - shotAt:F1} s after it - PASS")}, {alerted} men alerted; stage {md.Current}");
        yield return Shot("infil_first_shot.png");
        // ---- the opening (owner's rule): eight men and one truck; the crew first, then the line; the boat as it breaks ----
        L($"opening: {MissionDirector.OpeningLog}; hold {MissionDirector.OpeningHold}");
        var lineMen = EnemyAI.All.Where(e => e && !e.IsDead && Vector3.Distance(e.transform.position, pc.transform.position) < 160f).ToList();
        var tk = Technical.All.FirstOrDefault(x => x && x.Posted);
        L($"on the Corniche at the start: {MissionDirector.OpeningMen} men of the first line, {Technical.All.Count(x => x)} truck(s) ({(tk ? "posted, ZU " + tk.AntiAircraft : "none posted")}) - {(MissionDirector.OpeningMen == 4 && tk ? "PASS" : "FAIL")}; within 125 m of the line now {EnemyAI.All.Count(e => e && !e.IsDead && Vector3.Distance(e.transform.position, tk ? tk.transform.position : pc.transform.position) < 125f)} men");
        if (tk) { yield return Outside2(cam, tk.transform.position + tk.transform.forward * 7f + tk.transform.right * 5f + Vector3.up * 2.4f, tk.transform.position + Vector3.up, "infil_truck_on_the_line.png"); }
        float fightAt = Time.time;
        var hpP0 = pc.GetComponent<PlayerHealth>(); if (hpP0) hpP0.invulnerable = true;
        yield return new WaitForSeconds(4f);
        string obj1 = TacticalHud.Instance ? TacticalHud.Instance.ObjectiveText : "";
        if (tk) { foreach (var c in new[] { tk.DriverCrew, tk.GunnerCrew }) if (c && !c.Dead) c.Hit(999f, c.transform.position + Vector3.up * 0.6f, Vector3.forward); }
        yield return new WaitForSeconds(1.5f);
        string obj2 = TacticalHud.Instance ? TacticalHud.Instance.ObjectiveText : "";
        L($"objective with the crew alive: \"{obj1}\"; after the crew: \"{obj2}\"; truck abandoned {(tk && tk.Abandoned)}");
        var spn = FindFirstObjectByType<EnemySpawner>(); int sentBefore = spn ? spn.Spawned : 0;
        foreach (var e in lineMen) if (e && !e.IsDead) e.Hit(999f, e.transform.position + Vector3.up, Vector3.forward);
        yield return new WaitForSeconds(2f);
        L($"the first line down: reinforcements sent meanwhile {(spn ? spn.Spawned : 0) - sentBefore} - {((spn ? spn.Spawned : 0) - sentBefore == 0 ? "PASS" : "FAIL")}; objective \"{(TacticalHud.Instance ? TacticalHud.Instance.ObjectiveText : "")}\"");
        t = 0; bool seenBoat = false, fortShot = false; int cshots = 0; float cineAt = -1;
        while (t < 150f)
        {
            t += Time.deltaTime;
            if (cineAt < 0 && MissionDirector.CineCam) cineAt = Time.time;      // the landing's cinematic has begun
            var sq = SquadManager.Instance;
            if (sq && sq.AssaultBoat && !seenBoat) { seenBoat = true; L($"the boat is called in {Time.time - fightAt:F0} s after the fight began, once the line broke - PASS"); }
            // the dig-in by the tall building: the player walked there (the probe's player does not walk)
            if (MissionDirector.FortifyAt is Vector3 fa && !MissionDirector.CineCam)
            {
                if (!fortShot) { fortShot = true; L("the landing done, the squad to dig in: " + MissionDirector.FortifyLog + $"; heavy battle yet {MissionDirector.HeavyBattle}, men of the counter-attack yet {MissionDirector.Wave2Total} - {(!MissionDirector.HeavyBattle && MissionDirector.Wave2Total == 0 ? "PASS" : "FAIL")}"); yield return Shot("infil_fortify_before.png"); }
                var pcf = FindFirstObjectByType<PlayerController>(); var ccf = pcf ? pcf.GetComponent<CharacterController>() : null;
                if (pcf && Vector3.Distance(pcf.transform.position, fa) > 5f) { if (ccf) ccf.enabled = false; pcf.transform.position = fa + Vector3.up * 0.1f; if (ccf) ccf.enabled = true; }
            }
            if (cineAt > 0 && cshots < 4 && Time.time - cineAt > 0.9f + cshots * 1.6f) { yield return Shot($"infil_boat_cine_{cshots + 1}.png"); cshots++; }
            if (cineAt > 0 && !MissionDirector.CineCam && MissionDirector.Wave2Total > 0) break;
            yield return null;
        }
        L($"the boat beached and its cinematic ran ({MissionDirector.BoatCineRuns}, {Time.time - cineAt:F1} s): squad ashore {SquadManager.Mates.Count} - {(MissionDirector.BoatCineRuns > 0 ? "PASS" : "FAIL")}");
        L($"the boat's spray thrown up as she grounded: {SquadManager.BoatSprayBursts} burst(s); the comrades' footsteps heard so far: {SquadMateAI.MateSteps} - {(SquadManager.BoatSprayBursts > 0 && SquadMateAI.MateSteps > 0 ? "PASS" : "FAIL")}");
        yield return new WaitForSeconds(1.5f);
        var shares = MissionDirector.Share.GroupBy(kv => kv.Value).OrderBy(g => g.Key).Select(g => $"{(g.Key == 0 ? "player" : "mate " + g.Key)} {g.Count()}");
        int mineN = MissionDirector.Share.Count(kv => kv.Value == 0); bool matesOk = MissionDirector.Share.Where(kv => kv.Value > 0).GroupBy(kv => kv.Value).All(g => g.Count() >= 1 && g.Count() <= 3);
        L($"the counter-attack: {MissionDirector.Wave2Total} men (level {Difficulty.Current}); shares {string.Join(", ", shares)} - {(MissionDirector.Wave2Total >= 10 && MissionDirector.Wave2Total <= 12 && matesOk && mineN >= 2 ? "PASS" : Difficulty.Current == Difficulty.Level.Advanced ? "FAIL" : "(other level)")}");
        L($"the heavy battle after the dig-in: {MissionDirector.HeavyBattle} ({MissionDirector.FortifyLog}) - {(MissionDirector.HeavyBattle && MissionDirector.FortifyLog.Contains("reached") ? "PASS" : "FAIL")}");
        L($"the first line was {MissionDirector.OpeningMen} men and the truck's 2: {MissionDirector.OpeningMen + 2} - {(MissionDirector.OpeningMen + 2 == 6 ? "PASS" : "FAIL")}");
        L($"stage {md.Current}; objective \"{(TacticalHud.Instance ? TacticalHud.Instance.ObjectiveText : "")}\"");
        yield return Shot("infil_wave2.png");
        // the dig-in itself (Dec 2026, the defects log: the 16 s below were watched while the squad was still running the
        // 100 m up from the boat, so "in cover 0" said nothing): wait for them at the building, then each man's arc
        {
            var sqm = SquadManager.Instance; float tw = 0;
            System.Func<int> arrived = () => SquadManager.Mates.Count(m => m && !m.IsDown && sqm && Vector3.Distance(m.transform.position, sqm.OrderPoint) < 16f);
            var phA = pc.GetComponent<PlayerHealth>();
            while (sqm && tw < 45f && arrived() < SquadManager.Mates.Count(m => m && !m.IsDown)) { if (phA && phA.Health < 60f) phA.Heal(100f); tw += Time.deltaTime; yield return null; }
            if (sqm)
            {
                var arcs = new System.Text.StringBuilder(); var yaws = new System.Collections.Generic.List<float>();
                foreach (var m in SquadManager.Mates.Where(m => m && !m.IsDown).OrderBy(m => m.SlotIndex))
                {
                    float y = Vector3.SignedAngle(sqm.HoldFacing, Vector3.ProjectOnPlane(m.transform.forward, Vector3.up), Vector3.up); yaws.Add(y);
                    arcs.Append($"{m.SlotIndex}: {Vector3.Distance(m.transform.position, sqm.OrderPoint):F0} m off, looking {y:F0} deg{(m.AtCover ? ", in cover" : "")}; ");
                }
                float spread = yaws.Count > 1 ? yaws.Max() - yaws.Min() : 0f;
                L($"the dig-in after {tw:F0} s: order {sqm.CurrentOrder}, wall behind {sqm.HoldWallBehind}; {arcs}spread of their arcs {spread:F0} deg (each turns to his man in a fight) - {(arrived() >= 2 ? "PASS" : "FAIL")}");
                // from above and behind the line, a camera of its own (the player's is in first person, the arms on it)
                var cm = Camera.main;
                if (cm)
                {
                    var og = new GameObject("probe overhead"); var oc = og.AddComponent<Camera>(); oc.CopyFrom(cm); oc.depth = cm.depth + 10;
                    var eyeAt = sqm.OrderPoint + sqm.HoldFacing * 14f + Vector3.up * 13f;          // from the street side, the wall behind them
                    og.transform.SetPositionAndRotation(eyeAt, Quaternion.LookRotation(sqm.OrderPoint - eyeAt));
                    yield return null; yield return Shot("infil_dug_in_above.png"); Destroy(og);
                }
            }
        }
        // the squad's fire discipline in the counter-attack: 16 s of their fight watched (the player held safe)
        {
            var ph0 = pc.GetComponent<PlayerHealth>(); int cs0 = SquadMateAI.CoverShots, cq0 = SquadMateAI.CqbShots, hc0 = SquadMateAI.HastyCovers;
            float tw2 = 0; int atCov = 0, samples = 0;
            while (tw2 < 16f)
            {
                if (ph0 && ph0.Health < 60f) ph0.Heal(100f);
                if (((int)(tw2 * 10)) % 5 == 0) foreach (var m in SquadManager.Mates) if (m && !m.IsDown) { samples++; if (m.AtCover) atCov++; }
                tw2 += Time.deltaTime; yield return null;
            }
            int mateKills = MissionDirector.Share.Count(kv => kv.Value > 0 && (!kv.Key || kv.Key.IsDead));
            L($"squad discipline (16 s): shots from cover {SquadMateAI.CoverShots - cs0}, close-contact shots {SquadMateAI.CqbShots - cq0}, held (in the open or moving) {SquadMateAI.HeldOpen}, held (player in line) {SquadMateAI.HeldPlayerInLine}, covers read off the ground {SquadMateAI.HastyCovers - hc0}; set in cover {atCov}/{samples} samples; mates' share down {mateKills} - {(SquadMateAI.CoverShots - cs0 > 0 ? "PASS" : "NO FIRE FROM COVER - FAIL")}");
            yield return Shot("infil_squad_cover.png");
        }
        // the rifle and his own trunk (Dec 2026, the defects log): in third person, at the ready, the view swung hard
        // across his body and back for 3 s - the rifle may not go into the plate carrier
        {
            var wcT = pc.GetComponent<WeaponController>(); var phT = pc.GetComponent<PlayerHealth>();
            if (wcT && rig)
            {
                wcT.SetView(false); yield return new WaitForSeconds(0.5f);
                PlayerBodyPose.GunTorsoClear = PlayerBodyPose.GunTorsoDeep = 9f; PlayerBodyPose.GunTorsoPushes = 0;
                yield return new WaitForSeconds(1f);
                float restClear = PlayerBodyPose.GunTorsoDeep; int restPush = PlayerBodyPose.GunTorsoPushes;
                L($"third person, at rest at the ready: the rifle {(restClear < 8f ? (restClear * 100f).ToString("F1") + " cm" : "-")} clear of his trunk, pushed on {restPush} frames (nearest at: {PlayerBodyPose.GunTorsoAt}) - {(restClear < 8f && restPush == 0 ? "PASS" : restClear >= 8f ? "NOT MEASURED" : "FAIL (pushed at rest: the trunk is drawn too big)")}");
                PlayerBodyPose.GunTorsoClear = PlayerBodyPose.GunTorsoDeep = 9f; PlayerBodyPose.GunTorsoPushes = 0; float yawBase = rig.yaw;
                for (float ts = 0; ts < 3f; ts += Time.deltaTime) { rig.yaw = yawBase + Mathf.Sin(ts * 2.4f) * 80f; if (phT && phT.Health < 60f) phT.Heal(100f); yield return null; }
                rig.yaw = yawBase;
                bool meas = PlayerBodyPose.GunTorsoClear < 8f;
                L($"third person, the view swung 80 deg either way for 3 s ({wcT.current}): the rifle clear of his trunk by {(meas ? (PlayerBodyPose.GunTorsoClear * 100f).ToString("F1") + " cm" : "- (not shouldered)")} at least (before the push {PlayerBodyPose.GunTorsoDeep * 100f:F1} cm), pushed out on {PlayerBodyPose.GunTorsoPushes} frames - {(!meas ? "NOT MEASURED" : PlayerBodyPose.GunTorsoClear > -0.03f ? "PASS" : "FAIL")}");
                yield return Shot("infil_rifle_swing.png");
                wcT.SetView(true); yield return null;
            }
        }
        foreach (var e in EnemyAI.All.ToList()) if (e && !e.IsDead && MissionDirector.Share.ContainsKey(e)) e.Hit(999f, e.transform.position + Vector3.up, Vector3.forward);
        t = 0; while (md.Current == MissionDirector.Stage.CornicheLine && t < 8f) { t += Time.deltaTime; yield return null; }
        L($"the counter-attack beaten: stage now {md.Current}, opening hold {MissionDirector.OpeningHold} - {(md.Current != MissionDirector.Stage.CornicheLine && !MissionDirector.OpeningHold ? "PASS" : "FAIL")}");
        yield return new WaitForSeconds(3f);
        yield return Shot("infil_squad_ashore.png");

        // ---- deep in the town: are the streets and the lanes still held the farther in he goes? ----
        var hpP = pc.GetComponent<PlayerHealth>(); if (hpP) hpP.invulnerable = true;
        var from = pc.transform.position; from.y = 0;
        L($"streets: {StreetGarrison.Summary}");
        L($"shops: {ShopFront.Summary}");
        var posts = StreetGarrison.Streets.SelectMany(st => st.posts.Where((q, i) => st.role[i] == 0)).ToList();
        int depthFails = 0;
        foreach (float depth in new[] { 70f, 120f, 170f, 220f, 270f })
        {
            var cand = posts.Where(q => { var f = q; f.y = 0; return Mathf.Abs(Vector3.Distance(f, from) - depth) < 20f; }).ToList();
            if (cand.Count == 0) { L($"depth {depth:F0} m: no post that far in"); continue; }
            var post = cand[Random.Range(0, cand.Count)];
            Vector3 stand = post;
            for (int k = 0; k < 12; k++)
            {
                float a = Random.value * 360f * Mathf.Deg2Rad;
                if (UnityEngine.AI.NavMesh.SamplePosition(post + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 18f, out var nh, 3f, UnityEngine.AI.NavMesh.AllAreas) && nh.position.y < 1.6f) { stand = nh.position; break; }
            }
            var cc = pc.GetComponent<CharacterController>(); if (cc) cc.enabled = false; pc.transform.position = stand + Vector3.up * 0.1f; if (cc) cc.enabled = true;
            pc.crouch = false;
            yield return new WaitForSeconds(9f);
            var me = pc.transform.position;
            int g60 = 0, g110 = 0, all60 = 0, alleys = 0;
            foreach (var st in StreetGarrison.Streets)
                foreach (var m in st.man)
                {
                    if (!m || m.IsDead) continue; float d = Vector3.Distance(m.transform.position, me);
                    if (d < 60f) g60++; if (d < 110f) { g110++; if (st.alley) alleys++; }
                }
            foreach (var e in EnemyAI.All) if (e && !e.IsDead && Vector3.Distance(e.transform.position, me) < 60f) all60++;
            bool ok = g110 >= 8;
            if (!ok) depthFails++;
            L($"depth {depth:F0} m in: garrison men within 60 m {g60}, within 110 m {g110} ({alleys} of them in lanes); all men within 60 m {all60}; standing {StreetGarrison.Alive}, stood down {StreetGarrison.Recycled} - {(ok ? "PASS" : "THIN - FAIL")}");
            if (depth == 170f || depth == 270f)
            {
                var near = EnemyAI.All.Where(e => e && !e.IsDead).OrderBy(e => Vector3.Distance(e.transform.position, me)).FirstOrDefault();
                if (near) Aim(rig, cam, near.transform.position + Vector3.up * 1.2f);
                yield return new WaitForSeconds(0.4f);
                yield return Shot($"infil_deep_{depth:F0}.png");
            }
        }
        L($"deep in the town: {(depthFails == 0 ? "held all the way in - PASS" : $"{depthFails} thin place(s) - FAIL")}");
        L($"streets after the walk: {StreetGarrison.Summary}");

        // ---- the side tasks: captives and an ammunition store ----
        L($"side tasks: {SideTasks.Summary}");
        void Put(Vector3 at) { var c2 = pc.GetComponent<CharacterController>(); if (c2) c2.enabled = false; pc.transform.position = at + Vector3.up * 0.05f; if (c2) c2.enabled = true; }
        void ClearRound(Vector3 at, float r) { foreach (var e in EnemyAI.All.ToList()) if (e && !e.IsDead && Vector3.Distance(e.transform.position, at) < r) e.Hit(999f, e.transform.position + Vector3.up, Vector3.forward); }
        if (SideTasks.RoomSpots.Count > 0)
        {
            var room = SideTasks.RoomSpots[0]; var door = SideTasks.RoomDoors[0];
            var outside = door + (door - room).normalized * 2.5f; outside.y = room.y;
            Put(outside); yield return new WaitForSeconds(2.5f);
            ClearRound(room, 12f); yield return new WaitForSeconds(1.5f);
            { var inward = room - door; inward.y = 0; inward.Normalize(); yield return View(door + inward * 0.4f + Vector3.up * 1.7f, room + Vector3.up * 0.5f, "infil_task_captives.png", 62f); }
            Put(room + (door - room).normalized * 1.2f); yield return new WaitForSeconds(0.6f);
            ClearRound(room, 9f); yield return new WaitForSeconds(0.4f);
            int before = SideTasks.Freed; SideTasks.ProbePress = true; yield return new WaitForSeconds(2.5f);
            L($"captives: {SideTasks.Freed - before} freed with E (killed so far {SideTasks.Killed}) - {(SideTasks.Freed > before ? "PASS" : "FAIL")}");
        }
        else L("captives: no room was set - FAIL");
        if (SideTasks.StoreSpots.Count > 0)
        {
            var store = SideTasks.StoreSpots[0];
            Put(store + Vector3.forward * 1.8f); yield return new WaitForSeconds(0.5f);
            ClearRound(store, 15f);
            wc.SetView(false); Aim(rig, cam, store); yield return null; yield return null;
            yield return Outside(pc, "infil_task_store.png", -3.5f, 1.5f, 2.2f, 0.4f, 55f, 1.8f);
            wc.SetView(true);
            SideTasks.ProbeHold = true; yield return new WaitForSeconds(2.4f); SideTasks.ProbeHold = false;
            // get clear and watch it go
            Vector3 safe = store; for (int k2 = 0; k2 < 16; k2++) { var d2 = Quaternion.Euler(0, k2 * 22.5f, 0) * Vector3.forward; if (UnityEngine.AI.NavMesh.SamplePosition(store + d2 * 28f, out var nh2, 3f, UnityEngine.AI.NavMesh.AllAreas)) { safe = nh2.position; break; } }
            Put(safe); Aim(rig, cam, store + Vector3.up); float hp0 = hpP ? hpP.Health : 0;
            yield return new WaitForSeconds(6.1f); yield return Shot("infil_task_store_blown.png");
            yield return new WaitForSeconds(2.5f);
            L($"ammunition store: blown {SideTasks.CachesBlown} (charge set with E held 2.4 s, watched from {Vector3.Distance(safe, store):F0} m) - {(SideTasks.CachesBlown > 0 ? "PASS" : "FAIL")}");
        }
        else L("ammunition store: none was set - FAIL");

        // ---- a street that loses its men falls back and calls for help ----
        // a street that called a moment ago may not call again for a while (the game's own rule): the street is broken
        // once a call is free, so the test sees the call and not the wait - and it is chosen after the wait (Dec 2026: the
        // one chosen before had broken on its own under the squad's fire while the test waited)
        {
            float cw = 0; while (StreetGarrison.CallIn > 0 && cw < 80f) { cw += Time.deltaTime; yield return null; }
            if (cw > 0.5f) L($"(waited {cw:F0} s for the help calls' pause to end; calls so far {StreetGarrison.Calls})");
        }
        var street = StreetGarrison.Streets.Where(st => !st.fellBack && Enumerable.Range(0, st.Men).Count(i => st.man[i] && !st.man[i].IsDead && st.role[i] == 0) >= 2
                                                       && st.man.Count(m => m && !m.IsDead) > Mathf.Max(2, Mathf.CeilToInt(st.Men * 0.4f)) - st.Down + 1).OrderBy(st => st.man.Where(m => m).Min(m => Vector3.Distance(m.transform.position, pc.transform.position))).FirstOrDefault();
        if (street != null)
        {
            var standing = street.man.Where(m => m && !m.IsDead).ToList();
            var near = standing.OrderBy(m => Vector3.Distance(m.transform.position, pc.transform.position)).First().transform.position;
            if (UnityEngine.AI.NavMesh.SamplePosition(near + (pc.transform.position - near).normalized * 22f, out var nh3, 4f, UnityEngine.AI.NavMesh.AllAreas)) Put(nh3.position);
            int fb0 = EnemyAI.FellBack, in0 = EnemyAI.WentIn, calls0 = StreetGarrison.Calls, tech0 = EnemyThreats.CalledTechnicals;
            int kill = Mathf.Max(2, Mathf.CeilToInt(street.Men * 0.4f)) - street.Down;
            // the roof and the room men first, then the ground men - never the last two of those (they are the ones to watch)
            var order = Enumerable.Range(0, street.Men).Where(i => street.man[i] && !street.man[i].IsDead).OrderBy(i => street.role[i] == 0 ? 1 : 0).Select(i => street.man[i]).ToList();
            int ground = order.Count(m => street.role[System.Array.IndexOf(street.man, m)] == 0);
            foreach (var m in order.Take(Mathf.Clamp(kill, 0, order.Count - 1))) m.Hit(999f, m.transform.position + Vector3.up, Vector3.forward);
            yield return new WaitForSeconds(5f);
            L($"street \"{street.name}\" lost {street.Down} of {street.Men}: {EnemyAI.FellBack - fb0} fell back ({EnemyAI.WentIn - in0} into buildings so far), help called {StreetGarrison.Calls - calls0} - {(EnemyAI.FellBack > fb0 ? "PASS" : "FAIL")}");
            float tw = 0; while (EnemyThreats.CalledTechnicals == tech0 && tw < 30f) { tw += Time.deltaTime; yield return null; }
            L($"help: {(EnemyThreats.CalledTechnicals > tech0 ? $"a pickup came {tw + 5f:F0} s after the street broke, {EnemyThreats.CalledRiders} men with the pickups so far - PASS" : "no pickup came within 35 s - FAIL")}; went into buildings {EnemyAI.WentIn - in0}");
            var tech = FindObjectsByType<Technical>(FindObjectsSortMode.None).Where(t => t.name.Contains("called")).OrderBy(t => Vector3.Distance(t.transform.position, pc.transform.position)).FirstOrDefault();
            if (tech) { yield return new WaitForSeconds(4f); Aim(rig, cam, tech.transform.position + Vector3.up); yield return new WaitForSeconds(0.3f); yield return Shot("infil_task_reinforcement.png"); }
        }
        else L("fall back: no street with men standing near - FAIL");
        L($"streets at the end: {StreetGarrison.Summary}");

        // ---- the pause menu brings the march back ----
        GameStart.OpenPauseMenu(false);
        yield return new WaitForSecondsRealtime(1.5f);
        bool pausePlay = MenuMusic.Playing;
        yield return Shot("infil_pause.png");
        GameStart.ClosePauseMenu();
        yield return new WaitForSecondsRealtime(2.5f);
        L($"pause menu: menu music {(pausePlay ? "plays" : "SILENT")}; after resuming it is {(MenuMusic.Playing ? "STILL ON" : "faded out")} - {(pausePlay && !MenuMusic.Playing ? "PASS" : "FAIL")}");
        L($"armouries: {EnemyThreats.ArmouryLog}");
        L($"alleys: infantry waves {EnemyThreats.AlleyWaves} ({EnemyThreats.AlleyWaveMen} men), mines laid {EnemyThreats.MinesLaid}; {EnemyThreats.AlleyStreetTime:F0} s in the streets, held (fight already round him) {EnemyThreats.AlleyWaveHeld}, no room {EnemyThreats.AlleyWaveNoRoom}");
        L($"city cars: {CityCars.Saloons} saloons ({CityCars.Overturned} on their roofs), {CityCars.Refitted} cabins refitted");
        L($"roles: machine guns {EnemyThreats.MachineGunners}, snipers {EnemyThreats.Snipers}, RPG {EnemyThreats.RpgMen}; car bombs sent {EnemyThreats.CarBombsSent}");
        L($"grip: {wc.View.ArmsDebug()}");
        L($"no-clip: pushes {NoClip.Pushes} (deepest {NoClip.Deepest:F2} m), vehicles placed {Clearance.Checked} (moved {Clearance.Moved}, no room {Clearance.NotFound}), door leaves stopped {BuildingDoor.Stopped}");
        L($"sea: surf lattice {SeaSurf.Lattice} points, {SeaSurf.Vertices} vertices, {SeaSurf.ShorePoints} shore points; out of the water {WetFx.Exits} time(s), wettest {WetFx.MaxSoak:F2}, most lens drops {WetFx.MaxDrops} - {(SeaSurf.Vertices > 0 && WetFx.Exits > 0 && WetFx.MaxDrops > 0 ? "PASS" : "FAIL")}");
        L($"stage music: started {StageMusic.Starts}, playing {StageMusic.Playing}; stage report: {StageReport.LastLog}");
        L("done"); log.Close();
        Application.Quit();
    }

    static void Aim(ThirdPersonCamera rig, Camera cam, Vector3 at)
    {
        if (!rig) return; var d = at - cam.transform.position;
        rig.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; rig.pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
    }

    IEnumerator View(Vector3 from, Vector3 at, string file, float fov)
    {
        yield return new WaitForEndOfFrame();
        var go = new GameObject("probe cam"); var c = go.AddComponent<Camera>(); c.CopyFrom(Camera.main); c.enabled = false; c.fieldOfView = fov; c.nearClipPlane = 0.05f;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; c.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
    }

    IEnumerator Outside(PlayerController pc, string file) => Outside(pc, file, -6f, 3f, 4.5f, 0.6f, 55f, 6f);
    // from a camera 'back' metres along his facing (negative: behind him), 'side' to his right, 'up' high, looking at
    // him at 'lookUp' over his feet
    IEnumerator Outside(PlayerController pc, string file, float back, float side, float up, float lookUp, float fov, float lookAhead = 0f)
    {
        yield return new WaitForEndOfFrame();
        var main = Camera.main; var go = new GameObject("probe cam"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.enabled = false; c.fieldOfView = fov;
        var p = pc.transform.position; var f = pc.transform.forward;
        go.transform.position = p + f * back + Vector3.up * up + pc.transform.right * side; go.transform.LookAt(p + f * lookAhead + Vector3.up * lookUp);
        var rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; c.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
    }
}
