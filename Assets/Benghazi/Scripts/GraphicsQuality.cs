using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// AAA Scalable Display & Graphics Quality Engine for "ثمن الكرامة" (Price of Dignity).
// Scales ALL 3D assets (characters, heroes, enemies, weapons, vehicles, buildings, roads, wildlife, VFX)
// seamlessly across 4 hardware tiers + Custom mode:
//   0 = LOW    (HD  720p)  — Minimum / Integrated & older GPUs
//   1 = MEDIUM (FHD 1080p) — Standard PC experience
//   2 = HIGH   (2K  1440p) — High-end GPUs (default)
//   3 = ULTRA  (4K  2160p) — Maximum cinema fidelity
// 100% backward-compatible with SetupProbe, AutoTest, GameStart, GameLifecycle, and F8 hotkey.
public class GraphicsQuality : MonoBehaviour
{
    public struct Level
    {
        public string name;
        public float scale;           // URP render scale % (65..125)
        public float shadowDistance;  // URP shadow distance (m)
        public int msaa;              // 1, 2, 4
        public bool rt;               // Always false on URP
    }

    public static readonly Level[] Levels =
    {
        new Level { name = "LOW",    scale = 75f,  shadowDistance = 80f,  msaa = 1 },
        new Level { name = "MEDIUM", scale = 100f, shadowDistance = 120f, msaa = 2 },
        new Level { name = "HIGH",   scale = 100f, shadowDistance = 150f, msaa = 4 },
        new Level { name = "ULTRA",  scale = 75f,  shadowDistance = 200f, msaa = 1 },
    };
    public const int DefaultLevel = 2;

    // ------------------------------------------------------------------ Resolution & Display tables
    public static readonly (int w, int h, string tagAr, string tagEn)[] ResolutionOptions =
    {
        (1280, 720,  "HD 720p",   "HD 1280x720"),
        (1920, 1080, "FHD 1080p", "FHD 1920x1080"),
        (2560, 1440, "2K 1440p",  "2K 2560x1440"),
        (3840, 2160, "4K 2160p",  "4K 3840x2160"),
        (0,    0,    "أصلية",      "NATIVE"),
    };
    public static readonly float[] RenderScaleValues = { 65f, 75f, 85f, 100f, 115f, 125f };
    public static readonly int[] FpsCapValues = { 30, 60, 90, 120, 144, -1 };
    public static readonly float[] FovValues = { 60f, 65f, 75f, 85f, 90f };

    // ------------------------------------------------------------------ Public live state
    public static int Current { get; private set; } = DefaultLevel;
    public static bool IsCustom { get; private set; }
    public static string Name => IsCustom ? "CUSTOM" : Levels[Mathf.Clamp(Current, 0, Levels.Length - 1)].name;
    public static float LastFps { get; private set; }
    public static float LastFrameMs { get; private set; }
    public static bool RayTracingReady => false;

    // Granular Display & Graphics settings (all live-editable + persisted)
    public static int ResolutionIndex { get; private set; } = 4;     // 0=HD, 1=FHD, 2=2K, 3=4K, 4=Native
    public static int DisplayModeIndex { get; private set; } = 1;    // 0=Fullscreen, 1=Borderless, 2=Windowed
    public static int RenderScaleIndex { get; private set; } = 3;    // 3 = 100%
    public static int VSyncEnabled { get; private set; } = 1;        // 0=Off, 1=On
    public static int FpsCapIndex { get; private set; } = 5;         // 5 = Unlimited
    public static int FovIndex { get; private set; } = 1;            // 1 = 65 deg (default baseFov)
    public static bool ShowFpsCounter { get; private set; } = false;

    // Asset & World Quality (0=HD/Low, 1=FHD/Standard, 2=2K/High, 3=4K/Ultra)
    public static int TextureTier { get; private set; } = DefaultLevel;
    public static int ModelLodTier { get; private set; } = DefaultLevel;
    public static int ViewDistanceTier { get; private set; } = DefaultLevel;
    public static int AnisoTier { get; private set; } = DefaultLevel;
    public static int WildlifeEnvTier { get; private set; } = DefaultLevel;

    // Shadows & Post-FX Quality
    public static int ShadowTier { get; private set; } = DefaultLevel;
    public static int AntiAliasingTier { get; private set; } = DefaultLevel;
    public static int SsaoTier { get; private set; } = DefaultLevel;
    public static int VfxTier { get; private set; } = DefaultLevel;
    public static int PostFxTier { get; private set; } = DefaultLevel;
    public static bool AdsDofEnabled { get; private set; } = true;
    public static bool FilmGrainEnabled { get; private set; } = true;

    /// <summary>Event raised whenever any graphics or display setting changes.</summary>
    public static event Action OnSettingsChanged;

