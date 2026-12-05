// The owner's own Blender building (Urban_Ruins_v3.blend, big apartment block only - Tools/blender/export_urban_ruin.py
// -> Models/Hero/urban_ruin.glb, 48 x 10.5 x 22 m, front face at local z = 0). It stands across the Corniche road
// from the sea, its front on the city-side pavement line, facing the road. The old buildings on that footprint are
// cut out of the city meshes (with everything that belonged to them) and drop out of the kit and the war detail.
using System.Linq;
using UnityEditor;
using UnityEngine;

public static partial class CityDetail
{
    const string UrbanRuinPath = Root + "/Models/Hero/urban_ruin.glb";
    const string Corniche = "كورنيش بنغازي";
    // Where the owner wants it (marked in the game, 3 Dec 2026): in place of the building there, its front on the
    // pavement of the nearest road and facing it. Null: the old search for a spot along the Corniche.
    static readonly Vector3? UrbanRuinAt = new Vector3(93.9f, 0f, -15.4f);
    // and the side the owner looked at it from (his heading 335 deg when he marked it, 49 m off): the window front faces this way
    static readonly Vector3 UrbanRuinFaces = new Vector3(0.423f, 0f, -0.906f);

    static void UrbanRuin()
    {
        AssetDatabase.ImportAsset(UrbanRuinPath, ImportAssetOptions.ForceUpdate);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(UrbanRuinPath);
        if (!asset) { Debug.Log("[ruin] no " + UrbanRuinPath + " - skipped"); return; }
        var mb = new Bounds(); bool first = true;
        foreach (var mf in asset.GetComponentsInChildren<MeshFilter>())
            foreach (var v in mf.sharedMesh.vertices) { var w = mf.transform.localToWorldMatrix.MultiplyPoint3x4(v); if (first) { mb = new Bounds(w, Vector3.zero); first = false; } else mb.Encapsulate(w); }
        float len = mb.size.x, dep = mb.size.z;
        var land = -SeaDirection(); var lh = SceneBuilder.FindLighthouse();

        var landmarkBounds = new System.Collections.Generic.List<Bounds>();
        var cityGo = GameObject.Find("Benghazi Corniche");
        if (cityGo) foreach (Transform ch in cityGo.transform)
            if (ch.name == "palace" || ch.name == "roundabout")
            { var rs = ch.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) continue; var lb = rs[0].bounds; foreach (var rr in rs) lb.Encapsulate(rr.bounds); landmarkBounds.Add(lb); }
        foreach (var (kc, kr) in keepOut) landmarkBounds.Add(new Bounds(kc, new Vector3(kr * 2, 50, kr * 2)));

