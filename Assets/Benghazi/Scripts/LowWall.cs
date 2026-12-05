using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The owner: the small wall an armoured vehicle drives into at speed breaks. The low wall here is the white one round
// the lighthouse field (CityDetail.Hero, LighthouseFence): square pillars 1.6 m high every 2.5 m with a 0.6 m wall
// between them. The bake merged it into a few static meshes (Detail_FenceWhite_*_c with a mesh collider, the caps in
// Detail_FenceCap_*): nothing in them could break. At every scene load it is taken apart:
//   the pieces     each box of the merged wall (a pillar, a panel) read back from the collider's own mesh - 24
//                  vertices a box, as CombineMeshes left them - and given a box collider of its own (LowWallPiece)
//   the drawing    one mesh a tile as before (not one object a piece: the frame time), the caps made again on top of
//                  the pillars; a broken piece's triangles are dropped from its tile's mesh
//   breaking       VehicleCrush's sweep ahead of a vehicle: at or above the speed for its kind (armour 2.5 m/s, a
//                  military truck 4.5, a car 7) every piece in the sweep goes - lumps of plaster thrown on ahead,
//                  dust, the crack - and a pillar takes its cap with it. Slower, the piece holds and the vehicle
//                  is stopped by it (NoClip) as before
//   cost           a few dozen debris cubes at most at a time (each gone after 12 s); one mesh index rewrite a break
// The walk map is not changed: the driven vehicles still keep to their roads. Only a vehicle sent straight through on
// purpose (LowWall.Crossing, VehicleRam) meets the wall, and the gap it leaves is for the men as well as for it.
public class LowWall : MonoBehaviour
{
    public static int Pieces, Broken, Debris;
    public static string Report = "";
    public static readonly List<LowWallPiece> All = new();
    internal class Tile { public Mesh mesh, caps; public int[] tris, capTris; public readonly HashSet<int> gone = new(), capsGone = new(); }
    static Material dustMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Pieces = Broken = Debris = 0; Report = ""; All.Clear(); dustMat = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
    static void Loaded(Scene s, LoadSceneMode m) { All.Clear(); Pieces = Broken = 0; Build(); }

    /// <summary>The minimum speed at which a vehicle of this kind breaks the wall.</summary>
    public static float BreakSpeed(bool armour, bool military) => armour ? 2.5f : military ? 4.5f : 7f;

