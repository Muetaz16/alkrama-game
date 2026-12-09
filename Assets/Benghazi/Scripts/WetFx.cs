using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Coming out of the sea (the owner: "every realistic effect of leaving the water and being wet, with documentary
// cinematic light"). Four things, all driven by how wet he is (soak, 0 dry .. 1 just out of the sea):
//   the lens      drops on the camera's glass - splashed on while he swims at the surface, a whole sheet of them as
//                 his head and shoulders come up out of it; the big ones run down leaving a thin trail, the small
//                 ones stay and dry away (as a documentary camera carried out of the surf)
//   the body      sea water running off him: drops falling from his kit and his rifle, many at first, fewer as the
//                 water drains, none once he is dry (about a minute and a half in the Benghazi sun)
//   the sheen     his clothes darker and his gear glossy while wet, drying back to their own look
//   the light     the moment he stands up out of the water: a short grade - a touch more exposure and bloom on the
//                 wet glints, the colour a little cooler and less saturated, a soft vignette - fading over 5 s
public class WetFx : MonoBehaviour
{
    public static WetFx Instance;
    public static int Exits, MaxDrops; public static float MaxSoak;
    public static float Soak => Instance ? Instance.soak : 0f;

    PlayerController pc; Camera cam; WeaponController wcView_; WeaponController wcView => wcView_ ? wcView_ : (pc ? wcView_ = pc.GetComponent<WeaponController>() : null);
    float soak, pulse, nextSplash, dripAcc, dripGunAcc, nextScan;
    bool wasIn;

    struct Drop { public Vector2 p; public float r, life, age, vy; public bool runs; public float trail; }
    readonly List<Drop> drops = new();
    static Texture2D dropTex, trailTex;

    Volume volume; ColorAdjustments grade; Bloom bloom; Vignette vig; ChromaticAberration ca;
    readonly Dictionary<Material, (float s, Color c, bool hasC)> mats = new();
    AudioSource src; AudioClip runOff;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Exits = MaxDrops = 0; MaxSoak = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance || !FindFirstObjectByType<PlayerController>()) return;
        Instance = new GameObject("Wet Fx").AddComponent<WetFx>();
    }

    void Start()
    {
        pc = FindFirstObjectByType<PlayerController>();
        var vg = new GameObject("Wet grade"); vg.transform.SetParent(transform, false);
        volume = vg.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 55; volume.weight = 0;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>();
        grade = prof.Add<ColorAdjustments>(true); grade.postExposure.Override(0.28f); grade.contrast.Override(10f); grade.saturation.Override(-14f); grade.colorFilter.Override(new Color(0.93f, 0.98f, 1f));
        bloom = prof.Add<Bloom>(true); bloom.intensity.Override(0.75f); bloom.threshold.Override(0.92f); bloom.scatter.Override(0.72f);
        vig = prof.Add<Vignette>(true); vig.intensity.Override(0.32f); vig.smoothness.Override(0.5f); vig.color.Override(new Color(0.02f, 0.05f, 0.07f));
        ca = prof.Add<ChromaticAberration>(true); ca.intensity.Override(0.32f);
        volume.sharedProfile = prof;
        src = gameObject.AddComponent<AudioSource>(); src.spatialBlend = 0; src.playOnAwake = false; src.volume = 0.42f;
        runOff = RunOffClip();
        MakeTextures();
    }

    void Update()
    {
        if (!pc) return;
        cam = Camera.main;
        float dt = Time.deltaTime; float depth = pc.WaterDepth; bool inSea = pc.Swimming || depth > 1.0f;

        // how wet: the water he is in soaks him up to where it reaches; out of it, he drains and dries
        soak = Mathf.Max(soak, Mathf.Clamp01(depth / 1.25f));
        if (depth < 0.05f) soak = Mathf.Max(0f, soak - dt / 95f * (0.6f + soak));
        MaxSoak = Mathf.Max(MaxSoak, soak);

        // the moment he comes up out of it: chest-deep or swimming, then out to the thigh
        if (inSea) wasIn = true;
        else if (wasIn && depth < 0.55f)
        {
            wasIn = false; Exits++; pulse = 1f;
            Splash(26, 0.75f);
            if (runOff) src.PlayOneShot(runOff, 0.9f);
        }
        // swimming with his face at the surface: a wave now and then throws water on the glass
        if (pc.Swimming && cam && Time.time > nextSplash)
        {
            nextSplash = Time.time + Random.Range(1.4f, 3.2f);
            float eye = cam.transform.position.y - (PlayerController.WaterLevel + SeaWaves.Surface(cam.transform.position.x, cam.transform.position.z));
            if (eye < 0.45f) Splash(Random.Range(2, 6), 0.35f);
        }
        pulse = Mathf.Max(0f, pulse - dt / 5f);
        if (volume) volume.weight = GameStart.MenuOpen ? 0f : Mathf.SmoothStep(0f, 1f, pulse) * 0.9f;

        // the water running off him (out of the sea only)
        if (!inSea && depth < 0.3f && soak > 0.04f && !GameStart.MenuOpen)
        {
            float k = Mathf.Pow(soak, 1.6f);
            dripAcc += dt * 34f * k; dripGunAcc += dt * 9f * k;
            var root = pc.transform.position;
            while (dripAcc >= 1f)
            {
                dripAcc -= 1f;
                var off = Random.insideUnitCircle * 0.24f;
                var p = root + new Vector3(off.x, Random.Range(0.25f, 1.45f), off.y);
                CombatFx.Drip(p, new Vector3(0, -Random.Range(0.2f, 0.9f), 0), Random.Range(0.010f, 0.019f));
            }
            while (dripGunAcc >= 1f && cam)
            {
                dripGunAcc -= 1f;
                var t = cam.transform;
                var p = t.position + t.forward * Random.Range(0.35f, 0.75f) - t.up * Random.Range(0.18f, 0.3f) + t.right * Random.Range(0.02f, 0.2f);
                CombatFx.Drip(p, new Vector3(0, -0.4f, 0), Random.Range(0.008f, 0.014f));
            }
        }

        // the lens drops: the big ones run, all of them dry
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            var d = drops[i]; d.age += dt;
            if (d.runs)
            {
                d.vy = Mathf.Min(d.vy + dt * 0.10f, 0.32f);
                float step = d.vy * dt * (0.6f + 0.8f * Mathf.PerlinNoise(d.p.x * 40f, d.age * 3f));       // they stick and slip
                d.p.y += step; d.trail = Mathf.Min(d.trail + step, 0.16f); d.p.x += (Mathf.PerlinNoise(d.age * 2f, d.p.y * 9f) - 0.5f) * dt * 0.02f;
                d.r = Mathf.Max(0.004f, d.r - dt * 0.0016f);
            }
            if (d.age > d.life || d.p.y > 1.1f) { drops.RemoveAt(i); continue; }
            drops[i] = d;
        }
        MaxDrops = Mathf.Max(MaxDrops, drops.Count);

        // the wet sheen on his clothes, skin and rifle
        if (Time.time > nextScan && (soak > 0.01f || mats.Count > 0))
        {
            nextScan = Time.time + 0.25f;
            Sheen();
        }

    }

    void Splash(int count, float big)
    {
        for (int i = 0; i < count && drops.Count < 70; i++)
        {
            bool runs = Random.value < big * 0.55f;
            drops.Add(new Drop
            {
                p = new Vector2(Random.value, Random.Range(-0.05f, 0.92f)),
                r = runs ? Random.Range(0.012f, 0.026f) : Random.Range(0.004f, 0.012f),
                life = runs ? Random.Range(4f, 9f) : Random.Range(5f, 14f),
                vy = runs ? Random.Range(0.0f, 0.05f) : 0f, runs = runs
            });
        }
    }

    void Sheen()
    {
        float w = Mathf.SmoothStep(0f, 1f, soak);
        if (w <= 0.001f)
        {
            // dry: everything back as it was; nothing more to keep
            foreach (var kv in mats) if (kv.Key) { kv.Key.SetFloat("_Smoothness", kv.Value.s); if (kv.Value.hasC) kv.Key.SetColor("_BaseColor", kv.Value.c); }
            mats.Clear(); return;
        }
        var roots = new List<Transform> { pc.transform }; if (cam) roots.Add(cam.transform);
        foreach (var root in roots)
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                foreach (var m in r.materials)
                {
                    if (!m || !m.HasProperty("_Smoothness")) continue;
                    if (!mats.TryGetValue(m, out var o))
                    {
                        bool hc = m.HasProperty("_BaseColor");
                        o = (m.GetFloat("_Smoothness"), hc ? m.GetColor("_BaseColor") : Color.white, hc); mats[m] = o;
                    }
                    // (owner, 8 Dec 2026, his first-person picture behind the rock: the hands "plastic". Wet webbing and
                    // steel take a gloss of 0.8; skin and soaked cotton only a film over a matte surface - and the arms
                    // in his hands, a span from the eye, show any gloss as a mirror)
                    float wetTop = (r.gameObject.layer == HeroLight.Layer || r.gameObject.layer == ViewModel.ArmsLayer) && cam && root == cam.transform ? 0.30f
                        : m.name.StartsWith("PlayerBody") || m.name.StartsWith("Ch15_body") || m.name.StartsWith("PlayerSleeve") ? 0.50f : 0.80f;
                    m.SetFloat("_Smoothness", Mathf.Lerp(o.s, Mathf.Max(o.s, wetTop), w * 0.9f));
                    if (o.hasC) { var c = o.c; float k = Mathf.Lerp(1f, 0.70f, w); m.SetColor("_BaseColor", new Color(c.r * k, c.g * k, c.b * k, c.a)); }
                }
            }
    }

    void OnGUI()
    {
        if (drops.Count == 0 || GameStart.MenuOpen || !dropTex) return;
        // drops on the glass only where there is glass at his eye: in first person. Over a camera behind him or a
        // cinematic shot they hung in the air round him as bubbles (owner, 8 Dec 2026: his picture on the beach)
        if (DiverIntro.AnyCine || !wcView || !wcView.FirstPerson) return;
        float W = Screen.width, H = Screen.height, s = Mathf.Min(W, H);
        foreach (var d in drops)
        {
            float a = Mathf.Clamp01((d.life - d.age) / 2.5f) * Mathf.Clamp01(d.age * 6f);
            float px = d.p.x * W, py = d.p.y * H, r = d.r * s;
            if (d.runs && d.trail > 0.005f)
            {
                GUI.color = new Color(1, 1, 1, a * 0.5f);
                float th = d.trail * H, tw = Mathf.Max(2f, r * 0.45f);
                GUI.DrawTexture(new Rect(px - tw * 0.5f, py - th, tw, th), trailTex);
            }
            GUI.color = new Color(1, 1, 1, a * 0.55f);       // (owner, Dec 2026: with a hard rim they read as bubbles floating round him)
            GUI.DrawTexture(new Rect(px - r, py - r * (d.runs ? 1.18f : 1f), r * 2, r * 2 * (d.runs ? 1.18f : 1f)), dropTex);
        }
        GUI.color = Color.white;
    }

    // A bead of water on glass, seen against the day: a clear middle that bends the light (lighter below, the sky
    // focused through it), a darker rim on the upper side, a sharp highlight up and to the left.
    static void MakeTextures()
    {
        const int N = 64; dropTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                if (r > 1f) { dropTex.SetPixel(x, y, new Color(0, 0, 0, 0)); continue; }
                float edge = Mathf.SmoothStep(0.72f, 1f, r);                  // the rim
                float lower = Mathf.Clamp01(-v * 0.8f + 0.2f) * (1 - edge);   // the focused light, low in the bead (v<0 is down)
                float hl = Mathf.Exp(-((u + 0.38f) * (u + 0.38f) + (v - 0.42f) * (v - 0.42f)) * 60f);
                float shade = edge * Mathf.Clamp01(0.4f + v * 0.6f);
                var c = new Color(0.78f + lower * 0.22f + hl, 0.86f + lower * 0.14f + hl, 0.92f + lower * 0.08f + hl, 0f);
                c = Color.Lerp(c, new Color(0.10f, 0.14f, 0.17f), shade * 0.8f);
                c.a = Mathf.Clamp01(0.06f + lower * 0.22f + edge * 0.20f + hl * 0.7f) * Mathf.SmoothStep(1f, 0.93f, r);
                dropTex.SetPixel(x, y, c);
            }
        dropTex.Apply();
        trailTex = new Texture2D(8, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 8; x++)
            {
                float u = Mathf.Abs((x + 0.5f) / 8f * 2 - 1), v = (y + 0.5f) / 32f;   // row 0 is drawn at the rect's foot, where the drop is
                float a = (1 - u * u) * Mathf.Lerp(0.1f, 0.5f, 1 - v);
                trailTex.SetPixel(x, y, new Color(0.85f, 0.92f, 0.96f, a));
            }
        trailTex.Apply();
    }

    // water pouring off a man standing up out of the sea: a rush that thins to a patter (made here, no recording)
    static AudioClip RunOffClip()
    {
        int rate = 44100, L = (int)(rate * 2.2f); var d = new float[L]; var rnd = new System.Random(3);
        float lp = 0, lp2 = 0;
        for (int i = 0; i < L; i++)
        {
            float t = i / (float)rate, w = (float)(rnd.NextDouble() * 2 - 1);
            float env = (1 - Mathf.Exp(-t * 14f)) * Mathf.Exp(-t * 1.9f);
            float cut = 0.06f + 0.25f * Mathf.Exp(-t * 1.5f);
            lp += (w - lp) * cut; lp2 += (lp - lp2) * cut;
            float patter = rnd.NextDouble() < 0.0016 * Mathf.Exp(-t * 0.8f) ? 0.6f : 0f;
            d[i] = lp2 * 2.6f * env + (w - lp2) * 0.25f * env + patter * w;
        }
        float pk = 0; foreach (var v in d) pk = Mathf.Max(pk, Mathf.Abs(v)); if (pk > 0) for (int i = 0; i < L; i++) d[i] *= 0.7f / pk;
        var c = AudioClip.Create("run off", L, 1, rate, false); c.SetData(d, 0); return c;
    }
}
