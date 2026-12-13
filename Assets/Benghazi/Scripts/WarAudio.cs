using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>What went off: each kind has its own close and far recordings (Resources/Audio/Ordnance, made by
/// Tools/audio/build_war_sfx.py), its own loudness, reach, debris and concussion radius.</summary>
public enum BlastKind { Grenade, Rpg, Cannon30mm, Mine, CarBomb, Airstrike, HeliRocket }

// The heavy sounds of the war: blasts, cannon, rockets in flight and bombs falling, through WarMixer.
//   distance   the speed of sound (d / 343 m/s); close (0-28 m) and far (130-600 m+) recordings crossfaded through the
//              middle band; the air takes the highs with distance (a low-pass per voice)
//   a wall     a line from the blast to the ear that meets something: the close layer muffled to ~900 Hz and lower, the
//              far layer (the low rolling that bends round corners) up
//   the street six rays from the listener find the walls round him: each wall within 60 m gives back a slap, delayed by
//              its own path - an alley answers at 70-240 ms, the open Corniche hardly at all
//   up close   fragments whizz past before the sound arrives (d / 1200 m/s), debris rains down after; under the concussion
//              radius the world goes dull (22 kHz -> 650 Hz -> 22 kHz over 3.2 s) and the ears ring a little
// Every call writes a line to Last (and the probe reads it): what was played, when and how.
public static class WarAudio
{
    public enum Gun { Cannon30, Zu23, Kpv }
    public const float SpeedOfSound = 343f, FragmentSpeed = 1200f;
    public const float CloseEnd = 28f, MidEnd = 130f, FarEnd = 600f;
    public static float Level = 1f;
    public const int Voices = 28;

    struct Kind
    {
        public string file; public float refD, maxD, concuss, debris, slap, lead; public int[] deb; public int zips;
        public Kind(string f, float r, float m, float c, float d, float s, int[] db, int z, float ld = 0f) { file = f; refD = r; maxD = m; concuss = c; debris = d; slap = s; deb = db; zips = z; lead = ld; }
    }
    // file, loudness reference (m), reach (m), concussion radius (m), debris radius (m), slap strength, debris takes, fragments
    static readonly Kind[] kinds =
    {
        new Kind("grenade",   30f,  900f, 16f, 45f, 0.45f, new[] { 0, 1 }, 2),
        new Kind("rpg",       36f, 1100f, 16f, 55f, 0.5f,  new[] { 1 },    2),
        new Kind("he30",      24f,  800f, 10f, 30f, 0.4f,  new[] { 0, 1 }, 1),
        new Kind("mine",      34f, 1000f, 16f, 60f, 0.45f, new[] { 2 },    2),
        new Kind("carbomb",   80f, 2600f, 30f, 90f, 0.6f,  new[] { 3 },    3),
        new Kind("airstrike", 120f, 3200f, 40f, 110f, 0.65f, new[] { 1, 2 }, 3, 0.045f),   // its file opens on the ground shock, 45 ms ahead of the air blast
        new Kind("s8",        48f, 1500f, 20f, 70f, 0.55f, new[] { 1, 2 }, 2),
    };

    static readonly (string prefix, int n)[] files =
    {
        ("blast_grenade_close", 4), ("blast_grenade_far", 3), ("blast_rpg_close", 4), ("blast_rpg_far", 3),
        ("blast_he30_close", 4), ("blast_he30_far", 3), ("blast_mine_close", 4), ("blast_mine_far", 3),
        ("blast_carbomb_close", 4), ("blast_carbomb_far", 3), ("blast_airstrike_close", 4), ("blast_airstrike_far", 3),
        ("blast_s8_close", 4), ("blast_s8_far", 3),
        ("cannon_30mm", 4), ("cannon_30mm_far", 2), ("autocannon_23mm", 4), ("autocannon_23mm_far", 2), ("hmg_145", 4), ("hmg_145_far", 2),
        ("rpg_launch", 3), ("rocket_flyby", 2), ("shell_incoming", 3), ("debris_rain", 4), ("shrapnel_zip", 4), ("slap_concrete", 3),
        ("rocket_motor_loop", 0), ("tinnitus", 0),
    };
    const string Folder = "Audio/Ordnance/";

    static readonly Dictionary<string, AudioClip[]> clips = new();
    static readonly Dictionary<string, int> lastTake = new();
    static AudioSource[] voice; static AudioLowPassFilter[] vlp; static double[] busy, began;
    static AudioSource tinnitusSrc;
    static WarAudioRunner runner; static bool failed;
    static Transform listener; static AudioLowPassFilter earLp; static float listenerCheck;
    static AudioMixer mixer; static bool mixerTried, mixerCutoff;
    static AudioMixerGroup gExpl, gHeavy, gSmall, gVeh, gVoices, gAmb;
    static float conc, concApplied, concPeak, concAt, concRate;
    struct Flight { public Transform t; public AudioSource motor; public Vector3 last; public bool passed; public bool big; }
    static readonly List<Flight> flights = new();

    public static int Loaded, Expected, Blasts, Slaps, Zips, Debris, Concussions, Occluded, Flybys, Incomings, GunShots, Launches;
    public static string Last = "", Why = "";
    public static float LoadSeconds = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        clips.Clear(); lastTake.Clear(); voice = null; vlp = null; busy = null; began = null; tinnitusSrc = null; runner = null; failed = false;
        listener = null; earLp = null; listenerCheck = 0; mixer = null; mixerTried = mixerCutoff = false;
        gExpl = gHeavy = gSmall = gVeh = gVoices = gAmb = null; conc = concApplied = concPeak = 0; flights.Clear();
        Loaded = Expected = Blasts = Slaps = Zips = Debris = Concussions = Occluded = Flybys = Incomings = GunShots = Launches = 0;
        Last = ""; LoadSeconds = -1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { Ready(); }

    public static bool ClipsReady => Expected > 0 && Loaded >= Expected;

    static bool Ready()
    {
        if (runner) return true;
        if (failed || !Application.isPlaying) return false;
        try { Build(); }
        catch (System.Exception e) { failed = true; Debug.LogWarning("WarAudio off: " + e.Message); }
        return runner;
    }

    static void Build()
    {
        var go = new GameObject("WarAudio"); Object.DontDestroyOnLoad(go);
        var flat = AnimationCurve.Constant(0, 1, 1);           // distance by hand (Gain), Unity only pans
        voice = new AudioSource[Voices]; vlp = new AudioLowPassFilter[Voices]; busy = new double[Voices]; began = new double[Voices];
        for (int i = 0; i < Voices; i++)
        {
            var v = new GameObject("war voice " + i); v.SetActive(false); v.transform.SetParent(go.transform, false);   // set up before it wakes (a filter on a source with no clip warns)
            var s = v.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 0; s.reverbZoneMix = 0;
            s.rolloffMode = AudioRolloffMode.Custom; s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, flat); s.minDistance = 1; s.maxDistance = 5000;
            voice[i] = s; vlp[i] = v.AddComponent<AudioLowPassFilter>(); vlp[i].cutoffFrequency = 22000; vlp[i].lowpassResonanceQ = 1; vlp[i].enabled = false;
            v.SetActive(true);
        }
        tinnitusSrc = go.AddComponent<AudioSource>(); tinnitusSrc.playOnAwake = false; tinnitusSrc.spatialBlend = 0; tinnitusSrc.priority = 20;
        runner = go.AddComponent<WarAudioRunner>();
        Mixer();
        for (int i = 0; i < Voices; i++) voice[i].outputAudioMixerGroup = gExpl;
        tinnitusSrc.outputAudioMixerGroup = gVoices;        // inside the head: not ducked by the blast that caused it
        runner.StartCoroutine(LoadAll());
    }

    // ============================================================ the mixer ============================================================

    static void Mixer()
    {
        if (mixerTried) return; mixerTried = true;
        mixer = Resources.Load<AudioMixer>("Audio/WarMixer");
        if (!mixer) { Debug.LogWarning("WarAudio: Resources/Audio/WarMixer missing - sounds go straight to the listener"); return; }
        AudioMixerGroup G(string n) { var a = mixer.FindMatchingGroups(n); foreach (var g in a) if (g.name == n) return g; return null; }
        gExpl = G("Explosions"); gHeavy = G("HeavyOrdnance"); gSmall = G("SmallArms"); gVeh = G("Vehicles"); gVoices = G("Voices"); gAmb = G("Ambience");
        mixerCutoff = mixer.SetFloat("ConcussionCutoff", 22000f);
    }

    /// <summary>The mixer group for the other sound systems: "SmallArms", "Vehicles", "Voices", "Ambience", "HeavyOrdnance".</summary>
    public static AudioMixerGroup Group(string name)
    {
        Mixer();
        return name switch { "Explosions" => gExpl, "HeavyOrdnance" => gHeavy, "SmallArms" => gSmall, "Vehicles" => gVeh, "Voices" => gVoices, "Ambience" => gAmb, _ => null };
    }
    public static void Route(AudioSource s, string group) { if (s) s.outputAudioMixerGroup = Group(group); }

    public static string MixerReport()
    {
        Mixer();
        if (!mixer) return "no mixer";
        var sb = new StringBuilder($"mixer {mixer.name}: ");
        foreach (var (n, g) in new[] { ("Explosions", gExpl), ("HeavyOrdnance", gHeavy), ("SmallArms", gSmall), ("Vehicles", gVeh), ("Voices", gVoices), ("Ambience", gAmb) })
            sb.Append(n).Append(g ? " ok, " : " MISSING, ");
        sb.Append(mixerCutoff ? "ConcussionCutoff exposed" : "ConcussionCutoff NOT exposed");
        return sb.ToString();
    }

    // ============================================================ the clips ============================================================

    static IEnumerator LoadAll()
    {
        float t0 = Time.realtimeSinceStartup;
        var reqs = new List<(string key, int i, ResourceRequest r)>();
        foreach (var (p, n) in files)
        {
            clips[p] = new AudioClip[Mathf.Max(1, n)];
            if (n == 0) { reqs.Add((p, 0, Resources.LoadAsync<AudioClip>(Folder + p))); Expected++; }
            else for (int i = 0; i < n; i++) { reqs.Add((p, i, Resources.LoadAsync<AudioClip>($"{Folder}{p}_{i + 1:00}"))); Expected++; }
        }
        foreach (var (key, i, r) in reqs)
        {
            while (!r.isDone) yield return null;
            var c = r.asset as AudioClip; if (!c) { Debug.LogWarning($"WarAudio: {key} take {i + 1} missing"); continue; }
            if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
            if (clips[key][i] == null) { clips[key][i] = c; Loaded++; }
        }
        LoadSeconds = Time.realtimeSinceStartup - t0;
        Debug.Log($"[waraudio] {Loaded}/{Expected} ordnance clips in {LoadSeconds:F2} s; {MixerReport()}");
    }

    // a take, never the same one twice running; loaded on the spot if the asynchronous load has not got to it yet
    static AudioClip Take(string key, int only = -1)
    {
        if (!clips.TryGetValue(key, out var a))
        {
            int n = 0; foreach (var (p, m) in files) if (p == key) n = m;
            a = clips[key] = new AudioClip[Mathf.Max(1, n)];
        }
        int k = only >= 0 ? only : Random.Range(0, a.Length);
        if (only < 0 && a.Length > 1 && lastTake.TryGetValue(key, out var l) && l == k) k = (k + 1) % a.Length;
        if (!a[k])
        {
            a[k] = Resources.Load<AudioClip>(a.Length == 1 && !HasTakes(key) ? Folder + key : $"{Folder}{key}_{k + 1:00}");
            if (a[k]) Loaded++;
        }
        lastTake[key] = k; return a[k];
    }
    static bool HasTakes(string key) { foreach (var (p, n) in files) if (p == key) return n > 0; return false; }

    // ============================================================ playing ============================================================

    static Vector3 Ear()
    {
        if (!listener && Time.unscaledTime >= listenerCheck)
        {
            listenerCheck = Time.unscaledTime + 1f;
            var al = Object.FindAnyObjectByType<AudioListener>();
            if (!al && Camera.main) al = Camera.main.gameObject.AddComponent<AudioListener>();
            if (al)
            {
                listener = al.transform;
                // in this order on the listener: the ear's own low-pass (concussion), then the limiter last of all
                earLp = al.GetComponent<AudioLowPassFilter>(); if (!earLp) earLp = al.gameObject.AddComponent<AudioLowPassFilter>();
                earLp.cutoffFrequency = 22000; earLp.enabled = false;
                if (!al.GetComponent<WarLimiter>()) al.gameObject.AddComponent<WarLimiter>();
            }
        }
        return listener ? listener.position : (Camera.main ? Camera.main.transform.position : Vector3.zero);
    }
    static Transform EarRoot => listener ? listener.root : null;

    static int Free(double now, int priority)
    {
        // free, else a voice of lower rank that ends soonest, else the oldest tail (over 1.2 s into its sound: what is
        // left of a blast then is its rolling, and the new sound matters more)
        int best = -1, tail = -1; double bt = double.MaxValue, oldest = double.MaxValue;
        for (int i = 0; i < Voices; i++)
        {
            if (busy[i] <= now) return i;
            if (voice[i].priority >= priority && busy[i] < bt) { bt = busy[i]; best = i; }
            if (now - began[i] > 1.2 && began[i] < oldest) { oldest = began[i]; tail = i; }
        }
        return best >= 0 ? best : tail;
    }

    // one voice: a clip at a place, its level, pitch, delay, how much of it is in the room (blend) and its low-pass
    static bool Play(AudioClip c, Vector3 pos, float vol, float pitch, float delay, float cutoff, float blend, int priority, AudioMixerGroup g = null)
    {
        if (voice == null) { Why = "no voices"; return false; }
        if (!c) { Why = "no clip"; return false; }
        if (vol < 0.003f) { Why = $"too quiet ({vol:F4})"; return false; }
        double now = AudioSettings.dspTime; int i = Free(now, priority); if (i < 0) { Why = "every voice busy with something that matters more"; return false; }
        var s = voice[i]; s.Stop();
        s.clip = c; s.transform.position = pos; s.volume = Mathf.Clamp01(vol); s.pitch = pitch; s.priority = priority;
        s.spatialBlend = blend; s.spread = Mathf.Lerp(160f, 20f, blend); s.outputAudioMixerGroup = g ? g : gExpl;
        bool lp = cutoff < 20000f; vlp[i].enabled = lp; if (lp) vlp[i].cutoffFrequency = Mathf.Max(80f, cutoff);
        if (delay > 0.004f) s.PlayScheduled(now + delay); else s.Play();
        busy[i] = now + delay + c.length / pitch; began[i] = now + delay;
        return true;
    }

    static float Gain(float d, float refD, float maxD) => refD / (refD + d) * (1f - Mathf.Clamp01((d - maxD * 0.6f) / (maxD * 0.4f)));
    static float Air(float d) => 22000f * Mathf.Pow(0.3f, d / 400f);        // the air's own low-pass over distance

    /// <summary>A blast heard as it would be: kind, distance, walls, the street round the listener. Returns the line it logged.</summary>
    public static string Blast(Vector3 p, BlastKind kind, bool fragments = true)
    {
        if (!Ready()) return null;
        var K = kinds[(int)kind]; var ear = Ear();
        float d = Vector3.Distance(ear, p), delay = d / SpeedOfSound, g = Level * Gain(d, K.refD, K.maxD);
        if (g < 0.003f) { Last = $"{kind} at {d:F0} m: beyond its reach"; return Last; }
        Blasts++;
        // the bands: close to 28 m, the two crossfaded (equal power) through the middle, far from 130 m
        float u = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CloseEnd, MidEnd, d));
        float wc = Mathf.Cos(u * Mathf.PI * 0.5f), wf = Mathf.Sin(u * Mathf.PI * 0.5f);
        float cut = Air(d), farCut = d > 300f ? Mathf.Lerp(2400f, 600f, Mathf.InverseLerp(300f, FarEnd + 400f, d)) : 22000f;
        // a wall between: the direct sound muffled; what bends round it (the low end) carries
        // (cast from the ear: a blast point inside a collider - a container, a car - is not missed; the ground under the blast is)
        var top = p + Vector3.up * 0.5f;
        bool wall = Physics.Linecast(ear, top, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && h.distance < d - 0.6f && !(EarRoot && h.collider.transform.IsChildOf(EarRoot));
        if (wall) { Occluded++; cut = Mathf.Min(cut, Mathf.Lerp(900f, 450f, Mathf.InverseLerp(10f, 120f, d))); wc *= 0.55f; wf = Mathf.Max(wf * 1.25f, 0.35f); }
        float blend = Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(3f, 30f, d));     // a big one close is all round you
        float pitch = Random.Range(0.96f, 1.03f);
        var sb = new StringBuilder($"{kind} at {d:F1} m: delay {delay * 1000f:F0} ms (d/343), gain {g:F2}");
        float fd = Mathf.Max(0f, delay - K.lead);       // the file starts early by its lead: the air blast in it lands at d/343
        if (wc > 0.05f && Play(Take($"blast_{K.file}_close"), p, g * wc, pitch, fd, cut, blend, 0)) sb.Append($", Close x{wc:F2} lp {cut:F0} Hz");
        if (wf > 0.05f && Play(Take($"blast_{K.file}_far"), p, Mathf.Min(1f, g * wf * 1.15f), pitch, fd, farCut, 1f, 2)) sb.Append($", Far x{wf:F2}{(farCut < 20000f ? $" lp {farCut:F0} Hz" : "")}");
        if (wall) sb.Append(", occluded");
        // the street answers: each wall within 60 m of the listener gives back a slap after its own path
        int taps = Slapback(p, ear, d, g * K.slap * Mathf.Lerp(1f, 0.5f, u), wall, sb);
        if (taps == 0) sb.Append(", Slapback none (open ground)");
        // fragments past your head before the sound, debris down after it
        if (fragments && d < 30f)
        {
            int n = Mathf.Min(K.zips, 1 + (int)((30f - d) / 10f));
            for (int i = 0; i < n; i++)
            {
                var side = Vector3.Cross((p - ear).normalized, Vector3.up).normalized * Random.Range(-2.5f, 2.5f);
                var at = ear + (p - ear).normalized * Random.Range(1.5f, 4f) + side + Vector3.up * Random.Range(-0.5f, 1.2f);
                if (Play(Take("shrapnel_zip"), at, Level * 0.55f * (1f - d / 30f), Random.Range(0.9f, 1.15f), d / FragmentSpeed + Random.Range(0f, 0.06f), 22000f, 1f, 4)) Zips++;
            }
            sb.Append($", Shrapnel {n} at {d / FragmentSpeed * 1000f:F0} ms");
        }
        if (d < K.debris)
        {
            int take = K.deb[Random.Range(0, K.deb.Length)];
            float dg = Level * 0.7f * (1f - d / K.debris) * (wall ? 0.6f : 1f);
            if (Play(Take("debris_rain", take), p + Vector3.up * 2f, dg, Random.Range(0.92f, 1.06f), delay + Random.Range(0.2f, 0.4f), wall ? 2500f : 22000f, Mathf.Lerp(0.7f, 1f, d / K.debris), 6)) { Debris++; sb.Append($", Debris take {take + 1}"); }
        }
        // concussion: the bang at full level, then the world dull and ringing, clearing over 3.2 s
        if (d < K.concuss)
        {
            float k = 1f - d / K.concuss; if (wall) k *= 0.5f;
            if (k > 0.05f)
            {
                float pk = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(k * 1.6f));          // within half the radius: all the way down to 650 Hz
                concPeak = Mathf.Max(concPeak, pk); concAt = Time.time + delay + 0.12f; Concussions++;
                var tc = Take("tinnitus"); if (tc && tinnitusSrc) { tinnitusSrc.clip = tc; tinnitusSrc.volume = 0.14f * k; tinnitusSrc.PlayScheduled(AudioSettings.dspTime + delay + 0.15f); }
                sb.Append($", Concussion {k:F2} (22 kHz -> {22000f * Mathf.Pow(650f / 22000f, Mathf.Sqrt(Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(k * 1.6f)))):F0} Hz -> 22 kHz in 3.2 s) + tinnitus");
            }
        }
        Last = sb.ToString();
        return Last;
    }

    // six rays round the listener: the walls of the street he stands in
    static readonly RaycastHit[] walls = new RaycastHit[6];
    static int Slapback(Vector3 p, Vector3 ear, float d, float g, bool occl, StringBuilder sb)
    {
        int n = 0; float a0 = Random.value * 60f;
        for (int i = 0; i < 6; i++)
        {
            var dir = Quaternion.Euler(0, a0 + i * 60f, 0) * Vector3.forward;
            if (Physics.Raycast(ear, dir, out var h, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && h.distance > 2.5f && !(EarRoot && h.collider.transform.IsChildOf(EarRoot)))
                walls[n++] = h;
        }
        // the nearest three, each answering after its own path (blast -> wall -> ear)
        System.Array.Sort(walls, 0, n, Comparer<RaycastHit>.Create((x, y) => x.distance.CompareTo(y.distance)));
        int played = 0;
        for (int i = 0; i < n && played < 3; i++)
        {
            var w = walls[i]; float path = Vector3.Distance(p, w.point) + w.distance, extra = path - d;
            if (extra < 6f) continue;                                    // too close to the direct sound to be heard apart
            float tg = g * (d + 8f) / (path + 8f) * (occl ? 1.1f : 1f);  // round the corner the walls are most of what you hear
            var at = w.point + w.normal * 0.5f;
            if (Play(Take("slap_concrete"), at, tg, Random.Range(0.94f, 1.05f), path / SpeedOfSound, occl ? 2200f : 6000f, 1f, 8))
            { played++; Slaps++; sb.Append(played == 1 ? ", Slapback " : " / ").Append($"{path / SpeedOfSound * 1000f:F0} ms ({w.distance:F0} m wall)"); }
        }
        return played;
    }

    /// <summary>A cannon or a heavy gun firing: the 30 mm on the BTR, the twin 23 mm, the 14.5 KPV.</summary>
    public static bool Fire(Gun gun, Vector3 pos, bool isPlayer, bool occluded = false)
    {
        if (!Ready()) return false;
        string f = gun == Gun.Cannon30 ? "cannon_30mm" : gun == Gun.Zu23 ? "autocannon_23mm" : "hmg_145";
        GunShots++;
        if (isPlayer) return Play(Take(f), Ear(), Level * 0.9f, Random.Range(0.97f, 1.03f), 0, 22000f, 0f, 1, gHeavy);
        var ear = Ear(); float d = Vector3.Distance(ear, pos), delay = d / SpeedOfSound;
        float g = Level * Gain(d, gun == Gun.Cannon30 ? 70f : 55f, 1800f);
        float u = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(30f, MidEnd, d)), wc = Mathf.Cos(u * Mathf.PI * 0.5f), wf = Mathf.Sin(u * Mathf.PI * 0.5f);
        float cut = Air(d);
        if (occluded) { wc *= 0.45f; wf = Mathf.Max(wf, 0.5f); cut = Mathf.Min(cut, 1200f); }
        float pitch = Random.Range(0.97f, 1.03f); bool ok = false;
        if (wc > 0.05f) ok |= Play(Take(f), pos, g * wc, pitch, delay, cut, 1f, 10, gHeavy);
        if (wf > 0.05f) ok |= Play(Take(f + "_far"), pos, Mathf.Min(1f, g * wf * 1.2f), pitch, delay, 22000f, 1f, 12, gHeavy);
        return ok;
    }

    /// <summary>An RPG-7 leaving its tube: the booster, the backblast, the sustainer lighting.</summary>
    public static void RpgLaunch(Vector3 pos, bool isPlayer)
    {
        if (!Ready()) return;
        Launches++;
        if (isPlayer) { Play(Take("rpg_launch"), Ear(), Level, Random.Range(0.97f, 1.03f), 0, 22000f, 0f, 1, gHeavy); return; }
        var ear = Ear(); float d = Vector3.Distance(ear, pos);
        Play(Take("rpg_launch"), pos, Level * Gain(d, 32f, 1200f), Random.Range(0.97f, 1.03f), d / SpeedOfSound, Air(d), 1f, 6, gHeavy);
    }

    /// <summary>A rocket in flight (RPG or S-8): its motor on it with Unity's own Doppler, and a baked fly-by when it
    /// passes within 12 m of the listener.</summary>
    public static void Rocket(Transform t, bool big)
    {
        if (!Ready() || !t) return;
        var c = Take("rocket_motor_loop"); if (!c) return;
        var s = t.gameObject.AddComponent<AudioSource>();
        s.clip = c; s.loop = true; s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = big ? 9f : 6f; s.maxDistance = 700f; s.volume = Level * (big ? 0.9f : 0.75f); s.pitch = big ? 0.85f : 1.05f; s.priority = 30;
        s.outputAudioMixerGroup = gHeavy; s.time = Random.value * c.length * 0.8f; s.Play();
        flights.Add(new Flight { t = t, motor = s, last = t.position, big = big });
    }

    /// <summary>A bomb's whistle, timed to end as it lands at 'to' in 'secs'.</summary>
    public static void Incoming(Vector3 to, float secs)
    {
        if (!Ready()) return;
        int pick = 0; float best = -1f;
        for (int i = 0; i < 3; i++) { var c = Take("shell_incoming", i); if (c && c.length <= secs + 0.05f && c.length > best) { best = c.length; pick = i; } }
        var clip = Take("shell_incoming", pick); if (!clip) return;
        var ear = Ear(); float d = Vector3.Distance(ear, to);
        float start = Mathf.Max(0f, secs - clip.length) + d / SpeedOfSound;
        if (Play(clip, to + Vector3.up * 25f, Level * Gain(d, 90f, 1400f) * 0.9f, 1f, start, Air(d), 1f, 3, gHeavy)) Incomings++;
        Last = $"incoming whistle {clip.name} ({clip.length:F2} s) to land in {secs:F2} s at {d:F0} m: starts in {start:F2} s";
    }

    // ============================================================ every frame ============================================================

    internal static void Tick()
    {
        float dt = Time.deltaTime; var ear = Ear();
        // rockets: the fly-by placed so that its loudest moment (0.9 s into the take) is the closest approach
        for (int i = flights.Count - 1; i >= 0; i--)
        {
            var f = flights[i];
            if (!f.t) { flights.RemoveAt(i); continue; }
            var pos = f.t.position; var v = dt > 1e-4f ? (pos - f.last) / dt : Vector3.zero; f.last = pos;
            if (!f.passed && v.sqrMagnitude > 100f)
            {
                var rel = pos - ear; float tc = -Vector3.Dot(rel, v) / v.sqrMagnitude, miss = (rel + v * tc).magnitude;
                if (tc > 0f && tc <= 0.9f && miss < 12f && miss > 1.5f)
                {
                    f.passed = true; Flybys++;
                    Play(Take("rocket_flyby"), ear + (rel + v * tc), Level * Mathf.Lerp(1f, 0.5f, miss / 12f), f.big ? 0.9f : 1f, 0f, 22000f, 0.85f, 4, gHeavy);
                    if (f.motor) f.motor.volume *= 0.35f;
                }
            }
            flights[i] = f;
        }
        // concussion: up within a few frames of the bang, back over 3.2 s
        if (concPeak > 0 && Time.time >= concAt) { conc = Mathf.Max(conc, concPeak); concRate = conc / 3.0f; concPeak = 0; }
        conc = Mathf.MoveTowards(conc, 0, dt * concRate);           // ~0.15 s down, 3.0 s back: the whole sweep 3.2 s, however deep
        concApplied = Mathf.MoveTowards(concApplied, conc, dt * 7f);
        float cutoff = concApplied > 0.005f ? 22000f * Mathf.Pow(650f / 22000f, Mathf.Sqrt(concApplied)) : 22000f;
        if (mixerCutoff) mixer.SetFloat("ConcussionCutoff", cutoff);
        if (earLp)
        {
            bool on = cutoff < 21000f;
            if (on) earLp.cutoffFrequency = cutoff;
            if (earLp.enabled != on) earLp.enabled = on;
        }
        Cutoff = cutoff;
    }
    public static float Cutoff { get; private set; } = 22000f;
}

