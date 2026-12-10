using UnityEngine;

// A car that is still burning: flames out of the windows and from under the bonnet, thick black smoke leaning
// with the wind, sparks, a flickering orange light on the road and the walls round it, and the sound of it.
// Put on the car by RealCars; everything is built here when the game starts. Standing in it hurts.
public class CarFire : MonoBehaviour
{
    static Material flameMat, smokeMat, sparkMat; static AudioClip crackle;
    static Material vSmoke, vFlame; static int vTime = -1;           // the volumetric ones (VolumetricFx), shared by every burning car
    Light glow; float seed; Transform player; PlayerHealth health; float nextBurn;
    static readonly Vector3 Wind = new(0.9f, 0f, 0.3f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { flameMat = smokeMat = sparkMat = null; crackle = null; vSmoke = vFlame = null; vTime = -1; }

    void Start()
    {
        var shader = Rp.Fx; if (!shader) { enabled = false; return; }
        if (!flameMat)
        {
            flameMat = new Material(shader) { mainTexture = Blob(64, false) }; flameMat.SetColor("_Color", new Color(2.6f, 1.25f, 0.42f, 1f));
            smokeMat = new Material(shader) { mainTexture = Blob(128, true) };
            sparkMat = new Material(shader) { mainTexture = Blob(16, false) }; sparkMat.SetColor("_Color", new Color(3.5f, 1.8f, 0.5f, 1f));
        }
        seed = Random.value * 100f;
        // the middle of the cabin, in the world (the car's own mesh is tiny and scaled up)
        var box = GetComponent<BoxCollider>();
        Vector3 mid = box ? transform.TransformPoint(box.center) : transform.position + Vector3.up * 0.7f;
        float len = box ? box.size.z * transform.lossyScale.z : 4f, wid = box ? box.size.x * transform.lossyScale.x : 1.8f;

        if (VolumetricFx.Ready) VolumetricFire(mid, len, wid);
        else OldFire(mid, len, wid);

        // sparks: thrown up now and then, falling back
        var sp = Make("Sparks", sparkMat, 60);
        sp.transform.position = mid + Vector3.up * 0.4f;
        var s3 = sp.main; s3.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 2.2f); s3.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
        s3.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f); s3.gravityModifier = 0.35f;
        var e3 = sp.emission; e3.enabled = true; e3.rateOverTime = 7f;
        e3.SetBursts(new[] { new ParticleSystem.Burst(0f, 6, 14, 0, 2.7f) });
        var h3 = sp.shape; h3.enabled = true; h3.shapeType = ParticleSystemShapeType.Cone; h3.angle = 32f; h3.radius = 0.5f; h3.rotation = new Vector3(-90, 0, 0);
        var c3 = sp.colorOverLifetime; c3.enabled = true;
        var g3 = new Gradient(); g3.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        c3.color = g3;
        sp.Play();

        // its light on the street
        var lg = new GameObject("Fire light"); lg.transform.SetParent(transform, false); lg.transform.position = mid + Vector3.up * 0.9f;
        glow = lg.AddComponent<Light>(); glow.type = LightType.Point; glow.color = new Color(1f, 0.52f, 0.2f); glow.range = 14f; glow.intensity = Rp.Light(1800f, 5f); glow.shadows = LightShadows.None;

        if (!crackle) crackle = Crackle();
        var au = gameObject.AddComponent<AudioSource>(); au.clip = crackle; au.loop = true; au.spatialBlend = 1f; au.rolloffMode = AudioRolloffMode.Linear;
        au.minDistance = 3f; au.maxDistance = 38f; au.volume = 0.55f; au.time = Random.value * crackle.length; au.dopplerLevel = 0; au.Play();

