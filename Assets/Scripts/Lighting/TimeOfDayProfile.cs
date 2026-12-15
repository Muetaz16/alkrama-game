using UnityEngine;

// ONE TIME OF DAY, AS DATA (owner's lighting brief, 15 Dec 2026: "no hardcoded runtime overwrites"). Five of these live in
// Resources/Lighting (TOD_Dawn .. TOD_Midnight, made by the editor's TimeOfDayProfileAssets); TimeOfDaySystem blends the two
// either side of the clock and puts the result on the sun, the sky, the air and the grade.
//
// The physical numbers (lux, kelvin, EV100) are kept as the physical numbers. They are turned into the game's light units
// in one place (TimeOfDaySystem.Rendered): the light is PRE-EXPOSED - its illuminance divided by what the camera's exposure
// lets through - so noon at 105 000 lux and the moon at 0.08 lux both land in a range a frame buffer can hold. What
// survives into the picture is what a real camera keeps: the ratio of sun to sky, the colour, the angle, the air.
// (The project is in GAMMA colour space: the units after that conversion are the game's own, calibrated once so noon
//  keeps the sun strength the owner signed off - 1.5 - and every other time follows from the physics.)
[CreateAssetMenu(menuName = "Benghazi/Lighting/Time Of Day Profile", fileName = "TOD_New")]
public class TimeOfDayProfile : ScriptableObject
{
    [Header("When")]
    public string stateName = "NOON";
    [Tooltip("Hours (0-24) the state holds fully; between two states everything blends")] public float windowStart = 12f, windowEnd = 13.5f;

    [Header("Sun (or moon)")]
    [Tooltip("The light's rotation X at the start and the end of the window (elevation, degrees)")] public float sunPitchStart = 82f, sunPitchEnd = 82f;
    [Tooltip("The light's rotation Y (degrees)")] public float sunYaw = 180f;
    [Tooltip("Illuminance at normal incidence, lux")] public float sunLux = 105000f;
    [Tooltip("Correlated colour temperature, K")] public float sunKelvin = 5600f;
    [Tooltip("What the air does to that colour (the brief's hex = Kelvin x tint)")] public Color sunTint = Color.white;
    [Range(0, 1)] public float shadowStrength = 0.93f;

    [Header("Sky and ambient")]
    [Tooltip("Resources/Sky material shown (the photographed sky)")] public string skyResource = "Sky/Sky_NOON";
    [Tooltip("The photograph's exposure (the owner's per-photo calibration: dawn 0.8, noon 0.85, afternoon 0.9, sunset 0.46, night 0.2)")] public float skyExposure = 0.85f;
    [Tooltip("How far the photograph is graded toward the zenith and horizon colours below (0 = as photographed)")] [Range(0, 1)] public float skyGrade = 0.15f;
    [Tooltip("Diffuse sky illuminance on the ground, lux")] public float skyLux = 18000f;
    public Color zenith = new Color(0.33f, 0.5f, 0.78f), horizon = new Color(0.78f, 0.8f, 0.82f), ground = new Color(0.5f, 0.44f, 0.36f);
    [Range(0, 1)] public float groundAlbedo = 0.3f;

    [Header("Volumetric fog (analytic height fog, HeightFogPass)")]
    [Tooltip("Extinction at the fog's base height, per metre")] public float fogBaseDensity = 0.0012f;
    [Tooltip("How fast it thins with height, per metre")] public float fogHeightFalloff = 0.06f;
    [Range(-0.95f, 0.95f)] public float fogAnisotropy = 0.6f;
    public Color fogAlbedo = new Color(0.8f, 0.82f, 0.86f);
    [Range(0, 1)] public float fogAbsorption = 0.1f;
    public float fogMaxDistance = 900f;
    [Tooltip("Strength of the sun's shafts through the shadowed air (0: no ray march)")] [Range(0, 2)] public float lightShafts = 0f;
    [Tooltip("The ground mist banks of TimeOfDay (0-1)")] [Range(0, 1)] public float groundMist = 0f;

