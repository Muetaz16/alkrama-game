using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// THE STREET'S OWN ANIMALS (owner, 12 Dec 2026, the street-animals brief): a few cats and a stray dog in Benghazi's streets -
// four to six sightings in a mission, never a zoo - at peace in the quiet (sitting on a kerb by the squad, on a barrier
// watching the Corniche, crossing a side street) and, the moment a round is fired near them, a shell lands or an armed
// truck comes up, a startled jump and a flat-out run for the nearest alley, out of sight, gone.
// They are no part of the fight: no collider of any kind (nothing for a round, a man or a truck to meet), on Ignore Raycast,
// no NavMeshObstacle (they carve nothing), never hurt (nothing can hit them). Their bodies and moves come from the owner's
// Meshy models (Tools/blender/prep_street_animals.py: a quadruped skeleton, five takes; Editor/StreetAnimalAssets.cs:
// Resources/Wildlife/<name>.prefab).
// The alarm: StreetAnimals.Alert(where, how far it carries) - from every explosion (CombatFx.Explosion, 45 m), and polled
// here from the shots (the player's: WeaponController.LastShotTime; the enemies' and the squad's: their shot counters, the
// shooter taken as the nearest of them to the animal) and from the armed vehicles (a technical or the BTR within 18 m, or
// firing within 22).
public class StreetAnimals : MonoBehaviour
{
    public static StreetAnimals Instance { get; private set; }
    public static readonly List<StreetAnimal> All = new();
    public static int Spawned, Startled, Fled, Gone, MomentDone;
    public static float CostMs;          // the system's own time a frame (smoothed)
    public static string Info = "";
    public const float ShotReach = 22f, BlastReach = 45f, VehicleReach = 18f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStatics() { Instance = null; All.Clear(); Spawned = Startled = Fled = Gone = MomentDone = 0; CostMs = 0; Info = ""; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void Boot()
    {
        if (Instance || !FindFirstObjectByType<PlayerController>()) return;
        Instance = new GameObject("Street Animals").AddComponent<StreetAnimals>();
    }

    /// <summary>A shot, a blast or a vehicle at <paramref name="at"/>, heard by every animal within <paramref name="reach"/>.</summary>
    public static void Alert(Vector3 at, float reach)
    {
        for (int i = 0; i < All.Count; i++) { var a = All[i]; if (a && a.isActiveAndEnabled && (a.transform.position - at).sqrMagnitude < reach * reach) a.Scare(at); }
        // the moment of the brief's fifth scene: the first big blast near the player sends one out from behind a car
        if (reach >= BlastReach - 0.1f && MomentDone == 0 && Instance && Instance.pc && Vector3.Distance(Instance.pc.transform.position, at) < 35f) Instance.Moment(at);
    }

    PlayerController pc; float placed = -1f; int lastEnemyShots, lastMateShots; float lastPlayerShot;
    readonly System.Diagnostics.Stopwatch sw = new();

    void Start() { pc = FindFirstObjectByType<PlayerController>(); lastEnemyShots = EnemyAI.ShotsFired; lastMateShots = SquadMateAI.CoverShots + SquadMateAI.CqbShots; lastPlayerShot = WeaponController.LastShotTime; }

    void Update()
    {
        sw.Restart();
        if (!pc) pc = FindFirstObjectByType<PlayerController>();
        // laid out once the mission has put the player where he starts (the intro moves him)
        if (placed < 0f && pc && Time.timeSinceLevelLoad > 2.5f && !MissionDirector.IsCinematicActive) { Place(); placed = Time.time; }
        if (All.Count > 0) Listen();
        sw.Stop(); CostMs = Mathf.Lerp(CostMs, (float)sw.Elapsed.TotalMilliseconds, 0.05f);
    }

    void Listen()
    {
        // the player's own shots (only those he fired since the last frame; a suppressed rifle carries 14 m)
        if (WeaponController.LastShotTime > lastPlayerShot + 1e-4f)
        {
            lastPlayerShot = WeaponController.LastShotTime;
            if (pc) Alert(pc.transform.position, Mathf.Min(ShotReach, Mathf.Max(10f, WeaponController.LastShotHeard)));
        }
        int es = EnemyAI.ShotsFired; if (es != lastEnemyShots) { lastEnemyShots = es; ShotsNear(true); }
        int ms = SquadMateAI.CoverShots + SquadMateAI.CqbShots; if (ms != lastMateShots) { lastMateShots = ms; ShotsNear(false); }
        // the armed vehicles: coming up within 18 m, or firing within 22
        foreach (var t in Technical.All)
            if (t && !t.Wrecked) VehicleNear(t.transform.position, t.Firing);
        var btr = BattleSupport.Instance ? BattleSupport.Instance.Btr : null;
        if (btr) VehicleNear(btr.transform.position, true);
    }

    static void ShotsNear(bool enemies)
    {
        // the shooter is not told: each animal takes the nearest of that side to it, if one is near enough to be the one
        foreach (var a in All)
        {
            if (!a || !a.isActiveAndEnabled) continue; var p = a.transform.position; Vector3? best = null; float bd = ShotReach * ShotReach;
            if (enemies) { foreach (var e in EnemyAI.All) if (e && !e.IsDead && e.Alerted) { float d = (e.transform.position - p).sqrMagnitude; if (d < bd) { bd = d; best = e.transform.position; } } }
            else foreach (var m in SquadManager.Mates) if (m) { float d = (m.transform.position - p).sqrMagnitude; if (d < bd) { bd = d; best = m.transform.position; } }
            if (best.HasValue) a.Scare(best.Value);
        }
    }

    static void VehicleNear(Vector3 at, bool firing)
    {
        float r = firing ? ShotReach : VehicleReach;
        foreach (var a in All) if (a && a.isActiveAndEnabled && (a.transform.position - at).sqrMagnitude < r * r) a.Scare(at);
    }

    // ---------------------------------------------------------------- the five scenes
    static GameObject Load(string n) => Resources.Load<GameObject>("Wildlife/" + n);

    void Place()
    {
        var md = MissionDirector.Active;
        Vector3 start = md != null && md.StartGround != Vector3.zero ? md.StartGround : pc.transform.position;
        Vector3 ax = md != null ? md.LighthouseAt - start : pc.transform.forward * 165f; ax.y = 0; if (ax.sqrMagnitude < 1f) ax = Vector3.forward; ax.Normalize();
        var side = Vector3.Cross(Vector3.up, ax); var p0 = pc.transform.position;
        var log = new System.Text.StringBuilder();
        // 1. the squad's cat: on the kerb beside the player where he begins, sitting, watching the men go by
        if (Spot(p0 + ax * 6f, 3f, 8f, out var s1, wantLedge: true)) Make("cat_a", s1, Face(s1, p0), StreetAnimal.Calm.Sit, log, "1 the squad's cat");
        // 2. a cat up on a barrier or a wrecked car along the Corniche, watching the street, 25-45 m on
        if (Perch(start + ax * 35f, 40f, out var s2, out var top)) Make("cat_b", s2, Face(s2, s2 - ax), StreetAnimal.Calm.Sit, log, "2 the cat on the " + top);
        // 3. a cat crossing a side street, from one pavement to the other, 60-90 m on
        if (Spot(start + ax * 72f + side * 6f, 4f, 14f, out var s3a) && Spot(s3a - side * 11f, 2f, 6f, out var s3b))
        {
            var a3 = Make("cat_c", s3a, Face(s3a, s3b), StreetAnimal.Calm.Walk, log, "3 the cat crossing"); if (a3) { a3.route = new[] { s3a, s3b }; a3.walkWhenNear = 40f; }
        }
        // 4. the wary stray: near a wreck or the rubble further on, sniffing about, looking up at every far sound
        if (Spot(start + ax * 110f - side * 5f, 4f, 16f, out var s4) && Spot(s4 + ax * 5f, 2f, 6f, out var s4b))
        {
            var a4 = Make("dog_malinois", s4, Face(s4, s4b), StreetAnimal.Calm.Look, log, "4 the wary stray"); if (a4) { a4.route = new[] { s4, s4b }; a4.walkWhenNear = 0f; }
        }
        Info = log.ToString();
    }

    void Moment(Vector3 blast)
    {
        // 5. out from behind a car at the edge of his sight, away from the smoke: a cat if the squad's cat is gone, or the dog
        MomentDone = 1; var cam = Camera.main; if (!cam || !pc) return;
        var me = pc.transform.position; var fwd = cam.transform.forward; fwd.y = 0; fwd.Normalize();
        for (int k = 0; k < 10; k++)
        {
            float ang = (k % 2 == 0 ? 1 : -1) * (48f + 4f * k); var dir = Quaternion.Euler(0, ang, 0) * fwd;
            if (!Spot(me + dir * (11f + k * 0.7f), 2f, 5f, out var s)) continue;
            if ((s - blast).magnitude < 4f) continue;
            var a = Make(All.Exists(x => x && x.name.StartsWith("cat_a") && x.isActiveAndEnabled) ? "dog_malinois" : "cat_a", s, Face(s, blast), StreetAnimal.Calm.Look, null, "5 the blast's runner");
            if (a) { a.Scare(blast); MomentDone = 2; Info += $"5 the blast's runner at {Vector3.Distance(me, s):F0} m, {ang:F0} deg off his sight\n"; }
            return;
        }
    }

    StreetAnimal Make(string kind, Vector3 at, Quaternion rot, StreetAnimal.Calm calm, System.Text.StringBuilder log, string what)
    {
        var pf = Load(kind); if (!pf) { log?.AppendLine(what + ": no prefab Wildlife/" + kind); return null; }
        var go = Instantiate(pf, at, rot, transform); go.name = kind + " (" + what + ")";
        if (!go.TryGetComponent<StreetAnimal>(out var a)) a = go.AddComponent<StreetAnimal>(); a.calm = calm; a.home = at;
        All.Add(a); Spawned++;
        log?.AppendLine($"{what}: {kind} at {at:F1}");
        return a;
    }

    static Quaternion Face(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return d.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(d) : Quaternion.identity; }

    /// <summary>A walkable point near <paramref name="near"/> (within <paramref name="r"/> .. <paramref name="far"/> of it), on the
    /// ground; with wantLedge, one beside a wall or a kerb (something within 1.2 m to its side).</summary>
    static bool Spot(Vector3 near, float r, float far, out Vector3 at, bool wantLedge = false)
    {
        at = near; Vector3? first = null;
        for (int i = 0; i < 24; i++)
        {
            var c = near + (i == 0 ? Vector3.zero : (Vector3)(Random.insideUnitCircle * Mathf.Lerp(r, far, i / 23f))).Flat();
            if (!NavMesh.SamplePosition(c, out var h, 3f, NavMesh.AllAreas)) continue;
            if (!Ground(h.position, out var g)) continue;
            first ??= g;
            if (!wantLedge) { at = g; return true; }
            for (int k = 0; k < 8; k++)
            {
                var d = Quaternion.Euler(0, k * 45f, 0) * Vector3.forward;
                if (Physics.Raycast(g + Vector3.up * 0.25f, d, 1.2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) { at = g; return true; }
            }
        }
        if (first.HasValue) { at = first.Value; return true; }
        return false;
    }

    /// <summary>The top of a barrier or a wrecked car of the street pack near <paramref name="near"/>: a flat spot on it.</summary>
    static bool Perch(Vector3 near, float r, out Vector3 at, out string what)
    {
        at = near; what = ""; float best = float.MaxValue;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            var n = t.name; if (!n.StartsWith("pack ")) continue;
            bool barrier = n.Contains("barrier"), car = n.Contains("car") || n.Contains("pickup") || n.Contains("van") || n.Contains("bus") || n.Contains("wreck");          // (the pack's names: barrier_a, wreck_cars, pickup, van, bus)
            if (!barrier && !car) continue;
            float d = (t.position - near).Flat().magnitude; if (d > r || d >= best) continue;
            var b = new Bounds(t.position, Vector3.zero); foreach (var rr in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(rr.bounds);
            var c = b.center + Vector3.up * (b.extents.y + 1f);
            if (!Physics.Raycast(c, Vector3.down, out var h, b.size.y + 2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            if (h.normal.y < 0.85f || h.point.y - b.min.y < 0.6f) continue;          // (a flat top, off the ground)
            best = d; at = h.point; what = barrier ? "barrier" : "car";
        }
        return best < float.MaxValue;
    }

    public static bool Ground(Vector3 p, out Vector3 g)
    {
        if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out var h, 2.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) { g = h.point; return true; }
        g = p; return false;
    }
}

static class FlatExt { public static Vector3 Flat(this Vector3 v) { v.y = 0; return v; } }
