// Where the soldier's joints sit in his bind pose, in the body mesh's own space (for fitting another body to his
// skeleton). Debug helper.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod BodyProbe.Run
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BodyProbe
{
    public static void Run()
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath);
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            Debug.Log($"[body] renderer {r.name}: mesh {r.sharedMesh?.name} verts {r.sharedMesh?.vertexCount} bounds {r.sharedMesh?.bounds} subs {r.sharedMesh?.subMeshCount} mats {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "-"))} local pos {r.transform.localPosition} rot {r.transform.localEulerAngles} scale {r.transform.localScale} root {r.rootBone?.name} enabled {r.enabled} active {r.gameObject.activeSelf}");
        var body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var m = body.sharedMesh;
        for (int i = 0; i < body.bones.Length; i++)
        {
            var n = body.bones[i].name; n = n.Substring(n.IndexOf(':') + 1);
            if (new[] { "Hips", "Spine", "Neck", "Head", "HeadTop_End", "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "LeftHandMiddle1", "RightArm", "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightFoot" }.Contains(n))
                Debug.Log($"[body] bone {n}: {m.bindposes[i].inverse.MultiplyPoint(Vector3.zero):F3}");
        }
        var anim = root.GetComponentInChildren<Animator>();
        Debug.Log($"[body] animator on {anim.name}, avatar {anim.avatar?.name}, model local scale {anim.transform.localScale}, pos {anim.transform.localPosition}");
    }
}
