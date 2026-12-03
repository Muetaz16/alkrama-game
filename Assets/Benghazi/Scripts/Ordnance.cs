using System.Collections.Generic;
using UnityEngine;

// Heavy things, built here from their real measurements:
//   - the RPG-7 launcher and its PG-7V round (the player's, the enemy's, and the rocket in flight)
//   - the "technical": a pickup truck with a 14.5 mm KPV or a twin 23 mm ZU-23-2 in the bed and a gunner on the seat
//   - the player's fragmentation grenade
//   - one blast for all of the player's explosives, which hurts men, vehicles and - too close - himself
// No model of these exists under a free licence, so they are made of turned and extruded shapes.
public static class Shapes
{
    // a shape turned on a lathe about +Z. Profile points are (z, radius); going forward along z the surface faces
    // out, coming back it faces in - so one profile can run up the outside of a tube and back down its bore.
    public static Mesh Lathe(Vector2[] prof, int seg = 20)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i < prof.Length - 1; i++)
        {
            Vector2 a = prof[i], b = prof[i + 1];
            float dz = b.x - a.x, dr = b.y - a.y, len = Mathf.Sqrt(dz * dz + dr * dr); if (len < 1e-6f) continue;
            float nz = -dr / len, nr = dz / len; int b0 = v.Count;
            for (int s = 0; s <= seg; s++)
            {
                float ang = s * Mathf.PI * 2 / seg, c = Mathf.Cos(ang), si = Mathf.Sin(ang);
                v.Add(new Vector3(c * a.y, si * a.y, a.x)); n.Add(new Vector3(c * nr, si * nr, nz)); uv.Add(new Vector2((float)s / seg, a.x));
                v.Add(new Vector3(c * b.y, si * b.y, b.x)); n.Add(new Vector3(c * nr, si * nr, nz)); uv.Add(new Vector2((float)s / seg, b.x));
            }
            for (int s = 0; s < seg; s++) { int k = b0 + s * 2; t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k + 2); t.Add(k + 3); t.Add(k + 1); }
        }
        var m = new Mesh { name = "Lathe" }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
        return m;
    }

    // a convex outline in the (z, y) plane pushed out sideways to a width: car bodies
    public static Mesh Extrude(Vector2[] poly, float width, float uvScale = 0.45f)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); float hx = width * 0.5f;
        Vector2 c = Vector2.zero; foreach (var p in poly) c += p; c /= poly.Length;
        void Tri(Vector3 a, Vector3 b, Vector3 d, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, d - a), outward) < 0) { var x = b; b = d; d = x; }
            foreach (var p in new[] { a, b, d })
            {
                t.Add(v.Count); v.Add(p);
                uv.Add(Mathf.Abs(outward.x) > 0.5f ? new Vector2(p.z, p.y) * uvScale : Mathf.Abs(outward.y) > 0.5f ? new Vector2(p.x, p.z) * uvScale : new Vector2(p.x, p.y) * uvScale);
            }
        }
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; var mid = (a + b) * 0.5f - c; var edge = b - a;
            var nrm = new Vector2(edge.y, -edge.x); if (Vector2.Dot(nrm, mid) < 0) nrm = -nrm;
            var o = new Vector3(0, nrm.y, nrm.x).normalized;                       // poly is (z, y)
            Vector3 a0 = new(-hx, a.y, a.x), a1 = new(hx, a.y, a.x), b0 = new(-hx, b.y, b.x), b1 = new(hx, b.y, b.x);
            Tri(a0, a1, b1, o); Tri(a0, b1, b0, o);
        }
        for (int i = 1; i < poly.Length - 1; i++)
            foreach (float x in new[] { -hx, hx })
                Tri(new Vector3(x, poly[0].y, poly[0].x), new Vector3(x, poly[i].y, poly[i].x), new Vector3(x, poly[i + 1].y, poly[i + 1].x), new Vector3(Mathf.Sign(x), 0, 0));
        var m = new Mesh { name = "Extrude" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    public static Transform Part(string name, Transform parent, Mesh mesh, Material mat, Vector3 at = default, Vector3 euler = default)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = at; g.transform.localEulerAngles = euler;
        g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return g.transform;
    }

    public static Transform Prim(PrimitiveType type, string name, Transform parent, Material mat, Vector3 at, Vector3 size, Vector3 euler = default)
    {
        var g = GameObject.CreatePrimitive(type); g.name = name; var col = g.GetComponent<Collider>(); if (col) Object.Destroy(col);
        g.transform.SetParent(parent, false); g.transform.localPosition = at; g.transform.localEulerAngles = euler; g.transform.localScale = size;
        g.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return g.transform;
    }

    public static Transform Point(string name, Transform parent, Vector3 at)
    {
        var g = new GameObject(name).transform; g.SetParent(parent, false); g.localPosition = at; return g;
    }
}

