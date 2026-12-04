using System.Collections.Generic;
using UnityEngine;

// The special forces' rigid-hull inflatable (RHIB), after the photographs of the 7.8 m black military boats: one
// continuous hypalon tube that runs from the stern cones along both sides and sweeps up round the bow, a deep-V hull
// in black GRP under it with a spray rail at the chine, a flat deck, a faceted enclosed wheelhouse with dark glass
// and a roof with a radome, a mast and two whips, two jockey seats behind it and the engine box at the stern with its
// pale grey non-slip lid. Everything is made here as smooth meshes (the tube is swept round its centreline, so it
// takes the light like the real one), in boat space: +z the bow, y = 0 the waterline, x to starboard.
public static class CommandoBoat
{
    public const float Length = 7.8f, Beam = 2.9f;
    const float TubeX = 1.175f, TubeR = 0.27f, TubeTipR = 0.215f, BowStart = 1.2f, BowLen = 2.35f, SternEnd = -3.75f, Transom = -3.30f;

    /// <summary>Deck height (boat space) at z: where the men in the boat stand.</summary>
    public static float DeckY(float z) => Mathf.Max(0.12f, KeelY(z) + 0.14f);

    /// <summary>Builds the boat under root (its own children only).</summary>
    public static void Build(Transform root)
    {
        // matt-sheen black hypalon (not metal: a rubberised fabric with a soft highlight), gloss black GRP, a charcoal
        // wheelhouse, near-black glass that mirrors the sky, grey non-slip deck, stainless fittings
        var mTube = Rp.Lit("RHIB_Tube", new Color(0.052f, 0.055f, 0.060f), 0f, 0.50f);
        var mHull = Rp.Lit("RHIB_Hull", new Color(0.042f, 0.044f, 0.048f), 0f, 0.66f);
        var mCab = Rp.Lit("RHIB_Cab", new Color(0.068f, 0.071f, 0.077f), 0.05f, 0.52f);
        var mGlass = Rp.Lit("RHIB_Glass", new Color(0.012f, 0.016f, 0.020f), 0.4f, 0.94f);
        var mDeck = Rp.Lit("RHIB_Deck", new Color(0.085f, 0.088f, 0.092f), 0f, 0.14f);
        var mLid = Rp.Lit("RHIB_Lid", new Color(0.46f, 0.47f, 0.47f), 0f, 0.22f);
        var mSteel = Rp.Lit("RHIB_Steel", new Color(0.62f, 0.63f, 0.64f), 1f, 0.74f);
        var mSeat = Rp.Lit("RHIB_Seat", new Color(0.075f, 0.075f, 0.078f), 0f, 0.30f);
        var mRope = Rp.Lit("RHIB_Rope", new Color(0.11f, 0.11f, 0.115f), 0f, 0.2f);

        var tube = new MB(); Tube(tube); tube.Emit(root, "Tube", mTube);
        var hull = new MB(); Hull(hull); hull.Emit(root, "Hull", mHull);
        var deck = new MB(); Deck(deck); deck.Emit(root, "Deck", mDeck);
        var cab = new MB(); var glass = new MB(); var steel = new MB(); var lid = new MB(); var seat = new MB(); var rope = new MB();
        Wheelhouse(cab, glass, steel);
        Seats(seat, steel);
        EngineBox(cab, lid, steel);
        Lifelines(rope, steel);
        cab.Emit(root, "Wheelhouse", mCab); glass.Emit(root, "Glass", mGlass); steel.Emit(root, "Fittings", mSteel);
        lid.Emit(root, "EngineLid", mLid); seat.Emit(root, "Seats", mSeat); rope.Emit(root, "Lifelines", mRope);
    }

    // ------------------------------------------------------------ shape ------------------------------------------------------------

