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
        public float[] tone, skinLab, bodySkinLab, shiftedBodyLab; public float deltaE, deltaEBefore; public string note;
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
            AddHeadOff(body);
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

    static void AddHeadOff(Body b, bool redo = false)
    {
        var m = b.mesh; int have = m.GetBlendShapeIndex(HeadOff);
        if (have >= 0 && !redo) { Debug.Log("[hero heads] the body has its HeadOff already"); return; }
        var cloth = Cloth(b);
        // (and the neck probe's pictures, the same day: the collar's top ring, left where it was, is joined to points of the
        // head - folded into its middle they drew a cone of shirt from the collar to the crown. Everything from the collar's
        // top up with any weight of the head or neck on it is drawn in to 78% of the body's neck: inside the new neck, which
        // is as wide as the body's at the seam and wider above it. The head's skin and hair still fold into its middle.)
        var d = new Vector3[b.v.Length]; int folded = 0, drawn = 0, kept = 0; float inner = b.neckW * 0.5f * 0.78f;
        for (int i = 0; i < b.v.Length; i++)
        {
            var p = b.v[i]; float hw = b.W(i, b.headBone), nw = b.W(i, b.neckBone);
            // (third look: a head point folded to the head's middle is still joined to the collar's rim - the cone again. So
            // above the collar's top every point of the head and neck goes to the neck's axis AT ITS OWN HEIGHT (the head's top
            // half to its middle): what is left of the body there is a thin spindle inside the new neck, nothing stretched up it;
            // the collar's rim, below, stays where it was.)
            // (fourth look: the neck's own skin pulled to the axis tented the shirt's V-neck up after it. Only the head's points
            // go to the axis; the neck's skin is drawn in 22% under the new neck as before, and the V-neck keeps its shape.)
            // (fifth: head-weighted points of the throat inside the shirt's V, under the collar's top, still folded up to the head's
            // middle - the tent at the front. The line is the new head's cut: under it nothing moves - it is his throat, in the V
            // of the shirt, in his own tone - and over it every point of the head goes to the axis at its height.)
            if (hw > 0.5f && p.y < b.cutY + 0.004f) continue;
            if (hw > 0.5f)
            {
                var axis = new Vector3(b.neckC.x, Mathf.Min(p.y, b.headC.y), Mathf.Lerp(b.neckC.z, b.headC.z, Mathf.InverseLerp(b.neckY, b.headC.y, p.y)));
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p.y - (b.cutY + 0.004f)) / 0.008f));
                d[i] = (axis - p) * 0.92f * k; if (hw > 0.5f) folded++; else drawn++; if (cloth[i]) kept++;
                continue;
            }
            if (hw + nw > 0.45f && !cloth[i] && p.y > b.cutY + 0.006f)
            {
                // the neck above the cut: drawn 22% in toward its middle, so the new neck covers it whatever its girth
                var c = new Vector3(b.neckC.x, p.y, b.neckC.z); float k = Mathf.Clamp01((p.y - b.cutY - 0.006f) / 0.012f) * 0.22f;
                d[i] = (c - p) * k; drawn++;
            }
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
        var line = $"HeadOff on {m.name}{(have >= 0 ? " (made again)" : "")}: {folded} points of its head folded into the new one, {drawn} of its neck drawn to its axis ({kept} of the head's and neck's points the shirt's); shapes {m.blendShapeCount}, HeadOff at {m.GetBlendShapeIndex(HeadOff)} (was {have})";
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
        // ---- turn: the face's line (neck to nose) on the body's, no more than 14 degrees
        var want = (b.nose - b.neckC).normalized; var have = (sNose - sNeck).normalized;
        var rot = Quaternion.FromToRotation(have, want); rot.ToAngleAxis(out float ang, out var axis); if (ang > 180) ang -= 360;
        float turn = Mathf.Clamp(ang, -14f, 14f); rot = Quaternion.AngleAxis(turn, axis);
        for (int i = 0; i < P.Length; i++) { P[i] = b.neckC + rot * ((P[i] - sNeck) * s); N[i] = rot * N[i]; }
        // ---- the cut: every triangle with a corner below it goes, then every point no triangle uses
        var keepT = new List<int>();
        for (int t = 0; t < T.Length; t += 3) if (P[T[t]].y > b.cutY && P[T[t + 1]].y > b.cutY && P[T[t + 2]].y > b.cutY) keepT.AddRange(new[] { T[t], T[t + 1], T[t + 2] });
        // (and what hangs apart from the head - a shoulder of the shirt between collar and cut, a loose shred: only the largest piece stays)
        keepT = Largest(keepT, P);
        var map = Enumerable.Repeat(-1, P.Length).ToArray(); var nP = new List<Vector3>(); var nN = new List<Vector3>(); var nUV = new List<Vector2>();
        foreach (var i in keepT) if (map[i] < 0) { map[i] = nP.Count; nP.Add(P[i]); nN.Add(N[i]); nUV.Add(UV[i]); }
        var nT = keepT.Select(i => map[i]).ToArray();
        // ---- the seam: the last 3.5 cm of the neck brought to the body's own neck at that height and angle (+2 mm, over it)
        const float Band = 0.035f; const int Bins = 32; float gapSum = 0; int gapN = 0;
        var neckPts = Enumerable.Range(0, b.v.Length).Where(i => b.v[i].y > b.cutY - 0.01f && b.v[i].y < b.cutY + Band + 0.01f && b.W(i, b.headBone) + b.W(i, b.neckBone) > 0.3f).ToArray();
        // (what of the band stands off the body's neck - the source's own shirt at the neckline, painted skin: the strips seen
        // over the collar at the nape, their edge cut in steps - is taken away below the collar's top: a point there with no
        // neck of the body under it, or more than 12 mm outside it, takes its triangles with it)
        var flare = new bool[nP.Count];
        for (int i = 0; i < nP.Count; i++)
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
            if (rad <= br + 0.012f) flare[i] = false;
            float t = 1f - Mathf.Clamp01((p.y - b.cutY) / Band); t = t * t * (3 - 2 * t);
            float target = br + 0.002f; gapSum += Mathf.Abs(rad - target); gapN++;
            nP[i] = c + off / rad * Mathf.Lerp(rad, target, t);
        }
        int trimmed = 0;
        {
            var kt = new List<int>();
            for (int t = 0; t < nT.Length; t += 3) { if (flare[nT[t]] || flare[nT[t + 1]] || flare[nT[t + 2]]) { trimmed++; continue; } kt.Add(nT[t]); kt.Add(nT[t + 1]); kt.Add(nT[t + 2]); }
            nT = kt.ToArray();
        }
        Debug.Log($"[hero heads] {key}: {trimmed} triangles of the shirt's band off his neck taken away under the collar");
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
            note = $"ratios nose-neck {r1:F4} skull {r2:F4} crown-nose {r3:F4}"
        };
        Debug.Log($"[hero heads] {key}: {e.tris} triangles, scale {s:F4} ({e.note}), turned {turn:F1} deg, neck {e.neckWidthCm:F1} cm wide against the body's {b.neckW * 100:F1}, seam drawn {e.seamGapMm:F1} mm on average; skin tone x({tone.x:F2} {tone.y:F2} {tone.z:F2}) - delta E face to forearm {e.deltaEBefore:F1} before, {e.deltaE:F1} after");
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
        // the neck's texels that are not skin: paler than him or greyer, and not darker (a beard, a shadow under the jaw stay)
        var paint = new bool[A.Length]; int painted = 0, neckN = 0;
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
        for (int i = 0; i < A.Length; i++) if (wgt[i] > 0) A[i] = Color32.Lerp(A[i], skinPx, wgt[i]);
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
        int padA = Pad(A, W, H, cover); if (N != null) Pad(N, W, H, cover); if (G != null) Pad(G, gw, gh, gcover);
        void Save(Texture2D t, Color32[] px, string kind) { if (t == null || px == null) return; t.SetPixels32(px); t.Apply(false); File.WriteAllBytes(Dst(kind), t.EncodeToPNG()); AssetDatabase.ImportAsset(Dst(kind), ImportAssetOptions.ForceUpdate); }
        Save(alb, A, "albedo"); Save(nrm, N, "normal"); Save(gl, G, "gloss");
        float covPct = cover.Count(c => c) * 100f / cover.Length;
        var line = $"{e.key}: {covPct:F0}% of the atlas under the head's triangles, {padA * 100f / cover.Length:F0}% padded from the nearest island; neck below {neckTop:F3}: {neckN} texels, {painted} ({(neckN > 0 ? painted * 100f / neckN : 0):F0}%) not skin, painted his skin RGB({skinPx.r},{skinPx.g},{skinPx.b})";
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
