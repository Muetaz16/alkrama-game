using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The kit that is no part of the man or of his uniform (owner, Dec 2026: "the extras on his arms, his chest and the belt
// on his waist"). The soldier model came with it: three webbing bands, a rail unit and hoses on each arm; a spine unit
// with its hoses and a pressure plate down his back; a waist belt with eight pods and a buckle; a harness round his hips.
// Each is a loose piece of the one mesh, touching nothing else. As with the shin plates (HeroLegs), their triangles are
// left out of the player's body: every vertex stays where it was, so the skin weights, UVs, bones and bind poses are
// untouched, and the shirt, sleeves and trousers under them (whole in the model) show instead. The marks they left in
// the paint are taken out by Tools/hero_uniform.py.
// And the rails down the outside of his thighs with their end pieces (owner, Dec 2026, later: "the straps standing out on the
// sides of the thighs").
// What stays: the plate carrier and its shoulder pads, the gloves and their cuffs, the knee pads and their straps, the boots.
// Which corners are the kit's: Tools/blender/hero_kit_points.py lists them from Soldier.fbx (Assets/Editor/HeroKitPoints.bytes:
// texture coordinate and bind-pose position; Blender's x across, y front to back, z up). A vertex of the body is the
// kit's when it has one of those texture coordinates and stands within a few centimetres of that corner (pieces that
// share a place on the sheet - the buckles - are told apart by where they are; the body is the soldier re-measured to
// the hero's height, so the positions are near, not equal). A triangle goes when all three of its corners are the kit's.
public static class HeroKit
{
    const string Dir = "Assets/Benghazi/Characters/Player", Points = "Assets/Editor/HeroKitPoints.bytes";

    public static void Trim()
    {
        var raw = System.IO.File.ReadAllBytes(Points); int count = System.BitConverter.ToInt32(raw, 0), tris = System.BitConverter.ToInt32(raw, 4);
        var uvs = new Vector2[count]; var pts = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float F(int k) => System.BitConverter.ToSingle(raw, 8 + i * 20 + k * 4);
            uvs[i] = new Vector2(F(0), F(1)); pts[i] = new Vector3(F(2), F(3), F(4));
        }
        foreach (var n in new[] { "PlayerBody.asset", "PlayerBodyCoarse.asset" }) TrimOne(Dir + "/" + n, uvs, pts, tris);
        AssetDatabase.SaveAssets();
    }

    static Vector2Int Key(Vector2 p) => new Vector2Int(Mathf.RoundToInt(p.x * 20000f), Mathf.RoundToInt(p.y * 20000f));
    const float Near = 0.05f;

    static void TrimOne(string path, Vector2[] uvs, Vector3[] pts, int expect)
    {
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (!m) { Debug.Log($"[hero kit] {path}: not there"); return; }
        var v = m.vertices; var uv = m.uv; int n = v.Length;
        var subs = new int[m.subMeshCount][]; int before = 0;
        for (int s = 0; s < subs.Length; s++) { subs[s] = m.GetTriangles(s); before += subs[s].Length / 3; }
        var at = new Dictionary<Vector2Int, List<int>>();
        for (int i = 0; i < uvs.Length; i++) { var k = Key(uvs[i]); if (!at.TryGetValue(k, out var l)) at[k] = l = new List<int>(); l.Add(i); }
        // Blender (x, y, z) is Unity (x or -x, z, -y or y): the way round that names the most triangles is the mesh's
        bool[] best = null; int bestCut = -1; string tried = "";
        foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f })
        {
            var kit = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var k = Key(uv[i]);
                for (int dx = -1; dx <= 1 && !kit[i]; dx++) for (int dy = -1; dy <= 1 && !kit[i]; dy++)
                    if (at.TryGetValue(new Vector2Int(k.x + dx, k.y + dy), out var l))
                        foreach (int j in l) { var p = pts[j]; if ((new Vector3(sx * p.x, p.z, sz * p.y) - v[i]).sqrMagnitude < Near * Near) { kit[i] = true; break; } }
            }
            int c = 0; foreach (var t in subs) for (int i = 0; i < t.Length; i += 3) if (kit[t[i]] && kit[t[i + 1]] && kit[t[i + 2]]) c++;
            tried += $" x{(sx > 0 ? "+" : "-")} front{(sz > 0 ? "-z" : "+z")} {c};"; if (c > bestCut) { bestCut = c; best = kit; }
        }
        int cut = 0;
        for (int s = 0; s < subs.Length; s++)
        {
            var keep = new List<int>(subs[s].Length); var t = subs[s];
            for (int i = 0; i < t.Length; i += 3) { if (best[t[i]] && best[t[i + 1]] && best[t[i + 2]]) cut++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); } }
            if (keep.Count != t.Length) m.SetTriangles(keep, s, false);
        }
        EditorUtility.SetDirty(m);
        Debug.Log($"[hero kit] {path}: {cut} of {before} triangles taken off (the model's kit has {expect}); vertices {n} as before; ways round tried:{tried}");
    }
}
