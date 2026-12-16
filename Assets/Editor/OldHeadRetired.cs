using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// (16 Dec 2026, owner: "the old soldier must be deleted; the real one takes his place") The hero body's own head - the old
// soldier's face and hair - taken off its mesh: the triangles whose three points are all of the old head, by the same test
// HeroHeads.AddHeadOff folds them by. Points, weights, bind poses and the other blend shapes are untouched, so the rig, the
// clips and the uniforms are as they were; every man wears a head of CharacterHeads over it.
// The back of his shirt under the collar: HeadOff had folded its cloth away with the old neck (a hole to his skin and the
// inside of his vest, in the third-person camera's face). Behind the neck and below the collar's lower edge the cloth stays.
// (Run on the mesh with its old head on: D:/Alkarama/gfx_work/backup/old_head/PlayerBodyHero.asset, which is also what
//  HeroHeads needs to fit a new bust.)
//   -executeMethod OldHeadRetired.Run
public static class OldHeadRetired
{
    [MenuItem("Tools/Heroes and legends: take the old soldier's head off the body")]
    public static void Run()
    {
        var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Benghazi/Characters/Player/PlayerBodyHero.asset");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Benghazi/Player.prefab");
        SkinnedMeshRenderer smr = null; foreach (var r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh == m) smr = r;
        if (!m || !smr) { Debug.LogError("[old head] no body"); return; }
        int Bone(string n) { for (int i = 0; i < smr.bones.Length; i++) if (smr.bones[i] && smr.bones[i].name.EndsWith(n)) return i; return -1; }
        int hb = Bone("Head"), nb = Bone("Neck"), off = m.GetBlendShapeIndex("HeadOff"); if (hb < 0 || nb < 0 || off < 0) { Debug.LogError($"[old head] head bone {hb}, neck {nb}, HeadOff {off}"); return; }
        var v = m.vertices; var w = m.boneWeights; var d = new Vector3[v.Length]; m.GetBlendShapeFrameVertices(off, 0, d, null, null);

        // ---- the back of the shirt
        var nc = (Vector3)m.bindposes[nb].inverse.GetColumn(3);
        var col = Resources.Load<Mesh>("Uniform/HeroCollarAndPatch"); if (!col) { Debug.LogError("[old head] no collar"); return; }
        var cv = col.vertices; var ct = col.GetTriangles(0); var back = ct.Distinct().Select(i => cv[i]).Where(p => Mathf.Abs(p.x - nc.x) < 0.04f && p.z < nc.z - 0.02f && p.y > nc.y - 0.1f).ToArray();
        float edge = back.Length > 0 ? back.Min(p => p.y) : float.NaN;
        Debug.Log($"[old head] neck {nc:F3}, the collar behind it {back.Length} points, y {edge:F3} .. {(back.Length > 0 ? back.Max(p => p.y) : 0):F3}, z {(back.Length > 0 ? back.Min(p => p.z) : 0):F3}");
        if (float.IsNaN(edge) || edge < nc.y - 0.09f) { Debug.LogError("[old head] the collar's edge was not found: nothing changed"); return; }
        int eased = 0;
        for (int i = 0; i < v.Length; i++)
        {
            if (d[i].sqrMagnitude < 1e-8f) continue;
            float below = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge + 0.004f, edge + 0.018f, v[i].y)), behind = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nc.z - 0.005f, nc.z - 0.03f, v[i].z));
            float k = below * behind; if (k <= 0f) continue; d[i] *= 1f - k; eased++;
        }
        int n = m.blendShapeCount; var names = new string[n]; var frames = new List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[n];
        for (int s = 0; s < n; s++)
        {
            names[s] = m.GetBlendShapeName(s); frames[s] = new();
            for (int f = 0; f < m.GetBlendShapeFrameCount(s); f++)
            {
                var dv = new Vector3[v.Length]; var dn = new Vector3[v.Length]; var dt = new Vector3[v.Length];
                m.GetBlendShapeFrameVertices(s, f, dv, dn, dt); frames[s].Add((m.GetBlendShapeFrameWeight(s, f), s == off ? d : dv, dn, dt));
            }
        }
        m.ClearBlendShapes(); for (int s = 0; s < n; s++) foreach (var f in frames[s]) m.AddBlendShapeFrame(names[s], f.w, f.dv, f.dn, f.dt);

        // ---- the old head
        var old = new bool[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var q = w[i]; float hw = (q.boneIndex0 == hb ? q.weight0 : 0) + (q.boneIndex1 == hb ? q.weight1 : 0) + (q.boneIndex2 == hb ? q.weight2 : 0) + (q.boneIndex3 == hb ? q.weight3 : 0);
            old[i] = (hw > 0.35f || v[i].y > 1.605f) && d[i].sqrMagnitude > 0.015f * 0.015f;
        }
        int gone = 0, left = 0; var bounds = m.bounds;
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var t = m.GetTriangles(s); var keep = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3) if (old[t[i]] && old[t[i + 1]] && old[t[i + 2]]) gone++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); left++; }
            if (keep.Count != t.Length) m.SetTriangles(keep, s, false);
        }
        m.bounds = bounds; EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        Debug.Log($"[old head] {gone} triangles of the old head off {m.name}, {left} left; {eased} points of the shirt's back kept; {m.vertexCount} points, {m.bindposes.Length} bones, {m.blendShapeCount} shapes");
    }
}