    static void Build()
    {
        var t0 = Time.realtimeSinceStartup;
        Material capMat = null; var capRenderers = new List<MeshRenderer>();
        foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (mr.sharedMaterial && mr.sharedMaterial.name.StartsWith("Detail_FenceCap")) { capMat = mr.sharedMaterial; capRenderers.Add(mr); }
        int tiles = 0;
        foreach (var mc in FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
        {
            if (!mc.sharedMesh || !mc.name.StartsWith("Detail_FenceWhite")) continue;
            var src = mc.sharedMesh; if (!src.isReadable || src.vertexCount % 24 != 0) { Debug.LogWarning($"[lowwall] {mc.name}: not readable or not boxes"); continue; }
            var mr = mc.GetComponent<MeshRenderer>();
            var go = new GameObject("LowWall " + mc.name); go.layer = mc.gameObject.layer;
            go.transform.SetPositionAndRotation(mc.transform.position, mc.transform.rotation); go.transform.localScale = mc.transform.lossyScale;
            var tile = new Tile { mesh = Instantiate(src) }; tile.mesh.name = src.name + " (breakable)"; tile.mesh.MarkDynamic(); tile.tris = tile.mesh.triangles;
            go.AddComponent<MeshFilter>().sharedMesh = tile.mesh;
            var r = go.AddComponent<MeshRenderer>(); if (mr) { r.sharedMaterial = mr.sharedMaterial; r.shadowCastingMode = mr.shadowCastingMode; r.receiveShadows = mr.receiveShadows; }
            var v = src.vertices; var n = src.normals; int boxes = v.Length / 24;
            var capParts = new List<CombineInstance>(); var capOf = new Dictionary<int, int>();
            var cube = CubeMesh();
            for (int b = 0; b < boxes; b++)
            {
                // the box: its centre, its three axes from its faces' normals, its half sizes along them (in world space)
                Vector3 c = Vector3.zero; for (int k = 0; k < 24; k++) c += v[b * 24 + k]; c /= 24f;
                var axes = new List<Vector3>();
                for (int k = 0; k < 24 && axes.Count < 3; k++)
                {
                    var a = n.Length > 0 ? n[b * 24 + k] : Vector3.up; bool known = false;
                    foreach (var x in axes) if (Mathf.Abs(Vector3.Dot(x, a)) > 0.9f) known = true;
                    if (!known && a.sqrMagnitude > 0.5f) axes.Add(a.normalized);
                }
                if (axes.Count < 3) continue;
                var wc = go.transform.TransformPoint(c);
                var wa = axes.ConvertAll(a => go.transform.TransformDirection(a).normalized);
                var ext = new float[3];
                for (int i = 0; i < 3; i++) for (int k = 0; k < 24; k++) ext[i] = Mathf.Max(ext[i], Mathf.Abs(Vector3.Dot(go.transform.TransformPoint(v[b * 24 + k]) - wc, wa[i])));
                int up = 0; for (int i = 1; i < 3; i++) if (Mathf.Abs(wa[i].y) > Mathf.Abs(wa[up].y)) up = i;
                int fw = -1; for (int i = 0; i < 3; i++) if (i != up && (fw < 0 || ext[i] > ext[fw])) fw = i;
                int sd = 3 - up - fw;
                var upA = wa[up].y < 0 ? -wa[up] : wa[up]; var fwA = Vector3.ProjectOnPlane(wa[fw], upA).normalized;
                var rot = Quaternion.LookRotation(fwA, upA);
                var size = new Vector3(ext[sd] * 2f, ext[up] * 2f, ext[fw] * 2f);
                bool pillar = size.y > 1.2f;
                var pg = new GameObject(pillar ? "LowWall pillar" : "LowWall panel"); pg.layer = go.layer;
                pg.transform.SetParent(go.transform, true); pg.transform.SetPositionAndRotation(wc, rot);
                var bc = pg.AddComponent<BoxCollider>(); bc.size = new Vector3(size.x / Mathf.Max(1e-4f, pg.transform.lossyScale.x), size.y / Mathf.Max(1e-4f, pg.transform.lossyScale.y), size.z / Mathf.Max(1e-4f, pg.transform.lossyScale.z));
                var piece = pg.AddComponent<LowWallPiece>(); piece.wall = tile; piece.box = b; piece.pillar = pillar; piece.size = size; piece.Colour = r.sharedMaterial && r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : new Color(0.9f, 0.88f, 0.84f);
                All.Add(piece); Pieces++;
                if (pillar && capMat)
                {
                    piece.cap = capParts.Count;
                    var capAt = go.transform.InverseTransformPoint(wc + upA * (size.y * 0.5f + 0.05f));
                    capParts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(capAt, Quaternion.Inverse(go.transform.rotation) * rot, new Vector3(0.38f, 0.1f, 0.38f)) });
                }
            }
            if (capParts.Count > 0)
            {
                var cg = new GameObject("LowWall caps"); cg.layer = go.layer; cg.transform.SetParent(go.transform, false);
                tile.caps = new Mesh { name = "LowWall caps" }; tile.caps.CombineMeshes(capParts.ToArray(), true, true); tile.caps.MarkDynamic(); tile.capTris = tile.caps.triangles;
                cg.AddComponent<MeshFilter>().sharedMesh = tile.caps; cg.AddComponent<MeshRenderer>().sharedMaterial = capMat;
            }
            // the baked wall off: drawn and solid only in its pieces now
            mc.enabled = false; if (mr) mr.enabled = false;
            tiles++;
        }
        if (tiles > 0) foreach (var cr in capRenderers) cr.enabled = false;
        Report = tiles > 0 ? $"{Pieces} pieces ({All.FindAll(p => p.pillar).Count} pillars) in {tiles} tiles, built in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms" : "no low wall in this scene";
        Debug.Log("[lowwall] " + Report);
    }

    static Mesh cubeMesh;
    static Mesh CubeMesh() { if (!cubeMesh) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); cubeMesh = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g); } return cubeMesh; }

    public static LowWallPiece Piece(Collider c) => c ? c.GetComponent<LowWallPiece>() : null;

    /// <summary>A piece knocked down by something at 'speed' going 'fwd': gone, its pieces thrown on ahead.</summary>
    public static void Break(LowWallPiece p, Vector3 fwd, float speed, string by)
    {
        if (!p || p.Down) return;
        p.Down = true; Broken++;
        var t = p.wall;
        t.gone.Add(p.box); Rewrite(t.mesh, t.tris, t.gone, 36);
        if (p.cap >= 0 && t.caps) { t.capsGone.Add(p.cap); Rewrite(t.caps, t.capTris, t.capsGone, 36); }
        var col = p.GetComponent<Collider>(); if (col) col.enabled = false;
        var at = p.transform.position; var s = p.size;
        Report = $"{by} broke a {(p.pillar ? "pillar" : "panel")} at {speed:F1} m/s ({Broken} of {Pieces} down)";
        Debug.Log("[lowwall] " + Report);
        if (!dustMat) dustMat = Rp.Lit("low wall lumps", p.Colour * 0.92f, 0f, 0.08f);
        var rnd = new System.Random(Broken * 7919 + (int)(at.x * 13f));
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        int lumps = Debris > 50 ? 3 : p.pillar ? 7 : 9;
        for (int i = 0; i < lumps; i++)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "low wall lump"; g.layer = 2;
            g.transform.position = at + p.transform.rotation * new Vector3(R(-0.5f, 0.5f) * s.x, R(-0.45f, 0.45f) * s.y, R(-0.5f, 0.5f) * s.z);
            g.transform.rotation = Quaternion.Euler(R(0, 360), R(0, 360), R(0, 360));
            g.transform.localScale = new Vector3(R(0.12f, 0.32f), R(0.08f, 0.22f), R(0.12f, 0.4f));
            g.GetComponent<Renderer>().sharedMaterial = dustMat;
            var rb = g.AddComponent<Rigidbody>(); rb.mass = 8f;
            rb.linearVelocity = fwd * speed * R(0.4f, 0.95f) + Vector3.up * R(0.6f, 2.4f) + Vector3.Cross(Vector3.up, fwd) * R(-1.4f, 1.4f);
            rb.angularVelocity = new Vector3(R(-7, 7), R(-7, 7), R(-7, 7));
            Debris++; g.AddComponent<LowWallLump>(); Destroy(g, R(10f, 13f));
        }
        CombatFx.Impact(Surface.Concrete, at + Vector3.up * 0.2f, Vector3.up, fwd, true, true);
        CombatAudio.Impact(Surface.Concrete, at, true);
        SeatedCrew.Thud(at, 1.2f);
    }

    static void Rewrite(Mesh m, int[] all, HashSet<int> gone, int per)
    {
        var t = (int[])all.Clone();
        foreach (var b in gone) { int s = b * per; if (s + per > t.Length) continue; int keep = t[s]; for (int k = 0; k < per; k++) t[s + k] = keep; }
        m.SetTriangles(t, 0, false);
    }

    /// <summary>
    /// A straight run from 'from' to 'to' for a vehicle 'halfWidth' wide that only the low wall stands across: the
    /// ground level enough the whole way (no kerb or drop over 0.35 m between steps, 0.6 m in all), and nothing in the
    /// way but pieces of the wall (and men, who keep apart by their own steering). How many pieces it would meet.
    /// </summary>
    public static int Crossing(Vector3 from, Vector3 to, float halfWidth, Transform self) => Crossing(from, to, halfWidth, self, out _);
    public static int Crossing(Vector3 from, Vector3 to, float halfWidth, Transform self, out float first)
    {
        first = float.MaxValue;
        var d = to - from; d.y = 0; float len = d.magnitude; if (len < 2f) return 0; d /= len;
        var rot = Quaternion.LookRotation(d);
        var c0 = from + Vector3.up * 1.05f;
        var hits = Physics.BoxCastAll(c0, new Vector3(halfWidth, 0.8f, 0.3f), d, rot, len, ~(1 << 2), QueryTriggerInteraction.Ignore);
        int wall = 0;
        foreach (var h in hits)
        {
            if ((self && h.collider.transform.IsChildOf(self)) || NoClip.IsMan(h.collider) || h.collider.attachedRigidbody) continue;
            var p = Piece(h.collider); if (p && !p.Down) { wall++; first = Mathf.Min(first, h.distance); continue; }
            return 0;          // something else stands across it
        }
        if (wall == 0) return 0;
        float y0 = Ground(from, self), prev = y0;
        for (float s = 1f; s <= len; s += 1f)
        {
            float y = Ground(from + d * s, self);
            if (float.IsNaN(y) || Mathf.Abs(y - prev) > 0.35f || Mathf.Abs(y - y0) > 0.6f) return 0;
            prev = y;
        }
        return wall;
    }

    static readonly RaycastHit[] down = new RaycastHit[8];
    /// <summary>The ground under 'p': not the wall, not a man, nothing loose.</summary>
    public static float Ground(Vector3 p, Transform self)
    {
        int n = Physics.RaycastNonAlloc(p + Vector3.up * 2.5f, Vector3.down, down, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        float best = float.NaN;
        for (int i = 0; i < n; i++)
        {
            var c = down[i].collider;
            if ((self && c.transform.IsChildOf(self)) || c.attachedRigidbody || NoClip.IsMan(c) || Piece(c)) continue;
            if (float.IsNaN(best) || down[i].point.y > best) best = down[i].point.y;
        }
        return best;
    }
}

public class LowWallPiece : MonoBehaviour
{
    internal LowWall.Tile wall;
    internal int box, cap = -1; internal bool pillar; internal Vector3 size; internal Color Colour;
    public bool Down { get; internal set; }
    public bool Pillar => pillar;
}

class LowWallLump : MonoBehaviour { void OnDestroy() => LowWall.Debris--; }
