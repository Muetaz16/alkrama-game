using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Converts the 5 Blender-processed Meshy GPMG binaries (Resources/Weapons/MG/<key>.bin + _base/_normal/_ms.png)
// into crisp, readable (isReadable = true for exact FP/TPS finger & handguard physics) Unity Mesh assets
// and URP PBR Materials, ready for GunFactory.GPMG(), Optics (Iron/Holo/RedDot/4x), and GunCamo!
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod GpmgBuilder.BuildAll
public static class GpmgBuilder
{
    const string Dir = "Assets/Benghazi/Resources/Weapons/MG";
    static readonly string[] Keys = { "pkm", "m249", "hk_mg5", "m240b", "pkp" };

    [MenuItem("Alkarama/Weapons/Build 5 GPMG Assets")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh();
        int built = 0;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) { Debug.LogError("[gpmg] URP Lit shader not found"); return; }

        foreach (var key in Keys)
        {
            string binPath = $"{Dir}/{key}.bin";
            if (!File.Exists(binPath)) { Debug.LogError($"[gpmg] missing {binPath}"); continue; }

            GpmgMaterial(key, sh);

            // Parse multi-part binary (.bin) -> 4 readable Unity Mesh assets (<key>_body/cover/mag/belt.asset)
            using (var fs = File.OpenRead(binPath))
            using (var br = new BinaryReader(fs))
            {
                var magic = Encoding.ASCII.GetString(br.ReadBytes(4));
                if (magic != "GPMG") { Debug.LogError($"[gpmg] bad magic in {binPath}: {magic}"); continue; }
                int partCount = br.ReadInt32();
                for (int p = 0; p < partCount; p++)
                {
                    int nlen = br.ReadByte();
                    string pname = Encoding.ASCII.GetString(br.ReadBytes(nlen));
                    float px = br.ReadSingle(), py = br.ReadSingle(), pz = br.ReadSingle();
                    int nv = br.ReadInt32(), nt = br.ReadInt32();
                    var verts = new Vector3[nv];
                    var norms = new Vector3[nv];
                    var uvs = new Vector2[nv];
                    var tris = new int[nt * 3];
                    for (int i = 0; i < nv; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    for (int i = 0; i < nv; i++) norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    for (int i = 0; i < nv; i++) uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                    for (int i = 0; i < nt * 3; i++) tris[i] = br.ReadInt32();

                    string meshPath = $"{Dir}/{key}_{pname}.asset";
                    AssetDatabase.DeleteAsset(meshPath);
                    if (nv >= 3 && nt >= 1)
                    {
                        var mesh = new Mesh { name = $"{key}_{pname}", indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                        mesh.SetVertices(verts);
                        mesh.SetNormals(norms);
                        mesh.SetUVs(0, uvs);
                        mesh.SetTriangles(AkArsenalBuilder.NoSlivers(verts, tris), 0);
                        mesh.RecalculateTangents();
                        mesh.RecalculateBounds();
                        // Keep readable in builds for ViewModel hand-surface colliders & PlayerBodyPose handguard measurement!
                        AssetDatabase.CreateAsset(mesh, meshPath);
                    }
                }
            }
            built++;
            Debug.Log($"[gpmg] Built Unity mesh/material assets for {key}");
        }

        // Overwrite WeaponCatalog.asset so all 5 real GPMGs appear immediately in the Armoury & Loadout!
        WeaponCatalogAssets.RunOverwrite();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[gpmg] GpmgBuilder complete: {built}/5 GPMGs + WeaponCatalog overwritten.");
    }

    // (15 Dec 2026) a gun's sheets set up and its GpmgMat_<key> made or updated - and a part with its own sheet, made by a tool
    // (hk_mg5_rcv: the MG5's rear receiver, Tools/mg5_receiver.py; hk_mg5_parts: its furniture and pouch, Tools/mg5_parts.py),
    // whose name GunCamo reads the same way
    static Material GpmgMaterial(string key, Shader sh)
    {
        // Configure crisp 2K texture import settings (2K sRGB Albedo, 2K NormalMap, 2K Linear MS, 16x Aniso!)
        ConfigureTex($"{Dir}/{key}_base.png", true, false, 2048);
        ConfigureTex($"{Dir}/{key}_normal.png", false, true, 2048);
        ConfigureTex($"{Dir}/{key}_ms.png", false, false, 2048);

        var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_base.png");
        var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_normal.png");
        var msTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_ms.png");

        // Create/Update URP PBR Material (named GpmgMat_<key> so GunCamo can apply all 5 camos + full coat!)
        string matPath = $"{Dir}/{key}_mat.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        bool isNewMat = !mat;
        if (!mat) mat = new Material(sh);
        mat.shader = sh;
        mat.name = $"GpmgMat_{key}";
        mat.SetColor("_BaseColor", Color.white);
        if (baseTex) mat.SetTexture("_BaseMap", baseTex);
        if (normTex)
        {
            mat.SetTexture("_BumpMap", normTex);
            mat.SetFloat("_BumpScale", 0.65f);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (msTex)
        {
            mat.SetTexture("_MetallicGlossMap", msTex);
            mat.SetFloat("_Metallic", 1.0f);       // driven by calibrated 2K _ms.R (0.20..0.38 smooth matte steel, ZERO chrome/transparency!)
            mat.SetFloat("_Smoothness", 1.0f);     // (13 Dec 2026, the per-part bake: the map holds what the light sees - steel 0.24-0.36, polymer 0.14-0.24, never over 0.46)    // multiplied by 2K _ms.A -> 0.14..0.21 velvet-matte gunmetal (ZERO extra shine!)
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetTexture("_OcclusionMap", msTex);
            mat.SetFloat("_OcclusionStrength", 0.90f);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }
        else
        {
            mat.SetFloat("_Metallic", 0.28f);
            mat.SetFloat("_Smoothness", 0.24f);
        }
        mat.SetFloat("_EnvironmentReflections", 1f);
        mat.SetFloat("_SpecularHighlights", 1f);
        // Double-sided opaque rendering (Cull Off) so any open-shell Meshy barrel/box faces render 100% solid with auto VFACE normal!
        mat.SetFloat("_Cull", 0f);
        mat.SetFloat("_Surface", 0f);
        mat.SetFloat("_AlphaClip", 0f);
        // (15 Dec 2026) a new material takes its file's name when it is created ("hk_mg5_parts_mat"): GunCamo paints only a
        // "GpmgMat_<key>" - the name put back after it, as a second run used to do
        if (isNewMat) { AssetDatabase.CreateAsset(mat, matPath); mat.name = $"GpmgMat_{key}"; }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // (15 Dec 2026) only the meshes of the guns named (-gpmgkeys hk_mg5,pkm; all five if none), out of their .bin - their
    // materials and the catalogue left as they are - then the Windows build: for a .bin reworked by a tool
    // (Tools/mesh_denoise.py) without the five materials' settings put back to this file's first values
    public static void MeshesAndWindows()
    {
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-gpmgkeys");
        var env = Environment.GetEnvironmentVariable("GPMG_KEYS");          // (or in the environment)
        var keys = i >= 0 && i + 1 < args.Length ? args[i + 1].Split(',') : !string.IsNullOrEmpty(env) ? env.Split(',') : Keys;
        AssetDatabase.Refresh();
        foreach (var key in keys)
        {
            if (key.EndsWith("_rcv") || key.EndsWith("_parts")) GpmgMaterial(key, Shader.Find("Universal Render Pipeline/Lit"));      // (its own sheet: its material)
            string binPath = $"{Dir}/{key}.bin";
            if (!File.Exists(binPath)) { Debug.LogError($"[gpmg] missing {binPath}"); continue; }
            using (var br = new BinaryReader(File.OpenRead(binPath)))
            {
                if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "GPMG") { Debug.LogError($"[gpmg] bad magic in {binPath}"); continue; }
                int partCount = br.ReadInt32();
                for (int p = 0; p < partCount; p++)
                {
                    string pname = Encoding.ASCII.GetString(br.ReadBytes(br.ReadByte()));
                    br.ReadSingle(); br.ReadSingle(); br.ReadSingle();
                    int nv = br.ReadInt32(), nt = br.ReadInt32();
                    var verts = new Vector3[nv]; var norms = new Vector3[nv]; var uvs = new Vector2[nv]; var tris = new int[nt * 3];
                    for (int k = 0; k < nv; k++) verts[k] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    for (int k = 0; k < nv; k++) norms[k] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    for (int k = 0; k < nv; k++) uvs[k] = new Vector2(br.ReadSingle(), br.ReadSingle());
                    for (int k = 0; k < nt * 3; k++) tris[k] = br.ReadInt32();
                    string meshPath = $"{Dir}/{key}_{pname}.asset";
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                    if (nv < 3 || nt < 1) continue;
                    bool fresh = !mesh;
                    if (fresh) mesh = new Mesh();
                    mesh.Clear(); mesh.name = $"{key}_{pname}";
                    mesh.indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                    mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
                    mesh.SetTriangles(AkArsenalBuilder.NoSlivers(verts, tris), 0);
                    mesh.RecalculateTangents(); mesh.RecalculateBounds();
                    if (fresh) AssetDatabase.CreateAsset(mesh, meshPath); else EditorUtility.SetDirty(mesh);
                    Debug.Log($"[gpmg] {key}_{pname}: {nv} corners, {nt} triangles");
                }
            }
        }
        AssetDatabase.SaveAssets();
        SoldierSetup.BuildWindows();
    }

    [MenuItem("Alkarama/Weapons/Build 5 GPMG Assets & Build Windows")]
    public static void BuildAllAndWindows()
    {
        BuildAll();
        SoldierSetup.BuildWindows();
    }

    [MenuItem("Alkarama/Weapons/Update 5 GPMG Materials & Build Windows")]
    public static void UpdateMaterialsAndBuildWindows()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var key in Keys)
        {
            ConfigureTex($"{Dir}/{key}_base.png", true, false, 2048);
            ConfigureTex($"{Dir}/{key}_normal.png", false, true, 2048);
            ConfigureTex($"{Dir}/{key}_ms.png", false, false, 2048);

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_base.png");
            var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_normal.png");
            var msTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_ms.png");
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/{key}_mat.mat");
            if (!mat) continue;
            if (sh) mat.shader = sh;
            mat.SetColor("_BaseColor", Color.white);
            if (baseTex) mat.SetTexture("_BaseMap", baseTex);
            if (normTex) { mat.SetTexture("_BumpMap", normTex); mat.SetFloat("_BumpScale", 0.65f); mat.EnableKeyword("_NORMALMAP"); }
            if (msTex)
            {
                mat.SetTexture("_MetallicGlossMap", msTex);
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 1.0f);     // (13 Dec 2026, the per-part bake: the map holds what the light sees - steel 0.24-0.36, polymer 0.14-0.24, never over 0.46)
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetTexture("_OcclusionMap", msTex);
                mat.SetFloat("_OcclusionStrength", 0.90f);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            EditorUtility.SetDirty(mat);
            Debug.Log($"[gpmg] Updated weathered matte PBR material for {key}");
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        SoldierSetup.BuildWindows();
    }

    static void ConfigureTex(string assetPath, bool srgb, bool isNormal, int maxSize)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (!imp) return;
        bool changed = false;
        var wantType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (imp.textureType != wantType) { imp.textureType = wantType; changed = true; }
        if (imp.sRGBTexture != srgb) { imp.sRGBTexture = srgb; changed = true; }
        if (imp.isReadable != srgb) { imp.isReadable = srgb; changed = true; }
        imp.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
        int want = Mathf.Max(srcW, srcH) > 2048 ? 4096 : maxSize;      // (15 Dec 2026, owner: "FHD -> 4K") a 4K bake's sheet kept 4K: the quality menu's mip limit reads it down at HD / FHD (GraphicsQuality)
        if (imp.maxTextureSize != want) { imp.maxTextureSize = want; changed = true; }
        if (imp.anisoLevel != 16) { imp.anisoLevel = 16; changed = true; }
        if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; changed = true; }
        if (imp.textureCompression != TextureImporterCompression.CompressedHQ) { imp.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }
        if (changed) imp.SaveAndReimport();
    }
}