    static float KeelY(float z) => -0.48f + 0.95f * Mathf.Pow(Smooth(1.0f, 3.6f, z), 2.2f);
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    static float TubeY(float z) => 0.30f + 0.47f * Mathf.Pow(Smooth(0.3f, BowStart + BowLen, z), 1.5f);
    static float TubeRad(float z)
    {
        if (z < Transom) return Mathf.Lerp(0.07f, TubeR, Mathf.Pow(Mathf.InverseLerp(SternEnd, Transom, z), 0.8f));   // the stern cone
        return Mathf.Lerp(TubeR, TubeTipR, Smooth(0.6f, BowStart + BowLen, z));
    }
    /// <summary>The tube's centreline x (starboard) at z, on the straight sides and round the bow.</summary>
    static float TubeXAt(float z)
    {
        if (z <= BowStart) return TubeX;
        float s = Mathf.Clamp01((z - BowStart) / BowLen); return TubeX * Mathf.Sqrt(1 - s * s);
    }

    static void Tube(MB b)
    {
        // centreline from the port stern cone, up the port side, round the bow and back down to the starboard cone
        var side = new List<float>();
        for (float z = SternEnd; z < Transom; z += 0.05f) side.Add(z);
        for (float z = Transom; z < BowStart; z += 0.12f) side.Add(z);
        var path = new List<Vector3>(); var rad = new List<float>();
        foreach (var z in side) { path.Add(new Vector3(-TubeX, TubeY(z), z)); rad.Add(TubeRad(z)); }
        for (int i = 0; i <= 60; i++)
        {
            float th = Mathf.PI * i / 60f;                                    // 0 = port, pi/2 = the tip, pi = starboard
            float x = -TubeX * Mathf.Cos(th), z = BowStart + BowLen * Mathf.Sin(th);
            path.Add(new Vector3(x, TubeY(z), z)); rad.Add(TubeRad(z));
        }
        for (int i = side.Count - 1; i >= 0; i--) { float z = side[i]; path.Add(new Vector3(TubeX, TubeY(z), z)); rad.Add(TubeRad(z)); }
        b.Sweep(path, rad, 28, true);
    }

    // the hull: sections from the transom to the stem, each keel -> chine -> spray rail -> up under the tube
    static Vector2[] Section(float z)
    {
        float tx = TubeXAt(z), ty = TubeY(z), r = TubeRad(z);
        float yk = KeelY(z);
        float sheerX = Mathf.Max(0.02f, tx - r * 0.35f), sheerY = ty - r * 0.93f;
        float xc = Mathf.Max(0.01f, Mathf.Min(sheerX - 0.05f, 0.98f * Mathf.Sqrt(Mathf.Clamp01(1 - Mathf.Pow(Mathf.Max(0, z - 0.9f) / 2.7f, 2)))));
        float yc = Mathf.Min(sheerY - 0.04f, yk + xc * Mathf.Tan(21f * Mathf.Deg2Rad));
        return new[] { new Vector2(0, yk), new Vector2(xc * 0.5f, yk + xc * 0.5f * Mathf.Tan(23f * Mathf.Deg2Rad)), new Vector2(xc, yc), new Vector2(xc + 0.045f, yc + 0.005f), new Vector2(sheerX, sheerY) };
    }

    static void Hull(MB b)
    {
        var zs = new List<float>(); for (float z = Transom; z < 3.42f; z += 0.15f) zs.Add(z); zs.Add(3.42f);
        var secs = new List<Vector2[]>(); foreach (var z in zs) secs.Add(Section(z));
        int n = secs[0].Length;
        for (int side = -1; side <= 1; side += 2)
            for (int k = 0; k + 1 < n; k++)                                   // one strip per panel: hard keel and chine
            {
                var strip = new List<Vector3>();
                for (int i = 0; i < zs.Count; i++) { strip.Add(new Vector3(side * secs[i][k].x, secs[i][k].y, zs[i])); strip.Add(new Vector3(side * secs[i][k + 1].x, secs[i][k + 1].y, zs[i])); }
                b.Strip(strip, side < 0, new Vector3(0, 0.1f, 0));
            }
        // the transom: flat, closed up to the deck
        var t = secs[0]; var poly = new List<Vector3>();
        for (int k = 0; k < n; k++) poly.Add(new Vector3(t[k].x, t[k].y, Transom));
        for (int k = n - 1; k >= 0; k--) poly.Add(new Vector3(-t[k].x, t[k].y, Transom));
        b.Fan(poly, new Vector3(0, -0.15f, Transom), Vector3.back);
        // and the stem, closed where the hull runs into the bow tube
        var s = secs[secs.Count - 1]; float zs0 = zs[zs.Count - 1]; var bow = new List<Vector3>();
        for (int k = 0; k < n; k++) bow.Add(new Vector3(s[k].x, s[k].y, zs0));
        for (int k = n - 1; k >= 0; k--) bow.Add(new Vector3(-s[k].x, s[k].y, zs0));
        b.Fan(bow, Vector3.zero, Vector3.forward);
    }

