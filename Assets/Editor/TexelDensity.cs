using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Texel density standard (graphics roadmap, 15 Dec 2026): how many texture pixels land on one metre of each surface the
// player can walk up to, per material, measured on the meshes as they are in the scene (the merged city meshes too).
//   standard: >= 512 px/m within 5 m of where the player can stand (walls, ground, cover), >= 256 px/m beyond;
//             the guns and arms are not counted (their own standard: 4K sheets).
//   per triangle: density = sqrt(texture pixels x UV area x tiling^2 / world area); a material's figure is the median
//   over its triangles weighted by world area, with the 10th percentile beside it (the stretched parts).
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod TexelDensity.Report      -> Docs/graphics/texel-density.md
public static class TexelDensity
{
    public const float Near = 512f, Far = 256f, NearRadius = 300f;      // (the play area round the start: the Corniche and its streets)

    class Acc { public List<(float d, float a)> s = new(); public int tex; public string texName; public HashSet<string> objs = new(); }

    [MenuItem("Benghazi/Graphics roadmap: texel density report")]
    public static void Report()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var player = GameObject.Find("Player"); var at = player ? player.transform.position : Vector3.zero;
        var acc = new Dictionary<Material, Acc>();
        int skipped = 0;
        foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!mr.enabled || mr.gameObject.layer == 28 || mr.gameObject.layer == 30) continue;
            var mf = mr.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
            if (!mesh || !mesh.isReadable) { skipped++; continue; }
            if (mr.bounds.SqrDistance(at) > NearRadius * NearRadius) continue;
            var v = mesh.vertices; var uv = mesh.uv; if (uv == null || uv.Length != v.Length) continue;
            var M = mr.localToWorldMatrix;
            var wv = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) wv[i] = M.MultiplyPoint3x4(v[i]);
            var mats = mr.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                var m = mats[s]; if (!m) continue;
                var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.mainTexture : null;
                if (!t) continue;
                var sc = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
                float px = t.width * t.height * Mathf.Abs(sc.x * sc.y);
                if (!acc.TryGetValue(m, out var a)) acc[m] = a = new Acc { tex = Mathf.Max(t.width, t.height), texName = t.name };
                a.objs.Add(mr.name);
                var tri = mesh.GetTriangles(s);
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    int i0 = tri[k], i1 = tri[k + 1], i2 = tri[k + 2];
                    float wa = Vector3.Cross(wv[i1] - wv[i0], wv[i2] - wv[i0]).magnitude * 0.5f;
                    if (wa < 1e-5f) continue;
                    var c = (wv[i0] + wv[i1] + wv[i2]) / 3f; if ((c - at).sqrMagnitude > NearRadius * NearRadius) continue;
                    Vector2 e1 = uv[i1] - uv[i0], e2 = uv[i2] - uv[i0];
                    float ua = Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5f; if (ua < 1e-9f) continue;
                    a.s.Add((Mathf.Sqrt(px * ua / wa), wa));
                }
            }
        }
        float Pct(List<(float d, float a)> s, float q)
        {
            var o = s.OrderBy(x => x.d).ToList(); float tot = o.Sum(x => x.a), run = 0;
            foreach (var x in o) { run += x.a; if (run >= q * tot) return x.d; }
            return o.Count > 0 ? o[^1].d : 0;
        }
        var rows = acc.Where(kv => kv.Value.s.Count > 0).Select(kv => (m: kv.Key, a: kv.Value, area: kv.Value.s.Sum(x => x.a), med: Pct(kv.Value.s, 0.5f), p10: Pct(kv.Value.s, 0.1f)))
                      .OrderByDescending(r => r.area).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("# كثافة الخامات (texel density)");
        sb.AppendLine();
        sb.AppendLine($"قيست في `Corniche.unity` على كل سطح ضمن {NearRadius:F0} م من موضع بدء اللاعب (السلاح والذراعان خارج القياس)، بالأداة `Assets/Editor/TexelDensity.cs`. ");
        sb.AppendLine($"المعيار: ≥ {Near:F0} بكسل/متر لما يقترب منه اللاعب (الجدران والأرض والسواتر)، و≥ {Far:F0} لما بعده. الوسيط موزون بمساحة المثلثات، والعُشير الأدنى (p10) يكشف الأجزاء الممطوطة.");
        sb.AppendLine();
        float tot = rows.Sum(r => r.area);
        float okNear = rows.Where(r => r.med >= Near).Sum(r => r.area), okFar = rows.Where(r => r.med >= Far).Sum(r => r.area);
        sb.AppendLine($"- المساحة المقيسة: {tot:F0} م² في {rows.Count} مادة (تُخطّت {skipped} شبكة غير مقروءة).");
        sb.AppendLine($"- عند {Near:F0} أو أكثر: {100 * okNear / Mathf.Max(tot, 1):F0}% من المساحة. عند {Far:F0} أو أكثر: {100 * okFar / Mathf.Max(tot, 1):F0}%.");
        sb.AppendLine();
        sb.AppendLine("| المادة | الخامة | المساحة م² | الوسيط px/m | p10 px/m | الحكم |");
        sb.AppendLine("|---|---|---:|---:|---:|---|");
        foreach (var r in rows.Take(60))
        {
            string verdict = r.med >= Near ? "يفي" : r.med >= Far ? "يفي للبعيد فقط" : "دون المعيار";
            sb.AppendLine($"| {r.m.name} | {r.a.texName} ({r.a.tex}) | {r.area:F0} | {r.med:F0} | {r.p10:F0} | {verdict} |");
        }
        Directory.CreateDirectory("Docs/graphics");
        File.WriteAllText("Docs/graphics/texel-density.md", sb.ToString(), new UTF8Encoding(false));
        Debug.Log($"[texel] {rows.Count} materials, {tot:F0} m2, >= {Near}: {100 * okNear / Mathf.Max(tot, 1):F0}%, >= {Far}: {100 * okFar / Mathf.Max(tot, 1):F0}% -> Docs/graphics/texel-density.md");
    }
}
