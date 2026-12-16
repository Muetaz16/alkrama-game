using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// The NATO rifles' assets (13 Dec 2026): M4A1, HK416, HK417, SCAR-H, HK437, FAMAS, G36K, from what
// Tools/blender/build_nato_rifles.py and Tools/weather_nato_rifles.py wrote into Resources/Weapons/NATO:
//
//   <key>.bin   the rifle's parts (body, mag, bolt, stock_factory)    <key>_base/_normal/_ms.png (2048)    <key>.json  its measured points
//
// As the AK arsenal (AkArsenalBuilder): one readable Mesh asset per part and one URP Lit material per texture set,
// named GpmgMat_<key> for GunCamo. The material is opaque (_Surface 0), never alpha-clipped (_AlphaClip 0) and draws
// both faces (_Cull 0). The NATO rifles keep their own stocks.
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod NatoRiflesBuilder.BuildAll
public static class NatoRiflesBuilder
{
    const string Dir = "Assets/Benghazi/Resources/Weapons/NATO";
    static readonly string[] Rifles = { "m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k" };

    [MenuItem("Alkarama/Weapons/Build NATO rifle assets")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) { Debug.LogError("[nato] URP Lit shader not found"); return; }
        int built = 0, tris = 0;
        foreach (var key in Rifles) if (Build(key, sh, ref tris)) built++;
        WeaponCatalogAssets.RunOverwrite();
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Debug.Log($"[nato] NatoRiflesBuilder complete: {built}/{Rifles.Length} built, {tris} triangles in all; catalogue written.");
    }

    [MenuItem("Alkarama/Weapons/Build NATO rifle assets & Build Windows")]
    public static void BuildAllAndWindows() { BuildAll(); SoldierSetup.BuildWindows(); }

    static bool Build(string key, Shader sh, ref int trisAll)
    {
        string binPath = $"{Dir}/{key}.bin";
        if (!File.Exists(binPath)) { Debug.LogError($"[nato] missing {binPath}"); return false; }
        ConfigureTex($"{Dir}/{key}_base.png", true, false);
        ConfigureTex($"{Dir}/{key}_normal.png", false, true);
        ConfigureTex($"{Dir}/{key}_ms.png", false, false);
        var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_base.png");
        var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_normal.png");
        var msTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_ms.png");
        if (!baseTex || !normTex || !msTex) { Debug.LogError($"[nato] {key}: a texture is missing (base {(bool)baseTex}, normal {(bool)normTex}, ms {(bool)msTex})"); return false; }

        string matPath = $"{Dir}/{key}_mat.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath); bool isNew = !mat;
        if (!mat) mat = new Material(sh);
        mat.shader = sh; mat.name = $"GpmgMat_{key}";
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BaseMap", baseTex);
        mat.SetTexture("_BumpMap", normTex); mat.SetFloat("_BumpScale", 1f);      // (16 Dec 2026: 0.65 -> 1, the normals are baked from the full sources now)
        mat.EnableKeyword("_NORMALMAP");
        // metallic from _ms.R and smoothness from _ms.A as the bake wrote them (Tools/bake_weapon_pbr.py: steel 0.44-0.58 / 0.24-0.36,
        // polymer 0-0.04 / 0.14-0.24, wood 0 / 0.22-0.34, rubber 0 / 0.08-0.15) - the material's own scales are 1
        mat.SetTexture("_MetallicGlossMap", msTex); mat.SetFloat("_Metallic", 1f); mat.SetFloat("_Smoothness", key == "g36k" ? 0.9f : 1.0f); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetTexture("_OcclusionMap", msTex); mat.SetFloat("_OcclusionStrength", 0.90f); mat.EnableKeyword("_OCCLUSIONMAP");
        mat.SetFloat("_EnvironmentReflections", 1f); mat.SetFloat("_SpecularHighlights", 1f);
        mat.SetFloat("_Cull", 0f);          // both faces: an open shell in a generated model still draws solid
        mat.SetFloat("_Surface", 0f); mat.SetFloat("_AlphaClip", 0f);
        if (isNew) AssetDatabase.CreateAsset(mat, matPath); else EditorUtility.SetDirty(mat);

        var sb = new StringBuilder();
        using (var br = new BinaryReader(File.OpenRead(binPath)))
        {
            var magic = Encoding.ASCII.GetString(br.ReadBytes(4));
            if (magic != "GPMG") { Debug.LogError($"[nato] bad magic in {binPath}: {magic}"); return false; }
            int partCount = br.ReadInt32();
            for (int p = 0; p < partCount; p++)
            {
                int nlen = br.ReadByte(); string pname = Encoding.ASCII.GetString(br.ReadBytes(nlen));
                br.ReadSingle(); br.ReadSingle(); br.ReadSingle();                       // the pivot: in the .json as well, where the game reads it
                int nv = br.ReadInt32(), nt = br.ReadInt32();
                var verts = new Vector3[nv]; var norms = new Vector3[nv]; var uvs = new Vector2[nv]; var tris = new int[nt * 3];
                for (int i = 0; i < nv; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nv; i++) norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nv; i++) uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nt * 3; i++) tris[i] = br.ReadInt32();
                string meshPath = $"{Dir}/{key}_{pname}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                if (nv < 3 || nt < 1) continue;
                var mesh = new Mesh { name = $"{key}_{pname}", indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(AkArsenalBuilder.NoSlivers(verts, tris), 0);
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath);
                trisAll += nt; sb.Append($" {pname} {nt}");
            }
        }
        Debug.Log($"[nato] {key}:{sb}");
        return true;
    }

    static void ConfigureTex(string assetPath, bool srgb, bool isNormal)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter; if (!imp) return;
        bool changed = false;
        var wantType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (imp.textureType != wantType) { imp.textureType = wantType; changed = true; }
        if (imp.sRGBTexture != srgb) { imp.sRGBTexture = srgb; changed = true; }
        if (imp.isReadable != srgb) { imp.isReadable = srgb; changed = true; }           // (the albedo: GunCamo reads it to lay a pattern over it)
        imp.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
        int want = Mathf.Max(srcW, srcH) > 2048 ? 4096 : 2048;      // (15 Dec 2026, owner: "FHD -> 4K") a 4K bake's sheet kept 4K: the quality menu's mip limit reads it down at HD / FHD (GraphicsQuality)
        if (imp.maxTextureSize != want) { imp.maxTextureSize = want; changed = true; }
        if (imp.anisoLevel != 16) { imp.anisoLevel = 16; changed = true; }
        if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; changed = true; }
        if (imp.textureCompression != TextureImporterCompression.CompressedHQ) { imp.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }
        if (changed) imp.SaveAndReimport();
    }
}
