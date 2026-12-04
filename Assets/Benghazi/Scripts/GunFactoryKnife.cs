using UnityEngine;

// ---------- the combat knife of the owner's photographs ----------
// A black tactical fixed blade as the soldiers in the pictures carry and train with: an 18 cm clip-point blade in a
// matt black coating with only the sharpened edge bright, a small choil, a short double guard, a black textured
// handle with a finger groove that fills the fist, and a steel pommel with a lanyard hole. About 31 cm overall.
// Origin = the middle of the grip, blade along +z, edge down (-y), as the view model holds it.
public static partial class GunFactory
{
    static Material mKnBlade, mKnEdge, mKnHandle, mKnSteel;
    static MeshPlan knBlade, knEdge, knHandle, knSteel;

    static void InitKnife()
    {
        if (mKnBlade) return;
        var tSteel = Upload(SteelData(256, -0.4f, 71, new Color32(26, 27, 29, 255), 0.55f, 0.46f, 0.1f), "KnifeCoat");
        mKnBlade = Pbr("KnifeCoat", tSteel, Color.white, 0.85f, 0.15f);                                   // the black coating of the blade
        mKnEdge = Lit(new Color(0.80f, 0.81f, 0.83f), 1f, 0.72f, null, "KnifeEdge");                      // the bright honed edge
        mKnHandle = new Material(mPoly) { name = "KnifeHandle" }; mKnHandle.SetColor("_BaseColor", new Color(0.16f, 0.16f, 0.17f));   // black textured polymer
        mKnSteel = Pbr("KnifeSteel", tSteel, new Color(1.25f, 1.25f, 1.28f), 0.7f, 0.2f);                 // guard and pommel, a dull black steel
        MeshPlan Plan(Material mat, float su, float sv, bool metal) { var p = One(su, sv, 2, metal); p.mats[0] = mat; return p; }
        knBlade = Plan(mKnBlade, 0.12f, 0.12f, false); knEdge = Plan(mKnEdge, 0.12f, 0.12f, false);
        knHandle = Plan(mKnHandle, 0.05f, 0.05f, false); knSteel = Plan(mKnSteel, 0.08f, 0.08f, true);
    }

    static Transform SculptedKnife(Transform parent)
    {
        InitKnife();
        var g = Node(parent, "Knife", Vector3.zero);
        // the blade: straight spine, then the clip sweeping down to the point; the edge straight back to the belly
        var blade = P(0.053f, 0.0120f, 0.168f, 0.0120f, 0.190f, 0.0095f, 0.212f, 0.0058f, 0.228f, 0.0022f, 0.2365f, 0.0f,
                      0.223f, -0.0046f, 0.206f, -0.0096f, 0.186f, -0.0140f, 0.160f, -0.0166f, 0.067f, -0.0166f,
                      0.063f, -0.0128f, 0.058f, -0.0128f, 0.055f, -0.0160f, 0.053f, -0.0160f);
        Emit(g, "knife blade", knBlade, s => s.Slab(Fillet(blade, 0.0007f, 2), 0.0046f, 0.0009f, 2));
        // the honed edge: a band along the cutting edge, narrowing into the point
        var edgePath = new[] { new Vector2(0.067f, -0.0166f), new Vector2(0.110f, -0.0166f), new Vector2(0.160f, -0.0166f), new Vector2(0.186f, -0.0140f),
                               new Vector2(0.206f, -0.0096f), new Vector2(0.223f, -0.0046f), new Vector2(0.2365f, 0f) };
        var band = new Vector2[edgePath.Length * 2];
        for (int i = 0; i < edgePath.Length; i++)
        {
            int n = edgePath.Length; var d = (edgePath[Mathf.Min(i + 1, n - 1)] - edgePath[Mathf.Max(i - 1, 0)]).normalized;
            float th = 0.0045f * Mathf.Clamp01((0.2365f - edgePath[i].x) / 0.03f) + 0.0004f;
            band[i] = edgePath[i] + new Vector2(d.y, -d.x) * 0.0002f; band[2 * n - 1 - i] = edgePath[i] + new Vector2(-d.y, d.x) * th;
        }
        Emit(g, "knife edge", knEdge, s => s.Slab(band, 0.0050f, 0.0004f, 1));
        // the guard: a short double guard, a touch longer below (the edge side)
        Emit(g, "knife guard", knSteel, s => s.Slab(Fillet(P(0.046f, 0.021f, 0.0535f, 0.021f, 0.0535f, -0.025f, 0.046f, -0.025f), 0.0022f, 2), 0.0135f, 0.0018f, 2));
        // the handle: black textured polymer, a swell for the palm, a finger groove behind the guard and a flare at the butt
        var handle = P(-0.066f, 0.0125f, -0.055f, 0.0152f, -0.025f, 0.0160f, 0.010f, 0.0152f, 0.035f, 0.0148f, 0.046f, 0.0136f,
                       0.046f, -0.0150f, 0.040f, -0.0172f, 0.031f, -0.0138f, 0.022f, -0.0168f, 0.005f, -0.0178f,
                       -0.025f, -0.0170f, -0.048f, -0.0164f, -0.060f, -0.0182f, -0.066f, -0.0148f);
        Emit(g, "knife handle", knHandle, s => s.Slab(Fillet(handle, 0.0035f, 3), 0.0235f, 0.0062f, 3));
        // grip texture: shallow cross grooves on both flats
        foreach (var sx in new[] { -1f, 1f })
            for (int i = 0; i < 7; i++)
                Box(g, black, new Vector3(sx * 0.01185f, -0.001f, -0.040f + i * 0.0105f), new Vector3(0.0006f, 0.020f, 0.0022f), default, "grip groove");
        // the pommel with its lanyard hole
        Emit(g, "knife pommel", knSteel, s => s.Slab(Fillet(P(-0.081f, 0.0115f, -0.066f, 0.0135f, -0.066f, -0.0160f, -0.081f, -0.0140f, -0.085f, -0.0012f), 0.003f, 2),
            0.0215f, 0.0025f, 2, Fillet(RectZY(-0.0775f, -0.0705f, -0.0045f, 0.0025f), 0.0028f, 2)));
        Node(g, "Muzzle", new Vector3(0, 0, 0.23f));
        return g;
    }
}
