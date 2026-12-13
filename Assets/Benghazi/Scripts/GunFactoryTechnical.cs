using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The technical, built like the guns are (GunSculpt.cs): every panel a bevelled plate or a chamfered box whose
// edges are rounded by smooth normals inside the crease angle, turned parts on a lathe, real open window frames
// with glass in them (and a cab you can see into: dashboard, seats, a steering wheel, the driver), treaded tyres
// on pressed-steel wheels, a bull bar, mirrors, lamps, the chassis under it.
// The paint is a PBR set made here: the colour scheme (desert camouflage, white gone to rust, dusty tan, faded
// olive) under the dust of the Libyan coast road, thick low down and over the wheels and running down from the
// windows in streaks, lighter on the roof and the bonnet; satin where it is clean, matt where it is dusty, scratched
// to bare steel here and there; the sharp edges chipped.
// The ZU-23-2 the same way: two 23 mm barrels stepped and tapered on the lathe with their slotted flash hiders,
// two receivers, the ammunition boxes outboard, the gunner's seat, his handwheels and the sight, an armour plate.
// Carrier space: +Z forward, origin on the road under the middle of the truck (wheelbase 3.1 m, 1.8 m wide).
public static partial class GunFactory
{
    static readonly Dictionary<string, Mesh> techMesh = new Dictionary<string, Mesh>();
    static Material[] tPaintSide, tPaintTop;
    static Material tGlass, tRubber, tRim, tTrim, tLamp, tTail, tAmber, tSeat, tDash, tUnder, tOlive, tOliveTop, tShield;
    static MeshPlan tPlan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetTechnical()
    {
        grime = null; techMesh.Clear(); tPaintSide = tPaintTop = null; tPlan = null;
        tGlass = tRubber = tRim = tTrim = tLamp = tTail = tAmber = tSeat = tDash = tUnder = tOlive = tOliveTop = tShield = null;
    }

    // ---------------------------------------------------------------------------------------------------------
    // textures
    // ---------------------------------------------------------------------------------------------------------
    static readonly Color Dust = new Color(0.74f, 0.64f, 0.50f);

    // kind: 0 desert camouflage, 1 white gone to rust, 2 dusty tan, 3 faded olive. side: a 3 m x 2 m sheet whose
    // rows are the height above the road (the dust rises from the bottom); top: a tile for roofs and bonnets
    static TexData VehiclePaint(int kind, bool side, int seed)
    {
        int w = side ? 1024 : 512, h = side ? 512 : 512; var rnd = new System.Random(seed);
        // isotropic cells: side sheet is 3 m x 2 m, the top tile 2 m x 2 m
        int Cy(int cx) => side ? Mathf.Max(1, cx * 2 / 3) : cx;
        var camoA = Fbm(w, h, 6, Cy(6), 3, 0.5f, 2.4f, rnd); var camoB = Fbm(w, h, 8, Cy(8), 3, 0.5f, 2.4f, rnd);
        var grain = Fbm(w, h, 96, Cy(96), 2, 0.5f, 1.3f, rnd); var dustN = Fbm(w, h, 14, Cy(14), 4, 0.62f, 1.7f, rnd);
        var streak = Fbm(w, h, 150, side ? 3 : 150, 2, 0.5f, 2.0f, rnd);
        var dents = Fbm(w, h, 10, Cy(10), 2, 0.5f, 1.4f, rnd);
        var rustN = Fbm(w, h, 24, Cy(24), 3, 0.55f, 2.2f, rnd);
        var scr = new float[w * h]; Scratches(scr, w, h, side ? 140 : 60, 6, 60, 0.7f, 0.5f, rnd);
        var chip = new float[w * h]; Dots(chip, w, h, side ? 260 : 90, 2.2f, rnd);
        var d = new TexData { w = w, h = h, albedo = new Color32[w * h], normal = null, ms = new Color32[w * h] }; var hgt = new float[w * h];
        for (int y = 0, i = 0; y < h; y++)
        {
            float height = side ? y / (h - 1f) * 2f : 1.3f;            // metres above the road
            for (int x = 0; x < w; x++, i++)
            {
                float a = SS(0.58f, 0.64f, camoA[i]), b = SS(0.62f, 0.68f, camoB[i]); Color c;
                switch (kind)
                {
                    case 0: c = Color.Lerp(Color.Lerp(new Color(0.69f, 0.59f, 0.43f), new Color(0.37f, 0.28f, 0.18f), a), new Color(0.35f, 0.36f, 0.23f), b * (1 - a)); break;
                    case 1:
                    {
                        float rust = SS(0.62f, 0.75f, rustN[i] + (side ? SS(0.9f, 0.3f, height) * 0.25f : 0.05f));
                        c = Color.Lerp(new Color(0.80f, 0.79f, 0.74f), Color.Lerp(new Color(0.50f, 0.27f, 0.13f), new Color(0.30f, 0.16f, 0.08f), rustN[i]), rust); break;
                    }
                    case 2: c = Color.Lerp(new Color(0.62f, 0.52f, 0.37f), new Color(0.55f, 0.45f, 0.32f), dents[i]); break;
                    // the parked cars of the city (GunFactorySaloon): white, silver, navy, maroon, beige, a faded red
                    case 4: c = new Color(0.80f, 0.79f, 0.75f); break;
                    case 5: c = new Color(0.56f, 0.57f, 0.57f); break;
                    case 6: c = new Color(0.10f, 0.14f, 0.23f); break;
                    case 7: c = new Color(0.33f, 0.07f, 0.07f); break;
                    case 8: c = new Color(0.66f, 0.60f, 0.47f); break;
                    case 9: c = new Color(0.56f, 0.16f, 0.10f); break;
                    // the BTR of the owner's photographs: a pale khaki-sand, big soft blotches of olive and of a darker green
                    case 10: c = Color.Lerp(Color.Lerp(new Color(0.63f, 0.60f, 0.44f), new Color(0.40f, 0.43f, 0.27f), a), new Color(0.24f, 0.29f, 0.18f), b * (1 - a * 0.5f)); break;
                    // the Libyan MiG-23: sand, a mid green and a dark olive-brown in hard-edged bands
                    case 11: { float ha = SS(0.585f, 0.60f, camoA[i]), hb = SS(0.625f, 0.64f, camoB[i]); c = Color.Lerp(Color.Lerp(new Color(0.78f, 0.69f, 0.50f), new Color(0.44f, 0.48f, 0.28f), ha), new Color(0.33f, 0.32f, 0.21f), hb * (1 - ha)); break; }
                    // the Libyan Mi-24/35: sand and a dark olive in big soft-edged patches
                    case 12: c = Color.Lerp(new Color(0.74f, 0.64f, 0.44f), new Color(0.33f, 0.35f, 0.21f), SS(0.56f, 0.62f, camoA[i])); break;
                    // the aircraft's undersides: a pale sky blue
                    case 13: c = new Color(0.55f, 0.66f, 0.74f); break;
                    default: c = Color.Lerp(new Color(0.36f, 0.35f, 0.25f), new Color(0.30f, 0.30f, 0.21f), a); break;
                }
                c *= 0.9f + 0.2f * grain[i];
                // the dust: heavy low down, in streaks running down from the window line, in drifts on the flat
                float dust = side ? SS(1.25f, 0.25f, height) * 0.62f + 0.22f * dustN[i] + (kind >= 4 && kind <= 9 ? 0.07f : 0.22f) * streak[i] * SS(1.75f, 0.9f, height)      // a parked car's runs are faint (strong ones read as wood grain)
                                  : 0.32f + 0.42f * dustN[i] + 0.12f * streak[i];
                dust = Mathf.Clamp01((dust - 0.12f) * 1.15f);
                if (kind >= 11) dust *= 0.12f; else if (kind == 10) dust *= 0.7f;          // aircraft are not driven through the sand
                var dc = Dust * (0.9f + 0.18f * grain[i]);
                c = Color.Lerp(c, dc, dust * 0.92f);
                // scratches and chips to bare steel (fewer where the dust lies thick)
                float bare = Mathf.Clamp01(Mathf.Max(scr[i] * 1.2f, SS(0.55f, 0.8f, chip[i]) * 0.9f)) * (1 - dust * 0.6f);
                c = Color.Lerp(c, new Color(0.36f, 0.35f, 0.33f), bare);
                d.albedo[i] = new Color32(B8(c.r * 255f), B8(c.g * 255f), B8(c.b * 255f), 255);
                bool civil = kind >= 4; float flake = civil && (kind == 5 || kind == 6) ? 0.35f : civil ? 0.12f : 0f;
                float smooth = Mathf.Lerp(civil ? 0.74f : 0.5f, 0.07f, dust) * (0.85f + 0.3f * grain[i]); smooth = Mathf.Lerp(smooth, 0.55f, bare);
                d.ms[i] = new Color32(B8(Mathf.Max(bare * 0.75f, flake * (1 - dust)) * 255f), 0, 0, B8(smooth * 255f));
                hgt[i] = dust * 0.35f + grain[i] * 0.12f + dents[i] * 0.25f - scr[i] * 0.25f - SS(0.55f, 0.8f, chip[i]) * 0.18f;
            }
        }
        d.normal = NormalMap(hgt, w, h, side ? 2.2f : 2.0f);
        return d;
    }

