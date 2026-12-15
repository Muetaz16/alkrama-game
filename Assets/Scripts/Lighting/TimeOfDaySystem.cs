using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// THE DAY AS ONE CLOCK (owner's lighting brief, 15 Dec 2026). A 24-hour clock runs continuously; the five profiles
// (Resources/Lighting/TOD_*) each hold a window of it, and between two windows every value is blended - the sun's
// direction on the sphere, its illuminance and the sky's on a log scale (light falls by factors, not by steps), the
// colour temperature in mireds (as the eye sees it change), the rest linearly - on a smooth step. Nothing jumps: the
// T key and every probe's TimeOfDay.Set now move the CLOCK (over 2.5 s, forward through the hours between), and the
// photographed skies crossfade in one shader (Resources/Lighting/SkyBlend) instead of being swapped.
//
// What it drives, every frame: the sun (rotation, colour, strength, shadow), the ambient (a trilight from the zenith,
// horizon and ground colours, at the sky's illuminance), the sky (two photographs, each turned so its sun stands where
// the light is, graded toward the profile's zenith and horizon), the air (the height fog pass, HeightFogPass), the grade
// and the exposure (CinematicVolumeController), the occlusion (URP's SSAO feature), the gun's rim (ViewModelLightingRig),
// and TimeOfDay's own ground mist, ground bounce, night vision and eye - TimeOfDay stays the API every other script calls.
//
//   -clock HH:MM      start at that hour (else the mission's time of day, TimeOfDay.Set, at the middle of its window)
//   -dayminutes N     real minutes for a whole day (default 1440: the game's clock runs with the wall clock; 0 stops it)
//   -oldtod           the old five discrete presets (TimeOfDay alone) - the before of the before/after
//   -todmanual        the brief's EV100 as written, instead of the light meter (to see why it is not used: see Rendered)
//   -nofogpass        the RenderSettings haze instead of the height fog pass
public class TimeOfDaySystem : MonoBehaviour
{
    public static TimeOfDaySystem Instance { get; private set; }
    public static readonly bool Off = System.Environment.CommandLine.Contains("-oldtod");
    static readonly bool Manual = System.Environment.CommandLine.Contains("-todmanual"), NoFogPass = System.Environment.CommandLine.Contains("-nofogpass");
    public static bool Active => Instance && Instance.enabled;

    public readonly TimeOfDayProfile[] profiles = new TimeOfDayProfile[5];
    public float hours = 17.25f, dayMinutes = 1440f;
    public int A, B; public float T;                     // the two profiles either side of the clock, and how far from A to B
    public State S;                                       // the blended values now
    public float EvTarget, EvNow, SunI, SkyI, K;          // the exposure the meter asks, where the camera is, the game-unit sun and sky
    public string Missing = "";

    Light sun; TimeOfDay legacy; Material skyMat; Material fogMat; HeightFogPass fogPass;
    float goFrom, goTo, goT = 1f; const float GoSeconds = 2.5f;
    readonly Texture[] skyTex = new Texture[5]; readonly float[] photoAz = new float[5]; readonly bool[] hasAz = new bool[5];
    int ssaoVersion = -1; float envAt = -99f; Vector4 envKey; int ssaoSetFrame = -1; Vector3 ssaoSet = new Vector3(-1, -1, -1);

    // ------------------------------------------------------------------------------------------------ the blended state
    public struct State
    {
        public Quaternion sunRot; public float sunLux, kelvin, shadow; public Color tint;
        public float skyLux, skyExposure, skyGrade, groundAlbedo; public Color zenith, horizon, ground;
        public float fogDensity, fogFalloff, fogG, fogAbsorb, fogMax, shafts, mist; public Color fogAlbedo;
        public float rayleigh, mie, extinction;
        public float comp, evMin, evMax, postExposure, briefEV;
        public float contrast, liftOff, gammaOff, gainOff, gradeStrength, saturation; public Color lift, gamma, gain, splitS, splitH;
        public float ssaoRadius, ssaoIntensity, ssaoDirect, rim, keyFloor;
        public float wb, wbTint; public Color bloomTint;
        public float shBias, shNormal, shNear, bounce, heat, dew, wet, relief, adaptUp, adaptDown, shadowsK, aperture, focal, focus, dof, bloomI, bloomT, dirt; public Color shadowsTint;
        public Color SunColour => TimeOfDayProfile.Normalised(Mathf.CorrelatedColorTemperatureToRGB(kelvin) * tint);
        public float Elevation => Mathf.Asin(Mathf.Clamp((sunRot * Vector3.back).y, -1f, 1f)) * Mathf.Rad2Deg;

