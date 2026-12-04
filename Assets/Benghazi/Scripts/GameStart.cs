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

    public enum ScreenState { Language, MainMenu, StoryHub, MissionSelect, StorySetup, Armory, SquadPicker, Multiplayer, Options, Pause }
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
        if (wc) { wc.ApplyLoadout(); wc.switchTo = HeroRoster.StartWeapon; }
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
        HeroRoster.EnsureDefaultSquad();
        Difficulty.Set((Difficulty.Level)Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1), "main menu");
        TimeOfDay.Set(HeroRoster.StartTimeOfDay, true);
        if (wc) { wc.ApplyLoadout(); wc.switchTo = HeroRoster.StartWeapon; }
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
                ("menu_3h_armory_second_svd_ar", () => { SetSecond(2); HeroRoster.SvdSuppressed = false; HeroRoster.Grenade = 1; }),
                ("menu_3h2_armory_second_svd_suppressed_ar", () => { HeroRoster.SvdSuppressed = true; }),
                ("menu_3i_armory_m249_holo_en", () => { Loc.Set(Loc.Lang.English); HeroRoster.PkmOptic = 1; armFocus = 0; SetSecond(0); HeroRoster.Grenade = 0; }),
                ("menu_3k_armory_frag_en", () => { armFocus = 2; HeroRoster.Grenade = 0; }),
                ("menu_3l_armory_stun_ar", () => { Loc.Set(Loc.Lang.Arabic); armFocus = 2; HeroRoster.Grenade = 1; }),
                ("menu_3m_armory_smoke_ar", () => { armFocus = 2; HeroRoster.Grenade = 2; }),
                ("menu_3j_story_setup_m249_ar", () => { Loc.Set(Loc.Lang.Arabic); armFocus = 0; HeroRoster.Grenade = 0; screen = ScreenState.StorySetup; }),
                ("menu_4_squad_picker_ar", () => screen = ScreenState.SquadPicker),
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
            else if (shotStep % 2 == 0) { steps[st].show(); shotAt = Time.realtimeSinceStartup + (steps[st].file.StartsWith("live") ? 3.2f : 0.6f); }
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
        if ((k != null && k.escapeKey.wasPressedThisFrame) || (g != null && g.startButton.wasPressedThisFrame))
        {
            if (screen == ScreenState.Pause) ResumeFromPause();
            else if (screen == ScreenState.Options && returnToPause) screen = ScreenState.Pause;
            else if (screen == ScreenState.SquadPicker || screen == ScreenState.Armory) screen = ScreenState.StorySetup;
            else if (screen == ScreenState.StorySetup || screen == ScreenState.MissionSelect) screen = ScreenState.StoryHub;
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
            if (screen == ScreenState.Language || screen == ScreenState.MainMenu) DrawTitleBackground(w, h);
            UiKit.DrawMenuBackdrop(w, h, showcaseSide: screen == ScreenState.MainMenu, light: screen == ScreenState.Language);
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
            screen = ScreenState.StorySetup;
        }

        // Option 2: استئناف المهمة الحالية (Resume Current Mission from last saved Checkpoint)
        string cpSub = hasCp
            ? Tx($"آخر نقطة تخزين: {cp.phaseTitleAr}   ·   القتلى: {cp.killsAtCheckpoint}",
                 $"Last Checkpoint: {cp.phaseTitleEn}   ·   Kills: {cp.killsAtCheckpoint}")
            : Tx("لا توجد نقطة حفظ سابقة بعد — ابدأ «بداية الملحمة» ليتم الحفظ التلقائي عند كل محور",
                 "No saved checkpoint yet — start «Begin the Saga» to auto-save at every combat phase");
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
                screen = ScreenState.StorySetup;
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
            Tx("بداية الملحمة  —  فجر المنارة (الجزء الأول)", "BEGIN THE SAGA  —  DAWN OF THE LIGHTHOUSE (PART 1)"), backTarget: ScreenState.StoryHub);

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
        float bodyY = cy + headH + h * 0.006f, bodyH = h * 0.385f;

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

        DrawDifficultyStrip(px, bodyY + bodyH + h * 0.024f, pw, h);

        float lh = h * 0.058f, ly = h * 0.900f, lw = Mathf.Min(pw * 0.34f, w * 0.32f);
        if (CtaBtn(new Rect((w - lw) * 0.5f, ly, lw, lh), Tx("ابدأ المهمة  —  فجر المنارة", "LAUNCH MISSION"), UiKit.Crimson, UiKit.CrimsonHover))
            Deploy(HeroRoster.MissionMode.VerticalSlice, 1);
    }

    // ---- SCREEN 2b: THE ARMOURY ----
    // One page for the weapon alone. Down the leading side, everything he can set out with - the PKM in its three
    // versions under a heading of their own; on the other side the picture of the one chosen (the real model, turning),
    // what it is for, its three bars and the figures that matter. What is clicked is what is shown, so there is no
    // doubt which weapon goes into the mission.
    struct ArmInfo { public string name, sub, line1, line2, mag, reload, sightName; public Vector3 stats; }
    static ArmInfo Arm(int i)
    {
        var (w, optic, kind) = WeaponPreview.Entry[i];
        var a = new ArmInfo { name = w == 9 ? "" : Disp(w == 3 ? Loc.MgName(kind, optic) : Loc.WeaponName(w, "")) };
        switch (i)
        {
            case 0:
                a.sub = Tx("بندقية اقتحام  ·  7.62×39  ·  30 طلقة", "Assault rifle  ·  7.62×39  ·  30 rounds");
                a.line1 = Tx("بندقية الاقتحام الأساسية: خفيفة وسريعة التلقيم.", "The standard assault rifle: light and quick to reload.");
                a.line2 = Tx("للقتال القريب والمتوسط في الشوارع وبين المباني.", "For close and medium range in the streets and between buildings.");
                a.stats = new Vector3(0.52f, 0.50f, 0.70f); a.mag = "30 / 240"; a.reload = "3.2"; a.sightName = Tx("مهداف حديدي", "Iron sights"); break;
            case 1:
                a.sub = Tx("رشاش متوسط  ·  7.62×54  ·  شريط 100 طلقة", "General-purpose MG  ·  7.62×54R  ·  100-round belt");
                a.line1 = Tx("النسخة العادية: فريضة وشعيرة، أوسع مجال رؤية ولا شيء فيها يتعطل.", "The plain gun: notch and post, the widest view, nothing to go wrong.");
                a.line2 = Tx("ارمِ برشقات قصيرة من 3 إلى 5 طلقات؛ وانبطح ليُفتح المنصب ويثبت الرشاش.", "Fire short bursts of 3 to 5; go prone and the bipod comes down to steady it.");
                a.stats = new Vector3(0.62f, 0.62f, 0.88f); a.mag = "100 / 300"; a.reload = "6.6"; a.sightName = Tx("مهداف حديدي", "Iron sights"); break;
            case 2:
                a.sub = Tx("رشاش متوسط  ·  ناظور هولوغرافي  ·  100 طلقة", "General-purpose MG  ·  holographic sight  ·  100 rounds");
                a.line1 = Tx("نافذة مربعة واسعة فيها حلقة تحيط بنقطة: أسرع التقاط للهدف القريب والمتحرك.", "A wide square window, a ring round a dot: the fastest on to a close or moving target.");
                a.line2 = Tx("الحلقة بارتفاع رجل على 90 متراً، وتبقى صالحة ولو تغطى جزء من الزجاج.", "The ring is a man's height at 90 m, and it still works with part of the glass covered.");
                a.stats = new Vector3(0.62f, 0.68f, 0.88f); a.mag = "100 / 300"; a.reload = "6.6"; a.sightName = Tx("هولوغرافي: حلقة ونقطة", "Holographic: ring and dot"); break;
            case 3:
                a.sub = Tx("رشاش متوسط  ·  ناظور النقطة الحمراء  ·  100 طلقة", "General-purpose MG  ·  red-dot sight  ·  100 rounds");
                a.line1 = Tx("أنبوب دائري فيه نقطة حمراء واحدة: أدق النسخ على المسافات المتوسطة والبعيدة.", "A round tube with a single red dot: the most precise at medium and long range.");
                a.line2 = Tx("مجال رؤيته أضيق من الهولوغرافي، ونقطته أصغر وأوضح في الضوء القوي.", "A narrower view than the holographic sight; a smaller dot, clearer in strong light.");
                a.stats = new Vector3(0.62f, 0.76f, 0.88f); a.mag = "100 / 300"; a.reload = "6.6"; a.sightName = Tx("نقطة حمراء واحدة", "Single red dot"); break;
            case 4:
                a.sub = Tx("رشاش خفيف  ·  5.56×45  ·  حقيبة 100 طلقة", "Light machine gun  ·  5.56×45  ·  100-round pouch");
                a.line1 = Tx("أقصر وأخف ارتداداً من الـ PKM وأسرع رمياً، وله مقبض أمامي ومنصب ثنائي.", "Shorter than the PKM, softer in recoil and faster firing, with a handguard and a bipod.");
                a.line2 = Tx("طلقته أخف: ضررها ومداها أقل قليلاً. فتحة تسديد دائرية وشعيرة.", "Its round is lighter: a little less damage and reach. Aperture sight and post.");
                a.stats = new Vector3(0.46f, 0.54f, 1.0f); a.mag = "100 / 300"; a.reload = "5.8"; a.sightName = Tx("مهداف حديدي", "Iron sights"); break;
            case 5:
                a.sub = Tx("رشاش خفيف  ·  ناظور هولوغرافي  ·  100 طلقة", "Light machine gun  ·  holographic sight  ·  100 rounds");
                a.line1 = Tx("نافذة مربعة واسعة فيها حلقة تحيط بنقطة: أسرع التقاط للهدف القريب والمتحرك.", "A wide square window, a ring round a dot: the fastest on to a close or moving target.");
                a.line2 = Tx("مع ارتداد الـ M249 الخفيف تبقى الحلقة على الهدف طوال الرشقة.", "With the M249's light recoil the ring stays on the target through the burst.");
                a.stats = new Vector3(0.46f, 0.60f, 1.0f); a.mag = "100 / 300"; a.reload = "5.8"; a.sightName = Tx("هولوغرافي: حلقة ونقطة", "Holographic: ring and dot"); break;
            case 6:
                a.sub = Tx("رشاش خفيف  ·  ناظور النقطة الحمراء  ·  100 طلقة", "Light machine gun  ·  red-dot sight  ·  100 rounds");
                a.line1 = Tx("أنبوب دائري فيه نقطة حمراء واحدة: أدق النسخ على المسافات المتوسطة.", "A round tube with a single red dot: the most precise at medium range.");
                a.line2 = Tx("مجال رؤيته أضيق من الهولوغرافي، ونقطته أصغر وأوضح في الضوء القوي.", "A narrower view than the holographic sight; a smaller dot, clearer in strong light.");
                a.stats = new Vector3(0.46f, 0.68f, 1.0f); a.mag = "100 / 300"; a.reload = "5.8"; a.sightName = Tx("نقطة حمراء واحدة", "Single red dot"); break;
            case 13:
                a.sub = Tx("رشاش خفيف  ·  ناظور مقرّب 4×  ·  100 طلقة", "Light machine gun  ·  4x sight  ·  100 rounds");
                a.line1 = Tx("ناظور منشوري بتكبير 4×: سهم أحمر مضيء، وتحته علامات الهبوط من 400 إلى 800 متر.", "A 4x prismatic sight: a lit red chevron, and under it the drop marks from 400 to 800 m.");
                a.line2 = Tx("للرمي البعيد من الحامل الثنائي؛ مجاله ضيق (7°) فهو أبطأ على الهدف القريب.", "For long bursts off the bipod; its field is narrow (7°), so it is slower on a close target.");
                a.stats = new Vector3(0.46f, 0.84f, 1.0f); a.mag = "100 / 300"; a.reload = "5.8"; a.sightName = Tx("ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks"); break;
            case 7:
                a.name = Disp(Tx("قناصة دراغونوف SVD", "SVD DRAGUNOV SNIPER RIFLE"));
                a.sub = Tx("بندقية قنص نصف آلية  ·  7.62×54  ·  ناظور PSO-1  ·  10 طلقات", "Semi-automatic marksman rifle  ·  7.62×54R  ·  PSO-1 sight  ·  10 rounds");
                a.line1 = Tx("طلقة دقيقة مع كل ضغطة زناد حتى 800 متر: للقناصين ورماة الأسطح.", "A precise round with each pull of the trigger, out to 800 m: for snipers and men on the roofs.");
                a.line2 = Tx("ناظور PSO-1 بتكبير 4×: سهم التصويب، وسلّم التصحيح، ومنحنى قياس المسافة لرجل طوله 1.7 م.", "The 4x PSO-1: the aiming chevron, the windage scale and the range-finding curve for a 1.7 m man.");
                a.stats = new Vector3(0.88f, 0.95f, 0.34f); a.mag = "10 / 50"; a.reload = "2.7"; a.sightName = Tx("ناظور PSO-1 · مخمد اللهب", "PSO-1 sight · flash hider"); break;
            case 12:
                a.name = Disp(Tx("قناصة دراغونوف SVD · بكاتم صوت", "SVD DRAGUNOV · SUPPRESSED"));
                a.sub = Tx("بندقية قنص نصف آلية  ·  كاتم صوت  ·  ناظور PSO-1  ·  10 طلقات", "Semi-automatic marksman rifle  ·  suppressor  ·  PSO-1 sight  ·  10 rounds");
                a.line1 = Tx("لا لهب عند الفوهة، وصوت مكتوم لا يسمعه العدو إلا من قريب: تبقى مختبئاً بعد الطلقة.", "No flame at the muzzle and a muffled report the enemy hears only close by: you stay hidden after the shot.");
                a.line2 = Tx("الطلقة أسرع من الصوت فيبقى صوت فرقعتها؛ والكاتم يطيل البندقية ويثقلها قليلاً.", "The bullet is still supersonic, so its crack remains; the suppressor makes the rifle a little longer and heavier.");
                a.stats = new Vector3(0.86f, 0.92f, 0.34f); a.mag = "10 / 50"; a.reload = "2.7"; a.sightName = Tx("ناظور PSO-1 · كاتم صوت", "PSO-1 sight · suppressor"); break;
            case 9:
                a.name = Tx("قنبلة يدوية قتالية  ·  M67", "Fragmentation grenade  ·  M67");
                a.sub = Tx("جسم فولاذي كروي  ·  صاعق 4 – 5 ثوانٍ  ·  × 4", "Round steel body  ·  4 – 5 s fuze  ·  × 4");
                a.line1 = Tx("تُرمى من وراء ساتر إلى غرفة أو خندق: شظاياها قاتلة حتى 5 أمتار وخطرة حتى 15.", "Thrown from cover into a room or a trench: lethal to 5 m, dangerous to 15.");
                a.line2 = Tx("اسحب الحلقة واترك الذراع ثم انبطح: لا تُرمى في مكان مكشوف أمامك.", "Pull the ring, let the spoon fly, get down: never into open ground in front of you.");
                a.stats = new Vector3(0.95f, 0.30f, 0.10f); a.mag = "4"; a.reload = "3.5"; a.sightName = ""; break;
            case 10:
                a.name = Tx("قنبلة صوتية  ·  M84", "Stun grenade  ·  M84");
                a.sub = Tx("أنبوب فولاذي مثقوب  ·  وميض وانفجار بلا شظايا  ·  × 4", "Pierced steel tube  ·  flash and bang, no fragments  ·  × 4");
                a.line1 = Tx("تعمي وتصمّ من في الغرفة لثوانٍ: ادخل خلفها مباشرة قبل أن يفيقوا.", "Blinds and deafens a room for seconds: go in right behind it before they recover.");
                a.line2 = Tx("لا تقتل: هي للاقتحام وإنقاذ الرهائن، لا لتطهير الشارع.", "It does not kill: it is for entering rooms and rescues, not for clearing a street.");
                a.stats = new Vector3(0.15f, 0.30f, 0.10f); a.mag = "4"; a.reload = "1.4"; a.sightName = ""; break;
            case 11:
                a.name = Tx("قنبلة دخانية  ·  M18", "Smoke grenade  ·  M18");
                a.sub = Tx("علبة فولاذية  ·  ستار دخان 60 – 90 ثانية  ·  × 4", "Steel can  ·  a smoke screen for 60 – 90 s  ·  × 4");
                a.line1 = Tx("ستار بينك وبين القناص أو الرشاش: لعبور شارع مكشوف أو سحب جريح.", "A screen between you and a sniper or a machine gun: to cross an open street or pull out a wounded man.");
                a.line2 = Tx("ارمِها بين العدو وطريقك، وراقب اتجاه الريح من البحر.", "Throw it between the enemy and your route, and mind the wind off the sea.");
                a.stats = new Vector3(0f, 0.30f, 0.10f); a.mag = "4"; a.reload = "1.6"; a.sightName = ""; break;
            default:
                a.sub = Tx("قاذف مضاد للآليات  ·  4 قذائف: واحدة ملقّمة + 3 على الظهر", "Anti-vehicle launcher  ·  4 rounds: 1 loaded + 3 on the back");
                a.line1 = Tx("السلاح الذي يدمّر الآليات المسلحة والسيارات المفخخة قبل وصولها.", "The weapon that destroys technicals and car bombs before they reach you.");
                a.line2 = Tx("تلقيمه بطيء وخلفه لهب: تأكد أن لا أحد ولا جدار وراءك.", "Slow to load, and it throws flame behind: nobody and no wall at your back.");
                a.stats = new Vector3(1f, 0.58f, 0.07f); a.mag = "1 / 3"; a.reload = "4.8"; a.sightName = Tx("مهداف القاذف", "Launcher sight"); break;
        }
        return a;
    }

    // What one man carries - THE STRICT RULE (README 8a): a machine gun, ONE second weapon, ONE kind of grenade, a knife.
    static int armFocus;                                         // what the big picture shows: 0 the machine gun, 1 the second weapon, 2 the grenades
    static int MgIndex => WeaponPreview.Index(3, HeroRoster.PkmOptic, HeroRoster.MachineGun);
    static int SecondIndex => WeaponPreview.Index(HeroRoster.SecondIndex, HeroRoster.SecondWeapon == 2 && HeroRoster.SvdSuppressed ? 1 : 0, 0);
    static string GrenadeName(int k) => k == 1 ? Tx("قنابل صوتية", "Stun grenades") : k == 2 ? Tx("قنابل دخانية", "Smoke grenades") : Tx("قنابل يدوية قتالية", "Frag grenades");
    // the weight of it all on his back, with its ammunition (kg): the reason the rule is what it is
    static float LoadWeight()
    {
        float mg = HeroRoster.MachineGun == 1 ? 7.5f + 4 * 1.6f : 7.5f + 4 * 3.9f;                    // gun + 400 rounds in belts
        float second = HeroRoster.SecondWeapon == 1 ? 6.3f + 4 * 2.6f : HeroRoster.SecondWeapon == 2 ? 2.6f + 6 * 0.35f : 3.5f + 9 * 0.82f;
        float nades = 4 * (HeroRoster.Grenade == 1 ? 0.24f : HeroRoster.Grenade == 2 ? 0.54f : 0.45f);
        return mg + second + nades + 0.3f;
    }
    static string LoadoutLine()
    {
        string second = HeroRoster.SecondWeapon == 1 ? Tx("RPG-7 بأربع قذائف", "RPG-7 with 4 rounds") : HeroRoster.SecondWeapon == 2 ? (HeroRoster.SvdSuppressed ? Tx("قناصة SVD بكاتم صوت", "SVD rifle, suppressed") : Tx("قناصة SVD", "SVD rifle")) : Tx("بندقية AK-47", "AK-47 rifle");
        return Disp(Loc.MgName(HeroRoster.MachineGun, HeroRoster.PkmOptic)) + "   +   " + second + "   +   " + GrenadeName(HeroRoster.Grenade) + " ×4   +   " + Tx("سكين", "knife");
    }
    static void SetSecond(int k) { HeroRoster.SecondWeapon = k; HeroRoster.PrimaryWeapon = k == 0 ? 0 : 3; }
    static GUIStyle chipStyle;

    void DrawArmory(float w, float h)
    {
        float u = UiKit.U;
        float pw = Mathf.Min(w * 0.90f, h * 1.56f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.028f, pw, h * 0.078f, Tx("مستودع السلاح  —  عتاد المقاتل", "THE ARMOURY  —  WHAT YOU CARRY"), backTarget: ScreenState.StorySetup);
        int sel = armFocus == 2 ? WeaponPreview.Index(9, 0, HeroRoster.Grenade) : armFocus == 1 ? SecondIndex : MgIndex;
        float top = h * 0.122f, gapC = pw * 0.022f, listW = pw * 0.37f, viewW = pw - listW - gapC;
        float listX = Loc.IsArabic ? px + pw - listW : px, viewX = Loc.IsArabic ? px : px + listW + gapC;
        if (chipStyle == null || chipStyle.fontSize != UiKit.StSmallLead.fontSize || chipStyle.font != UiKit.StSmallLead.font) chipStyle = new GUIStyle(UiKit.StSmallLead) { alignment = TextAnchor.MiddleCenter };

        // ---- the list: three choices, one under the other ----
        float headH = h * 0.034f, rowH = h * 0.060f, chipH = h * 0.050f, g = h * 0.007f, y = top;
        void Head(string t) { UiKit.Section(new Rect(listX, y, listW, headH), t); y += headH + g * 0.7f; }
        bool Row(string name, string sub, bool active)
        {
            var r = new Rect(listX, y, listW, rowH); bool hov = r.Contains(Event.current.mousePosition);
            UiKit.DrawGlassPanel(r, active ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, active ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim,
                active ? UiKit.Gold : new Color(1, 1, 1, 0.16f), brackets: active, borderThick: active ? 2f : 1f);
            float pad = 24 * u, rs = 18 * u;
            var ring = new Rect(Loc.IsArabic ? r.x + pad * 0.7f : r.xMax - pad * 0.7f - rs, r.y + (r.height - rs) * 0.5f, rs, rs);
            UiKit.Stroke(ring, active ? UiKit.Gold : new Color(1, 1, 1, 0.35f), Mathf.Max(1.5f, 2f * u), rs * 0.5f);
            if (active) UiKit.Fill(new Rect(ring.x + rs * 0.27f, ring.y + rs * 0.27f, rs * 0.46f, rs * 0.46f), UiKit.Gold, rs * 0.23f);
            float tw = r.width - pad * 2 - rs - 8 * u, tx = Loc.IsArabic ? r.x + pad + rs + 8 * u : r.x + pad;
            UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.06f, tw, r.height * 0.50f), name, UiKit.StBtnLead, active || hov ? Color.white : UiKit.TextMain);
            UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.56f, tw, r.height * 0.36f), sub, UiKit.StMicroLead, active ? UiKit.Gold : UiKit.TextMuted);
            GUI.color = Color.white;
            bool c = GUI.Button(r, GUIContent.none, GUIStyle.none); y += rowH + g; return c;
        }
        int Chips(string[] labels, int active)
        {
            int n = labels.Length, picked = -1; float cg = 8 * u, cw = (listW - cg * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(Loc.IsArabic ? listX + listW - cw - i * (cw + cg) : listX + i * (cw + cg), y, cw, chipH); bool on = active == i, hov = r.Contains(Event.current.mousePosition);
                UiKit.DrawGlassPanel(r, on ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian, on ? UiKit.Gold : hov ? UiKit.GoldSoft : UiKit.BorderDim, on ? UiKit.Gold : new Color(1, 1, 1, 0.16f), borderThick: on ? 2f : 1f);
                UiKit.LabelShadow(r, labels[i], chipStyle, on ? UiKit.Gold : hov ? Color.white : UiKit.TextMain);
                GUI.color = Color.white;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) picked = i;
            }
            y += chipH + g; return picked;
        }
        Head(Tx("1  ·  الرشاش  —  يحمله كل مقاتل", "1  ·  MACHINE GUN  —  ONE PER MAN"));
        int mk = Chips(new[] { Tx("PKM  ·  7.62×54", "PKM  ·  7.62×54R"), Tx("M249 SAW  ·  5.56×45", "M249 SAW  ·  5.56×45") }, HeroRoster.MachineGun);
        if (mk >= 0) { HeroRoster.MachineGun = mk; armFocus = 0; if (mk == 0 && HeroRoster.PkmOptic == 3) HeroRoster.PkmOptic = 0; }
        for (int o = 0; o < (HeroRoster.MachineGun == 1 ? 4 : 3); o++)
        {
            var info = Arm(WeaponPreview.Index(3, o, HeroRoster.MachineGun));
            if (Row(info.name, info.sightName, armFocus == 0 && HeroRoster.PkmOptic == o) ) { HeroRoster.PkmOptic = o; armFocus = 0; }
        }
        y += g; Head(Tx("2  ·  السلاح الثاني  —  واحد فقط", "2  ·  THE SECOND WEAPON  —  ONE ONLY"));
        for (int k = 0; k < 3; k++)
        {
            var info = Arm(WeaponPreview.Index(k == 1 ? 4 : k == 2 ? 1 : 0, 0, 0)); bool on = HeroRoster.SecondWeapon == k;
            string mark = on ? Tx("معك  ·  ", "CARRIED  ·  ") : "";
            if (Row(info.name, mark + (k == 1 ? Tx("4 قذائف مضادة للآليات", "4 anti-vehicle rounds") : k == 2 ? Tx("ناظور PSO-1  ·  10 + 50 طلقة", "PSO-1 sight  ·  10 + 50 rounds") : Tx("30 + 240 طلقة", "30 + 240 rounds")), on)) { SetSecond(k); armFocus = 1; }
            // the SVD in its two versions: with its flash hider, or with a suppressor
            if (k == 2 && on)
            {
                int sv = Chips(new[] { Tx("بدون كاتم صوت", "FLASH HIDER"), Tx("بكاتم صوت", "SUPPRESSED") }, HeroRoster.SvdSuppressed ? 1 : 0);
                if (sv >= 0) { HeroRoster.SvdSuppressed = sv == 1; armFocus = 1; }
            }
        }
        y += g; Head(Tx("3  ·  القنابل  —  نوع واحد × 4  ·  والسكين دائماً", "3  ·  GRENADES  —  ONE KIND × 4  ·  KNIFE ALWAYS"));
        int gk = Chips(new[] { Tx("يدوية قتالية", "FRAG"), Tx("صوتية", "STUN"), Tx("دخانية", "SMOKE") }, HeroRoster.Grenade);
        if (gk >= 0) { HeroRoster.Grenade = gk; armFocus = 2; }
        float bottom = y - g;

        // ---- the one looked at ----
        var sInfo = Arm(sel);
        var view = new Rect(viewX, top, viewW, bottom - top);
        UiKit.DrawGlassPanel(view, UiKit.ObsidianDeep, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.45f));
        float vp = 24 * u; var img = new Rect(view.x + vp, view.y + vp, view.width - vp * 2, view.height * 0.52f);
        UiKit.Fill(img, Color.white, 12f * u, WeaponPreview.Picture(sel));
        UiKit.Stroke(img, new Color(1, 1, 1, 0.10f), Mathf.Max(1f, u), 12f * u);
        var tag = new Rect(Loc.IsArabic ? img.x + 14 * u : img.xMax - 14 * u - 170 * u, img.y + 14 * u, 170 * u, 34 * u);
        UiKit.Fill(tag, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.92f), 17 * u);
        UiKit.LabelShadow(tag, armFocus == 2 ? Tx("القنابل", "GRENADES") : armFocus == 1 ? Tx("السلاح الثاني", "SECOND WEAPON") : Tx("الرشاش المختار", "MACHINE GUN"), UiKit.StMicroCenter, new Color(0.06f, 0.05f, 0.03f), 0f);
        float ix = view.x + vp + 6 * u, iw = view.width - vp * 2 - 12 * u, ty = img.yMax + view.height * 0.022f;
        UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.072f), sInfo.name, UiKit.StTitle, Color.white); ty += view.height * 0.076f;
        UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.048f), sInfo.sub, UiKit.StSubLead, UiKit.Gold); ty += view.height * 0.058f;
        UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.046f), sInfo.line1, UiKit.StSmallLead, UiKit.TextMain); ty += view.height * 0.046f;
        UiKit.LabelShadow(new Rect(ix, ty, iw, view.height * 0.046f), sInfo.line2, UiKit.StSmallLead, UiKit.TextMain); ty += view.height * 0.060f;
        string[] names = armFocus == 2 ? new[] { Tx("القوة القاتلة", "LETHALITY"), Tx("مدى الرمي", "THROW"), Tx("—", "—"), Tx("العدد", "CARRIED"), Tx("الصاعق (ث)", "FUZE (S)") }
            : new[] { Tx("الضرر", "DAMAGE"), Tx("المدى", "RANGE"), Tx("معدل النيران", "FIRE RATE"), Tx("المخزن / الاحتياط", "LOADED / RESERVE"), Tx("زمن التلقيم (ث)", "RELOAD (S)") };
        float sg = 18 * u, sw = (iw - sg * 4) / 5f, cellH = view.yMax - vp - ty;
        var num = new GUIStyle(UiKit.StBtnLead) { font = UiKit.EnFont, fontStyle = FontStyle.Bold };
        for (int i = 0; i < 5; i++)
        {
            float sx = Loc.IsArabic ? view.xMax - vp - 6 * u - sw - i * (sw + sg) : ix + i * (sw + sg);
            UiKit.LabelShadow(new Rect(sx, ty, sw, cellH * 0.42f), names[i], UiKit.StMicroLead, UiKit.TextMuted);
            if (i < 3) { if (armFocus != 2 || i < 2) UiKit.Meter(new Rect(sx, ty + cellH * 0.62f, sw, Mathf.Max(5f, 7f * u)), sInfo.stats[i], UiKit.Gold); }
            else UiKit.LabelShadow(new Rect(sx, ty + cellH * 0.40f, sw, cellH * 0.55f), i == 3 ? sInfo.mag : sInfo.reload, num, Color.white);
        }

        // ---- all of it in one line, and what it weighs ----
        var strip = new Rect(px, bottom + h * 0.012f, pw, h * 0.046f);
        UiKit.DrawGlassPanel(strip, UiKit.Obsidian, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f));
        float wgt = LoadWeight(), wcol = 150 * u;
        UiKit.LabelShadow(new Rect(strip.x + 22 * u + (Loc.IsArabic ? wcol : 0), strip.y, strip.width - 44 * u - wcol, strip.height), (Loc.IsArabic ? LoadoutLine() + "      " + Tx("عتادك:", "") : "YOU CARRY:  " + LoadoutLine()), UiKit.StSmallLead, UiKit.TextMain);
        UiKit.LabelShadow(new Rect(Loc.IsArabic ? strip.x + 14 * u : strip.xMax - 14 * u - wcol, strip.y, wcol, strip.height), Tx($"≈ {wgt:F0} كغ", $"≈ {wgt:F0} kg"), chipStyle, wgt > 34f ? new Color(1f, 0.55f, 0.35f) : UiKit.Gold);

        float lh = h * 0.056f, ly = Mathf.Min(h * 0.925f, strip.yMax + h * 0.018f), lw = Mathf.Min(pw * 0.32f, w * 0.30f);
        if (CtaBtn(new Rect((w - lw) * 0.5f, ly, lw, lh), Tx("تأكيد العتاد والعودة", "CONFIRM LOADOUT"), UiKit.Crimson, UiKit.CrimsonHover))
            screen = ScreenState.StorySetup;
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
            Tx($"اختيار رفاق المغاوير ({HeroRoster.SelectedSquad.Count} / {HeroRoster.SquadSize} من أصل 100 بطل)", $"SELECT COMMANDOS ({HeroRoster.SelectedSquad.Count} / {HeroRoster.SquadSize} OF 100 HEROES)"), backTarget: ScreenState.StorySetup);

        float fy = h * 0.118f, fh = h * 0.054f;
        string[] fAr = { "الكل (100)", "قيادة", "اقتحام", "قنص", "إسناد", "استطلاع", "إسعاف" };
        string[] fEn = { "ALL (100)", "COMMAND", "BREACHER", "SNIPER", "SUPPORT", "RECON", "MEDIC" };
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
            UiKit.LabelShadow(new Rect(r.x + pd, r.y + 4, r.width - pd * 2, r.height * 0.46f), nm, stName, Color.white);
            UiKit.LabelShadow(new Rect(r.x + pd, r.y + 4, r.width - pd * 2, r.height * 0.46f), tag, stTag, sel ? UiKit.Emerald : UiKit.Gold);
            UiKit.LabelShadow(new Rect(r.x + pd, r.y + r.height * 0.52f, r.width - pd * 2, r.height * 0.40f), meta, UiKit.StSmallLead, UiKit.TextMuted);
            GUI.color = Color.white;
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) HeroRoster.Toggle(hp.id);
        }

        float py = gy + gh + h * 0.02f, ph = h * 0.068f;
        if (SimpleBtn(new Rect(px, py, pw * 0.22f, ph), Tx("الصفحة التالية", "PREVIOUS"), false))
            page = Loc.IsArabic ? Mathf.Min(maxPage, page + 1) : Mathf.Max(0, page - 1);
        UiKit.LabelShadow(new Rect(px + pw * 0.24f, py, pw * 0.30f, ph), Tx($"صفحة {page + 1} من {maxPage + 1}", $"PAGE {page + 1} OF {maxPage + 1}"), UiKit.StBtn, UiKit.Gold);
        if (SimpleBtn(new Rect(px + pw * 0.55f, py, pw * 0.22f, ph), Tx("الصفحة السابقة", "NEXT"), false))
            page = Loc.IsArabic ? Mathf.Max(0, page - 1) : Mathf.Min(maxPage, page + 1);
        if (SimpleBtn(new Rect(px + pw * 0.79f, py, pw * 0.21f, ph), Tx("تأكيد والعودة", "CONFIRM SQUAD"), true, UiKit.Emerald))
            screen = ScreenState.StorySetup;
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
                    ("B", "تثبيت السلاح على الساتر · تبديل المنظار", "Rest the gun on cover · change sight"), ("R", "إعادة التلقيم", "Reload"),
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
