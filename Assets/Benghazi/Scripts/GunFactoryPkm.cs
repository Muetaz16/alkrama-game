using System.Collections.Generic;
using UnityEngine;

// ---------- PKM general-purpose machine gun ----------
// 7.62 x 54R, fed from the right by a belt out of the 100-round box that hangs under the receiver. Modelled on the
// owner's photographs of the real gun, part by part:
//   - stamped, riveted receiver with reinforcing plates at the trunnion and at the back, a pressed rib along each
//     side, the slot of the charging handle on the right, the ejection port on the left
//   - top cover with rounded shoulders and two pressed ribs, hinged at its front end (it is lifted to lay the belt
//     on the feed tray); the tangent rear sight is riveted on it
//   - quick-change barrel: heavy fluted end at the chamber, taper to the muzzle, slotted flash hider, front sight
//     between two curved ears, the carrying handle on its collar
//   - gas tube UNDER the barrel, gas block and regulator, stamped bipod folded back under it
//   - laminated stock with the big cut-out, steel butt plate with the shoulder rest folded on it
//   - stamped, painted ammunition box with pressed panels and its folding handle; brass rounds in steel links
// Nothing here is a plain box or cylinder: every part has chamfered or rounded edges and goes through the same
// rebuild as the real AK (GunFactory.Rebuild), so it gets true steel, laminate and paint with normal maps and
// worn-bright edges.
// Three versions, all in the one model (PkmSetOptic shows one):
//   Optic0  iron sights: the notch at the back of the cover and the post at the muzzle
//   Optic1  holographic sight: a square window under a protective hood; the reticle is a ring with a dot in it
//   Optic2  red-dot sight: a round tube with a tinted lens; the reticle is a single dot
// The two sights sit on a rail on the top cover and lift with it. The reticles themselves are drawn by the weapon
// at the point of aim (they are projected at infinity: they lie on the target, not on the glass).
public static partial class GunFactory
{
    static Material holoGlass, dotGlass, mPkSteel, mPkCover, mPkOlive, mPkGrip, mPkWood, mPkBrass, mPkCopper;
    static Material mSawSteel, mSawPouch, mSawPoly;
    static MeshPlan pkSaw, pkPoly, pkPouch, pkStock, pkPad;
    static MeshPlan pkSteel, pkCover, pkBare, pkOlive, pkGrip, pkWood, pkBrass, pkCopper, pkLink, pkOptic, pkBlack;

    static void InitPkm()
    {
        Init(); InitPbr();
        if (mPkSteel) return;
        holoGlass = new Material(Rp.Fx) { name = "HoloGlass", color = new Color(0.55f, 0.75f, 0.70f, 0.07f) };
        dotGlass = new Material(Rp.Fx) { name = "DotGlass", color = new Color(0.95f, 0.6f, 0.3f, 0.05f) };
        // the PKM's finish is a black oxide under baked enamel: darker than the AK's parkerising, a soft sheen, grey
        // steel where it is rubbed through
        // (below zero: no worn-bare patches; the few scratches are fine and faint - they read as white flakes before)
        var tPk = Upload(SteelData(512, -0.4f, 41, new Color32(33, 34, 38, 255), 0.72f, 0.47f, 0.18f), "PkmSteel");
        // the ammunition box: olive paint on stamped steel (the paint is not a metal; the steel under it is)
        var tOlive = Upload(SteelData(512, 0.03f, 42, new Color32(60, 66, 44, 255), 0.04f, 0.26f, 0.5f), "PkmOlive");
        mPkSteel = Pbr("PkmSteel", tPk, Color.white, 1f, 0.35f);
        mPkCover = Pbr("PkmCover", tPk, new Color(0.9f, 0.91f, 0.95f), 1f, 0.3f);
        mPkOlive = Pbr("PkmOlive", tOlive, Color.white, 0.9f, 0.6f);
        mPkGrip = new Material(mPoly) { name = "PkmGrip" }; mPkGrip.SetColor("_BaseColor", new Color(1f, 0.76f, 0.6f));     // dark brown plastic
        mPkWood = new Material(mWood) { name = "PkmWood" }; mPkWood.SetColor("_BaseColor", new Color(0.44f, 0.235f, 0.15f));             // the dark red-brown laminate of the photographs of the owner's new photograph (between the old orange and plum)
        mPkBrass = Rp.Lit("PkmBrass", new Color(0.80f, 0.62f, 0.31f), 1f, 0.74f);
        mPkCopper = Rp.Lit("PkmCopper", new Color(0.72f, 0.42f, 0.26f), 1f, 0.62f);
        MeshPlan Plan(Material mat, float su, float sv, bool metal) { var p = One(su, sv, 2, metal); p.mats[0] = mat; return p; }
        pkSteel = Plan(mPkSteel, 0.16f, 0.16f, true); pkCover = Plan(mPkCover, 0.16f, 0.16f, true); pkBare = Plan(mBare, 0.10f, 0.10f, false);
        pkOlive = Plan(mPkOlive, 0.20f, 0.20f, false); pkGrip = Plan(mPkGrip, 0.09f, 0.09f, false); pkWood = Plan(mPkWood, 0.30f, 0.11f, false);
        pkBrass = Plan(mPkBrass, 0.1f, 0.1f, false); pkCopper = Plan(mPkCopper, 0.1f, 0.1f, false); pkLink = Plan(mMag, 0.08f, 0.08f, false);
        pkOptic = Plan(mScope, 0.16f, 0.16f, true); pkBlack = Plan(mBore, 0.1f, 0.1f, false);
        // M249: charcoal manganese phosphate, flatter than the PKM's enamel; black polymer furniture; an olive nylon pouch
        var tSaw = Upload(SteelData(512, -0.4f, 43, new Color32(41, 42, 44, 255), 0.60f, 0.40f, 0.14f), "SawSteel");
        var tPouch = Upload(PolymerData(256, 44, 1.25f, 1.30f, 0.92f), "SawPouch");
        mSawSteel = Pbr("SawSteel", tSaw, Color.white, 0.70f, 0.45f);
        mSawPouch = Pbr("SawPouch", tPouch, Color.white, 0.45f, 1.6f);
        pkSaw = Plan(mSawSteel, 0.16f, 0.16f, true); mSawPoly = new Material(mPoly) { name = "SawPolymer" }; mSawPoly.SetColor("_BaseColor", new Color(0.36f, 0.36f, 0.38f)); pkPoly = Plan(mSawPoly, 0.09f, 0.09f, false); pkPouch = Plan(mSawPouch, 0.05f, 0.05f, false);
        // the stock: dark grey glass-filled polymer with a faint satin, the butt pad a dead-black rubber
        var mSawStock = new Material(mPoly) { name = "SawStock" }; mSawStock.SetColor("_BaseColor", new Color(0.21f, 0.21f, 0.22f)); pkStock = Plan(mSawStock, 0.09f, 0.09f, false);
        var mSawPad = new Material(mPoly) { name = "SawPad" }; mSawPad.SetColor("_BaseColor", new Color(0.12f, 0.12f, 0.125f)); if (mSawPad.HasProperty("_Smoothness")) mSawPad.SetFloat("_Smoothness", 0.12f); pkPad = Plan(mSawPad, 0.09f, 0.09f, false);
    }

