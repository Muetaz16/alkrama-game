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
    const float Reach = 105f, Leave = 165f, MinStreet = 24f; const int MaxAlive = 26;

    public class Street
    {
        public string name; public float width, length; public Vector3 mid;
        public readonly List<Vector3> posts = new(), facing = new(); public readonly List<float> top = new();
        public readonly List<int> role = new();          // 0 on the street, 1 on a roof over it, 2 inside a building on it
        public int Roofs => role.Count(r => r == 1);
        public int Indoors => role.Count(r => r == 2);
        public EnemyAI[] man; public bool[] fallen;
        public int Men => posts.Count;
        public int Down => fallen.Count(f => f);
        public int Standing => man.Count(m => m && !m.IsDead);
    }

    public static StreetGarrison Instance { get; private set; }
    public static readonly List<Street> Streets = new();
    static readonly HashSet<EnemyAI> mine = new();
    public static int Alive { get; private set; }
    public static int Placed { get; private set; }
    public static int TotalMen => Streets.Sum(s => s.Men);
    public static string Summary => Streets.Count == 0 ? "no streets" : $"{Streets.Count} streets, {TotalMen} men ({Streets.Min(s => s.Men)}-{Streets.Max(s => s.Men)} to a street; {Streets.Sum(s => s.Roofs)} on roofs over {Streets.Count(s => s.Roofs > 0)} streets, {Streets.Sum(s => s.Indoors)} inside buildings on {Streets.Count(s => s.Indoors > 0)} streets), placed so far {Placed}, standing now {Alive}";
    /// <summary>A man of a street's garrison who is still too far from you to leave his post.</summary>
    public static bool Holds(EnemyAI e, Vector3 player) => e && mine.Contains(e) && (e.transform.position - player).sqrMagnitude > 50f * 50f;
    public static bool IsGarrison(EnemyAI e) => e && mine.Contains(e);

    EnemySpawner sp; Transform player; PlayerHealth ph; bool built, off; float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Streets.Clear(); mine.Clear(); Alive = Placed = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var s = FindFirstObjectByType<EnemySpawner>();
        if (s && !s.GetComponent<StreetGarrison>()) s.gameObject.AddComponent<StreetGarrison>();
    }

    void Awake()
    {
        Instance = this; sp = GetComponent<EnemySpawner>(); Streets.Clear(); mine.Clear(); Alive = Placed = 0;
        string cl = System.Environment.CommandLine;
        off = cl.Contains("-autotest") || cl.Contains("-fullplaytest") || cl.Contains("-squadprobe") || cl.Contains("-menushot");
    }

    void Update()
    {
        if (off || !sp || !Difficulty.Chosen || GameStart.MenuOpen) return;
        if (!player) { var pc = FindFirstObjectByType<PlayerController>(); if (!pc) return; player = pc.transform; ph = pc.GetComponent<PlayerHealth>(); }
        if (!built) { built = true; Build(); }
        if (Time.time < next || (ph && ph.Dead)) return;
        next = Time.time + 0.5f;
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
        var rnd = new System.Random(20140516);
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
            int men = Mathf.Clamp(Mathf.RoundToInt(length / 30f) + rnd.Next(-1, 2), MinMen, MaxMen);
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
            int wantRoofs = st.Men >= 7 ? 3 : 2, wantIn = st.Men >= 7 ? 2 : 1;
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
        Debug.Log("[streets] " + Summary);
        Debug.Log("[shops] " + ShopFront.Summary);
    }

    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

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
                if (s.man[i] || s.fallen[i] || Alive >= MaxAlive) continue;
                var at = s.posts[i]; float pd = Vector3.Distance(at, pp);
                if (pd < 14f) continue;                                             // you are standing on his place
                if (pd < 60f && Seen(eye, at)) continue;                            // not in front of your eyes: wait until you look away or he is behind something
                int role = s.role[i];
                if (role == 2 && EnemyAI.All.Any(o => o && !o.IsDead && (o.transform.position - at).sqrMagnitude < 9f)) continue;   // someone holds that room already
                var e = role == 1 ? sp.Rooftop(at, s.facing[i]) : role == 2 ? sp.Holdout(at, s.facing[i]) : sp.Garrison(at, s.facing[i], s.top[i]);
                if (!e) continue;
                s.man[i] = e; mine.Add(e); Alive++; Placed++;
            }
        }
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