    static void Deck(MB b)
    {
        var strip = new List<Vector3>();
        for (float z = Transom; z < 3.3f; z += 0.1f)
        {
            float w = Mathf.Max(0.02f, TubeXAt(z) - TubeRad(z) * 0.55f), y = DeckY(z);
            strip.Add(new Vector3(w, y, z)); strip.Add(new Vector3(-w, y, z));
        }
        b.Strip(strip, false, Vector3.up * 5f);
    }

    static void Wheelhouse(MB cab, MB glass, MB steel)
    {
        // a faceted cabin: vertical lower sides to the belt line, the upper sides lean in, the windscreen is raked
        float d = DeckY(0.6f), belt = d + 0.78f, roof = d + 1.58f;
        float zr = -0.15f, zf = 1.55f, zrT = -0.05f, zfT = 1.02f, hx = 0.78f, hxT = 0.63f;
        var c = new Vector3(0, d + 0.9f, 0.6f);
        Vector3 P(float x, float y, float z) => new(x, y, z);
        // lower band
        cab.Quad(P(-hx, d, zf), P(hx, d, zf), P(hx, belt, zf), P(-hx, belt, zf), c);
        cab.Quad(P(hx, d, zr), P(-hx, d, zr), P(-hx, belt, zr), P(hx, belt, zr), c);
        cab.Quad(P(hx, d, zf), P(hx, d, zr), P(hx, belt, zr), P(hx, belt, zf), c);
        cab.Quad(P(-hx, d, zr), P(-hx, d, zf), P(-hx, belt, zf), P(-hx, belt, zr), c);
        // upper band (windscreen, sides, back) and roof
        Vector3 fl = P(-hx, belt, zf), fr = P(hx, belt, zf), rl = P(-hx, belt, zr), rr = P(hx, belt, zr);
        Vector3 Fl = P(-hxT, roof, zfT), Fr = P(hxT, roof, zfT), Rl = P(-hxT, roof, zrT), Rr = P(hxT, roof, zrT);
        cab.Quad(fl, fr, Fr, Fl, c); cab.Quad(rr, rl, Rl, Rr, c); cab.Quad(fr, rr, Rr, Fr, c); cab.Quad(rl, fl, Fl, Rl, c);
        cab.Quad(Fl, Fr, Rr, Rl, c);
        // roof slab with a small overhang, and a visor over the windscreen
        cab.Box(new Vector3(0, roof + 0.03f, (zfT + zrT) * 0.5f + 0.04f), new Vector3(hxT * 2 + 0.12f, 0.06f, zfT - zrT + 0.2f), 0.02f);
        // glass: two windscreen panes with a mullion, the side windows, the back window - 6 mm proud of the panels
        Pane(glass, fl, fr, Fr, Fl, c, 0.05f, 0.06f, 0.02f);
        Pane(glass, fr, rr, Rr, Fr, c, 0.07f, 0.12f, 0.36f);
        Pane(glass, rl, fl, Fl, Rl, c, 0.07f, 0.36f, 0.12f);
        Pane(glass, rr, rl, Rl, Rr, c, 0.18f, 0.30f, 0.30f);
        cab.Box(Vector3.Lerp(Vector3.Lerp(fl, fr, 0.5f), Vector3.Lerp(Fl, Fr, 0.5f), 0.5f) + (Vector3.Lerp(fl, Fr, 0.5f) - c).normalized * 0.012f,
            new Vector3(0.07f, 0.95f, 0.05f), 0.01f, Quaternion.FromToRotation(Vector3.up, (Vector3.Lerp(Fl, Fr, 0.5f) - Vector3.Lerp(fl, fr, 0.5f)).normalized));
        // roof: radome, mast with two whips, a searchlight, grab rails along both edges
        float zm = (zfT + zrT) * 0.5f, ry = roof + 0.06f;
        cab.Cyl(new Vector3(0, ry, zm + 0.15f), new Vector3(0, ry + 0.17f, zm + 0.15f), 0.26f, 26);
        cab.Cyl(new Vector3(0, ry + 0.17f, zm + 0.15f), new Vector3(0, ry + 0.2f, zm + 0.15f), 0.2f, 26);
        steel.Cyl(new Vector3(0, ry, zrT + 0.12f), new Vector3(0, ry + 0.55f, zrT + 0.12f), 0.035f, 10);
        steel.Box(new Vector3(0, ry + 0.55f, zrT + 0.12f), new Vector3(0.5f, 0.04f, 0.04f), 0.008f);
        foreach (var s in new[] { -1f, 1f })
        {
            var a = new Vector3(s * 0.23f, ry + 0.57f, zrT + 0.12f);
            steel.Cyl(a, a + new Vector3(s * 0.08f, 0.95f, -0.22f), 0.009f, 6);
            steel.Cyl(new Vector3(s * (hxT - 0.04f), ry + 0.12f, zrT + 0.05f), new Vector3(s * (hxT - 0.04f), ry + 0.12f, zfT - 0.05f), 0.016f, 8);
            steel.Cyl(new Vector3(s * (hxT - 0.04f), ry, zrT + 0.1f), new Vector3(s * (hxT - 0.04f), ry + 0.12f, zrT + 0.1f), 0.014f, 8);
            steel.Cyl(new Vector3(s * (hxT - 0.04f), ry, zfT - 0.1f), new Vector3(s * (hxT - 0.04f), ry + 0.12f, zfT - 0.1f), 0.014f, 8);
        }
        cab.Cyl(new Vector3(0.32f, ry, zfT - 0.08f), new Vector3(0.32f, ry + 0.1f, zfT - 0.08f), 0.035f, 10);
        cab.Cyl(new Vector3(0.32f, ry + 0.16f, zfT - 0.16f), new Vector3(0.32f, ry + 0.16f, zfT + 0.04f), 0.075f, 16);
        glass.Cyl(new Vector3(0.32f, ry + 0.16f, zfT + 0.04f), new Vector3(0.32f, ry + 0.16f, zfT + 0.05f), 0.065f, 16);
        // the door in the back, a grab rail beside it
        cab.Box(new Vector3(0, d + 0.58f, zr - 0.012f), new Vector3(0.52f, 0.95f, 0.02f), 0.006f);
        steel.Cyl(new Vector3(0.34f, d + 0.5f, zr - 0.06f), new Vector3(0.34f, d + 1.2f, zr - 0.06f), 0.014f, 8);
    }

