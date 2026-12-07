using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The shirt's collar (owner, Dec 2026: "keep to the uniform's design and its collar"). His sheets show a shirt collar
// turned down and open at the throat; the soldier model has a tube closed up to the jaw. The tube stays as the collar's
// stand (and is painted as his throat in the opening - Tools/hero_uniform.py, same line); this builds the two
// turned-down leaves as a mesh of their own, laid on the body's own surface round the neck in the bind pose:
//   - the fold runs along the top of the stand round the back and sides and falls, 50 degrees either side of the
//     middle, to the top button at the pit of the throat; each leaf ends in a point over the carrier's strap;
//   - every point takes the bones and weights of the body's nearest point, and the mesh the body's bind poses, so it
//     is skinned by the same skeleton and bends with the neck and chest as the stand does;
//   - it is drawn from a clean patch of the cloth sheet (the thigh), so it wears whatever outfit the body wears.
// The body's mesh is only read. SoldierUniform puts the collar on the player (a renderer beside the body's).
//   Unity -batchmode -executeMethod HeroCollar.Build
public static class HeroCollar
{
    const string Body = "Assets/Benghazi/Characters/Player/PlayerBody.asset", Out = "Assets/Benghazi/Resources/Uniform/PlayerCollar.asset";
    const float VHalf = 50f, VLow = 1.468f, VTop = 1.553f;          // as NECK / V_* in Tools/hero_uniform.py
    const float U0 = 0.337f, V0 = 0.497f, PerMetre = 0.5f;           // the clean patch of the cloth sheet, and its scale

