using UnityEngine;

// The assault rifles' optics (the owner: "the three sights of the machine guns on the AK, the FAL and the G36, each
// on a mount that a real one of these rifles takes"). The sights are the machine guns' own - the same builders, the
// same glass, the same eye points (MgOptics, AcogOn) - so the PKM and the M249 are untouched and the reticles, the
// distances to the eye and the fields of view are the ones already proven there:
//
//   1  the holographic sight      2  the red dot in its tube      3  the 4x sight (its picture takes over, as the M249's)
//   0  the rifle's own sights (the G36's: its reflex sight and ring on the carrying handle)
//
// Each sits on a length of Picatinny rail, and the rail where the real rifle carries one - measured on the models
// (Assets/Editor/RifleProfile: the top line and the sides every 2 cm):
//   AK-47 / AK-74  the side mount: a rail on the left of the receiver (the dovetail of the real ones), the clamp on it,
//                  and a bridge over the dust cover - 8 mm clear of it, so the cover still comes off - carrying the rail
//                  on the bore line; the optic over the receiver, behind the rear sight block. Nothing on the right:
//                  the charging handle and the selector lever are free.
//   FAL            a rail on the top cover in place of the carrying handle (which comes off: it lay where the rail is)
//   G36            a rail on the top of the carrying handle, in place of its own sights (the eye line is high, as on
//                  the real one with a rail on its handle)
// Units are metres in the rifle's own space: +z to the muzzle, +y up, +x right.
public static partial class GunFactory
{
    public const int RifleOpticCount = 4;
    public static int RifleOpt => Mathf.Clamp(HeroRoster.RifleOptic, 0, RifleOpticCount - 1);

    // where each rifle's rail goes: its top (the lugs' top), its middle along the gun, its length
    // (the arsenal: the AK-12 carries its own rail on its top cover - the optic stands on that, ahead of its rear sight,
    //  and no mount is made (len 0); the AK-74 and the AK-103 take the side mount, its bridge 4 mm over each one's own cover)
    // (the NATO rifles: each optic on the rifle's own top rail, as measured by the build - no mount made)
    // (14 Dec 2026: the optic's clamp on the rail's top itself - 0 mm, not the 0.8 mm the drawn sights stood off it by)
    static (float top, float zc, float len) RailFor(int rk) => NatoRifle(rk) ? (AkInfo(rk).railTopY, AkInfo(rk).railZ, 0f)
        : ArsenalRifle(rk) ? (rk == RifleAk12 ? (AkInfo(rk).coverTopY, 0.150f, 0f) : (AkInfo(rk).coverTopY + 0.018f, 0.075f, 0.11f))
        : rk == RifleFal ? (0.112f, 0.13f, 0.16f) : rk == RifleG36 ? (0.160f, 0.13f, 0.17f) : (0.112f, 0.075f, 0.11f);      // (Round 4, 10 Dec 2026: the AK's rail 120 -> 112 mm, its bridge 4 mm over the dust cover's top at 94, not 9: a low side mount)

