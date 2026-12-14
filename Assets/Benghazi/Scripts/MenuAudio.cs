using UnityEngine;

// Procedural AAA Tactical UI Audio Synthesizer for Price of Dignity / ثمن الكرامة.
// Zero external asset dependencies: synthesizes crisp, realistic military hardware clicks,
// weapon bolt/rail snaps, heavy uniform/Velcro rustles, and mission-launch radio/rotor swells
// at runtime. Plays cleanly even while Time.timeScale == 0 and AudioListener.pause == true.
public static class MenuAudio
{
    static AudioSource src;
    static AudioClip cHover, cClick, cBack, cWeapon, cOptic, cDisassemble, cTab, cScreen, cConfirm, cError, cGear, cLaunch;
    static float lastHoverAt = -1f, lastClickAt = -1f, lastScreenAt = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        src = null;
        cHover = cClick = cBack = cWeapon = cOptic = cDisassemble = cTab = cScreen = cConfirm = cError = cGear = cLaunch = null;
        lastHoverAt = lastClickAt = lastScreenAt = -1f;
    }

    static bool Silent =>
        !Application.isPlaying
        || System.Environment.CommandLine.Contains("-autotest")
        || System.Environment.CommandLine.Contains("-fullplaytest")
        || System.Environment.CommandLine.Contains("-squadprobe")
        || System.Environment.CommandLine.Contains("-threatprobe")
        || System.Environment.CommandLine.Contains("-batchmode");

    static void Ensure()
    {
        if (src) return;
        var go = new GameObject("Menu Tactical Audio");
        Object.DontDestroyOnLoad(go);
        src = go.AddComponent<AudioSource>();
        src.spatialBlend = 0f;
        src.loop = false;
        src.playOnAwake = false;
        src.priority = 16;
        src.ignoreListenerPause = true;
        src.bypassReverbZones = true;

        cHover = BuildHoverClip();
        cClick = BuildClickClip();
        cBack = BuildBackClip();
        cWeapon = BuildWeaponClip();
        cOptic = BuildOpticClip();
        cDisassemble = BuildDisassembleClip();
        cTab = BuildTabClip();
        cScreen = BuildScreenClip();
        cConfirm = BuildConfirmClip();
        cError = BuildErrorClip();
        cGear = BuildGearClip();
        cLaunch = BuildLaunchClip();
    }

    static void PlayOne(AudioClip clip, float vol, float pitchMin = 0.96f, float pitchMax = 1.04f)
    {
        if (Silent || !clip) return;
        Ensure();
        if (!src) return;
        src.pitch = Random.Range(pitchMin, pitchMax);
        src.PlayOneShot(clip, Mathf.Clamp01(vol * CombatAudio.MasterVolume));
    }

    /// <summary>Subtle tactile radio-switch micro-tick on pointer hover.</summary>
    public static void Hover()
    {
        if (Silent) return;
        float now = Time.unscaledTime;
        if (now - lastHoverAt < 0.045f) return;
        lastHoverAt = now;
        Ensure();
        PlayOne(cHover, 0.20f, 0.94f, 1.08f);
    }

    /// <summary>Crisp mechanical switch click on standard confirm / navigation.</summary>
    public static void Click()
    {
        if (Silent) return;
        float now = Time.unscaledTime;
        if (now - lastClickAt < 0.03f) return;
        lastClickAt = now;
        Ensure();
        PlayOne(cClick, 0.36f, 0.97f, 1.03f);
    }

    /// <summary>Softer downward detent click when stepping back or cancelling.</summary>
    public static void Back()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cBack, 0.30f, 0.96f, 1.02f);
    }

    /// <summary>Metallic Picatinny rail / bolt latch snap for Armory weapon changes.</summary>
    public static void Weapon()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cWeapon, 0.44f, 0.95f, 1.05f);
    }

    /// <summary>Precision optical turret / glass-housing metallic detent snap for scopes & attachments.</summary>
    public static void Optic()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cOptic, 0.40f, 0.96f, 1.05f);
    }

    /// <summary>A part seated on the gun in the gunsmith: a latch's snap under the glass detent, a little higher.</summary>
    public static void Attach()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cWeapon, 0.34f, 1.10f, 1.18f);
        PlayOne(cOptic, 0.22f, 0.84f, 0.90f);
    }

    /// <summary>The armoury ring turned one place: a short dry detent, quieter than a click.</summary>
    public static void RingTick()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cClick, 0.22f, 1.18f, 1.28f);
    }

    /// <summary>Multi-stage mechanical ordnance slide & latch for exploding/assembling weapons.</summary>
    public static void Disassemble()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cDisassemble, 0.46f, 0.97f, 1.03f);
    }

    /// <summary>Encrypted military-intelligence radio blip for category & settings tab switches.</summary>
    public static void Tab()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cTab, 0.34f, 0.96f, 1.04f);
    }

    /// <summary>Subtle classified-briefing comms sweep on menu page transitions.</summary>
    public static void ScreenTransition()
    {
        if (Silent) return;
        float now = Time.unscaledTime;
        if (now - lastScreenAt < 0.14f) return;
        lastScreenAt = now;
        Ensure();
        PlayOne(cScreen, 0.28f, 0.97f, 1.03f);
    }

    /// <summary>Dual-tone tactical authorization lock chime for confirming mission steps.</summary>
    public static void Confirm()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cConfirm, 0.46f, 0.98f, 1.02f);
    }

    /// <summary>Muted double-pulse tactical denial buzzer when an action is locked or invalid.</summary>
    public static void Error()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cError, 0.40f, 0.98f, 1.02f);
    }

    /// <summary>Heavy tactical fabric / Velcro snap for uniform, sleeves, and character changes.</summary>
    public static void Gear()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cGear, 0.38f, 0.94f, 1.06f);
    }

    /// <summary>Military radio squelch chirp + cinematic sub-bass impact for mission deployment.</summary>
    public static void Launch()
    {
        if (Silent) return;
        Ensure();
        PlayOne(cLaunch, 0.58f, 1.0f, 1.0f);
    }

    // ---- Procedural PCM synthesis (44.1 kHz mono, deterministic PRNG) ----

    const int Rate = 44100;

    static AudioClip MakeClip(string name, float seconds, System.Func<int, float, float> gen)
    {
        int n = Mathf.Max(64, Mathf.RoundToInt(seconds * Rate));
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(gen(i, i / (float)Rate), -1f, 1f);
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static float HashNoise(int i, int seed)
    {
        unchecked
        {
            uint x = (uint)(i * 374761393 + seed * 668265263);
            x = (x ^ (x >> 13)) * 1274126177u;
            x ^= x >> 16;
            return (x & 0xFFFF) / 32768f - 1f;
        }
    }

    static AudioClip BuildHoverClip()
    {
        return MakeClip("UI_Hover", 0.024f, (i, t) =>
        {
            float env = Mathf.Exp(-t * 210f);
            float body = Mathf.Sin(2f * Mathf.PI * (1450f + t * 9000f) * t) * 0.45f;
            float tick = HashNoise(i, 11) * Mathf.Exp(-t * 520f) * 0.40f;
            return (body + tick) * env * 0.8f;
        });
    }

    static AudioClip BuildClickClip()
    {
        return MakeClip("UI_Click", 0.055f, (i, t) =>
        {
            float punch = Mathf.Sin(2f * Mathf.PI * (240f * Mathf.Exp(-t * 28f) + 90f) * t) * Mathf.Exp(-t * 95f) * 0.65f;
            float snap = (Mathf.Sin(2f * Mathf.PI * 2200f * t) * 0.4f + HashNoise(i, 23) * 0.5f) * Mathf.Exp(-t * 260f) * 0.45f;
            return (punch + snap) * 0.9f;
        });
    }

    static AudioClip BuildBackClip()
    {
        return MakeClip("UI_Back", 0.050f, (i, t) =>
        {
            float sweep = Mathf.Sin(2f * Mathf.PI * (420f - t * 3800f) * t) * Mathf.Exp(-t * 105f) * 0.55f;
            float click = HashNoise(i, 37) * Mathf.Exp(-t * 320f) * 0.28f;
            return (sweep + click) * 0.85f;
        });
    }

    static AudioClip BuildWeaponClip()
    {
        return MakeClip("UI_Weapon", 0.135f, (i, t) =>
        {
            // Stage 1: rail slide engagement (0..35 ms)
            float s1 = (Mathf.Sin(2f * Mathf.PI * 1780f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 3420f * t) * 0.25f + HashNoise(i, 51) * 0.45f) * Mathf.Exp(-t * 140f);
            // Stage 2: steel bolt lock detent at 42 ms
            float t2 = t - 0.042f;
            float s2 = t2 > 0f
                ? (Mathf.Sin(2f * Mathf.PI * 310f * t2) * 0.60f + Mathf.Sin(2f * Mathf.PI * 2650f * t2) * 0.45f + HashNoise(i, 79) * 0.40f) * Mathf.Exp(-t2 * 85f)
                : 0f;
            return (s1 * 0.55f + s2 * 0.95f) * 0.85f;
        });
    }

    static AudioClip BuildOpticClip()
    {
        return MakeClip("UI_Optic", 0.095f, (i, t) =>
        {
            // Precision turret click + high-Q glass/aluminum ring
            float click = (Mathf.Sin(2f * Mathf.PI * 3100f * t) * 0.50f + HashNoise(i, 61) * 0.42f) * Mathf.Exp(-t * 210f);
            float t2 = t - 0.026f;
            float ring = t2 > 0f ? (Mathf.Sin(2f * Mathf.PI * 4420f * t2) * 0.35f + Mathf.Sin(2f * Mathf.PI * 1960f * t2) * 0.42f) * Mathf.Exp(-t2 * 95f) : 0f;
            return (click * 0.75f + ring * 0.85f) * 0.85f;
        });
    }

    static AudioClip BuildDisassembleClip()
    {
        return MakeClip("UI_Disassemble", 0.240f, (i, t) =>
        {
            // 3-stage ordnance breakdown: unlatch -> metallic slide -> precision lock
            float s1 = (Mathf.Sin(2f * Mathf.PI * 480f * t) * 0.45f + HashNoise(i, 71) * 0.45f) * Mathf.Exp(-t * 90f);
            float slideEnv = Mathf.Sin(Mathf.Clamp01((t - 0.03f) / 0.14f) * Mathf.PI);
            float slide = (t > 0.03f && t < 0.17f) ? (Mathf.Sin(2f * Mathf.PI * (920f + t * 2400f) * t) * 0.22f + HashNoise(i, 83) * 0.30f) * slideEnv : 0f;
            float t3 = t - 0.155f;
            float lockSnap = t3 > 0f ? (Mathf.Sin(2f * Mathf.PI * 2280f * t3) * 0.45f + Mathf.Sin(2f * Mathf.PI * 290f * t3) * 0.55f) * Mathf.Exp(-t3 * 75f) : 0f;
            return (s1 * 0.65f + slide * 0.55f + lockSnap * 0.90f) * 0.85f;
        });
    }

    static AudioClip BuildTabClip()
    {
        return MakeClip("UI_Tab", 0.068f, (i, t) =>
        {
            // Encrypted military-intel dual-frequency radio chirp
            float f = t < 0.024f ? 1180f : 1580f;
            float env = Mathf.Exp(-t * 62f) * Mathf.Clamp01(t * 400f);
            float tone = Mathf.Sin(2f * Mathf.PI * f * t) * 0.48f;
            float tick = HashNoise(i, 103) * Mathf.Exp(-t * 280f) * 0.30f;
            return (tone + tick) * env * 0.82f;
        });
    }

    static AudioClip BuildScreenClip()
    {
        float lp = 0f;
        return MakeClip("UI_Screen", 0.180f, (i, t) =>
        {
            // Subtle classified-intel data sweep + low sub pulse
            float n = HashNoise(i, 113);
            lp = Mathf.Lerp(lp, n, 0.09f + 0.16f * (t / 0.180f));
            float env = Mathf.Sin(Mathf.Clamp01(t / 0.180f) * Mathf.PI);
            float sub = Mathf.Sin(2f * Mathf.PI * (145f - t * 320f) * t) * Mathf.Exp(-t * 22f) * 0.42f;
            float ping = t > 0.045f ? Mathf.Sin(2f * Mathf.PI * 1680f * (t - 0.045f)) * Mathf.Exp(-(t - 0.045f) * 48f) * 0.16f : 0f;
            return (lp * 1.45f * env * 0.45f + sub + ping) * 0.82f;
        });
    }

    static AudioClip BuildConfirmClip()
    {
        return MakeClip("UI_Confirm", 0.195f, (i, t) =>
        {
            // Tactical authorization confirmation: crisp steel lock + ascending dual-tone intel chime
            float lockHit = (Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.55f + HashNoise(i, 127) * 0.35f) * Mathf.Exp(-t * 110f);
            float c1 = Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Exp(-t * 26f) * 0.34f;
            float t2 = t - 0.055f;
            float c2 = t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 1320f * t2) * Mathf.Exp(-t2 * 20f) * 0.42f : 0f;
            return (lockHit * 0.70f + c1 + c2) * 0.88f;
        });
    }

    static AudioClip BuildErrorClip()
    {
        return MakeClip("UI_Error", 0.185f, (i, t) =>
        {
            // Muted double-pulse tactical denial alert
            float b1 = t < 0.068f ? Mathf.Sin(2f * Mathf.PI * 265f * t) * Mathf.Sin(t / 0.068f * Mathf.PI) : 0f;
            float b2 = (t > 0.095f && t < 0.175f) ? Mathf.Sin(2f * Mathf.PI * 210f * (t - 0.095f)) * Mathf.Sin((t - 0.095f) / 0.080f * Mathf.PI) : 0f;
            return (b1 * 0.65f + b2 * 0.72f) * 0.85f;
        });
    }

    static AudioClip BuildGearClip()
    {
        float lp = 0f, lp2 = 0f;
        return MakeClip("UI_Gear", 0.140f, (i, t) =>
        {
            // Filtered fabric rustle + soft Velcro snap
            float n = HashNoise(i, 97);
            lp = Mathf.Lerp(lp, n, 0.18f);
            lp2 = Mathf.Lerp(lp2, lp, 0.18f);
            float bp = lp - lp2;
            float env = Mathf.Sin(Mathf.Clamp01(t / 0.140f) * Mathf.PI) * Mathf.Exp(-t * 10f);
            float rip = (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 65f * t));
            float thump = Mathf.Sin(2f * Mathf.PI * 135f * t) * Mathf.Exp(-t * 65f) * 0.35f;
            return (bp * 2.8f * env * rip + thump) * 0.78f;
        });
    }

    static AudioClip BuildLaunchClip()
    {
        return MakeClip("UI_Launch", 0.65f, (i, t) =>
        {
            // 1. Tactical radio squelch chirp (0..85 ms)
            float radio = t < 0.085f
                ? (Mathf.Sin(2f * Mathf.PI * (t < 0.04f ? 1850f : 2350f) * t) * 0.22f + HashNoise(i, 131) * 0.10f) * Mathf.Sin(t / 0.085f * Mathf.PI)
                : 0f;
            // 2. Deep cinematic brass/sub impact at 55 ms
            float tb = t - 0.055f;
            float boom = tb > 0f
                ? (Mathf.Sin(2f * Mathf.PI * (78f * Mathf.Exp(-tb * 3.5f) + 36f) * tb) * 0.82f
                   + Mathf.Sin(2f * Mathf.PI * 110f * tb) * 0.22f * Mathf.Exp(-tb * 7f)) * Mathf.Exp(-tb * 3.8f)
                : 0f;
            // 3. Distant Mi-24 rotor blade chop swell
            float rotor = tb > 0.04f
                ? (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 11.5f * tb)) * Mathf.Sin(2f * Mathf.PI * 62f * tb) * Mathf.Clamp01((tb - 0.04f) * 4f) * Mathf.Exp(-tb * 2.5f) * 0.26f
                : 0f;
            return (radio + boom + rotor) * 0.90f;
        });
    }
}