    static void Pane(MB glass, Vector3 a, Vector3 b, Vector3 c2, Vector3 d, Vector3 centre, float inset, float l, float r)
    {
        // a pane inside the quad a-b-c2-d (bottom a->b, top d->c2), "inset" from the top and bottom, l / r from the sides
        Vector3 L(Vector3 p, Vector3 q, float t) => Vector3.Lerp(p, q, t);
        float w = (b - a).magnitude; float tl = l / w, tr = 1 - r / w;
        float h = (d - a).magnitude; float tb = Mathf.Max(0.12f, inset / h), tt = 1 - inset / h;
        Vector3 A = L(L(a, b, tl), L(d, c2, tl), tb), B = L(L(a, b, tr), L(d, c2, tr), tb), C = L(L(a, b, tr), L(d, c2, tr), tt), D = L(L(a, b, tl), L(d, c2, tl), tt);
        var n = Vector3.Cross(B - A, D - A).normalized; if (Vector3.Dot(n, A - centre) < 0) n = -n;
        var o = n * 0.006f; glass.Quad(A + o, B + o, C + o, D + o, centre);
    }

    static void Seats(MB seat, MB steel)
    {
        // two jockey seats behind the wheelhouse: a padded saddle on a pedestal, a grab bar across the front
        foreach (var x in new[] { -0.42f, 0.42f })
        {
            float z = -0.85f, d = DeckY(z);
            seat.Box(new Vector3(x, d + 0.27f, z), new Vector3(0.36f, 0.54f, 0.5f), 0.03f);
            seat.Box(new Vector3(x, d + 0.62f, z - 0.02f), new Vector3(0.40f, 0.16f, 0.72f), 0.06f);
            seat.Box(new Vector3(x, d + 0.78f, z - 0.33f), new Vector3(0.38f, 0.22f, 0.10f), 0.04f);
            steel.Cyl(new Vector3(x - 0.17f, d + 0.66f, z + 0.42f), new Vector3(x + 0.17f, d + 0.66f, z + 0.42f), 0.016f, 8);
            steel.Cyl(new Vector3(x - 0.17f, d + 0.54f, z + 0.36f), new Vector3(x - 0.17f, d + 0.66f, z + 0.42f), 0.014f, 8);
            steel.Cyl(new Vector3(x + 0.17f, d + 0.54f, z + 0.36f), new Vector3(x + 0.17f, d + 0.66f, z + 0.42f), 0.014f, 8);
        }
    }

