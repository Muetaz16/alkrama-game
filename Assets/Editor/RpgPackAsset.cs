// The two-round RPG pack (owner, 11 Dec 2026): Assets/Benghazi/Props/RpgPack/rpg_pack_2.glb, made from his
// "حقيبة الRBG.glb" by Tools/blender/prep_rpg_pack.py (PackBody, RocketSlot_0/1, EmptyPocket_0/1 and the anchors
// GrabPoint_i, RocketTop_i, RocketBottom_i, BackCenter, BackUp, Front, Right), into Resources/Gear/rpg_pack_2.prefab:
//   - one URP/Lit material on all of it from the pack's own 4K maps: the base (its black padding filled from the islands,
//     so no seam draws black), the normal map, metallic in R and smoothness in A. No occlusion map: the Meshy bake's
//     shading is already in the base - a second darkening was the black the owner keeps finding;
//   - the meshes copied as readable assets: WeaponController lays the pack on his carrier from its own back face.
// Run: Unity -batchmode -executeMethod RpgPackAsset.Build
using UnityEditor;
using UnityEngine;

public static class RpgPackAsset
{
    const string Dir = "Assets/Benghazi/Props/RpgPack", Name = "rpg_pack_2", OutDir = "Assets/Resources/Gear";
    static void Tex(string file, bool normal, bool srgb)
    {
        if (AssetImporter.GetAtPath($"{Dir}/{file}") is not TextureImporter ti) return;
        bool dirty = false;
        void Set<T>(T now, T want, System.Action<T> set) { if (!Equals(now, want)) { set(want); dirty = true; } }
        Set(ti.textureType, normal ? TextureImporterType.NormalMap : TextureImporterType.Default, v => ti.textureType = v);
        Set(ti.sRGBTexture, srgb, v => ti.sRGBTexture = v);
        Set(ti.maxTextureSize, 4096, v => ti.maxTextureSize = v);
        Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v);
        Set(ti.anisoLevel, 4, v => ti.anisoLevel = v);
        if (dirty) ti.SaveAndReimport();
    }
    [MenuItem("Benghazi/Build RPG pack (2 rounds)")]
    public static void Build()
    {
        AssetDatabase.Refresh();
        Tex($"{Name}_base.png", false, true); Tex($"{Name}_normal.png", true, false); Tex($"{Name}_ms.png", false, false);
        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Resources", "Gear");
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{Name}.glb");
        if (!src) { Debug.LogError($"[rpg pack] no {Dir}/{Name}.glb"); return; }
        var matPath = $"{OutDir}/{Name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, matPath); }
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{Name}_base.png")); m.SetColor("_BaseColor", Color.white);
        m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{Name}_normal.png")); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{Name}_ms.png")); m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 0.85f);          // (scales of the map: cloth 0.2, the rounds' paint up to 0.5)
        m.SetTexture("_OcclusionMap", null); m.DisableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 0f);
        m.SetFloat("_EnvironmentReflections", 1f); m.SetFloat("_SpecularHighlights", 1f);
        EditorUtility.SetDirty(m);

        var root = (GameObject)Object.Instantiate(src); root.name = Name;
        int meshes = 0;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mp = $"{OutDir}/{Name}_{mf.name}.asset";
            var copy = Object.Instantiate(mf.sharedMesh); copy.name = mf.name;
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp); if (old) AssetDatabase.DeleteAsset(mp);
            AssetDatabase.CreateAsset(copy, mp); mf.sharedMesh = copy; meshes++;
            var mr = mf.GetComponent<MeshRenderer>(); if (mr) { mr.sharedMaterials = new[] { m }; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
        }
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var names = new System.Text.StringBuilder();
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) names.Append(t.name).Append(' ');
        PrefabUtility.SaveAsPrefabAsset(root, $"{OutDir}/{Name}.prefab");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[rpg pack] {OutDir}/{Name}.prefab: {meshes} meshes (readable), one URP/Lit material, no occlusion map; nodes: {names}");
    }
}
