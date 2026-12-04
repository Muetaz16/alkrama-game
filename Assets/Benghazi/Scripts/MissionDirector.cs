using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Sustained Multi-Phase Story Mission: "فجر المنارة — الجزء الأول" (Dawn of the Lighthouse — Part 1)
// Designed as a long, intense multi-weapon urban assault (AK-47, PKM Medium MG, SVD Dragunov, RPG-7, Smoke & Flash)
// across 6 fortified sectors of Benghazi Corniche & Al-Sabri — NO premature "district liberated" banner after 2 streets.
public class MissionDirector : MonoBehaviour
{
    public enum Stage { Idle, IntroCine, Infiltration, Overwatch, HeroSwitch, CornicheLine, SabriStreets, BuildingClearing, ZawiyaStrongpoint, LighthouseBattle, PartComplete }
    public Stage Current { get; private set; } = Stage.Idle;
    static MissionDirector activeInst;
    // The opening on the Corniche (owner's rule): eight men and one truck with its gun, no more - nothing else is posted
    // or sent until the squad is ashore. Then the defence: ten to twelve men (advanced fighter) from four directions,
    // two or three for each man of the squad, the rest the player's (Share: the enemy -> 0 the player, 1..3 a mate).
    public static bool OpeningHold, CineCam;
    /// <summary>The heavy battle has begun: the beach and the Corniche taken, the squad ashore and dug in beside a tall
    /// building - only now the counter-attack, the BTR and the helicopter (BattleSupport keys off this).</summary>
    public static bool HeavyBattle;
    /// <summary>Where the squad digs in on the Corniche (the foot of a tall building), while it is being reached.</summary>
    public static Vector3? FortifyAt;
    public static string FortifyLog = "";
    public static readonly Dictionary<EnemyAI, int> Share = new Dictionary<EnemyAI, int>();
    public static int OpeningMen, OpeningPurged, Wave2Total, Wave2Mine, BoatCineRuns; public static string OpeningLog = "";
    Technical openingTech; Vector3 seaDirF, lineAtF; bool boatCineDone; readonly List<EnemyAI> wave2 = new List<EnemyAI>(), firstLine = new List<EnemyAI>(); readonly List<Vector3> wave2At = new List<Vector3>();
    public static bool Infiltrating;                // the start of the story: the player creeping up behind the rocks, the enemy unaware
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Infiltrating = false; EnemyAI.Stealth = false; }
    // for the support of the commandos (BattleSupport): where the story began, where it is going, how far along it is
    public static MissionDirector Active => activeInst;
    public Vector3 StartGround => startGroundPos;
    public Vector3 LighthouseAt => lighthousePos;
    public Vector3 ZawiyaAt => zawiyaPos;
    /// <summary>0 at the Corniche where the story starts, 1 at the lighthouse: how far along the axis of the attack a point is.</summary>
    public float Progress(Vector3 p) { var ax = lighthousePos - startGroundPos; ax.y = 0; float L = ax.magnitude; if (L < 1f) return 0f; return Vector3.Dot(p - startGroundPos, ax / L) / L; }
    public static bool IsCinematicActive => activeInst && (activeInst.Current == Stage.IntroCine || activeInst.Current == Stage.HeroSwitch);

    PlayerController pc; WeaponController wc; ThirdPersonCamera rig; PlayerHealth ph; EnemySpawner spawner;
    Vector3 startGroundPos, lighthousePos, breachPos1, breachPos2, zawiyaPos, overwatchPos;
    bool missionRunning;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        if (FindFirstObjectByType<MissionDirector>() || !FindFirstObjectByType<PlayerController>()) return;
        if (System.Environment.CommandLine.Contains("-autotest") && !System.Environment.CommandLine.Contains("-mission")) return;
        new GameObject("Mission Director").AddComponent<MissionDirector>();
    }

    void Start()
    {
        activeInst = this;
        pc = FindFirstObjectByType<PlayerController>();
        wc = pc ? pc.GetComponent<WeaponController>() : null;
        ph = pc ? pc.GetComponent<PlayerHealth>() : null;
        rig = FindFirstObjectByType<ThirdPersonCamera>();
        spawner = FindFirstObjectByType<EnemySpawner>();
        if (pc) startGroundPos = pc.transform.position;
        LocateLandmarks();
    }

    void LocateLandmarks()
    {
        lighthousePos = startGroundPos + Vector3.forward * 165f;
        foreach (var go in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (go.name.ToLowerInvariant().Contains("lighthouse")) { lighthousePos = go.position; break; }

        Vector3 toLh = lighthousePos - startGroundPos; toLh.y = 0;
        if (toLh.sqrMagnitude < 1f) toLh = Vector3.forward;
        toLh.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, toLh);

        var d1 = BuildingDoor.Nearest(startGroundPos + toLh * 75f, 180f);
        breachPos1 = d1 ? d1.Centre : Vector3.Lerp(startGroundPos, lighthousePos, 0.45f);
        var d2 = BuildingDoor.Nearest(startGroundPos + toLh * 115f + side * 35f, 180f);
        breachPos2 = (d2 && d2 != d1) ? d2.Centre : Vector3.Lerp(startGroundPos, lighthousePos, 0.68f) + side * 24f;
        zawiyaPos = lighthousePos - toLh * 38f - side * 22f;

        overwatchPos = startGroundPos - toLh * 14f + Vector3.up * 6.5f;
        if (Physics.Raycast(overwatchPos + Vector3.up * 12f, Vector3.down, out var h, 24f)) overwatchPos = h.point + Vector3.up * 0.1f;
        else overwatchPos = startGroundPos + Vector3.up * 0.1f;
    }

    public void StartSelectedMission(int startPhase = 1)
    {
        if (missionRunning) return;
        LocateLandmarks();
        if (HeroRoster.Mode == HeroRoster.MissionMode.FreeAssault)
        {
            missionRunning = true;
            Current = Stage.CornicheLine;
            if (spawner) spawner.storyControlled = false;
            if (SquadManager.Instance && pc) SquadManager.Instance.SpawnSelectedSquad(pc.transform.position, pc.transform.forward);
            if (TacticalHud.Instance)
            {
                TacticalHud.Instance.ObjectiveText = Loc.T("مناوشة حرة — كورنيش بنغازي والصابري", "SKIRMISH — BENGHAZI CORNICHE & AL-SABRI");
                TacticalHud.Instance.Waypoint = lighthousePos;
            }
            var lead = SquadManager.Instance ? SquadManager.Instance.GetLeadSpeaker() : null;
            TacticalHud.PostRadio(lead != null ? lead.DisplayName : Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                Loc.T("زورق المغاوير وصل الشاطئ! الفرقة الرباعية تندفع من الصخور نحو الكورنيش — اشتباك حر وتغطية متبادلة!",
                      "Commando RHIB landed on the beach! 4-man fireteam pushing up from the coastal rocks — free-fire doctrine!"));
            return;
        }

        missionRunning = true;
        if (spawner) spawner.storyControlled = true;
        StartCoroutine(RunStoryPartOne(Mathf.Clamp(startPhase, 1, 6)));
    }

    IEnumerator RunStoryPartOne(int startPhase)
    {
        var hud = TacticalHud.Instance;
        var cam = Camera.main;
        Vector3 toLh = lighthousePos - startGroundPos; toLh.y = 0;
        if (toLh.sqrMagnitude < 1f) toLh = Vector3.forward;
        toLh.Normalize();

        if (startPhase <= 1)
        {
            // ---- PHASE 0: Cinematic Dawn Briefing ----
            Current = Stage.IntroCine;
            // the enemy does not know he is coming: nobody fires a shot or a rocket during the briefing either
            Infiltrating = true; EnemyAI.Stealth = true;
            if (hud) { hud.ObjectiveText = Loc.T("نمط القصة: فجر المنارة (الجزء الأول)", "STORY MODE: DAWN OF THE LIGHTHOUSE (PART 1)"); hud.Waypoint = null; }
            // nobody on the seafront knows he is coming: the men already in the district (the garrisons of the streets)
            // are as unaware of him as the first line is; the first line is posted before he comes ashore
            foreach (var e in EnemyAI.All) if (e && !e.IsDead) e.Unaware();
            var rockSpot = InfiltrationStart(toLh, out var seaDir);
            Vector3 lineAt = startGroundPos + toLh * 52f;
            // the first line (the owner's rule): six men in all, and the player fights them alone - four on the line (the
            // lookout on the roof among them, past beginner) and the truck's driver and gunner; the truck has a twin
            // 23 mm on it, parked with them broadside to the beach - nothing else on this stretch of the seafront
            int sentries = 4;
            bool lookout = Difficulty.Current != Difficulty.Level.Beginner;
            OpeningHold = true; Share.Clear(); lineAtF = lineAt; seaDirF = seaDir; boatCineDone = false;
            StreetGarrison.HoldAt = lineAt; StreetGarrison.HoldRadius = 125f; StreetGarrison.ClearHold();
            var beforeLine = new HashSet<EnemyAI>(AllMen());
            int onGuard = spawner ? spawner.SpawnSentries(lineAt, sentries - (lookout ? 1 : 0), 34f, rockSpot) : 0;
            // (a post with no room for a man: the missing ones put elsewhere on the line, so it is six every time)
            for (int k = 0; spawner && k < 4 && AllMen().Count(e => e && !beforeLine.Contains(e)) < sentries; k++)
                onGuard += spawner.SpawnSentries(lineAt, sentries - AllMen().Count(e => e && !beforeLine.Contains(e)), 40f + k * 8f, rockSpot);
            // (and never more: a second call may post a second lookout on a roof - the extra ones go, the lowest first)
            foreach (var extra in AllMen().Where(e => e && !beforeLine.Contains(e)).OrderByDescending(e => e.transform.position.y).Skip(sentries).ToList())
            { extra.gameObject.SetActive(false); Destroy(extra.gameObject); onGuard--; }
            openingTech = EnemyThreats.Instance ? EnemyThreats.Instance.PlaceTechnical(lineAt + toLh * 9f, rockSpot, true) : null;
            // the first line is the men just posted; anyone else on this stretch of the seafront is taken away, so the
            // eight (and the truck's two) are all there is until the squad lands
            firstLine.Clear(); OpeningPurged = 0;
            foreach (var e in AllMen())
            {
                if (!e || e.IsDead) continue;
                if (!beforeLine.Contains(e)) { firstLine.Add(e); continue; }
                if (Vector3.Distance(e.transform.position, lineAt) < 125f) { e.gameObject.SetActive(false); Destroy(e.gameObject); OpeningPurged++; }
            }
            OpeningMen = firstLine.Count;
            OpeningLog = $"first line {OpeningMen} men (asked {sentries}), truck {(openingTech ? "parked" : "none")}, {StreetGarrison.HeldBack} street men held back, {OpeningPurged} others taken off the seafront";
            Debug.Log("[mission] " + OpeningLog);
            Debug.Log($"[mission] infiltration: the player behind the rocks at {rockSpot}, the first line {onGuard} men round {lineAt}");

            // the opening scene: in from the sea as a combat swimmer, kit off on the beach, up to the rocks, a look
            // round - one take with his own body (DiverIntro). The player has the controls at the end of it.
            var intro = pc ? DiverIntro.Play(pc, wc, rig, rockSpot, seaDir, lineAt) : null;
            while (intro && !intro.Done) yield return null;

            // ---- PHASE 1: Infiltration behind the shore rocks - the player opens the fight ----
            // Owner's rule: nobody starts a battle standing alone on the open promenade before his boat has come in -
            // that is suicide. He comes ashore first and alone, crouched behind the boulders of the beach under the
            // seawall, the first line on the Corniche not knowing he is there. He creeps up behind the rocks, looks,
            // and decides when to go up onto the promenade and fire. The fight begins when HE fires (or when a man
            // spots him - see EnemyAI.Stealth); only then does the commando boat run in from the open sea.
            Current = Stage.Infiltration;
            CheckpointSystem.SavePhase(1, "المرحلة 1/6 — التسلل خلف صخور الشاطئ وكسر الخط الأول", "PHASE 1/6 — INFILTRATE THE SHORE ROCKS & BREAK THE FIRST LINE", ph ? ph.Kills : 0);
            // he is where the scene left him; only if it could not run (no way in from the sea) is he put there
            if (!intro || pc && Vector3.Distance(pc.transform.position, rockSpot) > 3f) TeleportPlayer(rockSpot, toLh);
            else if (ph && pc) ph.SetCheckpointSpawn(pc.transform.position, pc.transform.rotation);
            if (pc) { pc.prone = false; pc.crouch = true; pc.externalInput = false; pc.frozen = false; pc.moveInput = Vector2.zero; }
            if (wc) { wc.externalInput = false; wc.frozen = false; }
            if (rig) rig.externalInput = false;

            int startKills = ph ? ph.Kills : 0;
            StageReport.Ensure(); StageStats.Begin(1);
            Infiltrating = true; EnemyAI.Stealth = true;
            TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                Loc.T("الزورق لن يقترب قبل أن تفتح له الطريق. تسلّل منخفضًا خلف صخور الشاطئ، راقب خط الكورنيش، واختر لحظتك — أنت من يبدأ المعركة.",
                      "The boat won't come in until you open the way. Stay low behind the shore rocks, watch the Corniche line and pick your moment - you start this fight."));

            float infilStart = Time.time; bool spotted = false;
            while (true)
            {
                bool loud = WeaponController.LastShotTime > infilStart && WeaponController.LastShotHeard > 20f;
                EnemyAI spotter = null; float worry = 0f;
                foreach (var e in EnemyAI.All)
                {
                    if (!e || e.IsDead) continue;
                    worry = Mathf.Max(worry, e.Suspicion);
                    if (e.Alerted && !spotter) spotter = e;
                }
                if (loud || spotter) { spotted = !loud; break; }
                if (hud)
                {
                    int left = firstLine.Count(e => e && !e.IsDead);
                    string state = worry < 0.05f ? Loc.T("لم يُكشف أمرك", "undetected") : worry < 0.55f ? Loc.T("أحدهم يتلفّت نحوك", "someone is looking your way") : Loc.T("يكاد يراك — انخفض!", "he has almost seen you - get down!");
                    hud.ObjectiveText = Loc.T($"التسلل: {state} · {left} على خط الكورنيش",
                                              $"PHASE 1/6 — INFILTRATION: {state} · {left} on the Corniche line");
                    hud.Waypoint = lineAt;
                }
                yield return null;
            }
            Infiltrating = false; EnemyAI.Stealth = false;
            // the shots carry along the whole seafront: every man on this stretch of the Corniche knows roughly where they came from
            int roused = 0;
            if (pc) foreach (var e in EnemyAI.All)
                if (e && !e.IsDead && !e.Alerted && Vector3.Distance(e.transform.position, lineAt) < 90f)
                { var r = Random.insideUnitCircle * 7f; e.Alert(pc.transform.position + new Vector3(r.x, 0, r.y)); roused++; }
            Debug.Log($"[mission] the fight begins after {Time.time - infilStart:F0} s of infiltration: {(spotted ? "the player was spotted" : "the player opened fire")}, {roused} more men roused");
            TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                spotted ? Loc.T("كُشف أمرك! قاتل من خلف الصخور — الزورق ينطلق إليك الآن!", "You've been spotted! Fight from the rocks - the boat is on its way!")
                        : Loc.T("بدأ الاشتباك! أحسنت الضربة الأولى — الزورق ينطلق إليك الآن، اصمد حتى نصل!", "Contact! Good first strike - the boat is coming in now, hold until we reach you!"));
            StartCoroutine(OpeningBoat(toLh, spotted));

            // ---- the first line: the truck's crew first, then the eight; the gun taken as the boat comes in ----
            // no reinforcements: what is on the Corniche is all there is until the squad lands
            while (!boatCineDone)
            {
                int left = firstLine.Count(e => e && !e.IsDead);
                bool crew = openingTech && !openingTech.Wrecked && !openingTech.Abandoned && (openingTech.DriverCrew && !openingTech.DriverCrew.Dead || openingTech.GunnerCrew && !openingTech.GunnerCrew.Dead);
                if (hud)
                {
                    if (crew) { hud.ObjectiveText = Loc.T("المرحلة 1/6 — حيّد سائق ورامي العربة المسلحة أولًا", "PHASE 1/6 — TAKE OUT THE TRUCK'S DRIVER AND GUNNER FIRST"); hud.Waypoint = openingTech.transform.position; }
                    else if (left > 0) { hud.ObjectiveText = Loc.T($"المرحلة 1/6 — اشتبك مع الخط الأول ({OpeningMen - left} / {OpeningMen})", $"PHASE 1/6 — ENGAGE THE FIRST LINE ({OpeningMen - left} / {OpeningMen})"); hud.Waypoint = lineAt; }
                    else if (openingTech && openingTech.Abandoned && !MountedGun.On) { hud.ObjectiveText = Loc.T("المرحلة 1/6 — سيطر على مدفع العربة [E] وغطِّ نزول الرفاق", "PHASE 1/6 — TAKE THE TRUCK'S GUN [E] AND COVER THE LANDING"); hud.Waypoint = openingTech.transform.position; }
                    else { hud.ObjectiveText = Loc.T("المرحلة 1/6 — الزورق يقترب: غطِّ نزول الرفاق", "PHASE 1/6 — THE BOAT IS COMING IN: COVER THE LANDING"); hud.Waypoint = startGroundPos; }
                }
                yield return null;
            }
            // (no report here: the counter-attack follows the landing at once; stages 1 and 2 are weighed together)
        }
        else
        {
            // Resuming directly from saved Checkpoint (Phases 2..6): deploy player + 3 commandos cleanly at that sector!
            Vector3 resumeAnchor = startPhase == 2 ? startGroundPos
                                 : startPhase == 3 ? startGroundPos + toLh * 52f
                                 : startPhase == 4 ? breachPos1 - toLh * 20f
                                 : startPhase == 5 ? zawiyaPos - toLh * 24f
                                 : lighthousePos - toLh * 42f;
            if (NavMesh.SamplePosition(resumeAnchor, out var rnh, 18f, NavMesh.AllAreas)) resumeAnchor = rnh.position + Vector3.up * 0.1f;
            else resumeAnchor = startGroundPos;
            TeleportPlayer(resumeAnchor, toLh);
            if (pc) { pc.externalInput = false; pc.frozen = false; }
            if (wc) { wc.externalInput = false; wc.frozen = false; wc.switchTo = HeroRoster.StartWeapon; }
            if (rig) rig.externalInput = false;
            if (SquadManager.Instance) SquadManager.Instance.SpawnSelectedSquad(resumeAnchor, toLh);
        }

        // ---- PHASE 2: Corniche Seafront & Roundabout Line ----
        if (startPhase <= 2)
        {
            Current = Stage.CornicheLine;
            CheckpointSystem.SavePhase(2, "المرحلة 2/6 — الدفاع عن الكورنيش والسيطرة عليه", "PHASE 2/6 — DEFEND AND HOLD THE CORNICHE", ph ? ph.Kills : 0);
            if (startPhase == 2) { StageReport.Ensure(); StageStats.Begin(2); }
            yield return DefendCorniche(toLh);
            yield return StageEnd(2, startPhase <= 1 ? Loc.T("المرحلتان 1–2/6 — التسلل، كسر الخط الأول، والدفاع عن الكورنيش", "PHASES 1–2/6 — INFILTRATION, THE FIRST LINE, HOLDING THE CORNICHE")
                                                    : Loc.T("المرحلة 2/6 — الدفاع عن الكورنيش والسيطرة عليه", "PHASE 2/6 — DEFEND AND HOLD THE CORNICHE"), startPhase <= 1 ? 1 : 2);
        }

        // ---- PHASE 3: Al-Sabri Street Ambush ----
        if (startPhase <= 3)
        {
            Current = Stage.SabriStreets;
            CheckpointSystem.SavePhase(3, "المرحلة 3/6 — التوغّل في شوارع الصابري ومقاومة الكمائن", "PHASE 3/6 — PUSH INTO AL-SABRI STREETS", ph ? ph.Kills : 0);
            yield return RunCombatPhase(3, 6, breachPos1 - toLh * 15f, 10, 24f,
                Loc.T("المرحلة 3/6 — التوغّل في شوارع الصابري ومقاومة الكمائن", "PHASE 3/6 — PUSH INTO AL-SABRI STREETS"),
                Loc.T("سالم عفاريت", "Salem Afarit"),
                Loc.T("الشوارع ملغّمة بالكمائن والقناصة! استعمل قاذف RPG-7 [3] لتدمير تجمعات العدو!",
                      "Streets are crawling with ambushes! Use RPG-7 [3] to shatter fortified pockets!"));
        }

        // ---- PHASE 4: Dual Building Breach & Interior Clearing ----
        if (startPhase <= 4)
        {
            Current = Stage.BuildingClearing;
            CheckpointSystem.SavePhase(4, "المرحلة 4/6 — اقتحام وتطهير مباني الصابري من الداخل", "PHASE 4/6 — BREACH & CLEAR AL-SABRI BUILDINGS", ph ? ph.Kills : 0);
            yield return RunCombatPhase(4, 6, breachPos1, 8, 42f,
                Loc.T("المرحلة 4/6 — اقتحام وتطهير مباني الصابري من الداخل", "PHASE 4/6 — BREACH & CLEAR AL-SABRI BUILDINGS"),
                Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                Loc.T("اقترب من الباب وافتحه بـ [E مطولاً] أو اكسره بـ [F] وارمِ فلاش [7] — العدو متحصّن بالداخل!",
                      "Hold [E] or kick breach [F], then flash [7] — hostiles waiting inside!"),
                preferInteriors: true);
        }

        // ---- PHASE 5: Zawiya & Second Sector Strongpoint ----
        if (startPhase <= 5)
        {
            Current = Stage.ZawiyaStrongpoint;
            CheckpointSystem.SavePhase(5, "المرحلة 5/6 — اختراق معقل الزاوية والتفافات العدو", "PHASE 5/6 — BREAK THE ZAWIYA STRONGPOINT", ph ? ph.Kills : 0);
            yield return RunCombatPhase(5, 6, zawiyaPos, 12, 24f,
                Loc.T("المرحلة 5/6 — اختراق معقل الزاوية والتفافات العدو", "PHASE 5/6 — BREAK THE ZAWIYA STRONGPOINT"),
                Loc.T("عزمي البرغثي", "Azmi Al-Barghathi"),
                Loc.T("تعزيزات معادية تتدفق من الشوارع الجانبية! لا تتوقفوا عن التغطية النارية!",
                      "Enemy reinforcements pouring from side alleys! Keep up sustained fire!"));
        }

        // ---- PHASE 6: Prolonged Battle at Sidi Khreibish Lighthouse ----
        Current = Stage.LighthouseBattle;
        CheckpointSystem.SavePhase(6, "المرحلة 6/6 — المعركة المطوّلة حول منارة سيدي خريبيش", "PHASE 6/6 — SUSTAINED BATTLE AT SIDI KHREIBISH LIGHTHOUSE", ph ? ph.Kills : 0);
        yield return RunCombatPhase(6, 6, lighthousePos, 14, 28f,
            Loc.T("المرحلة 6/6 — المعركة المطوّلة حول منارة سيدي خريبيش", "PHASE 6/6 — SUSTAINED BATTLE AT SIDI KHREIBISH LIGHTHOUSE"),
            Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
            Loc.T("هذا أشرس محور في الصابري! صدّوا الهجوم المضاد وثبّتوا محيط المنارة!",
                  "Heaviest defense in Al-Sabri! Repel the counter-attack and lock down the Lighthouse!"));

        // ---- END OF PART 1 ----
        Current = Stage.PartComplete;
        CheckpointSystem.MarkPart1Complete();
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
            Loc.T("أحسنتم يا أبطال! تم تأمين محور المنارة الأول — المعركة ما زالت مستمرة في بقية محاور بنغازي ودرنة!",
                  "Well fought! First Lighthouse sector secured — the campaign continues across Benghazi & Derna!"));
        if (hud)
        {
            hud.ObjectiveText = Loc.T("اكتمل الجزء الأول من مرحلة فجر المنارة", "DAWN OF THE LIGHTHOUSE — PART 1 COMPLETE");
            hud.Waypoint = null;
            hud.VictoryBanner = Loc.T("تم تأمين المحور الأول — نهاية الجزء التجريبي من «ثمن الكرامة»", "FIRST SECTOR SECURED — END OF PRICE OF DIGNITY PART 1");
            hud.VictorySub = Loc.T("تم فتح «اختيار مهمة» · المعركة مستمرة في المراحل القادمة: الاغتيالات والاستخبارات · إجدابيا · محاور بنغازي · درنة وبناء القوات المسلحة",
                                   "MISSION SELECT UNLOCKED · CONTINUES IN FULL CAMPAIGN: INTEL & ASSASSINATIONS · AJDABIYA · BENGHAZI · DERNA & ARMED FORCES");
        }
    }

    IEnumerator RunCombatPhase(int phaseNum, int totalPhases, Vector3 targetPos, int baseRequiredKills, float spread, string title, string speaker, string radioLine, bool preferInteriors = false)
    {
        var hud = TacticalHud.Instance;
        var dp = Difficulty.P;
        int requiredKills = Mathf.Max(3, Mathf.RoundToInt(baseRequiredKills * dp.waveScale));
        int startKills = ph ? ph.Kills : 0;
        if (ph && pc) ph.SetCheckpointSpawn(pc.transform.position, pc.transform.rotation);
        StageReport.Ensure(); if (StageStats.Phase != phaseNum) StageStats.Begin(phaseNum);
        TacticalHud.PostRadio(speaker, radioLine);

        float sectorRadius = Mathf.Max(spread * 2f, 48f);
        int sent = SpawnTactical(targetPos, Mathf.Min(dp.maxAlive, Mathf.CeilToInt(requiredKills * 0.55f)), sectorRadius, allowRooftops: true, preferInteriors: preferInteriors);
        float nextReinforce = Time.time + dp.interval;

        while (true)
        {
            int done = ph ? Mathf.Max(0, ph.Kills - startKills) : 0;
            float dist = pc ? Vector3.Distance(pc.transform.position, targetPos) : 0f;
            if (Time.time >= nextReinforce && sent < requiredKills + 2 && EnemySpawner.Mobile < dp.maxAlive)
            {
                nextReinforce = Time.time + dp.interval * (1f + 1.5f * BattleSupport.Lull);
                sent += SpawnTactical(targetPos, 2, sectorRadius, allowRooftops: true, preferInteriors: preferInteriors);
            }
            if (hud)
            {
                hud.ObjectiveText = $"{title}  ({Mathf.Min(done, requiredKills)} / {requiredKills})";
                hud.Waypoint = targetPos;
            }
            if (done >= requiredKills && dist < 44f) break;
            yield return null;
        }
        yield return StageEnd(phaseNum, title);
    }

    /// <summary>The stage is over: the tactical assessment, and the man's choice (go on, the stage again, quit, the menu).</summary>
    IEnumerator StageEnd(int phase, string title, int replayFrom = -1)
    {
        if (hudHiddenForTests) yield break;
        var hud = TacticalHud.Instance; if (hud) hud.Waypoint = null;
        yield return new WaitForSeconds(1.2f);              // the last shots die away
        yield return StageReport.Ensure().Show(phase, title, replayFrom);
    }
    static bool hudHiddenForTests => System.Environment.CommandLine.Contains("-fullplaytest") || System.Environment.CommandLine.Contains("-autotest");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOpening() { OpeningHold = CineCam = HeavyBattle = false; FortifyAt = null; FortifyLog = ""; Share.Clear(); OpeningMen = OpeningPurged = Wave2Total = Wave2Mine = BoatCineRuns = 0; OpeningLog = ""; cineLine = ""; }

    // The boat is called in as the first line breaks (two men or fewer left standing) or the player takes the truck's
    // gun - so it beaches while he covers it from the gun - or after three minutes whatever happens.
    IEnumerator OpeningBoat(Vector3 toLh, bool spotted)
    {
        float t0 = Time.time;
        while (true)
        {
            int left = firstLine.Count(e => e && !e.IsDead);
            if (left <= 2 || MountedGun.On || Time.time - t0 > 180f) break;
            yield return null;
        }
        var sq = SquadManager.Instance; if (!sq) { boatCineDone = true; yield break; }
        sq.CallInBoat(startGroundPos, toLh);
        TacticalHud.PostRadio(Loc.T("سالم عفاريت", "Salem Afarit"),
            Loc.T("الزورق يقترب من الشاطئ خلفك! غطِّ نزولنا — ثوانٍ ونكون معك على الكورنيش!", "Boat coming in behind you! Cover our landing - seconds and we're with you on the Corniche!"));
        float w = 0; while (!sq.BoatLanded && w < 45f) { w += Time.deltaTime; yield return null; }
        while (MountedGun.Cine) yield return null;
        yield return BoatArrivalCine(toLh);
        boatCineDone = true;
        TacticalHud.PostRadio(Loc.T("بوبكر الفسي", "Boubaker Al-Fassi"),
            Loc.T("نحن على الشاطئ! الشاطئ والكورنيش لنا — لكنهم سيعودون بكل ما عندهم. إلى جانب البناية العالية، نتحصّن هناك!", "We're ashore! The beach and the Corniche are ours - but they'll be back with everything they have. To the tall building, we dig in there!"));
    }

    // Where the counter-attack comes from: ahead along the seafront, and out of the streets inland - four directions
    List<Vector3> Wave2Sectors(Vector3 toLh)
    {
        var inland = seaDirF.sqrMagnitude > 0.1f ? -Vector3.ProjectOnPlane(seaDirF, Vector3.up).normalized : Vector3.Cross(Vector3.up, toLh);
        var c = lineAtF != Vector3.zero ? lineAtF : startGroundPos + toLh * 52f;
        return new List<Vector3> { c + toLh * 48f, c + toLh * 22f + inland * 46f, c - toLh * 12f + inland * 56f, c - toLh * 44f + inland * 38f };
    }

    // every man in the scene, those made this very frame included (EnemyAI.All only takes a man in at his Start)
    static EnemyAI[] AllMen() => FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);

    void SpawnWave2(Vector3 toLh)
    {
        if (!spawner || wave2.Count > 0) return;
        int total = Difficulty.Current == Difficulty.Level.Beginner ? 8 : Difficulty.Current == Difficulty.Level.Advanced ? Random.Range(10, 13)
                  : Difficulty.Current == Difficulty.Level.Expert ? 13 : 15;
        var sectors = Wave2Sectors(toLh); wave2At.Clear(); wave2At.AddRange(sectors);
        var before = new HashSet<EnemyAI>(AllMen());
        for (int i = 0; i < sectors.Count; i++)
        {
            int n = total / sectors.Count + (i < total % sectors.Count ? 1 : 0);
            spawner.SpawnTacticalWave(sectors[i], n, 30f, true, false, 40);
        }
        // a sector with no room left: its men come from the others
        int got = AllMen().Count(e => e && !before.Contains(e));
        for (int k = 0; got < total && k < 6; k++) { spawner.SpawnTacticalWave(sectors[k % sectors.Count], total - got, 45f, true, false, 40); got = AllMen().Count(e => e && !before.Contains(e)); }
        foreach (var e in AllMen()) if (e && !before.Contains(e)) wave2.Add(e);
        Wave2Total = wave2.Count;
        Debug.Log($"[mission] the counter-attack: {Wave2Total} men (asked {total}) from {sectors.Count} directions");
    }

    // two or three for each man of the squad (advanced fighter), the nearest to him; the rest are the player's
    void AssignShares()
    {
        Share.Clear();
        var (lo, hi) = Difficulty.Current == Difficulty.Level.Beginner ? (3, 3) : Difficulty.Current == Difficulty.Level.Advanced ? (2, 3) : Difficulty.Current == Difficulty.Level.Expert ? (2, 2) : (1, 2);
        var free = wave2.Where(e => e && !e.IsDead).ToList();
        foreach (var m in SquadManager.Mates.Where(m => m && !m.IsDown).OrderBy(m => m.SlotIndex))
        {
            int n = Random.Range(lo, hi + 1);
            foreach (var e in free.OrderBy(e => Vector3.Distance(e.transform.position, m.transform.position)).Take(n).ToList()) { Share[e] = m.SlotIndex + 1; free.Remove(e); }
            if (free.Count <= 2) break;                    // the player always has some of his own
        }
        foreach (var e in free) Share[e] = 0;
        Wave2Mine = free.Count;
        Debug.Log($"[mission] shares: player {Wave2Mine}, " + string.Join(", ", SquadManager.Mates.Where(m => m).Select(m => $"{m.name} {Share.Values.Count(v => v == m.SlotIndex + 1)}")));
    }

    // The squad digs in on the Corniche: the foot of the nearest tall building on the land side, its wall at their backs
    // and the streets the enemy will come out of in front. Done when the player is there (the squad goes with him), or
    // after a while whatever he does.
    IEnumerator Fortify(Vector3 toLh)
    {
        var hud = TacticalHud.Instance;
        var from = pc ? pc.transform.position : lineAtF;
        // the buildings stand on the land side of the Corniche line he has just taken - looked for from there, not the beach
        var inl = seaDirF.sqrMagnitude > 0.1f ? -Vector3.ProjectOnPlane(seaDirF, Vector3.up).normalized : Vector3.zero;
        var look = (lineAtF != Vector3.zero ? lineAtF : from) + inl * 12f;
        var spot = TallBuildingFoot(look, out string what);
        FortifyAt = spot;
        FortifyLog = $"dig in at {spot:F0} ({what}), {Vector3.Distance(from, spot):F0} m from the player";
        Debug.Log("[mission] " + FortifyLog);
        CheckpointSystem.SavePhase(2, "المرحلة 2/6 — التحصّن بجانب بناية عالية والدفاع عن الكورنيش", "PHASE 2/6 — DIG IN BY A TALL BUILDING AND HOLD THE CORNICHE", ph ? ph.Kills : 0);
        var sq = SquadManager.Instance; if (sq) sq.IssueOrder(SquadManager.Order.Hold, spot);
        float t0 = Time.time;
        while (pc && Vector3.Distance(Flat(pc.transform.position), Flat(spot)) > 6f && Time.time - t0 < 75f)
        {
            if (hud)
            {
                float d = Vector3.Distance(Flat(pc.transform.position), Flat(spot));
                hud.ObjectiveText = Loc.T($"المرحلة 2/6 — الشاطئ والكورنيش لنا: تحصّن مع الرفاق بجانب البناية العالية ({d:F0} م)",
                                          $"PHASE 2/6 — THE BEACH AND CORNICHE ARE OURS: DIG IN WITH THE SQUAD BY THE TALL BUILDING ({d:F0} m)");
                hud.Waypoint = spot;
            }
            yield return null;
        }
        FortifyLog += $"; reached in {Time.time - t0:F0} s ({(pc && Vector3.Distance(Flat(pc.transform.position), Flat(spot)) <= 6f ? "the player there" : "timed out")})";
        if (ph && pc) ph.SetCheckpointSpawn(pc.transform.position, pc.transform.rotation);
        if (sq) sq.IssueOrder(SquadManager.Order.Hold, spot);
        TacticalHud.PostRadio(Loc.T("سالم عفاريت", "Salem Afarit"), Loc.T("متحصّنون! الجدار خلفنا والشارع أمامنا — ها هم قادمون!", "Dug in! The wall at our backs, the street in front - here they come!"));
        float hold = Time.time + 3f; while (Time.time < hold) yield return null;
        FortifyAt = null;
    }
    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

    /// <summary>The foot of the nearest tall building (12 m and up) inland of the Corniche, on the walk map.</summary>
    Vector3 TallBuildingFoot(Vector3 from, out string what)
    {
        var inland = seaDirF.sqrMagnitude > 0.1f ? -Vector3.ProjectOnPlane(seaDirF, Vector3.up).normalized : Vector3.zero;
        Collider best = null; float bs = float.MaxValue; Vector3 bp = from; int tall = 0;
        foreach (var c in Physics.OverlapSphere(from, 75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (!c || c.attachedRigidbody || c is TerrainCollider) continue;
            var b = c.bounds;
            if (b.max.y - from.y < 12f || b.max.y - from.y > 80f || Mathf.Max(b.size.x, b.size.z) > 70f || b.min.y > from.y + 2.5f) continue;
            tall++;
            var foot = b.ClosestPoint(new Vector3(from.x, b.min.y + 1f, from.z)); foot.y = from.y;
            var away = Flat(foot - b.center); if (away.sqrMagnitude < 0.01f) away = Flat(from - b.center);
            var p = foot + away.normalized * 2.2f;
            if (!NavMesh.SamplePosition(p, out var nh, 3f, NavMesh.AllAreas)) continue;
            p = nh.position;
            if (inland != Vector3.zero && Vector3.Dot(Flat(p - from), inland) < -14f) continue;     // not back towards the sea
            float score = Vector3.Distance(from, p) - b.size.y * 0.4f;                                 // near, and the taller the better
            if (score < bs) { bs = score; best = c; bp = p; }
        }
        if (best) { what = $"{best.name}, {best.bounds.max.y - from.y:F0} m high, of {tall} tall ones"; return bp; }
        var fb = from + (inland != Vector3.zero ? inland : Vector3.forward) * 18f;
        if (NavMesh.SamplePosition(fb, out var fh, 12f, NavMesh.AllAreas)) fb = fh.position;
        what = $"no tall building found ({tall} tall colliders, none with walkable ground at its foot): the land side of the Corniche"; return fb;
    }

    IEnumerator DefendCorniche(Vector3 toLh)
    {
        var hud = TacticalHud.Instance; OpeningHold = true;
        // the owner's rule: the heavy battle begins only once the beach and the Corniche are his, the squad is ashore,
        // and they have dug in beside a tall building - then the counter-attack, and with it the BTR and the helicopter
        if (wave2.Count == 0)
        {
            yield return Fortify(toLh);
            HeavyBattle = true;
            yield return BoatArrivalCine(toLh, true);
            if (wave2.Count == 0) SpawnWave2(toLh);
            TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                Loc.T("هجوم معاكس كبير من الشوارع! اثبتوا عند البناية — الإسناد في الطريق إليكم. كل واحد منكم يأخذ رجلين أو ثلاثة، والباقي لك!",
                      "A big counter-attack out of the streets! Hold at the building - support is on its way. Each of them takes two or three, the rest are yours!"));
        }
        HeavyBattle = true;
        AssignShares();
        if (ph && pc) ph.SetCheckpointSpawn(pc.transform.position, pc.transform.rotation);
        float t0 = Time.time, nextCheck = 0;
        while (true)
        {
            int alive = 0, mine = 0; EnemyAI nearestMine = null; float nd = float.MaxValue;
            foreach (var e in wave2)
            {
                if (!e || e.IsDead) continue; alive++;
                if (Share.TryGetValue(e, out int o) && o == 0) { mine++; if (pc) { float d = Vector3.Distance(e.transform.position, pc.transform.position); if (d < nd) { nd = d; nearestMine = e; } } }
            }
            if (alive == 0) break;
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + 3f;
                // a man of ours down: his share falls to the player; stragglers that sit it out too long come looking
                foreach (var e in wave2) if (e && !e.IsDead && Share.TryGetValue(e, out int o) && o > 0 && !SquadManager.Mates.Any(m => m && !m.IsDown && m.SlotIndex + 1 == o)) Share[e] = 0;
                if (Time.time - t0 > 150f && pc) foreach (var e in wave2) if (e && !e.IsDead && !e.Alerted) e.Alert(pc.transform.position);
            }
            if (hud)
            {
                hud.ObjectiveText = Loc.T($"المرحلة 2/6 — الدفاع عن الكورنيش: نصيبك {mine} · المتبقي {alive} / {Wave2Total}", $"PHASE 2/6 — HOLD THE CORNICHE: yours {mine} · left {alive} / {Wave2Total}");
                hud.Waypoint = nearestMine ? nearestMine.transform.position : (Vector3?)null;
            }
            yield return null;
        }
        OpeningHold = false; StreetGarrison.HoldRadius = 0; Share.Clear();
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
            Loc.T("الكورنيش لنا! تقدّموا نحو الصابري بحذر — الأزقة غير الشارع المفتوح: قناصة وآربيجي وألغام.", "The Corniche is ours! Push into Al-Sabri carefully - the alleys are not the open road: snipers, RPGs and mines."));
    }

    // The squad ashore: a short cut between the boat beaching and the field the counter-attack will come across
    static string cineLine = "";
    /// <summary>The line under the picture while another script holds the camera (BattleSupport's cinematics).</summary>
    public static void CineCaption(string s) => cineLine = s ?? "";
    // (two parts: the landing - the boat on the sand, the squad up the beach - and, once they are dug in by the tall
    // building, the heavy battle - the field the counter-attack comes across, the first of them in the long lens)
    IEnumerator BoatArrivalCine(Vector3 toLh, bool heavy = false)
    {
        var cam = Camera.main; var sq = SquadManager.Instance; var boat = sq ? sq.AssaultBoat : null;
        if (!cam) { if (heavy) SpawnWave2(toLh); yield break; }
        while (BattleSupport.Cine || MountedGun.Cine) yield return null;          // one cinematic at a time (ControlGuard)
        BoatCineRuns++; CineCam = true; bool hold0 = ThirdPersonCamera.Hold; ThirdPersonCamera.Hold = true;
        bool inv0 = ph && ph.invulnerable; if (ph) ph.invulnerable = true;
        bool pf = pc && pc.frozen, wf = wc && wc.frozen; if (pc) pc.frozen = true; if (wc) wc.frozen = true;
        var eyePos = cam.transform.position; var eyeRot = cam.transform.rotation; float fov0 = cam.fieldOfView;
        var vm = wc ? wc.View : null; bool vmShown = vm && vm.visible; if (vm) vm.visible = false;      // his own rifle out of the shots
        var inland = seaDirF.sqrMagnitude > 0.1f ? -Vector3.ProjectOnPlane(seaDirF, Vector3.up).normalized : Vector3.Cross(Vector3.up, toLh);
        var boatAt = boat ? boat.position : startGroundPos - inland * 20f;
        var sectors = Wave2Sectors(toLh);
        bool Skip() { var k = UnityEngine.InputSystem.Keyboard.current; return k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame); }
        IEnumerator Shot(float secs, string line, System.Func<float, (Vector3 pos, Vector3 look, float fov)> at)
        {
            cineLine = line; float t = 0;
            while (t < secs) { if (Skip()) { t = secs; break; } t += Time.deltaTime; var a = at(t / secs); cam.transform.SetPositionAndRotation(a.pos, Quaternion.LookRotation(a.look - a.pos)); cam.fieldOfView = a.fov; yield return null; }
        }
        // 1. the boat on the sand
        if (!heavy) yield return Shot(1.7f, Loc.T("الزورق يرتطم بالرمل — الرفاق يقفزون إلى الشاطئ", "The boat runs up on the sand - the squad goes over the side"),
            u => (boatAt + inland * 9f + toLh * (5f - u * 2f) + Vector3.up * 1.3f, boatAt + Vector3.up * 0.9f, 40f));
        // 2. the field: from where the player stands, across the streets the counter-attack is coming out of
        if (heavy) SpawnWave2(toLh);
        if (heavy) yield return Shot(1.8f, Loc.T("دراسة محيط المعركة: الهجوم المعاكس يخرج من الشوارع", "Reading the ground: the counter-attack is coming out of the streets"),
            u => (eyePos + Vector3.up * 0.35f, Vector3.Lerp(Vector3.Lerp(sectors[1], sectors[2], u), sectors[3], u * u) + Vector3.up * 2f, 50f));
        // 3. the squad coming up the beach
        var mates = SquadManager.Mates.Where(m => m).Select(m => m.transform.position).ToList();
        var mc = mates.Count > 0 ? mates.Aggregate(Vector3.zero, (a, b) => a + b) / mates.Count : boatAt;
        if (!heavy) yield return Shot(1.4f, Loc.T("الفصيل يصعد من الشاطئ إلى الكورنيش", "The squad comes up off the beach"),
            u => (mc - inland * 6f + toLh * 4f + Vector3.up * (1.0f + u * 0.4f), mc + Vector3.up * 1.2f, 45f));
        // 4. the long lens on the first of them
        var first = wave2.Where(e => e).Select(e => e.transform.position).DefaultIfEmpty(sectors[0]).First();
        if (heavy) yield return Shot(1.4f, Loc.T("العدو يتقدّم — اتخذوا مواقعكم!", "Here they come - take your positions!"),
            u => (eyePos + Vector3.up * 0.3f, first + Vector3.up * 1.4f, Mathf.Lerp(34f, 22f, u)));
        cam.transform.SetPositionAndRotation(eyePos, eyeRot); cam.fieldOfView = fov0;
        if (vm) vm.visible = vmShown;
        if (ph) ph.invulnerable = inv0; if (pc) pc.frozen = pf; if (wc) wc.frozen = wf;
        ThirdPersonCamera.Hold = hold0; CineCam = false; cineLine = "";
    }

    void OnGUI()
    {
        if (!CineCam) return;
        float w = Screen.width, h = Screen.height, bar = h * 0.11f, u = h / 1080f;
        UiKit.Fill(new Rect(0, 0, w, bar), Color.black, 0f); UiKit.Fill(new Rect(0, h - bar, w, bar), Color.black, 0f);
        var st = UiKit.StHudSmall; if (st == null) return;
        var cs = new GUIStyle(st) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(26 * u) };
        UiKit.LabelShadow(new Rect(0, h - bar + 10 * u, w, 40 * u), UiKit.ShapeIfArabic(cineLine), cs, new Color(1f, 0.95f, 0.85f));
    }

    // The boat comes in only after the fight has begun: a while to get her moving from out at sea, the long run in,
    // the three ashore where the player came ashore, and up the beach to the Corniche.
    IEnumerator BoatComesIn(Vector3 toLh, bool spotted)
    {
        float wait = Mathf.Lerp(14f, 26f, (int)Difficulty.Current / 3f) * (spotted ? 0.8f : 1f);
        yield return new WaitForSeconds(wait);
        var sq = SquadManager.Instance; if (!sq) yield break;
        sq.CallInBoat(startGroundPos, toLh);
        TacticalHud.PostRadio(Loc.T("سالم عفاريت", "Salem Afarit"),
            Loc.T("الزورق يقترب من الشاطئ خلفك! غطِّ نزولنا — دقيقة واحدة ونكون معك على الكورنيش!", "Boat coming in behind you! Cover our landing - one minute and we're with you on the Corniche!"));
        float t = 0; while (!sq.BoatLanded && t < 40f) { t += Time.deltaTime; yield return null; }
        if (sq.BoatLanded)
            TacticalHud.PostRadio(Loc.T("بوبكر الفسي", "Boubaker Al-Fassi"),
                Loc.T("نحن على الشاطئ! نصعد إليك الآن — تشكيل رباعي!", "We're ashore! Coming up to you now - four-man wedge!"));
    }

    // Where he starts: crouched behind a boulder of the breakwater on the beach, on its seaward side (the rock and the
    // seawall between him and the Corniche), a little back along the shore from the first line so there is ground to
    // creep over. Out of the water, with room to stand.
    Vector3 InfiltrationStart(Vector3 toLh, out Vector3 seaDir)
    {
        seaDir = Vector3.Cross(toLh, Vector3.up);
        float bestW = float.MaxValue;
        for (int k = 0; k < 16; k++)
        {
            float ang = k * 22.5f * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            for (float dist = 6f; dist <= 50f; dist += 4f)
            {
                var pr = startGroundPos + d * dist;
                if (Physics.Raycast(new Vector3(pr.x, 14f, pr.z), Vector3.down, out var h, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && h.point.y < PlayerController.WaterLevel - 0.1f)
                { if (dist < bestW) { bestW = dist; seaDir = d; } break; }
            }
        }
        var want = startGroundPos - toLh * 12f + seaDir * Mathf.Min(bestW * 0.6f, 14f);
        // Owner's rule: a man come out of the sea does not stand up on the rocks under the eyes of the snipers on the
        // roofs and the men on the promenade. He goes to ground on the SAND, tight in behind one of the big dark
        // boulders at the foot of the seawall, the stone between him and every eye that could see him.
        // The eyes: the first line on the Corniche (round where it will stand, 52 m along) and every roof and post
        // within reach. A place is scored by how many of them see his head or his shoulders as he crouches there.
        var lineAt = startGroundPos + toLh * 52f; var along0 = toLh.normalized;
        var eyes = new List<Vector3>();
        for (int i = -3; i <= 3; i++) eyes.Add(lineAt + along0 * (i * 12f) - seaDir * 4f + Vector3.up * 1.65f);
        if (spawner)
            foreach (var q in spawner.points)
            {
                float dq = Vector3.Distance(q.pos, startGroundPos);
                if (q.kind == EnemySpawner.Kind.Elevated ? dq < 150f : dq < 110f && dq > 20f) eyes.Add(q.pos + Vector3.up * 1.6f);
            }
        var bw = GameObject.Find("Breakwater"); Vector3 best = default; float bestScore = float.MaxValue; int bestSeen = -1; float bestTall = 0f;
        float sand = PlayerController.WaterLevel; int nStones = 0, nNear = 0, nTall = 0, nSpot = 0; var why = new System.Text.StringBuilder();
        if (bw)
            foreach (Transform ch in bw.transform)
            {
                nStones++;
                if (!ch.gameObject.activeSelf || ch.position.y > 2.4f) continue;     // (their pivots sit low, half buried in the sand)
                var off = ch.position - startGroundPos; off.y = 0;
                float along = Vector3.Dot(off, toLh.normalized);
                if (off.magnitude > 70f || along > 10f || along < -45f) continue;
                nNear++;
                var rr = ch.GetComponentInChildren<Renderer>(); if (!rr) continue;
                var bb = rr.bounds; float rad = Mathf.Max(bb.extents.x, bb.extents.z);
                // the stone has to hide a crouching man: its top well above his head as he kneels in the sand beside it
                float baseY = bb.min.y;
                if (Physics.Raycast(new Vector3(bb.center.x + seaDir.x * (rad + 0.8f), 8f, bb.center.z + seaDir.z * (rad + 0.8f)), Vector3.down, out var gs, 16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) baseY = gs.point.y;
                float tall = bb.max.y - baseY;
                if (why.Length < 900) why.Append($" [{ch.position.x:F0},{ch.position.z:F0} top {bb.max.y:F2} base {baseY:F2} r {rad:F1}]");
                if (tall < 1.2f) continue;
                nTall++;
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * 30f * Mathf.Deg2Rad; var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    if (Vector3.Dot(dir, seaDir) < -0.2f) continue;                // the sea side of the stone or along the beach, never the promenade side
                    // close in against the stone: the first free place walking out from its middle
                    Vector3 p = default; bool found = false;
                    for (float d = 0.5f; d <= rad + 1.6f && !found; d += 0.15f)
                    {
                        var q = new Vector3(bb.center.x, 0f, bb.center.z) + dir * d;
                        if (!Physics.Raycast(new Vector3(q.x, 8f, q.z), Vector3.down, out var g, 16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        if (g.collider.transform.IsChildOf(bw.transform)) continue;     // still on top of the stone
                        if (g.point.y < sand + 0.08f || g.point.y > sand + 1.0f || g.normal.y < 0.8f) { if (g.point.y > sand + 1.0f) break; continue; }   // in the water / up on the seawall
                        q = g.point + Vector3.up * 0.05f;
                        if (Physics.CheckCapsule(q + Vector3.up * 0.42f, q + Vector3.up * 1.3f, 0.34f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        p = q + dir * 0.1f; found = true;
                    }
                    if (!found) continue;
                    nSpot++;
                    int seen = 0;
                    foreach (var e in eyes)
                        foreach (float hgt in new[] { 1.05f, 0.75f })
                        {
                            var at = p + Vector3.up * hgt;
                            if (!Physics.Linecast(e, at, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { seen++; break; }
                        }
                    float score = seen * 40f + Vector3.Distance(p, want) * 0.6f - Mathf.Min(tall, 2.6f) * 6f;
                    if (score < bestScore) { bestScore = score; best = p; bestSeen = seen; bestTall = tall; }
                }
            }
        if (bestScore < float.MaxValue)
        {
            HideReport = $"on the sand {best.y - sand:F2} m above the water, behind a boulder {bestTall:F1} m tall; seen by {bestSeen} of {eyes.Count} eyes on the Corniche and the roofs";
            Debug.Log("[mission] hiding place: " + HideReport);
            return best;
        }
        var closest = new System.Text.StringBuilder();
        if (bw)
        {
            var list = new List<(float d, string t)>();
            foreach (Transform ch in bw.transform)
            {
                var o = ch.position - startGroundPos; o.y = 0;
                list.Add((o.magnitude, $" [{ch.position.x:F0},{ch.position.y:F1},{ch.position.z:F0} {(ch.gameObject.activeSelf ? "" : "OFF ")}d {o.magnitude:F0} along {Vector3.Dot(o, toLh.normalized):F0}]"));
            }
            list.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < Mathf.Min(8, list.Count); i++) closest.Append(list[i].t);
        }
        HideReport = $"NONE: {nStones} stones, {nNear} near, {nTall} tall enough, {nSpot} places;{why}; start {startGroundPos}, toLh {toLh.normalized}, sea {seaDir}; nearest:{closest}";
        Debug.Log("[mission] hiding place: " + HideReport);
        return overwatchPos;
    }
    public static string HideReport = "";
    void TeleportPlayer(Vector3 pos, Vector3 lookDir)
    {
        if (!pc) return;
        var cc = pc.GetComponent<CharacterController>();
        if (cc) cc.enabled = false;
        pc.transform.position = pos;
        pc.yaw = Mathf.Atan2(lookDir.x, lookDir.z) * Mathf.Rad2Deg;
        Quaternion rot = Quaternion.Euler(0, pc.yaw, 0);
        pc.transform.rotation = rot;
        if (cc) cc.enabled = true;
        if (ph) ph.SetCheckpointSpawn(pos, rot);
    }

    // Strictly delegates to EnemySpawner's occluded cover / rooftop / window / building-interior spawn engine (ZERO open-air pop-in!)
    int SpawnTactical(Vector3 around, int count, float radius, bool allowRooftops, bool preferInteriors)
    {
        if (!spawner) return 0;
        return spawner.SpawnTacticalWave(around, count, radius, allowRooftops, preferInteriors);
    }
}
