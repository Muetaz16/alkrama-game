// What is on the seafront by the mission start? Beach and promenade objects, what the ground is under a line of
// points from the start out to the water, and two shots (../unity_shots/probe_sea_*.png).
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod SeafrontProbe.Run
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SeafrontProbe
{
    static string PathOf(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); Physics.SyncTransforms();
        foreach (var n in new[] { "Beach dry", "Beach wet", "Seafront", "Promenade" })
        {
            var g = GameObject.Find(n);
            if (!g) { Debug.Log($"[probe] {n}: NOT FOUND"); continue; }
            var r = g.GetComponentsInChildren<Renderer>(true);
            Debug.Log($"[probe] {n}: active {g.activeInHierarchy}, renderers {r.Length} (on {r.Count(x => x.enabled && x.gameObject.activeInHierarchy)})" + (r.Length > 0 ? $", bounds {r.Aggregate(r[0].bounds, (b, x) => { b.Encapsulate(x.bounds); return b; }).size}" : ""));
        }
        var player = GameObject.Find("Player"); var start = player ? player.transform.position : new Vector3(116.7f, 0, -112.6f);
        var sea = CityDetail.SeaDirection();
        for (int i = 0; i <= 12; i++)
        {
            var p = start + sea * (i * 5f);
            var hits = Physics.RaycastAll(new Vector3(p.x, 60, p.z), Vector3.down, 120f).OrderBy(h => h.distance).Take(2).ToArray();
            var desc = string.Join(" ; ", hits.Select(h => { var rr = h.collider.GetComponent<Renderer>(); return $"{PathOf(h.collider.transform)} [{(rr && rr.sharedMaterial ? rr.sharedMaterial.name : "-")}] y {h.point.y:F2}"; }));
            Debug.Log($"[probe] {i * 5,3} m toward the sea: {desc}");
        }
        ShaderUtil.allowAsyncCompilation = false;
        var cam = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include).First(c => c.CompareTag("MainCamera"));
        if (player) player.SetActive(false);
        cam.fieldOfView = 70f; cam.aspect = 16f / 9f;
        var side = Vector3.Cross(Vector3.up, sea);
        cam.transform.position = start + Vector3.up * 1.7f; cam.transform.rotation = Quaternion.LookRotation(sea + side * 0.6f - Vector3.up * 0.15f);
        SceneBuilder.Shoot(cam, "probe_sea_1.png");
        cam.transform.position = start + sea * 12f + Vector3.up * 3.5f; cam.transform.rotation = Quaternion.LookRotation(side - Vector3.up * 0.25f);
        SceneBuilder.Shoot(cam, "probe_sea_2.png");
    }
}
