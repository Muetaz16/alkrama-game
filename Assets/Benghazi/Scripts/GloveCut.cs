using System.Collections.Generic;
using UnityEngine;

// The trigger finger out of the glove. Fighters cut the index finger off the glove of the firing hand to feel the
// trigger: the rest of the hand stays gloved, the finger is bare from the middle of its first bone to the tip. Done
// on the soldier's own mesh (a copy, for this soldier only): the triangles of the right index finger beyond the cut
// go to a skin material of their own, a little slimmer than the gloved finger (no glove padding on it), and the
// cut itself is left ragged where the glove's edge runs between the triangles.
public static class GloveCut
{
    static Material skin;
    const string Prefix = "RightHandIndex";

    /// <summary>Cuts the glove on every skinned mesh under root that has the right index finger. Returns how many
    /// triangles turned to skin (0 when there is nothing to cut or the mesh cannot be read).</summary>
    public static int Apply(GameObject root)
    {
        int total = 0;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) total += Apply(smr);
        return total;
    }

    static int Apply(SkinnedMeshRenderer smr)
    {
        var src = smr.sharedMesh; if (!src || !src.isReadable || src.name.EndsWith(" bare index")) return 0;
        var bones = smr.bones; var bp = src.bindposes; if (bones == null || bp == null || bp.Length != bones.Length) return 0;
        // the finger's bones by name (mixamorig:RightHandIndex1 .. 4): 1 the knuckle, 2 the middle joint
        int[] fi = { -1, -1, -1, -1 };
        for (int b = 0; b < bones.Length; b++)
        {
            if (!bones[b]) continue; var n = bones[b].name; int at = n.IndexOf(Prefix); if (at < 0) continue;
            if (int.TryParse(n.Substring(at + Prefix.Length), out int k) && k >= 1 && k <= 4) fi[k - 1] = b;
        }
        if (fi[0] < 0 || fi[1] < 0) return 0;
        Vector3 J(int b) => bp[b].inverse.MultiplyPoint3x4(Vector3.zero);          // a joint where the mesh was bound
        Vector3 k1 = J(fi[0]), k2 = J(fi[1]); Vector3 tipDir = (fi[2] >= 0 ? J(fi[2]) : k2 + (k2 - k1)) - k1;
        Vector3 axis = (k2 - k1).normalized; float bone1 = (k2 - k1).magnitude;
        var finger = new HashSet<int>(); foreach (var b in fi) if (b >= 0) finger.Add(b);

        var mesh = Object.Instantiate(src); mesh.name = src.name + " bare index";
        var v = mesh.vertices; var nrm = mesh.normals; var w = mesh.boneWeights;
        if (w == null || w.Length != v.Length) { Object.Destroy(mesh); return 0; }
        // a vertex is bare when it belongs to the finger and lies past the cut (60 % of the way along the first bone)
        var bare = new bool[v.Length]; var slim = new float[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var bw = w[i]; float f = 0;
            if (finger.Contains(bw.boneIndex0)) f += bw.weight0; if (finger.Contains(bw.boneIndex1)) f += bw.weight1;
            if (finger.Contains(bw.boneIndex2)) f += bw.weight2; if (finger.Contains(bw.boneIndex3)) f += bw.weight3;
            if (f < 0.6f) continue;
            float t = Vector3.Dot(v[i] - k1, tipDir.normalized) / bone1;
            if (t < 0.6f) continue;
            bare[i] = true; slim[i] = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.6f, 1.0f, t));
        }
        // split the triangles: a triangle is bare when all three corners are; its corners are copied (so the slimmer
        // bare finger does not pull the glove's edge in with it) and drawn in skin
        var newV = new List<Vector3>(v); var newN = new List<Vector3>(nrm); var newW = new List<BoneWeight>(w);
        var uv = mesh.uv; var newUV = uv != null && uv.Length == v.Length ? new List<Vector2>(uv) : null;
        var tan = mesh.tangents; var newT = tan != null && tan.Length == v.Length ? new List<Vector4>(tan) : null;
        var copyOf = new Dictionary<int, int>(); var skinTris = new List<int>(); int moved = 0;
        var subs = new List<int[]>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var tri = mesh.GetTriangles(s); var keep = new List<int>(tri.Length);
            for (int i = 0; i < tri.Length; i += 3)
            {
                int a = tri[i], b = tri[i + 1], c = tri[i + 2];
                if (!(bare[a] && bare[b] && bare[c])) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
                foreach (var q in new[] { a, b, c })
                {
                    if (!copyOf.TryGetValue(q, out int cq))
                    {
                        cq = newV.Count; copyOf[q] = cq;
                        // slimmer: towards the finger's line by up to 1.3 mm (the glove's thickness)
                        var p = v[q]; var onAxis = k1 + axis * Vector3.Dot(p - k1, axis);
                        if (fi[2] >= 0 && Vector3.Dot(p - k2, axis) > 0) { var ax2 = (J(fi[2]) - k2).normalized; onAxis = k2 + ax2 * Vector3.Dot(p - k2, ax2); }
                        var outv = p - onAxis; float r = outv.magnitude;
                        if (r > 1e-5f) p -= outv / r * Mathf.Min(r * 0.18f, 0.0013f * GloveScale(src)) * slim[q];
                        newV.Add(p); newN.Add(nrm[q]); newW.Add(w[q]); newUV?.Add(uv[q]); newT?.Add(tan[q]);
                    }
                    skinTris.Add(cq);
                }
                moved++;
            }
            subs.Add(keep.ToArray());
        }
        if (moved == 0) { Object.Destroy(mesh); return 0; }
        mesh.SetVertices(newV); mesh.SetNormals(newN); mesh.boneWeights = newW.ToArray();
        if (newUV != null) mesh.SetUVs(0, newUV); if (newT != null) mesh.SetTangents(newT);
        mesh.subMeshCount = subs.Count + 1;
        for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
        mesh.SetTriangles(skinTris, subs.Count, false);
        mesh.RecalculateBounds();
        smr.sharedMesh = mesh;
        var mats = new List<Material>(smr.sharedMaterials); while (mats.Count < subs.Count) mats.Add(mats[mats.Count - 1]);
        mats.Add(Skin()); smr.sharedMaterials = mats.ToArray();
        return moved;
    }

    // the mesh may be in centimetres (an unscaled FBX) or in metres: the glove's thickness in its own units
    static float GloveScale(Mesh m) => m.bounds.size.y > 50f ? 100f : 1f;

    static Material Skin()
    {
        if (skin) return skin;
        // a sun-tanned hand: warm olive-brown, a little sheen of skin
        skin = Rp.Lit("TriggerFingerSkin", new Color(0.56f, 0.40f, 0.30f), 0f, 0.38f);
        return skin;
    }
}
