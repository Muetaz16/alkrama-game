using UnityEditor;

// The street pack's sheets (Models/StreetPack/Ready, from Tools/blender/street_pack_sheets.py): the normal sheets as
// normal maps, the metallic/occlusion/smoothness sheets linear, mipmapped with some anisotropy (seen at grazing angles
// along a street), kept at the size they were made (2K for the vehicles, containers and the mast, 1K for the rest).
class StreetPackImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        var ap = assetPath.Replace('\\', '/');
        if (ap.Contains("/StreetPack/Detail/"))
        {
            // the micro-grit laid over every piece close to (StreetPackAssets): tiling, mipmapped, sharp along a street
            var td = (TextureImporter)assetImporter; td.wrapMode = UnityEngine.TextureWrapMode.Repeat; td.mipmapEnabled = true; td.anisoLevel = 8;
            td.filterMode = UnityEngine.FilterMode.Trilinear; td.maxTextureSize = 512; td.textureCompression = TextureImporterCompression.CompressedHQ;
            if (ap.EndsWith("_normal.png")) td.textureType = TextureImporterType.NormalMap;
            return;
        }
        if (!ap.Contains("/StreetPack/Ready/")) return;
        var ti = (TextureImporter)assetImporter;
        // (polish pass, Dec 2026: anisotropy 4 -> 8 and trilinear - the barriers' and containers' sides along the Corniche
        // went soft at the grazing angles a man sees them from; BC7 (CompressedHQ) already)
        ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.filterMode = UnityEngine.FilterMode.Trilinear;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        if (assetPath.EndsWith("_normal.jpg")) ti.textureType = TextureImporterType.NormalMap;
        else if (assetPath.EndsWith("_ms.png")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; }
    }
}
