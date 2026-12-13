using System.IO;
using UnityEditor;
using UnityEngine;

// ENFORCES FHD / 2K (2048-4096) ULTRA-CRISP QUALITY ACROSS ALL HERO & ENEMY CHARACTER TEXTURES:
//   - Hero outfits & normal maps: 4096px, Trilinear, Aniso 8, CompressedHQ
//   - Hero heads, legends, enemy insurgents (EnemyBodies), robes, shemaghs, Soldier uniforms: 2048px, Trilinear, Aniso 8, CompressedHQ
//   - Character portraits & Libyan flag arm patch: 1024px, Trilinear, Aniso 8, CompressedHQ
//   - Does NOT touch in-stage lighting or combat camera systems.
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroQuality2K.Apply
public static class HeroQuality2K
{
    static readonly string[] CharacterDirs =
    {
        "Assets/Benghazi/Resources/HeroOutfits",
        "Assets/Benghazi/Resources/Heads",
        "Assets/Benghazi/Resources/EnemyBodies",
        "Assets/Benghazi/Resources/Uniform",
        "Assets/Benghazi/Resources/Portraits",
        "Assets/Benghazi/Characters",
    };

    [MenuItem("Tools/Hero & Enemies: enforce FHD-2K texture sharpness")]
    public static void Apply()
    {
        int upgraded = 0, scanned = 0;
        foreach (var dir in CharacterDirs)
        {
            if (!Directory.Exists(dir)) continue;
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { dir });
            foreach (var g in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;
                scanned++;

                string low = path.ToLowerInvariant();
                int wantSize = low.Contains("/herooutfits/body_") || low.Contains("/herooutfits/normal_")
                    ? 4096
                    : low.Contains("/portraits/") || low.Contains("libya_flag_patch") || low.Contains("_gloss")
                        ? 1024
                        : 2048;

                bool changed = false;
                if (ti.maxTextureSize < wantSize) { ti.maxTextureSize = wantSize; changed = true; }
                if (ti.anisoLevel < 8) { ti.anisoLevel = 8; changed = true; }
                if (ti.filterMode != FilterMode.Trilinear && ti.mipmapEnabled) { ti.filterMode = FilterMode.Trilinear; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ && ti.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    changed = true;
                }
                if (changed)
                {
                    ti.SaveAndReimport();
                    upgraded++;
                }
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[quality 2k] Scanned {scanned} hero/enemy character textures, upgraded {upgraded} to FHD-2K/4K (aniso 8, Trilinear, CompressedHQ).");
    }
}
