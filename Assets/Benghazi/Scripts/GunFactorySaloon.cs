using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// The old two-door saloon the user gave for the car bomb (Resources/Cars/Saloon.bytes, made in Blender from their
// FBX by tools in the session: the maker's badges and the number plates' lettering taken off, the heaviest parts
// thinned, the body, seats, steering wheel, each window and each wheel with its tyre split apart). It is read here
// into meshes (Unity axes, +Z the nose, the road at y = 0) and dressed:
//   clean / shot up   the city's paints under the dust of the coast road (the same PBR sheet as the technicals,
//                     mapped by height above the road), chrome, rubber, lamps, tinted glass you can see the seats through
//   burnt out         black and rust, the glass, tyres and everything soft gone: the seat frames and the bare wheel
//                     rim of GunFactoryCabin, the panels dented by the heat, sitting low on its rims
//   overturned        the same wreck on its roof, the roof crushed down onto the pillars
// The car bomb is this car, clean, driven at you; what is left of it after it goes off is the burnt one.
public static partial class GunFactory
{
    sealed class SalPart { public string name, parent; public Vector3 at; public Mesh mesh; public string[] mats; }
    static List<SalPart> salParts; static bool salTried;
    static readonly Dictionary<string, Mesh> salVariant = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, Material> salMat = new Dictionary<string, Material>();
    static readonly Dictionary<int, Material[]> salPaint = new Dictionary<int, Material[]>();
    static Material salBurntPaint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSaloon() { salParts = null; salTried = false; salVariant.Clear(); salMat.Clear(); salPaint.Clear(); salBurntPaint = null; salGeo = null; sealCache.Clear(); sealMat = null; SealsMade = SealLoops = 0; BadgeTris = 0; }

    public enum SaloonState { Clean, Shot, Burnt, Overturned, Crashed }
    public static bool SaloonReady { get { LoadSaloon(); return salParts != null && salParts.Count > 0; } }

    // the inside of this car in its own measure (Unity axes; from the model)
    static Cab SaloonCab(int seed) => new Cab
    {
        half = 0.66f, floor = 0.30f, belt = 0.86f, dashZ = 0.95f, seatZ = 0.10f, rearZ = -0.68f, seatH = 0.25f, seatW = 0.50f, seatX = 0.33f,
        wheelC = new Vector3(-0.34f, 0.83f, 0.56f), wheelTilt = 28f, engineZ = float.NaN, seed = seed,
    };

    static void LoadSaloon()
    {
        if (salTried) return; salTried = true;
        var ta = Resources.Load<TextAsset>("Cars/Saloon");
        if (!ta) { Debug.LogWarning("[saloon] Resources/Cars/Saloon.bytes is missing"); return; }
        salParts = new List<SalPart>();
        using (var br = new BinaryReader(new MemoryStream(ta.bytes)))
        {
            if (new string(br.ReadChars(4)) != "SAL1") { Debug.LogWarning("[saloon] bad file"); salParts = null; return; }
            int nObj = br.ReadInt32();
            string Str() { int n = br.ReadInt32(); return System.Text.Encoding.UTF8.GetString(br.ReadBytes(n)); }
            for (int o = 0; o < nObj; o++)
            {
                var p = new SalPart { name = Str(), parent = Str() };
                p.at = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                int nv = br.ReadInt32();
                var pos = new Vector3[nv]; var nrm = new Vector3[nv];
                for (int i = 0; i < nv; i++) pos[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nv; i++) nrm[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nv; i++) { br.ReadSingle(); br.ReadSingle(); }               // the model's own UVs: not used, the box mapping below is
                int ns = br.ReadInt32(); var names = new string[ns]; var tris = new int[ns][];
                for (int k = 0; k < ns; k++) { names[k] = Str(); int ni = br.ReadInt32(); tris[k] = new int[ni]; for (int i = 0; i < ni; i++) tris[k][i] = br.ReadInt32(); }
                // a part's own pivot: its vertices are about it; the body's world offset is its "at"
                var origin = p.parent == "" ? p.at : Vector3.zero;
                if (p.name == "body") DropBadge(ref pos, ref nrm, names, tris);
                (p.mesh, p.mats) = BoxMapped(p.name, pos, nrm, names, tris, origin);
                salParts.Add(p);
            }
        }
        Debug.Log($"[saloon] read {salParts.Count} parts, {CountTris()} triangles");
    }
    // no maker's face on a car of the town (the owner: never a logo or a brand): the model's twin upright grilles in the
    // middle of the nose - their chrome surrounds and their slats - are taken out, and a plain grille goes into the body in
    // their place (a dark backing, five level slats flush with the grilles either side, a plain top bar), so it crumples,
    // burns and turns over with the rest of the nose
    public static int BadgeTris;
    static bool InBadge(Vector3 c) => Mathf.Abs(c.x) < 0.225f && c.z > 2.0f && c.y > 0.49f && c.y < 0.72f;
    static void DropBadge(ref Vector3[] pos, ref Vector3[] nrm, string[] names, int[][] tris)
    {
        int plastic = -1;
        for (int k = 0; k < names.Length; k++)
        {
            if (names[k] == "plastic") plastic = k;
            if (names[k] != "chrome" && names[k] != "plastic") continue;
            var keep = new List<int>(tris[k].Length);
            for (int i = 0; i + 2 < tris[k].Length; i += 3)
            {
                var c = (pos[tris[k][i]] + pos[tris[k][i + 1]] + pos[tris[k][i + 2]]) / 3f;
                if (InBadge(c)) { BadgeTris++; continue; }
                keep.Add(tris[k][i]); keep.Add(tris[k][i + 1]); keep.Add(tris[k][i + 2]);
            }
            tris[k] = keep.ToArray();
        }
        if (plastic < 0 || BadgeTris == 0) return;
        var s = new Sculpt();
        s.Box(new Vector3(0, 0.605f, 2.03f), new Vector3(0.46f, 0.21f, 0.012f), 0.002f);
        for (int i = 0; i < 5; i++) s.Box(new Vector3(0, 0.52f + i * 0.042f, 2.065f), new Vector3(0.45f, 0.012f, 0.05f), 0.003f);
        s.Box(new Vector3(0, 0.712f, 2.07f), new Vector3(0.46f, 0.014f, 0.04f), 0.004f);
        int b0 = pos.Length, add = s.v.Count;
        System.Array.Resize(ref pos, b0 + add); System.Array.Resize(ref nrm, b0 + add);
        var t = new List<int>(tris[plastic]);
        for (int i = 0; i + 2 < add; i += 3)
        {
            var n = Vector3.Cross(s.v[i + 1] - s.v[i], s.v[i + 2] - s.v[i]).normalized;
            for (int j = 0; j < 3; j++) { pos[b0 + i + j] = s.v[i + j]; nrm[b0 + i + j] = n; t.Add(b0 + i + j); }
        }
        tris[plastic] = t.ToArray();
    }