// ---------------------------------------------------------------------------------------------------------------
// RPG-7: 950 mm of 40 mm tube. Trigger group with its pistol grip under the middle, a second grip behind it, a
// wooden heat guard where the tube lies on the shoulder, the flared blast cone at the back, folding iron sights
// on top. The round (PG-7V) is loaded from the FRONT: its booster charge and motor tube go down the bore, the
// 85 mm warhead stays out in front of the muzzle.
// Model space: +Z along the tube to the muzzle, origin on the bore line above the trigger.
public static class RpgModel
{
    static Mesh tube, wood, round, booster, cone;
    static Material steel, timber, bakelite, olive, teal, alu;
    public const float MuzzleZ = 0.345f;
    public static readonly Vector3 GripR = new(0, -0.105f, -0.035f), GripL = new(0, -0.105f, -0.135f), SightAt = new(0, 0.071f, 0.06f), Shoulder = new(0, -0.05f, -0.24f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { tube = wood = round = booster = cone = null; steel = timber = bakelite = olive = teal = alu = null; }

    static void Make()
    {
        if (tube) return;
        steel = Rp.Lit("RPG steel", new Color(0.06f, 0.062f, 0.068f), 0.75f, 0.42f);
        timber = Rp.Lit("RPG wood", new Color(0.34f, 0.17f, 0.085f), 0f, 0.5f, Grain());
        bakelite = Rp.Lit("RPG grip", new Color(0.21f, 0.1f, 0.055f), 0f, 0.55f);
        olive = Rp.Lit("PG-7 olive", new Color(0.33f, 0.34f, 0.17f), 0.1f, 0.35f);
        teal = Rp.Lit("PG-7 booster", new Color(0.05f, 0.42f, 0.4f), 0f, 0.3f);
        alu = Rp.Lit("PG-7 fuze", new Color(0.75f, 0.76f, 0.78f), 0.9f, 0.6f);
        tube = Shapes.Lathe(new Vector2[]
        {
            new(-0.605f, 0.044f), new(-0.6f, 0.05f), new(-0.59f, 0.05f), new(-0.5f, 0.0275f), new(-0.455f, 0.0275f), new(-0.44f, 0.031f), new(-0.17f, 0.031f),
            new(-0.16f, 0.0355f), new(0.06f, 0.0355f), new(0.085f, 0.0262f), new(0.325f, 0.0262f), new(0.33f, 0.0295f), new(MuzzleZ, 0.0295f),
            new(MuzzleZ, 0.0205f), new(-0.5f, 0.0205f), new(-0.6f, 0.044f)
        }, 24);
        wood = Shapes.Lathe(new Vector2[] { new(-0.435f, 0.031f), new(-0.43f, 0.0395f), new(-0.185f, 0.0395f), new(-0.18f, 0.031f) }, 24);
        // the round: motor tube inside the bore, nozzle block, then the warhead - cone, belly, long nose, fuze
        round = Shapes.Lathe(new Vector2[]
        {
            new(-0.2f, 0f), new(-0.2f, 0.0195f), new(-0.005f, 0.0195f), new(0f, 0.028f), new(0.03f, 0.028f), new(0.035f, 0.021f), new(0.05f, 0.021f),
            new(0.1f, 0.0425f), new(0.165f, 0.0425f), new(0.33f, 0.013f), new(0.34f, 0.013f)
        }, 20);
        cone = Shapes.Lathe(new Vector2[] { new(0.34f, 0.0125f), new(0.36f, 0.0125f), new(0.372f, 0.006f), new(0.374f, 0f) }, 12);
        booster = Shapes.Lathe(new Vector2[] { new(-0.5f, 0f), new(-0.5f, 0.019f), new(-0.2f, 0.019f), new(-0.2f, 0f) }, 16);
    }

    static Texture2D Grain()
    {
        var t = new Texture2D(64, 64) { wrapMode = TextureWrapMode.Repeat };
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            float g = 0.78f + 0.22f * Mathf.PerlinNoise(x * 0.9f, y * 0.06f) + 0.08f * Mathf.Sin(x * 1.7f + Mathf.PerlinNoise(x * 0.2f, y * 0.1f) * 6f);
            t.SetPixel(x, y, new Color(g, g, g));
        }
        t.Apply(); return t;
    }