    static Vector3 V3(float x, float y, float z) => new Vector3(x, y, z);

    public static Transform PKM(Transform parent)
    {
        InitPkm();
        var g = Node(parent, "PKM", Vector3.zero);
        const float by = 0.045f;                                   // the line of the bore
        int[] S = { -1, 1 };

        // ---- receiver ----
        Emit(g, "pkm receiver", pkSteel, s =>
        {
            s.Slab(Fillet(P(-0.146f, -0.010f, 0.192f, -0.010f, 0.222f, 0.000f, 0.222f, 0.069f, -0.146f, 0.069f), 0.0035f, 2), 0.050f, 0.0024f, 2);
            s.Box(V3(0, 0.030f, -0.150f), V3(0.046f, 0.078f, 0.012f), 0.0015f);                 // the block the stock is pinned to
            s.Box(V3(0, 0.034f, 0.232f), V3(0.054f, 0.074f, 0.026f), 0.003f);                   // barrel socket
            foreach (int sx in S)
            {
                s.Box(V3(sx * 0.0256f, 0.030f, 0.186f), V3(0.0018f, 0.072f, 0.066f), 0.0008f);  // reinforcing plate at the trunnion
                s.Box(V3(sx * 0.0256f, 0.030f, -0.116f), V3(0.0018f, 0.072f, 0.052f), 0.0008f); // and at the back
                s.Box(V3(sx * 0.0255f, 0.002f, 0.035f), V3(0.0024f, 0.0075f, 0.2f), 0.0011f);   // pressed rib
                var dir = V3(sx, 0, 0);
                foreach (float z in new[] { 0.166f, 0.206f, -0.132f, -0.100f }) foreach (float y in new[] { 0.004f, 0.058f }) s.Dome(V3(sx * 0.0265f, y, z), dir, 0.0029f, 0.0013f);
                foreach (float z in new[] { -0.055f, 0.02f, 0.095f }) s.Dome(V3(sx * 0.025f, sx > 0 ? 0.0475f : 0.061f, z), dir, 0.0026f, 0.0012f);
            }
            // right: the two rails of the charging-handle slot, the lip under the feed opening
            s.Box(V3(0.0256f, 0.0402f, 0.02f), V3(0.002f, 0.0034f, 0.236f), 0.0008f);
            s.Box(V3(0.0256f, 0.0278f, 0.02f), V3(0.002f, 0.0034f, 0.236f), 0.0008f);
            s.Box(V3(0.0258f, 0.0535f, 0.062f), V3(0.0026f, 0.003f, 0.084f), 0.0009f);
            // left: the frame round the ejection port
            s.Box(V3(-0.0256f, 0.0437f, 0.06f), V3(0.002f, 0.003f, 0.09f), 0.0008f);
            s.Box(V3(-0.0256f, 0.0163f, 0.06f), V3(0.002f, 0.003f, 0.09f), 0.0008f);
            s.Box(V3(-0.0256f, 0.03f, 0.0165f), V3(0.002f, 0.0304f, 0.003f), 0.0008f);
            s.Box(V3(-0.0256f, 0.03f, 0.1035f), V3(0.002f, 0.0304f, 0.003f), 0.0008f);
            // trigger guard
            s.Slab(Band(P(-0.050f, -0.030f, -0.044f, -0.0365f, 0.012f, -0.0365f, 0.0195f, -0.030f, 0.021f, -0.008f), 0.0026f), 0.012f, 0.0007f);
        });
        Emit(g, "pkm dark", pkBlack, s =>
        {
            s.Box(V3(0.0251f, 0.034f, 0.02f), V3(0.0006f, 0.009f, 0.232f), 0);                  // handle slot
            s.Box(V3(-0.0251f, 0.03f, 0.06f), V3(0.0006f, 0.0244f, 0.084f), 0);                 // ejection port
            s.Box(V3(0.0251f, 0.0615f, 0.062f), V3(0.0006f, 0.013f, 0.08f), 0);                 // feed opening
            s.Box(V3(0, 0.0703f, 0.06f), V3(0.018f, 0.002f, 0.08f), 0);                         // feed way
            s.Rev(0, by, 0.7166f, 0.0064f, 0.7169f, 0.0064f);                                   // down the bore
        });
        Emit(g, "pkm tray", pkBare, s =>
        {
            s.Box(V3(0, 0.0685f, 0.07f), V3(0.046f, 0.003f, 0.2f), 0.0006f);
            s.Slab(Band(P(-0.014f, -0.008f, -0.0175f, -0.019f, -0.0155f, -0.031f), 0.005f), 0.006f, 0.0018f, 2);     // trigger
            s.seg = 14; s.Rev(0, 0.016f, 0.5215f, 0.0088f, 0.536f, 0.0088f, 0.538f, 0.0072f, 0.546f, 0.0072f);      // gas regulator
        });
        Node(g, "Eject", new Vector3(-0.034f, 0.03f, 0.06f));     // the PKM throws its cases out to the LEFT
        // charging handle on the right: drawn right back and let go
        var bolt = Node(g, "Bolt", new Vector3(0.027f, 0.034f, 0.045f));
        Emit(bolt, "handle", pkBare, s =>
        {
            s.Box(V3(0.001f, 0, 0), V3(0.016f, 0.007f, 0.011f), 0.0012f);
            s.Box(V3(0.0105f, -0.002f, 0.001f), V3(0.005f, 0.02f, 0.015f), 0.0018f);            // the finger plate
        }, new Vector3(0.007f, 0, 0));

        // ---- top cover (lifts), with the rear sight riveted on it ----
        var cover = Node(g, "Cover", new Vector3(0, 0.07f, 0.2f));
        Emit(cover, "pkm top cover", pkCover, s =>
        {
            s.Slab(P(-0.342f, -0.006f, 0.006f, -0.006f, 0.006f, 0.020f, -0.012f, 0.027f, -0.215f, 0.027f, -0.238f, 0.0195f, -0.342f, 0.0195f), 0.053f, 0.0042f, 3);
            foreach (int sx in S) s.Box(V3(sx * 0.013f, 0.0271f, -0.115f), V3(0.008f, 0.0026f, 0.172f), 0.0012f);       // pressed ribs
            s.Cyl(V3(-0.027f, 0.006f, 0.008f), V3(0.027f, 0.006f, 0.008f), 0.0062f, 0.0008f);                           // hinge
            s.Box(V3(0.0268f, 0.010f, -0.14f), V3(0.004f, 0.015f, 0.08f), 0.0012f);                                     // feed lever housing
            // tangent rear sight: base with two ears, leaf, slider with its knobs, the notch
            s.Box(V3(0, 0.0215f, -0.290f), V3(0.030f, 0.006f, 0.088f), 0.001f);
            foreach (int sx in S) s.Box(V3(sx * 0.0125f, 0.027f, -0.262f), V3(0.004f, 0.010f, 0.03f), 0.001f);
            s.Box(V3(0, 0.0255f, -0.290f), V3(0.013f, 0.004f, 0.07f), 0.0006f);
            s.Box(V3(0, 0.0255f, -0.285f), V3(0.022f, 0.0056f, 0.009f), 0.0008f);
            foreach (int sx in S) s.Cyl(V3(sx * 0.011f, 0.0255f, -0.285f), V3(sx * 0.0165f, 0.0255f, -0.285f), 0.004f, 0.0006f, 10);
            s.Box(V3(0, 0.0215f, -0.318f), V3(0.026f, 0.005f, 0.004f), 0.0004f);
            foreach (int sx in S) s.Box(V3(sx * 0.0075f, 0.028f, -0.318f), V3(0.011f, 0.009f, 0.004f), 0.0004f);
        });
        Emit(cover, "pkm cover latch", pkBare, s => s.Box(V3(0, 0.011f, -0.344f), V3(0.024f, 0.013f, 0.007f), 0.0012f));
        Node(cover, "CoverGrip", new Vector3(0, 0.03f, -0.22f));
        var o0 = Node(g, "Optic0", Vector3.zero);
        Node(o0, "Sight0", new Vector3(0, 0.1f, -0.118f));

        // ---- barrel, gas system, front sight, flash hider, carrying handle ----
        Emit(g, "pkm barrel", pkSteel, s =>
        {
            s.seg = 32;
            s.Rev(0, by, 0.222f, 0.0185f, 0.246f, 0.0185f, 0.246f, 0.0205f, 0.258f, 0.0205f, 0.258f, 0.0165f, 0.2625f, 0.0165f);
            s.Fluted(0, by, 0.262f, 0.354f, 0.0165f, 8, 0.0032f, 0.008f);
            s.Rev(0, by, 0.3535f, 0.0165f, 0.362f, 0.0165f, 0.374f, 0.0128f, 0.49f, 0.0120f, 0.49f, 0.0155f, 0.523f, 0.0155f, 0.523f, 0.0118f,
                0.644f, 0.0109f, 0.644f, 0.0142f, 0.678f, 0.0142f, 0.678f, 0.0106f, 0.700f, 0.0106f, 0.700f, 0.0126f, 0.7165f, 0.0126f);
            s.Rev(0, 0.016f, 0.222f, 0.0122f, 0.300f, 0.0122f, 0.302f, 0.0108f, 0.492f, 0.0108f);                      // gas tube
            s.Box(V3(0, 0.028f, 0.506f), V3(0.027f, 0.046f, 0.031f), 0.0035f);                                         // gas block
            // front sight: the tower, the post, the two curved ears
            s.Slab(P(0.647f, 0.05f, 0.675f, 0.05f, 0.669f, 0.084f, 0.653f, 0.084f), 0.015f, 0.0015f);
            foreach (int sx in S)
                s.SlabZ(0.661f, Band(P(sx * 0.0065f, 0.080f, sx * 0.0115f, 0.087f, sx * 0.013f, 0.095f, sx * 0.0115f, 0.103f, sx * 0.008f, 0.108f), sx * 0.0028f), 0.012f, 0.0006f);
            s.Box(V3(0, 0.092f, 0.661f), V3(0.0024f, 0.018f, 0.0024f), 0.0003f);
            // flash hider: five bars between the collar and a ring
            for (int k = 0; k < 5; k++) s.At(V3(0, by, 0), V3(0, 0, k * 72f)).Box(V3(0, 0.0106f, 0.737f), V3(0.0078f, 0.0042f, 0.046f), 0.0009f);
            s.Home();
            s.Ring(0, by, 0.757f, 0.0127f, 0.775f, 0.0127f, 0.775f, 0.0086f, 0.757f, 0.0086f);
            // the arm and the rod of the carrying handle
            s.BoxAt(V3(-0.016f, 0.070f, 0.252f), V3(0, 0, -35f), V3(0.034f, 0.005f, 0.012f), 0.001f);
            s.Cyl(V3(-0.03f, 0.084f, 0.246f), V3(-0.03f, 0.084f, 0.352f), 0.0032f);
        });
        Emit(g, "pkm carry grip", pkWood, s => { s.seg = 16; s.Rev(-0.03f, 0.084f, 0.262f, 0.0062f, 0.268f, 0.0098f, 0.300f, 0.0104f, 0.338f, 0.0098f, 0.345f, 0.0062f); });
        Node(g, "Muzzle", new Vector3(0, by, 0.785f));

        // ---- bipod: folded back under the gas tube; swung down and spread when he lies behind the gun ----
        var bipod = Node(g, "Bipod", new Vector3(0, 0.002f, 0.5f));
        Emit(bipod, "pkm bipod yoke", pkSteel, s =>
        {
            s.Box(V3(0, -0.001f, -0.008f), V3(0.042f, 0.012f, 0.03f), 0.0025f);
            s.Ring(0, 0.014f, -0.027f, 0.0135f, -0.005f, 0.0135f, -0.005f, 0.0105f, -0.027f, 0.0105f);
        });
        foreach (int sx in S)
        {
            var leg = Node(bipod, sx < 0 ? "LegL" : "LegR", new Vector3(sx * 0.014f, -0.008f, 0));
            Emit(leg, "pkm bipod leg", pkSteel, s =>
            {
                s.Cyl(V3(-0.007f, 0, 0), V3(0.007f, 0, 0), 0.0062f, 0.0008f);
                s.Box(V3(0, 0, -0.152f), V3(0.0105f, 0.0055f, 0.296f), 0.0016f);
                s.Box(V3(0, 0.0032f, -0.15f), V3(0.0036f, 0.0024f, 0.25f), 0.0009f);
                s.BoxAt(V3(0, -0.004f, -0.302f), V3(20f, 0, 0), V3(0.017f, 0.0035f, 0.028f), 0.001f);
            });
        }
        Node(g, "GripL", new Vector3(0, 0.0f, 0.31f));            // the support hand: under the gas tube, in front of the box

        // ---- pistol grip ----
        // the laminated grip of the photographs, the same wood as the stock: swelling for the palm, the grooves cut across
        // its front and back for the fingers and the heel of the hand, the screw through it
        Emit(g, "pkm grip", pkWood, s => s.Slab(Fillet(P(-0.046f, -0.006f, -0.056f, -0.050f, -0.076f, -0.108f, -0.128f, -0.116f, -0.132f, -0.100f, -0.116f, -0.045f, -0.110f, -0.006f), 0.009f), 0.032f, 0.0065f, 3));
        Emit(g, "pkm grip grooves", pkBlack, s =>
        {
            for (int k = 0; k < 6; k++)
            {
                float f = 0.12f + k * 0.14f;                                     // down the grip, following its slant
                var front = Vector2.Lerp(new Vector2(-0.050f, -0.020f), new Vector2(-0.076f, -0.104f), f);
                var back = Vector2.Lerp(new Vector2(-0.112f, -0.020f), new Vector2(-0.128f, -0.100f), f);
                foreach (int sx in S) s.BoxAt(V3(sx * 0.0162f, (front.y + back.y) * 0.5f, (front.x + back.x) * 0.5f), V3(0, 0, 0), V3(0.0008f, 0.0018f, Mathf.Abs(back.x - front.x) * 0.78f), 0.0003f);
            }
            foreach (int sx in S) s.Dome(V3(sx * 0.0166f, -0.060f, -0.094f), V3(sx, 0, 0), 0.0042f, 0.0012f);
        });

        // ---- the laminated skeleton stock of the photographs: the comb runs straight back from the top of the
        //      receiver, falling a little to the heel; the lower bar leaves the receiver just behind the pistol grip
        //      and runs DEAD STRAIGHT down to the toe; between them the big opening - rounded at the front where the
        //      thumb goes through, its top parallel to the comb, its bottom parallel to the bar, square at the back
        //      where the solid butt begins; the steel ferrule at the receiver, the butt plate with its shoulder rest ----
        //      (to the real gun's length: 1.19 m over all, the butt 26 cm behind the receiver; the comb bar a little
        //      deeper than the lower bar; the opening long and low, its front a full round, its back square with a
        //      small radius, leaving a solid butt of about 5 cm; the wood a dark red-brown laminate)
        Emit(g, "pkm stock wood", pkWood, s => s.Slab(
            Fillet(P(-0.150f, 0.064f, -0.150f, -0.012f, -0.168f, -0.031f, -0.388f, -0.107f, -0.400f, -0.104f, -0.400f, 0.044f,
                     -0.391f, 0.051f, -0.290f, 0.056f, -0.200f, 0.062f), 0.008f),
            0.038f, 0.0060f, 3,
            Fillet(P(-0.206f, 0.029f, -0.198f, 0.012f, -0.201f, -0.008f, -0.217f, -0.0225f, -0.346f, -0.0675f, -0.353f, -0.0610f,
                     -0.353f, 0.018f, -0.346f, 0.025f, -0.270f, 0.027f), 0.012f)));
        Emit(g, "stock ferrule", pkSteel, s => s.Box(V3(0, 0.023f, -0.158f), V3(0.0395f, 0.088f, 0.02f), 0.0018f));
        Emit(g, "pkm butt plate", pkSteel, s =>
        {
            s.Slab(Fillet(RectZY(-0.411f, -0.400f, -0.108f, 0.048f), 0.004f, 2), 0.0395f, 0.0018f, 2);
            // the shoulder rest: a curved steel flap hinged at the top of the plate, folded down flat against it
            s.Cyl(V3(-0.015f, 0.051f, -0.4065f), V3(0.015f, 0.051f, -0.4065f), 0.0034f, 0.0008f, 14);
            s.BoxAt(V3(0, 0.030f, -0.4135f), V3(-4f, 0, 0), V3(0.030f, 0.040f, 0.0032f), 0.0012f);
            foreach (float y in new[] { -0.090f, -0.004f }) s.Dome(V3(0, y, -0.4115f), V3(0, 0, -1), 0.0032f, 0.0011f);   // the two screws
            // the sling loop on the left of the butt
            s.Box(V3(-0.0205f, -0.080f, -0.380f), V3(0.004f, 0.010f, 0.016f), 0.0012f);
            s.Cyl(V3(-0.0235f, -0.080f, -0.390f), V3(-0.0235f, -0.080f, -0.370f), 0.0028f, 0.0006f, 12);
        });

        // ---- the box of 100 rounds under the receiver, and the belt coming up out of it into the right side of the gun ----
        // the real 100-round box: the rounds lie in it along the gun, so the box is NARROW along the gun (about 9 cm,
        // a cartridge and a little), TALL (about 13 cm) and WIDE across it (about 13 cm): from the side you see its
        // narrow edge. It hangs from its bracket just ahead of the trigger guard, the lid hinged at the back, the latch
        // and the folding carrying handle on the front face; it is turned 15 degrees on its bracket (to the right,
        // the side the belt goes in).
        var mag = Node(g, "Magazine", new Vector3(0, -0.0085f, 0.080f));
        var box = Node(mag, "box turned", Vector3.zero, new Vector3(0, 15f, 0));
        Emit(box, "pkm ammo box tall", pkOlive, s =>
        {
            s.Slab(Fillet(RectZY(-0.044f, 0.044f, -0.142f, -0.012f), 0.0085f, 3), 0.128f, 0.0040f, 3);
            s.Slab(Fillet(RectZY(-0.0465f, 0.0465f, -0.0145f, -0.002f), 0.0045f, 2), 0.132f, 0.0020f, 2);                 // lid
            foreach (int sz in S) s.Box(V3(0, -0.079f, sz * 0.0442f), V3(0.100f, 0.098f, 0.0026f), 0.0016f);              // the pressed panel on the broad faces
            foreach (int sz in S) s.Box(V3(0, -0.079f, sz * 0.0452f), V3(0.080f, 0.078f, 0.0016f), 0.0010f);              // and its inner step
            foreach (int sx in S) s.Box(V3(sx * 0.0642f, -0.078f, 0), V3(0.0026f, 0.100f, 0.060f), 0.0014f);              // the narrow side faces, pressed too
            foreach (int sz in S) s.Box(V3(0, -0.139f, sz * 0.0438f), V3(0.120f, 0.004f, 0.0022f), 0.001f);               // the rolled seam along the bottom
            s.Cyl(V3(-0.054f, -0.004f, -0.0465f), V3(0.054f, -0.004f, -0.0465f), 0.0042f, 0.0007f, 16);                  // lid hinge
            s.Box(V3(0, -0.058f, 0.0478f), V3(0.064f, 0.0062f, 0.0032f), 0.0012f);                                        // folding handle
            foreach (int sx in S) s.Box(V3(sx * 0.0335f, -0.038f, 0.0478f), V3(0.0045f, 0.044f, 0.0032f), 0.0012f);
            s.Box(V3(0, -0.0055f, 0), V3(0.024f, 0.009f, 0.050f), 0.0018f);                                              // the bracket that slides on under the receiver
        });
        Emit(box, "pkm box latch tall", pkBare, s => s.Box(V3(0, -0.017f, 0.0476f), V3(0.026f, 0.020f, 0.0042f), 0.0012f));
        var belt = Node(g, "Belt", Vector3.zero);
        var run = new List<Vector2>(); var tray = new List<Vector2>();
        for (int i = 0; i < 6; i++) run.Add(new Vector2(0.0335f - Mathf.Max(0, i - 4) * 0.004f, -0.006f + i * 0.0135f));
        for (int i = 0; i < 3; i++) tray.Add(new Vector2(0.02f - i * 0.0135f, 0.0745f));
        var all = new List<Vector2>(run); all.AddRange(tray);
        Emit(belt, "pkm belt brass", pkBrass, s => { s.seg = 10; foreach (var r in all) s.Rev(r.x, r.y, 0.036f, 0.0070f, 0.0376f, 0.0070f, 0.0376f, 0.0060f, 0.076f, 0.0057f, 0.081f, 0.0042f, 0.090f, 0.0042f); });
        Emit(belt, "pkm belt bullets", pkCopper, s => { s.seg = 10; foreach (var r in all) s.Rev(r.x, r.y, 0.0895f, 0.0039f, 0.099f, 0.0037f, 0.107f, 0.0025f, 0.112f, 0.0007f); });
        Emit(belt, "pkm belt links", pkLink, s =>
        {
            s.seg = 10;
            foreach (var r in all) s.Ring(r.x, r.y, 0.050f, 0.0069f, 0.068f, 0.0069f, 0.068f, 0.0059f, 0.050f, 0.0059f);
            for (int i = 0; i + 1 < run.Count; i++) s.Box(V3((run[i].x + run[i + 1].x) * 0.5f + 0.0052f, (run[i].y + run[i + 1].y) * 0.5f, 0.059f), V3(0.003f, 0.012f, 0.012f), 0.0008f);
            for (int i = 0; i + 1 < tray.Count; i++) s.Box(V3((tray[i].x + tray[i + 1].x) * 0.5f, tray[i].y + 0.0052f, 0.059f), V3(0.012f, 0.003f, 0.012f), 0.0008f);
        });

        MgOptics(cover, true);
        PkmSetOptic(g, 0);
        return g;
    }

