using UnityEngine;
using UnityEngine.AI;

// The sound of the enemy's vehicles, so the player HEARS them coming and does not rely on the radio text alone.
// From the owner's own recordings (Resources/Audio/Vehicles), each picked by what it holds:
//   veh_motor          a steady petrol engine          -> the car bomb's engine, looped, placed in the world
//   veh_technical_1    a steady pickup (SUV) diesel     -> the technicals' engine, looped, placed in the world
//   veh_far_street     a car going by in a far street  -> heard when a car bomb is sent: something is coming
//   veh_accel_1        a car coming on, faster, louder -> THE car-bomb alert: when it is close, the sound of it
//                                                         racing in, right up to the blast (it stops with the car)
//   veh_accel_2        an engine floored, close by     -> the last few seconds: the driver puts his foot down
//   veh_technical_2    a pickup coming up the street   -> heard when a technical is sent
// The loops are cross-faded on themselves so they repeat without a seam; their pitch and loudness follow the
// vehicle's speed. If a recording is missing the old synthesised sound stands in for it.
public class VehicleEngine : MonoBehaviour
{
    public enum Kind { CarBomb, Technical }

    static AudioClip petrol, diesel, horn, stingBomb, stingTech;            // synthesised (fallback, and the horn)
    static AudioClip recPetrol, recDiesel, recFar, recFast, recFloor, recTech;
    static bool built;
    const int Rate = 22050;

    Kind kind; NavMeshAgent agent; AudioSource engine, hornSrc, alert, floor; Transform player;
    float nextHorn, topSpeed = 10f, baseVol; bool dead, closeAlerted, floored;

    /// <summary>Which sounds are the owner's recordings (for the tests).</summary>
    public static string Sources => $"car bomb engine {(recPetrol ? "recorded" : "synth")}, technical engine {(recDiesel ? "recorded" : "synth")}, " +
        $"car bomb alerts {(recFar && recFast ? "recorded (far street, coming fast)" : "synth sting")}, floored {(recFloor ? "recorded" : "-")}, technical alert {(recTech ? "recorded" : "synth sting")}";
    public static int Alerts, CloseAlerts;

    public static VehicleEngine Attach(GameObject go, Kind k, NavMeshAgent agent, Transform player)
    {
        var e = go.AddComponent<VehicleEngine>(); e.Setup(k, agent, player); return e;
    }

    void Setup(Kind k, NavMeshAgent a, Transform p)
    {
        kind = k; agent = a; player = p; topSpeed = a ? Mathf.Max(4f, a.speed) : 10f;
        Build();
        bool bomb = k == Kind.CarBomb;
        var loop = bomb ? (recPetrol ? recPetrol : petrol) : (recDiesel ? recDiesel : diesel);
        baseVol = bomb ? 0.95f : 0.85f;
        engine = Source(loop, true, baseVol, bomb ? 10f : 9f, 240f);
        engine.time = Random.Range(0f, loop.length * 0.9f);                 // two of them never in step
        engine.Play();
        // (no horn: a driver on his way to blow himself up does not announce it. What gives him away is the engine,
        // driven flat out, and the squad shouting on the radio)
        if (bomb && recFloor) floor = Source(recFloor, false, 1f, 12f, 260f);
        // the alert, heard in the head: a recording of a vehicle coming, its own source so it ends with the vehicle
        alert = gameObject.AddComponent<AudioSource>(); alert.spatialBlend = 0f; alert.priority = 6; alert.playOnAwake = false;
        var first = bomb ? (recFar ? recFar : stingBomb) : (recTech ? recTech : stingTech);
        alert.clip = first; alert.volume = bomb ? (recFar ? 0.55f : 0.75f) : (recTech ? 0.5f : 0.6f); alert.Play(); Alerts++;
    }