    public static Transform Build(Transform parent, bool firstPerson)
    {
        Make();
        var root = new GameObject("RPG-7").transform; root.SetParent(parent, false);
        Shapes.Part("tube", root, tube, steel); Shapes.Part("heat guard", root, wood, timber);
        var cube = PrimitiveType.Cube;
        // trigger group: housing, trigger and guard, hammer; pistol grip and the second grip behind it
        Shapes.Prim(cube, "trigger housing", root, steel, new Vector3(0, -0.048f, 0.0f), new Vector3(0.026f, 0.042f, 0.105f));
        Shapes.Prim(cube, "trigger", root, steel, new Vector3(0, -0.079f, 0.03f), new Vector3(0.007f, 0.026f, 0.008f), new Vector3(-18, 0, 0));
        Shapes.Prim(cube, "guard", root, steel, new Vector3(0, -0.097f, 0.03f), new Vector3(0.016f, 0.004f, 0.062f));
        Shapes.Prim(cube, "guard front", root, steel, new Vector3(0, -0.083f, 0.06f), new Vector3(0.016f, 0.03f, 0.004f));
        Shapes.Prim(cube, "hammer", root, steel, new Vector3(0, -0.04f, -0.06f), new Vector3(0.01f, 0.024f, 0.012f), new Vector3(20, 0, 0));
        Shapes.Prim(cube, "grip", root, bakelite, new Vector3(0, -0.118f, -0.03f), new Vector3(0.028f, 0.105f, 0.04f), new Vector3(14, 0, 0));
        Shapes.Prim(cube, "rear grip clamp", root, steel, new Vector3(0, -0.04f, -0.125f), new Vector3(0.024f, 0.026f, 0.04f));
        Shapes.Prim(cube, "rear grip", root, bakelite, new Vector3(0, -0.108f, -0.13f), new Vector3(0.027f, 0.11f, 0.038f), new Vector3(12, 0, 0));
        // iron sights, standing: the rear leaf with its notch, the front post in its guard
        Shapes.Prim(cube, "rear sight base", root, steel, new Vector3(0, 0.04f, 0.06f), new Vector3(0.03f, 0.014f, 0.045f));
        Shapes.Prim(cube, "rear leaf L", root, steel, new Vector3(-0.007f, 0.062f, 0.06f), new Vector3(0.008f, 0.03f, 0.004f));
        Shapes.Prim(cube, "rear leaf R", root, steel, new Vector3(0.007f, 0.062f, 0.06f), new Vector3(0.008f, 0.03f, 0.004f));
        Shapes.Prim(cube, "rear leaf low", root, steel, new Vector3(0, 0.055f, 0.06f), new Vector3(0.006f, 0.016f, 0.004f));
        Shapes.Prim(cube, "front sight base", root, steel, new Vector3(0, 0.032f, 0.29f), new Vector3(0.024f, 0.012f, 0.03f));
        Shapes.Prim(cube, "front post", root, steel, new Vector3(0, 0.055f, 0.29f), new Vector3(0.003f, 0.036f, 0.003f));
        Shapes.Prim(cube, "front guard L", root, steel, new Vector3(-0.009f, 0.05f, 0.29f), new Vector3(0.003f, 0.03f, 0.012f));
        Shapes.Prim(cube, "front guard R", root, steel, new Vector3(0.009f, 0.05f, 0.29f), new Vector3(0.003f, 0.03f, 0.012f));
        // the bracket for the optical sight on the left, the sling swivels, the two bands of the heat guard
        Shapes.Prim(cube, "optic rail", root, steel, new Vector3(-0.036f, 0.012f, -0.03f), new Vector3(0.008f, 0.03f, 0.11f));
        Shapes.Prim(PrimitiveType.Cylinder, "band a", root, steel, new Vector3(0, 0, -0.2f), new Vector3(0.082f, 0.006f, 0.082f), new Vector3(90, 0, 0));
        Shapes.Prim(PrimitiveType.Cylinder, "band b", root, steel, new Vector3(0, 0, -0.415f), new Vector3(0.082f, 0.006f, 0.082f), new Vector3(90, 0, 0));
        Shapes.Point("Muzzle", root, new Vector3(0, 0, MuzzleZ + 0.02f)); Shapes.Point("Sight", root, SightAt);
        Shapes.Point("GripR", root, GripR); Shapes.Point("GripL", root, GripL); Shapes.Point("Shoulder", root, Shoulder);
        Shapes.Point("Rear", root, new Vector3(0, 0, -0.6f));
        var r = Round(root, true); r.name = "Rocket"; r.localPosition = new Vector3(0, 0, MuzzleZ);
        if (firstPerson) foreach (var mr in root.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return root;
    }

    // the round on its own: origin where it meets the muzzle, +Z to the nose
    public static Transform Round(Transform parent, bool withBooster)
    {
        Make();
        var r = new GameObject("PG-7V").transform; r.SetParent(parent, false);
        Shapes.Part("body", r, round, olive); Shapes.Part("fuze", r, cone, alu);
        if (withBooster) Shapes.Part("booster", r, booster, teal);
        return r;
    }
}

// ---------------------------------------------------------------------------------------------------------------
// The technical. A single-cab pickup (5.1 m long, 1.76 m wide) in desert camouflage or tired white, with the gun
// bolted to the floor of the bed: a KPV 14.5 mm on its pedestal, or a ZU-23-2 with its two long barrels, its two
// ammunition boxes and the gunner on his seat beside the cradle. The gunner is a man, in the open: he can be shot.
// Carrier space: +Z forward, origin on the road under the middle of the truck.
public static class TechnicalModel
{
    static Material glass, tyre, dark, gunSteel, gunOlive, cloth, clothB, skin; static readonly Material[] paints = new Material[3];
    static Mesh hood, cab, flash, wheel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { glass = tyre = dark = gunSteel = gunOlive = cloth = clothB = skin = null; hood = cab = flash = wheel = null; for (int i = 0; i < paints.Length; i++) paints[i] = null; }

    public class Built { public Transform body, yaw, cradle, muzzleA, muzzleB, gunner; public Vector3 bedCentre; }

