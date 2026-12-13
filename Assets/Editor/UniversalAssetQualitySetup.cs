using System.IO;
using UnityEditor;
using UnityEngine;

// UNIVERSAL 3D ASSET SCALABILITY PIPELINE (HD -> FHD -> 2K -> 4K)
// Ensures every 3D asset category in the project (Heroes, Characters, Enemies, Weapons,
// Vehicles, Buildings, Roads, Props, Wildlife) scales smoothly via QualitySettings.globalTextureMipmapLimit:
//   - HD  (Low):      mipLimit = 2  (1/4 res, ultra-low VRAM)
//   - FHD (Standard): mipLimit = 1  (1/2 res, crisp standard)
//   - 2K  (High):     mipLimit = 0  (native 2K)
//   - 4K  (Ultra):    mipLimit = 0  (unlocks native 4K on all >=3K source assets)
// UI, Menu Backgrounds, and Hero Portraits are explicitly shielded (ignoreMipmapLimit = true)
// so menus stay razor-sharp even on HD Minimum!
//
// Unity -batchmode -quit -projectPath <proj> -executeMethod UniversalAssetQualitySetup.Apply
public static class UniversalAssetQualitySetup
{
    [MenuItem("Tools/Graphics: enforce universal HD-4K asset scalability")]
    public static void Apply()
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Benghazi" });
        int scanned = 0, upgraded3D = 0, unlocked4K = 0, mipFixed = 0, uiProtected = 0;

        foreach (var g in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;
            scanned++;

            string low = path.ToLowerInvariant().Replace('\\', '/');
            bool isUi = low.Contains("/menubg/") || low.Contains("/portraits/") || low.Contains("/ui/")
                     || low.Contains("crosshair") || low.Contains("reticle") || low.Contains("hud");

            bool changed = false;

            if (isUi)
            {
                if (!ti.ignoreMipmapLimit) { ti.ignoreMipmapLimit = true; changed = true; }
                if (changed) { ti.SaveAndReimport(); uiProtected++; }
                continue;
            }

            // 3D World Asset (Heroes, Enemies, Weapons, Vehicles, Buildings, Roads, Props, Wildlife, VFX)
            bool isSkinMask = low.Contains("/skinmasks/") || low.Contains("skinmask");
            if (!ti.mipmapEnabled)
            {
                ti.mipmapEnabled = true;
                changed = true;
                mipFixed++;
            }
            if (ti.ignoreMipmapLimit)
            {
                ti.ignoreMipmapLimit = false;
                changed = true;
            }

            // Inspect native source resolution so 4K sources unlock 4096 and 2K sources keep >=2048
            ti.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
            int srcMax = Mathf.Max(srcW, srcH);
            int wantSize = srcMax > 2048 ? 4096 : 2048;
            if (low.Contains("_gloss") || low.Contains("libya_flag_patch")) wantSize = Mathf.Min(wantSize, 1024);

            if (ti.maxTextureSize < wantSize)
            {
                ti.maxTextureSize = wantSize;
                changed = true;
                if (wantSize >= 4096) unlocked4K++;
            }

            if (!isSkinMask)
            {
                if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; changed = true; }
                if (ti.anisoLevel < 8) { ti.anisoLevel = 8; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ &&
                    ti.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    changed = true;
                }
            }

            if (changed)
            {
                ti.SaveAndReimport();
                upgraded3D++;
            }
        }

        AssetDatabase.SaveAssets();
        string msg = $"[universal quality] Scanned {scanned} textures -> upgraded {upgraded3D} 3D assets (mipmaps fixed: {mipFixed}, 4K unlocked: {unlocked4K}), UI protected: {uiProtected}.";
        Debug.Log(msg);
        try { File.WriteAllText("D:/Alkarama/unity_shots_urp/universal_asset_quality.log", msg + "\n"); } catch { }
    }

    public static void ApplyAndBuild()
    {
        Apply();
        SoldierSetup.BuildWindows();
    }
}
