// The map edge: the web city closed the square map with a ring of tall ruined walls (plain 20 x 14 x 2 m boxes,
// 24 vertices each, under the city root). They block the Corniche road and the view, so they are switched off and
// the edge becomes a band of smoke that hurts the player who walks into it (MapBoundary, runtime).
using System.Collections.Generic;
using System.IO;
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
        var go = new GameObject("Map boundary"); go.transform.SetParent(root, false);
        var mb = go.AddComponent<MapBoundary>(); mb.half = half;
        Debug.Log($"[edge] {walls} edge wall pieces switched off; smoke boundary at {half} m (danger from {half - mb.inset} m)");
    }
}
