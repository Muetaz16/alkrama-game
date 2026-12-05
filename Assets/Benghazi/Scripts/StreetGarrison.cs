using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Every street on the map is held. Each one has between four and ten men on it (more on the long ones), each at a
// place of his own along its length: behind a wreck or a barrier or a corner where there is one, at the kerb where
// there is not. No street is empty.
//
// The streets come from Assets/Resources/streets.txt (StreetBake, from the map). The men of a street are put on it
// when you come within reach of it - out of your sight - and taken off again when you are far away, so that only the
// streets round you cost anything; a man you have killed stays dead, and a street you have cleared stays clear.
public class StreetGarrison : MonoBehaviour
{
    public const int MinMen = 4, MaxMen = 10;
    const float Reach = 105f, Leave = 165f, MinStreet = 24f;
    // how many of them stand at once round you: the posts nearest you are always the ones held (see MakeRoom)
    static int MaxAlive => Mathf.RoundToInt(Mathf.Lerp(28f, 36f, Mathf.InverseLerp(0.7f, 1.4f, Difficulty.P.waveScale)));

    public class Street
    {
        public string name; public float width, length; public Vector3 mid;
        public readonly List<Vector3> posts = new(), facing = new(); public readonly List<float> top = new();
        public readonly List<int> role = new();          // 0 on the street, 1 on a roof over it, 2 inside a building on it
        public bool alley;
        public bool fellBack;                             // it has lost enough men that the rest fell back (Losing)                                // a lane or back street the map's street list does not have
        public int Roofs => role.Count(r => r == 1);
        public int Indoors => role.Count(r => r == 2);
        public EnemyAI[] man; public bool[] fallen;
        public int Men => posts.Count;
        public int Down => fallen.Count(f => f);
        public int Standing => man.Count(m => m && !m.IsDead);
    }

    public static StreetGarrison Instance { get; private set; }
    // the opening fight on the Corniche (MissionDirector): no man of the streets is posted within HoldRadius of HoldAt
    public static Vector3 HoldAt; public static float HoldRadius;
    public static int HeldBack;
    public static void ClearHold()
    {
        if (HoldRadius <= 0) return; float r2 = HoldRadius * HoldRadius;
        foreach (var s in Streets) for (int i = 0; i < s.Men; i++) { var m = s.man[i]; if (m && !m.IsDead && (m.transform.position - HoldAt).sqrMagnitude < r2) { mine.Remove(m); Destroy(m.gameObject); s.man[i] = null; HeldBack++; } }
    }
    public static readonly List<Street> Streets = new();
    static readonly HashSet<EnemyAI> mine = new();
    public static int Alive { get; private set; }
    public static int Placed { get; private set; }
    public static int TotalMen => Streets.Sum(s => s.Men);
    public static int Recycled { get; private set; }
    public static string Summary => Streets.Count == 0 ? "no streets" : $"{Streets.Count(s => !s.alley)} streets and {Streets.Count(s => s.alley)} alleys ({Streets.Where(s => s.alley).Sum(s => s.Men)} men in the alleys), {TotalMen} men ({Streets.Min(s => s.Men)}-{Streets.Max(s => s.Men)} to a street; {Streets.Sum(s => s.Roofs)} on roofs over {Streets.Count(s => s.Roofs > 0)} streets, {Streets.Sum(s => s.Indoors)} inside buildings on {Streets.Count(s => s.Indoors > 0)} streets), placed so far {Placed}, standing now {Alive} (at most {MaxAlive}), stood down to hold the posts ahead {Recycled}; streets fallen back {FallBacks} (men {EnemyAI.FellBack}, {EnemyAI.WentIn} into buildings), help called {Calls} (came: {EnemyThreats.CalledTechnicals} pickups, {EnemyThreats.CalledRiders} men)";
    /// <summary>A man of a street's garrison who is still too far from you to leave his post.</summary>
    public static bool Holds(EnemyAI e, Vector3 player) => e && mine.Contains(e) && (e.transform.position - player).sqrMagnitude > 50f * 50f;
    public static bool IsGarrison(EnemyAI e) => e && mine.Contains(e);

    EnemySpawner sp; Transform player; PlayerHealth ph; bool built, off; float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { HoldRadius = 0; HeldBack = 0; Instance = null; Streets.Clear(); mine.Clear(); Alive = Placed = Recycled = FallBacks = Calls = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var s = FindFirstObjectByType<EnemySpawner>();
        if (s && !s.GetComponent<StreetGarrison>()) s.gameObject.AddComponent<StreetGarrison>();
    }