        var pc = FindFirstObjectByType<PlayerController>(); if (pc) { player = pc.transform; health = pc.GetComponent<PlayerHealth>(); }
        centre = mid; reach = Mathf.Max(wid, len) * 0.5f + 0.5f;
    }
    Vector3 centre; float reach;

    void OldFire(Vector3 mid, float len, float wid)
    {
        // flames: lick up out of the cabin and the engine bay
        var fl = Make("Flames", flameMat, 90);
        fl.transform.position = mid + Vector3.up * 0.1f;
        var m = fl.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.0f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.1f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.15f); m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2);
        var em = fl.emission; em.enabled = true; em.rateOverTime = 52f;
        var sh = fl.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(wid * 0.7f, 0.35f, len * 0.62f); sh.rotation = transform.eulerAngles;
        var vel = fl.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        // all three must be the same kind of curve, or Unity complains every frame
        vel.x = new ParticleSystem.MinMaxCurve(Wind.x * 0.4f, Wind.x * 0.6f); vel.y = new ParticleSystem.MinMaxCurve(1.6f, 3.2f); vel.z = new ParticleSystem.MinMaxCurve(Wind.z * 0.4f, Wind.z * 0.6f);
        var sz = fl.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.6f, 1, 0.15f));
        var col = fl.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.6f, 0.2f), 0.4f), new GradientColorKey(new Color(0.7f, 0.16f, 0.04f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.12f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var nz = fl.noise; nz.enabled = true; nz.strength = 0.5f; nz.frequency = 1.2f; nz.scrollSpeed = 1.5f;
        fl.Play();

        // smoke: black and oily (rubber, plastic, fuel), rising fast and leaning with the wind, thinning to grey
        var sm = Make("Smoke", smokeMat, 150);
        sm.transform.position = mid + Vector3.up * 0.9f;
        var s2 = sm.main; s2.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f); s2.startSpeed = 0f;
        s2.startSize = new ParticleSystem.MinMaxCurve(1.1f, 1.9f); s2.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2);
        s2.startColor = new ParticleSystem.MinMaxGradient(new Color(0.035f, 0.033f, 0.032f, 1f), new Color(0.1f, 0.095f, 0.09f, 1f));
        var se = sm.emission; se.enabled = true; se.rateOverTime = 13f;
        var ss = sm.shape; ss.enabled = true; ss.shapeType = ParticleSystemShapeType.Sphere; ss.radius = 0.55f;
        var sv = sm.velocityOverLifetime; sv.enabled = true; sv.space = ParticleSystemSimulationSpace.World;
        sv.x = new ParticleSystem.MinMaxCurve(Wind.x * 1.5f, AnimationCurve.Linear(0, 0.25f, 1, 1f));
        sv.y = new ParticleSystem.MinMaxCurve(3.0f, AnimationCurve.Linear(0, 1f, 1, 0.4f));
        sv.z = new ParticleSystem.MinMaxCurve(Wind.z * 1.5f, AnimationCurve.Linear(0, 0.25f, 1, 1f));
        var sg = sm.sizeOverLifetime; sg.enabled = true; sg.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.6f, 1, 4.6f));
        var sr = sm.rotationOverLifetime; sr.enabled = true; sr.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
        var sc = sm.colorOverLifetime; sc.enabled = true;
        var g2 = new Gradient();
        g2.SetKeys(new[] { new GradientColorKey(new Color(1.6f, 0.9f, 0.5f), 0f), new GradientColorKey(Color.white, 0.12f), new GradientColorKey(new Color(3.2f, 3.1f, 3f), 1f) },
                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.07f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        sc.color = g2;
        sm.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.YoungestInFront;
        sm.Simulate(9f, true, true); sm.Play();

    }

    // Round 4 VFX: the fire as a flipbook of real flame (HDR, the bloom catches it) out of the cabin and the bonnet, and
    // oily black smoke lit from below by it - the light flickers with the fire's own light - leaning with the wind and
    // soft where it meets the body and the road.
    void VolumetricFire(Vector3 mid, float len, float wid)
    {
        if (!vSmoke)
        {
            vSmoke = VolumetricFx.Smoke(new Color(0.06f, 0.055f, 0.052f), 2.5f, 1.1f, 0.9f);
            vFlame = VolumetricFx.Fire(6f, 0.25f, 0.35f);
        }
        var fl = Make("Flames", null, 36);
        fl.transform.position = mid + Vector3.up * 0.05f;
        var m = fl.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.2f);
        var em = fl.emission; em.enabled = true; em.rateOverTime = 40f;
        var sh = fl.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(wid * 0.6f, 0.3f, len * 0.55f); sh.rotation = transform.eulerAngles;
        var vel = fl.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(Wind.x * 0.4f, Wind.x * 0.7f); vel.y = new ParticleSystem.MinMaxCurve(0.8f, 1.6f); vel.z = new ParticleSystem.MinMaxCurve(Wind.z * 0.4f, Wind.z * 0.7f);
        var sz = fl.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.55f), new Keyframe(0.4f, 1f), new Keyframe(1, 0.7f)));
        var col = fl.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.8f, 0.6f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.85f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        VolumetricFx.Setup(fl, vFlame, null, 0f, 0f, 0.8f, 0.75f, 0.2f);
        fl.Play();

        var sm = Make("Smoke", null, 64);
        sm.transform.position = mid + Vector3.up * 0.7f;
        var s2 = sm.main; s2.startLifetime = new ParticleSystem.MinMaxCurve(8f, 12f); s2.startSpeed = 0f;
        s2.startSize = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
        s2.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.85f, 0.85f, 1f), new Color(1.1f, 1.08f, 1.05f, 1f));
        var se = sm.emission; se.enabled = true; se.rateOverTime = 7f;
        var ss = sm.shape; ss.enabled = true; ss.shapeType = ParticleSystemShapeType.Box; ss.scale = new Vector3(wid * 0.5f, 0.2f, len * 0.5f); ss.rotation = transform.eulerAngles;
        var sv = sm.velocityOverLifetime; sv.enabled = true; sv.space = ParticleSystemSimulationSpace.World;
        sv.x = new ParticleSystem.MinMaxCurve(Wind.x * 1.8f, AnimationCurve.EaseInOut(0, 0.2f, 1, 1f));
        sv.y = new ParticleSystem.MinMaxCurve(1.9f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(0.4f, 0.7f), new Keyframe(1, 0.3f)));
        sv.z = new ParticleSystem.MinMaxCurve(Wind.z * 1.8f, AnimationCurve.EaseInOut(0, 0.2f, 1, 1f));
        var nz = sm.noise; nz.enabled = true; nz.strength = 0.7f; nz.frequency = 0.2f; nz.scrollSpeed = 0.12f; nz.octaveCount = 1; nz.quality = ParticleSystemNoiseQuality.Low;
        var sg = sm.sizeOverLifetime; sg.enabled = true; sg.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.5f, 0, 2f), new Keyframe(0.5f, 2.2f), new Keyframe(1, 4.2f, 1.6f, 0)));
        var sc = sm.colorOverLifetime; sc.enabled = true;
        var g2 = new Gradient();
        g2.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.4f), new GradientColorKey(new Color(1.8f, 1.75f, 1.7f), 1f) },
                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        sc.color = g2;
        VolumetricFx.Setup(sm, vSmoke, VolumetricFx.EmberFade(0.8f, 0.07f), 0.1f, 0.8f, 1.0f);
        sm.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.YoungestInFront;
        sm.Simulate(10f, true, true); sm.Play();
    }

    void Update()
    {
        if (glow)
        {
            float t = Time.time * 7f + seed;
            glow.intensity = Rp.Light(1400f, 4.2f) + Mathf.PerlinNoise(t, seed) * Rp.Light(1100f, 3.2f) + Mathf.PerlinNoise(t * 3.1f, seed + 9) * Rp.Light(500f, 1.4f);
            if (vSmoke && vTime != Time.frameCount)
            {
                // the smoke over every burning car lit from below by a fire that flickers (one shared material: once a frame)
                vTime = Time.frameCount; float f = Time.time * 6f;
                vSmoke.SetFloat("_EmberStrength", 5f * VolumetricFx.EmberForTime() * (0.75f + 0.5f * Mathf.PerlinNoise(f, 3.3f)));
            }
        }
        // too close: it burns
        if (player && health && Time.time > nextBurn)
        {
            var d = player.position - centre; d.y = 0;
            if (d.magnitude < reach) { nextBurn = Time.time + 0.5f; health.Damage(6f, centre); }
        }
    }

    ParticleSystem Make(string name, Material mat, int max)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.loop = true; m.playOnAwake = false; m.maxParticles = max; m.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.enabled = false; var sh = ps.shape; sh.enabled = false;
        var r = go.GetComponent<ParticleSystemRenderer>(); if (mat) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }

    // a soft blob; for smoke, broken up into billows
    static Texture2D Blob(int n, bool billow)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n, v = (y + 0.5f) / n, dx = u * 2 - 1, dy = v * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a); float shade = 1f;
            if (billow)
            {
                float fbm = 0, amp = 0.5f, fr = 3f;
                for (int o = 0; o < 4; o++) { fbm += amp * Mathf.PerlinNoise(u * fr + 5.3f * o, v * fr + 9.1f * o); amp *= 0.5f; fr *= 2.1f; }
                a = Mathf.Clamp01((1f - r) * 1.7f) * Mathf.Clamp01(fbm * 2f - 0.35f); shade = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(v * 0.7f + fbm * 0.5f));
            }
            byte s = (byte)(shade * 255f); px[y * n + x] = new Color32(s, s, s, (byte)(a * 255f));
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }

    // a fire heard from the street: a low steady roar with cracks and pops over it
    static AudioClip Crackle()
    {
        int rate = 22050, n = rate * 6; var d = new float[n]; var rnd = new System.Random(77);
        float low = 0, lower = 0;
        for (int i = 0; i < n; i++)
        {
            float w = (float)rnd.NextDouble() * 2 - 1;
            low += (w - low) * 0.03f; lower += (low - lower) * 0.01f;
            d[i] = lower * 5.5f * (0.75f + 0.25f * Mathf.Sin(i * 2 * Mathf.PI * 0.37f / rate));
        }
        for (int p = 0; p < 150; p++)
        {
            int at = rnd.Next(n - 900); float amp = 0.15f + (float)rnd.NextDouble() * 0.5f; int len = 60 + rnd.Next(500);
            for (int i = 0; i < len; i++) d[at + i] += ((float)rnd.NextDouble() * 2 - 1) * amp * Mathf.Exp(-i / (len * 0.18f));
        }
        // the end runs into the beginning
        int fade = rate / 4; for (int i = 0; i < fade; i++) { float k = i / (float)fade; d[i] = d[i] * k + d[n - fade + i] * (1 - k); }
        var c = AudioClip.Create("car fire", n - fade, 1, rate, false);
        var o = new float[n - fade]; System.Array.Copy(d, o, n - fade); for (int i = 0; i < o.Length; i++) o[i] = Mathf.Clamp(o[i], -1f, 1f);
        c.SetData(o, 0); return c;
    }
}
