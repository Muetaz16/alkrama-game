using System.Collections.Generic; using System.IO; using System.Linq; using System.Text;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
// NO OBJECT STANDS IN ANOTHER (owner, 16 Dec 2026: "a strict rule in the game: no object may pass through another object, of
// any kind ... a car may touch a wall it ran into, but not as if the wall had been built on it"). The cars and the street's
// pieces were set down by a box against the physics colliders; the walls that are drawn (corners, plinths, broken edges of the
// cut city) go past their colliders, and a car stood inside a building's corner. Here the things that are DRAWN are tested:
// each car and piece as a field of its own body (per 6 cm cell the height it fills, its rim of one cell given away: touching is
// allowed) against every drawn wall near it and against its neighbours. What stands in something is moved to the nearest free
// place (2.4 m at most, off the lanes, on level ground); what finds none is taken away.
//   Unity -batchmode -quit -projectPath <proj> -executeMethod CityDetail.SolidAudit      (reads only)
//   Unity -batchmode -quit -projectPath <proj> -executeMethod CityDetail.SolidFix        (moves, saves the scene)
public static partial class CityDetail
{
    const string SolidOut = "D:/Alkarama/gfx_work/solid.txt"; const float Cell = 0.06f;
    class Body
    {
        public int nx, nz; public Vector3 min; public float[] lo, hi; public Vector3[] pts; public Bounds b;
        public bool Has(Vector3 p)
        {
            int x = Mathf.FloorToInt((p.x - min.x) / Cell), z = Mathf.FloorToInt((p.z - min.z) / Cell);
            if (x < 0 || z < 0 || x >= nx || z >= nz) return false; int i = z * nx + x; return p.y > lo[i] + 0.04f && p.y < hi[i] - 0.04f;
        }
    }
    static readonly Dictionary<Mesh, Body> bodies = new();
    static MeshFilter Lod0(Transform t) { var fs = t.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh).ToArray(); return fs.FirstOrDefault(m => m.name == "LOD0") ?? fs.OrderByDescending(m => m.sharedMesh.vertexCount).FirstOrDefault(); }
    static Body BodyOf(MeshFilter mf)
    {
        var me = mf.sharedMesh; if (bodies.TryGetValue(me, out var b)) return b;
        b = new Body { b = me.bounds }; b.min = me.bounds.min; b.nx = Mathf.Max(1, Mathf.CeilToInt(me.bounds.size.x / Cell)); b.nz = Mathf.Max(1, Mathf.CeilToInt(me.bounds.size.z / Cell));
        int n = b.nx * b.nz; var lo = new float[n]; var hi = new float[n]; for (int i = 0; i < n; i++) { lo[i] = 1e9f; hi[i] = -1e9f; }
        var v = me.vertices; var t = me.triangles; var pts = new List<Vector3>(); var seen = new HashSet<Vector3Int>();
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 p = v[t[i]], e1 = v[t[i + 1]] - p, e2 = v[t[i + 2]] - p; int k = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(e1.magnitude, e2.magnitude, (e1 - e2).magnitude) / (Cell * 0.7f)), 1, 120);
            for (int a = 0; a <= k; a++) for (int c = 0; c <= k - a; c++)
                {
                    var q = p + e1 * ((float)a / k) + e2 * ((float)c / k); int x = Mathf.Clamp((int)((q.x - b.min.x) / Cell), 0, b.nx - 1), z = Mathf.Clamp((int)((q.z - b.min.z) / Cell), 0, b.nz - 1), j = z * b.nx + x;
                    if (q.y < lo[j]) lo[j] = q.y; if (q.y > hi[j]) hi[j] = q.y;
                    if (seen.Add(Vector3Int.FloorToInt(q / 0.08f))) pts.Add(q);
                }
        }
        // the rim given away: a cell counts only if its eight neighbours are filled too, and no higher than the lowest of them
        b.lo = new float[n]; b.hi = new float[n];
        for (int z = 0; z < b.nz; z++) for (int x = 0; x < b.nx; x++)
            {
                float l = -1e9f, h = 1e9f; for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int xx = x + dx, zz = z + dz; if (xx < 0 || zz < 0 || xx >= b.nx || zz >= b.nz) { h = -1e9f; continue; } int j = zz * b.nx + xx; l = Mathf.Max(l, lo[j]); h = Mathf.Min(h, hi[j]); }
                b.lo[z * b.nx + x] = l; b.hi[z * b.nx + x] = h;
            }
        b.pts = pts.ToArray(); return bodies[me] = b;
    }
    struct WallTri { public Vector3 a, b, c; public short src; }
    static readonly Dictionary<Vector2Int, List<int>> wallGrid = new(); static readonly List<WallTri> walls = new(); static readonly List<string> wallSrc = new();
    class Piece { public Transform t; public MeshFilter mf; public Body b; public bool car; public float foot; public string kind; }
    static Vector2Int Key(float x, float z) => new(Mathf.FloorToInt(x / 2f), Mathf.FloorToInt(z / 2f));

    static List<Piece> SolidPieces()
    {
        var l = new List<Piece>(); void Add(Transform t, bool car) { if (!t.gameObject.activeInHierarchy) return; var mf = Lod0(t); if (!mf) return; l.Add(new Piece { t = t, mf = mf, b = BodyOf(mf), car = car, kind = System.Text.RegularExpressions.Regex.Replace(t.name, @"[\d\(\)]+$", "").Trim() }); }
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)) if (t.name.StartsWith("pack ") && t.parent && t.parent.name == "Cars") Add(t, true);
        var sp = GameObject.Find("Street Pack"); if (sp) foreach (Transform t in sp.transform) if (!t.name.StartsWith("corniche path") && !t.name.StartsWith("telecom")) Add(t, false);
        foreach (var p in l) p.foot = Foot(p); return l;
    }
    static float Foot(Piece p) { var m = p.mf.transform.localToWorldMatrix; float y = 1e9f; for (int i = 0; i < p.b.pts.Length; i += 3) y = Mathf.Min(y, m.MultiplyPoint3x4(p.b.pts[i]).y); return y; }
    static void GatherWalls(List<Piece> ps)
    {
        wallGrid.Clear(); walls.Clear(); wallSrc.Clear(); var near = new HashSet<Vector2Int>();
        foreach (var p in ps) { var c = p.t.position; for (int x = -4; x <= 4; x++) for (int z = -4; z <= 4; z++) near.Add(Key(c.x + x * 2f, c.z + z * 2f)); }
        var mine = new HashSet<Transform>(ps.Select(p => p.t)); bool Mine(Transform t) { for (; t; t = t.parent) if (mine.Contains(t)) return true; return false; }
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (!r.enabled || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || !r.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh || Mine(r.transform)) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(r.name, "LOD[1-9]|[Ss]ea|[Ww]ater|[Ss]ky|[Dd]ecal")) continue;
            var me = mf.sharedMesh; var mats = r.sharedMaterials; var v = me.vertices; var m = r.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
            for (int s = 0; s < me.subMeshCount; s++)
            {
                if (me.GetTopology(s) != MeshTopology.Triangles) continue; var mat = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null; string mn = mat ? mat.name : "-";
                if (mat && mat.renderQueue >= 2990) continue;                       // glass, marks on the road
                string path = (r.transform.parent ? r.transform.parent.name + "/" : "") + r.name + " [" + mn + "]"; int src = -1; var t = me.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; float ly = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), hy = Mathf.Max(a.y, Mathf.Max(b.y, c.y)); if (hy < 0.15f || ly > 5f) continue;
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / 2f), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / 2f), z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / 2f), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / 2f);
                    if ((x1 - x0) * (z1 - z0) > 4000) continue; int id = -1;
                    for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                        {
                            var k = new Vector2Int(x, z); if (!near.Contains(k)) continue;
                            if (id < 0) { if (src < 0) { src = wallSrc.Count; wallSrc.Add(path); } id = walls.Count; walls.Add(new WallTri { a = a, b = b, c = c, src = (short)src }); }
                            if (!wallGrid.TryGetValue(k, out var l)) wallGrid[k] = l = new List<int>(); l.Add(id);
                        }
                }
            }
        }
    }
    static readonly List<Vector3> poly = new(), poly2 = new();
    static void ClipTo(int axis, float d, float sign)
    {
        poly2.Clear(); for (int i = 0; i < poly.Count; i++) { Vector3 p = poly[i], q = poly[(i + 1) % poly.Count]; float a = (d - p[axis]) * sign, b = (d - q[axis]) * sign; if (a >= 0) poly2.Add(p); if (a >= 0 != b >= 0) poly2.Add(Vector3.Lerp(p, q, a / (a - b))); }
        poly.Clear(); poly.AddRange(poly2);
    }
    /// <summary>How many points of the drawn walls (one per ~5 cm square) stand inside the piece when it stands at 'm'; 'foot': the height of its lowest point.</summary>
    static int InWalls(Piece p, Matrix4x4 m, float foot, int enough, out int src)
    {
        src = -1; var inv = m.inverse; var b = p.b.b; int n = 0; var done = new HashSet<int>(); var c = m.MultiplyPoint3x4(b.center); float r = new Vector2(m.MultiplyVector(b.extents).magnitude, 0).magnitude;
        for (int gx = Mathf.FloorToInt((c.x - r) / 2f); gx <= Mathf.FloorToInt((c.x + r) / 2f); gx++) for (int gz = Mathf.FloorToInt((c.z - r) / 2f); gz <= Mathf.FloorToInt((c.z + r) / 2f); gz++)
            {
                if (!wallGrid.TryGetValue(new Vector2Int(gx, gz), out var l)) continue;
                foreach (int id in l)
                {
                    if (!done.Add(id)) continue; var w = walls[id]; if (Mathf.Max(w.a.y, Mathf.Max(w.b.y, w.c.y)) < foot + 0.25f) continue;
                    poly.Clear(); poly.Add(inv.MultiplyPoint3x4(w.a)); poly.Add(inv.MultiplyPoint3x4(w.b)); poly.Add(inv.MultiplyPoint3x4(w.c));
                    for (int ax = 0; ax < 3 && poly.Count > 2; ax++) { ClipTo(ax, b.max[ax], 1f); if (poly.Count > 2) ClipTo(ax, b.min[ax], -1f); }
                    if (poly.Count < 3) continue;
                    for (int i = 1; i < poly.Count - 1; i++)
                    {
                        Vector3 e1 = poly[i] - poly[0], e2 = poly[i + 1] - poly[0]; int k = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(e1.magnitude, e2.magnitude) / 0.05f), 1, 100);
                        for (int a = 0; a <= k; a++) for (int d = 0; d <= k - a; d++) { var q = poly[0] + e1 * ((float)a / k) + e2 * ((float)d / k); if (p.b.Has(q) && m.MultiplyPoint3x4(q).y > foot + 0.25f) { n++; src = w.src; if (n >= enough) return n; } }
                    }
                }
            }
        return n;
    }
    static int InPieces(Piece p, Matrix4x4 m, float foot, List<Piece> ps, int enough, out string who)
    {
        who = ""; var inv = m.inverse; var c = m.MultiplyPoint3x4(p.b.b.center); float r = p.b.b.extents.magnitude; int n = 0;
        foreach (var o in ps)
        {
            if (o == p || !o.t || !o.t.gameObject.activeInHierarchy) continue; var om = o.mf.transform.localToWorldMatrix; if ((om.MultiplyPoint3x4(o.b.b.center) - c).magnitude > r + o.b.b.extents.magnitude) continue;
            var to = inv * om; int k = 0; foreach (var q in o.b.pts) if (p.b.Has(to.MultiplyPoint3x4(q))) k++;
            var back = om.inverse * m; foreach (var q in p.b.pts) if (o.b.Has(back.MultiplyPoint3x4(q))) k++;
            if (k > 0) { n += k; who = o.kind; if (n >= enough) return n; }
        }
        return n;
    }
    const int Bad = 12;           // points: less is a touch
    public static void SolidAudit() => SolidRun(false);
    public static void SolidFix() => SolidRun(true);
    static void SolidRun(bool fix)
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); Physics.SyncTransforms(); var sb = new StringBuilder(); var sw = System.Diagnostics.Stopwatch.StartNew();
        var ps = SolidPieces(); GatherWalls(ps); sb.AppendLine($"{ps.Count(p => p.car)} cars, {ps.Count(p => !p.car)} pieces; {walls.Count} drawn triangles near them from {wallSrc.Count} sources");
        int inWall = 0, inPiece = 0, movedN = 0, gone = 0; var bySrc = new Dictionary<string, int>(); var far = new List<float>(); var lanes = fix ? SolidLanes() : null;
        foreach (var p in ps)
        {
            if (!p.t.gameObject.activeInHierarchy) continue; var m = p.mf.transform.localToWorldMatrix;
            int a = InWalls(p, m, p.foot, 100000, out int s); int b = InPieces(p, m, p.foot, ps, 100000, out var who); if (a < Bad && b < Bad) continue;
            if (a >= Bad) { inWall++; string k = System.Text.RegularExpressions.Regex.Replace(wallSrc[s], @"\d+", "#"); bySrc[k] = bySrc.TryGetValue(k, out var q) ? q + 1 : 1; } if (b >= Bad) inPiece++;
            string line = $"{p.kind} at ({p.t.position.x:F1}, {p.t.position.z:F1}): walls {a} ({(a > 0 ? wallSrc[s] : "")}), pieces {b} ({who})";
            if (fix)
            {
                if (Free(p, ps, lanes, out var pos, out var rot)) { far.Add((pos - p.t.position).magnitude); p.t.SetPositionAndRotation(pos, rot); Physics.SyncTransforms(); p.foot = Foot(p); movedN++; line += $" -> moved {far[^1]:F2} m"; }
                else { p.t.gameObject.SetActive(false); Physics.SyncTransforms(); gone++; line += " -> no free place: taken away"; }
            }
            sb.AppendLine("  " + line);
        }
        sb.Insert(0, $"standing in a wall {inWall}, in another piece {inPiece}; moved {movedN} (median {(far.Count > 0 ? far.OrderBy(x => x).ElementAt(far.Count / 2) : 0):F2} m, most {(far.Count > 0 ? far.Max() : 0):F2}), taken away {gone}; {sw.Elapsed.TotalSeconds:F0} s\nby what: {string.Join("; ", bySrc.OrderByDescending(x => x.Value).Take(25).Select(x => $"{x.Key} {x.Value}"))}\n");
        var old = GameObject.Find("Solid Walls"); if (fix && old) { Object.DestroyImmediate(old); Physics.SyncTransforms(); }
        OpenWalls(sb, fix);
        File.WriteAllText(SolidOut, sb.ToString()); Debug.Log("[solid] " + sb.ToString().Split('\n')[0]);
        if (fix) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
    }
    static List<Vector3[]> SolidLanes() { var l = new List<Vector3[]>(); var c = GameObject.Find("Street Pack"); if (c) foreach (Transform t in c.transform) if (t.name.StartsWith("corniche path")) l.Add(t.Cast<Transform>().Select(x => x.position).ToArray()); return l; }
    static float LaneDist(List<Vector3[]> lanes, Vector3 p) { float d = 1e9f; p.y = 0; foreach (var l in lanes) for (int i = 0; i + 1 < l.Length; i++) { Vector3 a = l[i], b = l[i + 1]; a.y = b.y = 0; var u = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, u) / Mathf.Max(1e-6f, u.sqrMagnitude)); d = Mathf.Min(d, (a + u * t - p).magnitude); } return d; }
    static bool Free(Piece p, List<Piece> ps, List<Vector3[]> lanes, out Vector3 pos, out Quaternion rot)
    {
        Vector3 p0 = p.t.position; var r0 = p.t.rotation; float lane0 = LaneDist(lanes, p0); var rel = p.t.worldToLocalMatrix * p.mf.transform.localToWorldMatrix; var cs = p.t.GetComponentsInChildren<Collider>(); var b = p.b.b;
        bool Ground(Vector3 q, out float y)
        {
            y = 0; foreach (var c in cs) c.enabled = false; bool ok = Physics.Raycast(new Vector3(q.x, p.foot + 1.6f, q.z), Vector3.down, out var h, 3f, ~(1 << 21), QueryTriggerInteraction.Ignore); foreach (var c in cs) c.enabled = true; y = h.point.y; return ok && Mathf.Abs(y - (p.foot + 0.03f)) < 0.22f;
        }
        for (float r = 0.1f; r <= 2.45f; r += r < 0.8f ? 0.1f : 0.2f)
            for (int i = 0; i < 16; i++)
                foreach (float yaw in new[] { 0f, 7f, -7f, 15f, -15f })
                {
                    var d = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * r; var q = p0 + d; float ln = LaneDist(lanes, q); if (ln < 4.6f && ln < lane0 - 0.02f) continue;
                    var rt = Quaternion.Euler(0, yaw, 0) * r0; var m = Matrix4x4.TRS(q, rt, p.t.lossyScale) * rel;
                    if (InWalls(p, m, p.foot, 4, out _) >= 4 || InPieces(p, m, p.foot, ps, 4, out _) >= 4) continue;
                    // level ground under its middle and its four corners, and nothing solid in its box
                    float lo = 1e9f, hi = -1e9f; bool ok = true; for (int k = 0; k < 5 && ok; k++) { var c = b.center + new Vector3(k == 4 ? 0 : (k & 1) == 0 ? -b.extents.x : b.extents.x, 0, k == 4 ? 0 : (k & 2) == 0 ? -b.extents.z : b.extents.z) * 0.9f; ok = Ground(m.MultiplyPoint3x4(c), out float y); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                    if (!ok || hi - lo > 0.3f) continue;
                    var lift = Vector3.up * 0.15f; var half = Vector3.Scale(b.extents, p.mf.transform.lossyScale) * 0.94f; half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z)); bool hit = false;
                    foreach (var c in Physics.OverlapBox(m.MultiplyPoint3x4(b.center) + lift, half, m.rotation, ~(1 << 21), QueryTriggerInteraction.Ignore)) if (!cs.Contains(c) && c.bounds.max.y > p.foot + 0.3f && !(c.ClosestPoint(new Vector3(q.x, p.foot, q.z)).y < p.foot + 0.1f && c.bounds.size.x > 60f)) { hit = true; break; }
                    if (hit) continue; pos = q; rot = rt; return true;
                }
        pos = p0; rot = r0; return false;
    }
    /// <summary>Walls that are drawn but have no body: a man would walk through them. Points at chest height on near-upright drawn faces, with walkable ground in front, against the colliders.</summary>
    static void OpenWalls(StringBuilder sb, bool fix)
    {
        var cv = new List<Vector3>(); int skipped = 0;
        var open = new Dictionary<string, (float area, Vector3 at)>(); float all = 0, bad = 0;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (!r.enabled || !r.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh || System.Text.RegularExpressions.Regex.IsMatch(r.name, "LOD[1-9]|[Ss]ea|[Ww]ater|[Ss]ky|[Dd]ecal")) continue;
            var me = mf.sharedMesh; var v = me.vertices; var mt = r.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = mt.MultiplyPoint3x4(v[i]); var mats = r.sharedMaterials;
            for (int s = 0; s < me.subMeshCount; s++)
            {
                if (me.GetTopology(s) != MeshTopology.Triangles) continue; var mat = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null; if (mat && mat.renderQueue >= 2990) continue; var t = me.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < 1f || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > 1.3f) continue; var n = Vector3.Cross(b - a, c - a); float ar = n.magnitude / 2f; if (ar < 0.08f) continue; n /= ar * 2f; if (Mathf.Abs(n.y) > 0.4f) continue;
                    // along the line where the triangle meets 1.15 m over the sea's level
                    var xs = new List<Vector3>(); void E(Vector3 p, Vector3 q) { if (p.y > 1.15f != q.y > 1.15f) xs.Add(Vector3.Lerp(p, q, (1.15f - p.y) / (q.y - p.y))); } E(a, b); E(b, c); E(c, a); if (xs.Count < 2) continue;
                    float len = Vector3.Distance(xs[0], xs[1]); if (len < 0.25f) continue; var nh = new Vector3(n.x, 0, n.z).normalized;
                    bool needs = false;
                    for (float d = 0.15f; d < len; d += 0.5f)
                    {
                        var p = Vector3.Lerp(xs[0], xs[1], d / len); if (Mathf.Abs(p.x) > 225f || Mathf.Abs(p.z) > 225f) continue;
                        if (!UnityEngine.AI.NavMesh.SamplePosition(p + nh * 0.6f - Vector3.up * 1.1f, out _, 0.7f, UnityEngine.AI.NavMesh.AllAreas)) continue; all += 0.5f;
                        if (Physics.Raycast(p + nh * 0.45f, -nh, 0.75f, ~(1 << 21), QueryTriggerInteraction.Ignore) || Physics.CheckSphere(p + nh * 0.3f, 0.2f, ~(1 << 21), QueryTriggerInteraction.Ignore)) continue;
                        bad += 0.5f; needs = true; string k = System.Text.RegularExpressions.Regex.Replace((r.transform.parent ? r.transform.parent.name + "/" : "") + r.name, @"\d+", "#") + " [" + (mat ? mat.name : "-") + "]"; open[k] = (open.TryGetValue(k, out var o) ? o.area + 0.5f : 0.5f, p);
                    }
                    // the city's own drawn faces are given a body; what moves (doors that swing, vehicles, men) keeps its own
                    if (needs) { if (r.transform.parent && (r.transform.parent.name == "City Detail" || r.name.StartsWith("Goods"))) { cv.Add(a); cv.Add(b); cv.Add(c); } else skipped++; }
                }
            }
        }
        if (fix && cv.Count > 0)
        {
            const string path = "Assets/Benghazi/Detail/SolidWalls.asset"; var me = new Mesh { name = "SolidWalls", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var ix = new Dictionary<Vector3, int>(); var vs = new List<Vector3>(); var tr = new int[cv.Count]; for (int i = 0; i < cv.Count; i++) { if (!ix.TryGetValue(cv[i], out int j)) { ix[cv[i]] = j = vs.Count; vs.Add(cv[i]); } tr[i] = j; }
            me.SetVertices(vs); me.SetTriangles(tr, 0); me.RecalculateBounds(); AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(me, path);
            var go = new GameObject("Solid Walls") { isStatic = true }; go.AddComponent<MeshCollider>().sharedMesh = me; sb.AppendLine($"a body given to {cv.Count / 3} drawn faces ({skipped} others left: not the city's own)");
        }
        sb.AppendLine($"drawn walls a man can reach: {all:F0} m, without a body {bad:F0} m"); foreach (var o in open.OrderByDescending(x => x.Value.area).Take(40)) sb.AppendLine($"  {o.Value.area:F1} m {o.Key}, e.g. ({o.Value.at.x:F1}, {o.Value.at.z:F1})");
    }
    /// <summary>The rooms men come out of and go into: is there still a way on foot from each to the player's start?</summary>
    public static void SolidPathsBare() { bare = true; SolidPaths(); } static bool bare;       // (as it was without the new walls: to compare; run GameplaySetup.NavOnly after it)
    public static void SolidPaths()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); if (bare) { Object.DestroyImmediate(GameObject.Find("Solid Walls")); Physics.SyncTransforms(); GameplaySetup.BakeNavMesh(); } var pl = GameObject.Find("Player").transform.position; var sb = new StringBuilder(); int ok = 0, n = 0;
        UnityEngine.AI.NavMesh.SamplePosition(pl, out var h0, 5f, UnityEngine.AI.NavMesh.AllAreas);
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude).Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.name, @"^(Shop|Building) \d+")).OrderBy(t => t.name))
        {
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue; var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); n++;
            var path = new UnityEngine.AI.NavMeshPath(); bool on = false; for (int i = 0; i < 25 && !on; i++) { var q = new Vector3(Mathf.Lerp(b.min.x, b.max.x, 0.3f + 0.1f * (i % 5)), b.min.y + 0.2f, Mathf.Lerp(b.min.z, b.max.z, 0.3f + 0.1f * (i / 5))); if (UnityEngine.AI.NavMesh.SamplePosition(q, out var h, 0.6f, UnityEngine.AI.NavMesh.AllAreas) && UnityEngine.AI.NavMesh.CalculatePath(h.position, h0.position, UnityEngine.AI.NavMesh.AllAreas, path) && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete) on = true; }
            if (on) ok++; sb.AppendLine($"{t.name} {(on ? "way out" : "NO WAY")}");
        }
        var tri = UnityEngine.AI.NavMesh.CalculateTriangulation(); sb.Insert(0, $"rooms with a way to the start {ok} of {n}; navmesh {tri.indices.Length / 3} triangles\n"); File.WriteAllText("D:/Alkarama/gfx_work/paths.txt", sb.ToString()); Debug.Log("[solid] " + sb.ToString().Split('\n')[0]);
    }
}