    /// <summary>The machine gun of the loadout: 0 the PKM, 1 the M249 SAW. Both carry the same named parts in the same places.</summary>
    public static Transform MG(Transform parent, int kind) => kind == 1 ? M249(parent) : PKM(parent);

    // ---- the two optical sights, on a rail on the top cover (the M249's cover has the rail built in) ----
    static void MgOptics(Transform cover, bool withRail)
    {
        int[] S = { -1, 1 };
        void Rail(Sculpt s) { if (withRail) RailOn(s); }
        // holographic: a low body, the square window at the back of it under a hood
        var o1 = Node(cover, "Optic1", Vector3.zero);
        Emit(o1, withRail ? "pkm holo" : "mg holo", pkOptic, s =>
        {
            Rail(s);
            s.Box(V3(0, 0.046f, -0.16f), V3(0.044f, 0.02f, 0.1f), 0.003f);
            s.Cyl(V3(-0.0235f, 0.046f, -0.106f), V3(0.0235f, 0.046f, -0.106f), 0.0098f, 0.0012f, 16);                 // battery cap
            s.SlabZ(-0.183f, P(-0.0227f, 0.055f, -0.0227f, 0.090f, -0.0185f, 0.096f, 0.0185f, 0.096f, 0.0227f, 0.090f, 0.0227f, 0.055f,
                0.0197f, 0.055f, 0.0197f, 0.089f, 0.017f, 0.093f, -0.017f, 0.093f, -0.0197f, 0.089f, -0.0197f, 0.055f), 0.038f, 0.0011f);
            s.Cyl(V3(0.022f, 0.044f, -0.16f), V3(0.0295f, 0.044f, -0.16f), 0.007f, 0.001f, 12);                        // clamp knob
        });
        Part(o1, cube, holoGlass, new Vector3(0, 0.0745f, -0.172f), new Vector3(0.0394f, 0.037f, 0.0003f), default, "holo window");
        foreach (int sx in S) Box(o1, rubber, new Vector3(sx * 0.009f, 0.047f, -0.2105f), new Vector3(0.009f, 0.007f, 0.003f), default, "holo button");
        Node(o1, "Sight1", new Vector3(0, 0.0745f, -0.202f));
        // red dot: a tube in a ring mount, turrets on top and at the side
        var o2 = Node(cover, "Optic2", Vector3.zero);
        Emit(o2, withRail ? "pkm reddot" : "mg reddot", pkOptic, s =>
        {
            Rail(s);
            s.Box(V3(0, 0.045f, -0.16f), V3(0.024f, 0.024f, 0.036f), 0.003f);
            s.seg = 32;
            s.Ring(0, 0.0745f, -0.218f, 0.0232f, -0.203f, 0.0232f, -0.203f, 0.0212f, -0.118f, 0.0212f, -0.118f, 0.0236f, -0.102f, 0.0236f, -0.102f, 0.0178f, -0.218f, 0.0178f);
            s.Ring(0, 0.0745f, -0.174f, 0.0236f, -0.146f, 0.0236f, -0.146f, 0.0205f, -0.174f, 0.0205f);
            s.Cyl(V3(0, 0.094f, -0.16f), V3(0, 0.104f, -0.16f), 0.0078f, 0.001f, 16);
            s.Cyl(V3(0.020f, 0.0745f, -0.16f), V3(0.030f, 0.0745f, -0.16f), 0.0078f, 0.001f, 16);
            s.Cyl(V3(0.012f, 0.052f, -0.128f), V3(0.028f, 0.063f, -0.128f), 0.0085f, 0.001f, 16);
        });
        Part(o2, cyl, dotGlass, new Vector3(0, 0.0745f, -0.107f), new Vector3(0.0356f, 0.0002f, 0.0356f), new Vector3(90, 0, 0), "dot lens");
        Node(o2, "Sight2", new Vector3(0, 0.0745f, -0.215f));
    }

