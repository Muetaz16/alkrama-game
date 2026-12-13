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
    public static int MachineGunners, Snipers, RpgMen, RocketsFired, MinesLaid, MinesCalled, MinesBlown, CarBombsSent, CarBombsBlown, CarBombsStopped, TechnicalsSent, TechnicalsDestroyed, TechnicalRounds, TechnicalPauses, Garrisoned;
    public static EnemyThreats Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { StageCarBombs = 0; AlleyStreetTime = 0; CalledTechnicals = CalledRiders = 0; FightAt = -1; MachineGunners = Snipers = RpgMen = RocketsFired = MinesLaid = MinesCalled = MinesBlown = AlleyWaves = AlleyWaveMen = AlleyWaveHeld = AlleyWaveNoRoom = CarBombsSent = CarBombsBlown = CarBombsStopped = TechnicalsSent = TechnicalsDestroyed = TechnicalRounds = TechnicalPauses = GunnersKilled = Garrisoned = Pushed = TechnicalsTaken = 0; Instance = null; kindBag.Clear(); lastKind = null; ForceKind = null; sportPrefab = null; }

    EnemySpawner sp; Transform player; PlayerHealth ph; PlayerController pc;
    readonly Dictionary<EnemyAI, Role> roles = new();
    readonly Dictionary<EnemyAI, float> nextRocket = new(), unseen = new(), rocketLag = new(); public static int Pushed;
    readonly List<Mine> mines = new();
    CarBomb car; float nextCar, nextMine, nextRadio, nextTech, nextGarrison, fightAt = -1; bool off, probe; readonly List<Technical> techs = new();
    // A mission has at most five vehicles to destroy, whatever the level and however long it lasts.
    // Car bombs (owner's rule): out on the open Corniche, before the streets, there is ONE - and at the beginner level
    // that is the only one. At the advanced levels two to four more come, later (never at the start), in the open
    // ground or in the streets and alleys: 2 more at level 1, 3 at level 2, 4 at level 3.
    public const int MaxTechnicals = 5, MaxCarBombs = 5;
    public static int CarBombsPlanned => 1 + ExtraCarBombs((int)Difficulty.Current);
    public static int ExtraCarBombs(int level) => level <= 0 ? 0 : Mathf.Clamp(level + 1, 2, 4);
    public const int MaxCarBombsPerStage = 2; public static int StageCarBombs; int bombStage = -1;
    public static float FightAt = -1;                          // when the shooting started (the quiet start / the infiltration over)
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
        nextCar = float.MaxValue; nextMine = Time.time + 4f; nextTech = Time.time + 30f;
        if (probe) StartCoroutine(Probe());
    }

    void Update()
    {
        if (off || !player || !sp || !Difficulty.Chosen || GameStart.MenuOpen || (ph && ph.Dead)) return;
        float now = Time.time;
        Roles(now);
        if (sp.Quiet || MissionDirector.Infiltrating) return;  // the landing is still quiet / he is still creeping up: nothing is thrown at you yet
        if (fightAt < 0)
        {
            // the shooting has started: the first car bomb comes a while into the fight on the open Corniche
            fightAt = FightAt = now; nextCar = now + Random.Range(35f, 60f) * (probe ? 0.1f : 1f);
            nextTech = Mathf.Max(nextTech, now + 30f);
            Debug.Log($"[threats] the fight is on: car bombs this mission {CarBombsPlanned} (one on the open Corniche{(CarBombsPlanned > 1 ? $", {CarBombsPlanned - 1} later in the open or the streets" : ", no more")})");
        }
        // mines are laid in the streets and alleys, not on the open seafront
        if (now >= nextMine) { nextMine = now + 3f; if (sp.Where == EnemySpawner.Ground.Street) LayMines(); }
        // (the opening is the first line's alone; from the heavy battle on, the car bombs and the trucks come; the sweep at the end is the last of them, nothing new)
        if (MissionDirector.Sweep) return;
        if (MissionDirector.OpeningHold && !MissionDirector.HeavyBattle) { Mines(now); return; }
        AlleyWave(now);        // the opening: its eight men and its one truck, nothing sent besides
        Mines(now);
        // (the men dug in along the streets are StreetGarrison's: four to ten on every street of the map)
        techs.RemoveAll(t => !t || t.Out);
        if (now >= nextTech && TechnicalsSent < MaxTechnicals && techs.Count < (Level >= 2 ? 2 : 1) && sp.Where != EnemySpawner.Ground.Inside)
        {
            nextTech = now + Mathf.Lerp(80f, 40f, Level / 3f) * Random.Range(0.8f, 1.25f);
            SendTechnical(Random.value < 0.35f);
        }
        // the owner: never more than two car bombs in one stage, whatever the difficulty
        var mdNow = MissionDirector.Active; int stageNow = mdNow ? (int)mdNow.Current : 0;
        if (stageNow != bombStage) { bombStage = stageNow; StageCarBombs = 0; }
        if (!car && now >= nextCar && CarBombsSent < CarBombsPlanned && StageCarBombs < MaxCarBombsPerStage)
        {
            // the first: on the open Corniche, before you are in the streets (left behind if you are already in them);
            // the later ones: in the open or in the streets and alleys, never indoors
            bool first = CarBombsSent == 0;
            bool here = first ? sp.Where == EnemySpawner.Ground.Open : sp.Where != EnemySpawner.Ground.Inside;
            if (!here) nextCar = now + 3f;
            else if (SendCarBomb()) { StageCarBombs++; nextCar = now + Mathf.Lerp(85f, 50f, Level / 3f) * Random.Range(0.85f, 1.25f); }
            else nextCar = now + 5f;
        }
    }

    // ---------- who carries what ----------
    readonly Dictionary<EnemyAI, float> shouldered = new();     // the launcher men with the tube on the shoulder: when each rocket goes
    /// <summary>For the probes: this man carries the launcher.</summary>
    public static void ProbeRpg(EnemyAI e) { if (!e.tube) Equip(e, Role.Rpg); }
    /// <summary>For the probes: this man's weapon (before the armoury of his block gives him one).</summary>
    public static void ProbeRole(EnemyAI e, Role r) { if (!Instance || !e || Instance.roles.ContainsKey(e)) return; Instance.roles[e] = r; Equip(e, r); if (r == Role.Rpg) Instance.nextRocket[e] = Time.time + 3f; }
    void Roles(float now)
    {
        foreach (var e in EnemyAI.All)
        {
            if (!e || e.IsDead) continue;
            if (!roles.TryGetValue(e, out var r))
            {
                // what he carries depends on where he is: the armoury of his block of the district (see Armoury)
                r = Draw(e, ArmouryAt(e.transform.position));
                roles[e] = r; Equip(e, r);
                if (r == Role.Rpg) nextRocket[e] = now + Random.Range(2f, 4.5f);
            }
            // Nobody sits out the battle behind a wall: a man on the ground who has not had you in his sights for
            // a while leaves his cover and comes to where he can shoot (men on roofs stay where they are)
            if (e.SeesPlayer || !unseen.ContainsKey(e)) unseen[e] = now;
            else if (!sp.Quiet && !MissionDirector.Infiltrating && !e.Posted && !e.Entering && now - unseen[e] > (AlleyMan(e) ? 22f : 9f) && (e.GetHashCode() & (AlleyMan(e) ? 1 : 3)) != 0 && !StreetGarrison.Holds(e, player.position))     // one in four holds his barricade whatever happens; in the alleys one in two waits in ambush, and longer
            {
                unseen[e] = now - 3f; Pushed++;
                e.Release(0f); e.Hunt(player.position);
            }
            // a man who does not know you are there does not fire a rocket at you (he used to, whenever he had a line)
            if (r == Role.Rpg && (MissionDirector.Infiltrating || !e.Alerted)) { if (!rocketLag.TryGetValue(e, out var lag)) rocketLag[e] = lag = Random.Range(3f, 14f); nextRocket[e] = now + lag; }   // once he knows: each in his own time, not all at once
            else if (r == Role.Rpg && now >= nextRocket[e])
            {
                // he needs a clear line from his shoulder to you - no more than that (he used to wait until the strict
                // "sees you" test passed, which a man on the move seldom does, and never fired)
                float d = Vector3.Distance(e.transform.position, player.position);
                var sh = e.transform.position + Vector3.up * 1.5f; var tgt = player.position + Vector3.up * 1.0f;
                bool line = !Physics.Linecast(sh + (tgt - sh).normalized * 0.8f, tgt, out var lh, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || lh.collider.transform.IsChildOf(player);
                // He does not fire it off his back any more: he comes up and turns on you, the tube goes to his shoulder
                // (0.9 s on the easiest level, 0.55 s on the hardest - time to see it and get down), the rocket goes if he
                // still has the line, and he is down again and away from that place (EnemyAI.ShoulderRocket / RocketAway)
                if (!line) { nextRocket[e] = now + 0.4f; shouldered.Remove(e); if (e.Shouldering) e.RocketAway(); }
                else if (d > 14f && d < 130f)
                {
                    if (!shouldered.TryGetValue(e, out float goAt)) { float lead = Mathf.Lerp(0.9f, 0.55f, Level / 3f); shouldered[e] = now + lead; e.ShoulderRocket(lead + 0.35f); }
                    else if (now >= goAt)
                    {
                        shouldered.Remove(e);
                        nextRocket[e] = now + Random.Range(9f, 15f) * Mathf.Lerp(1.3f, 0.8f, Level / 3f) * (1f + 0.5f * SideTasks.CachesBlown);   // every ammunition store blown: rockets come slower
                        Rocket(e); e.RocketAway();
                    }
                }
                else if (shouldered.Remove(e)) e.RocketAway();
            }
        }
        if (roles.Count > 64) foreach (var k in roles.Keys.Where(k => !k).ToList()) { roles.Remove(k); nextRocket.Remove(k); unseen.Remove(k); rocketLag.Remove(k); shouldered.Remove(k); }
    }

    // ---------- what each part of the district is armed with ----------
    // The enemy is not one arsenal spread evenly over the map. One street is held by a few men with rifles and nothing
    // else; the next has a belt-fed gun at its barricade; a strongpoint has machine guns, launchers and a marksman on a
    // roof. The district is cut into blocks 70 m across, and each block's armoury is drawn once - the same every time
    // you come back to it - by the level (more of the lightly armed blocks at the beginner level). The armoury is how
    // many machine guns, launchers and scoped rifles that block has IN ACTION at once: when a gunner falls his gun may
    // be picked up by the next man to come up, but there are never more of them than the block has.
    class Armoury { public string kind; public int mg, rpg, sniper; public bool alley; }
    readonly Dictionary<Vector2Int, Armoury> armouries = new();
    public static string ArmouryLog = "";
    Vector2Int Block(Vector3 p) => new(Mathf.FloorToInt(p.x / 70f), Mathf.FloorToInt(p.z / 70f));
    Armoury ArmouryAt(Vector3 p)
    {
        var key = Block(p);
        if (armouries.TryGetValue(key, out var a)) return a;
        var rng = new System.Random(key.x * 73856093 ^ key.y * 19349663 ^ (Level + 1) * 83492791);
        double x = rng.NextDouble(), y = rng.NextDouble();
        float light = new[] { 0.6f, 0.45f, 0.35f, 0.28f }[Mathf.Clamp(Level, 0, 3)], mixed = new[] { 0.3f, 0.38f, 0.4f, 0.4f }[Mathf.Clamp(Level, 0, 3)];
        if (x < light) a = new Armoury { kind = "light: rifles", mg = y < 0.3 ? 1 : 0 };
        else if (x < light + mixed) a = new Armoury { kind = "mixed", mg = 1, rpg = Level >= 1 || y < 0.5 ? 1 : 0, sniper = y < 0.6 ? 1 : 0 };
        else a = new Armoury { kind = "strongpoint", mg = 2, rpg = Level >= 2 ? 2 : 1, sniper = Level >= 2 ? 2 : 1 };
        // the streets and alleys are held differently from the open seafront: launchers at the corners and marksmen
        // up above, men who wait for you in ambush rather than run at you (and the mines, see LayMines)
        if (sp && sp.Narrow(p))
        {
            a.alley = true; a.rpg = Mathf.Max(a.rpg, Level >= 1 ? 2 : 1); a.sniper = Mathf.Max(a.sniper, 1); a.mg = Mathf.Min(a.mg, 1);
            a.kind += " (alleys: launchers and marksmen)";
        }
        armouries[key] = a;
        ArmouryLog += $"block {key}: {a.kind} (mg {a.mg}, rpg {a.rpg}, sniper {a.sniper}); ";
        Debug.Log($"[threats] block {key}: {a.kind} - machine guns {a.mg}, launchers {a.rpg}, scoped rifles {a.sniper}");
        return a;
    }

    bool AlleyMan(EnemyAI e) => armouries.TryGetValue(Block(e.transform.position), out var a) && a.alley;

    // In the streets and alleys: every minute or so (sooner at the harder levels) a wave of riflemen comes out of the
    // doorways and side lanes ahead of you - three to five with their AKs - over and above the street's own men.
    // the clock runs only while he is in the streets and lanes (a step out into a square does not start it over)
    public static int AlleyWaves, AlleyWaveMen, AlleyWaveHeld, AlleyWaveNoRoom; public static float AlleyStreetTime; float nextWave = -1;
    void AlleyWave(float _)
    {
        if (sp.Where != EnemySpawner.Ground.Street) return;
        float now = AlleyStreetTime += Time.deltaTime;
        if (nextWave < 0) { nextWave = now + 12f; return; }
        if (now < nextWave) return;
        nextWave = now + Mathf.Lerp(70f, 38f, Level / 3f) * Random.Range(0.85f, 1.2f);
        // the streets' garrisons fill the town's total, so the wave is held back by what is already round him, not by it
        int near = 0; foreach (var e in EnemyAI.All) if (e && !e.IsDead && e.Alerted && (e.transform.position - player.position).sqrMagnitude < 70f * 70f) near++;
        if (near >= 6 + Level * 2) { AlleyWaveHeld++; nextWave = now + 12f; return; }
        int n = Level == 0 ? 3 : Random.Range(3, Level >= 2 ? 6 : 5);
        var fwd = player.forward; fwd.y = 0; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
        int got = sp.SpawnTacticalWave(player.position + fwd * 42f, n, 26f, false, false, EnemySpawner.Mobile + n);
        if (got <= 0) { AlleyWaveNoRoom++; nextWave = now + 10f; return; }
        AlleyWaves++; AlleyWaveMen += got; nextRadio = 0;
        Radio(Loc.T($"موجة من {got} مسلحين تخرج من الأبواب والأزقة أمامكم! ببطء — تفقّدوا كل زاوية ونافذة.", $"{got} gunmen coming out of the doorways and lanes ahead! Slowly - check every corner and window."), 5f);
    }

    Role Draw(EnemyAI e, Armoury a)
    {
        // how many of each the block already has in action
        var key = Block(e.transform.position); int mg = 0, rpg = 0, sn = 0;
        foreach (var kv in roles)
        {
            if (!kv.Key || kv.Key.IsDead || Block(kv.Key.transform.position) != key) continue;
            if (kv.Value == Role.MachineGun) mg++; else if (kv.Value == Role.Rpg) rpg++; else if (kv.Value == Role.Sniper) sn++;
        }
        float x = Random.value;
        if (e.Posted)
        {
            // on a roof or a balcony: the scoped rifle if the block has one, else a machine gun over the street, else a rifle
            if (sn < a.sniper && x < 0.7f) return Role.Sniper;
            if (mg < a.mg && x < 0.85f) return Role.MachineGun;
            return Role.Rifle;
        }
        if (mg < a.mg && x < 0.4f) return Role.MachineGun;
        if (rpg < a.rpg && x < 0.7f) return Role.Rpg;
        return Role.Rifle;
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
                var tube = RpgModel.Build(chest, false); float k = 1f / Mathf.Max(0.01f, chest.lossyScale.x);
                tube.localScale = Vector3.one * k; tube.localPosition = new Vector3(0.04f, 0.1f, -0.2f) * k; tube.localRotation = Quaternion.Euler(-62f, 90f, 0f);
                e.tube = tube;                                  // EnemyAI brings it to his shoulder for the shot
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
        var go = new GameObject("Enemy rocket"); go.layer = 2; go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir)); RpgModel.Round(go.transform, false);
        go.AddComponent<EnemyRocket>().Init(dir, e.transform);
        RocketsFired++;
        if (RocketsFired <= 3) Debug.Log($"[threats] rocket {RocketsFired} at {Time.time:F1} s from {Vector3.Distance(from, player.position):F0} m (infiltrating {MissionDirector.Infiltrating}, quiet {sp.Quiet})");
        WarAudio.RpgLaunch(from, false); WarAudio.Rocket(go.transform, false); CombatFx.Muzzle(from, dir, true, false);
        Radio(Loc.T("آر بي جي! انبطح!", "RPG! Get down!"), 4f);
    }

    // a blast: hurts you, your squad and anyone of theirs who is too close; marks the cars round it
    public static void Blast(Vector3 p, float radius, float atCentre, float atEdge, Transform spare = null, BlastKind? kind = null, bool heard = true)
    {
        CombatFx.Explosion(p, Mathf.Clamp(radius / 6f, 0.9f, 2.8f));     // a 6 m blast is a grenade, 16 m a bomb
        if (heard) CombatAudio.Blast(p, kind ?? KindOf(radius));         // one sound per blast, of its own kind (WarAudio)
        var inst = Instance; var pl = inst ? inst.player : null;
        if (pl)
        {
            float d = Vector3.Distance(pl.position + Vector3.up * 0.9f, p);
            // the ground comes up through your boots: harder and longer the bigger the charge and the nearer you are
            float k = Mathf.Clamp01(1f - d / (radius * 4f));
            CombatFx.Shake(Mathf.Lerp(0.4f, radius >= 12f ? 6.5f : 3.6f, k * k), Mathf.Lerp(0.4f, radius >= 12f ? 1.5f : 0.9f, k));
            // a wall between you and it takes most of it
            if (d < radius && inst.ph)
            {
                bool wall = Physics.Linecast(p + Vector3.up * 0.6f, pl.position + Vector3.up * 1.2f, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !h.collider.transform.IsChildOf(pl);
                inst.ph.Damage(Mathf.Lerp(atCentre, atEdge, d / radius) * (wall ? 0.25f : 1f), p);
            }
        }
        foreach (var m in SquadManager.Mates) if (m && !m.IsDown) { float d = Vector3.Distance(m.transform.position, p); if (d < radius) m.TakeDamage(Mathf.Lerp(atCentre, atEdge, d / radius) * 0.6f); }
        for (int i = SquadManager.Troopers.Count - 1; i >= 0; i--) { var m = SquadManager.Troopers[i]; if (m && !m.IsDown) { float d = Vector3.Distance(m.transform.position, p); if (d < radius) m.TakeDamage(Mathf.Lerp(atCentre, atEdge, d / radius) * 0.9f); } }
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
        {
            var e = EnemyAI.All[i]; if (!e || e.IsDead || (spare && e.transform == spare)) continue;
            float d = Vector3.Distance(e.transform.position, p);
            if (d < radius * 0.8f) e.HitByBlast(Mathf.Lerp(atCentre * 1.5f, atEdge, d / (radius * 0.8f)), p);
        }
        foreach (var col in Physics.OverlapSphere(p, radius * 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (col.name == "Body collider" || col.name.StartsWith("Pane "))
            {
                var dir = (col.bounds.center - p).normalized; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.up;
                if (Physics.Raycast(p + Vector3.up * 0.4f, dir, out var ch, radius)) CarDamage.Hit(ch, dir, true);
            }
    }

    // the blasts' sound is WarAudio's (Resources/Audio/Ordnance, made by Tools/audio/build_war_sfx.py from the CC0
    // recordings blast_big / blast_far / blast_mine and its own synthesis - see Resources/Audio/CREDITS.txt)
    /// <summary>The kind of blast a radius stands for, where the caller does not say.</summary>
    public static BlastKind KindOf(float radius) => radius >= 15.5f ? BlastKind.Airstrike : radius >= 12f ? BlastKind.CarBomb : radius >= 6f ? BlastKind.Rpg : BlastKind.Grenade;

    /// <summary>The sound of a blast alone (no damage): routed to WarAudio by its radius.</summary>
    public static void Boom(Vector3 p, float radius) => CombatAudio.Blast(p, KindOf(radius));

    // ---------- technicals ----------
    // A four-wheel-drive with a heavy machine gun or a twin anti-aircraft gun on it. It comes up the road to where
    // it can see you, stops, and rakes the street. Rifle fire into it will stop it in the end; a rocket does it at once.
    /// <summary>The opening's truck: parked on the Corniche with the first line, broadside to the beach, its crew in it.
    /// It does not drive about: it holds its place and its gun covers the seafront.</summary>
    public Technical PlaceTechnical(Vector3 near, Vector3 lookAt, bool antiAircraft)
    {
        if (!player) { var p = FindFirstObjectByType<PlayerController>(); if (p) { player = p.transform; ph = p.GetComponent<PlayerHealth>(); } }
        if (!NavMesh.SamplePosition(near, out var nh, 14f, NavMesh.AllAreas)) return null;
        var carrier = new GameObject(antiAircraft ? "Technical (ZU-23-2) on the Corniche" : "Technical (KPV 14.5) on the Corniche"); carrier.transform.position = nh.position;
        var to = Vector3.ProjectOnPlane(lookAt - nh.position, Vector3.up).normalized; if (to == Vector3.zero) to = Vector3.forward;
        carrier.transform.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, to));      // broadside on to the beach
        var t = carrier.AddComponent<Technical>(); t.Posted = true; t.Init(this, player, antiAircraft, Level); techs.Add(t);
        TechnicalsSent++;
        return t;
    }

    public bool SendTechnical(bool antiAircraft)
    {
        if (TechnicalsSent >= MaxTechnicals) { StartWhy = $"the mission's {MaxTechnicals} vehicles have all been sent"; return false; }
        if (sp.spots == null || !StartPoint(70f, 150f, out var at)) return false;
        var carrier = new GameObject(antiAircraft ? "Technical (ZU-23-2)" : "Technical (KPV 14.5)"); carrier.transform.position = at;
        carrier.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - at, Vector3.up).normalized);
        var t = carrier.AddComponent<Technical>(); t.Init(this, player, antiAircraft, Level); techs.Add(t);
        TechnicalsSent++; nextRadio = 0;
        Radio(antiAircraft ? Loc.T($"بيك أب بمدفع 23 مضاد للطيران {Side(player, at)}! احتمِ بساتر صلب، واضربه بالقاذف أو برمانة!", $"Pickup with a twin 23 mm {Side(player, at)}! Hard cover - hit it with the launcher or a grenade!")
                           : Loc.T($"بيك أب برشاش 14.5 {Side(player, at)}! اضرب الرامي حين يتوقف عن الرمي!", $"Pickup with a 14.5 {Side(player, at)}! Hit the gunner when he stops firing!"), 6f);
        return true;
    }

    // Called in by a street that is falling back (StreetGarrison): a pickup with its gun and a few men riding in the
    // back, who jump down where it stops and come for you. Over and above the mission's own vehicles.
    public static int CalledTechnicals, CalledRiders;
    public bool CallReinforcement(bool antiAircraft, int riders)
    {
        if (!player || sp == null || sp.spots == null || !StartPoint(60f, 140f, out var at)) return false;
        var carrier = new GameObject(antiAircraft ? "Technical (ZU-23-2, called in)" : "Technical (KPV 14.5, called in)"); carrier.transform.position = at;
        carrier.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - at, Vector3.up).normalized);
        var t = carrier.AddComponent<Technical>(); t.Init(this, player, antiAircraft, Level); techs.Add(t);
        CalledTechnicals++;
        for (int i = 0; i < riders; i++)
        {
            var off = Quaternion.Euler(0, i * 120f + Random.value * 40f, 0) * Vector3.forward * 3f;
            if (!NavMesh.SamplePosition(at + off, out var nh, 3f, NavMesh.AllAreas)) continue;
            var e = sp.Garrison(nh.position, (player.position - nh.position).normalized, 0.9f);
            if (!e) continue;
            e.Release(1f); e.Hunt(player.position); CalledRiders++;
        }
        nextRadio = 0;
        Radio(Loc.T($"تعزيزات العدو وصلت {Side(player, at)}: بيك أب {(antiAircraft ? "بمدفع 23" : "برشاش 14.5")} ومعه مقاتلون! خذ ساترًا صلبًا!",
                    $"Enemy reinforcements {Side(player, at)}: a pickup with a {(antiAircraft ? "twin 23 mm" : "14.5")} and men with it! Hard cover!"), 6f);
        return true;
    }

    public static int GunnersKilled;
    public static int TechnicalsTaken;
    public void DriverDown(bool gunSilent) { nextRadio = 0; Radio(gunSilent ? Loc.T("أصبتَ السائق! العربة متوقفة.", "Driver down! The truck has stopped.") : Loc.T("أصبتَ السائق! العربة متوقفة والرامي مرتبك - أجهز عليه!", "Driver down! The truck has stopped and the gunner is rattled - finish him!"), 3f); }
    public void TechnicalAbandoned() { nextRadio = 0; Radio(Loc.T("طاقم الفنية قُتل والعربة سليمة! اصعد إلى الرشاش واقلبه عليهم [E]", "The technical's crew is dead and the truck is whole! Get on the gun and turn it on them [E]"), 4f); }
    public void Commandeered(bool driven) { TechnicalsTaken++; nextRadio = 0; Radio(driven ? Loc.T("على الرشاش! أحد رجالنا خلف المقود - نتقدّم ونتوقف عند الاشتباك.", "On the gun! One of ours is at the wheel - we push on and stop on contact.") : Loc.T("على الرشاش! لا أحد من رجالنا قريب ليقود - العربة ثابتة.", "On the gun! None of ours is near enough to drive - the truck stays put."), 4f); }
    public void GunnerDown() { GunnersKilled++; nextRadio = 0; Radio(Loc.T("سقط رامي المدفع! العربة صامتة!", "Gunner down! The gun is silent!"), 3f); }
    public void BeltChange() => Radio(Loc.T("الرامي يبدّل شريط الذخيرة! الآن، اضربه!", "He is changing belts! Hit him now!"), 5f);

    // Where a vehicle starts from: a street spot at that distance with a whole road from it to you, out of your
    // sight if there is one (if every such spot is in view, the farthest of them: it is seen coming a long way off).
    // Every spot in the ring is tried, nearest the middle of it first - picking a few at random used to miss them all.
    public static string StartWhy = "";
    bool StartPoint(float min, float max, out Vector3 at)
    {
        at = default; var cam = Camera.main; int ring = 0, onMap = 0, road = 0; Vector3 seen = default; float seenD = 0; var path = new NavMeshPath();
        var from = new List<Vector3>(sp.spots);
        // the men's own places count too: wherever one of them stands, the road reaches
        foreach (var e in EnemyAI.All) if (e && !e.IsDead && !e.Posted) from.Add(e.transform.position);
        int tested = 0; var goal = NavMesh.SamplePosition(player.position, out var ph0, 8f, NavMesh.AllAreas) ? ph0.position : player.position;
        foreach (var s in from.OrderBy(x => Random.value))
        {
            float dist = Vector3.Distance(s, player.position); if (dist < min || dist > max) continue; ring++;
            if (!NavMesh.SamplePosition(s, out var nh, 4f, NavMesh.AllAreas)) continue; onMap++;
            if (++tested > 60) break;
            // a road to you - or, when you stand off the walkable map (rocks, a roof, the water's edge), to within a few metres of you
            if (!NavMesh.CalculatePath(nh.position, goal, NavMesh.AllAreas, path) || path.corners.Length < 2) continue;
            if (path.status != NavMeshPathStatus.PathComplete && Vector3.Distance(path.corners[path.corners.Length - 1], player.position) > 14f) continue;
            road++;
            bool hidden = !cam || Physics.Linecast(cam.transform.position, nh.position + Vector3.up * 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hidden) { at = nh.position; StartWhy = $"{sp.spots.Length} spots, {ring} in the ring, {onMap} on the map, {road} with a road: one out of sight {dist:F0} m off"; return true; }
            if (dist > seenD) { seenD = dist; seen = nh.position; }
        }
        StartWhy = $"{sp.spots.Length} spots, {ring} in the ring {min:F0}-{max:F0} m, {onMap} on the map, {road} with a road, none out of sight" + (seenD > 0 ? $": the farthest in view taken, {seenD:F0} m off" : "");
        if (seenD > 0) { at = seen; return true; }
        return false;
    }

    // ---------- the radio ----------
    public void Radio(string text, float gap)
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
    class Mine { public GameObject go; public Vector3 at; public bool called, keep; public Light lamp; }

    /// <summary>A mine laid for good at a fixed place (the floor of a booby-trapped shop): never lifted, not counted
    /// against the mines laid in the streets.</summary>
    public void LayFixedMine(Vector3 at) { var m = Lay(at); m.keep = true; }

    void LayMines()
    {
        mines.RemoveAll(m => !m.go);
        // old ones far behind you are lifted, so there are always some ahead
        foreach (var m in mines.ToList()) if (!m.keep && Vector3.Distance(m.at, player.position) > 140f) { Destroy(m.go); mines.Remove(m); }
        if (mines.Count(m => !m.keep) >= 3 + Level || sp.spots == null || sp.spots.Length == 0) return;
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
        Blast(p + Vector3.up * 0.2f, 7.5f, Mathf.Lerp(60f, 95f, Level / 3f), 8f, null, BlastKind.Mine);
        if (shot) Radio(Loc.T("تم تفجير اللغم. الطريق سالك!", "Mine destroyed. Lane is clear!"), 3f);
    }

    // ---------- car bombs ----------
    // Two of them now: the old saloon (GunFactory.Saloon) and the owner's dusty sports coupe (Resources/Vehicles/
    // CarBombSport, CarBombSportAssets) with a man at its wheel. Which one comes is drawn from a bag of the two, and the
    // next bag never starts with the one that came last: over a mission they come by turns - never three saloons running
    // as a plain random pick of two gives one mission in four (the owner: "false variety").
    public enum CarBombKind { Saloon, Sport }
    public static CarBombKind? ForceKind;                // the probe and tests: this kind every time
    static readonly List<CarBombKind> kindBag = new(); static CarBombKind? lastKind; static GameObject sportPrefab;
    public static GameObject SportPrefab => sportPrefab ? sportPrefab : (sportPrefab = Resources.Load<GameObject>("Vehicles/CarBombSport"));
    public static CarBombKind NextKind()
    {
        if (ForceKind.HasValue) return ForceKind.Value;
        if (kindBag.Count == 0)
        {
            kindBag.Add(CarBombKind.Saloon); kindBag.Add(CarBombKind.Sport);
            if (Random.value < 0.5f) kindBag.Reverse();
            if (lastKind.HasValue && kindBag[0] == lastKind.Value) kindBag.Reverse();
        }
        var k = kindBag[0]; kindBag.RemoveAt(0); lastKind = k; return k;
    }

    public bool SendCarBomb()
    {
        if (CarBombsSent >= MaxCarBombs) { StartWhy = $"the mission's {MaxCarBombs} car bombs have all been sent"; return false; }
        // one of the cars of this street, started up out of your sight and driven at you
        var cars = FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Where(l => l.transform.parent && l.transform.parent.name == "Cars" && !l.name.Contains("burnt") && !l.GetComponent<CarBomb>()).ToList();
        if ((cars.Count == 0 && !GunFactory.SaloonReady && !SportPrefab) || sp.spots == null) return false;
        if (!StartPoint(55f, 130f, out var at)) return false;
        {
            var nh = new NavMeshHit { position = at };
            var carrier = new GameObject("Car bomb"); carrier.transform.position = nh.position;
            carrier.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - nh.position, Vector3.up).normalized);
            // the sports coupe or the old saloon (GunFactorySaloon) in one of the city's paints, by turns - or, without
            // either, one of this street's cars
            var kind = NextKind(); GameObject body = null;
            if (kind == CarBombKind.Sport && SportPrefab)
            {
                body = Instantiate(SportPrefab, carrier.transform); body.name = "sport car bomb";
                body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;
            }
            if (!body) body = GunFactory.SaloonReady ? GunFactory.Saloon(carrier.transform, GunFactory.SaloonState.Clean, 4 + Random.Range(0, 6), Random.Range(0, 1000)) : null;
            if (body && body.name == "saloon") body.name = "saloon car bomb";
            if (!body && SportPrefab)
            {
                body = Instantiate(SportPrefab, carrier.transform); body.name = "sport car bomb";
                body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;
            }
            if (body) Debug.Log($"[threats] car bomb {CarBombsSent + 1}: {body.name} (drawn {kind})");
            else
            {
                var src = cars[Random.Range(0, cars.Count)];
                body = Instantiate(src.gameObject, carrier.transform); body.name = src.name;
                body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;
            }
            car = carrier.AddComponent<CarBomb>(); car.Init(this, player, body, Mathf.Lerp(8.5f, 12.5f, Level / 3f));
            CarBombsSent++;
            nextRadio = 0;
            Radio(Loc.T($"أسمع محرك سيارة مسرعة {Side(player, nh.position)}... إنها مفخخة! أوقفها بالنار أو ابتعد عن طريقها!", $"Engine racing {Side(player, nh.position)} - it's a car bomb! Stop it with fire or get out of its way!"), 6f);
            return true;
        }
    }

    public void CarBombClose(Vector3 at, float d) { nextRadio = 0; Radio(Loc.T($"المفخخة {Side(player, at)} على بُعد {d:F0} مترًا! ركّزوا النار على السائق والمحرك!", $"Car bomb {Side(player, at)}, {d:F0} metres! Fire on the driver and the engine!"), 4f); }

    public void CarBombDone(bool stopped) { if (stopped) { CarBombsStopped++; Radio(Loc.T("تم إيقاف السيارة المفخخة!", "Car bomb stopped!"), 3f); } else CarBombsBlown++; }

    // ---------- the probe ----------
    // The player against a technical, as the probe plays it: a picture of the truck from close by; wait for the gun
    // to fall silent; rifle fire at the gunner in that pause; a rocket into the truck with the RPG-7 (pictures of the
    // launcher on the shoulder, of the shot, and of the next round going in at the muzzle); a grenade at the second.
    bool heavyBusy, heavyDone;
    IEnumerator Heavy(StreamWriter log, string dir, WeaponController gun, ThirdPersonCamera cam, Technical tk, float t0)
    {
        float T() => Time.time - t0;
        void AimAt(Vector3 w) { var d = w - Camera.main.transform.position; cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; cam.pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg; }
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, name)); yield return null; }
        IEnumerator Hold(float seconds, System.Func<Vector3> at, System.Action each = null) { float e = Time.time + seconds; while (Time.time < e) { if (at != null) AimAt(at()); each?.Invoke(); yield return null; } }
        pc.moveInput = Vector2.zero;
        log.WriteLine($"{T(),5:F0} s  HEAVY: technical {tk.name} {Vector3.Distance(tk.transform.position, player.position):F0} m away, firing {tk.Firing}, paused {tk.Paused}");
        yield return Close(dir, "threat_technical_close.png", tk.transform, 7.5f, 1.5f);
        yield return Close(dir, "threat_technical_gun.png", tk.Gunner ? tk.Gunner : tk.transform, 3.2f, 0.5f);
        // 1. the pause
        float w0 = Time.time; while (tk && !tk.Out && !tk.Paused && Time.time - w0 < 14f) { AimAt(tk.transform.position + Vector3.up * 1.2f); yield return null; }
        log.WriteLine($"{T(),5:F0} s  HEAVY: the gun fell silent after {Time.time - w0:F1} s of watching (pauses so far {TechnicalPauses}, its rounds {TechnicalRounds})");
        // 2. the rifle at the gunner while he is off the gun
        if (tk && !tk.Out && tk.Gunner)
        {
            gun.switchTo = 0; yield return Hold(0.5f, () => tk.Gunner.position + Vector3.up * 0.5f);
            int before = GunnersKilled; gun.aimHeld = true;
            { var o = Camera.main.transform.position; var gp = tk.Gunner.position + Vector3.up * 0.5f; string first = "nothing";
              foreach (var rh in Physics.RaycastAll(o, (gp - o).normalized, Vector3.Distance(o, gp) + 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance)) if (!rh.collider.transform.IsChildOf(player)) { first = $"{rh.collider.name}<{rh.collider.transform.root.name}> at {rh.distance:F0} m"; break; }
              log.WriteLine($"{T(),5:F0} s  HEAVY: the line from the eye to the gunner meets first: {first}"); }
            yield return Hold(0.5f, () => tk.Gunner.position + Vector3.up * 0.5f);
            yield return Shot("threat_gunner_in_sights.png");
            float e = Time.time + 3.5f; while (Time.time < e && tk && tk.GunnerAlive) { AimAt(tk.Gunner.position + Vector3.up * 0.5f); gun.fireHeld = true; yield return null; }
            gun.fireHeld = false; gun.aimHeld = false;
            log.WriteLine($"{T(),5:F0} s  HEAVY: rifle at the gunner from {Vector3.Distance(tk.transform.position, player.position):F0} m: gunners killed {GunnersKilled - before}");
            yield return Close(dir, "threat_gunner_down.png", tk.Gunner, 3.2f, 0.5f);
        }
        // 3. the launcher at the truck
        gun.switchTo = 4; yield return Hold(1.1f, () => tk ? tk.transform.position + Vector3.up * 1.0f : player.position + player.forward * 30f);
        yield return Shot("threat_rpg_ready.png");
        gun.aimHeld = true; yield return Hold(0.7f, () => tk ? tk.transform.position + Vector3.up * 1.0f : player.position + player.forward * 30f);
        yield return Shot("threat_rpg_aim.png");
        int destroyed = TechnicalsDestroyed, hits = RpgRocket.Hits; float dist = tk ? Vector3.Distance(tk.transform.position, player.position) : -1;
        gun.fireHeld = true; yield return null; gun.fireHeld = false;
        yield return new WaitForSeconds(0.06f); yield return Shot("threat_rpg_fired.png");
        gun.aimHeld = false;
        float reloadStart = Time.time; while (!gun.Reloading && Time.time - reloadStart < 3f) yield return null;
        float len = gun.ReloadLen(false); float r0 = Time.time;
        while (Time.time - r0 < len * 0.2f) yield return null; yield return Shot("threat_rpg_reload_1_pack.png");
        while (Time.time - r0 < len * 0.47f) yield return null; yield return Shot("threat_rpg_reload_2_to_muzzle.png");
        while (Time.time - r0 < len * 0.62f) yield return null; yield return Shot("threat_rpg_reload_3_seated.png");
        while (Time.time - r0 < len + 0.4f) yield return null; yield return Shot("threat_rpg_reload_4_ready.png");
        log.WriteLine($"{T(),5:F0} s  HEAVY: rocket fired at {dist:F0} m: rockets {WeaponController.RocketsFired}, hits {RpgRocket.Hits - hits} (on {RpgRocket.LastHit}), duds {RpgRocket.Duds}, technicals destroyed {TechnicalsDestroyed - destroyed}, launcher loaded again {gun.Get(4).mag} (in the pack {gun.Get(4).reserve})");
        if (tk) yield return Close(dir, "threat_technical_wreck.png", tk.transform, 8f, 1.5f);
        // 4. a grenade at the other one, or at the nearest man
        var other = techs.FirstOrDefault(x => x && !x.Out);
        Vector3 mark = other ? other.transform.position : EnemyAI.All.Where(x => x && !x.IsDead).OrderBy(x => (x.transform.position - player.position).sqrMagnitude).Select(x => x.transform.position).FirstOrDefault();
        if (mark != default)
        {
            var d = mark - player.position; d.y = 0; cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; cam.pitch = -24f; yield return null;
            var tm = pc.GetComponent<TacticalMechanics>(); int burstBefore = FragGrenade.Burst, vh = PlayerOrdnance.VehiclesHit, gh = PlayerOrdnance.GunnersHit; int alive = EnemyAI.All.Count(x => x && !x.IsDead);
            bool thrown = tm && tm.ThrowFrag();
            yield return new WaitForSeconds(1.0f); yield return Shot("threat_grenade_flight.png");
            yield return new WaitForSeconds(2.7f); yield return Shot("threat_grenade_burst.png");
            log.WriteLine($"{T(),5:F0} s  HEAVY: grenade thrown {thrown} at a mark {d.magnitude:F0} m away: burst {FragGrenade.Burst - burstBefore}, vehicles hit {PlayerOrdnance.VehiclesHit - vh}, gunners hit {PlayerOrdnance.GunnersHit - gh}, men alive {alive} -> {EnemyAI.All.Count(x => x && !x.IsDead)}, grenades left {(tm ? tm.FragCount : -1)}, player health {ph.Health:F0}");
        }
        gun.switchTo = 0; heavyBusy = false; heavyDone = true;
    }

    // the launcher on its own, in the open, before anything else happens: on the shoulder, in the sights, the shot, and
    // the next round going in at the muzzle
    bool drillBusy;
    IEnumerator Drill(StreamWriter log, string dir, WeaponController gun, ThirdPersonCamera cam)
    {
        drillBusy = true;
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, name)); yield return null; }
        cam.pitch = -2f; gun.switchTo = 4; yield return new WaitForSeconds(1.3f);
        yield return Shot("rpg_1_on_the_shoulder.png");
        // the firer seen from his right side and from behind (the body is drawn for these two pictures only)
        foreach (var r in pc.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        yield return null;
        yield return Outside(dir, "rpg_0_firer_from_the_side.png", pc.transform.right * 1.9f + pc.transform.forward * 0.25f + Vector3.up * 1.45f, 1.35f);
        yield return Outside(dir, "rpg_0_firer_from_behind.png", -pc.transform.forward * 1.7f - pc.transform.right * 0.7f + Vector3.up * 1.75f, 1.3f);
        foreach (var r in pc.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        gun.aimHeld = true; yield return new WaitForSeconds(0.7f); yield return Shot("rpg_2_in_the_sights.png");
        gun.fireHeld = true; yield return null; gun.fireHeld = false;
        yield return new WaitForSeconds(0.05f); yield return Shot("rpg_3_fired.png");
        gun.aimHeld = false;
        float w0 = Time.time; while (!gun.Reloading && Time.time - w0 < 3f) yield return null;
        float len = gun.ReloadLen(false), r0 = Time.time;
        while (Time.time - r0 < len * 0.22f) yield return null; yield return Shot("rpg_4_hand_to_the_pack.png");
        while (Time.time - r0 < len * 0.45f) yield return null; yield return Shot("rpg_5_round_to_the_muzzle.png");
        while (Time.time - r0 < len * 0.6f) yield return null; yield return Shot("rpg_6_down_the_bore.png");
        while (Time.time - r0 < len * 0.7f) yield return null; yield return Shot("rpg_7_seated.png");
        while (Time.time - r0 < len + 0.5f) yield return null; yield return Shot("rpg_8_loaded_again.png");
        log.WriteLine($"      launcher drill: rockets fired {WeaponController.RocketsFired}, loaded again {gun.Get(4).mag}, in the pack {gun.Get(4).reserve}, reload {len:F1} s");
        gun.switchTo = 0; yield return new WaitForSeconds(0.6f); drillBusy = false;
    }

    IEnumerator Outside(string dir, string file, Vector3 offset, float lookHeight)
    {
        yield return new WaitForEndOfFrame();
        var go = new GameObject("Probe camera"); var c = go.AddComponent<Camera>(); RenderTexture rt = null; Texture2D tex = null;
        try
        {
            c.CopyFrom(Camera.main); c.fieldOfView = 40f; c.nearClipPlane = 0.05f; c.enabled = false;
            go.transform.position = pc.transform.position + offset; go.transform.rotation = Quaternion.LookRotation(pc.transform.position + Vector3.up * lookHeight - go.transform.position);
            rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        }
        finally { RenderTexture.active = null; if (rt) rt.Release(); if (tex) Destroy(tex); Destroy(go); }
    }

    // a picture of a thing from beside it, with a camera of its own
    IEnumerator Close(string dir, string file, Transform what, float back, float up)
    {
        yield return new WaitForEndOfFrame();
        if (!what || !Camera.main) yield break;
        var go = new GameObject("Probe camera"); var c = go.AddComponent<Camera>(); RenderTexture rt = null; Texture2D tex = null;
        try
        {
            c.CopyFrom(Camera.main); c.fieldOfView = 46f; c.nearClipPlane = 0.1f; c.enabled = false;
            var to = Vector3.ProjectOnPlane(player.position - what.position, Vector3.up).normalized; var side = Vector3.Cross(Vector3.up, to);
            go.transform.position = what.position + (to * 0.75f + side * 0.65f).normalized * back + Vector3.up * (up + back * 0.16f);
            go.transform.rotation = Quaternion.LookRotation(what.position + Vector3.up * up * 0.6f - go.transform.position);
            rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        }
        finally { RenderTexture.active = null; if (rt) rt.Release(); if (tex) Destroy(tex); Destroy(go); }
    }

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
        float t0 = Time.time, nextLine = 0; int shot = 0; var fallenSet = new HashSet<EnemyAI>(); bool mineTest = false, carTest = false, techTest = false, rpgTest = false; Mine test = null; float hp0 = ph.Health;
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, name)); yield return null; }
        yield return Drill(log, dir, gun, cam);
        // the ammunition crates: how many, how far apart, and that one fills him up
        {
            var ak = gun.Get(0); ak.reserve = 0; ak.mag = 3; int got = AmmoCrates.UseNearest(true);
            log.WriteLine($"      crates: {AmmoCrates.Crates.Count}, at least {AmmoCrates.MinSpacing:F0} m apart, from the player {string.Join(" / ", AmmoCrates.Crates.Select(c => Vector3.Distance(c.t.position, player.position).ToString("F0")))} m; filled up with {got} rounds: AK {ak.mag}+{ak.reserve}, launcher {gun.Get(4).mag}+{gun.Get(4).reserve}, uses {AmmoCrates.Uses}");
            if (AmmoCrates.Crates.Count > 0) yield return Close(dir, "crate_close.png", AmmoCrates.Crates[0].t, 3.0f, 0.5f);
        }
        t0 = Time.time;
        while (Time.time - t0 < 215f)
        {
            float t = Time.time - t0;
            pc.moveInput = t > 10f && t < 30f ? new Vector2(0, 1) : Vector2.zero;
            foreach (var e in EnemyAI.All) if (e && e.IsDead) fallenSet.Add(e);
            // after the mine: into the streets, towards the nearest of them, to within 30 m
            if (t > 64f && !heavyBusy)
            {
                var foe = EnemyAI.All.Where(x => x && !x.IsDead).OrderBy(x => (x.transform.position - player.position).sqrMagnitude).FirstOrDefault();
                if (foe) { var d = foe.transform.position - player.position; d.y = 0; if (cam) cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; pc.moveInput = d.magnitude > 30f ? new Vector2(0, 1) : Vector2.zero; }
            }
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
            if (!carTest && t > 62f) { carTest = true; if (car) { Destroy(car.gameObject); car = null; } bool ok = SendCarBomb(); log.WriteLine($"{t,5:F0} s  car bomb sent: {ok} ({StartWhy})"); }
            if (carTest && car && shot < 2 && Vector3.Distance(car.transform.position, player.position) < 28f)
            {
                var d = car.transform.position - player.position; d.y = 0; if (cam) cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                yield return null; shot = 2; yield return Shot("threat_car_bomb.png");
            }
            if (!techTest && t > 84f) { techTest = true; bool ok = SendTechnical(false); bool ok2 = SendTechnical(true); log.WriteLine($"{t,5:F0} s  technicals sent: MG {ok}, AA {ok2} ({StartWhy})"); }
            if (techTest && !heavyBusy && !heavyDone && t > 88f)
            {
                var tk = techs.FirstOrDefault(x => x && !x.Out && (x.Firing || x.Paused)) ?? (t > 120f ? techs.FirstOrDefault(x => x && !x.Out) : null);
                if (tk) { heavyBusy = true; StartCoroutine(Heavy(log, dir, gun, cam, tk, t0)); }
            }
            if (!rpgTest && t > 100f)
            {
                // make the nearest man on the ground an RPG man, to see a rocket fly
                var e = EnemyAI.All.Where(x => x && !x.IsDead && !x.Posted).OrderBy(x => (x.transform.position - player.position).sqrMagnitude).FirstOrDefault();
                if (e) { rpgTest = true; if (RoleOf(e) != Role.Rpg) { roles[e] = Role.Rpg; Equip(e, Role.Rpg); } nextRocket[e] = Time.time; log.WriteLine($"{t,5:F0} s  nearest ground man made an RPG man, {Vector3.Distance(e.transform.position, player.position):F0} m away"); }
            }
            if (t >= nextLine)
            {
                nextLine += 5f; EnemyAI.DebugSight = true;
                foreach (var e in EnemyAI.All.Where(x => x && !x.IsDead).OrderBy(x => (x.transform.position - player.position).sqrMagnitude).Take(3)) log.WriteLine($"         {RoleOf(e)} {e.Mode}: {e.SightDebug}");
                log.WriteLine($"{t,5:F0} s  {sp.StateLabel}, wave {sp.Wave}, alive {EnemyAI.All.Count(e => e && !e.IsDead)} | machine gunners {MachineGunners}, snipers {Snipers}, RPG men {RpgMen}, rockets {RocketsFired} | mines laid {MinesLaid}, called {MinesCalled}, blown {MinesBlown} | car bombs sent {CarBombsSent}, blown {CarBombsBlown}, stopped {CarBombsStopped}{(car ? $", one {Vector3.Distance(car.transform.position, player.position):F0} m away" : "")} | technicals {TechnicalsSent}, destroyed {TechnicalsDestroyed}, their rounds {TechnicalRounds} | dug in ahead {Garrisoned}, fallen {fallenSet.Count} (yours {ph.Kills}) | enemy rounds {EnemyAI.ShotsFired} (at the squad {EnemyAI.MateShots}), sent forward {Pushed}, player health {ph.Health:F0}");
            }
            yield return null;
        }
        yield return Shot("threat_end.png");
        foreach (var st in StreetGarrison.Streets) log.WriteLine($"      street \"{st.name}\" {st.length:F0} m: {st.Men} men, standing {st.Standing}, fallen {st.Down}");
        log.WriteLine($"SUMMARY: waves {sp.Wave}; machine gunners {MachineGunners}, snipers {Snipers}, RPG men {RpgMen}, rockets fired {RocketsFired}; mines laid {MinesLaid}, called on the radio {MinesCalled}, blown {MinesBlown}; car bombs sent {CarBombsSent}, blown {CarBombsBlown}, stopped {CarBombsStopped}; technicals sent {TechnicalsSent}, destroyed {TechnicalsDestroyed}, gunners killed {GunnersKilled}, their rounds {TechnicalRounds}, pauses {TechnicalPauses}; player rockets {WeaponController.RocketsFired} (hits {RpgRocket.Hits}, duds {RpgRocket.Duds}), grenades thrown {FragGrenade.Thrown}; streets: {StreetGarrison.Summary}; vehicle sounds: {VehicleEngine.Sources}, alerts {VehicleEngine.Alerts}, close car-bomb alerts {VehicleEngine.CloseAlerts}; enemy rounds {EnemyAI.ShotsFired}; player health {ph.Health:F0}");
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
        { EnemyThreats.Blast(h.point, 7f, 75f, 8f, owner, BlastKind.Rpg); Destroy(gameObject); return; }
        transform.position += step; transform.rotation = Quaternion.LookRotation(vel);
        CombatFx.Tracer(transform.position - vel.normalized * 1.6f, transform.position - vel.normalized * 0.2f, false, true);
        if (life <= 0f) { EnemyThreats.Blast(transform.position, 7f, 75f, 8f, owner, BlastKind.Rpg); Destroy(gameObject); }
    }
}

