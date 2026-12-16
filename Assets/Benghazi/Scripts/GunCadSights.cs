using System.Collections.Generic;
using UnityEngine;

// (14 Dec 2026) Machined sights for the five rifles whose generated models are too coarse to keep their own: the HK416
// (10 thousand triangles in its source), HK417 (29), SCAR-H (51), FAMAS (5) and AK-74 (4) had diopter rings, ears and posts
// of 8-10 sides - melted lumps 10 cm from the eye. Tools/blender/cad_sight_cut.py cuts those off the meshes (the rear sight
// above its base block, the front sight above its column); here they are made again, once, in dark steel: rings of 48 sides (40 before 15 Dec 2026; the brief: 36-48)
// with a hole through them, flat-topped posts 1.8 mm wide, ears the same both sides. Everything stands on the rifle's own
// anchors - the ring's middle and the post's top on the line from Sight to FrontSight - so the zero is the zero it was.
// The NATO rear sights fold away under an optic (RifleSetOptic: "cad rear sight"), as a back-up sight does; the AK's notch,
// on its leaf, stays.
public static partial class GunFactory
{
    struct CadSpec
    {
        public bool notch, frontRing, rearOnly, hideOnOptic, foldBack;     // rearOnly: the gun's own front sight kept; hideOnOptic: taken off, not folded; foldBack: it lies back toward the stock (the SCAR-H: its 4x's eyepiece is over the forward fold, of5 4.6 mm)
        public float ringZ, baseY, rOut, rIn, len, tower, earX, earT, earUp, earLen;   // the rear: ring (or notch plate), tower, ears
        // (15 Dec 2026) a folding leaf's ears are plates across the bore 5 mm deep, as on a flip-up sight: folded, the leaf lies
        // 5 mm over its hinge (it stood 12-14 mm with ears 12-14 mm long, and the 4x and red dot sat on it: OpticFit 7 FAIL)
        public float colY, colW, colLen, fR, fT, fLen;                                  // the front: column, ears or hood, post
    }

    // metres, in the rifle's own space; ringZ is where the rear sight stood on the model, baseY the top of what the cut left
    static readonly Dictionary<string, CadSpec> CadSights = new Dictionary<string, CadSpec>
    {
        ["hk416"] = new CadSpec { ringZ = 0.0245f, baseY = 0.1185f, rOut = 0.0058f, rIn = 0.0026f, len = 0.0035f, tower = 0.0060f, earX = 0.0082f, earT = 0.0018f, earUp = 0.0040f, earLen = 0.0050f,
                                  colY = 0.1180f, colW = 0.0080f, colLen = 0.0090f, fR = 0.0070f, fT = 0.0018f, fLen = 0.0045f },
        ["hk417"] = new CadSpec { ringZ = 0.0150f, baseY = 0.1250f, rOut = 0.0058f, rIn = 0.0026f, len = 0.0029f, tower = 0.0060f, earX = 0.0082f, earT = 0.0018f, earUp = 0.0040f, earLen = 0.0038f,
                                  colY = 0.1200f, colW = 0.0080f, colLen = 0.0100f, fR = 0.0072f, fT = 0.0018f, fLen = 0.0045f },
        ["scarh"] = new CadSpec { foldBack = true, ringZ = -0.0180f, baseY = 0.1450f, rOut = 0.0062f, rIn = 0.0028f, len = 0.0040f, tower = 0.0065f, earX = 0.0088f, earT = 0.0020f, earUp = 0.0035f, earLen = 0.0050f,
                                  colY = 0.1480f, colW = 0.0095f, colLen = 0.0150f, fR = 0.0052f, fT = 0.0022f, fLen = 0.0060f, frontRing = true },
        ["famas"] = new CadSpec { ringZ = -0.0115f, baseY = 0.1705f, rOut = 0.0048f, rIn = 0.0021f, len = 0.0050f, tower = 0.0060f, earX = 0.0095f, earT = 0.0040f, earUp = 0.0070f, earLen = 0.0050f,
                                  colY = 0.1700f, colW = 0.0080f, colLen = 0.0100f, fR = 0.0060f, fT = 0.0018f, fLen = 0.0045f },
        // (15 Dec 2026) the HK MG5: its rotary diopter on the top cover's rail and the hooded post on the gas block, both on the
        // anchors (the generated ones stood 2.0 and 2.7 mm left of them - the post sat off the ring's middle)
        ["hk_mg5"] = new CadSpec { ringZ = -0.0962f, baseY = 0.1125f, rOut = 0.0065f, rIn = 0.0022f, len = 0.0060f, tower = 0.0075f, earX = 0.0090f, earT = 0.0020f, earUp = 0.0030f, earLen = 0.0130f,
                                  colY = 0.0900f, colW = 0.0110f, colLen = 0.0170f, fR = 0.0075f, fT = 0.0020f, fLen = 0.0060f },
        // (15 Dec 2026, owner: "a NATO gun's rear sight must fold or come off under any optic") the rear sights that were
        // part of the mesh, cut off (cad_sight_cut.py) and made again here as folding ones on the anchors; front sights kept
        ["m4a1"]  = new CadSpec { rearOnly = true, ringZ = 0.0352f, baseY = 0.1080f, rOut = 0.0060f, rIn = 0.0022f, len = 0.0045f, tower = 0.0090f, earLen = 0.0130f },
        ["hk437"] = new CadSpec { rearOnly = true, ringZ = 0.0008f, baseY = 0.1260f, rOut = 0.0063f, rIn = 0.0022f, len = 0.0045f, tower = 0.0090f, earLen = 0.0150f },
        ["g36k"]  = new CadSpec { rearOnly = true, ringZ = 0.0190f, baseY = 0.1480f, rOut = 0.0055f, rIn = 0.0020f, len = 0.0045f, tower = 0.0080f, earX = 0.0085f, earT = 0.0020f, earUp = 0.0025f, earLen = 0.0120f },
        ["m249"]  = new CadSpec { rearOnly = true, ringZ = -0.1129f, baseY = 0.1003f, rOut = 0.0045f, rIn = 0.0017f, len = 0.0040f, tower = 0.0070f, earX = 0.0080f, earT = 0.0018f, earUp = 0.0020f, earLen = 0.0100f },
        ["ak74"]  = new CadSpec { notch = true, ringZ = 0.2166f, baseY = 0.1040f, len = 0.0040f, tower = 0.0220f,
                                  colY = 0.0700f, colW = 0.0075f, colLen = 0.0110f, fR = 0.0062f, fT = 0.0018f, fLen = 0.0045f },
    };

