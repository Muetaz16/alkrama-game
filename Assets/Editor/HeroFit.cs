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

    const string MarkF = "Assets/Editor/HeroFit.forearms.txt";
    /// <summary>His forearms given their form, lean (owner, 7 Dec 2026: "muscular balance, the forearms defined without
    /// bulk - brachioradialis, flexors and extensors - smooth into the elbow and the wrist"). On the scan's own mesh, from
    /// which the game's is sculpted: each point of the forearm moves in or out from the middle of its own cross-section,
    /// by a few per cent of its distance from it - fuller in the third below the elbow (the muscle bellies: a little all
    /// round, more on the thumb's side where the brachioradialis runs up over the elbow, and underneath where the flexors
    /// lie), drawn in towards the wrist where they turn to tendon, nothing at the wrist itself or above the elbow's turn.
    /// Positions only: no triangle, weight, UV or bone is touched; the hands, upper arms and shoulders stay. Once.</summary>
    public static void Forearms()
    {
        if (System.IO.File.Exists(MarkF)) { Debug.Log("[hero fit] forearms: already shaped (" + System.IO.File.ReadAllText(MarkF).Trim() + ") - nothing done"); return; }
        var idx = Bones(out _); var m = AssetDatabase.LoadAssetAtPath<Mesh>(Coarse); if (!m) { Debug.LogError("[hero fit] no coarse mesh"); return; }
        var v = m.vertices; var bw = m.boneWeights; var bp = m.bindposes; Vector3 J(string n) => bp[idx[n]].inverse.MultiplyPoint(Vector3.zero);
        int moved = 0; float outMost = 0, inMost = 0; string said = "";
        foreach (var side in new[] { "Left", "Right" })
        {
            int bA = idx[side + "Arm"], bF = idx[side + "ForeArm"]; float sx = Mathf.Sign(J(side + "Arm").x), xe = Mathf.Abs(J(side + "ForeArm").x), xw = Mathf.Abs(J(side + "Hand").x);
            float W(int i) { var w = bw[i]; float t = 0; if (w.boneIndex0 == bA || w.boneIndex0 == bF) t += w.weight0; if (w.boneIndex1 == bA || w.boneIndex1 == bF) t += w.weight1; if (w.boneIndex2 == bA || w.boneIndex2 == bF) t += w.weight2; if (w.boneIndex3 == bA || w.boneIndex3 == bF) t += w.weight3; return t; }
            const int N = 90; var cn = new int[N]; var lo = new Vector2[N]; var hi = new Vector2[N]; var cy = new float[N]; var cz = new float[N];
            for (int k = 0; k < N; k++) { lo[k] = new Vector2(9, 9); hi[k] = new Vector2(-9, -9); }
            for (int i = 0; i < v.Length; i++) { if (v[i].x * sx < 0.1f || W(i) < 0.6f) continue; int k = Mathf.Clamp((int)(v[i].x * sx * 100f), 0, N - 1); lo[k] = Vector2.Min(lo[k], new Vector2(v[i].y, v[i].z)); hi[k] = Vector2.Max(hi[k], new Vector2(v[i].y, v[i].z)); cn[k]++; }
            for (int k = 0; k < N; k++) { cy[k] = (lo[k].x + hi[k].x) / 2f; cz[k] = (lo[k].y + hi[k].y) / 2f; }
            Vector2 Mid(float x) { int k0 = Mathf.Clamp(Mathf.RoundToInt(x * 100f), 0, N - 1); float y = 0, z = 0; int n = 0; for (int k = k0 - 2; k <= k0 + 2; k++) if (k >= 0 && k < N && cn[k] > 8) { y += cy[k]; z += cz[k]; n++; } return n > 0 ? new Vector2(y / n, z / n) : new Vector2(float.NaN, 0); }
            float G(float x, float w) => Mathf.Exp(-(x / w) * (x / w));
            var thumb = new Vector2(0.5f, 0.866f);          // (y up, z forward: bound with his palms down, the thumb's side of the forearm is its front, a little up)
            float rMean = 0; int rn = 0;
            for (int i = 0; i < v.Length; i++)
            {
                float w = W(i); if (w < 0.02f || v[i].x * sx < 0.1f) continue; float x = v[i].x * sx, t = (x - xe) / (xw - xe); if (t < -0.14f || t > 1f) continue;
                var c = Mid(x); if (float.IsNaN(c.x)) continue; var r = new Vector2(v[i].y - c.x, v[i].z - c.y); float rl = r.magnitude; if (rl < 1e-5f) continue; var rh = r / rl;
                float belly = G(t - 0.24f, 0.22f), br = G(t - 0.12f, 0.20f) * Mathf.Pow(Mathf.Max(0f, Vector2.Dot(rh, thumb)), 2f), fl = belly * Mathf.Pow(Mathf.Max(0f, -rh.x), 2f);
                float k = 0.030f * belly + 0.045f * br + 0.028f * fl - 0.055f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 0.84f, t));
                k *= w * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.14f, -0.02f, t)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.90f, t));
                if (Mathf.Abs(k) < 1e-4f) continue;
                var p = v[i]; p.y += r.x * k; p.z += r.y * k; float d = rl * k; outMost = Mathf.Max(outMost, d); inMost = Mathf.Min(inMost, d); v[i] = p; moved++; rMean += rl; rn++;
            }
            said += $" {side}: elbow {xe * 100:F1} cm, wrist {xw * 100:F1} cm out, mean radius {(rn > 0 ? rMean / rn * 1000 : 0):F0} mm;";
        }
        m.vertices = v; m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        string note = $"forearms shaped: {moved} points, out by up to {outMost * 1000:F1} mm below the elbow, in by up to {-inMost * 1000:F1} mm above the wrist";
        System.IO.File.WriteAllText(MarkF, note + System.Environment.NewLine); AssetDatabase.Refresh(); Debug.Log("[hero fit] " + note + ";" + said);
    }
    const string MarkE = "Assets/Editor/HeroFit.elbows.txt";
    /// <summary>The turn of his elbow made even (owner, 7 Dec 2026: "the dark patch at the elbow"). The model's sleeve is
    /// drawn in at the elbow, where a band of its kit sat, and swells at once below it - a step of 6 to 7 mm in a
    /// centimetre. On the bare forearm of the rolled sleeves the hollow over that step filled with the game's contact
    /// shade: a dark crumpled patch that is in no texture. From 9 cm above the elbow to 14 cm below it each point's
    /// distance from the arm's bone is brought towards the run of the arm as a whole (the profile along it, eased over
    /// 4 cm): the hollow filled, the swell taken down, nothing at either end. Positions only. Once.</summary>
    public static void Elbows()
    {
        if (System.IO.File.Exists(MarkE)) { Debug.Log("[hero fit] elbows: already evened (" + System.IO.File.ReadAllText(MarkE).Trim() + ") - nothing done"); return; }
        var idx = Bones(out _); var m = AssetDatabase.LoadAssetAtPath<Mesh>(Coarse); if (!m) { Debug.LogError("[hero fit] no coarse mesh"); return; }
        var v = m.vertices; var bw = m.boneWeights; var bp = m.bindposes; Vector3 J(string n) => bp[idx[n]].inverse.MultiplyPoint(Vector3.zero);
        int moved = 0; float outMost = 0, inMost = 0; string said = "";
        // (only the points a triangle stands on are measured: the mesh keeps points of pieces that were cut away, under
        // and over the sleeve, and with them in the count the hollow at the front of the elbow was not seen at all)
        var used = new bool[v.Length]; for (int sub = 0; sub < m.subMeshCount; sub++) foreach (int i in m.GetTriangles(sub)) used[i] = true;
        int loose = 0; foreach (bool u in used) if (!u) loose++;
        foreach (var side in new[] { "Left", "Right" })
        {
            int bA = idx[side + "Arm"], bF = idx[side + "ForeArm"]; Vector3 sh = J(side + "Arm"), el = J(side + "ForeArm"), wr = J(side + "Hand"); float sx = Mathf.Sign(sh.x), xe = Mathf.Abs(el.x);
            float W(int i) { var w = bw[i]; float t = 0; if (w.boneIndex0 == bA || w.boneIndex0 == bF) t += w.weight0; if (w.boneIndex1 == bA || w.boneIndex1 == bF) t += w.weight1; if (w.boneIndex2 == bA || w.boneIndex2 == bF) t += w.weight2; if (w.boneIndex3 == bA || w.boneIndex3 == bF) t += w.weight3; return t; }
            // (the middle of each centimetre of the arm, from its own outline - measured from the bone, which does not lie in the middle of the sleeve, the left arm came out skewed)
            const int NS = 90; var cn = new int[NS]; var lo = new Vector2[NS]; var hi = new Vector2[NS];
            for (int k = 0; k < NS; k++) { lo[k] = new Vector2(9, 9); hi[k] = new Vector2(-9, -9); }
            for (int i = 0; i < v.Length; i++) { if (!used[i] || v[i].x * sx < 0.1f || W(i) < 0.6f) continue; int k = Mathf.Clamp((int)(v[i].x * sx * 100f), 0, NS - 1); lo[k] = Vector2.Min(lo[k], new Vector2(v[i].y, v[i].z)); hi[k] = Vector2.Max(hi[k], new Vector2(v[i].y, v[i].z)); cn[k]++; }
            Vector2 Axis(float x) { float f = x * 100f - 0.5f; Vector2 c = Vector2.zero; float tw = 0; for (int k = 0; k < NS; k++) { if (cn[k] <= 8) continue; float g = Mathf.Exp(-Mathf.Pow((k - f) / 6f, 2)); c += g * (lo[k] + hi[k]) * 0.5f; tw += g; } return tw > 0 ? c / tw : new Vector2(el.y, el.z); }
            // (round the arm in twelve directions, not one mean: the hollow was on the front of the elbow only - 12 mm deep
            // over 3 cm - and a mean round the arm did not see it)
            float x0 = xe - 0.13f, x1 = xe + 0.18f; const float Step = 0.005f; const int NA = 12; int n = Mathf.CeilToInt((x1 - x0) / Step) + 1;
            var sum = new float[n, NA]; var cnt = new float[n, NA];
            float Ang(Vector2 rv) { float a = Mathf.Atan2(rv.y, rv.x) / (2f * Mathf.PI) * NA; return a < 0 ? a + NA : a; }
            float Wrap(float d) { d = Mathf.Abs(d); return d > NA * 0.5f ? NA - d : d; }
            for (int i = 0; i < v.Length; i++)
            {
                if (!used[i] || W(i) < 0.6f) continue; float x = v[i].x * sx; if (x < x0 - 0.02f || x > x1 + 0.02f) continue; var rv = new Vector2(v[i].y, v[i].z) - Axis(x); float r = rv.magnitude, an = Ang(rv);
                for (int k = 0; k < n; k++) { float g = Mathf.Exp(-Mathf.Pow((x - (x0 + k * Step)) / 0.012f, 2)); if (g < 1e-3f) continue; for (int j = 0; j < NA; j++) { float h = g * Mathf.Exp(-Mathf.Pow(Wrap(an - j) / 1.1f, 2)); sum[k, j] += h * r; cnt[k, j] += h; } }
            }
            var R = new float[n, NA]; for (int k = 0; k < n; k++) for (int j = 0; j < NA; j++) R[k, j] = cnt[k, j] > 1e-4f ? sum[k, j] / cnt[k, j] : 0f;
            var T = new float[n, NA]; for (int j = 0; j < NA; j++) for (int k = 0; k < n; k++) { float s2 = 0, c2 = 0; for (int q = 0; q < n; q++) { if (R[q, j] <= 0) continue; float g = Mathf.Exp(-Mathf.Pow((q - k) * Step / 0.055f, 2)); s2 += g * R[q, j]; c2 += g; } T[k, j] = c2 > 0 ? s2 / c2 : R[k, j]; }
            float At(float[,] a, float x, float an) { float f = Mathf.Clamp((x - x0) / Step, 0, n - 1.001f); int k = (int)f; int j0 = (int)an % NA, j1 = (j0 + 1) % NA; float u = an - (int)an; return Mathf.Lerp(Mathf.Lerp(a[k, j0], a[k, j1], u), Mathf.Lerp(a[k + 1, j0], a[k + 1, j1], u), f - k); }
            float Mean(float[,] a, float x) { float t = 0; for (int j = 0; j < NA; j++) t += At(a, x, j); return t / NA; }
            for (int i = 0; i < v.Length; i++)
            {
                float w = W(i); if (w < 0.02f) continue; float x = v[i].x * sx; if (x < xe - 0.09f || x > xe + 0.14f) continue;
                var c = Axis(x); var rv = new Vector2(v[i].y, v[i].z) - c; float an = Ang(rv);
                float r0 = At(R, x, an), t0 = At(T, x, an); if (r0 < 0.01f) continue;
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(xe - 0.09f, xe - 0.05f, x)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(xe + 0.14f, xe + 0.09f, x)) * w;
                float k = Mathf.Clamp(t0 / r0 - 1f, -0.25f, 0.25f) * blend; if (Mathf.Abs(k) < 1e-4f) continue;
                float d = rv.magnitude * k; var p = v[i]; p.y += rv.x * k; p.z += rv.y * k; v[i] = p;
                outMost = Mathf.Max(outMost, d); inMost = Mathf.Min(inMost, d); moved++;
            }
            // the light on it: the points kept the normals of the hollow they stood in, and the evened elbow was still lit as
            // a fold. Normals from the triangles as they lie now, one for the points that stand at one place (the sleeve's
            // pieces meet round the elbow), eased in over the same stretch as the move.
            {
                var nr = m.normals; var acc = new Dictionary<Vector3Int, Vector3>(); float agree = 0;
                bool In(int i, float pad) { float x = v[i].x * sx; return x > xe - 0.09f - pad && x < xe + 0.14f + pad; }
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    var tri = m.GetTriangles(sub);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        int a = tri[t], b = tri[t + 1], c = tri[t + 2]; if (!In(a, 0.03f) && !In(b, 0.03f) && !In(c, 0.03f)) continue;
                        var fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]); agree += Vector3.Dot(fn, nr[a]);
                        foreach (int i in new[] { a, b, c }) { var key = Vector3Int.RoundToInt(v[i] * 20000f); acc.TryGetValue(key, out var s0); acc[key] = s0 + fn; }
                    }
                }
                float sgn = agree < 0 ? -1f : 1f;
                for (int i = 0; i < v.Length; i++)
                {
                    if (!used[i] || W(i) < 0.02f || !In(i, 0f)) continue; if (!acc.TryGetValue(Vector3Int.RoundToInt(v[i] * 20000f), out var f) || f.sqrMagnitude < 1e-16f) continue;
                    f = f.normalized * sgn; if (Vector3.Dot(f, nr[i]) < 0.2f) continue; float x = v[i].x * sx;
                    float tt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(xe - 0.09f, xe - 0.05f, x)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(xe + 0.14f, xe + 0.09f, x));
                    nr[i] = Vector3.Slerp(nr[i], f, tt).normalized;
                }
                m.vertices = v; m.normals = nr;
            }
            said += $" {side}: from the middle {Mean(R, xe - 0.03f) * 1000:F0} mm above the elbow, {Mean(R, xe) * 1000:F0} at it, {Mean(R, xe + 0.05f) * 1000:F0} below -> {Mean(T, xe - 0.03f) * 1000:F0}, {Mean(T, xe) * 1000:F0}, {Mean(T, xe + 0.05f) * 1000:F0};";
        }
        m.vertices = v; m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        string note = $"elbows evened ({loose} loose points left out of the measure): {moved} points, out by up to {outMost * 1000:F1} mm, in by up to {-inMost * 1000:F1} mm";
        System.IO.File.WriteAllText(MarkE, note + System.Environment.NewLine); AssetDatabase.Refresh(); Debug.Log("[hero fit] " + note + ";" + said);
    }
    const string MarkP = "Assets/Editor/HeroFit.pelvis.txt";
    /// <summary>The front of his trousers lies flat (owner, Dec 2026: "the bulge at the front of the pelvis, at once"). The body
    /// under the cloth was modelled bare: a mound stood 8-16 mm proud of the thighs between the legs, with a fold under it
    /// and a crease to each side. The front of the trousers is taken as a height over (across, up) and eased toward its own
    /// wide mean - in fully where it stands proud, out by half where it is creased - from the top of the legs to under the
    /// shirt's edge; then the normals there are taken again from the triangles. Points only move front to back: no point,
    /// triangle, weight or UV is added or taken away. Once: a note beside this file says it was done.</summary>
    public static void Pelvis()
    {
        if (System.IO.File.Exists(MarkP)) { Debug.Log("[hero fit] pelvis: already flattened (" + System.IO.File.ReadAllText(MarkP).Trim() + ") - nothing done"); return; }
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(Coarse); if (!m) { Debug.LogError("[hero fit] no coarse mesh"); return; }
        var v = m.vertices; var nr = m.normals;
        var used = new bool[v.Length]; for (int sub = 0; sub < m.subMeshCount; sub++) foreach (int i in m.GetTriangles(sub)) used[i] = true;
        var F = new List<int>(); for (int i = 0; i < v.Length; i++) if (used[i] && Mathf.Abs(v[i].x) < 0.24f && v[i].y > 0.63f && v[i].y < 1.08f && nr[i].z > 0.05f) F.Add(i);          // (down onto the tops of the thighs: the creases that run out from between his legs drew a pouch there)
        float Win(Vector3 q) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.20f, 0.13f, Mathf.Abs(q.x))) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.70f, 0.75f, q.y)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.99f, 0.93f, q.y));
        string Proud() { float mid = -9, side = -9; foreach (int i in F) { if (v[i].y < 0.83f || v[i].y > 0.90f) continue; float ax = Mathf.Abs(v[i].x); if (ax < 0.025f) mid = Mathf.Max(mid, v[i].z); else if (ax > 0.07f && ax < 0.11f) side = Mathf.Max(side, v[i].z); } return $"{(mid - side) * 1000:F1} mm"; }
        string before = Proud(); int moved = 0; float inMost = 0, outMost = 0; var z0 = new float[v.Length]; foreach (int i in F) z0[i] = v[i].z;
        for (int it = 0; it < 4; it++)          // (twice, and the creases filled by half, left the folds to either side: the screen's contact shade still drew them dark)
        {
            var nz = new float[F.Count];
            for (int a = 0; a < F.Count; a++)
            {
                var q = v[F[a]]; float w = Win(q); nz[a] = q.z; if (w < 1e-3f) continue; float sum = 0, cnt = 0;
                foreach (int j in F) { var r = v[j]; if (Mathf.Abs(r.z - q.z) > 0.03f) continue; float dx = (r.x - q.x) / 0.06f, dy = (r.y - q.y) / 0.06f; float g = Mathf.Exp(-(dx * dx + dy * dy)); sum += g * r.z; cnt += g; }
                float d = sum / cnt - q.z; nz[a] = Mathf.Max(q.z + w * (d < 0 ? 0.7f * d : 0.85f * d), z0[F[a]] - 0.013f);          // (not past the thighs: with no limit the middle went 10 mm hollow)
            }
            for (int a = 0; a < F.Count; a++) v[F[a]].z = nz[a];
        }
        // the cloth bridges from leg to leg: under the front of the trousers the body dives back 70 mm between the thighs
        // (a dark pit in the picture). What lies behind the thighs' own front there is brought up to just behind it, its
        // depth kept in order but pressed to a fifth.
        int bridged = 0;
        {
            const int NB = 16; var lvl = new float[NB]; for (int k = 0; k < NB; k++) lvl[k] = -9f;          // the thighs' front, each centimetre from 0.69 up
            foreach (int i in F) { float ax = Mathf.Abs(v[i].x); if (ax < 0.05f || ax > 0.11f) continue; int k = Mathf.FloorToInt((v[i].y - 0.69f) * 100f); if (k < 0 || k >= NB) continue; lvl[k] = Mathf.Max(lvl[k], v[i].z); }
            for (int k = 1; k < NB; k++) if (lvl[k] < -1f) lvl[k] = lvl[k - 1];
            for (int i = 0; i < v.Length; i++)
            {
                var q = v[i]; float ax = Mathf.Abs(q.x); if (!used[i] || ax > 0.05f || q.y < 0.70f || q.y > 0.835f) continue;
                float f = (q.y - 0.69f) * 100f - 0.5f; int k = Mathf.Clamp(Mathf.FloorToInt(f), 0, NB - 2); float top = Mathf.Lerp(lvl[k], lvl[k + 1], Mathf.Clamp01(f - k)) - 0.007f; if (top < -1f) continue;
                float depth = top - q.z; if (depth <= 0f || depth > 0.085f) continue;
                float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.025f, ax)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.70f, 0.74f, q.y)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.835f, 0.815f, q.y));
                q.z = Mathf.Lerp(q.z, top - 0.2f * depth, w); v[i] = q; bridged++;
            }
        }
        foreach (int i in F) { float d = v[i].z - z0[i]; if (Mathf.Abs(d) < 1e-5f) continue; moved++; inMost = Mathf.Min(inMost, d); outMost = Mathf.Max(outMost, d); }
        // the light on it, as at the elbow: normals from the triangles as they lie now, one for the points that stand at one place
        {
            var acc = new Dictionary<Vector3Int, Vector3>(); float agree = 0;
            bool In(int i) => Mathf.Abs(v[i].x) < 0.23f && v[i].y > 0.66f && v[i].y < 1.03f && v[i].z > 0f;
            for (int sub = 0; sub < m.subMeshCount; sub++)
            {
                var tri = m.GetTriangles(sub);
                for (int t = 0; t < tri.Length; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2]; if (!In(a) && !In(b) && !In(c)) continue;
                    var fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]); agree += Vector3.Dot(fn, nr[a]);
                    foreach (int i in new[] { a, b, c }) { var key = Vector3Int.RoundToInt(v[i] * 20000f); acc.TryGetValue(key, out var s0); acc[key] = s0 + fn; }
                }
            }
            float sgn = agree < 0 ? -1f : 1f;
            foreach (int i in F)
            {
                float w = Win(v[i]); if (w < 1e-3f) continue; if (!acc.TryGetValue(Vector3Int.RoundToInt(v[i] * 20000f), out var f) || f.sqrMagnitude < 1e-16f) continue;
                f = f.normalized * sgn; if (Vector3.Dot(f, nr[i]) < 0.2f) continue; nr[i] = Vector3.Slerp(nr[i], f, w).normalized;
            }
        }
        m.vertices = v; m.normals = nr; m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        string note = $"pelvis flattened ({bridged} points bridged between the legs): {moved} points, in by up to {-inMost * 1000:F1} mm, out by up to {outMost * 1000:F1} mm; the middle stood {before} proud of the thighs, now {Proud()}";
        System.IO.File.WriteAllText(MarkP, note + System.Environment.NewLine); AssetDatabase.Refresh(); Debug.Log("[hero fit] " + note);
    }
    const string MarkI = "Assets/Editor/HeroFit.inseam.txt";
    /// <summary>Where the trouser legs meet (owner, Dec 2026: "the shade between the legs"). The body was modelled bare: his
    /// thighs stand 16 mm apart from the very top, and the dark behind him showed through as a black wedge under the
    /// front of the trousers. Cloth hangs lower than the body it covers: the inner faces of the thighs are brought
    /// together for the first hand's breadth under the top (to 3 mm apart, easing back to their own shape by 9 cm lower).
    /// Points move sideways only; no point, triangle, weight or UV is added or taken away. Once.</summary>
    public static void Inseam()
    {
        if (System.IO.File.Exists(MarkI)) { Debug.Log("[hero fit] inseam: already closed (" + System.IO.File.ReadAllText(MarkI).Trim() + ") - nothing done"); return; }
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(Coarse); if (!m) { Debug.LogError("[hero fit] no coarse mesh"); return; }
        var v = m.vertices; var nr = m.normals; int moved = 0; float most = 0;
        var used = new bool[v.Length]; for (int sub = 0; sub < m.subMeshCount; sub++) foreach (int i in m.GetTriangles(sub)) used[i] = true;
        for (int i = 0; i < v.Length; i++)
        {
            var q = v[i]; float ax = Mathf.Abs(q.x); if (!used[i] || ax < 0.0015f || ax > 0.045f || q.y < 0.69f || q.y > 0.815f) continue;
            if (nr[i].x * q.x > 0.1f) continue;                                                  // (the inner faces only: those that look across at the other leg)
            float f = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.69f, 0.75f, q.y)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.045f, 0.022f, ax));
            float to = Mathf.Min(ax, 0.0015f + 0.25f * (ax - 0.0015f)); float d = (to - ax) * f; if (d > -1e-5f) continue;
            q.x += Mathf.Sign(q.x) * d; v[i] = q; moved++; most = Mathf.Min(most, d);
        }
        m.vertices = v; m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        string note = $"inseam closed: {moved} points on the inner faces of his thighs, toward the middle by up to {-most * 1000:F1} mm";
        System.IO.File.WriteAllText(MarkI, note + System.Environment.NewLine); AssetDatabase.Refresh(); Debug.Log("[hero fit] " + note);
    }
    public static void InseamResculpt() { Pelvis(); Inseam(); Resculpt(); }
    /// <summary>How far his right thigh stands from its bone where the knife's two straps go round it (BodyGear.StrapDown), in
    /// eight directions - the straps are rings about that bone, and must clear the cloth.</summary>
    public static void ThighMeasure()
    {
        var idx = Bones(out _); var m = AssetDatabase.LoadAssetAtPath<Mesh>(Body); var v = m.vertices; var bw = m.boneWeights; var bp = m.bindposes;
        var used = new bool[v.Length]; for (int sub = 0; sub < m.subMeshCount; sub++) foreach (int i in m.GetTriangles(sub)) used[i] = true;
        int bT = idx["RightUpLeg"]; Vector3 hip = bp[bT].inverse.MultiplyPoint(Vector3.zero), knee = bp[idx["RightLeg"]].inverse.MultiplyPoint(Vector3.zero), down = (knee - hip).normalized;
        var F = Vector3.forward; var R = hip.x < 0 ? Vector3.left : Vector3.right; var o = (R * 0.62f + F * 0.78f); o = (o - down * Vector3.Dot(o, down)).normalized; var side = Vector3.Cross(down, o);
        var sb = new System.Text.StringBuilder($"hip {hip} knee {knee};");
        foreach (float d in new[] { 0.125f, 0.245f })
        {
            var r = new float[8]; float most = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (!used[i]) continue; var w = bw[i]; float wt = (w.boneIndex0 == bT ? w.weight0 : 0) + (w.boneIndex1 == bT ? w.weight1 : 0) + (w.boneIndex2 == bT ? w.weight2 : 0) + (w.boneIndex3 == bT ? w.weight3 : 0); if (wt < 0.3f) continue;
                var q = v[i] - hip; float along = Vector3.Dot(q, down); if (Mathf.Abs(along - d) > 0.016f) continue; var rad = q - down * along;
                float a = Mathf.Atan2(Vector3.Dot(rad, side), Vector3.Dot(rad, o)); int k = ((Mathf.RoundToInt(a / (Mathf.PI / 4f)) % 8) + 8) % 8; r[k] = Mathf.Max(r[k], rad.magnitude); most = Mathf.Max(most, rad.magnitude);
            }
            sb.Append($" at {d * 100:F1} cm down: most {most * 1000:F0} mm; round from 'out' by 45 deg:"); foreach (float x in r) sb.Append($" {x * 1000:F0}");
            sb.Append(";");
        }
        Debug.Log("[hero fit] thigh under the straps: " + sb);
    }
    public static void PelvisResculpt() { Pelvis(); Resculpt(); }
    public static void ElbowsResculpt() { Forearms(); Elbows(); Resculpt(); }
    public static void ForearmsResculpt() { Forearms(); Resculpt(); }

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
