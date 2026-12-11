using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// AAA Single-Language Military Menu System for "ثمن الكرامة" (PRICE OF DIGNITY).
// 100% Arabic RTL OR 100% English LTR — zero mixing.
// Screens: Language -> MainMenu -> StoryHub (Begin the Saga / Resume Current Mission / Mission Select)
//          -> StorySetup -> SquadPicker (3 of 100 Heroes) | MissionSelect | Multiplayer | Options | Pause (ESC).
// Reload-safe via GameLifecycle: Restart Mission & Main Menu cleanly re-bootstrap all 10 HDRP systems!
public class GameStart : MonoBehaviour
{
    public static bool MenuOpen { get; private set; }
    public static float MenuClosedUnscaledAt { get; private set; } = -99f;
    public static bool IsPaused => inst && MenuOpen && (inst.screen == ScreenState.Pause || (inst.screen == ScreenState.Options && inst.returnToPause));
    static GameStart inst;

    public enum ScreenState { Language, MainMenu, StoryHub, MissionSelect, StorySetup, Armory, SquadPicker, Multiplayer, Options, Pause, Character }
    ScreenState screen = ScreenState.Language;

    PlayerController pc; WeaponController wc; ThirdPersonCamera rig;
    bool pcExt, wcExt, rigExt, pcFrozen, wcFrozen, handBack, returnToPause;
    int handFrames; float keepScale = 1f;
    int diffSel = 1, page = 0, roleFilter = -1;
    const int PerPage = 10;

    // Automated multi-screen visual verification (-menushot)
    float shotAt; int shotStep;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { MenuOpen = false; MenuClosedUnscaledAt = -99f; inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (GameLifecycle.PendingIntent != GameLifecycle.ReloadIntent.None) return;
        if (inst || !FindFirstObjectByType<PlayerController>()) return;
        HeroRoster.EnsureDefaultSquad();
        CheckpointSystem.Load();
        inst = new GameObject("Game start").AddComponent<GameStart>();
        string cl = System.Environment.CommandLine;
        if (Difficulty.FromCommandLine(out var level))
        {
            Loc.Set(cl.Contains("-en") ? Loc.Lang.English : Loc.Lang.Arabic);
            HeroRoster.Mode = cl.Contains("-mission") ? HeroRoster.MissionMode.VerticalSlice : HeroRoster.MissionMode.FreeAssault;
            Difficulty.Set(level, "command line");
        }
        else if (cl.Contains("-autotest") || cl.Contains("-batchmode"))
        {
            Loc.Set(Loc.Lang.Arabic);
            HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault;
            Difficulty.Set(Difficulty.Level.Advanced, "automated run");
        }
        else inst.Open();
    }

    // Called cleanly by GameLifecycle on EVERY SceneManager.LoadScene reload (Restart Mission, Main Menu, Resume Checkpoint)
    public static void EnsureBootedAfterReload(GameLifecycle.ReloadIntent intent, int storyPhase)
    {
        if (inst) return;
        HeroRoster.EnsureDefaultSquad();
        CheckpointSystem.Load();
        inst = new GameObject("Game start").AddComponent<GameStart>();
        inst.diffSel = (int)Difficulty.Current;

        if (intent == GameLifecycle.ReloadIntent.OpenMainMenu)
        {
            inst.Open(forceScreen: ScreenState.MainMenu);
            return;
        }

        // Direct deployment after clean scene reload (Restart Mission / Resume Checkpoint / Fresh Launch)
        HeroRoster.MissionMode mode = intent == GameLifecycle.ReloadIntent.StartFreeAssault
            ? HeroRoster.MissionMode.FreeAssault
            : intent == GameLifecycle.ReloadIntent.ResumeCheckpoint || intent == GameLifecycle.ReloadIntent.StartStoryPhase1
            ? HeroRoster.MissionMode.VerticalSlice
            : HeroRoster.Mode;
        inst.StartCoroutine(inst.DeployAfterReloadFrame(mode, storyPhase));
    }