// A car packed with explosive, driven at the player. It takes the road (the walkable map), speeds up on the
// straight, and goes off when it reaches him - or when enough rounds have gone into it, wherever it then is.
public class CarBomb : MonoBehaviour
{
    EnemyThreats owner; Transform player; NavMeshAgent agent; Damageable hp; float nextPath, born, driverDownAt = -1; bool done, warned; GameObject body; Transform[] wheels;
    SeatedCrew driver;
    public bool Sport => body && body.name.StartsWith("sport");
    public SeatedCrew Driver => driver;
    public GameObject Body => body;
    public static int DriversKilled;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { DriversKilled = 0; }

    public void Init(EnemyThreats o, Transform p, GameObject body, float speed)
    {
        owner = o; player = p; born = Time.time; this.body = body;
        wheels = body.name.StartsWith("saloon") || body.name.StartsWith("sport") ? GunFactory.SaloonWheels(body) : new Transform[0];
        var fire = body.GetComponent<CarFire>(); if (fire) Destroy(fire);
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 1.0f; agent.height = 1.6f; agent.speed = speed; agent.acceleration = 7f; agent.angularSpeed = 110f; agent.stoppingDistance = 0f; agent.autoBraking = false;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        NoClip.ForVehicle(gameObject).Settle();
        VehicleWheels.Attach(gameObject, body.transform, wheels, 0.12f, 36f);              // the saloon's wheels: rolling, steering, on the road
        hp = gameObject.AddComponent<Damageable>(); hp.health = 260f; hp.fallsOver = false; hp.onHit = _ => { if (hp.health <= 0) Blow(true); };
        VehicleEngine.Attach(gameObject, VehicleEngine.Kind.CarBomb, agent, player);       // heard coming: a flat-out old engine, nothing else
        // the coupe has a man at the wheel, seen through its glass: shot, the car runs on a little with no foot on it and
        // stops, and the charge goes off where it stands (on his dead man's switch) - away from the player
        if (Sport)
        {
            Transform P(string n) => body.transform.Find("driver " + n);
            var seat = P("seat");
            if (seat)
            {
                driver = SeatedCrew.Place("Car bomb driver", seat, P("hand L"), P("hand R"), P("foot L"), P("foot R"), true, 60f);
                driver.onDeath = _ => { if (done) return; DriversKilled++; driverDownAt = Time.time; if (agent) { agent.speed = 0f; agent.acceleration = 5f; } };
            }
        }
    }

