using UnityEngine;

// The assault rifles' accessories (the owner's armoury, phase two): what goes on the muzzle and what goes on the barrel,
// on the AK-47, the AK-74, the FAL and the G36 - built once with the rifle, all off, and put on by RifleSetKit.
//
//   the muzzle    0  the rifle's own device (the AK-47's slant compensator, the AK-74's brake, the FAL's and the G36's
//                    flash hiders), as modelled
//                 1  a suppressor: a can that slides over that device and locks on it (as the real quick-detach cans
//                    do), its rear just ahead of the front sight - so the sights, the gas block and the bayonet lug are
//                    untouched. The "Muzzle" point (the flame, the tracer, the sound) goes to the can's front.
//   the barrel    0  nothing   1  a visible laser   2  a weapon light
//                 both on a clamp round the bare barrel AHEAD of the handguard, on its right - where nothing else is: the
//                 support hand holds the handguard behind it (its fingers are fitted to the gun's surface, so a part
//                 where they lie would move them), the gas tube is above, the cleaning rod below, the charging handle
//                 far back. The light's and the laser's front each carry a "kit beam" point along the bore.
//
// Each rifle's places, measured on its model (WeaponImportBk's profiles; RifleProfile for the AK-47): the end of its
// front sight block, the bare barrel between the handguard and the front sight. Metres in the rifle's own space: +z to
// the muzzle, +y up, +x right; the bore is 61 mm up on all four.
// The parts are the optics' anodised black (mScope): the full coat paints them as it paints the optic bodies; the
// lenses and the laser's aperture are never painted.
public static partial class GunFactory
{
    const float KitBoreY = 0.061f;
    // the end of the front sight block (the can starts past it) and the middle of the bare barrel (the clamp)
    // (the arsenal, off each model: the AK-74's and the AK-103's front sight stands near the muzzle - the clamp on the bare
    //  barrel behind it; the AK-12's stands on its gas block - the clamp on the barrel ahead of it)
    // (the NATO rifles: their front sights stand on the gas block under the rail - the clamp on the bare barrel ahead of the
    //  handguard, short of the muzzle device)
    static (float sightEnd, float clampZ) KitFor(int rk) => NatoRifle(rk) ? (AkInfo(rk).FrontSightV.z + 0.012f, Mathf.Min((AkInfo(rk).handguardZ != null && AkInfo(rk).handguardZ.Length >= 2 ? AkInfo(rk).handguardZ[1] : 0.40f) + 0.045f, AkInfo(rk).MuzzleV.z - 0.075f))
        : ArsenalRifle(rk) ? (AkInfo(rk).FrontSightV.z + 0.012f, AkInfo(rk).FrontSightV.z + (rk == RifleAk12 ? 0.055f : -0.065f))
        : rk == RifleFal ? (0.530f, 0.600f) : rk == RifleG36 ? (0.600f, 0.610f) : (0.604f, 0.525f);
    static Material mLensLight;
    // The can each rifle takes, by its round (V2 brief, 14 Dec 2026: no one can for all): its radius, how far it reaches
    // past the muzzle, its kind (0 a PBS-type can - a plain long tube on a thread, no collar; 1 a quick-detach can - its
    // locking collar and two weld rings; 2 a heavy quick-detach can for the full-power round - a third ring)
    //   7.62x39 (AK-47, AK-103)  PBS-1      35 mm, 175 mm out      5.45x39 (AK-74)   PBS-4   35 mm, 160 mm out
    //   AK-12                    its QD can 40 mm, 140 mm out      5.56 NATO (M4A1, HK416, G36K, FAMAS)  QD  38 mm, 135 mm out
    //   7.62 NATO (HK417, SCAR-H) heavy QD  44 mm, 165 mm out      .300 BLK (HK437)  QD  40 mm, 150 mm out
    public static (float r, float reach, int kind, string ar, string en) CanFor(int rk) => rk switch
    {
        RifleAk47 or RifleAk103B or RifleAk103G => (0.0175f, 0.175f, 0, "كاتم PBS-1 لعيار 7.62×39", "PBS-1 can, 7.62x39"),
        RifleAk74 => (0.0175f, 0.160f, 0, "كاتم PBS-4 لعيار 5.45×39", "PBS-4 can, 5.45x39"),
        RifleAk12 => (0.0200f, 0.140f, 1, "كاتم AK-12 سريع الفك", "AK-12 quick-detach can"),
        RifleHk417 or RifleScarH => (0.0220f, 0.165f, 2, "كاتم ثقيل سريع الفك لعيار 7.62 الناتو", "Heavy 7.62 NATO quick-detach can"),
        RifleHk437 => (0.0200f, 0.150f, 1, "كاتم تكتيكي لعيار .300 BLK", ".300 BLK tactical can"),
        _ => (0.0190f, 0.135f, 1, "كاتم 5.56 الناتو سريع الفك", "5.56 NATO quick-detach can"),
    };

