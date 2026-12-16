using System.Collections.Generic;
using System;
using UnityEngine;

// ---------- The AK arsenal: four rifles, five stocks each (twenty shapes) ----------
//   1 = ak74    AK-74          5.45x39, 0.943 m, laminated wood furniture
//   2 = ak12    AK-12          5.45x39, 0.880 m, its own rail on the top cover, an aperture rear sight
//   3 = ak103b  AK-103 black   7.62x39, 0.943 m, black polymer furniture
//   4 = ak103g  AK-103 green   7.62x39, 0.943 m, olive furniture
// (0 = the AK-47, Resources/Guns/ak_stein, is not made here and is not touched.)
//
// ---------- and the NATO rifles (13 Dec 2026), each with its own stock only ----------
//   5 = m4a1   M4A1        5.56x45  0.838 m  30 rounds    9 = hk437  HK437       .300 BLK 0.820 m  30 rounds, short (CQB)
//   6 = hk416  HK416       5.56x45  0.900 m  30 rounds   10 = famas  FAMAS       5.56x45  0.757 m  25 rounds, bullpup
//   7 = hk417  HK417       7.62x51  0.985 m  20 rounds   11 = g36k   G36K        5.56x45  0.860 m  30 rounds
//   8 = scarh  SCAR-H      7.62x51  0.997 m  20 rounds
// Made the same way (Tools/blender/build_nato_rifles.py, Tools/weather_nato_rifles.py, Assets/Editor/NatoRiflesBuilder.cs)
// into Resources/Weapons/NATO: the same parts and the same measured points (<key>.json), the bore 61 mm up and the
// trigger at z 0.062. The charging handle is the part "bolt" where it could be cut clear of the body (the T-handle at
// the back of an AR's upper, the SCAR's on its left, the FAMAS's lever under its carrying handle); the HK437's and the
// G36K's stay on the body. Each optic stands on the rifle's own top rail (railTopY, railZ in its .json).
//
// Each is built from parts cut out of one generated model (Tools/blender/build_ak_arsenal.py, then
// Tools/weather_ak_arsenal.py and Assets/Editor/AkArsenalBuilder.cs): the body, the magazine ("Magazine": it comes
// out in the reload), the stub of the charging handle on the bolt carrier ("Bolt": it is racked) and the stock it came
// with. The stock stands on the node "StockMount" at the receiver's rear face, and any of four others can stand
// there instead - the same four on every rifle:
//
//   0 the rifle's own     1 EVO (polymer side folder)     2 tactical (slotted alloy, cheek rest)
//   3 wire folder (two steel struts on a pin through the receiver)     4 triangle folder (steel)
//
// The folders are shown unfolded (the game has no folded carry). Every point the hands and the eye need is measured
// on the finished mesh by the build and read here from <key>.json: the bore is 61 mm up and the trigger at z 0.062
// on all of them, as on every rifle of the game. Units are metres in the rifle's own space: +z to the muzzle, +y up,
// +x right.
public static partial class GunFactory
{
    public const int AkStockCount = 5;
    public static readonly string[] AkKeys = { null, "ak74", "ak12", "ak103b", "ak103g", "m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k" };
    /// <summary>Where a rifle's built files are: the AKs' folder or the NATO rifles'.</summary>
    public static string RifleDir(int rk) => rk >= RifleNato0 ? "Weapons/NATO/" : "Weapons/AK/";
    /// <summary>A rifle's key in file and picture names: "ak47", "ak74" ... "g36k".</summary>
    public static string RifleKey(int rk) => rk <= 0 || rk >= AkKeys.Length ? "ak47" : AkKeys[rk];
    /// <summary>One of the NATO rifles (5-11).</summary>
    public static bool NatoRifle(int rk) => rk >= RifleNato0 && rk < AkKeys.Length;
    /// <summary>A rifle that takes the four stocks (the AK arsenal's four): the NATO rifles keep their own.</summary>
    public static bool RifleTakesStocks(int rk) => rk >= RifleAk74 && rk <= RifleAk103G;
    public static readonly string[] AkStockKeys = { null, "ak12_evo", "tactical", "wire_fold", "triangle_fold" };