    void Update()
    {
        if (done || !player) return;
        if (driverDownAt >= 0) { if (Time.time - driverDownAt > 2.6f) Blow(true); return; }
        if (Time.time >= nextPath && agent.isOnNavMesh) { nextPath = Time.time + 0.3f; agent.SetDestination(player.position); }
        var d = player.position - transform.position; d.y = 0;
        if (!warned && d.magnitude < 60f) { warned = true; if (owner) owner.CarBombClose(transform.position, d.magnitude); }
        if (d.magnitude < 5.5f) Blow(false);
        else if (Time.time - born > 70f) Blow(false);           // lost its way: it does not wander the district for ever
    }

    void Blow(bool stopped)
    {
        if (done) return; done = true;
        var eng = GetComponent<VehicleEngine>(); if (eng) eng.Kill();
        var p = transform.position + Vector3.up * 0.8f;
        EnemyThreats.Blast(p, 15f, 150f, 12f, null, BlastKind.CarBomb);                     // its fuel (0.35 s on) is in the recording
        EnemyThreats.Blast(p + transform.forward * 1.5f + Vector3.up, 6f, 0f, 0f, null, null, false);   // a second fireball: fuel (seen, heard above)
        if (owner) owner.CarBombDone(stopped);
        // what is left of it: a blackened shell, burning
        if (agent) Destroy(agent);
        var vw = GetComponent<VehicleWheels>(); if (vw) Destroy(vw);
        GameObject wreck = null;
        if (body && body.name.StartsWith("saloon"))
        {
            // the saloon as the fire leaves it: black and rust, no glass, no tyres, the seat frames
            wreck = GunFactory.Saloon(transform, GunFactory.SaloonState.Burnt, 4, Random.Range(0, 1000));
            if (wreck) { wreck.name = "saloon car bomb burnt"; Destroy(body); body = wreck; }
        }
        if (!wreck && Sport)
        {
            // the coupe as the fire leaves it: the glass gone, the man at the wheel with it, the paint charred to a matte
            // soot (TechnicalModel.Burn), sat down on its burnt tyres
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("Pane ")) t.gameObject.SetActive(false);
            if (driver) Destroy(driver.gameObject);
            TechnicalModel.Burn(body.transform);
            body.transform.localPosition += Vector3.down * 0.07f;
            wreck = body;
        }
        if (!wreck)
        {
            foreach (var r in GetComponentsInChildren<Renderer>()) foreach (var m in r.materials) Rp.Color(m, new Color(0.07f, 0.06f, 0.055f));
            foreach (Transform t in GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Pane ")) t.gameObject.SetActive(false);
            if (!body) body = transform.childCount > 0 ? transform.GetChild(0).gameObject : gameObject;
        }
        if (!body.GetComponent<CarFire>()) body.AddComponent<CarFire>();
        Destroy(hp); Destroy(this);
    }
}

