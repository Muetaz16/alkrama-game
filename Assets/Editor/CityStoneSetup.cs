using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// (16 Dec 2026, the cinematic pass) Gives the web city's bare surfaces a real one: every flat-colour glTF material, the palace's
// smeared rubble, the facades whose "texture" is a 64-pixel noise, and the kerbs / broken stone whose coordinates stretch the scan
// go over to Benghazi/CityStone (a scan laid by the place in the world). Colours stay; nothing moves. Safe to run again.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod CityStoneSetup.Run
public static class CityStoneSetup
{
    const string Mats = "Assets/Benghazi/Materials", PH = "Assets/Benghazi/Textures/PolyHaven", PH2 = "Assets/Benghazi/Textures/PolyHaven2k";
    static Shader shader;

    // scan, repeats per metre, relief, smoothness, dust and grime
    readonly struct Kind { public readonly string scan; public readonly float tile, bump, smooth, dirt; public Kind(string s, float t, float b, float g, float d) { scan = s; tile = t; bump = b; smooth = g; dirt = d; } }
    static readonly Kind Plaster = new("damaged_plaster", 0.33f, 1.1f, 0.12f, 0.85f), Broken = new("broken_wall", 0.4f, 1.5f, 0.08f, 0.9f), Rubble = new("broken_wall", 0.55f, 1.8f, 0.06f, 1f),
        Painted = new("painted_plaster_wall", 0.7f, 0.9f, 0.3f, 0.7f), Concrete = new("cracked_concrete_wall", 0.5f, 1.2f, 0.14f, 0.8f), Paving = new("precast_stone_paving", 0.45f, 1.2f, 0.16f, 0.7f), Stone = new("rock_boulder_dry", 0.45f, 1.5f, 0.1f, 0.7f);

    static readonly (string mat, Kind k, Color c)[] Named =
    {
        ("Rubble", Rubble, new Color(0.56f, 0.51f, 0.45f)), ("Rock", Stone, new Color(0.5f, 0.46f, 0.41f)),
        ("Detail_RuinStone", Stone, new Color(0.62f, 0.54f, 0.44f)), ("Detail_RubbleChunk", Rubble, new Color(0.58f, 0.53f, 0.46f)), ("Detail_RubbleHeap", Rubble, new Color(0.5f, 0.45f, 0.39f)),
        ("Detail_Kerb", Concrete, new Color(0.54f, 0.52f, 0.48f)), ("Detail_KerbWhite", Concrete, new Color(0.62f, 0.6f, 0.55f)), ("Detail_KerbBlack", Concrete, new Color(0.36f, 0.35f, 0.33f)),
        ("Detail_Barrier", Concrete, new Color(0.56f, 0.54f, 0.5f)), ("Detail_BalconySlab", Concrete, new Color(0.56f, 0.52f, 0.46f)), ("Detail_KitFrame", Concrete, new Color(0.6f, 0.57f, 0.52f)),
        ("Detail_Sidewalk", Paving, new Color(0.56f, 0.53f, 0.48f)),
        // the houses' kit: 79,000 m2 of columns, cornices and balconies whose scan times its tint came out near black (albedo 0.077),
        // and plaster whose scan showed one brick pattern over every house
        ("Detail_KitTrim", Concrete, new Color(0.63f, 0.58f, 0.5f)), ("Detail_KitStone", Paving, new Color(0.55f, 0.51f, 0.45f)),
        ("Detail_KitPlaster0", Plaster, new Color(0.69f, 0.6f, 0.47f)), ("Detail_KitPlaster1", Painted, new Color(0.65f, 0.57f, 0.48f)), ("Detail_KitPlaster2", Plaster, new Color(0.72f, 0.64f, 0.53f)),
        ("Detail_KitPlaster3", Painted, new Color(0.61f, 0.54f, 0.46f)), ("Detail_KitPlaster4", Plaster, new Color(0.67f, 0.61f, 0.53f)), ("Detail_KitPlaster5", Painted, new Color(0.7f, 0.67f, 0.61f)),
        ("Detail_KitPlasterRuined", Plaster, new Color(0.58f, 0.49f, 0.38f)),
        ("Detail_FenceWhite", Plaster, new Color(0.72f, 0.69f, 0.63f)), ("Detail_FenceCap", Concrete, new Color(0.64f, 0.61f, 0.56f)),
        ("Detail_Zawiya_Plaster", Plaster, new Color(0.72f, 0.68f, 0.6f)), ("Detail_Zawiya_Trim", Plaster, new Color(0.58f, 0.52f, 0.44f)), ("Detail_Zawiya_Dome", Plaster, new Color(0.7f, 0.68f, 0.63f)),
    };

