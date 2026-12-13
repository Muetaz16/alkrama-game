using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

// Side tasks in the town, so that going deeper in is more than killing and moving on:
//
//   CAPTIVES   Men of ours taken in the first days of the fight, kneeling blindfolded with their hands on their heads at
//              the back of an open shop, two or three of their guards in the room with them. Clear the room - with care:
//              a round into a captive kills him - stand over them and press E (gamepad X) to cut them loose; they get up
//              and go out the way you came, back to the boat.
//   STORES     The ammunition the fighters in that part of the town live on: crates of rounds, rockets standing in their
//              boxes, fuel cans - in a lane or a yard, with men to keep it. Set a charge on it (hold E for two seconds,
//              then get clear: it goes eight seconds later) or put a rocket or a grenade into it. Each store blown means
//              their RPG teams fire slower from then on (EnemyThreats) and one call for help fewer.
//
// They are placed when the streets have been laid out (StreetGarrison), deep in the town and well apart; their guards
// are posts of the street garrison (AddGroup), so they come and go with the rest. Each open task is a square on the
// radar (green: captives, orange: a store) and the line under the objective counts them.
public class SideTasks : MonoBehaviour
{
    public static SideTasks Instance { get; private set; }
    public static readonly List<(Vector3 at, Color col)> Marks = new();
    public static int Freed, Killed, CachesBlown, Hostages, Caches;
    public static string Summary = "";
    // for the probes: where they are, and a hand on the E key
    public static readonly List<Vector3> RoomSpots = new(), RoomDoors = new(), StoreSpots = new();
    public static bool ProbePress, ProbeHold;

    class Captives { public Vector3 room, door; public List<Hostage> men = new(); public bool done; }
    class Store { public Vector3 at; public Damageable hp; public Transform root; public bool done, armed; public float armT, blowAt; }
    readonly List<Captives> rooms = new(); readonly List<Store> stores = new();

    EnemySpawner sp; PlayerController pc; PlayerHealth ph; bool built, off, told; float holdE; string prompt = "";
    static readonly Color Green = new(0.35f, 1f, 0.45f, 0.95f), Orange = new(1f, 0.6f, 0.15f, 0.95f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Marks.Clear(); Freed = Killed = CachesBlown = Hostages = Caches = 0; Summary = ""; RoomSpots.Clear(); RoomDoors.Clear(); StoreSpots.Clear(); ProbePress = ProbeHold = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var s = FindFirstObjectByType<EnemySpawner>();
        if (s && !s.GetComponent<SideTasks>()) s.gameObject.AddComponent<SideTasks>();
    }

    void Awake()
    {
        Instance = this; sp = GetComponent<EnemySpawner>(); Marks.Clear();
        string cl = System.Environment.CommandLine;
        off = cl.Contains("-autotest") || cl.Contains("-fullplaytest") || cl.Contains("-squadprobe") || cl.Contains("-menushot");
    }