    [Serializable]
    public class AkMeta
    {
        public string key, name;
        public float length = 0.943f, zMin = -0.25f, zMax = 0.69f, boreY = 0.061f, halfWidth = 0.0165f, coverTopY = 0.102f, receiverBottomY = 0.030f, buttZ = -0.25f;
        public float handguardBottomY = 0.032f, handguardTopY = 0.107f, handguardHalf = 0.019f, gripBottomY = -0.085f, stockMountHeight = 0.05f, boltOut = 0.005f;
        public float railTopY, railZ;                                       // (the NATO rifles: the top rail's lugs and the optic's middle on it)
        public bool aperture;
        public float[] muzzle, eject, sight, frontSight, frontTipModel, frontPost, stockMount, magPivot, magRear, magFront, magBottom, boltPos, magMouth, gripL, grip, handguardZ, handguardAt, leafPivot;

        static Vector3 V(float[] a, Vector3 def) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : def;
        public Vector3 MuzzleV => V(muzzle, new Vector3(0, 0.061f, 0.69f));
        public Vector3 EjectV => V(eject, new Vector3(0.0205f, 0.081f, 0.12f));
        public Vector3 SightV => V(sight, new Vector3(0, 0.116f, 0.21f));
        public Vector3 FrontSightV => V(frontSight, new Vector3(0, 0.116f, 0.587f));
        public Vector3 StockMountV => V(stockMount, new Vector3(0, 0.05f, -0.02f));
        public Vector3 MagPivotV => V(magPivot, new Vector3(0, 0.03f, 0.156f));
        public Vector3 MagRearV => V(magRear, new Vector3(0, 0.03f, 0.119f));
        public Vector3 MagFrontV => V(magFront, new Vector3(0, 0.03f, 0.193f));
        public Vector3 MagBottomV => V(magBottom, new Vector3(0, -0.15f, 0.185f));
        public Vector3 BoltPosV => V(boltPos, new Vector3(0, 0.07f, 0.12f));
        public Vector3 GripLV => V(gripL, new Vector3(-0.03f, 0.04f, 0.32f));
        // the pistol grip where the fingers lie: its middle's z at 60 mm under the trigger line, its rake (degrees), half its depth, half its width
        public float GripZ => grip != null && grip.Length >= 4 ? grip[0] : 0.0015f;
        public float GripRake => grip != null && grip.Length >= 4 ? grip[1] : 16f;
        public float GripHalfDepth => grip != null && grip.Length >= 4 ? grip[2] : 0.020f;
        public float GripHalfWidth => grip != null && grip.Length >= 4 ? grip[3] : 0.013f;
        // the lower handguard under the support hand: its bottom on the centre line, half its width 53 mm up
        public float HandBottomY => handguardAt != null && handguardAt.Length >= 2 ? handguardAt[0] : 0.0335f;
        public float HandHalf => handguardAt != null && handguardAt.Length >= 2 ? handguardAt[1] : 0.015f;
    }

    [Serializable]
    public class AkStockMeta
    {
        public string key, name;
        public float reach = 0.235f, tangLength, tangHalfX;
        public bool pivot;
        public float[] min, max;
    }

    static readonly AkMeta[] akMeta = new AkMeta[12];
    static readonly AkStockMeta[] akStockMeta = new AkStockMeta[AkStockCount];

    /// <summary>One of the arsenal's rifles (1-4): built here, off its own model.</summary>
    public static bool ArsenalRifle(int rk) => rk >= RifleAk74 && rk < AkKeys.Length;

    public static AkMeta AkInfo(int rk)
    {
        rk = Mathf.Clamp(rk, 1, AkKeys.Length - 1);
        if (akMeta[rk] != null) return akMeta[rk];
        AkMeta m = null; var ta = Resources.Load<TextAsset>(RifleDir(rk) + AkKeys[rk]);
        if (ta && !string.IsNullOrEmpty(ta.text)) { try { m = JsonUtility.FromJson<AkMeta>(ta.text); } catch (Exception e) { Debug.LogWarning($"[ak] {AkKeys[rk]}.json: {e.Message}"); } }
        return akMeta[rk] = m ?? new AkMeta { key = AkKeys[rk] };
    }

    public static AkStockMeta AkStockInfo(int k)
    {
        k = Mathf.Clamp(k, 1, AkStockCount - 1);
        if (akStockMeta[k] != null) return akStockMeta[k];
        AkStockMeta m = null; var ta = Resources.Load<TextAsset>("Weapons/AK/stock_" + AkStockKeys[k]);
        if (ta && !string.IsNullOrEmpty(ta.text)) { try { m = JsonUtility.FromJson<AkStockMeta>(ta.text); } catch (Exception e) { Debug.LogWarning($"[ak] stock_{AkStockKeys[k]}.json: {e.Message}"); } }
        return akStockMeta[k] = m ?? new AkStockMeta { key = AkStockKeys[k] };
    }

