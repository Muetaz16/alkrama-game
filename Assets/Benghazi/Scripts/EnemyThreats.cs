using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// What the enemy fights with, beyond riflemen:
//   machine gunners  long bursts that keep your head down
//   snipers          on the roofs and balconies: one aimed round at long range, and it hurts
//   RPG men          a rocket at you when they have the line; it bursts where it lands
//   car bombs        a car driven at you down the street: stop it with fire before it reaches you, or run
//   land mines       laid in the streets ahead of you. The squad sees them first and calls them on the radio;
//                    a called mine shows a red marker: go round it, or set it off with a round from a distance
// It sits on the enemy spawner's object (the spawner adds it), one per scene. It does nothing in the automated
// play-test (-autotest), whose sections measure other things; Benghazi.exe -threatprobe exercises all of it and
// writes ../unity_shots_urp/threatprobe.log and threat_*.png.
public class EnemyThreats : MonoBehaviour
{
    public enum Role { Rifle, MachineGun, Sniper, Rpg }
    public static int MachineGunners, Snipers, RpgMen, RocketsFired, MinesLaid, MinesCalled, MinesBlown, CarBombsSent, CarBombsBlown, CarBombsStopped;
    public static EnemyThreats Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { MachineGunners = Snipers = RpgMen = RocketsFired = MinesLaid = MinesCalled = MinesBlown = CarBombsSent = CarBombsBlown = CarBombsStopped = 0; Instance = null; }

    EnemySpawner sp; Transform player; PlayerHealth ph; PlayerController pc;
    readonly Dictionary<EnemyAI, Role> roles = new();
    readonly Dictionary<EnemyAI, float> nextRocket = new(), unseen = new(); public static int Pushed;
    readonly List<Mine> mines = new();
    CarBomb car; float nextCar, nextMine, nextRadio; bool off, probe;
    int Level => (int)Difficulty.Current;                      // 0 beginner .. 3 "you will not survive"

    void Awake()
    {
        Instance = this; sp = GetComponent<EnemySpawner>();
        string cl = System.Environment.CommandLine;
        off = cl.Contains("-autotest") || cl.Contains("-fullplaytest") || cl.Contains("-squadprobe");
        probe = cl.Contains("-threatprobe");
    }

    void Start()
    {
        pc = FindFirstObjectByType<PlayerController>(); if (pc) { player = pc.transform; ph = pc.GetComponent<PlayerHealth>(); }
        nextCar = Time.time + 50f; nextMine = Time.time + 4f;
        if (probe) StartCoroutine(Probe());
    }

    void Update()
    {
        if (off || !player || !sp || !Difficulty.Chosen || GameStart.MenuOpen || (ph && ph.Dead)) return;
        float now = Time.time;
        Roles(now);
        if (sp.Quiet) return;                                  // the landing is still quiet: nothing is thrown at you yet
        if (now >= nextMine) { nextMine = now + 3f; LayMines(); }
        Mines(now);
        if (!car && now >= nextCar && sp.Where != EnemySpawner.Ground.Inside)
        {
            nextCar = now + Mathf.Lerp(95f, 45f, Level / 3f) * Random.Range(0.8f, 1.25f);
            SendCarBomb();
        }
    }

    // ---------- who carries what ----------
    void Roles(float now)
    {
        foreach (var e in EnemyAI.All)
        {
            if (!e || e.IsDead) continue;
            if (!roles.TryGetValue(e, out var r))
            {
                // on a roof or a balcony: one in two is a sniper. On the ground: machine gunners and RPG men among the rifles,
                // more of them the harder the level
                float x = Random.value; float heavy = Mathf.Lerp(0.3f, 0.55f, Level / 3f);
                r = e.Posted ? (x < 0.5f ? Role.Sniper : x < 0.75f ? Role.MachineGun : Role.Rifle)
                             : (x < heavy * 0.6f ? Role.MachineGun : x < heavy ? Role.Rpg : Role.Rifle);
                roles[e] = r; Equip(e, r);
                if (r == Role.Rpg) nextRocket[e] = now + Random.Range(3f, 7f);
            }
            // Nobody sits out the battle behind a wall: a man on the ground who has not had you in his sights for
            // a while leaves his cover and comes to where he can shoot (men on roofs stay where they are)
            if (e.SeesPlayer || !unseen.ContainsKey(e)) unseen[e] = now;
            else if (!sp.Quiet && !e.Posted && !e.Entering && now - unseen[e] > 9f)
            {
                unseen[e] = now - 3f; Pushed++;
                e.Release(0f); e.Hunt(player.position);
            }
            if (r == Role.Rpg && now >= nextRocket[e] && e.SeesPlayer)
            {
                float d = Vector3.Distance(e.transform.position, player.position);
                if (d > 16f && d < 120f) { nextRocket[e] = now + Random.Range(9f, 15f) * Mathf.Lerp(1.3f, 0.8f, Level / 3f); Rocket(e); }
            }
        }
        if (roles.Count > 64) foreach (var k in roles.Keys.Where(k => !k).ToList()) { roles.Remove(k); nextRocket.Remove(k); unseen.Remove(k); }
    }