    void Awake()
    {
        Instance = this; sp = GetComponent<EnemySpawner>(); Streets.Clear(); mine.Clear(); Alive = Placed = Recycled = 0;
        string cl = System.Environment.CommandLine;
        off = cl.Contains("-autotest") || cl.Contains("-fullplaytest") || cl.Contains("-squadprobe") || cl.Contains("-menushot");
    }

    void Update()
    {
        if (off || !sp || !Difficulty.Chosen || GameStart.MenuOpen) return;
        if (!player) { var pc = FindFirstObjectByType<PlayerController>(); if (!pc) return; player = pc.transform; ph = pc.GetComponent<PlayerHealth>(); }
        if (!built) { built = true; startAt = player.position; Build(); }
        if (Time.time < next || (ph && ph.Dead)) return;
        next = Time.time + 0.5f;
        if (MissionDirector.Sweep) return;                 // the sweep at the end: the men already out are all there is
        Tend();
    }

    // ---------- the streets and the places on them ----------
    void Build()
    {
        var txt = Resources.Load<TextAsset>("streets");
        if (!txt) { Debug.LogWarning("[streets] Assets/Resources/streets.txt is missing: run Benghazi > Bake streets"); return; }
        var inv = CultureInfo.InvariantCulture; var taken = new List<Vector3>();
        var cover = sp.points.Where(p => p.kind == EnemySpawner.Kind.CoverCar || p.kind == EnemySpawner.Kind.CoverBarrier || p.kind == EnemySpawner.Kind.CoverCorner).ToList();
        var roofs = sp.points.Where(p => p.kind == EnemySpawner.Kind.Elevated).ToList(); var takenDoors = new HashSet<EnemyDoorway>();
        // a different town every time you play it: who stands where is drawn afresh for each game
        var rnd = new System.Random(System.Environment.CommandLine.Contains("-fixedseed") ? 20140516 : System.Environment.TickCount);
        foreach (var raw in txt.text.Split('\n'))
        {
            var f = raw.Trim().Split('|'); if (f.Length < 4) continue;
            float width = float.Parse(f[1], inv);
            var line = f[3].Split(' ').Select(t => t.Split(',')).Where(t => t.Length == 2).Select(t => new Vector3(float.Parse(t[0], inv), 0, float.Parse(t[1], inv))).ToList();
            // the part of it a man can stand on
            var on = new List<(Vector3 p, Vector3 along)>();
            for (int i = 0; i < line.Count; i++)
            {
                var along = (line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                if (NavMesh.SamplePosition(line[i] + Vector3.up * 0.5f, out var h, 4f, NavMesh.AllAreas) && h.position.y < 1.5f && Flat(h.position, line[i]) < 4f) on.Add((h.position, along));
            }
            float length = on.Count * 4f;
            if (length < MinStreet) continue;
            var st = new Street { name = f[2], width = width, length = length, mid = on[on.Count / 2].p };
            int men = Mathf.Clamp(Mathf.RoundToInt(length / 26f) + rnd.Next(-1, 3), MinMen, MaxMen);
            for (int k = 0; k < men; k++)
            {
                // one stretch of the street to each man, and somewhere in it his place
                int a = k * on.Count / men, b = Mathf.Max(a + 1, (k + 1) * on.Count / men);
                bool put = false;
                for (int tries = 0; tries < 8 && !put; tries++)
                {
                    var (c, along) = on[rnd.Next(a, b)];
                    var side = Vector3.Cross(Vector3.up, along) * (rnd.Next(2) == 0 ? 1f : -1f);
                    // cover close by, if any is free
                    EnemySpawner.Point best = default; float bd = 11f; bool found = false;
                    foreach (var q in cover) { float d = Flat(q.pos, c); if (d < bd && !taken.Any(t => Flat(t, q.pos) < 5f)) { bd = d; best = q; found = true; } }
                    Vector3 at, face; float top;
                    if (found && tries < 4) { at = best.pos; face = best.facing; top = best.kind == EnemySpawner.Kind.CoverBarrier ? 1f : best.kind == EnemySpawner.Kind.CoverCar ? 1.5f : 3f; }
                    else
                    {
                        // at the kerb, to one side or the other
                        if (!NavMesh.SamplePosition(c + side * Mathf.Max(1.5f, width * 0.5f - 0.6f), out var h, 2.5f, NavMesh.AllAreas)) continue;
                        at = h.position; face = along * (rnd.Next(2) == 0 ? 1f : -1f); top = 0.9f;
                    }
                    if (taken.Any(t => Flat(t, at) < 5f)) continue;
                    if (Physics.CheckCapsule(at + Vector3.up * 0.55f, at + Vector3.up * 1.6f, 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    st.posts.Add(at); st.facing.Add(face); st.top.Add(top); st.role.Add(0); taken.Add(at); put = true;
                }
            }
            if (st.Men < MinMen)
            {
                // a crowded stretch: fill up along the centre line, wherever there is still room
                foreach (var (c, along) in on)
                {
                    if (st.Men >= MinMen) break;
                    if (taken.Any(t => Flat(t, c) < 4f) || Physics.CheckCapsule(c + Vector3.up * 0.55f, c + Vector3.up * 1.6f, 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    st.posts.Add(c); st.facing.Add(along); st.top.Add(0.9f); st.role.Add(0); taken.Add(c);
                }
            }
            if (st.Men == 0) continue;

            // above it and inside it: men on the roofs that look down on this street, and men waiting in the
            // ground floors that open on to it (doorways the interiors made, the shops the shop pass opened)
            int wantRoofs = st.Men >= 7 ? 3 : 2, wantIn = (st.Men >= 7 ? 2 : 1) + rnd.Next(0, 2);
            var roofPts = roofs.Where(q => !taken.Any(t => (t - q.pos).sqrMagnitude < 12f * 12f) && on.Any(o => Flat(o.p, q.pos) < 20f)).OrderBy(_ => rnd.Next()).ToList();
            foreach (var q in roofPts)
            {
                if (st.Roofs >= wantRoofs) break;
                if (st.posts.Any(t => t.y > 2f && (t - q.pos).sqrMagnitude < 12f * 12f)) continue;
                var near = on.OrderBy(o => Flat(o.p, q.pos)).First().p; var look = near - q.pos; look.y = 0;
                st.posts.Add(q.pos); st.facing.Add(look.sqrMagnitude > 0.01f ? look.normalized : q.facing); st.top.Add(0f); st.role.Add(1); taken.Add(q.pos);
            }
            var doors = EnemyDoorway.All.Where(d => d && !d.window && Vector3.Distance(d.inside, d.transform.position) > 0.3f
                                              && !takenDoors.Contains(d) && on.Any(o => Flat(o.p, d.transform.position) < 14f)).OrderBy(_ => rnd.Next()).ToList();
            foreach (var d in doors)
            {
                if (st.Indoors >= wantIn) break;
                var look = d.transform.position - d.inside; look.y = 0;
                st.posts.Add(d.inside); st.facing.Add(look.sqrMagnitude > 0.01f ? look.normalized : d.transform.forward); st.top.Add(0f); st.role.Add(2); takenDoors.Add(d);
            }
            st.man = new EnemyAI[st.Men]; st.fallen = new bool[st.Men];
            Streets.Add(st);
        }
        Alleys(rnd, taken, roofs, takenDoors);
        Debug.Log("[streets] " + Summary);
        Debug.Log("[shops] " + ShopFront.Summary);
    }

    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

    /// <summary>The posts are all laid out (the side tasks wait for this before they add theirs).</summary>
    public static bool Built => Instance && Instance.built && Streets.Count > 0;
    /// <summary>A group of posts of its own - the guards of a side task: placed, stood down and counted like a lane's men.
    /// role 0 on the ground, 1 on a roof, 2 inside a room (holds it).</summary>
    public static Street AddGroup(string name, List<(Vector3 at, Vector3 face, int role)> posts)
    {
        var st = new Street { name = name, width = 4f, length = 30f, mid = posts.Count > 0 ? posts[0].at : Vector3.zero, alley = true };
        foreach (var p in posts) { st.posts.Add(p.at); st.facing.Add(p.face); st.top.Add(p.role == 0 ? 1f : 0f); st.role.Add(p.role); }
        st.man = new EnemyAI[st.Men]; st.fallen = new bool[st.Men];
        Streets.Add(st);
        return st;
    }

    // ---------- the lanes between the blocks ----------
    // The map's street list has the named streets only. The lanes and back streets between the blocks, the yards
    // and the small squares, are found here: every open place at street level (under the sky, not on the beach) that
    // is more than 22 m from any post of a street. They are taken in squares of 32 m, and each square that has room
    // gets one to three men of its own - in the narrowest part of it, between the walls, where a lane is held -
    // sometimes one more on a roof over it or in a ground floor that opens on to it.
    void Alleys(System.Random rnd, List<Vector3> taken, List<EnemySpawner.Point> roofs, HashSet<EnemyDoorway> takenDoors)
    {
        const float Step = 8f, Cell = 32f, Half = 220f;
        var cells = new Dictionary<(int, int), List<Vector3>>();
        for (float x = -Half + 4f; x <= Half - 4f; x += Step)
            for (float z = -Half + 4f; z <= Half - 4f; z += Step)
            {
                if (!NavMesh.SamplePosition(new Vector3(x, 0.8f, z), out var h, 3f, NavMesh.AllAreas)) continue;
                var p = h.position;
                if (p.y > 1.5f || p.y < PlayerController.WaterLevel + 0.7f) continue;                    // street level; not the beach
                if (Physics.Raycast(p + Vector3.up * 0.4f, Vector3.up, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;   // under a roof
                if (taken.Any(t => Flat(t, p) < 22f)) continue;
                if (Physics.CheckCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 1.6f, 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                var key = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
                if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<Vector3>();
                l.Add(p);
            }
        var dirs = new Vector3[8];
        for (int k = 0; k < 8; k++) { float a = k * 45f * Mathf.Deg2Rad; dirs[k] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); }
        foreach (var kv in cells.OrderBy(_ => rnd.Next()))
        {
            var pts = kv.Value; if (pts.Count < 2) continue;
            // how narrow it is there: walls close by on both sides of him
            float Narrow(Vector3 p)
            {
                int walls = 0;
                for (int k = 0; k < 4; k++)
                    if (Physics.Raycast(p + Vector3.up * 1.2f, dirs[k * 2], 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) walls++;
                return walls;
            }
            int want = Mathf.Clamp(1 + rnd.Next(0, 3), 1, pts.Count);
            var st = new Street { name = "زقاق", width = 4f, length = pts.Count * Step, mid = pts[pts.Count / 2], alley = true };
            foreach (var p in pts.OrderByDescending(p => Narrow(p) + (float)rnd.NextDouble() * 1.5f))
            {
                if (st.Men >= want) break;
                if (taken.Any(t => Flat(t, p) < 7f)) continue;
                // he looks down the longest way out of where he stands
                Vector3 face = dirs[0]; float far = -1f;
                foreach (var d in dirs)
                {
                    float len = Physics.Raycast(p + Vector3.up * 1.4f, d, out var hh, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hh.distance : 40f;
                    if (len > far) { far = len; face = d; }
                }
                st.posts.Add(p); st.facing.Add(face); st.top.Add(0.9f); st.role.Add(0); taken.Add(p);
            }
            if (st.Men == 0) continue;
            if (rnd.NextDouble() < 0.35)
                foreach (var q in roofs.Where(q => Flat(q.pos, st.posts[0]) < 18f && !taken.Any(t => (t - q.pos).sqrMagnitude < 12f * 12f)))
                {
                    var look = st.posts[0] - q.pos; look.y = 0;
                    st.posts.Add(q.pos); st.facing.Add(look.sqrMagnitude > 0.01f ? look.normalized : q.facing); st.top.Add(0f); st.role.Add(1); taken.Add(q.pos);
                    break;
                }
            if (rnd.NextDouble() < 0.5)
                foreach (var d in EnemyDoorway.All.Where(d => d && !d.window && !takenDoors.Contains(d) && Vector3.Distance(d.inside, d.transform.position) > 0.3f && st.posts.Any(p => Flat(p, d.transform.position) < 14f)))
                {
                    var look = d.transform.position - d.inside; look.y = 0;
                    st.posts.Add(d.inside); st.facing.Add(look.sqrMagnitude > 0.01f ? look.normalized : d.transform.forward); st.top.Add(0f); st.role.Add(2); takenDoors.Add(d);
                    break;
                }
            st.man = new EnemyAI[st.Men]; st.fallen = new bool[st.Men];
            Streets.Add(st);
        }
    }

    // ---------- who is on them now ----------
    void Tend()
    {
        var pp = player.position; var cam = Camera.main; var eye = cam ? cam.transform.position : pp + Vector3.up * 1.6f;
        Alive = 0;
        foreach (var s in Streets)
            for (int i = 0; i < s.Men; i++)
            {
                var m = s.man[i];
                if (m && m.IsDead) { s.fallen[i] = true; mine.Remove(m); s.man[i] = null; }
                else if (m) Alive++;
            }
        mine.RemoveWhere(e => !e);
        if (!MissionDirector.Infiltrating) Losing(pp, eye);
        // the nearest streets first
        foreach (var s in Streets.OrderBy(s => NearestPost(s, pp)))
        {
            float d = NearestPost(s, pp);
            if (d > Leave)
            {
                // far behind you: its men stand down until you come back (the fallen stay fallen)
                for (int i = 0; i < s.Men; i++) if (s.man[i]) { mine.Remove(s.man[i]); Destroy(s.man[i].gameObject); s.man[i] = null; Alive--; }
                continue;
            }
            if (d > Reach) continue;
            for (int i = 0; i < s.Men; i++)
            {
                if (s.man[i] || s.fallen[i]) continue;
                var at = s.posts[i]; float pd = Vector3.Distance(at, pp);
                if (HoldRadius > 0 && (at - HoldAt).sqrMagnitude < HoldRadius * HoldRadius) continue;     // the opening fight is the first line's alone
                if (pd < 14f) continue;                                             // you are standing on his place
                if (pd < 60f && Seen(eye, at)) continue;                            // not in front of your eyes: wait until you look away or he is behind something
                if (Alive >= MaxAlive && !MakeRoom(pp, eye, pd)) continue;
                int role = s.role[i];
                if (role == 2 && EnemyAI.All.Any(o => o && !o.IsDead && (o.transform.position - at).sqrMagnitude < 9f)) continue;   // someone holds that room already
                var e = role == 1 ? sp.Rooftop(at, s.facing[i]) : role == 2 ? sp.Holdout(at, s.facing[i]) : sp.Garrison(at, s.facing[i], s.top[i]);
                if (!e) continue;
                s.man[i] = e; mine.Add(e); Alive++; Placed++;
            }
        }
    }

    // ---------- a street that is losing ----------
    // When a street has lost a good part of its men (two at least, four in ten of them), the ones still on their feet
    // do not stand and die where they are: they fall back, further from you and out of your sight if they can - to a
    // lane, a corner, or the doorway of a building they go into and hold - and one of them gets on the radio for help.
    // The help is a pickup with its gun and men riding in the back (EnemyThreats.CallReinforcement), heavier the
    // deeper you are in the town: it gets harder, not emptier, the further in you push.
    public static int FallBacks { get; private set; }
    public static int Calls { get; private set; }
    static int MaxCalls => 2 + Mathf.Clamp((int)Difficulty.Current, 0, 3);
    float nextCall; Vector3 startAt;
    /// <summary>Seconds until a falling-back street may call for help again (0: it may now; -1: no more calls this game).</summary>
    public static float CallIn => !Instance ? -1 : Calls >= MaxCalls ? -1 : Mathf.Max(0, Instance.nextCall - Time.time);
    void Losing(Vector3 pp, Vector3 eye)
    {
        foreach (var s in Streets)
        {
            if (s.fellBack || s.Men < 3) continue;
            if (s.Down < Mathf.Max(2, Mathf.CeilToInt(s.Men * 0.4f))) continue;
            s.fellBack = true;
            var left = new List<EnemyAI>();
            for (int i = 0; i < s.Men; i++) { var m = s.man[i]; if (m && !m.IsDead && s.role[i] == 0 && !m.Posted && !m.Entering && !m.FallingBack) left.Add(m); }
            if (left.Count > 0) FallBacks++;
            var usedDoors = new HashSet<EnemyDoorway>(); var used = new List<Vector3>();
            foreach (var m in left)
            {
                var mp = m.transform.position; float md = Flat(mp, pp);
                Vector3 best = default; EnemyDoorway bestDoor = null; float bestS = float.MaxValue;
                foreach (var d in EnemyDoorway.All)
                {
                    if (!d || d.window || usedDoors.Contains(d)) continue;
                    var th = d.transform.position; float dm = Flat(th, mp);
                    if (dm < 5f || dm > 45f || Flat(th, pp) < md + 6f) continue;
                    if (!NavMesh.SamplePosition(th, out var h, 1.5f, NavMesh.AllAreas)) continue;
                    float sc = dm + (Seen(eye, h.position) ? 18f : 0f) + Random.value * 8f - 4f;     // a building to hold: a little preferred
                    if (sc < bestS) { bestS = sc; best = h.position; bestDoor = d; }
                }
                foreach (var st in Streets)
                    for (int i = 0; i < st.Men; i++)
                    {
                        if (st.role[i] != 0) continue;
                        var q = st.posts[i]; float dm = Flat(q, mp);
                        if (dm < 8f || dm > 45f || Flat(q, pp) < md + 6f || used.Any(u => Flat(u, q) < 4f)) continue;
                        float sc = dm + (Seen(eye, q) ? 25f : 0f) + (st.alley ? -6f : 0f) + Random.value * 8f;
                        if (sc < bestS) { bestS = sc; best = q; bestDoor = null; }
                    }
                if (bestS == float.MaxValue) continue;
                m.FallBack(best, bestDoor); used.Add(best); if (bestDoor) usedDoors.Add(bestDoor);
            }
            if (Time.time >= nextCall && Calls < MaxCalls && EnemyThreats.Instance)
            {
                nextCall = Time.time + Mathf.Max(40f, 75f - 10f * (int)Difficulty.Current); Calls++;
                StartCoroutine(CallForHelp(s.alley ? Loc.T("الزقاق", "the lane") : string.IsNullOrEmpty(s.name) ? Loc.T("الشارع", "the street") : s.name));
            }
        }
    }

    System.Collections.IEnumerator CallForHelp(string where)
    {
        TacticalHud.PostRadio(Loc.T("اعتراض لاسلكي", "INTERCEPTED"),
            Loc.T($"«خسرنا {where}! نتراجع — أرسلوا البيك أب والرجال، فورًا!» — يطلبون تعزيزات، استعدّ.",
                  $"\"We've lost {where}! Falling back - send the pickup and the men, now!\" - they are calling for help, get ready."));
        yield return new WaitForSeconds(Random.Range(12f, 18f));
        if (!player || (ph && ph.Dead) || !EnemyThreats.Instance) yield break;
        float depth = Flat(player.position, startAt);
        bool heavy = depth > 150f || Calls >= 3;
        bool aa = heavy && Random.value < 0.6f;
        int riders = 2 + (depth > 150f ? 1 : 0) + (Calls >= 3 ? 1 : 0);
        for (int tries = 0; tries < 3; tries++)
        {
            if (EnemyThreats.Instance.CallReinforcement(aa, riders)) { Debug.Log($"[streets] help called from {where} came: {(aa ? "ZU-23" : "14.5")} pickup and {riders} men, {depth:F0} m into the town"); yield break; }
            yield return new WaitForSeconds(5f);
        }
    }

    // All of them are standing and this post, nearer you, is empty: the man of a post far from you who has not
    // seen anything - behind you, the farthest first, and out of your sight - stands down (he is back at his post
    // when you come that way again). Without this the men of the streets you had left behind held every place,
    // and the deeper you went into the town the emptier it was.
    bool MakeRoom(Vector3 pp, Vector3 eye, float need)
    {
        Street bs = null; int bi = -1; float bd = Mathf.Max(need + 30f, 85f);
        foreach (var s in Streets)
            for (int i = 0; i < s.Men; i++)
            {
                var m = s.man[i]; if (!m || m.IsDead) continue;
                float d = Vector3.Distance(m.transform.position, pp);
                // a man who has seen the fight stands down only when he is far behind it, out of it in all but name
                if (d <= bd || (m.Alerted && (d < 130f || m.SeesPlayer || m.FallingBack))) continue;
                bd = d; bs = s; bi = i;
            }
        if (bs == null) return false;
        var e = bs.man[bi];
        if (Seen(eye, e.transform.position)) return false;
        mine.Remove(e); Destroy(e.gameObject); bs.man[bi] = null; Alive--; Recycled++;
        return true;
    }

    static float NearestPost(Street s, Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var q in s.posts) { float d = (q - p).sqrMagnitude; if (d < best) best = d; }
        return Mathf.Sqrt(best);
    }

    static bool Seen(Vector3 eye, Vector3 at)
    {
        for (int k = 0; k < 2; k++)
        {
            var to = at + Vector3.up * (k == 0 ? 0.5f : 1.5f);
            if (!Physics.Linecast(eye + (to - eye).normalized * 0.7f, to, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
        }
        return false;
    }
}
