using System.Collections.Generic;
using UnityEngine;

// ---------- General-Purpose Machine Gun Optics, Sights & Entry Points ----------
// The old procedural PKM & M249 geometry has been completely deleted and replaced by the 5 real Meshy GPMGs
// in GunFactoryGpmg.cs (0 PKM, 1 M249 SAW, 2 HK MG5, 3 M240B, 4 PKP Pecheneg).
// This file retains:
//   - Shared PBR materials & optic builders (MgOptics: Holo + Red Dot; AcogOn: 4x Prismatic; G36Sights)
//   - Backward-compatible entry points PKM(), M249(), MG(parent, kind) -> GunFactory.GPMG()
//   - PkmSetOptic(mg, k): supports ALL 4 optics (0 Iron, 1 Holo, 2 Red Dot, 3 4x Prismatic) on ALL 5 GPMGs!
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
        var tPk = Upload(SteelData(512, 0.10f, 41, new Color32(33, 34, 37, 255), 0.66f, 0.40f, 0.45f, 84f), "PkmSteel");
        mPkBarrel = Pbr("PkmBarrel", tPk, new Color(0.95f, 0.95f, 0.97f), 1f, 0.32f);
        var tOlive = Upload(SteelData(512, 0.03f, 42, new Color32(60, 66, 44, 255), 0.04f, 0.26f, 0.5f), "PkmOlive");
        mPkSteel = Pbr("PkmSteel", tPk, Color.white, 1f, 0.35f);
        mPkCover = Pbr("PkmCover", tPk, new Color(0.9f, 0.91f, 0.95f), 1f, 0.3f);
        mPkOlive = Pbr("PkmOlive", tOlive, Color.white, 0.9f, 0.6f);
        mPkGrip = new Material(mPoly) { name = "PkmGrip" }; mPkGrip.SetColor("_BaseColor", new Color(1f, 0.76f, 0.6f));
        var tPkWood = Upload(WoodData(512, 512, 61, 0, 0.17f, 0.72f), "PkmWood");
        mPkWood = Pbr("PkmWood", tPkWood, new Color(0.60f, 0.34f, 0.23f), 0.8f, 1.5f);
        mPkBrass = Rp.Lit("PkmBrass", new Color(0.62f, 0.47f, 0.22f), 0.68f, 0.42f);
        mPkCopper = Rp.Lit("PkmCopper", new Color(0.58f, 0.34f, 0.21f), 0.68f, 0.40f);
        MeshPlan Plan(Material mat, float su, float sv, bool metal) { var p = One(su, sv, 2, metal); p.mats[0] = mat; return p; }
        pkSteel = Plan(mPkSteel, 0.16f, 0.16f, true); pkBarrel = Plan(mPkBarrel, 0.16f, 0.16f, true); pkCover = Plan(mPkCover, 0.16f, 0.16f, true); pkBare = Plan(mBare, 0.10f, 0.10f, false);
        { var mLatch = new Material(mPkCover) { name = "PkmLatch" }; if (mLatch.HasProperty("_Smoothness")) mLatch.SetFloat("_Smoothness", 0.05f); pkLatch = Plan(mLatch, 0.16f, 0.16f, false); }
        pkOlive = Plan(mPkOlive, 0.20f, 0.20f, false); pkGrip = Plan(mPkGrip, 0.09f, 0.09f, false); pkWood = Plan(mPkWood, 0.30f, 0.11f, false); pkGripWood = One(0.16f, 0.08f, 1, false); pkGripWood.mats[0] = mPkWood;
        pkBrass = Plan(mPkBrass, 0.1f, 0.1f, false); pkCopper = Plan(mPkCopper, 0.1f, 0.1f, false); pkLink = Plan(mMag, 0.08f, 0.08f, false);
        pkOptic = Plan(mScope, 0.16f, 0.16f, true); pkBlack = Plan(mBore, 0.1f, 0.1f, false);
        var tSaw = Upload(SteelData(512, -0.4f, 43, new Color32(35, 36, 38, 255), 0.55f, 0.32f, 0.14f), "SawSteel");
        var tPouch = Upload(PolymerData(256, 44, 1.25f, 1.30f, 0.92f), "SawPouch");
        mSawSteel = Pbr("SawSteel", tSaw, Color.white, 1f, 0.45f);
        mSawPouch = Pbr("SawPouch", tPouch, Color.white, 0.45f, 1.6f);
        pkSaw = Plan(mSawSteel, 0.16f, 0.16f, true); mSawPoly = new Material(mPoly) { name = "SawPolymer" }; mSawPoly.SetColor("_BaseColor", new Color(0.23f, 0.23f, 0.24f)); pkPoly = Plan(mSawPoly, 0.09f, 0.09f, false); pkPouch = Plan(mSawPouch, 0.05f, 0.05f, false);
        var mSawStock = new Material(mPoly) { name = "SawStock" }; mSawStock.SetColor("_BaseColor", new Color(0.22f, 0.22f, 0.23f)); pkStock = Plan(mSawStock, 0.09f, 0.09f, false);
        var mSawPad = new Material(mPoly) { name = "SawPad" }; mSawPad.SetColor("_BaseColor", new Color(0.12f, 0.12f, 0.125f)); if (mSawPad.HasProperty("_Smoothness")) mSawPad.SetFloat("_Smoothness", 0.12f); pkPad = Plan(mSawPad, 0.09f, 0.09f, false);
    }

    static Vector3 V3(float x, float y, float z) => new Vector3(x, y, z);

    public static Transform PKM(Transform parent) => GPMG(parent, 0);
    public static Transform M249(Transform parent) => GPMG(parent, 1);

    /// <summary>The machine gun of the loadout: 0 PKM, 1 M249 SAW, 2 HK MG5, 3 M240B, 4 PKP Pecheneg.</summary>
    public static Transform MG(Transform parent, int kind) { var t = GPMG(parent, kind); SetSkin(t, MgSkin, MgCamoFull); return t; }

    // ---- optical sights (Holo + Red Dot) mounted on any Picatinny rail ----
    public const float OpticDrop = 0.010f;
    static void MgOptics(Transform cover, bool withRail)
    {
        const float d = OpticDrop;
        int[] S = { -1, 1 };
        void Rail(Sculpt s) { if (withRail) RailOn(s); }
        var lift = withRail ? new Vector3(0, RailLift, 0) : Vector3.zero;
        var o1 = Node(cover, "Optic1", lift);
        Emit(o1, withRail ? "pkm holo" : "mg holo", pkOptic, s =>
        {
            Rail(s);
            s.Box(V3(0, 0.046f - d * 0.5f, -0.16f), V3(0.044f, 0.02f - d, 0.1f), 0.003f);
            s.Cyl(V3(-0.0235f, 0.046f - d * 0.5f, -0.106f), V3(0.0235f, 0.046f - d * 0.5f, -0.106f), 0.0098f - d * 0.5f, 0.0012f, 16);
            s.SlabZ(-0.183f, P(-0.0227f, 0.055f - d, -0.0227f, 0.090f - d, -0.0185f, 0.096f - d, 0.0185f, 0.096f - d, 0.0227f, 0.090f - d, 0.0227f, 0.055f - d,
                0.0207f, 0.055f - d, 0.0207f, 0.089f - d, 0.0175f, 0.094f - d, -0.0175f, 0.094f - d, -0.0207f, 0.089f - d, -0.0207f, 0.055f - d), 0.038f, 0.0009f);
            s.Cyl(V3(0.022f, 0.044f - d * 0.5f, -0.16f), V3(0.0295f, 0.044f - d * 0.5f, -0.16f), 0.007f - d * 0.3f, 0.001f, 12);
        });
        Part(o1, cube, holoGlass, new Vector3(0, 0.0745f - d, -0.172f), new Vector3(0.0414f, 0.039f, 0.0003f), default, "holo window");
        foreach (int sx in S) Box(o1, rubber, new Vector3(sx * 0.009f, 0.047f - d * 0.5f, -0.2105f), new Vector3(0.009f, 0.007f - d * 0.3f, 0.003f), default, "holo button");
        Node(o1, "Sight1", new Vector3(0, 0.0745f - d, -0.202f));
        var o2 = Node(cover, "Optic2", lift);
        Emit(o2, withRail ? "pkm reddot" : "mg reddot", pkOptic, s =>
        {
            Rail(s);
            s.Box(V3(0, 0.045f - d * 0.5f, -0.16f), V3(0.024f, 0.024f - d, 0.036f), 0.003f);
            s.seg = 32;
            s.Ring(0, 0.0745f - d, -0.218f, 0.0218f, -0.203f, 0.0218f, -0.203f, 0.0212f, -0.118f, 0.0212f, -0.118f, 0.0232f, -0.102f, 0.0232f, -0.102f, 0.0196f, -0.218f, 0.0196f);
            s.Ring(0, 0.0745f - d, -0.174f, 0.0232f, -0.146f, 0.0232f, -0.146f, 0.0205f, -0.174f, 0.0205f);
            s.Cyl(V3(0, 0.094f - d, -0.16f), V3(0, 0.102f - d, -0.16f), 0.0070f, 0.001f, 16);
            s.Cyl(V3(0.020f, 0.0745f - d, -0.16f), V3(0.028f, 0.0745f - d, -0.16f), 0.0070f, 0.001f, 16);
            s.Cyl(V3(0.012f, 0.052f - d * 0.7f, -0.128f), V3(0.026f, 0.060f - d * 0.7f, -0.128f), 0.0075f, 0.001f, 16);
        });
        Part(o2, cyl, dotGlass, new Vector3(0, 0.0745f - d, -0.107f), new Vector3(0.0392f, 0.0002f, 0.0392f), new Vector3(90, 0, 0), "dot lens");
        Node(o2, "Sight2", new Vector3(0, 0.0745f - d, -0.215f));
    }

    const float RailLift = 0.015f;
    static void RailOn(Sculpt s)
    {
        int[] S = { -1, 1 };
        foreach (float z in new[] { -0.218f, -0.162f })
        {
            s.Box(V3(0, 0.0175f, z), V3(0.022f, 0.018f, 0.016f), 0.0016f);
            foreach (int sx in S) s.Box(V3(sx * 0.0290f, 0.0040f, z), V3(0.0032f, 0.030f, 0.014f), 0.0010f);
            foreach (int sx in S) s.Box(V3(sx * 0.0200f, 0.0145f, z), V3(0.016f, 0.006f, 0.014f), 0.0010f);
            s.Cyl(V3(-0.033f, -0.006f, z), V3(0.033f, -0.006f, z), 0.0026f, 0.0005f, 10);
        }
        s.Box(V3(0, 0.0285f, -0.16f), V3(0.0156f, 0.006f, 0.152f), 0.0008f);
        for (int i = 0; i < 14; i++) s.Box(V3(0, 0.0338f, -0.2276f + i * 0.0104f), V3(0.0212f, 0.0052f, 0.0054f), 0.0013f);
    }

    // ---- 4x prismatic combat sight ----
    static void AcogOn(Transform cover)
    {
        const float ay = 0.0745f - OpticDrop;
        int[] S = { -1, 1 };
        var o3 = Node(cover, "Optic3", Vector3.zero);
        Emit(o3, "mg 4x sight", pkOptic, s =>
        {
            s.Box(V3(0, 0.0415f, -0.162f), V3(0.026f, 0.012f, 0.060f), 0.0018f);
            s.Box(V3(0, (0.046f + ay - 0.012f) * 0.5f, -0.162f), V3(0.020f, Mathf.Max(0.004f, ay - 0.012f - 0.046f), 0.050f), 0.0015f);
            foreach (float z in new[] { -0.180f, -0.146f }) s.Cyl(V3(-0.020f, 0.040f, z), V3(-0.030f, 0.040f, z), 0.0070f, 0.0010f, 14);
            s.seg = 32;
            s.Rev(0, ay, -0.236f, 0.0110f, -0.232f, 0.0160f, -0.212f, 0.0160f, -0.206f, 0.0132f, -0.130f, 0.0132f, -0.112f, 0.0192f, -0.094f, 0.0200f, -0.090f, 0.0186f, -0.090f, 0.0150f);
            s.Box(V3(0, ay + 0.0140f, -0.168f), V3(0.020f, 0.008f, 0.066f), 0.0025f);
            s.Box(V3(0, ay + 0.0190f, -0.170f), V3(0.010f, 0.0030f, 0.050f), 0.0010f);
            s.Cyl(V3(0, ay + 0.0180f, -0.150f), V3(0, ay + 0.0260f, -0.150f), 0.0072f, 0.0010f, 16);
            s.Cyl(V3(0.0130f, ay, -0.150f), V3(0.0210f, ay, -0.150f), 0.0072f, 0.0010f, 16);
            foreach (int sx in S) s.Box(V3(sx * 0.0115f, ay - 0.010f, -0.168f), V3(0.004f, 0.020f, 0.060f), 0.0015f);
        });
        Part(o3, cyl, dotGlass, new Vector3(0, ay, -0.0915f), new Vector3(0.033f, 0.0002f, 0.033f), new Vector3(90, 0, 0), "4x lens");
        Part(o3, cyl, dotGlass, new Vector3(0, ay, -0.2345f), new Vector3(0.020f, 0.0002f, 0.020f), new Vector3(90, 0, 0), "4x eyepiece");
        Node(o3, "Sight3", new Vector3(0, ay, -0.262f));
    }

    static void G36Sights(Transform rifle)
    {
        InitPkm();
        const float ey = 0.171f, top = 0.152f;
        int[] S = { -1, 1 };
        Vector2[] Circle(float cx, float cy, float r, int n = 28) { var p = new Vector2[n]; for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2 / n; p[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r); } return p; }
        var g = Node(rifle, "g36 sights", Vector3.zero);
        Emit(g, "g36 rear sight", pkSaw, s =>
        {
            s.Box(V3(0, top + 0.0025f, 0.004f), V3(0.016f, 0.005f, 0.012f), 0.0012f);
            s.Box(V3(0, top + 0.0060f, 0.004f), V3(0.0060f, 0.0080f, 0.0030f), 0.0008f);
            s.SlabZ(0.004f, Circle(0, ey, 0.0098f), 0.0030f, 0.0006f, 2, Circle(0, ey, 0.0085f));
        });
        Emit(g, "g36 front sight", pkSaw, s =>
        {
            s.Box(V3(0, top + 0.0025f, 0.270f), V3(0.014f, 0.005f, 0.010f), 0.0012f);
            s.Box(V3(0, (top + ey - 0.0002f) * 0.5f, 0.270f), V3(0.0018f, ey - 0.0002f - top, 0.0020f), 0.0004f);
            s.SlabZ(0.270f, Circle(0, ey - 0.001f, 0.0090f), 0.0030f, 0.0005f, 2, Circle(0, ey - 0.001f, 0.0078f));
            foreach (int sx in S) s.Box(V3(sx * 0.0058f, top + 0.0055f, 0.270f), V3(0.0022f, 0.0060f, 0.0030f), 0.0005f);
        });
        Node(g, "FrontSight", new Vector3(0, ey - 0.0002f, 0.270f));
        Emit(g, "g36 reflex sight", pkOptic, s =>
        {
            s.Box(V3(0, top + 0.0015f, 0.095f), V3(0.0156f, 0.0030f, 0.050f), 0.0006f);
            for (int k = 0; k < 5; k++) s.Box(V3(0, top + 0.0035f, 0.075f + k * 0.010f), V3(0.0212f, 0.0030f, 0.0053f), 0.0008f);
            s.Box(V3(0, top + 0.0075f, 0.095f), V3(0.026f, 0.005f, 0.044f), 0.0015f);
            s.Box(V3(0, top + 0.0120f, 0.080f), V3(0.008f, 0.005f, 0.012f), 0.0015f);
            s.SlabZ(0.112f, Fillet(RectZY(-0.0138f, 0.0138f, top + 0.0085f, ey + 0.0103f), 0.004f), 0.0035f, 0.0008f, 2,
                    Fillet(RectZY(-0.0120f, 0.0120f, ey - 0.0085f, ey + 0.0085f), 0.0028f));
        });
    }

    static Vector2[] Squeeze(Vector2[] zy, float k) { var r = new Vector2[zy.Length]; for (int i = 0; i < zy.Length; i++) r[i] = new Vector2(-0.150f + (zy[i].x + 0.150f) * k, zy[i].y); return r; }

    /// <summary>Shows one of the 4 optics (0 iron sights, 1 holographic, 2 red dot, 3 4x prismatic); returns the eye point.</summary>
    public static Transform PkmSetOptic(Transform pkm, int k)
    {
        if (!pkm) return null;
        k = Mathf.Clamp(k, 0, 3); if (k == 3 && !Find(pkm, "Optic3")) k = 0;
        for (int i = 1; i < 4; i++) { var o = Find(pkm, "Optic" + i); if (o) o.gameObject.SetActive(i == k); }
        return Find(pkm, "Sight" + k);
    }
}