    /// <summary>The suppressor and the barrel clamp with the laser and the light on a rifle (all off).</summary>
    static void RifleKit(Transform rifle, int rk)
    {
        if (!rifle || Find(rifle, "rifle kit")) return;
        InitPkm();
        if (!mLensLight) mLensLight = Rp.Lit("WeaponLightLens", new Color(0.86f, 0.88f, 0.84f), 0f, 0.95f);
        var muzzle = Find(rifle, "Muzzle"); float mz = muzzle ? muzzle.localPosition.z : 0.68f;
        var kit = Node(rifle, "rifle kit", Vector3.zero);
        Node(kit, "Muzzle home", new Vector3(0, KitBoreY, mz));
        var (sightEnd, clampZ) = KitFor(rk);

        // ---- the suppressor (CanFor: its round's own can): its rear over the muzzle device, a flat front cap
        var cf = CanFor(rk); float cr = cf.r;
        float z0 = Mathf.Max(sightEnd + 0.004f, mz - 0.05f), z1 = mz + cf.reach, len = z1 - z0;
        var can = Node(kit, "rifle suppressor", new Vector3(0, KitBoreY, z0));
        Emit(can, "rifle suppressor " + rifleName[rk], pkOptic, s =>
        {
            s.seg = 24;
            if (cf.kind == 0)
            {
                // the PBS: a thin threaded neck, a step out to the tube, a plain tube with a rounded front shoulder
                s.Rev(0, 0, 0f, 0.0110f, 0.016f, 0.0110f, 0.020f, cr - 0.001f, 0.024f, cr, len - 0.008f, cr, len - 0.002f, cr - 0.0025f, len, cr - 0.0045f);
                s.Ring(0, 0, 0.004f, 0.0118f, 0.012f, 0.0118f, 0.012f, 0.0112f, 0.004f, 0.0112f);              // the thread ring
            }
            else
            {
                s.Rev(0, 0, 0f, cr - 0.006f, 0.004f, cr - 0.005f, 0.012f, cr - 0.005f, 0.018f, cr, len - 0.005f, cr, len, cr - 0.0025f);
                // the locking collar's ring and its grip flutes, the rings along the body (where its baffles are welded)
                s.Ring(0, 0, 0.004f, cr - 0.0043f, 0.011f, cr - 0.0043f, 0.011f, cr - 0.0051f, 0.004f, cr - 0.0051f);
                foreach (float z in cf.kind == 2 ? new[] { 0.32f, 0.56f, 0.80f } : new[] { 0.40f, 0.70f })
                    s.Ring(0, 0, len * z, cr + 0.0004f, len * z + 0.004f, cr + 0.0004f, len * z + 0.004f, cr - 0.0001f, len * z, cr - 0.0001f);
            }
        });
        Emit(can, "rifle suppressor bore", pkBlack, s => { s.seg = 16; s.Rev(0, 0, len - 0.0004f, 0.0052f, len + 0.0004f, 0.0052f); }, new Vector3(0, 0, 0));
        Node(can, "can front", new Vector3(0, 0, len + 0.002f));
        can.gameObject.SetActive(false);

        // ---- the clamp round the barrel with its short rail out to the right
        // on the RIGHT of the barrel: the side the armoury's pictures show, and in the first-person view the side
        // away from the support hand's wrist
        var clamp = Node(kit, "rifle side clamp", new Vector3(0, KitBoreY, clampZ));
        Emit(clamp, "rifle side clamp", pkOptic, s =>
        {
            s.seg = 18;
            s.Rev(0, 0, -0.013f, 0.0112f, 0.013f, 0.0112f);                                     // the ring, closed round the barrel
            s.Box(V3(0.0175f, 0, 0), V3(0.014f, 0.012f, 0.026f), 0.0012f);                       // the arm out to the side
            s.Cyl(V3(0.006f, -0.0118f, -0.008f), V3(0.006f, -0.0118f, 0.008f), 0.0022f, 0.0004f, 8); // its bolt underneath
            s.Box(V3(0.0262f, 0, 0), V3(0.0060f, 0.0156f, 0.040f), 0.0008f);                     // the rail's bar, standing on its side
            for (int i = 0; i < 4; i++) s.Box(V3(0.0300f, 0, -0.0156f + i * 0.0104f), V3(0.0052f, 0.0212f, 0.0054f), 0.0012f);
        });
        clamp.gameObject.SetActive(false);

        // ---- the laser: a flat box on the rail, its aperture and a lens on the front, a pad switch on its back
        var laser = Node(clamp, "rifle laser", new Vector3(0.0420f, 0, 0));
        Emit(laser, "rifle laser", pkOptic, s =>
        {
            s.Box(V3(-0.0050f, 0, 0), V3(0.0060f, 0.0190f, 0.032f), 0.0010f);                    // the clamp on the rail
            s.Box(V3(0.0045f, 0, 0.012f), V3(0.0150f, 0.0260f, 0.072f), 0.0025f);                // the body
            s.Box(V3(0.0045f, 0.0138f, -0.006f), V3(0.0080f, 0.0018f, 0.012f), 0.0008f);         // the switch on top
            s.Cyl(V3(0.0045f, 0.0060f, 0.048f), V3(0.0045f, 0.0060f, 0.0505f), 0.0048f, 0.0005f, 14);
            s.Cyl(V3(0.0045f, -0.0062f, 0.048f), V3(0.0045f, -0.0062f, 0.0505f), 0.0042f, 0.0005f, 14);
        });
        Emit(laser, "rifle laser aperture", pkBlack, s => { s.seg = 12; s.Rev(0.0045f, 0.0060f, 0.0505f, 0.0030f, 0.0512f, 0.0030f); s.Rev(0.0045f, -0.0062f, 0.0505f, 0.0034f, 0.0512f, 0.0034f); });
        Node(laser, "kit beam", new Vector3(0.0045f, 0.0060f, 0.053f));
        laser.gameObject.SetActive(false);

        // ---- the light: a tube along the barrel on its rail clamp, the head a little wider, the lens in front, the
        // tail switch at the back (pressed by the thumb of the support hand reaching forward)
        var light = Node(clamp, "rifle light", new Vector3(0.0420f, 0, 0));
        Emit(light, "rifle light", pkOptic, s =>
        {
            s.Box(V3(-0.0050f, 0, 0), V3(0.0060f, 0.0190f, 0.032f), 0.0010f);
            s.Box(V3(0.0010f, 0, 0), V3(0.0080f, 0.0120f, 0.026f), 0.0010f);
            s.seg = 20;
            s.Rev(0.0100f, 0, -0.030f, 0.0085f, -0.026f, 0.0112f, 0.040f, 0.0112f, 0.046f, 0.0135f, 0.066f, 0.0135f, 0.068f, 0.0125f);
            s.Ring(0.0100f, 0, 0.050f, 0.0139f, 0.054f, 0.0139f, 0.054f, 0.0134f, 0.050f, 0.0134f);
        });
        Emit(light, "rifle light lens", PlanOf(mLensLight), s => { s.seg = 20; s.Rev(0.0100f, 0, 0.0675f, 0.0112f, 0.0688f, 0.0108f); });
        Node(light, "kit beam", new Vector3(0.0100f, 0, 0.070f));
        light.gameObject.SetActive(false);
    }