    public Role RoleOf(EnemyAI e) => e && roles.TryGetValue(e, out var r) ? r : Role.Rifle;

    static void Equip(EnemyAI e, Role r)
    {
        if (r == Role.MachineGun)
        {
            // a belt-fed gun: long bursts, short pauses, not very exact
            MachineGunners++; e.roleBurst = 6; e.roleTempo = 0.6f; e.roleAccuracy = 0.8f; e.roleDamage = 1.15f; e.LongRange(85f);
        }
        else if (r == Role.Sniper)
        {
            // one aimed round, a long way off; then he works the bolt and looks for you again
            Snipers++; e.roleSingle = true; e.roleTempo = 3.2f; e.roleAccuracy = 3.2f; e.roleDamage = 3.2f; e.LongRange(170f);
        }
        else if (r == Role.Rpg)
        {
            RpgMen++; e.roleTempo = 1.3f;
            // the launcher slung across his back, so you can tell him from the others
            var anim = e.GetComponentInChildren<Animator>(); var chest = anim ? anim.GetBoneTransform(HumanBodyBones.Chest) : null;
            if (chest)
            {
                var tube = Prim(PrimitiveType.Cylinder, "RPG tube", chest, new Color(0.2f, 0.24f, 0.15f));
                tube.localPosition = new Vector3(0f, 0.08f, -0.17f); tube.localRotation = Quaternion.Euler(0f, 0f, 62f); tube.localScale = new Vector3(0.07f, 0.48f, 0.07f) / Mathf.Max(0.01f, chest.lossyScale.x);
                var head = Prim(PrimitiveType.Sphere, "warhead", tube, new Color(0.16f, 0.2f, 0.12f));
                head.localPosition = new Vector3(0f, 1.15f, 0f); head.localScale = new Vector3(1.7f, 0.42f, 1.7f);
            }
        }
    }

