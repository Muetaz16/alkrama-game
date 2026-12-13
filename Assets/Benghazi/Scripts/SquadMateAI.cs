using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

// Elite Special Forces 4-Man Commando Fireteam Controller (Player + 3 Commandos).
// Doctrine & Realism:
//   - Commandos NEVER pop out of thin air: they arrive via a 3D tactical Zodiac/RHIB assault boat across the
//     Mediterranean onto the Benghazi Corniche beach, take concealed cover behind shoreline breakwater rocks during
//     recon, then disembark & climb onto the Corniche promenade in disciplined 4-man tactical wedge formation!
//   - Autonomous bounding overwatch, strict >= 4.2 m tactical dispersion, cover-to-cover movement, varied combat
//     stances (kneeling precision, upright rooftop engagement, low-cover peek/reload), and calibrated rifle+IK aiming!
public class SquadManager : MonoBehaviour
{
    public enum Order { TacticalAuto, Assault, Hold, Breach }
    public static SquadManager Instance { get; private set; }
    public static readonly List<SquadMateAI> Mates = new();
    // the men the BTR brings (BattleSupport): regulars fighting beside the commandos, not of the squad (no HUD row, no orders)
    public static readonly List<SquadMateAI> Troopers = new();

    public Order CurrentOrder { get; private set; } = Order.TacticalAuto;
    public Vector3 OrderPoint { get; private set; }
    /// <summary>A held position faces one way from the moment it is ordered (Dec 2026: the line and every man's arc had
    /// turned with wherever the player looked); WallBehind: dug in against a building, nobody watches the wall.</summary>
    public Vector3 HoldFacing { get; private set; } = Vector3.forward;
    public bool HoldWallBehind { get; private set; }
    public bool HasCommanderAura { get; private set; }
    public bool HasMedicAura { get; private set; }
    public bool BoatLanded { get; private set; }
    public Transform AssaultBoat { get; private set; }

    // Bounding overwatch clock: alternates Pointman (slot 0) & Flank Support (slot 1/2) every 3.8 s
    public int BoundingTeam => (Mathf.FloorToInt(Time.time / 3.8f) & 1);

    Transform player; EnemySpawner spawner;
    float medicTick;
    bool spawned;