    static MeshPlan lensPlan;
    static MeshPlan PlanOf(Material m) { if (lensPlan == null) { lensPlan = One(0.05f, 0.05f, 2, false); } lensPlan.mats[0] = m; return lensPlan; }

    /// <summary>The rifle's suppressor on or off and what is on its barrel (0 nothing, 1 laser, 2 light); the "Muzzle"
    /// point goes to the front of what is on the muzzle. Nothing is built or destroyed: parts shown and hidden.</summary>
    public static void RifleSetKit(Transform rifle, bool suppressed, int side)
    {
        var kit = rifle ? Find(rifle, "rifle kit") : null; if (!kit) return;
        var can = Find(kit, "rifle suppressor"); if (can) can.gameObject.SetActive(suppressed);
        var clamp = Find(kit, "rifle side clamp"); if (clamp) clamp.gameObject.SetActive(side > 0);
        var laser = Find(kit, "rifle laser"); if (laser) laser.gameObject.SetActive(side == 1);
        var light = Find(kit, "rifle light"); if (light) light.gameObject.SetActive(side == 2);
        var muzzle = Find(rifle, "Muzzle"); var home = Find(kit, "Muzzle home"); var front = can ? Find(can, "can front") : null;
        if (muzzle && home) muzzle.position = suppressed && front ? front.position : home.position;
    }

    /// <summary>The player's rifle: suppressed (it is not the SVD) and what is on its barrel.</summary>
    public static bool RifleQuiet => HeroRoster.RifleSuppressed;
    public static int RifleSideOn => Mathf.Clamp(HeroRoster.RifleSide, 0, 2);
}
