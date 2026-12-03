// The web-made city has a covered market: rows of stalls heaped with coloured balls and boxes under a roof of
// beams. There is no such market on this stretch of the Corniche, and in a street fought over for three years
// nobody is selling fruit. It is found here by its produce (small, brightly coloured things at stall height, many
// together), and taken out: produce, stalls and the beams over them. In its place the street gets what such a
// street had: concrete barriers across it and burnt-out cars - cover for both sides.
// Called by GameplaySetup before the walkable map is baked and the spawn points are scanned. Safe to run again.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class MarketClear
{
    const float Cell = 10f;

    public static void Apply()
    {
        var city = GameObject.Find("Benghazi Corniche"); if (!city) return;
        var old = GameObject.Find("Street cover (market)"); if (old) Object.DestroyImmediate(old);
        var rs = city.GetComponentsInChildren<MeshRenderer>(true);     // switched-off ones too: a second run must find the same market
        // 1. the produce
        var produce = new List<MeshRenderer>(); var cells = new Dictionary<Vector2Int, int>();
        Vector2Int Key(Vector3 p) => new(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
        foreach (var r in rs)
        {
            var m = r.sharedMaterial; if (!m || !m.HasProperty("baseColorFactor")) continue;
            var b = r.bounds; float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (big < 0.2f || big > 1.1f || b.center.y > 2.3f || b.center.y < 0.3f) continue;
            Color.RGBToHSV(m.GetColor("baseColorFactor"), out _, out float s, out float v);
            if (s < 0.45f || v < 0.25f) continue;
            produce.Add(r); var k = Key(b.center); cells[k] = cells.TryGetValue(k, out int n) ? n + 1 : 1;
        }
        var market = new HashSet<Vector2Int>(cells.Where(c => c.Value >= 5).Select(c => c.Key));
        if (market.Count == 0) { Debug.Log($"[market] no market found ({produce.Count} small coloured things, none of them in a crowd)"); return; }
        bool In(Vector3 p, int grow)
        {
            var k = Key(p);
            for (int dx = -grow; dx <= grow; dx++) for (int dz = -grow; dz <= grow; dz++) if (market.Contains(new Vector2Int(k.x + dx, k.y + dz))) return true;
            return false;
        }
        // 2. everything of the market: produce, stalls, awnings over the stalls, the beams and sheets of its roof
        int nProduce = 0, nStalls = 0, nRoof = 0, nPosts = 0; var stalls = new List<Bounds>();
        foreach (var r in rs)
        {
            var b = r.bounds; if (!In(b.center, 1)) continue;
            float wide = Mathf.Max(b.size.x, b.size.z), big = Mathf.Max(wide, b.size.y);
            bool isProduce = big <= 1.1f && b.center.y < 2.3f && b.min.y > 0.15f;
            bool isStall = !isProduce && wide < 5.5f && b.max.y < 2.2f && b.size.y > 0.3f && b.min.y < 0.6f;
            bool isRoof = In(b.center, 0) && b.min.y > 3.2f && b.max.y < 10f && b.size.y < 0.7f;
            // the posts that held the awnings up: thin, a few metres tall, standing in the street
            bool isPost = In(b.center, 0) && wide < 0.45f && b.size.y > 1.5f && b.max.y < 7f && b.min.y < 0.8f;
            if (!isProduce && !isStall && !isRoof && !isPost) continue;
            r.gameObject.SetActive(false);
            if (isProduce) nProduce++; else if (isStall) { nStalls++; stalls.Add(b); } else if (isPost) nPosts++; else nRoof++;
        }
        // 3. what stands there now: barriers and wrecks where the stalls were
        var root = new GameObject("Street cover (market)"); root.isStatic = true;
        var barrierMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Benghazi/Materials/Detail_Barrier.mat");
        Transform carsHolder = null; var wrecks = new List<GameObject>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)) if (t.name == "Cars" && t.childCount > 0 && t.GetChild(0).GetComponent<LODGroup>()) { carsHolder = t; break; }
        if (carsHolder) for (int i = carsHolder.childCount - 1; i >= 0; i--) if (carsHolder.GetChild(i).name.EndsWith("(market)")) Object.DestroyImmediate(carsHolder.GetChild(i).gameObject);
        if (carsHolder) foreach (Transform c in carsHolder) if (c.name.Contains("burnt wreck")) wrecks.Add(c.gameObject);
        var rnd = new System.Random(77); int nBar = 0, nCar = 0; var placed = new List<Vector3>();
        foreach (var b in stalls.OrderBy(s => s.center.x * 31 + s.center.z))
        {
            var at = new Vector3(b.center.x, b.min.y < 0.3f ? b.min.y : 0f, b.center.z);
            if (placed.Any(p => Vector3.Distance(p, at) < 6.5f)) continue;
            bool alongX = b.size.x >= b.size.z;
            float yaw = (alongX ? 0f : 90f) + (float)(rnd.NextDouble() * 24 - 12);
            if (wrecks.Count > 0 && rnd.NextDouble() < 0.3)
            {
                var src = wrecks[rnd.Next(wrecks.Count)];
                var car = Object.Instantiate(src, carsHolder); car.name = src.name + " (market)";
                car.transform.SetPositionAndRotation(new Vector3(at.x, src.transform.position.y, at.z), Quaternion.Euler(0, yaw + 90f + (float)(rnd.NextDouble() * 50 - 25), 0));
                nCar++; placed.Add(at); placed.Add(at + car.transform.forward * 2f);
            }
            else
            {
                // a pair of jersey barriers, end to end, a little out of line
                for (int k = 0; k < 2; k++)
                {
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "Detail_Barrier_market"; g.isStatic = true;
                    g.transform.SetParent(root.transform, false);
                    var dir = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                    g.transform.SetPositionAndRotation(at + dir * (k == 0 ? -1.3f : 1.3f) + Vector3.up * 0.41f, Quaternion.Euler(0, yaw + (float)(rnd.NextDouble() * 10 - 5), 0));
                    g.transform.localScale = new Vector3(2.5f, 0.82f, 0.55f);
                    if (barrierMat) g.GetComponent<MeshRenderer>().sharedMaterial = barrierMat;
                    nBar++;
                }
                placed.Add(at);
            }
        }
        var centre = Vector3.zero; foreach (var k in market) centre += new Vector3((k.x + 0.5f) * Cell, 0, (k.y + 0.5f) * Cell); centre /= market.Count;
        Debug.Log($"[market] the web city's market taken out: {market.Count} cells of {Cell:F0} m round {centre:F0}; {nProduce} pieces of produce, {nStalls} stalls, {nRoof} roof pieces, {nPosts} posts switched off; in their place {nBar} concrete barriers and {nCar} burnt-out cars");
        // a look at it
        var camGo = new GameObject("market cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 62f; cam.farClipPlane = 600f;
        var first = market.OrderBy(k => (new Vector3((k.x + 0.5f) * Cell, 0, (k.y + 0.5f) * Cell) - centre).sqrMagnitude).First();
        var mid = new Vector3((first.x + 0.5f) * Cell, 1.7f, (first.y + 0.5f) * Cell);
        for (int i = 0; i < 2; i++)
        {
            cam.transform.position = mid + (i == 0 ? new Vector3(-14, 0.3f, -3) : new Vector3(4, 9f, 16));
            cam.transform.LookAt(mid + (i == 0 ? Vector3.right * 20 : Vector3.zero));
            SceneBuilder.Shoot(cam, $"market_after_{i}.png");
        }
        Object.DestroyImmediate(camGo);
    }
}
