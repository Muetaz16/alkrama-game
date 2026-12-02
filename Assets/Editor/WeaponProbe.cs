// Looks at a weapon model before it is put in the player's hands: its parts, bones, size, triangle count,
// and a picture of it from the side next to the rifle the game uses now.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod WeaponProbe.Run
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class WeaponProbe
{
    const string Dir = "Assets/Benghazi/Models/Weapons/Stein/AK47";

    public static void Run()
    {
        // textures: the normal map as a normal map, the packed roughness / metal / occlusion map as plain data
        foreach (var p in Directory.GetFiles(Dir, "*.png"))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(p.Replace((char)92, '/')); if (!ti) continue;
            bool n = p.EndsWith("_N.png"), data = p.EndsWith("_RMAO.png");
            ti.textureType = n ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = !n && !data; ti.maxTextureSize = 2048; ti.mipmapEnabled = true;
            ti.SaveAndReimport();
        }
        var sb = new StringBuilder();
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/SKM_AK47.fbx");
        var old = Resources.Load<GameObject>("Guns/gun_ak");
        Describe("pack AK (SKM_AK47.fbx)", fbx, sb); Describe("current AK (gun_ak.glb)", old, sb);
        Directory.CreateDirectory("../unity_shots_urp");
        File.WriteAllText("../unity_shots_urp/weapon_probe.txt", sb.ToString());
        Debug.Log("[weapon] " + sb.ToString().Replace("\n", "\n[weapon] "));
        Picture(fbx, "../unity_shots_urp/weapon_new_ak.png", NewMaterial());
        Picture(old, "../unity_shots_urp/weapon_old_ak.png", null);
    }

    // every model of the pack: renderers, skeleton, and what hangs on each bone (triangles and where they are)
    //   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod WeaponProbe.All
    public static void All()
    {
        const string root = "Assets/Benghazi/Models/Weapons/Stein";
        var sb = new StringBuilder();
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { root }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            if (mi && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Describe(path, fbx, sb);
            if (!fbx) continue;
            var inst = Object.Instantiate(fbx); inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
            foreach (var sk in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var src = sk.sharedMesh; var baked = new Mesh(); sk.BakeMesh(baked, true);
                var M = sk.transform.localToWorldMatrix; var v = baked.vertices.Select(p => M.MultiplyPoint3x4(p)).ToArray();
                var bw = src.boneWeights; var bones = sk.bones;
                sb.AppendLine($"   by bone, '{sk.name}':");
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var t = src.GetTriangles(s);
                    foreach (var g in Enumerable.Range(0, t.Length / 3).GroupBy(k => bw[t[3 * k]].boneIndex0).OrderBy(g => g.Key))
                    {
                        var b = new Bounds(v[t[3 * g.First()]], Vector3.zero);
                        foreach (int k in g) for (int c = 0; c < 3; c++) b.Encapsulate(v[t[3 * k + c]]);
                        sb.AppendLine($"      sub {s} {(bones[g.Key] ? bones[g.Key].name : "?"),-22} {g.Count(),6} tris  min {b.min:F3} max {b.max:F3}");
                    }
                }
                Object.DestroyImmediate(baked);
            }
            Object.DestroyImmediate(inst);
        }
        Directory.CreateDirectory("../unity_shots_urp");
        File.WriteAllText("../unity_shots_urp/weapon_probe_all.txt", sb.ToString());
    }

    static Material NewMaterial()
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/T_AK47_C.png"));
        var n = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/T_AK47_N.png"); if (n) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
        m.SetFloat("_Smoothness", 0.35f); m.SetFloat("_Metallic", 0.3f);
        return m;
    }

    static void Describe(string title, GameObject go, StringBuilder sb)
    {
        sb.AppendLine("== " + title);
        if (!go) { sb.AppendLine("   NOT FOUND"); return; }
        var inst = Object.Instantiate(go); inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
        var rs = inst.GetComponentsInChildren<Renderer>(true);
        var b = new Bounds(); bool any = false; int tris = 0;
        foreach (var r in rs)
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh) { tris += mesh.triangles.Length / 3; sb.AppendLine($"   {r.GetType().Name} '{r.name}': {mesh.triangles.Length / 3} tris, {mesh.vertexCount} verts, {mesh.subMeshCount} submesh, materials [{string.Join(", ", r.sharedMaterials.Select(m => m ? m.name : "none"))}], bounds {r.bounds.center:F3} size {r.bounds.size:F3}{(r is SkinnedMeshRenderer s2 ? $", {s2.bones.Length} bones" : "")}"); }
        }
        sb.AppendLine($"   root scale {inst.transform.localScale:F3}, total {tris} tris, bounds centre {b.center:F3} size {b.size:F3}");
        sb.AppendLine("   nodes:");
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
        {
            int depth = 0; for (var p = t; p.parent; p = p.parent) depth++;
            sb.AppendLine($"   {new string(' ', depth * 2)}{t.name}  pos {inst.transform.InverseTransformPoint(t.position):F3} fwd {t.forward:F2} up {t.up:F2}");
        }
        Object.DestroyImmediate(inst);
    }

    // the model alone, seen square from its side and from three-quarters, on a grey ground
    static void Picture(GameObject go, string file, Material over)
    {
        if (!go) return;
        var inst = Object.Instantiate(go); inst.transform.position = new Vector3(0, 100, 0);
        var rs = inst.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) { Object.DestroyImmediate(inst); return; }
        if (over) foreach (var r in rs) r.sharedMaterials = Enumerable.Repeat(over, r.sharedMaterials.Length).ToArray();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
        var lg = new GameObject("l").AddComponent<Light>(); lg.type = LightType.Directional; lg.intensity = 1.4f; lg.transform.rotation = Quaternion.Euler(40, 30, 0);
        var camGo = new GameObject("c"); var cam = camGo.AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.32f, 0.33f, 0.35f); cam.fieldOfView = 30; cam.nearClipPlane = 0.01f;
        var rt = new RenderTexture(1600, 900, 24); var tex = new Texture2D(1600, 1800, TextureFormat.RGB24, false);
        // the long axis of the model decides where "the side" is
        Vector3 along = b.size.x > b.size.z ? Vector3.right : Vector3.forward, side = Vector3.Cross(Vector3.up, along);
        for (int v = 0; v < 2; v++)
        {
            var dir = v == 0 ? side : (side * 0.75f + along * 0.55f + Vector3.up * 0.35f).normalized;
            camGo.transform.position = b.center + dir * size * 2.1f; camGo.transform.rotation = Quaternion.LookRotation(b.center - camGo.transform.position);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, v == 0 ? 900 : 0);
        }
        tex.Apply(); File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lg.gameObject); Object.DestroyImmediate(inst);
    }
}
