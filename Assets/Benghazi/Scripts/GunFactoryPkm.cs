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
    static Material mPkBarrel, holoGlass, dotGlass, mPkSteel, mPkCover, mPkOlive, mPkGrip, mPkWood, mPkBrass, mPkCopper;
    static Material mSawSteel, mSawPouch, mSawPoly;
    static MeshPlan pkSaw, pkPoly, pkPouch, pkStock, pkPad, pkGripWood;
    static MeshPlan pkBarrel, pkSteel, pkCover, pkLatch, pkBare, pkOlive, pkGrip, pkWood, pkBrass, pkCopper, pkLink, pkOptic, pkBlack;

    static void InitPkm()
    {
        Init(); InitPbr();
        if (mPkSteel) return;
        holoGlass = new Material(Rp.Fx) { name = "HoloGlass", color = new Color(0.55f, 0.75f, 0.70f, 0.07f) };
        dotGlass = new Material(Rp.Fx) { name = "DotGlass", color = new Color(0.95f, 0.6f, 0.3f, 0.05f) };
        // the PKM's finish is a black oxide under baked enamel: darker than the AK's parkerising, a soft sheen, grey
        // steel where it is rubbed through
        // a gun that has seen use (the owner's second photograph): the enamel rubbed thin, a dull dark-grey steel showing
        // through where it is handled - darker than plain steel, so the wear never reads as white flakes - and the
        // barrel group a darker brown-black, heat-coloured and dry
        var tPk = Upload(SteelData(512, 0.10f, 41, new Color32(33, 34, 37, 255), 0.66f, 0.40f, 0.45f, 84f), "PkmSteel");
        // the barrel: the receiver's own black oxide (the same texture, its colour between the receiver's and the
        // cover's), only a little drier where the heat has dulled it - a texture of its own read as a second metal
        mPkBarrel = Pbr("PkmBarrel", tPk, new Color(0.95f, 0.95f, 0.97f), 0.92f, 0.32f);
        // the ammunition box: olive paint on stamped steel (the paint is not a metal; the steel under it is)
        var tOlive = Upload(SteelData(512, 0.03f, 42, new Color32(60, 66, 44, 255), 0.04f, 0.26f, 0.5f), "PkmOlive");
        mPkSteel = Pbr("PkmSteel", tPk, Color.white, 1f, 0.35f);
        mPkCover = Pbr("PkmCover", tPk, new Color(0.9f, 0.91f, 0.95f), 1f, 0.3f);
        mPkOlive = Pbr("PkmOlive", tOlive, Color.white, 0.9f, 0.6f);
        mPkGrip = new Material(mPoly) { name = "PkmGrip" }; mPkGrip.SetColor("_BaseColor", new Color(1f, 0.76f, 0.6f));     // dark brown plastic
        // the stock and grip: solid red-brown wood under an oil finish - the grain wandering along it, open pores, a
        // low sheen (it was the lacquered laminate of the AK, its glue lines reading as painted stripes)
        var tPkWood = Upload(WoodData(512, 512, 61, 0, 0.17f, 0.72f), "PkmWood");
        mPkWood = Pbr("PkmWood", tPkWood, new Color(0.60f, 0.34f, 0.23f), 0.8f, 1.5f);      // a dark red walnut (lighter read as orange plastic)
        mPkBrass = Rp.Lit("PkmBrass", new Color(0.80f, 0.62f, 0.31f), 1f, 0.74f);
        mPkCopper = Rp.Lit("PkmCopper", new Color(0.72f, 0.42f, 0.26f), 1f, 0.62f);
        MeshPlan Plan(Material mat, float su, float sv, bool metal) { var p = One(su, sv, 2, metal); p.mats[0] = mat; return p; }
        pkSteel = Plan(mPkSteel, 0.16f, 0.16f, true); pkBarrel = Plan(mPkBarrel, 0.16f, 0.16f, true); pkCover = Plan(mPkCover, 0.16f, 0.16f, true); pkBare = Plan(mBare, 0.10f, 0.10f, false);
        { var mLatch = new Material(mPkCover) { name = "PkmLatch" }; if (mLatch.HasProperty("_Smoothness")) mLatch.SetFloat("_Smoothness", 0.05f); pkLatch = Plan(mLatch, 0.16f, 0.16f, false); }      // (the cover latch, right under the rear sight on the sights: matt and with no worn edges - its two bevels threw white lines at the eye)
        pkOlive = Plan(mPkOlive, 0.20f, 0.20f, false); pkGrip = Plan(mPkGrip, 0.09f, 0.09f, false); pkWood = Plan(mPkWood, 0.30f, 0.11f, false); pkGripWood = One(0.16f, 0.08f, 1, false); pkGripWood.mats[0] = mPkWood;     // the grip: its grain runs down it
        pkBrass = Plan(mPkBrass, 0.1f, 0.1f, false); pkCopper = Plan(mPkCopper, 0.1f, 0.1f, false); pkLink = Plan(mMag, 0.08f, 0.08f, false);
        pkOptic = Plan(mScope, 0.16f, 0.16f, true); pkBlack = Plan(mBore, 0.1f, 0.1f, false);
        // M249: black manganese phosphate - dead flat, a little darker and less glossy than before (it read blue-grey in
        // the sun), no worn patches (any wear read as white flakes); black polymer furniture all of one colour; an olive nylon pouch
        var tSaw = Upload(SteelData(512, -0.4f, 43, new Color32(35, 36, 38, 255), 0.55f, 0.32f, 0.14f), "SawSteel");
        var tPouch = Upload(PolymerData(256, 44, 1.25f, 1.30f, 0.92f), "SawPouch");
        mSawSteel = Pbr("SawSteel", tSaw, Color.white, 0.60f, 0.45f);
        mSawPouch = Pbr("SawPouch", tPouch, Color.white, 0.45f, 1.6f);
        pkSaw = Plan(mSawSteel, 0.16f, 0.16f, true); mSawPoly = new Material(mPoly) { name = "SawPolymer" }; mSawPoly.SetColor("_BaseColor", new Color(0.23f, 0.23f, 0.24f)); pkPoly = Plan(mSawPoly, 0.09f, 0.09f, false); pkPouch = Plan(mSawPouch, 0.05f, 0.05f, false);
        // the stock: dark grey glass-filled polymer with a faint satin, the butt pad a dead-black rubber
        var mSawStock = new Material(mPoly) { name = "SawStock" }; mSawStock.SetColor("_BaseColor", new Color(0.22f, 0.22f, 0.23f)); pkStock = Plan(mSawStock, 0.09f, 0.09f, false);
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
            // (the trunnion block at the front stands deeper than the stamped body behind it - a step down ahead of the ammunition box)
            s.Slab(Fillet(P(-0.146f, -0.003f, -0.139f, -0.010f, 0.176f, -0.010f, 0.186f, -0.019f, 0.222f, -0.019f, 0.222f, 0.069f, -0.146f, 0.069f), 0.0035f, 2), 0.050f, 0.0024f, 2);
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
            s.Box(V3(0.0258f, 0.0535f, 0.092f), V3(0.0026f, 0.003f, 0.084f), 0.0009f);
            // left: the frame round the ejection port
            s.Box(V3(-0.0256f, 0.0437f, 0.09f), V3(0.002f, 0.003f, 0.09f), 0.0008f);
            s.Box(V3(-0.0256f, 0.0163f, 0.09f), V3(0.002f, 0.003f, 0.09f), 0.0008f);
            s.Box(V3(-0.0256f, 0.03f, 0.0465f), V3(0.002f, 0.0304f, 0.003f), 0.0008f);
            s.Box(V3(-0.0256f, 0.03f, 0.1335f), V3(0.002f, 0.0304f, 0.003f), 0.0008f);
            // trigger guard
            s.Slab(Band(P(-0.050f, -0.030f, -0.044f, -0.0365f, 0.012f, -0.0365f, 0.0195f, -0.030f, 0.021f, -0.008f), 0.0026f), 0.012f, 0.0007f);
        });
        Emit(g, "pkm dark", pkBlack, s =>
        {
            s.Box(V3(0.0251f, 0.034f, 0.02f), V3(0.0006f, 0.009f, 0.232f), 0);                  // handle slot
            s.Box(V3(-0.0251f, 0.03f, 0.09f), V3(0.0006f, 0.0244f, 0.084f), 0);                 // ejection port
            s.Box(V3(0.0251f, 0.0615f, 0.092f), V3(0.0006f, 0.013f, 0.08f), 0);                 // feed opening
            s.Box(V3(0, 0.0703f, 0.09f), V3(0.018f, 0.002f, 0.08f), 0);                         // feed way
            s.Rev(0, by, 0.7166f, 0.0064f, 0.7169f, 0.0064f);                                   // down the bore
        });
        Emit(g, "pkm tray", pkBare, s =>
        {
            s.Box(V3(0, 0.0685f, 0.10f), V3(0.046f, 0.003f, 0.2f), 0.0006f);
            s.Slab(Band(P(-0.014f, -0.008f, -0.0175f, -0.019f, -0.0155f, -0.031f), 0.005f), 0.006f, 0.0018f, 2);     // trigger
            s.seg = 14; s.Rev(0, 0.016f, 0.5215f, 0.0088f, 0.536f, 0.0088f, 0.538f, 0.0072f, 0.546f, 0.0072f);      // gas regulator
        });
        Node(g, "Eject", new Vector3(-0.034f, 0.03f, 0.09f));     // the PKM throws its cases out to the LEFT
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
            s.Box(V3(0.0268f, 0.010f, -0.11f), V3(0.004f, 0.015f, 0.08f), 0.0012f);                                     // feed lever housing
            // tangent rear sight: base with two ears, leaf, slider with its knobs, the notch
            s.Box(V3(0, 0.0215f, -0.290f), V3(0.030f, 0.006f, 0.088f), 0.001f);
            foreach (int sx in S) s.Box(V3(sx * 0.0125f, 0.027f, -0.262f), V3(0.004f, 0.010f, 0.03f), 0.001f);
            s.Box(V3(0, 0.0255f, -0.290f), V3(0.013f, 0.004f, 0.07f), 0.0006f);
            s.Box(V3(0, 0.0255f, -0.285f), V3(0.022f, 0.0056f, 0.009f), 0.0008f);
            foreach (int sx in S) s.Cyl(V3(sx * 0.011f, 0.0255f, -0.285f), V3(sx * 0.0165f, 0.0255f, -0.285f), 0.004f, 0.0006f, 10);
            s.Box(V3(0, 0.0215f, -0.318f), V3(0.026f, 0.005f, 0.004f), 0.0004f);
            foreach (int sx in S) s.Box(V3(sx * 0.0085f, 0.028f, -0.318f), V3(0.010f, 0.009f, 0.004f), 0.0004f);      // (the notch 7 mm wide, from 4: on the sights the front post and its ears were shut in behind the two blades - owner, 9 Dec 2026)
        });
        Emit(cover, "pkm cover latch", pkLatch, s => s.Box(V3(0, 0.011f, -0.344f), V3(0.024f, 0.013f, 0.007f), 0.0012f));
        Node(cover, "CoverGrip", new Vector3(0, 0.03f, -0.22f));
        var o0 = Node(g, "Optic0", Vector3.zero);
        Node(o0, "Sight0", new Vector3(0, 0.1f, -0.118f));

        // ---- barrel, gas system, front sight, flash hider, carrying handle ----
        Emit(g, "pkm barrel", pkBarrel, s =>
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
        Node(g, "FrontSight", new Vector3(0, 0.101f, 0.661f));
        Node(g, "Muzzle", new Vector3(0, by, 0.785f));

        // ---- bipod: folded back under the gas tube; swung down and spread when he lies behind the gun ----
        var bipod = Node(g, "Bipod", new Vector3(0, 0.002f, 0.48f));          // (at the gas block, as on the real gun)
        Emit(bipod, "pkm bipod yoke", pkSteel, s =>
        {
            s.Box(V3(0, -0.001f, -0.008f), V3(0.042f, 0.012f, 0.03f), 0.0025f);
            s.Ring(0, 0.014f, -0.027f, 0.0135f, -0.005f, 0.0135f, -0.005f, 0.0105f, -0.027f, 0.0105f);
        });
        foreach (int sx in S)
        {
            // folded back along both sides of the gas tube, below the barrel - where they are seen, and where the
            // support hand takes them (they lay inside the tube's outline, hidden from every side)
            var leg = Node(bipod, sx < 0 ? "LegL" : "LegR", new Vector3(sx * 0.0195f, -0.011f, 0));
            Emit(leg, "pkm bipod leg", pkSteel, s =>
            {
                s.Cyl(V3(-0.007f, 0, 0), V3(0.007f, 0, 0), 0.0062f, 0.0008f);
                // a pressed steel channel: the web and its two flanges
                // (25 cm to the foot, as on the real gun: they were 31 cm, longer than the barrel ahead of the box)
                s.Box(V3(0, 0.0018f, -0.124f), V3(0.0105f, 0.0022f, 0.240f), 0.0008f);
                foreach (int fx in S) s.Box(V3(fx * 0.0045f, -0.0008f, -0.122f), V3(0.0016f, 0.0068f, 0.234f), 0.0006f);
                // the spade foot: a broad plate, a keel under it to bite the ground
                s.BoxAt(V3(0, -0.004f, -0.244f), V3(20f, 0, 0), V3(0.022f, 0.0035f, 0.026f), 0.001f);
                s.BoxAt(V3(0, -0.009f, -0.242f), V3(20f, 0, 0), V3(0.0025f, 0.008f, 0.021f), 0.0006f);
            });
        }
        Node(g, "GripL", new Vector3(0, 0.0f, 0.31f));            // the support hand: under the gas tube, in front of the box

        // ---- pistol grip ----
        // the laminated grip of the photographs, the same wood as the stock: swelling for the palm, the grooves cut across
        // its front and back for the fingers and the heel of the hand, the screw through it
        // (15 mm longer than it was, down its slant: room for the little finger of a gloved hand, as on the real grip)
        // (the grooves are cut INTO the wood: a core a little thinner than the grip, and on each side a raised panel of the
        //  same wood with the grooves cut through it - their floors are the core, so they are wood all the way down,
        //  rounded over at their lips, not black strips laid on it; a smooth band left round the screw)
        Emit(g, "pkm grip", pkGripWood, s =>
        {
            s.Slab(Fillet(P(-0.046f, -0.006f, -0.055f, -0.048f, -0.074f, -0.1175f, -0.124f, -0.1245f, -0.129f, -0.1105f, -0.112f, -0.045f, -0.108f, -0.006f), 0.009f), 0.027f, 0.0065f, 3);
            var panel = Fillet(P(-0.0505f, -0.012f, -0.0585f, -0.048f, -0.0770f, -0.1110f, -0.1215f, -0.1175f, -0.1250f, -0.1080f, -0.1085f, -0.045f, -0.1045f, -0.012f), 0.006f);
            var cuts = new System.Collections.Generic.List<Vector2[]>();
            foreach (float f in new[] { 0.08f, 0.19f, 0.30f, 0.50f, 0.61f, 0.72f, 0.83f })        // down the grip, following its slant
            {
                var front = Vector2.Lerp(new Vector2(-0.050f, -0.020f), new Vector2(-0.073f, -0.113f), f);
                var back = Vector2.Lerp(new Vector2(-0.110f, -0.020f), new Vector2(-0.126f, -0.109f), f);
                Vector2 A = Vector2.Lerp(front, back, 0.15f), B = Vector2.Lerp(front, back, 0.85f), d = (B - A).normalized, n = new Vector2(-d.y, d.x) * 0.001f;
                cuts.Add(Fillet(new[] { A - n, B - n, B + n, A + n }, 0.0009f, 2));
            }
            foreach (int sx in S) s.At(V3(sx * 0.01375f, 0, 0)).Slab(panel, 0.0045f, 0.0015f, 2, cuts.ToArray());
            s.Home();
        });
        Emit(g, "pkm grip screw", pkSteel, s => { foreach (int sx in S) s.Dome(V3(sx * 0.0158f, -0.056f, -0.090f), V3(sx, 0, 0), 0.0040f, 0.0010f); });

        // ---- the laminated skeleton stock of the photographs: the comb runs straight back from the top of the
        //      receiver, falling a little to the heel; the lower bar leaves the receiver just behind the pistol grip
        //      and runs DEAD STRAIGHT down to the toe; between them the big opening - rounded at the front where the
        //      thumb goes through, its top parallel to the comb, its bottom parallel to the bar, square at the back
        //      where the solid butt begins; the steel ferrule at the receiver, the butt plate with its shoulder rest ----
        //      (to the real gun's length: 1.19 m over all, the butt 26 cm behind the receiver; the comb bar a little
        //      deeper than the lower bar; the opening long and low, its front a full round, its back square with a
        //      small radius, leaving a solid butt of about 5 cm; the wood a dark red-brown laminate)
        Emit(g, "pkm stock wood", pkWood, s => s.Slab(
            // (measured off the owner's photographs: the comb straight back at the height of the middle of the receiver,
            //  parallel to the bore; the bottom sweeping down from just behind the grip in a long concave curve to a butt
            //  11 cm deep - it was a 16 cm wedge with the comb at the top of the receiver)
            Fillet(P(-0.150f, 0.044f, -0.150f, -0.006f, -0.159f, -0.009f, -0.189f, -0.020f, -0.226f, -0.038f, -0.262f, -0.054f, -0.291f, -0.059f,
                     -0.347f, -0.065f, -0.394f, -0.069f, -0.400f, -0.064f, -0.400f, 0.036f, -0.394f, 0.042f, -0.300f, 0.043f, -0.220f, 0.044f), 0.008f),
            0.038f, 0.0060f, 3,
            // the opening of the real stock: long and high - the comb bar over it 22-24 mm deep and parallel to the comb,
            // the lower bar 24 mm parallel to the lower edge, its front a full round just behind the ferrule, its back
            // square 5 cm before the butt (it was shorter and lower, the comb bar 3 cm deep: a block with a hole in it)
            // (the opening of the photographs: a long slot rounded at both ends, set back toward the butt, the bars over
            //  and under it about 2 and 4 cm deep)
            Fillet(P(-0.2446f, 0.002f, -0.2500f, 0.016f, -0.2585f, 0.023f, -0.3526f, 0.025f, -0.3620f, 0.018f, -0.3664f, 0.003f, -0.3620f, -0.012f,
                     -0.3527f, -0.0205f, -0.2640f, -0.019f, -0.2500f, -0.012f), 0.010f)));
        Emit(g, "stock ferrule", pkSteel, s => s.Box(V3(0, 0.020f, -0.158f), V3(0.0395f, 0.056f, 0.02f), 0.0018f));
        Emit(g, "pkm butt plate", pkSteel, s =>
        {
            s.Slab(Fillet(RectZY(-0.411f, -0.400f, -0.072f, 0.046f), 0.004f, 2), 0.0395f, 0.0018f, 2);
            // the shoulder rest: a curved steel flap hinged at the top of the plate, folded down flat against it
            s.Cyl(V3(-0.015f, 0.049f, -0.4065f), V3(0.015f, 0.049f, -0.4065f), 0.0034f, 0.0008f, 14);
            s.BoxAt(V3(0, 0.028f, -0.4135f), V3(-4f, 0, 0), V3(0.030f, 0.038f, 0.0032f), 0.0012f);
            foreach (float y in new[] { -0.057f, -0.002f }) s.Dome(V3(0, y, -0.4115f), V3(0, 0, -1), 0.0032f, 0.0011f);   // the two screws
            // the sling loop on the left of the butt
            s.Box(V3(-0.0205f, -0.050f, -0.380f), V3(0.004f, 0.010f, 0.016f), 0.0012f);
            s.Cyl(V3(-0.0235f, -0.050f, -0.390f), V3(-0.0235f, -0.050f, -0.370f), 0.0028f, 0.0006f, 12);
        });

        // ---- the box of 100 rounds under the receiver, and the belt coming up out of it into the right side of the gun ----
        // the real 100-round box: the rounds lie in it along the gun, so the box is NARROW along the gun (about 9 cm,
        // a cartridge and a little), TALL (about 13 cm) and WIDE across it (about 13 cm): from the side you see its
        // narrow edge. It hangs from its bracket just ahead of the trigger guard, the lid hinged at the back, the latch
        // and the folding carrying handle on the front face; it is turned 15 degrees on its bracket (to the right,
        // the side the belt goes in).
        var mag = Node(g, "Magazine", new Vector3(0, -0.0085f, 0.110f));
        var box = Node(mag, "box turned", Vector3.zero, new Vector3(0, 15f, 0));
        Emit(box, "pkm ammo box tall", pkOlive, s =>
        {
            s.Slab(Fillet(RectZY(-0.044f, 0.044f, -0.142f, -0.012f), 0.0085f, 3), 0.128f, 0.0040f, 3);
            s.Slab(Fillet(RectZY(-0.0465f, 0.0465f, -0.0145f, -0.002f), 0.0045f, 2), 0.132f, 0.0020f, 2);                 // lid
            // the stiffening ribs pressed across the faces (the steel box of the second photograph): three on the broad
            // faces below the handle, three on the narrow sides
            foreach (int sz in S) foreach (float y in new[] { -0.080f, -0.100f, -0.120f }) s.Box(V3(0, y, sz * 0.0455f), V3(0.106f, 0.0062f, 0.0044f), 0.0014f);
            foreach (int sx in S) foreach (float y in new[] { -0.050f, -0.078f, -0.106f }) s.Box(V3(sx * 0.0655f, y, 0), V3(0.0044f, 0.0062f, 0.068f), 0.0014f);
            foreach (int sz in S) s.Box(V3(0, -0.139f, sz * 0.0438f), V3(0.120f, 0.004f, 0.0022f), 0.001f);               // the rolled seam along the bottom
            s.Cyl(V3(-0.054f, -0.004f, -0.0465f), V3(0.054f, -0.004f, -0.0465f), 0.0042f, 0.0007f, 16);                  // lid hinge
            s.Box(V3(0, -0.058f, 0.0478f), V3(0.064f, 0.0062f, 0.0032f), 0.0012f);                                        // folding handle
            foreach (int sx in S) s.Box(V3(sx * 0.0335f, -0.038f, 0.0478f), V3(0.0045f, 0.044f, 0.0032f), 0.0012f);
            s.Box(V3(0, -0.0055f, 0), V3(0.024f, 0.009f, 0.050f), 0.0018f);                                              // the bracket that slides on under the receiver
        });
        Emit(box, "pkm box latch tall", pkBare, s => s.Box(V3(0, -0.017f, 0.0476f), V3(0.026f, 0.020f, 0.0042f), 0.0012f));
        var belt = Node(g, "Belt", new Vector3(0, 0, 0.03f));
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
    public static Transform MG(Transform parent, int kind) { var t = kind == 1 ? M249(parent) : PKM(parent); SetSkin(t, MgSkin, MgCamoFull); return t; }      // the player's (and the armoury's): in his finish

    // ---- the two optical sights, on a rail on the top cover (the M249's cover has the rail built in) ----
    // (Round 4, 10 Dec 2026, the owner: "the mounts oversized and tall - low, close to the rail". Every optic's axis
    //  OpticDrop lower over its rail: the holographic sight's and the red dot's 38.5 mm -> 28.5 mm, a lower-third
    //  co-witness height as the real ones sit; the 4x on a lower base. Their eye points come down with them)
    public const float OpticDrop = 0.010f;
    static void MgOptics(Transform cover, bool withRail)
    {
        const float d = OpticDrop;
        int[] S = { -1, 1 };
        void Rail(Sculpt s) { if (withRail) RailOn(s); }
        // holographic: a low body, the square window at the back of it under a hood
        var lift = withRail ? new Vector3(0, RailLift, 0) : Vector3.zero;
        var o1 = Node(cover, "Optic1", lift);
        Emit(o1, withRail ? "pkm holo" : "mg holo", pkOptic, s =>
        {
            Rail(s);
            s.Box(V3(0, 0.046f - d * 0.5f, -0.16f), V3(0.044f, 0.02f - d, 0.1f), 0.003f);
            s.Cyl(V3(-0.0235f, 0.046f - d * 0.5f, -0.106f), V3(0.0235f, 0.046f - d * 0.5f, -0.106f), 0.0098f - d * 0.5f, 0.0012f, 16);                 // battery cap
            // (the hood 2 mm thick, not 3: a thin bezel round the window)
            s.SlabZ(-0.183f, P(-0.0227f, 0.055f - d, -0.0227f, 0.090f - d, -0.0185f, 0.096f - d, 0.0185f, 0.096f - d, 0.0227f, 0.090f - d, 0.0227f, 0.055f - d,
                0.0207f, 0.055f - d, 0.0207f, 0.089f - d, 0.0175f, 0.094f - d, -0.0175f, 0.094f - d, -0.0207f, 0.089f - d, -0.0207f, 0.055f - d), 0.038f, 0.0009f);
            s.Cyl(V3(0.022f, 0.044f - d * 0.5f, -0.16f), V3(0.0295f, 0.044f - d * 0.5f, -0.16f), 0.007f - d * 0.3f, 0.001f, 12);                        // clamp knob
        });
        Part(o1, cube, holoGlass, new Vector3(0, 0.0745f - d, -0.172f), new Vector3(0.0414f, 0.039f, 0.0003f), default, "holo window");
        foreach (int sx in S) Box(o1, rubber, new Vector3(sx * 0.009f, 0.047f - d * 0.5f, -0.2105f), new Vector3(0.009f, 0.007f - d * 0.3f, 0.003f), default, "holo button");
        Node(o1, "Sight1", new Vector3(0, 0.0745f - d, -0.202f));
        // red dot: a tube in a ring mount, turrets on top and at the side
        var o2 = Node(cover, "Optic2", lift);
        Emit(o2, withRail ? "pkm reddot" : "mg reddot", pkOptic, s =>
        {
            Rail(s);
            s.Box(V3(0, 0.045f - d * 0.5f, -0.16f), V3(0.024f, 0.024f - d, 0.036f), 0.003f);
            s.seg = 32;
            // (the tube's bore 39 mm, not 36: its rim at the eye 2 mm, not 5 - a thin bezel on the sights)
            s.Ring(0, 0.0745f - d, -0.218f, 0.0218f, -0.203f, 0.0218f, -0.203f, 0.0212f, -0.118f, 0.0212f, -0.118f, 0.0232f, -0.102f, 0.0232f, -0.102f, 0.0196f, -0.218f, 0.0196f);
            s.Ring(0, 0.0745f - d, -0.174f, 0.0232f, -0.146f, 0.0232f, -0.146f, 0.0205f, -0.174f, 0.0205f);
            s.Cyl(V3(0, 0.094f - d, -0.16f), V3(0, 0.102f - d, -0.16f), 0.0070f, 0.001f, 16);
            s.Cyl(V3(0.020f, 0.0745f - d, -0.16f), V3(0.028f, 0.0745f - d, -0.16f), 0.0070f, 0.001f, 16);
            s.Cyl(V3(0.012f, 0.052f - d * 0.7f, -0.128f), V3(0.026f, 0.060f - d * 0.7f, -0.128f), 0.0075f, 0.001f, 16);
        });
        Part(o2, cyl, dotGlass, new Vector3(0, 0.0745f - d, -0.107f), new Vector3(0.0392f, 0.0002f, 0.0392f), new Vector3(90, 0, 0), "dot lens");
        Node(o2, "Sight2", new Vector3(0, 0.0745f - d, -0.215f));
    }

    // a length of Picatinny rail: the bar and its fourteen lugs, raised RailLift above the PKM's cover on two standoffs
    // that clamp round its sides (drawn in the lifted optic's space: the cover's top is RailLift lower)
    const float RailLift = 0.015f;
    static void RailOn(Sculpt s)
    {
        int[] S = { -1, 1 };
        foreach (float z in new[] { -0.218f, -0.162f })            // (clear of the feed lever housing on the right)
        {
            s.Box(V3(0, 0.0175f, z), V3(0.022f, 0.018f, 0.016f), 0.0016f);                                 // the standoff
            foreach (int sx in S) s.Box(V3(sx * 0.0290f, 0.0040f, z), V3(0.0032f, 0.030f, 0.014f), 0.0010f);         // its clamp plates down the cover's sides
            foreach (int sx in S) s.Box(V3(sx * 0.0200f, 0.0145f, z), V3(0.016f, 0.006f, 0.014f), 0.0010f);          // and the shoulders over its edges
            s.Cyl(V3(-0.033f, -0.006f, z), V3(0.033f, -0.006f, z), 0.0026f, 0.0005f, 10);                         // the cross bolt
        }
        s.Box(V3(0, 0.0285f, -0.16f), V3(0.0156f, 0.006f, 0.152f), 0.0008f);
        for (int i = 0; i < 14; i++) s.Box(V3(0, 0.0338f, -0.2276f + i * 0.0104f), V3(0.0212f, 0.0052f, 0.0054f), 0.0013f);
    }

    // ---------- M249 SAW light machine gun ----------
    // 5.56 x 45, belt-fed from the LEFT out of the 100-round soft pouch that hangs under the receiver. Remade to the
    // owner's reference photograph (the gun in its later fit: a collapsible stock, a rail handguard, a 4x sight):
    //   - pressed-steel receiver; the fire-control group well forward of the stock - the pistol grip about 15 cm ahead
    //     of the receiver's back, the large (gloved-hand) trigger guard, the pouch on the magazine well ahead of it
    //   - the feed cover with a full-length Picatinny rail, the aperture rear sight at its back
    //   - collapsible stock on a buffer tube: a deep body with an open lower frame crossed by two ribs, a cheek line
    //     under the bore line, a ribbed rubber pad (about 17 cm deep), the adjustment lever under its front
    //   - the barrel under a perforated heat shield (about 24 cm), a rail handguard round the gas cylinder - rails under
    //     it and on both sides - the gas block with the front sight and the bipod well forward, a slotted muzzle device
    //   - the carrying handle at its real size, folded down along the left of the heat shield
    // It carries the same named parts as the PKM, in the same places, so it is handled, fired and loaded the same way;
    // its own firing-hand point (GripR) follows the grip forward. Measured from the photograph: the front of the gun
    // (the receiver's back to the muzzle, 0.823 m) gives the scale; the stock adds 0.19 m - about 1.02 m over all.
    const float SawFcg = 0.055f;                 // how far the grip, the trigger guard and the pouch came forward
    public static Transform M249(Transform parent)
    {
        InitPkm();
        var g = Node(parent, "M249", Vector3.zero);
        const float by = 0.045f, f = SawFcg;
        int[] S = { -1, 1 };

        // ---- receiver ----
        Emit(g, "saw receiver", pkSaw, s =>
        {
            s.Slab(Fillet(P(-0.146f, -0.012f, 0.200f, -0.012f, 0.222f, 0.004f, 0.222f, 0.066f, -0.146f, 0.066f), 0.002f, 2), 0.052f, 0.0018f, 3);
            s.Box(V3(0, 0.030f, -0.150f), V3(0.048f, 0.074f, 0.012f), 0.0018f);                  // back plate
            s.Box(V3(0, 0.034f, 0.232f), V3(0.056f, 0.070f, 0.024f), 0.002f);                    // barrel socket
            foreach (int sx in S)
            {
                s.Box(V3(sx * 0.0266f, 0.012f, -0.03f + f), V3(0.0018f, 0.030f, 0.19f), 0.0008f);    // trigger housing plate
                s.Box(V3(sx * 0.0266f, 0.030f, 0.188f), V3(0.0018f, 0.060f, 0.05f), 0.0008f);    // trunnion plate
                var dir = V3(sx, 0, 0);
                foreach (float z in new[] { -0.125f, -0.065f, -0.005f, 0.055f, 0.115f }) s.Dome(V3(sx * 0.026f, 0.059f, z), dir, 0.0026f, 0.0011f);
                foreach (float z in new[] { -0.105f + f, 0.045f + f }) s.Dome(V3(sx * 0.0275f, 0.004f, z), dir, 0.0034f, 0.0012f);
                foreach (float y in new[] { 0.008f, 0.052f }) foreach (float z in new[] { 0.172f, 0.204f }) s.Dome(V3(sx * 0.0275f, y, z), dir, 0.0028f, 0.0012f);
            }
            s.Box(V3(-0.0266f, 0.0445f, 0.0f), V3(0.0018f, 0.011f, 0.25f), 0.0008f);             // left: the pressed rail of the receiver
            s.Box(V3(0.0266f, 0.0402f, 0.02f), V3(0.002f, 0.0034f, 0.236f), 0.0008f);             // right: the rails of the cocking-handle slot
            s.Box(V3(0.0266f, 0.0278f, 0.02f), V3(0.002f, 0.0034f, 0.236f), 0.0008f);
            // left: the magazine well, slanting down under the feed tray (the pouch hangs on it)
            s.BoxAt(V3(-0.031f, 0.014f, 0.075f + f), V3(0, 0, -32f), V3(0.020f, 0.040f, 0.072f), 0.0025f);
            // the trigger guard: large and square, room for a gloved finger, from the grip to the pouch
            s.Slab(Band(P(0.004f, -0.012f, 0.004f, -0.041f, 0.011f, -0.047f, 0.066f, -0.047f, 0.073f, -0.041f, 0.073f, -0.012f), 0.0028f), 0.014f, 0.0008f);
        });
        Emit(g, "saw dark", pkBlack, s =>
        {
            s.Box(V3(0.0261f, 0.034f, 0.02f), V3(0.0006f, 0.009f, 0.232f), 0);                   // handle slot
            s.Box(V3(0.0263f, 0.004f, 0.06f + f * 0.5f), V3(0.0006f, 0.016f, 0.056f), 0);        // ejection port
            s.Box(V3(-0.0261f, 0.0585f, 0.062f), V3(0.0006f, 0.012f, 0.07f), 0);                 // feed opening
            s.Box(V3(0, 0.0673f, 0.06f), V3(0.018f, 0.002f, 0.08f), 0);                          // feed way
            s.Rev(0, by, 0.684f, 0.0050f, 0.6845f, 0.0050f);                                     // down the bore
            // the holes of the heat shield: a row of large ones along the top, smaller ones lower on each side
            // (as in the photographs: long oval slots along the top, a row of round holes lower down each side)
            for (int k = 0; k < 7; k++)
            {
                var n = V3(0, 1, 0); float z0 = 0.286f + k * 0.0325f, z1 = z0 + 0.0150f;
                var a0 = V3(0, by, z0) + n * 0.0246f; var a1 = V3(0, by, z1) + n * 0.0246f;
                s.Cyl(a0 - n * 0.0004f, a0 + n * 0.0004f, 0.0040f, 0, 14);
                s.Cyl(a1 - n * 0.0004f, a1 + n * 0.0004f, 0.0040f, 0, 14);
                s.Box((a0 + a1) * 0.5f, V3(0.0080f, 0.0008f, 0.0150f), 0);
            }
            foreach (float a in new[] { 35f, 145f }) for (int k = 0; k < 8; k++)
            {
                var n = V3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0); var p = V3(0, by, 0.288f + k * 0.0290f) + n * 0.0246f;
                s.Cyl(p - n * 0.0004f, p + n * 0.0004f, 0.0030f, 0, 12);
            }
            // the slots of the muzzle device
            for (int k = 0; k < 4; k++) s.At(V3(0, by, 0), V3(0, 0, 45f + k * 90f)).Box(V3(0, 0.0120f, 0.632f), V3(0.0034f, 0.0006f, 0.058f), 0);
            s.Home();
        });
        Emit(g, "saw tray", pkBare, s =>
        {
            s.Box(V3(0, 0.0655f, 0.07f), V3(0.046f, 0.003f, 0.2f), 0.0006f);
            s.At(V3(0, 0, f)).Slab(Band(P(-0.014f, -0.010f, -0.0175f, -0.021f, -0.0155f, -0.033f), 0.005f), 0.006f, 0.0018f, 2);     // trigger
            s.Home();
        });
        Node(g, "Eject", new Vector3(0.034f, 0.0f, 0.06f + f * 0.5f));     // cases and links drop out low on the right
        var bolt = Node(g, "Bolt", new Vector3(0.027f, 0.034f, 0.045f));
        // its own mesh (a shared name took the PKM's), but the node keeps the name "handle" the view model looks for
        Emit(bolt, "saw handle", pkPoly, s =>
        {
            s.Box(V3(0.001f, 0, 0), V3(0.016f, 0.007f, 0.011f), 0.0012f);
            s.Box(V3(0.011f, 0, 0.001f), V3(0.007f, 0.018f, 0.024f), 0.003f);                    // the cocking handle's grip
        }, new Vector3(0.007f, 0, 0)).name = "handle";

        // ---- feed cover (lifts): the rail the whole length of it, the aperture rear sight at its back ----
        var cover = Node(g, "Cover", new Vector3(0, 0.07f, 0.2f));
        Emit(cover, "saw feed cover", pkSaw, s =>
        {
            s.Slab(P(-0.342f, -0.006f, 0.006f, -0.006f, 0.006f, 0.016f, -0.010f, 0.0245f, -0.245f, 0.0245f, -0.262f, 0.0185f, -0.342f, 0.0185f), 0.054f, 0.0030f, 3);
            // the M1913 rail: its bar and 25 lugs, from just ahead of the rear sight to the front of the cover
            s.Box(V3(0, 0.0285f, -0.140f), V3(0.0156f, 0.006f, 0.262f), 0.0008f);
            for (int i = 0; i < 25; i++) s.Box(V3(0, 0.0338f, -0.264f + i * 0.0100f), V3(0.0212f, 0.0052f, 0.0053f), 0.0010f);
            s.Cyl(V3(-0.028f, 0.004f, 0.008f), V3(0.028f, 0.004f, 0.008f), 0.0062f, 0.0008f);                           // hinge
            foreach (int sx in S) s.Box(V3(sx * 0.0272f, 0.006f, -0.31f), V3(0.004f, 0.012f, 0.03f), 0.0012f);          // the two latches
            foreach (int sx in S)
            {
                // the skirt that laps down over the receiver along each side, and the stamped stiffening rib above it
                s.Box(V3(sx * 0.0277f, -0.0025f, -0.150f), V3(0.0020f, 0.0090f, 0.300f), 0.0007f);
                s.Box(V3(sx * 0.0276f, 0.0120f, -0.125f), V3(0.0016f, 0.0034f, 0.215f), 0.0007f);
                // the hinge ears at the front and the latch tabs at the back
                s.Box(V3(sx * 0.0255f, 0.000f, 0.002f), V3(0.0040f, 0.0120f, 0.016f), 0.0012f);
                s.Box(V3(sx * 0.0285f, 0.002f, -0.326f), V3(0.0030f, 0.0070f, 0.010f), 0.0010f);
            }
            // rear sight: the base, its two guards, the aperture on its stem, the range and windage knobs
            s.Box(V3(0, 0.0205f, -0.300f), V3(0.032f, 0.006f, 0.066f), 0.001f);
            foreach (int sx in S) s.At(V3(sx * 0.0142f, 0, 0)).Slab(P(-0.330f, 0.019f, -0.276f, 0.019f, -0.284f, 0.050f, -0.322f, 0.050f), 0.0036f, 0.0008f, 1);
            s.Home();
            s.Box(V3(0, 0.0283f, -0.318f), V3(0.006f, 0.0174f, 0.004f), 0.0005f);
            s.seg = 20; s.Ring(0, 0.0415f, -0.3205f, 0.0066f, -0.3155f, 0.0066f, -0.3155f, 0.0044f, -0.3205f, 0.0044f);
            foreach (int sx in S) s.Cyl(V3(sx * 0.0165f, 0.0245f, -0.296f), V3(sx * 0.025f, 0.0245f, -0.296f), 0.0062f, 0.0008f, 14);
        });
        Node(cover, "CoverGrip", new Vector3(0, 0.03f, -0.22f));
        var o0 = Node(g, "Optic0", Vector3.zero);
        Node(o0, "Sight0", new Vector3(0, 0.1115f, -0.118f));

        // ---- barrel under its heat shield, gas cylinder, gas block with the front sight, muzzle device ----
        Emit(g, "saw barrel", pkSaw, s =>
        {
            s.seg = 32;
            s.Rev(0, by, 0.222f, 0.0178f, 0.240f, 0.0178f, 0.240f, 0.0128f, 0.520f, 0.0120f, 0.520f, 0.0148f, 0.552f, 0.0148f, 0.552f, 0.0112f,
                0.586f, 0.0106f, 0.586f, 0.0114f);
            s.Rev(0, 0.016f, 0.222f, 0.0116f, 0.535f, 0.0116f, 0.535f, 0.0092f, 0.565f, 0.0092f, 0.567f, 0.0078f);        // gas cylinder and regulator
            s.Box(V3(0, 0.030f, 0.536f), V3(0.026f, 0.044f, 0.030f), 0.003f);                                             // gas block
            // front sight: tower, post, the two curved guards
            s.Slab(P(0.524f, 0.05f, 0.548f, 0.05f, 0.544f, 0.097f, 0.528f, 0.097f), 0.014f, 0.0015f);      // (the front sight 11 mm taller, with the rear: the eye line ran 6 mm under the top of the rail on the feed cover, which hid the post - 9 Dec 2026)
            foreach (int sx in S)
                s.SlabZ(0.536f, Band(P(sx * 0.0065f, 0.093f, sx * 0.0115f, 0.100f, sx * 0.013f, 0.108f, sx * 0.0115f, 0.116f, sx * 0.008f, 0.121f), sx * 0.0028f), 0.012f, 0.0006f);
            s.Box(V3(0, 0.1035f, 0.536f), V3(0.0024f, 0.016f, 0.0024f), 0.0003f);
            // the heat shield: half a tube of pressed steel over the barrel, from the handle's collar to the gas block
            // (it stopped 7 cm short of the gas block, leaving a long bare barrel the real gun does not show)
            var arc = new List<Vector2>();
            for (int a = 0; a <= 180; a += 12) arc.Add(new Vector2(Mathf.Cos(a * Mathf.Deg2Rad) * 0.0245f, by + Mathf.Sin(a * Mathf.Deg2Rad) * 0.0245f));
            for (int a = 180; a >= 0; a -= 12) arc.Add(new Vector2(Mathf.Cos(a * Mathf.Deg2Rad) * 0.0228f, by + Mathf.Sin(a * Mathf.Deg2Rad) * 0.0228f));
            s.SlabZ(0.3925f, arc.ToArray(), 0.245f, 0.0006f);
            // the muzzle device: a slotted cylinder, 10 cm, its end crowned
            s.Rev(0, by, 0.586f, 0.0112f, 0.590f, 0.0118f, 0.676f, 0.0118f, 0.684f, 0.0108f, 0.684f, 0.0050f);
        });
        Emit(g, "saw furniture", pkPoly, s =>
        {
            // pistol grip: long, finger grooves down its front, a flared heel; ribbed across its sides
            // (the grooves gentle and the edge round small: a deep groove under a wide round edge folds the face in on itself)
            s.Slab(Fillet(P(0.009f, -0.008f, 0.004f, -0.030f, 0.001f, -0.045f, -0.008f, -0.062f, -0.015f, -0.080f,
                            -0.019f, -0.100f, -0.021f, -0.122f, -0.026f, -0.130f, -0.068f, -0.131f, -0.077f, -0.122f, -0.075f, -0.108f, -0.061f, -0.045f, -0.056f, -0.008f), 0.003f), 0.028f, 0.0035f, 2);
            foreach (int sx in S) for (int k = 0; k < 7; k++)
            {
                float y = -0.032f - k * 0.0135f, zc = -0.023f + (y + 0.008f) * 0.24f;
                s.Box(V3(sx * 0.0134f, y, zc), V3(0.0014f, 0.0022f, 0.036f - k * 0.0012f), 0.0006f);      // (flush with the sides: the fingers lie on them)
            }
        });
        // ---- the carrying handle, RAISED as in the photographs: a collar clamped round the barrel just ahead of the
        //      receiver, the arm rising from it, the ribbed grip (11.7 cm) running back over the front of the feed cover.
        //      It is turned 40 degrees to the left about the bore, as the real one swings: the line of the iron sights
        //      and the optics on the cover stays clear, and the cover still lifts past it ----
        var carry = Node(g, "CarryHandle", new Vector3(0, by, 0), new Vector3(0, 0, 40f));
        Emit(carry, "saw carry handle", pkSaw, s =>
        {
            s.seg = 24;
            s.Ring(0, 0, 0.243f, 0.0195f, 0.263f, 0.0195f, 0.263f, 0.0126f, 0.243f, 0.0126f);                            // the collar
            s.Box(V3(0, 0.0225f, 0.253f), V3(0.014f, 0.010f, 0.020f), 0.0015f);                                         // its hinge lug
            s.Cyl(V3(-0.009f, 0.0225f, 0.253f), V3(0.009f, 0.0225f, 0.253f), 0.0040f, 0.0006f, 12);                     // the hinge pin
            s.BoxAt(V3(0, 0.0510f, 0.2575f), V3(9.5f, 0, 0), V3(0.0095f, 0.056f, 0.0110f), 0.0018f);                    // the arm
            s.Box(V3(0, 0.0805f, 0.2620f), V3(0.0120f, 0.0130f, 0.0160f), 0.0025f);                                     // the elbow
            s.At(V3(0, 0.0840f, 0.2620f), V3(6f, 0, 0)).Rev(0, 0, -0.118f, 0.0040f, -0.004f, 0.0040f);                 // the rod through the grip
            s.Home();
        });
        Emit(carry, "saw carry grip", pkPoly, s =>
        {
            s.seg = 16;
            s.At(V3(0, 0.0840f, 0.2620f), V3(6f, 0, 0)).Rev(0, 0, -0.116f, 0.0060f, -0.110f, 0.0104f, -0.096f, 0.0104f, -0.092f, 0.0097f, -0.086f, 0.0104f,
                -0.072f, 0.0104f, -0.068f, 0.0097f, -0.062f, 0.0104f, -0.048f, 0.0104f, -0.044f, 0.0097f, -0.038f, 0.0104f, -0.016f, 0.0104f, -0.010f, 0.0060f);
            s.Home();
        });

        // ---- the rail handguard round the gas cylinder: Picatinny rails under it and on both sides ----
        Emit(g, "saw rail handguard", pkOptic, s =>          // (hard-anodised aluminium, not the phosphated steel of the receiver)

        {
            s.Slab(Fillet(P(0.236f, -0.008f, 0.436f, -0.008f, 0.436f, 0.031f, 0.236f, 0.031f), 0.004f), 0.048f, 0.003f, 2);
            foreach (float z in new[] { 0.240f, 0.432f }) s.Box(V3(0, 0.0110f, z), V3(0.054f, 0.042f, 0.008f), 0.002f);        // the end rings
            s.Box(V3(0, -0.0105f, 0.336f), V3(0.0156f, 0.005f, 0.184f), 0.0008f);
            for (int k = 0; k < 18; k++) s.Box(V3(0, -0.0155f, 0.2515f + k * 0.0100f), V3(0.0212f, 0.0060f, 0.0053f), 0.0010f);
            foreach (int sx in S)
            {
                s.Box(V3(sx * 0.0255f, 0.0115f, 0.336f), V3(0.005f, 0.0156f, 0.184f), 0.0008f);
                for (int k = 0; k < 18; k++) s.Box(V3(sx * 0.0305f, 0.0115f, 0.2515f + k * 0.0100f), V3(0.0060f, 0.0212f, 0.0053f), 0.0010f);
            }
        });
        Node(g, "FrontSight", new Vector3(0, 0.1115f, 0.536f));
        Node(g, "Muzzle", new Vector3(0, by, 0.688f));

        // ---- bipod at the gas block: tubular legs folded back along the sides of the handguard ----
        var bipod = Node(g, "Bipod", new Vector3(0, -0.012f, 0.53f));
        Emit(bipod, "saw bipod yoke", pkSaw, s => { s.Box(V3(0, 0.020f, 0), V3(0.044f, 0.056f, 0.018f), 0.003f); s.Box(V3(0, 0.044f, 0), V3(0.084f, 0.012f, 0.014f), 0.002f); });
        foreach (int sx in S)
        {
            var leg = Node(bipod, sx < 0 ? "LegL" : "LegR", new Vector3(sx * 0.040f, 0.044f, 0));        // (folded high, beside the top of the handguard: the palm under it and the fingers up its sides are clear)
            Emit(leg, "saw bipod leg", pkSaw, s =>
            {
                s.Cyl(V3(-0.006f, 0, 0), V3(0.006f, 0, 0), 0.006f, 0.0008f);
                // the outer tube, the collar and its spring catch, the thinner inner leg with its notches, the foot
                s.Cyl(V3(0, 0, 0), V3(0, 0, -0.140f), 0.0048f, 0.0008f, 12);
                s.Cyl(V3(0, 0, -0.128f), V3(0, 0, -0.146f), 0.0060f, 0.0006f, 12);
                s.Box(V3(0, 0.0058f, -0.137f), V3(0.0040f, 0.0030f, 0.012f), 0.0008f);
                s.Cyl(V3(0, 0, -0.140f), V3(0, 0, -0.250f), 0.0037f, 0.0006f, 10);
                for (int k = 0; k < 6; k++) s.Cyl(V3(0, 0, -0.156f - k * 0.015f), V3(0, 0, -0.159f - k * 0.015f), 0.0040f, 0.0003f, 10);
                s.Cyl(V3(0, 0, -0.248f), V3(0, 0, -0.256f), 0.0050f, 0.0008f, 12);
                s.BoxAt(V3(0, -0.003f, -0.262f), V3(18f, 0, 0), V3(0.016f, 0.0045f, 0.020f), 0.0018f);
            });
        }
        Node(g, "GripL", new Vector3(0, -0.024f, 0.31f));         // the support hand: under the handguard's bottom rail
        Node(g, "GripR", new Vector3(0, -0.05f, -0.09f + f));     // the firing hand: on the pistol grip, forward with it

        // ---- the COLLAPSIBLE STOCK: buffer tube and castle nut, the deep body sliding on it - its comb under the bore
        //      line, an open frame in its lower part crossed by two ribs - the sling loop on top at the heel and the
        //      adjustment lever under the front, the ribbed rubber pad ----
        Emit(g, "saw stock steel", pkSaw, s =>
        {
            s.Box(V3(0, 0.036f, -0.155f), V3(0.044f, 0.058f, 0.010f), 0.0018f);                  // the end plate
            s.seg = 24;
            s.Rev(0, 0.036f, -0.160f, 0.0185f, -0.172f, 0.0185f, -0.172f, 0.0150f, -0.300f, 0.0150f, -0.300f, 0.0120f);     // castle nut, buffer tube
            for (int k = 0; k < 6; k++) s.At(V3(0, 0.036f, 0), V3(0, 0, k * 60f)).Box(V3(0, 0.0185f, -0.166f), V3(0.004f, 0.0014f, 0.012f), 0.0003f);
            s.Home();
            // the sling loop at the heel
            s.Cyl(V3(-0.006f, 0.063f, -0.302f), V3(0.006f, 0.063f, -0.302f), 0.0035f, 0.0006f, 12);
        });
        Emit(g, "saw stock polymer", pkStock, s =>
        {
            // (the photographs show no hole through it: the lower part is a panel moulded with an X, its four pockets
            //  sunk 6 mm into the sides. A core a little thinner, and on each side a skin with the pockets cut through it)
            s.Slab(Fillet(StockOutline(), 0.007f), 0.040f, 0.0060f, 3);
            var hole = StockHole(); var c = V2Cross(hole[0], hole[2], hole[1], hole[3]);
            var pockets = new Vector2[4][];
            for (int i = 0; i < 4; i++) pockets[i] = Fillet(Shrink(new[] { hole[i], hole[(i + 1) % 4], c }, 0.0035f), 0.0025f, 2);
            foreach (int sx in S) s.At(V3(sx * 0.0205f, 0, 0)).Slab(Fillet(Shrink(StockOutline(), 0.0012f), 0.006f), 0.007f, 0.0020f, 2, pockets);
            s.Home();
            // the cheek line along the top and the adjustment lever under the front
            s.Box(V3(0, 0.0605f, -0.250f), V3(0.044f, 0.0030f, 0.120f), 0.0012f);
            s.Box(V3(0, -0.018f, -0.200f), V3(0.012f, 0.008f, 0.026f), 0.0022f);
            s.Cyl(V3(-0.006f, 0.063f, -0.296f), V3(-0.006f, 0.063f, -0.308f), 0.0050f, 0.0010f, 12);
            s.Cyl(V3(0.006f, 0.063f, -0.296f), V3(0.006f, 0.063f, -0.308f), 0.0050f, 0.0010f, 12);
        });
        Emit(g, "saw butt plate", pkPad, s =>
        {
            s.Slab(Fillet(RectZY(-0.334f, -0.318f, -0.134f, 0.058f), 0.008f, 3), 0.052f, 0.0045f, 3);                                                 // rubber pad
            for (int k = 0; k < 9; k++) s.Box(V3(0, -0.122f + k * 0.0215f, -0.3345f), V3(0.046f, 0.0024f, 0.002f), 0.0007f);                          // its ribs
        });

        // ---- the 100-round soft pouch, and the belt coming up out of it into the LEFT side of the gun ----
        // the soft pouch: NARROW along the gun (about 8 cm), TALL (about 14.7 cm, as in the photograph) and WIDE across
        // it (about 12 cm), on the magazine well just ahead of the trigger guard; soft corners; turned 15 degrees to
        // the left, the side the belt goes in
        var mag = Node(g, "Magazine", new Vector3(0, -0.0085f, 0.078f + f + 0.007f));
        var pouch = Node(mag, "box turned", Vector3.zero, new Vector3(0, -15f, 0));
        Emit(pouch, "saw pouch tall", pkPouch, s =>
        {
            s.Slab(Fillet(RectZY(-0.040f, 0.040f, -0.161f, -0.014f), 0.016f, 3), 0.120f, 0.0085f, 3);
            s.Slab(Fillet(RectZY(-0.0425f, 0.0425f, -0.054f, -0.008f), 0.008f, 2), 0.124f, 0.0045f, 2);                   // flap
            s.Box(V3(0, -0.094f, 0.0415f), V3(0.026f, 0.082f, 0.003f), 0.0012f);                                           // strap
            foreach (int sz in S) s.Box(V3(0, -0.106f, sz * 0.0405f), V3(0.096f, 0.082f, 0.003f), 0.0016f);               // the stitched panel on each broad face
            foreach (int sx in S) s.Box(V3(sx * 0.0605f, -0.102f, 0), V3(0.003f, 0.086f, 0.056f), 0.0014f);               // and on the narrow sides
        });
        Emit(pouch, "saw pouch zip", pkBlack, s => { foreach (int sx in S) s.Box(V3(sx * 0.0622f, -0.098f, 0), V3(0.0012f, 0.090f, 0.0055f), 0.0004f); });
        Emit(pouch, "saw pouch zip pull", pkBare, s => { foreach (int sx in S) s.Box(V3(sx * 0.0630f, -0.050f, 0), V3(0.0015f, 0.012f, 0.0050f), 0.0005f); });
        Emit(pouch, "saw pouch top tall", pkPoly, s => { s.Box(V3(0, -0.006f, 0.0f), V3(0.024f, 0.012f, 0.060f), 0.003f); s.Box(V3(0, -0.050f, 0.0425f), V3(0.028f, 0.012f, 0.004f), 0.0015f); });
        var belt = Node(g, "Belt", new Vector3(0, 0, f + 0.007f));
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
        AcogOn(cover);
        PkmSetOptic(g, 0);
        return g;
    }

    // the stock's side outline (z, y): the comb straight and under the bore line, the front edge down from the buffer
    // tube, the lower line sloping down to a deep toe, the heel square to the pad
    static Vector2[] StockOutline() => P(-0.178f, 0.058f, -0.178f, -0.004f, -0.192f, -0.030f, -0.204f, -0.060f, -0.318f, -0.128f,
                                         -0.318f, 0.056f, -0.312f, 0.060f, -0.190f, 0.060f);
    // the moulded panel in its lower part (its corners well inside the outline): the X runs corner to corner
    static Vector2[] StockHole() => P(-0.214f, -0.026f, -0.300f, -0.010f, -0.300f, -0.100f, -0.222f, -0.052f);

    /// <summary>Where the line a0-a1 crosses the line b0-b1.</summary>
    static Vector2 V2Cross(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1)
    {
        Vector2 da = a1 - a0, db = b1 - b0; float den = da.x * db.y - da.y * db.x;
        if (Mathf.Abs(den) < 1e-9f) return (a0 + b0) * 0.5f;
        float t = ((b0.x - a0.x) * db.y - (b0.y - a0.y) * db.x) / den; return a0 + da * t;
    }
    /// <summary>A simple polygon with every edge moved in by d (each corner where its two moved edges cross).</summary>
    static Vector2[] Shrink(Vector2[] p, float d)
    {
        int n = p.Length; float area = 0; for (int i = 0; i < n; i++) { var a = p[i]; var b = p[(i + 1) % n]; area += a.x * b.y - b.x * a.y; }
        float sg = area > 0 ? 1 : -1; var r = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 a = p[(i + n - 1) % n], b = p[i], c = p[(i + 1) % n];
            Vector2 e0 = (b - a).normalized, e1 = (c - b).normalized, n0 = new Vector2(-e0.y, e0.x) * sg * d, n1 = new Vector2(-e1.y, e1.x) * sg * d;
            r[i] = V2Cross(a + n0, b + n0, b + n1, c + n1);
        }
        return r;
    }

    // ---- the 4x combat sight (a generic prismatic 4x32 - no maker's name or mark): a short body that flares to its
    //      objective, the eyepiece behind, the elevation and windage caps, the fibre-optic strip along the top, on a
    //      low mount clamped to the rail by two thumb nuts on the left ----
    static void AcogOn(Transform cover)
    {
        const float ay = 0.0745f - OpticDrop;
        int[] S = { -1, 1 };
        var o3 = Node(cover, "Optic3", Vector3.zero);
        Emit(o3, "mg 4x sight", pkOptic, s =>
        {
            s.Box(V3(0, 0.0415f, -0.162f), V3(0.026f, 0.012f, 0.060f), 0.0018f);                                       // the mount (Round 4: its upper block cut to what joins it to the body)
            s.Box(V3(0, (0.046f + ay - 0.012f) * 0.5f, -0.162f), V3(0.020f, Mathf.Max(0.004f, ay - 0.012f - 0.046f), 0.050f), 0.0015f);
            foreach (float z in new[] { -0.180f, -0.146f }) s.Cyl(V3(-0.020f, 0.040f, z), V3(-0.030f, 0.040f, z), 0.0070f, 0.0010f, 14);   // thumb nuts
            s.seg = 32;
            s.Rev(0, ay, -0.236f, 0.0110f, -0.232f, 0.0160f, -0.212f, 0.0160f, -0.206f, 0.0132f, -0.130f, 0.0132f, -0.112f, 0.0192f, -0.094f, 0.0200f, -0.090f, 0.0186f, -0.090f, 0.0150f);
            s.Box(V3(0, ay + 0.0140f, -0.168f), V3(0.020f, 0.008f, 0.066f), 0.0025f);                                   // the housing's top
            s.Box(V3(0, ay + 0.0190f, -0.170f), V3(0.010f, 0.0030f, 0.050f), 0.0010f);                                  // the fibre-optic strip
            s.Cyl(V3(0, ay + 0.0180f, -0.150f), V3(0, ay + 0.0260f, -0.150f), 0.0072f, 0.0010f, 16);                    // elevation cap
            s.Cyl(V3(0.0130f, ay, -0.150f), V3(0.0210f, ay, -0.150f), 0.0072f, 0.0010f, 16);                            // windage cap
            foreach (int sx in S) s.Box(V3(sx * 0.0115f, ay - 0.010f, -0.168f), V3(0.004f, 0.020f, 0.060f), 0.0015f);  // the flanks down to the mount
        });
        Part(o3, cyl, dotGlass, new Vector3(0, ay, -0.0915f), new Vector3(0.033f, 0.0002f, 0.033f), new Vector3(90, 0, 0), "4x lens");
        Part(o3, cyl, dotGlass, new Vector3(0, ay, -0.2345f), new Vector3(0.020f, 0.0002f, 0.020f), new Vector3(90, 0, 0), "4x eyepiece");
        Node(o3, "Sight3", new Vector3(0, ay, -0.262f));
    }

    /// <summary>The G36's open sights on the top of its carrying handle (flat at y 0.152 from z -0.02 to 0.30), all on the
    /// eye line of its prefab's "Sight" (y 0.171): at the back the round rear sight - a thin ring, a ghost ring the eye
    /// looks through, not a peep that closes the picture; on a short rail an open reflex sight, a thin frame and no tube,
    /// its dot drawn by the weapon at infinity; at the front the G36's post inside its round hood, its tip on the dot.
    /// Nothing in front of the eye thicker than 2 mm.</summary>
    static void G36Sights(Transform rifle)
    {
        InitPkm();
        const float ey = 0.171f, top = 0.152f;
        int[] S = { -1, 1 };
        Vector2[] Circle(float cx, float cy, float r, int n = 28) { var p = new Vector2[n]; for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2 / n; p[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r); } return p; }
        var g = Node(rifle, "g36 sights", Vector3.zero);
        // (the rear sight on its own: the view puts it aside while aiming - see ViewModel)
        Emit(g, "g36 rear sight", pkSaw, s =>
        {
            // the rear sight: its base on the handle, a stem, the ring (inside 17 mm across, the rim 1.3 mm)
            s.Box(V3(0, top + 0.0025f, 0.004f), V3(0.016f, 0.005f, 0.012f), 0.0012f);
            s.Box(V3(0, top + 0.0060f, 0.004f), V3(0.0060f, 0.0080f, 0.0030f), 0.0008f);
            s.SlabZ(0.004f, Circle(0, ey, 0.0098f), 0.0030f, 0.0006f, 2, Circle(0, ey, 0.0085f));
        });
        Emit(g, "g36 front sight", pkSaw, s =>
        {
            // the front sight: its base, the post (its tip on the eye line), the hood round it on two legs
            s.Box(V3(0, top + 0.0025f, 0.270f), V3(0.014f, 0.005f, 0.010f), 0.0012f);
            s.Box(V3(0, (top + ey - 0.0002f) * 0.5f, 0.270f), V3(0.0018f, ey - 0.0002f - top, 0.0020f), 0.0004f);
            s.SlabZ(0.270f, Circle(0, ey - 0.001f, 0.0090f), 0.0030f, 0.0005f, 2, Circle(0, ey - 0.001f, 0.0078f));
            foreach (int sx in S) s.Box(V3(sx * 0.0058f, top + 0.0055f, 0.270f), V3(0.0022f, 0.0060f, 0.0030f), 0.0005f);
        });
        Node(g, "FrontSight", new Vector3(0, ey - 0.0002f, 0.270f));
        Emit(g, "g36 reflex sight", pkOptic, s =>
        {
            // a short rail on the handle, the low clamp, the emitter at the back, the open window at the front
            s.Box(V3(0, top + 0.0015f, 0.095f), V3(0.0156f, 0.0030f, 0.050f), 0.0006f);
            for (int k = 0; k < 5; k++) s.Box(V3(0, top + 0.0035f, 0.075f + k * 0.010f), V3(0.0212f, 0.0030f, 0.0053f), 0.0008f);
            s.Box(V3(0, top + 0.0075f, 0.095f), V3(0.026f, 0.005f, 0.044f), 0.0015f);
            s.Box(V3(0, top + 0.0120f, 0.080f), V3(0.008f, 0.005f, 0.012f), 0.0015f);
            s.SlabZ(0.112f, Fillet(RectZY(-0.0138f, 0.0138f, top + 0.0085f, ey + 0.0103f), 0.004f), 0.0035f, 0.0008f, 2,
                    Fillet(RectZY(-0.0120f, 0.0120f, ey - 0.0085f, ey + 0.0085f), 0.0028f));
        });
    }

    /// <summary>A stock's outline drawn at one length, brought to another: every point behind the receiver (z -0.150)
    /// moved toward it by k.</summary>
    static Vector2[] Squeeze(Vector2[] zy, float k) { var r = new Vector2[zy.Length]; for (int i = 0; i < zy.Length; i++) r[i] = new Vector2(-0.150f + (zy[i].x + 0.150f) * k, zy[i].y); return r; }

    /// <summary>Shows one of the versions (0 iron sights, 1 holographic, 2 red dot, 3 the M249's 4x sight); returns the point the eye looks through.</summary>
    public static Transform PkmSetOptic(Transform pkm, int k)
    {
        if (!pkm) return null;
        k = Mathf.Clamp(k, 0, 3); if (k == 3 && !Find(pkm, "Optic3")) k = 0;          // the 4x sight is the M249's alone
        for (int i = 1; i < 4; i++) { var o = Find(pkm, "Optic" + i); if (o) o.gameObject.SetActive(i == k); }
        return Find(pkm, "Sight" + k);
    }
}