// A "technical": a pickup with a heavy gun in its bed, a driver in the cab and a gunner on the gun's seat. It drives
// up to where it has the street, turns broadside (the gun cannot fire through its own cab), and rakes the street in
// bursts. BETWEEN bursts the gun is silent for a few seconds while the gunner finds you again, and after every fourth
// burst for longer while he changes belts - that is when to shoot him, or to put a rocket or a grenade into the truck.
// The two men are targets of their own (SeatedCrew):
//   - the driver, through the windscreen or a side window: the truck rolls to a stop where it is, and the gunner,
//     shaken, looks round for a few seconds before he fires again - wildly;
//   - the gunner: the gun is silent; a driver still alive turns the truck round and drives off out of the fight;
//   - both of them, with the truck still whole: it stands abandoned in the street - the player can climb up to the
//     gun (MountedGun) and turn it on them, and a man of his own takes the wheel.
// Wrecked (enough rounds, a rocket, grenades) it burns, with whoever is in it.
public class Technical : MonoBehaviour
{
    EnemyThreats owner; Transform player; NavMeshAgent agent; Damageable hp; PlayerHealth ph; TechnicalModel.Built m;
    SeatedCrew driver, gunner;
    bool aa, done, silenced, driverDead, fleeing; int level, burst, bursts; float nextPath, nextShot, pauseUntil, born, yawA, pitchA, shakenUntil = -1, fledAt;
    public bool Firing { get; private set; }
    public bool Posted;                 // the opening's truck: holds its place on the Corniche (it moves only if it loses you for long)
    float lostSince = -1;
    public bool Paused => Time.time < pauseUntil;
    public bool GunnerAlive => !silenced && !done;
    public bool DriverAlive => !driverDead && !done;
    public bool Wrecked => done;
    public bool Out => done || silenced || Captured;
    public bool Captured { get; private set; }
    public bool Shaken => !done && !silenced && Time.time < shakenUntil;
    public bool Wild => driverDead && !silenced && !done;
    /// <summary>Both of the crew dead and the truck whole: the player can take the gun.</summary>
    public bool Abandoned => !done && silenced && driverDead && !Captured;
    public Transform Gunner => m?.gunner;
    public Transform DriverMan => m?.driver;
    public TechnicalModel.Built Model => m;
    public bool AntiAircraft => aa;
    public float Health => hp ? hp.health : 0f;
    public static int DriversKilled, Abandons, Fled;
    public static readonly List<Technical> All = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { DriversKilled = Abandons = Fled = 0; CrewSpots = Shifts = Bursts = SuppressRounds = MateRounds = MateHits = 0; Commandeers = ManBrakes = 0; TopPace = 0; Bangs = TailTurns = OrderHalts = 0; LastTailAngle = -1; All.Clear(); }

