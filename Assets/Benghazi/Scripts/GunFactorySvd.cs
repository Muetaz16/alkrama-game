using UnityEngine;

// ---------- SVD Dragunov marksman rifle with the PSO-1 sight ----------
// 7.62 x 54R, gas-operated, 10-round box magazine. Built part by part from the owner's photographs (the rifle from
// both sides, the exploded Soviet manual poster, the infographics with its dimensions - 1225 mm long, a 620 mm
// barrel) and from what the PSO-1 is:
//   - the milled-and-stamped receiver of the Kalashnikov family, its dust cover, the big safety lever on the right,
//     the charging handle and the ejection port on the right, the side rail for the sight on the LEFT
//   - the skeleton stock of red-brown laminate: the pistol grip is part of it; behind the grip the big opening,
//     a straight lower bar to the toe, the small slot by the butt, the removable cheek rest on the comb, a steel plate
//   - the round wooden handguard with its two rows of three cooling slots, steel ferrules at both ends, the gas block
//     and the regulator in front of it
//   - the long thin barrel, the front sight in its hood with the bayonet lug under it, and the long flash hider with
//     its five slots - or, on the other version, a suppressor in its place
//   - the curved 10-round magazine with its pressed ribs
//   - the PSO-1, 4x: sun shade, objective, the turret housing with the elevation drum on top, windage on the right and
//     the battery of the illuminated reticle on the left, the eyepiece with its long ribbed rubber eyecup, all on the
//     side bracket that clamps to the rail on the left of the receiver. The reticle itself (the chevrons, the windage
//     scale and the range-finding curve) is drawn by the weapon when he looks through it.
// Two versions in the armoury: without and with the suppressor. Units are metres; +z the muzzle, +y up, +x right.
public static partial class GunFactory
{
    static Material mSvdSteel, mSvdWood, mSvdCheek, mSvdCan;
    static MeshPlan svSteel, svWood, svCheek, svCan, svRubber;

    static void InitSvd()
    {
        InitPkm();
        if (mSvdSteel) return;
        // the black oxide of the Izhmash rifles: deep, even, a dull sheen (no worn-bare patches: below zero)
        var tSvd = Upload(SteelData(512, -0.4f, 61, new Color32(30, 31, 34, 255), 0.64f, 0.44f, 0.14f), "SvdSteel");
        mSvdSteel = Pbr("SvdSteel", tSvd, Color.white, 1f, 0.35f);
        // the stock and handguard: their own laminate - fewer, thicker plies than the AK's, a longer wavier grain, a
        // satin lacquer - stained the deep red-brown of the photographs (the AK's wood tinted orange read as paint)
        var tSvdWood = Upload(WoodData(1024, 512, 73, 9, 0.12f, 0.85f), "SvdWood");
        mSvdWood = Pbr("SvdWood", tSvdWood, new Color(0.88f, 0.56f, 0.40f), 1f, 1f);      // deeper: under the armory's warm lamps 1/0.7/0.52 read orange
        mSvdCheek = new Material(mPoly) { name = "SvdCheek" }; mSvdCheek.SetColor("_BaseColor", new Color(0.95f, 0.72f, 0.62f));   // dark brown leatherette
        mSvdCan = Pbr("SvdCan", tSvd, new Color(0.78f, 0.78f, 0.80f), 0.85f, 0.25f);                                                // the suppressor: flat black
        MeshPlan Plan(Material mat, float su, float sv, bool metal) { var p = One(su, sv, 2, metal); p.mats[0] = mat; return p; }
        svSteel = Plan(mSvdSteel, 0.16f, 0.16f, true); svWood = Plan(mSvdWood, 0.40f, 0.10f, false); svCheek = Plan(mSvdCheek, 0.09f, 0.09f, false);
        svCan = Plan(mSvdCan, 0.16f, 0.16f, true); svRubber = Plan(rubber, 0.08f, 0.08f, false);
    }

    /// <summary>The sniper rifle: the SVD, with or without its suppressor (by default the one the player chose).</summary>
    public static Transform Sniper(Transform parent) { var t = Svd(parent, HeroRoster.SvdSuppressed); SetSkin(t, SvdSkin, SvdCamoFull); return t; }      // the player's: in the finish he chose