    // a length of Picatinny rail: the bar and its fourteen lugs
    static void RailOn(Sculpt s)
    {
        s.Box(V3(0, 0.0285f, -0.16f), V3(0.0156f, 0.006f, 0.152f), 0.0008f);
        for (int i = 0; i < 14; i++) s.Box(V3(0, 0.0338f, -0.2276f + i * 0.0104f), V3(0.0212f, 0.0052f, 0.0054f), 0.0013f);
    }

    // ---------- M249 SAW light machine gun ----------
    // 5.56 x 45, belt-fed from the LEFT out of the 100-round soft pouch that hangs under the receiver. From the owner's
    // photographs: shorter than the PKM and steel all over - a pressed-steel receiver, the feed cover with a rail
    // along it and the aperture rear sight at its back, a short heavy barrel under a perforated heat shield, a
    // ribbed polymer handguard round the gas cylinder for the forward hand, the front sight on the gas block, tubular
    // bipod legs folded back under the handguard, a solid polymer stock, a birdcage flash hider.
    // It carries the same named parts as the PKM, in the same places, so it is handled, fired and loaded the same way.
    public static Transform M249(Transform parent)
    {
        InitPkm();
        var g = Node(parent, "M249", Vector3.zero);
        const float by = 0.045f;
        int[] S = { -1, 1 };

        // ---- receiver ----
        Emit(g, "saw receiver", pkSaw, s =>
        {
            s.Slab(Fillet(P(-0.146f, -0.012f, 0.200f, -0.012f, 0.222f, 0.004f, 0.222f, 0.066f, -0.146f, 0.066f), 0.004f, 2), 0.052f, 0.0028f, 3);
            s.Box(V3(0, 0.030f, -0.150f), V3(0.048f, 0.074f, 0.012f), 0.002f);                   // back plate
            s.Box(V3(0, 0.034f, 0.232f), V3(0.056f, 0.070f, 0.024f), 0.004f);                    // barrel socket
            foreach (int sx in S)
            {
                s.Box(V3(sx * 0.0266f, 0.012f, -0.03f), V3(0.0018f, 0.030f, 0.19f), 0.0008f);    // trigger housing plate
                s.Box(V3(sx * 0.0266f, 0.030f, 0.188f), V3(0.0018f, 0.060f, 0.05f), 0.0008f);    // trunnion plate
                var dir = V3(sx, 0, 0);
                foreach (float z in new[] { -0.125f, -0.065f, -0.005f, 0.055f, 0.115f }) s.Dome(V3(sx * 0.026f, 0.059f, z), dir, 0.0026f, 0.0011f);
                foreach (float z in new[] { -0.105f, 0.045f }) s.Dome(V3(sx * 0.0275f, 0.004f, z), dir, 0.0034f, 0.0012f);
                foreach (float y in new[] { 0.008f, 0.052f }) foreach (float z in new[] { 0.172f, 0.204f }) s.Dome(V3(sx * 0.0275f, y, z), dir, 0.0028f, 0.0012f);
            }
            s.Box(V3(-0.0266f, 0.0445f, 0.0f), V3(0.0018f, 0.011f, 0.25f), 0.0008f);             // left: the pressed rail of the receiver
            // right: the two rails of the cocking-handle slot, the frame of the ejection port low down
            s.Box(V3(0.0266f, 0.0402f, 0.02f), V3(0.002f, 0.0034f, 0.236f), 0.0008f);
            s.Box(V3(0.0266f, 0.0278f, 0.02f), V3(0.002f, 0.0034f, 0.236f), 0.0008f);
            // left: the magazine well, slanting down under the feed tray
            s.BoxAt(V3(-0.031f, 0.014f, 0.075f), V3(0, 0, -32f), V3(0.020f, 0.040f, 0.072f), 0.0025f);
            // trigger guard
            s.Slab(Band(P(-0.050f, -0.032f, -0.044f, -0.0385f, 0.012f, -0.0385f, 0.0195f, -0.032f, 0.021f, -0.010f), 0.0026f), 0.012f, 0.0007f);
        });
        Emit(g, "saw dark", pkBlack, s =>
        {
            s.Box(V3(0.0261f, 0.034f, 0.02f), V3(0.0006f, 0.009f, 0.232f), 0);                   // handle slot
            s.Box(V3(0.0263f, 0.004f, 0.06f), V3(0.0006f, 0.016f, 0.056f), 0);                   // ejection port
            s.Box(V3(-0.0261f, 0.0585f, 0.062f), V3(0.0006f, 0.012f, 0.07f), 0);                 // feed opening
            s.Box(V3(0, 0.0673f, 0.06f), V3(0.018f, 0.002f, 0.08f), 0);                          // feed way
            s.Rev(0, by, 0.6282f, 0.0048f, 0.6285f, 0.0048f);                                    // down the bore
            // the holes of the heat shield and of the handguard
            foreach (float a in new[] { 52f, 90f, 128f }) for (int k = 0; k < 7; k++)
            {
                var n = V3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0); var p = V3(0, by, 0.257f + k * 0.0265f + (a == 90f ? 0.013f : 0)) + n * 0.0246f;
                s.Cyl(p - n * 0.0004f, p + n * 0.0004f, 0.0044f, 0, 12);
            }
            foreach (int sx in S) for (int k = 0; k < 5; k++) { var p = V3(sx * 0.0291f, 0.018f, 0.268f + k * 0.034f); s.Cyl(p - V3(sx, 0, 0) * 0.0004f, p + V3(sx, 0, 0) * 0.0004f, 0.0052f, 0, 12); }
        });
        Emit(g, "saw tray", pkBare, s =>
        {
            s.Box(V3(0, 0.0655f, 0.07f), V3(0.046f, 0.003f, 0.2f), 0.0006f);
            s.Slab(Band(P(-0.014f, -0.010f, -0.0175f, -0.021f, -0.0155f, -0.033f), 0.005f), 0.006f, 0.0018f, 2);      // trigger
        });
        Node(g, "Eject", new Vector3(0.034f, 0.0f, 0.06f));       // cases and links drop out low on the right
        var bolt = Node(g, "Bolt", new Vector3(0.027f, 0.034f, 0.045f));
        // its own mesh (a shared name took the PKM's), but the node keeps the name "handle" the view model looks for
        Emit(bolt, "saw handle", pkPoly, s =>
        {
            s.Box(V3(0.001f, 0, 0), V3(0.016f, 0.007f, 0.011f), 0.0012f);
            s.Box(V3(0.011f, 0, 0.001f), V3(0.007f, 0.018f, 0.024f), 0.003f);                    // the cocking handle's grip
        }, new Vector3(0.007f, 0, 0)).name = "handle";

