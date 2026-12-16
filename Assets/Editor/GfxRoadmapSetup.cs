using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Graphics roadmap (15 Dec 2026), the editor half: run before every build (SoldierSetup.BuildWindows) and from the menu.
//   1. URP's decal feature on the game's renderer (URP_Renderer): screen space (no DBuffer and no depth-normal prepass on
//      the forward renderer), normals from depth with 5 samples, drawn to 150 m. Added once; never touched again after.
//   2. The decal materials in Resources/Decals (bullet hole, soot) on URP's own decal shader, so the shader is in the
//      player, with the textures Tools/decal_textures.py draws (imported here: sRGB base with alpha, a normal map).
//   3. The kit's window panes (Detail_KitGlass) and the dark backing of its broken windows (Detail_KitDark) on
//      Benghazi/WindowInterior: a room behind every window instead of a black slab (the material names stay, so
//      Interiors.cs and FloatDebug still find them).
public static class GfxRoadmapSetup
{
    const string Renderer = "Assets/Settings/URP_Renderer.asset", Dir = "Assets/Resources/Decals";

    [MenuItem("Benghazi/Graphics roadmap: decals")]
    public static void EnsureAll()
    {
        EnsureDecalFeature();
        EnsureDecalMaterials();
        EnsureWindowMaterials();
        AssetDatabase.SaveAssets();
    }

    static void EnsureDecalFeature()
    {
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Renderer);
        if (!data) { Debug.LogWarning("[gfx] no renderer at " + Renderer); return; }
        var f = data.rendererFeatures.OfType<DecalRendererFeature>().FirstOrDefault();
        if (!f)
        {
            f = ScriptableObject.CreateInstance<DecalRendererFeature>(); f.name = "Decals";
            AssetDatabase.AddObjectToAsset(f, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out string _, out long id);
            var so = new SerializedObject(data);
            var feats = so.FindProperty("m_RendererFeatures"); var map = so.FindProperty("m_RendererFeatureMap");
            feats.arraySize++; feats.GetArrayElementAtIndex(feats.arraySize - 1).objectReferenceValue = f;
            map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("[gfx] decal feature added to " + Renderer);
        }
        var fs = new SerializedObject(f);
        fs.FindProperty("m_Settings.technique").enumValueIndex = 2;                       // ScreenSpace
        fs.FindProperty("m_Settings.maxDrawDistance").floatValue = 150f;
        fs.FindProperty("m_Settings.screenSpaceSettings.normalBlend").enumValueIndex = 1; // Medium
        fs.ApplyModifiedPropertiesWithoutUndo();
        f.SetActive(true);
        EditorUtility.SetDirty(f); EditorUtility.SetDirty(data);
    }

    public static void EnsureWindowMaterials()
    {
        var sh = Shader.Find("Benghazi/WindowInterior");
        if (!sh) { Debug.LogWarning("[gfx] Benghazi/WindowInterior not found"); return; }
        foreach (var (name, glass) in new[] { ("Detail_KitGlass", 1f), ("Detail_KitDark", 0f) })
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Benghazi/Materials/{name}.mat");
            if (!m) { Debug.LogWarning("[gfx] no " + name); continue; }
            var col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : new Color(0.09f, 0.095f, 0.1f);
            if (m.shader != sh) m.shader = sh;
            m.SetFloat("_Glass", glass); m.SetColor("_BaseColor", col); m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }
    }

    static void EnsureDecalMaterials()
    {
        var shader = Shader.Find("Shader Graphs/Decal");
        if (!shader) { Debug.LogWarning("[gfx] URP's decal shader not found"); return; }
        Texture2D Tex(string name, bool normal)
        {
            string p = $"{Dir}/{name}.png";
            var imp = AssetImporter.GetAtPath(p) as TextureImporter; if (!imp) { Debug.LogWarning("[gfx] missing " + p + " (run Tools/decal_textures.py)"); return null; }
            bool ch = false;
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; ch = true; }
            if (!normal && (!imp.alphaIsTransparency || !imp.sRGBTexture)) { imp.alphaIsTransparency = true; imp.sRGBTexture = true; ch = true; }
            if (imp.wrapMode != TextureWrapMode.Clamp || imp.anisoLevel != 8 || !imp.mipmapEnabled || imp.textureCompression != TextureImporterCompression.CompressedHQ)
            { imp.wrapMode = TextureWrapMode.Clamp; imp.anisoLevel = 8; imp.mipmapEnabled = true; imp.textureCompression = TextureImporterCompression.CompressedHQ; ch = true; }
            if (ch) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        void Mat(string name, Texture2D b, Texture2D n, float normalBlend, int order)
        {
            string p = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (!m) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, p); }
            m.shader = shader;
            if (b) m.SetTexture("Base_Map", b);
            if (n) m.SetTexture("Normal_Map", n); m.SetFloat("Normal_Blend", n ? normalBlend : 0f);
            m.SetFloat("_DrawOrder", order); m.enableInstancing = true;
            m.SetFloat("_AffectNormal", n ? 1f : 0f);
            EditorUtility.SetDirty(m);
        }
        Mat("BulletHole", Tex("bullet_hole_base", false), Tex("bullet_hole_normal", true), 0.85f, 2);
        Mat("Soot", Tex("soot_base", false), null, 0f, 1);
    }
}
