// The enemy's jalabiya (owner, 3 Dec 2026): a long robe to the ankles with wide sleeves, built here as a mesh
// skinned to the soldier skeleton, and put on the enemy prefab with the soldier's body under it taken off
// (torso, arms and legs; the boots, hands and head stay). EnemyRobe.cs gives each man his own plain colour.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod EnemyRobes.Run
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class EnemyRobes
{
    const string Dir = "Assets/Benghazi/Characters/Robe";
    const string SoldierFbx = "Assets/Benghazi/Characters/Soldier/Soldier.fbx";
    const int Seg = 28;

    public static void Run()
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierFbx).GetComponentInChildren<SkinnedMeshRenderer>();
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < src.bones.Length; i++) idx[src.bones[i].name.Substring(src.bones[i].name.IndexOf(':') + 1)] = i;
        var bind = src.sharedMesh.bindposes;
        Vector3 P(string b) => bind[idx[b]].inverse.MultiplyPoint(Vector3.zero);
        float hemY = P("LeftFoot").y + 0.07f;
        var robe = BuildRobe(idx, P, hemY);
        robe.bindposes = bind;
        Save(robe, Dir + "/Jalabiya.asset");
        var under = NoHelmet(BodyUnder(src, idx, hemY), src, idx["Head"]);
        Save(under, Dir + "/Ch15_UnderRobe.asset");
        var wrapMesh = HeadWrap(idx["Head"], idx["Neck"], idx["Spine2"], P("Head"));
        wrapMesh.bindposes = bind;
        Save(wrapMesh, Dir + "/HeadWrap.asset");

        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Jalabiya" };
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/robe_cloth.png"));
        mat.SetFloat("_Smoothness", 0.08f); mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true;
        Save(mat, Dir + "/Jalabiya.mat");
        var wmat = new Material(mat) { name = "HeadWrap" };
        Save(wmat, Dir + "/HeadWrap.mat");

        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.EnemyPrefabPath);
        var body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        foreach (var n in new[] { "Jalabiya", "HeadWrap" }) { var old = body.transform.parent.Find(n); if (old) Object.DestroyImmediate(old.gameObject); }
        body.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/Ch15_UnderRobe.asset");
        var go = new GameObject("Jalabiya"); go.transform.SetParent(body.transform.parent, false);
        go.transform.localPosition = body.transform.localPosition; go.transform.localRotation = body.transform.localRotation; go.transform.localScale = body.transform.localScale;
        var smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/Jalabiya.asset"); smr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/Jalabiya.mat");
        smr.bones = body.bones; smr.rootBone = body.rootBone; smr.updateWhenOffscreen = false;
        var wgo = new GameObject("HeadWrap"); wgo.transform.SetParent(body.transform.parent, false);
        wgo.transform.localPosition = body.transform.localPosition; wgo.transform.localRotation = body.transform.localRotation; wgo.transform.localScale = body.transform.localScale;
        var wsmr = wgo.AddComponent<SkinnedMeshRenderer>();
        wsmr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/HeadWrap.asset"); wsmr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/HeadWrap.mat");
        wsmr.bones = body.bones; wsmr.rootBone = body.rootBone;
        var er = root.GetComponent<EnemyRobe>(); if (!er) er = root.AddComponent<EnemyRobe>();
        er.body = body; er.robe = smr; er.wrap = wsmr; er.fullBody = src.sharedMesh;
        er.checkCloth = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/shemagh_check.png");
        PrefabUtility.SaveAsPrefabAsset(root, SoldierSetup.EnemyPrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        Render();
        Debug.Log($"[robe] done: robe {robe.vertexCount} vertices, hem at {hemY:F2} m");
    }

    // rings down the body (y, half-width, half-depth), then a sleeve down each arm
    static Mesh BuildRobe(Dictionary<string, int> idx, System.Func<string, Vector3> P, float hemY)
    {
        Vector3 neck = P("Neck"), sh = P("LeftArm"), hips = P("Hips"), knee = P("LeftLeg"), spine1 = P("Spine1");
        float cz = hips.z + 0.01f;
        var rings = new (float y, float rx, float rz, float zc)[]
        {
            (neck.y + 0.035f, 0.075f, 0.08f, neck.z + 0.01f),
            (sh.y + 0.035f, 0.17f, 0.115f, cz),
            (sh.y - 0.02f, 0.215f, 0.13f, cz),
            (sh.y - 0.14f, 0.205f, 0.14f, cz + 0.01f),
            (spine1.y, 0.185f, 0.13f, cz + 0.005f),
            (hips.y, 0.2f, 0.135f, cz),
            (hips.y - 0.16f, 0.22f, 0.155f, cz),
            (knee.y, 0.255f, 0.2f, cz + 0.01f),
            ((knee.y + hemY) * 0.5f, 0.275f, 0.22f, cz + 0.01f),
            (hemY, 0.295f, 0.235f, cz + 0.01f),
        };
        var pos = new List<Vector3>(); var uv = new List<Vector2>(); var bw = new List<BoneWeight>(); var tris = new List<int>();
        float top = rings[0].y;
        for (int r = 0; r < rings.Length; r++)
        {
            var (y, rx, rz, zc) = rings[r];
            for (int j = 0; j <= Seg; j++)
            {
                float a = j * Mathf.PI * 2f / Seg;
                var p = new Vector3(Mathf.Sin(a) * rx, y, zc + Mathf.Cos(a) * rz);
                pos.Add(p); uv.Add(new Vector2((float)j / Seg * 2f, (top - y) / 0.7f));
                bw.Add(TorsoWeight(idx, p, y, neck.y, sh.y, spine1.y, hips.y, hemY));
            }
        }
        for (int r = 0; r < rings.Length - 1; r++) Strip(tris, r * (Seg + 1), (r + 1) * (Seg + 1));
        foreach (var side in new[] { "Left", "Right" }) Sleeve(idx, P, side, pos, uv, bw, tris);
        var m = new Mesh { name = "Jalabiya" };
        m.SetVertices(pos); m.SetUVs(0, uv); m.SetTriangles(tris, 0); m.boneWeights = bw.ToArray();
        m.RecalculateNormals();
        // the seam where the cloth meets itself round the back: one normal for both copies
        var n = m.normals;
        for (int i = 0; i + Seg < pos.Count; i += Seg + 1) { var avg = (n[i] + n[i + Seg]).normalized; n[i] = avg; n[i + Seg] = avg; }
        m.normals = n; m.RecalculateTangents(); m.RecalculateBounds();
        return m;
    }

    static void Strip(List<int> tris, int a, int b)
    {
        for (int j = 0; j < Seg; j++) { tris.Add(a + j); tris.Add(b + j); tris.Add(a + j + 1); tris.Add(a + j + 1); tris.Add(b + j); tris.Add(b + j + 1); }
    }

    static BoneWeight W(params (int b, float w)[] ws)
    {
        var l = ws.Where(x => x.w > 0.001f).GroupBy(x => x.b).Select(g => (b: g.Key, w: g.Sum(x => x.w))).OrderByDescending(x => x.w).Take(4).ToList();
        float sum = l.Sum(x => x.w); while (l.Count < 4) l.Add((0, 0));
        return new BoneWeight { boneIndex0 = l[0].b, weight0 = l[0].w / sum, boneIndex1 = l[1].b, weight1 = l[1].w / sum, boneIndex2 = l[2].b, weight2 = l[2].w / sum, boneIndex3 = l[3].b, weight3 = l[3].w / sum };
    }

    // the body of the robe: neck, chest and back on the spine, the skirt shared between the hips and the two
    // thighs (more on the thigh it hangs in front of, more the lower it is), so it swings with the stride
    static BoneWeight TorsoWeight(Dictionary<string, int> I, Vector3 p, float y, float neckY, float shY, float sp1Y, float hipY, float hemY)
    {
        if (y > shY + 0.02f) return W((I["Neck"], 0.6f), (I["Spine2"], 0.4f));
        if (y > sp1Y + 0.05f)
        {
            float s = Mathf.InverseLerp(0.1f, 0.2f, Mathf.Abs(p.x)) * Mathf.InverseLerp(shY - 0.2f, shY, y) * 0.5f;
            return W((I["Spine2"], 1 - s), (I[p.x > 0 ? "LeftShoulder" : "RightShoulder"], s));
        }
        if (y > hipY + 0.02f) return W((I["Spine1"], 0.5f), (I["Spine"], 0.5f));
        float k = Mathf.Lerp(0.15f, 0.7f, Mathf.InverseLerp(hipY, hemY, y));
        float left = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.09f, 0.09f, p.x));
        return W((I["Hips"], 1 - k), (I["LeftUpLeg"], k * left), (I["RightUpLeg"], k * (1 - left)));
    }

    // a wide sleeve from inside the shoulder to the wrist, on the upper arm and the forearm
    static void Sleeve(Dictionary<string, int> I, System.Func<string, Vector3> P, string side, List<Vector3> pos, List<Vector2> uv, List<BoneWeight> bw, List<int> tris)
    {
        Vector3 s = P(side + "Arm"), e = P(side + "ForeArm"), h = P(side + "Hand");
        var axis = (h - s).normalized;
        var up = Vector3.up; var fw = Vector3.Cross(axis, up).normalized; up = Vector3.Cross(fw, axis).normalized;
        var stations = new (Vector3 c, float r, BoneWeight w)[]
        {
            (s - axis * 0.1f + Vector3.down * 0.01f, 0.085f, W((I["Spine2"], 0.5f), (I[side + "Shoulder"], 0.5f))),
            (s, 0.08f, W((I[side + "Arm"], 0.6f), (I[side + "Shoulder"], 0.4f))),
            (Vector3.Lerp(s, e, 0.5f), 0.07f, W((I[side + "Arm"], 1f))),
            (e, 0.068f, W((I[side + "Arm"], 0.5f), (I[side + "ForeArm"], 0.5f))),
            (Vector3.Lerp(e, h, 0.55f), 0.075f, W((I[side + "ForeArm"], 1f))),
            (h - axis * 0.035f, 0.088f, W((I[side + "ForeArm"], 0.85f), (I[side + "Hand"], 0.15f))),
        };
        int start = pos.Count;
        for (int k = 0; k < stations.Length; k++)
        {
            var (c, r, w) = stations[k];
            for (int j = 0; j <= Seg; j++)
            {
                float a = j * Mathf.PI * 2f / Seg;
                pos.Add(c + (up * Mathf.Cos(a) + fw * Mathf.Sin(a)) * r);
                uv.Add(new Vector2((float)j / Seg, k * 0.25f)); bw.Add(w);
            }
        }
        for (int k = 0; k < stations.Length - 1; k++)
        {
            int a = start + k * (Seg + 1), b = start + (k + 1) * (Seg + 1);
            // wound so the outside faces out on both arms
            for (int j = 0; j < Seg; j++)
                if (side == "Left") { tris.Add(a + j); tris.Add(a + j + 1); tris.Add(b + j); tris.Add(a + j + 1); tris.Add(b + j + 1); tris.Add(b + j); }
                else { tris.Add(a + j); tris.Add(b + j); tris.Add(a + j + 1); tris.Add(a + j + 1); tris.Add(b + j); tris.Add(b + j + 1); }
        }
    }

    // No helmet (owner, 3 Dec 2026): the helmet shell, its rails and night-vision mount, and the headset come off the
    // head; the face mask and the goggles stay, and the cloth wrap below covers the head where the helmet was.
    static Mesh NoHelmet(Mesh m, SkinnedMeshRenderer src, int head)
    {
        var v = m.vertices; var bw = m.boneWeights;
        var hp = src.sharedMesh.bindposes[head].inverse.MultiplyPoint(Vector3.zero);
        var key = new Dictionary<Vector3Int, int>(); var weld = new int[v.Length];
        for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 2000f); if (!key.TryGetValue(k, out var id)) { id = key.Count; key[k] = id; } weld[i] = id; }
        var parent = Enumerable.Range(0, key.Count).ToArray();
        int F(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        bool H(int i) { var w = bw[i]; float s = 0; if (w.boneIndex0 == head) s += w.weight0; if (w.boneIndex1 == head) s += w.weight1; if (w.boneIndex2 == head) s += w.weight2; return s > 0.5f; }
        var tris = Enumerable.Range(0, m.subMeshCount).Select(s => m.GetTriangles(s)).ToArray();
        var headTris = new List<(int s, int i)>();
        for (int s = 0; s < tris.Length; s++)
            for (int i = 0; i < tris[s].Length; i += 3)
                if (H(tris[s][i]) && H(tris[s][i + 1]) && H(tris[s][i + 2])) { headTris.Add((s, i)); parent[F(weld[tris[s][i]])] = F(weld[tris[s][i + 1]]); parent[F(weld[tris[s][i + 1]])] = F(weld[tris[s][i + 2]]); }
        var top = new Dictionary<int, float>(); var minAbsX = new Dictionary<int, float>(); var maxZ = new Dictionary<int, float>();
        foreach (var (s, i) in headTris)
        {
            int g = F(weld[tris[s][i]]);
            for (int c = 0; c < 3; c++)
            {
                var p = v[tris[s][i + c]] - hp;
                top[g] = Mathf.Max(top.TryGetValue(g, out var a) ? a : -9, p.y);
                minAbsX[g] = Mathf.Min(minAbsX.TryGetValue(g, out var b) ? b : 9, Mathf.Abs(p.x));
                maxZ[g] = Mathf.Max(maxZ.TryGetValue(g, out var z) ? z : -9, p.z);
            }
        }
        // helmet: anything reaching high over the head; headset and rails: pieces only out at the sides; the band round the back
        bool Helmet(int g) => top[g] > 0.15f || minAbsX[g] > 0.065f || (maxZ[g] < -0.01f && top[g] > 0.08f);
        var drop = new HashSet<(int, int)>(headTris.Where(x => Helmet(F(weld[tris[x.s][x.i]]))));
        var o = Object.Instantiate(m); o.name = m.name;
        for (int s = 0; s < tris.Length; s++)
        {
            var keep = new List<int>();
            for (int i = 0; i < tris[s].Length; i += 3) { if (drop.Contains((s, i))) continue; keep.Add(tris[s][i]); keep.Add(tris[s][i + 1]); keep.Add(tris[s][i + 2]); }
            o.SetTriangles(keep, s);
        }
        Debug.Log($"[robe] helmet and headset: {drop.Count} triangles taken off");
        return o;
    }

    // A cloth wrap (shemagh) over the head: a shell round the skull from the brow (just over the goggles) to the
    // nape, down over the ears; open at the face, where the mask and goggles are. All on the head bone.
    static Mesh HeadWrap(int head, int neck, int spine2, Vector3 hp)
    {
        var c = hp + new Vector3(0, 0.085f, 0.025f); const float rx = 0.093f, ry = 0.104f, rz = 0.112f;
        const int lat = 14, lon = 32;
        var pos = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
        for (int i = 0; i <= lat; i++)
        {
            float th = Mathf.Lerp(0f, 0.62f * Mathf.PI, (float)i / lat);       // from the crown down past the ears
            for (int j = 0; j <= lon; j++)
            {
                float ph = j * Mathf.PI * 2f / lon;
                var d = new Vector3(Mathf.Sin(th) * Mathf.Sin(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Cos(ph));
                // loose folds where the cloth is wound round (more of them low on the head than at the crown)
                float fold = 1f + 0.06f * Mathf.Sin(ph * 9f + th * 6f) * Mathf.Sin(th) + 0.035f * Mathf.Sin(ph * 4f - th * 9f) + 0.03f * Mathf.Sin(th * 14f + ph * 2f);
                var p = c + new Vector3(d.x * rx, d.y * ry, d.z * rz) * fold;
                // the lower edge gathers in a little round the neck, and hangs lower behind
                float low = Mathf.InverseLerp(0.4f * Mathf.PI, 0.62f * Mathf.PI, th);
                p.x = Mathf.Lerp(p.x, c.x + d.x * rx * 0.9f, low); p.y -= low * Mathf.Max(0, -d.z) * 0.035f;
                pos.Add(p); uv.Add(new Vector2((float)j / lon * 2f, (float)i / lat));
            }
        }
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int a = i * (lon + 1) + j, b = a + lon + 1;
                // open at the face: below the brow, in front
                var mid = (pos[a] + pos[b + 1]) * 0.5f - hp;
                if (mid.z > 0.07f && mid.y < 0.15f) continue;
                tris.Add(a); tris.Add(b); tris.Add(a + 1); tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);   // facing out
            }
        var bw = Enumerable.Repeat(new BoneWeight { boneIndex0 = head, weight0 = 1f }, pos.Count).ToList();
        // the loose end hanging down the back of the neck, from the nape to the shoulders
        const int tr = 6, tc = 6; int t0 = pos.Count;
        for (int i = 0; i <= tr; i++)
        {
            float k = (float)i / tr;
            float y = hp.y + 0.03f - k * 0.2f, half = Mathf.Lerp(0.065f, 0.085f, k), z = hp.z - 0.085f - k * 0.045f;
            for (int j = 0; j <= tc; j++)
            {
                float u = (float)j / tc;
                float x = (u * 2f - 1f) * half;
                pos.Add(new Vector3(x, y, z - Mathf.Cos((u * 2f - 1f) * 1.4f) * 0.012f + 0.006f * Mathf.Sin(u * 12f + k * 5f)));
                uv.Add(new Vector2(u * 0.6f, 1f + k * 0.8f));
                float down = Mathf.Clamp01(k * 1.3f);
                bw.Add(EnemyRobes.W((head, 1f - down), (neck, down * 0.6f), (spine2, down * 0.4f)));
            }
        }
        for (int i = 0; i < tr; i++)
            for (int j = 0; j < tc; j++)
            {
                int a = t0 + i * (tc + 1) + j, b = a + tc + 1;
                tris.Add(a); tris.Add(a + 1); tris.Add(b); tris.Add(a + 1); tris.Add(b + 1); tris.Add(b);
            }
        var m = new Mesh { name = "HeadWrap" };
        m.SetVertices(pos); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
        m.boneWeights = bw.ToArray();
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        return m;
    }

    // the soldier's body with what the robe covers taken off: torso, shoulders, arms, legs above the hem
    static Mesh BodyUnder(SkinnedMeshRenderer src, Dictionary<string, int> I, float hemY)
    {
        var covered = new HashSet<int>(new[] { "Hips", "Spine", "Spine1", "Spine2", "LeftShoulder", "RightShoulder", "LeftArm", "RightArm", "LeftForeArm", "RightForeArm", "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg" }.Select(n => I[n]));
        var m = src.sharedMesh; var v = m.vertices; var w = m.boneWeights;
        bool Under(int i) => covered.Contains(w[i].boneIndex0) && v[i].y > hemY - 0.03f;
        var o = Object.Instantiate(m); o.name = "Ch15_UnderRobe";
        int gone = 0;
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var t = m.GetTriangles(s); var keep = new List<int>();
            for (int i = 0; i < t.Length; i += 3) { if (Under(t[i]) && Under(t[i + 1]) && Under(t[i + 2])) { gone++; continue; } keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
            o.SetTriangles(keep, s);
        }
        Debug.Log($"[robe] {gone} body triangles under the robe taken off");
        return o;
    }

    static void Save(Object o, string path)
    {
        var have = AssetDatabase.LoadMainAssetAtPath(path);
        if (have is Mesh dst && o is Mesh m) CopyMesh(m, dst);    // CopySerialized leaves a mesh half-updated when its vertex count changes
        else if (have) EditorUtility.CopySerialized(o, have);
        if (have) EditorUtility.SetDirty(have);
        else AssetDatabase.CreateAsset(o, path);
        AssetDatabase.SaveAssets();
    }

    static void CopyMesh(Mesh s, Mesh d)
    {
        d.Clear(); d.indexFormat = s.indexFormat;
        d.SetVertices(s.vertices); d.SetNormals(s.normals); d.SetTangents(s.tangents);
        var uv = new List<Vector2>();
        for (int c = 0; c < 4; c++) { s.GetUVs(c, uv); if (uv.Count == s.vertexCount) d.SetUVs(c, uv); }
        if (s.colors.Length == s.vertexCount) d.colors = s.colors;
        d.boneWeights = s.boneWeights; d.bindposes = s.bindposes;
        d.subMeshCount = s.subMeshCount;
        for (int i = 0; i < s.subMeshCount; i++) d.SetTriangles(s.GetTriangles(i), i);
        d.RecalculateBounds();
    }

    // the enemy standing, from the front and the side, and in mid-stride (../unity_shots/robe_*.png)
    static void Render()
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.EnemyPrefabPath));
        var er = inst.GetComponent<EnemyRobe>();
        er.wrap.sharedMaterial = new Material(er.wrap.sharedMaterial); er.wrap.sharedMaterial.SetTexture("_BaseMap", er.checkCloth);
        er.robe.sharedMaterial = new Material(er.robe.sharedMaterial); er.robe.sharedMaterial.SetColor("_BaseColor", new Color(0.86f, 0.81f, 0.69f));
        var camGo = new GameObject("cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 35; cam.nearClipPlane = 0.05f;
        cam.backgroundColor = new Color(0.5f, 0.55f, 0.6f); cam.clearFlags = CameraClearFlags.SolidColor;
        var lg = new GameObject("l"); var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.4f; lg.transform.rotation = Quaternion.Euler(35, -150, 0);
        var lg2 = new GameObject("l2"); var li2 = lg2.AddComponent<Light>(); li2.type = LightType.Directional; li2.intensity = 0.6f; lg2.transform.rotation = Quaternion.Euler(20, 40, 0);
        var rt = new RenderTexture(512, 768, 24); cam.targetTexture = rt;
        var anim = inst.GetComponentInChildren<Animator>();
        var run = AssetDatabase.LoadAllAssetsAtPath("Assets/Benghazi/Characters/Soldier/Animations/run forward.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));
        var idle = AssetDatabase.LoadAllAssetsAtPath("Assets/Benghazi/Characters/Soldier/Animations/idle.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));
        var mid = inst.transform.position + Vector3.up * 0.95f;
        foreach (var (name, clip, t, off) in new[] { ("front", idle, 0.5f, new Vector3(0.3f, 0.2f, 3.6f)), ("side", idle, 0.5f, new Vector3(3.6f, 0.2f, 0.4f)), ("stride", run, 0.25f, new Vector3(3.4f, 0.2f, 1.2f)), ("stride_front", run, 0.25f, new Vector3(-1.0f, 0.3f, 3.4f)), ("head", idle, 0.5f, new Vector3(0.5f, 0.15f, 1.2f)), ("head_back", idle, 0.5f, new Vector3(-0.6f, 0.3f, -1.1f)) })
        {
            AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(anim.gameObject, clip, t); AnimationMode.EndSampling();
            var at = name.StartsWith("head") ? anim.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * 0.08f : mid;
            cam.transform.position = name.StartsWith("head") ? at + off.normalized * 0.8f : mid + off; cam.transform.LookAt(at); cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(512, 768, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 512, 768), 0, 0); tex.Apply(); RenderTexture.active = null;
            System.IO.File.WriteAllBytes($"../unity_shots/robe_{name}.png", tex.EncodeToPNG());
            AnimationMode.StopAnimationMode();
        }
        Object.DestroyImmediate(inst); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lg); Object.DestroyImmediate(lg2);
    }
}
