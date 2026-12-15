using System.Linq;
using UnityEditor;
using UnityEngine;

// Import settings for the OSM city of Downtown Benghazi / Al-Sabri (Tools/blender/benghazi_osm_to_unity.py).
// Only touches assets under Assets/Benghazi/Models/CityOSM; nothing here is placed in any scene.
// The three FBX files share one origin: put each at (0,0,0) with no rotation and they line up.
public class OsmCityImport : AssetPostprocessor
{
    const string Root = "Assets/Benghazi/Models/CityOSM/";

    static bool Ours(string path) => path.Replace('\\', '/').StartsWith(Root);

    void OnPreprocessModel()
    {
        if (!Ours(assetPath)) return;
        var m = (ModelImporter)assetImporter;
        m.globalScale = 1f;
        m.useFileScale = true;
        m.bakeAxisConversion = false;          // exported Y-up with transforms applied
        m.importCameras = false;
        m.importLights = false;
        m.importVisibility = false;
        m.importBlendShapes = false;
        m.importAnimation = false;
        m.animationType = ModelImporterAnimationType.None;
        m.isReadable = false;                  // static backdrop: no CPU copy of 275k tris
        m.meshCompression = ModelImporterMeshCompression.Medium;
        m.indexFormat = ModelImporterIndexFormat.Auto;
        m.addCollider = false;                 // backdrop only; add colliders per tile if it becomes playable
        m.generateSecondaryUV = false;
        m.importNormals = ModelImporterNormals.Import;
        m.importTangents = ModelImporterTangents.None;
        m.optimizeMeshPolygons = true;
        m.optimizeMeshVertices = true;
        m.weldVertices = true;
        m.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        m.materialLocation = ModelImporterMaterialLocation.InPrefab;
        m.materialSearch = ModelImporterMaterialSearch.Local;
    }

    void OnPreprocessTexture()
    {
        if (!Ours(assetPath)) return;
        var t = (TextureImporter)assetImporter;
        t.textureType = TextureImporterType.Default;
        t.sRGBTexture = true;
        t.maxTextureSize = 8192;
        t.npotScale = TextureImporterNPOTScale.None;   // keep the photo's real size (sides are multiples of 4 for BC7)
        t.textureCompression = TextureImporterCompression.CompressedHQ;
        t.mipmapEnabled = true;
        t.wrapMode = TextureWrapMode.Clamp;
        t.anisoLevel = 4;
        t.isReadable = false;
    }

    // Dull, non-metallic finish on every city material (the photo terrain included).
    void OnPostprocessMaterial(Material mat)
    {
        if (!Ours(assetPath)) return;
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", mat.name.Contains("water") ? 0.6f : 0.08f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
    }

    // Batch check: Unity.exe -batchmode -quit -projectPath . -executeMethod OsmCityImport.Report
    public static void Report()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        // re-apply this file's settings to our assets only (a postprocessor version bump would reimport the whole project)
        foreach (var guid in AssetDatabase.FindAssets("", new[] { Root.TrimEnd('/') }))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (!AssetDatabase.IsValidFolder(p)) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }
        foreach (var name in new[] { "Benghazi_Terrain", "Benghazi_Buildings", "Benghazi_Roads_Water" })
        {
            var path = Root + name + ".fbx";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { Debug.LogError($"[OsmCity] {path} did not import"); continue; }
            var mfs = go.GetComponentsInChildren<MeshFilter>(true);
            long tris = mfs.Sum(f => (long)f.sharedMesh.triangles.Length / 3);
            var b = new Bounds();
            bool first = true;
            foreach (var f in mfs)
            {
                var wb = f.sharedMesh.bounds;
                var c = f.transform.TransformPoint(wb.center);
                var e = Vector3.Scale(wb.extents, f.transform.lossyScale);
                var nb = new Bounds(c, e * 2);
                if (first) { b = nb; first = false; } else b.Encapsulate(nb);
            }
            var rends = go.GetComponentsInChildren<MeshRenderer>(true);
            var mats = rends.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToList();
            var rots = mfs.Select(f => f.transform.localEulerAngles).Distinct().ToList();
            Debug.Log($"[OsmCity] {name}: {mfs.Length} meshes, {tris} tris, bounds min {b.min} max {b.max}, " +
                      $"child rotations {string.Join(" ", rots)}, root scale {go.transform.localScale}, " +
                      $"materials {string.Join(", ", mats.Select(m => m.name + "(" + m.shader.name + (m.mainTexture ? ", tex " + m.mainTexture.name : "") + ")"))}");
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/Benghazi_Late2017_Terrain.jpg");
        var ti = (TextureImporter)AssetImporter.GetAtPath(Root + "Textures/Benghazi_Late2017_Terrain.jpg");
        Debug.Log(tex ? $"[OsmCity] texture {tex.width}x{tex.height} editor format {tex.format}, build format {ti.GetAutomaticFormat("Standalone")}, " +
                        $"compress-on-import pref {EditorPrefs.GetBool("kCompressTexturesOnImport", true)}" : "[OsmCity] texture missing");
    }
}