    static Transform Prim(PrimitiveType type, string name, Transform parent, Color c)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name; var col = go.GetComponent<Collider>(); if (col) Destroy(col);
        go.transform.SetParent(parent, false); go.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit(name, c, 0.2f, 0.25f);
        return go.transform;
    }

    // ---------- rockets ----------
    void Rocket(EnemyAI e)
    {
        var from = e.transform.position + Vector3.up * 1.5f + e.transform.forward * 0.5f;
        // aimed at the ground at your feet, and not very well: a rocket is an area weapon
        var at = player.position + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * Mathf.Lerp(4.5f, 2f, Level / 3f);
        var dir = (at + Vector3.up * 0.4f - from).normalized;
        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule); go.name = "Enemy rocket"; go.layer = 2; Destroy(go.GetComponent<Collider>());
        go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir) * Quaternion.Euler(90, 0, 0)); go.transform.localScale = new Vector3(0.08f, 0.3f, 0.08f);
        go.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("Rocket", new Color(0.24f, 0.29f, 0.18f), 0.3f, 0.35f);
        go.AddComponent<EnemyRocket>().Init(dir, e.transform);
        RocketsFired++;
        CombatAudio.Shot(1, from, false); CombatFx.Muzzle(from, dir, true, false);
        Radio(Loc.T("آر بي جي! انبطح!", "RPG! Get down!"), 4f);
    }

    // a blast: hurts you, your squad and anyone of theirs who is too close; marks the cars round it
    public static void Blast(Vector3 p, float radius, float atCentre, float atEdge, Transform spare = null)
    {
        CombatFx.Explosion(p); CombatAudio.Explosion(p);
        var inst = Instance; var pl = inst ? inst.player : null;
        if (pl)
        {
            float d = Vector3.Distance(pl.position + Vector3.up * 0.9f, p);
            CombatFx.Shake(Mathf.Lerp(2.2f, 0.3f, d / (radius * 3f)), 0.6f);
            // a wall between you and it takes most of it
            if (d < radius && inst.ph)
            {
                bool wall = Physics.Linecast(p + Vector3.up * 0.6f, pl.position + Vector3.up * 1.2f, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !h.collider.transform.IsChildOf(pl);
                inst.ph.Damage(Mathf.Lerp(atCentre, atEdge, d / radius) * (wall ? 0.25f : 1f), p);
            }
        }
        foreach (var m in SquadManager.Mates) if (m && !m.IsDown) { float d = Vector3.Distance(m.transform.position, p); if (d < radius) m.TakeDamage(Mathf.Lerp(atCentre, atEdge, d / radius) * 0.6f); }
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
        {
            var e = EnemyAI.All[i]; if (!e || e.IsDead || (spare && e.transform == spare)) continue;
            float d = Vector3.Distance(e.transform.position, p);
            if (d < radius * 0.8f) e.Hit(Mathf.Lerp(atCentre * 1.5f, atEdge, d / (radius * 0.8f)), e.transform.position + Vector3.up, (e.transform.position - p).normalized);
        }
        foreach (var col in Physics.OverlapSphere(p, radius * 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (col.name == "Body collider" || col.name.StartsWith("Pane "))
            {
                var dir = (col.bounds.center - p).normalized; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.up;
                if (Physics.Raycast(p + Vector3.up * 0.4f, dir, out var ch, radius)) CarDamage.Hit(ch, dir, true);
            }
    }

    // ---------- the radio ----------
    void Radio(string text, float gap)
    {
        if (Time.time < nextRadio) return;
        nextRadio = Time.time + gap;
        var lead = SquadManager.Instance ? SquadManager.Instance.GetLeadSpeaker() : null;
        TacticalHud.PostRadio(lead != null ? lead.DisplayName : Loc.T("فرقة المغاوير", "COMMANDO TEAM"), text, lead != null ? lead.Profile.voicePitch : 1f);
    }

    static string Side(Transform me, Vector3 at)
    {
        var d = at - me.position; d.y = 0; var f = me.forward; f.y = 0;
        float a = Vector3.SignedAngle(f, d, Vector3.up);
        return Mathf.Abs(a) < 30f ? Loc.T("أمامك", "ahead of you") : Mathf.Abs(a) > 150f ? Loc.T("خلفك", "behind you") : a > 0 ? Loc.T("عن يمينك", "on your right") : Loc.T("عن يسارك", "on your left");
    }

    // ---------- mines ----------
    class Mine { public GameObject go; public Vector3 at; public bool called; public Light lamp; }

    void LayMines()
    {
        mines.RemoveAll(m => !m.go);
        // old ones far behind you are lifted, so there are always some ahead
        foreach (var m in mines.ToList()) if (Vector3.Distance(m.at, player.position) > 140f) { Destroy(m.go); mines.Remove(m); }
        if (mines.Count >= 3 + Level || sp.spots == null || sp.spots.Length == 0) return;
        var cam = Camera.main; var fwd = player.forward; fwd.y = 0;
        for (int tries = 0; tries < 24; tries++)
        {
            var s = sp.spots[Random.Range(0, sp.spots.Length)] + new Vector3(Random.Range(-2.5f, 2.5f), 0f, Random.Range(-2.5f, 2.5f));
            var d = s - player.position; d.y = 0; float dist = d.magnitude;
            if (dist < 24f || dist > 85f || Vector3.Dot(d.normalized, fwd) < -0.2f) continue;          // ahead of you or to the sides, never under your feet
            if (mines.Any(m => Vector3.Distance(m.at, s) < 14f)) continue;
            if (!Physics.Raycast(s + Vector3.up * 3f, Vector3.down, out var g, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || g.normal.y < 0.9f) continue;
            if (!NavMesh.SamplePosition(g.point, out _, 1.2f, NavMesh.AllAreas)) continue;               // on ground you can walk on
            // not laid in front of your eyes
            if (cam && !Physics.Linecast(cam.transform.position, g.point + Vector3.up * 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && Vector3.Angle(cam.transform.forward, g.point - cam.transform.position) < 50f) continue;
            Lay(g.point); return;
        }
    }

    Mine Lay(Vector3 at)
    {
        // an anti-tank mine pressed into the road: a flat disc, its pressure plate just proud of the dust
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); go.name = "Land mine";
        go.transform.position = at + Vector3.up * 0.012f; go.transform.localScale = new Vector3(0.3f, 0.03f, 0.3f);
        go.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("Mine", new Color(0.23f, 0.25f, 0.16f), 0.1f, 0.2f);
        var plate = Prim(PrimitiveType.Cylinder, "plate", go.transform, new Color(0.12f, 0.13f, 0.1f));
        plate.localPosition = new Vector3(0f, 0.9f, 0f); plate.localScale = new Vector3(0.42f, 0.5f, 0.42f);
        var m = new Mine { go = go, at = at };
        var dm = go.AddComponent<Damageable>(); dm.health = 1f; dm.fallsOver = false; dm.onHit = _ => Blow(m, true);
        mines.Add(m); MinesLaid++;
        return m;
    }

    void Mines(float now)
    {
        for (int i = mines.Count - 1; i >= 0; i--)
        {
            var m = mines[i]; if (!m.go) { mines.RemoveAt(i); continue; }
            var d = m.at - player.position; float up = Mathf.Abs(d.y); d.y = 0; float dist = d.magnitude;
            if (dist < 1.05f && up < 1.2f) { Blow(m, false); continue; }
            // the squad sees it: called on the radio, and marked so you can find it
            if (!m.called && dist < 17f && SquadManager.Mates.Any(s => s && !s.IsDown)
                && !Physics.Linecast(player.position + Vector3.up * 1.5f, m.at + Vector3.up * 0.3f, Physics.DefaultRaycastLayers & ~(1 << m.go.layer), QueryTriggerInteraction.Ignore))
            {
                m.called = true; MinesCalled++;
                nextRadio = 0;                                  // a mine is always called, whatever else was just said
                Radio(Loc.T($"انتبه! لغم أرضي {Side(player, m.at)} على بُعد {dist:F0} مترًا — تجنّبه أو فجّره بالرصاص!", $"Watch it! Land mine {Side(player, m.at)}, {dist:F0} metres — go round it or shoot it!"), 5f);
                var mark = Prim(PrimitiveType.Sphere, "mine marker", m.go.transform, new Color(0.9f, 0.08f, 0.05f));
                mark.position = m.at + Vector3.up * 0.16f; mark.localScale = new Vector3(0.3f, 3f, 0.3f);
                var mr = mark.GetComponent<MeshRenderer>(); mr.material.EnableKeyword("_EMISSION"); mr.material.SetColor("_EmissionColor", new Color(3f, 0.2f, 0.1f));
                var lg = new GameObject("mine light"); lg.transform.SetParent(m.go.transform, false); lg.transform.position = m.at + Vector3.up * 0.35f;
                m.lamp = lg.AddComponent<Light>(); m.lamp.type = LightType.Point; m.lamp.color = new Color(1f, 0.15f, 0.08f); m.lamp.range = 3.5f; m.lamp.shadows = LightShadows.None;
            }
            if (m.lamp) m.lamp.intensity = Rp.Light(900f, 2.5f) * (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(now * 5f)));
        }
    }

    void Blow(Mine m, bool shot)
    {
        if (!m.go) return;
        var p = m.at; Destroy(m.go); m.go = null; MinesBlown++;
        Blast(p + Vector3.up * 0.2f, 7.5f, Mathf.Lerp(60f, 95f, Level / 3f), 8f);
        if (shot) Radio(Loc.T("تم تفجير اللغم. الطريق سالك!", "Mine destroyed. Lane is clear!"), 3f);
    }

    // ---------- car bombs ----------
    public bool SendCarBomb()
    {
        // one of the cars of this street, started up out of your sight and driven at you
        var cars = FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Where(l => l.transform.parent && l.transform.parent.name == "Cars" && !l.name.Contains("burnt") && !l.GetComponent<CarBomb>()).ToList();
        if (cars.Count == 0 || sp.spots == null) return false;
        var cam = Camera.main;
        for (int tries = 0; tries < 40; tries++)
        {
            var s = sp.spots[Random.Range(0, sp.spots.Length)]; float dist = Vector3.Distance(s, player.position);
            if (dist < 55f || dist > 120f || !NavMesh.SamplePosition(s, out var nh, 3f, NavMesh.AllAreas)) continue;
            if (cam && !Physics.Linecast(cam.transform.position, nh.position + Vector3.up * 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(nh.position, player.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            var src = cars[Random.Range(0, cars.Count)];
            var carrier = new GameObject("Car bomb"); carrier.transform.position = nh.position;
            carrier.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - nh.position, Vector3.up).normalized);
            var body = Instantiate(src.gameObject, carrier.transform); body.name = src.name;
            body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;
            car = carrier.AddComponent<CarBomb>(); car.Init(this, player, body, Mathf.Lerp(8.5f, 12.5f, Level / 3f));
            CarBombsSent++;
            nextRadio = 0;
            Radio(Loc.T($"سيارة مفخخة تندفع نحوك {Side(player, nh.position)}! أوقفها بالنار أو ابتعد عن طريقها!", $"Car bomb coming at you {Side(player, nh.position)}! Stop it with fire or get out of its way!"), 6f);
            return true;
        }
        return false;
    }

    public void CarBombDone(bool stopped) { if (stopped) { CarBombsStopped++; Radio(Loc.T("تم إيقاف السيارة المفخخة!", "Car bomb stopped!"), 3f); } else CarBombsBlown++; }

    // ---------- the probe ----------
    IEnumerator Probe()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        var log = new StreamWriter(Path.Combine(dir, "threatprobe.log")) { AutoFlush = true };
        yield return new WaitForSecondsRealtime(1.2f);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Expert, "threatprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(1.0f);
        var gun = pc.GetComponent<WeaponController>(); var cam = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (gun) gun.externalInput = true; if (cam) cam.externalInput = true; ph.invulnerable = true;
        float t0 = Time.time, nextLine = 0; int shot = 0; bool mineTest = false, carTest = false; Mine test = null; float hp0 = ph.Health;
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, name)); yield return null; }
        while (Time.time - t0 < 150f)
        {
            float t = Time.time - t0;
            pc.moveInput = t > 10f && t < 30f ? new Vector2(0, 1) : Vector2.zero;
            // a mine straight ahead: the squad must call it, then walk on to it
            if (!mineTest && t > 34f)
            {
                mineTest = true; var a = player.position + player.forward * 13f;
                if (Physics.Raycast(a + Vector3.up * 3f, Vector3.down, out var g, 8f)) test = Lay(g.point);
                log.WriteLine($"{t,5:F0} s  test mine laid 13 m ahead: {(test != null)}");
            }
            if (test != null && test.called && test.go && t > 38f && t < 60f)
            {
                if (shot == 0) { shot = 1; yield return Shot("threat_mine_called.png"); }
                var d = test.at - player.position; d.y = 0; if (cam) cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; pc.moveInput = new Vector2(0, 1);
            }
            if (!carTest && t > 62f) { carTest = true; if (car) { Destroy(car.gameObject); car = null; } bool ok = SendCarBomb(); log.WriteLine($"{t,5:F0} s  car bomb sent: {ok}"); }
            if (carTest && car && shot < 2 && Vector3.Distance(car.transform.position, player.position) < 28f)
            {
                var d = car.transform.position - player.position; d.y = 0; if (cam) cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                yield return null; shot = 2; yield return Shot("threat_car_bomb.png");
            }
            if (t >= nextLine)
            {
                nextLine += 5f; EnemyAI.DebugSight = true;
                foreach (var e in EnemyAI.All.Where(x => x && !x.IsDead).OrderBy(x => (x.transform.position - player.position).sqrMagnitude).Take(3)) log.WriteLine($"         {RoleOf(e)} {e.Mode}: {e.SightDebug}");
                log.WriteLine($"{t,5:F0} s  {sp.StateLabel}, wave {sp.Wave}, alive {EnemyAI.All.Count(e => e && !e.IsDead)} | machine gunners {MachineGunners}, snipers {Snipers}, RPG men {RpgMen}, rockets {RocketsFired} | mines laid {MinesLaid}, called {MinesCalled}, blown {MinesBlown} | car bombs sent {CarBombsSent}, blown {CarBombsBlown}, stopped {CarBombsStopped}{(car ? $", one {Vector3.Distance(car.transform.position, player.position):F0} m away" : "")} | enemy rounds {EnemyAI.ShotsFired}, sent forward {Pushed}, player health {ph.Health:F0}");
            }
            yield return null;
        }
        yield return Shot("threat_end.png");
        log.WriteLine($"SUMMARY: waves {sp.Wave}; machine gunners {MachineGunners}, snipers {Snipers}, RPG men {RpgMen}, rockets fired {RocketsFired}; mines laid {MinesLaid}, called on the radio {MinesCalled}, blown {MinesBlown}; car bombs sent {CarBombsSent}, blown {CarBombsBlown}, stopped {CarBombsStopped}; enemy rounds {EnemyAI.ShotsFired}");
        log.Close(); Application.Quit(0);
    }
}

