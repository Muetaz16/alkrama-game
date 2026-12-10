using System.Collections.Generic;
using UnityEngine;

// The owner's support of the commandos, built in code like the technicals (GunFactoryTechnical), from the owner's
// photographs:
//   Btr     the BTR-90 of the photographs: an eight-wheeled boat-shaped hull with sloping upper sides over the wheels,
//           a V bow with the trim vane folded on it, the low BPPU turret with the 30 mm 2A42 (its long thin barrel and
//           the slotted sleeve at the muzzle), the coaxial PKT, an ATGM tube on the turret's flank, three smoke tubes
//           a side, hatches, firing ports, the side door between the second and third axles, mirrors, lamps,
//           handrails, the engine deck at the back; painted khaki with olive and dark green blotches
//   Mi24    the Libyan Mi-24/35 of the photographs: tandem bubble canopies (the gunner in front and below, the pilot
//           behind and above), the nose turret with its four-barrelled gun, two engines on the roof with their
//           intakes, five-bladed main rotor, the long tail boom, the fin with the tail rotor, stub wings with
//           anhedral and a 20-round rocket pod under each; sand and olive over a pale blue belly; the flag on the boom
//   MiG23   the Libyan MiG-23 of the photographs: the needle nose and its pitot, the bubble canopy, the slab-sided
//           box intakes with their splitter plates, the wings swept right back for the dive, the big fin with its
//           dorsal fillet, the ventral fin, the all-moving tailplanes, the afterburner nozzle; sand, green and
//           olive-brown over a pale blue belly; four bombs under it; the flag on the fin
// Carrier space: +Z forward, +Y up; the BTR's origin on the ground under its middle, the aircraft's on their datum.
public static partial class GunFactory
{
    public sealed class BtrBuilt { public Transform root, body, turret, cradle, muzzle, coax, doorL, doorR, exhaust, eye; public Transform[] wheels; public Bounds hullBox, turretBox; public bool measured; }
    public sealed class HeliBuilt { public Transform root, rotor, tailRotor, gunYaw, gunPitch, gunMuzzle, blur; public Transform[] pods; }
    public sealed class JetBuilt { public Transform root, burner, vapour, pilot; public Transform[] bombs; }

    static readonly Dictionary<int, (Material side, Material top)> paintPairs = new();
    static Material fxWhite, fxFlame, fxDisc, flagMat, fxCore, aGlass, aBlade;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetArmour() { paintPairs.Clear(); fxWhite = fxFlame = fxDisc = flagMat = fxCore = aGlass = aBlade = null; }

    /// <summary>The side sheet and top tile of a paint scheme: 0..3 the technicals', 10 the BTR, 11 the MiG-23,
    /// 12 the Mi-24, 13 the aircraft's pale blue belly.</summary>
    static (Material side, Material top) PaintPair(int kind)
    {
        TechMaterials();
        if (kind < 4) return (tPaintSide[kind], tPaintTop[kind]);
        if (paintPairs.TryGetValue(kind, out var p) && p.side) return p;
        p = (TechPbr("ArmourPaintSide" + kind, VehiclePaint(kind, true, 1700 + kind), kind >= 11 ? 0.3f : 0.6f),
             TechPbr("ArmourPaintTop" + kind, VehiclePaint(kind, false, 1800 + kind), kind >= 11 ? 0.3f : 0.6f));
        paintPairs[kind] = p; return p;
    }

    // the aircraft's glass: armoured, flat and dark from outside, a hard sky reflection on it; the rotor blades in their
    // dark grey-green paint (not the rust of the trucks' trim)
    static Material ArmourGlass() => aGlass ? aGlass : (aGlass = Rp.Lit("armour glass", new Color(0.075f, 0.095f, 0.105f), 0.4f, 0.94f));
    static Material BladeMat() => aBlade ? aBlade : (aBlade = Rp.Lit("rotor blade paint", new Color(0.17f, 0.18f, 0.16f), 0.15f, 0.34f));
    static Material FxMat(ref Material m, string name, Color c)
    {
        if (m) return m;
        m = new Material(Rp.Fx) { name = name }; m.color = c; m.renderQueue = 3100; return m;
    }

