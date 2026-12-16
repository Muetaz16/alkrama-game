using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The hour the fight happens at: dawn, noon, afternoon, sunset, midnight.
//   T            next time of day (it changes over a couple of seconds)
//   -time <name> start at dawn | noon | afternoon | sunset | night
//   F11          full screen <-> window
// Each time has its own photographed sky (Resources/Sky, made by the editor's SkySet from Poly Haven HDRIs)
// and sets the sun or the moon to where it stands in that photograph, with its colour and strength, the
// sky light, the haze, and the exposure and tint of the picture. Changing time dims the sky, swaps it and
// brings it back up. Without the sky set it falls back to tinting the scene's one sky. Starts itself; nothing in the scene refers to it.
// The game also opens full screen at the monitor's own resolution unless a -screen-... option says otherwise.
public class TimeOfDay : MonoBehaviour
{
    public struct Preset
    {
        public string name, clock; public float elevation, bearing;          // sun above the horizon (degrees), bearing added to the scene's own
        public Color sun; public float sunPower, shadow;
        public Color sky; public float skyExposure, skyLight;
        public Color haze; public float hazeDensity;
        public float exposure, saturation; public Color filter;
    }
    public static readonly Preset[] Presets =
    {
        new Preset { name = "DAWN", clock = "06:12", elevation = 7, bearing = 180, sun = new Color(1f, 0.74f, 0.58f), sunPower = 0.75f, shadow = 0.8f,
            sky = new Color(0.5f, 0.47f, 0.56f), skyExposure = 0.55f, skyLight = 0.75f, haze = new Color(0.6f, 0.58f, 0.66f), hazeDensity = 0.0046f, exposure = 0.3f, saturation = -12, filter = new Color(0.96f, 0.96f, 1f) },
        new Preset { name = "NOON", clock = "12:42", elevation = 70, bearing = 90, sun = new Color(1f, 0.975f, 0.93f), sunPower = 1.5f, shadow = 0.93f,
            sky = new Color(0.5f, 0.5f, 0.5f), skyExposure = 0.82f, skyLight = 1.0f, haze = new Color(0.7f, 0.73f, 0.8f), hazeDensity = 0.0028f, exposure = 0.05f, saturation = -4, filter = Color.white },
        new Preset { name = "AFTERNOON", clock = "16:00", elevation = 34, bearing = 0, sun = new Color(1f, 0.91f, 0.78f), sunPower = 1.35f, shadow = 0.92f,
            sky = new Color(0.53f, 0.5f, 0.46f), skyExposure = 0.85f, skyLight = 0.95f, haze = new Color(0.73f, 0.7f, 0.66f), hazeDensity = 0.0032f, exposure = 0.15f, saturation = -6, filter = new Color(1f, 0.99f, 0.97f) },
        new Preset { name = "SUNSET", clock = "18:50", elevation = 5, bearing = 0, sun = new Color(1f, 0.52f, 0.26f), sunPower = 1.0f, shadow = 0.82f,
            sky = new Color(0.6f, 0.43f, 0.33f), skyExposure = 0.72f, skyLight = 1.0f, haze = new Color(0.66f, 0.43f, 0.31f), hazeDensity = 0.0028f, exposure = 0.28f, saturation = 6, filter = new Color(1f, 0.9f, 0.8f) },
        new Preset { name = "MIDNIGHT", clock = "04:30", elevation = 42, bearing = 130, sun = new Color(0.56f, 0.66f, 0.92f), sunPower = 0.6f, shadow = 0.75f,
            sky = new Color(0.07f, 0.09f, 0.16f), skyExposure = 0.6f, skyLight = 3.0f, haze = new Color(0.045f, 0.06f, 0.1f), hazeDensity = 0.0026f, exposure = 1.5f, saturation = -18, filter = new Color(0.8f, 0.88f, 1f) },
        // (owner, 16 Dec 2026: every stage begins at dawn, then sunrise, then the rest) first light, half an hour before the sun: the
        // last in the list so that 0-4 stay what every script and probe knows them as; the day's own order is Order below
        new Preset { name = "FAJR", clock = "05:30", elevation = 9, bearing = 180, sun = new Color(0.86f, 0.74f, 0.74f), sunPower = 0.34f, shadow = 0.4f,
            sky = new Color(0.3f, 0.34f, 0.46f), skyExposure = 0.4f, skyLight = 0.9f, haze = new Color(0.36f, 0.38f, 0.47f), hazeDensity = 0.0042f, exposure = 0.5f, saturation = -14, filter = new Color(0.93f, 0.95f, 1f) },
    };

    public const int Fajr = 5, Sunrise = 0;
    /// <summary>The times of day as the day runs: dawn, sunrise, noon, afternoon, sunset, the night before dawn (the menu's row and the T key).</summary>
    public static readonly int[] Order = { Fajr, 0, 1, 2, 3, 4 };
    public static int Next(int i) => Order[(System.Array.IndexOf(Order, i) + 1) % Order.Length];
    public static int Current { get; private set; } = 2;
    public static string Name => Presets[Current].name;

