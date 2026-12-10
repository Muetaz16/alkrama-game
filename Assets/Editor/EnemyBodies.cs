// The enemies' own characters (owner, Dec 2026: "one character for the enemies - if it works well we make five, and
// every enemy wears one of them"). Each body Tools/blender/enemy_body.py made (Characters/Enemies/<name>.glb, stood in
// the soldier's bind pose, ~30k triangles, its own textures) is skinned here to the soldier's skeleton and saved where
// the game finds it (Resources/EnemyBodies/<name>.asset + .mat). EnemyLook puts one of them, at random, on each enemy
// in place of the soldier's body and the jalabiya; every enemy clip, gun hold, hit and death plays on it unchanged.
// Each vertex takes the bone weights of the nearest points of the soldier's own body - an arm only from that arm,
// a leg only from that leg, so an arm never drags the side of the chest and the legs never pull on each other.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod EnemyBodies.Run
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class EnemyBodies
{
    const string Src = "Assets/Benghazi/Characters/Enemies", Out = "Assets/Benghazi/Resources/EnemyBodies";
    public const string SoldierFbx = "Assets/Benghazi/Characters/Soldier/Soldier.fbx";
    const int K = 6;

    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder(Out)) AssetDatabase.CreateFolder("Assets/Benghazi/Resources", "EnemyBodies");
        int n = 0;
        foreach (var glb in Directory.GetFiles(Src, "*.glb").Select(p => p.Replace('\\', '/')).OrderBy(p => p)) if (Build(glb, null, null, null)) n++;
        AssetDatabase.SaveAssets();
        Debug.Log($"[enemy bodies] {n} made");
    }

    // which part of the body a soldier bone moves: 1 left arm, 2 right arm, 3 left leg, 4 right leg, 0 the rest
    static int PartOf(string bone)
    {
        bone = bone.Replace("mixamorig:", "");
        bool arm = bone.Contains("Arm") || bone.Contains("Hand") && !bone.Contains("Shoulder");
        bool leg = bone.Contains("UpLeg") || bone == "LeftLeg" || bone == "RightLeg" || bone.Contains("Foot") || bone.Contains("Toe");
        bool left = bone.StartsWith("Left");
        if (arm) return left ? 1 : 2;
        if (leg) return left ? 3 : 4;
        return 0;
    }

    /// <summary>Skins one body to the soldier's skeleton; by default into Resources/EnemyBodies/&lt;name&gt; (HeroMeshy
    /// passes the player's own paths and mesh name).</summary>
    /// <summary>Set by HeroMeshy for one Build: the body's points (and their UVs) moved before the skinning.</summary>
    public static System.Func<Vector3[], Vector2[], Vector3[]> Reshape;

    public static bool Build(string glb, string meshPath, string matPath, string meshName)
    {
        string name = meshName ?? Path.GetFileNameWithoutExtension(glb);
        meshPath ??= $"{Out}/{name}.asset"; matPath ??= $"{Out}/{name}.mat";
        AssetDatabase.ImportAsset(glb, ImportAssetOptions.ForceUpdate);
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
        var mf = go ? go.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault() : null;
        var mr = mf ? mf.GetComponent<MeshRenderer>() : null;
        if (!mf || !mf.sharedMesh) { Debug.LogError("[enemy bodies] no mesh in " + glb); return false; }
        var src = mf.sharedMesh;
        var toRoot = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
        var v = src.vertices.Select(p => toRoot.MultiplyPoint3x4(p)).ToArray();
        var nrm = src.normals.Select(q => toRoot.MultiplyVector(q).normalized).ToArray();
        if (Reshape != null)
        {
            v = Reshape(v, src.uv);          // (HeroMeshy: his arms fitted to the soldier's joints before he is skinned)
            // the normals follow the new shape (owner, 9 Dec 2026: the arms sculpted - with the model's own normals the new
            // muscle caught no light of its own and read flat)
            var tm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; tm.vertices = v; tm.SetTriangles(src.triangles, 0); tm.RecalculateNormals(); nrm = tm.normals; Object.DestroyImmediate(tm);
        }

        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sm = soldier.sharedMesh; var sv = sm.vertices; var sw = sm.boneWeights; var bones = soldier.bones;
        var bp = sm.bindposes;
        Vector3 Joint(string b) { int i = System.Array.FindIndex(bones, x => x.name.Replace("mixamorig:", "") == b); return i < 0 ? Vector3.zero : (Vector3)bp[i].inverse.GetColumn(3); }
        var bPart = bones.Select(b => PartOf(b.name)).ToArray();
        var sPart = sw.Select(w => bPart[w.boneIndex0]).ToArray();
        float leftX = Mathf.Sign(Joint("LeftHand").x);            // which way his left is, in this space
        Vector3 shL = Joint("LeftArm"), hipL = Joint("LeftUpLeg");
        var b0 = new Bounds(v[0], Vector3.zero); foreach (var p in v) b0.Encapsulate(p);
        var b1 = new Bounds(sv[0], Vector3.zero); foreach (var p in sv) b1.Encapsulate(p);
        Debug.Log($"[enemy bodies] {name}: {v.Length} vertices, {src.triangles.Length / 3} triangles, bounds {b0.min:F3} .. {b0.max:F3}; the soldier {b1.min:F3} .. {b1.max:F3}; his left at x {leftX:+0;-0}, shoulder {shL:F3}, hip {hipL:F3}");

        // which part each of his points is: past the shoulder joint out along the arm line it is an arm; below the
        // crotch, a leg by its side (his legs stand apart, as the soldier's do)
        float armX = Mathf.Abs(shL.x) + 0.05f, crotch = hipL.y - 0.08f;
        var part = new int[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var p = v[i]; bool left = Mathf.Sign(p.x) == leftX;
            if (Mathf.Abs(p.x) > armX && p.y > shL.y - 0.25f) part[i] = left ? 1 : 2;
            else if (p.y < crotch) part[i] = left ? 3 : 4;
        }

        // nearest soldier points, part by part, through a grid
        const float Cell = 0.04f;
        var grids = new Dictionary<(int, int, int), List<int>>[5];
        for (int g = 0; g < 5; g++) grids[g] = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) C(Vector3 p) => (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
        for (int j = 0; j < sv.Length; j++)
        {
            var c = C(sv[j]);
            if (!grids[sPart[j]].TryGetValue(c, out var l)) grids[sPart[j]][c] = l = new List<int>();
            l.Add(j);
        }
        var weights = new BoneWeight[v.Length]; float worst = 0; int far = 0;
        var cand = new List<(float, int)>();
        for (int i = 0; i < v.Length; i++)
        {
            cand.Clear(); var c = C(v[i]);
            for (int r = 1; r < 12 && cand.Count < K; r++)
            {
                cand.Clear();
                for (int dx = -r; dx <= r; dx++) for (int dy = -r; dy <= r; dy++) for (int dz = -r; dz <= r; dz++)
                {
                    var cc = (c.Item1 + dx, c.Item2 + dy, c.Item3 + dz);
                    for (int g = 0; g < 5; g++)
                    {
                        if (part[i] != 0 && g != part[i]) continue;          // a limb only from that limb; the trunk from anywhere
                        if (grids[g].TryGetValue(cc, out var l)) foreach (int j in l) cand.Add(((sv[j] - v[i]).sqrMagnitude, j));
                    }
                }
            }
            cand.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            var acc = new Dictionary<int, float>();
            int take = Mathf.Min(K, cand.Count);
            for (int q = 0; q < take; q++)
            {
                float d = Mathf.Sqrt(cand[q].Item1), wq = 1f / ((d + 0.004f) * (d + 0.004f)); var w = sw[cand[q].Item2];
                void Add(int bi, float bw) { if (bw <= 0) return; acc.TryGetValue(bi, out float o); acc[bi] = o + bw * wq; }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
            }
            if (take > 0) { float d0 = Mathf.Sqrt(cand[0].Item1); worst = Mathf.Max(worst, d0); if (d0 > 0.08f) far++; }
            var top = acc.OrderByDescending(kv => kv.Value).Take(4).ToArray(); float sum = top.Sum(kv => kv.Value);
            var bw4 = new BoneWeight();
            if (top.Length > 0) { bw4.boneIndex0 = top[0].Key; bw4.weight0 = top[0].Value / sum; }
            if (top.Length > 1) { bw4.boneIndex1 = top[1].Key; bw4.weight1 = top[1].Value / sum; }
            if (top.Length > 2) { bw4.boneIndex2 = top[2].Key; bw4.weight2 = top[2].Value / sum; }
            if (top.Length > 3) { bw4.boneIndex3 = top[3].Key; bw4.weight3 = top[3].Value / sum; }
            weights[i] = bw4;
        }
        if (meshName == null && Smooth) Debug.Log($"[enemy bodies] {name}: " + SmoothWeights(v, src.triangles, weights, part, bones, bp, bPart, leftX));
        Debug.Log($"[enemy bodies] {name}: parts - arms {part.Count(x => x == 1)}/{part.Count(x => x == 2)}, legs {part.Count(x => x == 3)}/{part.Count(x => x == 4)}, trunk {part.Count(x => x == 0)}; nearest soldier point at most {worst * 100:F1} cm away, {far} points more than 8 cm");

        var mesh = new Mesh { name = name, indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh.vertices = v; mesh.normals = nrm; mesh.uv = src.uv;
        if (Reshape == null && src.tangents != null && src.tangents.Length == v.Length) mesh.tangents = src.tangents;
        mesh.subMeshCount = 1; mesh.SetTriangles(src.triangles, 0);
        if (mesh.tangents == null || mesh.tangents.Length != v.Length) mesh.RecalculateTangents();
        mesh.boneWeights = weights; mesh.bindposes = bp;
        mesh.RecalculateBounds();
        Save(mesh, meshPath);
        // the game's own lit material (as the player's body): his colour map and his folds (normal map); cloth, not metal
        // (the sculpt's material says metal 1, and in the game the chest rig and the shirt came out near black)
        var gm = mr.sharedMaterial;
        Texture T(params string[] names) { foreach (var nm in names) if (gm.HasProperty(nm) && gm.GetTexture(nm)) return gm.GetTexture(nm); return null; }
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        mat.SetTexture("_BaseMap", T("baseColorTexture", "_BaseMap", "_MainTex")); mat.SetColor("_BaseColor", Color.white);
        var nmTex = T("normalTexture", "_BumpMap");
        if (nmTex) { mat.SetTexture("_BumpMap", nmTex); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
        mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.15f);
        // (one side only, though the sculpt says doubleSided: its surfaces fold over themselves, and drawn both sides
        //  their backs came through black in patches - tried and measured, Dec 2026)
        if (meshName == null) Matte(mat, name, mat.GetTexture("_BaseMap"), T("metallicRoughnessTexture", "_MetallicGlossMap", "occlusionTexture"));
        Debug.Log($"[enemy bodies] {name}: material - colour {(mat.GetTexture("_BaseMap") ? mat.GetTexture("_BaseMap").name : "NONE")}, normal {(nmTex ? nmTex.name : "none")}");
        Save(mat, matPath);
        return true;
    }

    // ---------- the joints: the weights smoothed where the limbs meet the body and bend ----------
    // Each point took the weights of the nearest points of the soldier's body; where his shape is not the soldier's (a
    // broader chest, a robe, a vest's bulk at the shoulder) neighbours took from different soldier points and the
    // weights step from one to the next - the skin creased and pinched at the shoulder, the elbow, the hip and the knee
    // as he moved. Around those joints each point is drawn toward the mean of its neighbours (the mesh welded across
    // its texture seams first), ten passes, more the nearer the joint; never across the limbs (an arm point takes no
    // leg or other arm, a trunk point nothing of the far side's limbs).
    public static bool Smooth = true;
    static string SmoothWeights(Vector3[] v, int[] tri, BoneWeight[] w, int[] part, Transform[] bones, Matrix4x4[] bp, int[] bPart, float leftX)
    {
        int n = v.Length, B = bones.Length;
        var key = new Dictionary<(int, int, int), int>(); var canon = new int[n]; var reps = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var k = (Mathf.RoundToInt(v[i].x * 4000f), Mathf.RoundToInt(v[i].y * 4000f), Mathf.RoundToInt(v[i].z * 4000f));
            if (!key.TryGetValue(k, out int c)) { c = reps.Count; key[k] = c; reps.Add(i); }
            canon[i] = c;
        }
        int m = reps.Count;
        var nb = new List<int>[m]; for (int c = 0; c < m; c++) nb[c] = new List<int>(8);
        void Link(int a, int b) { if (a != b && !nb[a].Contains(b)) { nb[a].Add(b); nb[b].Add(a); } }
        for (int t = 0; t < tri.Length; t += 3) { int a = canon[tri[t]], b = canon[tri[t + 1]], c = canon[tri[t + 2]]; Link(a, b); Link(b, c); Link(c, a); }
        // and the points near in space, though not joined: his separate shells (the vest over the shirt, the coat over
        // the body, a strap, a pouch) took their weights apart and moved apart - through each other - as he bent
        Vector3 HJ(string name) { int i = System.Array.FindIndex(bones, x => x.name.Replace("mixamorig:", "") == name); return i < 0 ? new Vector3(0, -99, 0) : (Vector3)bp[i].inverse.GetColumn(3); }
        Vector3 hl = HJ("LeftHand"), hr = HJ("RightHand");
        bool InHand(Vector3 p) => (p - hl).sqrMagnitude < 0.15f * 0.15f || (p - hr).sqrMagnitude < 0.15f * 0.15f;   // the fingers keep apart
        const float Near = 0.025f; var grid = new Dictionary<(int, int, int), List<int>>(); int linked = 0;
        (int, int, int) G(Vector3 p) => (Mathf.FloorToInt(p.x / Near), Mathf.FloorToInt(p.y / Near), Mathf.FloorToInt(p.z / Near));
        for (int c = 0; c < m; c++) { var g = G(v[reps[c]]); if (!grid.TryGetValue(g, out var l)) grid[g] = l = new List<int>(); l.Add(c); }
        for (int c = 0; c < m; c++)
        {
            var g = G(v[reps[c]]); int added = 0; if (InHand(v[reps[c]])) continue;
            for (int dx = -1; dx <= 1 && added < 12; dx++) for (int dy = -1; dy <= 1 && added < 12; dy++) for (int dz = -1; dz <= 1 && added < 12; dz++)
                if (grid.TryGetValue((g.Item1 + dx, g.Item2 + dy, g.Item3 + dz), out var l))
                    foreach (int q in l) if (q > c && part[reps[q]] == part[reps[c]] && (v[reps[q]] - v[reps[c]]).sqrMagnitude < Near * Near && !nb[c].Contains(q)) { Link(c, q); added++; linked++; if (added >= 12) break; }
        }
        var W = new float[m * B]; var cnt = new int[m];
        for (int i = 0; i < n; i++)
        {
            int c = canon[i]; cnt[c]++; var x = w[i];
            W[c * B + x.boneIndex0] += x.weight0; W[c * B + x.boneIndex1] += x.weight1; W[c * B + x.boneIndex2] += x.weight2; W[c * B + x.boneIndex3] += x.weight3;
        }
        for (int c = 0; c < m; c++) if (cnt[c] > 1) for (int b = 0; b < B; b++) W[c * B + b] /= cnt[c];
        Vector3 J(string name) { int i = System.Array.FindIndex(bones, x => x.name.Replace("mixamorig:", "") == name); return i < 0 ? new Vector3(0, -99, 0) : (Vector3)bp[i].inverse.GetColumn(3); }
        var joints = new (Vector3 p, float r)[] {
            (J("LeftArm"), 0.15f), (J("RightArm"), 0.15f), (J("LeftShoulder"), 0.10f), (J("RightShoulder"), 0.10f),
            (J("LeftForeArm"), 0.09f), (J("RightForeArm"), 0.09f), (J("LeftHand"), 0.06f), (J("RightHand"), 0.06f),
            (J("LeftUpLeg"), 0.15f), (J("RightUpLeg"), 0.15f), (J("LeftLeg"), 0.11f), (J("RightLeg"), 0.11f), (J("Neck"), 0.08f) };
        var alpha = new float[m]; int zone = 0;
        for (int c = 0; c < m; c++)
        {
            float a = 0; var p = v[reps[c]];
            foreach (var (jp, r) in joints) { float d = Vector3.Distance(p, jp); if (d < r) a = Mathf.Max(a, Mathf.SmoothStep(0f, 1f, 1f - d / r)); }
            alpha[c] = InHand(p) ? a : Mathf.Max(a, 0.4f); if (a > 0) zone++;
        }
        // which bones each point may take
        bool Allowed(int c, int b)
        {
            int pc = part[reps[c]], pb = bPart[b];
            if (pb == 0) return true;
            if (pc != 0) return pb == pc;
            bool left = Mathf.Sign(v[reps[c]].x) == leftX, boneLeft = pb == 1 || pb == 3;
            return left == boneLeft;
        }
        var next = new float[m * B]; float moved = 0;
        for (int it = 0; it < 20; it++)
        {
            System.Array.Copy(W, next, W.Length);
            for (int c = 0; c < m; c++)
            {
                float a = alpha[c] * 0.75f; if (a <= 0 || nb[c].Count == 0) continue;
                float inv = 1f / nb[c].Count, sum = 0;
                for (int b = 0; b < B; b++)
                {
                    if (!Allowed(c, b)) { next[c * B + b] = 0; continue; }
                    float avg = 0; foreach (int q in nb[c]) avg += W[q * B + b]; avg *= inv;
                    float val = (1 - a) * W[c * B + b] + a * avg; next[c * B + b] = val; sum += val;
                }
                if (sum > 1e-6f) for (int b = 0; b < B; b++) next[c * B + b] /= sum;
            }
            var tmp = W; W = next; next = tmp;
        }
        // back on to the points, the four largest
        var idx = new int[B];
        for (int i = 0; i < n; i++)
        {
            int c = canon[i]; if (alpha[c] <= 0) continue;
            for (int b = 0; b < B; b++) idx[b] = b;
            System.Array.Sort(idx, (x, y) => W[c * B + y].CompareTo(W[c * B + x]));
            float s4 = W[c * B + idx[0]] + W[c * B + idx[1]] + W[c * B + idx[2]] + W[c * B + idx[3]]; if (s4 <= 0) continue;
            var o = w[i];
            var nw = new BoneWeight { boneIndex0 = idx[0], weight0 = W[c * B + idx[0]] / s4, boneIndex1 = idx[1], weight1 = W[c * B + idx[1]] / s4, boneIndex2 = idx[2], weight2 = W[c * B + idx[2]] / s4, boneIndex3 = idx[3], weight3 = W[c * B + idx[3]] / s4 };
            float d = 0; foreach (var (bi, bw) in new[] { (o.boneIndex0, o.weight0), (o.boneIndex1, o.weight1), (o.boneIndex2, o.weight2), (o.boneIndex3, o.weight3) })
            { float nwv = bi == nw.boneIndex0 ? nw.weight0 : bi == nw.boneIndex1 ? nw.weight1 : bi == nw.boneIndex2 ? nw.weight2 : bi == nw.boneIndex3 ? nw.weight3 : 0; d += Mathf.Abs(bw - nwv); }
            moved += d * 0.5f; w[i] = nw;
        }
        return $"weights smoothed (all over, lightly; round the joints, more): {linked} links between shells within {Near * 100:F1} cm; {zone} of {m} welded points near a joint ({n} vertices), the weight moved {moved / Mathf.Max(1, n):F3} per vertex on average";
    }

    // ---------- the material: matte, the skin a little smoother than the cloth ----------
    // URP's metallic map from his own roughness map (glTF: roughness in G): R metal 0, G occlusion 1, A smoothness -
    // cloth and kit held at most 0.28 (no plastic sheen), the skin (the face, the hands, the forearms: told by its hue)
    // 0.30-0.42, as skin is in daylight.
    static void Matte(Material mat, string name, Texture baseTex, Texture rough)
    {
        if (!baseTex) return;
        int R = Mathf.Min(1024, baseTex.width);
        Color[] Read(Texture t)
        {
            var rt = RenderTexture.GetTemporary(R, R, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt); var prev = RenderTexture.active; RenderTexture.active = rt;
            var tx = new Texture2D(R, R, TextureFormat.RGBA32, false, true); tx.ReadPixels(new Rect(0, 0, R, R), 0, 0); tx.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); var px = tx.GetPixels(); Object.DestroyImmediate(tx); return px;
        }
        var col = Read(baseTex); var ro = rough ? Read(rough) : null;
        var outp = new Color[col.Length]; int skin = 0; float sumS = 0;
        for (int i = 0; i < col.Length; i++)
        {
            var c = col[i].linear; Color.RGBToHSV(col[i], out float h, out float sat, out float val);       // hue from the sRGB colour
            bool isSkin = (h < 0.075f || h > 0.97f) && sat > 0.18f && sat < 0.62f && val > 0.22f && val < 0.92f && col[i].r > col[i].g && col[i].g > col[i].b * 0.95f;
            float rough01 = ro != null ? ro[i].g : 0.8f;
            float sm = isSkin ? Mathf.Lerp(0.30f, 0.42f, 1f - rough01) : Mathf.Clamp(1f - rough01, 0.04f, 0.28f) * 0.85f;
            if (isSkin) skin++; sumS += sm;
            outp[i] = new Color(0f, 1f, 0f, sm);
        }
        var tex = new Texture2D(R, R, TextureFormat.RGBA32, true, true); tex.SetPixels(outp); tex.Apply();
        string path = $"{Out}/{name}_ms.png";
        File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path); ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.mipmapEnabled = true; ti.maxTextureSize = 1024; ti.SaveAndReimport();
        mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path)); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Smoothness", 1f); mat.SetFloat("_SmoothnessTextureChannel", 0f); mat.SetFloat("_Metallic", 0f);
        Debug.Log($"[enemy bodies] {name}: matte map {R}px, roughness map {(rough ? rough.name : "none")}, skin {100f * skin / col.Length:F1}% of the sheet, mean smoothness {sumS / col.Length:F2}");
    }

    // ---------- measuring them: the skin's stretch round each joint, in the poses they fight in ----------
    static readonly (string clip, float at)[] Poses = { ("idle aiming", 0.3f), ("walk forward", 0.25f), ("run forward", 0.6f), ("idle crouching aiming", 0.3f), ("walk crouching forward", 0.5f), ("death from the front", 0.35f) };
    static readonly (string region, string bone, float r)[] Regions = { ("shoulder", "Arm", 0.13f), ("elbow", "ForeArm", 0.08f), ("wrist", "Hand", 0.06f), ("hip", "UpLeg", 0.13f), ("knee", "Leg", 0.09f), ("neck", "Neck", 0.08f) };

    static GameObject Fresh(Mesh body, Material mat, out Animator anim, out SkinnedMeshRenderer smr)
    {
        var man = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.EnemyPrefabPath));
        foreach (var b in man.GetComponentsInChildren<Behaviour>(true)) if (b && !(b is Animator)) b.enabled = false;
        anim = man.GetComponentInChildren<Animator>(); anim.applyRootMotion = false;
        man.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        smr = man.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        smr.sharedMesh = body; smr.sharedMaterials = new[] { mat }; smr.gameObject.SetActive(true);
        foreach (var r in man.GetComponentsInChildren<Renderer>(true)) r.enabled = r == smr;
        return man;
    }
    static AnimationClip SoldierClip(string n) => AssetDatabase.LoadAllAssetsAtPath($"Assets/Benghazi/Characters/Soldier/Animations/{n}.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

    /// <summary>The stretch of each character's skin round the joints, in six poses (log), and a sheet of them (front
    /// three-quarter, aiming / walking / running / crouched aiming / crouch-walking / falling).
    ///   -executeMethod EnemyBodies.Measure (writes D:/Alkarama/enemy_look/bodies_*.png)</summary>
    public static void Measure()
    {
        var meshes = Directory.GetFiles(Out, "*.asset").Select(AssetDatabase.LoadAssetAtPath<Mesh>).Where(x => x).OrderBy(x => x.name).ToList();
        // the soldier's own body last, for the yardstick: what these clips do to a body skinned by hand
        var ch15 = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        meshes.Add(ch15.sharedMesh);
        var camGo = new GameObject("lookcam"); var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.44f, 0.47f); cam.fieldOfView = 26f;
        var light = new GameObject("lookSun").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2.0f; light.transform.rotation = Quaternion.Euler(38f, 160f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.6f, 0.58f);
        const int Wc = 300, Hc = 420; int cols = Poses.Length, rows = meshes.Count;
        var rt = new RenderTexture(Wc, Hc, 24); cam.targetTexture = rt; var cell = new Texture2D(Wc, Hc, TextureFormat.RGB24, false);
        var page = new Texture2D(Wc * cols, Hc * rows, TextureFormat.RGB24, false);
        string dir = "D:/Alkarama/enemy_look"; Directory.CreateDirectory(dir);
        var sb = new System.Text.StringBuilder();
        float worstAll = 0;
        for (int r = 0; r < rows; r++)
        {
            var mesh = meshes[r]; var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Out}/{mesh.name}.mat") ?? ch15.sharedMaterial;
            var rest = mesh.vertices; var tri = mesh.triangles; var bw = mesh.boneWeights;
            var edges = new HashSet<long>(); for (int t = 0; t < tri.Length; t += 3) for (int e = 0; e < 3; e++) { int a = tri[t + e], b = tri[t + (e + 1) % 3]; if (a > b) (a, b) = (b, a); edges.Add((long)a << 32 | (uint)b); }
            var regionStats = Regions.ToDictionary(x => x.region, x => new List<float>());
            int bad = 0, total = 0;
            for (int c = 0; c < cols; c++)
            {
                var man = Fresh(mesh, mat, out var anim, out var smr);
                var clip = SoldierClip(Poses[c].clip);
                if (clip) clip.SampleAnimation(anim.gameObject, clip.length * Poses[c].at);
                // the joints in his bind space, for the regions
                var bones = smr.bones; var bp = mesh.bindposes;
                Vector3 BJ(string end, bool left) { int i = System.Array.FindIndex(bones, x => x.name.Replace("mixamorig:", "") == (left ? "Left" : "Right") + end); return i < 0 ? new Vector3(0, -99, 0) : (Vector3)bp[i].inverse.GetColumn(3); }
                var baked = new Mesh(); smr.BakeMesh(baked, false); var now = baked.vertices; Object.DestroyImmediate(baked);
                foreach (var key in edges)
                {
                    int a = (int)(key >> 32), b = (int)(key & 0xffffffff);
                    float l0 = (rest[a] - rest[b]).magnitude; if (l0 < 1e-4f) continue;
                    float k = (now[a] - now[b]).magnitude / l0; total++;
                    if (k > 1.6f || k < 0.55f) bad++;
                    var mid = (rest[a] + rest[b]) * 0.5f;
                    foreach (var (region, bone, rad) in Regions)
                    {
                        float d = bone == "Neck" ? Vector3.Distance(mid, (Vector3)bp[System.Array.FindIndex(bones, x => x.name.EndsWith("Neck"))].inverse.GetColumn(3))
                                                 : Mathf.Min(Vector3.Distance(mid, BJ(bone, true)), Vector3.Distance(mid, BJ(bone, false)));
                        if (d < rad) { regionStats[region].Add(Mathf.Abs(Mathf.Log(k))); break; }
                    }
                }
                // the picture: front three-quarter, on him
                var hips = anim.GetBoneTransform(HumanBodyBones.Hips); var at = hips.position;
                camGo.transform.position = new Vector3(at.x - 2.3f, Mathf.Max(0.9f, at.y + 0.25f), at.z + 3.9f); camGo.transform.LookAt(new Vector3(at.x, Mathf.Max(0.55f, at.y * 0.9f), at.z));
                cam.Render(); RenderTexture.active = rt; cell.ReadPixels(new Rect(0, 0, Wc, Hc), 0, 0); cell.Apply(); RenderTexture.active = null;
                page.SetPixels(c * Wc, (rows - 1 - r) * Hc, Wc, Hc, cell.GetPixels());
                Object.DestroyImmediate(man);
            }
            float P99(List<float> l) { if (l.Count == 0) return 0; l.Sort(); return (Mathf.Exp(l[(int)(l.Count * 0.99f)]) - 1) * 100f; }
            string line = $"{mesh.name}: edges past 1.6x or under 0.55x: {bad} of {total} ({100f * bad / Mathf.Max(1, total):F2}%); 99th percentile stretch by joint: " + string.Join(", ", Regions.Select(x => $"{x.region} {P99(regionStats[x.region]):F0}%"));
            worstAll = Mathf.Max(worstAll, 100f * bad / Mathf.Max(1, total));
            sb.AppendLine(line); Debug.Log("[enemy bodies] measure " + line);
        }
        page.Apply(); string tag = System.Environment.GetEnvironmentVariable("ENEMY_TAG") ?? "now";
        File.WriteAllBytes($"{dir}/bodies_{tag}.png", page.EncodeToPNG());
        File.WriteAllText($"{dir}/bodies_{tag}.txt", $"columns: {string.Join(" | ", Poses.Select(p => p.clip))}\nrows: {string.Join(", ", meshes.Select(x => x.name))}\n" + sb);
        Debug.Log($"[enemy bodies] measure: sheet {dir}/bodies_{tag}.png, worst character {worstAll:F2}% of edges past the limits");
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(light.gameObject);
    }

    static void Save(Object o, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<Object>(path);
        if (old) { EditorUtility.CopySerialized(o, old); EditorUtility.SetDirty(old); }
        else AssetDatabase.CreateAsset(o, path);
    }
}

// one batch run: the seven skinned again (the weights smoothed round the joints, the matte maps), then measured
public static class EnemyBodiesAll
{
    public static void Run() { EnemyBodies.Run(); System.Environment.SetEnvironmentVariable("ENEMY_TAG", System.Environment.GetEnvironmentVariable("ENEMY_TAG") ?? "after"); EnemyBodies.Measure(); }
}
