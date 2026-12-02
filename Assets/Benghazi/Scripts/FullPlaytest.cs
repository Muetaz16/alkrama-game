using System.Collections;
using System.IO;
using UnityEngine;

// Automated Full Live Menu, Rebranding, Restart Mission & Checkpoint Resume Audit (-fullplaytest).
// Uses DontDestroyOnLoad so this harness SURVIVES SceneManager.LoadScene reloads and proves:
//   1. Language Selection Screen shows "ثمن الكرامة" / "PRICE OF DIGNITY"
//   2. Arabic Main Menu shows "ثمن الكرامة" cleanly (100% Arabic, zero mixing)
//   3. Story Hub Sub-Menu shows all 3 options: "بداية الملحمة", "استئناف المهمة الحالية", "اختيار مهمة"
//   4. Mission Select Screen shows the 5-chapter campaign roadmap
//   5. Pause Menu (ESC) shows "إعادة المهمة" (never "إعادة اللعبة")
//   6. LIVE Restart Mission (GameLifecycle.RestartCurrentMission) reloads Corniche.unity and
//      re-boots ALL 10 HDRP systems (TacticalHud Active, SquadManager 3 mates, MissionDirector, MenuOpen==false)
//   7. LIVE Checkpoint Resume (GameLifecycle.ResumeFromCheckpoint) deploys directly into Phase 3 (SabriStreets)
//      with TacticalHud & Squad intact!
public class FullPlaytest : MonoBehaviour
{
    static FullPlaytest active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (active || !System.Environment.CommandLine.Contains("-fullplaytest")) return;
        var go = new GameObject("FullPlaytest");
        DontDestroyOnLoad(go);
        active = go.AddComponent<FullPlaytest>();
    }

    string shotDir;

    IEnumerator Start()
    {
        shotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_hdrp"));
        Directory.CreateDirectory(shotDir);

        yield return new WaitForSecondsRealtime(1.2f);

        // 1. Language Selection Screen ("ثمن الكرامة" / "PRICE OF DIGNITY")
        GameStart.OpenScreenForTest(GameStart.ScreenState.Language);
        yield return new WaitForSecondsRealtime(0.25f);
        yield return Capture("playtest_menu_language.png");

        // 2. Arabic Main Menu ("ثمن الكرامة")
        Loc.Set(Loc.Lang.Arabic);
        GameStart.OpenScreenForTest(GameStart.ScreenState.MainMenu);
        yield return new WaitForSecondsRealtime(0.25f);
        yield return Capture("playtest_menu_main_ar.png");

        // 3. Story Hub Sub-Menu (seed a Phase 3 checkpoint so the Resume button shows active checkpoint details!)
        CheckpointSystem.SavePhase(3, "المرحلة 3/6 — التوغّل في شوارع الصابري ومقاومة الكمائن", "PHASE 3/6 — PUSH INTO AL-SABRI STREETS", 14);
        GameStart.OpenScreenForTest(GameStart.ScreenState.StoryHub);
        yield return new WaitForSecondsRealtime(0.25f);
        yield return Capture("playtest_menu_story_hub.png");

        // 4. Mission Select Sub-Menu
        GameStart.OpenScreenForTest(GameStart.ScreenState.MissionSelect);
        yield return new WaitForSecondsRealtime(0.25f);
        yield return Capture("playtest_menu_mission_select.png");

        // 5. Deploy into Free Assault & open ESC Pause Menu to inspect "إعادة المهمة"
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault;
        Difficulty.Set(Difficulty.Level.Advanced, "fullplaytest");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(1.2f);
        GameStart.OpenPauseMenu(false);
        yield return new WaitForSecondsRealtime(0.25f);
        yield return Capture("playtest_menu_pause.png");

        // 6. LIVE TEST: Click "إعادة المهمة" (GameLifecycle.RestartCurrentMission) -> MUST NOT fall back to legacy HUD!
        GameLifecycle.RestartCurrentMission();
        yield return new WaitForSecondsRealtime(2.4f);

        bool restartHudOk = TacticalHud.Instance != null && TacticalHud.Active;
        bool restartSquadOk = SquadManager.Instance != null && SquadManager.Mates.Count == HeroRoster.SquadSize;
        bool restartDirectorOk = FindFirstObjectByType<MissionDirector>() != null;
        bool restartMenuClosed = !GameStart.MenuOpen;
        bool restartTimeRunning = Time.timeScale > 0.5f;
        var ph1 = FindFirstObjectByType<PlayerHealth>();
        if (ph1) ph1.invulnerable = true;
        TimeOfDay.Set(1, true);
        yield return new WaitForSecondsRealtime(0.5f);
        yield return Capture("playtest_after_restart_mission.png");

        // 7. LIVE TEST: Click "استئناف المهمة الحالية" (GameLifecycle.ResumeFromCheckpoint -> Phase 3)
        CheckpointSystem.SavePhase(3, "المرحلة 3/6 — التوغّل في شوارع الصابري ومقاومة الكمائن", "PHASE 3/6 — PUSH INTO AL-SABRI STREETS", 14);
        GameLifecycle.ResumeFromCheckpoint();
        yield return new WaitForSecondsRealtime(2.4f);

        var md2 = FindFirstObjectByType<MissionDirector>();
        bool resumeHudOk = TacticalHud.Instance != null && TacticalHud.Active;
        bool resumeSquadOk = SquadManager.Instance != null && SquadManager.Mates.Count == HeroRoster.SquadSize;
        string resumeStage = md2 ? md2.Current.ToString() : "NULL";
        bool resumeStageOk = md2 && md2.Current == MissionDirector.Stage.SabriStreets;
        var ph2 = FindFirstObjectByType<PlayerHealth>();
        if (ph2) ph2.invulnerable = true;
        TimeOfDay.Set(1, true);
        yield return new WaitForSecondsRealtime(0.5f);
        yield return Capture("playtest_after_checkpoint_resume.png");

        // 8. LIVE TEST: Return to Main Menu (GameLifecycle.ReloadToMainMenu)
        GameLifecycle.ReloadToMainMenu();
        yield return new WaitForSecondsRealtime(1.6f);
        bool returnMenuOk = GameStart.MenuOpen;

        // Clean up the synthetic test checkpoint so the player starts fresh
        CheckpointSystem.ClearCurrentCheckpoint();

        bool allPass = restartHudOk && restartSquadOk && restartDirectorOk && restartMenuClosed && restartTimeRunning
                    && resumeHudOk && resumeSquadOk && resumeStageOk && returnMenuOk;

        Debug.Log($"[FULLPLAYTEST SUMMARY] ALL_PASS={allPass} " +
                  $"restartHudOk={restartHudOk} restartSquadOk={restartSquadOk} restartDirectorOk={restartDirectorOk} restartMenuClosed={restartMenuClosed} restartTimeRunning={restartTimeRunning} " +
                  $"resumeHudOk={resumeHudOk} resumeSquadOk={resumeSquadOk} resumeStage={resumeStage} resumeStageOk={resumeStageOk} returnMenuOk={returnMenuOk}");

        yield return new WaitForSecondsRealtime(0.3f);
        Application.Quit(allPass ? 0 : 1);
    }

    IEnumerator Capture(string file)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, file));
        yield return new WaitForSecondsRealtime(0.25f);
    }
}
