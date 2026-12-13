using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// The combat vehicles from the owner's Meshy models (10 Dec 2026): the KPV technical, the ZU-23-2 technical and the BTR.
// Made ready by Tools/blender/prep_vehicles.py (cut into parts that move: the wheels on their axles, the gun's turning
// head and its cradle on the trunnions with the barrel levelled, the driver's door on its hinge with its window, the
// glass; the crew's places, the muzzles and the boxes rounds meet measured off the model) and vehicle_paint.py (the
// badges and the foreign markings painted out; four liveries of the technicals' paint - only the paint, through a mask:
// tyres, glass, lamps, the gun and the mud keep their own colours). Resources/Vehicles: <name>.glb, <name>.json (Unity's
// frame), <name>_base*.jpg, _normal.jpg, _ms.png. Each falls back to the drawn model if its files are not there, and
// VEH_PROCEDURAL=1 asks for the drawn ones (for comparing).
public static partial class GunFactory
{
    [Serializable] public class VBox { public string n; public float[] c; public float[] s; public Vector3 C => new Vector3(c[0], c[1], c[2]); public Vector3 S => new Vector3(s[0], s[1], s[2]); }
    [Serializable] public class VWheel { public float[] c; public float r; }
    [Serializable] public class VData { public VBox[] boxes; public VBox[] clear; public VBox[] flags; public VWheel[] wheels; public float[] bed; public int tris; }

    static readonly Dictionary<string, Material> meshyMat = new Dictionary<string, Material>();
    static readonly Dictionary<string, VData> meshyData = new Dictionary<string, VData>();
    static Material meshyDark;
    public static int MeshyBuilt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetMeshy() { meshyMat.Clear(); meshyData.Clear(); meshyDark = null; MeshyBuilt = 0; }

    public static bool MeshyWanted => Environment.GetEnvironmentVariable("VEH_PROCEDURAL") != "1";

    public static VData MeshyData(string k)
    {
        if (meshyData.TryGetValue(k, out var d)) return d;
        var ta = Resources.Load<TextAsset>("Vehicles/" + k);
        d = ta ? JsonUtility.FromJson<VData>(ta.text) : null;
        meshyData[k] = d; return d;
    }

    static Material MeshyPaint(string k, string sheet)
    {
        string key = k + "/" + sheet;
        if (meshyMat.TryGetValue(key, out var m) && m) return m;
        InitPbr();
        var a = Resources.Load<Texture2D>($"Vehicles/{k}_{sheet}"); var n = Resources.Load<Texture2D>($"Vehicles/{k}_normal"); var ms = Resources.Load<Texture2D>($"Vehicles/{k}_ms");
        m = Rp.Pbr($"{k} {sheet}", a, n, ms, Color.white, 1f, 1f);
        if (ms) { m.SetTexture("_OcclusionMap", ms); m.SetFloat("_OcclusionStrength", 0.85f); m.EnableKeyword("_OCCLUSIONMAP"); }
        meshyMat[key] = m; return m;
    }

    static Transform MeshyNode(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static Transform MeshyModel(Transform parent, string k)
    {
        if (!MeshyWanted || MeshyData(k) == null) return null;
        var src = Resources.Load<GameObject>("Vehicles/" + k); if (!src) return null;
        var inst = Object.Instantiate(src, parent, false); inst.name = k + " model";
        inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity; inst.transform.localScale = Vector3.one;
        return inst.transform;
    }

    /// <summary>Each wheel_i under a steering node of its own at its axle ("wheel L/R", as VehicleWheels looks for).</summary>
    static Transform[] MeshyWheels(Transform model)
    {
        var list = new List<Transform>();
        for (int i = 0; ; i++)
        {
            var w = MeshyNode(model, "wheel_" + i); if (!w) break;
            var pivot = new GameObject(w.localPosition.x < 0 ? "wheel L" : "wheel R").transform;
            pivot.SetParent(w.parent, false); pivot.localPosition = w.localPosition; pivot.localRotation = Quaternion.identity;
            w.SetParent(pivot, true); w.name = "spin " + i; list.Add(w);
        }
        return list.ToArray();
    }

    static void MeshyDress(Transform model, Material paint)
    {
        TechMaterials();
        if (!meshyDark) meshyDark = Rp.Lit("Cab dark", new Color(0.02f, 0.02f, 0.02f), 0f, 0.1f);
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = r.name;
            if (n.StartsWith("window") || n == "windscreen" || n == "rear window") { r.sharedMaterial = tGlass; r.shadowCastingMode = ShadowCastingMode.Off; }
            else if (n == "door_hole_L") { r.sharedMaterial = meshyDark; r.shadowCastingMode = ShadowCastingMode.Off; }
            else r.sharedMaterial = paint;
        }
    }

