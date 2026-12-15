using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// THE SECOND NORMAL LAYER, ON THE MATERIALS THEMSELVES (owner's third lighting brief, 15 Dec 2026 night: "dual-layer normal
// mapping - the primary PBR normal and a high-frequency detail normal tiled 16-24x - on environment and weapon meshes").
// Run by the build (TimeOfDayProfileAssets.EnsureAll) and from the menu. Only fills what is empty: a material that already
// has a detail normal (the 80 facades' plaster, the street pack's grit - the owner's polish passes) is left as it is, so
// running it again changes nothing.
//   City: every opaque URP/Lit street, wall, rubble and sand material of Assets/Benghazi/Materials gets the project's own
//         PolyHaven 2K normal of its kind (worn asphalt, precast paving, painted plaster, broken wall, worn concrete, coast
//         sand) at 16x its main map's tiling. EnvironmentDetailNormalMapper scales its strength by the sun at run time.
//   Guns: every opaque URP/Lit material of the arsenal (Resources/Weapons, BlenderKit guns) gets Lighting/Detail/
//         metal_micro_normal (machining lines, phosphate grain, pits; Tools/lighting_detail_textures.py) at 20x.
//   Variants: GunCamo's painted guns switch their metal sheet off at run time; the keyword set that leaves (the detail, the
//         normal map, the occlusion, without the sheet) is held by one small material each in Resources/Lighting/Variants,
//         so the build keeps that shader variant instead of stripping it.
public static class DetailNormalAssets
{
    const string Ph = "Assets/Benghazi/Textures/PolyHaven2k/";
    const string Micro = "Assets/Resources/Lighting/Detail/metal_micro_normal.png", Dirt = "Assets/Resources/Lighting/Detail/lens_dirt.png";
    const string VariantFolder = "Assets/Resources/Lighting/Variants";
    static readonly (string tex, float scale, string[] keys)[] Kinds =
    {
        ("worn_asphalt_nor_gl_2k.jpg", 0.6f, new[] { "asphalt", "road", "manhole" }),
        ("precast_stone_paving_nor_gl_2k.jpg", 0.5f, new[] { "sidewalk", "kerb", "paving", "patch" }),
        ("concrete_floor_worn_001_nor_gl_2k.jpg", 0.6f, new[] { "concrete", "crater", "shellhole", "pocks", "crack", "kitblock", "balcony", "roofroom", "fracture" }),
        ("broken_wall_nor_gl_2k.jpg", 0.6f, new[] { "rubble", "ruin", "stone", "boulder", "brick" }),
        ("painted_plaster_wall_nor_gl_2k.jpg", 0.4f, new[] { "plaster", "wallgrime", "fence", "zawiya", "trim" }),
        ("coast_sand_02_nor_gl_2k.jpg", 0.5f, new[] { "sanddrift", "sandsheet", "spilledsand", "outskirtsground" }),
    };
    static readonly string[] NotCity = { "car", "glass", "sign", "paper", "plastic", "wire", "chrome", "lamp", "prop_", "tyre", "rim", "metal", "shutter",
                                         "door", "dish", "drum", "frond", "grass", "graffiti", "bullethole", "soot", "rainstreak", "sandbag", "burlap", "rebar", "rust", "pole", "pipe" };

    [MenuItem("Benghazi/Lighting/Fill detail normals (city and guns)")]
    public static void EnsureAll()
    {
        Import(Micro, true); Import(Dirt, false);
        var micro = AssetDatabase.LoadAssetAtPath<Texture2D>(Micro);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        int city = 0, guns = 0, variants = 0;
        var gunSets = new HashSet<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Benghazi/Materials" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid); var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!Fits(m, lit)) continue;
            string n = m.name.ToLowerInvariant();
            if (NotCity.Any(n.Contains) || path.Contains("/Cars/") || path.Contains("/Vehicles/") || path.Contains("/Wildlife/")) continue;
            var kind = Kinds.FirstOrDefault(k => k.keys.Any(n.Contains)); if (kind.tex == null) continue;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Ph + kind.tex); if (!tex) continue;
            Fill(m, tex, kind.scale, 16f); city++;
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Benghazi/Resources/Weapons", "Assets/ThirdParty/BlenderKit/Resources/Guns" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (!micro || !Fits(m, lit) && !(m && m.shader == lit && m.GetTexture("_DetailNormalMap") == micro)) continue;
            if (!m.GetTexture("_DetailNormalMap")) { Fill(m, micro, 0.3f, 20f); guns++; }
            // the painted guns' set (GunCamo: the metal sheet off)
            var ks = m.shaderKeywords.Where(k => k != "_METALLICSPECGLOSSMAP").OrderBy(k => k).ToArray();
            gunSets.Add(string.Join(" ", ks));
        }
        if (!AssetDatabase.IsValidFolder(VariantFolder)) AssetDatabase.CreateFolder("Assets/Resources/Lighting", "Variants");
        foreach (var set in gunSets)
        {
            var ks = set.Split(' ').Where(k => k.Length > 0).ToArray();
            string path = $"{VariantFolder}/LitDetail_{(ks.Length == 0 ? "none" : string.Join("_", ks.Select(k => k.Trim('_').ToLowerInvariant())))}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path)) continue;
            var v = new Material(lit) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            // the textures that make URP's own keyword rules agree with the set
            if (ks.Contains("_NORMALMAP")) v.SetTexture("_BumpMap", micro);
            if (ks.Contains("_OCCLUSIONMAP")) v.SetTexture("_OcclusionMap", Texture2D.whiteTexture);
            if (ks.Contains("_DETAIL_MULX2")) v.SetTexture("_DetailNormalMap", micro);
            foreach (var k in ks) v.EnableKeyword(k);
            AssetDatabase.CreateAsset(v, path); variants++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[detail] detail normals filled: {city} city materials, {guns} gun materials; {variants} variant holders made ({gunSets.Count} painted-gun keyword sets)");
    }

    static bool Fits(Material m, Shader lit) => m && m.shader == lit && m.renderQueue < 2450 && m.HasProperty("_DetailNormalMap") && !m.GetTexture("_DetailNormalMap")
                                                && !m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && !m.IsKeywordEnabled("_ALPHATEST_ON");

    static void Fill(Material m, Texture2D tex, float scale, float tiling)
    {
        var st = m.GetTextureScale("_BaseMap"); if (st.x <= 0f || st.y <= 0f) st = Vector2.one;
        m.SetTexture("_DetailNormalMap", tex); m.SetFloat("_DetailNormalMapScale", scale);
        m.SetTextureScale("_DetailAlbedoMap", st * tiling); m.SetTextureOffset("_DetailAlbedoMap", Vector2.zero);
        if (m.HasProperty("_DetailAlbedoMapScale")) m.SetFloat("_DetailAlbedoMapScale", 1f);
        m.EnableKeyword("_DETAIL_MULX2"); m.DisableKeyword("_DETAIL_SCALED");      // (URP's own rule: a detail map -> MULX2; SCALED only off scale 1)
        EditorUtility.SetDirty(m);
    }

    static void Import(string path, bool normal)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter; if (!ti) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
        if (!ti) return;
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        var wrap = normal ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        if (ti.textureType == type && ti.wrapMode == wrap && ti.maxTextureSize == 1024 && ti.anisoLevel == (normal ? 8 : 1)) return;
        ti.textureType = type; ti.wrapMode = wrap; ti.maxTextureSize = 1024; ti.mipmapEnabled = true; ti.anisoLevel = normal ? 8 : 1;
        ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
    }
}
