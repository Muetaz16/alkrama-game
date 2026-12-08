using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// The hero's head on a texture of its own (owner, Dec 2026: "his face is not clear"). His scan came with one 2048
// texture for the whole body, and his face was 150 texels of it across - nothing finer than 1.5 mm could be drawn on
// it, so eyes, brows and stubble were smudges. In the game only his head and neck are drawn from that texture (the
// body is the soldier's), so its pieces of UV are laid out again, each at the same shape and 4-5 times the size, on a
// 2048 texture that is the head's alone. Nothing of the mesh moves: vertices, triangles, weights and bones are as they
// were; only the head's UVs change (the scan's own are kept in UV channel 2, so this can be run again).
//   Unity -batchmode -executeMethod HeroHead.Run        (PlayerBody.Run ends with it)
// It writes, for Tools/hero_head.py which paints the texture: ../hero_head/map.bin - for every texel of the new
// texture, where it was on the old one, and where on his head it is (bind pose, metres) and which way it faces.
public static class HeroHead
{
    const string Dir = "Assets/Benghazi/Characters/Player";
    public const int Size = 4096; const int Pad = 12;        // (7 Dec 2026: 2048 before - 0.42 mm a texel, his iris 28 texels across; the same layout at twice the detail)
    public static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../hero_head"));