        // ---- feed cover (lifts): the rail along it, the aperture rear sight at its back ----
        var cover = Node(g, "Cover", new Vector3(0, 0.07f, 0.2f));
        Emit(cover, "saw feed cover", pkSaw, s =>
        {
            s.Slab(P(-0.342f, -0.006f, 0.006f, -0.006f, 0.006f, 0.016f, -0.010f, 0.0245f, -0.245f, 0.0245f, -0.262f, 0.0185f, -0.342f, 0.0185f), 0.054f, 0.0046f, 3);
            RailOn(s);
            s.Cyl(V3(-0.028f, 0.004f, 0.008f), V3(0.028f, 0.004f, 0.008f), 0.0062f, 0.0008f);                           // hinge
            foreach (int sx in S) s.Box(V3(sx * 0.0272f, 0.006f, -0.31f), V3(0.004f, 0.012f, 0.03f), 0.0012f);          // the two latches
            // rear sight: the base, its two guards, the aperture on its stem, the range and windage knobs
            s.Box(V3(0, 0.0205f, -0.300f), V3(0.032f, 0.006f, 0.066f), 0.001f);
            foreach (int sx in S) s.At(V3(sx * 0.0142f, 0, 0)).Slab(P(-0.330f, 0.019f, -0.276f, 0.019f, -0.284f, 0.039f, -0.322f, 0.039f), 0.0036f, 0.0008f, 1);
            s.Home();
            s.Box(V3(0, 0.0228f, -0.318f), V3(0.006f, 0.0064f, 0.004f), 0.0005f);
            s.seg = 20; s.Ring(0, 0.0305f, -0.3205f, 0.0066f, -0.3155f, 0.0066f, -0.3155f, 0.0044f, -0.3205f, 0.0044f);
            foreach (int sx in S) s.Cyl(V3(sx * 0.0165f, 0.0245f, -0.296f), V3(sx * 0.025f, 0.0245f, -0.296f), 0.0062f, 0.0008f, 14);
        });
        Node(cover, "CoverGrip", new Vector3(0, 0.03f, -0.22f));
        var o0 = Node(g, "Optic0", Vector3.zero);
        Node(o0, "Sight0", new Vector3(0, 0.1f, -0.118f));

