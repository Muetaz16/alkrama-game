using System.Collections.Generic;
// The hero's moves from Meshy (owner, 9 Dec 2026: "teach him all the martial-arts moves, weapon fighting and the elite
// forces' movement in the field"). The owner rigged his Meshy body in Meshy (Humanoid, Mixamo skeleton) and downloaded
// each library move as an FBX with that body in it (D:/Alkarama/meshy_hero/clips, ~98 MB each). Each one is brought in
// here for a moment as a Humanoid model of its own (its avatar made from its own T-pose), its clip copied out as a
// plain humanoid .anim (muscle curves, no body: a few hundred KB) and the FBX taken out again, so the repository holds
// only the moves. A humanoid clip plays on any humanoid: the soldier's skeleton the player and every enemy wear.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod MeshyClips.Run      (all clips not yet made)
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod MeshyClips.Look     (contact sheet on the player)
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class MeshyClips
{
    const string Src = "D:/Alkarama/meshy_hero/clips";
    public const string Tmp = "Assets/_MeshyTmp";
    public const string Out = "Assets/Benghazi/Characters/Soldier/Animations/Meshy";

    // the moves that repeat (walks, crawls, climbs): looped; everything else plays once
    public static bool Loops(string n) =>
        (n.Contains("Walk") || n.Contains("Crawl") || n.Contains("Climb_Loop") || n.Contains("Stair") || n == "Walking" || n == "Boxing_Practice")
        && !n.Contains("Start") && !n.Contains("Finish");

    // A clip is measured against its avatar's T-pose. The FBX's own default pose is the move's first frame (a guard, a
    // crouch), so an avatar made from it bends every muscle from the wrong zero (the shoulders came out at -2.7, the guard's
    // arms hanging). So each FBX comes in twice: first as a plain skeleton, to read the T-pose Meshy bound the body in
    // (the skin's bind poses); then as a humanoid whose avatar stands in that T-pose, the bones named as the soldier's
    // (both are Mixamo skeletons: the soldier's own bone map is used as it is).
    public static void Run()
    {
        Directory.CreateDirectory(Tmp); Directory.CreateDirectory(Out); AssetDatabase.Refresh();
        var soldier = (ModelImporter)AssetImporter.GetAtPath("Assets/Benghazi/Characters/Soldier/Soldier.fbx");
        var soldierHd = soldier.humanDescription;
        int made = 0, kept = 0, bad = 0;
        foreach (var f in Directory.GetFiles(Src, "*.fbx").OrderBy(x => x))
        {
            string name = Path.GetFileNameWithoutExtension(f), outPath = $"{Out}/{name}.anim";
            if (File.Exists(outPath)) { kept++; continue; }
            string tmp = $"{Tmp}/{name}.fbx";
            File.Copy(f, tmp, true);
            MeshyClipImport.FirstPass.Add(tmp);
            AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport);     // 1. a plain skeleton
            MeshyClipImport.FirstPass.Remove(tmp);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(tmp);
            var skeleton = BindSkeleton(go, out string why);
            if (skeleton == null) { Debug.LogError($"[meshy clips] {name}: no bind pose ({why})"); bad++; AssetDatabase.DeleteAsset(tmp); continue; }
            var mi = (ModelImporter)AssetImporter.GetAtPath(tmp);                       // 2. a humanoid in that T-pose
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            var hd = soldierHd; hd.skeleton = skeleton; hd.human = soldierHd.human;
            mi.humanDescription = hd;
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips) { c.name = name; c.loopTime = Loops(name); }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
            var all = AssetDatabase.LoadAllAssetsAtPath(tmp);
            var av = all.OfType<Avatar>().FirstOrDefault();
            var src = all.OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (!src || !av || !av.isValid || !av.isHuman)
            {
                Debug.LogError($"[meshy clips] {name}: clip {(src ? "ok" : "MISSING")}, avatar {(av ? (av.isValid ? "valid" : "INVALID") + (av.isHuman ? " human" : " NOT HUMAN") : "MISSING")}");
                bad++; AssetDatabase.DeleteAsset(tmp); continue;
            }
            var dst = new AnimationClip();
            EditorUtility.CopySerialized(src, dst);
            dst.name = name;
            AssetDatabase.CreateAsset(dst, outPath);
            Debug.Log($"[meshy clips] {name}: {dst.length:0.00} s, humanoid {dst.humanMotion}, loop {dst.isLooping}, {new FileInfo(outPath).Length / 1024} KB");
            AssetDatabase.DeleteAsset(tmp);
            made++;
        }
        AssetDatabase.DeleteAsset(Tmp);
        AssetDatabase.SaveAssets();
        Debug.Log($"[meshy clips] done: {made} made, {kept} already there, {bad} failed; {Directory.GetFiles(Out, "*.anim").Length} clips in {Out}");
    }

    static GameObject Fresh(GameObject prefab, out Animator anim)
    {
        var man = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        foreach (var b in man.GetComponentsInChildren<Behaviour>(true)) if (b && !(b is Animator)) b.enabled = false;
        anim = man.GetComponentInChildren<Animator>(); anim.applyRootMotion = false;
        man.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        // only his body: the guns, the first-person arms and the gear stay out of the sheet
        foreach (var r in man.GetComponentsInChildren<Renderer>(true))
            r.enabled = r is SkinnedMeshRenderer sm && sm.sharedMesh && sm.sharedMesh.name == HeroOutfit.MeshName;
        return man;
    }

    // can his own hands close? The right hand open, half closed and in a fist (the finger muscles), from above and the side.
    // D:/Alkarama/meshy_hero/look/hand_check.png
    public static void HandCheck()
    {
        var man = Fresh(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath), out var anim);
        anim.Rebind();
        var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var cam = new GameObject("c").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.gray; cam.fieldOfView = 22; cam.nearClipPlane = 0.02f;
        var sun = new GameObject("s").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(50, 150, 0);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = Color.gray * 1.2f;
        var rt = new RenderTexture(480, 480, 24); cam.targetTexture = rt; var tex = new Texture2D(480, 480, TextureFormat.RGB24, false);
        var page = new Texture2D(480 * 3, 480 * 2, TextureFormat.RGB24, false);
        HumanBodyBones[][] ch = {
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal } };
        var rest = ch.Select(f => f.Select(b => anim.GetBoneTransform(b).localRotation).ToArray()).ToArray();
        Vector3 across = (anim.GetBoneTransform(HumanBodyBones.RightIndexProximal).position - anim.GetBoneTransform(HumanBodyBones.RightLittleProximal).position).normalized;
        float[] curls = { 0f, 40f, 80f };
        for (int k = 0; k < 3; k++)
        {
            for (int f = 0; f < 4; f++) for (int j2 = 0; j2 < 3; j2++)
            {
                var t = anim.GetBoneTransform(ch[f][j2]); t.localRotation = rest[f][j2];
            }
            for (int f = 0; f < 4; f++) for (int j2 = 0; j2 < 3; j2++)
            {
                var t = anim.GetBoneTransform(ch[f][j2]);
                var tip = (j2 < 2 ? anim.GetBoneTransform(ch[f][j2 + 1]).position : t.position + (t.position - anim.GetBoneTransform(ch[f][1]).position));
                var a = Vector3.Cross(tip - t.position, Vector3.down).normalized;          // turns the finger's end toward the palm (palms down in his bind pose)
                t.rotation = Quaternion.AngleAxis(curls[k], a) * t.rotation;
            }
            var body0 = man.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh && r.sharedMesh.name == HeroOutfit.MeshName);
            var baked = new Mesh(); body0.BakeMesh(baked, true); body0.enabled = false;
            if (System.Environment.GetEnvironmentVariable("HAND_LONG") == "1") { var lm = new Material(body0.sharedMaterial); lm.SetTexture("_BaseMap", Resources.Load<Texture2D>("HeroOutfits/body_desert_long")); body0.sharedMaterial = lm; }
            var bgo = new GameObject("baked"); bgo.transform.SetPositionAndRotation(body0.transform.position, body0.transform.rotation);
            bgo.AddComponent<MeshFilter>().sharedMesh = baked; bgo.AddComponent<MeshRenderer>().sharedMaterials = body0.sharedMaterials;
            Vector3 c = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position;
            for (int v = 0; v < 2; v++)
            {
                cam.transform.position = c + (v == 0 ? Vector3.up * 0.75f : Vector3.forward * 0.75f); cam.transform.LookAt(c, v == 0 ? Vector3.forward : Vector3.up);
                cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 480, 480), 0, 0); tex.Apply(); RenderTexture.active = null;
                page.SetPixels(480 * k, 480 * (1 - v), 480, 480, tex.GetPixels());
            }
            Object.DestroyImmediate(bgo);
        }
        var body = man.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh && r.sharedMesh.name == HeroOutfit.MeshName);
        var bw = body.sharedMesh.boneWeights; var per = new Dictionary<string, int>();
        foreach (var w in bw) { var n = body.bones[w.boneIndex0].name; if (n.Contains("Hand")) per[n] = per.TryGetValue(n, out var c0) ? c0 + 1 : 1; }
        Debug.Log("[meshy clips] main weight on hand bones: " + string.Join(", ", per.OrderBy(x => x.Key).Select(x => x.Key.Replace("mixamorig:", "") + " " + x.Value)));
        Debug.Log("[meshy clips] right index 1 rotation now " + anim.GetBoneTransform(HumanBodyBones.RightIndexProximal).localEulerAngles);
        page.Apply(); File.WriteAllBytes("D:/Alkarama/meshy_hero/look/hand_check.png", page.EncodeToPNG());
        Object.DestroyImmediate(man); Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(sun.gameObject);
        Debug.Log("[meshy clips] hand check written");
    }

    // his face under one even light from straight in front (owner, 9 Dec 2026: the sides of his jaw stayed dark however
    // the page was lit): as it is, without its normal map, and its normals as colour - which of them makes the dark.
    // D:/Alkarama/meshy_hero/look/face_check.png
    public static void FaceCheck()
    {
        var man = Fresh(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath), out var anim);
        anim.Rebind();
        var head = anim.GetBoneTransform(HumanBodyBones.Head);
        var body0 = man.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName));
        var baked = new Mesh(); body0.BakeMesh(baked, true); body0.enabled = false;
        var bgo = new GameObject("baked"); bgo.transform.SetPositionAndRotation(body0.transform.position, body0.transform.rotation);
        bgo.AddComponent<MeshFilter>().sharedMesh = baked; var mr = bgo.AddComponent<MeshRenderer>();
        Vector3 c = head.position + Vector3.up * 0.13f, fwd = man.transform.forward;
        var cam = new GameObject("c").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.gray; cam.fieldOfView = 20; cam.nearClipPlane = 0.05f;
        cam.transform.position = c + fwd * 1.0f; cam.transform.LookAt(c);
        var sun = new GameObject("s").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.LookRotation(-fwd); sun.intensity = 1.2f; sun.shadows = LightShadows.None;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = Color.gray * 0.5f;
        var rt = new RenderTexture(480, 480, 24); cam.targetTexture = rt; var tex = new Texture2D(480, 480, TextureFormat.RGB24, false);
        var page = new Texture2D(480 * 4, 480, TextureFormat.RGB24, false);
        var real = body0.sharedMaterials;
        if (System.Environment.GetEnvironmentVariable("FACE_LONG") == "1") real = real.Select(m => { var q = new Material(m); q.SetTexture("_BumpMap", Resources.Load<Texture2D>("HeroOutfits/normal_long")); q.SetTexture("_BaseMap", Resources.Load<Texture2D>("HeroOutfits/body_desert_long")); return q; }).ToArray();
        var flat = real.Select(m => { var q = new Material(m); q.SetTexture("_BumpMap", null); q.DisableKeyword("_NORMALMAP"); return q; }).ToArray();
        var nrm = new Mesh(); nrm.vertices = baked.vertices; nrm.triangles = baked.triangles; nrm.normals = baked.normals;
        nrm.colors = baked.normals.Select(n => new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f)).ToArray();
        var vc = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default"));
        for (int k = 0; k < 3; k++)
        {
            if (k == 2) { bgo.GetComponent<MeshFilter>().sharedMesh = nrm; mr.sharedMaterials = new[] { vc }; } else mr.sharedMaterials = k == 0 ? real : flat;
            cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 480, 480), 0, 0); tex.Apply(); RenderTexture.active = null;
            page.SetPixels(480 * k, 0, 480, 480, tex.GetPixels());
        }
        // the fourth: lit only by two lamps from either side in front at his jaw's height, as the character page now is
        mr.sharedMaterials = real; bgo.GetComponent<MeshFilter>().sharedMesh = baked; sun.enabled = false;
        var side = man.transform.right; var lamps = new List<Light>();
        // the character page's lamps as CharacterPreview puts them (x his right, y up, z toward the lens); FACE_RIG picks them
        var rig = new (Vector3 at, float p, bool key)[] { (new Vector3(1.2f, 2.3f, 3.0f), 7.6f, true), (new Vector3(-1.6f, 2.1f, -2.3f), 6.4f, false), (new Vector3(-1.8f, 1.4f, 1.9f), 6.0f, false), (new Vector3(1.8f, 1.4f, 1.9f), 4.2f, false) };
        var pick = System.Environment.GetEnvironmentVariable("FACE_RIG") ?? "0123";
        for (int i = 0; i < rig.Length; i++)
        {
            if (!pick.Contains(i.ToString())) continue;
            var l = new GameObject("l").AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.intensity = rig[i].p;
            l.transform.position = man.transform.position + side * rig[i].at.x + Vector3.up * rig[i].at.y + fwd * rig[i].at.z;
            if (rig[i].key) { l.type = LightType.Spot; l.spotAngle = 46f; l.innerSpotAngle = 30f; l.transform.LookAt(man.transform.position + Vector3.up * 1.35f); }
            lamps.Add(l);
        }
        cam.backgroundColor = new Color(0.03f, 0.034f, 0.04f); RenderSettings.ambientLight = Color.black;
        cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 480, 480), 0, 0); tex.Apply(); RenderTexture.active = null;
        page.SetPixels(480 * 3, 0, 480, 480, tex.GetPixels());
        foreach (var l in lamps) Object.DestroyImmediate(l.gameObject);
        Debug.Log("[meshy clips] face: normal map " + (real[0].GetTexture("_BumpMap") ? real[0].GetTexture("_BumpMap").name : "none") + ", smoothness " + real[0].GetFloat("_Smoothness") + ", shader " + real[0].shader.name);
        page.Apply(); File.WriteAllBytes("D:/Alkarama/meshy_hero/look/face_check.png", page.EncodeToPNG());
        Object.DestroyImmediate(bgo); Object.DestroyImmediate(man); Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(sun.gameObject);
        Debug.Log("[meshy clips] face check written");
    }

    // the truth beside the copy: a move played on Meshy's own skeleton (as it came, no humanoid) and the humanoid copy
    // on the player, at the same moments. D:/Alkarama/meshy_hero/look/diag_<name>.png  (MESHY_DIAG=Block1,Left_Jab_from_Guard)
    public static void Diag()
    {
        var names = (System.Environment.GetEnvironmentVariable("MESHY_DIAG") ?? "Block1").Split(',');
        Directory.CreateDirectory(Tmp); AssetDatabase.Refresh();
        var man = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        foreach (var b in man.GetComponentsInChildren<Behaviour>(true)) if (b && !(b is Animator)) b.enabled = false;
        foreach (var r in man.GetComponentsInChildren<Renderer>(true)) r.enabled = r is SkinnedMeshRenderer sm && sm.sharedMesh && sm.sharedMesh.name == HeroOutfit.MeshName;
        var anim = man.GetComponentInChildren<Animator>(); man.transform.position = new Vector3(1.2f, 0, 0);
        var cam = new GameObject("c").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.gray; cam.fieldOfView = 40;
        cam.transform.position = new Vector3(0.6f, 1.1f, 4.6f); cam.transform.LookAt(new Vector3(0.6f, 0.9f, 0));
        var sun = new GameObject("s").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(40, 160, 0);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = Color.gray;
        var rt = new RenderTexture(640, 480, 24); cam.targetTexture = rt; var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
        foreach (var name in names)
        {
            string tmp = $"{Tmp}/{name}.fbx"; File.Copy($"{Src}/{name}.fbx", tmp, true);
            MeshyClipImport.FirstPass.Add(tmp); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport); MeshyClipImport.FirstPass.Remove(tmp);
            var src = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(tmp)); src.transform.position = Vector3.zero;
            foreach (var a in src.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
            var gclip = AssetDatabase.LoadAllAssetsAtPath(tmp).OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));
            var hclip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{Out}/{name}.anim");
            var page = new Texture2D(640 * 3, 480, TextureFormat.RGB24, false);
            for (int k = 0; k < 3; k++)
            {
                float t = gclip.length * (0.2f + 0.3f * k);
                bool legacy = gclip.legacy; gclip.legacy = true; gclip.SampleAnimation(src, t); gclip.legacy = legacy;
                hclip.SampleAnimation(anim.gameObject, t);
                cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0); tex.Apply(); RenderTexture.active = null;
                page.SetPixels(640 * k, 0, 640, 480, tex.GetPixels());
            }
            page.Apply(); File.WriteAllBytes($"D:/Alkarama/meshy_hero/look/diag_{name}.png", page.EncodeToPNG());
            Object.DestroyImmediate(src); AssetDatabase.DeleteAsset(tmp);
            Debug.Log($"[meshy clips] diag {name}: left Meshy's own skeleton, right the humanoid copy on the player");
        }
        AssetDatabase.DeleteAsset(Tmp);
    }

    // every transform of the model, each bone the skin holds at its bind pose (local to its parent), the rest as they are
    static SkeletonBone[] BindSkeleton(GameObject go, out string why)
    {
        why = null;
        var smr = go ? go.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.bones.Length).FirstOrDefault() : null;
        if (!smr || smr.sharedMesh == null || smr.sharedMesh.bindposes.Length != smr.bones.Length) { why = smr ? "bind poses do not match the bones" : "no skin"; return null; }
        var bind = new System.Collections.Generic.Dictionary<Transform, Matrix4x4>();
        var bp = smr.sharedMesh.bindposes;
        for (int i = 0; i < bp.Length; i++) if (smr.bones[i]) bind[smr.bones[i]] = smr.transform.localToWorldMatrix * bp[i].inverse;
        Matrix4x4 World(Transform t) => bind.TryGetValue(t, out var m) ? m : t.parent ? World(t.parent) * Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) : t.localToWorldMatrix;
        var list = new System.Collections.Generic.List<SkeletonBone>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            var local = t == go.transform || !t.parent ? Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) : World(t.parent).inverse * World(t);
            list.Add(new SkeletonBone { name = t.name, position = local.GetColumn(3), rotation = local.rotation, scale = t.localScale });
        }
        return list.ToArray();
    }

    // A contact sheet: the player (his body on the soldier's skeleton) in each clip at a third and two thirds through,
    // rendered off-screen, eight to a row, the clip's name under it. D:/Alkarama/meshy_hero/look/sheet_<n>.png
    public static void Look()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath);
        var only = System.Environment.GetEnvironmentVariable("MESHY_ONLY");
        var clips = Directory.GetFiles(Out, "*.anim").OrderBy(x => x).Where(x => only == null || only.Split(',').Contains(Path.GetFileNameWithoutExtension(x))).Select(AssetDatabase.LoadAssetAtPath<AnimationClip>).ToArray();
        var man = Fresh(prefab, out var anim);
        Debug.Log($"[meshy clips] look: animator on {anim.name}, avatar {(anim.avatar ? anim.avatar.name + (anim.avatar.isHuman ? " human" : " NOT HUMAN") : "none")}, body renderers {man.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled)}");
        var camGo = new GameObject("lookcam"); var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.32f, 0.33f, 0.35f); cam.fieldOfView = 30f;
        var light = new GameObject("lookSun").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2.2f;
        light.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
        const int W = 256, H = 320, Cols = 8, Rows = 4;
        var rt = new RenderTexture(W, H, 24); cam.targetTexture = rt;
        var cell = new Texture2D(W, H, TextureFormat.RGB24, false);
        string dir = "D:/Alkarama/meshy_hero/look"; Directory.CreateDirectory(dir);
        int per = Cols * Rows / 2, sheet = 0;     // two frames per clip
        for (int s = 0; s < clips.Length; s += per, sheet++)
        {
            var page = new Texture2D(W * Cols, H * Rows, TextureFormat.RGB24, false);
            var names = new System.Collections.Generic.List<string>();
            for (int k = 0; k < per && s + k < clips.Length; k++)
                for (int fr = 0; fr < 2; fr++)
                {
                    var c = clips[s + k];
                    // each frame on a fresh copy of him: a fall sampled before left its mark on the next move's arms, Rebind or not
                    Object.DestroyImmediate(man); man = Fresh(prefab, out anim);
                    c.SampleAnimation(anim.gameObject, c.length * (fr == 0 ? 0.33f : 0.66f));
                    var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                    var at = hips ? hips.position : Vector3.up;
                    camGo.transform.position = new Vector3(at.x + 2.6f, 1.0f, at.z + 4.4f);
                    camGo.transform.LookAt(new Vector3(at.x, Mathf.Max(0.55f, at.y * 0.85f), at.z));
                    cam.Render();
                    RenderTexture.active = rt; cell.ReadPixels(new Rect(0, 0, W, H), 0, 0); cell.Apply(); RenderTexture.active = null;
                    int idx = k * 2 + fr, col = idx % Cols, row = Rows - 1 - idx / Cols;
                    page.SetPixels(col * W, row * H, W, H, cell.GetPixels());
                    if (fr == 0) names.Add(c.name);
                }
            page.Apply();
            File.WriteAllBytes($"{dir}/sheet_{sheet}.png", page.EncodeToPNG());
            File.WriteAllText($"{dir}/sheet_{sheet}.txt", string.Join("\n", names.Select((n, i) => $"row {i / (Cols / 2) + 1} pair {i % (Cols / 2) + 1}: {n}")));
            Debug.Log($"[meshy clips] sheet {sheet}: {string.Join(", ", names)}");
        }
        Object.DestroyImmediate(man); Object.DestroyImmediate(camGo); Object.DestroyImmediate(light.gameObject);
    }
}

// the import settings of a Meshy move while it is in Tmp: first a plain skeleton (no materials, keyframes reduced)
public class MeshyClipImport : AssetPostprocessor
{
    public static readonly System.Collections.Generic.HashSet<string> FirstPass = new();

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(MeshyClips.Tmp)) return;
        var mi = (ModelImporter)assetImporter;
        if (!FirstPass.Contains(assetPath)) return;          // the second pass: Run has set it as a humanoid
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false;
        mi.animationCompression = ModelImporterAnimationCompression.Optimal;
    }

}