    // the bases under them, from the rail's teeth (or the gas block, or the FAMAS handle) up to the sight: side outlines in mm
    // (z, y) and their width, the drums of the windage and the nuts of the rail clamps; the source's own bases are cut with
    // the sights (cad_sight_cut.py, the same boxes)
    static Vector2[] Mm(params float[] a) { var o = new Vector2[a.Length / 2]; for (int i = 0; i < o.Length; i++) o[i] = new Vector2(a[2 * i], a[2 * i + 1]) * 0.001f; return Fillet(o, 0.0014f, 3); }
    static void XDrum(Sculpt s, float z, float y, float r, float halfX) => s.Cyl(V3(-halfX * 0.001f, y * 0.001f, z * 0.001f), V3(halfX * 0.001f, y * 0.001f, z * 0.001f), r * 0.001f, 0.0006f, 32);
    static void Nut(Sculpt s, float z, float y, float x0, float x1, float r) => s.Cyl(V3(x0 * 0.001f, y * 0.001f, z * 0.001f), V3(x1 * 0.001f, y * 0.001f, z * 0.001f), r * 0.001f, 0.0005f, 6);
    static readonly Dictionary<string, System.Action<Sculpt>> CadBases = new Dictionary<string, System.Action<Sculpt>>
    {
        // (15 Dec 2026) the G36K's sight housing and the M249's guarded leaf cut to the rail: a machined plate over each cut
        ["g36k"] = s => s.Box(V3(0, 0.1460f, 0.0072f), V3(0.0260f, 0.0040f, 0.0555f), 0.0008f),
        ["m249"] = s => s.Box(V3(-0.0070f, 0.09665f, -0.1100f), V3(0.0484f, 0.0073f, 0.0420f), 0.0008f),
        ["hk416"] = s =>
        {
            s.Slab(Mm(-3, 106.6f, 50, 106.6f, 50, 113, 46, 118.5f, 1, 118.5f, -3, 114.5f), 0.025f, 0.0006f, 2);
            XDrum(s, 40, 112, 4.5f, 14); Nut(s, 10, 109.5f, 12.5f, 15.5f, 3.4f);
            s.Slab(Mm(398, 106.6f, 441, 106.6f, 441, 110, 437, 112.5f, 402, 112.5f, 398, 110), 0.024f, 0.0006f, 2);
            s.Slab(Mm(408, 112, 436, 112, 433, 118.5f, 411, 118.5f), 0.014f, 0.0006f, 2); Nut(s, 420, 109.5f, 12, 15, 3.2f);
        },
        ["hk417"] = s =>
        {
            s.Slab(Mm(-3, 106.3f, 44, 106.3f, 44, 113, 40, 116, 1, 116, -3, 112), 0.030f, 0.0006f, 2);
            s.Slab(Mm(2, 115.5f, 30, 115.5f, 28, 125.5f, 4, 125.5f), 0.020f, 0.0006f, 2);
            XDrum(s, 33, 113, 5, 17); Nut(s, 10, 109.5f, 15, 18, 3.4f);
            s.Slab(Mm(440, 106.3f, 470, 106.3f, 470, 115, 465, 120.5f, 445, 120.5f, 440, 115), 0.028f, 0.0006f, 2); Nut(s, 455, 110, 14, 17.5f, 3.4f);
        },
        ["scarh"] = s =>
        {
            s.Slab(Mm(-32, 126.8f, 12, 126.8f, 12, 129.5f, 9, 131.5f, -29, 131.5f, -32, 129.5f), 0.030f, 0.0006f, 2);
            s.Slab(Mm(-22, 126.8f, 4, 126.8f, 4, 138, -22, 138), 0.024f, 0.0006f, 2);
            XDrum(s, -20, 135.5f, 9.8f, 16); XDrum(s, 2, 133, 6.5f, 13);
            s.Slab(Mm(438, 126, 460, 126, 455, 148.5f, 443, 148.5f), 0.011f, 0.0006f, 2);
        },
        ["famas"] = s =>
        {
            s.Slab(Mm(-23, 160, 12, 160, 12, 163, -2, 171, -23, 171), 0.030f, 0.0008f, 2);
            s.Slab(Mm(238, 160, 271, 160, 271, 163.5f, 260, 171, 238, 171), 0.028f, 0.0008f, 2);
        },
    };

