// Pictures of the commando RHIB (CommandoBoat) on the Corniche's sea, from the angles of the reference photographs
// and round it, for checking its shape without a build. Nothing is saved.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod BoatShot.Run -- <out dir>
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BoatShot
{
    public static void Run()
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "--");
        string outDir = i >= 0 && i + 1 < a.Length ? a[i + 1] : "Temp"; System.IO.Directory.CreateDirectory(outDir);
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var sea = GameObject.Find("Sea"); var mf = sea.GetComponent<MeshFilter>().sharedMesh; var M = sea.transform.localToWorldMatrix;
        // the sea vertex nearest the middle of the map is on the shore; go 30 m out to sea from it
        Vector3 shore = Vector3.zero; float best = 1e9f;
        foreach (var v in mf.vertices) { var w = M.MultiplyPoint3x4(v); float d = new Vector2(w.x, w.z).magnitude; if (d < best) { best = d; shore = w; } }
        var outDirSea = new Vector3(shore.x, 0, shore.z).normalized; var pos = shore + outDirSea * 30f; pos.y = -0.22f;
        var root = new GameObject("RHIB").transform; root.SetPositionAndRotation(pos, Quaternion.LookRotation(-outDirSea));
        CommandoBoat.Build(root);
        int tris = 0; foreach (var f in root.GetComponentsInChildren<MeshFilter>()) tris += f.sharedMesh.triangles.Length / 3;
        Debug.Log($"[boat] at {pos}, {root.childCount} parts, {tris} triangles");
        foreach (var f in root.GetComponentsInChildren<MeshFilter>())
        {
            var vs = f.sharedMesh.vertices; int bad = 0; foreach (var v in vs) if (float.IsNaN(v.x + v.y + v.z)) bad++;
            Debug.Log($"[boat]   {f.name}: {vs.Length} v, bounds {f.sharedMesh.bounds.center} {f.sharedMesh.bounds.size}{(bad > 0 ? $", {bad} NaN" : "")}");
        }

        // the game renders its reflection probe at start; do the same so the black hull shows its sheen
        DynamicGI.UpdateEnvironment();
        // headless, the sky's ambient is never computed (everything in shade goes pitch black): a flat sky-coloured fill
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.50f, 0.52f, 0.55f);
        foreach (var p in Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None)) { p.RenderProbe(); }
        var cam = new GameObject("shot cam").AddComponent<Camera>(); cam.fieldOfView = 40; cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000;
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.aspect = 1280f / 720f;
        void Shot(string name, Vector3 eyeLocal, Vector3 atLocal)
        {
            cam.transform.position = root.TransformPoint(eyeLocal); cam.transform.LookAt(root.TransformPoint(atLocal));
            cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, name + ".png"), t.EncodeToPNG()); RenderTexture.active = null;
        }
        Shot("boat_photo_angle", new Vector3(7.5f, 4.2f, 5.0f), new Vector3(0, 0.6f, 0.2f));      // high on the starboard bow, like the photograph
        Shot("boat_side", new Vector3(10f, 1.4f, 0f), new Vector3(0, 0.6f, 0));
        Shot("boat_front", new Vector3(1.5f, 1.6f, 11f), new Vector3(0, 0.7f, 0));
        Shot("boat_rear", new Vector3(-4f, 2.6f, -9f), new Vector3(0, 0.6f, 0));
        Shot("boat_top", new Vector3(0.01f, 12f, 0), new Vector3(0, 0, 0));
        Shot("boat_shore_view", new Vector3(-3f, 1.9f, 10f) + Vector3.zero, new Vector3(0, 0.4f, 0));   // like the player's view from the beach
    }
}