    // The depth pass (contrast, haze, the blacks, the light off the ground), per time of day in the order above.
    // Seen before it: noon flat and grey-blue (everything one brightness, the far city washed out), dawn fogged in at
    // 150 m, the sunset foreground near black, a man in dark kit in the shade a silhouette against the sunlit paving.
    //   contrast  the scene's grade has 7 for all times: more where the light is hard, less at night
    //   haze      less of it near the eye, so the street keeps its colour and the far city still recedes
    //   lift      the blacks lifted where the sun is low, so a shaded man and the ground stay readable
    //   bounce    the warm light thrown up off the sand, a little stronger: undersides, faces, the shaded side of kit
    // "-oldlook" on the command line keeps the old values (the test's before/after in one build).
    public static readonly bool OldLook = System.Environment.CommandLine.Contains("-oldlook");
    static readonly float[] Contrast = { 12f, 16f, 14f, 11f, 6f, 8f }, HazeScale = { 0.72f, 0.76f, 0.8f, 0.86f, 1f, 0.8f }, Lift = { 0.038f, 0.03f, 0.03f, 0.04f, 0.03f, 0.036f };
    // Second pass, the low sun. Lifting the blacks further only turned the sunset's shade milky; what the eye sees
    // there is light that is really in the air: the glowing sky and the warm ground throwing light back into the
    // shade. So the fill comes as LIGHT, not as a grade:
    //   lowFill  the warm up-light off the ground, kept on when the sun is on the horizon (it scaled with the sun's
    //            height and went to almost nothing - 0.09 at sunset)
    //   ambient  the sky's light a little stronger at dawn and sunset (the whole sky glows then)
    //   sun      the sunset sun a little stronger: it is what draws the warm rim along every edge facing it
    static readonly float[] LowFill = { 0.18f, 0f, 0f, 0.34f, 0f, 0.05f }, AmbientScale = { 1.12f, 1f, 1f, 1.3f, 1f, 1.1f }, SunScale = { 1f, 1f, 1f, 1.15f, 1f, 1f };
    const float BounceShare = 0.27f, OldBounceShare = 0.2f;
    static TimeOfDay inst;
    static int pendingStart = -1;

    Light sun; float baseBearing; Material sky; Volume volume; ColorAdjustments grade; ReflectionProbe probe;
    Preset from, now, to; float blend = 1, labelUntil, lastEnv; GUIStyle style;
    readonly Material[] skies = new Material[6]; readonly Vector3[] lightDir = new Vector3[6]; readonly bool[] hasDir = new bool[6];
    Vector3 dirFrom, dirTo; int skyShown = -1;
    // how bright each photographed sky is shown (the night one is a real night: it needs lifting to be seen at all)
    static readonly float[] RealSkyExposure = { 0.8f, 0.85f, 0.9f, 0.46f, 0.2f, 0.34f };   // the "night" photograph is a moonlit one, far brighter than the game's night: taken well down

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void FullScreen()
    {
        if (GraphicsQuality.IsProbeOrFixedWindow) return;
        GraphicsQuality.ApplySavedDisplayAtBoot();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        if (inst || !FindFirstObjectByType<PlayerController>()) return;
        inst = new GameObject("Time of day").AddComponent<TimeOfDay>();
    }

    void Start()
    {
        sun = RenderSettings.sun;
        if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (l.type == LightType.Directional) { sun = l; break; }
        if (!sun) { enabled = false; return; }
        var f = sun.transform.forward; baseBearing = Mathf.Atan2(-f.x, -f.z) * Mathf.Rad2Deg;      // where the scene's own sun stands
        if (RenderSettings.skybox) { sky = new Material(RenderSettings.skybox); RenderSettings.skybox = sky; }
        probe = FindFirstObjectByType<ReflectionProbe>();
        var vg = new GameObject("Time volume"); vg.transform.SetParent(transform, false);
        volume = vg.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 40;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); grade = prof.Add<ColorAdjustments>(true);
        grade.postExposure.overrideState = true; grade.saturation.overrideState = true; grade.colorFilter.overrideState = true;
        if (!OldLook) { grade.contrast.overrideState = true; lgg = prof.Add<LiftGammaGain>(true); lgg.lift.overrideState = true; }
        if (!OldLook && !LookStandard.Before) Lens(prof);
        volume.profile = prof;
        GraphicsQuality.ApplyPostFxVolumes();