    // Amphibious RHIB insertion state
    Vector3 boatStartPos, boatBeachPos, seaOutwardDir, beachExitNavPos;
    float boatTimer, boatDuration = 3.2f;
    bool boatMoving, holdAtRocks; float nextHoldCheck;
    ParticleSystem boatWake, bowSpray; AudioSource boatEngine; Vector3 boatPrev; float boatCut;
    public static int BoatSprayBursts;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Mates.Clear(); Troopers.Clear(); SquadMateAI.TroopersKilled = 0; SquadMateAI.CoverShots = SquadMateAI.HeldOpen = SquadMateAI.HeldPlayerInLine = SquadMateAI.HastyCovers = SquadMateAI.CqbShots = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        if (Instance || !FindFirstObjectByType<PlayerController>()) return;
        if (System.Environment.CommandLine.Contains("-autotest") && !System.Environment.CommandLine.Contains("-withsquad")) return;
        Instance = new GameObject("Squad Manager").AddComponent<SquadManager>();
    }

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc) player = pc.transform;
        spawner = FindFirstObjectByType<EnemySpawner>();
    }

    /// <summary>Finds the best real street cover point (car, corner, barrier) near a desired tactical sector with strict dispersion.</summary>
    public bool TryFindCover(Vector3 desired, Vector3 threatDir, float radius, SquadMateAI requester, out Vector3 coverPos, out float coverTop)
    {
        coverPos = desired; coverTop = 1.2f;
        if (!spawner || spawner.points == null || spawner.points.Length == 0) return false;
        float bestScore = float.MaxValue; bool found = false;
        var pts = spawner.points;
        for (int i = 0; i < pts.Length; i++)
        {
            if (pts[i].kind == EnemySpawner.Kind.Elevated) continue;
            float d = Vector3.Distance(pts[i].pos, desired);
            if (d > radius) continue;
            // Strict Special Forces dispersion: >= 4.2 m from every other commando and >= 2.8 m from the player!
            if (player && Vector3.SqrMagnitude(pts[i].pos - player.position) < 2.8f * 2.8f) continue;
            bool taken = false;
            for (int m = 0; m < Mates.Count; m++)
            {
                if (Mates[m] && Mates[m] != requester && Vector3.SqrMagnitude(Mates[m].AssignedGoal - pts[i].pos) < 4.2f * 4.2f)
                { taken = true; break; }
            }
            if (taken) continue;
            float align = threatDir.sqrMagnitude > 0.01f ? Vector3.Dot(pts[i].facing, threatDir.normalized) : 0f;
            float score = d - align * 4.2f;
            if (score < bestScore)
            {
                bestScore = score; coverPos = pts[i].pos;
                coverTop = pts[i].kind == EnemySpawner.Kind.CoverBarrier ? 1.05f : pts[i].kind == EnemySpawner.Kind.CoverCar ? 1.45f : 2.6f;
                found = true;
            }
        }
        return found;
    }

    // Detects the real Mediterranean Sea shoreline, nearest coastal breakwater boulders, and safe beach-to-Corniche climb point
    void FindBeachAndSea(Vector3 anchorPos, out Vector3 seaDir, out Vector3 beachPos, out Vector3 climbNavPos, out Vector3[] rockSpots)
    {
        seaDir = new Vector3(-0.78f, 0f, -0.62f).normalized;
        // Probe 12 compass directions out to 45 m to find where ground drops below WaterLevel (-0.22 m)
        float bestWaterD = float.MaxValue;
        for (int k = 0; k < 12; k++)
        {
            float ang = k * 30f * Mathf.Deg2Rad;
            Vector3 d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            for (float dist = 10f; dist <= 48f; dist += 6f)
            {
                Vector3 probe = anchorPos + d * dist;
                float gy = -5f;
                if (Physics.Raycast(new Vector3(probe.x, 12f, probe.z), Vector3.down, out var h, 24f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    gy = h.point.y;
                if (gy < PlayerController.WaterLevel - 0.1f)
                {
                    if (dist < bestWaterD) { bestWaterD = dist; seaDir = d; }
                    break;
                }
            }
        }

        // Find the shoreline water's edge along seaDir
        beachPos = anchorPos + seaDir * Mathf.Clamp(bestWaterD < 100f ? bestWaterD + 1.5f : 22f, 14f, 34f);
        beachPos.y = PlayerController.WaterLevel;

        // Safe NavMesh entry point on the Corniche promenade closest to the beach landing
        Vector3 nearShoreRoad = anchorPos + seaDir * 4.5f;
        if (NavMesh.SamplePosition(nearShoreRoad, out var nh, 10f, NavMesh.AllAreas)) climbNavPos = nh.position;
        else if (NavMesh.SamplePosition(anchorPos, out var nh2, 10f, NavMesh.AllAreas)) climbNavPos = nh2.position;
        else climbNavPos = anchorPos;

        // Find 3 concealed staging spots behind real coastal breakwater boulders (or tucked behind the seawall lip beside the boat)
        rockSpots = new Vector3[3];
        Vector3 shoreRight = Vector3.Cross(Vector3.up, seaDir).normalized;
        var bw = GameObject.Find("Breakwater");
        var nearRocks = new List<Vector3>();
        if (bw)
        {
            foreach (Transform ch in bw.transform)
            {
                if (!ch.gameObject.activeSelf) continue;      // taken out by StrayRocks (it was not on the beach)
                float dd = Vector3.Distance(new Vector3(ch.position.x, 0f, ch.position.z), new Vector3(beachPos.x, 0f, beachPos.z));
                if (dd < 32f && ch.position.y > -0.6f && ch.position.y < 2.2f)
                    nearRocks.Add(ch.position);
            }
            Vector3 bp = beachPos;
            nearRocks.Sort((a, b) => Vector3.SqrMagnitude(a - bp).CompareTo(Vector3.SqrMagnitude(b - bp)));
        }

        for (int i = 0; i < 3; i++)
        {
            Vector3 spot;
            if (i < nearRocks.Count)
            {
                // Tuck cleanly behind the seaward/inland sheltered side of each breakwater boulder
                spot = nearRocks[i] - seaDir * 1.45f;
            }
            else
            {
                spot = Vector3.Lerp(beachPos, climbNavPos, 0.35f) + shoreRight * ((i - 1) * 3.2f);
            }
            if (Physics.Raycast(new Vector3(spot.x, 8f, spot.z), Vector3.down, out var gh, 16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                spot.y = Mathf.Max(gh.point.y, PlayerController.WaterLevel + 0.05f);
            else spot.y = 0.05f;
            rockSpots[i] = spot;
        }
    }

    // Procedural 3D Tactical Military Zodiac / RHIB Commando Assault Boat
    Transform BuildCommandoBoat(Vector3 pos, Vector3 bowDir)
    {
        if (AssaultBoat) Destroy(AssaultBoat.gameObject);
        var root = new GameObject("Commando_RHIB_Boat").transform;
        root.SetPositionAndRotation(pos, Quaternion.LookRotation(bowDir, Vector3.up));

        // the 7.8 m black RHIB of the photographs (CommandoBoat): hypalon tube, deep-V hull, wheelhouse, jockey seats
        CommandoBoat.Build(root);

        // Sea-foam wake spray behind stern
        var wakeGo = new GameObject("BoatWake");
        wakeGo.transform.SetParent(root, false);
        wakeGo.transform.localPosition = new Vector3(0f, 0.08f, -3.9f);
        boatWake = wakeGo.AddComponent<ParticleSystem>();
        var main = boatWake.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 1.4f; main.startSpeed = 1.8f; main.startSize = 0.55f;
        main.startColor = new Color(0.86f, 0.92f, 0.96f, 0.55f);
        var em = boatWake.emission; em.rateOverTime = 24f;
        var shp = boatWake.shape; shp.shapeType = ParticleSystemShapeType.Cone; shp.angle = 26f; shp.radius = 0.65f;
        var pr = wakeGo.GetComponent<ParticleSystemRenderer>();
        // a soft round puff of spray (a plain white texture drew hard white squares)
        var puff = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "WakePuff" };
        var px = new Color32[64 * 64];
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float n = Mathf.PerlinNoise(x * 0.18f, y * 0.18f) * 0.5f + 0.5f;
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a) * n;
            px[y * 64 + x] = new Color32(255, 255, 255, (byte)(a * 255));
        }
        puff.SetPixels32(px); puff.Apply();
        pr.sharedMaterial = new Material(Rp.Fx) { mainTexture = puff, color = new Color(0.9f, 0.95f, 1f, 0.45f) };

        // spray thrown off both sides of the bow while she is under way, and the burst when her keel runs up the sand
        // (Dec 2026, the defects log: she came in and stopped without a sound or a splash)
        var bowGo = new GameObject("BowSpray"); bowGo.transform.SetParent(root, false); bowGo.transform.localPosition = new Vector3(0f, 0.25f, 2.6f);
        bowSpray = bowGo.AddComponent<ParticleSystem>();
        var bm = bowSpray.main; bm.simulationSpace = ParticleSystemSimulationSpace.World; bm.startLifetime = 0.9f; bm.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
        bm.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f); bm.gravityModifier = 0.9f; bm.startColor = new Color(0.9f, 0.95f, 1f, 0.6f); bm.maxParticles = 300;
        var be = bowSpray.emission; be.rateOverTime = 0f;
        var bs = bowSpray.shape; bs.shapeType = ParticleSystemShapeType.Cone; bs.angle = 55f; bs.radius = 0.5f; bs.rotation = new Vector3(-35f, 0f, 0f);
        bowGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = pr.sharedMaterial;
        // the engines: two outboards, heard from far out at sea, throttled back for the run onto the beach
        boatEngine = root.gameObject.AddComponent<AudioSource>();
        boatEngine.clip = VehicleEngine.Outboard(); boatEngine.loop = true; boatEngine.spatialBlend = 1f; boatEngine.dopplerLevel = 0.5f; boatEngine.priority = 30;
        boatEngine.rolloffMode = AudioRolloffMode.Logarithmic; boatEngine.minDistance = 12f; boatEngine.maxDistance = 320f; boatEngine.volume = 0.9f; boatEngine.pitch = 1.1f;
        boatEngine.Play();
        boatPrev = root.position;

        AssaultBoat = root;
        return root;
    }

    /// <summary>
    /// Story Mode Phase 1: Launches the 3-commando Zodiac RHIB boat offshore so they glide onto the beach and take
    /// concealed crouched cover behind the coastal breakwater rocks during sniper recon — NEVER appearing out of thin air!
    /// </summary>
    public void BeginReconInsertion(Vector3 anchorPos, Vector3 anchorForward)
    {
        SpawnCommandoTeamInternal(anchorPos, anchorForward, holdAtBeachRocks: true, offshoreDist: 42f, rideSeconds: 5.5f);
    }

    /// <summary>Called when Phase 1 recon/beach sweep completes: releases the 3 commandos from the boat/breakwater rocks onto the Corniche!</summary>
    public void ReleaseFromBeachCover()
    {
        holdAtRocks = false;
        foreach (var m in Mates) if (m) m.ReleaseToCorniche(beachExitNavPos);
        var lead = GetLeadSpeaker();
        TacticalHud.PostRadio(lead != null ? lead.DisplayName : Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"),
            Loc.T("الشاطئ مؤمّن! فرقة المغاوير تندفع من الزورق والصخور إلى الكورنيش — تشكيل قتالي رباعي!",
                  "Beach clear! Commando fireteam pushing up from the Zodiac & breakwater rocks — 4-man wedge!"),
            lead != null ? lead.Profile.voicePitch : 0.94f);
    }

    /// <summary>Free Assault / direct deployment: Zodiac RHIB lands at the Corniche beach and the 3 commandos emerge from the boat & rocks onto the promenade.</summary>
    public void SpawnSelectedSquad(Vector3 anchorPos, Vector3 anchorForward)
    {
        if (spawned && Mates.Count > 0)
        {
            if (holdAtRocks) ReleaseFromBeachCover();
            return;
        }
        SpawnCommandoTeamInternal(anchorPos, anchorForward, holdAtBeachRocks: false, offshoreDist: 16f, rideSeconds: 2.6f);
    }

    /// <summary>Story Mode: the player has opened the fight on his own after creeping up the beach - only now does the
    /// commando boat come in from the open sea (a long run in, heard and seen coming), beach where he started from and
    /// put the three ashore to climb up to the Corniche and join him.</summary>
    public void CallInBoat(Vector3 anchorPos, Vector3 anchorForward)
    {
        SpawnCommandoTeamInternal(anchorPos, anchorForward, holdAtBeachRocks: false, offshoreDist: 80f, rideSeconds: 14f);
    }

    void SpawnCommandoTeamInternal(Vector3 anchorPos, Vector3 anchorForward, bool holdAtBeachRocks, float offshoreDist, float rideSeconds)
    {
        ClearSquad();
        if (!spawner) spawner = FindFirstObjectByType<EnemySpawner>();
        if (!spawner || !spawner.enemyPrefab) return;

        var profiles = HeroRoster.GetSelectedProfiles();
        HasCommanderAura = false; HasMedicAura = false;
        foreach (var p in profiles)
        {
            if (p.role == HeroRoster.Role.Commander) HasCommanderAura = true;
            if (p.role == HeroRoster.Role.Medic) HasMedicAura = true;
        }

        Vector3 fwd = new Vector3(anchorForward.x, 0, anchorForward.z).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;

        FindBeachAndSea(anchorPos, out seaOutwardDir, out boatBeachPos, out beachExitNavPos, out var rockSpots);
        boatStartPos = boatBeachPos + seaOutwardDir * offshoreDist;
        boatStartPos.y = PlayerController.WaterLevel;
        boatDuration = rideSeconds;
        boatTimer = 0f;
        boatMoving = true;
        BoatLanded = false;
        holdAtRocks = holdAtBeachRocks;

        Vector3 inlandDir = -seaOutwardDir;
        var boat = BuildCommandoBoat(boatStartPos, inlandDir);

        // Disciplined 4-Man Commando Wedge offsets (Player = Center Lead + 3 Elite Commandos)
        Vector2[] commandoOffsets =
        {
            new(-5.8f,  6.6f),  // Slot 0 (Pointman / Assault): forward-left flank, clears corners & doors
            new( 6.2f,  3.4f),  // Slot 1 (Squad Leader / Support): right flank fire support & bounding partner
            new(-4.8f, -4.6f),  // Slot 2 (Marksman / Overwatch): rear-left overwatch, rooftops & rear security
        };
        // crouched on the foredeck ahead of the wheelhouse, rifles over the bow tube, ready to go over the side
        Vector3[] boatSeatLocal =
        {
            new(-0.42f, CommandoBoat.DeckY(2.05f),  2.05f),
            new( 0.42f, CommandoBoat.DeckY(1.95f),  1.95f),
            new( 0.0f,  CommandoBoat.DeckY(2.75f),  2.75f),
        };

        int count = Mathf.Min(profiles.Count, HeroRoster.SquadSize);
        for (int i = 0; i < count; i++)
        {
            Vector3 spawnPos = boat.TransformPoint(boatSeatLocal[i]);
            var go = Instantiate(spawner.enemyPrefab, spawnPos, Quaternion.LookRotation(inlandDir));
            go.name = $"Commando_{i + 1}_{profiles[i].nameEn}";
            var oldEnemy = go.GetComponent<EnemyAI>(); if (oldEnemy) DestroyImmediate(oldEnemy);
            var robe = go.GetComponent<EnemyRobe>(); if (robe) robe.Remove();      // our men wear uniform, not the enemy's jalabiya
            // CRITICAL: destroy cloned CharacterController so teammates NEVER shove or depenetrate the player!
            var oldCC = go.GetComponent<CharacterController>(); if (oldCC) DestroyImmediate(oldCC);

            var mate = go.AddComponent<SquadMateAI>();
            mate.Init(profiles[i], i, commandoOffsets[i], player, this, boat, boatSeatLocal[i], rockSpots[i], beachExitNavPos, holdAtBeachRocks);
            Mates.Add(mate);
        }
        spawned = true;
        OrderPoint = anchorPos;
        CurrentOrder = Order.TacticalAuto;
        Debug.Log($"[squad] launched {Mates.Count} commandos via RHIB boat (offshore={offshoreDist:F0}m, holdAtRocks={holdAtBeachRocks}, beach={boatBeachPos}, exit={beachExitNavPos})");
    }

    public void ClearSquad()
    {
        for (int i = Mates.Count - 1; i >= 0; i--) if (Mates[i]) Destroy(Mates[i].gameObject);
        Mates.Clear();
        for (int i = Troopers.Count - 1; i >= 0; i--) if (Troopers[i]) Destroy(Troopers[i].gameObject);
        Troopers.Clear();
        if (AssaultBoat) { Destroy(AssaultBoat.gameObject); AssaultBoat = null; }
        spawned = false; boatMoving = false; BoatLanded = false;
    }

    public void IssueOrder(Order order, Vector3 point) => IssueOrder(order, point, Vector3.zero, false);
    public void IssueOrder(Order order, Vector3 point, Vector3 facing, bool wallBehind)
    {
        CurrentOrder = order;
        OrderPoint = point;
        if (order == Order.Hold)
        {
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.01f && player) { facing = player.forward; facing.y = 0f; }
            HoldFacing = facing.sqrMagnitude > 0.01f ? facing.normalized : Vector3.forward;
            HoldWallBehind = wallBehind;
        }
        if (holdAtRocks) ReleaseFromBeachCover();
        string msg = order switch
        {
            Order.TacticalAuto => Loc.T("تشكيل مغاوير رباعي! انتشار تكتيكي وتغطية متبادلة!", "4-man commando wedge! Spread out and lay bounding fire!"),
            Order.Assault => Loc.T("اندفاع قتالي للموقع! قفزات من ساتر لساتر!", "Assaulting sector! Bound cover-to-cover!"),
            Order.Hold => Loc.T("تثبيت المواقع! تغطية نارية شاملة بزاوية 360 درجة!", "Holding perimeter! 360-degree overwatch!"),
            Order.Breach => Loc.T("اصطفاف على الباب! جاهزين لاقتحام المبنى!", "Stacking on the door! Ready to breach!"),
            _ => Loc.T("تم!", "Copy!")
        };
        var speaker = GetLeadSpeaker();
        string who = speaker != null ? speaker.DisplayName : Loc.T("فرقة المغاوير", "COMMANDO TEAM");
        TacticalHud.PostRadio(who, msg, speaker != null ? speaker.Profile.voicePitch : 1f);
        RadioAudio.PlayChirp(speaker != null ? speaker.Profile.voicePitch : 1f);
    }

    public SquadMateAI GetLeadSpeaker()
    {
        foreach (var m in Mates) if (m && !m.IsDown && m.Profile.role == HeroRoster.Role.Commander) return m;
        foreach (var m in Mates) if (m && !m.IsDown) return m;
        return null;
    }

    void Update()
    {
        if (GameStart.MenuOpen || !player) return;
        if (!spawned && Difficulty.Chosen && HeroRoster.Mode == HeroRoster.MissionMode.FreeAssault)
            SpawnSelectedSquad(player.position, player.forward);
        if (!spawned) return;

        // Drive amphibious RHIB boat smoothly across the Mediterranean onto the Corniche beach
        if (AssaultBoat)
        {
            if (boatMoving)
            {
                boatTimer += Time.deltaTime;
                float u = Mathf.Clamp01(boatTimer / Mathf.Max(0.5f, boatDuration));
                float ease = 1f - Mathf.Pow(1f - u, 2.4f); // decelerates realistically as keel hits beach sand
                Vector3 pos = Vector3.Lerp(boatStartPos, boatBeachPos, ease);
                // riding the swell the water shader draws (SeaWaves), bow lifted a little while she is under way
                SeaWaves.Ride(AssaultBoat, CommandoBoat.Length, CommandoBoat.Beam, out float rise, out float wp, out float wr);
                float under = (1f - ease) * 3.5f;
                AssaultBoat.position = new Vector3(pos.x, PlayerController.WaterLevel + rise, pos.z);
                AssaultBoat.rotation = Quaternion.LookRotation(-seaOutwardDir, Vector3.up) * Quaternion.Euler(-(wp * 1.2f + under), 0f, -wr * 1.3f);
                float bspd = Time.deltaTime > 1e-4f ? Vector3.Distance(AssaultBoat.position, boatPrev) / Time.deltaTime : 0f; boatPrev = AssaultBoat.position;
                if (bowSpray) { var be = bowSpray.emission; be.rateOverTime = Mathf.Clamp(bspd * 7f, 0f, 90f); if (!bowSpray.isPlaying) bowSpray.Play(); }
                if (boatEngine) { float thr = Mathf.Clamp01(bspd / 12f); boatEngine.pitch = Mathf.Lerp(0.72f, 1.15f, thr); boatEngine.volume = Mathf.Lerp(0.45f, 0.95f, thr); }
                if (u >= 1f)
                {
                    boatMoving = false;
                    BoatLanded = true;
                    if (boatWake) boatWake.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    if (bowSpray)
                    {
                        // the burst when the keel runs up the sand: heavier and slower to fall than the running spray, so it
                        // is still in the air when the landing's cinematic opens on her
                        var be = bowSpray.emission; be.rateOverTime = 0f;
                        var ep = new ParticleSystem.EmitParams { startLifetime = 2.2f, startSize = 1.1f };
                        bowSpray.Emit(ep, 90); BoatSprayBursts++;
                    }
                    if (boatEngine) boatCut = Time.time;           // the engines die away once she is on the sand
                    foreach (var m in Mates) if (m) m.OnBoatBeached(holdAtRocks);
                }
            }
            else
            {
                if (boatEngine && boatEngine.isPlaying)
                {
                    float f = Mathf.Clamp01((Time.time - boatCut) / 2.2f);
                    boatEngine.pitch = Mathf.Lerp(0.72f, 0.45f, f); boatEngine.volume = Mathf.Lerp(0.45f, 0f, f);
                    if (f >= 1f) boatEngine.Stop();
                }
                // Gentle moored wave bobbing at the shoreline
                // beached: her keel is on the sand, so only the stern still lifts a little on the swell
                SeaWaves.Ride(AssaultBoat, CommandoBoat.Length, CommandoBoat.Beam, out float rise, out float wp, out float wr);
                AssaultBoat.position = new Vector3(boatBeachPos.x, PlayerController.WaterLevel + rise * 0.3f, boatBeachPos.z);
                AssaultBoat.rotation = Quaternion.LookRotation(-seaOutwardDir, Vector3.up) * Quaternion.Euler(-wp * 0.4f, 0f, -wr * 0.35f);
            }
        }

        // (owner, Dec 2026: "commandos do not wait for a signal"): if their leader moves on from the breakwater while they
        // hold there, they come with him - no order needed. Checked twice a second, not every frame.
        if (holdAtRocks && BoatLanded && Time.time >= nextHoldCheck)
        {
            nextHoldCheck = Time.time + 0.5f;
            foreach (var m in Mates)
                if (m && m.Insertion == SquadMateAI.InsertPhase.ConcealedAtRocks && (m.transform.position - player.position).sqrMagnitude > 14f * 14f)
                { ReleaseFromBeachCover(); break; }
        }

        var k = Keyboard.current;
        if (k != null)
        {
            if (k.f1Key.wasPressedThisFrame) IssueOrder(Order.TacticalAuto, player.position);
            else if (k.f2Key.wasPressedThisFrame)
            {
                Vector3 target = player.position + player.forward * 32f;
                var cam = Camera.main;
                if (cam && Physics.Raycast(cam.transform.position, cam.transform.forward, out var h, 75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    target = h.point;
                IssueOrder(Order.Assault, target);
            }
            else if (k.f3Key.wasPressedThisFrame) IssueOrder(Order.Hold, player.position);
            else if (k.f4Key.wasPressedThisFrame) IssueOrder(Order.Breach, player.position);
        }

        if (HasMedicAura && Time.time >= medicTick)
        {
            medicTick = Time.time + 2.2f;
            foreach (var m in Mates) if (m && !m.IsDown && m.Health < m.MaxHealth) m.Heal(5f);
        }
    }
}

public class SquadMateAI : MonoBehaviour
{
    public enum InsertPhase { OnBoat, MovingToRocks, ConcealedAtRocks, ClimbingToRoad, ActiveCombat }

    public HeroRoster.HeroProfile Profile { get; private set; }
    public int SlotIndex { get; private set; }
    public Vector2 SlotOffset { get; private set; }
    public Vector3 AssignedGoal { get; private set; }
    public float Health { get; private set; } = 185f;
    public float MaxHealth { get; private set; } = 185f;
    public bool IsDown { get; private set; }
    /// <summary>One of the BTR's infantry (BattleSupport): weaker than a commando, and when he falls he is dead.</summary>
    public bool Trooper { get; private set; }
    public bool Dead { get; private set; }
    public static int TroopersKilled;
    /// <summary>Until when he salutes the aircraft, and toward where (BattleSupport).</summary>
    public float SaluteUntil; public Vector3 SaluteAt;
    public void Salute(float secs, Vector3 toward) { SaluteUntil = Time.time + secs; SaluteAt = toward; saluted = true; }
    bool saluted;
    /// <summary>The vehicle he shelters behind and his place in its lee (its own space), while it carries him out of the open.</summary>
    public Transform EscortOf; public Vector3 EscortLocal;
    public void ReleaseEscort() { if (!EscortOf) return; EscortOf = null; if (agent) { agent.speed = 5.2f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance; } }
    public InsertPhase Insertion { get; private set; } = InsertPhase.ActiveCombat;
    Vector3 climbTarget; bool climbTargetSet;
    static readonly RaycastHit[] rayBuf = new RaycastHit[24];      // (one buffer for every line-of-sight test: RaycastAll made a new array for each)

    public string DisplayName => Loc.IsArabic ? Profile.nameAr : Profile.nameEn;
    public string StatusText => IsDown ? Loc.T("تحت الإسعاف", "STABILIZING")
                              : Insertion == InsertPhase.OnBoat ? Loc.T("إنزال بحري بالزورق", "RHIB INSERTION")
                              : Insertion == InsertPhase.ConcealedAtRocks || Insertion == InsertPhase.MovingToRocks ? Loc.T("تموضع خلف الصخور", "BEACH COVER")
                              : Insertion == InsertPhase.ClimbingToRoad ? Loc.T("صعود للكورنيش", "CLIMBING SHORE")
                              : currentTarget ? (inCover ? Loc.T("رماية من ساتر", "COVER FIRE") : Loc.T("اشتباك تكتيكي", "ENGAGING"))
                              : (agent && agent.enabled && agent.velocity.sqrMagnitude > 0.35f) ? Loc.T("قفزة تكتيكية", "BOUNDING")
                              : Loc.T("تأمين قطاع", "OVERWATCH");

    Transform player; SquadManager mgr;
    NavMeshAgent agent; Animator anim;

    // Calibrated weapon rig, spine aiming & two-bone left-hand IK (matching EnemyAI.cs so rifles ALWAYS point at target!)
    Transform rifle, muzzle, flash, gripL, armL, foreL, handL;
    Transform[] spine;
    Vector3 rifleLocalPos; Quaternion rifleLocalRot;
    float aimPitch, twist, raiseW = 1f, ikW = 1f, recoil, crouchBlend;
    Vector3 aimPoint; bool hasAim;
    const float TwistMax = 44f;

    // Insertion waypoints
    Transform boatT; Vector3 boatSeatLocal, rockCoverPos, shoreExitPos;
    float climbT; Vector3 climbStart;

    // Tactical combat state
    EnemyAI currentTarget;
    bool inCover, wantCrouchNow;
    float coverTop = 1.2f;
    float nextThink, nextShot, burstLeft, reloadUntil, downUntil, calloutCool, peekPhase, flashOff, yawVel;
    int ammo = 30;

    static readonly int VelX = Animator.StringToHash("VelX"), VelZ = Animator.StringToHash("VelZ"),
        Raise = Animator.StringToHash("Raise"), Crouch = Animator.StringToHash("Crouch"), AnimSpeed = Animator.StringToHash("AnimSpeed");

    public void Init(HeroRoster.HeroProfile profile, int slot, Vector2 offset, Transform playerT, SquadManager manager,
        Transform boat, Vector3 seatLocal, Vector3 rockSpot, Vector3 exitRoadSpot, bool holdAtRocks)
    {
        Profile = profile; SlotIndex = slot; SlotOffset = offset; player = playerT; mgr = manager;
        boatT = boat; boatSeatLocal = seatLocal; rockCoverPos = rockSpot; shoreExitPos = exitRoadSpot;
        MaxHealth = 185f * Mathf.Clamp(profile.resilience, 0.9f, 1.5f);
        Health = MaxHealth;
        AssignedGoal = exitRoadSpot;
        peekPhase = slot * 1.47f;

        foreach (var d in GetComponentsInChildren<Damageable>(true)) Destroy(d);
        var cap = gameObject.AddComponent<CapsuleCollider>();
        cap.height = 1.75f; cap.radius = 0.28f; cap.center = new Vector3(0, 0.9f, 0);
        cap.isTrigger = true; // trigger never shoves or blocks the player!
        NoClip.ForMan(gameObject);                 // never through a wall, a rack, a car (NoClip)

        agent = GetComponent<NavMeshAgent>() ?? gameObject.AddComponent<NavMeshAgent>();
        agent.speed = 5.2f; agent.acceleration = 15f; agent.angularSpeed = 480f; agent.stoppingDistance = 0.85f;
        agent.radius = 0.36f; agent.height = 1.8f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        agent.updateRotation = false; // we drive tactical facing & strafing rotation smoothly ourselves!

        anim = GetComponentInChildren<Animator>();
        CacheBones();
        AddSwatVisuals();
        SetupCalibratedWeapon();

        if (boatT)
        {
            Insertion = InsertPhase.OnBoat;
            agent.enabled = false;
            transform.position = boatT.TransformPoint(boatSeatLocal);
            transform.rotation = boatT.rotation;
        }
        else
        {
            Insertion = InsertPhase.ActiveCombat;
        }
    }

    /// <summary>A soldier of the regular army off the BTR: the commando's brain and rifle, a third of his toughness,
    /// a poorer shot, no radio chatter; he fights round the player in a wide, forward fan.</summary>
    public void InitTrooper(HeroRoster.HeroProfile profile, int slot, Vector2 offset, Transform playerT, SquadManager manager)
    {
        Trooper = true;
        Init(profile, slot, offset, playerT, manager, null, default, default, transform.position, false);
        MaxHealth = Health = 70f; calloutCool = float.MaxValue;
    }

    void CacheBones()
    {
        if (!anim) return;
        var sp = new List<Transform>();
        foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
        {
            var t = anim.GetBoneTransform(b);
            if (t) sp.Add(t);
        }
        spine = sp.ToArray();
        armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        foreL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
    }

    // The BTR's men: a green band round the left upper arm, as the commandos wear (no helmet patch - that marks the
    // commandos), so at a glance every man of ours in the fight carries the same friendly mark and no enemy does.
    // One material shared by all of them; a cylinder of 20 triangles each.
    static Material trooperBand;
    void TrooperBand()
    {
        var arm = anim ? anim.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
        if (!arm) return;
        if (!trooperBand) trooperBand = Rp.Lit("TrooperBand", new Color(0.28f, 0.86f, 0.44f), 0.05f, 0.25f);
        var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        band.name = "SwatBand"; Destroy(band.GetComponent<Collider>());
        band.transform.SetParent(arm, false);
        band.transform.localPosition = new Vector3(0f, 0.06f, 0f);
        band.transform.localScale = new Vector3(0.118f, 0.032f, 0.118f);
        var r = band.GetComponent<MeshRenderer>(); r.sharedMaterial = trooperBand; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void AddSwatVisuals()
    {
        // our side's desert camouflage, like the player's (SoldierUniform); with "-urbancamo" the old cool-grey tint
        // the commandos (owner, 10 Dec 2026): the hero's own body, the player's uniform and sleeves, each his own head (CharacterHeads)
        if (!Trooper && Profile != null && CharacterHeads.DressMate(gameObject, Profile.headKey)) { }
        else if (SoldierUniform.Desert) SoldierUniform.Dress(gameObject);
        else
        foreach (var r in GetComponentsInChildren<Renderer>())
            foreach (var m in r.materials)
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * (Trooper ? new Color(0.92f, 0.86f, 0.66f) : new Color(0.72f, 0.78f, 0.84f)));
        if (Trooper) { TrooperBand(); return; }   // the army's desert pattern and a friendly band; the commandos' helmet patch is theirs

        Color iff = Profile.role == HeroRoster.Role.Commander ? new Color(0.95f, 0.78f, 0.28f) : new Color(0.28f, 0.86f, 0.44f);
        Transform head = anim ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head)
        {
            var patch = GameObject.CreatePrimitive(PrimitiveType.Cube);
            patch.name = "SwatIff"; Destroy(patch.GetComponent<Collider>());
            patch.transform.SetParent(head, false);
            patch.transform.localPosition = new Vector3(0f, 0.145f, 0f);
            patch.transform.localScale = new Vector3(0.085f, 0.025f, 0.085f);
            var pm = Rp.Lit("SwatIff", iff, 0.1f, 0.4f);
            if (pm.HasProperty("_EmissiveColor")) pm.SetColor("_EmissiveColor", iff * 0.25f);
            patch.GetComponent<MeshRenderer>().sharedMaterial = pm;
        }
        Transform arm = anim ? anim.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
        if (arm)
        {
            var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            band.name = "SwatBand"; Destroy(band.GetComponent<Collider>());
            band.transform.SetParent(arm, false);
            band.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            band.transform.localScale = new Vector3(0.118f, 0.032f, 0.118f);
            band.GetComponent<MeshRenderer>().sharedMaterial = Rp.Lit("SwatBand", iff, 0.05f, 0.25f);
        }
    }

    // Calibrated weapon alignment in the exact "Locomotion" idle-aiming pose so the barrel points straight ahead (NEVER at the floor!)
    void SetupCalibratedWeapon()
    {
        var hand = anim ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (!hand) return;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Rifle") rifle = t;
        if (!rifle) { rifle = new GameObject("Rifle").transform; rifle.SetParent(hand, false); }

        var culling = anim.cullingMode;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.SetFloat(VelX, 0f); anim.SetFloat(VelZ, 0f); anim.SetFloat(Raise, 1f); anim.SetBool(Crouch, false);
        anim.Play("Locomotion", 0, 0f);
        anim.Update(0f); anim.Update(0f);

        var mid = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        var palm = mid ? Vector3.Lerp(hand.position, mid.position, 0.6f) : hand.position;
        var rot = Quaternion.LookRotation(transform.forward, Vector3.up);
        rifle.SetPositionAndRotation(palm - rot * new Vector3(0f, -0.04f, 0f), rot);
        rifle.SetParent(hand, true);
        foreach (Transform c in rifle) Destroy(c.gameObject);

        var gun = Profile.weaponIndex == 1 ? GunFactory.Svd(rifle, false) : GunFactory.AK(rifle, false);
        foreach (var r in gun.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        muzzle = GunFactory.Find(gun, "Muzzle");
        gripL = GunFactory.Find(gun, "GripL");
        if (!muzzle)
        {
            var mg = new GameObject("Muzzle"); mg.transform.SetParent(gun, false); mg.transform.localPosition = new Vector3(0f, 0.04f, 0.66f);
            muzzle = mg.transform;
        }
        rifleLocalPos = rifle.localPosition;
        rifleLocalRot = rifle.localRotation;
        anim.cullingMode = culling;

        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
        q.name = "SquadFlash"; flash = q.transform; flash.SetParent(muzzle, false); flash.localScale = Vector3.one * 0.42f;
        var mr = q.GetComponent<MeshRenderer>(); mr.material = new Material(Rp.Fx) { color = new Color(5.5f, 3.8f, 1.4f, 1f) };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var fl = q.AddComponent<Light>(); fl.type = LightType.Point; fl.range = Rp.Light(8f, 5f); fl.intensity = Rp.Light(4200f, 4f); fl.color = new Color(1f, 0.78f, 0.42f);
        q.SetActive(false);
    }

    float climbDelay;
    public void OnBoatBeached(bool holdBehindRocks)
    {
        if (Insertion != InsertPhase.OnBoat) return;
        Insertion = holdBehindRocks ? InsertPhase.MovingToRocks : InsertPhase.ClimbingToRoad;
        climbStart = transform.position; climbTargetSet = false;
        climbT = 0f;
    }

    public void ReleaseToCorniche(Vector3 exitRoad)
    {
        shoreExitPos = exitRoad;
        if (Insertion == InsertPhase.ActiveCombat) return;
        Insertion = InsertPhase.ClimbingToRoad;
        climbStart = transform.position; climbTargetSet = false;
        climbT = 0f;
    }

    public void WarpTo(Vector3 pos, Vector3 fwd)
    {
        Insertion = InsertPhase.ActiveCombat;
        if (agent) { agent.enabled = true; agent.Warp(pos); }
        else transform.position = pos;
        transform.rotation = Quaternion.LookRotation(fwd);
        AssignedGoal = pos;
    }

    public void Heal(float amount) => Health = Mathf.Min(MaxHealth, Health + amount);

    float nextGrunt;
    /// <summary>At the wheel of a taken truck (SeatedCrew.Mate): his standing capsule still stands in the cab, through the
    /// roof, and took the rounds meant for the truck - he went down "stabilizing" while he drove, and with this component
    /// off for the drive never got up again. The truck is what can be hit now; thrown from its wreck he is hurt as before.</summary>
    public bool AtWheel;
    public void TakeDamage(float dmg)
    {
        if (IsDown || AtWheel) return;
        Health -= dmg;
        if (Trooper && Health <= 0f) { Fall(); return; }
        if (Time.time >= nextGrunt) { nextGrunt = Time.time + Random.Range(1.4f, 2.6f); HitFeedback.MateHit(transform.position, Profile.voicePitch); }
        if (Health <= 0f)
        {
            Health = 0f; IsDown = true; downUntil = Time.time + 12f; StageStats.MateDown();
            if (agent && agent.enabled) agent.isStopped = true;
            TacticalHud.PostRadio(DisplayName, Loc.T("تحت نار كثيفة، أعيد التموضع والإسعاف!", "Pinned down, stabilizing!"), Profile.voicePitch);
        }
    }

    // a trooper's death: he goes down where he stands and stays there
    void Fall()
    {
        Health = 0f; IsDown = true; Dead = true; TroopersKilled++;
        if (agent && agent.enabled) { agent.isStopped = true; agent.enabled = false; }
        if (flash) flash.gameObject.SetActive(false);
        CombatAudio.BodyFall(transform.position);
        HitFeedback.MateHit(transform.position, Profile.voicePitch);
        if (anim) { anim.SetFloat(VelX, 0); anim.SetFloat(VelZ, 0); anim.CrossFade(Random.value < 0.5f ? "death from the front" : "death from right", 0.12f); }
        SquadManager.Troopers.Remove(this);
        BattleSupport.TrooperFell(this);
        Destroy(gameObject, 30f);
    }

    void Update()
    {
        if (GameStart.MenuOpen || !player || Dead) return;
        float dt = Time.deltaTime, now = Time.time;

        if (flash && flash.gameObject.activeSelf && now > flashOff) flash.gameObject.SetActive(false);

        if (IsDown)
        {
            wantCrouchNow = true; hasAim = false;
            UpdateAnim(Vector3.zero, true, false);
            if (now >= downUntil)
            {
                IsDown = false; Health = MaxHealth * 0.75f;
                if (agent && agent.enabled) agent.isStopped = false;
                TacticalHud.PostRadio(DisplayName, Loc.T("جاهز! رجعت للتغطية والاشتباك!", "Back in the fight! Covering!"), Profile.voicePitch);
            }
            return;
        }

        // ---- the salute to the jets (BattleSupport): he stops, faces them and raises his rifle to the sky ----
        if (now < SaluteUntil)
        {
            if (agent && agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
            var sky = SaluteAt - transform.position; sky.y = 0;
            if (sky.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(sky), dt * 4f);
            hasAim = true; aimPoint = transform.position + transform.forward * 3f + Vector3.up * 30f; wantCrouchNow = false;
            UpdateAnim(Vector3.zero, false, false);
            return;
        }
        if (saluted && agent && agent.enabled && agent.isOnNavMesh) { agent.isStopped = false; saluted = false; }

        // ---- behind the BTR (BattleSupport): two files close in on its lee, crouched, moving with it out of the open ----
        if (EscortOf)
        {
            var slot = EscortOf.TransformPoint(EscortLocal);
            if (agent && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = false; agent.speed = 3.4f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
                if ((agent.destination - slot).sqrMagnitude > 0.2f) agent.SetDestination(slot);
            }
            var face = EscortOf.forward; face.y = 0;
            if (face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), dt * 5f);
            hasAim = true; aimPoint = transform.position + face.normalized * 12f + Vector3.up * 1.2f; wantCrouchNow = true;
            UpdateAnim(agent && agent.enabled ? agent.velocity : Vector3.zero, true, false);
            return;
        }

        // ---- a friendly vehicle braking for him (VehicleDrive.ManAhead): he steps off its path, then goes on as before ----
        if (VehicleDrive.YieldFor(transform, out var yieldTo))
        {
            if (agent && agent.enabled && agent.isOnNavMesh) { agent.isStopped = false; agent.speed = 4.2f; if ((agent.destination - yieldTo).sqrMagnitude > 0.3f) agent.SetDestination(yieldTo); }
            UpdateAnim(agent && agent.enabled ? agent.velocity : Vector3.zero, false, false);
            return;
        }

        // ---- AMPHIBIOUS INSERTION PHASES (Boat -> Breakwater Rocks -> Climb onto Corniche) ----
        if (Insertion != InsertPhase.ActiveCombat)
        {
            UpdateInsertion(dt);
            return;
        }

        // ---- the sea: he swims as every fighter does (heroes-and-legends brief) ----
        if (SeaUpdate(dt)) return;

        if (now >= nextThink)
        {
            nextThink = now + 0.24f + (SlotIndex * 0.04f);
            ThinkCommando(now);
        }

        EngageAutonomous(now, dt);

        Vector3 vel = agent && agent.enabled ? agent.velocity : Vector3.zero;
        bool sprinting = vel.magnitude > 5.4f;
        UpdateAnim(vel, wantCrouchNow, sprinting);
    }

    void UpdateInsertion(float dt)
    {
        Vector3 moveVel = Vector3.zero;
        if (Insertion == InsertPhase.OnBoat && boatT)
        {
            transform.position = boatT.TransformPoint(boatSeatLocal);
            transform.rotation = boatT.rotation;
            wantCrouchNow = true;
            hasAim = true;
            aimPoint = transform.position + transform.forward * 22f + Vector3.up * 1.4f;
            UpdateAnim(Vector3.zero, true, false);
            return;
        }

        if (Insertion == InsertPhase.MovingToRocks)
        {
            Vector3 toRock = rockCoverPos - transform.position;
            float d = toRock.magnitude;
            if (d < 0.45f)
            {
                Insertion = InsertPhase.ConcealedAtRocks;
                wantCrouchNow = true;
                UpdateAnim(Vector3.zero, true, false);
                return;
            }
            Vector3 dir = toRock / d;
            float spd = 4.6f;
            transform.position += dir * Mathf.Min(d, spd * dt);
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), dt * 8f);
            moveVel = dir * spd;
            wantCrouchNow = true;
            hasAim = true;
            aimPoint = transform.position + transform.forward * 18f + Vector3.up * 1.2f;
            UpdateAnim(moveVel, true, false);
            return;
        }

        if (Insertion == InsertPhase.ConcealedAtRocks)
        {
            // Crouched behind the breakwater boulders, each man on his own sector (owner, Dec 2026: "secure the angles"): all
            // three had stared at the one exit, flanks and the sea at their backs unwatched. Front-left, front-right, and the
            // third on rear security towards the water; each sweeps his sector slowly, never in step with the others.
            Vector3 watchInland = (shoreExitPos - transform.position); watchInland.y = 0f;
            if (watchInland.sqrMagnitude < 0.1f) watchInland = transform.forward;
            float sector = SlotIndex == 0 ? -42f : SlotIndex == 1 ? 42f : 180f;
            float sweep = Mathf.Sin(Time.time * 0.35f + SlotIndex * 2.1f) * (SlotIndex == 2 ? 35f : 24f);
            Vector3 watch = Quaternion.AngleAxis(sector + sweep, Vector3.up) * watchInland.normalized;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(watch), dt * 3f);
            wantCrouchNow = true;
            hasAim = true;
            aimPoint = transform.position + watch * 25f + Vector3.up * 1.2f;
            UpdateAnim(Vector3.zero, true, false);
            return;
        }

        if (Insertion == InsertPhase.ClimbingToRoad)
        {
            // Smooth athletic climb from beach/rocks up onto the Corniche promenade NavMesh (staggered slightly per operator!)
            if (!climbTargetSet)       // (once, not every frame: Dec 2026, the defects log)
            {
                Vector3 sideOff = Vector3.Cross(Vector3.up, (shoreExitPos - climbStart).normalized) * ((SlotIndex - 1) * 2.6f);
                climbTarget = shoreExitPos + sideOff;
                if (NavMesh.SamplePosition(climbTarget, out var nh, 5f, NavMesh.AllAreas)) climbTarget = nh.position;
                climbTargetSet = true;
                // one after another off the boat, the nearest to the road first, each 0.35 s behind, all at one pace (Dec
                // 2026, seen in the landing's cinematic: at their old different paces the man behind ran into and through
                // the one ahead of him)
                int rank = 0; float mine = Vector3.Distance(climbStart, shoreExitPos);
                foreach (var o in SquadManager.Mates) if (o && o != this && o.Insertion == InsertPhase.ClimbingToRoad && Vector3.Distance(o.climbStart, shoreExitPos) < mine) rank++;
                climbDelay = rank * 0.35f;
            }
            if (climbDelay > 0f) { climbDelay -= dt; UpdateAnim(Vector3.zero, false, false); return; }
            Vector3 target = climbTarget;

            float dist = Mathf.Max(1f, Vector3.Distance(climbStart, target));
            climbT += (dt * 5.0f) / dist;
            float u = Mathf.Clamp01(climbT);
            Vector3 prev = transform.position;
            Vector3 nextP = Vector3.Lerp(climbStart, target, u);
            nextP.y += Mathf.Sin(u * Mathf.PI) * 0.55f; // vaults smoothly over the low seawall/beach lip
            transform.position = nextP;
            Vector3 step = (nextP - prev) / Mathf.Max(dt, 1e-4f);
            Vector3 flatStep = new Vector3(step.x, 0f, step.z);
            if (flatStep.sqrMagnitude > 0.05f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flatStep), dt * 9f);
            wantCrouchNow = false;
            hasAim = true;
            aimPoint = target + transform.forward * 14f + Vector3.up * 1.45f;
            UpdateAnim(flatStep, false, flatStep.magnitude > 4.8f);

            if (u >= 1f)
            {
                Insertion = InsertPhase.ActiveCombat;
                agent.enabled = true;
                agent.Warp(target);
                AssignedGoal = target;
                nextThink = 0f;
            }
        }
    }

    // Strict bi-directional backface-aware LOS check so commandos ONLY engage genuinely visible targets (never through solid walls!)
    bool HasClearShot(Vector3 from, Vector3 to, Transform targetRoot)
    {
        bool CheckDir(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; float len = d.magnitude; if (len < 0.1f) return true;
            Vector3 dn = d / len;
            Vector3 o = a; float rem = len; Collider skipGlass = null;
            bool prevBF = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    RaycastHit best = default; float bd = float.MaxValue; bool any = false;
                    int nh = Physics.RaycastNonAlloc(o, dn, rayBuf, rem, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    for (int hi = 0; hi < nh; hi++)
                    {
                        var h = rayBuf[hi];
                        if (h.collider == skipGlass || h.collider.transform.IsChildOf(transform)) continue;
                        if (player && h.collider.transform.IsChildOf(player)) continue;
                        if (h.collider.GetComponentInParent<SquadMateAI>()) continue;
                        if (h.distance < bd) { bd = h.distance; best = h; any = true; }
                    }
                    if (!any) return true;
                    if (targetRoot && best.collider.transform.IsChildOf(targetRoot)) return true;
                    if (best.collider.name.StartsWith("Pane "))
                    {
                        skipGlass = best.collider;
                        rem -= best.distance + 0.12f;
                        if (rem <= 0.18f) return true;
                        o = best.point + dn * 0.12f;
                        continue;
                    }
                    return false;
                }
                return false;
            }
            finally { Physics.queriesHitBackfaces = prevBF; }
        }
        return CheckDir(from, to) && CheckDir(to, from);
    }

    void ThinkCommando(float now)
    {
        // 1. AUTONOMOUS 360° TARGET ACQUISITION (strictly visible enemies only — rooftops, windows, street cover)
        EnemyAI best = null;
        float bestScore = float.MaxValue;
        float maxRange = Profile.role == HeroRoster.Role.Sniper ? 140f : 95f;
        Vector3 eye = transform.position + Vector3.up * 1.56f;
        for (int i = 0; i < EnemyAI.All.Count; i++)
        {
            var e = EnemyAI.All[i];
            if (!e || e.IsDead) continue;
            float d = Vector3.Distance(transform.position, e.transform.position);
            if (d > maxRange) continue;
            Vector3 targetBody = e.transform.position + Vector3.up * (e.Crouched ? 0.92f : 1.38f);
            if (!HasClearShot(eye, targetBody, e.transform)) continue;
            // Role-specific target prioritization: Sniper hunts rooftops first, Pointman handles close threats
            float score = d - (Profile.role == HeroRoster.Role.Sniper && e.Posted ? 40f : 0f)
                            - (SlotIndex == 0 && d < 22f ? 15f : 0f);
            // the defence of the Corniche: two or three men for each of us, the rest the player's (MissionDirector.Share)
            if (MissionDirector.Share.TryGetValue(e, out int owner)) score += owner == SlotIndex + 1 ? -45f : owner == 0 ? (d < 12f ? 0f : 35f) : 15f;
            if (score < bestScore) { bestScore = score; best = e; }
        }
        bool spottedNew = currentTarget == null && best != null;
        currentTarget = best;
        if (spottedNew && now > calloutCool && Random.value < 0.30f)
        {
            calloutCool = now + 14f;
            string line = currentTarget.Posted
                ? Loc.T("مسلّح فوق السطح! جاري التغطية والاشتباك!", "Hostile on the rooftop! Engaging high ground!")
                : Profile.role == HeroRoster.Role.Sniper
                ? Loc.T("رصدت هدفاً مكشوفاً، جاري القنص!", "Target locked on overwatch, taking the shot!")
                : Loc.T("عدو أمامنا! نيران تغطية وتقدم منظم!", "Contact front! Suppressing and bounding!");
            TacticalHud.PostRadio(DisplayName, line, Profile.voicePitch);
        }

        // 2. SPECIAL FORCES BOUNDING OVERWATCH & DISPERSED COVER MOVEMENT
        if (!agent || !agent.enabled || !agent.isOnNavMesh) return;
        Vector3 anchor = mgr.CurrentOrder == SquadManager.Order.Assault || mgr.CurrentOrder == SquadManager.Order.Hold ? mgr.OrderPoint : player.position;
        Vector3 fwd = mgr.CurrentOrder == SquadManager.Order.Hold ? mgr.HoldFacing : new Vector3(player.forward.x, 0, player.forward.z).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        // Bounding overwatch: while one commando bounds to forward cover, the other two anchor cover and suppress!
        bool myTurnToBound = (SlotIndex & 1) == mgr.BoundingTeam;
        float distAnchor = Vector3.Distance(transform.position, anchor);
        if (mgr.CurrentOrder == SquadManager.Order.Hold || (currentTarget && !myTurnToBound && distAnchor < 24f && mgr.CurrentOrder != SquadManager.Order.Breach))
        {
            // (only a goal of this order: under a new Hold the last goal - the beach - had them stop where they stood,
            //  84 m short of the building they were to dig in at; Dec 2026, the defects log)
            if (Vector3.Distance(transform.position, AssignedGoal) < 2.0f && Vector3.Distance(AssignedGoal, anchor) < 20f)
            {
                agent.ResetPath();
                return;
            }
        }

        Vector3 desired;
        var nearDoor = BuildingDoor.Nearest(player.position, 13f);
        if (nearDoor && (mgr.CurrentOrder == SquadManager.Order.Breach || (SlotIndex == 0 && !nearDoor.IsOpen)))
        {
            // Clean tactical door stack on left/right jambs without blocking the player's entry lane
            Vector3 sideDir = Vector3.Cross(Vector3.up, nearDoor.outward).normalized;
            float sideSign = SlotIndex == 0 ? 1f : SlotIndex == 1 ? -1f : 1f;
            float depth = SlotIndex == 2 ? 3.2f : 1.75f;
            desired = nearDoor.Centre + nearDoor.outward * depth + sideDir * (sideSign * 1.45f);
            inCover = true; coverTop = 2.4f;
        }
        else
        {
            float scale = mgr.CurrentOrder == SquadManager.Order.Breach ? 0.65f : 1f;
            desired = anchor + right * (SlotOffset.x * scale) + fwd * (SlotOffset.y * scale);
            // dug in against a building: spread along its wall, a step or two out from it - not 6 m out in the open past
            // the low wall round it (Dec 2026, seen from above in the probe: two of the three stood out on the sand)
            if (mgr.CurrentOrder == SquadManager.Order.Hold && mgr.HoldWallBehind)
                desired = anchor + right * (SlotIndex == 0 ? -4.5f : SlotIndex == 1 ? 4.5f : 0f) + fwd * (SlotIndex == 2 ? 2.5f : 1.5f);
            if (mgr.CurrentOrder == SquadManager.Order.Assault) desired += fwd * 9f;
            Vector3 threatDir = currentTarget ? (currentTarget.transform.position - desired) : fwd;
            inCover = mgr.TryFindCover(desired, threatDir, 12f, this, out Vector3 cov, out float cTop);
            // no marked cover in reach of the sector: read the ground itself - a kerb, a low wall, a car's flank,
            // a corner - something solid between him and the man he is to fight (searched every 1.2 s, not every think)
            if (!inCover && currentTarget)
            {
                if (now < hastyUntil && hastyFor == currentTarget) { inCover = true; cov = hastyPos; cTop = hastyTop; }
                else if (FindHastyCover(desired, currentTarget, out cov, out cTop) || FindHastyCover(transform.position, currentTarget, out cov, out cTop))
                {
                    inCover = true; hastyPos = cov; hastyTop = cTop; hastyFor = currentTarget; hastyUntil = now + 1.2f; HastyCovers++;
                }
            }
            if (inCover) { desired = cov; coverTop = cTop; }
            // dug in at the building's foot (the wall at his back, the low wall or the corner in front): his place in
            // the line is his firing position, kneeling - not "the open" where fire discipline held him silent through
            // the whole counter-attack (Dec 2026, the infiltration probe: 0 shots from cover in 3262 holds)
            else if (mgr.CurrentOrder == SquadManager.Order.Hold && mgr.HoldWallBehind) { inCover = true; coverTop = 1.2f; }
            else coverTop = 1.0f;
        }
        coverGoal = desired;

        // bounding overwatch, as it is done: the bounding man leaves his cover only while another is set in his and covering
        if (currentTarget && myTurnToBound && AtCover && !AnotherCovering())
        {
            if (agent.hasPath) agent.ResetPath();
            return;
        }

        float distGoal = Vector3.Distance(transform.position, desired);
        if (distGoal > 70f)
        {
            if (NavMesh.SamplePosition(desired, out var warpHit, 9f, NavMesh.AllAreas)) WarpTo(warpHit.position, fwd);
        }
        else if (distGoal > 2.0f && NavMesh.SamplePosition(desired, out var navHit, 7f, NavMesh.AllAreas))
        {
            AssignedGoal = navHit.position;
            // under fire the move between covers is a short rush ("I'm up - he sees me - I'm down"), not a walk
            agent.speed = distGoal > 14f ? 6.4f : currentTarget ? 5.7f : 4.6f;
            agent.SetDestination(navHit.position);
        }
    }

    // ---- elite cover discipline -------------------------------------------------------------------------------
    Vector3 coverGoal, hastyPos; float hastyTop, hastyUntil; EnemyAI hastyFor;
    public static int CoverShots, HeldOpen, HeldPlayerInLine, HastyCovers, CqbShots;
    /// <summary>Set in his cover: arrived where the cover is and standing still in it.</summary>
    public bool AtCover => inCover && agent && agent.enabled && (transform.position - coverGoal).sqrMagnitude < 2.2f * 2.2f
                           && agent.velocity.sqrMagnitude < 0.6f;

    bool AnotherCovering()
    {
        for (int i = 0; i < SquadManager.Mates.Count; i++)
        {
            var m = SquadManager.Mates[i];
            if (m && m != this && !m.IsDown && m.Insertion == InsertPhase.ActiveCombat && m.AtCover) return true;
        }
        return false;
    }

    static bool SolidBetween(Vector3 a, Vector3 b, float within, Transform self, Transform target)
    {
        var d = b - a; float len = d.magnitude; if (len < 0.1f) return false;
        int nh = Physics.RaycastNonAlloc(a, d / len, rayBuf, Mathf.Min(within, len), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int hi = 0; hi < nh; hi++)
        {
            var h = rayBuf[hi]; var t = h.collider.transform;
            if (t.IsChildOf(self) || (target && t.IsChildOf(target)) || NoClip.IsMan(h.collider) || h.collider.name.StartsWith("Pane ")) continue;
            return true;
        }
        return false;
    }

    /// <summary>Studies the ground round 'around' (rings of 2-8 m on the walkable map) for a place where something
    /// solid masks him from 'enemy' and he can still bring his rifle to bear: over a low wall, kerb or bonnet
    /// (masked kneeling, clear standing) or round a corner (masked where he stands, clear 0.5 m to the side).</summary>
    bool FindHastyCover(Vector3 around, EnemyAI enemy, out Vector3 pos, out float top)
    {
        pos = around; top = 1.1f;
        Vector3 t = enemy.transform.position + Vector3.up * (enemy.Crouched ? 0.92f : 1.38f);
        float best = float.MaxValue; bool found = false;
        for (int ring = 0; ring < 4; ring++)
        {
            float r = 2f + ring * 2f;
            for (int k = 0; k < 10; k++)
            {
                float a = (k + ring * 0.5f) * Mathf.PI * 2f / 10f;
                var q = around + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                if (!NavMesh.SamplePosition(q, out var nh, 1.2f, NavMesh.AllAreas)) continue;
                var p = nh.position;
                if (player && (p - player.position).sqrMagnitude < 2.8f * 2.8f) continue;
                bool taken = false;
                for (int m = 0; m < SquadManager.Mates.Count; m++)
                { var o = SquadManager.Mates[m]; if (o && o != this && (o.AssignedGoal - p).sqrMagnitude < 3.6f * 3.6f) { taken = true; break; } }
                if (taken) continue;
                Vector3 toT = t - p; toT.y = 0; float dT = toT.magnitude; if (dT < 6f) continue;
                Vector3 side = Vector3.Cross(Vector3.up, toT / dT);
                float kind = 0f;                                                      // 0 none, 1 low, 2 corner
                if (SolidBetween(p + Vector3.up * 0.75f, t, 2.4f, transform, enemy.transform)
                    && HasClearShot(p + Vector3.up * 1.5f, t, enemy.transform)) kind = 1f;
                else if (SolidBetween(p + Vector3.up * 1.45f, t, 2.4f, transform, enemy.transform)
                    && (HasClearShot(p + side * 0.55f + Vector3.up * 1.45f, t, enemy.transform) || HasClearShot(p - side * 0.55f + Vector3.up * 1.45f, t, enemy.transform))) kind = 2f;
                if (kind == 0f) continue;
                float score = (p - around).magnitude + (kind == 2f ? 0.8f : 0f);
                if (score < best) { best = score; pos = p; top = kind == 1f ? 1.1f : 2.6f; found = true; }
            }
            if (found) return true;                                                   // the nearest ring that has one
        }
        return false;
    }

    bool PlayerInLine(Vector3 from, Vector3 to)
    {
        if (!player) return false;
        var pp = player.position + Vector3.up * 1.1f; var ab = to - from; float L = ab.magnitude; if (L < 0.1f) return false;
        float s = Vector3.Dot(pp - from, ab / L); if (s < 0f || s > L) return false;
        return Vector3.Distance(from + ab / L * s, pp) < 0.9f;
    }

    void EngageAutonomous(float now, float dt)
    {
        bool moving = agent && agent.enabled && agent.velocity.sqrMagnitude > 0.35f;

        if (!currentTarget || currentTarget.IsDead)
        {
            // Sector security watch: each of the 3 commandos watches his own outer security arc with rifle raised at chest height
            Vector3 watchDir = player ? Quaternion.Euler(0f, SlotIndex == 0 ? -24f : SlotIndex == 1 ? 26f : 155f, 0f) * player.forward : transform.forward;
            if (mgr && mgr.CurrentOrder == SquadManager.Order.Hold)
            {
                // holding: each man his own arc off the line's facing, swept slowly and out of step with the others -
                // left and right along the street, the third behind (or, the wall at their backs, straight ahead)
                float side = mgr.HoldWallBehind ? 65f : 55f, sector = SlotIndex == 0 ? -side : SlotIndex == 1 ? side : mgr.HoldWallBehind ? 0f : 180f;
                float sweep = Mathf.Sin(Time.time * 0.35f + SlotIndex * 2.1f) * (SlotIndex == 2 && !mgr.HoldWallBehind ? 35f : 22f);
                watchDir = Quaternion.AngleAxis(sector + sweep, Vector3.up) * mgr.HoldFacing;
            }
            if (moving && agent.desiredVelocity.sqrMagnitude > 0.1f) watchDir = agent.desiredVelocity;
            watchDir.y = 0f;
            if (watchDir.sqrMagnitude > 0.01f)
            {
                float targetYaw = Mathf.Atan2(watchDir.x, watchDir.z) * Mathf.Rad2Deg;
                float newYaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref yawVel, 0.18f, 360f, dt);
                transform.rotation = Quaternion.Euler(0f, newYaw, 0f);
            }
            wantCrouchNow = !moving && inCover && coverTop < 1.5f;
            hasAim = true;
            aimPoint = transform.position + transform.forward * 20f + Vector3.up * (wantCrouchNow ? 1.15f : 1.50f);
            return;
        }

        // Actively engaging a visible hostile: turn body smoothly toward target & choose authentic firing stance!
        Vector3 targetBody = currentTarget.transform.position + Vector3.up * (currentTarget.Crouched ? 0.92f : 1.38f);
        Vector3 to = targetBody - transform.position;
        float horizDist = new Vector2(to.x, to.z).magnitude;
        if (horizDist > 0.1f)
        {
            float targetYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float newYaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref yawVel, 0.10f, 520f, dt);
            transform.rotation = Quaternion.Euler(0f, newYaw, 0f);
        }

        // VARIED REALISTIC FIRING STANCES tailored to target elevation, range, cover & role:
        bool elevatedTarget = targetBody.y > transform.position.y + 2.0f;
        bool reloading = now < reloadUntil;
        if (moving) wantCrouchNow = false;
        else if (reloading) wantCrouchNow = true; // drop to a knee behind cover while swapping magazines
        else if (elevatedTarget) wantCrouchNow = false; // stand upright to clear obstacles & pitch rifle UP at rooftop/window!
        else if (Profile.role == HeroRoster.Role.Sniper && horizDist > 16f) wantCrouchNow = true; // steady kneeling precision stance
        else if (inCover && coverTop < 1.35f) wantCrouchNow = Mathf.Sin(now * 1.15f + peekPhase) < -0.25f; // low-cover duck/rise rhythm
        else wantCrouchNow = SlotIndex == 2 && horizDist > 18f; // rear overwatch kneels steadily; pointman/support fire upright/mobile

        hasAim = true;
        aimPoint = targetBody;

        if (reloading || now < nextShot) return;
        if (ammo <= 0)
        {
            reloadUntil = now + 2.2f;
            ammo = Profile.weaponIndex == 1 ? 10 : Profile.role == HeroRoster.Role.Support ? 50 : 30;
            return;
        }

        // Wait until upper body & barrel are pointed cleanly toward the target AND verify clear muzzle line of sight!
        float aimErr = Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y + twist, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg));
        if (aimErr > 16f) return;

        Vector3 start = muzzle ? muzzle.position : transform.position + Vector3.up * (wantCrouchNow ? 1.05f : 1.48f);
        // fire discipline: from cover only, never on the move, never across the player. The one exception is
        // close contact (under 9 m: the immediate-action drill - the nearest man is engaged where you stand)
        bool cqb = horizDist < 9f;
        if (!cqb && (moving || !AtCover)) { HeldOpen++; return; }
        if (!cqb && inCover && coverTop < 1.35f && wantCrouchNow) return;          // down behind the low wall: he rises to fire
        if (PlayerInLine(start, targetBody)) { HeldPlayerInLine++; return; }
        if (!HasClearShot(start, targetBody, currentTarget.transform)) return;
        if (cqb && !AtCover) CqbShots++; else CoverShots++;

        bool isSniper = Profile.weaponIndex == 1;
        bool isSupport = Profile.role == HeroRoster.Role.Support;
        nextShot = now + (isSniper ? Random.Range(0.9f, 1.4f) : isSupport ? Random.Range(0.10f, 0.15f) : Random.Range(0.13f, 0.20f));
        if (burstLeft <= 0)
        {
            burstLeft = isSniper ? 1 : isSupport ? Random.Range(5, 8) : Random.Range(3, 5);
            nextShot += isSniper ? 0f : Random.Range(0.50f, 0.95f);
        }
        burstLeft--; ammo--;
        recoil = 1f;

        float aura = mgr && mgr.HasCommanderAura ? 1.15f : 1f;
        float stanceBonus = wantCrouchNow && !moving ? 1.18f : moving ? 0.65f : 1.0f;
        float hitChance = Mathf.Clamp(0.38f * Profile.accuracy * aura * stanceBonus, 0.20f, 0.80f);
        bool hit = Random.value < hitChance;
        Vector3 end = hit ? targetBody : targetBody + Random.insideUnitSphere * 1.35f;
        Vector3 shotDir = (end - start).normalized;

        if (flash) { flash.gameObject.SetActive(true); flashOff = now + 0.065f; }
        CombatFx.Tracer(start, end, false, isSniper || isSupport);
        CombatFx.Muzzle(start, shotDir, isSniper, false);
        CombatAudio.Shot(isSniper ? 1 : 0, start, false);

        if (hit)
        {
            float dmg = isSniper ? 72f : isSupport ? 24f : 22f;
            currentTarget.Hit(dmg, end, shotDir);
            CombatFx.Blood(end, -shotDir);
            if (currentTarget.IsDead && now > calloutCool && Random.value < 0.40f)
            {
                calloutCool = now + 11f;
                TacticalHud.PostRadio(DisplayName,
                    isSniper ? Loc.T("سقط الهدف! القطاع نظيف.", "Target neutralized! Sector clear.")
                             : Loc.T("تم إسقاط المسلح، واصلوا التغطية!", "Hostile down! Keep pressing!"),
                    Profile.voicePitch);
            }
        }
        else CombatFx.Impact(Surface.Concrete, end, -shotDir, shotDir, isSniper);
    }

    float stepDist; public static int MateSteps;
    void UpdateAnim(Vector3 worldVel, bool crouchNow, bool sprinting)
    {
        if (!anim) return;
        float dt = Time.deltaTime;
        Vector3 v = worldVel; v.y = 0f; float sp = v.magnitude;
        // his footsteps and the rattle of his kit, as the enemy's are heard (Dec 2026, the defects log: the squad moved
        // without a sound) - by the distance covered, a longer stride when running; quieter crouched
        if (sp > 0.5f && !IsDown && Insertion != InsertPhase.OnBoat)
        {
            stepDist += sp * dt;
            if (stepDist >= (sp > 3.5f ? 1.5f : sp > 2f ? 1.1f : 0.75f)) { stepDist = 0f; CombatAudio.Footstep(transform.position, sp, crouchNow); MateSteps++; }
        }
        crouchBlend = Mathf.MoveTowards(crouchBlend, crouchNow ? 1f : 0f, dt * 4.5f);
        raiseW = Mathf.Lerp(raiseW, !sprinting && !IsDown ? 1f : 0f, 1f - Mathf.Exp(-8f * dt));
        anim.SetFloat(Raise, raiseW);
        anim.SetBool(Crouch, crouchNow);

        float clip = crouchNow ? PlayerController.CrouchSpeed
                   : sprinting && sp > 4.2f ? PlayerController.SprintSpeed
                   : sp > 3.0f ? PlayerController.RunSpeed : PlayerController.WalkSpeed;
        Vector3 local = transform.InverseTransformDirection(v);
        Vector2 dir2 = new Vector2(local.x, local.z); if (sp > 1e-3f) dir2 /= sp;
        Vector2 feed = dir2 * (clip * Mathf.Clamp01(sp / (clip * 0.5f)));
        anim.SetFloat(VelX, feed.x, 0.12f, dt);
        anim.SetFloat(VelZ, feed.y, 0.12f, dt);
        anim.SetFloat(AnimSpeed, sp > 0.2f ? Mathf.Clamp(sp / clip, 0.55f, 1.35f) : 1f, 0.1f, dt);
    }

    // Layered on top of motion capture: aims the upper spine & rifle directly at the target (including rooftops!)
    // and locks the left hand onto the rifle's handguard (GripL) with TwoBoneIK — ZERO downward rifles or floating hands!
    void LateUpdate()
    {
        if (anim && modelKept && !inSea) { anim.transform.localPosition = modelPos; anim.transform.localRotation = modelRot; modelKept = false; }
        if (inSea && !IsDown && anim) { SeaPose(Mathf.Max(Time.deltaTime, 1e-4f)); return; }
        if (IsDown || !rifle) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        recoil = Mathf.Max(0f, recoil - dt * 10f);

        float wantPitch = 0f, wantTwist = 0f;
        if (hasAim)
        {
            Vector3 eye = transform.position + Vector3.up * (1.56f - 0.50f * crouchBlend);
            Vector3 d = aimPoint - eye;
            float hd = new Vector2(d.x, d.z).magnitude;
            wantPitch = Mathf.Clamp(Mathf.Atan2(d.y, Mathf.Max(hd, 0.15f)), -0.65f, 0.85f) * (0.4f + 0.6f * raiseW);
            float off = Mathf.DeltaAngle(transform.eulerAngles.y, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            if (raiseW > 0.25f && Mathf.Abs(off) < 115f) wantTwist = Mathf.Clamp(off, -TwistMax, TwistMax) * raiseW;
        }
        float ease = 1f - Mathf.Exp(-12f * dt);
        aimPitch = Mathf.Lerp(aimPitch, wantPitch, ease);
        twist = Mathf.Lerp(twist, wantTwist, ease);

        if (spine != null && spine.Length > 0)
        {
            float spd = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            float idleK = (1f - Mathf.Clamp01(spd / 1.2f)) * (hasAim ? 0.40f : 1.0f);
            var bs = TacticalBreath.Evaluate(Time.time, seed: (GetHashCode() & 255) * 0.27f, exertion: Mathf.Clamp01(spd / 5.5f), gazeScale: hasAim ? 0f : 0.7f);
            float breathPitch = (-bs.chest * 1.65f + bs.weightZ * 0.35f) * idleK;
            float breathRoll  = (-bs.weightX * 0.65f) * idleK;
            float down = (-aimPitch - recoil * 0.035f) / spine.Length * Mathf.Rad2Deg;
            float turn = twist / spine.Length;
            for (int si = 0; si < spine.Length; si++)
            {
                var b = spine[si];
                float ribW = spine.Length == 3 ? (si == 0 ? 0.22f : si == 1 ? 0.36f : 0.42f) : (1f / spine.Length);
                b.rotation = Quaternion.AngleAxis(turn, Vector3.up) * b.rotation;
                b.rotation = Quaternion.AngleAxis(down + breathPitch * ribW, transform.right) * b.rotation;
                b.rotation = Quaternion.AngleAxis(breathRoll * ribW, transform.forward) * b.rotation;
            }
        }

        // Calibrated rifle hold + reload tilt + recoil kick
        rifle.localPosition = rifleLocalPos;
        rifle.localRotation = rifleLocalRot;
        float rl = Time.time < reloadUntil ? 1f - (reloadUntil - Time.time) / 2.2f : -1f;
        float tilt = rl >= 0f ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.15f, rl)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 1f, rl))) : 0f;
        if (tilt > 0f) rifle.rotation = Quaternion.AngleAxis(34f * tilt, rifle.forward) * Quaternion.AngleAxis(-14f * tilt, rifle.right) * rifle.rotation;
        if (recoil > 0f) rifle.position -= rifle.forward * 0.045f * recoil;

        // Left-hand TwoBoneIK firmly gripping the rifle handguard (GripL)
        bool sprinting = agent && agent.enabled && agent.velocity.magnitude > 5.4f;
        ikW = Mathf.MoveTowards(ikW, sprinting ? 0f : 1f, dt * 6f);
        if (gripL && armL && foreL && handL && ikW > 0.01f)
        {
            Vector3 target = Vector3.Lerp(handL.position, gripL.position, Mathf.SmoothStep(0f, 1f, ikW));
            if (rl >= 0f && spine != null && spine.Length > 0)
            {
                Vector3 pouch = spine[spine.Length - 1].position - transform.right * 0.1f - transform.up * 0.15f + transform.forward * 0.15f;
                float away = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.4f, rl)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 0.9f, rl)));
                target = Vector3.Lerp(target, pouch, away);
            }
            TwoBoneIK(armL, foreL, handL, target, -transform.right * 0.6f - Vector3.up - transform.forward * 0.2f);
        }
        if (flash && flash.gameObject.activeSelf && Camera.main)
            flash.rotation = Quaternion.LookRotation(flash.position - Camera.main.transform.position) * Quaternion.Euler(0f, 0f, Random.value * 360f);
    }

    // ============================================================ the sea ============================================================
    // Every fighter swims (the owner's heroes-and-legends brief: the comrades too). With the player in the water he
    // goes in after him: walks to where the land ends, wades (slower the deeper), and once the water is over his chest
    // (PlayerController.SwimDepth) he floats as the player floats (FloatDepth, on SeaWaves) and swims a steady stroke
    // beside him, his rifle slung across his back; no firing in the water. With the player out of it (or the water
    // shallow under him) he wades back up and takes his place on the NavMesh again.
    public bool InSea => inSea;
    public bool Swimming => inSea && swimBlend > 0.5f;
    public static int SeaEntries, SeaExits;
    bool inSea, modelKept; float swimBlend, swimPhase, seaSpeed, seaSince; Vector3 modelPos; Quaternion modelRot;
    PlayerController pcRef; Vector3? shoreAt; float shoreNext, seaWalk; Vector3 askedEdge = Vector3.one * 1e6f;
    Transform armR, foreR, handRb, legL, shinL, legR, shinR, hipsB, footLb, footRb;

    // the ground or sea bed under a point: cast from a little over the man (or the sea), never from under the Corniche's deck
    static float Bed(Vector3 p) =>
        Physics.Raycast(new Vector3(p.x, Mathf.Max(p.y, PlayerController.WaterLevel) + 1.2f, p.z), Vector3.down, out var h, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.point.y : -999f;
    string seaBlock = "";

    public string SeaWhy = "";
    bool SeaUpdate(float dt)
    {
        if (!pcRef && player) pcRef = player.GetComponent<PlayerController>();
        bool playerIn = pcRef && (pcRef.Swimming || pcRef.WaterDepth > 0.9f);
        var pos = transform.position; float bed = Bed(pos), depth = Mathf.Max(0f, PlayerController.WaterLevel - bed);
        SeaWhy = $"player in {playerIn} (pc {(bool)pcRef}), water here {depth:F2} m, pos {pos}, blocked by [{seaBlock}], shore point {(shoreAt.HasValue ? Vector3.Distance(shoreAt.Value, pos).ToString("F0") + " m off" : "none")}, agent {(agent && agent.enabled && agent.isOnNavMesh)}";
        if (!inSea)
        {
            if (!playerIn && depth <= 0.7f) { shoreAt = null; return false; }
            // the player in the sea: this man leaves what he was doing and walks down to the water's edge nearest him
            // (the NavMesh point closest to the player), then goes in after him
            if (depth <= 0.7f)
            {
                if (Time.time >= shoreNext || shoreAt == null)
                {
                    shoreNext = Time.time + 1f; shoreAt = null;
                    foreach (var r in new[] { 8f, 25f, 60f, 120f })
                        if (NavMesh.SamplePosition(player.position, out var sh, r, NavMesh.AllAreas)) { shoreAt = sh.position; break; }
                }
                if (shoreAt == null) return false;
                var edge = shoreAt.Value + Quaternion.Euler(0, 40f * SlotIndex, 0) * Vector3.right * (0.8f * SlotIndex);
                bool stuck = agent && agent.enabled && agent.velocity.sqrMagnitude < 0.04f && Time.time - seaWalk > 3f;
                if (agent && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false; agent.speed = 4.2f;
                    // (compared with the point asked for, not agent.destination: on an edge he cannot reach - the Corniche's
                    // wall over the water - the agent clamps it, and asking again every frame kept him "just starting" forever)
                    if ((askedEdge - edge).sqrMagnitude > 1f) { agent.SetDestination(edge); askedEdge = edge; seaWalk = Time.time; }
                }
                currentTarget = null; hasAim = false; wantCrouchNow = false;
                var flat = edge - pos; flat.y = 0;
                if (flat.sqrMagnitude > 2.5f * 2.5f && !(stuck && flat.sqrMagnitude < 12f * 12f))
                {
                    UpdateAnim(agent && agent.enabled ? agent.velocity : Vector3.zero, false, agent && agent.velocity.magnitude > 5.4f);
                    return true;
                }
            }
            inSea = true; seaSince = Time.time; SeaEntries++; shoreAt = null; askedEdge = Vector3.one * 1e6f;
            if (agent && agent.enabled) { if (agent.isOnNavMesh) agent.isStopped = true; agent.enabled = false; }
            currentTarget = null; hasAim = false;
        }
        // where to: beside the player while he is in the water (his own place in the file), out to him when he is ashore
        Vector3 goal = playerIn ? player.position + Quaternion.Euler(0, 150f + 25f * SlotIndex, 0) * Vector3.forward * (2.5f + 1.3f * SlotIndex) : player.position;
        var to = goal - pos; to.y = 0f; float dist = to.magnitude;
        bool afloat = depth > PlayerController.SwimDepth;
        swimBlend = Mathf.MoveTowards(swimBlend, afloat ? 1f : 0f, dt / 0.45f);
        float top = afloat ? (dist > 8f ? PlayerController.SwimSprint : PlayerController.SwimSpeed) : Mathf.Lerp(3.0f, 1.2f, Mathf.InverseLerp(0.3f, PlayerController.SwimDepth, depth));
        seaSpeed = Mathf.MoveTowards(seaSpeed, dist > 1.6f ? top : 0f, dt * (afloat ? 1.4f : 4f));       // water: slow to get going, glides on
        if (dist > 0.05f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to / dist), dt * (afloat ? 2.2f : 5f));
        var step = transform.forward * seaSpeed * dt;
        // nothing walked or swum through: a rock or a wall in front, he goes round it (slides along it)
        // - unless it is low (a railing, the Corniche's parapet, a rock): he goes over it
        seaBlock = "";
        if (Physics.Raycast(pos + Vector3.up * (afloat ? 1.3f : 0.7f), transform.forward, out var hw, 0.6f + step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hw.collider.transform.IsChildOf(transform))
        {
            float over = Physics.Raycast(hw.point + transform.forward * 0.25f + Vector3.up * 3f, Vector3.down, out var ht, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? ht.point.y - pos.y : 99f;
            seaBlock = $"{hw.collider.name} (top {over:F1} m over his feet)";
            if (over < 1.4f) pos.y += Mathf.Max(0f, over) + 0.05f;          // over it
            else step = Vector3.ProjectOnPlane(step, hw.normal);
        }
        pos += step;
        float bed2 = Bed(pos), floatY = PlayerController.WaterLevel + SeaWaves.Surface(pos.x, pos.z) - PlayerController.FloatDepth;
        pos.y = bed2 < -900f ? floatY : Mathf.Max(bed2, Mathf.Lerp(bed2, floatY, swimBlend));
        transform.position = pos;
        swimPhase += dt * 2f * Mathf.PI * Mathf.Lerp(0.35f, 0.6f, Mathf.Clamp01(seaSpeed / PlayerController.SwimSprint));
        // out: the player ashore and the water under him shallow, on a NavMesh he can stand on
        float depthNow = Mathf.Max(0f, PlayerController.WaterLevel - bed2);
        // (or at a wall with the walk on top of it - the Corniche over the water: he climbs out onto it, as the insertion does)
        bool outOk = false; NavMeshHit nh = default;
        if (!playerIn && Time.time - seaSince > 1f)
        {
            if (depthNow < 0.35f && NavMesh.SamplePosition(pos, out nh, 2.0f, NavMesh.AllAreas)) outOk = true;
            else if (NavMesh.SamplePosition(pos + transform.forward * 1.2f + Vector3.up * 2.5f, out nh, 2.5f, NavMesh.AllAreas))
            {
                var dh = nh.position - pos; float up = dh.y; dh.y = 0f;
                outOk = dh.magnitude < 2.6f && up < 4f && nh.position.y > PlayerController.WaterLevel + 0.2f;
            }
        }
        if (outOk)
        {
            inSea = false; swimBlend = 0f; seaSpeed = 0f; SeaExits++;
            if (agent) { agent.enabled = true; agent.Warp(nh.position); agent.isStopped = false; }
            return false;
        }
        UpdateAnim(afloat ? Vector3.zero : transform.forward * seaSpeed, false, false);
        return true;
    }

    // his body in the water: flat when he swims, upright as he wades; the arms over and under, the legs beating;
    // the rifle slung across his back (muzzle over the right shoulder)
    void SeaPose(float dt)
    {
        var model = anim.transform;
        if (!modelKept) { modelPos = model.localPosition; modelRot = model.localRotation; modelKept = true; }
        model.localPosition = modelPos; model.localRotation = modelRot;
        if (!hipsB)
        {
            hipsB = anim.GetBoneTransform(HumanBodyBones.Hips);
            armR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); foreR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); handRb = anim.GetBoneTransform(HumanBodyBones.RightHand);
            legL = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg); shinL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); footLb = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            legR = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg); shinR = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg); footRb = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        float k = Mathf.SmoothStep(0f, 1f, swimBlend), mv = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(seaSpeed / (PlayerController.SwimSpeed * 0.75f)));
        Vector3 right = transform.right, fwd = transform.forward;
        if (k > 0.001f && hipsB)
        {
            model.RotateAround(hipsB.position, right, Mathf.Lerp(24f, 82f, mv) * k);            // treading upright .. flat on the water
            float roll = -Mathf.Sin(swimPhase) * 30f * mv * k;
            model.RotateAround(hipsB.position, fwd, roll * 0.45f);
            float wantY = PlayerController.WaterLevel + SeaWaves.Surface(hipsB.position.x, hipsB.position.z) - Mathf.Lerp(0.46f, 0.13f, mv) + Mathf.Sin(swimPhase * 2f) * 0.012f;
            model.position += Vector3.up * ((wantY - hipsB.position.y) * k);
            // the body's own frame now: H to his head, D out of his chest (down when flat)
            Vector3 H = Quaternion.AngleAxis(Mathf.Lerp(24f, 82f, mv) * k, right) * Vector3.up, D = Quaternion.AngleAxis(Mathf.Lerp(24f, 82f, mv) * k, right) * fwd;
            // the arms: each a circle about the shoulder - under the water from in front of him to his thigh, then over it
            // and forward again (half a cycle apart); treading water they scull out to the sides
            void Arm(Transform a, Transform b, Transform c, float ph, float side)
            {
                if (!a || !b || !c) return;
                float phi = Mathf.Repeat(ph, 2f * Mathf.PI);
                Vector3 stroke = (Mathf.Cos(phi) * H + Mathf.Sin(phi) * D * (phi < Mathf.PI ? 1f : 0.55f)).normalized + right * side * 0.18f;
                Vector3 scull = (right * side * 0.8f + D * 0.4f - H * 0.2f + fwd * Mathf.Sin(ph) * 0.3f).normalized;
                Vector3 dir = Vector3.Slerp(scull, stroke.normalized, mv);
                a.rotation = Quaternion.FromToRotation(b.position - a.position, dir) * a.rotation;
                float bend = phi < Mathf.PI ? Mathf.Sin(phi) * 0.5f : 0.15f;         // the elbow gives in the pull
                Vector3 fdir = Vector3.Slerp(dir, D, bend * mv).normalized;
                b.rotation = Quaternion.FromToRotation(c.position - b.position, fdir) * b.rotation;
            }
            Arm(armR, foreR, handRb, swimPhase, 1f);
            Arm(armL, foreL, handL, swimPhase + Mathf.PI, -1f);
            // the legs: a beat, three to each arm cycle, small and from the hip
            void Leg(Transform a, Transform b, Transform c, float ph)
            {
                if (!a || !b || !c) return;
                Vector3 dir = (-H + D * (Mathf.Sin(ph) * 0.14f * mv + 0.05f) - H * 0f).normalized;
                Vector3 hang = (-Vector3.up + fwd * Mathf.Sin(ph) * 0.25f).normalized;             // treading: under him, scissoring
                dir = Vector3.Slerp(hang, dir, mv);
                a.rotation = Quaternion.FromToRotation(b.position - a.position, dir) * a.rotation;
                b.rotation = Quaternion.FromToRotation(c.position - b.position, Vector3.Slerp(dir, D, 0.08f)) * b.rotation;
            }
            Leg(legL, shinL, footLb, swimPhase * 3f);
            Leg(legR, shinR, footRb, swimPhase * 3f + Mathf.PI);
        }
        // the rifle across his back, muzzle up over the right shoulder (slung as the player slings his in the water)
        if (rifle && spine != null && spine.Length > 0)
        {
            var chest = spine[spine.Length - 1];
            Vector3 back = -model.forward, up = model.up;          // the body's own frame, as it lies in the water
            Vector3 along = (up * 0.8f + model.right * 0.55f).normalized;
            rifle.SetPositionAndRotation(chest.position + back * 0.17f - along * 0.12f, Quaternion.LookRotation(along, back));
        }
    }

    static void TwoBoneIK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
        Vector3 pa = a.position, pb = b.position, pc = c.position;
        float l1 = (pb - pa).magnitude, l2 = (pc - pb).magnitude;
        Vector3 toT = target - pa;
        float dist = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f);
        Vector3 dir = toT.normalized;
        float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
        Vector3 perp = pole - dir * Vector3.Dot(pole, dir); if (perp.sqrMagnitude < 1e-6f) perp = Vector3.down; perp.Normalize();
        Vector3 elbow = pa + dir * (l1 * cosA) + perp * (l1 * Mathf.Sqrt(1f - cosA * cosA));
        Vector3 hand = pa + dir * dist;
        a.rotation = Quaternion.FromToRotation(pb - pa, elbow - pa) * a.rotation;
        b.rotation = Quaternion.FromToRotation(c.position - b.position, hand - elbow) * b.rotation;
    }
}
