using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

// Picture quality for the HDRP build, switched while the game runs.
//   F8                 next level (LOW -> MEDIUM -> HIGH -> ULTRA -> RT, RT only where the card can do it)
//   -quality <name>    start at low | medium | high | ultra | rt
//   -novsync           do not wait for the monitor (to measure the real frame rate)
//   -fpslog            write the frame rate to the player log every 5 seconds
// A level is: how many pixels are drawn before the temporal upscaler brings the picture back to the window's
// size, how sharp and how far the sun shadows go, and which of the screen-space effects HDRP adds over URP are
// on (reflections, bounce light, shadows at contact, fog you can see the sun shafts in). It is a global volume
// (priority 80) over the scene's, plus the sun's shadow map and the dynamic-resolution scale - nothing is
// rebuilt, so the change is instant. Starts itself; nothing in the scene refers to it.
public class GraphicsQuality : MonoBehaviour
{
    public struct Level
    {
        public string name; public float scale;              // % of the window drawn
        public int shadowLevel; public float shadowDistance;   // 0..3 = 1024 / 2048 / 2048 / 4096 for the sun
        public bool ssr, ssgi, contact, volumetric; public int effects;    // 0..2 quality of the screen-space effects
        public float aoIntensity; public bool motionBlur;
        public bool rt;                                       // reflections and bounce light by ray tracing (needs an RTX-class card)
    }
    public static readonly Level[] Levels =
    {
        new Level { name = "LOW",    scale = 67,  shadowLevel = 0, shadowDistance = 80,  ssr = false, ssgi = false, contact = false, volumetric = false, effects = 0, aoIntensity = 1.2f, motionBlur = false },
        new Level { name = "MEDIUM", scale = 85,  shadowLevel = 1, shadowDistance = 120, ssr = true,  ssgi = false, contact = true,  volumetric = true,  effects = 0, aoIntensity = 1.4f, motionBlur = true },
        new Level { name = "HIGH",   scale = 100, shadowLevel = 2, shadowDistance = 150, ssr = true,  ssgi = true,  contact = true,  volumetric = true,  effects = 1, aoIntensity = 1.5f, motionBlur = true },
        new Level { name = "ULTRA",  scale = 100, shadowLevel = 3, shadowDistance = 180, ssr = true,  ssgi = true,  contact = true,  volumetric = true,  effects = 2, aoIntensity = 1.6f, motionBlur = true },
        // HIGH with the two screen-space effects replaced by ray tracing: a reflection shows what is behind the camera
        // or hidden by the gun, and light bounces off surfaces that are not on screen
        new Level { name = "RT",     scale = 100, shadowLevel = 2, shadowDistance = 150, ssr = true,  ssgi = true,  contact = true,  volumetric = true,  effects = 1, aoIntensity = 1.5f, motionBlur = true, rt = true },
    };
    public const int DefaultLevel = 2;

    public static int Current { get; private set; } = DefaultLevel;
    public static string Name => Levels[Current].name;
    public static float LastFps { get; private set; }
    static GraphicsQuality inst; static float scale = 100;

