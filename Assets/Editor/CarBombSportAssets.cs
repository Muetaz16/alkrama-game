// The owner's dusty sports coupe as the second car bomb (Dec 2026), beside the old saloon (GunFactory.Saloon, untouched).
// From Tools/blender/prep_carbomb_sport.py and carbomb_sport_sheets.py (Models/Vehicles: carbomb_sport.glb - LOD0 the
// shell, wheel_FL/FR/RL/RR on their axles, the four "Pane ..." panes, "Inside" the dark cabin - .json, _base/_normal/_ms)
// one prefab, Resources/Vehicles/CarBombSport.prefab, root "sport car bomb":
//   - the shell and the wheels on one URP/Lit material (matte: the sheet's smoothness held under 0.45)
//   - the panes on the technicals' tinted glass, a little lighter and dustier; no collider on them: a round goes
//     through the glass to the man at the wheel ("Fire on the driver and the engine!")
//   - the cabin dark (the seats, the dashboard, the wheel), no collider
//   - a box on Ignore Raycast for bodies to walk into (CarFire sizes its flames on it), the shell's own mesh for rounds
//   - the driver's seat, hands and feet as points (SeatedCrew.Place puts a man there)
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod CarBombSportAssets.Build
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class CarBombSportAssets
{
    public const string Dir = "Assets/Benghazi/Models/Vehicles", Name = "carbomb_sport", MatDir = "Assets/Benghazi/Materials/Vehicles",
        PrefabPath = "Assets/Benghazi/Resources/Vehicles/CarBombSport.prefab";

    static Material Asset(string name, Shader sh)
    {
        var path = $"{MatDir}/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        return m;
    }

    static Material Paint()
    {
        var m = Asset(Name, Shader.Find("Universal Render Pipeline/Lit")); m.shader = Shader.Find("Universal Render Pipeline/Lit");
        var b = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{Name}_base.jpg");
        var nm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{Name}_normal.jpg");
        var ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{Name}_ms.png");
        m.SetTexture("_BaseMap", b); m.SetColor("_BaseColor", Color.white);
        if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        if (ms)
        {
            m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f); m.SetFloat("_Metallic", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetTexture("_OcclusionMap", ms); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP");
        }
        EditorUtility.SetDirty(m); return m;
    }

    static void Textures()
    {
        void Set(string file, bool normal, bool linear)
        {
            var ti = AssetImporter.GetAtPath($"{Dir}/{file}") as TextureImporter; if (!ti) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (linear && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
            if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
        Set($"{Name}_base.jpg", false, false); Set($"{Name}_normal.jpg", true, true); Set($"{Name}_ms.png", false, true);
    }

    static Vector3 Point(string json, string key)
    {
        var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[\\s*([-0-9.eE]+)\\s*,\\s*([-0-9.eE]+)\\s*,\\s*([-0-9.eE]+)\\s*\\]");
        if (!m.Success) throw new System.Exception($"[carbomb] {key} not in the json");
        float F(int i) => float.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
        return new Vector3(-F(1), F(3), -F(2));                       // Blender (x left, y back, z up) -> Unity (x right, y up, z forward)
    }

    public static void Build()
    {
        AssetDatabase.Refresh(); Directory.CreateDirectory(MatDir); Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        Textures();
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{Name}.glb");
        if (!src) { Debug.LogError($"[carbomb] no {Dir}/{Name}.glb"); return; }
        var json = File.ReadAllText($"{Dir}/{Name}.json");
        var paint = Paint();
        var glassSrc = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/TechnicalGlass.mat");
        var glass = Asset("CarBombSportGlass", glassSrc ? glassSrc.shader : Shader.Find("Universal Render Pipeline/Lit"));
        if (glassSrc) glass.CopyPropertiesFromMaterial(glassSrc);
        // tinted, a film of the Corniche's dust on it: the cabin and the man in it seen through, the sky's shine taken down
        glass.SetColor("_BaseColor", new Color(0.07f, 0.075f, 0.07f, 0.42f)); glass.SetFloat("_Smoothness", 0.36f); glass.SetFloat("_Metallic", 0.04f);
        EditorUtility.SetDirty(glass);
        var cabin = Asset("CarBombSportCabin", Shader.Find("Universal Render Pipeline/Lit"));
        cabin.SetColor("_BaseColor", new Color(0.035f, 0.034f, 0.033f)); cabin.SetFloat("_Smoothness", 0.12f); cabin.SetFloat("_Metallic", 0f); EditorUtility.SetDirty(cabin);
        var seat = Asset("CarBombSportSeat", Shader.Find("Universal Render Pipeline/Lit"));
        seat.SetColor("_BaseColor", new Color(0.075f, 0.068f, 0.06f)); seat.SetFloat("_Smoothness", 0.1f); seat.SetFloat("_Metallic", 0f); EditorUtility.SetDirty(seat);

        var root = new GameObject("sport car bomb");
        int tris = 0; Mesh shell = null;
        foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; var mesh = mf.sharedMesh; if (!mesh) continue;
            var g = new GameObject(n); g.transform.SetParent(root.transform, false);
            g.transform.localPosition = src.transform.InverseTransformPoint(mf.transform.position);
            g.transform.localRotation = Quaternion.Inverse(src.transform.rotation) * mf.transform.rotation;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            if (n.StartsWith("Pane")) { r.sharedMaterial = glass; r.shadowCastingMode = ShadowCastingMode.Off; }
            else if (n == "Inside") { r.sharedMaterials = mesh.subMeshCount > 1 ? new[] { cabin, seat } : new[] { cabin }; r.shadowCastingMode = ShadowCastingMode.Off; }
            else { r.sharedMaterial = paint; r.shadowCastingMode = ShadowCastingMode.On; }
            if (n == "LOD0") shell = mesh;
            for (int i = 0; i < mesh.subMeshCount; i++) tris += (int)mesh.GetIndexCount(i) / 3;
        }
        if (!shell) { Debug.LogError("[carbomb] no LOD0 in the glb"); Object.DestroyImmediate(root); return; }
        // what a round meets: the shell (its window openings open: the panes have no collider); a box for the feet
        var bc = new GameObject("Body collider"); bc.transform.SetParent(root.transform, false); bc.AddComponent<MeshCollider>().sharedMesh = shell;
        var b = shell.bounds;
        var box = root.AddComponent<BoxCollider>(); box.center = b.center; box.size = Vector3.Scale(b.size, new Vector3(0.94f, 0.95f, 0.97f));
        root.layer = 2;
        foreach (var k in new[] { "seat", "hand L", "hand R", "foot L", "foot R" })
        {
            var p = new GameObject("driver " + k); p.transform.SetParent(root.transform, false); p.transform.localPosition = Point(json, k);
        }
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        var parts = string.Join(", ", src.GetComponentsInChildren<MeshFilter>(true).Select(f => f.name));
        Debug.Log($"[carbomb] sport car bomb prefab: {b.size.x:F2} x {b.size.y:F2} x {b.size.z:F2} m, {tris} triangles, parts {parts}");
    }
}