// a rocket from an RPG man: flies fast and nearly flat, trails smoke, bursts where it lands
public class EnemyRocket : MonoBehaviour
{
    Vector3 vel; Transform owner; float life = 4f;
    public void Init(Vector3 dir, Transform shooter) { vel = dir.normalized * 62f; owner = shooter; }

    void Update()
    {
        float dt = Time.deltaTime; life -= dt; vel += Vector3.down * 3f * dt;
        var step = vel * dt;
        if (Physics.Raycast(transform.position, vel.normalized, out var h, step.magnitude + 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && (!owner || !h.collider.transform.IsChildOf(owner)))
        { EnemyThreats.Blast(h.point, 7f, 75f, 8f, owner); Destroy(gameObject); return; }
        transform.position += step; transform.rotation = Quaternion.LookRotation(vel) * Quaternion.Euler(90, 0, 0);
        CombatFx.Tracer(transform.position - vel.normalized * 1.6f, transform.position, false, true);
        if (life <= 0f) { EnemyThreats.Blast(transform.position, 7f, 75f, 8f, owner); Destroy(gameObject); }
    }
}

// A car packed with explosive, driven at the player. It takes the road (the walkable map), speeds up on the
// straight, and goes off when it reaches him - or when enough rounds have gone into it, wherever it then is.
public class CarBomb : MonoBehaviour
{
    EnemyThreats owner; Transform player; NavMeshAgent agent; Damageable hp; float nextPath, born; bool done;

