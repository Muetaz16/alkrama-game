// The street shops. The facade kit (CityDetail.Kit) puts "shop_open" bays on the ground floors along the streets: a
// roller shutter half raised over a black backing, with the solid web-city building behind it. Here each one that
// can be opened is turned into a real little shop:
//   - the shutter and the black backing are taken out of the merged kit meshes, and the old wall behind is cut along
//     the opening (the same cut as the doors and windows of the buildings you can storm: Interiors.Carve)
//   - the shutter comes back rolled up near the top, so a man can walk in under it
//   - behind it a room of the depth the building allows (up to five and a half metres): tiled floor, plastered walls,
//     a ceiling with a fluorescent tube and a fill light, so it is neither empty nor black
//   - stocked as a grocer, a clothes shop, a barber, a household-goods shop or a cleaning-supplies shop
//   - and given, at random over the map, what waits inside (ShopFront): nothing, men who come out, men hidden beside
//     the opening, or mines on the floor
// It runs inside Interiors.Apply, after the buildings are planned and before the one cut of the city meshes, so
// everything it makes is undone by the same Restore.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class Interiors
{
    const int MaxShops = 44;
    const float ShopCeil = 2.9f;                  // x sy: the ceiling of a shop (the storey is 3.2 m)
    const float ShutterTop = 2.38f;               // x sy: the underside of the shutter box over the opening
    const float ShutterRolled = 2.04f;            // x sy: the bottom edge of the rolled-up shutter

    static Material[] mGoods; static Material mMirror, mLeather, mTube, mPlastic;

    static void ShopMaterials()
    {
        var cols = new[]
        {
            new Color(0.70f, 0.14f, 0.10f), new Color(0.86f, 0.66f, 0.16f), new Color(0.16f, 0.42f, 0.22f), new Color(0.14f, 0.28f, 0.58f),
            new Color(0.88f, 0.86f, 0.80f), new Color(0.82f, 0.42f, 0.14f), new Color(0.46f, 0.16f, 0.40f), new Color(0.24f, 0.58f, 0.64f),
            new Color(0.62f, 0.52f, 0.36f), new Color(0.12f, 0.12f, 0.13f),
        };
        mGoods = cols.Select((c, i) => Mat("Goods" + i, c, smooth: 0.32f, tex: "NoiseGrey")).ToArray();
        mMirror = Mat("Mirror", new Color(0.62f, 0.66f, 0.68f), smooth: 0.93f, metal: 0.95f);
        mLeather = Mat("BarberLeather", new Color(0.34f, 0.06f, 0.05f), smooth: 0.45f, tex: "NoiseGrey");
        mPlastic = Mat("ShopPlastic", new Color(0.80f, 0.80f, 0.76f), smooth: 0.38f, tex: "NoiseGrey");
        mTube = Mat("FluorescentTube", new Color(0.95f, 0.97f, 1f), smooth: 0.5f);
        mTube.EnableKeyword("_EMISSION"); mTube.SetColor("_EmissionColor", new Color(2.2f, 2.3f, 2.4f)); mTube.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(mTube);
        farMats.Add(mTube);
    }

    // a shop's room, in its own frame: x along the street wall from the middle of the opening, z into the building
    // from the old wall's face, y up from the shop floor
    class ShopRoom
    {
        public Vector3 C, f, n; public float yF, sy, W, wl, wr, D;      // C: middle of the opening on the old wall at y 0
        public readonly Dictionary<Material, Buf> vis = new(); public readonly Buf[] col = { null, new Buf(), new Buf() };
        public System.Random rnd;
        public Vector3 P(float x, float z, float y) => C + f * x - n * z + Vector3.up * (yF + y);
        public Buf Vis(Material m) { if (!vis.TryGetValue(m, out var b)) vis[m] = b = new Buf(); return b; }
        public float R() => (float)rnd.NextDouble();
        public float R(float a, float b) => a + (b - a) * R();
        public void Box(Material m, float x0, float x1, float z0, float z1, float y0, float y1, int collide = 0, int mask = 63)
        {
            if (x1 - x0 < 0.004f || z1 - z0 < 0.004f || y1 - y0 < 0.003f) return;
            var c = new Vector3[8];
            for (int k = 0; k < 8; k++) c[k] = P((k & 1) != 0 ? x1 : x0, (k & 4) != 0 ? z1 : z0, (k & 2) != 0 ? y1 : y0);
            var ctr = Vector3.zero; foreach (var q in c) ctr += q; ctr /= 8f;
            for (int fc = 0; fc < 6; fc++)
            {
                var F = Faces[fc];
                if (m && (mask >> fc & 1) != 0) Quad(Vis(m), c[F[0]], c[F[1]], c[F[2]], c[F[3]], ctr);
                if (collide != 0) Quad(col[collide], c[F[0]], c[F[1]], c[F[2]], c[F[3]], ctr);
            }
        }
    }

    static string ShopFronts(Transform root, Mesh holder, Dictionary<MeshFilter, HashSet<int>> remove, List<Wall> walls, List<Plan> plans, List<Bld> blds, Transform city)
    {
        ShopMaterials();
        var shopsRoot = new GameObject("Shops"); shopsRoot.transform.SetParent(root, false);
        var rooms = new List<Bounds>(); var why = new Dictionary<string, int>(); int made = 0, tris = 0;
        var kinds = new int[5]; var modes = new int[4];
        void No(string s) => why[s] = why.TryGetValue(s, out int k) ? k + 1 : 1;

        foreach (var c in shutters.OrderBy(s => s.c.x * 0.37f + s.c.z))
        {
            if (made >= MaxShops) break;
            // the half-raised shutter of a shop_open bay: its axis along the wall, its height
            float cxx = 0, cxz = 0, czz = 0; foreach (var q in c.pts) { var d = q - c.c; cxx += d.x * d.x; cxz += d.x * d.z; czz += d.z * d.z; }
            float ang = 0.5f * Mathf.Atan2(2 * cxz, cxx - czz); var f = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            float u0 = float.MaxValue, u1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var q in c.pts) { float u = Vector3.Dot(q - c.c, f); u0 = Mathf.Min(u0, u); u1 = Mathf.Max(u1, u); y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y); }
            float W = u1 - u0, sy = y1 / 2.4f;
            if (W < 2.2f || W > 4.6f || sy < 0.85f || sy > 1.3f) { No("not a shop shutter"); continue; }
            float yG = y1 - 2.4f * sy;
            if (Mathf.Abs(y0 - yG - 1.35f * sy) > 0.15f) { No("shutter down (a closed shop)"); continue; }
            var mid = c.c + f * ((u0 + u1) * 0.5f); mid.y = yG;

            // which side the old wall is on: under the shutter there is nothing but the black backing, then the wall
            var perp = new Vector3(-f.z, 0, f.x); Vector3 n = default; RaycastHit wh = default; bool found = false;
            foreach (float s in new[] { 1f, -1f })
                if (WallHit(new Vector3(mid.x, yG + 0.7f, mid.z) - perp * s * 0.05f, perp * s, 0.6f, city, out var h)) { n = -perp * s; wh = h; found = true; break; }
            if (!found) { No("no old wall behind it"); continue; }
            var C = new Vector3(wh.point.x, 0, wh.point.z);
            C += f * Vector3.Dot(mid - C, f);                                         // on the wall, level with the middle of the opening
            // the building behind it, from the map (the old wall can stand up to most of a metre off the footprint's edge)
            var probe = C - n * 1.0f;
            var b = blds.FirstOrDefault(x => probe.x >= x.minX - 0.5f && probe.x <= x.maxX + 0.5f && probe.z >= x.minZ - 0.5f && probe.z <= x.maxZ + 0.5f && Inside(x.poly, probe));
            if (b == null) { No("no footprint behind it"); continue; }
            if (b.ruined) { No("ruined building"); continue; }
            if (plans.Any(p => p.b == b)) { No("a building that is opened whole"); continue; }
            // how deep and how wide the building lets the room be
            float Exit(Vector3 from, Vector3 dir)
            {
                float best = 30f;
                for (int i = 0; i < b.poly.Count; i++)
                {
                    var a = b.poly[i]; var e = b.poly[(i + 1) % b.poly.Count] - a;
                    float det = dir.x * e.z - dir.z * e.x; if (Mathf.Abs(det) < 1e-5f) continue;
                    var ap = a - from; float t = (ap.x * e.z - ap.z * e.x) / det, s = (ap.x * dir.z - ap.z * dir.x) / det;
                    if (t > 0.05f && s >= 0f && s <= 1f) best = Mathf.Min(best, t);
                }
                return best;
            }
            float D = Mathf.Min(5.5f, 1.0f + Exit(C - n * 1.0f, -n) - 0.45f);
            if (D < 2.8f) { No("building too shallow"); continue; }
            var midRoom = C - n * (D * 0.5f);
            float wl = Mathf.Min(W * 0.5f + 1.4f, Exit(midRoom, -f) - 0.35f), wr = Mathf.Min(W * 0.5f + 1.4f, Exit(midRoom, f) - 0.35f);
            if (wl < W * 0.5f + 0.15f || wr < W * 0.5f + 0.15f) { No("building too narrow"); continue; }
            // inside the old box nothing may stand (the box is a hollow shell), and no other shop may be there
            var rot = Quaternion.LookRotation(-n, Vector3.up);
            var box = new Bounds(midRoom + f * ((wr - wl) * 0.5f) + Vector3.up * (yG + 1.5f), Vector3.zero);
            foreach (var q in new[] { C - f * wl, C + f * wr, C - f * wl - n * D, C + f * wr - n * D }) box.Encapsulate(q + Vector3.up * (yG + 0.2f));
            box.Encapsulate(box.center + Vector3.up * 1.4f); box.Expand(0.3f);
            if (rooms.Any(r => r.Intersects(box))) { No("next to another shop"); continue; }
            var halfIn = new Vector3((wl + wr) * 0.5f - 0.35f, 0.9f, D * 0.5f - 0.35f);
            var ctrIn = C - n * (D * 0.5f) + f * ((wr - wl) * 0.5f) + Vector3.up * (yG + 1.4f);
            var inWay = Physics.OverlapBox(ctrIn, halfIn, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (inWay.Length > 0) { No("not empty inside"); continue; }
            // the street in front: its height (the shop floor meets it), and something standing in the way
            float yStreet = yG;
            if (Physics.Raycast(C + n * 1.0f + Vector3.up * (yG + 2f), Vector3.down, out var gh, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) yStreet = gh.point.y;
            if (Mathf.Abs(yStreet - yG) > 0.3f) { No("street not level with it"); continue; }
            bool blocked = Physics.CheckBox(C + n * 1.2f + Vector3.up * (yG + 1.1f), new Vector3(W * 0.3f, 0.6f, 0.4f), Quaternion.LookRotation(n), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            // the black backing under the shutter
            var dark = darks.FirstOrDefault(d => Mathf.Abs(Vector3.Dot(d.c - mid, f)) < 0.4f && Flat(d.c - mid).magnitude < 0.6f && d.pts.Min(q => q.y) < yG + 0.15f && d.pts.Max(q => q.y) < yG + 1.7f * sy);

            // ---- take the kit pieces out, cut the wall ----
            void TakeComp(Comp k) { if (k == null) return; if (!remove.TryGetValue(k.mf, out var set)) remove[k.mf] = set = new HashSet<int>(); foreach (int t in k.tris) set.Add(t); }
            TakeComp(c); TakeComp(dark);
            var w = new Wall { f = f, n = n, L = W + 3f, free = true, O = C - f * (W * 0.5f + 1.5f) };
            w.holes.Add(new Hole { u0 = 1.5f + 0.02f, u1 = 1.5f + W - 0.02f, y0 = yG - 0.3f, y1 = yG + ShutterTop * sy });
            w.box = new Bounds(C + Vector3.up * 2f, Vector3.zero);
            w.box.Encapsulate(w.O - n * 0.6f - f * 0.6f - Vector3.up); w.box.Encapsulate(w.O + f * (w.L + 0.6f) + n * 0.8f + Vector3.up * (yG + 4.5f));
            w.box.Encapsulate(w.O + f * (w.L + 0.6f) - n * 0.6f); w.box.Encapsulate(w.O - f * 0.6f + n * 0.8f);
            walls.Add(w);
            rooms.Add(box);

            // ---- the room ----
            var r = new ShopRoom { C = C, f = f, n = n, yF = yG + 0.02f, sy = sy, W = W, wl = wl, wr = wr, D = D, rnd = new System.Random(7919 * (made + 1) + Mathf.RoundToInt(C.x * 13 + C.z)) };
            var kind = (ShopFront.Kind)r.rnd.Next(5);
            float roll = r.R();
            var mode = roll < 0.28f ? ShopFront.Mode.Empty : roll < 0.54f ? ShopFront.Mode.Sortie : roll < 0.80f ? ShopFront.Mode.Ambush : ShopFront.Mode.Mined;
            if (mode == ShopFront.Mode.Sortie && blocked) mode = ShopFront.Mode.Ambush;
            BuildShopShell(r, mWall[r.rnd.Next(mWall.Length)]);
            Stock(r, kind);

            var go = new GameObject($"Shop {made} ({kind}, {mode})"); go.transform.SetParent(shopsRoot.transform, false);
            go.transform.SetPositionAndRotation(C + n * 0.15f + Vector3.up * r.yF, Quaternion.LookRotation(n, Vector3.up));
            var sf = go.AddComponent<ShopFront>(); sf.kind = kind; sf.mode = mode; sf.width = W; sf.depth = D;
            sf.inside = r.P(0, 1.0f, 0);                                                    // in the clear strip behind the shutter (the counters stand further in)
            sf.hides = new[] { r.P(-(W * 0.5f + 0.45f), 0.75f, 0), r.P(W * 0.5f + 0.45f, 0.75f, 0) };
            if (wl < W * 0.5f + 0.75f) sf.hides = new[] { sf.hides[1] }; else if (wr < W * 0.5f + 0.75f) sf.hides = new[] { sf.hides[0] };
            sf.mines = new[] { r.P(r.R(-0.5f, 0.5f), Mathf.Min(1.1f, D * 0.3f), 0), r.P(r.R(-0.4f, 0.4f), D - 1.0f, 0) };
            if (mode == ShopFront.Mode.Sortie)
            {
                var ed = go.AddComponent<EnemyDoorway>(); ed.inside = r.P(0, 1.0f, 0); ed.window = false; ed.sill = 0f;
            }
            // the walkable map: across the sill, in case the bake leaves a seam there
            var lkGo = new GameObject("Shop link"); lkGo.transform.SetParent(go.transform, false);
            var a = C + n * 1.1f + Vector3.up * yStreet; var bIn = r.P(0, 1.2f, 0); lkGo.transform.position = (a + bIn) / 2;
            var lk = lkGo.AddComponent<Unity.AI.Navigation.NavMeshLink>(); lk.agentTypeID = 0; lk.startPoint = a - lkGo.transform.position; lk.endPoint = bIn - lkGo.transform.position; lk.width = Mathf.Min(1.6f, W - 0.6f); lk.bidirectional = true;
            // a fluorescent tube's light: no shadows, warm or cold by the trade
            var lg = new GameObject("Shop light").AddComponent<Light>(); lg.transform.SetParent(go.transform, false);
            lg.transform.position = r.P((wr - wl) * 0.5f, D * 0.55f, ShopCeil * sy - 0.35f);
            lg.type = LightType.Point; lg.range = Mathf.Max(D, wl + wr) + 1.5f; lg.intensity = 3.6f; lg.shadows = LightShadows.None;
            lg.color = kind == ShopFront.Kind.Clothes || kind == ShopFront.Kind.Barber ? new Color(1f, 0.90f, 0.78f) : new Color(0.92f, 0.97f, 1f);

            // ---- meshes ----
            foreach (var kv in r.vis)
            {
                if (kv.Value.v.Count == 0) continue;
                var mesh = ToMesh(kv.Value, $"shop{made}_{kv.Key.name}", true); AssetDatabase.AddObjectToAsset(mesh, holder);
                var mg = new GameObject(kv.Key.name.Replace("Interior_", "")); mg.transform.SetParent(go.transform, false); mg.isStatic = true;
                mg.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                mg.layer = farMats.Contains(kv.Key) || kv.Key == mShopIn ? 0 : 20;
                mg.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = mg.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = noShadow.Contains(kv.Key) || kv.Key == mTube ? ShadowCastingMode.Off : ShadowCastingMode.On;
                tris += kv.Value.t.Count / 3;
            }
            foreach (var (i, name) in new[] { (1, "Interior wall collision"), (2, "Interior wood furniture collision") })
            {
                if (r.col[i].v.Count == 0) continue;
                var mesh = ToMesh(r.col[i], $"shop{made}_col{i}", false); AssetDatabase.AddObjectToAsset(mesh, holder);
                var cg = new GameObject(name); cg.transform.SetParent(go.transform, false); cg.isStatic = true;
                cg.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                cg.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            kinds[(int)kind]++; modes[(int)mode]++; made++;
        }
        return $"{made} shops opened from {shutters.Count} shutters ({string.Join(", ", Enumerable.Range(0, 5).Select(i => $"{kinds[i]} {(ShopFront.Kind)i}"))}; "
             + $"{string.Join(", ", Enumerable.Range(0, 4).Select(i => $"{modes[i]} {(ShopFront.Mode)i}"))}), {tris / 1000}k triangles. Not taken: "
             + string.Join(", ", why.OrderByDescending(k => k.Value).Select(k => $"{k.Value} x {k.Key}"));
    }

    // floor, walls, ceiling, the inner leaf round the opening, the shutter rolled up, the tube on the ceiling
    static void BuildShopShell(ShopRoom r, Material wall)
    {
        float H = ShopCeil * r.sy, T = PartT, wl = r.wl, wr = r.wr, D = r.D, hw = r.W * 0.5f, top = ShutterTop * r.sy - 0.02f;
        const int NoFront = 63 & ~16;                                                       // the face towards the street lies on the old wall: not drawn
        r.Box(mConc, -wl - T, wr + T, -0.02f, D + T, -0.14f, -0.012f, 1);
        r.Box(mTile, -wl, wr, Leaf, D, -0.012f, 0f, 0, Top);
        r.Box(mStone, -hw, hw, -0.32f, Leaf, -0.14f, 0.005f, 1);                            // the sill across the opening
        r.Box(wall, -wl - T, -wl, 0.01f, D, -0.02f, H, 1);                                  // side walls
        r.Box(wall, wr, wr + T, 0.01f, D, -0.02f, H, 1);
        r.Box(wall, -wl - T, wr + T, D, D + T, -0.02f, H, 1);                               // back wall
        r.Box(mCeil, -wl - T, wr + T, 0.01f, D + T, H, H + 0.16f, 1, Bottom);              // ceiling
        r.Box(wall, -wl, -hw, 0.01f, Leaf, -0.02f, H, 1, NoFront);                          // the inner leaf round the opening
        r.Box(wall, hw, wr, 0.01f, Leaf, -0.02f, H, 1, NoFront);
        r.Box(wall, -hw, hw, 0.01f, Leaf, top, H, 1, NoFront);
        r.Box(mWoodL, -wl, wr, Leaf, Leaf + 0.02f, -0.01f, 0.12f, 0);                       // skirting along the front
        // the shutter, rolled up under its box, its bottom rail, the two guide channels down the sides
        r.Box(mShopIn, -hw, hw, -0.12f, -0.06f, ShutterRolled * r.sy, top, 0);
        r.Box(mMetal, -hw, hw, -0.13f, -0.05f, ShutterRolled * r.sy - 0.04f, ShutterRolled * r.sy, 0);
        r.Box(mMetal, -hw - 0.05f, -hw + 0.02f, -0.14f, -0.04f, 0f, top, 0);
        r.Box(mMetal, hw - 0.02f, hw + 0.05f, -0.14f, -0.04f, 0f, top, 0);
        // the tube and its fitting
        float tz0 = D * 0.35f, tz1 = Mathf.Min(D - 0.4f, tz0 + 1.25f), tx = (wr - wl) * 0.5f;
        r.Box(mPlastic, tx - 0.07f, tx + 0.07f, tz0 - 0.04f, tz1 + 0.04f, H - 0.06f, H, 0);
        r.Box(mTube, tx - 0.022f, tx + 0.022f, tz0, tz1, H - 0.10f, H - 0.06f, 0);
        // a little of the war: plaster and dust swept to the walls
        for (int k = 0; k < 3; k++) { float x = r.R(-wl + 0.2f, wr - 0.6f), z = r.R(Leaf + 0.3f, D - 0.6f); r.Box(mPlaster, x, x + r.R(0.15f, 0.4f), z, z + r.R(0.1f, 0.3f), 0f, r.R(0.01f, 0.04f), 0); }
    }

    // ---------- what is on the shelves ----------
    static Material Goods(ShopRoom r, params int[] pick) => mGoods[pick.Length > 0 ? pick[r.rnd.Next(pick.Length)] : r.rnd.Next(mGoods.Length)];

    // a steel shelving unit along a wall (x0..x1 along x at z0..z1), with boards at the given heights, and goods on them
    static void Shelving(ShopRoom r, float x0, float x1, float z0, float z1, float h, int boards, System.Action<float, float, float, float, float> fill, bool alongZ = false)
    {
        // alongZ: the unit stands against a side wall, its length along z; then x0..x1 is its depth and z0..z1 its length
        if (!alongZ)
        {
            foreach (float x in new[] { x0, x1 - 0.03f }) r.Box(mMetal, x, x + 0.03f, z0, z1, 0f, h, 2);
            r.Box(mWoodL, x0, x1, z1 - 0.015f, z1, 0f, h, 0);
            for (int k = 0; k < boards; k++) { float y = 0.08f + k * (h - 0.12f) / Mathf.Max(1, boards - 1); r.Box(mWoodL, x0, x1, z0, z1, y, y + 0.022f, 2); if (y < h - 0.25f) fill(x0 + 0.04f, x1 - 0.04f, z0 + 0.02f, z1 - 0.03f, y + 0.022f); }
        }
        else
        {
            foreach (float z in new[] { z0, z1 - 0.03f }) r.Box(mMetal, x0, x1, z, z + 0.03f, 0f, h, 2);
            float back = x0 < 0 ? x0 : x1 - 0.015f; r.Box(mWoodL, back, back + 0.015f, z0, z1, 0f, h, 0);
            for (int k = 0; k < boards; k++) { float y = 0.08f + k * (h - 0.12f) / Mathf.Max(1, boards - 1); r.Box(mWoodL, x0, x1, z0, z1, y, y + 0.022f, 2); if (y < h - 0.25f) fill(x0 + 0.03f, x1 - 0.03f, z0 + 0.04f, z1 - 0.04f, y + 0.022f); }
        }
    }

    // rows of small things on a board: a, b along the board's length (x or z), the other axis across its depth
    static void Row(ShopRoom r, float x0, float x1, float z0, float z1, float y, float wMin, float wMax, float hMin, float hMax, float maxH, params int[] cols)
    {
        bool alongX = x1 - x0 >= z1 - z0; float a = alongX ? x0 : z0, end = alongX ? x1 : z1, d0 = alongX ? z0 : x0, d1 = alongX ? z1 : x1;
        while (a < end - wMin)
        {
            float wdt = Mathf.Min(r.R(wMin, wMax), end - a), hgt = Mathf.Min(r.R(hMin, hMax), maxH); var m = Goods(r, cols);
            if (r.R() < 0.1f) { a += wdt; continue; }                        // a gap: sold, or looted
            float dd = Mathf.Min(d1 - d0, r.R(0.12f, 0.3f));
            if (alongX) r.Box(m, a, a + wdt - 0.008f, d1 - dd, d1, y, y + hgt, 0); else r.Box(m, d1 - dd, d1, a, a + wdt - 0.008f, y, y + hgt, 0);
            a += wdt;
        }
    }

    static void Stock(ShopRoom r, ShopFront.Kind kind)
    {
        float wl = r.wl, wr = r.wr, D = r.D, hw = r.W * 0.5f, z0 = Leaf + 1.35f;            // the front of the shop stays clear: the way in, and room beside the opening
        float H = ShopCeil * r.sy, sh = Mathf.Min(2.05f, H - 0.4f);
        System.Action<float, float, float, float, float> cans = (a, b, c, d, y) => Row(r, a, b, c, d, y, 0.07f, 0.13f, 0.10f, 0.26f, 0.3f);
        System.Action<float, float, float, float, float> bottles = (a, b, c, d, y) => Row(r, a, b, c, d, y, 0.06f, 0.1f, 0.18f, 0.34f, 0.36f, 0, 1, 2, 3, 4, 6, 7);
        System.Action<float, float, float, float, float> folded = (a, b, c, d, y) => Row(r, a, b, c, d, y, 0.26f, 0.34f, 0.06f, 0.24f, 0.3f);
        System.Action<float, float, float, float, float> wares = (a, b, c, d, y) => Row(r, a, b, c, d, y, 0.16f, 0.34f, 0.12f, 0.32f, 0.34f, 4, 8, 9, 0, 3);
        switch (kind)
        {
            case ShopFront.Kind.Grocery:
                Shelving(r, -wl, -wl + 0.42f, z0, D - 0.5f, sh, 5, cans, true);
                Shelving(r, wr - 0.42f, wr, z0, D - 0.5f, sh, 5, cans, true);
                Shelving(r, -wl + 0.5f, wr - 1.2f, D - 0.42f, D, sh, 5, cans);
                // a drinks fridge in the back corner, its glass door dark, the bottles behind it
                r.Box(mWhite, wr - 1.1f, wr - 0.45f, D - 0.7f, D - 0.02f, 0f, 1.95f, 2);
                r.Box(mDark, wr - 1.06f, wr - 0.49f, D - 0.72f, D - 0.7f, 0.15f, 1.85f, 0);
                for (int k = 0; k < 4; k++) Row(r, wr - 1.04f, wr - 0.51f, D - 0.68f, D - 0.6f, 0.2f + k * 0.42f, 0.06f, 0.08f, 0.22f, 0.3f, 0.32f, 0, 2, 5, 7);
                // the counter and its scale, sacks of rice and flour, crates of vegetables by the door
                r.Box(mWoodL, -0.2f, 1.0f, z0 - 0.2f, z0 + 0.4f, 0f, 0.95f, 2); r.Box(mCounter, -0.25f, 1.05f, z0 - 0.25f, z0 + 0.45f, 0.95f, 0.99f, 2);
                r.Box(mMetal, 0.2f, 0.5f, z0, z0 + 0.25f, 0.99f, 1.12f, 0);
                for (int k = 0; k < 3; k++) { float x = -wl + 0.5f + k * 0.48f; if (x + 0.45f < -0.3f) r.Box(mFabric, x, x + 0.44f, D - 1.2f, D - 0.75f, 0f, r.R(0.45f, 0.62f), 2); }
                foreach (float x in new[] { -wl + 0.08f, wr - 0.58f }) for (int k = 0; k < 2; k++) { r.Box(mCard, x, x + 0.5f, Leaf + 0.85f - k * 0.02f, Leaf + 1.2f, k * 0.24f, k * 0.24f + 0.22f, 2); Row(r, x + 0.03f, x + 0.47f, Leaf + 0.88f, Leaf + 1.17f, k * 0.24f + 0.22f, 0.07f, 0.1f, 0.04f, 0.08f, 0.08f, 0, 1, 2, 5); }
                break;
            case ShopFront.Kind.Clothes:
                // rails of hanging clothes down both sides, folded piles on the back shelves, a mirror and the counter
                foreach (float side in new[] { -1f, 1f })
                {
                    float xw = side < 0 ? -wl + 0.32f : wr - 0.32f;
                    r.Box(mMetal, xw - 0.012f, xw + 0.012f, z0, D - 0.6f, 1.55f, 1.574f, 0);
                    foreach (float z in new[] { z0, D - 0.62f }) r.Box(mMetal, xw - 0.015f, xw + 0.015f, z, z + 0.03f, 0f, 1.57f, 2);
                    for (float z = z0 + 0.06f; z < D - 0.66f; z += r.R(0.06f, 0.1f))
                    { float len = r.R(0.65f, 1.05f); r.Box(Goods(r, 0, 2, 3, 4, 6, 7, 9), xw - 0.24f, xw + 0.24f, z, z + 0.025f, 1.52f - len, 1.5f, 0); }
                }
                Shelving(r, -wl + 0.6f, wr - 0.6f, D - 0.4f, D, sh, 5, folded);
                r.Box(mMirror, -0.35f, 0.35f, D - 0.43f, D - 0.415f, 0.3f, 1.9f, 0);
                r.Box(mWoodL, -0.6f, 0.6f, z0 + 0.3f, z0 + 0.9f, 0f, 0.9f, 2); r.Box(mCounter, -0.64f, 0.64f, z0 + 0.26f, z0 + 0.94f, 0.9f, 0.94f, 2);
                for (int k = 0; k < 3; k++) r.Box(Goods(r, 0, 3, 6, 9), -0.5f + k * 0.34f, -0.22f + k * 0.34f, z0 + 0.35f, z0 + 0.7f, 0.94f, 0.94f + 0.04f * (k + 1), 0);
                break;
            case ShopFront.Kind.Barber:
            {
                // the long mirror and the shelf under it along one wall, two chairs facing it, a bench along the other
                float xm = -wl;
                r.Box(mMirror, xm, xm + 0.015f, z0 - 0.4f, D - 0.4f, 1.0f, 1.95f, 0);
                r.Box(mWoodL, xm, xm + 0.38f, z0 - 0.4f, D - 0.4f, 0.78f, 0.84f, 2); r.Box(mWoodL, xm, xm + 0.36f, z0 - 0.4f, D - 0.4f, 0f, 0.78f, 2);
                Row(r, xm + 0.02f, xm + 0.3f, z0 - 0.35f, D - 0.45f, 0.84f, 0.05f, 0.09f, 0.1f, 0.24f, 0.26f, 0, 1, 2, 3, 4, 7);
                r.Box(mWhite, xm + 0.04f, xm + 0.4f, D - 1.0f, D - 0.55f, 0.6f, 0.86f, 2);                       // the basin
                for (int k = 0; k < 2; k++)
                {
                    float zc = z0 + 0.3f + k * 1.25f; if (zc > D - 0.9f) break; float xc = xm + 1.05f;
                    r.Box(mMetal, xc - 0.16f, xc + 0.16f, zc - 0.16f, zc + 0.16f, 0f, 0.06f, 2);               // the foot
                    r.Box(mMetal, xc - 0.05f, xc + 0.05f, zc - 0.05f, zc + 0.05f, 0.06f, 0.45f, 2);            // the column
                    r.Box(mLeather, xc - 0.26f, xc + 0.26f, zc - 0.26f, zc + 0.26f, 0.45f, 0.6f, 2);           // seat
                    r.Box(mLeather, xc + 0.2f, xc + 0.3f, zc - 0.26f, zc + 0.26f, 0.6f, 1.25f, 2);             // back, away from the mirror
                    r.Box(mLeather, xc + 0.21f, xc + 0.31f, zc - 0.12f, zc + 0.12f, 1.25f, 1.42f, 0);          // head rest
                    foreach (float s in new[] { -1f, 1f }) r.Box(mMetal, xc - 0.24f, xc + 0.2f, zc + s * 0.27f - 0.03f, zc + s * 0.27f + 0.03f, 0.68f, 0.73f, 0);   // arms
                    r.Box(mMetal, xc - 0.48f, xc - 0.3f, zc - 0.16f, zc + 0.16f, 0.12f, 0.16f, 0);            // foot rest
                }
                r.Box(mWoodL, wr - 0.45f, wr, z0 - 0.2f, D - 0.4f, 0.42f, 0.47f, 2);                            // the waiting bench
                foreach (float z in new[] { z0 - 0.15f, D - 0.5f }) r.Box(mMetal, wr - 0.42f, wr - 0.03f, z, z + 0.05f, 0f, 0.42f, 2);
                for (int k = 0; k < 2; k++) { float z = z0 + k * 1.1f; r.Box(Goods(r, 8, 4), wr - 0.015f, wr, z, z + 0.45f, 1.4f, 1.95f, 0); }   // pictures of hair styles
                break;
            }
            case ShopFront.Kind.Household:
                Shelving(r, -wl, -wl + 0.5f, z0, D - 0.5f, sh, 4, wares, true);
                Shelving(r, wr - 0.5f, wr, z0, D - 0.5f, sh, 4, wares, true);
                // plastic chairs stacked, buckets and basins, gas bottles, rolled rugs at the back
                for (int k = 0; k < 7; k++) { float y = k * 0.07f; var m = mGoods[k < 4 ? 4 : 3]; r.Box(m, -0.75f, -0.3f, D - 1.4f, D - 0.95f, 0.42f + y, 0.45f + y, k == 0 ? 2 : 0); r.Box(m, -0.75f, -0.3f, D - 0.99f, D - 0.95f, 0.45f + y, 0.85f + y, 0); }
                foreach (float x in new[] { -0.74f, -0.34f }) foreach (float z in new[] { D - 1.39f, D - 0.99f }) r.Box(mGoods[4], x, x + 0.03f, z, z + 0.03f, 0f, 0.42f, 0);
                for (int k = 0; k < 3; k++) { float x = 0.15f + k * 0.34f; r.Box(mGoods[k == 1 ? 9 : 2], x, x + 0.3f, D - 0.6f, D - 0.3f, 0f, 0.3f, 2); }
                for (int k = 0; k < 2; k++) { float x = wr - 1.05f + k * 0.3f; r.Box(mGoods[k == 0 ? 3 : 0], x, x + 0.26f, D - 1.6f, D - 1.34f, 0f, 0.85f, 2); }
                for (int k = 0; k < 3; k++) { float x = -wl + 0.6f + k * 0.22f; r.Box(mRug, x, x + 0.2f, D - 0.32f, D - 0.12f, 0f, r.R(1.1f, 1.6f), 0); }
                break;
            default:   // cleaning supplies
                Shelving(r, -wl, -wl + 0.4f, z0, D - 0.5f, sh, 5, bottles, true);
                Shelving(r, wr - 0.4f, wr, z0, D - 0.5f, sh, 5, bottles, true);
                Shelving(r, -wl + 0.5f, wr - 0.5f, D - 0.4f, D, sh, 5, bottles);
                // jerry cans of bleach on the floor, buckets, brooms and mops against the wall
                for (int k = 0; k < 5; k++) { float x = -0.9f + k * 0.26f; r.Box(mGoods[k % 2 == 0 ? 4 : 3], x, x + 0.22f, D - 1.0f, D - 0.72f, 0f, 0.34f, 2); r.Box(mGoods[0], x + 0.08f, x + 0.14f, D - 0.9f, D - 0.84f, 0.34f, 0.38f, 0); }
                for (int k = 0; k < 6; k++) { float x = wr - 0.5f - k * 0.08f; r.Box(mWood, x, x + 0.025f, D - 0.47f, D - 0.445f, 0f, 1.3f, 0); r.Box(mGoods[k % 3 == 0 ? 1 : 7], x - 0.07f, x + 0.095f, D - 0.5f, D - 0.42f, 0f, 0.1f, 0); }
                r.Box(mWoodL, -0.55f, 0.55f, z0 + 0.3f, z0 + 0.85f, 0f, 0.9f, 2); r.Box(mCounter, -0.6f, 0.6f, z0 + 0.26f, z0 + 0.89f, 0.9f, 0.94f, 2);
                break;
        }
    }
}