    [MenuItem("Tools/Hero head: lay out its own texture")]
    public static void Run()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBody.asset");
        if (!mesh) { Debug.LogError("[hero head] no PlayerBody.asset"); return; }
        { var mk = new List<Vector2>(); mesh.GetUVs(3, mk); if (mk.Count > 0) { Debug.LogError("[hero head] this mesh is the sculpted one: PlayerBody.Run builds the scan's again"); return; } }
        var v = mesh.vertices; var nrm = mesh.normals; var tri = mesh.GetTriangles(0);
        var src = new List<Vector2>(); mesh.GetUVs(2, src);
        if (src.Count != v.Length) { src.Clear(); mesh.GetUVs(0, src); mesh.SetUVs(2, src); }      // first time: keep the scan's own
        // islands: the vertices are split where the UV is, so what is joined by triangles is one piece of UV
        var parent = new int[v.Length]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        // (not through the triangles that were sewn in afterwards with a borrowed UV - the band inside the collar, the
        // closed cuts: on the texture they run from one piece to another, far longer than they are on his head)
        var ratio = new List<float>();
        float Stretch(int a, int b) { float d = (v[a] - v[b]).magnitude; return d < 1e-6f ? 0 : (src[a] - src[b]).magnitude / d; }
        for (int t = 0; t < tri.Length; t += 3) ratio.Add(Mathf.Max(Stretch(tri[t], tri[t + 1]), Stretch(tri[t + 1], tri[t + 2]), Stretch(tri[t + 2], tri[t])));
        float med = ratio.OrderBy(x => x).ElementAt(ratio.Count / 2); int sewn = 0;
        // (and those that have next to no room on the texture for their size - the band's, which borrowed one point's UV for a whole edge: they drew as streaks down his neck)
        bool Flat(int t)
        {
            float a3 = Vector3.Cross(v[tri[t + 1]] - v[tri[t]], v[tri[t + 2]] - v[tri[t]]).magnitude; Vector2 e1 = src[tri[t + 1]] - src[tri[t]], e2 = src[tri[t + 2]] - src[tri[t]];
            return a3 > 1e-9f && Mathf.Abs(e1.x * e2.y - e1.y * e2.x) / a3 < med * med * 0.04f;
        }
        // each of those gets three vertices of its own (copies, at the end of the mesh: same place, normal and weights)
        // and a little piece of UV in its own shape, so it is painted as what it is - skin or hair - by where it lies
        var bw = mesh.boneWeights; var allV = v.ToList(); var allN = nrm.ToList(); var allW = bw.ToList(); var uv0 = new List<Vector2>(); mesh.GetUVs(0, uv0);
        var subs = Enumerable.Range(0, mesh.subMeshCount).Select(k => mesh.GetTriangles(k)).ToArray();
        for (int t = 0; t < tri.Length; t += 3)
        {
            bool band = nrm[tri[t]].y == 0f || nrm[tri[t + 1]].y == 0f || nrm[tri[t + 2]].y == 0f;       // (the neck stitched on under the scan's cut: its points have level normals)
            if (src[tri[t]].x > 1.5f) continue;             // (already on its own piece)
            if (ratio[t / 3] <= med * 4 && !Flat(t) && !band) continue;
            Vector3 p0 = v[tri[t]], p1 = v[tri[t + 1]], p2 = v[tri[t + 2]]; Vector3 ex = (p1 - p0).normalized, nn = Vector3.Cross(p1 - p0, p2 - p0).normalized, ey = Vector3.Cross(nn, ex);
            var org = new Vector2(2f + sewn * 0.05f, 0.5f);          // (off the old texture: the painter knows these have no old colour)
            for (int k = 0; k < 3; k++)
            {
                int o = tri[t + k]; var d = v[o] - p0;
                allV.Add(v[o]); allN.Add(nrm[o]); allW.Add(bw[o]); uv0.Add(Vector2.zero); src.Add(org + new Vector2(Vector3.Dot(d, ex), Vector3.Dot(d, ey)) * med);
                tri[t + k] = allV.Count - 1;
            }
            sewn++;
        }
        if (sewn > 0)
        {
            subs[0] = tri; var bp = mesh.bindposes; var bounds = mesh.bounds;
            mesh.Clear(); mesh.indexFormat = allV.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(allV); mesh.SetNormals(allN); mesh.SetUVs(0, uv0); mesh.SetUVs(2, src); mesh.boneWeights = allW.ToArray(); mesh.bindposes = bp;
            mesh.subMeshCount = subs.Length; for (int k = 0; k < subs.Length; k++) mesh.SetTriangles(subs[k], k, false);
            mesh.bounds = bounds; v = mesh.vertices; nrm = mesh.normals;
            parent = new int[v.Length]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
        }
        // The scan's normals are as rough as its points - round his eyes worst, where a band across both sockets faced
        // away from every light and drew as a dark mask. Each normal becomes the mean of those within a few millimetres
        // (a centimetre round the eyes); no point moves.
        {
            // (first each normal is taken from the surface itself - the triangles round the point, points at one place
            // as one: the scan's own normals stood 12 degrees off it at the median and 40 at the worst tenth, more on the
            // left of his face, which drew as a dark blotched patch from his eye to his jaw in the game's light)
            {
                var gAt = new Dictionary<Vector3Int, Vector3>();
                Vector3Int GKey(Vector3 q) { q *= 20000f; return new Vector3Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z)); }
                for (int t = 0; t < tri.Length; t += 3)
                {
                    int i0 = tri[t], i1 = tri[t + 1], i2 = tri[t + 2];
                    var fn = Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]);
                    if (Vector3.Dot(fn, nrm[i0] + nrm[i1] + nrm[i2]) < 0) fn = -fn;
                    foreach (int i in new[] { i0, i1, i2 }) { var gk = GKey(v[i]); gAt[gk] = gAt.TryGetValue(gk, out var gAcc) ? gAcc + fn : fn; }
                }
                foreach (int i in new HashSet<int>(tri)) { var g = gAt[GKey(v[i])]; if (g.sqrMagnitude > 1e-16f && Vector3.Dot(g.normalized, nrm[i]) > 0f) nrm[i] = g.normalized; }
            }
            var used0 = new HashSet<int>(tri).ToArray(); var sm = new Vector3[used0.Length];
            Vector3 eyeA = new Vector3(0.0032f, 1.6860f, 0.1035f), eyeB = new Vector3(-0.0507f, 1.6863f, 0.0750f);
            for (int a = 0; a < used0.Length; a++)
            {
                var p = v[used0[a]]; float near = Mathf.Min((p - eyeA).magnitude, (p - eyeB).magnitude);
                float sig = Mathf.Lerp(0.011f, 0.008f, Mathf.InverseLerp(0.03f, 0.06f, near)), k = 1f / (2 * sig * sig), reach = 9 * sig * sig; var sum = Vector3.zero;
                for (int b = 0; b < used0.Length; b++) { float d2 = (v[used0[b]] - p).sqrMagnitude; if (d2 < reach && Vector3.Dot(nrm[used0[b]], nrm[used0[a]]) > -0.2f) sum += nrm[used0[b]] * Mathf.Exp(-d2 * k); }
                sm[a] = sum.sqrMagnitude > 1e-8f ? sum.normalized : nrm[used0[a]];
            }
            for (int a = 0; a < used0.Length; a++) nrm[used0[a]] = sm[a];
            mesh.SetNormals(nrm);
        }
        for (int t = 0; t < tri.Length; t += 3) { int a = Find(tri[t]), b = Find(tri[t + 1]), c = Find(tri[t + 2]); parent[b] = a; parent[Find(c)] = a; }
        var used = new HashSet<int>(tri);
        var box = new Dictionary<int, Rect>();
        foreach (int i in used)
        {
            int r = Find(i); var p = src[i];
            box[r] = box.TryGetValue(r, out var bb) ? Rect.MinMaxRect(Mathf.Min(bb.xMin, p.x), Mathf.Min(bb.yMin, p.y), Mathf.Max(bb.xMax, p.x), Mathf.Max(bb.yMax, p.y)) : new Rect(p.x, p.y, 0, 0);
        }
        var order = box.Keys.OrderByDescending(k => box[k].height).ToList();
        // shelves, tallest first; the largest scale at which they all fit
        float pad = Pad / (float)Size; Dictionary<int, Vector2> at = null; float scale = 1;
        Dictionary<int, Vector2> Pack(float s)
        {
            var res = new Dictionary<int, Vector2>(); float x = pad, y = pad, shelf = 0;
            foreach (int k in order)
            {
                float w = box[k].width * s + pad, h = box[k].height * s + pad;
                if (w > 1 - pad) return null;
                if (x + w > 1) { x = pad; y += shelf; shelf = 0; }
                if (y + h > 1) return null;
                res[k] = new Vector2(x, y); x += w; shelf = Mathf.Max(shelf, h);
            }
            return res;
        }
        float lo = 0.5f, hi = 40f;
        for (int it = 0; it < 40; it++) { float mid = (lo + hi) / 2; var p = Pack(mid); if (p != null) { at = p; scale = mid; lo = mid; } else hi = mid; }
        if (at == null) { Debug.LogError("[hero head] the pieces do not fit"); return; }
        var uv = new List<Vector2>(); mesh.GetUVs(0, uv);
        foreach (int i in used) { int r = Find(i); uv[i] = at[r] + (src[i] - box[r].min) * scale; }
        mesh.SetUVs(0, uv); mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh); AssetDatabase.SaveAssets();

        // the map for the painter: per texel old u v, position x y z, normal x y z (NaN where no triangle is)
        const int C = 8; var map = new float[Size * Size * C]; for (int i = 0; i < map.Length; i++) map[i] = float.NaN;
        int filled = 0;
        for (int t = 0; t < tri.Length; t += 3)
        {
            int a = tri[t], b = tri[t + 1], c = tri[t + 2];
            Vector2 A = uv[a] * Size, B = uv[b] * Size, Cc = uv[c] * Size;
            float den = (B.y - Cc.y) * (A.x - Cc.x) + (Cc.x - B.x) * (A.y - Cc.y); if (Mathf.Abs(den) < 1e-9f) continue;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(A.x, B.x, Cc.x)) - 1), x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(A.x, B.x, Cc.x)) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(A.y, B.y, Cc.y)) - 1), y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(A.y, B.y, Cc.y)) + 1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wa = ((B.y - Cc.y) * (px - Cc.x) + (Cc.x - B.x) * (py - Cc.y)) / den, wb = ((Cc.y - A.y) * (px - Cc.x) + (A.x - Cc.x) * (py - Cc.y)) / den, wc = 1 - wa - wb;
                    const float e = -0.02f; if (wa < e || wb < e || wc < e) continue;       // (a hair over the edge, so no texel between two triangles is missed)
                    int o = (y * Size + x) * C; if (!float.IsNaN(map[o]) && (wa < 0 || wb < 0 || wc < 0)) continue;
                    if (float.IsNaN(map[o])) filled++;
                    Vector2 su = src[a] * wa + src[b] * wb + src[c] * wc; Vector3 p = v[a] * wa + v[b] * wb + v[c] * wc, n = (nrm[a] * wa + nrm[b] * wb + nrm[c] * wc).normalized;
                    map[o] = su.x; map[o + 1] = su.y; map[o + 2] = p.x; map[o + 3] = p.y; map[o + 4] = p.z; map[o + 5] = n.x; map[o + 6] = n.y; map[o + 7] = n.z;
                }
        }
        Directory.CreateDirectory(OutDir);
        var bytes = new byte[map.Length * 4]; System.Buffer.BlockCopy(map, 0, bytes, 0, bytes.Length); File.WriteAllBytes(OutDir + "/map.bin", bytes);
        Debug.Log($"[hero head] {sewn} sewn-in triangles left out of the pieces (texel density {med:F2} uv/m); {box.Count} pieces of UV, {used.Count} vertices, {tri.Length / 3} triangles; each piece x{scale:F2}; {filled * 100f / (Size * Size):F0} % of the texture used; map in {OutDir}");
        Bind();
        Sculpt();
    }

    public static void SculptShots() { Sculpt(); Shots(); }

    /// <summary>The sculpt as real surface (owner, Dec 2026: "a sculpted head"): each triangle of his head and neck is
    /// split in sixteen - the scan's points are 4 mm apart, too far to hold a lid or a lip - the new points rounded out
    /// between the old ones (their normals say how the surface curves), then moved along their normals by the painter's
    /// sculpt (../hero_head/sculpt.bin, from Tools/hero_head.py). Every new point takes its UVs and bone weights from the
    /// two it lies between, so the rig, the weights and the UV pieces are what they were. The scan's own mesh is kept
    /// beside it (PlayerBodyCoarse.asset), so this can be run again after the sculpt is painted again.</summary>
    [MenuItem("Tools/Hero head: sculpt its mesh")]
    public static void Sculpt()
    {
        string hp = OutDir + "/sculpt.bin"; const string coarsePath = Dir + "/PlayerBodyCoarse.asset"; const int Levels = 2;
        if (!File.Exists(hp)) { Debug.Log("[hero head] no sculpt.bin yet (python Tools/hero_head.py): the mesh stays as the scan"); return; }
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBody.asset"); if (!mesh) return;
        var mark = new List<Vector2>(); mesh.GetUVs(3, mark); Mesh src;
        if (mark.Count > 0) { src = AssetDatabase.LoadAssetAtPath<Mesh>(coarsePath); if (!src) { Debug.LogError("[hero head] the mesh is sculpted already and the scan's own is gone: PlayerBody.Run first"); return; } }
        else { AssetDatabase.DeleteAsset(coarsePath); src = Object.Instantiate(mesh); src.name = "PlayerBodyCoarse"; AssetDatabase.CreateAsset(src, coarsePath); }
        if (src.blendShapeCount > 0) { Debug.LogError("[hero head] the mesh has blend shapes: not sculpted"); return; }
        var hb = File.ReadAllBytes(hp); const int HC = 5; var hgt = new float[Size * Size * HC]; if (hb.Length != hgt.Length * 4) { Debug.LogError("[hero head] sculpt.bin is not this texture's size"); return; }
        System.Buffer.BlockCopy(hb, 0, hgt, 0, hb.Length);
        // per texel: a height along the normal, and a move of its own in x y z (what is taken off the back of his neck)
        Vector4 T(int x, int y) { int o = (y * Size + x) * HC; return new Vector4(hgt[o + 1], hgt[o + 2], hgt[o + 3], hgt[o]); }
        Vector4 H(Vector2 uv)
        {
            float x = Mathf.Clamp(uv.x * Size - 0.5f, 0, Size - 1.001f), y = Mathf.Clamp(uv.y * Size - 0.5f, 0, Size - 1.001f); int x0 = (int)x, y0 = (int)y; float fx = x - x0, fy = y - y0;
            return Vector4.Lerp(Vector4.Lerp(T(x0, y0), T(x0 + 1, y0), fx), Vector4.Lerp(T(x0, y0 + 1), T(x0 + 1, y0 + 1), fx), fy);
        }
        var V = src.vertices.ToList(); var Nn = src.normals.ToList(); var W = src.boneWeights.ToList(); int n0 = V.Count;
        var uvs = new List<Vector2>[3]; for (int c = 0; c < 3; c++) { uvs[c] = new List<Vector2>(); src.GetUVs(c, uvs[c]); if (uvs[c].Count != n0) uvs[c] = null; }
        var tri = src.GetTriangles(0).ToList();
        BoneWeight Mid(BoneWeight a, BoneWeight b)
        {
            var d = new Dictionary<int, float>();
            void Add(int i, float w) { if (w > 0) d[i] = d.TryGetValue(i, out var o) ? o + w : w; }
            Add(a.boneIndex0, a.weight0); Add(a.boneIndex1, a.weight1); Add(a.boneIndex2, a.weight2); Add(a.boneIndex3, a.weight3);
            Add(b.boneIndex0, b.weight0); Add(b.boneIndex1, b.weight1); Add(b.boneIndex2, b.weight2); Add(b.boneIndex3, b.weight3);
            var top = d.OrderByDescending(k => k.Value).Take(4).ToArray(); float sum = top.Sum(k => k.Value); var r = new BoneWeight();
            if (top.Length > 0) { r.boneIndex0 = top[0].Key; r.weight0 = top[0].Value / sum; }
            if (top.Length > 1) { r.boneIndex1 = top[1].Key; r.weight1 = top[1].Value / sum; }
            if (top.Length > 2) { r.boneIndex2 = top[2].Key; r.weight2 = top[2].Value / sum; }
            if (top.Length > 3) { r.boneIndex3 = top[3].Key; r.weight3 = top[3].Value / sum; }
            return r;
        }
        for (int lv = 0; lv < Levels; lv++)
        {
            var mid = new Dictionary<long, int>();
            int M(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (mid.TryGetValue(key, out int m)) return m;
                Vector3 pa = V[a], pb = V[b], na = Nn[a], nb = Nn[b], p = (pa + pb) * 0.5f;
                // rounded: half-way between the flat middle and where the two ends' own surfaces would have it (never
                // more than a fifth of the edge - the scan's sewn-in pieces have normals that say nothing of the surface)
                if (Vector3.Dot(na, nb) > 0.5f)
                {
                    var off = ((p - Vector3.Dot(p - pa, na) * na) + (p - Vector3.Dot(p - pb, nb) * nb)) * 0.5f - p;
                    p += Vector3.ClampMagnitude(off * 0.6f, (pa - pb).magnitude * 0.2f);
                }
                V.Add(p); var nn = na + nb; Nn.Add(nn.sqrMagnitude > 1e-10f ? nn.normalized : na); W.Add(Mid(W[a], W[b]));
                foreach (var u in uvs) if (u != null) u.Add((u[a] + u[b]) * 0.5f);
                mid[key] = V.Count - 1; return V.Count - 1;
            }
            var nt = new List<int>(tri.Count * 4);
            for (int t = 0; t < tri.Count; t += 3)
            {
                int a = tri[t], b = tri[t + 1], c = tri[t + 2], ab = M(a, b), bc = M(b, c), ca = M(c, a);
                nt.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
            }
            tri = nt;
        }
        // points at one place are one point of his skin, whichever piece of UV each is on: one height, one normal
        Vector3Int Key(Vector3 q) { q *= 50000f; return new Vector3Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z)); }
        var used = new HashSet<int>(tri).ToArray(); var keys = used.ToDictionary(i => i, i => Key(V[i]));
        var hSum = new Dictionary<Vector3Int, Vector4>();
        var vSum = new Dictionary<Vector3Int, Vector3>();
        foreach (int i in used) { var t4 = H(uvs[0][i]); var nrm = Nn[i]; var k = keys[i]; hSum[k] = (hSum.TryGetValue(k, out var o) ? o : Vector4.zero) + new Vector4(nrm.x, nrm.y, nrm.z, t4.w); vSum[k] = (vSum.TryGetValue(k, out var o2) ? o2 : Vector3.zero) + (Vector3)t4; }
        var cnt = new Dictionary<Vector3Int, int>(); foreach (int i in used) { var k = keys[i]; cnt[k] = cnt.TryGetValue(k, out int o) ? o + 1 : 1; }
        Dictionary<Vector3Int, Vector3> Faces()
        {
            var g = new Dictionary<Vector3Int, Vector3>();
            for (int t = 0; t < tri.Count; t += 3)
            {
                int a = tri[t], b = tri[t + 1], c = tri[t + 2]; var fn = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
                if (Vector3.Dot(fn, Nn[a] + Nn[b] + Nn[c]) < 0) fn = -fn;
                foreach (int i in new[] { a, b, c }) { var k = keys[i]; g[k] = g.TryGetValue(k, out var o) ? o + fn : fn; }
            }
            return g;
        }
        var g0 = Faces(); float lo = 0, hi = 0;
        var rSum = new Dictionary<Vector3Int, float>();
        foreach (int i in used) { var u = uvs[0][i]; int tx = Mathf.Clamp((int)(u.x * Size), 0, Size - 1), ty = Mathf.Clamp((int)(u.y * Size), 0, Size - 1); var k = keys[i]; rSum[k] = (rSum.TryGetValue(k, out var o) ? o : 0f) + hgt[(ty * Size + tx) * HC + 4]; }
        foreach (int i in used) { var s = hSum[keys[i]]; float h = s.w / cnt[keys[i]]; var nrm = new Vector3(s.x, s.y, s.z).normalized; Nn[i] = nrm; V[i] += nrm * h + vSum[keys[i]] / cnt[keys[i]]; lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h); }
        // where the painter says so (the back of his neck, where the scan's hole was closed with a fan of long thin
        // triangles) the surface is eased: each point towards the middle of its neighbours, many times over
        Dictionary<Vector3Int, int> easeId; float[] easeW; HashSet<int>[] easeNb;        // (below zero: the point stays, only its normal is eased)
        {
            var id = new Dictionary<Vector3Int, int>(); foreach (int i in used) if (!id.ContainsKey(keys[i])) id[keys[i]] = id.Count;
            var pos = new Vector3[id.Count]; var wgt = new float[id.Count]; var nb = new HashSet<int>[id.Count];
            easeId = id; easeW = wgt; easeNb = nb;
            foreach (int i in used) { int a = id[keys[i]]; pos[a] = V[i]; wgt[a] = Mathf.Clamp(rSum[keys[i]] / cnt[keys[i]], -1f, 1f); }
            for (int t = 0; t < tri.Count; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = id[keys[tri[t + e]]], b = id[keys[tri[t + (e + 1) % 3]]]; if (a == b || (wgt[a] == 0 && wgt[b] == 0)) continue;
                    (nb[a] ??= new HashSet<int>()).Add(b); (nb[b] ??= new HashSet<int>()).Add(a);
                }
            int eased = wgt.Count(w => w > 0.01f);
            // (7 Dec 2026, measured with level lines painted every 10 mm on the back of his neck: where it was eased the lines
            // came out wavy by up to 5 mm - each point had slid along the skin towards its neighbours and taken the picture
            // with it, and where the eased part began the skin was bunched: the wavy line across his nape. A point now moves
            // only in and out, along its own normal; it slides as well only in the closed hole itself (weight over 0.85),
            // whose long thin triangles need it and which the collar covers.)
            var own = new Vector3[pos.Length]; foreach (int i in used) { var gk = g0[keys[i]]; own[id[keys[i]]] = gk.sqrMagnitude > 1e-20f ? gk / gk.magnitude : Nn[i]; }        // (the surface's own way out, from its triangles: the scan's normals on the bridge of his nose lie along the skin)
            var slide = new float[pos.Length]; var front = new bool[pos.Length];
            {
                Vector3 s1 = new Vector3(0.0032f, 1.6860f, 0.1036f), s2 = new Vector3(-0.0506f, 1.6863f, 0.0751f); var sl = s1 - s2; sl.y = 0; sl.Normalize(); var sf = Vector3.Cross(sl, Vector3.up).normalized; if (sf.z < 0) sf = -sf; var sm = (s1 + s2) / 2;
                for (int a = 0; a < pos.Length; a++) { var q = pos[a] - sm; front[a] = Vector3.Dot(q, sf) > -0.05f && q.y > -0.095f; slide[a] = Mathf.Max(Mathf.InverseLerp(0.85f, 1f, wgt[a]), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.098f, -0.112f, q.y))); }        // (low on his neck all round, where the neck was sewn on: kept from sliding, a sliver of it stood out of the pit of his throat like a needle)
            }
            for (int it = 0; it < 140; it++)
            {
                var next = (Vector3[])pos.Clone();
                for (int a = 0; a < pos.Length; a++)
                {
                    if (wgt[a] <= 0.01f || nb[a] == null) continue; var sum = Vector3.zero; foreach (int b in nb[a]) sum += pos[b];
                    // (his face: eased plainly, his nose grew thin - every round thing shrinks. There a step in is followed by a slightly
                    // longer step out (Taubin's way): the flat faces and the creases between them go, the forms stay their size.)
                    float step = front[a] ? (it % 2 == 0 ? 1.2f : -1.26f) * wgt[a] : 0.6f * wgt[a];
                    var mv = (sum / nb[a].Count - pos[a]) * step; var along = own[a] * Vector3.Dot(mv, own[a]);
                    next[a] = pos[a] + Vector3.Lerp(along, mv, slide[a]);
                }
                pos = next;
            }
            // (7 Dec 2026: where the scan's hole was closed, a knot of a hundred points a few millimetres across stood up to
            // a centimetre proud of his neck - easing cannot flatten it, each point's neighbours being the knot itself. Each
            // eased point is measured against the surface round it, every point counted by the area it stands for (the
            // knot's are next to nothing), and what stands proud is set down on it - the knot, and the lip 1.5 mm high along the seam where the neck was sewn on.)
            {
                var rep = new int[pos.Length]; foreach (int i in used) rep[id[keys[i]]] = i;
                int flat = 0;
                for (int pass = 0; pass < 6; pass++)
                {
                    var area = new float[pos.Length]; var fn = new Vector3[pos.Length];
                    for (int t = 0; t < tri.Count; t += 3)
                    {
                        int a = id[keys[tri[t]]], b = id[keys[tri[t + 1]]], c = id[keys[tri[t + 2]]]; if (wgt[a] <= 0 && wgt[b] <= 0 && wgt[c] <= 0) continue;
                        var cr = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]); if (Vector3.Dot(cr, Nn[rep[a]] + Nn[rep[b]] + Nn[rep[c]]) < 0) cr = -cr;
                        float ar = cr.magnitude / 6f; area[a] += ar; area[b] += ar; area[c] += ar; fn[a] += cr; fn[b] += cr; fn[c] += cr;
                    }
                    var eas = Enumerable.Range(0, pos.Length).Where(a => wgt[a] > 0.3f).ToArray(); var next = (Vector3[])pos.Clone(); const float R2 = 0.014f * 0.014f;
                    foreach (int a in eas)
                    {
                        Vector3 c = Vector3.zero, n = Vector3.zero; float aw = 0;
                        foreach (int b in eas) { if ((pos[b] - pos[a]).sqrMagnitude > R2) continue; aw += area[b]; c += area[b] * pos[b]; n += fn[b]; }
                        if (aw < 1e-9f || n.sqrMagnitude < 1e-20f) continue; c /= aw; n /= n.magnitude;
                        float off = Vector3.Dot(pos[a] - c, n); if (off > 0.0010f) { next[a] = pos[a] - n * ((off - 0.0008f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.75f, wgt[a]))); if (pass == 0) flat++; }        // (in full only well inside the eased part: at its edge, where the patch round a point is one-sided, it left a step - a level line with two upright ends across his nape)        // (a point on the plain round of his neck stands 0.8 mm over the middle of the patch round it)
                    }
                    pos = next;
                }
                Debug.Log($"[hero head] set down on his neck: {flat} points that stood proud of it");
            }
            foreach (int i in used) V[i] = pos[id[keys[i]]];
            Debug.Log($"[hero head] eased smooth: {eased} points on the back of his neck");
        }
        var g1 = Faces();
        // the normal: the smooth one the scan was given, turned by as much as the sculpt turned the surface under it
        foreach (int i in used) { var k = keys[i]; var nn = Nn[i] + g1[k].normalized - g0[k].normalized; float rw = Mathf.Clamp01(rSum[k] / cnt[k]); nn = Vector3.Lerp(nn.normalized, g1[k].normalized, rw); if (nn.sqrMagnitude > 1e-8f) Nn[i] = nn.normalized; }
        // (7 Dec 2026: on the bridge of his nose the scan's own normals stood at right angles to the surface over a patch a
        // centimetre wide - it was lit as a dark four-sided mark that no colour could take off. Where a point's normal is
        // more than 60 degrees from the surface it lies in, it takes the surface's, easing in from 32 degrees.)
        // (same day: a line across the back of his neck. The surface there is flat to a millimetre; its normals were not -
        // where the scan's hole was closed they tip up, then down, within a centimetre. Where the surface was eased, the
        // normals are eased too: each towards its neighbours', many times over.)
        {
            var nrm = new Vector3[easeId.Count]; foreach (int i in used) nrm[easeId[keys[i]]] = Nn[i];
            for (int it = 0; it < 60; it++)
            {
                var next = (Vector3[])nrm.Clone();
                for (int a = 0; a < nrm.Length; a++) { float ew = Mathf.Abs(easeW[a]); if ((easeW[a] <= 0.05f && easeW[a] > -0.02f) || easeNb[a] == null) continue; var sum = nrm[a]; foreach (int b in easeNb[a]) sum += nrm[b]; if (sum.sqrMagnitude > 1e-12f) next[a] = Vector3.Slerp(nrm[a], sum.normalized, Mathf.Clamp01(ew * 1.25f)); }
                nrm = next;
            }
            foreach (int i in used) { int a = easeId[keys[i]]; if (easeW[a] > 0.05f || easeW[a] <= -0.02f) Nn[i] = nrm[a]; }
        }
        { int mended = 0; foreach (int i in used) { var gn = g1[keys[i]]; if (gn.sqrMagnitude < 1e-20f) continue; gn /= gn.magnitude; float dt = Vector3.Dot(Nn[i], gn); if (dt < 0.85f) { Nn[i] = Vector3.Slerp(gn, Nn[i], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.85f, dt))).normalized; mended++; } } Debug.Log($"[hero head] normals mended: {mended} points"); }

        var subs = Enumerable.Range(0, src.subMeshCount).Select(k => src.GetTriangles(k)).ToArray(); subs[0] = tri.ToArray();
        var bp = src.bindposes; var bounds = src.bounds;
        mesh.Clear(); mesh.indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(V); mesh.SetNormals(Nn); for (int c = 0; c < 3; c++) if (uvs[c] != null) mesh.SetUVs(c, uvs[c]);
        mesh.SetUVs(3, Enumerable.Repeat(new Vector2(Levels, 0), V.Count).ToList());          // (the mark: this mesh is the sculpted one)
        // (7 Dec 2026: the skin weights at the back of his neck were spread between the head and neck bones for a day, to cure
        // a line across his nape. The line was in the picture, not in the weights - the owner had them put back: "undo it".
        // They are the scan's own.)
        mesh.boneWeights = W.ToArray(); mesh.bindposes = bp;
        mesh.subMeshCount = subs.Length; for (int k = 0; k < subs.Length; k++) mesh.SetTriangles(subs[k], k, false);
        mesh.bounds = bounds; mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh); AssetDatabase.SaveAssets();
        Debug.Log($"[hero head] sculpted: {n0} -> {V.Count} vertices, his head {src.GetTriangles(0).Length / 3} -> {tri.Count / 3} triangles; moved {lo * 1000:F2} to {hi * 1000:F2} mm");
    }

    /// <summary>His head close up under a plain light, from the front, three-quarters, the side and behind: ../hero_head/shot_*.png.</summary>
    [MenuItem("Tools/Hero head: pictures")]
    public static void Shots()
    {
        Bind();
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        var anim = inst.GetComponentInChildren<Animator>(); var head = anim.GetBoneTransform(HumanBodyBones.Head);
        foreach (var t in inst.GetComponentsInChildren<Transform>(true)) if (t.name == "Rifle" || t.name == "Sniper" || t.name == "Knife" || t.name == "Launcher" || t.name == "PKM") t.gameObject.SetActive(false);
        SoldierUniform.Dress(anim.gameObject, SoldierUniform.Hero);
        var camGo = new GameObject("cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 16; cam.nearClipPlane = 0.05f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.80f, 0.79f);
        var lightGo = new GameObject("sun"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 1.25f; lt.color = Color.white; lt.shadows = LightShadows.Soft;
        var amb = (RenderSettings.ambientMode, RenderSettings.ambientLight);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.62f, 0.63f);
        Vector3 c = head.position + Vector3.up * 0.085f, f = (inst.transform.forward * 0.90f - inst.transform.right * 0.44f).normalized, r = Vector3.Cross(Vector3.up, f);      // (his head is turned 26 deg in the bind pose: the pictures are taken round his face, not round his chest)
        Directory.CreateDirectory(OutDir);
        foreach (var (name, dir) in new[] { ("front", f), ("three", (f + r * 0.8f).normalized), ("side", r), ("left", -r), ("back", (-f + r * 0.5f).normalized) })
        {
            cam.transform.position = c + dir * 1.75f + Vector3.up * 0.03f; cam.transform.LookAt(c);
            lightGo.transform.rotation = Quaternion.LookRotation(-(dir + Vector3.up * 0.38f + Vector3.Cross(Vector3.up, dir) * 0.35f).normalized);
            var rt = new RenderTexture(1000, 1100, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.aspect = 1000f / 1100f; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1000, 1100, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1000, 1100), 0, 0); tex.Apply();
            File.WriteAllBytes($"{OutDir}/shot_{name}.png", tex.EncodeToPNG());
            if (name == "front") { lt.shadows = LightShadows.None; cam.Render(); tex.ReadPixels(new Rect(0, 0, 1000, 1100), 0, 0); tex.Apply(); File.WriteAllBytes($"{OutDir}/shot_front_noshadow.png", tex.EncodeToPNG()); lt.shadows = LightShadows.Soft; }
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
        RenderSettings.ambientMode = amb.ambientMode; RenderSettings.ambientLight = amb.ambientLight;
        Object.DestroyImmediate(inst); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
        Debug.Log("[hero head] pictures in " + OutDir);
    }

    /// <summary>His arms and waist only, without the game (owner, 8 Dec 2026: "test the parts being changed by eye, not the
    /// whole game"): the desert shirt long and rolled, from his side, front, three-quarters and back, chest to knee, under
    /// a plain light: ../hero_head/arm_{long|rolled}_{view}.png and the forearm close up, arm_rolled_forearm.png.
    /// Prints the arm's measures (the same pass as the game's: SoldierUniform.Dress).</summary>
    [MenuItem("Tools/Hero: arm and waist pictures")]
    public static void ArmShots()
    {
        Bind();
        Directory.CreateDirectory(OutDir);
        var camGo = new GameObject("cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 22; cam.nearClipPlane = 0.05f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.80f, 0.79f);
        var lightGo = new GameObject("sun"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 1.2f; lt.color = Color.white; lt.shadows = LightShadows.Soft;
        var amb = (RenderSettings.ambientMode, RenderSettings.ambientLight);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.60f, 0.60f, 0.61f);
        foreach (bool rolled in new[] { false, true })
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
            var anim = inst.GetComponentInChildren<Animator>();
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) if (t.name == "Rifle" || t.name == "Sniper" || t.name == "Knife" || t.name == "Launcher" || t.name == "PKM") t.gameObject.SetActive(false);
            SoldierUniform.Dress(anim.gameObject, SoldierUniform.Hero, rolled);
            var chest = anim.GetBoneTransform(HumanBodyBones.Chest); var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            // the arms let down to his sides, as he stands in the owner's picture (the prefab is in its bind pose, arms out;
            // seen from his side the arm stood in front of the lens)
            foreach (var (bone, s) in new[] { (HumanBodyBones.RightUpperArm, 1f), (HumanBodyBones.LeftUpperArm, -1f) })
            {
                var ua = anim.GetBoneTransform(bone); var la = anim.GetBoneTransform(bone == HumanBodyBones.RightUpperArm ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm); if (!ua || !la) continue;
                var now = (la.position - ua.position).normalized; var want = (inst.transform.right * s * 0.30f - Vector3.up * 0.95f + inst.transform.forward * 0.04f).normalized;
                ua.rotation = Quaternion.FromToRotation(now, want) * ua.rotation;
            }
            var fa = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Vector3 c = Vector3.Lerp(chest.position, hips.position, 0.55f), f = inst.transform.forward, r = inst.transform.right;
            var views = new System.Collections.Generic.List<(string, Vector3, Vector3, float)> { ("side", r, c, 2.6f), ("front", f, c, 2.6f), ("three", (f + r).normalized, c, 2.6f), ("back", -f, c, 2.6f) };
            if (fa) { var ua = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); views.Add(("arm", (r + f * 0.25f).normalized, Vector3.Lerp(ua.position, anim.GetBoneTransform(HumanBodyBones.RightHand).position, 0.5f), 1.6f)); views.Add(("armfront", (f + r * 0.15f).normalized, Vector3.Lerp(ua.position, anim.GetBoneTransform(HumanBodyBones.RightHand).position, 0.5f), 1.6f)); }
            foreach (var (name, dir, at, dist) in views)
            {
                cam.transform.position = at + dir * dist + Vector3.up * 0.05f; cam.transform.LookAt(at);
                lightGo.transform.rotation = Quaternion.LookRotation(-(dir + Vector3.up * 0.5f + Vector3.Cross(Vector3.up, dir) * 0.4f).normalized);
                var rt = new RenderTexture(900, 1100, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.aspect = 900f / 1100f; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(900, 1100, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 900, 1100), 0, 0); tex.Apply();
                File.WriteAllBytes($"{OutDir}/arm_{(rolled ? "rolled" : "long")}_{name}.png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            }
            Object.DestroyImmediate(inst);
        }
        RenderSettings.ambientMode = amb.ambientMode; RenderSettings.ambientLight = amb.ambientLight;
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
        Debug.Log($"[hero arms] forearm: {SoldierUniform.ForearmInfo} {SoldierUniform.ForearmSlices} | upper arm: {SoldierUniform.UpperArmInfo} | wrist: {SoldierUniform.WristInfo} | pictures in {OutDir}");
    }

    /// <summary>The head's material on its own texture, once Tools/hero_head.py has painted it.</summary>
    [MenuItem("Tools/Hero head: use its texture")]
    public static void Bind()
    {
        AssetDatabase.Refresh();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/PlayerHead_Albedo.png");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/PlayerBody.mat");
        if (!tex || !mat) { Debug.Log("[hero head] PlayerHead_Albedo.png is not painted yet (python Tools/hero_head.py), or no material"); return; }
        var imp = (TextureImporter)AssetImporter.GetAtPath(Dir + "/PlayerHead_Albedo.png");
        if (imp && (imp.maxTextureSize != Size || !imp.mipmapEnabled || imp.anisoLevel != 4 || imp.alphaSource != TextureImporterAlphaSource.FromInput || imp.alphaIsTransparency))
        { imp.maxTextureSize = Size; imp.mipmapEnabled = true; imp.anisoLevel = 4; imp.sRGBTexture = true; imp.alphaSource = TextureImporterAlphaSource.FromInput; imp.alphaIsTransparency = false; imp.SaveAndReimport(); }
        mat.SetTexture("_BaseMap", tex); mat.SetTexture("_MainTex", tex);
        // the texture's alpha is how smooth each texel is (skin 0.3, hair 0.2, lips and eyes wet): no one sheen over all of him
        mat.SetFloat("_SmoothnessTextureChannel", 1); mat.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A"); mat.SetFloat("_Smoothness", 1f);
        mat.SetColor("_SpecColor", new Color(0.2f, 0.2f, 0.2f)); mat.SetFloat("_SpecularHighlights", 1); mat.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
        const string nPath = Dir + "/PlayerHead_Normal.png";
        var nImp = AssetImporter.GetAtPath(nPath) as TextureImporter;
        if (nImp)
        {
            if (nImp.textureType != TextureImporterType.NormalMap || nImp.maxTextureSize != Size) { nImp.textureType = TextureImporterType.NormalMap; nImp.maxTextureSize = Size; nImp.mipmapEnabled = true; nImp.anisoLevel = 4; nImp.SaveAndReimport(); }
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nPath)); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP");
        }
        // the skin's own fine relief, close up: a small picture repeated over his face (Tools/hero_skin_detail.py), through
        // the mask Tools/hero_head.py writes (skin only). One tile is 14 mm of skin: the head's texture is Size texels of
        // 0.42 mm, so it repeats 61 times across it.
        const string dn = Dir + "/PlayerHead_DetailNormal.png", da = Dir + "/PlayerHead_DetailAlbedo.png", dk = Dir + "/PlayerHead_DetailMask.png";
        if (File.Exists(dn) && File.Exists(da) && File.Exists(dk))
        {
            foreach (var (path, normal, srgb) in new[] { (dn, true, false), (da, false, false), (dk, false, false) })
            {
                var di = (TextureImporter)AssetImporter.GetAtPath(path); if (!di) continue;
                var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (di.textureType != want || di.sRGBTexture != srgb || !di.mipmapEnabled || di.wrapMode != (path == dk ? TextureWrapMode.Clamp : TextureWrapMode.Repeat) || di.anisoLevel != 4)
                { di.textureType = want; di.sRGBTexture = srgb; di.mipmapEnabled = true; di.anisoLevel = 4; di.wrapMode = path == dk ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; di.alphaSource = TextureImporterAlphaSource.FromInput; di.SaveAndReimport(); }
            }
            float tiles = Size * 0.00042f / 0.014f;
            mat.SetTexture("_DetailNormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dn)); mat.SetTexture("_DetailAlbedoMap", AssetDatabase.LoadAssetAtPath<Texture2D>(da)); mat.SetTexture("_DetailMask", AssetDatabase.LoadAssetAtPath<Texture2D>(dk));
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(tiles, tiles)); mat.SetFloat("_DetailNormalMapScale", 0.7f); mat.SetFloat("_DetailAlbedoMapScale", 1f);
            mat.EnableKeyword("_DETAIL_MULX2"); mat.DisableKeyword("_DETAIL_SCALED");
            Debug.Log($"[hero head] skin detail: {tiles:F0} tiles across the head's texture, relief x0.7");
        }
        // his skin skips the scene's screen-space occlusion (it halved his face and speckled it); every other property is URP Lit's
        mat.SetColor("_BaseColor", new Color(0.86f, 0.86f, 0.86f));   // the occlusion used to take this much and more off him
        var skin = Shader.Find("Benghazi/HeroSkin"); if (skin && mat.shader != skin) { int q = mat.renderQueue; mat.shader = skin; mat.renderQueue = q; }
        EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        Debug.Log("[hero head] PlayerBody.mat draws PlayerHead_Albedo.png");
    }
    /// <summary>The mesh as numbers, for looking at it outside Unity: ../hero_head/dump.bin (per vertex x y z nx ny nz, then per submesh its triangles).</summary>
    public static void Dump()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBody.asset"); var v = mesh.vertices; var n = mesh.normals;
        using (var w = new BinaryWriter(File.Create(OutDir + "/dump.bin")))
        {
            w.Write(v.Length); w.Write(mesh.subMeshCount);
            for (int i = 0; i < v.Length; i++) { w.Write(v[i].x); w.Write(v[i].y); w.Write(v[i].z); w.Write(n[i].x); w.Write(n[i].y); w.Write(n[i].z); }
            for (int s = 0; s < mesh.subMeshCount; s++) { var t = mesh.GetTriangles(s); w.Write(t.Length); foreach (int i in t) w.Write(i); }
        }
        Debug.Log("[hero head] dump: " + v.Length + " vertices, " + mesh.subMeshCount + " submeshes");
    }
}