    static void EngineBox(MB cab, MB lid, MB steel)
    {
        // the inboard engine's box at the stern: charcoal sides, the pale grey non-slip lid of the photographs
        float z0 = Transom + 0.05f, z1 = -2.15f, d = DeckY(-2.7f);
        cab.Box(new Vector3(0, d + 0.27f, (z0 + z1) * 0.5f), new Vector3(1.25f, 0.50f, z1 - z0), 0.035f);
        lid.Box(new Vector3(0, d + 0.535f, (z0 + z1) * 0.5f), new Vector3(1.21f, 0.035f, z1 - z0 - 0.04f), 0.012f);
        foreach (var x in new[] { -0.5f, 0.5f }) steel.Cyl(new Vector3(x, d + 0.57f, z0 + 0.15f), new Vector3(x, d + 0.57f, z1 - 0.15f), 0.014f, 8);
        // a towing post and an aerial on the transom
        steel.Cyl(new Vector3(0, d + 0.55f, Transom + 0.12f), new Vector3(0, d + 0.85f, Transom + 0.12f), 0.035f, 12);
    }

    static void Lifelines(MB rope, MB steel)
    {
        // the grab line along the top of each tube, held by D-rings every 0.6 m
        foreach (var s in new[] { -1f, 1f })
        {
            var pts = new List<Vector3>(); var rad = new List<float>();
            for (int i = 0; i <= 16; i++)
            {
                float z = -2.9f + i * 0.3f;
                float x = TubeXAt(z), y = TubeY(z) + TubeRad(z) + 0.035f; bool ring = i % 2 == 0;
                pts.Add(new Vector3(s * x, y + (ring ? 0 : 0.012f), z)); rad.Add(0.011f);
                if (ring) steel.Box(new Vector3(s * x, y - 0.02f, z), new Vector3(0.05f, 0.045f, 0.07f), 0.01f);
            }
            rope.Sweep(pts, rad, 6, false);
        }
    }

    // ------------------------------------------------------------ mesh builder ------------------------------------------------------------

    sealed class MB
    {
        readonly List<Vector3> v = new(), n = new(); readonly List<int> t = new();

