using UnityEngine;

// The air of the city after the fighting, all made in code at start (no textures or effects in the project):
//   dust      fine motes hanging in the light round the player, drifting with the wind
//   gusts     now and then a low cloud of sand rolls along the street and thins out
//   smoke     slow black columns over burning ruins across the city (positions from CityDetail), bending with
//             the wind off the sea, with a dull glow of fire at the foot of each one
// Cheap: three particle systems and one per column, a few hundred particles in all, no lights.
public class Atmosphere : MonoBehaviour
{
    public Vector3[] smoke = new Vector3[0];
    [Range(0, 2)] public float dust = 1f;
    public Vector3 wind = new Vector3(0.9f, 0f, 0.3f);           // m/s, the same drift as CombatFx's smoke, a little stronger up high

    ParticleSystem motes, gusts;
    Transform cam;
    float nextGust;
    float baseDust = -1f;
    Material softMat, smokeMat, glowMat;

    public void SetQualityScale(float scale)
    {
        if (baseDust < 0f) baseDust = Mathf.Max(0.1f, dust);
        dust = baseDust * Mathf.Clamp(scale, 0.1f, 1.5f);
        if (motes)
        {
            var em = motes.emission;
            em.rateOverTime = 70f * dust;
        }
    }

    void Start()
    {
        var shader = Rp.Fx;
        if (!shader) { enabled = false; return; }
        var soft = Soft(64); var puff = Puff(128);
        softMat = new Material(shader) { mainTexture = soft };
        smokeMat = new Material(shader) { mainTexture = puff };
        glowMat = new Material(shader) { mainTexture = soft }; glowMat.SetColor("_Color", new Color(3.2f, 1.5f, 0.5f, 1f));

        // dust motes: tiny, pale, in a box that follows the camera
        motes = Make("Dust motes", softMat, 700);
        var m = motes.main; m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f); m.startSpeed = 0.05f;
        m.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.016f); m.startColor = new Color(1f, 0.93f, 0.8f, 0.35f);
        var em = motes.emission; em.enabled = true; em.rateOverTime = 70f * dust;
        var sh = motes.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(22f, 7f, 22f);
        var vel = motes.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = wind.x * 0.4f; vel.y = 0.02f; vel.z = wind.z * 0.4f;
        var nz = motes.noise; nz.enabled = true; nz.strength = 0.15f; nz.frequency = 0.4f; nz.scrollSpeed = 0.2f;
        var col = motes.colorOverLifetime; col.enabled = true; col.color = Fade(new Color(1f, 0.95f, 0.85f), 0.15f, 0.85f);
        motes.GetComponent<ParticleSystemRenderer>().maxParticleSize = 0.004f;      // (a mote a hand from the lens drew a cream ball on the sky)
        motes.Play();

        // sand gusts: emitted in bursts from Update
        gusts = Make("Sand gusts", softMat, 160);
        var g = gusts.main; g.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
        var gs = gusts.sizeOverLifetime; gs.enabled = true; gs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.6f));
        var gc = gusts.colorOverLifetime; gc.enabled = true; gc.color = Fade(new Color(0.8f, 0.7f, 0.54f), 0.25f, 0.6f);
        gusts.Play();

        // smoke columns over the burning ruins
        if (smoke != null)
            foreach (var s in smoke) Column(s);
        nextGust = Time.time + 2f;
        SetQualityScale(GraphicsQuality.VfxDensityMultiplier);
    }

    void LateUpdate()
    {
        if (!cam) { var c = Camera.main; if (!c) return; cam = c.transform; }
        motes.transform.position = cam.position;
        if (Time.time >= nextGust && dust > 0)
        {
            nextGust = Time.time + Random.Range(2.5f, 7f) / dust;
            var flat = Random.insideUnitCircle.normalized * Random.Range(8f, 32f);
            var at = cam.position + new Vector3(flat.x, 0, flat.y);
            if (Physics.Raycast(at + Vector3.up * 30f, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y < 1f && hit.point.y > -0.15f)
            {
                var ep = new ParticleSystem.EmitParams();
                var w = wind.normalized * Random.Range(2.5f, 4.5f);
                for (int i = 0, n = Random.Range(6, 11); i < n; i++)
                {
                    ep.position = hit.point + new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(0.2f, 0.9f), Random.Range(-2.5f, 2.5f));
                    ep.velocity = w + new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(0.05f, 0.35f), Random.Range(-0.4f, 0.4f));
                    ep.startSize = Random.Range(2f, 5.5f);
                    ep.startColor = new Color(1, 1, 1, Random.Range(0.12f, 0.22f));
                    ep.rotation = Random.Range(0f, 360f);
                    gusts.Emit(ep, 1);
                }
            }
        }
    }

    // the volumetric columns (VolumetricFx): their materials, whose fire glow follows the time of day
    readonly System.Collections.Generic.List<Material> emberMats = new(); readonly System.Collections.Generic.List<float> emberBase = new(); int emberAt = -1;

    void Update()
    {
        int at = TimeOfDay.Current + (TimeOfDay.Nvg ? 10 : 0);          // (the tube changes the glow too)
        if (emberMats.Count == 0 || at == emberAt) return;
        emberAt = at; float k = VolumetricFx.EmberForTime();
        for (int i = 0; i < emberMats.Count; i++) emberMats[i].SetFloat("_EmberStrength", emberBase[i] * k);
    }
    Material EmberMat(Material m, float strength) { emberMats.Add(m); emberBase.Add(strength); m.SetFloat("_EmberStrength", strength * VolumetricFx.EmberForTime()); return m; }

    // A burning ruin, volumetric (Round 4 VFX): an oily black core rising from the fire with curl turbulence, lit from
    // inside at its foot, bending off the sea with the wind and spreading out as it reaches 35-60 m; thinner grey wisps
    // round it; a fire at its foot (an HDR flipbook the bloom catches) and embers going up.
    void VolumetricColumn(Vector3 top)
    {
        var w = wind;
        var core = Make("Smoke column", null, 150);
        core.transform.position = top;
        var m = core.main; m.startLifetime = new ParticleSystem.MinMaxCurve(20f, 27f); m.startSpeed = 0f;
        // (16 Dec 2026: 77 dense puffs read as a string of black balls: more of them, wider, thinner, so they run into one another)
        m.startSize = new ParticleSystem.MinMaxCurve(9f, 15f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.85f, 0.85f, 1f), new Color(1.1f, 1.08f, 1.05f, 1f));
        var em = core.emission; em.enabled = true; em.rateOverTime = 5.6f;
        var sh = core.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 1.8f;
        var vel = core.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        // up fast while hot, slower as it cools; the wind takes it more the higher it goes (it leans, then flattens)
        vel.x = new ParticleSystem.MinMaxCurve(w.x * 2.2f, AnimationCurve.EaseInOut(0, 0.15f, 1, 1f));
        vel.y = new ParticleSystem.MinMaxCurve(3.2f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(0.45f, 0.55f), new Keyframe(1, 0.12f)));
        vel.z = new ParticleSystem.MinMaxCurve(w.z * 2.2f, AnimationCurve.EaseInOut(0, 0.15f, 1, 1f));
        var nz = core.noise; nz.enabled = true; nz.strength = new ParticleSystem.MinMaxCurve(1.4f, AnimationCurve.Linear(0, 0.4f, 1, 1f));
        nz.frequency = 0.06f; nz.scrollSpeed = 0.08f; nz.octaveCount = 2; nz.quality = ParticleSystemNoiseQuality.Medium; nz.damping = true;
        var size = core.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.55f, 0, 1.6f), new Keyframe(0.5f, 1.7f), new Keyframe(1, 3.4f, 1.4f, 0)));
        var rot = core.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
        var col = core.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.5f), new GradientColorKey(new Color(1.6f, 1.55f, 1.5f), 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        VolumetricFx.Setup(core, EmberMat(VolumetricFx.Smoke(new Color(0.21f, 0.195f, 0.18f), 2.5f, 0.85f, 2.5f), 2.5f), VolumetricFx.EmberFade(1f, 0.07f), 0.1f, 0.8f, 1.6f);
        core.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.YoungestInFront;
        core.Simulate(26f, true, true); core.Play();

        // the wisps: thinner, greyer, round the core and off its edges
        var wisps = Make("Smoke column wisps", null, 26);
        wisps.transform.position = top + Vector3.up * 3f;
        var wm = wisps.main; wm.startLifetime = new ParticleSystem.MinMaxCurve(12f, 18f); wm.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
        wm.startSize = new ParticleSystem.MinMaxCurve(9f, 13f); wm.startColor = new Color(1.6f, 1.55f, 1.5f, 0.2f);
        var we = wisps.emission; we.enabled = true; we.rateOverTime = 0.8f;
        var ws = wisps.shape; ws.enabled = true; ws.shapeType = ParticleSystemShapeType.Sphere; ws.radius = 2.5f;
        var wv = wisps.velocityOverLifetime; wv.enabled = true; wv.space = ParticleSystemSimulationSpace.World;
        var one = AnimationCurve.Constant(0, 1, 1f);      // all three the same kind of curve, or Unity complains every frame
        wv.x = new ParticleSystem.MinMaxCurve(w.x * 2.6f, one); wv.y = new ParticleSystem.MinMaxCurve(2.4f, AnimationCurve.Linear(0, 1f, 1, 0.3f)); wv.z = new ParticleSystem.MinMaxCurve(w.z * 2.6f, one);
        var wn = wisps.noise; wn.enabled = true; wn.strength = 1.8f; wn.frequency = 0.1f; wn.scrollSpeed = 0.1f; wn.octaveCount = 1; wn.quality = ParticleSystemNoiseQuality.Low;
        var wz = wisps.sizeOverLifetime; wz.enabled = true; wz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.7f, 1, 2.6f));
        var wc = wisps.colorOverLifetime; wc.enabled = true; wc.color = Fade(Color.white, 0.12f, 0.45f);
        VolumetricFx.Setup(wisps, VolumetricFx.Smoke(new Color(0.3f, 0.285f, 0.27f), 0f, 0.45f, 2.5f), null, -1f, -0.5f, 1.2f);
        wisps.Simulate(18f, true, true); wisps.Play();

        // the fire at its foot: a few big flipbook flames, licking up into the smoke
        var fire = Make("Fire glow", null, 14);
        fire.transform.position = top + Vector3.down * 0.6f;
        var fm = fire.main; fm.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.5f); fm.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
        fm.startSize = new ParticleSystem.MinMaxCurve(2.6f, 4f);
        var fe = fire.emission; fe.enabled = true; fe.rateOverTime = 7f;
        var fs = fire.shape; fs.enabled = true; fs.shapeType = ParticleSystemShapeType.Hemisphere; fs.radius = 1.6f; fs.rotation = new Vector3(-90, 0, 0);
        var fsz = fire.sizeOverLifetime; fsz.enabled = true; fsz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.7f, 1, 1.2f));
        var fc = fire.colorOverLifetime; fc.enabled = true; fc.color = Fade(Color.white, 0.12f, 0.55f);
        VolumetricFx.Setup(fire, VolumetricFx.Fire(3f, 0.3f, 0.8f), null, 0f, 0f, 1.2f, 0.85f, 0.4f);
        fire.Play();

        // embers going up on the heat, out on the wind
        var emb = Make("Column embers", glowMat, 24);
        emb.transform.position = top;
        var bm = emb.main; bm.startLifetime = new ParticleSystem.MinMaxCurve(2f, 4f); bm.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
        bm.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        var be = emb.emission; be.enabled = true; be.rateOverTime = 6f;
        var bs = emb.shape; bs.enabled = true; bs.shapeType = ParticleSystemShapeType.Cone; bs.angle = 25f; bs.radius = 1.4f; bs.rotation = new Vector3(-90, 0, 0);
        var bv = emb.velocityOverLifetime; bv.enabled = true; bv.space = ParticleSystemSimulationSpace.World; bv.x = w.x * 2.5f; bv.y = 2.2f; bv.z = w.z * 2.5f;
        var bn = emb.noise; bn.enabled = true; bn.strength = 1.2f; bn.frequency = 0.6f; bn.quality = ParticleSystemNoiseQuality.Low;
        var bc = emb.colorOverLifetime; bc.enabled = true; bc.color = Fade(Color.white, 0.05f, 0.5f);
        emb.Play();
    }

    void Column(Vector3 top)
    {
        if (VolumetricFx.Ready) { VolumetricColumn(top); return; }
        var ps = Make("Smoke column", smokeMat, 140);
        ps.transform.position = top;
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(18f, 26f); m.startSpeed = 0f;
        m.startSize = new ParticleSystem.MinMaxCurve(4f, 7f); m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.16f, 0.15f, 0.14f, 1f), new Color(0.26f, 0.24f, 0.22f, 1f));
        var em = ps.emission; em.enabled = true; em.rateOverTime = 4.5f;
        var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 2.5f;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(wind.x * 1.6f, AnimationCurve.Linear(0, 0.3f, 1, 1f));
        vel.y = new ParticleSystem.MinMaxCurve(2.4f, AnimationCurve.Linear(0, 1f, 1, 0.45f));
        vel.z = new ParticleSystem.MinMaxCurve(wind.z * 1.6f, AnimationCurve.Linear(0, 0.3f, 1, 1f));
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.7f, 1, 4.2f));
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(new Color(0.55f, 0.5f, 0.45f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(new Color(1.5f, 1.45f, 1.4f), 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.06f), new GradientAlphaKey(0.55f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var r = ps.GetComponent<ParticleSystemRenderer>(); r.maxParticleSize = 4f; r.sortMode = ParticleSystemSortMode.YoungestInFront;
        ps.Simulate(20f, true, true);                    // already burning when the game starts
        ps.Play();

        // the fire at its foot: a few hot, short-lived blobs
        var fire = Make("Fire glow", glowMat, 30);
        fire.transform.position = top + Vector3.down * 0.5f;
        var fm = fire.main; fm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f); fm.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        fm.startSize = new ParticleSystem.MinMaxCurve(1.2f, 3f);
        var fe = fire.emission; fe.enabled = true; fe.rateOverTime = 12f;
        var fs = fire.shape; fs.enabled = true; fs.shapeType = ParticleSystemShapeType.Hemisphere; fs.radius = 1.8f; fs.rotation = new Vector3(-90, 0, 0);
        var fc = fire.colorOverLifetime; fc.enabled = true; fc.color = Fade(Color.white, 0.2f, 0.5f);
        fire.Play();
    }

    ParticleSystem Make(string name, Material mat, int max)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.loop = true; m.playOnAwake = false; m.maxParticles = max; m.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        var r = go.GetComponent<ParticleSystemRenderer>(); if (mat) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }

    static ParticleSystem.MinMaxGradient Fade(Color c, float inAt, float outFrom)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inAt), new GradientAlphaKey(1f, outFrom), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    static Texture2D Soft(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
            px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }

    // a billowing puff: several octaves of noise inside a soft circle, lit a little from above
    static Texture2D Puff(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n, v = (y + 0.5f) / n, dx = u * 2 - 1, dy = v * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float fbm = 0, amp = 0.5f, fr = 3f;
            for (int o = 0; o < 4; o++) { fbm += amp * Mathf.PerlinNoise(u * fr + 11.3f * o, v * fr + 7.1f * o); amp *= 0.5f; fr *= 2.1f; }
            float a = Mathf.Clamp01((1f - r) * 1.6f) * Mathf.Clamp01(fbm * 1.9f - 0.35f);
            float shade = Mathf.Lerp(0.72f, 1f, Mathf.Clamp01(v * 0.8f + fbm * 0.4f));
            byte c = (byte)(shade * 255f);
            px[y * n + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }
}