    /// <summary>The stock on the player's rifle: his choice on a rifle of the arsenal, the rifle's own otherwise.</summary>
    public static int RifleStockOn => RifleTakesStocks(Rifle) ? Mathf.Clamp(HeroRoster.RifleStock, 0, AkStockCount - 1) : 0;
    /// <summary>The player's rifle sights through an aperture (the AK-12): the eye goes to the middle of the ring.</summary>
    public static bool RifleAperture => ArsenalRifle(Rifle) && AkInfo(Rifle).aperture;

    // One material per texture set for every rifle and stock built from it, under the name GunCamo knows a gun's own
    // painted material by ("GpmgMat_<key>": the pattern is laid over its base texture). The name is given here and not
    // read off the asset: an asset takes its file's name when first made.
    static readonly Dictionary<string, Material> akMats = new Dictionary<string, Material>();
    static Material AkMat(string key, string dir = "Weapons/AK/")
    {
        if (akMats.TryGetValue(key, out var m) && m) return m;
        var src = Resources.Load<Material>($"{dir}{key}_mat"); if (!src) return null;
        m = new Material(src) { name = "GpmgMat_" + key };
        akMats[key] = m; return m;
    }

    /// <summary>The player's rifle by its short name (the loadout's summary line).</summary>
    public static string RifleShortName => NatoRifle(Rifle) ? rifleName[Rifle] : Rifle == RifleAk74 ? "AK-74" : Rifle == RifleAk12 ? "AK-12" : Rifle >= RifleAk103B ? "AK-103" : "AK-47";
    public static string StockNameAr(int k) => k == 1 ? "أخمص EVO" : k == 2 ? "أخمص تكتيكي" : k == 3 ? "أخمص سلكي مطوي" : k == 4 ? "أخمص مثلث مطوي" : "";
    public static string StockNameEn(int k) => k == 1 ? "EVO stock" : k == 2 ? "tactical stock" : k == 3 ? "wire folding stock" : k == 4 ? "triangle folding stock" : "";

    /// <summary>The player's rifle fires a small round - the 5.45 (the AK-74, the AK-12) or the 5.56 (the M4A1, the HK416,
    /// the FAMAS, the G36K): its report is the AK-74's sharper crack. (The 7.62s and the .300 BLK keep the AK's.)</summary>
    public static bool Rifle545 => Rifle == RifleAk74 || Rifle == RifleAk12 || Rifle == RifleM4a1 || Rifle == RifleHk416 || Rifle == RifleFamas || Rifle == RifleG36k;

    /// <summary>What a rifle and six loaded magazines weigh (kg): the AK-47 as it always was (3.5 + 3); the arsenal's
    /// by their makers' figures - AK-74 3.3, AK-12 3.5, AK-103 3.4, six 5.45 magazines 2.6 and six 7.62 ones 3.0 -
    /// and the stock in place of the rifle's own: EVO +0.05, tactical +0.10, wire folder -0.25, triangle folder -0.10.</summary>
    public static float RifleKitKg(int rk, int stock)
    {
        if (!ArsenalRifle(rk)) return 3.5f + 3f;
        // the NATO rifles, empty, by their makers' figures, and six loaded magazines of each one's own: 5.56 x 30 0.49 kg,
        // 7.62x51 x 20 0.70, .300 BLK x 30 0.55, the FAMAS's 25 0.42, the G36's translucent 30 0.46
        switch (rk)
        {
            case RifleM4a1: return 3.0f + 6 * 0.49f;
            case RifleHk416: return 3.5f + 6 * 0.49f;
            case RifleHk417: return 4.4f + 6 * 0.70f;
            case RifleScarH: return 3.6f + 6 * 0.70f;
            case RifleHk437: return 3.1f + 6 * 0.55f;
            case RifleFamas: return 3.6f + 6 * 0.42f;
            case RifleG36k: return 3.3f + 6 * 0.46f;
        }
        float kg = rk == RifleAk74 ? 3.3f + 2.6f : rk == RifleAk12 ? 3.5f + 2.6f : 3.4f + 3.0f;
        return kg + (stock == 1 ? 0.05f : stock == 2 ? 0.10f : stock == 3 ? -0.25f : stock == 4 ? -0.10f : 0f);
    }

