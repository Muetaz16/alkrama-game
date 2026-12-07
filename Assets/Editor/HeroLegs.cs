using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The plates on the outside of his shins (owner, Dec 2026: "the extra pieces on his legs, right and left"). The soldier
// model carries a hard plate down the outside of each shin with its buckles and bolts - separate pieces of the one mesh,
// touching nothing else. Their triangles are left out of the player's body; every vertex stays where it was, so the
// skin weights, UVs and bones are untouched and the trousers under the plates (whole in the model) show instead.
// The knee pads and their straps are other pieces: HeroKnees takes them off.
public static class HeroLegs
{
    const string Dir = "Assets/Benghazi/Characters/Player";

    public static void Trim()
    {
        foreach (var n in new[] { "PlayerBody.asset", "PlayerBodyCoarse.asset" }) TrimOne(Dir + "/" + n);
        AssetDatabase.SaveAssets();
    }

    static void TrimOne(string path)
    {
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (!m) { Debug.Log($"[hero legs] {path}: not there"); return; }
        var v = m.vertices; int n = v.Length; var parent = new int[n]; for (int i = 0; i < n; i++) parent[i] = i;
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
        var seen = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 10000f), Mathf.RoundToInt(v[i].y * 10000f), Mathf.RoundToInt(v[i].z * 10000f));
            if (seen.TryGetValue(k, out int j)) Union(i, j); else seen[k] = i;
        }
        var subs = new int[m.subMeshCount][];
        for (int s = 0; s < m.subMeshCount; s++) { subs[s] = m.GetTriangles(s); var t = subs[s]; for (int i = 0; i < t.Length; i += 3) { Union(t[i], t[i + 1]); Union(t[i], t[i + 2]); } }
        var used = new bool[n]; foreach (var t in subs) foreach (int i in t) used[i] = true;
        var mn = new Dictionary<int, Vector3>(); var mx = new Dictionary<int, Vector3>(); var cnt = new Dictionary<int, int>();
        for (int i = 0; i < n; i++)
        {
            if (!used[i]) continue; int r = Find(i);
            if (!cnt.ContainsKey(r)) { cnt[r] = 0; mn[r] = v[i]; mx[r] = v[i]; }
            cnt[r]++; mn[r] = Vector3.Min(mn[r], v[i]); mx[r] = Vector3.Max(mx[r], v[i]);
        }
        var doomed = new HashSet<int>(); string what = "";
        foreach (var kv in cnt)
        {
            Vector3 a = mn[kv.Key], b = mx[kv.Key];
            bool oneSide = a.x * b.x > 0; float ax0 = Mathf.Min(Mathf.Abs(a.x), Mathf.Abs(b.x)), ax1 = Mathf.Max(Mathf.Abs(a.x), Mathf.Abs(b.x));
            if (oneSide && kv.Value <= 1200 && ax0 >= 0.135f && ax1 <= 0.262f && a.y >= 0.14f && b.y <= 0.535f) { doomed.Add(kv.Key); what += $" {kv.Value}@{(a.x > 0 ? "+" : "-")}{a.y:F2}-{b.y:F2}"; }
        }
        int cut = 0;
        for (int s = 0; s < subs.Length; s++)
        {
            var keep = new List<int>(subs[s].Length); var t = subs[s];
            for (int i = 0; i < t.Length; i += 3) { if (doomed.Contains(Find(t[i]))) cut++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); } }
            if (keep.Count != t.Length) m.SetTriangles(keep, s, false);
        }
        EditorUtility.SetDirty(m);
        Debug.Log($"[hero legs] {path}: bounds {m.bounds.min} to {m.bounds.max}, {cnt.Count} pieces, {doomed.Count} taken off his shins ({cut} triangles):{what}");
    }
}
