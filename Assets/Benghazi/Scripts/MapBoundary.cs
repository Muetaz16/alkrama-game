using UnityEngine;

// The edge of the playable map, the way shooters do it when the world does not go on: a band of thick smoke
// drifting along the border instead of a wall, and a warning when the player walks into it - "return to the
// combat area". The smoke only marks the edge: it hurts no one and kills no one. A player who keeps walking into
// it is eased back towards the city, gently, deeper in a little firmer, never with any harm.
//   half       the map is the square -half..half on x and z (the city data's own frame)
//   inset      the danger starts this far inside the edge; the smoke is drawn from there outwards
public class MapBoundary : MonoBehaviour
{
    public float half = 230f, inset = 6f, smokeDepth = 40f;
    public float pushFrom = 5f, pushRate = 2.2f;           // past this depth into the band he is eased back, m/s per metre deeper
    public Vector3 wind = new Vector3(0.8f, 0f, 0.3f);

    PlayerHealth health; Transform player; CharacterController body;
    float outsideFor;
    GUIStyle big, small;
    Texture2D red;
    // (graphics roadmap, 16 Dec 2026) the smoke is unlit (Sprites/Default): at night it kept its daylight beige and, under the
    // night's exposure, burnt to a cream bank behind the whole city. It now darkens with the light, as the ground mist does
    Material smokeMat; float smokeTintAt;
    static readonly Color SmokeNight = new(0.3f, 0.33f, 0.42f, 1f);