        public void Emit(Transform root, string name, Material m)
        {
            if (v.Count == 0) return;
            var mesh = new Mesh { name = "RHIB " + name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var go = new GameObject(name); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        // a flat polygon (convex), facing away from "inside"
        void Poly(IList<Vector3> p, Vector3 inside)
        {
            var nn = Vector3.Cross(p[1] - p[0], p[2] - p[0]); if (nn.sqrMagnitude < 1e-12f && p.Count > 3) nn = Vector3.Cross(p[2] - p[0], p[3] - p[0]);
            nn.Normalize(); var mid = Vector3.zero; foreach (var q in p) mid += q; mid /= p.Count;
            bool flip = Vector3.Dot(nn, mid - inside) < 0; if (flip) nn = -nn;
            int b = v.Count; foreach (var q in p) { v.Add(q); n.Add(nn); }
            for (int i = 1; i + 1 < p.Count; i++) { if (flip) { t.Add(b); t.Add(b + i + 1); t.Add(b + i); } else { t.Add(b); t.Add(b + i); t.Add(b + i + 1); } }
        }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside) => Poly(new[] { a, b, c, d }, inside);

        public void Fan(List<Vector3> p, Vector3 inside, Vector3 normal)
        {
            int b = v.Count; var mid = Vector3.zero; foreach (var q in p) mid += q; mid /= p.Count;
            v.Add(mid); n.Add(normal); foreach (var q in p) { v.Add(q); n.Add(normal); }
            for (int i = 0; i < p.Count; i++)
            {
                int i0 = b + 1 + i, i1 = b + 1 + (i + 1) % p.Count;
                bool ok = Vector3.Dot(Vector3.Cross(p[i] - mid, p[(i + 1) % p.Count] - mid), normal) > 0;
                if (ok) { t.Add(b); t.Add(i0); t.Add(i1); } else { t.Add(b); t.Add(i1); t.Add(i0); }
            }
        }

        /// <summary>A strip of quads from pairs of points (a0,b0, a1,b1 ...), smooth along the strip, facing away from
        /// "inside" (a point, or with flipSide mirrored for the port panels).</summary>
        public void Strip(List<Vector3> p, bool flip, Vector3 inside)
        {
            int b = v.Count, rows = p.Count / 2;
            var nrm = new Vector3[p.Count];
            for (int i = 0; i + 1 < rows; i++)
            {
                Vector3 a0 = p[2 * i], b0 = p[2 * i + 1], a1 = p[2 * i + 2], b1 = p[2 * i + 3];
                var f = Vector3.Cross(b0 - a0, a1 - a0) + Vector3.Cross(b1 - a1, a1 - b0);
                nrm[2 * i] += f; nrm[2 * i + 1] += f; nrm[2 * i + 2] += f; nrm[2 * i + 3] += f;
            }
            // orient: the panel normal must point away from the inside point (checked on the middle row)
            int mrow = rows / 2; var mid = (p[2 * mrow] + p[2 * mrow + 1]) * 0.5f;
            var test = nrm[2 * mrow] + nrm[2 * mrow + 1];
            bool rev = Vector3.Dot(test, mid - new Vector3(Mathf.Sign(mid.x) * 0f, inside.y, mid.z)) < 0;
            if (inside == Vector3.up * 5f) rev = test.y < 0;                // the deck faces up
            for (int i = 0; i < p.Count; i++) { v.Add(p[i]); var q = nrm[i].normalized; n.Add(rev ? -q : q); }
            for (int i = 0; i + 1 < rows; i++)
            {
                int a0 = b + 2 * i, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                if (!rev) { t.Add(a0); t.Add(b0); t.Add(a1); t.Add(b0); t.Add(b1); t.Add(a1); }
                else { t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1); }
            }
        }