    [Header("Atmospheric scattering (the far haze: RenderSettings fog for what the pass does not reach)")]
    [Tooltip("Rayleigh scattering, 1/km at sea level (blue extinction)")] public float rayleigh = 0.0116f;
    [Tooltip("Mie scattering, 1/km (dust and sea salt)")] public float mie = 0.021f;
    [Tooltip("Multiplier on the total extinction")] public float extinction = 1f;

    [Header("Exposure")]
    [Tooltip("The brief's EV100 for this state (kept for the record and the -todmanual test)")] public float briefEV100 = 14.8f;
    [Tooltip("Stops under the incident-meter reading (artistic: dawn and dusk kept a little under)")] public float exposureCompensation = 0f;
    [Tooltip("The camera's exposure range: the meter is clamped to it (night stays dark because the lens cannot open further)")] public float evMin = 8f, evMax = 16f;
    [Tooltip("Stops on everything, lights and emissives alike (the game's fires and lamps are in fixed units)")] public float postExposure = 0f;

    [Header("Grade")]
    public float contrast = 11f;
    [Tooltip("Hue of the shadows' lift (only the hue is used, scaled by gradeStrength)")] public Color lift = new Color(0.075f, 0.086f, 0.11f);
    public float liftOffset = 0.02f;
    public Color gamma = new Color(0.494f, 0.478f, 0.459f);
    public float gammaOffset = 0f;
    public Color gain = new Color(0.89f, 0.76f, 0.62f);
    public float gainOffset = 0f;
    [Range(0, 1)] public float gradeStrength = 0.3f;
    public float saturation = -9f;
    public Color splitShadows = new Color(0.48f, 0.5f, 0.55f), splitHighlights = new Color(0.53f, 0.51f, 0.48f);
    [Tooltip("White balance temperature over the scene's PostFX (+5 there, warm): negative is cooler")] public float whiteBalance = 0f;
    public float whiteBalanceTint = 0f;
    [Tooltip("The bloom's colour (the scene's PostFX had it warm at every hour)")] public Color bloomTint = Color.white;

    [Header("SSAO (URP renderer feature)")]
    public float ssaoRadius = 0.85f, ssaoIntensity = 1.45f;
    [Range(0, 1)] public float ssaoDirect = 0.45f;

    [Header("First-person weapon light (ViewModelLightingRig)")]
    [Tooltip("Rim from the sun's side, x the key's strength")] [Range(0, 2)] public float rim = 0.65f;
    [Tooltip("Floor under the key when the sun is behind the gun (0-1)")] [Range(0, 1)] public float keyFloor = 0.5f;

    public float KeyHour => Mid(windowStart, windowEnd);
    public static float Mid(float a, float b) { if (b < a) b += 24f; return Mathf.Repeat((a + b) * 0.5f, 24f); }

