using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// The hero's fit (owner, Dec 2026: 184 cm, 85 kg - "lean shoulders, arms and forearms, not bulky").
public static class HeroFit
{
    const string Body = "Assets/Benghazi/Characters/Player/PlayerBody.asset", Coarse = "Assets/Benghazi/Characters/Player/PlayerBodyCoarse.asset";
    const string Fbx = "Assets/Benghazi/Characters/Soldier/Soldier.fbx";

    static Dictionary<string, int> Bones(out Transform[] list)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx); var smr = go.GetComponentsInChildren<SkinnedMeshRenderer>().OrderByDescending(s => s.sharedMesh.vertexCount).First();
        list = smr.bones; var d = new Dictionary<string, int>(); for (int i = 0; i < list.Length; i++) d[list[i].name.Replace("mixamorig:", "")] = i; return d;
    }

    public static void Measure()
    {
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(Body); var v = m.vertices; var bw = m.boneWeights; var bp = m.bindposes; var idx = Bones(out var bl);
        Vector3 J(string n) => bp[idx[n]].inverse.MultiplyPoint(Vector3.zero);
        Debug.Log($"[hero fit] bones {string.Join(",", idx.Keys.Where(k => k.Contains("Arm") || k.Contains("Shoulder") || k.Contains("Leg") || k.Contains("Foot") || k.Contains("Toe") || k.Contains("Hand") && k.Length < 10))}");
        foreach (var side in new[] { "Left", "Right" })
        {
            Vector3 sh = J(side + "Arm"), el = J(side + "ForeArm"), wr = J(side + "Hand");
            string s = $"[hero fit] {side} arm: shoulder {sh}, elbow {el}, wrist {wr};";
            foreach (var (a, b, name) in new[] { (sh, el, "upper"), (el, wr, "fore") })
                for (int k = 0; k < 5; k++)
                {
                    float t0 = k / 5f, t1 = (k + 1) / 5f; var ax = (b - a); float len = ax.magnitude; ax /= len; float mx = 0, sum = 0; int n = 0;
                    for (int i = 0; i < v.Length; i++) { float t = Vector3.Dot(v[i] - a, ax) / len; if (t < t0 || t >= t1) continue; float r = Vector3.Cross(v[i] - a, ax).magnitude; if (r > 0.12f) continue; mx = Mathf.Max(mx, r); sum += r; n++; }
                    s += $" {name}{k} max {mx * 100:F1} mean {(n > 0 ? sum / n * 100 : 0):F1} cm ({n});";
                }
            Debug.Log(s);
            Vector3 kn = J(side + "Leg"), an = J(side + "Foot"); string l = $"[hero fit] {side} leg: knee {kn}, ankle {an};";
            var subOf = new int[v.Length]; for (int sm = 0; sm < m.subMeshCount; sm++) foreach (int i in m.GetTriangles(sm)) subOf[i] = sm + 1;
            for (float y = 0.06f; y < 0.42f; y += 0.03f)
            {
                var c = new float[8]; var mxr = new float[8]; var cnt = new int[8];
                for (int i = 0; i < v.Length; i++) { if (subOf[i] == 0 || Mathf.Abs(v[i].y - y) > 0.015f || Mathf.Abs(v[i].x - an.x) > 0.13f) continue; float r = new Vector2(v[i].x - Mathf.Lerp(an.x, kn.x, (y - an.y) / (kn.y - an.y)), v[i].z - Mathf.Lerp(an.z, kn.z, (y - an.y) / (kn.y - an.y))).magnitude; cnt[subOf[i]]++; mxr[subOf[i]] = Mathf.Max(mxr[subOf[i]], r); }
                l += $" y{y:F2}:"; for (int sm = 1; sm < 8; sm++) if (cnt[sm] > 0) l += $" s{sm - 1} n{cnt[sm]} r{mxr[sm] * 100:F1}";
                l += ";";
            }
            Debug.Log(l);
        }
        var mats = string.Join(", ", Enumerable.Range(0, m.subMeshCount).Select(sm => $"s{sm} {m.GetTriangles(sm).Length / 3}")); Debug.Log($"[hero fit] submeshes {mats}");
    }

    const string Mark = "Assets/Editor/HeroFit.done.txt";
    /// <summary>His arms made lean: every point of the upper arm and the forearm drawn toward the middle of its own
    /// cross-section by Slim (most between the shoulder's turn and the wrist, nothing at either). Positions only: no
    /// triangle, weight, UV or normal is touched, the hands and the shoulders stay. Once: a second run does nothing.</summary>
    const float Slim = 0.15f;
    public static void Arms()
    {
        if (System.IO.File.Exists(Mark)) { Debug.Log("[hero fit] arms: already made lean (" + System.IO.File.ReadAllText(Mark).Trim() + ") - nothing done"); return; }
        var idx = Bones(out _); string said = "";
        foreach (var path in new[] { Body, Coarse })
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (!m) continue; var v = m.vertices; var bw = m.boneWeights; var bp = m.bindposes;
            Vector3 J(string n) => bp[idx[n]].inverse.MultiplyPoint(Vector3.zero);
            int moved = 0; float most = 0;
            foreach (var side in new[] { "Left", "Right" })
            {
                int bA = idx[side + "Arm"], bF = idx[side + "ForeArm"]; float sx = Mathf.Sign(J(side + "Arm").x), xs = Mathf.Abs(J(side + "Arm").x), xw = Mathf.Abs(J(side + "Hand").x);
                float W(int i) { var w = bw[i]; float t = 0; if (w.boneIndex0 == bA || w.boneIndex0 == bF) t += w.weight0; if (w.boneIndex1 == bA || w.boneIndex1 == bF) t += w.weight1; if (w.boneIndex2 == bA || w.boneIndex2 == bF) t += w.weight2; if (w.boneIndex3 == bA || w.boneIndex3 == bF) t += w.weight3; return t; }
                // the middle of each centimetre of the arm (he is bound with them straight out along x)
                const int N = 80; var cy = new float[N]; var cz = new float[N]; var cn = new int[N]; var lo = new Vector2[N]; var hi = new Vector2[N];
                for (int k = 0; k < N; k++) { lo[k] = new Vector2(9, 9); hi[k] = new Vector2(-9, -9); }
                for (int i = 0; i < v.Length; i++) { if (v[i].x * sx < 0.1f || W(i) < 0.6f) continue; int k = Mathf.Clamp((int)(v[i].x * sx * 100f), 0, N - 1); lo[k] = Vector2.Min(lo[k], new Vector2(v[i].y, v[i].z)); hi[k] = Vector2.Max(hi[k], new Vector2(v[i].y, v[i].z)); cn[k]++; }
                for (int k = 0; k < N; k++) { cy[k] = (lo[k].x + hi[k].x) / 2f; cz[k] = (lo[k].y + hi[k].y) / 2f; }
                Vector2 Mid(float x) { int k0 = Mathf.Clamp(Mathf.RoundToInt(x * 100f), 0, N - 1); float y = 0, z = 0; int n = 0; for (int k = k0 - 2; k <= k0 + 2; k++) if (k >= 0 && k < N && cn[k] > 8) { y += cy[k]; z += cz[k]; n++; } return n > 0 ? new Vector2(y / n, z / n) : new Vector2(float.NaN, 0); }
                for (int i = 0; i < v.Length; i++)
                {
                    float w = W(i); if (w < 0.02f || v[i].x * sx < 0.1f) continue; float x = v[i].x * sx; var c = Mid(x); if (float.IsNaN(c.x)) continue;
                    float along = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(xs + 0.02f, xs + 0.09f, x)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(xw, xw - 0.05f, x));
                    float k = Slim * w * along; if (k < 1e-4f) continue;
                    var p = v[i]; p.y = c.x + (p.y - c.x) * (1 - k); p.z = c.y + (p.z - c.y) * (1 - k); most = Mathf.Max(most, (p - v[i]).magnitude); v[i] = p; moved++;
                }
            }
            m.vertices = v; m.RecalculateBounds(); EditorUtility.SetDirty(m);
            said += $" {System.IO.Path.GetFileNameWithoutExtension(path)}: {moved} points drawn in, the most {most * 1000:F1} mm;";
        }
        AssetDatabase.SaveAssets(); System.IO.File.WriteAllText(Mark, $"arms drawn in by {Slim:F2} of their cross-section\n"); AssetDatabase.Refresh();
        Debug.Log("[hero fit] arms made lean by " + Slim + ":" + said);
    }
}
