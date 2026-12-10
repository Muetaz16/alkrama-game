using UnityEditor;

// The Meshy vehicles' sheets (Resources/Vehicles, from Tools/blender/vehicle_paint.py): the normal sheets as normal maps,
// the metal/occlusion/smoothness sheets linear, all at 2K with mipmaps and some anisotropy (they are seen at grazing angles).
class VehicleTextureImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        // (the sports-car bomb's sheets in Models/Vehicles too: they had no anisotropy and the normal-quality compression)
        var ap = assetPath.Replace('\\', '/');
        if (!ap.Contains("/Resources/Vehicles/") && !ap.Contains("/Models/Vehicles/")) return;
        var ti = (TextureImporter)assetImporter;
        // (polish pass, Dec 2026: anisotropy 4 -> 8 and trilinear - a truck's flank is seen along its length)
        ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.filterMode = UnityEngine.FilterMode.Trilinear;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        if (assetPath.EndsWith("_normal.jpg")) ti.textureType = TextureImporterType.NormalMap;
        else if (assetPath.EndsWith("_ms.png")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; }
    }
}
