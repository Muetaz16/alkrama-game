using System.Collections.Generic;
using UnityEngine;

// Where the city meshes were cut open (cleared market, building interiors: the "_cut" copies) a wall quad sometimes
// lost one of its two triangles. The one left behind is half a quad: a long thin wedge, the narrow end pointing
// along the wall. Most hide in a wall, but along a cornice band at the roofline it hangs out over the roof like a
// plank floating in the sky. Such a triangle is easy to know: it stands upright (a wall), it is thin (under a metre
// across), and its longest edge is the quad's diagonal (neither level nor plumb) with no triangle on the other
// side. Those are taken out when the
// scene loads, on copies of the meshes, so nothing on disk changes.
public static class CutSlivers
{
    public static int Removed, Meshes;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Clean()
    {
        Removed = Meshes = 0;
        var city = GameObject.Find("Benghazi Corniche"); if (!city) return;
        foreach (var mf in city.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh;
            if (!mesh || !mesh.name.Contains("_cut") || !mesh.isReadable) continue;
            int n = Tidy(mf, mesh);
            if (n > 0) { Removed += n; Meshes++; }
        }
        if (Removed > 0) Debug.Log($"[slivers] took {Removed} orphan half-quad triangles out of {Meshes} cut city meshes");
    }

    static (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x * 50f), Mathf.RoundToInt(p.y * 50f), Mathf.RoundToInt(p.z * 50f));

    static int Tidy(MeshFilter mf, Mesh mesh)
    {
        var M = mf.transform.localToWorldMatrix; var v = mesh.vertices;
        var subs = new List<int[]>(); int gone = 0;
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var t = mesh.GetTriangles(s); int n = t.Length / 3;
            var w = new Vector3[t.Length]; var k = new (int, int, int)[t.Length];
            for (int i = 0; i < t.Length; i++) { w[i] = M.MultiplyPoint3x4(v[t[i]]); k[i] = Key(w[i]); }
            var edges = new Dictionary<((int, int, int), (int, int, int)), int>();
            void Add((int, int, int) a, (int, int, int) b) { var e = a.CompareTo(b) <= 0 ? (a, b) : (b, a); edges[e] = edges.TryGetValue(e, out int c) ? c + 1 : 1; }
            for (int i = 0; i < n; i++) { Add(k[3 * i], k[3 * i + 1]); Add(k[3 * i + 1], k[3 * i + 2]); Add(k[3 * i + 2], k[3 * i]); }
            var keep = new List<int>(t.Length);
            for (int i = 0; i < n; i++)
            {
                int a = 3 * i, b = a + 1, c = a + 2;
                Vector3 p0 = w[a], p1 = w[b], p2 = w[c];
                // the longest edge
                int ea = a, eb = b; float m = (p0 - p1).sqrMagnitude;
                if ((p1 - p2).sqrMagnitude > m) { m = (p1 - p2).sqrMagnitude; ea = b; eb = c; }
                if ((p2 - p0).sqrMagnitude > m) { ea = c; eb = a; }
                var A = w[ea]; var B = w[eb];
                float dy = Mathf.Abs(A.y - B.y), dxz = new Vector2(A.x - B.x, A.z - B.z).magnitude;
                var nrm = Vector3.Cross(p1 - p0, p2 - p0); bool upright = nrm.sqrMagnitude > 1e-8f && Mathf.Abs(nrm.normalized.y) < 0.35f;
                var ek = k[ea].CompareTo(k[eb]) <= 0 ? (k[ea], k[eb]) : (k[eb], k[ea]);
                bool lone = edges.TryGetValue(ek, out int cnt) && cnt == 1;
                bool diagonal = dy > 0.1f && dxz > 0.1f;
                // thin: under a metre across (a band, a strip) - a big wall half is left alone so no wall opens up
                float across = nrm.magnitude / Mathf.Sqrt(m);
                bool sliver = lone && upright && diagonal && across < 1.0f && Mathf.Sqrt(m) > 2.5f && Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y)) > 2.5f;
                if (sliver) { gone++; continue; }
                keep.Add(t[a]); keep.Add(t[b]); keep.Add(t[c]);
            }
            subs.Add(keep.ToArray());
        }
        if (gone == 0) return 0;
        var copy = Object.Instantiate(mesh); copy.name = mesh.name + "_tidy";
        for (int s = 0; s < subs.Count; s++) copy.SetTriangles(subs[s], s);
        mf.sharedMesh = copy;
        if (mf.TryGetComponent<MeshCollider>(out var mc) && mc.sharedMesh == mesh) mc.sharedMesh = copy;
        return gone;
    }
}
