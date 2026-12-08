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
//   - it is drawn from a patch of the cloth sheet of its own (see U0), so it wears whatever outfit the body wears.
// The body's mesh is only read. SoldierUniform puts the collar on the player (a renderer beside the body's).
//   Unity -batchmode -executeMethod HeroCollar.Build
public static class HeroCollar
{
    const string Body = "Assets/Benghazi/Characters/Player/PlayerBody.asset", Out = "Assets/Benghazi/Resources/Uniform/PlayerCollar.asset";
    const float VHalf = 50f, VLow = 1.468f, VTop = 1.553f;          // as NECK / V_* in Tools/hero_uniform.py
    const float Hem = 0.985f;          // as HEM in Tools/hero_uniform.py
    // the collar's own patch of the cloth sheet, and its scale (owner, Dec 2026: "the collar as in my picture" - it was drawn
    // from the thigh at 0.337 0.497, and carried the thigh's khaki blot and creases onto a pressed collar). An empty corner
    // of the sheet: Tools/hero_uniform.py paints the shirt's print there, flat, and Tools/uniform_clean.py copies the
    // thigh's cloth into it for the outfits it makes.
    public const float U0 = 0.752f, V0 = 0.006f, PerMetre = 0.4f;

    // the point of a triangle nearest to p, and its weights on the three corners
    static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 w)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) { w = new Vector3(1, 0, 0); return a; }
        var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) { w = new Vector3(0, 1, 0); return b; }
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) { float t = d1 / (d1 - d3); w = new Vector3(1 - t, t, 0); return a + ab * t; }
        var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) { w = new Vector3(0, 0, 1); return c; }
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) { float t = d2 / (d2 - d6); w = new Vector3(1 - t, 0, t); return a + ac * t; }
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { float t = (d4 - d3) / ((d4 - d3) + (d5 - d6)); w = new Vector3(0, 1 - t, t); return b + (c - b) * t; }
        float den = 1f / (va + vb + vc), tv = vb * den, tw = vc * den; w = new Vector3(1 - tv - tw, tv, tw); return a + ab * tv + ac * tw;
    }

    /// <summary>The band sewn between the scan's neck and the collar's ring (owner, Dec 2026: "the collar's opening is dark").
    /// Its faces look down and in, so no lamp or sun lit them and his throat in the open collar was a dark patch. Their
    /// normals are turned out from the neck's own middle, as a throat's are. Normals only: no point, triangle, weight or UV.</summary>
    public static void Throat()
    {
        var body = AssetDatabase.LoadAssetAtPath<Mesh>(Body); if (!body) return;
        var v = body.vertices; var nr = body.normals; var head = body.GetTriangles(0);
        float x0 = 9, x1 = -9, z0 = 9, z1 = -9; var band = new HashSet<int>();
        for (int t = 0; t < head.Length; t += 3)
        {
            bool low = true; for (int k = 0; k < 3; k++) { var q = v[head[t + k]]; if (q.y > 1.575f || q.y < 1.44f || Mathf.Abs(q.x) > 0.1f || Mathf.Abs(q.z) > 0.12f) low = false; }
            if (!low) continue; for (int k = 0; k < 3; k++) { int i = head[t + k]; band.Add(i); x0 = Mathf.Min(x0, v[i].x); x1 = Mathf.Max(x1, v[i].x); z0 = Mathf.Min(z0, v[i].z); z1 = Mathf.Max(z1, v[i].z); }
        }
        var mid = new Vector2((x0 + x1) / 2f, (z0 + z1) / 2f); float was = 0, yLo = 9, yHi = -9; int turned = 0;
        foreach (int i in band)
        {
            var outw = new Vector3(v[i].x - mid.x, 0.12f, v[i].z - mid.y).normalized; was += Vector3.Dot(nr[i], outw); yLo = Mathf.Min(yLo, v[i].y); yHi = Mathf.Max(yHi, v[i].y);
            float keep = Mathf.InverseLerp(1.555f, 1.575f, v[i].y);          // (into the scan's own neck above it without a line)
            var n2 = Vector3.Slerp(outw, nr[i], keep).normalized; if (Vector3.Dot(n2, nr[i]) < 0.98f) turned++; nr[i] = n2;
        }
        body.normals = nr; EditorUtility.SetDirty(body); AssetDatabase.SaveAssets();
        Debug.Log($"[hero collar] throat: {band.Count} points of the head's mesh between {yLo:F3} and {yHi:F3} m, {turned} normals turned out (they looked {was / Mathf.Max(1, band.Count):F2} outward before)");
    }

    public static void Build()
    {
        var body = AssetDatabase.LoadAssetAtPath<Mesh>(Body); if (!body) { Debug.LogError("[hero collar] no body"); return; }
        var v = body.vertices; var bw = body.boneWeights;
        // (only what is drawn: the points of the kit taken off him are still in the mesh, in no triangle)
        var used = new bool[v.Length]; for (int sm = 0; sm < body.subMeshCount; sm++) foreach (int i in body.GetTriangles(sm)) used[i] = true;
        // the neck's middle: the stand just under its top
        float x0 = 9, x1 = -9, z0 = 9, z1 = -9;
        for (int i = 0; i < v.Length; i++) if (v[i].y > 1.536f && v[i].y < 1.545f && Mathf.Abs(v[i].x) < 0.085f && Mathf.Abs(v[i].z - 0.02f) < 0.085f) { x0 = Mathf.Min(x0, v[i].x); x1 = Mathf.Max(x1, v[i].x); z0 = Mathf.Min(z0, v[i].z); z1 = Mathf.Max(z1, v[i].z); }
        var c = new Vector2((x0 + x1) / 2f, (z0 + z1) / 2f);
        var near = new List<int>();
        for (int i = 0; i < v.Length; i++) if (used[i] && v[i].y > 1.36f && v[i].y < 1.545f && new Vector2(v[i].x - c.x, v[i].z - c.y).magnitude < 0.22f) near.Add(i);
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
        int collarPoints = pos.Count, hemEnd = 0; var weld = new List<(int from, int to)>(); var buttons = new List<(Vector3 at, List<int> from)>();
        // THE SHIRT'S LOWER EDGE (owner, Dec 2026: "no line where the shirt ends and the trousers begin"). The model's shirt
        // and trousers are one skin. The shirt's tail is laid over it: from under the carrier's lower edge down to Hem, a
        // hand above the hip joint, standing a little off the trousers and more so toward its edge, which hangs in the
        // soft folds an untucked shirt has. Skinned as the collar is, from the body's nearest points.
        {
            float[] hy = { 1.106f, 1.082f, 1.054f, 1.020f, Hem };          // (from just under the carrier's lower edge: it goes up under the carrier, not over it)
            float[] off = { 0.002f, 0.004f, 0.006f, 0.008f, 0.009f };          // (halved, 8 Dec 2026: beside his picture the tail stood out 2 cm at its edge, a stiff ring round him; his shirt hangs flat over the trousers)
            var waist = new List<int>(); float wx0 = 9, wx1 = -9, wz0 = 9, wz1 = -9;
            for (int i = 0; i < v.Length; i++) if (used[i] && v[i].y > Hem - 0.03f && v[i].y < 1.108f && Mathf.Abs(v[i].x) < 0.26f) { waist.Add(i); if (Mathf.Abs(v[i].y - 1.05f) < 0.02f) { wx0 = Mathf.Min(wx0, v[i].x); wx1 = Mathf.Max(wx1, v[i].x); wz0 = Mathf.Min(wz0, v[i].z); wz1 = Mathf.Max(wz1, v[i].z); } }
            var wc = new Vector2((wx0 + wx1) / 2f, (wz0 + wz1) / 2f);
            const int Seg = 48; int rows = hy.Length; var rad = new float[Seg, rows];
            for (int j = 0; j < Seg; j++)
            {
                float deg = j * 360f / Seg;
                for (int r = 0; r < rows; r++)
                {
                    float best = -1f;
                    foreach (int i in waist)
                    {
                        if (Mathf.Abs(v[i].y - hy[r]) > 0.018f) continue; var d = new Vector2(v[i].x - wc.x, v[i].z - wc.y);
                        if (Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, deg)) < 6f) best = Mathf.Max(best, d.magnitude);
                    }
                    rad[j, r] = best;
                }
            }
            for (int r = 0; r < rows; r++)
            {
                for (int j = 0; j < Seg; j++) if (rad[j, r] < 0) rad[j, r] = Mathf.Max(rad[(j + 1) % Seg, r], rad[(j + Seg - 1) % Seg, r], 0.15f);
                for (int pass = 0; pass < 2; pass++) { var t = new float[Seg]; for (int j = 0; j < Seg; j++) t[j] = (rad[(j + Seg - 1) % Seg, r] + 2 * rad[j, r] + rad[(j + 1) % Seg, r]) / 4f; for (int j = 0; j < Seg; j++) rad[j, r] = Mathf.Max(rad[j, r], t[j]); }
            }
            // Its print is the shirt's own: each point is drawn from the place on the body's sheet that lies under it (the
            // body's waist there is hidden by the tail, and painted in the shirt's print, so the pattern is the one the
            // camouflage has at that spot and runs on round him). A strip between two columns takes its place on the sheet
            // from one piece of the body's layout only, so no strip is stretched across a seam of it.
            var wt = new List<int>(); var cloth = body.GetTriangles(1);
            var isl = new int[v.Length]; for (int i = 0; i < isl.Length; i++) isl[i] = i;
            int Root(int a) { while (isl[a] != a) { isl[a] = isl[isl[a]]; a = isl[a]; } return a; }
            for (int t = 0; t < cloth.Length; t += 3)
            {
                float ty = (v[cloth[t]].y + v[cloth[t + 1]].y + v[cloth[t + 2]].y) / 3f; if (ty < Hem - 0.06f || ty > 1.16f || Mathf.Abs(v[cloth[t]].x) > 0.26f) continue;
                wt.Add(t); isl[Root(cloth[t])] = Root(cloth[t + 1]); isl[Root(cloth[t])] = Root(cloth[t + 2]);
            }
            var buv = body.uv;
            (Vector2 uv, int island, float dist) Under(Vector3 p, int only = -1)
            {
                float bd = 1e9f; Vector2 best = Vector2.zero; int bi = -1;
                foreach (int t in wt)
                {
                    int i0 = cloth[t], i1 = cloth[t + 1], i2 = cloth[t + 2]; if (only >= 0 && Root(i0) != only) continue;
                    var q = Closest(p, v[i0], v[i1], v[i2], out var w); float d = (q - p).sqrMagnitude;
                    if (d < bd) { bd = d; best = buv[i0] * w.x + buv[i1] * w.y + buv[i2] * w.z; bi = Root(i0); }
                }
                return (best, bi, Mathf.Sqrt(bd));
            }
            // the opening under the last button: the two front edges part toward the tail's edge
            float[] part = { 0f, 0f, 0f, 0f, 0f };          // (closed, 8 Dec 2026: beside his picture the 12 mm gap at the edge showed as a pale triangle under the last button - in the picture the two fronts meet to the hem)
            var P = new Vector3[Seg + 1, rows]; var P0 = new Vector3[Seg + 1, rows];
            for (int j = 0; j <= Seg; j++)
            {
                int jj = j % Seg; float deg = jj * 360f / Seg, th = deg * Mathf.Deg2Rad; var dir = new Vector3(Mathf.Sin(th), 0, Mathf.Cos(th)); float rPrev = 0f;
                for (int r = 0; r < rows; r++)
                {
                    float hang = r / (rows - 1f); hang *= hang;          // the folds open toward the edge
                    float wave = 0.004f * hang * (0.6f * Mathf.Sin(th * 7f + 1.3f) + 0.4f * Mathf.Sin(th * 13f + 0.4f));
                    float rr = Mathf.Max(rad[jj, r] + off[r] + wave, rPrev - 0.008f); rPrev = rr;          // (it does not tuck back in under itself; 8 mm a row, 8 Dec 2026: at 4 it went on flaring out where his belly falls back to the belt)
                    P0[j, r] = new Vector3(wc.x, 0, wc.y) + dir * rr + Vector3.up * (hy[r] + (r == rows - 1 ? 0.004f * Mathf.Sin(th * 5f) : 0f));
                    P[j, r] = P0[j, r] + Vector3.right * (j == 0 ? part[r] : j == Seg ? -part[r] : 0f) + Vector3.forward * (j == 0 || j == Seg ? part[r] * 0.35f : 0f);
                }
            }
            int seams = 0, lastIsland = -2;
            for (int j = 1; j <= Seg; j++)
            {
                int island = Under(P0[j, 2]).island; if (island != lastIsland && lastIsland != -2) seams++; lastIsland = island;
                int first = pos.Count;
                for (int k = 0; k < 2; k++)
                    for (int r = 0; r < rows; r++)
                    {
                        int col = j - 1 + k; var p = P[col, r]; pos.Add(p); uv.Add(Under(P0[col, r], island).uv);
                        int bestI = waist[0]; float bd = 1e9f; foreach (int i in waist) { float d = (v[i] - P0[col, r]).sqrMagnitude; if (d < bd) { bd = d; bestI = i; } }
                        wts.Add(bw[bestI]);
                    }
                for (int r = 0; r < rows - 1; r++) { int a0 = first + r, b0 = first + rows + r; tris.AddRange(new[] { a0, a0 + 1, b0, b0, a0 + 1, b0 + 1 }); }
            }
            // the front band the buttons sit on: a strip standing a little proud of the tail down the middle, to just above the opening
            {
                float[] py = { hy[0], hy[1], hy[2], 1.036f }; hemEnd = pos.Count; weld.Add((collarPoints, hemEnd)); int first = pos.Count; int island = Under(P0[0, 1]).island;
                for (int r = 0; r < py.Length; r++)
                {
                    float fr = r < 3 ? rad[0, r] + off[r] : Mathf.Lerp(rad[0, 2] + off[2], rad[0, 3] + off[3], (hy[2] - py[r]) / (hy[2] - hy[3]));
                    for (int k = -1; k <= 1; k += 2)
                    {
                        var p = new Vector3(wc.x + k * 0.016f, py[r], wc.y + fr + 0.007f); pos.Add(p); uv.Add(Under(p, island).uv);
                        int bestI = waist[0]; float bd = 1e9f; foreach (int i in waist) { float d = (v[i] - p).sqrMagnitude; if (d < bd) { bd = d; bestI = i; } }
                        wts.Add(bw[bestI]);
                    }
                    if (r > 0) { int a0 = first + (r - 1) * 2, b0 = first + r * 2; tris.AddRange(new[] { a0, b0, a0 + 1, a0 + 1, b0, b0 + 1 }); }
                }
                // its two edges turn back to the cloth, so the band reads as a band (a shaded edge either side)
                for (int k = 0; k < 2; k++)
                {
                    int w0 = pos.Count;
                    for (int r = 0; r < py.Length; r++)
                    {
                        int e = first + r * 2 + k; pos.Add(pos[e]); uv.Add(uv[e]); wts.Add(wts[e]);
                        pos.Add(pos[e] + new Vector3((k == 0 ? -1 : 1) * 0.007f, 0, -0.0065f)); uv.Add(uv[e]); wts.Add(wts[e]);
                        if (r > 0) { int a0 = w0 + (r - 1) * 2, b0 = w0 + r * 2; tris.AddRange(new[] { a0, b0, a0 + 1, a0 + 1, b0, b0 + 1 }); }
                    }
                }
                // the buttons: two on the tail (the last just above the opening), one at the top of the front where the collar closes
                foreach (float by in new[] { 1.090f, 1.050f })
                    buttons.Add((new Vector3(wc.x, by, wc.y + Mathf.Lerp(rad[0, 1] + off[1], rad[0, 2] + off[2], (hy[1] - by) / (hy[1] - hy[2])) + 0.0095f), waist));
                buttons.Add((new Vector3(c.x, VLow - 0.007f, c.y + Surface(0f, VLow - 0.007f, 0.066f, 0.082f) + 0.004f), near));
            }
            say += $" its print from the body's sheet under it ({seams} seams of the layout crossed, each in its own strip);";
            { var rows_ = new System.Text.StringBuilder(" rows (front/side/back cm, body then tail):"); for (int r = 0; r < rows; r++) rows_.Append($" {hy[r]:F3} m {rad[0, r] * 100:F1}/{rad[Seg / 4, r] * 100:F1}/{rad[Seg / 2, r] * 100:F1} -> {(P0[0, r] - new Vector3(wc.x, hy[r], wc.y)).magnitude * 100:F1}/{(P0[Seg / 4, r] - new Vector3(wc.x, hy[r], wc.y)).magnitude * 100:F1};"); say += rows_.ToString(); }
            say += $" the shirt's edge at {Hem:F3} m: {pos.Count - collarPoints} points, middle ({wc.x:F3}, {wc.y:F3}), waist {rad[0, 2] * 100:F1} cm front, {rad[Seg / 4, 2] * 100:F1} cm side, {rad[Seg / 2, 2] * 100:F1} cm back;";
            // THE TROUSERS' WAISTBAND (owner, Dec 2026: "a clear start of the trousers"): a band 4 cm deep round the top of the
            // trousers, standing 4 mm off them under the shirt's tail - seen in the opening under the last button, under the
            // tail's edge from below, and when the tail lifts as he bends. In the trousers' own print (the clean patch).
            {
                float[] by = { 1.030f, 1.026f, 0.992f, 0.988f }, bo = { 0.0005f, 0.0045f, 0.0045f, 0.0005f }; int first = pos.Count; float run = 0f; Vector3 last = Vector3.zero;
                for (int j = 0; j <= Seg; j++)
                {
                    int jj = j % Seg; float th = jj * Mathf.PI * 2f / Seg; var dir = new Vector3(Mathf.Sin(th), 0, Mathf.Cos(th));
                    for (int r = 0; r < by.Length; r++)
                    {
                        var p = new Vector3(wc.x, by[r], wc.y) + dir * (Mathf.Lerp(rad[jj, 3], rad[jj, 4], Mathf.InverseLerp(hy[3], hy[4], by[r])) + bo[r]);
                        if (r == 1) { if (j > 0) run += (p - last).magnitude; last = p; }
                        pos.Add(p); uv.Add(new Vector2(U0 + Mathf.PingPong(run, 0.22f) * PerMetre, V0 + (by[0] - by[r] + bo[r]) * PerMetre));
                        int bestI = waist[0]; float bd = 1e9f; foreach (int i in waist) { float d = (v[i] - p).sqrMagnitude; if (d < bd) { bd = d; bestI = i; } }
                        wts.Add(bw[bestI]);
                    }
                    if (j > 0) for (int r = 0; r < by.Length - 1; r++) { int a0 = first + (j - 1) * by.Length + r, b0 = first + j * by.Length + r; tris.AddRange(new[] { a0, a0 + 1, b0, b0, a0 + 1, b0 + 1 }); }
                }
                say += $" waistband {by[1]:F3}..{by[2]:F3} m;";
            }
        }
        // THE TROUSERS' ENDS (owner, Dec 2026: "the trousers cover the boot"). The model's trousers go into the boots. A cuff
        // is laid over each: from inside the trouser leg a hand under the knee pad, straight down over the boot's top to
        // the ankle. Its print is the trouser leg's own, from the body's sheet under it; it follows the shin.
        {
            var cloth = body.GetTriangles(1); var buv = body.uv; var onCloth = new bool[v.Length]; foreach (int i in cloth) onCloth[i] = true;
            float[] cy = { 0.275f, 0.235f, 0.195f, 0.165f, 0.140f }; const int CS = 24; int rows = cy.Length;
            // (to the boot's top and no lower: over the instep it stood out like a bell)
            for (int s = -1; s <= 1; s += 2)
            {
                var leg = new List<int>(); var shin = new List<int>(); float lx0 = 9, lx1 = -9, lz0 = 9, lz1 = -9;
                for (int i = 0; i < v.Length; i++)
                {
                    if (!used[i] || v[i].y < 0.09f || v[i].y > 0.31f || v[i].x * s < 0.02f || v[i].x * s > 0.30f) continue;
                    leg.Add(i); if (onCloth[i] && v[i].y > 0.17f) { shin.Add(i); if (Mathf.Abs(v[i].y - 0.21f) < 0.02f) { lx0 = Mathf.Min(lx0, v[i].x); lx1 = Mathf.Max(lx1, v[i].x); lz0 = Mathf.Min(lz0, v[i].z); lz1 = Mathf.Max(lz1, v[i].z); } }
                }
                if (shin.Count == 0) continue;
                var lc = new Vector2((lx0 + lx1) / 2f, (lz0 + lz1) / 2f); var rad = new float[CS, rows];
                for (int j = 0; j < CS; j++)
                    for (int r = 0; r < rows; r++)
                    {
                        float best = -1f, deg = j * 360f / CS;
                        foreach (int i in leg)
                        {
                            if (Mathf.Abs(v[i].y - cy[r]) > 0.02f) continue; var d = new Vector2(v[i].x - lc.x, v[i].z - lc.y);
                            if (Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, deg)) < 10f) best = Mathf.Max(best, d.magnitude);
                        }
                        rad[j, r] = best;
                    }
                for (int r = 0; r < rows; r++)
                {
                    for (int j = 0; j < CS; j++) if (rad[j, r] < 0) rad[j, r] = Mathf.Max(rad[(j + 1) % CS, r], rad[(j + CS - 1) % CS, r], 0.085f);
                    for (int j = 0; j < CS; j++) rad[j, r] = r == 0 ? rad[j, r] - 0.004f : r == 1 ? rad[j, r] + 0.003f : Mathf.Min(rad[j, r] + 0.006f, 0.106f);
                    var t = new float[CS]; for (int j = 0; j < CS; j++) t[j] = (rad[(j + CS - 1) % CS, r] + 2 * rad[j, r] + rad[(j + 1) % CS, r]) / 4f; for (int j = 0; j < CS; j++) rad[j, r] = t[j];
                }
                // its place on the sheet: the trouser leg's triangles under it, one piece of the layout to a strip
                var st = new List<int>(); var isl = new Dictionary<int, int>();
                int Root(int a) { while (isl.TryGetValue(a, out int b) && b != a) a = b; return a; }
                for (int t = 0; t < cloth.Length; t += 3)
                {
                    var q = (v[cloth[t]] + v[cloth[t + 1]] + v[cloth[t + 2]]) / 3f; if (q.y < 0.15f || q.y > 0.37f || q.x * s < 0.02f || q.x * s > 0.30f) continue;
                    st.Add(t); int r0 = Root(cloth[t]); isl[r0] = r0; isl[Root(cloth[t + 1])] = r0; isl[Root(cloth[t + 2])] = r0;
                }
                (Vector2 uv, int island) Under(Vector3 p, int only = -1)
                {
                    float bd = 1e9f; Vector2 best = Vector2.zero; int bi = -1;
                    foreach (int t in st)
                    {
                        int i0 = cloth[t], i1 = cloth[t + 1], i2 = cloth[t + 2]; if (only >= 0 && Root(i0) != only) continue;
                        var q = Closest(p, v[i0], v[i1], v[i2], out var w); float d = (q - p).sqrMagnitude;
                        if (d < bd) { bd = d; best = buv[i0] * w.x + buv[i1] * w.y + buv[i2] * w.z; bi = Root(i0); }
                    }
                    return (best, bi);
                }
                var P = new Vector3[CS + 1, rows];
                for (int j = 0; j <= CS; j++)
                    for (int r = 0; r < rows; r++)
                    {
                        float th = (j % CS) * Mathf.PI * 2f / CS; float fold = r < 2 ? 0f : 0.0025f * Mathf.Sin(th * 5f + r * 1.7f + s);
                        P[j, r] = new Vector3(lc.x + Mathf.Sin(th) * (rad[j % CS, r] + fold), cy[r] + (r == rows - 1 ? 0.003f * Mathf.Sin(th * 3f + s) : 0f), lc.y + Mathf.Cos(th) * (rad[j % CS, r] + fold));
                    }
                int start = pos.Count;
                for (int j = 1; j <= CS; j++)
                {
                    int island = Under(P[j, 1] + Vector3.up * 0.06f).island; int first = pos.Count;
                    for (int k = 0; k < 2; k++)
                        for (int r = 0; r < rows; r++)
                        {
                            var p = P[j - 1 + k, r]; pos.Add(p); uv.Add(Under(new Vector3(p.x, p.y + 0.06f, p.z), island).uv);          // (the print of the leg a hand higher: the leg's own end is inside the boot and drawn out thin there)
                            int bestI = shin[0]; float bd = 1e9f; foreach (int i in shin) { float d = (v[i] - p).sqrMagnitude; if (d < bd) { bd = d; bestI = i; } }
                            wts.Add(bw[bestI]);
                        }
                    for (int r = 0; r < rows - 1; r++) { int a0 = first + r, b0 = first + rows + r; tris.AddRange(new[] { a0, a0 + 1, b0, b0, a0 + 1, b0 + 1 }); }
                }
                weld.Add((start, pos.Count));
                say += $" cuff {(s < 0 ? "x-" : "x+")}: middle ({lc.x:F3}, {lc.y:F3}), {rad[0, 1] * 100:F1} cm at {cy[1]:F2} m to {rad[0, rows - 1] * 100:F1} cm front, {rad[CS / 2, rows - 1] * 100:F1} cm back at {cy[rows - 1]:F2} m;";
            }
        }
        // both faces: the under-side is seen at the points and from behind his shoulder
        int n = pos.Count, nt = tris.Count;
        for (int i = 0; i < n; i++) { pos.Add(pos[i]); uv.Add(uv[i]); wts.Add(wts[i]); }
        for (int i = 0; i < nt; i += 3) { tris.Add(tris[i] + n); tris.Add(tris[i + 2] + n); tris.Add(tris[i + 1] + n); }
        // the buttons, in a material of their own: flat discs 13 mm across, facing forward
        var tris2 = new List<int>();
        foreach (var (at, from) in buttons)
        {
            int bestI = from[0]; float bd = 1e9f; foreach (int i in from) { float d = (v[i] - at).sqrMagnitude; if (d < bd) { bd = d; bestI = i; } }
            int c0 = pos.Count; pos.Add(at + Vector3.forward * 0.0015f); uv.Add(Vector2.zero); wts.Add(bw[bestI]);
            const int Rim = 12;
            for (int k = 0; k < Rim; k++) { float a = k * Mathf.PI * 2f / Rim; pos.Add(at + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * 0.0065f); uv.Add(Vector2.zero); wts.Add(bw[bestI]); }
            for (int k = 0; k < Rim; k++) { int a0 = c0 + 1 + k, b0 = c0 + 1 + (k + 1) % Rim; tris2.AddRange(new[] { c0, a0, b0 }); }          // (one face: the two shared their points, and their normals cancelled to black)
        }
        var m = new Mesh { name = "PlayerCollar" };
        m.SetVertices(pos); m.SetUVs(0, uv); m.subMeshCount = 2; m.SetTriangles(tris, 0); m.SetTriangles(tris2, 1); m.boneWeights = wts.ToArray(); m.bindposes = body.bindposes;
        m.RecalculateNormals();
        // the tail's strips each have their own points (their places on the sheet differ): where two meet, one normal, so
        // the folds are round and not a row of flat slats
        {
            var nn = m.normals;
            for (int side = 0; side < 2; side++)
            {
                var at = new Dictionary<Vector3Int, Vector3>(); int o = side * n;
                Vector3Int Key(Vector3 q) => new Vector3Int(Mathf.RoundToInt(q.x * 20000f), Mathf.RoundToInt(q.y * 20000f), Mathf.RoundToInt(q.z * 20000f));
                foreach (var (wa, wb) in weld) for (int i = wa; i < wb; i++) { var k = Key(pos[i]); at.TryGetValue(k, out var sum); at[k] = sum + nn[i + o]; }
                foreach (var (wa, wb) in weld) for (int i = wa; i < wb; i++) nn[i + o] = at[Key(pos[i])].normalized;
            }
            m.normals = nn;
        }
        m.RecalculateTangents(); m.RecalculateBounds();
        // the outer face must look out and up: if the winding came out the other way round, turn every triangle
        var nr = m.normals; float outw = 0; for (int i = 0; i < collarPoints; i++) { var d = new Vector3(pos[i].x - c.x, 0.5f, pos[i].z - c.y).normalized; outw += Vector3.Dot(nr[i], d); }
        AssetDatabase.DeleteAsset(Out); AssetDatabase.CreateAsset(m, Out); AssetDatabase.SaveAssets();
        Debug.Log($"[hero collar] {Out}: {pos.Count} points, {tris.Count / 3} triangles, {body.bindposes.Length} bind poses as the body's; neck's middle ({c.x:F3}, {c.y:F3}), stand {(x1 - x0) * 100:F1} cm across, {(z1 - z0) * 100:F1} cm deep; outer face out {outw / collarPoints:F2};{say}");
    }
}
