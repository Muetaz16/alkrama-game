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

    const int N = 6;                                      // the five of the brief and the dawn (TimeOfDay.Fajr)
    public readonly TimeOfDayProfile[] profiles = new TimeOfDayProfile[N];
    public float hours = 17.25f, dayMinutes = 1440f;
    public int A, B; public float T;                     // the two profiles either side of the clock, and how far from A to B
    public State S;                                       // the blended values now
    public float EvTarget, EvNow, SunI, SkyI, K;          // the exposure the meter asks, where the camera is, the game-unit sun and sky
    public string Missing = "";

    Light sun; TimeOfDay legacy; Material skyMat; Material fogMat; HeightFogPass fogPass;
    float goFrom, goTo, goT = 1f; const float GoSeconds = 2.5f;
    readonly Texture[] skyTex = new Texture[N]; readonly float[] photoAz = new float[N]; readonly bool[] hasAz = new bool[N];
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
        for (int i = 0; i < N; i++)
        {
            profiles[i] = Resources.Load<TimeOfDayProfile>("Lighting/TOD_" + TimeOfDayProfile.Names[i]);
            if (!profiles[i]) { profiles[i] = TimeOfDayProfile.Defaults(i); Missing += TimeOfDayProfile.Names[i] + " "; }
        }
        // "-tune contrast=4,postExposure+0.3,skylin=1.2": any number of every profile (or of AmbientGrey / SplitShare / SkyLinear here) set
        // or moved for one run - the calibration sweeps, without a build for each
        var args = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(args, "-tune");
        if (ti >= 0 && ti + 1 < args.Length)
        {
            for (int i = 0; i < N; i++) profiles[i] = Instantiate(profiles[i]);
            foreach (var kv in args[ti + 1].Split(','))
            {
                int at = kv.IndexOfAny(new[] { '=', '+', '*' }); if (at < 1) continue; string key = kv.Substring(0, at); char op = kv[at];
                int one = -1; if (key.Length > 3 && key[0] == 't' && key[2] == '.') { one = key[1] - '0'; key = key.Substring(3); }      // ("t3.postExposure=0.2": the sunset alone)
                if (key == "cz" || key == "ch" || key == "cg") { var ca = key == "cz" ? CleanZenith : key == "ch" ? CleanHorizon : CleanGlow; for (int i = 0; i < N; i++) if (one < 0 || one == i) ca[i] = kv.Substring(at + 1); continue; }
                if (!float.TryParse(kv.Substring(at + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) continue;
                float Do(float was) => op == '=' ? v : op == '+' ? was + v : was * v;
                if (key == "skylin") SkyLinear = Do(SkyLinear); else if (key == "ambgrey") AmbientGrey = Do(AmbientGrey); else if (key == "split") SplitShare = Do(SplitShare);
                else if (key == "sunkey") { for (int i = 0; i < N; i++) if (i != 4 && (one < 0 || one == i)) SunKey[i] = Do(SunKey[i]); } else if (key == "skykey") { for (int i = 0; i < N; i++) if (i != 4 && (one < 0 || one == i)) SkyKey[i] = Do(SkyKey[i]); }
                else if (key == "clean" || key == "far" || key == "farstart" || key == "skygain" || key == "side" || key == "skyk") { var arr = key == "clean" ? CleanShare : key == "far" ? FarHaze : key == "farstart" ? FarStart : key == "side" ? SideAmbient : key == "skyk" ? SkyRise : SkyGain; for (int i = 0; i < N; i++) if (one < 0 || one == i) arr[i] = Do(arr[i]); }
                else { var fi = typeof(TimeOfDayProfile).GetField(key); if (fi == null || fi.FieldType != typeof(float)) { Debug.LogWarning("[tod] -tune: no number called " + key); continue; } for (int i = 0; i < N; i++) if (one < 0 || one == i) fi.SetValue(profiles[i], Do((float)fi.GetValue(profiles[i]))); }
            }
            Debug.Log("[tod] tuned: " + args[ti + 1]);
        }
        if (Missing.Length > 0) Debug.LogWarning("[tod] profile assets missing, built-in defaults used for: " + Missing);
        // the photographs, and where the sun is in each (the editor's SkySet measured it with the panorama unturned)
        for (int i = 0; i < N; i++) { var m = Resources.Load<Material>(profiles[i].skyResource); if (m && m.HasProperty("_MainTex")) skyTex[i] = m.GetTexture("_MainTex"); }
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
        RenderSettings.ambientMode = OldEnv ? AmbientMode.Trilight : AmbientMode.Custom;      // (see Ambient)
        Calibrate();

        float h = profiles[Mathf.Clamp(startIndex, 0, N - 1)].KeyHour;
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
        float target = profiles[Mathf.Clamp(index, 0, N - 1)].KeyHour;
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
    readonly int[] order = { 0, 1, 2, 3, 4, 5 }; bool sorted;
    void Evaluate()
    {
        const int n = N;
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
        // (graphics roadmap, 16 Dec 2026) the key of the day: a 50 % grey card square to the sun read 208-225 of 255, deep in the
        // tone curve's shoulder, so every sunlit wall went cream-white and a pale heap pure white. The lit things (sun, sky light,
        // bounce) are taken down together, so the brief's sun/shade ratios hold; the photographed sky, the lamps and fires are not
        float Key(float[] k, float cli) { float v(int i) => i >= 4 || float.IsNaN(cli) ? k[i] : cli; return Mathf.Lerp(v(Mathf.Clamp(A, 0, N - 1)), v(Mathf.Clamp(B, 0, N - 1)), T); }
        float key = Key(SunKey, CliSunKey), skyKey = Key(SkyKey, CliSkyKey);
        // the strengths are worked out in the gamma units they were calibrated in; in linear colour space the sun becomes the light
        // that added to the sky's makes the same sunlit wall (Rp.Over), and Unity linearises the ambient colours itself
        float sunG = Rendered(S.sunLux, EvNow) * key; SkyI = Rendered(S.skyLux, EvNow) * skyKey; Rp.SkyNow = SkyI;
        SunI = Rp.Over(sunG);
        var sunCol = S.SunColour; var toSun = S.sunRot * Vector3.back;
        sun.transform.rotation = S.sunRot; sun.color = sunCol; sun.intensity = SunI; sun.shadowStrength = S.shadow;
        // the profile's shadow bias and near plane on the light itself (the gun's overlay camera swaps its own in and back, ViewModelLightingRig)
        if (!sunData) sunData = sun.GetUniversalAdditionalLightData();
        if (sunData) sunData.usePipelineSettings = false;
        sun.shadowBias = S.shBias; sun.shadowNormalBias = S.shNormal; sun.shadowNearPlane = S.shNear;
        // the sky's light: the trilight at the sky's illuminance, its colours keeping their own brightness against each other
        float lz = Luma(S.zenith), lh = Luma(S.horizon), sc = SkyI / Mathf.Max(0.5f * (lz + lh), 1e-3f);
        // (graphics roadmap, 16 Dec 2026: the horizon's light from the side, 1.36 at noon, washed cloth and walls out. 0.85 of it at
        // noon only: the grey card measured noon 2.31 stops (brief 2.0-2.5); at 0.85 all day it put dawn at 1.86 (1.0-1.5), the late
        // afternoon at 2.89 (~2.0) and sunset at 2.50 (1.5-2.0) - the low suns' shade is the side light itself)
        float side = Mathf.Lerp(SideAmbient[Mathf.Clamp(A, 0, N - 1)], SideAmbient[Mathf.Clamp(B, 0, N - 1)], T);
        // (16 Dec 2026, linear light: a blue zenith taken whole turned every shaded wall, kerb and burnt car navy. A street in shade is
        //  lit by the whole dome and by the sunlit walls across from it: the sky's colour keeps its brightness and a part of its blue)
        Color Amb(Color c) { float l = Luma(c); return Color.Lerp(c, new Color(l, l, l), AmbientGrey); }
        RenderSettings.ambientSkyColor = Amb(S.zenith) * sc; RenderSettings.ambientEquatorColor = Amb(S.horizon) * (sc * side);
        RenderSettings.ambientGroundColor = Amb(S.ground) * (sc * 0.5f * Mathf.Lerp(0.6f, 1.4f, S.groundAlbedo / 0.5f));
        if (!OldEnv) RenderSettings.ambientProbe = Ambient(RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
        RenderSettings.reflectionIntensity = Rp.Lin(Mathf.Clamp(SkyI / skyKey / Mathf.Max(Rendered(profiles[1].skyLux, EvNow), 1e-4f) * 2f, 0.25f, 1f));
        CleanAir(toSun);
        Sky(toSun, now);
        Air(sunCol, toSun, sc, sunG);
        Ssao();
        if (legacy) legacy.Driven(A, B, T, S.postExposure, sunCol, sunG, toSun, S.mist, S.groundAlbedo * S.bounce, S.evMin, EvNow, now);
        CinematicVolumeController.Instance?.Set(this);
        ViewModelLightingRig.Set(this, sunCol, toSun);
        TacticalWeaponPBRController.Tick(this);
        EnvironmentDetailNormalMapper.Tick(this);
    }
    public static readonly float[] SideAmbient = { 1f, 0.85f, 1f, 1f, 1f, 0.62f };      // sunrise, noon, afternoon, sunset, midnight, first light (its light is from above: at 1 every wall in the streets stood white over black paving)
    // the sun's and the sky light's keys by day (the same order; night as it was). The tone curve is steep in the shade (a 0.75 on
    // both took the grey card's shade face from 157 to 81 of 255 at dawn, the sun face only from 214 to 199): the sun is taken down
    // far more than the sky. -sunkey / -skykey override both by day, for the calibration runs
    // Swept (16 Dec, -todshots): sun 0.55 / sky 0.92 puts the sunlit grey card at 181-191 of 255 (it was 208-225) with every
    // sun/shade ratio inside the brief (dawn 1.27, noon 2.25, afternoon 1.97, sunset 1.60 stops), 0 % clipped, 0.16-0.32 % crushed;
    // 0.45 / 0.90 and 0.62 / 0.96 bracket it
    // (linear light, the same day: at 0.55 / 0.92 the low suns had gone flat - dawn 0.46 stops, afternoon 1.00, sunset 0.79 - so they
    // give the sun more and the sky less; noon, high and hard, stands)
    // (cinematic plan, stage 1, the same night: the sun x0.78 and the sky x0.85 again, the sunset a little further, for the owner's two
    //  pictures - the ground darker under a sky that keeps its light. postExposure cannot do it: Rendered() takes it back off the lights)
    public static readonly float[] SunKey = { 0.72f, 0.43f, 0.55f, 0.55f, 1.3f, 0.5f }, SkyKey = { 0.78f, 0.85f, 0.78f, 0.82f, 1.3f, 1f };      // (night 1.3: noon's postExposure, which every light is measured against, went down 0.38 - the night is as it was. The sky's share went up by day when the scene's frozen reflection probe, which had been filling the shade, was put out)
    static float CliArg(string n) { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : float.NaN; }
    static readonly float CliSunKey = CliArg("-sunkey"), CliSkyKey = CliArg("-skykey");
    static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    // The second reference, the real coast (owner, 16 Dec 2026): photographs of Benghazi, Tobruk and El Khoms on Wikimedia Commons, read
    // from the top of the frame to the horizon - clear day 5171BE..8097C7 and 698CB8..A5B0AB, spring haze 909CC0..ADB0BC, sunset
    // 415F83..6F8599..999B8C..C19F79. The sky stays blue aloft to the end and warms only near the horizon. The clock's sun is
    // Benghazi's of 28 April (noon 72 deg, sunrise 06:00, 3 deg at 19:00). Docs/lighting/time-of-day-calibration.md
    // THE CLEAN SKY AND THE DISTANCE (cinematic plan, stage 1; Docs/graphics/cinematic-plan.md). The colours are what the eye should
    // see on the screen, read off the owner's two pictures, and are taken back through the tone curve and the exposure here: so the
    // ground's exposure can be set without the sky going dark with it (the first trial's sunset did)
    public static readonly float[] CleanShare = { 0.8f, 0.92f, 0.93f, 0.95f, 0f, 0.88f }, FarHaze = { 0.0030f, 0.0024f, 0.0026f, 0.0030f, 0f, 0.0026f }, FarStart = { 70f, 80f, 75f, 70f, 80f, 70f }, SkyGain = { 0.95f, 0.98f, 0.95f, 0.95f, 1f, 0.85f }, SkyRise = { 4.2f, 4.2f, 4.2f, 4.2f, 3.2f, 3.4f };
    static readonly float[] SunDisc = { 1f, 1f, 1f, 1f, 1f, 0f };      // (at dawn the light is the glow over the land: no disc before the sun is up)
    static readonly string[] CleanZenith = { "3E7AB8", "4088D4", "3C86D0", "1E5EA4", "0A0F18", "1C3C66" }, CleanHorizon = { "E0D0B8", "CEDCEC", "E0D8C0", "D6BC90", "1E232E", "8C9AA8" }, CleanGlow = { "7A5A3A", "303030", "6A5030", "B4642C", "000000", "B8702C" };
    static readonly System.Collections.Generic.Dictionary<string, Color> hx = new();
    static Color Hx(string h) { if (!hx.TryGetValue(h, out var c)) { ColorUtility.TryParseHtmlString("#" + h, out c); hx[h] = c; } return c; }
    void CleanAir(Vector3 toSun)
    {
        float M(float[] v) => Mathf.Lerp(v[A], v[B], T);
        float g = M(SkyGain) / Mathf.Pow(2f, S.postExposure);
        Vector4 U(string[] v, float w) { var c = Color.Lerp(Hx(v[A]).linear, Hx(v[B]).linear, T); return new Vector4(c.r, c.g, c.b, w); }
        float clean = Rp.Linear ? M(CleanShare) : 0f;
        Vector4 uz = U(CleanZenith, M(SkyRise)), uh = U(CleanHorizon, g), ug = U(CleanGlow, 5f);
        for (int k = 0; k < 2; k++)
        {
            var m = k == 0 ? skyMat : fogMat; if (!m) continue;
            m.SetVector("_AirZenith", uz); m.SetVector("_AirHorizon", uh); m.SetVector("_AirGlow", ug);
            m.SetVector("_AirSun", new Vector4(toSun.x, toSun.y, toSun.z, M(SunDisc)));
        }
        if (skyMat) skyMat.SetFloat("_Clean", clean);
        if (fogMat) fogMat.SetVector("_AirFar", new Vector4(Rp.Linear ? M(FarHaze) : 0f, M(FarStart), 25f, clean));
    }

    void Sky(Vector3 toSun, bool now)
    {
        if (!skyMat) return;
        float az = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg;
        float Rot(int i) => hasAz[i] ? Mathf.Repeat(az - photoAz[i], 360f) : 0f;
        skyMat.SetTexture("_TexA", skyTex[A]); skyMat.SetTexture("_TexB", skyTex[B]);
        skyMat.SetFloat("_RotA", Rot(A)); skyMat.SetFloat("_RotB", Rot(B));
        float e = S.skyExposure * Mathf.Pow(2f, (EvTarget - EvNow));           // (the sky is under the same camera: a moving exposure shows on it too)
        // (in linear space the photograph is read as the light it recorded, not as display values: this exposure puts its mid blue where
        //  it stood, and its clouds and horizon keep the soft steps the 2.2nd power took from them)
        if (Rp.Linear) e = SkyLinear * Mathf.Pow(e, 2.2f);
        skyMat.SetFloat("_ExpA", e); skyMat.SetFloat("_ExpB", e); skyMat.SetFloat("_Blend", A == B ? 0f : T);
        // graded toward the profile's zenith (top) and horizon: only so far as skyGrade, and never past 1.6x
        float lz = Luma(S.zenith), lh = Luma(S.horizon), r = Mathf.Max(0.5f * (lz + lh), 1e-3f);
        Color G(Color c) { var g = Color.Lerp(Color.white, c / r, S.skyGrade); return new Color(Mathf.Min(g.r, 1.6f), Mathf.Min(g.g, 1.6f), Mathf.Min(g.b, 1.6f), 1f) * 0.5f; }
        skyMat.SetColor("_TintTop", G(S.zenith)); skyMat.SetColor("_TintHorizon", G(S.horizon));
        // the reflections and the default reflection probe follow the sky: again when it has visibly changed, at most twice a second
        var key = new Vector4(A * 8 + B, T, e, S.postExposure);
        if (now || (Time.unscaledTime - envAt > 0.5f && (key - envKey).sqrMagnitude > 0.0004f)) { envAt = Time.unscaledTime; envKey = key; if (OldEnv) DynamicGI.UpdateEnvironment(); else DrawEnv(); }
    }

    // The trilight as the ambient probe itself, every frame (16 Dec 2026). The same light as Unity's
    // trilight (the grey card reads within 2 of 255 of it), set directly so that it never waits on an environment update. Sky up, equator round, ground down: f(y) = e + (s - g)/2 y + ((s + g)/2 - e) y^2,
    // 
    // which second-order harmonics hold exactly, gathered over the half sphere a surface sees (2/3 of the first order, 1/4 of the second:
    // a floor sees the horizon too), in Unity's own coefficient order.
    static SphericalHarmonicsL2 Ambient(Color sky, Color equator, Color ground)
    {
        var sh = new SphericalHarmonicsL2(); sky = sky.linear; equator = equator.linear; ground = ground.linear;
        for (int c = 0; c < 3; c++)
        {
            float k = 0.5f * (sky[c] + ground[c]) - equator[c];
            sh[c, 0] = equator[c] + k / 3f; sh[c, 1] = 0.5f * (sky[c] - ground[c]) * (2f / 3f); sh[c, 6] = -k / 24f; sh[c, 8] = -0.125f * k;
        }
        return sh;
    }

    // The sky's reflection, drawn here from the sky's own material (16 Dec 2026). Nothing waits on
    // Unity's own environment update, and the reflection never sees the sun's disc or a bright sky under the horizon. 6 faces of 128 px and their mips, when the sky has visibly changed, at most twice a second.
    // -oldenv puts the old way back.
    public static readonly bool OldEnv = System.Environment.CommandLine.Contains("-oldenv");
    RenderTexture envCube; UnityEngine.Rendering.CommandBuffer envCmd; MaterialPropertyBlock envBlock;
    void DrawEnv()
    {
        if (!envCube)
        {
            envCube = new RenderTexture(128, 128, 0, RenderTextureFormat.ARGBHalf) { name = "Sky reflection", dimension = UnityEngine.Rendering.TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear };
            envCube.Create(); envCmd = new UnityEngine.Rendering.CommandBuffer { name = "Sky reflection" }; envBlock = new MaterialPropertyBlock();
        }
        envCmd.Clear();
        for (int f = 0; f < 6; f++)
        {
            envCmd.SetRenderTarget(envCube, 0, (CubemapFace)f);
            envBlock.SetFloat("_EnvFace", f); envCmd.DrawProcedural(Matrix4x4.identity, skyMat, 0, MeshTopology.Triangles, 3, 1, envBlock);
        }
        envCmd.GenerateMips(envCube); Graphics.ExecuteCommandBuffer(envCmd);
        RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = envCube;
    }

    public static float AmbientGrey = 0.55f, SplitShare = 0.45f;
    public static float SkyLinear = float.IsNaN(CliArg("-skylin")) ? 0.95f : CliArg("-skylin");
    void Air(Color sunCol, Vector3 toSun, float skyScale, float sunG)
    {
        bool pass = fogMat && !NoFogPass;
        RenderSettings.fog = !pass;
        // the far haze for the fallback, from the scattering: Rayleigh + Mie at sea level, 1/km -> 1/m, exponential
        float ext = (S.rayleigh + S.mie) * S.extinction * 1e-3f;
        var skyAir = Color.Lerp(S.horizon, S.zenith, 0.55f) * skyScale;     // (the air away from the sun is lit by the whole dome, not the horizon's glow)
        RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = Mathf.Max(ext, S.fogDensity);
        RenderSettings.fogColor = TimeOfDayProfile.Normalised(S.fogAlbedo) * (Luma(skyAir) * 1.6f + 0.25f * sunG * Luma(sunCol));
        if (!pass) return;
        fogMat.SetVector("_FogParams", new Vector4(S.fogDensity + ext, S.fogFalloff, 0f, S.fogMax));
        float reach = 60f; int steps = GraphicsQuality.Name == "LOW" ? 0 : GraphicsQuality.Name == "ULTRA" ? 16 : 10;
        bool shafts = S.shafts > 0.02f && steps > 0 && S.Elevation > 0.5f;
        if (shafts) fogMat.EnableKeyword("_SHAFTS"); else fogMat.DisableKeyword("_SHAFTS");
        fogMat.SetVector("_FogParams2", new Vector4(S.fogG, S.fogAbsorb, S.shafts, reach));
        fogMat.SetVector("_FogShaftSteps", new Vector4(steps, 0, 0, 0));
        if (Rp.Linear)
        {
            // the same air worked out in gamma units, handed over as linear light: the sun's share is what it adds on the sky's
            var sg = sunCol * (sunG * 0.25f); Vector4 sky = Rp.Lin(skyAir), both = Rp.Lin(skyAir + sg);
            fogMat.SetVector("_FogAlbedo", Rp.Lin(S.fogAlbedo)); fogMat.SetVector("_FogSun", both - sky); fogMat.SetVector("_FogSky", sky);
        }
        else
        {
        fogMat.SetColor("_FogAlbedo", S.fogAlbedo);
        fogMat.SetColor("_FogSun", sunCol * (sunG * 0.25f));                // radiance = albedo x E x HG/(4 pi); E pre-exposed = pi x I, HG here x 4 pi
        fogMat.SetColor("_FogSky", skyAir);
        }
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
