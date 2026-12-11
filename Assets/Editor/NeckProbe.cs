using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Which renderer draws the streaks round the heroes' necks (11 Dec 2026, the heroes gate's pictures): the player's prefab
// with a hero's head on, the neck from the front and from behind, with everything on and then with one part off at a time.
//   Unity -batchmode -quit -projectPath <proj> -executeMethod NeckProbe.Run   ->  D:/Alkarama/unity_shots_urp/neck_*.png, neckprobe.log
public static class NeckProbe
{
    const string Dir = "D:/Alkarama/unity_shots_urp";
    public static void Run()
    {
        var log = new StreamWriter(Path.Combine(Dir, "neckprobe.log"), true);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var man = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
            var anim = man.GetComponentInChildren<Animator>();
            SoldierUniform.Dress(anim.gameObject, SoldierUniform.Hero, true);
            var key = System.Environment.GetEnvironmentVariable("NECK_HEAD") ?? "hero_0_main";
            var head = CharacterHeads.Wear(anim.gameObject, key);
            var body = CharacterHeads.Body(anim.gameObject);
            log.WriteLine($"head {key}: {(head ? head.sharedMesh.name : "none")} ({CharacterHeads.Info}); body {(body ? body.sharedMesh.name : "none")}, HeadOff {(body ? body.GetBlendShapeWeight(body.sharedMesh.GetBlendShapeIndex("HeadOff")) : -1)}");
            var hb = anim.GetBoneTransform(HumanBodyBones.Head); var nb = anim.GetBoneTransform(HumanBodyBones.Neck);
            var at = nb ? nb.position : man.transform.position + Vector3.up * 1.55f;
            var box = new Bounds(at, new Vector3(0.3f, 0.3f, 0.3f));
            foreach (var r in man.GetComponentsInChildren<Renderer>(true))
                if (r.enabled && r.gameObject.activeInHierarchy && r.bounds.Intersects(box))
                    log.WriteLine($"  near the neck: {r.name} ({r.GetType().Name}) mesh {(r is SkinnedMeshRenderer s ? s.sharedMesh?.name : r.GetComponent<MeshFilter>()?.sharedMesh?.name)} mats [{string.Join(", ", r.sharedMaterials.Select(m => m ? m.name : "-"))}]");

            var lg = new GameObject("sun").AddComponent<Light>(); lg.type = LightType.Directional; lg.intensity = 1.6f; lg.transform.rotation = Quaternion.Euler(30, 160, 0);
            var cg = new GameObject("cam"); var cam = cg.AddComponent<Camera>(); cam.fieldOfView = 22; cam.nearClipPlane = 0.05f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.1f, 0.1f, 0.3f);
            var rt = new RenderTexture(700, 700, 24); cam.targetTexture = rt;
            var fwd = man.transform.forward;
            var collar = man.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Collar").ToArray();
            void Shot(string tag)
            {
                foreach (var (side, dir, up) in new[] { ("front", fwd, 0.03f), ("back", -fwd, 0.03f), ("side", man.transform.right, 0.03f), ("face", fwd, 0.14f) })
                {
                    cg.transform.position = at + Vector3.up * up + dir * 0.9f; cg.transform.LookAt(at + Vector3.up * up);
                    lg.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.5f);
                    cam.Render(); RenderTexture.active = rt; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(Dir, $"neck_{key}_{tag}_{side}.png"), t.EncodeToPNG()); Object.DestroyImmediate(t);
                }
            }
            Shot("all");
            foreach (var c in collar) c.enabled = false; Shot("nocollar"); foreach (var c in collar) c.enabled = true;
            if (body) { body.enabled = false; Shot("nobody"); body.enabled = true; }
            if (head) { head.enabled = false; Shot("nohead"); head.enabled = true; }
            log.WriteLine("shots written");
        }
        catch (System.Exception e) { log.WriteLine("ERROR " + e); }
        finally { log.Close(); }
    }
}
