using UnityEngine;
using UnityEngine.InputSystem;

// The screen before the game: choose how hard the fight is.
//   مقاتل مبتدئ   Beginner fighter        1
//   مقاتل متقدم   Advanced fighter        2
//   مقاتل خبير    Expert fighter          3
//   أنت لن تنجو   You will not survive    4
// Click one, press 1-4, or Up / Down and Enter. While it is up the game stands still (time stopped, the
// mouse free, the soldier, his rifle and the camera take no input) and nobody is in the district: the
// director (EnemySpawner) waits for the choice. "-difficulty <beginner|advanced|expert|nosurvive>" on the
// command line chooses without the screen; the automated test (-autotest) runs at ADVANCED unless told.
// Afterwards this draws one small line under the score: the level, where you are, and how the fight stands.
// The Arabic is drawn with ArabicText.Shape (OnGUI cannot join or order Arabic letters by itself) in an
// Arabic-capable font of the system; the English under each name is there in any case.
// Starts itself; nothing in the scene refers to it.
public class GameStart : MonoBehaviour
{
    public static bool MenuOpen { get; private set; }
    static GameStart inst;

    static readonly string[] English = { "BEGINNER FIGHTER", "ADVANCED FIGHTER", "EXPERT FIGHTER", "YOU WILL NOT SURVIVE" };
    const string TitleArabic = "اختر مستوى القتال", TitleEnglish = "CHOOSE YOUR LEVEL";