    void Update()
    {
        if (off || !sp || !Difficulty.Chosen || GameStart.MenuOpen) return;
        if (!pc) { pc = FindFirstObjectByType<PlayerController>(); if (!pc) return; ph = pc.GetComponent<PlayerHealth>(); }
        if (!built) { if (!StreetGarrison.Built || !sp.enemyPrefab) return; built = true; Build(); }
        // the side tasks told over the radio once the real fight is on (not while he is creeping up the beach)
        if (!told && (rooms.Count > 0 || stores.Count > 0) && (MissionDirector.HeavyBattle || HeroRoster.Mode != HeroRoster.MissionMode.VerticalSlice))
        {
            told = true;
            TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                Loc.T($"مهام فرعية: {Hostages} من رجالنا أسرى في {rooms.Count} محل — حرّرهم [E]، و{stores.Count} مخزن ذخيرة — فجّره [E مطولاً]. العلامات الخضراء والبرتقالية على الرادار.",
                      $"Side tasks: {Hostages} of our men held in {rooms.Count} shops - free them [E]; {stores.Count} ammunition stores - blow them [hold E]. Green and orange marks on the radar."));
            Debug.Log("[tasks] told over the radio");
        }
        Tend();
    }

    // ---------- where they are ----------
    void Build()
    {
        var start = pc.transform.position; var taken = new List<Vector3>();
        bool Apart(Vector3 p) => taken.All(t => Flat(t, p) > 70f);

        // the captives: in open shops, the deeper ones first, two of them (three on the hardest levels)
        int wantRooms = Mathf.Clamp(2 + ((int)Difficulty.Current >= 2 ? 1 : 0), 1, 3);
        foreach (var sf in ShopFront.All.Where(s => s && s.mode != ShopFront.Mode.Mined && Flat(s.transform.position, start) > 90f)
                                        .OrderBy(s => -Flat(s.transform.position, start) * 0.6f + Random.value * 80f))
        {
            if (rooms.Count >= wantRooms) break;
            var door = sf.transform.position; if (!Apart(door)) continue;
            var inward = sf.inside - door; inward.y = 0; if (inward.sqrMagnitude < 0.01f) inward = -sf.transform.forward;
            inward.Normalize(); var side = Vector3.Cross(Vector3.up, inward);
            float deep = Mathf.Clamp(sf.depth * 0.6f, 1.6f, 4f);
            var back = Floor(door + inward * deep); if (!back.HasValue) continue;
            var c = new Captives { room = back.Value, door = door };
            int n = Random.value < 0.5f ? 2 : 3;
            for (int i = 0; i < n; i++)
            {
                var at = Floor(back.Value + side * ((i - (n - 1) * 0.5f) * 0.85f));
                if (!at.HasValue) continue;
                var h = MakeHostage(at.Value, -inward); if (h) c.men.Add(h);
            }
            if (c.men.Count == 0) continue;
            sf.Reserve(); rooms.Add(c); taken.Add(door); Hostages += c.men.Count; RoomSpots.Add(c.room); RoomDoors.Add(door);
            // their guards: one inside by the door watching it, one or two more in the street in front
            var guards = new List<(Vector3, Vector3, int)> { (Floor(sf.inside + side * Mathf.Min(sf.width * 0.3f, 1.2f)) ?? sf.inside, -inward, 2) };
            for (int g = 0; g < 1 + ((int)Difficulty.Current >= 1 ? 1 : 0); g++)
                if (NavMesh.SamplePosition(door - inward * (4f + g * 3f) + side * (g == 0 ? 2.5f : -2.5f), out var nh, 3f, NavMesh.AllAreas)) guards.Add((nh.position, -inward, 0));
            StreetGarrison.AddGroup(Loc.T("حرس الأسرى", "the captives' guards"), guards);
        }

        // the stores: in lanes and yards (the posts of the lanes), deep in, two of them
        var spots = StreetGarrison.Streets.Where(s => s.alley).SelectMany(s => s.posts.Where((q, i) => s.role[i] == 0)).ToList();
        spots.AddRange(StreetGarrison.Streets.Where(s => !s.alley).SelectMany(s => s.posts.Where((q, i) => s.role[i] == 0)));
        foreach (var q in spots.Where(q => Flat(q, start) > 110f).OrderBy(q => (StreetGarrison.Streets.Any(s => s.alley && s.posts.Contains(q)) ? 0f : 60f) + Random.value * 90f))
        {
            if (stores.Count >= 2) break;
            if (!Apart(q)) continue;
            // a clear patch beside the post, against a wall if there is one
            Vector3? at = null;
            for (int k = 0; k < 10 && !at.HasValue; k++)
            {
                var d = Quaternion.Euler(0, k * 36f, 0) * Vector3.forward;
                if (!NavMesh.SamplePosition(q + d * 3.5f, out var nh, 2f, NavMesh.AllAreas)) continue;
                if (Physics.CheckBox(nh.position + Vector3.up * 0.8f, new Vector3(1.1f, 0.7f, 0.8f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                at = nh.position;
            }
            if (!at.HasValue) continue;
            var st = MakeStore(at.Value); stores.Add(st); taken.Add(at.Value); Caches++; StoreSpots.Add(at.Value);
            var guards = new List<(Vector3, Vector3, int)>();
            for (int g = 0; g < 2; g++)
            {
                var d = Quaternion.Euler(0, g * 160f + Random.value * 40f, 0) * Vector3.forward;
                if (NavMesh.SamplePosition(at.Value + d * 5f, out var nh, 3f, NavMesh.AllAreas)) guards.Add((nh.position, d, 0));
            }
            StreetGarrison.AddGroup(Loc.T("حرس مخزن الذخيرة", "the store's guards"), guards);
        }
        Summary = $"{rooms.Count} rooms of captives ({Hostages} men) at {string.Join(", ", rooms.Select(r => $"{Flat(r.room, start):F0} m"))}; {stores.Count} ammunition stores at {string.Join(", ", stores.Select(s => $"{Flat(s.at, start):F0} m"))}";
        Debug.Log("[tasks] " + Summary);
    }

    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    static Vector3? Floor(Vector3 p) =>
        Physics.Raycast(p + Vector3.up * 1.4f, Vector3.down, out var h, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.point : (Vector3?)null;

    Hostage MakeHostage(Vector3 at, Vector3 face)
    {
        var go = Instantiate(sp.enemyPrefab, at + Vector3.up * 0.02f, Quaternion.LookRotation(face));
        go.name = "Captive";
        var ai = go.GetComponent<EnemyAI>(); if (ai) DestroyImmediate(ai);
        var cc = go.GetComponent<CharacterController>(); if (cc) DestroyImmediate(cc);
        var ag = go.GetComponent<NavMeshAgent>(); if (ag) DestroyImmediate(ag);
        foreach (var t in go.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Rifle").ToList()) Destroy(t.gameObject);
        var h = go.AddComponent<Hostage>(); h.Init(this);
        return h;
    }

    Store MakeStore(Vector3 at)
    {
        var root = new GameObject("Ammunition store").transform; root.position = at;
        root.rotation = Quaternion.Euler(0, Random.value * 360f, 0);
        var wood = Rp.Lit("Crate wood", new Color(0.42f, 0.32f, 0.2f), 0f, 0.2f);
        var olive = Rp.Lit("Ammo box olive", new Color(0.2f, 0.24f, 0.14f), 0.2f, 0.3f);
        var red = Rp.Lit("Fuel can", new Color(0.5f, 0.1f, 0.07f), 0.3f, 0.45f);
        var tarp = Rp.Lit("Tarpaulin", new Color(0.2f, 0.22f, 0.18f), 0f, 0.1f);
        // long crates in two layers, ammunition tins on top, rockets standing in an open crate, fuel cans at the end
        for (int i = 0; i < 3; i++) Shapes.Prim(PrimitiveType.Cube, "crate", root, wood, new Vector3(-0.55f + i * 0.55f, 0.16f, 0), new Vector3(0.5f, 0.32f, 1.1f));
        for (int i = 0; i < 2; i++) Shapes.Prim(PrimitiveType.Cube, "crate", root, wood, new Vector3(-0.28f + i * 0.55f, 0.48f, 0.05f), new Vector3(0.5f, 0.32f, 1.05f), new Vector3(0, 4f - i * 7f, 0));
        for (int i = 0; i < 4; i++) Shapes.Prim(PrimitiveType.Cube, "ammo tin", root, olive, new Vector3(-0.4f + i * 0.27f, 0.76f, -0.25f + (i % 2) * 0.45f), new Vector3(0.24f, 0.19f, 0.15f));
        Shapes.Prim(PrimitiveType.Cube, "rocket crate", root, wood, new Vector3(1.05f, 0.2f, -0.1f), new Vector3(0.45f, 0.4f, 0.7f));
        for (int i = 0; i < 4; i++)
        {
            var r = RpgModel.Round(root, false); r.localPosition = new Vector3(0.95f + (i % 2) * 0.2f, 0.28f, -0.3f + (i / 2) * 0.3f); r.localRotation = Quaternion.Euler(-90f, 0, 0);
        }
        for (int i = 0; i < 2; i++) Shapes.Prim(PrimitiveType.Cube, "fuel can", root, red, new Vector3(-1.1f, 0.22f, -0.25f + i * 0.4f), new Vector3(0.17f, 0.44f, 0.33f));
        Shapes.Prim(PrimitiveType.Cube, "tarpaulin", root, tarp, new Vector3(-0.3f, 0.66f, 0.42f), new Vector3(1.3f, 0.03f, 0.5f), new Vector3(-25f, 0, 0));
        var col = root.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.45f, 0); col.size = new Vector3(2.5f, 0.9f, 1.2f);
        var st = new Store { at = at, root = root };
        var hp = root.gameObject.AddComponent<Damageable>(); hp.health = 260f; hp.fallsOver = false; st.hp = hp;
        hp.onHit = d => { if (d.health <= 0 && !st.done) Blow(st, "hit"); };
        return st;
    }

    // ---------- while you play ----------
    void Tend()
    {
        Marks.Clear(); prompt = "";
        var me = pc.transform.position; bool dead = ph && ph.Dead;
        var k = Keyboard.current; var g = Gamepad.current;
        bool use = (k != null && k.eKey.isPressed) || (g != null && g.buttonWest.isPressed) || ProbeHold;
        bool usePressed = (k != null && k.eKey.wasPressedThisFrame) || (g != null && g.buttonWest.wasPressedThisFrame) || ProbePress;
        ProbePress = false;

        foreach (var c in rooms)
        {
            if (c.done) continue;
            c.men.RemoveAll(h => !h);
            if (c.men.All(h => h.Dead)) { c.done = true; continue; }
            Marks.Add((c.room, Green));
            if (dead || Flat(me, c.room) > 2.6f || Mathf.Abs(me.y - c.room.y) > 1.5f) continue;
            bool guarded = EnemyAI.All.Any(e => e && !e.IsDead && Vector3.Distance(e.transform.position, c.room) < 7f);
            if (guarded) { prompt = Loc.T("الحرس ما زالوا هنا — نظّف الغرفة أولًا", "Guards still here - clear the room first"); continue; }
            prompt = Loc.T("[E] فكّ قيود الأسرى", "[E] Cut the captives loose");
            if (usePressed)
            {
                int n = 0; foreach (var h in c.men) if (!h.Dead) { h.Free(c.door); n++; }
                Freed += n; c.done = true;
                if (ph) ph.Heal(25f);
                TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
                    Loc.T($"أحسنت! {n} من رجالنا أحرار — الزورق سيأخذهم. وحدة الإخلاء في الطريق إليهم.", $"Well done! {n} of our men are free - the boat will take them out."));
                Debug.Log($"[tasks] {n} captives freed at {Time.time:F0} s");
            }
        }

        bool atStore = false;
        foreach (var s in stores)
        {
            if (s.done) continue;
            Marks.Add((s.at, Orange));
            if (s.armed) { if (Time.time >= s.blowAt) Blow(s, "charge"); continue; }
            if (dead || Vector3.Distance(me, s.at) > 2.8f) continue;
            atStore = true;
            if (use)
            {
                holdE += Time.deltaTime;
                prompt = Loc.T($"زرع العبوة... {Mathf.Clamp01(holdE / 2f) * 100f:F0}%", $"Setting the charge... {Mathf.Clamp01(holdE / 2f) * 100f:F0}%");
                if (holdE >= 2f)
                {
                    holdE = 0; s.armed = true; s.blowAt = Time.time + 8f;
                    TacticalHud.PostRadio(Loc.T("أنت", "YOU"), Loc.T("العبوة مزروعة — ثماني ثوانٍ! ابتعد!", "Charge set - eight seconds! Get clear!"));
                    StartCoroutine(Beeps(s));
                }
            }
            else { holdE = 0; prompt = Loc.T("[E مطوّلًا] زرع عبوة في مخزن الذخيرة", "[Hold E] Set a charge on the store"); }
        }
        if (!atStore) holdE = 0;
    }

    IEnumerator Beeps(Store s)
    {
        var led = Shapes.Prim(PrimitiveType.Cube, "charge", s.root, Rp.Lit("Charge", new Color(0.12f, 0.12f, 0.1f), 0f, 0.3f), new Vector3(0, 0.95f, 0), new Vector3(0.2f, 0.06f, 0.12f));
        var lr = led.GetComponent<MeshRenderer>(); var m = lr.material; m.EnableKeyword("_EMISSION");
        while (s != null && s.root && !s.done && Time.time < s.blowAt)
        {
            float left = s.blowAt - Time.time;
            m.SetColor("_EmissionColor", new Color(4f, 0.2f, 0.1f)); CombatAudio.Reload("magin");
            yield return new WaitForSeconds(0.08f);
            m.SetColor("_EmissionColor", Color.black);
            yield return new WaitForSeconds(Mathf.Lerp(0.15f, 0.9f, left / 8f));
        }
    }

    void Blow(Store s, string how)
    {
        if (s.done) return;
        s.done = true; CachesBlown++;
        var p = s.at + Vector3.up * 0.5f;
        EnemyThreats.Blast(p, 13f, 140f, 12f, null, BlastKind.CarBomb);    // crates and fuel: the two-stage charge
        StartCoroutine(Cookoff(p));
        if (s.root) Destroy(s.root.gameObject, 0.05f);
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
            Loc.T("مخزن ذخيرتهم في السماء! صواريخهم ستقلّ من الآن.", "Their ammunition store is gone! Fewer rockets from them now."));
        Debug.Log($"[tasks] ammunition store blown ({how}) at {Time.time:F0} s");
    }

    // what was in it going off for a few seconds after
    IEnumerator Cookoff(Vector3 p)
    {
        for (int i = 0; i < 5; i++)
        {
            yield return new WaitForSeconds(Random.Range(0.35f, 0.9f));
            var q = p + new Vector3(Random.Range(-2f, 2f), Random.Range(0f, 1.5f), Random.Range(-2f, 2f));
            CombatFx.Explosion(q); EnemyThreats.Boom(q, 4f);
        }
    }

    void OnGUI()
    {
        if (off || !built || DiverIntro.AnyCine || GameStart.MenuOpen || (rooms.Count == 0 && stores.Count == 0)) return;
        float w = Screen.width, h = Screen.height;
        float size = Mathf.Clamp(h * 0.24f, 154f, 232f);
        var r = new Rect(26f, 16f + size + 24f + h * 0.03f + 2f, Mathf.Max(size * 1.9f, 300f), h * 0.028f);
        int roomsOpen = rooms.Count(c => !c.done), storesOpen = stores.Count(s => !s.done);
        string line = Loc.T($"مهام جانبية: الأسرى {Freed}/{Hostages} محرّرون · مخازن الذخيرة {CachesBlown}/{Caches}", $"Side tasks: captives freed {Freed}/{Hostages} · stores blown {CachesBlown}/{Caches}");
        var st = new GUIStyle(UiKit.StHudSmall) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip, fontSize = Mathf.RoundToInt(UiKit.StHudSmall.fontSize * 0.9f) };
        UiKit.Fill(new Rect(r.x - 8f, r.y + 1f, Mathf.Min(r.width, st.CalcSize(new GUIContent(UiKit.ShapeIfArabic(line))).x + 14f), r.height - 2f), new Color(0f, 0f, 0f, 0.24f), 3f);      // (the same faint band as the objective line)
        UiKit.LabelShadow(r, UiKit.ShapeIfArabic(line), st, new Color(0.75f, 1f, 0.8f, roomsOpen + storesOpen > 0 ? 0.85f : 0.5f));
        if (!string.IsNullOrEmpty(prompt))
        {
            var ps = new GUIStyle(UiKit.StHudSmall) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(UiKit.StHudSmall.fontSize * 1.15f) };
            var pr = new Rect(w * 0.5f - 300f, h * 0.62f, 600f, 36f);
            UiKit.Fill(pr, new Color(0f, 0f, 0f, 0.45f), 1f);
            UiKit.LabelShadow(pr, UiKit.ShapeIfArabic(prompt), ps, Color.white);
        }
    }
}

