using System.Collections.Generic;
using UnityEngine;

// THE CITY'S MICRO-RELIEF, BY THE SUN (owner's third lighting brief, 15 Dec 2026 night: "secondary 2K detail normal maps on
// concrete, rubble, asphalt and masonry, blended with the primary normals, their strength scaled by the sun's angle").
//
// The detail normals themselves are on the materials, set by the editor at build time (DetailNormalAssets: the project's
// PolyHaven 2K normals - worn asphalt, precast paving, painted plaster, broken wall, coast sand - on every street, wall,
// rubble and sand material that had none, tiled 16x their main map; the 80 facades and the street pack keep the ones the
// owner's polish passes gave them). URP's Lit blends them with the main normal map itself (_DETAIL_MULX2).
//
// Here, at run time: one look over the scene's renderers (2 s after the start, and again at 10 s for what the city places
// late), then only numbers on those materials when the light has moved -
//  - the detail strength x the profile's relief x (1.35 with the sun on the horizon .. 0.85 with it overhead): a grazing sun
//    shows the pores and the cracks, a high one flattens them, as it does on real concrete;
//  - the dew: the street's smoothness raised toward wet (dawn 0.55), never lowered.
// No material is made: the scene's own are changed and put back when the clock goes (in the editor they are the project's
// assets).
public static class EnvironmentDetailNormalMapper
{
    static readonly bool Off = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nodetailsun") >= 0;
    class Mat { public Material m; public float scale, smooth; public bool ground; }
    static readonly List<Mat> list = new List<Mat>();
    static readonly HashSet<Material> seen = new HashSet<Material>();
    static readonly List<Material> tmp = new List<Material>();
    static int passes; static float k = -1f, dewAt = -1f, lastK = 1f;
    static readonly int DetNorm = Shader.PropertyToID("_DetailNormalMap"), DetScale = Shader.PropertyToID("_DetailNormalMapScale"), SmoothId = Shader.PropertyToID("_Smoothness");
    static bool hooked;

    public static void Tick(TimeOfDaySystem s)
    {
        if (Off) return;
        if (!hooked) { hooked = true; Application.quitting += Restore; }
        float t = Time.timeSinceLevelLoad;
        if ((passes == 0 && t > 2f) || (passes == 1 && t > 10f)) { passes++; Collect(); k = -1f; }
        if (list.Count == 0) return;
        float el = Mathf.Max(0f, s.S.Elevation) * Mathf.Deg2Rad;
        float want = s.S.relief * Mathf.Lerp(1.35f, 0.85f, Mathf.Sin(el));
        float dew = Mathf.Clamp01(s.S.dew);
        if (Mathf.Abs(want - k) < 0.01f && Mathf.Abs(dew - dewAt) < 0.01f) return;
        k = want; dewAt = dew; lastK = want;
        foreach (var e in list)
        {
            if (!e.m) continue;
            e.m.SetFloat(DetScale, e.scale * k);
            if (e.ground) e.m.SetFloat(SmoothId, e.smooth + dew * 0.3f * Mathf.Max(0f, 0.6f - e.smooth));
        }
    }

    static void Collect()
    {
        var rs = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var r in rs)
        {
            if (!r || r is SkinnedMeshRenderer || r is ParticleSystemRenderer || r.gameObject.layer == ViewModel.GunLayer || r.gameObject.layer == ViewModel.ArmsLayer) continue;
            r.GetSharedMaterials(tmp);
            foreach (var m in tmp)
            {
                if (!m || seen.Contains(m) || !m.HasProperty(DetNorm) || !m.GetTexture(DetNorm) || !m.IsKeywordEnabled("_DETAIL_MULX2")) continue;
                seen.Add(m);
                string n = m.name.ToLowerInvariant();
                bool ground = n.Contains("asphalt") || n.Contains("road") || n.Contains("sidewalk") || n.Contains("kerb") || n.Contains("paving") || n.Contains("pavement") || n.Contains("manhole");
                list.Add(new Mat { m = m, scale = m.GetFloat(DetScale), smooth = m.HasProperty(SmoothId) ? m.GetFloat(SmoothId) : 0f, ground = ground && m.HasProperty(SmoothId) });
            }
        }
    }

    public static void Restore()
    {
        foreach (var e in list) if (e.m) { e.m.SetFloat(DetScale, e.scale); if (e.ground) e.m.SetFloat(SmoothId, e.smooth); }
        list.Clear(); seen.Clear(); passes = 0; k = -1f; dewAt = -1f;
    }

    public static string Line() => Off ? "detail sun off" : $"detail normals on {list.Count} materials ({Ground()} wet-able) x{lastK:F2}";
    static int Ground() { int n = 0; foreach (var e in list) if (e.ground) n++; return n; }
}