    static void AddAkMesh(Transform parent, string name, Mesh mesh, Material mat)
    {
        if (!mesh) return;
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat ? mat : mPkSteel; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>A rifle of the arsenal with its own stock on, its parts under the names every rifle of the game has
    /// (Magazine, Bolt and its handle, Muzzle, Sight, FrontSight, Eject, GripL), and the points its kit stands on
    /// (StockMount, OpticRailMount, SideMount). Null if its model is not in this copy of the game.</summary>
    static Transform AkRifle(Transform parent, int rk)
    {
        if (rk <= 0 || rk >= AkKeys.Length) return null;
        InitPkm();
        string key = AkKeys[rk]; var meta = AkInfo(rk); string dir = RifleDir(rk); bool nato = NatoRifle(rk);
        var body = Resources.Load<Mesh>($"{dir}{key}_body"); if (!body) return null;
        var mat = AkMat(key, dir);
        var g = Node(parent, rifleName[rk], Vector3.zero);
        AddAkMesh(g, key + " body", body, mat);

        var mag = Node(g, "Magazine", meta.MagPivotV);
        AddAkMesh(mag, key + " magazine", Resources.Load<Mesh>($"{dir}{key}_mag"), mat);

        // the bolt carrier's handle: the model's own is a stub 4-7 mm out of the receiver's wall - the knob the hand
        // hooks stands on it (24 mm out, tipped a little up, as the real one)
        var bolt = Node(g, "Bolt", meta.BoltPosV);
        AddAkMesh(bolt, key + " bolt", Resources.Load<Mesh>($"{dir}{key}_bolt"), mat);
        // (a NATO rifle's handle is its own part, cut off its model, or stays on the body: no knob is added)
        if (!nato) Emit(bolt, "ak handle", pkSteel, s =>
        {
            s.Cyl(V3(-0.013f, -0.0008f, 0), V3(0.006f, 0.0010f, 0), 0.0040f, 0.0006f, 12);
            s.Cyl(V3(0.004f, 0.0008f, 0), V3(0.012f, 0.0018f, 0), 0.0054f, 0.0012f, 12);
        }, new Vector3(meta.halfWidth + 0.014f, 0, 0)).name = "handle";
        if (nato)
        {
            // the hand's mark on a NATO rifle's handle: the middle of the part cut off its model (or, where the handle stays
            // on the body - the HK437, the G36K - the bolt's own point, which the build put on it)
            var hm = Resources.Load<Mesh>($"{dir}{key}_bolt");
            Node(bolt, "handle", hm && hm.vertexCount > 0 ? hm.bounds.center : Vector3.zero);
        }

        var sm = Node(g, "StockMount", meta.StockMountV);
        Node(sm, "AkKind", new Vector3(rk, 0, 0));
        AkSetStock(g, 0);

        // the front post: the generated models stand theirs 2-9 mm under their own rear sights - a steel post on the
        // model's, its tip level with the notch's shoulders (the middle of the AK-12's aperture): the line of sight
        // level with the bore, as on the real rifle
        var fp = meta.frontPost;
        // (16 Dec 2026, the rifles from their full sources, Tools/blender/gun_hd.py) a rifle that has its own rear sight as a part
        // (the M4A1, the HK437, the G36K) wears it, and the rail it came with; the sight comes off under an optic
        var ownSight = nato ? Resources.Load<Mesh>($"{dir}{key}_sight") : null;
        if (ownSight)
        {
            var os = Node(g, "cad rear sight", meta.leafPivot != null && meta.leafPivot.Length >= 3 ? new Vector3(meta.leafPivot[0], meta.leafPivot[1], meta.leafPivot[2]) : meta.SightV);
            Node(os, "fold off", Vector3.zero); AddAkMesh(os, key + " rear sight", ownSight, mat);
            if (key == "g36k") RailUnderOptic(g, key, Vector3.zero, -0.0230f, 0.0355f, 0.1458f);
        }
        else if (nato && HasCncRail(key)) MakeCncRail(g, key);              // (15 Dec 2026: the machined MIL-STD-1913 top rail in place of the generated one, GunCncRails.cs)
        if (HasCadSights(key) && !ownSight) MakeCadSights(g, key, meta, nato);      // (the five coarse ones: machined sights, GunCadSights.cs)
        else if (fp != null && fp.Length >= 3 && fp[2] - fp[1] > 0.0034f)
            Emit(g, key + " front post", pkOptic, s => s.Box(V3(0, (fp[1] + fp[2]) * 0.5f, fp[0]), V3(0.0018f, fp[2] - fp[1], 0.0022f), 0.0003f));

        Node(g, "Sight", meta.SightV);
        Node(g, "FrontSight", meta.FrontSightV);
        Node(g, "Muzzle", meta.MuzzleV);
        Node(g, "Eject", meta.EjectV);
        Node(g, "GripL", meta.GripLV);
        var (top, zc, _) = RailFor(rk);
        Node(g, "OpticRailMount", new Vector3(0, top, zc));
        Node(g, "SideMount", new Vector3(-meta.halfWidth, 0.064f, zc + 0.01f));
        return g;
    }

    // where a stock stands from the mount, and how wide it is made: the folder on its pin hangs from a point 20 mm over
    // the receiver's bottom, its struts drawn in to lie along the receiver's walls (as modelled they stood 26 mm from
    // the middle: a receiver is 33 mm across); the two with hinge blocks are a little narrower than modelled, for
    // the same reason the rifles are
    static (Vector3 at, float wide) AkStockFit(int rk, int stock)
    {
        var meta = AkInfo(rk); var sm = AkStockInfo(stock);
        if (sm.pivot) return (new Vector3(0, meta.receiverBottomY + 0.020f - meta.StockMountV.y, 0.022f), (meta.halfWidth + 0.0010f) / 0.0262f);
        return (Vector3.zero, stock == 1 ? 0.85f : stock == 2 ? 0.90f : 1f);
    }

    /// <summary>Put stock k (0: the rifle's own) on a rifle of the arsenal. The one stock it wears is the only one on
    /// it: the others are not kept hidden under it (the first-person view measures the whole gun for its butt).</summary>
    public static void AkSetStock(Transform rifle, int stock)
    {
        var sm = rifle ? Find(rifle, "StockMount") : null; var kind = sm ? Find(sm, "AkKind") : null; if (!kind) return;
        int rk = Mathf.RoundToInt(kind.localPosition.x); if (!ArsenalRifle(rk)) return;
        stock = RifleTakesStocks(rk) ? Mathf.Clamp(stock, 0, AkStockCount - 1) : 0;
        if (stock > 0 && !Resources.Load<Mesh>($"Weapons/AK/stock_{AkStockKeys[stock]}_stock")) stock = 0;
        string want = "Stock" + stock;
        for (int i = sm.childCount - 1; i >= 0; i--)
        {
            var c = sm.GetChild(i); if (c == kind || c.name == want) continue;
            c.SetParent(null, false); c.gameObject.SetActive(false); UnityEngine.Object.Destroy(c.gameObject);
        }
        if (Find(sm, want)) return;
        string key = AkKeys[rk];
        if (stock == 0)
        {
            var s0 = Node(sm, want, Vector3.zero);
            AddAkMesh(s0, key + " stock", Resources.Load<Mesh>($"{RifleDir(rk)}{key}_stock_factory"), AkMat(key, RifleDir(rk)));
            return;
        }
        var (at, wide) = AkStockFit(rk, stock);
        var sn = Node(sm, want, at); sn.localScale = new Vector3(wide, 1, 1);
        AddAkMesh(sn, "stock " + AkStockKeys[stock], Resources.Load<Mesh>($"Weapons/AK/stock_{AkStockKeys[stock]}_stock"), AkMat("stock_" + AkStockKeys[stock]));
    }

    /// <summary>The stock on a rifle now (0 its own, or not a rifle of the arsenal).</summary>
    public static int AkStockOn(Transform rifle)
    {
        var sm = rifle ? Find(rifle, "StockMount") : null; if (!sm) return 0;
        for (int i = 1; i < AkStockCount; i++) if (Find(sm, "Stock" + i)) return i;
        return 0;
    }
    // ---------- Every weapon closed from both sides (13 Dec 2026) ----------
    // A weapon is seen from inside its own outline all the time - down the ejection port, into the magazine well, past a
    // thin sheet whose other face was never modelled - and a face culled there is a hole the street shows through. Each
    // factory hands its weapon through here: every opaque lit material on it draws both of its faces. The lenses and the
    // glows (transparent) are left as they are. Once per material.
    static readonly HashSet<Material> finishedMats = new HashSet<Material>();
    static readonly List<Material> finishList = new List<Material>();
    static readonly bool oneSided = Environment.CommandLine.Contains("-gunonesided");      // (a measuring switch: what the second face costs a frame)
    public static Transform Finish(Transform root)
    {
        if (!root) return root;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            r.GetSharedMaterials(finishList);
            foreach (var m in finishList)
            {
                if (!m || !finishedMats.Add(m)) continue;
                if (!m.shader || !m.shader.name.EndsWith("/Lit")) continue;
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) continue;
                m.SetFloat("_Cull", oneSided ? 2f : 0f); m.doubleSidedGI = !oneSided;                TodFinish.Register(m);          // (15 Dec 2026: the hour's finish on it - dew at dawn, dry at noon, oil at night)
            }
        }
        return root;
    }
}