    static int CountTris() { int t = 0; foreach (var p in salParts) for (int k = 0; k < p.mesh.subMeshCount; k++) t += (int)p.mesh.GetIndexCount(k) / 3; return t; }

    // a vertex for every (corner, facing) - up, along x, along z - each with its texture coordinates laid out by that
    // plane, so the tiled PBR sets and the paint sheet (rows = height above the road) sit right on every panel.
    // The paint is split in two: its sides on the side sheet, what faces up on the top tile.
    static (Mesh, string[]) BoxMapped(string name, Vector3[] pos, Vector3[] nrm, string[] mats, int[][] tris, Vector3 origin)
    {
        var P = new List<Vector3>(pos.Length * 2); var N = new List<Vector3>(pos.Length * 2); var UV = new List<Vector2>(pos.Length * 2); var T = new List<Vector4>(pos.Length * 2);
        var key = new Dictionary<long, int>();
        var outMats = new List<string>(); var outTris = new List<List<int>>();
        int Slot(string m) { int i = outMats.IndexOf(m); if (i < 0) { outMats.Add(m); outTris.Add(new List<int>()); i = outMats.Count - 1; } return i; }
        for (int k = 0; k < mats.Length; k++)
        {
            bool paint = mats[k] == "paint"; float tile = paint ? 1f : 1.2f;
            var src = tris[k];
            for (int t = 0; t + 2 < src.Length; t += 3)
            {
                Vector3 a = pos[src[t]] + origin, b = pos[src[t + 1]] + origin, c = pos[src[t + 2]] + origin;
                var fn = Vector3.Cross(b - a, c - a); if (fn.sqrMagnitude < 1e-14f) fn = nrm[src[t]]; fn.Normalize();
                int cls = fn.y > 0.62f ? 0 : Mathf.Abs(fn.x) >= Mathf.Abs(fn.z) ? 1 : 2;
                int slot = Slot(paint && cls == 0 ? "paintTop" : mats[k]);
                for (int j = 0; j < 3; j++)
                {
                    int vi = src[t + j]; long kk = ((long)vi << 3) | (long)(cls + (paint ? 4 : 0));
                    if (!key.TryGetValue(kk, out int ni))
                    {
                        var p = pos[vi] + origin; var nn = nrm[vi].normalized;
                        Vector2 uv; Vector3 tu, tv;
                        if (paint)
                        {
                            if (cls == 0) { uv = new Vector2(p.z / 2f, p.x / 2f); tu = Vector3.forward; tv = Vector3.right; }
                            else if (cls == 1) { uv = new Vector2(p.z / 3f, p.y / 2f); tu = Vector3.forward; tv = Vector3.up; }
                            else { uv = new Vector2(p.x / 3f + 0.37f, p.y / 2f); tu = Vector3.right; tv = Vector3.up; }
                        }
                        else
                        {
                            if (cls == 0) { uv = new Vector2(p.z, p.x) / tile; tu = Vector3.forward; tv = Vector3.right; }
                            else if (cls == 1) { uv = new Vector2(p.z, p.y) / tile; tu = Vector3.forward; tv = Vector3.up; }
                            else { uv = new Vector2(p.x, p.y) / tile; tu = Vector3.right; tv = Vector3.up; }
                        }
                        var tg = tu - nn * Vector3.Dot(nn, tu); if (tg.sqrMagnitude < 1e-6f) tg = Vector3.Cross(nn, tv); tg.Normalize();
                        ni = P.Count; P.Add(pos[vi]); N.Add(nn); UV.Add(uv);
                        T.Add(new Vector4(tg.x, tg.y, tg.z, Vector3.Dot(Vector3.Cross(nn, tg), tv) >= 0 ? 1f : -1f));
                        key[kk] = ni;
                    }
                    outTris[slot].Add(ni);
                }
            }
        }
        var mesh = new Mesh { name = "saloon " + name, indexFormat = P.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTangents(T);
        mesh.subMeshCount = outTris.Count; for (int i = 0; i < outTris.Count; i++) mesh.SetTriangles(outTris[i], i, false);
        mesh.RecalculateBounds();
        return (mesh, outMats.ToArray());
    }

    // the heat and the fall: panels dented in and out; overturned, the roof driven down onto the pillars
    static Mesh SalDeform(SalPart p, bool crush, int seed)
    {
        string key = p.name + (crush ? "#crushed" : "#dented");
        if (salVariant.TryGetValue(key, out var m) && m) return m;
        m = Object.Instantiate(p.mesh); m.name = p.mesh.name + (crush ? " crushed" : " dented");
        var v = m.vertices; var n = m.normals; var rnd = new System.Random(seed);
        float ox = (float)rnd.NextDouble() * 50f, oz = (float)rnd.NextDouble() * 50f;
        var at = p.parent == "" ? p.at : Vector3.zero;
        for (int i = 0; i < v.Length; i++)
        {
            var w = v[i] + at;
            float dent = (Mathf.PerlinNoise(w.x * 2.1f + ox, w.z * 1.7f + oz) - 0.5f) * 0.035f + (Mathf.PerlinNoise(w.x * 6f + oz, w.y * 6f + w.z * 3f) - 0.5f) * 0.012f;
            if (w.y > 0.2f) v[i] += n[i] * dent;
            if (crush)
            {
                // driven well down (the car lies on its shoulders, a hand's breadth off the road, not on stilts), spread over
                // the whole height of the glass so the pillars fold and no skin passes through another
                float k = SS(0.86f, 1.40f, w.y);
                v[i].y -= 0.27f * k + 0.04f * k * Mathf.PerlinNoise(w.z * 1.3f + ox, w.x * 1.1f);
                v[i].x *= 1f - 0.07f * k;                         // the pillars bow outward a little and the roof sags between them
                v[i].z += 0.06f * k * Mathf.Sign(w.x);
            }
        }
        m.vertices = v; m.RecalculateBounds(); m.UploadMeshData(false);
        salVariant[key] = m; return m;
    }

    static Material SalTile(string name, System.Func<Material> make) { if (!salMat.TryGetValue(name, out var m) || !m) salMat[name] = m = make(); return m; }

    static Material[] SalPaint(int kind)
    {
        if (salPaint.TryGetValue(kind, out var pr)) return pr;
        pr = new[] { TechPbr("SaloonPaintSide" + kind, VehiclePaint(kind, true, 600 + kind), 0.45f), TechPbr("SaloonPaintTop" + kind, VehiclePaint(kind, false, 650 + kind), 0.45f) };
        salPaint[kind] = pr; return pr;
    }

    static Material SalMaterial(string slot, int kind, bool burnt)
    {
        TechMaterials(); CabMaterials();
        if (burnt)
        {
            if (slot == "paint" || slot == "paintTop")
                return salBurntPaint ? salBurntPaint : (salBurntPaint = TechPbr("SaloonBurnt", Burnt(940, true, 1024), 1.0f));
            if (slot == "chrome" || slot == "chrome_rough" || slot == "disc" || slot == "blackmetal") return CharMetalMat();
            return CharMat();
        }
        switch (slot)
        {
            case "paint": return SalPaint(kind)[0];
            case "paintTop": return SalPaint(kind)[1];
            case "chrome": return SalTile("chrome", () => TechPbr("SaloonChrome", Tile(new Color(0.78f, 0.78f, 0.76f), 0.28f, 0.86f, 1f, 951, 256, 0.8f, 0.5f), 0.3f));
            case "chrome_rough": return tRim;
            case "disc": return SalTile("disc", () => TechPbr("SaloonDisc", Tile(new Color(0.34f, 0.31f, 0.28f), 0.4f, 0.5f, 0.9f, 952, 256, 1.5f, 1f), 0.5f));
            case "tyre": return tRubber;
            case "blackmetal": return tUnder;
            case "lamp": return tLamp;
            case "redlamp": case "needle": return tTail;
            case "amberlamp": return tAmber;
            case "glass": return tGlass;
            case "leather": return SalTile("leather", () => TechPbr("SaloonTrim", Tile(new Color(0.12f, 0.11f, 0.10f), 0.3f, 0.3f, 0f, 953, 256, 2.5f), 0.7f));
            case "plate": return SalTile("plate", () => TechPbr("SaloonPlate", Tile(new Color(0.78f, 0.77f, 0.72f), 0.5f, 0.4f, 0.3f, 954, 256, 1.2f, 0.6f), 0.5f));
            default: return tTrim;                // rubber seals, plastic, trim
        }
    }

    /// <summary>One of the saloons, built under "parent" at its local origin; the root is returned (named for CarDamage:
    /// "saloon", "saloon shot", "saloon burnt wreck", "saloon burnt overturned").</summary>
    public static GameObject Saloon(Transform parent, SaloonState state, int paintKind, int seed)
    {
        LoadSaloon(); if (salParts == null) return null;
        bool burnt = state == SaloonState.Burnt || state == SaloonState.Overturned, over = state == SaloonState.Overturned, crashed = state == SaloonState.Crashed;
        var root = new GameObject(state == SaloonState.Overturned ? "saloon burnt overturned" : state == SaloonState.Burnt ? "saloon burnt wreck" : state == SaloonState.Shot ? "saloon shot" : crashed ? "saloon shot crashed" : "saloon");
        var geo = SalGeometry();
        // the wrecks of the owner's photographs: a crash leaves the nose crumpled, the bonnet sprung up off its catch and the
        // driver's door hanging open on its hinges; one burnt car in two was left the same way before the fire took it
        bool opened = crashed || (state == SaloonState.Burnt && seed % 2 == 0);
        root.transform.SetParent(parent, false);
        var near = new List<Renderer>(); var wheels = new Dictionary<string, Transform>(); Mesh bodyMesh = null;
        foreach (var p in salParts)
        {
            if (p.parent != "") continue;
            if (burnt && (p.name.StartsWith("Pane") || p.name == "seats" || p.name == "steer")) continue;     // no glass, nothing soft, the rim is the cabin's bare one
            var mesh = burnt && p.name == "body" ? SalDeform(p, over, seed) : p.mesh;
            if (opened && (p.name == "body" || (p.name.StartsWith("Pane") && SalInDoor(p.mesh.bounds.center, geo)))) mesh = SalOpened(p, mesh, geo, crashed, burnt);
            string goName = p.name == "body" ? "LOD0" : p.name == "seats" ? "Inside" : p.name;
            var g = new GameObject(goName); g.transform.SetParent(root.transform, false);
            g.transform.localPosition = p.parent == "" && p.name.StartsWith("wheel") ? p.at : Vector3.zero;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            var ms = new Material[p.mats.Length]; for (int i = 0; i < ms.Length; i++) ms[i] = SalMaterial(p.mats[i], paintKind, burnt); r.sharedMaterials = ms;
            bool glass = p.name.StartsWith("Pane");
            r.shadowCastingMode = glass || p.name == "seats" || p.name == "steer" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            if (glass || p.name == "seats") g.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (p.name == "body") bodyMesh = mesh;
            if (p.name.StartsWith("wheel")) wheels[p.name] = g.transform;
            near.Add(r);
        }
        // the tyres on their wheels (gone in the fire)
        if (!burnt)
            foreach (var p in salParts)
            {
                if (p.parent == "" || !wheels.TryGetValue(p.parent, out var w)) continue;
                var g = new GameObject(p.name); g.transform.SetParent(w, false); g.transform.localPosition = p.at;
                g.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                var r = g.AddComponent<MeshRenderer>(); var ms = new Material[p.mats.Length]; for (int i = 0; i < ms.Length; i++) ms[i] = SalMaterial(p.mats[i], paintKind, false); r.sharedMaterials = ms;
                near.Add(r);
            }
        if (burnt)
        {
            // what is left inside: the seat frames ("Inside": CarDamage takes rounds on it), the wheel's steel core
            var parts = CabParts("saloon cab " + (seed % 3), SaloonCab(seed % 3), true, -1.1f, false);
            near.Add(CabPiece(root.transform, "Inside", parts.seats, CabSeatMat(true), true));
            near.Add(CabPiece(root.transform, "Inside wheel", parts.wheel, CabWheelMat(true)));
            foreach (var w in wheels.Values) w.localPosition += new Vector3(-Mathf.Sign(w.localPosition.x) * 0.015f, 0.04f, 0f);   // on the rims, tucked in
        }
        // under the floor: what holds a car up and makes it go - seen whenever one lies on its roof or the camera is low
        near.Add(CabPiece(root.transform, "Underbody", SaloonUnder(burnt, geo), burnt ? CharMetalMat() : tUnder, false, true));
        // what a round meets: the bodywork (CarDamage holes it) - and a box for the feet
        var bc = new GameObject("Body collider"); bc.transform.SetParent(root.transform, false); bc.AddComponent<MeshCollider>().sharedMesh = bodyMesh;
        var box = root.AddComponent<BoxCollider>(); box.center = new Vector3(0, 0.66f, 0); box.size = new Vector3(1.9f, 1.25f, 4.3f);
        root.layer = 2;
        var lg = root.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(0.012f, near.ToArray()) }); lg.RecalculateBounds();
        if (burnt) root.transform.localPosition = new Vector3(0, -0.10f, 0);
        if (over)
        {
            float top = bodyMesh ? bodyMesh.bounds.max.y : 1.2f;
            var rnd = new System.Random(seed);
            root.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 4f - 2f, 0, 180f + (float)rnd.NextDouble() * 6f - 3f);
            root.transform.localPosition = new Vector3(0, top - 0.04f, 0);
        }
        return root;
    }

    // ------------------------------------------------------------------ its measure, from the model itself
    sealed class SalGeo { public float track, r, front, rear, floor, halfW, zMin, zMax, top; }
    static SalGeo salGeo;
    static SalGeo SalGeometry()
    {
        if (salGeo != null) return salGeo;
        var g = new SalGeo { track = 0.7f, r = 0.3f, front = 1.25f, rear = -1.3f, floor = 0.2f, halfW = 0.82f, zMin = -2.1f, zMax = 2.1f, top = 1.35f };
        float fz = -9, rz = 9, tx = 0, ry = 0; int n = 0;
        foreach (var p in salParts) if (p.parent == "" && p.name.StartsWith("wheel")) { fz = Mathf.Max(fz, p.at.z); rz = Mathf.Min(rz, p.at.z); tx += Mathf.Abs(p.at.x); ry += p.at.y; n++; }
        if (n > 0) { g.front = fz; g.rear = rz; g.track = tx / n; g.r = ry / n; }
        foreach (var p in salParts) if (p.name == "body")
        {
            var b = p.mesh.bounds; g.halfW = b.extents.x; g.zMin = b.min.z; g.zMax = b.max.z; g.top = b.max.y;
            // the floor: the lowest of the body between the wheels (the sills), not the bumpers or the mud flaps
            float low = 9; foreach (var v in p.mesh.vertices) if (v.z < g.front - 0.5f && v.z > g.rear + 0.5f && Mathf.Abs(v.x) < g.halfW - 0.05f) low = Mathf.Min(low, v.y);
            g.floor = low < 9 ? Mathf.Clamp(low, 0.12f, 0.4f) : 0.2f;
        }
        Debug.Log($"[saloon] wheels: front axle {g.front:F2}, rear {g.rear:F2}, track {g.track:F2}, radius {g.r:F2}; body {g.zMin:F2}..{g.zMax:F2}, half width {g.halfW:F2}, floor {g.floor:F2}, roof {g.top:F2}");
        return salGeo = g;
    }
    // the driver's door (on the left: Libya drives on the right) and the bonnet, from the axles
    static float DoorFront(SalGeo g) => g.front - 0.50f;
    static float DoorRear(SalGeo g) => g.front - 1.60f;
    static float HoodBack(SalGeo g) => g.front - 0.45f;
    static bool SalInDoor(Vector3 c, SalGeo g) => c.x < -g.halfW * 0.55f && c.z < DoorFront(g) + 0.02f && c.z > DoorRear(g) - 0.02f;

    /// <summary>The body (or a pane) with the crash's damage: the nose crumpled back, the bonnet torn up off its catch about
    /// its hinges, the driver's door swung open and sagging on its hinges. The moved panels are cut free of the body
    /// (their own vertices), so the openings are clean edges, not stretched skin.</summary>
    static Mesh SalOpened(SalPart p, Mesh src, SalGeo g, bool crash, bool burnt)
    {
        string key = src.name + "#opened" + (crash ? "c" : "") ;
        if (salVariant.TryGetValue(key, out var cached) && cached) return cached;
        var v = new List<Vector3>(src.vertices); var nr = new List<Vector3>(src.normals); var uv = new List<Vector2>(src.uv); var tg = new List<Vector4>(src.tangents);
        bool isBody = p.name == "body";
        float df = DoorFront(g), dr = DoorRear(g), hb = HoodBack(g), belt = 0.0f;
        // the bonnet's hinge line: its back edge, at the height of the skin there
        float hingeY = 0; int hn = 0;
        foreach (var x in src.vertices) if (Mathf.Abs(x.z - hb) < 0.06f && Mathf.Abs(x.x) < 0.3f && x.y > 0.6f) { hingeY = Mathf.Max(hingeY, x.y); hn++; }
        if (hn == 0) hingeY = 0.92f;
        belt = hingeY - 0.04f; float hoodLow = Mathf.Max(g.r * 2f + 0.08f, hingeY - 0.30f);
        // the crash: everything ahead of the front axle driven back and crumpled (the bonnet with it, before it springs up)

        Vector3 Crumple(Vector3 x, Vector3 n)
        {
            float d = x.z - (g.front + 0.12f); if (!crash || !isBody || d <= 0) return x;
            float k = Mathf.Clamp01(d / 0.9f);
            x.z = g.front + 0.12f + d * 0.58f;
            x.y += (Mathf.PerlinNoise(x.x * 4.1f, x.y * 3.3f) - 0.5f) * 0.07f * k - 0.03f * k;
            x.x *= 1f - 0.05f * k;
            return x + n * (Mathf.PerlinNoise(x.x * 7f + 3f, x.z * 6f) - 0.5f) * 0.05f * k;
        }
        var hood = Quaternion.AngleAxis(crash ? -38f : -52f, Vector3.right); var hoodPivot = new Vector3(0, hingeY, hb);
        var door = Quaternion.AngleAxis(crash ? 38f : 62f, Vector3.up) * Quaternion.AngleAxis(-7f, Vector3.right); var doorPivot = new Vector3(-g.halfW + 0.03f, 0, df);
        int Region(Vector3 c, Vector3 n)
        {
            if (!isBody) return 2;                                                           // a door pane goes with the door
            // the bonnet: the top skin ahead of its hinge, sloping down to the grille - above the wheel arches, inside the wing seams
            if (c.z > hb + 0.02f && c.y > hoodLow && Mathf.Abs(c.x) < g.halfW - 0.10f && n.y > 0.35f) return 1;
            if (c.x < -g.halfW + 0.16f && c.z < df && c.z > dr && c.y > g.floor + 0.08f && c.y < hingeY + 0.42f) return 2;
            return 0;
        }
        var sub = new List<int>[src.subMeshCount];
        var copy = new Dictionary<(int, int), int>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tri = src.GetTriangles(s); sub[s] = new List<int>(tri.Length);
            for (int i = 0; i < tri.Length; i += 3)
            {
                var c = (v[tri[i]] + v[tri[i + 1]] + v[tri[i + 2]]) / 3f;
                var fn = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]).normalized;
                int reg = Region(c, fn);
                for (int k = 0; k < 3; k++)
                {
                    int vi = tri[i + k];
                    if (reg == 0) { sub[s].Add(vi); continue; }
                    if (!copy.TryGetValue((vi, reg), out int ni))
                    {
                        ni = v.Count; var q = reg == 1 ? hood : door; var pv = reg == 1 ? hoodPivot : doorPivot;
                        var pos = pv + q * ((reg == 1 ? Crumple(src.vertices[vi], src.normals[vi]) : src.vertices[vi]) - pv);
                        if (reg == 1 && crash) pos.y += 0.05f * Mathf.Sin(Mathf.Clamp01((src.vertices[vi].z - hb) / 0.9f) * Mathf.PI);      // buckled up in the middle
                        v.Add(pos); nr.Add(q * src.normals[vi]); uv.Add(src.uv[vi]); var t4 = src.tangents[vi]; var tv = q * new Vector3(t4.x, t4.y, t4.z); tg.Add(new Vector4(tv.x, tv.y, tv.z, t4.w));
                        copy[(vi, reg)] = ni;
                    }
                    sub[s].Add(ni);
                }
            }
        }
        // the crash: everything ahead of the front axle driven back and crumpled
        if (crash && isBody) for (int i = 0; i < src.vertexCount; i++) v[i] = Crumple(v[i], nr[i]);     // the body's own skin (the moved panels were done above)
        var m = new Mesh { name = src.name + " opened", indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        m.SetVertices(v); m.SetNormals(nr); m.SetUVs(0, uv); m.SetTangents(tg);
        m.subMeshCount = sub.Length; for (int s = 0; s < sub.Length; s++) m.SetTriangles(sub[s], s, false);
        m.RecalculateBounds(); m.UploadMeshData(false);
        salVariant[key] = m; return m;
    }

    /// <summary>Under the floor of a rear-driven saloon of the eighties, in the car's own measure: the floor pan and its
    /// ribs, the sills, the engine's sump and the gearbox, the propeller shaft to the differential, the half shafts,
    /// the rear subframe, the semi-trailing arms, coil springs and dampers; in front the crossmember, the wishbones,
    /// the track rods and the struts in their springs; the exhaust with its middle box, over the axle to the silencer
    /// across the tail and the tail pipe; the fuel tank on its straps ahead of the axle; the spare wheel's well.</summary>
    static Mesh SaloonUnder(bool burnt, SalGeo g)
    {
        return SculptMesh("saloon underbody" + (burnt ? " burnt" : ""), s =>
        {
            float T = g.track, R = g.r, F = g.front, B = g.rear, y0 = g.floor, W = g.halfW;
            Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
            float pz0 = B - 0.95f, pz1 = F - 0.30f;
            s.Box(V(0, y0 + 0.035f, (pz0 + pz1) * 0.5f), V(W * 2f - 0.2f, 0.022f, pz1 - pz0), 0.006f);                                     // floor pan
            foreach (float x in new[] { -0.52f, -0.34f, 0.34f, 0.52f }) s.Box(V(x, y0 + 0.02f, (B + 0.45f + F - 0.7f) * 0.5f), V(0.045f, 0.014f, F - 0.7f - B - 0.45f), 0.004f);   // pressed ribs
            foreach (int sx in new[] { -1, 1 }) s.Box(V(sx * (W - 0.10f), y0 + 0.075f, (B + 0.42f + F - 0.52f) * 0.5f), V(0.11f, 0.13f, F - 0.52f - B - 0.42f), 0.018f);   // sills
            s.Box(V(0, y0 + 0.05f, (B + 0.55f + F - 0.45f) * 0.5f), V(0.30f, 0.05f, F - 0.45f - B - 0.55f), 0.02f);                       // the tunnel's lips
            // ---- in front: crossmember, sump, engine, bell housing, gearbox
            s.Box(V(0, R - 0.03f, F + 0.02f), V(T * 2f - 0.5f, 0.07f, 0.11f), 0.014f);
            s.Box(V(0, R + 0.03f, F + 0.13f), V(0.36f, 0.15f, 0.50f), 0.03f);
            s.Box(V(0.02f, R + 0.27f, F + 0.06f), V(0.50f, 0.34f, 0.64f), 0.04f);
            s.Cyl(V(0, R + 0.16f, F - 0.14f), V(0, R + 0.13f, F - 0.36f), 0.19f, 0.02f, 18);
            s.Cyl(V(0, R + 0.13f, F - 0.36f), V(0, R + 0.08f, F - 1.02f), 0.12f, 0.02f, 16);
            // ---- the drive to the back: propeller shaft and its centre bearing, differential, half shafts
            s.Cyl(V(0, R + 0.08f, F - 1.02f), V(0, R + 0.03f, B + 0.22f), 0.036f, 0.004f, 12);
            s.Box(V(0, R + 0.06f, (F - 1.02f + B + 0.22f) * 0.5f), V(0.12f, 0.08f, 0.08f), 0.015f);
            s.Box(V(0, R + 0.01f, B + 0.05f), V(0.27f, 0.25f, 0.28f), 0.08f);
            s.Cyl(V(0, R + 0.01f, B - 0.09f), V(0, R + 0.01f, B - 0.13f), 0.115f, 0.01f, 18);
            foreach (int sx in new[] { -1, 1 })
            {
                s.Cyl(V(sx * 0.13f, R, B), V(sx * (T - 0.13f), R, B), 0.027f, 0.004f, 10);
                // the rear: semi-trailing arm from the subframe out to the hub, the coil spring on it, the damper behind
                var a0 = V(sx * 0.34f, R + 0.04f, B + 0.36f); var a1 = V(sx * (T - 0.15f), R, B);
                s.BoxAt((a0 + a1) * 0.5f, V(0, Mathf.Atan2(a1.x - a0.x, a1.z - a0.z) * Mathf.Rad2Deg, 0), V(0.09f, 0.07f, (a1 - a0).magnitude), 0.02f);
                for (int k = 0; k < 6; k++) s.At(V(sx * (T - 0.33f), R + 0.08f + k * 0.045f, B + 0.02f), V(-90f, 0, k * 40f)).Ring(0, 0, Tube(0.062f, 0.011f, 8));
                s.Home();
                s.Cyl(V(sx * (T - 0.20f), R - 0.03f, B - 0.13f), V(sx * (T - 0.25f), R + 0.40f, B - 0.17f), 0.022f, 0.003f, 10);
                // the front: the wishbone, the track rod, the strut in its spring
                var w0 = V(sx * 0.30f, R - 0.07f, F + 0.06f); var w1 = V(sx * (T - 0.13f), R - 0.08f, F);
                s.BoxAt((w0 + w1) * 0.5f, V(0, Mathf.Atan2(w1.x - w0.x, w1.z - w0.z) * Mathf.Rad2Deg, 0), V(0.07f, 0.05f, (w1 - w0).magnitude), 0.015f);
                s.Cyl(V(sx * 0.22f, R + 0.02f, F - 0.13f), V(sx * (T - 0.15f), R, F - 0.11f), 0.012f, 0.002f, 8);
                s.Cyl(V(sx * (T - 0.15f), R - 0.04f, F), V(sx * (T - 0.24f), R + 0.52f, F - 0.05f), 0.04f, 0.005f, 12);
                for (int k = 0; k < 5; k++) s.At(V(sx * (T - 0.20f), R + 0.24f + k * 0.05f, F - 0.03f), V(-90f, 0, k * 40f)).Ring(0, 0, Tube(0.075f, 0.010f, 8));
                s.Home();
                // the brake drums and discs, behind the wheels
                s.Cyl(V(sx * (T - 0.12f), R, B), V(sx * (T - 0.20f), R, B), 0.13f, 0.01f, 18);
                s.Cyl(V(sx * (T - 0.12f), R, F), V(sx * (T - 0.15f), R, F), 0.135f, 0.006f, 18);
            }
            s.Box(V(0, R + 0.11f, B + 0.30f), V(1.15f, 0.07f, 0.09f), 0.015f);                                                              // rear subframe
            // ---- the exhaust: down from the manifold, along under the floor on the right, the middle box, over the
            //      axle, the silencer across the tail, the tail pipe out under the bumper
            float ex = 0.24f, ey = y0 - 0.035f;
            s.Cyl(V(0.17f, R + 0.16f, F + 0.18f), V(ex, ey, F - 0.55f), 0.027f, 0.003f, 10);
            s.Cyl(V(ex, ey, F - 0.55f), V(ex, ey, F - 1.05f), 0.027f, 0.003f, 10);
            s.Cyl(V(ex, ey, F - 1.05f), V(ex, ey, F - 1.55f), 0.072f, 0.012f, 16);
            s.Cyl(V(ex, ey, F - 1.55f), V(ex, ey, B + 0.45f), 0.027f, 0.003f, 10);
            s.Cyl(V(ex, ey, B + 0.45f), V(ex + 0.06f, R + 0.13f, B + 0.05f), 0.027f, 0.003f, 10);
            s.Cyl(V(ex + 0.06f, R + 0.13f, B + 0.05f), V(ex + 0.08f, y0 + 0.02f, B - 0.36f), 0.027f, 0.003f, 10);
            s.Box(V(0.12f, y0 + 0.03f, B - 0.52f), V(0.62f, 0.16f, 0.29f), 0.07f);
            s.Cyl(V(0.40f, y0 + 0.03f, B - 0.58f), V(0.44f, y0 + 0.01f, g.zMin + 0.12f), 0.026f, 0.004f, 10);
            s.Box(V(ex, y0 + 0.012f, (F - 0.55f + B + 0.55f) * 0.5f), V(0.20f, 0.006f, F - 0.55f - B - 0.55f), 0.002f);                   // heat shield over it
            // ---- the fuel tank ahead of the axle, on its two straps; the spare wheel's well under the boot
            s.Box(V(-0.16f, y0 + 0.07f, B + 0.66f), V(0.82f, 0.17f, 0.42f), 0.05f);
            foreach (float dz in new[] { -0.12f, 0.12f }) s.Box(V(-0.16f, y0 - 0.018f, B + 0.66f + dz), V(0.86f, 0.008f, 0.035f), 0.002f);
            s.Cyl(V(0, y0 + 0.14f, B - 0.92f), V(0, y0 + 0.02f, B - 0.92f), 0.31f, 0.03f, 22);
            // the towing eyes and the jacking points
            s.Box(V(-0.35f, R - 0.02f, g.zMax - 0.25f), V(0.03f, 0.05f, 0.09f), 0.008f);
            foreach (int sx in new[] { -1, 1 }) foreach (float z in new[] { F - 0.62f, B + 0.48f }) s.Box(V(sx * (W - 0.12f), y0 - 0.01f, z), V(0.07f, 0.03f, 0.07f), 0.006f);
        }, 0.8f, true);
    }

    /// <summary>The saloon's wheels, to turn as it drives.</summary>
    public static Transform[] SaloonWheels(GameObject root)
    {
        var l = new List<Transform>(); foreach (Transform t in root.transform) if (t.name.StartsWith("wheel_")) l.Add(t); return l.ToArray();
    }

    // ------------------------------------------------------------------ the rubber round the glass
    // The city cars' panes were cut out of a shell whose windows were only painted on, a whole triangle at a time, so
    // the line where the glass meets the metal follows the triangles, not the window. A real pane sits in a black rubber
    // seal: here each pane gets one, laid along its own outline (the edges of the pane that no other glass shares),
    // smoothed, a band about 3 cm wide standing a few millimetres proud of glass and metal - one even, dark line all
    // round every window, over the ragged join. The seal stays when the glass is shot out, as a real one does.
    public static int SealsMade, SealLoops;
    static Material sealMat;
    static List<Renderer> SealPanes(Transform car)
    {
        var made = new List<Renderer>();
        if (!sealMat) sealMat = Rp.Lit("window seal rubber", new Color(0.035f, 0.035f, 0.036f), 0f, 0.42f);
        foreach (Transform pane in car)
        {
            if (!pane.name.StartsWith("Pane ") || !pane.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
            var seal = SealMesh(mf.sharedMesh, 0.030f / Mathf.Max(1e-4f, pane.lossyScale.x), 0.004f / Mathf.Max(1e-4f, pane.lossyScale.x));
            if (!seal) continue;
            var g = new GameObject("Seal " + pane.name.Substring(5)); g.transform.SetParent(car, false);
            g.transform.localPosition = pane.localPosition; g.transform.localRotation = pane.localRotation; g.transform.localScale = pane.localScale;
            g.AddComponent<MeshFilter>().sharedMesh = seal;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = sealMat; r.shadowCastingMode = ShadowCastingMode.Off;
            made.Add(r); SealsMade++;
        }
        return made;
    }
    static readonly Dictionary<Mesh, Mesh> sealCache = new Dictionary<Mesh, Mesh>();
    static Mesh SealMesh(Mesh pane, float width, float proud)
    {
        if (sealCache.TryGetValue(pane, out var cached)) return cached;
        var v = pane.vertices; var tri = pane.triangles;
        // weld by position: the pane's own seams are not its outline
        var id = new int[v.Length]; var keyOf = new Dictionary<Vector3Int, int>(); var pos = new List<Vector3>();
        float q = 1f / Mathf.Max(1e-6f, width * 0.02f);
        for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * q); if (!keyOf.TryGetValue(k, out int w)) { w = pos.Count; keyOf[k] = w; pos.Add(v[i]); } id[i] = w; }
        var nrm = new Vector3[pos.Count];
        var edges = new Dictionary<(int, int), int>();
        for (int t = 0; t + 2 < tri.Length; t += 3)
        {
            int a = id[tri[t]], b = id[tri[t + 1]], c = id[tri[t + 2]]; if (a == b || b == c || a == c) continue;
            var n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]); nrm[a] += n; nrm[b] += n; nrm[c] += n;
            foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) }) { var e = x < y ? (x, y) : (y, x); edges[e] = edges.TryGetValue(e, out int cnt) ? cnt + 1 : 1; }
        }
        var next = new Dictionary<int, List<int>>();
        foreach (var kv in edges) if (kv.Value == 1)
        {
            var (a, b) = kv.Key;
            if (!next.TryGetValue(a, out var la)) next[a] = la = new List<int>(); la.Add(b);
            if (!next.TryGetValue(b, out var lb)) next[b] = lb = new List<int>(); lb.Add(a);
        }
        var P = new List<Vector3>(); var N = new List<Vector3>(); var T = new List<int>();
        var used = new HashSet<int>();
        foreach (var start in next.Keys)
        {
            if (used.Contains(start)) continue;
            // walk the outline round
            var loop = new List<int> { start }; used.Add(start); int prev = -1, cur = start;
            for (int guard = 0; guard < 4000; guard++)
            {
                int nx = -1; foreach (var c in next[cur]) if (c != prev && !used.Contains(c)) { nx = c; break; }
                if (nx < 0) break; loop.Add(nx); used.Add(nx); prev = cur; cur = nx;
            }
            if (loop.Count < 4) continue;
            bool closed = next[cur].Contains(start);
            // smooth it: the steps of the cut triangles out, the window's own curve kept
            var lp = loop.Select(i => pos[i]).ToList(); var ln = loop.Select(i => nrm[i].normalized).ToList();
            for (int it = 0; it < 4; it++)
            {
                var sm = new List<Vector3>(lp);
                for (int i = 0; i < lp.Count; i++)
                {
                    if (!closed && (i == 0 || i == lp.Count - 1)) continue;
                    var a = lp[(i - 1 + lp.Count) % lp.Count]; var c = lp[(i + 1) % lp.Count];
                    sm[i] = Vector3.Lerp(lp[i], (a + c) * 0.5f, 0.6f);
                }
                lp = sm;
            }
            SealLoops++;
            int baseI = P.Count, n = lp.Count;
            for (int i = 0; i < n; i++)
            {
                var a = lp[closed ? (i - 1 + n) % n : Mathf.Max(0, i - 1)]; var c = lp[closed ? (i + 1) % n : Mathf.Min(n - 1, i + 1)];
                var tan = (c - a).normalized; var nn = ln[i]; if (nn.sqrMagnitude < 1e-6f) nn = Vector3.up;
                var side = Vector3.Cross(nn, tan).normalized * (width * 0.5f);
                var lift = nn * proud;
                // a low rounded bead: the outer edge, the crown, the inner edge (front face and back face)
                P.Add(lp[i] - side + lift * 0.2f); P.Add(lp[i] + lift * 1.6f); P.Add(lp[i] + side + lift * 0.2f);
                N.Add((nn - side.normalized * 0.6f).normalized); N.Add(nn); N.Add((nn + side.normalized * 0.6f).normalized);
            }
            int segs = closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                int a = baseI + i * 3, b = baseI + ((i + 1) % n) * 3;
                for (int k = 0; k < 2; k++)
                {
                    // both faces, so it reads from inside the car as well
                    T.Add(a + k); T.Add(b + k); T.Add(b + k + 1); T.Add(a + k); T.Add(b + k + 1); T.Add(a + k + 1);
                    T.Add(a + k); T.Add(b + k + 1); T.Add(b + k); T.Add(a + k); T.Add(a + k + 1); T.Add(b + k + 1);
                }
            }
        }
        Mesh m = null;
        if (T.Count > 0)
        {
            m = new Mesh { name = pane.name + " seal", indexFormat = P.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(P); m.SetNormals(N); m.SetTriangles(T, 0); m.RecalculateBounds();
        }
        sealCache[pane] = m; return m;
    }

    // ------------------------------------------------------------------ the city's other parked cars
    // The sedans and SUVs (Editor/RealCars) were given an inside of plain blocks. Here, as the scene starts, each one
    // gets the sculpted cabin instead, sized to its shell: the dashboard, the round wheel, contoured seats and the
    // bench - or, burnt out, the seat frames, the bare rim, the beam and the engine in its bay.
    sealed class CarShape { public bool frontPlus; public float wallN, backN; }
    static readonly Dictionary<string, CarShape> shapes = new Dictionary<string, CarShape>();

    public static int RefitInteriors(Transform holder)
    {
        shapes.Clear(); int done = 0;
        // first the measure of each model, from an intact one: which end is the nose, where the cabin runs
        foreach (Transform car in holder)
        {
            if (!car.gameObject.activeSelf) continue;
            string model = car.name.Split(' ')[0]; if (model == "saloon" || shapes.ContainsKey(model) || car.name.Contains("burnt")) continue;
            var lod0 = car.Find("LOD0"); var inside = car.Find("Inside");
            if (!lod0 || !inside || !lod0.TryGetComponent<MeshFilter>(out var lf) || !inside.TryGetComponent<MeshFilter>(out var inf) || !lf.sharedMesh || !inf.sharedMesh || !inf.sharedMesh.isReadable) continue;
            var b = lf.sharedMesh.bounds; var ib = inf.sharedMesh.bounds; var iv = inf.sharedMesh.vertices;
            float cz = 0; foreach (var v in iv) cz += v.z; cz /= Mathf.Max(1, iv.Length);
            bool front = cz > ib.center.z;                 // the dashboard, the wheel and the console make the front end heavier
            float N(float z) => front ? (z - b.min.z) / b.size.z : (b.max.z - z) / b.size.z;
            shapes[model] = new CarShape { frontPlus = front, wallN = N(front ? ib.max.z : ib.min.z), backN = N(front ? ib.min.z : ib.max.z) };
        }
        foreach (Transform car in holder)
        {
            if (!car.gameObject.activeSelf || !CityCars.InPlay(car.position)) continue;      // past the smoke no one looks inside
            string model = car.name.Split(' ')[0]; if (!shapes.TryGetValue(model, out var sh)) continue;
            var lod0 = car.Find("LOD0"); var inside = car.Find("Inside"); if (!lod0 || !inside) continue;
            var b = lod0.GetComponent<MeshFilter>().sharedMesh.bounds; float sc = car.localScale.x; bool burnt = car.name.Contains("burnt");
            float L = b.size.z * sc, H = b.size.y * sc, HW = b.size.x * sc * 0.5f;
            float dashZ = sh.wallN * L, backZ = sh.backN * L;
            var cab = new Cab
            {
                half = 0.62f * HW, floor = 0.22f * H, belt = 0.6f * H, dashZ = dashZ - 0.03f,
                seatZ = dashZ - 0.95f, seatH = 0.37f * H - 0.22f * H, seatW = 0.45f * HW, seatX = 0.335f * HW,
                wheelC = new Vector3(-0.4f * HW, 0.62f * H, dashZ - 0.5f), wheelTilt = 28f,
                engineZ = burnt ? dashZ + 0.55f : float.NaN, seed = model.Length,
            };
            cab.rearZ = cab.seatZ - 0.82f > backZ + 0.28f ? cab.seatZ - 0.82f : float.NaN;
            var parts = CabParts($"{model} cab", cab, burnt, backZ + 0.02f, true);
            // the cabin's frame in the car's own: the tail end at z = 0, the road at y = 0, metres
            var frame = new GameObject("Cabin"); var ft = frame.transform; ft.SetParent(car, false);
            ft.localPosition = new Vector3(b.center.x, b.min.y, sh.frontPlus ? b.min.z : b.max.z);
            ft.localRotation = sh.frontPlus ? Quaternion.identity : Quaternion.Euler(0, 180f, 0); ft.localScale = Vector3.one / sc;
            // the old block-built inside goes; "Inside" (seats or their frames) keeps its name and takes the rounds
            inside.SetParent(ft, false); inside.localPosition = Vector3.zero; inside.localRotation = Quaternion.identity; inside.localScale = Vector3.one;
            inside.GetComponent<MeshFilter>().sharedMesh = parts.seats;
            if (inside.TryGetComponent<MeshCollider>(out var mc)) mc.sharedMesh = parts.seats;
            var ir = inside.GetComponent<MeshRenderer>(); ir.sharedMaterial = CabSeatMat(burnt); ir.shadowCastingMode = ShadowCastingMode.Off;
            var added = new List<Renderer> { CabPiece(ft, "Inside dash", parts.dash, CabDashMat(burnt)), CabPiece(ft, "Inside wheel", parts.wheel, CabWheelMat(burnt)), CabPiece(ft, "Inside floor", parts.shell, CabShellMat(burnt)) };
            inside.SetParent(car, true);                    // CarDamage looks for "Inside" right under the car
            if (!burnt) added.AddRange(SealPanes(car));
            if (car.TryGetComponent<LODGroup>(out var lg))
            {
                var lods = lg.GetLODs(); if (lods.Length > 0) { var rs = new List<Renderer>(lods[0].renderers); rs.AddRange(added); lods[0].renderers = rs.ToArray(); lg.SetLODs(lods); }
            }
            done++;
        }
        return done;
    }
}
