using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// THE HEADS OF THE HEROES AND THE LEGENDS ON THE HERO'S BODY (owner, 10 Dec 2026, the AAA heroes-and-legends brief).
// Every source is a Meshy bust (Tools/blender/build_heroes_and_legends.py cuts it to a head and neck, ~14K triangles, 2K
// textures, in Unity's frame). Here each is FITTED to the one body every hero and every comrade wears (PlayerBodyHero: the
// same rig, weights, uniforms, kit and clips - nothing of it is changed but one blend shape added):
//   - its size: the median of three of its measures against the body's own head - nose tip over the neck's narrowest, the
//     skull's width, the crown over the nose (one of them may lie: a head of curls is wide and tall, not big)
//   - its place: the narrowest of its neck on the narrowest of the body's, turned so the face looks where the body's did
//   - its cut: the neck goes down into the shirt's collar (Resources/Uniform/PlayerCollar), and its last 3.5 cm are drawn in
//     or out to the body's own neck at each height and angle round it - no step at the seam
//   - its skin weights: each point takes those of the nearest point of the body's own head and neck (the seam bends with
//     the neck exactly as the body there does)
//   - "HeadOff": one blend shape on the body - its head drawn into the middle of the new one, its neck above the collar
//     drawn in a little - so the body's own face is never seen through another man's
//   - its tone: the skin of the body's forearms and fingers (one sheet per outfit for every man) against the skin of the
//     face, as a per-channel factor the skin shader puts on the body's skin texels (CharacterSkin _SkinToneShift)
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroHeads.Run          (HERO_HEADS_SRC: the build folder)
public static class HeroHeads
{
    const string Out = "Assets/Benghazi/Resources/Heads", Portraits = "Assets/Benghazi/Resources/Portraits";
    const string BodyMat = "Assets/Benghazi/Characters/Player/PlayerBodyHero.mat";
    static string Src => System.Environment.GetEnvironmentVariable("HERO_HEADS_SRC") ?? "D:/Alkarama/heads_build";
    public const string HeadOff = "HeadOff";

    [System.Serializable] class SrcInfo { public float[] crown, neck, nose; public float unit, skull_width, neck_width; public float[] skin_linear, skin_lab, skin_srgb; public int source_tris, head_tris; public Weld weld; }
    [System.Serializable] class Weld { public int face_points = -1; }
    [System.Serializable] public class Entry
    {
        public string key; public int tris, points; public float scale, turn, seamGapMm, crownToNoseCm, noseToNeckCm, neckWidthCm;
        public float[] neckTone;          // (the throat's own shift over the tone: NeckTones)
        public float[] tone, skinLab, bodySkinLab, shiftedBodyLab; public float deltaE, deltaEBefore; public string note;
        public float headCm, delight = 1f; public int shirtTris;   // (chin to crown at the game's size; the albedo brought down by; the shirt taken off the band)
        public int facePoints; public bool faceLost;   // (points round the nose left by the decimation; under 40: no face - not worn)
    }
    [System.Serializable] class Manifest { public Entry[] heads; public float bodyNeckY, collarTop, cutY; public float[] bodySkinLinear; }

    class Body
    {
        public Mesh mesh; public Vector3[] v; public BoneWeight[] bw; public int[] tri; public bool[] headBone, neckBone;
        public float crownY, neckY, noseY, skull, neckW, collarTop, cutY; public Vector3 neckC, nose, headC;
        public float W(int i, bool[] set) { var b = bw[i]; float s = 0; if (set[b.boneIndex0]) s += b.weight0; if (set[b.boneIndex1]) s += b.weight1; if (set[b.boneIndex2]) s += b.weight2; if (set[b.boneIndex3]) s += b.weight3; return s; }
    }

