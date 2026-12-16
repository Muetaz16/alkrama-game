using System.IO; using System.Linq; using UnityEditor; using UnityEngine;
// Reads only: the hero's body and head written out as plain numbers for the shaping tools (Tools/hero_arms.py, Tools/hero_hair.py).
public static class MeshDump
{
    public static void Run()
    {
        const string dir = "D:/Alkarama/gfx_work/dump/"; Directory.CreateDirectory(dir);
        foreach (var (p, n) in new[] { ("Assets/Benghazi/Characters/Player/PlayerBodyHero.asset", "body"), ("Assets/Benghazi/Characters/Player/PlayerBodyFP.asset", "fp"), ("Assets/Benghazi/Resources/Heads/head_hero_0_main.asset", "head") })
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(p); if (!m) { Debug.Log($"[dump] no {p}"); continue; }
            using var w = new BinaryWriter(File.Create(dir + n + ".bin"));
            var v = m.vertices; var nn = m.normals; var uv = m.uv; var t = m.triangles; var bw = m.boneWeights; var bp = m.bindposes;
            w.Write(v.Length); w.Write(t.Length); w.Write(bp.Length); w.Write(m.blendShapeCount); w.Write(bw.Length);
            foreach (var x in v) { w.Write(x.x); w.Write(x.y); w.Write(x.z); } foreach (var x in nn) { w.Write(x.x); w.Write(x.y); w.Write(x.z); } foreach (var x in uv) { w.Write(x.x); w.Write(x.y); }
            foreach (var x in t) w.Write(x);
            foreach (var b in bw) { w.Write(b.boneIndex0); w.Write(b.boneIndex1); w.Write(b.boneIndex2); w.Write(b.boneIndex3); w.Write(b.weight0); w.Write(b.weight1); w.Write(b.weight2); w.Write(b.weight3); }
            foreach (var b in bp) for (int i = 0; i < 16; i++) w.Write(b.inverse[i]);
            for (int s = 0; s < m.blendShapeCount; s++) { var d = new Vector3[v.Length]; m.GetBlendShapeFrameVertices(s, 0, d, null, null); foreach (var x in d) { w.Write(x.x); w.Write(x.y); w.Write(x.z); } }
            var names = new System.Text.StringBuilder(); for (int s = 0; s < m.blendShapeCount; s++) names.AppendLine("shape " + m.GetBlendShapeName(s));
            var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath); var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh == m);
            if (smr) foreach (var b in smr.bones) names.AppendLine("bone " + (b ? b.name : "-")); PrefabUtility.UnloadPrefabContents(root);
            File.WriteAllText(dir + n + ".txt", names.ToString()); Debug.Log($"[dump] {n}: {v.Length} points, {t.Length / 3} triangles, {m.blendShapeCount} shapes, sub {m.subMeshCount}");
        }
    }
}
