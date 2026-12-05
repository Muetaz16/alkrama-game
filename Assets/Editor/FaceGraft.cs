// The main character's own face (owner, 3 Dec 2026): no helmet, a man's face. The soldier model (Ch15) has no
// head under its helmet - a hood, a face mask and goggles - so the head, hair, beard and eyelashes of the Mixamo
// character Adam (Ch08, same skeleton, his head bone at the very same place) are put on the soldier's body, and
// everything the soldier wore on his head is taken off that copy of the body. Only the player wears it; the
// squad and the enemy keep the soldier model as it is.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FaceGraft.Run
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class FaceGraft
{
    const string Dir = "Assets/Benghazi/Characters/Face";
    const string AdamFbx = Dir + "/Adam.fbx";
    const string SoldierFbx = "Assets/Benghazi/Characters/Soldier/Soldier.fbx";
    const float NeckCut = 1.43f;        // Adam's body is kept above this height (mesh units, = metres at 1.8 m tall): head and neck

    public static void Run()
    {
        var (face, faceMats) = BuildFace();
        var bare = BareSoldier();
        Apply(face, faceMats, bare);
        Render("face");
        Debug.Log("[face] done");
    }

    static string Short(string bone) => bone.Substring(bone.IndexOf(':') + 1);

    // Adam's head as one mesh skinned to the soldier's bones: skin (face, ears, neck), and hair, beard and eyelashes
    static (Mesh, Material[]) BuildFace()
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(AdamFbx);
        if (mi.animationType != ModelImporterAnimationType.Generic || mi.importAnimation)
        { mi.animationType = ModelImporterAnimationType.Generic; mi.importAnimation = false; mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; mi.SaveAndReimport(); }
        if (!System.IO.Directory.Exists(Dir + "/Textures")) { mi.ExtractTextures(Dir + "/Textures"); AssetDatabase.Refresh(); mi.SaveAndReimport(); }
        var adam = AssetDatabase.LoadAssetAtPath<GameObject>(AdamFbx);
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierFbx).GetComponentInChildren<SkinnedMeshRenderer>();
        var sIndex = new Dictionary<string, int>();
        for (int i = 0; i < soldier.bones.Length; i++) sIndex[Short(soldier.bones[i].name)] = i;

        var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tan = new List<Vector4>(); var uv = new List<Vector2>(); var bw = new List<BoneWeight>();
        var skinTris = new List<int>(); var hairTris = new List<int>();
        foreach (var r in adam.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            bool hair = r.name.EndsWith("Hair") || r.name.EndsWith("Beard") || r.name.EndsWith("Eyelashes");
            if (!hair && !r.name.EndsWith("Body")) continue;
            var m = r.sharedMesh; var v = m.vertices; var n = m.normals; var t = m.tangents; var u = m.uv; var w = m.boneWeights;
            int Map(int b) => sIndex.TryGetValue(Short(r.bones[b].name), out var j) ? j : sIndex["Head"];
            var remap = new Dictionary<int, int>();
            int Vert(int i)
            {
                if (remap.TryGetValue(i, out var k)) return k;
                k = pos.Count; remap[i] = k;
                pos.Add(v[i]); nrm.Add(n[i]); tan.Add(t.Length > 0 ? t[i] : new Vector4(1, 0, 0, 1)); uv.Add(u[i]);
                var x = w[i];
                bw.Add(new BoneWeight { boneIndex0 = Map(x.boneIndex0), weight0 = x.weight0, boneIndex1 = Map(x.boneIndex1), weight1 = x.weight1, boneIndex2 = Map(x.boneIndex2), weight2 = x.weight2, boneIndex3 = Map(x.boneIndex3), weight3 = x.weight3 });
                return k;
            }
            var tris = m.triangles;
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                // the body: only the head and neck (above the collar line, and not out on the shoulders)
                if (!hair && (Mathf.Min(v[a].y, Mathf.Min(v[b].y, v[c].y)) < NeckCut || Mathf.Max(Mathf.Abs(v[a].x), Mathf.Max(Mathf.Abs(v[b].x), Mathf.Abs(v[c].x))) > 0.12f)) continue;
                var list = hair ? hairTris : skinTris;
                list.Add(Vert(a)); list.Add(Vert(b)); list.Add(Vert(c));
            }
        }
        var mesh = new Mesh { name = "AdamHead", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(pos); mesh.SetNormals(nrm); mesh.SetTangents(tan); mesh.SetUVs(0, uv); mesh.boneWeights = bw.ToArray();
        mesh.subMeshCount = 2; mesh.SetTriangles(skinTris, 0); mesh.SetTriangles(hairTris, 1);
        mesh.bindposes = soldier.sharedMesh.bindposes;
        mesh.RecalculateBounds();
        Save(mesh, Dir + "/AdamHead.asset");
        Debug.Log($"[face] head: {pos.Count} vertices, {skinTris.Count / 3} skin and {hairTris.Count / 3} hair triangles");

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/Textures/{n}.png");
        var skin = new Material(lit) { name = "AdamSkin" };
        skin.SetTexture("_BaseMap", Tex("Ch08_1001_Diffuse")); skin.SetTexture("_BumpMap", Tex("Ch08_1001_Normal")); skin.EnableKeyword("_NORMALMAP");
        skin.SetFloat("_Smoothness", 0.35f);
        var hairM = new Material(lit) { name = "AdamHair" };
        hairM.SetTexture("_BaseMap", Tex("Ch08_1003_Diffuse")); hairM.SetTexture("_BumpMap", Tex("Ch08_1003_Normal")); hairM.EnableKeyword("_NORMALMAP");
        hairM.SetFloat("_AlphaClip", 1f); hairM.SetFloat("_Cutoff", 0.35f); hairM.EnableKeyword("_ALPHATEST_ON"); hairM.SetFloat("_Cull", 0f); hairM.SetFloat("_Smoothness", 0.25f);
        hairM.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        var hairTex = Tex("Ch08_1003_Diffuse");
        if (hairTex) { var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(hairTex)); if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.SaveAndReimport(); } }
        Save(skin, Dir + "/AdamSkin.mat"); Save(hairM, Dir + "/AdamHair.mat");
        return (mesh, new[] { AssetDatabase.LoadAssetAtPath<Material>(Dir + "/AdamSkin.mat"), AssetDatabase.LoadAssetAtPath<Material>(Dir + "/AdamHair.mat") });
    }

    // The soldier's body with everything on his head taken off (helmet, its rails and night-vision mount, goggles,
    // headset, hood and face mask): the head-bound pieces of the mesh, found by what is joined to what. The
    // pieces low on the neck (the collar of his top) are left.
    static Mesh BareSoldier()
    {
        var r = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierFbx).GetComponentInChildren<SkinnedMeshRenderer>();
        var m = r.sharedMesh; var v = m.vertices; var bw = m.boneWeights; var bones = r.bones;
        int head = System.Array.FindIndex(bones, b => Short(b.name) == "Head");
        float headY = m.bindposes[head].inverse.MultiplyPoint(Vector3.zero).y;
        var key = new Dictionary<Vector3Int, int>(); var weld = new int[v.Length];
        for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 2000f); if (!key.TryGetValue(k, out var id)) { id = key.Count; key[k] = id; } weld[i] = id; }
        var parent = Enumerable.Range(0, key.Count).ToArray();
        int F(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        bool H(int i) { var w = bw[i]; float s = 0; if (w.boneIndex0 == head) s += w.weight0; if (w.boneIndex1 == head) s += w.weight1; if (w.boneIndex2 == head) s += w.weight2; return s > 0.5f; }
        var headTris = new List<(int s, int i)>();
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var t = m.GetTriangles(s);
            for (int i = 0; i < t.Length; i += 3)
                if (H(t[i]) && H(t[i + 1]) && H(t[i + 2])) { headTris.Add((s, i)); parent[F(weld[t[i]])] = F(weld[t[i + 1]]); parent[F(weld[t[i + 1]])] = F(weld[t[i + 2]]); }
        }
        // a piece goes if any of it is above the jaw line (the collar pieces are all lower)
        var topOf = new Dictionary<int, float>();
        var tris = Enumerable.Range(0, m.subMeshCount).Select(s => m.GetTriangles(s)).ToArray();
        foreach (var (s, i) in headTris) { int g = F(weld[tris[s][i]]); float y = Mathf.Max(v[tris[s][i]].y, Mathf.Max(v[tris[s][i + 1]].y, v[tris[s][i + 2]].y)); topOf[g] = Mathf.Max(topOf.TryGetValue(g, out var o) ? o : -9f, y); }
        var drop = new HashSet<(int, int)>(headTris.Where(x => topOf[F(weld[tris[x.s][x.i]])] > headY + 0.075f));
        var bare = Object.Instantiate(m); bare.name = "Ch15_Bareheaded";
        int gone = 0;
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var keep = new List<int>();
            for (int i = 0; i < tris[s].Length; i += 3) { if (drop.Contains((s, i))) { gone++; continue; } keep.Add(tris[s][i]); keep.Add(tris[s][i + 1]); keep.Add(tris[s][i + 2]); }
            bare.SetTriangles(keep, s);
        }
        Save(bare, Dir + "/Ch15_Bareheaded.asset");
        Debug.Log($"[face] soldier: {gone} head-gear triangles taken off");
        return AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/Ch15_Bareheaded.asset");
    }

    // on the player prefab: the bare-headed body, and the face beside it on the same bones
    static void Apply(Mesh face, Material[] faceMats, Mesh bare)
    {
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        var body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        body.sharedMesh = bare;
        var old = body.transform.parent.Find("Face"); if (old) Object.DestroyImmediate(old.gameObject);
        var go = new GameObject("Face"); go.transform.SetParent(body.transform.parent, false);
        go.transform.localPosition = body.transform.localPosition; go.transform.localRotation = body.transform.localRotation; go.transform.localScale = body.transform.localScale;
        var smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/AdamHead.asset"); smr.sharedMaterials = faceMats;
        smr.bones = body.bones; smr.rootBone = body.rootBone; smr.updateWhenOffscreen = true;
        PrefabUtility.SaveAsPrefabAsset(root, SoldierSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    static void Save(Object o, string path)
    {
        var have = AssetDatabase.LoadMainAssetAtPath(path);
        if (have) { EditorUtility.CopySerialized(o, have); EditorUtility.SetDirty(have); }
        else AssetDatabase.CreateAsset(o, path);
        AssetDatabase.SaveAssets();
    }

    // close-ups of the player prefab's head from the front, the side and behind (../unity_shots/face_*.png)
    public static void Render(string tag)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        var anim = inst.GetComponentInChildren<Animator>(); var hb = anim.GetBoneTransform(HumanBodyBones.Head);
        var camGo = new GameObject("cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 30; cam.nearClipPlane = 0.01f;
        cam.backgroundColor = new Color(0.5f, 0.55f, 0.6f); cam.clearFlags = CameraClearFlags.SolidColor;
        var lg = new GameObject("l"); var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.6f; lg.transform.rotation = Quaternion.Euler(30, 160, 0);
        var rt = new RenderTexture(512, 512, 24); cam.targetTexture = rt;
        var fwd = inst.transform.forward; var right = inst.transform.right;
        foreach (var (vn, off) in new[] { ("front", fwd * 0.75f + Vector3.up * 0.05f), ("side", right * 0.7f + fwd * 0.15f + Vector3.up * 0.1f), ("back", -fwd * 0.6f - right * 0.3f + Vector3.up * 0.35f), ("body", fwd * 2.6f + Vector3.up * -0.5f) })
        {
            cam.transform.position = hb.position + off; cam.transform.LookAt(hb.position + Vector3.up * (vn == "body" ? -0.75f : 0.05f)); cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(512, 512, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); tex.Apply(); RenderTexture.active = null;
            System.IO.File.WriteAllBytes($"../unity_shots/{tag}_{vn}.png", tex.EncodeToPNG());
        }
        Object.DestroyImmediate(inst); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lg);
    }
}
