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
}
