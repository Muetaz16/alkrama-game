using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

// Three ammunition crates somewhere on the map, in different places every mission and far from one another. At a
// crate (G) the player fills up: every weapon gets a full magazine and its full reserve again, the launcher its four
// spare rounds, and the grenades are made up. A crate can be used again after a short while.
// Nothing in the scene refers to this: it starts itself and puts the crates out when the mission begins.
public class AmmoCrates : MonoBehaviour
{
    public const int Count = 3;
    public const float Reach = 2.8f, Cooldown = 20f, ShowWithin = 90f;

    public class Crate { public Transform t; public float readyAt; }
    public static readonly List<Crate> Crates = new();
    public static int Uses { get; private set; }
    public static float MinSpacing { get; private set; }
    static AmmoCrates inst;

    PlayerController player; WeaponController gun; TacticalMechanics gear; EnemySpawner sp;
    int[] fullReserve; bool placed, off; float toastUntil; string toast = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; Crates.Clear(); Uses = 0; MinSpacing = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst || !FindFirstObjectByType<PlayerController>()) return;
        Crates.Clear(); Uses = 0;
        inst = new GameObject("Ammo crates").AddComponent<AmmoCrates>();
    }

    void Awake()
    {
        string cl = System.Environment.CommandLine;
        off = cl.Contains("-autotest") || cl.Contains("-fullplaytest") || cl.Contains("-squadprobe") || cl.Contains("-menushot");
    }

    void Update()
    {
        if (off) return;
        if (!player)
        {
            player = FindFirstObjectByType<PlayerController>(); if (!player) return;
            gun = player.GetComponent<WeaponController>(); gear = player.GetComponent<TacticalMechanics>(); sp = FindFirstObjectByType<EnemySpawner>();
        }
        // what "full" is: what he sets out with
        if (fullReserve == null && gun && gun.weapons != null && gun.weapons.Length > 4 && gun.weapons[4].magSize == 1)
            fullReserve = gun.weapons.Select(w => w.reserve).ToArray();
        if (!placed && Difficulty.Chosen && !GameStart.MenuOpen && sp && fullReserve != null) { placed = true; Place(); }
        var k = Keyboard.current; var g = Gamepad.current;
        bool press = (k != null && k.gKey.wasPressedThisFrame) || (g != null && g.dpad.down.wasPressedThisFrame);
        if (press && placed && !GameStart.MenuOpen && gun && !gun.externalInput) UseNearest();
    }

    // ---------- where ----------
    void Place()
    {
        var pp = player.transform.position;
        var cand = new List<Vector3>();
        foreach (var s in sp.spots)
        {
            if (Vector3.Distance(s, pp) < 45f) continue;
            if (!NavMesh.SamplePosition(s, out var h, 2f, NavMesh.AllAreas)) continue;
            var at = h.position;
            // against the side of the street rather than in the middle of it
            if (NavMesh.FindClosestEdge(at, out var edge, NavMesh.AllAreas) && edge.distance < 9f && edge.distance > 0.05f)
            {
                var into = (at - edge.position); into.y = 0;
                if (into.sqrMagnitude > 1e-3f && NavMesh.SamplePosition(edge.position + into.normalized * 1.1f, out var h2, 1f, NavMesh.AllAreas)) at = h2.position;
            }
            if (Physics.CheckBox(at + Vector3.up * 0.6f, new Vector3(0.6f, 0.4f, 0.45f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            cand.Add(at);
        }
        var chosen = new List<Vector3>();
        // far apart: ask for a lot of room between them first, and for less only if the map does not have it
        foreach (float apart in new[] { 170f, 140f, 110f, 80f, 50f, 20f })
        {
            for (int tries = 0; tries < 60 && chosen.Count < Count; tries++)
            {
                chosen.Clear();
                var pool = cand.OrderBy(_ => Random.value).ToList();
                foreach (var c in pool)
                {
                    if (chosen.All(o => Vector3.Distance(o, c) >= apart)) chosen.Add(c);
                    if (chosen.Count == Count) break;
                }
            }
            if (chosen.Count == Count) break;
        }
        foreach (var c in chosen) Crates.Add(new Crate { t = Build(c) });
        MinSpacing = float.MaxValue;
        for (int i = 0; i < Crates.Count; i++) for (int j = i + 1; j < Crates.Count; j++) MinSpacing = Mathf.Min(MinSpacing, Vector3.Distance(Crates[i].t.position, Crates[j].t.position));
        if (Crates.Count < 2) MinSpacing = 0;
        Debug.Log($"[crates] {Crates.Count} ammunition crates out of {cand.Count} possible places, at least {MinSpacing:F0} m apart: " + string.Join("  ", Crates.Select(c => c.t.position.ToString("F0"))));
    }

    // ---------- what it looks like ----------
    static Transform Build(Vector3 at)
    {
        var root = new GameObject("Ammo crate").transform; root.position = at; root.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
        var wood = Rp.Lit("Crate olive wood", new Color(0.27f, 0.31f, 0.17f), 0f, 0.18f);
        var dark = Rp.Lit("Crate dark wood", new Color(0.17f, 0.2f, 0.11f), 0f, 0.15f);
        var steel = Rp.Lit("Crate steel", new Color(0.13f, 0.13f, 0.12f), 0.7f, 0.4f);
        var paint = Rp.Lit("Crate stencil", new Color(0.86f, 0.74f, 0.2f), 0f, 0.3f);
        var can = Rp.Lit("Ammo can", new Color(0.2f, 0.25f, 0.14f), 0.5f, 0.35f);
        var brass = Rp.Lit("Crate brass", new Color(0.78f, 0.6f, 0.22f), 0.9f, 0.6f);
        Transform Box(string name, Material m, Vector3 pos, Vector3 size, Vector3 euler = default, bool collide = false)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
            if (!collide) Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(root, false); g.transform.localPosition = pos; g.transform.localScale = size; g.transform.localEulerAngles = euler;
            g.GetComponent<Renderer>().sharedMaterial = m; return g.transform;
        }
        // the crate: 1.0 x 0.42 x 0.5 m, on two skids, with battens, steel corners and rope-handle cleats
        Box("body", wood, new Vector3(0, 0.27f, 0), new Vector3(1.0f, 0.42f, 0.5f), default, true);
        Box("skid a", dark, new Vector3(-0.32f, 0.03f, 0), new Vector3(0.09f, 0.06f, 0.52f));
        Box("skid b", dark, new Vector3(0.32f, 0.03f, 0), new Vector3(0.09f, 0.06f, 0.52f));
        foreach (float x in new[] { -0.36f, 0.36f })
        {
            Box("batten front", dark, new Vector3(x, 0.27f, 0.256f), new Vector3(0.08f, 0.42f, 0.02f));
            Box("batten back", dark, new Vector3(x, 0.27f, -0.256f), new Vector3(0.08f, 0.42f, 0.02f));
        }
        foreach (float x in new[] { -0.5f, 0.5f }) foreach (float z in new[] { -0.25f, 0.25f })
            Box("corner", steel, new Vector3(x * 0.99f, 0.27f, z * 0.99f), new Vector3(0.035f, 0.43f, 0.035f));
        foreach (float x in new[] { -0.505f, 0.505f }) Box("handle", steel, new Vector3(x, 0.31f, 0), new Vector3(0.02f, 0.05f, 0.2f));
        Box("latch a", steel, new Vector3(-0.22f, 0.44f, 0.257f), new Vector3(0.05f, 0.08f, 0.015f));
        Box("latch b", steel, new Vector3(0.22f, 0.44f, 0.257f), new Vector3(0.05f, 0.08f, 0.015f));
        Box("stencil band", paint, new Vector3(0, 0.3f, 0.2515f), new Vector3(0.5f, 0.045f, 0.004f));
        Box("stencil band 2", paint, new Vector3(0, 0.22f, 0.2515f), new Vector3(0.32f, 0.025f, 0.004f));
        // the lid thrown back, and what is inside: rows of cartridges in their trays
        Box("lid", wood, new Vector3(0, 0.62f, -0.33f), new Vector3(1.0f, 0.03f, 0.5f), new Vector3(-72f, 0, 0));
        Box("tray", dark, new Vector3(0, 0.475f, 0), new Vector3(0.94f, 0.02f, 0.44f));
        for (int i = 0; i < 7; i++) Box("belt " + i, brass, new Vector3(-0.39f + i * 0.13f, 0.492f, 0), new Vector3(0.09f, 0.022f, 0.38f));
        // two steel ammunition cans beside it
        Box("can a", can, new Vector3(0.74f, 0.1f, 0.05f), new Vector3(0.16f, 0.2f, 0.3f), new Vector3(0, 14f, 0), true);
        Box("can a handle", steel, new Vector3(0.74f, 0.21f, 0.05f), new Vector3(0.03f, 0.02f, 0.16f), new Vector3(0, 14f, 0));
        Box("can b", can, new Vector3(0.72f, 0.3f, 0.02f), new Vector3(0.16f, 0.2f, 0.3f), new Vector3(0, -22f, 0));
        Box("can b handle", steel, new Vector3(0.72f, 0.41f, 0.02f), new Vector3(0.03f, 0.02f, 0.16f), new Vector3(0, -22f, 0));
        var ob = root.gameObject.AddComponent<NavMeshObstacle>(); ob.shape = NavMeshObstacleShape.Box; ob.center = new Vector3(0.1f, 0.3f, 0); ob.size = new Vector3(1.3f, 0.6f, 0.6f); ob.carving = true;
        return root;
    }

    // ---------- filling up ----------
    public static Crate Nearest(Vector3 from, float reach)
    {
        Crate best = null; float bd = reach;
        foreach (var c in Crates) { if (!c.t) continue; float d = Vector3.Distance(c.t.position, from); if (d < bd) { bd = d; best = c; } }
        return best;
    }

    /// <summary>Fill up at the crate within reach (any crate, wherever it is, when 'anywhere' - for the automated probe). Returns the rounds taken.</summary>
    public static int UseNearest(bool anywhere = false)
    {
        if (!inst || !inst.gun || inst.fullReserve == null) return 0;
        var c = Nearest(inst.player.transform.position, anywhere ? 1e6f : Reach);
        if (c == null) return 0;
        if (Time.time < c.readyAt)
        {
            inst.Toast(Loc.T($"الصندوق يُجهَّز — انتظر {Mathf.CeilToInt(c.readyAt - Time.time)} ث", $"CRATE RESTOCKING — {Mathf.CeilToInt(c.readyAt - Time.time)} s"));
            return 0;
        }
        int got = 0; var ws = inst.gun.weapons;
        for (int i = 0; i < ws.Length && i < inst.fullReserve.Length; i++)
        {
            var w = ws[i]; if (w.melee || !HeroRoster.Carries(i)) continue;
            got += Mathf.Max(0, w.magSize - w.mag) + Mathf.Max(0, inst.fullReserve[i] - w.reserve);
            w.mag = w.magSize; w.reserve = Mathf.Max(w.reserve, inst.fullReserve[i]);
        }
        if (inst.gear) inst.gear.Resupply();
        c.readyAt = Time.time + Cooldown; Uses++;
        CombatAudio.Reload("magin"); CombatAudio.Reload("boltback");
        inst.Toast(got > 0 ? Loc.T($"تم التزوّد: +{got} طلقة · الأسلحة ملقّمة · القنابل كاملة", $"RESUPPLIED: +{got} ROUNDS · WEAPONS LOADED · GRENADES FULL")
                           : Loc.T("ذخيرتك كاملة — أُعيد تلقيم الأسلحة والقنابل", "AMMUNITION ALREADY FULL — WEAPONS AND GRENADES TOPPED UP"));
        return got;
    }

    void Toast(string s) { toast = s; toastUntil = Time.time + 3f; }

    void OnGUI()
    {
        if (!player || !placed || GameStart.MenuOpen || DiverIntro.Running) return;
        float w = Screen.width, h = Screen.height;
        UiKit.Ensure(h);
        var cam = Camera.main; var pp = player.transform.position;
        // where the crates are: a small marker over each one within sight range
        if (cam)
            foreach (var c in Crates)
            {
                if (!c.t) continue;
                float d = Vector3.Distance(c.t.position, pp);
                if (d > ShowWithin || d < Reach) continue;
                var sp3 = cam.WorldToScreenPoint(c.t.position + Vector3.up * 1.35f);
                if (sp3.z < 0.5f) continue;
                float x = sp3.x, y = h - sp3.y, s = h * 0.011f, a = Mathf.Lerp(0.95f, 0.45f, d / ShowWithin);
                var prev = GUI.matrix; GUIUtility.RotateAroundPivot(45f, new Vector2(x, y));
                GUI.color = new Color(0, 0, 0, 0.6f * a); GUI.DrawTexture(new Rect(x - s - 1.5f, y - s - 1.5f, s * 2 + 3, s * 2 + 3), Texture2D.whiteTexture);
                GUI.color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, a); GUI.DrawTexture(new Rect(x - s, y - s, s * 2, s * 2), Texture2D.whiteTexture);
                GUI.matrix = prev;
                UiKit.LabelShadow(new Rect(x - w * 0.08f, y + s * 1.6f, w * 0.16f, h * 0.03f), UiKit.ShapeIfArabic(Loc.T($"ذخيرة · {d:F0} م", $"AMMO · {d:F0} m")), UiKit.StHudCenter, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, a));
            }
        var near = Nearest(pp, Reach);
        if (near != null)
        {
            bool ready = Time.time >= near.readyAt;
            string msg = ready ? Loc.T("[G]  تزوّد بالذخيرة وأعد تلقيم أسلحتك", "[G]  RESUPPLY AMMUNITION AND RELOAD")
                               : Loc.T($"الصندوق يُجهَّز — {Mathf.CeilToInt(near.readyAt - Time.time)} ث", $"CRATE RESTOCKING — {Mathf.CeilToInt(near.readyAt - Time.time)} s");
            var pr = new Rect(w * 0.3f, h * 0.61f, w * 0.4f, h * 0.052f);
            UiKit.DrawGlassPanel(pr, UiKit.ObsidianDeep, ready ? UiKit.GoldSoft : UiKit.BorderDim);
            UiKit.LabelShadow(pr, UiKit.ShapeIfArabic(msg), UiKit.StHudCenter, ready ? UiKit.TextMain : UiKit.TextMuted);
        }
        if (Time.time < toastUntil)
            UiKit.LabelShadow(new Rect(w * 0.2f, h * 0.68f, w * 0.6f, h * 0.045f), UiKit.ShapeIfArabic(toast), UiKit.StHudCenter, UiKit.Gold);
    }
}