    // Derived runtime multipliers read by Atmosphere, StreetAnimals, PalmSway, WeaponController, TimeOfDay, ThirdPersonCamera
    public static float VfxDensityMultiplier => VfxTier switch { 0 => 0.25f, 1 => 0.65f, 2 => 1.00f, _ => 1.35f };
    public static float WildlifeCullDistance => WildlifeEnvTier switch { 0 => 40f, 1 => 75f, 2 => 130f, _ => 220f };
    public static bool PalmSwayActive => WildlifeEnvTier >= 1;
    public static float CameraFarClip => ViewDistanceTier switch { 0 => 700f, 1 => 1200f, 2 => 2000f, _ => 3200f };
    public static float CurrentFov => FovValues[Mathf.Clamp(FovIndex, 0, FovValues.Length - 1)];

    // Command-line probe lock: never resize window when launched by automated probes or explicit -screen-* flags
    public static bool IsProbeOrFixedWindow
    {
        get
        {
            string cl = Environment.CommandLine;
            return Application.isEditor
                || cl.Contains("-screen-")
                || cl.Contains("-autotest")
                || cl.Contains("-setupprobe")
                || cl.Contains("-batchmode")
                || cl.Contains("probe");
        }
    }

    static GraphicsQuality inst;
    static bool noVsyncArg;
    float labelUntil;
    bool fpsLog;
    float fpsT;
    int fpsN;
    readonly List<float> frames = new();

    const string PrefVerKey = "benghazi_gfx_v2";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        inst = null;
        Current = DefaultLevel;
        IsCustom = false;
        LastFps = 0f;
        LastFrameMs = 0f;
        noVsyncArg = false;
        OnSettingsChanged = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();

    public static void EnsureBooted()
    {
        if (inst || !FindFirstObjectByType<PlayerController>()) return;
        inst = new GameObject("Graphics quality").AddComponent<GraphicsQuality>();
    }

    // ------------------------------------------------------------------ Hardware Auto-Detection
    public static int DetectRecommendedTier()
    {
        int vram = SystemInfo.graphicsMemorySize;   // MB
        int ram = SystemInfo.systemMemorySize;      // MB
        string gpu = (SystemInfo.graphicsDeviceName ?? "").ToLowerInvariant();
        bool integrated = gpu.Contains("intel") && (gpu.Contains("uhd") || gpu.Contains("hd graphics") || gpu.Contains("iris"))
                       || gpu.Contains("radeon(tm) graphics")
                       || gpu.Contains("vega 8") || gpu.Contains("vega 7") || gpu.Contains("vega 3");

        if (vram > 0 && vram < 3200) return 0;      // HD (Minimum)
        if (ram > 0 && ram < 7500) return 0;        // HD (Minimum)
        if (integrated && vram < 4500) return 0;    // HD (Minimum)
        if (vram >= 11500 && ram >= 15500) return 3;// 4K (Ultra)
        if (vram >= 6500 && ram >= 12000) return 2; // 2K (High)
        return 1;                                   // FHD (Standard)
    }

    public static string HardwareSummaryText()
    {
        string gpu = SystemInfo.graphicsDeviceName ?? "GPU";
        if (gpu.Length > 34) gpu = gpu.Substring(0, 34).TrimEnd();
        float vramGb = SystemInfo.graphicsMemorySize / 1024f;
        float ramGb = SystemInfo.systemMemorySize / 1024f;
        int rec = DetectRecommendedTier();
        string recLabel = rec switch { 0 => "HD", 1 => "FHD", 2 => "2K", _ => "4K" };
        string fpsPart = LastFps > 1f ? $"  |  {LastFps:F0} FPS" : "";
        return $"{gpu}  ·  VRAM {vramGb:F1} GB  ·  RAM {ramGb:F0} GB  ·  {Screen.width}x{Screen.height}{fpsPart}  ·  REC: {recLabel}";
    }

    void Start()
    {
        bool hadSaved = false;
        int start = DefaultLevel;
        try
        {
            hadSaved = PlayerPrefs.GetInt(PrefVerKey, 0) == 1;
            if (hadSaved) LoadAllPrefs();
            else
            {
                start = PlayerPrefs.GetInt("benghazi_quality_urp", DefaultLevel);
                ApplyPresetValues(start, setResolution: false);
            }
        }
        catch
        {
            ApplyPresetValues(DefaultLevel, setResolution: false);
        }

        var a = Environment.GetCommandLineArgs();
        bool autotest = false;
        int forcedTier = -1;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == "-quality" && i + 1 < a.Length) { int k = Find(a[i + 1]); if (k >= 0) forcedTier = k; }
            if (a[i] == "-novsync") { noVsyncArg = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            if (a[i] == "-fpslog") fpsLog = true;
            if (a[i] == "-autotest") autotest = true;
        }