    static Texture2D Paint(int kind)
    {
        const int n = 128; var t = new Texture2D(n, n) { wrapMode = TextureWrapMode.Repeat };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = x / (float)n, v = y / (float)n;
            float blot = Mathf.PerlinNoise(u * 4.2f + kind * 7f, v * 4.2f), blot2 = Mathf.PerlinNoise(u * 5.5f + 31f, v * 5.5f + 12f), dirt = Mathf.PerlinNoise(u * 22f, v * 22f);
            Color c;
            if (kind == 0) c = blot > 0.58f ? new Color(0.36f, 0.27f, 0.17f) : blot2 > 0.62f ? new Color(0.33f, 0.36f, 0.22f) : new Color(0.74f, 0.65f, 0.47f);       // sand, brown, olive
            else if (kind == 1) c = blot > 0.6f ? new Color(0.62f, 0.36f, 0.2f) : new Color(0.86f, 0.84f, 0.78f);                                                    // white gone to rust
            else c = blot > 0.55f ? new Color(0.25f, 0.24f, 0.2f) : new Color(0.5f, 0.47f, 0.38f);                                                                   // dull khaki
            c *= 0.82f + 0.3f * dirt; c.a = 1; t.SetPixel(x, y, c);
        }
        t.Apply(); return t;
    }

    static void Make()
    {
        if (hood) return;
        for (int i = 0; i < paints.Length; i++) paints[i] = Rp.Lit("Technical paint " + i, Color.white, 0.15f, 0.22f, Paint(i));
        glass = Rp.Lit("Technical glass", new Color(0.05f, 0.07f, 0.08f), 0.3f, 0.85f);
        tyre = Rp.Lit("Technical tyre", new Color(0.035f, 0.035f, 0.035f), 0f, 0.15f);
        dark = Rp.Lit("Technical trim", new Color(0.08f, 0.08f, 0.08f), 0.3f, 0.3f);
        gunSteel = Rp.Lit("Gun steel", new Color(0.085f, 0.09f, 0.095f), 0.7f, 0.4f);
        gunOlive = Rp.Lit("Gun olive", new Color(0.19f, 0.22f, 0.13f), 0.3f, 0.3f);
        cloth = Rp.Lit("Gunner black", new Color(0.05f, 0.05f, 0.055f), 0f, 0.2f);
        clothB = Rp.Lit("Gunner fatigues", new Color(0.26f, 0.27f, 0.17f), 0f, 0.2f);
        skin = Rp.Lit("Gunner skin", new Color(0.5f, 0.36f, 0.26f), 0f, 0.3f);
        hood = Shapes.Extrude(new Vector2[] { new(2.55f, 0.48f), new(2.55f, 0.95f), new(2.42f, 1.05f), new(0.95f, 1.12f), new(0.95f, 0.42f), new(2.4f, 0.42f) }, 1.72f);
        cab = Shapes.Extrude(new Vector2[] { new(0.95f, 0.42f), new(0.95f, 1.12f), new(0.48f, 1.76f), new(-0.62f, 1.78f), new(-0.72f, 1.12f), new(-0.72f, 0.42f) }, 1.72f);
        flash = Shapes.Lathe(new Vector2[] { new(0f, 0.021f), new(0.02f, 0.03f), new(0.2f, 0.05f), new(0.2f, 0.043f), new(0f, 0.016f) }, 14);
        wheel = Shapes.Lathe(new Vector2[] { new(-0.13f, 0f), new(-0.13f, 0.2f), new(-0.11f, 0.36f), new(-0.08f, 0.395f), new(0.08f, 0.395f), new(0.11f, 0.36f), new(0.13f, 0.2f), new(0.13f, 0f) }, 20);
    }

