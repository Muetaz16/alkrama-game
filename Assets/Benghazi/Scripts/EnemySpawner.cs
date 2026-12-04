using System.Collections.Generic;
using UnityEngine;

// The director of the battle. Nobody is in the district when the game starts: the harbour is quiet, and the
// enemy turns up as you advance, in numbers that depend on the difficulty (Difficulty.P) and on where you are.
//
// Where you are is worked out a few times a second from the map round you (a dozen rays):
//   OPEN GROUND        the seafront, squares, wide roads: no walls close on both sides of you
//   STREETS            walls within about 24 m of each other with you between them: streets and alleys
//   INSIDE A BUILDING  a roof over you and walls all round, near one of the real doors (BuildingDoor) -
//                      or you are standing at one of those doors and it is open: you are storming it
// The district is cut into areas as you go: a stretch of open ground (80 m round where you came into it), a
// stretch of streets (55 m), a building. Each area has a budget of men, by difficulty, by kind and by how deep
// into the district it is. When the budget is spent and those men are dead the area is CLEARED: it stays quiet
// (the odd straggler apart) until you move on; come back to it later and it is still cleared.
//
// What the enemy does follows the story of an assault:
//   quiet start   nothing until you are 25-40 m from where you landed, or 16-30 s after your first steps
//   open ground   they try to kill you out in the open: riflemen behind cover 55-110 m ahead who stay there
//                 and fire (EnemyAI.HoldAndFire), men on roof edges and balconies firing down the open ground;
//                 few at first, more as you come on; only some of them leave their cover to come for you -
//                 until you are within 40 m of a man, or have left that ground: then they all come
//   streets       envelopment: one from your left, one from your right (cover points and doorways to either
//                 side and a little ahead - they come straight at you from there), one in front who pins you
//                 or swings round (EnemyAI.Flank), one overlooking you from a roof or balcony, and round again
//   a building    defenders holding rooms of that building, men coming out of the doors and windows of the
//                 buildings next to it (EnemyDoorway), and men outside closing on the way out
// Nobody appears out of thin air. A man comes into the fight in one of three ways, always at a place you
// cannot see from where you stand:
//   cover      crouched behind a parked car, round the corner of a building, or behind rubble / a barrier /
//              sandbags - on the side away from you, so the thing stands between you and him
//   elevated   on a roof edge or a balcony over the street; he stays up there and fires down
//   doorway    out of a real door of a building, or over the sill of a ground-floor window (EnemyDoorway)
// The cover and roof places are worked out from the map when the scene is generated (GameplaySetup calls
// EnemySpawnScan) and stored in "points"; doorways register themselves while the game runs.
// No order given here sends a man away from you: they hold, they come at you, or they come round you.
public class EnemySpawner : MonoBehaviour
{
    public enum Kind { CoverCar, CoverCorner, CoverBarrier, Elevated, Doorway }
    [System.Serializable] public struct Point { public Vector3 pos, facing; public Kind kind; }      // facing: towards his cover / out over the street
    public enum Ground { Open, Street, Inside }

    public GameObject enemyPrefab;
    public Vector3[] spots = new Vector3[0];        // open street spots from the map: what the scan starts from (and the automated test uses)
    public Point[] points = new Point[0];
    public int maxAlive = 7;                        // from the difficulty when the battle begins (whatever the scene has saved)
    public float interval = 5f, minDist = 35f, maxDist = 130f;      // interval: from the difficulty; the distances are ForceSpawn's
    public bool hunt = true;                        // the men it makes come looking for you (off: they wait until they see or hear you)
    public bool endless = true;                     // wave after wave: an area is never "cleared" (off in the automated tests, which count on quiet)
    public int Wave { get; private set; } = 1;
    public bool storyControlled;                    // true while MissionDirector drives Story Mode phases (prevents uncontrolled double-spawns)
    public int Spawned { get; private set; }
    public int SpawnedCover { get; private set; }
    public int SpawnedElevated { get; private set; }
    public int SpawnedDoor { get; private set; }
    public int Recycled { get; private set; }

    // the state of the battle, for the HUD and the automated test
    public static readonly List<string> Transitions = new();       // every "[director]" line so far, with its time
    public Ground Where => ground;
    public bool Quiet => quiet;                     // the quiet start is not over yet
    public int AreaNumber => cur != null ? cur.id : 0;
    public int AreasCleared { get; private set; }
    public string GroundName => ground == Ground.Open ? "OPEN GROUND" : ground == Ground.Street ? "STREETS" : "INSIDE A BUILDING";
    public string StateLabel => GroundName + " · " + (quiet || cur == null || !begun ? "quiet" : cur.cleared ? "cleared" : cur.contact ? "contact" : "quiet");

    class Area
    {
        public int id; public Ground kind; public Vector3 anchor; public float radius; public BuildingDoor door;
        public int budget, sent, down; public float reach, lullUntil, contactAt, nextStraggler; public bool contact, cleared;
    }
    class Man { public EnemyAI e; public Area area; public bool counted, fell; }
    enum Dir { Any, Ahead, Left, Right, Front }