    IEnumerator DeployAfterReloadFrame(HeroRoster.MissionMode mode, int storyPhase)
    {
        // Let all freshly re-booted scene components finish Start() before triggering MissionDirector & SquadManager
        yield return null;
        pc = FindFirstObjectByType<PlayerController>();
        wc = FindFirstObjectByType<WeaponController>();
        rig = FindFirstObjectByType<ThirdPersonCamera>();
        HeroRoster.Mode = mode;
        HeroRoster.EnsureDefaultSquad();
        if (!Difficulty.Chosen) Difficulty.Set((Difficulty.Level)Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1), "reload");
        TimeOfDay.Set(HeroRoster.StartTimeOfDay, true);
        if (wc) { wc.ApplyLoadout(); wc.switchTo = HeroRoster.StartWeapon; } SoldierUniform.DressPlayer();      // (the uniform chosen on the set-up screen: his body and the arms seen in first person)
        var tm = pc ? pc.GetComponent<TacticalMechanics>() : null;
        if (tm) tm.ApplyLoadoutGear();
        MenuOpen = false; returnToPause = false; MenuClosedUnscaledAt = Time.unscaledTime;
        Time.timeScale = 1f; AudioListener.pause = false;
        if (pc) { pc.externalInput = false; pc.frozen = false; }
        if (wc) { wc.externalInput = false; wc.frozen = false; }
        if (rig) rig.externalInput = false;
        if (Application.isFocused) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        MenuMusic.MissionStarted(); StageMusic.StageStarted();
        var director = FindFirstObjectByType<MissionDirector>();
        if (director) director.StartSelectedMission(storyPhase);
    }

    static string Tx(string ar, string en) => UiKit.Tx(ar, en);
    static string Disp(string s) => UiKit.ShapeIfArabic(s);

    void Open(ScreenState? forceScreen = null)
    {
        HeroRoster.EnsureDefaultSquad();
        CheckpointSystem.Load();
        pc = FindFirstObjectByType<PlayerController>();
        wc = FindFirstObjectByType<WeaponController>();
        rig = FindFirstObjectByType<ThirdPersonCamera>();
        if (pc) { pcExt = pc.externalInput; pcFrozen = pc.frozen; pc.externalInput = true; pc.frozen = true; }
        if (wc) { wcExt = wc.externalInput; wcFrozen = wc.frozen; wc.externalInput = true; wc.frozen = true; }
        if (rig) { rigExt = rig.externalInput; rig.externalInput = true; }
        keepScale = Time.timeScale > 0 ? Time.timeScale : 1f; Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        diffSel = (int)Difficulty.Current;
        returnToPause = false;
        screen = forceScreen ?? (Loc.Chosen ? ScreenState.MainMenu : ScreenState.Language);
        MenuOpen = true;
        MenuMusic.Play();                // the march, from the first screen until the first mission
    }

    void Deploy(HeroRoster.MissionMode mode, int storyPhase = 1)
    {
        if (!MenuOpen) return;
        HeroRoster.Mode = mode;
        HeroRoster.EnsureDefaultSquad(); CharacterRoster.ApplyCommandLine();
        MissionLoadout.Capture();      // what goes into the stage, written down: MissionLoadout.Verify checks the stage against it
        Difficulty.Set((Difficulty.Level)Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1), "main menu");
        TimeOfDay.Set(HeroRoster.StartTimeOfDay, true);
        if (wc) { wc.ApplyLoadout(); wc.switchTo = HeroRoster.StartWeapon; } SoldierUniform.DressPlayer();      // (the uniform chosen on the set-up screen: his body and the arms seen in first person)
        var tm = pc ? pc.GetComponent<TacticalMechanics>() : null;
        if (tm) tm.ApplyLoadoutGear();
        MenuOpen = false; returnToPause = false; MenuClosedUnscaledAt = Time.unscaledTime; Time.timeScale = keepScale; AudioListener.pause = false;
        handBack = true; handFrames = 0;
        MenuMusic.MissionStarted(); StageMusic.StageStarted();
        var director = FindFirstObjectByType<MissionDirector>();
        if (director) director.StartSelectedMission(storyPhase);
    }

    public static void OpenPauseMenu(bool toOptions = false) { if (inst) inst.OpenPause(toOptions); }
    public static void ClosePauseMenu() { if (inst && MenuOpen) inst.ResumeFromPause(); }
    public static void OpenScreenForTest(ScreenState st)
    {
        if (!inst) return;
        if (!MenuOpen) inst.Open(st);
        else inst.screen = st;
    }
    // the set-up's own doors, for the test: the same code the buttons run
    public static ScreenState ScreenNow => inst ? inst.screen : ScreenState.MainMenu;
    public static void BeginSetupForTest() { if (inst) { if (!MenuOpen) inst.Open(ScreenState.StoryHub); inst.BeginSetup(); } }
    public static bool ConfirmStepForTest(int step) { if (!inst) return false; int was = MissionLoadout.Done(step) ? 1 : 0; inst.StepDone(step); return MissionLoadout.Done(step) && (was == 0 || true); }
    public static bool LaunchForTest() => inst && inst.TryLaunch();
    public static string SetupMessage => inst ? inst.setupMsg : null;
    public static void DeployForTest(HeroRoster.MissionMode mode, int storyPhase = 1)
    {
        if (inst) inst.Deploy(mode, storyPhase);
    }

    void OpenPause(bool toOptions = false)
    {
        if (MenuOpen && screen != ScreenState.Pause && screen != ScreenState.Options) return;
        if (!pc) pc = FindFirstObjectByType<PlayerController>();
        if (!wc) wc = FindFirstObjectByType<WeaponController>();
        if (!rig) rig = FindFirstObjectByType<ThirdPersonCamera>();
        if (!MenuOpen)
        {
            if (pc) { pcExt = pc.externalInput; pcFrozen = pc.frozen; pc.externalInput = true; pc.frozen = true; }
            if (wc) { wcExt = wc.externalInput; wcFrozen = wc.frozen; wc.externalInput = true; wc.frozen = true; }
            if (rig) { rigExt = rig.externalInput; rig.externalInput = true; }
            keepScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        }
        diffSel = (int)Difficulty.Current;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        returnToPause = true;
        screen = toOptions ? ScreenState.Options : ScreenState.Pause;
        MenuOpen = true;
        MenuMusic.Play();                // the march comes back while the game is paused
    }

    void ResumeFromPause()
    {
        MenuOpen = false;
        returnToPause = false;
        MenuClosedUnscaledAt = Time.unscaledTime;
        Time.timeScale = keepScale > 0f ? keepScale : 1f;
        AudioListener.pause = false;
        handBack = true;
        handFrames = 0;
        MenuMusic.Resumed();
    }

    void HandBack()
    {
        handBack = false;
        if (!MissionDirector.IsCinematicActive)
        {
            if (pc) { pc.externalInput = pcExt; pc.frozen = pcFrozen; }
            if (wc) { wc.externalInput = wcExt; wc.frozen = wcFrozen; }
            if (rig) rig.externalInput = rigExt;
        }
        if (Application.isFocused && !rigExt) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }

    void Update()
    {
        var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
        if (handBack)
        {
            bool held = (k != null && k.anyKey.isPressed) || (m != null && m.leftButton.isPressed) || (g != null && g.buttonSouth.isPressed);
            if (++handFrames >= 2 && !held) HandBack();
            return;
        }
        // Automated multi-screen verification (-menushot)
        if (shotAt == 0 && System.Environment.CommandLine.Contains("-menushot")) shotAt = Time.realtimeSinceStartup + 2.0f;
        if (shotAt > 0 && Time.realtimeSinceStartup > shotAt)
        {
            // each step: show a screen, wait, take its picture
            var steps = new (string file, System.Action show)[]
            {
                ("menu_0_language", () => screen = ScreenState.Language),
                ("menu_1_main_en", () => { Loc.Set(Loc.Lang.English); screen = ScreenState.MainMenu; }),
                ("menu_3_story_setup_en", () => screen = ScreenState.StorySetup),
                ("menu_1_main_ar", () => { Loc.Set(Loc.Lang.Arabic); screen = ScreenState.MainMenu; }),
                ("menu_2_story_hub_ar", () => screen = ScreenState.StoryHub),
                ("menu_3_story_setup_ar", () => screen = ScreenState.StorySetup),
                ("menu_3a_armory_pkm_iron_ar", () => { HeroRoster.MachineGun = 0; HeroRoster.PkmOptic = 0; armFocus = 0; screen = ScreenState.Armory; }),
                ("menu_3b_armory_pkm_holo_ar", () => { HeroRoster.PkmOptic = 1; }),
                ("menu_3c_armory_pkm_dot_ar", () => { HeroRoster.PkmOptic = 2; }),
                ("menu_3d_armory_m249_iron_ar", () => { HeroRoster.MachineGun = 1; HeroRoster.PkmOptic = 0; }),
                ("menu_3e_armory_m249_holo_ar", () => { HeroRoster.PkmOptic = 1; }),
                ("menu_3f_armory_m249_dot_ar", () => { HeroRoster.PkmOptic = 2; }),
                ("menu_3g_armory_second_rpg_ar", () => { SetSecond(1); armFocus = 1; HeroRoster.Grenade = 2; }),
                ("menu_3g2_armory_second_ak74_ar", () => { SetSecond(0); HeroRoster.Rifle = 1; }),
                ("menu_3g3_armory_second_fal_ar", () => { SetSecond(0); HeroRoster.Rifle = 2; }),
                ("menu_3g4_armory_second_g36_ar", () => { SetSecond(0); HeroRoster.Rifle = 3; }),
                ("menu_3g5_armory_ak74_desert_ar", () => { SetSecond(0); HeroRoster.Rifle = 1; HeroRoster.RifleCamo = 1; }),
                ("menu_3g6_armory_fal_desert_ar", () => { HeroRoster.Rifle = 2; }),
                ("menu_3g7_armory_g36_desert_ar", () => { HeroRoster.Rifle = 3; }),
                ("menu_3h_armory_second_svd_ar", () => { SetSecond(2); HeroRoster.Rifle = 0; HeroRoster.RifleCamo = 0; HeroRoster.SvdSuppressed = false; HeroRoster.Grenade = 1; }),
                ("menu_3h2_armory_second_svd_suppressed_ar", () => { HeroRoster.SvdSuppressed = true; }),
                ("menu_3i_armory_m249_holo_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.PkmOptic = 1; armFocus = 0; SetSecond(0); HeroRoster.Grenade = 0; }),
                ("menu_3k_armory_frag_en", () => { armFocus = 2; HeroRoster.Grenade = 0; }),
                ("menu_3l_armory_stun_ar", () => { Loc.Set(Loc.Lang.Arabic); armFocus = 2; HeroRoster.Grenade = 1; }),
                ("menu_3m_armory_smoke_ar", () => { armFocus = 2; HeroRoster.Grenade = 2; }),
                ("menu_3n_armory_pkm_woodland_ar", () => { HeroRoster.MachineGun = 0; HeroRoster.PkmOptic = 0; HeroRoster.MgCamo = 2; armFocus = 0; HeroRoster.Grenade = 0; }),
                ("menu_3n2_armory_pkm_tridesert_ar", () => { HeroRoster.MgCamo = 3; }),
                ("menu_3n3_armory_m249_woodland_ar", () => { HeroRoster.MachineGun = 1; HeroRoster.MgCamo = 2; }),
                ("menu_3n4_armory_m249_saiqa_ar", () => { HeroRoster.MgCamo = 1; }),
                ("menu_3o_armory_svd_woodland_ar", () => { HeroRoster.MgCamo = 0; HeroRoster.MachineGun = 0; SetSecond(2); HeroRoster.SvdCamo = 2; armFocus = 1; }),
                ("menu_3o2_armory_svd_tridesert_ar", () => { HeroRoster.SvdCamo = 3; }),
                ("menu_3o3_armory_svd_earth_ar", () => { HeroRoster.SvdCamo = 4; }),
                ("menu_3p_armory_ak74_woodland_ar", () => { HeroRoster.SvdCamo = 0; SetSecond(0); HeroRoster.Rifle = 1; HeroRoster.RifleCamo = 2; }),
                ("menu_3p2_armory_g36_tridesert_ar", () => { HeroRoster.Rifle = 3; HeroRoster.RifleCamo = 3; }),
                ("menu_3p5_armory_g36_earth_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.RifleCamo = 4; }),
                ("menu_3q1_armory_g36_holo_full", () => { Loc.Set(Loc.Lang.Arabic); HeroRoster.RifleOptic = 1; HeroRoster.RifleCamoFull = true; HeroRoster.RifleCamo = 3; }),
                ("menu_3q2_armory_fal_reddot", () => { HeroRoster.Rifle = GunFactory.RifleFal; HeroRoster.RifleOptic = 2; HeroRoster.RifleCamo = 1; }),
                ("menu_3q3_armory_ak74_4x", () => { HeroRoster.Rifle = GunFactory.RifleAk74; HeroRoster.RifleOptic = 3; HeroRoster.RifleCamoFull = false; HeroRoster.RifleCamo = 2; }),
                ("menu_3q4_armory_ak47_holo", () => { HeroRoster.Rifle = GunFactory.RifleAk47; HeroRoster.RifleOptic = 1; HeroRoster.RifleCamo = 0; }),
                ("menu_3r1_armory_m249_modify_coat_ar", () => { Loc.Set(Loc.Lang.Arabic); HeroRoster.MachineGun = 1; HeroRoster.PkmOptic = 2; HeroRoster.MgCamo = 2; HeroRoster.MgCamoFull = true; ArmShow(WeaponCategory.MachineGun); armModify = true; armPoint = (int)ModPoint.Coat; }),
                ("menu_3r2_armory_ak74_modify_optic_ar", () => { SetSecond(0); HeroRoster.Rifle = GunFactory.RifleAk74; HeroRoster.RifleOptic = 1; HeroRoster.RifleCamo = 4; HeroRoster.RifleCamoFull = true; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Optic; }),
                ("menu_3r3_armory_svd_modify_muzzle_ar", () => { SetSecond(2); HeroRoster.SvdSuppressed = true; HeroRoster.SvdCamo = 3; HeroRoster.SvdCamoFull = true; ArmShow(WeaponCategory.Sniper); armModify = true; armPoint = (int)ModPoint.Muzzle; }),
                ("menu_3r4_armory_svd_ar", () => { armModify = false; }),
                ("menu_3r5_armory_smg_empty_ar", () => { ArmShow(WeaponCategory.Smg); }),
                ("menu_3r6_armory_g36_modify_camo_en", () => { Loc.Set(Loc.Lang.English); SetSecond(0); HeroRoster.Rifle = GunFactory.RifleG36; HeroRoster.RifleOptic = 2; HeroRoster.RifleCamo = 2; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Camo; }),
                ("menu_3r7_armory_launchers_ar", () => { Loc.Set(Loc.Lang.Arabic); armModify = false; SetSecond(1); ArmShow(WeaponCategory.Launcher); }),
                ("menu_3s1_armory_ak74_modify_muzzle_ar", () => { Loc.Set(Loc.Lang.Arabic); SetSecond(0); HeroRoster.Rifle = GunFactory.RifleAk74; HeroRoster.RifleOptic = 2; HeroRoster.RifleCamo = 3; HeroRoster.RifleCamoFull = true; HeroRoster.RifleSuppressed = true; HeroRoster.RifleSide = 2; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Muzzle; }),
                ("menu_3s2_armory_ak74_modify_side_ar", () => { armPoint = (int)ModPoint.Side; }),
                ("menu_3s3_armory_g36_laser_ar", () => { HeroRoster.Rifle = GunFactory.RifleG36; HeroRoster.RifleOptic = 1; HeroRoster.RifleCamo = 2; HeroRoster.RifleCamoFull = false; HeroRoster.RifleSuppressed = true; HeroRoster.RifleSide = 1; ArmShow(WeaponCategory.Rifle); }),
                ("menu_3s4_armory_fal_modify_side_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.Rifle = GunFactory.RifleFal; HeroRoster.RifleOptic = 3; HeroRoster.RifleCamo = 4; HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 2; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Side; }),
                ("menu_3s5_armory_ak47_modify_muzzle_ar", () => { Loc.Set(Loc.Lang.Arabic); HeroRoster.Rifle = GunFactory.RifleAk47; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleSuppressed = true; HeroRoster.RifleSide = 1; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Muzzle; }),
                ("menu_3t1_armory_pkm_modify_coat_ar", () => { Loc.Set(Loc.Lang.Arabic); HeroRoster.MachineGun = 0; HeroRoster.PkmOptic = 1; HeroRoster.MgCamo = 1; HeroRoster.MgCamoFull = true; ArmShow(WeaponCategory.MachineGun); armModify = true; armPoint = (int)ModPoint.Coat; }),
                ("menu_3t2_armory_m249_modify_optic_ar", () => { HeroRoster.MachineGun = 1; HeroRoster.PkmOptic = 2; HeroRoster.MgCamo = 4; HeroRoster.MgCamoFull = false; ArmShow(WeaponCategory.MachineGun); armModify = true; armPoint = (int)ModPoint.Optic; }),
                ("menu_3t3_armory_ak47_modify_optic_ar", () => { SetSecond(0); HeroRoster.Rifle = GunFactory.RifleAk47; HeroRoster.RifleOptic = 2; HeroRoster.RifleCamo = 0; HeroRoster.RifleCamoFull = false; HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 0; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Optic; }),
                ("menu_3t4_armory_svd_modify_camo_wood_ar", () => { SetSecond(2); HeroRoster.SvdSuppressed = false; HeroRoster.SvdCamo = 0; HeroRoster.SvdCamoFull = false; ArmShow(WeaponCategory.Sniper); armModify = true; armPoint = (int)ModPoint.Camo; }),
                ("menu_3t5_armory_svd_modify_camo_saiqa_ar", () => { HeroRoster.SvdCamo = 1; HeroRoster.SvdCamoFull = true; }),
                ("menu_3t6_armory_fal_modify_coat_ar", () => { SetSecond(0); HeroRoster.Rifle = GunFactory.RifleFal; HeroRoster.RifleOptic = 1; HeroRoster.RifleCamo = 2; HeroRoster.RifleCamoFull = true; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Coat; }),
                ("menu_3t7_armory_g36_modify_muzzle_ar", () => { HeroRoster.Rifle = GunFactory.RifleG36; HeroRoster.RifleOptic = 3; HeroRoster.RifleCamo = 3; HeroRoster.RifleSuppressed = true; HeroRoster.RifleSide = 1; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Muzzle; }),
                ("menu_3t8_armory_pkm_modify_coat_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.MachineGun = 0; HeroRoster.PkmOptic = 0; HeroRoster.MgCamo = 2; HeroRoster.MgCamoFull = true; ArmShow(WeaponCategory.MachineGun); armModify = true; armPoint = (int)ModPoint.Coat; }),
                ("menu_3t9_armory_rpg_ar", () => { Loc.Set(Loc.Lang.Arabic); armModify = false; SetSecond(1); ArmShow(WeaponCategory.Launcher); }),
                ("menu_3r8_armory_grenades_ar", () => { HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 0; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleCamoFull = false; HeroRoster.Rifle = 0; HeroRoster.MgCamoFull = false; HeroRoster.SvdCamoFull = false; HeroRoster.SvdSuppressed = false; HeroRoster.SvdCamo = 0; HeroRoster.MgCamo = 0; HeroRoster.MachineGun = 0; HeroRoster.PkmOptic = 0; ArmShow(WeaponCategory.Grenade); }),
                ("menu_3p3_armory_fal_woodland_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.Rifle = 2; HeroRoster.RifleCamo = 2; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamoFull = false; }),
                ("menu_3p4_armory_ak47_ar", () => { Loc.Set(Loc.Lang.Arabic); HeroRoster.Rifle = 0; HeroRoster.RifleCamo = 0; }),
                ("menu_3j_story_setup_m249_ar", () => { Loc.Set(Loc.Lang.Arabic); armFocus = 0; HeroRoster.Grenade = 0; screen = ScreenState.StorySetup; }),
                ("menu_3j2_story_setup_olive_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.Uniform = SoldierUniform.Olive; }),
                ("menu_4_squad_picker_ar", () => { Loc.Set(Loc.Lang.Arabic); HeroRoster.Uniform = 0; screen = ScreenState.SquadPicker; }),
                ("menu_5_mission_select_ar", () => screen = ScreenState.MissionSelect),
                ("menu_6_multiplayer_ar", () => screen = ScreenState.Multiplayer),
                ("menu_7_options_ar", () => { returnToPause = false; optTab = 0; screen = ScreenState.Options; }),
                ("menu_7b_options_play_ar", () => { optTab = 1; }),
                ("menu_7c_options_sound_ar", () => { optTab = 2; }),
                ("menu_7d_options_keys_ar", () => { optTab = 4; }),
                ("menu_7e_options_sound_en", () => { Loc.Set(Loc.Lang.English); optTab = 2; }),
                ("menu_7f_main_ar", () => { Loc.Set(Loc.Lang.Arabic); optTab = 0; screen = ScreenState.MainMenu; }),
                ("live_squad_hud", () => Deploy(HeroRoster.MissionMode.FreeAssault)),
                ("menu_8_pause_en", () => { Loc.Set(Loc.Lang.English); OpenPause(false); }),
                ("menu_8b_pause_ar", () => { Loc.Set(Loc.Lang.Arabic); }),
            };
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../../unity_shots_hdrp"));
            int st = shotStep / 2;
            if (st >= steps.Length) Application.Quit();
            else if (shotStep % 2 == 0) { steps[st].show(); shotAt = Time.realtimeSinceStartup + (steps[st].file.StartsWith("live") ? 3.2f : steps[st].file.Contains("modify") ? 1.2f : 0.6f); }
            else { ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, steps[st].file + ".png")); shotAt = Time.realtimeSinceStartup + 0.4f; }
            shotStep++;
        }

        if (!MenuOpen)
        {
            bool esc = (k != null && k.escapeKey.wasPressedThisFrame) || (g != null && g.startButton.wasPressedThisFrame);
            if (esc) OpenPause(false);
            return;
        }
        if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (TypingName) { if (screen != ScreenState.Character) CommitName(); else return; }          // (typing his name: Escape closes the field - OnGUI - and is not a step back)
        if ((k != null && k.escapeKey.wasPressedThisFrame) || (g != null && g.startButton.wasPressedThisFrame))
        {
            if (screen == ScreenState.Pause) ResumeFromPause();
            else if (screen == ScreenState.Options && returnToPause) screen = ScreenState.Pause;
            else if (screen == ScreenState.Armory) screen = BackOf(MissionLoadout.Weapons);
            else if (screen == ScreenState.SquadPicker) screen = BackOf(MissionLoadout.Comrades);
            else if (screen == ScreenState.Character) screen = BackOf(MissionLoadout.Character);
            else if (screen == ScreenState.StorySetup) screen = BackOf(MissionLoadout.Start);
            else if (screen == ScreenState.MissionSelect) screen = ScreenState.StoryHub;
            else if (screen != ScreenState.Language && screen != ScreenState.MainMenu) screen = ScreenState.MainMenu;
        }
    }

    void OnGUI()
    {
        if (!MenuOpen) return;
        float w = Screen.width, h = Screen.height;
        UiKit.Ensure(h);
        GUI.depth = -1000;

        if (screen == ScreenState.Pause)
        {
            // the frozen battle stays behind, under the same side shade as the main menu
            UiKit.DrawMenuBackdrop(w, h, showcaseSide: true);
        }
        else
        {
            // the combat pictures, changing at random (MenuBackdrop); the title picture only if there are none
            bool pics = MenuBackdrop.Draw(w, h);
            if (!pics && (screen == ScreenState.Language || screen == ScreenState.MainMenu)) DrawTitleBackground(w, h);
            UiKit.DrawMenuBackdrop(w, h, showcaseSide: screen == ScreenState.MainMenu, light: screen == ScreenState.Language, pictures: pics);
        }

        switch (screen)
        {
            case ScreenState.Language: DrawLanguageScreen(w, h); break;
            case ScreenState.MainMenu: DrawMainMenu(w, h); break;
            case ScreenState.StoryHub: DrawStoryHub(w, h); break;
            case ScreenState.MissionSelect: DrawMissionSelect(w, h); break;
            case ScreenState.StorySetup: DrawStorySetup(w, h); break;
            case ScreenState.Armory: DrawArmory(w, h); break;
            case ScreenState.SquadPicker: DrawSquadPicker(w, h); break;
            case ScreenState.Multiplayer: DrawMultiplayer(w, h); break;
            case ScreenState.Options: DrawOptions(w, h); break;
            case ScreenState.Pause: DrawPauseMenu(w, h); break;
            case ScreenState.Character: DrawCharacter(w, h); break;
        }
        DrawMenuMusicToggle(w, h);
        GUI.color = Color.white;
    }

    // ---- SCREEN 0: CINEMATIC LANGUAGE SELECTION ----
    // The title page: the name of the game in the middle and, low down, two small language pills. The picture
    // behind it is Resources/UI/title_bg (any image dropped there is used, cropped to fill the screen); until there is
    // one, the live seafront shows through the tint.
    void DrawLanguageScreen(float w, float h)
    {
        UiKit.LabelShadow(new Rect(0, h * 0.30f, w, h * 0.09f), UiKit.ShapeAr("ثمن الكرامة"), UiKit.StHeroAr, UiKit.TextMain, 2f);
        var stEn = new GUIStyle(UiKit.StHeroEn) { fontSize = Mathf.RoundToInt(h * 0.022f) };
        UiKit.LabelShadow(new Rect(0, h * 0.395f, w, h * 0.04f), "P R I C E   O F   D I G N I T Y", stEn, UiKit.Gold, 1.2f);
        UiKit.DrawGoldDivider(w * 0.44f, h * 0.452f, w * 0.12f);

        // the language choice: a quiet caption and two pills side by side
        var stCap = new GUIStyle(UiKit.StMicroCenter) { font = UiKit.EnFont, fontStyle = FontStyle.Normal, fontSize = Mathf.RoundToInt(h * 0.0135f) };
        UiKit.LabelShadow(new Rect(0, h * 0.792f, w, h * 0.026f), UiKit.ShapeAr("اختر اللغة") + "   ·   SELECT LANGUAGE", new GUIStyle(stCap) { font = UiKit.ArFont }, new Color(0.80f, 0.83f, 0.86f, 0.70f));
        float pw = h * 0.150f, ph = h * 0.042f, gap = h * 0.016f, py = h * 0.826f, px = (w - pw * 2f - gap) * 0.5f;
        if (LangPill(new Rect(px + pw + gap, py, pw, ph), "ع", UiKit.ShapeAr("العربية"), UiKit.ArFontBold, Loc.IsArabic))
        { Loc.Set(Loc.Lang.Arabic); screen = ScreenState.MainMenu; }
        if (LangPill(new Rect(px, py, pw, ph), "EN", "ENGLISH", UiKit.EnFont, !Loc.IsArabic))
        { Loc.Set(Loc.Lang.English); screen = ScreenState.MainMenu; }

        var stFoot = new GUIStyle(UiKit.StMicroCenter) { font = UiKit.EnFont, fontStyle = FontStyle.Normal, fontSize = Mathf.RoundToInt(h * 0.0125f) };
        UiKit.LabelShadow(new Rect(0, h * 0.935f, w, h * 0.024f), "BENGHAZI  ·  DERNA  ·  AJDABIYA     2014 – 2018", stFoot, new Color(0.72f, 0.75f, 0.80f, 0.55f));
    }

    /// <summary>A small rounded language button: a code in a little gold disc, then the language's own name.</summary>
    bool LangPill(Rect r, string code, string name, Font face, bool current)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        float rad = r.height * 0.5f;
        UiKit.Fill(r, hov ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.20f) : new Color(0.02f, 0.025f, 0.035f, 0.62f), rad);
        UiKit.Stroke(r, hov ? UiKit.Gold : current ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.55f) : new Color(1f, 1f, 1f, 0.22f), Mathf.Max(1f, UiKit.U), rad);
        float d = r.height * 0.66f, inset = (r.height - d) * 0.5f;
        var disc = new Rect(r.x + inset, r.y + inset, d, d);
        UiKit.Fill(disc, hov ? UiKit.Gold : new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.78f), d * 0.5f);
        var stCode = new GUIStyle(UiKit.StMicroCenter) { font = code == "EN" ? UiKit.EnFont : UiKit.ArFontBold, fontStyle = code == "EN" ? FontStyle.Bold : FontStyle.Normal, fontSize = Mathf.RoundToInt(d * (code == "EN" ? 0.42f : 0.56f)) };
        GUI.color = new Color(0.06f, 0.06f, 0.07f, 1f); GUI.Label(disc, code == "EN" ? code : UiKit.ShapeAr(code), stCode);
        var stName = new GUIStyle(UiKit.StSmall) { font = face, fontStyle = face == UiKit.EnFont ? FontStyle.Bold : FontStyle.Normal, fontSize = Mathf.RoundToInt(r.height * 0.40f) };
        UiKit.LabelShadow(new Rect(disc.xMax + 4f, r.y, r.xMax - disc.xMax - 4f - inset, r.height), name, stName, hov ? Color.white : new Color(0.90f, 0.92f, 0.94f, 0.92f), 1f);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    static Texture2D titleBg; static bool titleBgTried;
    /// <summary>The picture behind the title page and the main menu, if one has been put in Resources/UI/title_bg.</summary>
    static void DrawTitleBackground(float w, float h)
    {
        if (!titleBgTried) { titleBgTried = true; titleBg = Resources.Load<Texture2D>("UI/title_bg"); }
        if (!titleBg) return;
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(0, 0, w, h), titleBg, ScaleMode.ScaleAndCrop);
    }

    // ---- SCREEN 1: AAA ASYMMETRIC SHOWCASE MAIN MENU ----
    void DrawMainMenu(float w, float h)
    {
        float mw = Mathf.Min(w * 0.47f, h * 0.84f);
        float mx = Loc.IsArabic ? w - mw - w * 0.06f : w * 0.06f;

        var headAlign = Loc.IsArabic ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        var stBig = new GUIStyle(UiKit.StHero) { alignment = headAlign, fontSize = Mathf.RoundToInt(h * 0.054f) };
        var stTag = new GUIStyle(UiKit.StMicroLead) { alignment = headAlign };

        // the name, small and to one side, as the big shooters set it: the menu is the list, not a wall of cards
        UiKit.LabelShadow(new Rect(mx, h * 0.12f, mw, h * 0.07f), Tx("ثمن الكرامة", "PRICE OF DIGNITY"), stBig, UiKit.TextMain, 2f);
        UiKit.Fill(new Rect(Loc.IsArabic ? mx + mw - h * 0.07f : mx, h * 0.198f, h * 0.07f, Mathf.Max(2f, 2f * UiKit.U)), UiKit.Gold, 1f);
        UiKit.LabelShadow(new Rect(mx, h * 0.208f, mw, h * 0.03f),
            Tx("بنغازي  ·  درنة  ·  إجدابيا   2014–2018", "BENGHAZI  ·  DERNA  ·  AJDABIYA   2014–2018"), stTag, UiKit.TextMuted);

        float iw = Mathf.Min(mw * 0.62f, h * 0.46f), ix = Loc.IsArabic ? mx + mw - iw : mx;
        float my = h * 0.34f, ih = h * 0.052f, gap = h * 0.008f;
        string about = null; int row = 0;
        Rect Row() => new Rect(ix, my + (ih + gap) * row++, iw, ih);

        if (MenuItem(Row(), Tx("نمط القصة", "STORY MODE"),
            Tx("بداية الملحمة  ·  استئناف المهمة الحالية  ·  اختيار مهمة", "Begin the saga  ·  Resume the current mission  ·  Mission select"), ref about))
            screen = ScreenState.StoryHub;
        if (MenuItem(Row(), Tx("اللعب الجماعي", "MULTIPLAYER"),
            Tx("المعارك الجماعية عبر الشبكة ومناوشة فرقة المغاوير", "Online co-op  ·  4-man commando skirmish"), ref about))
            screen = ScreenState.Multiplayer;
        if (MenuItem(Row(), Tx("الخيارات", "OPTIONS"),
            Tx("الجرافيك  ·  الصعوبة  ·  توقيت الهجوم  ·  الصوت  ·  اللغة", "Graphics  ·  Difficulty  ·  Time of day  ·  Audio  ·  Language"), ref about))
        { returnToPause = false; screen = ScreenState.Options; }
        if (MenuItem(Row(), Tx("اللغة", "LANGUAGE"), Tx("العربية  ·  English", "العربية  ·  English"), ref about))
            screen = ScreenState.Language;
        row++;   // a gap before leaving the game
        if (MenuItem(Row(), Tx("خروج", "QUIT"), Tx("الخروج إلى سطح المكتب", "Quit to desktop"), ref about, danger: true))
            Application.Quit();

        // what the item under the pointer does, in one muted line under the list
        var stAbout = new GUIStyle(UiKit.StSmallLead) { wordWrap = false };
        UiKit.LabelShadow(new Rect(mx, my + (ih + gap) * row + h * 0.02f, mw, h * 0.03f),
            about ?? Tx("بداية الملحمة  ·  استئناف المهمة الحالية  ·  اختيار مهمة", "Begin the saga  ·  Resume the current mission  ·  Mission select"),
            stAbout, new Color(UiKit.TextMuted.r, UiKit.TextMuted.g, UiKit.TextMuted.b, 0.85f));

        var stBadge = new GUIStyle(UiKit.StMicroLead) { alignment = Loc.IsArabic ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight };
        UiKit.LabelShadow(new Rect(w * 0.03f, h * 0.94f, w * 0.94f, h * 0.03f), Tx("ثمن الكرامة  ·  إصدار تجريبي", "PRICE OF DIGNITY  ·  PREVIEW BUILD"),
            stBadge, new Color(0.75f, 0.78f, 0.82f, 0.55f));
    }

    /// <summary>One line of the main menu: the words alone until the pointer is on it, then a soft band behind them
    /// and a short gold bar at the leading edge.</summary>
    bool MenuItem(Rect r, string label, string about, ref string hoverAbout, bool danger = false)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        if (hov)
        {
            hoverAbout = about;
            Color band = danger ? new Color(0.85f, 0.25f, 0.22f, 0.22f) : new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.16f);
            GUI.color = band;
            if (Loc.IsArabic) GUI.DrawTextureWithTexCoords(r, UiKit.TexGradH ? UiKit.TexGradH : Texture2D.whiteTexture, new Rect(1, 0, -1, 1));
            else GUI.DrawTexture(r, UiKit.TexGradH ? UiKit.TexGradH : Texture2D.whiteTexture);
            float bw = Mathf.Max(3f, 3f * UiKit.U);
            UiKit.Fill(new Rect(Loc.IsArabic ? r.xMax - bw : r.x, r.y + r.height * 0.18f, bw, r.height * 0.64f), danger ? new Color(0.92f, 0.30f, 0.26f) : UiKit.Gold, 1f);
        }
        float pad = 16f * UiKit.U;
        var st = new GUIStyle(UiKit.StBtnLead);
        Color c = danger ? (hov ? new Color(1f, 0.55f, 0.50f) : new Color(0.86f, 0.62f, 0.60f, 0.85f)) : hov ? Color.white : new Color(0.86f, 0.89f, 0.92f, 0.86f);
        UiKit.LabelShadow(new Rect(r.x + pad, r.y, r.width - pad * 2f, r.height), label, st, c);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 1B: STORY MODE SUB-MENU (BEGIN THE SAGA / RESUME CURRENT MISSION / MISSION SELECT) ----
    void DrawStoryHub(float w, float h)
    {
        float pw = Mathf.Min(w * 0.60f, h * 1.04f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.06f, pw, h * 0.058f, Tx("نمط القصة", "STORY MODE"));

        bool hasCp = CheckpointSystem.HasActiveCheckpoint;
        var cp = CheckpointSystem.Data;

        float y = h * 0.20f, ch = h * 0.118f, gap = h * 0.016f;

        // Option 1: بداية الملحمة (Begin the Saga — starts fresh chronological campaign)
        if (StoryHubCard(new Rect(px, y, pw, ch),
            Tx("بداية الملحمة", "BEGIN THE SAGA"),
            Tx("ابدأ القصة من بدايتها إلى نهايتها — تجهيز السلاح وفرقة المغاوير الرباعية ثم الانطلاق في «فجر المنارة»",
               "Begin the full chronological saga — configure loadout & 4-man commando team and launch «Dawn of the Lighthouse»"),
            Tx("حملة جديدة", "NEW CAMPAIGN"),
            UiKit.Gold, enabled: true, featured: true))
        {
            CheckpointSystem.ClearCurrentCheckpoint();
            BeginSetup();
        }

        // Option 2: استئناف المهمة الحالية (Resume Current Mission from last saved Checkpoint)
        string cpSub = hasCp
            ? Tx($"آخر تخزين تلقائي: {cp.phaseTitleAr}   ·   القتلى: {cp.killsAtCheckpoint}",
                 $"Last autosave: {cp.phaseTitleEn}   ·   Kills: {cp.killsAtCheckpoint}")
            : Tx("لا يوجد تخزين تلقائي بعد — ابدأ «بداية الملحمة» ليُحفظ تلقائياً عند كل محور",
                 "No autosave yet — start «Begin the Saga» to autosave at every combat phase");
        string cpTag = hasCp ? Tx($"المرحلة {cp.phaseIndex}/6", $"PHASE {cp.phaseIndex}/6") : Tx("لا يوجد حفظ", "NO SAVE");
        if (StoryHubCard(new Rect(px, y + (ch + gap), pw, ch),
            Tx("استئناف المهمة الحالية", "RESUME CURRENT MISSION"),
            cpSub, cpTag,
            hasCp ? UiKit.Emerald : UiKit.BorderDim, enabled: hasCp, featured: hasCp))
        {
            CheckpointSystem.ApplyCheckpointToRoster();
            diffSel = (int)Difficulty.Current;
            Deploy(HeroRoster.MissionMode.VerticalSlice, cp.phaseIndex);
        }

        // Option 3: اختيار مهمة (Mission Select — unlocks completed missions for replay after finishing chapters)
        string msSub = CheckpointSystem.AnyMissionUnlocked
            ? Tx("اختر إعادة لعب أي مهمة مكتملة من مهام «ثمن الكرامة» بحرية كاملة",
                 "Select and replay any completed chapter of «Price of Dignity»")
            : Tx("يُتاح للاعب اختيار وإعادة أي مرحلة يريدها بعد استكمال مراحل القصة وإكمال اللعبة",
                 "Unlocks mission replay after completing campaign chapters and finishing the story");
        string msTag = CheckpointSystem.AnyMissionUnlocked ? Tx("متاح ✓", "UNLOCKED ✓") : Tx("مغلق — أكمل القصة", "LOCKED — FINISH STORY");
        if (StoryHubCard(new Rect(px, y + (ch + gap) * 2f, pw, ch),
            Tx("اختيار مهمة", "MISSION SELECT"),
            msSub, msTag,
            CheckpointSystem.AnyMissionUnlocked ? UiKit.GoldSoft : new Color(0.68f, 0.72f, 0.76f, 0.92f), enabled: true, featured: false))
        {
            screen = ScreenState.MissionSelect;
        }
    }

    bool StoryHubCard(Rect r, string title, string sub, string badge, Color accent, bool enabled, bool featured)
    {
        bool hov = enabled && r.Contains(Event.current.mousePosition);
        Color fill = !enabled ? new Color(0.05f, 0.055f, 0.065f, 0.72f)
                   : hov ? UiKit.HoverFill
                   : featured ? new Color(0.085f, 0.105f, 0.115f, 0.92f) : UiKit.Obsidian;
        Color bdr = !enabled ? new Color(1f, 1f, 1f, 0.10f) : hov ? accent : featured ? new Color(accent.r, accent.g, accent.b, 0.55f) : UiKit.BorderDim;
        UiKit.DrawGlassPanel(r, fill, bdr, enabled ? accent : new Color(1f, 1f, 1f, 0.14f), brackets: hov || featured, borderThick: hov ? 2f : 1.2f);

        float pad = 24f * UiKit.U;
        var stTitle = r.height < Screen.height * 0.11f ? UiKit.StBtnLead : UiKit.StCardTitle;
        var stSub = UiKit.StSmallWrap;
        var stBadge = UiKit.StTag;

        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.14f, r.width - pad * 2f, r.height * 0.34f), title, stTitle, enabled ? (hov ? Color.white : UiKit.TextMain) : new Color(0.55f, 0.58f, 0.62f));
        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.14f, r.width - pad * 2f, r.height * 0.34f), badge, stBadge, enabled ? accent : UiKit.TextMuted);
        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.52f, r.width - pad * 2f, r.height * 0.38f), sub, stSub, enabled ? (hov ? UiKit.Gold : UiKit.TextMuted) : new Color(0.45f, 0.48f, 0.52f));
        GUI.color = Color.white;
        return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 1C: MISSION SELECT (CHAPTER REPLAY ROADMAP) ----
    void DrawMissionSelect(float w, float h)
    {
        float pw = Mathf.Min(w * 0.64f, h * 1.12f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.06f, pw, h * 0.058f, Tx("اختيار مهمة", "MISSION SELECT"), backTarget: ScreenState.StoryHub);

        bool p1Open = CheckpointSystem.Data.part1Completed;
        var chapters = new (string titleAr, string titleEn, string descAr, string descEn, bool unlocked, bool soon)[]
        {
            ("المهمة 01 · فجر المنارة (كورنيش بنغازي والصابري)", "CHAPTER 01 · DAWN OF THE LIGHTHOUSE (BENGHAZI CORNICHE)",
             "إنزال بحري لفرقة المغاوير الرباعية وتطهير 6 محاور حتى منارة سيدي خريبيش", "Amphibious commando insertion & 6-sector push to Sidi Khreibish Lighthouse", p1Open, false),
            ("المهمة 02 · ليالي الاغتيالات والاستخبارات", "CHAPTER 02 · SHADOWS OF ASSASSINATIONS & INTEL",
             "مهام استطلاع وجمع معلومات وتوثيق جرائم الإرهابيين قبل اندلاع الانتفاضة", "Covert recon, intelligence gathering & witness missions preceding the uprising", false, true),
            ("المهمة 03 · شرارة الانتفاضة وإجدابيا", "CHAPTER 03 · THE UPRISING & AJDABIYA",
             "الدفاع عن المعسكرات ومراكز الشرطة وبداية التحشد لتحرير المدن", "Defending garrisons & police stations and rallying the liberation force", false, true),
            ("المهمة 04 · تحرير محاور بنغازي الكبرى", "CHAPTER 04 · LIBERATION OF BENGHAZI SECTORS",
             "معارك تحرير قنفودة والصابري وسوق الحوت ووسط البلاد", "Major urban battles across Ganfouda, Al-Sabri, Souq Al-Hout & Downtown", false, true),
            ("المهمة 05 · درنة وبناء القوات المسلحة", "CHAPTER 05 · DERNA & REBUILDING THE ARMED FORCES",
             "اقتحام المرتفعات الجبلية وتحرير درنة وتثبيت دعائم الجيش الوطني", "Mountain approaches, liberation of Derna & forging the national army", false, true),
        };

        float y = h * 0.17f, rh = h * 0.100f, gap = h * 0.012f;
        for (int i = 0; i < chapters.Length; i++)
        {
            var c = chapters[i];
            string tag = c.unlocked ? Tx("إعادة المهمة ✓", "REPLAY ✓")
                       : c.soon ? Tx("قريباً في النسخة الكاملة", "COMING SOON")
                       : Tx("أكمل «بداية الملحمة» لفتحها", "COMPLETE SAGA TO UNLOCK");
            if (StoryHubCard(new Rect(px, y + i * (rh + gap), pw, rh),
                Tx(c.titleAr, c.titleEn), Tx(c.descAr, c.descEn), tag,
                c.unlocked ? UiKit.Emerald : UiKit.BorderDim, enabled: c.unlocked, featured: c.unlocked))
            {
                BeginSetup();
            }
        }
    }

    bool IconMenuRow(Rect r, Texture2D icon, string title, string sub, bool featured)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        Color fill = hov ? UiKit.HoverFill : featured ? new Color(0.085f, 0.095f, 0.115f, 0.90f) : UiKit.Obsidian;
        Color border = hov ? UiKit.Gold : featured ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.42f) : UiKit.BorderDim;
        Color leadBar = hov ? UiKit.Gold : featured ? UiKit.GoldSoft : new Color(1, 1, 1, 0.16f);

        UiKit.DrawGlassPanel(r, fill, border, leadBar, brackets: hov, borderThick: hov ? 1.8f : 1f);

        float wellSz = r.height * 0.64f;
        float wellX = Loc.IsArabic ? r.xMax - wellSz - 28f * UiKit.U : r.x + 28f * UiKit.U;
        float wellY = r.y + (r.height - wellSz) * 0.5f;
        var wellR = new Rect(wellX, wellY, wellSz, wellSz);
        UiKit.Fill(wellR, hov ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.18f) : new Color(1, 1, 1, 0.06f), wellSz * 0.5f);
        UiKit.Stroke(wellR, hov ? UiKit.Gold : UiKit.BorderDim, Mathf.Max(1f, UiKit.U), wellSz * 0.5f);

        if (icon)
        {
            float pad = wellSz * 0.24f;
            GUI.color = hov ? UiKit.Gold : UiKit.TextMain;
            GUI.DrawTexture(new Rect(wellX + pad, wellY + pad, wellSz - pad * 2f, wellSz - pad * 2f), icon, ScaleMode.ScaleToFit);
        }

        float tx = Loc.IsArabic ? r.x + 20f * UiKit.U : wellR.xMax + 22f * UiKit.U;
        float tw = r.width - wellSz - 70f * UiKit.U;
        UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.14f, tw, r.height * 0.40f), title, UiKit.StCardTitle, hov ? Color.white : UiKit.TextMain);
        UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.56f, tw, r.height * 0.30f), sub, UiKit.StSmallLead, hov ? UiKit.Gold : UiKit.TextMuted);

        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 2: STORY SETUP (BEGIN THE SAGA — DAWN OF THE LIGHTHOUSE PART 1) ----
    void DrawStorySetup(float w, float h)
    {
        float u = UiKit.U;
        float pw = Mathf.Min(w * 0.90f, h * 1.56f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.028f, pw, h * 0.078f,
            Tx("بداية الملحمة  —  فجر المنارة (الجزء الأول)", "BEGIN THE SAGA  —  DAWN OF THE LIGHTHOUSE (PART 1)"), backTarget: BackOf(MissionLoadout.Start));
        DrawSteps(w, h, MissionLoadout.Start);

        // the briefing
        float by = h * 0.122f, bh = h * 0.100f;
        UiKit.DrawGlassPanel(new Rect(px, by, pw, bh), UiKit.ObsidianDeep, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.40f), UiKit.Gold);
        UiKit.LabelShadow(new Rect(px + 28 * u, by + bh * 0.10f, pw - 56 * u, bh * 0.42f),
            Tx("الموقع: كورنيش بنغازي وحي الصابري ومنارة سيدي خريبيش", "SECTOR: BENGHAZI CORNICHE, AL-SABRI & SIDI KHREIBISH LIGHTHOUSE"), UiKit.StSection, UiKit.Gold);
        UiKit.LabelShadow(new Rect(px + 28 * u, by + bh * 0.52f, pw - 56 * u, bh * 0.38f),
            Tx("معركة حضرية من 6 محاور بإنزال بحري لفرقة المغاوير الرباعية (أنت + 3 رفاق) بالأسلحة الخفيفة والمتوسطة.",
               "6-phase urban assault with amphibious insertion for your 4-man commando team (You + 3 Operators)."), UiKit.StBodyLead, UiKit.TextMain);

        float cy = by + bh + h * 0.020f, gapC = pw * 0.024f, colW = (pw - gapC) * 0.5f, headH = h * 0.040f;
        float col1 = Loc.IsArabic ? px + pw - colW : px;
        float col2 = Loc.IsArabic ? px : px + pw - colW;
        float bodyY = cy + headH + h * 0.006f, bodyH = h * 0.310f;      // (0.385 before the uniform strip came in under it)

        // the weapon he sets out with: its picture, what it is, and the way into the armoury
        UiKit.Section(new Rect(col1, cy, colW, headH), Tx("عتادك: رشاش + سلاح ثانٍ + قنابل + سكين", "YOUR LOAD: MACHINE GUN + SECOND WEAPON + GRENADES + KNIFE"));
        float g = h * 0.012f;
        {
            int ai = MgIndex; var info = Arm(ai);
            float pickW = h * 0.066f; var card = new Rect(col1, bodyY, colW, bodyH - pickW - g);
            UiKit.DrawGlassPanel(card, UiKit.Obsidian, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.55f), UiKit.Gold, brackets: true);
            float pad = 22 * u, imgH = card.height * 0.60f; var img = new Rect(card.x + pad, card.y + pad * 0.7f, card.width - pad * 2, imgH);
            UiKit.Fill(img, Color.white, 10f * u, WeaponPreview.Picture(ai));
            UiKit.Stroke(img, new Color(1, 1, 1, 0.10f), Mathf.Max(1f, u), 10f * u);
            float ty = img.yMax + card.height * 0.03f;
            UiKit.LabelShadow(new Rect(card.x + pad + 8 * u, ty, card.width - pad * 2 - 16 * u, card.height * 0.15f), info.name, UiKit.StCardTitle, Color.white);
            UiKit.LabelShadow(new Rect(card.x + pad + 8 * u, ty + card.height * 0.15f, card.width - pad * 2 - 16 * u, card.height * 0.11f), "+  " + Disp(Loc.WeaponName(HeroRoster.SecondIndex, "")) + (HeroRoster.SecondWeapon == 1 ? " ×4" : "") + "   +  " + GrenadeName(HeroRoster.Grenade) + " ×4   +  " + Tx("سكين", "knife"), UiKit.StSmallLead, UiKit.Gold);
            if (GUI.Button(card, GUIContent.none, GUIStyle.none)) screen = ScreenState.Armory;
            if (SimpleBtn(new Rect(col1, bodyY + bodyH - pickW, colW, pickW), Tx("تغيير العتاد  ·  مستودع السلاح", "CHANGE LOADOUT  ·  THE ARMOURY"), false, UiKit.Gold))
                screen = ScreenState.Armory;
        }

        // the three who go with him
        UiKit.Section(new Rect(col2, cy, colW, headH), Tx("رفاق فرقة المغاوير (3 من أصل 100 بطل)", "YOUR COMMANDO TEAM (3 OF 100 HEROES)"));
        var chosen = HeroRoster.GetSelectedProfiles();
        float pickH = h * 0.066f, sRow = (bodyH - pickH - g * 3f) / 3f;
        for (int i = 0; i < chosen.Count && i < 3; i++)
        {
            var hp = chosen[i];
            var r = new Rect(col2, bodyY + i * (sRow + g), colW, sRow);
            Color roleCol = RoleColor(hp.role);
            UiKit.DrawGlassPanel(r, UiKit.Obsidian, UiKit.BorderDim, roleCol);
            float pad = 30 * u;
            UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.10f, r.width - pad * 2, r.height * 0.46f), Disp(Loc.IsArabic ? hp.nameAr : hp.nameEn), UiKit.StBtnLead, UiKit.TextMain);
            UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.54f, r.width - pad * 2, r.height * 0.36f), Disp(Loc.IsArabic ? HeroRoster.RoleArabic(hp.role) : HeroRoster.RoleEnglish(hp.role)), UiKit.StSmallLead, roleCol);
            // his number in the team, at the far end
            float bs = r.height * 0.46f; var badge = new Rect(Loc.IsArabic ? r.x + pad * 0.7f : r.xMax - pad * 0.7f - bs, r.y + (r.height - bs) * 0.5f, bs, bs);
            UiKit.Fill(badge, new Color(roleCol.r, roleCol.g, roleCol.b, 0.14f), bs * 0.5f); UiKit.Stroke(badge, new Color(roleCol.r, roleCol.g, roleCol.b, 0.7f), Mathf.Max(1f, u), bs * 0.5f);
            UiKit.LabelShadow(badge, (i + 2).ToString(), new GUIStyle(UiKit.StBtnSmall) { font = UiKit.EnFont, fontStyle = FontStyle.Bold }, roleCol);
        }
        var pickBtn = new Rect(col2, bodyY + bodyH - pickH, colW, pickH);
        if (SimpleBtn(pickBtn, Tx("تغيير الرفاق الثلاثة  ·  قائمة الـ 100 بطل", "CHANGE THE THREE  ·  100-HERO ROSTER"), false, UiKit.Emerald))
            screen = ScreenState.SquadPicker;

        // who he goes in as and what he wears: chosen on its own screen, third in the order
        {
            float uy = bodyY + bodyH + h * 0.016f;
            UiKit.Section(new Rect(px, uy, pw, h * 0.036f), Tx("بدلتك (الكمّ واليدان في منظور الشخص الأول يتبعانها)", "YOUR UNIFORM (SLEEVES AND HANDS IN FIRST PERSON FOLLOW IT)"));
            float bwc = pw * 0.24f, gpc = h * 0.012f; var line = new Rect(Loc.IsArabic ? px + bwc + gpc : px, uy + h * 0.042f, pw - bwc - gpc, h * 0.050f);
            UiKit.DrawGlassPanel(line, UiKit.Obsidian, UiKit.BorderDim, UiKit.Gold);
            UiKit.LabelShadow(new Rect(line.x + 22 * u, line.y, line.width - 44 * u, line.height), Tx("ضابط قوات خاصة", "SPECIAL FORCES OFFICER") + "   —   " + UniformName(HeroRoster.Uniform) + (HeroRoster.Sleeves == 1 ? Tx("  ·  أكمام مطويّة", "  ·  SLEEVES ROLLED") : ""), UiKit.StSmallLead, UiKit.TextMain);
            if (SimpleBtn(new Rect(Loc.IsArabic ? px : px + pw - bwc, uy + h * 0.042f, bwc, h * 0.050f), Tx("تغيير اللباس", "CHANGE UNIFORM"), false, new Color(0.78f, 0.71f, 0.58f)))
                screen = ScreenState.Character;
        }
        DrawDifficultyStrip(px, bodyY + bodyH + h * 0.118f, pw, h);

        float lh = h * 0.058f, ly = h * 0.900f, lw = Mathf.Min(pw * 0.34f, w * 0.32f);
        bool rdy = !MissionLoadout.Active || MissionLoadout.Ready;
        if (CtaBtn(new Rect((w - lw) * 0.5f, ly, lw, lh), rdy ? Tx("ابدأ المهمة  —  فجر المنارة", "LAUNCH MISSION") : Tx("أكمل الخطوات أولاً", "FINISH THE STEPS FIRST"), rdy ? UiKit.Crimson : UiKit.Obsidian, rdy ? UiKit.CrimsonHover : UiKit.HoverFill))
            TryLaunch();
    }

    static string UniformName(int k) => k == SoldierUniform.Woodland ? Tx("غابة رباعية · درع زيتي", "WOODLAND · OLIVE CARRIER") : k == SoldierUniform.Forest ? Tx("غابات بنّية · درع مموّه", "FOREST WOODLAND · CAMO CARRIER") : k == SoldierUniform.Olive ? Tx("زيتية · بدلة الجيش", "OLIVE · ARMY FIELD") : k == SoldierUniform.Urban ? Tx("رمادية حضرية · قفاز أسود", "URBAN GREY · BLACK GLOVES") : Tx("صحراوية ثلاثية · درع كويوت", "THREE-COLOUR DESERT · COYOTE CARRIER");

    // ---- SCREEN 2b: THE ARMOURY ----
    // One page for the weapon alone. Down the leading side, everything he can set out with - the PKM in its three
    // versions under a heading of their own; on the other side the picture of the one chosen (the real model, turning),
    // what it is for, its three bars and the figures that matter. What is clicked is what is shown, so there is no
    // doubt which weapon goes into the mission.
    struct ArmInfo { public string name, sub, line1, line2, mag, reload, sightName; public Vector3 stats; }
    static readonly List<int> labelRow = new List<int>(8); static GUIStyle armLab;
    // the part labels' working arrays, kept (the armoury is drawn every frame)
    static readonly GUIContent armGc = new GUIContent();
    static readonly Vector2[,] armAnc = new Vector2[WeaponPreview.PartCount, WeaponPreview.AnchorCount];
    static readonly Rect[] armRects = new Rect[WeaponPreview.PartCount], armLrs = new Rect[WeaponPreview.PartCount];
    static readonly Vector2[] armAts = new Vector2[WeaponPreview.PartCount]; static readonly bool[] armUps = new bool[WeaponPreview.PartCount], armHas = new bool[WeaponPreview.PartCount];
    static ArmInfo Arm(int i)
    {
        // from the weapon catalogue (WeaponCatalog: the ScriptableObjects, or their built-in defaults)
        var (d, v) = WeaponCatalog.Get().ByEntry(i);
        if (d == null) return new ArmInfo { name = "", sub = "", line1 = "", line2 = "", mag = "", reload = "", sightName = "" };
        return Arm(d, v);
    }
    static ArmInfo Arm(WeaponDef d, WeaponVariant v)
    {
        if (d == null) return new ArmInfo { name = "", sub = "", line1 = "", line2 = "", mag = "", reload = "", sightName = "" };
        string S(string ar, string en) => string.IsNullOrEmpty(ar) && string.IsNullOrEmpty(en) ? "" : Tx(ar ?? "", en ?? "");
        return new ArmInfo
        {
            name = S(string.IsNullOrEmpty(v?.nameAr) ? d.nameAr : v.nameAr, string.IsNullOrEmpty(v?.nameEn) ? d.nameEn : v.nameEn),
            sub = S(v?.subAr, v?.subEn), line1 = S(v?.line1Ar, v?.line1En), line2 = S(v?.line2Ar, v?.line2En),
            sightName = S(v?.sightAr, v?.sightEn), stats = v != null ? v.stats : Vector3.zero, mag = v?.mag ?? "", reload = v?.reload ?? ""
        };
    }

    // What one man carries - THE STRICT RULE (README 8a): a machine gun, ONE second weapon, ONE kind of grenade, a knife.
    static int armFocus;                                         // what the big picture shows: 0 the machine gun, 1 the second weapon, 2 the grenades
    static int MgIndex => WeaponPreview.Index(3, HeroRoster.PkmOptic, HeroRoster.MachineGun);
    static int SecondIndex => WeaponPreview.Index(HeroRoster.SecondIndex, HeroRoster.SecondWeapon == 2 && HeroRoster.SvdSuppressed ? 1 : 0, HeroRoster.SecondWeapon == 0 ? GunFactory.Rifle : 0);
    static string GrenadeName(int k) => Tx(GrenadeNameRaw(k, true), GrenadeNameRaw(k, false));
    static string GrenadeNameRaw(int k, bool ar) => k == 1 ? (ar ? "قنابل صوتية" : "Stun grenades") : k == 2 ? (ar ? "قنابل دخانية" : "Smoke grenades") : (ar ? "قنابل يدوية قتالية" : "Frag grenades");
    // the weight of it all on his back, with its ammunition (kg): the reason the rule is what it is
    static float LoadWeight()
    {
        float mg = HeroRoster.MachineGun == 1 ? 7.5f + 4 * 1.6f : 7.5f + 4 * 3.9f;                    // gun + 400 rounds in belts
        float second = HeroRoster.SecondWeapon == 1 ? 6.3f + 4 * 2.6f : HeroRoster.SecondWeapon == 2 ? 2.6f + 6 * 0.35f : 3.5f + 9 * 0.82f
                       + (GunFactory.RifleQuiet ? 0.55f : 0f) + (GunFactory.RifleSideOn == 1 ? 0.12f : GunFactory.RifleSideOn == 2 ? 0.16f : 0f);     // the can; the laser or the light with its clamp
        float nades = 4 * (HeroRoster.Grenade == 1 ? 0.24f : HeroRoster.Grenade == 2 ? 0.54f : 0.45f);
        return mg + second + nades + 0.3f;
    }
    // the four finishes of a gun: its own (named for what it is), then the three camouflages
    // (five in a row: the short names - the summary line under the list names each in full)
    static string[] CamoLabels(string own) => new[] { own, Tx("الصاعقة", "SAIQA"), Tx("غابات", "WOODLAND"), Tx("ثلاثي", "3-COLOUR"), Tx("ترابي", "EARTH") };

    static string LoadoutLine()
    {
        string second = HeroRoster.SecondWeapon == 1 ? Tx("RPG-7 بأربع قذائف", "RPG-7 with 4 rounds") : HeroRoster.SecondWeapon == 2 ? Tx("قناصة SVD" + (HeroRoster.SvdSuppressed ? " بكاتم صوت" : "") + CamoAr(GunFactory.SvdSkin), "SVD rifle" + (HeroRoster.SvdSuppressed ? ", suppressed" : "") + CamoEn(GunFactory.SvdSkin)) : RifleLine(GunFactory.G36 ? "G36" : GunFactory.Fal ? "FAL" : GunFactory.Ak74 ? "AK-74" : "AK-47", GunFactory.RifleSkin);
        var parts = new[] { Disp(Loc.MgName(HeroRoster.MachineGun, HeroRoster.PkmOptic) + (Loc.IsArabic ? CamoAr(GunFactory.MgSkin) + (HeroRoster.MgCamoFull && GunFactory.MgSkin > 0 ? " كامل" : "") : CamoEn(GunFactory.MgSkin) + (HeroRoster.MgCamoFull && GunFactory.MgSkin > 0 ? " full coat" : ""))),
                            second, Tx(GrenadeNameRaw(HeroRoster.Grenade, true) + " ×4", GrenadeNameRaw(HeroRoster.Grenade, false) + " ×4"), Tx("سكين", "knife") };
        // each piece is shaped on its own and the drawer lays them left to right: in Arabic they go in the other way
        // round, so the line still reads machine gun first (it read "knife + grenades + rifle + machine gun")
        if (Loc.IsArabic) System.Array.Reverse(parts);
        return string.Join("   +   ", parts);
    }
    // the rifle in the summary, its finish in the SAME string: Tx shapes each Arabic string on its own, and two shaped
    // strings joined end to end come out in the wrong order (the camouflage ran into the next item)
    static string RifleLine(string name, int camo) => Tx("بندقية " + name + CamoAr(camo) + (camo > 0 && HeroRoster.RifleCamoFull ? " كامل" : "") + OpticAr(GunFactory.RifleOpt) + KitAr, name + " rifle" + CamoEn(camo) + (camo > 0 && HeroRoster.RifleCamoFull ? " full coat" : "") + OpticEn(GunFactory.RifleOpt) + KitEn);
    static string KitAr => (GunFactory.RifleQuiet ? " · كاتم صوت" : "") + (GunFactory.RifleSideOn == 1 ? " · ليزر" : GunFactory.RifleSideOn == 2 ? " · كشاف" : "");
    static string KitEn => (GunFactory.RifleQuiet ? " · suppressed" : "") + (GunFactory.RifleSideOn == 1 ? " · laser" : GunFactory.RifleSideOn == 2 ? " · light" : "");
    // how a carried weapon is fitted out, short (the armoury's list of what he carries)
    static string CamoShortAr(int p) => p == 1 ? "الصاعقة" : p == 2 ? "غابات" : p == 3 ? "صحراوي ثلاثي" : p == 4 ? "صحراوي ترابي" : "";
    static string CamoShortEn(int p) => p == 1 ? "Saiqa" : p == 2 ? "woodland" : p == 3 ? "3-colour" : p == 4 ? "desert earth" : "";
    static string OpticShortAr(int o) => o == 1 ? "هولوغرافي" : o == 2 ? "نقطة حمراء" : o == 3 ? "مكبّر 4x" : "";
    static string OpticShortEn(int o) => o == 1 ? "holo" : o == 2 ? "red dot" : o == 3 ? "4x" : "";
    static string CarryFit(WeaponDef d)
    {
        var ar = new List<string>(4); var en = new List<string>(4);
        void Add(string a, string e) { if (!string.IsNullOrEmpty(a)) { ar.Add(a); en.Add(e); } }
        void Camo(int p, bool full) { if (p > 0) Add(CamoShortAr(p) + (full ? " كامل" : ""), CamoShortEn(p) + (full ? " full coat" : "")); }
        switch (d.binding)
        {
            case WeaponBinding.MachineGun: Add(OpticShortAr(Mathf.Min(HeroRoster.PkmOptic, d.bindingKey == 1 ? 3 : 2)), OpticShortEn(Mathf.Min(HeroRoster.PkmOptic, d.bindingKey == 1 ? 3 : 2))); Camo(GunFactory.MgSkin, GunFactory.MgCamoFull); break;
            case WeaponBinding.Rifle:
                Add(OpticShortAr(GunFactory.RifleOpt), OpticShortEn(GunFactory.RifleOpt)); Camo(GunFactory.RifleSkin, GunFactory.RifleCamoFull);
                if (GunFactory.RifleQuiet) Add("كاتم", "suppressed");
                if (GunFactory.RifleSideOn == 1) Add("ليزر", "laser"); else if (GunFactory.RifleSideOn == 2) Add("كشاف", "light");
                break;
            case WeaponBinding.Svd: if (HeroRoster.SvdSuppressed) Add("كاتم", "suppressed"); Camo(GunFactory.SvdSkin, GunFactory.SvdCamoFull); break;
            case WeaponBinding.Rpg: Add("4 قذائف", "4 rounds"); break;
            case WeaponBinding.Grenade: Add("×4", "×4"); break;
        }
        return ar.Count == 0 ? Tx("كما صُنع", "as issued") : Tx(string.Join(" · ", ar), string.Join(" · ", en));
    }
    static string OpticAr(int o) => o == 1 ? " · هولوغرافي" : o == 2 ? " · نقطة حمراء" : o == 3 ? " · مكبّر 4x" : "";
    static string OpticEn(int o) => o == 1 ? " · holo sight" : o == 2 ? " · red dot" : o == 3 ? " · 4x scope" : "";
    static string CamoAr(int p) => p == 1 ? " · تمويه الصاعقة" : p == 2 ? " · تمويه غابات" : p == 3 ? " · تمويه صحراوي ثلاثي" : p == 4 ? " · تمويه صحراوي ترابي" : "";
    static string CamoEn(int p) => p == 1 ? " in Saiqa desert camo" : p == 2 ? " in woodland camo" : p == 3 ? " in 3-colour desert camo" : p == 4 ? " in desert earth camo" : "";
    static void SetSecond(int k) { HeroRoster.SecondWeapon = k; HeroRoster.PrimaryWeapon = k == 0 ? 0 : 3; }
    static GUIStyle chipStyle;

    // ---- the armoury: the seven kinds of weapon apart (WeaponCatalog), the one looked at, and its modification ----
    // A strip of tabs across the top (the machine guns, the rifles, the snipers, the sub-machine guns, the pistols,
    // the launchers, the grenades); under it on the leading side that kind's weapons, one row each, the one he carries
    // marked; on the other side the weapon looked at - its picture, what it is, its figures - and, for one he carries
    // that can be changed, MODIFY: the picture breaks down into its parts with a label on each (the optic, the
    // magazine, the stock, the fore-end, the muzzle) and the modification points along the bottom (optic, camouflage,
    // coat, muzzle device); the chosen point's choices under them. The rule of what one man carries is unchanged: a
    // machine gun, ONE second weapon (a rifle, the SVD or the RPG), ONE kind of grenade, a knife.
    static WeaponCategory armCat = WeaponCategory.MachineGun; static int lastArmFocus = -1;
    static readonly Dictionary<WeaponCategory, WeaponDef> armViewed = new();
    static bool armModify; static int armPoint;
    enum ModPoint { Optic, Camo, Coat, Muzzle, Side }

    /// <summary>Open the armoury on a kind (the screenshots).</summary>
    void ArmShow(WeaponCategory c) { screen = ScreenState.Armory; armCat = c; armFocus = lastArmFocus = c == WeaponCategory.Grenade ? 2 : c == WeaponCategory.MachineGun ? 0 : 1; armModify = false; WeaponPreview.Explode(false); armViewed.Remove(c); }
    static bool Carried(WeaponDef d) => d && d.binding switch
    {
        WeaponBinding.MachineGun => HeroRoster.MachineGun == d.bindingKey,
        WeaponBinding.Rifle => HeroRoster.SecondWeapon == 0 && GunFactory.Rifle == d.bindingKey,
        WeaponBinding.Svd => HeroRoster.SecondWeapon == 2,
        WeaponBinding.Rpg => HeroRoster.SecondWeapon == 1,
        WeaponBinding.Grenade => HeroRoster.Grenade == d.bindingKey,
        _ => false
    };
    static void Take(WeaponDef d)
    {
        if (!d || !d.Issued) return;
        switch (d.binding)
        {
            case WeaponBinding.MachineGun: HeroRoster.MachineGun = d.bindingKey; if (d.bindingKey == 0 && HeroRoster.PkmOptic == 3) HeroRoster.PkmOptic = 0; break;
            case WeaponBinding.Rifle: SetSecond(0); HeroRoster.Rifle = d.bindingKey; break;
            case WeaponBinding.Svd: SetSecond(2); break;
            case WeaponBinding.Rpg: SetSecond(1); break;
            case WeaponBinding.Grenade: HeroRoster.Grenade = d.bindingKey; break;
        }
    }
    /// <summary>The picture of a weapon as he would carry it (its sight, its muzzle as set).</summary>
    static int EntryOf(WeaponDef d)
    {
        if (!d) return -1;
        switch (d.binding)
        {
            case WeaponBinding.MachineGun: return WeaponPreview.Index(3, Carried(d) ? Mathf.Min(HeroRoster.PkmOptic, d.bindingKey == 1 ? 3 : 2) : 0, d.bindingKey);
            case WeaponBinding.Rifle: return WeaponPreview.Index(0, 0, d.bindingKey);
            case WeaponBinding.Svd: return WeaponPreview.Index(1, HeroRoster.SvdSuppressed ? 1 : 0);
            case WeaponBinding.Rpg: return WeaponPreview.Index(4, 0);
            case WeaponBinding.Grenade: return WeaponPreview.Index(9, 0, d.bindingKey);
        }
        foreach (var v in d.variants) if (v != null && v.previewEntry >= 0) return v.previewEntry;
        return -1;
    }
    static WeaponCategory CategoryOfSecond => HeroRoster.SecondWeapon == 1 ? WeaponCategory.Launcher : HeroRoster.SecondWeapon == 2 ? WeaponCategory.Sniper : WeaponCategory.Rifle;
    static string CatName(WeaponCategory c) => Tx(WeaponCatalog.CategoryAr(c), WeaponCatalog.CategoryEn(c));
    static string CatRule(WeaponCategory c) => c switch
    {
        WeaponCategory.MachineGun => Tx("يحمله كل مقاتل", "EVERY MAN CARRIES ONE"),
        WeaponCategory.Grenade => Tx("نوع واحد × 4  ·  والسكين دائماً", "ONE KIND × 4  ·  KNIFE ALWAYS"),
        WeaponCategory.Smg or WeaponCategory.Pistol => Tx("لا سلاح في هذه الفئة بعد", "NONE ISSUED YET"),
        _ => Tx("السلاح الثاني  —  واحد فقط", "THE SECOND WEAPON  —  ONE ONLY")
    };

    void DrawArmory(float w, float h)
    {
        float u = UiKit.U;
        float pw = Mathf.Min(w * 0.90f, h * 1.56f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.028f, pw, h * 0.078f, Tx("مستودع السلاح  —  عتاد المقاتل", "THE ARMOURY  —  WHAT YOU CARRY"), backTarget: BackOf(MissionLoadout.Weapons));
        DrawSteps(w, h, MissionLoadout.Weapons);
        var cat = WeaponCatalog.Get();
        // the page as it was opened (or set by the screenshots): the machine gun, the second weapon or the grenades
        if (armFocus != lastArmFocus) { lastArmFocus = armFocus; armCat = armFocus == 2 ? WeaponCategory.Grenade : armFocus == 1 ? CategoryOfSecond : WeaponCategory.MachineGun; }
        if (chipStyle == null || chipStyle.fontSize != UiKit.StSmallLead.fontSize || chipStyle.font != UiKit.StSmallLead.font) chipStyle = new GUIStyle(UiKit.StSmallLead) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };

        // ---- the seven kinds, across ----
        float tabsY = h * 0.120f, tabH = h * 0.056f, tg = 6 * u, tw = (pw - tg * (WeaponCatalog.CategoryCount - 1)) / WeaponCatalog.CategoryCount;
        for (int c = 0; c < WeaponCatalog.CategoryCount; c++)
        {
            var wc = (WeaponCategory)c; float rx = Loc.IsArabic ? px + pw - tw - c * (tw + tg) : px + c * (tw + tg);
            var r = new Rect(rx, tabsY, tw, tabH); bool on = armCat == wc, hov = r.Contains(Event.current.mousePosition);
            int n = 0; bool carried = false; foreach (var d in cat.In(wc)) { n++; if (Carried(d)) carried = true; }
            UiKit.DrawGlassPanel(r, on ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, on ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim, null, brackets: on, borderThick: on ? 2f : 1f);
            UiKit.LabelShadow(new Rect(r.x, r.y, r.width, r.height * 0.70f), CatName(wc), chipStyle, n == 0 ? new Color(1, 1, 1, on ? 0.75f : 0.55f) : on ? UiKit.Gold : hov ? Color.white : UiKit.TextMain);
            // under the name: how many there are, and a gold bar if he carries one of them
            // (an empty kind reads as one that is coming - muted gold - not as a broken button)
            UiKit.LabelShadow(new Rect(r.x, r.y + r.height * 0.58f, r.width, r.height * 0.36f), n == 0 ? Tx("قريباً", "SOON") : Tx($"{n} ", $"{n}"), UiKit.StMicroCenter, n == 0 ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.62f) : UiKit.TextMuted);
            if (carried) UiKit.Fill(new Rect(r.x + r.width * 0.30f, r.yMax - 4 * u, r.width * 0.40f, 3 * u), UiKit.Gold, 1.5f * u);
            GUI.color = Color.white;
            if (GUI.Button(r, GUIContent.none, GUIStyle.none) && armCat != wc) { armCat = wc; armModify = false; WeaponPreview.Explode(false); armFocus = lastArmFocus = wc == WeaponCategory.Grenade ? 2 : wc == WeaponCategory.MachineGun ? 0 : 1; }
        }

        float top = tabsY + tabH + h * 0.016f, gapC = pw * 0.022f, listW = pw * 0.34f, viewW = pw - listW - gapC;
        float listX = Loc.IsArabic ? px + pw - listW : px, viewX = Loc.IsArabic ? px : px + listW + gapC;
        float headH = h * 0.034f, rowH = h * 0.070f, chipH = h * 0.050f, g = h * 0.008f, y = top, bottom = h * 0.82f;
        void Head(string t) { UiKit.Section(new Rect(listX, y, listW, headH), t); y += headH + g * 0.7f; }
        bool Row(string name, string sub, bool active, bool dim)
        {
            var r = new Rect(listX, y, listW, rowH); bool hov = r.Contains(Event.current.mousePosition);
            UiKit.DrawGlassPanel(r, active ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, active ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim,
                active ? UiKit.Gold : new Color(1, 1, 1, 0.16f), brackets: active, borderThick: active ? 2f : 1f);
            float pad = 22 * u, rs = 18 * u;
            var ring = new Rect(Loc.IsArabic ? r.x + pad * 0.7f : r.xMax - pad * 0.7f - rs, r.y + (r.height - rs) * 0.5f, rs, rs);
            UiKit.Stroke(ring, active ? UiKit.Gold : new Color(1, 1, 1, dim ? 0.15f : 0.35f), Mathf.Max(1.5f, 2f * u), rs * 0.5f);
            if (active) UiKit.Fill(new Rect(ring.x + rs * 0.27f, ring.y + rs * 0.27f, rs * 0.46f, rs * 0.46f), UiKit.Gold, rs * 0.23f);
            float twd = r.width - pad * 2 - rs - 8 * u, tx = Loc.IsArabic ? r.x + pad + rs + 8 * u : r.x + pad;
            UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.08f, twd, r.height * 0.48f), name, UiKit.StBtnLead, dim ? new Color(1, 1, 1, 0.4f) : active || hov ? Color.white : UiKit.TextMain);
            UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.56f, twd, r.height * 0.36f), sub, UiKit.StMicroLead, active ? UiKit.Gold : UiKit.TextMuted);
            GUI.color = Color.white;
            bool c = GUI.Button(r, GUIContent.none, GUIStyle.none); y += rowH + g; return c;
        }

        // ---- this kind's weapons ----
        Head(CatName(armCat) + "  —  " + CatRule(armCat));
        var list = new List<WeaponDef>(cat.In(armCat));
        if (!armViewed.TryGetValue(armCat, out var viewed) || !list.Contains(viewed)) viewed = list.Find(Carried) ?? (list.Count > 0 ? list[0] : null);
        foreach (var d in list)
        {
            bool carried = Carried(d), issued = d.Issued;
            var info = Arm(d, d.variants.Length > 0 ? d.variants[0] : null);
            string sub = carried ? (string.IsNullOrEmpty(info.mag) ? Tx("معك", "CARRIED") : Loc.IsArabic ? info.mag + "  ·  " + Tx("معك", "") : "CARRIED  ·  " + info.mag) : !issued ? Tx("غير متاح في الميدان بعد", "NOT ISSUED YET") : info.mag;
            if (Row(Tx(d.nameAr, d.nameEn), sub, d == viewed, !issued))
            {
                if (viewed != d) { armModify = false; WeaponPreview.Explode(false); }
                viewed = d; Take(d);
            }
        }
        if (list.Count == 0)
        {
            var r = new Rect(listX, y, listW, rowH * 2.2f);
            UiKit.DrawGlassPanel(r, UiKit.Obsidian, UiKit.BorderDim);
            UiKit.LabelShadow(new Rect(r.x + 20 * u, r.y + r.height * 0.10f, r.width - 40 * u, r.height * 0.40f), Tx("لم يُصرف سلاح من هذه الفئة للسرية بعد.", "No weapon of this kind has been issued to the company yet."), UiKit.StSmallLead, UiKit.TextMain);
            UiKit.LabelShadow(new Rect(r.x + 20 * u, r.y + r.height * 0.52f, r.width - 40 * u, r.height * 0.36f), Tx("تُضاف من كتالوج الأسلحة دون تغيير الواجهة.", "Added from the weapon catalogue, the screen as it is."), UiKit.StMicroLead, UiKit.TextMuted);
            y = r.yMax + g;
        }
        armViewed[armCat] = viewed;

        // ---- the one looked at ----
        int sel = EntryOf(viewed);
        bool canMod = viewed && viewed.Issued && (viewed.camo || viewed.optics || viewed.muzzle) && armCat != WeaponCategory.Grenade;
        if (!canMod && armModify) { armModify = false; WeaponPreview.Explode(false); }
        if (armModify && !Carried(viewed)) Take(viewed);
        if (!armModify) WeaponPreview.Explode(false);
        var view = new Rect(viewX, top, viewW, bottom - top);
        UiKit.DrawGlassPanel(view, UiKit.ObsidianDeep, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.45f));
        float vp = 22 * u, imgW = view.width - vp * 2, imgH = Mathf.Min(imgW / 2.4f, view.height * (armModify ? 0.56f : 0.50f));
        var img = new Rect(view.x + vp + (imgW - imgH * 2.4f) * 0.5f, view.y + vp, imgH * 2.4f, imgH);       // the picture's own shape (1920 x 800): the labels fall on their parts
        if (sel >= 0)
        {
            UiKit.Fill(img, Color.white, 12f * u, WeaponPreview.Picture(sel));
            if (armModify && WeaponPreview.Shown == sel) WeaponPreview.Explode(true);
        }
        else UiKit.LabelShadow(img, viewed ? Tx("لا صورة لهذا السلاح بعد", "NO PICTURE YET") : Tx("الرف فارغ", "THE RACK IS EMPTY"), UiKit.StSmall, UiKit.TextMuted);
        UiKit.Stroke(img, new Color(1, 1, 1, 0.10f), Mathf.Max(1f, u), 12f * u);
        var tag = new Rect(Loc.IsArabic ? img.x + 14 * u : img.xMax - 14 * u - 170 * u, img.y + 14 * u, 170 * u, 34 * u);
        UiKit.Fill(tag, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.92f), 17 * u);
        UiKit.LabelShadow(tag, armModify ? Tx("نقاط التعديل", "MODIFICATION") : Carried(viewed) ? Tx("معك", "CARRIED") : CatName(armCat), UiKit.StMicroCenter, new Color(0.06f, 0.05f, 0.03f), 0f);
        // the modify button on the picture's other top corner
        if (canMod)
        {
            var mb = new Rect(Loc.IsArabic ? img.xMax - 14 * u - 190 * u : img.x + 14 * u, img.y + 14 * u, 190 * u, 36 * u); bool hov = mb.Contains(Event.current.mousePosition);
            UiKit.DrawGlassPanel(mb, armModify ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, armModify || hov ? UiKit.Gold : UiKit.BorderDim, null, brackets: armModify, borderThick: armModify ? 2f : 1f);
            UiKit.LabelShadow(mb, armModify ? Tx("عرض السلاح  ◂", "◂  THE WEAPON") : Tx("تعديل السلاح  ▸", "MODIFY  ▸"), chipStyle, armModify || hov ? UiKit.Gold : UiKit.TextMain);
            GUI.color = Color.white;
            if (GUI.Button(mb, GUIContent.none, GUIStyle.none)) { armModify = !armModify; if (armModify) Take(viewed); WeaponPreview.Explode(armModify); }
        }
        float ix = view.x + vp + 6 * u, iw = view.width - vp * 2 - 12 * u, ty = img.yMax + view.height * 0.020f;
        var sInfo = sel >= 0 ? Arm(sel) : Arm(viewed, viewed && viewed.variants.Length > 0 ? viewed.variants[0] : null);
        if (viewed && sel >= 0 && WeaponCatalog.Get().ByEntry(sel).def != viewed) sInfo = Arm(viewed, viewed.variants.Length > 0 ? viewed.variants[0] : null);

        if (armModify && viewed)
        {
            // the labels on the parts, a fine gold line from each to its part
            float e = WeaponPreview.ExplodeT;
            string[] partAr = { "الأخمص", "جسم السلاح", "الواقي والسبطانة", "الفوهة", "المخزن", "البصريات" };
            string[] partEn = { "STOCK", "RECEIVER", "FORE-END · BARREL", "MUZZLE", "MAGAZINE", "OPTIC" };
            ModPoint[] partPoint = { ModPoint.Camo, ModPoint.Coat, viewed.side ? ModPoint.Side : ModPoint.Coat, ModPoint.Muzzle, ModPoint.Coat, ModPoint.Optic };
            var points = new List<ModPoint>();
            if (viewed.optics && viewed.binding != WeaponBinding.Svd) points.Add(ModPoint.Optic);
            if (viewed.camo) points.Add(ModPoint.Camo);
            if (viewed.camo && viewed.fullCoat) points.Add(ModPoint.Coat);
            if (viewed.muzzle) points.Add(ModPoint.Muzzle);
            if (viewed.side) points.Add(ModPoint.Side);
            if (points.Count == 0) points.Add(ModPoint.Camo);
            if (!points.Contains((ModPoint)armPoint)) armPoint = (int)points[0];
            if (e > 0.6f)
            {
                var lab = armLab ??= new GUIStyle(UiKit.StMicroCenter); float a = Mathf.InverseLerp(0.6f, 1f, e);
                // each label points at a place ON its part (WeaponPreview.PartAnchors: three along it), in a row over or
                // under the picture; of those places and the two ways, the first whose line runs clear of every other
                // part is taken (the receiver's line no longer runs down through the magazine). The top rows keep off
                // the corner tag and the modify button; then each row is spread so no two labels cover each other.
                int pc = WeaponPreview.PartCount; var ats = armAts; var lrs = armLrs; var ups = armUps; var has = armHas;
                WeaponPreview.PartAnchors(armAnc); WeaponPreview.PartRects(armRects);
                float labH = 28 * u, row0Y = img.y + 14 * u, row1Y = img.y + 56 * u, botY = img.yMax - 40 * u;
                float cornerL = 14 * u + (Loc.IsArabic ? 170 : 190) * u + 8 * u, cornerR = 14 * u + (Loc.IsArabic ? 190 : 170) * u + 8 * u;
                Vector2 Scr(Vector2 v) => new Vector2(img.x + v.x * img.width, img.y + (1f - v.y) * img.height);
                bool Clear(int k, Vector2 at, bool up)
                {
                    float end = up ? (k == (int)WeaponPreview.Part.Optic ? row0Y : row1Y) + labH : botY, top = Mathf.Min(at.y, end), bot = Mathf.Max(at.y, end), m = 3 * u;
                    for (int k2 = 0; k2 < pc; k2++)
                    {
                        var pr = armRects[k2]; if (k2 == k || pr.width <= 0) continue;
                        float x0 = img.x + pr.xMin * img.width + m, x1 = img.x + pr.xMax * img.width - m, y0 = img.y + (1f - pr.yMax) * img.height + m, y1 = img.y + (1f - pr.yMin) * img.height - m;
                        if (at.x > x0 && at.x < x1 && bot > y0 && top < y1) return false;
                        // nor may the label itself lie on another part (a raised optic under a top-row label)
                        float ly = up ? (k == (int)WeaponPreview.Part.Optic ? row0Y : row1Y) : botY;
                        if (at.x + 70 * u > x0 && at.x - 70 * u < x1 && ly + labH > y0 && ly < y1) return false;
                    }
                    return true;
                }
                for (int k = 0; k < pc; k++)
                {
                    has[k] = false;
                    bool optic = k == (int)WeaponPreview.Part.Optic, mag = k == (int)WeaponPreview.Part.Magazine;
                    // the fore-end goes up too: under it hang the bipod's legs on the machine guns
                    bool pref = optic || k == (int)WeaponPreview.Part.Stock || k == (int)WeaponPreview.Part.Muzzle || k == (int)WeaponPreview.Part.Fore;
                    int pc0 = -1; bool pu = pref, found = false;
                    for (int pass = 0; pass < 2 && !found; pass++)
                    {
                        bool up = pass == 0 ? pref : !pref;
                        if ((optic && !up) || (mag && up)) continue;
                        for (int c = 0; c < WeaponPreview.AnchorCount && !found; c++)
                        {
                            if (float.IsNaN(armAnc[k, c].x)) continue;
                            if (pc0 < 0) pc0 = c;
                            if (Clear(k, Scr(armAnc[k, c]), up)) { pc0 = c; pu = up; found = true; }
                        }
                    }
                    if (pc0 < 0) continue;
                    has[k] = true; ats[k] = Scr(armAnc[k, pc0]); ups[k] = pu;
                    armGc.text = Tx(partAr[k], partEn[k]); float lbw = Mathf.Max(140 * u, lab.CalcSize(armGc).x + 24 * u);   // as wide as its words ("FORE-END · BARREL")
                    lrs[k] = new Rect(ats[k].x - lbw * 0.5f, pu ? (optic ? row0Y : row1Y) : botY, lbw, labH);
                }
                var row = labelRow;
                for (int rw = 0; rw < 3; rw++)
                {
                    float rowY = rw == 0 ? row0Y : rw == 1 ? row1Y : botY;
                    row.Clear(); for (int k = 0; k < pc; k++) if (has[k] && Mathf.Abs(lrs[k].y - rowY) < 0.5f) row.Add(k);
                    row.Sort((p, q) => lrs[p].x.CompareTo(lrs[q].x));
                    float gap = 8 * u, lo = img.x + (rw == 0 ? cornerL : 4 * u), hi = img.xMax - (rw == 0 ? cornerR : 4 * u);
                    for (int j = 0; j < row.Count; j++) { var r = lrs[row[j]]; r.x = Mathf.Max(r.x, j == 0 ? lo : lrs[row[j - 1]].xMax + gap); lrs[row[j]] = r; }
                    for (int j = row.Count - 1; j >= 0; j--) { var r = lrs[row[j]]; r.x = Mathf.Min(r.x, (j == row.Count - 1 ? hi : lrs[row[j + 1]].x - gap) - r.width); lrs[row[j]] = r; }
                }
                for (int k = 0; k < pc; k++)
                {
                    if (!has[k]) continue;
                    var at = ats[k]; bool up = ups[k]; var lr = lrs[k];
                    // the line leaves the label straight over its point where the label lies over it
                    var ln = new Vector2(Mathf.Clamp(at.x, lr.xMin + 10 * u, lr.xMax - 10 * u), up ? lr.yMax : lr.y);
                    var mp = partPoint[k]; bool live = points.Contains(mp), on = live && armPoint == (int)mp, hov = lr.Contains(Event.current.mousePosition);
                    var col = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, (on ? 1f : 0.6f) * a);
                    UiLine(ln, at, col, Mathf.Max(1f, 1.4f * u));
                    UiKit.Fill(new Rect(at.x - 4 * u, at.y - 4 * u, 8 * u, 8 * u), col, 4 * u);
                    UiKit.DrawGlassPanel(lr, on ? UiKit.ActiveFill : new Color(0.02f, 0.025f, 0.03f, 0.82f * a), on || hov ? UiKit.Gold : new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.4f * a));
                    UiKit.LabelShadow(lr, Tx(partAr[k], partEn[k]), lab, new Color(1, 1, 1, a));
                    GUI.color = Color.white;
                    if (live && GUI.Button(lr, GUIContent.none, GUIStyle.none)) armPoint = (int)mp;
                }
            }
            // the modification points, a row like the dial under the gun, and the chosen one's choices
            string[] ptAr = { "البصريات", "التمويه", "الطلاء", "الفوهة", "على السبطانة" }, ptEn = { "OPTICS", "CAMO PATTERN", "COAT", "MUZZLE", "BARREL CLAMP" };
            float py = ty, ph = view.height * 0.062f, pg = 8 * u, pwd = (iw - pg * (points.Count - 1)) / points.Count;
            for (int k = 0; k < points.Count; k++)
            {
                var r = new Rect(Loc.IsArabic ? ix + iw - pwd - k * (pwd + pg) : ix + k * (pwd + pg), py, pwd, ph);
                bool on = armPoint == (int)points[k], hov = r.Contains(Event.current.mousePosition);
                UiKit.DrawGlassPanel(r, on ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, on ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim, null, brackets: on, borderThick: on ? 2f : 1f);
                UiKit.LabelShadow(r, Tx(ptAr[(int)points[k]], ptEn[(int)points[k]]), chipStyle, on ? UiKit.Gold : UiKit.TextMain);
                GUI.color = Color.white;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) armPoint = (int)points[k];
            }
            py += ph + view.height * 0.020f;
            // the choices of the point chosen
            string[] labels; int active; System.Action<int> set;
            var pnt = (ModPoint)armPoint;
            bool mgW = viewed.binding == WeaponBinding.MachineGun, rifleW = viewed.binding == WeaponBinding.Rifle, svdW = viewed.binding == WeaponBinding.Svd;
            if (pnt == ModPoint.Optic && mgW)
            {
                labels = viewed.bindingKey == 1 ? new[] { Tx("بدون ناظور", "IRON"), Tx("هولوغرافي", "HOLO"), Tx("نقطة حمراء", "RED DOT"), Tx("ناظور 4×", "4x") } : new[] { Tx("بدون ناظور", "IRON"), Tx("هولوغرافي", "HOLO"), Tx("نقطة حمراء", "RED DOT") };
                active = HeroRoster.PkmOptic; set = k => HeroRoster.PkmOptic = k;
            }
            else if (pnt == ModPoint.Optic)
            {
                labels = new[] { viewed.bindingKey == GunFactory.RifleG36 ? Tx("منظاره الأصلي", "ITS REFLEX") : Tx("التصويب الحديدي", "IRON SIGHTS"), Tx("هولوغرافي", "HOLO"), Tx("نقطة حمراء", "RED DOT"), Tx("مكبّر 4x", "4x SCOPE") };
                active = GunFactory.RifleOpt; set = k => HeroRoster.RifleOptic = k;
            }
            else if (pnt == ModPoint.Camo)
            {
                labels = CamoLabels(mgW ? (viewed.bindingKey == 1 ? Tx("بوليمر", "POLYMER") : Tx("خشب", "WOOD")) : svdW ? Tx("خشب", "WOOD") : Tx("بوليمر أسود", "BLACK"));
                active = mgW ? GunFactory.MgSkin : svdW ? GunFactory.SvdSkin : GunFactory.RifleSkin;
                set = k => { if (mgW) HeroRoster.MgCamo = k; else if (svdW) HeroRoster.SvdCamo = k; else HeroRoster.RifleCamo = k; };
            }
            else if (pnt == ModPoint.Coat)
            {
                labels = new[] { Tx("التمويه على الأخمص والواقي", "FURNITURE ONLY"), Tx("طلاء كامل للسلاح", "FULL COAT") };
                active = (mgW ? HeroRoster.MgCamoFull : svdW ? HeroRoster.SvdCamoFull : HeroRoster.RifleCamoFull) ? 1 : 0;
                set = k =>
                {
                    bool f = k == 1;
                    if (mgW) { HeroRoster.MgCamoFull = f; if (f && HeroRoster.MgCamo == 0) HeroRoster.MgCamo = 1; }
                    else if (svdW) { HeroRoster.SvdCamoFull = f; if (f && HeroRoster.SvdCamo == 0) HeroRoster.SvdCamo = 1; }
                    else { HeroRoster.RifleCamoFull = f; if (f && HeroRoster.RifleCamo == 0) HeroRoster.RifleCamo = 1; }
                };
            }
            else if (pnt == ModPoint.Side)
            {
                labels = new[] { Tx("لا شيء", "NOTHING"), Tx("ليزر مرئي", "VISIBLE LASER"), Tx("كشاف السلاح", "WEAPON LIGHT") };
                active = GunFactory.RifleSideOn; set = k => HeroRoster.RifleSide = k;
            }
            else if (rifleW)
            {
                // the rifle's own device by its name: the AK-47's slant compensator, the AK-74's brake, the others' flash hiders
                int rk = viewed.bindingKey;
                labels = new[] { rk == GunFactory.RifleAk47 ? Tx("معوّض الفوهة", "COMPENSATOR") : rk == GunFactory.RifleAk74 ? Tx("كابح الارتداد", "MUZZLE BRAKE") : Tx("مخمد اللهب", "FLASH HIDER"), Tx("كاتم صوت", "SUPPRESSOR") };
                active = HeroRoster.RifleSuppressed ? 1 : 0; set = k => HeroRoster.RifleSuppressed = k == 1;
            }
            else { labels = new[] { Tx("مخمد اللهب", "FLASH HIDER"), Tx("كاتم صوت", "SUPPRESSOR") }; active = HeroRoster.SvdSuppressed ? 1 : 0; set = k => HeroRoster.SvdSuppressed = k == 1; }
            {
                int n = labels.Length; float cg = 8 * u, cw = (iw - cg * (n - 1)) / n;
                for (int i = 0; i < n; i++)
                {
                    var r = new Rect(Loc.IsArabic ? ix + iw - cw - i * (cw + cg) : ix + i * (cw + cg), py, cw, chipH); bool on = active == i, hov = r.Contains(Event.current.mousePosition);
                    UiKit.DrawGlassPanel(r, on ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, on ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim, on ? UiKit.Gold : new Color(1, 1, 1, 0.16f), borderThick: on ? 2f : 1f);
                    UiKit.LabelShadow(r, labels[i], chipStyle, on ? UiKit.Gold : hov ? Color.white : UiKit.TextMain);
                    GUI.color = Color.white;
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none)) set(i);
                }
                py += chipH + view.height * 0.018f;
            }
            // the line under the choices says what the choice now made IS (read from the same state as the picture,
            // the list of what he carries and the summary line), then what it does
            int opNow = mgW ? Mathf.Min(HeroRoster.PkmOptic, viewed.bindingKey == 1 ? 3 : 2) : GunFactory.RifleOpt;
            int skNow = mgW ? GunFactory.MgSkin : svdW ? GunFactory.SvdSkin : GunFactory.RifleSkin;
            bool fullNow = mgW ? GunFactory.MgCamoFull : svdW ? GunFactory.SvdCamoFull : GunFactory.RifleCamoFull;
            string hint = pnt switch
            {
                ModPoint.Optic => opNow == 1 ? Tx("هولوغرافي: حلقة ونقطة سريعتان في القتال القريب، على سكة بيكاتيني؛ التصويب على نقطة عينه.", "Holographic: a quick ring and dot for close fighting, on a Picatinny rail; aimed on its own eye point.")
                                : opNow == 2 ? Tx("نقطة حمراء: نقطة صغيرة دقيقة حتى 300 م، في أنبوبها على سكة بيكاتيني.", "Red dot: a small, precise dot out to 300 m, in its tube on a Picatinny rail.")
                                : opNow == 3 ? Tx("مكبّر 4x: للمسافات البعيدة؛ المجال ضيّق والتصويب أبطأ.", "4x scope: for long range; a narrow view, slower to aim.")
                                : Tx("بلا ناظور: التصويب بمنظاره الأصلي، والمجال كله أمامك.", "No optic: its own sights, the whole view open."),
                ModPoint.Camo => skNow == 0 ? Tx("لونه الأصلي: بلا تمويه.", "Its own finish: no camouflage.")
                                : Tx("تمويه " + CamoShortAr(skNow) + (fullNow ? " على السلاح كله" : " على الأخمص والواقي") + ": النقشة بالمتر، لا تتمدد على القطع الطويلة ولا تطمس الخامات.",
                                     CamoShortEn(skNow) + (fullNow ? " over the whole gun" : " on the furniture") + ": laid in metres, never stretched, the textures still read."),
                ModPoint.Coat => !fullNow ? Tx("التمويه على الأخمص والواقي فقط؛ الفولاذ بلونه الأصلي.", "The camouflage on the furniture only; the steel in its own finish.")
                               : mgW ? Tx("طلاء كامل: الجسم والغطاء والبصريات؛ السبطانة تبقى عارية لأن حرارتها تحرق الطلاء.", "Full coat: the receiver, the cover and the optic bodies; the barrel stays bare: its heat burns paint off.")
                               : svdW ? Tx("طلاء كامل: الجسم والكاتم؛ السبطانة والزجاج يبقيان كما هما.", "Full coat: the receiver and the can; the barrel and the glass stay as they are.")
                               : Tx("طلاء كامل: الفولاذ والمخزن والسكة وأجسام المناظير والكاتم والمشبك؛ الزجاج والعدسات تبقى كما هي.", "Full coat: the steel, the magazine, the rail, the optic bodies, the can and the clamp; the glass and the lenses stay as they are."),
                ModPoint.Side => GunFactory.RifleSideOn == 2 ? Tx("كشاف السلاح: على مشبك أمام الواقي، بعيداً عن يدك. يُشعل ويُطفأ بالزر L.", "Weapon light: on a clamp ahead of the handguard, clear of your hand. L switches it on and off.")
                               : GunFactory.RifleSideOn == 1 ? Tx("ليزر مرئي: نقطة حمراء حيث تشير السبطانة؛ الرمي من الورك أدقّ. تختفي حين تنظر من الناظور.", "Visible laser: a red dot where the bore points; hip fire lands closer. It goes when you look through the sights.")
                               : Tx("لا شيء على السبطانة: أخفّ وأنظف.", "Nothing on the barrel: lighter and cleaner."),
                _ => rifleW ? (GunFactory.RifleQuiet ? Tx("كاتم صوت فوق جهاز الفوهة: لا لهب، والعدو لا يسمع الطلقة إلا من قريب، والارتداد أخفّ قليلاً.", "Suppressor over the muzzle device: no flame, the enemy hears the shot only close by, a little less kick.")
                                                     : Tx("جهاز الفوهة الأصلي: الوميض والصوت كاملان؛ أقصر وأخفّ.", "Its own muzzle device: the full flash and report; shorter and lighter."))
                            : HeroRoster.SvdSuppressed ? Tx("كاتم صوت: يخفي اللهب ويخفض الصوت؛ فرقعة الطلقة تبقى لأنها أسرع من الصوت.", "Suppressor: hides the flash and lowers the report; the bullet's crack stays: it is supersonic.")
                            : Tx("مخمد اللهب: يخفي الوميض عن عينك، والصوت كامل.", "Flash hider: keeps the flash out of your eye; the full report.")
            };
            UiKit.LabelShadow(new Rect(ix, py, iw, view.height * 0.050f), hint, UiKit.StMicroLead, UiKit.TextMuted);
        }
        else if (!viewed)
        {
            // an empty kind: one quiet line, no empty stats
            UiKit.LabelShadow(new Rect(ix, ty + view.height * 0.04f, iw, view.height * 0.06f), Tx("ما يُصرف من هذه الفئة يظهر هنا بصورته ومواصفاته.", "What is issued of this kind shows here, its picture and its figures."), UiKit.StSmallLead, UiKit.TextMuted);
        }
        else
        {
            UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.072f), sInfo.name, UiKit.StTitle, Color.white); ty += view.height * 0.076f;
            UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.048f), sInfo.sub, UiKit.StSubLead, UiKit.Gold); ty += view.height * 0.058f;
            UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.046f), sInfo.line1, UiKit.StSmallLead, UiKit.TextMain); ty += view.height * 0.046f;
            UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.046f), sInfo.line2, UiKit.StSmallLead, UiKit.TextMain); ty += view.height * 0.060f;
            bool nade = armCat == WeaponCategory.Grenade;
            string[] names = nade ? new[] { Tx("القوة القاتلة", "LETHALITY"), Tx("مدى الرمي", "THROW"), Tx("—", "—"), Tx("العدد", "CARRIED"), Tx("الصاعق (ث)", "FUZE (S)") }
                : new[] { Tx("الضرر", "DAMAGE"), Tx("المدى", "RANGE"), Tx("معدل النيران", "FIRE RATE"), Tx("المخزن / الاحتياط", "LOADED / RESERVE"), Tx("زمن التلقيم (ث)", "RELOAD (S)") };
            float sg = 18 * u, sw = (iw - sg * 4) / 5f, cellH = view.yMax - vp - ty;
            var num = new GUIStyle(UiKit.StBtnLead) { font = UiKit.EnFont, fontStyle = FontStyle.Bold };
            for (int i = 0; i < 5; i++)
            {
                float sx = Loc.IsArabic ? view.xMax - vp - 6 * u - sw - i * (sw + sg) : ix + i * (sw + sg);
                UiKit.LabelShadow(new Rect(sx, ty, sw, cellH * 0.42f), names[i], UiKit.StMicroLead, new Color(UiKit.TextMain.r, UiKit.TextMain.g, UiKit.TextMain.b, 0.82f));
                if (i < 3) { if (!nade || i < 2) UiKit.Meter(new Rect(sx, ty + cellH * 0.60f, sw, Mathf.Max(6f, 9f * u)), sInfo.stats[i], UiKit.Gold); }
                else UiKit.LabelShadow(new Rect(sx, ty + cellH * 0.40f, sw, cellH * 0.55f), i == 3 ? sInfo.mag : sInfo.reload, num, Color.white);
            }
        }
        // the list's side below the rows: what he carries, kind by kind (a click opens that kind)
        {
            float ch = rowH * 0.80f, ry = Mathf.Max(y + g, bottom - (ch + g) * 3 - headH - g);
            y = ry; Head(Tx("ما تحمله", "WHAT YOU CARRY"));
            var mine = new[] { (WeaponCategory.MachineGun, cat.Find(WeaponBinding.MachineGun, HeroRoster.MachineGun)),
                               (CategoryOfSecond, HeroRoster.SecondWeapon == 1 ? cat.Find(WeaponBinding.Rpg, 0) : HeroRoster.SecondWeapon == 2 ? cat.Find(WeaponBinding.Svd, 0) : cat.Find(WeaponBinding.Rifle, GunFactory.Rifle)),
                               (WeaponCategory.Grenade, cat.Find(WeaponBinding.Grenade, HeroRoster.Grenade)) };
            foreach (var (c, d) in mine)
            {
                var r = new Rect(listX, y, listW, ch); bool hov = r.Contains(Event.current.mousePosition);
                UiKit.DrawGlassPanel(r, hov ? UiKit.HoverFill : UiKit.Obsidian, hov ? UiKit.GoldSoft : UiKit.BorderDim);
                var half = listW * 0.28f; float nx = Loc.IsArabic ? r.x + 14 * u : r.x + half + 20 * u, nw = listW - half - 34 * u;
                UiKit.LabelShadow(new Rect(Loc.IsArabic ? r.xMax - half - 14 * u : r.x + 14 * u, r.y, half, r.height), CatName(c), UiKit.StMicroLead, UiKit.Gold);
                // the weapon, and under it how it is fitted out NOW (its optic, finish, muzzle, what is on its barrel):
                // read from the same state the picture and the summary line read, so all three change together
                string fit = d ? CarryFit(d) : "";
                UiKit.LabelShadow(new Rect(nx, r.y + r.height * (fit.Length > 0 ? 0.06f : 0f), nw, r.height * (fit.Length > 0 ? 0.50f : 1f)), d ? Tx(d.nameAr, d.nameEn) : "—", UiKit.StSmallLead, UiKit.TextMain);
                if (fit.Length > 0) UiKit.LabelShadow(new Rect(nx, r.y + r.height * 0.52f, nw, r.height * 0.42f), fit, UiKit.StMicroLead, UiKit.TextMuted);
                GUI.color = Color.white;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && armCat != c) { armCat = c; armModify = false; WeaponPreview.Explode(false); armFocus = lastArmFocus = c == WeaponCategory.Grenade ? 2 : c == WeaponCategory.MachineGun ? 0 : 1; }
                y += ch + g;
            }
        }

        // ---- all of it in one line, and what it weighs ----
        var strip = new Rect(px, bottom + h * 0.012f, pw, h * 0.046f);
        UiKit.DrawGlassPanel(strip, UiKit.Obsidian, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f));
        float wgt = LoadWeight(), wcol = 150 * u;
        UiKit.LabelShadow(new Rect(strip.x + 22 * u + (Loc.IsArabic ? wcol : 0), strip.y, strip.width - 44 * u - wcol, strip.height), (Loc.IsArabic ? LoadoutLine() + "      " + Tx("عتادك:", "") : "YOU CARRY:  " + LoadoutLine()), UiKit.StSmallLead, UiKit.TextMain);
        UiKit.LabelShadow(new Rect(Loc.IsArabic ? strip.x + 14 * u : strip.xMax - 14 * u - wcol, strip.y, wcol, strip.height), Tx($"≈ {wgt:F0} كغ", $"≈ {wgt:F0} kg"), chipStyle, wgt > 34f ? new Color(1f, 0.55f, 0.35f) : UiKit.Gold);

        float lh = h * 0.056f, ly = Mathf.Min(h * 0.925f, strip.yMax + h * 0.018f), lw = Mathf.Min(pw * 0.32f, w * 0.30f);
        if (CtaBtn(new Rect((w - lw) * 0.5f, ly, lw, lh), StepLabel(MissionLoadout.Weapons, Tx("تأكيد العتاد والعودة", "CONFIRM LOADOUT")), UiKit.Crimson, UiKit.CrimsonHover))
        { armModify = false; WeaponPreview.Explode(false); StepDone(MissionLoadout.Weapons); }
    }

    // a thin straight line between two points on the screen (the label to its part)
    static void UiLine(Vector2 a, Vector2 b, Color c, float width)
    {
        var d = b - a; float len = d.magnitude; if (len < 0.5f) return;
        var m = GUI.matrix; float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        GUIUtility.RotateAroundPivot(ang, a);
        GUI.color = Color.white; GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, 0f);
        GUI.matrix = m;
    }

    // a weapon to choose: its name, what it is for, and three bars - damage, range, rate of fire
    bool WeaponCard(Rect r, string title, string sub, Vector3 stats, bool active)
    {
        float u = UiKit.U; bool hov = r.Contains(Event.current.mousePosition);
        Color fill = active ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian;
        Color bdr = active ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim;
        UiKit.DrawGlassPanel(r, fill, bdr, active ? UiKit.Gold : new Color(1, 1, 1, 0.16f), brackets: active, borderThick: active ? 2f : 1f);
        float pad = 28 * u, iw = r.width - pad * 2;
        // the mark of the one chosen: a ring at the far end, filled when it is this one
        float rs = 22 * u; var ring = new Rect(Loc.IsArabic ? r.x + pad * 0.75f : r.xMax - pad * 0.75f - rs, r.y + r.height * 0.14f, rs, rs);
        UiKit.Stroke(ring, active ? UiKit.Gold : new Color(1, 1, 1, 0.35f), Mathf.Max(1.5f, 2f * u), rs * 0.5f);
        if (active) UiKit.Fill(new Rect(ring.x + rs * 0.27f, ring.y + rs * 0.27f, rs * 0.46f, rs * 0.46f), UiKit.Gold, rs * 0.23f);
        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.08f, iw, r.height * 0.28f), title, UiKit.StBtnLead, active || hov ? Color.white : UiKit.TextMain);
        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.36f, iw, r.height * 0.20f), sub, UiKit.StSmallLead, active ? UiKit.Gold : UiKit.TextMuted);
        string[] names = { Tx("الضرر", "DAMAGE"), Tx("المدى", "RANGE"), Tx("معدل النيران", "FIRE RATE") };
        float sg = 16 * u, sw = (iw - sg * 2) / 3f, sy = r.y + r.height * 0.62f;
        for (int i = 0; i < 3; i++)
        {
            float sx = Loc.IsArabic ? r.xMax - pad - sw - i * (sw + sg) : r.x + pad + i * (sw + sg);
            UiKit.LabelShadow(new Rect(sx, sy, sw, r.height * 0.17f), names[i], UiKit.StMicroLead, UiKit.TextMuted);
            UiKit.Meter(new Rect(sx, sy + r.height * 0.20f, sw, Mathf.Max(4f, 6f * u)), stats[i], active ? UiKit.Gold : new Color(0.80f, 0.84f, 0.88f, 0.85f));
        }
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // the one button on a screen that starts things
    bool CtaBtn(Rect r, string label, Color fill, Color fillHover)
    {
        bool hov = r.Contains(Event.current.mousePosition); float u = UiKit.U, rad = 12f * u;
        float o = (hov ? 6f : 4f) * u;
        UiKit.Stroke(new Rect(r.x - o, r.y - o, r.width + o * 2, r.height + o * 2), new Color(fill.r, fill.g, fill.b, hov ? 0.34f : 0.20f), o, rad + o);
        UiKit.Fill(new Rect(r.x, r.y + 4f * u, r.width, r.height), new Color(0, 0, 0, 0.4f), rad);
        UiKit.Fill(r, hov ? fillHover : fill, rad, UiKit.TexGradV);
        UiKit.Stroke(r, new Color(1f, 1f, 1f, hov ? 0.55f : 0.28f), Mathf.Max(1f, 1.5f * u), rad);
        UiKit.LabelShadow(r, label, UiKit.StCta, Color.white, 2f);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    static Color RoleColor(HeroRoster.Role r) => r switch
    {
        HeroRoster.Role.Commander => UiKit.Gold,
        HeroRoster.Role.Breacher => new Color(0.95f, 0.34f, 0.26f),
        HeroRoster.Role.Sniper => new Color(0.38f, 0.78f, 0.96f),
        HeroRoster.Role.Support => new Color(0.96f, 0.64f, 0.24f),
        HeroRoster.Role.Medic => UiKit.Emerald,
        _ => new Color(0.68f, 0.76f, 0.84f)
    };

    void DrawDifficultyStrip(float px, float dy, float pw, float h)
    {
        UiKit.Section(new Rect(px, dy, pw, h * 0.040f),
            Tx("مستوى صعوبة المعركة (قوة الخصوم وعددهم وشراستهم)", "COMBAT DIFFICULTY (ENEMY STRENGTH, NUMBERS & AGGRESSION)"));
        Color[] tierCols = { UiKit.Emerald, UiKit.Gold, new Color(0.96f, 0.56f, 0.20f), new Color(0.95f, 0.22f, 0.18f) };
        float gp = h * 0.012f, bw4 = (pw - gp * 3f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            float rx = Loc.IsArabic ? px + (3 - i) * (bw4 + gp) : px + i * (bw4 + gp);
            if (SimpleBtn(new Rect(rx, dy + h * 0.047f, bw4, h * 0.066f), Disp(Loc.DifficultyName((Difficulty.Level)i)), diffSel == i, tierCols[i]))
                diffSel = i;
        }
        var dp = Difficulty.Profiles[Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1)];
        string desc = Loc.IsArabic ? UiKit.ShapeAr(dp.arabicLine) : dp.line;
        UiKit.LabelShadow(new Rect(px, dy + h * 0.120f, pw, h * 0.036f), desc, UiKit.StSmall, UiKit.TextMuted);
    }

    // ---- SCREEN 3: 100-HERO SQUAD PICKER ----
    void DrawSquadPicker(float w, float h)
    {
        HeroRoster.EnsureLoaded();
        float pw = Mathf.Min(w * 0.88f, h * 1.50f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.03f, pw, h * 0.072f,
            Tx($"اختيار رفاق المغاوير ({HeroRoster.SelectedSquad.Count} / {HeroRoster.SquadSize} من أصل {HeroRoster.RosterCapacity} بطل)", $"SELECT COMMANDOS ({HeroRoster.SelectedSquad.Count} / {HeroRoster.SquadSize} OF {HeroRoster.RosterCapacity} HEROES)"), backTarget: BackOf(MissionLoadout.Comrades));

        float fy = h * 0.118f, fh = h * 0.054f;
        string[] fAr = { $"الكل ({HeroRoster.RosterCapacity})", "قيادة", "اقتحام", "قنص", "إسناد", "استطلاع", "إسعاف" };
        string[] fEn = { $"ALL ({HeroRoster.RosterCapacity})", "COMMAND", "BREACHER", "SNIPER", "SUPPORT", "RECON", "MEDIC" };
        float fw = (pw - (fAr.Length - 1) * 6f) / fAr.Length;
        for (int i = 0; i < fAr.Length; i++)
        {
            int fv = i - 1;
            float rx = Loc.IsArabic ? px + (fAr.Length - 1 - i) * (fw + 6f) : px + i * (fw + 6f);
            if (SimpleBtn(new Rect(rx, fy, fw, fh), Tx(fAr[i], fEn[i]), roleFilter == fv)) { roleFilter = fv; page = 0; }
        }

        var filtered = new List<HeroRoster.HeroProfile>();
        foreach (var hp in HeroRoster.All) if (roleFilter < 0 || (int)hp.role == roleFilter) filtered.Add(hp);
        int maxPage = Mathf.Max(0, (filtered.Count - 1) / PerPage);
        page = Mathf.Clamp(page, 0, maxPage);

        float gy = fy + fh + h * 0.018f, gh = h * 0.65f, cw = pw * 0.492f, ch = gh / 5f - 6f;
        int start = page * PerPage;
        for (int i = 0; i < PerPage && start + i < filtered.Count; i++)
        {
            var hp = filtered[start + i];
            int col = i % 2, row = i / 2;
            float rx = Loc.IsArabic ? (col == 0 ? px + pw - cw : px) : (col == 0 ? px : px + pw - cw);
            var r = new Rect(rx, gy + row * (ch + 6f), cw, ch);
            bool sel = HeroRoster.IsSelected(hp.id);
            bool hov = r.Contains(Event.current.mousePosition);
            Color fill = sel ? new Color(0.09f, 0.19f, 0.12f, 0.96f) : hov ? UiKit.HoverFill : hp.historical ? new Color(0.14f, 0.12f, 0.08f, 0.92f) : UiKit.Obsidian;
            Color bdr = sel ? UiKit.Emerald : hp.historical ? UiKit.GoldSoft : UiKit.BorderDim;
            UiKit.DrawGlassPanel(r, fill, bdr, sel ? UiKit.Emerald : RoleColor(hp.role), brackets: sel, borderThick: sel ? 2f : 1f);

            string nm = Loc.IsArabic ? UiKit.ShapeAr($"{hp.nameAr} ({hp.callsignAr})") : hp.nameEn;
            string meta = Loc.IsArabic ? UiKit.ShapeAr($"{hp.rankAr} · {HeroRoster.RoleArabic(hp.role)} · {hp.cityAr}") : $"{HeroRoster.RoleEnglish(hp.role)}  ·  #{hp.id + 1}";
            string tag = sel ? Tx("مختار ✓", "SELECTED ✓") : hp.historical ? Tx("بطل تاريخي", "HISTORICAL") : $"#{hp.id + 1}";
            var stName = UiKit.StBodyLead; var stTag = UiKit.StTag; float pd = 26f * UiKit.U;
            // his portrait (the legends': their own busts, lit as a studio would - CharacterHeads.Portrait); the text beside it
            var face = CharacterHeads.Portrait(hp.headKey); var whole = r;
            if (face)
            {
                float ps = r.height - 10f; var prr = new Rect(Loc.IsArabic ? r.xMax - ps - 6f : r.x + 6f, r.y + 5f, ps, ps);
                UiKit.Fill(prr, Color.white, 6f * UiKit.U, face);
                r = Loc.IsArabic ? new Rect(r.x, r.y, r.width - ps - 8f, r.height) : new Rect(r.x + ps + 8f, r.y, r.width - ps - 8f, r.height);
            }
            UiKit.LabelShadow(new Rect(r.x + pd, r.y + 4, r.width - pd * 2, r.height * 0.46f), nm, stName, Color.white);
            UiKit.LabelShadow(new Rect(r.x + pd, r.y + 4, r.width - pd * 2, r.height * 0.46f), tag, stTag, sel ? UiKit.Emerald : UiKit.Gold);
            UiKit.LabelShadow(new Rect(r.x + pd, r.y + r.height * 0.52f, r.width - pd * 2, r.height * 0.40f), meta, UiKit.StSmallLead, UiKit.TextMuted);
            GUI.color = Color.white;
            if (GUI.Button(whole, GUIContent.none, GUIStyle.none)) HeroRoster.Toggle(hp.id);
        }

        float py = gy + gh + h * 0.02f, ph = h * 0.068f;
        if (SimpleBtn(new Rect(px, py, pw * 0.22f, ph), Tx("الصفحة التالية", "PREVIOUS"), false))
            page = Loc.IsArabic ? Mathf.Min(maxPage, page + 1) : Mathf.Max(0, page - 1);
        UiKit.LabelShadow(new Rect(px + pw * 0.24f, py, pw * 0.30f, ph), Tx($"صفحة {page + 1} من {maxPage + 1}", $"PAGE {page + 1} OF {maxPage + 1}"), UiKit.StBtn, UiKit.Gold);
        if (SimpleBtn(new Rect(px + pw * 0.55f, py, pw * 0.22f, ph), Tx("الصفحة السابقة", "NEXT"), false))
            page = Loc.IsArabic ? Mathf.Max(0, page - 1) : Mathf.Min(maxPage, page + 1);
        if (SimpleBtn(new Rect(px + pw * 0.79f, py, pw * 0.21f, ph), StepLabel(MissionLoadout.Comrades, Tx("تأكيد والعودة", "CONFIRM SQUAD")), true, UiKit.Emerald))
            StepDone(MissionLoadout.Comrades);
        DrawSteps(w, h, MissionLoadout.Comrades);
    }

    // ---- SCREEN 4: MULTIPLAYER ----
    void DrawMultiplayer(float w, float h)
    {
        float pw = Mathf.Min(w * 0.72f, h * 1.24f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.05f, pw, h * 0.075f, Tx("اللعب الجماعي", "MULTIPLAYER"));

        var box = new Rect(px, h * 0.165f, pw, h * 0.275f);
        UiKit.DrawGlassPanel(box, UiKit.ObsidianDeep, UiKit.GoldSoft, UiKit.Gold, brackets: true);
        UiKit.LabelShadow(new Rect(box.x + 24, box.y + box.height * 0.14f, box.width - 48, box.height * 0.30f),
            Tx("طور اللعب الجماعي عبر الشبكة قيد التطوير للمرحلة القادمة", "ONLINE TACTICAL MULTIPLAYER COMING IN THE NEXT MILESTONE"), UiKit.StTitle, UiKit.Gold);
        UiKit.LabelShadow(new Rect(box.x + 24, box.y + box.height * 0.48f, box.width - 48, box.height * 0.42f),
            Tx("سيدعم القتال التعاوني ومعارك الفرق التكتيكية في خرائط بنغازي ودرنة وإجدابيا. يمكنك الآن تجربة المناوشة الحرة بإنزال بحري مع فرقة المغاوير الرباعية.",
               "Will feature Squad Co-op & Tactical Team battles across Benghazi, Derna, and Ajdabiya. Play Free 4-Man Commando Skirmish right now."), UiKit.StSub, UiKit.TextMain);

        DrawDifficultyStrip(px, h * 0.485f, pw, h);

        float skW = Mathf.Min(pw * 0.62f, w * 0.5f);
        if (CtaBtn(new Rect((w - skW) * 0.5f, h * 0.74f, skW, h * 0.060f), Tx("بدء المناوشة الحرة مع فرقة المغاوير (4)", "LAUNCH 4-MAN COMMANDO SKIRMISH"), new Color(0.10f, 0.42f, 0.22f, 0.97f), new Color(0.13f, 0.52f, 0.27f, 0.99f)))
            Deploy(HeroRoster.MissionMode.FreeAssault, 1);
    }

    // ---- SCREEN 6: AAA ESC PAUSE MENU (100% RELOAD-SAFE VIA GameLifecycle!) ----
    void DrawPauseMenu(float w, float h)
    {
        // laid out exactly as the main menu: the name small to one side, a gold tick, a muted line, then the list
        float mw = Mathf.Min(w * 0.47f, h * 0.84f);
        float mx = Loc.IsArabic ? w - mw - w * 0.06f : w * 0.06f;
        var headAlign = Loc.IsArabic ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        var stBig = new GUIStyle(UiKit.StHero) { alignment = headAlign, fontSize = Mathf.RoundToInt(h * 0.054f) };
        var stTag = new GUIStyle(UiKit.StMicroLead) { alignment = headAlign };

        UiKit.LabelShadow(new Rect(mx, h * 0.12f, mw, h * 0.07f), Tx("إيقاف مؤقت", "PAUSED"), stBig, UiKit.TextMain, 2f);
        UiKit.Fill(new Rect(Loc.IsArabic ? mx + mw - h * 0.07f : mx, h * 0.198f, h * 0.07f, Mathf.Max(2f, 2f * UiKit.U)), UiKit.Gold, 1f);
        var ph = pc ? pc.GetComponent<PlayerHealth>() : null;
        int kills = ph ? ph.Kills : 0;
        string diffTxt = Loc.DifficultyName(Difficulty.Current);
        UiKit.LabelShadow(new Rect(mx, h * 0.208f, mw, h * 0.03f),
            Tx($"ثمن الكرامة  ·  الصعوبة: {diffTxt}  ·  القتلى: {kills}", $"PRICE OF DIGNITY  ·  {diffTxt}  ·  KILLS {kills}"), stTag, UiKit.TextMuted);

        float iw = Mathf.Min(mw * 0.62f, h * 0.46f), ix = Loc.IsArabic ? mx + mw - iw : mx;
        float my = h * 0.34f, ih = h * 0.052f, gap = h * 0.008f;
        string about = null; int row = 0;
        Rect Row() => new Rect(ix, my + (ih + gap) * row++, iw, ih);

        if (MenuItem(Row(), Tx("استئناف القتال", "RESUME"), Tx("العودة إلى المعركة  ·  [ESC]", "Back to the fight  ·  [ESC]"), ref about))
            ResumeFromPause();
        if (MenuItem(Row(), Tx("الخيارات", "OPTIONS"),
            Tx("الجرافيك  ·  الصعوبة  ·  توقيت الهجوم  ·  الصوت  ·  اللغة", "Graphics  ·  Difficulty  ·  Time of day  ·  Audio  ·  Language"), ref about))
            screen = ScreenState.Options;
        if (MenuItem(Row(), Tx("إعادة المهمة", "RESTART MISSION"), Tx("البدء من جديد في هذه المهمة", "Start this mission over"), ref about))
            GameLifecycle.RestartCurrentMission();
        if (MenuItem(Row(), Tx("القائمة الرئيسية", "MAIN MENU"), Tx("ترك المهمة والعودة إلى القائمة الرئيسية", "Leave the mission for the main menu"), ref about))
            { StageMusic.Stop(); GameLifecycle.ReloadToMainMenu(); }
        row++;   // a gap before leaving the game
        if (MenuItem(Row(), Tx("خروج", "QUIT"), Tx("الخروج إلى سطح المكتب", "Quit to desktop"), ref about, danger: true))
            { StageMusic.Stop(); Application.Quit(); }

        var stAbout = new GUIStyle(UiKit.StSmallLead) { wordWrap = false };
        UiKit.LabelShadow(new Rect(mx, my + (ih + gap) * row + h * 0.02f, mw, h * 0.03f),
            about ?? Tx("العودة إلى المعركة  ·  [ESC]", "Back to the fight  ·  [ESC]"),
            stAbout, new Color(UiKit.TextMuted.r, UiKit.TextMuted.g, UiKit.TextMuted.b, 0.85f));

        var stBadge = new GUIStyle(UiKit.StMicroLead) { alignment = Loc.IsArabic ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight };
        UiKit.LabelShadow(new Rect(w * 0.03f, h * 0.94f, w * 0.94f, h * 0.03f), Tx("كورنيش بنغازي والصابري", "BENGHAZI CORNICHE  ·  SABRI"),
            stBadge, new Color(0.75f, 0.78f, 0.82f, 0.55f));
    }

    bool PauseActionBtn(Rect r, string label, Color accent, bool primary)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        Color fill = primary
            ? (hov ? new Color(0.14f, 0.30f, 0.18f, 0.98f) : new Color(0.09f, 0.21f, 0.13f, 0.94f))
            : (hov ? UiKit.HoverFill : UiKit.Obsidian);
        Color bdr = primary || hov ? accent : UiKit.BorderDim;
        UiKit.DrawGlassPanel(r, fill, bdr, accent, brackets: primary || hov, borderThick: primary || hov ? 1.8f : 1f);
        UiKit.LabelShadow(r, label, UiKit.StBtn, primary || hov ? Color.white : UiKit.TextMain);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 5: GAME OPTIONS ----
    // A settings console: the categories down the reading side (right in Arabic), the page of the chosen one beside it -
    // each setting a row of its own (its name and a line on what it does, and a segmented switch), the change made at
    // once and kept. Below: the reset to the defaults, and a word that nothing needs saving.
    int optTab;
    void DrawOptions(float w, float h)
    {
        float pw = Mathf.Min(w * 0.86f, h * 1.52f), px = (w - pw) * 0.5f, u = UiKit.U;
        DrawTopBar(px, h * 0.032f, pw, h * 0.068f, Tx("الإعدادات", "SETTINGS"), backTarget: returnToPause ? ScreenState.Pause : ScreenState.MainMenu);

        float top = h * 0.122f, bottom = h * 0.862f, gp = h * 0.016f;
        float railW = pw * 0.235f, cx = Loc.IsArabic ? px : px + railW + gp, cw = pw - railW - gp;
        float railX = Loc.IsArabic ? px + pw - railW : px;

        // the categories
        string[] tabAr = { "الصورة والأجواء", "اللعب والتصويب", "الصوت والموسيقى", "اللغة والواجهة", "مفاتيح التحكم" };
        string[] tabEn = { "PICTURE & ATMOSPHERE", "GAMEPLAY & AIM", "SOUND & MUSIC", "LANGUAGE & INTERFACE", "CONTROLS" };
        string[] tabSubAr = { "الجودة · وقت الهجوم", "الصعوبة · الحساسية", "عام · المرحلة · القوائم", "العربية · English", "لوحة المفاتيح والفأرة" };
        string[] tabSubEn = { "Quality · time of day", "Difficulty · sensitivity", "Master · stage · menus", "Arabic · English", "Keyboard and mouse" };
        UiKit.DrawGlassPanel(new Rect(railX, top, railW, bottom - top), UiKit.ObsidianDeep, UiKit.BorderDim);
        float th = (bottom - top - gp * 6f) / 5f;
        for (int t = 0; t < 5; t++)
        {
            var r = new Rect(railX + gp * 0.6f, top + gp + t * (th + gp), railW - gp * 1.2f, th);
            if (SelectCard(r, Tx(tabAr[t], tabEn[t]), Tx(tabSubAr[t], tabSubEn[t]), optTab == t)) optTab = t;
        }

        // the page
        UiKit.DrawGlassPanel(new Rect(cx, top, cw, bottom - top), new Color(0.03f, 0.04f, 0.05f, 0.80f), UiKit.BorderDim);
        float y = top + gp, rowH = h * 0.118f, ix = cx + gp, iw = cw - gp * 2f;
        UiKit.LabelShadow(new Rect(ix, y, iw, h * 0.044f), Tx(tabAr[optTab], tabEn[optTab]), UiKit.StSection, UiKit.Gold);
        UiKit.Fill(new Rect(ix, y + h * 0.048f, iw, Mathf.Max(1f, u)), UiKit.GoldSoft, 0f);
        y += h * 0.064f;

        switch (optTab)
        {
            case 0:
            {
                int q = OptRow(ref y, ix, iw, rowH, Tx("جودة الرسوم", "GRAPHICS QUALITY"), Tx("الظلال والضباب والتفاصيل البعيدة. «عالٍ» هو الموصى به لهذا الجهاز.", "Shadows, haze and distant detail. HIGH is recommended for this machine."),
                    new[] { Disp(Loc.QualityName(0)), Disp(Loc.QualityName(1)), Disp(Loc.QualityName(2)), Disp(Loc.QualityName(3)) }, GraphicsQuality.Current);
                if (q >= 0) GraphicsQuality.Set(q, false);
                int t = OptRow(ref y, ix, iw, rowH, Tx("توقيت الهجوم والإضاءة", "TIME OF THE ASSAULT"), Tx("ساعة بدء المعركة: الضوء والظلال ولون السماء والبحر.", "When the fight begins: the light, the shadows, the colour of the sky and the sea."),
                    new[] { Disp(Loc.TimeName(0)), Disp(Loc.TimeName(1)), Disp(Loc.TimeName(2)), Disp(Loc.TimeName(3)), Disp(Loc.TimeName(4)) }, HeroRoster.StartTimeOfDay);
                if (t >= 0) { HeroRoster.StartTimeOfDay = t; TimeOfDay.Set(t, true); }
                break;
            }
            case 1:
            {
                var dp = Difficulty.Profiles[Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1)];
                int d = OptRow(ref y, ix, iw, rowH * 1.15f, Tx("صعوبة المعركة", "COMBAT DIFFICULTY"), Loc.IsArabic ? UiKit.ShapeAr(dp.arabicLine) : dp.line,
                    new[] { Disp(Loc.DifficultyName((Difficulty.Level)0)), Disp(Loc.DifficultyName((Difficulty.Level)1)), Disp(Loc.DifficultyName((Difficulty.Level)2)), Disp(Loc.DifficultyName((Difficulty.Level)3)) }, diffSel);
                if (d >= 0 && d != diffSel) { diffSel = d; Difficulty.Set((Difficulty.Level)d, "options menu"); }
                float[] sens = { 0.07f, 0.12f, 0.18f, 0.25f };
                if (!rig) rig = FindFirstObjectByType<ThirdPersonCamera>();
                float cur = rig ? rig.mouseSensitivity : 0.12f; int cs = 0; for (int k = 1; k < 4; k++) if (Mathf.Abs(cur - sens[k]) < Mathf.Abs(cur - sens[cs])) cs = k;
                int m = OptRow(ref y, ix, iw, rowH, Tx("حساسية الفأرة والتصويب", "MOUSE AIM SENSITIVITY"), Tx("سرعة دوران النظر مع حركة الفأرة.", "How fast the view turns with the mouse."),
                    new[] { Tx("بطيء", "SLOW"), Tx("متوسط", "MEDIUM"), Tx("سريع", "FAST"), Tx("عالٍ", "HIGH") }, cs);
                if (m >= 0 && rig) rig.mouseSensitivity = sens[m];
                break;
            }
            case 2:
            {
                float[] vols = { 0.4f, 0.7f, 0.9f, 1.0f }; int cv = 0; for (int k = 1; k < 4; k++) if (Mathf.Abs(CombatAudio.MasterVolume - vols[k]) < Mathf.Abs(CombatAudio.MasterVolume - vols[cv])) cv = k;
                int v = OptRow(ref y, ix, iw, rowH, Tx("الصوت العام", "MASTER VOLUME"), Tx("كل أصوات اللعبة: المعركة والأصوات والموسيقى.", "Everything: the battle, the voices and the music."),
                    new[] { "40%", "70%", "90%", "100%" }, cv);
                if (v >= 0) { CombatAudio.MasterVolume = vols[v]; AudioListener.volume = vols[v]; }
                int st = OptRow(ref y, ix, iw, rowH, Tx("موسيقى المرحلة", "STAGE MUSIC"), Tx("تحت المعركة: خافتة جداً افتراضياً — تُسمع، لكن صوت القتال يعلوها دائماً.", "Under the fight: very low by default - heard, but the battle is always over it."),
                    new[] { Tx("كتم", "OFF"), Tx("خافتة جداً", "VERY LOW"), Tx("منخفضة", "LOW"), Tx("متوسطة", "MEDIUM") }, MusicSettings.StageLevel);
                if (st >= 0) MusicSettings.StageLevel = st;
                int mm = OptRow(ref y, ix, iw, rowH, Tx("موسيقى القوائم", "MENU MUSIC"), Tx("المارش العسكري في القوائم: عالٍ افتراضياً، ويمكن خفضه أو كتمه.", "The march in the menus: loud by default; turn it down or off."),
                    new[] { Tx("كتم", "OFF"), Tx("منخفضة", "LOW"), Tx("متوسطة", "MEDIUM"), Tx("عالية", "HIGH") }, MusicSettings.MenuLevel);
                if (mm >= 0) MusicSettings.MenuLevel = mm;
                break;
            }
            case 3:
            {
                int l = OptRow(ref y, ix, iw, rowH, Tx("لغة الواجهة والقوائم", "INTERFACE LANGUAGE"), Tx("لغة القوائم والمهام ورسائل اللاسلكي.", "The language of the menus, the objectives and the radio."),
                    new[] { UiKit.ShapeAr("العربية"), "ENGLISH" }, Loc.IsArabic ? 0 : 1);
                if (l == 0) Loc.Set(Loc.Lang.Arabic); else if (l == 1) Loc.Set(Loc.Lang.English);
                break;
            }
            default:
            {
                (string, string, string)[] keys =
                {
                    ("W A S D", "الحركة", "Move"), ("Shift", "الركض / حبس النفس", "Sprint / hold breath"), ("C · Z", "الانحناء · الانبطاح", "Crouch · prone"),
                    ("Space", "القفز", "Jump"), ("Q · E", "الميلان يساراً ويميناً", "Lean left / right"), ("X", "تبديل الكتف", "Switch shoulder"),
                    ("1 · 2 · 3 · 4", "البندقية · الرشاش · آر بي جي · القنبلة", "Rifle · machine gun · RPG · grenade"), ("F", "السكين / الاقتحام", "Knife / breach"),
                    ("B", "تثبيت السلاح على الساتر · تبديل المنظار", "Rest the gun on cover · change sight"), ("R", "إعادة التلقيم", "Reload"), ("I", "تفقّد السلاح", "Inspect the rifle"),
                    ("G", "التقاط الذخيرة والتزوّد من الصناديق", "Take ammunition / resupply at a crate"), ("E (3 s)", "فتح باب · تحرير الأسرى", "Open a door · free captives"),
                    ("F1 – F4", "أوامر المغاوير", "Squad orders"), ("V", "المنظور", "View"), ("ESC", "إيقاف مؤقت", "Pause"),
                };
                float kh = h * 0.050f, colW = (iw - gp) * 0.5f;
                for (int k = 0; k < keys.Length; k++)
                {
                    int col = k % 2, rr = k / 2;
                    float kx = Loc.IsArabic ? ix + (1 - col) * (colW + gp) : ix + col * (colW + gp), ky = y + rr * (kh + h * 0.008f);
                    var kr = new Rect(kx, ky, colW, kh);
                    UiKit.DrawGlassPanel(kr, UiKit.Obsidian, UiKit.BorderDim);
                    float capW = colW * 0.30f;
                    var cap = new Rect(Loc.IsArabic ? kr.xMax - capW - 6f * u : kr.x + 6f * u, ky + kh * 0.14f, capW, kh * 0.72f);
                    UiKit.DrawGlassPanel(cap, UiKit.ActiveFill, UiKit.GoldSoft);
                    UiKit.LabelShadow(cap, keys[k].Item1, UiKit.StBtnSmall, UiKit.Gold);
                    var lr = new Rect(Loc.IsArabic ? kr.x + 10f * u : cap.xMax + 10f * u, ky, colW - capW - 22f * u, kh);
                    UiKit.LabelShadow(lr, Tx(keys[k].Item2, keys[k].Item3), UiKit.StSmallLead, UiKit.TextMain);
                }
                break;
            }
        }

        // the foot: the defaults, and nothing to save
        var footR = new Rect(px, h * 0.878f, pw, h * 0.070f);
        UiKit.DrawGlassPanel(footR, UiKit.ObsidianDeep, UiKit.BorderDim);
        float rbw = pw * 0.22f;
        var rb = new Rect(Loc.IsArabic ? footR.x + 10f * u : footR.xMax - rbw - 10f * u, footR.y + footR.height * 0.16f, rbw, footR.height * 0.68f);
        if (SimpleBtn(rb, Tx("استعادة الإعدادات الافتراضية", "RESTORE DEFAULTS"), false))
        {
            MusicSettings.StageLevel = MusicSettings.StageDefault; MusicSettings.MenuLevel = MusicSettings.MenuDefault;
            CombatAudio.MasterVolume = 0.9f; AudioListener.volume = 0.9f;
            if (!rig) rig = FindFirstObjectByType<ThirdPersonCamera>(); if (rig) rig.mouseSensitivity = 0.12f;
            GraphicsQuality.Set(GraphicsQuality.DefaultLevel, false);
        }
        var nr = new Rect(Loc.IsArabic ? rb.xMax + 14f * u : footR.x + 18f * u, footR.y, footR.width - rbw - 40f * u, footR.height);
        UiKit.LabelShadow(nr, Tx("تُطبَّق التغييرات فوراً وتُحفظ تلقائياً.", "Changes apply at once and are kept automatically."), UiKit.StSmallLead, UiKit.TextMuted);
    }

    /// <summary>One setting: its name and a line on what it does on the reading side, a segmented switch on the other.
    /// Returns the segment clicked this frame, or -1.</summary>
    int OptRow(ref float y, float x, float w, float rowH, string title, string desc, string[] opts, int sel)
    {
        var u = UiKit.U; var r = new Rect(x, y, w, rowH);
        bool hov = r.Contains(Event.current.mousePosition);
        UiKit.DrawGlassPanel(r, hov ? new Color(0.07f, 0.075f, 0.085f, 0.92f) : UiKit.Obsidian, hov ? UiKit.GoldSoft : UiKit.BorderDim, UiKit.Gold);
        float lw = w * 0.40f, pad = 16f * u;
        var lr = new Rect(Loc.IsArabic ? r.xMax - lw - pad : r.x + pad, r.y + rowH * 0.10f, lw, rowH * 0.40f);
        UiKit.LabelShadow(lr, title, UiKit.StBtnLead, UiKit.TextMain);
        UiKit.LabelShadow(new Rect(lr.x, r.y + rowH * 0.50f, lw, rowH * 0.42f), desc, UiKit.StSmallWrap ?? UiKit.StSmallLead, UiKit.TextMuted);
        // the switch
        float sw = w - lw - pad * 3f, sh = rowH * 0.50f, sx = Loc.IsArabic ? r.x + pad : r.xMax - sw - pad, sy = r.y + (rowH - sh) * 0.5f;
        UiKit.DrawGlassPanel(new Rect(sx, sy, sw, sh), UiKit.ObsidianDeep, UiKit.BorderDim);
        int n = opts.Length, picked = -1; float segW = (sw - 6f * u) / n;
        for (int i = 0; i < n; i++)
        {
            float segX = Loc.IsArabic ? sx + 3f * u + (n - 1 - i) * segW : sx + 3f * u + i * segW;
            var sr = new Rect(segX + 2f * u, sy + 3f * u, segW - 4f * u, sh - 6f * u);
            bool on = i == sel, sh2 = sr.Contains(Event.current.mousePosition);
            if (on) UiKit.DrawGlassPanel(sr, UiKit.ActiveFill, UiKit.Gold, UiKit.Gold, brackets: true, borderThick: 1.6f);
            else if (sh2) UiKit.DrawGlassPanel(sr, UiKit.HoverFill, UiKit.GoldSoft);
            UiKit.LabelShadow(sr, opts[i], UiKit.StBtnSmall, on ? Color.white : sh2 ? UiKit.TextMain : UiKit.TextMuted);
            GUI.color = Color.white;
            if (GUI.Button(sr, GUIContent.none, GUIStyle.none)) picked = i;
        }
        y += rowH + h0 * 0.014f;
        return picked;
    }
    float h0 => Screen.height;

    /// <summary>The quick mute of the menus' march, in the corner of every menu but the pause and the settings.</summary>
    void DrawMenuMusicToggle(float w, float h)
    {
        if (screen == ScreenState.Options || screen == ScreenState.Pause) return;
        float bw = h * 0.20f, bh = h * 0.044f, m = h * 0.022f;
        var r = new Rect(Loc.IsArabic ? m : w - bw - m, h - bh - m, bw, bh);
        bool on = MusicSettings.MenuLevel > 0;
        if (SimpleBtn(r, on ? Tx("الموسيقى: تعمل", "MUSIC: ON") : Tx("الموسيقى: مكتومة", "MUSIC: MUTED"), !on)) MusicSettings.ToggleMenuMute();
    }

    // ---- Shared Frosted Controls ----

    // ---- THE SET-UP BEFORE A STAGE, IN ITS ONE ORDER: 1 weapons -> 2 comrades -> 3 character and uniform -> 4 start (MissionLoadout) ----
    string setupMsg; float setupMsgAt;
    static ScreenState ScreenFor(int step) => step == MissionLoadout.Weapons ? ScreenState.Armory : step == MissionLoadout.Comrades ? ScreenState.SquadPicker : step == MissionLoadout.Character ? ScreenState.Character : ScreenState.StorySetup;
    void BeginSetup() { MissionLoadout.Begin(); setupMsg = null; screen = ScreenFor(MissionLoadout.Weapons); }
    /// <summary>Where "back" leads from a step: the step before it while the order is still being gone through, the last screen once all are confirmed.</summary>
    ScreenState BackOf(int step)
    {
        if (!MissionLoadout.Active || (MissionLoadout.Ready && step != MissionLoadout.Start)) return step == MissionLoadout.Start ? ScreenState.StoryHub : ScreenState.StorySetup;
        return step == MissionLoadout.Weapons ? ScreenState.StoryHub : ScreenFor(step - 1);
    }
    string StepLabel(int step, string plain) => !MissionLoadout.Active || MissionLoadout.Ready ? plain
        : step == MissionLoadout.Weapons ? Tx("تأكيد العتاد  ·  التالي: الرفاق", "CONFIRM  ·  NEXT: COMRADES") : step == MissionLoadout.Comrades ? Tx("تأكيد  ·  التالي: الشخصية", "CONFIRM  ·  NEXT: CHARACTER") : Tx("تأكيد  ·  التالي: بدء المرحلة", "CONFIRM  ·  NEXT: START");
    /// <summary>A step's own confirm button: confirmed if its turn has come and nothing is wrong with it, then on to the first step still open.</summary>
    void StepDone(int step)
    {
        if (!MissionLoadout.Active) { screen = ScreenState.StorySetup; return; }
        if (MissionLoadout.Confirm(step)) { setupMsg = null; screen = ScreenFor(MissionLoadout.Next); return; }
        var why = MissionLoadout.Problem(step) ?? new[] { "أكمل الخطوة السابقة أولاً", "Finish the step before this one first" };
        setupMsg = Tx(why[0], why[1]); setupMsgAt = Time.realtimeSinceStartup;
        if (!MissionLoadout.CanEnter(step)) screen = ScreenFor(MissionLoadout.Next);
    }
    /// <summary>The start button: the stage starts only when the three steps are confirmed; otherwise it leads to the first one still open.</summary>
    bool TryLaunch()
    {
        if (MissionLoadout.Active && !MissionLoadout.Ready)
        {
            setupMsg = Tx("أكمل الخطوات بالترتيب أولاً", "Finish the steps in order first"); setupMsgAt = Time.realtimeSinceStartup;
            screen = ScreenFor(MissionLoadout.Next); return false;
        }
        Deploy(HeroRoster.MissionMode.VerticalSlice, 1); MissionLoadout.End(); return true;
    }
    /// <summary>The four steps across the top of each set-up screen: done, this one, still to come. A step whose turn has come can be clicked.</summary>
    void DrawSteps(float w, float h, int cur)
    {
        if (!MissionLoadout.Active) return;
        float u = UiKit.U, pw = Mathf.Min(w * 0.90f, h * 1.56f), px = (w - pw) * 0.5f, y = h * 0.003f, sh = h * 0.022f, gp = pw * 0.008f, sw = (pw - gp * 3) / 4f;
        string[] ar = { "١  الأسلحة", "٢  الرفاق", "٣  الشخصية واللباس", "٤  بدء المرحلة" }, en = { "1  WEAPONS", "2  COMRADES", "3  CHARACTER & UNIFORM", "4  START" };
        var st = new GUIStyle(UiKit.StTag) { alignment = TextAnchor.MiddleCenter };
        for (int i = 0; i < MissionLoadout.Steps; i++)
        {
            var r = new Rect(Loc.IsArabic ? px + (3 - i) * (sw + gp) : px + i * (sw + gp), y, sw, sh);
            bool done = i < 3 ? MissionLoadout.Done(i) : MissionLoadout.Ready, open = MissionLoadout.CanEnter(i);
            Color c = i == cur ? UiKit.Gold : done ? UiKit.Emerald : open ? UiKit.TextMain : UiKit.TextMuted;
            UiKit.Fill(r, new Color(c.r, c.g, c.b, i == cur ? 0.22f : 0.08f), 4f * u); UiKit.Stroke(r, new Color(c.r, c.g, c.b, i == cur ? 0.9f : 0.35f), Mathf.Max(1f, u), 4f * u);
            UiKit.LabelShadow(r, Tx(ar[i], en[i]) + (done && i != cur ? "  ✓" : ""), st, c);
            if (i != cur && open && GUI.Button(r, GUIContent.none, GUIStyle.none)) screen = ScreenFor(i);
        }
        if (setupMsg != null && Time.realtimeSinceStartup - setupMsgAt < 4f)
        {
            var mr = new Rect(px + pw * 0.25f, h * 0.962f, pw * 0.5f, h * 0.032f);
            UiKit.Fill(mr, new Color(0.35f, 0.05f, 0.05f, 0.92f), 6f * u); UiKit.LabelShadow(mr, setupMsg, st, Color.white);
        }
    }

    // ---- CHARACTER AND UNIFORM (owner, 8 Dec 2026): one man, the uniform only ----
    // The six role cards are gone: there is one hero, a special forces officer in his mid-thirties, 184 cm and 85 kg,
    // clean-shaven - what changes here is what he wears, nothing else. The man fills most of the page in a large
    // viewport: drag to turn him all the way round and tilt the view a little, the wheel brings the lens in from head to
    // boot down to his face, and two buttons go straight to his face or the whole man. The uniform is put on him through
    // SoldierUniform.Dress, as in the stage (the body and the first-person sleeves and hands follow it).
    static GUIStyle stPvHint;
    static bool pvDragging;
    static GUIStyle stPvCap, stCardName, stHeroName, stHeroNote, stNameIn;
    // the name being typed: kept raw (as the keys gave it), shown joined and turned round when it is Arabic; while it has the
    // keys nothing else on the screen does (Escape closes it - Update - and no shortcut reads them)
    public static bool TypingName { get; private set; }
    static string nameBuf = "";
    public static void CommitName() { if (!TypingName) return; TypingName = false; CharacterRoster.SetPlayerName(nameBuf); }
    void DrawNameField(Rect r, float u)
    {
        var e = Event.current;
        if (e.type == EventType.MouseDown)
        {
            if (r.Contains(e.mousePosition)) { if (!TypingName) { TypingName = true; nameBuf = CharacterRoster.PlayerName; } e.Use(); }
            else CommitName();
        }
        if (TypingName && e.type == EventType.KeyDown)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Tab) CommitName();
            else if (e.keyCode == KeyCode.Backspace) { if (nameBuf.Length > 0) nameBuf = nameBuf.Substring(0, nameBuf.Length - 1); }
            else if (e.character != 0 && !char.IsControl(e.character) && nameBuf.Length < CharacterRoster.NameMax && e.character != '<' && e.character != '>') nameBuf += e.character;
            e.Use();
        }
        UiKit.DrawGlassPanel(r, TypingName ? UiKit.ActiveFill : UiKit.ObsidianDeep, TypingName ? UiKit.Gold : UiKit.GoldSoft, UiKit.Gold, borderThick: TypingName ? 2f : 1f);
        float lw = r.width * 0.30f;
        var lab = new Rect(Loc.IsArabic ? r.xMax - lw - 12 * u : r.x + 12 * u, r.y, lw, r.height);
        UiKit.LabelShadow(lab, Tx("اسم المقاتل", "PLAYER NAME"), UiKit.StBtnSmall, UiKit.Gold);
        var box = new Rect(Loc.IsArabic ? r.x + 12 * u : lab.xMax + 8 * u, r.y + 4 * u, r.width - lw - 32 * u, r.height - 8 * u);
        UiKit.Fill(box, new Color(0.02f, 0.024f, 0.03f, 0.9f), 6f * u);
        string raw = TypingName ? nameBuf : CharacterRoster.PlayerName; bool ar = UiKit.HasArabic(raw) || (string.IsNullOrEmpty(raw) && Loc.IsArabic);
        bool caret = TypingName && (Time.unscaledTime * 2f) % 2f < 1.1f;
        string shown = string.IsNullOrEmpty(raw)
            ? (TypingName ? "" : Tx("(فارغ: اسم البطل — " + CharacterRoster.Current.nameAr + ")", "(empty: the hero's name — " + CharacterRoster.Current.nameEn + ")"))
            : UiKit.ShapeAny(raw);
        if (caret) shown = ar ? "|" + shown : shown + "|";          // (the end of an Arabic line is on its left)
        stNameIn ??= new GUIStyle(UiKit.StBtn) { clipping = TextClipping.Clip };
        stNameIn.alignment = ar ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        UiKit.LabelShadow(new Rect(box.x + 10 * u, box.y, box.width - 20 * u, box.height), shown, stNameIn, string.IsNullOrEmpty(raw) ? UiKit.TextMuted : Color.white);
        GUI.color = Color.white;
    }
    void DrawCharacter(float w, float h)
    {
        float u = UiKit.U, pw = Mathf.Min(w * 0.90f, h * 1.56f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.028f, pw, h * 0.078f, Tx("الشخصية واللباس", "CHARACTER AND UNIFORM"), backTarget: BackOf(MissionLoadout.Character));
        DrawSteps(w, h, MissionLoadout.Character);
        Color[] uc = { new Color(0.78f, 0.71f, 0.58f), new Color(0.47f, 0.53f, 0.33f), new Color(0.56f, 0.60f, 0.64f), new Color(0.30f, 0.40f, 0.24f), new Color(0.46f, 0.44f, 0.30f) };

        // (owner, 9 Dec 2026: "delete these labels - eagle, shadow... delete the fighter's bar and what is in it; the page
        // shows all the suits and the fighter better, bigger, finer"): no roles, no name plate. The man large on one side,
        // every outfit beside him as a picture of him wearing it - three uniforms, sleeves down and rolled - his carrier with it.
        float cy = h * 0.128f, bottom = h * 0.872f, gp = h * 0.016f, headH = h * 0.040f, capH = h * 0.050f;
        float pvw = Mathf.Min(pw * 0.42f, (bottom - cy - capH - h * 0.075f) * CharacterPreview.Aspect + 40 * u);
        float aw = pw - pvw - gp, ax = Loc.IsArabic ? px : px + pvw + gp, fullX = Loc.IsArabic ? px + aw + gp : px;
        {
            var pv = new Rect(fullX, cy, pvw, bottom - cy);
            UiKit.DrawGlassPanel(pv, UiKit.ObsidianDeep, UiKit.GoldSoft, UiKit.Gold);
            float m = 6 * u;
            DrawPreviewViewport(new Rect(pv.x, pv.y, pv.width, pv.height - capH - m), u, h);
            UiKit.LabelShadow(new Rect(pv.x, pv.yMax - capH - m * 0.5f, pv.width, capH), UniformName(HeroRoster.Uniform),          // (one phrase: joined with the sleeves the Arabic words came out of order)
                stPvCap ??= new GUIStyle(UiKit.StSmallLead) { alignment = TextAnchor.MiddleCenter }, UiKit.Gold);
            GUI.color = Color.white;
        }
        // THE FOUR HEROES (owner, 10 Dec 2026, the AAA heroes-and-legends brief): each his own face on the one body, his portrait,
        // his name; the main hero first. A mission locked to one of them shows him alone (CharacterRoster.LockedCharacter).
        float heroH = h * 0.150f, nameH = h * 0.052f;
        UiKit.Section(new Rect(ax, cy, aw, headH), CharacterRoster.Locked ? Tx("البطل  —  هذه المهمة لبطل واحد", "THE HERO  —  THIS MISSION IS HIS ALONE") : Tx("الأبطال  —  البطل الرئيسي يملك كل المهارات", "THE HEROES  —  THE MAIN HERO HAS EVERY SKILL"));
        {
            int nh = CharacterRoster.Count; float hcw = (aw - gp * (nh - 1)) / nh, hy = cy + headH + h * 0.008f;
            for (int j = 0; j < nh; j++)
            {
                var c = CharacterRoster.All[j]; bool sel = CharacterRoster.Selected == j, locked = CharacterRoster.Locked && CharacterRoster.LockedCharacter != j;
                var r = new Rect(Loc.IsArabic ? ax + (nh - 1 - j) * (hcw + gp) : ax + j * (hcw + gp), hy, hcw, heroH);
                bool hov = !locked && r.Contains(Event.current.mousePosition);
                UiKit.DrawGlassPanel(r, sel ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, sel ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim, sel ? UiKit.Gold : UiKit.GoldSoft, brackets: sel, borderThick: sel ? 2f : 1f);
                float ps = Mathf.Min(heroH - 12 * u, hcw * 0.42f); var pr = new Rect(Loc.IsArabic ? r.xMax - ps - 6 * u : r.x + 6 * u, r.y + (heroH - ps) * 0.5f, ps, ps);
                var pic = CharacterHeads.Portrait(c.head);
                UiKit.Fill(pr, locked ? new Color(1, 1, 1, 0.25f) : Color.white, 8f * u, pic ? pic : null);
                if (!pic) UiKit.Fill(pr, new Color(0.03f, 0.034f, 0.04f, 1f), 8f * u);
                var tr = new Rect(Loc.IsArabic ? r.x + 6 * u : pr.xMax + 6 * u, r.y + 4 * u, hcw - ps - 18 * u, heroH - 8 * u);
                UiKit.LabelShadow(new Rect(tr.x, tr.y, tr.width, tr.height * 0.5f), Tx(c.nameAr, c.nameEn), stHeroName ??= new GUIStyle(UiKit.StSmallLead) { wordWrap = true }, locked ? UiKit.TextMuted : sel ? Color.white : UiKit.TextMain);
                UiKit.LabelShadow(new Rect(tr.x, tr.y + tr.height * 0.52f, tr.width, tr.height * 0.46f),
                    locked ? Tx("مقفل", "LOCKED") : j == 0 ? Tx("البطل الرئيسي · كل المهارات", "MAIN HERO · ALL SKILLS") : Tx("رماية كاملة · لكمتان · 3 طعنات", "FULL GUNPLAY · 2 PUNCHES · 3 KNIFE"),
                    stHeroNote ??= new GUIStyle(UiKit.StSmallLead) { wordWrap = true, fontSize = Mathf.RoundToInt(UiKit.StSmallLead.fontSize * 0.85f) }, sel ? UiKit.Gold : UiKit.TextMuted);
                GUI.color = Color.white;
                if (!locked && GUI.Button(r, GUIContent.none, GUIStyle.none) && CharacterRoster.Selected != j) { CharacterRoster.Select(j); SoldierUniform.DressPlayer(); }
            }
            // THE PLAYER'S NAME (owner: "اسم المقاتل / PLAYER NAME"): Arabic or Latin, 24 letters; empty, the hero's own
            DrawNameField(new Rect(ax, hy + heroH + gp, aw, nameH), u);
            cy = hy + heroH + gp + nameH + gp * 0.5f;
        }
        UiKit.Section(new Rect(ax, cy, aw, headH), Tx("البدلات  —  الكمّ والقفاز في منظور الشخص الأول يتبعانها", "THE UNIFORMS  —  SLEEVES AND GLOVES IN FIRST PERSON FOLLOW THEM"));
        var kinds = SoldierUniform.HeroKinds; int nk = kinds.Length;
        float noteH = h * 0.050f, gy = cy + headH + h * 0.008f, gridH = bottom - gy - noteH - gp;
        float cw = (aw - gp * (nk - 1)) / nk, ch = (gridH - gp) / 2f;
        for (int row = 0; row < 2; row++)
            for (int j = 0; j < nk; j++)
            {
                int k = kinds[j]; bool rolled = row == 1; if (rolled && !SoldierUniform.CanRoll(k)) continue;
                var r = new Rect(Loc.IsArabic ? ax + (nk - 1 - j) * (cw + gp) : ax + j * (cw + gp), gy + row * (ch + gp), cw, ch);
                bool sel = HeroRoster.Uniform == k && (HeroRoster.Sleeves == 1) == rolled, hov = r.Contains(Event.current.mousePosition);
                UiKit.DrawGlassPanel(r, sel ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, sel ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim, sel ? UiKit.Gold : uc[k], brackets: sel, borderThick: sel ? 2f : 1f);
                float txtH = ch * 0.20f, th = ch - txtH - 10 * u, tw = th * CharacterPreview.Aspect;
                if (tw > cw - 12 * u) { tw = cw - 12 * u; th = tw / CharacterPreview.Aspect; }
                var tr = new Rect(r.x + (cw - tw) * 0.5f, r.y + 6 * u, tw, th);
                var pic = CharacterPreview.Thumb(k, rolled);
                if (pic) { GUI.color = Color.white; UiKit.Fill(tr, Color.white, 8f * u, pic); }
                else UiKit.Fill(tr, new Color(0.03f, 0.034f, 0.04f, 1f), 8f * u);
                UiKit.LabelShadow(new Rect(r.x + 8 * u, r.yMax - txtH - 2 * u, cw - 16 * u, txtH * 0.55f), UniformName(k), stCardName ??= new GUIStyle(UiKit.StSmallLead) { alignment = TextAnchor.MiddleCenter }, sel ? Color.white : UiKit.TextMain);
                UiKit.LabelShadow(new Rect(r.x + 8 * u, r.yMax - txtH * 0.48f - 2 * u, cw - 16 * u, txtH * 0.45f), rolled ? Tx("أكمام مطويّة", "SLEEVES ROLLED") : Tx("أكمام طويلة", "SLEEVES DOWN"), stCardName, sel ? UiKit.Gold : UiKit.TextMuted);
                GUI.color = Color.white;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) CharacterRoster.Wear(k, rolled ? 1 : 0);
            }
        // his plate carrier comes with the uniform (owner, 8 Dec 2026): coyote with the desert, olive with the woodland, the forest print with the forest
        var note = new Rect(ax, bottom - noteH, aw, noteH);
        UiKit.DrawGlassPanel(note, UiKit.ObsidianDeep, UiKit.BorderDim);
        UiKit.LabelShadow(new Rect(note.x + 24 * u, note.y, note.width - 48 * u, note.height),
            HeroRoster.Uniform == SoldierUniform.Woodland ? Tx("الدرع (الفشلك): زيتي مع بدلة الغابة", "PLATE CARRIER: OLIVE, WITH THE WOODLAND")
            : HeroRoster.Uniform == SoldierUniform.Forest ? Tx("الدرع (الفشلك): مموّه غابات مع البدلة", "PLATE CARRIER: FOREST CAMO, WITH THE UNIFORM")
            : Tx("الدرع (الفشلك): كويوت رملي مع البدلة الصحراوية", "PLATE CARRIER: COYOTE TAN, WITH THE DESERT"), UiKit.StBtnSmall, UiKit.Gold);

        float lh = h * 0.058f, ly = h * 0.890f, lw = Mathf.Min(pw * 0.36f, w * 0.34f);
        if (CtaBtn(new Rect((w - lw) * 0.5f, ly, lw, lh), StepLabel(MissionLoadout.Character, Tx("تأكيد الشخصية واللباس", "CONFIRM CHARACTER & UNIFORM")), UiKit.Crimson, UiKit.CrimsonHover))
            StepDone(MissionLoadout.Character);
    }

    // The large picture of him: drag to turn him (and tilt the view), the wheel to come in, two buttons for his face and the whole man.

    void DrawPreviewViewport(Rect pv, float u, float h)

    {

        UiKit.DrawGlassPanel(pv, UiKit.ObsidianDeep, UiKit.GoldSoft, UiKit.Gold);

        float m = 6 * u, barH = h * 0.052f;

        var area = new Rect(pv.x + m, pv.y + m, pv.width - m * 2, pv.height - m * 3 - barH);

        // the picture is taller than wide (5:8); the viewport is shown whole in the area, centred

        float ih = area.height, iw = Mathf.Min(area.width, ih * CharacterPreview.Aspect); ih = iw / CharacterPreview.Aspect;

        var img = new Rect(area.x + (area.width - iw) * 0.5f, area.y + (area.height - ih) * 0.5f, iw, ih);

        var pic = CharacterPreview.Picture(HeroRoster.Uniform, HeroRoster.Sleeves == 1 && SoldierUniform.CanRoll(HeroRoster.Uniform));

        if (pic) { GUI.color = Color.white; UiKit.Fill(img, Color.white, 10f * u, pic); }



        var e = Event.current;

        if (e.type == EventType.MouseDown && e.button == 0 && area.Contains(e.mousePosition)) { pvDragging = true; e.Use(); }

        else if (e.type == EventType.MouseUp && pvDragging) { pvDragging = false; e.Use(); }

        else if (e.type == EventType.MouseDrag && pvDragging) { CharacterPreview.Turn(e.delta.x * 0.45f, -e.delta.y * 0.20f); e.Use(); }

        else if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition)) { CharacterPreview.ZoomBy(-e.delta.y * 0.06f); e.Use(); }



        // under the picture: a hint, and the three lens buttons

        var bar = new Rect(pv.x + m, pv.yMax - m - barH, pv.width - m * 2, barH);

        float bg = 8 * u; bool narrow = bar.width < 560 * u; float bw = narrow ? (bar.width - bg * 2) / 3f : Mathf.Min(bar.width * 0.17f, 200 * u);      // (in the narrow column beside the six roles - 9 Dec 2026 - the three buttons share the width and the hint goes)

        string[] lab = { Tx("الوجه", "FACE"), Tx("كامل", "FULL"), Tx("دوران", "AUTO-TURN") };

        for (int i = 0; i < 3; i++)

        {

            var r = new Rect(Loc.IsArabic ? bar.x + i * (bw + bg) : bar.xMax - (i + 1) * bw - i * bg, bar.y, bw, bar.height);

            bool on = i == 0 ? CharacterPreview.ZoomTarget > 0.99f : i == 1 ? CharacterPreview.ZoomTarget < 0.01f : CharacterPreview.Spinning;

            if (SimpleBtn(r, lab[i], on, UiKit.Gold))

            {

                if (i == 0) CharacterPreview.FocusFace(); else if (i == 1) CharacterPreview.FocusWhole(); else CharacterPreview.ResetView();

            }

        }

        if (!narrow)

        {

            var hr = new Rect(Loc.IsArabic ? bar.x + 3 * (bw + bg) : bar.x, bar.y, bar.width - 3 * (bw + bg), bar.height);

            UiKit.LabelShadow(new Rect(hr.x + 12 * u, hr.y, hr.width - 24 * u, hr.height),

                Tx("اسحب لتدويره ٣٦٠°  ·  العجلة للتقريب", "DRAG TO TURN 360°  ·  WHEEL TO ZOOM"),

                stPvHint ??= new GUIStyle(UiKit.StSmallLead) { alignment = TextAnchor.MiddleCenter }, UiKit.TextMuted);

        }

        GUI.color = Color.white;

    }



    void DrawTopBar(float x, float y, float w, float h, string title, ScreenState backTarget = ScreenState.MainMenu)
    {
        UiKit.DrawGlassPanel(new Rect(x, y, w, h), UiKit.ObsidianDeep, UiKit.GoldSoft, UiKit.Gold);
        UiKit.LabelShadow(new Rect(x, y, w, h), title, UiKit.StTitle, UiKit.TextMain);
        float bw = w * 0.12f, m = h * 0.16f;
        float bx = Loc.IsArabic ? x + m : x + w - bw - m;
        if (SimpleBtn(new Rect(bx, y + m, bw, h - m * 2f), Tx("رجوع", "BACK"), false))
            screen = backTarget;
    }

    bool SimpleBtn(Rect r, string label, bool active, Color? accentOpt = null)
    {
        Color accent = accentOpt ?? UiKit.Gold;
        bool hov = r.Contains(Event.current.mousePosition);
        Color fill = active ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian;
        Color bdr = active ? accent : hov ? new Color(accent.r, accent.g, accent.b, 0.7f) : UiKit.BorderDim;
        UiKit.DrawGlassPanel(r, fill, bdr, active ? accent : (Color?)null, brackets: active, borderThick: active ? 1.8f : 1f);
        UiKit.LabelShadow(r, label, UiKit.StBtnSmall, active || hov ? Color.white : UiKit.TextMain);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    bool SelectCard(Rect r, string title, string sub, bool active)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        Color fill = active ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian;
        Color bdr = active ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim;
        UiKit.DrawGlassPanel(r, fill, bdr, active ? UiKit.Gold : new Color(1, 1, 1, 0.14f), brackets: active, borderThick: active ? 1.8f : 1f);
        UiKit.LabelShadow(new Rect(r.x + 16, r.y + 4, r.width - 32, r.height * 0.52f), title, UiKit.StBtnLead, active ? Color.white : UiKit.TextMain);
        UiKit.LabelShadow(new Rect(r.x + 16, r.y + r.height * 0.54f, r.width - 32, r.height * 0.36f), sub, UiKit.StSmallLead, active ? UiKit.Gold : UiKit.TextMuted);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }
}
