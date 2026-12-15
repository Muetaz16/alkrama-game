using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The tools the PKM is made with (GunFactoryPkm.cs). A gun made of plain boxes and cylinders looks like a wooden toy:
// real steel parts have bevelled edges that catch the light, turned parts have steps, tapers and bores, stamped parts
// have rounded profiles. A Sculpt collects such shapes as bare triangles; the model rebuild that the real AK goes
// through (GunFactory.Rebuild) then gives them smooth normals inside a crease angle, texture coordinates in metres,
// tangents for the normal maps, and thin worn-bright strips along the steel edges.
public static partial class GunFactory
{
    internal sealed class Sculpt
    {
        public readonly List<Vector3> v = new List<Vector3>(8192);
        Matrix4x4 m = Matrix4x4.identity;
        public int seg = 28;

        /// <summary>What follows is placed at pos, turned by euler.</summary>
        public Sculpt At(Vector3 pos, Vector3 euler = default) { m = Matrix4x4.TRS(pos, Quaternion.Euler(euler), Vector3.one); return this; }
        public Sculpt Home() { m = Matrix4x4.identity; return this; }

        void Tri(Vector3 a, Vector3 b, Vector3 c) { v.Add(m.MultiplyPoint3x4(a)); v.Add(m.MultiplyPoint3x4(b)); v.Add(m.MultiplyPoint3x4(c)); }

