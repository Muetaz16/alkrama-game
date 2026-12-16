using System.Collections.Generic; using System.IO; using UnityEditor; using UnityEngine;
// THE HERO'S LEAN ARMS PUT ON HIS BODY (owner, 16 Dec 2026). Tools/hero_arms.py works the new places out (deltoid, biceps,
// triceps, forearm; see there) from what MeshDump wrote; this puts them on PlayerBodyHero.asset: the points and normals of the
// base and the BDULongForearm shape. Triangles, bones, weights, bind poses and every other shape are untouched.
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroArmsApply.Run
public static class HeroArmsApply
{
    const string Body = "Assets/Benghazi/Characters/Player/PlayerBodyHero.asset", In = "D:/Alkarama/gfx_work/dump/arms.bin";
    public static void Run()
    {
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(Body); int n = m.vertexCount;
        using var r = new BinaryReader(File.OpenRead(In)); if (r.ReadInt32() != n) { Debug.LogError("[arms] made for another body"); return; }
        Vector3[] Read() { var a = new Vector3[n]; for (int i = 0; i < n; i++) a[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); return a; }
        var v = Read(); var fore = Read(); var nn = Read(); var bp = m.bindposes; var bw = m.boneWeights;
        var shapes = new List<(string name, float w, Vector3[] d, Vector3[] dn, Vector3[] dt)>();
        for (int s = 0; s < m.blendShapeCount; s++)
        {
            var d = new Vector3[n]; var dn = new Vector3[n]; var dt = new Vector3[n]; m.GetBlendShapeFrameVertices(s, 0, d, dn, dt); string nm = m.GetBlendShapeName(s);
            shapes.Add((nm, m.GetBlendShapeFrameWeight(s, 0), nm == "BDULongForearm" ? fore : d, dn, dt));
        }
        float most = 0; int moved = 0; var old = m.vertices; for (int i = 0; i < n; i++) { float d = (v[i] - old[i]).magnitude; if (d > 1e-5f) moved++; most = Mathf.Max(most, d); }
        m.vertices = v; m.normals = nn; m.ClearBlendShapes(); foreach (var s in shapes) m.AddBlendShapeFrame(s.name, s.w, s.d, s.dn, s.dt);
        m.RecalculateTangents(); m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        Debug.Log($"[arms] {moved} points moved, most {most * 1000:F0} mm; {m.vertexCount} points, {m.triangles.Length / 3} triangles, {m.bindposes.Length} bones, {m.blendShapeCount} shapes");
        HeroUniformKit.Build();
    }
}
