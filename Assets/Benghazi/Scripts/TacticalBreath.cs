using UnityEngine;

// Shared Tier-1 operator physiological breathing, tactical alertness micro-motion, and secondary gear-inertia solver.
// Drives living idle realism across:
//   - Character & Uniform Preview (CharacterPreview)
//   - 4-Man Corniche Staging Lobby (SquadLobbyPreview)
//   - Third-Person Player Body (PlayerBodyPose) & Back/Chest Gear (BodyGear)
//   - First-Person Weapon ViewModel (ViewModel)
//   - Squad Comrades on Watch (SquadMateAI)
//
// Physiological fidelity:
//   - Asymmetric respiratory waveform: ~36% active costal/diaphragmatic inhale, ~8% soft peak hold,
//     ~40% relaxed elastic exhale, ~16% calm end-expiratory rest (never a robotic symmetric sine wave).
//   - Low-frequency tidal depth modulation so consecutive breaths vary organically (+/- 14%).
//   - Counter-balanced lateral weight transfer between boots + calm watchful gaze micro-scans with dwell pauses.
//   - Analytic chest velocity output for critically-damped secondary inertia on rifles, MGs, slings, and packs.
public static class TacticalBreath
{
    public struct Sample
    {
        public float chest;          // -0.45 .. +0.58 : signed chest expansion (0 = neutral mid-breath)
        public float chest01;        //  0.00 ..  1.00 : normalized lung volume (0 = exhaled, 1 = full inhale)
        public float chestVel;       //  signed rate of change (drives secondary weapon/gear lag)
        public float shoulderL;      //  degrees of left clavicle inhalation lift
        public float shoulderR;      //  degrees of right clavicle inhalation lift (subtle natural asymmetry)
        public float weightX;        // -1 .. +1 : slow lateral weight shift between left/right stance boot
        public float weightZ;        // -1 .. +1 : subtle front/back combat-readiness balance micro-shift
        public float headYaw;        //  degrees : calm watchful peripheral glance with natural dwell pauses
        public float headPitch;      //  degrees : subtle vertical scan / breathing head counter-nod
        public float headRoll;       //  degrees : subtle organic head micro-tilt
        public float gearLagPitch;   //  degrees : damped inertial pitch lag for chest/back-slung weapons
        public float gearLagRoll;    //  degrees : damped inertial lateral sway for slung gear
        public float gearLagLift;    //  metres  : subtle vertical chest-ride with soft inertial lag
    }

    /// <summary>
    /// Evaluates an asymmetric human respiratory cycle at phase u (wraps every 1.0 = one full breath).
    /// Returns lung volume in [0, 1] and its smooth analytic derivative d/du.
    /// </summary>
    public static float RespiratoryWave(float u, out float derivative)
    {
        u -= Mathf.Floor(u);
        // 0.00 -> 0.36 : smooth costal inhale (accelerates gently, eases into peak)
        if (u < 0.36f)
        {
            float s = u / 0.36f;
            float s2 = s * s;
            float v = s2 * (3f - 2f * s);                      // SmoothStep(0,1,s)
            derivative = (6f * s * (1f - s)) / 0.36f;
            return v;
        }
        // 0.36 -> 0.44 : soft inspiratory peak dwell
        if (u < 0.44f)
        {
            float s = (u - 0.36f) / 0.08f;
            float v = 1f - 0.03f * (s * s);
            derivative = -0.06f * s / 0.08f;
            return v;
        }
        // 0.44 -> 0.84 : relaxed elastic exhale (slightly quicker initial release, gentle taper)
        if (u < 0.84f)
        {
            float s = (u - 0.44f) / 0.40f;
            float e = 1f - Mathf.Pow(1f - s, 1.35f);
            float v = 0.97f * (1f - e * e * (3f - 2f * e));
            float de = 1.35f * Mathf.Pow(Mathf.Max(1e-4f, 1f - s), 0.35f);
            derivative = -0.97f * (6f * e * (1f - e) * de) / 0.40f;
            return v;
        }
        // 0.84 -> 1.00 : calm end-expiratory rest pause
        derivative = 0f;
        return 0f;
    }

