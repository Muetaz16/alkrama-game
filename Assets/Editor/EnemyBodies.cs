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
        Debug.Log($"[enemy bodies] {name}: material - colour {(mat.GetTexture("_BaseMap") ? mat.GetTexture("_BaseMap").name : "NONE")}, normal {(nmTex ? nmTex.name : "none")}");
        Save(mat, matPath);
        return true;
    }

    static void Save(Object o, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<Object>(path);
        if (old) { EditorUtility.CopySerialized(o, old); EditorUtility.SetDirty(old); }
        else AssetDatabase.CreateAsset(o, path);
    }
}
