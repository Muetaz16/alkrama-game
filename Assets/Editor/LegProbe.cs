// Side views of the legs while he runs: the player (his scan on the soldier's skeleton) next to the enemy soldier
// (the Mixamo body it was fitted to), in the same frames of the same clips -> ../unity_shots/legs_<clip>_<n>.png
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;

public static class LegProbe
{
    // the clip as the game plays it: a humanoid clip through the Animator (retargeted), not curve sampling
    static void Pose(Animator a, AnimationClip clip, float t)
    {
        a.Rebind();
        var g = UnityEngine.Playables.PlayableGraph.Create();
        var cp = UnityEngine.Animations.AnimationClipPlayable.Create(g, clip); cp.SetApplyFootIK(true);
        UnityEngine.Animations.AnimationPlayableOutput.Create(g, "o", a).SetSourcePlayable(cp);
        cp.SetTime(t); g.Evaluate(0); g.Destroy();
    }
    static AnimationClip Clip(AnimationClip[] inController, string name) =>
        inController.FirstOrDefault(c => c.name == name) ??
        AssetDatabase.LoadAllAssetsAtPath($"Assets/Benghazi/Characters/Soldier/Animations/{name}.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

    public static void Run()
    {
        var me = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        var sol = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        {   // the second one wears the soldier's own Mixamo body again
            var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Benghazi/Characters/Soldier/Soldier.fbx").GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
            var dst = sol.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
            dst.sharedMesh = src.sharedMesh; dst.sharedMaterials = src.sharedMaterials;
        }
        me.transform.position = Vector3.zero; sol.transform.position = new Vector3(0, 0, 1.5f);
        foreach (var c in me.GetComponentsInChildren<MonoBehaviour>(true).Concat(sol.GetComponentsInChildren<MonoBehaviour>(true))) c.enabled = false;
        var aMe = me.GetComponentInChildren<Animator>(); var aSol = sol.GetComponentInChildren<Animator>();
        var camGo = new GameObject("cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 30; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.72f, 0.74f);
        var lightGo = new GameObject("sun"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 1.4f; lightGo.transform.rotation = Quaternion.Euler(40, 120, 0);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
        var clips = aMe.runtimeAnimatorController.animationClips;
        System.IO.Directory.CreateDirectory("../unity_shots");
        foreach (var name in new[] { "sprint forward", "run forward", "up run forward", "up walk forward" })
        {
            var clip = Clip(clips, name); if (!clip) { Debug.Log($"[legs] no clip {name}"); continue; }
            for (int k = 0; k < 4; k++)
            {
                Pose(aMe, clip, clip.length * k / 4f); Pose(aSol, clip, clip.length * k / 4f);
                me.transform.position = Vector3.zero; sol.transform.position = new Vector3(0, 0, 1.5f);
                foreach (var a in new[] { aMe, aSol }) { var hp = a.GetBoneTransform(HumanBodyBones.Hips); var off = a.transform.parent.position - new Vector3(hp.position.x, a.transform.parent.position.y, hp.position.z); a.transform.position += off; }
                cam.transform.position = new Vector3(5.5f, 0.9f, 0.75f); cam.transform.LookAt(new Vector3(0, 0.85f, 0.75f));
                var rt = new RenderTexture(1000, 800, 24); cam.targetTexture = rt; cam.aspect = 1000f / 800f; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1000, 800, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1000, 800), 0, 0); tex.Apply();
                System.IO.File.WriteAllBytes($"../unity_shots/legs_{name.Replace(" ", "_")}_{k}.png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            }
        }
        // standing: front and back, side by side
        foreach (var (name, t) in new[] { ("idle aiming", 0.3f), ("idle", 0.3f), ("up idle", 0.3f) })
        {
            var clip = Clip(clips, name); if (!clip) continue;
            foreach (var (view, dz) in new[] { ("front", 1f), ("back", -1f) })
            {
                Pose(aMe, clip, t); Pose(aSol, clip, t);
                me.transform.position = Vector3.zero; sol.transform.position = new Vector3(1.1f, 0, 0);
                foreach (var a in new[] { aMe, aSol }) { var hp = a.GetBoneTransform(HumanBodyBones.Hips); var off = a.transform.parent.position - new Vector3(hp.position.x, a.transform.parent.position.y, hp.position.z); a.transform.position += off; }
                cam.transform.position = new Vector3(0.55f, 0.95f, 5.5f * dz); cam.transform.LookAt(new Vector3(0.55f, 0.9f, 0));
                var rt = new RenderTexture(1000, 800, 24); cam.targetTexture = rt; cam.aspect = 1000f / 800f; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1000, 800, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1000, 800), 0, 0); tex.Apply();
                System.IO.File.WriteAllBytes($"../unity_shots/stand_{name.Replace(' ', '_')}_{view}.png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            }
        }
        Object.DestroyImmediate(me); Object.DestroyImmediate(sol); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
        Debug.Log("[legs] done");
    }
}
