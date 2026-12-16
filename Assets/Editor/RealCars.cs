// THE PLACES OF THE PARKED CARS. (Until 16 Dec 2026 this built the two downloaded cars - the white sedan and the SUV,
// Models/Cars - in fourteen paints and eight wrecks. THE OWNER REPLACED THEM AND THEY MUST NEVER BE SEEN AGAIN: their shells
// were torn round the glass, "black patches", and his own models stand in the city now. Nothing here loads them any more.)
//
// CityDetail still walks the streets and decides where a car stood, which way it faced and in what state; that is kept exactly,
// the random sequence with it, so the city is the same city. What this leaves in the scene at each place is an empty SLOT under
// "Cars": its name says the kind and the state ("sedan shot", "suv burnt wreck3"), a box says how much room it takes, and it draws
// nothing. Who fills the slots:
//   CityDetail.StreetPack   the owner's wrecks (car_accent_burnt, car_opel_white_wrecked, van_old, pickup_wrecked ...), nearly all
//   CityCars                the owner's saloon, as the scene starts, in the few left in the battle area; a slot nobody fills is
//                           taken away
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RealCars
{
    const int Colors = 7, WreckKinds = 8;       // only drawn from the city's random sequence, so it runs as it always has
    const float Scale = 4.2f;                    // a slot's box is in the old model's units, scaled as the old car was
    static readonly (string name, Vector3 centre, Vector3 size)[] Kinds =
    {
        ("sedan", new Vector3(0.0002f, 0.1737f, -0.0004f), new Vector3(0.4528f, 0.3468f, 0.9791f)),
        ("suv", new Vector3(-0.0001f, 0.2302f, 0.0002f), new Vector3(0.5241f, 0.4600f, 0.9792f)),
    };
    static readonly List<(int m, Vector3 at, Quaternion rot, int s, Quaternion tilt, int w)> queue = new();
    static System.Random pickRnd = new(4711); static int burntSeen;

    public static bool Ready => true;
    public static int ModelCount => Kinds.Length;
    public static void Init() { queue.Clear(); pickRnd = new System.Random(4711); burntSeen = 0; }

    // state: 0 sound, 1 shot up, 2 burnt out (one in six of those still burning: 3)
    public static void Queue(int model, Vector3 at, Quaternion rot, int state, System.Random rnd)
    {
        float r1 = (float)rnd.NextDouble(), r2 = (float)rnd.NextDouble();
        var tilt = state == 2 ? Quaternion.Euler((r1 - 0.5f) * 5, 0, (r2 - 0.5f) * 6) : state == 1 && r1 < 0.5f ? Quaternion.Euler(r2 < 0.5f ? 1.5f : -1.5f, 0, r1 < 0.25f ? -2.5f : 2.5f) : Quaternion.identity;
        rnd.Next(Colors);
        int wreck = 0;
        if (state == 2)
        {
            wreck = burntSeen % WreckKinds; burntSeen++;
            if (pickRnd.NextDouble() < 0.5) wreck = pickRnd.Next(WreckKinds);
            if (burntSeen % 6 == 3) { state = 3; wreck = pickRnd.Next(2); }
        }
        queue.Add((model, at, rot, state, tilt, wreck));
    }

    public static void Spawn(Transform root)
    {
        if (queue.Count == 0) return;
        var holder = new GameObject("Cars").transform; holder.SetParent(root, false);
        foreach (var q in queue)
        {
            bool wreck = q.s >= 2;
            var go = new GameObject($"{Kinds[q.m].name} {(q.s == 3 ? "burnt burning" : q.s == 2 ? $"burnt wreck{q.w}" : q.s == 1 ? "shot" : "")}");
            go.transform.SetParent(holder, false);
            go.transform.SetPositionAndRotation(q.at + Vector3.down * (wreck ? 0.14f : 0f), q.rot * q.tilt);
            go.transform.localScale = Vector3.one * Scale * (wreck ? 0.985f : 1f);
            Slot(go, q.m);
        }
        Debug.Log($"[cars] {queue.Count} places for cars: {queue.Count(q => q.s == 0)} sound, {queue.Count(q => q.s == 1)} shot up, {queue.Count(q => q.s >= 2)} burnt out (slots: they draw nothing)");
    }

    // an empty place: the box of the car that stood there, and an empty LOD group (the passes that look for "Cars" know it by that)
    static void Slot(GameObject go, int kind)
    {
        if (!go.TryGetComponent<BoxCollider>(out var bc)) bc = go.AddComponent<BoxCollider>();
        bc.center = Kinds[kind].centre; bc.size = Kinds[kind].size * 0.96f;
        if (!go.TryGetComponent<LODGroup>(out var lg)) lg = go.AddComponent<LODGroup>();
        lg.SetLODs(new[] { new LOD(0.014f, new Renderer[0]) });
        go.layer = 2;
    }

    /// <summary>Every old car still in the open scene becomes an empty slot where it stood.</summary>
    public static int StripSceneCars()
    {
        int n = 0;
        foreach (var holder in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t.name == "Cars").ToArray())
            foreach (Transform car in holder)
            {
                var nm = car.name.StartsWith("replaced: ") ? car.name.Substring(10) : car.name;
                int kind = System.Array.FindIndex(Kinds, k => nm.StartsWith(k.name + " ")); if (kind < 0) continue;
                for (int i = car.childCount - 1; i >= 0; i--) Object.DestroyImmediate(car.GetChild(i).gameObject);
                foreach (var c in car.GetComponents<Component>()) if (c && !(c is Transform) && !(c is BoxCollider) && !(c is LODGroup)) Object.DestroyImmediate(c);
                Slot(car.gameObject, kind); n++;
            }
        Debug.Log($"[cars] {n} old cars in the scene made into empty slots");
        return n;
    }

    /// <summary>The old cars out of Corniche.unity and the owner's wrecks into their places, without a rebuild of the city.
    ///   Unity.exe -batchmode -quit -projectPath &lt;proj&gt; -executeMethod RealCars.Retire   (then GameplaySetup.NavOnly)</summary>
    public static void Retire()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        StripSceneCars();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        CityDetail.StreetPackRun();
    }
}
