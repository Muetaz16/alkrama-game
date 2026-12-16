using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// (graphics, 16 Dec 2026) What in the stage is drawn as one flat colour: every material of the scene without a base map, by the
// area of the triangles it covers inside the battle area, its colour, and whether its meshes have texture coordinates.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FlatReport.Run
public static class FlatReport
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var area = new Dictionary<Material, (float a, int n, int uv, string ex)>(); float total = 0, flat = 0;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh || r.transform.name.StartsWith("LOD") && r.transform.name != "LOD0") continue;
            var b = r.bounds; if (Mathf.Abs(b.center.x) > 235f && b.extents.x < 200f || Mathf.Abs(b.center.z) > 235f && b.extents.z < 200f) continue;
            var ms = r.sharedMaterials; var vs = mesh.vertices; var lw = r.transform.localToWorldMatrix; bool uv = mesh.uv != null && mesh.uv.Length == vs.Length;
            for (int s = 0; s < mesh.subMeshCount && s < ms.Length; s++)
            {
                var m = ms[s]; if (!m) continue; if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                var t = mesh.GetTriangles(s); float a = 0;
                for (int i = 0; i + 2 < t.Length; i += 3) { var p = lw.MultiplyPoint3x4(vs[t[i]]); a += Vector3.Cross(lw.MultiplyPoint3x4(vs[t[i + 1]]) - p, lw.MultiplyPoint3x4(vs[t[i + 2]]) - p).magnitude * 0.5f; }
                total += a;
                bool has = (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap")) || (m.HasProperty("_MainTex") && m.GetTexture("_MainTex")) || (m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture"));
                if (has) continue; flat += a;
                var e = area.TryGetValue(m, out var x) ? x : (0f, 0, 0, r.name); area[m] = (e.Item1 + a, e.Item2 + 1, e.Item3 + (uv ? 1 : 0), e.Item4);
            }
        }
        var sb = new StringBuilder($"[flat] {flat:F0} of {total:F0} m2 in the battle area is a flat colour ({area.Count} materials)\n");
        foreach (var kv in area.OrderByDescending(k => k.Value.a).Take(70))
        {
            var m = kv.Key; Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor") : Color.magenta;
            sb.AppendLine($"[flat] {kv.Value.a,8:F0} m2 {kv.Value.n,4} parts uv {kv.Value.uv,4} {m.name} <{m.shader.name}> rgb {c.r:F2} {c.g:F2} {c.b:F2} e.g. {kv.Value.ex} @ {AssetDatabase.GetAssetPath(m)}");
        }
        Debug.Log(sb.ToString());
    }

    // the surfaces that are near black by their own colour (the mean of the map times the tint), by the area they cover:
    //   -executeMethod FlatReport.Dark
    public static void Dark()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var mean = new Dictionary<Material, Color>(); var area = new Dictionary<Material, (float a, int n, string ex, Vector3 at)>();
        Color Mean(Material m)
        {
            if (mean.TryGetValue(m, out var c)) return c;
            c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor") : Color.white; c = c.linear;
            Texture t = null; foreach (var n in new[] { "_BaseMap", "baseColorTexture", "_MainTex" }) if (!t && m.HasProperty(n)) t = m.GetTexture(n);
            if (t && !m.shader.name.Contains("CityStone"))
            {
                var rt = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear); Graphics.Blit(t, rt); var was = RenderTexture.active; RenderTexture.active = rt;
                var x = new Texture2D(256, 256, TextureFormat.RGBAFloat, false, true); x.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); x.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
                Color a = Color.clear; var px = x.GetPixels(); foreach (var q in px) a += q; a /= px.Length; Object.DestroyImmediate(x); c = new Color(c.r * a.r, c.g * a.g, c.b * a.b);
            }
            return mean[m] = c;
        }
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh || r.name.StartsWith("LOD") && r.name != "LOD0") continue;
            var ms = r.sharedMaterials; var vs = mesh.vertices; var lw = r.transform.localToWorldMatrix;
            for (int s = 0; s < mesh.subMeshCount && s < ms.Length; s++)
            {
                var m = ms[s]; if (!m || mesh.GetTopology(s) != MeshTopology.Triangles) continue; var c = Mean(m); if (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b > 0.07f) continue;
                var t = mesh.GetTriangles(s); float a = 0; if (t.Length == 0) continue;
                for (int i = 0; i + 2 < t.Length; i += 3) { var p = lw.MultiplyPoint3x4(vs[t[i]]); a += Vector3.Cross(lw.MultiplyPoint3x4(vs[t[i + 1]]) - p, lw.MultiplyPoint3x4(vs[t[i + 2]]) - p).magnitude * 0.5f; }
                var e = area.TryGetValue(m, out var y) ? y : (0f, 0, r.name, lw.MultiplyPoint3x4(vs[t[0]])); area[m] = (e.Item1 + a, e.Item2 + 1, e.Item3, e.Item4);
            }
        }
        foreach (var kv in area.OrderByDescending(k => k.Value.a).Take(60))
            Debug.Log($"[dark] {kv.Value.a,8:F0} m2 {kv.Value.n,4} parts {kv.Key.name} <{kv.Key.shader.name}> albedo {mean[kv.Key].r:F3} {mean[kv.Key].g:F3} {mean[kv.Key].b:F3} e.g. {kv.Value.ex} {kv.Value.at:F0} @ {AssetDatabase.GetAssetPath(kv.Key)}");
    }
}