        public static State Of(TimeOfDayProfile p, float along)
        {
            return new State
            {
                sunRot = Quaternion.Euler(Mathf.Lerp(p.sunPitchStart, p.sunPitchEnd, along), p.sunYaw, 0f), sunLux = p.sunLux, kelvin = p.sunKelvin, shadow = p.shadowStrength, tint = p.TintNow,
                skyLux = p.skyLux, skyExposure = p.skyExposure, skyGrade = p.skyGrade, groundAlbedo = p.groundAlbedo, zenith = p.zenith, horizon = p.horizon, ground = p.ground,
                fogDensity = p.fogBaseDensity, fogFalloff = p.fogHeightFalloff, fogG = p.fogAnisotropy, fogAbsorb = p.fogAbsorption, fogMax = p.fogMaxDistance, shafts = p.lightShafts, mist = p.groundMist, fogAlbedo = p.fogAlbedo,
                rayleigh = p.rayleigh, mie = p.mie, extinction = p.extinction,
                comp = p.exposureCompensation, evMin = p.evMin, evMax = p.evMax, postExposure = p.postExposure, briefEV = p.briefEV100,
                contrast = p.contrast, liftOff = p.liftOffset, gammaOff = p.gammaOffset, gainOff = p.gainOffset, gradeStrength = p.gradeStrength, saturation = p.saturation,
                lift = p.lift, gamma = p.gamma, gain = p.gain, splitS = p.splitShadows, splitH = p.splitHighlights,
                ssaoRadius = p.ssaoRadius, ssaoIntensity = p.ssaoIntensity, ssaoDirect = p.ssaoDirect, rim = p.rim, keyFloor = p.keyFloor,
                wb = p.whiteBalance, wbTint = p.whiteBalanceTint, bloomTint = p.bloomTint,
                shBias = p.shadowBias, shNormal = p.shadowNormalBias, shNear = p.shadowNearPlane, bounce = p.indirectBounce, heat = p.heatShimmer,
                dew = p.dew, wet = p.weaponWetness, relief = p.detailRelief, adaptUp = p.adaptToLight, adaptDown = p.adaptToDark,
                shadowsTint = p.shadowsTint, shadowsK = p.shadowsTintStrength, aperture = p.aperture, focal = p.focalLength, focus = p.focusDistance,
                dof = p.depthOfField ? 1f : 0f, bloomI = p.bloomIntensity, bloomT = p.bloomThreshold, dirt = p.lensDirt,
            };
        }
        static float L(float a, float b, float t) => a + (b - a) * t;
        static float Log(float a, float b, float t) => Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(a, 1e-6f)), Mathf.Log(Mathf.Max(b, 1e-6f)), t));
        static Color C(Color a, Color b, float t) => Color.LerpUnclamped(a, b, t);
        public static State Mix(State a, State b, float t) => new State
        {
            sunRot = Quaternion.Slerp(a.sunRot, b.sunRot, t), sunLux = Log(a.sunLux, b.sunLux, t), kelvin = 1e6f / L(1e6f / a.kelvin, 1e6f / b.kelvin, t), shadow = L(a.shadow, b.shadow, t), tint = C(a.tint, b.tint, t),
            skyLux = Log(a.skyLux, b.skyLux, t), skyExposure = L(a.skyExposure, b.skyExposure, t), skyGrade = L(a.skyGrade, b.skyGrade, t), groundAlbedo = L(a.groundAlbedo, b.groundAlbedo, t),
            zenith = C(a.zenith, b.zenith, t), horizon = C(a.horizon, b.horizon, t), ground = C(a.ground, b.ground, t),
            fogDensity = Log(a.fogDensity, b.fogDensity, t), fogFalloff = L(a.fogFalloff, b.fogFalloff, t), fogG = L(a.fogG, b.fogG, t), fogAbsorb = L(a.fogAbsorb, b.fogAbsorb, t),
            fogMax = L(a.fogMax, b.fogMax, t), shafts = L(a.shafts, b.shafts, t), mist = L(a.mist, b.mist, t), fogAlbedo = C(a.fogAlbedo, b.fogAlbedo, t),
            rayleigh = L(a.rayleigh, b.rayleigh, t), mie = L(a.mie, b.mie, t), extinction = L(a.extinction, b.extinction, t),
            comp = L(a.comp, b.comp, t), evMin = L(a.evMin, b.evMin, t), evMax = L(a.evMax, b.evMax, t), postExposure = L(a.postExposure, b.postExposure, t), briefEV = L(a.briefEV, b.briefEV, t),
            contrast = L(a.contrast, b.contrast, t), liftOff = L(a.liftOff, b.liftOff, t), gammaOff = L(a.gammaOff, b.gammaOff, t), gainOff = L(a.gainOff, b.gainOff, t),
            gradeStrength = L(a.gradeStrength, b.gradeStrength, t), saturation = L(a.saturation, b.saturation, t),
            lift = C(a.lift, b.lift, t), gamma = C(a.gamma, b.gamma, t), gain = C(a.gain, b.gain, t), splitS = C(a.splitS, b.splitS, t), splitH = C(a.splitH, b.splitH, t),
            ssaoRadius = L(a.ssaoRadius, b.ssaoRadius, t), ssaoIntensity = L(a.ssaoIntensity, b.ssaoIntensity, t), ssaoDirect = L(a.ssaoDirect, b.ssaoDirect, t), rim = L(a.rim, b.rim, t), keyFloor = L(a.keyFloor, b.keyFloor, t),
            wb = L(a.wb, b.wb, t), wbTint = L(a.wbTint, b.wbTint, t), bloomTint = C(a.bloomTint, b.bloomTint, t),
            shBias = L(a.shBias, b.shBias, t), shNormal = L(a.shNormal, b.shNormal, t), shNear = L(a.shNear, b.shNear, t), bounce = L(a.bounce, b.bounce, t), heat = L(a.heat, b.heat, t),
            dew = L(a.dew, b.dew, t), wet = L(a.wet, b.wet, t), relief = L(a.relief, b.relief, t), adaptUp = L(a.adaptUp, b.adaptUp, t), adaptDown = L(a.adaptDown, b.adaptDown, t),
            shadowsTint = C(a.shadowsTint, b.shadowsTint, t), shadowsK = L(a.shadowsK, b.shadowsK, t), aperture = Log(a.aperture, b.aperture, t), focal = L(a.focal, b.focal, t), focus = Log(a.focus, b.focus, t),
            dof = L(a.dof, b.dof, t), bloomI = L(a.bloomI, b.bloomI, t), bloomT = L(a.bloomT, b.bloomT, t), dirt = L(a.dirt, b.dirt, t),
        };
    }

    // ------------------------------------------------------------------------------------------------ start
    public static TimeOfDaySystem Create(TimeOfDay owner, Light sunLight, int startIndex)
    {
        if (Off || Instance) return Instance;
        var s = owner.gameObject.AddComponent<TimeOfDaySystem>();
        s.legacy = owner; s.sun = sunLight; s.Init(startIndex);
        return s;
    }

    void Init(int startIndex)
    {
        Instance = this;
        for (int i = 0; i < 5; i++)
        {
            profiles[i] = Resources.Load<TimeOfDayProfile>("Lighting/TOD_" + TimeOfDayProfile.Names[i]);
            if (!profiles[i]) { profiles[i] = TimeOfDayProfile.Defaults(i); Missing += TimeOfDayProfile.Names[i] + " "; }
        }
        if (Missing.Length > 0) Debug.LogWarning("[tod] profile assets missing, built-in defaults used for: " + Missing);
        // the photographs, and where the sun is in each (the editor's SkySet measured it with the panorama unturned)
        for (int i = 0; i < 5; i++) { var m = Resources.Load<Material>(profiles[i].skyResource); if (m && m.HasProperty("_MainTex")) skyTex[i] = m.GetTexture("_MainTex"); }
        var info = Resources.Load<TextAsset>("Sky/sky_info");
        if (info)
            foreach (var line in info.text.Split('\n'))
            {
                var c = line.Trim().Split(';'); if (c.Length < 4) continue;
                int k = System.Array.IndexOf(TimeOfDayProfile.Names, c[0]); if (k < 0) continue;
                float P(string v) => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
                float x = P(c[1]), y = P(c[2]), z = P(c[3]);
                if (y > 0.95f) continue;                    // the dawn photograph is mist with its brightest patch overhead: no sun in it to turn
                photoAz[k] = Mathf.Atan2(x, z) * Mathf.Rad2Deg; hasAz[k] = true;
            }
        var sh = Shader.Find("Benghazi/SkyBlend") ?? Resources.Load<Shader>("Lighting/SkyBlend");
        if (sh) { skyMat = new Material(sh) { name = "Sky (blended)" }; RenderSettings.skybox = skyMat; }
        var fs = Shader.Find("Hidden/Benghazi/HeightFog") ?? Resources.Load<Shader>("Lighting/HeightFog");
        if (fs && !NoFogPass) { fogMat = new Material(fs) { name = "Height fog" }; fogPass = new HeightFogPass(fogMat); RenderPipelineManager.beginCameraRendering += Inject; }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        Calibrate();

        float h = profiles[Mathf.Clamp(startIndex, 0, 4)].KeyHour;
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++)
        {
            if (a[i] == "-clock") { var p = a[i + 1].Split(':'); if (p.Length == 2 && int.TryParse(p[0], out var hh) && int.TryParse(p[1], out var mm)) h = hh + mm / 60f; }
            if (a[i] == "-dayminutes" && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dm)) dayMinutes = Mathf.Max(0f, dm);
        }
        hours = h; goT = 1f;
        Evaluate(); EvNow = EvTarget; Apply(true);
        Debug.Log("[tod] " + Line());
    }

    void OnDestroy()
    {
        if (fogPass != null) RenderPipelineManager.beginCameraRendering -= Inject;
        EnvironmentDetailNormalMapper.Restore(); TacticalWeaponPBRController.Restore();      // (the scene's materials as they were: in the editor they are the project's assets)
        if (Instance == this) Instance = null;
    }
    UniversalAdditionalLightData sunData;

    // the game camera only: not the gun's overlay camera, the menu's previews or the probes' cameras
    void Inject(ScriptableRenderContext ctx, Camera cam)
    {
        if (!enabled || fogPass == null || cam.cameraType != CameraType.Game || cam != Camera.main) return;
        var d = cam.GetUniversalAdditionalCameraData(); if (!d || d.renderType != CameraRenderType.Base) return;
        d.scriptableRenderer.EnqueuePass(fogPass);
    }

    // ------------------------------------------------------------------------------------------------ the clock
    /// <summary>Move the clock to the middle of a time of day's window: over 2.5 s forward through the hours, or at once.</summary>
    public void GoTo(int index, bool instant)
    {
        float target = profiles[Mathf.Clamp(index, 0, 4)].KeyHour;
        if (instant) { hours = target; goT = 1f; Evaluate(); EvNow = EvTarget; Apply(true); return; }
        goFrom = hours; goTo = hours + Mathf.Repeat(target - hours, 24f); goT = 0f;
    }
    public static string Clock(float h) { h = Mathf.Repeat(h, 24f); int hh = (int)h, mm = Mathf.Clamp((int)Mathf.Round((h - hh) * 60f), 0, 59); return $"{hh:00}:{mm:00}"; }

    void Update()
    {
        float dt = Time.deltaTime;
        if (goT < 1f) { goT = Mathf.Min(1f, goT + dt / GoSeconds); hours = Mathf.Repeat(Mathf.Lerp(goFrom, goTo, Mathf.SmoothStep(0f, 1f, goT)), 24f); }
        else if (dayMinutes > 0f) hours = Mathf.Repeat(hours + dt * 24f / (dayMinutes * 60f), 24f);
        Evaluate();
        // the camera follows the light: quickly toward a brighter scene, slowly toward a darker one (the profile's 0.4 s / 0.8 s)
        float tau = Mathf.Max(0.05f, EvTarget > EvNow ? S.adaptUp : S.adaptDown);
        EvNow = Mathf.Lerp(EvNow, EvTarget, 1f - Mathf.Exp(-dt / tau));
        Apply(false);
    }

    // which two windows the clock is between, and how far
    readonly int[] order = { 0, 1, 2, 3, 4 }; bool sorted;
    void Evaluate()
    {
        const int n = 5;
        if (!sorted) { sorted = true; System.Array.Sort(order, (x, y) => profiles[x].windowStart.CompareTo(profiles[y].windowStart)); }
        float h = hours;
        for (int k = 0; k < n; k++)
        {
            var p = profiles[order[k]]; var q = profiles[order[(k + 1) % n]];
            float s = p.windowStart, e = p.windowEnd; if (e < s) e += 24f;
            float hh = h < s ? h + 24f : h;
            if (hh >= s && hh <= e) { A = B = order[k]; T = 0f; S = State.Of(p, Mathf.InverseLerp(s, e, hh)); break; }
            float ns = q.windowStart; if (ns < e) ns += 24f; if (ns < e) ns += 24f;
            float he = hh < e ? hh + 24f : hh;
            if (he >= e && he <= ns) { A = order[k]; B = order[(k + 1) % n]; T = Mathf.Clamp01(q.blendIn != null && q.blendIn.length > 1 ? q.blendIn.Evaluate(Mathf.InverseLerp(e, ns, he)) : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(e, ns, he))); S = State.Mix(State.Of(p, 1f), State.Of(q, 0f), T); break; }      // (the curve of the state it is going into)
        }
        float eKey = S.sunLux + 0.5f * S.skyLux;                                     // an incident meter turned to the sun: the sun and half the sky
        float meter = Mathf.Log(eKey / 2.5f, 2f);                                     // EV100 = log2(E / C), C = 250 for a flat receptor (ISO 2720)
        EvTarget = Manual ? S.briefEV : Mathf.Clamp(meter + S.comp, S.evMin, S.evMax);
    }
    public float MeterEV => Mathf.Log((S.sunLux + 0.5f * S.skyLux) / 2.5f, 2f);

    // ------------------------------------------------------------------------------------------------ lux into the game's units
    // PRE-EXPOSED, as HDRP and Frostbite do: exposure = 1 / (1.2 x 2^EV100) (Lagarde & de Rousiers 2014), a Lambert white
    // under illuminance E shows E x exposure / pi - a linear value. THE PROJECT IS IN GAMMA COLOUR SPACE: its lights add on
    // gamma-encoded colours, so a linear ratio r between two lights reads on the screen as r^(1/2.2) of the game's units.
    // (The first pass without this: the sky's light at a third of the photographed sky, noon's shade navy, the fog darker
    //  than the sky behind it.) So every light is taken as its pre-exposed linear value RELATIVE TO NOON'S SUN, raised to
    // 1/2.2, and scaled so noon's sun is exactly the 1.5 the owner signed off; every other time - and the sky's light,
    // under the same camera - follows from the physics, not from a hand-set number. postExposure (stops on everything,
    // for the game's fires and lamps, which are not pre-exposed) is taken back off the lights so they land where the physics
    // puts them.
    const float NoonSun = 1.5f, Gamma = 2.2f;
    float noonLinear, noonPost;
    void Calibrate()
    {
        var n = profiles[1]; float eKey = n.sunLux + 0.5f * n.skyLux;
        float ev = Mathf.Clamp(Mathf.Log(eKey / 2.5f, 2f) + n.exposureCompensation, n.evMin, n.evMax);
        noonLinear = n.sunLux / (1.2f * Mathf.Pow(2f, ev)) / Mathf.PI; noonPost = n.postExposure;
        K = NoonSun;
    }
    public float Rendered(float lux, float ev)
    {
        float lin = lux / (1.2f * Mathf.Pow(2f, ev)) / Mathf.PI;
        return NoonSun * Mathf.Pow(Mathf.Max(lin / noonLinear, 0f), 1f / Gamma) / Mathf.Pow(2f, S.postExposure - noonPost);
    }

    // ------------------------------------------------------------------------------------------------ apply
    void Apply(bool now)
    {
        if (!sun) return;
        SunI = Rendered(S.sunLux, EvNow); SkyI = Rendered(S.skyLux, EvNow);
        var sunCol = S.SunColour; var toSun = S.sunRot * Vector3.back;
        sun.transform.rotation = S.sunRot; sun.color = sunCol; sun.intensity = SunI; sun.shadowStrength = S.shadow;
        // the profile's shadow bias and near plane on the light itself (the gun's overlay camera swaps its own in and back, ViewModelLightingRig)
        if (!sunData) sunData = sun.GetUniversalAdditionalLightData();
        if (sunData) sunData.usePipelineSettings = false;
        sun.shadowBias = S.shBias; sun.shadowNormalBias = S.shNormal; sun.shadowNearPlane = S.shNear;
        // the sky's light: the trilight at the sky's illuminance, its colours keeping their own brightness against each other
        float lz = Luma(S.zenith), lh = Luma(S.horizon), sc = SkyI / Mathf.Max(0.5f * (lz + lh), 1e-3f);
        RenderSettings.ambientSkyColor = S.zenith * sc; RenderSettings.ambientEquatorColor = S.horizon * sc;
        RenderSettings.ambientGroundColor = S.ground * (sc * 0.5f * Mathf.Lerp(0.6f, 1.4f, S.groundAlbedo / 0.5f));
        RenderSettings.reflectionIntensity = Mathf.Clamp(SkyI / Mathf.Max(Rendered(profiles[1].skyLux, EvNow), 1e-4f) * 2f, 0.25f, 1f);
        Sky(toSun, now);
        Air(sunCol, toSun, sc);
        Ssao();
        if (legacy) legacy.Driven(A, B, T, S.postExposure, sunCol, SunI, toSun, S.mist, S.groundAlbedo * S.bounce, S.evMin, EvNow, now);
        CinematicVolumeController.Instance?.Set(this);
        ViewModelLightingRig.Set(this, sunCol, toSun);
        TacticalWeaponPBRController.Tick(this);
        EnvironmentDetailNormalMapper.Tick(this);
    }
    static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    void Sky(Vector3 toSun, bool now)
    {
        if (!skyMat) return;
        float az = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg;
        float Rot(int i) => hasAz[i] ? Mathf.Repeat(az - photoAz[i], 360f) : 0f;
        skyMat.SetTexture("_TexA", skyTex[A]); skyMat.SetTexture("_TexB", skyTex[B]);
        skyMat.SetFloat("_RotA", Rot(A)); skyMat.SetFloat("_RotB", Rot(B));
        float e = S.skyExposure * Mathf.Pow(2f, (EvTarget - EvNow));           // (the sky is under the same camera: a moving exposure shows on it too)
        skyMat.SetFloat("_ExpA", e); skyMat.SetFloat("_ExpB", e); skyMat.SetFloat("_Blend", A == B ? 0f : T);
        // graded toward the profile's zenith (top) and horizon: only so far as skyGrade, and never past 1.6x
        float lz = Luma(S.zenith), lh = Luma(S.horizon), r = Mathf.Max(0.5f * (lz + lh), 1e-3f);
        Color G(Color c) { var g = Color.Lerp(Color.white, c / r, S.skyGrade); return new Color(Mathf.Min(g.r, 1.6f), Mathf.Min(g.g, 1.6f), Mathf.Min(g.b, 1.6f), 1f) * 0.5f; }
        skyMat.SetColor("_TintTop", G(S.zenith)); skyMat.SetColor("_TintHorizon", G(S.horizon));
        // the reflections and the default reflection probe follow the sky: again when it has visibly changed, at most twice a second
        var key = new Vector4(A * 8 + B, T, e, S.skyGrade);
        if (now || (Time.unscaledTime - envAt > 0.5f && (key - envKey).sqrMagnitude > 0.0004f)) { envAt = Time.unscaledTime; envKey = key; DynamicGI.UpdateEnvironment(); }
    }

    void Air(Color sunCol, Vector3 toSun, float skyScale)
    {
        bool pass = fogMat && !NoFogPass;
        RenderSettings.fog = !pass;
        // the far haze for the fallback, from the scattering: Rayleigh + Mie at sea level, 1/km -> 1/m, exponential
        float ext = (S.rayleigh + S.mie) * S.extinction * 1e-3f;
        var skyAir = Color.Lerp(S.horizon, S.zenith, 0.55f) * skyScale;     // (the air away from the sun is lit by the whole dome, not the horizon's glow)
        RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = Mathf.Max(ext, S.fogDensity);
        RenderSettings.fogColor = TimeOfDayProfile.Normalised(S.fogAlbedo) * (Luma(skyAir) * 1.6f + 0.25f * SunI * Luma(sunCol));
        if (!pass) return;
        fogMat.SetVector("_FogParams", new Vector4(S.fogDensity + ext, S.fogFalloff, 0f, S.fogMax));
        float reach = 60f; int steps = GraphicsQuality.Name == "LOW" ? 0 : GraphicsQuality.Name == "ULTRA" ? 16 : 10;
        bool shafts = S.shafts > 0.02f && steps > 0 && S.Elevation > 0.5f;
        if (shafts) fogMat.EnableKeyword("_SHAFTS"); else fogMat.DisableKeyword("_SHAFTS");
        fogMat.SetVector("_FogParams2", new Vector4(S.fogG, S.fogAbsorb, S.shafts, reach));
        fogMat.SetVector("_FogShaftSteps", new Vector4(steps, 0, 0, 0));
        fogMat.SetColor("_FogAlbedo", S.fogAlbedo);
        fogMat.SetColor("_FogSun", sunCol * (SunI * 0.25f));                // radiance = albedo x E x HG/(4 pi); E pre-exposed = pi x I, HG here x 4 pi
        fogMat.SetColor("_FogSky", skyAir);
        fogMat.SetVector("_FogSunDir", toSun);
        // the shimmer over the far hot ground: a pixel's worth of wobble at 1080p, past 60 m, near the horizon
        fogMat.SetVector("_FogHeat", new Vector4(S.heat * 0.0011f, 60f, Time.time, 0f));
    }

    // URP's SSAO is a renderer feature (its volume override is behind MODERN_SSAO, off in 17.6): set through its settings,
    // as LookStandard does, only when the numbers have moved; the quality menu's tier still scales it and can switch it off
    void Ssao()
    {
        var want = new Vector3(S.ssaoRadius, S.ssaoIntensity * GraphicsQuality.SsaoScale, S.ssaoDirect);
        bool menu = ssaoVersion != GraphicsQuality.SsaoVersion;      // (the quality menu wrote its own numbers over these)
        if (!menu && (Time.frameCount - ssaoSetFrame < 15 || (want - ssaoSet).sqrMagnitude < 1e-5f)) return;
        ssaoSetFrame = Time.frameCount; ssaoSet = want; ssaoVersion = GraphicsQuality.SsaoVersion;
        GraphicsQuality.SetSsao(want.x, want.y, want.z);
    }

    public string Line()
    {
        float el = S.Elevation;
        return $"tod {Clock(hours)} {TimeOfDayProfile.Names[A]}{(A != B ? $"->{TimeOfDayProfile.Names[B]} {T:F2}" : "")}: sun {S.sunLux:F2} lx {S.kelvin:F0} K at {el:F1} deg (yaw {S.sunRot.eulerAngles.y:F0}) = {SunI:F3}, " +
               $"sky {S.skyLux:F3} lx = {SkyI:F3}, EV meter {MeterEV:F2} target {EvTarget:F2} now {EvNow:F2} (brief {S.briefEV:F1}, range {S.evMin:F1}..{S.evMax:F1}), post {S.postExposure:+0.00;-0.00}, " +
               $"fog {S.fogDensity:F4}/m falloff {S.fogFalloff:F3} g {S.fogG:F2} shafts {S.shafts:F2} heat {S.heat:F2}, ssao {S.ssaoRadius:F2}/{S.ssaoIntensity:F2}/{S.ssaoDirect:F2}, " +
               $"sun colour #{ColorUtility.ToHtmlStringRGB(S.SunColour)} bias {S.shBias:F2}/{S.shNormal:F2}, dew {S.dew:F2} wet {S.wet:F2}, {TacticalWeaponPBRController.Line()}, {EnvironmentDetailNormalMapper.Line()}, K {K:F1}{(Missing.Length > 0 ? ", DEFAULTS for " + Missing : "")}";
    }
}