    static bool HasCadSights(string key) => key != null && CadSights.ContainsKey(key);

    static Vector2[] RoundRectZY(float z0, float z1, float y0, float y1, float r) => Fillet(new[] { new Vector2(z0, y0), new Vector2(z1, y0), new Vector2(z1, y1), new Vector2(z0, y1) }, r, 4);

    /// <summary>The machined rear and front sights of a rifle in CadSights, on its anchors.</summary>
    static void MakeCadSights(Transform g, string key, AkMeta meta, bool nato) => MakeCadSights(g, g, Vector3.zero, key, meta.SightV, meta.FrontSightV, nato);

    /// <summary>The machine guns': the rear sight on the top cover (rearParent, its hinge at rearAt in the gun), both on the
    /// anchors' own x (the MG5's are 0.8 mm left of the middle)</summary>
    static void MakeMgCadSights(Transform g, Transform cover, Vector3 coverHinge, string key, Vector3 sv, Vector3 fv)
        => MakeCadSights(cover, g, -coverHinge, key, sv, fv, true);

    /// <summary>rearOrigin: the gun's origin in rearParent's space. Both sights stand on the anchors' own x.</summary>
    static void MakeCadSights(Transform rearParent, Transform g, Vector3 rearOrigin, string key, Vector3 sv, Vector3 fv, bool nato)
    {
        var c = CadSights[key];
        float sy = sv.y, fy = fv.y, fz = fv.z, rz = c.ringZ;
        Vector3 rearAt = rearOrigin + new Vector3(sv.x, 0, 0), frontAt = new Vector3(fv.x, 0, 0);

        // (15 Dec 2026, owner: under an optic the NATO rear sight folds or comes off) the base pad stays on the rail; the leaf -
        // tower, ring and ears - turns on a hinge at its front foot, 90 degrees forward, flat on the rail under the optic as a
        // back-up sight lies (FoldCadRear); on the AK its notch stays
        if (!c.notch)
        {
            Emit(rearParent, key + " cad rear pad", pkSight, s => s.Box(V3(0, c.baseY + 0.0012f, rz), V3(c.tower + 0.006f, 0.0030f, Mathf.Max(c.len, c.earLen) + 0.004f), 0.0006f), rearAt);
            float depth = Mathf.Max(c.len * 1.3f, c.earT > 0f ? c.earLen : 0f);
            var hinge = new Vector3(0, c.baseY + 0.0027f, rz + (c.foldBack ? -depth : depth) * 0.5f);
            var pivot = Node(rearParent, "cad rear sight", rearAt + hinge);
            if (c.hideOnOptic) Node(pivot, "fold off", Vector3.zero);
            if (c.foldBack) Node(pivot, "fold back", Vector3.zero);
            Emit(pivot, key + " cad rear leaf", pkSight, s =>
            {
                s.seg = 48;
                // the tower up into the ring, the ring with its aperture, two ears (where it has them)
                var tw = c.tower * 0.5f; float tTop = sy - c.rIn - 0.0006f;
                s.SlabZ(rz, new[] { new Vector2(-tw - 0.0012f, c.baseY), new Vector2(tw + 0.0012f, c.baseY), new Vector2(tw, tTop), new Vector2(-tw, tTop) }, c.len * 1.3f, 0.0004f, 2);
                s.SlabZ(rz, GunFactory.Sculpt.Oval(0, sy, c.rOut, c.rOut, 48), c.len, 0.0005f, 3, GunFactory.Sculpt.Oval(0, sy, c.rIn, c.rIn, 48));
                if (c.earT > 0f)
                    for (int side = -1; side <= 1; side += 2)
                        s.At(V3(side * c.earX, 0, 0)).Slab(RoundRectZY(rz - c.earLen * 0.5f, rz + c.earLen * 0.5f, c.baseY, sy + c.earUp, 0.0022f), c.earT, 0.0005f, 2).Home();
            }, -hinge);
        }
        else Emit(rearParent, key + " cad rear sight", pkSight, s =>
        {
            s.seg = 48;
            {
                // the AK's leaf: a U notch 2.2 mm wide, its shoulders on the line of sight, 3 mm deep; the leaf ahead of it
                // and the slider on the leaf, both under the notch's bottom; a block behind it over the cut
                float w = c.tower * 0.5f, nw = 0.0011f, nb = sy - 0.0030f, ch = 0.0008f;
                var o = new List<Vector2> { new Vector2(-w, c.baseY), new Vector2(w, c.baseY), new Vector2(w, sy - ch), new Vector2(w - ch, sy), new Vector2(nw, sy) };
                for (int k = 0; k <= 8; k++) { float a = -Mathf.PI * k / 8f; o.Add(new Vector2(nw * Mathf.Cos(a), nb + nw + nw * Mathf.Sin(a))); }
                o.Add(new Vector2(-nw, sy)); o.Add(new Vector2(-w + ch, sy)); o.Add(new Vector2(-w, sy - ch));
                s.SlabZ(rz, o.ToArray(), c.len, 0.0003f, 1);
                s.Box(V3(0, c.baseY + 0.0018f, rz + 0.016f), V3(0.013f, 0.0036f, 0.032f), 0.0005f);
                s.Box(V3(0, c.baseY + 0.0035f, rz + 0.012f), V3(0.018f, 0.0050f, 0.007f), 0.0006f);
                s.Box(V3(0, c.baseY + 0.0020f, rz - 0.0065f), V3(c.tower, 0.0060f, 0.0090f), 0.0008f);
            }
        }, rearAt);
        if (CadBases.TryGetValue(key, out var bases)) Emit(rearParent, key + " cad sight bases", pkSight, s => { s.seg = 32; bases(s); }, rearOrigin);      // (on a machine gun's cover: from its hinge - of5, the M249's plate stood 14.5 cm ahead, under the optics)

        if (c.rearOnly) return;
        Emit(g, key + " cad front sight", pkSight, s =>
        {
            s.seg = 48;
            float colTop = fy - c.fR - c.fT * 0.4f;
            s.Box(V3(0, (c.colY + colTop) * 0.5f, fz), V3(c.colW, colTop - c.colY, c.colLen), 0.0006f);
            if (c.frontRing)
                s.SlabZ(fz, GunFactory.Sculpt.Oval(0, fy, c.fR + c.fT, c.fR + c.fT, 48), c.fLen, 0.0005f, 2, GunFactory.Sculpt.Oval(0, fy, c.fR, c.fR, 48));
            else
            {
                // the ears: one band round the post from 35 degrees over the right to 35 over the left, open at the top
                var path = new Vector2[32];
                for (int k = 0; k < path.Length; k++) { float a = (35f - 250f * k / (path.Length - 1)) * Mathf.Deg2Rad; path[k] = new Vector2(c.fR * Mathf.Cos(a), fy + c.fR * Mathf.Sin(a)); }
                s.SlabZ(fz, Band(path, c.fT), c.fLen, 0.0004f, 2);
            }
            s.Box(V3(0, (c.colY + fy) * 0.5f, fz), V3(0.0018f, fy - c.colY, 0.0022f), 0.0003f);      // the post: its flat top on the line
        }, frontAt);
    }
    /// <summary>(15 Dec 2026, owner: "the rear sight is not taken off - it folds down to lie on the rail, as the makers' manuals
    /// have it") With an optic on the rail the machined rear sight lies folded flat forward on the rail under it; with the iron
    /// sights it stands again. (hideOnOptic is kept for a sight that truly cannot fold; none is set.)</summary>
    public static void FoldCadRear(Transform gun, bool optic)
    {
        var t = gun ? Find(gun, "cad rear sight") : null; if (!t) return;
        var under = Find(gun, "rail under optic"); if (under) under.gameObject.SetActive(optic);      // (the rail where a sight that comes off stood)
        if (Find(t, "fold off")) { t.gameObject.SetActive(!optic); return; }
        t.gameObject.SetActive(true); t.localRotation = optic ? Quaternion.Euler(Find(t, "fold back") ? -90f : 90f, 0f, 0f) : Quaternion.identity;
    }
}