        // the photographed skies, and where the light is in each
        var info = Resources.Load<TextAsset>("Sky/sky_info");
        for (int i = 0; i < Presets.Length; i++) { var m = Resources.Load<Material>("Sky/Sky_" + Presets[i == Fajr ? 0 : i].name); if (m) skies[i] = new Material(m); }
        if (info)
            foreach (var line in info.text.Split('\n'))
            {
                var c = line.Trim().Split(';'); if (c.Length < 4) continue;
                int k = Find(c[0]); if (k < 0) continue;
                float P(string v) => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
                var d = new Vector3(P(c[1]), P(c[2]), P(c[3]));
                if (d.y < 0.1f) { d.y = 0.1f; d.Normalize(); }                 // never from below the roofs: shadows would cover everything
                lightDir[k] = d.normalized; hasDir[k] = true;
            }
        int start = pendingStart >= 0 ? pendingStart : GraphicsQuality.IsProbeOrFixedWindow ? 2 : HeroRoster.StartTimeOfDay;      // (the stage behind the menu is at the hour it will begin at; the probes keep the afternoon they compare with)
        pendingStart = -1;
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-time") { int k = Find(a[i + 1]); if (k >= 0) start = k; }
        Current = start; now = to = from = Presets[start]; dirFrom = dirTo = Dir(start); ShowSky(start); Apply(now); Environment();
        NvgSetup(); MistSetup(); MistJump();
        if (NvgArg) SetNvg(true);
        // THE CLOCK (owner's lighting brief, 15 Dec 2026): the profiles, the continuous day, the air, the grade and the gun's
        // light (Assets/Scripts/Lighting). From here on this script keeps the sky's light off the ground, the mist, the eye and
        // the night vision, and every other script's way in (Set, Current, Name); the values come from TimeOfDaySystem.
        // "-oldtod" leaves it out: the five discrete presets as they were.
        if (!OldLook && !TimeOfDaySystem.Off) { CinematicVolumeController.Ensure(transform); system = TimeOfDaySystem.Create(this, sun, start); }
    }
    TimeOfDaySystem system;
    bool driven; int dA, dB; float dT, evRoom = 99f;
    float dNight;
    /// <summary>How far into the night the clock is (0 by day, 1 at night), for unlit things that must darken with the light.</summary>
    public static float NightWeight => inst && inst.driven ? inst.dNight : NightShare[Current];
    // how much of the night each time still has: at dawn the street lamps and the windows are burning yet, half as strong against the sky
    static readonly float[] NightShare = { 0f, 0f, 0f, 0f, 1f, 0.55f };
    /// <summary>TimeOfDaySystem, every frame: which two times of day the clock is between and what they make of the light.</summary>
    public void Driven(int a, int b, float t, float postExposure, Color sunCol, float sunPower, Vector3 toSun, float mistAt, float groundAlbedo, float evMin, float evNow, bool now)
    {
        // (16 Dec 2026) the scene's one reflection probe covers the whole stage and was photographed once, at the session's first
        // hour: a midnight reached from the afternoon kept the afternoon's light on every shaded surface (the paving #BDB7B4, lit by
        // nothing, against #565858 in a game begun at midnight). The sky's own reflection follows the clock now (TimeOfDaySystem.DrawEnv)
        // and the street's probes with it (ReflectionProbeRig): this one is put out. "-oldenv" keeps it.
        if (probe && probe.enabled && !TimeOfDaySystem.OldEnv) probe.enabled = false;
        driven = true; dA = a; dB = b; dT = t;
        int was = Current; Current = t < 0.5f ? a : b; fromIndex = a; blend = 1f;
        if (Current != was && Current != Night) SetNvg(false);
        baseExposure = postExposure; evRoom = Mathf.Max(0f, evNow - evMin);
        BounceDriven(sunCol, sunPower, toSun, groundAlbedo);
        if (mist) { mistLevel = mistAt; var em = mist.emission; em.rateOverTime = mistLevel * MistMax / MistLife; if (now) MistJump(true); }
        float nightW = Mathf.Lerp(NightShare[a], NightShare[b], t);
        dNight = nightW; MistTint(nightW); Shader.SetGlobalFloat("_SmokeRimCut", 0.85f * nightW);
        NightSky(nightW);
    }

    static int Find(string s)
    {
        s = s.ToLowerInvariant(); if (s == "night") s = "midnight"; if (s == "sunrise") s = "dawn"; if (s == "firstlight") s = "fajr";      // ("dawn" stays the sunrise light the probes have always asked for by that name)
        for (int i = 0; i < Presets.Length; i++) if (Presets[i].name.ToLowerInvariant() == s) return i;
        return -1;
    }

    /// <summary>Go to a time of day (0 sunrise, 1 noon, 2 afternoon, 3 sunset, 4 night, 5 dawn).</summary>
    public static void Set(int index, bool instant = false)
    {
        index = ((index % Presets.Length) + Presets.Length) % Presets.Length;
        if (!inst || !inst.enabled || !inst.sun || !inst.grade)
        {
            pendingStart = index;
            Current = index;
            return;
        }
        if (inst.system && inst.system.enabled) { inst.system.GoTo(index, instant); inst.labelUntil = Time.time + 3f; if (index != Night) SetNvg(false); return; }
        inst.dirFrom = inst.CurrentDir(); inst.dirTo = inst.Dir(index);
        inst.fromIndex = Current; Current = index; inst.from = inst.now; inst.to = Presets[index]; inst.blend = instant ? 1 : 0; inst.labelUntil = Time.time + 3f;
        if (instant) { inst.now = inst.to; inst.ShowSky(index); inst.Apply(inst.now); inst.Environment(); inst.MistJump(); }
        if (index != Night) SetNvg(false);
    }

    void Update()
    {
        var k = Keyboard.current;
        if (k != null && k.f11Key.wasPressedThisFrame)
        {
            if (Screen.fullScreen) Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            else Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
        }
        var wc = FindPlayerWeapon();
        if (k != null && k.tKey.wasPressedThisFrame && !GameStart.MenuOpen && !(wc && wc.externalInput)) Set(Next(Current));
        if (k != null && k.nKey.wasPressedThisFrame && !GameStart.MenuOpen && !(wc && wc.externalInput)) SetNvg(!Nvg);
        MistUpdate();
        if (driven) { Eye(); return; }
        if (blend < 1)
        {
            blend = Mathf.Min(1, blend + Time.deltaTime / 2.5f);
            if (blend >= 0.5f && skyShown != Current) ShowSky(Current);
            now = Mix(from, to, Mathf.SmoothStep(0, 1, blend)); Apply(now);
            if (Time.time - lastEnv > 0.25f || blend >= 1) Environment();
        }
        Eye();
    }
    WeaponController weapon;
    WeaponController FindPlayerWeapon() { if (!weapon) weapon = FindFirstObjectByType<WeaponController>(); return weapon; }

    LiftGammaGain lgg; int fromIndex = -1;
    // THE LENS, FROM THE ONE LOOK (LookStandard): the bloom, the vignette, the grain and the fringe on this volume, over the
    // scene's Post FX asset - it had a coarse grain (Medium 0.2) that speckled every face, twice the fringe a lens has,
    // and bloom from anything a little bright. The split toning too: shade a touch cool, light a touch warm.
    SplitToning split;
    void Lens(VolumeProfile prof)
    {
        var bl = prof.Add<Bloom>(true); bl.threshold.Override(LookStandard.BloomThreshold); bl.intensity.Override(LookStandard.BloomIntensity);
        bl.scatter.Override(LookStandard.BloomScatter); bl.dirtIntensity.Override(LookStandard.BloomDirt);
        var vg = prof.Add<Vignette>(true); vg.intensity.Override(LookStandard.VignetteIntensity); vg.smoothness.Override(LookStandard.VignetteSmoothness);
        var gr = prof.Add<FilmGrain>(true); gr.type.Override(LookStandard.Grain); gr.intensity.Override(LookStandard.GrainIntensity); gr.response.Override(LookStandard.GrainResponse);
        var ca = prof.Add<ChromaticAberration>(true); ca.intensity.Override(LookStandard.ChromaticAberration);
        split = prof.Add<SplitToning>(true); split.shadows.overrideState = true; split.highlights.overrideState = true; split.balance.Override(0f);
    }
    Color ColourMix(System.Func<int, Color> v) => driven ? Color.Lerp(v(dA), v(dB), dT) : Color.Lerp(v(fromIndex < 0 ? Current : Mathf.Clamp(fromIndex, 0, Presets.Length - 1)), v(Current), blend >= 1 ? 1 : Mathf.SmoothStep(0, 1, blend));
    static bool NewLook => !OldLook && !LookStandard.Before;
    // a depth-pass value for what is on screen now: blended the way the presets are while the time changes
    float DepthMix(float[] v) => driven ? Mathf.Lerp(v[dA], v[dB], dT) : Mathf.Lerp(v[(fromIndex < 0 ? Current : Mathf.Clamp(fromIndex, 0, v.Length - 1))], v[Current], blend >= 1 ? 1 : Mathf.SmoothStep(0, 1, blend));
    static Preset Mix(Preset a, Preset b, float t) => new Preset
    {
        name = b.name, clock = b.clock, elevation = Mathf.Lerp(a.elevation, b.elevation, t), bearing = Mathf.LerpAngle(a.bearing, b.bearing, t),
        sun = Color.Lerp(a.sun, b.sun, t), sunPower = Mathf.Lerp(a.sunPower, b.sunPower, t), shadow = Mathf.Lerp(a.shadow, b.shadow, t),
        sky = Color.Lerp(a.sky, b.sky, t), skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t), skyLight = Mathf.Lerp(a.skyLight, b.skyLight, t),
        haze = Color.Lerp(a.haze, b.haze, t), hazeDensity = Mathf.Lerp(a.hazeDensity, b.hazeDensity, t),
        exposure = Mathf.Lerp(a.exposure, b.exposure, t), saturation = Mathf.Lerp(a.saturation, b.saturation, t), filter = Color.Lerp(a.filter, b.filter, t)
    };

    // where the light comes from at a time of day: where it is in that time's photograph, or the preset's angles
    Vector3 Dir(int i)
    {
        if (hasDir[i] && skies[i] && i != 0 && i != Fajr) return lightDir[i];        // the dawn sky is mist with no sun in it: its brightest patch is overhead, so dawn keeps its own low sun
        float e = Presets[i].elevation * Mathf.Deg2Rad, b = (baseBearing + Presets[i].bearing) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(b) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(b) * Mathf.Cos(e));
    }
    Vector3 CurrentDir() => sun ? -sun.transform.forward : Vector3.up;
    void ShowSky(int i)
    {
        skyShown = i;
        if (skies[i]) { sky = skies[i]; RenderSettings.skybox = sky; }
    }

    void Apply(Preset p)
    {
        var toSun = Vector3.Slerp(dirFrom, dirTo, Mathf.SmoothStep(0, 1, blend)).normalized;
        sun.transform.rotation = Quaternion.LookRotation(-toSun);
        sun.color = p.sun; sun.intensity = p.sunPower; sun.shadowStrength = p.shadow;
        bool real = skyShown >= 0 && skies[skyShown];
        float dip = blend < 1 ? Mathf.Lerp(0.12f, 1f, Mathf.Abs(2 * blend - 1)) : 1f;        // down, swap, up
        if (sky)
        {
            if (sky.HasProperty("_Tint")) sky.SetColor("_Tint", real ? new Color(0.5f, 0.5f, 0.5f) : p.sky);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", (real ? RealSkyExposure[skyShown] : p.skyExposure) * dip);
        }
        if (!OldLook) sun.intensity = p.sunPower * DepthMix(SunScale);
        // the sun's colour from its temperature (LookStandard), blended the way the presets are
        if (NewLook) sun.color = ColourMix(LookStandard.SunColour);
        RenderSettings.ambientIntensity = p.skyLight * (OldLook ? 1f : DepthMix(AmbientScale)) * (NewLook ? DepthMix(LookStandard.AmbientLift) : 1f); RenderSettings.reflectionIntensity = Mathf.Clamp01(p.skyLight);
        RenderSettings.fogColor = p.haze; RenderSettings.fogDensity = p.hazeDensity * 1.25f * (OldLook ? 1f : DepthMix(HazeScale));
        if (!OldLook)
        {
            grade.contrast.value = DepthMix(NewLook ? LookStandard.Contrast : Contrast);
            if (split) { split.shadows.value = ColourMix(k => LookStandard.SplitShadows[k]); split.highlights.value = ColourMix(k => LookStandard.SplitHighlights[k]); }
            if (lgg) lgg.lift.value = new Vector4(0.98f, 1f, 1.03f, DepthMix(Lift));         // the scene's own tint of the blacks, a little higher
        }
        // documentary look: every time of day a little under, drained of colour, with more dust in the air
        baseExposure = p.exposure - 0.03f;
        grade.postExposure.value = baseExposure + eye; grade.saturation.value = NewLook ? DepthMix(LookStandard.Saturation) : p.saturation - 10f; grade.colorFilter.value = p.filter;
        Bounce(p, toSun);
    }

    // ---------- the eye ----------
    // A camera, like an eye, sets itself for what it is looking at. Out in the street the picture is exposed for
    // the sunlit ground; step into a doorway and for a second the room is black, then it opens up and the street
    // outside burns out white; come back out and you are dazzled before it settles. That is most of what makes a
    // picture look photographed instead of drawn, and URP has none of it: this works out how much sky the camera
    // can see (a fan of rays from the lens, a few each frame) and moves the exposure to suit - quickly towards
    // bright, slowly towards dark.
    float baseExposure, eye, eyeWant; int eyeRay; readonly float[] eyeOpen = new float[EyeRays]; Transform eyeCam;
    const int EyeRays = 20;
    void Eye()
    {
        if (!eyeCam) { var c = Camera.main; if (!c) return; eyeCam = c.transform; for (int i = 0; i < EyeRays; i++) eyeOpen[i] = 1; }
        for (int n = 0; n < 4; n++)
        {
            int i = eyeRay = (eyeRay + 1) % EyeRays;
            // the upper half of the view and overhead: a golden-angle spiral, biased up
            float f = (i + 0.5f) / EyeRays, el = Mathf.Lerp(8f, 85f, f) * Mathf.Deg2Rad, az = i * 2.39996f;
            var flat = eyeCam.forward; flat.y = 0; if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward; flat.Normalize();
            var side = Vector3.Cross(Vector3.up, flat);
            // more of the rays ahead than behind
            float a = Mathf.Sin(az) * 2.2f; var dir = (flat * Mathf.Cos(a) + side * Mathf.Sin(a)) * Mathf.Cos(el) + Vector3.up * Mathf.Sin(el);
            eyeOpen[i] = Physics.Raycast(eyeCam.position, dir, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? 0 : 1;
        }
        float open = 0; foreach (var o in eyeOpen) open += o; open /= EyeRays;
        // in the open: nothing. Under a roof with the street in view: about a stop. Shut in: nearly two.
        eyeWant = Mathf.Lerp(2.5f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.45f, open)));
        // (cinematic plan, stage 2, 16 Dec 2026) A street with the bounced light baked is darker in its shade, as it should be: there the
        // eye goes on opening up to three quarters of the sky in view. Not elsewhere - the rest of the city's shade was never taken down
        OpenNow = open; eyeWant += StreetStops * Baked(eyeCam.position) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.8f, open)));
        float rate = eyeWant < eye ? 2.6f : 0.75f;                 // stops per second: fast to the light, slow to the dark
        if (driven)
        {
            // (owner's lighting brief, 15 Dec 2026: the camera settles in 0.4 s going into the light, 0.8 s going into the dark -
            //  time constants, so a big change starts fast and eases in - and never opens past the profile's EV minimum)
            eyeWant = Mathf.Min(eyeWant, evRoom);
            eye = Mathf.Lerp(eye, eyeWant, 1f - Mathf.Exp(-Time.deltaTime / (eyeWant < eye ? 0.4f : 0.8f)));
        }
        else eye = Mathf.MoveTowards(eye, eyeWant, rate * Time.deltaTime);
        if (grade) grade.postExposure.value = baseExposure + eye;
        if (nvgGrade) nvgGrade.postExposure.value = baseExposure + eye + NvgGain;
    }
    // (16 Dec 2026, the night street) At night the sky is the street's light, and the baked probes rightly take away the sky a narrow
    // street cannot see: its shade went black (12 % of the picture crushed, against 9 % with no probes). The probes' sky light is lifted
    // at night only ("-nightsky 1" to see it as baked): the moon's direct light and everything outside the baked street are untouched.
    public static float NightSkyLift = Arg("-nightsky", 2.6f);
    UnityEngine.Rendering.ProbeVolumesOptions nightSkyOpts;
    void NightSky(float night)
    {
        if (nightSkyOpts == null)
        {
            var go = new GameObject("Night sky in the baked street"); go.transform.SetParent(transform, false); var v = go.AddComponent<Volume>(); v.isGlobal = true; v.priority = 50;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); nightSkyOpts = prof.Add<UnityEngine.Rendering.ProbeVolumesOptions>(); v.sharedProfile = prof;
        }
        nightSkyOpts.skyOcclusionIntensityMultiplier.overrideState = true; nightSkyOpts.skyOcclusionIntensityMultiplier.value = Mathf.Lerp(1f, NightSkyLift, night);
    }
    /// <summary>Stops the eye opens by in the shade of a street whose bounced light is baked ("-streeteye 0.6" to try another).</summary>
    public static float StreetStops = Arg("-streeteye", 0.9f);
    public static float OpenNow { get; private set; }
    static float Arg(string key, float v) { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, key); return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x : v; }
    ProbeVolume[] baked; ProbeVolumePerSceneData bakedData;
    // how far inside a baked volume a place is: 0 outside, 1 from 5 m in, so the eye does not jump at its edge
    float Baked(Vector3 at)
    {
        if (baked == null) { baked = FindObjectsByType<ProbeVolume>(FindObjectsSortMode.None); bakedData = FindFirstObjectByType<ProbeVolumePerSceneData>(); }
        if (baked.Length == 0 || !bakedData || !bakedData.isActiveAndEnabled) return 0f;
        if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset rp) || rp.lightProbeSystem != LightProbeSystem.ProbeVolumes) return 0f;      // (the low qualities do not draw the probes)
        float best = 0f;
        foreach (var v in baked)
        {
            if (!v) continue; var l = Quaternion.Inverse(v.transform.rotation) * (at - v.transform.position); var e = v.size * 0.5f;
            best = Mathf.Max(best, Mathf.Min(e.x - Mathf.Abs(l.x), Mathf.Min(e.y - Mathf.Abs(l.y), e.z - Mathf.Abs(l.z))));
        }
        return Mathf.SmoothStep(0f, 1f, best / 5f);
    }
    public static float EyeStops => inst ? inst.eye : 0;

    // ---------- light off the ground ----------
    // The sun on pale sand and dusty asphalt throws a great deal of warm light back up: it is why the undersides
    // of balconies, the shaded side of a car and a man's face under a helmet are not black at noon. One weak
    // light pointing up, the colour of the sun on the ground, without shadows.
    Light bounce;
    void Bounce(Preset p, Vector3 toSun)
    {
        if (!bounce)
        {
            var go = new GameObject("Ground bounce"); go.transform.SetParent(transform, false);
            bounce = go.AddComponent<Light>(); bounce.type = LightType.Directional; bounce.shadows = LightShadows.None;
            bounce.transform.rotation = Quaternion.LookRotation(Vector3.up);
        }
        float high = Mathf.Clamp01(toSun.y);                         // nothing to bounce when the sun is on the horizon
        bounce.color = p.sun * new Color(0.95f, 0.8f, 0.62f);
        bounce.intensity = p.sunPower * (OldLook ? OldBounceShare : BounceShare) * Mathf.Sqrt(high);
        if (!OldLook) bounce.intensity = Mathf.Max(bounce.intensity, DepthMix(LowFill));      // the low sun's warm fill
        bounce.enabled = bounce.intensity > 0.01f;
    }

    // the same light off the ground, from the clock's sun: the ground's albedo x the sun on it (0.27 was the owner's share at
    // the sand's 0.3), and the low sun's warm fill as he set it
    void BounceDriven(Color sunCol, float sunPower, Vector3 toSun, float albedo)
    {
        if (!bounce) Bounce(now, toSun);
        float high = Mathf.Clamp01(toSun.y);
        bounce.color = sunCol * new Color(0.95f, 0.8f, 0.62f);
        bounce.intensity = Rp.Over(Mathf.Max(sunPower * albedo * 0.9f * Mathf.Sqrt(high), DepthMix(LowFill)));
        bounce.enabled = bounce.intensity > 0.01f;
    }

    // ---------- night vision ----------
    // N at midnight (or "-nvg" on the command line): the picture through a Gen-3 tube. The light is gathered up (a gain
    // of stops on top of the night's own exposure and the eye), the colour goes to the tube's green phosphor (a channel
    // mix from the brightness, so nothing of the scene's own colour is left), the grain of the tube, its round field and
    // its bloom on every lamp and fire. Its own volume over the time-of-day one (priority 41, which the quality menu's lens
    // scaling - priority 40 - leaves alone). Only at night: going to another time of day takes it off.
    public const int Night = 4;
    const float NvgGain = 1.0f;          // (1.6 first: the night's smoke columns burnt out to a bright green bank over the sea)
    public static bool Nvg { get; private set; }
    static readonly bool NvgArg = System.Environment.CommandLine.Contains("-nvg");
    Volume nvgVol; ColorAdjustments nvgGrade;
    void NvgSetup()
    {
        var vg = new GameObject("Night vision volume"); vg.transform.SetParent(transform, false);
        nvgVol = vg.AddComponent<Volume>(); nvgVol.isGlobal = true; nvgVol.priority = 41; nvgVol.weight = 0f; nvgVol.enabled = false;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>();
        nvgGrade = prof.Add<ColorAdjustments>(true);
        nvgGrade.postExposure.Override(0f); nvgGrade.contrast.Override(16f); nvgGrade.saturation.Override(0f); nvgGrade.colorFilter.Override(Color.white);
        var mix = prof.Add<ChannelMixer>(true);         // every channel from the brightness (0.30 R + 0.59 G + 0.11 B), weighted to the phosphor
        mix.redOutRedIn.Override(9f); mix.redOutGreenIn.Override(18f); mix.redOutBlueIn.Override(3f);
        mix.greenOutRedIn.Override(30f); mix.greenOutGreenIn.Override(59f); mix.greenOutBlueIn.Override(11f);
        mix.blueOutRedIn.Override(12f); mix.blueOutGreenIn.Override(24f); mix.blueOutBlueIn.Override(4f);
        var sp = prof.Add<SplitToning>(true); sp.shadows.Override(Color.grey); sp.highlights.Override(Color.grey);
        var lg = prof.Add<LiftGammaGain>(true); lg.lift.Override(new Vector4(1f, 1f, 1f, 0.02f));
        var vi = prof.Add<Vignette>(true); vi.intensity.Override(0.42f); vi.smoothness.Override(0.6f); vi.rounded.Override(true); vi.color.Override(Color.black);
        var gr = prof.Add<FilmGrain>(true); gr.type.Override(FilmGrainLookup.Medium3); gr.intensity.Override(0.45f); gr.response.Override(0.35f);
        var bl = prof.Add<Bloom>(true); bl.threshold.Override(0.85f); bl.intensity.Override(0.55f); bl.scatter.Override(0.55f);
        nvgVol.profile = prof;
    }
    public static void SetNvg(bool on)
    {
        if (on && Current != Night) on = false;
        Nvg = on;
        if (!inst || !inst.nvgVol) return;
        inst.nvgVol.weight = on ? 1f : 0f; inst.nvgVol.enabled = on; inst.labelUntil = Time.time + 2f;
    }

    // ---------- ground mist ----------
    // The air at the sea's edge at dawn: a low, slow mist lying along the corniche and between the buildings, gone by
    // the time the sun is up, a little of it back at dusk and at night. The haze of RenderSettings is one density from
    // the eye to the horizon; this lies on the ground. A ring of large soft puffs (the lit smoke of VolumetricFx, so the
    // low sun gilds them and the moon greys them; soft where they meet the ground and walls) from 10 to 50 m round the
    // camera, never on the lens. At most 40 of them; none at noon and in the afternoon. "-nomist" leaves it out.
    static readonly float[] MistAt = { 1f, 0f, 0f, 0.3f, 0.15f, 0.3f };     // (night 0.4 first: through the tube's gain it burnt out to a white-green cloud over the sea)
    public static readonly bool NoMist = System.Environment.CommandLine.Contains("-nomist");
    const int MistMax = 40; const float MistLife = 20f;
    ParticleSystem mist; float mistLevel, mistGroundAt; Vector3 mistGround; Material mistMat;
    // (graphics roadmap, 16 Dec 2026) at night the pale mist took the night's lifted sky light (x3) and its +1.5 EV and burnt out
    // to a white band along the horizon: at night it is the night air's own slate blue and takes a third of the sky's light
    void MistTint(float night)
    {
        if (!mistMat) return;
        mistMat.SetColor("_Tint", Color.Lerp(new Color(0.92f, 0.92f, 0.94f), new Color(0.26f, 0.3f, 0.38f), night));
        mistMat.SetFloat("_AmbientStrength", Mathf.Lerp(2.2f, 0.7f, night)); mistMat.SetFloat("_RimStrength", Mathf.Lerp(1.5f, 0.4f, night));
    }
    void MistSetup()
    {
        if (NoMist) return;
        var go = new GameObject("Ground mist"); go.transform.SetParent(transform, false);
        mist = go.AddComponent<ParticleSystem>(); mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = mist.main; m.loop = true; m.playOnAwake = false; m.maxParticles = MistMax; m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(MistLife * 0.8f, MistLife * 1.2f); m.startSpeed = 0f;
        m.startColor = new Color(1f, 1f, 1f, 0.5f);
        var sh = mist.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 50f; sh.radiusThickness = 0.8f; sh.rotation = new Vector3(90f, 0f, 0f);
        var vel = mist.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World; vel.x = 0.3f; vel.y = 0f; vel.z = 0.1f;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        var col = mist.colorOverLifetime; col.enabled = true; col.color = g;
        // (without the lit smoke - "-oldsmoke" or its shader missing - there is no mist: hard-edged sprites cut lines into the ground)
        if (VolumetricFx.Ready)
        {
            // pale and even, not the oily smoke the material is made for: no dark core, the sky's light strong in it, the sun soft on it
            // (the smoke's own values first: dark brown banks on the sea at dawn, read as burning)
            var mm = VolumetricFx.Smoke(new Color(0.92f, 0.92f, 0.94f), 0f, 0.2f, 4f); mistMat = mm;
            mm.SetFloat("_CoreDark", 0f); mm.SetFloat("_EdgeGain", 1f); mm.SetFloat("_AmbientStrength", 2.2f); mm.SetFloat("_SunStrength", 1.1f); mm.SetFloat("_RimStrength", 1.5f);
            VolumetricFx.Setup(mist, mm, null, -0.7f, -0.3f, 0.8f, 1f, 0.55f);
            // banks, not puffs: wide and low, lying level (Setup turns them at random)
            m.startSize3D = true; m.startSizeX = new ParticleSystem.MinMaxCurve(10f, 18f); m.startSizeY = new ParticleSystem.MinMaxCurve(2.5f, 4.5f); m.startSizeZ = 1f;
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
        }
        else { Destroy(go); mist = null; }
    }
    void MistGround()
    {
        var c = Camera.main; if (!c) return;
        var p = c.transform.position;
        mistGround = Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var h, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? h.point : p - Vector3.up * 1.7f;
        mist.transform.position = mistGround + Vector3.up * 1.2f;
    }
    void MistRate()
    {
        mistLevel = DepthMix(MistAt);
        var em = mist.emission; em.rateOverTime = mistLevel * MistMax / MistLife;
    }
    void MistJump() => MistJump(false);
    void MistJump(bool keepLevel)
    {
        if (!mist) return;
        MistGround(); if (!keepLevel) MistRate(); mist.Clear(true);
        if (mistLevel > 0.01f) { mist.Simulate(MistLife, true, true, true); mist.Play(); } else mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
    void MistUpdate()
    {
        if (!mist) return;
        if (Time.time - mistGroundAt > 0.5f) { mistGroundAt = Time.time; MistGround(); }
        if (blend < 1 && !driven) MistRate();
        if (mistLevel > 0.01f && !mist.isPlaying) mist.Play();
    }

    // ---------- the lighting matrix ----------
    // What the picture is set to now, in one line for the probes' logs: the exposure (stops over the scene's own; the
    // project is in gamma colour space, so these are the game's light units, not lux), the sun's strength, height,
    // colour temperature and shadow, the sky light, the haze (exp2: the distance at which half a wall's colour is gone)
    // and the mist.
    public static string Matrix()
    {
        if (!inst || !inst.sun || !inst.grade) return "matrix: no time of day";
        if (inst.system && inst.system.enabled) return "matrix " + inst.system.Line() + $", eye {inst.eye:F2}, bounce {(inst.bounce && inst.bounce.enabled ? inst.bounce.intensity : 0f):F2}, mist {inst.mistLevel:F2} ({(inst.mist ? inst.mist.particleCount : 0)} puffs), nvg {(Nvg ? "on" : "off")}" + (CinematicVolumeController.Instance ? "; " + CinematicVolumeController.Instance.Line() : "");
        var s = inst.sun; var up = -s.transform.forward;
        float elev = Mathf.Asin(Mathf.Clamp(up.y, -1f, 1f)) * Mathf.Rad2Deg;
        var rp = (QualitySettings.renderPipeline ? QualitySettings.renderPipeline : GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
        float half = RenderSettings.fogDensity > 0 ? 0.8326f / RenderSettings.fogDensity : 0f;
        return $"matrix {Name} {Presets[Current].clock}: EV {inst.grade.postExposure.value:+0.00;-0.00} (eye {inst.eye:F2}), sun {s.intensity:F2} at {elev:F1} deg, " +
               $"{(NewLook ? LookStandard.SunKelvin[Current] : 0f):F0} K, shadow {s.shadows} {s.shadowStrength:F2} to {(rp ? rp.shadowDistance : QualitySettings.shadowDistance):F0} m, " +
               $"sky light {RenderSettings.ambientIntensity:F2}, bounce {(inst.bounce && inst.bounce.enabled ? inst.bounce.intensity : 0f):F2}, " +
               $"haze {RenderSettings.fogMode} {RenderSettings.fogDensity:F4} (half at {half:F0} m), mist {inst.mistLevel:F2} ({(inst.mist ? inst.mist.particleCount : 0)} puffs), nvg {(Nvg ? "on" : "off")}";
    }

    // the sky's own light and the reflections are worked out from the sky: do it again when the sky has changed
    void Environment()
    {
        lastEnv = Time.time;
        DynamicGI.UpdateEnvironment();
        if (probe && probe.mode == ReflectionProbeMode.Realtime) probe.RenderProbe();
    }

    void OnGUI()
    {
        if (GameStart.MenuOpen || Time.time > labelUntil || Event.current.type != EventType.Repaint) return;
        UiKit.Ensure(Screen.height);
        float a = Mathf.Clamp01((labelUntil - Time.time) * 1.6f);
        string tn = Loc.TimeName(Current); if (system && system.enabled) tn = tn.Replace(Presets[Current].clock, TimeOfDaySystem.Clock(system.hours));      // (the clock's own hour, not the preset's)
        string lbl = UiKit.ShapeIfArabic(tn) + (Nvg ? "  NVG" : "");
        float bw = Mathf.Clamp(Screen.width * 0.20f, 190f, 290f), bh = Screen.height * 0.046f;
        var r = new Rect((Screen.width - bw) * 0.5f, Screen.height * 0.105f, bw, bh);
        var keep = GUI.color;
        UiKit.DrawGlassPanel(r, new Color(0.03f, 0.042f, 0.056f, 0.84f * a), new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.65f * a));
        UiKit.LabelShadow(r, lbl, UiKit.StHudCenter, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, a));
        GUI.color = keep;
    }
}