        // ---- barrel under its heat shield, gas cylinder, front sight on the gas block, flash hider, carrying handle ----
        Emit(g, "saw barrel", pkSaw, s =>
        {
            s.seg = 32;
            s.Rev(0, by, 0.222f, 0.0178f, 0.240f, 0.0178f, 0.240f, 0.0128f, 0.455f, 0.0120f, 0.455f, 0.0148f, 0.487f, 0.0148f, 0.487f, 0.0112f,
                0.612f, 0.0102f, 0.612f, 0.0114f, 0.6282f, 0.0114f);
            s.Rev(0, 0.016f, 0.222f, 0.0116f, 0.470f, 0.0116f, 0.470f, 0.0092f, 0.500f, 0.0092f, 0.502f, 0.0078f);        // gas cylinder and regulator
            s.Box(V3(0, 0.030f, 0.471f), V3(0.026f, 0.044f, 0.030f), 0.004f);                                             // gas block
            // front sight: tower, post, the two curved guards
            s.Slab(P(0.459f, 0.05f, 0.483f, 0.05f, 0.479f, 0.086f, 0.463f, 0.086f), 0.014f, 0.0015f);
            foreach (int sx in S)
                s.SlabZ(0.471f, Band(P(sx * 0.0065f, 0.082f, sx * 0.0115f, 0.089f, sx * 0.013f, 0.097f, sx * 0.0115f, 0.105f, sx * 0.008f, 0.110f), sx * 0.0028f), 0.012f, 0.0006f);
            s.Box(V3(0, 0.093f, 0.471f), V3(0.0024f, 0.016f, 0.0024f), 0.0003f);
            // the heat shield: half a tube of pressed steel over the barrel
            var arc = new List<Vector2>();
            for (int a = 0; a <= 180; a += 12) arc.Add(new Vector2(Mathf.Cos(a * Mathf.Deg2Rad) * 0.0245f, by + Mathf.Sin(a * Mathf.Deg2Rad) * 0.0245f));
            for (int a = 180; a >= 0; a -= 12) arc.Add(new Vector2(Mathf.Cos(a * Mathf.Deg2Rad) * 0.0228f, by + Mathf.Sin(a * Mathf.Deg2Rad) * 0.0228f));
            s.SlabZ(0.337f, arc.ToArray(), 0.196f, 0.0006f);
            // birdcage flash hider: six bars and a ring
            for (int k = 0; k < 6; k++) s.At(V3(0, by, 0), V3(0, 0, k * 60f)).Box(V3(0, 0.0094f, 0.641f), V3(0.0058f, 0.0036f, 0.03f), 0.0008f);
            s.Home();
            s.Ring(0, by, 0.654f, 0.0114f, 0.667f, 0.0114f, 0.667f, 0.0064f, 0.654f, 0.0064f);
            // the arm and the rod of the carrying handle
            s.BoxAt(V3(-0.017f, 0.068f, 0.247f), V3(0, 0, -35f), V3(0.036f, 0.005f, 0.012f), 0.001f);
            s.Cyl(V3(-0.032f, 0.083f, 0.212f), V3(-0.032f, 0.083f, 0.290f), 0.0032f);
        });
        Emit(g, "saw furniture", pkPoly, s =>
        {
            // handguard for the forward hand: ribbed underneath
            s.Slab(Fillet(P(0.236f, -0.014f, 0.425f, -0.014f, 0.436f, 0.000f, 0.436f, 0.034f, 0.236f, 0.034f), 0.006f), 0.058f, 0.0075f, 3);
            for (int k = 0; k < 6; k++) s.Box(V3(0, -0.0142f, 0.262f + k * 0.028f), V3(0.046f, 0.0034f, 0.009f), 0.0014f);
            // pistol grip
            s.Slab(Fillet(P(-0.046f, -0.008f, -0.056f, -0.050f, -0.074f, -0.108f, -0.124f, -0.116f, -0.130f, -0.100f, -0.116f, -0.045f, -0.110f, -0.008f), 0.009f), 0.031f, 0.005f, 3);
            // the grip of the carrying handle
            s.seg = 16; s.Rev(-0.032f, 0.083f, 0.214f, 0.0062f, 0.220f, 0.0098f, 0.252f, 0.0102f, 0.280f, 0.0098f, 0.286f, 0.0062f);
        });
        Node(g, "Muzzle", new Vector3(0, by, 0.677f));

