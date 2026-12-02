// The downloaded cars (an old white sedan and a big SUV, AI-generated, re-baked by tools/rebake-car.mjs)
// in many versions: six body colours plus the original, each clean or shot up (dust, rust, bullet holes),
// and burnt-out wrecks. The body paint is found in the texture by its colour and repainted.
// CityDetail decides where cars go; this queues them and makes the GameObjects at the end.
//
// Each car is ONE closed shell with its glass, lamps and doors only painted on. That is not enough for a war:
//   - a window that is shot out has to leave an opening you can see the seats and the dashboard through
//   - a car that has burnt out has no glass and no lamps left, and has often lost doors, its bonnet or its
//     boot lid; inside it is a rusted floor, bare seat frames and a steering-wheel rim
// so the shell is taken apart here, triangle by triangle, by where each triangle sits on the car and what
// colour it was painted (every triangle has a cell of its own in the texture, with vertices of its own):
// glass in six panes, front and rear lamps, four doors, bonnet, boot lid. Intact cars get the shell without
// its glass, the six panes as objects of their own (CarDamage takes a pane away when it is shot out) and an
// interior. Wrecks are the shell less glass and lamps, less whatever that wreck has lost, with a burnt interior
// and an engine bay. The part meshes go into Models/Cars/CarParts.asset (large, git-ignored, made again by
// every LookUpgrade.War).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class RealCars
{
    const string Dir = "Assets/Benghazi/Models/Cars", TexDir = "Assets/Benghazi/Textures/Cars", MatDir = "Assets/Benghazi/Materials/Cars";
    const string PartsAsset = Dir + "/CarParts.asset";
    public static readonly Color[] Paints =
    {
        new(0.88f, 0.88f, 0.86f), new(0.62f, 0.63f, 0.64f), new(0.06f, 0.06f, 0.065f),
        new(0.45f, 0.07f, 0.06f), new(0.10f, 0.18f, 0.36f), new(0.74f, 0.67f, 0.52f),
    };
    public const int Colors = 7;                          // the six paints + the original

    // what a triangle of the shell is
    const int PBody = 0, PGlass = 1 /* ..6: windscreen, rear window, left front, left rear, right front, right rear */, PLampF = 7, PLampR = 8,
        PDoorLF = 9, PDoorLR = 10, PDoorRF = 11, PDoorRR = 12, PBonnet = 13, PBoot = 14, PWheel = 15, PUnder = 16;
    public const int Panes = 6, Lamps = 4; // Lamp 0=FL, 1=FR, 2=RL, 3=RR
    // what each kind of wreck has lost besides its glass and lamps
    static readonly int[][] WreckLost =
    {
        new int[0],                                              // 0 a complete shell
        new[] { PDoorLF },                                       // 1 driver's door gone
        new[] { PDoorRF, PDoorLR },                              // 2 two doors
        new[] { PBonnet },                                       // 3 bonnet
        new[] { PBoot, PDoorRR },                                // 4 boot lid and a door
        new[] { PBonnet, PBoot, PDoorLF, PDoorLR },              // 5 bonnet, boot lid, both doors of one side
        new[] { PDoorLF, PDoorLR, PDoorRF, PDoorRR },            // 6 all four doors
        new[] { PBonnet, PDoorRF },                              // 7 bonnet and a door
    };
    public static int Wrecks => WreckLost.Length;

    class Model
    {
        public string name; public Mesh mesh; public float scale; public Bounds b;
        public Material[,] mats;                          // [state 0/1, colour]; burnt is separate
        public Material burnt, burning;
        public Model lod;                                 // low-detail version shown from a distance
        public int[] part; public bool frontPlus; public Shape shape;
        public Mesh body; public Mesh[] panes, lamps, wrecks; public Mesh interior, interiorBurnt;
    }
    // where things are along the car, 0 = tail .. 1 = nose, from the glass that was found
    class Shape { public float sideFront, sideRear, mid, screenFront, rearGlassBack; public bool boot; }
    static Model[] models;
    static Mesh holder; static Material interiorMat, interiorBurntMat, glassMat, lampFrontMat, lampRearMat;
    public static bool Ready => models != null && models.Length > 0;
    // s: 0 fine, 1 shot up, 2 burnt out, 3 still burning.  w: which wreck
    static readonly List<(int m, Vector3 at, Quaternion rot, int c, int s, Quaternion tilt, int w)> queue = new();
    static System.Random pickRnd;

    public static void Init()
    {
        queue.Clear(); models = null; pickRnd = new System.Random(4711); burntSeen = 0;
        Directory.CreateDirectory(TexDir); Directory.CreateDirectory(MatDir);
        AssetDatabase.DeleteAsset(PartsAsset);
        holder = new Mesh { name = "CarParts" }; AssetDatabase.CreateAsset(holder, PartsAsset);
        interiorMat = Flat("CarInterior", new Color(0.46f, 0.41f, 0.35f), 0.22f);
        interiorBurntMat = Flat("CarInteriorBurnt", new Color(0.32f, 0.21f, 0.14f), 0.06f);
        glassMat = Flat("CarGlass", new Color(0.09f, 0.13f, 0.15f, 0.62f), 0.94f, metal: 0.12f, transparent: true);
        lampFrontMat = Flat("CarLampFront", new Color(0.74f, 0.77f, 0.80f, 1f), 0.95f, metal: 0.35f, transparent: false);
        lampRearMat = Flat("CarLampRear", new Color(0.62f, 0.06f, 0.05f, 1f), 0.92f, metal: 0.15f, transparent: false);
        var list = new List<Model>();
        // sedan: white / silver body; SUV: green body
        var specs = new (string name, float scale, System.Func<float, float, float, bool> paint)[]
        {
            ("sedan", 4.2f, (h, s, v) => s < 0.2f && v > 0.45f),
            ("suv", 4.2f, (h, s, v) => h > 0.14f && h < 0.52f && s > 0.05f && v > 0.04f),
        };
        foreach (var sp in specs)
        {
          Model Build(string nm, bool full)
          {
            var glb = $"{Dir}/{nm}.glb";
            var mesh = AssetDatabase.LoadAllAssetsAtPath(glb).OfType<Mesh>().FirstOrDefault();
            var atlasPath = $"{Dir}/{nm}_atlas.png";
            var ti = AssetImporter.GetAtPath(atlasPath) as TextureImporter;
            if (!mesh || !ti) { Debug.LogWarning($"[cars] missing {nm}"); return null; }
            ti.isReadable = true; ti.mipmapEnabled = false; ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
            var m = new Model { name = nm, mesh = Smooth(mesh, nm), scale = sp.scale, b = mesh.bounds, mats = new Material[2, Colors] };
            // texture rows may run either way against the UVs: keep the mask that lines up with the paint
            var half = src.GetPixels32(); int SW = src.width, HW = src.width / 2, HH = src.height / 2;
            float Score(bool[] al) { int hit = 0, tot = 0; for (int y = 0; y < HH; y++) for (int x = 0; x < HW; x++) { if (!al[y * HW + x]) continue; tot++; Color.RGBToHSV(half[(2 * y) * SW + 2 * x], out var h, out var sa, out var v); if (sp.paint(h, sa, v)) hit++; } return tot > 0 ? hit / (float)tot : 0; }
            var maskA = PaintableArea(mesh, HW, HH, false); var maskB = PaintableArea(mesh, HW, HH, true);
            float sa1 = Score(maskA), sb1 = Score(maskB); bool flip = sb1 > sa1;
            Debug.Log($"[cars] {nm} paint match: uv {sa1:F2}, flipped {sb1:F2}");
            Classify(m, src, flip, sp.paint);
            // only the white sedan needs the shape rules (its rims and glass are as light as the paint); the SUV's paint is green
            Variants(m, src, sp.paint, sp.name == "sedan" ? (flip ? maskB : maskA) : Enumerable.Repeat(true, HW * HH).ToArray(), flip);
            if (full) Parts(m);
            Debug.Log($"[cars] {nm}: {mesh.triangles.Length / 3} triangles, size {mesh.bounds.size * sp.scale}");
            return m;
          }
          var fullM = Build(sp.name, true); if (fullM == null) continue;
          fullM.lod = Build(sp.name + "_lod", false);
          list.Add(fullM);
        }
        models = list.ToArray();
        AssetDatabase.SaveAssets();
    }

    static Material Flat(string name, Color c, float smooth, float metal = 0f, bool transparent = false)
    {
        var mpath = $"{MatDir}/{name}.mat"; AssetDatabase.DeleteAsset(mpath);
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal); m.enableInstancing = true;
        m.SetFloat("_Cull", 0); m.doubleSidedGI = true;
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        AssetDatabase.CreateAsset(m, mpath); return m;
    }

    // the re-baked car has one flat normal per triangle (faceted look): average the normals of triangles that
    // meet at a point, unless they meet at a sharp edge (panel gaps, window frames stay crisp)
    static Mesh Smooth(Mesh src, string name)
    {
        var m = Object.Instantiate(src); m.name = name + "_smooth";
        var v = m.vertices; var t = m.triangles; var old = m.normals; var face = new Vector3[v.Length];
        var acc = new Dictionary<Vector3Int, Vector3>();
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 3000), Mathf.RoundToInt(p.y * 3000), Mathf.RoundToInt(p.z * 3000));
        for (int k = 0; k < t.Length; k += 3)
        {
            var fn = Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]);
            if (old.Length > 0 && Vector3.Dot(fn, old[t[k]]) < 0) fn = -fn;
            for (int c = 0; c < 3; c++)
            {
                int i = t[k + c]; face[i] = fn.normalized; var key = Key(v[i]);
                acc[key] = acc.TryGetValue(key, out var a) ? a + fn : fn;
            }
        }
        var n = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var avg = acc.TryGetValue(Key(v[i]), out var a) ? a.normalized : face[i];
            n[i] = Vector3.Angle(avg, face[i]) < 50f ? avg : face[i];
        }
        m.normals = n;
        var path = $"{Dir}/{name}_smooth.asset";
        AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ---------- taking the shell apart ----------
    // a point of the car in its own measure: x -1 left .. +1 right (seen from the driver's seat), y 0 road .. 1 roof,
    // z 0 tail .. 1 nose
    static Vector3 Norm(Model m, Vector3 p)
    {
        float x = (p.x - m.b.center.x) / (m.b.size.x * 0.5f), y = (p.y - m.b.min.y) / m.b.size.y, z = (p.z - m.b.min.z) / m.b.size.z;
        return m.frontPlus ? new Vector3(x, y, z) : new Vector3(-x, y, 1 - z);
    }
    static Vector3 Denorm(Model m, Vector3 q)
    {
        float x = m.frontPlus ? q.x : -q.x, z = m.frontPlus ? q.z : 1 - q.z;
        return new Vector3(m.b.center.x + x * m.b.size.x * 0.5f, m.b.min.y + q.y * m.b.size.y, m.b.min.z + z * m.b.size.z);
    }

    static void Classify(Model m, Texture2D src, bool flip, System.Func<float, float, float, bool> isPaint)
    {
        var mesh = m.mesh; var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles; int T = t.Length / 3;
        // which end is the nose: a fifth of the way in from it the car is lower (bonnet) than a fifth in from the tail
        float topA = 0, topB = 0;
        foreach (var p in v) { float z = (p.z - m.b.min.z) / m.b.size.z, y = (p.y - m.b.min.y) / m.b.size.y; if (z > 0.17f && z < 0.25f) topA = Mathf.Max(topA, y); if (z > 0.75f && z < 0.83f) topB = Mathf.Max(topB, y); }
        m.frontPlus = topB < topA;
        var px = src.GetPixels32(); int W = src.width, H = src.height;
        bool Painted(Vector2 q)
        {
            int x = Mathf.Clamp((int)(q.x * W), 0, W - 1), y = Mathf.Clamp((int)((flip ? 1 - q.y : q.y) * H), 0, H - 1);
            Color.RGBToHSV(px[y * W + x], out var h, out var s, out var val); return isPaint(h, s, val);
        }
        var part = new int[T]; var cen = new Vector3[T]; var nrm = new Vector3[T]; var glass = new bool[T];
        bool isSUV = m.name.StartsWith("suv");
        float beltY = isSUV ? 0.56f : 0.59f;
        for (int k = 0; k < T; k++)
        {
            Vector3 p0 = v[t[3 * k]], p1 = v[t[3 * k + 1]], p2 = v[t[3 * k + 2]];
            Vector3 midP = (p0 + p1 + p2) / 3f;
            cen[k] = Norm(m, midP);
            Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (Vector3.Dot(fn, midP - m.b.center) < 0f) fn = -fn;
            nrm[k] = new Vector3(m.frontPlus ? fn.x : -fn.x, fn.y, m.frontPlus ? fn.z : -fn.z);
            Vector2 a = uv[t[3 * k]], b = uv[t[3 * k + 1]], c = uv[t[3 * k + 2]], g = (a + b + c) / 3;
            int paint = (Painted(g) ? 1 : 0) + (Painted(Vector2.Lerp(g, a, 0.45f)) ? 1 : 0) + (Painted(Vector2.Lerp(g, b, 0.45f)) ? 1 : 0) + (Painted(Vector2.Lerp(g, c, 0.45f)) ? 1 : 0);
            Vector3 cc = cen[k], nn = nrm[k];
            float ax = Mathf.Abs(cc.x), anx = Mathf.Abs(nn.x), any = Mathf.Abs(nn.y);
            bool isRoof = cc.y > 0.905f && any > 0.72f;
            // Geometric + color greenhouse rule: captures 100% of windshield, rear window & all 4 side windows on BOTH SUV & Sedan
            // (fixes greenish reflections on SUV glass that previously left half the windshield opaque inside the body mesh!)
            bool frontScreen = !isRoof && cc.y > beltY && cc.y < 0.92f && ax < 0.78f && nn.z > 0.22f && anx < 0.48f && cc.z > (isSUV ? 0.54f : 0.52f) && cc.z < (isSUV ? 0.80f : 0.76f);
            bool rearScreen = !isRoof && cc.y > (beltY + 0.01f) && cc.y < 0.92f && ax < 0.78f && nn.z < -0.22f && anx < 0.48f && cc.z > (isSUV ? 0.01f : 0.09f) && cc.z < (isSUV ? 0.22f : 0.34f);
            bool isBPillar = Mathf.Abs(cc.z - (isSUV ? 0.44f : 0.43f)) < 0.022f && paint >= 3;
            bool sideGlass = !isRoof && !isBPillar && cc.y > (beltY + 0.01f) && cc.y < 0.90f && ax > 0.60f && anx > 0.42f && any < 0.58f && cc.z > (isSUV ? 0.06f : 0.21f) && cc.z < (isSUV ? 0.66f : 0.64f);
            bool darkGlass = !isRoof && cc.y > 0.63f && any < 0.86f && paint == 0 && cc.z > 0.05f && cc.z < 0.80f;
            glass[k] = frontScreen || rearScreen || sideGlass || darkGlass;
        }
        // the glasshouse, from the glass itself
        var gz = new List<float>(); var sz = new List<float>();
        for (int k = 0; k < T; k++) if (glass[k]) { gz.Add(cen[k].z); if (Mathf.Abs(cen[k].x) > 0.62f && Mathf.Abs(nrm[k].x) > Mathf.Abs(nrm[k].z)) sz.Add(cen[k].z); }
        gz.Sort(); sz.Sort();
        float Pct(List<float> l, float f, float dflt) => l.Count > 20 ? l[Mathf.Clamp((int)(l.Count * f), 0, l.Count - 1)] : dflt;
        var sh = new Shape { rearGlassBack = Pct(gz, 0.01f, 0.15f), screenFront = Pct(gz, 0.99f, 0.68f), sideRear = Pct(sz, 0.02f, 0.2f), sideFront = Pct(sz, 0.98f, 0.62f) };
        sh.boot = sh.rearGlassBack > 0.1f;                                            // a saloon: there is a deck behind the rear window
        // the pillar between the doors: a little behind the middle of the side glass on a saloon, further forward
        // on an estate whose side glass runs right to the tail
        sh.mid = sh.boot ? Mathf.Lerp(sh.sideRear, sh.sideFront, 0.5f) : sh.sideFront - 0.2f;
        float doorLen = sh.sideFront - sh.mid;
        for (int k = 0; k < T; k++)
        {
            Vector3 c = cen[k], n = nrm[k]; float ax = Mathf.Abs(c.x), az = Mathf.Abs(c.z * 2 - 1), anx = Mathf.Abs(n.x), any = Mathf.Abs(n.y), anz = Mathf.Abs(n.z);
            int p = PBody;
            if (c.y < 0.38f && ax > 0.5f && az > 0.38f && az < 0.85f) p = PWheel;
            else if (c.y < 0.1f) p = PUnder;
            else if (glass[k])
            {
                bool side = ax > 0.60f && anx > anz;
                p = !side ? (c.z > sh.mid ? PGlass : PGlass + 1) : PGlass + 2 + (c.x > 0 ? 2 : 0) + (c.z > sh.mid ? 0 : 1);
            }
            else if (c.z > 0.925f && c.y > 0.42f && c.y < 0.61f && ax > 0.50f && ax < 0.94f && n.z > 0.45f) p = PLampF;
            else if (c.z < 0.075f && c.y > 0.42f && c.y < 0.64f && ax > 0.50f && ax < 0.94f && n.z < -0.45f) p = PLampR;
            else if (ax > 0.78f && anx > 0.5f && c.y > 0.2f && c.y < 0.64f && c.z > sh.mid - doorLen && c.z < sh.sideFront)
                p = (c.x < 0 ? PDoorLF : PDoorRF) + (c.z > sh.mid ? 0 : 1);
            else if (c.z > sh.screenFront + 0.02f && any > 0.55f && c.y > 0.45f && ax < 0.9f) p = PBonnet;
            else if (sh.boot && c.z < sh.rearGlassBack - 0.02f && any > 0.55f && c.y > 0.5f) p = PBoot;
            else if (!sh.boot && c.z < 0.045f && c.y > 0.3f && c.y < 0.64f && ax < 0.8f && anz > 0.5f) p = PBoot;       // the lower half of a tailgate
            part[k] = p;
        }
        m.part = part; m.shape = sh;
        var count = new int[PUnder + 1]; foreach (var p in part) count[p]++;
        Debug.Log($"[cars] {m.name} taken apart (nose towards {(m.frontPlus ? "+z" : "-z")}): glass {string.Join("/", Enumerable.Range(PGlass, Panes).Select(i => count[i]))}, lamps {count[PLampF]}/{count[PLampR]}, doors {count[PDoorLF]}/{count[PDoorLR]}/{count[PDoorRF]}/{count[PDoorRR]}, bonnet {count[PBonnet]}, boot {count[PBoot]}, wheels {count[PWheel]}; side glass {sh.sideRear:F2}-{sh.sideFront:F2}, door pillar {sh.mid:F2}, windscreen to {sh.screenFront:F2}, rear glass from {sh.rearGlassBack:F2}, {(sh.boot ? "saloon" : "estate")}");
    }

    static Mesh Keep(Mesh mesh, System.Func<int, bool> keep, string name)
    {
        var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var t = mesh.triangles;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var nt = new List<int>();
        for (int k = 0; k < t.Length / 3; k++)
        {
            if (!keep(k)) continue;
            for (int c = 0; c < 3; c++) { int i = t[3 * k + c]; nt.Add(nv.Count); nv.Add(v[i]); nn.Add(n[i]); nu.Add(uv[i]); }
        }
        if (nv.Count == 0) return null;
        var o = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        o.SetVertices(nv); o.SetNormals(nn); o.SetUVs(0, nu); o.SetTriangles(nt, 0); o.RecalculateBounds();
        AssetDatabase.AddObjectToAsset(o, holder);
        return o;
    }

    static void Parts(Model m)
    {
        var p = m.part;
        var v = m.mesh.vertices; var t = m.mesh.triangles;
        bool Glass(int k) => p[k] >= PGlass && p[k] < PGlass + Panes;
        bool Lamp(int k) => p[k] == PLampF || p[k] == PLampR;
        bool LeftSide(int k) => Norm(m, (v[t[3 * k]] + v[t[3 * k + 1]] + v[t[3 * k + 2]]) / 3f).x < 0f;
        m.body = Keep(m.mesh, k => !Glass(k) && !Lamp(k), m.name + "_body");
        m.panes = new Mesh[Panes];
        for (int g = 0; g < Panes; g++) { int gg = PGlass + g; m.panes[g] = Keep(m.mesh, k => p[k] == gg, $"{m.name}_pane{g}"); }
        m.lamps = new Mesh[Lamps];
        m.lamps[0] = Keep(m.mesh, k => p[k] == PLampF && LeftSide(k), m.name + "_lampFL");
        m.lamps[1] = Keep(m.mesh, k => p[k] == PLampF && !LeftSide(k), m.name + "_lampFR");
        m.lamps[2] = Keep(m.mesh, k => p[k] == PLampR && LeftSide(k), m.name + "_lampRL");
        m.lamps[3] = Keep(m.mesh, k => p[k] == PLampR && !LeftSide(k), m.name + "_lampRR");
        m.wrecks = new Mesh[WreckLost.Length];
        for (int w = 0; w < WreckLost.Length; w++)
        {
            var lost = WreckLost[w];
            m.wrecks[w] = Keep(m.mesh, k => !Glass(k) && !Lamp(k) && System.Array.IndexOf(lost, p[k]) < 0, $"{m.name}_wreck{w}");
        }
        m.interior = Interior(m, false); m.interiorBurnt = Interior(m, true);
    }

    // ---------- what is inside ----------
    // Seats, dashboard, steering wheel and floor, built from plain blocks in the car's own measure. In a car that
    // still has its trim: dark cloth and plastic, door cards, a roof lining. In a burnt one nothing soft is left:
    // a rusted floor, seat frames, the wheel rim on its column, the bare bulkhead, the engine and the boot floor.
    static Mesh Interior(Model m, bool burnt)
    {
        var sh = m.shape; var V = new List<Vector3>(); var N = new List<Vector3>(); var Tn = new List<int>();
        // a block between two corners, optionally leant back about its foot (degrees) - all in the car's measure
        void Block(Vector3 a, Vector3 b, float lean = 0)
        {
            Vector3 mn = Vector3.Min(a, b), mx = Vector3.Max(a, b);
            var foot = new Vector3((mn.x + mx.x) / 2, mn.y, (mn.z + mx.z) / 2);
            // lean is worked out in real proportions (the measure is squashed: a car is far longer than it is tall)
            float ky = m.b.size.y, kz = m.b.size.z;
            Vector3 P(float x, float y, float z)
            {
                var q = new Vector3(x, y, z);
                if (lean != 0)
                {
                    float dy = (y - foot.y) * ky, dz = (z - foot.z) * kz, r = lean * Mathf.Deg2Rad;
                    q.y = foot.y + (dy * Mathf.Cos(r) + dz * Mathf.Sin(r)) / ky; q.z = foot.z + (-dy * Mathf.Sin(r) + dz * Mathf.Cos(r)) / kz;
                }
                return Denorm(m, q);
            }
            var c = new[] { P(mn.x, mn.y, mn.z), P(mx.x, mn.y, mn.z), P(mx.x, mx.y, mn.z), P(mn.x, mx.y, mn.z), P(mn.x, mn.y, mx.z), P(mx.x, mn.y, mx.z), P(mx.x, mx.y, mx.z), P(mn.x, mx.y, mx.z) };
            var faces = new[] { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 } };
            foreach (var f in faces)
            {
                var nrm = Vector3.Cross(c[f[1]] - c[f[0]], c[f[2]] - c[f[0]]).normalized; int i0 = V.Count;
                for (int i = 0; i < 4; i++) { V.Add(c[f[i]]); N.Add(nrm); }
                Tn.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
            }
        }
        float back = sh.sideRear + 0.025f, wall = sh.sideFront + 0.035f;          // rear of the cabin, the bulkhead
        float floor = 0.22f, belt = 0.61f, w = 0.62f;                             // tucked cleanly inside curved SUV & Sedan door panels (zero side-door bleed!)
        float seatF = Mathf.Lerp(sh.mid, sh.sideFront, 0.42f), seatR = sh.mid - (sh.sideFront - sh.mid) * 0.72f;
        seatR = Mathf.Max(seatR, back + 0.07f);
        float T = burnt ? 0.004f : 0.012f;
        Block(new Vector3(-w, floor - T, back - 0.02f), new Vector3(w, floor + T, wall));                              // floor
        Block(new Vector3(-w, floor, wall - 0.004f), new Vector3(w, belt, wall + 0.004f));                               // bulkhead
        if (!burnt)
        {
            Block(new Vector3(-w - 0.01f, floor, back), new Vector3(-w + 0.02f, belt - 0.01f, wall));                     // door cards
            Block(new Vector3(w - 0.02f, floor, back), new Vector3(w + 0.01f, belt - 0.01f, wall));
            Block(new Vector3(-0.6f, 0.905f, sh.mid - 0.16f), new Vector3(0.6f, 0.915f, sh.sideFront - 0.05f));           // roof lining
            Block(new Vector3(-w, 0.5f, wall - 0.075f), new Vector3(w, belt, wall));                                      // dashboard
            Block(new Vector3(-w, 0.36f, wall - 0.04f), new Vector3(w, 0.5f, wall));
            Block(new Vector3(-0.1f, floor, seatF - 0.07f), new Vector3(0.1f, 0.34f, wall - 0.03f));                      // tunnel and console
        }
        else Block(new Vector3(-w, 0.55f, wall - 0.03f), new Vector3(w, 0.59f, wall - 0.015f));                           // the dashboard's cross-beam
        // steering wheel (left-hand drive): the rim as a ring of short blocks, on its column
        {
            float sx = -0.4f, sy = 0.61f, szz = wall - 0.105f; int seg = 12;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / seg; float rx = 0.2f, ry = 0.115f;
                var cc = new Vector3(sx + Mathf.Cos(a0) * rx, sy + Mathf.Sin(a0) * ry, szz + Mathf.Sin(a0) * 0.012f);
                Block(cc - new Vector3(0.06f, 0.016f, 0.004f), cc + new Vector3(0.06f, 0.016f, 0.004f));
            }
            Block(new Vector3(sx - 0.03f, sy - 0.02f, szz), new Vector3(sx + 0.03f, sy + 0.02f, wall - 0.02f));
            if (!burnt) Block(new Vector3(sx - 0.19f, sy - 0.012f, szz - 0.002f), new Vector3(sx + 0.19f, sy + 0.012f, szz + 0.004f));      // the spoke
        }
        // seats: cushion, backrest, head restraint - or the bare frames of them
        void Seat(float x0, float x1, float z, bool bench, float lean)
        {
            float len = bench ? 0.105f : 0.1f;
            if (!burnt)
            {
                Block(new Vector3(x0, floor, z - len / 2), new Vector3(x1, 0.37f, z + len / 2));
                Block(new Vector3(x0, 0.36f, z - len / 2 - 0.028f), new Vector3(x1, 0.74f, z - len / 2 + 0.004f), lean);
                if (!bench) Block(new Vector3(Mathf.Lerp(x0, x1, 0.25f), 0.75f, z - len / 2 - 0.06f), new Vector3(Mathf.Lerp(x0, x1, 0.75f), 0.84f, z - len / 2 - 0.04f));
            }
            else
            {
                // frame: two runners, a pan of springs, and the backrest hoop - leant, some fallen right back
                Block(new Vector3(x0, floor, z - len / 2), new Vector3(x0 + 0.03f, 0.29f, z + len / 2));
                Block(new Vector3(x1 - 0.03f, floor, z - len / 2), new Vector3(x1, 0.29f, z + len / 2));
                Block(new Vector3(x0, 0.28f, z - len / 2), new Vector3(x1, 0.295f, z + len / 2));
                Block(new Vector3(x0, 0.29f, z - len / 2 - 0.006f), new Vector3(x0 + 0.03f, 0.7f, z - len / 2 + 0.004f), lean);
                Block(new Vector3(x1 - 0.03f, 0.29f, z - len / 2 - 0.006f), new Vector3(x1, 0.7f, z - len / 2 + 0.004f), lean);
                Block(new Vector3(x0, 0.66f, z - len / 2 - 0.006f), new Vector3(x1, 0.7f, z - len / 2 + 0.004f), lean);
                Block(new Vector3(x0, 0.45f, z - len / 2 - 0.004f), new Vector3(x1, 0.47f, z - len / 2 + 0.002f), lean);
            }
        }
        Seat(-0.56f, -0.11f, seatF, false, burnt ? 24 : 14); Seat(0.11f, 0.56f, seatF, false, burnt ? 52 : 14);
        Seat(-0.58f, 0.58f, seatR, true, burnt ? 20 : 16);
        if (!burnt && sh.boot) Block(new Vector3(-w, belt - 0.02f, back - 0.02f), new Vector3(w, belt, seatR - 0.05f));      // parcel shelf
        if (burnt)
        {
            // under the bonnet: block, radiator panel, battery tray; in the boot: the floor
            float nose = 0.95f;
            Block(new Vector3(-0.42f, 0.27f, wall + 0.05f), new Vector3(0.42f, 0.5f, nose - 0.09f));
            Block(new Vector3(-0.3f, 0.5f, wall + 0.08f), new Vector3(0.3f, 0.55f, nose - 0.13f));
            Block(new Vector3(-0.8f, 0.3f, nose - 0.02f), new Vector3(0.8f, 0.55f, nose - 0.008f));
            Block(new Vector3(0.5f, 0.4f, wall + 0.03f), new Vector3(0.74f, 0.52f, wall + 0.085f));
            Block(new Vector3(-0.85f, 0.22f, wall + 0.01f), new Vector3(0.85f, 0.26f, nose - 0.01f));
            if (sh.boot) Block(new Vector3(-0.8f, 0.3f, 0.03f), new Vector3(0.8f, 0.32f, back - 0.03f));
        }
        var o = new Mesh { name = m.name + (burnt ? "_inside_burnt" : "_inside") };
        o.SetVertices(V); o.SetNormals(N); o.SetTriangles(Tn, 0); o.RecalculateBounds();
        AssetDatabase.AddObjectToAsset(o, holder);
        return o;
    }

    // ---------- texture variants ----------
    // which texture pixels belong to the body (not tyres / rims, windows, underside): decided per triangle from
    // where it sits on the car, then marked in the atlas
    static bool[] PaintableArea(Mesh mesh, int W, int H, bool flipV)
    {
        var allow = new bool[W * H];
        var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles; var b = mesh.bounds;
        for (int k = 0; k < t.Length; k += 3)
        {
            Vector3 p0 = v[t[k]], p1 = v[t[k + 1]], p2 = v[t[k + 2]], c = (p0 + p1 + p2) / 3, n = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            float hy = (c.y - b.min.y) / b.size.y, ax = Mathf.Abs(c.x - b.center.x) / (b.size.x / 2), az = Mathf.Abs(c.z - b.center.z) / (b.size.z / 2);
            bool wheel = hy < 0.38f && ax > 0.5f && az > 0.38f && az < 0.85f;
            bool glass = hy > 0.64f && Mathf.Abs(n.y) < 0.7f;
            bool under = hy < 0.1f;
            if (wheel || glass || under) continue;
            Vector2 U(Vector2 q) => new Vector2(q.x * W, (flipV ? 1 - q.y : q.y) * H);
            Vector2 a = U(uv[t[k]]), bb = U(uv[t[k + 1]]), cc = U(uv[t[k + 2]]);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, bb.x, cc.x) - 1)), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(a.x, bb.x, cc.x) + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, bb.y, cc.y) - 1)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(a.y, bb.y, cc.y) + 1));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) allow[y * W + x] = true;
        }
        return allow;
    }

    // For every pixel of the texture: where on the car it is (in the car's measure), which part it belongs to and
    // how far its triangle faces up. A pattern painted from these runs across the panels as it would on the real
    // thing; painted straight into the texture it would come out as confetti, one scrap per triangle.
    static void Where(Model m, int W, int H, bool flip, out Vector3[] pos, out int[] part, out float[] upward)
    {
        pos = new Vector3[W * H]; part = new int[W * H]; upward = new float[W * H]; var sure = new bool[W * H];
        for (int i = 0; i < part.Length; i++) part[i] = -1;
        var v = m.mesh.vertices; var uv = m.mesh.uv; var t = m.mesh.triangles;
        for (int k = 0; k < t.Length / 3; k++)
        {
            Vector3 p0 = Norm(m, v[t[3 * k]]), p1 = Norm(m, v[t[3 * k + 1]]), p2 = Norm(m, v[t[3 * k + 2]]);
            float up = Mathf.Abs(Vector3.Cross(v[t[3 * k + 1]] - v[t[3 * k]], v[t[3 * k + 2]] - v[t[3 * k]]).normalized.y);
            Vector2 U(Vector2 q) => new Vector2(q.x * W, (flip ? 1 - q.y : q.y) * H);
            Vector2 a = U(uv[t[3 * k]]), b = U(uv[t[3 * k + 1]]), c = U(uv[t[3 * k + 2]]);
            float den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y); if (Mathf.Abs(den) < 1e-6f) continue;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x) - 1)), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x) + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y) - 1)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y) + 1));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float w0 = ((b.y - c.y) * (px - c.x) + (c.x - b.x) * (py - c.y)) / den, w1 = ((c.y - a.y) * (px - c.x) + (a.x - c.x) * (py - c.y)) / den, w2 = 1 - w0 - w1;
                bool inside = w0 > -0.02f && w1 > -0.02f && w2 > -0.02f; int i = y * W + x;
                if (!inside && (sure[i] || part[i] >= 0)) continue;
                if (inside) sure[i] = true;
                w0 = Mathf.Clamp01(w0); w1 = Mathf.Clamp01(w1); w2 = Mathf.Clamp01(w2); float s = w0 + w1 + w2; if (s < 1e-5f) continue;
                pos[i] = (p0 * w0 + p1 * w1 + p2 * w2) / s; part[i] = m.part[k]; upward[i] = up;
            }
        }
    }

    static void Variants(Model m, Texture2D src, System.Func<float, float, float, bool> isPaint, bool[] allow, bool flip)
    {
        int W = src.width / 2, H = src.height / 2;              // 1024: plenty for a car, no mip-maps (atlas cells)
        var s = src.GetPixels32(); int SW = src.width;
        var baseC = new Color[W * H]; var hsv = new Vector3[W * H]; var mask = new bool[W * H];
        var vals = new List<float>();
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            Color c = (Color)s[(2 * y) * SW + 2 * x] + (Color)s[(2 * y) * SW + 2 * x + 1] + (Color)s[(2 * y + 1) * SW + 2 * x] + (Color)s[(2 * y + 1) * SW + 2 * x + 1];
            c /= 4; c.a = 1; int i = y * W + x; baseC[i] = c;
            Color.RGBToHSV(c, out var h, out var sa, out var v); hsv[i] = new Vector3(h, sa, v);
            if (allow[i] && isPaint(h, sa, v)) { mask[i] = true; vals.Add(v); }
        }
        vals.Sort(); float refV = vals.Count > 0 ? vals[vals.Count / 2] : 0.7f;
        var rnd = new System.Random(m.name.Length * 31);
        Where(m, W, H, flip, out var pos, out var part, out var upward);
        for (int state = 0; state < 2; state++)
            for (int c = 0; c < Colors; c++)
            {
                var px = new Color[W * H];
                for (int i = 0; i < px.Length; i++)
                {
                    var o = baseC[i];
                    if (c < Paints.Length && mask[i]) { float k = Mathf.Clamp(hsv[i].z / refV, 0.3f, 1.25f); o = Paints[c] * k; o.a = 1; }
                    if (state == 1)
                    {
                        // worked out from where the pixel is on the car, so it lies across the panels as dirt does
                        var q = pos[i]; var w3 = new Vector3(q.x * 0.95f, q.y * 1.5f, q.z * 4.1f);
                        float n1 = Noise3(w3 * 3.2f, 1 + c), n2 = Noise3(w3 * 7.5f, 7 + c), n3 = Noise3(w3 * 30f, 9 + c);
                        float low = Mathf.InverseLerp(0.6f, 0.15f, q.y);                                      // road dirt thrown up the sills and doors
                        o = Color.Lerp(o, new Color(0.52f, 0.46f, 0.36f), Mathf.Clamp01(0.1f + 0.28f * n1 * n1 + 0.3f * low * n2 + 0.12f * upward[i]));           // dust
                        if (mask[i] && n2 * 0.75f + n3 * 0.25f > 0.66f && q.y < 0.7f) o = Color.Lerp(o, new Color(0.36f, 0.17f, 0.07f), Mathf.Clamp01((n2 * 0.75f + n3 * 0.25f - 0.66f) * 5));   // rust where paint chipped
                    }
                    px[i] = o;
                }
                if (state == 1) Holes(px, W, H, rnd, 140);
                m.mats[state, c] = Save($"{m.name}_{(state == 0 ? "clean" : "shot")}_{c}", px, W, H, state == 0 ? 0.62f : 0.3f, state == 0 ? 0.25f : 0.1f);
            }

        // Burnt out. Not black: a car that has burnt right out has no paint and no soot left on most of it. The
        // fire takes the paint to white ash and leaves the steel bare, and bare steel rusts within days - so the
        // shell is pale grey-white where it burnt hottest (roof, bonnet, the tops of the wings), orange and tan
        // rust over the rest, dark brown low down, and black only where things smouldered: over the wheel arches
        // (the tyres), round the window and lamp openings, underneath. The tyres are gone; the rims are scaled steel.
        Color ash = new(0.62f, 0.6f, 0.56f), tan = new(0.56f, 0.4f, 0.27f), rust = new(0.44f, 0.22f, 0.1f), brown = new(0.19f, 0.105f, 0.065f), soot = new(0.04f, 0.038f, 0.036f);
        Color Shell(Vector3 q, float up, float bias)
        {
            Vector3 w = new Vector3(q.x * 0.95f, q.y * 1.5f, q.z * 4.1f);                    // roughly metres
            float big = Noise3(w * 2.1f, 11), mid = Noise3(w * 5.5f, 12), fine = Noise3(w * 34f, 13), streak = Noise3(new Vector3(w.x * 9f, w.y * 1.2f, w.z * 9f), 14);
            float t = big * 0.62f + mid * 0.38f + bias;
            t += Mathf.Lerp(-0.06f, 0.16f, up) + Mathf.Lerp(-0.08f, 0.07f, Mathf.InverseLerp(0.2f, 0.9f, q.y));     // tops bleached, sills rusted dark
            // black over the wheel arches, where the tyres burnt
            float az = Mathf.Abs(q.z * 2 - 1); if (Mathf.Abs(q.x) > 0.7f && q.y < 0.56f && az > 0.34f && az < 0.9f) t -= 0.3f * Mathf.InverseLerp(0.56f, 0.4f, q.y) * (0.6f + 0.4f * streak);
            // and running up from the window sills, where the trim smouldered
            if (q.y > 0.6f && q.y < 0.72f) t -= 0.12f * streak;
            Color c = t < 0.3f ? Color.Lerp(soot, brown, Mathf.InverseLerp(0.12f, 0.3f, t))
                    : t < 0.46f ? Color.Lerp(brown, rust, Mathf.InverseLerp(0.3f, 0.46f, t))
                    : t < 0.6f ? Color.Lerp(rust, tan, Mathf.InverseLerp(0.46f, 0.6f, t))
                    : Color.Lerp(tan, ash, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.6f, 0.76f, t)));
            c *= 0.84f + 0.3f * fine;                                                          // scale and flaking, close to
            if (streak > 0.72f && q.y < 0.62f) c = Color.Lerp(c, rust * 0.8f, (streak - 0.72f) * 2.2f);          // rust runs down the panels
            return c;
        }
        for (int v2 = 0; v2 < 2; v2++)
        {
            // v2 0: burnt right out.  1: still burning - the paint is going, black with fresh soot, little rust yet
            var b = new Color[W * H];
            for (int i = 0; i < b.Length; i++)
            {
                Color c; int p = part[i]; var q = pos[i];
                if (p < 0) c = brown;
                else if (p >= PGlass && p < PGlass + Panes || p == PLampF || p == PLampR) c = new Color(0.012f, 0.012f, 0.012f);      // the far-off model: openings
                else if (p == PWheel)
                {
                    // rim and the wire of the tyre: dark scaled steel, ash where the rubber lay
                    float f = Noise3(new Vector3(q.x * 3, q.y * 30, q.z * 60), 21);
                    c = Color.Lerp(new Color(0.09f, 0.08f, 0.075f), new Color(0.36f, 0.3f, 0.26f), f * f);
                    if (q.y < 0.07f) c = Color.Lerp(c, ash * 0.8f, 0.5f);
                }
                else if (p == PUnder) c = Color.Lerp(soot, brown, 0.4f);
                else
                {
                    c = Shell(q, upward[i], v2 == 0 ? 0f : -0.3f);
                    if (v2 == 1 && mask[i] && Noise3(Vector3.Scale(q, new Vector3(3, 4, 12)), 31) > 0.62f) c = Color.Lerp(c, baseC[i] * 0.45f, 0.5f);      // paint not yet burnt off
                }
                // the panel gaps and the shading the car was painted with still show a little
                float k = mask[i] ? Mathf.Clamp(hsv[i].z / refV, 0.55f, 1.12f) : Mathf.Lerp(0.8f, 1f, hsv[i].z);
                c *= Mathf.Lerp(1f, k, 0.6f); c.a = 1; b[i] = c;
            }
            var mat = Save($"{m.name}_{(v2 == 0 ? "burnt" : "burning")}", b, W, H, 0.06f, 0f);
            if (v2 == 0) m.burnt = mat; else m.burning = mat;
        }
    }

    // bullet holes: dark core, bright bare-metal ring
    static void Holes(Color[] px, int W, int H, System.Random rnd, int count)
    {
        for (int k = 0; k < count; k++)
        {
            int cx = rnd.Next(W), cy = rnd.Next(H); float r = 1.2f + (float)rnd.NextDouble() * 1.4f;
            for (int y = cy - 4; y <= cy + 4; y++) for (int x = cx - 4; x <= cx + 4; x++)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) continue;
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (d < r) px[y * W + x] = new Color(0.02f, 0.02f, 0.02f, 1);
                else if (d < r + 1.3f) px[y * W + x] = Color.Lerp(px[y * W + x], new Color(0.62f, 0.62f, 0.6f, 1), 0.7f);
            }
        }
    }

    static Material Save(string name, Color[] px, int W, int H, float smooth, float metal)
    {
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false); tex.SetPixels(px); tex.Apply();
        var path = $"{TexDir}/{name}.png";
        File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 1024; ti.anisoLevel = 1;
        ti.SaveAndReimport();
        var mpath = $"{MatDir}/{name}.mat";
        AssetDatabase.DeleteAsset(mpath);
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        m.enableInstancing = true;
        m.SetFloat("_Cull", 0); m.doubleSidedGI = true;         // a few simplified triangles face inwards
        AssetDatabase.CreateAsset(m, mpath);
        return m;
    }

    static float Noise(int x, int y, int cell, int seed)
    {
        float fx = x / (float)cell, fy = y / (float)cell; int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
        float Hh(int a, int b) { uint h = (uint)(a * 374761393 + b * 668265263 + seed * 2246822519); h = (h ^ (h >> 13)) * 1274126177; return (h & 0xffff) / 65535f; }
        float sx = fx - ix, sy = fy - iy; sx = sx * sx * (3 - 2 * sx); sy = sy * sy * (3 - 2 * sy);
        return Mathf.Lerp(Mathf.Lerp(Hh(ix, iy), Hh(ix + 1, iy), sx), Mathf.Lerp(Hh(ix, iy + 1), Hh(ix + 1, iy + 1), sx), sy);
    }

    // the same, through space
    static float Noise3(Vector3 p, int seed)
    {
        int ix = Mathf.FloorToInt(p.x), iy = Mathf.FloorToInt(p.y), iz = Mathf.FloorToInt(p.z);
        float Hh(int a, int b, int c) { uint h = (uint)(a * 374761393 + b * 668265263 + c * 1440662683 + seed * 2246822519); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return (h & 0xffff) / 65535f; }
        float sx = p.x - ix, sy = p.y - iy, sz = p.z - iz; sx = sx * sx * (3 - 2 * sx); sy = sy * sy * (3 - 2 * sy); sz = sz * sz * (3 - 2 * sz);
        float L(int dz) => Mathf.Lerp(Mathf.Lerp(Hh(ix, iy, iz + dz), Hh(ix + 1, iy, iz + dz), sx), Mathf.Lerp(Hh(ix, iy + 1, iz + dz), Hh(ix + 1, iy + 1, iz + dz), sx), sy);
        return Mathf.Lerp(L(0), L(1), sz);
    }

    // ---------- placing ----------
    public static int ModelCount => models?.Length ?? 0;

    public static void Queue(int model, Vector3 at, Quaternion rot, int state, System.Random rnd)
    {
        float r1 = (float)rnd.NextDouble(), r2 = (float)rnd.NextDouble();
        var tilt = state == 2 ? Quaternion.Euler((r1 - 0.5f) * 5, 0, (r2 - 0.5f) * 6)          // burnt: sitting on the rims
                 : state == 1 && r1 < 0.5f ? Quaternion.Euler(r2 < 0.5f ? 1.5f : -1.5f, 0, r1 < 0.25f ? -2.5f : 2.5f)   // flat tyre
                 : Quaternion.identity;
        int colour = rnd.Next(Colors);
        // which wreck, and whether it is still alight: a generator of its own, so the city's random sequence is as it was
        int wreck = 0;
        if (state == 2)
        {
            wreck = burntSeen % WreckLost.Length; burntSeen++;                        // every kind turns up, in turn
            if (pickRnd.NextDouble() < 0.5) wreck = pickRnd.Next(WreckLost.Length);
            if (burntSeen % 6 == 3) { state = 3; wreck = pickRnd.Next(2); }           // about one in six still burning: glass gone, panels still on
        }
        queue.Add((model, at, rot, colour, state, tilt, wreck));
    }
    static int burntSeen;

    public static void Spawn(Transform root)
    {
        if (!Ready || queue.Count == 0) return;
        var holderT = new GameObject("Cars").transform; holderT.SetParent(root, false);
        var kinds = new int[WreckLost.Length]; int alight = 0;
        foreach (var q in queue)
        {
            var m = models[q.m]; bool wreck = q.s >= 2;
            var go = new GameObject($"{m.name} {(q.s == 3 ? "burnt burning" : q.s == 2 ? $"burnt wreck{q.w}" : q.s == 1 ? "shot" : "")}");
            go.transform.SetParent(holderT, false);
            float sink = wreck ? 0.14f : 0f;
            go.transform.SetPositionAndRotation(q.at + Vector3.down * sink, q.rot * q.tilt);
            go.transform.localScale = Vector3.one * m.scale * (wreck ? 0.985f : 1f);
            var bodyMat = q.s == 3 ? m.burning : q.s == 2 ? m.burnt : m.mats[q.s, q.c];
            // full detail only when you are close; a 2 000-triangle version further off; nothing when tiny on screen
            Renderer Part(Mesh mesh, Material mat, string nm2)
            {
                var c = new GameObject(nm2); c.transform.SetParent(go.transform, false);
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = c.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                return mr;
            }
            var near = new List<Renderer>();
            var shell = wreck ? m.wrecks[q.w] : m.body;
            near.Add(Part(shell, bodyMat, "LOD0"));
            if (!wreck)
            {
                for (int g = 0; g < Panes; g++)
                    if (m.panes[g])
                    {
                        var pr = Part(m.panes[g], glassMat, $"Pane {g}");
                        pr.shadowCastingMode = ShadowCastingMode.Off;
                        pr.gameObject.layer = 0;
                        pr.gameObject.AddComponent<MeshCollider>().sharedMesh = m.panes[g];
                        near.Add(pr);
                    }
                for (int l = 0; l < Lamps; l++)
                    if (m.lamps != null && m.lamps[l])
                    {
                        var lr = Part(m.lamps[l], l < 2 ? lampFrontMat : lampRearMat, $"Lamp {l}");
                        lr.gameObject.layer = 0;
                        lr.gameObject.AddComponent<MeshCollider>().sharedMesh = m.lamps[l];
                        near.Add(lr);
                    }
            }
            var inside = Part(wreck ? m.interiorBurnt : m.interior, wreck ? interiorBurntMat : interiorMat, "Inside");
            inside.shadowCastingMode = ShadowCastingMode.Off; near.Add(inside);
            // Physical collider on seats, dashboard and steering wheel so bullets passing through shattered glass can hole and damage them
            var insideCol = inside.gameObject.AddComponent<MeshCollider>();
            insideCol.sharedMesh = wreck ? m.interiorBurnt : m.interior;
            // what a round meets: the bodywork mesh (panes and lamps carry their own exact colliders so shattering removes them cleanly!)
            go.AddComponent<MeshFilter>().sharedMesh = shell;
            var lg = go.AddComponent<LODGroup>();
            if (m.lod != null)
            {
                var far = Part(m.lod.mesh, q.s == 3 ? m.lod.burning : q.s == 2 ? m.lod.burnt : m.lod.mats[q.s, q.c], "LOD1");
                lg.SetLODs(new[] { new LOD(0.11f, near.ToArray()), new LOD(0.014f, new[] { far }) });
            }
            else lg.SetLODs(new[] { new LOD(0.014f, near.ToArray()) });
            lg.RecalculateBounds();
            var bc = go.AddComponent<BoxCollider>(); bc.center = m.b.center; bc.size = m.b.size * 0.96f;
            if (q.s == 3) { go.AddComponent<CarFire>(); alight++; }
            else if (q.s == 2) kinds[q.w]++;
        }
        Debug.Log($"[cars] placed {queue.Count} real cars: {queue.Count(q => q.s == 0)} sound, {queue.Count(q => q.s == 1)} shot up, {kinds.Sum()} burnt out (by kind of wreck: {string.Join(", ", kinds)}), {alight} still burning");
    }

    // Upgrades all existing parked cars already in Corniche.unity with the cleanly-separated body, translucent Pane 0..5 + MeshColliders,
    // shatterable Lamp 0..3 + MeshColliders, and Inside + MeshCollider — keeping each car's exact transform & paint!
    public static int UpgradeSceneCars()
    {
        Transform holder = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == "Cars" && t.childCount > 0 && t.GetChild(0).GetComponent<LODGroup>()) { holder = t; break; }
        if (!holder) { Debug.LogError("[cars] no Cars holder found in scene"); return 0; }

        // Capture existing material names BEFORE Init() deletes & regenerates the car material assets (prevents missing/magenta materials!)
        var savedMatNames = new Dictionary<Transform, (string lod0, string lod1)>();
        foreach (Transform car in holder)
        {
            var l0 = car.Find("LOD0"); var l1 = car.Find("LOD1");
            string n0 = l0 && l0.TryGetComponent<MeshRenderer>(out var r0) && r0.sharedMaterial ? r0.sharedMaterial.name : null;
            string n1 = l1 && l1.TryGetComponent<MeshRenderer>(out var r1) && r1.sharedMaterial ? r1.sharedMaterial.name : null;
            savedMatNames[car] = (n0, n1);
        }

        Init();
        if (!Ready) { Debug.LogError("[cars] RealCars.Init failed"); return 0; }

        int upgraded = 0, panesMade = 0, lampsMade = 0, colorIdx = 0;
        foreach (Transform car in holder)
        {
            string nm = car.name.ToLowerInvariant();
            var m = models.FirstOrDefault(x => nm.StartsWith(x.name));
            if (m == null) continue;
            bool wreck = nm.Contains("burnt");
            bool burning = nm.Contains("burning");
            bool shot = nm.Contains("shot");
            int colPick = (colorIdx++ * 5 + Mathf.Abs(Mathf.RoundToInt(car.position.x + car.position.z))) % Colors;

            var lod0 = car.Find("LOD0");
            var lod1 = car.Find("LOD1");
            savedMatNames.TryGetValue(car, out var sn);
            Material bodyMat = !string.IsNullOrEmpty(sn.lod0) ? AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{sn.lod0}.mat") : null;
            if (!bodyMat) bodyMat = burning ? m.burning : wreck ? m.burnt : m.mats[shot ? 1 : 0, colPick];
            Material farMat = !string.IsNullOrEmpty(sn.lod1) ? AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{sn.lod1}.mat") : null;
            if (!farMat && m.lod != null) farMat = burning ? m.lod.burning : wreck ? m.lod.burnt : m.lod.mats[shot ? 1 : 0, colPick];

            if (lod0 && lod0.TryGetComponent<MeshRenderer>(out var l0mr)) l0mr.sharedMaterial = bodyMat;
            Renderer farR = lod1 ? lod1.GetComponent<Renderer>() : null;
            if (farR && farMat) farR.sharedMaterial = farMat;

            // Remove old panes, lamps, inside, body collider, and rebuild cleanly
            for (int i = car.childCount - 1; i >= 0; i--)
            {
                var ch = car.GetChild(i);
                if (ch.name.StartsWith("Pane ") || ch.name.StartsWith("Lamp ") || ch.name == "Inside" || ch.name == "Body collider")
                    Object.DestroyImmediate(ch.gameObject);
            }

            // Pick shell mesh (intact body without glass/lamps, or matching wreck mesh)
            Mesh shell = m.body;
            if (wreck)
            {
                int wIdx = 0;
                int wi = nm.IndexOf("wreck");
                if (wi >= 0 && wi + 5 < nm.Length && int.TryParse(nm.Substring(wi + 5, 1), out int parsed)) wIdx = Mathf.Clamp(parsed, 0, m.wrecks.Length - 1);
                shell = m.wrecks[wIdx];
            }

            if (lod0 && lod0.TryGetComponent<MeshFilter>(out var l0mf)) l0mf.sharedMesh = shell;
            if (car.TryGetComponent<MeshFilter>(out var rootMf)) rootMf.sharedMesh = shell;

            Renderer MakePart(Mesh mesh, Material mat, string partName, bool castShadow, bool addCollider)
            {
                var c = new GameObject(partName);
                c.transform.SetParent(car, false);
                c.isStatic = true;
                c.layer = 0;
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = c.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (addCollider) c.AddComponent<MeshCollider>().sharedMesh = mesh;
                return mr;
            }

            var near = new List<Renderer>();
            if (lod0 && lod0.TryGetComponent<Renderer>(out var l0ren)) near.Add(l0ren);

            if (!wreck)
            {
                for (int g = 0; g < Panes; g++)
                    if (m.panes != null && m.panes[g])
                    {
                        near.Add(MakePart(m.panes[g], glassMat, $"Pane {g}", castShadow: false, addCollider: true));
                        panesMade++;
                    }
                for (int l = 0; l < Lamps; l++)
                    if (m.lamps != null && m.lamps[l])
                    {
                        near.Add(MakePart(m.lamps[l], l < 2 ? lampFrontMat : lampRearMat, $"Lamp {l}", castShadow: false, addCollider: true));
                        lampsMade++;
                    }
            }

            near.Add(MakePart(wreck ? m.interiorBurnt : m.interior, wreck ? interiorBurntMat : interiorMat, "Inside", castShadow: false, addCollider: true));

            // Rebuild Body collider on the clean glass-free shell
            var bcGo = new GameObject("Body collider");
            bcGo.transform.SetParent(car, false);
            bcGo.isStatic = true;
            bcGo.layer = 0;
            bcGo.AddComponent<MeshCollider>().sharedMesh = shell;
            car.gameObject.layer = 2; // BoxCollider stays for player movement, bullets hit Body collider + Pane 0..5 + Lamp 0..3 + Inside

            if (car.TryGetComponent<LODGroup>(out var lg))
            {
                if (farR) lg.SetLODs(new[] { new LOD(0.08f, near.ToArray()), new LOD(0.012f, new[] { farR }) });
                else lg.SetLODs(new[] { new LOD(0.012f, near.ToArray()) });
                lg.RecalculateBounds();
            }
            upgraded++;
        }
        Debug.Log($"[cars] upgraded {upgraded} cars in scene: {panesMade} shatterable glass panes + {lampsMade} shatterable headlights/taillights with colliders!");
        return upgraded;
    }
}