        /// <summary>A round tube swept along a path, smooth, the ends capped.</summary>
        public void Sweep(List<Vector3> path, List<float> rad, int segs, bool caps)
        {
            int b = v.Count, m = path.Count;
            Vector3 prevB1 = Vector3.zero;
            for (int i = 0; i < m; i++)
            {
                var T = (path[Mathf.Min(m - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
                var B1 = Vector3.Cross(Vector3.up, T); if (B1.sqrMagnitude < 1e-6f) B1 = i > 0 ? prevB1 : Vector3.Cross(Vector3.forward, T); B1.Normalize();
                if (i > 0 && Vector3.Dot(B1, prevB1) < 0) B1 = -B1;
                prevB1 = B1; var B2 = Vector3.Cross(T, B1).normalized;
                for (int s = 0; s <= segs; s++)
                {
                    float a = s * Mathf.PI * 2 / segs; var dir = Mathf.Cos(a) * B1 + Mathf.Sin(a) * B2;
                    v.Add(path[i] + dir * rad[i]); n.Add(dir);
                }
            }
            for (int i = 0; i + 1 < m; i++)
                for (int s = 0; s < segs; s++)
                {
                    int a0 = b + i * (segs + 1) + s, a1 = a0 + 1, b0 = a0 + segs + 1, b1 = b0 + 1;
                    t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1);
                }
            // fix the winding once: the first quad must face out
            int q0 = b, q1 = b + 1, q2 = b + segs + 1; var fn = Vector3.Cross(v[q2] - v[q0], v[q1] - v[q0]);
            if (Vector3.Dot(fn, n[q0]) < 0) for (int k = t.Count - (m - 1) * segs * 6; k < t.Count; k += 3) { (t[k + 1], t[k + 2]) = (t[k + 2], t[k + 1]); }
            if (!caps) return;
            for (int e = 0; e < 2; e++)
            {
                int i = e == 0 ? 0 : m - 1; var T = (e == 0 ? path[0] - path[1] : path[m - 1] - path[m - 2]).normalized;
                var ring = new List<Vector3>(); for (int s = 0; s < segs; s++) ring.Add(v[b + i * (segs + 1) + s]);
                Fan(ring, path[i] - T, T);
            }
        }

        public void Cyl(Vector3 a, Vector3 c, float r, int segs)
        {
            Sweep(new List<Vector3> { a, c }, new List<float> { r, r }, segs, true);
        }

        /// <summary>A box with chamfered edges (all six faces, twelve edges, eight corners).</summary>
        public void Box(Vector3 c, Vector3 size, float bev, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity; var h = size * 0.5f; bev = Mathf.Min(bev, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.9f);
            Vector3 P(float x, float y, float z) => c + q * new Vector3(x, y, z);
            for (int ax = 0; ax < 3; ax++)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    var pts = new List<Vector3>();
                    foreach (var (u, w) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    {
                        var p = new float[3]; p[ax] = sg * h[ax];
                        int a1 = (ax + 1) % 3, a2 = (ax + 2) % 3; p[a1] = u * (h[a1] - bev); p[a2] = w * (h[a2] - bev);
                        pts.Add(P(p[0], p[1], p[2]));
                    }
                    Poly(pts, c);
                }
            for (int ax = 0; ax < 3; ax++)                                    // edges along axis ax
            {
                int a1 = (ax + 1) % 3, a2 = (ax + 2) % 3;
                foreach (var (s1, s2) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    var pts = new List<Vector3>();
                    foreach (var e in new[] { -1, 1 })
                        foreach (var k in new[] { 0, 1 })
                        {
                            var p = new float[3]; p[ax] = e * (h[ax] - bev);
                            p[a1] = s1 * (h[a1] - (k == 0 ? 0 : bev)); p[a2] = s2 * (h[a2] - (k == 0 ? bev : 0));
                            pts.Add(P(p[0], p[1], p[2]));
                        }
                    Poly(new[] { pts[0], pts[1], pts[3], pts[2] }, c);
                }
            }
            foreach (var sx in new[] { -1, 1 }) foreach (var sy in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                Poly(new[] { P(sx * h.x, sy * (h.y - bev), sz * (h.z - bev)), P(sx * (h.x - bev), sy * h.y, sz * (h.z - bev)), P(sx * (h.x - bev), sy * (h.y - bev), sz * h.z) }, c);
        }
    }
}
