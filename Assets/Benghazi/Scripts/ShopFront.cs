using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// One of the street shops behind a raised roller shutter (Editor/ShopFronts.cs opens them in the facades and stocks
// them: grocer, clothes shop, barber, household goods, cleaning supplies). What waits inside is decided when the map
// is made, at random over the whole map:
//   Empty   nobody, nothing: a shop to clear and pass
//   Sortie  men inside who come out at you through the shutter as you come down the street
//   Ambush  men who stay hidden inside, beside the opening, out of sight from the street, for when you look in
//   Mined   nobody, but mines on the floor
// The men are only made when you come near (out of your sight), and only once: a shop you have cleared stays clear.
public class ShopFront : MonoBehaviour
{
    public enum Kind { Grocery, Clothes, Barber, Household, Cleaning }
    public enum Mode { Empty, Sortie, Ambush, Mined }

    public Kind kind; public Mode mode;
    public Vector3 inside;                       // on the floor, a metre or two in from the shutter
    public Vector3[] hides = new Vector3[0];     // where an ambusher waits (beside the opening, behind the wall)
    public Vector3[] mines = new Vector3[0];
    public float width, depth;

    public static readonly List<ShopFront> All = new();
    public static int Woken, MenMade, MinesMade;
    bool done, rolled; float next;
    public static int Rerolled;
    static bool off, offRead; static PlayerController pc; static EnemySpawner sp;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Woken = MenMade = MinesMade = Rerolled = 0; offRead = false; pc = null; sp = null; }

    public static string Summary => All.Count == 0 ? "no shops"
        : $"{All.Count} shops ({string.Join(", ", All.GroupBy(s => s.kind).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}"))}; "
        + $"{string.Join(", ", All.GroupBy(s => s.mode).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}"))}), woken {Woken}, men {MenMade}, mines {MinesMade}, empty ones that got a man this game {Rerolled}";

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Update()
    {
        if (done || Time.time < next) return;
        next = Time.time + 0.5f + (GetHashCode() & 7) * 0.02f;
        if (!offRead) { offRead = true; var cl = System.Environment.CommandLine; off = cl.Contains("-autotest") || cl.Contains("-fullplaytest") || cl.Contains("-squadprobe") || cl.Contains("-menushot"); }
        if (off || !Difficulty.Chosen || GameStart.MenuOpen) return;
        if (!rolled)
        {
            // an open shop that was baked empty is not always empty: in two games out of three someone waits in it
            // (behind the wall beside the opening if it has a place for that, otherwise ready to come out at you)
            rolled = true;
            if (mode == Mode.Empty && Random.value < 0.67f)
            {
                if (hides.Length > 0 && Random.value < 0.6f) { mode = Mode.Ambush; Rerolled++; }
                else if (GetComponent<EnemyDoorway>()) { mode = Mode.Sortie; Rerolled++; }
            }
        }
        if (mode == Mode.Empty) return;
        if (!pc) pc = FindFirstObjectByType<PlayerController>(); if (!pc) return;
        var pp = pc.transform.position; var d = transform.position - pp; d.y = 0; float dist = d.magnitude;
        if (!sp) sp = FindFirstObjectByType<EnemySpawner>();

        switch (mode)
        {
            case Mode.Mined:
                if (dist > 90f || !EnemyThreats.Instance) return;
                foreach (var m in mines) { EnemyThreats.Instance.LayFixedMine(m); MinesMade++; }
                Wake(); return;
            case Mode.Sortie:
                if (dist > 46f || dist < 9f || !sp || Seen(inside)) return;
                var dw = GetComponent<EnemyDoorway>(); if (!dw) { done = true; return; }
                int n = Random.value < 0.45f ? 2 : 1;
                for (int i = 0; i < n; i++) if (sp.Sortie(dw)) MenMade++;
                Wake(); return;
            case Mode.Ambush:
                if (dist > 38f || !sp) return;
                bool any = false;
                foreach (var h in hides)
                {
                    if (Seen(h)) continue;
                    var look = transform.position - h; look.y = 0;
                    if (sp.Holdout(h, look)) { MenMade++; any = true; }
                }
                if (any || dist < 12f) Wake();
                return;
        }
    }

    void Wake() { done = true; Woken++; }
    /// <summary>Taken for a side task (SideTasks): nobody comes out of it or lies in wait in it by the shop's own rules.</summary>
    public void Reserve() { mode = Mode.Empty; rolled = true; done = true; }

    static bool Seen(Vector3 at)
    {
        var cam = Camera.main; if (!cam) return false;
        var eye = cam.transform.position;
        for (int k = 0; k < 2; k++)
        {
            var to = at + Vector3.up * (k == 0 ? 0.6f : 1.6f);
            if (!Physics.Linecast(eye + (to - eye).normalized * 0.7f, to, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
        }
        return false;
    }
}