    Transform player; PlayerHealth ph; float next, nextSense;
    Vector3 eye, camPos, camFwd;
    readonly List<int> cover = new(), roofs = new(), cand = new();
    readonly List<EnemyDoorway> doorCand = new();
    readonly List<Man> made = new();
    readonly List<Area> areas = new();
    Area cur; Difficulty.Profile prof;
    bool begun, quiet = true, moved, wasDead, flip;
    Ground ground = Ground.Open, groundCand = Ground.Open;
    float candSince, movedAt, lastMove = -99; Vector3 startPos, lastPos, travel, fwd = Vector3.forward, right = Vector3.right;
    BuildingDoor nearDoor;
    static readonly RaycastHit[] buf = new RaycastHit[32];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() => Transitions.Clear();

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerController>(); if (pc) { player = pc.transform; ph = pc.GetComponent<PlayerHealth>(); }
        // the automated play-test measures walking, shooting and cars before it calls for a fight: no hunting parties meanwhile
        if (System.Environment.CommandLine.Contains("-autotest")) { hunt = false; endless = false; }
        if (System.Environment.CommandLine.Contains("-fullplaytest") || System.Environment.CommandLine.Contains("-squadprobe")) endless = false;
        if (!GetComponent<EnemyThreats>()) gameObject.AddComponent<EnemyThreats>();        // machine gunners, snipers, RPG men, car bombs, mines
        if (points == null || points.Length == 0)
        {
            // a scene saved before the spawn points existed: work them out now (a moment's work, once)
            points = EnemySpawnScan.Build(spots, out var summary);
            Debug.Log("[spawner] no stored spawn points, scanned at start: " + summary);
        }
        for (int i = 0; i < points.Length; i++) (points[i].kind == Kind.Elevated ? roofs : cover).Add(i);
        if (player) startPos = lastPos = player.position;
        // nobody is made here: the battle begins when the difficulty has been chosen, and the first man comes
        // only when you have moved off the start
    }

    // the difficulty is known: take the numbers from it
    void Begin()
    {
        begun = true; prof = Difficulty.P;
        maxAlive = prof.maxAlive; interval = prof.interval;
        if (player) startPos = lastPos = player.position;
        quiet = true; moved = false; next = Time.time + 1f;
        Note($"battle begins at {Difficulty.Name}: nobody in the district, quiet until {prof.contactDist:F0} m from the start or {prof.contactTime:F0} s after the first steps");
    }

    void Note(string msg)
    {
        Debug.Log("[director] " + msg);
        Transitions.Add($"{Time.time:F0} s  {msg}");
    }

    void Update()
    {
        if (!player || !enemyPrefab) return;
        if (!begun) { if (!Difficulty.Chosen) return; Begin(); }
        float now = Time.time;
        if (now >= nextSense) { nextSense = now + 0.25f; Sense(now); }
        if (storyControlled) return;                                // Story Mode phases call SpawnTacticalWave explicitly
        if (now < next) return;
        next = now + 1f;                                            // unless a man is sent: then the next comes after the interval
        Sweep();
        if (ph && ph.Dead) return;
        Recycle();
        if (quiet || cur == null || now < cur.lullUntil) return;
        int alive = EnemyAI.All.Count;
        // The attack does not stop: when a wave is spent and its men are down there is a short lull, and the next
        // wave comes - a little stronger each time, in every street you fight in.
        if (endless && !cur.cleared && cur.sent >= cur.budget && AliveOf(cur) == 0)
        {
            Wave++; cur.sent = 0; cur.contact = false;
            cur.budget = Mathf.Min(cur.budget + 2, Mathf.RoundToInt(prof.areaBudget * 1.8f) + 2);
            cur.lullUntil = now + Random.Range(5f, 9f);
            Note($"area {cur.id} ({GroundNameOf(cur.kind)}): wave {Wave} is down - the next one, {cur.budget} men, in {cur.lullUntil - now:F0} s");
            var lead = SquadManager.Instance ? SquadManager.Instance.GetLeadSpeaker() : null;
            TacticalHud.PostRadio(lead != null ? lead.DisplayName : Loc.T("فرقة المغاوير", "COMMANDO TEAM"), Loc.T("صدّينا الموجة! استعدوا، موجة هجوم جديدة قادمة!", "Wave beaten back! Stand by, another assault wave coming!"), lead != null ? lead.Profile.voicePitch : 1f);
            return;
        }
        if (!cur.cleared && cur.sent >= cur.budget && AliveOf(cur) == 0)
        {
            cur.cleared = true; AreasCleared++;
            cur.nextStraggler = now + prof.straggler * Random.Range(0.8f, 1.3f);
            Note($"area {cur.id} ({GroundNameOf(cur.kind)}) CLEARED: {cur.down} of its {cur.budget} men down - quiet here now");
        }
        if (cur.cleared)
        {
            // the odd man who was late: one at a time, and not while anyone else is still about
            if (alive == 0 && now >= cur.nextStraggler)
            {
                cur.nextStraggler = now + prof.straggler * Random.Range(0.8f, 1.3f);
                var s = SpawnFor(cur);
                if (s) { made.Add(new Man { e = s, area = cur }); Note($"a straggler in cleared area {cur.id}"); }
            }
            return;
        }
        if (cur.sent >= cur.budget || alive >= Cap(cur, now)) return;
        var e = SpawnFor(cur);
        if (!e) return;                                             // nowhere out of your sight just now: look again in a moment
        made.Add(new Man { e = e, area = cur, counted = true });
        cur.sent++;
        if (!cur.contact)
        {
            cur.contact = true; cur.contactAt = now;
            Note($"contact in area {cur.id} ({GroundNameOf(cur.kind)}): {Intent(cur.kind)}");
        }
        // the first two of an area come close together, then the difficulty's own pace (slower over open ground, quicker indoors)
        next = now + interval * (cur.sent <= 3 ? 0.4f : 1f) * (cur.kind == Ground.Open ? 1.3f : cur.kind == Ground.Inside ? 0.8f : 1f) * Random.Range(0.8f, 1.2f);
    }

    static string GroundNameOf(Ground g) => g == Ground.Open ? "open ground" : g == Ground.Street ? "streets" : "a building";
    static string Intent(Ground g) => g == Ground.Open ? "riflemen behind cover and on the roofs hold and fire down the open ground"
        : g == Ground.Street ? "they come from both sides, pin from the front and fire down from above"
        : "defenders in the rooms, men out of the doors next door, men outside closing on the way out";

    public int CountPoints(Kind k) { int n = 0; foreach (var p in points) if (p.kind == k) n++; return n; }

    public string Describe()
    {
        int car = CountPoints(Kind.CoverCar), cor = CountPoints(Kind.CoverCorner), bar = CountPoints(Kind.CoverBarrier);
        return $"{car + cor + bar} cover ({car} car, {cor} corner, {bar} barrier), {CountPoints(Kind.Elevated)} elevated, {EnemyDoorway.All.Count} doorways; " +
               $"spawned {Spawned}: {SpawnedCover} behind cover, {SpawnedElevated} on roofs, {SpawnedDoor} out of doors; {Recycled} left behind and taken away; " +
               $"director: {Difficulty.Name}, {StateLabel}, area {AreaNumber} of {areas.Count} so far, {AreasCleared} cleared";
    }

    // ---------- where you are ----------
    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    void Sense(float now)
    {
        var p = player.position;
        // back from the dead (PlayerHealth puts you at the start again): the assault begins afresh
        bool dead = ph && ph.Dead;
        if (wasDead && !dead) Restart();
        wasDead = dead;
        if (dead) return;

        // which way you are going: the way you have been walking these last seconds, else the way you look
        var step = p - lastPos; step.y = 0; lastPos = p;
        if (step.sqrMagnitude > 0.03f && step.sqrMagnitude < 25f) { travel = Vector3.Lerp(travel, step.normalized, 0.35f); lastMove = now; }
        var cam = Camera.main; var look = cam ? cam.transform.forward : player.forward; look.y = 0;
        fwd = now - lastMove < 3f && travel.sqrMagnitude > 0.05f ? travel.normalized : look.sqrMagnitude > 1e-3f ? look.normalized : Vector3.forward;
        right = Vector3.Cross(Vector3.up, fwd);

        if (quiet)
        {
            float d = Flat(p, startPos);
            if (!moved && d > 3f) { moved = true; movedAt = now; }
            if (d > prof.contactDist || (moved && now - movedAt > prof.contactTime))
            {
                quiet = false; next = now + Random.Range(1.5f, 4f);
                Note($"the quiet start is over: {d:F0} m from the start, {(moved ? now - movedAt : 0):F0} s after the first steps");
            }
        }

        // the ground has to read the same for a moment before it counts (a doorway, a gap between two houses)
        var g = Classify(p);
        if (g != groundCand) { groundCand = g; candSince = now; }
        if (groundCand != ground && now - candSince >= (groundCand == Ground.Inside ? 0.5f : ground == Ground.Inside ? 1f : 2f)) ground = groundCand;

        bool same = cur != null && cur.kind == ground && Flat(p, cur.anchor) <= cur.radius;
        if (!same) Enter(p, now);
        if (cur != null) cur.reach = Mathf.Max(cur.reach, Flat(p, cur.anchor));
        if (!quiet && !MissionDirector.OpeningHold) StockNearbyBuildings(p);      // the opening on the Corniche is its eight men and the truck, no more
    }

    // open ground, a street, or indoors - from a ray up and eight rays round you
    Ground Classify(Vector3 p)
    {
        const int Mask = Physics.DefaultRaycastLayers; const QueryTriggerInteraction NoTrig = QueryTriggerInteraction.Ignore;
        var head = p + Vector3.up * 1.5f;
        nearDoor = BuildingDoor.Nearest(p, 40f);
        // at an open door of a building: you are storming it
        if (nearDoor && nearDoor.IsOpen && Flat(p, nearDoor.Centre) < 3f && Mathf.Abs(p.y - nearDoor.Centre.y) < 2f) return Ground.Inside;
        bool roof = Physics.Raycast(head, Vector3.up, 4.5f, Mask, NoTrig);
        // under a roof the walls are looked for at head height; in the street above the cars and barriers, where only buildings stand
        var o = roof ? head : p + Vector3.up * 3.2f;
        int close = 0; bool walled = false;
        for (int k = 0; k < 8; k++)
        {
            var dir = Quaternion.Euler(0, k * 45f, 0) * Vector3.forward;
            float d = Physics.Raycast(o, dir, out var h, 40f, Mask, NoTrig) ? h.distance : 40f;
            if (d < 10f) close++;
            if (k < 4) ringD[k] = d;
            else if (ringD[k - 4] + d < 24f) walled = true;         // a wall on this side and one on the other, under 24 m apart
        }
        if (roof && close >= 6 && nearDoor) return Ground.Inside;
        return walled ? Ground.Street : Ground.Open;
    }
    readonly float[] ringD = new float[4];

    /// <summary>A street or an alley (walls on both sides under 24 m apart) at p - without touching the player's own reading.</summary>
    public bool Narrow(Vector3 p)
    {
        var o = p + Vector3.up * 3.2f; var d = new float[8];
        for (int k = 0; k < 8; k++) d[k] = Physics.Raycast(o, Quaternion.Euler(0, k * 45f, 0) * Vector3.forward, out var h, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.distance : 40f;
        for (int k = 0; k < 4; k++) if (d[k] + d[k + 4] < 24f) return true;
        return false;
    }

    // you have come into another area: one you have been in before (it keeps what is left of its budget, and
    // stays cleared if you cleared it), or a new one
    void Enter(Vector3 p, float now)
    {
        Area a = null;
        foreach (var o in areas)
            if (o.kind == ground && Flat(p, o.anchor) <= o.radius * 0.8f && (ground != Ground.Inside || o.door == nearDoor)) { a = o; break; }
        float fromStart = Flat(p, startPos);
        if (a == null)
        {
            a = new Area { id = areas.Count + 1, kind = ground, door = ground == Ground.Inside ? nearDoor : null };
            a.anchor = a.door ? a.door.Centre : p;
            a.radius = ground == Ground.Open ? 80f : ground == Ground.Street ? 55f : 35f;
            // more men in the streets than on open ground or in one building, and more the deeper into the district
            float kind = ground == Ground.Open ? 0.6f : ground == Ground.Street ? 1f : 0.5f;
            a.budget = Mathf.Max(2, Mathf.RoundToInt(prof.areaBudget * kind * Mathf.Lerp(0.8f, 1.3f, Mathf.InverseLerp(0f, 350f, fromStart))));
            a.lullUntil = now + Random.Range(2f, 5f);
            areas.Add(a);
            Note($"area {a.id}: {GroundNameOf(a.kind)}, {fromStart:F0} m from the start - {a.budget} men to clear, at most {Cap(a, now)} to {FullCap(a.kind)} at once");
        }
        else Note($"back in area {a.id} ({GroundNameOf(a.kind)}): {(a.cleared ? "cleared" : $"{a.budget - a.sent} of {a.budget} men still to come")}");
        // the riflemen who were holding the ground you have just left do not sit there for ever: one after
        // another they leave their cover and come after you
        if (cur != null && cur != a)
            foreach (var m in made) if (m.e && !m.e.IsDead && m.area != a && m.e.Holding) m.e.Release(Random.Range(2f, 14f));
        cur = a;
    }

    // how many may be alive at once here
    int FullCap(Ground g) => g == Ground.Open ? Mathf.Max(2, Mathf.RoundToInt(prof.maxAlive * 0.7f)) : g == Ground.Inside ? Mathf.Max(2, Mathf.RoundToInt(prof.maxAlive * 0.75f)) : prof.maxAlive;
    int Cap(Area a, float now)
    {
        int full = FullCap(a.kind);
        if (a.kind != Ground.Open) return full;
        // open ground: few at first, more as you come on (a man for every 20 m you advance, and one every 25 s of the fight)
        int first = Mathf.Max(1, Mathf.RoundToInt(prof.maxAlive * 0.3f));
        return Mathf.Min(full, first + (int)(a.reach / 20f) + (a.contact ? (int)((now - a.contactAt) / 25f) : 0));
    }

    // the men of an area who are still in the fight (one left far behind - up on a distant roof, say - does not hold the area open)
    int AliveOf(Area a)
    {
        int n = 0;
        foreach (var m in made) if (m.area == a && m.counted && m.e && !m.e.IsDead && Flat(m.e.transform.position, player.position) < 120f) n++;
        return n;
    }
    int PostedAlive() { int n = 0; foreach (var m in made) if (m.e && !m.e.IsDead && m.e.Posted) n++; return n; }

    // who has fallen since the last look (the area's count), and who is gone altogether
    void Sweep()
    {
        for (int i = made.Count - 1; i >= 0; i--)
        {
            var m = made[i];
            if (!m.e) { made.RemoveAt(i); continue; }
            if (m.e.IsDead && !m.fell) { m.fell = true; if (m.counted && m.area != null) m.area.down++; }
        }
    }

    // Pre-populate building defenders inside nearby closed doors BEFORE the player breaches them
    readonly HashSet<BuildingDoor> stockedDoors = new();

    void StockNearbyBuildings(Vector3 p)
    {
        if (Mobile >= Mathf.Max(2, prof.maxAlive)) return;
        foreach (var d in BuildingDoor.All)
        {
            if (!d || d.IsOpen || stockedDoors.Contains(d)) continue;
            float dist = Flat(p, d.Centre);
            if (dist > 34f || dist < 4f) continue;
            stockedDoors.Add(d);
            // Realistic urban clearing: ~62% of buildings hold terrorists inside, ~38% are empty/cleared!
            if (Random.value > 0.62f) continue;
            int want = Difficulty.Current >= Difficulty.Level.Expert ? 2 : 1;
            int placed = 0;
            foreach (var dw in EnemyDoorway.All)
            {
                if (placed >= want || Mobile >= prof.maxAlive + 2) break;
                if (!dw || !dw.isActiveAndEnabled) continue;
                if (Flat(dw.transform.position, d.Centre) > 16f) continue;
                if (Crowded(dw.inside, 3f) || InSight(dw.inside, true, 0)) continue;
                var e = Defender(dw);
                if (e) { made.Add(new Man { e = e, area = cur }); Spawned++; SpawnedDoor++; placed++; }
            }
        }
    }

    /// <summary>Spawns a tactical wave strictly from occluded cover (barriers/cars/corners), rooftops/windows, or building interiors.
    /// NEVER spawns in open air or within player's line of sight.</summary>
    public int SpawnTacticalWave(Vector3 sectorCenter, int count, float radius, bool allowRooftops = true, bool preferInteriors = false, int capOverride = -1)
    {
        if (!enemyPrefab || !player) return 0;
        if (!begun) prof = Difficulty.P;
        Eyes();
        int placed = 0;
        int cap = capOverride > 0 ? capOverride : Mathf.Max(3, prof.maxAlive);
        float minPlayerDist = preferInteriors ? 12f : 24f;
        for (int i = 0; i < count; i++)
        {
            if (Mobile >= cap) break;
            EnemyAI e = null; int way = 0;
            float roll = Random.value;
            // Choose tactical entry probability: Cover (concrete barrier / car / corner), Rooftop/Window, or Building Interior
            int primary = preferInteriors ? (roll < 0.55f ? 2 : roll < 0.75f ? 1 : 0)
                        : (allowRooftops && PostedAlive() < prof.maxElevated && roll < 0.30f) ? 1
                        : (roll < 0.52f ? 2 : 0);

            for (int k = 0; k < 3 && !e; k++)
            {
                int slot = (primary + k) % 3;
                if (slot == 2)
                {
                    var d = PickDoor(minPlayerDist, 140f, Dir.Any, true, sectorCenter, 0f, radius * 1.4f);
                    if (d) { way = 2; e = preferInteriors ? Defender(d) : Out(d); }
                }
                else if (slot == 1 && allowRooftops && PostedAlive() < prof.maxElevated)
                {
                    if (PickPoint(roofs, 28f, 145f, Dir.Any, true, out var r, true, sectorCenter, 0f, radius * 1.5f))
                    { way = 1; e = OnRoof(r, true); }
                }
                else
                {
                    if (PickPoint(cover, minPlayerDist, 145f, Dir.Any, false, out var c, true, sectorCenter, 0f, radius * 1.5f))
                    {
                        way = 0;
                        bool holder = Random.value < 0.55f;
                        e = holder ? Hold(c, Random.Range(14f, 34f), prof.longSight) : Wait(c, Random.Range(1.2f, 4.5f), 2);
                    }
                }
            }
            if (!e) continue;
            Spawned++;
            if (way == 2) SpawnedDoor++; else if (way == 1) SpawnedElevated++; else SpawnedCover++;
            made.Add(new Man { e = e, area = cur });
            placed++;
        }
        return placed;
    }

    /// <summary>The first line on the Corniche, before anyone knows the player is there: men standing guard by their
    /// cover (a parked car, a barrier, a corner of a building) and, above the beginner level, a lookout on a roof edge.
    /// They are NOT hunting: they watch the street and the sea, wander a few steps and wait. They stand where the
    /// player can see them from the rocks on the beach ('from') - he has to see them to pick his moment.</summary>
    public int SpawnSentries(Vector3 around, int count, float radius, Vector3 from)
    {
        if (!enemyPrefab || !player) return 0;
        if (!begun) prof = Difficulty.P;
        var picks = new List<Point>();
        foreach (int i in cover)
        {
            var q = points[i];
            // ground to creep over before the first of them; where the Corniche has little cover just round the line,
            // the nearest cover further along it does (up to three times the radius), nearest first
            if (Flat(q.pos, around) > radius * 3f || Flat(q.pos, from) < 42f || Flat(q.pos, from) > 125f) continue;
            if (!UnityEngine.AI.NavMesh.SamplePosition(q.pos, out var nh, 1.2f, UnityEngine.AI.NavMesh.AllAreas) || Mathf.Abs(nh.position.y - q.pos.y) > 0.8f) continue;
            picks.Add(q);
        }
        var order = new Dictionary<Vector3, float>();
        foreach (var q in picks) order[q.pos] = Flat(q.pos, around) + Random.Range(0f, 14f);
        picks.Sort((a, b) => order[a.pos].CompareTo(order[b.pos]));
        int placed = 0, crowded = 0, shut = 0;
        foreach (var q in picks)
        {
            if (placed >= count) break;
            if (Crowded(q.pos, 8f)) { crowded++; continue; }
            if (IsTrappedInsideShell(q.pos)) { shut++; continue; }
            // one in two looks out to sea, the others up and down the Corniche
            var sea = from - q.pos; sea.y = 0; var along = Vector3.Cross(Vector3.up, sea.normalized) * (placed % 2 == 0 ? 1 : -1);
            var look = placed % 3 == 0 ? sea.normalized : along;
            var e = Make(q.pos, Quaternion.Euler(0, Random.Range(-35f, 35f), 0) * look); if (!e) continue;
            made.Add(new Man { e = e, area = cur }); Spawned++; SpawnedCover++; placed++;
        }
        int lookouts = (int)Difficulty.Current >= 1 ? 1 : 0;
        if (lookouts > 0 && PostedAlive() < prof.maxElevated)
        {
            var roofsNear = new List<Point>();
            foreach (int i in roofs) { var q = points[i]; if (Flat(q.pos, around) < radius * 1.3f && Flat(q.pos, from) > 40f) roofsNear.Add(q); }
            if (roofsNear.Count > 0)
            {
                var q = roofsNear[Random.Range(0, roofsNear.Count)];
                var e = Make(q.pos, from - q.pos); if (e) { e.HoldPost(); made.Add(new Man { e = e, area = cur }); Spawned++; SpawnedElevated++; placed++; }
            }
        }
        Note($"the first line on the Corniche: {placed} men on guard, none of them looking for you yet ({picks.Count} cover spots in reach, {crowded} already held, {shut} shut in)");
        return placed;
    }

    // you died and are back at the start: the harbour is quiet again, the district is held again, and the men
    // who were hunting you are taken away (you cannot see any of them from the harbour; the ones you can, stay)
    void Restart()
    {
        Eyes();
        int gone = 0;
        foreach (var m in made)
            if (m.e && !m.e.IsDead && !InSight(m.e.transform.position, true, 0)) { Destroy(m.e.gameObject); gone++; }
        areas.Clear(); cur = null; AreasCleared = 0; stockedDoors.Clear();
        startPos = lastPos = player.position; travel = Vector3.zero;
        quiet = true; moved = false; ground = groundCand = Ground.Open;
        Note($"you fell - the assault starts again from the harbour ({gone} men stood down)");
    }

    // ---------- who comes, and from where ----------
    void Eyes()
    {
        var cam = Camera.main;
        eye = player.position + Vector3.up * 1.6f;
        camPos = cam ? cam.transform.position : eye; camFwd = cam ? cam.transform.forward : player.forward;
    }

    EnemyAI SpawnFor(Area a)
    {
        Eyes();
        EnemyAI e = null; int way = 0;                             // way: 0 cover, 1 elevated, 2 doorway (for the counts)
        if (a.kind == Ground.Open) e = InTheOpen(out way);
        else if (a.kind == Ground.Street) e = InTheStreets(a, out way);
        else e = InTheBuilding(a, out way);
        if (!e) return null;
        Spawned++;
        if (way == 2) SpawnedDoor++; else if (way == 1) SpawnedElevated++; else SpawnedCover++;
        return e;
    }

    // Open ground. They want you dead before you reach the houses: riflemen behind cover well ahead of you who
    // stay there and fire, and men on the roofs and balconies that look down the open ground.
    EnemyAI InTheOpen(out int way)
    {
        bool roofFirst = PostedAlive() < prof.maxElevated && Random.value < 0.4f;
        for (int k = 0; k < 2; k++)
        {
            if ((k == 0) == roofFirst)
            {
                way = 1;
                if (PostedAlive() >= prof.maxElevated) continue;
                if (PickPoint(roofs, 40f, 100f, Dir.Ahead, true, out var r) || PickPoint(roofs, 35f, 100f, Dir.Any, true, out r)) return OnRoof(r, true);
            }
            else
            {
                way = 0;
                if (PickPoint(cover, 55f, 110f, Dir.Ahead, false, out var c) || PickPoint(cover, 40f, 110f, Dir.Any, false, out c))
                    // most hold their cover until you are close; some come forward after a while (more of them the harder the level)
                    return Hold(c, Random.value < prof.advance * 0.35f ? Random.Range(8f, 18f) : 600f, prof.longSight);
            }
        }
        way = 0; return null;
    }

    // Streets and alleys. Envelopment: left, right, front, above - and round again.
    EnemyAI InTheStreets(Area a, out int way)
    {
        int role = a.sent % 4;
        for (int k = 0; k < 4; k++, role = (role + 1) % 4)
        {
            if (role < 2)
            {
                // from one side, then the other: behind cover or out of a doorway to your left / right and a little
                // ahead; from there he comes straight at you - which is your flank
                var dir = role == 0 ? Dir.Left : Dir.Right;
                if (PickPoint(cover, 22f, 60f, dir, false, out var c)) { way = 0; return Wait(c, Random.Range(1f, 4f), 0); }
                var d = PickDoor(18f, 60f, dir, false, default, 0, 0);
                if (d) { way = 2; return Out(d); }
            }
            else if (role == 2)
            {
                // in front: he swings round your side, or stays where he is and keeps your head down while the others close
                if (PickPoint(cover, 28f, 75f, Dir.Front, false, out var c))
                {
                    way = 0;
                    if (Random.value < prof.flank) { flip = !flip; return Wait(c, Random.Range(1f, 4f), flip ? 1 : -1); }
                    return Hold(c, Random.value < prof.advance ? Random.Range(6f, 14f) : Random.Range(20f, 40f), 75f);
                }
            }
            else
            {
                // above you: a roof edge or a balcony that looks down on where you are; else out of a door near by
                if (PostedAlive() < prof.maxElevated && PickPoint(roofs, 18f, 65f, Dir.Any, true, out var r)) { way = 1; return OnRoof(r, false); }
                var d = PickDoor(18f, 60f, Dir.Any, false, default, 0, 0);
                if (d) { way = 2; return Out(d); }
            }
        }
        // none of that just here: anyone behind cover within reach, who then comes for you
        way = 0;
        return PickPoint(cover, 22f, 85f, Dir.Any, false, out var any) ? Wait(any, Random.Range(1f, 5f), 2) : null;
    }

    // You are storming a building: men holding its rooms, men out of the doors and windows of the buildings
    // next to it, and men outside who close on the way out.
    EnemyAI InTheBuilding(Area a, out int way)
    {
        int role = a.sent % 3;
        for (int k = 0; k < 3; k++, role = (role + 1) % 3)
        {
            if (role == 0)
            {
                // a defender: stands inside one of this building's doorways or windows and holds the room
                if (PostedAlive() < Mathf.Max(1, FullCap(Ground.Inside) / 2))
                {
                    var d = PickDoor(6f, 30f, Dir.Any, true, a.anchor, 0f, 16f);
                    if (d) { way = 2; return Defender(d); }
                }
            }
            else if (role == 1)
            {
                var d = PickDoor(10f, 60f, Dir.Any, true, a.anchor, 16f, 60f);
                if (d) { way = 2; return Out(d); }
            }
            else if (PickPoint(cover, 12f, 60f, Dir.Any, false, out var c, true, a.anchor, 8f, 50f)) { way = 0; return Wait(c, Random.Range(1f, 4f), 0); }
        }
        way = 0; return null;
    }

    static float Top(Kind k) => k == Kind.CoverBarrier ? 1f : k == Kind.CoverCar ? 1.5f : 3f;

    // behind his cover, and he stays there firing (the automated test's waiting men just wait)
    EnemyAI Hold(Point pt, float seconds, float sight)
    {
        var e = Make(pt.pos, pt.facing); if (!e) return null;
        if (!hunt) { e.BehindCover(pt.facing, -1f); return e; }
        e.HoldAndFire(pt.facing, Top(pt.kind), seconds); e.LongRange(sight);
        return e;
    }

    // behind his cover for a breath, then he comes for you. flank: +1 / -1 he goes round that side, 0 straight
    // at you, 2 as he likes
    EnemyAI Wait(Point pt, float wait, int flank)
    {
        var e = Make(pt.pos, pt.facing); if (!e) return null;
        e.BehindCover(pt.facing, hunt ? wait * Mathf.Lerp(2.5f, 1f, prof.advance) : -1f);
        if (flank == 0) e.NoFlank(); else if (flank != 2) e.Flank(flank);
        return e;
    }

    // on a roof edge or balcony: he stays up there. far: he covers open ground, and sees as far as that takes
    EnemyAI OnRoof(Point pt, bool far)
    {
        var to = player.position - pt.pos;
        var e = Make(pt.pos, to); if (!e) return null;
        e.HoldPost(); if (far) e.LongRange(prof.longSight);
        return e;
    }

    // out of a door, or over the sill of a ground-floor window, and after you
    EnemyAI Out(EnemyDoorway dw)
    {
        var e = Make(dw.inside, dw.transform.position - dw.inside); if (!e) return null;
        e.ComeOut(dw, hunt);
        return e;
    }

    // inside the doorway, facing the way you will come: he holds the room and does not leave it
    EnemyAI Defender(EnemyDoorway dw)
    {
        var e = Make(dw.inside, player.position - dw.inside); if (!e) return null;
        e.HoldPost();
        return e;
    }

    /// <summary>One man now, wherever there is a place out of your sight (behind cover, on a roof, out of a door),
    /// whatever the state of the battle: for the automated test and for scripted moments. He is not counted
    /// against any area. Null when there is no such place.</summary>
    public EnemyAI ForceSpawn()
    {
        if (!enemyPrefab || !player) return null;
        if (!begun) { prof = Difficulty.P; }
        Eyes();
        float roll = Random.value; int first = roll < 0.35f ? 2 : roll < 0.55f ? 1 : 0;
        EnemyAI e = null; int way = 0;
        for (int k = 0; k < 3 && !e; k++)
        {
            way = (first + k) % 3;
            if (way == 2) { var d = PickDoor(minDist, maxDist, Dir.Any, false, default, 0, 0); if (d) e = Out(d); }
            else if (way == 1) { if (PickPoint(roofs, minDist, Mathf.Min(maxDist, 80f), Dir.Any, true, out var r)) e = OnRoof(r, false); }
            else if (PickPoint(cover, minDist, maxDist, Dir.Any, false, out var c)) e = Wait(c, Random.value < 0.65f ? Random.Range(1f, 5f) : Random.Range(12f, 28f), 2);
        }
        if (!e) return null;
        Spawned++; if (way == 2) SpawnedDoor++; else if (way == 1) SpawnedElevated++; else SpawnedCover++;
        made.Add(new Man { e = e, area = cur });
        return e;
    }

    bool DirOk(Vector3 rel, Dir want)
    {
        if (want == Dir.Any) return true;
        rel.y = 0; float m = rel.magnitude; if (m < 0.01f) return false; rel /= m;
        float ahead = Vector3.Dot(rel, fwd), side = Vector3.Dot(rel, right);
        switch (want)
        {
            case Dir.Ahead: return ahead > -0.2f;                   // not behind you
            case Dir.Left: return side < -0.4f && ahead > -0.5f;    // to your left, level with you or a little ahead
            case Dir.Right: return side > 0.4f && ahead > -0.5f;
            default: return ahead > 0.55f;                          // in front
        }
    }

    // A cover or roof point between minD and maxD from you, in the wanted direction, with its cover between him
    // and you (a roof: looking your way), not on top of another man, and out of your sight. First only places you
    // could not see even if you turned round; failing that (and only for places 20 m off or more) places outside
    // your view. 'near': also between aMin and aMax from 'about'.
    bool PickPoint(List<int> pool, float minD, float maxD, Dir want, bool roof, out Point pt, bool near = false, Vector3 about = default, float aMin = 0, float aMax = 0)
    {
        pt = default; cand.Clear();
        var pp = player.position;
        foreach (int i in pool)
        {
            var q = points[i]; var to = pp - q.pos; to.y = 0; float d = to.magnitude;
            if (d < minD || d > maxD) continue;
            if (Vector3.Dot(q.facing, to / d) < (roof ? 0f : 0.35f)) continue;        // he would be on your side of it / that roof looks the other way
            if (!DirOk(-to, want)) continue;
            if (near) { float da = Flat(q.pos, about); if (da < aMin || da > aMax) continue; }
            cand.Add(i);
        }
        if (cand.Count == 0) return false;
        // a handful of them, in no order
        int n = Mathf.Min(cand.Count, 16);
        for (int k = 0; k < n; k++) { int j = Random.Range(k, cand.Count); (cand[k], cand[j]) = (cand[j], cand[k]); }
        for (int pass = 0; pass < 2; pass++)
            for (int k = 0; k < n; k++)
            {
                var q = points[cand[k]];
                if (pass == 1 && Flat(q.pos, pp) < 34f) continue;
                if (Crowded(q.pos, roof ? 12f : 9f) || InSight(q.pos, roof, pass)) continue;
                if (!roof && IsTrappedInsideShell(q.pos)) continue;
                pt = q; return true;
            }
        return false;
    }

    // a doorway (or ground-floor window) by the same rules; his place inside it must be out of your sight
    EnemyDoorway PickDoor(float minD, float maxD, Dir want, bool near, Vector3 about, float aMin, float aMax)
    {
        doorCand.Clear();
        var pp = player.position;
        foreach (var dw in EnemyDoorway.All)
        {
            if (!dw || !dw.isActiveAndEnabled) continue;
            var th = dw.transform.position; float d = Flat(th, pp);
            if (d < minD || d > maxD || Mathf.Abs(th.y - pp.y) > 6f) continue;
            float deep = Vector3.Distance(dw.inside, th);
            if (deep < 0.3f || deep > 15f) continue;                              // not set up
            if (!DirOk(th - pp, want)) continue;
            if (near) { float da = Flat(th, about); if (da < aMin || da > aMax) continue; }
            doorCand.Add(dw);
        }
        if (doorCand.Count == 0) return null;
        int n = Mathf.Min(doorCand.Count, 12);
        for (int k = 0; k < n; k++) { int j = Random.Range(k, doorCand.Count); (doorCand[k], doorCand[j]) = (doorCand[j], doorCand[k]); }
        for (int pass = 0; pass < 2; pass++)
            for (int k = 0; k < n; k++)
            {
                var dw = doorCand[k]; var th = dw.transform.position;
                if (pass == 1 && Flat(th, pp) < 32f) continue;
                if (Crowded(th, 8f) || Crowded(dw.inside, 3f) || InSight(dw.inside, true, pass)) continue;
                return dw;
            }
        return null;
    }

    /// <summary>A man of a street's garrison (StreetGarrison): at his place on the street, behind whatever stands there,
    /// and he stays until you are close. He is not one of the wave's men and is not counted against any area.</summary>
    public EnemyAI Garrison(Vector3 at, Vector3 facing, float top)
    {
        if (!enemyPrefab || !player) return null;
        if (!begun) prof = Difficulty.P;
        var e = Make(at, facing); if (!e) return null;
        e.HoldAndFire(facing, top, 900f); e.LongRange(prof.longSight);
        Spawned++; SpawnedCover++;
        return e;
    }
    /// <summary>A man on a roof over a street (StreetGarrison): he stays up there and sees a long way.</summary>
    public EnemyAI Rooftop(Vector3 at, Vector3 facing)
    {
        if (!enemyPrefab || !player) return null;
        if (!begun) prof = Difficulty.P;
        var e = Make(at, facing); if (!e) return null;
        e.HoldPost(); e.LongRange(prof.longSight);
        Spawned++; SpawnedElevated++;
        return e;
    }
    /// <summary>A man waiting inside a ground floor (a doorway's room, a shop): he holds it and does not come out.</summary>
    public EnemyAI Holdout(Vector3 at, Vector3 facing)
    {
        if (!enemyPrefab || !player) return null;
        if (!begun) prof = Difficulty.P;
        var e = Make(at, facing); if (!e) return null;
        e.HoldPost();
        Spawned++; SpawnedDoor++;
        return e;
    }
    /// <summary>A man who comes out of a doorway (a shop's open shutter) and after you.</summary>
    public EnemyAI Sortie(EnemyDoorway dw)
    {
        if (!enemyPrefab || !player || !dw) return null;
        if (!begun) prof = Difficulty.P;
        var e = Out(dw); if (!e) return null;
        Spawned++; SpawnedDoor++;
        return e;
    }
    /// <summary>The men who are not standing on a street as its garrison: the ones the caps of the waves are about.</summary>
    public static int Mobile => Mathf.Max(0, EnemyAI.All.Count - StreetGarrison.Alive);

    EnemyAI Make(Vector3 at, Vector3 facing)
    {
        facing.y = 0; if (facing.sqrMagnitude < 1e-4f) facing = Vector3.forward;
        var go = Instantiate(enemyPrefab, at + Vector3.up * 0.05f, Quaternion.LookRotation(facing.normalized));
        go.name = "Enemy";
        return go.GetComponent<EnemyAI>();
    }

    bool Crowded(Vector3 p, float r)
    {
        foreach (var m in made) if (m.e && !m.e.IsDead && Vector3.Distance(m.e.transform.position, p) < r) return true;
        return false;
    }

    // Reject street/cover spawn points that accidentally landed inside a sealed single-sided building shell
    bool IsTrappedInsideShell(Vector3 p)
    {
        bool prevBF = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        try
        {
            Vector3 o = p + Vector3.up * 1.3f;
            if (!Physics.Raycast(o, Vector3.up, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            int walled = 0;
            if (Physics.Raycast(o, Vector3.forward, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) walled++;
            if (Physics.Raycast(o, Vector3.back, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) walled++;
            if (Physics.Raycast(o, Vector3.right, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) walled++;
            if (Physics.Raycast(o, Vector3.left, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) walled++;
            if (walled < 3) return false;
            // Allow only if right inside a real opened BuildingDoor
            var bd = BuildingDoor.Nearest(p, 12f);
            return bd == null;
        }
        finally { Physics.queriesHitBackfaces = prevBF; }
    }

    // nothing solid between the two points (you and the enemies themselves do not count)
    bool Clear(Vector3 a, Vector3 b)
    {
        var d = b - a; float len = d.magnitude; if (len < 0.01f) return true;
        bool prevBF = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        try
        {
            int n = Physics.RaycastNonAlloc(a, d / len, buf, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = buf[i].collider;
                if (c.transform.IsChildOf(player) || c.GetComponentInParent<EnemyAI>()) continue;
                return false;
            }
            return true;
        }
        finally { Physics.queriesHitBackfaces = prevBF; }
    }

    // could you see a man at p? Looked at from your eyes and from the camera, to his legs, his head and either
    // shoulder. pass 0: ANY clear line of sight blocks spawn (strict physical occlusion behind cover/walls);
    // pass 1: fallback ONLY when completely behind the player's camera (> 100 degrees off view) and >= 32 m away.
    bool InSight(Vector3 p, bool standing, int pass)
    {
        float lo = standing ? 0.6f : 0.4f, hi = standing ? 1.6f : 0.9f;
        var side = Vector3.Cross(Vector3.up, p - eye); side.y = 0; side = side.normalized * 0.3f;
        bool los = false;
        for (int k = 0; k < 2 && !los; k++)
        {
            var o = k == 0 ? eye : camPos;
            if (k == 1 && (camPos - eye).sqrMagnitude < 0.04f) break;
            los = Clear(o, p + Vector3.up * lo) || Clear(o, p + Vector3.up * hi) || Clear(o, p + Vector3.up * hi + side) || Clear(o, p + Vector3.up * hi - side);
        }
        if (!los) return false;
        return pass == 0 || Vector3.Angle(camFwd, p + Vector3.up - camPos) < 100f;
    }

    // a man left far behind (you walked on, or he is up on a roof you are long past) is taken away while you
    // cannot see him, so that the fight stays where you are - and his area gets him back to send again. One at a time
    void Recycle()
    {
        Eyes();
        foreach (var m in made)
        {
            var e = m.e;
            if (!e || e.IsDead || e.SeesPlayer) continue;
            float d = Vector3.Distance(e.transform.position, player.position);
            if (d < (e.Posted ? 125f : 160f) || InSight(e.transform.position, true, 0)) continue;
            if (m.counted && m.area != null && !m.area.cleared && m.area.sent > 0) m.area.sent--;
            Destroy(e.gameObject); Recycled++;
            return;
        }
    }
}
