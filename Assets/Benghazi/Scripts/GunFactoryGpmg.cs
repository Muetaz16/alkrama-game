using System.Collections.Generic;
using System;
using UnityEngine;

// ---------- The 5 Real General-Purpose Machine Guns (Meshy 2K PBR Multi-Part Arsenal) ----------
// Replaces the old procedural PKM & M249 geometry completely with 5 real manufacturer-proportioned models:
//   0 = pkm    : Russian PKM (7.62x54mmR, 1.16m, right-fed, left-eject, pk_right reload)
//   1 = m249   : US M249 SAW (5.56x45mm, 1.00m, left-fed, right-eject, m249_left reload)
//   2 = hk_mg5 : German HK MG5 (7.62x51mm NATO, 1.12m, left-fed, right-eject, mg5_left reload)
//   3 = m240b  : US M240B / FN MAG (7.62x51mm NATO, 1.18m, left-fed, bottom-eject, m240_cock_first reload)
//   4 = pkp    : Russian PKP Pecheneg (7.62x54mmR, 1.15m, right-fed, left-eject, pk_right reload)
//
// Every model carries:
//   - 4 animated mechanical parts (body, front-hinged Cover, Magazine box/pouch, Belt)
//   - Built-in Picatinny rail mount (`OpticRailMount` child of Cover) supporting ALL 4 optics:
//     Optic0 (Iron), Optic1 (Holo), Optic2 (Red Dot), Optic3 (4x Prismatic) — swinging open with Cover!
//   - Full GunCamo compatibility (`GpmgMat_<key>` -> all 5 finishes + furniture/full coat!)
//   - Exact GripR (pistol grip), GripL (under gas tube / handguard — zero vertical foregrip on all 5),
//     Bolt + handle, Muzzle, Eject, Sight/Sight0, FrontSight, and CoverGrip anchors.
public static partial class GunFactory
{
    public const int MgCount = 5;
    public static readonly string[] MgKeys = { "pkm", "m249", "hk_mg5", "m240b", "pkp" };

    [Serializable]
    public class GpmgMeta
    {
        public string key;
        public float length = 1.15f, zMin = -0.40f, zMax = 0.75f, boreY = 0.045f;
        public int feedSide = 1;       // +1 right-fed (PKM, PKP), -1 left-fed (M249, HK MG5, M240B)
        public int ejectSide = -1;     // -1 left (PKM, PKP), +1 right (M249), 0 bottom (M240B); the MG5 throws DOWN whatever its json says and the M249 down and right (WeaponController.Shell, 15 Dec 2026)
        public string reloadStyle = "pk_right";
        public bool hasForegrip;
        public float[] muzzle, eject, sightIron, frontSight, gripR, gripL, coverHinge, coverGrip, magPivot, boltPos, leafPivot;      // (leafPivot: the foot of the gun's own folding rear sight, if it is a part of its own)
        public float railTopY = 0.105f, railZ = 0.04f, buttZ = -0.39f;

        public Vector3 V(float[] a, Vector3 def) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : def;
        public Vector3 MuzzleV => V(muzzle, new Vector3(0f, 0.045f, 0.75f));
        public Vector3 EjectV => V(eject, new Vector3(-0.036f, 0.042f, 0.12f));
        public Vector3 SightIronV => V(sightIron, new Vector3(0f, 0.12f, -0.09f));
        public Vector3 FrontSightV => V(frontSight, new Vector3(0f, 0.12f, 0.56f));
        public Vector3 GripRV => V(gripR, new Vector3(0f, -0.075f, -0.075f));
        public Vector3 GripLV => V(gripL, new Vector3(0f, -0.02f, 0.34f));
        public Vector3 CoverHingeV => V(coverHinge, new Vector3(0f, 0.064f, 0.16f));
        public Vector3 CoverGripV => V(coverGrip, new Vector3(0f, 0.045f, -0.24f));
        public Vector3 MagPivotV => V(magPivot, new Vector3(0f, -0.008f, 0.12f));
        public Vector3 BoltPosV => V(boltPos, new Vector3(0.034f, 0.036f, 0.06f));
    }

    static readonly GpmgMeta[] gpmgMetaCache = new GpmgMeta[MgCount];

