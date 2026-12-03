using UnityEngine;
using UnityEngine.SceneManagement;

// The breakwater boulders were set down, when the scene was built, wherever the web city had a grey "rock"
// primitive. Some of those were nothing of the kind: boulders five metres across came out hanging three to ten
// metres up beside buildings, sitting inside houses and in the middle of streets. A breakwater stone belongs on
// the beach. So, as the scene loads, every boulder whose first support (looking straight down, other boulders
// ignored) is not sand, or whose bottom is above the beach, is taken out; the rest are left as they are.
public static class StrayRocks
{
    public static int Removed { get; private set; }
    public static int Kept { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded;
        Sweep();
    }

    static void OnLoaded(Scene s, LoadSceneMode m) => Sweep();

    public static void Sweep()
    {
        var bw = GameObject.Find("Breakwater");
        if (!bw) return;
        Physics.SyncTransforms();
        int removed = 0, kept = 0;
        var gone = new System.Collections.Generic.List<GameObject>();
        foreach (Transform t in bw.transform)
        {
            if (!t.gameObject.activeSelf) continue;
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) continue;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            if (b.min.y > 1.8f || !OnSand(b.center, bw.transform)) gone.Add(t.gameObject);
            else kept++;
        }
        foreach (var g in gone) { g.SetActive(false); removed++; }
        Removed += removed; Kept = kept;
        if (removed > 0) Debug.Log($"[rocks] took out {removed} boulders that were in the air, in buildings or in the streets; {kept} left on the beach");
    }

    static bool OnSand(Vector3 c, Transform breakwater)
    {
        var hits = Physics.RaycastAll(new Vector3(c.x, 80f, c.z), Vector3.down, 160f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (p, q) => p.distance.CompareTo(q.distance));
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(breakwater)) continue;
            var r = h.collider.GetComponent<Renderer>() ?? h.collider.GetComponentInParent<Renderer>();
            string mn = r && r.sharedMaterial ? r.sharedMaterial.name : "";
            return mn.Contains("Sand");
        }
        return true;   // nothing under it at all: out over open water, where a breakwater stone may stand
    }
}