    public static void Build()
    {
        var body = AssetDatabase.LoadAssetAtPath<Mesh>(Body); if (!body) { Debug.LogError("[hero collar] no body"); return; }
        var v = body.vertices; var bw = body.boneWeights;
        // the neck's middle: the stand just under its top
        float x0 = 9, x1 = -9, z0 = 9, z1 = -9;
        for (int i = 0; i < v.Length; i++) if (v[i].y > 1.536f && v[i].y < 1.545f && Mathf.Abs(v[i].x) < 0.085f && Mathf.Abs(v[i].z - 0.02f) < 0.085f) { x0 = Mathf.Min(x0, v[i].x); x1 = Mathf.Max(x1, v[i].x); z0 = Mathf.Min(z0, v[i].z); z1 = Mathf.Max(z1, v[i].z); }
        var c = new Vector2((x0 + x1) / 2f, (z0 + z1) / 2f);
        var near = new List<int>();
        for (int i = 0; i < v.Length; i++) if (v[i].y > 1.36f && v[i].y < 1.545f && new Vector2(v[i].x - c.x, v[i].z - c.y).magnitude < 0.22f) near.Add(i);
        // the body's surface: how far out it stands in a direction (degrees from straight ahead, + to +x) at a height
        float Surface(float deg, float y, float fallback, float reach = 0.16f)
        {
            float best = -1f;
            foreach (int i in near)
            {
                if (Mathf.Abs(v[i].y - y) > 0.012f) continue; var d = new Vector2(v[i].x - c.x, v[i].z - c.y); float r = d.magnitude; if (r > reach || r < 0.03f) continue;
                if (Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, deg)) < 6f) best = Mathf.Max(best, r);
            }
            return best < 0 ? fallback : best;
        }
        float Fold(float a) { float t = Mathf.Clamp01(a / VHalf); return VLow + (VTop - VLow) * (t * t * (3 - 2 * t)); }
        float Width(float a) => a < 26f ? Mathf.Lerp(0.030f, 0.072f, (a - 12f) / 14f) : a < 50f ? Mathf.Lerp(0.072f, 0.046f, (a - 26f) / 24f) : 0.046f;
        float[] cols = { 12, 15, 18, 22, 26, 31, 37, 44, 52, 61, 71, 82, 94, 107, 121, 135, 150, 165, 180 };
        const int Rows = 5;
        var pos = new List<Vector3>(); var uv = new List<Vector2>(); var wts = new List<BoneWeight>(); var tris = new List<int>();
        string say = "";
        // Where each row of the leaf stands, column by column: on the body's surface there (the stand, the shoulders, the
        // carrier's straps), then evened out along the collar - a pressed leaf lies in one sweep over what is under it, it
        // does not follow every strap edge (the first build did, and its edge was a row of waves and tabs).
        int nc = cols.Length * 2 - 1;          // right side from the front round the back to the left side's front
        float Ang(int j) => j < cols.Length ? cols[j] : -cols[nc - 1 - j];
        var Y = new float[nc, Rows]; var Rr = new float[nc, Rows];
        for (int j = 0; j < nc; j++)
        {
            float deg = Ang(j), a = Mathf.Abs(deg), f = Fold(a), w = Width(a);
            Y[j, 0] = f - 0.004f; Y[j, 1] = f + 0.004f; Y[j, 2] = f - w * 0.30f; Y[j, 3] = f - w * 0.65f; Y[j, 4] = f - w;
            Rr[j, 0] = Surface(deg, f - 0.006f, 0.066f, 0.082f) + 0.003f;          // (the stand itself: not the carrier's edge beside it)
            for (int r = 2; r < Rows; r++) Rr[j, r] = Surface(deg, Y[j, r], 0.07f) + 0.007f;
        }
        for (int r = 0; r < Rows; r++)
        {
            if (r == 1) continue;
            var t = new float[nc];
            for (int pass = 0; pass < (r == 0 ? 1 : 3); pass++)
            {
                for (int j = 0; j < nc; j++) { float lo = Rr[Mathf.Max(j - 1, 0), r], hi = Rr[Mathf.Min(j + 1, nc - 1), r]; t[j] = Mathf.Max(Rr[j, r], (lo + 2 * Rr[j, r] + hi) / 4f); if (pass > 0) t[j] = (lo + 2 * Rr[j, r] + hi) / 4f; }
                for (int j = 0; j < nc; j++) Rr[j, r] = t[j];
            }
        }
        for (int j = 0; j < nc; j++) { Rr[j, 1] = Rr[j, 0] + 0.007f; for (int r = 2; r < Rows; r++) Rr[j, r] = Mathf.Clamp(Rr[j, r], Rr[j, r - 1] + 0.005f, Rr[j, 0] + 0.014f + 0.05f * (r - 1) / (Rows - 2f)); }
        {
            float run = 0f; Vector3 last = Vector3.zero;
            for (int j = 0; j < nc; j++)
            {
                float deg = Ang(j); var dir = new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0, Mathf.Cos(deg * Mathf.Deg2Rad));
                float down = 0f; Vector3 above = Vector3.zero;
                for (int r = 0; r < Rows; r++)
                {
                    var p = new Vector3(c.x, 0, c.y) + dir * Rr[j, r] + Vector3.up * Y[j, r];
                    if (r == 0) { if (j > 0) run += (p - last).magnitude; last = p; } else down += (p - above).magnitude;
                    above = p; pos.Add(p); uv.Add(new Vector2(U0 + Mathf.PingPong(run, 0.22f) * PerMetre, V0 + down * PerMetre));
                    int bestI = near[0]; float bd = 1e9f; foreach (int i in near) { float d = (v[i] - p).sqrMagnitude; if (d < bd) { bd = d; bestI = i; } }
                    wts.Add(bw[bestI]);
                }
                if (j == 0 || j == 4 || j == 9 || j == cols.Length - 1) say += $" {deg:F0} deg: fold {Y[j, 0]:F3} m at {Rr[j, 0] * 100:F1} cm, edge {Y[j, Rows - 1]:F3} m at {Rr[j, Rows - 1] * 100:F1} cm;";
                if (j > 0) for (int r = 0; r < Rows - 1; r++) { int a0 = (j - 1) * Rows + r, b0 = j * Rows + r; tris.AddRange(new[] { a0, a0 + 1, b0, b0, a0 + 1, b0 + 1 }); }
            }
        }
        // both faces: the under-side is seen at the points and from behind his shoulder
        int n = pos.Count, nt = tris.Count;
        for (int i = 0; i < n; i++) { pos.Add(pos[i]); uv.Add(uv[i]); wts.Add(wts[i]); }
        for (int i = 0; i < nt; i += 3) { tris.Add(tris[i] + n); tris.Add(tris[i + 2] + n); tris.Add(tris[i + 1] + n); }
        var m = new Mesh { name = "PlayerCollar" };
        m.SetVertices(pos); m.SetUVs(0, uv); m.SetTriangles(tris, 0); m.boneWeights = wts.ToArray(); m.bindposes = body.bindposes;
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        // the outer face must look out and up: if the winding came out the other way round, turn every triangle
        var nr = m.normals; float outw = 0; for (int i = 0; i < n; i++) { var d = new Vector3(pos[i].x - c.x, 0.5f, pos[i].z - c.y).normalized; outw += Vector3.Dot(nr[i], d); }
        AssetDatabase.DeleteAsset(Out); AssetDatabase.CreateAsset(m, Out); AssetDatabase.SaveAssets();
        Debug.Log($"[hero collar] {Out}: {pos.Count} points, {tris.Count / 3} triangles, {body.bindposes.Length} bind poses as the body's; neck's middle ({c.x:F3}, {c.y:F3}), stand {(x1 - x0) * 100:F1} cm across, {(z1 - z0) * 100:F1} cm deep; outer face out {outw / n:F2};{say}");
    }
}
