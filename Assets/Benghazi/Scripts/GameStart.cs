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

    public enum ScreenState { Language, MainMenu, StoryHub, MissionSelect, StorySetup, SquadPicker, Multiplayer, Options, Pause }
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
        if (wc) wc.switchTo = HeroRoster.PrimaryWeapon;
        var tm = pc ? pc.GetComponent<TacticalMechanics>() : null;
        if (tm) tm.ApplyLoadoutGear();
        MenuOpen = false; returnToPause = false; MenuClosedUnscaledAt = Time.unscaledTime;
        Time.timeScale = 1f; AudioListener.pause = false;
        if (pc) { pc.externalInput = false; pc.frozen = false; }
        if (wc) { wc.externalInput = false; wc.frozen = false; }
        if (rig) rig.externalInput = false;
        if (Application.isFocused) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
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
    }

    void Deploy(HeroRoster.MissionMode mode, int storyPhase = 1)
    {
        if (!MenuOpen) return;
        HeroRoster.Mode = mode;
        HeroRoster.EnsureDefaultSquad();
        Difficulty.Set((Difficulty.Level)Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1), "main menu");
        TimeOfDay.Set(HeroRoster.StartTimeOfDay, true);
        if (wc) wc.switchTo = HeroRoster.PrimaryWeapon;
        var tm = pc ? pc.GetComponent<TacticalMechanics>() : null;
        if (tm) tm.ApplyLoadoutGear();
        MenuOpen = false; returnToPause = false; MenuClosedUnscaledAt = Time.unscaledTime; Time.timeScale = keepScale; AudioListener.pause = false;
        handBack = true; handFrames = 0;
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
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../../unity_shots_hdrp"));
            switch (shotStep)
            {
                case 0:
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "menu_0_language.png"));
                    shotStep = 1; shotAt = Time.realtimeSinceStartup + 0.35f; break;
                case 1:
                    Loc.Set(Loc.Lang.English); screen = ScreenState.MainMenu;
                    shotStep = 2; shotAt = Time.realtimeSinceStartup + 0.55f; break;
                case 2:
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "menu_1_main_en.png"));
                    shotStep = 3; shotAt = Time.realtimeSinceStartup + 0.35f; break;
                case 3:
                    Loc.Set(Loc.Lang.Arabic); screen = ScreenState.MainMenu;
                    shotStep = 4; shotAt = Time.realtimeSinceStartup + 0.55f; break;
                case 4:
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "menu_1_main_ar.png"));
                    shotStep = 5; shotAt = Time.realtimeSinceStartup + 0.35f; break;
                case 5:
                    screen = ScreenState.StoryHub;
                    shotStep = 6; shotAt = Time.realtimeSinceStartup + 0.55f; break;
                case 6:
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "menu_2_story_hub_ar.png"));
                    shotStep = 7; shotAt = Time.realtimeSinceStartup + 0.35f; break;
                case 7:
                    screen = ScreenState.StorySetup;
                    shotStep = 8; shotAt = Time.realtimeSinceStartup + 0.55f; break;
                case 8:
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "menu_3_story_setup_ar.png"));
                    shotStep = 9; shotAt = Time.realtimeSinceStartup + 0.35f; break;
                case 9:
                    Deploy(HeroRoster.MissionMode.FreeAssault);
                    shotStep = 10; shotAt = Time.realtimeSinceStartup + 2.8f; break;
                case 10:
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "live_squad_hud.png"));
                    shotStep = 11; shotAt = Time.realtimeSinceStartup + 0.5f; break;
                default:
                    Application.Quit(); break;
            }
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
            else if (screen == ScreenState.SquadPicker) screen = ScreenState.StorySetup;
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
            GUI.color = new Color(0.03f, 0.04f, 0.06f, 0.68f);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        else UiKit.DrawMenuBackdrop(w, h, showcaseSide: screen == ScreenState.MainMenu);

        switch (screen)
        {
            case ScreenState.Language: DrawLanguageScreen(w, h); break;
            case ScreenState.MainMenu: DrawMainMenu(w, h); break;
            case ScreenState.StoryHub: DrawStoryHub(w, h); break;
            case ScreenState.MissionSelect: DrawMissionSelect(w, h); break;
            case ScreenState.StorySetup: DrawStorySetup(w, h); break;
            case ScreenState.SquadPicker: DrawSquadPicker(w, h); break;
            case ScreenState.Multiplayer: DrawMultiplayer(w, h); break;
            case ScreenState.Options: DrawOptions(w, h); break;
            case ScreenState.Pause: DrawPauseMenu(w, h); break;
        }
        GUI.color = Color.white;
    }

    // ---- SCREEN 0: CINEMATIC LANGUAGE SELECTION ----
    void DrawLanguageScreen(float w, float h)
    {
        if (UiKit.IcGlobe)
        {
            float gs = h * 0.068f;
            GUI.color = UiKit.GoldSoft;
            GUI.DrawTexture(new Rect((w - gs) * 0.5f, h * 0.105f, gs, gs), UiKit.IcGlobe, ScaleMode.ScaleToFit);
        }

        UiKit.LabelShadow(new Rect(0, h * 0.185f, w, h * 0.105f), UiKit.ShapeAr("ثمن الكرامة"), UiKit.StHeroAr, UiKit.TextMain, 2f);
        UiKit.DrawGoldDivider(w * 0.34f, h * 0.305f, w * 0.32f);
        UiKit.LabelShadow(new Rect(0, h * 0.325f, w, h * 0.06f), "PRICE OF DIGNITY", UiKit.StHeroEn, UiKit.Gold, 1.5f);

        float cw = Mathf.Min(w * 0.58f, h * 0.98f), cx = (w - cw) * 0.5f;
        float bw = cw * 0.465f, bh = h * 0.20f, by = h * 0.455f;
        var rAr = new Rect(cx + cw - bw, by, bw, bh);
        var rEn = new Rect(cx, by, bw, bh);

        if (LangCard(rAr, UiKit.ShapeAr("العربية"), UiKit.ShapeAr("واجهة وقوائم عربية بالكامل"), UiKit.ArFont))
        { Loc.Set(Loc.Lang.Arabic); screen = ScreenState.MainMenu; }
        if (LangCard(rEn, "ENGLISH", "Full English Tactical Interface", UiKit.EnFont))
        { Loc.Set(Loc.Lang.English); screen = ScreenState.MainMenu; }

        UiKit.LabelShadow(new Rect(0, h * 0.72f, w, h * 0.036f), "BENGHAZI · DERNA · AJDABIYA  |  2014 – 2018",
            new GUIStyle(UiKit.StSmall) { font = UiKit.EnFont }, new Color(0.75f, 0.78f, 0.82f, 0.72f));
    }

    bool LangCard(Rect r, string title, string sub, Font cardFont)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        UiKit.DrawGlassPanel(r, hov ? UiKit.HoverFill : UiKit.Obsidian, hov ? UiKit.Gold : UiKit.BorderDim, null, brackets: true, borderThick: hov ? 1.8f : 1f);
        GUI.color = hov ? UiKit.Gold : new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.25f);
        GUI.DrawTexture(new Rect(r.x + r.width * 0.25f, r.yMax - 4f, r.width * 0.50f, 3f), Texture2D.whiteTexture);

        var stBig = new GUIStyle(UiKit.StTitle) { font = cardFont, fontSize = Mathf.RoundToInt(Screen.height * 0.044f) };
        var stSm = new GUIStyle(UiKit.StSmall) { font = cardFont, fontSize = Mathf.RoundToInt(Screen.height * 0.0195f) };
        UiKit.LabelShadow(new Rect(r.x + 12, r.y + r.height * 0.18f, r.width - 24, r.height * 0.42f), title, stBig, hov ? Color.white : UiKit.TextMain);
        UiKit.LabelShadow(new Rect(r.x + 12, r.y + r.height * 0.60f, r.width - 24, r.height * 0.26f), sub, stSm, hov ? UiKit.Gold : UiKit.TextMuted);
        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 1: AAA ASYMMETRIC SHOWCASE MAIN MENU ----
    void DrawMainMenu(float w, float h)
    {
        float mw = Mathf.Min(w * 0.47f, h * 0.84f);
        float mx = Loc.IsArabic ? w - mw - w * 0.06f : w * 0.06f;

        var headAlign = Loc.IsArabic ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        var stBig = new GUIStyle(UiKit.StHero) { alignment = headAlign };
        var stTag = new GUIStyle(UiKit.StSmall) { alignment = headAlign };

        UiKit.LabelShadow(new Rect(mx, h * 0.095f, mw, h * 0.032f),
            Tx("القوات المسلحة العربية الليبية · الملحمة الوطنية", "LIBYAN SPECIAL FORCES · TACTICAL CAMPAIGN"), stTag, UiKit.Gold);
        UiKit.LabelShadow(new Rect(mx, h * 0.125f, mw, h * 0.10f),
            Tx("ثمن الكرامة", "PRICE OF DIGNITY"), stBig, UiKit.TextMain, 2f);
        UiKit.DrawGoldDivider(mx, h * 0.238f, mw);
        UiKit.LabelShadow(new Rect(mx, h * 0.252f, mw, h * 0.036f),
            Tx("بنغازي  ·  درنة  ·  إجدابيا   (2014–2018)", "BENGHAZI  ·  DERNA  ·  AJDABIYA   (2014–2018)"), stTag, UiKit.TextMuted);

        float my = h * 0.335f, bh = h * 0.140f, gap = h * 0.026f;

        if (IconMenuRow(new Rect(mx, my, mw, bh), UiKit.IcStory,
            Tx("نمط القصة", "STORY MODE"),
            Tx("بداية الملحمة  ·  استئناف المهمة الحالية  ·  اختيار مهمة", "Begin the Saga  ·  Resume Current Mission  ·  Mission Select"),
            featured: true))
            screen = ScreenState.StoryHub;

        if (IconMenuRow(new Rect(mx, my + (bh + gap), mw, bh), UiKit.IcMulti,
            Tx("اللعب الجماعي", "MULTIPLAYER"),
            Tx("المعارك الجماعية عبر الشبكة  ·  ومناوشة فرقة المغاوير الحرة", "Online Tactical Co-op  ·  4-Man Commando Skirmish"),
            featured: false))
            screen = ScreenState.Multiplayer;

        if (IconMenuRow(new Rect(mx, my + (bh + gap) * 2f, mw, bh), UiKit.IcOptions,
            Tx("خيارات اللعب", "GAME OPTIONS"),
            Tx("الجرافيك  ·  الصعوبة  ·  توقيت الهجوم  ·  الصوت  ·  اللغة", "Graphics  ·  Difficulty  ·  Time of Day  ·  Audio  ·  Language"),
            featured: false))
        { returnToPause = false; screen = ScreenState.Options; }

        // Clean bottom utility bar (Language switch + Quit + Engine badge)
        float fy = h * 0.875f, fh = h * 0.056f;
        float langW = Mathf.Min(mw * 0.44f, 220f), quitW = Mathf.Min(mw * 0.30f, 150f);
        if (Loc.IsArabic)
        {
            if (SimpleBtn(new Rect(mx + mw - langW, fy, langW, fh), Tx("تغيير اللغة", "CHANGE LANGUAGE"), false))
                screen = ScreenState.Language;
            if (SimpleBtn(new Rect(mx + mw - langW - quitW - 12f, fy, quitW, fh), Tx("خروج", "QUIT"), false, new Color(0.85f, 0.25f, 0.22f)))
                Application.Quit();
        }
        else
        {
            if (SimpleBtn(new Rect(mx, fy, langW, fh), Tx("تغيير اللغة", "CHANGE LANGUAGE"), false))
                screen = ScreenState.Language;
            if (SimpleBtn(new Rect(mx + langW + 12f, fy, quitW, fh), Tx("خروج", "QUIT"), false, new Color(0.85f, 0.25f, 0.22f)))
                Application.Quit();
        }

        float badgeX = Loc.IsArabic ? w * 0.04f : w * 0.56f;
        float badgeW = w * 0.40f;
        var stBadge = new GUIStyle(UiKit.StSmall) { alignment = Loc.IsArabic ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight };
        UiKit.LabelShadow(new Rect(badgeX, fy, badgeW, fh),
            Tx("ثمن الكرامة  ·  محرك الإضاءة عالي الدقة", "PRICE OF DIGNITY  ·  HIGH-DEFINITION RENDER PIPELINE"),
            stBadge, new Color(0.75f, 0.78f, 0.82f, 0.78f));
    }

    // ---- SCREEN 1B: STORY MODE SUB-MENU (BEGIN THE SAGA / RESUME CURRENT MISSION / MISSION SELECT) ----
    void DrawStoryHub(float w, float h)
    {
        float pw = Mathf.Min(w * 0.76f, h * 1.28f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.045f, pw, h * 0.075f, Tx("نمط القصة  —  ثمن الكرامة", "STORY MODE  —  PRICE OF DIGNITY"));

        bool hasCp = CheckpointSystem.HasActiveCheckpoint;
        var cp = CheckpointSystem.Data;

        float y = h * 0.175f, ch = h * 0.185f, gap = h * 0.032f;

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

        float pad = 26f;
        var stTitle = new GUIStyle(Loc.IsArabic ? UiKit.StBodyRight : UiKit.StBodyLeft) { fontSize = Mathf.RoundToInt(Screen.height * 0.032f), fontStyle = FontStyle.Bold };
        var stSub = new GUIStyle(Loc.IsArabic ? UiKit.StBodyRight : UiKit.StBodyLeft) { fontSize = Mathf.RoundToInt(Screen.height * 0.0185f), wordWrap = true };
        var stBadge = Loc.IsArabic ? UiKit.StBodyLeft : UiKit.StBodyRight;

        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.14f, r.width - pad * 2f, r.height * 0.34f), title, stTitle, enabled ? (hov ? Color.white : UiKit.TextMain) : new Color(0.55f, 0.58f, 0.62f));
        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.14f, r.width - pad * 2f, r.height * 0.34f), badge, stBadge, enabled ? accent : UiKit.TextMuted);
        UiKit.LabelShadow(new Rect(r.x + pad, r.y + r.height * 0.52f, r.width - pad * 2f, r.height * 0.38f), sub, stSub, enabled ? (hov ? UiKit.Gold : UiKit.TextMuted) : new Color(0.45f, 0.48f, 0.52f));
        GUI.color = Color.white;
        return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 1C: MISSION SELECT (CHAPTER REPLAY ROADMAP) ----
    void DrawMissionSelect(float w, float h)
    {
        float pw = Mathf.Min(w * 0.80f, h * 1.36f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.04f, pw, h * 0.072f, Tx("اختيار مهمة  —  مراحل ثمن الكرامة", "MISSION SELECT  —  PRICE OF DIGNITY CHAPTERS"), backTarget: ScreenState.StoryHub);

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

        float y = h * 0.145f, rh = h * 0.134f, gap = h * 0.018f;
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
        float wellX = Loc.IsArabic ? r.xMax - wellSz - 20f : r.x + 20f;
        float wellY = r.y + (r.height - wellSz) * 0.5f;
        var wellR = new Rect(wellX, wellY, wellSz, wellSz);
        GUI.color = hov ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.18f) : new Color(1, 1, 1, 0.05f);
        GUI.DrawTexture(wellR, Texture2D.whiteTexture);
        GUI.color = hov ? UiKit.Gold : UiKit.BorderDim;
        UiKit.DrawBorder(wellR, 1f);

        if (icon)
        {
            float pad = wellSz * 0.18f;
            GUI.color = hov ? UiKit.Gold : UiKit.TextMain;
            GUI.DrawTexture(new Rect(wellX + pad, wellY + pad, wellSz - pad * 2f, wellSz - pad * 2f), icon, ScaleMode.ScaleToFit);
        }

        float tx = Loc.IsArabic ? r.x + 16f : wellR.xMax + 18f;
        float tw = r.width - wellSz - 56f;
        UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.15f, tw, r.height * 0.42f), title, UiKit.StBtnLead, hov ? Color.white : UiKit.TextMain);
        UiKit.LabelShadow(new Rect(tx, r.y + r.height * 0.55f, tw, r.height * 0.30f), sub, UiKit.StSmallLead, hov ? UiKit.Gold : UiKit.TextMuted);

        GUI.color = Color.white;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // ---- SCREEN 2: STORY SETUP (BEGIN THE SAGA — DAWN OF THE LIGHTHOUSE PART 1) ----
    void DrawStorySetup(float w, float h)
    {
        float pw = Mathf.Min(w * 0.86f, h * 1.48f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.03f, pw, h * 0.072f,
            Tx("بداية الملحمة  —  فجر المنارة (الجزء الأول)", "BEGIN THE SAGA  —  DAWN OF THE LIGHTHOUSE (PART 1)"), backTarget: ScreenState.StoryHub);

        float by = h * 0.118f, bh = h * 0.098f;
        UiKit.DrawGlassPanel(new Rect(px, by, pw, bh), UiKit.ObsidianDeep, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.45f), UiKit.Gold);
        UiKit.LabelShadow(new Rect(px + 20, by + 5, pw - 40, bh * 0.44f),
            Tx("الموقع: كورنيش بنغازي وحي الصابري ومنارة سيدي خريبيش", "SECTOR: BENGHAZI CORNICHE, AL-SABRI & SIDI KHREIBISH LIGHTHOUSE"), UiKit.StSection, UiKit.Gold);
        UiKit.LabelShadow(new Rect(px + 20, by + bh * 0.48f, pw - 40, bh * 0.46f),
            Tx("معركة حضرية من 6 محاور بإنزال بحري لفرقة المغاوير الرباعية (أنت + 3 رفاق) بالأسلحة الخفيفة والمتوسطة.",
               "6-phase urban assault with amphibious insertion for your 4-man commando team (You + 3 Operators)."), UiKit.StSmallLead, UiKit.TextMain);

        float cy = by + bh + h * 0.018f, colW = pw * 0.486f;
        float col1 = Loc.IsArabic ? px + pw - colW : px;
        float col2 = Loc.IsArabic ? px : px + pw - colW;

        UiKit.LabelShadow(new Rect(col1, cy, colW, h * 0.036f),
            Tx("سلاح البداية (جميع الأسلحة الـ 5 متاحة بالمعركة)", "STARTING WEAPON (ALL 5 AVAILABLE IN COMBAT)"), UiKit.StSection, UiKit.Gold);
        float wy = cy + h * 0.042f, wh = h * 0.096f;
        int[] startWeps = { 0, 3, 1 };
        for (int i = 0; i < startWeps.Length; i++)
        {
            int wi = startWeps[i];
            var r = new Rect(col1, wy + i * (wh + 8f), colW, wh);
            string sub = wi == 0 ? Tx("سلاح اقتحام خفيف  ·  30 طلقة  ·  دقة وحركة سريعة", "Light Assault Rifle  ·  30 rnd  ·  Agile CQB")
                       : wi == 3 ? Tx("رشاش متوسط  ·  100 طلقة  ·  تغطية نارية كثيفة", "Medium Machine Gun  ·  100 rnd  ·  Heavy Suppression")
                                 : Tx("قناصة دقيقة بمنظار  ·  10 طلقات  ·  تأمين الأسطح", "Precision Scoped Rifle  ·  10 rnd  ·  Rooftop Overwatch");
            if (SelectCard(r, Disp(Loc.WeaponName(wi, "")), sub, HeroRoster.PrimaryWeapon == wi))
                HeroRoster.PrimaryWeapon = wi;
        }

        UiKit.LabelShadow(new Rect(col2, cy, colW, h * 0.036f),
            Tx("رفاق فرقة المغاوير (3 من أصل 100 بطل · فرقة 4 مغاوير)", "YOUR 3 COMMANDO COMPANIONS (4-MAN TEAM · 100 HEROES)"), UiKit.StSection, UiKit.Gold);
        var chosen = HeroRoster.GetSelectedProfiles();
        float sy = cy + h * 0.042f, sRow = h * 0.068f;
        for (int i = 0; i < chosen.Count; i++)
        {
            var hp = chosen[i];
            var r = new Rect(col2, sy + i * (sRow + 6f), colW, sRow);
            Color roleCol = RoleColor(hp.role);
            UiKit.DrawGlassPanel(r, new Color(0.065f, 0.088f, 0.082f, 0.88f), UiKit.BorderDim, roleCol);
            string nm = Loc.IsArabic ? $"{hp.nameAr}   ·   {HeroRoster.RoleArabic(hp.role)}" : $"{hp.nameEn}   ·   {HeroRoster.RoleEnglish(hp.role)}";
            UiKit.LabelShadow(new Rect(r.x + 14, r.y, r.width - 28, r.height), Disp(nm), Loc.IsArabic ? UiKit.StBodyRight : UiKit.StBodyLeft, UiKit.TextMain);
        }
        var pickBtn = new Rect(col2, sy + 3 * (sRow + 6f) + 10f, colW, h * 0.060f);
        if (SimpleBtn(pickBtn, Tx("تغيير الرفاق الثلاثة (فتح قائمة الـ 100 بطل)", "CUSTOMIZE 3 COMMANDOS (OPEN 100-HERO ROSTER)"), false, UiKit.Emerald))
            screen = ScreenState.SquadPicker;

        DrawDifficultyStrip(px, h * 0.676f, pw, h);

        float ly = h * 0.876f, lh = h * 0.080f;
        var launchR = new Rect(w * 0.33f, ly, w * 0.34f, lh);
        bool hovL = launchR.Contains(Event.current.mousePosition);
        UiKit.DrawGlassPanel(launchR, hovL ? UiKit.CrimsonHover : UiKit.Crimson, UiKit.Gold, null, brackets: true, borderThick: 2f);
        UiKit.LabelShadow(launchR, Tx("ابدأ المهمة  —  فجر المنارة", "LAUNCH MISSION  —  DAWN OF THE LIGHTHOUSE"), UiKit.StBtn, Color.white);
        GUI.color = Color.white;
        if (GUI.Button(launchR, GUIContent.none, GUIStyle.none)) Deploy(HeroRoster.MissionMode.VerticalSlice, 1);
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
        UiKit.LabelShadow(new Rect(px, dy, pw, h * 0.036f),
            Tx("مستوى صعوبة المعركة (يحدّد قوة وعدد وشراسة الخصوم)", "COMBAT DIFFICULTY (CONTROLS ENEMY STRENGTH, COUNT & AGGRESSION)"), UiKit.StSection, UiKit.Gold);
        Color[] tierCols = { UiKit.Emerald, UiKit.Gold, new Color(0.96f, 0.56f, 0.20f), new Color(0.95f, 0.22f, 0.18f) };
        float bw4 = (pw - 30f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            float rx = Loc.IsArabic ? px + (3 - i) * (bw4 + 10f) : px + i * (bw4 + 10f);
            if (SimpleBtn(new Rect(rx, dy + h * 0.042f, bw4, h * 0.062f), Disp(Loc.DifficultyName((Difficulty.Level)i)), diffSel == i, tierCols[i]))
                diffSel = i;
        }
        var dp = Difficulty.Profiles[Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1)];
        string desc = Loc.IsArabic ? UiKit.ShapeAr(dp.arabicLine) : dp.line;
        UiKit.LabelShadow(new Rect(px, dy + h * 0.112f, pw, h * 0.036f), desc, UiKit.StSmall, UiKit.TextMuted);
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
            var stName = Loc.IsArabic ? UiKit.StBodyRight : UiKit.StBodyLeft;
            var stTag = Loc.IsArabic ? UiKit.StBodyLeft : UiKit.StBodyRight;
            UiKit.LabelShadow(new Rect(r.x + 14, r.y + 4, r.width - 28, r.height * 0.46f), nm, stName, Color.white);
            UiKit.LabelShadow(new Rect(r.x + 14, r.y + 4, r.width - 28, r.height * 0.46f), tag, stTag, sel ? UiKit.Emerald : UiKit.Gold);
            UiKit.LabelShadow(new Rect(r.x + 14, r.y + r.height * 0.52f, r.width - 28, r.height * 0.40f), meta, stName, UiKit.TextMuted);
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

        DrawDifficultyStrip(px, h * 0.495f, pw, h);

        var skBtn = new Rect(w * 0.32f, h * 0.72f, w * 0.36f, h * 0.090f);
        bool hov = skBtn.Contains(Event.current.mousePosition);
        UiKit.DrawGlassPanel(skBtn, hov ? new Color(0.14f, 0.28f, 0.17f, 0.98f) : new Color(0.10f, 0.21f, 0.13f, 0.95f), UiKit.Emerald, null, brackets: true, borderThick: 2f);
        UiKit.LabelShadow(skBtn, Tx("بدء المناوشة الحرة مع فرقة المغاوير (4)", "LAUNCH 4-MAN COMMANDO SKIRMISH"), UiKit.StBtn, Color.white);
        GUI.color = Color.white;
        if (GUI.Button(skBtn, GUIContent.none, GUIStyle.none)) Deploy(HeroRoster.MissionMode.FreeAssault, 1);
    }

    // ---- SCREEN 6: AAA ESC PAUSE MENU (100% RELOAD-SAFE VIA GameLifecycle!) ----
    void DrawPauseMenu(float w, float h)
    {
        float mw = Mathf.Min(w * 0.44f, h * 0.78f);
        float mh = h * 0.72f;
        float mx = (w - mw) * 0.5f;
        float my = (h - mh) * 0.5f;

        var card = new Rect(mx, my, mw, mh);
        UiKit.DrawGlassPanel(card, UiKit.ObsidianDeep, UiKit.Gold, UiKit.Gold, brackets: true, borderThick: 1.8f);

        UiKit.LabelShadow(new Rect(mx + 20, my + mh * 0.045f, mw - 40, mh * 0.055f),
            Tx("ثمن الكرامة · كورنيش بنغازي والصابري", "PRICE OF DIGNITY · BENGHAZI CORNICHE"), UiKit.StSmall, UiKit.Gold);
        UiKit.LabelShadow(new Rect(mx + 20, my + mh * 0.095f, mw - 40, mh * 0.105f),
            Tx("إيقاف مؤقت", "GAME PAUSED"), UiKit.StTitle, Color.white, 2f);
        UiKit.DrawGoldDivider(mx + mw * 0.14f, my + mh * 0.21f, mw * 0.72f);

        var ph = pc ? pc.GetComponent<PlayerHealth>() : null;
        int kills = ph ? ph.Kills : 0;
        string diffTxt = Loc.DifficultyName(Difficulty.Current);
        UiKit.LabelShadow(new Rect(mx + 20, my + mh * 0.23f, mw - 40, mh * 0.055f),
            Tx($"الصعوبة: {diffTxt}   ·   القتلى: {kills}   ·   [ESC] للاستئناف",
               $"DIFFICULTY: {diffTxt}   ·   KILLS: {kills}   ·   [ESC] RESUME"), UiKit.StSmall, UiKit.TextMuted);

        float bx = mx + mw * 0.10f, bw = mw * 0.80f;
        float by = my + mh * 0.315f, bh = mh * 0.102f, gap = mh * 0.026f;

        if (PauseActionBtn(new Rect(bx, by, bw, bh), Tx("استئناف القتال", "RESUME COMBAT"), UiKit.Emerald, primary: true))
            ResumeFromPause();

        if (PauseActionBtn(new Rect(bx, by + (bh + gap), bw, bh), Tx("خيارات اللعب", "GAME OPTIONS"), UiKit.Gold, primary: false))
            screen = ScreenState.Options;

        if (PauseActionBtn(new Rect(bx, by + (bh + gap) * 2f, bw, bh), Tx("إعادة المهمة", "RESTART MISSION"), UiKit.GoldSoft, primary: false))
            GameLifecycle.RestartCurrentMission();

        if (PauseActionBtn(new Rect(bx, by + (bh + gap) * 3f, bw, bh), Tx("القائمة الرئيسية", "MAIN MENU"), UiKit.BorderDim, primary: false))
            GameLifecycle.ReloadToMainMenu();

        if (PauseActionBtn(new Rect(bx, by + (bh + gap) * 4f, bw, bh), Tx("خروج من اللعبة", "QUIT TO DESKTOP"), new Color(0.85f, 0.25f, 0.22f, 0.9f), primary: false))
            Application.Quit();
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
    void DrawOptions(float w, float h)
    {
        float pw = Mathf.Min(w * 0.82f, h * 1.40f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.032f, pw, h * 0.068f, Tx("خيارات اللعب", "GAME OPTIONS"), backTarget: returnToPause ? ScreenState.Pause : ScreenState.MainMenu);

        float y = h * 0.125f, rowH = h * 0.108f, gap = h * 0.018f;

        UiKit.LabelShadow(new Rect(px, y, pw, h * 0.034f), Tx("جودة الجرافيك (محرك الإضاءة عالي الدقة)", "GRAPHICS QUALITY (HDRP)"), UiKit.StSection, UiKit.Gold);
        float bw4 = (pw - 30f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            float rx = Loc.IsArabic ? px + (3 - i) * (bw4 + 10f) : px + i * (bw4 + 10f);
            if (SimpleBtn(new Rect(rx, y + h * 0.039f, bw4, h * 0.058f), Disp(Loc.QualityName(i)), GraphicsQuality.Current == i))
                GraphicsQuality.Set(i, false);
        }
        y += rowH + gap;

        int prevDiff = diffSel;
        DrawDifficultyStrip(px, y, pw, h);
        if (diffSel != prevDiff)
            Difficulty.Set((Difficulty.Level)Mathf.Clamp(diffSel, 0, Difficulty.Profiles.Length - 1), "options menu");
        y += rowH + gap + h * 0.022f;

        UiKit.LabelShadow(new Rect(px, y, pw, h * 0.034f), Tx("توقيت الهجوم والإضاءة", "OPERATION TIME OF DAY"), UiKit.StSection, UiKit.Gold);
        float bw5 = (pw - 40f) / 5f;
        for (int i = 0; i < 5; i++)
        {
            float rx = Loc.IsArabic ? px + (4 - i) * (bw5 + 10f) : px + i * (bw5 + 10f);
            if (SimpleBtn(new Rect(rx, y + h * 0.039f, bw5, h * 0.058f), Disp(Loc.TimeName(i)), HeroRoster.StartTimeOfDay == i))
            { HeroRoster.StartTimeOfDay = i; TimeOfDay.Set(i, true); }
        }
        y += rowH + gap;

        UiKit.LabelShadow(new Rect(px, y, pw * 0.48f, h * 0.034f), Tx("مستوى الصوت العام", "MASTER AUDIO VOLUME"), UiKit.StSection, UiKit.Gold);
        float[] vols = { 0.4f, 0.7f, 0.9f, 1.0f };
        float vw = (pw * 0.48f - 21f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            if (SimpleBtn(new Rect(px + i * (vw + 7f), y + h * 0.039f, vw, h * 0.058f), $"{Mathf.RoundToInt(vols[i] * 100)}%", Mathf.Abs(CombatAudio.MasterVolume - vols[i]) < 0.08f))
            { CombatAudio.MasterVolume = vols[i]; AudioListener.volume = vols[i]; }
        }

        float sx = px + pw * 0.52f, sw = pw * 0.48f;
        UiKit.LabelShadow(new Rect(sx, y, sw, h * 0.034f), Tx("حساسية الماوس والتصويب", "MOUSE AIM SENSITIVITY"), UiKit.StSection, UiKit.Gold);
        float[] sens = { 0.07f, 0.12f, 0.18f, 0.25f };
        string[] sensLblAr = { "بطيء", "متوسط", "سريع", "عالي" };
        string[] sensLblEn = { "LOW", "MED", "FAST", "HIGH" };
        float curSens = rig ? rig.mouseSensitivity : 0.12f;
        float svw = (sw - 21f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            float rx = Loc.IsArabic ? sx + (3 - i) * (svw + 7f) : sx + i * (svw + 7f);
            if (SimpleBtn(new Rect(rx, y + h * 0.039f, svw, h * 0.058f), Tx(sensLblAr[i], sensLblEn[i]), Mathf.Abs(curSens - sens[i]) < 0.025f))
            { if (!rig) rig = FindFirstObjectByType<ThirdPersonCamera>(); if (rig) rig.mouseSensitivity = sens[i]; }
        }
        y += rowH + gap;

        UiKit.LabelShadow(new Rect(px, y, pw, h * 0.034f), Tx("لغة الواجهة والقوائم", "INTERFACE LANGUAGE"), UiKit.StSection, UiKit.Gold);
        if (SimpleBtn(new Rect(px, y + h * 0.039f, pw * 0.49f, h * 0.058f), UiKit.ShapeAr("العربية"), Loc.IsArabic)) Loc.Set(Loc.Lang.Arabic);
        if (SimpleBtn(new Rect(px + pw * 0.51f, y + h * 0.039f, pw * 0.49f, h * 0.058f), "ENGLISH", !Loc.IsArabic)) Loc.Set(Loc.Lang.English);

        var footR = new Rect(px, h * 0.875f, pw, h * 0.062f);
        UiKit.DrawGlassPanel(footR, UiKit.ObsidianDeep, UiKit.BorderDim);
        UiKit.LabelShadow(footR,
            Tx("التحكم: ESC إيقاف مؤقت  ·  1-5 الأسلحة (AK · VSS · سكين · PKM · RPG)  ·  6 دخان  ·  7 فلاش  ·  E (3ث) فتح باب  ·  F اقتحام  ·  F1-F4 المغاوير",
               "CONTROLS: ESC Pause  ·  1-5 Weapons (AK · VSS · Knife · PKM · RPG-7)  ·  6 Smoke  ·  7 Flash  ·  Hold E (3s) Door  ·  F Breach  ·  F1-F4 Squad"),
            UiKit.StSmall, UiKit.TextMuted);
    }

    // ---- Shared Frosted Controls ----

    void DrawTopBar(float x, float y, float w, float h, string title, ScreenState backTarget = ScreenState.MainMenu)
    {
        UiKit.DrawGlassPanel(new Rect(x, y, w, h), UiKit.ObsidianDeep, UiKit.GoldSoft, UiKit.Gold);
        UiKit.LabelShadow(new Rect(x, y, w, h), title, UiKit.StTitle, UiKit.TextMain);
        float bw = Mathf.Clamp(w * 0.14f, 110f, 175f);
        float bx = Loc.IsArabic ? x + 12f : x + w - bw - 12f;
        if (SimpleBtn(new Rect(bx, y + 8f, bw, h - 16f), Tx("رجوع", "BACK"), false))
            screen = backTarget;
    }

    bool SimpleBtn(Rect r, string label, bool active, Color? accentOpt = null)
    {
        Color accent = accentOpt ?? UiKit.Gold;
        bool hov = r.Contains(Event.current.mousePosition);
        Color fill = active ? UiKit.ActiveFill : hov ? UiKit.HoverFill : UiKit.Obsidian;
        Color bdr = active ? accent : hov ? new Color(accent.r, accent.g, accent.b, 0.7f) : UiKit.BorderDim;
        UiKit.DrawGlassPanel(r, fill, bdr, active ? accent : (Color?)null, brackets: active, borderThick: active ? 1.8f : 1f);
        UiKit.LabelShadow(r, label, UiKit.StSmall, active || hov ? Color.white : UiKit.TextMain);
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
