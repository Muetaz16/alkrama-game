// The map edge: the web city closed the square map with a ring of tall ruined walls (plain 20 x 14 x 2 m boxes,
// 24 vertices each, under the city root). They block the Corniche road and the view, so they are switched off and
// the edge becomes a band of smoke that hurts the player who walks into it (MapBoundary, runtime).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static partial class CityDetail
{
    static void MapEdge(Transform root)
    {
        var city = GameObject.Find("Benghazi Corniche");
        var map = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Root + "/Data/benghazi_corniche.json"));
        float half = System.Convert.ToSingle(map["half"]);
        int walls = 0;
        if (city)
            foreach (var mf in city.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || mf.sharedMesh.vertexCount != 24) continue;
                var r = mf.GetComponent<MeshRenderer>(); if (!r) continue;
                var b = r.bounds; float L = Mathf.Max(b.size.x, b.size.z), T = Mathf.Min(b.size.x, b.size.z);
                if (Mathf.Abs(L - 20f) > 1.5f || Mathf.Abs(b.size.y - 14f) > 1.5f || T > 3f) continue;
                float e = Mathf.Max(Mathf.Abs(b.center.x), Mathf.Abs(b.center.z));
                if (e < half - 8f || e > half + 8f) continue;
                mf.gameObject.SetActive(false); walls++;
            }
        // every street that reaches the edge carries on 150 m out into the smoke, so the road does not just stop
        var asphalt = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(Mats + "/Asphalt.mat");
        int carried = 0;
        if (asphalt)
            foreach (var r in roads)
            {
                if (r.pts.Count < 2) continue;
                foreach (var (end, prev) in new[] { (r.pts[^1], r.pts[^2]), (r.pts[0], r.pts[1]) })
                {
                    if (Mathf.Max(Mathf.Abs(end.x), Mathf.Abs(end.z)) < half - 6f) continue;
                    var dir = end - prev; dir.y = 0; if (dir.sqrMagnitude < 0.01f) continue; dir.Normalize();
                    var n = new Vector3(-dir.z, 0, dir.x) * r.half;
                    var a = end - dir * 2f; var b = end + dir * 150f;
                    float y = Down(end - dir * 3f, out var gh, out _) ? gh.point.y + 0.005f : 0.02f;
                    var v = new[] { a - n, a + n, b + n, b - n }.Select(p => new Vector3(p.x, y, p.z)).ToArray();
                    var m = new Mesh { name = "RoadOut", vertices = v, triangles = new[] { 0, 1, 2, 0, 2, 3 },
                        uv = v.Select(p => new Vector2(p.x, p.z) * 0.18f).ToArray(), normals = Enumerable.Repeat(Vector3.up, 4).ToArray() };
                    m.RecalculateBounds();
                    Add(m, Matrix4x4.identity, asphalt, true);
                    carried++;
                }
            }
        var go = new GameObject("Map boundary"); go.transform.SetParent(root, false);
        var mb = go.AddComponent<MapBoundary>(); mb.half = half;
        Debug.Log($"[edge] {walls} edge wall pieces switched off; {carried} streets carried on into the smoke; smoke boundary at {half} m (danger from {half - mb.inset} m)");
    }
}