    public static GpmgMeta GpmgInfo(int kind)
    {
        kind = Mathf.Clamp(kind, 0, MgCount - 1);
        if (gpmgMetaCache[kind] != null) return gpmgMetaCache[kind];
        string key = MgKeys[kind];
        var ta = Resources.Load<TextAsset>("Weapons/MG/" + key);
        GpmgMeta m = null;
        if (ta && !string.IsNullOrEmpty(ta.text))
        {
            try { m = JsonUtility.FromJson<GpmgMeta>(ta.text); }
            catch (Exception e) { Debug.LogWarning($"[gpmg] failed parsing {key}.json: {e.Message}"); }
        }
        if (m == null) m = new GpmgMeta { key = key };
        gpmgMetaCache[kind] = m;
        return m;
    }

    static void AddGpmgMesh(Transform parent, string name, Mesh mesh, Material mat)
    {
        if (!mesh) return;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat ? mat : mPkSteel;
    }

    /// <summary>Builds one of the 5 real Meshy GPMGs (0 PKM, 1 M249 SAW, 2 HK MG5, 3 M240B, 4 PKP Pecheneg)
    /// with animated cover/mag/belt/bolt, Picatinny rail optics (Iron/Holo/RedDot/4x), and full GunCamo support.</summary>
    public static Transform GPMG(Transform parent, int kind) => Finish(GpmgMake(parent, kind));
    // the rail's top in the optic mount's space (OpticRailMount stands 35 mm under it), and the gun's surface under the
    // optics' clamps there (x +-6 mm, the 78 mm of the longest clamp): its highest and its lowest point, per gun
    const float MgRailY = 0.035f;
    static readonly Dictionary<string, (float top, float low)> mgUnder = new Dictionary<string, (float, float)>();
    static (float top, float low) MgUnder(Transform g, Transform railMount, string key)
    {
        if (mgUnder.TryGetValue(key, out var r)) return r;
        r = SurfaceUnder(g, railMount, x => x == railMount, 0.006f, OpticMidZ - 0.039f, OpticMidZ + 0.039f, MgRailY - 0.040f, MgRailY + 0.002f);
        mgUnder[key] = r; return r;
    }
    static Transform GpmgMake(Transform parent, int kind)
    {
        InitPkm();
        kind = Mathf.Clamp(kind, 0, MgCount - 1);
        string key = MgKeys[kind];
        var meta = GpmgInfo(kind);

        var mat = Resources.Load<Material>($"Weapons/MG/{key}_mat");
        if (!mat) mat = mPkSteel;

        var mBody = Resources.Load<Mesh>($"Weapons/MG/{key}_body");
        var mCover = Resources.Load<Mesh>($"Weapons/MG/{key}_cover");
        var mMag = Resources.Load<Mesh>($"Weapons/MG/{key}_mag");

        var g = Node(parent, key.ToUpperInvariant(), Vector3.zero);

        // 1. Main receiver, barrel, gas system, bipod, stock, pistol grip
        AddGpmgMesh(g, $"{key} body", mBody, mat);
        // (15 Dec 2026, owner: "sculpt the MG5's receiver rear in code, like the PKM's top cover") its end cap, its walls and
        // the rear of its top cover made again (Tools/mg5_receiver.py; cut out of the generated body and cover), on their own
        // sheet in the gun's coat - "GpmgMat_<key>_rcv", which GunCamo paints by the place on the gun as it does the rest
        var rcvMat = Resources.Load<Material>($"Weapons/MG/{key}_rcv_mat");
        if (rcvMat) AddGpmgMesh(g, $"{key} receiver", Resources.Load<Mesh>($"Weapons/MG/{key}_rcv_body"), rcvMat);
        // (15 Dec 2026, owner's MG5 photographs: "fix the dents in the stock, the rails, the box and the grip") the rest of the
        // generated furniture made again in code (Tools/mg5_parts.py: stock, trigger group and grip, handguard with its holes
        // cut through, gas block, carrying handle, bipod; the pouch on the box's node below) on their own sheet - "GpmgMat_
        // <key>_parts", painted by GunCamo by the place on the gun like the rest
        var partsMat = Resources.Load<Material>($"Weapons/MG/{key}_parts_mat");
        if (partsMat) AddGpmgMesh(g, $"{key} furniture", Resources.Load<Mesh>($"Weapons/MG/{key}_parts_body"), partsMat);

        // 2. Front-hinged top feed cover (lifts during reload) + CoverGrip + Picatinny OpticRailMount (all 4 optics)
        var cover = Node(g, "Cover", meta.CoverHingeV);
        if (kind == 0) PkmCadCover(cover, meta.CoverHingeV, meta.SightIronV);       // (15 Dec 2026: the PKM's made again, sharp - GunPkmCover.cs)
        else AddGpmgMesh(cover, $"{key} top cover", mCover, mat);
        if (rcvMat) AddGpmgMesh(cover, $"{key} top cover rear", Resources.Load<Mesh>($"Weapons/MG/{key}_rcv_cover"), rcvMat);
        Node(cover, "CoverGrip", meta.CoverGripV);
        // (16 Dec 2026) under the PKP's and the M240B's covers, sunk into them (Tools/gun_finish.py): the feed lever along the
        // middle in its channel, the pawl carrier across it with its two pawls over the tray, rivets, the hinge's knuckle
        if (kind == 3 || kind == 4) Emit(cover, $"{key} cover feed", pkSight, s =>
        {
            float yc = kind == 4 ? 0.058f : 0.052f, z0 = meta.CoverHingeV.z - 0.030f, zp = meta.EjectV.z; zp = z0 - 0.045f;
            s.Box(V3(0f, yc + 0.0062f, z0 - 0.095f), V3(0.0170f, 0.0040f, 0.1700f), 0.0008f);
            s.Box(V3(0.0015f, yc + 0.0034f, z0 - 0.085f), V3(0.0075f, 0.0034f, 0.1500f), 0.0008f);
            s.Box(V3(0f, yc + 0.0040f, zp), V3(0.0290f, 0.0060f, 0.0240f), 0.0010f);
            foreach (float sx in new[] { -1f, 1f }) s.BoxAt(V3(sx * 0.0075f, yc + 0.0012f, zp), V3(0, 0, sx * 14f), V3(0.0080f, 0.0030f, 0.0190f), 0.0007f);
            foreach (float z in new[] { z0 - 0.010f, z0 - 0.085f, z0 - 0.130f, z0 - 0.165f }) s.Cyl(V3(0.0015f, yc + 0.0055f, z), V3(0.0015f, yc + 0.0010f, z), 0.0032f, 0.0005f, 20);
        }, -meta.CoverHingeV);

        // Optic rail mount sits flush on this weapon's real Picatinny rail and swings open with the cover.
        // HK MG5 (kind 2) carries a tall sculpted rear diopter ring (2.4 cm above rail), so it gets a clean 18 mm Picatinny riser
        // so Holo / RedDot / 4x sight windows have 100% unobstructed view above the rear sight!
        // (16 Dec 2026: no more - the MG5 is its full source now and its own rear sight folds, so the optics sit on its rail)
        float opticRiser = 0f;
        // (15 Dec 2026) the PKM's new cover has its rail on the front deck (z 45..127 mm, its lugs' tops at 110.8 mm: 8 mm under
        // the line from the rear notch, which runs over it to the front post) - the optics stand on that, clear of the rear sight
        float railTop = kind == 0 ? PkmCoverRailTop : meta.railTopY, railZ = kind == 0 ? PkmCoverRailZ : meta.railZ;
        var mountPos = new Vector3(
            0f,
            (railTop + opticRiser - meta.CoverHingeV.y) - 0.035f,
            (railZ - meta.CoverHingeV.z) + 0.160f
        );
        var railMount = Node(cover, "OpticRailMount", mountPos);
        MgOptics(railMount, false, MgRailY);
        AcogOn(railMount, MgRailY);
        // (14 Dec 2026) The optics' clamps lie on the rail's top (MgRailY in the mount's space), and where this gun has no
        // flat rail there - the HK MG5's 18 mm riser over its rear diopter, the PKM's ribbed top cover - a rail block stands
        // under them, from the lowest of the gun's surface under the clamps (so it touches all along) up to the rail's top:
        // measured once per gun off its own meshes, not guessed
        var (under, low) = MgUnder(g, railMount, key);
        if (!float.IsNaN(under) && MgRailY - under > 0.0005f)
        {
            float bot = low - 0.001f, h = MgRailY - bot;
            for (int oi = 1; oi <= 3; oi++)
            {
                var opt = Find(railMount, "Optic" + oi);
                if (opt) Emit(opt, $"{key} riser {oi}", pkOptic, s => s.Box(V3(0f, MgRailY - h * 0.5f, OpticMidZ), V3(0.022f, h, 0.078f), 0.0015f));
            }
        }
        FitOptics(g, railMount, key, true);
        PaintOpticsLikeRail(key, railMount);          // (15 Dec 2026: the optics and risers in the rail's paint)

        // 3. Ammo box / soft pouch under receiver (swapped during reload)
        var mag = Node(g, "Magazine", meta.MagPivotV);
        var mPartsMag = partsMat ? Resources.Load<Mesh>($"Weapons/MG/{key}_parts_mag") : null;   // (the pouch made in code, if there is one)
        AddGpmgMesh(mag, $"{key} ammo box", mPartsMag ? mPartsMag : mMag, mPartsMag ? partsMat : mat);

        // 4. The belt, made of whole rounds in their links on this gun's own path (MgBelt.cs, 15 Dec 2026: the generated
        //    belt was one lump whose round at the box's mouth was cut in two; it is no longer drawn)
        var belt = Node(g, "Belt", Vector3.zero);
        MgBelt.Build(belt, g, mag, kind, meta);

        // 5. Right-side charging handle & bolt node (animated on rack / M240B cock-bolt-first)
        var bolt = Node(g, "Bolt", meta.BoltPosV);
        // (16 Dec 2026) a gun rebuilt from its full source (Tools/blender/gun_hd_mg5.py) has its own handle, cut out with its slide
        var mHandle = Resources.Load<Mesh>($"Weapons/MG/{key}_handle");
        if (mHandle) { AddGpmgMesh(bolt, $"{key} handle", mHandle, mat); Node(bolt, "handle", Vector3.zero); }
        else if (kind == 4) Emit(bolt, $"{key} handle", pkSight, s =>      // (16 Dec 2026) the PKP's source has only the slot's block: its hook as on the PKM, a tapered post with a rounded end
        {
            s.Cyl(V3(-0.0175f, 0f, 0f), V3(0.0120f, 0f, 0f), 0.0036f, 0.0006f, 20);
            s.Cyl(V3(-0.0030f, 0f, 0f), V3(0.0135f, 0f, 0f), 0.0050f, 0.0018f, 24);
        }, new Vector3(0.004f, 0f, 0f)).name = "handle";
        else Emit(bolt, $"{key} handle", kind == 2 ? pkOptic : pkBare, s =>      // (the MG5's handle is black, as its sights: the bare steel read chrome-white in the sun)
        {
            s.Box(V3(0.002f, 0f, 0f), V3(0.014f, 0.007f, 0.011f), 0.0012f);
            s.Box(V3(0.010f, -0.001f, 0.001f), V3(0.006f, 0.018f, 0.016f), 0.0020f);
            // (15 Dec 2026) the MG5's handle on a stem down into the slot milled in its new wall (floor 21.8 mm out): it stood
            // clear of the wall, its inner face 7 mm off the slot floor
            if (kind == 2) s.Box(V3(-0.0085f, 0.0010f, 0f), V3(0.0070f, 0.0050f, 0.0080f), 0.0008f);   // (x 22..29 mm: the slot floor to the handle)
        }, new Vector3(0.006f, 0f, 0f)).name = "handle";

        // 6. Standard named combat & sight anchors (used by ViewModel, PlayerBodyPose, WeaponController, Slings)
        // M240B Meshy scan has clean open front U-ears without the thin central pin: add crisp real-spec steel front sight post!
        if (kind == 3)
        {
            var fp = meta.FrontSightV;
            Emit(g, "m240b front post", pkOptic, s => s.Box(V3(fp.x, fp.y - 0.0052f, fp.z), V3(0.0016f, 0.0104f, 0.0022f), 0.0003f));
        }
        // (16 Dec 2026) and its own rear sight, the leaf on its foot: it folds forward under an optic as the machined ones do
        var mLeaf = Resources.Load<Mesh>($"Weapons/MG/{key}_sight");
        if (mLeaf)
        {
            var leaf = Node(cover, "cad rear sight", meta.V(meta.leafPivot, meta.SightIronV) - meta.CoverHingeV);
            if (kind != 2) Node(leaf, "fold off", Vector3.zero);       // (the M249's guarded sight is no leaf: it comes off)
            AddGpmgMesh(leaf, $"{key} rear leaf", mLeaf, mat);
            if (kind == 1) RailUnderOptic(cover, key, -meta.CoverHingeV, -0.1310f, -0.0700f, 0.0995f);
        }
        else if (HasCadSights(key)) MakeMgCadSights(g, cover, meta.CoverHingeV, key, meta.SightIronV, meta.FrontSightV);     // (the MG5: machined sights on its anchors, GunCadSights.cs)
        var o0 = Node(g, "Optic0", Vector3.zero);
        Node(o0, "Sight0", meta.SightIronV);
        Node(g, "Sight", meta.SightIronV);
        Node(g, "FrontSight", meta.FrontSightV);
        Node(g, "Muzzle", meta.MuzzleV);
        if (MgCanFits(kind)) MgCan(g, meta.MuzzleV, key);
        Node(g, "Eject", meta.EjectV);
        Node(g, "GripR", meta.GripRV);
        Node(g, "GripL", meta.GripLV);

        PkmSetOptic(g, 0);
        return g;
    }