    public void Init(EnemyThreats o, Transform p, GameObject body, float speed)
    {
        owner = o; player = p; born = Time.time;
        var fire = body.GetComponent<CarFire>(); if (fire) Destroy(fire);
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 1.0f; agent.height = 1.6f; agent.speed = speed; agent.acceleration = 7f; agent.angularSpeed = 110f; agent.stoppingDistance = 0f; agent.autoBraking = false;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        hp = gameObject.AddComponent<Damageable>(); hp.health = 260f; hp.fallsOver = false; hp.onHit = _ => { if (hp.health <= 0) Blow(true); };
    }

    void Update()
    {
        if (done || !player) return;
        if (Time.time >= nextPath && agent.isOnNavMesh) { nextPath = Time.time + 0.3f; agent.SetDestination(player.position); }
        var d = player.position - transform.position; d.y = 0;
        if (d.magnitude < 5.5f) Blow(false);
        else if (Time.time - born > 70f) Blow(false);           // lost its way: it does not wander the district for ever
    }

    void Blow(bool stopped)
    {
        if (done) return; done = true;
        var p = transform.position + Vector3.up * 0.8f;
        EnemyThreats.Blast(p, 15f, 150f, 12f);
        EnemyThreats.Blast(p + transform.forward * 1.5f + Vector3.up, 6f, 0f, 0f);         // a second fireball: fuel
        if (owner) owner.CarBombDone(stopped);
        // what is left of it: a blackened shell, burning
        if (agent) Destroy(agent);
        foreach (var r in GetComponentsInChildren<Renderer>()) foreach (var m in r.materials) Rp.Color(m, new Color(0.07f, 0.06f, 0.055f));
        foreach (Transform t in GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Pane ")) t.gameObject.SetActive(false);
        var body = transform.childCount > 0 ? transform.GetChild(0).gameObject : gameObject;
        if (!body.GetComponent<CarFire>()) body.AddComponent<CarFire>();
        Destroy(hp); Destroy(this);
    }
}
