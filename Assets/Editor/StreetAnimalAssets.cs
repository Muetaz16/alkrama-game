// The owner's street animals as game pieces (12 Dec 2026): what Tools/blender/prep_street_animals.py made
// (D:/Alkarama/wildlife_out: <name>.fbx skinned with five takes, <name>_base/_normal.png, <name>.json) copied into
// Models/Wildlife/Ready, and for each one URP/Lit fur (matte: smoothness 0.12, no metal), an animator with the five takes
// and a prefab (Resources/Wildlife/<name>.prefab): the model turned to face +Z, everything on Ignore Raycast, no collider
// of any kind, StreetAnimal + StreetAnimalInfo (the speeds its takes were made for).
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod StreetAnimalAssets.Build
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

public static class StreetAnimalAssets
{
    const string Src = "D:/Alkarama/wildlife_out", Ready = "Assets/Benghazi/Models/Wildlife/Ready", MatDir = "Assets/Benghazi/Materials/Wildlife", Out = "Assets/Benghazi/Resources/Wildlife";
    public static readonly string[] Names = { "cat_a", "cat_b", "cat_c", "dog_malinois" };
    public static readonly string[] Takes = { "Idle_Sit", "Idle_Look", "Walk_Trot", "Startle", "Panic_Run" };

    [System.Serializable] class Take { public int frames; public bool loop; public float speed; }
    [System.Serializable] class Takes5 { public Take Walk_Trot, Panic_Run, Idle_Look, Idle_Sit, Startle; }
    [System.Serializable] class Info { public string name, kind; public int raw_tris, tris; public float shoulder, nose_rump, scale; public float[] size; public Takes5 takes; }

    public static void Build()
    {
        Directory.CreateDirectory(Ready); Directory.CreateDirectory(MatDir); Directory.CreateDirectory(Out);
        foreach (var n in Names)
            foreach (var ext in new[] { ".fbx", "_base.png", "_normal.png", ".json" })
            {
                var f = $"{Src}/{n}{ext}"; if (File.Exists(f)) File.Copy(f, $"{Ready}/{n}{ext}", true);
            }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var log = new System.Text.StringBuilder();
        foreach (var n in Names) log.AppendLine(Make(n));
        AssetDatabase.SaveAssets();
        File.WriteAllText("D:/Alkarama/unity_shots_urp/animal_assets.log", log.ToString());
        Debug.Log("[animals] " + log);
    }

    static string Make(string n)
    {
        var fbx = $"{Ready}/{n}.fbx"; var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (!model) return $"{n}: no {fbx}";
        var info = JsonUtility.FromJson<Info>(File.ReadAllText($"{Ready}/{n}.json"));
        // the fur: matte, its own folds
        var mp = $"{MatDir}/{n}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Ready}/{n}_base.png")); m.SetColor("_BaseColor", Color.white);
        var nm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Ready}/{n}_normal.png");
        if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        m.SetFloat("_Smoothness", 0.12f); m.SetFloat("_Metallic", 0f); m.SetFloat("_SpecularHighlights", 1f); m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); m.enableInstancing = false; EditorUtility.SetDirty(m);
        // the takes into an animator
        var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToList();
        var cp = $"{MatDir}/{n}.controller"; AssetDatabase.DeleteAsset(cp);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(cp); var sm = ac.layers[0].stateMachine; int found = 0;
        foreach (var t in Takes)
        {
            var c = clips.FirstOrDefault(x => x.name == t || x.name.EndsWith("|" + t));
            var st = sm.AddState(t); st.motion = c; if (c) found++;
            if (t == "Idle_Look") sm.defaultState = st;
        }
        // the prefab
        var root = new GameObject(n); var inst = (GameObject)PrefabUtility.InstantiatePrefab(model); inst.name = "Model"; inst.transform.SetParent(root.transform, false);
        // facing +Z: the head ahead of the pelvis
        var head = inst.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Chest");          var pelvis = inst.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Pelvis");          // (the chest, not the head: the head bone ends at a nose that may be turned aside, as cat_a's is)
        string facing = "?";
        if (head && pelvis)
        {
            var f = head.position - pelvis.position; f.y = 0; float yaw = Mathf.Round(Vector3.SignedAngle(f, Vector3.forward, Vector3.up) / 90f) * 90f;          // (the spine laid on an axis in Blender: a quarter turn exactly)
            inst.transform.localRotation = Quaternion.Euler(0, yaw, 0) * inst.transform.localRotation; facing = $"turned {yaw:F0} deg to face +Z";
        }
        var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr)
        {
            smr.sharedMaterial = m; smr.shadowCastingMode = ShadowCastingMode.On; smr.receiveShadows = true;
            smr.lightProbeUsage = LightProbeUsage.BlendProbes; smr.reflectionProbeUsage = ReflectionProbeUsage.Off; smr.updateWhenOffscreen = false;
            smr.skinnedMotionVectors = false; smr.quality = SkinQuality.Bone2;
        }
        if (!inst.TryGetComponent<Animator>(out var an)) an = inst.AddComponent<Animator>();
        an.runtimeAnimatorController = ac; an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        foreach (var col in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
        var si = root.AddComponent<StreetAnimalInfo>();
        si.runSpeed = info.takes.Panic_Run.speed; si.walkSpeed = info.takes.Walk_Trot.speed; si.length = info.nose_rump; si.shoulder = info.shoulder;
        root.AddComponent<StreetAnimal>();
        var b = smr ? smr.bounds.size : Vector3.zero;
        var pp = $"{Out}/{n}.prefab"; PrefabUtility.SaveAsPrefabAsset(root, pp); Object.DestroyImmediate(root);
        return $"{n}: {info.tris} tris, shoulder {info.shoulder:F3} m, nose to rump {info.nose_rump:F3} m, {found}/5 takes ({string.Join(", ", clips.Select(c => c.name + (c.isLooping ? " loop" : "")))}), {facing}, mesh {b.x:F2} x {b.y:F2} x {b.z:F2}, run {si.runSpeed:F2} m/s walk {si.walkSpeed:F2} m/s";
    }
}

// the FBX: a generic skeleton, its takes as clips (the idles, the walk and the run loop), no materials of its own
class StreetAnimalImport : AssetPostprocessor
{
    bool Mine => assetPath.Replace('\\', '/').Contains("/Models/Wildlife/Ready/");
    void OnPreprocessModel()
    {
        if (!Mine) return; var mi = (ModelImporter)assetImporter;
        mi.animationType = ModelImporterAnimationType.Generic; mi.importAnimation = true; mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false; mi.globalScale = 1f; mi.useFileScale = true;
        mi.animationCompression = ModelImporterAnimationCompression.Optimal; mi.resampleCurves = true;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
    }
    void OnPreprocessAnimation()
    {
        if (!Mine) return; var mi = (ModelImporter)assetImporter;
        var clips = mi.defaultClipAnimations;
        foreach (var c in clips)
        {
            var nm = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name; c.name = nm;
            c.loopTime = !nm.StartsWith("Startle"); c.loopPose = false; c.lockRootRotation = false; c.lockRootHeightY = false; c.keepOriginalPositionY = true; c.keepOriginalOrientation = true;
        }
        mi.clipAnimations = clips;
    }
    void OnPreprocessTexture()
    {
        if (!Mine) return; var ti = (TextureImporter)assetImporter;
        ti.maxTextureSize = 1024; ti.mipmapEnabled = true; ti.anisoLevel = 4; ti.textureCompression = TextureImporterCompression.CompressedHQ;
        if (assetPath.EndsWith("_normal.png")) ti.textureType = TextureImporterType.NormalMap;
    }
}
