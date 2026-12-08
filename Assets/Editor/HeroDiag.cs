using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// Lists what is wrong with the triangles of the hero's head near a point (batch: -executeMethod HeroDiag.Bridge).
public static class HeroDiag
{
    public static void Bridge()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals; var tri = mesh.GetTriangles(0);
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var U = Vector3.up; var F = Vector3.Cross(L, U).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var sb = new StringBuilder();
        sb.AppendLine($"submesh 0: {tri.Length / 3} triangles, {V.Length} vertices");
        int flipped = 0, thin = 0, shown = 0;
        for (int t = 0; t < tri.Length; t += 3)
        {
            Vector3 a = V[tri[t]], b = V[tri[t + 1]], c = V[tri[t + 2]]; var cen = (a + b + c) / 3 - E0;
            float A = Vector3.Dot(cen, L), H = Vector3.Dot(cen, U), D = Vector3.Dot(cen, F);
            if (Mathf.Abs(A) > 0.020f || H > 0.010f || H < -0.016f || D < -0.005f) continue;
            var fn = Vector3.Cross(b - a, c - a); float area = fn.magnitude * 0.5f; fn = fn / Mathf.Max(fn.magnitude, 1e-20f);
            var vn = (N[tri[t]] + N[tri[t + 1]] + N[tri[t + 2]]).normalized; float dot = Vector3.Dot(fn, vn);
            float spread = Mathf.Min(Vector3.Dot(N[tri[t]], N[tri[t + 1]]), Vector3.Dot(N[tri[t + 1]], N[tri[t + 2]]), Vector3.Dot(N[tri[t]], N[tri[t + 2]]));
            float longest = Mathf.Max((b - a).magnitude, (c - b).magnitude, (a - c).magnitude);
            bool bad = dot < 0.5f || spread < 0.5f || Vector3.Dot(fn, F) < -0.1f;
            if (dot < 0) flipped++; if (area < 1e-9f) thin++;
            if (bad && shown < 60) { shown++; sb.AppendLine($"tri {t / 3}: A {A * 1000:F1} H {H * 1000:F1} D {D * 1000:F1} mm; face.vertexNormal {dot:F2}; normals agree {spread:F2}; faces forward {Vector3.Dot(fn, F):F2}; area {area * 1e6f:F2} mm2; longest {longest * 1000:F2} mm"); }
        }
        sb.AppendLine($"flipped {flipped}, zero-area {thin}, listed {shown}");
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/diag_bridge.txt", sb.ToString());
        Debug.Log("[hero diag] " + sb.Length + " chars written");
    }

    /// The outline of the back of his neck down its middle: how far back the surface stands at each height.
    // The front of his face as numbers, for drawing outside Unity: every point of the head's piece in front of his ears
    // (place in the head's own frame, normal, tangent, uv) and its triangles.
    public static void FaceDump()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals; var T = mesh.tangents; var uv = mesh.uv; var tri = mesh.GetTriangles(0);
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var U = Vector3.up; var F = Vector3.Cross(L, U).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var ci = System.Globalization.CultureInfo.InvariantCulture; var map = new System.Collections.Generic.Dictionary<int, int>(); var sv = new StringBuilder(); var st = new StringBuilder();
        string R(Vector3 q) => string.Format(ci, "{0:F6} {1:F6} {2:F6}", Vector3.Dot(q, L), Vector3.Dot(q, U), Vector3.Dot(q, F));
        for (int t = 0; t < tri.Length; t += 3)
        {
            var cen = (V[tri[t]] + V[tri[t + 1]] + V[tri[t + 2]]) / 3 - E0; if (Vector3.Dot(cen, F) < -0.03f || Vector3.Dot(cen, U) < -0.10f) continue;
            for (int e = 0; e < 3; e++) { int i = tri[t + e]; if (!map.ContainsKey(i)) { map[i] = map.Count; var tg = T.Length > 0 ? (Vector3)T[i] : Vector3.zero; sv.AppendLine(R(V[i] - E0) + " " + R(N[i]) + " " + R(tg) + string.Format(ci, " {0:F6} {1:F6} {2:F1}", uv[i].x, uv[i].y, T.Length > 0 ? T[i].w : 0f)); } }
            st.AppendLine(map[tri[t]] + " " + map[tri[t + 1]] + " " + map[tri[t + 2]]);
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/face_v.txt", sv.ToString()); System.IO.File.WriteAllText("D:/Alkarama/hero_head/face_t.txt", st.ToString());
        Debug.Log("[hero diag] face dump: " + map.Count + " points, tangents " + T.Length);
    }

    // The back of his neck as numbers, every piece of the mesh (the piece's number last on each triangle's line).
    public static void BackDump()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals; var T = mesh.tangents; var uv = mesh.uv;
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var U = Vector3.up; var F = Vector3.Cross(L, U).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var ci = System.Globalization.CultureInfo.InvariantCulture; var map = new System.Collections.Generic.Dictionary<int, int>(); var sv = new StringBuilder(); var st = new StringBuilder();
        string R(Vector3 q) => string.Format(ci, "{0:F6} {1:F6} {2:F6}", Vector3.Dot(q, L), Vector3.Dot(q, U), Vector3.Dot(q, F));
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            var tri = mesh.GetTriangles(sub);
            for (int t = 0; t < tri.Length; t += 3)
            {
                var cen = (V[tri[t]] + V[tri[t + 1]] + V[tri[t + 2]]) / 3 - E0; float hh = Vector3.Dot(cen, U); if (Vector3.Dot(cen, F) > -0.03f || hh < -0.14f || hh > -0.02f || Mathf.Abs(Vector3.Dot(cen, L)) > 0.09f) continue;
                for (int e = 0; e < 3; e++) { int i = tri[t + e]; if (!map.ContainsKey(i)) { map[i] = map.Count; sv.AppendLine(R(V[i] - E0) + " " + R(N[i]) + " " + R((Vector3)T[i]) + string.Format(ci, " {0:F6} {1:F6} {2:F1}", uv[i].x, uv[i].y, T[i].w)); } }
                st.AppendLine(map[tri[t]] + " " + map[tri[t + 1]] + " " + map[tri[t + 2]] + " " + sub);
            }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/back_v.txt", sv.ToString()); System.IO.File.WriteAllText("D:/Alkarama/hero_head/back_t.txt", st.ToString());
        Debug.Log("[hero diag] back dump: " + map.Count + " points");
    }

    // His arms as numbers (bind pose: they run out along x): every point beyond 30 cm from his middle - place, normal, uv, and which piece.
    public static void ClothMats()
    {
        var sb = new StringBuilder();
        foreach (var g in AssetDatabase.FindAssets("t:Material Ch15"))
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var m = o as Material; if (!m) continue; sb.AppendLine(path + " :: " + m.name + " shader " + m.shader.name + " keywords " + string.Join(",", m.shaderKeywords));
                foreach (var n in m.GetTexturePropertyNames()) { var t = m.GetTexture(n); if (t) sb.AppendLine("   " + n + " = " + t.name); }
                foreach (var n in new[] { "_Smoothness", "_Metallic", "_OcclusionStrength", "_BumpScale", "_WorkflowMode", "_SmoothnessTextureChannel" }) if (m.HasProperty(n)) sb.AppendLine("   " + n + " = " + m.GetFloat(n));
                if (m.HasProperty("_SpecColor")) sb.AppendLine("   _SpecColor = " + m.GetColor("_SpecColor"));
            }
        }
        Debug.Log("[cloth mats] " + sb);
    }
    public static void PelvisDump()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals; var uv = mesh.uv; var bw = mesh.boneWeights; var ci = System.Globalization.CultureInfo.InvariantCulture;
        var map = new System.Collections.Generic.Dictionary<int, int>(); var sv = new StringBuilder(); var st = new StringBuilder();
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            var tri = mesh.GetTriangles(sub);
            for (int t = 0; t < tri.Length; t += 3)
            {
                var c = (V[tri[t]] + V[tri[t + 1]] + V[tri[t + 2]]) / 3; if (Mathf.Abs(c.x) > 0.26f || c.y < 0.70f || c.y > 1.15f) continue;
                for (int e = 0; e < 3; e++) { int i = tri[t + e]; if (!map.ContainsKey(i)) { map[i] = map.Count; var w = bw[i]; sv.AppendLine(string.Format(ci, "{0:F6} {1:F6} {2:F6} {3:F5} {4:F5} {5:F5} {6:F6} {7:F6} {8} {9:F3} {10} {11:F3}", V[i].x, V[i].y, V[i].z, N[i].x, N[i].y, N[i].z, uv[i].x, uv[i].y, w.boneIndex0, w.weight0, w.boneIndex1, w.weight1)); } }
                st.AppendLine(map[tri[t]] + " " + map[tri[t + 1]] + " " + map[tri[t + 2]] + " " + sub);
            }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/pel_v.txt", sv.ToString()); System.IO.File.WriteAllText("D:/Alkarama/hero_head/pel_t.txt", st.ToString());
        var names = new StringBuilder(); var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Benghazi/Characters/Player/Player.prefab");
        if (go) { var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(); if (smr) for (int k = 0; k < smr.bones.Length; k++) names.AppendLine(k + " " + smr.bones[k].name); }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/bones.txt", names.ToString());
        Debug.Log("[pelvis dump] " + map.Count + " points");
    }
    public static void ElbowWeights()
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Benghazi/Characters/Player/Player.prefab");
        foreach (var path in new[] { "Assets/Benghazi/Characters/Player/PlayerBodyCoarse.asset", "Assets/Benghazi/Characters/Player/PlayerBody.asset" })
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); var V = mesh.vertices; var bw = mesh.boneWeights; var sb = new StringBuilder(path + " bones " + mesh.bindposes.Length + ":");
            for (int i = 0; i < V.Length; i++) { var q = V[i]; if (q.x < 0.42f || q.x > 0.50f || q.z < -0.02f) continue; var w = bw[i]; sb.Append(System.Environment.NewLine + string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F3} {1:F3} {2:F3}  {3}:{4:F2} {5}:{6:F2} {7}:{8:F2}", q.x, q.y, q.z, w.boneIndex0, w.weight0, w.boneIndex1, w.weight1, w.boneIndex2, w.weight2)); }
            Debug.Log("[elbow weights] " + sb);
        }
    }
    /// The right wrist in the hand's own frame (along the hand, across the palm, through it; cm), every point from 14 cm
    /// behind the wrist to 6 cm past it: its weights on the hand and the forearm, its welded shell and its uv
    /// (batch: -executeMethod HeroDiag.WristShells -> ../hero_head/wrist_v.txt, wrist_t.txt).
    public static void WristShells()
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        var an = inst.GetComponentInChildren<Animator>(); SkinnedMeshRenderer r = null;
        foreach (var x in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (x.sharedMesh && x.sharedMesh.name.StartsWith("PlayerBody")) { r = x; break; }
        var mesh = r.sharedMesh; var bones = r.bones; var bind = mesh.bindposes; var v = mesh.vertices; var bw = mesh.boneWeights; var uv = mesh.uv;
        int Ix(HumanBodyBones b) { var t = an.GetBoneTransform(b); return t ? System.Array.IndexOf(bones, t) : -1; }
        int hi = Ix(HumanBodyBones.RightHand), mi = Ix(HumanBodyBones.RightMiddleProximal), ii = Ix(HumanBodyBones.RightIndexProximal), li = Ix(HumanBodyBones.RightLittleProximal), fi = Ix(HumanBodyBones.RightLowerArm);
        var H = bind[hi]; Vector3 InHand(int bi) => H.MultiplyPoint3x4(bind[bi].inverse.MultiplyPoint3x4(Vector3.zero));
        Vector3 pm = InHand(mi); float u = pm.magnitude / 0.095f; Vector3 Ax = pm.normalized, S = Vector3.ProjectOnPlane(InHand(ii) - InHand(li), Ax).normalized, Nn = Vector3.Cross(Ax, S);
        var hand = new System.Collections.Generic.HashSet<int>(); for (int k = 0; k < bones.Length; k++) if (bones[k] && bones[k].IsChildOf(bones[hi])) hand.Add(k);
        float Wset(BoneWeight w, System.Func<int, bool> f) => (f(w.boneIndex0) ? w.weight0 : 0) + (f(w.boneIndex1) ? w.weight1 : 0) + (f(w.boneIndex2) ? w.weight2 : 0) + (f(w.boneIndex3) ? w.weight3 : 0);
        var ci = System.Globalization.CultureInfo.InvariantCulture; var map = new System.Collections.Generic.Dictionary<int, int>(); var sv = new StringBuilder(); var st = new StringBuilder();
        var A = new Vector3[v.Length]; for (int k = 0; k < v.Length; k++) { var p = H.MultiplyPoint3x4(v[k]) / u; A[k] = new Vector3(Vector3.Dot(p, Ax), Vector3.Dot(p, S), Vector3.Dot(p, Nn)) * 100f; }
        bool In(int k) => A[k].x > -14f && A[k].x < 6f && new Vector2(A[k].y, A[k].z).magnitude < 9f;
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            var tri = mesh.GetTriangles(sub);
            for (int t = 0; t < tri.Length; t += 3)
            {
                if (!In(tri[t]) || !In(tri[t + 1]) || !In(tri[t + 2])) continue;
                for (int e = 0; e < 3; e++) { int i = tri[t + e]; if (!map.ContainsKey(i)) { map[i] = map.Count; var w = bw[i]; sv.AppendLine(string.Format(ci, "{0:F3} {1:F3} {2:F3} {3:F3} {4:F3} {5:F5} {6:F5} {7}", A[i].x, A[i].y, A[i].z, Wset(w, b => hand.Contains(b)), Wset(w, b => b == fi), uv[i].x, uv[i].y, i)); } }
                st.AppendLine(map[tri[t]] + " " + map[tri[t + 1]] + " " + map[tri[t + 2]] + " " + sub);
            }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/wrist_v.txt", sv.ToString()); System.IO.File.WriteAllText("D:/Alkarama/hero_head/wrist_t.txt", st.ToString());
        Object.DestroyImmediate(inst);
        Debug.Log($"[hero diag] wrist: {map.Count} points, unit {u:F4}");
    }

    public static void ArmDump()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals; var uv = mesh.uv; var ci = System.Globalization.CultureInfo.InvariantCulture;
        var map = new System.Collections.Generic.Dictionary<int, int>(); var sv = new StringBuilder(); var st = new StringBuilder();
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            var tri = mesh.GetTriangles(sub);
            for (int t = 0; t < tri.Length; t += 3)
            {
                var c = (V[tri[t]] + V[tri[t + 1]] + V[tri[t + 2]]) / 3; if (Mathf.Abs(c.x) < 0.30f || Mathf.Abs(c.x) > 0.70f) continue;
                for (int e = 0; e < 3; e++) { int i = tri[t + e]; if (!map.ContainsKey(i)) { map[i] = map.Count; sv.AppendLine(string.Format(ci, "{0:F6} {1:F6} {2:F6} {3:F5} {4:F5} {5:F5} {6:F6} {7:F6}", V[i].x, V[i].y, V[i].z, N[i].x, N[i].y, N[i].z, uv[i].x, uv[i].y)); } }
                st.AppendLine(map[tri[t]] + " " + map[tri[t + 1]] + " " + map[tri[t + 2]] + " " + sub);
            }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/arm_v.txt", sv.ToString()); System.IO.File.WriteAllText("D:/Alkarama/hero_head/arm_t.txt", st.ToString());
        Debug.Log("[hero diag] arm dump: " + map.Count + " points");
    }

    public static void Nape()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals;
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var U = Vector3.up; var F = Vector3.Cross(L, U).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var sb = new StringBuilder(); var onHead = new bool[V.Length]; foreach (int i in mesh.GetTriangles(0)) onHead[i] = true;
        for (float a0 = -0.03f; a0 <= 0.031f; a0 += 0.03f)
        {
            sb.AppendLine($"A {a0 * 1000:F0} mm:  H, D (mm), normal up, on the head's own part");
            var pts = Enumerable.Range(0, V.Length).Where(i => { var q = V[i] - E0; return Mathf.Abs(Vector3.Dot(q, L) - a0) < 0.004f && Vector3.Dot(q, F) < -0.07f && Vector3.Dot(q, U) < -0.05f && Vector3.Dot(q, U) > -0.26f && Vector3.Dot(N[i], F) < -0.2f; })
                .Select(i => (h: Vector3.Dot(V[i] - E0, U), d: Vector3.Dot(V[i] - E0, F), nu: Vector3.Dot(N[i], U), hd: onHead[i])).OrderByDescending(p => p.h).ToList();
            for (float h = -0.05f; h > -0.26f; h -= 0.005f) { var band = pts.Where(p => p.h <= h && p.h > h - 0.005f).ToList(); if (band.Count == 0) continue; sb.AppendLine($"  {h * 1000:F0}: D {band.Min(p => p.d) * 1000:F1} .. {band.Max(p => p.d) * 1000:F1}, up {band.Average(p => p.nu):F2}, n {band.Count}, head {band.Count(p => p.hd)}"); }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/diag_nape.txt", sb.ToString());
    }

    public static void NapeRaw()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var N = mesh.normals; var uv = mesh.uv;
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var U = Vector3.up; var F = Vector3.Cross(L, U).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var sb = new StringBuilder();
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            var tri = mesh.GetTriangles(sm); var seen = new System.Collections.Generic.HashSet<int>(tri);
            var pts = seen.Where(i => { var q = V[i] - E0; float a = Vector3.Dot(q, L), h = q.y, d = Vector3.Dot(q, F); return Mathf.Abs(a - 0.012f) < 0.0025f && d < -0.10f && h < -0.085f && h > -0.118f; }).OrderByDescending(i => V[i].y).ToList();
            sb.AppendLine($"submesh {sm}: {pts.Count} points");
            foreach (int i in pts.Take(70)) { var q = V[i] - E0; sb.AppendLine($"  H {q.y * 1000:F1} D {Vector3.Dot(q, F) * 1000:F2} A {Vector3.Dot(q, L) * 1000:F1} nUp {N[i].y:F2} nBack {-Vector3.Dot(N[i], F):F2} uv {uv[i].x:F3} {uv[i].y:F3}"); }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/diag_naperaw.txt", sb.ToString());
    }

    /// Points of his head that stand in one place but are bound to the bones differently: they part when he is posed.
    public static void Weights()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var bw = mesh.boneWeights;
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var F = Vector3.Cross(L, Vector3.up).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var sb = new StringBuilder(); var groups = new System.Collections.Generic.Dictionary<Vector3Int, System.Collections.Generic.List<int>>();
        for (int i = 0; i < V.Length; i++) { var k = Vector3Int.RoundToInt(V[i] * 20000f); if (!groups.TryGetValue(k, out var l)) groups[k] = l = new System.Collections.Generic.List<int>(); l.Add(i); }
        float W(BoneWeight b, int bone) => (b.boneIndex0 == bone ? b.weight0 : 0) + (b.boneIndex1 == bone ? b.weight1 : 0) + (b.boneIndex2 == bone ? b.weight2 : 0) + (b.boneIndex3 == bone ? b.weight3 : 0);
        int bad = 0; var hist = new int[30];
        foreach (var g in groups.Values)
        {
            if (g.Count < 2) continue; float worst = 0;
            for (int x = 1; x < g.Count; x++) { var a = bw[g[0]]; var b = bw[g[x]]; foreach (int bone in new[] { a.boneIndex0, a.boneIndex1, a.boneIndex2, a.boneIndex3, b.boneIndex0, b.boneIndex1, b.boneIndex2, b.boneIndex3 }) worst = Mathf.Max(worst, Mathf.Abs(W(a, bone) - W(b, bone))); }
            if (worst < 0.02f) continue; bad++;
            var q = V[g[0]] - E0; float h = q.y; int bin = Mathf.Clamp((int)(-h * 100), 0, 29); hist[bin]++;
            if (bad <= 40) sb.AppendLine($"  A {Vector3.Dot(q, L) * 1000:F0} H {h * 1000:F0} D {Vector3.Dot(q, F) * 1000:F0}: weights differ by {worst:F2} ({g.Count} points; bones {bw[g[0]].boneIndex0}:{bw[g[0]].weight0:F2} {bw[g[0]].boneIndex1}:{bw[g[0]].weight1:F2} | {bw[g[1]].boneIndex0}:{bw[g[1]].weight0:F2} {bw[g[1]].boneIndex1}:{bw[g[1]].weight1:F2})");
        }
        sb.Insert(0, $"places where coincident points are bound differently: {bad}; by cm under his eyes: {string.Join(" ", hist)}" + System.Environment.NewLine);
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/diag_weights.txt", sb.ToString());
    }

    /// How the back of his neck is bound to the bones, down its middle and 3 cm to each side.
    public static void NapeWeights()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBody.asset");
        var V = mesh.vertices; var bw = mesh.boneWeights;
        Vector3 e1 = new Vector3(0.0032f, 1.6860f, 0.1036f), e2 = new Vector3(-0.0506f, 1.6863f, 0.0751f);
        var L = e1 - e2; L.y = 0; L.Normalize(); var F = Vector3.Cross(L, Vector3.up).normalized; if (F.z < 0) F = -F; var E0 = (e1 + e2) / 2;
        var sb = new StringBuilder(); var head = new System.Collections.Generic.HashSet<int>(mesh.GetTriangles(0));
        foreach (float a0 in new[] { -0.03f, 0f, 0.03f })
        {
            sb.AppendLine($"A {a0 * 1000:F0} mm");
            foreach (int i in head.Where(i => { var q = V[i] - E0; return Mathf.Abs(Vector3.Dot(q, L) - a0) < 0.0025f && Vector3.Dot(q, F) < -0.09f && q.y < -0.06f && q.y > -0.14f; }).OrderByDescending(i => V[i].y))
            { var b = bw[i]; sb.AppendLine($"  H {(V[i] - E0).y * 1000:F1}: {b.boneIndex0}:{b.weight0:F2} {b.boneIndex1}:{b.weight1:F2} {b.boneIndex2}:{b.weight2:F2}"); }
        }
        System.IO.File.WriteAllText("D:/Alkarama/hero_head/diag_napeweights.txt", sb.ToString());
    }
}