    public static Built Build(Transform carrier, bool twin23)
    {
        Make();
        var b = new Built(); var cube = PrimitiveType.Cube; var paint = paints[Random.Range(0, paints.Length)];
        var body = new GameObject("pickup").transform; body.SetParent(carrier, false); b.body = body;
        Shapes.Part("bonnet", body, hood, paint); Shapes.Part("cab", body, cab, paint);
        // the bed: floor, two sides, the tailgate; a dark chassis under it all
        Shapes.Prim(cube, "bed floor", body, paint, new Vector3(0, 0.6f, -1.63f), new Vector3(1.72f, 0.3f, 1.84f));
        Shapes.Prim(cube, "bed side L", body, paint, new Vector3(-0.835f, 0.96f, -1.63f), new Vector3(0.05f, 0.42f, 1.84f));
        Shapes.Prim(cube, "bed side R", body, paint, new Vector3(0.835f, 0.96f, -1.63f), new Vector3(0.05f, 0.42f, 1.84f));
        Shapes.Prim(cube, "tailgate", body, paint, new Vector3(0, 0.96f, -2.53f), new Vector3(1.72f, 0.42f, 0.05f));
        Shapes.Prim(cube, "chassis", body, dark, new Vector3(0, 0.36f, 0f), new Vector3(1.3f, 0.16f, 4.7f));
        Shapes.Prim(cube, "front bumper", body, dark, new Vector3(0, 0.5f, 2.6f), new Vector3(1.76f, 0.16f, 0.12f));
        Shapes.Prim(cube, "grille", body, dark, new Vector3(0, 0.8f, 2.555f), new Vector3(1.1f, 0.24f, 0.02f));
        Shapes.Prim(cube, "lamp L", body, Rp.Lit("lamp", new Color(0.8f, 0.8f, 0.72f), 0.2f, 0.8f), new Vector3(-0.68f, 0.82f, 2.555f), new Vector3(0.24f, 0.16f, 0.02f));
        Shapes.Prim(cube, "lamp R", body, Rp.Lit("lamp", new Color(0.8f, 0.8f, 0.72f), 0.2f, 0.8f), new Vector3(0.68f, 0.82f, 2.555f), new Vector3(0.24f, 0.16f, 0.02f));
        Shapes.Prim(cube, "rear bumper", body, dark, new Vector3(0, 0.5f, -2.6f), new Vector3(1.7f, 0.12f, 0.1f));
        // glass: windscreen on its slope, the two door windows, the back window of the cab
        float slope = Mathf.Atan2(0.47f, 0.64f) * Mathf.Rad2Deg;       // the windscreen leans back 0.47 m over 0.64 m of height
        Shapes.Prim(cube, "windscreen", body, glass, new Vector3(0, 1.44f, 0.725f), new Vector3(1.5f, 0.6f, 0.012f), new Vector3(-slope, 0, 0));
        Shapes.Prim(cube, "window L", body, glass, new Vector3(-0.862f, 1.42f, -0.05f), new Vector3(0.012f, 0.42f, 0.95f));
        Shapes.Prim(cube, "window R", body, glass, new Vector3(0.862f, 1.42f, -0.05f), new Vector3(0.012f, 0.42f, 0.95f));
        Shapes.Prim(cube, "rear window", body, glass, new Vector3(0, 1.45f, -0.69f), new Vector3(1.2f, 0.36f, 0.012f), new Vector3(8, 0, 0));
        Shapes.Prim(cube, "door line L", body, dark, new Vector3(-0.863f, 0.85f, 0.42f), new Vector3(0.006f, 0.62f, 0.012f));
        Shapes.Prim(cube, "door line R", body, dark, new Vector3(0.863f, 0.85f, 0.42f), new Vector3(0.006f, 0.62f, 0.012f));
        Shapes.Prim(cube, "mirror L", body, dark, new Vector3(-0.95f, 1.22f, 0.72f), new Vector3(0.14f, 0.12f, 0.04f));
        Shapes.Prim(cube, "mirror R", body, dark, new Vector3(0.95f, 1.22f, 0.72f), new Vector3(0.14f, 0.12f, 0.04f));
        foreach (float z in new[] { 1.62f, -1.5f }) foreach (float x in new[] { -0.8f, 0.8f })
        {
            Shapes.Part("wheel", body, wheel, tyre, new Vector3(x, 0.395f, z), new Vector3(0, 90, 0));
            Shapes.Prim(PrimitiveType.Cylinder, "hub", body, gunSteel, new Vector3(x + Mathf.Sign(x) * 0.125f, 0.395f, z), new Vector3(0.4f, 0.008f, 0.4f), new Vector3(0, 0, 90));
            Shapes.Prim(cube, "arch", body, dark, new Vector3(x * 1.06f, 0.78f, z), new Vector3(0.06f, 0.1f, 0.95f));
        }
        // what rounds and blasts meet
        void Box(Vector3 c, Vector3 s) { var bc = body.gameObject.AddComponent<BoxCollider>(); bc.center = c; bc.size = s; }
        Box(new Vector3(0, 0.75f, 1.7f), new Vector3(1.76f, 0.7f, 1.7f)); Box(new Vector3(0, 1.1f, 0.1f), new Vector3(1.76f, 1.36f, 1.64f)); Box(new Vector3(0, 0.8f, -1.63f), new Vector3(1.76f, 0.75f, 1.9f));

        // ----- the gun -----
        var bed = new Vector3(0, 0.75f, -1.6f); b.bedCentre = bed;
        Shapes.Prim(cube, "gun base", body, gunOlive, bed + new Vector3(0, 0.03f, 0), new Vector3(twin23 ? 1.3f : 0.8f, 0.06f, twin23 ? 1.3f : 0.8f));
        Shapes.Prim(PrimitiveType.Cylinder, "pedestal", body, gunOlive, bed + new Vector3(0, twin23 ? 0.22f : 0.33f, 0), new Vector3(twin23 ? 0.5f : 0.16f, twin23 ? 0.16f : 0.27f, twin23 ? 0.5f : 0.16f));
        if (!twin23) foreach (float a in new[] { 0f, 120f, 240f })
            Shapes.Prim(cube, "leg", body, gunOlive, bed + Quaternion.Euler(0, a, 0) * new Vector3(0, 0.22f, 0.24f), new Vector3(0.04f, 0.04f, 0.6f), new Vector3(42, a, 0));
        float pivot = twin23 ? 0.62f : 0.72f;
        b.yaw = Shapes.Point("gun yaw", body, bed + new Vector3(0, pivot, 0));
        b.cradle = Shapes.Point("gun cradle", b.yaw, Vector3.zero);
        var cr = b.cradle; var cyl = PrimitiveType.Cylinder;
        Transform Barrel(float x, float len, float rad)
        {
            Shapes.Prim(cyl, "barrel", cr, gunSteel, new Vector3(x, 0, 0.35f + len * 0.5f), new Vector3(rad * 2, len * 0.5f, rad * 2), new Vector3(90, 0, 0));
            Shapes.Prim(cyl, "barrel jacket", cr, gunSteel, new Vector3(x, 0, 0.35f + len * 0.16f), new Vector3(rad * 3.2f, len * 0.16f, rad * 3.2f), new Vector3(90, 0, 0));
            Shapes.Part("flash hider", cr, flash, gunSteel, new Vector3(x, 0, 0.35f + len));
            return Shapes.Point("muzzle", cr, new Vector3(x, 0, 0.35f + len + 0.22f));
        }
        if (twin23)
        {
            // ZU-23-2: two 23 mm guns side by side, each fed from its own box outboard; the gunner sits on the left
            Shapes.Prim(cube, "cradle", cr, gunOlive, new Vector3(0, -0.12f, 0.05f), new Vector3(0.62f, 0.14f, 0.9f));
            Shapes.Prim(cube, "trunnion L", yawOf(b), gunOlive, new Vector3(-0.36f, -0.2f, 0), new Vector3(0.06f, 0.5f, 0.3f));
            Shapes.Prim(cube, "trunnion R", yawOf(b), gunOlive, new Vector3(0.36f, -0.2f, 0), new Vector3(0.06f, 0.5f, 0.3f));
            foreach (float x in new[] { -0.17f, 0.17f })
            {
                Shapes.Prim(cube, "receiver", cr, gunSteel, new Vector3(x, 0, 0.0f), new Vector3(0.16f, 0.2f, 0.85f));
                Shapes.Prim(cube, "ammunition box", cr, gunOlive, new Vector3(x * 3.3f, -0.02f, 0.05f), new Vector3(0.3f, 0.36f, 0.52f));
                Shapes.Prim(cube, "feed chute", cr, gunSteel, new Vector3(x * 2.1f, 0.06f, 0.08f), new Vector3(0.14f, 0.06f, 0.18f));
            }
            b.muzzleA = Barrel(-0.17f, 1.88f, 0.021f); b.muzzleB = Barrel(0.17f, 1.88f, 0.021f);
            Shapes.Prim(cube, "sight arm", cr, gunSteel, new Vector3(-0.42f, 0.3f, -0.1f), new Vector3(0.03f, 0.3f, 0.03f));
            Shapes.Prim(cyl, "ring sight", cr, gunSteel, new Vector3(-0.42f, 0.48f, -0.1f), new Vector3(0.16f, 0.004f, 0.16f), new Vector3(90, 0, 0));
            b.gunner = Gunner(yawOf(b), new Vector3(-0.72f, -0.32f, -0.42f), new Vector3(0.22f, 0.02f, 0.5f));
        }
        else
        {
            // KPV 14.5 mm: one long barrel in a perforated jacket, the belt box on its right, spade grips at the back
            Shapes.Prim(cube, "cradle", cr, gunOlive, new Vector3(0, -0.11f, 0.05f), new Vector3(0.16f, 0.1f, 0.7f));
            Shapes.Prim(cube, "receiver", cr, gunSteel, new Vector3(0, 0, -0.02f), new Vector3(0.15f, 0.17f, 0.78f));
            Shapes.Prim(cube, "ammunition box", cr, gunOlive, new Vector3(0.24f, -0.02f, 0.05f), new Vector3(0.22f, 0.32f, 0.42f));
            Shapes.Prim(cube, "belt", cr, Rp.Lit("belt", new Color(0.62f, 0.5f, 0.22f), 0.8f, 0.5f), new Vector3(0.12f, 0.08f, 0.05f), new Vector3(0.12f, 0.03f, 0.1f));
            Shapes.Prim(cube, "spade grip L", cr, gunSteel, new Vector3(-0.07f, 0, -0.47f), new Vector3(0.03f, 0.13f, 0.03f));
            Shapes.Prim(cube, "spade grip R", cr, gunSteel, new Vector3(0.07f, 0, -0.47f), new Vector3(0.03f, 0.13f, 0.03f));
            Shapes.Prim(cube, "sight arm", cr, gunSteel, new Vector3(0, 0.16f, -0.1f), new Vector3(0.02f, 0.16f, 0.02f));
            Shapes.Prim(cyl, "ring sight", cr, gunSteel, new Vector3(0, 0.3f, -0.1f), new Vector3(0.13f, 0.004f, 0.13f), new Vector3(90, 0, 0));
            b.muzzleA = b.muzzleB = Barrel(0f, 1.35f, 0.024f);
            b.gunner = Gunner(yawOf(b), new Vector3(0, -0.36f, -0.95f), new Vector3(0, 0.36f, 0.48f));
        }
        return b;
    }
    static Transform yawOf(Built b) => b.yaw;

