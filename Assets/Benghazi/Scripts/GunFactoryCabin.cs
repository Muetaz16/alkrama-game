using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The inside of a car, sculpted the way the guns are (GunSculpt.cs), for every car in the game: the technicals,
// the parked saloons and SUVs, the user's saloon that comes as a car bomb, and all their burnt-out wrecks.
//   - the dashboard: one moulded piece in side profile with rounded edges, a hood over the two dials in front of
//     the driver, air vents, a glovebox lid, the centre console running back to the gear lever
//   - the steering wheel: a round rim (a tube swept round its centre, not a ring of blocks), three spokes, the horn
//     pad, the column and its shroud
//   - the seats: cushion and backrest in contoured side profile with side bolsters, a head restraint on two posts;
//     a bench behind
// Burnt out nothing soft is left: the seat frames (runners, the pan with its zigzag springs, the backrest hoop -
// some fallen right back), the bare steel core of the wheel rim with a piece of it gone, its spokes, the column, the
// dashboard's cross-beam with a scorched shred of the moulding hanging from it, and the engine in its bay.
// Cab frame: x right (seen from the driver's seat), y up from the road, z forward; metres.
public static partial class GunFactory
{
    internal struct Cab
    {
        public float half;        // half the width inside
        public float floor;       // top of the floor
        public float belt;        // top of the dashboard, the window line
        public float dashZ;       // the foot of the windscreen: the front of the cabin
        public float seatZ;       // the middle of the front cushions
        public float rearZ;       // the middle of the rear bench (NaN: no bench)
        public float seatH;       // the cushion's top above the floor
        public float seatW;       // a front seat's width
        public float seatX;       // the front seats' centres at -seatX and +seatX
        public Vector3 wheelC;    // the middle of the steering wheel rim
        public float wheelTilt;   // the rim's tilt from upright (degrees, its top toward the windscreen)
        public float engineZ;     // the middle of the engine (NaN: none to show)
        public int seed;
    }

    static readonly Dictionary<string, Mesh> cabMesh = new Dictionary<string, Mesh>();
    static Material cCloth, cDash, cSteel, cChar, cCharMetal, cAsh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCabin() { cabMesh.Clear(); cCloth = cDash = cSteel = cChar = cCharMetal = cAsh = null; }

    internal static void CabMaterials()
    {
        if (cCloth) return;
        TechMaterials();
        cCloth = TechPbr("CabCloth", Tile(new Color(0.20f, 0.18f, 0.16f), 0.3f, 0.16f, 0f, 921, 256, 3.5f), 1.0f);
        cDash = TechPbr("CabDash", Tile(new Color(0.075f, 0.075f, 0.072f), 0.25f, 0.34f, 0f, 922, 256, 1.2f, 0.15f), 0.35f);
        cSteel = TechPbr("CabSteel", Tile(new Color(0.24f, 0.24f, 0.23f), 0.2f, 0.45f, 0.8f, 923, 256, 1.2f, 0.4f), 0.4f);
        cChar = TechPbr("CabChar", Burnt(924, false), 0.9f);
        cCharMetal = TechPbr("CabCharMetal", Burnt(925, true), 0.8f);
        cAsh = TechPbr("CabAsh", Tile(new Color(0.16f, 0.15f, 0.14f), 0.55f, 0.05f, 0f, 926, 256, 3f), 0.9f);
    }