        // ---- bipod: tubular legs folded back under the handguard ----
        var bipod = Node(g, "Bipod", new Vector3(0, -0.012f, 0.47f));
        Emit(bipod, "saw bipod yoke", pkSaw, s => s.Box(V3(0, 0.006f, 0), V3(0.044f, 0.026f, 0.018f), 0.003f));
        foreach (int sx in S)
        {
            var leg = Node(bipod, sx < 0 ? "LegL" : "LegR", new Vector3(sx * 0.017f, -0.009f, 0));
            Emit(leg, "saw bipod leg", pkSaw, s =>
            {
                s.Cyl(V3(-0.006f, 0, 0), V3(0.006f, 0, 0), 0.006f, 0.0008f);
                s.Cyl(V3(0, 0, 0), V3(0, 0, -0.262f), 0.0046f, 0.0008f, 12);
                s.Cyl(V3(0, 0, -0.10f), V3(0, 0, -0.118f), 0.0056f, 0.0006f, 12);                 // the collar of the telescoping part
                s.BoxAt(V3(0, -0.003f, -0.266f), V3(18f, 0, 0), V3(0.016f, 0.004f, 0.022f), 0.0012f);
            });
        }
        Node(g, "GripL", new Vector3(0, -0.02f, 0.31f));          // the support hand: under the handguard

