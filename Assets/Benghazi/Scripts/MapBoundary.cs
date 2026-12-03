using UnityEngine;

// The edge of the playable map, the way shooters do it when the world does not go on: a band of thick smoke
// drifting along the border instead of a wall, and a warning when the player walks into it - "return to the
// combat area" with a countdown, then health drains until he turns back (or dies).
//   half       the map is the square -half..half on x and z (the city data's own frame)
//   inset      the danger starts this far inside the edge; the smoke is drawn from there outwards
public class MapBoundary : MonoBehaviour
{
    public float half = 230f, inset = 6f, smokeDepth = 40f;
    public float graceSeconds = 3f, damagePerSecond = 9f;
    public Vector3 wind = new Vector3(0.8f, 0f, 0.3f);

    PlayerHealth health; Transform player;
    float outsideFor, pending;
    GUIStyle big, small;
    Texture2D red;

    void Start()
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader)
        {
            var mat = new Material(shader) { mainTexture = Puff(128) };
            // one long emitter per land side, puffs spread along the whole border and drifting slowly. The sea is
            // its own edge: no smoke over the water (it hid the sea from the whole Corniche and cost frames).
            foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                if (!IsSea(side)) Side(side, mat); else seaSides.Add(side);
        }
        red = new Texture2D(1, 1); red.SetPixel(0, 0, Color.white); red.Apply();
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
        if (!health) { health = FindFirstObjectByType<PlayerHealth>(); if (health) player = health.transform; }
        if (!health || health.Dead) { outsideFor = 0; pending = 0; return; }
        float d = Depth(player.position);
        if (d <= 0f) { outsideFor = Mathf.Max(0, outsideFor - Time.deltaTime * 2f); pending = 0; return; }
        outsideFor += Time.deltaTime;
        if (outsideFor < graceSeconds) return;
        // drains faster the deeper he goes, applied in small steps so the hurt effects do not flicker every frame
        pending += damagePerSecond * (1f + d / 15f) * Time.deltaTime;
        if (pending >= 4f) { health.Damage(pending, player.position - player.position.normalized * 5f); pending = 0f; }
    }

    void OnGUI()
    {
        if (!health || health.Dead || outsideFor <= 0.01f || Depth(player.position) <= 0f) return;
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.04f), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            small = new GUIStyle(big) { fontSize = Mathf.RoundToInt(Screen.height * 0.026f), fontStyle = FontStyle.Normal };
        }
        float k = Mathf.Clamp01(outsideFor / graceSeconds);
        GUI.color = new Color(0.25f, 0.2f, 0.15f, 0.25f + 0.35f * k);              // the smoke closes in
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), red);
        float left = Mathf.Max(0f, graceSeconds - outsideFor);
        GUI.color = Color.black;
        GUI.Label(new Rect(2, Screen.height * 0.3f + 2, Screen.width, 60), "ارجع إلى منطقة القتال  —  RETURN TO THE COMBAT AREA", big);
        GUI.color = new Color(1f, 0.85f, 0.4f);
        GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 60), "ارجع إلى منطقة القتال  —  RETURN TO THE COMBAT AREA", big);
        GUI.color = Color.white;
        GUI.Label(new Rect(0, Screen.height * 0.3f + 60, Screen.width, 40), left > 0 ? $"{left:0.0}" : "الدخان يخنقك  —  the smoke is choking you", small);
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