        // candidate spots along the Corniche, on the city side
        (Vector3 front, Vector3 n, float score) best = (default, default, float.MaxValue);
        int rejDist = 0, rejRoad = 0, rejLand = 0, tried = 0; bool bestCorniche = false;
        // the Corniche first (city side); failing that, either side of the other main roads
        if (UrbanRuinAt == null)
        foreach (var r in roads.Where(x => x.name == Corniche || Main(x)))
            for (int k = 0; k < r.pts.Count - 1; k++)
            {
                var a = r.pts[k]; var d = r.pts[k + 1] - a; d.y = 0; float L = d.magnitude; if (L < 2) continue;
                var f = d / L; var n0 = new Vector3(-f.z, 0, f.x); if (Vector3.Dot(n0, land) < 0) n0 = -n0;  // inland
                bool isCorniche = r.name == Corniche;
                foreach (var n in isCorniche ? new[] { n0 } : new[] { n0, -n0 })
                for (float s = 0; s < L; s += 4f)
                {
                    var front = a + f * s + n * (r.half + 3.5f); front.y = 0; var f2 = f;          // pavement line on the city side
                    float dp = Vector2.Distance(new Vector2(front.x, front.z), new Vector2(player.x, player.z));
                    if (dp < 30 || dp > 420 || Vector3.Distance(front, lh) < 50 || Vector3.Distance(front, roundabout) < 40) { rejDist++; continue; }
                    // the whole footprint must be off every road
                    bool clear = true;
                    for (float u = -len / 2; u <= len / 2 && clear; u += 4f)
                        for (float v = 0.5f; v <= dep && clear; v += 2.5f)
                            if (StreetEdge(front + f * u + n * v, null, out _) < 0.5f) clear = false;
                    if (!clear) { rejRoad++; continue; }
                    // and well clear of the web city's landmarks (the arcade palace, the roundabout) - 4 m at least
                    for (float u = -len / 2 - 4; u <= len / 2 + 4 && clear; u += 2f)
                        for (float v = -4f; v <= dep + 4 && clear; v += 2f)
                        { var q = front + f * u + n * v; if (landmarkBounds.Any(lb => lb.Contains(new Vector3(q.x, lb.center.y, q.z)))) clear = false; }
                    if (!clear) { rejLand++; continue; }
                    tried++;
                    float score = Mathf.Abs(dp - 90f) + (isCorniche ? 0f : 80f);     // well in view from the start, the Corniche preferred
                    if (score < best.score) { best = (front, n, score); bestCorniche = isCorniche; }
                }
            }
        if (UrbanRuinAt is Vector3 want) best = (OwnerSpot(want, len, dep, landmarkBounds, out bestCorniche), default, 0f);
        if (UrbanRuinAt is Vector3) best.n = ownerN;
        Debug.Log($"[ruin] spots: {tried} fit, rejected {rejDist} (distance), {rejRoad} (on a road), {rejLand} (next to a landmark); landmark boxes " + string.Join(" ", landmarkBounds.Select(b => b.size.ToString("F0"))));
        if (best.score == float.MaxValue) { Debug.LogWarning("[ruin] no clear spot on the Corniche for the building"); return; }