    // a man on the gunner's seat: seated, leaning into the gun, both hands forward on it. Turns with the gun.
    // "seat" is where he sits, "hands" where his hands go (both in the turning part's space, hands relative to the seat).
    static Transform Gunner(Transform yaw, Vector3 seat, Vector3 hands)
    {
        var g = new GameObject("Gunner").transform; g.SetParent(yaw, false); g.localPosition = seat;
        var cap = PrimitiveType.Capsule; bool black = Random.value < 0.6f; var top = black ? cloth : clothB;
        Shapes.Prim(PrimitiveType.Cube, "seat", g, gunOlive, new Vector3(0, -0.03f, 0), new Vector3(0.36f, 0.05f, 0.36f));
        Shapes.Prim(PrimitiveType.Cube, "seat post", g, gunOlive, new Vector3(0, -0.2f, 0.12f), new Vector3(0.05f, 0.34f, 0.05f));
        Shapes.Prim(cap, "hips", g, clothB, new Vector3(0, 0.1f, 0), new Vector3(0.34f, 0.14f, 0.3f), new Vector3(0, 0, 90));
        Shapes.Prim(cap, "torso", g, top, new Vector3(0, 0.42f, 0.06f), new Vector3(0.36f, 0.3f, 0.26f), new Vector3(12, 0, 0));
        Shapes.Prim(PrimitiveType.Cube, "chest rig", g, clothB, new Vector3(0, 0.42f, 0.17f), new Vector3(0.3f, 0.22f, 0.08f), new Vector3(12, 0, 0));
        Shapes.Prim(PrimitiveType.Sphere, "head", g, skin, new Vector3(0, 0.84f, 0.14f), new Vector3(0.2f, 0.23f, 0.22f));
        Shapes.Prim(PrimitiveType.Sphere, "head wrap", g, cloth, new Vector3(0, 0.87f, 0.12f), new Vector3(0.225f, 0.2f, 0.24f));
        Shapes.Prim(PrimitiveType.Cube, "face wrap", g, cloth, new Vector3(0, 0.78f, 0.2f), new Vector3(0.17f, 0.09f, 0.1f));
        foreach (float s in new[] { -1f, 1f })
        {
            var sh = new Vector3(0.2f * s, 0.62f, 0.1f); var hand = hands + new Vector3(0.07f * s, 0, 0);
            var el = (sh + hand) * 0.5f + new Vector3(0.06f * s, -0.1f, 0);
            Limb(g, "upper arm", top, sh, el, 0.085f); Limb(g, "forearm", top, el, hand, 0.07f);
            Shapes.Prim(PrimitiveType.Sphere, "hand", g, skin, hand, Vector3.one * 0.085f);
            var hip = new Vector3(0.1f * s, 0.1f, 0.05f); var knee = new Vector3(0.14f * s, 0.14f, 0.5f); var foot = new Vector3(0.14f * s, -0.3f, 0.62f);
            Limb(g, "thigh", clothB, hip, knee, 0.13f); Limb(g, "shin", clothB, knee, foot, 0.1f);
            Shapes.Prim(PrimitiveType.Cube, "boot", g, cloth, foot + new Vector3(0, -0.03f, 0.07f), new Vector3(0.1f, 0.08f, 0.26f));
        }
        var col = g.gameObject.AddComponent<CapsuleCollider>(); col.center = new Vector3(0, 0.5f, 0.08f); col.radius = 0.24f; col.height = 1.0f;
        return g;
    }