    Volume volume; ScreenSpaceReflection ssr; GlobalIllumination gi; ContactShadows contact; Fog fog; HDShadowSettings shadows; ScreenSpaceAmbientOcclusion ao; MotionBlur blur;
    float labelUntil; GUIStyle style; bool fpsLog; float fpsT; int fpsN; float fpsWorst; readonly List<float> frames = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        if (inst || !FindFirstObjectByType<PlayerController>()) return;
        inst = new GameObject("Graphics quality").AddComponent<GraphicsQuality>();
    }

    void Start()
    {
        var vg = new GameObject("Quality volume"); vg.transform.SetParent(transform, false);
        volume = vg.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 80;
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        ssr = p.Add<ScreenSpaceReflection>(true); gi = p.Add<GlobalIllumination>(true); contact = p.Add<ContactShadows>(true);
        fog = p.Add<Fog>(false); fog.active = true; shadows = p.Add<HDShadowSettings>(false); shadows.active = true;
        ao = p.Add<ScreenSpaceAmbientOcclusion>(false); ao.active = true; blur = p.Add<MotionBlur>(false); blur.active = true;
        volume.profile = p;

        DynamicResolutionHandler.SetDynamicResScaler(() => scale, DynamicResScalePolicyType.ReturnsPercentage);
        var cam = Camera.main;
        if (cam && cam.TryGetComponent<HDAdditionalCameraData>(out var cd)) cd.allowDynamicResolution = true;

        // textures seen at a shallow angle (the paving, the road, the rifle) stay sharp into the distance
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable; Texture.SetGlobalAnisotropicFilteringLimits(16, 16);

        int start = DefaultLevel;
        try { start = PlayerPrefs.GetInt("benghazi_quality", DefaultLevel); } catch { start = DefaultLevel; }
        var a = System.Environment.GetCommandLineArgs();
        // HDR10 output (10 bits, wide gamut, ACES for a 1000-nit display) only when asked for with -hdr and the display offers it
        bool wantHdr = System.Array.IndexOf(a, "-hdr") >= 0; var hdr = HDROutputSettings.main;
        if (hdr != null && hdr.available) { hdr.RequestHDRModeChange(wantHdr); Debug.Log($"[quality] HDR display available, output {(wantHdr ? "HDR10" : "SDR (start with -hdr for HDR10)")}"); }
        else Debug.Log("[quality] no HDR display" + (wantHdr ? " - -hdr ignored" : ""));
        bool autotest = false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == "-quality" && i + 1 < a.Length) { int k = Find(a[i + 1]); if (k >= 0) start = k; }
            if (a[i] == "-novsync") { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            if (a[i] == "-fpslog") fpsLog = true;
            if (a[i] == "-autotest") autotest = true;
        }
        if (autotest && System.Array.IndexOf(a, "-quality") < 0) start = DefaultLevel;       // a test run does not depend on what was played before
        Set(start, false);
    }

    static int Find(string s)
    {
        s = s.ToLowerInvariant();
        for (int i = 0; i < Levels.Length; i++) if (Levels[i].name.ToLowerInvariant() == s) return i;
        return -1;
    }

    /// <summary>Is ray tracing there to be used: built into the player and offered by this card and driver?</summary>
    public static bool RayTracingReady => SystemInfo.supportsRayTracing && RenderPipelineManager.currentPipeline is HDRenderPipeline hd && hd.rayTracingSupported;

    public static void Set(int index, bool label = true)
    {
        if (!inst) return;
        index = Mathf.Clamp(index, 0, Levels.Length - 1);
        if (Levels[index].rt && !RayTracingReady) { Debug.Log("[quality] RT asked for, but ray tracing is not available on this machine: HIGH instead"); index = DefaultLevel; }
        Current = index; var l = Levels[index];
        scale = l.scale;
        var i = inst;
        i.ssr.enabled.Override(l.ssr); i.ssr.quality.Override(l.effects);
        i.gi.enable.Override(l.ssgi); i.gi.quality.Override(l.effects); i.gi.fullResolutionSS.Override(l.effects >= 2);
        var cast = l.rt ? RayCastingMode.RayTracing : RayCastingMode.RayMarching;
        i.ssr.tracing.Override(cast); i.ssr.mode.Override(RayTracingMode.Performance);
        i.gi.tracing.Override(cast); i.gi.mode.Override(RayTracingMode.Performance);
        i.contact.enable.Override(l.contact); i.contact.quality.Override(l.effects);
        i.fog.enableVolumetricFog.Override(l.volumetric);
        i.fog.fogControlMode = FogControl.Balance; i.fog.volumetricFogBudget = l.effects == 0 ? 0.22f : l.effects == 1 ? 0.33f : 0.5f; i.fog.resolutionDepthRatio = 0.6f;
        i.fog.depthExtent.Override(l.effects == 0 ? 64f : 96f);
        i.shadows.maxShadowDistance.Override(l.shadowDistance);
        i.ao.intensity.Override(l.aoIntensity); i.ao.quality.Override(l.effects);
        i.blur.intensity.Override(l.motionBlur ? 0.22f : 0f);
        Light sun = RenderSettings.sun;
        if (!sun) foreach (var x in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (x.type == LightType.Directional) { sun = x; break; }
        if (sun && sun.TryGetComponent<HDAdditionalLightData>(out var hd)) { hd.SetShadowResolutionOverride(false); hd.SetShadowResolutionLevel(l.shadowLevel); }
        try { PlayerPrefs.SetInt("benghazi_quality", index); } catch { }
        if (label) i.labelUntil = Time.unscaledTime + 3f;
        Debug.Log($"[quality] {l.name}: render scale {l.scale:F0} %, sun shadow level {l.shadowLevel} to {l.shadowDistance:F0} m, SSR {l.ssr}, SSGI {l.ssgi}, contact shadows {l.contact}, volumetric fog {l.volumetric}, ray tracing {l.rt}");
    }

    void Update()
    {
        var k = Keyboard.current;
        if (k != null && k.f8Key.wasPressedThisFrame)
        {
            int next = (Current + 1) % Levels.Length; if (Levels[next].rt && !RayTracingReady) next = (next + 1) % Levels.Length;
            Set(next);
        }
        // frame rate: mean, and the mean of the slowest 1 % of frames
        float dt = Time.unscaledDeltaTime; fpsT += dt; fpsN++; frames.Add(dt);
        if (fpsT >= 5f)
        {
            LastFps = fpsN / fpsT;
            if (fpsLog)
            {
                frames.Sort(); int n = Mathf.Max(1, frames.Count / 100); float worst = 0; for (int j = frames.Count - n; j < frames.Count; j++) worst += frames[j];
                Debug.Log($"[fps] {Name} {Screen.width}x{Screen.height} time {TimeOfDay.Name}: mean {LastFps:F1}, 1% low {n / worst:F1}, frames {fpsN}");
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
