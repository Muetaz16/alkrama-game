using System.Collections.Generic;
using UnityEngine;

// (15 Dec 2026, owner: "the PKM's top cover needs its edges polished and exceptional sculpting - its metal's edges and its
//  stamping still need a lot of work to bring the gun's detail out; every gun's detail must show very precisely")
// The generated PKM came from a source of 5 thousand triangles whose cover was a few boxes with its stamping painted on; the
// build's two rounds of smoothing (build_5_gpmgs.py, for the coarse sources) swelled it into a soft lump with torn lower edges,
// the paint smeared over it - the biggest thing in the picture, ten centimetres from the eye. It is made again here from the
// owner's three photographs (PKM (1)-(3)), to the generated receiver's own measures (its top edges x -28.8..+21.4 mm at y 55.6:
// the receiver stands 3.7 mm left of the bore, the cover with it; the sights and the rail on the bore):
//   - the cover: one stamped sheet 1.2 mm thick, a channel open underneath; a low deck at the back (91.5 mm), a diagonal step
//     at z 10..30 mm up to the front deck (104 mm); its upper sides set in 1.8 mm above a ledge that climbs with the step
//     (the "Z" of the pressing in the photographs), the shoulders rounded 4.2 mm; the rear end and the front end chamfered
//   - the long pressed rib low on each side, rising toward the front; the rivets; the latch at the back on the left, ribbed
//   - the rear sight on the step: its base, the leaf hinged at the back and rising forward, the slider on it, the drum, and
//     the U notch with its shoulders on the line of sight (the gun's Sight point)
//   - the rail on the front deck (the 1913 lugs' tops at 110.8 mm, as the generated one); the feed housings over the belt's
//     way in on the right and the links' way out on the left, open underneath for them, the pivot rod along the right one
//   - under it, seen when it is up: the feed arm and the pawl block, the hinge knuckle at the front
// All in the PKM's steel (the machine gun's own plan: edges worn bright where they are sharp).
public static partial class GunFactory
{
    internal const float PkmCoverRailTop = 0.1108f, PkmCoverRailZ = 0.0860f;      // the rail's lugs' tops and its middle
    const float PcXl = -0.0288f, PcXr = 0.0214f, PcYb = 0.0556f, PcTh = 0.0012f, PcInset = 0.0018f, PcRs = 0.0042f;

