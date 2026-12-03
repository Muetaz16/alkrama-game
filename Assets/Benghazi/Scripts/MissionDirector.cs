using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Sustained Multi-Phase Story Mission: "فجر المنارة — الجزء الأول" (Dawn of the Lighthouse — Part 1)
// Designed as a long, intense multi-weapon urban assault (AK-47, PKM Medium MG, SVD Dragunov, RPG-7, Smoke & Flash)
// across 6 fortified sectors of Benghazi Corniche & Al-Sabri — NO premature "district liberated" banner after 2 streets.
public class MissionDirector : MonoBehaviour
{
    public enum Stage { Idle, IntroCine, Overwatch, HeroSwitch, CornicheLine, SabriStreets, BuildingClearing, ZawiyaStrongpoint, LighthouseBattle, PartComplete }
    public Stage Current { get; private set; } = Stage.Idle;
    static MissionDirector activeInst;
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
            if (pc) { pc.externalInput = true; pc.frozen = true; }
            if (wc) { wc.externalInput = true; wc.frozen = true; }
            if (rig) rig.externalInput = true;
            if (hud) { hud.ObjectiveText = Loc.T("نمط القصة: فجر المنارة (الجزء الأول)", "STORY MODE: DAWN OF THE LIGHTHOUSE (PART 1)"); hud.Waypoint = null; }

            TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                Loc.T("المعركة طويلة والحي محصّن بالكامل.. يا عزمي ثبّت المنظار على الخط الأول وافتح الطريق لفرقة المغاوير!",
                      "This district is heavily fortified — long battle ahead. Azmi, lock overwatch and clear the beach for our commandos!"));

            float introT = 0f;
            Vector3 camA = lighthousePos - toLh * 98f + Vector3.up * 26f + Vector3.Cross(Vector3.up, toLh) * 26f;
            Vector3 camB = overwatchPos + Vector3.up * 2.2f - toLh * 4f;
            while (introT < 4.0f)
            {
                introT += Time.deltaTime;
                float e = Mathf.SmoothStep(0, 1, introT / 4.0f);
                if (cam)
                {
                    cam.transform.position = Vector3.Lerp(camA, camB, e);
                    cam.transform.LookAt(Vector3.Lerp(lighthousePos + Vector3.up * 6f, startGroundPos + toLh * 45f + Vector3.up * 2f, e));
                }
                yield return null;
            }

            // ---- PHASE 1: Sniper Overwatch & Amphibious Boat Recon Insertion ----
            Current = Stage.Overwatch;
            CheckpointSystem.SavePhase(1, "المرحلة 1/6 — تغطية القناص والاستطلاع البحري", "PHASE 1/6 — SNIPER OVERWATCH & BEACH RECON", ph ? ph.Kills : 0);
            if (SquadManager.Instance) SquadManager.Instance.BeginReconInsertion(startGroundPos, toLh);
            TeleportPlayer(overwatchPos, toLh);
            if (pc) { pc.externalInput = false; pc.frozen = false; }
            if (wc) { wc.externalInput = false; wc.frozen = false; wc.switchTo = 1; } // SVD Dragunov
            if (rig) rig.externalInput = false;

            int startKills = ph ? ph.Kills : 0;
            int owTarget = Mathf.Max(3, Mathf.RoundToInt(5 * Difficulty.P.waveScale));
            int owSpawned = SpawnTactical(startGroundPos + toLh * 65f, owTarget, 48f, allowRooftops: true, preferInteriors: false);
            TacticalHud.PostRadio(Loc.T("عزمي البرغثي", "Azmi Al-Barghathi"),
                Loc.T("زورق المغاوير يقترب من الشاطئ ويختبئ خلف الصخور.. جاري تمشيط الخط الأول لتأمين نزولهم!",
                      "Commando Zodiac approaching the shore to hold behind the breakwater rocks — clearing the beach!"));

            float owTimer = 0f, owRetry = 1.5f;
            while (((ph ? ph.Kills : 0) - startKills) < owTarget && owTimer < 75f)
            {
                owTimer += Time.deltaTime;
                owRetry -= Time.deltaTime;
                if (owRetry <= 0f && owSpawned < owTarget + 1)
                {
                    owRetry = Difficulty.P.interval;
                    owSpawned += SpawnTactical(startGroundPos + toLh * 68f, 2, 55f, allowRooftops: true, preferInteriors: false);
                }
                int done = Mathf.Clamp((ph ? ph.Kills : 0) - startKills, 0, owTarget);
                if (hud)
                {
                    hud.ObjectiveText = Loc.T($"المرحلة 1/6 — تغطية القناص ({done} / {owTarget})",
                                              $"PHASE 1/6 — SNIPER OVERWATCH ({done} / {owTarget})");
                    hud.Waypoint = startGroundPos + toLh * 60f;
                }
                yield return null;
            }

            // ---- HERO SWITCH: 3 Commandos Emerge from Boat & Breakwater Rocks ----
            Current = Stage.HeroSwitch;
            if (pc) { pc.externalInput = true; pc.frozen = true; }
            if (wc) { wc.externalInput = true; wc.frozen = true; }
            if (rig) rig.externalInput = true;
            if (SquadManager.Instance) SquadManager.Instance.ReleaseFromBeachCover();

            TacticalHud.PostRadio(Loc.T("سالم عفاريت", "Salem Afarit"),
                Loc.T("انتهى الاستطلاع! فرقة المغاوير الرباعية تخرج من خلف صخور الشاطئ والزورق — تقدّموا بتغطية متبادلة!",
                      "Recon complete! 4-man commando team pushing up from the boat and coastal rocks — move out!"));

            float swT = 0f;
            Vector3 swFrom = cam ? cam.transform.position : overwatchPos + Vector3.up * 2f;
            Vector3 swTo = startGroundPos + Vector3.up * 1.65f;
            while (swT < 2.0f)
            {
                swT += Time.deltaTime;
                float e = Mathf.SmoothStep(0, 1, swT / 2.0f);
                if (cam)
                {
                    cam.transform.position = Vector3.Lerp(swFrom, swTo, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 4.5f;
                    cam.transform.LookAt(startGroundPos + toLh * 40f + Vector3.up * 1.6f);
                }
                yield return null;
            }

            TeleportPlayer(startGroundPos, toLh);
            if (pc) { pc.externalInput = false; pc.frozen = false; }
            if (wc) { wc.externalInput = false; wc.frozen = false; wc.switchTo = HeroRoster.StartWeapon; }
            if (rig) rig.externalInput = false;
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
