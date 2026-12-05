// How far the soldier's hips wander sideways / back and forth over one cycle of each run clip, as the clip is
// imported now (the body should stay over the capsule). Debug helper.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod SprintProbe.Run
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;

public static class SprintProbe
{
    public static void Run()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Benghazi/Characters/Soldier/Soldier.fbx")
                    ?? AssetDatabase.FindAssets("Soldier t:Model").Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault(m => m && m.name == "Soldier");
        if (!model) { Debug.Log("[sprintprobe] no soldier model"); return; }
        var dir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(model)).Replace('\\', '/') + "/Animations";
        foreach (var name in new[] { "walk forward", "run forward", "sprint forward", "sprint forward left", "sprint forward right", "run left" })
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath($"{dir}/{name}.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (!clip) { Debug.Log($"[sprintprobe] {name}: missing"); continue; }
            var go = (GameObject)Object.Instantiate(model);
            var anim = go.GetComponent<Animator>(); var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            float xMin = 1e9f, xMax = -1e9f, zMin = 1e9f, zMax = -1e9f, yawMin = 1e9f, yawMax = -1e9f; int n = 60;
            // played the way the game plays it: through the animator, root motion not applied
            anim.applyRootMotion = false; anim.runtimeAnimatorController = null;
            var graph = UnityEngine.Playables.PlayableGraph.Create("probe");
            var cp = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
            UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "out", anim).SetSourcePlayable(cp);
            graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
            graph.Play();
            try
            {
                for (int i = 0; i <= n * 2; i++)
                {
                    graph.Evaluate(i == 0 ? 0f : clip.length / n);
                    if (i < n) continue;                                    // one cycle to settle, then measure the second
                    var p = go.transform.InverseTransformPoint(hips.position);
                    float yaw = Mathf.DeltaAngle(0, (Quaternion.Inverse(go.transform.rotation) * hips.rotation).eulerAngles.y);
                    xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x); zMin = Mathf.Min(zMin, p.z); zMax = Mathf.Max(zMax, p.z);
                    yawMin = Mathf.Min(yawMin, yaw); yawMax = Mathf.Max(yawMax, yaw);
                }
            }
            finally { graph.Destroy(); Object.DestroyImmediate(go); }
            var s = AssetImporter.GetAtPath($"{dir}/{name}.fbx") as ModelImporter; var ci = s ? s.clipAnimations.FirstOrDefault() : null;
            var avg = clip.averageSpeed;
            Debug.Log($"[sprintprobe] {name}: {clip.length:F2} s, hips side {xMin:F2}..{xMax:F2} m (swing {(xMax - xMin) * 100:F0} cm), fore/aft {zMin:F2}..{zMax:F2} (swing {(zMax - zMin) * 100:F0} cm), hips yaw {yawMin:F0}..{yawMax:F0} deg, clip travel {avg.x:F2},{avg.z:F2} m/s"
                      + (ci != null ? $", bakeXZ {ci.lockRootPositionXZ} bakeRot {ci.lockRootRotation}" : ""));
        }
    }
}