    PlayerController pc; WeaponController wc; ThirdPersonCamera rig; EnemySpawner director;
    bool pcExt, wcExt, rigExt, pcFrozen, wcFrozen, handBack;      // handBack: the choice is made, input goes back when the keys are let go
    int sel = 1, handFrames; float keepScale = 1f, nextFind;
    Font arabic; string title; string[] names;
    GUIStyle arTitle, arName, enTitle, enName, enLine, hud; int styledFor;
    Vector2 lastMouse = new Vector2(-1, -1);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { MenuOpen = false; inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!FindFirstObjectByType<PlayerController>()) return;
        inst = new GameObject("Game start").AddComponent<GameStart>();
        string cl = System.Environment.CommandLine;
        if (Difficulty.FromCommandLine(out var level)) Difficulty.Set(level, "command line");
        else if (cl.Contains("-autotest") || cl.Contains("-batchmode")) Difficulty.Set(Difficulty.Level.Advanced, "no choice screen in an automated run");
        else inst.Open();
    }

    // stop the game and take the controls away until a level is chosen
    void Open()
    {
        pc = FindFirstObjectByType<PlayerController>(); wc = FindFirstObjectByType<WeaponController>(); rig = FindFirstObjectByType<ThirdPersonCamera>();
        if (pc) { pcExt = pc.externalInput; pcFrozen = pc.frozen; pc.externalInput = true; pc.frozen = true; }
        if (wc) { wcExt = wc.externalInput; wcFrozen = wc.frozen; wc.externalInput = true; wc.frozen = true; }
        if (rig) { rigExt = rig.externalInput; rig.externalInput = true; }      // set before its Start: it does not grab the mouse
        keepScale = Time.timeScale > 0 ? Time.timeScale : 1f; Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        arabic = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Tahoma", "Arial" }, 48);
        title = ArabicText.Shape(TitleArabic);
        names = new string[Difficulty.Profiles.Length];
        for (int i = 0; i < names.Length; i++) names[i] = ArabicText.Shape(Difficulty.Profiles[i].arabic);
        MenuOpen = true;
    }

    void Choose(int i)
    {
        if (!MenuOpen) return;
        Difficulty.Set((Difficulty.Level)Mathf.Clamp(i, 0, Difficulty.Profiles.Length - 1), "chosen on the start screen");
        MenuOpen = false; Time.timeScale = keepScale;
        // the click or the key that chose must not also fire the rifle or change the weapon: the controls come
        // back once everything has been let go
        handBack = true; handFrames = 0;
    }

    void HandBack()
    {
        handBack = false;
        if (pc) { pc.externalInput = pcExt; pc.frozen = pcFrozen; }
        if (wc) { wc.externalInput = wcExt; wc.frozen = wcFrozen; }
        if (rig) rig.externalInput = rigExt;
        if (Application.isFocused && !rigExt) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }

    float shotAt; bool shotTaken;
    void Update()
    {
        var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
        if (handBack)
        {
            bool held = (k != null && k.anyKey.isPressed) || (m != null && m.leftButton.isPressed) || (g != null && g.buttonSouth.isPressed);
            if (++handFrames >= 2 && !held) HandBack();
            return;
        }
        if (!MenuOpen) return;
        // for a picture of this screen without a person at the keyboard:  Benghazi.exe -menushot
        if (shotAt == 0 && System.Environment.CommandLine.Contains("-menushot")) shotAt = Time.realtimeSinceStartup + 3f;
        if (shotAt > 0 && Time.realtimeSinceStartup > shotAt)
        {
            if (!shotTaken) { shotTaken = true; shotAt = Time.realtimeSinceStartup + 1.5f; ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../../unity_shots/menu_difficulty.png"))); }
            else Application.Quit();
        }
        if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        int n = Difficulty.Profiles.Length;
        if (k != null)
        {
            if (k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame) { Choose(0); return; }
            if (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame) { Choose(1); return; }
            if (k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame) { Choose(2); return; }
            if (k.digit4Key.wasPressedThisFrame || k.numpad4Key.wasPressedThisFrame) { Choose(3); return; }
            if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) sel = (sel + n - 1) % n;
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) sel = (sel + 1) % n;
            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) { Choose(sel); return; }
        }
        if (g != null)
        {
            if (g.dpad.up.wasPressedThisFrame) sel = (sel + n - 1) % n;
            if (g.dpad.down.wasPressedThisFrame) sel = (sel + 1) % n;
            if (g.buttonSouth.wasPressedThisFrame) { Choose(sel); return; }
        }
        // the mouse, read here as well as in OnGUI (whichever of the two gets the click first)
        if (m != null && m.leftButton.wasPressedThisFrame)
        {
            var mp = m.position.ReadValue(); mp.y = Screen.height - mp.y;
            for (int i = 0; i < n; i++) if (Row(i, Screen.width, Screen.height).Contains(mp)) { Choose(i); return; }
        }
    }

    // where the i-th choice is drawn
    static Rect Row(int i, float w, float h)
    {
        float bw = Mathf.Min(w * 0.6f, h * 1.1f), bh = h * 0.135f, gap = h * 0.018f;
        return new Rect((w - bw) / 2, h * 0.27f + i * (bh + gap), bw, bh);
    }

    void Styles(float h)
    {
        int key = Mathf.RoundToInt(h);
        if (arTitle != null && styledFor == key) return;
        styledFor = key;
        var label = GUI.skin.label;
        arTitle = new GUIStyle(label) { font = arabic, fontSize = Mathf.RoundToInt(h * 0.062f), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        arName = new GUIStyle(label) { font = arabic, fontSize = Mathf.RoundToInt(h * 0.044f), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        enTitle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(h * 0.022f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        enName = new GUIStyle(label) { fontSize = Mathf.RoundToInt(h * 0.024f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        enLine = new GUIStyle(label) { fontSize = Mathf.RoundToInt(h * 0.018f), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        hud = new GUIStyle(label) { fontSize = Mathf.RoundToInt(h * 0.017f), fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
    }

    void OnGUI()
    {
        float w = Screen.width, h = Screen.height;
        Styles(h);
        GUI.depth = MenuOpen ? -1000 : 0;                            // the choice screen goes over the game's own HUD
        if (!MenuOpen) { if (Event.current.type == EventType.Repaint) Hud(w, h); return; }

        var white = Texture2D.whiteTexture; var ev = Event.current;
        GUI.color = new Color(0.03f, 0.035f, 0.04f, 0.9f); GUI.DrawTexture(new Rect(0, 0, w, h), white);
        Text(new Rect(0, h * 0.09f, w, h * 0.1f), title, arTitle, Color.white);
        Text(new Rect(0, h * 0.19f, w, h * 0.04f), TitleEnglish, enTitle, new Color(0.8f, 0.78f, 0.7f));

        int n = Difficulty.Profiles.Length;
        float bh = Row(0, w, h).height;
        // the row under the mouse is the chosen one - but only when the mouse has moved, so the arrow keys keep working
        bool mouseMoved = (ev.mousePosition - lastMouse).sqrMagnitude > 1f;
        if (ev.type == EventType.Repaint) lastMouse = ev.mousePosition;
        for (int i = 0; i < n; i++)
        {
            var r = Row(i, w, h);
            if (mouseMoved && r.Contains(ev.mousePosition)) sel = i;
            bool on = sel == i, last = i == n - 1;
            var edge = last ? new Color(0.75f, 0.16f, 0.12f) : new Color(0.78f, 0.7f, 0.5f);
            GUI.color = on ? new Color(edge.r, edge.g, edge.b, 0.9f) : new Color(1, 1, 1, 0.18f); GUI.DrawTexture(r, white);
            GUI.color = on ? new Color(0.13f, 0.12f, 0.1f, 0.96f) : new Color(0.07f, 0.075f, 0.08f, 0.96f);
            GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), white);
            Text(new Rect(r.x, r.y + bh * 0.04f, r.width, bh * 0.46f), names[i], arName, on ? Color.white : new Color(0.86f, 0.86f, 0.86f));
            Text(new Rect(r.x, r.y + bh * 0.5f, r.width, bh * 0.24f), $"{i + 1}    {English[i]}", enName, on ? edge : new Color(0.7f, 0.7f, 0.7f));
            Text(new Rect(r.x, r.y + bh * 0.73f, r.width, bh * 0.22f), Difficulty.Profiles[i].line, enLine, new Color(0.72f, 0.72f, 0.72f));
            GUI.color = Color.white;
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { Choose(i); break; }
        }
        Text(new Rect(0, Row(n, w, h).y + h * 0.005f, w, h * 0.04f), "click   ·   1 - 4   ·   Up / Down + Enter", enLine, new Color(0.6f, 0.6f, 0.6f));
        GUI.color = Color.white;
    }

    // one quiet line under KILLS / BEST: level, ground, state of the fight
    void Hud(float w, float h)
    {
        if (!director && Time.unscaledTime >= nextFind) { director = FindFirstObjectByType<EnemySpawner>(); nextFind = Time.unscaledTime + 2f; }
        string s = Difficulty.Name + (director ? " · " + director.StateLabel : "");
        var r = new Rect(w - 920, 16 + h * 0.042f, 900, h * 0.03f); var keep = GUI.color;
        GUI.color = new Color(0, 0, 0, 0.55f); GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), s, hud);
        GUI.color = new Color(1, 1, 1, 0.62f); GUI.Label(r, s, hud);
        GUI.color = keep;
    }

    static void Text(Rect r, string text, GUIStyle style, Color c)
    {
        GUI.color = new Color(0, 0, 0, 0.8f); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
        GUI.color = c; GUI.Label(r, text, style);
    }
}