    /// <summary>The mount and the three optics on a rifle (all off); RifleSetOptic puts one on.</summary>
    static void RifleOptics(Transform rifle, int rk)
    {
        if (!rifle || Find(rifle, "rifle optics")) return;
        InitPkm();
        var (top, zc, len) = RailFor(rk);
        int[] S = { -1, 1 };
        var mount = Node(rifle, "rifle mount", Vector3.zero);
        // the receiver's left wall: the AK-47's at 18.7 mm; each rifle of the arsenal at its own (their receivers are 31-33 mm across)
        float wall = ArsenalRifle(rk) ? AkInfo(rk).halfWidth : 0.0187f, dw = 0.0187f - wall;
        // (one mesh per rifle: Emit keeps meshes by name, and the mounts differ)
        if (len > 0.001f) Emit(mount, "rifle mount " + rifleName[rk], pkOptic, s =>
        {
            // the rail: its bar and its lugs, 10.4 mm apart
            s.Box(V3(0, top - 0.0079f, zc), V3(0.0156f, 0.006f, len), 0.0008f);
            int n = Mathf.FloorToInt(len / 0.0104f);
            for (int i = 0; i < n; i++) s.Box(V3(0, top - 0.0026f, zc - (n - 1) * 0.0052f + i * 0.0104f), V3(0.0212f, 0.0052f, 0.0054f), 0.0013f);
            if (rk == RifleFal)
            {
                // on the top cover: a base down onto it, screwed through its sides
                s.Box(V3(0, 0.0955f, zc), V3(0.022f, 0.021f, len), 0.0015f);
                foreach (float z in new[] { zc - len * 0.35f, zc + len * 0.35f }) s.Cyl(V3(-0.013f, 0.092f, z), V3(0.013f, 0.092f, z), 0.0028f, 0.0005f, 10);
            }
            else if (rk == RifleG36)
            {
                // on the carrying handle's top: a flat base, two clamp bolts through the handle
                s.Box(V3(0, top - 0.0105f, zc), V3(0.024f, 0.006f, len), 0.0010f);
                foreach (float z in new[] { zc - len * 0.33f, zc + len * 0.33f }) foreach (int sx in S) s.Cyl(V3(sx * 0.0125f, top - 0.010f, z), V3(sx * 0.0155f, top - 0.010f, z), 0.0030f, 0.0005f, 10);
            }
            else
            {
                // the side mount: the dovetail rail on the receiver's left, the clamp body on it, its lever, and the
                // bridge over the dust cover carrying the rail
                float ch = top - 0.012f - 0.060f;                                          // the clamp body: from 60 mm up to the bridge (the AK-47's: 40 mm, as it was)
                s.Box(V3(-0.0207f + dw, 0.064f, zc + 0.01f), V3(0.0040f, 0.018f, 0.12f), 0.0010f);
                // (Round 4: slim and low - the clamp body 10 mm thick and 40 tall, not 15 x 50; the bridge 6 mm)
                s.Box(V3(-0.0285f + dw, 0.060f + ch * 0.5f, zc), V3(0.0100f, ch, len * 0.9f), 0.0016f);
                s.Box(V3(-0.0100f + dw * 0.5f, top - 0.0110f, zc), V3(0.0430f - dw, 0.0060f, len * 0.9f), 0.0012f);
                s.Cyl(V3(-0.0335f + dw, 0.070f, zc + 0.015f), V3(-0.0395f + dw, 0.070f, zc + 0.015f), 0.0045f, 0.0008f, 12);
                s.Box(V3(-0.0405f + dw, 0.064f, zc - 0.005f), V3(0.0035f, 0.007f, 0.040f), 0.0010f);
            }
        });
        // the machine guns' optics, made in their own space (the rail's top at y 0.036, the optic's middle at z -0.16)
        // (14 Dec 2026: on a rifle with a rail of its own, the clamps on its lugs as the mesh has them; each optic slid along
        //  the rail to where it clears the rifle's sights - FitOptics)
        if (NatoRifle(rk) || rk == RifleAk12) top = RailTopMeasured(rifle, rk, top, zc);
        var o = Node(rifle, "rifle optics", new Vector3(0, top - 0.036f, zc + 0.16f));
        MgOptics(o, false); AcogOn(o);
        FitOptics(rifle, o, "rifle" + rk, false);
        PaintOpticsLikeRail(RifleKey(rk), o, mount);          // (15 Dec 2026: the optics in the rail's paint)
        RifleSetOptic(rifle, 0);
    }

    /// <summary>Put optic k (0: the rifle's own sights) on; returns the eye point of the sight in use.</summary>
    public static Transform RifleSetOptic(Transform rifle, int k)
    {
        if (!rifle) return null;
        var o = Find(rifle, "rifle optics"); if (!o) return Find(rifle, "Sight");
        k = Mathf.Clamp(k, 0, RifleOpticCount - 1);
        for (int i = 1; i < RifleOpticCount; i++) { var oi = Find(o, "Optic" + i); if (oi) oi.gameObject.SetActive(i == k); }
        var m = Find(rifle, "rifle mount"); if (m) m.gameObject.SetActive(k > 0);
        // what the rail replaces: the FAL's carrying handle, the G36's sights on its handle
        foreach (var nm in new[] { "carry grip", "carry mount", "g36 sights" }) { var t = Find(rifle, nm); if (t) t.gameObject.SetActive(k == 0); }
        FoldCadRear(rifle, k > 0);          // (15 Dec 2026, owner: the NATO rear sight folds flat under any optic)
        return k == 0 ? Find(rifle, "Sight") : Find(o, "Sight" + k);
    }

    /// <summary>The optic on a rifle now (0 none).</summary>
    public static int RifleOpticOn(Transform rifle)
    {
        var o = rifle ? Find(rifle, "rifle optics") : null; if (!o) return 0;
        for (int i = 1; i < RifleOpticCount; i++) { var oi = Find(o, "Optic" + i); if (oi && oi.gameObject.activeSelf) return i; }
        return 0;
    }
}