        // ---- the FIXED POLYMER STOCK of the owner's photographs (the standard M249's, not the Para's tubes): the comb
        //      runs dead straight back from the top of the receiver to a small rise at the heel; the lower line leaves
        //      the receiver just behind the pistol grip and slopes steadily DOWN to a deep butt (about 18 cm from heel
        //      to toe); a shallow recess on each flank over the buffer inside it; a steel ferrule where it meets the
        //      receiver; the sling swivel under the toe; the black rubber pad and, folded down on the heel, the
        //      hinged steel shoulder rest ----
        //      (to the real gun: 1.04 m over all, a length of pull of about 37 cm - the butt 23 cm behind the receiver;
        //      the flanks moulded with long ribs over the buffer, the same dark polymer, no painted panel)
        const float sk = 0.8085f;
        Emit(g, "saw stock polymer", pkStock, s =>
        {
            s.Slab(Fillet(Squeeze(P(-0.150f, 0.062f, -0.150f, -0.013f, -0.162f, -0.024f, -0.178f, -0.032f, -0.240f, -0.049f, -0.330f, -0.066f, -0.404f, -0.078f,
                            -0.426f, -0.084f, -0.432f, -0.078f, -0.432f, 0.060f, -0.424f, 0.068f, -0.404f, 0.068f, -0.392f, 0.062f, -0.250f, 0.059f), sk), 0.009f),
                   0.046f, 0.0072f, 3);
            // the moulded panel on each flank: a raised rim round it, and the long ribs across it
            foreach (int sx in S)
                s.At(V3(sx * 0.0215f, 0, 0)).Slab(Fillet(P(-0.200f, 0.040f, -0.200f, -0.030f, -0.270f, -0.049f, -0.345f, -0.063f, -0.345f, 0.040f), 0.010f), 0.0016f, 0.0007f, 2);
            s.Home();
            foreach (int sx in S) foreach (float y in new[] { 0.028f, 0.0155f, 0.003f, -0.0095f, -0.022f })
            {
                float z0 = y < -0.015f ? -0.236f : y < -0.005f ? -0.222f : -0.212f;
                s.Box(V3(sx * 0.0234f, y, (z0 - 0.334f) * 0.5f), V3(0.0022f, 0.0046f, -0.334f - z0), 0.0010f);
            }
            // the comb's edge and the heel: a slight lip where the cheek rests
            s.Box(V3(0, 0.0615f, -0.2713f), V3(0.040f, 0.0030f, 0.137f), 0.0014f);
        });
        Emit(g, "saw stock steel", pkSaw, s =>
        {
            s.Box(V3(0, 0.025f, -0.156f), V3(0.050f, 0.084f, 0.014f), 0.0022f);                                                                   // the ferrule
            s.Box(V3(0, -0.022f, -0.178f), V3(0.016f, 0.008f, 0.026f), 0.0022f);                                                                   // the stock latch
            // the hinged shoulder rest, folded down along the heel: a bent strap on its pin
            s.Cyl(V3(-0.021f, 0.072f, -0.3667f), V3(0.021f, 0.072f, -0.3667f), 0.0042f, 0.0008f, 14);
            s.Box(V3(0, 0.0735f, -0.3764f), V3(0.036f, 0.0030f, 0.022f), 0.0010f);
            s.BoxAt(V3(0, 0.066f, -0.3905f), V3(-18f, 0, 0), V3(0.036f, 0.016f, 0.0030f), 0.0010f);
            // the sling swivel under the toe
            s.Box(V3(0, -0.078f, -0.3495f), V3(0.012f, 0.008f, 0.020f), 0.0020f);
            s.Cyl(V3(-0.010f, -0.088f, -0.3495f), V3(0.010f, -0.088f, -0.3495f), 0.0040f, 0.0008f, 14);
        });
        Emit(g, "saw butt plate", pkPad, s =>
        {
            s.Slab(Fillet(RectZY(-0.392f, -0.378f, -0.086f, 0.068f), 0.008f, 3), 0.050f, 0.0045f, 3);                                               // rubber butt pad
            for (int k = 0; k < 7; k++) s.Box(V3(0, -0.072f + k * 0.0215f, -0.3925f), V3(0.044f, 0.0024f, 0.002f), 0.0007f);                          // its ribs
        });

        // ---- the 100-round soft pouch, and the belt coming up out of it into the LEFT side of the gun ----
        // the soft pouch: like the PKM's box, NARROW along the gun (about 8 cm: a 5.56 round and a little), TALL (about
        // 12.5 cm) and WIDE across it (about 12 cm), hung just ahead of the trigger guard; turned 15 degrees to the left,
        // the side the belt goes in
        var mag = Node(g, "Magazine", new Vector3(0, -0.0085f, 0.078f));
        var pouch = Node(mag, "box turned", Vector3.zero, new Vector3(0, -15f, 0));
        Emit(pouch, "saw pouch tall", pkPouch, s =>
        {
            s.Slab(Fillet(RectZY(-0.040f, 0.040f, -0.140f, -0.014f), 0.012f, 3), 0.120f, 0.0065f, 3);
            s.Slab(Fillet(RectZY(-0.0425f, 0.0425f, -0.052f, -0.008f), 0.008f, 2), 0.124f, 0.0045f, 2);                   // flap
            s.Box(V3(0, -0.084f, 0.0415f), V3(0.026f, 0.068f, 0.003f), 0.0012f);                                           // strap
            foreach (int sz in S) s.Box(V3(0, -0.094f, sz * 0.0405f), V3(0.096f, 0.070f, 0.003f), 0.0016f);               // the stitched panel on each broad face
            foreach (int sx in S) s.Box(V3(sx * 0.0605f, -0.090f, 0), V3(0.003f, 0.074f, 0.056f), 0.0014f);               // and on the narrow sides
        });
        Emit(pouch, "saw pouch top tall", pkPoly, s => { s.Box(V3(0, -0.006f, 0.0f), V3(0.024f, 0.012f, 0.060f), 0.003f); s.Box(V3(0, -0.050f, 0.0425f), V3(0.028f, 0.012f, 0.004f), 0.0015f); });
        var belt = Node(g, "Belt", Vector3.zero);
        var run = new List<Vector2>(); var tray = new List<Vector2>();
        for (int i = 0; i < 6; i++) run.Add(new Vector2(-0.0335f + Mathf.Max(0, i - 4) * 0.004f, -0.006f + i * 0.0118f));
        for (int i = 0; i < 3; i++) tray.Add(new Vector2(-0.02f + i * 0.0118f, 0.0725f));
        var all = new List<Vector2>(run); all.AddRange(tray);
        Emit(belt, "saw belt brass", pkBrass, s => { s.seg = 10; foreach (var r in all) s.Rev(r.x, r.y, 0.045f, 0.0047f, 0.0462f, 0.0047f, 0.0462f, 0.0041f, 0.0472f, 0.0047f, 0.084f, 0.0045f, 0.088f, 0.0032f, 0.094f, 0.0032f); });
        Emit(belt, "saw belt bullets", pkCopper, s => { s.seg = 10; foreach (var r in all) s.Rev(r.x, r.y, 0.0935f, 0.0029f, 0.098f, 0.0027f, 0.1025f, 0.0012f); });
        Emit(belt, "saw belt links", pkLink, s =>
        {
            s.seg = 10;
            foreach (var r in all) s.Ring(r.x, r.y, 0.056f, 0.0055f, 0.070f, 0.0055f, 0.070f, 0.0046f, 0.056f, 0.0046f);
            for (int i = 0; i + 1 < run.Count; i++) s.Box(V3((run[i].x + run[i + 1].x) * 0.5f - 0.0042f, (run[i].y + run[i + 1].y) * 0.5f, 0.063f), V3(0.0026f, 0.0105f, 0.010f), 0.0007f);
            for (int i = 0; i + 1 < tray.Count; i++) s.Box(V3((tray[i].x + tray[i + 1].x) * 0.5f, tray[i].y + 0.0042f, 0.063f), V3(0.0105f, 0.0026f, 0.010f), 0.0007f);
        });
        MgOptics(cover, false);
        PkmSetOptic(g, 0);
        return g;
    }

    /// <summary>A stock's outline drawn at one length, brought to another: every point behind the receiver (z -0.150)
    /// moved toward it by k.</summary>
    static Vector2[] Squeeze(Vector2[] zy, float k) { var r = new Vector2[zy.Length]; for (int i = 0; i < zy.Length; i++) r[i] = new Vector2(-0.150f + (zy[i].x + 0.150f) * k, zy[i].y); return r; }

    /// <summary>Shows one of the three versions (0 iron sights, 1 holographic, 2 red dot); returns the point the eye looks through.</summary>
    public static Transform PkmSetOptic(Transform pkm, int k)
    {
        if (!pkm) return null;
        for (int i = 1; i < 3; i++) { var o = Find(pkm, "Optic" + i); if (o) o.gameObject.SetActive(i == k); }
        return Find(pkm, "Sight" + Mathf.Clamp(k, 0, 2));
    }
}
