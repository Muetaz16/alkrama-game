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

    /// <summary>His face can move (owner, Dec 2026: "blendshapes"): five shapes on the head's own points - BrowRaise,
    /// BrowFurrow, Squint, Smile, JawSet - each a move of a few millimetres with a soft edge, laid out from the middle of
    /// his eyes (across, up, forward). Deltas only: no point, triangle, weight, UV or normal of the mesh itself changes,
    /// and at weight 0 he is exactly as he was. His eyes are painted on the scan (no lids, no mouth inside), so there is
    /// no blink and no open jaw: those need a head built for them. Run again: the shapes are replaced, not added twice.</summary>
    public static readonly string[] ShapeNames = { "BrowRaise", "BrowFurrow", "Squint", "Smile", "JawSet", "Blink", "JawOpen" };
    public static void Shapes()
    {
        Vector3 eyeA = new Vector3(0.0032f, 1.6860f, 0.1035f), eyeB = new Vector3(-0.0507f, 1.6863f, 0.0750f);          // (as in HeroHead: the middles of his eyes)
        var E0 = (eyeA + eyeB) / 2f; var L = (eyeA - eyeB).normalized; var U = (Vector3.up - L * Vector3.Dot(Vector3.up, L)).normalized; var F = Vector3.Cross(L, U); if (F.z < 0) F = -F;
        float G(float x, float w) => Mathf.Exp(-(x / w) * (x / w));
        string said = "";
        foreach (var path in new[] { Body, Coarse })
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (!m) continue; var v = m.vertices; var onHead = new bool[v.Length]; foreach (int i in m.GetTriangles(0)) onHead[i] = true;
            var d = new Vector3[ShapeNames.Length][]; for (int k = 0; k < d.Length; k++) d[k] = new Vector3[v.Length];
            var most = new float[ShapeNames.Length]; var n = new int[ShapeNames.Length];
            for (int i = 0; i < v.Length; i++)
            {
                if (!onHead[i]) continue; var q = v[i] - E0; float a = Vector3.Dot(q, L), h = Vector3.Dot(q, U), f = Vector3.Dot(q, F), aa = Mathf.Abs(a), sg = Mathf.Sign(a);
                if (h < -0.13f || h > 0.07f || aa > 0.09f) continue;
                float front = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.045f, -0.015f, f));
                // the brows up, the forehead with them
                d[0][i] = U * (0.0034f * G(h - 0.022f, 0.015f) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.066f, 0.045f, aa)) * front);
                // the brows down and together
                float w1 = G(h - 0.018f, 0.010f) * G(aa - 0.013f, 0.017f) * front; d[1][i] = -U * (0.0022f * w1) - L * (sg * 0.0019f * w1);
                // the eyes narrowed: the cheek and lower lid up, the upper lid a little down
                d[2][i] = U * (0.0017f * G(h + 0.012f, 0.007f) * G(aa - 0.030f, 0.022f) * front) - U * (0.0007f * G(h - 0.007f, 0.004f) * G(aa - 0.030f, 0.016f) * front);
                // the corners of his mouth out and up, the cheeks lifted
                float w3 = G(h + 0.064f, 0.012f) * G(aa - 0.026f, 0.012f) * front, w3b = G(h + 0.040f, 0.014f) * G(aa - 0.038f, 0.016f) * front;
                d[3][i] = L * (sg * 0.0021f * w3) + U * (0.0021f * w3 + 0.0011f * w3b) + F * (0.0008f * w3b - 0.0008f * w3);
                // the jaw set: the muscle at its corner out
                d[4][i] = L * (sg * 0.0015f * G(h + 0.070f, 0.020f) * G(aa - 0.058f, 0.014f) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.075f, -0.045f, f)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.02f, -0.01f, f)));
                // Blink (his eyes are painted on the skin: no ball, no lid of its own). The opening - an almond 30 mm wide, 10 high
                // round each pupil - is folded shut onto a line just under its middle, and the skin of the upper lid drawn
                // down after it from the brow; the lower lid comes up a little.
                {
                    float x = (aa - 0.0305f) / 0.0155f, open = x * x < 1f ? 0.0052f * Mathf.Sqrt(1f - x * x) : 0f, wide = Mathf.SmoothStep(0, 1, open / 0.0020f);
                    float shut = -0.45f * open, dh = 0f;
                    if (h <= open && h >= -open) dh = shut - h;
                    else if (h > open && h < open + 0.013f) dh = (shut - open) * (1f - (h - open) / 0.013f);
                    else if (h < -open && h > -open - 0.004f) dh = (shut + open) * (1f - (-open - h) / 0.004f);
                    d[5][i] = U * (dh * wide * front);
                }
                // JawOpen: everything under the line of his lips swings down and back about the joint in front of his ear,
                // 5 degrees. There is no mouth inside the scan: the strip of skin along the line of his lips is drawn out
                // into the dark of it. At the corners of his mouth and back along the jaw the swing eases to nothing.
                {
                    const float mouthH = -0.056f, hingeH = -0.018f, hingeD = -0.078f, turn = 0.088f;
                    float edge = 0.0011f + 0.014f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.019f, 0.036f, aa));
                    float under = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(mouthH + edge, mouthH - edge, h));
                    float wj = under * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.070f, -0.015f, f)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.132f, -0.108f, h));
                    d[6][i] = (U * (-turn * (f - hingeD)) + F * (turn * (h - hingeH))) * wj;
                }
                for (int k = 0; k < d.Length; k++) { float mag = d[k][i].magnitude; if (mag < 2e-5f) d[k][i] = Vector3.zero; else { n[k]++; most[k] = Mathf.Max(most[k], mag); } }
            }
            m.ClearBlendShapes(); for (int k = 0; k < d.Length; k++) m.AddBlendShapeFrame(ShapeNames[k], 100f, d[k], null, null);
            EditorUtility.SetDirty(m);
            said += $" {System.IO.Path.GetFileNameWithoutExtension(path)}: " + string.Join(", ", ShapeNames.Select((s, k) => $"{s} {n[k]} points to {most[k] * 1000:F1} mm")) + ";";
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[hero fit] face shapes:" + said);
    }

    /// <summary>After the painter has made a new sculpt (../hero_head/sculpt.bin): the scan's own mesh gives up its face
    /// shapes, the head is sculpted from it again, and the shapes are laid on both again.</summary>
    public static void Resculpt()
    {
        var c = AssetDatabase.LoadAssetAtPath<Mesh>(Coarse); if (!c) { Debug.LogError("[hero fit] no coarse mesh"); return; }
        c.ClearBlendShapes(); EditorUtility.SetDirty(c); AssetDatabase.SaveAssets();
        HeroHead.Sculpt(); Shapes(); HeroHead.Bind();
    }
}
