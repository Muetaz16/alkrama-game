// What are the small upright cylinders in the scene? Logs every renderer about barrel-sized.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod BarrelDebug.Run
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BarrelDebug
{
    static string PathOf(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var hits = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
            .Where(r => { var b = r.bounds; return b.size.y > 0.5f && b.size.y < 1.6f && b.size.x > 0.4f && b.size.x < 1.2f && b.size.z > 0.4f && b.size.z < 1.2f && b.min.y < 0.6f; })
            .ToList();
        Debug.Log($"[barrel] {hits.Count} barrel-sized renderers");
        foreach (var g in hits.GroupBy(r => (r.sharedMaterial ? r.sharedMaterial.name : "-") + " | " + PathOf(r.transform.parent ? r.transform.parent : r.transform)).OrderByDescending(g => g.Count()).Take(15))
        {
            var r = g.First(); var m = r.sharedMaterial;
            Debug.Log($"[barrel] {g.Count(),4} x {g.Key} | size {r.bounds.size} | colour {(m && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "-")} | enabled {r.enabled}");
        }
    }
}
