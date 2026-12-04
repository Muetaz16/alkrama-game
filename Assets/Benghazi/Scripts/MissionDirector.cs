using System.Collections;
using System.Collections.Generic;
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
    public static bool Infiltrating;                // the start of the story: the player creeping up behind the rocks, the enemy unaware
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Infiltrating = false; EnemyAI.Stealth = false; }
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
            int sentries = Mathf.Clamp(Mathf.RoundToInt(5 * Difficulty.P.waveScale), 3, 8);
            int onGuard = spawner ? spawner.SpawnSentries(lineAt, sentries, 34f, rockSpot) : 0;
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
                    int left = 0; foreach (var e in EnemyAI.All) if (e && !e.IsDead && Vector3.Distance(e.transform.position, lineAt) < 60f) left++;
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
                if (e && !e.IsDead && !e.Alerted && Vector3.Distance(e.transform.position, pc.transform.position) < 130f)
                { var r = Random.insideUnitCircle * 7f; e.Alert(pc.transform.position + new Vector3(r.x, 0, r.y)); roused++; }
            Debug.Log($"[mission] the fight begins after {Time.time - infilStart:F0} s of infiltration: {(spotted ? "the player was spotted" : "the player opened fire")}, {roused} more men roused");
            TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                spotted ? Loc.T("كُشف أمرك! قاتل من خلف الصخور — الزورق ينطلق إليك الآن!", "You've been spotted! Fight from the rocks - the boat is on its way!")
                        : Loc.T("بدأ الاشتباك! أحسنت الضربة الأولى — الزورق ينطلق إليك الآن، اصمد حتى نصل!", "Contact! Good first strike - the boat is coming in now, hold until we reach you!"));
            StartCoroutine(BoatComesIn(toLh, spotted));

            // ---- the first line: break it, with the boat coming in behind you ----
            int needed = Mathf.Max(onGuard + 1, Mathf.RoundToInt(6 * Difficulty.P.waveScale));
            int sentLine = onGuard; float nextRe = Time.time + Difficulty.P.interval * 1.5f;
            while (true)
            {
                int done = ph ? Mathf.Max(0, ph.Kills - startKills) : 0;
                if (done >= needed) break;
                if (Time.time >= nextRe && sentLine < needed + 1 && EnemySpawner.Mobile < Difficulty.P.maxAlive)
                {
                    nextRe = Time.time + Difficulty.P.interval;
                    sentLine += SpawnTactical(lineAt + toLh * 20f, 2, 50f, allowRooftops: true, preferInteriors: false);
                }
                if (hud)
                {
                    hud.ObjectiveText = Loc.T($"المرحلة 1/6 — كسر الخط الأول على الكورنيش ({Mathf.Min(done, needed)} / {needed})",
                                              $"PHASE 1/6 — BREAK THE FIRST LINE ON THE CORNICHE ({Mathf.Min(done, needed)} / {needed})");
                    hud.Waypoint = lineAt;
                }
                yield return null;
            }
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
            CheckpointSystem.SavePhase(2, "المرحلة 2/6 — كسر خط الكورنيش والدوّار", "PHASE 2/6 — BREAK THE CORNICHE & ROUNDABOUT LINE", ph ? ph.Kills : 0);
            Vector3 roundabout = startGroundPos + toLh * 62f;
            yield return RunCombatPhase(2, 6, roundabout, 8, 22f,
                Loc.T("المرحلة 2/6 — كسر خط الكورنيش والدوّار", "PHASE 2/6 — BREAK THE CORNICHE & ROUNDABOUT LINE"),
                Loc.T("بوبكر الفسي", "Boubaker Al-Fassi"),
                Loc.T("نار كثيفة من الدوّار! استخدم الرشاش المتوسط [4] أو الدخان [6] للتقدم بين السيارات!",
                      "Heavy fire from the roundabout! Use PKM [4] or Smoke [6] to bound between vehicles!"));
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
                nextReinforce = Time.time + dp.interval;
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
