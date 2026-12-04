using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// URP Picture Quality Manager for "ثمن الكرامة" (Price of Dignity).
// Mirrors HDRP's GraphicsQuality API so GameStart Options, Pause Menu, GameLifecycle, and F8 hotkey work identically!
public class GraphicsQuality : MonoBehaviour
{
    public struct Level
    {
        public string name;
        public float scale;           // URP render scale % (67..100)
        public float shadowDistance;  // URP shadow distance (m)
        public int msaa;              // 1, 2, 4
        public bool rt;               // Always false on URP
    }

    public static readonly Level[] Levels =
    {
        new Level { name = "LOW",    scale = 70f,  shadowDistance = 75f,  msaa = 1 },
        new Level { name = "MEDIUM", scale = 85f,  shadowDistance = 115f, msaa = 2 },
        new Level { name = "HIGH",   scale = 100f, shadowDistance = 150f, msaa = 4 },
        new Level { name = "ULTRA",  scale = 100f, shadowDistance = 190f, msaa = 4 },
    };
    public const int DefaultLevel = 2;

    public static int Current { get; private set; } = DefaultLevel;
    public static string Name => Levels[Mathf.Clamp(Current, 0, Levels.Length - 1)].name;
    public static float LastFps { get; private set; }
    public static bool RayTracingReady => false;

    static GraphicsQuality inst;
    float labelUntil; bool fpsLog; float fpsT; int fpsN; readonly List<float> frames = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; Current = DefaultLevel; LastFps = 0f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        if (inst || !FindFirstObjectByType<PlayerController>()) return;
        inst = new GameObject("Graphics quality").AddComponent<GraphicsQuality>();
    }

    void Start()
    {
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        Texture.SetGlobalAnisotropicFilteringLimits(16, 16);

        int start = DefaultLevel;
        try { start = PlayerPrefs.GetInt("benghazi_quality_urp", DefaultLevel); } catch { start = DefaultLevel; }
        var a = System.Environment.GetCommandLineArgs();
        bool autotest = false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == "-quality" && i + 1 < a.Length) { int k = Find(a[i + 1]); if (k >= 0) start = k; }
            if (a[i] == "-novsync") { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            if (a[i] == "-fpslog") fpsLog = true;
            if (a[i] == "-autotest") autotest = true;
        }
        if (autotest && System.Array.IndexOf(a, "-quality") < 0) start = DefaultLevel;
        Set(start, false);
    }

    static int Find(string s)
    {
        s = s.ToLowerInvariant();
        for (int i = 0; i < Levels.Length; i++) if (Levels[i].name.ToLowerInvariant() == s) return i;
        return -1;
    }

    public static void Set(int index, bool label = true)
    {
        if (!inst) return;
        index = Mathf.Clamp(index, 0, Levels.Length - 1);
        Current = index;
        var l = Levels[index];
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.renderScale = l.scale / 100f;
            urp.shadowDistance = l.shadowDistance;
            urp.msaaSampleCount = l.msaa;
        }
        Cinematic(index);
        try { PlayerPrefs.SetInt("benghazi_quality_urp", index); } catch { }
        if (label) inst.labelUntil = Time.unscaledTime + 3f;
        Debug.Log($"[quality-urp] {l.name}: render scale {l.scale:F0} %, shadow distance {l.shadowDistance:F0} m, MSAA {l.msaa}x");
    }

    // the rest of the picture per level: texture filtering at grazing angles (the road, the walls along a street),
    // detail kept further out, the edge smoothing on the camera, the sun's shadows soft
    static void Cinematic(int index)
    {
        QualitySettings.anisotropicFiltering = index >= 2 ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
        if (index >= 2) Texture.SetGlobalAnisotropicFilteringLimits(8, 16);
        QualitySettings.lodBias = index switch { 0 => 0.8f, 1 => 1.2f, 2 => 1.6f, _ => 2.2f };
        foreach (var cam in Camera.allCameras)
        {
            var data = cam.GetUniversalAdditionalCameraData(); if (!data) continue;
            data.antialiasing = index == 0 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = index >= 2 ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            data.renderPostProcessing = true;
        }
        var sun = RenderSettings.sun; if (!sun) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun && sun.shadows != LightShadows.None) sun.shadows = index == 0 ? LightShadows.Hard : LightShadows.Soft;
    }

    void Update()
    {
        var k = Keyboard.current;
        if (k != null && k.f8Key.wasPressedThisFrame && !GameStart.MenuOpen)
            Set((Current + 1) % Levels.Length);

        float dt = Time.unscaledDeltaTime; fpsT += dt; fpsN++; frames.Add(dt);
        if (fpsT >= 5f)
        {
            LastFps = fpsN / fpsT;
            if (fpsLog)
            {
                frames.Sort(); int n = Mathf.Max(1, frames.Count / 100); float worst = 0;
                for (int j = frames.Count - n; j < frames.Count; j++) worst += frames[j];
                Debug.Log($"[fps-urp] {Name} {Screen.width}x{Screen.height} time {TimeOfDay.Name}: mean {LastFps:F1}, 1% low {n / worst:F1}, frames {fpsN}");
            }
            fpsT = 0; fpsN = 0; frames.Clear();
        }
    }

    void OnGUI()
    {
        if (GameStart.MenuOpen || Time.unscaledTime > labelUntil || Event.current.type != EventType.Repaint) return;
        UiKit.Ensure(Screen.height);
        float a = Mathf.Clamp01((labelUntil - Time.unscaledTime) * 1.4f);
        string s = UiKit.ShapeIfArabic(Loc.T($"الجودة البصرية  ·  {Loc.QualityName(Current)}", $"GRAPHICS  ·  {Loc.QualityName(Current)}"));
        float bw = Mathf.Clamp(Screen.width * 0.24f, 230f, 340f), bh = Screen.height * 0.046f;
        var r = new Rect((Screen.width - bw) * 0.5f, Screen.height * 0.165f, bw, bh);
        var keep = GUI.color;
        UiKit.DrawGlassPanel(r, new Color(0.03f, 0.042f, 0.056f, 0.84f * a), new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.65f * a));
        UiKit.LabelShadow(r, s, UiKit.StHudCenter, new Color(UiKit.TextMain.r, UiKit.TextMain.g, UiKit.TextMain.b, a));
        GUI.color = keep;
    }
}
