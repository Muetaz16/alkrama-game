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
            // (where the profile touches the axis one triangle of each quad has no area: it is not written)
            for (int s = 0; s < seg; s++) { int k = b0 + s * 2; if (a.y > 1e-6f) { t.Add(k); t.Add(k + 2); t.Add(k + 1); } if (b.y > 1e-6f) { t.Add(k + 2); t.Add(k + 3); t.Add(k + 1); } }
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
    public const float MuzzleZ = 0.345f, GuardR = 0.0395f;
    public static readonly Vector3 GripR = new(0, -0.105f, -0.035f), GripL = new(0, -0.105f, -0.135f), SightAt = new(0, 0.071f, 0.06f), Shoulder = new(0, -0.05f, -0.24f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { tube = wood = round = booster = cone = null; steel = timber = bakelite = olive = teal = alu = null; }

    static void Make()
    {
        if (tube) return;
        // (owner, 11 Dec 2026, his photograph beside the game: the tube a charcoal 0.06 that took every edge of the steel with
        //  it. A matt military steel - parkerised, 0.17 - that the light runs along, and the heat guard's warm varnished wood)
        steel = Rp.Lit("RPG steel", new Color(0.17f, 0.172f, 0.178f), 0.52f, 0.32f);
        // varnished birch heat guard (a deep brown, not orange), dark brown bakelite grips, the warhead in olive drab
        timber = Rp.Lit("RPG wood", new Color(0.30f, 0.15f, 0.085f), 0f, 0.30f, Grain());
        bakelite = Rp.Lit("RPG grip", new Color(0.13f, 0.07f, 0.045f), 0f, 0.30f);
        olive = Rp.Lit("PG-7 olive", new Color(0.20f, 0.22f, 0.12f), 0.03f, 0.22f);
        teal = Rp.Lit("PG-7 booster", new Color(0.05f, 0.42f, 0.4f), 0f, 0.22f);
        alu = Rp.Lit("PG-7 fuze", new Color(0.58f, 0.59f, 0.61f), 0.46f, 0.32f);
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

    public static Transform Build(Transform parent, bool firstPerson) => GunFactory.Finish(Make(parent, firstPerson));
    static Transform Make(Transform parent, bool firstPerson)
    {
        Make();
        var root = new GameObject("RPG-7").transform; root.SetParent(parent, false);
        Shapes.Part("tube", root, tube, steel); Shapes.Part("heat guard", root, wood, timber);
        var cube = PrimitiveType.Cube;
        // trigger group: housing, trigger and guard, hammer; pistol grip and the second grip behind it
        // (sculpted with rounded edges: GunFactory.RpgFiringGroup)
        GunFactory.RpgFiringGroup(root, bakelite, steel);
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
// The technical: a pickup (extended cab) with a twin 23 mm ZU-23-2 or a 14.5 mm KPV bolted to the bed, a driver in
// the cab and a gunner on the gun's seat. The truck and the guns are sculpted in GunFactoryTechnical.cs; the two men
// are soldiers of the enemy's own model seated in place (TechnicalCrew.cs).
// Carrier space: +Z forward, origin on the road under the middle of the truck.
public static class TechnicalModel
{
    static Material gunOlive, cloth, clothB, skin;

    public static int ForceKind = -1;           // a probe asks for one livery (0..3); -1: each truck its own at random

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { gunOlive = cloth = clothB = skin = null; ForceKind = -1; }

    public class Built
    {
        public Transform body, yaw, cradle, muzzleA, muzzleB, gunner, driver, eye;
        public Transform gunnerSeat, gunnerHandL, gunnerHandR, gunnerFootL, gunnerFootR;
        public Transform driverSeat, driverHandL, driverHandR, driverFootL, driverFootR;
        public Transform[] wheels;
        public Transform doorL, doorHoleL;          // the driver's door on its hinge, and the dark of the cab behind it when it opens
        public Vector3 bedCentre; public bool twin23, shield;
        public (Vector3 c, Vector3 s)[] clearance;  // what the barrels must clear (GunClearance), measured off the Meshy model; null: the drawn truck's
    }

    public static Built Build(Transform carrier, bool twin23)
    {
        var b = new Built { twin23 = twin23 };
        var body = new GameObject("pickup").transform; body.SetParent(carrier, false); b.body = body;
        // the paint: desert camouflage, white gone to rust, dusty tan, faded olive
        int kind = ForceKind >= 0 ? ForceKind : Random.Range(0, 4);
        // the owner's Meshy trucks (GunFactoryMeshy: the KPV on a Hilux, the ZU-23-2 on a Land Cruiser), the drawn one if not there
        if (GunFactory.MeshyTechnical(body, kind, b)) return b;
        GunFactory.TechnicalBody(body, kind, b);
        var bed = new Vector3(0, 0.75f, -1.6f); b.bedCentre = bed;
        if (twin23) { b.shield = Random.value < 0.5f; GunFactory.Zu23(body, bed, b, b.shield); }
        else GunFactory.Kpv(body, bed, b);
        // the driver's place: on the left seat, hands on the wheel, feet on the pedals
        b.driverSeat = Shapes.Point("driver seat", body, new Vector3(-0.40f, 0.88f, -0.12f));
        b.driverHandL = Shapes.Point("driver hand L", body, new Vector3(-0.58f, 1.21f, 0.31f));
        b.driverHandR = Shapes.Point("driver hand R", body, new Vector3(-0.22f, 1.21f, 0.31f));
        b.driverFootL = Shapes.Point("driver foot L", body, new Vector3(-0.50f, 0.62f, 0.55f));
        b.driverFootR = Shapes.Point("driver foot R", body, new Vector3(-0.30f, 0.62f, 0.58f));
        // what rounds and blasts meet: the body below the windows, the roof, the bed's floor and walls - the window
        // openings are left open, so a round through the glass finds the driver
        void Box(Vector3 c, Vector3 s) { var bc = body.gameObject.AddComponent<BoxCollider>(); bc.center = c; bc.size = s; }
        Box(new Vector3(0, 0.80f, 1.70f), new Vector3(1.80f, 0.62f, 1.76f));        // bonnet and front
        Box(new Vector3(0, 0.80f, 0.10f), new Vector3(1.80f, 0.60f, 1.80f));        // the cab below the windows
        Box(new Vector3(0, 1.74f, -0.17f), new Vector3(1.62f, 0.07f, 1.12f));       // roof
        Box(new Vector3(0, 0.60f, -1.72f), new Vector3(1.72f, 0.12f, 1.80f));       // bed floor
        Box(new Vector3(-0.865f, 0.86f, -1.72f), new Vector3(0.08f, 0.52f, 1.80f)); Box(new Vector3(0.865f, 0.86f, -1.72f), new Vector3(0.08f, 0.52f, 1.80f));
        Box(new Vector3(0, 0.82f, -2.585f), new Vector3(1.72f, 0.60f, 0.08f)); Box(new Vector3(0, 0.82f, -0.86f), new Vector3(1.72f, 0.62f, 0.08f));
        foreach (var sx in new[] { -1f, 1f }) foreach (var z in new[] { GunFactory.AxleF, GunFactory.AxleR })
        { var wc = body.gameObject.AddComponent<SphereCollider>(); wc.center = new Vector3(sx * GunFactory.Track, GunFactory.WheelR, z); wc.radius = GunFactory.WheelR; }
        return b;
    }

    static void MakeFallback()
    {
        if (gunOlive) return;
        gunOlive = Rp.Lit("Gun olive", new Color(0.19f, 0.22f, 0.13f), 0.3f, 0.3f);
        cloth = Rp.Lit("Gunner black", new Color(0.05f, 0.05f, 0.055f), 0f, 0.2f);
        clothB = Rp.Lit("Gunner fatigues", new Color(0.26f, 0.27f, 0.17f), 0f, 0.2f);
        skin = Rp.Lit("Gunner skin", new Color(0.5f, 0.36f, 0.26f), 0f, 0.3f);
    }

    // a man on the gunner's seat: seated, leaning into the gun, both hands forward on it. Turns with the gun.
    // "seat" is where he sits, "hands" where his hands go (both in the turning part's space, hands relative to the seat).
    // (only when the enemy's own soldier model is not there: a figure of simple shapes in the seat)
    public static Transform Gunner(Transform yaw, Vector3 seat, Vector3 hands)
    {
        MakeFallback();
        var g = new GameObject("Gunner").transform; g.SetParent(yaw, false); g.localPosition = seat;
        var cap = PrimitiveType.Capsule; bool black = Random.value < 0.6f; var top = black ? cloth : clothB;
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
            if (r.GetComponentInParent<SeatedCrew>()) continue;                  // the dead are not repainted (they are burnt with the rest by the fire)
            var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = soot; r.sharedMaterials = ms;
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
        Technical.HeardBlast(p, radius);                    // a gun truck's crew on watch hear it
        CombatFx.Explosion(p, Mathf.Clamp(radius / 6f, 0.9f, 2.8f)); CombatAudio.Blast(p, radius >= 9.25f ? BlastKind.Rpg : BlastKind.Grenade);   // one sound (it was two: the synth and the old recording)
        var cam = Camera.main; float dCam = cam ? Vector3.Distance(cam.transform.position, p) : 99f;
        float k = Mathf.Clamp01(1f - dCam / (radius * 4f)); CombatFx.Shake(Mathf.Lerp(0.3f, 4.2f, k * k), Mathf.Lerp(0.3f, 1.0f, k));
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
        {
            var e = EnemyAI.All[i]; if (!e || e.IsDead) continue;
            float d = Vector3.Distance(e.transform.position + Vector3.up * 0.9f, p);
            if (d < radius) e.HitByBlast(Mathf.Lerp(men, men * 0.22f, d / radius), p);
        }
        // each thing that can be damaged takes it once, by its part nearest the blast (a truck is several boxes)
        var near = new Dictionary<Damageable, (float share, Vector3 at)>();
        foreach (var col in Physics.OverlapSphere(p, radius * 0.75f, ~0, QueryTriggerInteraction.Ignore))
        {
            var dm = col.GetComponentInParent<Damageable>(); if (!dm || dm is EnemyAI) continue;
            float d = Vector3.Distance(col.ClosestPoint(p), p), share = 1f - d / (radius * 0.75f);
            if (!near.TryGetValue(dm, out var was) || share > was.share) near[dm] = (share, col.bounds.center);
        }
        foreach (var kv in near)
        {
            if (!kv.Key) continue;
            if (kv.Key.name == "Gunner") GunnersHit++; else VehiclesHit++;
            kv.Key.Hit(hard * Mathf.Max(0.15f, kv.Value.share), p, (kv.Value.at - p).normalized);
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
        // a full-arm throw: about 19 m/s; looking up lobs it, looking level sends it flat and far
        return Launch(cam.transform.position + cam.transform.forward * 0.6f + cam.transform.right * 0.18f - cam.transform.up * 0.08f,
            cam.transform.forward * 19f + Vector3.up * 4.5f + (cc ? cc.velocity * 0.6f : Vector3.zero), thrower, cc);
    }
    /// <summary>From where the hand let it go, at the speed it left it (GrenadeThrow); the fuze lit as the spoon flies.</summary>
    public static FragGrenade Launch(Vector3 from, Vector3 vel, Transform thrower, CharacterController cc)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); go.name = "Frag grenade"; go.layer = 2;
        go.transform.position = from;
        go.transform.localScale = new Vector3(0.058f, 0.075f, 0.058f);
        go.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("Frag", new Color(0.17f, 0.21f, 0.12f), 0.4f, 0.3f);
        var lever = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(lever.GetComponent<Collider>()); lever.transform.SetParent(go.transform, false);
        lever.transform.localPosition = new Vector3(0, 0.62f, 0); lever.transform.localScale = new Vector3(0.36f, 0.22f, 0.36f);
        lever.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("Frag fuze", new Color(0.5f, 0.5f, 0.48f), 0.8f, 0.5f);
        var col = go.GetComponent<Collider>(); if (cc && col) Physics.IgnoreCollision(col, cc, true);
        col.material = new PhysicsMaterial { bounciness = 0.28f, dynamicFriction = 0.7f, staticFriction = 0.8f };
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.6f; rb.linearDamping = 0.05f; rb.angularDamping = 1.2f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = vel;
        // a ball of cast steel with the fuze on top: it rolls on, slowing, rather than bouncing like rubber
        rb.angularVelocity = Random.insideUnitSphere * 12f; rb.angularDamping = 0.35f;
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
