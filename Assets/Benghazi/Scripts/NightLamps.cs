using UnityEngine;

// (16 Dec 2026, the night streets) The city's street lights (made by NightStreetSetup) and its lit windows: they come on at dusk with
// the clock (TimeOfDay.NightWeight) and go out at dawn. Every lamp's glass glows; only the nearest are real lights (MaxLit within
// FadeEnd of the camera, fading out before it), and only the nearest of those throw shadows (MaxShadows) - so the cost stays that of
// a street, not of the city. Most wall lamps are warm bulbs, one in five a white LED, the poles high-pressure sodium; one LED on a
// generator is not quite steady. The windows (WindowInterior) are told where the streets are: there more rooms have a brighter lamp.
//   -lampgain N   the lamps' strength over their own (6: at 1 the pools under them were lost beside the moon)       -streetwindows N   share of the rooms lit at night       -lamps N   real lights
public class NightLamps : MonoBehaviour
{
    public Light[] lights; public Renderer[] glass; public float[] power; public Color[] tint; public int unsteady = -1;
    public Renderer[] poleGlass;
    public Vector3 centre; public float radius = 30f;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor"), StreetNight = Shader.PropertyToID("_StreetNight"), StreetWin = Shader.PropertyToID("_StreetNightWin");
    static readonly float Gain = Arg("-lampgain", 6f), WindowShare = Arg("-streetwindows", 0.22f);
    static readonly int MaxLit = (int)Arg("-lamps", 16f); const int MaxShadows = 6; const float FadeStart = 50f, FadeEnd = 70f;
    MaterialPropertyBlock mpb; float glowShown = -1f, pick; int[] order; float[] dist; Material[] poleMats;

    void OnEnable() { mpb ??= new MaterialPropertyBlock(); glowShown = -1f; pick = 0f; }
    void OnDisable() { Shader.SetGlobalVector(StreetNight, Vector4.zero); }

    void Update()
    {
        if (lights == null || lights.Length == 0) return;
        float night = TimeOfDay.NightWeight, on = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.75f, night));
        Shader.SetGlobalVector(StreetNight, new Vector4(centre.x, centre.y, centre.z, radius));
        Shader.SetGlobalVector(StreetWin, new Vector4(WindowShare, 2.4f, 0, 0));

        // the glow of every glass: only when the dusk changes it
        if (Mathf.Abs(on - glowShown) > 0.002f)
        {
            for (int i = 0; i < glass.Length; i++) if (glass[i]) { glass[i].GetPropertyBlock(mpb); mpb.SetColor(Emission, tint[i] * (6f * on)); glass[i].SetPropertyBlock(mpb); }
            if (poleGlass != null)
            {
                if (poleMats == null) { poleMats = new Material[poleGlass.Length]; for (int i = 0; i < poleGlass.Length; i++) if (poleGlass[i]) { var ms = poleGlass[i].materials; foreach (var m in ms) if (m && m.name.StartsWith("Detail_LampGlass")) { m.EnableKeyword("_EMISSION"); poleMats[i] = m; } } }
                foreach (var m in poleMats) if (m) m.SetColor(Emission, new Color(1f, 0.64f, 0.33f) * (5f * on));      // (one in five is out, but its glass is one mesh with the rest)
            }
            glowShown = on;
        }

        // which are real lights: four times a second, the nearest to the camera
        var cam = Camera.main; var at = cam ? cam.transform.position : transform.position;
        if (order == null || order.Length != lights.Length) { order = new int[lights.Length]; dist = new float[lights.Length]; for (int i = 0; i < order.Length; i++) order[i] = i; pick = 0f; }
        if (on > 0f && (pick -= Time.unscaledDeltaTime) <= 0f)
        {
            pick = 0.25f;
            for (int i = 0; i < lights.Length; i++) dist[i] = lights[i] ? (lights[i].transform.position - at).sqrMagnitude : 1e12f;
            System.Array.Sort(order, (a, b) => dist[a].CompareTo(dist[b]));
            for (int r = 0; r < order.Length; r++) { var l = lights[order[r]]; if (!l) continue; var sh = r < MaxShadows ? LightShadows.Soft : LightShadows.None; if (l.shadows != sh) l.shadows = sh; }
        }
        float t = Time.time;
        for (int r = 0; r < order.Length; r++)
        {
            int i = order[r]; var l = lights[i]; if (!l) continue;
            float d = Mathf.Sqrt((l.transform.position - at).sqrMagnitude), k = r < MaxLit ? on * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FadeStart, FadeEnd, d))) : 0f;
            if (i == unsteady && k > 0) k *= 0.9f + 0.1f * Mathf.PerlinNoise(t * 7f, 3.1f) - (Mathf.PerlinNoise(t * 0.6f, 9.7f) > 0.82f ? 0.35f : 0f);   // a generator's hum, and now and then a dip
            bool en = k > 0.01f; if (l.enabled != en) l.enabled = en; if (en) l.intensity = power[i] * k * Gain;
        }
    }

    static float Arg(string key, float v) { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, key); return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : v; }
}
