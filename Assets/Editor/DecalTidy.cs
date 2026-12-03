// Decals with no wall behind them. Bullet pocks, soot, grime, graffiti, shell holes and rain streaks are laid on
// the facades by CityDetail; where a wall was later cut away (cleared market, building interiors) a patch can be
// left standing on nothing - from the street it is a strip hanging in the sky. Every patch (the triangles that share
// corners) is checked against the real surfaces of the city and the kit, triangle by triangle: if nothing lies
// within a short reach behind it or in front of it, the patch is taken out of its mesh. Log, change, save.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod DecalTidy.Run
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DecalTidy
{
    static readonly HashSet<string> Decals = new() { "Detail_WallGrime", "Detail_Pocks", "Detail_Soot", "Detail_Graffiti", "Detail_ShellHole", "Detail_RainStreak" };
    const float Reach = 0.3f, Cell = 4f;

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        bool dry = System.Environment.CommandLine.Contains("-dry");
        int n = Apply(dry);
        if (n > 0 && !dry) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); }
    }

    // the scene must be open; returns how many patches were taken out
    public static int Apply(bool dry = false)
    {
        Physics.SyncTransforms();
        // every surface that is not a decal, its triangles in a grid of 4 m cells
        var grid = new Dictionary<(int, int, int), List<Vector3>>();
        var deco = new List<MeshFilter>();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
            if (!mr || !mesh || !mesh.isReadable) continue;
            string mn = mr.sharedMaterial ? mr.sharedMaterial.name : "";
            if (Decals.Contains(mn)) { deco.Add(mf); continue; }
            if (!mr.enabled || mf.GetComponentInParent<Rigidbody>()) continue;
            if (!(mf.transform.root.name == "Benghazi Corniche" || mf.transform.root.name == "City Detail" || mf.transform.root.name == "Interiors")) continue;
            var M = mf.transform.localToWorldMatrix; var v = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = M.MultiplyPoint3x4(v[t[i]]), b = M.MultiplyPoint3x4(v[t[i + 1]]), c = M.MultiplyPoint3x4(v[t[i + 2]]);
                    var lo = Vector3.Min(a, Vector3.Min(b, c)) - Vector3.one * Reach; var hi = Vector3.Max(a, Vector3.Max(b, c)) + Vector3.one * Reach;
                    if ((hi - lo).sqrMagnitude > 200f * 200f) continue;           // the odd giant ground triangle: decals are not on it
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
        int gone = 0, kept = 0, meshes = 0;
        foreach (var mf in deco)
        {
            var mesh = mf.sharedMesh; var M = mf.transform.localToWorldMatrix; var v = mesh.vertices;
            bool changed = false; var subs = new List<int[]>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                // patches: triangles joined through shared vertex indices
                var parent = new int[v.Length]; for (int i = 0; i < v.Length; i++) parent[i] = i;
                int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
                for (int i = 0; i < t.Length; i += 3) { parent[Find(t[i + 1])] = Find(t[i]); parent[Find(t[i + 2])] = Find(t[i]); }
                var patches = new Dictionary<int, List<int>>();
                for (int i = 0; i < t.Length; i += 3) { int r = Find(t[i]); if (!patches.TryGetValue(r, out var l)) patches[r] = l = new List<int>(); l.Add(i); }
                var keep = new List<int>(t.Length);
                foreach (var p in patches.Values)
                {
                    // the patch's middle and face
                    Vector3 c = Vector3.zero, nrm = Vector3.zero; int cnt = 0;
                    foreach (var i in p)
                    {
                        Vector3 a = M.MultiplyPoint3x4(v[t[i]]), b = M.MultiplyPoint3x4(v[t[i + 1]]), d = M.MultiplyPoint3x4(v[t[i + 2]]);
                        c += a + b + d; cnt += 3; nrm += Vector3.Cross(b - a, d - a);
                    }
                    c /= cnt;
                    var nn = nrm.sqrMagnitude < 1e-10f ? Vector3.up : nrm.normalized;
                    bool backed = nrm.sqrMagnitude < 1e-10f || c.y < 2f || Backed(grid, c, nn)
                        || Physics.Raycast(c + nn * Reach, -nn, 2 * Reach) || Physics.Raycast(c - nn * Reach, nn, 2 * Reach);
                    if (backed) { kept++; foreach (var i in p) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); } }
                    else { gone++; changed = true; if (gone <= 40) Debug.Log($"[decals] {mf.name} ({mf.GetComponent<MeshRenderer>().sharedMaterial.name}): patch at {c:F1} facing {nrm.normalized:F2} has nothing behind it"); }
                }
                subs.Add(keep.ToArray());
            }
            if (!changed || dry) continue;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh); meshes++;
        }
        Debug.Log($"[decals] {gone} patches with no wall behind them taken out of {meshes} meshes, {kept} kept");
        return gone;
    }

    // a surface within reach along the patch's normal, either way (decals sit a few cm proud of the wall)
    static bool Backed(Dictionary<(int, int, int), List<Vector3>> grid, Vector3 c, Vector3 n)
    {
        if (!grid.TryGetValue((Mathf.FloorToInt(c.x / Cell), Mathf.FloorToInt(c.y / Cell), Mathf.FloorToInt(c.z / Cell)), out var l)) return false;
        var o = c + n * Reach; var dir = -n; float len = 2 * Reach;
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
