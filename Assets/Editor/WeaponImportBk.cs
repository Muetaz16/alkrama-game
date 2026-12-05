// Turns a BlenderKit rifle (Royalty Free: used in the game, never redistributed as a model) into a rifle the game holds.
//   1. blender -b <the .blend> --python export_parts.py -- D:/Alkarama/weapons_src/<id>.json 1 <triangle budget>
//      (every part baked with its modifiers and brought down to a triangle budget, in the .blend's coordinates)
//   2. Unity.exe -batchmode -quit -projectPath <proj> -executeMethod WeaponImportBk.Ak74   (or .Fal, or .All)
// The prefab and its meshes go to Assets/ThirdParty/BlenderKit/Resources/Guns, which git ignores (the licence does
// not allow the model in a public repository); the game finds it there with Resources.Load and falls back to the
// rifles it has when it is not there. The model's own materials (tiling scans) are not used: the parts are named so
// GunFactory dresses them in the game's own steel and polymer, with its worn edges.
// Each rifle is its own case (a Spec): how it lies in its .blend, which part is which, where its bolt or charging
// handle is and on which side, where it is placed so the hands meet it.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class WeaponImportBk
{
    const string Src = "D:/Alkarama/weapons_src", Out = "Assets/ThirdParty/BlenderKit/Resources/Guns";

    [System.Serializable] class Part { public string name; public string[] mats; public float[] pos, nor, uv; public int[] tmat; }
    [System.Serializable] class Root { public Part[] parts; }

    class Spec
    {
        public string id;
        // the .blend's rifles lie on their side: length along -Y (muzzle towards -Y), up along +X, right side along +Z.
        // gun space = (z - centreZ, x + up, -y + forward): the bore at 0.061 up and the parts where the hands are set up for
        public float centreZ, up, forward;
        public System.Func<string, string> group;      // "steel", "black" (polymer, rubber), "mag", "bolt" (moves in the reload)
        public bool magSteel;                         // the magazine in steel (the FAL's) or polymer (the AK-74's)
        public Vector3 eject, gripL; public float sightZ0, sightZ1;
        public Vector3? handle, sight;               // set by hand where the knob or the eye line is not found from the parts
        public Vector3? selector;                    // the axle of a fire selector drawn apart, so the game can turn it
        public System.Func<string, Vector3, bool> cut; // a triangle of this part, centred here (gun space), is left out
        public string note;
        // a turn about the vertical the .blend's rifle lies with (the FAL's muzzle 3 mm right of its butt): x -= yaw * z
        public float yaw;
        // a part swung about a hinge along the bore (gun space x, y of the hinge; degrees, counter-clockwise seen from the
        // muzzle): the vertices it takes
        public System.Func<string, Vector3, bool> fold; public Vector2 foldAt; public float foldDeg;
    }

    static readonly Spec Ak74Spec = new()
    {
        id = "ak74", centreZ = 0.019f, up = 0.0429f, forward = 0.208f,
        // placed so that the rear of its magazine, its bore and its pistol grip are where those of the AK-47 the hands are
        // set up for are (ak_stein: bore 0.061 up, magazine rear 0.119 forward, grip bottom -0.083) - the AKM's receiver
        // its fire selector, the long lever on the right ("Safety Lever"; modelled up, on safe), apart on its axle: the boss
        // at its rear end, 21.6 mm across, its centre 49.5 mm up and 40.5 mm forward (the plate on the left is not it)
        selector = new(0.016f, 0.0495f, 0.0405f),
        group = n => n == "Safety Lever" ? "selector" : n.StartsWith("Magazine") ? "mag" : n.StartsWith("Bolt Carrier") ? "bolt" :
                     n == "Lower Handguard" || n == "Gas Tube" || n == "Pistol Grip" || n == "Stock" || n == "Buttplate" ? "black" : "steel",
        magSteel = false, eject = new(0.0226f, 0.0808f, 0.1758f), gripL = new(-0.03f, 0.04f, 0.32f), sightZ0 = 0.40f, sightZ1 = 0.62f,
        note = "the bolt carrier with its handle on the right, reciprocating",
    };
    static readonly Spec FalSpec = new()
    {
        id = "fal", centreZ = 0.0295f, up = 0.0689f, forward = 0.217f,
        // its bore at 0.061 and its trigger where the AK's is (z 0.062): the firing hand in the same place; the handguard
        // then starts at 0.24 and the support hand at 0.31 is on it. 1.09 m over all, as the real rifle.
        // (the carrying handle apart - its polymer grip and its steel mount - so the view can put it aside when the eye
        //  is on the sights: folded beside the receiver top it is a big shape at the edge of the sight picture)
        group = n => n == "Magazine" ? "mag" : n == "Charging_Handle" ? "bolt" : n == "Carry Handle" ? "carry" : n == "Carry Handle Mount" ? "carrysteel" :
                     n == "Handguard" || n == "Buttstock" || n == "Pistol_Grip" || n == "Buttpad" ? "black" : "steel",
        magSteel = true, eject = new(0.016f, 0.075f, 0.17f), gripL = new(-0.03f, 0.06f, 0.32f), sightZ0 = 0.49f, sightZ1 = 0.53f,
        note = "the charging handle on the LEFT, non-reciprocating: it goes back on its own and springs home",
        // measured off its parts: the butt 0.9 mm left of the bore line and the muzzle 1.9 mm right - turned straight
        yaw = 0.0025f,
        // its carrying handle stood raised and leant 50 deg to the right, the grip over the right of the receiver: in
        // the first-person view a slanted arm and a big knob in the upper right, the rifle looking crooked and the sight
        // picture half covered. Folded down to the LEFT as the real one is carried: the arm (above its loop, which rises at the
        // front, z 0.213, and the rod through the grip) and the grip turned 139 deg about the hinge on top of the loop - the grip then lies level along
        // the left of the receiver top, 1 cm under the line of the sights and 2 cm over the charging handle
        fold = (n, q) => n == "Carry Handle" || (n == "Carry Handle Mount" && q.y > 0.1005f),
        foldAt = new(0.0015f, 0.099f), foldDeg = 139f,
    };

    static readonly Spec G36Spec = new()
    {
        id = "g36", centreZ = 0.0335f, up = 0.0519f, forward = 0.103f,
        // its bore at 0.061 and its trigger where the AK's is (z 0.062); 1.00 m over all, as the real rifle. Its receiver,
        // handguard, stock, grips and magazine are polymer; its glass is left out (the eye looks through the sight).
        // (its closed dual optic left out altogether: a 12 mm tube in front of the eye is no window, and the GUI ring
        //  drawn in its place shut the picture in. The game puts open sights of its own on the handle: GunFactory.G36Sights)
        group = n => n.Contains("Lens") || n.StartsWith("Dual_Optic_Sight") || n.StartsWith("Rear_Sight_Elevation_Slider") || n.StartsWith("Rear_Sight_Range_Scale") ? "skip" : n.StartsWith("Magazine") ? "mag" : n.StartsWith("Charging_Handle") ? "bolt" :
                     n == "Receiver" || n == "Handguard" || n == "Stock" || n == "Butt_Pad" || n == "Pistol_Grip" || n == "Vertical_Grip" || n == "Folding_Stock_Latch" || n == "Trigger_Housing" ? "black" : "steel",
        magSteel = false, eject = new(0.02f, 0.06f, 0.15f), gripL = new(0f, -0.03f, 0.355f), sightZ0 = 0.0f, sightZ1 = 0.1f,
        // the charging lever under the carry handle, pulled by its front end; the eye on the line of the red dot on top
        // (its lenses 171 mm up, from z 0.008 to 0.080), 7 cm behind its eyepiece at the aiming distance of 0.21
        handle = new(0f, 0.092f, 0.228f), sight = new(0f, 0.171f, 0.15f),
        note = "the charging lever on top under the carry handle, reciprocating; the support hand on the vertical foregrip",
    };

    public static void Ak74() => Run(Ak74Spec);
    public static void Fal() => Run(FalSpec);
    public static void G36() => Run(G36Spec);
    public static void All() { Run(Ak74Spec); Run(FalSpec); Run(G36Spec); }

    static void Run(Spec s)
    {
        var path = Src + "/" + s.id + ".json";
        if (!File.Exists(path)) { Debug.LogError("[weapon] " + path + " is missing: run export_parts.py on its .blend first"); EditorApplication.Exit(1); return; }
        var root = JsonUtility.FromJson<Root>(File.ReadAllText(path));
        var groups = new Dictionary<string, List<Part>>();
        foreach (var p in root.parts) { var g = s.group(p.name); if (g == "skip") continue; if (!groups.ContainsKey(g)) groups[g] = new List<Part>(); groups[g].Add(p); }
        Vector3 Map(Vector3 b) { float z = -b.y + s.forward; return new(b.z - s.centreZ - s.yaw * z, b.x + s.up, z); }
        var turn = Quaternion.AngleAxis(s.foldDeg, Vector3.forward);
        Vector3 Dir(Vector3 b) => new(b.z, b.x, -b.y);

        Directory.CreateDirectory(Out);
        var steelMat = Mat("steel_" + s.id, new Color(0.32f, 0.33f, 0.34f), 0.9f, 0.45f);
        var blackMat = Mat("black_" + s.id, new Color(0.07f, 0.07f, 0.075f), 0f, 0.3f);
        string meshPath = Out + "/" + s.id + "_meshes.asset"; AssetDatabase.DeleteAsset(meshPath);
        var holder = new Mesh { name = s.id }; AssetDatabase.CreateAsset(holder, meshPath);
        int flipped = 0;
        Mesh Make(string g, Vector3 origin, string name, bool save = true)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var weld = new Dictionary<(int, int, int, int, int, int, int, int), int>();
            int Key(float f, float sc) => Mathf.RoundToInt(f * sc);
            foreach (var p in groups[g])
                for (int c = 0; c < p.pos.Length / 3; c += 3)
                {
                    if (s.cut != null)
                    {
                        Vector3 P(int i) => Map(new Vector3(p.pos[3 * i], p.pos[3 * i + 1], p.pos[3 * i + 2]));
                        if (s.cut(p.name, (P(c) + P(c + 1) + P(c + 2)) / 3f)) continue;
                    }
                    var idx = new int[3];
                    for (int k = 0; k < 3; k++)
                    {
                        int i = c + k;
                        var pp = Map(new Vector3(p.pos[3 * i], p.pos[3 * i + 1], p.pos[3 * i + 2]));
                        var nn = Dir(new Vector3(p.nor[3 * i], p.nor[3 * i + 1], p.nor[3 * i + 2])).normalized;
                        if (s.fold != null && s.fold(p.name, pp))
                        {
                            var h = new Vector3(s.foldAt.x, s.foldAt.y, pp.z);
                            pp = h + turn * (pp - h); nn = turn * nn;
                        }
                        pp -= origin;
                        var tt = new Vector2(p.uv[2 * i], p.uv[2 * i + 1]);
                        var key = (Key(pp.x, 1e5f), Key(pp.y, 1e5f), Key(pp.z, 1e5f), Key(nn.x, 100), Key(nn.y, 100), Key(nn.z, 100), Key(tt.x, 1e4f), Key(tt.y, 1e4f));
                        if (!weld.TryGetValue(key, out int j)) { j = v.Count; weld[key] = j; v.Add(pp); n.Add(nn); uv.Add(tt); }
                        idx[k] = j;
                    }
                    // the change of handedness turns the winding round: put it back the way the normals face
                    var fn = Vector3.Cross(v[idx[1]] - v[idx[0]], v[idx[2]] - v[idx[0]]);
                    if (Vector3.Dot(fn, n[idx[0]] + n[idx[1]] + n[idx[2]]) < 0) { (idx[1], idx[2]) = (idx[2], idx[1]); flipped++; }
                    tri.AddRange(idx);
                }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateTangents(); m.RecalculateBounds();
            if (save) AssetDatabase.AddObjectToAsset(m, holder);
            return m;
        }
        var rootGo = new GameObject(s.id);
        GameObject Child(Transform parent, string name, Vector3 at) { var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = at; return go; }
        void Draw(GameObject go, Mesh m, Material mat) { go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; }

        var steel = Make("steel", Vector3.zero, s.id + "_steel"); Draw(Child(rootGo.transform, "steel", Vector3.zero), steel, steelMat);
        var black = Make("black", Vector3.zero, s.id + "_polymer"); Draw(Child(rootGo.transform, "black", Vector3.zero), black, blackMat);
        // a red-dot sight of its own (the G36's): apart, so the first-person view can put it aside once the eye is
        // on it (its 12 mm tube, 72 mm long, closed by discs where the glass sits, is no window to look through)
        if (groups.ContainsKey("optic")) Draw(Child(rootGo.transform, "optic", Vector3.zero), Make("optic", Vector3.zero, s.id + "_optic"), blackMat);
        // a carrying handle of its own (the FAL's): the view model hides it while aiming
        // the fire selector on its axle ("Selector", turned about the gun's x axis: 0 = safe, as modelled)
        if (groups.ContainsKey("selector") && s.selector is Vector3 sa)
            Draw(Child(Child(rootGo.transform, "Selector", sa).transform, "selector lever", Vector3.zero), Make("selector", sa, s.id + "_selector"), steelMat);
        if (groups.ContainsKey("carry")) Draw(Child(rootGo.transform, "carry grip", Vector3.zero), Make("carry", Vector3.zero, s.id + "_carry"), blackMat);
        if (groups.ContainsKey("carrysteel")) Draw(Child(rootGo.transform, "carry mount", Vector3.zero), Make("carrysteel", Vector3.zero, s.id + "_carry_mount"), steelMat);
        // the magazine under "Magazine", so the reload can take it out and clone it ("mag" in steel, "magazine" in polymer)
        var magNode = Child(rootGo.transform, "Magazine", Vector3.zero);
        var mag = Make("mag", Vector3.zero, s.id + "_mag"); Draw(Child(magNode.transform, s.magSteel ? "steel mag" : "magazine", Vector3.zero), mag, s.magSteel ? steelMat : blackMat);
        // the bolt (or the charging handle) that moves in the reload; its knob: the part that stands furthest out to the side
        var boltTmp = Make("bolt", Vector3.zero, "tmp", false); var bb = boltTmp.bounds; Object.DestroyImmediate(boltTmp);
        var slide = new Vector3(0, bb.center.y, bb.center.z);
        var boltMesh = Make("bolt", slide, s.id + "_bolt");
        var bv = boltMesh.vertices; bool left = bb.center.x < 0;
        float edge = left ? bv.Min(q => q.x) : bv.Max(q => q.x);
        var knob = bv.Where(q => Mathf.Abs(q.x - edge) < 0.008f).ToArray();
        var handleAt = s.handle ?? slide + new Vector3(edge + (left ? 0.004f : -0.004f), knob.Average(q => q.y), knob.Average(q => q.z));
        var bolt = Child(rootGo.transform, "Bolt", slide); Child(bolt.transform, "handle", handleAt - slide);
        Draw(Child(bolt.transform, "charging handle", Vector3.zero), boltMesh, steelMat);

        // the muzzle at the front on the bore line; the eye over the rear sight, level with the top of the front post
        var sv = steel.vertices;
        var post = sv.Where(q => q.z > s.sightZ0 && q.z < s.sightZ1 && Mathf.Abs(q.x) < 0.0025f).ToArray();
        float front = post.Length > 0 ? post.Max(q => q.y) : 0.1f;
        float muzzleZ = sv.Max(q => q.z);
        Child(rootGo.transform, "Muzzle", new Vector3(0, 0.0609f, muzzleZ));
        Child(rootGo.transform, "Sight", s.sight ?? new Vector3(0, front, 0.25f));
        Child(rootGo.transform, "Eject", s.eject);
        Child(rootGo.transform, "GripL", s.gripL);
        string prefab = Out + "/" + s.id + ".prefab"; AssetDatabase.DeleteAsset(prefab);
        PrefabUtility.SaveAsPrefabAsset(rootGo, prefab);

        var all = sv.Concat(black.vertices).ToArray();
        var prof = new System.Text.StringBuilder($"{s.id}: {s.note}\nz      minY   maxY   halfWidth   (steel + polymer, without magazine and bolt)\n");
        for (float z = -0.32f; z < 0.80f; z += 0.02f)
        {
            float lo = 9, hi = -9, wd = 0; int cnt = 0;
            foreach (var q in all) if (q.z >= z && q.z < z + 0.02f) { lo = Mathf.Min(lo, q.y); hi = Mathf.Max(hi, q.y); wd = Mathf.Max(wd, Mathf.Abs(q.x)); cnt++; }
            if (cnt > 0) prof.Append($"{z,6:F2} {lo,6:F3} {hi,6:F3} {wd,6:F3}   {cnt}\n");
        }
        var mb = mag.bounds;
        prof.Append($"magazine bounds min {mb.min:F4} max {mb.max:F4}\nbolt pivot {slide:F4} handle {handleAt:F4} ({(left ? "left" : "right")} side)\nmuzzle z {muzzleZ:F4}, front post top y {front:F4}\n");
        prof.Append($"triangles: steel {steel.triangles.Length / 3}, polymer {black.triangles.Length / 3}, magazine {mag.triangles.Length / 3}, bolt {boltMesh.triangles.Length / 3}; windings turned {flipped}\n");
        File.WriteAllText($"../unity_shots_urp/{s.id}_profile.txt", prof.ToString());
        Debug.Log($"[weapon] {s.id}.prefab written: " + prof.ToString().Split('\n').Last(l => l.StartsWith("triangles")));
        Object.DestroyImmediate(rootGo);
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string name, Color c, float metal, float smooth)
    {
        string p = Out + "/" + name + ".mat"; AssetDatabase.DeleteAsset(p);
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
        AssetDatabase.CreateAsset(m, p); return m;
    }
}