public class WarAudioRunner : MonoBehaviour { void Update() { WarAudio.Tick(); } }

/// <summary>The last thing before the speakers: a look-ahead peak limiter at -1 dBFS on the listener. Nothing that
/// stacks (three blasts at once, a blast over a burst of fire) goes past it; it keeps count of what it caught.</summary>
[DisallowMultipleComponent]
public class WarLimiter : MonoBehaviour
{
    public static float Ceiling = 0.891f;        // -1 dBFS
    const int Look = 64;                         // 1.3 ms at 48 kHz
    public static volatile float PeakIn, PeakOut, MinGain = 1f; public static volatile int Blocks, Clamped;
    float[] ring; float[] need; int head, ch = -1; float g = 1f, rel;

    public static void ResetStats() { PeakIn = PeakOut = 0; MinGain = 1f; Blocks = Clamped = 0; }

    void OnAudioFilterRead(float[] data, int channels)
    {
        if (ch != channels || ring == null) { ch = channels; ring = new float[Look * channels]; need = new float[Look]; for (int i = 0; i < Look; i++) need[i] = 1f; head = 0; g = 1f; }
        if (rel == 0f) rel = 1f - Mathf.Exp(-1f / (0.08f * AudioSettings.outputSampleRate));
        float atk = 1f - Mathf.Exp(-5f / Look), pin = PeakIn, pout = PeakOut, mg = MinGain; int clamped = 0;
        int frames = data.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            int o = f * channels; float pk = 0f;
            for (int c = 0; c < channels; c++) { float a = Mathf.Abs(data[o + c]); if (a > pk) pk = a; }
            if (pk > pin) pin = pk;
            need[head] = pk > Ceiling ? Ceiling / pk : 1f;
            float target = 1f; for (int i = 0; i < Look; i++) if (need[i] < target) target = need[i];      // the lowest gain the next 1.3 ms will need
            g += (target - g) * (target < g ? atk : rel);
            if (g < mg) mg = g;
            for (int c = 0; c < channels; c++)
            {
                int r = head * channels + c; float x = ring[r]; ring[r] = data[o + c];      // out goes what came in 64 frames ago
                float y = x * g;
                if (y > Ceiling) { y = Ceiling; clamped++; } else if (y < -Ceiling) { y = -Ceiling; clamped++; }   // the last safety: never past the ceiling
                data[o + c] = y; float ay = Mathf.Abs(y); if (ay > pout) pout = ay;
            }
            head = (head + 1) % Look;
        }
        PeakIn = pin; PeakOut = pout; MinGain = mg; Blocks++; Clamped += clamped;
    }
}
