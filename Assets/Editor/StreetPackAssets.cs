// The owner's street pack as game pieces (Dec 2026): for each piece Tools/blender/prep_street_pack.py and
// street_pack_sheets.py made (Models/StreetPack/Ready: <name>.glb with LOD0..2, <name>.json, <name>_base/_normal/_ms),
// one URP/Lit material (GPU instancing on: the same barrier or drum stands many times in a street) and one prefab
// (Prefabs/StreetPack/<name>.prefab): a LOD group over the three meshes and the colliders its kind wants -
//   cars and the bus: a box on Ignore Raycast for bodies to walk into, and the real shell ("Body collider", LOD1) for
//                     rounds, sight and the walkable map (as CarColliders does for the city's own cars)
//   barriers, sandbags, rubble, the mast: their own shape (LOD1, or LOD2 for the mast's lattice)
//   containers: an exact box; drums: an upright capsule
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod StreetPackAssets.Build
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class StreetPackAssets
{
    public const string Ready = "Assets/Benghazi/Models/StreetPack/Ready", MatDir = "Assets/Benghazi/Materials/StreetPack", PrefabDir = "Assets/Benghazi/Prefabs/StreetPack";
    const string DetailDir = MatDir + "/Detail";

    [System.Serializable] public class Info { public string name, cat, src; public float[] size, body; public int[] tris; public float cover, peak; public int raw_tris, tex; }

    public static Info Read(string name) => JsonUtility.FromJson<Info>(File.ReadAllText($"{Ready}/{name}.json"));
    public static IEnumerable<string> Names() => Directory.GetFiles(Ready, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n);
    public static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab");

    /// <summary>All of it: the prefabs, the pieces in the city (saved), the walkable map and the enemy spawn points again
    /// (the new cover is cover for them too), saved.  -executeMethod StreetPackAssets.All</summary>
    public static void All()
    {
        Build();
        CityDetail.StreetPackRun();
        GameplaySetup.NavOnly();
        // the ways a BTR and a technical will drive, planned on that mesh and their hulls swept along them: a piece of
        // the pack in the way is taken out, and the mesh baked again without it
        // (a way that went round a piece now taken out may meet another: again, until none is met, at most four times)
        for (int i = 0; i < 4; i++) { if (CityDetail.ClearVehicleWays() == 0) break; GameplaySetup.NavOnly(); }
        CityDetail.SettleAll();
    }

    public static void Build()
    {
        AssetDatabase.Refresh();
        Directory.CreateDirectory(MatDir); Directory.CreateDirectory(PrefabDir);
        int n = 0;
        foreach (var name in Names()) if (Make(name)) n++;
        AssetDatabase.SaveAssets();
        Debug.Log($"[street] {n} pieces made into prefabs");
    }

    static Material Mat(string name, Info info)
    {
        var path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        var b = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Ready}/{name}_base.jpg");
        var nm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Ready}/{name}_normal.jpg");
        var ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Ready}/{name}_ms.png");
        m.SetTexture("_BaseMap", b); m.SetColor("_BaseColor", Color.white);
        if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        if (ms)
        {
            m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f); m.SetFloat("_Metallic", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetTexture("_OcclusionMap", ms); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP");
        }
        m.SetFloat("_SpecularHighlights", 1f); m.SetFloat("_EnvironmentReflections", 1f);
        // (polish pass, Dec 2026) the occlusion sheet is a real bake now (street_pack_sheets.py: G from Cycles' AO of the raw
        // mesh), and a fine grit over every piece that only shows close - strongest on concrete and sandbags, light on
        // painted steel; tiled by the piece's own size so a grain is ~5 cm on a drum and on a bus alike
        var (grit, bump) = info.cat switch
        {
            "barriers_intact" or "barriers_damaged" or "rubble" => (0.35f, 1.05f),
            "sandbags" => (0.30f, 1.0f),
            "telecom_tower" => (0.0f, 1.0f),
            "wreck_cars" => (0.10f, 1.0f),     // (0.18 mottled the white Opel's paint grey at a metre)
            _ => (0.18f, 1.0f),
        };
        m.SetFloat("_BumpScale", nm ? bump : 1f);
        var dA = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailDir + "/grit_albedo.png"); var dN = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailDir + "/grit_normal.png");
        if (grit > 0 && dA && dN)
        {
            float tile = Mathf.Max(1f, Mathf.Max(info.size[0], Mathf.Max(info.size[1], info.size[2])) / 0.55f);
            m.SetTexture("_DetailAlbedoMap", dA); m.SetTexture("_DetailNormalMap", dN);
            m.SetTextureScale("_DetailAlbedoMap", new Vector2(tile, tile)); m.SetTextureScale("_DetailNormalMap", new Vector2(tile, tile));
            m.SetFloat("_DetailAlbedoMapScale", grit); m.SetFloat("_DetailNormalMapScale", grit); m.EnableKeyword("_DETAIL_MULX2");
        }
        else { m.SetTexture("_DetailAlbedoMap", null); m.SetTexture("_DetailNormalMap", null); m.DisableKeyword("_DETAIL_MULX2"); }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static bool Make(string name)
    {
        var info = Read(name);
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Ready}/{name}.glb");
        if (!src) { Debug.LogError($"[street] {name}: no {Ready}/{name}.glb"); return false; }
        var meshes = new Mesh[3];
        foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
            for (int i = 0; i < 3; i++) if (mf.name == $"LOD{i}") meshes[i] = mf.sharedMesh;
        if (meshes.Any(x => !x)) { Debug.LogError($"[street] {name}: LOD meshes missing ({string.Join(",", src.GetComponentsInChildren<MeshFilter>(true).Select(f => f.name))})"); return false; }
        var mat = Mat(name, info);

        var root = new GameObject(name);
        var rs = new Renderer[3];
        for (int i = 0; i < 3; i++)
        {
            var c = new GameObject($"LOD{i}"); c.transform.SetParent(root.transform, false);
            c.AddComponent<MeshFilter>().sharedMesh = meshes[i];
            var r = c.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; rs[i] = r;
            // (polish pass) the wrecks' panels, the containers' doors and the mast's lattice are single sheets open at the back:
            // cast from their front faces only, the sun went through them in holes; both faces cast
            bool thin = info.cat == "wreck_cars" || info.cat == "containers" || info.cat == "telecom_tower";
            r.shadowCastingMode = i == 2 && info.cat != "telecom_tower" ? ShadowCastingMode.Off : thin ? ShadowCastingMode.TwoSided : ShadowCastingMode.On;
            r.lightProbeUsage = LightProbeUsage.BlendProbes; r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        }
        // how big on screen each level is shown: the mast stays up to the horizon; a drum goes when it is a few pixels
        float[] at = info.cat switch
        {
            "telecom_tower" => new[] { 0.20f, 0.05f, 0.002f },
            "barrels" => new[] { 0.14f, 0.045f, 0.008f },
            "wreck_cars" or "containers" => new[] { 0.26f, 0.07f, 0.006f },
            _ => new[] { 0.20f, 0.06f, 0.007f },
        };
        var lg = root.AddComponent<LODGroup>();
        lg.SetLODs(new[] { new LOD(at[0], new[] { rs[0] }), new LOD(at[1], new[] { rs[1] }), new LOD(at[2], new[] { rs[2] }) });
        lg.RecalculateBounds();

        var bounds = meshes[0].bounds;
        switch (info.cat)
        {
            case "wreck_cars":
            {
                var bc = root.AddComponent<BoxCollider>(); bc.center = bounds.center; bc.size = Vector3.Scale(bounds.size, new Vector3(0.94f, 0.96f, 0.97f));
                root.layer = 2;                                                     // Ignore Raycast: the box is for bodies
                var body = new GameObject(CarColliders.ChildName); body.transform.SetParent(root.transform, false); body.layer = 0;
                body.AddComponent<MeshCollider>().sharedMesh = meshes[1];
                break;
            }
            case "containers":
            {
                // the steel box itself (Blender W, L, H): the first container's open doors and loose bars stand outside it
                var b = info.body != null && info.body.Length == 3 ? new Vector3(info.body[0], info.body[2], info.body[1]) : bounds.size;
                var bc = root.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, b.y / 2f, 0f); bc.size = b; break;
            }
            case "barrels":
            {
                var cc = root.AddComponent<CapsuleCollider>(); cc.center = bounds.center; cc.direction = 1;
                cc.radius = Mathf.Min(bounds.size.x, bounds.size.z) / 2f; cc.height = bounds.size.y; break;
            }
            default:
                root.AddComponent<MeshCollider>().sharedMesh = info.cat == "telecom_tower" ? meshes[2] : meshes[1]; break;
        }
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.NavigationStatic);
        PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(root);
        Debug.Log($"[street] {name} ({info.cat}): {info.size[0]:F2} x {info.size[1]:F2} x {info.size[2]:F2} m, triangles {string.Join(" / ", info.tris)} (raw {info.raw_tris})");
        return true;
    }
}