    // ---------------------------------------------------------------------------------------------------------------
    // THE FIVE, AS THE BRIEF GIVES THEM. Where it gives a number it is used; where it gives none the value is the one
    // the owner signed off in TimeOfDay / LookStandard, so nothing he approved moves without a reason. Used by the editor
    // to write the assets, and at run time only if an asset is missing (with a warning in the log).
    public static readonly string[] Names = { "DAWN", "NOON", "AFTERNOON", "SUNSET", "MIDNIGHT" };
    public static TimeOfDayProfile Defaults(int i)
    {
        var p = CreateInstance<TimeOfDayProfile>();
        p.name = "TOD_" + Names[i]; p.stateName = Names[i]; p.skyResource = "Sky/Sky_" + Names[i];
        switch (i)
        {
            // SECOND PASS (owner, 15 Dec 2026, evening: "it looks like Mars"; his reference: a steel-blue dawn, neutral weathered
            // concrete, pale silver-gold only at the horizon). Measured on his five screenshots against the reference, the
            // middle 60% of the frame without the HUD: saturation 0.39-0.45 against 0.19 (night 0.97, pure blue); the
            // mid-tones red-brown (dawn #5F463D, R-B +0.13) against neutral #55555A; the highlights' R-B +0.19 to +0.23
            // against +0.05; noon's shadows crushed to #000107 against #151A1F; sunset's median brightness 0.10 against
            // 0.30. The causes, in order: suns of 2000-2400 K with the brief's orange hexes, multiplied in gamma space onto
            // sandstone albedo; amber gains; a saturation of only -6 to -10; and under all of it the scene's PostFX asset
            // (+5 white balance, its highlights tinted 1.07/1/0.90, a warm bloom) which nothing overrode. So: the sun's
            // colour is the brief's KELVIN as a label, the hex what the eye sees through coastal air (pale gold, copper -
            // never red); the ambient's horizon and ground neutral; the gain a pale silver; saturation about twice as low;
            // the lift held off black; the white balance, the split highlights and the bloom tint per time (below).
            case 0:     // DAWN 05:30-06:30
                p.windowStart = 5.5f; p.windowEnd = 6.5f; p.sunPitchStart = 4.8f; p.sunPitchEnd = 6.5f; p.sunYaw = 82f;
                p.sunLux = 2200f; p.sunKelvin = 2750f; p.SetTintFor(Hex("FFDDB8")); p.shadowStrength = 0.8f;      // (#FFB866 at 2400 K first: the whole street orange)
                p.skyLux = 900f; p.zenith = Hex("1D2B44"); p.horizon = Hex("E3C9AF"); p.ground = Hex("4A4744"); p.groundAlbedo = 0.25f;     // (horizon #E89A5E, ground #3A3029 first)
                p.skyExposure = 0.8f; p.skyGrade = 0.6f;
                p.fogBaseDensity = 0.0018f; p.fogHeightFalloff = 0.09f; p.fogAnisotropy = 0.72f; p.fogAlbedo = Hex("C8CDD6");      // (0.0028 first: the far city washed white) p.fogAbsorption = 0.05f; p.fogMaxDistance = 700f;
                p.lightShafts = 1.0f; p.groundMist = 1f;
                p.rayleigh = 0.0116f; p.mie = 0.042f; p.extinction = 1.4f;              // coastal dew: twice the Mie of a dry noon
                p.briefEV100 = 10.8f; p.exposureCompensation = 0.6f; p.evMin = 6f; p.evMax = 13f; p.postExposure = 0.27f;     // (the meter less 0.1 tried: grey and washed, median 0.60)
                p.contrast = 10f; p.lift = Hex("161C26"); p.liftOffset = 0.035f; p.gamma = Hex("7A7977"); p.gain = Hex("E6DACB"); p.gradeStrength = 0.2f; p.saturation = -12f;
                p.splitShadows = new Color(0.46f, 0.5f, 0.57f); p.splitHighlights = new Color(0.52f, 0.51f, 0.49f);
                p.whiteBalance = -3f; p.bloomTint = new Color(0.97f, 0.98f, 1f);
                p.rim = 0.9f; p.keyFloor = 0.6f;
                break;
            case 1:     // NOON 12:00-13:30
                p.windowStart = 12f; p.windowEnd = 13.5f; p.sunPitchStart = 82f; p.sunPitchEnd = 82f; p.sunYaw = 180f;
                p.sunLux = 105000f; p.sunKelvin = 5600f; p.SetTintFor(Hex("FFF8F0")); p.shadowStrength = 0.93f;
                p.skyLux = 18000f; p.skyExposure = 0.85f; p.skyGrade = 0.1f; p.zenith = Hex("4A78B8"); p.horizon = Hex("C9D3DC"); p.ground = Hex("8A8274"); p.groundAlbedo = 0.32f;
                p.fogBaseDensity = 0.0009f; p.fogHeightFalloff = 0.045f; p.fogAnisotropy = 0.55f; p.fogAlbedo = Hex("C6CDD6"); p.fogAbsorption = 0.12f; p.fogMaxDistance = 1000f;
                p.lightShafts = 0f; p.groundMist = 0f;
                p.rayleigh = 0.0116f; p.mie = 0.021f; p.extinction = 1f;
                p.briefEV100 = 14.5f; p.exposureCompensation = 0f; p.evMin = 10f; p.evMax = 16f; p.postExposure = 0.02f;
                p.contrast = 11f; p.lift = Hex("161C26"); p.liftOffset = 0.02f; p.gamma = Hex("7A7977"); p.gain = Hex("F2F0EC"); p.gradeStrength = 0.2f; p.saturation = -9f;     // (contrast 13, lift offset 0 first: the shade crushed to black)
                p.splitShadows = new Color(0.48f, 0.5f, 0.55f); p.splitHighlights = new Color(0.51f, 0.5f, 0.49f);
                p.whiteBalance = -2f; p.bloomTint = Color.white;
                p.rim = 0.45f; p.keyFloor = 0.4f;
                break;
            case 2:     // LATE AFTERNOON 16:30-18:00
                p.windowStart = 16.5f; p.windowEnd = 18f; p.sunPitchStart = 20f; p.sunPitchEnd = 20f; p.sunYaw = 245f;
                p.sunLux = 35000f; p.sunKelvin = 3800f; p.SetTintFor(Hex("FFD3A4")); p.shadowStrength = 0.92f;     // golden, not orange (#FFAE59 first: Mars; #FFDCB6 then: daylight-cool)
                p.skyLux = 9000f; p.skyExposure = 0.9f; p.skyGrade = 0.2f; p.zenith = Hex("3F6BA6"); p.horizon = Hex("D9D0C2"); p.ground = Hex("77716A"); p.groundAlbedo = 0.3f;
                p.fogBaseDensity = 0.0016f; p.fogHeightFalloff = 0.06f; p.fogAnisotropy = 0.65f; p.fogAlbedo = Hex("CFCCC6"); p.fogAbsorption = 0.1f; p.fogMaxDistance = 900f;
                p.lightShafts = 0.5f; p.groundMist = 0f;
                p.rayleigh = 0.0116f; p.mie = 0.028f; p.extinction = 1.1f;
                p.briefEV100 = 12.6f; p.exposureCompensation = 0.4f; p.evMin = 9f; p.evMax = 15f; p.postExposure = 0.12f;
                p.contrast = 11f; p.lift = Hex("161C26"); p.liftOffset = 0.03f; p.gamma = Hex("7A7977"); p.gain = Hex("EED7BA"); p.gradeStrength = 0.2f; p.saturation = -9f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.55f); p.splitHighlights = new Color(0.53f, 0.51f, 0.48f);
                p.whiteBalance = 3f; p.bloomTint = new Color(1f, 0.97f, 0.93f);      // (-1 first: the highlights neutral, R-B -0.01)
                p.rim = 0.7f; p.keyFloor = 0.5f;
                break;
            case 3:     // SUNSET 18:30-19:30
                p.windowStart = 18.5f; p.windowEnd = 19.5f; p.sunPitchStart = 2.2f; p.sunPitchEnd = 2.2f; p.sunYaw = 272f;
                p.sunLux = 4200f; p.sunKelvin = 2200f; p.SetTintFor(Hex("FFB884")); p.shadowStrength = 0.85f;     // copper, not red (#FF5E2B at 2000 K first)
                // (the horizon, ground and albedo here were lost behind a comment on the line above: sunset drew noon's)
                p.skyLux = 900f; p.skyExposure = 0.46f; p.skyGrade = 0.1f; p.zenith = Hex("2C3649"); p.horizon = Hex("C9A084"); p.ground = Hex("4A4540"); p.groundAlbedo = 0.25f;
                p.fogBaseDensity = 0.0022f; p.fogHeightFalloff = 0.07f; p.fogAnisotropy = 0.75f; p.fogAlbedo = Hex("D0C0B4"); p.fogAbsorption = 0.08f; p.fogMaxDistance = 800f;
                p.lightShafts = 0.9f; p.groundMist = 0.3f;
                p.rayleigh = 0.0116f; p.mie = 0.035f; p.extinction = 1.25f;
                p.briefEV100 = 9.6f; p.exposureCompensation = 0.2f; p.evMin = 6f; p.evMax = 13f; p.postExposure = 0.25f;      // (0.5 first: median 0.10; the meter less 0.6 tried: grey haze, 0.44)
                p.contrast = 10f; p.lift = Hex("161C26"); p.liftOffset = 0.035f; p.gamma = Hex("7A7977"); p.gain = Hex("EBD0B4"); p.gradeStrength = 0.2f; p.saturation = -8f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.54f); p.splitHighlights = new Color(0.52f, 0.5f, 0.48f);
                p.whiteBalance = 0f; p.bloomTint = new Color(1f, 0.96f, 0.92f);
                p.rim = 1.0f; p.keyFloor = 0.6f;
                break;
            default:    // MIDNIGHT 23:30-01:30
                p.windowStart = 23.5f; p.windowEnd = 1.5f; p.sunPitchStart = 42f; p.sunPitchEnd = 42f; p.sunYaw = 135f;
                p.sunLux = 0.08f; p.sunKelvin = 4800f; p.SetTintFor(Hex("B8C6DE")); p.shadowStrength = 0.75f;      // silver-blue (#4E658C first: everything one pure blue)
                p.skyLux = 0.012f; p.zenith = Hex("0A0D15"); p.horizon = Hex("1E232E"); p.ground = Hex("0E0F11"); p.groundAlbedo = 0.2f;
                p.skyExposure = 0.2f; p.skyGrade = 0.25f;
                p.fogBaseDensity = 0.0018f; p.fogHeightFalloff = 0.07f; p.fogAnisotropy = 0.5f; p.fogAlbedo = Hex("9AA3B2"); p.fogAbsorption = 0.2f; p.fogMaxDistance = 600f;
                p.lightShafts = 0f; p.groundMist = 0.15f;
                p.rayleigh = 0.0116f; p.mie = 0.025f; p.extinction = 1.1f;
                // the brief's EV 4.2 with 0.08 lux is nine stops under: black. The meter reads -4.9; the lens stops at -3.5 -
                // the stops it cannot open are what keep the night a night (-4 tried: as bright as the dawn)
                p.briefEV100 = 4.2f; p.exposureCompensation = 0f; p.evMin = -3.5f; p.evMax = 6f; p.postExposure = 1.47f;
                p.contrast = 8f; p.lift = Hex("141A26"); p.liftOffset = 0.02f; p.gamma = Hex("75797F"); p.gain = Hex("D5DCE8"); p.gradeStrength = 0.12f; p.saturation = -24f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.54f); p.splitHighlights = new Color(0.5f, 0.5f, 0.51f);
                p.whiteBalance = 0f; p.bloomTint = new Color(0.94f, 0.96f, 1f);
                p.rim = 0.6f; p.keyFloor = 0.5f;
                break;
        }
        return p;
    }

    // the brief gives the light's colour as a hex: kept as Kelvin x tint, so the Kelvin is the physics and the tint is the air
    public void SetTintFor(Color want)
    {
        var k = Mathf.CorrelatedColorTemperatureToRGB(sunKelvin); var w = Normalised(want);
        var t = new Color(w.r / Mathf.Max(k.r, 1e-3f), w.g / Mathf.Max(k.g, 1e-3f), w.b / Mathf.Max(k.b, 1e-3f));
        sunTint = Normalised(t);
    }
    public Color SunColour => Normalised(Mathf.CorrelatedColorTemperatureToRGB(sunKelvin) * sunTint);
    public static Color Normalised(Color c) { float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); return m > 1e-5f ? new Color(c.r / m, c.g / m, c.b / m, 1f) : Color.white; }
    public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
}
