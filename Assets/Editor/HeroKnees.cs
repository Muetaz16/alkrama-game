using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The knee pads (owner, Dec 2026: "take the knee pads off every uniform"). The soldier model carries a hard pad on the
// front of each knee with its strap - separate pieces of the one mesh, touching nothing else. As with the shin plates
// (HeroLegs), their triangles are left out of the player's body; every vertex stays where it was, so the skin weights,
// UVs, bones and bind poses are untouched and the trousers under them show instead. It is the body's mesh, so every
// uniform loses them at once.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod HeroKnees.List   (what pieces stand round his knees)
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod HeroKnees.Trim
public static class HeroKnees
{
    const string Dir = "Assets/Benghazi/Characters/Player";
    // a knee piece: on one side, round the knee's height, a loose piece of the mesh no bigger than a pad or a strap. Listed
    // (Dec 2026): on each leg the pad on the front of the knee (512 points, 0.32-0.59 m up), its strap behind the knee
    // (183, 0.44-0.52) and the one under it round the top of the calf (156, 0.35-0.41); the trousers are one piece of
    // 2331 points from the boots to the waist and stay.
    const float Lo = 0.30f, Hi = 0.60f; const int MaxPoints = 600;

    public static void List() { Run(false); }
    public static void Trim() { Run(true); AssetDatabase.SaveAssets(); }

    static void Run(bool cut)
    {
        foreach (var n in new[] { "PlayerBody.asset", "PlayerBodyCoarse.asset" }) One(Dir + "/" + n, cut);
    }

    static void One(string path, bool doCut)
    {
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (!m) { Debug.Log($"[hero knees] {path}: not there"); return; }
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
        var doomed = new HashSet<int>(); var sb = new System.Text.StringBuilder();
        foreach (var kv in cnt)
        {
            Vector3 a = mn[kv.Key], b = mx[kv.Key];
            if (b.y < Lo - 0.1f || a.y > Hi + 0.1f) continue;          // nowhere near the knee
            bool oneSide = a.x * b.x > 0, knee = oneSide && kv.Value <= MaxPoints && a.y >= Lo && b.y <= Hi;
            sb.Append($"\n  {(knee ? "KNEE" : "    ")} {kv.Value} points x {a.x:F3}..{b.x:F3} y {a.y:F3}..{b.y:F3} z {a.z:F3}..{b.z:F3}");
            if (knee) doomed.Add(kv.Key);
        }
        int cut = 0;
        if (doCut)
        {
            for (int s = 0; s < subs.Length; s++)
            {
                var keep = new List<int>(subs[s].Length); var t = subs[s];
                for (int i = 0; i < t.Length; i += 3) { if (doomed.Contains(Find(t[i]))) cut++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); } }
                if (keep.Count != t.Length) m.SetTriangles(keep, s, false);
            }
            EditorUtility.SetDirty(m);
        }
        Debug.Log($"[hero knees] {path}: {cnt.Count} pieces, {doomed.Count} round his knees{(doCut ? $", {cut} triangles taken off" : " (listed only)")}:{sb}");
    }
}
