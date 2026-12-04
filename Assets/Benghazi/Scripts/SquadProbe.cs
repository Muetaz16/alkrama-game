using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// A probe for the squad (Benghazi.exe -squadprobe): do the three commandos get from the boat to the shore, on to
// the road, and into the fight? It deploys a free assault, keeps the player's own rifle silent, walks him inland
// until the enemy shows himself, and every second writes where each man is, what part of the landing he is in,
// whether he stands on the walkable map, how far he has come and how many rounds he has fired - and counts the
// enemies that fall, none of them to the player. Pictures of the squad are taken from beside them as it goes.
// Results: ../unity_shots_urp/squadprobe.log and squad_*.png. Nothing here runs in a normal game.
public class SquadProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!System.Environment.CommandLine.Contains("-squadprobe") || FindFirstObjectByType<SquadProbe>()) return;
        new GameObject("SquadProbe").AddComponent<SquadProbe>();
    }

    StreamWriter log; string dir;
    readonly Dictionary<SquadMateAI, Transform> flashes = new();
    readonly Dictionary<SquadMateAI, bool> flashWas = new();
    readonly Dictionary<SquadMateAI, int> shots = new();
    readonly Dictionary<SquadMateAI, Vector3> startAt = new();
    readonly HashSet<EnemyAI> seen = new(); readonly HashSet<EnemyAI> fallen = new();

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp"));
        Directory.CreateDirectory(dir);
        log = new StreamWriter(Path.Combine(dir, "squadprobe.log")) { AutoFlush = true };
        yield return new WaitForSecondsRealtime(1.2f);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault;
        Difficulty.Set(Difficulty.Level.Advanced, "squadprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(1.0f);

        var player = FindFirstObjectByType<PlayerController>(); var gun = player ? player.GetComponent<WeaponController>() : null;
        var hp = player ? player.GetComponent<PlayerHealth>() : null; var cam = FindFirstObjectByType<ThirdPersonCamera>();
        if (!player) { log.WriteLine("no player"); Application.Quit(1); yield break; }
        player.externalInput = true; if (gun) gun.externalInput = true; if (cam) cam.externalInput = true; if (hp) hp.invulnerable = true;
        var home = player.transform.position;
        log.WriteLine($"deployed: menu open {GameStart.MenuOpen}, time scale {Time.timeScale}, player at {home:F1}, squad of {SquadManager.Mates.Count}");

        // the boat on her way in and beached, from the angles of the reference photographs (a camera of its own)
        yield return BoatPictures("boat_run", 0.6f);
        float t0 = Time.time; int shotNo = 0; float nextShot = 4f, nextLine = 0f; const float Length = 130f;
        bool beachedShots = false;
        while (Time.time - t0 < Length)
        {
            float t = Time.time - t0;
            // the player: stands for 12 s (the landing), then goes inland for 16 s, then stays where he is
            player.moveInput = t > 12f && t < 28f ? new Vector2(0, 1) : Vector2.zero;
            // if the enemy keeps out of sight, the player goes and finds him: towards the nearest one, to within 22 m
            if (t > 40f)
            {
                var foe = Nearest(player.transform.position);
                if (foe)
                {
                    var d = foe.transform.position - player.transform.position; d.y = 0;
                    if (cam) cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    player.moveInput = d.magnitude > 22f ? new Vector2(0, 1) : Vector2.zero;
                }
            }
            if (t >= nextLine) { nextLine += t < 30f ? 1f : 2f; Line(t, player, home); }
            if (!beachedShots && SquadManager.Instance && SquadManager.Instance.BoatLanded) { beachedShots = true; yield return BoatPictures("boat_beached", 0f); }
            if (t >= nextShot && shotNo < 9) { nextShot += shotNo < 4 ? 6f : 14f; yield return Picture($"squad_{shotNo++}.png", player); }
            yield return null;
        }
        // the verdict
        var mates = SquadManager.Mates.Where(m => m).ToList();
        int ashore = mates.Count(m => m.Insertion == SquadMateAI.InsertPhase.ActiveCombat), onMap = mates.Count(OnMap);
        int fired = mates.Count(m => shots.TryGetValue(m, out int s) && s > 0);
        log.WriteLine($"SUMMARY: squad {mates.Count}; in active combat {ashore}; standing on the walkable map {onMap}; men who fired {fired}; rounds fired {shots.Values.Sum()}; " +
                      $"enemies seen {seen.Count}, fallen {fallen.Count} (player kills {(hp ? hp.Kills : -1)}, so the rest are the squad's); enemy rounds {EnemyAI.ShotsFired}, of them at the squad {EnemyAI.MateShots} with {EnemyAI.MateHits} hits; squad health {string.Join("/", mates.Select(m => m.Health.ToString("F0")))}; men down {mates.Count(m => m.IsDown)}");
        log.Close();
        Application.Quit(0);
    }

    IEnumerator BoatPictures(string tag, float wait)
    {
        if (wait > 0) yield return new WaitForSecondsRealtime(wait);
        var boat = SquadManager.Instance ? SquadManager.Instance.AssaultBoat : null;
        var main = Camera.main;
        if (!boat || !main) { log.WriteLine($"{tag}: no boat"); yield break; }
        var cam = new GameObject("boat probe cam").AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false; cam.fieldOfView = 40;
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.aspect = 1280f / 720f;
        var views = new (string n, Vector3 eye, Vector3 at)[]
        {
            ("photo", new Vector3(7.5f, 4.2f, 5.0f), new Vector3(0, 0.6f, 0.2f)),
            ("port", new Vector3(-7.5f, 3.0f, 3.5f), new Vector3(0, 0.6f, 0.2f)),
            ("side", new Vector3(10f, 1.5f, 0f), new Vector3(0, 0.6f, 0)),
            ("stern", new Vector3(-4f, 2.6f, -9f), new Vector3(0, 0.6f, 0)),
        };
        foreach (var v in views)
        {
            cam.transform.position = boat.TransformPoint(v.eye); cam.transform.LookAt(boat.TransformPoint(v.at));
            yield return new WaitForEndOfFrame();
            cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, $"{tag}_{v.n}.png"), tex.EncodeToPNG()); Destroy(tex);
        }
        log.WriteLine($"{tag}: boat at {boat.position:F2}, pitch/roll {boat.eulerAngles.x:F1}/{boat.eulerAngles.z:F1}");
        cam.targetTexture = null; Destroy(rt); Destroy(cam.gameObject);
    }

    static EnemyAI Nearest(Vector3 from)
    {
        EnemyAI best = null; float bd = 1e9f;
        foreach (var e in EnemyAI.All) { if (!e || e.IsDead) continue; float d = (e.transform.position - from).sqrMagnitude; if (d < bd) { bd = d; best = e; } }
        return best;
    }
    static bool Clear(Vector3 a, Vector3 b) => !Physics.Linecast(a + Vector3.up * 1.5f, b + Vector3.up * 1.3f, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || (h.point - b).sqrMagnitude < 2.5f;

    static bool OnMap(SquadMateAI m) { var a = m.GetComponent<NavMeshAgent>(); return a && a.enabled && a.isOnNavMesh; }

    void Update()
    {
        // a round fired shows as the man's muzzle flash coming on
        foreach (var m in SquadManager.Mates)
        {
            if (!m) continue;
            if (!flashes.TryGetValue(m, out var f) || !f)
            {
                f = m.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "SquadFlash");
                flashes[m] = f; flashWas[m] = false; if (!shots.ContainsKey(m)) shots[m] = 0; if (!startAt.ContainsKey(m)) startAt[m] = m.transform.position;
            }
            bool on = f && f.gameObject.activeSelf;
            if (on && !flashWas[m]) shots[m]++;
            flashWas[m] = on;
        }
        foreach (var e in EnemyAI.All) if (e) { seen.Add(e); if (e.IsDead) fallen.Add(e); }
    }

    void Line(float t, PlayerController player, Vector3 home)
    {
        var sb = new System.Text.StringBuilder($"{t,5:F0} s  player {Vector3.Distance(player.transform.position, home),4:F0} m from the start, enemies alive {EnemyAI.All.Count(e => e && !e.IsDead)}, fallen {fallen.Count}, boat landed {(SquadManager.Instance ? SquadManager.Instance.BoatLanded : false)}, enemy rounds {EnemyAI.ShotsFired} (at the squad {EnemyAI.MateShots}, hits {EnemyAI.MateHits})");
        var foe = Nearest(player.transform.position);
        if (foe) sb.Append($", nearest enemy {Vector3.Distance(foe.transform.position, player.transform.position):F0} m (clear line to the player {Clear(foe.transform.position, player.transform.position)}, to a squad man {SquadManager.Mates.Any(m => m && Clear(foe.transform.position, m.transform.position))})");
        sb.Append($"; fire gate: blocked {EnemyAI.BlockedWallShots}, clear {EnemyAI.VerifiedClearShots}; enemies:");
        foreach (var e in EnemyAI.All.Where(x => x && !x.IsDead).OrderBy(x => (x.transform.position - player.transform.position).sqrMagnitude).Take(4))
            sb.Append($" [{e.Mode} {Vector3.Distance(e.transform.position, player.transform.position):F0} m sees {e.SeesPlayer} alerted {e.Alerted} holding {e.Holding} posted {e.Posted}]");
        sb.Append(" |");
        int i = 0;
        foreach (var m in SquadManager.Mates)
        {
            if (!m) { sb.Append($" [{i++}] gone |"); continue; }
            var p = m.transform.position; shots.TryGetValue(m, out int s); startAt.TryGetValue(m, out var from);
            sb.Append($" [{i++}] {m.Insertion}, y {p.y:F1}, {Vector3.Distance(p, player.transform.position):F0} m from the player, moved {Vector3.Distance(p, from):F0} m, on map {OnMap(m)}, rounds {s}, health {m.Health:F0}{(m.IsDown ? " DOWN" : "")} |");
        }
        log.WriteLine(sb.ToString());
    }

    // the squad seen from beside it: a camera of its own, so the player's view is left alone
    IEnumerator Picture(string file, PlayerController player)
    {
        yield return new WaitForEndOfFrame();
        var mates = SquadManager.Mates.Where(m => m).ToList(); if (mates.Count == 0 || !Camera.main) yield break;
        Vector3 mid = Vector3.zero; foreach (var m in mates) mid += m.transform.position; mid /= mates.Count;
        float spread = mates.Max(m => Vector3.Distance(m.transform.position, mid));
        var away = mid - player.transform.position; away.y = 0; if (away.sqrMagnitude < 1f) away = player.transform.forward; away.Normalize();
        var side = Vector3.Cross(Vector3.up, away);
        var go = new GameObject("Squad camera"); var c = go.AddComponent<Camera>(); RenderTexture rt = null; Texture2D tex = null;
        try
        {
            c.CopyFrom(Camera.main); c.fieldOfView = 50f; c.nearClipPlane = 0.1f; c.enabled = false;
            float back = Mathf.Clamp(spread * 1.6f + 7f, 8f, 30f);
            go.transform.position = mid + side * back * 0.75f - away * back * 0.45f + Vector3.up * Mathf.Max(3f, back * 0.35f);
            go.transform.rotation = Quaternion.LookRotation(mid + Vector3.up * 1f - go.transform.position);
            rt = new RenderTexture(1280, 720, 24); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
            log.WriteLine($"      picture {file}: squad centre {mid:F1}, spread {spread:F1} m");
        }
        finally { RenderTexture.active = null; if (rt) rt.Release(); if (tex) Destroy(tex); Destroy(go); }
    }
}
