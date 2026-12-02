// Buildings you can storm: a real doorway where the facade already shows its door, a door leaf on a hinge (E),
// and the inside of the building laid out from its footprint - stair hall behind the door, rooms either side,
// a concrete stair to the first floor, furniture and war damage.
//
// How a building is opened. The web city is a few merged meshes for the whole map and the kit facade
// (CityDetail.Kit.cs) is merged per material in 64 m cells, so nothing can simply be switched off. Instead:
//   - the kit's own pieces are found in the merged meshes as separate boxes: the door slab (Detail_KitDoor), the
//     window panes (Detail_KitGlass), the dark backing of a broken window (Detail_KitDark). The door slab is taken
//     out and replaced by a leaf on a hinge; the panes of the windows that get opened are taken out
//   - the old wall behind them (and the flat dirt / soot decals in front) is cut along the same rectangles: only the
//     triangles that cross an opening leave the city mesh, and come back clipped as "Frag_*" meshes of the same
//     material, so the street side looks exactly as before except for the holes
//   - an inner wall leaf with the same holes, floors, ceilings, partitions and the stair are built new, with
//     colliders, so bodies and bullets meet walls from the inside too
// The meshes that had to be changed are swapped for copies kept in Detail/Interiors.asset; what each object had
// before is remembered on the "Interiors" root (InteriorShell), so a second run first puts everything back.
//
// The inside is laid out in metres on the footprint: x along the door wall, z into the building, mapped onto the
// real four corners, so the rooms fit a slightly skewed plot exactly.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod Interiors.Run
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class Interiors
{
    const string Root = "Assets/Benghazi", MatDir = Root + "/Materials", PH = Root + "/Textures/PolyHaven", PH2 = Root + "/Textures/PolyHaven2k", Gen = Root + "/Textures/Generated";
    const string MeshAsset = Root + "/Detail/Interiors.asset", ScenePath = "Assets/Scenes/Corniche.unity", RootName = "Interiors";
    const float FloorH = 3.2f;                    // one storey of the web city and of the kit (CityDetail.War.cs)
    const float Leaf = 0.15f;                     // inner leaf of the outside walls (the old wall and the kit skin are in front of it)
    const float PartT = 0.13f;                    // partitions
    const float OpenW = 1.4f, OpenH = 2.1f;       // inside door openings: wide, because the walkable map is baked for a 0.5 m agent
    const float StepG = 0.25f, StepR = 0.19f;     // stair going and rise (old flats: steep)
    const float Landing = 1.75f;                  // first-floor landing between the top step and the back wall
    const int MaxBuildings = 16;
    const float MaxDist = 300f, MinDist = 10f;    // from the player's start

    static readonly HashSet<string> DecalMats = new() { "Detail_WallGrime", "Detail_Pocks", "Detail_Soot", "Detail_Graffiti", "Detail_ShellHole", "Detail_RainStreak" };

    // ---------- entry points ----------
    public static void Run()
    {
        HdrpSetup.BeginUrp();
        var scene = EditorSceneManager.OpenScene(ScenePath);
        Apply();
        HdrpSetup.ConvertAll();
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        GameplaySetup.NavOnly();                  // the walkable map has to take in the new floors and stairs
    }

    // the scene must be open; CityDetail.Build must have run (it makes the facades this reads)
    public static void Apply()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Restore();
        var city = GameObject.Find("Benghazi Corniche"); var detail = GameObject.Find("City Detail");
        if (!city || !detail) { Debug.LogWarning("[interiors] no 'Benghazi Corniche' / 'City Detail' in the scene - nothing done"); return; }
        var playerGo = GameObject.Find("Player");
        var player = playerGo ? playerGo.transform.position : Vector3.zero;
        Physics.SyncTransforms();
        bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = false;
        try
        {
            Materials();
            var blds = LoadBuildings();
            GatherKit(detail, player);
            Debug.Log($"[interiors] {blds.Count} footprints; kit pieces near the start: {doors.Count} door slabs, {panes.Count} panes, {darks.Count} dark backings, {shutters.Count} shop shutters; {decals.Count} decal meshes");

            // pick: nearest first, each one checked against the real scene
            var plans = new List<Plan>(); var skipped = new Dictionary<string, int>(); int looked = 0;
            foreach (var b in blds.OrderBy(b => Flat(b.c - player).sqrMagnitude))
            {
                float d = Flat(b.c - player).magnitude;
                if (d < MinDist) continue;
                if (d > MaxDist || plans.Count >= MaxBuildings) break;
                looked++;
                var plan = Evaluate(b, blds, city.transform, player, out string why);
                if (plan == null)
                {
                    skipped[Short(why)] = skipped.TryGetValue(Short(why), out int n) ? n + 1 : 1;
                    if (d < 120f) Debug.Log($"[interiors] skip #{b.id} at {b.c.x:F0} {b.c.z:F0} ({d:F0} m): {why}");
                    continue;
                }
                plan.dist = d; plans.Add(plan);
            }
            Debug.Log($"[interiors] looked at {looked} buildings within {MaxDist} m, {plans.Count} can be entered. Not taken: " + string.Join(", ", skipped.OrderByDescending(k => k.Value).Select(k => $"{k.Value} x {k.Key}")));
            if (plans.Count == 0) return;

            var root = new GameObject(RootName); var shell = root.AddComponent<InteriorShell>();
            Directory.CreateDirectory(Path.GetDirectoryName(MeshAsset));
            var holder = new Mesh { name = "Interiors" }; AssetDatabase.CreateAsset(holder, MeshAsset);
            var remove = new Dictionary<MeshFilter, HashSet<int>>(); var walls = new List<Wall>(); int tris = 0;
            foreach (var plan in plans)
            {
                var bd = new Builder(plan, remove);
                string line = bd.Build(root.transform, holder);
                foreach (var w in plan.w) if (w.holes.Count > 0) walls.Add(w);
                tris += bd.tris; shell.buildings.Add(line);
                Debug.Log("[interiors] " + line);
            }
            int openShops = BuildOpenShops(city.transform, player, plans, walls, remove, root.transform);
            Carve(city, walls, remove, shell, holder, root.transform);
            AssetDatabase.SaveAssets();
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"[interiors] {plans.Count} buildings + {openShops} furnished open shops/garages opened, {tris / 1000}k triangles of interior, {shell.filters.Count} city / detail meshes swapped for cut copies, {clock.Elapsed.TotalSeconds:F1} s");
        }
        finally { Physics.queriesHitBackfaces = back; doors.Clear(); panes.Clear(); darks.Clear(); shutters.Clear(); decals.Clear(); }
    }

    static string Short(string why) { int i = why.IndexOf(':'); return i > 0 ? why.Substring(0, i) : why; }
    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

    // put back what the last run changed and delete what it made
    // what an earlier run made is taken away again, and the meshes it cut are put back. The rebuild calls this
    // BEFORE the facades are made again: with the old doorsteps and inner walls still standing, the facade kit
    // finds something in the doorway and leaves the door off - and that building can then not be opened
    public static void Clear() => Restore();
    static void Restore()
    {
        var root = GameObject.Find(RootName);
        if (root)
        {
            var sh = root.GetComponent<InteriorShell>(); int n = 0;
            if (sh)
                for (int i = 0; i < sh.filters.Count && i < sh.originals.Count; i++)
                {
                    var mf = sh.filters[i]; if (!mf) continue;                                   // the street detail was rebuilt since
                    var cur = mf.sharedMesh;
                    if (cur && AssetDatabase.GetAssetPath(cur) != MeshAsset) continue;            // CityDetail.Build already gave it a fresh mesh
                    var orig = sh.originals[i];
                    if (!orig) { var src = PrefabUtility.GetCorrespondingObjectFromSource(mf); orig = src ? src.sharedMesh : null; }
                    if (!orig) { Debug.LogWarning($"[interiors] could not restore the mesh of '{mf.name}' - run CityDetail.Build"); continue; }
                    mf.sharedMesh = orig; if (mf.TryGetComponent<MeshCollider>(out var mc)) mc.sharedMesh = orig;
                    n++;
                }
            Object.DestroyImmediate(root);
            Debug.Log($"[interiors] previous run removed, {n} meshes restored");
        }
        AssetDatabase.DeleteAsset(MeshAsset);
    }

    // ---------- the map ----------
    class Bld { public List<Vector3> poly = new(); public Vector3 c; public float h, minX, maxX, minZ, maxZ; public bool ruined; public int id; }

    static List<Bld> LoadBuildings()
    {
        var map = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Root + "/Data/benghazi_corniche.json"));
        var list = new List<Bld>(); int id = 0;
        foreach (Dictionary<string, object> b in (List<object>)map["buildings"])
        {
            var bd = new Bld { id = id++, ruined = b.TryGetValue("ruined", out var ru) && ru is bool rb && rb, h = b.TryGetValue("h", out var hv) ? System.Convert.ToSingle(hv) : 0f };
            foreach (var q in (List<object>)b["poly"]) { var l = (List<object>)q; bd.poly.Add(new Vector3(-System.Convert.ToSingle(l[0]), 0, System.Convert.ToSingle(l[1]))); }   // web x -> Unity -x
            if (bd.poly.Count < 3) continue;
            bd.c = bd.poly.Aggregate(Vector3.zero, (s, v) => s + v) / bd.poly.Count;
            bd.minX = bd.poly.Min(p => p.x); bd.maxX = bd.poly.Max(p => p.x); bd.minZ = bd.poly.Min(p => p.z); bd.maxZ = bd.poly.Max(p => p.z);
            list.Add(bd);
        }
        return list;
    }

    static bool Inside(List<Vector3> poly, Vector3 p)
    {
        bool c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i]; var b = poly[j];
            if ((a.z > p.z) != (b.z > p.z) && p.x < (b.x - a.x) * (p.z - a.z) / (b.z - a.z + 1e-6f) + a.x) c = !c;
        }
        return c;
    }
    static float EdgeDist(List<Vector3> poly, Vector3 p)
    {
        float best = float.MaxValue;
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count]; var ab = new Vector2(b.x - a.x, b.z - a.z); var ap = new Vector2(p.x - a.x, p.z - a.z);
            float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            best = Mathf.Min(best, (ap - ab * t).magnitude);
        }
        return best;
    }

    // the outline without doubled points and without points on a straight run; null unless four corners are left
    static List<Vector3> Simplify(List<Vector3> poly)
    {
        var p = new List<Vector3>(poly);
        if (p.Count > 1 && (p[0] - p[p.Count - 1]).sqrMagnitude < 1e-4f) p.RemoveAt(p.Count - 1);
        for (bool again = true; again && p.Count > 4;)
        {
            again = false;
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[(i + p.Count - 1) % p.Count]; var b = p[i]; var c = p[(i + 1) % p.Count];
                var u = b - a; var v = c - b;
                if (u.magnitude < 0.05f || v.magnitude < 0.05f || Vector3.Angle(u, v) < 7f) { p.RemoveAt(i); again = true; break; }
            }
        }
        return p.Count == 4 ? p : null;
    }

    // ---------- the kit pieces, found again in the merged facade meshes ----------
    class Comp { public MeshFilter mf; public List<int> tris = new(); public List<Vector3> pts = new(); public Vector3 c; }
    static readonly List<Comp> doors = new(), panes = new(), darks = new(), shutters = new();
    static readonly List<MeshFilter> decals = new();

    static void GatherKit(GameObject detail, Vector3 player)
    {
        doors.Clear(); panes.Clear(); darks.Clear(); shutters.Clear(); decals.Clear();
        foreach (var mf in detail.GetComponentsInChildren<MeshFilter>(false))
        {
            var mr = mf.GetComponent<MeshRenderer>(); if (!mr || !mf.sharedMesh || !mr.sharedMaterial) continue;
            string mn = mr.sharedMaterial.name;
            var list = mn == "Detail_KitDoor" ? doors : mn == "Detail_KitGlass" ? panes : mn == "Detail_KitDark" ? darks : mn == "Detail_KitShopShutter" ? shutters : null;
            if (list == null && !DecalMats.Contains(mn)) continue;
            if (Mathf.Sqrt(mr.bounds.SqrDistance(new Vector3(player.x, mr.bounds.center.y, player.z))) > MaxDist + 40f) continue;
            if (list == null) decals.Add(mf); else list.AddRange(Split(mf));
        }
    }

    // every box of a merged kit mesh on its own: triangles that share a corner position belong together
    static List<Comp> Split(MeshFilter mf)
    {
        var mesh = mf.sharedMesh; var M = mf.transform.localToWorldMatrix;
        var v = mesh.vertices; var tr = mesh.GetTriangles(0);
        var ids = new int[v.Length]; var pos = new List<Vector3>(); var weld = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < v.Length; i++)
        {
            var w = M.MultiplyPoint3x4(v[i]); var key = (Mathf.RoundToInt(w.x * 400f), Mathf.RoundToInt(w.y * 400f), Mathf.RoundToInt(w.z * 400f));
            if (!weld.TryGetValue(key, out int id)) { id = pos.Count; weld[key] = id; pos.Add(w); }
            ids[i] = id;
        }
        var parent = new int[pos.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
        for (int k = 0; k + 2 < tr.Length; k += 3) { Union(ids[tr[k]], ids[tr[k + 1]]); Union(ids[tr[k]], ids[tr[k + 2]]); }
        var by = new Dictionary<int, Comp>();
        for (int k = 0; k + 2 < tr.Length; k += 3)
        {
            int r = Find(ids[tr[k]]);
            if (!by.TryGetValue(r, out var c)) by[r] = c = new Comp { mf = mf };
            c.tris.Add(k);
        }
        for (int i = 0; i < pos.Count; i++) if (by.TryGetValue(Find(i), out var c)) c.pts.Add(pos[i]);
        foreach (var c in by.Values) c.c = c.pts.Aggregate(Vector3.zero, (s, q) => s + q) / c.pts.Count;
        return by.Values.ToList();
    }

    // ---------- one building's plan ----------
    struct Hole { public float u0, u1, y0, y1; }
    // an outside wall: O on the old wall's surface at ground level, f along it, n out of the building
    class Wall
    {
        public Vector3 O, f, n; public float L, inset; public bool free; public Bounds box;
        public List<Hole> holes = new();                                  // door and opened windows (for the cut)
        public List<(float a, float b, int levels)> blocked = new();      // partitions and stairs behind this wall: no window there
    }
    class Win { public int wall, level; public float u0, u1, y0, y1; public Comp comp; public bool open, vault, broken; }
    class Plan
    {
        public Bld b; public Wall[] w = new Wall[4];                     // w[0] is the wall with the door
        public Vector3 A, B, C, D; public float W, Dp, sy, dist;         // inner corners: A-B along the door wall, D-C at the back
        public int floors, levels;
        public Comp door; public float du0, du1, dy0, dy1, dw0, dw1, xd;  // the kit's door slab on w[0]; xd = its middle along A-B
        public List<Win> wins = new(); public List<(int wall, float u0, float u1)> shops = new();
    }

    static bool Measure(Comp c, Wall w, out float u0, out float u1, out float d0, out float d1, out float y0, out float y1)
    {
        u0 = d0 = y0 = float.MaxValue; u1 = d1 = y1 = float.MinValue;
        foreach (var p in c.pts)
        {
            var r = p - w.O; float u = Vector3.Dot(r, w.f), d = Vector3.Dot(r, w.n);
            if (u < u0) u0 = u; if (u > u1) u1 = u; if (d < d0) d0 = d; if (d > d1) d1 = d; if (p.y < y0) y0 = p.y; if (p.y > y1) y1 = p.y;
        }
        return d0 > -0.1f && d1 < 0.4f && u0 > 0.15f && u1 < w.L - 0.15f;     // on this wall's face
    }

    static bool WallHit(Vector3 from, Vector3 dir, float len, Transform city, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue;
        foreach (var h in Physics.RaycastAll(from, dir, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.distance < bd && h.collider.transform.IsChildOf(city) && Vector3.Dot(h.normal, -dir) > 0.7f) { bd = h.distance; best = h; }
        return bd < float.MaxValue;
    }

    static bool Cross2(Vector3 p, Vector3 d, Vector3 q, Vector3 e, out Vector3 x)
    {
        x = default; float det = d.x * e.z - d.z * e.x; if (Mathf.Abs(det) < 1e-4f) return false;
        float t = ((q.x - p.x) * e.z - (q.z - p.z) * e.x) / det; x = new Vector3(p.x + d.x * t, 0, p.z + d.z * t); return true;
    }

    static Plan Evaluate(Bld b, List<Bld> all, Transform city, Vector3 player, out string why)
    {
        why = null;
        if (b.ruined) { why = "ruined"; return null; }
        int floors = Mathf.Max(1, Mathf.RoundToInt(b.h / FloorH)); float sy = b.h / (floors * FloorH);
        if (b.h < 3f || sy < 0.9f || sy > 1.25f) { why = $"storey height: {b.h:F1} m in {floors} floors"; return null; }
        var q = Simplify(b.poly);
        if (q == null) { why = "footprint: not four-sided"; return null; }
        for (int i = 0; i < 4; i++)
        {
            float ang = Vector3.Angle(q[i] - q[(i + 3) % 4], q[(i + 1) % 4] - q[i]);
            if (Mathf.Abs(ang - 90f) > 16f) { why = $"footprint: corner of {180 - ang:F0} degrees"; return null; }
        }
        foreach (var o in all)
        {
            if (o == b || o.minX > b.maxX || o.maxX < b.minX || o.minZ > b.maxZ || o.maxZ < b.minZ) continue;
            if (o.poly.Any(p => Inside(q, p) && EdgeDist(q, p) > 0.5f) || q.Any(p => Inside(o.poly, p) && EdgeDist(o.poly, p) > 0.5f)) { why = "overlaps another footprint"; return null; }
        }

        // the four walls as they really stand in the city (three rays each at two heights)
        var ctr = (q[0] + q[1] + q[2] + q[3]) / 4f; var tmp = new Wall[4];
        for (int k = 0; k < 4; k++)
        {
            var a = q[k]; var c = q[(k + 1) % 4]; var d = c - a; d.y = 0; float L = d.magnitude; var f = d / L;
            var n = new Vector3(-f.z, 0, f.x); if (Vector3.Dot(n, (a + c) / 2 - ctr) < 0) n = -n;
            var ins = new List<float>();
            foreach (float s in new[] { 0.25f, 0.5f, 0.75f })
                foreach (float y in new[] { 1.5f, 2.5f })
                    if (WallHit(a + f * (L * s) + n * 1.6f + Vector3.up * y, -n, 2.8f, city, out var h)) ins.Add(Vector3.Dot(h.point - a, n));
            ins.Sort();
            var w = new Wall { f = f, n = n, L = L, free = ins.Count >= 3 && Mathf.Abs(ins[ins.Count / 2]) < 0.8f };
            w.inset = w.free ? ins[ins.Count / 2] : 0f;
            w.O = new Vector3(a.x, 0, a.z) + n * w.inset;
            tmp[k] = w;
        }
        if (tmp.Count(w => w.free) < 2) { why = "walls: the old building does not stand here (cut or collapsed)"; return null; }

        // the door the facade already shows: the kit's slab, 12 cm above the ground, about 1.25 x 2.3 m
        int e0 = -1; Comp door = null; float bestD = float.MaxValue; float rad = (q[0] - ctr).magnitude + 3f;
        for (int k = 0; k < 4; k++)
        {
            if (!tmp[k].free) continue;
            foreach (var c in doors)
            {
                if (Flat(c.c - ctr).magnitude > rad || !Measure(c, tmp[k], out float u0, out float u1, out float d0, out float d1, out float y0, out float y1)) continue;
                if (d1 - d0 > 0.09f || y0 < 0.05f || y0 > 0.3f || y1 - y0 < 2.0f * sy || y1 - y0 > 2.6f * sy) continue;     // (an arch's inner door starts at the ground: not this)
                if (u1 - u0 < 1.0f || u1 - u0 > 1.8f || y1 < 2.1f) continue;
                float dd = Flat(c.c - player).sqrMagnitude; if (dd < bestD) { bestD = dd; e0 = k; door = c; }
            }
        }
        if (door == null) { why = "no door on its facade"; return null; }

        var p0 = new Plan { b = b, floors = floors, sy = sy, door = door };
        for (int k = 0; k < 4; k++) p0.w[k] = tmp[(e0 + k) % 4];
        Measure(door, p0.w[0], out p0.du0, out p0.du1, out p0.dw0, out p0.dw1, out p0.dy0, out p0.dy1);

        // inner corners: where the inner faces of neighbouring walls meet
        var J = new Vector3[4];
        for (int k = 0; k < 4; k++)
        {
            var w1 = p0.w[(k + 3) % 4]; var w2 = p0.w[k];
            if (!Cross2(w1.O - w1.n * Leaf, w1.f, w2.O - w2.n * Leaf, w2.f, out J[k]) || !Inside(q, J[k])) { why = "footprint: inner corners do not close"; return null; }
        }
        p0.A = J[0]; p0.B = J[1]; p0.C = J[2]; p0.D = J[3];
        p0.W = ((p0.B - p0.A).magnitude + (p0.C - p0.D).magnitude) / 2f; p0.Dp = ((p0.D - p0.A).magnitude + (p0.C - p0.B).magnitude) / 2f;
        if (p0.W < 6.8f || p0.Dp < 6.0f) { why = $"too small: {p0.W:F1} x {p0.Dp:F1} m inside"; return null; }
        var ab = p0.B - p0.A;
        var doorMid = p0.w[0].O + p0.w[0].f * ((p0.du0 + p0.du1) / 2f);
        p0.xd = p0.W * Vector3.Dot(doorMid - p0.A, ab) / ab.sqrMagnitude;
        float dw = p0.du1 - p0.du0;
        if (p0.xd - dw / 2 < 0.3f || p0.xd + dw / 2 > p0.W - 0.3f) { why = "door: too near a corner"; return null; }

        // the roof is where the map says, and nothing stands inside the old box
        float roof = float.MinValue;
        foreach (var h in Physics.RaycastAll(new Vector3(ctr.x, 80f, ctr.z), Vector3.down, 120f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.collider.transform.IsChildOf(city) && h.normal.y > 0.85f && h.point.y > roof && h.point.y < b.h + 1.2f) roof = h.point.y;
        if (Mathf.Abs(roof - b.h) > 1.0f) { why = $"roof: found at {roof:F1} m, the map says {b.h:F1}"; return null; }
        var mid = (p0.A + p0.B + p0.C + p0.D) / 4f; var rot = Quaternion.LookRotation((p0.D - p0.A).normalized, Vector3.up);
        var half = new Vector3(p0.W / 2 - 0.5f, 1.0f, p0.Dp / 2 - 0.5f);
        var inside = Physics.OverlapBox(mid + Vector3.up * 1.5f, half, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (inside.Length > 0) { why = $"not empty inside: '{inside[0].name}' is in the way"; return null; }
        var wd = p0.w[0];
        if (Physics.CheckBox(doorMid + wd.n * 1.15f + Vector3.up * 1.15f, new Vector3(0.45f, 0.6f, 0.45f), Quaternion.LookRotation(wd.n), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        { why = "door: something stands in front of it on the street"; return null; }

        // first floor too, if the building has one, the stair fits and that storey is empty as well
        int nSt = Mathf.Max(8, Mathf.RoundToInt((FloorH * sy - 0.14f * sy) / StepR));
        p0.levels = floors >= 2 && p0.Dp - Landing - nSt * StepG >= 2.6f ? 2 : 1;
        if (p0.levels == 2 && Physics.OverlapBox(mid + Vector3.up * (FloorH * sy + 1.5f), half, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Length > 0) p0.levels = 1;

        // windows the facade shows on the storeys that get an inside: glass panes, and broken windows (dark backing)
        for (int k = 0; k < 4; k++)
        {
            var w = p0.w[k]; if (!w.free) continue;
            w.box = new Bounds(w.O + w.f * (w.L / 2) + Vector3.up * (b.h / 2), Vector3.zero);
            w.box.Encapsulate(w.O - w.n * 0.6f - w.f * 0.6f - Vector3.up); w.box.Encapsulate(w.O + w.f * (w.L + 0.6f) + w.n * 0.8f + Vector3.up * (b.h + 1f));
            w.box.Encapsulate(w.O + w.f * (w.L + 0.6f) - w.n * 0.6f); w.box.Encapsulate(w.O - w.f * 0.6f + w.n * 0.8f);
            foreach (var (list, broken) in new[] { (panes, false), (darks, true) })
                foreach (var c in list)
                {
                    if (Flat(c.c - ctr).magnitude > rad || !Measure(c, w, out float u0, out float u1, out float d0, out float d1, out float y0, out float y1)) continue;
                    int lv = Mathf.FloorToInt((y0 + 0.1f) / (FloorH * sy)); float rel = (y0 - lv * FloorH * sy) / sy, hgt = (y1 - y0) / sy;
                    if (lv < 0 || lv >= p0.levels || u1 - u0 < 1.0f || u1 - u0 > 2.2f) continue;
                    if (broken ? (d1 - d0 > 0.026f || rel < 0.9f || rel > 1.0f || hgt < 1.7f || hgt > 1.9f)      // win_broken only (a closed shutter's backing is 3 cm thick)
                               : (d1 - d0 > 0.035f || rel < 0.85f || rel > 1.1f || hgt < 1.3f)) continue;        // window panes, not balcony doors or the transom over a door
                    p0.wins.Add(new Win { wall = k, level = lv, u0 = u0, u1 = u1, y0 = y0, y1 = y1, comp = c, broken = broken });
                }
            foreach (var c in shutters)
                if (Flat(c.c - ctr).magnitude <= rad && Measure(c, w, out float u0, out float u1, out _, out _, out float y0, out _) && y0 < 1.6f && u1 - u0 > 2.2f) p0.shops.Add((k, u0, u1));
        }
        return p0;
    }

    // ---------- materials ----------
    static Material[] mWall; static Material mCeil, mTile, mConc, mWood, mWoodL, mFabric, mSofa, mMetal, mWhite, mCounter, mRubble, mPlaster, mPock, mRug, mCard, mDark, mStone, mLeafIn, mShopIn;
    static readonly HashSet<Material> farMats = new(), noShadow = new();

    static Material Mat(string name, Color c, float smooth = 0.06f, float metal = 0f, string ph = null, string ph2 = null, string tex = null, float tile = 1f)
    {
        var path = $"{MatDir}/Interior_{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Interior_" + name }; AssetDatabase.CreateAsset(m, path); }
        Texture2D d = null, nr = null;
        if (ph != null) { d = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH}/{ph}_diff_1k.jpg"); nr = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH}/{ph}_nor_gl_1k.jpg"); }
        if (ph2 != null) { d = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH2}/{ph2}_diff_2k.jpg"); nr = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH2}/{ph2}_nor_gl_2k.jpg"); }
        if (tex != null) d = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Gen}/{tex}.png");
        m.SetTexture("_BaseMap", d); m.SetTextureScale("_BaseMap", Vector2.one * tile);
        m.SetTexture("_BumpMap", nr); if (nr) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        return m;
    }

    // dusty and dim: the rooms are lit by what comes through the openings, the surfaces must not shine back
    static void Materials()
    {
        Directory.CreateDirectory(MatDir);
        farMats.Clear(); noShadow.Clear();
        mWall = new[]
        {
            Mat("Wall0", new Color(0.62f, 0.57f, 0.47f), ph2: "painted_plaster_wall"),      // cream
            Mat("Wall1", new Color(0.5f, 0.56f, 0.5f), ph2: "painted_plaster_wall"),        // the pale green of old Libyan flats
            Mat("Wall2", new Color(0.5f, 0.54f, 0.6f), ph2: "damaged_plaster"),             // washed blue, peeling
        };
        mCeil = Mat("Ceiling", new Color(0.6f, 0.58f, 0.54f), ph: "plastered_wall_02");
        mTile = Mat("FloorTiles", new Color(0.6f, 0.54f, 0.46f), smooth: 0.22f, ph: "worn_tile_floor", tile: 1.2f);
        mConc = Mat("StairConcrete", new Color(0.7f, 0.68f, 0.64f), ph: "cracked_concrete_wall");
        mWood = Mat("WoodDark", new Color(0.55f, 0.4f, 0.3f), smooth: 0.15f, ph: "rough_pine_door");
        mWoodL = Mat("WoodPainted", new Color(0.82f, 0.78f, 0.68f), smooth: 0.12f, ph: "wood_peeling_paint_weathered");
        mFabric = Mat("Mattress", new Color(0.56f, 0.52f, 0.44f), smooth: 0.02f, tex: "NoiseGrey");
        mSofa = Mat("SofaCloth", new Color(0.3f, 0.2f, 0.17f), smooth: 0.02f, tex: "NoiseGrey");
        mMetal = Mat("MetalFrame", new Color(0.75f, 0.72f, 0.7f), smooth: 0.25f, metal: 0.6f, ph: "rusty_metal_02");
        mWhite = Mat("Enamel", new Color(0.66f, 0.66f, 0.62f), smooth: 0.35f, tex: "NoiseGrey");
        mCounter = Mat("CounterTop", new Color(0.56f, 0.54f, 0.5f), smooth: 0.3f, ph: "concrete_wall_008");
        mRubble = Mat("Rubble", new Color(0.85f, 0.82f, 0.76f), smooth: 0.03f, ph: "concrete_debris");
        mPlaster = Mat("PlasterChips", new Color(0.7f, 0.67f, 0.6f), smooth: 0.03f, ph: "plastered_wall_02");
        mPock = Mat("BulletPock", new Color(0.05f, 0.045f, 0.04f), smooth: 0f);
        mRug = Mat("Rug", new Color(0.33f, 0.1f, 0.09f), smooth: 0.02f, tex: "NoiseGrey");
        mCard = Mat("Cardboard", new Color(0.47f, 0.37f, 0.25f), smooth: 0.04f, tex: "NoiseGrey");
        mDark = Mat("DarkPlastic", new Color(0.05f, 0.05f, 0.055f), smooth: 0.3f);
        mLeafIn = Mat("WoodDoorLeaf", new Color(0.8f, 0.72f, 0.62f), smooth: 0.12f, ph: "wood_peeling_paint_weathered");
        mStone = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Detail_KitStone.mat"); if (!mStone) mStone = mConc;
        mShopIn = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Detail_KitShopShutter.mat"); if (!mShopIn) mShopIn = mMetal;
        // the shell is drawn at any distance (through an opened window you must not see the sky); the dressing is not
        foreach (var m in mWall) farMats.Add(m);
        farMats.Add(mCeil); farMats.Add(mTile); farMats.Add(mConc); farMats.Add(mStone);
        noShadow.Add(mPock); noShadow.Add(mRubble); noShadow.Add(mPlaster); noShadow.Add(mRug);
    }

    // ---------- geometry ----------
    class Buf { public List<Vector3> v = new(), n = new(); public List<Vector2> uv = new(); public List<int> t = new(); }

    static void Quad(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 ctr)
    {
        var nr = Vector3.Cross(p1 - p0, p3 - p0); if (nr.sqrMagnitude < 1e-10f) return; nr.Normalize();
        if (Vector3.Dot(nr, (p0 + p1 + p2 + p3) / 4f - ctr) < 0) { (p1, p3) = (p3, p1); nr = -nr; }      // faces away from the middle of its box
        int i = b.v.Count;
        var hz = Mathf.Abs(nr.y) > 0.7f ? Vector3.right : Vector3.Cross(Vector3.up, nr).normalized;
        foreach (var p in new[] { p0, p1, p2, p3 })
        {
            b.v.Add(p); b.n.Add(nr);
            b.uv.Add(Mathf.Abs(nr.y) > 0.7f ? new Vector2(p.x, p.z) * 0.5f : new Vector2(Vector3.Dot(p, hz), p.y) * 0.5f);      // metres, 2 m per tile like the kit
        }
        b.t.Add(i); b.t.Add(i + 1); b.t.Add(i + 2); b.t.Add(i); b.t.Add(i + 2); b.t.Add(i + 3);
    }
    // corner k of a box: bit 0 = along x, bit 1 = up, bit 2 = along z.  Faces: -x +x -y +y -z +z
    static readonly int[][] Faces = { new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 }, new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 } };
    const int Top = 8, Bottom = 4, NoTop = 63 & ~8, NoOut = 63 & ~32;

    static Mesh ToMesh(Buf b, string name, bool render)
    {
        var m = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(b.v); m.SetTriangles(b.t, 0);
        if (render) { m.SetNormals(b.n); m.SetUVs(0, b.uv); m.RecalculateTangents(); }
        m.RecalculateBounds();
        return m;
    }

    struct Frame
    {
        public Vector2 o, ax, az; public float y;            // a spot in the plan: u runs along ax, v along az (metres), y is the floor
        public Frame At(float u, float v, float deg = 0f)
        {
            var f = this; f.o = o + ax * u + az * v;
            if (deg != 0f) { float c = Mathf.Cos(deg * Mathf.Deg2Rad), s = Mathf.Sin(deg * Mathf.Deg2Rad); f.ax = ax * c + az * s; f.az = az * c - ax * s; }
            return f;
        }
    }

    const int Corr = 0, Living = 1, Bedroom = 2, Kitchen = 3, Shop = 4, Store = 5;
    static readonly string[] TypeNames = { "hall", "sitting room", "bedroom", "kitchen", "shop", "store" };
    class Room
    {
        public int level, type; public float x0, x1, z0, z1;
        public List<(float a, float b, bool all)>[] blocked = { new(), new(), new(), new() };     // along each side: openings (all) and windows (tall things only)
        public List<Vector4> bodies = new(), clear = new();                                      // furniture, and floor that must stay free (x0, z0, x1, z1)
    }
    static bool Overlap(Vector4 a, Vector4 b, float m = 0f) => a.x < b.z + m && a.z > b.x - m && a.y < b.w + m && a.w > b.y - m;

    // ---------- one building ----------
    class Builder
    {
        readonly Plan p; readonly Dictionary<MeshFilter, HashSet<int>> remove;
        readonly Dictionary<Material, Buf> vis = new(); readonly Buf[] col = { null, new Buf(), new Buf(), new Buf() };      // 1 walls and floors, 2 furniture, 3 loose things (not in the walkable map)
        readonly List<Room> rooms = new(); readonly List<(int level, bool alongZ, float c, float a, float b)> openings = new();
        System.Random rnd; Material wallMat;
        float W, Dp, sy, yF, lo, hi, cx0, cx1, zs, zw0; int levels, nSt; bool stair;
        public int tris;

        public Builder(Plan plan, Dictionary<MeshFilter, HashSet<int>> rem) { p = plan; remove = rem; }

        float R() => (float)rnd.NextDouble();
        float R(float a, float b) => a + (b - a) * R();
        float FloorTop(int l) => l == 0 ? yF : l * FloorH * sy;
        float CeilBottom(int l) => (l + 1) * FloorH * sy - 0.22f;
        Vector3 P(float x, float z) { float s = x / W, t = z / Dp; return Vector3.LerpUnclamped(Vector3.LerpUnclamped(p.A, p.B, s), Vector3.LerpUnclamped(p.D, p.C, s), t); }
        Vector3 P(Vector2 l) => P(l.x, l.y);
        Buf Vis(Material m) { if (!vis.TryGetValue(m, out var b)) vis[m] = b = new Buf(); return b; }

        void Hexa(Material m, Vector3[] c, int collide, int mask = 63)
        {
            var ctr = Vector3.zero; foreach (var q in c) ctr += q; ctr /= 8f;
            for (int f = 0; f < 6; f++)
            {
                var F = Faces[f];
                if (m && (mask >> f & 1) != 0) Quad(Vis(m), c[F[0]], c[F[1]], c[F[2]], c[F[3]], ctr);
                if (collide != 0) Quad(col[collide], c[F[0]], c[F[1]], c[F[2]], c[F[3]], ctr);
            }
        }
        // a box in plan metres (x along the door wall, z into the building)
        void LBox(Material m, float x0, float x1, float z0, float z1, float y0, float y1, int collide, int mask = 63)
        {
            if (x1 - x0 < 0.005f || z1 - z0 < 0.005f || y1 - y0 < 0.003f) return;
            var c = new Vector3[8];
            for (int k = 0; k < 8; k++) c[k] = P((k & 1) != 0 ? x1 : x0, (k & 4) != 0 ? z1 : z0) + Vector3.up * ((k & 2) != 0 ? y1 : y0);
            Hexa(m, c, collide, mask);
        }
        // a box on an outside wall: u along it, d out of the building (0 = the old wall's face)
        void WBox(Material m, Wall w, float u0, float u1, float d0, float d1, float y0, float y1, int collide, int mask = 63)
        {
            if (u1 - u0 < 0.005f || y1 - y0 < 0.005f) return;
            var c = new Vector3[8];
            for (int k = 0; k < 8; k++) c[k] = w.O + w.f * ((k & 1) != 0 ? u1 : u0) + w.n * ((k & 4) != 0 ? d1 : d0) + Vector3.up * ((k & 2) != 0 ? y1 : y0);
            Hexa(m, c, collide, mask);
        }
        // a box at a spot in a room
        void FBox(Material m, Frame f, float u0, float u1, float v0, float v1, float y0, float y1, int collide = 0)
        {
            var c = new Vector3[8];
            for (int k = 0; k < 8; k++) c[k] = P(f.o + f.ax * ((k & 1) != 0 ? u1 : u0) + f.az * ((k & 4) != 0 ? v1 : v0)) + Vector3.up * (f.y + ((k & 2) != 0 ? y1 : y0));
            Hexa(m, c, collide);
        }
        static Vector4 RectOf(Frame f, float u0, float u1, float v0, float v1)
        {
            var r = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (var q in new[] { f.o + f.ax * u0 + f.az * v0, f.o + f.ax * u1 + f.az * v0, f.o + f.ax * u0 + f.az * v1, f.o + f.ax * u1 + f.az * v1 })
            { r.x = Mathf.Min(r.x, q.x); r.y = Mathf.Min(r.y, q.y); r.z = Mathf.Max(r.z, q.x); r.w = Mathf.Max(r.w, q.y); }
            return r;
        }

        // plan coordinate (x for the front and back walls, z for the side walls) of a point on outside wall k
        float Along(int k, Vector3 q)
        {
            switch (k)
            {
                case 0: return W * Vector3.Dot(q - p.A, p.B - p.A) / (p.B - p.A).sqrMagnitude;
                case 1: return Dp * Vector3.Dot(q - p.B, p.C - p.B) / (p.C - p.B).sqrMagnitude;
                case 2: return W * Vector3.Dot(q - p.D, p.C - p.D) / (p.C - p.D).sqrMagnitude;
                default: return Dp * Vector3.Dot(q - p.A, p.D - p.A) / (p.D - p.A).sqrMagnitude;
            }
        }
        void Block(int k, Vector3 a, Vector3 b, int lv = 3)
        {
            var w = p.w[k]; float u0 = Vector3.Dot(a - w.O, w.f), u1 = Vector3.Dot(b - w.O, w.f);
            w.blocked.Add((Mathf.Min(u0, u1) - 0.3f, Mathf.Max(u0, u1) + 0.3f, lv));
        }

        // a partition on one storey, along z at x = c or along x at z = c, with door openings
        void Part(int L, bool alongZ, float c, float a, float b, List<(float a, float b)> ops)
        {
            float y0 = FloorTop(L) - 0.02f, y1 = (L + 1) * FloorH * sy - 0.02f, yo = FloorTop(L) + OpenH, h = PartT / 2;
            void Seg(float s0, float s1, float ya, float yb) { if (alongZ) LBox(wallMat, c - h, c + h, s0, s1, ya, yb, 1); else LBox(wallMat, s0, s1, c - h, c + h, ya, yb, 1); }
            ops.Sort(); float u = a;
            foreach (var o in ops)
            {
                Seg(u, o.a, y0, y1); Seg(o.a, o.b, yo, y1); u = o.b;
                openings.Add((L, alongZ, c, o.a, o.b));
                if (o.b - o.a > 1.2f && R() < 0.5f) Leaves(L, alongZ, c, o.a, o.b);
            }
            Seg(u, b, y0, y1);
            if (alongZ) { if (a < 0.05f) Block(0, P(c, 0), P(c, 0)); if (b > Dp - 0.05f) Block(2, P(c, Dp), P(c, Dp)); }
            else { if (a < 0.05f) Block(3, P(0, c), P(0, c)); if (b > W - 0.05f) Block(1, P(W, c), P(W, c)); }
        }

        // a double door left standing open into the room on one side: two narrow leaves back against the wall
        void Leaves(int L, bool alongZ, float c, float a, float b)
        {
            float side = R() < 0.5f ? 1f : -1f, lw = (b - a) / 2 - 0.02f;
            var dir = alongZ ? new Vector2(0, 1) : new Vector2(1, 0); var perp = (alongZ ? new Vector2(1, 0) : new Vector2(0, 1)) * side;
            var org = alongZ ? new Vector2(c, 0) : new Vector2(0, c);
            for (int i = 0; i < 2; i++)
            {
                if (R() < 0.3f) continue;                                    // one leaf is gone
                var f = new Frame { o = org + dir * (i == 0 ? a : b) + perp * (PartT / 2 + 0.02f), ax = i == 0 ? dir : -dir, az = perp, y = FloorTop(L) }.At(0, 0, R(96f, 116f));
                FBox(mLeafIn, f, 0.01f, lw, -0.02f, 0.02f, 0.01f, OpenH - 0.03f, 1);
                FBox(mMetal, f, lw - 0.12f, lw - 0.08f, -0.05f, 0.05f, 0.98f, 1.02f);            // handle
            }
        }

        public string Build(Transform parent, Mesh holder)
        {
            W = p.W; Dp = p.Dp; sy = p.sy; yF = 0.14f * sy; levels = p.levels;
            rnd = new System.Random(977 + p.b.id * 31);
            wallMat = mWall[p.b.id % mWall.Length];
            var front = p.w[0];

            // the hall: a strip behind the door, front to back; the stair is at its far end
            lo = p.xd - 0.85f; hi = p.xd + 0.85f;
            if (lo < 1.3f) lo = 0; if (lo == 0) hi = Mathf.Max(hi, 1.7f);
            if (W - hi < 1.3f) hi = W; if (hi == W && lo > 0) lo = Mathf.Min(lo, W - 1.7f);
            cx0 = lo > 0 ? lo + PartT / 2 : 0; cx1 = hi < W ? hi - PartT / 2 : W;
            stair = levels == 2;
            nSt = Mathf.Max(8, Mathf.RoundToInt((FloorH * sy - yF) / StepR));
            zs = stair ? Dp - Landing - nSt * StepG : Dp;                    // foot of the stair
            zw0 = zs + 4 * StepG;                                            // where the hole in the first floor starts (2 m of headroom)
            bool stub0 = !stair && p.floors >= 2 && Dp > 6.5f;               // stair there but choked with rubble
            float zStub = Dp - 0.9f - 5 * StepG;
            float accessEnd = stair ? zs - StepG - 0.1f : stub0 ? zStub - StepG - 0.1f : Dp - 0.35f;

            // rooms either side of the hall, split along the depth; a split never lands on a window
            var sides = new List<(float x0, float x1, int wall, bool left)>();
            if (lo > 0) sides.Add((0, lo - PartT / 2, 3, true));
            if (hi < W) sides.Add((hi + PartT / 2, W, 1, false));
            var splits = new List<List<float>>();
            foreach (var sd in sides)
            {
                int k = sd.x1 - sd.x0 < 2.4f ? 1 : Mathf.Clamp(Mathf.RoundToInt(Dp / 4.4f), 1, 3);
                while (k > 1 && Dp / k < 3.0f) k--;
                var sp = new List<float>(); float last = 0;
                for (int i = 1; i < k; i++)
                {
                    float z = i * Dp / k;
                    foreach (var wn in p.wins.Where(x => x.wall == sd.wall))
                    {
                        float a = Along(sd.wall, p.w[sd.wall].O + p.w[sd.wall].f * wn.u0), b = Along(sd.wall, p.w[sd.wall].O + p.w[sd.wall].f * wn.u1);
                        if (a > b) (a, b) = (b, a);
                        if (z > a - 0.45f && z < b + 0.45f) z = z - a < b - z ? a - 0.45f : b + 0.45f;
                    }
                    if (z - last < 2.6f || Dp - z < 2.6f) continue;
                    sp.Add(z); last = z;
                }
                splits.Add(sp);
            }

            for (int L = 0; L < levels; L++)
            {
                // where a room can open onto the hall on this storey
                var acc = L == 0 ? new List<(float, float)> { (0.35f, accessEnd) }
                                 : new List<(float, float)> { (0.45f, zw0 - PartT - 0.25f), (Dp - Landing + 0.15f, Dp - 0.2f) };       // the box room in front of the stairwell, the landing
                for (int si = 0; si < sides.Count; si++)
                {
                    var sd = sides[si]; var sp = splits[si]; int k = sp.Count + 1;
                    var corrOps = new List<(float a, float b)>(); var con = new List<bool>();
                    for (int i = 0; i < k; i++)
                    {
                        var r = new Room { level = L, x0 = sd.x0, x1 = sd.x1, z0 = i > 0 ? sp[i - 1] + PartT / 2 : 0, z1 = i < k - 1 ? sp[i] - PartT / 2 : Dp, type = -1 };
                        rooms.Add(r); bool c = false;
                        foreach (var (a0, a1) in acc)
                        {
                            float o0 = Mathf.Max(a0, r.z0 + 0.12f), o1 = Mathf.Min(a1, r.z1 - 0.12f);
                            if (o1 - o0 < OpenW - 0.01f) continue;
                            float s = Mathf.Clamp((o0 + o1) / 2 - OpenW / 2, o0, Mathf.Max(o0, o1 - OpenW));
                            corrOps.Add((s, s + OpenW)); c = true;
                        }
                        con.Add(c);
                    }
                    Part(L, true, sd.left ? lo : hi, 0, Dp, corrOps);
                    for (int i = 0; i < k - 1; i++)                           // room to room
                    {
                        var ops = new List<(float a, float b)>();
                        if (!(con[i] && con[i + 1]) || R() < 0.5f) { float ow = Mathf.Min(OpenW, sd.x1 - sd.x0 - 0.4f), xm = (sd.x0 + sd.x1) / 2; ops.Add((xm - ow / 2, xm + ow / 2)); }
                        Part(L, false, sp[i], sd.left ? 0 : hi, sd.left ? lo : W, ops);
                    }
                    if (!con.Any(x => x)) Debug.LogWarning($"[interiors] #{p.b.id}: storey {L}, {(sd.left ? "left" : "right")} rooms have no way in from the hall");
                }
                if (L == 0) rooms.Add(new Room { level = 0, type = Corr, x0 = cx0, x1 = cx1, z0 = 0, z1 = stair ? zs - StepG : stub0 ? zStub - StepG : Dp });
                else
                {
                    rooms.Add(new Room { level = L, type = Store, x0 = cx0, x1 = cx1, z0 = 0, z1 = zw0 - PartT });
                    rooms.Add(new Room { level = L, type = Corr, x0 = cx0, x1 = cx1, z0 = zs + (nSt - 1) * StepG + 0.05f, z1 = Dp });
                    Part(L, false, zw0 - PartT / 2, lo, hi, new List<(float a, float b)>());       // closes the stairwell off from the box room
                }
            }

            // ----- stair -----
            if (stair)
            {
                float yA = yF, yB = FloorTop(1), r = (yB - yA) / nSt;
                for (int k = 1; k < nSt; k++) LBox(mConc, cx0, cx1, zs + (k - 1) * StepG, zs + k * StepG, yA - 0.01f, yA + k * r, 0);       // solid masonry steps; the landing's edge is the last riser
                Wedge(zs - StepG, zs + (nSt - 1) * StepG, yA, yB);
                Block(2, P(cx0, Dp), P(cx1, Dp), 1);                         // under the landing: closed
                if (lo == 0) Block(3, P(0, zs - 0.3f), P(0, Dp), 1);
                if (hi == W) Block(1, P(W, zs - 0.3f), P(W, Dp), 1);
                if (p.floors > 2 && zw0 - PartT - 5 * StepG - 0.5f > 2.2f) Stub(1, zw0 - PartT - 0.5f - 5 * StepG, zw0 - PartT);        // the next flight up: collapsed
            }
            else if (stub0)
            {
                Stub(0, zStub, Dp);
                Block(2, P(cx0, Dp), P(cx1, Dp), 1);
                if (lo == 0) Block(3, P(0, zStub), P(0, Dp), 1);
                if (hi == W) Block(1, P(W, zStub), P(W, Dp), 1);
            }

            // ----- which windows are opened -----
            int opened = 0;
            foreach (var wn in p.wins.OrderBy(x => x.wall).ThenBy(x => x.level).ThenBy(x => x.u0))
            {
                var w = p.w[wn.wall]; int bit = 1 << wn.level;
                bool bad = w.blocked.Any(b => (b.levels & bit) != 0 && b.a < wn.u1 && b.b > wn.u0);
                bad |= p.wins.Any(o => o != wn && o.open && o.wall == wn.wall && o.level == wn.level && o.u0 < wn.u1 + 0.1f && o.u1 > wn.u0 - 0.1f);
                bad |= wn.wall == 0 && wn.level == 0 && p.du0 < wn.u1 + 0.2f && p.du1 > wn.u0 - 0.2f;
                bad |= wn.y1 > (wn.level + 1) * FloorH * sy - 0.3f;
                if (bad) continue;
                wn.open = true; opened++;
                w.holes.Add(new Hole { u0 = wn.u0, u1 = wn.u1, y0 = wn.y0, y1 = wn.y1 });
                Take(wn.comp);
            }
            front.holes.Add(new Hole { u0 = p.du0, u1 = p.du1, y0 = -0.05f, y1 = p.dy1 });
            Take(p.door);

            // ----- outside walls: an inner leaf with the same holes, storey by storey -----
            for (int k = 0; k < 4; k++)
            {
                var w = p.w[k];
                float uA = Vector3.Dot((k == 0 ? p.A : k == 1 ? p.B : k == 2 ? p.C : p.D) - w.O, w.f) - Leaf, uB = Vector3.Dot((k == 0 ? p.B : k == 1 ? p.C : k == 2 ? p.D : p.A) - w.O, w.f) + Leaf;
                for (int L = 0; L < levels; L++)
                {
                    float y0 = L * FloorH * sy, y1 = (L + 1) * FloorH * sy, u = uA;
                    var hs = new List<Hole>();
                    if (k == 0 && L == 0) hs.Add(new Hole { u0 = p.du0, u1 = p.du1, y0 = 0, y1 = p.dy1 });
                    foreach (var wn in p.wins) if (wn.open && wn.wall == k && wn.level == L) hs.Add(new Hole { u0 = wn.u0, u1 = wn.u1, y0 = wn.y0, y1 = wn.y1 });
                    foreach (var h in hs.OrderBy(h => h.u0))
                    {
                        WBox(wallMat, w, u, h.u0, -Leaf, 0, y0, y1, 1, NoOut);
                        WBox(wallMat, w, h.u0, h.u1, -Leaf, 0, y0, h.y0, 1, NoOut);
                        WBox(wallMat, w, h.u0, h.u1, -Leaf, 0, h.y1, y1, 1, NoOut);
                        u = h.u1;
                    }
                    WBox(wallMat, w, u, uB, -Leaf, 0, y0, y1, 1, NoOut);
                }
            }
            // doorstep: fills the doorway up to the floor, and gives the kit's stone step something to stand on
            WBox(mStone, front, p.du0, p.du1, -Leaf, 0.2f, 0f, yF, 1);
            WBox(null, front, p.du0 - 0.2f, p.du1 + 0.2f, 0.2f, 0.62f, 0f, 0.14f * sy, 1);
            // shop fronts: the back of the rolled-down shutter shows on the inside
            foreach (var (k, u0, u1) in p.shops) if (k == 0) WBox(mShopIn, front, u0, u1, -Leaf - 0.03f, -Leaf, yF, 2.4f * sy, 0);

            // ----- floors and ceilings -----
            LBox(mConc, 0, W, 0, Dp, 0.02f, yF - 0.012f, 1);
            LBox(mTile, 0, W, 0, Dp, yF - 0.012f, yF, 0, Top);
            for (int L = 1; L < levels; L++)
            {
                float top = FloorTop(L); float wellEnd = zs + (nSt - 1) * StepG;
                foreach (var (x0, x1, z0, z1) in new[] { (0f, cx0, 0f, Dp), (cx1, W, 0f, Dp), (cx0, cx1, 0f, zw0), (cx0, cx1, wellEnd, Dp) })
                {
                    LBox(mCeil, x0, x1, z0, z1, top - 0.22f, top - 0.012f, 1, NoTop);
                    LBox(mTile, x0, x1, z0, z1, top - 0.012f, top, 0, Top);
                }
            }
            float cb = CeilBottom(levels - 1);
            LBox(mCeil, 0, W, 0, Dp, cb, cb + 0.2f, 1, Bottom);

            // ----- what is along each room's walls: openings, windows, shop shutters -----
            foreach (var r in rooms)
            {
                foreach (var o in openings)
                {
                    if (o.level != r.level) continue;
                    if (o.alongZ)
                    {
                        if (o.b < r.z0 || o.a > r.z1) continue;
                        if (Mathf.Abs(o.c - r.x1) < 0.3f) { r.blocked[1].Add((o.a - r.z0, o.b - r.z0, true)); r.clear.Add(new Vector4(r.x1 - 1.3f, o.a - 0.35f, r.x1, o.b + 0.35f)); }
                        if (Mathf.Abs(o.c - r.x0) < 0.3f) { r.blocked[3].Add((o.a - r.z0, o.b - r.z0, true)); r.clear.Add(new Vector4(r.x0, o.a - 0.35f, r.x0 + 1.3f, o.b + 0.35f)); }
                    }
                    else
                    {
                        if (o.b < r.x0 || o.a > r.x1) continue;
                        if (Mathf.Abs(o.c - r.z0) < 0.3f) { r.blocked[0].Add((o.a - r.x0, o.b - r.x0, true)); r.clear.Add(new Vector4(o.a - 0.35f, r.z0, o.b + 0.35f, r.z0 + 1.3f)); }
                        if (Mathf.Abs(o.c - r.z1) < 0.3f) { r.blocked[2].Add((o.a - r.x0, o.b - r.x0, true)); r.clear.Add(new Vector4(o.a - 0.35f, r.z1 - 1.3f, o.b + 0.35f, r.z1)); }
                    }
                }
                void OnWall(int k, float u0, float u1, bool all)
                {
                    float a = Along(k, p.w[k].O + p.w[k].f * u0), b = Along(k, p.w[k].O + p.w[k].f * u1); if (a > b) (a, b) = (b, a);
                    int side = k == 0 ? 0 : k == 1 ? 1 : k == 2 ? 2 : 3;
                    bool touches = k == 0 ? r.z0 < 0.3f : k == 1 ? r.x1 > W - 0.3f : k == 2 ? r.z1 > Dp - 0.3f : r.x0 < 0.3f;
                    float r0 = (side & 1) == 0 ? r.x0 : r.z0, r1 = (side & 1) == 0 ? r.x1 : r.z1;
                    if (touches && b > r0 && a < r1) r.blocked[side].Add((a - r0, b - r0, all));
                }
                foreach (var wn in p.wins) if (wn.open && wn.level == r.level) OnWall(wn.wall, wn.u0, wn.u1, false);
                if (r.level == 0)
                {
                    foreach (var (k, u0, u1) in p.shops) { int before = r.blocked[k].Count; OnWall(k, u0, u1, true); if (k == 0 && r.type < 0 && r.blocked[k].Count > before) r.type = Shop; }
                    if (r.type == Corr) { OnWall(0, p.du0, p.du1, true); r.clear.Add(new Vector4(r.x0, 0, r.x1, 1.6f)); }
                }
            }

            // ----- where enemies come out: the door, and up to three opened ground-floor windows -----
            var bRoot = new GameObject($"Building {p.b.id}"); bRoot.transform.SetParent(parent, false);
            var doorMid = front.O + front.f * ((p.du0 + p.du1) / 2);
            var insideDoor = P(Mathf.Clamp(p.xd, cx0 + 0.6f, cx1 - 0.6f), Mathf.Min(2.4f, Mathf.Max(1.2f, accessEnd - 0.4f))) + Vector3.up * yF;
            var ed = Marker(bRoot.transform, "Doorway", doorMid + Vector3.up * yF, front.n, insideDoor, false, 0);
            int vaults = 0;
            foreach (var wn in p.wins.Where(x => x.open && x.level == 0))
            {
                if (vaults >= 3) break;
                var w = p.w[wn.wall]; var at = w.O + w.f * ((wn.u0 + wn.u1) / 2); var ins = at - w.n * (Leaf + 1.7f);
                var l = new Vector2(W * Vector3.Dot(ins - p.A, p.B - p.A) / (p.B - p.A).sqrMagnitude, Dp * Vector3.Dot(ins - p.A, p.D - p.A) / (p.D - p.A).sqrMagnitude);
                var room = rooms.FirstOrDefault(r => r.level == 0 && l.x > r.x0 + 0.5f && l.x < r.x1 - 0.5f && l.y > r.z0 + 0.5f && l.y < r.z1 - 0.5f);
                if (room == null) continue;
                var wl = Vector2.Lerp(l, new Vector2(W * Vector3.Dot(at - p.A, p.B - p.A) / (p.B - p.A).sqrMagnitude, Dp * Vector3.Dot(at - p.A, p.D - p.A) / (p.D - p.A).sqrMagnitude), 0.5f);
                room.clear.Add(new Vector4(Mathf.Min(l.x, wl.x) - 0.8f, Mathf.Min(l.y, wl.y) - 0.8f, Mathf.Max(l.x, wl.x) + 0.8f, Mathf.Max(l.y, wl.y) + 0.8f));
                Marker(bRoot.transform, "Window way out", at + Vector3.up * yF, w.n, ins + Vector3.up * yF, true, wn.y0 - yF);
                wn.vault = true; vaults++;
            }

            // ----- dressing -----
            bool kitchen0 = false; var summary = new List<string>();
            for (int L = 0; L < levels; L++)
            {
                bool living = false, kitchen = false;
                foreach (var r in rooms.Where(x => x.level == L))
                {
                    if (r.type < 0)
                    {
                        bool atBack = r.z1 > Dp - 0.3f, atFront = r.z0 < 0.3f;
                        if (r.x1 - r.x0 < 2.3f) r.type = Store;
                        else if (atBack && !kitchen && !(L == 1 && kitchen0) && r.z1 - r.z0 > 2.6f) { r.type = Kitchen; kitchen = true; if (L == 0) kitchen0 = true; }
                        else if (atFront && !living) { r.type = Living; living = true; }
                        else r.type = Bedroom;
                    }
                    Dress(r);
                }
                summary.Add($"storey {L}: " + string.Join(", ", rooms.Where(x => x.level == L).GroupBy(x => x.type).Select(g => $"{g.Count()} {TypeNames[g.Key]}")));
            }

            // ----- the door leaf on its hinge -----
            DoorLeaf(bRoot.transform, ed);

            // ----- walkable links: the walkable map is baked for a wide agent and may not pass a 1.25 m doorway by itself -----
            Vector3 outside = doorMid + front.n * 1.15f;
            if (Physics.Raycast(outside + Vector3.up * 2f, Vector3.down, out var gh, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) outside.y = gh.point.y;
            Link(bRoot.transform, "Door link", outside, P(Mathf.Clamp(p.xd, cx0 + 0.6f, cx1 - 0.6f), 1.0f) + Vector3.up * yF, 0.7f);
            if (stair) Link(bRoot.transform, "Stair link", P((cx0 + cx1) / 2, zs - StepG - 0.3f) + Vector3.up * yF, P((cx0 + cx1) / 2, zs + (nSt - 1) * StepG + 0.45f) + Vector3.up * FloorTop(1), Mathf.Min(1.0f, cx1 - cx0 - 0.3f));

            // ----- a little fill light per storey: no shadows, so the corners away from the windows are dim, not black -----
            for (int L = 0; L < levels; L++)
            {
                var lg = new GameObject("Interior fill light").AddComponent<Light>(); lg.transform.SetParent(bRoot.transform, false);
                lg.transform.position = P((cx0 + cx1) / 2, L == 0 ? Mathf.Min(accessEnd, Dp) * 0.55f : Dp - Landing / 2) + Vector3.up * (FloorTop(L) + 2.3f);
                lg.type = LightType.Point; lg.range = 11f; lg.intensity = 1.5f; lg.color = new Color(1f, 0.93f, 0.82f); lg.shadows = LightShadows.None;
            }

            // ----- meshes -----
            foreach (var kv in vis)
            {
                if (kv.Value.v.Count == 0) continue;
                var mesh = ToMesh(kv.Value, $"b{p.b.id}_{kv.Key.name}", true); AssetDatabase.AddObjectToAsset(mesh, holder);
                var go = new GameObject(kv.Key.name.Replace("Interior_", "")); go.transform.SetParent(bRoot.transform, false); go.isStatic = true;
                go.layer = farMats.Contains(kv.Key) ? 0 : 20;                 // 20: the camera stops drawing it at 190 m (ThirdPersonCamera)
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = noShadow.Contains(kv.Key) ? ShadowCastingMode.Off : ShadowCastingMode.On;
                tris += kv.Value.t.Count / 3;
            }
            // the names tell the bullet effects what they hit (CombatFx.Classify): "wall" = concrete, "wood"
            foreach (var (i, name) in new[] { (1, "Interior wall collision"), (2, "Interior wood furniture collision"), (3, "Interior wood loose collision") })
            {
                if (col[i].v.Count == 0) continue;
                var mesh = ToMesh(col[i], $"b{p.b.id}_col{i}", false); AssetDatabase.AddObjectToAsset(mesh, holder);
                var go = new GameObject(name); go.transform.SetParent(bRoot.transform, false); go.isStatic = true;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                if (i == 3) go.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;       // chairs and the like: men walk round them, the map ignores them
            }

            return $"#{p.b.id} at {p.b.c.x:F0} {p.b.c.z:F0} ({p.dist:F0} m from the start): {W:F1} x {Dp:F1} m inside, {p.floors} floors, {levels} entered"
                 + $"{(stair ? $", stair {nSt} risers from z {zs:F1}" : stub0 ? ", stair choked" : "")}; door {p.du1 - p.du0:F2} x {p.dy1 - yF:F2} m at x {p.xd:F1}, hall x {lo:F1}..{hi:F1}; "
                 + $"windows {opened} opened of {p.wins.Count} ({vaults} ways out), shop fronts {p.shops.Count}; " + string.Join("; ", summary) + $"; {tris} triangles";
        }

        void Take(Comp c)
        {
            if (!remove.TryGetValue(c.mf, out var set)) remove[c.mf] = set = new HashSet<int>();
            foreach (int t in c.tris) set.Add(t);
        }

        // what a man walks on going up: one slope along the nosings (the steps themselves have no collider)
        void Wedge(float z0, float z1, float yA, float yB)
        {
            var c = new Vector3[8];
            for (int k = 0; k < 8; k++)
            {
                bool far = (k & 4) != 0, up = (k & 2) != 0;
                c[k] = P((k & 1) != 0 ? cx1 : cx0, far ? z1 : z0) + Vector3.up * (up ? (far ? yB : yA + 0.005f) : yA - 0.12f);
            }
            Hexa(null, c, 1);
        }

        // a flight that goes nowhere any more: five steps and then the floor above has come down on it
        void Stub(int L, float z0, float zEnd)
        {
            float yA = FloorTop(L), top = CeilBottom(L);
            for (int k = 1; k <= 5; k++) LBox(mConc, cx0, cx1, z0 + (k - 1) * StepG, z0 + k * StepG, yA - 0.01f, yA + k * StepR, 0);
            Wedge(z0 - StepG, z0 + 4 * StepG, yA, yA + 5 * StepR);
            float zb = z0 + 2 * StepG;
            LBox(null, cx0, cx1, zb + 0.25f, zEnd, yA, top, 1);                                    // nobody gets past
            var f = new Frame { o = new Vector2((cx0 + cx1) / 2, zb), ax = new Vector2(1, 0), az = new Vector2(0, 1), y = yA };
            float hw = (cx1 - cx0) / 2 - 0.05f, len = zEnd - zb;
            for (float y = 0.3f; y < top - yA; y += 0.32f)                                          // broken slabs lying across, chunks between them
            {
                float t = Mathf.Clamp01(y / (top - yA));
                var s = f.At(R(-0.15f, 0.15f), Mathf.Lerp(0.1f, 0.5f, t) + R(0, 0.2f), R(-14f, 14f));
                FBox(mRubble, s, -hw * R(0.6f, 1f), hw * R(0.6f, 1f), 0, Mathf.Min(len - 0.3f, R(0.7f, 1.3f)), y - 0.1f, y + R(0.04f, 0.1f));
                for (int i = 0; i < 3; i++)
                {
                    float sz = R(0.2f, 0.45f); var c = f.At(R(-hw + sz, hw - sz), R(0.1f, 0.6f) + t * 0.3f, R(0, 90f));
                    FBox(i == 0 ? mPlaster : mRubble, c, -sz, sz, -sz * 0.7f, sz * 0.7f, y - 0.3f, y + sz * 0.4f);
                }
            }
        }

        EnemyDoorway Marker(Transform parent, string name, Vector3 at, Vector3 outDir, Vector3 inside, bool window, float sill)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(outDir, Vector3.up));
            var ed = go.AddComponent<EnemyDoorway>(); ed.inside = inside; ed.window = window; ed.sill = sill;
            return ed;
        }

        void Link(Transform parent, string name, Vector3 a, Vector3 b, float width)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = (a + b) / 2;
            var lk = go.AddComponent<Unity.AI.Navigation.NavMeshLink>();
            lk.agentTypeID = 0; lk.startPoint = a - go.transform.position; lk.endPoint = b - go.transform.position; lk.width = Mathf.Max(0.4f, width); lk.bidirectional = true;
        }

        // the kit's door slab again, now as a leaf on a hinge, in the same place and of the same material
        void DoorLeaf(Transform parent, EnemyDoorway ed)
        {
            var w = p.w[0]; float width = p.du1 - p.du0 - 0.02f, y0 = yF + 0.01f, height = p.dy1 - y0 - 0.01f, depth = (p.dw0 + p.dw1) / 2;
            bool hingeAtU1 = hi - p.xd < p.xd - lo;                         // the open leaf lies along the nearer hall wall
            var rot = Quaternion.LookRotation(w.n, Vector3.up);
            float s = Mathf.Sign(Vector3.Dot(rot * Vector3.right, w.f)), lx = (hingeAtU1 ? -1f : 1f) * s;      // which way the leaf runs from the hinge, in the hinge's own x
            var go = new GameObject("Door metal leaf"); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(w.O + w.f * (hingeAtU1 ? p.du1 - 0.01f : p.du0 + 0.01f) + w.n * depth + Vector3.up * y0, rot);
            var b = new Buf(); var c = new Vector3[8]; var ctr = new Vector3(lx * width / 2, height / 2, 0);
            void Box(Vector3 mid, Vector3 size) { for (int k = 0; k < 8; k++) c[k] = mid + Vector3.Scale(size / 2, new Vector3((k & 1) != 0 ? 1 : -1, (k & 2) != 0 ? 1 : -1, (k & 4) != 0 ? 1 : -1)); foreach (var F in Faces) Quad(b, c[F[0]], c[F[1]], c[F[2]], c[F[3]], mid); }
            Box(ctr, new Vector3(width, height, 0.05f));
            foreach (float fy in new[] { 0.12f, 0.5f, 0.88f }) Box(new Vector3(ctr.x, height * fy, 0), new Vector3(width - 0.1f, 0.06f, 0.07f));       // welded rails, as on a steel yard door
            Box(new Vector3(lx * (width - 0.1f), height * 0.45f, 0), new Vector3(0.04f, 0.16f, 0.13f));                                             // handle, both sides
            var mesh = ToMesh(b, $"b{p.b.id}_doorleaf", true); AssetDatabase.AddObjectToAsset(mesh, AssetDatabase.LoadAssetAtPath<Mesh>(MeshAsset));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var kitDoor = p.door.mf.GetComponent<MeshRenderer>();
            go.AddComponent<MeshRenderer>().sharedMaterial = kitDoor ? kitDoor.sharedMaterial : mMetal;
            var bc = go.AddComponent<BoxCollider>(); bc.center = ctr; bc.size = new Vector3(width, height, 0.06f);
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            go.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;        // the walkable map runs through the doorway; whoever comes opens the leaf
            var d = go.AddComponent<BuildingDoor>();
            d.inwardSign = lx > 0 ? 1f : -1f; d.outward = w.n; d.doorway = ed;
            d.centre = new Vector3(lx * (width / 2), 0, -depth);
            tris += b.t.Count / 3;
        }

        // ---------- furniture ----------
        Frame Side(Room r, int side, float c)
        {
            switch (side & 3)
            {
                case 0: return new Frame { o = new Vector2(r.x0 + c, r.z0), ax = new Vector2(1, 0), az = new Vector2(0, 1), y = FloorTop(r.level) };
                case 1: return new Frame { o = new Vector2(r.x1, r.z0 + c), ax = new Vector2(0, 1), az = new Vector2(-1, 0), y = FloorTop(r.level) };
                case 2: return new Frame { o = new Vector2(r.x0 + c, r.z1), ax = new Vector2(1, 0), az = new Vector2(0, -1), y = FloorTop(r.level) };
                default: return new Frame { o = new Vector2(r.x0, r.z0 + c), ax = new Vector2(0, 1), az = new Vector2(1, 0), y = FloorTop(r.level) };
            }
        }
        static float Len(Room r, int side) => (side & 1) == 0 ? r.x1 - r.x0 : r.z1 - r.z0;

        // a free stretch of wall for something w wide and d deep, with 1.3 m of floor left in front of it
        bool TryPlace(Room r, float w, float d, bool tall, out Frame fr)
        {
            fr = default; int s0 = rnd.Next(4);
            for (int i = 0; i < 4; i++)
            {
                int s = (s0 + i) % 4; float len = Len(r, s), across = Len(r, s + 1);
                if (len < w + 0.3f || across < d + 1.35f) continue;
                float a = w / 2 + 0.12f, b = len - w / 2 - 0.12f; int steps = Mathf.Max(1, Mathf.FloorToInt((b - a) / 0.2f)), k0 = rnd.Next(steps + 1);
                for (int k = 0; k <= steps; k++)
                {
                    float c = a + ((k0 + k) % (steps + 1)) * (b - a) / steps;
                    if (r.blocked[s].Any(x => (x.all || tall) && x.a - 0.12f < c + w / 2 && x.b + 0.12f > c - w / 2)) continue;
                    var f = Side(r, s, c);
                    var body = RectOf(f, -w / 2, w / 2, 0, d + 0.04f); var lane = RectOf(f, -w / 2 + 0.1f, w / 2 - 0.1f, d + 0.05f, d + 1.3f);
                    if (r.bodies.Any(o => Overlap(o, body, 0.08f)) || r.clear.Any(o => Overlap(o, body)) || r.bodies.Any(o => Overlap(o, lane))) continue;
                    r.bodies.Add(body); r.clear.Add(lane); fr = f; return true;
                }
            }
            return false;
        }

        void Dress(Room r)
        {
            float wx = r.x1 - r.x0, wz = r.z1 - r.z0; Frame f;
            switch (r.type)
            {
                case Living:
                    if (TryPlace(r, 1.9f, 0.85f, false, out f)) Sofa(f, 1.9f);
                    if (TryPlace(r, 1.3f, 0.45f, false, out f)) TvCabinet(f);
                    if (R() < 0.7f && TryPlace(r, 0.95f, 0.85f, false, out f)) Sofa(f, 0.95f);
                    if (TryPlace(r, 0.5f, 0.45f, false, out f)) FBox(mWood, f, -0.22f, 0.22f, 0.03f, 0.43f, 0, 0.5f, 2);
                    Rug(r);
                    break;
                case Bedroom:
                    if (TryPlace(r, 1.95f, 0.98f, false, out f)) Bed(f);
                    if (TryPlace(r, 1.2f, 0.56f, true, out f)) Wardrobe(f);
                    if (R() < 0.5f && TryPlace(r, 1.95f, 0.98f, false, out f)) Bed(f);
                    if (TryPlace(r, 0.45f, 0.4f, false, out f)) FBox(mWood, f, -0.2f, 0.2f, 0.03f, 0.38f, 0, 0.5f, 2);
                    if (R() < 0.5f) Rug(r);
                    break;
                case Kitchen:
                    bool upper = TryPlace(r, 2.2f, 0.62f, true, out f);
                    if (upper || TryPlace(r, 2.2f, 0.62f, false, out f)) Counter(f, 2.2f, upper);
                    if (TryPlace(r, 0.64f, 0.64f, true, out f)) Fridge(f);
                    if (TryPlace(r, 1.2f, 0.78f, false, out f)) Table(f);
                    break;
                case Shop:
                    for (int i = 0; i < 4; i++) if (TryPlace(r, 1.8f, 0.42f, true, out f)) Shelves(f, 1.8f);
                    if (TryPlace(r, 1.8f, 0.62f, false, out f)) ShopCounter(f);
                    if (TryPlace(r, 1.0f, 0.5f, false, out f)) Crates(f);
                    break;
                case Store:
                    if (TryPlace(r, 1.0f, 0.5f, false, out f)) Crates(f);
                    if (R() < 0.6f && TryPlace(r, 1.2f, 0.56f, true, out f)) Wardrobe(f);
                    if (TryPlace(r, 1.0f, 0.5f, false, out f)) Crates(f);
                    break;
            }
            // the war: bullet strikes round the ways in, plaster off the walls, bits of the ceiling on the floor
            int clusters = r.type == Corr ? 4 : rnd.Next(1, 4);
            for (int i = 0; i < clusters; i++) Pocks(r);
            int chunks = Mathf.RoundToInt(wx * wz * R(0.5f, 1.1f));
            for (int i = 0; i < chunks; i++)
            {
                var l = new Vector2(R(r.x0 + 0.15f, r.x1 - 0.15f), R(r.z0 + 0.15f, r.z1 - 0.15f)); float s = R(0.03f, 0.11f);
                var body = new Vector4(l.x - s, l.y - s, l.x + s, l.y + s);
                if (r.bodies.Any(o => Overlap(o, body))) continue;
                var fr = new Frame { o = l, ax = new Vector2(1, 0), az = new Vector2(0, 1), y = FloorTop(r.level) }.At(0, 0, R(0, 90f));
                FBox(R() < 0.4f ? mPlaster : mRubble, fr, -s, s, -s * R(0.5f, 1f), s * R(0.5f, 1f), 0, s * R(0.3f, 0.9f));
            }
            for (int i = 0, n = r.type == Corr ? 3 : rnd.Next(0, 3); i < n; i++)                  // sheets of ceiling plaster
            {
                var l = new Vector2(R(r.x0 + 0.4f, r.x1 - 0.4f), R(r.z0 + 0.4f, r.z1 - 0.4f)); float s = R(0.15f, 0.32f);
                if (r.bodies.Any(o => Overlap(o, new Vector4(l.x - s, l.y - s, l.x + s, l.y + s)))) continue;
                var fr = new Frame { o = l, ax = new Vector2(1, 0), az = new Vector2(0, 1), y = FloorTop(r.level) }.At(0, 0, R(0, 90f));
                FBox(mPlaster, fr, -s, s, -s * 0.7f, s * 0.7f, 0, R(0.015f, 0.04f));
            }
        }

        void Pocks(Room r)
        {
            int s = rnd.Next(4); float len = Len(r, s); if (len < 1.2f) return;
            float c = R(0.4f, len - 0.4f);
            if (r.blocked[s].Any(x => x.a - 0.45f < c && x.b + 0.45f > c)) return;
            var f = Side(r, s, c); float y = R(0.9f, 1.7f);
            for (int i = 0, n = rnd.Next(5, 13); i < n; i++)
            {
                float u = R(-0.35f, 0.35f), yy = y + R(-0.4f, 0.4f), sz = R(0.012f, 0.03f);
                // a pock is not a square: two overlapping patches of unequal shape read as a ragged hole
                float a1 = R(0.45f, 0.7f), a2 = R(0.45f, 0.7f);
                if (R() < 0.6f)
                {
                    // the plaster broken off round it, first, so the hole lies on top
                    float pw = sz * R(1.8f, 2.8f), ph = sz * R(1.6f, 2.6f), ox = R(-0.3f, 0.3f) * sz, oy = R(-0.3f, 0.3f) * sz;
                    FBox(mPlaster, f, u + ox - pw, u + ox + pw, 0.0005f, 0.002f, yy + oy - ph * 0.55f, yy + oy + ph * 0.55f);
                    FBox(mPlaster, f, u + ox - pw * 0.6f, u + ox + pw * 0.6f, 0.0005f, 0.0025f, yy + oy - ph, yy + oy + ph);
                }
                FBox(mPock, f, u - sz, u + sz, 0.001f, 0.004f, yy - sz * a1, yy + sz * a1);
                FBox(mPock, f, u - sz * a2, u + sz * a2, 0.001f, 0.005f, yy - sz, yy + sz);
            }
            for (int i = 0, n = rnd.Next(3, 7); i < n; i++)
            {
                float sz = R(0.03f, 0.09f); var fl = f.At(R(-0.4f, 0.4f), R(0.08f, 0.55f), R(0, 90f));
                if (r.bodies.Any(o => Overlap(o, RectOf(fl, -sz, sz, -sz, sz)))) continue;
                FBox(mPlaster, fl, -sz, sz, -sz * 0.7f, sz * 0.7f, 0, R(0.01f, 0.035f));
            }
        }

        void Rug(Room r)
        {
            float wx = r.x1 - r.x0, wz = r.z1 - r.z0; if (wx < 3f || wz < 3f) return;
            var f = new Frame { o = new Vector2((r.x0 + r.x1) / 2, (r.z0 + r.z1) / 2), ax = new Vector2(1, 0), az = new Vector2(0, 1), y = FloorTop(r.level) }.At(R(-0.2f, 0.2f), R(-0.2f, 0.2f), R(-8f, 8f));
            float a = Mathf.Min(1.1f, wx / 2 - 0.9f), b = Mathf.Min(0.8f, wz / 2 - 0.9f);
            if (wz > wx) (a, b) = (b, a);
            FBox(mRug, f, -a, a, -b, b, 0, 0.012f);
            FBox(mFabric, f, -a + 0.08f, a - 0.08f, -b + 0.08f, b - 0.08f, 0.012f, 0.014f);       // a plain worn field inside a dark border
        }

        void Sofa(Frame f, float w)
        {
            float h = w / 2;
            FBox(mSofa, f, -h, h, 0.05f, 0.85f, 0.08f, 0.4f); FBox(mSofa, f, -h, h, 0.05f, 0.27f, 0.4f, 0.82f);
            FBox(mSofa, f, -h, -h + 0.18f, 0.05f, 0.85f, 0.4f, 0.6f); FBox(mSofa, f, h - 0.18f, h, 0.05f, 0.85f, 0.4f, 0.6f);
            int n = w > 1.5f ? 2 : 1; float cw = (w - 0.4f) / n;
            for (int i = 0; i < n; i++) if (R() < 0.8f) FBox(mFabric, f, -h + 0.2f + i * cw + 0.01f, -h + 0.2f + (i + 1) * cw - 0.01f, 0.28f, 0.84f, 0.4f, 0.5f);
            FBox(null, f, -h, h, 0.05f, 0.85f, 0, 0.8f, 2);
        }
        void TvCabinet(Frame f)
        {
            FBox(mWood, f, -0.65f, 0.65f, 0.03f, 0.45f, 0, 0.55f, 2);
            if (R() < 0.7f) { FBox(mDark, f, -0.3f, 0.3f, 0.06f, 0.42f, 0.55f, 1.0f, 2); FBox(mPock, f, -0.24f, 0.24f, 0.42f, 0.425f, 0.6f, 0.95f); }      // an old tube set, the screen dead
        }
        void Bed(Frame f)
        {
            FBox(mMetal, f, -0.975f, 0.975f, 0.03f, 0.95f, 0.22f, 0.3f);
            foreach (float u in new[] { -0.95f, 0.91f }) foreach (float v in new[] { 0.04f, 0.9f }) FBox(mMetal, f, u, u + 0.04f, v, v + 0.04f, 0, 0.22f);
            FBox(mMetal, f, -0.975f, -0.94f, 0.03f, 0.95f, 0.3f, 0.9f);                           // head end
            if (R() < 0.85f)
            {
                FBox(mFabric, f, -0.93f, 0.95f, 0.05f, 0.93f, 0.3f, 0.46f);
                if (R() < 0.7f) FBox(mPlaster, f, -0.9f, -0.45f, 0.2f, 0.78f, 0.46f, 0.54f);      // pillow
                if (R() < 0.7f) FBox(mSofa, f, R(-0.3f, 0.1f), 0.94f, 0.04f, 0.94f, 0.46f, 0.49f); // blanket
            }
            FBox(null, f, -0.975f, 0.975f, 0.03f, 0.95f, 0, 0.5f, 2);
        }
        void Wardrobe(Frame f)
        {
            FBox(mWood, f, -0.6f, 0.6f, 0.03f, 0.53f, 0, 1.95f, 2);
            FBox(mWoodL, f, 0.01f, 0.59f, 0.53f, 0.55f, 0.08f, 1.9f);
            if (R() < 0.5f) FBox(mWoodL, f, -0.59f, -0.01f, 0.53f, 0.55f, 0.08f, 1.9f);
            else { FBox(mPock, f, -0.57f, -0.03f, 0.53f, 0.531f, 0.1f, 1.88f); FBox(mWoodL, f.At(-0.6f, 0.55f, 70f), 0, 0.58f, -0.01f, 0.01f, 0.08f, 1.9f); }      // one door hanging open on the dark inside
        }
        void Counter(Frame f, float w, bool upper)
        {
            float h = w / 2;
            FBox(mWoodL, f, -h, h, 0.03f, 0.58f, 0.08f, 0.86f); FBox(mDark, f, -h + 0.02f, h - 0.02f, 0.08f, 0.55f, 0, 0.08f);
            FBox(mCounter, f, -h - 0.01f, h + 0.01f, 0.02f, 0.62f, 0.86f, 0.9f);
            FBox(mMetal, f, -h + 0.25f, -h + 0.85f, 0.12f, 0.52f, 0.9f, 0.905f);                  // sink
            for (float u = -h + 0.55f; u < h - 0.1f; u += 0.55f) FBox(mDark, f, u - 0.005f, u + 0.005f, 0.58f, 0.582f, 0.1f, 0.84f);       // gaps between the doors
            if (upper)
            {
                FBox(mWoodL, f, -h, h, 0.03f, 0.36f, 1.45f, 2.1f);
                if (R() < 0.6f) FBox(mWoodL, f.At(h, 0.36f, 180f - 65f), 0, 0.5f, -0.01f, 0.01f, 1.47f, 2.08f);      // a cupboard door left open
            }
            for (int i = 0, n = rnd.Next(1, 4); i < n; i++) { float u = R(-h + 1f, h - 0.15f), v = R(0.15f, 0.45f), s = R(0.05f, 0.09f); FBox(R() < 0.5f ? mMetal : mWhite, f, u - s, u + s, v - s, v + s, 0.9f, 0.9f + R(0.06f, 0.2f)); }      // pots
            FBox(null, f, -h, h, 0.03f, 0.62f, 0, 0.9f, 2);
        }
        void Fridge(Frame f)
        {
            FBox(mWhite, f, -0.3f, 0.3f, 0.04f, 0.6f, 0, 1.65f, 2);
            FBox(mDark, f, -0.3f, 0.3f, 0.6f, 0.602f, 1.18f, 1.2f); FBox(mMetal, f, 0.22f, 0.25f, 0.6f, 0.63f, 0.7f, 1.1f);
        }
        void Table(Frame f)
        {
            FBox(mWood, f, -0.6f, 0.6f, 0.04f, 0.78f, 0.7f, 0.74f);
            foreach (float u in new[] { -0.56f, 0.5f }) foreach (float v in new[] { 0.07f, 0.69f }) FBox(mWood, f, u, u + 0.06f, v, v + 0.06f, 0, 0.7f);
            FBox(null, f, -0.6f, 0.6f, 0.04f, 0.78f, 0, 0.74f, 2);
            Chair(f.At(R(-0.3f, 0.3f), 1.1f, 180f + R(-20f, 20f)), R() < 0.4f);
            if (R() < 0.6f) Chair(f.At(-0.95f, 0.45f, 90f + R(-25f, 25f)), R() < 0.3f);
        }
        // faces along its own v; fallen = lying on its back
        void Chair(Frame f, bool fallen)
        {
            void B(float u0, float u1, float v0, float v1, float y0, float y1)
            {
                if (fallen) FBox(mWood, f, u0, u1, -y1, -y0, v0 + 0.21f, v1 + 0.21f, 3);
                else FBox(mWood, f, u0, u1, v0, v1, y0, y1, 3);
            }
            B(-0.21f, 0.21f, -0.21f, 0.21f, 0.42f, 0.46f);
            foreach (float u in new[] { -0.21f, 0.17f }) { B(u, u + 0.04f, 0.17f, 0.21f, 0, 0.42f); B(u, u + 0.04f, -0.21f, -0.17f, 0, 0.9f); }
            B(-0.21f, 0.21f, -0.21f, -0.18f, 0.62f, 0.88f);
        }
        void Shelves(Frame f, float w)
        {
            float h = w / 2;
            FBox(mMetal, f, -h, h, 0.03f, 0.05f, 0, 2.0f);
            foreach (float u in new[] { -h, -0.02f, h - 0.04f }) FBox(mMetal, f, u, u + 0.04f, 0.03f, 0.4f, 0, 2.0f);
            for (int i = 0; i < 5; i++)
            {
                float y = 0.12f + i * 0.44f; FBox(mWoodL, f, -h, h, 0.03f, 0.4f, y, y + 0.03f);
                for (float u = -h + 0.1f; u < h - 0.25f; u += R(0.2f, 0.5f))                       // what is left of the stock: plain boxes and tins, most of it looted
                {
                    if (R() < 0.6f) continue;
                    float bw = R(0.08f, 0.2f), bh = R(0.1f, 0.28f); FBox(R() < 0.6f ? mCard : R() < 0.5f ? mWhite : mMetal, f, u, u + bw, 0.08f, 0.08f + R(0.12f, 0.28f), y + 0.03f, y + 0.03f + bh);
                }
            }
            FBox(null, f, -h, h, 0.03f, 0.4f, 0, 2.0f, 2);
        }
        void ShopCounter(Frame f)
        {
            FBox(mWood, f, -0.9f, 0.9f, 0.04f, 0.6f, 0, 0.92f, 2);
            FBox(mCounter, f, -0.93f, 0.93f, 0.02f, 0.63f, 0.92f, 0.96f);
            if (R() < 0.7f) FBox(mMetal, f, -0.6f, -0.2f, 0.15f, 0.5f, 0.96f, 1.12f);            // the till, drawer out
            if (R() < 0.7f) FBox(mDark, f, -0.55f, -0.25f, 0.5f, 0.75f, 0.98f, 1.03f);
        }
        void Crates(Frame f)
        {
            FBox(mCard, f, -0.5f, 0.02f, 0.04f, 0.46f, 0, 0.38f); FBox(mCard, f, 0.06f, 0.5f, 0.06f, 0.44f, 0, 0.32f);
            if (R() < 0.7f) FBox(mCard, f.At(-0.22f, 0.25f, R(-20f, 20f)), -0.22f, 0.22f, -0.18f, 0.18f, 0.38f, 0.7f);
            FBox(null, f, -0.5f, 0.5f, 0.04f, 0.46f, 0, 0.5f, 2);
        }
    }

    // ---------- cutting the openings out of the city and the decals ----------
    struct CV { public Vector3 p, n; public Vector2 uv; public float u, y; }

    static void SplitPoly(List<CV> poly, bool byU, float val, List<CV> less, List<CV> more)
    {
        less.Clear(); more.Clear(); int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % n];
            float da = (byU ? a.u : a.y) - val, db = (byU ? b.u : b.y) - val;
            if (da <= 0) less.Add(a);
            if (da >= 0) more.Add(a);
            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                float t = da / (da - db);
                var c = new CV { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t), uv = Vector2.Lerp(a.uv, b.uv, t), u = Mathf.Lerp(a.u, b.u, t), y = Mathf.Lerp(a.y, b.y, t) };
                less.Add(c); more.Add(c);
            }
        }
    }
    static bool Solid(List<CV> poly)
    {
        if (poly.Count < 3) return false;
        float area = 0; for (int i = 1; i + 1 < poly.Count; i++) area += Vector3.Cross(poly[i].p - poly[0].p, poly[i + 1].p - poly[0].p).magnitude;
        return area > 2e-5f;
    }
    // what is left of each polygon outside the rectangle
    static List<List<CV>> Subtract(List<List<CV>> polys, Hole h)
    {
        var res = new List<List<CV>>(); var a = new List<CV>(); var b = new List<CV>(); var c = new List<CV>(); var d = new List<CV>();
        foreach (var poly in polys)
        {
            if (poly.Max(v => v.u) <= h.u0 + 1e-3f || poly.Min(v => v.u) >= h.u1 - 1e-3f || poly.Max(v => v.y) <= h.y0 + 1e-3f || poly.Min(v => v.y) >= h.y1 - 1e-3f) { res.Add(poly); continue; }
            SplitPoly(poly, true, h.u0, a, b); if (Solid(a)) res.Add(new List<CV>(a));
            SplitPoly(b, true, h.u1, c, d); if (Solid(d)) res.Add(new List<CV>(d));
            SplitPoly(c, false, h.y0, a, b); if (Solid(a)) res.Add(new List<CV>(a));
            SplitPoly(b, false, h.y1, c, d); if (Solid(d)) res.Add(new List<CV>(d));
        }
        return res;
    }

    static void Carve(GameObject city, List<Wall> walls, Dictionary<MeshFilter, HashSet<int>> remove, InteriorShell shell, Mesh holder, Transform parent)
    {
        var frags = new Dictionary<(Material mat, int layer, bool solid), Buf>();
        var all = walls.Count > 0 ? walls[0].box : new Bounds(); foreach (var w in walls) all.Encapsulate(w.box);
        var targets = new List<(MeshFilter mf, int kind)>();                  // 0 old city, 1 flat decals, 2 kit pieces only
        foreach (var mf in city.GetComponentsInChildren<MeshFilter>(false)) targets.Add((mf, 0));
        foreach (var mf in decals) targets.Add((mf, 1));
        foreach (var mf in remove.Keys) if (!targets.Any(t => t.mf == mf)) targets.Add((mf, 2));
        int cutTris = 0, gone = 0;
        foreach (var (mf, kind) in targets)
        {
            var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>(); if (!mesh || !mr) continue;
            remove.TryGetValue(mf, out var kill);
            bool clip = kind != 2 && walls.Count > 0 && mr.bounds.Intersects(all);
            if (!clip && kill == null) continue;
            var M = mf.transform.localToWorldMatrix; var v = mesh.vertices; var nr = mesh.normals; var uv = mesh.uv;
            float band0 = kind == 0 ? -0.3f : -0.03f, band1 = kind == 0 ? 0.3f : 0.5f;
            var mats = mr.sharedMaterials; var subs = new List<int[]>(); bool changed = false;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s); var keep = new List<int>(t.Length);
                var mat = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    if (kill != null && s == 0 && kill.Contains(k)) { changed = true; gone++; continue; }
                    if (clip && mat)
                    {
                        var p0 = M.MultiplyPoint3x4(v[t[k]]); var p1 = M.MultiplyPoint3x4(v[t[k + 1]]); var p2 = M.MultiplyPoint3x4(v[t[k + 2]]);
                        var lo = Vector3.Min(p0, Vector3.Min(p1, p2)); var hi = Vector3.Max(p0, Vector3.Max(p1, p2));
                        if (lo.x < all.max.x && hi.x > all.min.x && lo.z < all.max.z && hi.z > all.min.z && lo.y < all.max.y)
                        {
                            List<List<CV>> polys = null;
                            foreach (var w in walls)
                            {
                                if (lo.x > w.box.max.x || hi.x < w.box.min.x || lo.z > w.box.max.z || hi.z < w.box.min.z) continue;
                                float d0 = Vector3.Dot(p0 - w.O, w.n), d1 = Vector3.Dot(p1 - w.O, w.n), d2 = Vector3.Dot(p2 - w.O, w.n);
                                if (d0 < band0 || d0 > band1 || d1 < band0 || d1 > band1 || d2 < band0 || d2 > band1) continue;     // not lying on this wall
                                float u0 = Vector3.Dot(p0 - w.O, w.f), u1 = Vector3.Dot(p1 - w.O, w.f), u2 = Vector3.Dot(p2 - w.O, w.f);
                                float ua = Mathf.Min(u0, Mathf.Min(u1, u2)), ub = Mathf.Max(u0, Mathf.Max(u1, u2));
                                foreach (var h in w.holes)
                                {
                                    if (ub <= h.u0 + 1e-3f || ua >= h.u1 - 1e-3f || hi.y <= h.y0 + 1e-3f || lo.y >= h.y1 - 1e-3f) continue;
                                    if (polys == null)
                                    {
                                        Vector3 N(int i) => nr.Length > i ? M.MultiplyVector(nr[i]).normalized : w.n;
                                        Vector2 U(int i) => uv.Length > i ? uv[i] : Vector2.zero;
                                        polys = new List<List<CV>> { new List<CV> {
                                            new CV { p = p0, n = N(t[k]), uv = U(t[k]), u = u0, y = p0.y }, new CV { p = p1, n = N(t[k + 1]), uv = U(t[k + 1]), u = u1, y = p1.y }, new CV { p = p2, n = N(t[k + 2]), uv = U(t[k + 2]), u = u2, y = p2.y } } };
                                    }
                                    polys = Subtract(polys, h);
                                }
                                if (polys != null) break;
                            }
                            if (polys != null)
                            {
                                var key = (mat, mf.gameObject.layer, kind == 0);
                                if (!frags.TryGetValue(key, out var fb)) frags[key] = fb = new Buf();
                                foreach (var poly in polys)
                                {
                                    int i0 = fb.v.Count;
                                    foreach (var c in poly) { fb.v.Add(c.p); fb.n.Add(c.n); fb.uv.Add(c.uv); }
                                    for (int i = 1; i + 1 < poly.Count; i++) { fb.t.Add(i0); fb.t.Add(i0 + i); fb.t.Add(i0 + i + 1); }
                                }
                                changed = true; cutTris++; continue;
                            }
                        }
                    }
                    keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]);
                }
                subs.Add(keep.ToArray());
            }
            if (!changed) continue;
            // a copy with the triangles gone; the name ends in "_cut" so CityDetail's own restore puts the city mesh back on a rebuild
            var cut = Object.Instantiate(mesh); cut.name = mesh.name + "_cut";
            for (int s = 0; s < subs.Count; s++) cut.SetTriangles(subs[s], s);
            AssetDatabase.AddObjectToAsset(cut, holder);
            shell.filters.Add(mf); shell.originals.Add(mesh);
            mf.sharedMesh = cut; if (mf.TryGetComponent<MeshCollider>(out var mc)) mc.sharedMesh = cut;
        }
        // the clipped pieces come back with the material they had; the old wall's pieces stop bullets as before
        var fr = new GameObject("Cut pieces"); fr.transform.SetParent(parent, false);
        foreach (var kv in frags)
        {
            if (kv.Value.t.Count == 0) continue;
            var mesh = ToMesh(kv.Value, "Frag_" + kv.Key.mat.name, true); AssetDatabase.AddObjectToAsset(mesh, holder);
            var go = new GameObject(mesh.name); go.transform.SetParent(fr.transform, false); go.isStatic = true; go.layer = kv.Key.layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key.mat;
            if (kv.Key.solid) go.AddComponent<MeshCollider>().sharedMesh = mesh; else mr.shadowCastingMode = ShadowCastingMode.Off;
        }
        Debug.Log($"[interiors] cut: {gone} triangles of kit doors and panes taken out, {cutTris} wall / decal triangles clipped round {walls.Sum(w => w.holes.Count)} openings into {frags.Count} piece meshes");
    }

    // ---------- Enterable Furnished Half-Open Shops & Garages ----------
    // Replaces every black-backed half-open rolling shutter ("shop_open") within 220 m with a real carved walk-in room
    // furnished as one of 6 Libyan street businesses: Restaurant, Tailor, Barbershop, Grocery, Office, or Car Garage.
    static int BuildOpenShops(Transform city, Vector3 player, List<Plan> openedBuildings, List<Wall> walls, Dictionary<MeshFilter, HashSet<int>> remove, Transform parent)
    {
        var shopsRoot = new GameObject("Open Shops & Garages").transform;
        shopsRoot.SetParent(parent, false);

        // Shared shop prop materials (converted to HDRP/Lit by HdrpSetup.ConvertAll() right after Apply())
        Material M(string nm, Color c, float sm = 0.25f, float mt = 0f)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("HDRP/Lit");
            var m = new Material(sh) { name = "Shop_" + nm };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", sm); m.SetFloat("_Metallic", mt);
            return m;
        }
        var mFloor = mTile ? mTile : M("Floor", new Color(0.56f, 0.53f, 0.47f), 0.3f);
        var mConcFloor = mConc ? mConc : M("Conc", new Color(0.42f, 0.41f, 0.39f), 0.12f);
        var mWallA = (mWall != null && mWall.Length > 0) ? mWall[0] : M("Wall", new Color(0.76f, 0.72f, 0.65f), 0.08f);
        var mCeiling = mCeil ? mCeil : M("Ceil", new Color(0.80f, 0.78f, 0.74f), 0.05f);
        var mWoodD = mWood ? mWood : M("WoodD", new Color(0.36f, 0.23f, 0.14f), 0.28f);
        var mWoodB = mWoodL ? mWoodL : M("WoodB", new Color(0.58f, 0.43f, 0.28f), 0.25f);
        var mSteel = mMetal ? mMetal : M("Steel", new Color(0.46f, 0.48f, 0.50f), 0.55f, 0.75f);
        var mWhiteAp = mWhite ? mWhite : M("White", new Color(0.88f, 0.88f, 0.86f), 0.45f);
        var mRed = M("Red", new Color(0.68f, 0.15f, 0.12f), 0.38f, 0.25f);
        var mBlue = M("Blue", new Color(0.16f, 0.30f, 0.54f), 0.35f, 0.2f);
        var mGreen = M("Green", new Color(0.20f, 0.44f, 0.26f), 0.3f);
        var mOchre = M("Ochre", new Color(0.74f, 0.56f, 0.22f), 0.28f);
        var mMirror = M("Mirror", new Color(0.75f, 0.82f, 0.86f), 0.94f, 0.85f);
        var mRubber = M("Rubber", new Color(0.08f, 0.08f, 0.09f), 0.14f);
        var mLeather = M("Leather", new Color(0.24f, 0.12f, 0.09f), 0.35f);
        var mLampGlow = M("Lamp", new Color(1f, 0.95f, 0.82f), 0.1f);
        if (mLampGlow.HasProperty("_EmissionColor")) { mLampGlow.EnableKeyword("_EMISSION"); mLampGlow.SetColor("_EmissionColor", new Color(1.6f, 1.45f, 1.15f)); }

        string[] kindNames = { "Restaurant", "Tailor", "Barbershop", "Grocery", "Office", "CarGarage" };
        var placedCentres = new List<Vector3>();
        int count = 0, skY = 0, skSpan = 0, skShut = 0, skWall = 0, skBld = 0;

        var candidates = darks.OrderBy(dk => Flat(dk.c - player).sqrMagnitude).ToList();
        foreach (var dk in candidates)
        {
            if (count >= 42) break;
            if (Flat(dk.c - player).magnitude > 230f) break;

            // Measure height and orientation-independent horizontal span (Benghazi streets are diagonal!)
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var q in dk.pts) { if (q.y < minY) minY = q.y; if (q.y > maxY) maxY = q.y; }
            if (minY > 0.65f || maxY < 1.05f || maxY > 3.35f) { skY++; continue; }

            Vector3 pA = dk.pts[0], pB = dk.pts[0]; float bestD = 0f;
            for (int a = 0; a < dk.pts.Count; a++)
                for (int b = a + 1; b < dk.pts.Count; b++)
                {
                    float dd = Flat(dk.pts[b] - dk.pts[a]).sqrMagnitude;
                    if (dd > bestD) { bestD = dd; pA = dk.pts[a]; pB = dk.pts[b]; }
                }
            float span = Mathf.Sqrt(bestD);
            if (span < 1.35f || span > 5.8f) { skSpan++; continue; }

            // Must have a nearby rolling shutter (Detail_KitShopShutter) so we specifically open half-open shops & garages
            bool hasShutter = shutters.Any(sh => Flat(sh.c - dk.c).sqrMagnitude < 2.8f * 2.8f && sh.c.y > 0.6f && sh.c.y < 3.8f);
            if (!hasShutter) { skShut++; continue; }

            // Skip if already inside an opened multi-room building or too close to another carved shop
            if (openedBuildings.Any(p => Inside(p.b.poly, dk.c) || EdgeDist(p.b.poly, dk.c) < 1.2f)) { skBld++; continue; }
            if (placedCentres.Any(pc => Flat(pc - dk.c).sqrMagnitude < 3.6f * 3.6f)) continue;

            Vector3 f = Flat(pB - pA).normalized;
            Vector3 nCand = new Vector3(-f.z, 0f, f.x);
            Vector3 n = nCand; RaycastHit wh = default; bool hitWall = false;
            foreach (var side in new[] { nCand, -nCand })
            {
                if (WallHit(new Vector3(dk.c.x, 1.2f, dk.c.z) + side * 1.8f, -side, 3.0f, city, out var h))
                { n = side; wh = h; hitWall = true; break; }
            }
            if (!hitWall) { skWall++; continue; }
            // Ensure right-handed frame: f x up = n  ->  f = Vector3.Cross(Vector3.up, n)
            f = Vector3.Cross(Vector3.up, n).normalized;
            Vector3 O = new Vector3(wh.point.x, 0f, wh.point.z);

            float u0 = float.MaxValue, u1 = float.MinValue;
            foreach (var q in dk.pts) { float u = Vector3.Dot(q - O, f); if (u < u0) u0 = u; if (u > u1) u1 = u; }
            float openW = u1 - u0;
            if (openW < 1.30f) continue;
            float openH = Mathf.Clamp(Mathf.Max(maxY, 2.12f), 2.08f, 2.55f); // player capsule is 1.8m: always walk-in clear!

            // 1. Delete the black Detail_KitDark void rectangle
            if (!remove.TryGetValue(dk.mf, out var kill)) remove[dk.mf] = kill = new HashSet<int>();
            foreach (int ti in dk.tris) kill.Add(ti);

            // 2. Register wall hole so Carve(...) cuts the exact walk-in opening out of the solid city building mesh
            var wall = new Wall { O = O, f = f, n = n, L = openW + 0.6f, free = true };
            wall.holes.Add(new Hole { u0 = u0 + 0.04f, u1 = u1 - 0.04f, y0 = 0f, y1 = openH });
            var wb = new Bounds(O + f * ((u0 + u1) * 0.5f) + Vector3.up * (openH * 0.5f), Vector3.one * 0.4f);
            wb.Encapsulate(O + f * u0 - n * 0.5f); wb.Encapsulate(O + f * u1 + n * 0.5f + Vector3.up * (openH + 0.4f));
            wall.box = wb;
            walls.Add(wall);

            // 3. Build a real walk-in, warmly lit, furnished 3D shop/garage room extending 4.3 m inside the building!
            int kind = count % 6;
            float roomW = Mathf.Max(openW + 0.8f, 3.3f), roomD = 4.3f, roomH = 3.0f;
            float uMid = (u0 + u1) * 0.5f;
            Vector3 origin = O + f * uMid;
            var shopGo = new GameObject($"Shop_{count:00}_{kindNames[kind]}");
            shopGo.transform.SetParent(shopsRoot, false);
            shopGo.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(-n, Vector3.up)); // local +Z goes INTO the shop!
            shopGo.isStatic = true;

            void Box(string nm, Vector3 pos, Vector3 sz, Material mat, bool col = true)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = nm; g.isStatic = true;
                g.transform.SetParent(shopGo.transform, false);
                g.transform.localPosition = pos; g.transform.localScale = sz;
                g.GetComponent<MeshRenderer>().sharedMaterial = mat;
                if (!col) Object.DestroyImmediate(g.GetComponent<Collider>());
            }
            void Cyl(string nm, Vector3 pos, Vector3 sz, Vector3 euler, Material mat, bool col = true)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                g.name = nm; g.isStatic = true;
                g.transform.SetParent(shopGo.transform, false);
                g.transform.localPosition = pos; g.transform.localScale = sz; g.transform.localEulerAngles = euler;
                g.GetComponent<MeshRenderer>().sharedMaterial = mat;
                if (!col) Object.DestroyImmediate(g.GetComponent<Collider>());
            }

            // Room shell (floor connects seamlessly to street threshold, side walls, back wall, ceiling, front lintel)
            float hw = roomW * 0.5f;
            Box("Floor", new Vector3(0, 0.02f, roomD * 0.5f - 0.15f), new Vector3(roomW + 0.2f, 0.08f, roomD + 0.4f), kind == 5 ? mConcFloor : mFloor);
            Box("Ceiling", new Vector3(0, roomH, roomD * 0.5f), new Vector3(roomW + 0.2f, 0.14f, roomD + 0.2f), mCeiling);
            Box("BackWall", new Vector3(0, roomH * 0.5f, roomD), new Vector3(roomW + 0.2f, roomH, 0.18f), mWallA);
            Box("LeftWall", new Vector3(-hw, roomH * 0.5f, roomD * 0.5f), new Vector3(0.18f, roomH, roomD + 0.2f), mWallA);
            Box("RightWall", new Vector3(hw, roomH * 0.5f, roomD * 0.5f), new Vector3(0.18f, roomH, roomD + 0.2f), mWallA);
            Box("FrontLintel", new Vector3(0, openH + (roomH - openH) * 0.5f, 0.06f), new Vector3(roomW, Mathf.Max(0.2f, roomH - openH), 0.18f), mWallA);
            float sideTrim = Mathf.Max(0f, (roomW - openW) * 0.5f);
            if (sideTrim > 0.06f)
            {
                Box("FrontSideL", new Vector3(-hw + sideTrim * 0.5f, openH * 0.5f, 0.06f), new Vector3(sideTrim, openH, 0.18f), mWallA);
                Box("FrontSideR", new Vector3(hw - sideTrim * 0.5f, openH * 0.5f, 0.06f), new Vector3(sideTrim, openH, 0.18f), mWallA);
            }

            // Ceiling fluorescent tube + warm HDRP interior light so the shop is brightly visible from the street
            Box("CeilingLamp", new Vector3(0, roomH - 0.1f, roomD * 0.48f), new Vector3(0.95f, 0.06f, 0.16f), mLampGlow, false);
            var ltGo = new GameObject("ShopLight"); ltGo.transform.SetParent(shopGo.transform, false);
            ltGo.transform.localPosition = new Vector3(0, roomH - 0.35f, roomD * 0.48f);
            var lt = ltGo.AddComponent<Light>(); lt.type = LightType.Point; lt.range = 6.2f; lt.intensity = 2.6f; lt.shadows = LightShadows.None;
            lt.color = kind == 5 ? new Color(0.92f, 0.96f, 1f) : new Color(1f, 0.91f, 0.76f);

            // Furnish specifically by business type (keeping central entrance aisle clear for the player to walk in!)
            switch (kind)
            {
                case 0: // Restaurant (مطعم)
                    Box("ServeCounter", new Vector3(0, 0.48f, roomD - 0.95f), new Vector3(roomW - 0.9f, 0.96f, 0.62f), mWhiteAp);
                    Box("CounterTop", new Vector3(0, 0.98f, roomD - 0.95f), new Vector3(roomW - 0.85f, 0.06f, 0.68f), mSteel, false);
                    Box("GrillHood", new Vector3(0, 2.25f, roomD - 0.45f), new Vector3(1.5f, 0.55f, 0.6f), mSteel, false);
                    Box("DrinkFridge", new Vector3(hw - 0.45f, 0.95f, roomD - 0.48f), new Vector3(0.65f, 1.9f, 0.65f), mRed);
                    Box("Table1", new Vector3(-hw + 0.65f, 0.74f, 1.55f), new Vector3(0.82f, 0.06f, 0.82f), mWoodB);
                    Box("Table1Leg", new Vector3(-hw + 0.65f, 0.36f, 1.55f), new Vector3(0.10f, 0.72f, 0.10f), mSteel, false);
                    Box("Chair1", new Vector3(-hw + 0.65f, 0.24f, 2.15f), new Vector3(0.42f, 0.48f, 0.42f), mWoodD);
                    Box("MenuBoard", new Vector3(0, 2.1f, roomD - 0.12f), new Vector3(1.7f, 0.65f, 0.05f), mGreen, false);
                    break;
                case 1: // Tailor (خياط)
                    Box("CutTable", new Vector3(0.2f, 0.45f, roomD - 1.35f), new Vector3(1.7f, 0.9f, 0.95f), mWoodB);
                    Box("FabricBolt1", new Vector3(-0.2f, 0.98f, roomD - 1.35f), new Vector3(0.55f, 0.14f, 0.25f), mRed, false);
                    Box("FabricBolt2", new Vector3(0.45f, 0.98f, roomD - 1.25f), new Vector3(0.55f, 0.14f, 0.25f), mBlue, false);
                    Box("FabricShelf", new Vector3(-hw + 0.32f, 1.1f, 2.2f), new Vector3(0.42f, 2.1f, 2.2f), mWoodD);
                    for (int s = 0; s < 4; s++)
                        Box("Cloth" + s, new Vector3(-hw + 0.35f, 0.45f + s * 0.48f, 1.6f + s * 0.35f), new Vector3(0.32f, 0.22f, 0.6f), s % 2 == 0 ? mOchre : mBlue, false);
                    Box("SewingDesk", new Vector3(hw - 0.55f, 0.38f, 1.6f), new Vector3(0.75f, 0.76f, 1.1f), mWoodD);
                    Box("SewingMachine", new Vector3(hw - 0.55f, 0.90f, 1.6f), new Vector3(0.24f, 0.28f, 0.42f), mWhiteAp, false);
                    break;
                case 2: // Barbershop (حلاق)
                    Box("MirrorDesk", new Vector3(-hw + 0.36f, 0.42f, 2.1f), new Vector3(0.48f, 0.84f, 2.6f), mWoodD);
                    Box("MirrorGlass", new Vector3(-hw + 0.13f, 1.55f, 2.1f), new Vector3(0.05f, 1.15f, 2.3f), mMirror, false);
                    for (int c = 0; c < 2; c++)
                    {
                        float cz = 1.45f + c * 1.35f;
                        Cyl("BarberBase" + c, new Vector3(-hw + 1.15f, 0.22f, cz), new Vector3(0.48f, 0.22f, 0.48f), Vector3.zero, mSteel);
                        Box("BarberSeat" + c, new Vector3(-hw + 1.15f, 0.52f, cz), new Vector3(0.54f, 0.16f, 0.54f), mLeather);
                        Box("BarberBack" + c, new Vector3(-hw + 1.38f, 0.88f, cz), new Vector3(0.14f, 0.62f, 0.52f), mLeather);
                    }
                    Box("WaitBench", new Vector3(hw - 0.45f, 0.26f, 2.1f), new Vector3(0.55f, 0.52f, 1.9f), mBlue);
                    break;
                case 3: // Grocery Store (مواد غذائية)
                    Box("Checkout", new Vector3(-hw + 0.72f, 0.46f, 1.45f), new Vector3(1.1f, 0.92f, 0.6f), mWoodB);
                    Box("CashReg", new Vector3(-hw + 0.55f, 1.02f, 1.45f), new Vector3(0.36f, 0.22f, 0.32f), mSteel, false);
                    Box("ColdFridge", new Vector3(hw - 0.45f, 0.98f, 1.55f), new Vector3(0.68f, 1.95f, 0.72f), mWhiteAp);
                    Box("ShelfBack", new Vector3(0, 1.05f, roomD - 0.32f), new Vector3(roomW - 0.6f, 2.05f, 0.42f), mSteel);
                    Box("ShelfSide", new Vector3(hw - 0.32f, 1.05f, 2.95f), new Vector3(0.42f, 2.05f, 1.8f), mSteel);
                    for (int g = 0; g < 6; g++)
                        Box("Goods" + g, new Vector3(-hw + 0.6f + g * 0.42f, 0.75f + (g % 3) * 0.42f, roomD - 0.36f), new Vector3(0.28f, 0.24f, 0.26f),
                            g % 3 == 0 ? mRed : g % 3 == 1 ? mOchre : mGreen, false);
                    break;
                case 4: // Office (مكتب)
                    Box("ExecDesk", new Vector3(0, 0.39f, roomD - 1.35f), new Vector3(1.65f, 0.78f, 0.82f), mWoodD);
                    Box("Monitor", new Vector3(0.1f, 1.02f, roomD - 1.45f), new Vector3(0.54f, 0.36f, 0.08f), mRubber, false);
                    Box("OfficeChair", new Vector3(0, 0.48f, roomD - 0.65f), new Vector3(0.55f, 0.92f, 0.55f), mLeather);
                    Box("FileCab1", new Vector3(-hw + 0.42f, 0.78f, roomD - 0.45f), new Vector3(0.52f, 1.56f, 0.62f), mSteel);
                    Box("FileCab2", new Vector3(hw - 0.42f, 0.78f, roomD - 0.45f), new Vector3(0.52f, 1.56f, 0.62f), mSteel);
                    Box("VisitorChair", new Vector3(-0.45f, 0.42f, 1.85f), new Vector3(0.48f, 0.82f, 0.48f), mBlue);
                    break;
                default: // Car Garage (جراج سيارة)
                    Box("Workbench", new Vector3(0, 0.46f, roomD - 0.45f), new Vector3(roomW - 0.9f, 0.92f, 0.70f), mSteel);
                    Box("ToolChest", new Vector3(-hw + 0.65f, 0.55f, roomD - 0.50f), new Vector3(0.85f, 1.10f, 0.52f), mRed);
                    for (int t = 0; t < 3; t++)
                        Cyl("TyreStackL" + t, new Vector3(-hw + 0.52f, 0.14f + t * 0.26f, 1.75f), new Vector3(0.68f, 0.12f, 0.68f), Vector3.zero, mRubber);
                    Cyl("OilDrum1", new Vector3(hw - 0.52f, 0.46f, 1.65f), new Vector3(0.58f, 0.46f, 0.58f), Vector3.zero, mBlue);
                    Cyl("OilDrum2", new Vector3(hw - 0.52f, 0.46f, 2.38f), new Vector3(0.58f, 0.46f, 0.58f), Vector3.zero, mRed);
                    Box("PartsRack", new Vector3(hw - 0.35f, 1.0f, 3.25f), new Vector3(0.45f, 1.95f, 1.15f), mSteel);
                    break;
            }

            placedCentres.Add(dk.c);
            count++;
        }
        Debug.Log($"[interiors] built {count} enterable furnished half-open shops & garages (skips: y={skY}, span={skSpan}, noShutter={skShut}, noWall={skWall}, openedBld={skBld})");
        return count;
    }
}
