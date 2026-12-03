// Is the SVD stock's thumbhole open? Builds the rifle and shoots rays across the stock (along x) through points in
// the opening and in the wood. Log only.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod SvdProbe.Run
using UnityEngine;

public static class SvdProbe
{
    public static void Run()
    {
        var holder = new GameObject("probe").transform;
        var g = GunFactory.Svd(holder, false);
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.name.Contains("stock") && !mf.name.Contains("cheek")) continue;
            var mesh = mf.sharedMesh; var v = mesh.vertices; var t = mesh.triangles; var M = mf.transform.localToWorldMatrix;
            var inv = g.worldToLocalMatrix;
            Debug.Log($"[svd] {mf.name}: {v.Length} vertices, {t.Length / 3} triangles");
            foreach (var p in new[] { new Vector2(-0.26f, -0.03f), new Vector2(-0.20f, -0.05f), new Vector2(-0.33f, 0.0f), new Vector2(-0.408f, -0.04f), new Vector2(-0.26f, 0.03f), new Vector2(-0.26f, -0.09f) })
            {
                int hits = 0;
                var o = g.TransformPoint(new Vector3(-1f, p.y, p.x)); var dir = g.TransformDirection(Vector3.right);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 A = M.MultiplyPoint3x4(v[t[i]]), B = M.MultiplyPoint3x4(v[t[i + 1]]), C = M.MultiplyPoint3x4(v[t[i + 2]]);
                    var e1 = B - A; var e2 = C - A; var pv = Vector3.Cross(dir, e2); float det = Vector3.Dot(e1, pv);
                    if (Mathf.Abs(det) < 1e-12f) continue; float iv = 1f / det; var tv = o - A;
                    float u = Vector3.Dot(tv, pv) * iv; if (u < 0 || u > 1) continue;
                    var qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(dir, qv) * iv; if (w < 0 || u + w > 1) continue;
                    if (Vector3.Dot(e2, qv) * iv > 0) hits++;
                }
                Debug.Log($"[svd]   across at z {p.x:F3} y {p.y:F3}: {hits} faces");
            }
        }
        Object.DestroyImmediate(holder.gameObject);
    }
}