    void Start()
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader)
        {
            var mat = new Material(shader) { mainTexture = Puff(128) }; smokeMat = mat;
            // one long emitter per land side, puffs spread along the whole border and drifting slowly. The sea is
            // its own edge: no smoke over the water (it hid the sea from the whole Corniche and cost frames).
            foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                if (!IsSea(side)) Side(side, mat); else seaSides.Add(side);
        }
        red = new Texture2D(1, 1); red.SetPixel(0, 0, Color.white); red.Apply();
        HideBeyond();
    }

    // Nothing of the city beyond the smoke is drawn. The map data carries a few far buildings (a domed church and
    // its portico about 1 km to the north) standing on nothing: in the haze their feet vanish and the tops hang in
    // the sky over the smoke. Anything lying wholly past the band (and not under the player's reach) is hidden;
    // the ground, the sea and anything that reaches into the map are left alone.
    public static int Hidden;
    void HideBeyond()
    {
        float lim = half + smokeDepth + 20f; Hidden = 0;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            var b = r.bounds;
            bool outside = b.min.x > lim || b.max.x < -lim || b.min.z > lim || b.max.z < -lim;
            if (!outside) continue;
            r.enabled = false; Hidden++;
        }
        if (Hidden > 0) Debug.Log($"[boundary] hid {Hidden} renderers lying wholly beyond the battle area");
    }

    void Side(Vector3 side, Material mat)
    {
        var go = new GameObject("Boundary smoke " + side); go.transform.SetParent(transform, false);
        var along = Vector3.Cross(Vector3.up, side);
        go.transform.SetPositionAndRotation(side * (half - inset + smokeDepth / 2) + Vector3.up * 6f, Quaternion.LookRotation(along));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.loop = true; m.playOnAwake = false; m.maxParticles = 420; m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(16f, 26f); m.startSpeed = 0f;
        m.startSize = new ParticleSystem.MinMaxCurve(14f, 26f); m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.39f, 0.35f, 1f), new Color(0.6f, 0.56f, 0.5f, 1f));
        var em = ps.emission; em.enabled = true; em.rateOverTime = 17f;                 // fewer, it is drawn see-through on top of itself
        var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(smokeDepth, 10f, 2 * (half + smokeDepth));          // x across the band, z along the border
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(wind.x * 0.5f - 0.3f, wind.x * 0.5f + 0.3f);
        vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.6f);
        vel.z = new ParticleSystem.MinMaxCurve(wind.z * 0.5f - 0.3f, wind.z * 0.5f + 0.3f);
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.7f, 1, 1.3f));
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.15f), new GradientAlphaKey(0.75f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.maxParticleSize = 1.5f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        ps.Simulate(25f, true, true);                                               // already thick when the game starts
        ps.Play();
    }

    // A side is the sea when most of the ground along it, just inside the edge, is under the water line.
    readonly System.Collections.Generic.List<Vector3> seaSides = new();
    bool IsSea(Vector3 side)
    {
        var along = Vector3.Cross(Vector3.up, side); int wet = 0, n = 15;
        for (int i = 0; i < n; i++)
        {
            var p = side * (half - inset - 4f) + along * Mathf.Lerp(-half * 0.9f, half * 0.9f, i / (n - 1f));
            if (!Physics.Raycast(new Vector3(p.x, 80f, p.z), Vector3.down, out var h, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                || h.point.y < PlayerController.WaterLevel + 0.05f) wet++;
        }
        return wet > n * 0.4f;
    }

    // how far past the start of the danger band the player is (0 = safe). Out to sea he swims: no smoke there,
    // and only far out (past the band the land sides have) does it start to hurt.
    float Depth(Vector3 p)
    {
        float d = 0f;
        foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
        {
            float e = Vector3.Dot(p, side) - (half - inset);
            if (seaSides.Contains(side)) e -= smokeDepth;
            d = Mathf.Max(d, e);
        }
        return d;
    }

    void Update()
    {
        if (smokeMat && Time.unscaledTime >= smokeTintAt) { smokeTintAt = Time.unscaledTime + 0.25f; smokeMat.color = Color.Lerp(Color.white, SmokeNight, TimeOfDay.NightWeight); }
        if (!health) { health = FindFirstObjectByType<PlayerHealth>(); if (health) { player = health.transform; body = health.GetComponent<CharacterController>(); } }
        if (!health || health.Dead) { outsideFor = 0; return; }
        float d = Depth(player.position);
        if (d <= 0f) { outsideFor = Mathf.Max(0, outsideFor - Time.deltaTime * 2f); return; }
        outsideFor += Time.deltaTime;
        // no damage of any kind: past a few metres in, a soft push back towards the middle of the map
        if (d > pushFrom)
        {
            var p = player.position; var inward = Mathf.Abs(p.x) >= Mathf.Abs(p.z) ? new Vector3(-Mathf.Sign(p.x), 0, 0) : new Vector3(0, 0, -Mathf.Sign(p.z));
            var step = inward * Mathf.Min(6f, (d - pushFrom) * pushRate) * Time.deltaTime;
            if (body && body.enabled) body.Move(step); else player.position += step;
        }
    }

    /// <summary>How deep the player is in the smoke band (0 = inside the combat area). For tests.</summary>
    public float PlayerDepth => player ? Depth(player.position) : 0f;

    void OnGUI()
    {
        if (!health || health.Dead || outsideFor <= 0.01f || Depth(player.position) <= 0f) return;
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.04f), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            small = new GUIStyle(big) { fontSize = Mathf.RoundToInt(Screen.height * 0.026f), fontStyle = FontStyle.Normal };
        }
        float k = Mathf.Clamp01(outsideFor / 1.5f);
        GUI.color = new Color(0.25f, 0.2f, 0.15f, 0.15f + 0.3f * k);               // the smoke closes in (it does not hurt)
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), red);
        GUI.color = Color.black;
        GUI.Label(new Rect(2, Screen.height * 0.3f + 2, Screen.width, 60), "ارجع إلى منطقة القتال  —  RETURN TO THE COMBAT AREA", big);
        GUI.color = new Color(1f, 0.85f, 0.4f);
        GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 60), "ارجع إلى منطقة القتال  —  RETURN TO THE COMBAT AREA", big);
        GUI.color = Color.white;
        GUI.Label(new Rect(0, Screen.height * 0.3f + 60, Screen.width, 40), "حدود منطقة المعركة  —  the edge of the battle area", small);
        GUI.color = Color.white;
    }

    // a billowing puff texture
    static Texture2D Puff(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n, v = (y + 0.5f) / n, dx = u * 2 - 1, dy = v * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float fbm = 0, amp = 0.5f, fr = 3f;
            for (int o = 0; o < 4; o++) { fbm += amp * Mathf.PerlinNoise(u * fr + 5.3f * o, v * fr + 9.1f * o); amp *= 0.5f; fr *= 2.1f; }
            float a = Mathf.Clamp01((1f - r) * 1.5f) * Mathf.Clamp01(fbm * 1.8f - 0.25f);
            byte c = (byte)(Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(v * 0.7f + fbm * 0.4f)) * 255f);
            px[y * n + x] = new Color32(c, c, c, (byte)(a * 255f));
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }
}