    static void Put(Material m, Kind k, Color mean)
    {
        bool two = m.HasProperty("_Cull") && m.GetFloat("_Cull") == 0;
        m.shader = shader; m.shaderKeywords = new string[0];
        Texture2D T(string s) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH2}/{k.scan}_{s}_2k.jpg") ?? AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH}/{k.scan}_{s}_1k.jpg");
        var d = T("diff"); var n = T("nor_gl"); if (!d || !n) { Debug.LogError("[stone] no scan " + k.scan); return; }
        m.SetTexture("_BaseMap", d); m.SetTextureScale("_BaseMap", Vector2.one * k.tile); m.SetTextureOffset("_BaseMap", Vector2.zero);
        m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", k.bump); m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Benghazi/Textures/Baked/{k.scan}_mask.png"));   // its occlusion and smoothness (BakedSurfaces) m.SetTexture("_DetailAlbedoMap", null); m.SetTexture("_DetailNormalMap", null); m.SetTexture("_OcclusionMap", null);
        mean.a = 1; m.SetColor("_BaseColor", mean); m.SetFloat("_Smoothness", k.smooth); m.SetFloat("_Metallic", 0); m.SetFloat("_Parallax", k.dirt * 0.08f);
        m.SetFloat("_Cull", two ? 0 : 2); m.doubleSidedGI = two; m.enableInstancing = true; EditorUtility.SetDirty(m);
    }

    static Color Mean(Texture tex)       // the display colour a texture averages to
    {
        var rt = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var big = RenderTexture.GetTemporary(128, 128, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, big); Graphics.Blit(big, rt); var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(16, 16, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
        RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); RenderTexture.ReleaseTemporary(big); var s = Color.clear; foreach (var c in t.GetPixels()) s += c; Object.DestroyImmediate(t); return s / 256f;
    }

    // a wall that stood three years of sun and dust is never paint-white: the colour a little greyer, never past 0.74
    static Color Aged(Color c)
    {
        float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f; c = Color.Lerp(c, new Color(l, l * 0.97f, l * 0.91f), 0.25f);
        float mx = Mathf.Max(c.r, c.g, c.b); if (mx > 0.74f) c *= 0.74f / mx; c.a = 1; return c;
    }

    public static void Run()
    {
        shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Benghazi/Shaders/CityStone.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader)) { if (shader) foreach (var e in ShaderUtil.GetShaderMessages(shader)) Debug.LogError($"[stone] {e.message} {e.file}:{e.line} {e.messageDetails}"); Debug.LogError("[stone] the shader does not compile"); EditorApplication.Exit(3); return; }
        int named = 0, walls = 0, slots = 0;
        foreach (var (name, k, c) in Named) { var m = AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/{name}.mat"); if (!m) { Debug.LogWarning("[stone] no material " + name); continue; } Put(m, k, c); named++; }
        foreach (var f in Directory.GetFiles(Mats, "Facade_*.mat"))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(f.Replace('\\', '/')); if (!m || m.shader == shader) continue;
            var t = m.GetTexture("_BaseMap"); if (t && Mathf.Max(t.width, t.height) > 128 && !m.name.StartsWith("Facade_image_24")) continue;
            var c = m.GetColor("_BaseColor"); if (t) { var a = Mean(t); c = new Color(c.r * a.r, c.g * a.g, c.b * a.b); }
            Debug.Log($"[stone] wall {m.name} was {(t ? t.width + "x" + t.height : "bare")}, mean {c.r:F2} {c.g:F2} {c.b:F2}"); Put(m, Plaster, Aged(c)); walls++;
        }
        // the houses' frames (columns, beams, lintels) came painted charcoal: black bars all over the streets. Bare cast concrete, weathered
        int frames = 0;
        foreach (var f in Directory.GetFiles(Mats, "Stone_painted_plaster_wall_*.mat"))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(f.Replace('\\', '/')); if (!ColorUtility.TryParseHtmlString("#" + m.name.Substring(m.name.Length - 6), out var c)) continue;
            float mx = Mathf.Max(c.r, c.g, c.b), mn = Mathf.Min(c.r, c.g, c.b); if (mx < 0.14f || mx > 0.3f || (mx - mn) / mx > 0.3f) continue;
            Put(m, Concrete, new Color(0.43f, 0.41f, 0.375f)); frames++;
        }
        // the road: its scan is 2.4 m across, not 5.5 - the gravel was the size of a fist - and a grey, not a brown
        { var m = AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/Asphalt.mat"); m.SetTextureScale("_BaseMap", Vector2.one * 2.3f); m.SetColor("_BaseColor", new Color(1.32f, 1.5f, 1.68f)); EditorUtility.SetDirty(m); }
        Debug.Log($"[stone] {frames} charcoal frames to concrete");
        // the lighthouse is pale limestone (the owner's photographs): the ochre of the houses had turned its scan to rust
        foreach (var f in Directory.GetFiles(Mats, "Facade_image_39*.mat")) { var m = AssetDatabase.LoadAssetAtPath<Material>(f.Replace('\\', '/')); Debug.Log($"[stone] lighthouse {m.name}: scan mean {Mean(m.GetTexture("_BaseMap"))}"); m.SetColor("_BaseColor", new Color(1.75f, 1.9f, 1.7f)); EditorUtility.SetDirty(m); }
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); var made = new Dictionary<Material, Material>();
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
        {
            var ms = r.sharedMaterials; bool ch = false;
            for (int i = 0; i < ms.Length; i++)
            {
                var src = ms[i]; if (!src || !src.HasProperty("baseColorFactor")) continue;
                var tex = src.GetTexture("baseColorTexture"); bool palace = src.name.StartsWith("palace_rubble"); if (tex && !palace) continue;
                if (src.HasProperty("_Surface") && src.GetFloat("_Surface") > 0.5f || src.renderQueue >= 2450) continue;
                if (!made.TryGetValue(src, out var dst))
                {
                    var c = src.GetColor("baseColorFactor"); if (tex) { var a = Mean(tex); c = new Color(c.r * a.r, c.g * a.g, c.b * a.b); }
                    float mx = Mathf.Max(c.r, c.g, c.b), mn = Mathf.Min(c.r, c.g, c.b), sat = (mx - mn) / Mathf.Max(mx, 0.01f);
                    var k = palace ? Rubble : sat > 0.4f || mx < 0.3f ? Painted : Plaster;
                    string name = $"Stone_{(palace ? src.name : k.scan)}_{(int)(c.r * 255):X2}{(int)(c.g * 255):X2}{(int)(c.b * 255):X2}", path = $"{Mats}/{name}.mat";
                    dst = AssetDatabase.LoadAssetAtPath<Material>(path); if (!dst) { dst = new Material(shader); AssetDatabase.CreateAsset(dst, path); }
                    if (palace && mx < 0.4f) c = c * (0.46f / mx);
                    dst.SetFloat("_Cull", src.HasProperty("_Cull") && src.GetFloat("_Cull") == 0 || src.doubleSidedGI ? 0 : 2); Put(dst, k, Aged(c)); made[src] = dst;
                    Debug.Log($"[stone] {name} (two-sided {dst.GetFloat("_Cull") == 0}) e.g. {r.name}");
                }
                ms[i] = dst; ch = true; slots++;
            }
            if (ch) { r.sharedMaterials = ms; EditorUtility.SetDirty(r); }
        }
        // posts, rails, benches and pipes are painted metal or wood, not plaster: a material whose parts are mostly thinner than 0.6 m
        var thick = new Dictionary<Material, List<float>>();
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            foreach (var m in r.sharedMaterials)
                if (m && m.name.StartsWith("Stone_damaged_plaster_"))
                { var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue; var e = Vector3.Scale(mf.sharedMesh.bounds.size, r.transform.lossyScale); var s = new[] { Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z) }; System.Array.Sort(s); if (!thick.TryGetValue(m, out var l)) thick[m] = l = new(); l.Add(s[1]); }
        int thin = 0;
        foreach (var (m, l) in thick) { l.Sort(); if (l[l.Count / 2] >= 0.6f) continue; Put(m, Painted, m.GetColor("_BaseColor")); thin++; Debug.Log($"[stone] thin {m.name}: {l.Count} parts, middle {l[l.Count / 2]:F2} m"); }
        foreach (var f in Directory.GetFiles(Mats, "Facade_image_24*.mat")) { var m = AssetDatabase.LoadAssetAtPath<Material>(f.Replace('\\', '/')); m.SetTextureScale("_BaseMap", Vector2.one * 0.2f); EditorUtility.SetDirty(m); }
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Debug.Log($"[stone] done: {named} named materials, {walls} bare facades, {made.Count} glTF materials on {slots} slots");
    }
}