    static void Limb(Transform parent, string name, Material mat, Vector3 a, Vector3 b, float thick)
    {
        var t = Shapes.Prim(PrimitiveType.Capsule, name, parent, mat, (a + b) * 0.5f, new Vector3(thick, Vector3.Distance(a, b) * 0.5f + thick * 0.25f, thick));
        t.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
    }

    // burnt out: everything black, the glass gone
    public static void Burn(Transform carrier)
    {
        var soot = Rp.Lit("Technical burnt", new Color(0.06f, 0.052f, 0.048f), 0.2f, 0.12f);
        foreach (var r in carrier.GetComponentsInChildren<MeshRenderer>())
        {
            if (r.name.StartsWith("window") || r.name == "windscreen" || r.name == "rear window") { r.gameObject.SetActive(false); continue; }
            r.sharedMaterial = soot;
        }
    }
}

// ---------------------------------------------------------------------------------------------------------------
// One blast for everything the player throws or fires. Men are hurt by distance; vehicles and anything else that
// can be damaged (a technical, its gunner, a car bomb on its way) take a share of "hard" damage - a rocket that
// lands on a truck finishes it, a grenade beside it kills the gunner and cripples it; and the thrower is not spared.
public static class PlayerOrdnance
{
    public static int VehiclesHit, GunnersHit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { VehiclesHit = GunnersHit = 0; }