        var fwd = -best.n;                                                           // faces the road
        var along = Vector3.Cross(Vector3.up, fwd);
        // footprint corners (with a 1 m margin) and the old buildings standing in it
        var c = best.front + best.n * (dep / 2);
        var foot = new System.Collections.Generic.List<Vector3>
        {
            c + along * (len / 2 + 1) + best.n * (dep / 2 + 1), c - along * (len / 2 + 1) + best.n * (dep / 2 + 1),
            c - along * (len / 2 + 1) - best.n * (dep / 2 + 1), c + along * (len / 2 + 1) - best.n * (dep / 2 + 1),
        };
        int gone = 0;
        // the building the owner marked goes whole, even where it reaches past the footprint
        if (UrbanRuinAt is Vector3 mark)
        {
            var hit = blds.Where(b => PolyDist(b.poly, mark) < 3f).OrderBy(b => PolyDist(b.poly, mark)).FirstOrDefault();
            if (hit != null) { cutPolys.Add(hit.poly); blds.Remove(hit); gone++; Debug.Log($"[ruin] the marked building at ({hit.c.x:F1}, {hit.c.z:F1}), {hit.area:F0} m2, {hit.h:F1} m high, taken out"); }
            else Debug.LogWarning("[ruin] no building within 3 m of the owner's mark");
        }
        foreach (var b in blds.ToList())
        {
            if (!(Inside(foot, b.c) || b.poly.Any(p => Inside(foot, p)) || foot.Any(p => Inside(b.poly, p)))) continue;
            cutPolys.Add(b.poly); blds.Remove(b); gone++;
        }
        keepOut.Add((c, Mathf.Max(len, dep) / 2 + 2f));

        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.name = "Landmark urban_ruin";
        go.transform.SetPositionAndRotation(best.front - fwd * 0f + Vector3.down * 0.02f, Quaternion.LookRotation(fwd));    // the glTF import puts the depth at local -z: so local -z runs inland and the window front faces the road
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            r.sharedMaterials = r.sharedMaterials.Select(m => { var u = HeroMat(m, "urban_ruin");
                if (u && (u.name.Contains("plaster") || u.name.Contains("concrete") || u.name.Contains("paint") || m.name.StartsWith("plaster") || m.name.StartsWith("concrete") || m.name.StartsWith("paint")))
                { u.SetColor("_BaseColor", Color.white); EditorUtility.SetDirty(u); }   // the owner's own textures as they are in Blender: no tint, no extra dirt
                return u; }).ToArray();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) { mf.gameObject.isStatic = true; if (!mf.GetComponent<Collider>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; }
        go.isStatic = true;
        heroPlaced.Add(go);
        var across = best.front - best.n * 45f; across.y = 1.7f;
        ReviewViews.Add((across + along * 10f, best.front + Vector3.up * 9f, "urban_ruin_road.png"));
        ReviewViews.Add((best.front - best.n * 14f + along * 20f + Vector3.up * 0f + Vector3.up * 1.7f, best.front + Vector3.up * 6f, "urban_ruin_close.png"));
        Debug.Log($"[ruin] the owner's building placed{(UrbanRuinAt != null ? " where he marked it" : "")} (Corniche: {bestCorniche}) at {best.front}, facing {fwd}, {len:F0} x {dep:F0} m; {gone} old buildings removed from its footprint");
    }

    static Vector3 ownerN;

    // the owner's spot: the nearest road to his mark, the pavement line on the mark's side, slid along the road (up
    // to 24 m) to the nearest place where the whole footprint is off every road and clear of the landmarks
    static Vector3 OwnerSpot(Vector3 want, float len, float dep, System.Collections.Generic.List<Bounds> landmarkBounds, out bool onCorniche)
    {
        Road road = null; Vector3 q = default, f = default; float bestD = float.MaxValue;
        foreach (var r in roads)
            for (int k = 0; k < r.pts.Count - 1; k++)
            {
                var a = r.pts[k]; var d = r.pts[k + 1] - a; d.y = 0; float L = d.magnitude; if (L < 1) continue;
                var dir = d / L; var w = want - a; w.y = 0;
                var p = a + dir * Mathf.Clamp(Vector3.Dot(w, dir), 0, L); p.y = 0;
                if (Vector3.Dot(p - new Vector3(want.x, 0, want.z), UrbanRuinFaces) < 2f) continue;     // only a road on the side he saw it from
                float dist = Vector3.Distance(p, new Vector3(want.x, 0, want.z)) - r.half;
                if (dist < bestD) { bestD = dist; road = r; q = p; f = dir; }
            }
        onCorniche = road != null && road.name == Corniche;
        if (road == null || bestD > 30f)
        {
            // no road on that side near enough: the front stands where he marked, facing the way he looked from
            ownerN = -UrbanRuinFaces;
            Debug.Log($"[ruin] owner's spot: no road within 30 m on his side ({(road == null ? "none" : bestD.ToString("F0") + " m")}) - front at the mark");
            return new Vector3(want.x, 0, want.z);
        }
        var n = new Vector3(-f.z, 0, f.x); if (Vector3.Dot(n, want - q) < 0) n = -n;       // towards the mark: inland from that road
        ownerN = n;
        Vector3 Front(float s) { var fr = q + f * s + n * (road.half + 3.5f); fr.y = 0; return fr; }
        bool Clear(Vector3 front)
        {
            for (float u = -len / 2; u <= len / 2; u += 4f)
                for (float v = 0.5f; v <= dep; v += 2.5f)
                    if (StreetEdge(front + f * u + n * v, null, out _) < 0.5f) return false;
            for (float u = -len / 2 - 4; u <= len / 2 + 4; u += 2f)
                for (float v = -4f; v <= dep + 4; v += 2f)
                { var p = front + f * u + n * v; if (landmarkBounds.Any(lb => lb.Contains(new Vector3(p.x, lb.center.y, p.z)))) return false; }
            return true;
        }
        for (float s = 0; s <= 24f; s += 2f)
            foreach (var sg in s == 0 ? new[] { 0f } : new[] { s, -s })
                if (Clear(Front(sg))) { Debug.Log($"[ruin] owner's spot: road '{road.name}' ({road.kind}), {bestD:F1} m from the mark, slid {sg:F0} m along it"); return Front(sg); }
        Debug.LogWarning($"[ruin] owner's spot: no clear footprint within 24 m of the mark on '{road.name}' - placed at the mark's own front anyway");
        return Front(0);
    }
}