    /// <summary>
    /// Evaluates full living-operator tactical breathing, weight shift, watchful gaze, and secondary gear inertia.
    /// </summary>
    /// <param name="time">Continuous clock in seconds (unscaledTime in menus/lobby, integrated clock in gameplay).</param>
    /// <param name="seed">Per-character phase seed so squad mates never breathe in sync.</param>
    /// <param name="exertion">0 = calm alert watch (~15 BPM), 1 = post-sprint recovery (~25 BPM, deeper chest heave).</param>
    /// <param name="gazeScale">0 = gaze locked (ADS / close face zoom), 1 = full calm watchful micro-scan.</param>
    public static Sample Evaluate(float time, float seed = 0f, float exertion = 0f, float gazeScale = 1f)
    {
        exertion = Mathf.Clamp01(exertion);
        gazeScale = Mathf.Clamp01(gazeScale);

        // Breath frequency: ~0.255 Hz (15.3 BPM) at calm alert, up to ~0.42 Hz (25 BPM) under heavy exertion.
        float bpmHz = Mathf.Lerp(0.255f, 0.42f, exertion);
        float phase = time * bpmHz + seed * 0.371f;

        // Subtle organic breath-to-breath depth variation (+/- 14%) so breaths never look looped.
        float tidalVar = 1f + 0.14f * Mathf.Sin(time * 0.19f + seed * 1.7f) + 0.06f * Mathf.Sin(time * 0.083f + seed * 3.1f);
        float depth = Mathf.Lerp(1.0f, 1.85f, exertion) * tidalVar;

        float v01 = RespiratoryWave(phase, out float dv);
        // Delayed phase (~0.11 of cycle behind ribcage) for secondary gear & weapon inertial settle
        float vLag = RespiratoryWave(phase - 0.11f, out _);

        float chest = (v01 - 0.42f) * depth;
        float chestVel = dv * bpmHz * depth;

        // Multi-harmonic non-repeating weight shift between stance boots
        float wX = 0.62f * Mathf.Sin(time * 0.47f + seed * 2.13f)
                 + 0.38f * Mathf.Sin(time * 0.29f + seed * 4.71f + 1.2f);
        float wZ = 0.58f * Mathf.Sin(time * 0.39f + seed * 1.37f + 0.8f)
                 + 0.42f * Mathf.Cos(time * 0.23f + seed * 3.29f);

        // Calm watchful operator micro-glance: cubic-shaped plateau wave creates natural dwell pauses
        // (checks slight right -> holds calmly -> scans center/left -> holds) instead of pendulum ticking.
        float rawScan = 0.68f * Mathf.Sin(time * 0.34f + seed * 2.81f)
                      + 0.32f * Mathf.Sin(time * 0.17f + seed * 5.17f + 1.9f);
        float scanDwell = Mathf.Sign(rawScan) * Mathf.Pow(Mathf.Abs(rawScan), 0.72f);
        float pitchScan = 0.60f * Mathf.Sin(time * 0.26f + seed * 1.93f + 0.7f)
                        + 0.40f * Mathf.Cos(time * 0.51f + seed * 3.83f);
        float rollScan  = Mathf.Sin(time * 0.22f + seed * 4.19f + 2.1f);

        // Clavicle/shoulder rise follows lung expansion with slight natural L/R asymmetry
        float shBase = v01 * Mathf.Lerp(1.9f, 3.6f, exertion) * tidalVar;

        Sample s;
        s.chest01      = v01;
        s.chest        = chest;
        s.chestVel     = chestVel;
        s.shoulderL    = shBase * (1.00f + 0.08f * wX);
        s.shoulderR    = shBase * (0.94f - 0.08f * wX);
        s.weightX      = wX;
        s.weightZ      = wZ;
        s.headYaw      = scanDwell * 4.8f * gazeScale;
        s.headPitch    = (pitchScan * 1.15f - chest * 0.85f) * gazeScale - chest * 0.45f * (1f - gazeScale);
        s.headRoll     = (rollScan * 0.95f - wX * 0.55f) * gazeScale;

        // Secondary-motion inertial lag for weapons & equipment riding on chest/back
        float lagDelta = (vLag - 0.42f) * depth;
        s.gearLagPitch = lagDelta * 1.15f - chestVel * 0.32f + wZ * 0.35f;
        s.gearLagRoll  = -wX * 0.75f + chestVel * 0.18f;
        s.gearLagLift  = lagDelta * 0.0055f;
        return s;
    }