    public static void Explode(Vector3 p, float radius, float men, float hard, float self, Transform thrower)
    {
        CombatFx.Explosion(p); CombatAudio.Explosion(p); EnemyThreats.Boom(p, radius);
        var cam = Camera.main; float dCam = cam ? Vector3.Distance(cam.transform.position, p) : 99f;
        float k = Mathf.Clamp01(1f - dCam / (radius * 4f)); CombatFx.Shake(Mathf.Lerp(0.3f, 4.2f, k * k), Mathf.Lerp(0.3f, 1.0f, k));
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
        {
            var e = EnemyAI.All[i]; if (!e || e.IsDead) continue;
            float d = Vector3.Distance(e.transform.position + Vector3.up * 0.9f, p);
            if (d < radius) e.Hit(Mathf.Lerp(men, men * 0.22f, d / radius), e.transform.position + Vector3.up, (e.transform.position - p).normalized);
        }
        var done = new HashSet<Damageable>();
        foreach (var col in Physics.OverlapSphere(p, radius * 0.75f, ~0, QueryTriggerInteraction.Ignore))
        {
            var dm = col.GetComponentInParent<Damageable>(); if (!dm || dm is EnemyAI || !done.Add(dm)) continue;
            float d = Vector3.Distance(col.ClosestPoint(p), p), share = 1f - d / (radius * 0.75f);
            if (dm.name == "Gunner") GunnersHit++; else VehiclesHit++;
            dm.Hit(hard * Mathf.Max(0.15f, share), p, (col.bounds.center - p).normalized);
        }
        foreach (var col in Physics.OverlapSphere(p, radius * 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (col && (col.name == "Body collider" || col.name.StartsWith("Pane ") || col.name.StartsWith("Lamp ")))
            {
                var dir = (col.bounds.center - p).normalized; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.up;
                if (Physics.Raycast(p + Vector3.up * 0.4f, dir, out var ch, radius)) CarDamage.Hit(ch, dir, true);
            }
        if (thrower && self > 0)
        {
            var ph = thrower.GetComponent<PlayerHealth>(); float d = Vector3.Distance(thrower.position + Vector3.up * 0.9f, p);
            if (ph && d < radius * 0.8f)
            {
                bool wall = Physics.Linecast(p + Vector3.up * 0.3f, thrower.position + Vector3.up * 1.2f, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !h.collider.transform.IsChildOf(thrower);
                ph.Damage(Mathf.Lerp(self, self * 0.1f, d / (radius * 0.8f)) * (wall ? 0.2f : 1f), p);
            }
        }
    }
}

// The fragmentation grenade (F-1 pattern): thrown in an arc, bounces and rolls, goes off about three and a half
// seconds after it leaves the hand. Thrown into the bed of a technical it kills the gunner.
public class FragGrenade : MonoBehaviour
{
    float fuse; Transform thrower; float lastBounce;
    public static int Thrown, Burst;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Thrown = Burst = 0; }

    public static FragGrenade Throw(Camera cam, Transform thrower, CharacterController cc)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); go.name = "Frag grenade"; go.layer = 2;
        go.transform.position = cam.transform.position + cam.transform.forward * 0.6f + cam.transform.right * 0.18f - cam.transform.up * 0.08f;
        go.transform.localScale = new Vector3(0.058f, 0.075f, 0.058f);
        go.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("Frag", new Color(0.17f, 0.21f, 0.12f), 0.4f, 0.3f);
        var lever = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(lever.GetComponent<Collider>()); lever.transform.SetParent(go.transform, false);
        lever.transform.localPosition = new Vector3(0, 0.62f, 0); lever.transform.localScale = new Vector3(0.36f, 0.22f, 0.36f);
        lever.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("Frag fuze", new Color(0.5f, 0.5f, 0.48f), 0.8f, 0.5f);
        var col = go.GetComponent<Collider>(); if (cc && col) Physics.IgnoreCollision(col, cc, true);
        col.material = new PhysicsMaterial { bounciness = 0.28f, dynamicFriction = 0.7f, staticFriction = 0.8f };
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.6f; rb.linearDamping = 0.05f; rb.angularDamping = 1.2f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        // a full-arm throw: about 19 m/s; looking up lobs it, looking level sends it flat and far
        rb.linearVelocity = cam.transform.forward * 19f + Vector3.up * 4.5f + (cc ? cc.velocity * 0.6f : Vector3.zero);
        rb.angularVelocity = Random.insideUnitSphere * 12f;
        GunFactory.DressGrenade(go, 0);
        var f = go.AddComponent<FragGrenade>(); f.fuse = 3.5f; f.thrower = thrower; Thrown++;
        return f;
    }

    void OnCollisionEnter(Collision c)
    {
        if (Time.time - lastBounce < 0.12f) return; lastBounce = Time.time;
        CombatAudio.GrenadeBounce(transform.position, Mathf.Clamp01(c.relativeVelocity.magnitude / 8f));
    }

    void Update()
    {
        fuse -= Time.deltaTime; if (fuse > 0) return;
        Burst++;
        PlayerOrdnance.Explode(transform.position + Vector3.up * 0.1f, 9f, 240f, 300f, 95f, thrower);
        Destroy(gameObject);
    }
}