    /// <summary>The technical from the Meshy model into b (the body is the "pickup" node). False: not there, draw it.</summary>
    internal static bool MeshyTechnical(Transform body, int kind, TechnicalModel.Built b)
    {
        string k = b.twin23 ? "zu23" : "kpv";
        var model = MeshyModel(body, k); if (!model) return false;
        var d = MeshyData(k);
        MeshyDress(model, MeshyPaint(k, "base" + Mathf.Clamp(kind, 0, 3)));
        b.wheels = MeshyWheels(model);
        b.yaw = MeshyNode(model, "gun_yaw"); b.cradle = MeshyNode(model, "gun_cradle");
        if (b.yaw)
        {
            string sheet = "base" + Mathf.Clamp(kind, 0, 3), gk = k + "/" + sheet + "/gun";
            if (!meshyMat.TryGetValue(gk, out var gm) || !gm) { gm = new Material(MeshyPaint(k, sheet)) { name = $"{k} {sheet} gun" }; gm.SetFloat("_Cull", 0f); meshyMat[gk] = gm; }
            var paint = MeshyPaint(k, sheet);
            foreach (var r in b.yaw.GetComponentsInChildren<MeshRenderer>(true)) if (r.sharedMaterial == paint) r.sharedMaterial = gm;
        }
        b.muzzleA = MeshyNode(model, b.twin23 ? "muzzle A" : "muzzle"); b.muzzleB = b.twin23 ? MeshyNode(model, "muzzle B") : b.muzzleA;
        b.eye = MeshyNode(model, "gunner eye");
        b.gunnerSeat = MeshyNode(model, "gunner seat"); b.gunnerHandL = MeshyNode(model, "gunner hand L"); b.gunnerHandR = MeshyNode(model, "gunner hand R");
        b.gunnerFootL = MeshyNode(model, "gunner foot L"); b.gunnerFootR = MeshyNode(model, "gunner foot R");
        b.driverSeat = MeshyNode(model, "driver seat"); b.driverHandL = MeshyNode(model, "driver hand L"); b.driverHandR = MeshyNode(model, "driver hand R");
        b.driverFootL = MeshyNode(model, "driver foot L"); b.driverFootR = MeshyNode(model, "driver foot R");
        b.doorL = MeshyNode(model, "door_L"); b.doorHoleL = MeshyNode(model, "door_hole_L");
        if (b.doorHoleL) b.doorHoleL.gameObject.SetActive(false);
        b.shield = false;
        if (d.bed != null && d.bed.Length == 3) b.bedCentre = new Vector3(d.bed[0], d.bed[1], d.bed[2]);
        var clear = new List<(Vector3, Vector3)>(); if (d.clear != null) foreach (var c in d.clear) clear.Add((c.C, c.S));
        b.clearance = clear.ToArray();
        // what rounds and blasts meet, measured off the model: bonnet, the cab below the windows, roof, bed floor, walls,
        // tailgate and bulkhead (the window openings left open: a round through the glass finds the driver)
        foreach (var box in d.boxes) { if (box.n == "glasshouse") continue; var bc = body.gameObject.AddComponent<BoxCollider>(); bc.center = box.C; bc.size = box.S; }
        foreach (var w in d.wheels) { var wc = body.gameObject.AddComponent<SphereCollider>(); wc.center = new Vector3(w.c[0], w.c[1], w.c[2]); wc.radius = w.r; }
        // the KPV's double cab is a closed shell in the model: the dashboard, the wheel and the seats put in behind its glass
        if (!b.twin23)
        {
            var cab = new Cab { half = 0.76f, floor = 0.74f, belt = 1.25f, dashZ = 1.00f, seatZ = 0.30f, rearZ = -0.42f, seatH = 0.28f, seatW = 0.54f, seatX = 0.40f,
                                wheelC = new Vector3(-0.40f, 1.36f, 0.72f), wheelTilt = 30f, engineZ = float.NaN, seed = 37 };
            var parts = CabParts("meshy kpv cab", cab, false, -0.78f, true);
            CabPiece(body, "cab inside", parts.dash, CabDashMat(false));
            CabPiece(body, "steering wheel", parts.wheel, CabWheelMat(false));
            CabPiece(body, "seats", parts.seats, CabSeatMat(false));
            CabPiece(body, "cab floor", parts.shell, tDash);
        }
        MeshyBuilt++;
        return true;
    }

    /// <summary>The BTR from the Meshy model, or null (then it is drawn).</summary>
    static BtrBuilt MeshyBtr(Transform parent)
    {
        if (!MeshyWanted || MeshyData("btr") == null || !Resources.Load<GameObject>("Vehicles/btr")) return null;
        var b = new BtrBuilt();
        b.root = new GameObject("BTR-90").transform; b.root.SetParent(parent, false);
        var body = new GameObject("btr body").transform; body.SetParent(b.root, false); b.body = body;
        var model = MeshyModel(body, "btr"); var d = MeshyData("btr");
        MeshyDress(model, MeshyPaint("btr", "base"));
        b.wheels = MeshyWheels(model);
        b.turret = MeshyNode(model, "gun_yaw"); b.cradle = MeshyNode(model, "gun_cradle"); b.muzzle = MeshyNode(model, "muzzle");
        b.coax = MeshyNode(model, "btr coax muzzle"); b.eye = MeshyNode(model, "btr sight");
        b.doorL = MeshyNode(model, "btr door L"); b.doorR = MeshyNode(model, "btr door R"); b.exhaust = MeshyNode(model, "btr exhaust");
        foreach (var box in d.boxes)
        {
            if (box.n == "hull") b.hullBox = new Bounds(box.C, box.S);
            if (box.n == "turret") b.turretBox = new Bounds(box.C, box.S);
        }
        b.measured = true;
        // the Libyan flag where the model had a foreign one and the number: on each flank, ahead of the turret
        if (d.flags != null) foreach (var f in d.flags) FlagOn(body, "Libya flag " + f.n, f.C, f.S.normalized, Vector3.up, 0.42f);
        MeshyBuilt++;
        return b;
    }
}
