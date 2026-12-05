using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// A measuring tool (batch mode): the shape of each assault rifle's receiver from its model - the named points, and
// the top line and the left side along the gun - so the optic mounts can be placed on the steel, not in the air or
// through it. Writes D:/Alkarama/rifle_profile.txt.
public static class RifleProfile
{
    public static void Run()
    {
        var sb = new StringBuilder();
        foreach (var res in new[] { "Guns/ak_stein", "Guns/ak74", "Guns/fal", "Guns/g36" })
        {
            var pf = Resources.Load<GameObject>(res);
            if (!pf) { sb.AppendLine($"== {res}: missing"); continue; }
            var go = Object.Instantiate(pf); var root = go.transform; root.position = Vector3.zero; root.rotation = Quaternion.identity; root.localScale = Vector3.one;
            sb.AppendLine($"== {res}");
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                var mf = t.GetComponent<MeshFilter>(); string mb = "";
                if (mf && mf.sharedMesh) { var b = mf.sharedMesh.bounds; var c = root.InverseTransformPoint(t.TransformPoint(b.center)); mb = $" mesh {mf.sharedMesh.vertexCount}v centre {F(c)} size {F(Vector3.Scale(b.size, t.lossyScale))} mats {string.Join(",", System.Array.ConvertAll(t.GetComponent<MeshRenderer>().sharedMaterials, m => m ? m.name : "null"))}"; }
                sb.AppendLine($"  {Path(t, root)} at {F(root.InverseTransformPoint(t.position))}{mb}");
            }
            // the top line (|x| < 0.012) and the left side (lowest x) between two heights, every 2 cm along the gun
            var tops = new float[60]; var left = new float[60]; var leftY = new float[60]; var right = new float[60];
            for (int i = 0; i < 60; i++) { tops[i] = float.NaN; left[i] = float.NaN; right[i] = float.NaN; }
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue; bool mag = false;
                for (var t = mf.transform; t && t != root; t = t.parent) if (t.name == "Magazine") mag = true;
                if (mag) continue;
                foreach (var v0 in mf.sharedMesh.vertices)
                {
                    var v = root.InverseTransformPoint(mf.transform.TransformPoint(v0));
                    int i = Mathf.FloorToInt((v.z + 0.40f) / 0.02f); if (i < 0 || i >= 60) continue;
                    if (Mathf.Abs(v.x) < 0.012f && (float.IsNaN(tops[i]) || v.y > tops[i])) tops[i] = v.y;
                    if (v.y > 0.0f && v.y < 0.2f)
                    {
                        if (float.IsNaN(left[i]) || v.x < left[i]) { left[i] = v.x; leftY[i] = v.y; }
                        if (float.IsNaN(right[i]) || v.x > right[i]) right[i] = v.x;
                    }
                }
            }
            for (int i = 0; i < 60; i++)
                sb.AppendLine($"  z {-0.40f + i * 0.02f + 0.01f:+0.00;-0.00}: top {tops[i]:0.000}  left {left[i]:0.000} (at y {leftY[i]:0.000})  right {right[i]:0.000}");
            Object.DestroyImmediate(go);
        }
        File.WriteAllText("D:/Alkarama/rifle_profile.txt", sb.ToString());
        Debug.Log("[rifleprofile] written");
    }
    static string F(Vector3 v) => $"({v.x:0.000}, {v.y:0.000}, {v.z:0.000})";
    static string Path(Transform t, Transform root) { var s = t.name; while (t.parent && t != root) { t = t.parent; s = t.name + "/" + s; } return s; }
}