    AudioSource Source(AudioClip c, bool loop, float vol, float min, float max)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = c; s.loop = loop; s.volume = vol; s.spatialBlend = 1f; s.dopplerLevel = 0.6f; s.priority = 40;
        s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = min; s.maxDistance = max;
        return s;
    }

    /// <summary>The vehicle is wrecked or blown: the engine dies with a falling note, the alert and the horn stop.</summary>
    /// <summary>A captured truck started again.</summary>
    public void Revive() { if (!dead || !engine) return; dead = false; enabled = true; engine.volume = baseVol * 0.6f; engine.pitch = 0.8f; if (!engine.isPlaying) engine.Play(); }
    public void Kill() { if (dead) return; dead = true; if (hornSrc) hornSrc.Stop(); if (alert) alert.Stop(); if (floor) floor.Stop(); }

    void Update()
    {
        if (!engine) return;
        if (dead)
        {
            engine.pitch = Mathf.MoveTowards(engine.pitch, 0.25f, Time.deltaTime * 0.9f);
            engine.volume = Mathf.MoveTowards(engine.volume, 0f, Time.deltaTime * 0.8f);
            if (engine.volume <= 0.001f) { engine.Stop(); enabled = false; }
            return;
        }
        float v = agent ? agent.velocity.magnitude : 0f, u = Mathf.Clamp01(v / topSpeed);
        // revs: the car bomb is flat out, the pickup works between idle and a crawl (a recording is already at speed:
        // it is bent less than the synthesised note)
        bool rec = kind == Kind.CarBomb ? recPetrol : recDiesel;
        float wantPitch = kind == Kind.CarBomb ? (rec ? Mathf.Lerp(0.82f, 1.22f, u) : Mathf.Lerp(0.85f, 1.75f, u))
                                               : (rec ? Mathf.Lerp(0.86f, 1.12f, u) : Mathf.Lerp(0.75f, 1.30f, u));
        engine.pitch = Mathf.MoveTowards(engine.pitch, wantPitch, Time.deltaTime * 1.2f);
        engine.volume = Mathf.Lerp(baseVol * 0.6f, baseVol, u);

        if (kind == Kind.CarBomb && player)
        {
            float d = Vector3.Distance(player.position, transform.position);
            if (hornSrc && Time.time >= nextHorn && d < 150f)
            {
                hornSrc.pitch = Random.Range(0.97f, 1.03f); hornSrc.PlayOneShot(horn, 1f);
                nextHorn = Time.time + horn.length + Random.Range(0.35f, 1.4f);
            }
            // close: the car racing in. The recording swells for about ten seconds - at the speed of the car that is
            // the last stretch to the player - and is cut off by the blast (Kill)
            if (!closeAlerted && d < 75f)
            {
                closeAlerted = true; CloseAlerts++;
                if (recFast) { alert.Stop(); alert.clip = recFast; alert.volume = 0.95f; alert.Play(); }
                else alert.PlayOneShot(stingBomb, 0.85f);
            }
            if (!floored && floor && d < 38f) { floored = true; floor.Play(); }
        }
    }

    // ------------------------------------------------------------ the recordings

    static AudioClip outboard;
    /// <summary>The commando boat's twin outboards: a fast, smooth four-stroke note (synthesised like the others; no
    /// recording of one in the owner's set). Made once.</summary>
    public static AudioClip Outboard() => outboard ? outboard : (outboard = EngineLoop("Outboard engines", 46f, 0.06f, 0.35f, 15));

    static void Build()
    {
        if (built && petrol) return;
        built = true;
        petrol = EngineLoop("CarBomb engine", 31f, 0.22f, 0.55f, 11);
        diesel = EngineLoop("Technical engine", 22f, 0.10f, 0.75f, 12);
        horn = Horn();
        stingBomb = StingClip("Alert car bomb", 1.25f, 196f, 13);
        stingTech = StingClip("Alert technical", 1.05f, 147f, 14);
        recPetrol = Cut("veh_motor", 0.04f, 1.92f, true, 0.85f);
        recDiesel = Cut("veh_technical_1", 0.04f, 2.40f, true, 0.85f);
        recFar = Cut("veh_far_street", 0f, 8.85f, false, 0.9f);
        recFast = Cut("veh_accel_1", 2.5f, 13.0f, false, 0.95f);
        recFloor = Cut("veh_accel_2", 5.5f, 12.5f, false, 0.95f);
        recTech = Cut("veh_technical_2", 0f, 6.8f, false, 0.9f);
    }

    // A stretch of a recording, made mono and evened to the given peak. A loop has its end cross-faded into its
    // start (equal power, 0.18 s); a one-shot gets short fades so it never clicks in or out.
    static AudioClip Cut(string res, float from, float to, bool loop, float peak)
    {
        var src = Resources.Load<AudioClip>("Audio/Vehicles/" + res);
        if (!src) return null;
        if (src.loadState != AudioDataLoadState.Loaded) src.LoadAudioData();
        int ch = src.channels, hz = src.frequency;
        var all = new float[src.samples * ch];
        if (!src.GetData(all, 0)) return null;
        int a = Mathf.Clamp(Mathf.RoundToInt(from * hz), 0, src.samples - 1), b = Mathf.Clamp(Mathf.RoundToInt(to * hz), a + 1, src.samples);
        int n = b - a; var m = new float[n];
        for (int i = 0; i < n; i++) { float s = 0; for (int c = 0; c < ch; c++) s += all[(a + i) * ch + c]; m[i] = s / ch; }
        if (loop)
        {
            int x = Mathf.Min(n / 4, Mathf.RoundToInt(0.18f * hz)); var o = new float[n - x];
            for (int i = 0; i < o.Length; i++) o[i] = m[i];
            for (int i = 0; i < x; i++) { float t = (i + 0.5f) / x; o[i] = m[i] * Mathf.Sin(t * Mathf.PI / 2) + m[n - x + i] * Mathf.Cos(t * Mathf.PI / 2); }
            m = o; n = o.Length;
        }
        else
        {
            int fi = Mathf.Min(n / 8, Mathf.RoundToInt(0.03f * hz)), fo = Mathf.Min(n / 4, Mathf.RoundToInt(0.5f * hz));
            for (int i = 0; i < fi; i++) m[i] *= i / (float)fi;
            for (int i = 0; i < fo; i++) m[n - 1 - i] *= i / (float)fo;
        }
        Normalise(m, peak);
        var clip = AudioClip.Create(res + (loop ? " loop" : ""), n, 1, hz, false); clip.SetData(m, 0); return clip;
    }

    // ------------------------------------------------------------ synthesis

    // a four-stroke four-cylinder: a pulse every half turn of the crank, each a little different (an old engine is
    // never even), through the exhaust (a resonant low-pass), with a bed of intake rush. The firing rate fits a
    // whole number of times in the clip, and the noise is cross-faded across the seam, so it loops without a click.
    static AudioClip EngineLoop(string name, float fire, float rough, float growl, int seed)
    {
        var rnd = new System.Random(seed);
        float len = Mathf.Round(fire * 1.6f) / fire;                       // a whole number of firings in ~1.6 s
        int n = Mathf.RoundToInt(len * Rate), fade = Rate / 10;
        var raw = new float[n + fade];
        float[] cylAmp = { 1f, 0.92f, 1.05f, 0.86f };
        float period = Rate / fire, lp1 = 0, lp2 = 0, nz = 0, amp = 1f; int lastK = -1;
        for (int i = 0; i < raw.Length; i++)
        {
            float t = i % period; int k = (int)(i / period);
            if (k != lastK) { lastK = k; amp = cylAmp[k & 3] * (1f + rough * 2f * (float)(rnd.NextDouble() - 0.5f)); }   // each firing a little different
            float pulse = Mathf.Exp(-t / (period * 0.18f)) * amp;                                  // the bang of one cylinder
            float body = Mathf.Sin(2f * Mathf.PI * i * fire * 2f / Rate) * 0.18f + Mathf.Sin(2f * Mathf.PI * i * fire * 0.5f / Rate) * 0.22f * growl;
            nz = nz * 0.93f + (float)(rnd.NextDouble() * 2 - 1) * 0.07f;                            // intake and exhaust rush
            float x = pulse + body + nz * 0.9f;
            lp1 += (x - lp1) * 0.16f; lp2 += (lp1 - lp2) * 0.22f;                                    // the pipe
            raw[i] = lp2 + lp1 * 0.18f;
        }
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float v = raw[i];
            if (i < fade) { float f = i / (float)fade; v = raw[i] * f + raw[i + n] * (1 - f); }
            data[i] = v;
        }
        Normalise(data, 0.85f);
        var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(data, 0); return c;
    }

    // a car horn: two tinny tones a third apart, buzzing (rich in odd harmonics), held for a second and a half
    static AudioClip Horn()
    {
        int n = (int)(Rate * 1.5f); var data = new float[n]; float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, env = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((1.5f - t) / 0.08f);
            float a = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 415f * t)) * 0.5f + Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 523f * t)) * 0.5f;
            lp += (a - lp) * 0.35f;
            data[i] = lp * env;
        }
        Normalise(data, 0.8f);
        var c = AudioClip.Create("Car horn", n, 1, Rate, false); c.SetData(data, 0); return c;
    }

    // the alert: a deep hit, then a tense, rising, slightly detuned pair of tones over a heartbeat-like double thump
    static AudioClip StingClip(string name, float len, float f0, int seed)
    {
        var rnd = new System.Random(seed);
        int n = (int)(Rate * len); var data = new float[n]; float nz = 0, ph1 = 0, ph2 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, u = t / len;
            float hit = Mathf.Sin(2 * Mathf.PI * 52f * t * (1f - 0.4f * t)) * Mathf.Exp(-t * 7f);
            float thump = Mathf.Sin(2 * Mathf.PI * 60f * t) * (Mathf.Exp(-Mathf.Max(0, t - 0.32f) * 18f) * (t > 0.32f ? 1 : 0) + Mathf.Exp(-Mathf.Max(0, t - 0.52f) * 18f) * (t > 0.52f ? 1 : 0)) * 0.6f;
            float f = f0 * (1f + 0.35f * u);
            ph1 += 2 * Mathf.PI * f / Rate; ph2 += 2 * Mathf.PI * f * 1.06f / Rate;
            float env = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((len - t) / 0.35f);
            float tone = (Mathf.Sin(ph1) + 0.7f * Mathf.Sin(ph2) + 0.25f * Mathf.Sin(ph1 * 2f)) * 0.35f * env;
            nz = nz * 0.85f + (float)(rnd.NextDouble() * 2 - 1) * 0.15f;
            data[i] = hit * 0.9f + thump + tone + nz * 0.25f * Mathf.Exp(-t * 4f);
        }
        Normalise(data, 0.9f);
        var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(data, 0); return c;
    }

    static void Normalise(float[] d, float peak)
    {
        float m = 1e-5f; foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
        float k = peak / m; for (int i = 0; i < d.Length; i++) d[i] *= k;
    }
}