    // a generic tile: rubber, plastic, painted gun parts, seat cloth. dust 0..1 lays the sand on it
    static TexData Tile(Color baseC, float dust, float smooth, float metal, int seed, int n = 256, float bump = 2f, float scratches = 0f)
    {
        var rnd = new System.Random(seed);
        var grain = Fbm(n, n, 48, 48, 3, 0.55f, 1.3f, rnd); var dn = Fbm(n, n, 8, 8, 4, 0.6f, 1.8f, rnd);
        var scr = new float[n * n]; if (scratches > 0) Scratches(scr, n, n, (int)(scratches * 60), 4, 40, 0.6f, 0.6f, rnd);
        var d = new TexData { w = n, h = n, albedo = new Color32[n * n], ms = new Color32[n * n] }; var hgt = new float[n * n];
        for (int i = 0; i < n * n; i++)
        {
            float du = Mathf.Clamp01(dust * (0.55f + 0.9f * dn[i]) - 0.08f);
            var c = Color.Lerp(baseC * (0.88f + 0.24f * grain[i]), Dust * (0.9f + 0.15f * grain[i]), du);
            c = Color.Lerp(c, new Color(0.38f, 0.38f, 0.37f), scr[i] * (1 - du));
            d.albedo[i] = new Color32(B8(c.r * 255f), B8(c.g * 255f), B8(c.b * 255f), 255);
            float s = Mathf.Lerp(smooth, 0.06f, du) * (0.85f + 0.3f * grain[i]);
            d.ms[i] = new Color32(B8(Mathf.Lerp(metal, 0.8f, scr[i]) * 255f), 0, 0, B8(Mathf.Lerp(s, 0.55f, scr[i]) * 255f));
            hgt[i] = grain[i] * 0.3f + du * 0.4f - scr[i] * 0.2f;
        }
        d.normal = NormalMap(hgt, n, n, bump);
        return d;
    }

    // the tyres: black rubber gone a little grey in the sun, the sand caked in patches (in the tread, low on the
    // sidewall), not a coat of brown mud over all of it - the dust is the exception, the black is what reads
    static TexData Rubber(int seed, int n = 256)
    {
        var rnd = new System.Random(seed);
        var grain = Fbm(n, n, 48, 48, 3, 0.55f, 1.3f, rnd); var fade = Fbm(n, n, 5, 5, 3, 0.5f, 1.8f, rnd); var dn = Fbm(n, n, 12, 12, 4, 0.6f, 1.9f, rnd);
        var d = new TexData { w = n, h = n, albedo = new Color32[n * n], ms = new Color32[n * n] }; var hgt = new float[n * n];
        for (int i = 0; i < n * n; i++)
        {
            float du = SS(0.45f, 0.92f, dn[i]) * 0.42f;
            var rub = Color.Lerp(new Color(0.055f, 0.054f, 0.052f), new Color(0.11f, 0.105f, 0.10f), fade[i] * 0.7f) * (0.88f + 0.24f * grain[i]);
            var c = Color.Lerp(rub, Color.Lerp(Dust, new Color(0.2f, 0.19f, 0.18f), 0.4f) * 0.7f * (0.9f + 0.15f * grain[i]), du);
            d.albedo[i] = new Color32(B8(c.r * 255f), B8(c.g * 255f), B8(c.b * 255f), 255);
            float sm = Mathf.Lerp(0.30f, 0.06f, du) * (0.85f + 0.3f * grain[i]);
            d.ms[i] = new Color32(0, 0, 0, B8(sm * 255f));
            hgt[i] = grain[i] * 0.3f + du * 0.4f;
        }
        d.normal = NormalMap(hgt, n, n, 3f);
        return d;
    }

    // a faint grime for every flat-coloured material (Rp.Lit without a texture): large soft blotches and a fine
    // grain, 82..100 % of the colour - painted and bare surfaces stop looking like plastic toys
    static Texture2D grime;
    internal static Texture2D Grime()
    {
        if (grime) return grime;
        const int n = 256; var rnd = new System.Random(4242);
        var big = Fbm(n, n, 4, 4, 4, 0.55f, 1.6f, rnd); var fine = Fbm(n, n, 64, 64, 2, 0.5f, 1.2f, rnd); var px = new Color32[n * n];
        for (int i = 0; i < px.Length; i++) { float v = 0.82f + 0.12f * big[i] + 0.06f * fine[i]; byte b = B8(v * 255f); px[i] = new Color32(b, b, b, 255); }
        grime = Upload(px, n, n, false, "Grime");
        return grime;
    }

    static Material TechPbr(string name, TexData d, float bump) => Pbr(name, Upload(d, name), Color.white, 1f, bump);

    static void TechMaterials()
    {
        if (tPaintSide != null) return;
        InitPbr();
        tPaintSide = new Material[4]; tPaintTop = new Material[4];
        for (int k = 0; k < 4; k++)
        {
            tPaintSide[k] = TechPbr("TechPaintSide" + k, VehiclePaint(k, true, 700 + k), 0.55f);
            tPaintTop[k] = TechPbr("TechPaintTop" + k, VehiclePaint(k, false, 800 + k), 0.55f);
        }
        var g = Resources.Load<Material>("TechnicalGlass");
        tGlass = g ? new Material(g) { name = "Technical glass" } : Rp.Lit("Technical glass", new Color(0.05f, 0.07f, 0.08f), 0.3f, 0.92f);
        if (g) { Rp.Color(tGlass, new Color(0.028f, 0.036f, 0.036f, 0.40f)); tGlass.SetFloat("_Smoothness", 0.42f); tGlass.SetFloat("_Metallic", 0.05f); }   // tinted, a film of dust on it: a smooth pane mirrors the bright sky white at this rake, the dust takes the shine down
        tRubber = TechPbr("TechRubber", Rubber(901), 0.8f);
        tRim = TechPbr("TechRim", Tile(new Color(0.30f, 0.29f, 0.25f), 0.5f, 0.42f, 0.55f, 902, 256, 1.5f, 0.6f), 0.4f);
        tTrim = TechPbr("TechTrim", Tile(new Color(0.07f, 0.07f, 0.07f), 0.45f, 0.35f, 0.1f, 903, 256, 2f, 0.3f), 0.5f);
        tUnder = TechPbr("TechUnder", Tile(new Color(0.1f, 0.09f, 0.08f), 0.8f, 0.2f, 0.4f, 904, 256, 2.5f), 0.8f);
        tSeat = TechPbr("TechSeat", Tile(new Color(0.16f, 0.14f, 0.12f), 0.35f, 0.18f, 0f, 905, 256, 3f), 0.9f);
        tDash = TechPbr("TechDash", Tile(new Color(0.09f, 0.09f, 0.09f), 0.3f, 0.3f, 0f, 906, 256, 1.5f), 0.4f);
        tOlive = TechPbr("TechGunOlive", Tile(new Color(0.24f, 0.26f, 0.16f), 0.45f, 0.38f, 0.25f, 907, 256, 2f, 0.9f), 0.5f);
        tOliveTop = tOlive;
        tShield = TechPbr("TechShield", Tile(new Color(0.30f, 0.27f, 0.20f), 0.6f, 0.3f, 0.45f, 908, 256, 2.5f, 1.2f), 0.6f);
        tLamp = Rp.Lit("Technical lamp", new Color(0.86f, 0.86f, 0.8f), 0.3f, 0.95f);
        tTail = Rp.Lit("Technical tail lamp", new Color(0.45f, 0.04f, 0.03f), 0.1f, 0.9f);
        tAmber = Rp.Lit("Technical indicator", new Color(0.8f, 0.42f, 0.05f), 0.1f, 0.9f);
        tPlan = One(1.2f, 1.2f, 2, true); tPlan.crease = 50f; tPlan.edgeMin = 40f; tPlan.edgeWidth = 0.005f;
    }