    // what fire leaves of paint and steel: a dull black-brown char over all of it, a fine grey-white ash where it burnt
    // hottest, flaking at the edges of its patches, and rust only as a fine bloom through the char - small, dull, never
    // the big saturated blotches that read as camouflage; all of it rough and dead (bare steel keeps a little metal)
    internal static TexData Burnt(int seed, bool metal, int n = 512)
    {
        var rnd = new System.Random(seed);
        var a = Fbm(n, n, 9, 9, 4, 0.55f, 2.0f, rnd); var b = Fbm(n, n, 30, 30, 3, 0.55f, 2.2f, rnd); var m = Fbm(n, n, 64, 64, 3, 0.5f, 2.0f, rnd);
        var g = Fbm(n, n, 140, 140, 2, 0.5f, 1.3f, rnd);
        var pit = new float[n * n]; Dots(pit, n, n, 900, 1.3f, rnd);
        var d = new TexData { w = n, h = n, albedo = new Color32[n * n], ms = new Color32[n * n] }; var hgt = new float[n * n];
        for (int i = 0; i < n * n; i++)
        {
            float heat = a[i] * 0.65f + b[i] * 0.35f;
            float ash = SS(0.48f, 0.86f, heat) * (0.6f + 0.4f * m[i]);                                               // broad and soft, broken up fine - no blotches
            float rust = SS(0.60f, 0.78f, m[i] * 0.6f + b[i] * 0.4f) * (1f - ash * 0.8f) * (metal ? 0.6f : 0.3f);
            var soot = Color.Lerp(new Color(0.040f, 0.036f, 0.033f), new Color(0.10f, 0.085f, 0.072f), SS(0.3f, 0.7f, heat)) * (0.82f + 0.36f * g[i]);
            var rc = Color.Lerp(new Color(0.26f, 0.15f, 0.09f), new Color(0.17f, 0.10f, 0.065f), g[i]);
            var c = Color.Lerp(soot, rc, rust);
            c = Color.Lerp(c, new Color(0.30f, 0.29f, 0.28f) * (0.8f + 0.4f * g[i]), ash * 0.45f);
            d.albedo[i] = new Color32(B8(c.r * 255f), B8(c.g * 255f), B8(c.b * 255f), 255);
            float sm = 0.06f + 0.08f * g[i] * (1 - ash) + (metal ? 0.05f : 0f) * (1 - rust);
            d.ms[i] = new Color32(B8((metal ? 0.35f * (1 - rust) * (1 - ash) : 0.05f) * 255f), 0, 0, B8(sm * 255f));
            hgt[i] = rust * 0.45f + g[i] * 0.3f + m[i] * 0.15f - SS(0.5f, 0.85f, pit[i]) * 0.35f + ash * 0.15f;
        }
        d.normal = NormalMap(hgt, n, n, 3.2f);
        return d;
    }

