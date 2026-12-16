using System.Collections.Generic;
using UnityEngine;

// (15 Dec 2026, owner: "CNC-cut MIL-STD-1913 Picatinny rails: 21.2 mm wide, a slot every 10.01 mm, 45-degree chamfers")
// The generated top rails of the M4A1, HK416, SCAR-H, HK437 and G36K were 20-28 mm wide lumps with wavy, rounded teeth.
// Tools/blender/cad_sight_cut.py (RAILS) cuts them off the meshes down to their neck, 9 mm under the rail's top, where the
// receiver or the handguard begins; here a machined rail is laid in their place on the same top (the optics' clamps sit
// where they sat): the standard's dovetail - a top 15.67 mm across, 45-degree flanks out to 21.2 mm at 2.77 mm down and
// back in under it - its recoil slots 5.23 mm wide and 3.0 mm deep every 10.01 mm, the lugs' ends broken 0.25 mm as a
// cutter leaves them; under the dovetail a spine flares at 45 degrees to the width of the receiver it stands on and runs
// 2.5 mm down into it, over the cut. One mesh per rifle, made once; about 2 thousand triangles.
// The desert rifles' rail in their coat as baked (Weapons/rail_paint.json, the HK416's 123/102/64), the black ones in the
// black anodising of their sights (pkOptic).
public static partial class GunFactory
{
    struct CncRail { public float z0, z1, top, cutY, spineHalf, x; }

    // metres, in the rifle's own space, measured off the generated meshes (the top: the rail's own railTopY; spineHalf: the
    // neck's half width under the dovetail + 0.6 mm)
    static readonly Dictionary<string, CncRail> CncRails = new Dictionary<string, CncRail>
    {
        ["m4a1"]  = new CncRail { z0 = 0.056f, z1 = 0.364f, top = 0.0948f, cutY = 0.0858f, spineHalf = 0.0092f },
        ["hk416"] = new CncRail { z0 = 0.051f, z1 = 0.392f, top = 0.1067f, cutY = 0.0977f, spineHalf = 0.0109f },
        ["scarh"] = new CncRail { z0 = 0.014f, z1 = 0.412f, top = 0.1268f, cutY = 0.1178f, spineHalf = 0.0097f },
        ["hk437"] = new CncRail { z0 = 0.030f, z1 = 0.362f, top = 0.1130f, cutY = 0.1040f, spineHalf = 0.0098f, x = 0.0003f },
        ["g36k"]  = new CncRail { z0 = 0.036f, z1 = 0.286f, top = 0.1450f, cutY = 0.1360f, spineHalf = 0.0074f },
    };

    // MIL-STD-1913: 0.617 in across the top, 0.835 in across the vee, slots 0.206 in wide and 0.118 in deep, 0.394 in apart
    const float RailTopHalf = 0.007835f, RailWideHalf = 0.0106f, RailVee = 0.00277f, RailSlotDepth = 0.0030f, RailSlotW = 0.00523f, RailPitch = 0.01001f;

    public static bool HasCncRail(string key) => key != null && CncRails.ContainsKey(key);

    static readonly Dictionary<string, MeshPlan> cncPlans = new Dictionary<string, MeshPlan>();
    static MeshPlan CncPlan(string key)
    {
        if (cncPlans.TryGetValue(key, out var p) && p != null) return p;
        p = pkOptic;
        if (DesertRail(key) && RailPaintOf(key, out var c))
        {
            var r = RailEntry(key); float metal = 0.10f, smooth = 0.34f;
            if (r != null && r.ms != null && r.ms.Length >= 2) { metal = r.ms[0]; smooth = r.ms[1]; }
            p = One(0.06f, 0.06f, 2, false); p.mats[0] = Rp.Lit("CncRail_" + key, c, metal, smooth);
        }
        cncPlans[key] = p; return p;
    }

    static void MakeCncRail(Transform g, string key) { if (CncRails.TryGetValue(key, out var c)) CncRailPiece(g, key, key + " cnc rail", c); }
    /// <summary>(16 Dec 2026) Where a rear sight that comes off under an optic stood (the G36K's housing, the M249's guarded
    /// leaf) its foot is a bare plate: a piece of the machined rail lies on it, shown with the optic only (FoldCadRear).</summary>
    static void RailUnderOptic(Transform g, string key, Vector3 off, float z0, float z1, float plate)
    {
        var n = Node(g, "rail under optic", off);
        CncRailPiece(n, key, key + " rail under optic", new CncRail { z0 = z0, z1 = z1, top = plate + 0.0052f, cutY = plate, spineHalf = 0.0090f });
        n.gameObject.SetActive(false);
    }
    static void CncRailPiece(Transform g, string key, string name, CncRail c)
    {
        Emit(g, name, CncPlan(key), s =>
        {
            float top = c.top, yS = top - RailSlotDepth;                                  // the slots' floor: the spine's top
            float wS = RailWideHalf - (RailSlotDepth - RailVee);                            // the dovetail's half width there (45 degrees in)
            float yD = yS - (wS - RailTopHalf);                                             // the dovetail's foot
            float yF = yD - Mathf.Abs(c.spineHalf - RailTopHalf);                           // the spine's flare to the receiver's width
            float yB = c.cutY - 0.0025f;
            var spine = new[] { new Vector2(-c.spineHalf, yB), new Vector2(c.spineHalf, yB), new Vector2(c.spineHalf, yF), new Vector2(RailTopHalf, yD),
                                new Vector2(wS, yS), new Vector2(-wS, yS), new Vector2(-RailTopHalf, yD), new Vector2(-c.spineHalf, yF) };
            s.SlabZ((c.z0 + c.z1) * 0.5f, spine, c.z1 - c.z0, 0.0004f, 1);
            // the lugs: from the slots' floor (0.2 mm into the spine) up to the top, the vee at 2.77 mm down
            float yL = yS - 0.0002f, wL = RailWideHalf - (top - yL - RailVee);
            var lug = new[] { new Vector2(-wL, yL), new Vector2(wL, yL), new Vector2(RailWideHalf, top - RailVee), new Vector2(RailTopHalf, top),
                              new Vector2(-RailTopHalf, top), new Vector2(-RailWideHalf, top - RailVee) };
            float lugLen = RailPitch - RailSlotW, len = c.z1 - c.z0;
            int n = Mathf.Max(1, Mathf.FloorToInt((len - lugLen) / RailPitch) + 1);
            float z = c.z0 + (len - ((n - 1) * RailPitch + lugLen)) * 0.5f + lugLen * 0.5f;     // the row centred on the rail, a lug at each end
            for (int i = 0; i < n; i++, z += RailPitch) s.SlabZ(z, lug, lugLen, 0.00025f, 1);
        }, new Vector3(c.x, 0f, 0f));
    }
}