    /// <summary>A plate seen from above: an outline in (x, z), "thick" deep, its middle plane at height y; turned by
    /// euler about its own origin (dihedral, sweep).</summary>
    static void Plate(Sculpt s, Vector3 at, Vector3 euler, Vector2[] xz, float thick, float bevel = 0.004f)
    {
        var q = Quaternion.Euler(euler) * Quaternion.Euler(0, 0, 90f);          // the slab's x (its thickness) along y
        var o = new Vector2[xz.Length]; for (int i = 0; i < xz.Length; i++) o[i] = new Vector2(xz[i].y, -xz[i].x);
        s.Home().At(at, q.eulerAngles).Slab(o, thick, bevel, 1); s.Home();
    }
    static Vector2[] XZ(params float[] v) { var r = new Vector2[v.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = new Vector2(v[2 * i], v[2 * i + 1]); return r; }

    /// <summary>The national flag of Libya, small: red, black (twice as deep) and green, the white crescent and star.</summary>
    internal static Material LibyaFlag()
    {
        if (flagMat) return flagMat;
        const int w = 192, h = 96; var px = new Color32[w * h];
        Vector2 cc = new Vector2(w * 0.485f, h * 0.5f), cut = cc + new Vector2(w * 0.035f, 0); float r0 = h * 0.21f, r1 = h * 0.175f;
        Vector2 star = cc + new Vector2(w * 0.075f, 0); float sr = h * 0.095f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y / (float)h; Color c = v > 0.75f ? new Color(0.78f, 0.06f, 0.10f) : v > 0.25f ? new Color(0.03f, 0.03f, 0.03f) : new Color(0.0f, 0.55f, 0.20f);
                var p = new Vector2(x + 0.5f, y + 0.5f);
                bool white = (p - cc).magnitude < r0 && (p - cut).magnitude > r1;
                // a five-pointed star: inside if its polar radius is within the star's outline at that angle
                var d = p - star; float a = Mathf.Atan2(d.y, d.x) - Mathf.PI * 0.5f, seg = Mathf.PI * 2f / 5f;
                float m = Mathf.Repeat(a, seg) / seg; float k = Mathf.Abs(m - 0.5f) * 2f;      // 1 at a point, 0 between
                float lim = Mathf.Lerp(sr * 0.40f, sr, Mathf.Pow(k, 1.6f));
                if (d.magnitude < lim) white = true;
                if (white && v > 0.25f && v < 0.75f) c = new Color(0.95f, 0.95f, 0.93f);
                px[y * w + x] = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), 255);
            }
        var tex = Upload(px, w, h, false, "Libya flag"); tex.wrapMode = TextureWrapMode.Clamp;
        flagMat = Rp.Lit("Libya flag", Color.white, 0f, 0.35f, tex);
        return flagMat;
    }

    /// <summary>A small flag laid flat on a surface: its centre, the outward normal, the way "up" is on it, its width.</summary>
    static void FlagOn(Transform parent, string name, Vector3 at, Vector3 normal, Vector3 up, float width)
    {
        var right = Vector3.Cross(normal, up).normalized; up = Vector3.Cross(right, normal).normalized;
        float hw = width * 0.5f, hh = width * 0.25f; var o = at + normal * 0.006f;
        var mesh = PaneMesh(name, o - right * hw - up * hh, o + right * hw - up * hh, o + right * hw + up * hh, o - right * hw + up * hh);
        var t = Shapes.Part(name, parent, mesh, LibyaFlag());
        var r = t.GetComponent<MeshRenderer>(); if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // =============================================================================================================
    // BTR-90
    // =============================================================================================================
    public const float BtrWheelR = 0.61f, BtrTrack = 1.22f;
    public static readonly float[] BtrAxles = { 2.30f, 0.95f, -0.85f, -2.20f };

    static Vector2[] HullSec(float roofY, float roofX, float sponX, float sponY, float lipY, float lowX, float lowY, float botX, float botY)
        => new[] { new Vector2(-roofX, roofY), new Vector2(roofX, roofY), new Vector2(sponX - 0.04f, sponY), new Vector2(sponX, lipY), new Vector2(lowX, lowY), new Vector2(botX, botY),
                   new Vector2(-botX, botY), new Vector2(-lowX, lowY), new Vector2(-sponX, lipY), new Vector2(-sponX + 0.04f, sponY) };

    public static BtrBuilt Btr(Transform parent)
    {
        var meshy = MeshyBtr(parent); if (meshy != null) return meshy;          // the owner's Meshy BTR (GunFactoryMeshy)
        TechMaterials(); InitPbr();
        var b = new BtrBuilt();
        b.root = new GameObject("BTR-90").transform; b.root.SetParent(parent, false);
        var body = new GameObject("btr body").transform; body.SetParent(b.root, false); b.body = body;

        // ---- the hull: lofted through its cross-sections, from the rear plate to the V of the bow
        Cast(body, "btr hull", tOlive, true, 10, s =>
        {
            s.Loft(new[] { -3.72f, -3.55f, 2.70f, 3.30f, 3.86f }, new[]
            {
                HullSec(1.93f, 1.00f, 1.44f, 1.43f, 1.33f, 1.02f, 1.26f, 0.95f, 0.72f),
                HullSec(1.98f, 1.06f, 1.50f, 1.45f, 1.33f, 1.04f, 1.26f, 0.98f, 0.55f),
                HullSec(1.98f, 1.06f, 1.50f, 1.45f, 1.33f, 1.04f, 1.26f, 0.98f, 0.55f),
                HullSec(1.68f, 1.00f, 1.40f, 1.40f, 1.30f, 1.00f, 1.22f, 0.94f, 0.80f),
                HullSec(1.33f, 0.95f, 1.22f, 1.28f, 1.22f, 0.95f, 1.12f, 0.90f, 1.02f),
            });
        }, default, default, true, 1.6f);

        // ---- the bow: the trim vane folded flat on the upper glacis, the tow hooks, the lamps in their guards
        Cast(body, "btr bow fittings", tOlive, true, 10, s =>
        {
            var g0 = new Vector3(0, 1.88f, 2.88f); var g1 = new Vector3(0, 1.42f, 3.70f); var gd = (g1 - g0).normalized;
            float ang = Mathf.Atan2(g0.y - g1.y, g1.z - g0.z) * Mathf.Rad2Deg;
            s.Home().BoxAt(Vector3.Lerp(g0, g1, 0.55f) + new Vector3(0, 0.05f, 0), new Vector3(ang, 0, 0), new Vector3(1.70f, 0.035f, 0.62f), 0.01f);       // the trim vane
            for (int i = -1; i <= 1; i += 2) s.Home().BoxAt(Vector3.Lerp(g0, g1, 0.55f) + new Vector3(i * 0.70f, 0.09f, 0), new Vector3(ang, 0, 0), new Vector3(0.06f, 0.06f, 0.5f), 0.01f);   // its struts
        }, default, default, true, 1.6f);
        Cast(body, "btr bow steel", tRim, false, 0, s =>
        {
            foreach (int sx in new[] { -1, 1 })
            {
                s.Home().Ring(sx * 0.62f, 1.00f, 3.86f, 0.04f, 3.92f, 0.07f, 3.98f, 0.07f, 4.02f, 0.04f);                                                 // tow hooks
                s.Home().Box(new Vector3(sx * 0.62f, 1.00f, 3.88f), new Vector3(0.10f, 0.16f, 0.08f), 0.01f);
                // the headlamp guards: a bent bar cage
                var c = new Vector3(sx * 1.02f, 1.40f, 3.62f);
                Bar(s, c + new Vector3(-0.13f, -0.08f, 0.10f), c + new Vector3(-0.13f, 0.12f, 0.10f), 0.018f, 0.018f, 0.004f);
                Bar(s, c + new Vector3(0.13f, -0.08f, 0.10f), c + new Vector3(0.13f, 0.12f, 0.10f), 0.018f, 0.018f, 0.004f);
                Bar(s, c + new Vector3(-0.13f, 0.12f, 0.10f), c + new Vector3(0.13f, 0.12f, 0.10f), 0.018f, 0.018f, 0.004f);
                // rear-view mirror on its stalk
                var m0 = new Vector3(sx * 1.10f, 1.78f, 2.95f); var m1 = m0 + new Vector3(sx * 0.32f, 0.22f, 0.20f);
                Bar(s, m0, m1, 0.022f, 0.022f, 0.004f);
                s.Home().BoxAt(m1 + new Vector3(0, 0.08f, 0), new Vector3(0, sx * 18f, 0), new Vector3(0.20f, 0.26f, 0.03f), 0.01f);
            }
        });
        Cast(body, "btr lamps", tLamp, false, 0, s => { foreach (int sx in new[] { -1, 1 }) { s.Home().At(new Vector3(sx * 1.02f, 1.42f, 3.66f)); s.seg = 16; s.Rev(0, 0, -0.05f, 0.085f, 0.03f, 0.085f, 0.05f, 0.07f, 0.055f, 0f); } s.Home(); s.seg = 28; }, default, default, false);
        // the driver's and commander's armoured windows on the upper glacis (shutters raised over them)
        foreach (int sx in new[] { -1, 1 })
        {
            float x0 = sx * 0.12f, x1 = sx * 0.82f;
            var a = new Vector3(x0, 1.62f, 3.25f); var c = new Vector3(x1, 1.86f, 2.92f);
            Shapes.Part("btr window " + (sx < 0 ? "L" : "R"), body, PaneMesh("btr window " + sx, new Vector3(x0, 1.62f, 3.24f), new Vector3(x1, 1.62f, 3.24f), new Vector3(x1, 1.86f, 2.93f), new Vector3(x0, 1.86f, 2.93f)), tGlass);
        }
        Cast(body, "btr shutters", tOlive, true, 10, s =>
        {
            foreach (int sx in new[] { -1, 1 })
            {
                float xm = sx * 0.47f;
                s.Home().BoxAt(new Vector3(xm, 2.04f, 2.84f), new Vector3(-62f, 0, 0), new Vector3(0.76f, 0.03f, 0.34f), 0.008f);              // the shutter, raised
                s.Home().Box(new Vector3(xm, 1.60f, 3.27f), new Vector3(0.78f, 0.035f, 0.05f), 0.008f);                                             // the sill
            }
        }, default, default, true, 1.6f);

        // ---- the roof: hatches, the side door, firing ports, the handrails, stowage, the engine deck
        Cast(body, "btr roof fittings", tOlive, true, 10, s =>
        {
            foreach (int sx in new[] { -1, 1 })
            {
                s.Home().At(new Vector3(sx * 0.48f, 1.98f, 2.30f), new Vector3(-90f, 0, 0)); s.seg = 24; s.Rev(0, 0, 0f, 0.36f, 0.04f, 0.36f, 0.05f, 0.33f, 0.06f, 0f);       // driver / commander hatches
                s.Home().Box(new Vector3(sx * 0.62f, 1.98f + 0.04f, -1.35f), new Vector3(0.62f, 0.05f, 0.80f), 0.012f);                                  // troop roof hatches
                s.Home().Box(new Vector3(sx * 0.62f, 2.03f, -1.35f + 0.36f), new Vector3(0.18f, 0.03f, 0.05f), 0.008f);
                // the side door (BTR-80/90): in the sloping upper side between the second and third axles, upper and lower leaves
                float slope = Mathf.Atan2(1.46f - 1.06f, 1.98f - 1.45f) * Mathf.Rad2Deg;          // the upper side's lean from the vertical
                s.Home().BoxAt(new Vector3(sx * 1.27f, 1.71f, 0.05f), new Vector3(0, 0, sx * slope), new Vector3(0.05f, 0.62f, 0.95f), 0.012f);
                // firing ports along the upper sides: round armoured plugs
                foreach (float z in new[] { 1.55f, -0.95f, -1.75f })
                {
                    var at = new Vector3(sx * 1.26f, 1.72f, z); s.Dome(at, new Vector3(sx, 0.6f, 0).normalized, 0.075f, 0.035f);
                }
                // stowage bins on the sponsons behind the rear wheels
                s.Home().Box(new Vector3(sx * 1.32f, 1.52f, -3.15f), new Vector3(0.30f, 0.26f, 0.62f), 0.015f);
                // exhaust box on the rear flank
                s.Home().Box(new Vector3(sx * 1.36f, 1.62f, -2.60f), new Vector3(0.20f, 0.24f, 0.46f), 0.015f);
            }
            // the engine deck: raised louvred grilles
            s.Home().Box(new Vector3(0, 2.00f, -2.70f), new Vector3(1.40f, 0.05f, 1.40f), 0.012f);
            s.Home().Box(new Vector3(0, 1.95f, -3.62f), new Vector3(1.60f, 0.10f, 0.10f), 0.012f);
            // the water-jet's door on the rear plate
            s.Home().BoxAt(new Vector3(0, 1.08f, -3.77f), new Vector3(-12f, 0, 0), new Vector3(0.62f, 0.52f, 0.04f), 0.012f);
        }, default, default, true, 1.6f);
        Cast(body, "btr louvres", tTrim, false, 0, s =>
        {
            for (int i = 0; i < 9; i++) s.Home().BoxAt(new Vector3(0, 2.035f, -2.15f - i * 0.135f), new Vector3(28f, 0, 0), new Vector3(1.30f, 0.012f, 0.09f), 0.003f);
            foreach (int sx in new[] { -1, 1 }) for (int i = 0; i < 4; i++) s.Home().Box(new Vector3(sx * 1.465f, 1.62f, -2.45f - i * 0.10f), new Vector3(0.012f, 0.18f, 0.05f), 0.003f);
        }, default, default, false);
        Cast(body, "btr rails", tRim, false, 0, s =>
        {
            foreach (int sx in new[] { -1, 1 })
            {
                // the handrails along the roof edges, on their posts
                var a = new Vector3(sx * 1.00f, 2.10f, 1.60f); var c = new Vector3(sx * 1.00f, 2.10f, -3.30f);
                Bar(s, a, c, 0.024f, 0.024f, 0.006f);
                for (float z = 1.6f; z >= -3.3f; z -= 1.22f) Bar(s, new Vector3(sx * 1.00f, 1.98f, z), new Vector3(sx * 1.00f, 2.10f, z), 0.022f, 0.022f, 0.005f);
                // the door's grab handle and hinges
                Bar(s, new Vector3(sx * 1.33f, 1.80f, 0.40f), new Vector3(sx * 1.33f, 1.80f, -0.25f), 0.02f, 0.02f, 0.005f);
                foreach (float z in new[] { 0.48f, -0.38f }) s.Home().Box(new Vector3(sx * 1.29f, 1.70f, z), new Vector3(0.05f, 0.12f, 0.05f), 0.006f);
            }
            // the whip aerials at the back
            foreach (int sx in new[] { -1, 1 }) s.Home().Cyl(new Vector3(sx * 0.85f, 1.98f, -3.25f), new Vector3(sx * 0.95f, 4.40f, -3.55f), 0.008f, 0.001f, 6);
        });

        // ---- the wheels: eight, big chunky cross-country tyres on their hubs (the tyre-pressure line on each)
        var wl = new List<Transform>();
        foreach (float z in BtrAxles) foreach (float sx in new[] { -1f, 1f })
        {
            var piv = new GameObject(sx < 0 ? "wheel L" : "wheel R").transform; piv.SetParent(body, false); piv.localPosition = new Vector3(sx * BtrTrack, BtrWheelR, z);
            var spin = new GameObject("spin").transform; spin.SetParent(piv, false); spin.localRotation = Quaternion.Euler(0, sx < 0 ? -90f : 90f, 0);
            spin.localScale = Vector3.one * (BtrWheelR / 0.398f);
            Cast(spin, "tyre", tRubber, false, 0, Tyre, default, default, false, 0.4f);
            Cast(spin, "btr hub", tOlive, false, 0, s =>
            {
                s.seg = 24; s.Home().Rev(0, 0, -0.10f, 0.22f, 0.08f, 0.22f, 0.10f, 0.20f, 0.11f, 0.12f, 0.15f, 0.08f, 0.16f, 0f);
                for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2; s.Dome(new Vector3(Mathf.Cos(a) * 0.105f, Mathf.Sin(a) * 0.105f, 0.112f), Vector3.forward, 0.012f, 0.014f); }
                s.Home().Cyl(new Vector3(0, 0, 0.15f), new Vector3(0.0f, 0.17f, 0.15f), 0.008f, 0.001f, 6);            // the air line
                s.Home(); s.seg = 28;
            });
            wl.Add(spin);
        }
        b.wheels = wl.ToArray();

        // ---- the turret: the low BPPU module, its 30 mm 2A42, the coaxial PKT, the ATGM tube, smoke tubes, the sights
        b.turret = Shapes.Point("btr turret", body, new Vector3(0, 1.98f, 0.30f));
        Cast(b.turret, "btr turret shell", tOlive, true, 10, s =>
        {
            Vector2[] Sec(float bw, float tw, float h) => new[] { new Vector2(-tw, h), new Vector2(tw, h), new Vector2(bw, h * 0.45f), new Vector2(bw - 0.04f, 0f), new Vector2(-bw + 0.04f, 0f), new Vector2(-bw, h * 0.45f) };
            s.Home().Loft(new[] { -1.00f, -0.85f, 0.55f, 0.92f }, new[] { Sec(0.66f, 0.54f, 0.40f), Sec(0.80f, 0.64f, 0.46f), Sec(0.84f, 0.64f, 0.48f), Sec(0.58f, 0.38f, 0.30f) });
            s.Home().At(new Vector3(0, 0, 0), new Vector3(-90f, 0, 0)); s.seg = 32; s.Rev(0, 0, -0.06f, 0.92f, 0.0f, 0.92f, 0.02f, 0.86f, 0.03f, 0f);       // the ring collar
            s.Home().At(new Vector3(-0.30f, 0.46f, -0.30f), new Vector3(-90f, 0, 0)); s.seg = 20; s.Rev(0, 0, 0f, 0.27f, 0.05f, 0.27f, 0.06f, 0.24f, 0.07f, 0f);   // gunner's hatch
            s.Home().Box(new Vector3(0.34f, 0.56f, 0.10f), new Vector3(0.30f, 0.20f, 0.34f), 0.012f);               // the sight's armoured box
            s.Home().Box(new Vector3(-0.38f, 0.53f, 0.42f), new Vector3(0.16f, 0.16f, 0.20f), 0.010f);              // commander's periscope head
            s.Home().Box(new Vector3(0, 0.22f, -1.08f), new Vector3(1.10f, 0.30f, 0.20f), 0.012f);                   // the bustle box
            s.Home(); s.seg = 28;
        }, default, default, true, 1.6f);
        Cast(b.turret, "btr turret glass", tGlass, false, 0, s =>
        {
            s.Home().Box(new Vector3(0.34f, 0.57f, 0.275f), new Vector3(0.22f, 0.10f, 0.012f), 0.003f);
            s.Home().Box(new Vector3(-0.38f, 0.54f, 0.525f), new Vector3(0.11f, 0.07f, 0.012f), 0.003f);
        }, default, default, false);
        // smoke dischargers: three tubes each side, splayed forward and up
        Cast(b.turret, "btr smoke tubes", tTrim, false, 0, s =>
        {
            foreach (int sx in new[] { -1, 1 })
                for (int i = 0; i < 3; i++)
                {
                    var at = new Vector3(sx * (0.70f - i * 0.02f), 0.30f + i * 0.08f, 0.40f - i * 0.05f);
                    var dir = Quaternion.Euler(-25f - i * 8f, sx * (28f + i * 6f), 0) * Vector3.forward;
                    s.Home().Cyl(at - dir * 0.08f, at + dir * 0.18f, 0.042f, 0.004f, 12);
                }
        }, default, default, false);
        // the ATGM: a launch tube on its bracket on the turret's left flank
        Cast(b.turret, "btr atgm", tOlive, false, 0, s =>
        {
            s.Home().Cyl(new Vector3(-0.92f, 0.46f, -0.55f), new Vector3(-0.92f, 0.46f, 0.70f), 0.085f, 0.008f, 18);
            s.Home().Box(new Vector3(-0.84f, 0.34f, 0.05f), new Vector3(0.12f, 0.12f, 0.24f), 0.01f);
            s.Home().Cyl(new Vector3(-0.92f, 0.46f, 0.70f), new Vector3(-0.92f, 0.46f, 0.74f), 0.095f, 0.004f, 18);
        });
        b.cradle = Shapes.Point("btr gun cradle", b.turret, new Vector3(0.06f, 0.26f, 0.80f));
        Cast(b.cradle, "btr 2a42", mSteel, false, 0, s =>
        {
            s.Home().Box(new Vector3(0, 0, 0.05f), new Vector3(0.36f, 0.26f, 0.26f), 0.012f);                       // the mantlet
            s.Home().At(new Vector3(0, 0, 0.17f)); s.seg = 18;
            // the barrel: a thicker jacket at the breech, the long thin tube, the slotted sleeve near the muzzle
            s.Rev(0, 0, 0f, 0.065f, 0.30f, 0.060f, 0.34f, 0.048f, 2.30f, 0.042f, 2.34f, 0.050f, 2.62f, 0.050f, 2.66f, 0.040f, 2.84f, 0.040f, 2.86f, 0f);
            s.Home();
            for (int i = 0; i < 6; i++) { float a = i / 6f * 360f; s.BoxAt(new Vector3(0, 0, 0.17f + 2.48f) + Quaternion.Euler(0, 0, a) * new Vector3(0.050f, 0, 0), new Vector3(0, 0, a), new Vector3(0.006f, 0.022f, 0.16f), 0.002f); }
            s.Home().Cyl(new Vector3(0.17f, -0.02f, 0.10f), new Vector3(0.17f, -0.02f, 0.72f), 0.016f, 0.002f, 10);   // the coaxial PKT
            s.Home(); s.seg = 28;
        });
        Cast(b.cradle, "btr bores", mBore, false, 0, s => { s.Home().At(new Vector3(0, 0, 3.0f)); s.seg = 12; s.Rev(0, 0, -0.02f, 0.016f, 0.012f, 0.016f, 0.013f, 0f); s.Home(); s.seg = 28; }, default, default, false);
        b.muzzle = Shapes.Point("btr muzzle", b.cradle, new Vector3(0, 0, 3.05f));
        b.coax = Shapes.Point("btr coax muzzle", b.cradle, new Vector3(0.17f, -0.02f, 0.75f));
        b.eye = Shapes.Point("btr sight", b.turret, new Vector3(0.34f, 0.60f, 0.30f));
        b.doorL = Shapes.Point("btr door L", body, new Vector3(-1.95f, 0f, 0.05f));
        b.doorR = Shapes.Point("btr door R", body, new Vector3(1.95f, 0f, 0.05f));
        b.exhaust = Shapes.Point("btr exhaust", body, new Vector3(1.48f, 1.62f, -2.60f));
        return b;
    }

    // =============================================================================================================
    // Mi-24 / Mi-35
    // =============================================================================================================
    public static HeliBuilt Mi24(Transform parent)
    {
        TechMaterials(); InitPbr();
        var b = new HeliBuilt();
        b.root = new GameObject("Mi-24").transform; b.root.SetParent(parent, false);
        var r = b.root;
        // ---- the fuselage: the nose with the gunner, the raised pilot's station, the cabin, the long boom
        Cast(r, "mi24 fuselage", tOlive, true, 12, s =>
        {
            var zs = new[] { 8.30f, 8.05f, 7.40f, 6.40f, 5.20f, 3.80f, 0.40f, -1.60f, -3.20f, -6.00f, -9.40f, -10.40f };
            var sec = new[]
            {
                Sculpt.Oval(0, 1.05f, 0.12f, 0.12f), Sculpt.Oval(0, 1.08f, 0.42f, 0.38f), Sculpt.Oval(0, 1.18f, 0.66f, 0.58f), Sculpt.Oval(0, 1.38f, 0.82f, 0.80f),
                Sculpt.Oval(0, 1.70f, 0.94f, 1.12f), Sculpt.Oval(0, 1.82f, 1.00f, 1.24f), Sculpt.Oval(0, 1.84f, 1.00f, 1.25f), Sculpt.Oval(0, 2.00f, 0.86f, 1.02f),
                Sculpt.Oval(0, 2.22f, 0.54f, 0.66f), Sculpt.Oval(0, 2.36f, 0.40f, 0.46f), Sculpt.Oval(0, 2.50f, 0.30f, 0.34f), Sculpt.Oval(0, 2.56f, 0.22f, 0.26f),
            };
            s.Loft(zs, sec);
            // the engine nacelles on the roof, the gearbox fairing between them
            foreach (int sx in new[] { -1, 1 })
                s.Loft(new[] { -1.20f, -0.80f, 2.90f, 3.60f }, new[] { Sculpt.Oval(sx * 0.56f, 3.00f, 0.30f, 0.30f), Sculpt.Oval(sx * 0.56f, 3.02f, 0.44f, 0.44f), Sculpt.Oval(sx * 0.56f, 3.02f, 0.44f, 0.44f), Sculpt.Oval(sx * 0.56f, 3.00f, 0.38f, 0.38f) }, true, false);
            s.Loft(new[] { -1.60f, -0.40f, 1.60f, 2.60f }, new[] { Sculpt.Oval(0, 2.90f, 0.20f, 0.26f), Sculpt.Oval(0, 3.08f, 0.40f, 0.44f), Sculpt.Oval(0, 3.12f, 0.42f, 0.46f), Sculpt.Oval(0, 2.98f, 0.26f, 0.30f) });
            // the fin: swept back, the tail rotor on its left; the tailplanes
            s.Home().Slab(P(-9.20f, 2.30f, -10.70f, 4.55f, -11.30f, 4.70f, -11.15f, 2.30f, -10.30f, 2.10f), 0.16f, 0.03f, 2);
            foreach (int sx in new[] { -1, 1 }) Plate(s, new Vector3(sx * 0.25f, 2.42f, -8.60f), new Vector3(0, 0, 0), XZ(0, 0.25f, sx * 1.55f, -0.15f, sx * 1.55f, -0.65f, 0, -0.75f), 0.07f, 0.01f);
            // the stub wings with their anhedral
            foreach (int sx in new[] { -1, 1 }) Plate(s, new Vector3(sx * 0.85f, 1.60f, 1.60f), new Vector3(0, 0, sx * 12f), XZ(0, 0.90f, sx * 2.45f, 0.55f, sx * 2.45f, -0.30f, 0, -0.95f), 0.18f, 0.03f);
        }, default, default, true, 2.2f);
        // the engines' intakes (dark rings) and the exhausts turned out to the sides
        Cast(r, "mi24 intakes", tTrim, false, 0, s =>
        {
            foreach (int sx in new[] { -1, 1 })
            {
                s.Home().At(new Vector3(sx * 0.56f, 3.00f, 3.60f)); s.seg = 20; s.Ring(0, 0, -0.02f, 0.30f, 0.04f, 0.38f, 0.06f, 0.38f);
                s.Home().At(new Vector3(sx * 0.56f, 3.00f, 3.50f)); s.Rev(0, 0, -0.05f, 0.30f, 0.0f, 0.12f, 0.02f, 0f);                          // the dust filter / spinner
                s.Home().At(new Vector3(sx * 0.95f, 2.95f, -1.05f), new Vector3(0, sx * 55f, 0)); s.Rev(0, 0, -0.30f, 0.26f, 0.30f, 0.30f, 0.32f, 0.22f);  // the exhaust
            }
            s.Home(); s.seg = 28;
        }, default, default, false);
        // the canopies: the gunner's bubble in front and below, the pilot's behind and higher
        Cast(r, "mi24 canopies", ArmourGlass(), false, 0, s =>
        {
            s.Loft(new[] { 6.55f, 6.90f, 7.40f, 7.75f }, new[] { HalfOval(0, 1.80f, 0.55f, 0.20f), HalfOval(0, 1.78f, 0.60f, 0.58f), HalfOval(0, 1.68f, 0.56f, 0.52f), HalfOval(0, 1.52f, 0.40f, 0.30f) });
            s.Loft(new[] { 4.95f, 5.35f, 6.05f, 6.45f }, new[] { HalfOval(0, 2.70f, 0.55f, 0.30f), HalfOval(0, 2.62f, 0.66f, 0.62f), HalfOval(0, 2.50f, 0.64f, 0.58f), HalfOval(0, 2.28f, 0.52f, 0.38f) });
        }, default, default, false);
        Cast(r, "mi24 frames", tOlive, false, 0, s =>
        {
            // a frame round each canopy at every station, and along its top: the Hind's flat armoured panes in their frames
            void Band(float z, float y, float rx, float ry) { s.Home().Loft(new[] { z - 0.03f, z + 0.03f }, new[] { HalfOval(0, y, rx + 0.018f, ry + 0.018f), HalfOval(0, y, rx + 0.018f, ry + 0.018f) }); }
            Band(6.62f, 1.80f, 0.56f, 0.28f); Band(6.98f, 1.79f, 0.60f, 0.58f); Band(7.40f, 1.68f, 0.56f, 0.52f); Band(7.70f, 1.54f, 0.43f, 0.33f);
            Band(5.02f, 2.69f, 0.56f, 0.36f); Band(5.40f, 2.62f, 0.66f, 0.62f); Band(5.75f, 2.57f, 0.66f, 0.61f); Band(6.05f, 2.50f, 0.64f, 0.58f); Band(6.40f, 2.30f, 0.54f, 0.40f);
            s.Home().Box(new Vector3(0, 2.38f, 7.15f), new Vector3(0.05f, 0.03f, 1.05f), 0.01f);
            s.Home().Box(new Vector3(0, 3.25f, 5.70f), new Vector3(0.05f, 0.03f, 1.30f), 0.01f);
            s.Home().Cyl(new Vector3(0.35f, 1.10f, 8.10f), new Vector3(0.35f, 1.10f, 9.40f), 0.02f, 0.003f, 8);         // the air-data probe
            // the wingtip rails and the pylons under the wings
            foreach (int sx in new[] { -1, 1 })
            {
                s.Home().Box(new Vector3(sx * 3.25f, 1.08f, 1.50f), new Vector3(0.12f, 0.40f, 1.40f), 0.02f);
                s.Home().Box(new Vector3(sx * 2.10f, 1.18f, 1.55f), new Vector3(0.10f, 0.30f, 0.90f), 0.02f);
            }
        }, default, default, true, 2.2f);
        // the rocket pods: B-8V20, one under each wing, the honeycomb of tubes in its blunt nose
        var pods = new List<Transform>();
        foreach (int sx in new[] { -1, 1 })
        {
            var pod = Shapes.Point(sx < 0 ? "pod L" : "pod R", r, new Vector3(sx * 2.10f, 0.78f, 1.55f));
            Cast(pod, "mi24 pod", tOlive, false, 0, s => { s.Home().seg = 20; s.Rev(0, 0, -1.05f, 0f, -0.95f, 0.20f, -0.80f, 0.27f, 0.85f, 0.27f, 0.90f, 0.25f); s.Home(); s.seg = 28; });
            Cast(pod, "mi24 pod face", tTrim, false, 0, s =>
            {
                s.Home().At(new Vector3(0, 0, 0.90f)); s.seg = 20; s.Rev(0, 0, -0.01f, 0.25f, 0.005f, 0.25f, 0.006f, 0f); s.Home();
                for (int i = 0; i < 20; i++) { float a = i / 20f * Mathf.PI * 2, rr = i < 8 ? 0.08f : 0.18f; if (i < 8) a = i / 8f * Mathf.PI * 2; else a = (i - 8) / 12f * Mathf.PI * 2; s.Dome(new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0.91f), Vector3.forward, 0.03f, 0.008f); }
                s.Home(); s.seg = 28;
            }, default, default, false);
            pods.Add(pod);
        }
        b.pods = pods.ToArray();
        // the nose turret: the four-barrelled 12.7 mm gun in its ball under the gunner
        b.gunYaw = Shapes.Point("mi24 gun yaw", r, new Vector3(0, 0.70f, 7.55f));
        b.gunPitch = Shapes.Point("mi24 gun pitch", b.gunYaw, Vector3.zero);
        Cast(b.gunYaw, "mi24 turret ball", tOlive, false, 0, s => { s.Home().At(Vector3.zero, new Vector3(-90f, 0, 0)); s.seg = 20; s.Rev(0, 0, -0.05f, 0.30f, 0.15f, 0.26f, 0.25f, 0f); s.Home(); s.seg = 28; });
        Cast(b.gunPitch, "mi24 gun", mSteel, false, 0, s =>
        {
            s.Home().Box(new Vector3(0, -0.05f, 0.10f), new Vector3(0.16f, 0.16f, 0.34f), 0.01f);
            for (int i = 0; i < 4; i++) { float a = i / 4f * Mathf.PI * 2 + Mathf.PI / 4; var o = new Vector3(Mathf.Cos(a) * 0.035f, -0.05f + Mathf.Sin(a) * 0.035f, 0); s.Home().Cyl(o + new Vector3(0, 0, 0.2f), o + new Vector3(0, 0, 1.15f), 0.014f, 0.002f, 8); }
            s.Home().Cyl(new Vector3(0, -0.05f, 1.05f), new Vector3(0, -0.05f, 1.10f), 0.06f, 0.004f, 12);
        });
        b.gunMuzzle = Shapes.Point("mi24 muzzle", b.gunPitch, new Vector3(0, -0.05f, 1.18f));
        // the main rotor: the hub on its mast and five long blades, with a faint disc for the blur; the tail rotor
        b.rotor = Shapes.Point("mi24 rotor", r, new Vector3(0, 3.75f, 0.55f));
        Cast(b.rotor, "mi24 hub", mSteel, false, 0, s =>
        {
            s.Home().Cyl(new Vector3(0, -0.45f, 0), new Vector3(0, 0.05f, 0), 0.14f, 0.01f, 16);
            s.Home().At(Vector3.zero, new Vector3(-90f, 0, 0)); s.seg = 20; s.Rev(0, 0, -0.10f, 0.42f, 0.08f, 0.42f, 0.14f, 0.20f, 0.18f, 0f); s.Home(); s.seg = 28;
        });
        Cast(b.rotor, "mi24 blades", BladeMat(), false, 0, s =>
        {
            for (int i = 0; i < 5; i++) Plate(s, Vector3.zero, new Vector3(0, i * 72f, -2f), XZ(0.35f, 0.17f, 8.65f, 0.17f, 8.65f, -0.30f, 0.35f, -0.30f), 0.05f, 0.012f);
        }, default, default, false);
        b.blur = Shapes.Point("mi24 rotor blur", b.rotor, Vector3.zero);
        Cast(b.blur, "mi24 disc", FxMat(ref fxDisc, "Rotor blur", new Color(0.08f, 0.08f, 0.07f, 0.09f)), false, 0, s => { s.Home().At(Vector3.zero, new Vector3(-90f, 0, 0)); s.seg = 40; s.Rev(0, 0, 0f, 8.6f, 0.01f, 8.6f, 0.02f, 0f); s.Home(); s.seg = 28; }, default, default, false);
        b.tailRotor = Shapes.Point("mi24 tail rotor", r, new Vector3(-0.22f, 3.90f, -10.95f));
        Cast(b.tailRotor, "mi24 tail blades", BladeMat(), false, 0, s =>
        {
            for (int i = 0; i < 3; i++) { var q = Quaternion.Euler(i * 120f, 0, 0); s.Home().BoxAt(q * new Vector3(0, 0.98f, 0), new Vector3(i * 120f, 0, 0), new Vector3(0.04f, 1.90f, 0.26f), 0.01f); }
            s.Home().Cyl(new Vector3(0.05f, 0, 0), new Vector3(-0.12f, 0, 0), 0.10f, 0.01f, 12);
        }, default, default, false);
        // the flag on each side of the boom, the red star of an old Soviet build painted out long ago
        foreach (int sx in new[] { -1, 1 }) FlagOn(r, "mi24 flag " + sx, new Vector3(sx * 0.44f, 2.36f, -5.70f), new Vector3(sx, 0, 0), Vector3.up, 0.62f);
        return b;
    }

    static Vector2[] HalfOval(float x, float y, float rx, float ry, int n = 12)
    {
        // the upper half and a flat bottom: a canopy's section
        var r = new Vector2[n + 2];
        for (int i = 0; i <= n; i++) { float a = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, i / (float)n); r[i] = new Vector2(x + Mathf.Sin(a) * rx, y + Mathf.Cos(a) * ry * 0.999f); }
        r[n + 1] = new Vector2(x, y - 0.02f);
        // make it go round: from the left, over the top, to the right, back along the bottom
        var o = new Vector2[n + 2]; for (int i = 0; i <= n; i++) o[i] = r[i]; o[n + 1] = r[n + 1];
        return o;
    }

    // =============================================================================================================
    // MiG-23
    // =============================================================================================================
    public static JetBuilt MiG23(Transform parent)
    {
        TechMaterials(); InitPbr();
        var b = new JetBuilt();
        b.root = new GameObject("MiG-23").transform; b.root.SetParent(parent, false);
        var r = b.root;
        Cast(r, "mig fuselage", tOlive, true, 11, s =>
        {
            var zs = new[] { 8.40f, 7.60f, 6.20f, 4.80f, 3.20f, 0.00f, -3.40f, -6.00f, -7.30f };
            var sec = new[]
            {
                Sculpt.Oval(0, 0.05f, 0.04f, 0.04f), Sculpt.Oval(0, 0.08f, 0.30f, 0.30f), Sculpt.Oval(0, 0.12f, 0.48f, 0.52f), Sculpt.Oval(0, 0.16f, 0.56f, 0.66f),
                Sculpt.Oval(0, 0.12f, 0.70f, 0.74f), Sculpt.Oval(0, 0.06f, 0.78f, 0.76f), Sculpt.Oval(0, 0.04f, 0.72f, 0.70f), Sculpt.Oval(0, 0.04f, 0.62f, 0.62f), Sculpt.Oval(0, 0.04f, 0.56f, 0.56f),
            };
            s.Loft(zs, sec);
            // the dorsal spine from the canopy back to the fin
            s.Loft(new[] { 3.30f, 1.00f, -3.00f, -4.60f }, new[] { Sculpt.Oval(0, 0.62f, 0.10f, 0.08f), Sculpt.Oval(0, 0.78f, 0.28f, 0.16f), Sculpt.Oval(0, 0.80f, 0.26f, 0.15f), Sculpt.Oval(0, 0.74f, 0.10f, 0.08f) });
            // the box intakes: slab-sided, raked, standing off the fuselage on the splitter plates
            foreach (int sx in new[] { -1, 1 })
            {
                Vector2[] Box(float cx, float cy, float w, float h) => new[] { new Vector2(cx - w, cy + h), new Vector2(cx + w, cy + h), new Vector2(cx + w, cy - h), new Vector2(cx - w, cy - h) };
                s.Loft(new[] { 3.90f, 2.80f, 0.00f, -2.60f }, new[] { Box(sx * 1.02f, 0.02f, 0.30f, 0.52f), Box(sx * 1.00f, 0.02f, 0.30f, 0.52f), Box(sx * 0.92f, 0.00f, 0.28f, 0.48f), Box(sx * 0.70f, 0.00f, 0.12f, 0.36f) });
                s.Home().Box(new Vector3(sx * 0.66f, 0.02f, 3.70f), new Vector3(0.03f, 1.10f, 0.60f), 0.008f);                   // the splitter plate
            }
            // the fixed wing gloves and the wings, swept right back for the dive
            foreach (int sx in new[] { -1, 1 })
            {
                Plate(s, new Vector3(0, 0.00f, 0), Vector3.zero, XZ(sx * 0.80f, 2.80f, sx * 2.30f, 1.00f, sx * 2.30f, -0.20f, sx * 0.80f, -0.40f), 0.14f, 0.02f);
                Plate(s, new Vector3(0, -0.01f, 0), new Vector3(0, 0, -sx * 3f), XZ(sx * 2.10f, 0.90f, sx * 3.85f, -2.80f, sx * 3.85f, -3.60f, sx * 2.10f, -1.20f), 0.10f, 0.02f);
                // the tailplanes
                Plate(s, new Vector3(0, 0.05f, 0), new Vector3(0, 0, -sx * 4f), XZ(sx * 0.55f, -4.70f, sx * 2.70f, -6.70f, sx * 2.70f, -7.30f, sx * 0.55f, -7.10f), 0.08f, 0.015f);
            }
            // the big fin with its dorsal fillet, and the ventral fin under the tail
            s.Home().Slab(P(-2.20f, 0.70f, -4.60f, 1.30f, -6.70f, 3.30f, -7.60f, 3.35f, -7.45f, 0.40f, -4.60f, 0.40f), 0.12f, 0.02f, 2);
            s.Home().Slab(P(-5.10f, -0.50f, -6.40f, -1.25f, -7.10f, -1.25f, -6.90f, -0.45f), 0.08f, 0.015f, 2);
        }, default, default, true, 2.4f);
        Cast(r, "mig dark", tTrim, false, 0, s =>
        {
            // the intake mouths
            foreach (int sx in new[] { -1, 1 }) s.Home().Box(new Vector3(sx * 1.02f, 0.02f, 3.91f), new Vector3(0.54f, 0.98f, 0.02f), 0.004f);
            // the nose's radome tip and the pitot
            s.Home().Cyl(new Vector3(0, 0.05f, 8.30f), new Vector3(0, 0.05f, 9.60f), 0.018f, 0.002f, 8);
            // the nozzle: the afterburner's petals
            s.Home().At(new Vector3(0, 0.04f, -7.30f)); s.seg = 24; s.Ring(0, 0, 0.0f, 0.56f, -0.55f, 0.50f, -0.60f, 0.46f, -0.05f, 0.44f); s.Home(); s.seg = 28;
        }, default, default, false);
        Cast(r, "mig canopy", ArmourGlass(), false, 0, s =>
        {
            s.Loft(new[] { 3.40f, 3.90f, 4.60f, 5.30f }, new[] { HalfOval(0, 0.55f, 0.40f, 0.12f), HalfOval(0, 0.55f, 0.44f, 0.40f), HalfOval(0, 0.52f, 0.44f, 0.42f), HalfOval(0, 0.50f, 0.32f, 0.18f) });
        }, default, default, false);
        b.pilot = Shapes.Point("mig pilot", r, new Vector3(0, 0.62f, 4.25f));
        Cast(b.pilot, "mig helmet", tTrim, false, 0, s => { s.Home().Dome(Vector3.zero, Vector3.up, 0.15f, 0.20f); s.Home().Box(new Vector3(0, -0.25f, -0.05f), new Vector3(0.36f, 0.30f, 0.30f), 0.05f); });
        // the afterburner flame and the vapour cone the dive throws round it at the sound barrier
        b.burner = Shapes.Point("mig burner", r, new Vector3(0, 0.04f, -7.85f));
        Cast(b.burner, "mig flame", FxMat(ref fxFlame, "Afterburner", new Color(1f, 0.52f, 0.20f, 0.26f)), false, 0, s => { s.Home().At(Vector3.zero, new Vector3(0, 180f, 0)); s.seg = 20; s.Rev(0, 0, 0f, 0.40f, 0.9f, 0.33f, 2.2f, 0.16f, 3.0f, 0f); s.Home(); s.seg = 28; }, default, default, false);
        Cast(b.burner, "mig flame core", FxMat(ref fxCore, "Afterburner core", new Color(1f, 0.86f, 0.62f, 0.55f)), false, 0, s =>
        {
            s.Home().At(Vector3.zero, new Vector3(0, 180f, 0)); s.seg = 16;
            s.Rev(0, 0, 0f, 0.30f, 0.35f, 0.22f, 1.1f, 0.08f, 1.5f, 0f);
            for (int k = 0; k < 3; k++) { float z = 0.55f + k * 0.42f, rr = 0.15f - k * 0.035f; s.Rev(0, 0, z - 0.12f, 0.02f, z, rr, z + 0.12f, 0.02f); }      // the shock diamonds
            s.Home(); s.seg = 28;
        }, default, default, false);
        b.vapour = Shapes.Point("mig vapour", r, new Vector3(0, 0.05f, -1.0f));
        Cast(b.vapour, "mig vapour cone", FxMat(ref fxWhite, "Vapour cone", new Color(0.95f, 0.96f, 1f, 0.11f)), false, 0, s => { s.Home(); s.seg = 32; s.Rev(0, 0, 1.8f, 0.75f, 1.0f, 1.6f, 0.0f, 2.3f, -1.2f, 2.9f, -1.8f, 3.0f); s.Home(); s.seg = 28; }, default, default, false);
        b.vapour.gameObject.SetActive(false);
        // four bombs under the belly and the gloves, on their racks
        var bombs = new List<Transform>();
        foreach (var at in new[] { new Vector3(-0.42f, -0.82f, 0.6f), new Vector3(0.42f, -0.82f, 0.6f), new Vector3(-1.55f, -0.42f, 0.9f), new Vector3(1.55f, -0.42f, 0.9f) })
        {
            var bomb = Shapes.Point("bomb", r, at);
            Cast(bomb, "fab 500", tOlive, false, 0, s =>
            {
                s.Home().seg = 18; s.Rev(0, 0, -1.10f, 0.10f, -0.80f, 0.20f, 0.40f, 0.23f, 0.80f, 0.17f, 1.05f, 0f);
                for (int i = 0; i < 4; i++) { float a = i * 90f + 45f; s.Home().BoxAt(Quaternion.Euler(0, 0, a) * new Vector3(0.16f, 0, 0) + new Vector3(0, 0, -1.00f), new Vector3(0, 0, a), new Vector3(0.24f, 0.012f, 0.32f), 0.004f); }
                s.Home().Box(new Vector3(0, 0.26f, 0.1f), new Vector3(0.06f, 0.08f, 0.6f), 0.01f);
                s.Home(); s.seg = 28;
            });
            bombs.Add(bomb);
        }
        b.bombs = bombs.ToArray();
        // the flag on both faces of the fin
        foreach (int sx in new[] { -1, 1 }) FlagOn(r, "mig flag " + sx, new Vector3(sx * 0.07f, 1.95f, -6.25f), new Vector3(sx, 0, 0), Vector3.up, 0.70f);
        return b;
    }
}