    public static Transform Svd(Transform parent, bool suppressed) => Finish(SvdMake(parent, suppressed));
    static Transform SvdMake(Transform parent, bool suppressed)
    {
        InitSvd();
        var g = Node(parent, "Sniper", Vector3.zero);
        const float by = 0.035f, ys = 0.110f;                     // the line of the bore, the axis of the sight
        int[] S = { -1, 1 };

        // ---- receiver ----
        Emit(g, "svd receiver", svSteel, s =>
        {
            s.Slab(Fillet(P(-0.125f, 0.000f, 0.118f, 0.000f, 0.128f, 0.012f, 0.128f, 0.056f, -0.125f, 0.060f), 0.003f, 2), 0.040f, 0.0024f, 2);
            // the dust cover: rounded on top, the rib along it
            s.Slab(Fillet(P(-0.128f, 0.052f, 0.090f, 0.052f, 0.100f, 0.060f, 0.092f, 0.069f, -0.118f, 0.070f, -0.128f, 0.064f), 0.004f, 2), 0.036f, 0.0050f, 3);
            s.Box(V3(0, 0.0705f, -0.015f), V3(0.006f, 0.0022f, 0.17f), 0.0008f);
            s.Box(V3(0, 0.030f, 0.126f), V3(0.044f, 0.058f, 0.014f), 0.002f);                                  // front trunnion
            s.Box(V3(0, 0.032f, -0.128f), V3(0.040f, 0.062f, 0.010f), 0.0015f);                                 // rear tang
            s.Box(V3(0, -0.005f, 0.045f), V3(0.034f, 0.011f, 0.082f), 0.0018f);                                 // magazine well
            // rear sight block and its leaf, on the front of the receiver
            s.Box(V3(0, 0.069f, 0.111f), V3(0.030f, 0.018f, 0.034f), 0.0018f);
            s.BoxAt(V3(0, 0.0785f, 0.094f), V3(-3f, 0, 0), V3(0.020f, 0.0035f, 0.052f), 0.0007f);
            s.Box(V3(0, 0.081f, 0.100f), V3(0.024f, 0.006f, 0.008f), 0.0008f);
            // right side: the safety lever (a long plate), the two rails of the charging-handle slot
            s.BoxAt(V3(0.0212f, 0.038f, -0.036f), V3(-4f, 0, 0), V3(0.003f, 0.013f, 0.112f), 0.0009f);
            s.Box(V3(0.0212f, 0.0505f, 0.060f), V3(0.002f, 0.003f, 0.110f), 0.0007f);
            s.Box(V3(0.0212f, 0.0395f, 0.060f), V3(0.002f, 0.003f, 0.110f), 0.0007f);
            // left side: the rail the sight clamps to, with its two pins; the pressed dimples
            s.Box(V3(-0.0215f, 0.033f, 0.020f), V3(0.0045f, 0.017f, 0.124f), 0.0012f);
            foreach (float z in new[] { -0.030f, 0.070f }) s.Dome(V3(-0.0238f, 0.033f, z), V3(-1, 0, 0), 0.0026f, 0.0011f);
            foreach (int sx in S) foreach (float z in new[] { -0.105f, -0.060f, 0.105f }) s.Dome(V3(sx * 0.0201f, 0.012f, z), V3(sx, 0, 0), 0.0024f, 0.0010f);
            // trigger guard
            s.Slab(Band(P(-0.068f, -0.004f, -0.062f, -0.031f, -0.012f, -0.031f, -0.001f, -0.020f, 0.001f, -0.003f), 0.0026f), 0.010f, 0.0007f);
            // the magazine catch, behind the magazine
            s.Box(V3(0, -0.012f, 0.004f), V3(0.012f, 0.010f, 0.006f), 0.0012f);
        });
        Emit(g, "svd dark", pkBlack, s =>
        {
            s.Box(V3(0.0201f, 0.041f, 0.050f), V3(0.0006f, 0.016f, 0.070f), 0);                                // ejection port
            s.Box(V3(0.0201f, 0.045f, 0.060f), V3(0.0006f, 0.008f, 0.104f), 0);                                // handle slot
            float r = suppressed ? 0.0088f : 0.0042f, z = suppressed ? 0.9182f : 0.7718f;
            s.Rev(0, by, z - 0.0004f, r, z, r);                                                                // down the bore
            // the cooling slots of the handguard, two rows of three on each side
            foreach (int sx in S)
            {
                foreach (float zz in new[] { 0.210f, 0.272f, 0.334f }) s.BoxAt(V3(sx * 0.0228f, 0.0545f, zz), V3(0, 0, sx * 26f), V3(0.0022f, 0.0056f, 0.034f), 0.0012f);
                foreach (float zz in new[] { 0.180f, 0.242f, 0.304f }) s.BoxAt(V3(sx * 0.0228f, 0.0315f, zz), V3(0, 0, -sx * 26f), V3(0.0022f, 0.0056f, 0.034f), 0.0012f);
            }
            if (!suppressed)
                for (int k = 0; k < 5; k++) s.At(V3(0, by, 0), V3(0, 0, k * 72f + 36f)).Box(V3(0, 0.0101f, 0.738f), V3(0.0030f, 0.0016f, 0.052f), 0.0006f);   // the flash hider's slots
            s.Home();
        });
        Emit(g, "svd worn", pkBare, s =>
        {
            s.Slab(Band(P(-0.030f, -0.004f, -0.034f, -0.014f, -0.031f, -0.025f), 0.005f), 0.006f, 0.0018f, 2);          // trigger
            s.seg = 14; s.Rev(0, 0.056f, 0.431f, 0.0078f, 0.445f, 0.0078f, 0.447f, 0.0062f);                            // gas regulator
        });
        Node(g, "Eject", new Vector3(0.030f, 0.045f, 0.050f));     // out to the right
        var bolt = Node(g, "Bolt", new Vector3(0.021f, 0.045f, 0.088f));
        Emit(bolt, "svd handle", pkBare, s =>
        {
            s.Box(V3(0.005f, 0, 0), V3(0.012f, 0.0075f, 0.010f), 0.0012f);
            s.Cyl(V3(0.010f, 0, 0), V3(0.019f, 0.005f, 0), 0.0045f, 0.0012f, 14);                             // the knob, turned up a little
        }, new Vector3(0.006f, 0, 0)).name = "handle";

        // ---- barrel, gas system, handguard, front sight, flash hider or suppressor ----
        Emit(g, "svd barrel", svSteel, s =>
        {
            s.seg = 32;
            s.Rev(0, by, 0.128f, 0.0135f, 0.30f, 0.0128f, 0.40f, 0.0124f, 0.42f, 0.0112f, 0.66f, 0.0100f, 0.690f, 0.0098f);
            s.Rev(0, 0.056f, 0.134f, 0.0085f, 0.432f, 0.0085f);                                                  // gas tube (under the handguard)
            s.Ring(0, 0.043f, 0.125f, 0.0238f, 0.135f, 0.0238f, 0.135f, 0.0150f, 0.125f, 0.0150f);              // rear ferrule
            s.Ring(0, 0.043f, 0.390f, 0.0250f, 0.404f, 0.0250f, 0.404f, 0.0150f, 0.390f, 0.0150f);              // front ferrule
            s.Box(V3(0, 0.046f, 0.418f), V3(0.026f, 0.040f, 0.028f), 0.004f);                                    // gas block
            s.Cyl(V3(-0.014f, 0.040f, 0.418f), V3(-0.022f, 0.040f, 0.418f), 0.0055f, 0.001f, 12);                // the front sling swivel's boss
            // front sight: the clamp, the tower, the hood round the post, the bayonet lug under it
            s.Box(V3(0, 0.040f, 0.670f), V3(0.022f, 0.026f, 0.030f), 0.0028f);
            s.Slab(Fillet(P(0.660f, 0.050f, 0.682f, 0.050f, 0.678f, 0.070f, 0.664f, 0.070f), 0.002f), 0.014f, 0.0015f);
            foreach (int sx in S)
                s.SlabZ(0.671f, Band(P(sx * 0.0060f, 0.066f, sx * 0.0105f, 0.072f, sx * 0.0118f, 0.080f, sx * 0.0100f, 0.087f, sx * 0.0050f, 0.091f, 0, 0.0915f), sx * 0.0024f), 0.012f, 0.0006f);
            s.Box(V3(0, 0.076f, 0.671f), V3(0.0022f, 0.014f, 0.0022f), 0.0003f);
            s.Box(V3(0, 0.019f, 0.666f), V3(0.012f, 0.014f, 0.030f), 0.0018f);
            if (!suppressed)
                s.Rev(0, by, 0.688f, 0.0112f, 0.694f, 0.0112f, 0.696f, 0.0105f, 0.768f, 0.0105f, 0.772f, 0.0092f, 0.7722f, 0.0045f);   // the slotted flash hider
            else
                s.Rev(0, by, 0.688f, 0.0118f, 0.708f, 0.0118f);                                                  // the suppressor's mount
        });
        if (suppressed)
            Emit(g, "svd suppressor", svCan, s =>
            {
                s.seg = 36;
                s.Rev(0, by, 0.706f, 0.0150f, 0.712f, 0.0196f, 0.716f, 0.0202f, 0.906f, 0.0202f, 0.914f, 0.0180f, 0.918f, 0.0130f, 0.9182f, 0.0088f);
                for (int k = 0; k < 4; k++) s.Ring(0, by, 0.724f + k * 0.006f, 0.0205f, 0.727f + k * 0.006f, 0.0205f, 0.727f + k * 0.006f, 0.0198f, 0.724f + k * 0.006f, 0.0198f);   // grip rings at the back
            });
        Node(g, "Muzzle", new Vector3(0, by, suppressed ? 0.922f : 0.776f));
        Emit(g, "svd handguard", svWood, s =>
        {
            s.seg = 30;
            s.Rev(0, 0.043f, 0.134f, 0.0218f, 0.142f, 0.0250f, 0.380f, 0.0244f, 0.389f, 0.0222f);
        });
        Node(g, "GripL", new Vector3(0, 0.012f, 0.27f));             // the support hand under the handguard

        // ---- the skeleton stock ----
        // Traced off the owner's side photograph column by column (the wood's edges, 1 px = 0.7 mm there) and the
        // close photograph of the stock: a short pistol grip raked back, 50 mm front to back, flaring to a heel at
        // the bottom; the main opening only from the grip to under the front of the cheek rest (130 mm, not the
        // whole stock); the lower bar rising gently from the toe to the grip, 13 mm deep at the front and 19 at the
        // back; the solid rear part with its rounded square hole for the hand and the sling; the comb dropping
        // under the cheek rest. Receiver to butt plate 270 mm (1225 mm over all with the 620 mm barrel).
        Emit(g, "svd stock", svWood, s => s.Slab(
            Fillet(P(-0.125f, 0.060f, -0.125f, 0.004f, -0.066f, 0.000f, -0.072f, -0.022f, -0.081f, -0.040f, -0.089f, -0.058f, -0.095f, -0.072f, -0.100f, -0.080f,
                     -0.130f, -0.081f, -0.144f, -0.0735f, -0.158f, -0.064f, -0.170f, -0.0555f, -0.206f, -0.057f, -0.251f, -0.066f, -0.309f, -0.072f, -0.386f, -0.078f,
                     -0.386f, 0.033f, -0.330f, 0.033f, -0.318f, 0.026f, -0.190f, 0.026f, -0.178f, 0.035f, -0.140f, 0.036f, -0.128f, 0.052f), 0.007f),
            0.036f, 0.0055f, 3,
            Fillet(P(-0.137f, 0.012f, -0.140f, -0.020f, -0.146f, -0.034f, -0.156f, -0.040f, -0.250f, -0.047f, -0.258f, -0.041f, -0.258f, 0.008f, -0.250f, 0.013f), 0.008f),
            Fillet(RectZY(-0.362f, -0.330f, -0.039f, 0.012f), 0.0125f, 3)));
        // the cheek rest: a pad of leatherette over the comb, from over the opening's back to near the butt
        Emit(g, "svd cheek rest", svCheek, s =>
        {
            s.Slab(Fillet(P(-0.188f, 0.026f, -0.318f, 0.026f, -0.322f, 0.036f, -0.312f, 0.050f, -0.200f, 0.057f, -0.188f, 0.046f), 0.006f), 0.040f, 0.0055f, 3);
        });
        Emit(g, "svd stock steel", svSteel, s =>
        {
            s.Slab(Fillet(RectZY(-0.395f, -0.385f, -0.079f, 0.034f), 0.004f, 2), 0.037f, 0.0016f, 2);           // butt plate
            foreach (float y in new[] { -0.062f, 0.016f }) s.Dome(V3(0, y, -0.3952f), V3(0, 0, -1), 0.0030f, 0.0010f);
            foreach (int sx in S) s.Box(V3(sx * 0.0212f, 0.032f, -0.250f), V3(0.0028f, 0.022f, 0.020f), 0.0009f);  // the cheek rest's clamp, at the opening's back
        });

        // ---- the 10-round magazine ----
        var mag = Node(g, "Magazine", new Vector3(0, 0.000f, 0.046f));
        Emit(mag, "svd magazine", svSteel, s =>
        {
            s.Slab(Fillet(P(-0.036f, 0.002f, 0.034f, 0.002f, 0.040f, -0.098f, -0.028f, -0.104f), 0.0045f, 2), 0.028f, 0.0022f, 2);
            foreach (int sx in S)
            {
                foreach (float z in new[] { -0.019f, -0.004f, 0.011f, 0.026f }) s.BoxAt(V3(sx * 0.0143f, -0.058f, z + 0.002f), V3(-3.5f, 0, 0), V3(0.0022f, 0.068f, 0.0042f), 0.0009f);   // the pressed ribs
                s.Box(V3(sx * 0.0143f, -0.022f, 0.003f), V3(0.0022f, 0.0042f, 0.058f), 0.0009f);
            }
            s.BoxAt(V3(0.004f, -0.105f, 0.006f), V3(-3.5f, 0, 0), V3(0.032f, 0.007f, 0.074f), 0.0018f);                     // floor plate
            s.Box(V3(0, -0.003f, -0.037f), V3(0.012f, 0.010f, 0.004f), 0.0008f);                                            // the catch lug
        });

        // ---- the PSO-1 sight on its side bracket ----
        Emit(g, "svd pso1", pkOptic, s =>
        {
            s.seg = 32;
            s.Ring(0, ys, 0.104f, 0.0205f, 0.170f, 0.0205f, 0.170f, 0.0182f, 0.104f, 0.0182f);                // sun shade
            s.Rev(0, ys, 0.070f, 0.0138f, 0.084f, 0.0205f, 0.106f, 0.0205f);                                   // objective housing
            s.Rev(0, ys, -0.070f, 0.0136f, 0.072f, 0.0136f);                                                    // main tube
            s.Box(V3(0, ys, 0.004f), V3(0.031f, 0.031f, 0.062f), 0.0045f);                                     // turret housing
            s.Cyl(V3(0, ys + 0.015f, 0.004f), V3(0, ys + 0.031f, 0.004f), 0.0128f, 0.0012f, 28);               // elevation drum
            s.Cyl(V3(0, ys + 0.031f, 0.004f), V3(0, ys + 0.036f, 0.004f), 0.0098f, 0.0010f, 24);
            s.Cyl(V3(0.015f, ys, 0.004f), V3(0.031f, ys, 0.004f), 0.0118f, 0.0012f, 28);                       // windage drum
            s.Cyl(V3(-0.015f, ys, -0.030f), V3(-0.029f, ys, -0.030f), 0.0086f, 0.0010f, 22);                   // the reticle lamp's battery
            s.Box(V3(-0.020f, ys + 0.011f, -0.050f), V3(0.006f, 0.006f, 0.010f), 0.0012f);                     // its switch
            s.Rev(0, ys, -0.128f, 0.0186f, -0.112f, 0.0186f, -0.106f, 0.0172f, -0.098f, 0.0150f, -0.070f, 0.0138f);   // eyepiece and diopter ring
            for (int k = 0; k < 6; k++) s.Ring(0, ys, -0.125f + k * 0.0022f, 0.0190f, -0.1240f + k * 0.0022f, 0.0190f, -0.1240f + k * 0.0022f, 0.0184f, -0.125f + k * 0.0022f, 0.0184f);
            // the side bracket from the rail on the left of the receiver up to the sight, its clamp lever
            s.At(V3(-0.026f, 0, 0)).Slab(Fillet(P(-0.036f, 0.022f, 0.072f, 0.022f, 0.072f, 0.058f, 0.044f, 0.094f, -0.018f, 0.094f, -0.036f, 0.060f), 0.004f), 0.008f, 0.0014f, 2);
            s.Home();
            s.Box(V3(-0.012f, 0.0935f, 0.008f), V3(0.030f, 0.010f, 0.088f), 0.0018f);                          // the saddle under the sight
            s.BoxAt(V3(-0.0325f, 0.040f, 0.050f), V3(0, 0, 0), V3(0.004f, 0.009f, 0.054f), 0.0012f);           // clamp lever
            s.Cyl(V3(-0.031f, 0.040f, 0.022f), V3(-0.037f, 0.040f, 0.022f), 0.0055f, 0.0010f, 14);
        });
        Emit(g, "svd eyecup", svRubber, s =>
        {
            s.seg = 32;
            s.Ring(0, ys, -0.206f, 0.0222f, -0.197f, 0.0226f, -0.184f, 0.0206f, -0.150f, 0.0192f, -0.128f, 0.0180f,
                          -0.128f, 0.0150f, -0.206f, 0.0168f);
            for (int k = 0; k < 4; k++) s.Ring(0, ys, -0.176f + k * 0.010f, 0.0207f - k * 0.0003f, -0.172f + k * 0.010f, 0.0207f - k * 0.0003f,
                                                   -0.172f + k * 0.010f, 0.0190f, -0.176f + k * 0.010f, 0.0190f);
        });
        Part(g, cyl, glass, new Vector3(0, ys, 0.100f), new Vector3(0.036f, 0.0006f, 0.036f), new Vector3(90, 0, 0), "objective lens");
        Part(g, cyl, glass, new Vector3(0, ys, -0.134f), new Vector3(0.028f, 0.0006f, 0.028f), new Vector3(90, 0, 0), "eyepiece lens");
        Node(g, "Sight", new Vector3(0, ys, -0.215f));
        return g;
    }
}
