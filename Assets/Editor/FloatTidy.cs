// Walls, roofs and cornice bands with nothing under them. The city meshes ("Benghazi Corniche") were cut more than
// once (the kit facades put in front, the cleared market, the interiors); in places the lower walls went and what
// sat on them stayed: a building whose walls start 3.6 m up, so you walk in under it and see only its roof (its
// walls face outwards and vanish from inside); a strip of cornice floating at the roofline. Every piece (triangles
// that share corners) of a cut city mesh is checked, triangle by triangle against all the city, the kit and the
// interiors, so nothing depends on colliders:
//   pass 1, upright pieces starting above 2.5 m (a wall, a band): half a metre under the bottom edge, every 2 m,
//     a level probe through the face must meet a surface. Under a fifth of the bottom held up: it hangs.
//   pass 2, flat pieces above 4 m (a roof, its underside), with the hanging walls no longer counted: along the
//     outline, half a metre below, a probe across the edge must meet a wall. Under a fifth held up: it hangs.
// Pieces that hang are taken out of their mesh.
//   pass 3, small pieces above 4 m (under 4 m across and 25 cm thick: a balcony slab) that touch no surface at all are
//     switched off.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FloatTidy.Run [-dry]
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FloatTidy
{
    const float Cell = 4f;

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        bool dry = System.Environment.CommandLine.Contains("-dry");
        int n = Apply(dry);
        if (n > 0 && !dry) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); }
    }

    static Dictionary<(int, int, int), List<Vector3>> grid;
    static readonly Dictionary<(MeshFilter, int), HashSet<int>> drops = new();

    static bool Solid(MeshFilter mf)
    {
        var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
        if (!mr || !mr.enabled || !mesh || !mesh.isReadable) return false;
        string root = mf.transform.root.name;
        if (root != "Benghazi Corniche" && root != "City Detail" && root != "Interiors") return false;
        string mn = mr.sharedMaterial ? mr.sharedMaterial.name : "";
        return !(mn.Contains("Pocks") || mn.Contains("Soot") || mn.Contains("Grime") || mn.Contains("Graffiti") || mn.Contains("ShellHole") || mn.Contains("RainStreak") || mn.Contains("Wire"));
    }

    // every solid surface not yet dropped, in 4 m cells
    static void BuildGrid()
    {
        grid = new Dictionary<(int, int, int), List<Vector3>>();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (!Solid(mf)) continue;
            var mesh = mf.sharedMesh; var M = mf.transform.localToWorldMatrix; var v = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s); drops.TryGetValue((mf, s), out var gone);
                for (int i = 0; i < t.Length; i += 3)
                {
                    if (gone != null && gone.Contains(i)) continue;
                    Vector3 a = M.MultiplyPoint3x4(v[t[i]]), b = M.MultiplyPoint3x4(v[t[i + 1]]), c = M.MultiplyPoint3x4(v[t[i + 2]]);
                    var lo = Vector3.Min(a, Vector3.Min(b, c)) - Vector3.one * 0.6f; var hi = Vector3.Max(a, Vector3.Max(b, c)) + Vector3.one * 0.6f;
                    if ((hi - lo).sqrMagnitude > 300f * 300f) continue;
                    for (int x = Mathf.FloorToInt(lo.x / Cell); x <= Mathf.FloorToInt(hi.x / Cell); x++)
                        for (int y = Mathf.FloorToInt(lo.y / Cell); y <= Mathf.FloorToInt(hi.y / Cell); y++)
                            for (int z = Mathf.FloorToInt(lo.z / Cell); z <= Mathf.FloorToInt(hi.z / Cell); z++)
                            {
                                if (!grid.TryGetValue((x, y, z), out var l)) grid[(x, y, z)] = l = new List<Vector3>();
                                l.Add(a); l.Add(b); l.Add(c);
                            }
                }
            }
        }
    }

    public static int Apply(bool dry = false)
    {
        var city = GameObject.Find("Benghazi Corniche"); if (!city) return 0;
        drops.Clear();
        int walls = 0, roofs = 0;
        BuildGrid(); walls = Pass(city, false);
        BuildGrid(); roofs = Pass(city, true);
        int meshes = 0, tris = 0;
        foreach (var g in drops)
        {
            tris += g.Value.Count; if (dry) continue;
        }
        var touched = new HashSet<MeshFilter>(); foreach (var k in drops.Keys) touched.Add(k.Item1);
        foreach (var mf in touched)
        {
            meshes++; if (dry) continue;
            var mesh = mf.sharedMesh;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (!drops.TryGetValue((mf, s), out var gone)) continue;
                var t = mesh.GetTriangles(s); var keep = new List<int>(t.Length);
                for (int i = 0; i < t.Length; i += 3) if (!gone.Contains(i)) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                mesh.SetTriangles(keep.ToArray(), s);
            }
            EditorUtility.SetDirty(mesh);
            if (mf.TryGetComponent<MeshCollider>(out var mc)) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
        }
        Debug.Log($"[float] {walls} hanging walls/bands and {roofs} hanging roofs ({tris} triangles) {(dry ? "found" : "taken out")} in {meshes} meshes");
        // pass 3: small pieces of the city above 4 m (a balcony slab, a sill) touching no surface at all
        BuildGrid(); int loose = 0;
        foreach (var mr in city.GetComponentsInChildren<MeshRenderer>(false))
        {
            var mf = mr.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || mf.sharedMesh.triangles.Length == 0) continue;
            var b = mr.bounds; if (b.min.y < 4f || b.size.magnitude > 4f || b.size.y > 0.25f) continue;   // thin and flat only (AC boxes on brackets stay)
            var own = new HashSet<Vector3>(); var M = mf.transform.localToWorldMatrix; foreach (var lv in mf.sharedMesh.vertices) own.Add(M.MultiplyPoint3x4(lv));
            bool touches = false;
            foreach (var dir in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                float reach = Vector3.Scale(b.extents, new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z))).magnitude + 0.3f;
                foreach (var off in new[] { Vector3.zero, new Vector3(b.extents.x * 0.6f, 0, b.extents.z * 0.6f), new Vector3(-b.extents.x * 0.6f, 0, -b.extents.z * 0.6f) })
                    if (HitOther(b.center + off, dir, reach, own)) { touches = true; break; }
                if (touches) break;
            }
            if (touches) continue;
            loose++;
            Debug.Log($"[float] loose piece {mr.transform.parent?.name}/{mr.name} {b.size:F2} at {b.center:F1}: touches nothing, switched off");
            if (!dry) { mr.gameObject.SetActive(false); EditorUtility.SetDirty(mr.gameObject); }
        }
        return walls + roofs + loose;
    }

    static int Pass(GameObject city, bool roofPass)
    {
        int found = 0;
        foreach (var mf in city.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; if (!mesh || !mesh.isReadable || !mesh.name.Contains("_cut")) continue;
            var M = mf.transform.localToWorldMatrix; var v = mesh.vertices; var w = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) w[i] = M.MultiplyPoint3x4(v[i]);
            var mats = mf.GetComponent<MeshRenderer>().sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                if (!drops.TryGetValue((mf, s), out var gone)) gone = null;
                // pieces: triangles joined through shared corner positions
                var weld = new Dictionary<(int, int, int), int>(); var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++) { var k = (Mathf.RoundToInt(w[i].x * 50), Mathf.RoundToInt(w[i].y * 50), Mathf.RoundToInt(w[i].z * 50)); if (!weld.TryGetValue(k, out int q)) weld[k] = q = weld.Count; id[i] = q; }
                var parent = new int[weld.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
                int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
                for (int i = 0; i < t.Length; i += 3) { if (gone != null && gone.Contains(i)) continue; parent[Find(id[t[i + 1]])] = Find(id[t[i]]); parent[Find(id[t[i + 2]])] = Find(id[t[i]]); }
                var pieces = new Dictionary<int, List<int>>();
                for (int i = 0; i < t.Length; i += 3) { if (gone != null && gone.Contains(i)) continue; int r = Find(id[t[i]]); if (!pieces.TryGetValue(r, out var l)) pieces[r] = l = new List<int>(); l.Add(i); }
                foreach (var p in pieces.Values)
                {
                    var lo = Vector3.one * 1e9f; var hi = -lo; Vector3 nsum = Vector3.zero; float area = 0;
                    foreach (var i in p)
                    {
                        Vector3 a = w[t[i]], b = w[t[i + 1]], c = w[t[i + 2]];
                        lo = Vector3.Min(lo, Vector3.Min(a, Vector3.Min(b, c))); hi = Vector3.Max(hi, Vector3.Max(a, Vector3.Max(b, c)));
                        var cr = Vector3.Cross(b - a, c - a); area += cr.magnitude * 0.5f; nsum += new Vector3(Mathf.Abs(cr.x), Mathf.Abs(cr.y), Mathf.Abs(cr.z));
                    }
                    if (area < 0.5f) continue;
                    bool flat = hi.y - lo.y < 0.05f, upright = nsum.y < 0.1f * nsum.magnitude;
                    if (roofPass ? !(flat && lo.y > 4f) : !(upright && lo.y > 2.5f)) continue;
                    // the outline: edges used once in the piece
                    var count = new Dictionary<(int, int), int>(); var edgeAt = new Dictionary<(int, int), (Vector3, Vector3)>();
                    foreach (var i in p)
                        for (int e = 0; e < 3; e++)
                        {
                            int ia = t[i + e], ib = t[i + (e + 1) % 3]; int a = id[ia], b = id[ib];
                            var key = a < b ? (a, b) : (b, a); count[key] = count.TryGetValue(key, out int c) ? c + 1 : 1; edgeAt[key] = (w[ia], w[ib]);
                        }
                    int tried = 0, held = 0;
                    foreach (var kv in count)
                    {
                        if (kv.Value != 1) continue;
                        var (A, B) = edgeAt[kv.Key]; var d = B - A;
                        if (!roofPass && (Mathf.Abs(A.y - lo.y) > 0.05f || Mathf.Abs(B.y - lo.y) > 0.05f)) continue;   // a wall's bottom edge only
                        var flatD = new Vector3(d.x, 0, d.z); float len = flatD.magnitude; if (len < 0.3f) continue;
                        var across = Vector3.Cross(Vector3.up, flatD / len);
                        int steps = Mathf.Max(1, Mathf.RoundToInt(len / 2f));
                        for (int k = 0; k < steps; k++)
                        {
                            var at = A + d * ((k + 0.5f) / steps); at.y -= 0.6f; tried++;
                            if (Hit(at - across * 0.5f, across, 1.0f) || Hit(at + Vector3.up * 0.9f, Vector3.down, 0.6f)) held++;
                        }
                    }
                    if (tried == 0 || held >= 0.2f * tried) continue;
                    if (!drops.TryGetValue((mf, s), out var set)) drops[(mf, s)] = set = new HashSet<int>();
                    foreach (var i in p) set.Add(i);
                    found++;
                    Debug.Log($"[float] {mf.name} ({(s < mats.Length && mats[s] ? mats[s].name : "-")}): {(roofPass ? "roof" : hi.y - lo.y < 1.2f ? "band" : "wall")} {hi - lo:F1} at {(lo + hi) / 2:F1}, {p.Count} triangles, held up at {held} of {tried} points");
                }
            }
        }
        return found;
    }

    // as Hit, along a long probe (cell by cell), not counting triangles of the piece itself
    static bool HitOther(Vector3 o, Vector3 dir, float len, HashSet<Vector3> own)
    {
        var seen = new HashSet<(int, int, int)>();
        for (float s = 0; s <= len + Cell; s += Cell * 0.5f)
        {
            var p = o + dir * Mathf.Min(s, len);
            var c = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
            if (!seen.Add(c) || !grid.TryGetValue(c, out var l)) continue;
            for (int i = 0; i < l.Count; i += 3)
            {
                Vector3 A = l[i], B = l[i + 1], C = l[i + 2];
                if (own.Contains(A) && own.Contains(B) && own.Contains(C)) continue;
                var e1 = B - A; var e2 = C - A; var pv = Vector3.Cross(dir, e2); float det = Vector3.Dot(e1, pv);
                if (Mathf.Abs(det) < 1e-9f) continue; float inv = 1f / det; var tv = o - A;
                float u = Vector3.Dot(tv, pv) * inv; if (u < -0.001f || u > 1.001f) continue;
                var qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(dir, qv) * inv; if (w < -0.001f || u + w > 1.002f) continue;
                float d = Vector3.Dot(e2, qv) * inv; if (d >= 0f && d <= len) return true;
            }
        }
        return false;
    }

    static bool Hit(Vector3 o, Vector3 dir, float len)
    {
        var c = (Mathf.FloorToInt((o.x + dir.x * len * 0.5f) / Cell), Mathf.FloorToInt((o.y + dir.y * len * 0.5f) / Cell), Mathf.FloorToInt((o.z + dir.z * len * 0.5f) / Cell));
        if (!grid.TryGetValue(c, out var l)) return false;
        for (int i = 0; i < l.Count; i += 3)
        {
            Vector3 A = l[i], B = l[i + 1], C = l[i + 2];
            var e1 = B - A; var e2 = C - A; var pv = Vector3.Cross(dir, e2); float det = Vector3.Dot(e1, pv);
            if (Mathf.Abs(det) < 1e-9f) continue; float inv = 1f / det; var tv = o - A;
            float u = Vector3.Dot(tv, pv) * inv; if (u < -0.001f || u > 1.001f) continue;
            var qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(dir, qv) * inv; if (w < -0.001f || u + w > 1.002f) continue;
            float d = Vector3.Dot(e2, qv) * inv; if (d >= 0f && d <= len) return true;
        }
        return false;
    }
}