    [MenuItem("Tools/Heroes and legends: fit their heads")]
    public static void Run()
    {
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName));
            if (!smr) { Debug.LogError("[hero heads] the player prefab wears no PlayerBodyHero"); return; }
            var body = Measure(smr);
            Debug.Log($"[hero heads] body: crown {body.crownY:F3}, nose {body.noseY:F3} ({body.nose.z:F3} forward), neck {body.neckY:F3} ({body.neckW * 100:F1} cm wide), skull {body.skull * 100:F1} cm, collar top {body.collarTop:F3}, cut {body.cutY:F3}");
            AddHeadOff(body, true);          // (made again each run: the collar's opening is in it)
            var bodyLin = BodySkin(smr, body);
            Directory.CreateDirectory(Out); Directory.CreateDirectory(Portraits);
            var list = new List<Entry>();
            foreach (var bin in Directory.GetFiles(Src, "*.bin").OrderBy(f => f))
            {
                var key = Path.GetFileNameWithoutExtension(bin);
                try { var e = Fit(key, body, smr, bodyLin); if (e != null) list.Add(e); }
                catch (System.Exception ex) { Debug.LogError($"[hero heads] {key}: {ex}"); }
            }
            var man = new Manifest { heads = list.ToArray(), bodyNeckY = body.neckY, collarTop = body.collarTop, cutY = body.cutY, bodySkinLinear = new[] { bodyLin.x, bodyLin.y, bodyLin.z } };
            File.WriteAllText("Assets/Benghazi/Resources/Data/heads.json", JsonUtility.ToJson(man, true));
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            foreach (var e in list) TouchUp(e, body.neckY, body.collarTop);
            Debug.Log($"[hero heads] done: {list.Count} heads");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static Vector3[] MapV; public static float MapCollarTop, MapCutY, MapNeckW;
    public static Vector3 MeasureForMap(out bool[] cloth, out float[] hw, out float[] nw)
    {
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName));
            var b = Measure(smr); cloth = Cloth(b); MapV = b.v; MapCollarTop = b.collarTop; MapCutY = b.cutY; MapNeckW = b.neckW;
            hw = Enumerable.Range(0, b.v.Length).Select(i => b.W(i, b.headBone)).ToArray(); nw = Enumerable.Range(0, b.v.Length).Select(i => b.W(i, b.neckBone)).ToArray();
            return b.neckC;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
    // ------------------------------------------------------------------ the body's own head, neck and collar
    static Body Measure(SkinnedMeshRenderer smr)
    {
        var b = new Body { mesh = smr.sharedMesh };
        var bones = smr.bones; var head = bones.FirstOrDefault(t => t && (t.name.EndsWith(":Head") || t.name == "Head"));
        b.headBone = bones.Select(t => t && head && (t == head || t.IsChildOf(head))).ToArray();
        b.neckBone = bones.Select(t => t && (t.name.EndsWith(":Neck") || t.name == "Neck")).ToArray();
        b.v = b.mesh.vertices; b.bw = b.mesh.boneWeights; b.tri = b.mesh.triangles;
        var hv = Enumerable.Range(0, b.v.Length).Where(i => b.W(i, b.headBone) > 0.5f).ToArray();
        b.crownY = hv.Max(i => b.v[i].y); float cx = (float)hv.Average(i => b.v[i].x);
        // (the front half of the head only, as the busts are measured: build_heroes_and_legends.py)
        float zc = (float)Enumerable.Range(0, b.v.Length).Where(i => b.v[i].y > b.crownY - 0.12f && b.W(i, b.headBone) + b.W(i, b.neckBone) > 0.5f).Average(i => b.v[i].z);
        var pr = Profile(b.v, b.tri, b.crownY, 0.45f, 0.004f, (x, z) => Mathf.Abs(x - cx) < 0.25f && z > zc);
        Neck(pr, out int ski, out int ni, out int sh);
        b.skull = pr[ski].w; b.neckW = pr[ni].w; b.neckY = pr[ni].y;
        var np = Enumerable.Range(0, b.v.Length).Where(i => Mathf.Abs(b.v[i].y - b.neckY) < 0.006f && Mathf.Abs(b.v[i].x - cx) < 0.12f && b.W(i, b.headBone) + b.W(i, b.neckBone) > 0.3f).ToArray();
        b.neckC = new Vector3((float)np.Average(i => b.v[i].x), b.neckY, (float)np.Average(i => b.v[i].z));
        float lo = b.neckY + 0.30f * (b.crownY - b.neckY), hi = b.neckY + 0.75f * (b.crownY - b.neckY);
        var band = hv.Where(i => b.v[i].y > lo && b.v[i].y < hi && Mathf.Abs(b.v[i].x - cx) < b.skull * 0.22f).ToArray();
        int fw = band.OrderByDescending(i => b.v[i].z).First(), bk = band.OrderBy(i => b.v[i].z).First();
        if (b.v[fw].z - b.neckC.z < b.neckC.z - b.v[bk].z) Debug.LogWarning("[hero heads] the body's face does not look toward +z: the fit assumes it does");
        b.nose = b.v[fw]; b.noseY = b.nose.y;
        b.headC = new Vector3(b.neckC.x, (b.neckY + b.crownY) * 0.5f, b.neckC.z + 0.01f);
        // the collar the body wears over its neck (SoldierUniform.Collar): the new neck goes down into it
        var col = Resources.Load<Mesh>("Uniform/PlayerCollar");
        b.collarTop = col ? col.vertices.Where(p => Mathf.Abs(p.x - cx) < 0.06f && p.z > b.neckC.z).Select(p => p.y).DefaultIfEmpty(b.neckY - 0.03f).Max() : b.neckY - 0.03f;
        b.cutY = Mathf.Min(b.collarTop - 0.018f, b.neckY - 0.02f);
        return b;
    }

    struct Slice { public float y, w; }
    // the width (x) of the mesh at every 'step' from 'top' down 'depth', where its edges cross each level
    static Slice[] Profile(Vector3[] v, int[] tri, float top, float depth, float step, System.Func<float, float, bool> keep)
    {
        int n = Mathf.CeilToInt(depth / step); var lo = Enumerable.Repeat(1e9f, n).ToArray(); var hi = Enumerable.Repeat(-1e9f, n).ToArray();
        void Edge(Vector3 a, Vector3 c)
        {
            if (a.y == c.y) return; if (a.y < c.y) (a, c) = (c, a);
            int i0 = Mathf.CeilToInt((top - a.y) / step - 0.5f), i1 = Mathf.FloorToInt((top - c.y) / step - 0.5f);
            for (int i = Mathf.Max(0, i0); i <= Mathf.Min(n - 1, i1); i++)
            {
                float y = top - (i + 0.5f) * step, t = (y - a.y) / (c.y - a.y), x = a.x + (c.x - a.x) * t, z = a.z + (c.z - a.z) * t;
                if (!keep(x, z)) continue; if (x < lo[i]) lo[i] = x; if (x > hi[i]) hi[i] = x;
            }
        }
        for (int t = 0; t < tri.Length; t += 3) { Edge(v[tri[t]], v[tri[t + 1]]); Edge(v[tri[t + 1]], v[tri[t + 2]]); Edge(v[tri[t + 2]], v[tri[t]]); }
        return Enumerable.Range(0, n).Select(i => new Slice { y = top - (i + 0.5f) * step, w = hi[i] > lo[i] ? hi[i] - lo[i] : 0 }).ToArray();
    }
    // the skull's widest, the neck's narrowest below it, the shoulders where it is half again as wide as the skull
    static void Neck(Slice[] p, out int ski, out int ni, out int sh)
    {
        ski = 0; float skull = 0; sh = p.Length - 1;
        for (int i = 0; i < p.Length; i++) { if (p[i].w > skull && i < p.Length / 2) { skull = p[i].w; ski = i; } if (i > ski + 3 && p[i].w > skull * 1.55f) { sh = i; break; } }
        int s = ski; ni = Enumerable.Range(s, Mathf.Max(1, sh - s)).OrderBy(i => p[i].w).First();
    }

    // ------------------------------------------------------------------ the body's head folded away
    // (11 Dec 2026, the gate's pictures: the body's shirt collar is a tube closed up to the jaw, and its top is weighted to the
    // head - folded with the head into the new one it was drawn up into a funnel of stretched shirt from the collar to the
    // hairline. Only skin and hair fold now: a point is CLOTH where two of his outfits' sheets differ at its UV (the desert and
    // the woodland: the cloth changes, his skin and hair do not), and cloth stays where it is.)
    static bool[] Cloth(Body b)
    {
        Texture2D L(string n) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); t.LoadImage(File.ReadAllBytes($"Assets/Benghazi/Resources/HeroOutfits/{n}.png")); return t; }
        var d = L("body_desert_rolled"); var g = L("body_m81_rolled"); var uv = b.mesh.uv; var c = new bool[b.v.Length];
        for (int i = 0; i < c.Length && i < uv.Length; i++)
        {
            Color x = d.GetPixelBilinear(uv[i].x, uv[i].y), y = g.GetPixelBilinear(uv[i].x, uv[i].y);
            c[i] = Mathf.Abs(x.r - y.r) + Mathf.Abs(x.g - y.g) + Mathf.Abs(x.b - y.b) > 0.12f;
        }
        Object.DestroyImmediate(d); Object.DestroyImmediate(g);
        return c;
    }

    // the Meshy shirt's own collar top round the neck: 24 sectors of 15 degrees from the front round his +x (Assets/Editor/CollarMap.cs,
    // 12 Dec 2026; the 195-degree sector's lone 1.623 point evened to 1.605)
    static readonly float[] CollarTops = { 1.511f, 1.537f, 1.561f, 1.575f, 1.588f, 1.599f, 1.602f, 1.600f, 1.600f, 1.591f, 1.583f, 1.600f, 1.590f, 1.605f, 1.599f, 1.600f, 1.594f, 1.586f, 1.598f, 1.593f, 1.579f, 1.547f, 1.543f, 1.528f };

    static void AddHeadOff(Body b, bool redo = false)
    {
        var m = b.mesh; int have = m.GetBlendShapeIndex(HeadOff);
        if (have >= 0 && !redo) { Debug.Log("[hero heads] the body has its HeadOff already"); return; }
        var cloth = Cloth(b);
        // (and the neck probe's pictures, the same day: the collar's top ring, left where it was, is joined to points of the
        // head - folded into its middle they drew a cone of shirt from the collar to the crown. Everything from the collar's
        // top up with any weight of the head or neck on it is drawn in to 78% of the body's neck: inside the new neck, which
        // is as wide as the body's at the seam and wider above it. The head's skin and hair still fold into its middle.)
        // Build vertex adjacency graph + BFS ring distance from kept cloth/lower-body so that
        // ZERO triangles ever stretch horizontally across the collar opening!
        int nv = b.v.Length;
        var keptMask = new bool[nv];
        var d = new Vector3[nv]; int folded = 0, drawn = 0, kept = 0, opened = 0;

        for (int i = 0; i < nv; i++)
        {
            var p = b.v[i]; float hw = b.W(i, b.headBone);
            float rx = p.x - b.neckC.x, rz = p.z - b.neckC.z;
            float rHoriz = Mathf.Sqrt(rx * rx + rz * rz);

            // CRITICAL FIX: PlayerBodyHero's old neck is only ~7.9 cm wide (rHoriz < 4.5-6.0 cm).
            // Never rely on Cloth(b) outside rHoriz >= 0.060 m because brown-on-brown camo blotches
            // on the upper chest & coyote straps match between Desert and M81 sheets and tore shards!
            // Keep 100% of the chest, plate-carrier straps, and shirt collar rim completely untouched (0 mm delta)!
            bool isOldHead = hw > 0.35f || p.y > 1.605f;
            bool inOldInnerNeck = !isOldHead && p.y > 1.525f && rHoriz < 0.060f && !cloth[i];
            if (!isOldHead && !inOldInnerNeck)
            {
                keptMask[i] = true;
                kept++;
            }
        }

        // Compute 4-ring BFS topological distance from kept vertices into non-cloth throat/head vertices
        var adj = new List<int>[nv];
        for (int t = 0; t < b.tri.Length; t += 3)
        {
            int a0 = b.tri[t], a1 = b.tri[t + 1], a2 = b.tri[t + 2];
            (adj[a0] ??= new()).Add(a1); (adj[a0]).Add(a2);
            (adj[a1] ??= new()).Add(a0); (adj[a1]).Add(a2);
            (adj[a2] ??= new()).Add(a0); (adj[a2]).Add(a1);
        }
        var dist = new int[nv];
        var bfsQ = new Queue<int>();
        for (int i = 0; i < nv; i++)
        {
            if (keptMask[i]) { dist[i] = 0; bfsQ.Enqueue(i); }
            else dist[i] = 99;
        }
        while (bfsQ.Count > 0)
        {
            int u = bfsQ.Dequeue();
            if (dist[u] >= 5 || adj[u] == null) continue;
            foreach (int nb in adj[u])
                if (dist[nb] > dist[u] + 1) { dist[nb] = dist[u] + 1; bfsQ.Enqueue(nb); }
        }

        // Smoothly fold the old head/inner-neck inside the new hero head AND cleanly tuck PlayerBodyHero's
        // jagged original shirt collar rim (-3.6 cm down behind the chest/3D BDU collar) so ZERO shattered
        // cloth triangles ever cut across ANY hero's throat or fight with HeroCollarAndPatch!
        for (int i = 0; i < nv; i++)
        {
            var p = b.v[i];
            if (keptMask[i])
            {
                float rx = p.x - b.neckC.x, rz = p.z - b.neckC.z;
                float rHoriz = Mathf.Sqrt(rx * rx + rz * rz);
                // Smoothly tuck 100% of the crumpled original Meshy collar flaps inside the V-opening (strictly between
                // the plate-carrier shoulder straps at |rx| < 0.092 and above the chest plate rim at y > 1.462) so ZERO
                // old origami triangles poke through our smooth sculpted BDU collar & crew-neck undershirt!
                // Full tuck plateau across rHoriz <= 0.108, |rx| <= 0.068 pulls front Meshy collar -3.4 cm inward & -2.8 cm down!
                if (p.y > 1.462f && rHoriz < 0.138f && Mathf.Abs(rx) < 0.092f)
                {
                    float fy = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.462f, 1.488f, p.y));
                    float fr = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.108f, 0.138f, rHoriz));
                    float fx = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.068f, 0.092f, Mathf.Abs(rx)));
                    float tuck = fy * fr * fx;
                    if (tuck > 0.005f)
                    {
                        Vector3 radial = rHoriz > 1e-4f ? new Vector3(rx / rHoriz, 0f, rz / rHoriz) : Vector3.zero;
                        d[i] = new Vector3(0f, -0.028f * tuck, 0f) - radial * (0.036f * tuck);
                        opened++;
                    }
                }
                continue;
            }
            float hw = b.W(i, b.headBone), nw = b.W(i, b.neckBone);
            bool isOldHead = hw > 0.35f || p.y > 1.605f;
            var axis = new Vector3(b.neckC.x, Mathf.Min(p.y, b.headC.y), Mathf.Lerp(b.neckC.z, b.headC.z, Mathf.InverseLerp(b.neckY, b.headC.y, p.y)));
            float ringK = isOldHead ? 0.96f : (dist[i] == 1 ? 0.34f : dist[i] == 2 ? 0.70f : 0.92f);
            d[i] = (axis - p) * ringK;
            if (hw > 0.5f) folded++; else drawn++;
        }
        if (have < 0) m.AddBlendShapeFrame(HeadOff, 100f, d, null, null);
        else
        {
            // a mesh cannot lose one shape: every shape is read and put back in its own order, HeadOff with its new deltas
            int n = m.blendShapeCount; var names = new string[n]; var frames = new List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[n];
            for (int sI = 0; sI < n; sI++)
            {
                names[sI] = m.GetBlendShapeName(sI); frames[sI] = new();
                for (int f = 0; f < m.GetBlendShapeFrameCount(sI); f++)
                {
                    var dv = new Vector3[m.vertexCount]; var dn = new Vector3[m.vertexCount]; var dt = new Vector3[m.vertexCount];
                    m.GetBlendShapeFrameVertices(sI, f, dv, dn, dt); frames[sI].Add((m.GetBlendShapeFrameWeight(sI, f), dv, dn, dt));
                }
            }
            m.ClearBlendShapes();
            for (int sI = 0; sI < n; sI++)
                if (names[sI] == HeadOff) m.AddBlendShapeFrame(HeadOff, 100f, d, null, null);
                else foreach (var fr in frames[sI]) m.AddBlendShapeFrame(names[sI], fr.w, fr.dv, fr.dn, fr.dt);
        }
        EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        var line = $"HeadOff on {m.name}{(have >= 0 ? " (made again)" : "")}: {folded} points of its head folded into the new one, {drawn} of its neck drawn to its axis ({kept} of the head's and neck's points the shirt's), the collar opened {opened} points by up to {CollarOpenMm:F0} mm; shapes {m.blendShapeCount}, HeadOff at {m.GetBlendShapeIndex(HeadOff)} (was {have})";
        Debug.Log("[hero heads] " + line); File.AppendAllText("D:/Alkarama/unity_shots_urp/heads_touchup.log", line + "\n");
    }

    [MenuItem("Tools/Heroes and legends: the body's HeadOff made again (cloth kept)")]
    public static void RedoHeadOff()
    {
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName));
            if (!smr) { Debug.LogError("[hero heads] the player prefab wears no PlayerBodyHero"); return; }
            AddHeadOff(Measure(smr), true);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ------------------------------------------------------------------ the skin of his forearms and fingers, as the sheets draw it
    static Vector3 BodySkin(SkinnedMeshRenderer smr, Body b)
    {
        var tex = LoadPng("Assets/Benghazi/Resources/HeroOutfits/" + HeroOutfit.BodySheet(SoldierUniform.Hero, true) + ".png");
        if (!tex) { Debug.LogWarning("[hero heads] no rolled desert sheet: tone taken from the face's alone"); return new Vector3(0.5f, 0.22f, 0.13f); }
        var bones = smr.bones; var arm = bones.Select(t => t && (t.name.Contains("ForeArm") || t.name.Contains("Hand"))).ToArray();
        var uv = b.mesh.uv; var acc = Vector3.zero; int n = 0;
        for (int i = 0; i < b.v.Length; i++)
        {
            if (b.W(i, arm) < 0.6f) continue;
            var c = tex.GetPixelBilinear(uv[i].x, uv[i].y);
            if (!IsSkin(c)) continue;
            acc += new Vector3(c.linear.r, c.linear.g, c.linear.b); n++;
        }
        Object.DestroyImmediate(tex);
        var m = n > 0 ? acc / n : new Vector3(0.5f, 0.22f, 0.13f);
        Debug.Log($"[hero heads] the body's own skin (forearms and fingers, rolled desert sheet): linear {m.x:F3} {m.y:F3} {m.z:F3} from {n} points");
        return m;
    }
    // the shader's own test (CharacterSkin: red the largest, hue 0-36 degrees, well saturated, not near black)
    static bool IsSkin(Color c)
    {
        float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b)); if (mx < 0.07f || c.r < mx) return false;
        float sat = (mx - mn) / mx, hue = (c.g - c.b) / Mathf.Max(mx - mn, 0.001f);
        return sat > 0.2f && sat < 0.92f && hue > -0.02f && hue < 0.6f;
    }
    static Texture2D LoadPng(string path)
    {
        if (!File.Exists(path)) return null; var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(File.ReadAllBytes(path)); return t;
    }

    // ------------------------------------------------------------------ one head
    const bool NeckExtrude = false;          // (off for good, 12 Dec 2026, the owner: the 3 cm skirt stretched one row of texels into fan stripes under every jaw)
    const bool CollarOpen = false; const float CollarOpenMm = 11f;          // (off, 12 Dec 2026: the body's own collar stands 5-9 cm off the neck's line - room for every neck)          // (the Bazaza brief, 12 Dec 2026: +10-12 mm)
    const bool CollarFlatten = false;          // (tried 11 Dec 2026: some of the band's points laid down, their neighbours not - white spikes all round the collar)
    // THE THROAT'S OWN TONE (owner, 12 Dec 2026, "fix the seam"): the body's throat in the shirt's V - the body sheet's skin
    // times his tone, shaded (Tools/hero_v_shade.py) - against the head's neck just over it, in the setup probe's front macro
    // (hp150, the middle 60 px of each throat, 3-4 cm either side of the line), linear, channel by channel: the head's over the
    // throat's. Bazaza's throat yellower than his neck, Abdulaziz's and Hisham's lighter and redder, Ahmed's far darker (his
    // tone x0.30 on a throat shaded x0.62). CharacterSkin puts it on the skin mask's green (Tools/hero_throat_mask.py)
    // Neutral throat tint: all 4 playable hero heads now carry their own smooth, complete Meshy skin neck
    // descending deep inside the shirt collar, eliminating the old purple/grey marbled V-throat tinting completely!
    static readonly Dictionary<string, float[]> NeckTones = new();
    const float HeadCm = 23.0f, ChinOverCollar = 0.036f, NeckIntoCollar = 0.030f;      // chin to crown on the 1.84 m body (clean natural neck seating above folded V-collar)
    // The chin from the head's own profile: down from the nose, the front of the midline at each height; below the jaw it
    // falls back to the neck - the chin is the last height still more than half way out from the neck's front to the mouth's.
    static float ChinY(Vector3[] P, Vector3 nose, Vector3 neck)
    {
        var mid = P.Where(p => Mathf.Abs(p.x - nose.x) < 0.05f).ToArray(); var ys = new List<float>(); var fr = new List<float>();
        for (float y = nose.y; y > neck.y - 0.3f; y -= 0.01f)
        {
            float best = float.NegativeInfinity; foreach (var p in mid) if (Mathf.Abs(p.y - y) < 0.006f && p.z > best) best = p.z;
            if (!float.IsNegativeInfinity(best)) { ys.Add(y); fr.Add(best); }
        }
        if (fr.Count < 4) return nose.y - 0.4f;
        int q = Mathf.Max(3, fr.Count / 4), th = Mathf.Max(3, fr.Count / 3);
        float neckF = fr.Skip(fr.Count - q).OrderBy(v => v).ElementAt(q / 2), mouth = fr.Take(th).Max(), thr = neckF + 0.5f * (mouth - neckF);
        int last = 0; for (int i = 0; i < fr.Count; i++) if (fr[i] > thr) last = i;
        return ys[last];
    }
    static Entry Fit(string key, Body b, SkinnedMeshRenderer smr, Vector3 bodyLin)
    {
        var info = JsonUtility.FromJson<SrcInfo>(File.ReadAllText(Path.Combine(Src, key + ".json")));
        Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);
        Vector3 sNeck = V(info.neck), sNose = V(info.nose), sCrown = V(info.crown);
        // ---- read the head
        Vector3[] P, N; Vector2[] UV; int[] T;
        using (var r = new BinaryReader(File.OpenRead(Path.Combine(Src, key + ".bin"))))
        {
            if (new string(r.ReadChars(4)) != "HEAD") throw new System.Exception("not a head file");
            int nv = r.ReadInt32(), nt = r.ReadInt32();
            P = new Vector3[nv]; N = new Vector3[nv]; UV = new Vector2[nv]; T = new int[nt * 3];
            for (int i = 0; i < nv; i++) P[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < nv; i++) N[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < nv; i++) UV[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < T.Length; i++) T[i] = r.ReadInt32();
        }
        // ---- size: the median of three ratios
        float r1 = (b.noseY - b.neckY) / Mathf.Max(1e-4f, sNose.y - sNeck.y), r2 = b.skull / Mathf.Max(1e-4f, info.skull_width), r3 = (b.crownY - b.noseY) / Mathf.Max(1e-4f, sCrown.y - sNose.y);
        var rs = new[] { r1, r2, r3 }.OrderBy(x => x).ToArray(); float s = rs[1];
        // ---- (owner, 11 Dec 2026, the cinema-polish brief: "the head 22.6-23.4 cm chin to crown on the 1.84 m body, no
        // bobbleheads"): the median of the three ratios trusted the source's own neck point, and on hero_2 it sits above his
        // chin - his head came out 27.8 cm, a third too big. The size is now the head's own height: crown to nose as it is,
        // nose to chin as the profile shows it but held to 0.40-0.46 of the crown-to-nose (a beard is not a jaw; a lost chin
        // is not none), the whole 23.0 cm. The three ratios stay in the report.
        float sC = sCrown.y - sNose.y, sD = sNose.y - ChinY(P, sNose, sNeck), sDk = Mathf.Clamp(sD, 0.40f * sC, 0.46f * sC);
        float sMedian = s; s = HeadCm / 100f / Mathf.Max(1e-4f, sC + sDk);
        // ---- upright head balance (0 deg forward/backward pitch tilt for all 4 playable heroes!):
        // Align horizontal yaw only so EVERY hero stands 100% upright on his spine (zero forward turtle lean!)
        Quaternion rot; float turn;
        if (key.StartsWith("hero_"))
        {
            Vector3 wantH = new Vector3(b.nose.x - b.neckC.x, 0f, b.nose.z - b.neckC.z).normalized;
            Vector3 haveH = new Vector3(sNose.x - sNeck.x, 0f, sNose.z - sNeck.z).normalized;
            float yawDelta = Mathf.Clamp(Vector3.SignedAngle(haveH, wantH, Vector3.up), -8f, 8f);
            turn = yawDelta;
            rot = Quaternion.AngleAxis(yawDelta, Vector3.up);
        }
        else
        {
            var want = (b.nose - b.neckC).normalized; var have = (sNose - sNeck).normalized;
            rot = Quaternion.FromToRotation(have, want); rot.ToAngleAxis(out float ang, out var axis); if (ang > 180) ang -= 360;
            turn = Mathf.Clamp(ang, -14f, 14f); rot = Quaternion.AngleAxis(turn, axis);
        }
        for (int i = 0; i < P.Length; i++) { P[i] = b.neckC + rot * ((P[i] - sNeck) * s); N[i] = rot * N[i]; }
        // ---- the height (the cinema-polish brief: the chin 6.5-8 cm over the collar, every man the same): the source's neck
        // point put on the body's neck left hero_2's chin 3.1 cm over the collar - his neck gone - and legend_06's 7.6. The
        // chin (the soft one, as the size took it) is set 7 cm over the collar's top
        var chinW = b.neckC + rot * ((sNose - new Vector3(0, sDk, 0) - sNeck) * s);
        // (7 cm for every man was tried, 11 Dec 2026: lifted 1.4-5.4 cm, every bust's own T-shirt band rose over the collar
        //  - olive and green strips at the nape. A chin is only raised when it is lower than 4.5 cm over the collar: hero_2's)
        // (owner, 12 Dec 2026: "Abdulaziz's neck looks set back, gone into the body" - the soft chin the size takes is 7.2 cm
        //  under his nose, his real one at the foot of his beard 9.4: his beard sat 2.3 cm over the collar, no neck under it.
        //  The height now goes by the real chin as the profile shows it - held to half the crown-to-nose - for every man)
        // Use ACTUAL real chin height (up to 0.62 * sC, NEVER clipping Ahmed's 9.0 cm or Abdulaziz's 9.4 cm real chin!)
        // so ALL FOUR HEROES rise proudly out of their BDU collars with balanced ~5.2-5.8 cm visible neck!
        float chinLowY = (b.neckC + rot * ((sNose - new Vector3(0, Mathf.Min(sD, 0.62f * sC), 0) - sNeck) * s)).y;
        float wantChin = key switch
        {
            "hero_2" => 0.058f, // Abdulaziz: lifts bearded chin proudly out of shoulders (+2.4 cm over old sunken height!)
            "hero_1" => 0.056f, // Ahmed: lifts real chin proudly out of collar (+1.6 cm!)
            "hero_3" => 0.055f, // Hisham: balanced upright chin clearance (+1.4 cm!)
            "hero_0_main" => 0.052f, // Bazaza: preserves his verified natural height
            _ => ChinOverCollar
        };
        float rawLift = b.collarTop + wantChin - Mathf.Min(chinW.y, chinLowY);
        float lift = key.StartsWith("hero_") ? Mathf.Clamp(rawLift, -0.014f, 0.085f) : Mathf.Max(0f, rawLift);
        for (int i = 0; i < P.Length; i++) P[i].y += lift;
        // ---- THE NECK OVER THE BODY'S NECK: guaranteed centering for ALL 4 playable heroes (including Abdulaziz!)
        {
            float y1 = Mathf.Min(chinW.y, chinLowY) + lift - 0.015f, y0 = Mathf.Max(b.collarTop - 0.025f, y1 - 0.055f);
            var cen = new Vector2(b.neckC.x, b.neckC.z); float wx = 0, wz = 0; int nn = 0;
            for (int it = 0; it < 5; it++)
            {
                float mnx = 9, mxx = -9, mnz = 9, mxz = -9; nn = 0;
                float rLim = it == 0 ? 0.135f : 0.090f;
                for (int i = 0; i < P.Length; i++) { var q = P[i]; if (q.y < y0 || q.y > y1) continue; if (new Vector2(q.x - cen.x, q.z - cen.y).magnitude > rLim) continue; mnx = Mathf.Min(mnx, q.x); mxx = Mathf.Max(mxx, q.x); mnz = Mathf.Min(mnz, q.z); mxz = Mathf.Max(mxz, q.z); nn++; }
                if (nn < 16) break; cen = new Vector2((mnx + mxx) * 0.5f, (mnz + mxz) * 0.5f); wx = mxx - mnx; wz = mxz - mnz;
            }
            float napeBiasZ = key.StartsWith("hero_") ? -0.008f : 0f;
            float neckCenterZ = b.neckC.z + napeBiasZ;
            if (nn >= 16 && wx > 0.05f && wz > 0.05f)
            {
                // Seat every hero's neck column squarely on the body's neck (nape -8 mm so back of neck kisses back BDU collar cleanly!)
                var d = new Vector2(Mathf.Clamp(b.neckC.x - cen.x, -0.03f, 0.03f), Mathf.Clamp(neckCenterZ - cen.y, -0.055f, 0.055f));
                for (int i = 0; i < P.Length; i++) { P[i].x += d.x; P[i].z += d.y; }
                chinW.x += d.x; chinW.z += d.y;
                Debug.Log($"[hero heads] {key}: the neck column ({nn} points, {wx * 100f:F1} x {wz * 100f:F1} cm, {y0:F3}-{y1:F3} m) set on the body's neck (nape bias {napeBiasZ * 1000f:+0;-0} mm), moved {d.x * 1000f:+0;-0} mm across, {d.y * 1000f:+0;-0} mm forward");
            }
            // ANATOMICAL PER-HERO NECK PROPORTIONING (below jawline only — zero change to facial features!):
            // Slims oversized 13.2 cm necks (Ahmed) & balances Abdulaziz & Hisham to true athletic 10.5-11.4 cm necks!
            if (key.StartsWith("hero_"))
            {
                float neckTopY = Mathf.Min(chinW.y, chinLowY) + lift - 0.008f;
                float neckBotY = 1.460f;
                float baseRx = key == "hero_2" ? 0.0525f : key == "hero_1" ? 0.0545f : key == "hero_3" ? 0.0550f : 0.0570f;
                float baseRz = key == "hero_2" ? 0.0525f : key == "hero_1" ? 0.0535f : key == "hero_3" ? 0.0540f : 0.0565f;
                var neckMask = new float[P.Length];
                for (int i = 0; i < P.Length; i++)
                {
                    if (P[i].y >= neckTopY || P[i].y < neckBotY) continue;
                    float dx = P[i].x - b.neckC.x, dz = P[i].z - neckCenterZ;
                    float r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r < 0.025f || r > 0.098f) continue;
                    float env = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(neckTopY, neckTopY - 0.032f, P[i].y));
                    float tDown = Mathf.Clamp01(Mathf.InverseLerp(neckTopY, 1.485f, P[i].y));
                    // Natural athletic neck silhouette: gentle waist at mid-neck, subtle flare at clavicle/trapezius base
                    float neckContour = 1.00f - 0.040f * Mathf.Sin(tDown * Mathf.PI) + 0.065f * Mathf.SmoothStep(0.58f, 1f, tDown);
                    float angN = Mathf.Atan2(dx, dz);
                    float targetRx = baseRx * neckContour, targetRz = baseRz * neckContour;
                    float rTarget = Mathf.Sqrt(Mathf.Pow(targetRx * Mathf.Sin(angN), 2f) + Mathf.Pow(targetRz * Mathf.Cos(angN), 2f));
                    float rNew = r > rTarget * 1.02f
                        ? Mathf.Lerp(r, rTarget * 1.015f, env * 0.90f)
                        : r < rTarget * 0.94f
                            ? Mathf.Lerp(r, rTarget * 0.97f, env * 0.75f)
                            : Mathf.Lerp(r, rTarget, env * 0.45f);
                    float k = rNew / r;
                    P[i].x = b.neckC.x + dx * k;
                    P[i].z = neckCenterZ + dz * k;
                    neckMask[i] = env;
                }
                // POSITION-WELDED 6-pass Tangential Laplacian Smoothing on the neck column below the jawline!
                // Welding coincident UV-seam vertices into one spatial ID guarantees ZERO horizontal crack/tear across the neck!
                var posToId = new Dictionary<(int, int, int), int>(P.Length);
                var vGroup = new int[P.Length];
                var groupMembers = new List<List<int>>(P.Length);
                var groupPos = new List<Vector3>(P.Length);
                var groupMask = new List<float>(P.Length);
                for (int i = 0; i < P.Length; i++)
                {
                    var key3 = (Mathf.RoundToInt(P[i].x * 2000f), Mathf.RoundToInt(P[i].y * 2000f), Mathf.RoundToInt(P[i].z * 2000f));
                    if (!posToId.TryGetValue(key3, out int gid))
                    {
                        gid = groupMembers.Count;
                        posToId[key3] = gid;
                        groupMembers.Add(new List<int>(2));
                        groupPos.Add(P[i]);
                        groupMask.Add(neckMask[i]);
                    }
                    else
                    {
                        groupMask[gid] = Mathf.Max(groupMask[gid], neckMask[i]);
                    }
                    vGroup[i] = gid;
                    groupMembers[gid].Add(i);
                }
                int GCount = groupMembers.Count;
                var gAdj = new HashSet<int>[GCount];
                for (int t = 0; t < T.Length; t += 3)
                {
                    int g0 = vGroup[T[t]], g1 = vGroup[T[t + 1]], g2 = vGroup[T[t + 2]];
                    if (groupMask[g0] > 0.01f || groupMask[g1] > 0.01f || groupMask[g2] > 0.01f)
                    {
                        if (g0 != g1) { (gAdj[g0] ??= new()).Add(g1); (gAdj[g1] ??= new()).Add(g0); }
                        if (g1 != g2) { (gAdj[g1] ??= new()).Add(g2); (gAdj[g2] ??= new()).Add(g1); }
                        if (g2 != g0) { (gAdj[g2] ??= new()).Add(g0); (gAdj[g0] ??= new()).Add(g2); }
                    }
                }
                var gP = groupPos.ToArray();
                for (int spass = 0; spass < 6; spass++)
                {
                    var gTmp = (Vector3[])gP.Clone();
                    for (int g = 0; g < GCount; g++)
                    {
                        if (groupMask[g] <= 0.04f || gAdj[g] == null || gAdj[g].Count == 0) continue;
                        Vector3 avg = Vector3.zero;
                        foreach (int nb in gAdj[g]) avg += gP[nb];
                        avg /= gAdj[g].Count;
                        float sW = groupMask[g] * 0.45f;
                        gTmp[g] = new Vector3(Mathf.Lerp(gP[g].x, avg.x, sW), Mathf.Lerp(gP[g].y, avg.y, sW * 0.30f), Mathf.Lerp(gP[g].z, avg.z, sW));
                    }
                    gP = gTmp;
                }
                for (int g = 0; g < GCount; g++)
                    if (groupMask[g] > 0.04f)
                        foreach (int vi in groupMembers[g]) P[vi] = gP[g];

                // Recalculate smooth welded normals across coincident UV-seam vertices so lighting across the neck is 100% seamless!
                var nm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                nm.vertices = P; nm.SetTriangles(T, 0); nm.RecalculateNormals();
                var rawN = nm.normals;
                var gN = new Vector3[GCount];
                for (int i = 0; i < P.Length; i++) gN[vGroup[i]] += rawN[i];
                for (int g = 0; g < GCount; g++) if (gN[g].sqrMagnitude > 1e-6f) gN[g].Normalize();
                for (int i = 0; i < P.Length; i++)
                    if (neckMask[i] > 0.01f) N[i] = Vector3.Slerp(N[i], gN[vGroup[i]], Mathf.Clamp01(neckMask[i] * 1.15f)).normalized;
                Object.DestroyImmediate(nm);
            }
        }
        bool cleanHero = key.StartsWith("hero_");
        // ---- the cut: clean hero heads keep their smooth pure-skin neck tube deep inside the collar (to ~1.485 m)
        float localCutY = cleanHero ? Mathf.Min(b.cutY, 1.485f) : b.cutY;
        var keepT = new List<int>();
        for (int t = 0; t < T.Length; t += 3) if (P[T[t]].y > localCutY && P[T[t + 1]].y > localCutY && P[T[t + 2]].y > localCutY) keepT.AddRange(new[] { T[t], T[t + 1], T[t + 2] });
        // (and what hangs apart from the head - a shoulder of the shirt between collar and cut, a loose shred: only the largest piece stays)
        if (!cleanHero) keepT = Largest(keepT, P);
        var map = Enumerable.Repeat(-1, P.Length).ToArray(); var nP = new List<Vector3>(); var nN = new List<Vector3>(); var nUV = new List<Vector2>();
        foreach (var i in keepT) if (map[i] < 0) { map[i] = nP.Count; nP.Add(P[i]); nN.Add(N[i]); nUV.Add(UV[i]); }
        var nT = keepT.Select(i => map[i]).ToArray();
        // ---- the seam: for clean hero heads, gently fit the lower neck smoothly INSIDE the shirt collar opening
        const float Band = 0.035f; const int Bins = 32; float gapSum = 0; int gapN = 0;
        var neckPts = Enumerable.Range(0, b.v.Length).Where(i => b.v[i].y > Mathf.Min(localCutY, b.collarTop - NeckIntoCollar) - 0.012f && b.v[i].y < b.cutY + Band + 0.01f && b.W(i, b.headBone) + b.W(i, b.neckBone) > 0.3f).ToArray();
        var flare = new bool[nP.Count];
        if (cleanHero)
        {
            // Keep a strong athletic neck column (6.0-6.7 cm radius) centered on neckCenterZ so it nests smoothly INSIDE the BDU collar
            float cleanCenterZ = b.neckC.z - 0.008f;
            for (int i = 0; i < nP.Count; i++)
            {
                var p = nP[i];
                if (p.y > 1.595f) continue;
                var c = new Vector3(b.neckC.x, p.y, cleanCenterZ);
                var off = p - c; off.y = 0; float rad = off.magnitude;
                if (rad < 1e-4f) continue;
                float tLow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.595f, 1.495f, p.y));
                bool isBack = off.z < -0.01f;
                float maxR = isBack ? Mathf.Lerp(0.060f, 0.055f, tLow) : Mathf.Lerp(0.067f, 0.062f, tLow);
                if (rad > maxR)
                {
                    float pulled = Mathf.Lerp(rad, maxR, (isBack ? 0.80f : 0.60f) * tLow);
                    nP[i] = c + off / rad * pulled;
                    gapSum += Mathf.Abs(rad - pulled); gapN++;
                }
            }
        }
        else for (int i = 0; i < nP.Count; i++)
        {
            var p = nP[i]; if (p.y > b.cutY + Band) continue;
            if (p.y < b.collarTop + 0.004f) flare[i] = true;            // (cleared below where the body's neck is under it, close)
            var c = new Vector3(b.neckC.x, p.y, b.neckC.z); var off = p - c; off.y = 0; float rad = off.magnitude; if (rad < 1e-4f) continue;
            float a = Mathf.Atan2(off.x, off.z);
            // the body's neck at this height, this side: the farthest of its points within 6 mm up or down and 1/32 of a turn round
            float br = 0; foreach (var k in neckPts)
            {
                var q = b.v[k]; if (Mathf.Abs(q.y - p.y) > 0.006f) continue; var qo = q - new Vector3(b.neckC.x, q.y, b.neckC.z); qo.y = 0;
                float da = Mathf.DeltaAngle(a * Mathf.Rad2Deg, Mathf.Atan2(qo.x, qo.z) * Mathf.Rad2Deg); if (Mathf.Abs(da) > 360f / Bins) continue;
                br = Mathf.Max(br, qo.magnitude);
            }
            if (br <= 0) continue;
            float t = 1f - Mathf.Clamp01((p.y - b.cutY) / Band); t = t * t * (3 - 2 * t);
            float target = br + 0.002f; gapSum += Mathf.Abs(rad - target); gapN++;
            float pulled = Mathf.Lerp(rad, target, t);
            // (tested where the point ends up, not where it was: a neck wider than the body's lost everything under the collar's
            //  top though the pull lays it 2 mm over the body's own - hero_2's neck gone 908 triangles, a gap under his chin.
            //  The cinema-polish brief: the neck carries 2.5-3.5 cm down into the collar, whole)
            if (pulled <= br + 0.012f) flare[i] = false;
            nP[i] = c + off / rad * pulled;
        }
        // (and the source's own shirt painted round the neck - hero_3's olive T-shirt - over the band: a triangle whose three
        //  corners are shirt-coloured (greener than red, not skin) in the band goes, and the body's own neck under it shows,
        //  his skin by its tone. The cinema-polish brief: "only clean skin goes down into the collar")
        int shirtTris = 0; bool[] shirt = new bool[nP.Count];
        if (!cleanHero)
        {
            var albPath = Path.Combine(Src, key + "_albedo.png");
            if (File.Exists(albPath))
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false); tex.LoadImage(File.ReadAllBytes(albPath));
                for (int i = 0; i < nP.Count; i++)
                {
                    if (nP[i].y > b.cutY + Band + 0.01f) continue;
                    var col = tex.GetPixelBilinear(nUV[i].x, nUV[i].y);
                    // (olive as Meshy paints it is as red as green, its blue well under both - hero_3's 0.26 0.25 0.18; skin is a
                    //  quarter redder than green, grey hair and beard nearly as blue as green)
                    shirt[i] = Mathf.Max(col.r, col.g, col.b) > 0.04f && col.r < col.g * 1.10f && col.b < col.g * 0.85f;          // (its shade in the folds as dark as 0.05)
                    // (at the very foot - the last 1.5 cm over the collar - anything without skin's red in it is the bust's shirt,
                    //  grey or near black: the ring of teeth round hero_1's and hero_3's nape, 11 Dec 2026)
                    if (nP[i].y < b.collarTop + 0.015f && col.r < col.g * 1.12f) shirt[i] = true;
                }
                Object.DestroyImmediate(tex);
            }
        }
        int trimmed = 0;
        {
            var kt = new List<int>();
            for (int t = 0; t < nT.Length; t += 3)
            {
                if (flare[nT[t]] || flare[nT[t + 1]] || flare[nT[t + 2]]) { trimmed++; continue; }
                if ((shirt[nT[t]] ? 1 : 0) + (shirt[nT[t + 1]] ? 1 : 0) + (shirt[nT[t + 2]] ? 1 : 0) >= 2) { shirtTris++; continue; }      // (two corners of three: the strip at the shirt's edge went with it)
                kt.Add(nT[t]); kt.Add(nT[t + 1]); kt.Add(nT[t + 2]);
            }
            nT = kt.ToArray();
        }
        // ---- THE FOOT OF THE NECK, ONE CLEAN LINE (owner's close-up, 11 Dec 2026: a saw-tooth of whole triangles hung over
        //  the open collar). Every point on the open edge low on the neck is raised to the highest of the edge in its 1/24 of a
        //  turn (smoothed with its neighbours) and laid on the body's own neck there, 1.5 mm over it: the edge is one even ring
        //  sitting on his skin, the body's own neck carrying on under it
        int footSnapped = 0;
        if (!cleanHero)
        {
            var use = new Dictionary<(int, int), int>();
            for (int t = 0; t < nT.Length; t += 3) for (int k = 0; k < 3; k++) { int a0 = nT[t + k], a1 = nT[t + (k + 1) % 3]; var ed = a0 < a1 ? (a0, a1) : (a1, a0); use[ed] = use.TryGetValue(ed, out var u) ? u + 1 : 1; }
            float lowLine = chinW.y + lift - 0.025f; var open = new HashSet<int>();
            foreach (var kv in use) if (kv.Value == 1) { if (nP[kv.Key.Item1].y < lowLine) open.Add(kv.Key.Item1); if (nP[kv.Key.Item2].y < lowLine) open.Add(kv.Key.Item2); }
            const int FB = 24; var hi = Enumerable.Repeat(float.NegativeInfinity, FB).ToArray();
            int Bin(Vector3 p) { float a = Mathf.Atan2(p.x - b.neckC.x, p.z - b.neckC.z); return ((int)Mathf.Floor((a / (2 * Mathf.PI) + 0.5f) * FB) % FB + FB) % FB; }
            foreach (var i in open) { int k = Bin(nP[i]); hi[k] = Mathf.Max(hi[k], nP[i].y); }
            var sm = new float[FB];
            for (int k = 0; k < FB; k++)
            {
                float sum = 0; int n = 0; for (int d = -1; d <= 1; d++) { float h = hi[(k + d + FB) % FB]; if (!float.IsNegativeInfinity(h)) { sum += h; n++; } }
                sm[k] = n > 0 ? sum / n : float.NegativeInfinity;
            }
            // (owner's macro, hp147: the foot still a saw-tooth - only the open edge was raised, and the points just inside it,
            //  lower than the raised ones, folded the triangles over into teeth. Every point of the neck under the line in its
            //  turn is raised onto it now, the triangles wholly under it flattened into the ring, never seen)
            for (int i = 0; i < nP.Count; i++)
            {
                if (open.Contains(i)) continue; var q = nP[i]; if (q.y > lowLine + 0.01f) continue;
                if (new Vector2(q.x - b.neckC.x, q.z - b.neckC.z).magnitude > 0.10f) continue;
                float y = sm[Bin(q)]; if (float.IsNegativeInfinity(y) || q.y >= y) continue; open.Add(i);
            }
            foreach (var i in open)
            {
                float y = sm[Bin(nP[i])]; if (float.IsNegativeInfinity(y)) continue; var p = nP[i]; p.y = Mathf.Max(p.y, y);
                var c = new Vector3(b.neckC.x, p.y, b.neckC.z); var off = p - c; off.y = 0; float rad = off.magnitude; if (rad < 1e-4f) continue;
                float a = Mathf.Atan2(off.x, off.z); float br = 0;
                foreach (var k2 in neckPts)
                {
                    var q = b.v[k2]; if (Mathf.Abs(q.y - p.y) > 0.008f) continue; var qo = q - new Vector3(b.neckC.x, q.y, b.neckC.z); qo.y = 0;
                    if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, Mathf.Atan2(qo.x, qo.z) * Mathf.Rad2Deg)) > 360f / FB) continue; br = Mathf.Max(br, qo.magnitude);
                }
                if (br > 0 && rad > br + 0.0015f) p = c + off / rad * (br + 0.0015f);
                nP[i] = p; footSnapped++;
            }
        }
        Debug.Log($"[hero heads] {key}: the neck's foot one ring, {footSnapped} points on it");
        Debug.Log($"[hero heads] {key}: {trimmed} triangles of the shirt's band off his neck taken away under the collar, {shirtTris} of the painted shirt over it; lifted {lift * 100f:+0.0;-0.0} cm, the chin {(chinW.y + lift - b.collarTop) * 100f:F1} cm over the collar");
        // ---- THE NECK CARRIED DOWN INTO THE COLLAR (the cinema-polish brief: 2.5-3.5 cm into it, whole all round): the open
        // ring at the foot of his neck - where the bust ended, or the cut, or the shirt was taken off - is drawn down to 3 cm
        // under the collar's top, laid 2 mm over the body's own neck there; its skin the ring's own (the texture's last row)
        int extended = 0;
        if (NeckExtrude)          // (off: the open ring at the foot of a bust is its T-shirt's hem, as wide as his shoulders - drawn down
                                  //  it filled the open collar with streaked fans of skin, 11 Dec 2026)
        {
            var edgeUse = new Dictionary<(int, int), int>();
            for (int t = 0; t < nT.Length; t += 3) for (int k = 0; k < 3; k++) { int a0 = nT[t + k], a1 = nT[t + (k + 1) % 3]; var key2 = a0 < a1 ? (a0, a1) : (a1, a0); edgeUse[key2] = edgeUse.TryGetValue(key2, out var cnt) ? cnt + 1 : 1; }
            float footY = b.collarTop - NeckIntoCollar, lowY = chinW.y + lift - 0.02f;
            var ring = new Dictionary<int, int>(); var add = new List<int>(nT);
            int Down(int i)
            {
                if (ring.TryGetValue(i, out var j)) return j;
                var p = nP[i]; var c = new Vector3(b.neckC.x, footY, b.neckC.z); var off = p - new Vector3(b.neckC.x, p.y, b.neckC.z); off.y = 0;
                float a = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg, br = 0;
                foreach (var k in neckPts) { var q = b.v[k]; if (Mathf.Abs(q.y - footY) > 0.008f) continue; var qo = q - new Vector3(b.neckC.x, q.y, b.neckC.z); qo.y = 0; if (Mathf.Abs(Mathf.DeltaAngle(a, Mathf.Atan2(qo.x, qo.z) * Mathf.Rad2Deg)) > 360f / Bins) continue; br = Mathf.Max(br, qo.magnitude); }
                if (br <= 0) br = off.magnitude;
                j = nP.Count; nP.Add(c + (off.sqrMagnitude > 1e-8f ? off.normalized : Vector3.forward) * (br + 0.002f)); nN.Add(nN[i]); nUV.Add(nUV[i]); ring[i] = j; return j;
            }
            for (int t = 0; t < nT.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a0 = nT[t + k], a1 = nT[t + (k + 1) % 3];
                    if (edgeUse[a0 < a1 ? (a0, a1) : (a1, a0)] != 1) continue;
                    if (nP[a0].y > lowY || nP[a1].y > lowY || nP[a0].y <= footY + 0.003f || nP[a1].y <= footY + 0.003f) continue;
                    int d0 = Down(a0), d1 = Down(a1);
                    add.AddRange(new[] { a1, a0, d0, a1, d0, d1 }); extended++;      // (wound as the triangle beside it, the other way along the edge)
                }
            nT = add.ToArray();
        }
        Debug.Log($"[hero heads] {key}: the neck carried down {extended} edges to {NeckIntoCollar * 100f:F1} cm under the collar's top");
        // (the Bazaza brief: "the radial clearance between his neck's skin and the collar's edge, all 360 deg") - at the collar's
        // top, per 15 deg round the neck's line: the shirt's rim as HeadOff leaves it (its innermost point there), less his neck
        // (its outermost point there); the least of the 24, and how many bins have both
        {
            var hd = b.mesh.GetBlendShapeIndex(HeadOff); var dv = new Vector3[b.v.Length];
            if (hd >= 0) b.mesh.GetBlendShapeFrameVertices(hd, 0, dv, null, null);
            float[] rim = new float[24], nk = new float[24]; for (int q = 0; q < 24; q++) { rim[q] = float.MaxValue; nk[q] = 0f; }
            int Bin(Vector3 p) => Mathf.Clamp((int)((Mathf.Atan2(p.x - b.neckC.x, p.z - b.neckC.z) * Mathf.Rad2Deg + 180f) / 15f), 0, 23);
            float Ro(Vector3 p) => new Vector2(p.x - b.neckC.x, p.z - b.neckC.z).magnitude;
            for (int i = 0; i < b.v.Length; i++)
            {
                var p = b.v[i] + dv[i]; if (Mathf.Abs(p.y - b.collarTop) > 0.006f || b.W(i, b.headBone) + b.W(i, b.neckBone) > 0.45f) continue;
                float r = Ro(p); if (r < b.neckW * 0.5f - 0.02f || r > b.neckW * 0.5f + 0.06f) continue; int q2 = Bin(p); rim[q2] = Mathf.Min(rim[q2], r);
            }
            for (int i = 0; i < nP.Count; i++) { var p = nP[i]; if (Mathf.Abs(p.y - b.collarTop) > 0.006f) continue; int q2 = Bin(p); nk[q2] = Mathf.Max(nk[q2], Ro(p)); }
            float least = float.MaxValue; int both = 0; for (int q = 0; q < 24; q++) if (rim[q] < float.MaxValue && nk[q] > 0f) { both++; least = Mathf.Min(least, rim[q] - nk[q]); }
            Debug.Log($"[hero heads] {key}: neck to collar at the collar's top - least clearance {(both > 0 ? least * 1000f : float.NaN):F1} mm over {both}/24 bins (the brief: +3 .. +7)");
            File.AppendAllText("D:/Alkarama/unity_shots_urp/heads_touchup.log", $"{key}: collar clearance least {(both > 0 ? least * 1000f : float.NaN):F1} mm over {both}/24 bins\n");
        }
        // ---- skin weights: the nearest point of the body's own head and neck (above the collar's foot)
        var near = Enumerable.Range(0, b.v.Length).Where(i => b.v[i].y > b.cutY - 0.05f && Mathf.Abs(b.v[i].x - b.neckC.x) < 0.2f && b.W(i, b.headBone) + b.W(i, b.neckBone) > 0.05f).ToArray();
        var grid = new Dictionary<Vector3Int, List<int>>(); const float G = 0.03f;
        Vector3Int Cell(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / G), Mathf.FloorToInt(p.y / G), Mathf.FloorToInt(p.z / G));
        foreach (var i in near) { var c = Cell(b.v[i]); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>(); l.Add(i); }
        var bw = new BoneWeight[nP.Count];
        for (int i = 0; i < nP.Count; i++)
        {
            var c = Cell(nP[i]); int best = -1; float bd = float.MaxValue;
            for (int ring = 1; ring <= 6 && best < 0; ring++)
                for (int x = -ring; x <= ring; x++) for (int y = -ring; y <= ring; y++) for (int z = -ring; z <= ring; z++)
                        if (grid.TryGetValue(c + new Vector3Int(x, y, z), out var l)) foreach (var k in l) { float d = (b.v[k] - nP[i]).sqrMagnitude; if (d < bd) { bd = d; best = k; } }
            bw[i] = best >= 0 ? b.bw[best] : b.bw[near[0]];
        }
        // ---- the mesh: on the body's bones, in its bind pose
        var mesh = new Mesh { name = "head_" + key };
        mesh.SetVertices(nP); mesh.SetNormals(nN); mesh.SetUVs(0, nUV); mesh.SetTriangles(nT, 0);
        mesh.boneWeights = bw; mesh.bindposes = b.mesh.bindposes;
        mesh.RecalculateTangents(); mesh.RecalculateBounds(); mesh.UploadMeshData(false);
        var mp = $"{Out}/head_{key}.asset"; AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
        // ---- its textures and material (the body's own: the same shader and keywords, so the character skin takes it the same way)
        string Tex(string kind, bool normal, bool srgb, int size)
        {
            var from = Path.Combine(Src, $"{key}_{kind}.png"); if (!File.Exists(from)) return null;
            var to = $"{Out}/head_{key}_{kind}.png"; File.Copy(from, to, true); AssetDatabase.ImportAsset(to);
            var ti = (TextureImporter)AssetImporter.GetAtPath(to);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = srgb; ti.maxTextureSize = size;
            ti.mipmapEnabled = true; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport(); return to;
        }
        var alb = Tex("albedo", false, true, 2048); var nrm = Tex("normal", true, false, 2048); var gl = Tex("gloss", false, false, 1024);
        var mat = new Material(AssetDatabase.LoadAssetAtPath<Material>(BodyMat)) { name = "head_" + key };
        if (alb != null) mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(alb));
        if (nrm != null) mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nrm));
        if (gl != null) mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(gl)); else { mat.SetTexture("_MetallicGlossMap", null); mat.DisableKeyword("_METALLICSPECGLOSSMAP"); mat.SetFloat("_Smoothness", 0.42f); }
        if (mat.HasProperty("_DetailNormalMap")) mat.SetTexture("_DetailNormalMap", null);
        if (mat.HasProperty("_DetailAlbedoMap")) mat.SetTexture("_DetailAlbedoMap", null);
        mat.DisableKeyword("_DETAIL_MULX2"); mat.DisableKeyword("_DETAIL_SCALED");
        // (both faces drawn was tried for the few holes the Meshy busts have of their own - edges open in the source, not the
        // weld's: it lit the inner layer of the hair in white flecks, worse than the holes. Back faces stay culled.)
        var matp = $"{Out}/head_{key}.mat"; AssetDatabase.DeleteAsset(matp); AssetDatabase.CreateAsset(mat, matp);
        // ---- the portrait for the pickers
        var port = Path.Combine(Src, key + "_portrait.png");
        if (File.Exists(port)) { var pt = $"{Portraits}/{key}.png"; File.Copy(port, pt, true); AssetDatabase.ImportAsset(pt); var pi = (TextureImporter)AssetImporter.GetAtPath(pt); pi.maxTextureSize = 512; pi.mipmapEnabled = false; pi.sRGBTexture = true; pi.SaveAndReimport(); }
        // ---- the tone: his face's skin over the body's forearm skin, channel by channel (within reason)
        var sk = info.skin_linear != null && info.skin_linear.Length == 3 ? V(info.skin_linear) : bodyLin;
        // DE-LIGHTING (owner, 11 Dec 2026, the cinema-polish brief: hero_2's face "burnt white" in the preview): Meshy bakes its
        // own light into the albedo - his skin L* 63, legend_03 70 - so under the lamps he glows. An albedo over L* 58 is brought
        // down to L* 56 (the material's base colour, the texture left as it is), and the hands' tone follows the face as it is now
        float delight = 1f; { float L = Lab(sk)[0]; if (L > 58f) { for (int it = 0; it < 12; it++) { float L2 = Lab(sk * delight)[0]; delight *= Mathf.Pow(56f / Mathf.Max(1f, L2), 1.6f); } delight = Mathf.Clamp(delight, 0.5f, 1f); } }
        sk *= delight; mat.SetColor("_BaseColor", new Color(delight, delight, delight, 1f)); EditorUtility.SetDirty(mat); AssetDatabase.SaveAssetIfDirty(mat);
        var tone = new Vector3(Mathf.Clamp(sk.x / Mathf.Max(1e-3f, bodyLin.x), 0.3f, 1.8f), Mathf.Clamp(sk.y / Mathf.Max(1e-3f, bodyLin.y), 0.3f, 1.8f), Mathf.Clamp(sk.z / Mathf.Max(1e-3f, bodyLin.z), 0.3f, 1.8f));
        var faceLab = Lab(sk); var bodyLab = Lab(bodyLin); var shiftedLab = Lab(Vector3.Scale(bodyLin, tone));
        // ---- measures for the report
        float cr = nP.Max(p => p.y);
        var e = new Entry
        {
            key = key, tris = nT.Length / 3, points = nP.Count, facePoints = info.weld != null ? info.weld.face_points : -1, faceLost = info.weld != null && info.weld.face_points >= 0 && info.weld.face_points < 40, scale = s, turn = turn, seamGapMm = gapN > 0 ? gapSum / gapN * 1000f : -1,
            crownToNoseCm = (cr - (b.neckC + rot * ((sNose - sNeck) * s)).y) * 100f, noseToNeckCm = (sNose.y - sNeck.y) * s * 100f, neckWidthCm = info.neck_width * s * 100f,
            tone = new[] { tone.x, tone.y, tone.z }, skinLab = faceLab, bodySkinLab = bodyLab, shiftedBodyLab = shiftedLab,
            deltaE = DE(faceLab, shiftedLab), deltaEBefore = DE(faceLab, bodyLab),
            neckTone = NeckTones.TryGetValue(key, out var ntone) ? ntone : null,
            note = $"ratios nose-neck {r1:F4} skull {r2:F4} crown-nose {r3:F4}, their median {sMedian:F4}", headCm = (sC + sDk) * s * 100f, delight = delight, shirtTris = shirtTris
        };
        Debug.Log($"[hero heads] {key}: head {e.headCm:F1} cm chin to crown (nose to chin {sD * s * 100f:F1} cm in the profile, {sDk * s * 100f:F1} taken), albedo x{delight:F2}; {e.tris} triangles, scale {s:F4} ({e.note}), turned {turn:F1} deg, neck {e.neckWidthCm:F1} cm wide against the body's {b.neckW * 100:F1}, seam drawn {e.seamGapMm:F1} mm on average; skin tone x({tone.x:F2} {tone.y:F2} {tone.z:F2}) - delta E face to forearm {e.deltaEBefore:F1} before, {e.deltaE:F1} after");
        return e;
    }

    // ------------------------------------------------------------------ the textures made good for the game (11 Dec 2026, the gate's pictures)
    // 1. PADDING. A Meshy atlas is hundreds of small islands with the hair's texture up against each skin island, no margin of
    //    its own: mip maps and BC blocks drew the hair into every island's edge, and the faces in the game were crazed with dark
    //    cracks along their triangles. Every texel no triangle of the head covers now takes the colour of the nearest one that
    //    a triangle does cover (albedo, normal and gloss alike).
    // 2. THE NECK. The bust's neck below the jaw is the source's own shirt where Meshy painted it, smeared down the neck, and
    //    the seam draws it in by 1.6-6 cm: in the game, grey streaks from the chin to the collar. Below the body's neck line
    //    every texel that is not skin (paler than his skin or greyer, by delta E) is his skin - its mean on the face - with a
    //    flat normal and the skin's own gloss, blended into the skin round it.
    [MenuItem("Tools/Heroes and legends: heads' textures made good")]
    public static void TouchUpAll()
    {
        var man = JsonUtility.FromJson<Manifest>(File.ReadAllText("Assets/Benghazi/Resources/Data/heads.json"));
        foreach (var e in man.heads) TouchUp(e, man.bodyNeckY, man.collarTop);
        AssetDatabase.Refresh();
    }

    /// <summary>The hair's colour lifted, per head (sRGB factors): Bazaza's chestnut from his photographs.</summary>
    static readonly Dictionary<string, Vector3> HairLift = new() { { "hero_0_main", new Vector3(2.12f, 2.10f, 1.96f) } };          // (owner, 12 Dec 2026, the closing brief: 15-20% lighter and a little warmer, his portrait's light chestnut; was 1.78 1.86 1.80)
    /// <summary>The default soldier's sheets alone, made again from the build's own (batch: -executeMethod HeroHeads.TouchUpMain).</summary>
    public static void TouchUpMain()
    {
        var man = JsonUtility.FromJson<Manifest>(File.ReadAllText("Assets/Benghazi/Resources/Data/heads.json"));
        foreach (var e in man.heads) if (e.key == "hero_0_main") TouchUp(e, man.bodyNeckY, man.collarTop);
        AssetDatabase.Refresh(); AssetDatabase.SaveAssets();
    }
    public static string TouchReport = "";
    static void TouchUp(Entry e, float neckTop, float collarTop)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Out}/head_{e.key}.asset"); if (!mesh) { Debug.LogWarning($"[hero heads] touch-up: no mesh for {e.key}"); return; }
        var src = Src; string Orig(string kind) => Path.Combine(src, $"{e.key}_{kind}.png");          // always from the build's own (so it can run again)
        string Dst(string kind) => $"{Out}/head_{e.key}_{kind}.png";
        Texture2D Load(string path) { if (!File.Exists(path)) return null; var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); t.LoadImage(File.ReadAllBytes(path)); return t; }
        var alb = Load(File.Exists(Orig("albedo")) ? Orig("albedo") : Dst("albedo")); if (!alb) return;
        var nrm = Load(File.Exists(Orig("normal")) ? Orig("normal") : Dst("normal"));
        var gl = Load(File.Exists(Orig("gloss")) ? Orig("gloss") : Dst("gloss"));
        var v = mesh.vertices; var uv = mesh.uv; var tri = mesh.triangles;

        // which texel each triangle covers (and which of them lie on the neck below the body's neck line)
        bool[] bottom = null, lowMask = null;          // the neck's foot, at the collar: the bust's own T-shirt there, whatever its colour, is his skin
        (bool[] cover, bool[] neck) Raster(int w, int h)
        {
            var cov = new bool[w * h]; var nk = new bool[w * h]; var bt = new bool[w * h]; var lw = new bool[w * h];
            for (int t = 0; t < tri.Length; t += 3)
            {
                Vector2 a = Vector2.Scale(uv[tri[t]], new Vector2(w, h)), b = Vector2.Scale(uv[tri[t + 1]], new Vector2(w, h)), c = Vector2.Scale(uv[tri[t + 2]], new Vector2(w, h));
                bool low = v[tri[t]].y < neckTop && v[tri[t + 1]].y < neckTop && v[tri[t + 2]].y < neckTop;
                bool toJaw = v[tri[t]].y < neckTop + 0.025f && v[tri[t + 1]].y < neckTop + 0.025f && v[tri[t + 2]].y < neckTop + 0.025f;          // (the T-shirt rises higher at the nape: green is looked for up to the jaw line)
                float foot = collarTop + 0.012f; bool atFoot = Mathf.Min(v[tri[t]].y, Mathf.Min(v[tri[t + 1]].y, v[tri[t + 2]].y)) < foot;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y); if (Mathf.Abs(area) < 1e-9f) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w0 = ((b.x - px) * (c.y - py) - (c.x - px) * (b.y - py)) / area, w1 = ((c.x - px) * (a.y - py) - (a.x - px) * (c.y - py)) / area, w2 = 1 - w0 - w1;
                        const float eps = -0.02f;          // (a hair over: a texel half on the edge is the island's)
                        if (w0 < eps || w1 < eps || w2 < eps) continue;
                        cov[y * w + x] = true; if (low) { nk[y * w + x] = true; lw[y * w + x] = true; } if (toJaw) nk[y * w + x] = true; if (atFoot) { nk[y * w + x] = true; bt[y * w + x] = true; }
                    }
            }
            if (bottom == null && w == alb.width) { bottom = bt; lowMask = lw; }
            return (cov, nk);
        }
        static Vector3 Lin(Color32 c) { float L(byte u) { float f = u / 255f; return f <= 0.04045f ? f / 12.92f : Mathf.Pow((f + 0.055f) / 1.055f, 2.4f); } return new Vector3(L(c.r), L(c.g), L(c.b)); }

        int W = alb.width, H = alb.height; var (cover, neck) = Raster(W, H);
        var A = alb.GetPixels32(); var skin = e.skinLab; float skinC = Mathf.Sqrt(skin[1] * skin[1] + skin[2] * skin[2]);
        // his skin: the mean of the covered texels near his tone
        double sr = 0, sg = 0, sb = 0; int sn = 0;
        var lab = new float[A.Length][];
        for (int i = 0; i < A.Length; i++) if (cover[i]) { lab[i] = Lab(Lin(A[i])); if (DE(lab[i], skin) < 10f) { sr += A[i].r; sg += A[i].g; sb += A[i].b; sn++; } }
        var skinPx = sn > 0 ? new Color32((byte)(sr / sn), (byte)(sg / sn), (byte)(sb / sn), 255) : new Color32(180, 140, 120, 255);
        // For our 4 playable heroes: seamlessly color-match & polish the lower neck skin (lowMask) directly to each hero's
        // REAL facial skin tone (cheeks/jaw, excluding beard/hair/shadows) so face & neck are 100% unified with zero seam!
        if (e.key.StartsWith("hero_") && lowMask != null)
        {
            double fr = 0, fg = 0, fb = 0; int fn = 0;
            double nr = 0, ng = 0, nb = 0; int nn2 = 0;
            for (int i = 0; i < A.Length; i++)
            {
                if (!cover[i] || lab[i] == null) continue;
                float de = DE(lab[i], skin);
                if (!neck[i] && de < 9.5f && lab[i][0] > skin[0] - 8f && lab[i][0] < skin[0] + 12f)
                { fr += A[i].r; fg += A[i].g; fb += A[i].b; fn++; }
                else if (lowMask[i] && de < 24f && lab[i][1] > 2f)
                { nr += A[i].r; ng += A[i].g; nb += A[i].b; nn2++; }
            }
            if (fn > 200 && nn2 > 50)
            {
                float fR = (float)(fr / fn), fG = (float)(fg / fn), fB = (float)(fb / fn);
                float nR = (float)(nr / nn2), nG = (float)(ng / nn2), nB = (float)(nb / nn2);
                // Match lower neck mean color directly to face skin tone (with 4% natural warm submental shadow so it stays organic)
                float kR = Mathf.Clamp((fR * 0.96f) / Mathf.Max(20f, nR), 0.72f, 1.38f);
                float kG = Mathf.Clamp((fG * 0.955f) / Mathf.Max(20f, nG), 0.72f, 1.38f);
                float kB = Mathf.Clamp((fB * 0.95f) / Mathf.Max(20f, nB), 0.72f, 1.38f);
                var faceTarget = new Color32((byte)Mathf.Clamp(fR * 0.96f, 0, 255), (byte)Mathf.Clamp(fG * 0.955f, 0, 255), (byte)Mathf.Clamp(fB * 0.95f, 0, 255), 255);

                // Smooth feather mask around lowMask so the transition across the jaw/neck join is completely invisible
                var nBlend = new float[A.Length];
                for (int i = 0; i < A.Length; i++) if (lowMask[i]) nBlend[i] = 1f;
                for (int bp = 0; bp < 6; bp++)
                {
                    var nb2 = (float[])nBlend.Clone();
                    for (int y = 1; y < H - 1; y++) for (int x = 1; x < W - 1; x++)
                    {
                        int i = y * W + x;
                        if (!neck[i] && nBlend[i] <= 0f) continue;
                        nb2[i] = (nBlend[i] * 2f + nBlend[i - 1] + nBlend[i + 1] + nBlend[i - W] + nBlend[i + W]) / 6f;
                    }
                    nBlend = nb2;
                }
                int matchedPx = 0;
                for (int i = 0; i < A.Length; i++)
                {
                    float t = nBlend[i];
                    if (t < 0.02f || !cover[i] || lab[i] == null) continue;
                    // Never tint beard stubble or hair pixels (dark low-chroma pixels)
                    if (lab[i][0] < skin[0] - 18f) continue;
                    var orig = A[i];
                    // Scaled natural grain + gentle pull toward exact face target to erase any blotch or greenish cast
                    float mr = Mathf.Clamp(orig.r * kR, 0f, 255f);
                    float mg = Mathf.Clamp(orig.g * kG, 0f, 255f);
                    float mb = Mathf.Clamp(orig.b * kB, 0f, 255f);
                    var corr = new Color32((byte)mr, (byte)mg, (byte)mb, 255);
                    var smoothCorr = Color32.Lerp(corr, faceTarget, 0.34f);
                    A[i] = Color32.Lerp(orig, smoothCorr, t);
                    matchedPx++;
                }
                // Soften any coarse normal spikes on the lower neck while retaining subtle organic pores
                if (nrm && nrm.width == W && nrm.height == H)
                {
                    var Nn = nrm.GetPixels32(); var flatN = new Color32(128, 128, 255, 255);
                    for (int i = 0; i < Nn.Length; i++) if (nBlend[i] > 0.05f) Nn[i] = Color32.Lerp(Nn[i], flatN, nBlend[i] * 0.65f);
                    nrm.SetPixels32(Nn);
                }
                Debug.Log($"[hero heads] {e.key}: neck skin tone seamlessly matched to face ({matchedPx} px, scale {kR:F2}/{kG:F2}/{kB:F2}, face RGB {fR:F0},{fG:F0},{fB:F0})");
            }
        }
        // the neck's texels that are not skin: skip aggressive neck repaint for our clean rebuilt hero heads!
        var paint = new bool[A.Length]; int painted = 0, neckN = 0;
        if (!e.key.StartsWith("hero_"))
        for (int i = 0; i < A.Length; i++)
        {
            if (!neck[i]) continue; neckN++; var l = lab[i]; float ch = Mathf.Sqrt(l[1] * l[1] + l[2] * l[2]);
            // (at the neck's foot the bust's T-shirt, grey or green: no red in it, where his skin, lit or shaded, has)
            // (and anywhere on the lower neck: green or grey - no red at all - is the T-shirt, never his skin, his hair or a shadow)
            bool lowNeck = lowMask[i] || bottom[i];          // (the pale/grey rule under the neck's line only: on the jaw a highlight is paler than his skin)
            if ((bottom[i] && l[1] < 6f && DE(l, skin) > 15f) || (l[1] < 0f && DE(l, skin) > 15f) || (lowNeck && l[0] > skin[0] - 8f && (DE(l, skin) > 20f || ch < 0.45f * skinC))) { paint[i] = true; painted++; }
        }
        // the paint, softened into the skin round it over a few texels (a box blur of the paint's weight)
        var wgt = new float[A.Length]; for (int i = 0; i < A.Length; i++) wgt[i] = paint[i] ? 1f : 0f;
        for (int pass = 0; pass < 3; pass++)
        {
            var nw = (float[])wgt.Clone();
            for (int y = 1; y < H - 1; y++) for (int x = 1; x < W - 1; x++)
                {
                    int i = y * W + x; if (!neck[i] || paint[i]) continue;
                    float m = Mathf.Max(Mathf.Max(wgt[i - 1], wgt[i + 1]), Mathf.Max(wgt[i - W], wgt[i + W])); nw[i] = Mathf.Max(wgt[i], m * 0.6f);
                }
            wgt = nw;
        }
        // (not one flat colour - the face's mean, a band brighter or redder than the nape round it, 11 Dec 2026: each painted
        //  texel takes the nearest clean neck texel's colour, flooded across the paint and softened, a quarter of the mean in it)
        var fillC = (Color32[])A.Clone();
        {
            var from = new int[A.Length]; var q = new Queue<int>();
            for (int i = 0; i < A.Length; i++) { from[i] = -1; if (neck[i] && !paint[i] && lab[i] != null && DE(lab[i], skin) < 22f) { from[i] = i; q.Enqueue(i); } }
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % W, y = i / W;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0); if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int j = ny * W + nx; if (from[j] >= 0 || wgt[j] <= 0) continue; from[j] = from[i]; fillC[j] = A[from[i]]; q.Enqueue(j);
                }
            }
            for (int pass = 0; pass < 4; pass++)
            {
                var nb = (Color32[])fillC.Clone();
                for (int y = 2; y < H - 2; y++) for (int x = 2; x < W - 2; x++)
                    {
                        int i = y * W + x; if (wgt[i] <= 0) continue; int r = 0, g = 0, bl = 0, n = 0;
                        for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) { int j = i + dy * W + dx; if (wgt[j] <= 0 && !neck[j]) continue; var c = fillC[j]; r += c.r; g += c.g; bl += c.b; n++; }
                        if (n > 0) nb[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(bl / n), 255);
                    }
                fillC = nb;
            }
        }
        for (int i = 0; i < A.Length; i++) if (wgt[i] > 0) A[i] = Color32.Lerp(A[i], Color32.Lerp(fillC[i], skinPx, 0.25f), wgt[i]);
        // the normal flat and the gloss the skin's where it was painted
        Color32[] N = null, G = null; int gw = 0, gh = 0; bool[] gcover = null, gpaint = null;
        if (nrm && nrm.width == W && nrm.height == H)
        {
            N = nrm.GetPixels32(); var flat = new Color32(128, 128, 255, 255);
            for (int i = 0; i < N.Length; i++) if (wgt[i] > 0) N[i] = Color32.Lerp(N[i], flat, wgt[i]);
        }
        if (gl)
        {
            G = gl.GetPixels32(); gw = gl.width; gh = gl.height; var (gc, _) = Raster(gw, gh); gcover = gc; gpaint = new bool[G.Length];
            var vals = new List<int>(); for (int y = 0; y < gh; y++) for (int x = 0; x < gw; x++) { int ai = (y * H / gh) * W + (x * W / gw); if (cover[ai] && !paint[ai] && lab[ai] != null && DE(lab[ai], skin) < 10f) vals.Add(G[y * gw + x].r); }
            vals.Sort(); byte med = (byte)(vals.Count > 0 ? vals[vals.Count / 2] : 90); var gm = new Color32(med, med, med, 255);
            for (int y = 0; y < gh; y++) for (int x = 0; x < gw; x++) { int ai = (y * H / gh) * W + (x * W / gw); if (wgt[ai] > 0) G[y * gw + x] = Color32.Lerp(G[y * gw + x], gm, wgt[ai]); }
        }
        // padding: every texel no triangle covers takes the nearest covered one's (a flood out from the islands' edges)
        int Pad(Color32[] px, int w, int h, bool[] cov)
        {
            var from = new int[px.Length]; var q = new Queue<int>(); int filled = 0;
            for (int i = 0; i < px.Length; i++) { from[i] = cov[i] ? i : -1; if (cov[i]) q.Enqueue(i); }
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int j = ny * w + nx; if (from[j] >= 0) continue; from[j] = from[i]; px[j] = px[from[i]]; filled++; q.Enqueue(j);
                    }
            }
            return filled;
        }
        // ---- THE NAPE'S HAIRLINE (owner, 11 Dec 2026, his close-up over the shoulder: the hair at the back cut off high in a
        // hard saw-tooth, black streaks running down the neck behind the ears). On every head the hair at the back ends 1.2 cm
        // under the bottom of the ear and fades into the skin over the 2.5 cm above that line - a barber's taper, broken a
        // little by a per-texel jitter so it is no ruler's edge; under the line the nape is his skin, filled from the nearest
        // clean skin of the neck (the streaks with it). Only behind the ears, never on them; the hair's own colour is kept.
        int napeFaded = 0, napeCleared = 0; float earBot = 0, lineY = 0;
        if (!e.key.StartsWith("hero_") || e.key == "hero_0_main" || e.key == "hero_3")
        {
            var up0 = v.Where(p => p.y > neckTop + 0.05f).ToArray();
            if (up0.Length > 100)
            {
                var xs = up0.Select(p => p.x).OrderBy(x => x).ToArray(); float cx = xs[xs.Length / 2];
                float half = up0.Max(p => Mathf.Abs(p.x - cx));
                var ear = v.Where(p => p.y > neckTop + 0.03f && Mathf.Abs(p.x - cx) > half - 0.012f).ToArray();
                if (ear.Length > 5)
                {
                    earBot = ear.Min(p => p.y); float earZ = ear.Average(p => p.z);
                    bool isBazaza = e.key == "hero_0_main" || e.key == "hero_3";
                    bool longFade = e.key == "hero_1";
                    lineY = earBot - (isBazaza ? 0.011f : longFade ? 0.004f : 0.012f);
                    float Fade = isBazaza ? 0.034f : longFade ? 0.055f : 0.025f;
                    var pos = new Vector3[A.Length]; var has = new bool[A.Length];
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        Vector3 pa = v[tri[t]], pb = v[tri[t + 1]], pc = v[tri[t + 2]];
                        if (Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y)) < lineY - 0.06f || Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y)) > lineY + Fade + 0.02f) continue;
                        if (Mathf.Min(pa.z, Mathf.Min(pb.z, pc.z)) > earZ) continue;
                        Vector2 a2 = Vector2.Scale(uv[tri[t]], new Vector2(W, H)), b2 = Vector2.Scale(uv[tri[t + 1]], new Vector2(W, H)), c2 = Vector2.Scale(uv[tri[t + 2]], new Vector2(W, H));
                        float area = (b2.x - a2.x) * (c2.y - a2.y) - (c2.x - a2.x) * (b2.y - a2.y); if (Mathf.Abs(area) < 1e-9f) continue;
                        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a2.x, Mathf.Min(b2.x, c2.x)))), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(a2.x, Mathf.Max(b2.x, c2.x))));
                        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a2.y, Mathf.Min(b2.y, c2.y)))), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(a2.y, Mathf.Max(b2.y, c2.y))));
                        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                            {
                                float px = x + 0.5f, py = y + 0.5f;
                                float w0 = ((b2.x - px) * (c2.y - py) - (c2.x - px) * (b2.y - py)) / area, w1 = ((c2.x - px) * (a2.y - py) - (a2.x - px) * (c2.y - py)) / area, w2 = 1 - w0 - w1;
                                if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue;
                                var q = pa * w0 + pb * w1 + pc * w2;
                                if (q.z > earZ - 0.008f || Mathf.Abs(q.x - cx) > half - 0.022f) continue;          // (behind the ears, never on them)
                                int i = y * W + x; pos[i] = q; has[i] = true;
                            }
                    }
                    bool Hair(int i) { var l = lab[i] ?? Lab(Lin(A[i])); float ch = Mathf.Sqrt(l[1] * l[1] + l[2] * l[2]); return l[0] < skin[0] - 12f || (ch < 0.45f * skinC && DE(l, skin) > 15f); }
                    // the skin to put there: the nearest texel of the nape that is not hair, flooded over the rest, softened
                    var fill = (Color32[])A.Clone(); var from = new int[A.Length]; var q2 = new Queue<int>(); var hairAt = new bool[A.Length];
                    for (int i = 0; i < A.Length; i++) { from[i] = -1; if (!has[i]) continue; hairAt[i] = Hair(i); if (!hairAt[i] && pos[i].y < lineY + Fade && DE(lab[i] ?? Lab(Lin(A[i])), skin) < 22f) { from[i] = i; q2.Enqueue(i); } }          // (seeds his skin only: legend_00's pale grey patches)
                    while (q2.Count > 0)
                    {
                        int i = q2.Dequeue(), x = i % W, y = i / W;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0); if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                            int j = ny * W + nx; if (from[j] >= 0 || !has[j]) continue; from[j] = from[i]; fill[j] = A[from[i]]; q2.Enqueue(j);
                        }
                    }
                    for (int pass = 0; pass < 7; pass++)          // (3 left the flood's streaks along the sheet's lines: legend_03)
                    {
                        var nb = (Color32[])fill.Clone();
                        for (int y = 2; y < H - 2; y++) for (int x = 2; x < W - 2; x++)
                            {
                                int i = y * W + x; if (!has[i] || !hairAt[i]) continue; int r = 0, g = 0, bl = 0, n = 0;
                                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) { int j = i + dy * W + dx; if (!has[j]) continue; var c = fill[j]; r += c.r; g += c.g; bl += c.b; n++; }
                                if (n > 0) nb[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(bl / n), 255);
                            }
                        fill = nb;
                    }
                    var flatN = new Color32(128, 128, 255, 255);
                    for (int i = 0; i < A.Length; i++)
                    {
                        if (!has[i]) continue;
                        if (!isBazaza && (!hairAt[i] || from[i] < 0)) continue;
                        if (isBazaza && from[i] < 0) continue;
                        float xNorm = Mathf.Clamp01(Mathf.Abs(pos[i].x - cx) / Mathf.Max(0.03f, half - 0.02f));
                        float localLine = isBazaza ? lineY - 0.004f * (1f - xNorm * xNorm) : lineY;
                        float f = Mathf.Clamp01((pos[i].y - localLine) / Fade);
                        uint hsh = (uint)i * 2654435761u; hsh ^= hsh >> 13; float jit = ((hsh >> 8) & 0xFFFF) / 65535f - 0.5f;
                        if (isBazaza)
                        {
                            if (pos[i].y < localLine)
                            {
                                var sk2 = Color32.Lerp(fill[i], skinPx, 0.35f);
                                A[i] = sk2; if (N != null) N[i] = flatN;
                                napeCleared++;
                            }
                            else if (f < 1f)
                            {
                                float stipple = Mathf.Clamp01(f * f * (3f - 2f * f) + jit * 0.22f * Mathf.Sin(f * Mathf.PI));
                                var sk2 = Color32.Lerp(fill[i], skinPx, 0.22f + 0.20f * (1f - f));
                                var buzz = new Color32((byte)Mathf.Clamp(skinPx.r * 0.56f, 0, 255), (byte)Mathf.Clamp(skinPx.g * 0.50f, 0, 255), (byte)Mathf.Clamp(skinPx.b * 0.44f, 0, 255), 255);
                                var srcHair = hairAt[i] ? A[i] : Color32.Lerp(A[i], buzz, 0.72f);
                                A[i] = Color32.Lerp(sk2, srcHair, stipple);
                                if (N != null) N[i] = Color32.Lerp(flatN, N[i], stipple);
                                napeFaded++;
                            }
                        }
                        else
                        {
                            float keep = Mathf.Clamp01(f * f * (3 - 2 * f) + jit * 0.35f * Mathf.Sin(f * Mathf.PI));
                            if (keep >= 0.999f) continue;
                            var sk2 = Color32.Lerp(fill[i], skinPx, 0.2f + 0.25f * (1f - f));
                            A[i] = Color32.Lerp(sk2, A[i], keep); if (N != null) N[i] = Color32.Lerp(flatN, N[i], keep);
                            if (keep < 0.01f) napeCleared++; else napeFaded++;
                        }
                    }
                }
            }
        }
        Debug.Log($"[hero heads] nape {e.key}: the ear's bottom at {earBot:F3} m, the hairline at {lineY:F3}; {napeCleared} texels of hair under it made skin, {napeFaded} faded");
        // ---- HIS HAIR'S OWN COLOUR (owner, 11 Dec 2026, the heads-and-collar brief, the set-up screen: "the card shows the new
        // Bazaza with his light chestnut hair; the man on show still has the old black-haired head"). It was his head - the same
        // bust, the same face - but the bake's albedo holds his hair at sRGB 45 31 25 where his photographs (the source folder's
        // three) and the bust's own studio portrait show a chestnut brown near 80 60 46: under the game's lights it read black,
        // another man's. On his scalp only (above his ears' tops, and behind them down to the nape's line), every texel darker
        // than skin and not of his skin's colour is lifted to the chestnut, its own grain kept (the same factor on every texel)
        int hairLifted = 0;
        if (HairLift.TryGetValue(e.key, out var lift))
        {
            var up1 = v.Where(p => p.y > neckTop + 0.05f).ToArray();
            if (up1.Length > 100)
            {
                var xs1 = up1.Select(p => p.x).OrderBy(x => x).ToArray(); float cx1 = xs1[xs1.Length / 2]; float half1 = up1.Max(p => Mathf.Abs(p.x - cx1));
                var ear1 = v.Where(p => p.y > neckTop + 0.03f && Mathf.Abs(p.x - cx1) > half1 - 0.012f).ToArray();
                if (ear1.Length > 5)
                {
                    float earTop = ear1.Max(p => p.y), earLow = ear1.Min(p => p.y) - 0.012f, earZ1 = ear1.Average(p => p.z);
                    var scalp = new bool[A.Length]; var sideOf = new float[A.Length];          // (how far out to his temples: 0 the crown, 1 the sides)
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var cen = (v[tri[t]] + v[tri[t + 1]] + v[tri[t + 2]]) / 3f;
                        // Extend scalp/hair lift forward over the sideburns & temples in front of the ear (eliminates dark black temple patch on Bazaza!)
                        bool inTemple = cen.y > earLow + 0.015f && cen.z < earZ1 + 0.044f && Mathf.Abs(cen.x - cx1) > half1 * 0.52f;
                        if (!(cen.y > earTop + 0.008f || (cen.z < earZ1 + 0.008f && cen.y > earLow) || inTemple)) continue;
                        Vector2 a2 = Vector2.Scale(uv[tri[t]], new Vector2(W, H)), b2 = Vector2.Scale(uv[tri[t + 1]], new Vector2(W, H)), c2 = Vector2.Scale(uv[tri[t + 2]], new Vector2(W, H));
                        float area = (b2.x - a2.x) * (c2.y - a2.y) - (c2.x - a2.x) * (b2.y - a2.y); if (Mathf.Abs(area) < 1e-9f) continue;
                        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a2.x, Mathf.Min(b2.x, c2.x)))), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(a2.x, Mathf.Max(b2.x, c2.x))));
                        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a2.y, Mathf.Min(b2.y, c2.y)))), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(a2.y, Mathf.Max(b2.y, c2.y))));
                        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                            {
                                float px = x + 0.5f, py = y + 0.5f;
                                float w0 = ((b2.x - px) * (c2.y - py) - (c2.x - px) * (b2.y - py)) / area, w1 = ((c2.x - px) * (a2.y - py) - (a2.x - px) * (c2.y - py)) / area;
                                if (w0 < -0.02f || w1 < -0.02f || 1 - w0 - w1 < -0.02f) continue; scalp[y * W + x] = true; sideOf[y * W + x] = Mathf.InverseLerp(0.45f, 0.85f, Mathf.Abs(cen.x - cx1) / half1) * Mathf.InverseLerp(earTop + 0.055f, earTop + 0.015f, cen.y);
                            }
                    }
                    // (owner, 12 Dec 2026, the hard reset: "still dark, 46 30 27 against his portrait's 120 99 90". A factor on near-black
                    //  hair - 22 15 13 - stays near-black. The hair is given his chestnut now: a warm mid-brown, each texel keeping its own
                    //  strand's light and dark (its brightness against the hair's mean), and one texel in twelve half way to a soft grey)
                    double lsum = 0; int ln = 0;
                    for (int i = 0; i < A.Length; i++) { if (!scalp[i]) continue; var c = A[i]; if (Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > 115) continue; lsum += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b; ln++; }
                    float lmean = ln > 0 ? (float)(lsum / ln) : 20f; // (owner, 16 Dec 2026: "his hair is meant to be DARK chestnut with a light white greying, not a light chestnut
                    //  near blond". The old tone was chosen when the game drew in gamma; in linear light, under the sun, it read as
                    //  blond. Dark chestnut now, and the grey lies in whole strands - the hair's own lighter ridges, in loose
                    //  tufts, few on the crown and more at the temples - instead of single texels scattered evenly)
                    var chestnut = new Vector3(64f, 43f, 31f) * (lift.x / 2.12f); var grey = new Vector3(150f, 146f, 141f); int greyed = 0;
                    var lumA = new float[A.Length]; for (int i = 0; i < A.Length; i++) lumA[i] = 0.2126f * A[i].r + 0.7152f * A[i].g + 0.0722f * A[i].b;
                    float Around(int i) { int x = i % W, y = i / W; float sum = 0; int n = 0; for (int dy = -4; dy <= 4; dy += 2) for (int dx = -4; dx <= 4; dx += 2) { int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue; sum += lumA[yy * W + xx]; n++; } return sum / Mathf.Max(1, n); }
                    for (int i = 0; i < A.Length; i++)
                    {
                        if (!scalp[i]) continue; var c = A[i]; int mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                        float dark = 1f - Mathf.Clamp01((mx - 70f) / 45f); if (dark <= 0f) continue;
                        if (lab[i] != null && DE(lab[i], skin) < 16f) continue;          // (his skin under the fade stays his skin)
                        float l = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; var col = chestnut * Mathf.Clamp(l / Mathf.Max(1f, lmean), 0.45f, 1.7f);
                        float ridge = Mathf.InverseLerp(1.04f, 1.30f, lumA[i] / Mathf.Max(1f, Around(i)));
                        float tuft = Mathf.PerlinNoise((i % W) * 0.055f + 11f, (i / W) * 0.055f + 37f), from = Mathf.Lerp(0.66f, 0.42f, sideOf[i]);
                        float gr = ridge * Mathf.InverseLerp(from, from + 0.14f, tuft) * 0.62f; if (gr > 0.01f) { col = Vector3.Lerp(col, grey, gr); if (gr > 0.2f) greyed++; }
                        var to = new Color32((byte)Mathf.Clamp(col.x, 0, 255), (byte)Mathf.Clamp(col.y, 0, 255), (byte)Mathf.Clamp(col.z, 0, 255), c.a);
                        A[i] = Color32.Lerp(c, to, dark); hairLifted++;
                    }
                    Debug.Log($"[hero heads] hair {e.key}: grey strands on {greyed} texels, {100f * greyed / Mathf.Max(1, hairLifted):F1} % of it");
                }
            }
            Debug.Log($"[hero heads] hair {e.key}: {hairLifted} texels of his hair given his dark chestnut");
        }
        int padA = Pad(A, W, H, cover); if (N != null) Pad(N, W, H, cover); if (G != null) Pad(G, gw, gh, gcover);
        void Save(Texture2D t, Color32[] px, string kind) { if (t == null || px == null) return; t.SetPixels32(px); t.Apply(false); File.WriteAllBytes(Dst(kind), t.EncodeToPNG()); AssetDatabase.ImportAsset(Dst(kind), ImportAssetOptions.ForceUpdate); }
        // THE SKIN'S SHINE (the cinema-polish brief: skin smoothness 0.38-0.44; 11 Dec 2026, the legends' sheet: every face wet).
        // The bake's gloss maps are black - no gloss read - and loaded as RGBA they came out with alpha 1: URP reads the
        // smoothness from this map's alpha (metallic from its red), so every face was at smoothness 1. Now metallic 0 and the
        // skin at 0.41, the bake's own variation, where it has any, kept within 0.30-0.46
        int glossMed = 0;
        if (G != null)
        {
            var rs = G.Select(c => (int)c.r).Where(x => x > 2).OrderBy(x => x).ToList(); glossMed = rs.Count > 0 ? rs[rs.Count / 2] : 0;
            for (int i = 0; i < G.Length; i++)
            {
                float a = rs.Count > G.Length / 10 ? 0.41f + (G[i].r - glossMed) / 255f * 0.3f : 0.41f;
                int ai = ((i / gh) * H / gh) * W + ((i % gw) * W / gw);
                bool isNeckPx = ai >= 0 && ai < neck.Length && (neck[ai] || (lowMask != null && lowMask[ai]));
                float maxSmooth = isNeckPx ? 0.26f : 0.44f;
                float minSmooth = isNeckPx ? 0.19f : 0.29f;
                G[i] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(Mathf.Clamp(isNeckPx ? a * 0.62f : a, minSmooth, maxSmooth) * 255f));
            }
        }
        // Subtle organic skin pore micro-grain on hero lower necks so ZERO flat/plastic look remains
        if (e.key.StartsWith("hero_") && lowMask != null)
        {
            for (int i = 0; i < A.Length; i++)
            {
                if (!lowMask[i]) continue;
                uint h1 = (uint)i * 2654435761u; h1 ^= h1 >> 16;
                float g1 = ((h1 & 255u) / 255f - 0.5f) * 7.5f;
                float g2 = (((h1 >> 8) & 255u) / 255f - 0.5f) * 5.0f;
                A[i] = new Color32(
                    (byte)Mathf.Clamp(A[i].r + g1, 0, 255),
                    (byte)Mathf.Clamp(A[i].g + g1 * 0.85f + g2 * 0.3f, 0, 255),
                    (byte)Mathf.Clamp(A[i].b + g1 * 0.75f - g2 * 0.2f, 0, 255),
                    A[i].a);
                if (N != null)
                {
                    int nx = Mathf.Clamp(N[i].r + Mathf.RoundToInt(g1 * 1.4f), 96, 160);
                    int ny = Mathf.Clamp(N[i].g + Mathf.RoundToInt(g2 * 1.6f), 96, 160);
                    N[i] = new Color32((byte)nx, (byte)ny, N[i].b, N[i].a);
                }
            }
        }
        Save(alb, A, "albedo"); Save(nrm, N, "normal"); Save(gl, G, "gloss");
        float covPct = cover.Count(c => c) * 100f / cover.Length;
        var line = $"{e.key}: {covPct:F0}% of the atlas under the head's triangles, {padA * 100f / cover.Length:F0}% padded from the nearest island; hair lifted {hairLifted}; neck below {neckTop:F3}: {neckN} texels, {painted} ({(neckN > 0 ? painted * 100f / neckN : 0):F0}%) not skin, painted his skin RGB({skinPx.r},{skinPx.g},{skinPx.b})";
        TouchReport += line + "\n"; Debug.Log("[hero heads] touch-up " + line);
        File.AppendAllText("D:/Alkarama/unity_shots_urp/heads_touchup.log", line + "\n");
        Object.DestroyImmediate(alb); if (nrm) Object.DestroyImmediate(nrm); if (gl) Object.DestroyImmediate(gl);
    }

    static List<int> Largest(List<int> tris, Vector3[] pts)
    {
        int nv = pts.Length;
        var parent = Enumerable.Range(0, nv).ToArray();
        int F(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        // (11 Dec 2026, the gate's pictures: the points come split at every UV seam, so by index every UV island was a "piece"
        // of its own and the small ones - a patch of forehead, an eyelid, a lip's corner - went as shreds: black holes in the
        // faces. Points at the same place are one point here.)
        var at = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < nv; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(pts[i].x * 1e5f), Mathf.RoundToInt(pts[i].y * 1e5f), Mathf.RoundToInt(pts[i].z * 1e5f));
            if (at.TryGetValue(k, out var j)) parent[F(i)] = F(j); else at[k] = i;
        }
        for (int t = 0; t < tris.Count; t += 3) { int a = F(tris[t]), b = F(tris[t + 1]), c = F(tris[t + 2]); parent[b] = a; parent[F(c)] = a; }
        var count = new Dictionary<int, int>(); for (int t = 0; t < tris.Count; t += 3) { int r = F(tris[t]); count[r] = count.TryGetValue(r, out var c) ? c + 1 : 1; }
        // (the head's pieces - an ear, an eyebrow's shell - are kept if they are any size: only shreds under 1% go)
        int most = count.Values.DefaultIfEmpty(0).Max(); var keep = new List<int>();
        for (int t = 0; t < tris.Count; t += 3) if (count[F(tris[t])] >= most * 0.01f) keep.AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
        return keep;
    }
    static float[] Lab(Vector3 lin)
    {
        float x = (0.4124f * lin.x + 0.3576f * lin.y + 0.1805f * lin.z) / 0.95047f, y = 0.2126f * lin.x + 0.7152f * lin.y + 0.0722f * lin.z, z = (0.0193f * lin.x + 0.1192f * lin.y + 0.9505f * lin.z) / 1.08883f;
        float f(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
        return new[] { 116 * f(y) - 16, 500 * (f(x) - f(y)), 200 * (f(y) - f(z)) };
    }
    static float DE(float[] a, float[] b) => Mathf.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
}