    // ---- the machine gun's suppressor (V2 brief, 14 Dec 2026): a heavy heat-proof can (Inconel baffles) for the three
    // that take one in service - the M249, the HK MG5 and the PKP Pecheneg; none for the PKM and the M240B, whose
    // service versions carry no can (their long bursts cook a plain one: the armoury says so). 52 mm across, 200 mm out
    // past the muzzle, its rear 55 mm back over the flash hider; the "Muzzle" point goes to its front while it is on.
    public static bool MgCanFits(int kind) => kind == 1 || kind == 2 || kind == 4;
    public static bool MgQuiet => HeroRoster.MgSuppressed && MgCanFits(HeroRoster.MachineGun);
    static void MgCan(Transform g, Vector3 muzzle, string key)
    {
        Node(g, "Muzzle home", muzzle);
        const float r = 0.026f, back = 0.055f, len = back + 0.20f;
        var can = Node(g, "mg suppressor", muzzle - new Vector3(0, 0, back));
        Emit(can, $"{key} suppressor", pkOptic, s =>
        {
            s.seg = 28;
            s.Rev(0, 0, 0f, r - 0.007f, 0.006f, r - 0.006f, 0.016f, r - 0.006f, 0.024f, r, len - 0.006f, r, len, r - 0.003f);
            s.Ring(0, 0, 0.005f, r - 0.0052f, 0.014f, r - 0.0052f, 0.014f, r - 0.0062f, 0.005f, r - 0.0062f);      // the locking collar
            foreach (float z in new[] { 0.30f, 0.52f, 0.74f }) s.Ring(0, 0, len * z, r + 0.0005f, len * z + 0.005f, r + 0.0005f, len * z + 0.005f, r - 0.0001f, len * z, r - 0.0001f);
        });
        Emit(can, $"{key} suppressor bore", pkBlack, s => { s.seg = 16; s.Rev(0, 0, len - 0.0004f, 0.0060f, len + 0.0004f, 0.0060f); });
        Node(can, "can front", new Vector3(0, 0, len + 0.002f));
        can.gameObject.SetActive(false);
    }
    /// <summary>The machine gun's suppressor on or off (only where it fits), and its "Muzzle" point with it.</summary>
    public static void MgSetCan(Transform mg, bool on)
    {
        var can = mg ? Find(mg, "mg suppressor") : null; if (!can) return;
        can.gameObject.SetActive(on);
        var muzzle = Find(mg, "Muzzle"); var home = Find(mg, "Muzzle home"); var front = Find(can, "can front");
        if (muzzle && home) muzzle.position = on && front ? front.position : home.position;
    }
}