    /// <summary>
    /// Applies living alert breathing, clavicle lift, subtle weight balance, and calm head stabilization/micro-scan
    /// onto an upright character skeleton (used by CharacterPreview and SquadLobbyPreview).
    /// Must be called AFTER the base pose/rest rotations are set for the frame so rotations never accumulate.
    /// </summary>
    public static void ApplyToUpperBody(
        Transform root,
        Transform spine, Transform chest, Transform upperChest,
        Transform shoulderL, Transform shoulderR,
        Transform neck, Transform head,
        in Sample s,
        float intensity = 1f,
        float shoulderWeight = 1f)
    {
        if (!root || intensity <= 1e-4f) return;
        Vector3 R = root.right, U = root.up, F = root.forward;

        // 1. Ribcage & torso breathing expansion (inhale lifts sternum gently backward/upward, exhale settles forward)
        //    Weighted heavier toward upper chest so the ribcage breathes naturally instead of bending the waist!
        float pitchTotal = (-s.chest * 2.15f + s.weightZ * 0.55f) * intensity;
        float rollTotal  = (-s.weightX * 0.95f) * intensity;
        float yawTotal   = (s.weightX * 1.15f + s.headYaw * 0.14f) * intensity;

        if (spine)
        {
            spine.rotation = Quaternion.AngleAxis(yawTotal * 0.25f, U)
                           * Quaternion.AngleAxis(pitchTotal * 0.22f, R)
                           * Quaternion.AngleAxis(rollTotal * 0.35f, F)
                           * spine.rotation;
        }
        if (chest)
        {
            chest.rotation = Quaternion.AngleAxis(yawTotal * 0.35f, U)
                           * Quaternion.AngleAxis(pitchTotal * 0.36f, R)
                           * Quaternion.AngleAxis(rollTotal * 0.35f, F)
                           * chest.rotation;
        }
        if (upperChest)
        {
            upperChest.rotation = Quaternion.AngleAxis(yawTotal * 0.40f, U)
                                * Quaternion.AngleAxis(pitchTotal * 0.42f, R)
                                * Quaternion.AngleAxis(rollTotal * 0.30f, F)
                                * upperChest.rotation;
        }

        // 2. Clavicle / shoulder inhalation lift (shoulders gently rise & open on inhale, settle on exhale)
        if (shoulderWeight > 0.01f)
        {
            float sw = intensity * shoulderWeight;
            if (shoulderL)
            {
                // Left clavicle lifts around +F (negative angle raises left shoulder upward in Unity's right-handed-ish +R/+U/+F frame)
                shoulderL.rotation = Quaternion.AngleAxis(-s.shoulderL * sw, F)
                                   * Quaternion.AngleAxis(-s.chest * 0.65f * sw, R)
                                   * shoulderL.rotation;
            }
            if (shoulderR)
            {
                shoulderR.rotation = Quaternion.AngleAxis(s.shoulderR * sw, F)
                                   * Quaternion.AngleAxis(-s.chest * 0.65f * sw, R)
                                   * shoulderR.rotation;
            }
        }

        // 3. Neck & Head vestibular stabilization + watchful operator micro-scan:
        //    Counter-rotates ~65% of torso pitch/roll so the eyes remain steadily locked on the horizon/target
        //    while breathing, plus adds subtle calm peripheral scanning.
        float stabPitch = -pitchTotal * 0.65f + s.headPitch * intensity;
        float stabRoll  = -rollTotal * 0.60f + s.headRoll * intensity;
        float stabYaw   = -yawTotal * 0.55f + s.headYaw * intensity;

        if (neck)
        {
            neck.rotation = Quaternion.AngleAxis(stabYaw * 0.42f, U)
                          * Quaternion.AngleAxis(stabPitch * 0.45f, R)
                          * Quaternion.AngleAxis(stabRoll * 0.40f, F)
                          * neck.rotation;
        }
        if (head)
        {
            head.rotation = Quaternion.AngleAxis(stabYaw * 0.58f, U)
                          * Quaternion.AngleAxis(stabPitch * 0.55f, R)
                          * Quaternion.AngleAxis(stabRoll * 0.60f, F)
                          * head.rotation;
        }
    }
}
