using System.Collections.Generic;
using UnityEngine;

// (15 Dec 2026, owner's prompt "the five times of day on the weapons and the city") What the hour does to the surfaces,
// on top of TimeOfDay (which keeps the sun, the photographed sky, the haze and the exposure: a second system over the same
// sun would fight it):
//   weapons   dawn's dew (a fine wet film: smoother, a touch darker), noon's dry matte, the afternoon as it is (its gold
//             glints are the low sun's own, on the edges the bake wore bright), sunset's absorbed copper (a little less
//             gloss), midnight's gun oil (smoother: the moon's glints along the steel)
//   the city  its scanned micro-relief (the detail normals of LookUpgrade / LookPro / StreetPackAssets, 125 materials)
//             stronger under a raking sun - dawn, afternoon, sunset - and softer when the sun stands overhead or at night
//   globals   _BenghaziTod (0..4), _BenghaziDew (0..1), _BenghaziGrazing (the sun's height as 1 - sin: 1 on the horizon)
//             for any shader that wants them
// How: the SHARED materials are set once when the hour changes - every weapon material as GunFactory.Finish hands it
// over, every city material carrying the detail keyword - from the values each had first (kept, put back on quit). Not a
// MaterialPropertyBlock per renderer: in URP a renderer with a property block leaves the SRP Batcher, and the shared
// material keeps the batching and the instancing as they are. Nothing is allocated after the first pass; nothing runs
// between changes but one integer compare a frame.
public class TodFinish : MonoBehaviour
{
    //                                       DAWN   NOON   AFTERN SUNSET MIDNIGHT
    public static readonly float[] GunGloss = { 1.18f, 0.90f, 1.00f, 0.96f, 1.12f, 1.16f };     // x the material's smoothness
    public static readonly float[] GunWet   = { 0.96f, 1.00f, 1.00f, 1.00f, 0.98f, 0.96f };     // x its base colour (a wet film darkens)
    public static readonly float[] Relief   = { 1.30f, 0.80f, 1.25f, 1.15f, 0.85f, 1.0f };     // x the city's detail-normal strength
    public static readonly float[] Dew      = { 0.55f, 0.00f, 0.00f, 0.05f, 0.20f, 0.5f };
    const float MaxGloss = 0.48f;                                                          // the weapons' ceiling (owner, WeaponMatProbe)

    static TodFinish inst;
    static readonly Dictionary<Material, (float gloss, Color col)> guns = new Dictionary<Material, (float, Color)>();
    static readonly Dictionary<Material, float> city = new Dictionary<Material, float>();
    static readonly int Smooth = Shader.PropertyToID("_Smoothness"), Base = Shader.PropertyToID("_BaseColor"), Det = Shader.PropertyToID("_DetailNormalMapScale");
    static readonly int GTod = Shader.PropertyToID("_BenghaziTod"), GDew = Shader.PropertyToID("_BenghaziDew"), GGraze = Shader.PropertyToID("_BenghaziGrazing");
    int shown = -1; float nextCity;
    public static int GunCount => guns.Count; public static int CityCount => city.Count;
    public static bool Off => System.Environment.CommandLine.Contains("-nofinish");         // (the before of a test in one build)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst || Off) return;
        var go = new GameObject("TodFinish"); DontDestroyOnLoad(go); inst = go.AddComponent<TodFinish>();
    }

    /// <summary>A weapon's opaque lit material, from GunFactory.Finish: it takes the hour's finish now and at each change.</summary>
    public static void Register(Material m)
    {
        if (!m || Off || guns.ContainsKey(m) || !m.HasProperty(Smooth)) return;
        guns[m] = (m.GetFloat(Smooth), m.HasProperty(Base) ? m.GetColor(Base) : Color.white);
        ApplyGun(m, TimeOfDay.Current);
    }

    static void ApplyGun(Material m, int t)
    {
        if (!guns.TryGetValue(m, out var b) || t < 0 || t >= GunGloss.Length) return;
        // (16 Dec 2026) the dew and the gun oil raise a material's gloss only up to the weapons' ceiling, 0.48 (WeaponMatProbe):
        //  at dawn x1.18 took the rounds' brass 0.42 -> 0.50, their copper 0.46 -> 0.54 and the optics' paint 0.42 -> 0.50 past it;
        //  a material already above it (none on the guns) keeps its own value
        m.SetFloat(Smooth, Mathf.Clamp01(Mathf.Min(b.gloss * GunGloss[t], Mathf.Max(b.gloss, MaxGloss))));
        if (m.HasProperty(Base)) { var c = b.col * GunWet[t]; c.a = b.col.a; m.SetColor(Base, c); }
    }

    void FindCity()
    {
        // the city's materials with the scanned detail on (found from the scene's renderers; the street pack's come with
        // the city streaming in, so looked for again now and then - a few ms, every 20 s, never in between)
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            foreach (var m in r.sharedMaterials)
                if (m && !city.ContainsKey(m) && !guns.ContainsKey(m) && m.IsKeywordEnabled("_DETAIL_MULX2") && m.HasProperty(Det))
                {
                    city[m] = m.GetFloat(Det);
                    if (shown >= 0) m.SetFloat(Det, city[m] * Relief[shown]);
                }
    }

    void LateUpdate()
    {
        int t = TimeOfDay.Current;
        if (Time.unscaledTime >= nextCity) { nextCity = Time.unscaledTime + 20f; FindCity(); }
        if (t == shown || t < 0 || t >= GunGloss.Length) return;
        shown = t;
        foreach (var m in guns.Keys) if (m) ApplyGun(m, t);
        foreach (var kv in city) if (kv.Key) kv.Key.SetFloat(Det, kv.Value * Relief[t]);
        var p = TimeOfDay.Presets[t];
        Shader.SetGlobalFloat(GTod, t); Shader.SetGlobalFloat(GDew, Dew[t]); Shader.SetGlobalFloat(GGraze, 1f - Mathf.Sin(Mathf.Clamp(p.elevation, 0f, 90f) * Mathf.Deg2Rad));
    }

    void OnApplicationQuit()
    {
        // the first values back (in the editor these are the project's own material assets)
        foreach (var kv in guns) if (kv.Key) { kv.Key.SetFloat(Smooth, kv.Value.gloss); if (kv.Key.HasProperty(Base)) kv.Key.SetColor(Base, kv.Value.col); }
        foreach (var kv in city) if (kv.Key) kv.Key.SetFloat(Det, kv.Value);
    }
}