    public void Init(EnemyThreats o, Transform p, bool antiAircraft, int lvl)
    {
        owner = o; player = p; aa = antiAircraft; level = lvl; born = Time.time; ph = p ? p.GetComponent<PlayerHealth>() : null;
        m = TechnicalModel.Build(transform, aa);
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 1.1f; agent.height = 1.9f; agent.speed = 9f; agent.acceleration = 6f; agent.angularSpeed = 100f; agent.stoppingDistance = 2f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        NoClip.ForVehicle(gameObject, m.yaw).Settle();                                      // never through a wall or a railing
        VehicleWheels.Attach(gameObject, m.body, m.wheels, 0.15f, 34f);                    // the wheels: rolling, the front pair steering, on the ground
        hp = gameObject.AddComponent<Damageable>(); hp.health = aa ? 520f : 420f; hp.fallsOver = false; hp.onHit = _ => { if (hp && hp.health <= 0) Wreck(); else AlertCrew("a round hit the truck"); };
        driver = SeatedCrew.Place("Driver", m.driverSeat, m.driverHandL, m.driverHandR, m.driverFootL, m.driverFootR, true, 70f);
        gunner = SeatedCrew.Place("Gunner", m.gunnerSeat, m.gunnerHandL, m.gunnerHandR, m.gunnerFootL, m.gunnerFootR, false, 60f);
        m.driver = driver.transform; m.gunner = gunner.transform;
        driver.onDeath = _ => DriverDown(); gunner.onDeath = _ => GunnerDown();
        driver.onWound = _ => AlertCrew("the driver was hit"); gunner.onWound = _ => AlertCrew("the gunner was hit");
        // the gunner's eye behind his sight; the feed his left hand goes to for a new belt
        gunner.sight = m.eye;
        if (m.cradle) { feedPt = new GameObject("gunner feed").transform; feedPt.SetParent(m.cradle, false); feedPt.localPosition = aa ? new Vector3(-0.36f, 0.16f, -0.10f) : new Vector3(-0.20f, 0.14f, -0.30f); gunner.feed = feedPt; }
        scanDir = Random.value < 0.5f ? -1 : 1; scanHold = 0f;
        VehicleEngine.Attach(gameObject, VehicleEngine.Kind.Technical, agent, player);     // heard coming: a deep diesel
        All.Add(this); MountedGun.Ensure(player);
    }

    void OnDestroy() => All.Remove(this);

    /// <summary>For the probes: held still for a picture (no driving, no shooting).</summary>
    public void ProbeHold(bool hold) { enabled = !hold; if (agent && agent.isOnNavMesh) agent.isStopped = hold; }

