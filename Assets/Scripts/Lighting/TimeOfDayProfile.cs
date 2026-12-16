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
    [Tooltip("The light's colour as the brief gives it: a light's CHROMATICITY, linear (what a colour meter reads at the source). " +
             "The project is in gamma colour space, so it is encoded once (x^(1/2.2)) before it multiplies the gamma-encoded albedo - " +
             "taken raw, #FFAF5E / #FF6A33 / #4B628A were the 'Mars' and the all-blue night of the first passes")] public Color sunHex = Color.white;
    [Range(0, 1)] public float shadowStrength = 0.93f;
    [Tooltip("The sun's shadow depth bias (URP units; the owner's pipeline value 0.7)")] public float shadowBias = 0.7f;
    [Tooltip("The sun's shadow normal bias (the owner's pipeline value 0.45)")] public float shadowNormalBias = 0.45f;
    [Tooltip("The sun's shadow near plane, m")] public float shadowNearPlane = 0.2f;
    [Tooltip("The sun's light bounced off the ground (TimeOfDay's bounce light), x")] [Range(0, 2)] public float indirectBounce = 1f;

    [Header("Blend")]
    [Tooltip("The shape of the way INTO this state from the one before (0..1 -> 0..1); the default eases in and out")]
    public AnimationCurve blendIn = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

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
    [Tooltip("Heat shimmer over the far ground (0-1): the air over hot asphalt at noon")] [Range(0, 1)] public float heatShimmer = 0f;

    [Header("Surfaces")]
    [Tooltip("Coastal dew on the ground (0-1): the street's smoothness raised toward wet (EnvironmentDetailNormalMapper)")] [Range(0, 1)] public float dew = 0f;
    [Tooltip("Dew and condensation on the guns: smoothness x (1 + this) (TacticalWeaponPBRController)")] [Range(0, 1)] public float weaponWetness = 0f;
    [Tooltip("The detail normals' strength, x (the sun's angle scales it again: a grazing sun shows more relief)")] [Range(0, 2)] public float detailRelief = 1f;

    [Header("Atmospheric scattering (the far haze: RenderSettings fog for what the pass does not reach)")]
    [Tooltip("Rayleigh scattering, 1/km at sea level (blue extinction)")] public float rayleigh = 0.0116f;
    [Tooltip("Mie scattering, 1/km (dust and sea salt)")] public float mie = 0.021f;
    [Tooltip("Multiplier on the total extinction")] public float extinction = 1f;

    [Header("Exposure")]
    [Tooltip("The brief's EV100 for this state (kept for the record and the -todmanual test)")] public float briefEV100 = 14.8f;
    [Tooltip("Stops under the incident-meter reading (artistic: dawn and dusk kept a little under)")] public float exposureCompensation = 0f;
    [Tooltip("The camera's exposure range: the meter is clamped to it (night stays dark because the lens cannot open further)")] public float evMin = 8f, evMax = 16f;
    [Tooltip("Stops on everything, lights and emissives alike (the game's fires and lamps are in fixed units)")] public float postExposure = 0f;
    [Tooltip("Seconds the camera takes (time constant) going into the light / into the dark")] public float adaptToLight = 0.4f, adaptToDark = 0.8f;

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
    [Tooltip("The shadows' colour (ShadowsMidtonesHighlights): only its hue, toward it by shadowsTintStrength - the deep shade cool slate, never brown")]
    public Color shadowsTint = new Color(0.075f, 0.09f, 0.125f);
    [Range(0, 1)] public float shadowsTintStrength = 0.15f;

    [Header("Lens (physical camera)")]
    [Tooltip("f-number, for the depth of field")] public float aperture = 2.8f;
    [Tooltip("Focal length, mm, for the depth of field only: the game's field of view is the owner's and stays")] public float focalLength = 35f;
    [Tooltip("Depth of field on the world (off: the gun is drawn by its own overlay camera after the world, and URP's depth of field would read the world's depth under it and blur the gun)")]
    public bool depthOfField = false;
    public float focusDistance = 15f;
    public float bloomIntensity = 0.15f, bloomThreshold = 0.95f;
    [Range(0, 2)] public float lensDirt = 0.5f;

    [Header("SSAO (URP renderer feature)")]
    public float ssaoRadius = 0.75f, ssaoIntensity = 1.35f;
    [Range(0, 1)] public float ssaoDirect = 0.42f;

    [Header("First-person weapon light (ViewModelLightingRig)")]
    [Tooltip("Rim from the sun's side, x the key's strength")] [Range(0, 2)] public float rim = 0.65f;
    [Tooltip("Floor under the key when the sun is behind the gun (0-1)")] [Range(0, 1)] public float keyFloor = 0.5f;

    [Tooltip("The hour a mission at this time starts at, and the T key goes to (-1: the middle of the window)")] public float keyHour = -1f;
    public float KeyHour => keyHour >= 0f ? keyHour : Mid(windowStart, windowEnd);
    public static float Mid(float a, float b) { if (b < a) b += 24f; return Mathf.Repeat((a + b) * 0.5f, 24f); }

    // ---------------------------------------------------------------------------------------------------------------
    // THE FIVE, AS THE BRIEF GIVES THEM. Where it gives a number it is used; where it gives none the value is the one
    // the owner signed off in TimeOfDay / LookStandard, so nothing he approved moves without a reason. Used by the editor
    // to write the assets, and at run time only if an asset is missing (with a warning in the log).
    public static readonly string[] Names = { "DAWN", "NOON", "AFTERNOON", "SUNSET", "MIDNIGHT", "FAJR" };
    public static TimeOfDayProfile Defaults(int i)
    {
        var p = CreateInstance<TimeOfDayProfile>();
        p.name = "TOD_" + Names[i]; p.stateName = Names[i]; p.skyResource = "Sky/Sky_" + Names[i];
        // values every time shares (the owner's third brief, 15 Dec 2026 night): ACES; lift a cool slate #121620 held 0.015 off
        // black, gamma a neutral weathered concrete #787775, gain pale daylight gold #E5D5C0 - each as the HUE of its
        // trackball, toward it by gradeStrength; the deep shade #131720 (ShadowsMidtonesHighlights); SSAO 0.75 m / 1.35 /
        // 0.42 direct; bloom 0.15 over 0.95 with a lens dirt; the fog's phase 0.72-0.78 forward
        p.lift = Hex("121620"); p.liftOffset = 0.015f; p.gainOffset = i == 4 ? 0f : 0.05f;     // (graphics roadmap, 16 Dec 2026: the day's whites 5 % further up - 0.00 % clipped before. The lift stays at the brief's 0.015: at 0 the frames crushed 5-9 % to black, over the brief's 1 %)
        p.gamma = Hex("787775"); p.gain = Hex("E5D5C0"); p.shadowsTint = Hex("131720");
        p.ssaoRadius = 0.5f; p.ssaoIntensity = 1.1f; p.ssaoDirect = 0.15f;     // (the brief's 0.75 / 1.35 / 0.42 first: whole walls, cars and backs in shade went black, 16 Dec 2026)
        p.bloomIntensity = 0.15f; p.bloomThreshold = 0.95f; p.lensDirt = 0.5f;
        switch (i)
        {
            // SECOND PASS (owner, 15 Dec 2026, evening: "it looks like Mars"; his reference: a steel-blue dawn, neutral weathered
            // concrete, pale silver-gold only at the horizon). Measured on his five screenshots against the reference, the
            // middle 60% of the frame without the HUD: saturation 0.39-0.45 against 0.19 (night 0.97, pure blue); the
            // mid-tones red-brown (dawn #5F463D, R-B +0.13) against neutral #55555A; the highlights' R-B +0.19 to +0.23
            // against +0.05; noon's shadows crushed to #000107 against #151A1F; sunset's median brightness 0.10 against
            // 0.30. The causes, in order: the brief's orange hexes taken raw in gamma space onto sandstone albedo; amber
            // gains; a saturation of only -6 to -10; and under all of it the scene's PostFX asset (+5 white balance, warm
            // highlights and bloom) which nothing overrode. THIRD PASS: the brief's hexes are kept as what they are - a
            // light's chromaticity - and encoded for gamma space (TimeOfDayProfile.Encode), which lands them where the
            // second pass measured its way to; the ambient's horizon and ground stay neutral; saturation about twice as low.
            case 0:     // DAWN 05:30-06:30
                p.windowStart = 6f; p.windowEnd = 6.4f;      // (owner, 16 Dec 2026: this light is a quarter hour after sunrise - 05:57 in a Benghazi summer - so 06:12)
                 p.sunPitchStart = 4.8f; p.sunPitchEnd = 6.2f; p.sunYaw = 82.5f;
                p.sunLux = 2400f; p.sunKelvin = 2800f; p.sunHex = Hex("FFC88A"); p.shadowStrength = 0.8f;
                p.skyLux = 900f; p.zenith = Hex("162338"); p.horizon = Hex("EAD1B2"); p.ground = Hex("4A4744"); p.groundAlbedo = 0.25f;
                p.skyExposure = 0.8f; p.skyGrade = 0.6f;
                // (0.0028 first: the far city washed white)
                p.fogBaseDensity = 0.0018f; p.fogHeightFalloff = 0.09f; p.fogAnisotropy = 0.76f; p.fogAlbedo = Hex("C8CDD6");
                p.fogAbsorption = 0.05f; p.fogMaxDistance = 700f;      // (these two stood behind the comment above until the third pass: the dawn drew the class defaults)
                p.lightShafts = 1.0f; p.groundMist = 1f; p.dew = 0.55f; p.weaponWetness = 0.35f;
                p.rayleigh = 0.0116f; p.mie = 0.042f; p.extinction = 1.4f;              // coastal dew: twice the Mie of a dry noon
                p.briefEV100 = 10.6f; p.exposureCompensation = 0.6f; p.evMin = 6f; p.evMax = 13f; p.postExposure = 0.27f;     // (the meter less 0.1 tried: grey and washed, median 0.60)
                p.contrast = 10f; p.gradeStrength = 0.2f; p.saturation = -12f; p.shadowsTintStrength = 0.18f;
                p.splitShadows = new Color(0.46f, 0.5f, 0.57f); p.splitHighlights = new Color(0.52f, 0.51f, 0.49f);
                p.whiteBalance = -3f; p.bloomTint = new Color(0.97f, 0.98f, 1f); p.lensDirt = 0.7f;
                p.rim = 0.9f; p.keyFloor = 0.6f;
                break;
            case 1:     // NOON 12:00-13:30
                p.windowStart = 12.2f; p.windowEnd = 13.2f; p.sunPitchStart = 81.3f; p.sunPitchEnd = 81.3f;      // (owner, 16 Dec 2026: noon is the sun at its highest and brightest - solar noon 12:42 at 20.07 E, UTC+2)
                 p.sunYaw = 180f;
                p.sunLux = 105000f; p.sunKelvin = 5600f; p.sunHex = Hex("FFFFFF"); p.shadowStrength = 0.93f;
                p.skyLux = 18000f; p.skyExposure = 0.85f; p.skyGrade = 0.1f; p.zenith = Hex("4A78B8"); p.horizon = Hex("C9D3DC"); p.ground = Hex("8A8274"); p.groundAlbedo = 0.32f;
                p.fogBaseDensity = 0.0009f; p.fogHeightFalloff = 0.045f; p.fogAnisotropy = 0.72f; p.fogAlbedo = Hex("C6CDD6"); p.fogAbsorption = 0.12f; p.fogMaxDistance = 1000f;
                p.lightShafts = 0f; p.groundMist = 0f; p.heatShimmer = 1f;
                p.rayleigh = 0.0116f; p.mie = 0.021f; p.extinction = 1f;
                p.briefEV100 = 14.8f; p.exposureCompensation = -0.2f; p.evMin = 10f; p.evMax = 16f; p.postExposure = 0.02f;
                p.contrast = 11f; p.gradeStrength = 0.2f; p.saturation = -9f; p.shadowsTintStrength = 0.15f;     // (contrast 13, lift offset 0 first: the shade crushed to black)
                p.splitShadows = new Color(0.48f, 0.5f, 0.55f); p.splitHighlights = new Color(0.51f, 0.5f, 0.49f);
                p.whiteBalance = -2f; p.bloomTint = Color.white;
                p.rim = 0.45f; p.keyFloor = 0.4f;
                break;
            case 2:     // LATE AFTERNOON 16:30-18:00
                p.windowStart = 16.5f; p.windowEnd = 18f; p.sunPitchStart = 20f; p.sunPitchEnd = 20f; p.sunYaw = 245f;
                p.sunLux = 34000f; p.sunKelvin = 3700f; p.sunHex = Hex("FFAF5E"); p.shadowStrength = 0.92f;
                p.skyLux = 9000f; p.skyExposure = 0.9f; p.skyGrade = 0.2f; p.zenith = Hex("3F6BA6"); p.horizon = Hex("D9D0C2"); p.ground = Hex("77716A"); p.groundAlbedo = 0.3f;
                p.fogBaseDensity = 0.0016f; p.fogHeightFalloff = 0.06f; p.fogAnisotropy = 0.74f; p.fogAlbedo = Hex("CFCCC6"); p.fogAbsorption = 0.1f; p.fogMaxDistance = 900f;
                p.lightShafts = 0.5f; p.groundMist = 0f; p.heatShimmer = 0.35f;
                p.rayleigh = 0.0116f; p.mie = 0.028f; p.extinction = 1.1f;
                p.briefEV100 = 12.6f; p.exposureCompensation = 0.4f; p.evMin = 9f; p.evMax = 15f; p.postExposure = 0.12f;
                p.contrast = 11f; p.gradeStrength = 0.2f; p.saturation = -9f; p.shadowsTintStrength = 0.15f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.55f); p.splitHighlights = new Color(0.53f, 0.51f, 0.48f);
                p.whiteBalance = 3f; p.bloomTint = new Color(1f, 0.97f, 0.93f);      // (-1 first: the highlights neutral, R-B -0.01)
                p.rim = 0.7f; p.keyFloor = 0.5f;
                break;
            case 3:     // SUNSET 18:30-19:30
                p.windowStart = 18.5f; p.windowEnd = 19.5f; p.sunPitchStart = 2.2f; p.sunPitchEnd = 2.2f; p.sunYaw = 275f;
                p.sunLux = 3800f; p.sunKelvin = 2150f; p.sunHex = Hex("FF6A33"); p.shadowStrength = 0.85f;
                // (the horizon, ground and albedo here were lost behind a comment on the line above in the first pass: sunset drew noon's)
                p.skyLux = 900f; p.skyExposure = 0.46f; p.skyGrade = 0.1f; p.zenith = Hex("2C3649"); p.horizon = Hex("C9A084"); p.ground = Hex("4A4540"); p.groundAlbedo = 0.25f;
                p.fogBaseDensity = 0.0022f; p.fogHeightFalloff = 0.07f; p.fogAnisotropy = 0.78f; p.fogAlbedo = Hex("D0C0B4"); p.fogAbsorption = 0.08f; p.fogMaxDistance = 800f;
                p.lightShafts = 0.9f; p.groundMist = 0.3f; p.dew = 0.15f; p.weaponWetness = 0.1f;
                p.rayleigh = 0.0116f; p.mie = 0.035f; p.extinction = 1.25f;
                p.briefEV100 = 9.6f; p.exposureCompensation = 0.2f; p.evMin = 6f; p.evMax = 13f; p.postExposure = 0.25f;      // (0.5 first: median 0.10; the meter less 0.6 tried: grey haze, 0.44)
                p.contrast = 10f; p.gradeStrength = 0.2f; p.saturation = -8f; p.shadowsTintStrength = 0.12f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.54f); p.splitHighlights = new Color(0.52f, 0.5f, 0.48f);
                p.whiteBalance = 0f; p.bloomTint = new Color(1f, 0.96f, 0.92f); p.lensDirt = 0.7f;
                p.rim = 1.0f; p.keyFloor = 0.6f;
                break;
            case 5:     // DAWN, first light (owner, 16 Dec 2026: the hour every stage begins at). 05:30, the sun 27 minutes under the horizon
                // (05:57): the light is the glow over the land to the east, broad and weak, and the whole blue sky; the clock runs on into
                // the sunrise by itself at 06:00. The lamps of the night still burn (TimeOfDay.NightShare)
                p.windowStart = 5.35f; p.windowEnd = 5.65f; p.keyHour = 5.5f; p.sunPitchStart = 9f; p.sunPitchEnd = 8f; p.sunYaw = 82.5f;
                p.sunLux = 35f; p.sunKelvin = 4600f; p.sunHex = Hex("DCAA98"); p.shadowStrength = 0.35f; p.indirectBounce = 1f;
                p.skyLux = 140f; p.zenith = Hex("6C7A96"); p.horizon = Hex("92939E"); p.ground = Hex("4A484C"); p.groundAlbedo = 0.28f;      // (a zenith as dark as the sky looks left the paving black, darker than at night)
                p.skyResource = "Sky/Sky_DAWN"; p.skyExposure = 0.34f; p.skyGrade = 0.6f;
                p.fogBaseDensity = 0.0013f; p.fogHeightFalloff = 0.09f; p.fogAnisotropy = 0.7f; p.fogAlbedo = Hex("A6ACB8"); p.fogAbsorption = 0.08f; p.fogMaxDistance = 700f;
                p.lightShafts = 0f; p.groundMist = 0.25f; p.dew = 0.5f; p.weaponWetness = 0.35f; p.rayleigh = 0.0116f; p.mie = 0.036f; p.extinction = 1.3f;
                p.briefEV100 = 6.9f; p.exposureCompensation = 1.3f; p.evMin = 3f; p.evMax = 9f; p.postExposure = 0.25f;
                p.contrast = 2f; p.gradeStrength = 0.15f; p.saturation = -12f; p.shadowsTintStrength = 0.12f; p.bloomThreshold = 1.2f; p.bloomIntensity = 0.25f;
                p.splitShadows = new Color(0.46f, 0.49f, 0.56f); p.splitHighlights = new Color(0.53f, 0.5f, 0.5f);
                p.whiteBalance = -3f; p.bloomTint = new Color(0.97f, 0.97f, 1f); p.rim = 0.8f; p.keyFloor = 0.6f;
                break;
            default:    // MIDNIGHT 23:30-01:30
                p.windowStart = 21f; p.windowEnd = 5f; p.keyHour = 4.5f;      // (owner, 16 Dec 2026: the night is the raid hour, 04:00-05:00; dark from 21:00)
                 p.sunPitchStart = 45f; p.sunPitchEnd = 45f; p.sunYaw = 145f;
                p.sunLux = 0.12f; p.sunKelvin = 4800f; p.sunHex = Hex("4B628A"); p.shadowStrength = 0.75f;
                p.skyLux = 0.012f; p.zenith = Hex("080D15"); p.horizon = Hex("1E232E"); p.ground = Hex("0E0F11"); p.groundAlbedo = 0.2f;
                p.skyExposure = 0.2f; p.skyGrade = 0.25f;
                p.fogBaseDensity = 0.0018f; p.fogHeightFalloff = 0.07f; p.fogAnisotropy = 0.72f; p.fogAlbedo = Hex("9AA3B2"); p.fogAbsorption = 0.2f; p.fogMaxDistance = 600f;
                p.lightShafts = 0f; p.groundMist = 0.15f; p.dew = 0.4f; p.weaponWetness = 0.35f;
                p.rayleigh = 0.0116f; p.mie = 0.025f; p.extinction = 1.1f;
                // the brief's EV 4.2 with 0.12 lux is eight stops under: black. The meter reads -4.3; the lens stops at -3.5 -
                // the stops it cannot open are what keep the night a night (-4 tried: as bright as the dawn)
                p.briefEV100 = 4.2f; p.exposureCompensation = 0f; p.evMin = -3.5f; p.evMax = 6f; p.postExposure = 1.47f;
                p.contrast = 8f; p.gradeStrength = 0.06f; p.saturation = -24f; p.shadowsTintStrength = 0.08f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.54f); p.splitHighlights = new Color(0.5f, 0.5f, 0.51f);
                p.whiteBalance = 0f; p.bloomTint = new Color(0.94f, 0.96f, 1f);
                p.rim = 0.6f; p.keyFloor = 0.5f;
                break;
        }
        if (i < 4) FourTimesBrief(p, i);
        if (i < 4) p.postExposure = new[] { 0.05f, -0.1f, -0.05f, 0.1f }[i];      // (cinematic plan, stage 1, 16 Dec 2026: as the assets stand, under TimeOfDaySystem's clean sky)
        return p;
    }

    // THE FOUR TIMES (owner's brief, 15 Dec 2026, night: dawn 06:15, noon 12:30, late afternoon 16:30, sunset 18:45, against his
    // two reference shots). Over the values above, which stay the record of the earlier passes:
    //  - the sun's colour from the brief's Kelvin (dawn 3,300, noon 5,900, afternoon 4,500, sunset 2,900): the hex is the
    //    Kelvin's own linear colour, so the sun is the black body encoded for gamma space and nothing else
    //  - its height for a Benghazi summer (32.1 N; a sunset at 18:45 is June-July): the noon sun cannot stand above 81.3 there,
    //    and 83.5 was more than the sky allows - 72; the late afternoon from 29 at 16:30 down to 16 at 18:00 (so 18:00-18:30
    //    falls 12 degrees, not 18); the sunset 4 at 18:30 to 1.5 at 19:30 (3.4 at 18:45)
    //  - the air where the wall keeps half its contrast, ln 2 / extinction: dawn 580 m (450-700), noon 1.44 km (1.2-1.8),
    //    afternoon 1.2 km (1.0-1.5), sunset 815 m (700-1,000); the fog's colour the horizon's of each time
    //  - the shade filled by the sky and the ground's bounce, not by lifting black: the low suns' sky lux and bounce up
    //  - saturation 0.9 / 1.0 / 1.05 / 1.08 and the split tones of the brief's table; bloom over 1.2 at 0.25 (only the sun's
    //    disc, fire and the muzzle flash pass 1.2 in this range)
    static void FourTimesBrief(TimeOfDayProfile p, int i)
    {
        p.bloomThreshold = 1.2f; p.bloomIntensity = 0.25f;
        switch (i)
        {
            case 0:     // DAWN: from the land, behind the city
                p.sunKelvin = 3300f; p.skyLux = 1450f; p.indirectBounce = 1.3f; p.shadowStrength = 0.72f;      // (grey card: 1,300 lux of sky -> 1.54 stops, 1,450 -> 1.18; the brief 1.0-1.5)
                p.groundMist = 0.25f; p.skyExposure = 0.7f; p.horizon = Hex("D8BBB2");      // (the mist banks at 1 and the photo at 0.8 left the sea side milky white: a cold, rose-grey dawn haze instead)
                p.fogBaseDensity = 0.0012f; p.fogAlbedo = Hex("B9B5C6");
                p.contrast = 8f; p.saturation = -10f;
                p.splitShadows = new Color(0.45f, 0.49f, 0.58f); p.splitHighlights = new Color(0.55f, 0.5f, 0.5f);
                break;
            case 1:     // NOON: high from the south
                p.sunPitchStart = p.sunPitchEnd = 81.3f; p.sunLux = 110000f; p.sunKelvin = 5900f; p.skyLux = 40000f; p.groundAlbedo = 0.42f; p.indirectBounce = 1.25f;      // (grey card: 18,000 lux of sky -> the sunlit ground 5.0 stops over a wall in shade, #192C42; 32,000 -> 2.9; the brief 2.0-2.5)
                p.fogBaseDensity = 0.00048f; p.fogAlbedo = Hex("C9D0D8");
                p.contrast = 11f; p.saturation = 0f;
                p.splitShadows = new Color(0.5f, 0.5f, 0.5f); p.splitHighlights = new Color(0.5f, 0.5f, 0.5f);
                break;
            case 2:     // LATE AFTERNOON: south-west, golden
                p.sunPitchStart = 29f; p.sunPitchEnd = 16f; p.sunKelvin = 4500f; p.skyLux = 20000f; p.indirectBounce = 1.15f;      // (grey card: 11,000 -> 2.55 stops, the brief ~2.0)
                p.fogBaseDensity = 0.00058f; p.fogAlbedo = Hex("D8CCB6");
                p.contrast = 12f; p.saturation = 5f;
                p.splitShadows = new Color(0.48f, 0.5f, 0.54f); p.splitHighlights = new Color(0.56f, 0.51f, 0.44f);
                break;
            case 3:     // SUNSET: west, over the sea
                p.sunPitchStart = 4f; p.sunPitchEnd = 1.5f; p.sunKelvin = 2900f; p.skyLux = 1700f; p.indirectBounce = 1.3f;      // (grey card: 2,600 -> 1.0 stop, 1,500 -> 2.05; the brief 1.5-2.0)
                p.skyExposure = 0.56f; p.postExposure = 0.4f; p.skyGrade = 0.4f; p.horizon = Hex("E39A72");      // (the photograph graded 0.1 read white toward the sun: the brief's orange-pink)
                p.fogBaseDensity = 0.00085f; p.fogAlbedo = Hex("D9B6A2");
                p.contrast = 13f; p.saturation = 8f;
                p.splitShadows = new Color(0.44f, 0.52f, 0.54f); p.splitHighlights = new Color(0.57f, 0.51f, 0.43f);
                break;
        }
        var k = Mathf.CorrelatedColorTemperatureToRGB(p.sunKelvin); p.sunHex = Normalised(k);
    }

    // THE SUN'S COLOUR: the brief's hex, encoded for the project's colour space, kept as Kelvin x tint - so between two times
    // the Kelvin blends in mireds (the physics) and the tint (the air) linearly. In gamma space the encoding is x^(1/2.2):
    // #FFC88A -> #FFE4C1, #FFAF5E -> #FFD7A2, #FF6A33 -> #FFAB7A, #4B628A -> #C1DAFF - within a few units of what the
    // "Mars" pass found by measuring against the owner's reference (#FFDDB8, #FFD3A4, #FFB884, #B8C6DE), now from one rule.
    public static Color Encode(Color linear)
    {
        var c = Normalised(linear);
        // (in linear colour space too: Unity takes a light's colour as a display colour and linearises it itself)
        c = new Color(Mathf.Pow(c.r, 1f / 2.2f), Mathf.Pow(c.g, 1f / 2.2f), Mathf.Pow(c.b, 1f / 2.2f), 1f);
        return c;
    }
    public Color TintNow
    {
        get
        {
            var k = Mathf.CorrelatedColorTemperatureToRGB(sunKelvin); var w = Encode(sunHex);
            return Normalised(new Color(w.r / Mathf.Max(k.r, 1e-3f), w.g / Mathf.Max(k.g, 1e-3f), w.b / Mathf.Max(k.b, 1e-3f)));
        }
    }
    public Color SunColour => Normalised(Mathf.CorrelatedColorTemperatureToRGB(sunKelvin) * TintNow);
    public static Color Normalised(Color c) { float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); return m > 1e-5f ? new Color(c.r / m, c.g / m, c.b / m, 1f) : Color.white; }
    public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
}