// A captive: kneeling, blindfolded, his hands on his head. A round or a blast kills him. Freed, he gets up and walks
// out of the door and away.
public class Hostage : MonoBehaviour
{
    SideTasks owner; Animator anim; Transform head, armL, foreL, handL, armR, foreR, handR, blind; Damageable hp;
    public bool Dead { get; private set; }
    bool free; Vector3 outTo; float freeAt;
    static readonly int VelX = Animator.StringToHash("VelX"), VelZ = Animator.StringToHash("VelZ"), CrouchP = Animator.StringToHash("Crouch"), RaiseP = Animator.StringToHash("Raise");

    public void Init(SideTasks o)
    {
        owner = o; anim = GetComponentInChildren<Animator>();
        if (anim)
        {
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.SetBool(CrouchP, true); anim.SetFloat(RaiseP, 0f); anim.SetFloat(VelX, 0); anim.SetFloat(VelZ, 0);
            head = anim.GetBoneTransform(HumanBodyBones.Head);
            armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); foreL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            armR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); foreR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        }
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = true;
        var cap = gameObject.AddComponent<CapsuleCollider>(); cap.center = new Vector3(0, 0.62f, 0); cap.height = 1.25f; cap.radius = 0.3f;
        hp = gameObject.AddComponent<Damageable>(); hp.health = 1f; hp.fallsOver = false; hp.onHit = _ => Die();
        if (head)
        {
            // the blindfold: a strip of dirty cloth round his eyes
            blind = new GameObject("blindfold").transform; blind.SetParent(head, false);
            blind.localScale = Vector3.one / Mathf.Max(0.01f, head.lossyScale.x);
            Shapes.Prim(PrimitiveType.Cylinder, "cloth", blind, Rp.Lit("Blindfold", new Color(0.72f, 0.68f, 0.6f), 0f, 0.05f), Vector3.zero, new Vector3(0.21f, 0.025f, 0.23f));
        }
    }

    void Die()
    {
        if (Dead || free) return;
        Dead = true; SideTasks.Killed++;
        if (anim) anim.CrossFade("death crouching headshot front", 0.1f);
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"), Loc.T("أصبتَ أسيرًا من رجالنا! انتبه لنيرانك!", "You hit one of our captives! Watch your fire!"));
        Debug.Log($"[tasks] a captive was killed at {Time.time:F0} s");
    }

    public void Free(Vector3 door)
    {
        if (Dead) return;
        free = true; freeAt = Time.time; outTo = door;
        if (blind) Destroy(blind.gameObject);
        if (anim) anim.SetBool(CrouchP, false);
    }

    void Update()
    {
        if (Dead || !free) return;
        float t = Time.time - freeAt;
        if (t < 1.2f) return;                                         // he gets up first
        var to = outTo - transform.position; to.y = 0;
        if (t > 9f) { gameObject.SetActive(false); return; }
        var dir = to.sqrMagnitude > 0.3f ? to.normalized : transform.forward;
        if (to.sqrMagnitude < 0.3f) outTo = transform.position + transform.forward * 20f;   // out of the door: on down the street
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 360f * Time.deltaTime);
        transform.position += transform.forward * 2.2f * Time.deltaTime;
        if (Physics.Raycast(transform.position + Vector3.up * 1f, Vector3.down, out var g, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !g.collider.transform.IsChildOf(transform))
            transform.position = new Vector3(transform.position.x, g.point.y, transform.position.z);
        if (anim) anim.SetFloat(VelZ, 1f);
    }

    void LateUpdate()
    {
        if (Dead || free || !head || !armL || !foreL || !handL || !armR || !foreR || !handR) return;
        // hands laced on top of his head, elbows out
        var up = Vector3.up; var right = transform.right; var fwd = transform.forward;
        var top = head.position + up * 0.13f - fwd * 0.02f;
        TwoBone(armL, foreL, handL, top - right * 0.05f, -right * 0.9f + up * 0.3f);
        TwoBone(armR, foreR, handR, top + right * 0.05f, right * 0.9f + up * 0.3f);
    }

    static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
        Vector3 pa = a.position, pb = b.position;
        float l1 = (pb - pa).magnitude, l2 = (c.position - pb).magnitude;
        var toT = target - pa;
        float dist = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f);
        var dir = toT.normalized;
        float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist), -1, 1);
        var perp = pole - dir * Vector3.Dot(pole, dir); if (perp.sqrMagnitude < 1e-6f) perp = Vector3.down; perp.Normalize();
        var elbow = pa + dir * (l1 * cosA) + perp * (l1 * Mathf.Sqrt(1 - cosA * cosA));
        var hand = pa + dir * dist;
        a.rotation = Quaternion.FromToRotation(pb - pa, elbow - pa) * a.rotation;
        b.rotation = Quaternion.FromToRotation(c.position - b.position, hand - elbow) * b.rotation;
    }
}