    void Update()
    {
        if (done) return;
        if (Captured) { Commandeered(); return; }
        if (!player) return;
        float now = Time.time;
        if (silenced) { if (fleeing) Flee(now); return; }
        float dt = Time.deltaTime; var P = Difficulty.P; level = (int)Difficulty.Current;
        if (!pcw) { pcw = player.GetComponent<PlayerController>(); pcc = player.GetComponent<CharacterController>(); }
        if (MissionDirector.Infiltrating && !Spotted) { Watch(now, dt); return; }
        var tgt = player.position + Vector3.up * 1.0f; var eye = m.yaw.position + Vector3.up * 0.25f; float dist = Vector3.Distance(eye, tgt);
        bool line = !Physics.Linecast(eye, tgt, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || h.collider.transform.IsChildOf(player) || h.collider.transform.IsChildOf(transform);
        // he has you / he has lost you: the first burst waits his reaction (Difficulty: heavyReactSec); behind cover he
        // puts one short burst where you went, then turns on the men who came with you
        if (line) { if (!hadLine) lineSince = now; lastSeenAt = tgt; everSeen = true; lostAt = -1; }
        else if (hadLine) { lostAt = now; suppressLeft = 1; burst = 0; }
        hadLine = line;
        SquadMateAI foe = null; var aim = tgt; bool blind = false;
        if (!line)
        {
            if (lostAt >= 0 && now - lostAt < 5f && suppressLeft > 0 && !Wild) { aim = lastSeenAt; blind = true; }
            else if ((foe = FoeInSight(now, eye)) != null) aim = foe.transform.position + Vector3.up * 1.1f;
            else if (everSeen) aim = lastSeenAt;                    // nobody in sight: the gun stays where he last saw you (it used to follow you through the walls)
        }
        bool canAim = line || blind || foe; float aimDist = Vector3.Distance(eye, aim);
        bool stand = line && dist < 80f;
        bool shifting = now < moveUntil;
        // comes on until it has the street, then stands; moves again if you get out of its sight. No driver: it stays
        if (now >= nextPath && agent && agent.isOnNavMesh)
        {
            nextPath = now + 0.4f;
            if (Posted) lostSince = line ? -1 : lostSince < 0 ? now : lostSince;
            bool hold = Posted && (lostSince < 0 || now - lostSince < 25f);        // the posted truck moves only when it has lost you for a while
            // (13 Dec 2026, defect 246: stopped with no driver, it was still shoved 1.25 m by our men's agents walking through its
            //  radius - an agent of low priority gives way. A dead truck gives way to nobody)
            if (driverDead) { agent.isStopped = true; agent.updateRotation = false; moveUntil = 0; agent.avoidancePriority = 0; agent.velocity = Vector3.zero; }
            else if (shifting) { if (Vector3.Distance(transform.position, shiftTo) < 2.6f) moveUntil = 0; }                 // opening the angle (see below)
            else if (hold) { agent.isStopped = true; agent.updateRotation = false; }
            else { agent.isStopped = stand; agent.updateRotation = !stand; if (!stand) agent.SetDestination(player.position); }
        }
        // the gun: round on its pedestal, up and down in its cradle
        var local = m.body.InverseTransformDirection((aim - m.yaw.position).normalized);
        float rawPitch = -Mathf.Asin(Mathf.Clamp(local.y, -1, 1)) * Mathf.Rad2Deg;
        float wantYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, wantPitch = Mathf.Clamp(rawPitch, -70f, 12f);
        float lowest0 = -GunClearance.MinUp(m, wantYaw);
        bool cabInWay = !Wild && line && wantPitch - lowest0 > 4f;               // the cab between the barrels and you, were the gun on you
        var flat = Vector3.ProjectOnPlane(tgt - transform.position, Vector3.up).normalized;
        if (stand && !shifting && flat != Vector3.zero && !driverDead)
        {
            // broadside on: whichever side is nearer (quicker when the cab is in the gunner's way)
            var side = Vector3.Cross(Vector3.up, flat); if (Vector3.Dot(side, transform.forward) < 0) side = -side;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(side), (cabInWay ? 55f : 38f) * dt);
        }
        bool shaken = now < shakenUntil;
        if (shaken)
        {
            // the driver is hit: the gunner looks round, swings the gun one way and the other, does not fire
            wantYaw = yawA + Mathf.Sin(now * 1.7f) * 60f; wantPitch = -6f + Mathf.Sin(now * 2.3f) * 8f;
            if (gunner) { gunner.headYaw = Mathf.Sin(now * 2.6f) * 55f; gunner.look = null; }
        }
        bool changing = now < pauseUntil && pauseUntil - now > 0.6f && beltChange;
        yawA = Mathf.MoveTowardsAngle(yawA, wantYaw, (changing ? 0f : P.turretYawSpeed * (shaken ? 0.6f : 1f)) * dt);
        pitchA = Mathf.MoveTowards(pitchA, changing ? -18f : wantPitch, Mathf.Max(30f, P.turretYawSpeed * 0.7f) * dt);       // muzzles up while he works on the feed
        m.yaw.localRotation = Quaternion.Euler(0, yawA, 0); m.cradle.localRotation = Quaternion.Euler(pitchA, 0, 0);
        pitchA = Mathf.Min(pitchA, -GunClearance.MinUp(m, yawA));             // over the cab, not through it (GunClearance)
        m.cradle.localRotation = Quaternion.Euler(pitchA, 0, 0);
        GunClearance.Sway(m, dt);                                              // the truck rocks on its springs as he fires
        // where the cab hides the target the barrels can only go over it: a man spraying wildly fires anyway (high, over
        // the roof), an aimed burst is held unless the target sits just above the cab's line
        float lowest = -GunClearance.MinUp(m, yawA), canPitch = Mathf.Min(wantPitch, lowest);
        bool overCab = !Wild && wantPitch - lowest > 4f;
        // right under his barrels (they go no lower than 12 degrees): he cannot bring them on to you
        // (to his chest as he is - on his feet, crouched, flat: the gun's pedestal is only 1.3 m up, and measured to a
        // standing man's chest the angle never passed 18 degrees outside the truck's own bed. Past the 12 the cradle
        // allows, the rounds went over his head and were counted on him all the same)
        float chestUp = pcw ? (pcw.prone ? 0.25f : pcw.crouch ? 0.6f : 1.0f) : 1.0f;
        var lowAim = m.body.InverseTransformDirection((player.position + Vector3.up * chestUp - m.yaw.position).normalized);
        bool under = line && !Wild && -Mathf.Asin(Mathf.Clamp(lowAim.y, -1, 1)) * Mathf.Rad2Deg > 13.5f;
        bool reacted = lineSince >= 0 && now - lineSince >= P.heavyReactSec * (Wild ? 2f : 1f);
        Firing = !shaken && canAim && (!line || reacted) && !under && aimDist < 170f && !overCab && Mathf.Abs(Mathf.DeltaAngle(yawA, wantYaw)) < (Wild ? 12f : 5f) && Mathf.Abs(pitchA - canPitch) < (Wild ? 10f : 5f);
        // under the barrels for a moment: the driver pulls the truck away along its own line, a dozen metres, and the
        // angle is open again (the posted truck too - this is the one thing it leaves its place for at once)
        underSince = under ? (underSince < 0 ? now : underSince) : -1;
        if (underSince >= 0 && now - underSince > 0.8f && !driverDead && !shifting && now >= moveCool && agent && agent.isOnNavMesh) Shift(now);
        CrewLife(now, dt, changing, shaken, line ? tgt : (Vector3?)null);
        if (now < pauseUntil) { Firing = false; return; }
        beltChange = false;
        if (!Firing || now < nextShot) { if (!Posted && now - born > 240f && !line && !driverDead) Wreck(); return; }
        // controlled bursts: three to six from the twin 23, six to twelve from the 14.5 (they were 12-20 and 8-14: a hose)
        if (burst <= 0) { burst = aa ? Random.Range(3, 7) : Random.Range(6, 13); if (blind) burst = Mathf.Min(burst, aa ? 4 : 8); }
        nextShot = now + (aa ? 0.085f : 0.105f);
        var mz = (burst & 1) == 0 ? m.muzzleA : m.muzzleB;
        // a heavy gun on a rocking truck: it walks its fire on to you; cover stops it. Without his driver he sprays
        float chance = Mathf.Lerp(0.2f, 0.04f, Mathf.InverseLerp(25f, 150f, aimDist)) * P.heavyAccScale * (Wild ? 0.35f : 1f);
        float spread = Mathf.Lerp(1.2f, 4f, aimDist / 120f) * (Wild ? 2.2f : 1f) / Mathf.Sqrt(Mathf.Max(0.3f, P.heavyAccScale));
        var scatter = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.6f, 0.9f), Random.Range(-1f, 1f)) * spread;
        Vector3 end; bool hit = false;
        if (line)
        {
            // his lead on a running man: a beginner's fire falls behind him, the best gunner's is on him
            float lead = Mathf.Clamp01(level / 3f);
            // (measured, -tacticsprobe -hitrate: one miss in nine met him all the same - the scatter is thrown round the
            // man and his body is 0.7 m of it - so a beginner's gun hit with 20 rounds in 100 for the 11 written here,
            // as an advanced one's did, and a knee was worth nothing. Now a miss is a miss: it goes by him 0.65 m or
            // more to one side, and the chance carries the share the strays used to add at the middle levels)
            chance *= HitShare;
            if (pcw && pcw.crouch) chance *= 0.6f; if (pcw && pcw.Speed > 3f) chance *= Mathf.Lerp(0.55f, 0.92f, lead);
            hit = Random.value < chance;
            var vel = pcc ? pcc.velocity : Vector3.zero; vel.y = 0;
            end = hit ? tgt : tgt - vel * Mathf.Lerp(0.4f, 0f, lead) + scatter;
            if (!hit)
            {
                var los = tgt - mz.position; var across = Vector3.Cross(Vector3.up, los).normalized; var to = end - mz.position;
                float k = Mathf.Clamp(los.sqrMagnitude / Mathf.Max(0.01f, Vector3.Dot(to, los)), 0.3f, 4f);        // (the round is a ray: where it passes at his range, not where it was sent)
                end += across * ((Vector3.Dot(to * k - los, across) >= 0 ? MissWide : -MissWide) / k);
            }
        }
        else if (foe) { hit = Random.value < chance * 0.5f; end = hit ? aim : aim + scatter; }
        else end = aim + scatter * 0.6f;                                        // into the cover you went behind
        var dir = (end - mz.position).normalized; var stop = mz.position + dir * 260f;
        bool met = Physics.Raycast(mz.position, dir, out var rh, 260f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (met)
        {
            stop = rh.point;
            var sq = rh.collider.GetComponentInParent<SquadMateAI>();
            if (rh.collider.transform.IsChildOf(player)) { if (ph) ph.Damage(aa ? Random.Range(16f, 24f) : Random.Range(10f, 16f), transform.position); }
            else if (sq) { if (!sq.IsDown) { sq.TakeDamage(Mathf.Lerp(P.damageMin, P.damageMax, Random.value) * 1.6f); MateHits++; } }
            else if (!rh.collider.transform.IsChildOf(transform) && CarDamage.Hit(rh, dir, true) == CarDamage.None) CombatFx.Impact(rh, dir);
        }
        if (line && ProbeRound != null) ProbeRound(end, hit, met && rh.collider.transform.IsChildOf(player));
        // (a squad mate's body is a trigger, which the ray does not meet: a round that was on him and met nothing nearer has hit him)
        if (foe && hit && !foe.IsDown && (!met || rh.distance > Vector3.Distance(mz.position, aim) - 0.4f)) { stop = aim; foe.TakeDamage(Mathf.Lerp(P.damageMin, P.damageMax, Random.value) * 1.6f); MateHits++; }
        CombatFx.Tracer(mz.position, stop, false, true); CombatFx.Muzzle(mz.position, dir, true, false); CombatAudio.Shot(aa ? CombatAudio.Hmg : CombatAudio.Kpv, mz.position, false); GunClearance.Kick(m);
        if (gunner) gunner.Kick();                                              // his shoulders take it
        EnemyThreats.TechnicalRounds++; beltRounds++; if (FirstRoundAt < 0) FirstRoundAt = now;
        if (blind) SuppressRounds++; else if (foe) MateRounds++;
        if (--burst <= 0)
        {
            // between bursts a moment to lay the gun again; after three of them a few seconds to find you again; a new belt
            // when this one is through (56 rounds of 23 mm, 44 of 14.5)
            bursts++; Bursts++; beltChange = beltRounds >= (aa ? 56 : 44); if (beltChange) beltRounds = 0;
            bool longPause = beltChange || blind || bursts % 3 == 0;
            if (blind) suppressLeft = 0;
            pauseUntil = now + (beltChange ? Random.Range(6.5f, 9f) : longPause ? Random.Range(2.2f, 3.6f) : Random.Range(0.5f, 1.0f)) * Mathf.Lerp(1.15f, 0.9f, level / 3f);
            if (longPause) EnemyThreats.TechnicalPauses++;
            if (beltChange && owner) owner.BeltChange();
        }
    }
    bool beltChange;

    // ---------------------------------------------------------------------------------------------------------
    // the crew awake: their watch before the fight, their senses, what their bodies do (SeatedCrew shows it)
    // ---------------------------------------------------------------------------------------------------------
    // The two men used to be props until the first shot: during the infiltration Update returned at once (the gun
    // nodding +-35 degrees on a sine), and seated men carry no EnemyAI - so a player could walk up to the tailgate and
    // stand beside a gunner "asleep" on his breech. Now, while nobody knows the player is there:
    //   - the gunner sweeps his gun round with halts, and looks about him; the driver watches the glass and both
    //     side windows. How wide and how fast: the difficulty (an arc, half the circle, all the way round);
    //   - each man SEES with his own eyes, the way his head is turned (Difficulty.visionHalfAngle either side of it),
    //     as the men on foot do: he notices over time - sooner near, sooner a standing or moving man
    //     (x Difficulty.awarenessRate), out to 45 m. The gun stops and comes round on what he half-saw;
    //   - inside Difficulty.instantDetectDist, with a clear line, they have a man who is on his feet at once -
    //     whichever way they face (a crouched man gets nearer, one flat on the ground nearer still);
    //   - a shot heard, a blast, a round into the truck or into one of them: they know.
    // Knowing, they shout (every man within 45 m is told where), the infiltration is over (MissionDirector reads
    // Spotted), and the gun comes round and fires after the gunner's reaction time.
    PlayerController pcw; CharacterController pcc; Transform feedPt;
    float crewAware, nextSense, lastSense, suspectUntil, scanTo, scanHold, gHead, gHeadTo, gHeadHold, dHead, dHeadTo, dHeadHold, lastYawT, lastSpeedT, steerA, swayA;
    float lineSince = -1, lostAt = -1, underSince = -1, moveUntil, moveCool, nextFoe; int scanDir = 1, suppressLeft, beltRounds; bool hadLine, everSeen;
    Vector3 suspectAt, lastSeenAt, shiftTo; SquadMateAI foeNow;
    static readonly RaycastHit[] rayBuf = new RaycastHit[24];
    /// <summary>How far the crew are towards seeing the player, 0-1 (the infiltration's "someone is looking your way").</summary>
    public float Awareness => crewAware;
    /// <summary>The crew have seen (or heard, or felt) the player during the infiltration.</summary>
    public bool Spotted { get; private set; }
    public float SpottedAt { get; private set; } = -1;
    public string SpottedBy { get; private set; } = "";
    [System.NonSerialized] public float FirstRoundAt = -1;
    public static int CrewSpots, Shifts, Bursts, SuppressRounds, MateRounds, MateHits;
    /// <summary>For the probes: every round fired at the player himself - where it was sent, whether it was rolled a hit, whether it met him.</summary>
    public static System.Action<Vector3, bool, bool> ProbeRound;
    /// <summary>The heavy gun on the player: x its chance (see where it fires), and how wide of him a miss goes at the least, metres.</summary>
    public const float HitShare = 1.4f, MissWide = 0.65f;
    /// <summary>The most any crew still unaware has made of the player; the first crew that has spotted him.</summary>
    public static float Worry { get { float w = 0; foreach (var t in All) if (t && !t.Out && !t.Spotted) w = Mathf.Max(w, t.crewAware); return w; } }
    public static Technical Spotter { get { foreach (var t in All) if (t && t.Spotted && !t.done) return t; return null; } }
    /// <summary>For the probes: the crew know nothing again.</summary>
    public void ProbeForget() { yawA = 0; scanTo = 0; scanHold = Time.time + 2f; if (m != null && m.yaw) m.yaw.localRotation = Quaternion.identity; crewAware = 0; Spotted = false; SpottedAt = FirstRoundAt = -1; SpottedBy = ""; lineSince = lostAt = -1; hadLine = everSeen = false; suspectUntil = 0; burst = 0; pauseUntil = 0; suppressLeft = 0; }

    void Watch(float now, float dt)
    {
        var P = Difficulty.P; int lv = Mathf.Clamp(level, 0, 3);
        if (agent && agent.isOnNavMesh) agent.isStopped = true; Firing = false;
        if (now >= nextSense) { float sdt = Mathf.Clamp(now - lastSense, 0f, 0.3f); lastSense = now; nextSense = now + 0.1f; Sense(P, sdt, now); if (Spotted) return; }
        // the gun on watch: to a bearing, a halt, the next - an arc over the bonnet on the easiest level, half the circle
        // on the second, all the way round on the two hardest. On what he half-saw it comes round and stays
        bool suspicious = crewAware > 0.18f && now < suspectUntil; float wantYaw;
        if (suspicious)
        {
            var l = m.body.InverseTransformDirection((suspectAt + Vector3.up - m.yaw.position).normalized);
            wantYaw = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg; scanHold = now + 1.5f; scanTo = wantYaw;
        }
        else
        {
            if (scanHold < 0 && Mathf.Abs(Mathf.DeltaAngle(yawA, scanTo)) < 1f) scanHold = now + Random.Range(1.4f, 3.6f) * Mathf.Lerp(1.2f, 0.45f, lv / 3f);
            if (scanHold >= 0 && now >= scanHold)
            {
                scanHold = -1;
                if (lv <= 1) { scanDir = -scanDir; scanTo = scanDir * (lv == 0 ? Random.Range(40f, 65f) : Random.Range(60f, 90f)); }
                else { if (Random.value < 0.15f) scanDir = -scanDir; scanTo = Mathf.DeltaAngle(0f, yawA + scanDir * Random.Range(55f, 110f)); }
            }
            wantYaw = scanTo;
        }
        yawA = Mathf.DeltaAngle(0f, Mathf.MoveTowardsAngle(yawA, wantYaw, (suspicious ? P.turretYawSpeed * 0.6f : Mathf.Lerp(14f, 34f, lv / 3f)) * dt));
        pitchA = Mathf.MoveTowards(pitchA, -3f, 20f * dt);
        m.yaw.localRotation = Quaternion.Euler(0, yawA, 0);
        pitchA = Mathf.Min(pitchA, -GunClearance.MinUp(m, yawA)); m.cradle.localRotation = Quaternion.Euler(pitchA, 0, 0);
        // their heads: the gunner looks about him over his gun; the driver from the glass to one window, to the other
        // (on the hardest level to the side the gun is not covering)
        float pace = Mathf.Lerp(0.8f, 1.7f, lv / 3f);
        Vector3? at = suspicious ? suspectAt + Vector3.up * 1.2f : (Vector3?)null;
        if (gunner && !silenced)
        {
            gunner.working = false; gunner.look = at; gunner.headPitch = Mathf.Clamp(pitchA * 0.8f, -30f, 12f);
            gunner.headYaw = Glance(ref gHead, ref gHeadTo, ref gHeadHold, now, dt, lv == 0 ? 45f : 70f, pace, 0f);
        }
        if (driver && !driverDead)
        {
            driver.look = at; driver.headPitch = 0f;
            driver.headYaw = Glance(ref dHead, ref dHeadTo, ref dHeadHold, now, dt, 72f, pace, lv >= 3 ? -Mathf.Sign(yawA) : 0f);
            driver.steer = steerA = Mathf.Lerp(steerA, 0f, 1f - Mathf.Exp(-4f * dt)); driver.sway = swayA = Mathf.Lerp(swayA, 0f, 1f - Mathf.Exp(-4f * dt));
        }
        lastYawT = transform.eulerAngles.y; lastSpeedT = 0f;
    }

    // a head on watch: ahead, then to one side, a look held, the next (prefer: -1 the left side, +1 the right, 0 either)
    static float Glance(ref float cur, ref float to, ref float hold, float now, float dt, float wide, float pace, float prefer)
    {
        if (now >= hold)
        {
            hold = now + Random.Range(1.3f, 3.8f) / pace; float r = Random.value;
            float sideSign = prefer != 0f && Random.value < 0.7f ? prefer : Random.value < 0.5f ? -1f : 1f;
            to = r < 0.34f ? Random.Range(-10f, 10f) : sideSign * Random.Range(wide * 0.55f, wide);
        }
        cur = Mathf.MoveTowards(cur, to, 150f * dt * Mathf.Clamp(Mathf.Abs(to - cur) / 30f, 0.12f, 1f));       // eased in to the look
        return cur;
    }

    void Sense(in Difficulty.Profile P, float sdt, float now)
    {
        if (DiverIntro.Running || (ph && ph.Dead)) return;
        bool prone = pcw && pcw.prone, crouch = pcw && pcw.crouch; float v = pcw ? pcw.Speed : 0f;
        // an unsilenced shot within earshot
        if (WeaponController.LastShotTime > born && now - WeaponController.LastShotTime < 0.6f && WeaponController.LastShotHeard >= Vector3.Distance(transform.position, player.position)) { AlertCrew("heard the shot"); return; }
        float tall = prone ? 0.35f : crouch ? 0.95f : 1.55f;
        Vector3 head = player.position + Vector3.up * tall, chest = player.position + Vector3.up * tall * 0.62f;
        // on his feet he is theirs inside the full distance; crouched he gets nearer, creeping nearer still, flat nearest
        float inst = Mathf.Max(1.5f, P.instantDetectDist * (prone ? 0.25f : crouch ? (v < 2.6f ? 0.45f : 0.7f) : 1f));
        float best = 0f; string who = "", near = "";
        for (int i = 0; i < 2; i++)
        {
            var man = i == 0 ? gunner : driver; if (!man || man.Dead || (i == 0 ? silenced : driverDead)) continue;
            var eye = man.EyePos; var to = head - eye; float d = to.magnitude; if (d > 45f) continue;
            float angle = Vector3.Angle(man.LookDir, to); bool close = d < inst;
            if (!close && angle > P.visionHalfAngle) continue;
            if (!Clear(eye, head) && !Clear(eye, chest)) continue;
            string nm = i == 0 ? "gunner" : "driver";
            if (close) { near = near.Length > 0 ? near + " and " + nm : nm; continue; }
            // as the men on foot notice (EnemyAI.Look): about 1.6 a second at 4 m, 0.4 at 20 m, 0.08 at 40 m, x the level
            float k = 2.2f * Mathf.Exp(-d / 12.5f) * P.awarenessRate * (prone ? 0.18f : crouch ? 0.42f : 1f);
            k *= v < 0.3f ? 0.5f : v > 4.2f ? 2.4f : Mathf.Lerp(0.8f, 1.5f, Mathf.InverseLerp(0.3f, 4.2f, v));
            k *= Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(angle / P.visionHalfAngle));
            if (k > best) { best = k; who = nm; }
        }
        if (near.Length > 0) { SpottedBy = near; AlertCrew($"the {near} had the player at once"); return; }
        if (best > 0f) { crewAware += best * sdt; suspectAt = player.position; suspectUntil = now + 3.5f; }
        else crewAware = Mathf.Max(0f, crewAware - sdt * 0.12f);
        if (crewAware >= 1f) { SpottedBy = who; AlertCrew($"the {who} made the player out"); }
    }

    // a clear line from a man's eye: past his own truck (he leans, he looks over it), past glass and other men
    bool Clear(Vector3 eye, Vector3 at)
    {
        var d = at - eye; float len = d.magnitude; if (len < 0.3f) return true; d /= len;
        bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
        int n = Physics.RaycastNonAlloc(eye, d, rayBuf, len - 0.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Physics.queriesHitBackfaces = back;
        for (int i = 0; i < n; i++)
        {
            var c = rayBuf[i].collider; var t = c.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(player) || c.name.StartsWith("Pane ") || NoClip.IsMan(c)) continue;
            return false;
        }
        return true;
    }

    /// <summary>The crew know: a shout to every man within 45 m, and the infiltration is over.</summary>
    void AlertCrew(string why)
    {
        if (Spotted || done || !MissionDirector.Infiltrating || !player) return;
        crewAware = 1f; Spotted = true; SpottedAt = Time.time; CrewSpots++; lineSince = -1; hadLine = false; FirstRoundAt = -1;
        if (SpottedBy.Length == 0) SpottedBy = "crew";
        Debug.Log($"[stealth] technical crew: {why} at {Vector3.Distance(transform.position, player.position):F0} m ({Difficulty.Current})");
        foreach (var e in EnemyAI.All) if (e && !e.IsDead && !e.Alerted && Vector3.Distance(e.transform.position, transform.position) < 45f) e.Alert(player.position);
        foreach (var t in All) if (t && t != this && Vector3.Distance(t.transform.position, transform.position) < 45f) t.AlertCrew("the next crew shouted");
    }

    /// <summary>A blast (Ordnance): the crews near it know they are in a fight.</summary>
    public static void HeardBlast(Vector3 p, float radius)
    {
        if (!MissionDirector.Infiltrating) return;
        foreach (var t in All) if (t && Vector3.Distance(t.transform.position, p) < Mathf.Max(60f, radius * 8f)) t.AlertCrew("heard the blast");
    }

    // the men who came with the player (his squad, the carrier's men): the nearest one in the gunner's sight
    SquadMateAI FoeInSight(float now, Vector3 eye)
    {
        if (now < nextFoe) return foeNow && !foeNow.IsDown ? foeNow : null;
        nextFoe = now + 0.5f; foeNow = null; float best = 120f;
        for (int li = 0; li < 2; li++) foreach (var sm in li == 0 ? SquadManager.Mates : SquadManager.Troopers)
        {
            if (!sm || sm.IsDown || !sm.gameObject.activeInHierarchy || (mate && sm.gameObject == mate.gameObject)) continue;
            var at = sm.transform.position + Vector3.up * 1.1f; float d = Vector3.Distance(eye, at);
            if (d < best && Clear(eye, at)) { best = d; foeNow = sm; }
        }
        return foeNow;
    }

    // out from under the barrels: a dozen metres along the truck's own line, away from the player (the other way if
    // that one is shut), without turning - backing off or pulling ahead
    void Shift(float now)
    {
        float sign = Vector3.Dot(transform.position - player.position, transform.forward) >= 0 ? 1f : -1f;
        for (int i = 0; i < 2; i++, sign = -sign)
        {
            var to = transform.position + transform.forward * sign * 14f;
            if (!NavMesh.SamplePosition(to, out var nh, 3f, NavMesh.AllAreas) || NavMesh.Raycast(transform.position, nh.position, out _, NavMesh.AllAreas)) continue;
            shiftTo = nh.position; moveUntil = now + 4.5f; moveCool = now + 9f; Shifts++;
            agent.isStopped = false; agent.updateRotation = false; agent.SetDestination(shiftTo);
            Debug.Log($"[technical] the driver {(sign > 0 ? "pulls ahead" : "backs off")} to open the gunner's angle (the player {Vector3.Distance(transform.position, player.position):F0} m off, under the barrels)");
            return;
        }
        moveCool = now + 3f;
    }

    // what the two men's bodies do in the fight: the gunner's head with his barrels, his hand to the feed for a new
    // belt; the driver's hands round with the wheel, his body with the truck, his eyes on the man they are fighting
    // (on the road when he drives)
    void CrewLife(float now, float dt, bool changing, bool shaken, Vector3? threat)
    {
        if (gunner && !silenced)
        {
            gunner.working = changing; gunner.headPitch = Mathf.Clamp(pitchA * 0.8f, -30f, 12f);
            if (!shaken) { gunner.headYaw = 0f; gunner.look = null; }
        }
        if (driver && !driverDead)
        {
            float yaw = transform.eulerAngles.y, rate = dt > 1e-4f ? Mathf.DeltaAngle(lastYawT, yaw) / dt : 0f; lastYawT = yaw;
            float sp = agent && agent.isOnNavMesh ? Vector3.Dot(agent.velocity, transform.forward) : 0f, acc = dt > 1e-4f ? (sp - lastSpeedT) / dt : 0f; lastSpeedT = sp;
            steerA = Mathf.Lerp(steerA, Mathf.Clamp(rate * 1.4f * (sp < -0.3f ? -1f : 1f), -60f, 60f), 1f - Mathf.Exp(-6f * dt));
            swayA = Mathf.Lerp(swayA, Mathf.Clamp(-acc * 0.9f, -4f, 6f), 1f - Mathf.Exp(-5f * dt));
            driver.steer = steerA; driver.sway = swayA; driver.headPitch = 0f;
            bool driving = Mathf.Abs(sp) > 1.5f;
            driver.look = driving ? null : threat; driver.headYaw = driving ? Mathf.Clamp(steerA * 0.6f, -40f, 40f) : 0f;
        }
    }

    // the gunner is dead and the driver is not: he turns the truck round and gets out of the fight
    void Flee(float now)
    {
        if (!agent || !agent.isOnNavMesh) return;
        if (now >= nextPath)
        {
            nextPath = now + 1.0f; agent.isStopped = false; agent.updateRotation = true; agent.speed = 11f;
            var away = transform.position + (transform.position - player.position).normalized * 70f;
            if (NavMesh.SamplePosition(away, out var nh, 25f, NavMesh.AllAreas)) agent.SetDestination(nh.position);
        }
        // gone round a corner and far enough: out of this fight
        var cam = Camera.main;
        if (now - fledAt > 14f && Vector3.Distance(transform.position, player.position) > 90f && cam)
        {
            var vp = cam.WorldToViewportPoint(transform.position);
            if (vp.z < 0 || vp.x < -0.1f || vp.x > 1.1f || Physics.Linecast(cam.transform.position, transform.position + Vector3.up, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            { Fled++; Debug.Log($"[technical] the driver got away with it at {now:F0} s"); Destroy(gameObject); }
        }
    }

    void DriverDown()
    {
        if (done || driverDead) return;
        driverDead = true; DriversKilled++; AlertCrew("the driver went down");
        if (agent && agent.isOnNavMesh) { agent.isStopped = true; agent.updateRotation = false; agent.velocity *= 0.3f; }
        fleeing = false;
        if (!silenced) { shakenUntil = Time.time + Random.Range(3.5f, 5.5f); pauseUntil = 0; burst = 0; }
        var eng = GetComponent<VehicleEngine>(); if (eng && silenced) eng.Kill();
        if (owner) owner.DriverDown(silenced);
        if (Abandoned) { Abandons++; if (owner) owner.TechnicalAbandoned(); }
    }

    void GunnerDown()
    {
        if (done || silenced) return; silenced = true; Firing = false; AlertCrew("the gunner went down");
        m.cradle.localRotation = Quaternion.Euler(-26f, 0, 0);
        if (owner) owner.GunnerDown();
        if (!driverDead) { fleeing = true; fledAt = Time.time; nextPath = 0; }
        else
        {
            if (agent && agent.isOnNavMesh) agent.isStopped = true;
            var eng = GetComponent<VehicleEngine>(); if (eng) eng.Kill();
            Abandons++; if (owner) owner.TechnicalAbandoned();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // taken: the player on the gun, a man of his own at the wheel (MountedGun drives this)
    // ---------------------------------------------------------------------------------------------------------
    SeatedCrew mate; Transform mateWas; Vector3? goal; float contactUntil, nextGoal; public static int Commandeers, ManBrakes; public static float TopPace;
    public SeatedCrew Mate => mate;
    public bool Stopped => !agent || !agent.isOnNavMesh || agent.isStopped || agent.velocity.magnitude < 0.3f;
    public string DriveState { get; private set; } = "";

    /// <summary>The dead are pulled out; the player takes the gun; "mateGo" (a squad mate, or null) takes the wheel.</summary>
    public SeatedCrew DriverCrew => driver;
    public SeatedCrew GunnerCrew => gunner;
    public void Commandeer(GameObject mateGo, bool deadOut = false)
    {
        if (!Abandoned) return;
        Captured = true; Commandeers++; Firing = false;
        // the dead out on the road, on the far side from the fight (the cinematic has already put them there)
        var side = transform.right * (Vector3.Dot(transform.right, (player.position - transform.position)) > 0 ? -1f : 1f);
        if (!deadOut) foreach (var c in new[] { driver, gunner })
            if (c) c.Unseat(Ground(transform.position + side * 2.1f + transform.forward * (c == driver ? 0.6f : -1.6f)), Quaternion.LookRotation(transform.forward), true);
        driver = gunner = null; m.driver = m.gunner = null;
        if (mateGo)
        {
            mate = SeatedCrew.Mate(mateGo, m.driverSeat, m.driverHandL, m.driverHandR, m.driverFootL, m.driverFootR);
            var eng = GetComponent<VehicleEngine>(); if (eng) eng.Revive();
        }
        if (agent) { agent.enabled = true; agent.speed = 3.5f; agent.acceleration = 2.6f; agent.angularSpeed = 70f; agent.stoppingDistance = 4f; agent.autoBraking = true; agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance; agent.avoidancePriority = 1; }      // the men give way to it, never shove it (halted on the gunner's word it stays put); moving off gently: the pace comes up as the road opens (Commandeered)
        hp.health = Mathf.Max(hp.health, 160f);
        if (owner) owner.Commandeered(mate != null);
    }

    /// <summary>The player gets off: the mate gets out too and goes back to the squad.</summary>
    public SeatedCrew Release()
    {
        var mt = mate; mate = null; Ordered = Order.Auto;
        if (agent && agent.isOnNavMesh) agent.isStopped = true;
        Captured = false;  // abandoned again: it can be taken again
        return mt;
    }

    static Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var h, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.point : p;

    // ---- the gunner's fist on the cab roof (MountedGun, F): the old way of talking to the man at the wheel ----
    //   one bang (moving on, or standing):  "give them the tail" - he pulls out to a place 9-15 m off, driving away
    //                                       from the threat so the truck comes to rest with its bed, the gun's clear
    //                                       arc over the tailgate, toward it (the cab is no longer in the way)
    //   a bang while he is doing that:      "stop!" - he brakes hard but steadily and holds where he is
    //   standing on your order with nothing within 70 m for 20 s, he takes the truck on toward the objective again
    public enum Order { Auto, Turning, Halted }
    public Order Ordered { get; private set; }
    public Vector3 OrderThreat { get; private set; }
    Vector3 orderGoal; float orderAt, quietSince = -1, slowSince = -1;
    public static int Bangs, TailTurns, OrderHalts; public static float LastTailAngle = -1;

    /// <summary>The fist on the roof: what the driver does with it ("tail", "halt", "none" with no driver).</summary>
    public string Bang(Vector3 look)
    {
        if (!Captured || !mate || done) return "none";
        Bangs++; orderAt = Time.time;
        slowSince = -1f;
        if (Ordered == Order.Turning) { Ordered = Order.Halted; OrderHalts++; quietSince = -1; return "halt"; }
        // the threat: the nearest of them that are alive (up to three, within 160 m); none, where the gun is looking
        var near = EnemyAI.All.Where(e => e && !e.IsDead && Vector3.Distance(e.transform.position, transform.position) < 160f)
                               .OrderBy(e => Vector3.Distance(e.transform.position, transform.position)).Take(3).ToList();
        Vector3 threat = near.Count > 0 ? near.Aggregate(Vector3.zero, (a, e) => a + e.transform.position) / near.Count : transform.position + look * 60f;
        OrderThreat = threat;
        var away = transform.position - threat; away.y = 0; if (away.sqrMagnitude < 0.01f) away = -transform.forward; away.Normalize();
        bool found = false;
        foreach (float d in new[] { 12f, 9f, 15f })
        {
            foreach (float a in new[] { 0f, 25f, -25f, 50f, -50f, 75f, -75f })
            {
                var want = transform.position + Quaternion.Euler(0, a, 0) * away * d;
                if (!NavMesh.SamplePosition(want, out var nh, 3f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(transform.position, nh.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                float len = 0; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                if (len > d * 2f + 6f) continue;
                orderGoal = nh.position; found = true; break;
            }
            if (found) break;
        }
        if (!found) { Ordered = Order.Halted; OrderHalts++; return "halt"; }        // nowhere to go: he holds
        Ordered = Order.Turning; TailTurns++; goal = orderGoal;
        if (agent && agent.isOnNavMesh) { agent.isStopped = false; agent.SetDestination(orderGoal); }
        return "tail";
    }

    /// <summary>The angle between the truck's tail and the threat it was ordered to give it to (0: square on).</summary>
    public float TailAngle()
    {
        var to = OrderThreat - transform.position; to.y = 0;
        return to.sqrMagnitude < 0.01f ? -1f : Vector3.Angle(-transform.forward, to);
    }

    void Commandeered()
    {
        if (!agent || !agent.isOnNavMesh || !mate) { DriveState = mate ? "no road" : "no driver: the truck stands"; return; }
        float now = Time.time;
        if (Ordered == Order.Halted)
        {
            // stopped on the gunner's word: hard but steady - no jolt of the platform, no skid
            agent.isStopped = true; agent.velocity = Vector3.MoveTowards(agent.velocity, Vector3.zero, 7f * Time.deltaTime);
            bool anyone = EnemyAI.All.Any(e => e && !e.IsDead && Vector3.Distance(e.transform.position, transform.position) < 70f);
            quietSince = anyone ? -1 : quietSince < 0 ? now : quietSince;
            if (quietSince > 0 && now - quietSince > 20f) { Ordered = Order.Auto; goal = null; nextGoal = 0; }
            DriveState = "halted: on your order"; return;
        }
        if (Ordered == Order.Turning)
        {
            if (VehicleDrive.ManAhead(transform, 2.6f, 1.0f, 4.5f, false, mate ? mate.transform : null)) { agent.isStopped = true; DriveState = "a man ahead: braking"; ManBrakes++; return; }
            agent.isStopped = false; agent.updateRotation = true;
            agent.speed = Mathf.MoveTowards(agent.speed, Mathf.Clamp(agent.remainingDistance * 0.5f, 2f, 5f), 3f * Time.deltaTime);
            // there: at the mark, or near it with the tail already on them, or stopped short of it (a kerb, a wreck) for a
            // second and a half - he does not creep at it for ever
            float rem = agent.pathPending ? 99f : agent.remainingDistance;
            if (agent.velocity.magnitude > 0.4f || rem > 6f) slowSince = -1f; else if (slowSince < 0f) slowSince = now;
            if (!agent.pathPending && (rem < 2.2f || (rem < 5f && TailAngle() < 30f) || (slowSince > 0f && now - slowSince > 1.5f)))
            {
                agent.isStopped = true; agent.velocity = Vector3.MoveTowards(agent.velocity, Vector3.zero, 6f * Time.deltaTime);
                LastTailAngle = TailAngle();
                DriveState = "in position: the tail on them"; return;
            }
            DriveState = "turning: the tail to them"; return;
        }
        // contact: an enemy close enough and in the open - he stops so the gun has a steady platform
        bool contact = false;
        foreach (var e in EnemyAI.All)
        {
            if (!e || e.IsDead) continue;
            float d = Vector3.Distance(e.transform.position, transform.position); if (d > 55f) continue;
            if (!Physics.Linecast(m.yaw.position, e.transform.position + Vector3.up * 1.3f, out var lh, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || lh.collider.transform.IsChildOf(e.transform)) { contact = true; break; }
        }
        if (contact) contactUntil = now + 4f;
        if (now < contactUntil) { agent.isStopped = true; agent.speed = 3.5f; DriveState = "contact: holding"; return; }
        // one of ours in the way (or lying in the road): he brakes and waits for him
        if (VehicleDrive.ManAhead(transform, 2.6f, 1.0f, 4.5f, false, mate ? mate.transform : null)) { agent.isStopped = true; agent.speed = 2.5f; DriveState = "a man ahead: braking"; ManBrakes++; return; }
        if (now >= nextGoal || !goal.HasValue)
        {
            nextGoal = now + 2f;
            var wp = TacticalHud.Instance ? TacticalHud.Instance.Waypoint : null;
            Vector3 want = wp ?? transform.position + transform.forward * 40f;
            if ((want - transform.position).sqrMagnitude < 36f) want = transform.position + transform.forward * 40f;
            if (NavMesh.SamplePosition(want, out var nh, 20f, NavMesh.AllAreas)) { goal = nh.position; agent.SetDestination(nh.position); }
        }
        agent.isStopped = false; agent.updateRotation = true;
        // the pace: up to 7 m/s down a straight road, back to 3 into a sharp turn, easing off for the last of the way
        // (a steady platform for the gun behind him, never a skid)
        float pace = 7f;
        var turn = agent.steeringTarget - transform.position; turn.y = 0;
        if (turn.sqrMagnitude > 1f) pace = Mathf.Lerp(7f, 3f, Mathf.InverseLerp(12f, 65f, Vector3.Angle(transform.forward, turn)));
        if (!agent.pathPending) pace = Mathf.Min(pace, Mathf.Max(2f, agent.remainingDistance * 0.45f));
        agent.speed = Mathf.MoveTowards(agent.speed, pace, (pace < agent.speed ? 4f : 1.5f) * Time.deltaTime);
        TopPace = Mathf.Max(TopPace, agent.velocity.magnitude);
        bool there = !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.5f;
        DriveState = there ? "there: holding" : goal.HasValue ? $"driving, {Vector3.Distance(transform.position, goal.Value):F0} m to go" : "driving";
    }

    public void Wreck()
    {
        if (done) return; done = true; Firing = false; EnemyThreats.TechnicalsDestroyed++;
        var eng = GetComponent<VehicleEngine>(); if (eng) eng.Kill();
        EnemyThreats.Blast(transform.position + Vector3.up, 8f, 60f, 6f, null, BlastKind.Rpg);
        if (agent) Destroy(agent);
        foreach (var c in new[] { driver, gunner }) if (c && !c.Dead) c.Die();
        m.cradle.localRotation = Quaternion.Euler(-26f, 0, 0);
        TechnicalModel.Burn(transform);
        if (m.body && !m.body.GetComponent<CarFire>()) m.body.gameObject.AddComponent<CarFire>();
        Destroy(hp);
    }
}