        // a flat (or nearly flat) polygon as a fan, turned to face along "outDir"
        void Face(Vector3 outDir, params Vector3[] p)
        {
            var n = Vector3.zero; for (int i = 1; i + 1 < p.Length; i++) n += Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]);
            bool flip = Vector3.Dot(n, outDir) < 0;
            for (int i = 1; i + 1 < p.Length; i++) if (flip) Tri(p[0], p[i + 1], p[i]); else Tri(p[0], p[i], p[i + 1]);
        }

        /// <summary>A box with every edge chamfered by b.</summary>
        public Sculpt Box(Vector3 c, Vector3 size, float b = 0.0008f)
        {
            Vector3 h = size * 0.5f; b = Mathf.Max(0, Mathf.Min(b, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.96f));
            Vector3 K(int axis, int sx, int sy, int sz) => c + new Vector3(sx * (h.x - (axis == 0 ? 0 : b)), sy * (h.y - (axis == 1 ? 0 : b)), sz * (h.z - (axis == 2 ? 0 : b)));
            for (int s = -1; s <= 1; s += 2)
            {
                Face(new Vector3(s, 0, 0), K(0, s, -1, -1), K(0, s, 1, -1), K(0, s, 1, 1), K(0, s, -1, 1));
                Face(new Vector3(0, s, 0), K(1, -1, s, -1), K(1, 1, s, -1), K(1, 1, s, 1), K(1, -1, s, 1));
                Face(new Vector3(0, 0, s), K(2, -1, -1, s), K(2, 1, -1, s), K(2, 1, 1, s), K(2, -1, 1, s));
            }
            if (b <= 0) return this;
            for (int s = -1; s <= 1; s += 2) for (int u = -1; u <= 1; u += 2)
            {
                Face(new Vector3(s, u, 0), K(0, s, u, -1), K(0, s, u, 1), K(1, s, u, 1), K(1, s, u, -1));
                Face(new Vector3(s, 0, u), K(0, s, -1, u), K(0, s, 1, u), K(2, s, 1, u), K(2, s, -1, u));
                Face(new Vector3(0, s, u), K(1, -1, s, u), K(1, 1, s, u), K(2, 1, s, u), K(2, -1, s, u));
                for (int w = -1; w <= 1; w += 2) Face(new Vector3(s, u, w), K(0, s, u, w), K(1, s, u, w), K(2, s, u, w));
            }
            return this;
        }

        /// <summary>A box at "c" turned by euler (the placement set with At is kept for what follows).</summary>
        public Sculpt BoxAt(Vector3 c, Vector3 euler, Vector3 size, float b = 0.0008f)
        {
            var keep = m; m = m * Matrix4x4.TRS(c, Quaternion.Euler(euler), Vector3.one); Box(Vector3.zero, size, b); m = keep; return this;
        }

        Vector3 Pt(float x, float y, float a, float r, float z) => new Vector3(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, z);

        // the profile (pairs z, r) swept round the line through (x, y) parallel to z. Travelling along the profile the
        // metal is on the axis side: going forward (+z) makes an outer surface, coming back makes a bore
        void Sweep(float x, float y, float[] zr, bool loop)
        {
            int n = zr.Length / 2;
            for (int k = loop ? 0 : -1; k < n; k++)
            {
                float z0, r0, z1, r1;
                if (k < 0) { z0 = z1 = zr[0]; r0 = 0; r1 = zr[1]; }
                else if (k == n - 1 && !loop) { z0 = z1 = zr[2 * k]; r0 = zr[2 * k + 1]; r1 = 0; }
                else { int k1 = (k + 1) % n; z0 = zr[2 * k]; r0 = zr[2 * k + 1]; z1 = zr[2 * k1]; r1 = zr[2 * k1 + 1]; }
                if (r0 <= 0 && r1 <= 0) continue;
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i / (float)seg * Mathf.PI * 2, a1 = (i + 1) / (float)seg * Mathf.PI * 2;
                    Vector3 p0 = Pt(x, y, a0, r0, z0), p1 = Pt(x, y, a0, r1, z1), p2 = Pt(x, y, a1, r1, z1), p3 = Pt(x, y, a1, r0, z0);
                    if (r0 > 0) Tri(p0, p3, p1);
                    if (r1 > 0) Tri(p1, p3, p2);
                }
            }
        }

        /// <summary>A turned part: closed at both ends.</summary>
        public Sculpt Rev(float x, float y, params float[] zr) { Sweep(x, y, zr, false); return this; }
        /// <summary>A turned part whose profile is a closed loop: a tube or a ring you can see through.</summary>
        public Sculpt Ring(float x, float y, params float[] zr) { Sweep(x, y, zr, true); return this; }

        /// <summary>A round bar from a to b with chamfered ends.</summary>
        public Sculpt Cyl(Vector3 a, Vector3 b, float r, float chamfer = 0.0005f, int segs = 14)
        {
            float len = (b - a).magnitude; if (len < 1e-6f) return this;
            var keep = m; int ks = seg; seg = segs; chamfer = Mathf.Min(chamfer, Mathf.Min(r * 0.8f, len * 0.4f));
            m = m * Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.forward, (b - a) / len), Vector3.one);
            if (chamfer > 0) Rev(0, 0, 0, r - chamfer, chamfer, r, len - chamfer, r, len, r - chamfer); else Rev(0, 0, 0, r, len, r);
            m = keep; seg = ks; return this;
        }

        /// <summary>A rivet head or a button: a low dome standing on the surface at pos, pointing along dir.</summary>
        public Sculpt Dome(Vector3 pos, Vector3 dir, float r, float h)
        {
            var keep = m; int ks = seg; seg = 8;
            m = m * Matrix4x4.TRS(pos, Quaternion.FromToRotation(Vector3.forward, dir.normalized), Vector3.one);
            Rev(0, 0, -h * 0.2f, r, h * 0.45f, r * 0.86f, h * 0.85f, r * 0.55f, h, r * 0.2f);
            m = keep; seg = ks; return this;
        }

        /// <summary>A length of round bar with "count" flutes milled along it (the heavy end of the PKM barrel).</summary>
        public Sculpt Fluted(float x, float y, float z0, float z1, float r, int count, float depth, float ramp)
        {
            int n = count * 4; float[] zs = { z0, z0 + ramp, z1 - ramp, z1 }; bool[] cut = { false, true, true, false };
            float R(int i, bool c) { int q = ((i % 4) + 4) % 4; return c && (q == 1 || q == 2) ? r - depth : r; }
            for (int k = 0; k < 3; k++) for (int i = 0; i < n; i++)
            {
                float a0 = i / (float)n * Mathf.PI * 2, a1 = (i + 1) / (float)n * Mathf.PI * 2;
                Vector3 p0 = Pt(x, y, a0, R(i, cut[k]), zs[k]), p1 = Pt(x, y, a0, R(i, cut[k + 1]), zs[k + 1]);
                Vector3 p2 = Pt(x, y, a1, R(i + 1, cut[k + 1]), zs[k + 1]), p3 = Pt(x, y, a1, R(i + 1, cut[k]), zs[k]);
                Tri(p0, p3, p1); Tri(p1, p3, p2);
            }
            return this;
        }

        static Vector3 V(float x, Vector2 p) => new Vector3(x, p.y, p.x);

        /// <summary>
        /// A side profile (points z, y) cut out of plate "width" thick lying across x, its edges rounded over
        /// ("round" steps of a quarter circle of radius "bevel"; 1 = a plain chamfer), with holes cut through it.
        /// </summary>
        public Sculpt Slab(Vector2[] outline, float width, float bevel = 0.001f, int round = 1, params Vector2[][] holes)
        {
            float hx = width * 0.5f; bevel = Mathf.Max(0, Mathf.Min(bevel, hx * 0.98f)); int steps = bevel > 0 ? Mathf.Max(1, round) : 0;
            var loops = new List<Vector2[]> { Wind(outline, true) }; if (holes != null) foreach (var h in holes) loops.Add(Wind(h, false));
            var caps = new List<Vector2[]>();
            foreach (var L in loops)
            {
                int n = L.Length; var prev = L; float px = hx - bevel;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = L[i], c = L[(i + 1) % n], d = c - a; if (d.sqrMagnitude < 1e-14f) continue;
                    if (px > 1e-6f) Face(new Vector3(0, -d.x, d.y), V(-px, a), V(px, a), V(px, c), V(-px, c));
                }
                for (int j = 1; j <= steps; j++)
                {
                    float ang = j / (float)steps * Mathf.PI * 0.5f; var cur = Inset(L, bevel * (1 - Mathf.Cos(ang))); float cx = hx - bevel + bevel * Mathf.Sin(ang);
                    for (int i = 0; i < n; i++)
                    {
                        int i1 = (i + 1) % n; Vector2 d = L[i1] - L[i]; if (d.sqrMagnitude < 1e-14f) continue;
                        var o3 = new Vector3(0, -d.x, d.y).normalized;
                        for (int s = -1; s <= 1; s += 2)
                            Face(o3 + new Vector3(s, 0, 0), V(s * px, prev[i]), V(s * px, prev[i1]), V(s * cx, cur[i1]), V(s * cx, cur[i]));
                    }
                    prev = cur; px = cx;
                }
                caps.Add(Weld(prev));
            }
            var poly = new List<Vector2>(caps[0]); for (int k = 1; k < caps.Count; k++) poly = Bridge(poly, caps[k]);
            var tri = Ears(poly);
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i + 2 < tri.Count; i += 3) Face(new Vector3(s, 0, 0), V(s * hx, poly[tri[i]]), V(s * hx, poly[tri[i + 1]]), V(s * hx, poly[tri[i + 2]]));
            return this;
        }

        /// <summary>The same plate, lying across z instead: the outline is in (x, y), the plate is "length" long, centred on z.</summary>
        public Sculpt SlabZ(float z, Vector2[] outline, float length, float bevel = 0.001f, int round = 1, params Vector2[][] holes)
        {
            var keep = m; m = m * Matrix4x4.TRS(new Vector3(0, 0, z), Quaternion.Euler(0, 90, 0), Vector3.one);    // local z lies along x, local x along -z
            Slab(outline, length, bevel, round, holes); m = keep; return this;
        }

        /// <summary>A body lofted through cross-sections (points x, y; every section the same count, going round the same
        /// way) standing at the given z: a hull with sloping sides and a wedge bow, a fuselage, a pod. Closed at both
        /// ends. The faces are turned outwards from the line through the sections' middles.</summary>
        public Sculpt Loft(float[] zs, Vector2[][] sec, bool capStart = true, bool capEnd = true)
        {
            int n = sec[0].Length;
            Vector3 P(int k, int i) => new Vector3(sec[k][i].x, sec[k][i].y, zs[k]);
            Vector3 Mid(int k) { var c = Vector2.zero; foreach (var p in sec[k]) c += p; c /= sec[k].Length; return new Vector3(c.x, c.y, zs[k]); }
            for (int k = 0; k + 1 < zs.Length; k++)
            {
                var axis = (Mid(k) + Mid(k + 1)) * 0.5f;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = P(k, i), b = P(k, j), c = P(k + 1, j), d = P(k + 1, i);
                    var q = (a + b + c + d) * 0.25f; var o = q - axis; o.z = 0; if (o.sqrMagnitude < 1e-10f) o = Vector3.up;
                    if ((a - b).sqrMagnitude < 1e-12f) Face(o, a, c, d);
                    else if ((c - d).sqrMagnitude < 1e-12f) Face(o, a, b, c);
                    else { Face(o, a, b, c); Face(o, a, c, d); }
                }
            }
            if (capStart) { var c0 = Mid(0); for (int i = 0; i < n; i++) Face(Vector3.back, c0, P(0, i), P(0, (i + 1) % n)); }
            if (capEnd) { int L = zs.Length - 1; var c1 = Mid(L); for (int i = 0; i < n; i++) Face(Vector3.forward, c1, P(L, i), P(L, (i + 1) % n)); }
            return this;
        }

        /// <summary>(15 Dec 2026) A quad (or triangle when d == c) turned to face outDir: for shells whose sections are not
        /// convex (Loft turns every face away from the section's middle, which is wrong on the inside of a channel).</summary>
        public Sculpt Quad(Vector3 outDir, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { if ((c - d).sqrMagnitude < 1e-14f) Face(outDir, a, b, c); else Face(outDir, a, b, c, d); return this; }
        /// <summary>(15 Dec 2026) A flat cap at z over the polygon "loop" (x, y; any shape, ear-clipped), facing +z or -z.</summary>
        public Sculpt CapZ(float z, Vector2[] loop, bool forward)
        {
            var poly = new List<Vector2>(Wind(loop, true)); var tri = Ears(poly); var o = forward ? Vector3.forward : Vector3.back;
            for (int i = 0; i + 2 < tri.Count; i += 3) Face(o, new Vector3(poly[tri[i]].x, poly[tri[i]].y, z), new Vector3(poly[tri[i + 1]].x, poly[tri[i + 1]].y, z), new Vector3(poly[tri[i + 2]].x, poly[tri[i + 2]].y, z));
            return this;
        }

        /// <summary>A round section (for Loft): centre (x, y), radii rx, ry, n points from the top, going round.</summary>
        public static Vector2[] Oval(float x, float y, float rx, float ry, int n = 16)
        {
            var r = new Vector2[n]; for (int i = 0; i < n; i++) { float a = i / (float)n * Mathf.PI * 2f; r[i] = new Vector2(x + Mathf.Sin(a) * rx, y + Mathf.Cos(a) * ry); }
            return r;
        }

        static Vector2[] Wind(Vector2[] p, bool ccw)
        {
            float area = 0; for (int i = 0; i < p.Length; i++) { var a = p[i]; var b = p[(i + 1) % p.Length]; area += a.x * b.y - b.x * a.y; }
            var r = (Vector2[])p.Clone(); if ((area > 0) != ccw) System.Array.Reverse(r); return r;
        }

        // every corner moved by d towards the side the material is on (the left of the direction of travel)
        /// <summary>Merges points of a cap loop that the inset has squeezed to within 0.4 mm of each other (tight fillets): such
        /// near-duplicates leave slivers no ear can be clipped across, and the fallback then fills the plate's holes.</summary>
        static Vector2[] Weld(Vector2[] p, float tol = 4e-4f)
        {
            var r = new List<Vector2>(p.Length);
            foreach (var q in p) if (r.Count == 0 || (q - r[r.Count - 1]).magnitude >= tol) r.Add(q);
            while (r.Count > 3 && (r[0] - r[r.Count - 1]).magnitude < tol) r.RemoveAt(r.Count - 1);
            return r.ToArray();
        }

        static Vector2[] Inset(Vector2[] p, float d)
        {
            int n = p.Length; var r = new Vector2[n]; if (d <= 0) { p.CopyTo(r, 0); return r; }
            for (int i = 0; i < n; i++)
            {
                Vector2 e0 = (p[i] - p[(i + n - 1) % n]).normalized, e1 = (p[(i + 1) % n] - p[i]).normalized;
                Vector2 n0 = new Vector2(-e0.y, e0.x), n1 = new Vector2(-e1.y, e1.x);
                float k = 1 + Vector2.Dot(n0, n1); if (k < 0.3f) k = 0.3f;
                r[i] = p[i] + (n0 + n1) * (d / k);
            }
            return r;
        }

        // a hole joined to the outline by a slit, so the two are one polygon. The slit is the shortest one that
        // crosses no edge of the outline (holes joined before included) nor of the hole: with two holes in one plate
        // the nearest pair can lie across the first hole, and the cut-out would then be filled in.
        static List<Vector2> Bridge(List<Vector2> outer, Vector2[] hole)
        {
            int bi = 0, bj = 0; float best = float.MaxValue, bestAny = float.MaxValue; int ai = 0, aj = 0;
            for (int i = 0; i < outer.Count; i++)
                for (int j = 0; j < hole.Length; j++)
                {
                    float d = (outer[i] - hole[j]).sqrMagnitude;
                    if (d < bestAny) { bestAny = d; ai = i; aj = j; }
                    if (d >= best || Crosses(outer[i], hole[j], outer) || Crosses(outer[i], hole[j], hole)) continue;
                    best = d; bi = i; bj = j;
                }
            if (best == float.MaxValue) { bi = ai; bj = aj; }
            var r = new List<Vector2>(outer.Count + hole.Length + 2);
            for (int i = 0; i <= bi; i++) r.Add(outer[i]);
            for (int j = 0; j <= hole.Length; j++) r.Add(hole[(bj + j) % hole.Length]);
            for (int i = bi; i < outer.Count; i++) r.Add(outer[i]);
            return r;
        }

        // does the segment a-b pass through any edge of the loop (edges that only touch a or b do not count)?
        static bool Crosses(Vector2 a, Vector2 b, IList<Vector2> loop)
        {
            int n = loop.Count;
            for (int k = 0; k < n; k++)
            {
                Vector2 c = loop[k], d = loop[(k + 1) % n];
                if ((c - a).sqrMagnitude < 1e-12f || (c - b).sqrMagnitude < 1e-12f || (d - a).sqrMagnitude < 1e-12f || (d - b).sqrMagnitude < 1e-12f) continue;
                float d1 = Cross(b - a, c - a), d2 = Cross(b - a, d - a), d3 = Cross(d - c, a - c), d4 = Cross(d - c, b - c);
                if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0))) return true;
            }
            return false;
        }
        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static List<int> Ears(List<Vector2> p)
        {
            var idx = new List<int>(p.Count); for (int i = 0; i < p.Count; i++) idx.Add(i);
            var tris = new List<int>(p.Count * 3); int guard = 0;
            while (idx.Count > 3 && guard++ < 4000)
            {
                bool cut = false;
                for (int pass = 0; pass < 2 && !cut; pass++)            // second pass: nothing clean left, take any convex corner
                    for (int i = 0; i < idx.Count; i++)
                    {
                        int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                        Vector2 a = p[ia], b = p[ib], c = p[ic];
                        float cr = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                        // straight on (a point in the middle of a straight run, as fillets and bevels leave): drop it, the
                        // shape does not change. Judged against the size of the edges, not a fixed number: at gun scale
                        // (centimetres) a fixed 1e-13 took float noise for a corner, and the corner then blocked every ear
                        float scale = (b - a).magnitude * (c - b).magnitude, eps = 1e-6f * scale;
                        if ((a - c).sqrMagnitude < 1e-13f || (a - b).sqrMagnitude < 1e-13f || (Mathf.Abs(cr) <= eps && Vector2.Dot(b - a, c - b) > 0f)) { idx.RemoveAt(i); cut = true; break; }
                        if (cr <= eps) continue;
                        bool blocked = false;
                        if (pass == 0)
                            foreach (int j in idx)
                            {
                                if (j == ia || j == ib || j == ic) continue; var q = p[j];
                                if ((q - a).sqrMagnitude < 1e-13f || (q - b).sqrMagnitude < 1e-13f || (q - c).sqrMagnitude < 1e-13f) continue;
                                float d1 = (q.x - b.x) * (a.y - b.y) - (a.x - b.x) * (q.y - b.y), d2 = (q.x - c.x) * (b.y - c.y) - (b.x - c.x) * (q.y - c.y), d3 = (q.x - a.x) * (c.y - a.y) - (c.x - a.x) * (q.y - a.y);
                                // only a point truly inside the ear stops it; one lying on its rim (a straight run) does not
                                float e2 = 1e-6f * cr;
                                if ((d1 > e2 && d2 > e2 && d3 > e2) || (d1 < -e2 && d2 < -e2 && d3 < -e2)) { blocked = true; break; }
                            }
                        if (blocked) continue;
                        tris.Add(ia); tris.Add(ib); tris.Add(ic); idx.RemoveAt(i); cut = true; break;
                    }
                if (!cut) break;
            }
            if (idx.Count == 3) tris.AddRange(idx);
            return tris;
        }
    }

    /// <summary>The corners of an outline rounded off with radius r.</summary>
    internal static Vector2[] Fillet(Vector2[] p, float r, int steps = 3)
    {
        int n = p.Length; var o = new List<Vector2>(n * (steps + 1));
        for (int i = 0; i < n; i++)
        {
            Vector2 a = p[(i + n - 1) % n], b = p[i], c = p[(i + 1) % n];
            float l0 = (a - b).magnitude, l1 = (c - b).magnitude; if (l0 < 1e-6f || l1 < 1e-6f) continue;
            Vector2 d0 = (a - b) / l0, d1 = (c - b) / l1;
            float half = Mathf.Acos(Mathf.Clamp(Vector2.Dot(d0, d1), -1f, 1f)) * 0.5f;
            float t = half < 0.02f || half > 1.55f ? 0 : Mathf.Min(r / Mathf.Tan(half), Mathf.Min(l0, l1) * 0.45f);
            if (t < 0.0002f) { o.Add(b); continue; }
            Vector2 s = b + d0 * t, e = b + d1 * t;
            for (int k = 0; k <= steps; k++) { float u = k / (float)steps; o.Add(Vector2.Lerp(Vector2.Lerp(s, b, u), Vector2.Lerp(b, e, u), u)); }
        }
        return o.ToArray();
    }

    /// <summary>A strip of metal "thick" deep following a path: the outline of it.</summary>
    internal static Vector2[] Band(Vector2[] path, float thick)
    {
        int n = path.Length; var o = new Vector2[n * 2];
        for (int i = 0; i < n; i++)
        {
            Vector2 d = (path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            o[i] = path[i]; o[2 * n - 1 - i] = path[i] + new Vector2(-d.y, d.x) * thick;
        }
        return o;
    }

    static Vector2[] RectZY(float z0, float z1, float y0, float y1) => new[] { new Vector2(z0, y0), new Vector2(z1, y0), new Vector2(z1, y1), new Vector2(z0, y1) };

    // one mesh per name, made once: every PKM in the scene (the one in the hands, the one on the body, the three in
    // the armoury) shares them
    static readonly Dictionary<string, Mesh> sculpted = new Dictionary<string, Mesh>();
    static Transform Emit(Transform parent, string name, MeshPlan plan, System.Action<Sculpt> build, Vector3 at = default)
    {
        if (!sculpted.TryGetValue(name, out var mesh) || !mesh)
        {
            var s = new Sculpt(); build(s);
            var idx = new int[s.v.Count]; for (int i = 0; i < idx.Length; i++) idx[i] = i;
            var b = Rebuild(s.v.ToArray(), idx, plan);
            mesh = new Mesh { name = name };
            if (b.pos.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(b.pos); mesh.SetNormals(b.nrm); mesh.SetTangents(b.tan); mesh.SetUVs(0, b.uv);
            mesh.subMeshCount = b.sub.Length;
            for (int i = 0; i < b.sub.Length; i++) mesh.SetTriangles(b.sub[i], i, false);
            mesh.RecalculateBounds(); mesh.UploadMeshData(false);
            sculpted[name] = mesh;
        }
        var g = new GameObject(name); var t = g.transform; t.SetParent(parent, false); t.localPosition = at;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterials = plan.Materials(true); r.shadowCastingMode = ShadowCastingMode.Off;
        return t;
    }
}