        if (forcedTier >= 0)
            Set(forcedTier, false);
        else if (autotest)
            Set(DefaultLevel, false);
        else if (hadSaved)
            ApplyAll(applyDisplay: !IsProbeOrFixedWindow, save: false, showToast: false);
        else
            Set(start, false);
    }

    static int Find(string s)
    {
        s = s.ToLowerInvariant();
        if (s == "hd" || s == "720p" || s == "min" || s == "minimum") return 0;
        if (s == "fhd" || s == "1080p" || s == "standard" || s == "std") return 1;
        if (s == "2k" || s == "1440p") return 2;
        if (s == "4k" || s == "2160p" || s == "max") return 3;
        for (int i = 0; i < Levels.Length; i++) if (Levels[i].name.ToLowerInvariant() == s) return i;
        return -1;
    }

    // ------------------------------------------------------------------ Master Preset Application
    public static void Set(int index, bool label = true)
    {
        Set(index, label, applyResolution: false);
    }

    public static void Set(int index, bool label, bool applyResolution)
    {
        index = Mathf.Clamp(index, 0, Levels.Length - 1);
        Current = index;
        IsCustom = false;
        ApplyPresetValues(index, applyResolution);
        ApplyAll(applyDisplay: applyResolution && !IsProbeOrFixedWindow, save: true, showToast: label);
    }

    public static void ApplyAutoDetected()
    {
        int rec = DetectRecommendedTier();
        Set(rec, label: true, applyResolution: !IsProbeOrFixedWindow);
    }

    public static void ResetDefaults()
    {
        ResolutionIndex = 4; // Native
        DisplayModeIndex = 1; // Borderless
        VSyncEnabled = 1;
        FpsCapIndex = 5; // Unlimited
        FovIndex = 1; // 65 deg
        ShowFpsCounter = false;
        Set(DefaultLevel, label: false, applyResolution: !IsProbeOrFixedWindow);
    }

    static int NativeHeight() => Mathf.Max(Display.main != null ? Display.main.systemHeight : 0, Screen.currentResolution.height);

    static void ApplyPresetValues(int index, bool setResolution)
    {
        if (setResolution)
            ResolutionIndex = Mathf.Clamp(index, 0, 3); // 0=HD, 1=FHD, 2=2K, 3=4K

        RenderScaleIndex = index switch { 0 => 1, 1 => 3, 2 => 3, _ => NativeHeight() >= 1440 ? 1 : 5 }; // 75% on HD-Low; ULTRA by the screen: 125% under 1440p (2400x1500 for a 1920x1200 screen), 75% from 1440p up
        // (graphics roadmap, 16 Dec 2026) ULTRA was 75 % everywhere for STP to rebuild - but URP turns TAA and STP off on a stacked
        // camera (the gun's overlay), so on a 1920x1200 screen ULTRA drew 1440x900 stretched by FSR: below HIGH's sharpness
        TextureTier = index;
        ModelLodTier = index;
        ViewDistanceTier = index;
        AnisoTier = index;
        WildlifeEnvTier = index;
        ShadowTier = index;
        AntiAliasingTier = index;
        SsaoTier = index;
        VfxTier = index;
        PostFxTier = index;
        AdsDofEnabled = index >= 2;
        FilmGrainEnabled = index >= 2;
    }

    // ------------------------------------------------------------------ Individual Granular Setters (Auto-switch to Custom)
    public static void SetResolution(int idx)
    {
        ResolutionIndex = Mathf.Clamp(idx, 0, ResolutionOptions.Length - 1);
        ApplyDisplaySettings();
        SaveAllPrefs();
        OnSettingsChanged?.Invoke();
    }

    public static void SetDisplayMode(int idx)
    {
        DisplayModeIndex = Mathf.Clamp(idx, 0, 2);
        ApplyDisplaySettings();
        SaveAllPrefs();
        OnSettingsChanged?.Invoke();
    }

    public static void SetRenderScale(int idx)
    {
        RenderScaleIndex = Mathf.Clamp(idx, 0, RenderScaleValues.Length - 1);
        MarkCustomAndApply();
    }

    public static void SetVSync(int on)
    {
        VSyncEnabled = on != 0 ? 1 : 0;
        ApplyFramePacing();
        SaveAllPrefs();
        OnSettingsChanged?.Invoke();
    }

    public static void SetFpsCap(int idx)
    {
        FpsCapIndex = Mathf.Clamp(idx, 0, FpsCapValues.Length - 1);
        ApplyFramePacing();
        SaveAllPrefs();
        OnSettingsChanged?.Invoke();
    }

    public static void SetFov(int idx)
    {
        FovIndex = Mathf.Clamp(idx, 0, FovValues.Length - 1);
        ApplyCameraSettings();
        SaveAllPrefs();
        OnSettingsChanged?.Invoke();
    }

    public static void SetShowFpsCounter(bool on)
    {
        ShowFpsCounter = on;
        SaveAllPrefs();
        OnSettingsChanged?.Invoke();
    }

    public static void SetTextureTier(int tier) { TextureTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetModelLodTier(int tier) { ModelLodTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetViewDistanceTier(int tier) { ViewDistanceTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetAnisoTier(int tier) { AnisoTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetWildlifeEnvTier(int tier) { WildlifeEnvTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetShadowTier(int tier) { ShadowTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetAntiAliasingTier(int tier) { AntiAliasingTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetSsaoTier(int tier) { SsaoTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetVfxTier(int tier) { VfxTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetPostFxTier(int tier) { PostFxTier = Mathf.Clamp(tier, 0, 3); MarkCustomAndApply(); }
    public static void SetAdsDof(bool on) { AdsDofEnabled = on; MarkCustomAndApply(); }
    public static void SetFilmGrain(bool on) { FilmGrainEnabled = on; MarkCustomAndApply(); }

    static void MarkCustomAndApply()
    {
        IsCustom = !MatchesPreset(Current);
        if (IsCustom)
        {
            for (int p = 0; p < 4; p++)
                if (MatchesPreset(p)) { Current = p; IsCustom = false; break; }
        }
        ApplyAll(applyDisplay: false, save: true, showToast: false);
    }

    static bool MatchesPreset(int p)
    {
        int expScale = p switch { 0 => 1, 3 => NativeHeight() >= 1440 ? 1 : 5, _ => 3 };       // (as ApplyPresetValues sets it)
        return RenderScaleIndex == expScale
            && TextureTier == p && ModelLodTier == p && ViewDistanceTier == p
            && AnisoTier == p && WildlifeEnvTier == p && ShadowTier == p
            && AntiAliasingTier == p && SsaoTier == p && VfxTier == p
            && PostFxTier == p && AdsDofEnabled == (p >= 2) && FilmGrainEnabled == (p >= 2);
    }

    // ------------------------------------------------------------------ Apply All Subsystems Live
    public static void ApplyAll(bool applyDisplay, bool save, bool showToast)
    {
        if (applyDisplay) ApplyDisplaySettings();
        ApplyFramePacing();
        ApplyPipelineAndShadows();
        ApplyTexturesAndModels();
        ApplyCameraSettings();
        ApplySsaoFeature();
        ApplyPostFxVolumes();
        ApplyVfxAndAtmosphere();

        if (save) SaveAllPrefs();
        if (showToast && inst) inst.labelUntil = Time.unscaledTime + 3f;
        OnSettingsChanged?.Invoke();

        float rs = RenderScaleValues[Mathf.Clamp(RenderScaleIndex, 0, RenderScaleValues.Length - 1)];
        float sd = ShadowDistance;
        int msaa = AntiAliasingTier switch { 0 => 1, 1 => 1, _ => 4 };
        Debug.Log($"[quality-urp] {Name}: res {Screen.width}x{Screen.height}, renderScale {rs:F0}%, texMipLimit {QualitySettings.globalTextureMipmapLimit}, lodBias {QualitySettings.lodBias:F2}, shadows {sd:F0}m (T{ShadowTier}), MSAA {msaa}x, SSAO T{SsaoTier}, VFX T{VfxTier}");
    }

    public static void ApplySavedDisplayAtBoot()
    {
        if (IsProbeOrFixedWindow) return;
        try
        {
            if (PlayerPrefs.GetInt(PrefVerKey, 0) == 1)
            {
                ResolutionIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_res", 4), 0, ResolutionOptions.Length - 1);
                DisplayModeIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_mode", 1), 0, 2);
                ApplyDisplaySettings();
                return;
            }
        }
        catch { }
        Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
    }

    static void ApplyDisplaySettings()
    {
        if (IsProbeOrFixedWindow) return;
        int sysW = Mathf.Max(1280, Display.main.systemWidth);
        int sysH = Mathf.Max(720, Display.main.systemHeight);
        var opt = ResolutionOptions[Mathf.Clamp(ResolutionIndex, 0, ResolutionOptions.Length - 1)];
        int w = opt.w > 0 ? opt.w : sysW;
        int h = opt.h > 0 ? opt.h : sysH;

        var mode = DisplayModeIndex switch
        {
            0 => FullScreenMode.ExclusiveFullScreen,
            2 => FullScreenMode.Windowed,
            _ => FullScreenMode.FullScreenWindow
        };

        // Never exceed physical monitor in Windowed or Borderless mode
        if (mode != FullScreenMode.ExclusiveFullScreen && (w > sysW || h > sysH))
        {
            w = sysW;
            h = sysH;
        }
        Screen.SetResolution(w, h, mode);
    }

    static void ApplyFramePacing()
    {
        if (noVsyncArg) return;
        QualitySettings.vSyncCount = VSyncEnabled != 0 ? 1 : 0;
        int cap = FpsCapValues[Mathf.Clamp(FpsCapIndex, 0, FpsCapValues.Length - 1)];
        Application.targetFrameRate = VSyncEnabled != 0 ? -1 : cap;
    }

    static void ApplyPipelineAndShadows()
    {
        float rs = RenderScaleValues[Mathf.Clamp(RenderScaleIndex, 0, RenderScaleValues.Length - 1)] / 100f;
        // (owner's lighting brief, 15 Dec 2026) the shadows per tier: HD 1024 / 2 cascades / 80 m / soft low, FHD 2048 / 4 / 120 m /
        // medium, 2K 4096 / 4 / 150 m / high, 4K 4096 / 4 / 200 m / high; under 100 % the picture is rebuilt by STP (Unity 6's
        // temporal upscaler) at 2K and 4K, FSR below them or without compute shaders - STP is its own anti-aliasing, so no MSAA
        float shadowDist = ShadowDistance;
        int cascades = ShadowTier switch { 0 => 2, _ => 4 };
        int shadowRes = ShadowTier switch { 0 => 1024, 1 => 2048, _ => 4096 };
        // (STP never runs here: URP disables TAA and STP on a stacked camera - "Disabling TAA and STP because camera is stacked" -
        // so under 100 % the picture is rebuilt by FSR, and MSAA stays on)
        bool stp = false && rs < 0.99f && Current >= 2 && SystemInfo.supportsComputeShaders;
        int msaa = stp ? 1 : AntiAliasingTier switch { 0 => 1, 1 => 1, _ => 4 };

        foreach (var rp in new[] { GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset, QualitySettings.renderPipeline as UniversalRenderPipelineAsset })
        {
            if (!rp || rp.name.Contains("Mobile")) continue;
            rp.renderScale = rs;
            rp.upscalingFilter = stp ? UpscalingFilterSelection.STP : rs < 0.99f ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Auto;
            rp.shadowDistance = shadowDist;
            rp.shadowCascadeCount = cascades;
            rp.mainLightShadowmapResolution = shadowRes;
            rp.msaaSampleCount = msaa;
            rp.maxAdditionalLightsCount = ShadowTier switch { 0 => 1, 1 => 2, 2 => 4, _ => 8 };
        }

        var sun = RenderSettings.sun;
        if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun && sun.shadows != LightShadows.None)
        {
            sun.shadows = LightShadows.Soft;
            var sd = sun.GetComponent<UniversalAdditionalLightData>();
            if (sd) sd.softShadowQuality = ShadowTier switch { 0 => SoftShadowQuality.Low, 1 => SoftShadowQuality.Medium, _ => SoftShadowQuality.High };
        }
    }

    static void ApplyTexturesAndModels()
    {
        // Universal texture resolution scaling across ALL 3D assets (heroes, enemies, weapons, vehicles, buildings, roads, wildlife):
        //   0 (HD):  mipLimit = 2  (1/4 width/height -> huge VRAM & bandwidth savings on low-end GPUs)
        //   1 (FHD): mipLimit = 1  (1/2 width/height -> crisp standard FHD fidelity)
        //   2 (2K):  mipLimit = 0  (full 2K native textures)
        //   3 (4K):  mipLimit = 0  (full 4K/2K native textures + max streaming budget)
        QualitySettings.globalTextureMipmapLimit = TextureTier switch { 0 => 2, 1 => 1, _ => 0 };

        // Anisotropic filtering (crucial for road surfaces, building facades, camo fabrics at grazing angles)
        switch (AnisoTier)
        {
            case 0:
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                Texture.SetGlobalAnisotropicFilteringLimits(1, 1);
                break;
            case 1:
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                Texture.SetGlobalAnisotropicFilteringLimits(2, 4);
                break;
            case 2:
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                Texture.SetGlobalAnisotropicFilteringLimits(4, 8);
                break;
            default:
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                Texture.SetGlobalAnisotropicFilteringLimits(8, 16);
                break;
        }

        // Universal 3D mesh LOD bias, maximum LOD level, and skeletal bone skin weights
        QualitySettings.lodBias = ModelLodTier switch { 0 => 0.55f, 1 => 1.05f, 2 => 1.55f, _ => 2.25f };
        QualitySettings.maximumLODLevel = ModelLodTier == 0 ? 1 : 0;
        QualitySettings.skinWeights = ModelLodTier switch
        {
            0 => SkinWeights.TwoBones,
            1 => SkinWeights.FourBones,
            2 => SkinWeights.FourBones,
            _ => SkinWeights.Unlimited
        };

        // Particle & soft-particle scalability
        QualitySettings.softParticles = VfxTier >= 1;
        QualitySettings.particleRaycastBudget = VfxTier switch { 0 => 16, 1 => 128, 2 => 512, _ => 4096 };
        QualitySettings.realtimeReflectionProbes = ShadowTier >= 2;
    }

    public static void ApplyCameraSettings()
    {
        float propsCull = ViewDistanceTier switch { 0 => 95f, 1 => 150f, 2 => 200f, _ => 300f };
        float marksCull = ViewDistanceTier switch { 0 => 55f, 1 => 85f, 2 => 115f, _ => 175f };
        float facadeCull = ViewDistanceTier switch { 0 => 165f, 1 => 240f, 2 => 300f, _ => 480f };
        float farClip = CameraFarClip;

        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        if (rig) rig.baseFov = CurrentFov;

        foreach (var cam in Camera.allCameras)
        {
            if (!cam) continue;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data)
            {
                data.antialiasing = AntiAliasingTier switch
                {
                    0 => AntialiasingMode.None,
                    1 => AntialiasingMode.FastApproximateAntialiasing,
                    _ => AntialiasingMode.SubpixelMorphologicalAntiAliasing
                };
                data.antialiasingQuality = AntiAliasingTier >= 3 ? AntialiasingQuality.High : AntialiasingQuality.Medium;
                data.renderPostProcessing = true;
                data.dithering = true;      // (the long gradients of the dawn and sunset skies band in 8 bits without it)
            }

            // Apply draw distance scaling only to the main world camera (leave preview/viewmodel cameras alone)
            if (cam == Camera.main || (rig && cam.gameObject == rig.gameObject))
            {
                if (cam.farClipPlane > 100f) cam.farClipPlane = farClip;
                var d = new float[32];
                d[20] = propsCull;   // street props, kerbs, rubble, poles
                d[21] = marksCull;   // flat road/wall cracks & marks
                d[22] = facadeCull;  // building kit facades
                cam.layerCullDistances = d;
                cam.layerCullSpherical = true;
            }
        }
    }

    // the SSAO tier's scale on the occlusion's strength (TimeOfDaySystem sets the strength per time of day and multiplies it by
    // this), and the occlusion set from outside: radius, strength, how much it darkens direct light
    public static float ShadowDistance => ShadowTier switch { 0 => 80f, 1 => 120f, 2 => 150f, _ => 200f };
    public static float SsaoScale => SsaoTier switch { 0 => 0f, 1 => 0.72f, 2 => 1f, _ => 1.08f };
    public static int SsaoVersion { get; private set; }
    public static void SetSsao(float radius, float intensity, float direct)
    {
        if (SsaoTier <= 0) return;
        foreach (var rp in new[] { GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset, QualitySettings.renderPipeline as UniversalRenderPipelineAsset })
        {
            if (!rp || rp.name.Contains("Mobile")) continue;
            try
            {
                var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(rp) as ScriptableRendererData[];
                if (list == null) continue;
                foreach (var data in list)
                {
                    if (!data) continue;
                    foreach (var f in data.rendererFeatures)
                    {
                        if (!f || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                        var sf = f.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance); var s = sf?.GetValue(f); if (s == null) continue;
                        void SetF(string n, float v) { var fi = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); if (fi != null) fi.SetValue(s, v); }
                        SetF("Radius", radius); SetF("Intensity", intensity); SetF("DirectLightingStrength", direct);
                        sf.SetValue(f, s);
                    }
                }
            }
            catch { }
        }
    }

    static void ApplySsaoFeature()
    {
        SsaoVersion++;
        foreach (var rp in new[] { GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset, QualitySettings.renderPipeline as UniversalRenderPipelineAsset })
        {
            if (!rp || rp.name.Contains("Mobile")) continue;
            try
            {
                var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(rp) as ScriptableRendererData[];
                if (list == null) continue;
                foreach (var data in list)
                {
                    if (!data) continue;
                    foreach (var f in data.rendererFeatures)
                    {
                        if (!f || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                        f.SetActive(SsaoTier > 0);
                        if (SsaoTier <= 0) continue;

                        var sf = f.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance);
                        var s = sf?.GetValue(f);
                        if (s == null) continue;
                        void SetF(string n, float v) { var fi = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); if (fi != null) fi.SetValue(s, v); }
                        void SetB(string n, bool v) { var fi = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); if (fi != null) fi.SetValue(s, v); }

                        bool down = SsaoTier == 1;
                        float intensity = SsaoTier switch { 1 => 0.65f, 2 => LookStandard.SsaoIntensity, _ => LookStandard.SsaoIntensity * 1.08f };
                        float falloff = SsaoTier switch { 1 => 65f, 2 => LookStandard.SsaoFalloff, _ => 130f };
                        SetB("Downsample", down);
                        SetF("Radius", LookStandard.SsaoRadius);
                        SetF("Intensity", intensity);
                        SetF("DirectLightingStrength", LookStandard.SsaoDirect);
                        SetF("Falloff", falloff);
                        sf.SetValue(f, s);
                    }
                }
            }
            catch { }
        }
    }

    public static void ApplyPostFxVolumes()
    {
        // Scale lens effects on TimeOfDay's volume without ever altering core lighting/exposure/grading
        var vols = FindObjectsByType<Volume>(FindObjectsSortMode.None);
        foreach (var v in vols)
        {
            if (!v || !v.isGlobal || v.priority != 40 || !v.profile) continue;
            if (v.profile.TryGet<Bloom>(out var bl))
            {
                bl.active = true;
                float mul = PostFxTier switch { 0 => 0f, 1 => 0.65f, 2 => 1.0f, _ => 1.15f };
                bl.intensity.Override(LookStandard.BloomIntensity * mul);
                bl.highQualityFiltering.Override(PostFxTier >= 2);
            }
            // (15 Dec 2026) an effect switched off here let the scene's PostFX asset under it through - its vignette 0.26, grain
            // 0.2 and fringe 0.09, stronger than this volume's: so each stays on and goes to zero instead
            if (v.profile.TryGet<Vignette>(out var vg)) { vg.active = true; vg.intensity.Override(PostFxTier >= 1 ? LookStandard.VignetteIntensity : 0f); }
            if (v.profile.TryGet<FilmGrain>(out var gr)) { gr.active = true; gr.intensity.Override(PostFxTier >= 2 && FilmGrainEnabled ? LookStandard.GrainIntensity : 0f); }
            if (v.profile.TryGet<ChromaticAberration>(out var ca)) { ca.active = true; ca.intensity.Override(0f); }
        }
    }

    static void ApplyVfxAndAtmosphere()
    {
        var atm = FindFirstObjectByType<Atmosphere>();
        if (atm) atm.SetQualityScale(VfxDensityMultiplier);
    }

    // ------------------------------------------------------------------ Persistence
    static void SaveAllPrefs()
    {
        try
        {
            PlayerPrefs.SetInt(PrefVerKey, 1);
            PlayerPrefs.SetInt("benghazi_quality_urp", Current);
            PlayerPrefs.SetInt("bgfx_custom", IsCustom ? 1 : 0);
            PlayerPrefs.SetInt("bgfx_res", ResolutionIndex);
            PlayerPrefs.SetInt("bgfx_mode", DisplayModeIndex);
            PlayerPrefs.SetInt("bgfx_scale", RenderScaleIndex);
            PlayerPrefs.SetInt("bgfx_vsync", VSyncEnabled);
            PlayerPrefs.SetInt("bgfx_fpscap", FpsCapIndex);
            PlayerPrefs.SetInt("bgfx_fov", FovIndex);
            PlayerPrefs.SetInt("bgfx_showfps", ShowFpsCounter ? 1 : 0);
            PlayerPrefs.SetInt("bgfx_tex", TextureTier);
            PlayerPrefs.SetInt("bgfx_lod", ModelLodTier);
            PlayerPrefs.SetInt("bgfx_view", ViewDistanceTier);
            PlayerPrefs.SetInt("bgfx_aniso", AnisoTier);
            PlayerPrefs.SetInt("bgfx_wild", WildlifeEnvTier);
            PlayerPrefs.SetInt("bgfx_shadow", ShadowTier);
            PlayerPrefs.SetInt("bgfx_aa", AntiAliasingTier);
            PlayerPrefs.SetInt("bgfx_ssao", SsaoTier);
            PlayerPrefs.SetInt("bgfx_vfx", VfxTier);
            PlayerPrefs.SetInt("bgfx_post", PostFxTier);
            PlayerPrefs.SetInt("bgfx_dof", AdsDofEnabled ? 1 : 0);
            PlayerPrefs.SetInt("bgfx_grain", FilmGrainEnabled ? 1 : 0);
            PlayerPrefs.Save();
        }
        catch { }
    }

    static void LoadAllPrefs()
    {
        Current = Mathf.Clamp(PlayerPrefs.GetInt("benghazi_quality_urp", DefaultLevel), 0, Levels.Length - 1);
        IsCustom = PlayerPrefs.GetInt("bgfx_custom", 0) != 0;
        ResolutionIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_res", 4), 0, ResolutionOptions.Length - 1);
        DisplayModeIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_mode", 1), 0, 2);
        RenderScaleIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_scale", Current == 0 ? 1 : 3), 0, RenderScaleValues.Length - 1);
        VSyncEnabled = PlayerPrefs.GetInt("bgfx_vsync", 1) != 0 ? 1 : 0;
        FpsCapIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_fpscap", 5), 0, FpsCapValues.Length - 1);
        FovIndex = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_fov", 1), 0, FovValues.Length - 1);
        ShowFpsCounter = PlayerPrefs.GetInt("bgfx_showfps", 0) != 0;
        TextureTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_tex", Current), 0, 3);
        ModelLodTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_lod", Current), 0, 3);
        ViewDistanceTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_view", Current), 0, 3);
        AnisoTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_aniso", Current), 0, 3);
        WildlifeEnvTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_wild", Current), 0, 3);
        ShadowTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_shadow", Current), 0, 3);
        AntiAliasingTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_aa", Current), 0, 3);
        SsaoTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_ssao", Current), 0, 3);
        VfxTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_vfx", Current), 0, 3);
        PostFxTier = Mathf.Clamp(PlayerPrefs.GetInt("bgfx_post", Current), 0, 3);
        AdsDofEnabled = PlayerPrefs.GetInt("bgfx_dof", Current >= 2 ? 1 : 0) != 0;
        FilmGrainEnabled = PlayerPrefs.GetInt("bgfx_grain", Current >= 2 ? 1 : 0) != 0;
    }

    // ------------------------------------------------------------------ Runtime Tick & Live HUD
    void Update()
    {
        var k = Keyboard.current;
        if (k != null && k.f8Key.wasPressedThisFrame && !GameStart.MenuOpen)
            Set((Current + 1) % Levels.Length, label: true, applyResolution: false);

        float dt = Time.unscaledDeltaTime;
        if (dt > 0.0001f && dt < 1f)
            LastFrameMs = Mathf.Lerp(LastFrameMs <= 0f ? dt * 1000f : LastFrameMs, dt * 1000f, 0.08f);

        fpsT += dt;
        fpsN++;
        frames.Add(dt);
        if (fpsT >= 1.0f)
        {
            LastFps = fpsN / fpsT;
            if (fpsLog && fpsT >= 5f)
            {
                frames.Sort();
                int n = Mathf.Max(1, frames.Count / 100);
                float worst = 0;
                for (int j = frames.Count - n; j < frames.Count; j++) worst += frames[j];
                Debug.Log($"[fps-urp] {Name} {Screen.width}x{Screen.height} time {TimeOfDay.Name}: mean {LastFps:F1}, 1% low {n / worst:F1}, frames {fpsN}");
                fpsT = 0; fpsN = 0; frames.Clear();
            }
            else if (!fpsLog)
            {
                fpsT = 0; fpsN = 0; frames.Clear();
            }
        }
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        UiKit.Ensure(Screen.height);

        // Live FPS & Resolution telemetry pill (optional user toggle)
        if (ShowFpsCounter && LastFps > 0.5f)
        {
            float bw = Mathf.Clamp(Screen.width * 0.19f, 210f, 285f), bh = Screen.height * 0.036f;
            float bx = Loc.IsArabic ? Screen.height * 0.016f : Screen.width - bw - Screen.height * 0.016f;
            var pr = new Rect(bx, Screen.height * 0.014f, bw, bh);
            string tierTag = IsCustom ? "CUSTOM" : Current switch { 0 => "HD", 1 => "FHD", 2 => "2K", _ => "4K" };
            string txt = $"{LastFps:F0} FPS  ·  {LastFrameMs:F1} ms  ·  {tierTag} {Screen.width}x{Screen.height}";
            Color c = LastFps >= 55f ? new Color(0.55f, 0.92f, 0.58f) : LastFps >= 35f ? UiKit.Gold : new Color(0.95f, 0.42f, 0.36f);
            UiKit.DrawGlassPanel(pr, new Color(0.02f, 0.03f, 0.04f, 0.78f), new Color(c.r, c.g, c.b, 0.55f));
            UiKit.LabelShadow(pr, txt, UiKit.StMicroCenter, c);
        }

        // F8 / Preset toast
        if (GameStart.MenuOpen || Time.unscaledTime > labelUntil) return;
        float a = Mathf.Clamp01((labelUntil - Time.unscaledTime) * 1.4f);
        string qLabel = IsCustom ? Loc.T("مخصّص", "CUSTOM") : Loc.QualityName(Current);
        string s = UiKit.ShapeIfArabic(Loc.T($"الجودة البصرية  ·  {qLabel}", $"GRAPHICS  ·  {qLabel}"));
        float tw = Mathf.Clamp(Screen.width * 0.28f, 260f, 390f), th = Screen.height * 0.046f;
        var r = new Rect((Screen.width - tw) * 0.5f, Screen.height * 0.165f, tw, th);
        var keep = GUI.color;
        UiKit.DrawGlassPanel(r, new Color(0.03f, 0.042f, 0.056f, 0.84f * a), new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.65f * a));
        UiKit.LabelShadow(r, s, UiKit.StHudCenter, new Color(UiKit.TextMain.r, UiKit.TextMain.g, UiKit.TextMain.b, a));
        GUI.color = keep;
    }
}
