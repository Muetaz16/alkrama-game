// The owner's street pack in the city (Dec 2026; the pieces: StreetPackAssets). Three things:
//  1. the parked cars: the pack's wrecks - burnt out, shot up, rusted scrap, a van, a pickup - in the slots RealCars
//     leaves, turned as that car stood, in the battle area and (OuterCars) in the streets past it; a slot none of them
//     fits stays empty. A few of the burnt ones still burn (CarFire).
//  2. cover along the wide streets (the Corniche first, the avenues, the links): short staggered lines of concrete
//     barriers, whole and broken, a shipping container where the street is wide, drums in twos to fours beside them
//     (some on their sides), sandbag posts, a bus hulk or two, rubble at corners - always on the street's sides: a lane at
//     least 5.5 m wide is kept clear down every street for the BTR (3.0 m, agent radius 1.6) and the technicals, checked
//     at the end along every street in the battle area and freed where anything stands in it.
//  3. the telecom mast on the roof of a mid-height block (11-19 m, whole, room on the roof), seen from the Corniche,
//     away from the line the helicopter comes in on from the sea.
// Every piece is set on the ground by rays at its four corners and its middle: tilted with the street (not past 6 deg),
// sunk 3 cm so no corner floats, and not put where its box would cut into anything already there.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod CityDetail.StreetPackRun   (then GameplaySetup.NavOnly)
// CityDetail.Build calls StreetPack() last, so a full rebuild keeps it.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class CityDetail
{
    public static string StreetPackReport = "";
    static System.Random spr;
    static float SR() => (float)spr.NextDouble();
    static float SR(float a, float b) => a + (b - a) * SR();
    const float Lane = 5.5f;                         // the clear lane every street keeps
    static readonly Dictionary<string, int> spCount = new();
    static Transform spRoot, spCars;
    static Vector3 spLighthouse; static float spHalf;
    static readonly Dictionary<string, (GameObject prefab, StreetPackAssets.Info info)> spKit = new();

    public static void StreetPackRun()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        rnd = new System.Random(1911);
        Load();
        var p = GameObject.Find("Player"); player = p ? p.transform.position : new Vector3(9999, 0, 9999);
        bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
        StreetPack();
        Physics.queriesHitBackfaces = back;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    /// <summary>After the bake: from the Corniche's two ends, and from 40 places on the walkable map 50-130 m round the
    /// player's start, a way planned to his start as BattleSupport's and the technicals' agents plan it (the pack's cover
    /// band dear), and the BTR's hull (3.2 x 7.9 m) swept along each every metre. A piece of the pack it meets is taken
    /// out. Returns how many went (the caller bakes again).</summary>
    public static int ClearVehicleWays()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();               // as the bake left it, its mesh loaded
        if (scene.path != "Assets/Scenes/Corniche.unity") scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var root = GameObject.Find("Street Pack"); var pl = GameObject.Find("Player"); if (!root || !pl) return 0;
        Physics.SyncTransforms();
        var home = pl.transform.position;
        var routes = new List<(Vector3 a, Vector3 b)>();
        var cp = root.transform.Cast<Transform>().FirstOrDefault(x => x.name.StartsWith("corniche path"));
        if (cp && cp.childCount > 1) { var a0 = cp.GetChild(0).position; var a1 = cp.GetChild(cp.childCount - 1).position; routes.Add((a0, a1)); routes.Add((a1, a0)); routes.Add((a0, home)); routes.Add((a1, home)); }
        var r = new System.Random(11);
        for (int tries = 0; routes.Count < 48 && tries < 2000; tries++)
        {
            float ang = (float)r.NextDouble() * Mathf.PI * 2f, d = 50f + (float)r.NextDouble() * 80f;
            var q = home + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * d;
            if (!UnityEngine.AI.NavMesh.SamplePosition(q, out var nh, 4f, UnityEngine.AI.NavMesh.AllAreas)) continue;
            if (!Physics.CheckBox(nh.position + Vector3.up * 1.3f, new Vector3(4f, 1f, 4f), Quaternion.identity, ~((1 << 2) | (1 << 21)), QueryTriggerInteraction.Ignore))
                routes.Add((nh.position, home));
        }
        var gone = new HashSet<GameObject>(); int planned = 0;
        var half = new Vector3(1.62f + 0.1f, 1.05f - 0.15f, 3.95f + 0.1f); var centre = new Vector3(0, 1.25f + 0.15f, 0.05f);
        foreach (var (a, b) in routes)
        {
            var f = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = 0, areaMask = UnityEngine.AI.NavMesh.AllAreas }; f.SetAreaCost(CoverArea, 100f);
            var path = new UnityEngine.AI.NavMeshPath();
            if (!UnityEngine.AI.NavMesh.CalculatePath(a, b, f, path) || path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue;
            planned++;
            for (int i = 1; i < path.corners.Length; i++)
            {
                var p0 = path.corners[i - 1]; var p1 = path.corners[i]; var dv = p1 - p0; dv.y = 0; float l = dv.magnitude; if (l < 0.05f) continue;
                var rot = Quaternion.LookRotation(dv / l);
                for (float s = 0; s <= l; s += 1f)
                {
                    var g = Vector3.Lerp(p0, p1, s / l); if (Vector3.Distance(g, b) < 6f || Vector3.Distance(g, a) < 6f) continue;
                    foreach (var col in Physics.OverlapBox(g + rot * centre, half, rot, ~(1 << 2), QueryTriggerInteraction.Ignore))
                        for (var x = col.transform; x; x = x.parent)
                            if (x.parent == root.transform) { if (!x.name.StartsWith("corniche path") && !x.name.StartsWith("telecom")) gone.Add(x.gameObject); break; }
                }
            }
        }
        var kinds = gone.GroupBy(x => x.name.Split(' ')[0]).Select(k => $"{k.Key} {k.Count()}").ToList();   // read before they go
        foreach (var go in gone) Object.DestroyImmediate(go);
        Debug.Log($"[street] vehicle ways: {planned} of {routes.Count} planned on the baked mesh, the BTR's hull swept along them; pieces of the pack in the way taken out {gone.Count}{(gone.Count > 0 ? " (" + string.Join(", ", kinds) + ")" : "")}");
        if (gone.Count > 0) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
        return gone.Count;
    }

    /// <summary>Last: every piece of the pack down onto what is under it now (a drum stood on the edge of a piece the
    /// lanes or the vehicles' ways took out was left in the air), and the scene saved.</summary>
    public static void SettleAll()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Corniche.unity") scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var root = GameObject.Find("Street Pack"); if (!root) return;
        Physics.SyncTransforms(); int n = 0;
        foreach (Transform t in root.transform)
        {
            if (t.name.StartsWith("corniche path") || t.name.StartsWith("telecom")) continue;
            var y = t.position.y; Settle(t.gameObject, 1.2f); if (y - t.position.y > 0.08f) n++;
        }
        Debug.Log($"[street] settled again at the end: {n} pieces came down more than 8 cm");
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
    }

    static void StreetPack()
    {
        spr = new System.Random(2026); spCount.Clear(); spKit.Clear();
        foreach (var n in StreetPackAssets.Names())
        {
            var pf = StreetPackAssets.Prefab(n); if (!pf) { Debug.LogWarning($"[street] no prefab for {n} (StreetPackAssets.Build)"); continue; }
            spKit[n] = (pf, StreetPackAssets.Read(n));
        }
        if (spKit.Count == 0) { Debug.LogWarning("[street] no street pack pieces"); return; }
        var detail = GameObject.Find("City Detail");
        var old = GameObject.Find("Street Pack"); if (old) Object.DestroyImmediate(old);
        spRoot = new GameObject("Street Pack").transform; if (detail) spRoot.SetParent(detail.transform, false);
        spCars = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)) if (t.name == "Cars" && t.childCount > 0 && t.GetChild(0).GetComponent<LODGroup>()) { spCars = t; break; }
        // what an earlier run left among the city's cars: its wrecks out, the cars they stood in for back
        if (spCars)
            for (int i = spCars.childCount - 1; i >= 0; i--)
            {
                var c = spCars.GetChild(i);
                if (c.name.StartsWith("pack ")) Object.DestroyImmediate(c.gameObject);
                else if (c.name.StartsWith("replaced: ")) { c.name = c.name.Substring(10); c.gameObject.SetActive(true); }
            }
        spLighthouse = SceneBuilder.FindLighthouse();
        { var ah = spLighthouse - player; ah.y = 0; ah = ah.sqrMagnitude > 0.01f ? ah.normalized : Vector3.forward;
          btrA = new Vector3(player.x, 0, player.z) - ah * 95f; btrB = new Vector3(player.x, 0, player.z) - ah * 2f; }
        var mb = Object.FindFirstObjectByType<MapBoundary>(); spHalf = mb ? mb.half : 230f;
        Physics.SyncTransforms();

        var t0 = System.Diagnostics.Stopwatch.StartNew();
        CornichePath();
        laneRoads = roads.Where(x => Walkable(x) && x.kind != "service" && x.half * 2f >= Lane + 0.5f).ToList();
        int replaced = ReplaceCars();
        int stations = CoverStations();
        string mast = Mast();
        var (checkedM, freed, oldCars, blocked) = KeepLanes();
        int halos = CoverHalos();
        int outer = OuterCars();
        Physics.SyncTransforms();
        Debug.Log("[street] the owner's cars: " + string.Join(", ", carUsed.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}")));
        StreetPackReport = $"cars replaced {replaced}, past the battle area {outer}; cover stations {stations}; pieces: {string.Join(", ", spCount.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"))}; {mast}; " +
                           $"lanes: {checkedM:F0} m of street checked for a {Lane} m lane, {moved} wrecks moved aside out of it, {freed} pack pieces taken out of it, {oldCars} of the city's cars moved out of it, {blocked} points still narrower; vehicle halos {halos}; {t0.Elapsed.TotalSeconds:F1} s";
        Debug.Log("[street] " + StreetPackReport);
    }

    static bool InBattle(Vector3 p) => Mathf.Abs(p.x) < spHalf - 4f && Mathf.Abs(p.z) < spHalf - 4f;

    /// <summary>The Corniche's own line in the battle area (its longest stretch in the map data), left in the scene as
    /// markers ("Street Pack/corniche path", its children in order; the parent's name carries the half width) - the
    /// probe walks it for its pictures, its lane test and its frame time. The street bends: a straight line between its
    /// ends runs out over the sea wall.</summary>
    static void CornichePath()
    {
        var best = roads.Where(IsCorniche).Select(r => (r, pts: r.pts.Where(InBattle).ToList()))
                        .OrderByDescending(x => Enumerable.Range(0, Mathf.Max(0, x.pts.Count - 1)).Sum(i => Vector3.Distance(x.pts[i], x.pts[i + 1]))).FirstOrDefault();
        if (best.r == null || best.pts.Count < 2) { Debug.LogWarning("[street] no Corniche in the map data"); return; }
        var path = new GameObject($"corniche path half {best.r.half:F2}").transform; path.SetParent(spRoot, false);
        for (int i = 0; i < best.pts.Count; i++)
        {
            var q = best.pts[i]; if (Down(q, out var hh, out _)) q.y = hh.point.y;
            new GameObject($"p{i:00}").transform.SetParent(path, false); path.GetChild(i).position = q;
        }
        Debug.Log($"[street] the Corniche: {best.r.name} ({best.r.kind}, {best.r.w} m), {best.pts.Count} points from {best.pts[0]:F0} to {best.pts[^1]:F0}");
    }
    static bool Clear(Vector3 p, float r)
    {
        var q = new Vector2(p.x, p.z);
        if (Vector2.Distance(q, new Vector2(player.x, player.z)) < 12f + r) return false;               // where he starts
        if (Vector2.Distance(q, new Vector2(spLighthouse.x, spLighthouse.z)) < 48f + r) return false;    // the lighthouse grounds
        if (Vector2.Distance(q, new Vector2(roundabout.x, roundabout.z)) < 26f + r) return false;
        // the BTR's way in (BattleSupport.CallBtr): it stops 14 m behind the squad, 7 m to one side or the other, and
        // drives up from 75 m further back along the line of the attack (the start to the lighthouse) - kept open
        if (SegDist(new Vector3(p.x, 0, p.z), btrA, btrB) < 11f + r) return false;
        foreach (var (kc, kr) in keepOut) if (Vector2.Distance(q, new Vector2(kc.x, kc.z)) < kr + r) return false;
        return InBattle(p);
    }

    // ------------------------------------------------------------------ setting a piece down
    /// <summary>Stands the piece at p turned by yaw: on the ground under its four corners and middle, tilted with it,
    /// 3 cm into it; null if the ground there is broken (a kerb or a step under part of it), or it would cut into
    /// something. lying: a drum on its side (turned about its long axis first).</summary>
    static GameObject Put(string name, Vector3 p, float yaw, Transform parent, bool lying = false, string label = null, Collider ignore = null)
    {
        if (!spKit.TryGetValue(name, out var k)) return null;
        bool car = k.info.cat == "wreck_cars";
        var s = k.info.size;                                         // Blender: W (x), L (y), H (z)
        float hx = s[0] / 2, hz = s[1] / 2, h = s[2];
        var baseRot = lying ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
        if (lying) { hx = s[2] / 2; h = s[0]; }
        var yr = Quaternion.Euler(0, yaw, 0);
        var corners = new[] { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), Vector3.zero };
        var hits = new Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            var w = p + yr * corners[i];
            if (!Down(w, out var hh, out var mat)) { putFail = "no ground"; return null; }
            if (mat.StartsWith("LighthouseBase") || hh.collider.transform.IsChildOf(spRoot) || (spCars && hh.collider.transform.IsChildOf(spCars) && hh.collider != ignore)) { putFail = "on a piece or the lighthouse"; return null; }
            hits[i] = hh.point;
        }
        float lo = hits.Min(x => x.y), hi = hits.Max(x => x.y);
        // a step, a kerb under one end, a roof: a long piece may bridge a kerb, a drum 60 cm across may not (one side of it
        // stood 40 cm over the road)
        float uneven = car ? 0.5f : Mathf.Clamp(Mathf.Max(hx, hz) * 2f * 0.12f, 0.06f, 0.42f);
        if (hi - lo > uneven || lo < -0.3f || hi > 0.9f) { putFail = "uneven ground"; return null; }
        // the ground's plane under it (the four corners), its tilt held to 6 degrees
        var nrm = Vector3.Cross(hits[2] - hits[0], hits[1] - hits[3]).normalized; if (nrm.y < 0) nrm = -nrm;
        if (Vector3.Angle(nrm, Vector3.up) > 6f) nrm = Vector3.Slerp(Vector3.up, nrm, 6f / Vector3.Angle(nrm, Vector3.up));
        var rot = Quaternion.FromToRotation(Vector3.up, nrm) * yr;
        var mid = (hits[0] + hits[1] + hits[2] + hits[3]) / 4f;
        // the base on that plane (through the corners' middle), then lowered until no corner of it is above its own
        // ground, and 3 cm more: nothing floats, a dip in the road takes a corner a little deeper
        float PlaneY(Vector3 q) => mid.y - (nrm.x * (q.x - mid.x) + nrm.z * (q.z - mid.z)) / nrm.y;
        float floatBy = 0; for (int i = 0; i < 5; i++) floatBy = Mathf.Max(floatBy, PlaneY(hits[i]) - hits[i].y);
        var at = new Vector3(p.x, PlaneY(p) - floatBy - 0.03f, p.z);
        // cover stands out of every street's lane, not only its own: the map draws a divided avenue as two lines 10 m
        // apart, and a drum pushed off one line's lane stood in the other's (the BTR's hull met it there)
        if (!car && laneRoads != null)
        {
            float across = Mathf.Min(hx, hz);
            foreach (var lr in laneRoads)
                for (int i = 0; i < lr.pts.Count - 1; i++)
                    if (SegDist(new Vector3(p.x, 0, p.z), new Vector3(lr.pts[i].x, 0, lr.pts[i].z), new Vector3(lr.pts[i + 1].x, 0, lr.pts[i + 1].z)) < Lane / 2f + across - 0.4f)
                    { putFail = "in a lane"; return null; }
        }
        // nothing in the way: its box, lifted 22 cm off the ground (the road and the kerb are not things in the way)
        var centre = at + rot * new Vector3(0, 0.22f + (h - 0.22f) / 2f, 0);
        // (a wreck's box with its mirrors and bent panels is wider than its body: held in a little more)
        var half = new Vector3(hx * (car ? 0.88f : 0.96f), Mathf.Max(0.05f, (h - 0.22f) / 2f), hz * (car ? 0.93f : 0.96f));
        foreach (var c in Physics.OverlapBox(centre, half, rot, ~((1 << 21)), QueryTriggerInteraction.Ignore))
            if (c != ignore && !IsPalmTrunkTop(c)) { putFail = "in the way: " + (c.transform.parent ? c.transform.parent.name : c.name); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(k.prefab, parent);
        // a drum on its side: turned about Z its body lies along -X from the pivot, its axis at ground height - moved
        // half its length along +X and up by its radius
        go.transform.SetPositionAndRotation(at + (lying ? rot * new Vector3(s[2] / 2, s[0] / 2, 0) : Vector3.zero), rot * baseRot);
        if (label != null) go.name = label;
        Physics.SyncTransforms(); Settle(go);
        spCount[k.info.cat] = spCount.TryGetValue(k.info.cat, out var n) ? n + 1 : 1;
        return go;
    }
    static bool IsPalmTrunkTop(Collider c) => false;

    /// <summary>Down onto what it stands on: the lowest point of its mesh in each quarter of its footprint (a tyre, a
    /// corner of a block) against the ground under that point; the whole piece lowered by the smallest of those gaps and
    /// 3 cm more. (Set down by the corners of its box, a van with wide mirrors stood its tyres 7 cm off the road.)</summary>
    static void Settle(GameObject go, float maxDrop = 0.4f)
    {
        var mf = go.GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name == "LOD0"); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return;
        var m = mf.transform.localToWorldMatrix; var wc = mf.GetComponent<Renderer>() ? mf.GetComponent<Renderer>().bounds.center : go.transform.position;
        var r = new[] { go.transform.right, go.transform.forward, go.transform.up }.Select(x => new Vector3(x.x, 0, x.z)).OrderByDescending(x => x.sqrMagnitude).First().normalized; var fw = new Vector3(-r.z, 0, r.x);   // a drum on its side: its right points up
        var low = new Vector3?[4];
        foreach (var v in mf.sharedMesh.vertices)
        {
            var w = m.MultiplyPoint3x4(v); var d = w - wc; int q = (Vector3.Dot(d, r) >= 0 ? 1 : 0) + (Vector3.Dot(d, fw) >= 0 ? 2 : 0);
            if (low[q] == null || w.y < low[q].Value.y) low[q] = w;
        }
        float gap = float.MaxValue;
        foreach (var lq in low)
        {
            if (lq == null) continue;
            var hs = Physics.RaycastAll(lq.Value + Vector3.up * 0.5f, Vector3.down, 3f, ~(1 << 21), QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(go.transform)).OrderBy(h => h.distance).ToList();
            if (hs.Count == 0) continue; gap = Mathf.Min(gap, lq.Value.y - hs[0].point.y);
        }
        if (gap != float.MaxValue && gap > -0.02f && gap < maxDrop) { go.transform.position -= Vector3.up * (gap + 0.03f); Physics.SyncTransforms(); }
    }
    static string putFail = "";
    static Vector3 btrA, btrB;
    static List<Road> laneRoads;

    // ------------------------------------------------------------------ 1. the parked cars
    static readonly string[] Sedans = { "car_accent_burnt", "car_burnt", "car_destroyed", "car_old_scrap", "car_opel_white_wrecked" };
    static readonly string[] Bigger = { "car_suv_wrecked", "pickup_wrecked", "van_dirty", "van_old" };
    static readonly HashSet<string> BurntKinds = new() { "car_accent_burnt", "car_burnt", "car_old_scrap", "van_old", "car_destroyed" };

    // THE STAGE'S CARS ARE THE OWNER'S TEN AND NO OTHERS (his list, 16 Dec 2026): these nine in the parking slots and the bus hulk
    // on the wide streets. The narrow old van (1.70 m) fitted wherever nothing else did and stood there 80 times over: now the
    // least used comes first, and one of the same kind within 22 m puts a kind at the back.
    static readonly Dictionary<string, int> carUsed = new();
    static readonly List<(string kind, Vector3 at)> carAt = new();
    static float CarShare(string k) => k == "van_old" || k == "van_dirty" || k == "pickup_wrecked" ? 0.7f : 1f;      // a few more cars than vans
    static List<string> CarOrder(Vector3 p) => Sedans.Concat(Bigger).Where(spKit.ContainsKey)
        .Select(k => (k, w: (carUsed.TryGetValue(k, out var u) ? u : 0) / CarShare(k) + SR() * 2f + (carAt.Any(x => x.kind == k && (x.at - p).sqrMagnitude < 22f * 22f) ? 60f : 0f)))
        .OrderBy(x => x.w).Select(x => x.k).ToList();
    static void CarStands(string k, Vector3 p) { carUsed[k] = (carUsed.TryGetValue(k, out var u) ? u : 0) + 1; carAt.Add((k, p)); }

    static int ReplaceCars()
    {
        if (!spCars) { Debug.LogWarning("[street] no city cars to replace"); return 0; }
        carUsed.Clear(); carAt.Clear();
        int n = 0, fire = 0, i = 0; var failed = new Dictionary<string, int>();
        var cars = spCars.Cast<Transform>().Where(c => c.gameObject.activeSelf && InBattle(c.position) && !c.name.StartsWith("saloon")).ToList();
        foreach (var c in cars)
        {
            i++;
            var yaw = c.eulerAngles.y;
            c.gameObject.SetActive(false); Physics.SyncTransforms();
            GameObject go = null; float flip = SR() < 0.5f ? 0f : 180f;
            // where the car stood, else a little aside or along (a wreck is wider than the car, its neighbours close)
            var spots = new[] { Vector3.zero, c.right * 0.35f, -c.right * 0.35f, c.forward * 0.6f, -c.forward * 0.6f, c.right * 0.7f, -c.right * 0.7f, c.right * 1.0f, -c.right * 1.0f, c.forward * 1.2f, -c.forward * 1.2f };
            foreach (var pick in CarOrder(c.position))
            {
                string label = $"pack {pick} {(BurntKinds.Contains(pick) ? "burnt" : "wreck")}";
                foreach (var dv in spots) { go = Put(pick, c.position + dv, yaw + flip, spCars, false, label); if (go) break; }
                if (go) { CarStands(pick, go.transform.position); if (BurntKinds.Contains(pick) && fire < 5 && SR() < 0.22f) { go.AddComponent<CarFire>(); go.name += " burning"; fire++; } break; }
            }
            if (!go)
            {
                c.name = "replaced: " + c.name;                                          // nothing of his fits: the place stays empty
                var why = putFail.StartsWith("in the way: ") ? "in the way: " + System.Text.RegularExpressions.Regex.Replace(putFail.Substring(12), @"[\d_ ()]+$", "") : putFail;
                failed[why] = failed.TryGetValue(why, out var fn) ? fn + 1 : 1; continue;
            }
            go.isStatic = false;
            c.name = "replaced: " + c.name;
            n++;
        }
        Debug.Log($"[street] parked cars in the battle area {cars.Count}: {n} became the pack's wrecks ({fire} still burning); no wreck fitted for {failed.Values.Sum()}: {string.Join(", ", failed.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key} {x.Value}"))}");
        return n;
    }

    /// <summary>The slots past the battle area (seen over the rooftops, from the air and from the sea): the pack's wrecks too, on a
    /// random sequence of their own so the battle area's cover is the same with them or without. A slot nothing fits is switched
    /// off: the old cars that used to fill these streets must never be seen again (the owner, 16 Dec 2026).</summary>
    static int OuterCars()
    {
        if (!spCars) return 0;
        var keep = spr; spr = new System.Random(2027); int n = 0;
        foreach (var c in spCars.Cast<Transform>().Where(c => c.gameObject.activeSelf && !c.name.StartsWith("pack ") && !InBattle(c.position)).ToList())
        {
            c.gameObject.SetActive(false); Physics.SyncTransforms(); GameObject go = null;
            foreach (var pick in CarOrder(c.position))
            {
                foreach (var dv in new[] { Vector3.zero, c.right * 0.5f, -c.right * 0.5f, c.forward * 0.7f, -c.forward * 0.7f }) { go = Put(pick, c.position + dv, c.eulerAngles.y, spCars, false, $"pack {pick} {(BurntKinds.Contains(pick) ? "burnt" : "wreck")}"); if (go) break; }
                if (go) { CarStands(pick, go.transform.position); break; }
            }
            c.name = "replaced: " + c.name; if (go) { go.isStatic = false; n++; }
        }
        spr = keep; return n;
    }

    // ------------------------------------------------------------------ 2. cover along the wide streets
    static bool Wide(Road r) => Walkable(r) && r.kind != "service" && (Main(r) || r.w >= 8f);
    static bool IsCorniche(Road r) => r.name.Contains("كورنيش");          // "كورنيش"

    static int CoverStations()
    {
        int stations = 0, buses = 0; int side = 1;
        foreach (var r in roads.Where(Wide).OrderByDescending(IsCorniche))
        {
            float gapMin = IsCorniche(r) ? 16f : 24f, gapMax = IsCorniche(r) ? 26f : 38f;
            float carry = SR(4f, 12f);
            for (int k = 0; k < r.pts.Count - 1; k++)
            {
                var a = r.pts[k]; var b = r.pts[k + 1]; var d = b - a; d.y = 0; float L = d.magnitude; if (L < 4f) { carry -= L; continue; }
                var f = d / L; var nn = new Vector3(-f.z, 0, f.x);
                for (float s = carry; s < L; s += SR(gapMin, gapMax))
                {
                    carry = 0;
                    var c = a + f * s; if (!Clear(c, 6f)) continue;
                    side = -side;                                                           // staggered: one side, then the other
                    float band = r.half - 3.0f - Lane / 2f + 2.75f;                         // room between the lane and the street's edge
                    float roll = SR();
                    bool ok = false;
                    // up to four burnt-out buses on the wide streets: by chance, or at the latest at the 6th, 15th, 24th and 33rd station
                    if (buses < 4 && r.half >= 6.4f && (roll < 0.07f || stations >= 6 + buses * 9)) { ok = Bus(c, f, nn * side, r); if (ok) buses++; }
                    if (ok) { }
                    else if (r.half >= 6.4f && roll < 0.30f) ok = ContainerPost(c, f, nn * side, r);
                    else if (roll < 0.72f) ok = BarrierLine(c, f, nn * side, r);
                    else if (roll < 0.86f) ok = SandbagPost(c, f, nn * side, r);
                    else ok = DrumsAndRubble(c, f, nn * side, r);
                    if (ok) stations++;
                }
                carry = Mathf.Max(0, carry);
            }
            // where a side street leaves it: two barriers a little way in, on one side of the side street's mouth
            foreach (var sideRoad in roads.Where(x => Walkable(x) && x != r && x.kind != "service"))
                foreach (var end in new[] { (sideRoad.pts[0], sideRoad.pts[Mathf.Min(1, sideRoad.pts.Count - 1)]), (sideRoad.pts[^1], sideRoad.pts[Mathf.Max(0, sideRoad.pts.Count - 2)]) })
                {
                    float dist = float.MaxValue; for (int k = 0; k < r.pts.Count - 1; k++) dist = Mathf.Min(dist, SegDist(end.Item1, r.pts[k], r.pts[k + 1]));
                    if (dist > r.half + 2f) continue;
                    var into = end.Item2 - end.Item1; into.y = 0; if (into.magnitude < 9f) continue; into.Normalize();
                    var at = end.Item1 + into * SR(7f, 11f); if (!Clear(at, 4f) || SR() < 0.45f) continue;
                    var across = new Vector3(-into.z, 0, into.x) * (SR() < 0.5f ? 1 : -1);
                    if (BarrierLine(at, into, across, sideRoad, 2)) stations++;
                }
        }
        return stations;
    }

    // the piece's middle on the street's side, outside the lane: lateral distance from the centre line
    static float Outside(Road r, float halfWidthAcross) => Mathf.Max(Lane / 2f + 0.25f + halfWidthAcross, r.half - 0.35f - halfWidthAcross);

    static bool BarrierLine(Vector3 c, Vector3 f, Vector3 sideN, Road r, int count = 0)
    {
        int n = count > 0 ? count : 2 + spr.Next(3);
        var lineYaw = Quaternion.LookRotation(f).eulerAngles.y + SR(-14f, 14f);
        float lat = Outside(r, 0.45f); if (lat + 0.45f > r.half + 0.2f) return false;
        int placed = 0; float along = -(n - 1) * 1.35f;
        for (int i = 0; i < n; i++, along += SR(2.4f, 3.1f))
        {
            string kind = SR() < 0.4f ? "barrier_damaged" : "barrier_a";
            if (kind == "barrier_damaged" && SR() < 0.5f) along += 0.9f;            // a broken one is longer: a gap after it
            var p = c + f * along + sideN * (lat + SR(-0.25f, 0.15f));
            float yaw = lineYaw + (i % 2 == 0 ? SR(6f, 20f) : -SR(6f, 20f));       // staggered, a chicane's teeth
            if (Put(kind, p, yaw, spRoot)) placed++;
        }
        if (placed > 0 && SR() < 0.55f) Drums(c + f * (along + 0.6f) + sideN * (lat + 0.2f), f, sideN);
        return placed > 0;
    }

    static bool ContainerPost(Vector3 c, Vector3 f, Vector3 sideN, Road r)
    {
        var kinds = new[] { "container", "container_rusty", "container_rusty_3" }.Where(spKit.ContainsKey).ToArray(); if (kinds.Length == 0) return false;
        float ang = SR(-18f, 18f);
        // a container turned off the street's line reaches further across it: keep its far corner out of the lane
        float across = 1.22f * Mathf.Cos(ang * Mathf.Deg2Rad) + 3.03f * Mathf.Abs(Mathf.Sin(ang * Mathf.Deg2Rad));
        float lat = Outside(r, across); if (lat + across > r.half + 1.5f) return false;
        var p = c + sideN * lat;
        var go = Put(kinds[spr.Next(kinds.Length)], p, Quaternion.LookRotation(f).eulerAngles.y + ang, spRoot);
        if (!go) return false;
        Drums(p + f * SR(3.6f, 4.4f) * (SR() < 0.5f ? 1 : -1) + sideN * SR(-0.3f, 0.3f), f, sideN);
        return true;
    }

    static bool Bus(Vector3 c, Vector3 f, Vector3 sideN, Road r)
    {
        float lat = Outside(r, 1.35f); if (lat + 1.35f > r.half + 1.0f) return false;
        return Put("bus_wreck_rusty", c + sideN * lat, Quaternion.LookRotation(f).eulerAngles.y + SR(-6f, 6f) + (SR() < 0.5f ? 180f : 0f), spRoot, false, null) != null;
    }

    static bool SandbagPost(Vector3 c, Vector3 f, Vector3 sideN, Road r)
    {
        float lat = Outside(r, 0.5f); if (lat > r.half + 0.3f) return false;
        var yaw = Quaternion.LookRotation(f).eulerAngles.y + SR(-25f, 25f);
        bool a = Put("sandbags", c + sideN * lat, yaw, spRoot);
        bool b = Put("barrier_a", c + f * SR(2.6f, 3.4f) + sideN * (lat - 0.1f), yaw + SR(-15f, 15f), spRoot);
        if (a || b) Drums(c - f * SR(2.2f, 2.8f) + sideN * lat, f, sideN);
        return a || b;
    }

    static bool DrumsAndRubble(Vector3 c, Vector3 f, Vector3 sideN, Road r)
    {
        bool any = Drums(c + sideN * Outside(r, 0.6f), f, sideN) > 0;
        // rubble off the carriageway, at the foot of the buildings
        var off = c + sideN * (r.half + SR(1.5f, 3.0f));
        if (spKit.ContainsKey("rubble") && Ground(off, out _, true) && Put("rubble", off, SR(0, 360), spRoot)) any = true;
        return any;
    }

    /// <summary>Two to four drums together: mostly standing, one now and then on its side.</summary>
    static int Drums(Vector3 c, Vector3 f, Vector3 sideN)
    {
        var kinds = new[] { "barrel_a", "barrel_blue_rusty" }.Where(spKit.ContainsKey).ToArray(); if (kinds.Length == 0) return 0;
        int n = 2 + spr.Next(3), placed = 0;
        for (int i = 0; i < n; i++)
        {
            var p = c + f * (SR(-0.75f, 0.75f)) + sideN * SR(-0.45f, 0.45f);
            bool lying = i == n - 1 && SR() < 0.35f;
            if (Put(kinds[spr.Next(kinds.Length)], p, SR(0, 360), spRoot, lying)) placed++;
        }
        return placed;
    }

    // ------------------------------------------------------------------ 3. the telecom mast
    static string Mast()
    {
        if (!spKit.TryGetValue("telecom_tower", out var k)) return "mast: none";
        var corniche = roads.Where(IsCorniche).ToList();
        var sea = SeaDirection();
        float foot = Mathf.Max(k.info.size[0], k.info.size[1]) / 2f + 0.4f;             // half its base, and a margin
        (Bld b, Vector3 at, float y, float score) best = (null, default, 0, -1);
        foreach (var b in blds)
        {
            if (b.ruined || b.h < 11f || b.h > 19f || b.area < 120f || !InBattle(b.c)) continue;
            if (Vector3.Distance(new Vector3(b.c.x, 0, b.c.z), new Vector3(spLighthouse.x, 0, spLighthouse.z)) < 110f) continue;   // not by the lighthouse
            var toB = b.c - player; toB.y = 0;
            float offLine = Vector3.Cross(sea.normalized, toB).magnitude;                // off the line the Mi-24 comes in on (sea -> him)
            if (offLine < 90f || toB.magnitude < 70f) continue;
            float toCorniche = corniche.Count == 0 ? 0 : corniche.Min(r => Enumerable.Range(0, r.pts.Count - 1).Min(i => SegDist(b.c, r.pts[i], r.pts[i + 1])));
            if (toCorniche > 160f) continue;
            // a flat patch of roof for the base: every ray of a grid over the base meets the same slab
            foreach (var p in RoofSpots(b, foot))
            {
                if (!RoofFlat(p, foot, out var y)) continue;
                if (y < b.h - 3.5f || y > b.h + 3.5f) continue;
                float score = 200f - toCorniche + Mathf.Min(offLine, 200f) * 0.2f - Mathf.Abs(b.h - 15f) * 2f;
                if (score > best.score) best = (b, p, y, score);
                break;
            }
        }
        if (best.b == null) return "mast: no roof found";
        var go = (GameObject)PrefabUtility.InstantiatePrefab(k.prefab, spRoot);
        go.name = "telecom mast";
        go.transform.SetPositionAndRotation(new Vector3(best.at.x, best.y - 0.03f, best.at.z), Quaternion.Euler(0, SR(0, 90), 0));
        // a red warning lamp at the top (no light of its own: a glowing lens, as aviation lamps read by day)
        var top = go.GetComponentsInChildren<MeshFilter>().First(m => m.name == "LOD0").sharedMesh.bounds.max.y;
        var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(lamp.GetComponent<Collider>());
        lamp.name = "warning lamp"; lamp.transform.SetParent(go.transform, false); lamp.transform.localPosition = new Vector3(0, top + 0.12f, 0); lamp.transform.localScale = Vector3.one * 0.32f;
        var lm = AssetDatabase.LoadAssetAtPath<Material>(StreetPackAssets.MatDir + "/warning_lamp.mat");
        if (!lm)
        {
            lm = new Material(Shader.Find("Universal Render Pipeline/Lit")); lm.SetColor("_BaseColor", new Color(0.5f, 0.02f, 0.02f)); lm.SetFloat("_Smoothness", 0.8f);
            lm.EnableKeyword("_EMISSION"); lm.SetColor("_EmissionColor", new Color(2.2f, 0.08f, 0.05f)); lm.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; lm.enableInstancing = true;
            AssetDatabase.CreateAsset(lm, StreetPackAssets.MatDir + "/warning_lamp.mat");
        }
        lamp.GetComponent<MeshRenderer>().sharedMaterial = lm;
        spCount["telecom_tower"] = 1;
        var at = go.transform.position;
        return $"mast on a block {best.b.h:F0} m high (roof at {best.y:F2} m, {best.b.area:F0} m2) at ({at.x:F1}, {at.z:F1}), {Vector3.Distance(new Vector3(at.x, 0, at.z), new Vector3(player.x, 0, player.z)):F0} m from the start";
    }

    static IEnumerable<Vector3> RoofSpots(Bld b, float foot)
    {
        // the middle first, then a grid over the footprint, nearest the middle first, each far enough in from the edge
        var pts = new List<Vector3> { b.c };
        float minX = b.poly.Min(v => v.x), maxX = b.poly.Max(v => v.x), minZ = b.poly.Min(v => v.z), maxZ = b.poly.Max(v => v.z);
        for (float x = minX; x <= maxX; x += 1.5f) for (float z = minZ; z <= maxZ; z += 1.5f) pts.Add(new Vector3(x, 0, z));
        foreach (var p in pts.OrderBy(p => (p - b.c).sqrMagnitude))
        {
            if (!Inside(b.poly, p)) continue;
            float edge = float.MaxValue; for (int i = 0; i < b.poly.Count; i++) edge = Mathf.Min(edge, SegDist(p, b.poly[i], b.poly[(i + 1) % b.poly.Count]));
            if (edge < foot + 1.6f) continue;                                             // the parapet and the edge stay clear
            yield return p;
        }
    }

    static bool RoofFlat(Vector3 p, float foot, out float y)
    {
        y = 0; var ys = new List<float>();
        for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++)
        {
            var q = p + new Vector3(i * foot / 2f, 0, j * foot / 2f);
            if (!Physics.Raycast(new Vector3(q.x, 90f, q.z), Vector3.down, out var h, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            ys.Add(h.point.y);
        }
        y = ys.Max(); return ys.Max() - ys.Min() < 0.08f && y > 8f;
        // (a stair house, a water tank or a dish under any ray: not flat)
    }

    // ------------------------------------------------------------------ the lane, kept
    /// <summary>Down every street in the battle area, every 2 m: a box the lane's width (5.5 m, from 0.35 m to 2.4 m off
    /// the ground) must fit somewhere across the street, within 1.5 m of where it fitted 2 m before (a vehicle steers, it
    /// does not jump). Where nothing fits, the pack's piece in the way is taken away (or a city car that stands in the
    /// lane is put back out of it); what still does not fit is counted.</summary>
    static (float, int, int, int) KeepLanes()
    {
        float metres = 0; int freed = 0, cars = 0, blocked = 0; moved = 0;
        foreach (var r in roads.Where(x => Walkable(x) && x.kind != "service" && x.half * 2f >= Lane + 0.5f))
        {
            float prev = 0; bool have = false;
            for (int k = 0; k < r.pts.Count - 1; k++)
            {
                var a = r.pts[k]; var b = r.pts[k + 1]; var d = b - a; d.y = 0; float L = d.magnitude; if (L < 0.5f) continue;
                var f = d / L; var nn = new Vector3(-f.z, 0, f.x); var rot = Quaternion.LookRotation(f);
                for (float s = 0; s < L; s += 2f)
                {
                    var c = a + f * s; if (!InBattle(c)) { have = false; continue; }
                    if (!OnRoad(c, out var gy)) { have = false; continue; }               // a bridge, a gap in the asphalt: not this street's lane here
                    metres += 2f;
                    float reach = Mathf.Max(0f, r.half - Lane / 2f - 0.2f);
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        float? fit = null;
                        for (float off = 0; off <= reach + 0.01f && fit == null; off += 0.5f)
                            foreach (var o in off == 0 ? new[] { 0f } : new[] { off, -off })
                            {
                                if (have && Mathf.Abs(o - prev) > 1.5f) continue;
                                if (!Physics.CheckBox(c + nn * o + Vector3.up * (gy + 1.375f), new Vector3(Lane / 2f, 1.025f, 1f), rot, ~((1 << 21)), QueryTriggerInteraction.Ignore)) { fit = o; break; }
                            }
                        if (fit != null) { prev = fit.Value; have = true; break; }
                        // what stands in it, nearest the middle first: the pack's own pieces go, a city car is hidden
                        var blockers = Physics.OverlapBox(c + nn * prev + Vector3.up * (gy + 1.375f), new Vector3(Lane / 2f, 1.025f, 1f), rot, ~((1 << 21)), QueryTriggerInteraction.Ignore)
                            .Select(x => x.transform).Select(t => PackPiece(t)).Where(t => t != null).Distinct().ToList();
                        if (blockers.Count == 0) { blocked++; have = false; break; }
                        foreach (var t in blockers)
                        {
                            if (t.name.StartsWith("pack ") && Aside(t, c + nn * prev, nn)) { moved++; continue; }
                            if (t.name.StartsWith("pack ") || t.IsChildOf(spRoot)) { Object.DestroyImmediate(t.gameObject); freed++; }
                            else { t.gameObject.SetActive(false); t.name = "replaced: " + t.name; cars++; }
                        }
                        Physics.SyncTransforms();
                    }
                }
            }
        }
        return (metres, freed, cars, blocked);
    }

    /// <summary>The walkable map's "Cover" area (3) round every piece of the pack, its footprint and 2 m more on
    /// each side: the same cost as the street for a man (he still runs to the barrier), a high one for the BTR's agent
    /// (BtrUnit), which keeps it on the open lanes - the shortest way for a man threads between two barriers 0.7 m
    /// apart, where a 3 m hull is pushed back out of them (NoClip) and stalls.</summary>
    public const int CoverArea = 3;
    static int CoverHalos()
    {
        int n = 0;
        var pieces = spRoot.Cast<Transform>().Where(t => !t.name.StartsWith("corniche path") && t.name != "telecom mast").ToList();
        if (spCars) pieces.AddRange(spCars.Cast<Transform>().Where(t => t.name.StartsWith("pack ") && t.gameObject.activeSelf));
        foreach (var t in pieces)
        {
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
            // the footprint in the piece's own frame (it may be turned): its LOD0 mesh's bounds
            var mf = t.GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name == "LOD0"); if (!mf || !mf.sharedMesh) continue;
            var b = mf.sharedMesh.bounds; var lossy = mf.transform.lossyScale;
            var v = new GameObject("vehicle halo").AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
            v.transform.SetParent(mf.transform, false);
            v.center = new Vector3(b.center.x, b.min.y + 1.5f / Mathf.Max(lossy.y, 1e-3f), b.center.z);
            v.size = new Vector3(b.size.x + 4.0f / Mathf.Max(lossy.x, 1e-3f), 3.0f / Mathf.Max(lossy.y, 1e-3f), b.size.z + 4.0f / Mathf.Max(lossy.z, 1e-3f));
            v.area = CoverArea; n++;
        }
        return n;
    }

    static int moved;
    /// <summary>A wreck of the pack standing into the lane, set down again up to 1.5 m further from the lane's middle
    /// (the same wreck, turned the same, still burning if it was); false if it fits nowhere there.</summary>
    static bool Aside(Transform t, Vector3 laneMid, Vector3 across)
    {
        var parts = t.name.Split(' '); if (parts.Length < 2 || !spKit.ContainsKey(parts[1])) return false;
        var away = Vector3.Dot(t.position - laneMid, across) >= 0 ? across : -across;
        var at = t.position; var yaw = t.eulerAngles.y; string name = t.name; bool fire = t.GetComponent<CarFire>();
        t.gameObject.SetActive(false); Physics.SyncTransforms();
        for (float d = 0.3f; d <= 1.51f; d += 0.3f)
        {
            var go = Put(parts[1], at + away * d, yaw, spCars, false, name);
            if (!go) continue;
            go.isStatic = false; if (fire) go.AddComponent<CarFire>();
            Object.DestroyImmediate(t.gameObject); Physics.SyncTransforms(); return true;
        }
        t.gameObject.SetActive(true); Physics.SyncTransforms(); return false;
    }

    /// <summary>The pack piece or city car a collider belongs to (null: a building, a lamp, the street - left alone).</summary>
    static Transform PackPiece(Transform t)
    {
        for (var p = t; p; p = p.parent)
        {
            if (p.parent == spRoot) return p;
            if (spCars && p.parent == spCars) return p;
        }
        return null;
    }
}