    // ---------------------------------------------------------------------------------------------------------
    // meshes
    // ---------------------------------------------------------------------------------------------------------
    // One mesh per name, made once. paint: the panels get the paint pair (the side sheet mapped by height above
    // the road, the top tile on what faces up); others get "mat" (tiled in metres) and its chipped edges if metal.
    static Transform Cast(Transform parent, string name, Material mat, bool paint, int kind, System.Action<Sculpt> build, Vector3 at = default, Vector3 euler = default, bool metalEdges = true, float tile = 1.2f)
    {
        string key = name + (paint ? "#paint" : "");
        if (!techMesh.TryGetValue(key, out var mesh) || !mesh)
        {
            var s = new Sculpt(); build(s);
            var idx = new int[s.v.Count]; for (int i = 0; i < idx.Length; i++) idx[i] = i;
            var plan = One(tile, tile, 2, metalEdges); plan.crease = tPlan.crease; plan.edgeMin = tPlan.edgeMin; plan.edgeWidth = tPlan.edgeWidth; plan.mats[0] = mat;
            var b = Rebuild(s.v.ToArray(), idx, plan);
            mesh = new Mesh { name = name };
            if (b.pos.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            if (paint)
            {
                // split the panel triangles: up-facing ones to the top material, the rest mapped as a side sheet
                var sideT = new List<int>(); var topT = new List<int>(); var underT = new List<int>(); var src = b.sub[0];
                for (int t = 0; t < src.Length; t += 3)
                {
                    int i0 = src[t], i1 = src[t + 1], i2 = src[t + 2];
                    var n = Vector3.Cross(b.pos[i1] - b.pos[i0], b.pos[i2] - b.pos[i0]).normalized;
                    bool up = n.y > 0.62f;
                    for (int k = 0; k < 3; k++)
                    {
                        int i = src[t + k]; var p = b.pos[i]; var nn = b.nrm[i];
                        Vector3 tu; Vector3 tv;
                        if (up) { b.uv[i] = new Vector2(p.z / 2f, p.x / 2f); tu = Vector3.forward; tv = Vector3.right; }
                        else if (Mathf.Abs(n.x) >= Mathf.Abs(n.z)) { b.uv[i] = new Vector2(p.z / 3f, p.y / 2f); tu = Vector3.forward; tv = Vector3.up; }
                        else { b.uv[i] = new Vector2(p.x / 3f + 0.37f, p.y / 2f); tu = Vector3.right; tv = Vector3.up; }
                        var tg = tu - nn * Vector3.Dot(nn, tu); if (tg.sqrMagnitude < 1e-6f) tg = Vector3.Cross(nn, tv); tg.Normalize();
                        b.tan[i] = new Vector4(tg.x, tg.y, tg.z, Vector3.Dot(Vector3.Cross(nn, tg), tv) >= 0 ? 1f : -1f);
                    }
                    if (kind >= 11 && n.y < -0.30f) underT.AddRange(new[] { i0, i1, i2 });          // an aircraft's belly: its own paint
                    else (up ? topT : sideT).AddRange(new[] { i0, i1, i2 });
                }
                mesh.SetVertices(b.pos); mesh.SetNormals(b.nrm); mesh.SetTangents(b.tan); mesh.SetUVs(0, b.uv);
                mesh.subMeshCount = underT.Count > 0 ? 4 : 3;
                mesh.SetTriangles(sideT, 0, false); mesh.SetTriangles(topT, 1, false); mesh.SetTriangles(b.sub[1], 2, false);
                if (underT.Count > 0) mesh.SetTriangles(underT, 3, false);
            }
            else
            {
                mesh.SetVertices(b.pos); mesh.SetNormals(b.nrm); mesh.SetTangents(b.tan); mesh.SetUVs(0, b.uv);
                mesh.subMeshCount = b.sub.Length;
                for (int i = 0; i < b.sub.Length; i++) mesh.SetTriangles(b.sub[i], i, false);
            }
            mesh.RecalculateBounds(); mesh.UploadMeshData(false);
            techMesh[key] = mesh;
        }
        var g = new GameObject(name); var tr = g.transform; tr.SetParent(parent, false); tr.localPosition = at; tr.localEulerAngles = euler;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>();
        if (paint) { var pp = PaintPair(kind); r.sharedMaterials = mesh.subMeshCount > 3 ? new[] { pp.side, pp.top, mEdgeCut, PaintPair(13).side } : new[] { pp.side, pp.top, mEdgeCut }; }
        else r.sharedMaterials = mesh.subMeshCount > 1 && metalEdges ? new[] { mat, mEdgeCut } : new[] { mat };
        r.shadowCastingMode = ShadowCastingMode.On;
        return tr;
    }

    // a bar of square-ish section from a to b, its edges chamfered
    static void Bar(Sculpt s, Vector3 a, Vector3 b, float w, float h, float bev, Vector3 up = default)
    {
        var d = b - a; float len = d.magnitude; if (len < 1e-5f) return;
        if (up == default) up = Mathf.Abs(Vector3.Dot(d / len, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
        s.Home().BoxAt((a + b) * 0.5f, Quaternion.LookRotation(d / len, up).eulerAngles, new Vector3(w, h, len), bev);
    }

    // an arch of points (z, y) round a wheel opening, from the front of it over the top to the back
    static List<Vector2> Arch(float zc, float yc, float r, float yCut, int steps)
    {
        var o = new List<Vector2>(); float a0 = Mathf.Asin(Mathf.Clamp((yCut - yc) / r, -1f, 1f));
        for (int i = 0; i <= steps; i++) { float a = Mathf.Lerp(Mathf.PI - a0, a0, i / (float)steps); o.Add(new Vector2(zc + Mathf.Cos(a) * r, yc + Mathf.Sin(a) * r)); }
        return o;
    }

    // ---------------------------------------------------------------------------------------------------------
    // the truck
    // ---------------------------------------------------------------------------------------------------------
    public const float WheelR = 0.40f, AxleF = 1.55f, AxleR = -1.55f, Track = 0.78f;

    internal static void TechnicalBody(Transform body, int kind, TechnicalModel.Built b)
    {
        TechMaterials();
        const float W = 1.80f, belt = 1.10f, sill = 0.50f;
        // ---- the front of the truck and the cab below the windows: one moulded side profile across the whole
        //      width, its edges rounded; the front wheel arch cut out of it
        var front = new List<Vector2> { new(-0.80f, sill), new(0.98f, sill) };
        front.AddRange(Arch(AxleF, WheelR, 0.50f, sill, 10));
        front.AddRange(new Vector2[] { new(2.50f, sill), new(2.56f, 0.62f), new(2.58f, 0.86f), new(2.53f, 1.02f), new(2.35f, 1.075f), new(1.05f, belt + 0.01f), new(-0.80f, belt) });
        Cast(body, "front body", null, true, kind, s => s.Slab(front.ToArray(), W, 0.07f, 4));
        // the bonnet's raised middle, and the cowl at its back
        Cast(body, "bonnet panel", null, true, kind, s => s.Slab(new Vector2[] { new(2.40f, 1.0f), new(2.33f, 1.085f), new(1.08f, 1.12f), new(1.05f, 1.05f) }, 1.30f, 0.03f, 3));
        // ---- the bed: the floor, its two walls with the rear arches cut out, the front wall, the tailgate, rail caps
        var wall = new List<Vector2> { new(-2.60f, sill), new(-2.07f, sill) };
        wall.AddRange(Arch(AxleR, WheelR, 0.50f, sill, 10));
        var wallPoly = new List<Vector2> { new(-0.84f, 1.12f), new(-2.60f, 1.12f) }; wallPoly.AddRange(wall); wallPoly.Add(new Vector2(-0.84f, sill));
        foreach (float x in new[] { -0.865f, 0.865f })
            Cast(body, x < 0 ? "bed wall L" : "bed wall R", null, true, kind, s => s.Slab(wallPoly.ToArray(), 0.07f, 0.03f, 3), new Vector3(x, 0, 0));
        Cast(body, "bed", null, true, kind, s =>
        {
            s.Box(new Vector3(0, 0.60f, -1.72f), new Vector3(1.66f, 0.05f, 1.76f), 0.01f);                       // floor
            for (int i = 0; i < 6; i++) s.Box(new Vector3(-0.68f + i * 0.272f, 0.635f, -1.72f), new Vector3(0.05f, 0.02f, 1.70f), 0.008f);   // ribs
            s.Box(new Vector3(0, 0.82f, -0.86f), new Vector3(1.72f, 0.62f, 0.06f), 0.02f);                       // front wall
            s.Box(new Vector3(0, 0.82f, -2.585f), new Vector3(1.68f, 0.58f, 0.07f), 0.025f);                     // tailgate
            s.Box(new Vector3(0, 1.005f, -2.625f), new Vector3(0.22f, 0.05f, 0.02f), 0.008f);                     // its handle recess
            foreach (float x in new[] { -0.865f, 0.865f }) s.Box(new Vector3(x, 1.135f, -1.72f), new Vector3(0.11f, 0.035f, 1.78f), 0.012f);
            s.Box(new Vector3(0, 1.135f, -0.86f), new Vector3(1.78f, 0.035f, 0.09f), 0.012f);
        });
        // ---- the cab above the windows: roof, pillars; glass in the openings
        Cast(body, "roof", null, true, kind, s => s.Slab(new Vector2[] { new(0.40f, 1.69f), new(0.33f, 1.765f), new(-0.66f, 1.775f), new(-0.74f, 1.70f) }, 1.62f, 0.05f, 4));
        Cast(body, "pillars", null, true, kind, s =>
        {
            foreach (float sx in new[] { -1f, 1f })
            {
                Bar(s, new Vector3(sx * 0.80f, belt - 0.02f, 0.99f), new Vector3(sx * 0.76f, 1.715f, 0.38f), 0.07f, 0.09f, 0.02f);      // A
                Bar(s, new Vector3(sx * 0.80f, belt - 0.02f, -0.09f), new Vector3(sx * 0.775f, 1.73f, -0.09f), 0.07f, 0.11f, 0.02f);    // B
                Bar(s, new Vector3(sx * 0.80f, belt - 0.02f, -0.765f), new Vector3(sx * 0.775f, 1.72f, -0.72f), 0.08f, 0.13f, 0.02f);   // C
            }
            Bar(s, new Vector3(-0.78f, 1.12f, 0.985f), new Vector3(0.78f, 1.12f, 0.985f), 0.06f, 0.06f, 0.015f);                    // cowl under the windscreen
            Bar(s, new Vector3(-0.77f, 1.145f, -0.765f), new Vector3(0.77f, 1.145f, -0.765f), 0.07f, 0.09f, 0.02f);                 // below the back window
        });
        var glassRoot = body;
        Shapes.Part("windscreen", glassRoot, PaneMesh("windscreen", new Vector3(-0.74f, 1.13f, 0.965f), new Vector3(0.74f, 1.13f, 0.965f), new Vector3(0.70f, 1.69f, 0.41f), new Vector3(-0.70f, 1.69f, 0.41f)), tGlass);
        foreach (float sx in new[] { -1f, 1f })
        {
            string side = sx < 0 ? "L" : "R"; float x = sx * 0.79f;
            Shapes.Part("window " + side, glassRoot, PaneMesh("window " + side, new Vector3(x, 1.12f, 0.94f), new Vector3(x, 1.12f, -0.05f), new Vector3(sx * 0.765f, 1.69f, -0.05f), new Vector3(sx * 0.765f, 1.69f, 0.42f)), tGlass);
            Shapes.Part("window rear " + side, glassRoot, PaneMesh("window rear " + side, new Vector3(x, 1.13f, -0.13f), new Vector3(x, 1.13f, -0.72f), new Vector3(sx * 0.765f, 1.69f, -0.69f), new Vector3(sx * 0.765f, 1.69f, -0.13f)), tGlass);
        }
        Shapes.Part("rear window", glassRoot, PaneMesh("rear window", new Vector3(-0.72f, 1.2f, -0.76f), new Vector3(0.72f, 1.2f, -0.76f), new Vector3(0.70f, 1.68f, -0.735f), new Vector3(-0.70f, 1.68f, -0.735f)), tGlass);
        foreach (var r in body.GetComponentsInChildren<MeshRenderer>()) if (r.sharedMaterial == tGlass) r.shadowCastingMode = ShadowCastingMode.Off;

        // ---- the front: grille, lamps, a steel bumper and a bull bar
        Cast(body, "grille", tTrim, false, 0, s =>
        {
            s.Box(new Vector3(0, 0.84f, 2.575f), new Vector3(1.04f, 0.30f, 0.05f), 0.02f);
            for (int i = 0; i < 4; i++) s.Box(new Vector3(0, 0.74f + i * 0.065f, 2.602f), new Vector3(0.96f, 0.022f, 0.025f), 0.006f);
            foreach (float x in new[] { -0.66f, 0.66f }) s.Box(new Vector3(x, 0.86f, 2.565f), new Vector3(0.30f, 0.18f, 0.05f), 0.02f);   // lamp housings
        });
        Cast(body, "headlamps", tLamp, false, 0, s => { foreach (float x in new[] { -0.66f, 0.66f }) { s.Home().At(new Vector3(x, 0.86f, 2.585f)); s.seg = 20; s.Rev(0, 0, 0f, 0.075f, 0.012f, 0.075f, 0.025f, 0.06f, 0.03f, 0f); } s.Home(); }, default, default, false);
        Cast(body, "indicators", tAmber, false, 0, s => { foreach (float x in new[] { -0.82f, 0.82f }) s.Box(new Vector3(x, 0.86f, 2.555f), new Vector3(0.08f, 0.1f, 0.04f), 0.01f); }, default, default, false);
        Cast(body, "bumpers", tTrim, false, 0, s =>
        {
            s.Box(new Vector3(0, 0.52f, 2.63f), new Vector3(1.86f, 0.20f, 0.16f), 0.03f);
            s.Box(new Vector3(0, 0.50f, -2.66f), new Vector3(1.80f, 0.15f, 0.14f), 0.03f);
            s.Box(new Vector3(0, 0.56f, -2.725f), new Vector3(0.24f, 0.08f, 0.04f), 0.01f);                     // tow hitch
            // the bull bar: two uprights, the top hoop, the cross bar, the struts to the bumper
            float zb = 2.78f;
            foreach (float x in new[] { -0.38f, 0.38f })
            {
                s.Cyl(new Vector3(x, 0.55f, 2.70f), new Vector3(x, 1.06f, zb), 0.032f, 0.004f, 12);
                s.Cyl(new Vector3(x, 1.06f, zb), new Vector3(x * 1.9f, 0.92f, zb - 0.07f), 0.03f, 0.004f, 12);
            }
            s.Cyl(new Vector3(-0.40f, 1.06f, zb), new Vector3(0.40f, 1.06f, zb), 0.032f, 0.004f, 12);
            s.Cyl(new Vector3(-0.38f, 0.80f, zb - 0.04f), new Vector3(0.38f, 0.80f, zb - 0.04f), 0.026f, 0.004f, 12);
            foreach (float sx in new[] { -1f, 1f }) s.Cyl(new Vector3(sx * 0.72f, 0.92f, zb - 0.07f), new Vector3(sx * 0.80f, 0.58f, 2.68f), 0.026f, 0.004f, 12);
        });
        Cast(body, "tail lamps", tTail, false, 0, s => { foreach (float x in new[] { -0.865f, 0.865f }) s.Box(new Vector3(x, 0.95f, -2.62f), new Vector3(0.09f, 0.26f, 0.04f), 0.012f); }, default, default, false);
        // ---- arch flares, door seams, handles, mirrors, running boards, the aerial
        Cast(body, "trim", tTrim, false, 0, s =>
        {
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float zc in new[] { AxleF, AxleR })
                {
                    var arc = Arch(zc, WheelR, 0.56f, sill - 0.01f, 12).ToArray();
                    s.Home().At(new Vector3(sx * 0.91f, 0, 0)); s.Slab(Band(arc, 0.06f), 0.07f, 0.012f, 2);
                }
                s.Home();
                s.Box(new Vector3(sx * 0.902f, 0.80f, 0.965f), new Vector3(0.012f, 0.56f, 0.008f), 0f);              // door seams
                s.Box(new Vector3(sx * 0.902f, 0.80f, -0.10f), new Vector3(0.012f, 0.56f, 0.008f), 0f);
                s.Box(new Vector3(sx * 0.902f, 0.80f, -0.765f), new Vector3(0.012f, 0.56f, 0.008f), 0f);
                s.Box(new Vector3(sx * 0.912f, 1.0f, 0.02f), new Vector3(0.02f, 0.035f, 0.14f), 0.006f);              // door handles
                s.Box(new Vector3(sx * 0.912f, 1.0f, -0.62f), new Vector3(0.02f, 0.035f, 0.10f), 0.006f);
                Bar(s, new Vector3(sx * 0.80f, 1.16f, 0.93f), new Vector3(sx * 0.98f, 1.24f, 0.90f), 0.025f, 0.025f, 0.005f);   // mirror arm
                s.Home().BoxAt(new Vector3(sx * 1.01f, 1.27f, 0.89f), new Vector3(0, sx * -12f, 0), new Vector3(0.06f, 0.2f, 0.13f), 0.02f);
                s.Home().Box(new Vector3(sx * 0.99f, 0.43f, 0.08f), new Vector3(0.18f, 0.035f, 1.62f), 0.01f);     // running boards
                s.Box(new Vector3(sx * 0.93f, 0.46f, 0.6f), new Vector3(0.05f, 0.06f, 0.06f), 0.008f); s.Box(new Vector3(sx * 0.93f, 0.46f, -0.5f), new Vector3(0.05f, 0.06f, 0.06f), 0.008f);
                s.Box(new Vector3(sx * 0.83f, 0.42f, -2.15f), new Vector3(0.18f, 0.28f, 0.012f), 0.004f);            // mud flaps
                s.Box(new Vector3(sx * 0.83f, 0.42f, 1.0f), new Vector3(0.16f, 0.22f, 0.012f), 0.004f);
            }
            s.Home().Cyl(new Vector3(0.80f, 1.12f, 0.98f), new Vector3(0.82f, 2.35f, 0.88f), 0.004f, 0.001f, 6);   // aerial whip
            s.Box(new Vector3(0.905f, 0.98f, -0.40f), new Vector3(0.014f, 0.12f, 0.12f), 0.01f);                   // fuel filler
        });
        // ---- the driver's door on its hinge at the front edge (the cinematic of a mate taking the wheel opens it):
        //      the painted skin over the body side, the trim card inside it, its window going with it; behind it, the
        //      dark of the cab shown only while it stands open
        {
            var pivot = new GameObject("door L").transform; pivot.SetParent(body, false); pivot.localPosition = new Vector3(-0.918f, 0, 0.955f);
            var skin = Fillet(new[] { new Vector2(-1.045f, 0.52f), new Vector2(-0.012f, 0.52f), new Vector2(-0.012f, 1.095f), new Vector2(-1.045f, 1.095f) }, 0.03f, 3);
            Cast(pivot, "door L skin", null, true, kind, s => s.Slab(skin, 0.026f, 0.01f, 2));
            Cast(pivot, "door L card", tTrim, false, 0, s =>
            {
                s.Box(new Vector3(0.03f, 0.82f, -0.53f), new Vector3(0.03f, 0.5f, 0.96f), 0.012f);
                s.Box(new Vector3(0.055f, 0.92f, -0.55f), new Vector3(0.04f, 0.035f, 0.42f), 0.01f);                // the arm rest and pull
                s.Box(new Vector3(-0.022f, 1.0f, -0.93f), new Vector3(0.02f, 0.035f, 0.14f), 0.006f);               // the outside handle
                foreach (float z in new[] { -0.02f, -1.035f }) Bar(s, new Vector3(0.0f, 1.095f, z), new Vector3(0.02f, 1.66f, z + (z > -0.5f ? -0.52f : 0.0f)), 0.025f, 0.03f, 0.008f);   // the window frame
                Bar(s, new Vector3(0.02f, 1.66f, -0.54f), new Vector3(0.02f, 1.66f, -1.035f), 0.025f, 0.03f, 0.008f);
            }, default, default, false);
            var win = body.Find("window L"); if (win) win.SetParent(pivot, true);
            var hole = Cast(body, "door hole L", null, false, 0, s => s.Box(new Vector3(-0.903f, 0.81f, 0.43f), new Vector3(0.004f, 0.56f, 1.02f), 0.001f), default, default, false);
            var dark = Rp.Lit("Cab dark", new Color(0.02f, 0.02f, 0.02f), 0f, 0.1f); hole.GetComponent<MeshRenderer>().sharedMaterial = dark;
            hole.gameObject.SetActive(false);
            b.doorL = pivot; b.doorHoleL = hole;
        }
        // ---- the cab inside (GunFactoryCabin): floor, the moulded dashboard with its dials and vents, the console,
        // the round steering wheel on the left, two contoured seats
        {
            var cab = new Cab { half = 0.79f, floor = 0.60f, belt = 1.10f, dashZ = 0.98f, seatZ = -0.08f, rearZ = float.NaN, seatH = 0.275f, seatW = 0.58f, seatX = 0.40f,
                                wheelC = new Vector3(-0.40f, 1.20f, 0.30f), wheelTilt = 30f, engineZ = float.NaN, seed = 31 };
            var parts = CabParts("technical cab", cab, false, -0.62f, true);
            CabPiece(body, "cab inside", parts.dash, CabDashMat(false));
            CabPiece(body, "steering wheel", parts.wheel, CabWheelMat(false));
            CabPiece(body, "seats", parts.seats, CabSeatMat(false));
            CabPiece(body, "cab floor", parts.shell, tDash);
        }
        // ---- under it: frame rails, axles and differentials, fuel tank, exhaust, the spare
        Cast(body, "chassis", tUnder, false, 0, s =>
        {
            foreach (float x in new[] { -0.45f, 0.45f }) s.Box(new Vector3(x, 0.44f, 0f), new Vector3(0.08f, 0.17f, 4.9f), 0.01f);
            for (int i = 0; i < 5; i++) s.Box(new Vector3(0, 0.44f, -2.2f + i * 1.1f), new Vector3(0.9f, 0.06f, 0.06f), 0.008f);
            foreach (float z in new[] { AxleF, AxleR })
            {
                s.Cyl(new Vector3(-Track, WheelR, z), new Vector3(Track, WheelR, z), 0.045f, 0.006f, 10);
                s.Home().At(new Vector3(0.1f, WheelR, z)); s.seg = 16; s.Rev(0, 0, -0.14f, 0.0f, -0.12f, 0.1f, 0.06f, 0.14f, 0.12f, 0.06f, 0.16f, 0f); s.Home(); s.seg = 28;
                foreach (float x in new[] { -0.55f, 0.55f }) s.Box(new Vector3(x, 0.52f, z), new Vector3(0.07f, 0.06f, 1.1f), 0.01f);      // leaf springs
            }
            s.Cyl(new Vector3(0.1f, WheelR + 0.02f, AxleR + 0.2f), new Vector3(0.1f, 0.44f, 0.6f), 0.035f, 0.004f, 10);                     // propeller shaft
            s.Box(new Vector3(0.62f, 0.45f, -0.35f), new Vector3(0.32f, 0.24f, 0.75f), 0.04f);                                               // fuel tank
            s.Cyl(new Vector3(-0.32f, 0.36f, 1.2f), new Vector3(-0.32f, 0.33f, -2.4f), 0.026f, 0.004f, 10);                                  // exhaust
            s.Cyl(new Vector3(-0.32f, 0.33f, -2.4f), new Vector3(-0.35f, 0.32f, -2.66f), 0.032f, 0.004f, 10);
            s.Box(new Vector3(0, 0.62f, 1.9f), new Vector3(0.9f, 0.3f, 0.9f), 0.03f);                                                         // engine sump / gearbox block
        }, default, default, false);
        Cast(body, "spare", tRubber, false, 0, s => { s.Home().At(new Vector3(0, 0.38f, -2.15f), new Vector3(90f, 0, 0)); s.seg = 24; s.Ring(0, 0, -0.11f, 0.22f, -0.12f, 0.33f, -0.08f, 0.37f, 0.08f, 0.37f, 0.12f, 0.33f, 0.11f, 0.22f); s.Home(); }, default, default, false);

        // ---- the wheels, each on its own pivot so they turn as it drives
        var wl = new List<Transform>();
        foreach (float z in new[] { AxleF, AxleR }) foreach (float sx in new[] { -1f, 1f })
        {
            var piv = new GameObject(sx < 0 ? "wheel L" : "wheel R").transform; piv.SetParent(body, false); piv.localPosition = new Vector3(sx * Track, WheelR, z);
            var spin = new GameObject("spin").transform; spin.SetParent(piv, false); spin.localRotation = Quaternion.Euler(0, sx < 0 ? -90f : 90f, 0);
            Cast(spin, "tyre", tRubber, false, 0, Tyre, default, default, false, 0.4f);
            Cast(spin, "rim", tRim, false, 0, Rim);
            wl.Add(spin);
        }
        b.wheels = wl.ToArray();
    }

    // the tyre on its axis (+z out of the car): a fat round section and two rows of tread blocks
    static void Tyre(Sculpt s)
    {
        s.seg = 40;
        s.Home().Ring(0, 0, -0.13f, 0.245f, -0.137f, 0.31f, -0.128f, 0.365f, -0.104f, 0.392f, 0.104f, 0.392f, 0.128f, 0.365f, 0.137f, 0.31f, 0.13f, 0.245f);
        const int lugs = 26;
        for (int i = 0; i < lugs; i++)
            foreach (int row in new[] { -1, 1 })
            {
                float a = (i + (row > 0 ? 0.5f : 0f)) / lugs * 360f, ar = a * Mathf.Deg2Rad;
                var at = new Vector3(Mathf.Cos(ar) * 0.398f, Mathf.Sin(ar) * 0.398f, row * 0.055f);
                s.Home().BoxAt(at, new Vector3(0, 0, a - 90f), new Vector3(0.062f, 0.018f, 0.085f), 0.006f);
                // the shoulder block, over the edge of the tread
                var sh = new Vector3(Mathf.Cos(ar) * 0.382f, Mathf.Sin(ar) * 0.382f, row * 0.118f);
                s.Home().BoxAt(sh, new Vector3(row * 28f, 0, a - 90f), new Vector3(0.05f, 0.02f, 0.035f), 0.005f);
            }
        s.Home(); s.seg = 28;
    }

    // a pressed-steel wheel: the dish, its lip, six nuts, a hub cap
    static void Rim(Sculpt s)
    {
        s.seg = 32;
        s.Home().Rev(0, 0, -0.11f, 0.238f, 0.09f, 0.238f, 0.105f, 0.248f, 0.112f, 0.236f, 0.095f, 0.215f, 0.07f, 0.16f, 0.068f, 0.11f, 0.08f, 0.085f, 0.085f, 0f);
        for (int i = 0; i < 6; i++) { float a = i / 6f * Mathf.PI * 2; s.Dome(new Vector3(Mathf.Cos(a) * 0.065f, Mathf.Sin(a) * 0.065f, 0.083f), Vector3.forward, 0.011f, 0.016f); }
        s.Home().Rev(0, 0, 0.082f, 0.04f, 0.10f, 0.036f, 0.105f, 0.02f, 0.106f, 0f);
        for (int i = 0; i < 8; i++) { float a = (i + 0.5f) / 8f * Mathf.PI * 2; s.Home().BoxAt(new Vector3(Mathf.Cos(a) * 0.19f, Mathf.Sin(a) * 0.19f, 0.083f), new Vector3(0, 0, a * Mathf.Rad2Deg), new Vector3(0.05f, 0.025f, 0.01f), 0.004f); }   // the vent slots' raised rims
        s.Home(); s.seg = 28;
    }

    // a flat pane of glass between four corners (a little thickness so both sides show)
    static Mesh PaneMesh(string name, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        if (techMesh.TryGetValue("pane " + name, out var m) && m) return m;
        var n = Vector3.Cross(b - a, d - a).normalized * 0.003f;
        var v = new[] { a + n, b + n, c + n, d + n, a - n, b - n, c - n, d - n };
        var t = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 };
        m = new Mesh { name = name }; m.vertices = v; m.triangles = t;
        m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        techMesh["pane " + name] = m; return m;
    }

