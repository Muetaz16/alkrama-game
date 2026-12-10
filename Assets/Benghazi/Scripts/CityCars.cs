using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// As the scene starts: some of the parked cars of the city become the user's saloon (GunFactorySaloon) - clean,
// shot up or burnt out, and some of the burnt ones lie on their roofs; every other car gets the sculpted cabin
// (GunFactoryCabin) in place of its block-built inside. Done once per scene, the same cars every time (picked by
// where they stand).
public static class CityCars
{
    public static int Saloons, Overturned, Refitted, Crashed, Burning;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Saloons = Overturned = Refitted = Crashed = Burning = 0; SceneManager.sceneLoaded -= Loaded; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Run(); }
    static void Loaded(Scene s, LoadSceneMode m) => Run();

    static uint Hash(Vector3 p) { uint h = (uint)(Mathf.RoundToInt(p.x * 10) * 73856093) ^ (uint)(Mathf.RoundToInt(p.z * 10) * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return h; }

    // the battle area (MapBoundary's square, its smoke band begins at the edge): the cars past it are hidden by the
    // boundary and never reached, so they are left as they are
    static float half = 230f;
    public static bool InPlay(Vector3 p) => Mathf.Abs(p.x) < half + 4f && Mathf.Abs(p.z) < half + 4f;

    public static void Run()
    {
        var mb = Object.FindFirstObjectByType<MapBoundary>(); half = mb ? mb.half : 230f;
        var scene = SceneManager.GetActiveScene();
        Transform holder = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "Cars" && t.childCount > 0 && t.GetChild(0).GetComponent<LODGroup>()) { holder = t; break; }
            if (holder) break;
        }
        if (!holder || holder.Find("refitted")) return;                     // once per scene
        new GameObject("refitted").transform.SetParent(holder, false);
        float t0 = Time.realtimeSinceStartup;
        if (GunFactory.SaloonReady)
        {
            var cars = new List<Transform>(); foreach (Transform c in holder) cars.Add(c);
            foreach (var c in cars)
            {
                if (c.name.StartsWith("saloon") || c.name.Contains("burning") || !InPlay(c.position)) continue;
                if (c.name.StartsWith("pack ") || !c.gameObject.activeSelf) continue;     // the street pack's wrecks, and the cars they stand in for
                uint h = Hash(c.position); bool burnt = c.name.Contains("burnt"); bool shot = c.name.Contains("shot");
                if (burnt ? h % 5 > 1 : h % 4 != 0) continue;                       // 2 burnt in 5, 1 sound car in 4
                var state = !burnt ? ((h >> 6) % 3 == 0 ? GunFactory.SaloonState.Crashed : shot ? GunFactory.SaloonState.Shot : GunFactory.SaloonState.Clean)   // one sound car in three left crashed
                          : (h >> 4) % 2 == 0 ? GunFactory.SaloonState.Overturned : GunFactory.SaloonState.Burnt;
                float ground = c.position.y + (burnt ? 0.14f : 0f);
                var yaw = Quaternion.Euler(0, c.eulerAngles.y, 0);
                var slot = new GameObject("saloon slot").transform; slot.SetParent(holder, false); slot.SetPositionAndRotation(new Vector3(c.position.x, ground, c.position.z), yaw);
                var car = GunFactory.Saloon(slot, state, 4 + (int)((h >> 8) % 6), (int)(h % 1000));
                if (!car) { Object.Destroy(slot.gameObject); continue; }
                // the car straight under "Cars" (CarDamage finds cars there), where the slot put it
                car.transform.SetParent(holder, true); Object.Destroy(slot.gameObject);
                car.isStatic = false;
                c.gameObject.SetActive(false); Object.Destroy(c.gameObject);
                Saloons++; if (state == GunFactory.SaloonState.Overturned) Overturned++; if (state == GunFactory.SaloonState.Crashed) Crashed++;
                // the owner: "with the game's fire effects" - one wreck on its roof in two still burning
                if (state == GunFactory.SaloonState.Overturned && (h >> 9) % 2 == 0) { car.AddComponent<CarFire>(); Burning++; }
            }
        }
        Refitted = GunFactory.RefitInteriors(holder);
        Debug.Log($"[cars] city cars: {Saloons} saloons ({Overturned} on their roofs, {Burning} of them burning, {Crashed} crashed), {Refitted} cabins refitted, {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
    }
}