    // a mesh sculpted once and kept, named by key (the plain, non-paint path of Cast)
    internal static Mesh SculptMesh(string key, System.Action<Sculpt> build, float tile = 0.6f, bool metalEdges = false)
    {
        if (cabMesh.TryGetValue(key, out var mesh) && mesh) return mesh;
        TechMaterials();
        var s = new Sculpt(); build(s);
        if (s.v.Count == 0) { s.Box(Vector3.zero, Vector3.one * 0.001f); }
        var idx = new int[s.v.Count]; for (int i = 0; i < idx.Length; i++) idx[i] = i;
        var plan = One(tile, tile, 2, metalEdges); plan.crease = tPlan.crease; plan.edgeMin = tPlan.edgeMin; plan.edgeWidth = tPlan.edgeWidth; plan.mats[0] = cDash ? cDash : tDash;
        var b = Rebuild(s.v.ToArray(), idx, plan);
        mesh = new Mesh { name = key };
        if (b.pos.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(b.pos); mesh.SetNormals(b.nrm); mesh.SetTangents(b.tan); mesh.SetUVs(0, b.uv);
        // every slot into one: the interior pieces carry one material each
        var all = new List<int>(); foreach (var sub in b.sub) all.AddRange(sub);
        mesh.SetTriangles(all, 0, false);
        mesh.RecalculateBounds(); mesh.UploadMeshData(false);
        cabMesh[key] = mesh; return mesh;
    }

    static Vector2 V2(float z, float y) => new Vector2(z, y);

    // a closed loop for Ring: a round tube of radius t at radius R from the axis
    static float[] Tube(float R, float t, int n = 12)
    {
        var p = new float[n * 2];
        for (int i = 0; i < n; i++) { float a = i / (float)n * Mathf.PI * 2; p[2 * i] = t * Mathf.Sin(a); p[2 * i + 1] = R - t * Mathf.Cos(a); }
        return p;
    }

    // a bent wire through points, as short round bars
    static void Wire(Sculpt s, IList<Vector3> pts, float r, int sides = 6)
    {
        for (int i = 0; i + 1 < pts.Count; i++) s.Home().Cyl(pts[i], pts[i + 1], r, 0f, sides);
    }

    // ------------------------------------------------------------------ the dashboard and the console
    internal static void CabDash(Sculpt s, Cab c, bool burnt)
    {
        float z = c.dashZ, b = c.belt, w = c.half * 2f - 0.05f;
        var rnd = new System.Random(c.seed);
        if (!burnt)
        {
            var prof = new[] { V2(z + 0.03f, c.floor + 0.16f), V2(z + 0.03f, b + 0.045f), V2(z - 0.14f, b + 0.07f), V2(z - 0.28f, b + 0.04f),
                               V2(z - 0.35f, b - 0.01f), V2(z - 0.34f, b - 0.12f), V2(z - 0.26f, b - 0.22f), V2(z - 0.17f, c.floor + 0.24f) };
            s.Home().Slab(Fillet(prof, 0.035f, 4), w, 0.03f, 3);
            // the hood over the dials, in front of the driver
            s.Home().At(new Vector3(c.wheelC.x, 0, 0)).Slab(Fillet(new[] { V2(z - 0.34f, b + 0.0f), V2(z - 0.36f, b + 0.09f), V2(z - 0.24f, b + 0.13f), V2(z - 0.12f, b + 0.085f), V2(z - 0.14f, b + 0.02f) }, 0.02f, 3), 0.42f, 0.02f, 3);
            foreach (float dx in new[] { -0.085f, 0.085f })      // the two dials' bezels and faces, set into the hood
            {
                var p = new Vector3(c.wheelC.x + dx, b + 0.05f, z - 0.335f); var dir = new Vector3(0, 0.25f, -1f).normalized;
                s.Home().Cyl(p - dir * 0.01f, p + dir * 0.012f, 0.052f, 0.006f, 22);
            }
            // air vents: four louvred openings across the face
            foreach (float vx in new[] { -c.half + 0.14f, -0.09f, 0.09f, c.half - 0.14f })
                for (int k = 0; k < 4; k++) s.Home().BoxAt(new Vector3(vx, b - 0.03f - k * 0.022f, z - 0.35f), new Vector3(-12f, 0, 0), new Vector3(0.14f, 0.006f, 0.03f), 0.002f);
            // the glovebox lid, standing a little proud on the passenger's side
            s.Home().BoxAt(new Vector3(c.seatX, b - 0.15f, z - 0.31f), new Vector3(-28f, 0, 0), new Vector3(0.36f, 0.14f, 0.02f), 0.008f);
            // the centre console from the dash down to the floor and back between the seats; the gear lever
            s.Home().Slab(Fillet(new[] { V2(z - 0.30f, b - 0.17f), V2(z - 0.24f, c.floor + 0.02f), V2(c.seatZ + 0.05f, c.floor + 0.02f), V2(c.seatZ + 0.05f, c.floor + 0.16f), V2(z - 0.42f, c.floor + 0.22f), V2(z - 0.36f, b - 0.17f) }, 0.04f, 3), 0.22f, 0.03f, 3);
            var gl = new Vector3(0, c.floor + 0.22f, Mathf.Lerp(c.seatZ, z, 0.32f));
            s.Home().Cyl(gl, gl + new Vector3(0, 0.17f, -0.05f), 0.009f, 0.002f, 10);
            s.Home().At(gl + new Vector3(0, 0.19f, -0.055f)); s.seg = 14; s.Rev(0, 0, -0.022f, 0f, -0.016f, 0.017f, 0f, 0.021f, 0.016f, 0.017f, 0.022f, 0f); s.Home(); s.seg = 28;
        }
        else
        {
            // the cross-beam the moulding hung on, and a scorched shred of it still hanging
            s.Home().Cyl(new Vector3(-c.half + 0.03f, b - 0.07f, z - 0.2f), new Vector3(c.half - 0.03f, b - 0.07f, z - 0.2f), 0.028f, 0.004f, 12);
            for (int k = -1; k <= 1; k += 2) s.Home().Box(new Vector3(k * (c.half - 0.04f), b - 0.07f, z - 0.12f), new Vector3(0.05f, 0.08f, 0.2f), 0.006f);
            s.Home().Cyl(new Vector3(0, b - 0.07f, z - 0.2f), new Vector3(0, c.floor + 0.02f, z - 0.32f), 0.018f, 0.003f, 8);          // the brace down to the tunnel
            var shred = new List<Vector2>();
            float zs = z - 0.24f; int n = 9;
            for (int i = 0; i <= n; i++) shred.Add(V2(zs + 0.02f * (float)rnd.NextDouble(), b - 0.07f - i / (float)n * 0.18f * (0.6f + 0.4f * (float)rnd.NextDouble())));
            for (int i = n; i >= 0; i--) shred.Add(V2(zs - 0.018f, b - 0.07f - i / (float)n * 0.16f));
            s.Home().At(new Vector3(-c.seatX * 0.9f, 0, 0), new Vector3(0, 0, 4f)).Slab(shred.ToArray(), 0.34f, 0.004f, 1);
            // the bare tunnel
            s.Home().Box(new Vector3(0, c.floor + 0.08f, (z + c.seatZ) * 0.5f), new Vector3(0.24f, 0.16f, z - c.seatZ + 0.3f), 0.05f);
        }
    }

    // ------------------------------------------------------------------ the steering wheel
    internal static void CabWheel(Sculpt s, Cab c, bool burnt)
    {
        var rot = Quaternion.Euler(c.wheelTilt, 0, 0); var fwd = rot * Vector3.forward;       // fwd: from the rim toward the dash
        const float R = 0.185f;
        if (!burnt)
        {
            s.Home().At(c.wheelC, new Vector3(c.wheelTilt, 0, 0)); s.seg = 48;
            s.Ring(0, 0, Tube(R, 0.0165f, 12));                                                 // the rim, wrapped
            s.seg = 24; s.Rev(0, 0, -0.035f, 0f, -0.034f, 0.05f, -0.02f, 0.068f, 0.03f, 0.06f, 0.045f, 0f);      // the horn pad
            s.Home(); s.seg = 28;
            foreach (float ang in new[] { 0f, 180f, 270f })
            {
                var dir = rot * new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad), 0);
                Bar(s, c.wheelC + fwd * 0.012f + dir * 0.055f, c.wheelC + dir * (R - 0.012f), ang == 270f ? 0.05f : 0.034f, 0.016f, 0.006f, fwd);
            }
            s.Home().Cyl(c.wheelC + fwd * 0.04f, c.wheelC + fwd * 0.32f, 0.028f, 0.004f, 14);                    // the column
            s.Home().BoxAt(c.wheelC + fwd * 0.13f + rot * new Vector3(0, -0.02f, 0), (rot).eulerAngles, new Vector3(0.11f, 0.11f, 0.15f), 0.03f);   // its shroud
            var stalk = c.wheelC + fwd * 0.10f;
            s.Home().Cyl(stalk + rot * new Vector3(0.05f, 0.01f, 0), stalk + rot * new Vector3(0.19f, 0.03f, -0.02f), 0.006f, 0.002f, 8);        // indicator stalk
        }
        else
        {
            // the steel core of the rim, a piece of it gone, the rest warped a little by the heat
            var rnd = new System.Random(c.seed + 5); int n = 40; float gap0 = (float)rnd.NextDouble() * 360f; var pts = new List<Vector3>();
            for (int i = 0; i <= n; i++)
            {
                float a = gap0 + 45f + i / (float)n * 290f; float warp = 0.012f * Mathf.Sin(a * 0.05f + c.seed);
                pts.Add(c.wheelC + rot * new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * R, Mathf.Sin(a * Mathf.Deg2Rad) * R, warp));
            }
            Wire(s, pts, 0.0065f, 8);
            foreach (float ang in new[] { 0f, 180f, 270f })
            {
                var dir = rot * new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad), 0);
                s.Home().Cyl(c.wheelC + fwd * 0.015f + dir * 0.03f, c.wheelC + dir * (R - 0.005f), 0.006f, 0.001f, 6);
            }
            s.Home().Cyl(c.wheelC - fwd * 0.01f, c.wheelC + fwd * 0.32f, 0.022f, 0.003f, 10);                    // the boss and the bare column
        }
    }

    // ------------------------------------------------------------------ the seats
    internal static void CabSeats(Sculpt s, Cab c, float lean = 14f)
    {
        float h = c.floor + c.seatH;
        foreach (float x0 in new[] { -c.seatX, c.seatX })
        {
            float w = c.seatW;
            s.Home().Box(new Vector3(x0, c.floor + (c.seatH - 0.11f) * 0.5f, c.seatZ), new Vector3(w - 0.08f, c.seatH - 0.11f, 0.42f), 0.02f);       // the base on its runners
            var cushion = Fillet(new[] { V2(0.27f, -0.11f), V2(0.285f, -0.02f), V2(0.24f, 0.02f), V2(0.05f, 0.0f), V2(-0.20f, -0.025f), V2(-0.25f, -0.11f) }, 0.04f, 4);
            s.Home().At(new Vector3(x0, h, c.seatZ)).Slab(cushion, w - 0.1f, 0.04f, 4);
            var bolster = Fillet(new[] { V2(0.24f, -0.10f), V2(0.25f, 0.0f), V2(0.18f, 0.05f), V2(-0.18f, 0.035f), V2(-0.25f, -0.02f), V2(-0.25f, -0.10f) }, 0.04f, 4);
            foreach (int sd in new[] { -1, 1 }) s.Home().At(new Vector3(x0 + sd * (w * 0.5f - 0.055f), h, c.seatZ)).Slab(bolster, 0.1f, 0.035f, 4);
            // the backrest, leant back about its foot
            var back = Fillet(new[] { V2(-0.07f, 0.0f), V2(0.05f, 0.0f), V2(0.075f, 0.17f), V2(0.045f, 0.40f), V2(0.05f, 0.56f), V2(0.01f, 0.62f), V2(-0.06f, 0.61f), V2(-0.08f, 0.3f) }, 0.035f, 4);
            var foot = new Vector3(x0, h - 0.06f, c.seatZ - 0.27f);
            s.Home().At(foot, new Vector3(-lean, 0, 0)).Slab(back, w - 0.1f, 0.045f, 4);
            var wing = Fillet(new[] { V2(-0.07f, 0.0f), V2(0.11f, 0.02f), V2(0.12f, 0.2f), V2(0.09f, 0.5f), V2(0.02f, 0.6f), V2(-0.07f, 0.58f) }, 0.04f, 4);
            foreach (int sd in new[] { -1, 1 }) s.Home().At(foot + new Vector3(sd * (w * 0.5f - 0.05f), 0, 0), new Vector3(-lean, 0, 0)).Slab(wing, 0.1f, 0.04f, 4);
            // the head restraint on its two posts
            var top = foot + Quaternion.Euler(-lean, 0, 0) * new Vector3(0, 0.62f, 0);
            foreach (float px in new[] { -0.06f, 0.06f }) s.Home().Cyl(top + new Vector3(px, -0.03f, -0.005f), top + Quaternion.Euler(-lean, 0, 0) * new Vector3(px, 0.08f, 0), 0.0065f, 0.001f, 8);
            s.Home().At(top + Quaternion.Euler(-lean, 0, 0) * new Vector3(0, 0.08f, -0.01f), new Vector3(-lean, 0, 0)).Slab(Fillet(new[] { V2(-0.05f, 0f), V2(0.06f, 0f), V2(0.065f, 0.15f), V2(-0.045f, 0.16f) }, 0.045f, 4), 0.27f, 0.04f, 4);
        }
        if (!float.IsNaN(c.rearZ))
        {
            float bw = c.half * 2f - 0.14f;
            s.Home().At(new Vector3(0, h - 0.02f, c.rearZ)).Slab(Fillet(new[] { V2(0.26f, -0.13f), V2(0.275f, -0.02f), V2(0.22f, 0.02f), V2(-0.22f, -0.02f), V2(-0.25f, -0.13f) }, 0.04f, 4), bw, 0.045f, 4);
            s.Home().At(new Vector3(0, h - 0.08f, c.rearZ - 0.27f), new Vector3(-lean - 6f, 0, 0)).Slab(Fillet(new[] { V2(-0.08f, 0f), V2(0.06f, 0f), V2(0.07f, 0.2f), V2(0.04f, 0.52f), V2(-0.07f, 0.54f) }, 0.04f, 4), bw, 0.045f, 4);
        }
    }

    // the frames of the seats when the fire has had them: runners, the pan and its zigzag springs, the backrest hoop
    internal static void CabFrames(Sculpt s, Cab c)
    {
        var rnd = new System.Random(c.seed + 11);
        float h = c.floor + c.seatH - 0.07f; const float r = 0.0085f, sr = 0.0026f;
        void Zig(Vector3 a, Vector3 b, Vector3 across, int n, float amp, float sag)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i <= n; i++) { float u = i / (float)n; pts.Add(Vector3.Lerp(a, b, u) + across * (i % 2 == 0 ? -amp : amp) + Vector3.down * sag * Mathf.Sin(u * Mathf.PI)); }
            Wire(s, pts, sr, 5);
        }
        int seatNo = 0;
        foreach (float x0 in new[] { -c.seatX, c.seatX })
        {
            float hw = c.seatW * 0.5f - 0.05f, z0 = c.seatZ - 0.24f, z1 = c.seatZ + 0.24f;
            foreach (float sx in new[] { -1f, 1f })
            {
                s.Home().Cyl(new Vector3(x0 + sx * (hw - 0.02f), c.floor + 0.015f, z0 - 0.06f), new Vector3(x0 + sx * (hw - 0.02f), c.floor + 0.015f, z1 + 0.04f), 0.012f, 0.002f, 6);   // runner
                s.Home().Cyl(new Vector3(x0 + sx * hw, c.floor + 0.02f, z0 + 0.03f), new Vector3(x0 + sx * hw, h, z0 + 0.03f), r, 0.001f, 6);
                s.Home().Cyl(new Vector3(x0 + sx * hw, c.floor + 0.02f, z1 - 0.03f), new Vector3(x0 + sx * hw, h, z1), r, 0.001f, 6);
            }
            // the pan: a hoop of bar, springs across it sagging
            var pan = new[] { new Vector3(x0 - hw, h, z0), new Vector3(x0 + hw, h, z0), new Vector3(x0 + hw, h, z1), new Vector3(x0 - hw, h, z1), new Vector3(x0 - hw, h, z0) };
            Wire(s, pan, r, 8);
            for (int k = 0; k < 5; k++) { float z = Mathf.Lerp(z0 + 0.05f, z1 - 0.05f, k / 4f); Zig(new Vector3(x0 - hw, h, z), new Vector3(x0 + hw, h, z), Vector3.forward, 10, 0.018f, 0.03f + 0.02f * (float)rnd.NextDouble()); }
            // the backrest hoop, leant back - one of them fallen most of the way
            float lean = seatNo == 0 ? 18f + 10f * (float)rnd.NextDouble() : 40f + 18f * (float)rnd.NextDouble(); seatNo++;
            var q = Quaternion.Euler(-lean, 0, 0); var foot = new Vector3(x0, h, z0 - 0.01f);
            Vector3 B(float x, float y) => foot + q * new Vector3(x, y, 0);
            Wire(s, new[] { B(-hw, 0), B(-hw, 0.52f), B(-hw + 0.05f, 0.58f), B(hw - 0.05f, 0.58f), B(hw, 0.52f), B(hw, 0) }, r, 8);
            for (int k = 0; k < 3; k++) { float y = 0.12f + k * 0.15f; Zig(B(-hw, y), B(hw, y), q * Vector3.up, 10, 0.02f, 0f); }
            foreach (float px in new[] { -0.06f, 0.06f }) s.Home().Cyl(B(px, 0.56f), B(px, 0.70f), 0.0055f, 0.001f, 6);
        }
        if (!float.IsNaN(c.rearZ))
        {
            float hw = c.half - 0.09f, z0 = c.rearZ - 0.24f, z1 = c.rearZ + 0.24f, hb = h - 0.03f;
            Wire(s, new[] { new Vector3(-hw, hb, z0), new Vector3(hw, hb, z0), new Vector3(hw, hb, z1), new Vector3(-hw, hb, z1), new Vector3(-hw, hb, z0) }, r, 8);
            for (int k = 0; k < 5; k++) { float z = Mathf.Lerp(z0 + 0.05f, z1 - 0.05f, k / 4f); Zig(new Vector3(-hw, hb, z), new Vector3(hw, hb, z), Vector3.forward, 18, 0.018f, 0.04f); }
            var q = Quaternion.Euler(-24f, 0, 0); var foot = new Vector3(0, hb, z0 - 0.02f);
            Wire(s, new[] { foot + q * new Vector3(-hw, 0, 0), foot + q * new Vector3(-hw, 0.5f, 0), foot + q * new Vector3(hw, 0.5f, 0), foot + q * new Vector3(hw, 0, 0) }, r, 8);
            for (int k = 0; k < 3; k++) { float y = 0.12f + k * 0.14f; Zig(foot + q * new Vector3(-hw, y, 0), foot + q * new Vector3(hw, y, 0), q * Vector3.up, 16, 0.02f, 0f); }
        }
    }

    // ------------------------------------------------------------------ the floor and what is under the bonnet of a burnt-out car
    internal static void CabShell(Sculpt s, Cab c, float tailZ)
    {
        s.Home().Box(new Vector3(0, c.floor - 0.01f, (c.dashZ + tailZ) * 0.5f), new Vector3(c.half * 2f, 0.02f, c.dashZ - tailZ), 0.006f);          // floor pan
        s.Home().Box(new Vector3(0, (c.floor + c.belt) * 0.5f, c.dashZ + 0.04f), new Vector3(c.half * 2f, c.belt - c.floor, 0.012f), 0.004f);       // bulkhead
        if (float.IsNaN(c.engineZ)) return;
        float e = c.engineZ, ey = c.floor + 0.12f;
        s.Home().Box(new Vector3(0, ey + 0.2f, e), new Vector3(0.5f, 0.4f, 0.58f), 0.05f);                 // the block
        s.Home().Box(new Vector3(0.04f, ey + 0.45f, e), new Vector3(0.36f, 0.1f, 0.56f), 0.03f);          // the head, its cover burnt off
        for (int k = 0; k < 4; k++) s.Home().Cyl(new Vector3(-0.25f, ey + 0.35f, e - 0.21f + k * 0.14f), new Vector3(-0.38f, ey + 0.15f, e - 0.18f + k * 0.12f), 0.022f, 0.003f, 8);   // manifold
        s.Home().Cyl(new Vector3(-0.38f, ey + 0.15f, e - 0.2f), new Vector3(-0.38f, ey - 0.05f, e - 0.45f), 0.03f, 0.004f, 8);
        s.Home().Box(new Vector3(0, ey + 0.25f, e + 0.48f), new Vector3(c.half * 1.6f, 0.42f, 0.04f), 0.01f);      // the radiator, its core gone to a frame
        s.Home().Box(new Vector3(c.half * 0.6f, ey + 0.3f, c.dashZ + 0.16f), new Vector3(0.22f, 0.04f, 0.16f), 0.008f);   // the battery tray
    }

    // the whole inside as four meshes: seats (or their frames), the dashboard and console, the wheel, the floor/bay
    internal sealed class CabMeshes { public Mesh seats, dash, wheel, shell; }
    internal static CabMeshes CabParts(string key, Cab c, bool burnt, float tailZ, bool shell)
    {
        CabMaterials();
        return new CabMeshes
        {
            seats = SculptMesh(key + (burnt ? "/frames" : "/seats"), s => { if (burnt) CabFrames(s, c); else CabSeats(s, c); }, 0.5f),
            dash = SculptMesh(key + (burnt ? "/beam" : "/dash"), s => CabDash(s, c, burnt), 0.6f),
            wheel = SculptMesh(key + (burnt ? "/core" : "/wheel"), s => CabWheel(s, c, burnt), 0.4f),
            shell = shell ? SculptMesh(key + (burnt ? "/bay" : "/floor"), s => CabShell(s, c, tailZ), 0.8f) : null,
        };
    }
    internal static Material CabSeatMat(bool burnt) { CabMaterials(); return burnt ? cCharMetal : cCloth; }
    internal static Material CabDashMat(bool burnt) { CabMaterials(); return burnt ? cChar : cDash; }
    internal static Material CabWheelMat(bool burnt) { CabMaterials(); return burnt ? cCharMetal : cDash; }
    internal static Material CabShellMat(bool burnt) { CabMaterials(); return burnt ? cChar : cAsh; }
    internal static Material CharMat() { CabMaterials(); return cChar; }
    internal static Material CharMetalMat() { CabMaterials(); return cCharMetal; }

    internal static MeshRenderer CabPiece(Transform parent, string name, Mesh mesh, Material mat, bool collider = false, bool shadows = false)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        if (collider) g.AddComponent<MeshCollider>().sharedMesh = mesh;
        return r;
    }
}
