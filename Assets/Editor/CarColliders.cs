// Bullet collision for the parked cars.
// RealCars gives each car one BoxCollider: fine for walking into, useless for a bullet hole - the box is
// not where the bodywork is, so a hole decal floats in the air off a wing or sits inside the bonnet, and
// there is no telling a window from a door. Each car therefore also carries a MeshCollider of its own
// body ("Body collider", a child), and the box moves to the Ignore Raycast layer: people still collide
// with the simple box, rounds and lines of sight meet the real shape.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod CarColliders.Run
// (swaps it in the scene as it is; CityDetail's full rebuild calls Apply so it survives a regeneration)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CarColliders
{
    public const string ChildName = "Body collider";

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        int n = Apply();
        if (n < 0) { EditorApplication.Exit(1); return; }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    /// <summary>Returns the number of cars set up, or -1 if the cars could not be found.</summary>
    public static int Apply()
    {
        Transform holder = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)) if (t.name == "Cars" && t.childCount > 0 && t.GetChild(0).GetComponent<LODGroup>()) { holder = t; break; }
        if (!holder) { Debug.LogError("[cars] no 'Cars' object with LOD groups in the scene"); return -1; }
        // no car stands on the lighthouse grounds: the plinth and its walls are built over that spot, and a car
        // left there ends up walled into the stone
        var lh = SceneBuilder.FindLighthouse(); int buried = 0;
        for (int i = holder.childCount - 1; i >= 0; i--)
        {
            var c = holder.GetChild(i); var d = c.position - lh; d.y = 0;
            if (c.name.StartsWith("pack ")) continue;        // the street pack's wrecks: CityDetail.StreetPack places and shapes them
            if (d.magnitude < 22f) { Object.DestroyImmediate(c.gameObject); buried++; }
        }
        Debug.Log($"[cars] {buried} car(s) removed from the lighthouse grounds (within 22 m of {lh})");
        int done = 0, tris = 0;
        foreach (Transform car in holder)
        {
            if (car.name.StartsWith("pack ") || !car.gameObject.activeSelf) continue;   // the pack's wrecks carry their own; a car one stands in for is off
            // RealCars leaves the mesh a round should meet on the car itself (the whole shell, glass and all, or
            // what is left of a wreck); the drawn shell is in pieces
            var lod0 = car.Find("LOD0"); var mf = car.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) mf = lod0 ? lod0.GetComponent<MeshFilter>() : null;
            if (!mf || !mf.sharedMesh) { Debug.LogWarning($"[cars] {car.name}: no LOD0 mesh, left as it was"); continue; }
            var old = car.Find(ChildName); if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(ChildName); go.transform.SetParent(car, false); go.isStatic = true; go.layer = 0;
            go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            car.gameObject.layer = 2;                       // Ignore Raycast: the box is for bodies, not bullets
            done++; tris += mf.sharedMesh.triangles.Length / 3;
        }
        Debug.Log($"[cars] bullet colliders: {done} cars, {tris} triangles in all; walking still uses the boxes");
        return done;
    }
}