    // ---------------------------------------------------------------------------------------------------------
    // the guns
    // ---------------------------------------------------------------------------------------------------------
    // ZU-23-2. yaw: the turning upper carriage (pivot on the bed); cradle: the elevating part, +z along the barrels
    internal static void Zu23(Transform body, Vector3 bed, TechnicalModel.Built b, bool shield)
    {
        TechMaterials();
        // the base ring bolted to the bed floor, the lower carriage on it
        Cast(body, "zu base", tOlive, false, 0, s =>
        {
            s.Home().At(bed + new Vector3(0, 0.02f, 0), new Vector3(-90f, 0, 0)); s.seg = 32;
            s.Rev(0, 0, 0f, 0.68f, 0.05f, 0.68f, 0.06f, 0.62f, 0.10f, 0.42f, 0.30f, 0.34f, 0.34f, 0.30f, 0.36f, 0f);
            s.Home(); s.seg = 28;
            for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2; s.Dome(bed + new Vector3(Mathf.Cos(a) * 0.62f, 0.075f, Mathf.Sin(a) * 0.62f), Vector3.up, 0.018f, 0.02f); }
        });
        b.yaw = Shapes.Point("gun yaw", body, bed + new Vector3(0, 0.62f, 0));
        b.cradle = Shapes.Point("gun cradle", b.yaw, Vector3.zero);
        // upper carriage (turns): the two side plates that carry the trunnions, the gunner's seat arm and seat on the
        // left, footrest, the two handwheels in front of him, the sight post
        Cast(b.yaw, "zu carriage", tOlive, false, 0, s =>
        {
            var plate = new Vector2[] { new(-0.42f, -0.36f), new(0.36f, -0.36f), new(0.24f, -0.02f), new(0.08f, 0.10f), new(-0.12f, 0.10f), new(-0.32f, -0.06f) };
            foreach (float x in new[] { -0.33f, 0.33f }) { s.Home().At(new Vector3(x, 0, 0)); s.Slab(plate, 0.035f, 0.01f, 2); }
            s.Home().Box(new Vector3(0, -0.38f, -0.03f), new Vector3(0.74f, 0.06f, 0.82f), 0.015f);                  // the floor of the carriage
            s.Box(new Vector3(-0.56f, -0.42f, -0.30f), new Vector3(0.42f, 0.05f, 0.14f), 0.01f);                       // seat arm
            s.Box(new Vector3(-0.72f, -0.36f, -0.42f), new Vector3(0.36f, 0.06f, 0.34f), 0.025f);                      // seat pan
            s.Home().BoxAt(new Vector3(-0.72f, -0.18f, -0.60f), new Vector3(-10f, 0, 0), new Vector3(0.34f, 0.32f, 0.05f), 0.02f);   // seat back
            s.Home().Box(new Vector3(-0.66f, -0.56f, 0.06f), new Vector3(0.30f, 0.03f, 0.18f), 0.008f);                // footrest
            s.Cyl(new Vector3(-0.58f, -0.42f, -0.3f), new Vector3(-0.62f, -0.56f, 0.04f), 0.02f, 0.003f, 8);
            // handwheels: traverse (low) and elevation (high), each a ring with spokes and a crank knob
            foreach (var (c, axis) in new[] { (new Vector3(-0.56f, -0.22f, -0.05f), new Vector3(-90f, 0, 0)), (new Vector3(-0.42f, -0.02f, -0.1f), new Vector3(0, -90f, 0)) })
            {
                s.Home().At(c, axis); s.seg = 20; s.Ring(0, 0, 0f, 0.09f, 0.01f, 0.1f, 0f, 0.11f, -0.01f, 0.1f);
                s.Home(); s.seg = 28;
                var rot = Quaternion.Euler(axis);
                for (int k = 0; k < 3; k++) { float a = k / 3f * Mathf.PI * 2; Bar(s, c, c + rot * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * 0.095f, 0.012f, 0.008f, 0.002f, rot * Vector3.forward); }
                var knob = c + rot * new Vector3(0.1f, 0, 0); s.Cyl(knob, knob + rot * new Vector3(0, 0, 0.07f), 0.012f, 0.003f, 8);
                s.Cyl(c, c + rot * new Vector3(0, 0, -0.12f), 0.018f, 0.003f, 8);
            }
            s.Home();
        });
        // the elevating mass (pitches): cradle, two receivers, the barrels, ammunition boxes and the feed covers, the sight
        Cast(b.cradle, "zu cradle", tOlive, false, 0, s =>
        {
            s.Home().Box(new Vector3(0, -0.10f, 0.05f), new Vector3(0.58f, 0.12f, 0.95f), 0.02f);
            foreach (float x in new[] { -0.45f, 0.45f })
            {
                s.Box(new Vector3(x, -0.01f, 0.02f), new Vector3(0.25f, 0.32f, 0.52f), 0.02f);                         // ammunition box
                s.Box(new Vector3(x, 0.16f, 0.02f), new Vector3(0.27f, 0.025f, 0.54f), 0.008f);                        // its lid
                s.Box(new Vector3(x, 0.03f, 0.29f), new Vector3(0.04f, 0.10f, 0.02f), 0.005f);                         // latch
                s.Box(new Vector3(x + Mathf.Sign(x) * 0.13f, 0.05f, 0.02f), new Vector3(0.015f, 0.03f, 0.18f), 0.004f);  // handle
                s.Box(new Vector3(x * 0.6f, 0.08f, 0.04f), new Vector3(0.16f, 0.05f, 0.22f), 0.01f);                  // feed chute
            }
            s.Box(new Vector3(-0.52f, 0.24f, -0.12f), new Vector3(0.04f, 0.16f, 0.04f), 0.006f);                       // sight post
        });
        Cast(b.cradle, "zu sight", tTrim, false, 0, s =>
        {
            s.Home().Box(new Vector3(-0.52f, 0.36f, -0.12f), new Vector3(0.11f, 0.12f, 0.22f), 0.015f);                // ZAP-23 sight body
            s.Home().At(new Vector3(-0.52f, 0.37f, -0.245f)); s.seg = 16; s.Rev(0, 0, -0.04f, 0.025f, 0f, 0.025f, 0.005f, 0.02f); s.Home();   // eyepiece
            s.Home().At(new Vector3(-0.52f, 0.38f, 0.36f)); s.seg = 28; s.Ring(0, 0, 0f, 0.11f, 0.004f, 0.114f, 0f, 0.118f, -0.004f, 0.114f); s.Home();   // front ring sight
            Bar(s, new Vector3(-0.52f, 0.17f, 0.36f), new Vector3(-0.52f, 0.38f - 0.11f, 0.36f), 0.008f, 0.008f, 0.002f);
            Bar(s, new Vector3(-0.52f, 0.30f, 0.0f), new Vector3(-0.52f, 0.17f, 0.36f), 0.012f, 0.012f, 0.002f);
        }, default, default, false);
        Cast(b.cradle, "zu guns", mSteel, false, 0, s =>
        {
            foreach (float x in new[] { -0.15f, 0.15f })
            {
                s.Home().Box(new Vector3(x, 0.02f, -0.05f), new Vector3(0.13f, 0.21f, 0.95f), 0.012f);                // receiver
                s.Box(new Vector3(x, 0.14f, -0.05f), new Vector3(0.10f, 0.04f, 0.6f), 0.008f);                          // top cover
                s.Box(new Vector3(x + Mathf.Sign(x) * 0.075f, 0.05f, -0.28f), new Vector3(0.03f, 0.03f, 0.12f), 0.006f);  // cocking handle
                s.Box(new Vector3(x, -0.12f, 0.1f), new Vector3(0.05f, 0.08f, 0.18f), 0.006f);                          // case chute
                // the barrel: chamber end, gas block, the long tapered barrel, the slotted flash hider
                s.Home().At(new Vector3(x, 0.02f, 0.42f)); s.seg = 22;
                s.Rev(0, 0, 0f, 0.05f, 0.30f, 0.048f, 0.31f, 0.034f, 0.90f, 0.03f, 0.92f, 0.04f, 1.00f, 0.04f, 1.02f, 0.028f, 1.82f, 0.024f, 1.83f, 0.035f, 2.06f, 0.038f, 2.07f, 0.03f, 2.07f, 0.0135f);
                s.Home();
                s.Cyl(new Vector3(x, -0.04f, 0.72f), new Vector3(x, -0.04f, 1.36f), 0.017f, 0.003f, 12);               // gas cylinder
                for (int k = 0; k < 6; k++) { float a = k / 6f * 360f; s.Home().BoxAt(new Vector3(x, 0.02f, 0.42f + 1.96f) + Quaternion.Euler(0, 0, a) * new Vector3(0.039f, 0, 0), new Vector3(0, 0, a), new Vector3(0.006f, 0.012f, 0.13f), 0.001f); }   // flash hider slats
            }
            s.Home().Box(new Vector3(0, 0.02f, 1.36f), new Vector3(0.38f, 0.035f, 0.05f), 0.008f);                     // barrel clamp
        });
        Cast(b.cradle, "zu bores", mBore, false, 0, s => { foreach (float x in new[] { -0.15f, 0.15f }) { s.Home().At(new Vector3(x, 0.02f, 0.42f)); s.seg = 12; s.Rev(0, 0, 2.0f, 0.0136f, 2.075f, 0.0136f); } s.Home(); }, default, default, false);
        b.muzzleA = Shapes.Point("muzzle", b.cradle, new Vector3(-0.15f, 0.02f, 2.55f));
        b.muzzleB = Shapes.Point("muzzle", b.cradle, new Vector3(0.15f, 0.02f, 2.55f));
        // the armour plate: a low shield across the front of the carriage and a wing on the gunner's side
        if (shield)
            Cast(b.yaw, "zu shield", tShield, false, 0, s =>
            {
                s.Home().At(new Vector3(0, 0, 0.42f)); s.SlabZ(0, new Vector2[] { new(-0.72f, -0.42f), new(0.72f, -0.42f), new(0.72f, -0.16f), new(0.62f, -0.12f), new(-0.62f, -0.12f), new(-0.72f, -0.16f) }, 0.012f, 0.004f, 1);
                s.Home().At(new Vector3(-0.86f, 0, 0.1f), new Vector3(0, -28f, 0)); s.SlabZ(0, new Vector2[] { new(-0.24f, -0.42f), new(0.26f, -0.42f), new(0.26f, 0.32f), new(0.18f, 0.40f), new(-0.24f, 0.36f) }, 0.012f, 0.004f, 1);
                s.Home();
                for (int i = 0; i < 6; i++) s.Dome(new Vector3(-0.6f + i * 0.24f, -0.2f, 0.43f), Vector3.forward, 0.012f, 0.01f);
            });
        // where the crew go
        b.gunnerSeat = Shapes.Point("gunner seat", b.yaw, new Vector3(-0.72f, -0.33f, -0.44f));
        b.gunnerHandL = Shapes.Point("gunner hand L", b.yaw, new Vector3(-0.63f, -0.20f, -0.03f));    // on the traverse wheel's crank
        b.gunnerHandR = Shapes.Point("gunner hand R", b.yaw, new Vector3(-0.44f, 0.07f, -0.12f));     // on the elevation wheel
        b.gunnerFootL = Shapes.Point("gunner foot L", b.yaw, new Vector3(-0.78f, -0.54f, 0.04f));
        b.gunnerFootR = Shapes.Point("gunner foot R", b.yaw, new Vector3(-0.58f, -0.54f, 0.06f));
        b.eye = Shapes.Point("gunner eye", b.cradle, new Vector3(-0.50f, 0.64f, -0.70f));
    }

    // KPV 14.5 mm on a pedestal: the gunner stands... sits behind it on a seat bolted to the bed
    internal static void Kpv(Transform body, Vector3 bed, TechnicalModel.Built b)
    {
        TechMaterials();
        Cast(body, "kpv mount", tOlive, false, 0, s =>
        {
            s.Home().At(bed + new Vector3(0, 0.02f, 0), new Vector3(-90f, 0, 0)); s.seg = 24;
            s.Rev(0, 0, 0f, 0.36f, 0.04f, 0.36f, 0.05f, 0.1f, 0.62f, 0.075f, 0.66f, 0.1f, 0.70f, 0f);
            s.Home(); s.seg = 28;
            for (int i = 0; i < 3; i++) { float a = i / 3f * Mathf.PI * 2; Bar(s, bed + new Vector3(Mathf.Cos(a) * 0.34f, 0.04f, Mathf.Sin(a) * 0.34f), bed + new Vector3(Mathf.Cos(a) * 0.08f, 0.45f, Mathf.Sin(a) * 0.08f), 0.035f, 0.035f, 0.006f); }
        });
        b.yaw = Shapes.Point("gun yaw", body, bed + new Vector3(0, 0.72f, 0));
        b.cradle = Shapes.Point("gun cradle", b.yaw, Vector3.zero);
        Cast(b.yaw, "kpv seat", tOlive, false, 0, s =>
        {
            s.Home().Box(new Vector3(0, -0.33f, -0.85f), new Vector3(0.34f, 0.05f, 0.30f), 0.02f);
            s.Box(new Vector3(0, -0.36f, -0.5f), new Vector3(0.05f, 0.04f, 0.6f), 0.008f);                          // the arm out to it from the pedestal
            s.Home().BoxAt(new Vector3(0, -0.16f, -1.0f), new Vector3(-10f, 0, 0), new Vector3(0.32f, 0.3f, 0.04f), 0.015f);
            s.Home();
        });
        Cast(b.cradle, "kpv gun", mSteel, false, 0, s =>
        {
            s.Home().Box(new Vector3(0, 0, -0.05f), new Vector3(0.15f, 0.18f, 0.82f), 0.012f);
            s.Box(new Vector3(0, 0.11f, -0.1f), new Vector3(0.12f, 0.04f, 0.5f), 0.008f);
            s.Home().At(new Vector3(0, 0, 0.36f)); s.seg = 22;
            s.Rev(0, 0, 0f, 0.05f, 0.1f, 0.05f, 0.11f, 0.042f, 1.05f, 0.042f, 1.06f, 0.026f, 1.32f, 0.024f, 1.33f, 0.034f, 1.52f, 0.036f, 1.52f, 0.0145f);
            s.Home();
            for (int i = 0; i < 10; i++) for (int k = 0; k < 6; k++) { float a = k / 6f * 360f; s.Home().BoxAt(new Vector3(0, 0, 0.55f + i * 0.08f) + Quaternion.Euler(0, 0, a) * new Vector3(0.043f, 0, 0), new Vector3(0, 0, a), new Vector3(0.004f, 0.016f, 0.03f), 0.001f); }   // jacket holes' rims
            foreach (float x in new[] { -0.07f, 0.07f }) s.Home().BoxAt(new Vector3(x, -0.02f, -0.5f), new Vector3(10f, 0, 0), new Vector3(0.028f, 0.14f, 0.028f), 0.006f);   // spade grips
            s.Home().Box(new Vector3(0, 0.05f, -0.47f), new Vector3(0.14f, 0.025f, 0.03f), 0.005f);
            s.Home();
        });
        Cast(b.cradle, "kpv box", tOlive, false, 0, s =>
        {
            s.Home().Box(new Vector3(0.24f, -0.02f, 0.05f), new Vector3(0.22f, 0.32f, 0.42f), 0.02f);
            s.Box(new Vector3(0.24f, 0.15f, 0.05f), new Vector3(0.24f, 0.02f, 0.44f), 0.006f);
            s.Box(new Vector3(0, -0.11f, 0.05f), new Vector3(0.16f, 0.08f, 0.62f), 0.015f);
            s.Box(new Vector3(0, 0.14f, -0.1f), new Vector3(0.02f, 0.18f, 0.02f), 0.004f);
            s.Home().At(new Vector3(0, 0.27f, -0.1f)); s.seg = 24; s.Ring(0, 0, 0f, 0.06f, 0.004f, 0.064f, 0f, 0.068f, -0.004f, 0.064f); s.Home(); s.seg = 28;
        });
        b.muzzleA = b.muzzleB = Shapes.Point("muzzle", b.cradle, new Vector3(0, 0, 1.92f));
        b.gunnerSeat = Shapes.Point("gunner seat", b.yaw, new Vector3(0, -0.305f, -0.85f));
        b.gunnerHandL = Shapes.Point("gunner hand L", b.cradle, new Vector3(-0.07f, 0.0f, -0.50f));
        b.gunnerHandR = Shapes.Point("gunner hand R", b.cradle, new Vector3(0.07f, 0.0f, -0.50f));
        b.gunnerFootL = Shapes.Point("gunner foot L", b.yaw, new Vector3(-0.15f, -0.68f, -0.40f));
        b.gunnerFootR = Shapes.Point("gunner foot R", b.yaw, new Vector3(0.15f, -0.68f, -0.40f));
        b.eye = Shapes.Point("gunner eye", b.cradle, new Vector3(0, 0.46f, -0.95f));
    }
}