    static float PcSm(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    static float PcTop(float z) => Mathf.Lerp(0.0915f, 0.1040f, PcSm((z - 0.010f) / 0.020f));
    static float PcLedge(float z) => Mathf.Lerp(0.0866f, 0.0964f, PcSm((z - 0.006f) / 0.020f));

    // the section of the channel at z, as one loop going round counter-clockwise: the outside from the bottom right up and over
    // to the bottom left, then the inside back; "shrink" pulls it in for the chamfers at the ends
    static Vector2[] PcSection(float z, float shrink)
    {
        float xc = (PcXl + PcXr) * 0.5f, hw = (PcXr - PcXl) * 0.5f - shrink, yt = PcTop(z) - shrink * 2.5f, yl = PcLedge(z) - shrink, xu = hw - PcInset;
        var outR = new List<Vector2> { new Vector2(hw, PcYb), new Vector2(hw, yl - PcInset), new Vector2(xu, yl), new Vector2(xu, yt - PcRs) };
        var inR = new List<Vector2> { new Vector2(hw - PcTh, PcYb), new Vector2(hw - PcTh, yl - PcInset - PcTh * 0.4f), new Vector2(xu - PcTh, yl + PcTh * 0.4f), new Vector2(xu - PcTh, yt - PcRs) };
        for (int k = 1; k <= 4; k++)
        {
            float a = Mathf.PI * 0.5f * k / 4f;
            outR.Add(new Vector2(xu - PcRs + PcRs * Mathf.Cos(a), yt - PcRs + PcRs * Mathf.Sin(a)));
            inR.Add(new Vector2(xu - PcRs + (PcRs - PcTh) * Mathf.Cos(a), yt - PcRs + (PcRs - PcTh) * Mathf.Sin(a)));
        }
        var loop = new List<Vector2>();
        foreach (var p in outR) loop.Add(new Vector2(xc + p.x, p.y));
        for (int i = outR.Count - 1; i >= 0; i--) loop.Add(new Vector2(xc - outR[i].x, outR[i].y));
        foreach (var p in inR) loop.Add(new Vector2(xc - p.x, p.y));
        for (int i = inR.Count - 1; i >= 0; i--) loop.Add(new Vector2(xc + inR[i].x, inR[i].y));
        return loop.ToArray();
    }

    /// <summary>The PKM's top cover, made (above), on the Cover node whose hinge is at "hinge" in the gun.</summary>
    static void PkmCadCover(Transform cover, Vector3 hinge, Vector3 sight)
    {
        var at = -hinge; float xc = (PcXl + PcXr) * 0.5f, hw = (PcXr - PcXl) * 0.5f;
        Emit(cover, "pkm cad cover", pkCover, s =>
        {
            // ---- the stamped channel
            float[] zs = { -0.1140f, -0.1126f, -0.1000f, -0.0600f, -0.0200f, 0.0040f, 0.0080f, 0.0120f, 0.0160f, 0.0200f, 0.0240f, 0.0280f, 0.0320f, 0.0400f, 0.0800f, 0.1200f, 0.1586f, 0.1600f };
            var secs = new Vector2[zs.Length][];
            for (int k = 0; k < zs.Length; k++) secs[k] = PcSection(zs[k], k == 0 || k == zs.Length - 1 ? 0.0011f : 0f);
            int n = secs[0].Length;
            for (int k = 0; k + 1 < zs.Length; k++)
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n; Vector2 a2 = secs[k][i], b2 = secs[k][j];
                    var e = b2 - a2; if (e.sqrMagnitude < 1e-14f) continue;
                    var o = new Vector3(e.y, -e.x, 0f);          // to the right of the way round: out of the metal
                    s.Quad(o, new Vector3(a2.x, a2.y, zs[k]), new Vector3(b2.x, b2.y, zs[k]), new Vector3(secs[k + 1][j].x, secs[k + 1][j].y, zs[k + 1]), new Vector3(secs[k + 1][i].x, secs[k + 1][i].y, zs[k + 1]));
                }
            // its ends: the back closed (the pressed end), the front closed over the hinge
            s.CapZ(zs[0], secs[0], false).CapZ(zs[zs.Length - 1], secs[zs.Length - 1], true);
            // ---- the long pressed rib low on each side, rising toward the front with the step
            var rib = Fillet(Band(new[] { new Vector2(-0.0980f, 0.0682f), new Vector2(0.0040f, 0.0682f), new Vector2(0.0300f, 0.0745f), new Vector2(0.0560f, 0.0745f) }, 0.0034f), 0.0012f, 3);
            foreach (int sd in new[] { -1, 1 }) s.At(V3(xc + sd * hw, 0, 0)).Slab(rib, 0.0022f, 0.0008f, 2).Home();
            // ---- the rivets, and the latch at the back on the left (a ribbed tab the thumb pushes)
            foreach (int sd in new[] { -1, 1 })
                foreach (var p in new[] { new Vector2(-0.1065f, 0.0628f), new Vector2(-0.0560f, 0.0610f), new Vector2(0.0620f, 0.0610f) })
                    s.Dome(V3(xc + sd * hw, p.y, p.x), V3(sd, 0, 0), 0.0021f, 0.0012f);
            s.Box(V3(PcXl - 0.0030f, 0.0830f, -0.1062f), V3(0.0072f, 0.0072f, 0.0120f), 0.0011f);
            for (int r = 0; r < 4; r++) s.Box(V3(PcXl - 0.0034f, 0.0870f, -0.1104f + r * 0.0028f), V3(0.0062f, 0.0012f, 0.0011f), 0.0003f);
            // ---- the feed housings: over the belt's way in on the right and the empty links' way out on the left, open underneath
            float yH = 0.0690f;
            s.Box(V3((PcXr - 0.0010f + 0.0445f) * 0.5f, (yH + 0.0925f) * 0.5f, 0.1172f), V3(0.0445f - PcXr + 0.0010f, 0.0925f - yH, 0.0846f), 0.0014f);
            s.Box(V3((PcXr - 0.0010f + 0.0445f) * 0.5f, (PcYb + yH) * 0.5f + 0.0004f, 0.0850f), V3(0.0445f - PcXr + 0.0010f, yH - PcYb + 0.0008f, 0.0200f), 0.0010f);      // its rear wall down to the receiver
            s.Box(V3((-0.0370f + PcXl + 0.0010f) * 0.5f, (yH + 0.0880f) * 0.5f, 0.1220f), V3(PcXl + 0.0010f + 0.0370f, 0.0880f - yH, 0.0750f), 0.0012f);
            s.Box(V3((-0.0370f + PcXl + 0.0010f) * 0.5f, (PcYb + yH) * 0.5f + 0.0004f, 0.0900f), V3(PcXl + 0.0010f + 0.0370f, yH - PcYb + 0.0008f, 0.0110f), 0.0010f);
            s.Cyl(V3(0.0442f, 0.0928f, 0.0770f), V3(0.0442f, 0.0928f, 0.1590f), 0.0026f, 0.0006f, 20);                                  // the pivot rod along the right one's top edge
            // the window frame pressed into the right housing's face
            float fx = 0.0451f, fz0 = 0.0840f, fz1 = 0.1500f, fy0 = 0.0730f, fy1 = 0.0880f, fb = 0.0024f;
            s.Box(V3(fx, fy0, (fz0 + fz1) * 0.5f), V3(0.0016f, fb, fz1 - fz0), 0.0005f).Box(V3(fx, fy1, (fz0 + fz1) * 0.5f), V3(0.0016f, fb, fz1 - fz0), 0.0005f);
            s.Box(V3(fx, (fy0 + fy1) * 0.5f, fz0), V3(0.0016f, fy1 - fy0, fb), 0.0005f).Box(V3(fx, (fy0 + fy1) * 0.5f, fz1), V3(0.0016f, fy1 - fy0, fb), 0.0005f);
            foreach (float z in new[] { 0.0910f, 0.1430f }) s.Dome(V3(0.0445f, 0.0805f, z), V3(1, 0, 0), 0.0019f, 0.0011f);
        }, at);

        // ---- the rear sight on the step, the rail on the front deck, and what is under the cover: bare dark steel
        Emit(cover, "pkm cad cover sight", pkSteel, s =>
        {
            s.seg = 32;
            float sx = sight.x, sy = sight.y, rz = sight.z;
            // the base: on the deck from the back of the step to the notch, its top rising with the leaf
            s.At(V3(sx, 0, 0)).Slab(Fillet(new[] { new Vector2(-0.0500f, 0.0905f), new Vector2(rz + 0.0030f, 0.0905f), new Vector2(rz + 0.0030f, 0.1040f), new Vector2(rz - 0.0060f, 0.1040f), new Vector2(-0.0440f, 0.0995f), new Vector2(-0.0500f, 0.0995f) }, 0.0012f, 3), 0.0150f, 0.0013f, 3).Home();
            // the leaf, hinged at the back and rising to the notch, its range ladder in ticks on top; the slider on it
            float lz0 = -0.0455f, ly0 = 0.1006f, lz1 = rz - 0.0010f, ly1 = sy - 0.0060f;
            s.At(V3(sx, 0, 0)).Slab(Fillet(Band(new[] { new Vector2(lz0, ly0), new Vector2(lz1, ly1) }, -0.0022f), 0.0006f, 2), 0.0104f, 0.0005f, 2).Home();
            var ld = new Vector2(lz1 - lz0, ly1 - ly0).normalized; float ang = Mathf.Atan2(ld.y, ld.x) * Mathf.Rad2Deg;
            for (int t = 1; t <= 8; t++) { var p = new Vector2(lz0, ly0) + ld * (0.0075f * t); s.BoxAt(V3(sx - 0.0030f, p.y + 0.0002f, p.x), V3(-ang, 0, 0), V3(0.0036f, 0.0005f, 0.0006f), 0.0001f); }
            { var p = new Vector2(lz0, ly0) + ld * 0.050f; s.BoxAt(V3(sx, p.y - 0.0004f, p.x), V3(-ang, 0, 0), V3(0.0128f, 0.0046f, 0.0062f), 0.0007f); s.BoxAt(V3(sx + 0.0072f, p.y - 0.0004f, p.x), V3(-ang, 0, 0), V3(0.0024f, 0.0030f, 0.0040f), 0.0005f); }
            s.Cyl(V3(sx - 0.0070f, ly0, lz0), V3(sx + 0.0070f, ly0, lz0), 0.0019f, 0.0004f, 16);                          // its hinge pin
            s.Cyl(V3(sx - 0.0096f, 0.1060f, rz - 0.0058f), V3(sx + 0.0096f, 0.1060f, rz - 0.0058f), 0.0040f, 0.0006f, 32);  // the drum
            // the notch: a U 2.2 mm wide, 3 mm deep, its shoulders on the line of sight
            float w = 0.0062f, nw = 0.0011f, nb = sy - 0.0030f, ch = 0.0007f, yb = 0.1030f;
            var o = new List<Vector2> { new Vector2(-w, yb), new Vector2(w, yb), new Vector2(w, sy - ch), new Vector2(w - ch, sy), new Vector2(nw, sy) };
            for (int k = 0; k <= 8; k++) { float a = -Mathf.PI * k / 8f; o.Add(new Vector2(nw * Mathf.Cos(a), nb + nw + nw * Mathf.Sin(a))); }
            o.Add(new Vector2(-nw, sy)); o.Add(new Vector2(-w + ch, sy)); o.Add(new Vector2(-w, sy - ch));
            s.At(V3(sx, 0, 0)).SlabZ(rz, o.ToArray(), 0.0028f, 0.0003f, 1).Home();
            // the rail on the front deck: its bar and the 1913 lugs every 10 mm, their tops at 110.8 mm
            s.Box(V3(0, 0.1053f, 0.0855f), V3(0.0200f, 0.0030f, 0.0900f), 0.0005f);
            for (float z = 0.0450f; z <= 0.1270f; z += 0.0100f) s.Box(V3(0, PkmCoverRailTop - 0.0019f, z), V3(0.0212f, 0.0038f, 0.0053f), 0.0007f);
            // under it: the feed arm along the middle, the pawl block over the tray, the hinge knuckle
            s.Box(V3(0.0040f, 0.0845f, 0.0700f), V3(0.0090f, 0.0050f, 0.1500f), 0.0008f);
            s.Box(V3(0.0180f, 0.0735f, 0.1250f), V3(0.0400f, 0.0090f, 0.0450f), 0.0010f);
            s.Cyl(V3(-0.0220f, hinge.y, hinge.z), V3(0.0180f, hinge.y, hinge.z), 0.0045f, 0.0006f, 20);
        }, at);
    }
}
